Shader "Cave/Title Cavern Mist"
{
    Properties
    {
        [HDR] _Glow("Mist light", Color) = (1.1,1.18,1.24,1)
        _Density("Density", Range(0,1)) = 0.7
        _Drift("Drift", Range(0,0.1)) = 0.024
        _Focus("Light opening (UV)", Vector) = (.5,.5,0,0)
        _Spread("Light radius (UV)", Vector) = (.21,.36,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Glow;
                float4 _Focus, _Spread;
                float _Density, _Drift;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(positionOS.xyz);
                o.uv = uv;
                return o;
            }
            float Hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031,.1030,.0973));
                a += dot(a,a.yzx + 33.33);
                return frac((a.x + a.y)*a.z);
            }
            float Cloud(float2 p)
            {
                float2 q = floor(p);
                float2 f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(q), Hash(q+float2(1,0)), f.x),
                            lerp(Hash(q+float2(0,1)), Hash(q+1), f.x), f.y);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv*float2(11,8);
                float time = _Time.y*_Drift;
                p += .52*Cloud(p*1.3+time);
                float mist = .5*Cloud(p+time) + .3*Cloud(p*2.3-time) + .2*Cloud(p*5.1+time);
                float2 fade = smoothstep(0,.18,1-abs(i.uv*2-1));
                float2 offset = (i.uv-_Focus.xy)/max(.001,_Spread.xy);
                float halo = exp2(-1.75*dot(offset,offset));
                float shaft = (offset.x-.27*offset.y)/(2.6-offset.y);
                float rays = Cloud(float2(shaft*19,time)) * Cloud(float2(shaft*76,time));
                float alpha = fade.x*fade.y*_Density*halo*(.26 + mist + rays*.40);
                return half4(lerp(half3(.45,.68,1),_Glow.rgb,halo),saturate(alpha));
            }
            ENDHLSL
        }
    }
}
