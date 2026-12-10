using System;
using System.IO;
using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using UnityEditor;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    /// <summary>The test settings asset, the golden generated files and a temporary generated folder under Assets/.</summary>
    public static class WorldgenTestAssets
    {
        public const string FixturePath = "Packages/com.danielfuzesi.terrain.worldgen/Tests/Fixtures/NoiseSettingsData.asset";
        public const string TempFolder = "Assets/__WorldgenTestGenerated";

        public static NoiseSettingsData LoadFixture()
        {
            NoiseSettingsData data = AssetDatabase.LoadAssetAtPath<NoiseSettingsData>(FixturePath);
            Assert.IsNotNull(data, "Could not load " + FixturePath);
            return data;
        }

        // Golden files live in a "~" folder, which Unity does not import, so they are read from disk.
        // The writer always writes "\n"; a Git install can check the golden files out with "\r\n", so those are folded.
        public static string ReadGolden(string fileName)
        {
            UnityEditor.PackageManager.PackageInfo package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(FixturePath);
            Assert.IsNotNull(package, "The worldgen package is not registered.");
            return File.ReadAllText(package.resolvedPath + "/Tests/Fixtures/Golden~/" + fileName).Replace("\r\n", "\n");
        }
    }

    /// <summary>Writes the generated files of a settings asset into Assets/__WorldgenTestGenerated and deletes the folder again.</summary>
    public sealed class TempGeneratedFolder : IDisposable
    {
        public string Folder => WorldgenTestAssets.TempFolder;
        public string SamplingPath => Folder + "/" + TerrainNoiseWriter.SamplingFileName;
        public string ValidationPath => Folder + "/" + TerrainNoiseWriter.ValidationFileName;
        public string HeightsPath => Folder + "/" + TerrainNoiseWriter.HeightsFileName;
        public string DefinitionsPath => Folder + "/" + TerrainNoiseWriter.DefinitionsFileName;

        public TempGeneratedFolder(NoiseSettingsData data)
        {
            Assert.IsFalse(AssetDatabase.IsValidFolder(Folder) || Directory.Exists(Folder),
                Folder + " already exists; delete it before running the tests.");
            new TerrainNoiseWriter().WriteGeneratedFilesTo(data, Folder);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        public void Dispose()
        {
            AssetDatabase.DeleteAsset(Folder);
        }
    }
}
