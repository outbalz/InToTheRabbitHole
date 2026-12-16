Shader "Cave/Skylight on stone"
{
 Properties { _Tint("Light", Color)=(.70,.90,1,1) _Strength("Intensity",Range(0,1))=.22 }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent"}
 Pass {
 Cull Off ZWrite Off Blend SrcAlpha One
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct A {float4 p:POSITION; float2 uv:TEXCOORD0;};
 struct V {float4 p:SV_POSITION; float2 uv:TEXCOORD0;};
 CBUFFER_START(UnityPerMaterial)
 float4 _Tint; float _Strength;
 CBUFFER_END
 V vert(A v){V o;o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
 half4 frag(V i):SV_Target {
 float2 p=i.uv*2-1;
 float r=length(p)+.042*sin(p.x*11+p.y*4)+.034*sin(p.y*15-p.x*7);
 float core=1-smoothstep(.12,.99,r);
 float slits=.60+.23*cos(p.x*13+p.y*2)+.12*cos(p.x*22-p.y*3);
 return half4(_Tint.rgb,_Strength*core*slits);
 }
 ENDHLSL
 }
 }
}
