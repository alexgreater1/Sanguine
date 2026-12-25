using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// (168, 169) His skin pulled off him by hand from a cut (FlowCore.Surgeon.Peel.cs). What is bared is a ribbon along the way it came loose, and
/// only ever goes on; the flap hangs on at the ribbon's far end: held, it goes from there up into the jaws; let go it lies folded back
/// over his skin, and where that part's own skin ends the rest of it rolls up.
/// (169) Any number of such strips in one wound, each with its flap. Owner: "if you take it off on one side and then rip it off on the
/// other, the gore resets": two strips that met were taken for one wound, and that had room for one way only. It isn't made of spokes round a
/// middle like a hole any more (FleshOpen.Make: a strip that bends round, or two of them, have no middle all of it can be seen from): what
/// is bared is a field over his skin (Within: the strips' places together), its outline is found on a grid, however it runs, with islands of
/// skin left in it; his skin rolls in along that, and the fat lies on the grid, following the curve of him.
/// </summary>
internal sealed partial class FleshOpen
{
    public sealed class PullStrip
    {
        public readonly List<(float U, float V)> Way = new();      // where it has come loose, from the cut on (u, v)
        public float Half, Seed, Pu, Pv;                     // half as wide as it is; the way it went last
        public bool Held; public V3 To;                      // held, and where (its bone's space)
        public bool Off;                                     // (171) the flap was torn off him: only what it bared is left
        public LaidBox Laid = new();                         // .. how the flap lay last
        public float Long() { float l = 0f; for (int i = 0; i + 1 < Way.Count; i++) l += MathF.Sqrt(Sq(Way[i + 1].U - Way[i].U) + Sq(Way[i + 1].V - Way[i].V)); return l; }
    }
    public readonly List<PullStrip> Pulls = new();
    // holes of his beside it, that stay as they are (their shape; our (u, v) in theirs: U + K u, V + v)
    public readonly List<(FleshOpen F, float U, float K, float V)> Spare = new();
    public bool PeelRolled;                                  // (made) the end of one rolled up
    public float PulledArea; public int PulledFlaps, PulledLoops;      // (the log) how much of him is bared (m2), flaps that hang on, outlines
    private float[] pullU, pullV;                            // its outline
    public bool Pulled => Why == 8 && (Pulls.Count > 0 || Acid);

    // the ribbon, as round places (from 5 mm behind the cut on: the cut gapes, all of it lies in what is bared)
    // (171: up to 40 cm wide: where it bends, rows between the rows, so nothing is left between them at its outer side)
    public static void PulledWay(List<(float U, float V)> way, float half, float seed, List<(float U, float V, float R)> to)
    {
        if (way.Count == 0) return;
        float r = Math.Clamp(half * 0.42f, 0.005f, 0.022f), h = seed * 31.7f, gone = 0f, whole = 0f;
        for (int i = 0; i + 1 < way.Count; i++) whole += MathF.Sqrt(Sq(way[i + 1].U - way[i].U) + Sq(way[i + 1].V - way[i].V));
        if (whole < 1e-4f) { to.Add((way[0].U, way[0].V, 0.008f)); return; }
        r = Math.Min(r, Math.Max(0.005f, whole * 0.5f));
        int nc = Math.Max(1, (int)MathF.Ceiling((2f * half - 2f * r) / r)), no = 0, from = to.Count;
        float step = r * 0.9f, first = r - 0.005f, end = Math.Max(whole - r, first), du = 0f, dv = 0f, lu = 0f, lv = 0f, lx = 0f, ly = 0f, soft = 1f - MathF.Exp(-step / Math.Max(half * 0.5f, step));
        int seg = 0;
        for (float at = first; ; at = Math.Min(at + step, end))
        {
            // (where that is along it, and which way it goes there; the row across it turns a little behind, so a bend is round)
            float x, y, l;
            while (true)
            {
                x = way[seg + 1].U - way[seg].U; y = way[seg + 1].V - way[seg].V; l = MathF.Sqrt(x * x + y * y);
                if (at <= gone + l || seg + 2 >= way.Count) break;
                gone += l; seg++;
            }
            if (l < 1e-6f) l = 1e-6f;
            float t = Math.Clamp(at - gone, 0f, l) / l, u = way[seg].U + x * t, v = way[seg].V + y * t;
            if (no == 0) { du = x / l; dv = y / l; } else { du += (x / l - du) * soft; dv += (y / l - dv) * soft; }
            float dl = MathF.Max(MathF.Sqrt(du * du + dv * dv), 1e-5f), cx = -dv / dl, cy = du / dl, w = (half - r) * (1f + 0.05f * MathF.Sin(h + at * 60f));
            int between = 1;
            if (no > 0) between = Math.Clamp((int)MathF.Ceiling((MathF.Sqrt(Sq(cx - lx) + Sq(cy - ly)) * half + MathF.Sqrt(Sq(u - lu) + Sq(v - lv))) / (r * 1.1f)), 1, 8);
            for (int q = 1; q <= between; q++)
            {
                float f = q / (float)between, mu = no == 0 ? u : lu + (u - lu) * f, mv = no == 0 ? v : lv + (v - lv) * f, mx = no == 0 ? cx : lx + (cx - lx) * f, my = no == 0 ? cy : ly + (cy - ly) * f, ml = MathF.Max(MathF.Sqrt(mx * mx + my * my), 1e-4f);
                for (int k = 0; k <= nc; k++) { float c = (-w + 2f * w * k / nc) / ml; to.Add((mu + mx * c, mv + my * c, r)); }
            }
            lu = u; lv = v; lx = cx; ly = cy; no++;
            if (at >= end - 1e-6f || to.Count - from > 3000) break;
        }
    }
    // so far along a ribbon from the cut: where, and which way it goes there
    private static void WayAt(PullStrip s, float at, out float u, out float v, out float du, out float dv)
    {
        float gone = 0f;
        u = s.Way[0].U; v = s.Way[0].V; du = 0f; dv = 1f;
        for (int i = 0; i + 1 < s.Way.Count; i++)
        {
            float x = s.Way[i + 1].U - s.Way[i].U, y = s.Way[i + 1].V - s.Way[i].V, l = MathF.Sqrt(x * x + y * y);
            if (l < 1e-5f) continue;
            du = x / l; dv = y / l;
            bool last = i + 2 == s.Way.Count;
            if (at <= gone + l || last) { float t = i == 0 ? at - gone : Math.Max(0f, at - gone); if (!last) t = Math.Min(t, l); u = s.Way[i].U + du * t; v = s.Way[i].V + dv * t; return; }
            gone += l;
        }
    }
    // how much a place of the outline is where a flap hangs on (0..1)
    private static float HangsOnAt(PullStrip s, float u, float v)
    {
        var (fu, fv) = s.Way[^1];
        float a = MathF.Abs(-(u - fu) * s.Pv + (v - fv) * s.Pu) / Math.Max(s.Half, 0.004f), d = (u - fu) * s.Pu + (v - fv) * s.Pv;
        return (1f - Step01(0.88f, 1.12f, a)) * Step01(-0.022f, -0.008f, d) * (1f - Step01(0.030f, 0.036f, d));
    }
    // how far outside this one a place is (m; < 0: in it)
    private float Past(float u, float v)
    {
        if (Pulled) return -Within(u, v);
        float x = (u - cu) * hand, y = v - cv, a = MathF.Atan2(y, x) / 6.2831853f;
        return MathF.Sqrt(x * x + y * y) - rim[(int)((a - MathF.Floor(a)) * Round) % Round];
    }

    // the place of its outline nearest to one, and how far off
    public float EdgeNear(float u, float v, out float eu, out float ev)
    {
        float best = 9f;
        eu = u; ev = v;
        for (int i = 0; pullU != null && i < pullU.Length; i++) { float d = Sq(pullU[i] - u) + Sq(pullV[i] - v); if (d < best) { best = d; eu = pullU[i]; ev = pullV[i]; } }
        return MathF.Sqrt(best);
    }

