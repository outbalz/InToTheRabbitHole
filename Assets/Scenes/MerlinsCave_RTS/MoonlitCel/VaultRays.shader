Shader "Cave/Vault rays"
{
 Properties {
     _Tint("Light",Color)=(.64,.84,1,1)
     _Strength("Intensity",Range(0,1))=.14
     _Phase("Cleft",Float)=0
     _WaveAmount("Brightness Wave Amount",Range(0,2))=1
     _WaveSpeed("Brightness Wave Speed",Range(0,2))=1
 }
 SubShader {
 Tags { "Queue"="Transparent+8" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
 Pass {
 Blend SrcAlpha One
 ZWrite Off
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct Input { float4 p:POSITION; float2 uv:TEXCOORD0; };
 struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 phase:TEXCOORD1; };
 CBUFFER_START(UnityPerMaterial)
 float4 _Tint; float _Strength,_Phase,_WaveAmount,_WaveSpeed;
 CBUFFER_END
 Output vert(Input v)
 {
     Output o;
     o.pos = TransformObjectToHClip(v.p.xyz);
     o.uv = v.uv;
     // Offset the brightness waves per patch and layer without moving the rays.
     float phase = _Phase + dot(TransformObjectToWorld(float3(0,0,0)).xz, float2(.37,.23));
     float t = _Time.y * _WaveSpeed;
     o.phase = float2(phase + 1.45 * t, phase * 1.7 + 2.18 * t);
     return o;
 }
 half4 frag(Output i):SV_Target {
 float y=i.uv.y;
 float x=(i.uv.x-.5)/lerp(.98,.36,y);
 float fade=smoothstep(0,.22,y)*(1-smoothstep(.82,1,y));
 float cloud=exp(-x*x*16);
 float streak=.42*exp(-361*(x+.115)*(x+.115))+.25*exp(-1156*(x-.10)*(x-.10))+.12*exp(-1681*(x-.22)*(x-.22));
 float broad = sin(i.phase.x + y * 7.5 + x * (11 - 18 * x));
 float fine = sin(i.phase.y + y * 12 - x * 23 + .8 * broad);
 float glow = .26 * (1 + _WaveAmount * (.16 * broad + .06 * fine));
 float shafts = streak * (1 + _WaveAmount * (.22 * broad + .16 * fine));
 return half4(_Tint.rgb, _Strength*cloud*fade*(glow+shafts)*(.72+.28*y)*(.93+.07*cos(y*8+_Phase)));
 }
 ENDHLSL
 }
 }
}
