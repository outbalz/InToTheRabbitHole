Shader "Hidden/InToTheRabbitHole/Map Fog"
{
    Properties
    {
        _WorldFogColor ("World Fog Color", Color) = (0.84, 0.80, 0.71, 1)
        _ScreenFogColor ("Screen Fog Color", Color) = (0.90, 0.86, 0.78, 1)
        _MapCenterRadius ("Map Center and Inverse Radius", Vector) = (0, 0, 1, 0)
        _WorldFogSettings ("World Fog Settings", Vector) = (0.62, 0.94, 1, 1)
        _ScreenFogSettings ("Screen Fog Settings", Vector) = (0.17, 0.15, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Map Fog"
            Cull Off
            ZTest Always
            ZWrite Off
            Blend One OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MapCenterRadius;
                half4 _WorldFogColor;
                float4 _WorldFogSettings;
                half4 _ScreenFogColor;
                float4 _ScreenFogSettings;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool sky = depth <= 0.000001;
                #else
                    bool sky = depth >= 0.999999;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif

                float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float radius = length(positionWS.xz - _MapCenterRadius.xy) * _MapCenterRadius.z;
                float worldFog = smoothstep(_WorldFogSettings.x, _WorldFogSettings.y, radius);
                worldFog *= worldFog;

                if (sky)
                {
                    float3 viewDir = GetWorldSpaceNormalizeViewDir(positionWS);
                    worldFog = (1.0 - smoothstep(-0.02, 0.13, -viewDir.y)) * _WorldFogSettings.w;
                }

                worldFog *= _WorldFogSettings.z;
                float screenRadius = length(uv * 2.0 - 1.0);
                // Width moves the start of the fade while the falloff keeps a fixed softness.
                const float halfDensityDistance = 0.35;
                float screenFogStart = 1.0 - 2.0 * _ScreenFogSettings.x;
                float screenFogDistance = max(0.0, screenRadius - screenFogStart) / halfDensityDistance;
                float screenFog = (1.0 - exp2(-screenFogDistance * screenFogDistance)) * _ScreenFogSettings.y;
                half3 fogColor = _WorldFogColor.rgb * (worldFog * (1.0 - screenFog))
                    + _ScreenFogColor.rgb * screenFog;
                return half4(fogColor, worldFog * (1.0 - screenFog) + screenFog);
            }
            ENDHLSL
        }
    }
}
