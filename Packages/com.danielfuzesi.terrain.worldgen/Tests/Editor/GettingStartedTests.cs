using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class GettingStartedTests
    {
        private const string UrlPattern =
            @"^https://github\.com/DanielFuzesi/terrain-(quadtree|worldgen|material)\.git\?path=/Packages/com\.danielfuzesi\.terrain\.\1#v\d+\.\d+\.\d+$";

        [Serializable]
        private class PackageManifest
        {
            public SampleEntry[] samples;
        }

        [Serializable]
        private class SampleEntry
        {
            public string displayName;
            public string path;
        }

        private static PackageInfo Package => PackageInfo.FindForAssembly(typeof(WorldgenGettingStartedWindow).Assembly);

        [Test]
        public void ViewBuildsWithTitleSummaryAndButtons()
        {
            VisualElement view = WorldgenGettingStartedWindow.CreateView();
            Assert.IsNotNull(view);
            Assert.AreEqual(Package.displayName, view.Q<Label>("gs-title").text);
            Assert.IsNotEmpty(view.Q<Label>("gs-summary").text);
            Assert.IsNotNull(view.Q<Button>("open-demo"));
            Assert.IsNotNull(view.Q<Button>("open-readme"));
            Assert.AreEqual(view.Query<TextField>("git-url").ToList().Count, view.Query<Button>("copy-url").ToList().Count);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void GitUrlsPointAtReleaseTags()
        {
            VisualElement view = WorldgenGettingStartedWindow.CreateView();
            var rows = view.Query<VisualElement>("gs-dep-row").ToList();
            CollectionAssert.AreEqual(new[] { "com.danielfuzesi.terrain.worldgen", "com.danielfuzesi.terrain.quadtree" }, rows.Select(r => (string)r.userData).ToArray());
            foreach (VisualElement row in rows)
            {
                string url = row.Q<TextField>("git-url").value;
                StringAssert.IsMatch(UrlPattern, url);
                if ((string)row.userData == WorldgenGettingStartedWindow.PackageName)
                    StringAssert.EndsWith("#v" + Package.version, url);
            }
        }

        [Test]
        public void MenuItemOpensTheWindow()
        {
            MenuItem item = typeof(WorldgenGettingStartedWindow).GetMethod("Open").GetCustomAttribute<MenuItem>();
            Assert.IsNotNull(item);
            Assert.AreEqual(WorldgenGettingStartedWindow.MenuPath, item.menuItem);
            Assert.AreEqual("Window/Terrain/Worldgen/Getting Started", WorldgenGettingStartedWindow.MenuPath);
        }

        [Test]
        public void OpensOnceOnlyOutsideBatchMode()
        {
            Assert.IsFalse(WorldgenGettingStartedWindow.ShouldOpenOnLoad(true, null));
            Assert.IsTrue(WorldgenGettingStartedWindow.ShouldOpenOnLoad(false, null));
            Assert.IsTrue(WorldgenGettingStartedWindow.ShouldOpenOnLoad(false, ""));
            Assert.IsFalse(WorldgenGettingStartedWindow.ShouldOpenOnLoad(false, "1"));
        }

        [Test]
        public void ReadmeUrlIsTheDocumentationUrl()
        {
            Assert.AreEqual(Package.documentationUrl, WorldgenGettingStartedWindow.ReadmeUrl);
        }

        [Test]
        public void DemoSampleHasOneScene()
        {
            string root = Package.resolvedPath;
            var manifest = JsonUtility.FromJson<PackageManifest>(File.ReadAllText(Path.Combine(root, "package.json")));
            SampleEntry sample = manifest.samples.FirstOrDefault(s => s.displayName == WorldgenGettingStartedWindow.SampleName);
            Assert.IsNotNull(sample, WorldgenGettingStartedWindow.SampleName);
            Assert.AreEqual(1, Directory.GetFiles(root + "/" + sample.path, "*.unity").Length);
        }

        [Test]
        public void TextHasNoDashCharacters()
        {
            VisualElement view = WorldgenGettingStartedWindow.CreateView();
            foreach (Label label in view.Query<Label>().ToList())
                Assert.IsFalse(HasDash(label.text), label.name + ": " + label.text);
            foreach (TextField field in view.Query<TextField>().ToList())
                Assert.IsFalse(HasDash(field.value), field.name + ": " + field.value);
        }

        [Test]
        public void SetupNamesExist()
        {
            MethodInfo show = typeof(TerrainNoiseEditor).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .FirstOrDefault(m => m.GetCustomAttribute<MenuItem>()?.menuItem == "Tools/Terrain Noise Editor");
            Assert.IsNotNull(show, "Tools/Terrain Noise Editor");
            Assert.AreEqual("SeedManager", typeof(SeedManager).Name);
        }

        private static bool HasDash(string text)
        {
            return text != null && text.Any(c => c >= (char)0x2012 && c <= (char)0x2015);
        }
    }
}
