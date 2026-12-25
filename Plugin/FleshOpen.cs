using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// Flesh torn open on a chest, a belly or a limb (no Unity types but V3, so it can be tested alone). This half: his skin
/// there, read off his body's own triangles, and how far the hole goes; the other half (FleshOpen.Make.cs) makes it.
/// It is worked out from a lattice of G x G places on his skin round the wound: u goes round the part (against its
/// angle, so that u, v and the way out are right-handed), v up it.
/// </summary>
internal sealed partial class FleshOpen
{
    public const int G = 33;
    private const int Round = 168;
    public readonly V3[] S = new V3[G * G], N = new V3[G * G], In = new V3[G * G], Map = new V3[G * G];     // the skin, its normal, the way in to the axis; where on the game's skin map (z = 1: known)
    public readonly float[] D = new float[G * G], P = new float[G * G];      // how deep the game draws it there; how much of that is only pressed in, not torn
    public readonly float[] Pp = new float[G * G];                            // (111) of that, a machine's flattening (no guard over it: the game squashes his insides with it)
    private readonly float[] L = new float[G * G];           // .. and so how much lower his skin lies there than it was (a chest caved in)
    public float Lowest;
    public float Hu, Hv, R0;                                 // half sizes of the lattice (m); the part's radius there
    public float Mean, Deepest, Seen;                        // the hole's mean radius, its depth; how much of his skin was read
    public readonly V4[] W = new V4[G * G];                  // how far his skin goes with each of four other bones there (what is left: with its own)
    public readonly float[] F = new float[G * G];            // how much of it is another part's (an arm's, on a chest): the hole ends there
    public readonly V3[] Ax = new V3[G];                     // the middle of him at each row, from where the lattice was laid round him
    public V3 E1, E2, Up;                                    // .. the way out at its middle column, the way its angle grows, up him
    public float LookU, LookV;                               // where on it the hole is (it starts from there, not from another one beside it)
    private readonly List<V3> flesh = new();                 // his skin all round, this part's only
    private List<V3> skinP, skinN;                           // .. and all of it, with its normals and bones; which triangles of it lie over each field of the lattice
    private List<V4> skinW;
    private List<int>[] over;
    public float U0, V0;                                     // where the lattice lies on him: the same wound looks the same when that moved
    // (hit on and on there, it goes on getting deeper: at most nearly through him)
    private float DeepShare => Math.Min(0.80f + 2.5f * Math.Max(0f, Hits - 0.11f), 0.92f);
    public V3 ThroughA, ThroughD; public float ThroughR, ThroughF, ThroughB;     // shot right through: the game's tunnel (from outside him, its way, how wide; how far along it goes into his skin and comes out of his back)
    public V3 Down;                                          // which way is down, in its bone's space, when it was made (skin hangs off that way)
    public bool Hangs;                                       // .. and some does
    public float WantR;                                      // (107) the mean radius it should have (the caller's Want; 0 = not given)
    public float Hits, Grown, Floor, Thick;                  // how much deeper for all that hit it (m), how badly he was hit there (0..1); how deep it was made, from his skin as it was; how thick he is there
    public int Why;                                          // what made it: 0 pellets, 1 a blast, 2 an axe, 3 bullets, 4 another blade, 5 a chest that gave way under a hammer, 7 a bullet going out of him (an exit wound), 8 pellets along his skin (a flap of it peeled off), 10 crushed open by a machine (110: bursts, pulp, bone in pieces)
    public float PeelU, PeelV;                               // (8) the way the shot went along his skin (u, v; zero: not known): the flap is torn loose that way and still hangs on at that side
    public float PeelLong, PeelTurn; public bool PeelHangs;  // (8, made) how long the flap is, how far it is turned from lying back over his skin (radians), and whether it hangs off
    public V3 Fwd, Right;                                    // the way his front and his right are (zero: not known): where the breastbone and the spine are
    public bool Skull;                                       // (99) a hole in his head: scalp, the skull broken through, his brain under it
    public bool Small;                                       // (100) a bullet's own hole (his head's, or his body's / a limb's): the wall in clean bands, row by row
    public readonly List<(float U, float V, float R)> Also = new();      // what is torn away whatever the game draws there: where he was hit, as wide as that should be (Discs); holes it has grown into
    public float MidU => cu;
    public float MidV => cv;
    public List<V3> EdgeAt = new(), FloorAt = new();
    public List<V4> EdgeW = new();
    // (158) the strips of his skin hanging off it: where round its edge, how wide, how long for its size. They stay where they were torn
    // loose, however he is turned (they were picked anew at whatever side was lowest then: they jumped round the hole)
    public List<(float At, float Half, float Len)> Strips;
    private bool onlySkin;
    public bool Edge;                                        // it runs off the lattice: look again over a wider one
    public V3 At, Out;
    private readonly float[] rim = new float[Round];
    private float cu, cv, hand = 1f;

    // ================================================================ the skin, read off his body's own triangles

