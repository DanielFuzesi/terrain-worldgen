#ifndef TERRAIN_NODES_INCLUDED
#define TERRAIN_NODES_INCLUDED

#ifndef TERRAIN_NOISE_DEF_INCLUDED
#error "Include the generated TerrainNoiseDefinitions.cginc first"
#endif

#ifndef FASTNOISELITE_INCLUDED
#include "FastNoiseLite.hlsl"
#endif

#ifndef UTILITY_EXTENSIONS_INCLUDED
#include "../Common/UtilityExtensions.cginc"
#endif

// Buffer containing biome weights for different biomes per vertex
RWStructuredBuffer<float> biome_weights_buffer; // tessellated row * tessellated row * max_biomes
float maxTerrainHeight;
uint rowLength; // Number of vertices per row in the tessellated grid

// Runtime biome order (Mountain, Desert, Plains) to biome ID, which indexes the material's weight buffer.
static const uint BIOME_IDS[MAX_BIOMES] = { BIOME_TYPE_MOUNTAIN, BIOME_TYPE_DESERT, BIOME_TYPE_PLAINS };

// ==================== GLOBAL CLIMATE NODES ====================

float get_global_noise(global_settings settings, float2 worldP) {
    if (settings.hasWarp) fnlDomainWarp2D(settings.warp, worldP.x, worldP.y);

    float noise = fnlGetNoise2D(settings.state, worldP.x, worldP.y);
    noise = clamp(noise, settings.avg_noise.x, settings.avg_noise.y);
    noise = scale_range(settings.avg_noise, noise);

    return noise;
}

// Get the humidity of a point in the world
float humidity_node(float2 worldP) {
    HUMIDITY_SETTINGS(humiditySettings)
    return get_global_noise(humiditySettings, worldP);
}

// Get the temperature of a point in the world
float temperature_node(float2 worldP) {
    TEMPERATURE_SETTINGS(temperatureSettings)
    return get_global_noise(temperatureSettings, worldP);
}

// Get the elevation of a point in the world
float elevation_node(float2 worldP) {
    ELEVATION_SETTINGS(elevationSettings)
    return get_global_noise(elevationSettings, worldP);
}

// One warp shared by every layer, so ranges, hills, dunes and climate bend together.
// Only the Warp layer's domain warp is used; without that layer positions pass through.
float2 shared_warp(float2 worldP) {
#ifdef HAS_WARP_LAYER
    WARP_SETTINGS(warpSettings)
    if (warpSettings.hasWarp) fnlDomainWarp2D(warpSettings.warp, worldP.x, worldP.y);
#endif
    return worldP;
}

// ==================== END GLOBAL CLIMATE NODES ====================

// ==================== SETTINGS ====================

// Biome settings in runtime order: Mountain, Desert, Plains.
void get_biome_settings(out biome_settings biomes[MAX_BIOMES]) {
    MOUNTAIN_SETTINGS(mountainSettings)
    DESERT_SETTINGS(desertSettings)
    PLAINS_SETTINGS(plainsSettings)
    biomes[0] = mountainSettings;
    biomes[1] = desertSettings;
    biomes[2] = plainsSettings;
}

// Landform settings in the order of the asset's landform list.
void get_landform_settings(out landform_settings landforms[MAX_LANDFORMS]) {
    LANDFORM_SETTINGS_ALL(landforms)
}

// ==================== END SETTINGS ====================

// ==================== BIOME WEIGHTS ====================

float quintic_smootherstep(float value)
{
    value = saturate(value);
    if (value > 0.5f) {
        float inverseValue = 1.0f - value;
        float inverseSmoothed = inverseValue * inverseValue * inverseValue *
                                (inverseValue * (inverseValue * 6.0f - 15.0f) + 10.0f);
        return saturate(1.0f - inverseSmoothed);
    }

    return saturate(value * value * value * (value * (value * 6.0f - 15.0f) + 10.0f));
}

float calculate_biome_override_axis_weight(float2 range, float value, float falloff)
{
    float lowerBound = min(range.x, range.y);
    float upperBound = max(range.x, range.y);
    if (value >= lowerBound && value <= upperBound)
        return 1.0f;

    if (falloff <= 0.0f)
        return 0.0f;

    float transition = value < lowerBound
        ? (value - lowerBound + falloff) / falloff
        : (upperBound + falloff - value) / falloff;
    return quintic_smootherstep(transition);
}

float calculate_biome_override_weight(float3 climate, biome_settings settings)
{
    return calculate_biome_override_axis_weight(settings.humidity, climate.x, settings.falloff) *
           calculate_biome_override_axis_weight(settings.temperature, climate.y, settings.falloff) *
           calculate_biome_override_axis_weight(settings.elevation, climate.z, settings.falloff);
}

void calculate_normalized_biome_weights(float3 climate, biome_settings biomes[MAX_BIOMES],
                                        out float weights[MAX_BIOMES])
{
    int defaultIndex = -1;
    for (uint biomeIndex = 0; biomeIndex < MAX_BIOMES; biomeIndex++) {
        if (biomes[biomeIndex].biome == DEFAULT_BIOME_TYPE) {
            // The default biome is the residual; its own configured climate range is ignored.
            weights[biomeIndex] = 0.0f;
            defaultIndex = (int)biomeIndex;
        }
        else {
            weights[biomeIndex] = calculate_biome_override_weight(climate, biomes[biomeIndex]);
        }
    }

    if (defaultIndex >= 0) {
        float defaultWeight = 1.0f;
        for (uint overrideIndex = 0; overrideIndex < MAX_BIOMES; overrideIndex++) {
            if ((int)overrideIndex != defaultIndex)
                defaultWeight *= 1.0f - weights[overrideIndex];
        }
        weights[defaultIndex] = defaultWeight;
    }

    float totalWeight = 0.0f;
    for (uint totalIndex = 0; totalIndex < MAX_BIOMES; totalIndex++) {
        totalWeight += weights[totalIndex];
    }

    if (totalWeight <= 0.0f) {
        // No default entry exists and every override mask is zero.
        for (uint clearIndex = 0; clearIndex < MAX_BIOMES; clearIndex++) {
            weights[clearIndex] = 0.0f;
        }
        return;
    }

    for (uint normalizeIndex = 0; normalizeIndex < MAX_BIOMES; normalizeIndex++) {
        weights[normalizeIndex] /= totalWeight;
    }
}

