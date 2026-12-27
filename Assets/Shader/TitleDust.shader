Shader "Cave/Title Dust"
{
    Properties
    {
        [HDR] _Tint("Dust in backlight", Color) = (1.6,1.32,.85,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(vertex.xyz);
                o.uv = uv * 2 - 1;
                o.color = color * _Tint;
                o.color.a *= smoothstep(.6,2.2,o.position.w);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = dot(i.uv, i.uv);
                half soft = saturate(1-r);
                return half4(i.color.rgb, i.color.a * soft * soft * (.25 + .75 * exp2(-6*r)));
            }
            ENDHLSL
        }
    }
}
