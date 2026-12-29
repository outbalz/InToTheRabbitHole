#ifndef EXPEDITION_CHARACTER_INCLUDED
#define EXPEDITION_CHARACTER_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor, _ShadeColor;
    half _Cutoff, _Face, _Cull;
    half _StoryFade;
#if defined(EXPEDITION_HERO)
    float4 _HairRect, _HairRect2;
    half4 _EdgeColor, _HairHighlight;
    half _HairTintStrength;
    half _Rim, _Gloss, _Softness, _Ink;
    half _CheekShade, _StrandLight, _Catchlight, _IrisHeight, _CrimsonDepth;
#endif
CBUFFER_END

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
#ifdef _PORTRAIT_LIGHT
    float4 tangentOS : TANGENT;
#endif
};
struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half fog : TEXCOORD2;
#ifdef EXPEDITION_HERO
    float3 world : TEXCOORD3;
    half3 normalWS : TEXCOORD1;
#ifdef _PORTRAIT_LIGHT
    half4 tangentWS : TEXCOORD4;
#endif
#else
    half light : TEXCOORD3;
#endif
};
Varyings CharacterVertex(Attributes v)
{
    Varyings o;
    VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
    o.positionCS = pos.positionCS;
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    half3 normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.fog = ComputeFogFactor(pos.positionCS.z);
#ifdef EXPEDITION_HERO
    o.world = pos.positionWS;
    o.normalWS = normalWS;
#ifdef _PORTRAIT_LIGHT
    o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
#endif
#else
    o.light = dot(normalWS, GetMainLight().direction);
#endif
    return o;
}

#ifdef EXPEDITION_HERO
// VRM combines clothing and hair. Bounds are in texture UV space, bottom left origin.
half InHairTile(float2 uv, float4 tile)
{
    return all(uv >= tile.xy) && all(uv < tile.zw) ? 1.0h : 0.0h;
}
half3 PaintHero(Varyings i, half3 base, half side)
{
    half3 n = normalize(i.normalWS) * side;
    half3 view = GetWorldSpaceNormalizeViewDir(i.world);
    Light sun = GetMainLight();
    half3 key = normalize(sun.direction + half3(0, .4h, 0) + .36h * view);
    half ndl = dot(n, key);
    half nv = saturate(dot(n, view));
    half hair = max(InHairTile(i.uv, _HairRect), InHairTile(i.uv, _HairRect2));
    half eye = _Face * step(i.uv.x, .5h) * step(i.uv.y, .25h);
    half skin = _Face * step(.5h, i.uv.y) * step(i.uv.x, .5h);
    // Broad light on cheeks with a warm second transition at the terminator.
    half diffuse = lerp(ndl, .25h + .45h * ndl + .2h * nv, skin);
    half ramp = smoothstep(-_Softness, _Softness, diffuse - .09h);
    half wrap = smoothstep(-.55h, .95h, diffuse);
    half3 shade = lerp(_ShadeColor.rgb, half3(.94h,.60h,.62h), skin);
    half3 lighting = lerp(shade, half3(1.04h,1.0h,.97h), .54h*ramp + .46h*wrap);
    lighting *= lerp(half3(1,1,1), clamp(sun.color, .55h, 1.36h), .22h);
    // Shadow beneath the fringe, anchored to the face tile instead of the camera.
    half fringe = smoothstep(.725h, .824h, i.uv.y) * skin;
#ifdef _PORTRAIT_LIGHT
    // The skinned U axis turns with the head. Compensate for the curvature of the face tile.
    half3 tangent = SafeNormalize(i.tangentWS.xyz - n * dot(n, i.tangentWS.xyz));
    half3 flow = cross(n, tangent) * i.tangentWS.w * side;
    UNITY_BRANCH if (_Face > .5h)
    {
        half cheek = clamp((i.uv.x - .25) * 7, -1, 1);
        half lateral = dot(tangent, key);
        half across = clamp(lateral + .68h * cheek * ndl, -1, 1);
        half border = .72h + .12h * ndl + .05h * smoothstep(.64h,.73h,i.uv.y);
        half shadow = smoothstep(border - .18h, border + .09h, abs(cheek) * .63h - across * cheek);
        half bangs = smoothstep(.709h, .766h, i.uv.y - .024h * across * cheek + .012h * cheek * cheek);
        fringe = lerp(fringe, skin * bangs, _CheekShade);
        lighting *= 1 - skin * _CheekShade * shadow * half3(.09h,.31h,.29h);
    }
#endif
    lighting *= 1 - fringe * half3(.085h,.19h,.22h);
    lighting *= 1 - skin * (1 - wrap) * half3(.025h,.13h,.09h);
    half3 pigment = sqrt(max(base, 0.0h));
    half3 col = (base + pigment * lerp(.076h, .014h, skin)) * lighting;
    // A cool reflected light keeps dark cloth readable against the cave.
    col += (.008h + .034h * pigment) * half3(.65h,.79h,1) * (1 - wrap);
    half3 h = SafeNormalize(key + view);
    half shine = saturate(dot(n,h));
    half sheen = pow(shine, 36.0h);
    half band = abs(n.y - .38h * h.y - .17h);
    half strand = (1 - smoothstep(.02h, .19h, band)) * smoothstep(.35h, .95h, shine);
#ifdef _PORTRAIT_LIGHT
    // Keep neutral reflections from bleaching the red dye as it fades into black.
    half depth = hair * _CrimsonDepth;
    half dye = smoothstep(.006h,.11h,pigment.r - max(pigment.g,pigment.b));
    col *= 1 - depth * dye * half3(.13h,.72h,.58h);
    half3 reflection = lerp(half3(1,1,1), half3(.42h,.32h,.36h) * (1 - dye * half3(.32h,.86h,.76h)), depth);
    half tint = hair * _HairTintStrength;
    reflection *= lerp(half3(1,1,1), _HairHighlight.rgb, tint);
#else
    half3 reflection = half3(1,1,1);
#endif
    col += reflection * _Gloss * (pigment + .15h) * (hair * (.32h*strand + .12h*sheen)
          + .045h * sheen * (1 - _Face) + skin * .045h * sheen * sheen);
    col += eye * (.55h * base + .14h * pigment + .06h * sheen);
#ifdef _PORTRAIT_LIGHT
    UNITY_BRANCH if (_Face < .5h)
    {
        // Hair flows along V. Two shifted lobes break up the reflection along the locks.
        half along = dot(flow,h) + .085h * sin(i.uv.x * 480);
        half ribbon = 1 - smoothstep(.025h,.185h,abs(along - .14h));
        half glint = 1 - smoothstep(.01h,.065h,abs(along + .12h));
        half strength = hair * _StrandLight * _Gloss * smoothstep(.15h,.86h,shine);
        col *= 1 - hair * _StrandLight * smoothstep(.48h,.9h,base.g) * half3(.35h,.31h,.19h);
        // On pale hair, reserve color headroom just under the reflective bands.
        half mask = saturate(strength * ribbon * 2 + strand * _Gloss);
        col *= 1 - .28h * tint * mask * (1 - saturate(_HairHighlight.rgb)) * saturate(base.g);
        col += strength * ((.10h + .24h * pigment) * ribbon + .095h * glint) * lerp(_EdgeColor.rgb, half3(1,1,1), tint) * reflection;
    }
    else
    {
        // Paired iris tiles in the lower left of both face atlases.
        float2 iris = (float2(frac(i.uv.x * 4),i.uv.y * 4) - .5) * 4.2;
        float2 offset = float2(-.38 + .22 * dot(tangent,h), _IrisHeight + .20 * dot(flow,h));
        float d = length(iris - offset);
        float aa = clamp(fwidth(d),.015,.22);
        half sparkle = 1 - smoothstep(.16 - aa,.18 + aa,d);
        sparkle += .7 * (1 - smoothstep(.06 - aa,.09 + aa,length(iris - offset - float2(.32,.1))));
        half bounce = 1 - smoothstep(.07,.25,length((iris - float2(.2,-.57)) * float2(.55,1)));
        col += eye * _Catchlight * (sparkle * half3(1.3,1.25,1.18) + bounce * (.08h + .38h * pigment));
    }
#endif
    half edge = 1 - nv;
    half rim = smoothstep(.38h, .91h, edge) * saturate(.48h + .55h*n.y + .35h*ndl);
#ifdef _PORTRAIT_LIGHT
    rim *= 1 - .64h * depth;
#endif
    col += _Rim * rim * _EdgeColor.rgb * (.26h + pigment) * (1 - .65h*_Face);
    col *= 1 - _Ink * smoothstep(.84h,.99h,edge);
    return col / (1 + .45h * max(0, col - .60h));
}
#endif

