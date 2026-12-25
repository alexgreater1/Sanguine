// Sanguine's maps: soot and scorch laid over a surface where something burnt or blew up (put in by the game side, FlowCore.Hazards.cs).
// Darkens what is under it (alpha over it with a near-black colour), drawn after the level and before Sanguine's blood (Geometry+6), so
// blood landing on it later still shows. Its shape is made here: a ragged blot, darkest in the middle, streaks thrown out from it, patchy,
// all from the world position, so every copy looks different. uv 0..1 across its quad (the middle at 0.5).
Shader "Hidden/CarlFlow/MapDecal"
{
    Properties
    {
        _Color ("Soot", Color) = (0.018, 0.015, 0.012, 1)
        _Strength ("Strength", Range(0,1)) = 0.92
        _Streaks ("Streaks", Range(0,1)) = 0.6
    }
    SubShader
    {
        Tags { "Queue"="Geometry+6" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        ZWrite Off
        Cull Off
        Offset -2, -2
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _Color;
            half _Strength, _Streaks;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; UNITY_FOG_COORDS(2) };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }
            float Fbm(float2 p) { return Noise(p) * 0.5 + Noise(p * 2.03 + 7.1) * 0.25 + Noise(p * 4.07 + 3.3) * 0.125 + Noise(p * 8.1 + 1.7) * 0.0625; }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                float r = length(q);
                // the plane it lies in, whichever way it faces: the two largest of the world position's axes
                float2 w = abs(ddx(i.wp.y)) + abs(ddy(i.wp.y)) < 1e-5 ? i.wp.xz : (abs(ddx(i.wp.x)) + abs(ddy(i.wp.x)) < 1e-5 ? i.wp.zy : i.wp.xy);
                float n = Fbm(w * 1.7);
                float fine = Fbm(w * 7.5 + 11.0);
                // streaks thrown out from the middle
                float ang = atan2(q.y, q.x);
                float s = Noise(float2(ang * 6.0 + n * 2.0, 3.7 + floor(i.wp.x) * 0.1)) * Noise(float2(ang * 13.0, 9.1));
                float edge = r + (n - 0.5) * 0.55 - s * _Streaks * 0.45 * smoothstep(0.2, 0.9, r);
                float a = 1 - smoothstep(0.3, 0.98, edge);
                a *= lerp(0.55, 1.0, smoothstep(0.25, 0.75, fine));          // patchy
                a = saturate(a * (1.15 - 0.25 * r)) * _Strength;
                a *= 1 - smoothstep(0.92, 1.0, r);                          // never a square edge
                fixed3 c = _Color.rgb * lerp(0.7, 1.6, fine) + float3(0.012, 0.006, 0.0) * smoothstep(0.55, 0.95, edge);   // a brownish rim
                fixed4 col = fixed4(c, a);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, fixed4(0, 0, 0, 0));
                return col;
            }
            ENDCG
        }
    }
    FallBack Off
}
