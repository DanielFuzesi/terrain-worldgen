using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static DanielFuzesi.Terrain.Worldgen.FastNoiseLite;

namespace DanielFuzesi.Terrain.Worldgen
{
    [System.Serializable]
    public struct NoiseSettings
    {
        // Note: one struct for all three layer kinds (climate, landform, biome); biomes carry noise
        // fields they no longer read. Split it when those dead fields get in the way.
        public bool isGlobal; // true if this is a global (climate) noise layer
        public bool isLandform; // true if this is a landform layer; neither flag set means a biome

        // Biome paramaters
        public Color color; // default white
        public Vector2 temperature; // min -1.0, max 1.0
        public Vector2 humidity; // min -1.0, max 1.0
        public Vector2 elevation; // min -1.0, max 1.0. For a landform: the elevations at which it exists
        public float blendFalloff; // default 0.1, width of the blend shoulder outside the climate ranges
        public float erosionStrength; // default 0 (off), gully depth relative to the world's erosion scale
        // How strongly each landform shows in this biome, indexed like the asset's landform list.
        // Note: 4 landforms max (float4 keeps this struct unmanaged for NativeArray); use a fixed buffer if more are needed.
        public float4 landformInfluence;

        // General settings
        public bool useAmplitude; // default true
        public float layerAmplitude; // default 1.0
        public float2 averageNoiseValueMinMax; // default -1.0, 1.0
        public NoiseType noiseType; // default opensimplex2
        public RotationType3D rotationType3D; // default none
        public float frequency; // default 0.01

        // Fractal settings
        public NoiseFractalType fractalType; // default none
        public int octaves; // default 3
        public float lacunarity; // default 2.0
        public float gain; // default 0.5
        public float weightedStrength; // 0.0
        public float pingPongStrength; // default 2.0

        // Cellular settings
        public CellularDistanceFunction cellularDistanceFunction; // default euclideanSQ
        public CellularReturnType cellularReturnType; // default distance type
        public float cellularJitterMod; // defualt 1.0

        // Domain warp settings
        public DomainWarpType domainWarpType; // default opensimplex2
        public RotationType3D domainRotationType3D; // default none
        public float domainWarpAmp; //default 1.0
        public float domainWarpFrequency; // default 0.01

        // Domain warp fractal settings
        public DomainFractalType domainWarpFractalType; // default none
        public int domainWarpOctaves; // default 3
        public float domainWarpLacunarity; // default 2.0
        public float domainWarpGain; // default 0.5

    }

    [System.Serializable]
    public struct NamedNoiseSettings
    {
        public string name;
        public NoiseSettings settings;
    }

    public enum DomainFractalType
    {
        None = FractalType.None,
        DomainWarpProgressive = FractalType.DomainWarpProgressive,
        DomainWarpIndependent = FractalType.DomainWarpIndependent
    }

    public enum NoiseFractalType
    {
        None = FractalType.None,
        FBm = FractalType.FBm,
        Ridged = FractalType.Ridged,
        PingPong = FractalType.PingPong
    }
}
