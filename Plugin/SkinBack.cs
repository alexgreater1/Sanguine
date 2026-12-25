using System;
using System.Collections.Generic;

namespace CarlFlow;

/// <summary>
/// (177) His own skin once more, a hair's breadth under the game's, on the last hand's breadth before a cut or torn end.
/// Owner: "Cut off limbs seem hollow", "cutting him in half ... he appears hollow". His skin is ~1600 triangles, up to
/// 17 cm across: those that lie across a cut, or were drawn from one piece to the other, are left out whole (the game's cut
/// mesh, FlowCore.Apart.cs), and through the windows that left one looked in at the inside of his skin. What is missing there
/// is now closed by this: his skin from when he was whole, cut off at the same plane. Each point lies between the corners of
/// the game's triangle it is part of (At, K): bent over a joint that stays as flat as the game draws it (bent by the points' own
/// weights it bulged out of his elbows).
/// Only maths: made on a thread, tried out in the editor's bench (a copy: Editor/TempSkinBack.cs).
/// </summary>
internal sealed class SkinBack
{
    // which bones a point of his skin goes with (up to four)
    internal struct Hold
    {
        public int A, B, C, D; public float Wa, Wb, Wc, Wd;
        public float Of(int b) => (A == b ? Wa : 0f) + (B == b ? Wb : 0f) + (C == b ? Wc : 0f) + (D == b ? Wd : 0f);
    }
    internal struct Cut { public V3 P, N; }                  // N out of what stays

    public readonly List<V3> P = new(), N = new(), Sk = new();       // Sk: its place on the game's skin map, z = 1 if known
    public readonly List<float> Into = new();                // how far it lies under his skin (m)
    public readonly List<int> Main = new();                  // the bone that holds most of it
    public readonly List<int> T = new();
    public struct Corner { public V3 P, N; public Hold H; }
    public readonly List<Corner> Corners = new();            // the game's own points of his skin there
    public readonly List<(int A, int B, int C)> At = new();  // each point: between which of them ..
    public readonly List<V3> K = new();                      // .. how much of each
    public int[] Others = Array.Empty<int>();                // the bones that go their own way and hold some of it
    public V3[] Seams = Array.Empty<V3>();                   // .. where that is

    private struct Pt { public V3 P, N, K; public V2 Uv; public float Lost; public int A, B, C; }
    private static V3 Unit(V3 v) { float l = v.magnitude; return l > 1e-9f ? v * (1f / l) : default; }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static Pt Between(in Pt a, in Pt b, float k)
    {
        Pt r;
        r.P = a.P + (b.P - a.P) * k; r.N = a.N + (b.N - a.N) * k;
        r.Uv = new V2(a.Uv.x + (b.Uv.x - a.Uv.x) * k, a.Uv.y + (b.Uv.y - a.Uv.y) * k);
        r.K = a.K + (b.K - a.K) * k; r.Lost = a.Lost + (b.Lost - a.Lost) * k; r.A = a.A; r.B = a.B; r.C = a.C;
        return r;
    }

