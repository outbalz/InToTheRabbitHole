Shader "MerlinsCave/ChasmMist"
{
    Properties
    {
        _Shade ("Shadow", Color) = (.60,.69,.76,1)
        _Glint ("Light", Color) = (.95,.97,.98,1)
        _Opacity ("Opacity", Range(0,1)) = 1
        _HeightBlend ("Depth falloff", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 worldXZ : TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
            float4 _Shade, _Glint;
            float _Opacity, _HeightBlend;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.worldXZ = world.xz;
                return output;
            }
            float hash(float2 p)
            {
                return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);
            }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                    lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            half4 frag(Varyings input) : SV_Target
            {
                float2 p=input.worldXZ*float2(.034,.064)+_Time.y*float2(.006,-.003);
                p+=1.4*float2(noise(p*.6),noise(p*.61+17));
                float n=.55*noise(p)+.28*noise(p*2.1)+.12*noise(p*4.7)+.05*noise(p*9.8);
                return half4(lerp(_Shade.rgb,_Glint.rgb,smoothstep(.16,.78,n)), _Opacity * lerp(1.0,smoothstep(.12,.84,n),_HeightBlend));
            }
            ENDHLSL
        }
    }
}


