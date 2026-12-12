# Terrain Worldgen demo project

Terrain Worldgen generates terrain on the GPU from a simple climate model: elevation, temperature and humidity noise pick landforms and blend mountains, plains and desert, and an erosion filter cuts gullies into the slopes. You edit one settings asset in the Terrain Noise Editor, and its Generate button writes the matching shader definitions into your project.

## Run the demo

1. Open this folder in Unity 6000.3.8f1 (URP 17.3 is set up).
2. Open `Assets/DemoStaged/FloatingPatchStaged.unity` and press Play.

An 8 km patch is generated from `Assets/Demo/NoiseSettingsData.asset` and turns slowly. Every 10 seconds it fades from the plain geology in one colour (Base) to the generated biomes with erosion (Feature) and back. To change the terrain, open Tools > Terrain Noise Editor, set its Settings Asset field to `Assets/Demo/NoiseSettingsData.asset` and press Generate.

## Add Terrain Worldgen to a project

Requirements: Unity 6000.3, URP 17.3, a GPU with compute shaders. It needs no other terrain module.

1. In the Package Manager choose + > Install package from git URL and add:

       https://github.com/DanielFuzesi/terrain-worldgen.git?path=/Packages/com.danielfuzesi.terrain.worldgen#v0.2.0

2. Import the Floating Patch sample (Package Manager > Terrain Worldgen > Samples, or Open demo scene in Window > Terrain > Worldgen > Getting Started), or create settings with Assets > Create > Terrain > Noise Settings Data. The demo world comes from the NoiseSettingsData of the Floating Patch and Quadtree Bridge samples (the same settings).
3. Open a scene with a terrain that Generate can read its maximum height from: the sample's Floating Patch, or a Linear Quad Tree Manager with a Quadtree Worldgen Source (below). Generate clamps the layer heights to that maximum.
4. Open Tools > Terrain Noise Editor, set its Settings Asset field to your settings asset, edit the layers, landforms and biomes, and press Generate. It writes the shader definitions into the `Generated` folder next to the asset.
5. Sample the terrain with the `SampleTerrain` kernel of the generated `TerrainNoiseSampling.compute`, as the sample's `WorldgenPatchDemo` does.

## With Terrain Quadtree (optional)

Unity does not resolve Git dependencies between packages, so Terrain Quadtree is added with its own URL:

    https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.3.0

Add Terrain Quadtree with its Git URL above. Quickest route: open the Quadtree Bridge sample (Window > Terrain > Worldgen > Getting Started > Open Quadtree Bridge sample), save the scene under your own name, and set the Linear Quad Tree Manager's K to 8 and Instanced Material to your terrain material. Unchanged, the sample needs no Generate: its Generated files are current.

### Or build it by hand

1. Set up Terrain Quadtree's scene (Window > Terrain > Quadtree > Getting Started) with the full demo world's manager values: Quad Tree Size 16000, Max Terrain Height 3500, K 8, Max Level 4, Recenter LOD 3, Chunk Nx N Size Medium and Buffer Sizing Factor 1.
2. Add Quadtree Worldgen Source to the manager's GameObject and set the manager's Height Source to it; it replaces Analytic Height Source, which you can remove. Its Heights Compute can stay empty for now.
3. With this scene open, press Generate in the Terrain Noise Editor: it also writes `TerrainHeights.compute` into the Generated folder next to the settings asset. Set the source's Heights Compute to that file. Press Generate again only after changing the settings asset or Max Terrain Height.
4. Add the Seed Manager component to any GameObject. It picks new seeds every Play session and has no setting to fix them yet, so the demo world's seed root 104729 can only be reproduced in code.

Window > Terrain > Worldgen > Getting Started shows these steps, copies the URLs and opens the demo scene.

Screenshots and videos: `Assets/TerrainStaging/STAGING.md`, section "Media capture".