    // p, n, uv, hold: his whole skin, three a triangle, in the space the cut c, o (out of what stays) is in; reach: how far
    // the cut's edge is from its middle; deep: how far back it goes; kind of each bone: 0 with the end's own, 1 on its own way,
    // 2 not wanted (another limb beside it); others: his other cut ends on the same piece
    public static SkinBack Make(List<V3> p, List<V3> n, List<V2> uv, Hold[] hold, V3 c, V3 o, float reach, float deep, int[] kind, List<Cut> others, float fine)
    {
        int tris = p.Count / 3;
        float side = reach * 1.45f + 0.04f, span = deep + side + 0.20f;
        int Kind(int b) => b >= 0 && b < kind.Length ? kind[b] : 0;
        int MainOf(in Hold h) { int m = h.A; float w = h.Wa; if (h.Wb > w) { m = h.B; w = h.Wb; } if (h.Wc > w) { m = h.C; w = h.Wc; } if (h.Wd > w) m = h.D; return m; }
        // those that lie near, by the points they share
        var near = new List<int>();
        var at = new Dictionary<(int, int, int), int>();
        var ids = new List<int>();
        for (int t = 0; t < tris; t++)
        {
            int i = t * 3;
            V3 m = (p[i] + p[i + 1] + p[i + 2]) * (1f / 3f) - c;
            if (Dot(m, m) > span * span) continue;
            float e0 = Dot(p[i] - c, o), e1 = Dot(p[i + 1] - c, o), e2 = Dot(p[i + 2] - c, o);
            if (Math.Min(e0, Math.Min(e1, e2)) >= 0f || Math.Max(e0, Math.Max(e1, e2)) <= -deep) continue;
            var off = m - o * Dot(m, o);
            if (off.magnitude > side + 0.05f) continue;
            if (Kind(MainOf(hold[i])) == 2 && Kind(MainOf(hold[i + 1])) == 2 && Kind(MainOf(hold[i + 2])) == 2) continue;
            near.Add(t);
            for (int k = 0; k < 3; k++)
            {
                var q = p[i + k];
                var key = ((int)MathF.Round(q.x * 4000f), (int)MathF.Round(q.y * 4000f), (int)MathF.Round(q.z * 4000f));
                if (!at.TryGetValue(key, out int id)) { id = at.Count; at[key] = id; }
                ids.Add(id);
            }
        }
        if (near.Count == 0) return null;
        // grown back from those the cut goes through
        var have = new bool[near.Count];
        var lit = new bool[at.Count];
        bool any = false;
        for (int j = 0; j < near.Count; j++)
        {
            int i = near[j] * 3;
            float lo = 9f, hi = -9f, wide = 9f;
            for (int k = 0; k < 3; k++)
            {
                V3 d = p[i + k] - c, d2 = p[i + (k + 1) % 3] - c;
                float e = Dot(d, o), f = Dot(d2, o);
                lo = Math.Min(lo, e); hi = Math.Max(hi, e);
                if ((e > 0f) == (f > 0f)) continue;
                var x = d + (d2 - d) * (e / (e - f));
                wide = Math.Min(wide, x.magnitude);
            }
            if (lo > 0f || hi < -0.004f || (hi > 0f && wide > reach * 1.3f + 0.025f)) continue;
            if (hi <= 0f && ((p[i] + p[i + 1] + p[i + 2]) * (1f / 3f) - c).magnitude > reach * 1.3f + 0.05f) continue;
            have[j] = any = true;
            for (int k = 0; k < 3; k++) lit[ids[j * 3 + k]] = true;
        }
        if (!any) return null;
        for (int pass = 0; pass < 40; pass++)
        {
            bool grew = false;
            for (int j = 0; j < near.Count; j++)
            {
                if (have[j] || !(lit[ids[j * 3]] || lit[ids[j * 3 + 1]] || lit[ids[j * 3 + 2]])) continue;
                have[j] = grew = true;
                for (int k = 0; k < 3; k++) lit[ids[j * 3 + k]] = true;
            }
            if (!grew) break;
        }
        // the other bones that hold some of it
        var share = new Dictionary<int, float>();
        void Count(int b, float w) { if (w > 0f && Kind(b) == 1) { share.TryGetValue(b, out float s); share[b] = s + w; } }
        for (int j = 0; j < near.Count; j++) if (have[j]) for (int k = 0; k < 3; k++) { var h = hold[near[j] * 3 + k]; Count(h.A, h.Wa); Count(h.B, h.Wb); Count(h.C, h.Wc); Count(h.D, h.Wd); }
        var best = new List<int>(share.Keys);
        best.Sort((x, y) => share[y].CompareTo(share[x]));
        if (best.Count > 8) best.RemoveRange(8, best.Count - 8);
        var r = new SkinBack { Others = best.ToArray(), Seams = new V3[best.Count] };
        var seamW = new float[best.Count];
        var corners = new Dictionary<int, int>();             // (by place, and the bones there: the same all round)
        int CornerOf(int i, int id)
        {
            if (corners.TryGetValue(id, out int k)) return k;
            corners[id] = k = r.Corners.Count;
            r.Corners.Add(new Corner { P = p[i], N = n[i], H = hold[i] });
            return k;
        }
        Pt PtOf(int i, int e, int a, int b, int d)
        {
            var h = hold[i];
            var q = new Pt { P = p[i], N = n[i], Uv = uv != null ? uv[i] : default, K = new V3(e == 0 ? 1f : 0f, e == 1 ? 1f : 0f, e == 2 ? 1f : 0f), A = a, B = b, C = d };
            void Put(int bone, float w) { if (w > 0f && Kind(bone) != 0 && best.IndexOf(bone) < 0) q.Lost += w; }
            Put(h.A, h.Wa); Put(h.B, h.Wb); Put(h.C, h.Wc); Put(h.D, h.Wd);
            return q;
        }
        // cut off at the cut, at his other cuts and at the back; made of small pieces, as the game's bends
        var points = new Dictionary<(int, int, int, int, int), int>();
        int PointOf(in Pt q)
        {
            var key = ((int)MathF.Round(q.P.x * 8000f), (int)MathF.Round(q.P.y * 8000f), (int)MathF.Round(q.P.z * 8000f), (int)MathF.Round(q.Uv.x * 2000f), (int)MathF.Round(q.Uv.y * 2000f));
            if (points.TryGetValue(key, out int v)) return v;
            v = points[key] = r.P.Count;
            var nn = Unit(q.N);
            float under = -Dot(q.P - c, o), s = Math.Clamp((under - 0.022f) / 0.022f, 0f, 1f);
            // (under the skin our torn end carries down over his: deeper there)
            float into = 0.0048f + (0.0018f - 0.0048f) * (s * s * (3f - 2f * s));
            r.P.Add(q.P - nn * into); r.N.Add(nn); r.At.Add((q.A, q.B, q.C)); r.K.Add(q.K); r.Into.Add(into);
            r.Main.Add(MainOf(r.Corners[q.K.x >= q.K.y && q.K.x >= q.K.z ? q.A : q.K.y >= q.K.z ? q.B : q.C].H));
            r.Sk.Add(uv != null ? new V3(q.Uv.x, q.Uv.y, 1f) : default);
            return v;
        }
        void Small(in Pt a, in Pt b, in Pt d, int depth)
        {
            float ab = (a.P - b.P).sqrMagnitude, bd = (b.P - d.P).sqrMagnitude, da = (d.P - a.P).sqrMagnitude, most = Math.Max(ab, Math.Max(bd, da));
            if (most > fine * fine && depth < 14)
            {
                // (always at the middle of an edge that is too long: the triangle beside it splits it at the same place)
                if (most == ab) { var m = Between(a, b, 0.5f); Small(a, m, d, depth + 1); Small(m, b, d, depth + 1); }
                else if (most == bd) { var m = Between(b, d, 0.5f); Small(a, b, m, depth + 1); Small(a, m, d, depth + 1); }
                else { var m = Between(d, a, 0.5f); Small(a, b, m, depth + 1); Small(m, b, d, depth + 1); }
                return;
            }
            if ((a.Lost + b.Lost + d.Lost) / 3f > 0.15f) return;
            int x = PointOf(a), y = PointOf(b), z = PointOf(d);
            if (x == y || y == z || z == x) return;
            if (Dot(Cross(b.P - a.P, d.P - a.P), a.N + b.N + d.N) < 0f) (y, z) = (z, y);
            r.T.Add(x); r.T.Add(y); r.T.Add(z);
        }
        var poly = new List<Pt>();
        var next = new List<Pt>();
        void Clip(V3 at0, V3 way)
        {
            next.Clear();
            for (int k = 0; k < poly.Count; k++)
            {
                Pt a = poly[k], b = poly[(k + 1) % poly.Count];
                float e = Dot(a.P - at0, way), f = Dot(b.P - at0, way);
                if (e <= 0f) next.Add(a);
                if ((e <= 0f) != (f <= 0f)) next.Add(Between(a, b, e / (e - f)));
            }
            (poly, next) = (next, poly);
        }
        for (int j = 0; j < near.Count; j++)
        {
            if (!have[j]) continue;
            int i = near[j] * 3;
            poly.Clear();
            int c0 = CornerOf(i, ids[j * 3]), c1 = CornerOf(i + 1, ids[j * 3 + 1]), c2 = CornerOf(i + 2, ids[j * 3 + 2]);
            for (int k = 0; k < 3; k++) poly.Add(PtOf(i + k, k, c0, c1, c2));
            Clip(c - o * 0.0015f, o);
            if (poly.Count > 2) Clip(c - o * deep, o * -1f);
            if (others != null) foreach (var q in others) if (poly.Count > 2) Clip(q.P - q.N * 0.0015f, q.N);
            for (int k = 1; k + 1 < poly.Count; k++) Small(poly[0], poly[k], poly[k + 1], 0);
        }
        if (r.T.Count < 12) return null;
        // where it changes from its own bone to each of the others (they count as one piece while that stays together)
        foreach (var v in r.Corners)
            for (int s = 0; s < best.Count; s++)
            {
                float k = v.H.Of(best[s]), q = k * (1f - k) + 1e-4f * k;
                r.Seams[s] += v.P * q; seamW[s] += q;
            }
        for (int s = 0; s < best.Count; s++) r.Seams[s] = seamW[s] > 1e-6f ? r.Seams[s] * (1f / seamW[s]) : c;
        return r;
    }

