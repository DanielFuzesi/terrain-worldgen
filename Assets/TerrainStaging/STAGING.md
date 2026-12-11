# Terrain staging

This folder holds the shared staging of every terrain module demo: background, lighting, camera framing, turntable, colour ramp and capture poses, plus the comparison capture, the base-to-feature showcase animation with its overlay, and the square media capture for screenshots and videos. Every demo that uses it looks the same and can be captured and compared the same way.

## Copy this folder

Copy `Assets/TerrainStaging` from terrain-base verbatim, with every `.meta` file, to `Assets/TerrainStaging` of the other project (same path, so shader includes and GUIDs match):

```
rm -rf <repo>/Assets/TerrainStaging
cp -r <terrain-base>/Assets/TerrainStaging/. <repo>/Assets/TerrainStaging/
```

Never edit the copy. Staging changes are made in terrain-base and copied everywhere again. The folder needs URP 17.3 and `com.unity.modules.imageconversion` (PNG encoding) in the project manifest. `com.unity.recorder` 5.1.8 is optional: it enables the Recorder menu (`Editor/Recorder/`), which compiles only when the package is installed.

It contains:

- `STAGING.md`, `TerrainStaging.asset` (the values below), `StagingRig.prefab` (with the `Staging Showcase` child);
- `Scripts/` (assembly `DanielFuzesi.Terrain.Staging`): profile, pose, rig, capture source interface, comparison capture (`StagingCapture`), showcase timing (`StagingShowcaseTiming`), the showcase interfaces (`IStagingShowcaseTarget`, `IStagingShowcaseViews`), the showcase (`StagingShowcase`), its overlay (`StagingShowcaseOverlay`) and the media capture (`StagingMediaCapture`);
- `Shaders/`: `StagingColourRamp.hlsl` and `StagingOverlay.shader`;
- `Fonts/`: Libre Franklin Regular and SemiBold with their licence, `OFL.txt` (SIL Open Font License 1.1), and a `.gitattributes` that keeps `OFL.txt` byte for byte;
- `Editor/` (assembly `DanielFuzesi.Terrain.Staging.Editor`): capture player build, MP4 encoding (`StagingMediaEncode`), showcase setup of the rig prefab (`StagingShowcaseSetup`);
- `Editor/Recorder/` (assembly `DanielFuzesi.Terrain.Staging.Recorder.Editor`, only with `com.unity.recorder` installed): the Recorder menu;
- `Tests/Editor/` (assembly `DanielFuzesi.Terrain.Staging.Tests.Editor`): Edit Mode tests of the showcase and overlay;
- `Tools~/compare_captures.py` and `Tools~/check_loop.py` (not imported by Unity).

## Values

Every value is the C# default in `Scripts/TerrainStagingProfile.cs` and the value in `TerrainStaging.asset`. Colours are sRGB and reach shaders as linear values. S is the subject size set on the rig in each scene (4096 m in terrain-base).

### Background and ambient

| Field | Value |
|---|---|
| `backgroundColour` (camera clear colour, solid) | (0.79, 0.83, 0.86), 8-bit about (201, 212, 219), #C9D4DB |
| `ambientColour` (flat ambient light) | (0.79, 0.83, 0.86), #C9D4DB |
| skybox, fog | none, off (fixed in code) |

### Sun

| Field | Value |
|---|---|
| `sunEuler` (directional light rotation) | (50, 130, 0) degrees: light from the north-west, 50 degrees above the horizon |
| `sunColour` | (1.00, 0.97, 0.92), 8-bit about (255, 247, 235), #FFF7EB |
| `sunIntensity` | 1.0 |
| shadows | none (fixed in code) |

### Shading

| Field | Value |
|---|---|
| `shadeMin` | 0.62 (shade where N.L = 0) |
| `shadeMax` | 1.04 (shade where N.L = 1) |

Lit colour = albedo * sun colour * sun intensity * lerp(shadeMin, shadeMax, saturate(dot(N, L))). The chunk shader passes URP's main light colour, which already includes the intensity.

### Camera