void StoryFade(float2 pixel)
{
#if defined(EXPEDITION_HERO)
    if (_StoryFade > 0)
    {
        clip(frac(52.982 * frac(dot(floor(pixel), float2(.06711, .00584)))) - _StoryFade);
    }
#endif
}

half4 CharacterPixel(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
{
    StoryFade(i.positionCS.xy);
    half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
    clip(tex.a - _Cutoff);
    half side = IS_FRONT_VFACE(face, 1.0h, -1.0h);
#ifdef EXPEDITION_HERO
    half3 rgb = PaintHero(i, tex.rgb, side);
#else
    half light = smoothstep(-.24h,.32h, i.light * side + .27h*_Face);
    half3 rgb = tex.rgb * lerp(_ShadeColor.rgb, half3(1.03h,1,.98h),light) + half3(.009h,.009h,.014h);
#endif
    return half4(MixFog(rgb, i.fog), 1);
}

float3 _LightDirection;
float3 _LightPosition;
struct DepthData { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
DepthData DepthVertex(Attributes v)
{
    DepthData o;
    o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    return o;
}
DepthData CastVertex(Attributes v)
{
    DepthData o = DepthVertex(v);
    float3 pos = TransformObjectToWorld(v.positionOS.xyz);
    float3 normal = TransformObjectToWorldNormal(v.normalOS);
    float3 dir = _LightDirection;
#ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
    dir = normalize(_LightPosition - pos);
#endif
    o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(pos, normal, dir)));
    return o;
}
half4 DepthPixel(DepthData i) : SV_Target
{
    StoryFade(i.positionCS.xy);
    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
    return i.positionCS.z;
}
#endif
