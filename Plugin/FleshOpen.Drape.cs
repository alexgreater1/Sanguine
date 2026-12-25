using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// (170) A flap of his skin laid over him as a cloth. Owner: "His ripped off skin still clips into his body". It was only ever worked out
/// over the bit of him round the wound, with him standing straight: over his legs, his arms, or round the side of him it went straight
/// on, and bent with the bones where it hangs on, not with those under it. Now it is worked out where all of him is at that moment (Now,
/// from the game: FlowCore.Open.Pose.cs; the floor or table under him too): it falls, folds over what is there, clings a little.
/// Same points as before, so it can swing there from how it lay (FlowCore.Hanging.cs).
/// (171) Owner: "Skin still clips into him, though. Skin also sticks up diagonally on some parts." It began lying straight on from where it
/// hangs on, through his chin or his arm, and was pushed out on whichever side was nearer; and where his skin folds (his neck, his armpits)
/// what was inside him and what outside was told wrongly, so it leaned on walls that weren't there. Now it begins outside him: as it
/// was held or lay last (Laid), else out from where it hangs on, along whatever is in the way; and SkinDistance counts how often a line
/// goes in and out of him.
/// </summary>
internal sealed partial class FleshOpen
{
    /// <summary>all of him as he is now, in the wound's bone's space; how each other bone of the wound stands to it; what he lies on</summary>
    public sealed class BodyNow
    {
        public List<V3> Tris;
        public float[][] Bones;                              // the wound's other bones (up to 4): 3 rows of 4
        public readonly List<(V3 P, V3 N)> Floors = new();
        public GroundNow Ground;                             // (171) the floors and tables under him
        internal SkinDistance Field;
    }
    /// <summary>(171) how high the floor or the table is, place by place round the wound: a table ends at its edge (it was one endless plane)</summary>
    public sealed class GroundNow
    {
        public V3 O, X, Y, Z;                                // where its middle is, the world's ways, in the wound's bone's space
        public float Step; public int N; public float[] High;      // N x N heights over O along Y (-9: nothing there)
        public float Over(V3 p)
        {
            V3 d = p - O;
            int i = (int)MathF.Round(Dot(d, X) / Step) + N / 2, j = (int)MathF.Round(Dot(d, Z) / Step) + N / 2;
            if (i < 0 || j < 0 || i >= N || j >= N) return 9f;
            float h = High[j * N + i];
            return h < -8f ? 9f : Dot(d, Y) - h;
        }
    }
    /// <summary>(171) how a flap was laid last (in the wound's bone's space, as he was then), and what it is flat</summary>
    public sealed class LaidFlap
    {
        public int FC, FR; public bool Held; public V3[] X, N, Sk; public V2[] Flat; public float[] Th, Sf;
        public long Space;                                   // whose bone's space that is
        public int From, To;                                 // its points in the mesh (.. and the strings that hold on to it come after them)
    }
    public sealed class LaidBox { public volatile LaidFlap Now; }
    public long Space;                                       // (its bone)
    public Func<BodyNow> Now;                                // (null: the bench, him as he was read)
    private BodyNow bodyNow;
    public float DrapeMs, DrapedIn, DrapedMost;              // (the log) how long it took, how deep it lay in him before / after, at most (m)

