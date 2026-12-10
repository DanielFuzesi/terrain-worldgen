#ifndef TERRAIN_NOISE_VALIDATION_INCLUDED
#define TERRAIN_NOISE_VALIDATION_INCLUDED

// Kernels ValidateBlendHelpers and ValidateTerrainEntryPoints. Include after the generated definitions with
// DEFAULT_BIOME_TYPE set to BIOME_TYPE_PLAINS.
#include "../Noise/NoiseExtensions.cginc"

StructuredBuffer<float4> validation_cases;
StructuredBuffer<float4> validation_heights;
StructuredBuffer<float4> validation_ranges;
RWStructuredBuffer<float4> validation_results;
RWStructuredBuffer<float4> entry_results;
uint validation_case_count;

void configure_validation_biomes(uint caseIndex, out biome_settings biomes[MAX_BIOMES])
{
    for (uint i = 0; i < MAX_BIOMES; i++)
    {
        uint rangeIndex = (caseIndex * MAX_BIOMES + i) * 2;
        float4 humidityAndTemperature = validation_ranges[rangeIndex];
        float4 elevationAndFalloff = validation_ranges[rangeIndex + 1];
        // Runtime data is Mountain, Desert, Plains; shader biome IDs are
        // Mountain=0, Plains=1, Desert=2 for the material weight buffer.
        biomes[i].biome = BIOME_IDS[i];
        biomes[i].color = 0.0f;
        biomes[i].humidity = humidityAndTemperature.xy;
        biomes[i].temperature = humidityAndTemperature.zw;
        biomes[i].elevation = elevationAndFalloff.xy;
        biomes[i].falloff = elevationAndFalloff.z;
        biomes[i].erosion_strength = 0.0f;
        // Each biome slot shows only the landform with its own index, so the landform blend
        // reduces to a height per biome.
        for (uint f = 0; f < MAX_LANDFORMS; f++)
        {
            biomes[i].influence[f] = f == i ? 1.0f : 0.0f;
        }
    }
}

[numthreads(1, 1, 1)]
void ValidateBlendHelpers(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= validation_case_count)
        return;

    float3 climate = validation_cases[id.x].xyz;
    float4 heights = validation_heights[id.x];
    biome_settings biomes[MAX_BIOMES];
    float weights[MAX_BIOMES];
    float landformHeights[MAX_LANDFORMS];
    configure_validation_biomes(id.x, biomes);
    for (uint f = 0; f < MAX_LANDFORMS; f++)
    {
        landformHeights[f] = heights[min(f, 3)];
    }
    calculate_normalized_biome_weights(climate, biomes, weights);

    validation_results[id.x] = float4(
        weights[0], weights[1], weights[2], blend_landform_heights(weights, biomes, landformHeights));
}

// The production sample at one world position, with the asset's biomes and landforms.
[numthreads(1, 1, 1)]
void ValidateTerrainEntryPoints(uint3 id : SV_DispatchThreadID)
{
    float2 worldPosition = validation_cases[0].xy;
    biome_settings biomes[MAX_BIOMES];
    landform_settings landforms[MAX_LANDFORMS];
    get_biome_settings(biomes);
    get_landform_settings(landforms);

    float weights[MAX_BIOMES];
    float3 climate;
    float height = sample_base(worldPosition, biomes, landforms, weights, climate);
    store_biome_weights(weights, 0, uint2(0, 0));

    entry_results[0] = float4(height, climate);
    entry_results[1] = float4(weights[0], weights[1], weights[2],
                              weights[0] + weights[1] + weights[2]);
}

#endif
