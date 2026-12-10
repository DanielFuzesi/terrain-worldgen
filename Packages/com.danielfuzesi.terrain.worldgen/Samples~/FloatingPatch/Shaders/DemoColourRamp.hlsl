#ifndef TERRAIN_STAGING_COLOUR_RAMP_INCLUDED
#define TERRAIN_STAGING_COLOUR_RAMP_INCLUDED

// Values come from TerrainStagingProfile through StagingRig (global shader properties). See STAGING.md.
float4 _StagingLowColour;
float4 _StagingHighColour;
float4 _StagingRockColour;
float4 _StagingSnowColour;
float4 _StagingSideColour;
float4 _StagingRampHeights;   // low, high, snow start, snow full (metres)
float4 _StagingRampSlopes;    // rock start, rock full, snow steep, snow flat (normal Y)
float4 _StagingShade;         // x shade at N.L = 0, y shade at N.L = 1

// normalWS: a large-scale normal (slope measured over about 250 m), not the per-texel normal.
float3 staging_ramp_albedo(float heightMetres, float3 normalWS)
{
    float3 c = lerp(_StagingLowColour.rgb, _StagingHighColour.rgb, smoothstep(_StagingRampHeights.x, _StagingRampHeights.y, heightMetres));
    c = lerp(c, _StagingRockColour.rgb, smoothstep(_StagingRampSlopes.x, _StagingRampSlopes.y, normalWS.y));
    float snow = smoothstep(_StagingRampHeights.z, _StagingRampHeights.w, heightMetres)
               * smoothstep(_StagingRampSlopes.z, _StagingRampSlopes.w, normalWS.y);
    return lerp(c, _StagingSnowColour.rgb, snow);
}

float3 staging_shade(float3 albedo, float3 normalWS, float3 lightDirectionWS, float3 lightColour)
{
    return albedo * lightColour * lerp(_StagingShade.x, _StagingShade.y, saturate(dot(normalWS, lightDirectionWS)));
}

#endif
