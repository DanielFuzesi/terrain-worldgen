# Terrain staging

This folder holds the shared staging of every terrain module demo: background, lighting, camera framing, turntable, colour ramp and capture poses, plus the capture tool. Every demo that uses it looks the same and can be captured and compared the same way.

## Copy this folder

Copy `Assets/TerrainStaging` from terrain-base verbatim, with every `.meta` file, to `Assets/TerrainStaging` of the other project (same path, so shader includes and GUIDs match):

```
rm -rf <repo>/Assets/TerrainStaging
cp -r <terrain-base>/Assets/TerrainStaging/. <repo>/Assets/TerrainStaging/
```

Never edit the copy. Staging changes are made in terrain-base and copied everywhere again. The folder needs URP 17.3 and `com.unity.modules.imageconversion` (PNG encoding) in the project manifest.

It contains `STAGING.md`, `TerrainStaging.asset` (the values below), `StagingRig.prefab`, `Scripts/` (assembly `DanielFuzesi.Terrain.Staging`: profile, pose, rig, capture source interface, capture), `Shaders/StagingColourRamp.hlsl`, `Editor/` (assembly `DanielFuzesi.Terrain.Staging.Editor`: capture player build) and `Tools~/compare_captures.py` (not imported by Unity).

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

Per module:

- quadtree (endless terrain, keeps the LOD tint): rig with `frameCamera` off and `rotateSubject` off; the fly camera script sits on `Staging Camera` and does nothing while `StagingRig.CaptureActive` is true; `subject` is an empty anchor at a fixed spot so the capture poses are fixed; `TerrainLeafDebug.shader` takes its base colours from `staging_ramp_albedo` and shading from `staging_shade`, with the LOD tint on top.
- worldgen (keeps its biome pastels): `subject` is the Floating Patch, `subjectSize` 8000; `PatchOrbitCamera` is removed (the rig turns the patch instead); the patch shader keeps the biome vertex colours as albedo and uses `staging_shade` with mesh normals in place of the baked hillshade.
- material (keeps its textures): `subject` is the patch, `subjectSize` its width; its shader keeps texture albedo and its own URP lighting, lit by `Staging Sun`; the colour ramp does not apply.
