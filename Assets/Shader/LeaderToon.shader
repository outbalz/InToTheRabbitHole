Shader "Expedition/Leader Toon"
{
    Properties
    {
        [MainTexture] _BaseMap("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = .5
        [HideInInspector] _StoryFade("Story fade", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
        [ToggleUI] _Face("Face Atlas", Float) = 0
        _ShadeColor("Shadow Tint", Color) = (.70,.68,.80,1)
        _Softness("Shade Transition", Range(.02,.65)) = .32
        _Gloss("Hair and Cloth Sheen", Range(0,2)) = .8
        _EdgeColor("Edge Light", Color) = (1,.84,.82,1)
        _Rim("Edge Intensity", Range(0,1)) = .24
        _Ink("Contour", Range(0,1)) = .32
        _HairRect("Hair UV Min Max", Vector) = (0,0,0,0)
        _HairRect2("Second Hair UV Min Max", Vector) = (0,0,0,0)
        [Toggle(_PORTRAIT_LIGHT)] _PortraitLight("Portrait Lighting", Float) = 0
        _CheekShade("Directional Face Shadow", Range(0,1)) = .7
        _StrandLight("Directional Hair Sheen", Range(0,1)) = .5
        [HDR] _HairHighlight("Hair Highlight Tint", Color) = (1,1,1,1)
        _HairTintStrength("Hair Tint Strength", Range(0,1)) = 0
        _CrimsonDepth("Black to Crimson Hair Depth", Range(0,1)) = 0
        _Catchlight("Iris Reflection", Range(0,2)) = 1
        _IrisHeight("Iris Reflection Height", Range(-.3,.5)) = .36
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull [_Cull]
        ZWrite On

        HLSLINCLUDE
        #define EXPEDITION_HERO 1
        #include "ExpeditionCharacter.hlsl"
        ENDHLSL
        Pass
        {
            Name "Character"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CharacterVertex
            #pragma fragment CharacterPixel
            #pragma shader_feature_local _PORTRAIT_LIGHT
            #pragma multi_compile_fog
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex CastVertex
            #pragma fragment DepthPixel
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthPixel
            ENDHLSL
        }
    }
}
