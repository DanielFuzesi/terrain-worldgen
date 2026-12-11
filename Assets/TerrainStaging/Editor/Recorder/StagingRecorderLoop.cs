using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;
using UnityEngine.Rendering;

namespace DanielFuzesi.Terrain.Staging.Editor
{
    /// <summary>
    /// Records exactly one showcase loop to Captures/recorder/loop-hero-1080.mp4 with Unity Recorder, from an open
    /// editor: menu Tools > Terrain Staging > Record One Loop (Recorder), or ... With Overlay (Recorder). Uses the
    /// same square field of view, hero pose and integer frame clock as StagingMediaCapture. Recorder's camera input
    /// sizes the game view to 1080 x 1080 and captures the staging camera (tagged MainCamera), without supersampling.
    /// Recorder records frames LeadFrames to LeadFrames + 2n - 1 of its session (frame-interval mode), two loops in a
    /// row, and the frame clock is started so that its frame 0 falls on Recorder's frame LeadFrames: Recorder holds
    /// Time.timeScale at 0 until its first frame is written, so the first rendered frame with a non-zero time scale is
    /// its frame 1. The encoder starts at a lower quality, so only the second loop is kept: ffmpeg (on PATH) copies the
    /// stream from frame n on (StagingMediaEncode.KeepSecondPass; n must be a whole number of seconds).
    /// Compiled only when com.unity.recorder is installed. Check the result with
    /// python "Assets/TerrainStaging/Tools~/check_loop.py" expect Captures/recorder/loop-hero-1080.mp4 --frames 300 --size 1080
    /// </summary>
    [InitializeOnLoad]
    public static class StagingRecorderLoop
    {
        private const string PendingKey = "DanielFuzesi.Terrain.Staging.RecorderLoop.Pending";
        private const string OverlayKey = "DanielFuzesi.Terrain.Staging.RecorderLoop.Overlay";
        private const string OutputFile = "Captures/recorder/loop-hero-1080";
        private const string TwiceFile = OutputFile + ".twice";
        private const int Size = 1080;
        private const int Fps = 30;
        private const int LeadFrames = 3;

        private enum Step { FindRig, WaitSources, Warmup, Recording, Finishing }

        private static Step step;
        private static StagingRig rig;
        private static StagingShowcase showcase;
        private static RecorderController controller;
        private static int warmupLeft;
        private static int finishLeft;
        private static int frames;
        private static bool clockStarted;
        private static bool overlayOn;

        static StagingRecorderLoop()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tools/Terrain Staging/Record One Loop (Recorder)")]
        private static void RecordLoop() => Start(false);

        [MenuItem("Tools/Terrain Staging/Record One Loop With Overlay (Recorder)")]
        private static void RecordLoopWithOverlay() => Start(true);