    // flat: how it is cut (across, along: m), if that isn't how P lies; layer: another flap may lie under it
    private void Drape(int FC, int FR, V3[] P, V3[] Nr, float[] Th, V4[] Wc, float[] Sf, bool held, V2[] flat = null, LaidBox box = null, int layer = 0)
    {
        if (skinP == null || skinP.Count < 30) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        bodyNow ??= Now?.Invoke() ?? new BodyNow { Tris = skinP };
        var body = bodyNow;
        int n = FC * FR;
        // where its points are as he is now (and back again, a strip of it at a time)
        var mats = new float[FC][];
        for (int c = 0; c < FC; c++) mats[c] = Blend(body.Bones, Wc[c]);
        var X = new V3[n];
        for (int i = 0; i < n; i++)
        {
            X[i] = To(mats[i / FR], P[i]);
            if (!float.IsFinite(X[i].x + X[i].y + X[i].z)) return;
        }
        // the lengths in it
        float Len(int a, int b) { if (flat == null || held) return (P[a] - P[b]).magnitude; float x = flat[a].x - flat[b].x, y = flat[a].y - flat[b].y; return MathF.Sqrt(x * x + y * y); }
        var down = new float[n]; var side = new float[n]; var diag = new float[n]; var gag = new float[n]; var arc = new float[n];
        for (int c = 0; c < FC; c++)
            for (int r = 0; r < FR; r++)
            {
                int i = c * FR + r;
                if (r > 0) { down[i] = r == 1 ? (P[i] - P[i - 1]).magnitude : Len(i, i - 1); arc[i] = arc[i - 1] + down[i]; }
                if (c > 0) { side[i] = Len(i, i - FR); if (r > 0) { diag[i] = Len(i, i - FR - 1); gag[i] = Len(i - 1, i - FR); } }
            }
        float longest = 0f;
        for (int c = 0; c < FC; c++) longest = Math.Max(longest, arc[c * FR + FR - 1]);
        if (longest < 0.004f) return;
        if (body.Field == null)
        {
            // (once for all the flaps of this wound: as far as any of them can reach)
            float reach = Math.Max(longest, 0.10f), far = 0f;
            foreach (var s in Pulls) reach = Math.Max(reach, s.Long());
            foreach (var (au, av, ar) in Also) far = Math.Max(far, Math.Max(MathF.Abs(au - cu), MathF.Abs(av - cv)) + ar);
            reach = Math.Min(reach + far, 0.60f) + 0.03f;
            V3 lo = At - new V3(reach, reach, reach), hi = At + new V3(reach, reach, reach), a = new(9e9f, 9e9f, 9e9f), b = a * -1f;
            foreach (var p in body.Tris) { a = new V3(MathF.Min(a.x, p.x), MathF.Min(a.y, p.y), MathF.Min(a.z, p.z)); b = new V3(MathF.Max(b.x, p.x), MathF.Max(b.y, p.y), MathF.Max(b.z, p.z)); }
            lo = new V3(MathF.Max(lo.x, a.x - 0.035f), MathF.Max(lo.y, a.y - 0.035f), MathF.Max(lo.z, a.z - 0.035f)); hi = new V3(MathF.Min(hi.x, b.x + 0.035f), MathF.Min(hi.y, b.y + 0.035f), MathF.Min(hi.z, b.z + 0.035f));
            if (hi.x - lo.x < 0.02f || hi.y - lo.y < 0.02f || hi.z - lo.z < 0.02f) return;
            body.Field = new SkinDistance(body.Tris, lo, hi, 0.0085f);
        }
        var field = body.Field;
        // which way round its skin side is (as it leaves him)
        float vote = 0f;
        V3 NormalAt(int c, int r) => Cross(X[Math.Min(c + 1, FC - 1) * FR + r] - X[Math.Max(c - 1, 0) * FR + r], X[c * FR + Math.Min(r + 1, FR - 1)] - X[c * FR + Math.Max(r - 1, 0)]);
        for (int c = 1; c < FC - 1; c++) for (int r = 1; r < FR; r++) { V3 q = NormalAt(c, r); float l = q.magnitude; if (l > 1e-9f) vote += Dot(q * (1f / l), Way(mats[c], Nr[c * FR + r])) * (r < 6 ? 3f : 1f); }
        float sgn = vote < 0f ? -1f : 1f;
        bool falls = Dot(Down, Down) > 0.5f;
        V3 g = falls ? Unit(Down) * 0.0022f : default;
        // (held in the jaws: the end of it stays there)
        int last = held ? FR - 2 : FR;
        float skinOff = 0.0027f + 0.0012f * layer;
        var gap = new float[n];
        for (int i = 0; i < n; i++) { int r = i % FR; gap[i] = r == 0 ? -1f : Mix1(-0.0035f, skinOff, Step01(0f, 0.008f, arc[i])); }
        float InHim()
        {
            float worst = 0f;
            for (int i = 0; i < n; i++) if (arc[i] > 0.009f) worst = Math.Max(worst, -field.At(X[i], out _));
            return worst;
        }
        // ---- where it begins
        var before = box?.Now;
        bool again = !held && before != null && before.FC == FC && before.FR == FR && before.X.Length == n && before.Space == Space;
        if (again) { for (int i = 0; i < n; i++) if (i % FR >= 2) X[i] = before.X[i]; }
        else if (!held)
        {
            // out from where it hangs on, bending the way it falls, along whatever of him is in the way
            for (int c = 0; c < FC; c++)
            {
                int b0 = c * FR;
                V3 way = Unit(X[b0 + 1] - X[b0]), out0 = Unit(Way(mats[c], Nr[b0 + 1])) * -1f;
                for (int r = 2; r < FR; r++)
                {
                    float l = down[b0 + r], k = Math.Min(l / 0.0045f, 2f);
                    way = Unit(way + out0 * (0.16f * k * MathF.Exp(-arc[b0 + r] / 0.03f)) + g * (90f * k));
                    V3 p = X[b0 + r - 1] + way * l;
                    for (int q = 0; q < 3; q++)
                    {
                        float d = field.At(p, out V3 fn) - gap[b0 + r];
                        if (d >= 0f) break;
                        p += fn * Math.Min(-d, 0.02f);
                        p = X[b0 + r - 1] + Unit(p - X[b0 + r - 1]) * l;
                    }
                    way = Unit(p - X[b0 + r - 1]);
                    X[b0 + r] = p;
                }
            }
        }
        DrapedIn = Math.Max(DrapedIn, InHim());
        var was = (V3[])X.Clone();
        int steps = held ? 26 : again && !before.Held ? 40 : 80;
        for (int s = 0; s < steps; s++)
        {
            // (the last of them without a pull: it lies still)
            float pull = s > steps - 8 ? 0.3f : 1f;
            for (int i = 0; i < n; i++)
            {
                int r = i % FR;
                if (r < 2 || r >= last) continue;
                V3 v = (X[i] - was[i]) * 0.88f;
                float l = v.magnitude;
                if (l > 0.012f) v = v * (0.012f / l);
                was[i] = X[i];
                X[i] += v + g * pull;
            }
            if (s % 6 == 0)
                for (int c = 0; c < FC; c++)
                    for (int r = 1; r < FR; r++)
                    {
                        // (the side with the fat on it towards him: it stands off him by as much as that is thick)
                        int i = c * FR + r;
                        V3 q = NormalAt(c, r);
                        float l = q.magnitude;
                        if (l < 1e-9f) continue;
                        field.At(X[i], out V3 fn);
                        float raw = Math.Clamp(Dot(q * (sgn / l), fn) * 2.5f + 0.5f, 0f, 1f);
                        gap[i] = Mix1(-0.0035f, skinOff + Th[i] * raw, Step01(0f, 0.008f, arc[i]));
                    }
            for (int k = 0; k < 3; k++)
            {
                for (int c = 0; c < FC; c++)
                    for (int r = 1; r < FR; r++)
                    {
                        int i = c * FR + r;
                        Pull(i, i - 1, down[i], 1f, false);
                        if (c > 0)
                        {
                            Pull(i, i - FR, side[i], 0.8f, false);
                            Pull(i, i - FR - 1, diag[i], 0.3f, false); Pull(i - 1, i - FR, gag[i], 0.3f, false);
                        }
                        // (skin with fat on it folds round, not sharply)
                        if (r > 2) Pull(i, i - 3, (down[i] + down[i - 1] + down[i - 2]) * 0.86f, 0.22f, true);
                        if (c > 3) Pull(i, i - 4 * FR, (side[i] + side[i - FR] + side[i - 2 * FR] + side[i - 3 * FR]) * 0.90f, 0.22f, true);
                    }
                Off();
            }
            // never longer than it is, from where it hangs on
            for (int c = 0; c < FC; c++)
                for (int r = 2; r < last; r++)
                {
                    int i = c * FR + r;
                    V3 d = X[i] - X[c * FR + 1];
                    float l = d.magnitude, may = (arc[i] - arc[c * FR + 1]) * 1.01f;
                    if (l > may && l > 1e-6f) X[i] = X[c * FR + 1] + d * (may / l);
                }
            Off();
        }
        void Pull(int a, int b, float want, float k, bool atLeast)
        {
            int ra = a % FR, rb = b % FR;
            bool fa = ra < 2 || ra >= last, fb = rb < 2 || rb >= last;
            if (fa && fb) return;
            V3 d = X[b] - X[a];
            float l = d.magnitude;
            if (l < 1e-7f || (atLeast && l >= want)) return;
            d = d * ((l - want) / l * k);
            if (fa) X[b] -= d; else if (fb) X[a] += d; else { X[a] += d * 0.5f; X[b] -= d * 0.5f; }
        }
        // out of him, and off the table; wet skin hardly slides over wet skin
        void Off()
        {
            for (int i = 0; i < n; i++)
            {
                int r = i % FR;
                if (r < 2 || r >= last) continue;
                float d = field.At(X[i], out V3 fn), by = gap[i] - d;
                if (by > 0f) Push(i, fn, Math.Min(by, 0.02f));
                foreach (var (fp, nf) in body.Floors) { float e = gap[i] - Dot(X[i] - fp, nf); if (e > 0f && e < 0.12f) Push(i, nf, e); }
                if (body.Ground != null) { float e = Math.Max(gap[i], 0.001f) - body.Ground.Over(X[i]); if (e > 0f && e < 0.045f) Push(i, body.Ground.Y, e); }
            }
        }
        void Push(int i, V3 nn, float by)
        {
            X[i] += nn * by;
            V3 v = X[i] - was[i];
            V3 t = v - nn * Dot(v, nn);
            float l = t.magnitude, hold = 2.4f * by + 0.0013f;
            was[i] += l <= hold ? t : t * (hold / l);
        }
        DrapedMost = Math.Max(DrapedMost, InHim());
        if (box != null)
        {
            var keep = new LaidFlap { FC = FC, FR = FR, Held = held, X = X, N = new V3[n], Flat = flat, Th = Th, Space = Space };
            for (int c = 0; c < FC; c++) for (int r = 0; r < FR; r++) keep.N[c * FR + r] = Unit(NormalAt(c, r)) * sgn;
            box.Now = keep;
        }
        for (int c = 0; c < FC; c++)
            for (int r = 0; r < FR; r++)
            {
                int i = c * FR + r;
                V3 q = NormalAt(c, r);
                float l = q.magnitude;
                V3 back = Back(mats[c], X[i]);
                if (!float.IsFinite(back.x + back.y + back.z)) continue;
                // (it doesn't swing into what it lies on)
                if (!held)
                {
                    float free = field.At(X[i], out _) - gap[i];
                    foreach (var (fp, nf) in body.Floors) free = Math.Min(free, Dot(X[i] - fp, nf) - gap[i]);
                    if (body.Ground != null) free = Math.Min(free, Math.Max(0f, body.Ground.Over(X[i]) - gap[i]));
                    Sf[i] *= Step01(0.004f, 0.045f, free);
                }
                P[i] = back;
                if (l > 1e-9f) Nr[i] = Unit(BackWay(mats[c], q * (sgn / l)));
            }
        DrapeMs += (float)watch.Elapsed.TotalMilliseconds;
    }
    // ---- his bones' ways, blended as the shader does it (CarlFlowBend.cginc)
    private static float[] Blend(float[][] b, V4 w)
    {
        var m = new float[12];
        float left = b == null ? 1f : 1f - w.x - w.y - w.z - w.w;
        m[0] = m[5] = m[10] = left;
        for (int k = 0; b != null && k < 4; k++)
        {
            float x = k == 0 ? w.x : k == 1 ? w.y : k == 2 ? w.z : w.w;
            if (k >= b.Length || b[k] == null) { m[0] += x; m[5] += x; m[10] += x; continue; }
            for (int i = 0; i < 12; i++) m[i] += b[k][i] * x;
        }
        return m;
    }
    private static V3 To(float[] m, V3 p) => new(m[0] * p.x + m[1] * p.y + m[2] * p.z + m[3], m[4] * p.x + m[5] * p.y + m[6] * p.z + m[7], m[8] * p.x + m[9] * p.y + m[10] * p.z + m[11]);
    private static V3 Way(float[] m, V3 p) => new(m[0] * p.x + m[1] * p.y + m[2] * p.z, m[4] * p.x + m[5] * p.y + m[6] * p.z, m[8] * p.x + m[9] * p.y + m[10] * p.z);
    private static V3 Back(float[] m, V3 p) => BackWay(m, p - new V3(m[3], m[7], m[11]));
    private static V3 BackWay(float[] m, V3 p)
    {
        V3 a = new(m[0], m[4], m[8]), b = new(m[1], m[5], m[9]), c = new(m[2], m[6], m[10]), bc = Cross(b, c);
        float d = Dot(a, bc);
        if (MathF.Abs(d) < 1e-6f) return new V3(float.NaN, 0f, 0f);
        d = 1f / d;
        return new V3(Dot(p, bc) * d, Dot(p, Cross(c, a)) * d, Dot(p, Cross(a, b)) * d);
    }
}