    public (TornHead.Part Stands, TornHead.Part Pit) MakePulled(bool ribs, int bones, float seed)
    {
        var m = new TornHead.Part { Bends = true };
        var pit = new TornHead.Part { Bends = true };
        s1 = seed * 41f + 5f;
        if (Seen < 0.5f)
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    int k = j * G + i;
                    V3 a = S[j * G + Math.Min(i + 1, G - 1)] - S[j * G + Math.Max(i - 1, 0)], b = S[Math.Min(j + 1, G - 1) * G + i] - S[Math.Max(j - 1, 0) * G + i];
                    var nn = Unit(Cross(a, b));
                    N[k] = Dot(nn, In[k]) > 0f ? nn * -1f : nn;
                }
        { int c = G * G / 2; hand = Dot(Cross(S[c + 1] - S[c - 1], S[c + G] - S[c - G]), In[c]) > 0f ? -1f : 1f; }
        Edge = false; Hangs = false; PeelLong = PeelTurn = PulledArea = 0f; PeelHangs = PeelRolled = false; PulledFlaps = PulledLoops = 0;
        if (Also.Count == 0) return (null, null);
        var rnd = new Random((int)(seed * 99991f) + 71);
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();

        // ---------------------------------------------------------------- what is bared, on a grid over his skin
        float lu = 9f, hu = -9f, lv = 9f, hv = -9f;
        foreach (var (au, av, ar) in Also) { lu = Math.Min(lu, au - ar); hu = Math.Max(hu, au + ar); lv = Math.Min(lv, av - ar); hv = Math.Max(hv, av + ar); }
        lu = Math.Max(lu - 0.014f, -Hu); hu = Math.Min(hu + 0.014f, Hu); lv = Math.Max(lv - 0.014f, -Hv); hv = Math.Min(hv + 0.014f, Hv);
        if (hu - lu < 0.01f || hv - lv < 0.01f) return (null, null);
        float h = Math.Clamp(MathF.Sqrt((hu - lu) * (hv - lv) / 19000f), bones == 4 && HasFace ? 0.0018f : 0.0024f, 0.0050f);
        int NU = (int)MathF.Ceiling((hu - lu) / h) + 1, NV = (int)MathF.Ceiling((hv - lv) / h) + 1, all = NU * NV;
        var field = new float[all];
        Parallel.For(0, NV, j =>
        {
            for (int i = 0; i < NU; i++)
            {
                float u = lu + i * h, v = lv + j * h, w = Within(u, v);
                w = Math.Min(w, Math.Min(Hu * 0.965f - MathF.Abs(u), Hv * 0.965f - MathF.Abs(v)));
                if (w > -0.012f)
                {
                    // (it ends where another part's skin begins, and round a hole that is there)
                    if (Seen > 0.35f) { Cell(u, v, out int c, out float fx, out float fy); w = Math.Min(w, (0.5f - Mix(this.F, c, fx, fy)) * 0.04f); }
                    foreach (var (f, fu, fk, fv) in Spare) w = Math.Min(w, f.Past(fu + fk * u, fv + v) - 0.0130f);      // (its skin goes on under his for 1.4 cm: in a narrower ring that showed)
                }
                if (i == 0 || j == 0 || i == NU - 1 || j == NV - 1) w = Math.Min(w, -0.002f);
                field[j * NU + i] = w == 0f ? -1e-6f : w;
            }
        });
        // (no crumbs of it by themselves, no crumbs of skin left in it)
        {
            var seenAt = new bool[all];
            var todo = new Stack<int>(); var here = new List<int>(); var big = new List<int>();
            for (int q = 0; q < all; q++)
            {
                if (seenAt[q]) continue;
                bool bare = field[q] > 0f, rimmed = false;
                here = new List<int>();
                seenAt[q] = true; todo.Push(q);
                while (todo.Count > 0)
                {
                    int k = todo.Pop(), i = k % NU, j = k / NU;
                    here.Add(k);
                    if (i == 0 || j == 0 || i == NU - 1 || j == NV - 1) rimmed = true;
                    if (i > 0) Go(k - 1); if (i < NU - 1) Go(k + 1); if (j > 0) Go(k - NU); if (j < NV - 1) Go(k + NU);
                    void Go(int n) { if (!seenAt[n] && field[n] > 0f == bare) { seenAt[n] = true; todo.Push(n); } }
                }
                float area = here.Count * h * h;
                if (!bare) { if (!rimmed && area < 2.5e-4f) foreach (int k in here) field[k] = 0.0012f; }
                else if (here.Count > big.Count) { if (big.Count * h * h < 1.5e-4f) foreach (int k in big) field[k] = -0.001f; big = here; }
                else if (area < 1.5e-4f) foreach (int k in here) field[k] = -0.001f;
            }
            if (big.Count * h * h < 0.6e-4f) return (null, null);
        }

        // ---------------------------------------------------------------- its outline(s): evenly spaced, what is bared on their left
        var loops = new List<(float[] U, float[] V, float[] Ou, float[] Ov)>();
        {
            var cut = Region(field, 0f, out var segs);
            var n0 = new Dictionary<int, int>(); var n1 = new Dictionary<int, int>();
            void Join(int a, int b) { if (!n0.TryAdd(a, b)) n1.TryAdd(a, b); }
            foreach (var (a, b) in segs) { if (a == b) continue; Join(a, b); Join(b, a); }
            var done = new HashSet<int>();
            foreach (int first in n0.Keys)
            {
                if (done.Contains(first)) continue;
                var p = new List<(float U, float V)>();
                int at = first, from = -1;
                for (int guard = 0; guard < 20000; guard++)
                {
                    done.Add(at);
                    p.Add((cut.P[at].U, cut.P[at].V));
                    if (!n0.TryGetValue(at, out int x) || !n1.TryGetValue(at, out int y)) break;
                    int to = x == from ? y : x;
                    if (to == first || done.Contains(to)) { if (to != first && !done.Contains(y) && y != from) to = y; else break; }
                    from = at; at = to;
                }
                float len = 0f;
                for (int i = 0; i < p.Count; i++) { var q = p[(i + 1) % p.Count]; len += MathF.Sqrt(Sq(q.U - p[i].U) + Sq(q.V - p[i].V)); }
                if (p.Count < 8 || len < 0.022f) continue;
                Smooth(p, 3);
                var (U, V) = Spaced(p, Math.Clamp((int)(len / 0.0027f), 20, 900));
                int n = U.Length;
                var Ou = new float[n]; var Ov = new float[n];
                float vote = 0f;
                Ways();
                for (int i = 0; i < n; i += 3) vote += FieldAt(U[i] + Ou[i] * 0.004f, V[i] + Ov[i] * 0.004f) - FieldAt(U[i] - Ou[i] * 0.004f, V[i] - Ov[i] * 0.004f);
                if (vote > 0f) { Array.Reverse(U); Array.Reverse(V); Ways(); }
                loops.Add((U, V, Ou, Ov));
                void Ways()
                {
                    // (on the right of the way it goes, in (hand u, v): out over his skin)
                    for (int i = 0; i < n; i++)
                    {
                        int a = (i + n - 1) % n, b = (i + 1) % n;
                        float tx = (U[b] - U[a]) * hand, ty = V[b] - V[a], l = MathF.Max(MathF.Sqrt(tx * tx + ty * ty), 1e-7f);
                        Ou[i] = ty / l * hand; Ov[i] = -tx / l;
                    }
                }
            }
            if (loops.Count == 0) return (null, null);
        }
        float FieldAt(float u, float v)
        {
            float x = Math.Clamp((u - lu) / h, 0f, NU - 1.001f), y = Math.Clamp((v - lv) / h, 0f, NV - 1.001f);
            int i = (int)x, j = (int)y, k = j * NU + i;
            x -= i; y -= j;
            return (field[k] * (1f - x) + field[k + 1] * x) * (1f - y) + (field[k + NU] * (1f - x) + field[k + NU + 1] * x) * y;
        }
        PulledLoops = loops.Count;
        int rimN = 0;
        foreach (var l in loops) rimN += l.U.Length;
        pullU = new float[rimN]; pullV = new float[rimN];
        { int at = 0; foreach (var l in loops) { Array.Copy(l.U, 0, pullU, at, l.U.Length); Array.Copy(l.V, 0, pullV, at, l.V.Length); at += l.U.Length; } }

