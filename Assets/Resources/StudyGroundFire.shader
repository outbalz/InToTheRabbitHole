Shader "Expedition/Ground Fire"
{
    Properties
    {
        [MainTexture] _BaseMap ("MediumFlame01 (10 x 10)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.uv = uv;
                output.color = color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Feather the flat bottom of each flame and suppress adjacent atlas tiles.
                float2 tile = frac(input.uv * 10.0);
                float2 edge = min(tile, 1.0 - tile);
                half fade = smoothstep(0.015, 0.095, min(edge.x, edge.y)) * smoothstep(0.045, 0.23, tile.y);
                half3 fire = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                return half4(fire * input.color.rgb * 1.85h, input.color.a * fade);
            }
            ENDHLSL
        }
    }
}