/// <summary>
/// (170) How far from his skin a place is (m, less than 0: inside him), on a grid over some of him, off his body's triangles.
/// (171) Inside or outside: along six ways through each place, how often his skin is gone out through and into; most of them say. (It went by
/// the way his nearest skin faces: wrong where it folds over itself, at his neck, his armpits, his hips, and wedges of "inside him" stood out there.)
/// Skin of his inside another part of him doesn't count.
/// </summary>
internal sealed class SkinDistance
{
    private readonly float[] d;
    private readonly int nx, ny, nz;
    private readonly float h;
    private readonly V3 lo;

    public SkinDistance(List<V3> tris, V3 lo, V3 hi, float h)
    {
        // (never more than ~600 000 places)
        V3 size = hi - lo;
        float cells = size.x * size.y * size.z / (h * h * h);
        if (cells > 600000f) h *= MathF.Cbrt(cells / 600000f);
        this.h = h; this.lo = lo;
        nx = Math.Max(3, (int)(size.x / h) + 2); ny = Math.Max(3, (int)(size.y / h) + 2); nz = Math.Max(3, (int)(size.z / h) + 2);
        int total = nx * ny * nz, row = nx, slab = nx * ny;
        d = new float[total];
        float band = h * 1.8f;
        int all = tris.Count / 3;
        V3 mid = default;
        for (int i = 0; i < all * 3; i++) mid += tris[i];
        mid = mid * (1f / Math.Max(1, all * 3));
        double turned = 0;
        var his = new List<int>(all); var use = new List<int>();
        for (int t = 0; t < all; t++)
        {
            V3 a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
            // (a triangle drawn out to a part that was put away isn't his skin)
            if ((a - b).sqrMagnitude > 0.0625f || (b - c).sqrMagnitude > 0.0625f || (c - a).sqrMagnitude > 0.0625f) continue;
            turned += Dot(Cross(b - a, c - a), a - mid);
            his.Add(t);
            if (MathF.Max(a.x, MathF.Max(b.x, c.x)) < lo.x - band || MathF.Min(a.x, MathF.Min(b.x, c.x)) > hi.x + band || MathF.Max(a.y, MathF.Max(b.y, c.y)) < lo.y - band || MathF.Min(a.y, MathF.Min(b.y, c.y)) > hi.y + band
             || MathF.Max(a.z, MathF.Max(b.z, c.z)) < lo.z - band || MathF.Min(a.z, MathF.Min(b.z, c.z)) > hi.z + band) continue;
            use.Add(t);
        }
        float side = turned < 0 ? -1f : 1f;

        // ---- in him? (three ways through the grid, each looked along both ways)
        var says = new byte[3][];
        Parallel.For(0, 3, axis =>
        {
            var say = says[axis] = new byte[total];
            int A = axis == 0 ? ny : nx, B = axis == 2 ? ny : nz, L = axis == 0 ? nx : axis == 1 ? ny : nz;
            int sa = axis == 0 ? row : 1, sb = axis == 2 ? row : slab, sl = axis == 0 ? 1 : axis == 1 ? row : slab;
            float Along(V3 p) => axis == 0 ? p.x - lo.x : axis == 1 ? p.y - lo.y : p.z - lo.z;
            float Ca(V3 p) => axis == 0 ? p.y - lo.y : p.x - lo.x;
            float Cb(V3 p) => axis == 2 ? p.y - lo.y : p.z - lo.z;
            float hand = axis == 1 ? -1f : 1f;               // (x, z seen along y are the other way round)
            var lines = new List<(float At, sbyte Out)>[A * B];
            float ea = h * 0.00137f, eb = h * 0.00213f;      // (never just through a corner)
            foreach (int t in his)
            {
                V3 p = tris[t * 3], q = tris[t * 3 + 1], r = tris[t * 3 + 2];
                float pa = Ca(p) + ea, pb = Cb(p) + eb, qa = Ca(q) + ea, qb = Cb(q) + eb, ra = Ca(r) + ea, rb = Cb(r) + eb;
                float area = (qa - pa) * (rb - pb) - (qb - pb) * (ra - pa);
                if (MathF.Abs(area) < 1e-12f) continue;
                int a0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(pa, MathF.Min(qa, ra)) / h)), a1 = Math.Min(A - 1, (int)MathF.Floor(MathF.Max(pa, MathF.Max(qa, ra)) / h));
                int b0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(pb, MathF.Min(qb, rb)) / h)), b1 = Math.Min(B - 1, (int)MathF.Floor(MathF.Max(pb, MathF.Max(qb, rb)) / h));
                float pl = Along(p), ql = Along(q), rl = Along(r);
                sbyte o = area * hand * side > 0f ? (sbyte)1 : (sbyte)-1;
                for (int b = b0; b <= b1; b++)
                    for (int a = a0; a <= a1; a++)
                    {
                        float x = a * h, y = b * h;
                        float w0 = ((qa - x) * (rb - y) - (qb - y) * (ra - x)) / area, w1 = ((ra - x) * (pb - y) - (rb - y) * (pa - x)) / area, w2 = 1f - w0 - w1;
                        if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                        (lines[b * A + a] ??= new List<(float, sbyte)>(4)).Add((w0 * pl + w1 * ql + w2 * rl, o));
                    }
            }
            for (int k = 0; k < lines.Length; k++)
            {
                var l = lines[k];
                if (l == null) continue;
                l.Sort((x, y) => x.At.CompareTo(y.At));
                int rest = 0, gone = 0, i = 0, from = k % A * sa + k / A * sb;
                foreach (var c in l) rest += c.Out;
                for (int z = 0; z < L; z++)
                {
                    while (i < l.Count && l[i].At <= z * h) { rest -= l[i].Out; gone -= l[i].Out; i++; }
                    say[from + z * sl] = (byte)((rest > 0 ? 1 : 0) + (gone > 0 ? 1 : 0));
                }
            }
        });
        var inside = new bool[total];
        for (int i = 0; i < total; i++) inside[i] = says[0][i] + says[1][i] + says[2][i] >= 3;      // (half of them: where he is cut open some look out through the opening)

        // ---- how far, right beside his skin
        Parallel.For(0, nz, k =>
        {
            int from = k * slab;
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int q = from + j * row + i;
                    bool s = inside[q];
                    d[q] = (i > 0 && inside[q - 1] != s) || (i < nx - 1 && inside[q + 1] != s) || (j > 0 && inside[q - row] != s) || (j < ny - 1 && inside[q + row] != s) || (k > 0 && inside[q - slab] != s) || (k < nz - 1 && inside[q + slab] != s) ? 8f : 9f;
                }
            float z = lo.z + k * h;
            foreach (int t in use)
            {
                V3 a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
                if (z < MathF.Min(a.z, MathF.Min(b.z, c.z)) - band || z > MathF.Max(a.z, MathF.Max(b.z, c.z)) + band) continue;
                int i0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.x, MathF.Min(b.x, c.x)) - band - lo.x) / h)), i1 = Math.Min(nx - 1, (int)MathF.Floor((MathF.Max(a.x, MathF.Max(b.x, c.x)) + band - lo.x) / h));
                int j0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.y, MathF.Min(b.y, c.y)) - band - lo.y) / h)), j1 = Math.Min(ny - 1, (int)MathF.Floor((MathF.Max(a.y, MathF.Max(b.y, c.y)) + band - lo.y) / h));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int at = from + j * row + i;
                        if (d[at] > 8.5f) continue;
                        V3 p = new(lo.x + i * h, lo.y + j * h, z);
                        Nearest(p, a, b, c, out float u, out float v);
                        V3 q = p - (a * (1f - u - v) + b * u + c * v);
                        float l = Dot(q, q);
                        if (l < d[at] * d[at]) d[at] = MathF.Sqrt(l);
                    }
            }
            for (int i = 0; i < slab; i++) if (d[from + i] > 7f && d[from + i] < 8.5f) d[from + i] = h * 0.5f;
        });
        // ---- on from there, away from his skin: once through the grid and once back
        float h2 = h * 1.41421f, h3 = h * 1.73205f;
        var near = new (int X, int Y, int Z, int Off, float L)[13];
        {
            int n = 0;
            for (int z = -1; z <= 0; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
            {
                if (z == 0 && (y > 0 || (y == 0 && x >= 0))) continue;
                int m = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
                near[n++] = (x, y, z, z * slab + y * row + x, m == 1 ? h : m == 2 ? h2 : h3);
            }
        }
        for (int way = 1; way >= -1; way -= 2)
            for (int c = 0; c < total; c++)
            {
                int q = way > 0 ? c : total - 1 - c;
                float best = d[q];
                if (best < h) continue;
                int x = q % nx, y = q / nx % ny, z = q / slab;
                foreach (var e in near)
                {
                    int ex = x + e.X * way, ey = y + e.Y * way, ez = z + e.Z * way;
                    if (ex < 0 || ey < 0 || ez < 0 || ex >= nx || ey >= ny || ez >= nz) continue;
                    float l = d[q + e.Off * way] + e.L;
                    if (l < best) best = l;
                }
                d[q] = best;
            }
        for (int i = 0; i < total; i++) if (inside[i]) d[i] = -Math.Min(d[i], 1f); else if (d[i] > 1f) d[i] = 1f;
    }    public float At(V3 p, out V3 n)
    {
        float x = (p.x - lo.x) / h, y = (p.y - lo.y) / h, z = (p.z - lo.z) / h;
        n = new V3(0f, 1f, 0f);
        if (!(x >= 0f && y >= 0f && z >= 0f && x < nx - 1 && y < ny - 1 && z < nz - 1)) return 1f;
        int i = (int)x, j = (int)y, k = (int)z, q = (k * ny + j) * nx + i, u = nx * ny;
        x -= i; y -= j; z -= k;
        float a = d[q], b = d[q + 1], c = d[q + nx], e = d[q + nx + 1], f = d[q + u], g = d[q + u + 1], o = d[q + u + nx], w = d[q + u + nx + 1];
        float ab = a + (b - a) * x, ce = c + (e - c) * x, fg = f + (g - f) * x, ow = o + (w - o) * x, l0 = ab + (ce - ab) * y, l1 = fg + (ow - fg) * y;
        n = new V3(((b - a) * (1f - y) + (e - c) * y) * (1f - z) + ((g - f) * (1f - y) + (w - o) * y) * z, (ce - ab) * (1f - z) + (ow - fg) * z, l1 - l0);
        float l = MathF.Sqrt(Dot(n, n));
        n = l > 1e-7f ? n * (1f / l) : new V3(0f, 1f, 0f);
        return l0 + (l1 - l0) * z;
    }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    // the place on a triangle nearest to p: a (1 - u - v) + b u + c v
    private static void Nearest(V3 p, V3 a, V3 b, V3 c, out float u, out float v)
    {
        V3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Dot(ab, ap), d2 = Dot(ac, ap);
        u = v = 0f;
        if (d1 <= 0f && d2 <= 0f) return;
        V3 bp = p - b;
        float d3 = Dot(ab, bp), d4 = Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) { u = 1f; return; }
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) { u = d1 / (d1 - d3); return; }
        V3 cp = p - c;
        float d5 = Dot(ab, cp), d6 = Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) { v = 1f; return; }
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) { v = d2 / (d2 - d6); return; }
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) { v = (d4 - d3) / (d4 - d3 + (d5 - d6)); u = 1f - v; return; }
        float s = 1f / (va + vb + vc);
        u = vb * s; v = vc * s;
    }
}
}
