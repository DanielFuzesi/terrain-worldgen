# Quadtree Bridge sample

Endless terrain: Terrain Quadtree draws it and the worldgen height kernel fills each leaf through `QuadtreeWorldgenSource`.

## Requirements

Terrain Quadtree, added with its own Git URL (Unity does not resolve Git dependencies between packages):

    https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.3.0

## Run

1. Open `QuadtreeBridge.unity` in this folder and press Play (or Window > Terrain > Worldgen > Getting Started > Open Quadtree Bridge sample). The seeds change every Play session.
2. To change the terrain, open Tools > Terrain Noise Editor, set its Settings Asset field to this sample's `NoiseSettingsData` and press Generate. It also rewrites `Generated/TerrainHeights.compute`.

`Quadtree Terrain` holds the `LinearQuadTreeManager` and the `QuadtreeWorldgenSource` (Heights Compute: `Generated/TerrainHeights.compute`); the scene also has a `Seed Manager`. The leaves use the quadtree's Leaf Debug shader; Terrain Material shades them fully. The manager uses K 2; the full demo world uses K 8, which splits the leaves more finely near the camera.
