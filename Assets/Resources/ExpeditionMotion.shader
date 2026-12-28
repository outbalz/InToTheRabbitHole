Shader "Hidden/Expedition/Camera Motion"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4x4 _Reproject;
            float _FocusZ;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 axis = float2(1, UNITY_UV_STARTS_AT_TOP ? -1 : 1);
                float2 p = (uv * 2 - 1) * axis;
                float4 q = mul(_Reproject, float4(p, _FocusZ, 1));
                float2 motion = (q.xy / max(q.w, .01) - p) * axis * .5;
                motion *= min(1, .095 / max(length(motion), .0001));
                half4 sum = 0;
                [unroll]
                for (int i = -8; i <= 8; ++i)
                {
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp,
                        uv + motion * (i / 16.0), 0) * (9 - abs(i));
                }
                return sum / 81;
            }
            ENDHLSL
        }
    }
}