| Field | Value |
|---|---|
| `fieldOfView` | 30 degrees, vertical |
| `squareFieldOfView` | 40 degrees, vertical, for square (1:1) media captures |
| `nearClipInSubjectSizes` | 0.0025 (10.24 m at S = 4096) |
| `farClipInSubjectSizes` | 10 (40960 m at S = 4096) |
| anti-aliasing | SMAA, quality High (fixed in code) |
| post-processing | on, with the project's default volume profile and no overrides (fixed in code) |
| `heroPose` | name "hero", yaw 225 degrees, pitch 28 degrees, distance 2.5 S, target height 0.05 S |

### Turntable

| Field | Value |
|---|---|
| `turntableDegreesPerSecond` | 3 degrees per second (one turn in 120 s), about world Y through the subject |
| `turntableStartDegrees` | 0 degrees |

### Colour ramp

| Field | Value |
|---|---|
| `lowColour` at `lowHeight` | (184, 216, 168), #B8D8A8, at 0 m |
| `highColour` at `highHeight` | (206, 222, 170), #CEDEAA, at 650 m |
| `rockColour` | (190, 194, 200), #BEC2C8 |
| `rockSlopeStart`, `rockSlopeFull` | normal Y 0.84 (33 degrees) to 0.72 (44 degrees) |
| `snowColour` | (246, 247, 250), #F6F7FA |
| `snowStartHeight`, `snowFullHeight` | 950 m to 1100 m |
| `snowSlopeSteep`, `snowSlopeFlat` | no snow where normal Y is below 0.55 (57 degrees), full snow above 0.75 (41 degrees) |
| `sideColour` (slab walls and floor) | (204, 209, 214), #CCD1D6 |

Albedo: green from `lowColour` to `highColour` by height (smoothstep), then rock by slope, then snow where both height and flatness allow it (see `staging_ramp_albedo`). staging_ramp_albedo expects a large-scale normal (slope measured over about 250 m), not the per-texel normal. The terrain-base chunk shader measures it over 16 texels (128 m) on each side; shading with `staging_shade` keeps the per-texel normal.

### Capture

| Field | Value |
|---|---|
| `captureWidth`, `captureHeight` | 1920 x 1080 pixels |
| `captureWarmupFrames` | 30 frames at each pose (`Time.captureFramerate` 60) |
| `capturePoses` (name, yaw, pitch, distance, target height) | hero 225, 28, 2.5, 0.05; opposite 45, 28, 2.5, 0.05; top 180, 89, 2.5, 0.00; low 270, 12, 2.1, 0.10 |

## Pose geometry

For a pose with yaw, pitch (degrees), distance and target height (in subject sizes S):

- target = subject position + (0, targetHeight * S, 0)
- direction = (sin yaw * cos pitch, sin pitch, cos yaw * cos pitch)
- camera position = target + direction * distance * S
- camera rotation = `Quaternion.LookRotation(target - position, Vector3.up)`

Yaw 225 puts the camera south-west of the subject, looking north-east across a corner. The hero pose at S = 4096 puts the camera at about (-6393.2, 5012.2, -6393.2).

## Shader globals

`StagingRig.Apply()` sets these global shader properties; `Shaders/StagingColourRamp.hlsl` declares them.

| Name | Packing |
|---|---|
| `_StagingLowColour`, `_StagingHighColour`, `_StagingRockColour`, `_StagingSnowColour`, `_StagingSideColour` | float4, linear colour |
| `_StagingRampHeights` | (lowHeight, highHeight, snowStartHeight, snowFullHeight) |
| `_StagingRampSlopes` | (rockSlopeStart, rockSlopeFull, snowSlopeSteep, snowSlopeFlat) |
| `_StagingShade` | (shadeMin, shadeMax, 0, 0) |

## Capture output

Build the capture player with `DanielFuzesi.Terrain.Staging.Editor.StagingCaptureBuild.BuildCapturePlayer -capturePlayerOut <exe> [-captureScene <scene>]` (or the menu Tools > Terrain Staging > Build Capture Player) and run it with `-captureOut <folder> -screen-fullscreen 0 -screen-width 1920 -screen-height 1080`. Options: `-capturePoses name,name`, `-captureWarmupFrames n`. Exit codes: 0 done, 2 bad option, 5 error, 6 watchdog (300 s). The turntable stands still at its start angle during a capture.

| File | Content |
|---|---|
| `<pose>.png` | 1920 x 1080 RGB, 8 bits per channel, from the staging camera at that pose |
| files of capture sources | for example `<pose>.height.r32` from a heightmap (float32 little endian, metres, row-major, x east, rows south to north) |
| `capture.json` | deterministic description of the capture |
| `run.json` | `unityVersion`, `graphicsDeviceName`, `graphicsDeviceType`, `graphicsDeviceVersion`, `timeUtc`, `commandLine`; not compared |

