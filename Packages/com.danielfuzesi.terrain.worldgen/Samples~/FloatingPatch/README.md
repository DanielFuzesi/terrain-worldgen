# Floating Patch sample

An 8 km terrain patch generated on the GPU from this sample's settings, coloured by biome and turning slowly. It needs no other terrain package.

## Run

1. Use a project with URP 17.3 as the active render pipeline and linear colour space.
2. Open `FloatingPatch.unity` in this folder and press Play. Window > Terrain > Worldgen > Getting Started > Open demo scene imports this sample and opens it.

While it plays, Feature Blend on `Floating Patch` fades from the plain geology (0) to the generated biomes with erosion (1).

## Change the terrain

Open Tools > Terrain Noise Editor, set its Settings Asset field to this sample's `NoiseSettingsData`, edit and press Generate. It rewrites `Generated/` and the patch regenerates.

## Use it in your project

`WorldgenPatchDemo` shows the minimum: dispatch `SampleTerrain` of the generated `TerrainNoiseSampling.compute` and read the heights, normals and biome weights back.
