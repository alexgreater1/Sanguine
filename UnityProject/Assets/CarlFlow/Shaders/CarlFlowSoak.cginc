// (128) Surfaces that soak blood up (FlowCore.Soak.cs; the test map's floors, SurfaceMap.cs): up to 8 boxes, each one kind of surface.
// _CFSoakK = (zones, strength, the kind outside them, 0); _CFSoakA0-7 = (min x, min z, max x, max z); _CFSoakB0-7 = (min y, max y, kind, 0).
// Kinds: 1 carpet, 2 varnished planks (they run along x, a seam every 1/7 m of z), 3 raw plywood (its grain along z), 4 rough concrete,
// 5 tiles (grout every 2/7 m both ways), 6 soil, 7 metal plate (soaks nothing), 8 snow (178: _CFSoakK.z = a kind that lies everywhere but in the boxes:
// the ski town's ground; its boxes are the houses, of kind 0). Seams and grout lie on world multiples of their spacing
// (the map's squares start on whole 2 m, its textures' uv is the world position), so nothing per zone is needed but its kind.
// The kind is worked out per VERTEX in the surface shader (SoakAt in its fragment crashed the surface shader's preprocessor, as HeatAt did)
// and per cell in the sim. All branchless (FXC chokes on early returns and if-chains in what a [branch] calls).
#ifndef CARLFLOW_SOAK
#define CARLFLOW_SOAK

float4 _CFSoakK;
float4 _CFSoakA0, _CFSoakA1, _CFSoakA2, _CFSoakA3, _CFSoakA4, _CFSoakA5, _CFSoakA6, _CFSoakA7;
float4 _CFSoakB0, _CFSoakB1, _CFSoakB2, _CFSoakB3, _CFSoakB4, _CFSoakB5, _CFSoakB6, _CFSoakB7;

#include "CarlFlowSnowDeep.cginc"
#define SOAK_PLANK (1.0 / 7.0)
#define SOAK_TILE (2.0 / 7.0)

float2 SoakOne(float3 w, float4 a, float4 b, float on)
{
    float is = step(a.x, w.x) * step(w.x, a.z) * step(a.y, w.z) * step(w.z, a.w) * step(b.x, w.y) * step(w.y, b.y) * on;
    return float2(is * b.z, is);
}

// the kind of surface at w, 0 = none (zones don't overlap: the sum is the one it is in)
float SoakAt(float3 w)
{
    float n = _CFSoakK.x;
    float2 k = SoakOne(w, _CFSoakA0, _CFSoakB0, step(0.5, n)) + SoakOne(w, _CFSoakA1, _CFSoakB1, step(1.5, n))
         + SoakOne(w, _CFSoakA2, _CFSoakB2, step(2.5, n)) + SoakOne(w, _CFSoakA3, _CFSoakB3, step(3.5, n))
         + SoakOne(w, _CFSoakA4, _CFSoakB4, step(4.5, n)) + SoakOne(w, _CFSoakA5, _CFSoakB5, step(5.5, n))
         + SoakOne(w, _CFSoakA6, _CFSoakB6, step(6.5, n)) + SoakOne(w, _CFSoakA7, _CFSoakB7, step(7.5, n));
    return k.x + _CFSoakK.z * (1.0 - saturate(k.y)) * OnTheSnow(w);      // (181: benches and logs don't soak as snow)
}

float SoakIs(float kind, float k) { return step(abs(kind - k), 0.5); }

// how far (m) from the nearest line of a set `every` m apart, counted from the world's origin
float SoakLine(float x, float every) { return abs(frac(x / every + 0.5) - 0.5) * every; }

// (how fast it soaks liquid up (m/s), how much it holds (m of blood), how what it holds wicks through it along x and z (m^2/s))
// at world x / z. Planks soak only at their seams and tiles only at the grout, `wide` m either side of the line (a cell: half of one)
float4 SoakP(float kind, float2 xz, float wide)
{
    float k1 = SoakIs(kind, 1), k2 = SoakIs(kind, 2), k3 = SoakIs(kind, 3), k4 = SoakIs(kind, 4), k5 = SoakIs(kind, 5), k6 = SoakIs(kind, 6), k8 = SoakIs(kind, 8);
    float seam = k2 * step(SoakLine(xz.y, SOAK_PLANK), wide);
    float gx = k5 * step(SoakLine(xz.x, SOAK_TILE), wide), gz = k5 * step(SoakLine(xz.y, SOAK_TILE), wide);
    float grout = max(gx, gz);
    // (129, owner: too much and too fast, soil most: rates ~1/3 (soil 1/25), what each holds 2/5 (soil 3 mm, was 20); wicking half as far)
    float rate = k1 * 0.0004 + seam * 0.00025 + k3 * 0.00012 + k4 * 0.00004 + grout * 0.0002 + k6 * 0.00012 + k8 * 0.00016;
    float cap  = k1 * 0.0025 + seam * 0.0012  + k3 * 0.0006  + k4 * 0.0003  + grout * 0.0008 + k6 * 0.003 + k8 * 0.0035;
    float2 D = k1 * float2(1.5e-5, 1.5e-5) + seam * float2(1.5e-5, 0.0) + k3 * float2(0.2e-5, 1.2e-5) + k4 * float2(2.5e-6, 2.5e-6)
             + float2(gz * 1.2e-5, gx * 1.2e-5) + (k6 * 1.5e-6 + k8 * 5.0e-6).xx;
    float s = _CFSoakK.y;
    return float4(rate * s, cap * max(s, 0.25), D * s);
}

#endif
