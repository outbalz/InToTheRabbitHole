Shader "UI/Expedition Compass"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
        _Glow ("Lantern glow", Range(0, 1)) = 0.24
        _Stroke ("Ring width", Range(0.5, 3)) = 1.55
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Glow, _Stroke;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 p : TEXCOORD0;
                half4 tint : COLOR;
            };

            Varyings vert(appdata_full input)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(input.vertex);
                o.p = (input.texcoord.xy - .5) * 880;
                o.tint = input.color;
                return o;
            }

            // Pixel coverage of a stroke including lines narrower than a pixel.
            float stroke(float distance, float width, float pixel)
            {
                float support = .5 * (width + pixel);
                return clamp(support - distance, 0, min(width, pixel)) / pixel;
            }

            float needle(float2 offset, float2 extent, float pixel)
            {
                float2 n = 1 / extent;
                float d = (dot(abs(offset), n) - 1) / length(n);
                return 1 - smoothstep(-.65 * pixel, .65 * pixel, d);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.p);
                float pixel = max(.001, length(ddx(i.p)) * 1.35);
                float4 d = abs(r - float4(174,185,225,251));
                float rings = max(max(.74 * stroke(d.x, _Stroke, pixel), .36 * stroke(d.y, _Stroke, pixel)),
                                  max(.52 * stroke(d.z, _Stroke, pixel), .38 * stroke(d.w, _Stroke, pixel)));

                // Evaluate only the nearest mark. Derivatives are taken before the angular wrap.
                float turns = atan2(i.p.y, i.p.x + .00001) / (2 * UNITY_PI);
                float tick = abs(frac(turns * 120 + .5) - .5) * (2 * UNITY_PI * 225 / 120);
                float major = step(abs(frac(turns * 24 + .5) - .5), .1);
                float ticks = stroke(tick, 1.4 + .6 * major, pixel)
                            * smoothstep(217 - major * 9 - pixel, 217 - major * 9 + pixel, r)
                            * (1 - smoothstep(224 - pixel, 224 + pixel, r));
                float side = (frac(turns * 8 + .5) - .5) * (UNITY_PI / 4) * r;
                float cardinal = step(abs(frac(turns * 4 + .5) - .5), .25);
                float marks = max(needle(float2(r - 251, side), float2(16 + 7 * cardinal, 7), pixel),
                                  needle(float2(r - 174, side), float2(10, 5), pixel));
                float ink = max(marks, max(rings, ticks * (.46 + major * .22)));

                float falloff = exp2(-r*r / 18500);
                float haze = _Glow * (falloff + .21 * exp2(-r*r / 53000)) * (1 - smoothstep(350,435,r));
                half3 light = lerp(half3(.35,.49,.72),half3(1,.72,.38),falloff);
                half4 glow = half4(light * haze, haze);
                return (half4(i.tint.rgb, 1) * ink + glow * (1 - ink)) * i.tint.a;
            }
            ENDCG
        }
    }
}

