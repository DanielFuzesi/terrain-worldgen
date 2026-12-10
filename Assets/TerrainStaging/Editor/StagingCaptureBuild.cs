using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DanielFuzesi.Terrain.Staging.Editor
{
    /// <summary>
    /// Builds the capture player: a Windows development player of one scene. The editor in batch mode does not finish
    /// its frames, so captures always come from this player. Batch use:
    ///   -batchmode -quit -buildTarget Win64 -executeMethod DanielFuzesi.Terrain.Staging.Editor.StagingCaptureBuild.BuildCapturePlayer
    ///   -capturePlayerOut Builds/Capture/MyCapture.exe [-captureScene Assets/.../MyScene.unity]
    /// then run the player with -captureOut Captures/name -screen-fullscreen 0 -screen-width 1920 -screen-height 1080.
    /// A build rewrites a few settings files (URP asset, project settings); discard those changes before committing.
    /// </summary>
    public static class StagingCaptureBuild
    {
        public static void BuildCapturePlayer()
        {
            string output = Argument("-capturePlayerOut");
            if (string.IsNullOrEmpty(output))
            {
                Debug.LogError("[StagingCapture] -capturePlayerOut <exe> is required");
                EditorApplication.Exit(2);
                return;
            }
            string scene = Argument("-captureScene");
            if (string.IsNullOrEmpty(scene))
            {
                foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                {
                    if (!s.enabled) continue;
                    scene = s.path;
                    break;
                }
            }
            if (string.IsNullOrEmpty(scene))
            {
                Debug.LogError("[StagingCapture] no -captureScene and no enabled scene in the build settings");
                EditorApplication.Exit(2);
                return;
            }
            try
            {
                EditorApplication.Exit(Build(scene, output) ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Tools/Terrain Staging/Build Capture Player")]
        private static void BuildActiveScene()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path))
            {
                Debug.LogError("[StagingCapture] save the scene before building a capture player");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(active.path, Path.Combine("Builds", "Capture", active.name + "Capture.exe"));
        }

        private static bool Build(string scene, string output)
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[StagingCapture] player build {report.summary.result}, {report.summary.totalErrors} errors");
            return report.summary.result == BuildResult.Succeeded;
        }

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
