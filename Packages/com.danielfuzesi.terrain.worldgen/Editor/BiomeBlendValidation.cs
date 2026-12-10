using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    /// <summary>
    /// Deterministic regression checks for the CPU and shader biome height blend.
    /// </summary>
    public static class BiomeBlendValidation
    {
        private const float Falloff = 0.1f;
        private const float ComparisonTolerance = 0.0002f;
        public const string ReportPath = "Logs/BiomeBlendValidation.txt";
        private const int MountainBiomeId = 0;
        private const int PlainsBiomeId = 1;
        private const int DesertBiomeId = 2;
        // Slots in the CPU runtime arrays (Mountain, Desert, Plains). The synthetic cases use Plains as
        // the default whatever the asset selects; the validation compute pins the same choice.
        private const int DesertSlot = 1;
        private const int PlainsSlot = 2;

        private static readonly float2 MountainElevation = new float2(0.1f, 1.0f);
        private static readonly float2 DesertElevation = new float2(-1.0f, -0.1f);
        private static readonly float2 PlainsElevation = new float2(-0.15f, 0.2f);

        [MenuItem("Tools/Terrain/Validate Biome Blending")]
        private static void RunFromMenu()
        {
            try
            {
                string summary = Run();
                Debug.Log(summary);
                EditorUtility.DisplayDialog("Biome blending validation", summary, "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Biome blending validation failed", exception.Message, "OK");
            }
        }

        /// <summary>
        /// Runs deterministic CPU and GPU blending checks without changing a scene.
        /// Throws with the collected failures; otherwise returns a concise report.
        /// </summary>
        public static string Run()
        {
            NoiseSettingsData data = WorldgenEditorContext.LoadNoiseSettings(null);
            return Run(data, TerrainNoiseWriter.GetValidationComputePath(data));
        }

        /// <summary>
        /// The checks with the given settings (for the landform count) and the generated validation compute shader.
        /// </summary>
        public static string Run(NoiseSettingsData data, string validationComputePath)
        {
            List<string> failures = new List<string>();
            VerifyWeightShape(failures);
            VerifyOverrideAndFallbackWeights(failures);

            float oldMaximumSlopeJump;
            float smoothMaximumSlopeJump;
            using (NativeArray<TerrainNodes.BiomeData> biomes = CreateBiomeData(0.82f, 0.08f, 0.17f))
            {
                VerifyCpuBlend(biomes, failures);
                MeasureSlopeJump(biomes, out oldMaximumSlopeJump, out smoothMaximumSlopeJump);
                if (!(smoothMaximumSlopeJump < oldMaximumSlopeJump))
                {
                    failures.Add(string.Format(
                        "The smooth blend did not reduce the sampled slope jump (old {0:G6}, smooth {1:G6}).",
                        oldMaximumSlopeJump, smoothMaximumSlopeJump));
                }

                VerifyGpuParity(biomes, data, validationComputePath, failures, out string gpuSummary);

                string slopeReport = string.Format(
                    "slope sweep max |Δslope|: old linear={0:G6}, smooth={1:G6}, ratio={2:G4}",
                    oldMaximumSlopeJump,
                    smoothMaximumSlopeJump,
                    oldMaximumSlopeJump > 0.0f ? smoothMaximumSlopeJump / oldMaximumSlopeJump : 0.0f);

                if (failures.Count > 0)
                {
                    throw new InvalidOperationException("Biome blending validation failed:\n- " + string.Join("\n- ", failures));
                }

                return "PASS: biome blending validation; override core/shoulders, plains fallback and ignored plains ranges, overlap normalization, " +
                       "weight endpoint/midpoint continuity, degenerate and negative falloff, bounded and equal-height CPU blends. " +
                       slopeReport + ". " + gpuSummary;
            }
        }

        /// <summary>Runs the checks and writes the report; true when they passed. Never exits the Editor.</summary>
        public static bool RunAndReport(string noiseSettingsPath)
        {
            try
            {
                NoiseSettingsData data = WorldgenEditorContext.LoadNoiseSettings(noiseSettingsPath);
                string report = Run(data, TerrainNoiseWriter.GetValidationComputePath(data));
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

        /// <summary>
        /// Batch-mode entry point that returns a reliable process exit code:
        /// -executeMethod DanielFuzesi.Terrain.Worldgen.Editor.BiomeBlendValidation.RunBatch [-noiseSettings &lt;asset&gt;]
        /// </summary>
        public static void RunBatch()
        {
            bool passed = RunAndReport(WorldgenEditorContext.GetArg("-noiseSettings"));
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }

        private static void WriteReport(string status, string details)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? "Logs");
                File.WriteAllText(ReportPath,
                    status + " - " + DateTime.UtcNow.ToString("O") + Environment.NewLine + details + Environment.NewLine);
            }
            catch (Exception exception)
            {
                Debug.LogError("Could not write biome validation report: " + exception);
            }
        }

        private static void VerifyOverrideAndFallbackWeights(List<string> failures)
        {
            const float mountainHeight = 0.82f;
            const float desertHeight = 0.08f;
            const float plainsHeight = 0.17f;
            float2 outsideMountain = new float2(0.2f, 0.5f);
            float2 outsideDesert = new float2(-0.5f, -0.2f);
            float2 narrowPlains = new float2(-0.01f, 0.01f);

            using (NativeArray<TerrainNodes.BiomeData> biomes = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight,
                       outsideMountain, outsideDesert, narrowPlains))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.95f), biomes,
                    new float3(0.0f, 0.0f, 1.0f), "default plains fallback outside every authored range", failures);
                AssertNear(BlendHeights(new float3(0.0f, 0.0f, 0.95f), biomes, PlainsSlot), plainsHeight,
                    1e-6f, "fallback terrain height", failures);

                AssertWeights(new float3(0.0f, 0.0f, 0.35f), biomes,
                    new float3(1.0f, 0.0f, 0.0f), "mountain full override in its range", failures);
                AssertWeights(new float3(0.0f, 0.0f, -0.35f), biomes,
                    new float3(0.0f, 1.0f, 0.0f), "desert full override in its range", failures);
            }

            using (NativeArray<TerrainNodes.BiomeData> overlapping = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight,
                       new float2(-0.3f, 0.3f), new float2(-0.3f, 0.3f), narrowPlains))
            {
                AssertWeights(float3.zero, overlapping,
                    new float3(0.5f, 0.5f, 0.0f), "overlapping full overrides normalize together", failures);
            }

            float2 shoulderMountain = new float2(-0.5f, 0.0f);
            float2 farDesert = new float2(-1.0f, -0.8f);
            using (NativeArray<TerrainNodes.BiomeData> shoulder = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight, shoulderMountain, farDesert, narrowPlains))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.05f), shoulder,
                    new float3(0.5f, 0.0f, 0.5f), "quintic override shoulder midpoint", failures);
                AssertWeights(new float3(0.0f, 0.0f, 0.1f), shoulder,
                    new float3(0.0f, 0.0f, 1.0f), "outer shoulder boundary returns to plains", failures);
            }

            using (NativeArray<TerrainNodes.BiomeData> hardEdge = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight, shoulderMountain, farDesert, narrowPlains, 0.0f))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.05f), hardEdge,
                    new float3(0.0f, 0.0f, 1.0f), "zero falloff has hard override bounds", failures);
                AssertWeights(float3.zero, hardEdge,
                    new float3(1.0f, 0.0f, 0.0f), "inclusive configured boundary remains full override", failures);
            }

            using (NativeArray<TerrainNodes.BiomeData> negative = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight, shoulderMountain, farDesert, narrowPlains, -0.1f))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.05f), negative,
                    new float3(0.0f, 0.0f, 1.0f), "negative falloff has hard override bounds", failures);
            }

            // Each biome uses its own falloff: the wide mountain shoulder reaches a point
            // that a default-falloff shoulder would already have left.
            float2 broad = new float2(-1.0f, 1.0f);
            using (NativeArray<TerrainNodes.BiomeData> wideMountain = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight,
                       new BiomeRanges(broad, broad, shoulderMountain, 0.4f),
                       new BiomeRanges(broad, broad, farDesert),
                       new BiomeRanges(broad, broad, narrowPlains)))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.2f), wideMountain,
                    new float3(0.5f, 0.0f, 0.5f), "per-biome falloff widens only that biome's shoulder", failures);
            }

            // Any biome can be the default: with Desert selected, Plains becomes an override
            // with its own range and Desert's range is the one that is ignored.
            using (NativeArray<TerrainNodes.BiomeData> desertDefault = CreateBiomeData(
                       mountainHeight, desertHeight, plainsHeight,
                       new float2(0.2f, 0.5f), narrowPlains, new float2(-0.5f, -0.2f)))
            {
                AssertWeights(new float3(0.0f, 0.0f, 0.95f), desertDefault,
                    new float3(0.0f, 1.0f, 0.0f), "desert default fallback", failures, DesertSlot);
                AssertWeights(new float3(0.0f, 0.0f, -0.35f), desertDefault,
                    new float3(0.0f, 0.0f, 1.0f), "plains override over a desert default", failures, DesertSlot);
                AssertWeights(new float3(0.0f, 0.0f, 0.35f), desertDefault,
                    new float3(1.0f, 0.0f, 0.0f), "mountain override over a desert default", failures, DesertSlot);
            }

            VerifyShoulderAxis(new float3(0.05f, 0.0f, 0.0f), 0, failures);
            VerifyShoulderAxis(new float3(0.0f, 0.05f, 0.0f), 1, failures);
            VerifyShoulderAxis(new float3(0.0f, 0.0f, 0.05f), 2, failures);
        }

        private static void VerifyShoulderAxis(float3 climate, int axis, List<string> failures)
        {
            float2 broad = new float2(-1.0f, 1.0f);
            float2 shoulder = new float2(-0.5f, 0.0f);
            BiomeRanges mountain = new BiomeRanges(broad, broad, broad);
            if (axis == 0) mountain.humidity = shoulder;
            if (axis == 1) mountain.temperature = shoulder;
            if (axis == 2) mountain.elevation = shoulder;
            using (NativeArray<TerrainNodes.BiomeData> biomes = CreateBiomeData(
                       0.82f, 0.08f, 0.17f,
                       mountain,
                       new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)),
                       new BiomeRanges(broad, broad, new float2(-0.01f, 0.01f))))
            {
                AssertWeights(climate, biomes, new float3(0.5f, 0.0f, 0.5f),
                    "quintic override shoulder axis " + axis, failures);
            }
        }

        private static void VerifyWeightShape(List<string> failures)
        {
            float2 range = new float2(0.0f, 1.0f);
            const float falloff = 0.2f;
            const float step = 0.002f;
            float leftEdge = range.x - falloff;
            float rightEdge = range.y + falloff;

            AssertNear(Weight(range, 0.5f, falloff), 1.0f, 1e-6f, "weight inside the range", failures);
            AssertNear(Weight(range, range.x, falloff), 1.0f, 1e-6f, "weight at the lower bound", failures);
            AssertNear(Weight(range, range.y, falloff), 1.0f, 1e-6f, "weight at the upper bound", failures);
            AssertNear(Weight(range, leftEdge, falloff), 0.0f, 1e-6f, "weight left endpoint", failures);
            AssertNear(Weight(range, rightEdge, falloff), 0.0f, 1e-6f, "weight right endpoint", failures);
            AssertNear(Weight(range, range.x - falloff * 0.5f, falloff), 0.5f, 1e-6f, "weight left shoulder midpoint", failures);
            AssertNear(Weight(range, range.y + falloff * 0.5f, falloff), 0.5f, 1e-6f, "weight right shoulder midpoint", failures);

            // The shoulder must meet both the zero region and the plateau with zero slope.
            float[] shoulderEnds = { leftEdge, range.x, range.y, rightEdge };
            const float derivativeTolerance = 0.005f;
            for (int i = 0; i < shoulderEnds.Length; i++)
            {
                float below = (Weight(range, shoulderEnds[i], falloff) - Weight(range, shoulderEnds[i] - step, falloff)) / step;
                float above = (Weight(range, shoulderEnds[i] + step, falloff) - Weight(range, shoulderEnds[i], falloff)) / step;
                if (Math.Abs(below) > derivativeTolerance || Math.Abs(above) > derivativeTolerance)
                    failures.Add(string.Format("Weight has a non-zero slope at shoulder end {0:G4} ({1:G6} / {2:G6}).",
                        shoulderEnds[i], below, above));
            }

            float degenerateAtCenter = Weight(new float2(0.25f, 0.25f), 0.25f, 0.0f);
            AssertFiniteBounded(degenerateAtCenter, "degenerate range weight", failures);
            AssertNear(degenerateAtCenter, 1.0f, 1e-6f, "degenerate range center", failures);

            for (int i = -8; i <= 8; i++)
            {
                float value = i * 0.25f;
                float negativeFalloffWeight = Weight(range, value, -0.5f);
                float zeroFalloffWeight = Weight(range, value, 0.0f);
                AssertFiniteBounded(negativeFalloffWeight, "negative falloff weight", failures);
                AssertNear(negativeFalloffWeight, zeroFalloffWeight, 1e-6f, "negative falloff clamping", failures);
            }
        }

        private static float Weight(float2 range, float value, float falloff)
        {
            return TerrainNodes.CalculateBiomeOverrideAxisWeight(range, value, falloff);
        }

        // The synthetic biomes each show only the landform of their own slot (see CreateSettings), so
        // the production landform blend reduces to one height per biome. landformCount is how many
        // landforms the generated shader has; the GPU drops the heights of slots beyond it.
        private static float BlendHeights(float3 climate, NativeArray<TerrainNodes.BiomeData> biomes, int defaultSlot,
            int landformCount = TerrainNodes.maxBiomes)
        {
            float4 landformHeights = float4.zero;
            for (int i = 0; i < math.min(TerrainNodes.maxBiomes, landformCount); i++) landformHeights[i] = biomes[i].height;
            float3 weights = TerrainNodes.CalculateNormalizedBiomeWeights(climate, biomes, defaultSlot);
            return TerrainNodes.BlendLandformHeights(weights, biomes, landformHeights);
        }

        private static void VerifyCpuBlend(NativeArray<TerrainNodes.BiomeData> biomes, List<string> failures)
        {
            for (int i = 0; i <= 400; i++)
            {
                float elevation = -1.0f + 2.0f * i / 400.0f;
                float3 climate = new float3(0.0f, 0.0f, elevation);
                float3 weights = TerrainNodes.CalculateNormalizedBiomeWeights(climate, biomes, PlainsSlot);
                float weightSum = math.csum(weights);

                AssertFiniteBounded(weights.x, "mountain CPU weight", failures);
                AssertFiniteBounded(weights.y, "desert CPU weight", failures);
                AssertFiniteBounded(weights.z, "plains CPU weight", failures);
                AssertNear(weightSum, 1.0f, 2e-5f, "configured-range CPU weight sum", failures);

                float blendedHeight = BlendHeights(climate, biomes, PlainsSlot);
                AssertFiniteBounded(blendedHeight, "CPU blended height", failures);
                if (blendedHeight < 0.08f - 1e-5f || blendedHeight > 0.82f + 1e-5f)
                {
                    failures.Add(string.Format("CPU height escaped biome height bounds at elevation {0:G4}: {1:G6}.", elevation, blendedHeight));
                }
            }

            using (NativeArray<TerrainNodes.BiomeData> equalHeightBiomes = CreateBiomeData(0.375f, 0.375f, 0.375f))
            {
                for (int i = 0; i <= 40; i++)
                {
                    float elevation = -1.0f + 2.0f * i / 40.0f;
                    float height = BlendHeights(new float3(0.0f, 0.0f, elevation), equalHeightBiomes, PlainsSlot);
                    AssertNear(height, 0.375f, 1e-6f, "equal-height blend preservation", failures);
                }
            }

            float unsupportedHeight = BlendHeights(new float3(4.0f, 4.0f, 4.0f), biomes, PlainsSlot);
            AssertFiniteBounded(unsupportedHeight, "unsupported climate blend", failures);
            AssertNear(unsupportedHeight, biomes[2].height, 1e-6f, "unsupported climate defaults to plains", failures);
        }

        private static void MeasureSlopeJump(
            NativeArray<TerrainNodes.BiomeData> biomes,
            out float oldMaximumSlopeJump,
            out float smoothMaximumSlopeJump)
        {
            const int sampleCount = 2049;
            float sampleStep = 2.0f / (sampleCount - 1);
            float previousOldSlope = 0.0f;
            float previousSmoothSlope = 0.0f;
            float previousOldHeight = LegacyLinearBlend(new float3(0.0f, 0.0f, -1.0f), biomes);
            float previousSmoothHeight = BlendHeights(new float3(0.0f, 0.0f, -1.0f), biomes, PlainsSlot);
            oldMaximumSlopeJump = 0.0f;
            smoothMaximumSlopeJump = 0.0f;

            for (int i = 1; i < sampleCount; i++)
            {
                float elevation = -1.0f + i * sampleStep;
                float oldHeight = LegacyLinearBlend(new float3(0.0f, 0.0f, elevation), biomes);
                float smoothHeight = BlendHeights(new float3(0.0f, 0.0f, elevation), biomes, PlainsSlot);
                float oldSlope = (oldHeight - previousOldHeight) / sampleStep;
                float smoothSlope = (smoothHeight - previousSmoothHeight) / sampleStep;

                if (i > 1)
                {
                    oldMaximumSlopeJump = math.max(oldMaximumSlopeJump, math.abs(oldSlope - previousOldSlope));
                    smoothMaximumSlopeJump = math.max(smoothMaximumSlopeJump, math.abs(smoothSlope - previousSmoothSlope));
                }

                previousOldHeight = oldHeight;
                previousSmoothHeight = smoothHeight;
                previousOldSlope = oldSlope;
                previousSmoothSlope = smoothSlope;
            }
        }

        private static float LegacyLinearBlend(float3 climate, NativeArray<TerrainNodes.BiomeData> biomes)
        {
            float totalWeight = 1e-5f;
            float height = 0.0f;
            for (int i = 0; i < math.min(TerrainNodes.maxBiomes, biomes.Length); i++)
            {
                NoiseSettings settings = biomes[i].settings;
                float weight = LegacyLinearWeight(settings.humidity, climate.x, Falloff) *
                               LegacyLinearWeight(settings.temperature, climate.y, Falloff) *
                               LegacyLinearWeight(settings.elevation, climate.z, Falloff);
                totalWeight += weight;
                height += biomes[i].height * weight;
            }

            return height / totalWeight;
        }

        private static float LegacyLinearWeight(float2 range, float value, float falloff)
        {
            range.x -= falloff;
            range.y += falloff;
            float midpoint = (range.x + range.y) * 0.5f;
            float extent = math.abs(range.y - range.x) * 0.5f;
            return math.saturate(1.0f - math.abs(value - midpoint) / extent);
        }

        private static void VerifyGpuParity(
            NativeArray<TerrainNodes.BiomeData> biomes,
            NoiseSettingsData data,
            string computePath,
            List<string> failures,
            out string report)
        {
            report = "GPU checks skipped (compute shaders unsupported).";
            if (!SystemInfo.supportsComputeShaders)
                return;

            AssetDatabase.ImportAsset(computePath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(computePath);
            if (compute == null)
            {
                failures.Add("Could not load " + computePath + ".");
                return;
            }

            // The shader has as many landform slots as the asset has landforms.
            int landformCount = data == null ? TerrainNodes.maxBiomes
                : math.clamp(data.landformNoiseLayers.Count, 1, NoiseSettingsData.MaxLandforms);

            BlendTestCase[] testCases = CreateBlendTestCases();
            Vector4[] gpuCases = new Vector4[testCases.Length];
            Vector4[] testHeights = new Vector4[testCases.Length];
            Vector4[] testRanges = FlattenRanges(testCases);
            Vector4[] helperResults = new Vector4[testCases.Length];
            Vector4[] entryResults = new Vector4[2];
            float[] gpuEntryWeights = new float[TerrainNodes.maxBiomes];

            for (int i = 0; i < testHeights.Length; i++)
            {
                gpuCases[i] = new Vector4(testCases[i].climate.x, testCases[i].climate.y,
                    testCases[i].climate.z, 0.0f);
                testHeights[i] = new Vector4(biomes[0].height, biomes[1].height, biomes[2].height, 0.0f);
            }

            ComputeBuffer casesBuffer = null;
            ComputeBuffer heightsBuffer = null;
            ComputeBuffer rangesBuffer = null;
            ComputeBuffer helperResultsBuffer = null;
            ComputeBuffer entryResultsBuffer = null;
            ComputeBuffer entryWeightsBuffer = null;
            try
            {
                casesBuffer = new ComputeBuffer(testCases.Length, sizeof(float) * 4);
                heightsBuffer = new ComputeBuffer(testHeights.Length, sizeof(float) * 4);
                rangesBuffer = new ComputeBuffer(testRanges.Length, sizeof(float) * 4);
                helperResultsBuffer = new ComputeBuffer(helperResults.Length, sizeof(float) * 4);
                entryResultsBuffer = new ComputeBuffer(entryResults.Length, sizeof(float) * 4);
                entryWeightsBuffer = new ComputeBuffer(gpuEntryWeights.Length, sizeof(float));
                casesBuffer.SetData(gpuCases);
                heightsBuffer.SetData(testHeights);
                rangesBuffer.SetData(testRanges);

                int helperKernel = compute.FindKernel("ValidateBlendHelpers");
                compute.SetBuffer(helperKernel, "validation_cases", casesBuffer);
                compute.SetBuffer(helperKernel, "validation_heights", heightsBuffer);
                compute.SetBuffer(helperKernel, "validation_ranges", rangesBuffer);
                compute.SetBuffer(helperKernel, "validation_results", helperResultsBuffer);
                compute.SetInt("validation_case_count", testCases.Length);
                compute.Dispatch(helperKernel, testCases.Length, 1, 1);
                helperResultsBuffer.GetData(helperResults);

                for (int i = 0; i < testCases.Length; i++)
                {
                    using (NativeArray<TerrainNodes.BiomeData> caseBiomes = CreateBiomeData(
                               biomes[0].height, biomes[1].height, biomes[2].height,
                               testCases[i].mountain, testCases[i].desert, testCases[i].plains))
                    {
                        float3 cpuWeights = TerrainNodes.CalculateNormalizedBiomeWeights(
                            testCases[i].climate, caseBiomes, PlainsSlot);
                        float cpuHeight = BlendHeights(
                            testCases[i].climate, caseBiomes, PlainsSlot, landformCount);
                        AssertNear(cpuWeights.x, testCases[i].expectedWeights.x, ComparisonTolerance,
                            testCases[i].label + " CPU mountain weight", failures);
                        AssertNear(cpuWeights.y, testCases[i].expectedWeights.y, ComparisonTolerance,
                            testCases[i].label + " CPU desert weight", failures);
                        AssertNear(cpuWeights.z, testCases[i].expectedWeights.z, ComparisonTolerance,
                            testCases[i].label + " CPU plains weight", failures);
                        AssertNear(helperResults[i].x, cpuWeights.x, ComparisonTolerance,
                            testCases[i].label + " CPU/GPU mountain weight parity", failures);
                        AssertNear(helperResults[i].y, cpuWeights.y, ComparisonTolerance,
                            testCases[i].label + " CPU/GPU desert weight parity", failures);
                        AssertNear(helperResults[i].z, cpuWeights.z, ComparisonTolerance,
                            testCases[i].label + " CPU/GPU plains weight parity", failures);
                        AssertNear(helperResults[i].w, cpuHeight, ComparisonTolerance,
                            testCases[i].label + " CPU/GPU height parity", failures);
                    }
                }

                int entryKernel = compute.FindKernel("ValidateTerrainEntryPoints");
                compute.SetBuffer(entryKernel, "validation_cases", casesBuffer);
                compute.SetBuffer(entryKernel, "validation_heights", heightsBuffer);
                compute.SetBuffer(entryKernel, "validation_ranges", rangesBuffer);
                compute.SetBuffer(entryKernel, "entry_results", entryResultsBuffer);
                compute.SetBuffer(entryKernel, "biome_weights_buffer", entryWeightsBuffer);
                compute.SetInt("rowLength", 1);
                compute.SetFloat("maxTerrainHeight", 3500.0f);
                compute.SetInt("HUMIDITY_SEED", 1741);
                compute.SetInt("TEMPERATURE_SEED", 2939);
                compute.SetInt("ELEVATION_SEED", 5417);
                compute.SetInt("WARP_SEED", 6833);
                compute.SetInt("LANDFORM_SEED", 8291);
                compute.Dispatch(entryKernel, 1, 1, 1);
                entryResultsBuffer.GetData(entryResults);
                entryWeightsBuffer.GetData(gpuEntryWeights);

                // x: the production base height, yzw: the final climate it was placed by.
                AssertFiniteBounded(entryResults[0].x, "GPU sample_base height", failures);
                AssertClimate(entryResults[0].y, "GPU final humidity", failures);
                AssertClimate(entryResults[0].z, "GPU final temperature", failures);
                AssertClimate(entryResults[0].w, "GPU final elevation", failures);
                float3 entryWeightsByArraySlot = new float3(entryResults[1].x, entryResults[1].y, entryResults[1].z);
                AssertFiniteBounded(entryWeightsByArraySlot.x, "GPU mountain entry weight", failures);
                AssertFiniteBounded(entryWeightsByArraySlot.y, "GPU desert entry weight", failures);
                AssertFiniteBounded(entryWeightsByArraySlot.z, "GPU plains entry weight", failures);
                AssertNear(entryResults[1].w, 1.0f, ComparisonTolerance, "GPU entry weight sum", failures);

                // The runtime array is Mountain, Desert, Plains, while the texture/material
                // weight buffer is indexed by biome ID: Mountain=0, Plains=1, Desert=2.
                AssertNear(gpuEntryWeights[MountainBiomeId], entryWeightsByArraySlot.x, ComparisonTolerance,
                    "GPU mountain biome-ID buffer slot", failures);
                AssertNear(gpuEntryWeights[DesertBiomeId], entryWeightsByArraySlot.y, ComparisonTolerance,
                    "GPU desert biome-ID buffer slot", failures);
                AssertNear(gpuEntryWeights[PlainsBiomeId], entryWeightsByArraySlot.z, ComparisonTolerance,
                    "GPU plains biome-ID buffer slot", failures);

                report = string.Format("GPU helper readback matched CPU for {0} synthetic fallback/override cases; the production sample returned a bounded height and climate with normalized weights in their biome-ID slots.", testCases.Length);
            }
            catch (Exception exception)
            {
                failures.Add("GPU biome blend readback failed: " + exception.Message);
            }
            finally
            {
                casesBuffer?.Release();
                heightsBuffer?.Release();
                rangesBuffer?.Release();
                helperResultsBuffer?.Release();
                entryResultsBuffer?.Release();
                entryWeightsBuffer?.Release();
            }
        }

        private static NativeArray<TerrainNodes.BiomeData> CreateBiomeData(float mountainHeight, float desertHeight, float plainsHeight)
        {
            return CreateBiomeData(mountainHeight, desertHeight, plainsHeight,
                new BiomeRanges(new float2(-1.0f, 1.0f), new float2(-1.0f, 1.0f), MountainElevation),
                new BiomeRanges(new float2(-1.0f, 1.0f), new float2(-1.0f, 1.0f), DesertElevation),
                new BiomeRanges(new float2(-1.0f, 1.0f), new float2(-1.0f, 1.0f), PlainsElevation));
        }

        private static NativeArray<TerrainNodes.BiomeData> CreateBiomeData(
            float mountainHeight, float desertHeight, float plainsHeight,
            float2 mountainElevation, float2 desertElevation, float2 plainsElevation, float falloff = Falloff)
        {
            float2 broad = new float2(-1.0f, 1.0f);
            return CreateBiomeData(mountainHeight, desertHeight, plainsHeight,
                new BiomeRanges(broad, broad, mountainElevation, falloff),
                new BiomeRanges(broad, broad, desertElevation, falloff),
                new BiomeRanges(broad, broad, plainsElevation, falloff));
        }

        private static NativeArray<TerrainNodes.BiomeData> CreateBiomeData(
            float mountainHeight, float desertHeight, float plainsHeight,
            BiomeRanges mountainRanges, BiomeRanges desertRanges, BiomeRanges plainsRanges)
        {
            NativeArray<TerrainNodes.BiomeData> biomes = new NativeArray<TerrainNodes.BiomeData>(TerrainNodes.maxBiomes, Allocator.Temp);
            biomes[0] = new TerrainNodes.BiomeData
            {
                settings = CreateSettings(mountainRanges, 0),
                height = mountainHeight
            };
            biomes[1] = new TerrainNodes.BiomeData
            {
                settings = CreateSettings(desertRanges, 1),
                height = desertHeight
            };
            biomes[2] = new TerrainNodes.BiomeData
            {
                settings = CreateSettings(plainsRanges, 2),
                height = plainsHeight
            };
            return biomes;
        }

        private struct BiomeRanges
        {
            public float2 humidity;
            public float2 temperature;
            public float2 elevation;
            public float falloff;

            public BiomeRanges(float2 humidity, float2 temperature, float2 elevation, float falloff = Falloff)
            {
                this.humidity = humidity;
                this.temperature = temperature;
                this.elevation = elevation;
                this.falloff = falloff;
            }
        }

        // slot is the biome's index in the runtime arrays; it shows only the landform with that index.
        private static NoiseSettings CreateSettings(BiomeRanges ranges, int slot)
        {
            float4 influence = float4.zero;
            influence[slot] = 1.0f;
            return new NoiseSettings
            {
                humidity = ranges.humidity,
                temperature = ranges.temperature,
                elevation = ranges.elevation,
                blendFalloff = ranges.falloff,
                landformInfluence = influence
            };
        }

        private static BlendTestCase[] CreateBlendTestCases()
        {
            float2 broad = new float2(-1.0f, 1.0f);
            float2 narrowPlains = new float2(-0.01f, 0.01f);
            BiomeRanges plains = new BiomeRanges(broad, broad, narrowPlains);

            return new[]
            {
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.95f),
                    new BiomeRanges(broad, broad, new float2(0.2f, 0.5f)),
                    new BiomeRanges(broad, broad, new float2(-0.5f, -0.2f)), plains,
                    new float3(0.0f, 0.0f, 1.0f), "default plains fallback outside authored ranges"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.35f),
                    new BiomeRanges(broad, broad, new float2(0.2f, 0.5f)),
                    new BiomeRanges(broad, broad, new float2(-0.5f, -0.2f)), plains,
                    new float3(1.0f, 0.0f, 0.0f), "mountain override core"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, -0.35f),
                    new BiomeRanges(broad, broad, new float2(0.2f, 0.5f)),
                    new BiomeRanges(broad, broad, new float2(-0.5f, -0.2f)), plains,
                    new float3(0.0f, 1.0f, 0.0f), "desert override core"),
                new BlendTestCase(
                    float3.zero,
                    new BiomeRanges(new float2(-0.3f, 0.3f), new float2(-0.3f, 0.3f), new float2(-0.3f, 0.3f)),
                    new BiomeRanges(new float2(-0.3f, 0.3f), new float2(-0.3f, 0.3f), new float2(-0.3f, 0.3f)), plains,
                    new float3(0.5f, 0.5f, 0.0f), "overlapping overrides normalize"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.05f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f)),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.5f, 0.0f, 0.5f), "mountain shoulder midpoint"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.1f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f)),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.0f, 0.0f, 1.0f), "mountain shoulder outer boundary"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.05f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f), 0.0f),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f), 0.0f), plains,
                    new float3(0.0f, 0.0f, 1.0f), "zero falloff outside override bounds"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.05f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f), -0.1f),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f), -0.1f), plains,
                    new float3(0.0f, 0.0f, 1.0f), "negative falloff outside override bounds"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.0f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f), 0.0f),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f), 0.0f), plains,
                    new float3(1.0f, 0.0f, 0.0f), "zero falloff includes configured boundary"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.2f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f), 0.4f),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.5f, 0.0f, 0.5f), "per-biome falloff widens the mountain shoulder"),
                new BlendTestCase(
                    new float3(0.05f, 0.0f, 0.0f),
                    new BiomeRanges(new float2(-0.5f, 0.0f), broad, broad),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.5f, 0.0f, 0.5f), "humidity shoulder midpoint"),
                new BlendTestCase(
                    new float3(0.0f, 0.05f, 0.0f),
                    new BiomeRanges(broad, new float2(-0.5f, 0.0f), broad),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.5f, 0.0f, 0.5f), "temperature shoulder midpoint"),
                new BlendTestCase(
                    new float3(0.0f, 0.0f, 0.05f),
                    new BiomeRanges(broad, broad, new float2(-0.5f, 0.0f)),
                    new BiomeRanges(broad, broad, new float2(-1.0f, -0.8f)), plains,
                    new float3(0.5f, 0.0f, 0.5f), "elevation shoulder midpoint")
            };
        }

        private static Vector4[] FlattenRanges(BlendTestCase[] testCases)
        {
            Vector4[] ranges = new Vector4[testCases.Length * TerrainNodes.maxBiomes * 2];
            for (int caseIndex = 0; caseIndex < testCases.Length; caseIndex++)
            {
                BiomeRanges[] biomeRanges =
                {
                    testCases[caseIndex].mountain,
                    testCases[caseIndex].desert,
                    testCases[caseIndex].plains
                };

                for (int biomeIndex = 0; biomeIndex < biomeRanges.Length; biomeIndex++)
                {
                    int rangeIndex = (caseIndex * TerrainNodes.maxBiomes + biomeIndex) * 2;
                    BiomeRanges biome = biomeRanges[biomeIndex];
                    ranges[rangeIndex] = new Vector4(
                        biome.humidity.x, biome.humidity.y, biome.temperature.x, biome.temperature.y);
                    ranges[rangeIndex + 1] = new Vector4(biome.elevation.x, biome.elevation.y, biome.falloff, 0.0f);
                }
            }

            return ranges;
        }

        private struct BlendTestCase
        {
            public float3 climate;
            public BiomeRanges mountain;
            public BiomeRanges desert;
            public BiomeRanges plains;
            public float3 expectedWeights;
            public string label;

            public BlendTestCase(
                float3 climate,
                BiomeRanges mountain, BiomeRanges desert, BiomeRanges plains,
                float3 expectedWeights, string label)
            {
                this.climate = climate;
                this.mountain = mountain;
                this.desert = desert;
                this.plains = plains;
                this.expectedWeights = expectedWeights;
                this.label = label;
            }
        }

        private static void AssertWeights(
            float3 climate, NativeArray<TerrainNodes.BiomeData> biomes,
            float3 expected, string label, List<string> failures, int defaultSlot = PlainsSlot)
        {
            float3 actual = TerrainNodes.CalculateNormalizedBiomeWeights(climate, biomes, defaultSlot);
            AssertFiniteBounded(actual.x, label + " mountain weight", failures);
            AssertFiniteBounded(actual.y, label + " desert weight", failures);
            AssertFiniteBounded(actual.z, label + " plains weight", failures);
            AssertNear(math.csum(actual), 1.0f, 2e-5f, label + " weight sum", failures);
            AssertNear(actual.x, expected.x, 2e-5f, label + " mountain weight", failures);
            AssertNear(actual.y, expected.y, 2e-5f, label + " desert weight", failures);
            AssertNear(actual.z, expected.z, 2e-5f, label + " plains weight", failures);
        }

        private static void AssertFiniteBounded(float value, string label, List<string> failures)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < -1e-6f || value > 1.0f + 1e-6f)
                failures.Add(string.Format("{0} must be finite and in [0, 1], got {1:G8}.", label, value));
        }

        private static void AssertClimate(float value, string label, List<string> failures)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < -1.0f - 1e-4f || value > 1.0f + 1e-4f)
                failures.Add(string.Format("{0} must be finite and in [-1, 1], got {1:G8}.", label, value));
        }

        private static void AssertNear(float actual, float expected, float tolerance, string label, List<string> failures)
        {
            if (float.IsNaN(actual) || float.IsInfinity(actual) || Math.Abs(actual - expected) > tolerance)
                failures.Add(string.Format("{0}: expected {1:G8} ± {2:G4}, got {3:G8}.", label, expected, tolerance, actual));
        }
    }
}
