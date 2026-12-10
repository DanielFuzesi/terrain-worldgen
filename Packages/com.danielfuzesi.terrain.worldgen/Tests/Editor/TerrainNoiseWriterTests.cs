using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class TerrainNoiseWriterTests
    {
        private static string TextOf(IReadOnlyList<TerrainNoiseWriter.GeneratedFile> files, string name)
        {
            TerrainNoiseWriter.GeneratedFile[] matches = files.Where(f => f.FileName == name).ToArray();
            Assert.AreEqual(1, matches.Length, "Expected exactly one generated " + name);
            return matches[0].Text;
        }

        [Test]
        public void GeneratedFilesMatchGolden()
        {
            IReadOnlyList<TerrainNoiseWriter.GeneratedFile> files = new TerrainNoiseWriter().GenerateFiles(WorldgenTestAssets.LoadFixture());
            foreach (string name in new[] { TerrainNoiseWriter.DefinitionsFileName, TerrainNoiseWriter.SamplingFileName, TerrainNoiseWriter.ValidationFileName })
                Assert.AreEqual(WorldgenTestAssets.ReadGolden(name), TextOf(files, name), name + " differs from the golden file.");
        }

        [Test]
        public void DefinitionsIncludeFastNoiseLiteFromPackage()
        {
            string definitions = TextOf(new TerrainNoiseWriter().GenerateFiles(WorldgenTestAssets.LoadFixture()), TerrainNoiseWriter.DefinitionsFileName);
            string[] lines = definitions.Split('\n');
            Assert.AreEqual("#include \"Packages/com.danielfuzesi.terrain.worldgen/Shaders/Noise/FastNoiseLite.hlsl\"", lines[8]);
        }

        [Test]
        public void GenerationIgnoresCurrentCulture()
        {
            NoiseSettingsData fixture = WorldgenTestAssets.LoadFixture();
            CultureInfo original = CultureInfo.CurrentCulture;
            string[] invariant;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                invariant = new TerrainNoiseWriter().GenerateFiles(fixture).Select(f => f.Text).ToArray();
                foreach (string culture in new[] { "hu-HU", "tr-TR" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    string[] texts = new TerrainNoiseWriter().GenerateFiles(fixture).Select(f => f.Text).ToArray();
                    CollectionAssert.AreEqual(invariant, texts, "Generated text changed under " + culture);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Test]
        public void HeightsWrapperFollowsQuadtreeInstall()
        {
            IReadOnlyList<TerrainNoiseWriter.GeneratedFile> files = new TerrainNoiseWriter().GenerateFiles(WorldgenTestAssets.LoadFixture());
#if DANIELFUZESI_TERRAIN_QUADTREE
            Assert.IsTrue(TerrainNoiseWriter.WritesHeightsKernel);
            Assert.AreEqual(4, files.Count);
            Assert.AreEqual(1, files.Count(f => f.FileName == TerrainNoiseWriter.HeightsFileName));
#else
            Assert.IsFalse(TerrainNoiseWriter.WritesHeightsKernel);
            Assert.AreEqual(3, files.Count);
            Assert.AreEqual(0, files.Count(f => f.FileName == TerrainNoiseWriter.HeightsFileName));
#endif
        }

        [Test]
        public void WritingOutsideAssetsIsRefused()
        {
            Assert.Throws<ArgumentException>(() =>
                new TerrainNoiseWriter().WriteGeneratedFilesTo(WorldgenTestAssets.LoadFixture(), "Packages/com.danielfuzesi.terrain.worldgen/Generated"));
        }

        [Test]
        public void GeneratedFolderRejectsMissingSettings()
        {
            Assert.Throws<ArgumentNullException>(() => TerrainNoiseWriter.GetGeneratedFolder(null));
            NoiseSettingsData clone = UnityEngine.Object.Instantiate(WorldgenTestAssets.LoadFixture());
            UnityEngine.Object.DestroyImmediate(clone);
            Assert.Throws<ArgumentNullException>(() => TerrainNoiseWriter.GetGeneratedFolder(clone));
        }

        [Test]
        public void StaleFilesAreReported()
        {
            NoiseSettingsData clone = UnityEngine.Object.Instantiate(WorldgenTestAssets.LoadFixture());
            try
            {
                clone.generatedFolder = WorldgenTestAssets.TempFolder;
                var writer = new TerrainNoiseWriter();
                CollectionAssert.AreEquivalent(new TerrainNoiseWriter().GenerateFiles(clone).Select(f => f.FileName).ToArray(),
                    writer.GetStaleFiles(clone).ToArray(), "Every file is stale before the first write.");
                using (new TempGeneratedFolder(clone))
                {
                    Assert.IsTrue(writer.IsUpToDate(clone));
                    string path = WorldgenTestAssets.TempFolder + "/" + TerrainNoiseWriter.SamplingFileName;
                    System.IO.File.AppendAllText(path, "// edited\n");
                    CollectionAssert.AreEqual(new[] { TerrainNoiseWriter.SamplingFileName }, writer.GetStaleFiles(clone).ToArray());
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clone);
            }
        }

        [Test]
        public void GeneratedFolderRules()
        {
            NoiseSettingsData fixture = WorldgenTestAssets.LoadFixture();
            Assert.AreEqual("Packages/com.danielfuzesi.terrain.worldgen/Tests/Fixtures/Generated", TerrainNoiseWriter.GetGeneratedFolder(fixture));

            NoiseSettingsData clone = UnityEngine.Object.Instantiate(fixture);
            try
            {
                clone.generatedFolder = "Assets/Some/Folder/";
                Assert.AreEqual("Assets/Some/Folder", TerrainNoiseWriter.GetGeneratedFolder(clone));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clone);
            }
        }
    }
}