        // how far in from that outline each place of the grid lies (< 0: outside)
        var sd = new float[all];
        {
            var sides = new List<float>[NV];
            foreach (var (U, V, _, _) in loops)
                for (int i = 0; i < U.Length; i++)
                {
                    int b = (i + 1) % U.Length;
                    float v0 = V[i], v1 = V[b];
                    if (v0 == v1) continue;
                    int j0 = Math.Max(0, (int)MathF.Ceiling((Math.Min(v0, v1) - lv) / h)), j1 = Math.Min(NV - 1, (int)MathF.Floor((Math.Max(v0, v1) - lv) / h));
                    for (int j = j0; j <= j1; j++)
                    {
                        float v = lv + j * h;
                        if (v < Math.Min(v0, v1) || v >= Math.Max(v0, v1)) continue;
                        (sides[j] ??= new List<float>()).Add(U[i] + (U[b] - U[i]) * (v - v0) / (v1 - v0));
                    }
                }
            Parallel.For(0, NV, j =>
            {
                var row = sides[j];
                row?.Sort();
                int past = 0;
                float v = lv + j * h;
                for (int i = 0; i < NU; i++)
                {
                    float u = lu + i * h, best = 9f;
                    while (row != null && past < row.Count && row[past] < u) past++;
                    bool isIn = (past & 1) == 1;
                    if (!isIn && field[j * NU + i] < -0.010f) { sd[j * NU + i] = -0.01f; continue; }
                    foreach (var (U, V, _, _) in loops)
                        for (int a = 0, n = U.Length; a < n; a++)
                        {
                            int b = a + 1 == n ? 0 : a + 1;
                            float x = U[b] - U[a], y = V[b] - V[a], pu = u - U[a], pv = v - V[a], t = (pu * x + pv * y) / Math.Max(x * x + y * y, 1e-12f);
                            t = t < 0f ? 0f : t > 1f ? 1f : t;
                            float du = pu - x * t, dv = pv - y * t, d = du * du + dv * dv;
                            if (d < best) best = d;
                        }
                    float e = MathF.Sqrt(best);
                    sd[j * NU + i] = isIn ? Math.Max(e, 1e-6f) : -Math.Max(e, 1e-6f);
                }
            });
        }
        // its middle: a place well in it, as near to the middle of all of it as there is one
        {
            double mu = 0, mv = 0; int many = 0; float deepest = 0f;
            for (int q = 0; q < all; q++) if (sd[q] > 0f) { mu += lu + q % NU * h; mv += lv + q / NU * h; many++; deepest = Math.Max(deepest, sd[q]); }
            if (many == 0) return (null, null);
            float cx = (float)(mu / many), cy = (float)(mv / many), best = 9f;
            for (int q = 0; q < all; q++)
            {
                if (sd[q] < Math.Min(0.012f, deepest * 0.7f)) continue;
                float u = lu + q % NU * h, v = lv + q / NU * h, d = MathF.Sqrt(Sq(u - cx) + Sq(v - cy));
                if (d < best) { best = d; cu = u; cv = v; }
            }
            PulledArea = many * h * h;
            Mean = MathF.Sqrt(PulledArea / MathF.PI);
            V3 face = default;
            for (int q = 0; q < all; q += 7) if (sd[q] > 0f) { Cell(lu + q % NU * h, lv + q / NU * h, out int c, out float fx, out float fy); face += Mix(N, c, fx, fy); }
            _ = Skin(cu, cv, out V3 n0, out _, out _);
            Out = Unit(Unit(face) + n0 * 0.5f);
            At = Under(cu, cv, 0f);
        }
        V3 across = Cross(Up, Out);
        side1 = Unit(Dot(across, across) > 0.02f ? across : E2 - Out * Dot(E2, Out));
        side2 = Cross(Out, side1);
        Deepest = 0f; Floor = 0.016f; Thick = R0 * 1.8f;
        inner = 0.035f; ks = 0.50f; roll = 0.0048f; rollD = 0.0026f; uneven = 0.4f; shaft = Array.Empty<V3>(); shaftR = 0.01f; skAt = null;
        fatty = (0.35f + 0.75f * Fraction(seed * 37.7f)) * (bones > 0 ? 0.75f : 1f) * (bones == 0 && !ribs ? 1.45f : 1f);
        float run = bones > 0 ? 1.5708f + Fr(-0.2f, 0.2f) : ribs ? Fr(0.10f, 0.75f) : 1.5708f + Fr(-0.7f, 0.7f);
        fib = Unit(side1 * MathF.Cos(run) + side2 * MathF.Sin(run) - Out * 0.12f);
        fibA = Unit(Cross(fib, Out)); fibB = Cross(fib, fibA);
        bool down = Dot(Down, Down) > 0.5f;
        Hangs = down;

