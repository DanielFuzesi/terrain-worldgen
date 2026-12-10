using System.Collections;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using static DanielFuzesi.Terrain.Worldgen.FastNoiseLite;

namespace DanielFuzesi.Terrain.Worldgen
{
    [BurstCompile]
    public class NodeInitializer : MonoBehaviour
    {
        public NoiseSettingsData data;
        public TerrainNodes nodes;
        private SeedManager seedManager;

        private void Awake()
        {
            seedManager = SeedManager.Instance;

            nodes = CreateNodes(data, nodes, seedManager.HumiditySeed, seedManager.TemperatureSeed,
                seedManager.ElevationSeed, seedManager.WarpSeed, seedManager.LandformSeed);
        }

        // Builds the CPU mirror of the terrain nodes for explicit seeds. Layer settings come
        // from data when it is assigned, otherwise the settings already on nodes are kept.
        public static TerrainNodes CreateNodes(NoiseSettingsData data, TerrainNodes nodes, int humiditySeed,
            int temperatureSeed, int elevationSeed, int warpSeed, int landformSeed)
        {
            AssignSettings(data, ref nodes);
            nodes.landforms ??= new TerrainNodes.BiomeStateData[0];

            // Global noise states
            nodes.humiditySettings = SetUpNoiseStates(nodes.humiditySettings, humiditySeed);
            nodes.temperatureSettings = SetUpNoiseStates(nodes.temperatureSettings, temperatureSeed);
            nodes.elevationSettings = SetUpNoiseStates(nodes.elevationSettings, elevationSeed);
            if (nodes.hasWarp) nodes.warpSettings = SetUpNoiseStates(nodes.warpSettings, warpSeed);

            // Landform noise states: one seed, stepped per landform like the generated shader definitions.
            for (int i = 0; i < nodes.landforms.Length; i++)
            {
                nodes.landforms[i] = SetUpNoiseStates(nodes.landforms[i],
                    unchecked(landformSeed + i * NoiseSettingsData.LandformSeedStep));
            }

            return nodes;
        }

        private static void AssignSettings(NoiseSettingsData data, ref TerrainNodes nodes)
        {
            if (data == null) return;

            // Global settings
            nodes.humiditySettings.settings = data.globalNoiseLayers.Find(x => x.name.ToLower() == "humidity").settings;
            nodes.temperatureSettings.settings = data.globalNoiseLayers.Find(x => x.name.ToLower() == "temperature").settings;
            nodes.elevationSettings.settings = data.globalNoiseLayers.Find(x => x.name.ToLower() == "elevation").settings;

            // The Warp layer is optional; only its domain warp is used.
            nodes.hasWarp = data.TryGetSharedWarp(out NoiseSettings warp) && warp.domainWarpType != DomainWarpType.None;
            nodes.warpSettings.settings = warp;

            // Landforms keep the asset's order, which is how biomes index their influences.
            int landformCount = Mathf.Min(data.landformNoiseLayers.Count, NoiseSettingsData.MaxLandforms);
            nodes.landforms = new TerrainNodes.BiomeStateData[landformCount];
            for (int i = 0; i < landformCount; i++)
            {
                nodes.landforms[i].settings = data.landformNoiseLayers[i].settings;
            }

            // Biome settings
            nodes.mountainSettings = data.biomeNoiseLayers.Find(x => x.name.ToLower() == "mountain").settings;
            nodes.desertSettings = data.biomeNoiseLayers.Find(x => x.name.ToLower() == "desert").settings;
            nodes.plainsSettings = data.biomeNoiseLayers.Find(x => x.name.ToLower() == "plains").settings;

            // Runtime biome arrays are ordered Mountain, Desert, Plains.
            string defaultBiome = data.biomeNoiseLayers[data.GetDefaultBiomeLayerIndex()].name.ToLower();
            nodes.defaultBiomeIndex = defaultBiome == "mountain" ? 0 : defaultBiome == "desert" ? 1 : 2;
            nodes.baseHeightAmplitude = Mathf.Max(0.0f, data.baseHeightAmplitude);

            // Climate, clamped like TerrainNoiseWriter clamps the baked values.
            nodes.latitudeStrength = data.latitudeStrength;
            nodes.latitudeFrequency = data.LatitudeFrequency();
            nodes.temperatureLapsePerKm = data.temperatureLapsePerKm;
            nodes.evaporation = data.evaporation;
            nodes.wind = data.WindVector();
            nodes.rainDistance = data.rainDistance;
            nodes.windwardStrength = Mathf.Max(0.0f, data.windwardStrength);
            nodes.rainShadowStrength = Mathf.Max(0.0f, data.rainShadowStrength);
        }

