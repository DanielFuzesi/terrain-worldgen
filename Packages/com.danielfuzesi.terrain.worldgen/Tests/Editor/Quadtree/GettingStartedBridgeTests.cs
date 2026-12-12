using System.Reflection;
using DanielFuzesi.Terrain.Worldgen.Editor;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace DanielFuzesi.Terrain.Worldgen.Tests
{
    public class GettingStartedBridgeTests
    {
        [Test]
        public void BridgeButtonAndSetupNamesExist()
        {
            VisualElement view = WorldgenGettingStartedWindow.CreateView();
            Assert.IsNotNull(view.Q<Button>("open-bridge"));
            Assert.IsNotNull(typeof(WorldgenGettingStartedWindow).GetMethod("OpenQuadtreeBridgeScene", BindingFlags.Public | BindingFlags.Static));
            Assert.IsNotNull(typeof(QuadtreeWorldgenSource).GetField("heightsCompute", BindingFlags.NonPublic | BindingFlags.Instance));
        }
    }
}