        // ---------------------------------------------------------------- his skin along the outline, rolled in over it and torn off there
        const int MA = 8, MB = 6, M = MA + MB, Me = M + 2, Skirt = 4;
        var tips = new List<(V3 P, V3 T, V3 N, V4 W)>();
        float frayed = Fr(0.75f, 1.35f);
        foreach (var (U, V, Ou, Ov) in loops)
        {
            int n = U.Length;
            var skP = new V3[n * Skirt]; var skN = new V3[n * Skirt]; var skM = new V3[n * Skirt];
            var line = new V3[n * (M + 1)]; var was = new V3[n * (M + 1)]; var dirs = new V3[n * (M + 1)]; var lens = new float[n * (M + 1)]; var map = new V3[n * (M + 1)];
            var n00 = new V3[n]; var bend = new V4[n]; var tallAt = new float[n]; var hangOn = new float[n]; var ragAt = new float[n];
            Parallel.For(0, n, i =>
            {
                float u = U[i], v = V[i], ou = Ou[i], ov = Ov[i];
                var at0 = new V3((u + U0) * 1f, (v + V0) * 1f, s1);
                float rag = ragAt[i] = 0.42f * Step01(0.36f, 0.72f, Noise(new V3(at0.x * 11f, at0.y * 11f, s1))) + 0.36f * Step01(0.36f, 0.74f, Noise(new V3(at0.x * 27f, at0.y * 27f, s1 + 9f))) + 0.22f * Step01(0.36f, 0.76f, Noise(new V3(at0.x * 60f, at0.y * 60f, s1 + 21f)));
                float on = 0f;
                foreach (var s in Pulls) if (s.Way.Count > 1 && !s.Off) on = Math.Max(on, HangsOnAt(s, u, v));
                hangOn[i] = on;
                float goes = Math.Min(roll * (0.30f + 0.48f * rag * frayed), 0.0070f) * (1f - 0.85f * on);
                float tall = tallAt[i] = (0.0006f + 0.0042f * rag) * (1f - 0.8f * on), turn = -0.5f + 1.1f * Noise(new V3(at0.x * 21f, at0.y * 21f, s1 + 33f));
                bend[i] = WAt(u, v);
                V3 p = Drawn(u, v, out V3 nn), o = Drawn(u + ou * 0.006f, v + ov * 0.006f, out _) - p;
                o = Unit(o - nn * Dot(o, nn));
                n00[i] = nn;
                float sunk = Math.Min(Deep(u, v), 0.010f);
                for (int k = 0; k < Skirt; k++)
                {
                    float f = 1f - k / (Skirt - 1f), d = 0.0035f + 0.011f * f;
                    V3 q = Drawn(u + ou * d, v + ov * d, out V3 qn);
                    skP[i * Skirt + k] = q - qn * (0.0010f + 0.0016f * f); skN[i * Skirt + k] = qn; skM[i * Skirt + k] = MapAt(u + ou * d, v + ov * d);
                }
                int b0 = i * (M + 1);
                float len = 0f;
                for (int k = 0; k <= MA; k++)
                {
                    float d = k == 0 ? 0.0035f : -goes * (k - 1f) / (MA - 1f), pu = u + ou * d, pv = v + ov * d;
                    V3 q = Skin(pu, pv, out V3 qn, out _, out V3 way), low = q + way * sunk;
                    Layers(pu, pv, Math.Max(0f, -d), out _, out _, out float rolled);
                    was[b0 + k] = low + qn * 0.0009f;
                    line[b0 + k] = low + way * rolled + qn * (k == 0 ? -0.0010f : 0.0009f);
                    if (k > 0) len += (line[b0 + k] - line[b0 + k - 1]).magnitude;
                    lens[b0 + k] = len;
                    map[b0 + k] = MapAt(pu, pv);
                }
                V3 dir = Unit(line[b0 + MA] - line[b0 + MA - 1]), side = Unit(Cross(o, nn)), up = Cross(side, dir);
                if (Dot(up, nn) < 0f) { side = side * -1f; up = Cross(side, dir); }
                V3 at = line[b0 + MA];
                for (int k = 1; k <= MB; k++)
                {
                    float a = turn * Step01(0f, 0.75f, (k - 0.5f) / MB), d = -goes - tall * k / MB;
                    at += Unit(dir * MathF.Cos(a) + up * MathF.Sin(a)) * (tall / MB);
                    line[b0 + MA + k] = at;
                    lens[b0 + MA + k] = lens[b0 + MA] + tall * k / MB;
                    was[b0 + MA + k] = Skin(u + ou * d, v + ov * d, out V3 qn, out _, out _) + qn * 0.0009f;
                    map[b0 + MA + k] = MapAt(u + ou * d, v + ov * d);
                }
                for (int k = 0; k <= M; k++) dirs[b0 + k] = Unit(Cross(side, Unit(line[b0 + Math.Min(k + 1, M)] - line[b0 + Math.Max(k - 1, 0)])));
            });
            var skirt = new int[n * Skirt]; var skin = new int[n * (M + 1)]; var meat = new int[n * Me];
            for (int i = 0; i < n; i++)
            {
                m.Bend = bend[i];
                int b0 = i * (M + 1);
                float tall = tallAt[i], soft = Math.Clamp(tall / 0.045f, 0f, 1f) * 0.8f;
                float dry = 0.0062f * Step01(0.42f, 0.66f, 0.7f * Noise(new V3((U[i] + U0) * 26f, (V[i] + V0) * 26f, s1 + 51f)) + 0.3f * Noise(new V3((U[i] + U0) * 70f, (V[i] + V0) * 70f, s1 + 57f)));
                for (int k = 0; k < Skirt; k++) { int x = skirt[i * Skirt + k] = m.Add(skP[i * Skirt + k], 0f, 0.05f, 0f, 1f); m.N[x] = skN[i * Skirt + k]; m.H[x] = 0f; m.Sk[x] = skM[i * Skirt + k]; }
                for (int k = 0; k <= M; k++)
                {
                    float past = Math.Max(0f, lens[b0 + k] - lens[b0 + MA]) / Math.Max(tall, 1e-4f);
                    // (its torn edge wet in some places, clean in others: one even dark band all round looked drawn on)
                    int x = skin[b0 + k] = m.Add(line[b0 + k], 0f, lens[b0 + M] - lens[b0 + k] + dry, soft * past * past, 1f);
                    m.H[x] = lens[b0 + k]; m.Shut[x] = was[b0 + k] - line[b0 + k]; m.Sk[x] = map[b0 + k];
                }
                V3 tip = Unit(line[b0 + M] - line[b0 + M - 1]);
                for (int k = 0; k < Me; k++)
                {
                    int q = Math.Clamp(M + 2 - k, 2, M);
                    float lump = Noise(line[b0 + q] * 230f + new V3(s1, k * 0.7f, 0f)) - 0.5f, th = 0.0031f * (1f + 0.5f * lump), under = th;
                    V3 z;
                    if (k == 0) { z = line[b0 + M] - dirs[b0 + M] * 0.0002f; under = 0f; }
                    else if (k == 1) { z = line[b0 + M] - dirs[b0 + M] * (th * 0.45f) + tip * (0.0006f + 0.0016f * (lump + 0.5f)); under = th * 0.45f; }
                    else z = line[b0 + q] - dirs[b0 + q] * th;
                    int x = meat[i * Me + k] = m.Add(z, 1f, under, soft * Sq(Math.Max(0f, (q - MA) / (float)MB)), k < 3 ? 0.95f : 0.7f);
                    m.Shut[x] = m.Shut[skin[b0 + q]];
                }
                if (i % 6 == 0) m.Tips.Add(line[b0 + M]);
                if (hangOn[i] < 0.2f) tips.Add((line[b0 + M] - dirs[b0 + M] * 0.0012f, tip, dirs[b0 + M], bend[i]));
                if (i % Math.Max(1, rimN / 16) == 0 && EdgeAt.Count < 24) { EdgeAt.Add(Drawn(U[i], V[i], out _)); EdgeW.Add(bend[i]); }
            }
            TornHead.Sheet(m, skirt, n, Skirt, null, false);
            TornHead.Sheet(m, skin, n, M + 1, null, true);
            TornHead.Sheet(m, meat, n, Me, null, true);
            // (where it goes on from his own skin it is lit as that is)
            for (int i = 0; i < n; i++) for (int k = 0; k < 4; k++) { int x = skin[i * (M + 1) + k]; m.N[x] = Unit(Unit(m.N[x]) * (k / 4f) + n00[i] * (1f - k / 4f)); }
        }
        // ---- shreds off the torn edge
        int shreds = tips.Count == 0 ? 0 : Math.Clamp((int)(rimN * 0.0027f / 0.045f), 3, 16);
        for (int q = 0; q < shreds; q++)
        {
            rnd = new Random((int)(seed * 44444f) + q * 4093);
            var (p, t, nn, w) = tips[(int)(rnd.NextDouble() * tips.Count) % tips.Count];
            m.Bend = w;
            var way = Unit(t * Fr(0.5f, 1f) + nn * Fr(-0.5f, 0.3f) + new V3(Fr(-1f, 1f), Fr(-1f, 1f), Fr(-1f, 1f)) * 0.35f);
            float len = 0.004f + 0.011f * Fr(0f, 1f), r = 0.0008f + 0.0014f * Fr(0f, 1f) * Fr(0f, 1f);
            var curl = new V3(Fr(-1f, 1f), Fr(-1f, 1f), Fr(-1f, 1f));
            var path = new V3[7];
            p = p - way * 0.003f;
            for (int k = 0; k < 7; k++) { path[k] = p; p += way * (len / 6f); way = Unit(way + curl * 0.22f); }
            Rope(m, path, r, true, s1 + q * 1.3f, 5f);
        }
        // ---- the flaps: those let go, then the held one (the hand moves that by its softness, FlowCore.Torn.cs StepRim: nothing else goes along)
        webs.Clear();
        if (!BenchNoFlap)
        {
            foreach (var s in Pulls) if (!s.Held && !s.Off && s.Way.Count > 1 && PulledFlap(m, s, 0.0038f)) PulledFlaps++;
            foreach (var s in Pulls)
            {
                if (!s.Held || s.Off || s.Way.Count < 2) continue;
                for (int i = 0; i < m.Uv2.Count; i++) m.Uv2[i] = new V2(0f, m.Uv2[i].y);
                for (int i = 0; i < webs.Count; i++) webs[i] = (webs[i].P, webs[i].U, webs[i].V, webs[i].W, Math.Min(webs[i].Soft, 0f));
                if (PulledFlap(m, s, 0.0038f)) PulledFlaps++;
            }
        }

