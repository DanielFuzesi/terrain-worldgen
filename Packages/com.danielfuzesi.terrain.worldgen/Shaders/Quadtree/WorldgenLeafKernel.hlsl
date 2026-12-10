#ifndef WORLDGEN_LEAF_KERNEL_INCLUDED
#define WORLDGEN_LEAF_KERNEL_INCLUDED

// The worldgen height kernel for quadtree leaves. Include from a compute shader that declares
// #pragma kernel compute_heights and includes the generated TerrainNoiseDefinitions.cginc first.
#include "Packages/com.danielfuzesi.terrain.quadtree/Shaders/QuadTree/TerrainLeafGeneration.hlsl"
#include "../Noise/NoiseExtensions.cginc"

RWTexture2DArray<float4> _TexArray;
// r = erosion ridge (+1) / gully (-1) map per vertex, g = tangent of the horizon angle towards
// the sun (get_sun_horizon). Same layout as _TexArray. RGHalf.
RWTexture2DArray<float2> _ErosionMaskArray;
// Compass direction towards the sun (unit XZ) and how far terrain shadows reach in metres; 0 = off.
float2 sun_direction_xz;
float shadow_reach;
uint elements_per_texture;
float normal_sample_step;

// The prologue stays inline instead of calling terrain_leaf_begin: the call compiled to slightly different code,
// which changed one horizon texel in a few leaves. Inline, the kernel matches the pre-split output bit for bit.
[numthreads(8,8,1)]
void compute_heights (uint3 id : SV_DispatchThreadID)
{
    if (id.x > plane_size || id.y > plane_size || id.z >= node_count[1])
        return;

    QuadTreeKey node = write_list[id.z];
    int node_index = node.index;

    if (node_index < 0) return;

    float scale = get_node_scale(node);
    float2 translation = get_node_translation(node, scale);
    float2 node_position = translation + quadtree_position;

    // Check if this exact world position already has generated noise
    if (regenerate == 0 && node.gen > 0 && is_same_ws_pos(node.ws_position, node_position)) {
        return; // Skip if already generated for this position
    }

    float step;
    float2 P = calculate_position(id, scale, node_position, step);

    // Different LODs must sample the same height function over the same world-space
    // footprint, otherwise shared edges acquire a height or lighting seam.
    float weights[MAX_BIOMES];
    float erosionMask;
    float baseWorldHeight;
    float4 terrain = get_terrain_sample(P, max(normal_sample_step, 1e-4f), weights, erosionMask, baseWorldHeight);

    float sunHorizon = 0.0f;
    [branch]
    if (shadow_reach > 0.0f) sunHorizon = get_sun_horizon(P, baseWorldHeight, sun_direction_xz, shadow_reach);

    store_biome_weights(weights, node_index, id.xy);
    _TexArray[int3(id.xy, node_index)] = terrain;
    _ErosionMaskArray[int3(id.xy, node_index)] = float2(erosionMask, sunHorizon);
}

#endif
