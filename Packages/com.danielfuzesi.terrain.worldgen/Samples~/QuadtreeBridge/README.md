# Quadtree Bridge sample

Endless terrain: Terrain Quadtree draws it and takes each leaf's height, normal, climate, erosion and biome weights from the worldgen height kernel through `QuadtreeWorldgenSource`. The camera flies straight over it.

## Requirements

Terrain Quadtree, installed before this sample from its own Git URL (Unity does not resolve Git dependencies between packages):

    https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.1.0

With it installed, the bridge assembly `DanielFuzesi.Terrain.Worldgen.Quadtree` compiles.

## Open and run

1. Package Manager > Terrain Worldgen > Samples > Quadtree Bridge > Import.
2. Open `QuadtreeBridge.unity` and press Play. The seeds change every Play session (`Seed Manager`).

The scene: `Quadtree Terrain` (`LinearQuadTreeManager` with `QuadtreeWorldgenSource`, whose `heightsCompute` is `Generated/TerrainHeights.compute`), `Seed Manager`, `Sun`, and `Main Camera` with `BridgeDemoFlyCamera`. The leaves use the quadtree package's debug shader (`Materials/LeafDebug.mat`); Terrain Material shades them fully.

## Change the terrain

Select `NoiseSettingsData`, open Tools > Terrain Noise Editor and press Generate. With Terrain Quadtree installed it also writes `Generated/TerrainHeights.compute`.

The Base to Feature animation and the capture tool belong to the repository's Floating Patch demo project, which does not use the quadtree.
