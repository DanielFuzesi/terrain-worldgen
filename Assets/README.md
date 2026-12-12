# Terrain Worldgen demo project

Terrain Worldgen generates terrain on the GPU from a simple climate model: elevation, temperature and humidity noise pick landforms and blend mountains, plains and desert, and an erosion filter cuts gullies into the slopes. You edit one settings asset in the Terrain Noise Editor, and its Generate button writes the matching shader definitions into your project.

## Run the demo

1. Open this folder in Unity 6000.3.8f1 (URP 17.3 is set up).
2. Open `Assets/DemoStaged/FloatingPatchStaged.unity` and press Play.

An 8 km patch is generated from `Assets/Demo/NoiseSettingsData.asset` and turns slowly. Every 10 seconds it fades from the plain geology in one colour (Base) to the generated biomes with erosion (Feature) and back. To change the terrain, select the settings asset, open Tools > Terrain Noise Editor and press Generate.

## Add Terrain Worldgen to a project

Requirements: Unity 6000.3, URP 17.3, a GPU with compute shaders. It needs no other terrain module.

1. In the Package Manager choose + > Install package from git URL and add:

       https://github.com/DanielFuzesi/terrain-worldgen.git?path=/Packages/com.danielfuzesi.terrain.worldgen#v0.2.0

2. Import the Floating Patch sample with Open demo scene below, or create settings with Assets > Create > Terrain > Noise Settings Data.
3. Open a scene with a terrain that implements `IWorldgenHost`, such as the sample's Floating Patch or a Quadtree Worldgen Source: Generate reads its maximum height.
4. Select the settings asset, open Tools > Terrain Noise Editor, edit the layers, landforms and biomes, and press Generate. It writes the shader definitions into the `Generated` folder next to the asset.
5. Sample the terrain with the `SampleTerrain` kernel of the generated `TerrainNoiseSampling.compute`, as the sample's `WorldgenPatchDemo` does.

With Terrain Quadtree (optional), add it with its own URL too (Unity does not resolve Git dependencies between packages):

    https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.3.0

With Terrain Quadtree: put Quadtree Worldgen Source on the Linear Quad Tree Manager's GameObject, set its Heights Compute to the generated `TerrainHeights.compute`, and add a Seed Manager to the scene. The Quadtree Bridge sample is a working setup.

Window > Terrain > Worldgen > Getting Started shows these steps, copies the URLs and opens the samples.

Screenshots and videos: `Assets/TerrainStaging/STAGING.md`, section "Media capture".
