using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using static DanielFuzesi.Terrain.Worldgen.FastNoiseLite;
using Unity.Mathematics;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    public class TerrainNoiseEditor : EditorWindow
    {
        private enum LayerKind { Climate, Landform, Biome }

        private class NoiseLayer
        {
            public bool foldout = true;

            // Renaming state:
            public bool isRenaming = false;
            public bool justStartedRenaming = false;
            public string renameControlName; // Unique control name for the TextField

            public Texture2D preview; // Rendered on demand, dropped when the layer changes

            public LayerKind Kind => namedSettings.settings.isGlobal ? LayerKind.Climate
                : namedSettings.settings.isLandform ? LayerKind.Landform : LayerKind.Biome;

            public NamedNoiseSettings namedSettings = new()
            {
                name = "New Noise Layer",
                settings = new NoiseSettings() {
                    isGlobal = false, // default false
                    color = Color.white,
                    temperature = new Vector2(-1.0f, 1.0f),
                    humidity = new Vector2(-1.0f, 1.0f),
                    elevation = new Vector2(-1.0f, 1.0f),
                    blendFalloff = 0.1f,
                    landformInfluence = new float4(1.0f),
                    useAmplitude = true,
                    layerAmplitude = 1.0f,
                    averageNoiseValueMinMax = new float2(-1.0f, 1.0f),
                    noiseType = NoiseType.OpenSimplex2, // opensimplex2
                    rotationType3D = RotationType3D.None, // none
                    frequency = 0.01f,
                    fractalType = NoiseFractalType.None, // none
                    octaves = 3,
                    lacunarity = 2.0f,
                    gain = 0.5f,
                    weightedStrength = 0.0f,
                    pingPongStrength = 2.0f,
                    cellularDistanceFunction = CellularDistanceFunction.EuclideanSq, // euclideanSQ
                    cellularReturnType = CellularReturnType.Distance, // distance type
                    cellularJitterMod = 1.0f,
                    domainWarpType = DomainWarpType.OpenSimplex2, // opensimplex2
                    domainRotationType3D = RotationType3D.None, // none
                    domainWarpAmp = 1.0f,
                    domainWarpFrequency = 0.01f,
                    domainWarpFractalType = DomainFractalType.None, // none
                    domainWarpOctaves = 3,
                    domainWarpLacunarity = 2.0f,
                    domainWarpGain = 0.5f
                }
            };
        }

        // One slider of the World tab, bound to a field of NoiseSettingsData by name.
        // The control shows value * scale (metres as kilometres, say). min == max draws a plain number field.
        private readonly struct WorldField
        {
            public readonly string name;
            public readonly GUIContent label;
            public readonly float min, max, scale;
            public readonly bool isInt;

            public WorldField(string name, string label, string tooltip, float min, float max, float scale = 1.0f, bool isInt = false)
            {
                this.name = name;
                this.label = new GUIContent(label, tooltip);
                this.min = min;
                this.max = max;
                this.scale = scale;
                this.isInt = isInt;
            }
        }

        // Tabs follow the pipeline: the world and its landforms first, then the climate they shape, then the biomes.
        private const int WorldTab = 0, LandformTab = 1, ClimateTab = 2, BiomeTab = 3;
        private static readonly GUIContent[] tabs =
        {
            new("World", "Settings of the whole world: base height, the shared warp, how the terrain changes the climate, and erosion."),
            new("Landforms", "The shapes of the terrain: ranges, hills, dunes. They exist in world space and are placed by the Elevation map, so a range keeps its shape when it crosses a biome border."),
            new("Climate", "World-wide humidity, temperature and elevation maps. Elevation places the landforms; all three, after the terrain has changed them, place the biomes."),
            new("Biomes", "Where each biome appears and how it changes the terrain under it: how much of each landform shows and how strongly it erodes.")
        };
        private static readonly LayerKind[] tabKinds = { LayerKind.Climate, LayerKind.Landform, LayerKind.Climate, LayerKind.Biome };
        private const string TabKey = "TerrainNoiseEditor.Tab";

        private static readonly WorldField[] terrainFields =
        {
            new("baseHeightAmplitude", "Base Height (m)", "Height added under every landform, scaled by the Elevation map: lowlands sit at 0, highlands at this height. It is the continental shape of the world. 0 disables it.", 0.0f, 0.0f)
        };
        private static readonly WorldField[] temperatureFields =
        {
            new("latitudeStrength", "Latitude Strength", "Size of the north-south temperature wave added to the Temperature map, in climate units (the map runs -1 cold to 1 hot). It gives the world warm and cold bands. 0 turns it off. Nearly free: one sine per sample.", 0.0f, 1.5f),
            new("latitudePeriod", "Band Spacing (km)", "Distance from one warm band to the next. Larger than the playable area gives a slow drift from warm to cold instead of repeating bands.", 10.0f, 2000.0f, 0.001f),
            new("temperatureLapsePerKm", "Cooling per km", "Temperature lost for every 1000 m of terrain height, in climate units. This is what makes high ranges cold wherever they stand, so cold-climate biomes and snow follow the terrain. 0 turns it off.", 0.0f, 1.0f)
        };
        private static readonly WorldField[] windFields =
        {
            new("windDirection", "Wind Direction (°)", "Direction the wind blows towards, anticlockwise from east (+X). The arrow on the world preview shows it.", 0.0f, 360.0f),
            new("rainDistance", "Reach (km)", "How far upwind the terrain is compared with the terrain here. About the width of a mountain range gives a clear wet and dry side.", 0.5f, 20.0f, 0.001f),
            new("windwardStrength", "Windward Wetness", "Humidity gained per km the ground rises along the wind: air forced uphill drops its rain on the windward slope. 0 turns it off.", 0.0f, 2.0f),
            new("rainShadowStrength", "Rain Shadow", "Humidity lost per km the ground lies below the terrain upwind: the lee side of high ground is dry. 0 turns it off. With both at 0 the upwind sample is not taken at all.", 0.0f, 2.0f),
            new("evaporation", "Evaporation", "Humidity lost per unit of temperature: warm air dries out, cold air keeps its moisture. Ties deserts to hot regions. 0 turns it off.", 0.0f, 1.0f)
        };
        private static readonly WorldField[] erosionFields =
        {
            new("erosionScale", "Scale (m)", "The most important erosion setting: the width of the largest gullies on a 45 degree slope. Try the width of a mountain divided by five to ten. Changing it moves every gully, so set it first.", 20.0f, 3000.0f),
            new("erosionSlopePower", "Slope Power", "How gully frequency follows the slope. 1 gives smooth, rounded peaks and ridges; 0.5 gives sharper ones.", 0.3f, 1.2f),
            new("erosionCellScale", "Cell Scale", "Size of the cells the gullies are built from, relative to the scale. Smaller is grainier, larger gives longer unbroken gullies, very large gives chaotic curved ones.", 0.25f, 4.0f),
            new("erosionHeightOffset", "Height Offset", "Whether erosion raises or lowers the terrain. -1 only carves, 1 only builds up, -0.5 mostly carves while peaks keep their height.", -1.0f, 1.0f),
            new("erosionOctaves", "Octaves", "Number of gully sizes layered on top of each other. Each one branches off the last and costs 16 cell evaluations per eroded sample. Octaves finer than the mesh are skipped.", 0.0f, 8.0f, 1.0f, true),
            new("erosionGain", "Gain", "How much shallower each finer octave of gullies is than the last.", 0.1f, 0.9f),
            new("erosionLacunarity", "Lacunarity", "How much narrower each finer octave of gullies is than the last. 2 halves the width every octave.", 1.5f, 3.0f)
        };
        private static readonly GUIContent resetContent = new("Reset", "Put the settings of this section back to their defaults.");

        private int selectedTab = 0;

        private readonly List<NoiseLayer> noiseLayers = new();
        // Views of noiseLayers by kind, rebuilt whenever the list changes. Landform order is the order biomes index their influences by.
        private readonly List<NoiseLayer> landformLayers = new();
        private readonly List<NoiseLayer> biomeLayers = new();
        private NoiseSettingsData settingsData;
        private SerializedObject worldObject; // World settings are edited through this, which gives them undo
        private SerializedObject defaultsObject; // A fresh NoiseSettingsData, for the Reset buttons
        private readonly TerrainNoiseWriter terrainNoiseWriter = new();
        private Vector2 scrollPosition = Vector2.zero;
        private Vector2 sidebarScroll = Vector2.zero;
        private NoiseLayer scrollTarget; // Card to scroll to on the next repaint

        private double clickTime;
        private readonly double doubleClickTime = 0.3;
        private bool loadedDataFromFile = false;

        // Generated-file state and validation feedback
        private bool definitionsUpToDate = true;
        private string validationSummary;
        private bool validationPassed;
        private string costLabel;
        // Bakes the definitions by itself once edits have settled. Remembered between sessions.
        private bool autoGenerate;
        private const string AutoGenerateKey = "TerrainNoiseEditor.AutoGenerate";
        private const double PreviewDelay = 0.15, GenerateDelay = 1.0;
        private double previewDueTime, generateDueTime;
        // How far a seed's biome shares may sit from the distribution bar before validation fails.
        [SerializeField] private int coverageTolerancePercent = 10;
        private static readonly int[] toleranceValues = { 5, 10, 15, 20, 25 };
        private static readonly GUIContent[] toleranceLabels =
        {
            new("± 5%", ToleranceTooltip), new("± 10%", ToleranceTooltip), new("± 15%", ToleranceTooltip),
            new("± 20%", ToleranceTooltip), new("± 25%", ToleranceTooltip)
        };
        private const string ToleranceTooltip = "Validation tolerance: how far each biome's share of the sampled terrain may differ from the distribution bar, in points of world share. A larger World Size gives steadier shares.";

        // World preview (one seed, one square) and biome distribution (expected over the whole world)
        private bool previewFoldout = true;
        private bool previewDirty = true;
        private string previewError;
        private int previewSeed = 104729;
        private float previewWorldSizeKm = 16.0f;
        private BiomePreviewRenderer.Mode previewMode = BiomePreviewRenderer.Mode.Biomes;
        private BiomePreviewRenderer.Sample[] previewSamples; // CPU samples, reused when only the mode changes
        private Texture2D previewTexture;
        private const int PreviewResolution = 129;
        private const int ErodedPreviewResolution = 257;
        private const int LayerPreviewResolution = 128;
        private const float SidePreviewSize = 192.0f;
        private const float SidePreviewMinWidth = 560.0f;
        // At this window width the world preview moves into a sidebar that stays visible while the tabs scroll.
        private const float SidebarMinWindowWidth = 900.0f;
        private const float SidebarWidth = 336.0f;
        // Mean shift of a domain warp as a share of its amplitude. Measured on the asset's layers
        // (0.13 to 0.15), not derived, so treat it as a rough guide.
        private const float WarpMeanShift = 0.15f;
        private static readonly GUIContent[] previewModes =
        {
            new("Biomes", "Biome colours over shaded relief, before erosion. Updates as you edit."),
            new("Height", "Height before erosion: black is the lowest ground in the square, white the highest."),
            new("Temp", "Final temperature: blue is cold, red is hot. Includes the latitude bands and the cooling with height."),
            new("Humidity", "Final humidity: tan is dry, blue is wet. Includes evaporation and the wind's wet and dry sides."),
            new("Eroded", "The finished terrain with erosion, rendered by the terrain's own shader. It shows the definitions that were last generated, so press Generate to see an edit here.")
        };
        private static readonly string[] previewCaptions =
        {
            "Biomes over shaded relief, before erosion.",
            "Height before erosion.",
            "Final temperature: blue cold, red hot.",
            "Final humidity: tan dry, blue wet.",
            "Finished terrain from the generated definitions."
        };

        // Distribution bar, indexed like BiomePreviewRenderer.BiomeNames. Rebuilt with the preview.
        private const int BiomeCount = 3;
        private float3 coverage;
        private readonly Color[] barColors = new Color[BiomeCount];
        private readonly string[] barLabels = new string[BiomeCount];
        private readonly string[] barPercents = new string[BiomeCount];
        private readonly GUIContent[] barContents = { new(), new(), new() };
        private string barCaption;

        // Climate chart: how much of the world has each temperature and humidity, under the biomes' ranges.
        private const int ChartBins = 48;
        private readonly int[] climateDensity = new int[ChartBins * ChartBins];
        private readonly Color32[] chartPixels = new Color32[ChartBins * ChartBins];
        private Texture2D chartTexture;
        private static readonly GUIContent chartTooltip = new("", "Each cell is a climate: temperature left to right (cold to hot), humidity bottom to top (dry to wet). Bright cells are common in the world, dark ones rare or absent. The outlines are the biomes' Temperature and Humidity ranges, with their falloff as the fainter outer line. A range drawn over dark cells is never reached; bright cells outside every outline go to the default biome. Elevation ranges are not shown.");

        // Styles are created on first use: EditorStyles is not available before OnGUI.
        private static GUIStyle sectionStyle;
        private static GUIStyle summaryStyle;
        private static GUIStyle barLabelStyle;
        private static GUIStyle cellHeaderStyle;
        private static GUIStyle badgeStyle;

        [MenuItem("Tools/Terrain Noise Editor")]
        public static void ShowWindow()
        {
            GetWindow<TerrainNoiseEditor>("Terrain Noise Editor");
        }

        private void OnEnable()
        {
            // The layer list does not survive a script reload, so load it again from the asset.
            loadedDataFromFile = false;
            previewDirty = true;
            selectedTab = SessionState.GetInt(TabKey, 0);
            autoGenerate = EditorPrefs.GetBool(AutoGenerateKey, false);
            EditorApplication.update += OnEditorUpdate;
            Undo.undoRedoPerformed += OnUndoRedo;

            // Pick up the project's settings asset so the window is usable as soon as it opens.
            if (settingsData != null) return;
            settingsData = WorldgenEditorContext.FindDefaultNoiseSettings();
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private void OnFocus()
        {
            RefreshDefinitionsState();
        }

        private void OnDestroy()
        {
            if (previewTexture != null) DestroyImmediate(previewTexture);
            if (chartTexture != null) DestroyImmediate(chartTexture);
            if (defaultsObject != null) DestroyImmediate(defaultsObject.targetObject);
            foreach (var layer in noiseLayers) ClearPreview(layer);
        }

        // The asset changed under the window: read the layers again.
        private void OnUndoRedo()
        {
            loadedDataFromFile = false;
            Repaint();
        }

        // Previews and Auto Generate run here rather than inside OnGUI, once edits have settled, so
        // dragging a slider stays smooth and the controls never change between Layout and Repaint.
        private void OnEditorUpdate()
        {
            if (settingsData == null || !loadedDataFromFile) return;
            double now = EditorApplication.timeSinceStartup;

            if (previewDirty && now >= previewDueTime)
            {
                RebuildWorldPreview();
                Repaint();
            }

            if (autoGenerate && !definitionsUpToDate && now >= generateDueTime &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                GenerateDefinitions();
                Repaint();
            }
        }

        private void MarkEdited()
        {
            double now = EditorApplication.timeSinceStartup;
            previewDirty = true;
            previewDueTime = now + PreviewDelay;
            generateDueTime = now + GenerateDelay;
        }

        private static GUIContent L(string text, string tooltip)
        {
            return new GUIContent(text, tooltip);
        }

        private void OnGUI()
        {
            sectionStyle ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
            summaryStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            barLabelStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            cellHeaderStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            badgeStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };

            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            settingsData = (NoiseSettingsData)EditorGUILayout.ObjectField(
                L("Settings Asset", "The NoiseSettingsData asset this window edits. Changes are saved to it as you make them."),
                settingsData, typeof(NoiseSettingsData), false);
            if (EditorGUI.EndChangeCheck())
            {
                loadedDataFromFile = false;
                if (settingsData != null) WorldgenEditorContext.RememberNoiseSettings(settingsData);
            }

            if (settingsData == null)
            {
                EditorGUILayout.HelpBox("Assign a NoiseSettingsData asset to begin editing.", MessageType.Info);
                return;
            }

            if (worldObject == null || worldObject.targetObject != settingsData) worldObject = new SerializedObject(settingsData);

            if (!loadedDataFromFile)
            {
                LoadLayersFromData();
                RefreshDefinitionsState();
            }

            DrawActions();
            EditorGUILayout.Space();

            if (position.width >= SidebarMinWindowWidth)
            {
                // The preview, the biome split and the climate chart stay in view while the settings scroll.
                EditorGUILayout.BeginHorizontal();
                sidebarScroll = EditorGUILayout.BeginScrollView(sidebarScroll, GUILayout.Width(SidebarWidth));
                DrawPreview(SidebarWidth - 20.0f);
                DrawDistributionBar();
                DrawClimateChart(SidebarWidth - 20.0f);
                EditorGUILayout.EndScrollView();
                EditorGUILayout.BeginVertical();
                DrawTabs(position.width - SidebarWidth - 12.0f, false);
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                DrawPreview(position.width - 24.0f);
                DrawTabs(position.width, true);
            }
        }

        private void DrawTabs(float width, bool withDistribution)
        {
            int tab = GUILayout.Toolbar(selectedTab, tabs);
            if (tab != selectedTab)
            {
                selectedTab = tab;
                SessionState.SetInt(TabKey, tab);
                GUI.FocusControl(null);
            }
            EditorGUILayout.Space(2);

            if (selectedTab == WorldTab)
            {
                scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
                DrawWorldSettings();
                EditorGUILayout.EndScrollView();
                return;
            }

            LayerKind kind = tabKinds[selectedTab];
            DrawLayerToolbar(kind);

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            if (kind == LayerKind.Biome)
            {
                if (withDistribution)
                {
                    DrawDistributionBar();
                    DrawClimateChart(width);
                }
                DrawModifierTable();
            }
            DrawLayers(kind, width);
            EditorGUILayout.EndScrollView();
        }

        // Add, expand and collapse for the layers of one tab.
        private void DrawLayerToolbar(LayerKind kind)
        {
            EditorGUILayout.BeginHorizontal();
            bool landformsFull = kind == LayerKind.Landform && landformLayers.Count >= NoiseSettingsData.MaxLandforms;
            GUIContent add = kind == LayerKind.Climate
                ? L("+ Climate Layer", "Add a world-wide noise layer. The terrain shader only reads the layers named Humidity, Temperature and Elevation.")
                : kind == LayerKind.Landform
                    ? L("+ Landform", landformsFull
                        ? "The terrain supports " + NoiseSettingsData.MaxLandforms + " landforms. Remove one to add another."
                        : "Add a terrain shape. It appears in the terrain after the next Generate, with no code to change.")
                    : L("+ Biome", "Add a biome layer. A new biome also needs shader and script support before it appears in the terrain.");
            using (new EditorGUI.DisabledScope(landformsFull))
            {
                if (GUILayout.Button(add)) AddLayer(kind);
            }
            if (GUILayout.Button(L("Expand All", "Open every layer on this tab."), GUILayout.Width(90))) SetFoldouts(kind, true);
            if (GUILayout.Button(L("Collapse All", "Close every layer on this tab."), GUILayout.Width(90))) SetFoldouts(kind, false);
            EditorGUILayout.EndHorizontal();
        }

        private void AddLayer(LayerKind kind)
        {
            var layer = new NoiseLayer();
            layer.namedSettings.settings.isGlobal = kind == LayerKind.Climate;
            layer.namedSettings.settings.isLandform = kind == LayerKind.Landform;
            if (kind == LayerKind.Landform)
            {
                layer.namedSettings.name = "New Landform";
                // Every biome shows a new landform in full until its influence is dialled down.
                SetInfluenceColumn(landformLayers.Count, 1.0f);
            }
            noiseLayers.Add(layer);
            SaveLayersToData(); // Save changes when adding a new layer
        }

        private void DrawLayers(LayerKind kind, float width)
        {
            // Biomes have no noise of their own, so there is nothing to preview beside them.
            bool hasPreview = kind != LayerKind.Biome;
            bool wide = hasPreview && width >= SidePreviewMinWidth;

            for (int i = 0; i < noiseLayers.Count; i++)
            {
                var layer = noiseLayers[i];
                if (layer.Kind != kind || IsSharedWarp(layer)) continue;

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                bool removed = DrawLayerHeader(layer, i);
                if (!removed && layer.foldout && !layer.isRenaming)
                {
                    // Settings on the left and the layer's preview beside them, or below in a narrow window.
                    if (wide) EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.BeginVertical();
                    EditorGUI.BeginChangeCheck();
                    EditorGUI.indentLevel++;
                    NoiseSettings s = layer.namedSettings.settings;
                    if (kind == LayerKind.Biome)
                    {
                        DrawPlacement(ref s, IsDefaultBiome(layer));
                    }
                    else
                    {
                        if (kind == LayerKind.Landform) DrawWhere(ref s);
                        DrawShape(ref s);
                        DrawFractal(ref s);
                        DrawCellular(ref s);
                        if (Section("DomainWarp", "Domain Warp", "Bends the noise sideways before it is sampled, which breaks up round, regular shapes. Costs extra noise evaluations. The Shared Warp on the World tab already bends every layer together; this one is on top of it and belongs to this layer alone.", false))
                            DrawDomainWarp(ref s, FeatureSize(s.frequency));
                    }
                    layer.namedSettings.settings = s;

                    if (EditorGUI.EndChangeCheck())
                    {
                        SaveLayersToData(); // Save changes when settings are modified
                        ClearPreview(layer); // Redrawn below from the new settings
                    }
                    EditorGUILayout.EndVertical();

                    if (hasPreview)
                    {
                        EditorGUILayout.BeginVertical(wide ? GUILayout.Width(SidePreviewSize + 12.0f) : GUILayout.ExpandWidth(true));
                        DrawLayerPreview(layer, wide);
                        EditorGUILayout.EndVertical();
                    }
                    EditorGUI.indentLevel--;
                    if (wide) EditorGUILayout.EndHorizontal();
                }
                EditorGUILayout.EndVertical();

                if (removed) break; // The list changed, so stop drawing it this frame

                if (layer == scrollTarget && Event.current.type == EventType.Repaint)
                {
                    scrollPosition.y = GUILayoutUtility.GetLastRect().y;
                    scrollTarget = null;
                    Repaint();
                }
            }
        }

        // Generate, validate and the rarely needed save/load/clear buttons.
        private void DrawActions()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(L("Generate", "Bake the settings into TerrainNoiseDefinitions.cginc. The terrain keeps using the old settings until this is done. In Play mode the running terrain is regenerated straight away, with no restart."), GUILayout.Height(24)))
            {
                GenerateDefinitions();
            }
            if (GUILayout.Button(L("Generate + Validate", "Bake the settings, then run the biome generation checks: CPU/GPU parity, the range of the erosion, and whether sampled terrain gives the biome split the distribution bar shows. Heights and slopes are reported but never limited."), GUILayout.Height(24)))
            {
                GenerateDefinitions();
                RunValidation();
            }
            coverageTolerancePercent = EditorGUILayout.IntPopup(coverageTolerancePercent, toleranceLabels, toleranceValues, GUILayout.Width(64), GUILayout.Height(24));
            bool auto = GUILayout.Toggle(autoGenerate, L("Auto", "Generate by itself about a second after the last edit. With Play mode running, the terrain follows your edits live. Each bake recompiles the terrain shaders, so expect a short pause."), "Button", GUILayout.Width(48), GUILayout.Height(24));
            if (auto != autoGenerate)
            {
                autoGenerate = auto;
                EditorPrefs.SetBool(AutoGenerateKey, auto);
                generateDueTime = EditorApplication.timeSinceStartup;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(L("Save", "Write the layers to the settings asset. This already happens after every change."), EditorStyles.miniButtonLeft))
            {
                SaveLayersToData();
            }
            if (GUILayout.Button(L("Reload", "Discard the window's layers and read them again from the settings asset."), EditorStyles.miniButtonMid))
            {
                LoadLayersFromData();
            }
            if (GUILayout.Button(L("Remove All", "Delete every landform, biome and climate layer."), EditorStyles.miniButtonRight) &&
                EditorUtility.DisplayDialog("Remove all layers", "Delete every landform, biome and climate layer from the settings asset?", "Remove All", "Cancel"))
            {
                foreach (var layer in noiseLayers) ClearPreview(layer);
                noiseLayers.Clear();
                SaveLayersToData(); // Save changes when removing all layers
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField(L(costLabel, "What generating one terrain vertex costs with these settings. Every vertex takes 6 base samples (its height plus the slope and normal stencil) and 3 of them are eroded. Vertices are generated once and cached, so this is paid when terrain appears, not every frame. Worst case: it assumes every landform is present. To lower it, remove octaves or warps, narrow the landforms' elevation ranges, or lower the erosion octaves."), EditorStyles.miniLabel);

            if (!definitionsUpToDate)
            {
                EditorGUILayout.HelpBox(autoGenerate
                    ? "Shader definitions are out of date. Auto will generate them once you stop editing."
                    : "Shader definitions are out of date. The terrain keeps using the old settings until you press Generate.", MessageType.Warning);
            }
            if (!string.IsNullOrEmpty(validationSummary))
            {
                EditorGUILayout.HelpBox(validationSummary, validationPassed ? MessageType.Info : MessageType.Error);
            }
        }

        private void SetFoldouts(LayerKind kind, bool open)
        {
            foreach (var layer in noiseLayers)
                if (layer.Kind == kind) layer.foldout = open;
        }

        // Foldout, colour swatch, name with a one-line summary, and the remove button. Returns true when the layer was removed.
        private bool DrawLayerHeader(NoiseLayer layer, int index)
        {
            if (layer.isRenaming)
            {
                // Assign a unique control name for this TextField
                layer.renameControlName = "RenameField_" + index;
                GUI.SetNextControlName(layer.renameControlName);

                Rect textFieldRect = EditorGUILayout.GetControlRect();
                layer.namedSettings.name = EditorGUI.TextField(textFieldRect, layer.namedSettings.name);

                // On the first frame entering rename, focus this TextField
                if (layer.justStartedRenaming)
                {
                    EditorGUI.FocusTextInControl(layer.renameControlName);
                    layer.justStartedRenaming = false;
                }

                Event e = Event.current;

                // Enter ends renaming and saves; a click outside the field just ends it.
                if (e.type == EventType.KeyDown &&
                    (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) &&
                    GUI.GetNameOfFocusedControl() == layer.renameControlName)
                {
                    layer.isRenaming = false;
                    GUI.FocusControl(null);
                    e.Use();

                    SaveLayersToData(); // Save changes when renaming ends
                }
                else if (e.type == EventType.MouseDown && e.button == 0 && !textFieldRect.Contains(e.mousePosition))
                {
                    layer.isRenaming = false;
                    GUI.FocusControl(null);
                }
                return false;
            }

            LayerKind kind = layer.Kind;
            bool isBiome = kind == LayerKind.Biome;
            float swatch = isBiome ? 16.0f : 0.0f;
            Rect row = EditorGUILayout.GetControlRect();
            Rect arrowRect = new(row.x, row.y, 14, row.height);
            Rect removeRect = new(row.xMax - 20, row.y, 20, row.height);
            Rect labelRect = new(row.x + 14 + swatch, row.y, row.width - 34 - swatch, row.height);

            string title = IsDefaultBiome(layer) ? layer.namedSettings.name + " (default)" : layer.namedSettings.name;
            layer.foldout = EditorGUI.Foldout(arrowRect, layer.foldout, GUIContent.none);
            if (isBiome)
            {
                // Same colour as this biome's segment in the distribution bar and the world preview.
                EditorGUI.DrawRect(new Rect(row.x + 14, row.y + 4, 10, row.height - 8),
                    BiomeColor(layer.namedSettings.name, layer.namedSettings.settings.color));
            }
            EditorGUI.LabelField(labelRect, L(title, kind == LayerKind.Landform
                ? "Click to open or close. Double-click to rename; a landform's name is only a label."
                : "Click to open or close. Double-click to rename; layers are matched to the shader by name."), EditorStyles.boldLabel);
            EditorGUI.LabelField(labelRect, Summarize(layer), summaryStyle);

            GUIContent trash = EditorGUIUtility.IconContent("TreeEditor.Trash");
            trash.tooltip = "Remove this layer.";
            if (GUI.Button(removeRect, trash, GUIStyle.none) &&
                EditorUtility.DisplayDialog("Remove layer", "Remove '" + layer.namedSettings.name + "'?", "Remove", "Cancel"))
            {
                ClearPreview(layer);
                // Biomes index their influences by landform order, so close the gap this landform leaves.
                if (kind == LayerKind.Landform) RemoveInfluenceColumn(landformLayers.IndexOf(layer));
                noiseLayers.RemoveAt(index);
                SaveLayersToData(); // Save changes when removing a layer
                return true;
            }

            Event click = Event.current;
            if (click.type == EventType.MouseDown && click.button == 0 && labelRect.Contains(click.mousePosition))
            {
                if ((EditorApplication.timeSinceStartup - clickTime) < doubleClickTime)
                {
                    foreach (var other in noiseLayers)
                        other.isRenaming = false;

                    layer.isRenaming = true;
                    layer.justStartedRenaming = true;
                }
                else
                {
                    layer.foldout = !layer.foldout;
                }

                clickTime = EditorApplication.timeSinceStartup;
                click.Use();
            }
            return false;
        }

        // What a collapsed layer does, so the list can be scanned without opening anything.
        private string Summarize(NoiseLayer layer)
        {
            NoiseSettings s = layer.namedSettings.settings;
            if (layer.Kind == LayerKind.Biome)
            {
                return IsDefaultBiome(layer)
                    ? "fills the rest of the world"
                    : $"T {s.temperature.x:0.##}..{s.temperature.y:0.##}   H {s.humidity.x:0.##}..{s.humidity.y:0.##}   E {s.elevation.x:0.##}..{s.elevation.y:0.##}";
            }

            string fractal = s.fractalType == NoiseFractalType.None ? "single" : s.fractalType + " x" + s.octaves;
            string summary = s.noiseType + " " + fractal + "   " + FeatureSize(s.frequency).ToString("0") + " m";
            return s.isGlobal ? summary : TerrainNodes.LandformAmplitude(s).ToString("0") + " m high   " + summary;
        }

        private static float FeatureSize(float frequency)
        {
            return frequency > 0.0f ? 1.0f / frequency : 0.0f;
        }

        // The biome's authored colour, or the built-in preview colour while none has been picked.
        // Alpha is ignored: the asset stores authored colours with alpha 0.
        private static Color BiomeColor(string name, Color authored)
        {
            if (authored.maxColorComponent > 0.0f) return new Color(authored.r, authored.g, authored.b, 1.0f);
            for (int i = 0; i < BiomePreviewRenderer.BiomeNames.Length; i++)
                if (string.Equals(BiomePreviewRenderer.BiomeNames[i], name, System.StringComparison.OrdinalIgnoreCase))
                    return BiomePreviewRenderer.BiomePalette[i];
            return Color.gray;
        }

        // A bold foldout whose open state is shared by all layers and survives script reloads.
        private static bool Section(string key, string title, string tooltip, bool openByDefault = true)
        {
            key = "TerrainNoiseEditor.Section." + key;
            bool open = SessionState.GetBool(key, openByDefault);
            bool now = EditorGUILayout.Foldout(open, L(title, tooltip), true, sectionStyle);
            if (now != open) SessionState.SetBool(key, now);
            return now;
        }

        // Two number fields with a range slider between them, for the -1..1 climate axes.
        private static Vector2 RangeField(GUIContent label, Vector2 range)
        {
            Rect rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            const float fieldWidth = 48f;
            Rect minRect = new(rect.x, rect.y, fieldWidth, rect.height);
            Rect maxRect = new(rect.xMax - fieldWidth, rect.y, fieldWidth, rect.height);
            Rect sliderRect = new(minRect.xMax + 4, rect.y, rect.width - 2 * fieldWidth - 8, rect.height);
            float min = EditorGUI.FloatField(minRect, range.x);
            float max = EditorGUI.FloatField(maxRect, range.y);
            if (sliderRect.width > 20) EditorGUI.MinMaxSlider(sliderRect, ref min, ref max, -1.0f, 1.0f);
            EditorGUI.indentLevel = indent;
            return new Vector2(Mathf.Clamp(min, -1.0f, 1.0f), Mathf.Clamp(max, -1.0f, 1.0f));
        }

        private static void DrawPlacement(ref NoiseSettings s, bool isDefault)
        {
            if (!Section("Placement", "Placement", "Where this biome appears: the climate it claims and how softly it fades into its neighbours. The climate is the final one, after the terrain has cooled high ground and the wind has dried the lee sides.")) return;

            s.color = EditorGUILayout.ColorField(L("Color", "Colour of this biome in the distribution bar, the climate chart and the world preview. It does not affect the terrain material."), s.color, true, false, false);
            if (isDefault)
            {
                EditorGUILayout.HelpBox("This is the default biome: it fills every climate point the other biomes do not claim, so it has no climate ranges or falloff.", MessageType.None);
                return;
            }

            s.temperature = RangeField(L("Temperature", "Range of the final temperature (-1 cold, 1 hot) in which this biome is at full strength. A range meant to include the coldest or hottest ground should reach -1 or 1."), s.temperature);
            s.humidity = RangeField(L("Humidity", "Range of the final humidity (-1 dry, 1 wet) in which this biome is at full strength. A range meant to include the driest or wettest ground should reach -1 or 1."), s.humidity);
            s.elevation = RangeField(L("Elevation", "Range of the Elevation climate map (-1 lowlands, 1 highlands) in which this biome is at full strength. Real terrain height reaches a biome through Temperature, which cools with height."), s.elevation);
            s.blendFalloff = EditorGUILayout.Slider(L("Blend Falloff", "How far outside its ranges the biome fades out, in climate units. Small values give sharp borders, large values long gradual transitions."), s.blendFalloff, 0.0f, 1.0f);
        }

        private static void DrawWhere(ref NoiseSettings s)
        {
            if (!Section("Where", "Where", "Where in the world this landform exists. Geology, not climate, decides it: the landform is placed by the Elevation map alone, so the same range can run through a desert, plains and snow.")) return;

            s.elevation = RangeField(L("Elevation", "Range of the Elevation climate map (-1 lowlands, 1 highlands) in which this landform stands at full height. -1 to 1 puts it everywhere. Outside the range and its falloff the landform is not sampled at all, so a narrow range is also cheaper."), s.elevation);
            s.blendFalloff = EditorGUILayout.Slider(L("Falloff", "How far outside its range the landform fades to nothing, in elevation units. Large values make foothills that rise gradually."), s.blendFalloff, 0.0f, 1.0f);
        }

        private static void DrawShape(ref NoiseSettings s)
        {
            if (!Section("Shape", "Shape", "The base noise: how tall, how wide and what kind of pattern.")) return;

            s.useAmplitude = EditorGUILayout.Toggle(L("Use Amplitude", "Scale this layer by the amplitude below when the shader definitions are generated."), s.useAmplitude);
            EditorGUI.BeginDisabledGroup(!s.useAmplitude);
            s.layerAmplitude = EditorGUILayout.FloatField(s.isGlobal
                ? L("Amplitude", "Multiplier applied to this climate layer.")
                : L("Height (m)", "Height of this landform's tallest features above the base terrain, before a biome scales it. Clamped to the terrain's max height when generated."), s.layerAmplitude);
            EditorGUI.EndDisabledGroup();
            s.noiseType = (NoiseType)EditorGUILayout.EnumPopup(L("Noise Type", "The pattern. OpenSimplex2 and Perlin give smooth hills, Cellular gives cells and cracks, Value gives blockier shapes."), s.noiseType);

            EditorGUI.BeginChangeCheck();
            float size = EditorGUILayout.FloatField(L("Feature Size (m)", "Width of the largest features. This is 1 / Frequency; edit whichever is easier."), FeatureSize(s.frequency));
            if (EditorGUI.EndChangeCheck() && size > 0.0f) s.frequency = 1.0f / size;
            s.frequency = Mathf.Max(0.0f, EditorGUILayout.FloatField(L("Frequency", "Features per metre. Lower values give broader features."), s.frequency));

            s.averageNoiseValueMinMax = EditorGUILayout.Vector2Field(
                L("Value Range", "The lowest and highest raw values this noise produces. They are stretched to the full height (landforms) or to -1..1 (climate). Values outside the range are clamped, which flattens peaks and valley floors and gives erosion a crease to turn into a cliff, so keep the range slightly wider than the noise."),
                s.averageNoiseValueMinMax);
            if (GUI.Button(EditorGUI.IndentedRect(EditorGUILayout.GetControlRect()),
                    L("Fit to Noise", "Measure the values this noise really produces and set the Value Range to them, with a small margin. Fitting a climate layer changes how much of the world each biome covers."),
                    EditorStyles.miniButton))
            {
                s.averageNoiseValueMinMax = MeasureValueRange(s);
            }
        }

        // Lowest and highest raw value of the layer's noise over fixed seeds, widened by 2% so rare
        // extremes are not clamped. Domain warp is left out: it moves sample points, not values.
        public static float2 MeasureValueRange(NoiseSettings settings)
        {
            if (settings.frequency <= 0.0f) return settings.averageNoiseValueMinMax;

            const int resolution = 256;
            // Spaced in noise units so the result does not depend on the frequency.
            float step = 0.37f / settings.frequency;
            float min = float.MaxValue, max = float.MinValue;
            for (int seed = 0; seed < 5; seed++)
            {
                TerrainNodes.BiomeStateData state = NodeInitializer.SetUpNoiseStates(
                    new TerrainNodes.BiomeStateData { settings = settings }, 104729 + seed * 25634);
                for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    float value = state.fnl.GetNoise((x - resolution / 2) * step, (z - resolution / 2) * step);
                    min = math.min(min, value);
                    max = math.max(max, value);
                }
            }

            float margin = (max - min) * 0.02f;
            return new float2(min - margin, max + margin);
        }

        private static void DrawFractal(ref NoiseSettings s)
        {
            if (!Section("Fractal", "Fractal", "Layers smaller copies of the noise on top of itself to add detail. With erosion on, keep a landform smooth here (FBm, low gain): erosion adds the detail, and it turns every crease of a Ridged fractal into a cliff.")) return;

            s.fractalType = (NoiseFractalType)EditorGUILayout.EnumPopup(L("Fractal Type", "None: one layer. FBm: natural rolling detail. Ridged: sharp ridge lines. PingPong: banded, terraced shapes."), s.fractalType);
            if (s.fractalType == NoiseFractalType.None) return;

            s.octaves = EditorGUILayout.IntSlider(L("Octaves", "Number of noise layers. Each adds finer detail and costs one more noise evaluation per sample."), s.octaves, 1, 8);
            s.lacunarity = EditorGUILayout.Slider(L("Lacunarity", "How much smaller each octave's features are than the last. 2 halves the size every octave."), s.lacunarity, 1.0f, 4.0f);
            s.gain = EditorGUILayout.Slider(L("Gain", "How much weaker each octave is than the last. Low values keep the terrain smooth, high values make it rough. Negative values flip every other octave: with Cellular noise this sharpens the ridges and fills the cells, which makes dune networks."), s.gain, -1.0f, 1.0f);
            s.weightedStrength = EditorGUILayout.Slider(L("Weighted Strength", "Weakens fine octaves where the coarse ones are low, so valleys stay smooth and peaks stay detailed. Above 1 the low areas lose their detail even faster."), s.weightedStrength, 0.0f, 2.0f);
            if (s.fractalType == NoiseFractalType.PingPong)
            {
                s.pingPongStrength = EditorGUILayout.FloatField(L("Ping Pong Strength", "How many times the noise folds back on itself. Higher values give more bands."), s.pingPongStrength);
            }
        }

        private static void DrawCellular(ref NoiseSettings s)
        {
            // Only the Cellular noise type reads these.
            if (s.noiseType != NoiseType.Cellular) return;
            if (!Section("Cellular", "Cellular", "Settings of the Cellular noise type.")) return;

            s.cellularDistanceFunction = (CellularDistanceFunction)EditorGUILayout.EnumPopup(L("Distance Function", "How distance to a cell point is measured. Euclidean gives round cells, Manhattan diamond-shaped ones."), s.cellularDistanceFunction);
            s.cellularReturnType = (CellularReturnType)EditorGUILayout.EnumPopup(L("Return Type", "What each cell outputs: a flat value per cell, the distance to its point, or a combination of the two nearest distances (cracks and ridges)."), s.cellularReturnType);
            s.cellularJitterMod = EditorGUILayout.Slider(L("Jitter", "How far cell points stray from a regular grid. 0 gives a grid, 1 fully irregular cells."), s.cellularJitterMod, 0.0f, 1.0f);
        }

        // The warp controls of one layer. feature is the size of what is being bent, for the visibility hint; 0 skips the hint.
        private static void DrawDomainWarp(ref NoiseSettings s, float feature)
        {
            s.domainWarpType = (DomainWarpType)EditorGUILayout.EnumPopup(L("Warp Type", "None turns warping off. OpenSimplex2 is the smoothest, Reduced is cheaper, Basic Grid is the cheapest and most angular."), s.domainWarpType);
            if (s.domainWarpType == DomainWarpType.None) return;

            s.domainWarpAmp = EditorGUILayout.FloatField(L("Amplitude (m)", "Strength of the warp. The noise is actually pushed sideways by about 15% of this on average and about 35% at most."), s.domainWarpAmp);

            // A warp much smaller than the features it bends cannot be seen, in the preview or in game.
            float shift = Mathf.Abs(s.domainWarpAmp) * WarpMeanShift;
            if (feature > 0.0f)
            {
                string hint = $"Shifts the noise about {shift:0.#} m on average, {shift / feature * 100.0f:0.#}% of this layer's {feature:0} m features.";
                if (Mathf.Abs(s.domainWarpAmp) < feature * 0.25f)
                    hint += $" Too small to see; try {feature * 0.25f:0} to {feature:0} m.";
                EditorGUILayout.HelpBox(hint, MessageType.None);
            }

            EditorGUI.BeginChangeCheck();
            float size = EditorGUILayout.FloatField(L("Feature Size (m)", "Width of the bends. This is 1 / Frequency."), FeatureSize(s.domainWarpFrequency));
            if (EditorGUI.EndChangeCheck() && size > 0.0f) s.domainWarpFrequency = 1.0f / size;
            s.domainWarpFrequency = Mathf.Max(0.0f, EditorGUILayout.FloatField(L("Frequency", "Bends per metre. Lower values give broader bends."), s.domainWarpFrequency));

            s.domainWarpFractalType = (DomainFractalType)EditorGUILayout.EnumPopup(L("Fractal Type", "None: one warp. Progressive: each octave warps the already warped position (swirly). Independent: octaves warp separately (more even)."), s.domainWarpFractalType);
            if (s.domainWarpFractalType == DomainFractalType.None) return;

            s.domainWarpOctaves = EditorGUILayout.IntSlider(L("Octaves", "Number of warp layers. Each costs one more noise evaluation per sample."), s.domainWarpOctaves, 1, 8);
            s.domainWarpLacunarity = EditorGUILayout.Slider(L("Lacunarity", "How much smaller each warp octave's bends are than the last."), s.domainWarpLacunarity, 1.0f, 4.0f);
            s.domainWarpGain = EditorGUILayout.Slider(L("Gain", "How much weaker each warp octave is than the last."), s.domainWarpGain, 0.0f, 1.0f);
        }

        private static void ClearPreview(NoiseLayer layer)
        {
            if (layer.preview != null) DestroyImmediate(layer.preview);
            layer.preview = null;
        }

        // Top-down picture of this layer's own noise, using the seed and world size of the world preview.
        private void DrawLayerPreview(NoiseLayer layer, bool beside)
        {
            int indent = EditorGUI.indentLevel;
            if (beside) EditorGUI.indentLevel = 0; // The side column is already clear of the settings
            // Keyed by layer so each preview opens and closes on its own.
            if (Section("LayerPreview." + layer.namedSettings.name, "Preview", "This layer's noise seen from above, after its own domain warp and the Value Range: black is the lowest value, white the highest. Uses the Seed and World Size of the world preview and updates as you edit."))
            {
                if (layer.preview == null) layer.preview = RenderLayerPreview(layer.namedSettings.settings);
                float size = beside ? SidePreviewSize : Mathf.Min(EditorGUIUtility.currentViewWidth - 60.0f, 256.0f);
                Rect rect = EditorGUI.IndentedRect(GUILayoutUtility.GetRect(size, size, GUILayout.ExpandWidth(false)));
                rect.width = rect.height = size;
                EditorGUI.DrawPreviewTexture(rect, layer.preview);
            }
            EditorGUI.indentLevel = indent;
        }

        private Texture2D RenderLayerPreview(NoiseSettings settings)
        {
            const int resolution = LayerPreviewResolution;
            float worldSize = previewWorldSizeKm * 1000.0f;
            TerrainNodes.BiomeStateData state = NodeInitializer.SetUpNoiseStates(
                new TerrainNodes.BiomeStateData { settings = settings }, previewSeed);
            float2 range = settings.averageNoiseValueMinMax;

            Color32[] pixels = new Color32[resolution * resolution];
            for (int z = 0, i = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++, i++)
            {
                float2 p = new float2(x, z) / (resolution - 1) * worldSize - worldSize * 0.5f;
                if (settings.domainWarpType != DomainWarpType.None) state.fnlWarp.DomainWarp(ref p.x, ref p.y);
                float noise = math.clamp(state.fnl.GetNoise(p.x, p.y), range.x, range.y);
                byte grey = (byte)(Mathf.Clamp01(WorldgenMath.NormalizeRange(range, noise)) * 255.0f);
                pixels[i] = new Color32(grey, grey, grey, 255);
            }

            return BiomePreviewRenderer.CreateTexture(pixels, new Vector2Int(resolution, resolution));
        }

        private void LoadLayersFromData()
        {
            foreach (var layer in noiseLayers) ClearPreview(layer);
            noiseLayers.Clear();

            AddLoaded(settingsData.globalNoiseLayers, true, false);
            AddLoaded(settingsData.landformNoiseLayers, false, true);
            AddLoaded(settingsData.biomeNoiseLayers, false, false);

            loadedDataFromFile = true; // Reset the flag to prevent reloading on next GUI call
            RefreshLayerViews();
            MarkEdited();
        }

        // The list a layer was saved in decides its kind, whatever flags an older asset carries.
        private void AddLoaded(List<NamedNoiseSettings> source, bool isGlobal, bool isLandform)
        {
            foreach (NamedNoiseSettings named in source)
            {
                NamedNoiseSettings copy = named;
                copy.settings.isGlobal = isGlobal;
                copy.settings.isLandform = isLandform;
                noiseLayers.Add(new NoiseLayer { namedSettings = copy, foldout = false });
            }
        }

        private void RefreshLayerViews()
        {
            landformLayers.Clear();
            biomeLayers.Clear();
            foreach (var layer in noiseLayers)
            {
                if (layer.Kind == LayerKind.Landform) landformLayers.Add(layer);
                else if (layer.Kind == LayerKind.Biome) biomeLayers.Add(layer);
            }
            costLabel = BuildCostLabel();
        }

        private void SaveLayersToData()
        {
            if (noiseLayers.Count == 0)
            {
                Debug.LogWarning("No noise layers to save.");
                return;
            }

            Undo.RecordObject(settingsData, "Edit terrain layers");
            settingsData.biomeNoiseLayers.Clear();
            settingsData.landformNoiseLayers.Clear();
            settingsData.globalNoiseLayers.Clear();

            foreach (var l in noiseLayers)
            {
                if (l.Kind == LayerKind.Climate) settingsData.globalNoiseLayers.Add(l.namedSettings);
                else if (l.Kind == LayerKind.Landform) settingsData.landformNoiseLayers.Add(l.namedSettings);
                else settingsData.biomeNoiseLayers.Add(l.namedSettings);
            }

            RefreshLayerViews();
            SaveAsset();
            Repaint();
        }

        // SaveAssetIfDirty rather than SaveAssets: the latter flushes every dirty asset in the project.
        private void SaveAsset()
        {
            EditorUtility.SetDirty(settingsData);
            AssetDatabase.SaveAssetIfDirty(settingsData);
            costLabel = BuildCostLabel();
            RefreshDefinitionsState();
            MarkEdited();
        }

        private bool IsDefaultBiome(NoiseLayer layer)
        {
            if (layer.Kind != LayerKind.Biome || settingsData.biomeNoiseLayers.Count == 0) return false;
            return settingsData.biomeNoiseLayers[settingsData.GetDefaultBiomeLayerIndex()].name == layer.namedSettings.name;
        }

        // The Warp climate layer is edited on the World tab, not as a card on the Climate tab.
        private static bool IsSharedWarp(NoiseLayer layer)
        {
            return layer.Kind == LayerKind.Climate && string.Equals(layer.namedSettings.name,
                NoiseSettingsData.SharedWarpLayer, System.StringComparison.OrdinalIgnoreCase);
        }

        private void SetInfluenceColumn(int landform, float value)
        {
            if (landform < 0 || landform >= NoiseSettingsData.MaxLandforms) return;
            foreach (var biome in biomeLayers) biome.namedSettings.settings.landformInfluence[landform] = value;
        }

        // Shifts every biome's influences down over the removed landform.
        private void RemoveInfluenceColumn(int landform)
        {
            if (landform < 0) return;
            foreach (var biome in biomeLayers)
            {
                float4 influence = biome.namedSettings.settings.landformInfluence;
                for (int i = landform; i < NoiseSettingsData.MaxLandforms - 1; i++) influence[i] = influence[i + 1];
                influence[NoiseSettingsData.MaxLandforms - 1] = 1.0f;
                biome.namedSettings.settings.landformInfluence = influence;
            }
        }

        // ==================== WORLD TAB ====================

        // Settings that apply to the whole world rather than to one layer.
        private void DrawWorldSettings()
        {
            // Terrain
            worldObject.Update();
            if (WorldSection("World.Terrain", "Terrain", "The broad shape under every landform.", terrainFields, "defaultBiome"))
            {
                EditorGUI.indentLevel++;
                DrawWorldFields(terrainFields);
                DrawDefaultBiome();
                EditorGUI.indentLevel--;
            }
            ApplyWorld();

            // The shared warp is a layer, so it is saved with the layers, outside the serialized-object bracket.
            DrawSharedWarp();

            worldObject.Update();
            if (WorldSection("World.Temperature", "Temperature", "The base temperature is the Temperature map plus the latitude bands. The terrain then cools it with height. Biomes and snow read the result.", temperatureFields))
            {
                EditorGUI.indentLevel++;
                DrawWorldFields(temperatureFields);
                float lapse = settingsData.temperatureLapsePerKm;
                if (lapse > 0.0f)
                {
                    float top = BiomePreviewRenderer.ResolveMaxTerrainHeight(settingsData);
                    EditorGUILayout.HelpBox($"Ground at {top:0} m, the top of the terrain's height range, is {lapse * top * 0.001f:0.##} colder than ground at 0 m. The whole temperature scale is 2 wide.", MessageType.None);
                }
                EditorGUI.indentLevel--;
            }

            if (WorldSection("World.Wind", "Wind and Rain", "The base humidity is the Humidity map. The wind then makes rising ground wet and the lee of high ground dry, and warm air dries out. This is what puts a forest on one side of a range and scrub on the other.", windFields))
            {
                EditorGUI.indentLevel++;
                DrawWorldFields(windFields);
                if (settingsData.windwardStrength <= 0.0f && settingsData.rainShadowStrength <= 0.0f)
                    EditorGUILayout.HelpBox("Windward Wetness and Rain Shadow are both 0: the wind has no effect and its upwind sample is skipped.", MessageType.None);
                EditorGUI.indentLevel--;
            }

            if (WorldSection("World.Erosion", "Erosion", "Carves branching gullies down every slope, after the landforms and biomes have shaped the terrain. These are the settings of the erosion filter itself; how strongly each biome erodes is set in the Biome Modifiers table on the Biomes tab.", erosionFields))
            {
                EditorGUI.indentLevel++;
                DrawWorldFields(erosionFields);
                EditorGUILayout.HelpBox(ErosionHint(), MessageType.None);
                EditorGUI.indentLevel--;
            }
            ApplyWorld();
        }

        private void ApplyWorld()
        {
            if (worldObject.ApplyModifiedProperties()) SaveAsset();
        }

        // A section foldout with a Reset button on its right. extraReset names a property the section draws by hand.
        private bool WorldSection(string key, string title, string tooltip, WorldField[] fields, string extraReset = null)
        {
            Rect row = EditorGUILayout.GetControlRect();
            const float resetWidth = 48.0f;
            Rect resetRect = new(row.xMax - resetWidth, row.y, resetWidth, row.height);
            Rect foldRect = new(row.x, row.y, row.width - resetWidth - 4.0f, row.height);

            key = "TerrainNoiseEditor.Section." + key;
            bool open = SessionState.GetBool(key, true);
            bool now = EditorGUI.Foldout(foldRect, open, L(title, tooltip), true, sectionStyle);
            if (now != open) SessionState.SetBool(key, now);

            if (GUI.Button(resetRect, resetContent, EditorStyles.miniButton))
            {
                // Field initializers of NoiseSettingsData are the defaults, read through a throwaway instance.
                defaultsObject ??= new SerializedObject(CreateInstance<NoiseSettingsData>());
                foreach (WorldField field in fields) worldObject.CopyFromSerializedProperty(defaultsObject.FindProperty(field.name));
                if (extraReset != null) worldObject.CopyFromSerializedProperty(defaultsObject.FindProperty(extraReset));
                GUI.FocusControl(null);
            }
            return now;
        }

        private void DrawWorldFields(WorldField[] fields)
        {
            foreach (WorldField field in fields)
            {
                SerializedProperty property = worldObject.FindProperty(field.name);
                if (field.isInt)
                {
                    EditorGUILayout.IntSlider(property, (int)field.min, (int)field.max, field.label);
                    continue;
                }

                float shown = property.floatValue * field.scale;
                EditorGUI.BeginChangeCheck();
                shown = field.max > field.min
                    ? EditorGUILayout.Slider(field.label, shown, field.min, field.max)
                    : Mathf.Max(field.min, EditorGUILayout.FloatField(field.label, shown));
                if (EditorGUI.EndChangeCheck()) property.floatValue = shown / field.scale;
            }
        }

        private void DrawDefaultBiome()
        {
            if (biomeLayers.Count == 0) return;

            SerializedProperty property = worldObject.FindProperty("defaultBiome");
            string[] biomeNames = new string[biomeLayers.Count];
            int selected = 0;
            for (int i = 0; i < biomeLayers.Count; i++)
            {
                biomeNames[i] = biomeLayers[i].namedSettings.name;
                if (string.Equals(biomeNames[i], property.stringValue, System.StringComparison.OrdinalIgnoreCase)) selected = i;
            }

            if (!string.Equals(biomeNames[selected], property.stringValue, System.StringComparison.OrdinalIgnoreCase))
                EditorGUILayout.HelpBox($"Default biome '{property.stringValue}' does not exist; using '{biomeNames[0]}'.", MessageType.Warning);

            EditorGUI.BeginChangeCheck();
            selected = EditorGUILayout.Popup(L("Default Biome", "Biome generated wherever no other biome's climate ranges apply."), selected, biomeNames);
            if (EditorGUI.EndChangeCheck()) property.stringValue = biomeNames[selected];
        }

        // One warp that bends ranges, hills, dunes and the climate together. Stored as the climate layer named Warp.
        private void DrawSharedWarp()
        {
            NoiseLayer warp = noiseLayers.Find(IsSharedWarp);
            if (!Section("World.Warp", "Shared Warp", "Bends every layer by the same amount before it is sampled, so ranges, hills, dunes and the climate share one flow instead of each wobbling its own way. One warp per sample; with it on, the layers' own warps can usually be turned off, which makes the terrain cheaper overall."))
                return;

            EditorGUI.indentLevel++;
            bool enabled = EditorGUILayout.Toggle(L("Enable", "Turn the shared warp on. Off removes it from the generated shader entirely."), warp != null);
            if (enabled && warp == null)
            {
                warp = new NoiseLayer { foldout = false };
                warp.namedSettings.name = NoiseSettingsData.SharedWarpLayer;
                warp.namedSettings.settings.isGlobal = true;
                warp.namedSettings.settings.useAmplitude = false;
                warp.namedSettings.settings.domainWarpAmp = 600.0f;
                warp.namedSettings.settings.domainWarpFrequency = 1.0f / 4000.0f;
                noiseLayers.Add(warp);
                SaveLayersToData();
            }
            else if (!enabled && warp != null)
            {
                noiseLayers.Remove(warp);
                SaveLayersToData();
                warp = null;
            }

            if (warp != null)
            {
                EditorGUI.BeginChangeCheck();
                NoiseSettings s = warp.namedSettings.settings;
                DrawDomainWarp(ref s, 0.0f);
                warp.namedSettings.settings = s;
                if (EditorGUI.EndChangeCheck()) SaveLayersToData();
                if (s.domainWarpType != DomainWarpType.None)
                    EditorGUILayout.HelpBox($"Shifts every layer about {Mathf.Abs(s.domainWarpAmp) * WarpMeanShift:0} m on average. Bends much narrower than a mountain range fold the ranges; broader ones swing them.", MessageType.None);
            }
            EditorGUI.indentLevel--;
        }

        // Deepest gully the filter can cut with the strongest biome, so the numbers can be judged without generating.
        private string ErosionHint()
        {
            float strength = 0.0f;
            foreach (var biome in biomeLayers) strength = Mathf.Max(strength, biome.namedSettings.settings.erosionStrength);
            if (strength <= 0.0f) return "No biome erodes yet: give one an Erosion Strength in the Biome Modifiers table on the Biomes tab.";

            float gain = Mathf.Clamp(settingsData.erosionGain, 0.0f, 0.99f);
            float sum = (1.0f - Mathf.Pow(gain, Mathf.Clamp(settingsData.erosionOctaves, 0, 8))) / (1.0f - gain);
            float depth = Mathf.Max(1.0f, settingsData.erosionScale) * strength * sum;
            float finest = Mathf.Max(1.0f, settingsData.erosionScale) * Mathf.Max(0.01f, settingsData.erosionCellScale) /
                           Mathf.Pow(Mathf.Max(1.01f, settingsData.erosionLacunarity), Mathf.Max(0, settingsData.erosionOctaves - 1));
            float texel = BiomePreviewRenderer.ResolveTexel();
            string hint = $"At the strongest biome ({strength:0.##}) gullies move the terrain by up to {depth:0} m. The finest octave has {finest:0.#} m cells; the mesh shows detail down to {texel * 2.0f:0.#} m.";
            if (finest < texel * 2.0f) hint += " Octaves finer than that are skipped, so they cost nothing.";
            return hint;
        }

        // ==================== BIOMES TAB ====================

        // Rows are what a biome can change about the terrain, columns are the biomes.
        private void DrawModifierTable()
        {
            if (!Section("Modifiers", "Biome Modifiers", "How each biome changes the terrain under it. Biomes do not own terrain: they scale the world's landforms and set how strongly it erodes. Where two biomes meet, these numbers are blended and the terrain is generated once, so a range that crosses the border stays the same range.")) return;
            if (biomeLayers.Count == 0)
            {
                EditorGUILayout.HelpBox("Add a biome to edit its modifiers.", MessageType.None);
                return;
            }

            const float labelWidth = 112.0f;
            float rowHeight = EditorGUIUtility.singleLineHeight;
            Rect header = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, rowHeight));
            float cellWidth = (header.width - labelWidth) / biomeLayers.Count;
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            for (int b = 0; b < biomeLayers.Count; b++)
            {
                Rect cell = new(header.x + labelWidth + b * cellWidth, header.y, cellWidth - 4.0f, rowHeight);
                EditorGUI.DrawRect(new Rect(cell.x, cell.y + 3, 10, cell.height - 6), ColorOf(biomeLayers[b]));
                GUI.Label(new Rect(cell.x + 14, cell.y, cell.width - 14, cell.height), biomeLayers[b].namedSettings.name, cellHeaderStyle);
            }

            EditorGUI.BeginChangeCheck();
            for (int f = 0; f < landformLayers.Count && f < NoiseSettingsData.MaxLandforms; f++)
            {
                Rect row = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, rowHeight));
                GUI.Label(new Rect(row.x, row.y, labelWidth, rowHeight), L(landformLayers[f].namedSettings.name,
                    "How much of this landform shows in each biome. 1 is the landform at its own height, 0 flattens it away, above 1 exaggerates it."), EditorStyles.label);
                for (int b = 0; b < biomeLayers.Count; b++)
                {
                    Rect cell = new(row.x + labelWidth + b * cellWidth, row.y, cellWidth - 4.0f, rowHeight);
                    float value = biomeLayers[b].namedSettings.settings.landformInfluence[f];
                    biomeLayers[b].namedSettings.settings.landformInfluence[f] = ModifierCell(cell, value, 2.0f, ColorOf(biomeLayers[b]));
                }
            }

            Rect erosionRow = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, rowHeight));
            GUI.Label(new Rect(erosionRow.x, erosionRow.y, labelWidth, rowHeight), L("Erosion Strength",
                "How deep gullies cut in each biome, relative to the erosion scale on the World tab. 0 turns erosion off for the biome; 0.1 to 0.3 suits most ground. Deeper gullies also branch more."), EditorStyles.label);
            for (int b = 0; b < biomeLayers.Count; b++)
            {
                Rect cell = new(erosionRow.x + labelWidth + b * cellWidth, erosionRow.y, cellWidth - 4.0f, rowHeight);
                float value = biomeLayers[b].namedSettings.settings.erosionStrength;
                biomeLayers[b].namedSettings.settings.erosionStrength = ModifierCell(cell, value, 0.5f, ColorOf(biomeLayers[b]));
            }
            if (EditorGUI.EndChangeCheck()) SaveLayersToData();

            EditorGUI.indentLevel = indent;
            if (landformLayers.Count == 0)
                EditorGUILayout.HelpBox("There are no landforms yet. Add one on the Landforms tab to give the terrain a shape.", MessageType.None);
            EditorGUILayout.Space(4);
        }

        // A slider tinted by how full it is, so the table reads at a glance.
        private static float ModifierCell(Rect cell, float value, float max, Color color)
        {
            color.a = Mathf.Clamp01(value / max) * 0.4f;
            EditorGUI.DrawRect(cell, color);
            return EditorGUI.Slider(cell, value, 0.0f, max);
        }

        private static Color ColorOf(NoiseLayer biome)
        {
            return BiomeColor(biome.namedSettings.name, biome.namedSettings.settings.color);
        }

        // Temperature against humidity: how common each climate is in the world, with the biomes' ranges over it.
        private void DrawClimateChart(float width)
        {
            if (!Section("ClimateChart", "Climate Chart", "Which climates exist in the world and which biome claims them. Use it to place biome ranges where there actually is climate, and to spot gaps the default biome fills.")) return;
            if (previewError != null || chartTexture == null) return;

            const float axis = 24.0f;
            float size = Mathf.Clamp(width - axis - 24.0f, 96.0f, 260.0f);
            Rect outer = GUILayoutUtility.GetRect(size + axis, size + 16.0f, GUILayout.ExpandWidth(false));
            Rect chart = new(outer.x + axis, outer.y, size, size);

            GUI.DrawTexture(chart, chartTexture, ScaleMode.StretchToFill);
            foreach (var biome in biomeLayers)
            {
                if (IsDefaultBiome(biome)) continue;
                NoiseSettings s = biome.namedSettings.settings;
                Color color = ColorOf(biome);
                Rect core = ChartRect(chart, s.temperature, s.humidity, 0.0f);
                Outline(ChartRect(chart, s.temperature, s.humidity, Mathf.Max(0.0f, s.blendFalloff)), new Color(color.r, color.g, color.b, 0.45f), 1.0f);
                EditorGUI.DrawRect(core, new Color(color.r, color.g, color.b, 0.16f));
                Outline(core, color, 2.0f);
            }
            GUI.Label(chart, chartTooltip);

            GUI.Label(new Rect(outer.x, chart.y, axis, 14.0f), "wet", EditorStyles.miniLabel);
            GUI.Label(new Rect(outer.x, chart.yMax - 14.0f, axis, 14.0f), "dry", EditorStyles.miniLabel);
            GUI.Label(new Rect(chart.x, chart.yMax + 1.0f, 60.0f, 14.0f), "cold", EditorStyles.miniLabel);
            GUI.Label(new Rect(chart.xMax - 22.0f, chart.yMax + 1.0f, 30.0f, 14.0f), "hot", EditorStyles.miniLabel);
            GUI.Label(new Rect(chart.x, chart.yMax + 1.0f, chart.width, 14.0f), "temperature", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.Space(4);
        }

        // Screen rectangle of a temperature and humidity range widened by falloff. Humidity runs upwards.
        private static Rect ChartRect(Rect chart, Vector2 temperature, Vector2 humidity, float falloff)
        {
            float left = Mathf.Clamp01((Mathf.Min(temperature.x, temperature.y) - falloff) * 0.5f + 0.5f);
            float right = Mathf.Clamp01((Mathf.Max(temperature.x, temperature.y) + falloff) * 0.5f + 0.5f);
            float bottom = Mathf.Clamp01((Mathf.Min(humidity.x, humidity.y) - falloff) * 0.5f + 0.5f);
            float top = Mathf.Clamp01((Mathf.Max(humidity.x, humidity.y) + falloff) * 0.5f + 0.5f);
            return Rect.MinMaxRect(chart.x + left * chart.width, chart.yMax - top * chart.height,
                chart.x + right * chart.width, chart.yMax - bottom * chart.height);
        }

        private static void Outline(Rect rect, Color color, float thickness)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        // ==================== WORLD PREVIEW ====================

        private void DrawPreview(float width)
        {
            previewFoldout = EditorGUILayout.Foldout(previewFoldout,
                L("World Preview", "Top-down picture of one square of the world, north up. Switch between what it shows with the buttons below. Everything except Eroded updates as you edit."), true, sectionStyle);
            if (!previewFoldout) return;

            var mode = (BiomePreviewRenderer.Mode)GUILayout.Toolbar((int)previewMode, previewModes, EditorStyles.miniButton);
            if (mode != previewMode)
            {
                previewMode = mode;
                RenderPreviewTexture();
            }

            float size = Mathf.Clamp(width, 96.0f, 320.0f);
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.ExpandWidth(false));
            rect.width = rect.height = size;
            if (previewTexture != null) EditorGUI.DrawPreviewTexture(rect, previewTexture);
            else EditorGUI.DrawRect(rect, new Color(0.0f, 0.0f, 0.0f, 0.25f));
            DrawWindArrow(rect);

            if (previewMode == BiomePreviewRenderer.Mode.Eroded && !definitionsUpToDate)
            {
                Rect badge = new(rect.x, rect.yMax - 18.0f, rect.width, 18.0f);
                EditorGUI.DrawRect(badge, new Color(0.75f, 0.45f, 0.0f, 0.85f));
                GUI.Label(badge, "Out of date: press Generate", badgeStyle);
            }
            EditorGUILayout.LabelField(previewCaptions[(int)previewMode], EditorStyles.centeredGreyMiniLabel, GUILayout.Width(size));

            EditorGUI.BeginChangeCheck();
            previewSeed = EditorGUILayout.IntField(L("Seed", "World seed used for the previews only. The game picks new seeds every Play session."), previewSeed);
            previewWorldSizeKm = Mathf.Max(0.1f, EditorGUILayout.FloatField(L("World Size (km)", "Width of the square area shown, centred on the origin. Also used by each layer's own preview and by the validation's sample. A small size, 2 to 4 km, shows erosion gullies in the Eroded view; a large one shows climate and latitude bands."), previewWorldSizeKm));
            if (EditorGUI.EndChangeCheck())
            {
                foreach (var layer in noiseLayers) ClearPreview(layer); // Layer previews share these two values
                MarkEdited();
            }

            EditorGUILayout.Space();
        }

        // The prevailing wind, drawn in the corner while it has an effect on humidity.
        private void DrawWindArrow(Rect rect)
        {
            if (Event.current.type != EventType.Repaint ||
                (settingsData.windwardStrength <= 0.0f && settingsData.rainShadowStrength <= 0.0f)) return;

            Vector2 wind = settingsData.WindVector();
            Vector2 direction = new(wind.x, -wind.y); // GUI y runs down, the picture has north up
            Vector2 side = new(-direction.y, direction.x);
            Vector2 centre = new(rect.xMax - 20.0f, rect.y + 20.0f);
            Vector2 tip = centre + direction * 12.0f;

            EditorGUI.DrawRect(new Rect(centre.x - 16.0f, centre.y - 16.0f, 32.0f, 32.0f), new Color(0.0f, 0.0f, 0.0f, 0.35f));
            Handles.BeginGUI();
            Handles.color = Color.white;
            Handles.DrawAAPolyLine(3.0f, centre - direction * 12.0f, tip);
            Handles.DrawAAPolyLine(3.0f, tip - direction * 7.0f + side * 5.0f, tip, tip - direction * 7.0f - side * 5.0f);
            Handles.EndGUI();
        }

        // Samples the world again, recomputes the distribution bar and the climate chart, and redraws the preview.
        // Note: synchronous CPU sample of the preview square plus the coverage estimate, about 33k base samples;
        // it runs once edits settle (PreviewDelay). Lower PreviewResolution or the coverage points if that still stutters.
        private void RebuildWorldPreview()
        {
            previewDirty = false;
            previewError = null;
            previewSamples = null;

            try
            {
                NamedNoiseSettings[] biomes = new NamedNoiseSettings[BiomeCount];
                for (int i = 0; i < BiomeCount; i++)
                {
                    string name = BiomePreviewRenderer.BiomeNames[i];
                    biomes[i] = settingsData.biomeNoiseLayers.Find(x => string.Equals(x.name, name, System.StringComparison.OrdinalIgnoreCase));
                    // NamedNoiseSettings is a struct, so a missing layer comes back empty instead of throwing.
                    if (biomes[i].name == null) throw new System.InvalidOperationException("No biome layer named " + name);
                    barColors[i] = BiomeColor(name, biomes[i].settings.color);
                }

                previewSamples = BiomePreviewRenderer.SampleGrid(settingsData, previewSeed, previewWorldSizeKm * 1000.0f, PreviewResolution);
                coverage = BiomePreviewRenderer.ExpectedCoverage(settingsData, climateDensity, ChartBins);
                RebuildChartTexture();

                string defaultBiome = settingsData.biomeNoiseLayers[settingsData.GetDefaultBiomeLayerIndex()].name;
                for (int i = 0; i < BiomeCount; i++)
                {
                    NoiseSettings s = biomes[i].settings;
                    barPercents[i] = (coverage[i] * 100.0f).ToString("0") + "%";
                    barLabels[i] = biomes[i].name + " " + barPercents[i];
                    string placement = string.Equals(biomes[i].name, defaultBiome, System.StringComparison.OrdinalIgnoreCase)
                        ? "Default biome: fills every climate point the others do not claim."
                        : $"Temperature {s.temperature.x:0.##} to {s.temperature.y:0.##}\n" +
                          $"Humidity {s.humidity.x:0.##} to {s.humidity.y:0.##}\n" +
                          $"Elevation {s.elevation.x:0.##} to {s.elevation.y:0.##}\n" +
                          $"Blend falloff {s.blendFalloff:0.##}";
                    barContents[i].tooltip = $"{biomes[i].name}: {coverage[i] * 100.0f:0.0}% of the world\n" +
                                             placement + "\nClick to open or close this biome.";
                }
                barCaption = "Expected share of the world, averaged over many seeds. One preview square can differ.";
            }
            catch (System.Exception exception)
            {
                // The CPU mirror looks the layers up by name, so a missing or renamed one lands here.
                previewError = "The world preview and biome distribution need climate layers named Humidity, Temperature and Elevation, and biomes named Mountain, Desert and Plains. (" + exception.Message + ")";
            }

            RenderPreviewTexture();
        }

        // Draws the current mode from the samples already taken, or renders the eroded view on the GPU.
        private void RenderPreviewTexture()
        {
            if (previewTexture != null) DestroyImmediate(previewTexture);
            previewTexture = null;
            if (previewError != null || previewSamples == null) return;

            try
            {
                float worldSize = previewWorldSizeKm * 1000.0f;
                previewTexture = previewMode == BiomePreviewRenderer.Mode.Eroded
                    ? BiomePreviewRenderer.RenderEroded(settingsData, previewSeed, worldSize, ErodedPreviewResolution, barColors)
                    : BiomePreviewRenderer.Render(previewSamples, PreviewResolution, worldSize,
                        BiomePreviewRenderer.ResolveMaxTerrainHeight(settingsData), previewMode, barColors);
            }
            catch (System.Exception exception)
            {
                // Usually the Eroded view while the generated definitions do not compile; the other views are unaffected.
                Debug.LogWarning("Terrain Noise Editor: the " + previewMode + " preview could not be rendered. " + exception.Message);
            }
        }

        private void RebuildChartTexture()
        {
            int densest = 1;
            for (int i = 0; i < climateDensity.Length; i++) densest = Mathf.Max(densest, climateDensity[i]);
            for (int i = 0; i < climateDensity.Length; i++)
            {
                // Square root so rare climates still show against the common ones.
                byte grey = (byte)(40.0f + 190.0f * Mathf.Sqrt(climateDensity[i] / (float)densest));
                chartPixels[i] = new Color32(grey, grey, grey, 255);
            }

            if (chartTexture == null)
            {
                chartTexture = new Texture2D(ChartBins, ChartBins, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
            }
            chartTexture.SetPixels32(chartPixels);
            chartTexture.Apply(false, false);
        }

        // One bar split by the share of the world each biome is expected to cover, in the biomes' own colours.
        private void DrawDistributionBar()
        {
            if (previewError != null)
            {
                EditorGUILayout.HelpBox(previewError, MessageType.Warning);
                return;
            }

            Rect bar = EditorGUILayout.GetControlRect(false, 22.0f);
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.Link);
            Event e = Event.current;
            float x = bar.x;
            for (int i = 0; i < BiomeCount; i++)
            {
                // The last biome takes what is left, so rounding never leaves a gap at the end.
                float width = i == BiomeCount - 1 ? bar.xMax - x : Mathf.Round(bar.width * coverage[i]);
                if (width < 1.0f) continue;
                Rect segment = new(x, bar.y, width, bar.height);
                x += width;

                Color color = barColors[i];
                EditorGUI.DrawRect(segment, color);
                barLabelStyle.normal.textColor = color.grayscale > 0.5f ? Color.black : Color.white;
                barContents[i].text = width >= 96.0f ? barLabels[i] : width >= 34.0f ? barPercents[i] : string.Empty;
                GUI.Label(segment, barContents[i], barLabelStyle);

                if (e.type == EventType.MouseDown && e.button == 0 && segment.Contains(e.mousePosition))
                {
                    FocusBiome(BiomePreviewRenderer.BiomeNames[i]);
                    e.Use();
                }
            }
            EditorGUILayout.LabelField(barCaption, EditorStyles.centeredGreyMiniLabel);
        }

        // Opens the biome's card and scrolls the list to it, or closes the card when it is already open.
        private void FocusBiome(string name)
        {
            foreach (var layer in biomeLayers)
            {
                if (!string.Equals(layer.namedSettings.name, name, System.StringComparison.OrdinalIgnoreCase)) continue;
                bool open = selectedTab != BiomeTab || !layer.foldout;
                selectedTab = BiomeTab;
                SessionState.SetInt(TabKey, BiomeTab);
                layer.foldout = open;
                if (open) scrollTarget = layer;
                Repaint();
                return;
            }
        }

        // ==================== GENERATE ====================

        private void GenerateDefinitions()
        {
            SaveLayersToData(); // The writer reads the asset, so it must hold the edited layers
            terrainNoiseWriter.WriteGeneratedFiles(settingsData);
            AssetDatabase.Refresh(); // Reimports the definitions and every shader that includes them
            RefreshDefinitionsState();

            // A running terrain picks the new definitions up at once instead of waiting for the next Play session.
            if (Application.isPlaying) WorldgenHosts.FindInLoadedScenes()?.RequestRegenerate();
            if (previewMode == BiomePreviewRenderer.Mode.Eroded) RenderPreviewTexture();
        }

        private void RunValidation()
        {
            try
            {
                validationSummary = BiomeGenerationValidation.Run(coverageTolerancePercent * 0.01f, previewWorldSizeKm * 1000.0f);
                validationPassed = true;
            }
            catch (System.Exception exception)
            {
                validationSummary = exception.Message;
                validationPassed = false;
            }
        }

        private void RefreshDefinitionsState()
        {
            definitionsUpToDate = settingsData == null || terrainNoiseWriter.IsUpToDate(settingsData);
        }

        // ==================== COST ====================

        private static int NoiseOctaves(NoiseSettings s)
        {
            return s.fractalType == NoiseFractalType.None ? 1 : Mathf.Max(1, s.octaves);
        }

        private static int WarpOctaves(NoiseSettings s)
        {
            if (s.domainWarpType == DomainWarpType.None) return 0;
            return s.domainWarpFractalType == DomainFractalType.None ? 1 : Mathf.Max(1, s.domainWarpOctaves);
        }

        // Noise octaves of one base sample with every landform present, and the erosion cells of one vertex.
        private string BuildCostLabel()
        {
            if (settingsData == null) return string.Empty;

            bool wind = settingsData.windwardStrength > 0.0f || settingsData.rainShadowStrength > 0.0f;
            int octaves = 0;
            bool erodes = false;
            foreach (var layer in noiseLayers)
            {
                NoiseSettings s = layer.namedSettings.settings;
                switch (layer.Kind)
                {
                    case LayerKind.Climate when IsSharedWarp(layer):
                        octaves += WarpOctaves(s);
                        break;
                    case LayerKind.Climate:
                        string name = layer.namedSettings.name.ToLower();
                        if (name != "humidity" && name != "temperature" && name != "elevation") break;
                        // The wind compares the elevation here with the elevation upwind: a second sample.
                        octaves += (NoiseOctaves(s) + WarpOctaves(s)) * (name == "elevation" && wind ? 2 : 1);
                        break;
                    case LayerKind.Landform:
                        octaves += NoiseOctaves(s) + WarpOctaves(s);
                        break;
                    default:
                        erodes |= s.erosionStrength > 0.0f;
                        break;
                }
            }

            int cells = erodes ? 3 * Mathf.Clamp(settingsData.erosionOctaves, 0, 8) * 16 : 0;
            return $"Cost per vertex: 6 x {octaves} noise octaves + {cells} erosion cells";
        }
    }
}