        // ---------------------------------------------------------------- the fat under it, as he is curved
        V3 Bared(float u, float v, float x, out V3 n, out V4 w, out V3 way, out V3 s, out float layer, out float deep, out float lump) => BaredAs(u, v, x, out n, out w, out way, out s, out layer, out deep, out lump, out _, out _, out _);
        V3 BaredAs(float u, float v, float x, out V3 n, out V4 w, out V3 way, out V3 s, out float layer, out float deep, out float lump, out UnderSkin bare, out float boned, out V3 boneWay)
        {
            boned = 0f; boneWay = Up;
            s = Skin(u, v, out n, out w, out way);
            float hole = Math.Min(Deep(u, v), 0.010f), on = Step01(0.0010f, 0.0075f, x);
            deep = Layers(u, v, Math.Max(x, 0f), out layer, out _, out _);
            if (x < 0f) deep = Math.Max(deep, 0.0010f) - x * 0.3f;
            // (fresh: more of it yellow than where pellets tore along him)
            if (layer < 1.5f) layer -= 0.13f * Step01(1.5f, 1.1f, layer) * -1f + 0.13f;
            // (170) what lies there by where on him it is: how far that stands out or lies in, fat only in patches of it (FleshOpen.Flay.cs)
            bare = Flay(u, v, x, s, n, way, bones, ribs);
            // (where the fat was torn down to the muscle: that muscle, as it runs there)
            if (layer > 1.2f) { float torn = Step01(1.2f, 1.6f, layer); bare.T = Math.Max(bare.T, 0.5f * torn); bare.Rise *= 1f - torn; layer = 1.2f; }
            float fatLeft = Math.Clamp(1f - bare.T * 2f, 0f, 1f);
            deep = Mix1(Math.Min(deep, 0.0042f), deep, fatLeft) + 0.0010f * on - bare.Rise;
            // (172: acid ate on from there)
            float torn1 = 1f;
            if (Acid && x > 0f) { float was = deep; deep = MeltFloor(u, v, s, way, bones, ribs, ref bare, ref layer, deep, out boned, out boneWay); if (deep > was + 0.0005f) { torn1 = 0.35f; fatLeft = Math.Clamp(1f - bare.T * 2f, 0f, 1f); } if (boned > 1.3f) torn1 = 0.02f; }
            V3 p = s + way * (deep + hole), t = Torn3(p, n, layer) * (1.35f * torn1 * on * (0.12f + 0.88f * fatLeft));
            lump = Dot(t, n);
            return p + t - n * (0.0012f * (1f - on));
        }
        // (some strings of what held it on, pulled out between him and a flap where that comes off him)
        for (int i = 0; i < webs.Count; i++)
        {
            var (top, wu, wv, w, soft) = webs[i];
            rnd = new Random((int)(seed * 65537f) + i * 2609);
            if (rnd.NextDouble() < 0.30 || FieldAt(wu, wv) < 0.004f) continue;
            wu += Fr(-0.003f, 0.003f); wv += Fr(-0.003f, 0.003f);
            V3 foot = Bared(wu, wv, 0.02f, out V3 fn, out V4 fw, out _, out _, out _, out _, out _), d = top - foot;
            // (none to be seen there as he lies: all of it in one place under the fat, so there are always as many points: SwingTo)
            bool none = soft < 0f || d.magnitude < 0.0025f || d.magnitude > 0.060f || Dot(d, fn) < 0.0008f;
            if (none) { d = fn * -0.0008f; soft = 0f; }
            const int K = 7;
            var path = new V3[K]; var ws = new V4[K];
            V3 aside = new V3(Fr(-1f, 1f), Fr(-1f, 1f), Fr(-1f, 1f)) * (d.magnitude * 0.06f);
            for (int k = 0; k < K; k++) { float t = k / (K - 1f); path[k] = foot - fn * 0.0008f + (d + fn * 0.0008f) * t + aside * (4f * t * (1f - t)); ws[k] = fw * (1f - t) + w * t; }
            int from0 = m.P.Count;
            // (thinner the farther it is pulled out)
            Rope(m, path, none ? 0.00001f : Math.Min(Fr(0.0006f, 0.0013f), 0.00002f / Math.Max(d.magnitude, 0.004f)) + 0.0002f, false, s1 + i * 0.9f, 5f, ws, 0.9f);
            const int Sides = 7;
            for (int k = from0; k < m.P.Count; k++) m.Uv2[k] = new V2(soft * ((k - from0) / Sides / (K - 1f)), 0.9f);
        }
        if (onlySkin) return (m, pit);                       // (158: only how what stands on him lies as he is turned: Turned)

        var fl = Region(sd, -0.0022f, out _);
        var fB = new UnderSkin[fl.P.Count];
        int nf = fl.P.Count;
        var fP = new V3[nf]; var fN = new V3[nf]; var fS = new V3[nf]; var fWay = new V3[nf]; var fW = new V4[nf]; var fLay = new float[nf]; var fDeep = new float[nf]; var fLump = new float[nf]; var fBone = new float[nf]; var fBoneW = new V3[nf];
        Parallel.For(0, nf, i => { var (u, v, d, _) = fl.P[i]; fP[i] = BaredAs(u, v, d, out fN[i], out fW[i], out fWay[i], out fS[i], out fLay[i], out fDeep[i], out fLump[i], out fB[i], out fBone[i], out fBoneW[i]); });
        if (Acid)
        {
            int bare1 = 0; MeltDeepest = 0f;
            for (int i = 0; i < nf; i++) { MeltDeepest = Math.Max(MeltDeepest, fDeep[i]); if (fBone[i] > 1.5f) bare1++; }
            MeltBone = nf > 0 ? bare1 / (float)nf : 0f;
            Floor = Math.Max(Floor, MeltDeepest);
        }
        var floorOf = new int[all];
        Array.Fill(floorOf, -1);
        for (int i = 0; i < nf; i++)
        {
            pit.Bend = fW[i];
            int q = pit.Add(fP[i], fBone[i] > 0.99f ? fBone[i] : 0.998f - 0.9f * Math.Clamp(fB[i].T, 0f, 1f), fLay[i], 0f, 1f);
            pit.Shut[q] = fBone[i] > 0.99f ? fBoneW[i] : new V3(fB[i].W, fB[i].L, fB[i].Id); pit.H[q] = Math.Max(0f, fDeep[i]);
            // (it lies open all over him, darker only in under his skin's edge and between its lumps)
            pit.Uv2[q] = new V2(0.5f + 0.5f * Math.Clamp(-fLump[i] / 0.0016f, -1f, 1f), Mix1(0.42f, 1f, Step01(-0.001f, 0.011f, fl.P[i].D)) * (1f - 0.28f * Math.Clamp(-fLump[i] / 0.0016f, 0f, 1f)) * (1f - 0.55f * Math.Clamp(fB[i].Pit / 0.006f, 0f, 1f)));
            // (172: down in what acid ate, darker the narrower it is there; bone stands up into the light)
            if (Acid && fDeep[i] > 0.004f) { float near = Math.Max(fl.P[i].D, 0f), dim = 1f - 0.55f * Math.Clamp(1f - near * 1.1f / fDeep[i], 0f, 1f) - 0.22f * Math.Clamp(fDeep[i] / 0.04f, 0f, 1f); var uv = pit.Uv2[q]; pit.Uv2[q] = new V2(uv.x, uv.y * dim * (fBone[i] > 1.6f ? 1.12f : 1f)); }
            if (fl.P[i].Node >= 0) floorOf[fl.P[i].Node] = i;
        }
        for (int t = 0; t + 2 < fl.T.Count; t += 3) Lit(pit, fl.T[t], fl.T[t + 1], fl.T[t + 2], fN[fl.T[t]]);

