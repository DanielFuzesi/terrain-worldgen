using System;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Builds Assets/Demo/FloatingPatch.unity and its material from the demo assets.</summary>
public static class WorldgenDemoSceneBuilder
{
    private const string ScenePath = "Assets/Demo/FloatingPatch.unity";
    private const string MaterialPath = "Assets/Demo/Materials/PatchVertexColour.mat";
    private const string ShaderPath = "Assets/Demo/Shaders/PatchVertexColour.shader";
    private const string SamplingPath = "Assets/Demo/Generated/TerrainNoiseSampling.compute";
    private static readonly Color Background = new Color(0.79f, 0.83f, 0.86f, 1f);

    public static void Build()
    {
        try
        {
            if (!AssetDatabase.IsValidFolder("Assets/Demo/Materials")) AssetDatabase.CreateFolder("Assets/Demo", "Materials");

            Shader shader = Load<Shader>(ShaderPath);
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

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 10f;
            cam.farClipPlane = 40000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            var cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = false;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;
            cameraObject.AddComponent<PatchOrbitCamera>();

            var patchObject = new GameObject("Floating Patch");
            patchObject.AddComponent<MeshFilter>();
            var renderer = patchObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var patch = patchObject.AddComponent<WorldgenPatchDemo>();
            var so = new SerializedObject(patch);
            (so.FindProperty("samplingCompute") ?? throw new InvalidOperationException("No samplingCompute"))
                .objectReferenceValue = Load<ComputeShader>(SamplingPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Background;
            RenderSettings.fog = false;

            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[DemoBuilder] built " + ScenePath);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    private static T Load<T>(string path) where T : UnityEngine.Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Could not load " + path);
    }
}