        public static TerrainNodes.BiomeStateData SetUpNoiseStates(TerrainNodes.BiomeStateData stateData, int seed)
        {
            // Set base state
            FastNoiseLite fnl = new(seed);
            fnl.SetFrequency(stateData.settings.frequency);
            fnl.SetNoiseType(stateData.settings.noiseType);
            fnl.SetRotationType3D(stateData.settings.rotationType3D);
            fnl.SetFractalType((FractalType)stateData.settings.fractalType);
            fnl.SetFractalOctaves(stateData.settings.octaves);
            fnl.SetFractalLacunarity(stateData.settings.lacunarity);
            fnl.SetFractalGain(stateData.settings.gain);
            fnl.SetFractalWeightedStrength(stateData.settings.weightedStrength);
            fnl.SetFractalPingPongStrength(stateData.settings.pingPongStrength);
            fnl.SetCellularDistanceFunction(stateData.settings.cellularDistanceFunction);
            fnl.SetCellularReturnType(stateData.settings.cellularReturnType);
            fnl.SetCellularJitter(stateData.settings.cellularJitterMod);
            fnl.SetDomainWarpType(stateData.settings.domainWarpType);
            fnl.SetDomainWarpAmp(stateData.settings.domainWarpAmp);

            stateData.fnl = fnl;

            // Set warp state
            if (stateData.settings.domainWarpType == DomainWarpType.None) return stateData;

            FastNoiseLite fnlWarp = new(seed);
            fnlWarp.SetFrequency(stateData.settings.domainWarpFrequency);
            fnlWarp.SetNoiseType(stateData.settings.noiseType);
            fnlWarp.SetRotationType3D(stateData.settings.rotationType3D);
            fnlWarp.SetFractalType((FractalType)stateData.settings.domainWarpFractalType);
            fnlWarp.SetFractalOctaves(stateData.settings.domainWarpOctaves);
            fnlWarp.SetFractalLacunarity(stateData.settings.domainWarpLacunarity);
            fnlWarp.SetFractalGain(stateData.settings.domainWarpGain);
            fnlWarp.SetFractalWeightedStrength(stateData.settings.weightedStrength);
            fnlWarp.SetFractalPingPongStrength(stateData.settings.pingPongStrength);
            fnlWarp.SetCellularDistanceFunction(stateData.settings.cellularDistanceFunction);
            fnlWarp.SetCellularReturnType(stateData.settings.cellularReturnType);
            fnlWarp.SetCellularJitter(stateData.settings.cellularJitterMod);
            fnlWarp.SetDomainWarpType(stateData.settings.domainWarpType);
            fnlWarp.SetDomainWarpAmp(stateData.settings.domainWarpAmp);
            stateData.fnlWarp = fnlWarp;

            return stateData;
        }
    }

    // CPU mirror of TerrainNodes.cginc and sample_base in NoiseExtensions.cginc. Not used at runtime:
    // it feeds the editor previews and the parity harnesses, and does not include erosion.
    [BurstCompile]
    public struct TerrainNodes
    {
        public struct BiomeStateData
        {
            public NoiseSettings settings;
            public FastNoiseLite fnl;
            public FastNoiseLite fnlWarp;
        }

        // One biome slot. The terrain only reads settings; height carries a landform height per slot
        // in BiomeBlendValidation's synthetic cases.
        public struct BiomeData
        {
            public NoiseSettings settings;
            public float height;
        }

        // Global settings
        public BiomeStateData humiditySettings;
        public BiomeStateData temperatureSettings;
        public BiomeStateData elevationSettings;
        public BiomeStateData warpSettings;
        public bool hasWarp;

        // Landforms, in the order of the asset's landform list
        public BiomeStateData[] landforms;

        // Biome settings
        public NoiseSettings mountainSettings;
        public NoiseSettings desertSettings;
        public NoiseSettings plainsSettings;

        // TODO: Update this if more biomes are added
        public const int maxBiomes = 3;

        // Slot of the default biome in the Mountain, Desert, Plains runtime arrays.
        public int defaultBiomeIndex;
        // Height in metres added under every landform, scaled by the elevation layer.
        public float baseHeightAmplitude;

        // Climate coupling, see Climate()
        public float latitudeStrength;
        public float latitudeFrequency;
        public float temperatureLapsePerKm;
        public float evaporation;
        public float2 wind;
        public float rainDistance;
        public float windwardStrength;
        public float rainShadowStrength;