// Store one vertex's weights in the material buffer, which is indexed by biome ID.
void store_biome_weights(float weights[MAX_BIOMES], uint chunk_id, uint2 index)
{
    uint firstIndex = get_first_biome_buffer_index(index, chunk_id, rowLength, MAX_BIOMES);
    for (uint i = 0; i < MAX_BIOMES; i++) {
        biome_weights_buffer[firstIndex + BIOME_IDS[i]] = weights[i];
    }
}

// ==================== END BIOME WEIGHTS ====================

// ==================== GEOLOGY ====================

// Broad normalized height under every landform: lowlands at elevation -1, highlands at +1.
float base_height_node(float elevation)
{
    float base = saturate(elevation * 0.5f + 0.5f) * BASE_HEIGHT_AMPLITUDE;
    return maxTerrainHeight != 0.0f ? base / maxTerrainHeight : 0.0f;
}

// How much of a landform exists at this elevation: 1 inside its range, fading out over its falloff.
float landform_gate(landform_settings settings, float elevation)
{
    return calculate_biome_override_axis_weight(settings.elevation, elevation, settings.falloff);
}

// Normalized height of one landform's own noise. worldP is already bent by the shared warp;
// the landform's own warp is a secondary, local one.
float get_landform_height(landform_settings settings, float2 worldP)
{
    if (settings.hasWarp) fnlDomainWarp2D(settings.warp, worldP.x, worldP.y);

    float noise = fnlGetNoise2D(settings.state, worldP.x, worldP.y);
    noise = clamp(noise, settings.avg_noise.x, settings.avg_noise.y);
    noise = normalize_range(settings.avg_noise, noise);
    noise *= settings.amplitude;
    noise = maxTerrainHeight != 0.0f ? noise / maxTerrainHeight : 0.0f;

    return noise;
}

// Biomes scale the landforms rather than own them: each landform's strength is its influence
// blended by biome weight, so a range that crosses a biome border stays the same range.
// landformHeights already include each landform's gate.
float blend_landform_heights(float weights[MAX_BIOMES], biome_settings biomes[MAX_BIOMES],
                             float landformHeights[MAX_LANDFORMS])
{
    float blendedHeight = 0.0f;
    for (uint f = 0; f < MAX_LANDFORMS; f++) {
        float influence = 0.0f;
        for (uint b = 0; b < MAX_BIOMES; b++) {
            influence += weights[b] * biomes[b].influence[f];
        }
        blendedHeight += influence * landformHeights[f];
    }

    return blendedHeight;
}

// Height expected at an elevation before any noise is sampled: the base plus every landform
// open there at half its height. Cheap stand-in for the terrain upwind of a point.
float macro_height(float elevation, landform_settings landforms[MAX_LANDFORMS])
{
    float height = base_height_node(elevation);
    if (maxTerrainHeight != 0.0f) {
        for (uint f = 0; f < MAX_LANDFORMS; f++) {
            height += landform_gate(landforms[f], elevation) * landforms[f].amplitude * 0.5f / maxTerrainHeight;
        }
    }

    return height;
}

// ==================== END GEOLOGY ====================

// ==================== CLIMATE ====================

// Smooth max(x, 0). A hard clamp would crease the biome weights and so the height, and erosion
// turns creases into cliffs. Mirrored by TerrainNodes.SmoothPositive.
float smooth_positive(float x)
{
    return 0.5f * (x + sqrt(x * x + 0.0025f));
}

// Final climate (humidity, temperature, elevation) at a warped position.
// The base climate is the noise layers plus the latitude bands. The terrain then changes it:
// high ground is colder, warm air dries out, and rising ground along the wind is wet while
// the lee side of higher ground is dry. geologyHeight is the normalized height before biomes
// modify it, which is what keeps climate -> biome -> terrain free of a cycle.
float3 get_climate(float2 worldP, float elevation, float geologyHeight,
                   landform_settings landforms[MAX_LANDFORMS])
{
    float kilometres = maxTerrainHeight * 0.001f;

    float temperature = temperature_node(worldP);
    if (LATITUDE_STRENGTH != 0.0f) temperature += LATITUDE_STRENGTH * sin(worldP.y * LATITUDE_FREQUENCY);
    temperature = clamp(temperature - TEMPERATURE_LAPSE_PER_KM * geologyHeight * kilometres, -1.0f, 1.0f);

    float humidity = humidity_node(worldP) - EVAPORATION * temperature;
    if (WINDWARD_STRENGTH > 0.0f || RAIN_SHADOW_STRENGTH > 0.0f) {
        float upwind = elevation_node(worldP - WIND_DIRECTION * RAIN_DISTANCE);
        float rise = (macro_height(elevation, landforms) - macro_height(upwind, landforms)) * kilometres;
        humidity += WINDWARD_STRENGTH * smooth_positive(rise) - RAIN_SHADOW_STRENGTH * smooth_positive(-rise);
    }

    return float3(clamp(humidity, -1.0f, 1.0f), temperature, elevation);
}

// ==================== END CLIMATE ====================

#endif
