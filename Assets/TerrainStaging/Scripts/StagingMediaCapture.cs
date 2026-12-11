using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// Square (1:1) stills and one-loop frame sequences of the showcase, then quits. Dormant unless the command line has
    /// -mediaOut &lt;folder&gt;. Runs in the capture player (StagingCaptureBuild.BuildCapturePlayer). Options:
    /// -mediaMode shots|loop|both (both), -mediaPose name (hero), -mediaSize 1080|2160 (1080),
    /// -mediaSupersample 1|2 (2), -mediaBlends a,b (0,1), -mediaFps n (30), -mediaOverlay 0|1 (0), -mediaView name,
    /// -mediaWarmupFrames n (profile), -mediaSettleFrames n (2), -mediaWatchdog s (900).
    /// Writes shot-&lt;pose&gt;[-&lt;view&gt;]-blend&lt;NNN&gt;-&lt;size&gt;.png, loop-&lt;pose&gt;[-&lt;view&gt;]-&lt;size&gt;/frame_&lt;k&gt;.png
    /// for k below the loop's frame count plus wrap.png (the frame after the last, equal to frame 0), media.json and
    /// run.json. The loop is timed by the showcase's integer frame clock at Time.captureFramerate = fps, so the frames
    /// form a seamless loop. Exit codes: 0 done, 2 bad option, 5 error, 6 watchdog, 7 wrap frame differs from frame 0.
    /// Readback uses ReadPixels: this code only runs in a capture player started with -mediaOut.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class StagingMediaCapture : MonoBehaviour
    {
        private const string Format = "terrain-staging-media/1";

        private string folder;
        private bool doShots = true;
        private bool doLoop = true;
        private string poseName = "hero";
        private int size = 1080;
        private int supersample = 2;
        private float[] blends = { 0f, 1f };
        private int fps = 30;
        private bool overlayOn;
        private string view;
        private int warmupFrames = -1;
        private int settleFrames = 2;
        private float watchdogSeconds = 900f;

        private StagingRig rig;
        private StagingShowcase showcase;
        private StagingShowcaseOverlay overlay;
        private StagingPose pose;
        private RenderTexture renderTarget;
        private RenderTexture outputTarget;
        private Texture2D image;
        private float startTime;
        private bool finished;

        private readonly List<string> shotFiles = new List<string>();
        private int loopFrames;
        private string loopFolder;
        private bool wrapMatches;
        private RectInt? progressRect;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string output = Argument("-mediaOut");
            if (string.IsNullOrEmpty(output)) return;
            if (Argument("-captureOut") != null)
            {
                Debug.LogError("[StagingMediaCapture] -mediaOut and -captureOut cannot be combined");
                Quit(2);
                return;
            }
            var go = new GameObject("Staging Media Capture");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<StagingMediaCapture>();
            capture.folder = Path.GetFullPath(output);
            if (!capture.ParseOptions()) return;
            capture.Prepare();
        }

        // ---------------------------------------------------------------- square camera setup (also used by the Recorder menu)

        /// <summary>
        /// Prepares the rig for a square capture: CaptureActive, the turntable at its start angle, the square field of
        /// view, the pose, and a renderSize x renderSize render texture (depth 24, ARGB32 sRGB) as the camera target.
        /// </summary>
        public static RenderTexture BeginSquare(StagingRig rig, in StagingPose pose, int renderSize)
        {
            if (rig == null) throw new ArgumentNullException(nameof(rig));
            TerrainStagingProfile profile = rig.Profile;
            Camera camera = rig.StagingCamera;
            if (profile == null || camera == null) throw new InvalidOperationException("the StagingRig has no profile or no camera");
            StagingRig.CaptureActive = true;
            rig.SetSubjectYaw(profile.turntableStartDegrees);
            camera.fieldOfView = profile.squareFieldOfView;
            rig.PlacePose(pose);
            var target = new RenderTexture(renderSize, renderSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                name = "Staging Square Target"
            };
            target.Create();
            camera.targetTexture = target;
            return target;
        }

        /// <summary>Undoes BeginSquare: clears the camera target, releases the texture, restores the field of view.</summary>
        public static void EndSquare(StagingRig rig, RenderTexture target)
        {
            if (rig != null && rig.StagingCamera != null)
            {
                Camera camera = rig.StagingCamera;
                if (camera.targetTexture == target) camera.targetTexture = null;
                if (rig.Profile != null) camera.fieldOfView = rig.Profile.fieldOfView;
            }
            if (target != null)
            {
                target.Release();
                if (Application.isPlaying) Destroy(target);
                else DestroyImmediate(target);
            }
            StagingRig.CaptureActive = false;
        }

        // ---------------------------------------------------------------- options

        private bool ParseOptions()
        {
            string mode = Argument("-mediaMode");
            if (mode != null)
            {
                if (mode == "shots") doLoop = false;
                else if (mode == "loop") doShots = false;
                else if (mode != "both") return Bad("-mediaMode must be shots, loop or both, got " + mode);
            }
            string value = Argument("-mediaPose");
            if (value != null) poseName = value;
            if (!ParseChoice("-mediaSize", ref size, 1080, 2160)) return false;
            if (!ParseChoice("-mediaSupersample", ref supersample, 1, 2)) return false;
            value = Argument("-mediaBlends");
            if (value != null)
            {
                string[] parts = value.Split(',');
                blends = new float[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out blends[i])
                        || !(blends[i] >= 0f && blends[i] <= 1f))
                        return Bad("-mediaBlends needs numbers from 0 to 1, got " + value);
                }
            }
            if (!ParseInt("-mediaFps", ref fps, 1, 120)) return false;
            int overlayValue = 0;
            if (!ParseChoice("-mediaOverlay", ref overlayValue, 0, 1)) return false;
            overlayOn = overlayValue == 1;
            value = Argument("-mediaView");
            if (!string.IsNullOrEmpty(value)) view = value;
            if (!ParseInt("-mediaWarmupFrames", ref warmupFrames, 0, 100000)) return false;
            if (!ParseInt("-mediaSettleFrames", ref settleFrames, 0, 100000)) return false;
            int watchdog = (int)watchdogSeconds;
            if (!ParseInt("-mediaWatchdog", ref watchdog, 1, 86400)) return false;
            watchdogSeconds = watchdog;
            return true;
        }

        private bool ParseChoice(string name, ref int field, int a, int b)
        {
            string value = Argument(name);
            if (value == null) return true;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && (parsed == a || parsed == b))
            {
                field = parsed;
                return true;
            }
            return Bad($"{name} must be {a} or {b}, got {value}");
        }

        private bool ParseInt(string name, ref int field, int min, int max)
        {
            string value = Argument(name);
            if (value == null) return true;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= min && parsed <= max)
            {
                field = parsed;
                return true;
            }
            return Bad($"{name} must be a whole number from {min} to {max}, got {value}");
        }

        private bool Bad(string message)
        {
            Fail(2, message);
            return false;
        }

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        // ---------------------------------------------------------------- run

        private void Prepare()
        {
            startTime = Time.realtimeSinceStartup;
            // Keep rendering when the window is on another desktop or loses focus.
            Application.runInBackground = true;
            Time.captureFramerate = fps;
            QualitySettings.vSyncCount = 0;

            StagingRig[] rigs = FindObjectsByType<StagingRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (rigs.Length != 1)
            {
                Fail(5, $"the scene needs exactly one active StagingRig, found {rigs.Length}");
                return;
            }
            rig = rigs[0];
            TerrainStagingProfile profile = rig.Profile;
            if (profile == null || rig.StagingCamera == null)
            {
                Fail(5, "the StagingRig has no profile or no camera");
                return;
            }

            var active = new List<StagingShowcase>();
            foreach (StagingShowcase s in FindObjectsByType<StagingShowcase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (s.isActiveAndEnabled && s.Target != null) active.Add(s);
            if (active.Count != 1)
            {
                Fail(5, $"the scene needs exactly one active StagingShowcase with a target, found {active.Count}");
                return;
            }
            showcase = active[0];
            overlay = showcase.GetComponent<StagingShowcaseOverlay>();
            if (overlayOn && overlay == null)
            {
                Fail(5, "-mediaOverlay 1 needs a StagingShowcaseOverlay next to the StagingShowcase");
                return;
            }

            if (poseName == profile.heroPose.name)
            {
                pose = profile.heroPose;
            }
            else
            {
                int index = Array.FindIndex(profile.capturePoses ?? Array.Empty<StagingPose>(), p => p.name == poseName);
                if (index < 0)
                {
                    Fail(2, "unknown pose in -mediaPose: " + poseName);
                    return;
                }
                pose = profile.capturePoses[index];
            }

            if (view != null)
            {
                var views = showcase.Target as IStagingShowcaseViews;
                bool known = false;
                if (views != null && views.ShowcaseViews != null)
                    foreach (string name in views.ShowcaseViews)
                        known |= name == view;
                if (!known || !views.SetShowcaseView(view))
                {
                    Fail(2, "unknown view in -mediaView: " + view);
                    return;
                }
            }
            if (warmupFrames < 0) warmupFrames = profile.captureWarmupFrames;

            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e)
            {
                Fail(5, "cannot create " + folder + ": " + e.Message);
                return;
            }

            renderTarget = BeginSquare(rig, pose, size * supersample);
            if (supersample > 1)
            {
                outputTarget = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    antiAliasing = 1,
                    name = "Staging Square Output"
                };
                outputTarget.Create();
            }
            image = new Texture2D(size, size, TextureFormat.RGB24, false);
            if (overlay != null) overlay.enabled = overlayOn;

            Debug.Log($"[StagingMediaCapture] {(doShots ? "shots " : "")}{(doLoop ? "loop " : "")}pose {pose.name}, {size} px (render {size * supersample}), " +
                      $"overlay {(overlayOn ? 1 : 0)}, view {view ?? "none"}, into {folder}");
            StartCoroutine(Run());
        }

        private void Update()
        {
            if (!finished && Time.realtimeSinceStartup - startTime > watchdogSeconds)
                Fail(6, "watchdog: the capture did not finish within " + watchdogSeconds + " s");
        }

        private static List<IStagingCaptureSource> FindSources()
        {
            var sources = new List<IStagingCaptureSource>();
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (behaviour is IStagingCaptureSource source) sources.Add(source);
            return sources;
        }

        private IEnumerator Run()
        {
            List<IStagingCaptureSource> sources = FindSources();
            while (true)
            {
                bool ready = true;
                foreach (IStagingCaptureSource source in sources)
                {
                    if (source.CaptureError != null)
                    {
                        Fail(5, $"source {source.CaptureName}: {source.CaptureError}");
                        yield break;
                    }
                    ready &= source.IsReady;
                }
                if (ready) break;
                yield return null;
            }

            showcase.HoldBlend(0f);
            for (int i = 0; i < warmupFrames; i++) yield return null;

            string suffix = view != null ? "-" + view : "";
            if (doShots)
            {
                foreach (float blend in blends)
                {
                    showcase.HoldBlend(blend);
                    for (int i = 0; i < settleFrames; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    string file = $"shot-{pose.name}{suffix}-blend{Mathf.RoundToInt(blend * 100f):000}-{size}.png";
                    if (!TryRead(out byte[] png) || !TryWrite(file, png)) yield break;
                    shotFiles.Add(file);
                    Debug.Log($"[StagingMediaCapture] wrote {file}");
                }
            }

            if (doLoop)
            {
                showcase.HoldBlend(0f);
                for (int i = 0; i < warmupFrames; i++) yield return null;
                loopFrames = StagingShowcaseTiming.FramesPerLoop(showcase.LoopSeconds, fps);
                loopFolder = $"loop-{pose.name}{suffix}-{size}";
                try
                {
                    Directory.CreateDirectory(Path.Combine(folder, loopFolder));
                }
                catch (Exception e)
                {
                    Fail(5, "cannot create the loop folder: " + e.Message);
                    yield break;
                }
                if (overlayOn && overlay != null)
                {
                    RectInt r = overlay.ProgressRect;
                    progressRect = new RectInt(r.x / supersample, r.y / supersample, r.width / supersample, r.height / supersample);
                }

                showcase.BeginFrameClock(loopFrames);
                byte[] first = null;
                int expected = 0;
                while (true)
                {
                    yield return new WaitForEndOfFrame();
                    int k = showcase.FrameIndex;
                    if (k < 0 && expected == 0) continue;   // the clock starts at the next Update
                    if (k != expected)
                    {
                        Fail(5, $"frame clock skipped: expected frame {expected}, got {k}");
                        yield break;
                    }
                    if (!TryRead(out byte[] png)) yield break;
                    if (k < loopFrames)
                    {
                        if (k == 0) first = png;
                        if (!TryWrite(Path.Combine(loopFolder, $"frame_{k:00000}.png"), png)) yield break;
                        if (k % 50 == 0) Debug.Log($"[StagingMediaCapture] loop frame {k} of {loopFrames}");
                        expected++;
                        continue;
                    }
                    if (!TryWrite(Path.Combine(loopFolder, "wrap.png"), png)) yield break;
                    wrapMatches = SameBytes(first, png);
                    break;
                }
                showcase.Release();
                Debug.Log($"[StagingMediaCapture] loop of {loopFrames} frames, wrap frame {(wrapMatches ? "matches" : "differs from")} frame 0");
            }

            try
            {
                WriteText(Path.Combine(folder, "media.json"), MediaJson());
                WriteText(Path.Combine(folder, "run.json"), RunJson());
            }
            catch (Exception e)
            {
                Fail(5, e.ToString());
                yield break;
            }
            if (doLoop && !wrapMatches)
            {
                Fail(7, "the wrap frame differs from frame 0: the loop is not seamless");
                yield break;
            }
            finished = true;
            EndSquare(rig, renderTarget);
            Debug.Log("[StagingMediaCapture] wrote " + folder);
            Quit(0);
        }

        private bool TryRead(out byte[] png)
        {
            png = null;
            try
            {
                RenderTexture source = renderTarget;
                if (outputTarget != null)
                {
                    // Exactly half size with bilinear sampling: each output pixel is the mean of a 2 x 2 block.
                    Graphics.Blit(renderTarget, outputTarget);
                    source = outputTarget;
                }
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = source;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                image.Apply(false);
                RenderTexture.active = previous;
                png = image.EncodeToPNG();
                return true;
            }
            catch (Exception e)
            {
                Fail(5, e.ToString());
                return false;
            }
        }

        private bool TryWrite(string relative, byte[] bytes)
        {
            try
            {
                File.WriteAllBytes(Path.Combine(folder, relative), bytes);
                return true;
            }
            catch (Exception e)
            {
                Fail(5, "cannot write " + relative + ": " + e.Message);
                return false;
            }
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // ---------------------------------------------------------------- JSON

        private string MediaJson()
        {
            StagingShowcaseTiming timing = showcase.Timing;
            IStagingShowcaseTarget target = showcase.Target;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": ").Append(StagingCapture.Quote(Format)).Append(",\n");
            sb.Append("  \"scene\": ").Append(StagingCapture.Quote(SceneManager.GetActiveScene().name)).Append(",\n");
            sb.Append("  \"title\": ").Append(StagingCapture.Quote(showcase.Title)).Append(",\n");
            sb.Append("  \"target\": ").Append(StagingCapture.Quote(target != null ? target.GetType().FullName : "")).Append(",\n");
            sb.Append("  \"pose\": { \"name\": ").Append(StagingCapture.Quote(pose.name))
              .Append(", \"yaw\": ").Append(Num(pose.yawDegrees))
              .Append(", \"pitch\": ").Append(Num(pose.pitchDegrees))
              .Append(", \"distance\": ").Append(Num(pose.distanceInSubjectSizes))
              .Append(", \"targetHeight\": ").Append(Num(pose.targetHeightInSubjectSizes)).Append(" },\n");
            sb.Append("  \"fieldOfView\": ").Append(Num(rig.Profile.squareFieldOfView)).Append(",\n");
            sb.Append("  \"size\": ").Append(Int(size)).Append(",\n");
            sb.Append("  \"supersample\": ").Append(Int(supersample)).Append(",\n");
            sb.Append("  \"overlay\": ").Append(overlayOn ? "true" : "false").Append(",\n");
            sb.Append("  \"view\": ").Append(view != null ? StagingCapture.Quote(view) : "null").Append(",\n");
            sb.Append("  \"timing\": { \"blendIn\": ").Append(Num(timing.BlendIn))
              .Append(", \"holdFeature\": ").Append(Num(timing.HoldFeature))
              .Append(", \"blendOut\": ").Append(Num(timing.BlendOut))
              .Append(", \"holdBase\": ").Append(Num(timing.HoldBase))
              .Append(", \"ease\": ").Append(StagingCapture.Quote(timing.Ease.ToString()))
              .Append(", \"loopSeconds\": ").Append(Num(timing.LoopSeconds)).Append(" },\n");
            sb.Append("  \"shots\": [");
            for (int i = 0; i < shotFiles.Count; i++)
            {
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    { \"blend\": ").Append(Num(blends[i])).Append(", \"file\": ").Append(StagingCapture.Quote(shotFiles[i])).Append(" }");
            }
            sb.Append(shotFiles.Count > 0 ? "\n  ],\n" : "],\n");
            if (doLoop)
            {
                sb.Append("  \"loop\": { \"fps\": ").Append(Int(fps))
                  .Append(", \"frames\": ").Append(Int(loopFrames))
                  .Append(", \"folder\": ").Append(StagingCapture.Quote(loopFolder))
                  .Append(", \"wrapMatchesFirst\": ").Append(wrapMatches ? "true" : "false")
                  .Append(", \"progressRect\": ");
                if (progressRect.HasValue)
                {
                    RectInt r = progressRect.Value;
                    sb.Append('[').Append(Int(r.x)).Append(", ").Append(Int(r.y)).Append(", ").Append(Int(r.width)).Append(", ").Append(Int(r.height)).Append(']');
                }
                else
                {
                    sb.Append("null");
                }
                sb.Append(" }\n");
            }
            else
            {
                sb.Append("  \"loop\": null\n");
            }
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string RunJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"unityVersion\": ").Append(StagingCapture.Quote(Application.unityVersion)).Append(",\n");
            sb.Append("  \"graphicsDeviceName\": ").Append(StagingCapture.Quote(SystemInfo.graphicsDeviceName)).Append(",\n");
            sb.Append("  \"graphicsDeviceType\": ").Append(StagingCapture.Quote(SystemInfo.graphicsDeviceType.ToString())).Append(",\n");
            sb.Append("  \"graphicsDeviceVersion\": ").Append(StagingCapture.Quote(SystemInfo.graphicsDeviceVersion)).Append(",\n");
            sb.Append("  \"timeUtc\": ").Append(StagingCapture.Quote(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("  \"commandLine\": ").Append(StagingCapture.Quote(Environment.CommandLine)).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static void WriteText(string path, string text) => File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));

        private static string Num(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string Num(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

        private void Fail(int code, string message)
        {
            if (finished) return;
            finished = true;
            Debug.LogError("[StagingMediaCapture] " + message);
            Quit(code);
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
}
