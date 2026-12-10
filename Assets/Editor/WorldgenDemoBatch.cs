using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Batch entry for the demo screenshot. The editor in batch mode does not finish its frames, so the screenshot comes
/// from a small Windows player of the demo scene: build it with
///   -batchmode -quit -executeMethod WorldgenDemoBatch.BuildCapturePlayer -demoPlayerOut path/WorldgenDemo.exe
/// then run the player with -demoCaptureOut path.png [-demoCaptureFrames 600]
/// -screen-fullscreen 0 -screen-width 1920 -screen-height 1080. WorldgenDemoCapture renders, writes and quits.
/// </summary>
public static class WorldgenDemoBatch
{
    public static void BuildCapturePlayer()
    {
        string output = Argument("-demoPlayerOut");
        if (string.IsNullOrEmpty(output))
        {
            Debug.LogError("[DemoCapture] -demoPlayerOut <exe> is required");
            EditorApplication.Exit(2);
            return;
        }
        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Demo/FloatingPatch.unity" },
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"[DemoCapture] player build {report.summary.result}, {report.summary.totalErrors} errors");
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }
}
