using System;
using System.Collections;
using System.Globalization;
using System.IO;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEngine;

/// <summary>
/// Renders one 1920x1080 PNG of the demo scene and exits. Dormant unless the command line has -demoCaptureOut.
/// Options: -demoCaptureOut png path, -demoCaptureFrames frames to wait once the patch is built (600).
/// Runs in the capture player built by WorldgenDemoBatch.BuildCapturePlayer: the editor in batch mode does not
/// finish its frames, so a capture there never completes.
/// </summary>
[DefaultExecutionOrder(-1000)]
public sealed class WorldgenDemoCapture : MonoBehaviour
{
    private const float WatchdogSeconds = 300f;

    private string outPath;
    private int frames = 600;
    private WorldgenPatchDemo patch;
    private RenderTexture target;
    private float startTime;
    private int frameCount;
    private bool done;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string path = Argument("-demoCaptureOut");
        if (string.IsNullOrEmpty(path)) return;
        var go = new GameObject("Demo Capture");
        DontDestroyOnLoad(go);
        var capture = go.AddComponent<WorldgenDemoCapture>();
        capture.outPath = path;
        string framesArg = Argument("-demoCaptureFrames");
        if (!string.IsNullOrEmpty(framesArg)) capture.frames = int.Parse(framesArg, CultureInfo.InvariantCulture);
        capture.Prepare();
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }

    private void Prepare()
    {
        startTime = Time.realtimeSinceStartup;
        Time.captureFramerate = 60;
        // Keep rendering when the window is on another desktop or loses focus.
        Application.runInBackground = true;
        Camera cam = Camera.main;
        if (cam == null)
        {
            Debug.LogError("[DemoCapture] no main camera");
            Quit(5);
            return;
        }
        target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
        cam.targetTexture = target;
        patch = FindFirstObjectByType<WorldgenPatchDemo>();
        if (patch == null)
        {
            Debug.LogError("[DemoCapture] no WorldgenPatchDemo in the scene");
            Quit(5);
        }
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup - startTime > WatchdogSeconds)
        {
            Debug.LogError("[DemoCapture] watchdog: no capture after " + WatchdogSeconds + " s");
            Quit(6);
        }
    }

    private void LateUpdate()
    {
        if (done || patch == null || !patch.IsReady) return;
        frameCount++;
        if (frameCount % 100 == 0) Debug.Log($"[DemoCapture] frame {frameCount} of {frames}");
        if (frameCount < frames) return;
        done = true;
        StartCoroutine(Capture());
    }

    private IEnumerator Capture()
    {
        // The camera renders into the target during this frame; read it once rendering is done.
        yield return new WaitForEndOfFrame();
        try
        {
            Camera cam = Camera.main;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)) ?? ".");
            File.WriteAllBytes(outPath, image.EncodeToPNG());
            Vector3 p = cam.transform.position;
            string json = "{\n" +
                          $"  \"graphicsDeviceName\": \"{SystemInfo.graphicsDeviceName}\",\n" +
                          $"  \"graphicsDeviceType\": \"{SystemInfo.graphicsDeviceType}\",\n" +
                          $"  \"frames\": {frames},\n" +
                          $"  \"cameraPosition\": [{p.x.ToString("R", CultureInfo.InvariantCulture)}, {p.y.ToString("R", CultureInfo.InvariantCulture)}, {p.z.ToString("R", CultureInfo.InvariantCulture)}],\n" +
                          $"  \"timeUtc\": \"{DateTime.UtcNow:O}\"\n" +
                          "}\n";
            File.WriteAllText(outPath + ".json", json);
            Debug.Log("[DemoCapture] wrote " + outPath);
            Quit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Quit(5);
        }
    }

    private static void Quit(int code)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(code);
#else
        Application.Quit(code);
#endif
    }
}
