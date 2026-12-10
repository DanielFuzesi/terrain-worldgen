using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    /// <summary>
    /// Batch entry points that write the generated shader files of a NoiseSettingsData asset or check they are current.
    /// </summary>
    public static class TerrainNoiseBatch
    {
        // -executeMethod DanielFuzesi.Terrain.Worldgen.Editor.TerrainNoiseBatch.GenerateBatch -noiseSettings <asset> [-terrainScene <scene>]
        public static void GenerateBatch()
        {
            try
            {
                NoiseSettingsData data = LoadForBatch(out TerrainNoiseWriter writer);
                writer.WriteGeneratedFiles(data);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                data = LoadForBatch(out writer);
                string folder = TerrainNoiseWriter.GetGeneratedFolder(data);
                foreach (TerrainNoiseWriter.GeneratedFile file in writer.GenerateFiles(data))
                    Debug.Log("TerrainNoiseBatch: wrote " + folder + "/" + file.FileName);
                bool upToDate = writer.IsUpToDate(data);
                Debug.Log("TerrainNoiseBatch: generated files are " + (upToDate ? "up to date." : "NOT up to date after writing."));
                Exit(upToDate ? 0 : 1);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Exit(2);
            }
        }

        // -executeMethod DanielFuzesi.Terrain.Worldgen.Editor.TerrainNoiseBatch.CheckBatch -noiseSettings <asset> [-terrainScene <scene>]
        public static void CheckBatch()
        {
            try
            {
                NoiseSettingsData data = LoadForBatch(out TerrainNoiseWriter writer);
                IReadOnlyList<string> stale = writer.GetStaleFiles(data);
                string folder = TerrainNoiseWriter.GetGeneratedFolder(data);
                foreach (string file in stale)
                    Debug.LogError("TerrainNoiseBatch: stale generated file " + folder + "/" + file);
                Debug.Log("TerrainNoiseBatch: " + (stale.Count == 0 ? "generated files are up to date in " + folder + "." : stale.Count + " stale generated file(s)."));
                Exit(stale.Count == 0 ? 0 : 1);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Exit(2);
            }
        }

        // The scene is opened before the asset is loaded: opening a scene unloads assets that only a local variable holds.
        private static NoiseSettingsData LoadForBatch(out TerrainNoiseWriter writer)
        {
            string scene = WorldgenEditorContext.GetArg("-terrainScene");
            if (!string.IsNullOrEmpty(scene) && WorldgenHosts.FindInLoadedScenes() == null)
                EditorSceneManager.OpenScene(scene);
            writer = new TerrainNoiseWriter();
            return WorldgenEditorContext.LoadNoiseSettings(WorldgenEditorContext.GetArg("-noiseSettings"));
        }

        private static void Exit(int code)
        {
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