        private static void Start(bool overlay)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[StagingRecorderLoop] leave Play mode first");
                return;
            }
            // Entering Play mode reloads the domain, so the request travels in SessionState.
            SessionState.SetBool(PendingKey, true);
            SessionState.SetBool(OverlayKey, overlay);
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                Cleanup();
                return;
            }
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            overlayOn = SessionState.GetBool(OverlayKey, false);
            SessionState.EraseBool(OverlayKey);
            step = Step.FindRig;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            switch (step)
            {
                case Step.FindRig:
                    if (!Setup()) Stop();
                    break;
                case Step.WaitSources:
                    foreach (MonoBehaviour behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (!(behaviour is IStagingCaptureSource source)) continue;
                        if (source.CaptureError != null)
                        {
                            Debug.LogError($"[StagingRecorderLoop] source {source.CaptureName}: {source.CaptureError}");
                            Stop();
                            return;
                        }
                        if (!source.IsReady) return;
                    }
                    warmupLeft = rig.Profile.captureWarmupFrames;
                    step = Step.Warmup;
                    break;
                case Step.Warmup:
                    if (--warmupLeft > 0) return;
                    StartRecording();
                    break;
                case Step.Recording:
                    // Recorder ends the session by itself after the last frame of the interval.
                    if (!clockStarted || controller.IsRecording())
                    {
                        if (clockStarted && showcase != null && showcase.FrameIndex > 2 * frames + 60)
                        {
                            Debug.LogError("[StagingRecorderLoop] Recorder did not finish one loop after the frame clock passed it");
                            Stop();
                        }
                        return;
                    }
                    finishLeft = 30;
                    step = Step.Finishing;
                    break;
                case Step.Finishing:
                    // Give Recorder a few editor updates to finish the file before Play mode ends.
                    if (--finishLeft > 0) return;
                    try
                    {
                        StagingMediaEncode.KeepSecondPass(Path.GetFullPath(TwiceFile + ".mp4"), Path.GetFullPath(OutputFile + ".mp4"), frames, Fps, "ffmpeg");
                        Debug.Log($"[StagingRecorderLoop] recorded {frames} frames (second of two loops) to {Path.GetFullPath(OutputFile + ".mp4")}");
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogError("[StagingRecorderLoop] could not keep the second loop: " + e.Message);
                    }
                    Stop();
                    break;
            }
        }

        private static bool Setup()
        {
            StagingRig[] rigs = Object.FindObjectsByType<StagingRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (rigs.Length != 1 || rigs[0].Profile == null || rigs[0].StagingCamera == null)
            {
                Debug.LogError($"[StagingRecorderLoop] the scene needs exactly one active StagingRig with a profile and a camera, found {rigs.Length}");
                return false;
            }
            rig = rigs[0];
            if (!rig.StagingCamera.CompareTag("MainCamera"))
            {
                Debug.LogError("[StagingRecorderLoop] the staging camera must be tagged MainCamera");
                return false;
            }
            showcase = null;
            foreach (StagingShowcase s in Object.FindObjectsByType<StagingShowcase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (s.isActiveAndEnabled && s.Target != null) showcase = s;
            if (showcase == null)
            {
                Debug.LogError("[StagingRecorderLoop] no active StagingShowcase with a target");
                return false;
            }
            // Square framing as in the capture player; Recorder's camera input renders to the 1080 x 1080 game view,
            // so the square render texture is not used here.
            RenderTexture square = StagingMediaCapture.BeginSquare(rig, rig.Profile.heroPose, Size);
            rig.StagingCamera.targetTexture = null;
            square.Release();
            Object.Destroy(square);
            var overlay = showcase.GetComponent<StagingShowcaseOverlay>();
            if (overlay != null) overlay.enabled = overlayOn;
            showcase.HoldBlend(0f);
            step = Step.WaitSources;
            return true;
        }

        private static void StartRecording()
        {
            frames = StagingShowcaseTiming.FramesPerLoop(showcase.LoopSeconds, Fps);
            if (frames % Fps != 0)
            {
                Debug.LogError($"[StagingRecorderLoop] a loop of {frames} frames is not a whole number of seconds; set the showcase timing to whole seconds");
                Stop();
                return;
            }
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            settings.SetRecordModeToFrameInterval(LeadFrames, LeadFrames + 2 * frames - 1);
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.FrameRate = Fps;
            settings.CapFrameRate = true;
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = "Staging Loop";
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4 };
            movie.ImageInputSettings = new CameraInputSettings { Source = ImageSource.MainCamera, OutputWidth = Size, OutputHeight = Size };
            movie.OutputFile = TwiceFile;
            settings.AddRecorderSettings(movie);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(OutputFile)) ?? ".");

            controller = new RecorderController(settings);
            clockStarted = false;
            controller.PrepareRecording();
            if (!controller.StartRecording())
            {
                Debug.LogError("[StagingRecorderLoop] Recorder did not start");
                Stop();
                return;
            }
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            Debug.Log($"[StagingRecorderLoop] recording two loops of {frames} frames at {Fps} fps");
            step = Step.Recording;
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (clockStarted || rig == null || camera != rig.StagingCamera || Time.timeScale == 0f) return;
            // This frame is Recorder's frame 1; its frame LeadFrames is LeadFrames - 1 frames later.
            clockStarted = true;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            showcase.BeginFrameClock(frames, Time.frameCount + LeadFrames - 1);
        }

        private static void Stop()
        {
            EditorApplication.update -= Tick;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            else Cleanup();
        }

        private static void Cleanup()
        {
            EditorApplication.update -= Tick;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            if (controller != null && controller.IsRecording()) controller.StopRecording();
            controller = null;
            if (showcase != null) showcase.Release();
            if (rig != null) StagingMediaCapture.EndSquare(rig, null);
            rig = null;
            showcase = null;
        }
    }
}
