using System;
using UnityEditor;
using UnityEngine;

namespace DanielFuzesi.Terrain.Staging.Editor
{
    /// <summary>
    /// Adds the showcase (StagingShowcase plus a disabled StagingShowcaseOverlay) to the staging rig. The prefab is
    /// extended in place, never rebuilt: module scenes hold overrides keyed by the rig's existing object IDs.
    /// </summary>
    public static class StagingShowcaseSetup
    {
        public const string RigPath = "Assets/TerrainStaging/StagingRig.prefab";
        public const string ProfilePath = "Assets/TerrainStaging/TerrainStaging.asset";
        public const string ShowcaseName = "Staging Showcase";
        public const string TitleFontPath = "Assets/TerrainStaging/Fonts/LibreFranklin-SemiBold.ttf";
        public const string LabelFontPath = "Assets/TerrainStaging/Fonts/LibreFranklin-Regular.ttf";
        public const string OverlayShaderPath = "Assets/TerrainStaging/Shaders/StagingOverlay.shader";

        /// <summary>Adds a "Staging Showcase" child with the showcase and the overlay (disabled) unless it exists.</summary>
        public static void AddShowcaseTo(GameObject rigRoot)
        {
            if (rigRoot == null) throw new ArgumentNullException(nameof(rigRoot));
            if (rigRoot.transform.Find(ShowcaseName) != null) return;

            var titleFont = Load<Font>(TitleFontPath);
            var labelFont = Load<Font>(LabelFontPath);
            var shader = Load<Shader>(OverlayShaderPath);

            var child = new GameObject(ShowcaseName);
            child.transform.SetParent(rigRoot.transform, false);
            var showcase = child.AddComponent<StagingShowcase>();
            var overlay = child.AddComponent<StagingShowcaseOverlay>();
            overlay.Configure(showcase, titleFont, labelFont, shader);
            overlay.enabled = false;
        }

        /// <summary>Adds the showcase to StagingRig.prefab in place and writes the profile asset (new fields).</summary>
        public static void EnsureRigPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(RigPath);
            try
            {
                AddShowcaseTo(root);
                PrefabUtility.SaveAsPrefabAsset(root, RigPath, out bool saved);
                if (!saved) throw new InvalidOperationException("could not save " + RigPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var profile = Load<TerrainStagingProfile>(ProfilePath);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException($"{typeof(T).Name} not found: {path}");
            return asset;
        }
    }
}
