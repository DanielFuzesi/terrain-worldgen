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
    /// Writes a capture of the scene and quits. Dormant unless the command line has -captureOut &lt;folder&gt;.
    /// Options: -capturePoses name,name (default: every pose of the profile), -captureWarmupFrames n (default: the
    /// profile's). Per pose: &lt;pose&gt;.png from the staging camera plus the files of every IStagingCaptureSource; then
    /// capture.json (deterministic) and run.json (device, time, command line).
    /// Runs in a player built by StagingCaptureBuild.BuildCapturePlayer: the editor in batch mode does not finish its
    /// frames. Exit codes: 0 done, 2 bad option, 5 error, 6 watchdog.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class StagingCapture : MonoBehaviour
    {
        private const float WatchdogSeconds = 300f;
        private const string Format = "terrain-staging-capture/1";

        private string folder;
        private string poseArgument;
        private int warmupFrames = -1;
        private StagingRig rig;
        private RenderTexture target;
        private Texture2D image;
        private float startTime;
        private bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string output = Argument("-captureOut");
            if (string.IsNullOrEmpty(output)) return;
            var go = new GameObject("Staging Capture");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<StagingCapture>();
            capture.folder = Path.GetFullPath(output);
            capture.poseArgument = Argument("-capturePoses");
            string warmup = Argument("-captureWarmupFrames");
            if (!string.IsNullOrEmpty(warmup))
            {
                if (!int.TryParse(warmup, NumberStyles.Integer, CultureInfo.InvariantCulture, out capture.warmupFrames) || capture.warmupFrames < 0)
                {
                    Debug.LogError("[StagingCapture] -captureWarmupFrames needs a whole number of frames, got " + warmup);
                    Quit(2);
                    return;
                }
            }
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
            // Keep rendering when the window is on another desktop or loses focus.
            Application.runInBackground = true;
            Time.captureFramerate = 60;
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

            List<StagingPose> poses = SelectPoses(profile);
            if (poses == null) return;
            if (warmupFrames < 0) warmupFrames = profile.captureWarmupFrames;

            StagingRig.CaptureActive = true;
            rig.SetSubjectYaw(profile.turntableStartDegrees);
            target = new RenderTexture(profile.captureWidth, profile.captureHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
                name = "Staging Capture Target"
            };
            target.Create();
            rig.StagingCamera.targetTexture = target;
            image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e)
            {
                Fail(5, "cannot create " + folder + ": " + e.Message);
                return;
            }
            Debug.Log($"[StagingCapture] capturing {poses.Count} poses into {folder}, {warmupFrames} warm-up frames");
            StartCoroutine(Run(poses));
        }

        private List<StagingPose> SelectPoses(TerrainStagingProfile profile)
        {
            var all = new List<StagingPose>(profile.capturePoses ?? Array.Empty<StagingPose>());
            if (string.IsNullOrEmpty(poseArgument)) return all;
            var chosen = new List<StagingPose>();
            foreach (string raw in poseArgument.Split(','))
            {
                string name = raw.Trim();
                int index = all.FindIndex(p => p.name == name);
                if (index < 0)
                {
                    Fail(2, "unknown pose in -capturePoses: " + name);
                    return null;
                }
                chosen.Add(all[index]);
            }
            return chosen;
        }

        private void Update()
        {
            if (!finished && Time.realtimeSinceStartup - startTime > WatchdogSeconds)
                Fail(6, "watchdog: the capture did not finish within " + WatchdogSeconds + " s");
        }

        private static List<IStagingCaptureSource> FindSources()
        {
            var sources = new List<IStagingCaptureSource>();
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (behaviour is IStagingCaptureSource source) sources.Add(source);
            sources.Sort((a, b) => string.CompareOrdinal(a.CaptureName, b.CaptureName));
            return sources;
        }

        private IEnumerator Run(List<StagingPose> poses)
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

            var poseFiles = new List<List<string>>();
            var cameraPositions = new List<Vector3>();
            var cameraRotations = new List<Quaternion>();
            foreach (StagingPose pose in poses)
            {
                rig.PlacePose(pose);
                for (int i = 0; i < warmupFrames; i++) yield return null;
                yield return new WaitForEndOfFrame();

                var written = new List<string>();
                if (!TryWriteImage(pose.name, written)) yield break;
                Transform cameraTransform = rig.StagingCamera.transform;
                cameraPositions.Add(cameraTransform.position);
                cameraRotations.Add(cameraTransform.rotation);

                foreach (IStagingCaptureSource source in sources)
                {
                    IEnumerator step;
                    try
                    {
                        step = source.WritePoseFiles(folder, pose.name, written);
                    }
                    catch (Exception e)
                    {
                        Fail(5, $"source {source.CaptureName}: {e}");
                        yield break;
                    }
                    while (true)
                    {
                        object current;
                        try
                        {
                            if (!step.MoveNext()) break;
                            current = step.Current;
                        }
                        catch (Exception e)
                        {
                            Fail(5, $"source {source.CaptureName}: {e}");
                            yield break;
                        }
                        yield return current;
                    }
                    if (source.CaptureError != null)
                    {
                        Fail(5, $"source {source.CaptureName}: {source.CaptureError}");
                        yield break;
                    }
                }
                poseFiles.Add(written);
                Debug.Log($"[StagingCapture] pose {pose.name}: {string.Join(", ", written)}");
            }

            try
            {
                string capture = CaptureJson(poses, cameraPositions, cameraRotations, poseFiles, sources);
                WriteText(Path.Combine(folder, "capture.json"), capture);
                WriteText(Path.Combine(folder, "run.json"), RunJson());
            }
            catch (Exception e)
            {
                Fail(5, e.ToString());
                yield break;
            }
            finished = true;
            Debug.Log("[StagingCapture] wrote " + folder);
            Quit(0);
        }

        private bool TryWriteImage(string poseName, List<string> written)
        {
            try
            {
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                image.Apply(false);
                RenderTexture.active = previous;
                string file = poseName + ".png";
                File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
                written.Add(file);
                return true;
            }
            catch (Exception e)
            {
                Fail(5, e.ToString());
                return false;
            }
        }

        private string CaptureJson(List<StagingPose> poses, List<Vector3> positions, List<Quaternion> rotations,
                                   List<List<string>> files, List<IStagingCaptureSource> sources)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": ").Append(Quote(Format)).Append(",\n");
            sb.Append("  \"scene\": ").Append(Quote(SceneManager.GetActiveScene().name)).Append(",\n");
            sb.Append("  \"image\": { \"width\": ").Append(Int(target.width))
              .Append(", \"height\": ").Append(Int(target.height))
              .Append(", \"warmupFrames\": ").Append(Int(warmupFrames)).Append(" },\n");
            sb.Append("  \"poses\": [\n");
            for (int i = 0; i < poses.Count; i++)
            {
                StagingPose p = poses[i];
                Vector3 c = positions[i];
                Quaternion q = rotations[i];
                sb.Append("    { \"name\": ").Append(Quote(p.name))
                  .Append(", \"yaw\": ").Append(Num(p.yawDegrees))
                  .Append(", \"pitch\": ").Append(Num(p.pitchDegrees))
                  .Append(", \"distance\": ").Append(Num(p.distanceInSubjectSizes))
                  .Append(", \"targetHeight\": ").Append(Num(p.targetHeightInSubjectSizes)).Append(",\n");
                sb.Append("      \"cameraPosition\": [").Append(Num(c.x)).Append(", ").Append(Num(c.y)).Append(", ").Append(Num(c.z)).Append("]")
                  .Append(", \"cameraRotation\": [").Append(Num(q.x)).Append(", ").Append(Num(q.y)).Append(", ").Append(Num(q.z)).Append(", ").Append(Num(q.w)).Append("]")
                  .Append(", \"files\": [");
                for (int f = 0; f < files[i].Count; f++)
                {
                    if (f > 0) sb.Append(", ");
                    sb.Append(Quote(files[i][f]));
                }
                sb.Append("] }").Append(i < poses.Count - 1 ? ",\n" : "\n");
            }
            sb.Append("  ],\n");
            sb.Append("  \"sources\": [\n");
            for (int i = 0; i < sources.Count; i++)
            {
                string[] lines = sources[i].DescribeJson().Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
                for (int l = 0; l < lines.Length; l++)
                {
                    sb.Append("    ").Append(lines[l]);
                    if (l < lines.Length - 1) sb.Append('\n');
                }
                sb.Append(i < sources.Count - 1 ? ",\n" : "\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string RunJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"unityVersion\": ").Append(Quote(Application.unityVersion)).Append(",\n");
            sb.Append("  \"graphicsDeviceName\": ").Append(Quote(SystemInfo.graphicsDeviceName)).Append(",\n");
            sb.Append("  \"graphicsDeviceType\": ").Append(Quote(SystemInfo.graphicsDeviceType.ToString())).Append(",\n");
            sb.Append("  \"graphicsDeviceVersion\": ").Append(Quote(SystemInfo.graphicsDeviceVersion)).Append(",\n");
            sb.Append("  \"timeUtc\": ").Append(Quote(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("  \"commandLine\": ").Append(Quote(Environment.CommandLine)).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static void WriteText(string path, string text) => File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));

        private static string Num(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>A JSON string literal.</summary>
        public static string Quote(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private void Fail(int code, string message)
        {
            if (finished) return;
            finished = true;
            Debug.LogError("[StagingCapture] " + message);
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
