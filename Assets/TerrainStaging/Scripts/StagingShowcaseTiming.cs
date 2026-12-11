using System;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>Easing curves of the showcase blends. Each is 0 at 0, 1 at 1, 0.5 at 0.5, with zero slope at both ends.</summary>
    public enum StagingEase
    {
        /// <summary>u * u * (3 - 2u).</summary>
        Smoothstep,
        /// <summary>u * u * u * (u * (6u - 15) + 10).</summary>
        Smootherstep,
        /// <summary>0.5 - 0.5 cos(pi u).</summary>
        Sine
    }

    /// <summary>
    /// The showcase loop: blend in, hold the feature, blend out, hold the base, in that order, starting at the first
    /// blend-in frame (blend 0). A zero-length segment is skipped, so a zero blend time is an instant switch.
    /// </summary>
    public readonly struct StagingShowcaseTiming
    {
        public readonly double BlendIn;
        public readonly double HoldFeature;
        public readonly double BlendOut;
        public readonly double HoldBase;
        public readonly StagingEase Ease;

        public StagingShowcaseTiming(double blendIn, double holdFeature, double blendOut, double holdBase, StagingEase ease)
        {
            BlendIn = Math.Max(0.0, blendIn);
            HoldFeature = Math.Max(0.0, holdFeature);
            BlendOut = Math.Max(0.0, blendOut);
            HoldBase = Math.Max(0.0, holdBase);
            Ease = ease;
        }

        /// <summary>Length of one loop in seconds.</summary>
        public double LoopSeconds => BlendIn + HoldFeature + BlendOut + HoldBase;

        /// <summary>
        /// Blend at time t in seconds; t is wrapped into [0, LoopSeconds), negative t included. progress is the wrapped
        /// time as a fraction of the loop. A loop of length 0 gives blend 1 and progress 0.
        /// </summary>
        public float Evaluate(double t, out float progress)
        {
            double loop = LoopSeconds;
            if (!(loop > 0.0))
            {
                progress = 0f;
                return 1f;
            }
            t -= Math.Floor(t / loop) * loop;
            if (t >= loop || t < 0.0) t = 0.0;
            progress = (float)(t / loop);

            if (t < BlendIn) return ApplyEase(Ease, (float)(t / BlendIn));
            t -= BlendIn;
            if (t < HoldFeature) return 1f;
            t -= HoldFeature;
            if (t < BlendOut) return 1f - ApplyEase(Ease, (float)(t / BlendOut));
            return 0f;
        }

        /// <summary>The ease curve at u, with u clamped to [0, 1].</summary>
        public static float ApplyEase(StagingEase ease, float u)
        {
            if (!(u > 0f)) return 0f;
            if (u >= 1f) return 1f;
            // Evaluated in double and rounded once, so the float curve stays monotonic.
            double x = u;
            switch (ease)
            {
                case StagingEase.Smoothstep: return (float)(x * x * (3.0 - 2.0 * x));
                case StagingEase.Sine: return (float)(0.5 - 0.5 * Math.Cos(Math.PI * x));
                default: return (float)(x * x * x * (x * (6.0 * x - 15.0) + 10.0));
            }
        }

        /// <summary>Frames in one loop at fps frames per second: max(1, round(loopSeconds * fps)).</summary>
        public static int FramesPerLoop(double loopSeconds, int fps) =>
            Math.Max(1, (int)Math.Round(loopSeconds * fps, MidpointRounding.AwayFromZero));

        /// <summary>Loop time of a frame: (frame mod framesPerLoop) * loopSeconds / framesPerLoop.</summary>
        public static double FrameTime(int frame, int framesPerLoop, double loopSeconds)
        {
            if (framesPerLoop < 1) framesPerLoop = 1;
            int k = frame % framesPerLoop;
            if (k < 0) k += framesPerLoop;
            return k * loopSeconds / framesPerLoop;
        }
    }
}
