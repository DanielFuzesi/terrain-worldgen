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
                        "Import the Floating Patch sample with Open demo scene below, or create settings with Assets > Create > Terrain > Noise Settings Data.",
                        "Open a scene with a terrain that implements IWorldgenHost, such as the sample's Floating Patch or a Quadtree Worldgen Source: Generate reads its maximum height.",
                        "Open Tools > Terrain Noise Editor, set its Settings Asset field to your settings asset, edit the layers, landforms and biomes, and press Generate. It writes the shader definitions into the Generated folder next to the asset.",
                        "Sample the terrain with the SampleTerrain kernel of the generated TerrainNoiseSampling.compute, as the sample's WorldgenPatchDemo does.",
                    },
                    After = "With Terrain Quadtree: press Generate again after adding it, so it also writes TerrainHeights.compute. Put Quadtree Worldgen Source on the Linear Quad Tree Manager's GameObject, set the manager's Height Source to it and its Heights Compute to the generated TerrainHeights.compute, and add a Seed Manager to the scene.",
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
