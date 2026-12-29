Shader "UI/Tutorial Compass"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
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
                o.p = input.texcoord.xy * 2 - 1;
                o.tint = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.p);
                float pixel = max(.0001, length(ddx(i.p)));
                float angle = atan2(i.p.y, i.p.x + .00001) / (2 * UNITY_PI);
                float arc = abs(frac(angle * 4 + .5) - .5);
                float side = arc * 1.35;
                float diamond = (abs(r - .84) + 1.75 * side - .116) * .5;
                float ticks = abs(frac(angle * 32 + .5) - .5) * .17;
                float marks = max(ticks - .009, abs(r - .851) - .027);
                float band = max(abs(r - .892) - .013, .13 - side);
                float innerRing = abs(r - .778) - max(.014, pixel * .76);
                float d = min(min(innerRing, band), min(marks, diamond));
                float ink = 1 - smoothstep(-.55 * pixel, .55 * pixel, d);
                float shade = .78 * (1 - smoothstep(0, 1.8 * pixel, d));
                float glow = .42 * exp2(-450 * (r - .81) * (r - .81));
                half3 gold = lerp(i.tint.rgb, half3(1, .98, .81), saturate(-diamond * 24));
                half3 rgb = lerp(half3(.16,.062,.012) * shade, gold, ink);
                return half4(rgb + gold * glow * (1 - ink), max(max(ink,shade),glow)) * i.tint.a;
            }
            ENDCG
        }
    }
}