        // ---- lumps of it, small veins over it, blood gone thick, each at its own place on him (it stays there as more is bared)
        const float Grid = 0.021f;
        int gx0 = (int)MathF.Floor((lu + U0) / Grid), gx1 = (int)MathF.Ceiling((hu + U0) / Grid), gy0 = (int)MathF.Floor((lv + V0) / Grid), gy1 = (int)MathF.Ceiling((hv + V0) / Grid);
        for (int gy = gy0; gy <= gy1; gy++)
            for (int gx = gx0; gx <= gx1; gx++)
            {
                rnd = new Random((int)(seed * 23456f) + gx * 7349 + gy * 91297);
                float u = (gx + Fr(0.1f, 0.9f)) * Grid - U0, v = (gy + Fr(0.1f, 0.9f)) * Grid - V0, what = Fr(0f, 1f);
                if (u < lu || u > hu || v < lv || v > hv) continue;
                float x = SdAt(u, v);
                if (x < 0.007f || (Acid && Melted(u, v) > 0.0015f)) continue;
                V3 p = Bared(u, v, x, out V3 n, out V4 w, out _, out _, out _, out _, out _), al = Unit(fib - n * Dot(fib, n));
                float sdg = s1 + gx * 3.1f + gy * 1.7f;
                // (170: lumps of fat only where fat was left on him, nothing over his eyes, nose and teeth)
                var here = Flay(u, v, x, Skin(u, v, out V3 hn0, out _, out V3 hw0), hn0, hw0, bones, ribs);
                if (here.Dark > 0.05f || (what < 0.34f && here.T > 0.22f)) continue;
                if (what < 0.34f) { float r = Fr(0.0018f, 0.0040f); Bit(pit, p + n * (r * 0.1f), al, n, r * Fr(1f, 1.7f), r, r, w, 1f, Fr(0.72f, 0.92f), sdg, true); }
                else if (what < 0.46f) { float r = Fr(0.0014f, 0.0032f); Bit(pit, p, al, n, r * Fr(1.2f, 2.2f), r, r * 1.4f, w, 1f, 4f, sdg, true); }
                else if (what < 0.62f)
                {
                    // (a vein lying on it)
                    float a = Fr(0f, 6.28f), bow = Fr(-0.5f, 0.5f), len = Fr(0.018f, 0.045f), wu = u, wv = v;
                    var path = new List<V3>(); var ws = new List<V4>();
                    for (int k = 0; k < 12; k++)
                    {
                        float xx = SdAt(wu, wv);
                        if (xx < 0.004f) break;
                        V3 q = Bared(wu, wv, xx, out V3 qn, out V4 qw, out _, out _, out _, out _, out _);
                        path.Add(q + qn * 0.0002f); ws.Add(qw);
                        a += bow * 0.3f + Fr(-0.35f, 0.35f);
                        wu += MathF.Cos(a) * len / 11f; wv += MathF.Sin(a) * len / 11f;
                    }
                    if (path.Count > 4)
                    {
                        int from0 = pit.P.Count;
                        Rope(pit, path.ToArray(), Fr(0.0005f, 0.0009f), false, sdg, 1f, ws.ToArray(), 0.9f);
                        Tag(pit, from0, 4f, al, 0.003f);
                    }
                }
            }
        float SdAt(float u, float v)
        {
            float x = Math.Clamp((u - lu) / h, 0f, NU - 1.001f), y = Math.Clamp((v - lv) / h, 0f, NV - 1.001f);
            int i = (int)x, j = (int)y, k = j * NU + i;
            x -= i; y -= j;
            return (sd[k] * (1f - x) + sd[k + 1] * x) * (1f - y) + (sd[k + NU] * (1f - x) + sd[k + NU + 1] * x) * y;
        }

        if (bones == 4) FaceParts(pit, SdAt, lu, hu, lv, hv);

        // ---------------------------------------------------------------- the lid: over all the game draws there
        var ld = Region(sd, 0.0008f, out _);
        int nl = ld.P.Count;
        var lS = new V3[nl]; var lWay = new V3[nl]; var lW = new V4[nl]; var lN = new V3[nl]; var id = new int[nl];
        Parallel.For(0, nl, i =>
        {
            var (u, v, _, node) = ld.P[i];
            int q = node >= 0 ? floorOf[node] : -1;
            if (q >= 0) { lS[i] = fS[q]; lWay[i] = fWay[q]; lW[i] = fW[q]; lN[i] = fN[q]; }
            else lS[i] = Skin(u, v, out lN[i], out lW[i], out lWay[i]);
        });
        for (int i = 0; i < nl; i++)
        {
            var (u, v, d, _) = ld.P[i];
            float low = 0f;
            if (Lowest > 0f) { Cell(u, v, out int a, out float x, out float y); low = Mix(L, a, x, y); }
            V3 at = lS[i] + lWay[i] * (Math.Min(Deep(u, v), 0.010f) - Mix1(0.0002f, 0.0016f, Step01(0.0010f, 0.0040f, d)));
            pit.Bend = lW[i];
            id[i] = pit.Add(at, 9f, 0f, 0f, 1f);
            pit.Shut[id[i]] = lS[i] - lWay[i] * (low + 0.006f) - at;
        }
        for (int t = 0; t + 2 < ld.T.Count; t += 3) Lit(pit, id[ld.T[t]], id[ld.T[t + 1]], id[ld.T[t + 2]], lN[ld.T[t]]);

        for (int i = 0; i < 24 && nf > 0; i++) FloorAt.Add(fP[(int)((i + 0.5f) / 24f * nf) % nf]);
        if (m.Tips.Count == 0) m.Tips.Add(At);
        TornHead.Finish(m);
        TornHead.Finish(pit);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null;
        return (m, pit);