    // (103, burns) how much more of his skin there its own bone holds than any other bone (< 0: another part's skin), and how much of
    // it the bones it bends with hold together. A burn's sheet covers only its own part's skin: over his shoulder, neck or the other
    // leg it went with the wrong bone and hung in the air (owner, "the burns float above his skin")
    public readonly float[] Cl = new float[G * G], Cv = new float[G * G];
    public bool HasClaim;
    private List<float> skinCl, skinCv;                      // (.. the same for each corner of his triangles)
    // (104) whether the part beside it there is burnt too (1) or not (0): if not, the burn fades out before his skin turns into that part's,
    // so it doesn't end in a line where the next part's own sheet is missing
    public readonly float[] Rb = new float[G * G];
    private List<float> skinRb;

    public void Read(List<V3> tris, List<V3> norms, List<V2> uvs, List<V4> other = null, List<float> foreign = null, List<float> claim = null, List<float> cover = null, List<float> rival = null)
    {
        HasClaim = claim != null && cover != null;
        if (rival == null && HasClaim) { rival = new List<float>(claim.Count); for (int i = 0; i < claim.Count; i++) rival.Add(1f); }
        for (int t = 0; t + 2 < tris.Count; t += 3) if (foreign == null || foreign[t] + foreign[t + 1] + foreign[t + 2] < 1.5f) { flesh.Add(tris[t]); flesh.Add(tris[t + 1]); flesh.Add(tris[t + 2]); }
        // (which of them lie over each field of the lattice)
        over = new List<int>[G * G];
        skinP = tris; skinN = norms; skinW = other;
        skinCl = HasClaim ? claim : null; skinCv = HasClaim ? cover : null; skinRb = HasClaim ? rival : null;
        float round = 6.2831853f * R0, fu = (G - 1) / (2f * Hu), fv = (G - 1) / (2f * Hv);
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            Round0(tris[t], out float u0, out float v0, out _, out _);
            float lu = u0, hu = u0, lv = v0, hv = v0;
            for (int e = 1; e < 3; e++)
            {
                Round0(tris[t + e], out float u, out float v, out _, out _);
                u -= round * MathF.Round((u - u0) / round);
                lu = Math.Min(lu, u); hu = Math.Max(hu, u); lv = Math.Min(lv, v); hv = Math.Max(hv, v);
            }
            if (hu - lu > round * 0.45f) continue;           // (over the middle of him: the top of his shoulders, his crotch)
            int j0 = Math.Max(0, (int)MathF.Floor((lv + Hv) * fv - 0.3f)), j1 = Math.Min(G - 2, (int)MathF.Floor((hv + Hv) * fv + 0.3f));
            for (int turn = -1; turn <= 1; turn++)
            {
                int i0 = Math.Max(0, (int)MathF.Floor((lu + turn * round + Hu) * fu - 0.3f)), i1 = Math.Min(G - 2, (int)MathF.Floor((hu + turn * round + Hu) * fu + 0.3f));
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) (over[j * G + i] ??= new List<int>()).Add(t);
            }
        }
        int got = 0;
        for (int k = 0; k < G * G; k++)
        {
            V3 d = In[k] * -1f, o = S[k] + In[k] * R0;
            float best = 0.3f;
            var here = over[Math.Min(k / G, G - 2) * G + Math.Min(k % G, G - 2)];
            if (here != null) foreach (int t in here)
            {
                V3 a = tris[t] - o, ab = tris[t + 1] - tris[t], ac = tris[t + 2] - tris[t], q = Cross(d, ac);
                float det = Dot(ab, q);
                if (MathF.Abs(det) < 1e-12f) continue;
                float f = 1f / det, u = -Dot(a, q) * f;
                if (u < -1e-3f || u > 1.001f) continue;
                V3 w = Cross(a * -1f, ab);
                float v = Dot(d, w) * f, r = Dot(ac, w) * f;
                if (v < -1e-3f || u + v > 1.001f || MathF.Abs(r / R0 - 1f) >= best) continue;
                best = MathF.Abs(r / R0 - 1f);
                S[k] = o + d * r;
                N[k] = Unit(norms[t] * (1f - u - v) + norms[t + 1] * u + norms[t + 2] * v);
                if (other != null) W[k] = other[t] * (1f - u - v) + other[t + 1] * u + other[t + 2] * v;
                if (foreign != null) F[k] = foreign[t] * (1f - u - v) + foreign[t + 1] * u + foreign[t + 2] * v;
                if (HasClaim) { Cl[k] = claim[t] * (1f - u - v) + claim[t + 1] * u + claim[t + 2] * v; Cv[k] = cover[t] * (1f - u - v) + cover[t + 1] * u + cover[t + 2] * v; Rb[k] = rival[t] * (1f - u - v) + rival[t + 1] * u + rival[t + 2] * v; }
                if (uvs != null)
                {
                    V2 a1 = uvs[t], b1 = uvs[t + 1], c1 = uvs[t + 2];
                    Map[k] = new V3(a1.x * (1f - u - v) + b1.x * u + c1.x * v, a1.y * (1f - u - v) + b1.y * u + c1.y * v, 1f);
                }
            }
            if (best < 0.29f) { got++; if (Dot(N[k], In[k]) > 0f) N[k] = N[k] * -1f; }
            else { F[k] = 1f; Cl[k] = -1f; Cv[k] = 0f; Rb[k] = 1f; }     // (none of his skin there)
        }
        Seen = got / (float)(G * G);
        // What the game works out for skin that isn't this part's is never drawn: past his hip, his shoulder or his neck
        // the edge of the hole stood in the air (owner's captures)
        if (Seen > 0.35f) for (int k = 0; k < G * G; k++) if (F[k] > 0.5f) D[k] = P[k] = Pp[k] = 0f;
        Lowest = 0f;
        for (int k = 0; k < G * G; k++) Lowest = Math.Max(Lowest, L[k] = P[k] > 0.006f ? Math.Clamp(D[k], 0f, P[k]) : 0f);
    }

    // ================================================================ how far the hole goes

    private void Cell(float u, float v, out int a, out float x, out float y)
    {
        float i = Math.Clamp((u / Hu + 1f) * 0.5f * (G - 1), 0f, G - 1.001f), j = Math.Clamp((v / Hv + 1f) * 0.5f * (G - 1), 0f, G - 1.001f);
        a = (int)j * G + (int)i;
        x = i - (int)i; y = j - (int)j;
    }
    private static float Mix(float[] f, int a, float x, float y) => (f[a] * (1f - x) + f[a + 1] * x) * (1f - y) + (f[a + G] * (1f - x) + f[a + G + 1] * x) * y;
    private static V3 Mix(V3[] f, int a, float x, float y) => (f[a] * (1f - x) + f[a + 1] * x) * (1f - y) + (f[a + G] * (1f - x) + f[a + G + 1] * x) * y;

    private float Deep(float u, float v) { Cell(u, v, out int a, out float x, out float y); return Mix(D, a, x, y) - Mix(L, a, x, y); }
    // His skin there, off the triangle of it itself. (Between the places of the lattice it was off by as much as a
    // centimetre where a leg begins: its share in the bones changes within one triangle there, and the edge stood off him.)
    private V3 Skin(float u, float v, out V3 n, out V4 w, out V3 way) => Skin(u, v, out n, out w, out way, out _, out _, out _);
    private V3 Skin(float u, float v, out V3 n, out V4 w, out V3 way, out float cl, out float cv) => Skin(u, v, out n, out w, out way, out cl, out cv, out _);
    // (103) .. and whose skin it is (cl: how much more its own bone holds there than any other; cv: how much the bones it bends with hold)
    private V3 Skin(float u, float v, out V3 n, out V4 w, out V3 way, out float cl, out float cv, out float rb)
    {
        Cell(u, v, out int a, out float x, out float y);
        cl = HasClaim ? Mix(Cl, a, x, y) : 1f;
        cv = HasClaim ? Mix(Cv, a, x, y) : 1f;
        rb = HasClaim ? Mix(Rb, a, x, y) : 1f;
        way = Unit(Mix(In, a, x, y));
        V3 s = Mix(S, a, x, y);
        // (pressed in by a blow: our hole lies in that dent, not over it)
        float low = Lowest > 0f ? Mix(L, a, x, y) : 0f;
        if (skinP != null && over[a] != null)
        {
            V3 o = s + way * R0, d = way * -1f;
            float best = 0.08f;
            int hit = -1;
            float hu = 0f, hv = 0f, hr = 0f;
            void Try(int t)
            {
                V3 q0 = skinP[t] - o, ab = skinP[t + 1] - skinP[t], ac = skinP[t + 2] - skinP[t], q = Cross(d, ac);
                float det = Dot(ab, q);
                if (MathF.Abs(det) < 1e-12f) return;
                float f = 1f / det, b = -Dot(q0, q) * f;
                if (b < -1e-3f || b > 1.001f) return;
                V3 e = Cross(q0 * -1f, ab);
                float g = Dot(d, e) * f, r = Dot(ac, e) * f, off = MathF.Abs(r / R0 - 1f);
                if (g < -1e-3f || b + g > 1.001f || off >= best) return;
                best = off; hit = t; hu = b; hv = g; hr = r;
            }
            foreach (int t in over[a]) Try(t);
            if (hit >= 0)
            {
                float k = 1f - hu - hv;
                n = Unit(skinN[hit] * k + skinN[hit + 1] * hu + skinN[hit + 2] * hv);
                if (Dot(n, way) > 0f) n = n * -1f;
                w = skinW != null ? skinW[hit] * k + skinW[hit + 1] * hu + skinW[hit + 2] * hv : default;
                if (skinCl != null) { cl = skinCl[hit] * k + skinCl[hit + 1] * hu + skinCl[hit + 2] * hv; cv = skinCv[hit] * k + skinCv[hit + 1] * hu + skinCv[hit + 2] * hv; rb = skinRb[hit] * k + skinRb[hit + 1] * hu + skinRb[hit + 2] * hv; }
                return o + d * hr + way * low;
            }
        }
        n = Unit(Mix(N, a, x, y));
        w = Mix(W, a, x, y);
        return s + way * low;
    }
    // his skin as the game draws it: dented and all
    private V3 Drawn(float u, float v, out V3 n) { V3 s = Skin(u, v, out n, out _, out V3 way); return s + way * Deep(u, v); }
    private static V4 Mix(V4[] f, int a, float x, float y) => (f[a] * (1f - x) + f[a + 1] * x) * (1f - y) + (f[a + G] * (1f - x) + f[a + G + 1] * x) * y;
    // a place in him: under which bit of his skin (u, v), and how far from the middle of him
    private float Round0(V3 p, out float u, out float v, out V3 mid, out V3 way)
    {
        float len = Dot(Ax[G - 1] - Ax[0], Up), t = MathF.Abs(len) > 1e-4f ? Dot(p - Ax[0], Up) / len : 0.5f, j = Math.Clamp(t * (G - 1), 0f, G - 1.001f);
        mid = Ax[(int)j] + (Ax[(int)j + 1] - Ax[(int)j]) * (j - (int)j);
        V3 d = p - mid;
        d = d - Up * Dot(d, Up);
        float r = MathF.Sqrt(Dot(d, d));
        way = r > 1e-5f ? d * (1f / r) : E1;
        u = -MathF.Atan2(Dot(way, E2), Dot(way, E1)) * R0;
        v = (2f * t - 1f) * Hv;
        return r;
    }
    // the farthest bit of his skin that way
    private float Far(V3 o, V3 d, float most)
    {
        float best = -1f;
        for (int t = 0; t + 2 < flesh.Count; t += 3)
        {
            V3 a = flesh[t] - o, ab = flesh[t + 1] - flesh[t], ac = flesh[t + 2] - flesh[t], q = Cross(d, ac);
            float det = Dot(ab, q);
            if (MathF.Abs(det) < 1e-12f) continue;
            float f = 1f / det, u = -Dot(a, q) * f;
            if (u < -1e-3f || u > 1.001f) continue;
            V3 w = Cross(a * -1f, ab);
            float v = Dot(d, w) * f, r = Dot(ac, w) * f;
            if (v < -1e-3f || u + v > 1.001f || r > most) continue;
            best = MathF.Max(best, r);
        }
        return best;
    }
    private V3 Under(float u, float v, float deep) { V3 s = Skin(u, v, out _, out _, out V3 way); return s + way * deep; }
    // A lid point, and in its tangent the way to just outside his skin as it was before anything dented it (CarlFlowPit's cap:
    // the game's ribs and insides drawn in front of a deep lid can't keep it from marking the hole there)
    internal int LidAt(TornHead.Part pit, float u, float v, float deep)
    {
        V3 s = Skin(u, v, out _, out _, out V3 way);
        float low = 0f;
        if (Lowest > 0f) { Cell(u, v, out int a, out float x, out float y); low = Mix(L, a, x, y); }
        V3 at = s + way * deep;
        int q = pit.Add(at, 9f, 0f, 0f, 1f);
        pit.Shut[q] = s - way * (low + 0.006f) - at;
        return q;
    }
    // (87) The guard (CarlFlowPitGuard.shader): over every bit of the lattice where the game draws his skin dented in (our
    // sinking round the hole, a chest that gave way), a sheet. Its points: his skin as the game draws it (Drawn), so the depth
    // is put back there; tangent: from there to 3 mm outside where it was before anything dented it, where the guard is
    // drawn first (the game's ribs, under his skin as it was, can't come in front of that); colour: how it bends.
    // null: nothing there dented deep enough to lie behind his ribs.
    public TornHead.Part MakeGuard(float least = 0.004f)
    {
        var used = new bool[G * G];
        float most = 0f;
        for (int k = 0; k < G * G; k++)
        {
            if (F[k] > 0.5f || Dot(In[k], In[k]) < 0.5f) continue;
            most = Math.Max(most, D[k] - Pp[k]);
        }
        if (most < least) return null;
        var g = new TornHead.Part { Bends = true };
        var at = new int[G * G];
        for (int k = 0; k < G * G; k++) at[k] = -1;
        int Point(int i, int j)
        {
            int k = j * G + i;
            if (at[k] >= 0) return at[k];
            float u = (i * 2f / (G - 1) - 1f) * Hu, v = (j * 2f / (G - 1) - 1f) * Hv;
            V3 s = Skin(u, v, out V3 n, out V4 w, out V3 way);
            float low = Lowest > 0f ? L[k] : 0f;
            V3 p = s + way * (D[k] - low);
            g.Bend = w;
            int q = g.Add(p, 10f, 0f, 0f, 1f);
            g.N[q] = n;
            g.Shut[q] = s - way * (low + 0.003f) - p;
            return at[k] = q;
        }
        bool Dented(int k) => F[k] <= 0.5f && Dot(In[k], In[k]) > 0.5f;
        for (int j = 0; j < G - 1; j++)
            for (int i = 0; i < G - 1; i++)
            {
                int a = j * G + i, b = a + 1, c = a + G, d = a + G + 1;
                if (!Dented(a) || !Dented(b) || !Dented(c) || !Dented(d)) continue;
                if (Math.Max(Math.Max(D[a], D[b]), Math.Max(D[c], D[d])) < least * 0.5f) continue;
                int pa = Point(i, j), pb = Point(i + 1, j), pc = Point(i, j + 1), pd = Point(i + 1, j + 1);
                g.T.Add(pa); g.T.Add(pc); g.T.Add(pb);
                g.T.Add(pb); g.T.Add(pc); g.T.Add(pd);
            }
        if (g.T.Count < 6) return null;
        GuardDeep = most;
        return g;
    }
    public float GuardDeep;                                  // (the deepest the game draws him dented under it)

    private V3 MapAt(float u, float v)
    {
        Cell(u, v, out int a, out float x, out float y);
        V3 p = Map[a], q = Map[a + 1], r = Map[a + G], s = Map[a + G + 1];
        if (p.z + q.z + r.z + s.z < 3.5f) return default;
        if (Math.Max(Math.Max(MathF.Abs(p.x - s.x), MathF.Abs(q.x - r.x)), Math.Max(MathF.Abs(p.y - s.y), MathF.Abs(q.y - r.y))) > 0.06f) return default;
        return Mix(Map, a, x, y);
    }
    // (171) how much of his skin there is another part's (0..1); 1 past the lattice
    public float Theirs2(float u, float v)
    {
        if (MathF.Abs(u) > Hu * 0.97f || MathF.Abs(v) > Hv * 0.97f) return MathF.Abs(u) > R0 * 2.6f || MathF.Abs(v) > 0.40f ? 1f : 0f;
        if (Seen < 0.35f) return 0f;
        Cell(u, v, out int a, out float x, out float y);
        return Mix(F, a, x, y);
    }
    private const float Torn = 0.0035f;                      // (the game's dent under its red starts about there)
    private const float Beside = 0.007f;                     // (a dent that shallow beside our hole is left as it is)

    // How wide (mean radius) and how deep a hole is for all that hit it (OpenWound.Total: 7 for a shotgun blast close by).
    // The game dents him 25-33 cm wide with one blast, and the hole was as wide as that (owner: much too large).
    public static float WideFor(float total, bool trunk, float r0) => trunk ? 0.042f + 0.094f * (1f - MathF.Exp(-total / 24f)) + 0.040f * (1f - MathF.Exp(-total / 90f)) : Math.Min(0.027f + 0.042f * (1f - MathF.Exp(-total / 20f)) + 0.016f * (1f - MathF.Exp(-total / 60f)), r0 * 1.05f);
    public static float DeepFor(float total, bool trunk) => trunk ? 0.130f * (1f - MathF.Exp(-total / 14f)) + 0.050f * (1f - MathF.Exp(-total / 70f)) : 0.058f * (1f - MathF.Exp(-total / 10f)) + 0.022f * (1f - MathF.Exp(-total / 50f));
    // .. and how far his skin sinks in round it, how far out (owner: "doesnt cave in enough, just the top layer of skin comes off")
    public static float SinkFor(float total, bool trunk, float r0) => trunk ? Math.Min(0.082f * (1f - MathF.Exp(-total / 10f)), r0 * 0.56f) : Math.Min(0.026f * (1f - MathF.Exp(-total / 7f)), r0 * 0.28f);
    public static float SinkWide(float wide, bool trunk, float r0) => trunk ? wide * 1.75f : Math.Max(wide * 1.6f, r0 * 1.2f);
    // (87) An exit wound (mean radius): where the bullet came out it tore him wider than where it went in, and the more went out
    // there the wider (owner: "they're just the base gore that would be on the front but placed on the back"). One rifle round
    // ~3 cm across, three ~5, a pistol's a little less (its wounds are smaller: less Total).
    public static float ExitWide(float total, bool trunk, float r0) => trunk ? 0.0105f + 0.017f * (1f - MathF.Exp(-total / 1.1f)) + 0.024f * (1f - MathF.Exp(-total / 7f)) : Math.Min(0.0095f + 0.012f * (1f - MathF.Exp(-total / 1.1f)) + 0.012f * (1f - MathF.Exp(-total / 6f)), r0 * 0.8f);
    // (99) A hole in his head (mean radius) and how much deeper for all that hit it: a pistol's round ~1.8 cm across, a rifle's ~2.2,
    // a few in one place ~4, a shotgun close by ~6-7; deeper into his brain the more went in there
    // (106) past ~3.5 of it, blown out: the side of his head (owner: "you should be able to blow the side of his head off and such"). A shotgun
    // close by (Total ~11) ~14 cm across, two ~17 (at most 0.85 of his head's radius). A rifle's rounds in one place grow it slowly
    public static float HeadWide(float total, float r0, float cap = 0.85f) => Math.Min(0.0080f + 0.030f * (1f - MathF.Exp(-total / 6f)) + 0.012f * (1f - MathF.Exp(-total / 30f)) + BlowWide(total), r0 * cap);
    public static float BlowWide(float total) => 0.050f * (1f - MathF.Exp(-Math.Max(0f, total - 3.5f) / 8f));
    public static float HeadDeep(float total) => 0.010f * (1f - MathF.Exp(-total / 1.5f)) + 0.030f * (1f - MathF.Exp(-total / 8f)) + 0.6f * BlowWide(total);
    // (100) a bullet's hole in his body or a limb (radius): a pistol's ~1.8 cm across, a rifle's ~2, three ~3, many ~5, wider still with more
    public static float BulletWide(float total, bool trunk, float r0) => Math.Min(0.0085f + 0.030f * (1f - MathF.Exp(-total / 6f)) + 0.020f * (1f - MathF.Exp(-total / 25f)), r0 * (trunk ? 0.45f : 0.55f));
    public static float BulletDeep(float total) => 0.012f * (1f - MathF.Exp(-total / 1.5f)) + 0.035f * (1f - MathF.Exp(-total / 8f));
    public static float HeadExitWide(float total, float r0) => Math.Min(0.011f + 0.014f * (1f - MathF.Exp(-total / 1.1f)) + 0.014f * (1f - MathF.Exp(-total / 6f)) + 1.1f * BlowWide(total), r0 * 0.85f);
    // (8) Skin peeled off (mean radius): shot along his skin a blast takes a long strip of it, not a hole: ~4 cm wide and 9 long from
    // one blast on his side, more the more hit it
    public static float PeelWide(float total, bool trunk, float r0) => trunk ? 0.024f + 0.020f * (1f - MathF.Exp(-total / 5f)) + 0.014f * (1f - MathF.Exp(-total / 25f)) : Math.Min(0.018f + 0.014f * (1f - MathF.Exp(-total / 4f)) + 0.010f * (1f - MathF.Exp(-total / 20f)), r0 * 0.95f);
    // .. its shape: long along the way the shot went (u, v), narrow across it, a little wider where it was hit
    public static void PeelDiscs(float wide, float u, float v, float pu, float pv, List<(float U, float V)> places, float seed, List<(float U, float V, float R)> to)
    {
        float l = MathF.Sqrt(pu * pu + pv * pv);
        if (l < 1e-4f) { Discs(wide, u, v, places, seed, to); return; }
        pu /= l; pv /= l;
        float h = seed * 23.17f;
        for (int k = -3; k <= 3; k++)
        {
            float t = k / 3f, g = h + k * 0.618034f;
            g -= MathF.Floor(g);
            // (tapering to the end it was torn from; wide and blunt where it still hangs on)
            float r = wide * (0.60f + 0.10f * g) * (k < 0 ? 1f - 0.22f * t * t : 1f - 0.08f * t * t);
            to.Add((u + pu * t * wide * 1.15f, v + pv * t * wide * 1.15f, r));
        }
        int n = 0;
        foreach (var (pu1, pv1) in places)
        {
            float x = pu1 - u, y = pv1 - v, along = x * pu + y * pv, across = -x * pv + y * pu, g = h * 1.7f + n++ * 0.618034f;
            g -= MathF.Floor(g);
            along = Math.Clamp(along, -wide * 1.1f, wide * 1.1f); across = Math.Clamp(across, -wide * 0.35f, wide * 0.35f);
            to.Add((u + pu * along - pv * across, v + pv * along + pu * across, wide * (0.34f + 0.16f * g)));
        }
    }
    // .. and its shape: a middle, and something round each place that was hit (u, v), drawn in to where it belongs
    public static void Discs(float wide, float u, float v, List<(float U, float V)> places, float seed, List<(float U, float V, float R)> to)
    {
        to.Add((u, v, wide * 0.86f));
        int n = 0;
        foreach (var (pu, pv) in places)
        {
            float x = pu - u, y = pv - v, far = MathF.Sqrt(x * x + y * y), in1 = far > 1e-4f ? Math.Min(1f, wide * 0.66f / far) : 1f, h = seed * 57.31f + n++ * 0.618034f;
            h -= MathF.Floor(h);
            to.Add((u + x * in1, v + y * in1, wide * (0.30f + 0.24f * h)));
        }
    }
    // how far inside that a place is (m; < 0: outside)
    public float Within(float u, float v)
    {
        float best = -1f;
        foreach (var (au, av, ar) in Also) { float x = u - au, y = v - av; best = Math.Max(best, ar - MathF.Sqrt(x * x + y * y)); }
        if (best < -0.02f || best > 0.02f) return best;
        // (ragged: the same there however wide it has grown. An exit wound is small: its tears make it ragged, not this)
        float rag = Why == 7 ? 0.4f : Why == 8 ? 0.75f : 1f;
        if (Skull || Small) rag *= 0.4f;                              // (99: a hole in his head is small: its own tears make it ragged)
        return best + rag * (0.015f * (Noise(new V3((u + U0) * 48f, (v + V0) * 48f, 3.3f)) - 0.5f) + 0.007f * (Noise(new V3((u + U0) * 120f, (v + V0) * 120f, 7.7f)) - 0.5f));
    }
    // how torn it is there: the game's dent, and what is torn away whatever the game draws
    private float Open(float u, float v, float dent)
    {
        if (Also.Count == 0) return dent;
        float w = Within(u, v);
        return w > 0f ? Math.Max(dent, 0.012f + 0.35f * w) : dent < Beside ? 0f : dent;
    }
    // a place on its edge, for telling whether two of them meet
    public const int Around = Round;
    public void EdgePlace(int i, out float u, out float v) { if (pullU != null) { int q = i * pullU.Length / Round; u = pullU[q]; v = pullV[q]; return; } float a = 6.2831853f * i / Round; u = cu + MathF.Cos(a) * hand * rim[i]; v = cv + MathF.Sin(a) * rim[i]; }
    // false: no hole worth opening there
    public bool Outline()
    {
        if (Seen < 0.5f)
        {
            // (no normals read: from the lattice itself)
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    int k = j * G + i;
                    V3 a = S[j * G + Math.Min(i + 1, G - 1)] - S[j * G + Math.Max(i - 1, 0)], b = S[Math.Min(j + 1, G - 1) * G + i] - S[Math.Max(j - 1, 0) * G + i];
                    var n = Unit(Cross(a, b));
                    N[k] = Dot(n, In[k]) > 0f ? n * -1f : n;
                }
        }
        {
            int c = G * G / 2;
            hand = Dot(Cross(S[c + 1] - S[c - 1], S[c + G] - S[c - G]), In[c]) > 0f ? -1f : 1f;
        }
        var e = new float[G * G];                            // how torn it is at each place of the lattice
        for (int k = 0; k < G * G; k++) e[k] = Seen > 0.35f && F[k] > 0.5f ? 0f : Open((k % G) * 2f * Hu / (G - 1) - Hu, (k / G) * 2f * Hv / (G - 1) - Hv, D[k] - P[k]);
        int top = 0;
        float most = -1f;
        // (from its own middle: the deepest place of them all may be another hole's)
        for (int k = 0; k < G * G; k++)
        {
            float d = e[k], x = (k % G) * 2f * Hu / (G - 1) - Hu - LookU, y = (k / G) * 2f * Hv / (G - 1) - Hv - LookV;
            if (d < Torn) continue;
            d -= 0.45f * Math.Max(0f, MathF.Sqrt(x * x + y * y) - 0.02f);
            if (d > most) { most = d; top = k; }
        }
        Deepest = D[top] - P[top];
        if (most <= -1f || e[top] < 0.009f) return false;
        // all that hangs together with its deepest place (holes side by side are one, with a little skin left between)
        var inside = new bool[G * G];
        var todo = new Stack<int>();
        inside[top] = true;
        todo.Push(top);
        foreach (var (au, av, ar) in Also)
            for (int k = 0; k < G * G; k++)
            {
                float x = (k % G) * 2f * Hu / (G - 1) - Hu - au, y = (k / G) * 2f * Hv / (G - 1) - Hv - av;
                if (!inside[k] && x * x + y * y < ar * ar && e[k] > Torn) { inside[k] = true; todo.Push(k); }
            }
        float su = 2f * Hu / (G - 1), sv = 2f * Hv / (G - 1), w = 0f;
        int ru = Math.Max(1, (int)(0.013f / su)), rv = Math.Max(1, (int)(0.013f / sv));
        Edge = false;
        cu = cv = 0f;
        while (todo.Count > 0)
        {
            int k = todo.Pop(), i = k % G, j = k / G;
            float d = e[k];
            Deepest = Math.Max(Deepest, D[k] - P[k]);
            cu += (i * su - Hu) * d; cv += (j * sv - Hv) * d; w += d;
            if (i <= 1 || j <= 1 || i >= G - 2 || j >= G - 2) Edge = true;
            for (int b = Math.Max(0, j - rv); b <= Math.Min(G - 1, j + rv); b++)
                for (int a = Math.Max(0, i - ru); a <= Math.Min(G - 1, i + ru); a++)
                {
                    int q = b * G + a;
                    if (inside[q] || e[q] < Torn) continue;
                    inside[q] = true;
                    todo.Push(q);
                }
        }
        cu /= w; cv /= w;
        var r = new float[Round];
        for (int i = 0; i < Round; i++)
        {
            float a = 6.2831853f * i / Round, x = MathF.Cos(a) * hand, y = MathF.Sin(a), last = 0f;
            for (float s = 0f; s < 0.22f; s += 0.002f)
            {
                float u = cu + x * s, v = cv + y * s;
                if (MathF.Abs(u) > Hu * 0.96f || MathF.Abs(v) > Hv * 0.96f) break;
                Cell(u, v, out int k, out float fx, out float fy);
                if (Open(u, v, Mix(D, k, fx, fy) - Mix(P, k, fx, fy)) > Torn && (inside[k] || inside[k + 1] || inside[k + G] || inside[k + G + 1])) last = s;
                else if (s - last > (last > 0f ? 0.014f : 0.05f)) break;
            }
            r[i] = Math.Max(last, 0.006f);
        }
        // (all of it, also what lies round a corner from its middle: the game's dent stuck out beside the hole there)
        for (int k = 0; k < G * G; k++)
        {
            if (!inside[k]) continue;
            float x = ((k % G) * su - Hu - cu) * hand, y = (k / G) * sv - Hv - cv, s = MathF.Sqrt(x * x + y * y);
            if (s < 0.004f) continue;
            float a = MathF.Atan2(y, x) / 6.2831853f, half = Math.Min(MathF.Atan(0.75f * Math.Max(su, sv) / s), 1.2f) / 6.2831853f * Round, ux = x / s * hand, uy = y / s;
            // (on to where the dent ends, between this place of the lattice and the next)
            for (float end = s + Math.Max(su, sv) * 1.5f; s < end; s += 0.0015f)
            {
                float u = cu + ux * s, v = cv + uy * s;
                if (MathF.Abs(u) > Hu * 0.96f || MathF.Abs(v) > Hv * 0.96f) break;
                Cell(u, v, out int c, out float fx, out float fy);
                if (Open(u, v, Mix(D, c, fx, fy) - Mix(P, c, fx, fy)) < Torn) break;
            }
            int mid = (int)MathF.Round((a - MathF.Floor(a)) * Round), w1 = (int)MathF.Ceiling(half);
            for (int i = -w1; i <= w1; i++) { int q = ((mid + i) % Round + Round) % Round; r[q] = Math.Max(r[q], s * (1f - 0.12f * i * i / (half * half + 1f))); }
        }
        // (an arm of it stays as long as it is when the edge is evened out)
        for (int i = 0; i < Round; i++) { rim[i] = r[i]; for (int q = -2; q <= 2; q++) rim[i] = Math.Max(rim[i], r[(i + q + Round) % Round] - 0.0015f * Math.Abs(q)); }
        Array.Copy(rim, r, Round);
        Mean = 0f;
        for (int pass = 0; pass < 4; pass++) { for (int i = 0; i < Round; i++) rim[i] = 0.25f * r[(i + Round - 1) % Round] + 0.5f * r[i] + 0.25f * r[(i + 1) % Round]; Array.Copy(rim, r, Round); }
        // (it stops where an arm, a leg or his head begins)
        for (int i = 0; i < Round; i++)
        {
            float a = 6.2831853f * i / Round, x = MathF.Cos(a) * hand, y = MathF.Sin(a);
            while (rim[i] > 0.008f)
            {
                float s = rim[i] + 0.006f;
                Cell(cu + x * s, cv + y * s, out int c, out float fx, out float fy);
                if (Mix(F, c, fx, fy) < 0.72f) break;
                rim[i] -= 0.002f;
            }
        }
        foreach (float f in rim) Mean += f / Round;
        At = Under(cu, cv, 0f);
        // the way out of it: as his skin faced, over all of it
        V3 face = default;
        for (int k = 0; k < G * G; k++) if (inside[k]) face += N[k] * e[k];
        Cell(cu, cv, out int m, out float mx, out float my);
        Out = Unit(Unit(face) + Unit(Mix(N, m, mx, my)));
        Thick = Far(At + Out * 0.01f, Out * -1f, R0 * 3.2f) - 0.01f;
        if (!(Thick > R0 * 0.9f)) Thick = R0 * 1.8f;
        Thick = Math.Min(Thick, R0 * 2.6f);
        return Mean >= (Skull || Small ? 0.0055f : Why == 7 ? 0.0075f : 0.016f);       // (an exit wound may be small; 99: a bullet's hole in his head smaller still)
    }

    public bool Holds(float u, float v, float more) { if (Pulled) return Within(u, v) > -more; float x = (u - cu) * hand, y = v - cv, a = MathF.Atan2(y, x) / 6.2831853f; return MathF.Sqrt(x * x + y * y) < rim[(int)((a - MathF.Floor(a)) * Round) % Round] + more; }

    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6f), 0f, 1f); return t * t * (3f - 2f * t); }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(Dot(a, a)); return l > 1e-12f ? a * (1f / l) : new V3(0f, 1f, 0f); }
    private static float Noise(V3 p) => SkullHollow.Noise(p);
}

}
