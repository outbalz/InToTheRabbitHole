Shader "Cave/Moonlit Weapon"
{
    Properties
    {
        [MainTexture] _BaseMap("Weapon palette", 2D) = "white" {}
        [MainColor] _BaseColor("Pigment", Color) = (1,1,1,1)
        _Shade("Shadow tint", Color) = (.57,.62,.79,1)
        _Rim("Edge light", Range(0,0.25)) = .055
        _Highlight("Metal glint", Range(0,0.3)) = .085
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Cutoff("Cutout", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Weapon"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _Shade;
                half _Rim, _Highlight, _Cull, _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // UVs select individual palette chips. Coarse mips blend unrelated chips.
                half3 paint = SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,i.uv,0).rgb * _BaseColor.rgb;
                half3 n = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light key = GetMainLight(TransformWorldToShadowCoord(i.world));
                half d = dot(n,key.direction);
                half lit = key.shadowAttenuation;
                // Match Moonlit Cel's light bands without its terrain and village layers.
                half3 bands = lerp(_Shade.rgb,half3(.58,.66,.9),smoothstep(.0,.08,d)*lit);
                bands = lerp(bands,half3(1.12,1.01,.92),smoothstep(.52,.62,d)*lit);
                half metal = 1 - smoothstep(.008,.055,abs(paint.r-paint.b));
                half edge = smoothstep(.64,.76,1-saturate(dot(n,view)));
                half glint = smoothstep(.91,.98,dot(n,SafeNormalize(view+key.direction)));
                half3 color = (paint * 1.18 + half3(.012,.014,.019)) * bands;
                color += half3(.4,.79,1) * _Rim * edge * saturate(d+.28);
                color += half3(.84,.91,1) * _Highlight * metal * glint * lit * saturate(d*4);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Unlit/DepthOnly"
        UsePass "Universal Render Pipeline/Unlit/DepthNormalsOnly"
    }
}
