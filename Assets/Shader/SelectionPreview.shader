Shader "Cave/Selection Preview"
{
    Properties
    {
        [Enum(Command,1,Compass,3,Light,4,Flag,5)] _Style("Style", Float) = 1
        [HideInInspector] _GroundOverride("Ground Override",Float)=-1
        [HideInInspector] _FlagOpacity("Flag Opacity",Float)=1
        _Height("Marker Height",Float) = 2.28
        _Radius("Ground Radius",Float) = .84
        _Gold("Gold",Color) = (1,.8,.33,1)
        _Ivory("Ivory",Color) = (1,.98,.82,1)
        _Speed("Motion Speed",Range(0,3)) = 1
        _ClothTint("Cloth Theme",Color)=(.12,.23,.42,1)
        _ClothBrightness("Cloth Brightness",Range(.1,1))=.53
        [NoScaleOffset] _ClothTex("Flag Cloth",2D)="white" {}
        [NoScaleOffset] _StarTex("Star",2D)="white" {}
        [NoScaleOffset] _FlagTex("Flag RGBA",2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+25" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_FlagTex);
            SAMPLER(sampler_FlagTex);
            TEXTURE2D(_ClothTex);
            TEXTURE2D(_StarTex);
            SAMPLER(sampler_StarTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Gold, _Ivory;
                float _Style, _Height, _Radius, _Speed, _ClothBrightness;
                float4 _ClothTint;
                float _GroundOverride, _FlagOpacity;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 coord : TEXCOORD0;
            };
            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                bool up = uv.x > 1.5;
                float2 p = (uv - float2(up ? 2 : 0,0))*2-1;
                o.coord = float3(p,up ? 1 : 0);
                if (up)
                {
                    float3 v = TransformWorldToView(origin);
                    float zoom = clamp(-v.z*.062,1,2.3);
                    if (_Style == 4)
                    {
                        v.y += 1.12;
                        v.z -= .28;
                        v.xy += p*float2(.86,.98);
                    }
                    else
                    {
                        v = TransformWorldToView(origin+float3(0,1.76,0));
                        v.y += _Height-1.76+(_Style==5 ? .09 : 0)+.29*(zoom-1)+.042*sin(_Time.y*_Speed*3);
                        v.xy += p*zoom*(_Style == 3 ? 0 : .37);
                    }
                    o.pos = mul(UNITY_MATRIX_P,float4(v,1));
                }
                else
                {
                    p *= (_GroundOverride == 0 || _GroundOverride == 6) ? 0 : 1;
                    o.pos = TransformWorldToHClip(origin+float3(p.x*_Radius,.055,p.y*_Radius));
                }
                return o;
            }
            half4 Ink(float d, float3 col)
            {
                float w = max(.002,fwidth(d)*.55);
                float mask = 1-smoothstep(-w,w,d);
                float shade = .82*(1-smoothstep(-w,w,d-.022-w*.6));
                return half4(lerp(float3(.033,.012,.025),col,mask),max(mask,shade));
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p=i.coord.xy;
                float x=abs(p.x), y=p.y, t=_Time.y*_Speed;
                float3 gold=_Gold.rgb*1.25, ivory=_Ivory.rgb*1.22;
                if (i.coord.z>.5)
                {
                    if (_Style == 1)
                    {
                        float a=max(abs(y-.52*x+.02)-.074,x-.59);
                        float b=max(abs(y-.68*x+.44)-.134,x-.59);
                        return Ink(min(a,b),a<b ? ivory : gold);
                    }
                    if (_Style == 5)
                    {
                        float2 uv=p*float2(.70,.60)+.5;
                        float4 front=SAMPLE_TEXTURE2D(_FlagTex,sampler_FlagTex,uv);
                        float4 back=SAMPLE_TEXTURE2D(_ClothTex,sampler_FlagTex,uv);
                        front.a*=step(max(abs(uv.x-.5),abs(uv.y-.5)),.5);
                        float bg=back.a*step(max(abs(uv.x-.5),abs(uv.y-.5)),.5)*(1-front.a);
                        float3 rgb=front.rgb*front.a+back.rgb*_ClothTint.rgb*_ClothBrightness*bg;
                        float alpha=front.a+bg;
                        float2 offset=uv+float2(0,.036);
                        float shadow=max(SAMPLE_TEXTURE2D(_FlagTex,sampler_FlagTex,offset).a,
                                         SAMPLE_TEXTURE2D(_ClothTex,sampler_FlagTex,offset).a);
                        shadow*=step(max(abs(offset.x-.5),abs(offset.y-.5)),.5);
                        alpha+=.54*shadow*(1-alpha);
                        return half4(rgb/max(.001,alpha),alpha*_FlagOpacity);
                    }
                    float beam=(1-smoothstep(.57,.85,x+.14*y))*smoothstep(-1,-.59,y)*(1-smoothstep(-.7,.94,y));
                    float rise=frac(t*.34+(p.x>0 ? .36 : .02));
                    float h=-.64+rise*.96;
                    float2 starUV=float2(x-.63,y-h)*float2(4.4,5.0)+.5;
                    float spark=SAMPLE_TEXTURE2D(_StarTex,sampler_StarTex,starUV).a;
                    spark*=step(max(abs(starUV.x-.5),abs(starUV.y-.5)),.5);
                    float ray=max(abs(x-.63)-.012,max(y-h+.09,-.73-y));
                    float inner=max(abs(x-.49)-.012,max(y+.56+.09*sin(t*3),-.79-y));
                    float lights=max(spark,1-smoothstep(-.012,.012,min(ray,inner)));
                    return half4(lerp(gold,ivory,spark),max(beam*.32,lights*sin(rise*3.14159)*smoothstep(-.78,-.66,y)));
                }
                float style = _GroundOverride < 0 ? _Style : _GroundOverride;
                float r=length(p);
                if (style==5)
                {
                    float pointer=max(abs(x-.62-.9*abs(y)+.035*sin(3*t))-.05,abs(y)-.245);
                    return Ink(pointer,gold);
                }
                if (style==3)
                {
                    float star=abs(max(x,abs(y))-.785)+min(x,abs(y))*.98-.105;
                    float ring=abs(r-.785)-.017;
                    float ticks=max(abs(r-.637)-.056,abs(sin(12*atan2(y,p.x+.00001)+t*.72))*.055-.014);
                    return Ink(min(star,min(ring,ticks)),star<0 || ring<ticks ? gold : ivory);
                }
                float jewel=x+abs(y-.77)*.84-.075;
                float arc=max(abs(r-.77)-.029,(style==4 ? .09 : -.65)-y);
                return Ink(min(arc,jewel),jewel<arc || (style==1 && x<.30 && y>0) ? gold : ivory);
            }
            ENDHLSL
        }
    }
}