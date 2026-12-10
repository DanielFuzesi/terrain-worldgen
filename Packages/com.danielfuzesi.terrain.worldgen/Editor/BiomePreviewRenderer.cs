using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Editor
{
    /// <summary>
    /// Samples the CPU mirror of the terrain and draws a top-down preview. Shared by the
    /// Terrain Noise Editor and BiomeGenerationValidation so both show the same picture.
    /// </summary>
    public static class BiomePreviewRenderer
    {
        public const int PanelGap = 2;
        public static string SamplingComputePath(NoiseSettingsData data) => TerrainNoiseWriter.GetSamplingComputePath(data);

        // Indexed like the runtime biome arrays: Mountain, Desert, Plains.
        public static readonly string[] BiomeNames = { "Mountain", "Desert", "Plains" };
        public static readonly Color[] BiomePalette =
        {
            new Color32(137, 157, 183, 255), new Color32(218, 174, 91, 255), new Color32(103, 166, 83, 255)
        };

        // What a preview picture shows. Eroded is rendered on the GPU from the generated shader definitions.
        public enum Mode { Biomes, Height, Temperature, Humidity, Eroded }

        private static readonly Color Cold = new Color32(58, 108, 214, 255);
        private static readonly Color Mild = new Color32(236, 234, 224, 255);
        private static readonly Color Hot = new Color32(214, 78, 48, 255);
        private static readonly Color Dry = new Color32(196, 160, 104, 255);
        private static readonly Color Wet = new Color32(36, 122, 168, 255);
        // Towards the top left of the picture, like a map.
        private static readonly float3 LightDirection = math.normalize(new float3(-0.6f, 0.75f, 0.6f));

        public struct Sample
        {
            public float height;
            public float3 weights;
            public float3 climate; // final humidity, temperature, elevation
        }

        public struct SeedSet
        {
            public int humidity, temperature, elevation, warp, landform;

            public static SeedSet FromRoot(int root)
            {
                unchecked
                {
                    return new SeedSet
                    {
                        humidity = root + 11, temperature = root + 29, elevation = root + 47,
                        warp = root + 59, landform = root + 71
                    };
                }
            }

            public void Apply(ComputeShader compute)
            {
                compute.SetInt("HUMIDITY_SEED", humidity);
                compute.SetInt("TEMPERATURE_SEED", temperature);
                compute.SetInt("ELEVATION_SEED", elevation);
                compute.SetInt("WARP_SEED", warp);
                compute.SetInt("LANDFORM_SEED", landform);
            }
        }

        public static TerrainNodes CreateNodes(NoiseSettingsData data, SeedSet seeds)
        {
            if (data == null) throw new System.ArgumentNullException(nameof(data), "The NoiseSettingsData asset is not loaded; the CPU mirror would sample empty settings.");
            return NodeInitializer.CreateNodes(data, default, seeds.humidity, seeds.temperature,
                seeds.elevation, seeds.warp, seeds.landform);
        }

        // Height range of the loaded terrain, or one large enough for every landform when its scene is not open.
        public static float ResolveMaxTerrainHeight(NoiseSettingsData data)
        {
            IWorldgenHost host = WorldgenHosts.FindInLoadedScenes();
            if (host != null) return host.MaxTerrainHeight;

            float total = Mathf.Max(0.0f, data.baseHeightAmplitude);
            foreach (NamedNoiseSettings layer in data.landformNoiseLayers)
                total += Mathf.Max(0.0f, TerrainNodes.LandformAmplitude(layer.settings));
            return Mathf.Max(total, 1.0f);
        }

        // Finest mesh spacing of the loaded terrain, which is the stencil step of the eroded sample.
        public static float ResolveTexel()
        {
            IWorldgenHost host = WorldgenHosts.FindInLoadedScenes();
            return host != null ? host.FinestTexel : 8.0f;
        }

        // biomes is scratch space for the biome settings, sized TerrainNodes.maxBiomes.
        public static Sample SampleAt(TerrainNodes nodes, float2 worldPosition, float maxTerrainHeight,
            NativeArray<TerrainNodes.BiomeData> biomes)
        {
            nodes.FillBiomes(biomes);
            Sample sample = new Sample();
            sample.height = nodes.SampleBase(worldPosition, maxTerrainHeight, biomes, out sample.weights, out sample.climate);
            return sample;
        }

        public static Vector2Int PreviewSize(int panels, int resolution)
        {
            return new Vector2Int(panels * resolution + (panels - 1) * PanelGap, 2 * resolution + PanelGap);
        }

        // Top row: biome colour shaded by height. Bottom row: height as greyscale.
        // palette is indexed like BiomeNames and defaults to BiomePalette.
        public static void DrawPanel(Color32[] pixels, int width, int panel, int resolution, Sample[] samples,
            Color[] palette = null)
        {
            palette ??= BiomePalette;
            float maxHeight = 0.0f;
            for (int i = 0; i < samples.Length; i++) maxHeight = Mathf.Max(maxHeight, samples[i].height);

            for (int i = 0; i < samples.Length; i++)
            {
                float relief = maxHeight > 0.0f ? Mathf.Clamp01(samples[i].height / maxHeight) : 0.0f;
                float shade = Mathf.Lerp(0.58f, 1.0f, relief);
                float3 weights = samples[i].weights;
                Color color = palette[0] * weights.x + palette[1] * weights.y + palette[2] * weights.z;
                byte grey = (byte)(Mathf.Sqrt(relief) * 255.0f);
                int x = panel * (resolution + PanelGap) + i % resolution;
                int z = i / resolution;
                pixels[z * width + x] = new Color32(grey, grey, grey, 255);
                pixels[(z + resolution + PanelGap) * width + x] = new Color32((byte)(color.r * shade * 255.0f),
                    (byte)(color.g * shade * 255.0f), (byte)(color.b * shade * 255.0f), 255);
            }
        }

        public static Texture2D CreateTexture(Color32[] pixels, Vector2Int size)
        {
            Texture2D texture = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        // Share of the whole world each biome is expected to take, indexed like BiomeNames. Biome weights
        // follow the final climate, which follows the terrain, so this runs the full base sample at
        // far-apart points over several seeds. The points are random on purpose: a regular grid lands on
        // the noise lattice and skews the result.
        // climateDensity, when given, receives how many samples fell in each cell of a bins x bins chart:
        // x = temperature, y = humidity, both -1..1. A maxTerrainHeight of 0 means ResolveMaxTerrainHeight(data).
        public static float3 ExpectedCoverage(NoiseSettingsData data, int[] climateDensity = null, int bins = 0,
            float maxTerrainHeight = 0f)
        {
            const int seedCount = 4, pointsPerSeed = 4096;
            const float halfExtent = 500000.0f;
            Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x9E3779B9u); // fixed, so results repeat
            if (maxTerrainHeight <= 0f) maxTerrainHeight = ResolveMaxTerrainHeight(data);
            float3 coverage = float3.zero;
            if (climateDensity != null) System.Array.Clear(climateDensity, 0, climateDensity.Length);

            using (NativeArray<TerrainNodes.BiomeData> biomes =
                   new NativeArray<TerrainNodes.BiomeData>(TerrainNodes.maxBiomes, Allocator.Temp))
            {
                for (int seed = 0; seed < seedCount; seed++)
                {
                    TerrainNodes nodes = CreateNodes(data, SeedSet.FromRoot(104729 + seed * 7919));
                    for (int i = 0; i < pointsPerSeed; i++)
                    {
                        Sample sample = SampleAt(nodes, random.NextFloat2(-halfExtent, halfExtent), maxTerrainHeight, biomes);
                        coverage += sample.weights;
                        if (climateDensity == null) continue;
                        int column = math.clamp((int)((sample.climate.y * 0.5f + 0.5f) * bins), 0, bins - 1);
                        int row = math.clamp((int)((sample.climate.x * 0.5f + 0.5f) * bins), 0, bins - 1);
                        climateDensity[row * bins + column]++;
                    }
                }
            }

            return coverage / (seedCount * pointsPerSeed);
        }

        // CPU samples of a worldSize-metre square centred on the origin, row by row from the south-west corner.
        public static Sample[] SampleGrid(NoiseSettingsData data, int seedRoot, float worldSize, int resolution)
        {
            float maxTerrainHeight = ResolveMaxTerrainHeight(data);
            TerrainNodes nodes = CreateNodes(data, SeedSet.FromRoot(seedRoot));
            Sample[] samples = new Sample[resolution * resolution];
            float step = worldSize / (resolution - 1);

            using (NativeArray<TerrainNodes.BiomeData> biomes =
                   new NativeArray<TerrainNodes.BiomeData>(TerrainNodes.maxBiomes, Allocator.Temp))
            {
                for (int z = 0, i = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++, i++)
                    samples[i] = SampleAt(nodes, new float2(-worldSize * 0.5f + x * step, -worldSize * 0.5f + z * step),
                        maxTerrainHeight, biomes);
            }

            return samples;
        }

        // One picture of samples from SampleGrid. The caller owns the texture.
        public static Texture2D Render(Sample[] samples, int resolution, float worldSize, float maxTerrainHeight,
            Mode mode, Color[] palette = null)
        {
            palette ??= BiomePalette;
            float cell = worldSize / (resolution - 1);
            float maxHeight = 0.0f;
            for (int i = 0; i < samples.Length; i++) maxHeight = Mathf.Max(maxHeight, samples[i].height);

            Color32[] pixels = new Color32[samples.Length];
            for (int z = 0, i = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++, i++)
            {
                Sample sample = samples[i];
                Color color;
                switch (mode)
                {
                    case Mode.Height:
                        color = Color.white * Mathf.Sqrt(maxHeight > 0.0f ? Mathf.Clamp01(sample.height / maxHeight) : 0.0f);
                        break;
                    case Mode.Temperature:
                        color = Ramp(Cold, Mild, Hot, sample.climate.y);
                        break;
                    case Mode.Humidity:
                        color = Ramp(Dry, Mild, Wet, sample.climate.x);
                        break;
                    default:
                        color = palette[0] * sample.weights.x + palette[1] * sample.weights.y + palette[2] * sample.weights.z;
                        break;
                }

                // Hillshade from the neighbouring samples, so ranges and valleys read as relief.
                if (mode != Mode.Height)
                {
                    int east = Mathf.Min(x + 1, resolution - 1), west = Mathf.Max(x - 1, 0);
                    int north = Mathf.Min(z + 1, resolution - 1), south = Mathf.Max(z - 1, 0);
                    float dx = (samples[z * resolution + east].height - samples[z * resolution + west].height) *
                        maxTerrainHeight / ((east - west) * cell);
                    float dz = (samples[north * resolution + x].height - samples[south * resolution + x].height) *
                        maxTerrainHeight / ((north - south) * cell);
                    color *= Hillshade(math.normalize(new float3(-dx, 1.0f, -dz)));
                }

                pixels[i] = ToColor32(color);
            }

            return CreateTexture(pixels, new Vector2Int(resolution, resolution));
        }

        // The finished terrain, erosion included, rendered through the same shader function the terrain
        // uses. It shows the definitions that were last generated, not unsaved edits. The caller owns the texture.
        public static Texture2D RenderEroded(NoiseSettingsData data, int seedRoot, float worldSize, int resolution,
            Color[] palette = null)
        {
            palette ??= BiomePalette;
            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(SamplingComputePath(data));
            if (compute == null || !SystemInfo.supportsComputeShaders) return null;

            int count = resolution * resolution;
            float step = worldSize / (resolution - 1);
            Vector2[] positions = new Vector2[count];
            for (int z = 0, i = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++, i++)
                positions[i] = new Vector2(-worldSize * 0.5f + x * step, -worldSize * 0.5f + z * step);

            ComputeBuffer positionsBuffer = null, terrainBuffer = null, weightsBuffer = null;
            try
            {
                Vector4[] terrain = new Vector4[count];
                float[] weights = new float[count * TerrainNodes.maxBiomes];
                positionsBuffer = new ComputeBuffer(count, sizeof(float) * 2);
                terrainBuffer = new ComputeBuffer(count, sizeof(float) * 4);
                weightsBuffer = new ComputeBuffer(weights.Length, sizeof(float));
                positionsBuffer.SetData(positions);

                int kernel = compute.FindKernel("SampleTerrain");
                compute.SetBuffer(kernel, "validation_positions", positionsBuffer);
                compute.SetBuffer(kernel, "validation_terrain", terrainBuffer);
                compute.SetBuffer(kernel, "biome_weights_buffer", weightsBuffer);
                compute.SetInt("validation_count", count);
                compute.SetInt("rowLength", count);
                compute.SetFloat("validation_texel", ResolveTexel());
                compute.SetFloat("maxTerrainHeight", ResolveMaxTerrainHeight(data));
                SeedSet.FromRoot(seedRoot).Apply(compute);
                compute.Dispatch(kernel, (count + 63) / 64, 1, 1);
                terrainBuffer.GetData(terrain);
                weightsBuffer.GetData(weights);

                Color32[] pixels = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    int offset = i * TerrainNodes.maxBiomes;
                    // Shader buffer order is biome ID: Mountain, Plains, Desert.
                    Color color = palette[0] * weights[offset] + palette[1] * weights[offset + 2] + palette[2] * weights[offset + 1];
                    float nx = terrain[i].x, nz = terrain[i].y;
                    float3 normal = new float3(nx, Mathf.Sqrt(Mathf.Clamp01(1.0f - nx * nx - nz * nz)), nz);
                    pixels[i] = ToColor32(color * Hillshade(normal));
                }

                return CreateTexture(pixels, new Vector2Int(resolution, resolution));
            }
            finally
            {
                positionsBuffer?.Release();
                terrainBuffer?.Release();
                weightsBuffer?.Release();
            }
        }

        private static float Hillshade(float3 normal)
        {
            return Mathf.Lerp(0.42f, 1.08f, Mathf.Clamp01(math.dot(normal, LightDirection)));
        }

        // low at -1, middle at 0, high at +1.
        private static Color Ramp(Color low, Color middle, Color high, float value)
        {
            return value < 0.0f ? Color.Lerp(middle, low, -value) : Color.Lerp(middle, high, value);
        }

        private static Color32 ToColor32(Color color)
        {
            return new Color32((byte)(Mathf.Clamp01(color.r) * 255.0f), (byte)(Mathf.Clamp01(color.g) * 255.0f),
                (byte)(Mathf.Clamp01(color.b) * 255.0f), 255);
        }
    }
}
