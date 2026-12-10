#ifndef UTILITY_EXTENSIONS_INCLUDED
#define UTILITY_EXTENSIONS_INCLUDED

// Bilinear interpolation in XZ plane
float3 bilinear_interpolate_xyz(float3 bl, float3 tl, float3 tr, float3 br, float2 uv) {
    float3 bottom = lerp(bl, br, uv.x);
    float3 top = lerp(tl, tr, uv.x);
    return lerp(top, bottom, uv.y);
}

// Bilinear interpolation in XZ plane
float2 bilinear_interpolate_xz(float2 bl, float2 tl, float2 tr, float2 br, float2 uv) {
    float2 bottom = lerp(bl, br, uv.x);
    float2 top = lerp(tl, tr, uv.x);
    return lerp(top, bottom, uv.y);
}

// Convert 2D vertex + chunk into 1D index
uint get_first_biome_buffer_index(uint2 vertex, uint chunkId, uint rowLength, uint numBiomes)
{
    uint local_fist_biome_index = (vertex.y * rowLength + vertex.x) * numBiomes;
    uint chunk_offset = rowLength * rowLength * numBiomes * chunkId;
    uint chunk_first_biome_index = local_fist_biome_index + chunk_offset;
    return chunk_first_biome_index;
}

// Function to normalize value between 0 and 1
float normalize_range(float2 range, float value) {
    return saturate((value - range.x) / (range.y - range.x)); // Clamps to [0, 1]
}

// Function to scale value between -1 and 1 based on a given range
float scale_range(float2 range, float value) {
    float midpoint = (range.x + range.y) * 0.5f;
    float extent = (range.y - range.x) * 0.5f;
    return (value - midpoint) / extent;
}

#endif
