// (147) Editor only (MapTex.Sky): paints a daytime sky once into a picture, strip by strip: clear blue over a pale horizon and a layer of
// cumulus ray-marched with light marched towards the sun. Worked out in linear light, written as gamma. Alpha = the sun's light that gets
// through there (the map's sky shader, MapSkyDay, draws the sun's disc itself and hides it by this).
Shader "Hidden/SanguineMaps/SkyPaint"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 4.0
            #include "UnityCG.cginc"

            float4 _ToSun, _Strip;
            float _Dusk;                                                            // (162) 1: the sun going down

            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * f * (f * (f * 6 - 15) + 10);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            float Fbm(float3 p, int oct)
            {
                float s = 0, a = 0.5, t = 0;
                for (int i = 0; i < oct; i++) { s += a * Noise(p); t += a; p = p * 2.03 + float3(17.1, 3.7, 9.2); a *= 0.5; }
                return s / t;
            }

            static const float Base = 1100, Top = 2300;
            // water at p (metres): heaps with flat undersides, billowing upwards
            float Dens(float3 p, int oct)
            {
                float h = saturate((p.y - Base) / (Top - Base));
                float field = Fbm(float3(p.xz / 3400.0, 2.3), 3);                // where there are clouds
                float tall = Fbm(float3(p.xz / 1500.0, 8.1), 2);
                float shape = Fbm(p / 620.0, oct);
                float under = smoothstep(0.0, 0.07, h), over = 1 - smoothstep(0.25 + 0.7 * tall, 0.45 + 0.8 * tall, h);
                float d = (field - 0.515 - 0.012 * _Dusk) * 3.4 + (shape - 0.5) * 1.75 - h * 0.35;
                return saturate(d * 2.2) * under * over;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = _Strip.xy + i.uv * _Strip.zw;
                float az = (uv.x - 0.5) * 2 * UNITY_PI, el = pow(saturate(uv.y), 1.6) * UNITY_PI * 0.5;
                float3 d = float3(sin(az) * cos(el), sin(el), cos(az) * cos(el));
                float3 s = normalize(_ToSun.xyz);
                float mu = dot(d, s), up = saturate(d.y);

                // clear air
                float3 zen = float3(0.055, 0.155, 0.41), hor = float3(0.44, 0.58, 0.74);
                float3 sky = lerp(hor, zen, 1 - exp(-up * 3.6));
                sky += float3(1.0, 0.86, 0.66) * (0.05 * pow(saturate(mu), 6) + 0.30 * pow(saturate(mu), 90) + 0.6 * pow(saturate(mu), 900));
                sky = lerp(sky, float3(0.60, 0.68, 0.75), exp(-up * 15) * 0.65);       // town haze low down

                // the sun going down: gold round it, mauve the other way, a deep blue overhead
                float2 dh = normalize(d.xz + 1e-6), sh = normalize(s.xz);
                float side = 0.5 + 0.5 * dot(dh, sh), side2 = side * side;
                float3 horD = lerp(float3(0.235, 0.160, 0.215), float3(1.02, 0.400, 0.095), side2 * side), midD = lerp(float3(0.150, 0.125, 0.215), float3(0.50, 0.225, 0.150), side2);
                if (_Dusk > 0)
                {
                    float3 q = lerp(horD, midD, 1 - exp(-up * 9.0));
                    q = lerp(q, float3(0.030, 0.062, 0.165), 1 - exp(-up * 2.7));
                    q += float3(1.25, 0.50, 0.14) * (0.09 * pow(saturate(mu), 5) + 0.30 * pow(saturate(mu), 40) + 0.7 * pow(saturate(mu), 500));
                    sky = lerp(sky, q, _Dusk);
                }

                float T = 1; float3 L = 0; float far = 0, wsum = 0;
                if (d.y > 0.012)
                {
                    float t0 = Base / d.y, t1 = Top / d.y;
                    t1 = min(t1, t0 + 9000);
                    const int steps = 90;
                    float dt = (t1 - t0) / steps, t = t0 + dt * Hash(float3(uv * 4096, 1.7));
                    float3 sunCol = lerp(float3(1.0, 0.955, 0.88) * 3.1, float3(1.0, 0.40, 0.145) * 2.9, _Dusk);
                    float g = 0.55; float hg = (1 - g * g) / (4 * UNITY_PI * pow(1 + g * g - 2 * g * mu, 1.5)) * 3.2 + 0.62;
                    [loop] for (int k = 0; k < steps; k++, t += dt)
                    {
                        if (T < 0.01 || t0 > 60000) break;
                        float3 p = d * t;
                        float c = Dens(p, 6);
                        if (c <= 0.003) continue;
                        // how deep it lies in cloud towards the sun
                        float tau = 0;
                        [loop] for (int q = 1; q <= 7; q++) tau += Dens(p + s * (55.0 * q * (1 + 0.18 * q)), 4) * 55.0 * (1 + 0.36 * q);
                        float lit = exp(-tau * 0.0085) * 0.86 + exp(-tau * 0.0016) * 0.17;
                        float powder = 1 - 0.55 * exp(-c * 5.0);
                        float hh = saturate((p.y - Base) / (Top - Base));
                        float3 amb = lerp(lerp(float3(0.30, 0.355, 0.43), float3(0.62, 0.74, 0.92), hh), lerp(float3(0.105, 0.080, 0.125), float3(0.150, 0.150, 0.265), hh), _Dusk);
                        float3 col = sunCol * lit * hg * powder * 0.42 + amb * 0.72;
                        float a = 1 - exp(-c * dt * 0.020);
                        L += T * a * col; far += T * a * t; wsum += T * a;
                        T *= 1 - a;
                    }
                }
                far = wsum > 1e-4 ? far / wsum : 0;
                // distant clouds fade into the haze
                float hz = 1 - exp(-max(far - 3000, 0) / 11000.0);
                float3 cl = wsum > 1e-4 ? L / wsum : 0;
                cl = lerp(cl, lerp(lerp(hor, float3(0.72, 0.78, 0.84), 0.5), horD * 0.95, _Dusk), hz * 0.85);
                float A = (1 - T) * smoothstep(0.012, 0.06, d.y);
                float3 o = lerp(sky, cl, A);
                o = 1 - exp(-o * 1.55);                                                  // a soft shoulder: white clouds keep their shape
                return float4(pow(saturate(o), 1 / 2.2), 1 - A);
            }
            ENDCG
        }
    }
}
