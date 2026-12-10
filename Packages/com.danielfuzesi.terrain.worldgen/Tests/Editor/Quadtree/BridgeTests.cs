using DanielFuzesi.Terrain.Quadtree;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class BridgeTests
    {
        [Test]
        public void HeightsKernelMatchesLeafContract()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("No compute support.");
            using (var temp = new TempGeneratedFolder(WorldgenTestAssets.LoadFixture()))
            {
                ComputeShader cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(temp.HeightsPath);
                Assert.IsNotNull(cs, "No generated " + temp.HeightsPath);
                Assert.IsTrue(TerrainLeafLayout.IsGenerationKernel(cs, cs.FindKernel("compute_heights"), out string error), error);
            }
        }

        [Test]
        public void SourceRequestsWorldgenChannels()
        {
            var go = new GameObject("Worldgen Source Test");
            try
            {
                QuadtreeWorldgenSource source = go.AddComponent<QuadtreeWorldgenSource>();
                Assert.AreEqual(TerrainLeafChannels.SurfaceMask | TerrainLeafChannels.LayerWeights, source.Channels);
                Assert.AreEqual(3, source.LayerWeightCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SourceReportsManagerValues()
        {
            var go = new GameObject("Worldgen Host Test");
            try
            {
                LinearQuadTreeManager manager = go.AddComponent<LinearQuadTreeManager>();
                QuadtreeWorldgenSource source = go.AddComponent<QuadtreeWorldgenSource>();
                var so = new SerializedObject(manager);
                so.FindProperty("maxTerrainHeight").floatValue = 1234f;
                so.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreEqual(1234f, ((IWorldgenHost)source).MaxTerrainHeight);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
