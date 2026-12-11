using NUnit.Framework;

namespace DanielFuzesi.Terrain.Staging.Tests
{
    public sealed class StagingShowcaseTimingTests
    {
        private static readonly StagingEase[] Eases = { StagingEase.Smoothstep, StagingEase.Smootherstep, StagingEase.Sine };

        private static StagingShowcaseTiming Default => new StagingShowcaseTiming(2.5, 3, 2.5, 2, StagingEase.Smootherstep);

        private static float Eval(in StagingShowcaseTiming timing, double t) => timing.Evaluate(t, out _);

        [Test]
        public void EasesHaveFixedEndsMidpointAndFlatEnds([ValueSource(nameof(Eases))] StagingEase ease)
        {
            Assert.AreEqual(0f, StagingShowcaseTiming.ApplyEase(ease, 0f));
            Assert.AreEqual(1f, StagingShowcaseTiming.ApplyEase(ease, 1f));
            Assert.Less(System.Math.Abs(StagingShowcaseTiming.ApplyEase(ease, 0.5f) - 0.5f), 1e-6f);

            float previous = StagingShowcaseTiming.ApplyEase(ease, 0f);
            for (int i = 1; i <= 1000; i++)
            {
                float value = StagingShowcaseTiming.ApplyEase(ease, i / 1000f);
                Assert.GreaterOrEqual(value, previous, $"{ease} decreases at {i / 1000f}");
                previous = value;
            }

            float startSlope = (StagingShowcaseTiming.ApplyEase(ease, 0.001f) - StagingShowcaseTiming.ApplyEase(ease, 0f)) / 0.001f;
            float endSlope = (StagingShowcaseTiming.ApplyEase(ease, 1f) - StagingShowcaseTiming.ApplyEase(ease, 0.999f)) / 0.001f;
            Assert.Less(startSlope, 0.01f, "slope at 0");
            Assert.Less(endSlope, 0.01f, "slope at 1");
        }

        [Test]
        public void EaseClampsItsInput()
        {
            Assert.AreEqual(0f, StagingShowcaseTiming.ApplyEase(StagingEase.Sine, -2f));
            Assert.AreEqual(1f, StagingShowcaseTiming.ApplyEase(StagingEase.Sine, 3f));
        }

        [Test]
        public void DefaultTimingSegments()
        {
            StagingShowcaseTiming timing = Default;
            Assert.AreEqual(10.0, timing.LoopSeconds, 1e-12);
            Assert.AreEqual(0f, Eval(timing, 0));
            Assert.AreEqual(1f, Eval(timing, 2.5));
            Assert.AreEqual(1f, Eval(timing, 4));
            Assert.AreEqual(0f, Eval(timing, 8));
            Assert.AreEqual(0f, Eval(timing, 9.99));
            Assert.AreEqual(0.5f, Eval(timing, 1.25), 1e-6f);
            Assert.AreEqual(0.5f, Eval(timing, 6.75), 1e-6f);
            timing.Evaluate(5, out float progress);
            Assert.AreEqual(0.5f, progress, 1e-6f);
        }

        [Test]
        public void TimeWrapsIntoTheLoop()
        {
            StagingShowcaseTiming timing = Default;
            double loop = timing.LoopSeconds;
            foreach (double t in new[] { 0.0, 1.1, 5.3, 9.7 })
            {
                float expected = Eval(timing, t);
                for (int k = 1; k <= 1000; k++)
                    Assert.Less(System.Math.Abs(Eval(timing, t + k * loop) - expected), 1e-5f, $"t {t}, k {k}");
            }
            Assert.AreEqual(Eval(timing, loop - 0.5), Eval(timing, -0.5));
        }

        [Test]
        public void FrameSampling()
        {
            Assert.AreEqual(300, StagingShowcaseTiming.FramesPerLoop(10, 30));
            Assert.AreEqual(600, StagingShowcaseTiming.FramesPerLoop(10, 60));
            Assert.AreEqual(1, StagingShowcaseTiming.FramesPerLoop(0, 30));
            Assert.AreEqual(0.0, StagingShowcaseTiming.FrameTime(300, 300, 10), 1e-12);
            Assert.AreEqual(5.0, StagingShowcaseTiming.FrameTime(150, 300, 10), 1e-12);

            StagingShowcaseTiming timing = Default;
            double loop = timing.LoopSeconds;
            int n = StagingShowcaseTiming.FramesPerLoop(loop, 30);
            Assert.AreEqual(0f, Eval(timing, StagingShowcaseTiming.FrameTime(n - 1, n, loop)));
            Assert.AreEqual(Eval(timing, StagingShowcaseTiming.FrameTime(0, n, loop)), Eval(timing, StagingShowcaseTiming.FrameTime(n, n, loop)));
        }

        [Test]
        public void ZeroBlendTimeIsAnInstantSwitch()
        {
            var timing = new StagingShowcaseTiming(0, 3, 0, 2, StagingEase.Smootherstep);
            Assert.AreEqual(1f, Eval(timing, 0));
            Assert.AreEqual(0f, Eval(timing, 3));
        }
    }
}
