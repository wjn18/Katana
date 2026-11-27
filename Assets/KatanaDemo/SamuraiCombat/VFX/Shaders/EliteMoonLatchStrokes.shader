Shader "Katana/Elite Moon Latch Strokes"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes
            {
                float3 center : POSITION;
                float4 color : COLOR;
                float2 edge : TEXCOORD0;
                float3 tangent : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                half side : TEXCOORD0;
            };
            Varyings Vert(Attributes v)
            {
                float3 center = TransformObjectToWorld(v.center);
                float3 tangent = TransformObjectToWorldDir(v.tangent);
                float3 side = cross(GetWorldSpaceNormalizeViewDir(center), tangent);
                side *= rsqrt(max(dot(side, side), 0.0001));
                float scale = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                Varyings o;
                o.positionCS = TransformWorldToHClip(center + side * (v.edge.x * scale));
                o.side = v.edge.y;
                o.color = v.color;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half edge = abs(i.side);
                half glow = (1.0h - smoothstep(.24h, 1.0h, edge)) * i.color.a;
                half core = 1.0h - smoothstep(.02h, .30h, edge);
                return half4((i.color.rgb * (1.02h + .45h * core) + core * .18h) * glow, glow);
            }
            ENDHLSL
        }
    }
}
