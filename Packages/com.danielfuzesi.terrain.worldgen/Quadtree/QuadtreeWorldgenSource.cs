using DanielFuzesi.Terrain.Quadtree;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DanielFuzesi.Terrain.Worldgen
{
    // Feeds the worldgen height kernel (the generated TerrainHeights.compute) into the quadtree height-source contract.
    public sealed class QuadtreeWorldgenSource : TerrainHeightSource, IWorldgenHost
    {
        [SerializeField] private ComputeShader heightsCompute;
        [Tooltip("How far a hill can cast its shadow, in metres. Each generated vertex looks this far towards the sun for higher ground, so raise it with the terrain's size and height. 0 turns terrain shadows off and saves six height samples per generated vertex. Applied when the terrain is (re)generated.")]
        [SerializeField][Min(0f)] private float shadowReach = 6000f;
        [SerializeField] private bool printBiomeWeights = false;

        private int kernel = -1;
        private TerrainLeafResources leaves;

        public override TerrainLeafChannels Channels => TerrainLeafChannels.SurfaceMask | TerrainLeafChannels.LayerWeights;
        public override int LayerWeightCount => TerrainNodes.maxBiomes;

        public override bool Initialize(TerrainLeafResources leaves)
        {
            if (heightsCompute == null || SeedManager.Instance == null)
            {
                Debug.LogError("Terrain heights require the NoiseCompute shader and a SeedManager.", this);
                return false;
            }
            kernel = heightsCompute.FindKernel("compute_heights");
            if (!TerrainLeafLayout.IsGenerationKernel(heightsCompute, kernel, out string error))
            {
                Debug.LogError(error, this);
                return false;
            }
            Rebind(leaves);
            return true;
        }

        public override void Rebind(TerrainLeafResources leaves)
        {
            this.leaves = leaves;
            leaves.BindGenerationInputs(heightsCompute, kernel);

            // Terrain shadows bake the sun's compass direction into each node; its elevation stays live
            // in the material. A sun straight overhead has no direction and casts no terrain shadow.
            var sun = RenderSettings.sun;
            var toSun = sun != null ? -sun.transform.forward : Vector3.up;
            var sunXZ = new Vector2(toSun.x, toSun.z);
            bool hasDirection = sunXZ.sqrMagnitude > 1e-6f;
            heightsCompute.SetVector("sun_direction_xz", hasDirection ? sunXZ.normalized : Vector2.zero);
            heightsCompute.SetFloat("shadow_reach", hasDirection ? shadowReach : 0f);

            // Seed settings
            heightsCompute.SetInt("TEMPERATURE_SEED", SeedManager.Instance.TemperatureSeed);
            heightsCompute.SetInt("HUMIDITY_SEED", SeedManager.Instance.HumiditySeed);
            heightsCompute.SetInt("ELEVATION_SEED", SeedManager.Instance.ElevationSeed);
            heightsCompute.SetInt("WARP_SEED", SeedManager.Instance.WarpSeed);
            heightsCompute.SetInt("LANDFORM_SEED", SeedManager.Instance.LandformSeed);
        }

        public override void Generate(in TerrainLeafFrame frame)
        {
            frame.BindPerFrame(heightsCompute, kernel);
            heightsCompute.DispatchIndirect(kernel, frame.DispatchArgs);
            if (printBiomeWeights) PrintBiomeWeights();
        }

        private void PrintBiomeWeights()
        {
            AsyncGPUReadback.Request(leaves.LayerWeights, request =>
            {
                if (!request.hasError)
                {
                    NativeArray<float> currentNodes = request.GetData<float>();
                    int size = currentNodes.Length;
                    Debug.Log($"Biome weights buffer size: {size}");

                    int verticesPerChunk = leaves.RowLength * leaves.RowLength;
                    int weightsPerChunk = verticesPerChunk * TerrainNodes.maxBiomes;

                    for (int i = 0; i < (size / TerrainNodes.maxBiomes); i++)
                    {
                        // Calculate which chunk this weight belongs to
                        int globalVertexIndex = i; // This is the vertex index across all chunks
                        int chunkId = globalVertexIndex / verticesPerChunk;
                        int localVertexIndex = globalVertexIndex % verticesPerChunk;

                        // Calculate 2D vertex coordinates within the chunk
                        int vertexX = localVertexIndex % leaves.RowLength;
                        int vertexY = localVertexIndex / leaves.RowLength;

                        Debug.Log($"Chunk: {chunkId}, " +
                                $"Vertex ({vertexX},{vertexY}), " +
                                $"GlobalVertex: {globalVertexIndex}, " +
                                $"Mountain: {currentNodes[i * TerrainNodes.maxBiomes + 0]:F3}, " +
                                $"Plains: {currentNodes[i * TerrainNodes.maxBiomes + 1]:F3}, " +
                                $"Desert: {currentNodes[i * TerrainNodes.maxBiomes + 2]:F3}");
                    }

                    // GetData returns a borrowed view owned by the readback request.
                }
            });

            printBiomeWeights = false; // Only print once per toggle
        }

        // IWorldgenHost: the editor tools read the terrain's height range and finest texel from the quadtree.
        public float MaxTerrainHeight => FindManager() != null ? FindManager().MaxTerrainHeight : 0.0f;
        public float FinestTexel => FindManager() != null ? FindManager().NormalSampleStep : 0.0f;
        public void RequestRegenerate()
        {
            if (LinearQuadTreeManager.Instance != null) LinearQuadTreeManager.Instance.RegenerateTerrain();
        }

        private LinearQuadTreeManager FindManager()
        {
            LinearQuadTreeManager manager = GetComponent<LinearQuadTreeManager>();
            return manager != null ? manager : FindFirstObjectByType<LinearQuadTreeManager>();
        }
    }
}
