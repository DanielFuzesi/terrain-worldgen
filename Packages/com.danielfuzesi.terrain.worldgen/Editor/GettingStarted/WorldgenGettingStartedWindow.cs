namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    using UnityEditor;
    using UnityEngine.UIElements;

    /// <summary>Getting Started page of the package. Opens once per project after install, and again from the Window menu.</summary>
    public sealed class WorldgenGettingStartedWindow : EditorWindow
    {
        public const string MenuPath = "Window/Terrain/Worldgen/Getting Started";
        public const string ShownKey = "DanielFuzesi.Terrain.Worldgen.GettingStartedShown";
        public const string PackageName = "com.danielfuzesi.terrain.worldgen";
        public const string SampleName = "Floating Patch";
        public const string BridgeSampleName = "Quadtree Bridge";
        public const string DemoScenePath = "Assets/DemoStaged/FloatingPatchStaged.unity";
        public const string ReadmeUrl = "https://github.com/DanielFuzesi/terrain-worldgen#readme";
        public const string Title = "Terrain Worldgen";

        public const string WorldgenUrl = "https://github.com/DanielFuzesi/terrain-worldgen.git?path=/Packages/com.danielfuzesi.terrain.worldgen#v0.2.0";
        public const string QuadtreeUrl = "https://github.com/DanielFuzesi/terrain-quadtree.git?path=/Packages/com.danielfuzesi.terrain.quadtree#v0.3.0";

        private const string PendingKey = "DanielFuzesi.Terrain.Worldgen.GettingStartedPendingScene";

        [InitializeOnLoadMethod]
        private static void OnLoad() => GettingStartedPage.Startup<WorldgenGettingStartedWindow>(ShownKey, Title, PendingKey);

        [MenuItem(MenuPath)]
        public static void Open() => GettingStartedPage.Open<WorldgenGettingStartedWindow>(Title);

        public static VisualElement CreateView() => GettingStartedPage.Build(Spec());

        public static string OpenDemoScene() => GettingStartedPage.OpenDemo(Spec());

#if DANIELFUZESI_TERRAIN_QUADTREE
        /// <summary>Imports the Quadtree Bridge sample when needed and opens its scene. Returns the scene path, or null.</summary>
        public static string OpenQuadtreeBridgeScene() => GettingStartedPage.OpenSampleScene(Spec(), BridgeSampleName);
#endif

        public static bool ShouldOpenOnLoad(bool batchMode, string storedFlag) => GettingStartedPage.ShouldOpenOnLoad(batchMode, false, storedFlag);

        public void CreateGUI() => rootVisualElement.Add(CreateView());

        private static GettingStartedSpec Spec() => new GettingStartedSpec
        {
            Title = Title,
            Version = GettingStartedPage.PackageVersion(typeof(WorldgenGettingStartedWindow)),
            MenuPath = MenuPath,
            Summary = "Terrain Worldgen generates terrain on the GPU from a simple climate model: elevation, temperature and humidity noise pick landforms and blend mountains, plains and desert, and an erosion filter cuts gullies into the slopes. You edit one settings asset in the Terrain Noise Editor, and its Generate button writes the matching shader definitions into your project.",
            InstallIntro = "In the Package Manager choose + > Install package from git URL and add:",
            Modules = new[]
            {
                new GettingStartedModule { Name = "Terrain Worldgen", Url = WorldgenUrl, Chip = "this package" },
                new GettingStartedModule
                {
                    Name = "Terrain Quadtree",
                    Url = QuadtreeUrl,
                    Chip = "optional",
                    Note = "Add it for endless terrain: the bridge (Quadtree Worldgen Source) and the Quadtree Bridge sample compile only when it is installed.",
                },
            },
            InstallNote = "Unity does not resolve Git dependencies between packages, so add each URL yourself. Requirements: Unity 6000.3, URP 17.3, a GPU with compute shaders.",
            Sections = new[]
            {
                new GettingStartedSection
                {
                    Heading = "Set up a scene",
                    Numbered = true,
                    Lines = new[]
                    {
                        "Import the Floating Patch sample with Open demo scene below, or create settings with Assets > Create > Terrain > Noise Settings Data. The demo world comes from the NoiseSettingsData of the Floating Patch and Quadtree Bridge samples (the same settings).",
                        "Open a scene with a terrain that Generate can read its maximum height from: the sample's Floating Patch, or a Linear Quad Tree Manager with a Quadtree Worldgen Source (below). Generate clamps the layer heights to that maximum.",
                        "Open Tools > Terrain Noise Editor, set its Settings Asset field to your settings asset, edit the layers, landforms and biomes, and press Generate. It writes the shader definitions into the Generated folder next to the asset.",
                        "Sample the terrain with the SampleTerrain kernel of the generated TerrainNoiseSampling.compute, as the sample's WorldgenPatchDemo does.",
                    },
                },
                new GettingStartedSection
                {
                    Heading = "With Terrain Quadtree",
                    Lines = new[]
                    {
                        "Add Terrain Quadtree with its Git URL above. Quickest route: open the Quadtree Bridge sample (Window > Terrain > Worldgen > Getting Started > Open Quadtree Bridge sample), save the scene under your own name, and set the Linear Quad Tree Manager's K to 8 and Instanced Material to your terrain material. Unchanged, the sample needs no Generate: its Generated files are current.",
                    },
                },
                new GettingStartedSection
                {
                    Heading = "Or build it by hand",
                    Numbered = true,
                    Lines = new[]
                    {
                        "Set up Terrain Quadtree's scene (Window > Terrain > Quadtree > Getting Started) with the full demo world's manager values: Quad Tree Size 16000, Max Terrain Height 3500, K 8, Max Level 4, Recenter LOD 3, Chunk Nx N Size Medium and Buffer Sizing Factor 1.",
                        "Add Quadtree Worldgen Source to the manager's GameObject and set the manager's Height Source to it; it replaces Analytic Height Source, which you can remove. Its Heights Compute can stay empty for now.",
                        "With this scene open, press Generate in the Terrain Noise Editor: it also writes TerrainHeights.compute into the Generated folder next to the settings asset. Set the source's Heights Compute to that file. Press Generate again only after changing the settings asset or Max Terrain Height.",
                        "Add the Seed Manager component to any GameObject. It picks new seeds every Play session and has no setting to fix them yet, so the demo world's seed root 104729 can only be reproduced in code.",
                    },
                },
            },
#if DANIELFUZESI_TERRAIN_QUADTREE
            ExtraButtons = new[]
            {
                new GettingStartedButton { Name = "open-bridge", Label = "Open Quadtree Bridge sample", Click = () => OpenQuadtreeBridgeScene() },
            },
#endif
            DemoScenePath = DemoScenePath,
            PackageName = PackageName,
            SampleName = SampleName,
            ReadmeUrl = ReadmeUrl,
            PendingKey = PendingKey,
        };
    }
}
