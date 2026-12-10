Shader "Hidden/InToTheRabbitHole/Pixel Art Preview"
{
    Properties
    {
        _PixelGrid ("Pixel Grid", Vector) = (427, 240, 0, 0)
        _ColorSteps ("Color Steps", Float) = 16
        _PaletteStrength ("Palette Strength", Range(0, 1)) = 0.75
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Pixel Art Preview"
            Cull Off
            ZTest Always
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _PixelGrid;
                float _ColorSteps;
                float _PaletteStrength;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = DYNAMIC_SCALING_REMOVE_SCALEBIAS(input.texcoord);
                float2 pixel = min(floor(saturate(uv) * _PixelGrid.xy), _PixelGrid.xy - 1.0);
                float2 sampleUV = DYNAMIC_SCALING_APPLY_SCALEBIAS((pixel + 0.5) / _PixelGrid.xy);
                half4 color = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, sampleUV, 0);

                if (_PaletteStrength > 0.0)
                {
                    half3 displayColor = saturate(color.rgb);
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        displayColor = LinearToSRGB(displayColor);
                    #endif

                    float intervals = max(1.0, _ColorSteps - 1.0);
                    half3 gradedColor = round(displayColor * intervals) / intervals;
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        gradedColor = SRGBToLinear(gradedColor);
                    #endif

                    color.rgb += (gradedColor - saturate(color.rgb)) * _PaletteStrength;
                }

                return color;
            }
            ENDHLSL
        }
    }
}
