// (104) What comes off charred skin (FlowCore.BurnFx.cs): camera-facing quads, uv = corner (-1..1), uv2.x = kind + 0.9 x its seed
// (0 smoke, 1 a spark, 2 a flake of ash, 3 steam off boiling blood), uv2.y = how much of it shows. Premultiplied: smoke and ash cover what is behind (lit by the
// room's light probes and the sun), sparks only add light.
Shader "Hidden/CarlFlow/Smoke"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Transparent+1" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            float _CFProbeGamma;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 info : TEXCOORD1; float3 light : TEXCOORD2; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                float kind = floor(v.uv2.x + 0.001);
                o.info = float3(kind, frac(v.uv2.x) / 0.9, v.uv2.y);
                float3 amb = max(ShadeSH9(float4(0, 1, 0, 1)), 0.0);
                amb = lerp(amb, pow(max((amb + 0.055) / 1.055, 0.0), 2.4), _CFProbeGamma);   // (139) our maps' probes (CarlFlowRoom.cginc)
                o.light = amb + _LightColor0.rgb * 0.35;
                return o;
            }

            float H2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float N2(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(H2(i), H2(i + float2(1, 0)), f.x), lerp(H2(i + float2(0, 1)), H2(i + float2(1, 1)), f.x), f.y);
            }

            float4 frag(v2f i) : SV_Target
            {
                float kind = i.info.x, seed = i.info.y, show = saturate(i.info.z);
                float2 uv = i.uv;
                float r = length(uv);
                if (r >= 1.0) discard;
                if (kind < 0.5)
                {
                    // smoke: a soft puff, uneven, curling; dark grey-brown
                    float2 q = uv * 1.6 + seed * 17.0 + float2(0.0, _Time.y * 0.15);
                    float n = 0.6 * N2(q) + 0.3 * N2(q * 2.3 + 5.0) + 0.1 * N2(q * 5.1 + 9.0);
                    float d = saturate((1.0 - smoothstep(0.15, 1.0, r)) * (0.45 + 0.9 * n) - 0.12);
                    float a = d * show * 0.42;
                    float3 col = lerp(float3(0.13, 0.12, 0.11), float3(0.30, 0.29, 0.28), seed * 0.6 + 0.4 * n) * i.light;
                    return float4(col * a, a);
                }
                if (kind < 1.5)
                {
                    // a spark: a hot core, orange round it
                    float core = 1.0 - smoothstep(0.0, 0.55, r), glow = 1.0 - smoothstep(0.2, 1.0, r);
                    float3 col = float3(1.0, 0.85, 0.5) * core * 2.2 + float3(1.0, 0.38, 0.06) * glow * 1.2;
                    return float4(col * show, 0.0);
                }
                if (kind > 2.5)
                {
                    // (127) steam off boiling blood: a thin white wisp
                    float2 q3 = uv * 1.4 + seed * 13.0 + float2(0.0, -_Time.y * 0.4);
                    float n3 = 0.6 * N2(q3) + 0.4 * N2(q3 * 2.7 + 3.0);
                    float d3 = saturate((1.0 - smoothstep(0.1, 1.0, r)) * (0.5 + 0.8 * n3) - 0.15);
                    float a3 = d3 * show * 0.22;
                    return float4(float3(0.86, 0.85, 0.83) * i.light * a3, a3);
                }
                // a flake of ash: a ragged grey-white scrap, a dark burnt edge
                float2 q = uv * 2.2 + seed * 31.0;
                float edge = 0.55 + 0.4 * N2(q) - r;
                if (edge < 0.0) discard;
                float3 col = lerp(float3(0.10, 0.09, 0.08), lerp(float3(0.55, 0.53, 0.50), float3(0.80, 0.78, 0.74), N2(q * 2.0 + 3.0)), smoothstep(0.0, 0.15, edge)) * i.light;
                float a = show * smoothstep(0.0, 0.05, edge);
                return float4(col * a, a);
            }
            ENDCG
        }
    }
}
