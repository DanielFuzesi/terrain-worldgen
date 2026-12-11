using System;
using UnityEngine;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// Overlay of the showcase: a panel with the module title and a Base/Feature switch that follows the blend, and a
    /// thin progress bar along the bottom edge. Drawn by the staging camera as one mesh on a plane in front of it, laid
    /// out in pixels (1 unit = 1 pixel of the camera target), so it appears in the game view, the capture player's
    /// render texture and Recorder input alike. Disabled (the prefab default) it costs nothing: no callbacks, its child
    /// object inactive. Layout values are for a 1080 pixel high image and scale with the height.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-55)]
    public sealed class StagingShowcaseOverlay : MonoBehaviour
    {
        private const int MaxGlyphs = 64;
        private const int SolidQuads = 5;
        private const int PanelQuad = 0;
        private const int TrackQuad = 1;
        private const int IndicatorQuad = 2;
        private const int BarQuad = 3;
        private const int FillQuad = 4;
        private const string BaseLabel = "Base";
        private const string FeatureLabel = "Feature";

        // Reference layout in pixels at a 1080 pixel high image.
        private const float RefHeight = 1080f;
        private const float Margin = 40f;
        private const float Padding = 22f;
        private const float TitleSize = 34f;
        private const float Gap = 14f;
        private const float SwitchHeight = 44f;
        private const float SegmentPadding = 18f;
        private const float LabelSize = 24f;
        private const float BarHeight = 6f;

        private static readonly Color PanelColour = Srgb(0xF6, 0xF7, 0xFA, 0.78f);
        private static readonly Color TitleColour = Srgb(0x3F, 0x4A, 0x54, 1f);
        private static readonly Color TrackColour = Srgb(0xDC, 0xE3, 0xE8, 1f);
        private static readonly Color IndicatorColour = Srgb(0xFF, 0xFF, 0xFF, 1f);
        private static readonly Color ActiveLabel = Srgb(0x3F, 0x4A, 0x54, 1f);
        private static readonly Color InactiveLabel = Srgb(0x8C, 0x98, 0xA3, 1f);
        private static readonly Color BarColour = Srgb(0xF6, 0xF7, 0xFA, 0.55f);
        private static readonly Color FillColour = Srgb(0x93, 0xB7, 0xA0, 1f);
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int UseAtlasId = Shader.PropertyToID("_UseAtlas");

        [Tooltip("The showcase whose blend and loop progress the overlay shows. Empty: the one on this object.")]
        [SerializeField] private StagingShowcase showcase;
        [Tooltip("Font of the title (Libre Franklin SemiBold).")]
        [SerializeField] private Font titleFont;
        [Tooltip("Font of the Base and Feature labels (Libre Franklin Regular).")]
        [SerializeField] private Font labelFont;
        [Tooltip("Hidden/Terrain Staging/Overlay.")]
        [SerializeField] private Shader shader;

        [NonSerialized] private GameObject child;
        [NonSerialized] private Mesh mesh;
        [NonSerialized] private Material solidMaterial;
        [NonSerialized] private Material titleMaterial;
        [NonSerialized] private Material labelMaterial;
        [NonSerialized] private Vector3[] vertices;
        [NonSerialized] private Color[] colours;
        [NonSerialized] private Vector2[] uvs;
        [NonSerialized] private bool fontsRebuilt;

        [NonSerialized] private int width;
        [NonSerialized] private int height;
        [NonSerialized] private float laidOutFieldOfView = float.NaN;
        [NonSerialized] private string laidOutTitle;
        [NonSerialized] private float baseSegmentX;
        [NonSerialized] private float baseSegmentWidth;
        [NonSerialized] private float featureSegmentX;
        [NonSerialized] private float featureSegmentWidth;
        [NonSerialized] private float switchTop;
        [NonSerialized] private float switchBottom;
        [NonSerialized] private int baseGlyphStart;
        [NonSerialized] private int baseGlyphCount;
        [NonSerialized] private int featureGlyphStart;
        [NonSerialized] private int featureGlyphCount;
        [NonSerialized] private float shownBlend = float.NaN;
        [NonSerialized] private float shownProgress = float.NaN;
        [NonSerialized] private bool shownOnce;

        /// <summary>The panel in image pixels, y from the top.</summary>
        public RectInt PanelRect { get; private set; }

        /// <summary>The progress bar track in image pixels, y from the top.</summary>
        public RectInt ProgressRect { get; private set; }

        /// <summary>Width in pixels of the progress fill; 0 when the showcase is not looping.</summary>
        public int ProgressFillWidth { get; private set; }

        public StagingShowcase Showcase => showcase != null ? showcase : (showcase = GetComponent<StagingShowcase>());

        /// <summary>Sets the references (setup code and tests).</summary>
        public void Configure(StagingShowcase source, Font title, Font label, Shader overlayShader)
        {
            showcase = source;
            titleFont = title;
            labelFont = label;
            shader = overlayShader;
        }

        private void OnEnable()
        {
            Font.textureRebuilt += OnFontTextureRebuilt;
            if (!EnsureResources()) return;
            child.SetActive(true);
            width = 0;
            height = 0;
            shownOnce = false;
        }

        private void OnDisable()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
            if (child != null) child.SetActive(false);
        }

        private void OnDestroy() => ReleaseResources();

        private void OnFontTextureRebuilt(Font font)
        {
            if (font == titleFont || font == labelFont) fontsRebuilt = true;
        }

        private void LateUpdate()
        {
            StagingShowcase source = Showcase;
            Camera camera = source != null && source.Rig != null ? source.Rig.StagingCamera : null;
            if (camera == null || mesh == null) return;

            if (child.transform.parent != camera.transform) child.transform.SetParent(camera.transform, false);
            int w = camera.pixelWidth;
            int h = camera.pixelHeight;
            string title = source.Title;
            if (fontsRebuilt || w != width || h != height || camera.fieldOfView != laidOutFieldOfView || !ReferenceEquals(title, laidOutTitle))
            {
                fontsRebuilt = false;
                Layout(w, h, camera.fieldOfView, camera.nearClipPlane);
            }
            Refresh(source.Blend, source.LoopProgress);
        }

        /// <summary>Builds the mesh for a camera target of width x height pixels and places it in front of the camera.</summary>
        public void Layout(int imageWidth, int imageHeight, float fieldOfView, float nearClip)
        {
            if (!EnsureResources()) return;
            width = Math.Max(1, imageWidth);
            height = Math.Max(1, imageHeight);
            laidOutFieldOfView = fieldOfView;
            StagingShowcase source = Showcase;
            string title = source != null ? source.Title : "";
            laidOutTitle = title;
            if (title.Length > MaxGlyphs) title = title.Substring(0, MaxGlyphs);

            // Box sizes come from the text measured at the reference sizes and are scaled by k, so the layout scales
            // exactly with the image; the glyphs themselves are drawn at the scaled size and centred in their boxes.
            float k = height / RefHeight;
            int refTitleSize = Mathf.RoundToInt(TitleSize);
            int refLabelSize = Mathf.RoundToInt(LabelSize);
            int titleSize = Px(TitleSize, k);
            int labelSize = Px(LabelSize, k);
            string labels = BaseLabel + FeatureLabel + "H";
            // Reference metrics are read before the drawn sizes are requested: a request may repack the atlas.
            titleFont.RequestCharactersInTexture(title + "H", refTitleSize, FontStyle.Normal);
            labelFont.RequestCharactersInTexture(labels, refLabelSize, FontStyle.Normal);
            int refTitleCap = CapHeight(titleFont, refTitleSize);
            int refTitleWidth = TextWidth(titleFont, title, refTitleSize);
            int refBaseWidth = TextWidth(labelFont, BaseLabel, refLabelSize);
            int refFeatureWidth = TextWidth(labelFont, FeatureLabel, refLabelSize);
            titleFont.RequestCharactersInTexture(title + "H", titleSize, FontStyle.Normal);
            labelFont.RequestCharactersInTexture(labels, labelSize, FontStyle.Normal);

            int margin = Px(Margin, k);
            int padding = Px(Padding, k);
            int gap = Px(Gap, k);
            int switchHeight = Px(SwitchHeight, k);
            int barHeight = Px(BarHeight, k);
            int titleCap = Px(refTitleCap, k);

            int titleWidth = Px(refTitleWidth, k);
            int baseWidth = Px(refBaseWidth + 2f * SegmentPadding, k);
            int featureWidth = Px(refFeatureWidth + 2f * SegmentPadding, k);
            int trackWidth = baseWidth + featureWidth;
            int panelWidth = Math.Max(titleWidth, trackWidth) + 2 * padding;
            int panelHeight = padding + titleCap + gap + switchHeight + padding;
            PanelRect = new RectInt(margin, margin, panelWidth, panelHeight);
            ProgressRect = new RectInt(0, height - barHeight, width, barHeight);

            int left = margin + padding;
            int titleBaseline = margin + padding + titleCap;
            switchTop = titleBaseline + gap;
            switchBottom = switchTop + switchHeight;
            baseSegmentX = left;
            baseSegmentWidth = baseWidth;
            featureSegmentX = left + baseWidth;
            featureSegmentWidth = featureWidth;
            int labelCap = CapHeight(labelFont, labelSize);
            int labelBaseline = (int)switchTop + (switchHeight - labelCap) / 2 + labelCap;
            int baseTextX = left + (baseWidth - TextWidth(labelFont, BaseLabel, labelSize)) / 2;
            int featureTextX = left + baseWidth + (featureWidth - TextWidth(labelFont, FeatureLabel, labelSize)) / 2;

            Array.Clear(vertices, 0, vertices.Length);
            Array.Clear(uvs, 0, uvs.Length);
            Array.Clear(colours, 0, colours.Length);
            SetQuad(PanelQuad, margin, margin, margin + panelWidth, margin + panelHeight, PanelColour.linear);
            SetQuad(TrackQuad, left, switchTop, left + trackWidth, switchBottom, TrackColour.linear);
            SetQuad(BarQuad, 0, height - barHeight, width, height, BarColour.linear);

            int titleStart = SolidQuads;
            WriteText(titleFont, title, titleSize, left, titleBaseline, titleStart, TitleColour.linear);
            int labelStart = SolidQuads + MaxGlyphs;
            baseGlyphStart = labelStart;
            baseGlyphCount = WriteText(labelFont, BaseLabel, labelSize, baseTextX, labelBaseline, baseGlyphStart, ActiveLabel.linear);
            featureGlyphStart = baseGlyphStart + baseGlyphCount;
            featureGlyphCount = WriteText(labelFont, FeatureLabel, labelSize, featureTextX, labelBaseline, featureGlyphStart, InactiveLabel.linear);

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colours);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));

            float distance = 2f * nearClip;
            float scale = 2f * distance * Mathf.Tan(0.5f * fieldOfView * Mathf.Deg2Rad) / height;
            Transform t = child.transform;
            t.localPosition = new Vector3(0f, 0f, distance);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(scale, scale, scale);

            titleMaterial.SetTexture(MainTexId, titleFont.material.mainTexture);
            labelMaterial.SetTexture(MainTexId, labelFont.material.mainTexture);
            // The glyph data above was read after this layout's own character requests, so a rebuild they caused is handled.
            fontsRebuilt = false;
            shownOnce = false;
        }

        /// <summary>Moves the switch indicator, recolours the labels and sets the progress fill. Allocates nothing.</summary>
        public void Refresh(float blend, float progress)
        {
            if (mesh == null || width == 0) return;
            if (float.IsNaN(blend)) blend = 0f;
            blend = Mathf.Clamp01(blend);
            bool progressSame = progress == shownProgress || (float.IsNaN(progress) && float.IsNaN(shownProgress));
            if (shownOnce && blend == shownBlend && progressSame) return;
            shownOnce = true;
            shownBlend = blend;
            shownProgress = progress;

            float x = Mathf.Round(Mathf.Lerp(baseSegmentX, featureSegmentX, blend));
            float w = Mathf.Round(Mathf.Lerp(baseSegmentWidth, featureSegmentWidth, blend));
            SetQuad(IndicatorQuad, x, switchTop, x + w, switchBottom, IndicatorColour.linear);

            ProgressFillWidth = float.IsNaN(progress) ? 0 : Mathf.RoundToInt(Mathf.Clamp01(progress) * width);
            RectInt bar = ProgressRect;
            SetQuad(FillQuad, 0, bar.y, ProgressFillWidth, bar.y + bar.height, FillColour.linear);

            Color baseColour = Color.Lerp(ActiveLabel, InactiveLabel, blend).linear;
            Color featureColour = Color.Lerp(InactiveLabel, ActiveLabel, blend).linear;
            for (int i = baseGlyphStart * 4; i < (baseGlyphStart + baseGlyphCount) * 4; i++) colours[i] = baseColour;
            for (int i = featureGlyphStart * 4; i < (featureGlyphStart + featureGlyphCount) * 4; i++) colours[i] = featureColour;

            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
        }

        /// <summary>Destroys the mesh, the materials and the overlay object.</summary>
        public void ReleaseResources()
        {
            DestroyObject(child);
            DestroyObject(mesh);
            DestroyObject(solidMaterial);
            DestroyObject(titleMaterial);
            DestroyObject(labelMaterial);
            child = null;
            mesh = null;
            solidMaterial = null;
            titleMaterial = null;
            labelMaterial = null;
            width = 0;
            height = 0;
        }

        private bool EnsureResources()
        {
            if (mesh != null) return true;
            if (titleFont == null || labelFont == null || shader == null)
            {
                Debug.LogWarning("[StagingShowcaseOverlay] fonts or shader not set; the overlay is off", this);
                return false;
            }

            int quads = SolidQuads + 2 * MaxGlyphs;
            vertices = new Vector3[quads * 4];
            colours = new Color[quads * 4];
            uvs = new Vector2[quads * 4];
            mesh = new Mesh { name = "Staging Overlay", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colours);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(QuadIndices(0, SolidQuads), 0, false);
            mesh.SetTriangles(QuadIndices(SolidQuads, MaxGlyphs), 1, false);
            mesh.SetTriangles(QuadIndices(SolidQuads + MaxGlyphs, MaxGlyphs), 2, false);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));

            solidMaterial = CreateMaterial("Staging Overlay Solid", null);
            titleMaterial = CreateMaterial("Staging Overlay Title", titleFont.material.mainTexture);
            labelMaterial = CreateMaterial("Staging Overlay Labels", labelFont.material.mainTexture);

            child = new GameObject("Staging Overlay") { hideFlags = HideFlags.DontSave };
            child.transform.SetParent(transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { solidMaterial, titleMaterial, labelMaterial };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic = false;
            child.SetActive(isActiveAndEnabled);
            return true;
        }

        private Material CreateMaterial(string materialName, Texture atlas)
        {
            var material = new Material(shader) { name = materialName, hideFlags = HideFlags.DontSave, renderQueue = 4000 };
            material.SetFloat(UseAtlasId, atlas != null ? 1f : 0f);
            if (atlas != null) material.SetTexture(MainTexId, atlas);
            return material;
        }

        private static int[] QuadIndices(int firstQuad, int quadCount)
        {
            var indices = new int[quadCount * 6];
            for (int q = 0; q < quadCount; q++)
            {
                int v = (firstQuad + q) * 4;
                int i = q * 6;
                indices[i] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = v + 2;
                indices[i + 3] = v;
                indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }
            return indices;
        }

        /// <summary>Writes one quad from a pixel rectangle (x right, y down from the top edge).</summary>
        private void SetQuad(int quad, float x0, float yTop0, float x1, float yTop1, Color colour)
        {
            int v = quad * 4;
            float halfW = 0.5f * width;
            float halfH = 0.5f * height;
            float left = x0 - halfW;
            float right = x1 - halfW;
            float bottom = height - yTop1 - halfH;
            float top = height - yTop0 - halfH;
            vertices[v] = new Vector3(left, bottom, 0f);
            vertices[v + 1] = new Vector3(left, top, 0f);
            vertices[v + 2] = new Vector3(right, top, 0f);
            vertices[v + 3] = new Vector3(right, bottom, 0f);
            colours[v] = colour;
            colours[v + 1] = colour;
            colours[v + 2] = colour;
            colours[v + 3] = colour;
        }

        /// <summary>Writes glyph quads from quad index first; returns the number of glyphs written.</summary>
        private int WriteText(Font font, string text, int size, int x, int baselineFromTop, int first, Color colour)
        {
            int count = Math.Min(text.Length, MaxGlyphs);
            float halfW = 0.5f * width;
            float halfH = 0.5f * height;
            float baseline = height - baselineFromTop - halfH;
            int pen = x;
            for (int i = 0; i < count; i++)
            {
                int v = (first + i) * 4;
                if (!font.GetCharacterInfo(text[i], out CharacterInfo info, size, FontStyle.Normal)) continue;
                float left = pen + info.minX - halfW;
                float right = pen + info.maxX - halfW;
                float bottom = baseline + info.minY;
                float top = baseline + info.maxY;
                vertices[v] = new Vector3(left, bottom, 0f);
                vertices[v + 1] = new Vector3(left, top, 0f);
                vertices[v + 2] = new Vector3(right, top, 0f);
                vertices[v + 3] = new Vector3(right, bottom, 0f);
                uvs[v] = info.uvBottomLeft;
                uvs[v + 1] = info.uvTopLeft;
                uvs[v + 2] = info.uvTopRight;
                uvs[v + 3] = info.uvBottomRight;
                colours[v] = colour;
                colours[v + 1] = colour;
                colours[v + 2] = colour;
                colours[v + 3] = colour;
                pen += info.advance;
            }
            return count;
        }

        private static int TextWidth(Font font, string text, int size)
        {
            int total = 0;
            int count = Math.Min(text.Length, MaxGlyphs);
            for (int i = 0; i < count; i++)
                if (font.GetCharacterInfo(text[i], out CharacterInfo info, size, FontStyle.Normal)) total += info.advance;
            return total;
        }

        private static int CapHeight(Font font, int size) =>
            font.GetCharacterInfo('H', out CharacterInfo info, size, FontStyle.Normal) ? info.maxY : Mathf.RoundToInt(0.7f * size);

        private static int Px(float reference, float k) => Math.Max(1, Mathf.RoundToInt(reference * k));

        private static Color Srgb(int r, int g, int b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