        // ==================== GLOBAL CLIMATE NODES ====================
        private float GetGlobalNoise(BiomeStateData data, float2 worldP)
        {
            if (data.settings.domainWarpType != DomainWarpType.None) data.fnlWarp.DomainWarp(ref worldP.x, ref worldP.y);

            float noise = data.fnl.GetNoise(worldP.x, worldP.y);
            noise = math.clamp(noise, data.settings.averageNoiseValueMinMax.x, data.settings.averageNoiseValueMinMax.y);
            noise = WorldgenMath.ScaleNoiseRange(data.settings.averageNoiseValueMinMax, noise);

            return noise;
        }

        public float HumidityNode(float2 worldP)
        {
            return GetGlobalNoise(humiditySettings, worldP);
        }

        public float TemperatureNode(float2 worldP)
        {
            return GetGlobalNoise(temperatureSettings, worldP);
        }

        public float ElevationNode(float2 worldP)
        {
            return GetGlobalNoise(elevationSettings, worldP);
        }

        // One warp shared by every layer. Mirrors shared_warp.
        public float2 SharedWarp(float2 worldP)
        {
            if (hasWarp) warpSettings.fnlWarp.DomainWarp(ref worldP.x, ref worldP.y);
            return worldP;
        }
        // ==================== END GLOBAL CLIMATE NODES ====================

        // ==================== GEOLOGY ====================

        // Broad normalized height under every landform: lowlands at elevation -1, highlands at +1.
        public float BaseHeightNode(float elevation, float maxTerrainHeight)
        {
            return math.saturate(elevation * 0.5f + 0.5f) * baseHeightAmplitude / maxTerrainHeight;
        }

        // How much of a landform exists at this elevation. Mirrors landform_gate.
        public float LandformGate(int index, float elevation)
        {
            NoiseSettings settings = landforms[index].settings;
            return CalculateBiomeOverrideAxisWeight(settings.elevation, elevation, settings.blendFalloff);
        }

        public static float LandformAmplitude(NoiseSettings settings)
        {
            return settings.useAmplitude ? settings.layerAmplitude : 1.0f;
        }

        // Normalized height of one landform's own noise at a position already bent by the shared warp.
        private float GetLandformHeight(BiomeStateData data, float2 worldP, float maxTerrainHeight)
        {
            if (data.settings.domainWarpType != DomainWarpType.None) data.fnlWarp.DomainWarp(ref worldP.x, ref worldP.y);

            float noise = data.fnl.GetNoise(worldP.x, worldP.y);
            noise = math.clamp(noise, data.settings.averageNoiseValueMinMax.x, data.settings.averageNoiseValueMinMax.y);
            noise = WorldgenMath.NormalizeRange(data.settings.averageNoiseValueMinMax, noise);
            noise *= LandformAmplitude(data.settings);
            noise /= maxTerrainHeight; // Normalize the value to 0 and 1 range

            return noise;
        }

        // Each landform's strength is its influence blended by biome weight. landformHeights already
        // include each landform's gate. Mirrors blend_landform_heights.
        public static float BlendLandformHeights(float3 weights, NativeArray<BiomeData> biomes, float4 landformHeights)
        {
            float blendedHeight = 0.0f;
            for (int f = 0; f < NoiseSettingsData.MaxLandforms; f++)
            {
                float influence = 0.0f;
                for (int b = 0; b < maxBiomes; b++)
                {
                    influence += weights[b] * math.max(0.0f, biomes[b].settings.landformInfluence[f]);
                }
                blendedHeight += influence * landformHeights[f];
            }

            return blendedHeight;
        }

        // Height expected at an elevation before any noise is sampled. Mirrors macro_height.
        public float MacroHeight(float elevation, float maxTerrainHeight)
        {
            float height = BaseHeightNode(elevation, maxTerrainHeight);
            for (int f = 0; f < landforms.Length; f++)
            {
                height += LandformGate(f, elevation) * LandformAmplitude(landforms[f].settings) * 0.5f / maxTerrainHeight;
            }

            return height;
        }
        // ==================== END GEOLOGY ====================

        // ==================== CLIMATE ====================

        // Smooth max(x, 0), see smooth_positive.
        public static float SmoothPositive(float x)
        {
            return 0.5f * (x + math.sqrt(x * x + 0.0025f));
        }

