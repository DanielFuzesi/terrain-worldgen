# Floating Patch sample

An 8 km terrain patch generated on the GPU from this sample's settings, coloured by biome and turning slowly. It needs no other terrain package.

## Open and run

1. Package Manager > Terrain Worldgen > Samples > Floating Patch > Import.
2. Open `FloatingPatch.unity` in the imported folder and press Play.

While it plays, `Feature Blend` on `Floating Patch` fades the terrain: 0 shows the plain geology (the elevation layer and the landforms before any biome acts) in one colour, 1 the generated terrain with its biome colours and erosion. Only the shader changes; nothing is regenerated.

`Demo Look` holds the background, light, camera and turntable values, so the sample needs no other folder. The repository's demo project (https://github.com/DanielFuzesi/terrain-worldgen) adds the shared staging under `Assets/TerrainStaging`: the looping Base to Feature animation and a square screenshot and video capture tool.

## Change the terrain

Select `NoiseSettingsData`, open Tools > Terrain Noise Editor, edit and press Generate. It rewrites the files in `Generated/` and the patch regenerates in Play mode.

## Use it in your project

Install the package from its Git URL (see the repository README). `WorldgenPatchDemo` shows the minimum: dispatch `SampleTerrain` of the generated `TerrainNoiseSampling.compute` and read the heights, normals and biome weights back. `Shaders/PatchGeology.compute` samples the geology alone.
