using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// What a head looks like where part of it was blown away (no Unity types but V3, so it can be tested alone).
/// The game can only cut it flat. So from the skin of the whole head (read off the game's mesh) and the skull's
/// shape, the surface is carried on past that flat cut up to a ragged edge: skin in flaps that curl outwards, the
/// meat under it, the broken edge of the skull inside, shreds hanging off (Rim); and what is missing is broken into
/// pieces of scalp and skull (Shards). All in the space the skin is given in.
/// </summary>
internal sealed class TornHead
{
    // Kind: 0 skin, 1 meat, 2 the skull's outside, 3 its broken edge, 4 its inside, 5 a shred. Edge: how far from the
    // torn edge (m; meat: how deep under the skin). Soft: how freely it swings. Sky: 1 in the open .. 0 deep inside.
    internal sealed class Part
    {
        public readonly List<V3> P = new(), N = new(), Shut = new();     // Shut: from there to where it was before it folded out
        public readonly List<V2> Uv = new(), Uv2 = new();
        public readonly List<V3> Sk = new();                 // skin: where it is on the game's skin map (x, y), z = 1 if that is known
        public readonly List<int> T = new();
        public readonly List<V3> Tips = new();               // places on the edge, for blood to drip from
        public V3 C, X, Y, Z;                                // a shard: where it was (its middle), its own axes (Y out of the head)
        public float R = 1f, Lo, Hi;                         // .. its size: the mesh is made 1 across its radius; its lowest and highest point
        public bool Bare;
        public V4 Bend;                                        // how far what is added now goes with each of four other bones
        public bool Bends;                                   // .. (its mesh must say so for every point, also where that is nothing)
        public readonly List<V4> W = new();                  // .. each point
        public readonly List<float> H = new();                // how far above the cut (m; only the skin has it)
        // (156) another one added to it, as it is
        internal void Append(Part q)
        {
            int at = P.Count;
            P.AddRange(q.P); N.AddRange(q.N); Shut.AddRange(q.Shut); Sk.AddRange(q.Sk); H.AddRange(q.H); W.AddRange(q.W); Uv.AddRange(q.Uv); Uv2.AddRange(q.Uv2); Tips.AddRange(q.Tips);
            foreach (int i in q.T) T.Add(at + i);
        }
        internal int Add(V3 p, float kind, float edge, float soft, float sky) { P.Add(p); N.Add(default); Shut.Add(default); Sk.Add(default); H.Add(1f); W.Add(Bend); Uv.Add(new V2(kind, edge)); Uv2.Add(new V2(soft, sky)); return P.Count - 1; }

        // A sheet of his skin laid over him (a gash's, a caved-in head's: triangles t0..t1): H becomes at most how far each point
        // lies from the sheet's own outer edge, along it (m). Its outline isn't only where it was meant to end: where his skin
        // belongs to another part, or the lattice ends, it is cut off straight, and there it ended plain and in a line (owner,
        // "a visible outline around the gore ... with basically every gore change"). The edges along the cuts (Uv.y, how far
        // from a cut, under `inner`) don't count: they are its lips. The shader gives the outer band over to what the game drew.
        internal void FromOuterEdge(int t0, int t1, float inner)
        {
            if (t1 - t0 < 3) return;
            // (87: in plain arrays, with a heap of its own: with dictionaries and a sorted set this was half of a gash's making,
            // 30-110 ms in the bench, and the game waited for that in the frame of the blow; owner, "very laggy with large melee wounds")
            int nv = P.Count, nk = 0;
            var keys = new long[(t1 - t0) / 3 * 3];
            static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            for (int t = t0; t + 2 < t1; t += 3) { keys[nk++] = Key(T[t], T[t + 1]); keys[nk++] = Key(T[t + 1], T[t + 2]); keys[nk++] = Key(T[t + 2], T[t]); }
            Array.Sort(keys, 0, nk);
            // (each edge once, its neighbours in one array: how many each point has first)
            var start = new int[nv + 1];
            for (int i = 0; i < nk;)
            {
                int j = i + 1;
                while (j < nk && keys[j] == keys[i]) j++;
                start[(int)(keys[i] >> 32) + 1]++; start[(int)(keys[i] & 0xffffffff) + 1]++;
                i = j;
            }
            for (int v = 0; v < nv; v++) start[v + 1] += start[v];
            var fill = new int[nv];
            Array.Copy(start, fill, nv);
            var nbr = new int[start[nv]];
            var len = new float[start[nv]];
            var dist = new float[nv];
            for (int v = 0; v < nv; v++) dist[v] = float.MaxValue;
            var heap = new Heap();
            for (int i = 0; i < nk;)
            {
                int j = i + 1;
                while (j < nk && keys[j] == keys[i]) j++;
                int a = (int)(keys[i] >> 32), b = (int)(keys[i] & 0xffffffff);
                float l = (P[a] - P[b]).magnitude;
                nbr[fill[a]] = b; len[fill[a]++] = l;
                nbr[fill[b]] = a; len[fill[b]++] = l;
                // (an edge only one triangle has: the outline; not its lips along a cut)
                if (j - i == 1 && Uv[a].y >= inner && Uv[b].y >= inner)
                {
                    if (dist[a] > 0f) { dist[a] = 0f; heap.Push(0f, a); }
                    if (dist[b] > 0f) { dist[b] = 0f; heap.Push(0f, b); }
                }
                i = j;
            }
            while (heap.N > 0)
            {
                var (d, v) = heap.Pop();
                if (d > dist[v]) continue;
                if (d > 0.08f) break;
                for (int e = start[v]; e < start[v + 1]; e++)
                {
                    int w = nbr[e];
                    float nd = d + len[e];
                    if (dist[w] <= nd) continue;
                    dist[w] = nd;
                    heap.Push(nd, w);
                }
            }
            for (int v = 0; v < nv; v++) if (dist[v] < H[v]) H[v] = dist[v];
        }
    }

    // the smallest first (no PriorityQueue in Unity's .NET, where the bench runs this)
    private sealed class Heap
    {
        private float[] k = new float[256];
        private int[] v = new int[256];
        public int N;
        public void Push(float d, int i)
        {
            if (N == k.Length) { Array.Resize(ref k, N * 2); Array.Resize(ref v, N * 2); }
            int c = N++;
            while (c > 0) { int p = (c - 1) >> 1; if (k[p] <= d) break; k[c] = k[p]; v[c] = v[p]; c = p; }
            k[c] = d; v[c] = i;
        }
        public (float D, int V) Pop()
        {
            float d0 = k[0]; int v0 = v[0];
            float d = k[--N]; int i = v[N], c = 0;
            while (true)
            {
                int l = 2 * c + 1;
                if (l >= N) break;
                int m = l + 1 < N && k[l + 1] < k[l] ? l + 1 : l;
                if (k[m] >= d) break;
                k[c] = k[m]; v[c] = v[m]; c = m;
            }
            if (N > 0) { k[c] = d; v[c] = i; }
            return (d0, v0);
        }
    }

