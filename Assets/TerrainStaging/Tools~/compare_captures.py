"""Compare two capture folders written by the staging capture player.

Usage:
  python compare_captures.py A B [--diff-dir DIR]
  python compare_captures.py --selftest

A and B are capture folders (Captures/<name>/). The report covers:
  1. files present on one side only (run.json is not compared; its device and time are printed);
  2. capture.json: byte-equal, or a key-path diff such as sources[0].layers[1].settings.enabled: true -> false;
  3. every *.png in both: identical, or how many pixels differ and by how much;
  4. every *.height.r32 in both (float32 little endian, metres): identical, or the size of the height difference
     in metres and cubic metres, plus both sides' min and max.
With --diff-dir, writes <pose>.png.diff.png (absolute difference times 4) and <pose>.height.diff.png (red where B is
higher, blue where lower, white where equal; north at the top) for every pair that differs.

The last line is RESULT IDENTICAL (exit 0) when every compared file is byte-equal and no file is missing on either
side, else RESULT DIFFERENT (exit 1). Usage or format errors exit 2. Python 3 standard library only.
"""
import argparse
import array
import hashlib
import json
import math
import os
import struct
import sys
import tempfile
import zlib

PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


class FormatError(Exception):
    """A file that this tool cannot read (exit 2)."""


# ---------------------------------------------------------------- PNG

def png_read(path):
    """Returns (width, height, channels, rows) with rows a list of unfiltered bytes. 8-bit, non-interlaced only."""
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] != PNG_SIGNATURE:
        raise FormatError(f"not a PNG: {path}")
    pos = 8
    idat = []
    ihdr = None
    while pos + 8 <= len(data):
        length, ctype = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            ihdr = struct.unpack(">IIBBBBB", body)
        elif ctype == b"IDAT":
            idat.append(body)
        elif ctype == b"IEND":
            break
    if ihdr is None:
        raise FormatError(f"no IHDR chunk: {path}")
    w, h, depth, colour_type, _, _, interlace = ihdr
    channels = {0: 1, 2: 3, 4: 2, 6: 4}.get(colour_type)
    if depth != 8 or channels is None or interlace != 0:
        raise FormatError(f"unsupported PNG (depth {depth}, colour type {colour_type}, interlace {interlace}): {path}")
    try:
        raw = zlib.decompress(b"".join(idat))
    except zlib.error as e:
        raise FormatError(f"bad image data in {path}: {e}")
    stride = w * channels
    if len(raw) < h * (stride + 1):
        raise FormatError(f"truncated image data: {path}")
    rows = []
    prev = bytearray(stride)
    p = 0
    ch = channels
    for _ in range(h):
        ft = raw[p]
        line = bytearray(raw[p + 1:p + 1 + stride])
        p += 1 + stride
        if ft == 0:
            pass
        elif ft == 1:
            for i in range(ch, stride):
                line[i] = (line[i] + line[i - ch]) & 255
        elif ft == 2:
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 255
        elif ft == 3:
            for i in range(stride):
                left = line[i - ch] if i >= ch else 0
                line[i] = (line[i] + ((left + prev[i]) >> 1)) & 255
        elif ft == 4:
            for i in range(stride):
                if i >= ch:
                    a = line[i - ch]
                    c = prev[i - ch]
                else:
                    a = 0
                    c = 0
                b = prev[i]
                pp = a + b - c
                pa = abs(pp - a)
                pb = abs(pp - b)
                pc = abs(pp - c)
                if pa <= pb and pa <= pc:
                    pr = a
                elif pb <= pc:
                    pr = b
                else:
                    pr = c
                line[i] = (line[i] + pr) & 255
        else:
            raise FormatError(f"bad filter type {ft}: {path}")
        rows.append(bytes(line))
        prev = line
    return w, h, channels, rows


