using System;
using UnityEngine;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// The base-to-feature animation: drives one IStagingShowcaseTarget with a 0 to 1 blend that blends in, holds the
    /// feature, blends out and holds the base, in a loop. Runs in Play mode only. The blend comes from the first of
    /// these clocks that applies:
    /// 1. HoldBlend(b): a fixed blend (still shots), no progress.
    /// 2. BeginFrameClock(n): integer frame counting, t = (frame mod n) * loop / n, so frame n repeats frame 0 (videos).
    /// 3. A comparison capture (StagingRig.CaptureActive) or animate off: stillBlend.
    /// 4. Play: Time.timeAsDouble since the first Update, wrapped to the loop.
    /// The target gets SetFeatureBlend only when the value changes. Disabled, the showcase leaves the target at stillBlend.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-60)]
    public sealed class StagingShowcase : MonoBehaviour
    {
        [Tooltip("Component implementing IStagingShowcaseTarget. Empty: the single one found in the loaded scenes.")]
        [SerializeField] private MonoBehaviour target;
        [Tooltip("Seconds from the base state to the full feature.")]
        [SerializeField, Min(0f)] private float blendInSeconds = 2.5f;
        [Tooltip("Seconds the full feature is held.")]
        [SerializeField, Min(0f)] private float holdFeatureSeconds = 3f;
        [Tooltip("Seconds from the full feature back to the base state.")]
        [SerializeField, Min(0f)] private float blendOutSeconds = 2.5f;
        [Tooltip("Seconds the base state is held before the loop starts again.")]
        [SerializeField, Min(0f)] private float holdBaseSeconds = 2f;
        [Tooltip("Easing curve of both blends.")]
        [SerializeField] private StagingEase ease = StagingEase.Smootherstep;
        [Tooltip("Loop in Play mode. Off: the target shows Still Blend.")]
        [SerializeField] private bool animate = true;
        [Tooltip("Blend shown when not animating, during comparison captures and while the showcase is disabled.")]
        [SerializeField, Range(0f, 1f)] private float stillBlend = 1f;

        [NonSerialized] private IStagingShowcaseTarget resolved;
        [NonSerialized] private StagingRig rig;
        [NonSerialized] private float pushed = float.NaN;
        [NonSerialized] private bool holding;
        [NonSerialized] private float holdValue;
        [NonSerialized] private int framesPerLoop;
        [NonSerialized] private int clockStartFrame = -1;
        [NonSerialized] private double playStart = double.NaN;

        /// <summary>The blend of the current frame, 0 to 1.</summary>
        public float Blend { get; private set; } = float.NaN;

        /// <summary>Position in the loop, 0 to 1; NaN when not looping (held, still or comparison capture).</summary>
        public float LoopProgress { get; private set; } = float.NaN;

        /// <summary>Frames since the frame clock started; -1 without a frame clock or before its first Update.</summary>
        public int FrameIndex { get; private set; } = -1;

        public double LoopSeconds => Timing.LoopSeconds;

        public StagingShowcaseTiming Timing => new StagingShowcaseTiming(blendInSeconds, holdFeatureSeconds, blendOutSeconds, holdBaseSeconds, ease);

        public IStagingShowcaseTarget Target => IsAlive(resolved) ? resolved : null;

        public string Title => Target != null ? Target.ShowcaseTitle : "";

        public float StillBlend { get => stillBlend; set => stillBlend = Mathf.Clamp01(value); }

        public bool Animate { get => animate; set => animate = value; }

        /// <summary>The rig this showcase sits under (parent chain), or null.</summary>
        public StagingRig Rig
        {
            get
            {
                if (rig == null) rig = GetComponentInParent<StagingRig>(true);
                return rig;
            }
        }

        /// <summary>Sets the target directly (tests, tools). The next evaluation pushes its blend.</summary>
        public void SetTarget(IStagingShowcaseTarget showcaseTarget)
        {
            resolved = showcaseTarget;
            pushed = float.NaN;
        }

        /// <summary>Evaluates the loop at t seconds and pushes the blend.</summary>
        public void ApplyTime(double t)
        {
            float blend = Timing.Evaluate(t, out float progress);
            LoopProgress = progress;
            Push(blend);
        }

        /// <summary>Holds a fixed blend until Release or BeginFrameClock (still shots).</summary>
        public void HoldBlend(float blend)
        {
            holding = true;
            holdValue = Mathf.Clamp01(blend);
            framesPerLoop = 0;
            clockStartFrame = -1;
            FrameIndex = -1;
        }

        /// <summary>
        /// Starts the integer frame clock: the first Update after this call is frame 0. Use
        /// StagingShowcaseTiming.FramesPerLoop(LoopSeconds, fps) frames for a seamless loop at a fixed capture frame rate.
        /// </summary>
        public void BeginFrameClock(int frames) => BeginFrameClock(frames, -1);

        /// <summary>
        /// Starts the integer frame clock with frame 0 at the absolute Time.frameCount startFrame (a negative value: the
        /// next Update). Until then the target shows the clock's frame 0 and FrameIndex stays -1. Lets a recorder that
        /// starts writing on a known frame line its first frame up with clock frame 0.
        /// </summary>
        public void BeginFrameClock(int frames, int startFrame)
        {
            holding = false;
            framesPerLoop = Math.Max(1, frames);
            clockStartFrame = startFrame < 0 ? -1 : startFrame;
            FrameIndex = -1;
        }

        /// <summary>Ends a hold or frame clock: back to stillBlend (captures, animate off) or the play clock.</summary>
        public void Release()
        {
            holding = false;
            framesPerLoop = 0;
            clockStartFrame = -1;
            FrameIndex = -1;
            playStart = double.NaN;
        }

        private void OnEnable()
        {
            pushed = float.NaN;
            playStart = double.NaN;
            if (Target != null) return;
            if (target is IStagingShowcaseTarget assigned)
            {
                resolved = assigned;
                return;
            }

            IStagingShowcaseTarget found = null;
            int count = 0;
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!(behaviour is IStagingShowcaseTarget candidate)) continue;
                found = candidate;
                count++;
            }
            if (count == 1)
            {
                resolved = found;
                return;
            }
            Debug.LogWarning(count == 0
                ? "[StagingShowcase] no IStagingShowcaseTarget in the loaded scenes; the showcase is off"
                : $"[StagingShowcase] {count} IStagingShowcaseTarget components in the loaded scenes, expected one; the showcase is off", this);
            enabled = false;
        }

        private void OnDisable()
        {
            IStagingShowcaseTarget current = Target;
            if (current != null) current.SetFeatureBlend(stillBlend);
            pushed = stillBlend;
            Blend = stillBlend;
            LoopProgress = float.NaN;
        }

        private void OnValidate()
        {
            if (target != null && !(target is IStagingShowcaseTarget))
            {
                Debug.LogWarning("[StagingShowcase] " + target.GetType().Name + " does not implement IStagingShowcaseTarget", this);
                target = null;
            }
            if (blendInSeconds + holdFeatureSeconds + blendOutSeconds + holdBaseSeconds <= 0f) blendInSeconds = 0.01f;
        }

        private void Update()
        {
            if (Target == null) return;
            if (holding)
            {
                LoopProgress = float.NaN;
                Push(holdValue);
            }
            else if (framesPerLoop > 0)
            {
                if (clockStartFrame < 0) clockStartFrame = Time.frameCount;
                int frame = Time.frameCount - clockStartFrame;
                if (frame < 0)
                {
                    FrameIndex = -1;
                    LoopProgress = float.NaN;
                    Push(Timing.Evaluate(0.0, out _));
                    return;
                }
                FrameIndex = frame;
                int k = frame % framesPerLoop;
                StagingShowcaseTiming timing = Timing;
                Push(timing.Evaluate(StagingShowcaseTiming.FrameTime(k, framesPerLoop, timing.LoopSeconds), out _));
                LoopProgress = (float)k / framesPerLoop;
            }
            else if (StagingRig.CaptureActive || !animate)
            {
                LoopProgress = float.NaN;
                Push(stillBlend);
            }
            else
            {
                double now = Time.timeAsDouble;
                if (double.IsNaN(playStart)) playStart = now;
                ApplyTime(now - playStart);
            }
        }

        private void Push(float blend)
        {
            Blend = blend;
            // NaN never equals anything, so the first push always goes through.
            if (blend == pushed) return;
            IStagingShowcaseTarget current = Target;
            if (current == null) return;
            current.SetFeatureBlend(blend);
            pushed = blend;
        }

        private static bool IsAlive(IStagingShowcaseTarget value)
        {
            if (value == null) return false;
            // A destroyed component compares equal to null only through UnityEngine.Object's operator.
            if (value is UnityEngine.Object unityObject) return unityObject != null;
            return true;
        }
    }
}
