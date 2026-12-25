using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// A broken bone sticking out of him (151, owner: "we should have our own compound fractures instead of using the base games"): a snapped shaft, its
/// break slanting and splintered, hollow with marrow in it, the meat it tore through drawn up round its foot, strips of it and sinews still on it.
/// Along +Z: z = 0 deep in him, z = skin where it comes out through his skin, z = skin + stick its tip. No Unity types but V3, so it can be tested alone.
/// The points say what they are as a torn head's do (TornHead.Part.Add: kind 1 meat, 2 bone, 3 where it broke, 5 a shred; CarlFlowTorn.cginc).
/// </summary>
internal static class OpenBone
{
    public static TornHead.Part Make(float r, float skin, float stick, float seed)
    {
        var m = new TornHead.Part();
        var rnd = new Random((int)(seed * 99991f) + 401);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float s1 = seed * 43f + 11f, len = skin + stick;
        float Loop(float a, float f, float s) => Noise(new V3(MathF.Cos(a) * f + s, MathF.Sin(a) * f + s * 1.7f, s * 0.37f));
        V3 Dir(float a) => new(MathF.Cos(a), MathF.Sin(a), 0f);

        // ---- the shaft: hardly bent, a little out of round, thicker towards one side (a ridge along it)
        const int Sides = 48, Up = 16, Down = 7, Plug = 5;
        float slant = F(0f, 6.2831853f), steep = Math.Min(r * F(1.5f, 3.2f), stick * 0.55f), ridge = F(0f, 6.2831853f), bend = F(-0.05f, 0.05f) * stick;
        V3 side = Dir(F(0f, 6.2831853f));
        int cracks = 7 + rnd.Next(5);
        var ca = new float[cracks + 1];
        var ch = new float[cracks + 1];
        for (int k = 0; k < cracks; k++) { ca[k] = (k + F(-0.38f, 0.38f)) / cracks * 6.2831853f; ch[k] = F(-1f, 1f); }
        // (one or two long splinters)
        for (int k = 0, n = 1 + rnd.Next(2); k < n; k++) ch[rnd.Next(cracks)] = F(1.5f, 2.4f);
        ca[cracks] = ca[0] + 6.2831853f; ch[cracks] = ch[0];
        V3 Mid(float z) { float f = Math.Clamp((z - skin) / Math.Max(stick, 0.005f), 0f, 1f); return side * (bend * f * f) + new V3(0f, 0f, z); }
        float Rad(float a, float z)
        {
            float d = MathF.Abs(a - ridge) % 6.2831853f;
            d = Math.Min(d, 6.2831853f - d);
            return r * (0.90f + 0.14f * MathF.Exp(-d * d * 2.6f) + 0.12f * (Loop(a, 1.2f, s1) - 0.5f) + 0.05f * (Noise(new V3(a * 2f, z * 160f, s1)) - 0.5f));
        }
        var outer = new int[Sides * (Up + 1)];
        var inner = new int[Sides * Down];
        var plug = new int[Sides * Plug];
        var tops = new float[Sides];
        float lowest = 9f;
        for (int i = 0; i < Sides; i++)
        {
            float a = 6.2831853f * i / Sides, z = a < ca[0] ? a + 6.2831853f : a, jag = 0f;
            for (int k = 0; k < cracks; k++) if (z >= ca[k] && z <= ca[k + 1]) { float t = (z - ca[k]) / Math.Max(ca[k + 1] - ca[k], 1e-4f); jag = ch[k] + (ch[k + 1] - ch[k]) * t; break; }
            float top = len - steep * (0.5f - 0.5f * MathF.Cos(a - slant)) + Math.Min(r * 0.62f, stick * 0.22f) * jag + r * 0.16f * (Loop(a, 11f, s1 + 60f) - 0.5f);
            tops[i] = Math.Clamp(top, skin + 0.25f * stick, len + stick * 0.35f);
            lowest = Math.Min(lowest, tops[i]);
        }
        float floor = Math.Max(lowest - r * 0.9f, skin * 0.6f);
        for (int i = 0; i < Sides; i++)
        {
            float a = 6.2831853f * i / Sides, top = tops[i];
            var d = Dir(a);
            for (int k = 0; k <= Up; k++)
            {
                float f = k / (float)Up, z = top * f;
                // (a splinter thins towards its point)
                float thin = 1f - 0.10f * Step01(top - r * 0.8f, top, z) * Step01(lowest, lowest + r * 1.5f, z);
                outer[i * (Up + 1) + k] = m.Add(Mid(z) + d * (Rad(a, z) * thin), 2f, top - z, 0f, 0.55f + 0.45f * Step01(skin - 0.006f, skin + 0.006f, z));
            }
            for (int k = 0; k < Down; k++)
            {
                // (over the wall's broken edge, then down inside to the marrow)
                float f = Math.Max(0, k - 1) / (Down - 2f), wall = k == 0 ? 0.985f : 0.70f - 0.08f * f, z = k == 0 ? top : top - r * 0.10f + r * 0.20f * (Loop(a, 13f, s1 + 80f) - 0.5f) * (1f - f) + (floor - top) * f;
                inner[i * Down + k] = m.Add(Mid(z) + d * (Rad(a, z) * wall), k <= 1 ? 3f : 3.2f, 0.0004f * k, 0f, 1f - 0.55f * f);
            }
            for (int k = 0; k < Plug; k++)
            {
                float f = k / (Plug - 1f);
                plug[i * Plug + k] = m.Add(Mid(floor) + d * (r * 0.64f * (1f - f)) + new V3(0f, 0f, r * (0.05f + 0.75f * f * Noise(new V3(a * 0.8f, f * 3f, s1 + 5f)))), 1f, 0.012f, 0f, 0.45f);
            }
            if (i % 12 == 0) m.Tips.Add(Mid(top) + d * r);
        }
        TornHead.Sheet(m, outer, Sides, Up + 1, null, true);
        TornHead.Sheet(m, inner, Sides, Down, null, true);
        TornHead.Sheet(m, plug, Sides, Plug, null, true);

        // ---- the meat it came through, drawn up round it: a ragged collar, higher on one side, thin at its edge
        const int Collar = 7;
        var cuff = new int[Sides * Collar];
        float higher = F(0f, 6.2831853f);
        for (int i = 0; i < Sides; i++)
        {
            float a = 6.2831853f * i / Sides, on = 0.5f + 0.5f * MathF.Cos(a - higher);
            float h = stick * (0.05f + 0.34f * on * on + 0.30f * Step01(0.45f, 0.85f, Loop(a, 3.4f, s1 + 30f)) + 0.12f * (Loop(a, 9f, s1 + 33f) - 0.5f));
            h = Math.Clamp(h, 0.0006f, Math.Max(tops[i] - skin - r * 0.5f, 0.001f));
            for (int k = 0; k < Collar; k++)
            {
                float f = k / (Collar - 1f), z = skin - 0.010f + (h + 0.010f) * f, lump = Noise(new V3(MathF.Cos(a) * 2.6f + s1, MathF.Sin(a) * 2.6f, z * 210f)) - 0.35f;
                float thick = r * (0.34f + 0.42f * lump) * (1f - f * f) + 0.0004f * (1f - f);
                // (its edge a hair into the bone: no gap to look under)
                cuff[i * Collar + k] = m.Add(Mid(z) + Dir(a) * (Rad(a, z) * (k == Collar - 1 ? 0.985f : 1f) + Math.Max(thick, k == Collar - 1 ? 0f : 0.0003f)), 1f, 0.004f + 0.006f * (1f - f), 0f, 0.6f + 0.4f * f);
            }
        }
        TornHead.Sheet(m, cuff, Sides, Collar, null, true);

        // ---- strips of meat and sinews: some lie up along it, some hang off it
        int many = 5 + rnd.Next(4);
        for (int q = 0; q < many; q++)
        {
            float a = F(0f, 6.2831853f), at = q < 3 ? skin + stick * F(0f, 0.2f) : skin + stick * F(0.05f, 0.6f);
            bool along = q % 2 == 0;
            var d = Dir(a);
            V3 p = Mid(at) + d * (Rad(a, at) * 0.97f), way = along ? new V3(d.x * 0.10f, d.y * 0.10f, 1f) : new V3(d.x, d.y, F(-0.3f, 0.4f)), curl = Unit(new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)));
            way = Unit(way);
            float l = along ? stick * F(0.25f, 0.7f) : F(0.008f, 0.026f), r0 = F(0.0009f, 0.0024f);
            const int Rings = 9, Around = 6;
            var ring = new int[Rings * Around];
            for (int k = 0; k < Rings; k++)
            {
                float f = k / (Rings - 1f), rr = r0 * (1.6f - 1.3f * f + 0.5f * MathF.Exp(-((f - 0.82f) / 0.09f) * ((f - 0.82f) / 0.09f))) * (k == Rings - 1 ? 0.08f : 1f);      // (and closed: not cut off flat)
                var x = Unit(Cross(way, MathF.Abs(way.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
                var y = Cross(way, x);
                for (int c = 0; c < Around; c++)
                {
                    float g = 6.2831853f * c / Around;
                    ring[c * Rings + k] = m.Add(p + x * (MathF.Cos(g) * rr) + y * (MathF.Sin(g) * rr * 0.55f), 5f, f * l, along ? 0.25f * f : 0.3f + 0.7f * f, 1f);
                }
                p += way * (l / (Rings - 1f));
                way = Unit(way + curl * (along ? 0.06f : 0.24f));
                if (along) { var flat = new V3(p.x, p.y, 0f); float dist = flat.magnitude, want = Rad(a, p.z) + r0 * 0.4f; if (p.z < lowest && dist > 1e-5f && dist < want) p += flat * ((want - dist) / dist); }
            }
            TornHead.Sheet(m, ring, Around, Rings, null, true);
            if (!along) m.Tips.Add(p);
        }

        // ---- chips of it, broken off and stuck in the meat at its foot
        for (int q = 0, n = 2 + rnd.Next(3); q < n; q++)
        {
            float a = F(0f, 6.2831853f), l = r * F(0.7f, 1.5f), w = r * F(0.16f, 0.30f);
            var d = Dir(a);
            V3 b = new V3(0f, 0f, skin - r * 0.3f) + d * (r * F(0.98f, 1.14f)), up = Unit(new V3(d.x * F(0.05f, 0.35f), d.y * F(0.05f, 0.35f), 1f));      // (against the shaft: farther out they stood in the air beside the hole)
            V3 x = Unit(Cross(up, d)), y = Cross(up, x);
            const int Cs = 5, Rs = 4;
            var id = new int[Cs * Rs];
            for (int c = 0; c < Cs; c++)
                for (int k = 0; k < Rs; k++)
                {
                    float g = 6.2831853f * c / Cs, f = k / (Rs - 1f), rr = w * (k == Rs - 1 ? 0.04f : 1f - 0.45f * f) * F(0.8f, 1.2f);
                    id[c * Rs + k] = m.Add(b + up * (l * f) + x * (MathF.Cos(g) * rr) + y * (MathF.Sin(g) * rr * 0.5f), f > 0.5f ? 3f : 2f, l * (1f - f), 0f, 0.85f);
                }
            TornHead.Sheet(m, id, Cs, Rs, null, true);
        }
        TornHead.Finish(m);
        return m;
    }

    private static float Noise(V3 p) => SkullHollow.Noise(p);
    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6f), 0f, 1f); return t * t * (3f - 2f * t); }
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z); return l > 1e-12f ? a * (1f / l) : new V3(0f, 0f, 1f); }
}

}