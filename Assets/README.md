# Terrain Worldgen demo project

This Unity project holds the Terrain Worldgen package (`Packages/com.danielfuzesi.terrain.worldgen`) and one demo scene.

## Open and run the demo

1. Open this folder in Unity 6000.3.8f1 (URP 17.3).
2. Open `Assets/DemoStaged/FloatingPatchStaged.unity` and press Play.

An 8 km terrain patch is generated on the GPU from `Assets/Demo/NoiseSettingsData.asset` and turns slowly. A 10 second loop plays on it:

- Base: the plain geology, the height the elevation layer and the landforms give before any biome acts, in one colour.
- Feature: the generated terrain. The climate picks the biomes, the biomes scale the landforms, erosion cuts gullies into the slopes, and each biome shows its colour (mountains blue-grey, plains green, desert sand).

The patch fades from Base to Feature in 2.5 s, holds for 3 s, fades back in 2.5 s and holds for 2 s. The fade runs in the patch shader; the terrain is generated once. Timing and easing are on `Staging Rig > Staging Showcase`. Untick `Animate` there to hold one state (`Still Blend`: 0 Base, 1 Feature), and tick `Staging Showcase Overlay` to show the title, the Base and Feature labels and a progress bar.

To change the terrain, select `Assets/Demo/NoiseSettingsData.asset`, open Tools > Terrain Noise Editor and press Generate. It rewrites `Assets/Demo/Generated` and the patch regenerates.

## Capture screenshots and videos

Square images (1080 x 1080 or 2160 x 2160) and videos of exactly one loop, which repeat seamlessly. Output goes to `Captures/`, which Git ignores. From this folder, with Unity closed on this project and `Unity.exe` the 6000.3.8f1 editor:

1. Build the capture player (or Tools > Terrain Staging > Build Capture Player):
   `Unity.exe -batchmode -quit -buildTarget Win64 -projectPath . -executeMethod DanielFuzesi.Terrain.Staging.Editor.StagingCaptureBuild.BuildCapturePlayer -captureScene Assets/DemoStaged/FloatingPatchStaged.unity -capturePlayerOut Builds/Capture/TerrainWorldgenCapture.exe`
2. Stills of Base and Feature: `Builds/Capture/TerrainWorldgenCapture.exe -mediaOut Captures/shots -mediaMode shots -mediaBlends 0,1 -screen-fullscreen 0 -screen-width 1080 -screen-height 1080` (add `-mediaSize 2160 -mediaSupersample 1` for 2160 x 2160).
3. One loop with the overlay, as 300 frames: `Builds/Capture/TerrainWorldgenCapture.exe -mediaOut Captures/loop -mediaMode loop -mediaOverlay 1 -screen-fullscreen 0 -screen-width 1080 -screen-height 1080`
4. MP4 of the loop (or Tools > Terrain Staging > Encode Loop Frames): `Unity.exe -batchmode -projectPath . -executeMethod DanielFuzesi.Terrain.Staging.Editor.StagingMediaEncode.EncodeBatch -encodeFrames Captures/loop/loop-hero-1080 -encodeFps 30`. The frames are encoded twice and ffmpeg keeps the second pass, so the video has no seam: this needs ffmpeg on PATH (or `-encodeFfmpeg <path to ffmpeg.exe>`), and the loop must last a whole number of seconds.
5. Check that it loops: `python "Assets/TerrainStaging/Tools~/check_loop.py" loop Captures/loop --mp4 Captures/loop/loop-hero-1080.mp4` (needs ffmpeg and ffprobe). The last line must be `RESULT PASS`.

In an open editor, Tools > Terrain Staging > Record One Loop (Recorder) records the same loop with Unity Recorder to `Captures/recorder/loop-hero-1080.mp4` (also needs ffmpeg). A player build rewrites a few settings files (URP asset, project settings); discard those changes before committing. The README image is `shot-hero-blend100-1080.png` from step 2 (1080 x 1080, Feature, no overlay). All options, files and exit codes: `Assets/TerrainStaging/STAGING.md`.

## Use Terrain Worldgen in another project

Requirements: Unity 6000.3, URP 17.3, a GPU with compute shaders.

1. Package Manager > + > Install package from git URL: `https://github.com/DanielFuzesi/terrain-worldgen.git?path=/Packages/com.danielfuzesi.terrain.worldgen#v0.1.0`. It needs no other terrain package.
2. Create the settings with Assets > Create > Terrain > Noise Settings Data, or start from the Floating Patch sample (Package Manager > Terrain Worldgen > Samples).
3. Open a scene with a terrain that implements `IWorldgenHost` (the sample's `WorldgenPatchDemo`, or the quadtree bridge below): Generate reads its maximum height.
4. Tools > Terrain Noise Editor: edit the layers, landforms and biomes, then press Generate. It writes `TerrainNoiseDefinitions.cginc`, `TerrainNoiseSampling.compute` and `TerrainNoiseValidation.compute` into the asset's generated folder (`Generated` next to the asset by default).
5. Sample the terrain with the kernel `SampleTerrain` of the generated `TerrainNoiseSampling.compute`, as `WorldgenPatchDemo` does.

Batch: `-executeMethod DanielFuzesi.Terrain.Worldgen.Editor.TerrainNoiseBatch.GenerateBatch -noiseSettings <asset> -terrainScene <scene>`; `CheckBatch` with the same arguments exits 1 when a generated file is out of date. Tools > Terrain holds the validation tools.

With Terrain Quadtree (optional): install it first with `https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.1.0` (Unity does not resolve Git dependencies between packages). The bridge assembly then compiles and Generate also writes `TerrainHeights.compute`. Put `QuadtreeWorldgenSource` on the `LinearQuadTreeManager` object (or in its `heightSource` field) with `heightsCompute` set to the generated `TerrainHeights.compute`, and add a `SeedManager`. The Quadtree Bridge sample is a working setup.

## Folders

- `Assets/Demo`: the patch (`WorldgenPatchDemo`, shaders, material, settings, generated files). The Floating Patch sample has the same files plus its own scene and `DemoLook`; change both together.
- `Assets/DemoStaged`: the demo scene.
- `Assets/DemoTools`: `WorldgenStagingLink`, which connects the patch to the staging (capture readiness and the Base to Feature blend).
- `Assets/Editor`: `WorldgenDemoSceneBuilder` (rebuilds the scene: `-executeMethod WorldgenDemoSceneBuilder.Build`) and `WorldgenShowcaseCheck` (checks the showcase wiring: `-executeMethod WorldgenShowcaseCheck.Run`).
- `Assets/TerrainStaging`: the shared staging, copied unchanged; do not edit it here.
