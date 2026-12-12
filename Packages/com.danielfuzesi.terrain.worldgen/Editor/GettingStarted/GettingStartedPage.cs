// Getting Started page shared by the terrain packages. Every package carries an identical copy of this file;
// only the namespace line differs. Change the master copy, then copy it into each package again.
namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    using System;
    using System.IO;
    using System.Linq;
    using UnityEditor;
    using UnityEditor.PackageManager.UI;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using UnityEngine.UIElements;
    using PackageInfo = UnityEditor.PackageManager.PackageInfo;

    /// <summary>One Git URL row of the install list.</summary>
    internal sealed class GettingStartedModule
    {
        public string Name;
        public string Url;
        public string Chip;
        public string Note;
    }

    /// <summary>One card of text: a heading, lines (numbered steps or paragraphs) and an optional closing paragraph.</summary>
    internal sealed class GettingStartedSection
    {
        public string Heading;
        public string[] Lines;
        public bool Numbered;
        public string After;
    }

    /// <summary>An extra footer button.</summary>
    internal sealed class GettingStartedButton
    {
        public string Name;
        public string Label;
        public Action Click;
    }

    /// <summary>Everything one Getting Started page shows.</summary>
    internal sealed class GettingStartedSpec
    {
        public string Title;
        public string Version;
        public string MenuPath;
        public string SummaryHeading = "What it does";
        public string Summary;
        public string InstallHeading = "Add to a project";
        public string InstallIntro;
        public string InstallNote;
        public GettingStartedModule[] Modules;
        public GettingStartedSection[] Sections;
        public GettingStartedButton[] ExtraButtons;
        public string DemoScenePath;
        public string PackageName;
        public string SampleName;
        public string ReadmeUrl;
        public string PendingKey;
    }

    /// <summary>Builds the page and runs its buttons. Editor only, never in a hot path.</summary>
    internal static class GettingStartedPage
    {
        public static readonly Color WindowBackground = Hex("#C9D4DB");
        public static readonly Color CardBackground = Hex("#F6F7FA");
        public static readonly Color CardBorder = Hex("#DCE3E8");
        public static readonly Color FooterBackground = Hex("#DCE3E8");
        public static readonly Color Text = Hex("#3F4A54");
        public static readonly Color Muted = Hex("#66727D");
        public static readonly Color Accent = Hex("#93B7A0");
        public static readonly Color AccentHover = Hex("#A7C6B2");
        public static readonly Color ChipThisPackage = Hex("#B8D8A8");
        public static readonly Color ChipRequired = Hex("#CEDEAA");
        public static readonly Color ChipOptional = Hex("#DCE3E8");
        public static readonly Color FieldBackground = Hex("#FFFFFF");
        public static readonly Color FieldBorder = Hex("#CCD1D6");
        public static readonly Color SecondaryBackground = Hex("#FFFFFF");
        public static readonly Color SecondaryHover = Hex("#F6F7FA");
        public static readonly Color WarningBackground = Hex("#FFF7EB");
        public static readonly Color WarningBorder = Hex("#E3D2B4");

        private const string OptionalChip = "optional";

        public static VisualElement Build(GettingStartedSpec spec)
        {
            var root = new VisualElement { name = "gs-root" };
            root.style.flexGrow = 1;
            root.style.flexDirection = FlexDirection.Column;
            root.style.backgroundColor = WindowBackground;

            var header = new VisualElement();
            header.style.paddingLeft = 16;
            header.style.paddingRight = 16;
            header.style.paddingTop = 16;
            header.style.paddingBottom = 10;
            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.justifyContent = Justify.SpaceBetween;
            titleRow.style.alignItems = Align.FlexEnd;
            titleRow.Add(MakeLabel("gs-title", spec.Title, 20, true, Text));
            titleRow.Add(MakeLabel("gs-version", VersionText(spec.Version), 11, false, Muted));
            header.Add(titleRow);
            Label subtitle = MakeLabel("gs-subtitle", "Getting Started", 13, false, Text);
            subtitle.style.marginTop = 2;
            header.Add(subtitle);
            root.Add(header);

            var accent = new VisualElement { name = "gs-accent" };
            accent.style.height = 4;
            accent.style.flexShrink = 0;
            accent.style.backgroundColor = Accent;
            root.Add(accent);

            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "gs-scroll" };
            scroll.style.flexGrow = 1;
            scroll.contentContainer.style.paddingLeft = 16;
            scroll.contentContainer.style.paddingRight = 16;
            scroll.contentContainer.style.paddingTop = 16;
            scroll.contentContainer.style.paddingBottom = 6;
            root.Add(scroll);

            string warning = ProjectWarning();
            if (warning != null)
            {
                var banner = new VisualElement { name = "gs-warning" };
                banner.style.backgroundColor = WarningBackground;
                SetBorder(banner, 1, WarningBorder);
                SetRadius(banner, 6);
                SetPadding(banner, 10);
                banner.style.marginBottom = 10;
                banner.Add(MakeLabel("gs-warning-text", "! " + warning, 13, false, Text));
                scroll.Add(banner);
            }

            VisualElement summary = MakeCard(spec.SummaryHeading);
            summary.Add(MakeLabel("gs-summary", spec.Summary, 13, false, Text));
            scroll.Add(summary);

            if (spec.Modules != null && spec.Modules.Length > 0) scroll.Add(MakeInstallCard(spec));

            if (spec.Sections != null)
                foreach (GettingStartedSection section in spec.Sections) scroll.Add(MakeSectionCard(section));

            var footer = new VisualElement { name = "gs-footer-bar" };
            footer.style.flexShrink = 0;
            footer.style.backgroundColor = FooterBackground;
            footer.style.paddingLeft = 16;
            footer.style.paddingRight = 16;
            footer.style.paddingTop = 12;
            footer.style.paddingBottom = 12;
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.Add(MakeButton("open-demo", "Open demo scene", true, () => OpenDemo(spec)));
            buttons.Add(MakeButton("open-readme", "Open README", false, () => OpenReadme(spec)));
            if (spec.ExtraButtons != null)
                foreach (GettingStartedButton extra in spec.ExtraButtons)
                    buttons.Add(MakeButton(extra.Name, extra.Label, false, extra.Click));
            footer.Add(buttons);
            Label hint = MakeLabel("gs-footer", "Open this page again from " + MenuText(spec.MenuPath) + ".", 11, false, Muted);
            hint.style.marginTop = 6;
            footer.Add(hint);
            root.Add(footer);
            return root;
        }

        public static string OpenDemo(GettingStartedSpec spec)
        {
            if (spec.DemoScenePath != null && File.Exists(spec.DemoScenePath))
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
                EditorSceneManager.OpenScene(spec.DemoScenePath);
                return spec.DemoScenePath;
            }
            if (spec.PackageName != null) return OpenSampleScene(spec, spec.SampleName);
            Notify("Open demo scene", "The demo scene is not in this project.");
            return null;
        }

        public static string OpenSampleScene(GettingStartedSpec spec, string sampleName)
        {
            if (!FindSample(spec, sampleName, out Sample sample))
            {
                Notify("Open sample", "The " + sampleName + " sample was not found in " + spec.Title + ".");
                return null;
            }
            bool batch = Application.isBatchMode;
            if (!sample.isImported)
            {
                if (!batch && !EditorUtility.DisplayDialog("Import sample",
                        "Import the " + sampleName + " sample into Assets/Samples and open its scene?", "Import", "Cancel"))
                    return null;
                sample.Import(Sample.ImportOptions.None);
                AssetDatabase.Refresh();
            }
            string folder = ProjectFolder(sample.importPath);
            string scene = folder == null
                ? null
                : AssetDatabase.FindAssets("t:Scene", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (scene == null)
            {
                Notify("Open sample", "The " + sampleName + " sample has no scene in this project.");
                return null;
            }
            if (!batch && EditorApplication.isCompiling)
            {
                SessionState.SetString(spec.PendingKey, scene);
                return scene;
            }
            if (!batch && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            EditorSceneManager.OpenScene(scene);
            return scene;
        }

        public static void OpenReadme(GettingStartedSpec spec)
        {
            const string demoReadme = "Assets/README.md";
            if (spec.DemoScenePath != null && File.Exists(spec.DemoScenePath) && File.Exists(demoReadme))
            {
                EditorUtility.OpenWithDefaultApp(Path.GetFullPath(demoReadme));
                return;
            }
            if (spec.PackageName != null && FindSample(spec, spec.SampleName, out Sample sample) && sample.isImported)
            {
                string folder = ProjectFolder(sample.importPath);
                string readme = folder == null ? null : folder + "/README.md";
                if (readme != null && File.Exists(readme))
                {
                    EditorUtility.OpenWithDefaultApp(Path.GetFullPath(readme));
                    return;
                }
            }
            if (!string.IsNullOrEmpty(spec.ReadmeUrl)) Application.OpenURL(spec.ReadmeUrl);
        }

        public static bool ShouldOpenOnLoad(bool batchMode, bool importWorker, string storedFlag)
        {
            return !batchMode && !importWorker && string.IsNullOrEmpty(storedFlag);
        }

        public static void Startup<T>(string shownKey, string title, string pendingKey) where T : EditorWindow
        {
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.delayCall += () =>
            {
                string pending = SessionState.GetString(pendingKey, "");
                if (pending.Length > 0)
                {
                    SessionState.EraseString(pendingKey);
                    if (File.Exists(pending) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                        EditorSceneManager.OpenScene(pending);
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (!ShouldOpenOnLoad(Application.isBatchMode, AssetDatabase.IsAssetImportWorkerProcess(),
                        EditorUserSettings.GetConfigValue(shownKey)))
                    return;
                // Written before the window opens, so a failure while opening can never cause a reopen loop.
                EditorUserSettings.SetConfigValue(shownKey, "1");
                Open<T>(title);
            };
        }

        public static T Open<T>(string title) where T : EditorWindow
        {
            Type sibling = Resources.FindObjectsOfTypeAll<EditorWindow>()
                .Select(w => w.GetType())
                .FirstOrDefault(t => t != typeof(T) && t.Name.EndsWith("GettingStartedWindow", StringComparison.Ordinal)
                                     && t.Namespace != null && t.Namespace.StartsWith("DanielFuzesi.Terrain.", StringComparison.Ordinal));
            bool existed = Resources.FindObjectsOfTypeAll<T>().Length > 0;
            if (sibling != null) return EditorWindow.GetWindow<T>(title, true, sibling);
            T window = EditorWindow.GetWindow<T>(title, true);
            if (!existed)
            {
                window.minSize = new Vector2(480, 560);
                Rect main = EditorGUIUtility.GetMainWindowPosition();
                window.position = new Rect(main.x + (main.width - 540) * 0.5f, main.y + (main.height - 760) * 0.5f, 540, 760);
            }
            return window;
        }

        public static string PackageVersion(Type windowType)
        {
            return PackageInfo.FindForAssembly(windowType.Assembly)?.version;
        }

        public static string ProjectWarning()
        {
            string message = null;
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (pipeline == null || !pipeline.GetType().Name.StartsWith("UniversalRenderPipelineAsset", StringComparison.Ordinal))
                message = "Set a URP 17.3 pipeline asset under Project Settings > Graphics.";
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                message = (message == null ? "" : message + "\n") + "Set Colour Space to Linear under Project Settings > Player.";
            return message;
        }

        private static bool FindSample(GettingStartedSpec spec, string sampleName, out Sample sample)
        {
            sample = default;
            if (spec.PackageName == null || sampleName == null) return false;
            foreach (Sample candidate in Sample.FindByPackage(spec.PackageName, null))
            {
                if (candidate.displayName != sampleName) continue;
                sample = candidate;
                return true;
            }
            return false;
        }

        private static string ProjectFolder(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath)) return null;
            string data = Application.dataPath.Replace('\\', '/');
            string path = absolutePath.Replace('\\', '/');
            if (!path.StartsWith(data, StringComparison.OrdinalIgnoreCase)) return null;
            return "Assets" + path.Substring(data.Length);
        }

        private static void Notify(string title, string message)
        {
            if (Application.isBatchMode) Debug.LogWarning(title + ": " + message);
            else EditorUtility.DisplayDialog(title, message, "OK");
        }

        private static string VersionText(string version)
        {
            if (string.IsNullOrEmpty(version)) return "";
            return char.IsDigit(version[0]) ? "Version " + version : char.ToUpperInvariant(version[0]) + version.Substring(1);
        }

        private static string MenuText(string menuPath)
        {
            return string.IsNullOrEmpty(menuPath) ? "the Window menu" : menuPath.Replace("/", " > ");
        }

        private static string PackageOfUrl(string url)
        {
            const string marker = "?path=/Packages/";
            int start = url.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return null;
            start += marker.Length;
            int end = url.IndexOf('#', start);
            return end < 0 ? url.Substring(start) : url.Substring(start, end - start);
        }

        private static VisualElement MakeInstallCard(GettingStartedSpec spec)
        {
            VisualElement card = MakeCard(spec.InstallHeading);
            if (!string.IsNullOrEmpty(spec.InstallIntro)) card.Add(MakeLabel("gs-install-intro", spec.InstallIntro, 13, false, Text));
            int number = 0;
            foreach (GettingStartedModule module in spec.Modules)
            {
                var row = new VisualElement { name = "gs-dep-row", userData = PackageOfUrl(module.Url) };
                row.style.marginTop = 10;

                var top = new VisualElement();
                top.style.flexDirection = FlexDirection.Row;
                top.style.alignItems = Align.Center;
                bool numbered = module.Chip != OptionalChip;
                top.Add(MakeNumber(numbered ? (++number).ToString() : ""));
                Label name = MakeLabel("gs-dep-name", module.Name, 13, true, Text);
                top.Add(name);
                // The release tag at the end of the URL, which the field is often too narrow to show.
                int hash = module.Url.LastIndexOf('#');
                Label tag = MakeLabel("gs-dep-tag", hash < 0 ? "" : module.Url.Substring(hash + 1), 12, false, Muted);
                tag.style.marginLeft = 6;
                tag.style.flexGrow = 1;
                top.Add(tag);
                top.Add(MakeChip(module.Chip));
                row.Add(top);

                var urlRow = new VisualElement();
                urlRow.style.flexDirection = FlexDirection.Row;
                urlRow.style.alignItems = Align.Center;
                urlRow.style.marginTop = 4;
                urlRow.style.marginLeft = 26;
                var field = new TextField { name = "git-url", value = module.Url, isReadOnly = true, tooltip = module.Url };
                field.style.flexGrow = 1;
                field.style.flexShrink = 1;
                field.style.marginLeft = 0;
                field.style.marginRight = 6;
                field.style.fontSize = 12;
                VisualElement input = field.Q(className: TextField.inputUssClassName) ?? field;
                input.style.backgroundColor = FieldBackground;
                input.style.color = Text;
                SetBorder(input, 1, FieldBorder);
                SetRadius(input, 4);
                input.style.minHeight = 24;
                // The editor skins colour the field text themselves; a fixed dark colour keeps it readable on white.
                field.Query<TextElement>().ForEach(text =>
                {
                    text.style.color = Text;
                    text.style.fontSize = 12;
                });
                urlRow.Add(field);
                string url = module.Url;
                Button copy = null;
                copy = MakeButton("copy-url", "Copy", false, () =>
                {
                    EditorGUIUtility.systemCopyBuffer = url;
                    copy.text = "Copied";
                    copy.schedule.Execute(() => copy.text = "Copy").ExecuteLater(1500);
                });
                copy.style.width = 70;
                copy.style.marginRight = 0;
                urlRow.Add(copy);
                row.Add(urlRow);

                if (!string.IsNullOrEmpty(module.Note))
                {
                    Label note = MakeLabel("gs-dep-note", module.Note, 12, false, Muted);
                    note.style.marginLeft = 26;
                    note.style.marginTop = 4;
                    row.Add(note);
                }
                card.Add(row);
            }
            if (!string.IsNullOrEmpty(spec.InstallNote))
            {
                Label note = MakeLabel("gs-install-note", spec.InstallNote, 12, false, Muted);
                note.style.marginTop = 10;
                card.Add(note);
            }
            return card;
        }

        private static VisualElement MakeSectionCard(GettingStartedSection section)
        {
            VisualElement card = MakeCard(section.Heading);
            card.name = "gs-section";
            int number = 0;
            foreach (string line in section.Lines ?? Array.Empty<string>())
            {
                Label text = MakeLabel("gs-step", line, 13, false, Text);
                text.style.flexShrink = 1;
                text.style.flexGrow = 1;
                if (!section.Numbered)
                {
                    text.style.marginTop = number++ == 0 ? 0 : 8;
                    card.Add(text);
                    continue;
                }
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.FlexStart;
                row.style.marginTop = number == 0 ? 0 : 8;
                row.Add(MakeNumber((++number).ToString()));
                row.Add(text);
                card.Add(row);
            }
            if (!string.IsNullOrEmpty(section.After))
            {
                Label after = MakeLabel("gs-after", section.After, 12, false, Muted);
                after.style.marginTop = 10;
                card.Add(after);
            }
            return card;
        }

        private static VisualElement MakeCard(string heading)
        {
            var card = new VisualElement { name = "gs-card" };
            card.style.backgroundColor = CardBackground;
            SetBorder(card, 1, CardBorder);
            SetRadius(card, 6);
            SetPadding(card, 14);
            card.style.marginBottom = 10;
            card.style.flexShrink = 0;
            if (!string.IsNullOrEmpty(heading))
            {
                Label label = MakeLabel("gs-heading", heading.ToUpperInvariant(), 11, true, Muted);
                label.style.letterSpacing = 1;
                label.style.marginBottom = 8;
                card.Add(label);
            }
            return card;
        }

        private static Label MakeLabel(string name, string text, int size, bool bold, Color color)
        {
            var label = new Label(text ?? "") { name = name };
            label.enableRichText = label.text.Contains("<b>");
            label.style.fontSize = size;
            label.style.color = color;
            label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            return label;
        }

        private static VisualElement MakeNumber(string text)
        {
            var circle = new VisualElement { name = "gs-number" };
            circle.style.width = 18;
            circle.style.height = 18;
            circle.style.flexShrink = 0;
            circle.style.marginRight = 8;
            circle.style.alignItems = Align.Center;
            circle.style.justifyContent = Justify.Center;
            SetRadius(circle, 9);
            if (text.Length > 0) circle.style.backgroundColor = Accent;
            else SetBorder(circle, 1, Accent);
            Label label = MakeLabel("gs-number-text", text, 11, true, Text);
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.paddingTop = 0;
            label.style.paddingBottom = 0;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            circle.Add(label);
            return circle;
        }

        private static Label MakeChip(string chip)
        {
            Color background = chip == "this package" ? ChipThisPackage
                : chip != null && chip.StartsWith(OptionalChip, StringComparison.Ordinal) ? ChipOptional
                : ChipRequired;
            Label label = MakeLabel("gs-chip", chip, 10, true, Text);
            label.style.backgroundColor = background;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.flexShrink = 0;
            SetRadius(label, 9);
            label.style.paddingLeft = 8;
            label.style.paddingRight = 8;
            label.style.paddingTop = 2;
            label.style.paddingBottom = 2;
            label.style.marginLeft = 8;
            return label;
        }

        private static Button MakeButton(string name, string text, bool primary, Action click)
        {
            var button = new Button(click) { name = name, text = text };
            Color normal = primary ? Accent : SecondaryBackground;
            Color hover = primary ? AccentHover : SecondaryHover;
            button.style.height = 28;
            button.style.fontSize = 12;
            button.style.color = Text;
            button.style.unityFontStyleAndWeight = primary ? FontStyle.Bold : FontStyle.Normal;
            button.style.backgroundColor = normal;
            SetBorder(button, 1, primary ? Accent : FieldBorder);
            SetRadius(button, 4);
            button.style.paddingLeft = 12;
            button.style.paddingRight = 12;
            button.style.marginLeft = 0;
            button.style.marginRight = 6;
            button.style.marginTop = 0;
            button.style.marginBottom = 0;
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = hover);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = normal);
            return button;
        }

        private static void SetBorder(VisualElement element, float width, Color color)
        {
            element.style.borderTopWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftWidth = width;
            element.style.borderTopColor = color;
            element.style.borderRightColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
        }

        private static void SetRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }

        private static void SetPadding(VisualElement element, float padding)
        {
            element.style.paddingTop = padding;
            element.style.paddingRight = padding;
            element.style.paddingBottom = padding;
            element.style.paddingLeft = padding;
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color color) ? color : Color.magenta;
        }
    }
}
