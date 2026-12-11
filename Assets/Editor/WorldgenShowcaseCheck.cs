using System;
using System.Collections.Generic;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

/// <summary>
/// Checks the demo scene's showcase wiring: WorldgenStagingLink is the only showcase target, the showcase animates and
/// holds Feature for comparison captures, the patch has its geology kernel, and setting the blend allocates nothing.
/// Opens the scene and never saves anything. Every problem is logged with [ShowcaseCheck].
/// Batch: -batchmode -executeMethod WorldgenShowcaseCheck.Run (exit 0 pass, 1 fail)
/// </summary>
public static class WorldgenShowcaseCheck
{
    private const string Tag = "[ShowcaseCheck] ";

    public static void Run()
    {
        var problems = new List<string>();
        try
        {
            Check(problems);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            problems.Add("exception: " + e.Message);
        }

        foreach (string problem in problems) Debug.LogError(Tag + problem);
        Debug.Log(Tag + (problems.Count == 0 ? "PASS" : "FAIL, " + problems.Count + " problem(s)"));
        EditorApplication.Exit(problems.Count == 0 ? 0 : 1);
    }

    private static void Check(List<string> problems)
    {
        EditorSceneManager.OpenScene(WorldgenDemoSceneBuilder.StagedScenePath, OpenSceneMode.Single);

        var targets = new List<MonoBehaviour>();
        foreach (MonoBehaviour behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (behaviour is IStagingShowcaseTarget) targets.Add(behaviour);
        if (targets.Count != 1) problems.Add("expected exactly one IStagingShowcaseTarget, found " + targets.Count);
        var link = targets.Count == 1 ? targets[0] as WorldgenStagingLink : null;
        if (targets.Count == 1 && link == null) problems.Add("the showcase target is " + targets[0].GetType().Name + ", not WorldgenStagingLink");
        if (link != null && link.ShowcaseTitle != "Terrain Worldgen") problems.Add("ShowcaseTitle is \"" + link.ShowcaseTitle + "\"");

        StagingShowcase[] showcases = Object.FindObjectsByType<StagingShowcase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (showcases.Length != 1) problems.Add("expected exactly one StagingShowcase, found " + showcases.Length);
        else
        {
            var so = new SerializedObject(showcases[0]);
            float stillBlend = so.FindProperty("stillBlend").floatValue;
            bool animate = so.FindProperty("animate").boolValue;
            if (stillBlend != 1f) problems.Add("StagingShowcase stillBlend is " + stillBlend + ", expected 1");
            if (!animate) problems.Add("StagingShowcase animate is off");
        }

        WorldgenPatchDemo[] patches = Object.FindObjectsByType<WorldgenPatchDemo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (patches.Length != 1)
        {
            problems.Add("expected exactly one WorldgenPatchDemo, found " + patches.Length);
            return;
        }
        WorldgenPatchDemo patch = patches[0];
        var patchSo = new SerializedObject(patch);
        if (patchSo.FindProperty("geologyCompute").objectReferenceValue == null) problems.Add("WorldgenPatchDemo geologyCompute is not set");
        float featureBlend = patchSo.FindProperty("featureBlend").floatValue;
        if (featureBlend != 1f) problems.Add("WorldgenPatchDemo featureBlend is " + featureBlend + ", expected 1");

        if (link == null) return;

        // Allocation: the profiler's GC.Alloc samples on this thread (GC.GetAllocatedBytesForCurrentThread stays at 0 in
        // the editor). The positive control proves the counter sees an allocation.
        byte[] probe = null;
        int control = CountAllocations(() => probe = new byte[1024]);
        if (control < 1 || probe.Length != 1024) problems.Add("the allocation counter does not see new byte[1024] (count " + control + ")");
        else Debug.Log(Tag + "allocation counter control: " + control + " sample(s) for new byte[1024]");

        for (int i = 0; i < 10; i++) link.SetFeatureBlend(i * 0.1f);
        float last = float.NaN;
        int allocations = CountAllocations(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                last = (i % 101) / 100f;
                link.SetFeatureBlend(last);
            }
        });
        Debug.Log(Tag + "GC.Alloc samples in 1000 SetFeatureBlend calls: " + allocations);
        if (allocations != 0) problems.Add("1000 SetFeatureBlend calls allocated (" + allocations + " GC.Alloc samples)");
        if (patch.FeatureBlend != last) problems.Add("patch FeatureBlend is " + patch.FeatureBlend + " after the last call, expected " + last);
    }

    private static int CountAllocations(Action action)
    {
        Recorder recorder = Recorder.Get("GC.Alloc");
        recorder.enabled = false;
        recorder.FilterToCurrentThread();
        recorder.enabled = true;
        action();
        recorder.enabled = false;
        int count = recorder.sampleBlockCount;
        recorder.CollectFromAllThreads();
        return count;
    }
}
