// (161) see MapLitFog.shader
half4 _FogCol, _FogUp;
float4 _FogMin, _FogMax, _FogSun;           // (162) _FogSun: towards the sun (level), w how much of _FogSunC the fog takes there
half4 _FogSunC;
float4 _FogG0, _FogG1, _FogG2, _FogG3, _FogG4, _FogG5, _FogG6, _FogG7;
half4 _FogC0, _FogC1, _FogC2, _FogC3, _FogC4, _FogC5, _FogC6, _FogC7;

// what a lamp at g.xyz lights of the fog along the line of sight from t0 to t1 (light falling off with the distance squared: this is its exact sum)
half3 FogLamp(float4 g, half4 c, float3 o, float3 d, float t0, float t1)
{
    float3 q = o - g.xyz;
    float b = dot(q, d);
    float h = sqrt(max(dot(q, q) - b * b, g.w * g.w));
    float s = (atan((t1 + b) / h) - atan((t0 + b) / h)) / h;
    return c.rgb * s * exp(-_FogMin.w * max(-b, 0.0) * 0.8);
}

void MapFog(Input IN, SurfaceOutputMap s, inout fixed4 color)
{
    float3 o = _WorldSpaceCameraPos, v = IN.worldPos - o;
    float len = max(length(v), 1e-3);
    float3 d = v / len;
    // the part of the way inside the building: [a, b]
    float3 inv = 1.0 / (abs(d) < 1e-5 ? 1e-5 : d);
    float3 t0 = (_FogMin.xyz - o) * inv, t1 = (_FogMax.xyz - o) * inv, lo = min(t0, t1), hi = max(t0, t1);
    float a = clamp(max(max(lo.x, lo.y), lo.z), 0.0, len), b = clamp(min(min(hi.x, hi.y), hi.z), 0.0, len);
    if (b < a) a = b = len;
    float before = a, after = len - b, way = before + after;
    if (way > 0.01 && _FogMin.w > 0.0)
    {
        // thicker near the ground (a layer ~1.3 m deep)
        float y0 = max(o.y + 0.2, 0.0) / 1.3, y1 = max(IN.worldPos.y + 0.2, 0.0) / 1.3, dy = y1 - y0;
        float low = abs(dy) < 1e-3 ? exp(-y0) : (exp(-y0) - exp(-y1)) / dy;
        // drifting: two layers of slow noise where the way goes
        float mid = before > after ? min(before * 0.5, 9.0) : b + min(after * 0.5, 9.0);
        float3 p = o + d * mid;
        float n = SpNoise(p * 0.16 + float3(_Time.y * 0.05, 0.0, _Time.y * 0.021)) * 0.65 + SpNoise(p * 0.43 + float3(-_Time.y * 0.07, _Time.y * 0.02, 3.7)) * 0.35;
        float amount = way * (_FogMin.w * (0.72 + 0.56 * n) + _FogMax.w * low * (0.35 + 1.3 * n));
        float T = exp(-amount);
        #ifdef UNITY_PASS_FORWARDADD
        color.rgb *= T;
        #else
        half3 f = lerp(_FogCol.rgb, _FogUp.rgb, saturate(d.y * 1.6 + 0.12));
        float side = saturate(0.5 + 0.5 * dot(d.xz, _FogSun.xz) / max(length(d.xz), 1e-3));
        f = lerp(f, _FogSunC.rgb, _FogSun.w * side * side * side * saturate(1.0 - d.y * 1.3));
        float u0 = before > after ? 0.0 : b, u1 = before > after ? before : len;
        half3 g = FogLamp(_FogG0, _FogC0, o, d, u0, u1) + FogLamp(_FogG1, _FogC1, o, d, u0, u1) + FogLamp(_FogG2, _FogC2, o, d, u0, u1) + FogLamp(_FogG3, _FogC3, o, d, u0, u1)
                + FogLamp(_FogG4, _FogC4, o, d, u0, u1) + FogLamp(_FogG5, _FogC5, o, d, u0, u1) + FogLamp(_FogG6, _FogC6, o, d, u0, u1) + FogLamp(_FogG7, _FogC7, o, d, u0, u1);
        color.rgb = color.rgb * T + f * (1.0 - T) + g * (0.6 + 0.8 * n);
        #endif
    }
}