// (127) Blood settling in the dead (livor mortis; FlowCore.Livor.cs). His own skin mesh drawn once more, skinned to his own bones, right
// after the game's skin and its blood on it, multiplying what they drew: purple-red on the side of him that lies lowest, from blotches
// that run together as it sets; pale where he presses on what he lies on; dark pinpoint spots where it is deepest, late. A hair
// towards the eye so it isn't lost under his skin (the same triangles).
// _LivorP = (a point of what he lies on, how far up from it it reaches m), _LivorN = (its up, how far along 0..1),
// _LivorX/Y/Z = rows of world -> his pelvis's space (the blotches go with him), _LivorS = (seed, spots 0..1, strength, 0).
Shader "Hidden/CarlFlow/Livor"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest+49" "RenderType"="CarlFlowDrop" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend DstColor Zero

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _LivorP, _LivorN, _LivorX, _LivorY, _LivorZ, _LivorS;
            // (128) blood held in his head (FlowCore.Congest.cs): _TintH = (his head's middle, how blue 0..1), _TintL = (the ligature round
            // his neck, how congested above it 0..1), _TintN = (from it towards his head, how much blood has run to his head upside down 0..1),
            // _TintI = (the lowest point of him upside down, pinpoint bleeds 0..1); _Lig0-3 = (a rope's loop round him, half width m),
            // _LigA0-3 = (its axis, radius m; axis 0 = a spot), _LigK0-3 = (towards its knot (0 = none), how marked 0..1)
            float4 _TintH, _TintL, _TintN, _TintI;
            float4 _Lig0, _Lig1, _Lig2, _Lig3, _LigA0, _LigA1, _LigA2, _LigA3, _LigK0, _LigK1, _LigK2, _LigK3;

            // (174) bruises from blunt blows (FlowCore.Bruises.cs): _Bru0-7 = (middle, radius m), _BruKA/_BruKB = how dark each is 0..1
            float4 _Bru0, _Bru1, _Bru2, _Bru3, _Bru4, _Bru5, _Bru6, _Bru7, _BruKA, _BruKB;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float2 uv : TEXCOORD2; };

            v2f vert(appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 toEye = _WorldSpaceCameraPos - wp;
                float d = length(toEye);
                o.wp = wp;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp + toEye / max(d, 1e-4) * min(0.002, d * 0.25), 1.0));
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                return o;
            }

            float H3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }
            float N3(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(H3(i), H3(i + float3(1, 0, 0)), f.x), lerp(H3(i + float3(0, 1, 0)), H3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(H3(i + float3(0, 0, 1)), H3(i + float3(1, 0, 1)), f.x), lerp(H3(i + float3(0, 1, 1)), H3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            float F3(float3 x) { return (0.5 * N3(x) + 0.3 * N3(x * 2.13 + 7.1) + 0.2 * N3(x * 4.37 + 3.3)); }

            // a rope's mark round him: a furrow as wide as the rope, the strands' twist pressed into it, bruised at its edges; it rides up
            // towards the knot (an upturned V under a noose's knot). axis 0: a pressed spot
            float Ring(float3 wp, float4 c, float4 a, float4 k, out float edge, out float twist)
            {
                float3 v = wp - c.xyz;
                float hw = max(c.w, 0.003);
                float spot = step(dot(a.xyz, a.xyz), 0.25);
                float along = dot(v, a.xyz);
                float3 rv = v - a.xyz * along;
                float r = length(rv);
                float3 rd = rv / max(r, 1e-4);
                float rise = dot(k.xyz, k.xyz) > 0.25 ? 0.03 * pow(saturate(dot(rd, normalize(k.xyz))), 3.0) : 0.0;
                float off = abs(along - rise);
                float gate = (1.0 - smoothstep(a.w + 0.02, a.w + 0.045, r)) * step(0.015, r);
                float d = lerp(off, length(v), spot);
                gate = lerp(gate, 1.0, spot);
                twist = 0.5 + 0.5 * sin((atan2(dot(rd, normalize(cross(a.xyz, float3(0.31, 0.95, 0.07)))), dot(rd, normalize(cross(a.xyz, cross(a.xyz, float3(0.31, 0.95, 0.07)))))) * a.w + along) / hw * 2.4);
                edge = (1.0 - smoothstep(hw, hw * 2.6, d)) * gate * saturate(k.w);
                return (1.0 - smoothstep(hw * 0.55, hw, d)) * gate * saturate(k.w);
            }

            float Bru(float3 wp, float4 c, float k, float m) { return k * saturate(1.15 - length(wp - c.xyz) / max(c.w, 0.005) + 1.1 * (m - 0.5)); }

            float4 frag(v2f i) : SV_Target
            {
                float K = saturate(_LivorN.w);
                float cong = _TintL.w, inv = _TintN.w, marks = _LigK0.w + _LigK1.w + _LigK2.w + _LigK3.w;
                float bruised = dot(_BruKA, float4(1, 1, 1, 1)) + dot(_BruKB, float4(1, 1, 1, 1));
                if (K < 0.003 && cong < 0.003 && inv < 0.003 && marks < 0.003 && bruised < 0.003) return float4(1, 1, 1, 1);
                float3 tint = float3(1, 1, 1);
                float3 q = float3(dot(_LivorX, float4(i.wp, 1.0)), dot(_LivorY, float4(i.wp, 1.0)), dot(_LivorZ, float4(i.wp, 1.0)));
                if (K >= 0.003)
                {
                    float3 N = normalize(_LivorN.xyz);
                    float h = dot(i.wp - _LivorP.xyz, N);
                    float band = max(_LivorP.w, 0.02);
                    float low = 1.0 - smoothstep(band * 0.45, band, h);
                    float facing = smoothstep(0.65, -0.2, dot(normalize(i.wn), N));
                    float blanch = smoothstep(0.006, 0.02, h);                    // pressed on what he lies on: no blood gets there
                    float m = F3(q * 11.0 + _LivorS.x * 37.0);
                    float blot = smoothstep(lerp(0.70, 0.18, K), lerp(0.86, 0.42, K), m);        // patchy at first, running together
                    float amt = K * low * facing * blanch * lerp(blot, 1.0, K * K * 0.55);
                    amt = saturate(amt * _LivorS.z);
                    // where it is deepest, late: dark pinpoint spots (burst little vessels); faded out where a pixel is bigger than them
                    float spots = 0;
                    if (_LivorS.y > 0.01 && amt > 0.5)
                    {
                        float3 c = q / 0.004;
                        float3 ci = floor(c);
                        float hh = H3(ci + 11.0);
                        float3 off = c - ci - (0.3 + 0.4 * float3(H3(ci + 3.0), H3(ci + 5.0), H3(ci + 9.0)));
                        float px = length(fwidth(c));
                        spots = step(hh, 0.07 * _LivorS.y) * (1.0 - smoothstep(0.12, 0.2, length(off))) * saturate(1.5 - px) * saturate((amt - 0.5) * 3.0);
                    }
                    tint = lerp(float3(1, 1, 1), float3(0.68, 0.45, 0.62), amt);
                    tint = lerp(tint, tint * float3(0.70, 0.52, 0.64), saturate((amt - 0.6) * 2.0));
                    tint *= 1.0 - 0.45 * spots;
                }

                // (128) blood held in his head: above a ligature round his neck (hanged, strangled) his face goes dusky purple-red; upside down
                // the blood runs into his head (and his arms hanging down), deepest at the lowest; blue where his blood has no oxygen; late,
                // pinpoint bleeds
                if (cong >= 0.003 || inv >= 0.003)
                {
                    float nearHead = 1.0 - smoothstep(0.20, 0.30, length(i.wp - _TintH.xyz));
                    float above = smoothstep(-0.002, 0.012, dot(i.wp - _TintL.xyz, normalize(_TintN.xyz))) * nearHead;
                    float c1 = cong * above;
                    float low = 1.0 - smoothstep(0.18, 0.65, i.wp.y - _TintI.y);
                    float c2 = inv * low * lerp(0.55, 1.0, 1.0 - smoothstep(0.05, 0.4, i.wp.y - _TintI.y));
                    float mott = F3(q * 7.0 + 5.1);
                    float dusk = saturate(max(c1, c2) * lerp(0.8, 1.1, mott));
                    tint *= lerp(float3(1, 1, 1), float3(0.70, 0.42, 0.56), dusk);
                    tint *= lerp(float3(1, 1, 1), float3(0.92, 0.78, 0.86), saturate((dusk - 0.55) * 2.2));   // darker as it fills
                    // blue: his blood without oxygen, where it is held
                    float blue = saturate(_TintH.w) * saturate(max(above * step(0.05, cong), low * step(0.05, inv)));
                    tint *= lerp(float3(1, 1, 1), float3(0.76, 0.84, 1.0), blue);
                    // pinpoint bleeds (burst little vessels in the skin), on his own skin's map so they stay put on him
                    if (_TintI.w > 0.01 && dusk > 0.3)
                    {
                        float2 c = i.uv / 0.0022;
                        float2 ci = floor(c);
                        float hh = H3(float3(ci, 4.0));
                        float2 off = c - ci - (0.3 + 0.4 * float2(H3(float3(ci, 7.0)), H3(float3(ci, 9.0))));
                        float px = length(fwidth(c));
                        float pet = step(hh, 0.10 * _TintI.w) * (1.0 - smoothstep(0.10, 0.2, length(off))) * saturate(1.5 - px) * saturate((dusk - 0.3) * 2.5);
                        tint *= 1.0 - 0.55 * pet;
                    }
                }

                // (128) where a rope held him: its furrow (abraded, reddish brown, the strands' twist in it), bruised along its edges
                if (marks >= 0.003)
                {
                    float e0, e1, e2, e3, t0, t1, t2, t3;
                    float f0 = Ring(i.wp, _Lig0, _LigA0, _LigK0, e0, t0), f1 = Ring(i.wp, _Lig1, _LigA1, _LigK1, e1, t1);
                    float f2 = Ring(i.wp, _Lig2, _LigA2, _LigK2, e2, t2), f3 = Ring(i.wp, _Lig3, _LigA3, _LigK3, e3, t3);
                    float fur = max(max(f0, f1), max(f2, f3)), edge = max(max(e0, e1), max(e2, e3));
                    float tw = f0 >= max(f1, max(f2, f3)) ? t0 : (f1 >= max(f2, f3) ? t1 : (f2 >= f3 ? t2 : t3));
                    tint *= lerp(float3(1, 1, 1), float3(0.80, 0.60, 0.74), saturate(edge - fur) * 0.85);              // bruise round it
                    tint *= lerp(float3(1, 1, 1), float3(0.66, 0.42, 0.36) * lerp(0.82, 1.0, tw), fur);                // the furrow
                }
                if (bruised >= 0.003)
                {
                    float3 qs = float3(i.uv * 1.8, 0.3);                 // (his skin's own map, ~m: stays put on a limb that moves)
                    float m = F3(qs * 26.0 + 3.7), fine = N3(qs * 120.0 + 1.3);
                    float s = Bru(i.wp, _Bru0, _BruKA.x, m) + Bru(i.wp, _Bru1, _BruKA.y, m) + Bru(i.wp, _Bru2, _BruKA.z, m) + Bru(i.wp, _Bru3, _BruKA.w, m)
                            + Bru(i.wp, _Bru4, _BruKB.x, m) + Bru(i.wp, _Bru5, _BruKB.y, m) + Bru(i.wp, _Bru6, _BruKB.z, m) + Bru(i.wp, _Bru7, _BruKB.w, m);
                    s = saturate(s);
                    // red at first, purple as it fills, near black blood under the skin where it was struck again and again
                    float a = smoothstep(0.0, 0.40, s), p = smoothstep(0.25, 0.75, s + 0.25 * (m - 0.5)), d = smoothstep(0.62, 1.0, s + 0.35 * (m - 0.5) + 0.12 * (fine - 0.5));
                    tint *= lerp(float3(1, 1, 1), float3(0.88, 0.62, 0.62), a);
                    tint *= lerp(float3(1, 1, 1), float3(0.70, 0.56, 0.76), p);
                    tint *= lerp(float3(1, 1, 1), float3(0.62, 0.46, 0.56), d);
                }
                return float4(tint, 1.0);
            }            ENDCG
        }
    }
}
