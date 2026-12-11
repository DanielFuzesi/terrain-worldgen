// Floating patch shader: biome vertex colours as albedo, faded from the plain geology by Feature Blend, lit with the
// shared staging shading and the main light.
Shader "DanielFuzesi/Terrain Worldgen/Patch Vertex Colour"
{
    Properties
    {
        [HideInInspector] _PatchFeatureBlend ("Feature Blend", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "DemoColourRamp.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 plainShape : TEXCOORD1; // plain geology: xyz normal, w height (Feature Blend 0)
                float4 plainColour : TEXCOORD2; // plain colour, linear
            };

            float _PatchFeatureBlend; // per renderer, set by WorldgenPatchDemo

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                half4 colour = input.color;
                // Below 1 the patch moves towards the plain geology; at exactly 1 the inputs pass through unchanged.
                if (_PatchFeatureBlend < 1.0)
                {
                    float t = saturate(_PatchFeatureBlend);
                    positionOS.y = lerp(input.plainShape.w, positionOS.y, t);
                    normalOS = lerp(input.plainShape.xyz, normalOS, t);
                    colour.rgb = lerp((half3)input.plainColour.rgb, colour.rgb, (half)t);
                }
                output.positionCS = TransformObjectToHClip(positionOS);
                // World normal: the patch turns on the turntable, the sun does not.
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                output.color = colour;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                Light l = GetMainLight();
                return half4(staging_shade(input.color.rgb, normalize(input.normalWS), l.direction, l.color), 1);
            }
            ENDHLSL
        }
    }
}
