Shader "KatanaDemo/VFX/SamuraiBladeWind"
{
    Properties
    {
        [NoScaleOffset] _GrainTex ("Flow grain / filaments / erosion", 2D) = "gray" {}
        [Toggle(_HAMMER_STREAK)] _UseHammerStreak ("Hammer streaks", Float) = 0
        [NoScaleOffset] _HammerStreakTex ("Hammer streak mask", 2D) = "black" {}
        [HDR] _BodyColor ("Translucent blue", Color) = (0.035, 0.43, 0.84, 0.39)
        [HDR] _EdgeColor ("Cyan edge", Color) = (0.12, 1.65, 2.25, 0.93)
        [HDR] _GoldColor ("Gold highlights", Color) = (2.9, 1.25, 0.16, 1)
        _FlowSpeed ("Flow toward blade (metres/sec)", Range(0, 8)) = 3.2
        _EdgeWidth ("Edge width", Range(0.015, 0.15)) = 0.045
        _Breakup ("Erosion variation", Range(0, 1)) = 0.85
        _Opacity ("Overall opacity", Range(0, 1)) = 0.95
        _HeatPixels ("Heat refraction (pixels at 1080p)", Range(0, 18)) = 9
        _EmissionGain ("Light intensity", Range(0, 2)) = 1
        _ArcReach ("Arc radius multiplier", Range(1, 1.5)) = 1.22
        _TailDuration ("Trail lifetime multiplier", Range(1, 1.6)) = 1.30
        _FringeReach ("Outer wisp reach (blade lengths)", Range(0, 0.5)) = 0.29
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Name "SamuraiBladeWind"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _HAMMER_STREAK
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_GrainTex);
            SAMPLER(sampler_GrainTex);
            TEXTURE2D(_HammerStreakTex);
            SAMPLER(sampler_HammerStreakTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _BodyColor, _EdgeColor, _GoldColor;
                float _FlowSpeed, _EdgeWidth, _Breakup, _Opacity, _HeatPixels;
                float _EmissionGain, _ArcReach, _TailDuration, _FringeReach;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            float StrandSeed(float cell)
            {
                float h = frac(cell * 0.1031);
                h *= h + 33.33;
                return frac(h * (h + h));
            }

            // Each cell carries one swept-back filament. Curvature, reach and occasional
            // breaks vary by root, so the silhouette can separate into small flying tips.
            float Wisp(float path, float height, float density, float seed, float wind, float age)
            {
                float rootPhase = path * density + seed;
                float phase = rootPhase + 0.17 * sin(rootPhase * 1.47)
                    + height * (1.35 + wind + 1.6 * height);
                float cell = floor(phase);
                float variant = StrandSeed(cell + seed);
                float length = lerp(0.29, 1.0, StrandSeed(cell + 21.71)) * lerp(0.78, 1.0, age);
                float t = saturate(height / length);
                float center = 0.5 + (variant - 0.5) * 0.44
                    + (StrandSeed(cell + 6.83) - 0.5) * t * (1.0 - t);
                float width = lerp(0.20, 0.018, t) * lerp(0.65, 1.25, variant);
                float aa = clamp(fwidth(phase), 0.012, 0.45);
                float side = abs(frac(phase) - center);
                float strand = (1.0 - smoothstep(width * 0.35, width + aa, side)) * width / max(width, aa);
                float splitAt = lerp(0.50, 0.31, age);
                float split = smoothstep(splitAt - 0.06, splitAt, t) * (1.0 - smoothstep(splitAt + 0.15, splitAt + 0.23, t));
                strand *= 1.0 - split * smoothstep(0.46, 0.70, variant);
                float cluster = lerp(0.18, 1.0, smoothstep(0.16, 0.64, StrandSeed(cell + 13.9)));
                return strand * cluster * (1.0 - smoothstep(length * 0.70, length, height));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float age = saturate(input.uv.x);
                float span = input.uv.y;
                float path = input.uv.z;
                // Travel increases from old tip positions to new ones on both forehand and backhand.
                float travel = path - input.uv.w * _FlowSpeed;
                float2 flowUV = float2(travel * 0.53, span * 0.82);
                float3 grain = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, flowUV).rgb;
                float2 eddy = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, flowUV * 0.59 + 0.37).rb;
                // Holes stay on the stroke as their threshold grows. Luminous grain flows through them.
                float pits = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, float2(path * 0.49, span * 1.14) + 0.19).b;
                float inner = 0.07 + 0.28 * age + 0.15 * (eddy.x - 0.5);
                float edgeCenter = 0.91 + (eddy.y - 0.5) * 0.064;
                float aa = max(0.002, fwidth(span) * 0.65);
                float silhouette = smoothstep(inner, inner + 0.14 + aa, span)
                    * (1.0 - smoothstep(edgeCenter + 0.015, edgeCenter + 0.055, span));
                float threshold = lerp(-0.22, 1.12, smoothstep(0.13, 0.98, age));
                float erosionField = lerp(0.52, pits, _Breakup) - threshold;
                float feather = max(0.025, fwidth(erosionField));
                float intact = smoothstep(-feather, feather, erosionField);
                float burnRim = (1.0 - smoothstep(feather, feather + 0.065, abs(erosionField)))
                    * smoothstep(0.22, 0.50, age) * (0.35 + 0.65 * grain.r);

                float distanceToEdge = abs(span - edgeCenter);
                float edge = 1.0 - smoothstep(_EdgeWidth * 0.14, _EdgeWidth * 0.67 + aa, distanceToEdge);
                float halo = 1.0 - smoothstep(_EdgeWidth * 0.45, _EdgeWidth * 2.1 + aa, distanceToEdge);
                float filaments = grain.g * smoothstep(0.18, 0.64, span);
                float goldFleck = smoothstep(0.49, 0.76, grain.r * 0.72 + eddy.x * 0.28);
                float blue = _BodyColor.a * (0.25 + 0.87 * grain.r + 0.34 * filaments);
                float cyan = _EdgeColor.a * saturate(edge * 0.94 + halo * 0.21 + filaments * 0.85);
                float gold = _GoldColor.a * saturate(goldFleck * (edge * 0.92 + filaments * 1.7) + burnRim * 0.82);
                #if defined(_HAMMER_STREAK)
                float streak = SAMPLE_TEXTURE2D(_HammerStreakTex, sampler_HammerStreakTex,
                    float2(saturate(span), age)).a;
                blue *= 0.52 + 0.48 * streak;
                cyan = saturate(cyan * 0.68 + streak * 0.84);
                gold *= 0.54 + 0.46 * streak;
                #endif
                float envelope = sqrt(saturate(input.color.a)) * _Opacity;
                float visibility = silhouette * intact * envelope;
                // Premultiplied gold over cyan over blue; preserve the gaps between the highlights.
                float lightAlpha = (gold + (1.0 - gold) * (cyan + blue * (1.0 - cyan))) * visibility;
                float3 light = (_GoldColor.rgb * gold + (1.0 - gold) * (_EdgeColor.rgb * cyan
                    + _BodyColor.rgb * blue * (1.0 - cyan))) * input.color.rgb * visibility;

                if (_FringeReach > 0.0)
                {
                    float outside = span - edgeCenter;
                    float height = max(0.0, outside) / _FringeReach;
                    float stream = path - input.uv.w * _FlowSpeed * 0.36;
                    float longWisps = Wisp(stream, height, 4.4, 8.45, eddy.x, age);
                    float flyaways = Wisp(stream, height * 1.38, 8.3, 35.14, 1.0 - eddy.y, age);
                    float roots = smoothstep(-0.024, 0.016, outside);
                    float release = smoothstep(0.015, 0.16, age) * (1.0 - smoothstep(0.62, 1.0, age));
                    float fringe = saturate(longWisps + flyaways * 0.66) * roots * release * envelope * intact;
                    float3 tint = lerp(_EdgeColor.rgb, _GoldColor.rgb, saturate(goldFleck * 0.77 + flyaways * 0.45));
                    light = light * (1.0 - fringe) + tint * input.color.rgb * fringe;
                    lightAlpha += (1.0 - lightAlpha) * fringe;
                }
                light *= _EmissionGain;
                if (_HeatPixels <= 0.0 || _CameraOpaqueTexture_TexelSize.z <= 1.0)
                    return half4(light, lightAlpha);
                float heatBand = smoothstep(inner * 0.7, inner + 0.22, span) * (1.0 - smoothstep(0.94, 1.0, span));
                float heat = heatBand * envelope * intact * (1.0 - lightAlpha) * 0.85;
                float2 warp = (eddy * 2.0 - 1.0) * 1.65;
                warp /= max(1.0, length(warp));
                float2 pixelUV = rcp(GetScaledScreenParams().xy);
                float2 offset = warp * (_HeatPixels / 1080.0) * float2(pixelUV.x / pixelUV.y, 1) * heatBand;
                float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 warpedUV = clamp(screen + offset, pixelUV, 1.0 - pixelUV);
                half3 original = SampleSceneColor(screen);
                half3 refracted = SampleSceneColor(warpedUV);
                // Suppress the downsampled copy on flat tones, disabled refraction or an unbound color texture.
                float3 difference = abs(refracted - original);
                heat *= saturate(max(max(difference.r, difference.g), difference.b) * 48.0);
                return half4(light + refracted * heat, lightAlpha + heat);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
