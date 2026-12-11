using UnityEngine;
using UnityEngine.Rendering;

namespace DanielFuzesi.Terrain.Worldgen.Samples
{
    /// <summary>
    /// A square terrain patch generated on the GPU from the generated TerrainNoiseSampling.compute (kernel SampleTerrain),
    /// coloured by biome, with side walls so it reads as a floating slab. The mesh carries the generated normals for
    /// lighting. Regenerates when the seed, size or resolution changes, or when the Terrain Noise Editor asks after Generate.
    /// Feature Blend fades the patch in the shader between the plain geology (0) and the generated terrain (1); nothing
    /// is regenerated.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WorldgenPatchDemo : MonoBehaviour, IWorldgenHost
    {
        [Tooltip("The demo's generated Generated/TerrainNoiseSampling.compute.")]
        [SerializeField] private ComputeShader samplingCompute;
        [Tooltip("The demo's Shaders/PatchGeology.compute: the plain geology shown at Feature Blend 0. Empty: Feature Blend changes only the colour.")]
        [SerializeField] private ComputeShader geologyCompute;
        [SerializeField] private int seedRoot = 104729;
        [SerializeField][Min(1000)] private float patchSize = 8000f;
        [SerializeField][Range(65, 513)] private int resolution = 257;
        [SerializeField] private float maxTerrainHeight = 3500f;
        [Tooltip("Metres from the lowest sample down to the bottom of the slab.")]
        [SerializeField] private float baseDepth = 450f;
        [SerializeField] private Color mountainColour = new Color32(190, 200, 216, 255);
        [SerializeField] private Color plainsColour = new Color32(184, 216, 168, 255);
        [SerializeField] private Color desertColour = new Color32(238, 216, 170, 255);
        [SerializeField] private Color sideColour = new Color32(204, 209, 214, 255);
        [Tooltip("0: the plain geology (elevation and landforms, before biomes and erosion) in the plain colour. 1: the generated terrain coloured by biome. Applied in the shader; nothing is regenerated.")]
        [SerializeField, Range(0f, 1f)] private float featureBlend = 1f;
        [Tooltip("Colour of the plain geology at Feature Blend 0.")]
        [SerializeField] private Color plainColour = new Color32(184, 216, 168, 255);

        private static readonly int FeatureBlendId = Shader.PropertyToID("_PatchFeatureBlend");

        private bool regenerate = true;
        private int requestedSeed, requestedResolution, request;
        private float requestedSize;
        private ComputeBuffer positionsBuffer, terrainBuffer, weightsBuffer, geologyBuffer;
        private Vector4[] terrain, geology;
        private float[] weights;
        private int pendingReadbacks;
        private bool readbackFailed;
        private Mesh mesh;
        private MaterialPropertyBlock blendBlock;
        private MeshRenderer meshRenderer;
        private float appliedBlend = float.NaN;

        private enum ReadbackKind { Terrain, Weights, Geology }

        public bool IsReady { get; private set; }
        public int SeedRoot => seedRoot;
        public float PatchSize => patchSize;
        public int Resolution => resolution;

        public float MaxTerrainHeight => maxTerrainHeight;
        public float FinestTexel => patchSize / (resolution - 1);
        public void RequestRegenerate() => regenerate = true;

        /// <summary>0 the plain geology, 1 the generated terrain. Applied at once through a property block.</summary>
        public float FeatureBlend
        {
            get => featureBlend;
            set
            {
                featureBlend = Mathf.Clamp01(value);
                ApplyFeatureBlend();
            }
        }

        private void ApplyFeatureBlend()
        {
            if (featureBlend == appliedBlend) return;
            // Allocates only on the first call: the renderer and the block are cached.
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            if (blendBlock == null) blendBlock = new MaterialPropertyBlock();
            blendBlock.SetFloat(FeatureBlendId, featureBlend);
            meshRenderer.SetPropertyBlock(blendBlock);
            appliedBlend = featureBlend;
        }

        [ContextMenu("Regenerate")]
        private void Regenerate() => regenerate = true;

        private void Update()
        {
            ApplyFeatureBlend();
            if (seedRoot != requestedSeed || resolution != requestedResolution || patchSize != requestedSize) regenerate = true;
            if (!regenerate || pendingReadbacks > 0) return;
            regenerate = false;
            Dispatch();
        }

        private void Dispatch()
        {
            if (samplingCompute == null || !SystemInfo.supportsComputeShaders)
            {
                // Log once and stop: Update would otherwise retry, and log, every frame.
                Debug.LogError("The floating patch needs the generated TerrainNoiseSampling.compute and compute shader support.", this);
                enabled = false;
                return;
            }

            requestedSeed = seedRoot;
            requestedResolution = resolution;
            requestedSize = patchSize;
            request++;
            int count = resolution * resolution;
            float step = patchSize / (resolution - 1);
            var positions = new Vector2[count];
            for (int z = 0, i = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++, i++)
                positions[i] = new Vector2(-patchSize * 0.5f + x * step, -patchSize * 0.5f + z * step);

            ReleaseBuffers();
            positionsBuffer = new ComputeBuffer(count, sizeof(float) * 2);
            terrainBuffer = new ComputeBuffer(count, sizeof(float) * 4);
            weightsBuffer = new ComputeBuffer(count * 3, sizeof(float));
            positionsBuffer.SetData(positions);

            int kernel = samplingCompute.FindKernel("SampleTerrain");
            samplingCompute.SetBuffer(kernel, "validation_positions", positionsBuffer);
            samplingCompute.SetBuffer(kernel, "validation_terrain", terrainBuffer);
            samplingCompute.SetBuffer(kernel, "biome_weights_buffer", weightsBuffer);
            samplingCompute.SetInt("validation_count", count);
            samplingCompute.SetInt("rowLength", count);
            samplingCompute.SetFloat("validation_texel", step);
            samplingCompute.SetFloat("maxTerrainHeight", maxTerrainHeight);
            SetSeeds(samplingCompute);
            samplingCompute.Dispatch(kernel, (count + 63) / 64, 1, 1);

            if (geologyCompute != null)
            {
                geologyBuffer = new ComputeBuffer(count, sizeof(float) * 4);
                int geologyKernel = geologyCompute.FindKernel("SampleGeology");
                geologyCompute.SetBuffer(geologyKernel, "geology_positions", positionsBuffer);
                geologyCompute.SetBuffer(geologyKernel, "geology_terrain", geologyBuffer);
                // Declared by the shared include; the kernel does not write it.
                geologyCompute.SetBuffer(geologyKernel, "biome_weights_buffer", weightsBuffer);
                geologyCompute.SetInt("geology_count", count);
                geologyCompute.SetFloat("geology_texel", step);
                geologyCompute.SetFloat("maxTerrainHeight", maxTerrainHeight);
                SetSeeds(geologyCompute);
                geologyCompute.Dispatch(geologyKernel, (count + 63) / 64, 1, 1);
                geology = new Vector4[count];
            }
            else geology = null;

            terrain = new Vector4[count];
            weights = new float[count * 3];
            pendingReadbacks = geologyBuffer != null ? 3 : 2;
            readbackFailed = false;
            int thisRequest = request;
            AsyncGPUReadback.Request(terrainBuffer, r => OnReadback(r, thisRequest, ReadbackKind.Terrain));
            AsyncGPUReadback.Request(weightsBuffer, r => OnReadback(r, thisRequest, ReadbackKind.Weights));
            if (geologyBuffer != null) AsyncGPUReadback.Request(geologyBuffer, r => OnReadback(r, thisRequest, ReadbackKind.Geology));
        }

        private void SetSeeds(ComputeShader shader)
        {
            // Same arithmetic as BiomePreviewRenderer.SeedSet.FromRoot in the editor tools.
            unchecked
            {
                shader.SetInt("HUMIDITY_SEED", seedRoot + 11);
                shader.SetInt("TEMPERATURE_SEED", seedRoot + 29);
                shader.SetInt("ELEVATION_SEED", seedRoot + 47);
                shader.SetInt("WARP_SEED", seedRoot + 59);
                shader.SetInt("LANDFORM_SEED", seedRoot + 71);
            }
        }

        private void OnReadback(AsyncGPUReadbackRequest readback, int forRequest, ReadbackKind kind)
        {
            if (forRequest != request || this == null) return;
            pendingReadbacks--;
            if (readback.hasError)
            {
                readbackFailed = true;
                Debug.LogError("The floating patch readback failed.", this);
            }
            else if (kind == ReadbackKind.Terrain) readback.GetData<Vector4>().CopyTo(terrain);
            else if (kind == ReadbackKind.Weights) readback.GetData<float>().CopyTo(weights);
            else readback.GetData<Vector4>().CopyTo(geology);

            if (pendingReadbacks > 0) return;
            ReleaseBuffers();
            if (!readbackFailed) BuildMesh();
        }

        private void BuildMesh()
        {
            int n = requestedResolution;
            float size = requestedSize;
            float step = size / (n - 1);
            int top = n * n;
            int side = 4 * 2 * n;
            var vertices = new Vector3[top + side];
            var colours = new Color[top + side];
            var normals = new Vector3[top + side];
            // Feature Blend 0: xyz the plain geology normal, w its height in metres; and the plain colour, linear.
            var plainShape = new Vector4[top + side];
            var plainColours = new Vector4[top + side];
            var triangles = new int[(n - 1) * (n - 1) * 6 + 4 * (n - 1) * 6];

            float minHeight = float.PositiveInfinity;
            float minPlain = float.PositiveInfinity, maxPlain = float.NegativeInfinity;
            Color plainLinear = plainColour;
            plainLinear.a = 1f;
            plainLinear = plainLinear.linear;
            for (int z = 0, i = 0; z < n; z++)
            for (int x = 0; x < n; x++, i++)
            {
                Vector4 t = terrain[i];
                float height = t.w * maxTerrainHeight;
                minHeight = Mathf.Min(minHeight, height);
                vertices[i] = new Vector3(-size * 0.5f + x * step, height, -size * 0.5f + z * step);
                // Weights are in biome-ID order: Mountain 0, Plains 1, Desert 2.
                Color c = mountainColour * weights[i * 3] + plainsColour * weights[i * 3 + 1] + desertColour * weights[i * 3 + 2];
                c.a = 1f;
                colours[i] = c.linear;
                normals[i] = new Vector3(t.x, Mathf.Sqrt(Mathf.Max(0f, 1f - t.x * t.x - t.y * t.y)), t.y);

                // Without the geology kernel the base repeats the final shape, so only the colour fades.
                Vector4 g = geology != null ? geology[i] : t;
                float plainHeight = g.w * maxTerrainHeight;
                minPlain = Mathf.Min(minPlain, plainHeight);
                maxPlain = Mathf.Max(maxPlain, plainHeight);
                plainShape[i] = new Vector4(g.x, Mathf.Sqrt(Mathf.Max(0f, 1f - g.x * g.x - g.y * g.y)), g.y, plainHeight);
                plainColours[i] = new Vector4(plainLinear.r, plainLinear.g, plainLinear.b, 1f);
            }

            int tri = 0;
            for (int z = 0; z < n - 1; z++)
            for (int x = 0; x < n - 1; x++)
            {
                int a = z * n + x, b = a + 1, c = a + n, d = c + 1;
                triangles[tri++] = a; triangles[tri++] = c; triangles[tri++] = b;
                triangles[tri++] = b; triangles[tri++] = c; triangles[tri++] = d;
            }

            // Side walls from each edge down to the slab bottom, flat coloured, with their outward face normals. Edges walk
            // so the wall faces outwards.
            float bottom = minHeight - baseDepth;
            Color wall = sideColour;
            wall.a = 1f;
            Color wallLinear = wall.linear;
            float plainBottom = minPlain - baseDepth;
            int v = top;
            tri = AddWall(n, k => k, vertices, colours, normals, triangles, plainShape, plainColours, ref v, tri, bottom, plainBottom, wallLinear, Vector3.back);                         // south (-z)
            tri = AddWall(n, k => k * n + (n - 1), vertices, colours, normals, triangles, plainShape, plainColours, ref v, tri, bottom, plainBottom, wallLinear, Vector3.right);          // east (+x)
            tri = AddWall(n, k => (n - 1) * n + (n - 1 - k), vertices, colours, normals, triangles, plainShape, plainColours, ref v, tri, bottom, plainBottom, wallLinear, Vector3.forward); // north (+z)
            AddWall(n, k => (n - 1 - k) * n, vertices, colours, normals, triangles, plainShape, plainColours, ref v, tri, bottom, plainBottom, wallLinear, Vector3.left);                  // west (-x)

            if (mesh == null)
            {
                mesh = new Mesh { name = "Floating Patch", indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.colors = colours;
            mesh.triangles = triangles;
            mesh.SetNormals(normals);
            mesh.SetUVs(1, plainShape);
            mesh.SetUVs(2, plainColours);
            mesh.RecalculateBounds();
            // The shader can move the vertices to the plain geology: keep it inside the bounds.
            Bounds bounds = mesh.bounds;
            bounds.Encapsulate(new Vector3(bounds.center.x, maxPlain, bounds.center.z));
            bounds.Encapsulate(new Vector3(bounds.center.x, plainBottom, bounds.center.z));
            mesh.bounds = bounds;
            GetComponent<MeshFilter>().sharedMesh = mesh;
            IsReady = true;
        }

        private static int AddWall(int n, System.Func<int, int> edge, Vector3[] vertices, Color[] colours, Vector3[] normals,
            int[] triangles, Vector4[] plainShape, Vector4[] plainColours, ref int v, int tri, float bottom, float plainBottom,
            Color colour, Vector3 normal)
        {
            int start = v;
            var colourVector = new Vector4(colour.r, colour.g, colour.b, colour.a);
            for (int k = 0; k < n; k++)
            {
                int e = edge(k);
                Vector3 p = vertices[e];
                // The walls keep their colour and follow the plain geology, so the slab stays closed at every blend.
                plainShape[v] = new Vector4(normal.x, normal.y, normal.z, plainShape[e].w);
                plainShape[v + 1] = new Vector4(normal.x, normal.y, normal.z, plainBottom);
                plainColours[v] = colourVector;
                plainColours[v + 1] = colourVector;
                vertices[v] = p;
                vertices[v + 1] = new Vector3(p.x, bottom, p.z);
                colours[v] = colour;
                colours[v + 1] = colour;
                normals[v] = normal;
                normals[v + 1] = normal;
                v += 2;
            }
            for (int k = 0; k < n - 1; k++)
            {
                int t0 = start + k * 2, b0 = t0 + 1, t1 = t0 + 2, b1 = t0 + 3;
                triangles[tri++] = t0; triangles[tri++] = t1; triangles[tri++] = b0;
                triangles[tri++] = b0; triangles[tri++] = t1; triangles[tri++] = b1;
            }
            return tri;
        }

        private void ReleaseBuffers()
        {
            positionsBuffer?.Release();
            terrainBuffer?.Release();
            weightsBuffer?.Release();
            geologyBuffer?.Release();
            positionsBuffer = terrainBuffer = weightsBuffer = geologyBuffer = null;
        }

        private void OnDestroy()
        {
            ReleaseBuffers();
            if (mesh != null) Destroy(mesh);
        }
    }
}