    private const int Az = 150, El = 36;
    private const float Low = -0.36f, High = 1.55f, Bone = 0.007f;
    private readonly V3 o, n, e1, e2, eggC, eggS;
    private readonly float[] far = new float[(El + 1) * Az];
    private readonly V3[] nor = new V3[(El + 1) * Az];
    private readonly V3[] map = new V3[(El + 1) * Az];        // the game's skin map there (Part.Sk)
    private readonly float[] mapFar = new float[(El + 1) * Az];
    private bool[] sure;                                     // read off his skin, not worked out (Fill)
    private const float Flesh = 0.022f;                       // skin and bone over the skull's inside, where nothing better is known
    public bool Ok;
    public float Seen;                                       // how much of it (0..1) was read off the skin, not worked out from the skull

    // tris, norms: the head's skin, three points a triangle (parts of it may be missing); p, up: the flat cut, up = towards
    // what is gone; egg: the skull's inside; face: the cut's own triangles, for where exactly the skin ends on it
    public TornHead(List<V3> tris, List<V3> norms, V3 p, V3 up, SkullHollow.Egg egg, List<V3> face = null, List<V2> uvs = null)
    {
        n = up;
        eggC = egg.C; eggS = egg.S;
        o = eggC - n * Dot(eggC - p, n);
        e1 = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, new V3(0f, 1f, 0f)) : Cross(n, new V3(1f, 0f, 0f)));
        e2 = Cross(n, e1);
        if (Ray(o, n, 0f) <= 0.004f && Ray(o, n * -1f, 0f) <= 0.004f) return;
        int hits = 0;
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            V3 a = tris[t] - o, b = tris[t + 1] - o, c = tris[t + 2] - o, m = (a + b + c) * (1f / 3f);
            float ml = m.magnitude;
            if (ml < 0.02f || ml > 0.25f) continue;
            m = m * (1f / ml);
            float least = Math.Min(Dot(Unit(a), m), Math.Min(Dot(Unit(b), m), Dot(Unit(c), m))) - 0.002f;
            V3 ab = b - a, ac = c - a;
            for (int j = 0; j <= El; j++)
            {
                float el = ElOf(j), ce = MathF.Cos(el), se = MathF.Sin(el), un = Dot(m, n);
                // (the nearest any direction of this row comes to the triangle's)
                float flat = MathF.Sqrt(Math.Max(0f, 1f - un * un));
                if (ce * flat + se * un < least) continue;
                for (int i = 0; i < Az; i++)
                {
                    float az = 6.2831853f * i / Az;
                    var d = (e1 * MathF.Cos(az) + e2 * MathF.Sin(az)) * ce + n * se;
                    if (Dot(d, m) < least) continue;
                    V3 q = Cross(d, ac);
                    float det = Dot(ab, q);
                    if (MathF.Abs(det) < 1e-12f) continue;
                    float f = 1f / det, u = -Dot(a, q) * f;
                    if (u < -1e-3f || u > 1.001f) continue;
                    V3 w = Cross(a * -1f, ab);
                    float v = Dot(d, w) * f;
                    if (v < -1e-3f || u + v > 1.001f) continue;
                    float r = Dot(ac, w) * f;
                    int k = j * Az + i;
                    if (r < 0.03f || r > 0.25f) continue;
                    if (uvs != null && t + 2 < uvs.Count && r > mapFar[k])
                    {
                        mapFar[k] = r;
                        V2 m0 = uvs[t], m1 = uvs[t + 1], m2 = uvs[t + 2];
                        map[k] = new V3(m0.x * (1f - u - v) + m1.x * u + m2.x * v, m0.y * (1f - u - v) + m1.y * u + m2.y * v, 1f);
                    }
                    if (r <= far[k]) continue;
                    if (far[k] <= 0f) hits++;
                    far[k] = r;
                    nor[k] = Unit(norms[t] * (1f - u - v) + norms[t + 1] * u + norms[t + 2] * v);
                }
            }
        }
        Seen = hits / (float)far.Length;
        Fill();
        if (face != null) Meet(face);
        Ok = true;
    }

    // Where there was no skin to read (the game's mesh holds only part of it): the skull's own shape with flesh over it,
    // eased into what is known round about. So there is always a rim: without one the head was just cut flat.
    private void Fill()
    {
        int all = far.Length;
        var plain = new float[all];
        var share = new float[all];
        var was = new float[all];
        var known = sure = new bool[all];
        float sum = 0f;
        int n0 = 0;
        for (int j = 0; j <= El; j++)
            for (int i = 0; i < Az; i++)
            {
                int k = j * Az + i;
                plain[k] = Math.Clamp(Ray(o, Dir(6.2831853f * i / Az, ElOf(j)), Flesh), 0.035f, 0.2f);
                float f = far[k] / plain[k];
                // (an ear, a nose: fine; the shoulder behind him: not)
                known[k] = f > 0.6f && f < 1.6f;
                if (known[k]) { share[k] = f; sum += f; n0++; }
            }
        if (n0 == all) return;
        float mean = n0 > all / 50 ? sum / n0 : 1f;
        for (int k = 0; k < all; k++) if (!known[k]) share[k] = mean;
        for (int go = 0; go < 90; go++)
        {
            (was, share) = (share, was);
            for (int j = 0; j <= El; j++)
                for (int i = 0; i < Az; i++)
                {
                    int k = j * Az + i;
                    if (known[k]) { share[k] = was[k]; continue; }
                    int up0 = Math.Max(j - 1, 0) * Az + i, dn = Math.Min(j + 1, El) * Az + i;
                    // (a row is 150 steps of 2.4 degrees, a column 33 of 3: about alike)
                    share[k] = 0.24f * (was[j * Az + (i + Az - 1) % Az] + was[j * Az + (i + 1) % Az] + was[up0] + was[dn]) + 0.04f * mean;
                }
        }
        for (int j = 0; j <= El; j++)
            for (int i = 0; i < Az; i++)
            {
                int k = j * Az + i;
                if (known[k]) continue;
                var d = Dir(6.2831853f * i / Az, ElOf(j));
                far[k] = plain[k] * share[k];
                V3 q = o + d * far[k] - eggC, s = new(eggS.x + Flesh, eggS.y + Flesh, eggS.z + Flesh);
                nor[k] = Unit(new V3(q.x / (s.x * s.x), q.y / (s.y * s.y), q.z / (s.z * s.z)));
            }
    }

    // The cut's own outline: there the rim has to start, whatever the skin read like.
    private void Meet(List<V3> face)
    {
        var edge = new float[Az];
        for (int t = 0; t + 2 < face.Count; t += 3)
            for (int e = 0; e < 3; e++)
            {
                V3 a = face[t + e] - o, b = face[t + (e + 1) % 3] - o;
                float ax = Dot(a, e1), ay = Dot(a, e2), bx = Dot(b, e1), by = Dot(b, e2), dx = bx - ax, dy = by - ay;
                for (int i = 0; i < Az; i++)
                {
                    float an = 6.2831853f * i / Az, cx = MathF.Cos(an), cy = MathF.Sin(an), det = cx * dy - cy * dx;
                    if (MathF.Abs(det) < 1e-9f) continue;
                    float r = (ax * dy - ay * dx) / det, u = (ax * cy - ay * cx) / det;
                    if (r > edge[i] && u >= -1e-3f && u <= 1.001f) edge[i] = r;
                }
            }
        for (int i = 0; i < Az; i++)
        {
            float was = Skin(6.2831853f * i / Az, 0f, out _);
            if (edge[i] < 0.03f || edge[i] > 0.2f || was < 0.01f) continue;
            float by = Math.Clamp(edge[i] / was, 0.6f, 1.6f) - 1f;
            for (int j = 0; j <= El; j++) far[j * Az + i] *= 1f + by * (1f - Step01(0.04f, 0.45f, MathF.Abs(ElOf(j))));
        }
    }

    private static float ElOf(int j) => Low + (High - Low) * j / El;
    private V3 Dir(float az, float el) => (e1 * MathF.Cos(az) + e2 * MathF.Sin(az)) * MathF.Cos(el) + n * MathF.Sin(el);

    // the skin that way
    private float Skin(float az, float el, out V3 nn)
    {
        float x = az / 6.2831853f * Az, y = Math.Clamp((el - Low) / (High - Low) * El, 0f, El - 0.001f);
        x -= MathF.Floor(x / Az) * Az;
        int i = (int)x % Az, j = (int)y, i1 = (i + 1) % Az;
        float u = x - (int)x, v = y - j;
        int a = j * Az + i, b = j * Az + i1, c = a + Az, d = b + Az;
        nn = Unit((nor[a] * (1f - u) + nor[b] * u) * (1f - v) + (nor[c] * (1f - u) + nor[d] * u) * v);
        return (far[a] * (1f - u) + far[b] * u) * (1f - v) + (far[c] * (1f - u) + far[d] * u) * v;
    }
    private bool Sure(float az, float el)
    {
        if (sure == null) return true;
        int i = (int)(az / 6.2831853f * Az) % Az, j = Math.Clamp((int)((el - Low) / (High - Low) * El), 0, El - 1), i1 = (i + 1) % Az;
        return sure[j * Az + i] && sure[j * Az + i1] && sure[(j + 1) * Az + i] && sure[(j + 1) * Az + i1];
    }
    // where that is on the game's skin map (not across its seam)
    private V3 Map(float az, float el)
    {
        float x = az / 6.2831853f * Az, y = Math.Clamp((el - Low) / (High - Low) * El, 0f, El - 0.001f);
        x -= MathF.Floor(x / Az) * Az;
        int i = (int)x % Az, j = (int)y, i1 = (i + 1) % Az;
        float u = x - (int)x, v = y - j;
        V3 a = map[j * Az + i], b = map[j * Az + i1], c = map[(j + 1) * Az + i], d = map[(j + 1) * Az + i1];
        if (a.z + b.z + c.z + d.z < 3.5f) return default;
        float wide = Math.Max(Math.Max(MathF.Abs(a.x - d.x), MathF.Abs(b.x - c.x)), Math.Max(MathF.Abs(a.y - d.y), MathF.Abs(b.y - c.y)));
        if (wide > 0.06f) return default;
        return (a * (1f - u) + b * u) * (1f - v) + (c * (1f - u) + d * u) * v;
    }
    private float SkinD(V3 d, out V3 nn) => Skin(MathF.Atan2(Dot(d, e2), Dot(d, e1)) + 6.2831853f, MathF.Asin(Math.Clamp(Dot(d, n), -1f, 1f)), out nn);

    // the skull's inside that way, or so much further out
    private float Ray(V3 from, V3 d, float more)
    {
        V3 s = new(eggS.x + more, eggS.y + more, eggS.z + more), q = from - eggC;
        V3 u = new(q.x / s.x, q.y / s.y, q.z / s.z), v = new(d.x / s.x, d.y / s.y, d.z / s.z);
        float A = Dot(v, v), B = Dot(u, v), C = Dot(u, u) - 1f, D = B * B - A * C;
        return D <= 0f ? 0f : (-B + MathF.Sqrt(D)) / A;
    }
    private void Layers(V3 d, float skin, out float boneOut, out float boneIn)
    {
        boneOut = Math.Clamp(Ray(o, d, Bone), 0.02f, skin - 0.004f);
        boneIn = Math.Min(Ray(o, d, 0f) * 0.985f, boneOut - 0.004f);
    }

    // ================================================================ what stands up round the break

    // How far up a column of skin goes (its arc from the cut, m, and how high that is) before it is past one of the
    // breaks: planes of our own, in any direction (the game's flat cut can only lie where it misses his trunk).
    private void Until(float az, List<SkullHollow.Plane> breaks, float most, out float arc, out float el)
    {
        arc = 0f; el = 0f;
        bool Past(V3 q) { if (breaks != null) foreach (var b in breaks) if (Dot(o + q - b.P, b.N) > 0f) return true; return false; }
        var was = Dir(az, 0f) * Skin(az, 0f, out _);
        if (Past(was)) return;
        while (el < most)
        {
            var q = Dir(az, el + 0.02f) * Skin(az, el + 0.02f, out _);
            if (Past(q)) return;
            arc += (q - was).magnitude;
            el += 0.02f;
            was = q;
        }
    }

    // A break has to leave the top of the (cut) head open, or the skin past the hole would hang on nothing: turned as
    // little as it takes.
    public SkullHollow.Plane Fit(SkullHollow.Plane b)
    {
        for (int go = 0; go < 30; go++)
        {
            float lean = 9f;
            for (int i = 0; i < 12; i++) { float az = 6.2831853f * i / 12; lean = Math.Min(lean, Dot(o + Dir(az, 1.35f) * Skin(az, 1.35f, out _) - b.P, b.N)); }
            if (lean > 0.004f) break;
            b.N = Unit(b.N + n * 0.08f);
            if (go > 14) b.P = b.P - b.N * 0.004f;
        }
        return b;
    }

    // high: how far it reaches past the break at most (m); curl: how far flaps fold back (radians); gone: other cuts in
    // this head, nothing stands past them; breaks: where it is broken, if not at the flat cut; petals: > 0: nothing is
    // missing, it burst open like a flower in so many pieces
    public Part Rim(float high, float curl, float seed, List<SkullHollow.Plane> gone, List<SkullHollow.Plane> breaks = null, int petals = 0)
    {
        var m = new Part();
        var rnd = new Random((int)(seed * 99991f) + 17);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        bool bloom = petals > 0, side = !bloom && breaks != null && breaks.Count > 0;
        // the tears between the flaps, and how far each is folded out
        int flaps = bloom ? petals : 5 + rnd.Next(4), plates = 12 + rnd.Next(6);
        var tear = new float[flaps];
        var fold = new float[flaps];
        var size = new float[flaps];
        float turned = bloom ? F(0f, 6.2831853f) : 0f, odd = bloom ? 0.13f : 0.3f;
        for (int i = 0; i < flaps; i++)
        {
            tear[i] = (i + F(-odd, odd)) / flaps * 6.2831853f;
            size[i] = bloom ? F(0.46f, 0.64f) : F(0.60f, 0.84f);      // (petals a quarter shorter: owner, "a bit too exaggerated")
            fold[i] = bloom ? F(0.20f, 0.50f) : rnd.NextDouble() < 0.62 ? F(0.45f, 1f) : F(-0.10f, 0.22f);
        }
        var crackAt = new float[plates];
        var crackTo = new float[plates];
        for (int i = 0; i < plates; i++) { crackAt[i] = (i + F(-0.38f, 0.38f)) / plates * 6.2831853f; crackTo[i] = rnd.NextDouble() < 0.25 ? -0.14f : MathF.Pow(F(0f, 1f), 1.15f); }
        float s1 = seed * 37f + 3f;
        float Loop(float a, float f, float s) => Noise(new V3(MathF.Cos(a) * f + s, MathF.Sin(a) * f + s * 1.7f, s * 0.37f));
        float Apart(float a, float b) { float d = MathF.Abs(a - b) % 6.2831853f; return Math.Min(d, 6.2831853f - d); }
        V3 At(float a, float e, out V3 nn) { float r = Skin(a, e, out nn); return Dir(a, e) * r; }

        // ---- petals: each is bent as a whole, along its middle: first out at its foot, then the dome is pressed flat
        const int Bends = 48;
        const float Lowest = -0.06f, Tip = 1.40f;
        var midAz = new float[flaps];
        var halfAz = new float[flaps];
        var ax = new V3[flaps];
        var from = new V3[flaps * (Bends + 1)];
        var to = new V3[flaps * (Bends + 1)];
        var by = new float[flaps * (Bends + 1)];
        for (int q = 0; bloom && q < flaps; q++)
        {
            float a0 = tear[q], a1 = q + 1 < flaps ? tear[q + 1] : tear[0] + 6.2831853f;
            midAz[q] = (a0 + a1) * 0.5f + turned;
            halfAz[q] = (a1 - a0) * 0.5f;
            ax[q] = Unit(Cross(n, Dir(midAz[q], 0f)));
            float droop = F(0.05f, 0.22f), flat = F(0.28f, 0.46f);
            for (int e = 0; e <= Bends; e++)
            {
                float el = Lowest + (Tip + 0.15f - Lowest) * e / Bends, x = Math.Max(el, 0f);
                int k = q * (Bends + 1) + e;
                from[k] = At(midAz[q], el, out _);
                by[k] = fold[q] * Step01(0f, 0.50f, x) + flat * x + droop * Sq(x / Tip) * (x / Tip);
                to[k] = e == 0 ? from[k] : to[k - 1] + Turn(from[k] - from[k - 1], ax[q], by[k]);
            }
        }
        V3 Bent(int q, float el, V3 p, ref V3 nn)
        {
            float x = Math.Clamp((el - Lowest) / (Tip + 0.15f - Lowest) * Bends, 0f, Bends - 0.001f), u = x - (int)x;
            int k = q * (Bends + 1) + (int)x;
            float turn = by[k] + (by[k + 1] - by[k]) * u;
            V3 f = from[k] + (from[k + 1] - from[k]) * u, t = to[k] + (to[k + 1] - to[k]) * u;
            nn = Turn(nn, ax[q], turn);
            return t + Turn(p - f, ax[q], turn);
        }
        float Petal(float az, out int which)                  // how far out on it: 0 its middle .. 1 the tear beside it
        {
            which = 0;
            float least = 9f;
            for (int q = 0; q < flaps; q++) { float d = Apart(az, midAz[q]) / halfAz[q]; if (d < least) { least = d; which = q; } }
            return Math.Min(least, 1f);
        }
        float Outline(float out1) => 0.06f + 0.94f * MathF.Pow(Math.Max(0f, 1f - MathF.Pow(out1, 2.5f)), 0.62f);

        // (Me: a column of meat: the edge, the flap's underside, the floor to the bone; Bs, Bk: rows up to the break)
        int Round = bloom ? 260 : 220, M = side ? 27 : bloom ? 26 : 11, K = side ? 19 : 7, Bs = side ? 17 : 1, Bk = side ? 13 : 1;
        const int Fl = 6;
        int Me = M + 2 + Fl;
        const int Skirt = 7;
        const float Under = -0.0009f;
        var skirt = new int[Round * Skirt];
        var skin = new int[Round * (M + 1)];
        var meat = new int[Round * Me];
        var outer = new int[Round * (K + 1)];
        var inner = new int[Round * (K + 3)];
        var line = new V3[M + 2];
        var dirs = new V3[M + 2];
        var shutP = new V3[M + 2];                            // (a petal before it folded out)
        var shutN = new V3[M + 2];
        var past = new float[M + 2];                          // how far into the ragged part (0..1)
        var deepAt = new float[M + 2];                        // from the skin to the bone there
        var ends = new List<(V3 P, V3 T, V3 N)>();
        for (int i = 0; i < Round; i++)
        {
            float az = 6.2831853f * i / Round;
            float sound = 0f, soundEl = 0f;
            if (side) Until(az, breaks, High - 0.03f, out sound, out soundEl);
            // ---- the scalp
            float x = 0.62f * Loop(az, 1.7f, s1) + 0.38f * Loop(az, 4.5f, s1 + 9f);
            x = Math.Clamp((x - 0.28f) / 0.46f, 0f, 1f);
            float near = 9f, bend = 0f, sum = 0f, tall;
            int petal = 0;
            if (bloom)
            {
                float out1 = Petal(az, out petal);
                Until(az, null, Tip, out float most, out _);
                tall = most * size[petal] * Outline(out1) * (0.93f + 0.14f * (Loop(az, 11f, s1 + 5f) - 0.5f)) + 0.006f * (Loop(az, 26f, s1 + 21f) - 0.5f);
            }
            else
            {
                for (int q = 0; q < flaps; q++)
                {
                    near = Math.Min(near, Apart(az, tear[q]));
                    float mid = (tear[q] + (q + 1 < flaps ? tear[q + 1] : tear[0] + 6.2831853f)) * 0.5f, w = 1f / (0.02f + MathF.Pow(Apart(az, mid), 4f));
                    bend += fold[q] * w;
                    sum += w;
                }
                bend *= curl / sum;
                tall = high * (0.10f + 0.90f * MathF.Pow(x, 1.25f)) * (0.16f + 0.84f * Step01(0f, 0.17f, near)) + Math.Min(0.004f, high * 0.3f) * (Loop(az, 15f, s1 + 21f) - 0.35f);
            }
            tall = Math.Max(tall, 0.0016f);
            float soft = bloom ? 0.8f * Math.Clamp(tall / 0.12f, 0f, 1f) : Math.Clamp(tall / 0.045f, 0f, 1f), all = sound + tall;
            V3 was = At(az, -0.03f, out V3 wn), p = was + wn * Under, t0 = default;
            float ele = -0.03f, at0 = 0f;

            // ---- on down past the cut, just under his own skin: where that is dented in, this shows and not a gap
            {
                V3 q = p, qn = wn;
                float qe = -0.03f;
                bool on = true;
                for (int k = Skirt - 1; k >= 0; k--)
                {
                    float f = 1f - k / (Skirt - 1f), e = -0.03f - 0.20f * f;
                    on &= Sure(az, e);
                    if (on) { q = At(az, e, out qn); q += qn * (Under - 0.0025f * f); qe = e; }
                    int v = skirt[i * Skirt + k] = m.Add(o + q, 0f, 0.05f, 0f, 1f);
                    m.N[v] = qn;
                    m.H[v] = 0f;
                    m.Sk[v] = Map(az, qe);
                }
            }
            for (int k = 0; k <= M; k++)
            {
                // along the skin, from just under the cut: up to the break, and on to the ragged edge
                float s = k == 0 ? -0.004f : k <= Bs ? (Bs > 1 ? sound * (k - 1) / (Bs - 1f) : 0f) : sound + tall * (k - Bs) / (M - (float)Bs);
                if (k > 0)
                {
                    float want = k == 1 ? 0f : s - at0;
                    if (k == 1) ele = 0f;
                    else if (want > 0f) { var ahead = At(az, ele + 0.02f, out _) - At(az, ele, out _); ele = Math.Min(ele + want * 0.02f / Math.Max(ahead.magnitude, 1e-4f), High); }
                    at0 = s;
                }
                var here = At(az, ele, out V3 nn);
                var step = here - was;
                was = here;
                past[k] = Math.Clamp((s - sound) / Math.Max(tall, 0.01f), 0f, 1f);
                Layers(Dir(az, ele), Skin(az, ele, out _), out float bo1, out _);
                deepAt[k] = Skin(az, ele, out _) - bo1;
                float lift = k == 0 ? Under : 0.0003f;       // (it starts just inside his own skin and comes out of it at the cut: no ledge)
                shutP[k] = here + nn * lift;
                shutN[k] = nn;
                if (bloom)
                {
                    dirs[k] = nn;
                    line[k] = Bent(petal, ele, shutP[k], ref dirs[k]);
                }
                else
                {
                    float turn = bend * Step01(0.001f, Math.Min(0.030f, high), Math.Max(s - sound, 0f));
                    var t = step.magnitude > 1e-6f ? Unit(step) : t0;
                    var axis = Unit(Cross(t, nn));
                    if (k > 0) p += Turn(step, axis, turn);
                    if (k == 1) p += nn * (lift - Under);
                    t0 = t;
                    line[k] = p;
                    dirs[k] = Turn(nn, axis, turn);
                }
                int v = m.Add(o + line[k], 0f, Math.Max(0f, all - Math.Max(s, 0f)), soft * Sq(past[k]), 1f);
                m.N[v] = dirs[k];
                m.Sk[v] = Map(az, ele);
                m.H[v] = Math.Max(s, 0f);
                if (bloom) m.Shut[v] = shutP[k] - line[k];
                skin[i * (M + 1) + k] = v;
            }
            // .. its torn edge, and back down its underside to the bone
            float full = Skin(az, 0f, out _);
            Layers(Dir(az, 0f), full, out float bo, out _);
            full -= bo;
            var tip = Unit(line[M] - line[M - 1]);
            V3 foot = default, under = Dir(az, 0.03f);
            Layers(under, Skin(az, 0.03f, out _), out float bu, out _);
            under = under * (bu + 0.0004f) + n * (0.0015f + 0.007f * Loop(az, 13f, s1 + 63f));
            for (int k = 0; k < Me; k++)
            {
                if (k == Me - 1) { meat[i * Me + k] = m.Add(o + Dir(az, 0f) * (bo - 0.0006f) - n * 0.003f, 1f, 0.018f, 0f, 0.5f); continue; }      // (down behind the bone)
                if (k > M)
                {
                    // lumps of meat over the flat cut, up to the bone
                    float g = (k - M) / (float)Fl;
                    var u = foot + (under - foot) * g;
                    u += n * ((0.011f * Noise((u + o) * 120f + new V3(s1, 4f, 0f)) - 0.0035f) * (1f - g * 0.6f));
                    u += n * Math.Max(0f, 0.0022f - Dot(u, n));
                    meat[i * Me + k] = m.Add(o + u, 1f, 0.006f + 0.012f * g, 0f, 0.65f);
                    continue;
                }
                int q = Math.Clamp(M + 2 - k, 2, M);
                float s = side || bloom ? past[q] : q / (float)M, lump = Noise((line[q] + o) * 230f + new V3(s1, k * 0.7f, 0f)) - 0.5f;
                float thick = side || bloom ? deepAt[q] : full, rough = side ? 0.15f + 0.40f * Step01(0f, 0.1f, s) : 0.55f;
                float th = Math.Max(0.0024f, thick * (bloom ? 1f - 0.62f * Sq(s) * s : 1f + (0.20f - 1f) * MathF.Pow(s, 0.65f))) * (1f + rough * lump);
                V3 w, shut = default;
                float deep;
                if (k == 0) { w = line[M] - dirs[M] * 0.0002f; deep = 0f; }
                else if (k == 1) { w = line[M] - dirs[M] * (th * 0.35f) + tip * (0.0012f + 0.0030f * (lump + 0.5f)); deep = 0.0016f; }
                else { w = line[q] - dirs[q] * th; deep = th; }
                if (k >= 3) w += Cross(dirs[q], tip) * (0.0016f * lump);
                if (bloom) shut = shutP[q] - shutN[q] * (k == 0 ? 0.0002f : k == 1 ? th * 0.35f : th) - w;
                if (k >= 2 && (!bloom || s < 0.12f)) w += n * Math.Max(0f, 0.0022f - Dot(w, n));
                foot = w;
                int v = meat[i * Me + k] = m.Add(o + w, 1f, deep, soft * Sq(s), k < 3 ? 1f : 0.65f + 0.35f * s);
                if (bloom) m.Shut[v] = shut;
            }
            if (i % 5 == 0) { m.Tips.Add(o + line[M]); }
            ends.Add((o + line[M] - dirs[M] * 0.0015f, tip, dirs[M]));

            // ---- the skull: breaks straight, from crack to crack
            float to1 = 0f, lean = 0f;
            for (int q = 0; q < plates; q++)
            {
                int r = (q + 1) % plates;
                float a = crackAt[q], b = crackAt[r] + (r == 0 ? 6.2831853f : 0f), z = az < a && r == 0 ? az + 6.2831853f : az;
                if (q == 0 && az < crackAt[0]) z = az;
                if (z < a || z > b) continue;
                float f = (z - a) / Math.Max(b - a, 1e-4f);
                to1 = crackTo[q] + (crackTo[r] - crackTo[q]) * f;
                lean = Noise(new V3(q * 3.3f + s1, 1f, 2f)) - 0.35f;
            }
            float stand = Math.Max(0.0006f, (bloom ? 0.016f : high) * 0.78f * to1 + 0.0030f * (Loop(az, 24f, s1 + 40f) - 0.4f));
            for (int face = 0; face < 2; face++)
                for (int k = 0; k <= K; k++)
                {
                    float s = k == 0 ? -0.006f : k <= Bk ? (Bk > 1 ? sound * (k - 1) / (Bk - 1f) : 0f) : sound + stand * (k - Bk) / (K - (float)Bk), over = Math.Max(0f, s - sound);
                    float e = side && s > 0f ? (s <= sound ? soundEl * s / Math.Max(sound, 1e-4f) : soundEl + over / Math.Max(bo, 0.03f)) : s / Math.Max(bo, 0.03f);
                    e = Math.Min(e, High);
                    var d = Dir(az, e);
                    float r = Skin(az, e, out _);
                    Layers(d, r, out float b1, out float b0);
                    // (its edge is chipped off unevenly: now the outer, now the inner table stands farther)
                    float chip = k == K ? 0.0022f * (Loop(az, 31f, s1 + 55f + face * 7f) - 0.5f) : 0f;
                    var w = d * ((face == 0 ? b1 : b0) + over * lean * 0.30f) + n * chip;
                    float left = Math.Max(0f, sound + stand - Math.Max(s, 0f));
                    if (face == 0) outer[i * (K + 1) + k] = m.Add(o + w, 2f, left, 0f, 0.6f + 0.4f * k / K);
                    if (face == 0 && k == K) inner[i * (K + 3)] = m.Add(o + w, 3f, 0f, 0f, 1f);
                    if (face == 1)
                    {
                        inner[i * (K + 3) + 2 + (K - k)] = m.Add(o + w, k == K ? 3f : 4f, left, 0f, 0.55f + 0.45f * k / K);
                        if (k == K) inner[i * (K + 3) + 1] = m.Add(o + d * ((b1 + b0) * 0.5f) + n * (0.0004f + 0.0018f * Loop(az, 40f, s1 + 80f)), 3f, 0f, 0f, 1f);
                    }
                }
        }
        float apart = bloom ? 0.016f : 9f;
        Sheet(m, skirt, Round, Skirt, gone, false);
        Sheet(m, skin, Round, M + 1, gone, false, apart);
        Sheet(m, meat, Round, Me, gone, true, apart, M - 3);
        Sheet(m, outer, Round, K + 1, gone, true);
        Sheet(m, inner, Round, K + 3, gone, true);

        // ---- the skull's pieces, still stuck to the inside of the petals
        for (int q = 0; bloom && q < flaps; q++)
        {
            const int U = 18, Vn = 10;
            var ins = new int[(U + 1) * (Vn + 1)];
            var ous = new int[ins.Length];
            float lo = F(0.10f, 0.20f), wide = F(0.60f, 0.78f), skew = F(-0.2f, 0.2f);
            var topAt = new float[5];
            for (int k = 0; k < 5; k++) topAt[k] = F(0.52f, 0.86f);
            for (int u = 0; u <= U; u++)
            {
                float f = u / (float)U * 2f - 1f, az = midAz[q] + f * halfAz[q] * wide, c = (f + 1f) * 1.999f;
                float top = topAt[(int)c] + (topAt[(int)c + 1] - topAt[(int)c]) * (c - (int)c);
                top = Math.Max(lo + 0.10f, Tip * size[q] * Outline(MathF.Abs(f) * wide) * top + 0.02f * (Loop(az, 30f, s1 + 91f) - 0.5f));
                for (int k = 0; k <= Vn; k++)
                {
                    float el = lo + skew * f * 0.25f + (top - lo) * k / Vn;
                    var d = Dir(az, el);
                    Layers(d, Skin(az, el, out V3 nn), out float b1, out float b0);
                    float rim = Math.Min(Math.Min(u, U - u) * 0.006f, Math.Min(k, Vn - k) * 0.008f), bob = 0.0016f * (Noise((o + d * b0) * 140f + new V3(s1, 0f, 5f)) - 0.5f);
                    V3 a = d * (b0 + bob), b = d * (b1 + 0.0004f), na = nn, nb = nn;
                    V3 a2 = Bent(q, el, a, ref na), b2 = Bent(q, el, b, ref nb);
                    float loose = 0.8f * Sq(el / Tip);
                    int id = u * (Vn + 1) + k;
                    ins[id] = m.Add(o + a2, 4f, rim, loose, 1f); m.Shut[ins[id]] = a - a2;
                    ous[id] = m.Add(o + b2, 2f, rim, loose, 0.6f); m.Shut[ous[id]] = b - b2;
                }
            }
            for (int u = 0; u < U; u++)
                for (int k = 0; k < Vn; k++)
                {
                    int a = u * (Vn + 1) + k, b = a + Vn + 1;
                    if (gone != null && (Outside(m.P[ins[a]], gone) || Outside(m.P[ins[b + 1]], gone))) continue;
                    Tri(m, ins[a], ins[a + 1], ins[b], true); Tri(m, ins[b], ins[a + 1], ins[b + 1], true);
                    Tri(m, ous[a], ous[b], ous[a + 1], true); Tri(m, ous[b], ous[b + 1], ous[a + 1], true);
                }
            void Edge(int a, int b)
            {
                int Copy(int v) { int c = m.Add(m.P[v], 3f, 0f, m.Uv2[v].x, 1f); m.Shut[c] = m.Shut[v]; return c; }
                if (gone != null && (Outside(m.P[ins[a]], gone) || Outside(m.P[ins[b]], gone))) return;
                int a0 = Copy(ins[a]), a1 = Copy(ous[a]), b0 = Copy(ins[b]), b1 = Copy(ous[b]);
                Tri(m, a0, b0, a1, true); Tri(m, b0, b1, a1, true);
            }
            for (int u = 0; u < U; u++) { Edge(u * (Vn + 1), (u + 1) * (Vn + 1)); Edge(u * (Vn + 1) + Vn, (u + 1) * (Vn + 1) + Vn); }
            for (int k = 0; k < Vn; k++) { Edge(k, k + 1); Edge(U * (Vn + 1) + k, U * (Vn + 1) + k + 1); }
        }

        // ---- between their feet the flat cut showed: meat over it, from the skin to the bone
        if (bloom)
        {
            const int Ring = 6;
            var floor = new int[Round * Ring];
            for (int i = 0; i < Round; i++)
            {
                float az = 6.2831853f * i / Round, r = Skin(az, 0f, out _);
                var d = Dir(az, 0f);
                Layers(d, r, out float b1, out _);
                for (int k = 0; k < Ring; k++)
                {
                    float f = k / (Ring - 1f), up = k == 0 ? -0.0015f : 0.0024f + 0.006f * Noise((o + d * (r + (b1 - r) * f)) * 110f + new V3(s1, 0f, 2f));
                    floor[i * Ring + k] = m.Add(o + d * (r - 0.0008f + (b1 - r + 0.0008f) * f) + n * up, 1f, 0.002f + 0.014f * f, 0f, 0.75f);
                }
            }
            Sheet(m, floor, Round, Ring, gone, true);
        }

        // ---- shreds off the edge
        int shreds = bloom ? 34 : (int)(high / 0.05f * 16f) + 4;
        for (int q = 0; q < shreds; q++)
        {
            int e = rnd.Next(ends.Count);
            var (at, t, nn) = ends[e];
            if (Outside(at, gone)) continue;
            float len = (0.010f + 0.042f * F(0f, 1f) * F(0.3f, 1f)) * (bloom ? 0.8f : Math.Clamp(high / 0.04f, 0.4f, 1f)), r0 = 0.0013f + 0.0032f * F(0f, 1f) * F(0f, 1f);
            var way = Unit(t * F(0.2f, 1f) + nn * F(-0.5f, 0.6f) + new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)) * 0.5f);
            var curlTo = new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f));
            const int Rings = 7, Sides = 5;
            var ring = new int[Rings * Sides];
            at = at - way * 0.003f;
            var shut = m.Shut[skin[e * (M + 1) + M]];
            for (int k = 0; k < Rings; k++)
            {
                float s = k / (Rings - 1f), r = r0 * (1.5f - 1.25f * s + 0.55f * MathF.Exp(-Sq((s - 0.9f) / 0.08f)));
                var a = Unit(Cross(way, MathF.Abs(way.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
                var b = Cross(way, a);
                for (int c = 0; c < Sides; c++)
                {
                    float g = 6.2831853f * c / Sides;
                    int v = ring[c * Rings + k] = m.Add(at + a * (MathF.Cos(g) * r) + b * (MathF.Sin(g) * r * 0.6f), 5f, s * len, bloom ? 0.8f + 0.2f * s : 0.4f + 0.6f * s, 1f);
                    m.Shut[v] = shut;
                }
                at += way * (len / (Rings - 1f));
                way = Unit(way + curlTo * 0.22f + new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)) * 0.18f);
            }
            Sheet(m, ring, Sides, Rings, null, true);
            if (q % 3 == 0) m.Tips.Add(at);
        }
        Finish(m);
        return m;
    }

    // a ring of columns joined up; add: its normals come from its own faces
    internal static void Sheet(Part m, int[] id, int round, int rows, List<SkullHollow.Plane> gone, bool add, float apart = 9f, int until = 999)
    {
        for (int i = 0; i < round; i++)
            for (int k = 0; k + 1 < rows; k++)
            {
                int i1 = (i + 1) % round, a = id[i * rows + k], b = id[i1 * rows + k], c = id[i * rows + k + 1], d = id[i1 * rows + k + 1];
                if (gone != null && (Outside(m.P[a], gone) || Outside(m.P[d], gone))) continue;
                if (k < until && ((m.P[a] - m.P[b]).magnitude > apart || (m.P[c] - m.P[d]).magnitude > apart)) continue;      // (between two petals)
                Tri(m, a, b, c, add); Tri(m, b, d, c, add);
            }
    }
    private static void Tri(Part m, int a, int b, int c, bool add)
    {
        m.T.Add(a); m.T.Add(b); m.T.Add(c);
        if (!add) return;
        var f = Cross(m.P[b] - m.P[a], m.P[c] - m.P[a]);
        m.N[a] += f; m.N[b] += f; m.N[c] += f;
    }
    internal static void Finish(Part m) { for (int i = 0; i < m.N.Count; i++) m.N[i] = Unit(m.N[i]); }
    internal static bool Outside(V3 p, List<SkullHollow.Plane> gone)
    {
        if (gone != null) foreach (var g in gone) if (Dot(p - g.P, g.N) > 0.010f) return true;
        return false;
    }

    // ================================================================ what flew off

    // The part past the cut in pieces: skin, meat and skull, or bare skull.
    public List<Part> Shards(int many, float seed)
    {
        var rnd = new Random((int)(seed * 77773f) + 5);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        var mids = new List<V3>();
        for (int t = 0; t < 400 && mids.Count < many; t++)
        {
            float s = F(0.04f, 1f), apart = 0.62f - 0.36f * mids.Count / many;
            var d = Dir(F(0f, 6.2831853f), MathF.Asin(s));
            bool ok = true;
            foreach (var q in mids) ok &= (q - d).magnitude > apart - 0.0005f * t;
            if (ok) mids.Add(d);
        }
        int Owner(V3 d)
        {
            int best = 0;
            float least = 9f;
            for (int i = 0; i < mids.Count; i++)
            {
                float a = (d - mids[i]).magnitude + 0.15f * Noise(d * 5f + new V3(i * 3.1f, seed, 0f)) + 0.06f * Noise(d * 15f + new V3(0f, i * 7.3f, seed));
                if (a < least) { least = a; best = i; }
            }
            return best;
        }
        var list = new List<Part>();
        const int Round = 30;
        Span<float> reach = stackalloc float[Round];
        Span<float> ca = stackalloc float[9], cr = stackalloc float[9];
        for (int i = 0; i < mids.Count; i++)
        {
            var c = mids[i];
            var u = Unit(Cross(c, MathF.Abs(c.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
            var v = Cross(c, u);
            float least = 9f;
            for (int k = 0; k < Round; k++)
            {
                float g = 6.2831853f * k / Round, r = 0.03f;
                for (; r < 0.40f; r += 0.012f) { var d = Around(c, u, v, r, g); if (Dot(d, n) < 0.02f || Owner(d) != i) break; }
                reach[k] = r * 0.97f;
                least = Math.Min(least, reach[k]);
            }
            // bone breaks along straight lines, from corner to corner
            int corners = 5 + rnd.Next(4);
            for (int k = 0; k < corners; k++) { ca[k] = (k + F(-0.34f, 0.34f)) / corners * 6.2831853f; cr[k] = F(0.62f, 1.12f); }
            ca[corners] = ca[0] + 6.2831853f; cr[corners] = cr[0];
            float Edge(Span<float> an, Span<float> ra, float g)
            {
                if (g < an[0]) g += 6.2831853f;
                for (int k = 0; k < corners; k++)
                    if (g <= an[k + 1]) { float a = g - an[k], b = an[k + 1] - g; return ra[k] * ra[k + 1] * MathF.Sin(a + b) / Math.Max(ra[k] * MathF.Sin(a) + ra[k + 1] * MathF.Sin(b), 1e-4f); }
                return ra[0];
            }
            bool bare = rnd.NextDouble() < 0.30;
            float meatDeep = bare ? 0.0035f : F(0.0045f, 0.0085f), s0 = seed * 13f + i * 5.7f;
            var m = new Part { Bare = bare };
            const int Rings = 5;
            var top = new int[Round * (Rings + 1)];
            var rim = new int[Round * 4];
            var shelf = new int[Round * 2];
            var edge = new int[Round * 3];
            var low = new int[Round * (Rings + 1)];
            for (int k = 0; k < Round; k++)
            {
                float g = 6.2831853f * k / Round, r = reach[k];
                float ns = Noise(new V3(MathF.Cos(g) * 2.2f + s0, MathF.Sin(g) * 2.2f, s0)), nb = Noise(new V3(MathF.Cos(g) * 3.1f, s0, MathF.Sin(g) * 3.1f + s0));
                float rb = Math.Min(r, least * 2.2f) * Math.Min(1.1f, Edge(ca, cr, g)), rs = r * (0.50f + 0.75f * ns) * (0.94f + 0.12f * nb);
                V3 On(float a, float down, out V3 nn, out float rad) { var d = Around(c, u, v, a, g); rad = SkinD(d, out nn); return d * (rad - down); }
                for (int j = 0; j <= Rings; j++)
                {
                    float f = j / (float)Rings;
                    var w = On((bare ? rb : rs) * f, bare ? meatDeep : 0f, out V3 nn, out float rad);
                    int id = m.Add(o + w, bare ? 2f : 0f, (1f - f) * rs * rad, 0f, 1f);
                    m.N[id] = nn;
                    top[k * (Rings + 1) + j] = id;
                    float lump = Noise((o + w) * 160f + new V3(s0, 0f, 0f)) - 0.4f;
                    w = On(rb * 0.97f * (1f - f), meatDeep + 0.0062f + 0.0022f * lump * (1f - f), out _, out rad);
                    low[k * (Rings + 1) + j] = m.Add(o + w, 4f, (1f - f) * 0.02f, 0f, 0.8f);
                }
                if (!bare)
                {
                    rim[k * 4] = m.Add(o + On(rs, 0.0001f, out _, out _), 1f, 0f, 0f, 1f);
                    rim[k * 4 + 1] = m.Add(o + On(rs * (1.02f + 0.08f * nb), meatDeep * 0.4f, out _, out _), 1f, 0.0018f, 0f, 1f);
                    rim[k * 4 + 2] = m.Add(o + On(Math.Max(rs, rb) * (0.95f + 0.07f * ns), meatDeep * 0.85f, out _, out _), 1f, 0.005f, 0f, 1f);
                    rim[k * 4 + 3] = m.Add(o + On(Math.Min(rs, rb) * 0.95f, meatDeep, out _, out _), 1f, 0.007f, 0f, 0.8f);
                    shelf[k * 2] = m.Add(o + On(Math.Min(rs, rb) * 0.9f, meatDeep, out _, out _), 2f, 0.01f, 0f, 0.8f);
                    shelf[k * 2 + 1] = m.Add(o + On(rb, meatDeep, out _, out _), 2f, 0f, 0f, 1f);
                }
                edge[k * 3] = m.Add(o + On(rb, meatDeep, out _, out _), 3f, 0f, 0f, 1f);
                edge[k * 3 + 1] = m.Add(o + On(rb * (1.0f + 0.04f * ns), meatDeep + 0.003f, out _, out _), 3f, 0f, 0f, 1f);
                edge[k * 3 + 2] = m.Add(o + On(rb * 0.97f, meatDeep + 0.0062f, out _, out _), 3f, 0f, 0f, 1f);
            }
            Sheet(m, top, Round, Rings + 1, null, false);
            if (!bare) { Sheet(m, rim, Round, 4, null, true); Sheet(m, shelf, Round, 2, null, true); }
            Sheet(m, edge, Round, 3, null, true);
            Sheet(m, low, Round, Rings + 1, null, true);
            Finish(m);
            // in its own space, 1 across
            float mr = SkinD(c, out V3 cn);
            m.C = o + c * (mr - 0.006f);
            m.Y = cn;
            m.X = Unit(Cross(cn, MathF.Abs(cn.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
            m.Z = Cross(m.X, m.Y);
            m.R = 0.01f;
            foreach (var p in m.P) m.R = Math.Max(m.R, (p - m.C).magnitude);
            m.Lo = 9f; m.Hi = -9f;
            for (int k = 0; k < m.P.Count; k++)
            {
                var p = (m.P[k] - m.C) * (1f / m.R);
                var q = m.N[k];
                m.P[k] = new V3(Dot(p, m.X), Dot(p, m.Y), Dot(p, m.Z));
                m.N[k] = new V3(Dot(q, m.X), Dot(q, m.Y), Dot(q, m.Z));
                m.Lo = Math.Min(m.Lo, m.P[k].y);
                m.Hi = Math.Max(m.Hi, m.P[k].y);
            }
            list.Add(m);
        }
        return list;
    }
    private static V3 Around(V3 c, V3 u, V3 v, float r, float g) => c * MathF.Cos(r) + (u * MathF.Cos(g) + v * MathF.Sin(g)) * MathF.Sin(r);

    // ================================================================ small things

    private static V3 Turn(V3 v, V3 axis, float by)
    {
        float c = MathF.Cos(by), s = MathF.Sin(by);
        return v * c + Cross(axis, v) * s + axis * (Dot(axis, v) * (1f - c));
    }
    private static float Sq(float x) => x * x;
    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6f), 0f, 1f); return t * t * (3f - 2f * t); }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(Dot(a, a)); return l > 1e-12f ? a * (1f / l) : new V3(0f, 1f, 0f); }
    private static float Noise(V3 p) => SkullHollow.Noise(p);
}
}