    // Where it all is with his joints as they are: corner(i) = where the game's own point is now, and the way out of him there
    public void Posed(Func<int, (V3 P, V3 N)> corner, float[] dent, V3[] into, V3[] normals)
    {
        var c = new (V3 P, V3 N)[Corners.Count];
        for (int i = 0; i < c.Length; i++) c[i] = corner(i);
        for (int v = 0; v < P.Count; v++)
        {
            var (a, b, d) = At[v];
            var k = K[v];
            var n = Unit(c[a].N * k.x + c[b].N * k.y + c[d].N * k.z);
            // (a little deeper still where he is dented: the game moves his skin in towards the bone, not straight in)
            float deep = Into[v] + (dent != null && dent[v] > 0.0005f ? dent[v] * 1.08f + 0.0015f : 0f);
            into[v] = c[a].P * k.x + c[b].P * k.y + c[d].P * k.z - n * deep;
            normals[v] = n;
        }
    }

    // another cut made later through what it covers: what lies past it goes. false = nothing is left
    public bool Trim(V3 at, V3 n)
    {
        var keep = new List<int>(T.Count);
        for (int i = 0; i + 2 < T.Count; i += 3)
        {
            if (Dot(P[T[i]] - at, n) > 0f || Dot(P[T[i + 1]] - at, n) > 0f || Dot(P[T[i + 2]] - at, n) > 0f) continue;
            keep.Add(T[i]); keep.Add(T[i + 1]); keep.Add(T[i + 2]);
        }
        bool less = keep.Count != T.Count;
        if (less) { T.Clear(); T.AddRange(keep); }
        return T.Count >= 12;
    }
}
