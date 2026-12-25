using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// (172) A stretch of him frozen through and smashed (FlowCore.Frost.cs): a rounded block (a limb: a tapering cylinder; else a ball) broken into angular
/// pieces round places strewn in it, each with its own flat faces. What a face shows goes by how deep under his skin it lies there: uv.x = 0 at his skin .. 1
/// in the middle, uv.y = 1 on his skin itself, 2 where there is no bone in the middle (CarlFlowChunkBody.cginc, kind 6). No Unity types.
/// </summary>
internal static class IceShards
{
    public sealed class Shard { public V3 Mid; public float Size; public TornHead.Part Mesh; }
    private sealed class Face { public readonly List<V3> P = new(); public bool Skin; public V3 N; }

    // r0 / r1: how thick it is at its lower and upper end, half: half as long as it is (along y); half 0 = a ball of r0
    public static List<Shard> Break(float r0, float r1, float half, bool bone, int pieces, int seed)
    {
        var rnd = new Random(seed);
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        bool ball = half <= 0f;
        float R = Math.Max(r0, r1), tall = ball ? R : half;
        // ---- the whole of it, as planes (n . p <= d)
        var hull = new List<(V3 N, float D, bool Skin)>();
        if (ball)
        {
            for (int i = 0; i < 46; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / 46f, q = MathF.Sqrt(1f - y * y), a = i * 2.3999632f;
                hull.Add((new V3(MathF.Cos(a) * q, y, MathF.Sin(a) * q), R * 0.985f, true));
            }
        }
        else
        {
            const int Sides = 18;
            float slope = (r0 - r1) / (2f * half), l = MathF.Sqrt(1f + slope * slope);
            for (int i = 0; i < Sides; i++) { float a = i * 6.2831853f / Sides; hull.Add((new V3(MathF.Cos(a) / l, slope / l, MathF.Sin(a) / l), (r0 + r1) * 0.5f / l, true)); }
            // (its ends broken across, not square)
            hull.Add((Unit(new V3(Fr(-0.22f, 0.22f), 1f, Fr(-0.22f, 0.22f))), half, false));
            hull.Add((Unit(new V3(Fr(-0.22f, 0.22f), -1f, Fr(-0.22f, 0.22f))), half, false));
        }
        // ---- the places it breaks round
        var at = new List<V3>();
        for (int tries = 0; at.Count < pieces && tries < pieces * 60; tries++)
        {
            float a = Fr(0f, 6.2831853f), q = R * MathF.Sqrt(Fr(0.02f, 1f)), y = Fr(-tall, tall);
            var p = new V3(MathF.Cos(a) * q, y, MathF.Sin(a) * q);
            if (ball && p.magnitude > R) continue;
            float gap = R * 0.75f * MathF.Pow(12f / Math.Max(pieces, 4), 0.33f) * (1f - tries / (pieces * 60f));
            bool near = false;
            foreach (var o in at) if ((o - p).magnitude < gap) near = true;
            if (!near) at.Add(p);
        }
        var made = new List<Shard>();
        for (int i = 0; i < at.Count; i++)
        {
            var body = Box(R * 1.6f + tall * 1.6f);
            foreach (var (n, d, sk) in hull) Clip(body, n, d, sk);
            for (int j = 0; j < at.Count && body.Count > 0; j++)
            {
                if (j == i) continue;
                var n = Unit(at[j] - at[i]);
                // (not quite half way, each pair the same from both sides)
                float off = (((i * 31 + j * 31) * 0.618034f + (i ^ j) * 0.37f) % 1f - 0.5f) * 0.16f * (i < j ? 1f : -1f);
                Clip(body, n, Dot(n, at[i] + (at[j] - at[i]) * (0.5f + off)), false);
            }
            if (body.Count < 4) continue;
            V3 mid = default; int many = 0;
            foreach (var f in body) foreach (var p in f.P) { mid += p; many++; }
            mid = mid * (1f / many);
            float size = 0f;
            foreach (var f in body) foreach (var p in f.P) size = Math.Max(size, (p - mid).magnitude);
            if (size < R * 0.10f) continue;
            var m = new TornHead.Part();
            foreach (var f in body)
                for (int k = 1; k + 1 < f.P.Count; k++) Split(f.P[0], f.P[k], f.P[k + 1], f, 0);
            void Split(V3 a, V3 b, V3 c, Face f, int deep)
            {
                float ab = (b - a).magnitude, bc = (c - b).magnitude, ca = (a - c).magnitude;
                if (deep < 7 && Math.Max(ab, Math.Max(bc, ca)) > R * 0.16f)
                {
                    if (ab >= bc && ab >= ca) { var h = (a + b) * 0.5f; Split(a, h, c, f, deep + 1); Split(h, b, c, f, deep + 1); }
                    else if (bc >= ca) { var h = (b + c) * 0.5f; Split(a, b, h, f, deep + 1); Split(a, h, c, f, deep + 1); }
                    else { var h = (c + a) * 0.5f; Split(a, b, h, f, deep + 1); Split(h, b, c, f, deep + 1); }
                    return;
                }
                if (Dot(Cross(b - a, c - a), f.N) < 0f) (b, c) = (c, b);
                m.T.Add(Put(a, f)); m.T.Add(Put(b, f)); m.T.Add(Put(c, f));
            }
            int Put(V3 p, Face f)
            {
                float r = ball ? R : Math.Max(r0 + (r1 - r0) * Math.Clamp((p.y + half) / (2f * half), 0f, 1f), 1e-3f), far = ball ? p.magnitude : MathF.Sqrt(p.x * p.x + p.z * p.z);
                int q = m.Add((p - mid) * (1f / size), Math.Clamp(1f - far / r, 0f, 1f), f.Skin ? 1f : bone ? 0f : 2f, 0f, 1f);
                m.N[q] = f.N;
                return q;
            }
            made.Add(new Shard { Mid = mid, Size = size, Mesh = m });
        }
        return made;
    }

