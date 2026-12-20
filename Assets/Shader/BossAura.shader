Shader "Cave/Boss Aura"
{
    Properties
    {
        _AuraTint("Theme", Color) = (1, .55, .12, 1)
        _Intensity("Glow", Range(0, 2)) = 1
        _Pulse("Pulse", Range(0, .4)) = .09
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Intensity, _Pulse;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _AuraTint)
            UNITY_INSTANCING_BUFFER_END(Props)
            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 coord : TEXCOORD0;
                half3 tint : TEXCOORD1;
            };
            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                float scale = length(TransformObjectToWorldDir(float3(0,1,0), false));
                bool upright = v.uv.x > 1.5;
                float2 uv = v.uv - float2(upright ? 2 : 0, 0);
                o.coord = float3(uv * 2 - 1, upright ? 1 : 0);
                if (upright)
                {
                    // Place the halo behind the model so opaque clothing and faces stay sharp.
                    float3 center = TransformWorldToView(origin + float3(0,.88,0) * scale);
                    center.z -= .36 * scale;
                    center.xy += o.coord.xy * float2(.96,1.26) * scale;
                    o.positionCS = mul(UNITY_MATRIX_P, float4(center,1));
                }
                else
                {
                    o.positionCS = TransformObjectToHClip(v.positionOS);
                }
                half3 theme = UNITY_ACCESS_INSTANCED_PROP(Props, _AuraTint).rgb;
                float pulse = 1 + _Pulse * sin(_Time.y * 2.3 + dot(theme, float3(2,4,6)));
                o.tint = theme * (_Intensity * pulse / max(.4, max(theme.r,max(theme.g,theme.b))));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = length(i.coord.xy);
                float falloff = saturate(1 - r*r);
                float halo = .36 * falloff * falloff * falloff;
                float ground = .46 * falloff * falloff + .2 * (1 - smoothstep(0,.11,abs(r-.56)));
                return half4(i.tint * lerp(ground,halo,i.coord.z),0);
            }
            ENDHLSL
        }
    }
}
