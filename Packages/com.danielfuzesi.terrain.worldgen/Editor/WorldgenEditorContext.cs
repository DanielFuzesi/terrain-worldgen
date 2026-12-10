using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    /// <summary>
    /// Finds the NoiseSettingsData asset and the terrain host the editor tools and batch entry points work with.
    /// </summary>
    public static class WorldgenEditorContext
    {
        public const string LastSettingsKey = "DanielFuzesi.Terrain.Worldgen.LastNoiseSettings";

        // The value after name on the command line, or null.
        public static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        // The asset last picked in the Terrain Noise Editor if it still loads, else the first one under Assets/,
        // else the first one anywhere, else null.
        public static NoiseSettingsData FindDefaultNoiseSettings()
        {
            string remembered = EditorPrefs.GetString(LastSettingsKey, "");
            if (!string.IsNullOrEmpty(remembered))
            {
                string path = AssetDatabase.GUIDToAssetPath(remembered);
                NoiseSettingsData data = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<NoiseSettingsData>(path);
                if (data != null) return data;
            }

            string[] guids = AssetDatabase.FindAssets("t:NoiseSettingsData", new[] { "Assets" });
            if (guids.Length == 0) guids = AssetDatabase.FindAssets("t:NoiseSettingsData");
            return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<NoiseSettingsData>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        public static void RememberNoiseSettings(NoiseSettingsData data)
        {
            if (data == null) return;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
            if (!string.IsNullOrEmpty(guid)) EditorPrefs.SetString(LastSettingsKey, guid);
        }

        // The asset at assetPathOrNull, or the default one when it is null or empty. Throws when nothing loads.
        public static NoiseSettingsData LoadNoiseSettings(string assetPathOrNull)
        {
            if (!string.IsNullOrEmpty(assetPathOrNull))
            {
                NoiseSettingsData data = AssetDatabase.LoadAssetAtPath<NoiseSettingsData>(assetPathOrNull);
                if (data == null) throw new InvalidOperationException("Could not load the NoiseSettingsData asset at " + assetPathOrNull + ".");
                return data;
            }

            NoiseSettingsData found = FindDefaultNoiseSettings();
            if (found == null) throw new InvalidOperationException("Could not find a NoiseSettingsData asset.");
            return found;
        }

        // The terrain in the loaded scenes. In batch mode, when none is loaded and a scene path is given, that scene is
        // opened first. Opening a scene unloads assets that only a local variable references.
        public static IWorldgenHost ResolveHost(string terrainScenePathOrNull)
        {
            IWorldgenHost host = WorldgenHosts.FindInLoadedScenes();
            if (host == null && Application.isBatchMode && !string.IsNullOrEmpty(terrainScenePathOrNull))
            {
                EditorSceneManager.OpenScene(terrainScenePathOrNull);
                host = WorldgenHosts.FindInLoadedScenes();
            }

            if (host == null)
                throw new InvalidOperationException("Open a scene with a terrain that implements IWorldgenHost first (in batch mode pass -terrainScene).");
            return host;
        }
    }
}
