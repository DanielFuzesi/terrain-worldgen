using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    /// <summary>World-scale regression sampling for the production CPU and GPU biome paths.</summary>
    public static class BiomeGenerationValidation
    {
        private const int SamplesPerAxis = 257;
        private const int SlopeStride = 2;
        private const float WorldSize = 16000.0f;
        private const float GpuTolerance = 0.0002f;
        // Climate is in -1..1 and passes through a sine and a square root, so it gets a wider margin than heights.
        private const float ClimateTolerance = 0.002f;
        public const string ReportPath = "Logs/BiomeGenerationValidation.txt";
        public const string PreviewPath = "Logs/BiomePreview.png";

        // How far a seed's biome shares may sit from the expected split, as a share of the world.
        private const float DefaultCoverageTolerance = 0.10f;
        // Heights and grades are reported, never limited: how tall or steep the terrain is is an art decision.
        // Plains grade is measured away from foothills and dune edges, where the other biome's relief leaks in.
        private const float PlainsCoreWeight = 0.9f;

        private static readonly int[] WorldSeedRoots = { 104729, 130363, 155921 };

        [MenuItem("Tools/Terrain/Validate Biome Generation")]
        private static void RunFromMenu()
        {
            try
            {
                string summary = Run();
                WriteReport("PASS", summary);
                Debug.Log(summary);
                EditorUtility.DisplayDialog("Biome generation validation", summary, "OK");
            }
            catch (Exception exception)
            {
                WriteReport("FAIL", exception.ToString());
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Biome generation validation failed", exception.Message, "OK");
            }
        }

        public static string Run()
        {
            return Run(DefaultCoverageTolerance, WorldSize);
        }

        // The sampled terrain's biome split, averaged over the seeds, must land within tolerance of the
        // expected split that the Terrain Noise Editor's distribution bar shows.
        public static string Run(float tolerance, float worldSize)
        {
            return Run(tolerance, worldSize, null, null);
        }

        // noiseSettingsPath null: the remembered or first NoiseSettingsData asset. terrainScenePath: the scene opened in
        // batch mode when no IWorldgenHost is loaded; the host gives the height range and the finest texel.
        public static string Run(float tolerance, float worldSize, string noiseSettingsPath, string terrainScenePath)
        {
            if (!SystemInfo.supportsComputeShaders)
                throw new NotSupportedException("GPU validation skipped: this Editor does not support compute shaders.");
            // Resolve the terrain first: opening its scene unloads assets that only a local variable holds, and an
            // unloaded settings asset reads as null to Unity.
            IWorldgenHost host = WorldgenEditorContext.ResolveHost(terrainScenePath);
            NoiseSettingsData data = WorldgenEditorContext.LoadNoiseSettings(noiseSettingsPath);
            string samplingComputePath = TerrainNoiseWriter.GetSamplingComputePath(data);
            return Run(data, samplingComputePath, host.MaxTerrainHeight, host.FinestTexel, tolerance, worldSize);
        }

        // The validation itself: data and the generated sampling compute shader, sampled at the terrain's height range
        // and with its finest texel as the eroded stencil step.
        public static string Run(NoiseSettingsData data, string samplingComputePath, float maxTerrainHeight, float texel,
            float tolerance, float worldSize)
        {
            if (data == null) throw new InvalidOperationException("The NoiseSettingsData asset is not loaded.");
            int seedCount = WorldSeedRoots.Length;
            int sampleCount = SamplesPerAxis * SamplesPerAxis;
            float step = worldSize / (SamplesPerAxis - 1);
            Vector2[] positions = new Vector2[sampleCount];
            for (int z = 0, i = 0; z < SamplesPerAxis; z++)
            for (int x = 0; x < SamplesPerAxis; x++, i++)
                positions[i] = new Vector2(-worldSize * 0.5f + x * step, -worldSize * 0.5f + z * step);

            Vector2Int previewSize = BiomePreviewRenderer.PreviewSize(seedCount, SamplesPerAxis);
            Color32[] previewPixels = new Color32[previewSize.x * previewSize.y];
            float[] allSlopes = new float[seedCount * sampleCount];
            float[] plainsSlopes = new float[seedCount * sampleCount];
            int allSlopeCount = 0, plainsSlopeCount = 0;
            float3[] seedCoverage = new float3[seedCount]; // Mean blend weight per biome, like the distribution bar
            List<string> failures = new List<string>();
            StringBuilder seedReports = new StringBuilder();

            for (int seedIndex = 0; seedIndex < seedCount; seedIndex++)
            {
                BiomePreviewRenderer.SeedSet seeds = BiomePreviewRenderer.SeedSet.FromRoot(WorldSeedRoots[seedIndex]);
                TerrainNodes nodes = BiomePreviewRenderer.CreateNodes(data, seeds);
                BiomePreviewRenderer.Sample[] samples = new BiomePreviewRenderer.Sample[sampleCount];
                float minHeight = float.PositiveInfinity, maxHeight = float.NegativeInfinity;

                using (NativeArray<TerrainNodes.BiomeData> biomes =
                       new NativeArray<TerrainNodes.BiomeData>(TerrainNodes.maxBiomes, Allocator.Temp))
                {
                    for (int i = 0; i < sampleCount; i++)
                    {
                        float2 worldPosition = new float2(positions[i].x, positions[i].y);
                        BiomePreviewRenderer.Sample sample = Evaluate(nodes, worldPosition, maxTerrainHeight, biomes, failures);
                        samples[i] = sample;
                        minHeight = Mathf.Min(minHeight, sample.height);
                        maxHeight = Mathf.Max(maxHeight, sample.height);
                        seedCoverage[seedIndex] += sample.weights;

                        int x = i % SamplesPerAxis, z = i / SamplesPerAxis;
                        if (x % SlopeStride == 0 && z % SlopeStride == 0)
                        {
                            float slope = SampleOneMeterSlope(nodes, biomes, worldPosition, maxTerrainHeight);
                            if (!IsFinite(slope)) AddFailure(failures, "Non-finite 1 m slope at seed " + WorldSeedRoots[seedIndex] + ".");
                            else
                            {
                                allSlopes[allSlopeCount++] = slope;
                                if (sample.weights.z >= PlainsCoreWeight) plainsSlopes[plainsSlopeCount++] = slope;
                            }
                        }
                    }
                }

                BiomePreviewRenderer.DrawPanel(previewPixels, previewSize.x, seedIndex, SamplesPerAxis, samples);

                float peakMeters = maxHeight * maxTerrainHeight;
                string gpuReport = VerifyGpuParity(data, seeds, positions, samples, maxTerrainHeight, samplingComputePath, texel, failures);
                if (seedIndex > 0) seedReports.Append("; ");
                seedReports.AppendFormat("seed {0}: height [{1:G5}, {2:G5}] m, {3}",
                    WorldSeedRoots[seedIndex], minHeight * maxTerrainHeight, peakMeters, gpuReport);
            }

            float3 meanCoverage = float3.zero;
            for (int seedIndex = 0; seedIndex < seedCount; seedIndex++)
            {
                seedCoverage[seedIndex] /= sampleCount;
                meanCoverage += seedCoverage[seedIndex] / seedCount;
            }

            // A single square can sit far from the expected split, so only the average over the seeds is held to it.
            float3 expected = BiomePreviewRenderer.ExpectedCoverage(data, null, 0, maxTerrainHeight);
            StringBuilder coverageReport = new StringBuilder(
                "expected " + FormatCoverage(expected) + ", sampled " + FormatCoverage(meanCoverage));
            for (int seedIndex = 0; seedIndex < seedCount; seedIndex++)
                coverageReport.AppendFormat(", seed {0} {1}", WorldSeedRoots[seedIndex], FormatCoverage(seedCoverage[seedIndex]));
            for (int i = 0; i < BiomePreviewRenderer.BiomeNames.Length; i++)
            {
                if (Mathf.Abs(meanCoverage[i] - expected[i]) > tolerance)
                    AddFailure(failures, string.Format("{0} covers {1:P0} of the sampled terrain, the distribution bar shows {2:P0} (tolerance {3:P0}).",
                        BiomePreviewRenderer.BiomeNames[i], meanCoverage[i], expected[i], tolerance));
            }

            SlopeStats overall = SlopeStats.From(allSlopes, allSlopeCount);
            SlopeStats plains = SlopeStats.From(plainsSlopes, plainsSlopeCount);

            WritePreview(previewPixels, previewSize);
            string summary = string.Format(
                "Biome world sample: {0} seeds x {1}x{1} over {2} km square; coverage M/D/P {3}; " +
                "1 m grade (m/m) overall max/p95={4:G4}/{5:G4}, plains-core max/p95={6:G4}/{7:G4}; {8}. Preview: {9}",
                seedCount, SamplesPerAxis, worldSize / 1000.0f, coverageReport,
                overall.max, overall.p95, plains.max, plains.p95, seedReports, PreviewPath);

            if (failures.Count > 0)
                throw new InvalidOperationException(summary + Environment.NewLine + "Failures: " + string.Join(" | ", failures));
            return "PASS: " + summary;
        }

        // Runs the validation and writes the report; true when it passed. Never exits the Editor.
        public static bool RunAndReport(string noiseSettingsPath, string terrainScenePath)
        {
            try
            {
                string report = Run(DefaultCoverageTolerance, WorldSize, noiseSettingsPath, terrainScenePath);
                WriteReport("PASS", report);
                Debug.Log(report + " Report: " + ReportPath);
                return true;
            }
            catch (Exception exception)
            {
                WriteReport("FAIL", exception.ToString());
                Debug.LogException(exception);
                return false;
            }
        }

        // -executeMethod DanielFuzesi.Terrain.Worldgen.Editor.BiomeGenerationValidation.RunBatch
        //     [-noiseSettings <asset>] [-terrainScene <scene>]
        public static void RunBatch()
        {
            bool passed = RunAndReport(WorldgenEditorContext.GetArg("-noiseSettings"), WorldgenEditorContext.GetArg("-terrainScene"));
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }

        private static BiomePreviewRenderer.Sample Evaluate(TerrainNodes nodes, float2 worldPosition, float maxTerrainHeight,
            NativeArray<TerrainNodes.BiomeData> biomes, List<string> failures)
        {
            BiomePreviewRenderer.Sample sample = BiomePreviewRenderer.SampleAt(nodes, worldPosition, maxTerrainHeight, biomes);

            float3 weights = sample.weights;
            if (!IsFinite(weights.x) || !IsFinite(weights.y) || !IsFinite(weights.z) ||
                weights.x < -1e-5f || weights.y < -1e-5f || weights.z < -1e-5f ||
                Mathf.Abs(math.csum(weights) - 1.0f) > 2e-5f)
                AddFailure(failures, "Biome weights were non-finite, negative, or did not sum to one.");
            if (!IsFinite(sample.height) || sample.height < -1e-5f || sample.height > 1.0f + 1e-5f)
                AddFailure(failures, "Base height was non-finite or outside the terrain's height range.");
            float3 climate = sample.climate;
            if (!IsFinite(climate.x) || !IsFinite(climate.y) || !IsFinite(climate.z) ||
                math.cmax(math.abs(climate.xy)) > 1.0f + 1e-5f)
                AddFailure(failures, "Final climate was non-finite or outside -1..1.");
            return sample;
        }

        private static float SampleOneMeterSlope(TerrainNodes nodes,
            NativeArray<TerrainNodes.BiomeData> biomes, float2 point, float maxTerrainHeight)
        {
            float east = HeightAt(nodes, biomes, point + new float2(1.0f, 0.0f), maxTerrainHeight);
            float west = HeightAt(nodes, biomes, point - new float2(1.0f, 0.0f), maxTerrainHeight);
            float north = HeightAt(nodes, biomes, point + new float2(0.0f, 1.0f), maxTerrainHeight);
            float south = HeightAt(nodes, biomes, point - new float2(0.0f, 1.0f), maxTerrainHeight);
            float dx = (east - west) * maxTerrainHeight * 0.5f;
            float dz = (north - south) * maxTerrainHeight * 0.5f;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float HeightAt(TerrainNodes nodes, NativeArray<TerrainNodes.BiomeData> biomes, float2 point,
            float maxTerrainHeight)
        {
            return BiomePreviewRenderer.SampleAt(nodes, point, maxTerrainHeight, biomes).height;
        }

        // CPU/GPU parity of the base sample (height, weights and final climate), then the range and
        // effect of the erosion, which only exists on the GPU.
        private static string VerifyGpuParity(NoiseSettingsData data, BiomePreviewRenderer.SeedSet seeds,
            Vector2[] positions, BiomePreviewRenderer.Sample[] expected,
            float maxTerrainHeight, string samplingComputePath, float texel, List<string> failures)
        {
            AssetDatabase.ImportAsset(samplingComputePath, ImportAssetOptions.ForceSynchronousImport);
            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(samplingComputePath);
            if (compute == null)
            {
                AddFailure(failures, "Could not load BiomeGenerationValidation.compute.");
                return "GPU shader unavailable";
            }

            ComputeBuffer positionsBuffer = null, heightsBuffer = null, weightsBuffer = null, climateBuffer = null,
                terrainBuffer = null;
            try
            {
                int count = positions.Length;
                float[] gpuHeights = new float[count];
                float[] gpuWeights = new float[count * TerrainNodes.maxBiomes];
                Vector4[] gpuClimate = new Vector4[count];
                Vector4[] gpuTerrain = new Vector4[count];
                positionsBuffer = new ComputeBuffer(count, sizeof(float) * 2);
                heightsBuffer = new ComputeBuffer(count, sizeof(float));
                weightsBuffer = new ComputeBuffer(gpuWeights.Length, sizeof(float));
                climateBuffer = new ComputeBuffer(count, sizeof(float) * 4);
                terrainBuffer = new ComputeBuffer(count, sizeof(float) * 4);
                positionsBuffer.SetData(positions);
                compute.SetInt("validation_count", count);
                compute.SetInt("rowLength", count);
                compute.SetFloat("maxTerrainHeight", maxTerrainHeight);
                compute.SetFloat("validation_texel", texel);
                seeds.Apply(compute);

                int kernel = compute.FindKernel("SampleTerrainBiomes");
                compute.SetBuffer(kernel, "validation_positions", positionsBuffer);
                compute.SetBuffer(kernel, "validation_heights", heightsBuffer);
                compute.SetBuffer(kernel, "validation_climate", climateBuffer);
                compute.SetBuffer(kernel, "biome_weights_buffer", weightsBuffer);
                compute.Dispatch(kernel, (count + 63) / 64, 1, 1);
                heightsBuffer.GetData(gpuHeights);
                weightsBuffer.GetData(gpuWeights);
                climateBuffer.GetData(gpuClimate);

                float maxHeightDifference = 0.0f;
                for (int i = 0; i < count; i++)
                {
                    int offset = i * TerrainNodes.maxBiomes;
                    // Shader buffer order is biome ID: Mountain, Plains, Desert.
                    float3 gpu = new float3(gpuWeights[offset], gpuWeights[offset + 2], gpuWeights[offset + 1]);
                    float3 climate = new float3(gpuClimate[i].x, gpuClimate[i].y, gpuClimate[i].z);
                    float weightSum = math.csum(gpu);
                    float heightDifference = Mathf.Abs(gpuHeights[i] - expected[i].height);
                    maxHeightDifference = Mathf.Max(maxHeightDifference, heightDifference);
                    if (!IsFinite(gpuHeights[i]) || !IsFinite(gpu.x) || !IsFinite(gpu.y) || !IsFinite(gpu.z) ||
                        Mathf.Abs(weightSum - 1.0f) > GpuTolerance || heightDifference > GpuTolerance ||
                        math.cmax(math.abs(gpu - expected[i].weights)) > GpuTolerance)
                        AddFailure(failures, "GPU/CPU biome sample parity exceeded tolerance at sample " + i + ".");
                    if (!(math.cmax(math.abs(climate - expected[i].climate)) <= ClimateTolerance))
                        AddFailure(failures, "GPU/CPU final climate parity exceeded tolerance at sample " + i + ".");
                }

                // The finished terrain. Erosion can move a point by at most the filter's magnitude, plus
                // its height offset, at the strongest biome's strength.
                kernel = compute.FindKernel("SampleTerrain");
                compute.SetBuffer(kernel, "validation_positions", positionsBuffer);
                compute.SetBuffer(kernel, "validation_terrain", terrainBuffer);
                compute.SetBuffer(kernel, "biome_weights_buffer", weightsBuffer);
                compute.Dispatch(kernel, (count + 63) / 64, 1, 1);
                terrainBuffer.GetData(gpuTerrain);

                float erosionBound = ErosionBound(data) / maxTerrainHeight + GpuTolerance;
                float maxErosion = 0.0f;
                double meanErosion = 0.0;
                for (int i = 0; i < count; i++)
                {
                    Vector4 terrain = gpuTerrain[i];
                    float delta = terrain.w - gpuHeights[i];
                    maxErosion = Mathf.Max(maxErosion, Mathf.Abs(delta));
                    meanErosion += delta;
                    if (!IsFinite(terrain.x) || !IsFinite(terrain.y) || !IsFinite(terrain.z) || !IsFinite(terrain.w) ||
                        terrain.w < -1e-5f || terrain.w > 1.0f + 1e-5f || terrain.x * terrain.x + terrain.y * terrain.y > 1.0f + 1e-4f)
                        AddFailure(failures, "Eroded terrain sample was non-finite, out of range, or had an invalid normal at sample " + i + ".");
                    else if (Mathf.Abs(delta) > erosionBound)
                        AddFailure(failures, "Erosion moved the terrain further than the filter's magnitude at sample " + i + ".");
                }

                return string.Format("GPU/CPU max |height delta|={0:G3} m, erosion mean/max |delta|={1:G3}/{2:G3} m",
                    maxHeightDifference * maxTerrainHeight, meanErosion / count * maxTerrainHeight, maxErosion * maxTerrainHeight);
            }
            catch (Exception exception)
            {
                AddFailure(failures, "GPU biome sampling failed: " + exception.Message);
                return "GPU sampling failed";
            }
            finally
            {
                positionsBuffer?.Release();
                heightsBuffer?.Release();
                weightsBuffer?.Release();
                climateBuffer?.Release();
                terrainBuffer?.Release();
            }
        }

        // Largest height change, in metres, the erosion filter can make with the asset's settings:
        // every octave at full amplitude, plus the height offset. Clamped like TerrainNoiseWriter bakes them.
        private static float ErosionBound(NoiseSettingsData data)
        {
            float strength = 0.0f;
            foreach (NamedNoiseSettings biome in data.biomeNoiseLayers)
                strength = Mathf.Max(strength, biome.settings.erosionStrength);
            float gain = Mathf.Clamp(data.erosionGain, 0.0f, 0.99f);
            float magnitudeSum = (1.0f - Mathf.Pow(gain, Mathf.Clamp(data.erosionOctaves, 0, 8))) / (1.0f - gain);
            return Mathf.Max(1.0f, data.erosionScale) * strength * magnitudeSum *
                   (1.0f + Mathf.Abs(Mathf.Clamp(data.erosionHeightOffset, -1.0f, 1.0f)));
        }

        private static string FormatCoverage(float3 coverage)
        {
            return string.Format("{0:F0}/{1:F0}/{2:F0}%", coverage.x * 100.0f, coverage.y * 100.0f, coverage.z * 100.0f);
        }

        private static void WritePreview(Color32[] pixels, Vector2Int size)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreviewPath) ?? "Logs");
            Texture2D texture = BiomePreviewRenderer.CreateTexture(pixels, size);
            try { File.WriteAllBytes(PreviewPath, texture.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        private static void AddFailure(List<string> failures, string message)
        {
            if (failures.Count < 12) failures.Add(message);
        }

        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static void WriteReport(string status, string details)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? "Logs");
                File.WriteAllText(ReportPath, status + " - " + DateTime.UtcNow.ToString("O") +
                    Environment.NewLine + details + Environment.NewLine);
            }
            catch (Exception exception) { Debug.LogError("Could not write biome generation report: " + exception); }
        }

        private struct SlopeStats
        {
            public float max, p95;

            public static SlopeStats From(float[] values, int count)
            {
                if (count == 0) return default;
                Array.Sort(values, 0, count);
                int p95Index = Mathf.Clamp(Mathf.CeilToInt(count * 0.95f) - 1, 0, count - 1);
                return new SlopeStats { max = values[count - 1], p95 = values[p95Index] };
            }
        }
    }
}
