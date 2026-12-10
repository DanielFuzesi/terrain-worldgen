using System;
using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class CpuMirrorTests
    {
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        [Test]
        public void FixtureSamplesAreFiniteAndVaried()
        {
            const int perAxis = 33;
            const float worldSize = 16000f, maxTerrainHeight = 3500f;
            NoiseSettingsData fixture = WorldgenTestAssets.LoadFixture();
            TerrainNodes nodes = BiomePreviewRenderer.CreateNodes(fixture, BiomePreviewRenderer.SeedSet.FromRoot(104729));
            float minHeight = float.PositiveInfinity, maxHeight = float.NegativeInfinity;
            float3 meanWeights = float3.zero;
            float step = worldSize / (perAxis - 1);

            using (var biomes = new NativeArray<TerrainNodes.BiomeData>(TerrainNodes.maxBiomes, Allocator.Temp))
            {
                for (int z = 0; z < perAxis; z++)
                for (int x = 0; x < perAxis; x++)
                {
                    float2 p = new float2(-worldSize * 0.5f + x * step, -worldSize * 0.5f + z * step);
                    BiomePreviewRenderer.Sample s = BiomePreviewRenderer.SampleAt(nodes, p, maxTerrainHeight, biomes);
                    Assert.IsTrue(IsFinite(s.height) && s.height >= 0f && s.height <= 1f, $"height {s.height} at {p}");
                    Assert.IsTrue(IsFinite(s.weights.x) && IsFinite(s.weights.y) && IsFinite(s.weights.z), $"weights at {p}");
                    Assert.AreEqual(1f, math.csum(s.weights), 2e-5f, $"weight sum at {p}");
                    Assert.IsTrue(IsFinite(s.climate.x) && IsFinite(s.climate.y) && IsFinite(s.climate.z), $"climate at {p}");
                    Assert.LessOrEqual(math.abs(s.climate.x), 1f, $"humidity at {p}");
                    Assert.LessOrEqual(math.abs(s.climate.y), 1f, $"temperature at {p}");
                    minHeight = math.min(minHeight, s.height);
                    maxHeight = math.max(maxHeight, s.height);
                    meanWeights += s.weights / (perAxis * perAxis);
                }
            }

            Assert.Greater(maxHeight - minHeight, 0.05f, "The fixture terrain is flat.");
            int present = (meanWeights.x > 0.05f ? 1 : 0) + (meanWeights.y > 0.05f ? 1 : 0) + (meanWeights.z > 0.05f ? 1 : 0);
            Assert.GreaterOrEqual(present, 2, "Fewer than two biomes cover the sampled square: " + meanWeights);
        }

        [Test]
        public void MissingSettingsAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => BiomePreviewRenderer.CreateNodes(null, BiomePreviewRenderer.SeedSet.FromRoot(1)));
        }

        [Test]
        public void WorldgenMathMatchesOriginal()
        {
            Assert.AreEqual(0.5f, WorldgenMath.NormalizeRange(new float2(-1f, 1f), 0f));
            Assert.AreEqual(1f, WorldgenMath.ScaleNoiseRange(new float2(-0.6967f, 0.7349f), 0.7349f), 1e-6f);
            Assert.AreEqual(-1f, WorldgenMath.ScaleNoiseRange(new float2(-0.6967f, 0.7349f), -0.6967f), 1e-6f);
        }
    }
}