`capture.json` keys, in order: `format` ("terrain-staging-capture/1"), `scene`, `image` (`width`, `height`, `warmupFrames`), `poses` (per pose `name`, `yaw`, `pitch`, `distance`, `targetHeight`, `cameraPosition`, `cameraRotation`, `files`), `sources` (one object per `IStagingCaptureSource`, sorted by name, as its `DescribeJson` writes it). Two runs of the same build on the same machine give identical files. Compare two capture folders with `python "Assets/TerrainStaging/Tools~/compare_captures.py" A B [--diff-dir DIR]`.

## Showcase

`StagingShowcase` (on `Staging Rig > Staging Showcase`) animates one `IStagingShowcaseTarget` from its base state (blend 0) to its feature (blend 1) and back, in a loop, in Play mode only.

| Field | Default |
|---|---|
| `blendInSeconds` | 2.5 |
| `holdFeatureSeconds` | 3 |
| `blendOutSeconds` | 2.5 |
| `holdBaseSeconds` | 2 |
| `ease` | Smootherstep (also Smoothstep, Sine; all 0 at 0, 1 at 1, flat at both ends) |
| `animate` | on |
| `stillBlend` | 1 (shown when not animating, during comparison captures and while the showcase is disabled) |

Loop order: blend in, hold feature, blend out, hold base; the loop starts at the first blend-in frame (blend 0) and lasts 10 s with the defaults. A zero-length segment is skipped, so a zero blend time is an instant switch. The blend comes from the first of these clocks that applies:

1. a held blend (`HoldBlend`, used for stills);
2. the frame clock (`BeginFrameClock(n)`, used for videos): t = (frame mod n) x loop / n, pure integer frame counting, so frame n repeats frame 0;
3. a comparison capture (`StagingRig.CaptureActive`) or `animate` off: `stillBlend`;
4. Play: time since the first update, wrapped to the loop.

In terrain-base the target is `DetailLayerShowcase` on `Terrain Chunk`: the blend scales the Detail layer's amplitude from 0 to 24 m.

The target is found once when the showcase is enabled: the `target` field, or the single `IStagingShowcaseTarget` in the loaded scenes. None or more than one: one warning and the showcase turns itself off.

The interface, for each module:

- `string ShowcaseTitle`: a constant, the module name shown by the overlay;
- `void SetFeatureBlend(float blend)`: called from `StagingShowcase.Update` (execution order -60) only when the value changes. It takes effect in the same frame (no asynchronous work), allocates nothing, depends only on the value (never on earlier calls) and never changes assets (restore in `OnDisable`). One blend may drive several effects; a toggle that cannot blend switches at 0.5;
- optional `IStagingShowcaseViews` on the same component: named still views (`ShowcaseViews`, lower case letters, digits and hyphens; `SetShowcaseView`, null or "" for the normal view) for `-mediaView`.

## Overlay

`StagingShowcaseOverlay` (same object, disabled by default) draws the module title, a Base/Feature switch and a progress bar as one mesh in front of the staging camera, so it appears in the game view, the capture player and Recorder input alike. Disabled, it costs nothing. The overlay object is on the Default layer (layers are project settings and do not travel with this folder), so while the overlay is enabled every camera that renders the Default layer sees it, not only the staging camera. Values are pixels at a 1080 pixel high image and scale with the height.

| Element | Value |
|---|---|
| panel | 40 px from the left and top edges, padding 22, #F6F7FA at alpha 0.78 |
| title | Libre Franklin SemiBold, size 34, #3F4A54 |
| gap | 14 between the title and the switch |
| switch | height 44, segments "Base" and "Feature" each text width + 2 x 18, track #DCE3E8, labels Libre Franklin Regular size 24 |
| indicator | #FFFFFF behind the active label, moves and resizes with the blend |
| labels | active #3F4A54, inactive #8C98A3, blended with the blend |
| progress bar | bottom edge, full width, height 6, track #F6F7FA at alpha 0.55, fill #93B7A0, no fill outside the frame clock and play loop |

