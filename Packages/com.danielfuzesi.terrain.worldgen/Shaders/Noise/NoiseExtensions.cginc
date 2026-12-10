#ifndef BIOME_NOISE_EXT_INCLUDED
#define BIOME_NOISE_EXT_INCLUDED

#ifndef TERRAIN_NODES_INCLUDED
#include "TerrainNodes.cginc"
#endif

#ifndef TERRAIN_EROSION_INCLUDED
#include "TerrainErosion.cginc"
#endif

// Normalized height before erosion, with the biome weights and the final climate behind it.
// The world defines the terrain and biomes modify it:
//   geology (elevation + landforms) -> geology height -> final climate -> biome weights -> biome modifiers.
// Mirrored on the CPU by TerrainNodes.SampleBase.
float sample_base(float2 worldP, biome_settings biomes[MAX_BIOMES], landform_settings landforms[MAX_LANDFORMS],
                  out float weights[MAX_BIOMES], out float3 climate)
{
    float2 warpedP = shared_warp(worldP);
    float elevation = elevation_node(warpedP);
    float baseHeight = base_height_node(elevation);

    // Landforms are placed by the elevation layer alone, so only the ones present here pay for their noise.
    float landformHeights[MAX_LANDFORMS];
    float geologyHeight = baseHeight;
    [unroll]
    for (uint f = 0; f < MAX_LANDFORMS; f++) {
        landformHeights[f] = 0.0f;
        float gate = landform_gate(landforms[f], elevation);
        [branch]
        if (gate > 0.0f) landformHeights[f] = gate * get_landform_height(landforms[f], warpedP);
        geologyHeight += landformHeights[f];
    }

    climate = get_climate(warpedP, elevation, geologyHeight, landforms);
    calculate_normalized_biome_weights(climate, biomes, weights);

    return saturate(baseHeight + blend_landform_heights(weights, biomes, landformHeights));
}

// Erosion strength is a biome parameter: it is blended by biome weight and the filter runs once.
float blend_erosion_strength(float weights[MAX_BIOMES], biome_settings biomes[MAX_BIOMES])
{
    float strength = 0.0f;
    for (uint b = 0; b < MAX_BIOMES; b++) {
        strength += weights[b] * biomes[b].erosion_strength;
    }

    return strength;
}

// Eroded height in world units, following the Shadertoy Heightmap(): the filter's height change
// plus the offset that makes erosion mostly lower the terrain. heightAndSlope is in world units.
// mask is the filter's height change over its magnitude: -1 at the bottom of a gully, +1 on a ridge.
// Flat ground gets no gullies, so it reads as +1 too; biomes without erosion get 0.
float erode(float2 worldP, float3 heightAndSlope, float strength, float texel, out float mask)
{
    float height = heightAndSlope.x;
    mask = 0.0f;
    // Biomes without erosion skip the filter entirely.
    [branch]
    if (strength > 0.0f) {
        float3 delta = erosion(worldP, heightAndSlope, EROSION_SCALE, strength, EROSION_SLOPE_POWER,
            EROSION_CELL_SCALE, EROSION_OCTAVES, EROSION_GAIN, EROSION_LACUNARITY, LANDFORM_SEED, texel);
        float erosionMagnitude = EROSION_SCALE * strength * erosion_magnitude_sum(EROSION_OCTAVES, EROSION_GAIN);
        height += delta.x + erosionMagnitude * EROSION_HEIGHT_OFFSET;
        mask = delta.x / erosionMagnitude;
    }

    return height;
}

