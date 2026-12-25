// (172) Frozen by liquid nitrogen (FlowCore.Frost.cs): his own skin drawn once more, skinned to his own bones, after the game's skin and its
// blood on it: what they drew grows white and blue (multiplied, so it is lit as his skin is), with rime in feathers over it, and a faint glint
// of its own by the room's light. Where: up to 8 lengths of him (_FrA = one end, radius; _FrB = the other end, how frozen 0..1; the world).
// _FrX/Y/Z = rows of world -> his pelvis's space (the rime goes with him), _FrL = the lamps' light there.
Shader "Hidden/CarlFlow/Frost"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest+49" "RenderType"="CarlFlowDrop" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        float4 _FrA0, _FrA1, _FrA2, _FrA3, _FrA4, _FrA5, _FrA6, _FrA7, _FrB0, _FrB1, _FrB2, _FrB3, _FrB4, _FrB5, _FrB6, _FrB7;
        float4 _FrX, _FrY, _FrZ, _FrL;
        struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
        struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; };
        v2f vert(appdata v)
        {
            v2f o;
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz, toEye = _WorldSpaceCameraPos - wp;
            float d = length(toEye);
            o.wp = wp;
            o.pos = mul(UNITY_MATRIX_VP, float4(wp + toEye / max(d, 1e-4) * min(0.0022, d * 0.25), 1.0));
            o.wn = UnityObjectToWorldNormal(v.normal);
            return o;
        }
        float H3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float N3(float3 x)
        {
            float3 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(H3(i), H3(i + float3(1, 0, 0)), f.x), lerp(H3(i + float3(0, 1, 0)), H3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(H3(i + float3(0, 0, 1)), H3(i + float3(1, 0, 1)), f.x), lerp(H3(i + float3(0, 1, 1)), H3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float Seg(float3 p, float4 a, float4 b, float ragged)
        {
            float3 d = b.xyz - a.xyz, q = p - a.xyz;
            float t = saturate(dot(q, d) / max(dot(d, d), 1e-6));
            // (it creeps out from there as it freezes, its edge in feathers)
            return saturate(b.w * 1.6) * smoothstep(0.016, -0.022, length(q - d * t) - a.w + ragged + 0.028 * saturate(1.0 - b.w * 1.4));
        }
        // how frozen there; rime: the feathers in it
        float Frozen(float3 wp, out float rime)
        {
            float3 q = float3(dot(_FrX, float4(wp, 1.0)), dot(_FrY, float4(wp, 1.0)), dot(_FrZ, float4(wp, 1.0)));
            // (each finer one turned: in line with one another they drew a weave)
            float3 t1 = float3(0.80 * q.x + 0.60 * q.y, 0.36 * q.x - 0.48 * q.y + 0.80 * q.z, 0.48 * q.x - 0.64 * q.y - 0.60 * q.z);
            float3 t2 = float3(0.80 * t1.y + 0.60 * t1.z, 0.36 * t1.y - 0.48 * t1.z + 0.80 * t1.x, 0.48 * t1.y - 0.64 * t1.z - 0.60 * t1.x);
            t1 += 0.004 * (N3(q * 60.0) - 0.5);
            float r1 = N3(t1 * 42.0), r2 = N3(t2 * 105.0 + 5.0);
            float ragged = (0.6 * r1 + 0.4 * r2 - 0.5) * 0.034;
            float f = Seg(wp, _FrA0, _FrB0, ragged);
            f = max(f, Seg(wp, _FrA1, _FrB1, ragged)); f = max(f, Seg(wp, _FrA2, _FrB2, ragged)); f = max(f, Seg(wp, _FrA3, _FrB3, ragged));
            f = max(f, Seg(wp, _FrA4, _FrB4, ragged)); f = max(f, Seg(wp, _FrA5, _FrB5, ragged)); f = max(f, Seg(wp, _FrA6, _FrB6, ragged));
            f = max(f, Seg(wp, _FrA7, _FrB7, ragged));
            float px = length(fwidth(q)), fine = saturate(1.6 - px * 260.0);
            float m1 = 0.40 * r1 + 0.36 * r2 + 0.24 * lerp(0.5, N3(t1 * 260.0 + 3.0), fine);
            rime = smoothstep(0.36, 0.62, m1);
            // (a glitter of single crystals)
            rime += 0.9 * fine * step(0.975, H3(floor(t2 * 900.0))) * rime;
            return f;
        }
        ENDCG
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual
            Blend DstColor One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float4 frag(v2f i) : SV_Target
            {
                float rime, f = Frozen(i.wp, rime);
                clip(f - 0.004);
                float3 m = float3(-0.10, 0.09, 0.30) + float3(0.34, 0.45, 0.60) * rime;
                return float4(max(m, 0.0) * f, 0.0);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite Off ZTest LEqual
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag2
            #pragma target 3.0
            float4 frag2(v2f i) : SV_Target
            {
                float rime, f = Frozen(i.wp, rime);
                clip(f - 0.004);
                float3 n = normalize(i.wn), v = normalize(_WorldSpaceCameraPos - i.wp);
                float3 light = max(0.0, ShadeSH9(float4(n, 1.0))) + _LightColor0.rgb * 0.25 + _FrL.rgb * 0.6;
                float edge = pow(1.0 - saturate(dot(n, v)), 3.0);
                return float4(float3(0.10, 0.125, 0.15) * min(light, 1.6) * f * (0.15 + rime + 0.8 * edge), 0.0);
            }
            ENDCG
        }
    }
}