        // a triangle, facing the way n does
        static void Lit(TornHead.Part to, int a, int b, int c, V3 n)
        {
            V3 f = Cross(to.P[b] - to.P[a], to.P[c] - to.P[a]);
            if (Dot(f, n) < 0f) { (b, c) = (c, b); f = f * -1f; }
            to.T.Add(a); to.T.Add(b); to.T.Add(c);
            to.N[a] += f; to.N[b] += f; to.N[c] += f;
        }
        // where f is over iso, as triangles (its own points on the border); segs: that border, piece by piece
        (List<(float U, float V, float D, int Node)> P, List<int> T) Region(float[] f, float iso, out List<(int A, int B)> segs)
        {
            var P = new List<(float U, float V, float D, int Node)>(); var T = new List<int>(); var sg = new List<(int, int)>();
            var at = new int[all];
            Array.Fill(at, -1);
            var cuts = new Dictionary<int, int>();
            int Node(int q) { if (at[q] < 0) { at[q] = P.Count; P.Add((lu + q % NU * h, lv + q / NU * h, f[q], q)); } return at[q]; }
            int Cut(int a, int b, int type)
            {
                int key = Math.Min(a, b) * 3 + type;
                if (cuts.TryGetValue(key, out int i)) return i;
                float t = Math.Clamp((f[a] - iso) / (f[a] - f[b]), 0.001f, 0.999f), ua = lu + a % NU * h, va = lv + a / NU * h, ub = lu + b % NU * h, vb = lv + b / NU * h;
                cuts[key] = i = P.Count;
                P.Add((ua + (ub - ua) * t, va + (vb - va) * t, iso, -1));
                return i;
            }
            void Tri(int a, int b, int c, int ab, int bc, int ca)
            {
                bool ia = f[a] > iso, ib = f[b] > iso, ic = f[c] > iso;
                if (!ia && !ib && !ic) return;
                if (ia && ib && ic) { T.Add(Node(a)); T.Add(Node(b)); T.Add(Node(c)); return; }
                // (a: the one that is unlike the other two)
                if (ib != ia && ib != ic) { (a, b, c) = (b, c, a); (ab, bc, ca) = (bc, ca, ab); (ia, ib, ic) = (ib, ic, ia); }
                else if (ic != ia && ic != ib) { (a, b, c) = (c, a, b); (ab, bc, ca) = (ca, ab, bc); (ia, ib, ic) = (ic, ia, ib); }
                int x = Cut(a, b, ab), y = Cut(c, a, ca);
                sg.Add((x, y));
                if (ia) { T.Add(Node(a)); T.Add(x); T.Add(y); return; }
                int nb = Node(b), nc = Node(c);
                T.Add(x); T.Add(nb); T.Add(nc); T.Add(x); T.Add(nc); T.Add(y);
            }
            for (int j = 0; j + 1 < NV; j++)
                for (int i = 0; i + 1 < NU; i++)
                {
                    int a = j * NU + i, b = a + 1, c = a + NU, d = c + 1;
                    Tri(a, b, c, 0, 2, 1);
                    Tri(b, d, c, 1, 0, 2);
                }
            segs = sg;
            return (P, T);
        }
        static void Smooth(List<(float U, float V)> p, int times)
        {
            int n = p.Count;
            for (int t = 0; t < times; t++)
            {
                var q = p.ToArray();
                for (int i = 0; i < n; i++) { var a = q[(i + n - 1) % n]; var b = q[(i + 1) % n]; p[i] = (0.25f * a.U + 0.5f * q[i].U + 0.25f * b.U, 0.25f * a.V + 0.5f * q[i].V + 0.25f * b.V); }
            }
        }
        // a closed line, n points of it as far apart
        static (float[] U, float[] V) Spaced(List<(float U, float V)> p, int n)
        {
            float whole = 0f;
            for (int i = 0; i < p.Count; i++) { var q = p[(i + 1) % p.Count]; whole += MathF.Sqrt(Sq(q.U - p[i].U) + Sq(q.V - p[i].V)); }
            var o = new List<(float U, float V)>(n);
            float gone = 0f; int at = 0;
            var (x, y) = (p[0], p[1 % p.Count]);
            float seg = MathF.Sqrt(Sq(y.U - x.U) + Sq(y.V - x.V));
            for (int j = 0; j < n; j++)
            {
                float to = whole * j / n;
                while (gone + seg < to && at + 1 < p.Count) { gone += seg; at++; x = p[at]; y = p[(at + 1) % p.Count]; seg = MathF.Sqrt(Sq(y.U - x.U) + Sq(y.V - x.V)); }
                float t = Math.Clamp((to - gone) / Math.Max(seg, 1e-7f), 0f, 1f);
                o.Add((x.U + (y.U - x.U) * t, x.V + (y.V - x.V) * t));
            }
            Smooth(o, 2);
            var U = new float[n]; var V = new float[n];
            for (int j = 0; j < n; j++) (U[j], V[j]) = o[j];
            return (U, V);
        }
    }
    // places on the raw side of a flap, close to where it comes off him (and where on him it was, how far it goes with the hand): strings of what held it on
    private readonly List<(V3 P, float U, float V, V4 W, float Soft)> webs = new();

    // how a flap turns as he lies: lying back over his skin (0), standing off it (pi / 2), hanging out over the strip it came off (more)
    private float TurnOf(PullStrip s)
    {
        var (u, v) = s.Way[^1];
        _ = Skin(u, v, out V3 hn, out _, out _);
        V3 h3 = Skin(u + s.Pu * 0.004f, v + s.Pv * 0.004f, out _, out _, out _) - Skin(u - s.Pu * 0.004f, v - s.Pv * 0.004f, out _, out _, out _);
        h3 = Unit(h3 - hn * Dot(h3, hn));
        float ga = Dot(Down, Down) > 0.5f ? Dot(h3, Down) : 0f, gb = Dot(Down, Down) > 0.5f ? Math.Max(Dot(hn, Down), 0f) : 0f, pull = MathF.Sqrt(ga * ga + gb * gb);
        float th = pull > 1e-3f ? Math.Min(MathF.Atan2(gb, ga), 2.6f) : 0f;
        return 0.18f + (th - 0.18f) * Step01(0.25f, 0.65f, pull);
    }

    // false: nothing of his skin left there for it to hang on (another strip took that off too)
    private bool PulledFlap(TornHead.Part m, PullStrip q0, float thick)
    {
        float pu = q0.Pu, pv = q0.Pv, seed = q0.Seed;
        bool held = q0.Held;
        var rnd = new Random((int)(seed * 31313f) + 5);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float au = -pv, av = pu, half = q0.Half * 0.95f, whole = q0.Long(), s1 = seed * 41.3f;
        var (fu, fv) = q0.Way[^1];
        // (171: as many strips of it as it is wide: he can be skinned a whole chest at a time)
        int FC = Math.Clamp((int)(2f * half / 0.0088f) | 1, 11, 45), FR = Math.Clamp((int)(whole / 0.0045f) + 6, 15, 46);
        float colW = 2f * half / (FC - 1f), lenK = F(0.93f, 0.99f), narrow = F(0.06f, 0.20f), own = TurnOf(q0);
        float swing = (0.12f + 0.88f * Step01(0.5f, 1.4f, own)) * 0.8f;
        bool down = Dot(Down, Down) > 0.5f;
        // where the hole ends on along each strip of it (its edge past where the skin came loose last)
        var hiAt = new float[FC];
        int nowhere = 0;
        for (int c = 0; c < FC; c++)
        {
            float a = -half + colW * c, s = 0f;
            for (; s < 0.030f; s += 0.001f) if (Within(fu + a * au + s * pu, fv + a * av + s * pv) <= 0f) break;
            if (s > 0.0285f) nowhere++;
            hiAt[c] = s < 0.0005f ? 0f : s;
        }
        if (nowhere > FC * 2 / 3) return false;
        if (nowhere > 0) { float lo = 0f; int n0 = 0; foreach (float x in hiAt) if (x < 0.0285f) { lo += x; n0++; } for (int c = 0; c < FC; c++) if (hiAt[c] > 0.0285f) hiAt[c] = lo / Math.Max(n0, 1); }
        { var e = (float[])hiAt.Clone(); for (int c = 0; c < FC; c++) hiAt[c] = (e[Math.Max(c - 1, 0)] + 2f * e[c] + e[Math.Min(c + 1, FC - 1)]) * 0.25f; }
        PeelTurn = Math.Max(PeelTurn, own); PeelHangs |= own > 0.45f;
        int n = FC * FR;
        var P = new V3[n]; var Nr = new V3[n]; var Was = new V3[n]; var Wn = new V3[n]; var Sk = new V3[n]; var flat = new V2[n];
        var Sf = new float[n]; var Hh = new float[n]; var Th = new float[n]; var Fr = new float[n]; var Wc = new V4[FC]; var Wu = new float[n]; var Wv = new float[n];
        // the middle of the line it hangs on, and the way to the hand
        float hm = hiAt[FC / 2];
        V3 at0 = Drawn(fu + hm * pu, fv + hm * pv, out V3 hnM), toHand = q0.To - at0;
        float straight = toHand.magnitude, slack = Math.Max(0f, whole * lenK - straight), folds = Math.Clamp(half / 0.05f, 1f, 2.6f);
        for (int c = 0; c < FC; c++)
        {
            float a = -half + colW * c, x = 2f * c / (FC - 1f) - 1f, ax = MathF.Abs(x), hi = hiAt[c];
            float L = Math.Max(0.004f, whole * lenK * (0.95f + 0.10f * Noise(new V3(a * 25f, s1, 3.1f))) * (1f - 0.10f * MathF.Pow(ax, 2.5f)) * (0.98f + 0.04f * Noise(new V3(a * 140f, s1, 9.7f))));
            PeelLong = Math.Max(PeelLong, L);
            float hu = fu + a * au + hi * pu, hv = fv + a * av + hi * pv;
            Wc[c] = WAt(hu, hv);
            _ = Drawn(hu, hv, out V3 hn);
            V3 h3 = Drawn(hu + pu * 0.004f, hv + pv * 0.004f, out _) - Drawn(hu - pu * 0.004f, hv - pv * 0.004f, out _);
            h3 = Unit(h3 - hn * Dot(h3, hn));
            V3 a3 = Drawn(hu + au * 0.004f, hv + av * 0.004f, out _) - Drawn(hu - au * 0.004f, hv - av * 0.004f, out _);
            a3 = Unit(a3 - hn * Dot(a3, hn));
            // (171: up out of the wound and over its edge; it came up through his skin past the edge, and a strip of him showed along the fold)
            V3 start = Drawn(hu - pu * 0.0045f, hv - pv * 0.0045f, out _) - hn * 0.0035f;
            float sgn = Dot(Cross(a3, h3), hn) > 0f ? -1f : 1f;      // (so that Cross(a3, along) x sgn is its skin side: down, lying back)
            for (int r = 0; r < FR; r++)
            {
                float f = r / (FR - 1f), t = L * f;
                int id = c * FR + r;
                float wf = 1f - narrow * MathF.Pow(f, 1.3f), da = a * (wf - 1f) + ax * ax * ax * (Noise(new V3(x * 3f, f * 6f, s1 + 5f)) - 0.5f) * 0.007f * Step01(0f, 0.25f, f);
                flat[id] = new V2(a + da, t);
                if (held)
                {
                    // held: from where it hangs on up into the jaws, gathered there; what is too long hangs down in between
                    float g = 0.012f + (half - 0.012f) * (1f - Step01(0.35f, 1f, f)), k = half > 0.013f ? g / half : 1f;
                    V3 mid = at0 + toHand * f, bend = Unit(a3 * (1f - f) + Unit(Cross(Unit(toHand), hnM)) * (Dot(Cross(Unit(toHand), hnM), a3) < 0f ? -f : f) + a3 * 0.001f);
                    float ease = Step01(0f, 0.22f, f);
                    V3 p = start * (1f - ease) + (mid + bend * (a * k + da)) * ease + (a3 * (da * (1f - ease)) + toHand * (f * (1f - ease)));
                    float sag = Math.Min(MathF.Sqrt(slack * Math.Max(straight, 0.01f) * 0.375f), 0.05f) * 4f * f * (1f - f);
                    if (down) p += Down * sag;
                    // (pleats, where it is gathered)
                    V3 al = Unit(toHand), nn = Unit(Cross(bend, al)) * sgn;
                    p += nn * (0.0032f * folds * Step01(0.25f, 0.9f, f) * MathF.Sin(x * 9.5f * folds + s1) * (1f - 0.35f * ax));
                    P[id] = p;
                    Nr[id] = Unit(nn * Math.Max(ease, 0.05f) + (hn * -1f) * (1f - ease));
                }
                else
                {
                    // (171: how it lies is Drape's: here only out from where it hangs on)
                    P[id] = r == 0 ? start : start + hn * 0.0055f + h3 * (0.0012f + t) + a3 * da;
                    Nr[id] = hn * -1f;
                }
                // where it was: on him, along the way it came loose
                WayAt(q0, whole - t, out float wu, out float wv, out float dx, out float dy);
                wu += -dy * (a + da); wv += dx * (a + da);
                if (t < 0.002f) { wu = hu; wv = hv; }
                Was[id] = Skin(wu, wv, out V3 wn, out _, out _) + wn * 0.0009f; Wn[id] = wn;
                Wu[id] = wu; Wv[id] = wv;
                Sk[id] = MapAt(wu, wv);
                Hh[id] = 0.02f + t;
                Sf[id] = held ? MathF.Pow(f, 1.35f) : swing * Math.Clamp(L / 0.045f, 0f, 1f) * f * f;
                Fr[id] = Math.Max(0f, Math.Min(L - t, Math.Min(c, FC - 1 - c) * colW * wf));
                Th[id] = thick * (0.85f + 0.3f * Noise(new V3(c * 0.71f, f * 8f, s1 + 7f))) * (r == 0 ? 0.5f : 1f);
            }
        }
        Drape(FC, FR, P, Nr, Th, Wc, Sf, held, flat, q0.Laid, Math.Min(Pulls.IndexOf(q0), 4));
        int from = m.P.Count;
        FlapMesh(m, FC, FR, P, Nr, Was, Wn, Sk, Sf, Hh, Th, Fr, Wc);
        if (q0.Laid?.Now is { } lay && lay.Flat == flat) { lay.From = from; lay.To = m.P.Count; lay.Sk = Sk; lay.Sf = Sf; }
        // (strings of what held it on, between him and its raw side: only where it stands up off him)
        if (held || down)
            for (int c = 1; c < FC - 1; c++)
            {
                if (FC > 25 && c % 3 != 1) continue;
                for (int r = 1; r < FR; r++)
                {
                    int id = c * FR + r;
                    // (by its row, not by how it lies: always as many)
                    float tn = whole * lenK * r / (FR - 1f);
                    if (tn > 0.026f) break;
                    if (tn < 0.004f || (c * 7 + r * 3) % 4 == 0) continue;
                    webs.Add((P[id] - Nr[id] * (Th[id] * 0.8f), Wu[id], Wv[id], Wc[c], held || own > 0.45f ? Sf[id] : -1f));
                }
            }
        return true;
    }

    /// <summary>(171) the points of a flap's mesh (FlapMesh, in the same order) from its sheet as it lies now: a piece torn off him, moving</summary>
    public static void FlapPose(int FC, int FR, V3[] P, V3[] N, float[] Th, V3[] outP, V3[] outN)
    {
        int at = 0;
        for (int i = 0; i < FC * FR; i++)
        {
            outP[at] = P[i]; outN[at++] = N[i];
            outP[at] = P[i] - N[i] * Th[i]; outN[at++] = N[i] * -1f;
        }
        void Edge(int id)
        {
            int c = id / FR, r = id % FR;
            V3 o = default;
            if (c == 0) o += P[id] - P[FR + r];
            if (c == FC - 1) o += P[id] - P[(FC - 2) * FR + r];
            if (r == FR - 1) o += P[id] - P[c * FR + FR - 2];
            if (r == 0) o += P[id] - P[c * FR + 1];
            o = o - N[id] * Dot(o, N[id]);
            o = o.sqrMagnitude > 1e-14f ? Unit(o) : N[id];
            float th = Th[id];
            outP[at] = P[id]; outN[at++] = Unit(o + N[id] * 0.6f);
            outP[at] = P[id] - N[id] * (th * 0.5f) + o * (th * 0.45f); outN[at++] = o;
            outP[at] = P[id] - N[id] * th; outN[at++] = Unit(o - N[id] * 0.6f);
        }
        for (int r = 0; r < FR; r++) Edge(r);
        for (int c = 1; c < FC; c++) Edge(c * FR + FR - 1);
        for (int r = FR - 2; r >= 0; r--) Edge((FC - 1) * FR + r);
        for (int c = FC - 2; c >= 0; c--) Edge(c * FR);
    }
}
}