    private static List<Face> Box(float s)
    {
        var o = new List<Face>();
        for (int ax = 0; ax < 3; ax++)
            for (int d = -1; d <= 1; d += 2)
            {
                V3 A(float a, float b) => ax == 0 ? new V3(d * s, a, b) : ax == 1 ? new V3(a, d * s, b) : new V3(a, b, d * s);
                var f = new Face { N = ax == 0 ? new V3(d, 0, 0) : ax == 1 ? new V3(0, d, 0) : new V3(0, 0, d) };
                f.P.Add(A(-s, -s)); f.P.Add(A(s, -s)); f.P.Add(A(s, s)); f.P.Add(A(-s, s));
                o.Add(f);
            }
        return o;
    }
    // what lies past the plane cut off, the face there closed
    private static void Clip(List<Face> body, V3 n, float d, bool skin)
    {
        var rim = new List<V3>();
        for (int i = body.Count - 1; i >= 0; i--)
        {
            var f = body[i];
            var kept = new List<V3>();
            for (int k = 0; k < f.P.Count; k++)
            {
                V3 a = f.P[k], b = f.P[(k + 1) % f.P.Count];
                float da = Dot(n, a) - d, db = Dot(n, b) - d;
                if (da <= 0f) kept.Add(a);
                if (da < 0f && db > 0f || da > 0f && db < 0f) { var x = a + (b - a) * (da / (da - db)); kept.Add(x); rim.Add(x); }
                else if (da == 0f) rim.Add(a);
            }
            if (kept.Count < 3) { body.RemoveAt(i); continue; }
            f.P.Clear(); f.P.AddRange(kept);
        }
        if (rim.Count < 3) return;
        V3 mid = default;
        foreach (var p in rim) mid += p;
        mid = mid * (1f / rim.Count);
        V3 e1 = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, new V3(0f, 1f, 0f)) : Cross(n, new V3(1f, 0f, 0f))), e2 = Cross(n, e1);
        rim.Sort((a, b) => MathF.Atan2(Dot(a - mid, e2), Dot(a - mid, e1)).CompareTo(MathF.Atan2(Dot(b - mid, e2), Dot(b - mid, e1))));
        var cap = new Face { N = n, Skin = skin };
        foreach (var p in rim) if (cap.P.Count == 0 || (p - cap.P[^1]).magnitude > 1e-5f) cap.P.Add(p);
        if (cap.P.Count >= 3) body.Add(cap);
    }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = a.magnitude; return l > 1e-9f ? a * (1f / l) : new V3(0f, 1f, 0f); }
}
}