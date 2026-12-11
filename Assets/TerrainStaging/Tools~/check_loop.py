"""Check a one-loop capture of the staging showcase and its MP4.

Usage:
  python check_loop.py loop <capture folder> [--mp4 FILE]
  python check_loop.py diff A.png B.png
  python check_loop.py expect <file.mp4> --frames N --size S [--progress-rect x,yTop,w,h]
  python check_loop.py --selftest

loop reads <capture folder>/media.json (written by StagingMediaCapture) and checks:
  1. frames: the loop folder holds exactly frame_00000.png to frame_<n-1>.png;
  2. wrap: wrap.png (the frame after the last) is pixel-identical to frame 0;
  3. seam: when holdBase x fps is at least 1, the last frame is pixel-identical to frame 0 outside progressRect
     (the overlay's progress bar, the only thing that moves while the base is held);
  4. with --mp4: ffprobe reports codec h264, width and height equal to size and nb_read_frames equal to frames;
     frame 0 is a key frame; the mean absolute error (0 to 255) of MP4 frame 0 against PNG frame 0 and of MP4 frame
     n-1 against PNG frame n-1 differ by at most 0.1 (both ends encoded at the same quality); the seam jump (MP4
     frame n-1 to frame 0, outside progressRect) is at most max(2 x the smallest jump at an internal key frame whose
     two source frames are identical, 0.05); MP4 frame 0 against PNG frame 0 is at most 8.0 and lower than against
     the vertically flipped PNG (orientation).
diff prints the mean absolute difference over all channels and the fraction of pixels that differ.
expect checks an MP4 without a frame folder (a Recorder file): codec, size, frame count, frame 0 a key frame, and the
seam from the decoded video alone: the jump from frame n-1 to frame 0 against the smallest jump at an internal key
frame (one inside a hold, where the source does not move). For a recording with the overlay pass
--progress-rect x,yTop,width,height (for example 0,1074,1080,6) so the moving progress bar is left out.

Each check prints PASS name value or FAIL name value; the last line is RESULT PASS (exit 0) or RESULT FAIL (exit 1).
Usage errors, unreadable files and a missing ffmpeg or ffprobe exit 2. Python 3 standard library, plus ffmpeg and
ffprobe on PATH for the MP4 checks. PNG reading comes from compare_captures.py in the same folder.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile

# No __pycache__ next to the tools: this folder is copied verbatim into other repositories.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from compare_captures import FormatError, png_read, png_write, rgb_rows  # noqa: E402


# mp4.quality: largest difference between the MP4's error against its source at frame 0 and at frame n-1.
QUALITY_LIMIT = 0.1
# mp4.seam: the seam may jump at most this many times the jump at an internal key frame, and at least SEAM_FLOOR.
SEAM_FACTOR = 2.0
SEAM_FLOOR = 0.05


class UsageError(Exception):
    """Exit 2."""


# ---------------------------------------------------------------- images

def read_rgb(path):
    """(width, height, rows) with RGB rows, top row first."""
    w, h, channels, rows = png_read(path)
    return w, h, rgb_rows(channels, rows)


def mask_rows(rows, rect):
    """Rows with the pixels inside rect ([x, yTop, w, h], image pixels) set to zero; rect None keeps every pixel."""
    if not rect:
        return rows
    x, y, w, h = rect
    out = []
    for i, r in enumerate(rows):
        if y <= i < y + h:
            b = bytearray(r)
            b[3 * x:3 * (x + w)] = bytes(3 * w)
            out.append(bytes(b))
        else:
            out.append(r)
    return out


def mean_abs(a_rows, b_rows):
    total = 0
    count = 0
    for a, b in zip(a_rows, b_rows):
        total += sum(map(abs, map(int.__sub__, a, b)))
        count += len(a)
    return total / count if count else 0.0


def differing_fraction(a_rows, b_rows):
    differing = 0
    pixels = 0
    for a, b in zip(a_rows, b_rows):
        n = len(a) // 3
        pixels += n
        if a == b:
            continue
        for i in range(0, len(a), 3):
            if a[i:i + 3] != b[i:i + 3]:
                differing += 1
    return differing / pixels if pixels else 0.0


# ---------------------------------------------------------------- ffmpeg

def tool(name):
    path = shutil.which(name)
    if path is None:
        raise UsageError(f"{name} not found on PATH (needed for the MP4 checks)")
    return path


def probe(mp4):
    """(codec, width, height, frames) of the first video stream, frames counted by decoding."""
    result = subprocess.run(
        [tool("ffprobe"), "-v", "error", "-count_frames", "-select_streams", "v:0",
         "-show_entries", "stream=codec_name,width,height,nb_read_frames", "-of", "json", mp4],
        capture_output=True, text=True)
    if result.returncode != 0:
        raise UsageError(f"ffprobe failed on {mp4}: {result.stderr.strip()}")
    streams = json.loads(result.stdout).get("streams") or []
    if not streams:
        raise UsageError(f"no video stream in {mp4}")
    s = streams[0]
    return s.get("codec_name"), int(s.get("width", 0)), int(s.get("height", 0)), int(s.get("nb_read_frames", 0))


def key_frames(mp4):
    """Indices of the key frames of the first video stream, in presentation order."""
    result = subprocess.run(
        [tool("ffprobe"), "-v", "error", "-select_streams", "v:0", "-show_entries", "frame=key_frame",
         "-of", "csv=p=0", mp4],
        capture_output=True, text=True)
    if result.returncode != 0:
        raise UsageError(f"ffprobe failed on {mp4}: {result.stderr.strip()}")
    flags = [line.strip().split(",")[0] for line in result.stdout.splitlines() if line.strip()]
    return [i for i, flag in enumerate(flags) if flag == "1"]


def mp4_frame(mp4, index, width, height):
    """Frame index of the MP4 as RGB rows, top row first."""
    result = subprocess.run(
        [tool("ffmpeg"), "-v", "error", "-i", mp4, "-vf", f"select=eq(n\\,{index})", "-fps_mode", "passthrough",
         "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"],
        capture_output=True)
    stride = 3 * width
    if result.returncode != 0 or len(result.stdout) != stride * height:
        raise UsageError(f"cannot decode frame {index} of {mp4}: {result.stderr.decode('utf-8', 'replace').strip()}")
    data = result.stdout
    return [data[i * stride:(i + 1) * stride] for i in range(height)]


# ---------------------------------------------------------------- checks

class Report:
    def __init__(self):
        self.lines = []
        self.ok = True

    def check(self, name, passed, value):
        self.lines.append(f"{'PASS' if passed else 'FAIL'} {name} {value}")
        self.ok &= bool(passed)

    def finish(self):
        self.lines.append("RESULT PASS" if self.ok else "RESULT FAIL")
        print("\n".join(self.lines))
        return 0 if self.ok else 1


def check_mp4_basics(report, mp4, frames, size):
    codec, w, h, n = probe(mp4)
    report.check("mp4.codec", codec == "h264", codec)
    report.check("mp4.size", w == size and h == size, f"{w}x{h}")
    report.check("mp4.frames", n == frames, f"{n} of {frames}")
    return codec == "h264" and w == size and h == size and n == frames


def check_seam(report, mp4, m0, mlast, keys, n, size, rect, qualifies):
    """mp4.seam: the jump from frame n-1 to frame 0 against the smallest jump at a qualifying internal key frame."""
    seam = mean_abs(mask_rows(m0, rect), mask_rows(mlast, rect))
    reference = None
    for k in keys:
        if k <= 0 or k >= n or not qualifies(k):
            continue
        jump = mean_abs(mask_rows(mp4_frame(mp4, k - 1, size, size), rect), mask_rows(mp4_frame(mp4, k, size, size), rect))
        if reference is None or jump < reference[1]:
            reference = (k, jump)
    if reference is None:
        report.check("mp4.seam", False, f"mean_abs {seam:.4f}; no qualifying internal key frame to compare with")
        return
    limit = max(SEAM_FACTOR * reference[1], SEAM_FLOOR)
    report.check("mp4.seam", seam <= limit,
                 f"mean_abs {seam:.4f}, smallest internal key frame jump {reference[1]:.4f} at frame {reference[0]}, "
                 f"limit {limit:.4f} (max({SEAM_FACTOR} x internal, {SEAM_FLOOR}))")


def check_expect(report, mp4, frames, size, rect):
    """expect: codec, size, frame count, key frame 0 and, from the decoded video alone, the seam."""
    if not check_mp4_basics(report, mp4, frames, size):
        return
    keys = key_frames(mp4)
    report.check("mp4.keyframe0", bool(keys) and keys[0] == 0, f"key frames {keys[:6]}{' ...' if len(keys) > 6 else ''}")
    m0 = mp4_frame(mp4, 0, size, size)
    mlast = mp4_frame(mp4, frames - 1, size, size)
    # Without source frames, every internal key frame qualifies; the smallest jump is one inside a hold, where the
    # source does not move and every change is the encoder's.
    check_seam(report, mp4, m0, mlast, keys, frames, size, rect, lambda k: True)


def check_loop(folder, mp4, report):
    try:
        with open(os.path.join(folder, "media.json"), encoding="utf-8") as f:
            media = json.load(f)
    except (OSError, ValueError) as e:
        raise UsageError(f"cannot read media.json in {folder}: {e}")
    loop = media.get("loop")
    if not loop:
        raise UsageError(f"media.json in {folder} has no loop")
    n = int(loop["frames"])
    fps = int(loop["fps"])
    size = int(media["size"])
    rect = loop.get("progressRect")
    loop_dir = os.path.join(folder, loop["folder"])

    # 1. frame files
    expected = {f"frame_{k:05d}.png" for k in range(n)}
    present = {name for name in os.listdir(loop_dir) if name.startswith("frame_") and name.endswith(".png")}
    missing = sorted(expected - present)
    extra = sorted(present - expected)
    report.check("frames", not missing and not extra,
                 f"{len(present)} of {n}" + (f", missing {missing[:3]}" if missing else "") + (f", extra {extra[:3]}" if extra else ""))

    w0, h0, first = read_rgb(os.path.join(loop_dir, "frame_00000.png"))
    report.check("frame.size", w0 == size and h0 == size, f"{w0}x{h0}")

    # 2. wrap frame
    _, _, wrap = read_rgb(os.path.join(loop_dir, "wrap.png"))
    report.check("wrap", wrap == first, f"differing_fraction {differing_fraction(first, wrap):.6g}")

    # 3. seam between the last and the first frame
    last_name = f"frame_{n - 1:05d}.png"
    hold_base = float(media["timing"]["holdBase"])
    if hold_base * fps >= 1 and n > 1:
        _, _, last = read_rgb(os.path.join(loop_dir, last_name))
        a = mask_rows(first, rect)
        b = mask_rows(last, rect)
        report.check("seam", a == b, f"differing_fraction {differing_fraction(a, b):.6g} outside progressRect {rect}")
    else:
        report.check("seam", True, "skipped: no held base frame at the end of the loop")

    # 4. MP4
    if mp4:
        if not check_mp4_basics(report, mp4, n, size):
            return
        m0 = mp4_frame(mp4, 0, size, size)
        mlast = mp4_frame(mp4, n - 1, size, size)
        _, _, last_png = read_rgb(os.path.join(loop_dir, last_name))
        keys = key_frames(mp4)
        report.check("mp4.keyframe0", bool(keys) and keys[0] == 0, f"key frames {keys[:6]}{' ...' if len(keys) > 6 else ''}")

        # The loop must look the same at both ends: frame 0 and frame n-1 as close to their sources as each other.
        error_first = mean_abs(m0, first)
        error_last = mean_abs(mlast, last_png)
        report.check("mp4.quality", abs(error_first - error_last) <= QUALITY_LIMIT,
                     f"error against source: frame 0 {error_first:.4f}, frame {n - 1} {error_last:.4f} (difference limit {QUALITY_LIMIT})")

        # The jump at the seam, compared with the jump the encoder makes at an internal key frame between two
        # identical source frames (where the source does not move, so every change is the encoder's).
        def identical_sources(k):
            _, _, before = read_rgb(os.path.join(loop_dir, f"frame_{k - 1:05d}.png"))
            _, _, at = read_rgb(os.path.join(loop_dir, f"frame_{k:05d}.png"))
            return mask_rows(before, rect) == mask_rows(at, rect)

        check_seam(report, mp4, m0, mlast, keys, n, size, rect, identical_sources)
        upright = error_first
        flipped = mean_abs(m0, list(reversed(first)))
        report.check("mp4.first", upright <= 8.0, f"mean_abs {upright:.4f} against PNG frame 0 (limit 8.0)")
        report.check("mp4.orientation", upright < flipped, f"upright {upright:.4f}, flipped {flipped:.4f}")


# ---------------------------------------------------------------- self test

def selftest():
    report = Report()
    with tempfile.TemporaryDirectory() as tmp:
        def frame_rows(shade, bar):
            rows = []
            for y in range(8):
                r = bytearray()
                for x in range(8):
                    r += bytes((shade, 100, 200)) if y < 7 else bytes((bar, bar, bar))
                rows.append(bytes(r))
            return rows

        def make(name, wrap_shade, last_shade):
            folder = os.path.join(tmp, name)
            loop_dir = os.path.join(folder, "loop-hero-8")
            os.makedirs(loop_dir)
            shades = [50, 90, 130, last_shade]
            for k, shade in enumerate(shades):
                png_write(os.path.join(loop_dir, f"frame_{k:05d}.png"), 8, 8, 3, frame_rows(shade, k * 60))
            png_write(os.path.join(loop_dir, "wrap.png"), 8, 8, 3, frame_rows(wrap_shade, 0))
            media = {
                "format": "terrain-staging-media/1", "size": 8,
                "timing": {"blendIn": 1, "holdFeature": 1, "blendOut": 1, "holdBase": 1, "ease": "Smootherstep", "loopSeconds": 4},
                "loop": {"fps": 1, "frames": 4, "folder": "loop-hero-8", "wrapMatchesFirst": True, "progressRect": [0, 7, 8, 1]},
            }
            with open(os.path.join(folder, "media.json"), "w", encoding="utf-8") as f:
                json.dump(media, f)
            return folder

        good = Report()
        check_loop(make("good", 50, 50), None, good)
        report.check("selftest.good", good.ok, "; ".join(good.lines))

        bad_wrap = Report()
        check_loop(make("bad-wrap", 51, 50), None, bad_wrap)
        report.check("selftest.bad_wrap", not bad_wrap.ok and any(l.startswith("FAIL wrap") for l in bad_wrap.lines), "wrap difference caught")

        bad_seam = Report()
        check_loop(make("bad-seam", 50, 52), None, bad_seam)
        report.check("selftest.bad_seam", not bad_seam.ok and any(l.startswith("FAIL seam") for l in bad_seam.lines), "seam difference caught")

        missing = Report()
        folder = make("missing", 50, 50)
        os.remove(os.path.join(folder, "loop-hero-8", "frame_00002.png"))
        try:
            check_loop(folder, None, missing)
        except FormatError:
            pass
        report.check("selftest.missing_frame", any(l.startswith("FAIL frames") for l in missing.lines), "missing frame caught")
    return report.finish()


# ---------------------------------------------------------------- main

def main(argv):
    if argv == ["--selftest"]:
        return selftest()
    parser = argparse.ArgumentParser(description="Check a one-loop staging capture and its MP4.")
    sub = parser.add_subparsers(dest="command")
    p_loop = sub.add_parser("loop", help="check a capture folder with a loop")
    p_loop.add_argument("folder")
    p_loop.add_argument("--mp4")
    p_diff = sub.add_parser("diff", help="mean absolute difference of two PNGs")
    p_diff.add_argument("a")
    p_diff.add_argument("b")
    p_expect = sub.add_parser("expect", help="codec, size and frame count of an MP4")
    p_expect.add_argument("mp4")
    p_expect.add_argument("--frames", type=int, required=True)
    p_expect.add_argument("--size", type=int, required=True)
    p_expect.add_argument("--progress-rect", help="x,yTop,width,height of the overlay's progress bar, left out of the seam test")
    try:
        args = parser.parse_args(argv)
    except SystemExit as e:
        return 2 if e.code else 0
    try:
        if args.command == "loop":
            report = Report()
            check_loop(args.folder, args.mp4, report)
            return report.finish()
        if args.command == "diff":
            wa, ha, ra = read_rgb(args.a)
            wb, hb, rb = read_rgb(args.b)
            if (wa, ha) != (wb, hb):
                raise UsageError(f"sizes differ: {wa}x{ha} and {wb}x{hb}")
            print(f"mean_abs {mean_abs(ra, rb):.6g} differing_fraction {differing_fraction(ra, rb):.6g}")
            return 0
        if args.command == "expect":
            rect = None
            if args.progress_rect:
                try:
                    rect = [int(v) for v in args.progress_rect.split(",")]
                except ValueError:
                    rect = []
                if len(rect) != 4:
                    raise UsageError("--progress-rect needs x,yTop,width,height")
            report = Report()
            check_expect(report, args.mp4, args.frames, args.size, rect)
            return report.finish()
        parser.print_usage()
        return 2
    except (UsageError, FormatError, OSError) as e:
        print(f"error: {e}")
        return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
