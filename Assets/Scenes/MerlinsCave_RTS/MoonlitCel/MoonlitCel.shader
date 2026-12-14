Shader "Cave/Moonlit Cel"
{
    Properties
    {
        _MainTex("Pigment",2D)="white"{}
        _Color("Sunlit pigment",Color)=(1,1,1,1)
        _Shade("Shadow tint",Color)=(.46,.52,.78,1)
        [Toggle] _Crop("Carrot atlas",Float)=0
        _Detail("Texture contrast",Range(0,1))=.5
        _Bias("Texture softness",Range(-1,4))=1.5
        [Toggle]_Seal("Shrine inlay",Float)=0
        _Rim("Edge light",Range(0,1))=.15
        _Glow("Lantern glow",Color)=(0,0,0,1)
        _Cutoff("Cutout",Range(0,1))=0
        _Texture_Scale("Scale",Vector)=(1,1,0,0)
        _Texture_Offset("Offset",Vector)=(0,0,0,0)
        [Enum(UnityEngine.Rendering.CullMode)]_Cull("Cull",Float)=2
        [Toggle]_Ground("Cavern floor",Float)=0
        [Toggle]_Cliff("Basalt",Float)=0
        [HideInInspector]_TerrainHolesTexture("Holes",2D)="white"{}
        [HideInInspector]_Control("Layers",2D)="red"{}
        _Rock("Bedrock",2D)="white"{}
        _RockTint("Bedrock pigment",Color)=(.32,.44,.58,1)
        _SoilTile("Soil tiling",Vector)=(45.333,36.667,0,0)
        _RockTile("Bedrock tiling",Vector)=(34,27.5,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "TerrainCompatible"="True" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_Rock); SAMPLER(sampler_Rock);
        TEXTURE2D(_Control); SAMPLER(sampler_Control);
        TEXTURE2D(_TerrainHolesTexture); SAMPLER(sampler_TerrainHolesTexture);
        CBUFFER_START(UnityPerMaterial)
        float4 _Color, _Shade, _Texture_Scale, _Texture_Offset, _RockTint, _Glow, _SoilTile, _RockTile;
        float _Detail, _Bias, _Rim, _Cutoff, _Ground, _Cliff, _Cull, _Seal, _Crop;
        CBUFFER_END
        struct Attributes {float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0;};
        struct Varyings {float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; float fog:TEXCOORD3;};
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.world=TransformObjectToWorld(v.vertex.xyz);
            o.normal=TransformObjectToWorldNormal(v.normal);
            o.pos=TransformWorldToHClip(o.world);
            o.uv=v.uv*_Texture_Scale.xy+_Texture_Offset.xy;
            o.fog=ComputeFogFactor(o.pos.z);
            return o;
        }
        void Cut(float2 uv)
        {
            if (_Ground>.5) clip(SAMPLE_TEXTURE2D(_TerrainHolesTexture,sampler_TerrainHolesTexture,uv).r-.5);
            if (_Cutoff>0) clip(SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv).a-_Cutoff);
        }
        half4 Depth(Varyings i):SV_Target {Cut(i.uv); return 0;}
        ENDHLSL
        Pass
        {
            Name "Moonlight"
            Tags {"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Paint
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            half4 Paint(Varyings i):SV_Target
            {
                Cut(i.uv);
                float3 n=normalize(i.normal);
                float3 view=GetWorldSpaceNormalizeViewDir(i.world);
                float2 uv=i.uv;
                float3 pigment=_Color.rgb;
                float3 tex=SAMPLE_TEXTURE2D_BIAS(_MainTex,sampler_MainTex,uv,_Bias).rgb;
                if (_Ground>.5)
                {
                    float rock=SAMPLE_TEXTURE2D(_Control,sampler_Control,uv).g;
                    tex=lerp(SAMPLE_TEXTURE2D_BIAS(_MainTex,sampler_MainTex,uv*_SoilTile.xy,_Bias).rgb,
                             SAMPLE_TEXTURE2D_BIAS(_Rock,sampler_Rock,uv*_RockTile.xy,_Bias).rgb,rock);
                    float mineral=SAMPLE_TEXTURE2D_BIAS(_Rock,sampler_Rock,uv*_RockTile.xy*.33,.8).r;
                    rock=saturate(.14+.72*rock+clamp((mineral-.18)*.77,-.12,.12));
                    pigment=lerp(pigment,_RockTint.rgb,rock);
                }
                float value=dot(tex,float3(.28,.57,.15));
                float wash=saturate(sqrt(value)*1.45);
                if (_Ground>.5 || _Cliff>.5)
                {
                    wash=lerp(wash,smoothstep(.07,.52,wash),.55);
                    pigment*=lerp(.86+.18*smoothstep(.28,.33,wash)+.09*smoothstep(.57,.61,wash),.95+.07*smoothstep(.29,.48,wash),_Ground);
                }
                pigment*=lerp(1,.38+.88*wash,_Detail);
                pigment*=lerp(1,clamp((tex+.09)/(value+.09),.45,1.65),_Detail*.62);
                if (_Crop>.5)
                {
                    float leaf=smoothstep(-.025,.02,tex.g-tex.r);
                    pigment=lerp(float3(1,.21,.018),float3(.23,.68,.055),leaf)*(.63+.6*wash);
                }
                Light key=GetMainLight(TransformWorldToShadowCoord(i.world));
                float lambert=dot(n,key.direction);
                float d=lambert+(wash-.5)*.085;
                float w=min(.055,.014+fwidth(d)*.24);
                float visible=smoothstep(.32,.75,key.shadowAttenuation);
                float mid=smoothstep(.04-w,.04+w,d)*visible;
                float sun=smoothstep(.57-w,.57+w,d)*visible;
                float3 bands=lerp(_Shade.rgb,float3(.58,.66,.9),mid);
                bands=lerp(bands,float3(1.12,1.01,.92),sun);
                float2 p=i.world.xz;
                float shaft=sin(p.x*.129+p.y*.076+sin(p.y*.19))*.48+cos(p.y*.16-p.x*.042)*.34;
                float opening=1-smoothstep(4,27,length(p-float2(-3,1)));
                float lightPool=saturate(.34+opening*.6+shaft*.46);
                float3 color=pigment*bands*lerp(float3(.56,.72,1.06),float3(1.12,1.04,1),lightPool);
                if (_Ground>.5)
                {
                    color*=lerp(float3(.93,.98,1.12),float3(1.19,1.045,.95),lightPool);
                }
                float edge=1-saturate(dot(n,view));
                color+=_Rim*smoothstep(.64,.72,edge)*saturate(lambert+.28)*float3(.4,.79,1);
                color+=_Glow.rgb;
                if (_Seal>.5)
                {
                    float r=length(p);
                    float a=atan2(p.y,p.x);
                    float aa=max(.013,fwidth(r)*.7);
                    float border=min(abs(r-2.61),abs(r-5.77));
                    float spoke=abs(sin(a*12))*r/12;
                    float inlay=min(min(abs(r-4.74),abs(r-4.98)),abs(r-1.67));
                    inlay=min(inlay, max(spoke,abs(r-4.86)-.27));
                    float star=abs(max(abs(p.x),abs(p.y))+.55*min(abs(p.x),abs(p.y))-1.19);
                    inlay=min(inlay,star);
                    float gold=1-smoothstep(.027,.027+aa,inlay);
                    color*=.73+.27*smoothstep(.03,.24,border);
                    color=lerp(color,float3(1.25,.73,.22),gold);
                }
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData=(InputData)0;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                    inputData.positionWS=i.world;
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,i.world);
                        color+=pigment*lamp.color*min(lamp.distanceAttenuation,.85)*(.12+.48*saturate(dot(n,lamp.direction)));
                    LIGHT_LOOP_END
                #endif
                float depth=smoothstep(1,17,-i.world.y);
                color=lerp(color,float3(.25,.52,.89),depth*.87);
                color+=_Cliff*float3(.035,.115,.21)*smoothstep(.53,.84,n.y);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode"="DepthOnly"}
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags {"LightMode"="ShadowCaster"}
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment Depth
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            Varyings Cast(Attributes v)
            {
                Varyings o=Vert(v);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 dir=normalize(_LightPosition-o.world);
                #else
                    float3 dir=_LightDirection;
                #endif
                o.pos=TransformWorldToHClip(ApplyShadowBias(o.world,o.normal,dir));
                o.pos=ApplyShadowClamping(o.pos);
                return o;
            }
            ENDHLSL
        }
    }
}
