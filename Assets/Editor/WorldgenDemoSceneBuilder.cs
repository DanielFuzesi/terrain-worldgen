using System;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the Floating Patch demo from one code path: the sample scene Assets/Demo/FloatingPatch.unity (plain camera
/// and sun, DemoLook with the staging values baked in) and the staged scene Assets/DemoStaged/FloatingPatchStaged.unity
/// (the shared staging rig, used for captures). Never writes into Assets/TerrainStaging.
/// Batch: -batchmode -executeMethod WorldgenDemoSceneBuilder.Build
/// </summary>
public static class WorldgenDemoSceneBuilder
{
    public const string SampleScenePath = "Assets/Demo/FloatingPatch.unity";
    public const string StagedScenePath = "Assets/DemoStaged/FloatingPatchStaged.unity";
    public const string ProfilePath = "Assets/TerrainStaging/TerrainStaging.asset";
    private const string RigPath = "Assets/TerrainStaging/StagingRig.prefab";
    private const string MaterialPath = "Assets/Demo/Materials/PatchVertexColour.mat";
    private const string ShaderPath = "Assets/Demo/Shaders/PatchVertexColour.shader";
    private const string SamplingPath = "Assets/Demo/Generated/TerrainNoiseSampling.compute";
    private const string GeologyPath = "Assets/Demo/Shaders/PatchGeology.compute";

    // Scene values of the demo: the patch is the subject and turns on the turntable.
    public const float SubjectSize = 8000f;
    public const bool FrameCamera = true;
    public const bool RotateSubject = true;

    // Staging profile fields a demo does not carry (capture only).
    public static readonly string[] CaptureFields = { "captureWidth", "captureHeight", "captureWarmupFrames", "capturePoses" };

    public static void Build()
    {
        try
        {
            BuildAll();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    private static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Demo/Materials")) AssetDatabase.CreateFolder("Assets/Demo", "Materials");
        Shader shader = LoadAsset<Shader>(ShaderPath);
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "PatchVertexColour" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        else
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
        }
        AssetDatabase.SaveAssets();

        // Opening a new scene unloads assets held only by a local variable, so each scene loads them again.
        BuildSampleScene();
        BuildStagedScene();

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(StagedScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[DemoBuilder] built " + SampleScenePath + " and " + StagedScenePath);
    }

    // The sample carries no staging code: a plain camera and sun, and DemoLook with the staging values.
    private static void BuildSampleScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var profile = LoadAsset<TerrainStagingProfile>(ProfilePath);

        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = cameraObject.AddComponent<Camera>();
        cameraObject.AddComponent<UniversalAdditionalCameraData>();

        var sunObject = new GameObject("Sun");
        var sun = sunObject.AddComponent<Light>();
        sun.type = LightType.Directional;

        WorldgenPatchDemo patch = CreatePatch(profile);

        var look = new GameObject("Demo Look").AddComponent<DemoLook>();
        BakeLook(look, profile, cam, sun, patch.transform);
        look.Apply();
        RenderSettings.sun = sun;

        if (!EditorSceneManager.SaveScene(scene, SampleScenePath)) throw new InvalidOperationException("could not save " + SampleScenePath);
    }

    // The repository's capture scene: the shared staging rig frames, lights and turns the patch.
    private static void BuildStagedScene()
    {
        if (!AssetDatabase.IsValidFolder("Assets/DemoStaged")) AssetDatabase.CreateFolder("Assets", "DemoStaged");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var profile = LoadAsset<TerrainStagingProfile>(ProfilePath);
        var rigObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadAsset<GameObject>(RigPath), scene);
        var rig = rigObject.GetComponent<StagingRig>();
        Camera cam = rig.GetComponentInChildren<Camera>();
        Light sun = rig.GetComponentInChildren<Light>();

        WorldgenPatchDemo patch = CreatePatch(profile);

        rig.Configure(profile, cam, sun, patch.transform, SubjectSize, FrameCamera, RotateSubject);
        rig.Apply();
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        RenderSettings.sun = sun;

        var link = new GameObject("Staging Link").AddComponent<WorldgenStagingLink>();
        var so = new SerializedObject(link);
        Set(so, "patch").objectReferenceValue = patch;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (!EditorSceneManager.SaveScene(scene, StagedScenePath)) throw new InvalidOperationException("could not save " + StagedScenePath);
    }

    // The floating patch of both scenes; its walls take the staging side colour.
    private static WorldgenPatchDemo CreatePatch(TerrainStagingProfile profile)
    {
        var patchObject = new GameObject("Floating Patch");
        patchObject.AddComponent<MeshFilter>();
        var renderer = patchObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = LoadAsset<Material>(MaterialPath);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var patch = patchObject.AddComponent<WorldgenPatchDemo>();
        var so = new SerializedObject(patch);
        Set(so, "samplingCompute").objectReferenceValue = LoadAsset<ComputeShader>(SamplingPath);
        Set(so, "geologyCompute").objectReferenceValue = LoadAsset<ComputeShader>(GeologyPath);
        Set(so, "sideColour").colorValue = profile.sideColour;
        Set(so, "plainColour").colorValue = profile.lowColour;
        so.ApplyModifiedPropertiesWithoutUndo();
        return patch;
    }

    /// <summary>Copies every staging value of the profile (capture fields excepted) into the DemoLook and sets its scene fields.</summary>
    public static void BakeLook(DemoLook look, TerrainStagingProfile profile, Camera cam, Light sun, Transform subject)
    {
        var from = new SerializedObject(profile);
        var to = new SerializedObject(look);
        SerializedProperty p = from.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "m_Script" || p.name == "heroPose" || Array.IndexOf(CaptureFields, p.name) >= 0) continue;
            if (to.FindProperty(p.name) == null) throw new InvalidOperationException("DemoLook has no field " + p.name);
            to.CopyFromSerializedProperty(p);
        }
        StagingPose hero = profile.heroPose;
        Set(to, "heroYawDegrees").floatValue = hero.yawDegrees;
        Set(to, "heroPitchDegrees").floatValue = hero.pitchDegrees;
        Set(to, "heroDistanceInSubjectSizes").floatValue = hero.distanceInSubjectSizes;
        Set(to, "heroTargetHeightInSubjectSizes").floatValue = hero.targetHeightInSubjectSizes;
        Set(to, "viewCamera").objectReferenceValue = cam;
        Set(to, "sun").objectReferenceValue = sun;
        Set(to, "subject").objectReferenceValue = subject;
        Set(to, "subjectSize").floatValue = SubjectSize;
        Set(to, "frameCamera").boolValue = FrameCamera;
        Set(to, "rotateSubject").boolValue = RotateSubject;
        to.ApplyModifiedPropertiesWithoutUndo();
    }

    private static T LoadAsset<T>(string path) where T : UnityEngine.Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Could not load " + path);
    }

    private static SerializedProperty Set(SerializedObject so, string name)
    {
        return so.FindProperty(name) ?? throw new InvalidOperationException("No property " + name + " on " + so.targetObject.GetType().Name);
    }
}
