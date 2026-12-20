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
        [NoScaleOffset]_VillagePaving("Village paving",2D)="white"{}
        [NoScaleOffset]_VillageSoil("Village soil",2D)="white"{}
        [NoScaleOffset]_CavernEdgeDistance("Distance from terrain holes (0-10 m)",2D)="white"{}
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
        TEXTURE2D(_RabbitVillageMask); SAMPLER(sampler_RabbitVillageMask);
        float4 _RabbitVillageMap;
        float _RabbitGroundStyle;
        float _RabbitProgressivePaving;
        float _RabbitYardPaving;
        TEXTURE2D(_VillagePaving);
        TEXTURE2D(_VillageSoil);
        TEXTURE2D(_CavernEdgeDistance);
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
                    bool soil=_RabbitGroundStyle>1.5;
                    float soilWeight=1;
                    if (soil)
                    {
                        float2 p=i.world.xz;
                        float3 broad=SAMPLE_TEXTURE2D(_VillageSoil,sampler_MainTex,float2(p.x+p.y,p.y-p.x)/26).rgb;
                        float3 earth=SAMPLE_TEXTURE2D(_VillageSoil,sampler_MainTex,p/6.5+(broad.rg-.35)*.32).rgb;
                        // Follow the painted bedrock on each island and narrow crossing.
                        float distanceM=SAMPLE_TEXTURE2D(_CavernEdgeDistance,sampler_Control,uv).r*10;
                        float irregularity=clamp((earth.g-broad.g)*8+(mineral-.18)*4,-1.1,1.1);
                        float border=1-smoothstep(2.5,7.5,distanceM+irregularity);
                        soilWeight=1-max(border,.55*smoothstep(.46,.83,rock));
                        float3 basalt=SAMPLE_TEXTURE2D_BIAS(_Rock,sampler_Rock,uv*_RockTile.xy,_Bias).rgb;
                        tex=lerp(tex,basalt,border);
                        pigment=lerp(pigment,_RockTint.rgb,border*.84);
                        // Carry the cavern's mottling through the earth at three scales.
                        float2 mottledUV=float2(p.x*.83-p.y*.56,p.x*.56+p.y*.83)/10.7;
                        float mottling=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,mottledUV+(broad.rg-.28)*1.6).r;
                        float patchTone=clamp((broad.g-.286)*16+(mineral-.042)*2.6+(mottling-.036)*11,-1,1);
                        float flecks=clamp((tex.r-.036)*5+(earth.g-.286)*5,-.23,.23);
                        float3 earthTint=lerp(float3(.242,.197,.19),float3(.365,.284,.247),.5+.5*patchTone);
                        earthTint*=1+flecks*.68;
                        tex=lerp(tex,earth,soilWeight);
                        mineral=lerp(mineral,broad.g,soilWeight);
                        pigment=lerp(pigment,earthTint,soilWeight);
                    }
                    if (_RabbitVillageMap.z > 0)
                    {
                        float2 mapUV=(i.world.xz-_RabbitVillageMap.xy)*_RabbitVillageMap.zw;
                        float grain=saturate((tex.r+mineral)*1.6);
                        float2 drift=(tex.rg-.25)*.55+(mineral-.23)*.75;
                        float4 mask=SAMPLE_TEXTURE2D(_RabbitVillageMask,sampler_RabbitVillageMask,mapUV+drift*_RabbitVillageMap.zw);
                        float yard=smoothstep(.045,.96,mask.r+mask.r*(grain-.5)*.45);
                        float path=smoothstep(.04,.98,mask.g+mask.g*(grain-.5)*.36);
                        float tone=saturate(mask.b/max(mask.r,.15));
                        bool stoneYard=_RabbitGroundStyle>.5 && !soil;
                        bool progressive=_RabbitProgressivePaving>.5;
                        bool paveYard=_RabbitYardPaving>.5;
                        float2 ground=i.world.xz;
                        float grit=1;
                        if (soil)
                        {
                            yard*=soilWeight;
                            path=smoothstep(.045,.91,path)*soilWeight;
                            float trampled=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,ground/4.2).r;
                            grit=clamp(.79+6*trampled,.8,1.2);
                            float3 dirt=pigment*lerp(float3(.69,.64,.59),float3(.93,.86,.78),tone);
                            pigment=lerp(pigment,dirt*grit,yard);
                            tex=lerp(tex,tex.ggg,max(path,yard)*.6);
                        }
                        else if (!stoneYard || paveYard)
                        {
                            float3 packed=lerp(float3(.52,.36,.32),float3(1.08,.82,.63),tone);
                            float wear=clamp(.91+.38*(tex.r-mineral),.76,1.12);
                            pigment*=lerp(1,packed*wear,yard);
                        }

                        if (stoneYard || paveYard)
                        {
                            float slab=SAMPLE_TEXTURE2D(_VillagePaving,sampler_MainTex,ground/3.8).g;
                            float3 plaza=lerp(float3(.17,.195,.245),float3(.245,.26,.3),tone);
                            float amount=yard;
                            if (paveYard)
                            {
                                float2 row=ground*float2(2,4);
                                row.x+=frac(floor(row.y)*.5);
                                float3 seed=frac(floor(row).xyx*float3(.1031,.1030,.0973));
                                seed+=dot(seed,seed.yzx+33.33);
                                float tile=frac((seed.x+seed.y)*seed.z);
                                float start=.12+.61*tile+.17*(1-yard)+.06*(1-grain);
                                amount*=smoothstep(start-.14,start+.14,mask.a);
                            }
                            pigment=lerp(pigment,plaza*clamp(.22+1.75*slab,.42,1.35),amount);
                            tex=lerp(tex,slab.xxx,amount);
                        }

                        if (soil)
                            pigment=lerp(pigment,float3(.422,.33,.247)*grit,path*.84);
                        else if (!stoneYard)
                            pigment=lerp(pigment,pigment*float3(1.23,1.02,.81)+float3(.097,.058,.031),path);
                        else if (progressive)
                            pigment=lerp(pigment,float3(.40,.31,.24)*(.85+.3*grain),path);

                        if (stoneYard || progressive)
                        {
                            float2 p=i.world.xz;
                            float2 pavingUV=float2(p.x+p.y,p.y-p.x)/3.6;
                            float stone=SAMPLE_TEXTURE2D(_VillagePaving,sampler_MainTex,pavingUV).g;
                            float coverage=path;
                            if (progressive)
                            {
                                // Fixed world-space patches fill from the worn centre to the shoulders.
                                float2 course=pavingUV*float2(6,12);
                                course.x+=frac(floor(course.y)*.5);
                                float2 block=floor(course);
                                float3 h=frac(block.xyx*float3(.1031,.1030,.0973));
                                h+=dot(h,h.yzx+33.33);
                                float patch=frac((h.x+h.y)*h.z);
                                float2 inset=abs(frac(course)-.5);
                                float rim=smoothstep(.28,.5,max(inset.x,inset.y));
                                float threshold=.13+.52*lerp(patch,.5,rim*.48)+.28*(1-mask.g)+.06*(1-grain);
                                // A few worn joints and missing stones remain even on mature roads.
                                float exposed=smoothstep(.88,.99,patch)*(1-.55*rim);
                                coverage*=smoothstep(threshold-.13,threshold+.13,mask.a)*(1-.84*exposed);
                            }
                            pigment=lerp(pigment,float3(.35,.35,.37)*clamp(.2+1.8*stone,.38,1.4),coverage);
                            tex=lerp(tex,stone.xxx,coverage);
                        }
                    }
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
