using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// The room a brain leaves behind on the face of a cut, as a mesh (no Unity types but V3, so it can be tested
/// alone): the part of the game's own cut face that has to go ("punch"), the skull's inside behind it, and a torn
/// lip round its edge. All in the space the cut face is given in.
/// </summary>
internal sealed class SkullHollow
{
    internal struct Vtx { public V3 P, N; public float Deep, Kind; }           // Kind: 0 punch, 1 wall, 2 lip, 3 what is left of the brain
    internal struct Plane { public V3 P, N; }
    internal struct Egg { public V3 C, S; }

    public readonly List<Vtx> V = new();
    public readonly List<int> T = new();
    public float Area;                  // of the hole (m2)
    private readonly List<Vtx> a = new(), b = new();

    private const int Round = 56, Down = 18;

    // face: the cut face's triangles (three points each); cut: its plane, N out of the flesh; others: the other
    // cuts through the same piece, nothing of it lies outside them; eggs: the shapes the brain filled; down: which way
    // what is left of the brain lies, left: how much of it (0 none .. 1 a lot)
    public static SkullHollow Make(List<V3> face, Plane cut, List<Plane> others, List<Egg> eggs, float seed, V3 down = default, float left = 0f)
    {
        V3 n = cut.N, o = default;
        bool any = false;
        foreach (var e in eggs)
        {
            V3 s2 = new(e.S.x * e.S.x * n.x, e.S.y * e.S.y * n.y, e.S.z * e.S.z * n.z);
            float h = Dot(cut.P - e.C, n), q = Dot(s2, n);
            if (h * h >= q * 0.97f) continue;                                   // the cut misses this one
            o = e.C + s2 * (h / q);                                              // the middle of its slice
            any = true;
            break;
        }
        if (!any) return null;
        var r = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, new V3(0f, 1f, 0f)) : Cross(n, new V3(1f, 0f, 0f)));
        var t = Cross(r, n);
        var m = new SkullHollow();

        // the wall: from the middle of the slice outwards, in every direction there is behind it
        var w = new V3[(Down + 1) * Round];
        for (int j = 0; j <= Down; j++)
        {
            float el = MathF.PI * 0.5f * j / Down, c = MathF.Cos(el), s = MathF.Sin(el);
            for (int i = 0; i < Round; i++)
            {
                float az = 2f * MathF.PI * i / Round;
                var d = r * (c * MathF.Cos(az)) + t * (c * MathF.Sin(az)) - n * s;
                float far = Far(eggs, o, d);
                var p = o + d * far;
                // the bone is uneven: shallow dents and ridges, and the edge is torn
                var q = p * 100f + new V3(seed * 31f, seed * 17f, seed * 7f);
                // (only ever outwards, into the bone: what the skull held must not be left standing round the edge)
                float f = 0.028f * (Noise(q * 0.42f) - 1f) + 0.014f * (Noise(q * 1.1f) - 1f) + (j == 0 ? 0.010f * (Noise(q * 2.7f) - 1f) : 0f);
                w[j * Round + i] = o + d * (far * (1f - f));
            }
        }
        var wn = new V3[w.Length];
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Round; i++)
            {
                int i1 = (i + 1) % Round, p0 = j * Round + i, p1 = j * Round + i1, p2 = p0 + Round, p3 = p1 + Round;
                var f = Cross(w[p1] - w[p0], w[p2] - w[p0]) + Cross(w[p3] - w[p1], w[p2] - w[p1]);
                var mid = (w[p0] + w[p3]) * 0.5f;
                if (Dot(f, o - mid) < 0f) f *= -1f;
                wn[p0] += f; wn[p1] += f; wn[p2] += f; wn[p3] += f;
            }
        V3 low = default;
        for (int i = 0; i < Round; i++) low += wn[Down * Round + i];
        for (int i = 0; i < Round; i++) wn[Down * Round + i] = low;
        Vtx Wall(int k) => new() { P = w[k], N = Unit(wn[k]), Deep = Math.Max(0f, Dot(o - w[k], n)), Kind = 1f };
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Round; i++)
            {
                int i1 = (i + 1) % Round, p0 = j * Round + i, p1 = j * Round + i1, p2 = p0 + Round, p3 = p1 + Round;
                m.Tri(Wall(p0), Wall(p2), Wall(p1), others);
                if (j < Down - 1) m.Tri(Wall(p1), Wall(p2), Wall(p3), others);
            }

        if (left > 0f) m.Remains(o, r, t, n, others, eggs, down, left, seed);

        // the lip: a torn edge lying on the face round the hole, its inner side turned down into it
        for (int i = 0; i < Round; i++)
        {
            int i1 = (i + 1) % Round;
            void Edge(int k, out Vtx inner, out Vtx top, out Vtx outer)
            {
                var d = Unit(w[k] - o);
                d = Unit(d - n * Dot(d, n));
                float u = Noise(w[k] * 210f + new V3(seed * 9f, 0f, 0f)), g = Noise(w[k] * 95f + new V3(0f, seed * 5f, 0f));
                float high = 0.0010f + 0.0016f * g, wide = 0.0030f + 0.0050f * u * g;
                inner = new Vtx { P = w[k] - n * 0.002f, N = Unit(d * -1f + n * 0.3f), Deep = 0.002f, Kind = 2f };
                top = new Vtx { P = w[k] + d * 0.0008f + n * high, N = Unit(n - d * 0.5f), Deep = 0f, Kind = 2f };
                outer = new Vtx { P = w[k] + d * wide + n * 0.0002f, N = Unit(n + d * 0.35f), Deep = 0f, Kind = 2f };
            }
            Edge(i, out var a0, out var a1, out var a2);
            Edge(i1, out var b0, out var b1, out var b2);
            m.Tri(a0, b0, a1, others); m.Tri(b0, b1, a1, others);
            m.Tri(a1, b1, a2, others); m.Tri(b1, b2, a2, others);
        }

        // the hole itself: what of the game's face lies inside the edge, wedge by wedge
        float ox = 0f, oy = 0f;
        for (int k = 0; k + 2 < face.Count; k += 3)
        {
            float lx = 9f, ly = 9f, hx = -9f, hy = -9f;
            for (int j = 0; j < 3; j++)
            {
                var d = face[k + j] - o;
                float x = Dot(d, r), y = Dot(d, t);
                lx = Math.Min(lx, x); ly = Math.Min(ly, y); hx = Math.Max(hx, x); hy = Math.Max(hy, y);
            }
            for (int i = 0; i < Round; i++)
            {
                V3 d0 = w[i] - o, d1 = w[(i + 1) % Round] - o;
                float x0 = Dot(d0, r), y0 = Dot(d0, t), x1 = Dot(d1, r), y1 = Dot(d1, t);
                if (Math.Max(ox, Math.Max(x0, x1)) < lx || Math.Min(ox, Math.Min(x0, x1)) > hx || Math.Max(oy, Math.Max(y0, y1)) < ly || Math.Min(oy, Math.Min(y0, y1)) > hy) continue;
                m.a.Clear();
                for (int j = 0; j < 3; j++) m.a.Add(new Vtx { P = face[k + j], N = n });
                var inside = o + (d0 + d1) * 0.33f;
                m.Cut(o, Cross(d0, n), inside); m.Cut(o, Cross(d1, n), inside); m.Cut(w[i], Cross(d1 - d0, n), inside);
                for (int j = 1; j + 1 < m.a.Count; j++)
                {
                    float ar = Cross(m.a[j].P - m.a[0].P, m.a[j + 1].P - m.a[0].P).magnitude * 0.5f;
                    if (ar < 1e-9f) continue;
                    m.Area += ar;
                    m.Add(m.a[0]); m.Add(m.a[j]); m.Add(m.a[j + 1]);
                }
            }
        }
        return m.Area > 2e-4f ? m : null;
    }

    // What stayed in the skull when the rest came out: torn lumps of brain, most of it lying in the lower half, scraps
    // stuck on higher up. A second skin inside the wall, which dips behind it where there is nothing.
    private void Remains(V3 o, V3 r, V3 t, V3 n, List<Plane> others, List<Egg> eggs, V3 down, float left, float seed)
    {
        const int Ro = 104, Do = 34;
        var p = new V3[(Do + 1) * Ro];
        var on = new bool[p.Length];
        var pn = new V3[p.Length];
        V3 s0 = new(seed * 41f, seed * 23f + 5f, seed * 67f), s1 = new(9f - seed * 13f, seed * 51f, 3f + seed * 29f);
        // how much lies where, smoothed: torn brain is soft, it has no corners
        var lies = new float[p.Length];
        for (int j = 0; j <= Do; j++)
        {
            float el = MathF.PI * 0.5f * j / Do, c = MathF.Cos(el), s = MathF.Sin(el);
            for (int i = 0; i < Ro; i++)
            {
                float az = 2f * MathF.PI * i / Ro;
                var d = r * (c * MathF.Cos(az)) + t * (c * MathF.Sin(az)) - n * s;
                float low = Dot(d, down), x = 0.55f * Noise(d * 2.1f + s0) + 0.45f * Noise(d * 4.6f + s1) + 0.24f * low + 0.16f * s + (left - 0.5f) * 0.45f - 0.10f;
                lies[j * Ro + i] = Step01(0.38f, 0.82f, x);
            }
        }
        var was = new float[p.Length];
        for (int go = 0; go < 4; go++)
        {
            (was, lies) = (lies, was);
            for (int j = 0; j <= Do; j++)
                for (int i = 0; i < Ro; i++)
                {
                    int up = Math.Max(j - 1, 0) * Ro, at = j * Ro, dn = Math.Min(j + 1, Do) * Ro, i0 = (i + Ro - 1) % Ro, i1 = (i + 1) % Ro;
                    lies[at + i] = 0.30f * was[at + i] + 0.2f * (was[at + i0] + was[at + i1]) + 0.15f * (was[up + i] + was[dn + i]);
                }
        }
        for (int j = 0; j <= Do; j++)
        {
            float el = MathF.PI * 0.5f * j / Do, c = MathF.Cos(el), s = MathF.Sin(el);
            for (int i = 0; i < Ro; i++)
            {
                float az = 2f * MathF.PI * i / Ro;
                var d = r * (c * MathF.Cos(az)) + t * (c * MathF.Sin(az)) - n * s;
                float far = Far(eggs, o, d);
                var w = o + d * far;
                float much = lies[j * Ro + i];
                // (its torn top is uneven; its own folds go through the lumps that are still whole)
                float lump = Noise(w * 42f + s1) - 0.5f, fold = 1f - Step01(0f, 0.34f, MathF.Abs(Noise(w * 88f + s0) - 0.5f) * 2f), crumb = Noise(w * 190f + s0) - 0.5f;
                float th = Math.Min(far * 0.62f, 0.052f) * much + (0.013f * lump - 0.0040f * fold + 0.0022f * crumb) * Step01(0f, 0.3f, much) - 0.0065f * (1f - Step01(0f, 0.10f, much));
                // never out through the cut
                th = Math.Min(th, 0.006f + 0.046f * Step01(0f, 0.30f, s));
                int k = j * Ro + i;
                p[k] = o + d * (far - th) - n * (j < 3 ? 0.0012f * (3 - j) : 0f);
                on[k] = th > -0.004f;
            }
        }
        for (int j = 0; j < Do; j++)
            for (int i = 0; i < Ro; i++)
            {
                int i1 = (i + 1) % Ro, p0 = j * Ro + i, p1 = j * Ro + i1, p2 = p0 + Ro, p3 = p1 + Ro;
                var f = Cross(p[p1] - p[p0], p[p2] - p[p0]) + Cross(p[p3] - p[p1], p[p2] - p[p1]);
                if (Dot(f, o - (p[p0] + p[p3]) * 0.5f) < 0f) f *= -1f;
                pn[p0] += f; pn[p1] += f; pn[p2] += f; pn[p3] += f;
            }
        V3 end = default;
        for (int i = 0; i < Ro; i++) end += pn[Do * Ro + i];
        for (int i = 0; i < Ro; i++) pn[Do * Ro + i] = end;
        Vtx At(int k) => new() { P = p[k], N = Unit(pn[k]), Deep = Math.Max(0f, Dot(o - p[k], n)), Kind = 3f };
        // (nothing to clip it by: its points can be shared)
        var id = others.Count == 0 ? new int[p.Length] : null;
        void Put(int a0, int b0, int c0)
        {
            if (id == null) { Tri(At(a0), At(b0), At(c0), others); return; }
            foreach (int k in stackalloc int[] { a0, b0, c0 }) { if (id[k] == 0) { V.Add(At(k)); id[k] = V.Count; } T.Add(id[k] - 1); }
        }
        for (int j = 0; j < Do; j++)
            for (int i = 0; i < Ro; i++)
            {
                int i1 = (i + 1) % Ro, p0 = j * Ro + i, p1 = j * Ro + i1, p2 = p0 + Ro, p3 = p1 + Ro;
                if (!(on[p0] || on[p1] || on[p2] || on[p3])) continue;
                Put(p0, p2, p1);
                if (j < Do - 1) Put(p1, p2, p3);
            }
    }
    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }

    private void Add(Vtx v) { T.Add(V.Count); V.Add(v); }

    // how far along d (from inside) until it is out of all of them
    private static float Far(List<Egg> eggs, V3 o, V3 d)
    {
        float t = 0f;
        for (int k = 0; k < 4; k++)
        {
            float best = 0f;
            var p = o + d * t;
            foreach (var e in eggs)
            {
                V3 q = p - e.C;
                V3 u = new(q.x / e.S.x, q.y / e.S.y, q.z / e.S.z), v = new(d.x / e.S.x, d.y / e.S.y, d.z / e.S.z);
                float A = Dot(v, v), B = Dot(u, v), C = Dot(u, u) - 1f, D = B * B - A * C;
                if (C >= 1e-4f || D <= 0f) continue;
                best = Math.Max(best, (-B + MathF.Sqrt(D)) / A);
            }
            if (best < 1e-5f) break;
            t += best;
        }
        return Math.Clamp(t, 0.002f, 0.2f);
    }

    // a triangle, less what lies outside the other cuts
    private void Tri(Vtx x, Vtx y, Vtx z, List<Plane> others)
    {
        a.Clear();
        a.Add(x); a.Add(y); a.Add(z);
        foreach (var q in others) if (a.Count > 0) Cut(q.P, q.N * -1f, q.P - q.N);
        for (int j = 1; j + 1 < a.Count; j++) { Add(a[0]); Add(a[j]); Add(a[j + 1]); }
    }

    // keeps the side of the plane (p, n) where `inside` is
    private void Cut(V3 p, V3 n, V3 inside)
    {
        if (Dot(inside - p, n) < 0f) n *= -1f;
        b.Clear();
        for (int i = 0; i < a.Count; i++)
        {
            Vtx x = a[i], y = a[(i + 1) % a.Count];
            float dx = Dot(x.P - p, n), dy = Dot(y.P - p, n);
            if (dx >= 0f) b.Add(x);
            if (dx >= 0f != dy >= 0f)
            {
                float s = dx / (dx - dy);
                b.Add(new Vtx { P = x.P + (y.P - x.P) * s, N = x.N + (y.N - x.N) * s, Deep = x.Deep + (y.Deep - x.Deep) * s, Kind = x.Kind });
            }
        }
        a.Clear();
        a.AddRange(b);
    }

    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(Dot(a, a)); return l > 1e-12f ? a * (1f / l) : new V3(0f, 1f, 0f); }
    private static float Hash(int x, int y, int z)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + z * 2147483647));
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xffff) / 65535f;
    }
    internal static float Noise(V3 p)
    {
        int x = (int)MathF.Floor(p.x), y = (int)MathF.Floor(p.y), z = (int)MathF.Floor(p.z);
        float u = p.x - x, v = p.y - y, w = p.z - z;
        u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v); w = w * w * (3f - 2f * w);
        float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(Hash(x, y, z), Hash(x + 1, y, z), u), L(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), u), v),
                 L(L(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), u), L(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), u), v), w);
    }
}
}
