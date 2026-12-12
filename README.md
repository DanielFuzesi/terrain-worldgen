# Terrain Worldgen

A Unity package that generates terrain on the GPU from a simple climate model. Elevation, temperature and humidity noise choose landforms and blend three biomes (mountains, plains and desert) smoothly, and an erosion filter cuts gullies into the slopes. A C# copy of the same maths drives editor previews and validation.

What it does:

- One settings asset (Assets > Create > Terrain > Noise Settings Data) and an editor window (Tools > Terrain Noise Editor) for noise layers, landforms and biomes.
- Writes shader definitions generated from your settings into your project, so the compute kernels compile with them. Batch methods regenerate and check those files.
- Validation tools compare the GPU results with the C# version (Tools > Terrain).
- An optional bridge assembly feeds Terrain Quadtree as its height source when that package is installed.

![An 8 km terrain patch coloured by biome, floating on a light background](docs/terrain-worldgen.png)

The screenshot shows the demo scene `Assets/DemoStaged/FloatingPatchStaged.unity`. In Play mode the patch fades from its plain geology to the generated biomes and back. How to run the demo and use the package in another project: [Assets/README.md](Assets/README.md); the capture tool for square screenshots and videos: `Assets/TerrainStaging/STAGING.md`. The Floating Patch sample shows the same patch on its own and needs no other terrain package.

## Install

In the Package Manager, choose + > Install package from git URL and enter:

    https://github.com/DanielFuzesi/terrain-worldgen.git?path=/Packages/com.danielfuzesi.terrain.worldgen#v0.2.0

After install, Window > Terrain > Worldgen > Getting Started shows the setup steps.

The bridge and the Quadtree Bridge sample need Terrain Quadtree. Unity does not resolve Git dependencies between packages, so add it with its own URL first:

    https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.3.0

## Requirements

- Unity 6000.3 and URP 17.3 (tested with Unity 6000.3.8f1).
- A GPU with compute shaders.

## Credits

- FastNoiseLite by Jordan Peck and contributors (MIT): https://github.com/Auburn/FastNoiseLite. The C# copy is version 1.0.1 and the HLSL copy is version 1.1.1, both with the small changes listed in the notices.
- The erosion filter is a port of "Terrain Erosion Filter" by Rune Skovbo Johansen (https://www.shadertoy.com/view/33cXW8), which builds on work by Fewes and Clay John (MIT).
- The capture overlay of the demo project uses the Libre Franklin font (SIL Open Font License 1.1): https://github.com/googlefonts/Libre-Franklin.

## Licence

MIT, see [LICENSE](LICENSE). Third-party notices: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
