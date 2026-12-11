using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DanielFuzesi.Terrain.Staging.Tests
{
    public sealed class StagingShowcaseOverlayTests
    {
        private const string TitleFontPath = "Assets/TerrainStaging/Fonts/LibreFranklin-SemiBold.ttf";
        private const string LabelFontPath = "Assets/TerrainStaging/Fonts/LibreFranklin-Regular.ttf";
        private const string ShaderPath = "Assets/TerrainStaging/Shaders/StagingOverlay.shader";

        private sealed class TitleTarget : IStagingShowcaseTarget
        {
            public string ShowcaseTitle => "Terrain Base";
            public void SetFeatureBlend(float blend) { }
        }

        private GameObject overlayObject;
        private StagingShowcaseOverlay overlay;

        [SetUp]
        public void SetUp()
        {
            var titleFont = AssetDatabase.LoadAssetAtPath<Font>(TitleFontPath);
            var labelFont = AssetDatabase.LoadAssetAtPath<Font>(LabelFontPath);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            Assert.IsNotNull(titleFont, TitleFontPath);
            Assert.IsNotNull(labelFont, LabelFontPath);
            Assert.IsNotNull(shader, ShaderPath);
            Assert.AreEqual("Hidden/Terrain Staging/Overlay", shader.name);

            overlayObject = new GameObject("Test Overlay");
            var showcase = overlayObject.AddComponent<StagingShowcase>();
            showcase.SetTarget(new TitleTarget());
            overlay = overlayObject.AddComponent<StagingShowcaseOverlay>();
            overlay.Configure(showcase, titleFont, labelFont, shader);
        }

        [TearDown]
        public void TearDown()
        {
            if (overlay != null) overlay.ReleaseResources();
            if (overlayObject != null) Object.DestroyImmediate(overlayObject);
        }

        [Test]
        public void LayoutScalesWithTheImageHeight()
        {
            overlay.Layout(1080, 1080, 40f, 10f);
            RectInt panel1080 = overlay.PanelRect;
            RectInt bar1080 = overlay.ProgressRect;
            overlay.Layout(2160, 2160, 40f, 10f);
            RectInt panel2160 = overlay.PanelRect;
            RectInt bar2160 = overlay.ProgressRect;

            Assert.AreEqual(new RectInt(40, 40, panel1080.width, panel1080.height), panel1080);
            Assert.Greater(panel1080.width, 100);
            Assert.Greater(panel1080.height, 44 + 2 * 22);
            Assert.LessOrEqual(Math.Abs(panel2160.x - 2 * panel1080.x), 2, $"x: {panel1080} and {panel2160}");
            Assert.LessOrEqual(Math.Abs(panel2160.y - 2 * panel1080.y), 2, $"y: {panel1080} and {panel2160}");
            Assert.LessOrEqual(Math.Abs(panel2160.width - 2 * panel1080.width), 2, $"width: {panel1080} and {panel2160}");
            Assert.LessOrEqual(Math.Abs(panel2160.height - 2 * panel1080.height), 2, $"height: {panel1080} and {panel2160}");

            Assert.AreEqual(new RectInt(0, 1080 - 6, 1080, 6), bar1080);
            Assert.AreEqual(new RectInt(0, 2160 - 12, 2160, 12), bar2160);
        }

        [Test]
        public void NoProgressMeansNoFill()
        {
            overlay.Layout(1080, 1080, 40f, 10f);
            overlay.Refresh(0.5f, 0.5f);
            Assert.AreEqual(540, overlay.ProgressFillWidth);
            overlay.Refresh(1f, float.NaN);
            Assert.AreEqual(0, overlay.ProgressFillWidth);
        }

        [Test]
        public void RefreshAllocatesNothing()
        {
            GcAllocCounter.AssertCounterWorks();
            overlay.Layout(1080, 1080, 40f, 10f);
            for (int i = 0; i < 10; i++) overlay.Refresh(i * 0.1f, i * 0.05f);

            Action run = () =>
            {
                for (int i = 0; i < 1000; i++) overlay.Refresh((i % 100) * 0.01f, i * 0.001f);
            };
            Assert.AreEqual(0, GcAllocCounter.Count(run), "managed allocations in 1000 Refresh calls");
        }
    }
}