Fonts: Libre Franklin (https://github.com/googlefonts/Libre-Franklin, commit 310b7ee), SIL Open Font License 1.1, licence in `Fonts/OFL.txt`. Projects that copy this folder add the Libre Franklin section of terrain-base's `THIRD_PARTY_NOTICES.md`.

## Media capture

`StagingMediaCapture` writes square stills and one-loop frame sequences from the capture player, dormant unless the command line has `-mediaOut`. Run the player with `-screen-fullscreen 0 -screen-width 1080 -screen-height 1080`; the images come from a render texture, not the window.

| Option | Default | Meaning |
|---|---|---|
| `-mediaOut <folder>` | | output folder (created) |
| `-mediaMode shots\|loop\|both` | both | what to write |
| `-mediaPose <name>` | hero | `heroPose` or any `capturePoses` name |
| `-mediaSize 1080\|2160` | 1080 | output square size, for stills and loops; a 2160 loop is best rendered with `-mediaSupersample 1` (300 frames of about 2 MB each) |
| `-mediaSupersample 1\|2` | 2 | render at size x n, then average 2 x 2 blocks down |
| `-mediaBlends a,b,...` | 0,1 | still blends, each 0 to 1 |
| `-mediaFps <n>` | 30 | loop frame rate, 1 to 120 |
| `-mediaOverlay 0\|1` | 0 | overlay in the images |
| `-mediaView <name>` | none | `IStagingShowcaseViews` view for the whole run |
| `-mediaWarmupFrames <n>` | `captureWarmupFrames` | frames before the first image |
| `-mediaSettleFrames <n>` | 2 | frames after each held blend before its still is read |
| `-mediaWatchdog <s>` | 900 | seconds before exit 6 |

`-mediaOut` cannot be combined with `-captureOut`. The turntable stands at its start angle, the camera uses `squareFieldOfView` at the pose.

| File | Content |
|---|---|
| `shot-<pose>[-<view>]-blend<NNN>-<size>.png` | still, NNN = round(blend x 100) |
| `loop-<pose>[-<view>]-<size>/frame_00000.png` to `frame_<n-1>.png` | one loop, n = round(loop seconds x fps), 300 with the defaults |
| `loop-<pose>[-<view>]-<size>/wrap.png` | frame n, byte-equal to frame 0 |
| `media.json` | `format` ("terrain-staging-media/1"), `scene`, `title`, `target`, `pose` (`name`, `yaw`, `pitch`, `distance`, `targetHeight`), `fieldOfView`, `size`, `supersample`, `overlay`, `view`, `timing` (`blendIn`, `holdFeature`, `blendOut`, `holdBase`, `ease`, `loopSeconds`), `shots` (`blend`, `file`), `loop` (`fps`, `frames`, `folder`, `wrapMatchesFirst`, `progressRect` [x, yTop, width, height] in image pixels or null without the overlay) |
| `run.json` | as for the comparison capture |

Exit codes: 0 done, 2 bad option, 5 error, 6 watchdog, 7 the wrap frame differs from frame 0.

Encoding: `DanielFuzesi.Terrain.Staging.Editor.StagingMediaEncode.EncodeBatch -encodeFrames <folder> [-encodeOut <file.mp4>] [-encodeFps 30] [-encodeFfmpeg <path>]` in a batch editor (or the menu Tools > Terrain Staging > Encode Loop Frames) turns every `frame_*.png` into an H.264 MP4 with Unity's built-in encoder (High profile, a key frame every second, high bit rate; B frames are not requested, but the Windows encoder writes them anyway). The encoder starts each file at a lower quality while its rate control settles, which would make the first second softer than the last and the loop pop at the seam. So the loop is encoded twice in a row and ffmpeg (from PATH, or `-encodeFfmpeg`) keeps the second pass by copying the stream from frame n on, without re-encoding. n must be a whole number of seconds so that frame n is a key frame. Exit codes 0, 2 bad option, 5 error (also when ffmpeg cannot run).

Checks: `python "Assets/TerrainStaging/Tools~/check_loop.py" loop <capture folder> [--mp4 <file>]` checks the frame files, that `wrap.png` equals frame 0, that the last frame equals frame 0 outside the progress bar, and with `--mp4` the codec, size, frame count, that frame 0 is a key frame, that frames 0 and n-1 are as close to their source frames as each other (within 0.1), that the jump from frame n-1 to frame 0 is at most twice the smallest jump at an internal key frame between two identical source frames (at least 0.05), and the orientation; `expect <file.mp4> --frames N --size S [--progress-rect x,yTop,w,h]` checks a Recorder file (codec, size, frame count, key frame 0, and the seam against the smallest jump at an internal key frame, from the decoded video alone); `diff A.png B.png` compares two images; `--selftest` checks the tool. ffmpeg and ffprobe must be on PATH for the MP4 checks.

Recorder: with `com.unity.recorder` installed and an editor open, Tools > Terrain Staging > Record One Loop (Recorder) and Record One Loop With Overlay (Recorder) record the same loop (hero pose, square view, frame clock) to `Captures/recorder/loop-hero-1080.mp4`: Recorder's camera input sets the game view to 1080 x 1080 and captures the staging camera (tagged MainCamera), without supersampling. Recorder writes frames 3 to 2n + 2 of its session (frame-interval mode, two loops in a row) and the frame clock starts on the frame Recorder writes as its frame 3; like the batch encoder, Recorder starts at a lower quality, so `StagingMediaEncode.KeepSecondPass` (ffmpeg on PATH, stream copy from frame n) keeps the second loop and the file holds exactly the n frames of one loop. In an open editor the Game view stays at the recording resolution (1080 x 1080) afterwards; set it back in the Game view's size menu. Recorder holds `Time.timeScale` at 0 until it writes its first frame; the first staging camera render with a non-zero time scale is its frame 1, which is how the menu finds that frame. This path also runs in a batch editor.

README screenshots in every module: one main image `docs/terrain-<module>.png`, 1080 x 1080 RGB under 1,000,000 bytes, from `-mediaMode shots -mediaPose hero -mediaBlends 1 -mediaSize 1080 -mediaSupersample 2 -mediaOverlay 0` (file `shot-hero-blend100-1080.png`), shrunk losslessly with `parity-tools/publish/pngshrink.py` without `--width`. At most two extra images `docs/terrain-<module>-<view or state>.png` by the same rules. Plain alt text. Videos are not committed.

## Project settings this folder expects

- URP 17.3 with a pipeline asset made by `UniversalRenderPipelineAsset.Create` with its defaults (HDR on, MSAA off, render scale 1) and a renderer with the default post-processing data.
- Linear colour space.
- The URP default volume profile without overrides.
- `com.unity.modules.imageconversion` in the manifest.

## Wiring in another repo

1. Add `StagingRig.prefab` to the scene. Delete the scene's own camera and directional light (or move the module's camera script onto `Staging Camera`).
2. On the rig instance set `subject` (the object that turns, or a fixed anchor) and `subjectSize` (metres across).
3. Shaders: `#include "Assets/TerrainStaging/Shaders/StagingColourRamp.hlsl"`, use `staging_ramp_albedo` for height and slope colours (with a large-scale normal, see Colour ramp) and `staging_shade` with URP's main light for shading.
4. Captures need no wiring: build with `StagingCaptureBuild.BuildCapturePlayer -captureScene <scene>` and run the player with `-captureOut <folder>`. A module with a heightmap implements `IStagingCaptureSource` to add raw files.
5. Implement `IStagingShowcaseTarget` on exactly one component in the scene (see Showcase); the rig's `Staging Showcase` finds it. Add `/[Cc]aptures/` to `.gitignore`.

Per module:

- quadtree (endless terrain, keeps the LOD tint): rig with `frameCamera` off and `rotateSubject` off; the fly camera script sits on `Staging Camera` and does nothing while `StagingRig.CaptureActive` is true; `subject` is an empty anchor at a fixed spot so the capture poses are fixed; `TerrainLeafDebug.shader` takes its base colours from `staging_ramp_albedo` and shading from `staging_shade`, with the LOD tint on top.
  Showcase: the LOD tint and the wireframe fade in.
- worldgen (keeps its biome pastels): `subject` is the Floating Patch, `subjectSize` 8000; `PatchOrbitCamera` is removed (the rig turns the patch instead); the patch shader keeps the biome vertex colours as albedo and uses `staging_shade` with mesh normals in place of the baked hillshade.
  Showcase: plain base terrain to the generated biomes.
- material (keeps its textures): `subject` is the patch, `subjectSize` its width; its shader keeps texture albedo and its own URP lighting, lit by `Staging Sun`; the colour ramp does not apply.
  Showcase: flat staging colours to the full material.
