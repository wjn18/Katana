Shader "Katana/Elite Ground Wave Warning"
{
    Properties
    {
        [PerRendererData] _Progress ("Contraction", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                float size = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float3 viewDir = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(center));
                float3 centerVS = TransformWorldToView(center);
                // Put the glint at the near surface of the hammer head, even when seen end-on.
                centerVS.z += size * length(viewDir * float3(.34, .17, .14));
                centerVS.xy += input.positionOS.xy * size;
                Varyings output;
                output.positionCS = TransformWViewToHClip(centerVS);
                output.uv = input.uv * 2 - 1;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Progress;
                float r = length(input.uv);
                float pull = smoothstep(.10, .79, t);
                float radius = lerp(.85, .115, pull);
                float edge = abs(r - radius);
                float aa = max(fwidth(r), .005);
                float rim = 1 - smoothstep(.052, .080 + aa, edge);
                float core = 1 - smoothstep(.014, .030 + aa, edge);
                float halo = 1 - smoothstep(.05, .145 + aa, edge);
                // Four short lugs travel with the rim like the jaws of the latch.
                float axis = min(abs(input.uv.x), abs(input.uv.y));
                float lug = (1 - smoothstep(.012, .026 + aa, axis)) *
                    smoothstep(radius - .016 - aa, radius, r) *
                    (1 - smoothstep(radius + .07, radius + .13 + aa, r)) * (1 - pull);
                float afterglow = smoothstep(.55, .82, t);
                float opacity = lerp(.72, 1, smoothstep(0, .07, t)) * (1 - smoothstep(.77, 1, t));
                float alpha = saturate(.33 * halo + .85 * rim + lug) * opacity;
                half3 blue = half3(.045, .33, 1.00);
                half3 violet = half3(.48, .17, .94);
                half3 color = lerp(blue, violet, afterglow);
                color = lerp(color, half3(1.38, 1.67, 1.90), saturate(core + lug) * (1 - .78 * afterglow));
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
