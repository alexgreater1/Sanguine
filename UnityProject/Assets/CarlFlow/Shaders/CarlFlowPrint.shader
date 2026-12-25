// CarlFlow: a bloody footprint (a cat's paw, or a shoe sole) left by the player after stepping
// in blood. Drawn on a small quad lying on the floor; the shape is drawn here from simple
// rounded shapes, so it stays crisp at any distance. The more blood was on the foot, the fuller
// and darker the print; later prints break up into patches as the foot runs dry.
Shader "Hidden/CarlFlow/Print"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        ZWrite Off
        Cull Off
        Offset -3, -3
        Blend SrcAlpha OneMinusSrcAlpha
        GrabPass { "_CFGrab" }   // (0.6.4) shared with the pools: how lit the floor is

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CarlFlowRoom.cginc"

            float4 _CFColor;     // blood colour (global, follows CARL Blood Colors)
            float4 _CFTint;      // x = brightness, w = opacity
            float4 _PrintInfo;   // x = 1 paw / 0 shoe, y = side (+1 right foot, -1 left), z = how much blood 0..1, w = seed
            float4 _PrintAge;    // x = when it was made (shader time), y = 1 / seconds to darken like the pools (0 = never)

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;        // -1..1 across (x) and along (y, toes at +1)
                UNITY_FOG_COORDS(1)
                float3 wpos : TEXCOORD2;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.p = v.texcoord.xy * 2.0 - 1.0;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float Hash(float2 q)
            {
                q = frac(q * float2(123.34, 456.21));
                q += dot(q, q + 45.32);
                return frac(q.x * q.y);
            }
            float Noise(float2 q)
            {
                float2 i = floor(q), f = frac(q);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), u.x), u.y);
            }

            // distance-like value to an ellipse (negative inside)
            float Ell(float2 q, float2 c, float2 r) { return (length((q - c) / r) - 1.0) * min(r.x, r.y); }
            float SMin(float a, float b, float k) { float h = saturate(0.5 + 0.5 * (b - a) / k); return lerp(b, a, h) - k * h * (1.0 - h); }

            // browning made for red blood: other colours (white, grey, green...) only darken (as in
            // CarlFlowSurface.shader)
            float3 Browned(float3 col, float3 f)
            {
                float redLead = saturate(1.25 * max(col.r - max(col.g, col.b), 0.0) / max(col.r, 1e-4));
                return col * lerp(f.rrr, f, redLead);
            }

            // A cat's paw: a broad, three-lobed main pad and four oval toe beans in an arc.
            // The arc leans a little to the outside of each foot.
            float Paw(float2 q, float side)
            {
                float pad = SMin(Ell(q, float2(0.0, -0.32), float2(0.46, 0.36)),
                            min(Ell(q, float2(-0.3, -0.52), float2(0.3, 0.26)), Ell(q, float2(0.3, -0.52), float2(0.3, 0.26))), 0.12);
                float lean = 0.05 * side;
                float t1 = Ell(q, float2(-0.64 + lean, 0.2), float2(0.19, 0.23));
                float t2 = Ell(q, float2(-0.22 + lean, 0.58), float2(0.2, 0.25));
                float t3 = Ell(q, float2(0.22 + lean, 0.6), float2(0.2, 0.25));
                float t4 = Ell(q, float2(0.64 + lean, 0.24), float2(0.19, 0.23));
                return min(pad, min(min(t1, t2), min(t3, t4)));
            }

            // A shoe sole: the ball of the foot, the outer edge of the arch, and a separate heel.
            // (0.5.6 also drew tread grooves; HLSL's ?: runs both sides, so paws got the stripes too.)
            float Shoe(float2 q, float side)
            {
                float fore = Ell(q, float2(0.04 * side, 0.3), float2(0.86, 0.64));
                float waist = Ell(q, float2(0.28 * side, -0.22), float2(0.42, 0.36));
                float heel = Ell(q, float2(0.06 * side, -0.7), float2(0.64, 0.27));
                return min(SMin(fore, waist, 0.15), heel);
            }

            // (118) a blot of blood squashed onto a press's plate (_PrintInfo.x = 2): an uneven round smear with fingers squeezed out of
            // it and a few drops round it. Wobbles go by the way round (a unit vector into the noise), so the outline has no seam
            float Blot(float2 q, float s)
            {
                float r = length(q);
                float2 dir = q / max(r, 1e-4);
                float edge = 0.56 + 0.30 * (Noise(dir * 1.8 + s * 7.1) - 0.5) + 0.10 * (Noise(dir * 5.0 + s * 3.3) - 0.5);
                float spike = pow(Noise(dir * 3.2 + s * 11.0), 6.0) * 0.5;
                float d = (r - edge - spike) * 0.7;
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float a = Hash(float2(s, k + 0.5)) * 6.283;
                    float rr = 0.70 + 0.24 * Hash(float2(k + 0.3, s + 1.7));
                    float rad = 0.025 + 0.05 * Hash(float2(s + 3.1, k + 0.9));
                    d = min(d, length(q - float2(cos(a), sin(a)) * rr) - rad);
                }
                return d;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float room = RoomLight(i.wpos);               // (before the clips: derivatives)
                float2 q = i.p;
                float side = _PrintInfo.y >= 0 ? 1.0 : -1.0;
                q.x *= side;                                  // right and left feet are mirror images
                float amount = saturate(_PrintInfo.z);
                float d = _PrintInfo.x > 1.5 ? Blot(q, _PrintInfo.w) : _PrintInfo.x > 0.5 ? Paw(q, 1.0) : Shoe(q, 1.0);

                // soft edge (anti-aliased with the pixel's size)
                float aa = max(fwidth(d), 0.004);
                float shape = 1.0 - smoothstep(-aa, aa, d);
                clip(shape - 0.001);

                // breaks up into patches as the foot runs out of blood; each patch is solid blood
                float n = 0.65 * Noise(q * 4.0 + _PrintInfo.w * 17.0) + 0.35 * Noise(q * 11.0 + _PrintInfo.w * 5.3);
                float cover = smoothstep(0.0, 0.08, n - (0.95 - amount));
                clip(cover - 0.01);

                // The same blood as the pools: a thin film's scarlet (blood gathers a little darker
                // at the rim), darkening as it oxidises, then drying to a stain's dark red, on the
                // pools' clock (Drying speed).
                float3 base = _CFColor.rgb;
                float age = max(0.0, _Time.y - _PrintAge.x) * _PrintAge.y;
                float rim = smoothstep(-0.09, -0.01, d);
                float3 fresh = base * 1.12 * lerp(1.0, 0.88, saturate(age)) * lerp(1.0, 0.9, rim);
                float3 dried = Browned(base, float3(0.75, 1.3, 1.0)) * lerp(1.0, 0.85, rim);
                float3 col = lerp(fresh, dried, saturate(age * 1.5 - 0.3)) * _CFTint.x * room;
                float alpha = shape * cover * saturate(_CFTint.w);
                fixed4 c = fixed4(col, alpha);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
