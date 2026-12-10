#ifndef TERRAIN_NOISE_SAMPLING_INCLUDED
#define TERRAIN_NOISE_SAMPLING_INCLUDED

// Kernels SampleTerrainBiomes and SampleTerrain. Include from a compute shader that declares both
// kernels and includes the generated TerrainNoiseDefinitions.cginc first.
#include "../Noise/NoiseExtensions.cginc"

StructuredBuffer<float2> validation_positions;
RWStructuredBuffer<float> validation_heights;
// Final climate per sample: humidity, temperature, elevation
RWStructuredBuffer<float4> validation_climate;
// xy: normal.xz, z: final temperature, w: normalized final height, exactly as the runtime kernel stores them
RWStructuredBuffer<float4> validation_terrain;
uint validation_count;
float validation_texel;

// The base sample before erosion, which the CPU mirror reproduces.
[numthreads(64, 1, 1)]
void SampleTerrainBiomes(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= validation_count)
        return;

    biome_settings biomes[MAX_BIOMES];
    landform_settings landforms[MAX_LANDFORMS];
    get_biome_settings(biomes);
    get_landform_settings(landforms);

    float weights[MAX_BIOMES];
    float3 climate;
    validation_heights[id.x] = sample_base(validation_positions[id.x], biomes, landforms, weights, climate);
    validation_climate[id.x] = float4(climate, 0.0f);
    store_biome_weights(weights, 0, uint2(id.x, 0));
}

// The finished terrain, erosion included. Also renders the Terrain Noise Editor's eroded preview.
[numthreads(64, 1, 1)]
void SampleTerrain(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= validation_count)
        return;

    float weights[MAX_BIOMES];
    float erosionMask;
    float baseWorldHeight;
    validation_terrain[id.x] = get_terrain_sample(validation_positions[id.x], validation_texel, weights, erosionMask, baseWorldHeight);
    store_biome_weights(weights, 0, uint2(id.x, 0));
}

#endif