        // Final climate (humidity, temperature, elevation) at a warped position: the base climate of the
        // noise layers and latitude bands, changed by the terrain. Mirrors get_climate.
        public float3 Climate(float2 worldP, float elevation, float geologyHeight, float maxTerrainHeight)
        {
            float kilometres = maxTerrainHeight * 0.001f;

            float temperature = TemperatureNode(worldP);
            if (latitudeStrength != 0.0f) temperature += latitudeStrength * math.sin(worldP.y * latitudeFrequency);
            temperature = math.clamp(temperature - temperatureLapsePerKm * geologyHeight * kilometres, -1.0f, 1.0f);

            float humidity = HumidityNode(worldP) - evaporation * temperature;
            if (windwardStrength > 0.0f || rainShadowStrength > 0.0f)
            {
                float upwind = ElevationNode(worldP - wind * rainDistance);
                float rise = (MacroHeight(elevation, maxTerrainHeight) - MacroHeight(upwind, maxTerrainHeight)) * kilometres;
                humidity += windwardStrength * SmoothPositive(rise) - rainShadowStrength * SmoothPositive(-rise);
            }

            return new float3(math.clamp(humidity, -1.0f, 1.0f), temperature, elevation);
        }
        // ==================== END CLIMATE ====================

        // Writes the biome settings into biomes in runtime order: Mountain, Desert, Plains.
        public void FillBiomes(NativeArray<BiomeData> biomes)
        {
            biomes[0] = new BiomeData { settings = mountainSettings };
            biomes[1] = new BiomeData { settings = desertSettings };
            biomes[2] = new BiomeData { settings = plainsSettings };
        }

        // Normalized height before erosion, with the biome weights and the final climate behind it.
        // biomes holds the settings from FillBiomes. Mirrors sample_base.
        public float SampleBase(float2 worldP, float maxTerrainHeight, NativeArray<BiomeData> biomes,
            out float3 weights, out float3 climate)
        {
            float2 warpedP = SharedWarp(worldP);
            float elevation = ElevationNode(warpedP);
            float baseHeight = BaseHeightNode(elevation, maxTerrainHeight);

            float4 landformHeights = float4.zero;
            float geologyHeight = baseHeight;
            for (int f = 0; f < landforms.Length; f++)
            {
                float gate = LandformGate(f, elevation);
                if (gate > 0.0f) landformHeights[f] = gate * GetLandformHeight(landforms[f], warpedP, maxTerrainHeight);
                geologyHeight += landformHeights[f];
            }

            climate = Climate(warpedP, elevation, geologyHeight, maxTerrainHeight);
            weights = CalculateNormalizedBiomeWeights(climate, biomes, defaultBiomeIndex);

            return math.saturate(baseHeight + BlendLandformHeights(weights, biomes, landformHeights));
        }

        // Returns normalized weights for biomes ordered Mountain, Desert, Plains. The default
        // biome is the residual of the others; its own configured climate range is ignored.
        public static float3 CalculateNormalizedBiomeWeights(float3 climate, NativeArray<BiomeData> biomes,
            int defaultBiomeIndex)
        {
            float3 weights = float3.zero;
            float defaultWeight = 1.0f;
            for (int i = 0; i < maxBiomes; i++)
            {
                if (i == defaultBiomeIndex) continue;
                weights[i] = CalculateBiomeOverrideWeight(climate, biomes[i].settings);
                defaultWeight *= 1.0f - weights[i];
            }
            weights[defaultBiomeIndex] = defaultWeight;

            // With two overrides a and b the sum is 1 + a * b, so it is never zero.
            return weights / math.csum(weights);
        }

        private static float CalculateBiomeOverrideWeight(float3 climate, NoiseSettings settings)
        {
            return CalculateBiomeOverrideAxisWeight(settings.humidity, climate.x, settings.blendFalloff) *
                   CalculateBiomeOverrideAxisWeight(settings.temperature, climate.y, settings.blendFalloff) *
                   CalculateBiomeOverrideAxisWeight(settings.elevation, climate.z, settings.blendFalloff);
        }

        public static float CalculateBiomeOverrideAxisWeight(float2 range, float value, float falloff)
        {
            float lowerBound = math.min(range.x, range.y);
            float upperBound = math.max(range.x, range.y);
            if (value >= lowerBound && value <= upperBound)
            {
                return 1.0f;
            }

            if (falloff <= 0.0f)
            {
                return 0.0f;
            }

            float transition = value < lowerBound
                ? (value - lowerBound + falloff) / falloff
                : (upperBound + falloff - value) / falloff;
            return QuinticSmootherStep(transition);
        }

        private static float QuinticSmootherStep(float value)
        {
            value = math.saturate(value);
            if (value > 0.5f)
            {
                float inverseValue = 1.0f - value;
                float inverseSmoothed = inverseValue * inverseValue * inverseValue *
                                        (inverseValue * (inverseValue * 6.0f - 15.0f) + 10.0f);
                return math.saturate(1.0f - inverseSmoothed);
            }

            return math.saturate(value * value * value * (value * (value * 6.0f - 15.0f) + 10.0f));
        }
    }
}