def png_write(path, w, h, channels, rows):
    """Writes an 8-bit PNG (grey, grey alpha, RGB or RGBA) with filter type 0."""
    colour_type = {1: 0, 2: 4, 3: 2, 4: 6}[channels]
    raw = bytearray()
    for r in rows:
        raw.append(0)
        raw += r

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", w, h, 8, colour_type, 0, 0, 0)
    with open(path, "wb") as f:
        f.write(PNG_SIGNATURE + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 6)) + chunk(b"IEND", b""))


def rgb_rows(channels, rows):
    """Converts rows of any supported colour type to RGB (alpha dropped)."""
    if channels == 3:
        return rows
    out = []
    for r in rows:
        if channels == 1:
            out.append(bytes(v for g in r for v in (g, g, g)))
        elif channels == 2:
            out.append(bytes(v for i in range(0, len(r), 2) for v in (r[i], r[i], r[i])))
        else:
            b = bytearray()
            for i in range(0, len(r), 4):
                b += r[i:i + 3]
            out.append(bytes(b))
    return out


# ---------------------------------------------------------------- helpers

def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def fmt(v):
    return f"{v:.6g}"


def read_json_file(path):
    try:
        with open(path, "rb") as f:
            return json.loads(f.read().decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as e:
        raise FormatError(f"bad JSON in {path}: {e}")


def json_diff(a, b, path, out):
    """Appends 'path: a -> b' lines for every difference between two parsed JSON values."""
    if isinstance(a, dict) and isinstance(b, dict):
        for k in a:
            sub = f"{path}.{k}" if path else k
            if k not in b:
                out.append(f"{sub}: {json.dumps(a[k])} -> (missing)")
            else:
                json_diff(a[k], b[k], sub, out)
        for k in b:
            if k not in a:
                sub = f"{path}.{k}" if path else k
                out.append(f"{sub}: (missing) -> {json.dumps(b[k])}")
    elif isinstance(a, list) and isinstance(b, list):
        for i in range(max(len(a), len(b))):
            sub = f"{path}[{i}]"
            if i >= len(a):
                out.append(f"{sub}: (missing) -> {json.dumps(b[i])}")
            elif i >= len(b):
                out.append(f"{sub}: {json.dumps(a[i])} -> (missing)")
            else:
                json_diff(a[i], b[i], sub, out)
    elif a != b or type(a) != type(b):
        out.append(f"{path or '(root)'}: {json.dumps(a)} -> {json.dumps(b)}")


def height_source(capture, name):
    """The capture.json source whose heightFileSuffix ends the file name, or None."""
    if not isinstance(capture, dict):
        return None
    for s in capture.get("sources", []) or []:
        suffix = s.get("heightFileSuffix") if isinstance(s, dict) else None
        if suffix and name.endswith(suffix):
            return s
    return None


def read_r32(path):
    with open(path, "rb") as f:
        data = f.read()
    if len(data) % 4:
        raise FormatError(f"{path}: {len(data)} bytes is not a whole number of float32 values")
    values = array.array("f")
    values.frombytes(data)
    if sys.byteorder != "little":
        values.byteswap()
    return values


# ---------------------------------------------------------------- comparisons

def compare_png(name, pa, pb, diff_dir, out):
    if sha256_file(pa) == sha256_file(pb):
        out.append(f"{name}: identical")
        return True
    wa, ha, ca, ra = png_read(pa)
    wb, hb, cb, rb = png_read(pb)
    if (wa, ha) != (wb, hb):
        out.append(f"{name}: different: size {wa}x{ha} -> {wb}x{hb}")
        return False
    ra = rgb_rows(ca, ra)
    rb = rgb_rows(cb, rb)
    differ = 0
    max_diff = 0
    total = 0
    diff_rows = [] if diff_dir else None
    for y in range(ha):
        a = ra[y]
        b = rb[y]
        if a == b:
            if diff_rows is not None:
                diff_rows.append(bytes(len(a)))
            continue
        d = bytearray(len(a))
        for i in range(len(a)):
            v = a[i] - b[i]
            if v < 0:
                v = -v
            d[i] = v
        total += sum(d)
        m = max(d)
        if m > max_diff:
            max_diff = m
        for x in range(0, len(a), 3):
            if d[x] or d[x + 1] or d[x + 2]:
                differ += 1
        if diff_rows is not None:
            diff_rows.append(bytes(min(255, v * 4) for v in d))
    mean = total / float(wa * ha * 3)
    out.append(f"{name}: different: {differ} of {wa * ha} pixels differ, max channel diff {max_diff}, mean abs diff {mean:.6g}")
    if diff_rows is not None:
        png_write(os.path.join(diff_dir, name + ".diff.png"), wa, ha, 3, diff_rows)
    return False


def compare_heights(name, pa, pb, capture, diff_dir, out):
    source = height_source(capture, name)
    a = read_r32(pa)
    b = read_r32(pb)
    if len(a) != len(b):
        out.append(f"{name}: different: {len(a)} -> {len(b)} values")
        return False
    if source is not None:
        w = int(source.get("width", 0))
        h = int(source.get("height", 0))
        texel = float(source.get("texelSize", 1.0))
        if w * h != len(a):
            raise FormatError(f"{name}: {len(a)} values, capture.json says {w} x {h}")
    else:
        side = int(round(math.sqrt(len(a))))
        if side * side != len(a):
            raise FormatError(f"{name}: {len(a)} values, no matching source in capture.json and not square")
        w = h = side
        texel = 1.0
    range_text = f"A min {fmt(min(a))} max {fmt(max(a))} m, B min {fmt(min(b))} max {fmt(max(b))} m"
    with open(pa, "rb") as fa, open(pb, "rb") as fb:
        if fa.read() == fb.read():
            out.append(f"{name}: identical ({w} x {h}, {range_text})")
            return True
    differ = 0
    max_abs = -1.0
    at = (0, 0)
    s = 0.0
    sa = 0.0
    sq = 0.0
    for i in range(len(a)):
        d = float(b[i]) - float(a[i])
        if d != 0.0 or struct.pack("<f", a[i]) != struct.pack("<f", b[i]):
            differ += 1
        ad = abs(d)
        if ad > max_abs:
            max_abs = ad
            at = (i % w, i // w)
        s += d
        sa += ad
        sq += d * d
    n = float(len(a))
    out.append(f"{name}: different: {differ} of {len(a)} texels differ, max |B-A| {fmt(max_abs)} m at ({at[0]}, {at[1]}), "
               f"mean B-A {fmt(s / n)} m, mean |B-A| {fmt(sa / n)} m, rms {fmt(math.sqrt(sq / n))} m, "
               f"volume B-A {fmt(s * texel * texel)} m3; {range_text}")
    if diff_dir:
        scale = max_abs if max_abs > 0 else 1.0
        rows = []
        for y in range(h - 1, -1, -1):   # north (last row) at the top of the image
            r = bytearray()
            for x in range(w):
                d = float(b[y * w + x]) - float(a[y * w + x])
                t = min(1.0, abs(d) / scale)
                fade = int(round(255 * (1.0 - t)))
                r += bytes((255, fade, fade)) if d > 0 else bytes((fade, fade, 255)) if d < 0 else b"\xff\xff\xff"
            rows.append(bytes(r))
        base = name[:-len(".height.r32")] if name.endswith(".height.r32") else name
        png_write(os.path.join(diff_dir, base + ".height.diff.png"), w, h, 3, rows)
    return False


def compare(dir_a, dir_b, diff_dir, out):
    """Appends report lines to out; returns True when the captures are identical."""
    for d in (dir_a, dir_b):
        if not os.path.isdir(d):
            raise FormatError(f"not a folder: {d}")
    if diff_dir:
        os.makedirs(diff_dir, exist_ok=True)
    names_a = set(n for n in os.listdir(dir_a) if os.path.isfile(os.path.join(dir_a, n)))
    names_b = set(n for n in os.listdir(dir_b) if os.path.isfile(os.path.join(dir_b, n)))
    identical = True
    out.append(f"A: {dir_a}")
    out.append(f"B: {dir_b}")
    for side, d, names in (("A", dir_a, names_a), ("B", dir_b, names_b)):
        if "run.json" in names:
            run = read_json_file(os.path.join(d, "run.json"))
            out.append(f"{side} run.json: graphicsDeviceName {run.get('graphicsDeviceName')}, timeUtc {run.get('timeUtc')}")
    only_a = sorted(names_a - names_b - {"run.json"})
    only_b = sorted(names_b - names_a - {"run.json"})
    for n in only_a:
        out.append(f"only in A: {n}")
    for n in only_b:
        out.append(f"only in B: {n}")
    if only_a or only_b:
        identical = False
    common = sorted((names_a & names_b) - {"run.json"})

    capture = None
    if "capture.json" in common:
        pa = os.path.join(dir_a, "capture.json")
        pb = os.path.join(dir_b, "capture.json")
        ja = read_json_file(pa)
        jb = read_json_file(pb)
        capture = jb
        with open(pa, "rb") as fa, open(pb, "rb") as fb:
            same = fa.read() == fb.read()
        if same:
            out.append("capture.json: identical")
        else:
            identical = False
            lines = []
            json_diff(ja, jb, "", lines)
            out.append(f"capture.json: different ({len(lines)} values)" if lines else "capture.json: different bytes, same values")
            out.extend("  " + l for l in lines)

    for n in common:
        if n == "capture.json":
            continue
        pa = os.path.join(dir_a, n)
        pb = os.path.join(dir_b, n)
        if n.lower().endswith(".png"):
            ok = compare_png(n, pa, pb, diff_dir, out)
        elif n.endswith(".r32"):
            ok = compare_heights(n, pa, pb, capture, diff_dir, out)
        else:
            ok = sha256_file(pa) == sha256_file(pb)
            out.append(f"{n}: {'identical' if ok else 'different'}")
        identical = identical and ok
    out.append("RESULT IDENTICAL" if identical else "RESULT DIFFERENT")
    return identical


# ---------------------------------------------------------------- self-test

def selftest():
    def write_capture(folder, heights, pixels):
        os.makedirs(folder, exist_ok=True)
        capture = {
            "format": "terrain-staging-capture/1",
            "sources": [{"name": "Test", "width": 3, "height": 3, "texelSize": 8, "heightFileSuffix": ".height.r32"}],
        }
        with open(os.path.join(folder, "capture.json"), "w", encoding="utf-8", newline="\n") as f:
            f.write(json.dumps(capture, indent=2) + "\n")
        with open(os.path.join(folder, "run.json"), "w", encoding="utf-8", newline="\n") as f:
            f.write(json.dumps({"graphicsDeviceName": "Test", "timeUtc": folder}) + "\n")
        with open(os.path.join(folder, "p.height.r32"), "wb") as f:
            f.write(struct.pack("<9f", *heights))
        rows = [bytes(pixels[y * 12:(y + 1) * 12]) for y in range(3)]
        png_write(os.path.join(folder, "p.png"), 4, 3, 3, rows)

    def run(a, b, diff_dir=None):
        out = []
        try:
            code = 0 if compare(a, b, diff_dir, out) else 1
        except FormatError as e:
            out.append(f"error: {e}")
            code = 2
        return code, out

    heights = [float(i) * 1.5 for i in range(9)]
    pixels = [(i * 37) % 256 for i in range(36)]
    failures = []
    with tempfile.TemporaryDirectory() as tmp:
        a = os.path.join(tmp, "a")
        write_capture(a, heights, pixels)

        b = os.path.join(tmp, "b")
        write_capture(b, heights, pixels)
        code, out = run(a, b)
        if code != 0 or out[-1] != "RESULT IDENTICAL":
            failures.append("identical folders: " + " | ".join(out))

        c = os.path.join(tmp, "c")
        h2 = list(heights)
        h2[4] += 2.5
        write_capture(c, h2, pixels)
        code, out = run(a, c, os.path.join(tmp, "diff"))
        line = next((l for l in out if l.startswith("p.height.r32")), "")
        if code != 1 or "1 of 9 texels differ" not in line or "max |B-A| 2.5 m at (1, 1)" not in line \
                or f"volume B-A {fmt(2.5 * 8 * 8)} m3" not in line \
                or not os.path.isfile(os.path.join(tmp, "diff", "p.height.diff.png")):
            failures.append("one texel +2.5 m: " + " | ".join(out))
        else:
            dw, dh, dc, _ = png_read(os.path.join(tmp, "diff", "p.height.diff.png"))
            if (dw, dh, dc) != (3, 3, 3):
                failures.append("height diff image size")

        d = os.path.join(tmp, "d")
        p2 = list(pixels)
        p2[13] = p2[13] - 50 if p2[13] >= 50 else p2[13] + 50
        write_capture(d, heights, p2)
        code, out = run(a, d, os.path.join(tmp, "diff2"))
        line = next((l for l in out if l.startswith("p.png")), "")
        if code != 1 or "1 of 12 pixels differ" not in line or "max channel diff 50" not in line \
                or not os.path.isfile(os.path.join(tmp, "diff2", "p.png.diff.png")):
            failures.append("one changed pixel: " + " | ".join(out))

        e = os.path.join(tmp, "e")
        write_capture(e, heights, pixels)
        os.remove(os.path.join(e, "p.png"))
        code, out = run(a, e)
        if code != 1 or "only in A: p.png" not in out:
            failures.append("missing file: " + " | ".join(out))

        f = os.path.join(tmp, "f")
        write_capture(f, heights, pixels)
        with open(os.path.join(f, "p.height.r32"), "r+b") as fh:
            fh.truncate(4 * 8 + 2)
        code, out = run(a, f)
        if code != 2:
            failures.append("truncated r32: " + " | ".join(out))

        # Filter types 1 to 4 and grey and grey-alpha images decode to the same pixels.
        rows = [bytes(pixels[y * 12:(y + 1) * 12]) for y in range(3)]
        for ft in (1, 2, 3, 4):
            path = os.path.join(tmp, f"filter{ft}.png")
            write_filtered(path, 4, 3, 3, rows, ft)
            if png_read(path)[3] != rows:
                failures.append(f"filter type {ft} decode")
    if failures:
        for fl in failures:
            print("SELFTEST FAIL:", fl)
        return 1
    print("SELFTEST PASS")
    return 0


def write_filtered(path, w, h, ch, rows, filter_type):
    """Self-test helper: writes an RGB PNG with one filter type on every row."""
    stride = w * ch
    out = bytearray()
    prev = bytes(stride)
    for r in rows:
        out.append(filter_type)
        for i in range(stride):
            a = r[i - ch] if i >= ch else 0
            b = prev[i]
            c = prev[i - ch] if i >= ch else 0
            if filter_type == 1:
                pr = a
            elif filter_type == 2:
                pr = b
            elif filter_type == 3:
                pr = (a + b) >> 1
            else:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if pa <= pb and pa <= pc else b if pb <= pc else c
            out.append((r[i] - pr) & 255)
        prev = r

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)
    with open(path, "wb") as f:
        f.write(PNG_SIGNATURE + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(out))) + chunk(b"IEND", b""))


# ---------------------------------------------------------------- main

def main(argv):
    parser = argparse.ArgumentParser(description="Compare two staging capture folders.")
    parser.add_argument("a", nargs="?", help="first capture folder")
    parser.add_argument("b", nargs="?", help="second capture folder")
    parser.add_argument("--diff-dir", help="write diff images for every pair that differs into this folder")
    parser.add_argument("--selftest", action="store_true", help="run the built-in checks and exit")
    try:
        args = parser.parse_args(argv)
    except SystemExit as e:
        return 2 if e.code else 0
    if args.selftest:
        return selftest()
    if not args.a or not args.b:
        parser.print_usage()
        return 2
    out = []
    try:
        identical = compare(args.a, args.b, args.diff_dir, out)
    except FormatError as e:
        print("\n".join(out))
        print(f"error: {e}")
        return 2
    print("\n".join(out))
    return 0 if identical else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
