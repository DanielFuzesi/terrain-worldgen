using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace DanielFuzesi.Terrain.Staging.Editor
{
    /// <summary>
    /// Turns a folder of frame_*.png images (a loop from StagingMediaCapture) into an H.264 MP4 that loops seamlessly,
    /// with Unity's built-in encoder (UnityEditor.Media.MediaEncoder: High profile, a key frame every second, high bit
    /// rate; the platform encoder decides on B frames). The encoder starts at a lower quality while its rate control
    /// settles, so the loop is encoded twice in a row and only the second pass is kept: ffmpeg copies the stream from
    /// frame n on without re-encoding. n must be a whole number of key frame intervals (seconds), so frame n is a key
    /// frame. Works in batch mode:
    ///   -batchmode -projectPath . -executeMethod DanielFuzesi.Terrain.Staging.Editor.StagingMediaEncode.EncodeBatch
    ///   -encodeFrames Captures/media-loop/loop-hero-1080 [-encodeOut file.mp4] [-encodeFps 30] [-encodeFfmpeg path]
    /// The default output is the folder name plus .mp4; ffmpeg is taken from PATH unless -encodeFfmpeg is given.
    /// Exit codes: 0 done, 2 bad option, 5 error. Texture rows go in bottom-up and come out the right way up, so frames
    /// are not flipped.
    /// </summary>
    public static class StagingMediaEncode
    {
        public static void EncodeBatch()
        {
            string frames = Argument("-encodeFrames");
            if (string.IsNullOrEmpty(frames))
            {
                Debug.LogError("[StagingMediaEncode] -encodeFrames <folder> is required");
                EditorApplication.Exit(2);
                return;
            }
            string output = Argument("-encodeOut");
            string ffmpeg = Argument("-encodeFfmpeg") ?? "ffmpeg";
            int fps = 30;
            string fpsText = Argument("-encodeFps");
            if (fpsText != null && (!int.TryParse(fpsText, out fps) || fps < 1 || fps > 120))
            {
                Debug.LogError("[StagingMediaEncode] -encodeFps must be a whole number from 1 to 120, got " + fpsText);
                EditorApplication.Exit(2);
                return;
            }
            try
            {
                string written = Encode(frames, output, fps, ffmpeg);
                Debug.Log("[StagingMediaEncode] wrote " + written);
                EditorApplication.Exit(0);
            }
            catch (ArgumentException e)
            {
                Debug.LogError("[StagingMediaEncode] " + e.Message);
                EditorApplication.Exit(2);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(5);
            }
        }

        [MenuItem("Tools/Terrain Staging/Encode Loop Frames")]
        private static void EncodeFromMenu()
        {
            string start = Path.GetFullPath("Captures");
            string frames = EditorUtility.OpenFolderPanel("Folder with frame_*.png", Directory.Exists(start) ? start : "", "");
            if (string.IsNullOrEmpty(frames)) return;
            try
            {
                string written = Encode(frames, null, 30, "ffmpeg");
                Debug.Log("[StagingMediaEncode] wrote " + written);
                EditorUtility.RevealInFinder(written);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>
        /// Encodes every frame_*.png of a folder, in name order, twice into an MP4 and keeps the second pass (see the
        /// class summary). Returns the output path.
        /// </summary>
        public static string Encode(string framesFolder, string outputFile, int fps, string ffmpeg)
        {
            string folder = Path.GetFullPath(framesFolder).TrimEnd('\\', '/');
            if (!Directory.Exists(folder)) throw new ArgumentException("no such folder: " + folder);
            string[] files = Directory.GetFiles(folder, "frame_*.png");
            if (files.Length == 0) throw new ArgumentException("no frame_*.png in " + folder);
            if (files.Length % fps != 0)
                throw new ArgumentException($"{files.Length} frames are not a whole number of key frame intervals of {fps} frames");
            Array.Sort(files, StringComparer.Ordinal);
            string output = Path.GetFullPath(string.IsNullOrEmpty(outputFile) ? folder + ".mp4" : outputFile);
            string outputFolder = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputFolder)) Directory.CreateDirectory(outputFolder);
            string doubled = output + ".twice.mp4";

            var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D frame = null;
            try
            {
                Load(loaded, files[0]);
                int width = loaded.width;
                int height = loaded.height;
                if (width % 2 != 0 || height % 2 != 0) throw new ArgumentException($"frame size must be even, got {width} x {height}");
                frame = new Texture2D(width, height, TextureFormat.RGBA32, false);

                var h264 = new H264EncoderAttributes
                {
                    gopSize = (uint)fps,
                    // A request only: the Windows encoder still writes B frames (ffprobe has_b_frames 1).
                    numConsecutiveBFrames = 0,
                    profile = VideoEncodingProfile.H264High
                };
                var video = new VideoTrackEncoderAttributes(h264)
                {
                    frameRate = new MediaRational(fps),
                    width = (uint)width,
                    height = (uint)height,
                    bitRateMode = VideoBitrateMode.High
                };
                if (File.Exists(output)) File.Delete(output);
                if (File.Exists(doubled)) File.Delete(doubled);
                int n = files.Length;
                using (var encoder = new MediaEncoder(doubled, video))
                {
                    for (int i = 0; i < 2 * n; i++)
                    {
                        string file = files[i % n];
                        if (i > 0) Load(loaded, file);
                        if (loaded.width != width || loaded.height != height)
                            throw new ArgumentException($"{Path.GetFileName(file)} is {loaded.width} x {loaded.height}, expected {width} x {height}");
                        frame.SetPixels32(loaded.GetPixels32());
                        frame.Apply(false);
                        if (!encoder.AddFrame(frame)) throw new InvalidOperationException("the encoder refused " + Path.GetFileName(file));
                        if (!Application.isBatchMode)
                            EditorUtility.DisplayProgressBar("Encode Loop Frames", Path.GetFileName(file), (i + 1f) / (2 * n));
                    }
                }
                KeepSecondPass(doubled, output, n, fps, ffmpeg);
                Debug.Log($"[StagingMediaEncode] {n} frames, {width} x {height}, {fps} fps (second of two passes)");
                return output;
            }
            finally
            {
                Object.DestroyImmediate(loaded);
                if (frame != null) Object.DestroyImmediate(frame);
            }
        }

        /// <summary>
        /// Writes output from the second half of twice, an MP4 holding the same loop of frames frames twice in a row:
        /// ffmpeg copies the stream from frame frames on, without re-encoding, then twice is deleted. frames must be a
        /// whole number of seconds at fps (the key frame interval), so that frame is a key frame. Also used by the
        /// Recorder menu.
        /// </summary>
        public static void KeepSecondPass(string twice, string output, int frames, int fps, string ffmpeg)
        {
            if (fps < 1 || frames % fps != 0)
                throw new ArgumentException($"{frames} frames are not a whole number of key frame intervals of {fps} frames");
            if (!File.Exists(twice)) throw new InvalidOperationException("no such file: " + twice);
            if (File.Exists(output)) File.Delete(output);
            string start = (frames / fps).ToString(CultureInfo.InvariantCulture);
            RunFfmpeg(ffmpeg ?? "ffmpeg", $"-y -v error -ss {start} -i \"{twice}\" -c copy -avoid_negative_ts make_zero -movflags +faststart \"{output}\"");
            File.Delete(twice);
        }

        private static void RunFfmpeg(string ffmpeg, string arguments)
        {
            var start = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            Process process;
            try
            {
                process = Process.Start(start);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"cannot run {ffmpeg} (install ffmpeg or pass -encodeFfmpeg <path>): {e.Message}");
            }
            using (process)
            {
                string errors = process.StandardError.ReadToEnd();
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new InvalidOperationException($"ffmpeg failed ({process.ExitCode}): {errors.Trim()}");
            }
        }

        private static void Load(Texture2D texture, string file)
        {
            if (!texture.LoadImage(File.ReadAllBytes(file), false)) throw new InvalidOperationException("cannot read " + file);
        }

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
