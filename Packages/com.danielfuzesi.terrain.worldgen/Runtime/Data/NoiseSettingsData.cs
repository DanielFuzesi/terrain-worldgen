using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen
{
    [CreateAssetMenu(fileName = "NoiseSettingsData", menuName = "Terrain/Noise Settings Data")]
    public class NoiseSettingsData : ScriptableObject
    {
        // NoiseSettings.landformInfluence has one component per landform.
        public const int MaxLandforms = 4;
        // Landform i is seeded with the landform seed + i * this, so adding a landform needs no new seed.
        public const int LandformSeedStep = 7919;

        public List<NamedNoiseSettings> globalNoiseLayers = new();
        // World-space terrain shapes (ranges, hills, dunes...). Placed by the Elevation layer, scaled by biomes.
        public List<NamedNoiseSettings> landformNoiseLayers = new();
        public List<NamedNoiseSettings> biomeNoiseLayers = new();

        // Biome layer that fills every climate point the other biomes do not override.
        public string defaultBiome = "Plains";

        // Height in metres added under every landform, scaled by the global elevation layer. 0 disables it.
        public float baseHeightAmplitude;

        // ---- Climate: the base climate is the noise layers, the terrain then changes it ----
        // Size of the north-south temperature wave added to the Temperature layer, in climate units. 0 disables it.
        public float latitudeStrength;
        // Metres from one warm band to the next.
        public float latitudePeriod = 200000.0f;
        // Temperature lost per 1000 m of terrain height, in climate units.
        public float temperatureLapsePerKm;
        // Humidity lost per unit of temperature: warm air dries out, cold air stays moist.
        public float evaporation;
        // Direction the wind blows towards, in degrees from +X.
        public float windDirection;
        // How far upwind, in metres, the terrain is compared with the terrain here.
        public float rainDistance = 3000.0f;
        // Humidity gained per km the ground rises along the wind (windward slopes).
        public float windwardStrength;
        // Humidity lost per km the ground drops below the terrain upwind (lee sides).
        public float rainShadowStrength;

        // ---- Erosion: the parameters of the Shadertoy filter, at its defaults ----
        // Metres. The most important one: about the width of a mountain divided by five to ten.
        public float erosionScale = 500.0f;
        // 1 gives smooth peaks and ridges, 0.5 sharper ones.
        public float erosionSlopePower = 0.6f;
        // Cell size relative to the scale: smaller is grainier, larger gives longer unbroken gullies.
        public float erosionCellScale = 1.0f;
        // -1 only lowers the terrain, 1 only raises it.
        public float erosionHeightOffset = -0.5f;
        public int erosionOctaves = 5;
        public float erosionGain = 0.5f;
        public float erosionLacunarity = 2.0f;

        // Folder the Terrain Noise Editor writes the generated shader files into. A path that starts with
        // "Assets/" is a project path; any other value is relative to the folder that holds this asset.
        public string generatedFolder = "Generated";

        // Index of the default biome in biomeNoiseLayers; falls back to the first layer when the name is stale.
        public int GetDefaultBiomeLayerIndex()
        {
            int index = biomeNoiseLayers.FindIndex(x => string.Equals(x.name, defaultBiome, System.StringComparison.OrdinalIgnoreCase));
            return Mathf.Max(index, 0);
        }

        public Vector2 WindVector()
        {
            float radians = windDirection * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }

        // Radians per metre of the north-south temperature wave.
        public float LatitudeFrequency()
        {
            return 2.0f * Mathf.PI / Mathf.Max(1.0f, latitudePeriod);
        }

        // The optional climate layer whose domain warp bends every other layer. False when it is absent.
        public bool TryGetSharedWarp(out NoiseSettings settings)
        {
            NamedNoiseSettings warp = globalNoiseLayers.Find(x => string.Equals(x.name, SharedWarpLayer, System.StringComparison.OrdinalIgnoreCase));
            settings = warp.settings;
            return warp.name != null;
        }

        public const string SharedWarpLayer = "Warp";
    }
}
