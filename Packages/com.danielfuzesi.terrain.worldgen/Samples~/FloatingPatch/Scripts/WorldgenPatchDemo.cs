using UnityEngine;
using UnityEngine.Rendering;

namespace DanielFuzesi.Terrain.Worldgen.Samples
{
    /// <summary>
    /// A square terrain patch generated on the GPU from the generated TerrainNoiseSampling.compute (kernel SampleTerrain),
    /// coloured by biome, with side walls so it reads as a floating slab. The mesh carries the generated normals for
    /// lighting. Regenerates when the seed, size or resolution changes, or when the Terrain Noise Editor asks after Generate.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WorldgenPatchDemo : MonoBehaviour, IWorldgenHost
    {
        [Tooltip("The demo's generated Generated/TerrainNoiseSampling.compute.")]
        [SerializeField] private ComputeShader samplingCompute;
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

        private bool regenerate = true;
        private int requestedSeed, requestedResolution, request;
        private float requestedSize;
        private ComputeBuffer positionsBuffer, terrainBuffer, weightsBuffer;
        private Vector4[] terrain;
        private float[] weights;
        private int pendingReadbacks;
        private bool readbackFailed;
        private Mesh mesh;

        public bool IsReady { get; private set; }
        public int SeedRoot => seedRoot;
        public float PatchSize => patchSize;
        public int Resolution => resolution;

        public float MaxTerrainHeight => maxTerrainHeight;
        public float FinestTexel => patchSize / (resolution - 1);
        public void RequestRegenerate() => regenerate = true;

        [ContextMenu("Regenerate")]
        private void Regenerate() => regenerate = true;

        private void Update()
        {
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
            // Same arithmetic as BiomePreviewRenderer.SeedSet.FromRoot in the editor tools.
            unchecked
            {
                samplingCompute.SetInt("HUMIDITY_SEED", seedRoot + 11);
                samplingCompute.SetInt("TEMPERATURE_SEED", seedRoot + 29);
                samplingCompute.SetInt("ELEVATION_SEED", seedRoot + 47);
                samplingCompute.SetInt("WARP_SEED", seedRoot + 59);
                samplingCompute.SetInt("LANDFORM_SEED", seedRoot + 71);
            }
            samplingCompute.Dispatch(kernel, (count + 63) / 64, 1, 1);

            terrain = new Vector4[count];
            weights = new float[count * 3];
            pendingReadbacks = 2;
            readbackFailed = false;
            int thisRequest = request;
            AsyncGPUReadback.Request(terrainBuffer, r => OnReadback(r, thisRequest, true));
            AsyncGPUReadback.Request(weightsBuffer, r => OnReadback(r, thisRequest, false));
        }

        private void OnReadback(AsyncGPUReadbackRequest readback, int forRequest, bool isTerrain)
        {
            if (forRequest != request || this == null) return;
            pendingReadbacks--;
            if (readback.hasError)
            {
                readbackFailed = true;
                Debug.LogError("The floating patch readback failed.", this);
            }
            else if (isTerrain) readback.GetData<Vector4>().CopyTo(terrain);
            else readback.GetData<float>().CopyTo(weights);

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
            var triangles = new int[(n - 1) * (n - 1) * 6 + 4 * (n - 1) * 6];

            float minHeight = float.PositiveInfinity;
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
            int v = top;
            tri = AddWall(n, k => k, vertices, colours, normals, triangles, ref v, tri, bottom, wallLinear, Vector3.back);                         // south (-z)
            tri = AddWall(n, k => k * n + (n - 1), vertices, colours, normals, triangles, ref v, tri, bottom, wallLinear, Vector3.right);          // east (+x)
            tri = AddWall(n, k => (n - 1) * n + (n - 1 - k), vertices, colours, normals, triangles, ref v, tri, bottom, wallLinear, Vector3.forward); // north (+z)
            AddWall(n, k => (n - 1 - k) * n, vertices, colours, normals, triangles, ref v, tri, bottom, wallLinear, Vector3.left);                  // west (-x)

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
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            IsReady = true;
        }

        private static int AddWall(int n, System.Func<int, int> edge, Vector3[] vertices, Color[] colours, Vector3[] normals,
            int[] triangles, ref int v, int tri, float bottom, Color colour, Vector3 normal)
        {
            int start = v;
            for (int k = 0; k < n; k++)
            {
                Vector3 p = vertices[edge(k)];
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
            positionsBuffer = terrainBuffer = weightsBuffer = null;
        }

        private void OnDestroy()
        {
            ReleaseBuffers();
            if (mesh != null) Destroy(mesh);
        }
    }
}
