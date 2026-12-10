using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen
{
    public static class WorldgenHosts
    {
        /// <summary>The first IWorldgenHost on an active GameObject in the loaded scenes with MaxTerrainHeight above 0, or null. Allocates; editor and tool use only.</summary>
        public static IWorldgenHost FindInLoadedScenes()
        {
            MonoBehaviour[] behaviours = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID);
            foreach (MonoBehaviour behaviour in behaviours)
                if (behaviour is IWorldgenHost host && host.MaxTerrainHeight > 0.0f) return host;
            return null;
        }
    }
}
