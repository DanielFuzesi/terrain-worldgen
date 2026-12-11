using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace DanielFuzesi.Terrain.Staging.Tests
{
    public sealed class StagingShowcaseTests
    {
        private sealed class RecordingTarget : IStagingShowcaseTarget
        {
            public int Calls;
            public float Last = float.NaN;
            public string ShowcaseTitle => "Test";

            public void SetFeatureBlend(float blend)
            {
                Calls++;
                Last = blend;
            }
        }

        private GameObject showcaseObject;

        [TearDown]
        public void TearDown()
        {
            if (showcaseObject != null) Object.DestroyImmediate(showcaseObject);
        }

        private StagingShowcase CreateShowcase(RecordingTarget target)
        {
            showcaseObject = new GameObject("Test Showcase");
            var showcase = showcaseObject.AddComponent<StagingShowcase>();
            showcase.SetTarget(target);
            return showcase;
        }

        [Test]
        public void ApplyTimePushesOnlyOnChange()
        {
            var target = new RecordingTarget();
            StagingShowcase showcase = CreateShowcase(target);

            showcase.ApplyTime(1.0);
            showcase.ApplyTime(1.0);
            Assert.AreEqual(1, target.Calls);
            Assert.AreEqual(showcase.Blend, target.Last);

            showcase.ApplyTime(4.0);   // hold feature
            showcase.ApplyTime(5.0);   // still hold feature: same value
            Assert.AreEqual(2, target.Calls);
            Assert.AreEqual(1f, target.Last);
            Assert.AreEqual(0.5f, showcase.LoopProgress, 1e-6f);
            Assert.AreEqual(10.0, showcase.LoopSeconds, 1e-12);
            Assert.AreEqual("Test", showcase.Title);
            Assert.AreEqual(-1, showcase.FrameIndex);
        }

        [Test]
        public void FrameClockWaitsForItsStartFrame()
        {
            var target = new RecordingTarget();
            StagingShowcase showcase = CreateShowcase(target);
            MethodInfo update = typeof(StagingShowcase).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(update);

            showcase.HoldBlend(1f);
            update.Invoke(showcase, null);
            Assert.AreEqual(1f, target.Last);

            showcase.BeginFrameClock(300, Time.frameCount + 5);
            update.Invoke(showcase, null);
            Assert.AreEqual(-1, showcase.FrameIndex, "before the start frame");
            Assert.AreEqual(0f, target.Last, "before the start frame the target shows clock frame 0");

            showcase.BeginFrameClock(300, Time.frameCount);
            update.Invoke(showcase, null);
            Assert.AreEqual(0, showcase.FrameIndex);
            Assert.AreEqual(0f, showcase.LoopProgress);
        }

        [Test]
        public void ApplyTimeAllocatesNothing()
        {
            GcAllocCounter.AssertCounterWorks();

            var target = new RecordingTarget();
            StagingShowcase showcase = CreateShowcase(target);
            for (int i = 0; i < 10; i++) showcase.ApplyTime(i * 0.01);

            Action run = () =>
            {
                for (int i = 0; i < 1000; i++) showcase.ApplyTime(i * 0.01);
            };
            Assert.AreEqual(0, GcAllocCounter.Count(run), "managed allocations in 1000 ApplyTime calls");
            Assert.Greater(target.Calls, 100);
        }
    }

    /// <summary>
    /// Counts managed allocations on this thread with the profiler's GC.Alloc marker, as the test framework's
    /// AllocatingGCMemory constraint does. GC.GetAllocatedBytesForCurrentThread stays at 0 in the editor's Mono runtime.
    /// </summary>
    internal static class GcAllocCounter
    {
        public static int Count(Action action)
        {
            Recorder recorder = Recorder.Get("GC.Alloc");
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
            action();
            recorder.enabled = false;
            int count = recorder.sampleBlockCount;
            recorder.CollectFromAllThreads();
            return count;
        }

        /// <summary>Proves the counter sees an allocation, so a count of 0 means something.</summary>
        public static void AssertCounterWorks()
        {
            byte[] probe = null;
            Action allocate = () => probe = new byte[1024];
            Assert.GreaterOrEqual(Count(allocate), 1, "the allocation counter does not see new byte[1024]");
            Assert.AreEqual(1024, probe.Length);
        }
    }
}
