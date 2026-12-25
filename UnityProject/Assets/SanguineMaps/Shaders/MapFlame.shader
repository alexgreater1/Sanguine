// (181) Sanguine's maps: a fire's flames. Each a quad that turns to the eye about the upright (its four points all at its foot, normal = (half width, height (m), its own number 0..1),
// uv = x -1..1, y 0..1); drawn from noise that runs upwards, so no two look alike and none holds still. Only adds light.
Shader "Hidden/CarlFlow/MapFlame"
{
    Properties { _Strength ("How bright", Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcColor
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            half _Strength;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half2 s : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = mul(unity_ObjectToWorld, float4(i.vertex.xyz, 1)).xyz, e = _WorldSpaceCameraPos - w;
                float2 f = normalize(e.xz + 1e-5);
                float y = i.uv.y * 1.24 - 0.06;
                w += float3(-f.y, 0, f.x) * (i.uv.x * i.normal.x * 1.7) + float3(0, y * i.normal.y, 0) + float3(f.x, 0, f.y) * (0.05 * i.normal.x);
                o.pos = UnityWorldToClipPos(float4(w, 1));
                o.uv = float2(i.uv.x * 1.7, y);
                o.s = half2(i.normal.z, exp2(-pow(length(e) * unity_FogParams.x, 2)));
                return o;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }
            half4 frag(v2f i) : SV_Target
            {
                float n = i.s.x * 37.0, t = _Time.y * (0.85 + 0.35 * i.s.x), y = i.uv.y;
                float a = Noise(float2(i.uv.x * 0.9 + n, y * 1.7 - t * 2.3)), b = Noise(float2(i.uv.x * 2.2 - n, y * 3.9 - t * 4.3)), c = Noise(float2(i.uv.x * 5.1 + n, y * 8.5 - t * 7.0));
                float x = i.uv.x + ((a - 0.5) * 1.5 + (b - 0.5) * 0.8) * smoothstep(0.0, 0.85, y);
                float tall = 0.62 + 0.55 * Noise(float2(n, t * 1.9));                             // (it leaps and drops)
                float up = saturate(y / tall);
                float wide = 0.80 * smoothstep(-0.06, 0.10, y) * pow(saturate(1.0 - up), 0.62) * (1.0 - 0.25 * smoothstep(0.0, 0.5, up));
                float d = 1.0 - abs(x) / max(wide, 1e-3);
                float body = saturate(d * 1.9) * step(1e-3, wide);
                body *= smoothstep(0.10 + 0.42 * up, 0.42 + 0.42 * up, a * 0.35 + b * 0.35 + c * 0.30 + (1.0 - up) * 0.36);      // (torn towards its tip)
                float hot = saturate(d * 1.25) * saturate(1.1 - up * 0.95);
                half3 col = lerp(half3(0.95, 0.17, 0.02), half3(1.0, 0.50, 0.09), smoothstep(0.10, 0.50, hot));
                col = lerp(col, half3(1.0, 0.86, 0.50), smoothstep(0.50, 0.95, hot));
                col = lerp(col, half3(0.25, 0.28, 0.75), 0.35 * (1.0 - smoothstep(0.0, 0.10, y)) * (1 - hot));
                return half4(col * (body * _Strength * i.s.y), 0);
            }
            ENDCG
        }
    }
    FallBack Off
}