# Changelog

## 0.2.0 (2026-12-12)

- Getting Started window (Window > Terrain > Worldgen > Getting Started): what the package does, the Git URLs to
  add, the steps to set up a scene, and buttons that open the demo scene (importing the Floating Patch sample when
  needed), copy the URLs and open the README. With Terrain Quadtree installed, an "Open Quadtree Bridge sample"
  button imports and opens the Quadtree Bridge sample. It opens once per project after install, never in batch
  mode, and remembers that in the project's UserSettings folder.
- The package now lists the built-in UI Toolkit module (com.unity.modules.uielements) it uses.
- Floating Patch and Quadtree Bridge samples and demo project: shorter READMEs that match the window.
- No change to the runtime code or shaders.

## 0.1.1 (2026-12-11)

- Floating Patch sample: a Feature Blend slider fades the patch between its plain geology and the generated biomes.
- README files for the Floating Patch and Quadtree Bridge samples.
- Repository demo project: one demo scene on the shared staging that loops from the plain geology to the generated
  biomes, a square capture tool for screenshots and one-loop videos, and a square README image.
- No change to the package code.

## 0.1.0 (2026-12-11)

First release.

- Climate, landform and biome generation on the GPU with smooth blending of three biomes, and an erosion filter.
- C# copy of the generator for previews and validation.
- Noise settings asset, editor window and a writer that generates the shader definitions into your project, with batch Generate and Check methods.
- Biome generation and blending validation tools, Edit Mode tests.
- Optional bridge to Terrain Quadtree, and the Floating Patch and Quadtree Bridge samples.