// Packed sample of the finished terrain: xy = normal.xz (y is positive and rebuilt by the reader),
// z = final temperature, w = normalized height. One forward stencil serves both the erosion slope
// and the normal: 6 base and 3 erosion samples, where central differences would need 13 and 5.
// The normal comes from height differences, as in the original shader.
// erosionMask is the centre point's ridge (+1) / gully (-1) map, a by-product of its erosion pass.
// Note: the stencil step is the finest mesh texel, so erosion detail shifts slightly when
// the mesh resolution changes. Give it its own constant if terrain must match across settings.
// baseWorldHeight is the centre point's pre-erosion height in world units.
float4 get_terrain_sample(float2 worldP, float texel, out float weights[MAX_BIOMES], out float erosionMask,
                          out float baseWorldHeight)
{
    // P, +x, +z, +2x, +x+z, +2z in texels. xNext/zNext are the +x and +z neighbours of the first three.
    static const float2 offsets[6] = {
        float2(0, 0), float2(1, 0), float2(0, 1), float2(2, 0), float2(1, 1), float2(0, 2)
    };
    static const uint xNext[3] = { 1, 3, 4 };
    static const uint zNext[3] = { 2, 4, 5 };

    biome_settings biomes[MAX_BIOMES];
    landform_settings landforms[MAX_LANDFORMS];
    get_biome_settings(biomes);
    get_landform_settings(landforms);

    float baseHeight[6];
    float strength[3];

    // The centre sample's weights and temperature are the ones the material uses.
    float3 climate;
    baseHeight[0] = sample_base(worldP, biomes, landforms, weights, climate) * maxTerrainHeight;
    strength[0] = blend_erosion_strength(weights, biomes);
    float temperature = climate.y;

    // No [loop] here: FXC refuses to keep these loops dynamic and has to unroll them.
    float sampledWeights[MAX_BIOMES];
    for (uint e = 1; e < 3; e++) {
        baseHeight[e] = sample_base(worldP + offsets[e] * texel, biomes, landforms, sampledWeights, climate) * maxTerrainHeight;
        strength[e] = blend_erosion_strength(sampledWeights, biomes);
    }
    // The outer three only feed the slopes of the eroded points.
    for (uint i = 3; i < 6; i++) {
        baseHeight[i] = sample_base(worldP + offsets[i] * texel, biomes, landforms, sampledWeights, climate) * maxTerrainHeight;
    }

    float height[3];
    float mask[3];
    [loop]
    for (uint j = 0; j < 3; j++) {
        float2 slope = float2(baseHeight[xNext[j]] - baseHeight[j], baseHeight[zNext[j]] - baseHeight[j]) / texel;
        height[j] = clamp(erode(worldP + offsets[j] * texel, float3(baseHeight[j], slope), strength[j], texel, mask[j]),
            0.0f, maxTerrainHeight);
    }
    erosionMask = mask[0];
    baseWorldHeight = baseHeight[0];

    float3 normal = normalize(float3(height[0] - height[1], texel, height[0] - height[2]));
    return float4(normal.xz, temperature, maxTerrainHeight != 0.0f ? height[0] / maxTerrainHeight : 0.0f);
}

#define SHADOW_STEPS 6

// Tangent of the horizon angle towards the sun: how steeply the terrain rises in that compass
// direction, 0 on open ground. The material compares it with the sun's elevation, so a hill
// shades the ground behind it at any distance up to reach. Both ends are the pre-erosion base
// height: erosion lowers the ground, and comparing eroded with uneroded would shade everything.
// Note: 6 sparse steps miss ridges thinner than the gap between them, and the sun's compass
// direction is baked into the node. Raise SHADOW_STEPS, or rebake incrementally, for time of day.
float get_sun_horizon(float2 worldP, float baseWorldHeight, float2 sunDirection, float reach)
{
    biome_settings biomes[MAX_BIOMES];
    landform_settings landforms[MAX_LANDFORMS];
    get_biome_settings(biomes);
    get_landform_settings(landforms);

    float weights[MAX_BIOMES];
    float3 climate;
    float horizon = 0.0f;
    // Farthest first, each step 0.4 of the last: 6 km down to about 60 m at the default reach.
    float stepDistance = reach;
    for (uint s = 0; s < SHADOW_STEPS; s++) {
        float height = sample_base(worldP + sunDirection * stepDistance, biomes, landforms, weights, climate) * maxTerrainHeight;
        horizon = max(horizon, (height - baseWorldHeight) / stepDistance);
        stepDistance *= 0.4f;
    }

    return horizon;
}

#endif
