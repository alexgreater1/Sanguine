// (181) Snow that gives way: the ski town's snow lies up to ~30 cm deep over hard ground, and what presses into it goes down in it (FlowCore.Snow.Deep.cs). Shared by the map's
// snow (SanguineMaps/Shaders/MapSnow.shader), the blood on it and its old stains, so that all three lie at the same height.
// _CFSnowTex: how far it is pressed, 0..1 of its depth there, over _CFSnowRect (x0, z0, 1 / width, 1 / depth). _CFSnowDeep: r = its surface's height (m), g = its depth (m),
// over _CFSnowDeepRect. _CFSnowDeepK = 1 while bodies really sink in it, else nothing is moved
#ifndef CARLFLOW_SNOWDEEP
#define CARLFLOW_SNOWDEEP
sampler2D _CFSnowTex, _CFSnowDeep;
float4 _CFSnowRect, _CFSnowDeepRect;
float _CFSnowOn, _CFSnowDeepK;

float SnowMark(float2 xz) { return tex2Dlod(_CFSnowTex, float4((xz - _CFSnowRect.xy) * _CFSnowRect.zw, 0, 0)).r; }

// how far (m) the surface lies lower at xz where the snow is `deep` (m): less than 0 right beside a track, where what was pressed out of it stands up
float SnowDown(float2 xz, float deep)
{
    // (183: in deep banks nothing narrow stands or stays open: a hand's print half a metre down left spikes between shafts. What stands up beside a track is no higher than in 30 cm of it)
    float m = SnowMark(xz), wide = saturate((deep - 0.20) / 0.35), r = 1.0 + 0.6 * wide;
    float a = SnowMark(xz + float2(0.075, 0) * r) + SnowMark(xz - float2(0.075, 0) * r) + SnowMark(xz + float2(0.038, 0.065) * r) + SnowMark(xz - float2(0.038, 0.065) * r)
            + SnowMark(xz + float2(0.038, -0.065) * r) + SnowMark(xz - float2(0.038, -0.065) * r);
    m = lerp(m, (2.0 * m + a) / 8.0, wide);
    if (wide > 0.0)
    {
        float2 q = float2(0.15, 0.15) * r; float b = SnowMark(xz + q) + SnowMark(xz - q) + SnowMark(xz + float2(q.x, -q.y)) + SnowMark(xz - float2(q.x, -q.y));
        m = lerp(m, (m * 4.0 + b) / 8.0, wide * 0.7);
    }
    return deep * m - min(deep, 0.30) * 0.42 * saturate(a / 6.0 - m) * (1.0 - m);
}
float2 SnowTopDeep(float2 xz) { return tex2Dlod(_CFSnowDeep, float4((xz - _CFSnowDeepRect.xy) * _CFSnowDeepRect.zw, 0, 0)).rg; }
// 1 where w lies on the snow itself, 0 on what stands on it (a bench, a log, a kerb)
float OnTheSnow(float3 w) { return _CFSnowDeepK > 0.5 ? step(abs(w.y - SnowTopDeep(w.xz).x), 0.10) : 1.0; }
#endif