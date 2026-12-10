using System;
using System.Collections.Generic;
using System.Reflection;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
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

    /// <summary>
    /// Checks that the sample scene bakes the staging values: every profile field (capture fields excepted) equals
    /// the same-named DemoLook field in the scene and the C# initialiser of a fresh DemoLook, the hero view equals
    /// heroPose, and the staged scene's rig uses the sample's subject size, framing and turntable switches.
    /// Batch: -batchmode -executeMethod WorldgenDemoBatch.CheckSampleBake (exit 0 all equal, 1 otherwise).
    /// </summary>
    public static void CheckSampleBake()
    {
        try
        {
            var differences = new List<string>();
            int equal = 0;

            // Load the profile after opening the scene: opening a scene unloads assets held only by a local variable.
            EditorSceneManager.OpenScene(WorldgenDemoSceneBuilder.SampleScenePath, OpenSceneMode.Single);
            var profile = AssetDatabase.LoadAssetAtPath<TerrainStagingProfile>(WorldgenDemoSceneBuilder.ProfilePath);
            if (profile == null) throw new InvalidOperationException("staging profile not found");
            DemoLook[] looks = UnityEngine.Object.FindObjectsByType<DemoLook>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (looks.Length != 1) throw new InvalidOperationException("expected one DemoLook in the sample scene, found " + looks.Length);
            CompareLook("scene", looks[0], profile, differences, ref equal);

            var temp = new GameObject("Sample Bake Check");
            try
            {
                CompareLook("initialiser", temp.AddComponent<DemoLook>(), profile, differences, ref equal);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }

            var sample = new SerializedObject(looks[0]);
            float size = sample.FindProperty("subjectSize").floatValue;
            bool frame = sample.FindProperty("frameCamera").boolValue;
            bool rotate = sample.FindProperty("rotateSubject").boolValue;
            EditorSceneManager.OpenScene(WorldgenDemoSceneBuilder.StagedScenePath, OpenSceneMode.Single);
            StagingRig[] rigs = UnityEngine.Object.FindObjectsByType<StagingRig>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (rigs.Length != 1) throw new InvalidOperationException("expected one StagingRig in the staged scene, found " + rigs.Length);
            var rig = new SerializedObject(rigs[0]);
            Count("rig.subjectSize", rig.FindProperty("subjectSize").floatValue == size, size, rig.FindProperty("subjectSize").floatValue, differences, ref equal);
            Count("rig.frameCamera", rig.FindProperty("frameCamera").boolValue == frame, frame, rig.FindProperty("frameCamera").boolValue, differences, ref equal);
            Count("rig.rotateSubject", rig.FindProperty("rotateSubject").boolValue == rotate, rotate, rig.FindProperty("rotateSubject").boolValue, differences, ref equal);

            foreach (string d in differences) Debug.LogError("[SampleBake] " + d);
            if (differences.Count == 0) Debug.Log($"[SampleBake] {equal} fields equal");
            EditorApplication.Exit(differences.Count == 0 ? 0 : 1);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    private static void CompareLook(string label, DemoLook look, TerrainStagingProfile profile, List<string> differences, ref int equal)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (FieldInfo field in typeof(TerrainStagingProfile).GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            if (field.Name == "heroPose" || Array.IndexOf(WorldgenDemoSceneBuilder.CaptureFields, field.Name) >= 0) continue;
            FieldInfo mirror = typeof(DemoLook).GetField(field.Name, flags);
            if (mirror == null)
            {
                differences.Add($"{label}: DemoLook has no field {field.Name}");
                continue;
            }
            object expected = field.GetValue(profile), actual = mirror.GetValue(look);
            Count(label + "." + field.Name, Equals(expected, actual), expected, actual, differences, ref equal);
        }
        StagingPose hero = profile.heroPose;
        Count(label + ".heroYawDegrees", look.heroYawDegrees == hero.yawDegrees, hero.yawDegrees, look.heroYawDegrees, differences, ref equal);
        Count(label + ".heroPitchDegrees", look.heroPitchDegrees == hero.pitchDegrees, hero.pitchDegrees, look.heroPitchDegrees, differences, ref equal);
        Count(label + ".heroDistanceInSubjectSizes", look.heroDistanceInSubjectSizes == hero.distanceInSubjectSizes, hero.distanceInSubjectSizes, look.heroDistanceInSubjectSizes, differences, ref equal);
        Count(label + ".heroTargetHeightInSubjectSizes", look.heroTargetHeightInSubjectSizes == hero.targetHeightInSubjectSizes, hero.targetHeightInSubjectSizes, look.heroTargetHeightInSubjectSizes, differences, ref equal);
    }

    private static void Count(string name, bool same, object expected, object actual, List<string> differences, ref int equal)
    {
        if (same) equal++;
        else differences.Add($"{name}: expected {expected}, found {actual}");
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }
}
