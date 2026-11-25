Shader "OC Design/Samurai/Critical Blade Sweep"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        [NoScaleOffset] _GrainTex ("Blade flow / filaments / erosion", 2D) = "gray" {}
        [HDR] _BodyColor ("Ink blue", Color) = (.035, .43, .84, .39)
        [HDR] _EdgeColor ("Cool reflection", Color) = (.12, 1.65, 2.25, .93)
        [HDR] _GoldColor ("Gold leaf", Color) = (2.9, 1.25, .16, 1)
        _Progress ("Release progress", Range(0, 1)) = 0
        _Strength ("Strength", Range(0, 1.5)) = 1
        _Aspect ("Screen aspect", Float) = 1.777778
        _SweepDirection ("Draw direction on screen", Vector) = (-.97, -.24, 0, 0)
        _Seed ("Grain offset", Float) = 4.17
        _EdgeDarkening ("Peripheral ink wash", Range(0, .15)) = .065
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        ColorMask RGB

        Pass
        {
            Name "CriticalBladeSweep"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Attributes { float4 vertex : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            sampler2D _GrainTex;
            half4 _BodyColor, _EdgeColor, _GoldColor;
            float4 _SweepDirection;
            float _Progress, _Strength, _Aspect, _Seed, _EdgeDarkening;
            static const float Tau = 6.2831853;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            float hash(float value)
            {
                value = frac(value * .1031);
                value *= value + 33.33;
                return frac(value * (value + value));
            }

            float band(float distance, float width, float aa)
            {
                return 1 - smoothstep(max(0, width - aa), width + aa, abs(distance));
            }

            void over(inout half4 result, half3 tint, float opacity)
            {
                half alpha = saturate(opacity);
                result = half4(tint * alpha, alpha) + (1 - alpha) * result;
            }

            // Each patch has a broad dry brush and a narrow split that closes towards its tip.
            float2 inkBrushes(float radius, float turn, float pull, float seed, float aa, float3 grain)
            {
                const float count = 32;
                float phase = frac(turn + seed + .012 * (radius - .8)) * count;
                float cell = floor(phase);
                float size = hash(cell + seed * 37);
                float lean = hash(cell + 12.71) - .5;
                float tip = lerp(1.23 + .13 * size, .52 + .37 * size, pull);
                float depth = smoothstep(tip, tip + .53, radius);
                float width = (.018 + .245 * depth) * lerp(.56, 1.38, hash(cell + 4.17));
                float center = .5 + lean * (.24 + .37 * depth) + .034 * (grain.r - .5);
                float x = frac(phase) - center;
                float angularAA = aa * count / (Tau * max(radius, .3));
                float main = band(x, width, angularAA);
                float split = band(x + .11 + .24 * depth, width * .24, angularAA);
                float tipFade = smoothstep(tip, tip + .09, radius);
                float3 bristles = tex2D(_GrainTex, float2(radius * 2.6 - pull * .12 + size, x * 1.75 + size)).rgb;
                float dry = lerp(.36, 1, smoothstep(.16, .60, bristles.b)) * (1 - .65 * bristles.g * depth);
                float ink = max(main, split * .83) * dry * tipFade;
                float glint = band(x - width * .60, .015 + width * .09, angularAA)
                    * smoothstep(.31, .70, grain.r) * tipFade;
                return float2(ink, glint);
            }

            // Narrow folded flakes leave the opening wave. Position and facing stay continuous as they travel.
            float2 goldFlakes(float radius, float turn, float t, float count, float seed, float scale, float aa)
            {
                float phase = frac(turn + seed) * count;
                float cell = floor(phase);
                float a = hash(cell + seed * 41);
                float b = hash(cell + seed * 23 + 5.9);
                float life = saturate((t - lerp(.55, .32, scale) - .15 * a) / (.43 + .13 * b));
                float travel = life * (1.35 - .35 * life);
                float center = .32 + .35 * b + (a - .5) * .29 * travel;
                float tangent = (frac(phase) - center) * (Tau / count) * radius;
                float radial = radius - (.55 + .23 * b + (.30 + .39 * a) * travel);
                float fold = tangent - radial * ((a - .5) * 2.0 + .42 * life);
                float length = (.026 + .043 * b) * scale * (1 - .40 * life);
                float width = (.007 + .014 * a) * scale;
                float diamond = max(radial, -.63 * radial) / length + abs(fold) / width;
                float feather = min(.75, aa / width);
                float leaf = (1 - smoothstep(1 - feather, 1 + feather, diamond))
                    * smoothstep(0, .15, life) * (1 - smoothstep(.63, 1, life));
                return float2(leaf, leaf * smoothstep(-aa, aa, fold));
            }

            // A sweep of broken foil has pressure at its root, a pinched tip, and a gap before the next mark.
            float2 brokenArcs(float turn, float seed, float count)
            {
                float warped = turn + .024 * sin(Tau * turn * 2 + seed * 4) + .008 * sin(Tau * turn * 5);
                float phase = frac(warped + seed) * count;
                float cell = floor(phase);
                float start = .045 + .18 * hash(cell + seed * 19);
                float end = .60 + .33 * hash(cell + seed * 13 + 8);
                float s = saturate((frac(phase) - start) / (end - start));
                float mark = smoothstep(0, .11, s) * (1 - smoothstep(.83, 1, s));
                float pressure = smoothstep(0, .24, s) * (1 - smoothstep(.23, .96, s));
                return float2(mark, pressure);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 frame = (uv - float2(.5, .49)) * 2;
                float radius = length(frame);
                float aa = max(.0006, max(fwidth(frame.x), fwidth(frame.y)));
                float t = saturate(_Progress);
                float edgeX = min(uv.x, 1 - uv.x);
                float upperHUD = smoothstep(.74, .85, uv.y) * (1 - smoothstep(.32, .44, edgeX));
                float lowerHUD = (1 - smoothstep(.13, .27, uv.y)) * smoothstep(.72, .84, uv.x);
                float mask = smoothstep(.44, .62, radius) * (1 - upperHUD) * (1 - lowerHUD)
                    * saturate(input.color.a) * _Strength;
                if (mask <= 0 || t <= 0 || t >= 1) return 0;

                float turn = frac(atan2(frame.y, frame.x) / Tau + .5);
                float seed = frac(_Seed * .217);
                float2 ray = normalize(float2(frame.x * _Aspect, frame.y));
                float forward = .5 + .5 * dot(ray, _SweepDirection.xy);
                // Integer angular repeats keep the grain continuous where the polar coordinates wrap.
                float3 grain = tex2D(_GrainTex, float2(turn * 5 + seed, radius * .84 + seed)).rgb;
                float3 pigment = tex2D(_GrainTex, float2(turn * 3 - seed, .41 + .18 * sin(Tau * turn * 2))).rgb;
                half3 ink = _BodyColor.rgb * half3(.36, .12, .15);
                half3 cyan = _EdgeColor.rgb / max(1, max(_EdgeColor.r, max(_EdgeColor.g, _EdgeColor.b)));
                half3 gold = _GoldColor.rgb / max(1, max(_GoldColor.r, max(_GoldColor.g, _GoldColor.b)));
                gold.g = lerp(gold.g, gold.r, .46);
                half3 ivory = lerp(gold, half3(1, .97, .78), .55);
                half4 result = 0;

                float inkTime = t - .035 * forward;
                float pull = smoothstep(-.04, .23, inkTime) * (1 - smoothstep(.28, .52, inkTime));
                float gather = smoothstep(0, .095, inkTime) * (1 - smoothstep(.235, .45, inkTime));
                float2 brush = inkBrushes(radius, turn, pull, seed, aa, grain);
                over(result, ink, gather * _EdgeDarkening * smoothstep(.73, 1.25, radius));
                over(result, ink, brush.x * gather * (.62 + .28 * _BodyColor.a));
                over(result, cyan, brush.y * gather * .54 * _EdgeColor.a);

                // A ragged gold rim travels outwards; a thinner, cooler impression follows in the gaps.
                float wave = saturate((t - .265 - .038 * forward) / .52);
                float waveOpacity = smoothstep(0, .13, wave) * (1 - smoothstep(.77, 1, wave));
                float uneven = .047 * sin(Tau * turn * 3 + seed * 5) + .019 * sin(Tau * turn * 7 - seed * 3)
                    + (pigment.r - .5) * .052;
                float crest = lerp(.51, 1.42, 1 - (1 - wave) * (1 - wave)) + uneven;
                float distance = radius - crest;
                float2 arc = brokenArcs(turn, seed, 9);
                float3 foil = tex2D(_GrainTex, float2(turn * 11 + seed, distance * 7 + seed)).rgb;
                float rimWidth = .004 + arc.y * (.009 + .019 * pigment.r);
                float breaks = arc.x * lerp(.22, 1, smoothstep(.16, .55, foil.b)) * waveOpacity;
                float rim = band(distance + (foil.r - .5) * .011, rimWidth * .62, aa) * breaks;
                float shoulder = band(distance + rimWidth * .76, rimWidth * 1.55, aa) * breaks;
                over(result, ink, shoulder * .61);
                over(result, gold, shoulder * .94 * _GoldColor.a);
                over(result, ivory, rim * .95 * _GoldColor.a);

                float echo = saturate((t - .43 - .027 * forward) / .49);
                float echoRadius = lerp(.65, 1.33, echo * (1.33 - .33 * echo)) + uneven * .76;
                float2 echoMark = brokenArcs(turn, frac(seed + .41), 12);
                float echoArc = band(radius - echoRadius, .004 + .009 * echoMark.y, aa) * echoMark.x
                    * smoothstep(0, .15, echo) * (1 - smoothstep(.57, 1, echo));
                over(result, lerp(cyan, half3(.91, 1, .96), .50), echoArc * .80 * _EdgeColor.a);

                float2 flakes = goldFlakes(radius, turn, t, 19, seed, 1, aa);
                flakes += goldFlakes(radius, turn, t, 31, frac(seed + .37), .60, aa);
                over(result, gold, flakes.x * .95 * _GoldColor.a);
                over(result, ivory, flakes.y * .85 * _GoldColor.a);

                float opacity = saturate(result.a * mask);
                return half4(result.rgb * input.color.rgb * (opacity / max(.0001, result.a)), opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
