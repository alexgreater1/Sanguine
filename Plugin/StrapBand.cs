using System;
using System.Collections.Generic;

namespace CarlFlow;

/// <summary>
/// (170) A strap pulled tight over somebody lying on a table (owner: "The straps around his legs are a bit big"): given how high he is across the table where it goes over
/// him, the band lies along the outline a taut strap takes (the hull of him and of the slits in the table beside him), with its buckle on one side.
/// Nothing of the game's or Unity's in here: the bench uses this very file (TempStrapBand.cs).
/// </summary>
internal sealed class StrapBand
{
    public readonly List<V3> P = new(), N = new();
    public readonly List<V2> Uv = new();
    public readonly List<int> Band = new(), Buckle = new();
    public float Wide, High;                                  // of the loop, m

    /// <param name="prof">across the table (m), and how high over its top he is there (m)</param>
    /// <param name="half">half the strap's width</param>
    /// <param name="side">which way the first of prof goes; along: down the table; up</param>
    public static StrapBand Make(List<(float S, float Y)> prof, float half, V3 at, V3 side, V3 along, V3 up, float thick = 0.005f, float off = 0.003f)
    {
        if (prof == null || prof.Count < 3) return null;
        var pts = new List<(float S, float Y)>(prof);
        pts.Sort((a, b) => a.S.CompareTo(b.S));
        float lo = pts[0].S, hi = pts[^1].S;
        if (hi - lo < 0.03f) return null;
        pts.Insert(0, (lo - 0.010f, -0.035f));                // (down into the slits beside him)
        pts.Add((hi + 0.010f, -0.035f));
        // the hull over him, from one side to the other
        var h = new List<(float S, float Y)>();
        foreach (var p in pts)
        {
            while (h.Count >= 2 && (h[^1].S - h[^2].S) * (p.Y - h[^2].Y) - (h[^1].Y - h[^2].Y) * (p.S - h[^2].S) >= 0f) h.RemoveAt(h.Count - 1);
            h.Add(p);
        }
        // evenly spaced, its corners a little rounded
        float len = 0f;
        for (int i = 1; i < h.Count; i++) len += Far(h[i - 1], h[i]);
        const int M = 44;
        var q = new (float S, float Y)[M + 1];
        int k = 1; float gone = 0f;
        for (int i = 0; i <= M; i++)
        {
            float w = len * i / M;
            while (k < h.Count - 1 && gone + Far(h[k - 1], h[k]) < w) { gone += Far(h[k - 1], h[k]); k++; }
            float d = Math.Max(Far(h[k - 1], h[k]), 1e-5f), u = Math.Clamp((w - gone) / d, 0f, 1f);
            q[i] = (h[k - 1].S + (h[k].S - h[k - 1].S) * u, h[k - 1].Y + (h[k].Y - h[k - 1].Y) * u);
        }
        var n = new (float S, float Y)[M + 1];
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 0; i <= M; i++)
            {
                if (pass == 0)
                {
                    var a = q[Math.Max(i - 1, 0)]; var b = q[Math.Min(i + 1, M)];
                    float l = Math.Max(Far(a, b), 1e-6f);
                    n[i] = (-(b.Y - a.Y) / l, (b.S - a.S) / l);
                }
            }
            if (pass == 0) continue;
            var was = ((float S, float Y)[])n.Clone();
            for (int i = 1; i < M; i++)
            {
                float x = was[i - 1].S + 2f * was[i].S + was[i + 1].S, y = was[i - 1].Y + 2f * was[i].Y + was[i + 1].Y, l = Math.Max(MathF.Sqrt(x * x + y * y), 1e-6f);
                n[i] = (x / l, y / l);
            }
        }
        var r = new StrapBand { Wide = hi - lo + 0.02f };
        foreach (var p in h) r.High = Math.Max(r.High, p.Y);
        V3 At(int i, float a, float o) => at + side * (q[i].S + n[i].S * o) + up * (q[i].Y + n[i].Y * o) + along * a;
        V3 Nor(int i) => side * n[i].S + up * n[i].Y;
        for (int i = 0; i < M; i++)
        {
            float v0 = len * i / M / 0.05f, v1 = len * (i + 1) / M / 0.05f;
            r.Quad(r.Band, At(i, -half, off + thick), At(i + 1, -half, off + thick), At(i + 1, half, off + thick), At(i, half, off + thick), Nor(i), Nor(i + 1), Nor(i + 1), Nor(i), v0, v1);
            var i0 = Nor(i) * -1f; var i1 = Nor(i + 1) * -1f;
            r.Quad(r.Band, At(i, -half, off), At(i + 1, -half, off), At(i + 1, half, off), At(i, half, off), i0, i1, i1, i0, v0, v1);
            foreach (float s in new[] { -1f, 1f })
                r.Quad(r.Band, At(i, s * half, off), At(i + 1, s * half, off), At(i + 1, s * half, off + thick), At(i, s * half, off + thick), along * s, along * s, along * s, along * s, v0, v1);
        }
        // the buckle: a frame of steel round the strap, a third of the way over, its tongue across
        int c = (int)(M * 0.30f);
        V3 mid = At(c, 0f, off + thick + 0.0015f), bn = Nor(c), bt = V3.Cross(bn, along);
        float bw = half + 0.007f, bl = 0.019f;
        r.Box(mid, along, bt, bn, new V3(-bw, bl - 0.006f, -0.002f), new V3(bw, bl, 0.004f));
        r.Box(mid, along, bt, bn, new V3(-bw, -bl, -0.002f), new V3(bw, -bl + 0.006f, 0.004f));
        r.Box(mid, along, bt, bn, new V3(-bw, -bl, -0.002f), new V3(-bw + 0.006f, bl, 0.004f));
        r.Box(mid, along, bt, bn, new V3(bw - 0.006f, -bl, -0.002f), new V3(bw, bl, 0.004f));
        r.Box(mid, along, bt, bn, new V3(-0.003f, -bl, 0f), new V3(0.003f, bl + 0.004f, 0.006f));
        return r;
    }
    private static float Far((float S, float Y) a, (float S, float Y) b) => MathF.Sqrt((a.S - b.S) * (a.S - b.S) + (a.Y - b.Y) * (a.Y - b.Y));

    private void Quad(List<int> to, V3 a, V3 b, V3 c, V3 d, V3 na, V3 nb, V3 nc, V3 nd, float v0, float v1)
    {
        int o = P.Count;
        P.Add(a); P.Add(b); P.Add(c); P.Add(d);
        N.Add(na); N.Add(nb); N.Add(nc); N.Add(nd);
        Uv.Add(new V2(0f, v0)); Uv.Add(new V2(0f, v1)); Uv.Add(new V2(1f, v1)); Uv.Add(new V2(1f, v0));
        // (wound so that it faces the way its normals go: Unity's front is clockwise)
        bool ok = V3.Dot(V3.Cross(b - a, c - a), na + nc) > 0f;
        if (ok) to.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 }); else to.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
    }
    private void Box(V3 o, V3 x, V3 y, V3 z, V3 a, V3 b)
    {
        V3 At(float i, float j, float k) => o + x * i + y * j + z * k;
        for (int s = 0; s < 2; s++)
        {
            float f = s == 0 ? -1f : 1f, px = s == 0 ? a.x : b.x, py = s == 0 ? a.y : b.y, pz = s == 0 ? a.z : b.z;
            Quad(Buckle, At(px, a.y, a.z), At(px, b.y, a.z), At(px, b.y, b.z), At(px, a.y, b.z), x * f, x * f, x * f, x * f, 0f, 1f);
            Quad(Buckle, At(a.x, py, a.z), At(b.x, py, a.z), At(b.x, py, b.z), At(a.x, py, b.z), y * f, y * f, y * f, y * f, 0f, 1f);
            Quad(Buckle, At(a.x, a.y, pz), At(b.x, a.y, pz), At(b.x, b.y, pz), At(a.x, b.y, pz), z * f, z * f, z * f, z * f, 0f, 1f);
        }
    }
}