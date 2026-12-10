using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class ValidationHarnessTests
    {
        [Test, Timeout(900000)]
        public void BiomeBlendValidationPasses()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("No compute support.");
            NoiseSettingsData fixture = WorldgenTestAssets.LoadFixture();
            using (var temp = new TempGeneratedFolder(fixture))
            {
                string report = BiomeBlendValidation.Run(fixture, temp.ValidationPath);
                StringAssert.StartsWith("PASS", report);
            }
        }

        [Test, Timeout(900000)]
        public void BiomeGenerationValidationPasses()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("No compute support.");
            NoiseSettingsData fixture = WorldgenTestAssets.LoadFixture();
            using (var temp = new TempGeneratedFolder(fixture))
            {
                string report = BiomeGenerationValidation.Run(fixture, temp.SamplingPath, 3500f, 15.625f, 0.10f, 16000f);
                StringAssert.StartsWith("PASS: Biome world sample", report);
            }
        }
    }
}
