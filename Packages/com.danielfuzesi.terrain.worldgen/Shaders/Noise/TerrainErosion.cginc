#ifndef TERRAIN_EROSION_INCLUDED
#define TERRAIN_EROSION_INCLUDED

#ifndef FASTNOISELITE_INCLUDED
#include "FastNoiseLite.hlsl"
#endif

// Port of Rune Skovbo Johansen's "Terrain Erosion Filter" (https://www.shadertoy.com/view/33cXW8),
// itself derived from Fewes' "Terrain Erosion Noise" and Clay John's "Eroded Terrain Noise".
// The two functions follow the original line for line. The only differences:
// - p, scale and heights are in world units (metres) instead of UV space;
// - the cell hash is FastNoiseLite's integer hash, so it takes a seed and keeps its precision
//   far from the origin;
// - a zero slope is guarded (the original relies on GLSL's pow(0, negative));
// - octaves whose cells are smaller than two mesh texels are skipped, as they would only alias.
//
// Copyright 2025 Rune Skovbo Johansen
// Copyright 2023 Fewes
// Copyright 2020 Clay John
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software
// and associated documentation files (the "Software"), to deal in the Software without
// restriction, including without limitation the rights to use, copy, modify, merge, publish,
// distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING
// BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
// DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

#define EROSION_TWO_PI 6.28318530718f

// Produce gullies (height offset and slope/derivatives) orthogonal to the input slope.
// Steeper slopes produce more high frequency gullies. The amplitude is always one.
// The function is a type of noise with strong directionality, produced by blending between
// sine wave stripes contributed by each cell in a Voronoi-like pattern.
float3 gullies(float2 p, float2 slope, int seed)
{
    // A vector orthogonal to the slope, with a proportional magnitude and 2 pi front-loaded.
    float2 sideDir = slope.yx * float2(-1.0f, 1.0f) * EROSION_TWO_PI;

    // Iterate over 4x4 cells, calculating a stripe pattern for each and blending between them.
    float2 pInt = floor(p);
    float2 pFrac = p - pInt;
    float3 heightAndSlope = 0.0f;
    float weightSum = 0.0f;
    [loop]
    for (int i = -1; i <= 2; i++) {
        [loop]
        for (int j = -1; j <= 2; j++) {
            float2 gridOffset = float2(i, j);

            // Random offset for the cell point between -0.5 and 0.5 on each axis.
            int2 primed = ((int2)pInt + int2(i, j)) * int2(PRIME_X, PRIME_Y);
            float2 randomOffset = float2(_fnlValCoord2D(seed, primed.x, primed.y),
                                         _fnlValCoord2D(seed + 1, primed.x, primed.y)) * 0.5f;

            float2 vectorFromCellPoint = pFrac - gridOffset - randomOffset;

            // Bell-shaped weight which is 1 at distance 0 and 0 at distance 1.5, the closest a
            // cell point outside the 4x4 grid can be.
            float sqrDist = dot(vectorFromCellPoint, vectorFromCellPoint);
            float weight = max(0.0f, exp(-sqrDist * 2.0f) - 0.01111f);
            weightSum += weight;

            // A wave along sideDir: the longer sideDir is, the higher its frequency. cos() for the
            // height means peaks, where the slope is zero, "get no erosion".
            float waveSin, waveCos;
            sincos(dot(vectorFromCellPoint, sideDir), waveSin, waveCos);
            heightAndSlope += float3(waveCos, -waveSin * sideDir) * weight;
        }
    }

    return heightAndSlope / weightSum;
}

// Apply an erosion filter inspired by Fractal Brownian Motion type noise.
// Over several iterations, gullies are added as sine wave stripes that run parallel to the
// terrain slope. The gullies modify the slope, causing the next iteration of gullies to branch
// out at an angle to the previous ones. Returns the change in height (x) and slope (yz).
// texel is the finest mesh spacing in the units of p.
float3 erosion(float2 p, float3 heightAndSlope, float scale, float strength, float slopePower,
               float cellScale, int octaves, float gain, float lacunarity, int seed, float texel)
{
    float3 inputHeightAndSlope = heightAndSlope;
    float freq = 1.0f / (scale * cellScale);
    strength *= scale;
    [loop]
    for (int i = 0; i < octaves && freq * texel * 2.0f <= 1.0f; i++) {
        // Adjust the slope given to the gullies function, without influencing the final slope.
        // The calculation is equivalent to raising the length of the slope to slopePower.
        float sqrLen = max(dot(heightAndSlope.yz, heightAndSlope.yz), 1e-12f);
        float2 inputSlope = heightAndSlope.yz * pow(sqrLen, 0.5f * (slopePower - 1.0f));

        // Calculate and add gullies to the height and slope.
        heightAndSlope += gullies(p * freq, inputSlope * cellScale, seed)
            * strength * float3(1.0f, freq, freq);

        // Prepare the next octave.
        strength *= gain;
        freq *= lacunarity;
    }

    return heightAndSlope - inputHeightAndSlope;
}

// Extent of layered noise where the first layer has magnitude 1 and each successive layer is
// multiplied with gain (geometric series).
float erosion_magnitude_sum(int octaves, float gain)
{
    return (1.0f - pow(gain, (float)octaves)) / (1.0f - gain);
}

#endif
