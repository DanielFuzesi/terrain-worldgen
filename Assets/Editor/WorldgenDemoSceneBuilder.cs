using System;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the one demo scene, Assets/DemoStaged/FloatingPatchStaged.unity: the floating patch on the shared staging
/// rig, which frames, lights and turns it and captures it. Also creates the patch material and sets the build settings.
/// Never writes into Assets/TerrainStaging.
/// Batch: -batchmode -executeMethod WorldgenDemoSceneBuilder.Build
/// </summary>
public static class WorldgenDemoSceneBuilder
{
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

        BuildStagedScene();

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(StagedScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[DemoBuilder] built " + StagedScenePath);
    }

    // The demo and capture scene: the shared staging rig frames, lights and turns the patch.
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

    // The floating patch; its walls take the staging side colour and its plain geology the staging low colour.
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

    private static T LoadAsset<T>(string path) where T : UnityEngine.Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Could not load " + path);
    }

    private static SerializedProperty Set(SerializedObject so, string name)
    {
        return so.FindProperty(name) ?? throw new InvalidOperationException("No property " + name + " on " + so.targetObject.GetType().Name);
    }
}
