using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// A head caved in (FlowCore.Heads.Cave.cs), with gore of our own (owner: "it uses the base game's gore, so we should have
/// our own for it, his face should sort of split"; then "the face could split vertically and sort of flop around"). The game
/// still presses his skin in; over its dent lies his skin as ours (the wound's edge mesh, CarlFlowTorn kind 0: bruised and
/// bloodied, 1.2 mm over the game's dent, fading out where that ends). It splits up and down his face through where he was
/// struck: there his skull gapes, and his skin, torn along it, is peeled back on both sides as two loose flaps (skin outside,
/// raw underneath) that swing as his head moves. In the split: his skin's torn edge, what was under it, the bone bared, its
/// broken edge, and down in it what is under the skull. Short cracks run off it, and on from its ends. The splits are holes
/// (CarlFlowPit: a lid over each, CarlFlowFlesh for what is in them), so what the game draws in its dent can't show there.
/// All of it is on the lattice of FleshOpen.cs (u round him, v up him), laid round the dent's middle.
/// </summary>
internal sealed partial class FleshOpen
{
    public float CaveA, CaveB, CaveDeep;                     // a caved-in head (Why 6): the dent's half sizes round him (u) and up (v), how deep (m)
    public bool CaveBlunt;                                   // .. by a blow (wider, more splits), not a bullet
    public float CaveReach;                                  // .. how far out our skin goes over it (mean, m)
    public float CaveCut;                                    // .. share of the ways round where the dent went on past the lattice
    public bool MayWiden;                                    // .. then it may be looked at again wider (set by FlowCore.Lattice)
    public int CaveCracks, CaveFlaps;                        // how many cracks it was made with, rows of skin peeled back (the log)
    public float SplitLong, SplitGape, SplitPeel;            // its split up his face: how long, how far its bone gapes, how far his skin is peeled back each side (m)

    // (93) his jaw's gap and his caves' gore are two wounds of his head (owner: "if his jaw comes off, previously caved in gore
    // disappears": the jaw took the caves' one wound over). Each draws its sheet only where his face is nearer its own place than the
    // other's (their sizes counted: an ellipse each, its half sizes round him, up and down), a little over the line, and its cracks
    // stop there. FlowCore.Lattice fills these in: the other's place on this lattice
    public readonly List<(float U, float V, float A, float Bu, float Bd, bool Wins)> Others = new();
    public float MineU, MineV, MineA, MineBu, MineBd;
    public bool MineWins;                                    // (the jaw's gap: inside its own ellipse it is always its own)
    private static float RegionE(float u, float v, float u0, float v0, float a, float bu, float bd)
    {
        float x = (u - u0) / Math.Max(a, 0.005f), y = (v - v0) / Math.Max(v >= v0 ? bu : bd, 0.005f);
        return MathF.Sqrt(x * x + y * y);
    }
    private bool Theirs(float u, float v, float k) => TheirsBy(u, v, k, 1f, 1f) > 0f;
    // (96: a crack of the caves' stops short of the band where the two sheets overlap: it ran on to the line, past this sheet's own
    // edge, and the game's dent showed in the hole it left there, bench green)
    private bool CrackTheirs(float u, float v) => TheirsBy(u, v, 0.75f, 1.10f, 1f) > 0f;
    // (96) the same as a smooth number (> 0: theirs), so a sheet can be cut along the line itself. wins: how far out the other's
    // own ellipse is always its (1 = its edge); mineIn: the same for mine, when mine wins
    private float TheirsBy(float u, float v, float k, float wins, float mineIn)
    {
        if (Others.Count == 0 || MineA <= 0f) return -1f;
        float mine = RegionE(u, v, MineU, MineV, MineA, MineBu, MineBd), best = -1e9f;
        foreach (var o in Others)
        {
            float e = RegionE(u, v, o.U, o.V, o.A, o.Bu, o.Bd), t = mine - e * k;
            if (o.Wins) t = Math.Max(t, wins - e);
            best = Math.Max(best, t);
        }
        if (MineWins) best = Math.Min(best, mine - mineIn);
        return best;
    }
    public int TheirsLeftOut;                                // sheet triangles left to the other wound (the log)
    // a sheet's triangles from t0 on on the other's side taken out (after FromOuterEdge: so the line between is no outer edge of it,
    // where it would show the game's dent). (96: cut along the line itself: whole triangles left out by their middles gave each sheet
    // a saw-toothed edge, the two didn't fit, and his dent showed between the teeth: a comb along the top of the jaw's gap, and a row
    // of big teeth on a widened one, owner: "a staticky texture on the side of it")
    private void LeaveTheirs(TornHead.Part m, int t0, Func<int, (float U, float V)> uvOf)
    {
        if (Others.Count == 0 || MineA <= 0f) return;
        // (the jaw's gap keeps a band past the line, the caves' sheet starts a little before it: a narrow overlap, never a gap where
        // the game's dent shows; in it the caves' sheet lies a hair behind, MakeCave)
        float kk = MineWins ? 1.35f : 0.85f, wins = MineWins ? 1f : 0.97f, mineIn = 1.03f;
        var uvNew = new Dictionary<int, (float U, float V)>();
        var kv = new Dictionary<int, float>();
        (float U, float V) UV(int i) => uvNew.TryGetValue(i, out var x) ? x : uvOf(i);
        float Kv(int i)
        {
            if (kv.TryGetValue(i, out float k)) return k;
            var (u, v) = UV(i);
            return kv[i] = -TheirsBy(u, v, kk, wins, mineIn);
        }
        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        var cutAt = new Dictionary<long, int>();
        int Cut(int a, int b)
        {
            long key = Key(a, b);
            if (cutAt.TryGetValue(key, out int c)) return c;
            float ka = Kv(a), kb = Kv(b), t = Math.Clamp(ka / (ka - kb), 0.02f, 0.98f);
            c = Between(m, a, b, t);
            var (ua, va) = UV(a); var (ub, vb) = UV(b);
            uvNew[c] = (ua + (ub - ua) * t, va + (vb - va) * t); kv[c] = 0f;
            return cutAt[key] = c;
        }
        var keep = new List<int>(m.T.Count - t0);
        var line = new List<(int A, int B, V3 Away)>();
        for (int t = t0; t + 2 < m.T.Count; t += 3)
        {
            int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
            bool ia = Kv(a) > 0f, ib = Kv(b) > 0f, ic = Kv(c) > 0f;
            int n = (ia ? 1 : 0) + (ib ? 1 : 0) + (ic ? 1 : 0);
            if (n == 3) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
            TheirsLeftOut++;
            if (n == 0) continue;
            // (turned so the odd one out comes first; the same way round)
            bool odd = n == 1 ? ia : !ia;
            int x = a, y = b, z = c;
            if (!odd) { bool oddB = n == 1 ? ib : !ib; if (oddB) (x, y, z) = (b, c, a); else (x, y, z) = (c, a, b); }
            int xy = Cut(x, y), xz = Cut(x, z);
            V3 away = (m.P[y] + m.P[z]) * 0.5f - m.P[x];
            if (n == 1) { keep.Add(x); keep.Add(xy); keep.Add(xz); line.Add((xy, xz, away)); }
            else { keep.Add(xy); keep.Add(y); keep.Add(z); keep.Add(xy); keep.Add(z); keep.Add(xz); line.Add((xz, xy, away * -1f)); }
        }
        // (the two sheets lie over the game's dent a little differently, so along the line between them there is a step, and from
        // above the game's dent showed in it, bench green: a skirt of this sheet goes down from the line, 1.4 cm in under it. 96: its
        // own points, facing out of this sheet: with the sheet's, seen edge on, every other triangle of it was drawn as its raw back,
        // a comb of spikes along the top of the jaw's gap)
        foreach (var (a, b, away) in line)
        {
            V3 nm = m.N[a] + m.N[b], o = away - nm * (Dot(away, nm) / Math.Max(Dot(nm, nm), 1e-12f));
            if (Dot(o, o) < 1e-12f) continue;
            // (lit as turned in under the edge: a crease in his skin, not a pale line where the two sheets meet)
            o = Unit(Unit(o) * 0.6f - Unit(nm) * 0.8f);
            int Copy(int i, float down)
            {
                m.Bend = m.W[i];
                int d = m.Add(m.P[i] - m.N[i] * down, m.Uv[i].x, m.Uv[i].y, m.Uv2[i].x, m.Uv2[i].y);
                m.N[d] = o; m.Shut[d] = m.Shut[i]; m.Sk[d] = m.Sk[i]; m.H[d] = m.H[i];
                return d;
            }
            int ta = Copy(a, 0f), tb = Copy(b, 0f), da = Copy(a, 0.014f), db = Copy(b, 0.014f);
            keep.Add(ta); keep.Add(db); keep.Add(tb); keep.Add(ta); keep.Add(da); keep.Add(db);
            SkirtEdges++;
        }
        int tail = m.T.Count - t0;
        m.T.RemoveRange(t0, tail);
        m.T.AddRange(keep);
    }
    public int SkirtEdges;
    // a point of a sheet between two of its points (t: from a to b), all it carries
    private static int Between(TornHead.Part m, int a, int b, float t)
    {
        V2 ua = m.Uv[a], ub = m.Uv[b], wa = m.Uv2[a], wb = m.Uv2[b];
        float kind = MathF.Abs(ua.x - ub.x) > 0.5f ? (t < 0.5f ? ua.x : ub.x) : ua.x + (ub.x - ua.x) * t;
        m.Bend = m.W[a] * (1f - t) + m.W[b] * t;
        int c = m.Add(m.P[a] * (1f - t) + m.P[b] * t, kind, ua.y + (ub.y - ua.y) * t, wa.x + (wb.x - wa.x) * t, wa.y + (wb.y - wa.y) * t);
        m.N[c] = Unit(m.N[a] * (1f - t) + m.N[b] * t);
        m.Shut[c] = m.Shut[a] * (1f - t) + m.Shut[b] * t;
        m.Sk[c] = m.Sk[a] * (1f - t) + m.Sk[b] * t;
        m.H[c] = m.H[a] + (m.H[b] - m.H[a]) * t;
        return c;
    }

    private readonly List<(float[] U, float[] V, float[] W, float Lu, float Hu1, float Lv, float Hv1)> crk = new();
    private float[] mainG;                                   // the split (crk[0]): how far its bone gapes at each of its points (half, m); its W: how far his skin is open
    private float burst, bu, bv, snapMost;                   // where it was struck; how far a place in a split is moved out onto its edge at most

    // how far out the dent's edge is that way (az: round its middle, as rim[] is)
    private float EllR(float az)
    {
        float c = MathF.Cos(az) / Math.Max(CaveA, 0.005f), s = MathF.Sin(az) / Math.Max(CaveB, 0.005f);
        return 1f / MathF.Sqrt(c * c + s * s);
    }

    // how far inside a split a place is (m; < 0: on his skin, that far from the nearest one, up to ~2 cm)
    private float Gap(float u, float v) => Gap(u, v, -1);
    // (only: that split alone)
    private float Gap(float u, float v, int only)
    {
        float x = u - bu, y = v - bv, best = burst - MathF.Sqrt(x * x + y * y), w0 = burst;
        int bi = -1;
        for (int ci = 0; ci < crk.Count; ci++)
        {
            if (only >= 0 && ci != only) continue;
            var (U, V, W, lu, hu, lv, hv) = crk[ci];
            if (u < lu || u > hu || v < lv || v > hv) continue;
            for (int j = 0; j + 1 < U.Length; j++)
            {
                float ax = U[j], ay = V[j], dx = U[j + 1] - ax, dy = V[j + 1] - ay;
                float t = Math.Clamp(((u - ax) * dx + (v - ay) * dy) / Math.Max(dx * dx + dy * dy, 1e-12f), 0f, 1f);
                float px = u - ax - dx * t, py = v - ay - dy * t, w = W[j] + (W[j + 1] - W[j]) * t, g = w - MathF.Sqrt(px * px + py * py);
                if (g > best) { best = g; w0 = w; bi = ci; }
            }
        }
        if (best < -0.006f) return best;
        float p = u + U0, q = v + V0;
        // (a gash, FleshOpen.Gash.cs: cut, not torn; an axe's a little rough)
        if (Gash || Burn || Crush) return best + (bi >= 0 && bi < rags.Count ? rags[bi] : gashRag) * (0.8f * (Noise(new V3(p * 140f, q * 140f, s1)) - 0.5f) + 0.4f * (Noise(new V3(p * 330f, q * 330f, s1 + 5f)) - 0.5f));
        // (the split up his face: where his skin still holds to the bone, an even line; its flaps are what is torn)
        if (bi == 0) return best + 0.0024f * (Noise(new V3(p * 90f, q * 90f, s1)) - 0.5f) + 0.0009f * (Noise(new V3(p * 230f, q * 230f, s1 + 5f)) - 0.5f);
        // (torn, not cut: ragged, the same where it was before when it is made anew; not saw-toothed, it stood up in spikes)
        float amp = Math.Min(0.5f * w0, 0.0025f);
        return best + amp * (0.85f * (Noise(new V3(p * 120f, q * 120f, s1)) - 0.5f) + 0.40f * (Noise(new V3(p * 300f, q * 300f, s1 + 5f)) - 0.5f));
    }

    // a place in a split moved out onto its edge
    private void Snap(ref float u, ref float v)
    {
        float u0 = u, v0 = v, most = snapMost;
        for (int it = 0; it < 8; it++)
        {
            float g = Gap(u, v);
            if (g <= 0f && g > -0.00008f) return;
            if (g <= 0f && it > 0) return;
            const float e = 0.0002f;
            float gx = (Gap(u + e, v) - Gap(u - e, v)) / (2f * e), gy = (Gap(u, v + e) - Gap(u, v - e)) / (2f * e), l = MathF.Sqrt(gx * gx + gy * gy);
            if (l < 1e-4f) { gx = u - bu; gy = v - bv; l = Math.Max(MathF.Sqrt(gx * gx + gy * gy), 1e-6f); gx /= l; gy /= l; l = 1f; }
            float by = (g + 0.00003f) / Math.Max(l, 0.5f);
            u -= gx / l * by; v -= gy / l * by;
            float du = u - u0, dv = v - v0, off = MathF.Sqrt(du * du + dv * dv);
            if (off > most) { u = u0 + du / off * most; v = v0 + dv / off * most; return; }
        }
    }

    // the game's dent there (with its own normal, not his skin's as it was)
    private V3 Dented(float u, float v, V3 ns, out V3 n)
    {
        // (182, owner: "you can see his individual polygon things") his skin is ~1000 flat triangles, shaded across them smoothly (ns): only how the dent tilts it is added to
        // that, not the triangles' own tilt, which is in both
        const float e = 0.0016f;
        V3 Two(float a, float b, out V3 flat) { flat = Skin(a, b, out _, out _, out V3 way); return flat + way * Deep(a, b); }
        V3 du = Two(u + e, v, out V3 fa) - Two(u - e, v, out V3 fb), dv = Two(u, v + e, out V3 fc) - Two(u, v - e, out V3 fd);
        n = Unit(Cross(du, dv));
        V3 nf = Unit(Cross(fa - fb, fc - fd));
        if (Dot(n, ns) < 0f) n = n * -1f;
        if (Dot(nf, ns) < 0f) nf = nf * -1f;
        if (Dot(n, ns) < 0.05f) n = ns;                      // (folded: as his skin was)
        else if (Dot(nf, ns) > 0.3f) n = Unit(ns + n - nf);
        return Drawn(u, v, out _);
    }

    private (float[] U, float[] V, float[] W, float Lu, float Hu1, float Lv, float Hv1) Crack(Random rnd, float u, float v, float dir, float len, float w, int n, float wander)
    {
        var U = new float[n]; var V = new float[n]; var W = new float[n];
        float aim = dir, step = len / (n - 1);
        int last = n;
        for (int j = 0; j < n; j++)
        {
            float t = j / (n - 1f);
            U[j] = u; V[j] = v;
            W[j] = w * MathF.Pow(1f - t, 0.75f) + 0.0002f;
            dir += ((float)rnd.NextDouble() - 0.5f) * 2f * wander + (aim - dir) * 0.25f;
            u += MathF.Cos(dir) * step; v += MathF.Sin(dir) * step;
            float x = u - cu, y = v - cv;
            if (j >= 2 && (MathF.Sqrt(x * x + y * y) > EllR(MathF.Atan2(y, x)) * 0.93f || CrackTheirs(u, v))) { last = j + 1; break; }
        }
        if (last < n) { Array.Resize(ref U, last); Array.Resize(ref V, last); Array.Resize(ref W, last); W[last - 2] *= 0.6f; }
        W[^1] = 0.0002f;
        return Boxed(U, V, W);
    }
    private static (float[], float[], float[], float, float, float, float) Boxed(float[] U, float[] V, float[] W)
    {
        float lu = 9f, hu = -9f, lv = 9f, hv = -9f, most = 0f;
        for (int j = 0; j < U.Length; j++) { lu = Math.Min(lu, U[j]); hu = Math.Max(hu, U[j]); lv = Math.Min(lv, V[j]); hv = Math.Max(hv, V[j]); most = Math.Max(most, W[j]); }
        float m = most * 1.6f + 0.022f;
        return (U, V, W, lu - m, hu + m, lv - m, hv + m);
    }

    // The split up and down his face through where he was struck: his skull gapes along it, his skin is torn along it and
    // peeled back on both sides. Widest where he was struck, closing at its ends; only over the dent (beyond it his skin is
    // the game's, and whole).
    private void MainSplit(Random rnd)
    {
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        // (deep ones split his head most of the way in two: owner, "sort of splitting his head in two, but not all the way")
        float gMax = Math.Clamp(0.0015f + 0.17f * CaveDeep, 0.003f, 0.024f) * (CaveBlunt ? 1f : 0.75f);
        float peel = Math.Clamp(0.22f * CaveA, 0.006f, 0.026f) * (CaveBlunt ? 1f : 0.6f) * Math.Clamp(0.5f + CaveDeep / 0.05f, 0.6f, 1.3f);
        float len = 2f * Math.Min(CaveB, 0.075f + 0.35f * CaveDeep) * Math.Clamp(0.45f + CaveDeep / 0.06f, 0.5f, 1.1f);
        float tilt = Fr(-0.18f, 0.18f), w1 = Fr(0f, 50f), share = Fr(0.38f, 0.62f);
        bool Inside(float a)
        {
            float u = bu + tilt * a, v = bv + a, x = u - cu, y = v - cv;
            if (MathF.Sqrt(x * x + y * y) > EllR(MathF.Atan2(y, x)) || MathF.Abs(u) > Hu * 0.9f || MathF.Abs(v) > Hv * 0.9f || CrackTheirs(u, v)) return false;
            if (Seen > 0.35f) { Cell(u, v, out int c, out float fx, out float fy); if (Mix(F, c, fx, fy) > 0.5f) return false; }      // (none of his head's skin there: over the crown)
            return true;
        }
        float up = len * (1f - share), down = len * share;
        for (int i = 0; i < 30 && up > 0.008f && !Inside(up); i++) up *= 0.9f;
        for (int i = 0; i < 30 && down > 0.008f && !Inside(-down); i++) down *= 0.9f;
        up = Math.Max(up, 0.008f); down = Math.Max(down, 0.008f);
        float total = up + down, peak = down / total;
        const int M = 28;
        var U = new float[M]; var V = new float[M]; var W = new float[M]; var G = new float[M];
        for (int j = 0; j < M; j++)
        {
            float t = j / (M - 1f), along = -down + total * t;
            float s = Math.Max(0f, t < peak ? MathF.Sin(1.5707963f * t / Math.Max(peak, 1e-3f)) : MathF.Sin(1.5707963f * (1f - t) / Math.Max(1f - peak, 1e-3f)));
            U[j] = bu + tilt * along + (Noise(new V3(t * 4.5f, w1, 3f)) - 0.5f) * Math.Min(0.010f, total * 0.08f);
            V[j] = bv + along;
            G[j] = gMax * MathF.Pow(s, 1.3f) * (0.80f + 0.4f * Noise(new V3(t * 7f, w1, 8f))) + 0.0002f;
            W[j] = G[j] + peel * MathF.Pow(s, 0.55f) * (0.75f + 0.5f * Noise(new V3(t * 3.5f, w1, 13f))) + 0.0002f;
        }
        crk.Add(Boxed(U, V, W));
        mainG = G;
        SplitLong = total; SplitGape = gMax * 2f; SplitPeel = peel;
    }

    // a triangle facing that way (the lid is drawn only from in front)
    private static void TriOut(TornHead.Part m, int a, int b, int c, V3 o)
    {
        V3 f = Cross(m.P[b] - m.P[a], m.P[c] - m.P[a]);
        m.T.Add(a);
        if (Dot(f, o) >= 0f) { m.T.Add(b); m.T.Add(c); } else { m.T.Add(c); m.T.Add(b); }
    }

    // One edge of a split, from his skin down to its floor: depth, how far in from the edge (m; < 0: of `over`, the jagged
    // skull; > 1: of the whole way to the middle, 2 = the middle), what it is (CarlFlowFlesh: 1 flesh, 3 broken bone),
    // which layer (1 fat, 2 muscle, 3 torn up, 4 clot, 5 pale)
    private static readonly (float D, float In, float Kind, float Layer)[] wallRows =
    {
        (-0.0008f, 0f, 1f, 1.0f), (0.0014f, 0.00015f, 1f, 1.25f), (0.0034f, 0.0003f, 1f, 2.0f),
        (0.0039f, -1f, 3f, 0f), (0.0086f, -0.75f, 3f, 0f), (0.0097f, 0.0002f, 1f, 4.0f),
        (-0.55f, 1.60f, 1f, 3.0f), (-1f, 2f, 1f, 4.6f),
    };
    private const int WallRows = 8, OpenRows = 5;            // (where the top lies in another split: only from row 5 down)

    // One side of the split up his face, from his skin down: his skin's torn edge, what was under it, where that came off the
    // bone, the bone bared, its broken edge, through it, and what is under the skull (as wallRows, but inset in metres from his
    // skin's edge: re = how far that is from the middle, g = how far the bone is; bone: layer = how far from where it broke)
    private const int MainRows = 11, MainOpen = 4;
    private static (float D, float In, float Kind, float Layer) MainRow(int r, float re, float g, float over, float fh)
    {
        float F = Math.Max(0f, re - g), o = Math.Min(over, g * 0.6f + 0.0005f);
        float i4 = Math.Max(F * 0.45f, Math.Min(0.0012f, F)), i5 = Math.Max(F - o * 0.5f, F * 0.8f);
        switch (r)
        {
            case 0: return (-0.0008f, 0f, 1f, 1.0f);
            case 1: return (0.0016f, Math.Min(0.0004f, F), 1f, 1.25f);
            case 2: return (0.0040f, Math.Min(0.0010f, F), 1f, 2.0f);
            case 3: return (0.0055f, Math.Min(0.0025f, F * 0.35f + 0.0010f), 1f, 3.0f);
            case 4: return (0.0062f, i4, 2f, Math.Max(0f, F - i4));
            case 5: return (0.0064f, i5, 2f, Math.Max(0f, F - i5));
            case 6: return (0.0066f, F + o * 0.5f, 3f, 0f);
            case 7: return (0.0125f, F + o * 0.15f, 3f, 0f);
            case 8: return (0.0140f, F + 0.15f * g, 1f, 4.0f);
            case 9: return (Math.Max(0.016f, 0.55f * fh), F + 0.6f * g, 1f, 5.0f);
            default: return (Math.Max(0.018f, fh), F + g, 1f, 4.6f);
        }
    }

    // The game's dent as our skin lies over it. After a few blows with the sledgehammer it goes in nearly to the middle of his
    // head with walls straight down: laid over that his skin was pale sheets pulled over an edge (owner: "a sort of skin
    // stretching issue"). Ours goes in less the deeper it is, and nowhere steeper than his skin could: never deeper than the
    // game's, so that is never in front of it.
    // (92: the game's own depth before Drape, for the sheet's see-through edge: CarlFlowTorn reads it off what.z)
    private float[] GameD;
    private void Drape(bool shallowest = false, bool erode = false)
    {
        // (92: a jaw's gap is a torn hole, not a dent: steep walls and deep (owner: "not deep enough"); 1.25 held its middle ~3.5 cm in)
        float Slope = shallowest ? 3.2f : 1.25f;
        float du = 2f * Hu / (G - 1), dv = 2f * Hv / (G - 1);
        var was = (float[])D.Clone();
        GameD = (float[])D.Clone();
        if (shallowest || erode)
        {
            // (91: his jaw's press has walls 4-6 cm in over a row of 2 cm. Between two places of the lattice our skin cut across the top
            // of such a wall and lay behind the game's skin there: a grey ledge over the gap in the bench, green under it. So nowhere
            // deeper than the game's anywhere round a place: then also not between them)
            for (int k = 0; k < G * G; k++)
            {
                int i = k % G, j = k / G;
                float least = D[k];
                for (int b = Math.Max(0, j - 1); b <= Math.Min(G - 1, j + 1); b++)
                    for (int a = Math.Max(0, i - 1); a <= Math.Min(G - 1, i + 1); a++) least = Math.Min(least, D[b * G + a]);
                was[k] = least;
            }
            Array.Copy(was, D, D.Length);
        }
        for (int k = 0; k < G * G; k++)
        {
            V3 s = S[k] - Ax[k / G];
            // (88: up to ~0.88 of his radius, was ~0.72: crushed again and again his face goes right in, owner)
            float r = Math.Max(0.03f, (s - Up * Dot(s, Up)).magnitude), a = (shallowest ? 0.86f : 0.55f) * r, b = (shallowest ? 0.13f : 0.33f) * r, d = D[k];
            d -= InFront(d);
            if (d > a) d = a + b * (1f - MathF.Exp(-(d - a) / b));
            D[k] = d;
        }
        void Limit()
        {
            float diag = MathF.Sqrt(du * du + dv * dv);
            for (int pass = 0; pass < 2; pass++)
                for (int n = 0; n < G * G; n++)
                {
                    int k = pass == 0 ? n : G * G - 1 - n, i = k % G, j = k / G, o = pass == 0 ? -1 : 1;
                    float d = D[k];
                    if (i + o >= 0 && i + o < G) d = Math.Min(d, D[k + o] + Slope * du);
                    if (j + o >= 0 && j + o < G)
                    {
                        d = Math.Min(d, D[k + o * G] + Slope * dv);
                        if (i > 0) d = Math.Min(d, D[k + o * G - 1] + Slope * diag);
                        if (i < G - 1) d = Math.Min(d, D[k + o * G + 1] + Slope * diag);
                    }
                    D[k] = d;
                }
        }
        Limit();
        // (its ridges rounded off)
        var t = new float[G * G];
        for (int it = 0; it < 2; it++)
        {
            for (int k = 0; k < G * G; k++)
            {
                int i = k % G, j = k / G, i0 = Math.Max(0, i - 1), i1 = Math.Min(G - 1, i + 1), j0 = Math.Max(0, j - 1), j1 = Math.Min(G - 1, j + 1);
                float m = (D[j * G + i0] + D[j * G + i1] + D[j0 * G + i] + D[j1 * G + i]) * 0.125f + (D[j0 * G + i0] + D[j0 * G + i1] + D[j1 * G + i0] + D[j1 * G + i1]) * 0.0625f + D[k] * 0.25f;
                t[k] = Math.Min(m, Math.Max(0f, was[k] - InFront(was[k])));
            }
            Array.Copy(t, D, D.Length);
        }
    }
    // (96) how far the jaw's sheet stays in front of the game's dent (m; Lift on top). Was 1.5 mm from 6 mm deep, none shallower:
    // where the game dents 3-6 mm our solid sheet lay 1.2 mm over it, and the game's skin (its own depth per pixel) came through it
    // as static, owner: "a staticky texture on the side of it" (worst on the jaw's 60 cm lattice: big flat sheets lying on it).
    // Caves too: their splits' walls then stand higher, and the game's dent showed less at their tips (bench JawCave green 1.2-2.8k
    // with the old rule, 0.6-2.0k with this)
    private static float InFront(float g) => Math.Clamp((g - 0.0015f) * 0.8f, 0f, 0.0035f);
    // How far out our skin goes that way: past where the game's dent ends, however wide that is (it was the size the dent was
    // asked for: the game's went on beyond it and stood out round ours, owner: "a visible outline where the gore is placed").
    private float[] Reaches(int n)
    {
        var to = new float[n];
        int cut = 0;
        for (int i = 0; i < n; i++)
        {
            float az = 6.2831853f * i / n, ca = MathF.Cos(az), sa = MathF.Sin(az), least = EllR(az) * 1.18f;
            float most = Math.Min((Hu * 0.965f - MathF.Abs(cu)) / Math.Max(MathF.Abs(ca), 1e-3f), (Hv * 0.965f - MathF.Abs(cv)) / Math.Max(MathF.Abs(sa), 1e-3f)), last = 0f;
            // (out to the lattice's edge: the game's dent comes in rows and ways, shallow in one and deep again past it; stopped
            // at the first 2 cm without it, the rest of it stood out round ours as a frame)
            float xb = -1f;
            for (float x = 0.004f; x < most; x += 0.003f)
            {
                // (93: the other wound's from a little past the line between on: ours goes on over it to there and is trimmed back
                // to the line (LeaveTheirs), so it ends there in no see-through edge; and the dent going on there isn't ours to reach)
                if (Theirs(cu + ca * hand * x, cv + sa * x, 1f)) { xb = x; break; }
                if (Deep(cu + ca * hand * x, cv + sa * x) > 0.0012f) last = x;
            }
            if (xb > 0f) { to[i] = most; continue; }      // (out to the lattice's end: its see-through edge far past the line)
            if (last > most - 0.015f) cut++;
            to[i] = Math.Min(Math.Max(least, last + 0.020f), most);
        }
        // (the dent goes on past the lattice: looked at again wider, OpenUp)
        CaveCut = cut / (float)n;
        if (CaveCut > 0.06f && MayWiden) Edge = true;
        // (an even line: no less than it must be anywhere)
        var s = new float[n];
        for (int it = 0; it < 3; it++)
        {
            for (int i = 0; i < n; i++) s[i] = Math.Max(to[i], (to[(i + n - 2) % n] + to[(i + n - 1) % n] + to[i] + to[(i + 1) % n] + to[(i + 2) % n]) * 0.2f);
            Array.Copy(s, to, n);
        }
        return to;
    }

    private sealed class Side { public float[] Re; public bool[] Open; public V3[] Ne, Pe; public V4[] We; }

    public (TornHead.Part Stands, TornHead.Part Pit) MakeCave(float seed)
    {
        var m = new TornHead.Part { Bends = true };
        var pit = new TornHead.Part { Bends = true };
        s1 = seed * 41f + 5f;
        // (as Outline: normals off the lattice if his skin wasn't read, and which way round it goes)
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
        cu = cv = 0f;
        Edge = false; Hangs = false;
        Drape();
        Skin(cu, cv, out V3 n0, out _, out _);
        Out = n0;
        At = Dented(cu, cv, n0, out _);
        V3 across = Cross(Up, Out);
        side1 = Unit(Dot(across, across) > 0.02f ? across : E2 - Out * Dot(E2, Out));
        side2 = Cross(Out, side1);
        Mean = MathF.Sqrt(Math.Max(CaveA, 0.005f) * Math.Max(CaveB, 0.005f));
        for (int i = 0; i < Round; i++) rim[i] = EllR(6.2831853f * i / Round);
        Deepest = CaveDeep;
        Thick = R0 * 1.8f;

        // ---------------------------------------------------------------- where it splits
        var rnd = new Random((int)(seed * 77731f) + 9);
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float bad = Math.Clamp(CaveDeep / 0.045f, 0.3f, 1.8f);
        float w0 = Math.Clamp(0.0024f + 0.070f * CaveDeep, 0.0030f, 0.0085f) * (CaveBlunt ? 1.15f : 1f);
        bu = cu + Fr(-0.10f, 0.10f) * CaveA; bv = cv + Fr(-0.10f, 0.10f) * CaveB;
        burst = 0f;
        crk.Clear();
        MainSplit(rnd);
        var mc = crk[0];
        // cracks off its sides, from where his skin is torn open
        int many = 1 + rnd.Next(2) + (bad > 0.9f ? 1 : 0) + (bad > 1.35f && CaveBlunt ? 1 : 0);
        for (int i = 0; i < many && mc.U.Length > 5; i++)
        {
            int j = 2 + rnd.Next(mc.U.Length - 4);
            float du = mc.U[j + 1] - mc.U[j - 1], dv = mc.V[j + 1] - mc.V[j - 1], l = MathF.Sqrt(du * du + dv * dv);
            if (l < 1e-6f || mc.W[j] < 0.003f) continue;
            du /= l; dv /= l;
            float sd = rnd.Next(2) == 0 ? -1f : 1f, px = -dv * sd, py = du * sd, at = mc.W[j] * 0.8f, dir = MathF.Atan2(py, px) + Fr(-0.6f, 0.6f);
            crk.Add(Crack(rnd, mc.U[j] + px * at, mc.V[j] + py * at, dir, EllR(dir) * Fr(0.35f, 0.70f) * (0.7f + 0.3f * Math.Min(bad, 1f)), w0 * Fr(0.7f, 1.05f), 12, 0.32f));
        }
        // and on from its ends, forked
        for (int end = 0; end < 2 && mc.U.Length > 3; end++)
        {
            if (rnd.NextDouble() > 0.40 + 0.30 * Math.Min(bad, 1f)) continue;
            int a = end == 0 ? 2 : mc.U.Length - 3, b = end == 0 ? 0 : mc.U.Length - 1;
            float dir = MathF.Atan2(mc.V[b] - mc.V[a], mc.U[b] - mc.U[a]);
            int forks = rnd.NextDouble() < 0.55 ? 2 : 1;
            for (int k = 0; k < forks; k++)
                crk.Add(Crack(rnd, mc.U[a], mc.V[a], dir + (k == 0 ? 1f : -1f) * Fr(0.30f, 0.70f), SplitLong * Fr(0.14f, 0.28f), w0 * Fr(0.55f, 0.8f), 8, 0.30f));
        }
        // (driven in deep: it splits round where it was struck as well)
        if (bad > 1.25f && rnd.NextDouble() < 0.6)
        {
            const int M = 20;
            float rr = Fr(0.48f, 0.70f), a0 = Fr(0f, 6.2831853f), span = Fr(1.2f, 2.6f);
            var U = new float[M]; var V = new float[M]; var W = new float[M];
            for (int j = 0; j < M; j++)
            {
                float t = j / (M - 1f), a = a0 + span * t, r = EllR(a) * rr * (1f + 0.10f * (Noise(new V3(t * 6f, s1, 2f)) - 0.5f));
                U[j] = bu + MathF.Cos(a) * r; V[j] = bv + MathF.Sin(a) * r;
                W[j] = w0 * 0.6f * MathF.Pow(Math.Max(0f, MathF.Sin(t * 3.1415927f)), 0.6f) + 0.0002f;
            }
            bool ours = true;
            for (int j = 0; j < M && ours; j++) if (CrackTheirs(U[j], V[j])) ours = false;
            if (ours) crk.Add(Boxed(U, V, W));
        }
        CaveCracks = crk.Count;
        snapMost = 0.006f;
        foreach (var w in mc.W) snapMost = Math.Max(snapMost, w * 1.3f + 0.006f);

        // ---------------------------------------------------------------- his skin over the dent, split there
        const int NS = 132, NR = 38;
        const float Lift = 0.0012f;
        var reach = Reaches(NS);
        { float wide = 0f; foreach (float x in reach) wide += x / NS; CaveReach = wide; }
        if (Edge) return (null, null);
        int all = NS * NR;
        var St = new float[all];
        var pu = new float[all]; var pv = new float[all]; var gap0 = new float[all]; var ou = new float[all]; var ov = new float[all];
        var ok = new bool[all];
        var P = new V3[all]; var Nn = new V3[all]; var Sh = new V3[all]; var Hh = new float[all]; var Ed = new float[all]; var Skm = new V3[all]; var Wt = new V4[all]; var Gd = new float[all];
        Parallel.For(0, NS, i =>
        {
            float az = 6.2831853f * i / NS, ca = MathF.Cos(az), sa = MathF.Sin(az), Rs = reach[i];
            for (int r = 0; r < NR; r++)
            {
                int q = i * NR + r;
                float f = MathF.Pow(1f - r / (NR - 1f), 1.1f), u = cu + ca * hand * Rs * f, v = cv + sa * Rs * f;
                if (MathF.Abs(u) > Hu * 0.985f || MathF.Abs(v) > Hv * 0.985f) continue;
                float g = gap0[q] = Gap(u, v);
                ou[q] = u; ov[q] = v;
                if (g > 0f) Snap(ref u, ref v);
                Cell(u, v, out int c, out float fx, out float fy);
                if (Seen > 0.35f && Mix(this.F, c, fx, fy) > 0.5f) continue;      // (none of his head's skin there: over the crown)
                ok[q] = true;
                pu[q] = u; pv[q] = v;
                V3 s = Skin(u, v, out V3 ns, out V4 w, out _), p = Dented(u, v, ns, out V3 nd);
                P[q] = p + nd * Lift; Nn[q] = nd;
                // (93: in the band the jaw's sheet also covers: behind it. 96: all of that band: the jaw's sheet goes on to 1.35x its
                // own distance (LeaveTheirs), this tested only up to the line, so in the rest of the band both lay at one depth and
                // flickered pixel by pixel, owner: "a staticky texture on the side of it")
                if (Others.Count > 0 && !MineWins && TheirsBy(u, v, 0.70f, 1.06f, 1f) > 0f) P[q] = P[q] - nd * 0.0009f;
                Sh[q] = s + ns * Lift - P[q];                // (before it opens: where his skin was)
                Hh[q] = Math.Max(0f, (1f - f) * Rs);      // (from the outside in: there it goes under his own)
                Ed[q] = Math.Max(0f, -Gap(u, v));
                Skm[q] = MapAt(u, v); Wt[q] = w;
                St[q] = Math.Clamp((1f / Math.Max(Dot(nd, ns), 0.25f) - 1.10f) / 0.75f, 0f, 1f);      // (how far his skin is stretched there: it tears)
                // (92: how deep the game draws its dent here, m x 0.01 + 1e-6 in "soft" (what.z < 0.001 stays a sheet): where it is
                // shallow the sheet shows him as the game drew him but for our blood, tears and bruise: no outline round caving)
                Gd[q] = GameD != null ? 1e-6f + 0.01f * Math.Clamp(Mix(GameD, c, fx, fy) - Mix(L, c, fx, fy), 0f, 0.098f) : 0f;
            }
        });
        var id = new int[all];
        var qOfV = new List<int>();
        int v0 = m.P.Count;
        for (int q = 0; q < all; q++)
        {
            id[q] = -1;
            if (!ok[q]) continue;
            m.Bend = Wt[q];
            int v1 = id[q] = m.Add(P[q], 0.4f * St[q], Ed[q], Gd[q], 1f);
            qOfV.Add(q);
            m.N[v1] = Nn[q]; m.Shut[v1] = Sh[q]; m.H[v1] = Hh[q]; m.Sk[v1] = Skm[q];
        }
        void SkinTri(int a, int b, int c)
        {
            if (id[a] < 0 || id[b] < 0 || id[c] < 0) return;
            float ga = gap0[a], gb = gap0[b], gc = gap0[c];
            if (ga > 0f && gb > 0f && gc > 0f) return;
            if (ga > -0.004f || gb > -0.004f || gc > -0.004f)
            {
                // (across a split: its middle, or the middle of a side, lies in it)
                const float Not = 0.00015f;
                if (Gap((pu[a] + pu[b] + pu[c]) / 3f, (pv[a] + pv[b] + pv[c]) / 3f) > Not || Gap((pu[a] + pu[b]) * 0.5f, (pv[a] + pv[b]) * 0.5f) > Not
                    || Gap((pu[b] + pu[c]) * 0.5f, (pv[b] + pv[c]) * 0.5f) > Not || Gap((pu[c] + pu[a]) * 0.5f, (pv[c] + pv[a]) * 0.5f) > Not) return;
                if (Cross(P[b] - P[a], P[c] - P[a]).magnitude < 1e-9f) return;
                // (pulled onto the edge so far that it turned over or became a sliver: a spike)
                float was = (ou[b] - ou[a]) * (ov[c] - ov[a]) - (ov[b] - ov[a]) * (ou[c] - ou[a]), now = (pu[b] - pu[a]) * (pv[c] - pv[a]) - (pv[b] - pv[a]) * (pu[c] - pu[a]);
                if (now * was <= 0f || MathF.Abs(now) < 0.3f * MathF.Abs(was)) return;
                float lab = (pu[b] - pu[a]) * (pu[b] - pu[a]) + (pv[b] - pv[a]) * (pv[b] - pv[a]), lbc = (pu[c] - pu[b]) * (pu[c] - pu[b]) + (pv[c] - pv[b]) * (pv[c] - pv[b]), lca = (pu[a] - pu[c]) * (pu[a] - pu[c]) + (pv[a] - pv[c]) * (pv[a] - pv[c]);
                if (MathF.Abs(now) < 0.12f * Math.Max(lab, Math.Max(lbc, lca))) return;
            }
            m.T.Add(id[a]); m.T.Add(id[b]); m.T.Add(id[c]);
        }
        int sheetT0 = m.T.Count;
        for (int i = 0; i < NS; i++)
        {
            int i1 = (i + 1) % NS;
            for (int r = 0; r + 1 < NR; r++) { int a = i * NR + r, b = i1 * NR + r, c = i * NR + r + 1, d = i1 * NR + r + 1; SkinTri(a, b, c); SkinTri(b, d, c); }
        }
        m.FromOuterEdge(sheetT0, m.T.Count, 0.003f);
        LeaveTheirs(m, sheetT0, v => (pu[qOfV[v - v0]], pv[qOfV[v - v0]]));

        // ---------------------------------------------------------------- in the splits
        float f0 = Math.Clamp(0.011f + 0.9f * w0 + 0.20f * CaveDeep, 0.013f, 0.030f);
        float fMain = Math.Clamp(0.016f + 0.80f * CaveDeep, 0.018f, 0.095f);      // (was at most 4 cm: deep ones go most of the way through)
        Floor = Math.Max(f0 * 1.1f, fMain);
        bool brainy = CaveDeep >= 0.032f;                    // (93: deep enough that his brain is pushed up into the split)
        var brainAt = new List<(V3 P, V3 N, V3 Run, V4 W, float R)>();
        var edgeSpots = new List<(V3 P, V4 W, V3 Floor)>();
        var lids = new List<(float U, float V, float Re)[]>();
        var strandAt = new List<(V3 A, V3 B, V3 Mid, V4 W, V3 Run)>();
        var shardAt = new List<(float U, float V, float Px, float Py, float Re, V3 Ne, V4 W, V3 Run)>();
        var flapAt = new List<(List<(float U, float V, float Du, float Dv, float W, float G)> Cs, Side E, float Sd, V3[] Mid)>();
        // each split: along it every 1.5 mm, its edge on both sides
        for (int ci = 0; ci < crk.Count; ci++)
        {
            var (U, V, W, _, _, _, _) = crk[ci];
            bool main = ci == 0;
            int rows = main ? MainRows : WallRows, open = main ? MainOpen : OpenRows;
            var cs = new List<(float U, float V, float Du, float Dv, float W, float G)>();
            for (int j = 0; j + 1 < U.Length; j++)
            {
                float du = U[j + 1] - U[j], dv = V[j + 1] - V[j], l = MathF.Sqrt(du * du + dv * dv);
                if (l < 1e-6f) continue;
                float g0 = main ? mainG[j] : W[j], g1 = main ? mainG[j + 1] : W[j + 1];
                int n = Math.Max(1, (int)MathF.Ceiling(l / 0.0015f));
                for (int s = 0; s < n; s++) { float t = s / (float)n; cs.Add((U[j] + du * t, V[j] + dv * t, du / l, dv / l, W[j] + (W[j + 1] - W[j]) * t, g0 + (g1 - g0) * t)); }
                if (j + 2 == U.Length) cs.Add((U[j + 1], V[j + 1], du / l, dv / l, W[j + 1], g1));
            }
            int nS = cs.Count;
            if (nS < 3) continue;
            float wTop = 0f, gTop = 0f;
            foreach (var c in cs) { wTop = Math.Max(wTop, c.W); gTop = Math.Max(gTop, c.G); }
            var sides = new Side[2];
            var mid = new V3[nS]; var run = new V3[nS]; var fh = new float[nS];
            for (int j = 0; j < nS; j++)
            {
                var (u1, v1, du, dv, w, g) = cs[j];
                mid[j] = Drawn(u1, v1, out _);
                run[j] = Unit(Drawn(u1 + du * 0.0015f, v1 + dv * 0.0015f, out _) - Drawn(u1 - du * 0.0015f, v1 - dv * 0.0015f, out _));
                float wob = 0.8f + 0.4f * Noise(new V3((u1 + U0) * 90f, (v1 + V0) * 90f, s1 + 3f));
                // (main: a wedge, shallow at its tips: they have no wall across, and deep the game's own gore showed there)
                fh[j] = main ? Math.Max(0.010f, fMain * (0.12f + 0.88f * MathF.Sqrt(Math.Min(1f, g / Math.Max(gTop, 1e-4f))))) * wob
                             : Math.Max(0.010f, f0 * (0.55f + 0.45f * Math.Min(1f, w / Math.Max(wTop, 1e-4f))) * wob);
                if (main) fh[j] = Math.Min(fh[j], Math.Max(0.018f, 0.66f * Thick - Deep(u1, v1)));      // (never out of the other side of his head)
            }
            for (int si = 0; si < 2; si++)
            {
                float sd = si == 0 ? -1f : 1f;
                var e = sides[si] = new Side { Re = new float[nS], Open = new bool[nS], Ne = new V3[nS], Pe = new V3[nS], We = new V4[nS] };
                Parallel.For(0, nS, j =>
                {
                    var (u1, v1, du, dv, w, _) = cs[j];
                    // (its own edge, whatever other splits there are: where one goes on from it, its edge is open)
                    float px = -dv * sd, py = du * sd, lo = 0f, hi = w * 1.25f + 0.006f;
                    if (Gap(u1, v1, ci) <= 0f) lo = hi = 0.0001f;                   // (pinched shut there)
                    else for (int it = 0; it < 14; it++) { float h = (lo + hi) * 0.5f; if (Gap(u1 + px * h, v1 + py * h, ci) > 0f) lo = h; else hi = h; }
                    float re = e.Re[j] = Math.Max((lo + hi) * 0.5f, 0.0001f);
                    if (Gap(u1 + px * (re + 0.0009f), v1 + py * (re + 0.0009f)) > 0f) e.Open[j] = true;
                    float ue = u1 + px * re, ve = v1 + py * re;
                    Skin(ue, ve, out V3 ns, out e.We[j], out _);
                    e.Pe[j] = Dented(ue, ve, ns, out e.Ne[j]);
                });
                // its wall
                var ids = new int[nS * rows];
                var pos = new V3[nS * rows];
                for (int j = 0; j < nS; j++)
                {
                    var (u1, v1, du, dv, _, g) = cs[j];
                    float px = -dv * sd, py = du * sd, re = e.Re[j];
                    float jag = Noise(new V3((u1 + U0) * 55f, (v1 + V0) * 55f, s1 + 9f + sd));
                    // (the bone bared beside the split up his face: torn tissue left on it in patches, and uneven)
                    bool tissue = main && Noise(new V3((u1 + U0) * 70f, (v1 + V0) * 70f, s1 + 51f + sd)) > 0.60f;
                    float bump = 0.0012f * (Noise(new V3((u1 + U0) * 160f, (v1 + V0) * 160f, s1 + 61f + sd)) - 0.5f);
                    float over = main ? Math.Min(0.006f, g * 0.5f) * (0.2f + 0.8f * jag) : re * Math.Min(0.30f, 0.06f + 0.28f * jag);      // (his skull's edge sticks out, jagged)
                    // (93: and broken in steps along the split, each piece of it pushed in its own way: an even band read as a ribbon)
                    // (94: the pieces had square corners and their sides went straight down the wall: rectangles (owner). Now each break
                    //  ramps over its last 3-4 mm, and runs slanting down through the wall: Broken(r))
                    float Broken(int rr)
                    {
                        float x = (u1 + U0) * 95f + 3f * jag + 0.22f * rr, y = (v1 + V0) * 95f + 0.15f * rr * (sd > 0f ? 1f : -1f);
                        float ix = MathF.Floor(x), iy = MathF.Floor(y), fx = Step01(0.55f, 1f, x - ix), fy = Step01(0.55f, 1f, y - iy);
                        float a0 = Noise(new V3(ix, iy, s1 + 71f + sd)), a1 = Noise(new V3(ix + 1f, iy, s1 + 71f + sd));
                        float b0 = Noise(new V3(ix, iy + 1f, s1 + 71f + sd)), b1 = Noise(new V3(ix + 1f, iy + 1f, s1 + 71f + sd));
                        float a = a0 + (a1 - a0) * fx, b = b0 + (b1 - b0) * fx;
                        return a + (b - a) * fy;
                    }
                    float step = main ? Broken(4) : 0.5f;
                    if (main) over *= 0.35f + 1.3f * step;
                    float lastD = -1f;
                    for (int r = 0; r < rows; r++)
                    {
                        float d, inset, kind, layer;
                        if (main)
                        {
                            (d, inset, kind, layer) = MainRow(r, re, g, over, fh[j]);
                            if (r == 4 || r == 5) { d += bump; if (tissue) { kind = 1f; layer = 3f; } }
                            float sunk = 0.0045f * (Broken(r) - 0.35f) + 0.0015f * (jag - 0.5f);
                            if (r >= 4 && r <= 8) d = Math.Max(0.0015f, d + sunk * (r == 8 ? 0.5f : 1f));
                            // (94: every row at one depth made the layers straight lines along the split: they wander now, never
                            //  crossing the row next to them; the scalp's layers into each other a little too)
                            if (r >= 1 && r <= 3) { d += 0.0006f * (Noise(new V3((u1 + U0) * 150f, (v1 + V0) * 150f, s1 + 13f * r + sd)) - 0.5f); layer += 0.36f * (Noise(new V3((u1 + U0) * 210f, (v1 + V0) * 210f, s1 + 7f * r + sd)) - 0.5f); }
                            if (r >= 9) d += Math.Min(0.004f, 0.12f * fh[j]) * (Noise(new V3((u1 + U0) * 80f, (v1 + V0) * 80f, s1 + 5f + sd)) - 0.5f);
                            if (r >= 7) d = Math.Max(d, lastD + 0.0006f);      // (never folding back over the row above)
                            lastD = d;
                            // (93: deep, what is under his skull is his brain, mashed: owner, "the caving gore isn't realistic enough yet")
                            if (r >= 9 && brainy && fh[j] > 0.022f) layer = r == 9 ? 8.0f : 8.3f;
                        }
                        else
                        {
                            var (d0, in0, k0, l0) = wallRows[r];
                            d = d0 < 0f && r >= 6 ? -d0 * fh[j] : d0;
                            inset = in0 < 0f ? -in0 * over : in0 > 1f ? (in0 - 1f) * re : in0;
                            kind = k0; layer = l0;
                        }
                        inset = Math.Min(inset, re);
                        float u = u1 + px * (re - inset), v = v1 + py * (re - inset);
                        V3 p = Drawn(u, v, out _) - e.Ne[j] * d;
                        pos[j * rows + r] = p;
                        pit.Bend = e.We[j];
                        int q = ids[j * rows + r] = pit.Add(p, kind, layer + (r == rows - 1 ? 0.4f * (Noise(p * 300f) - 0.5f) : 0f), 0f, 1f);
                        pit.Shut[q] = run[j]; pit.H[q] = Math.Max(0f, d);
                    }
                }
                for (int j = 0; j < nS; j++)
                {
                    V3 inward = Unit(mid[j] - e.Pe[j] + e.Ne[j] * 0.0008f);
                    for (int r = 0; r < rows; r++)
                    {
                        V3 a = pos[Math.Min(j + 1, nS - 1) * rows + r] - pos[Math.Max(j - 1, 0) * rows + r], b = pos[j * rows + Math.Min(r + 1, rows - 1)] - pos[j * rows + Math.Max(r - 1, 0)];
                        V3 nn = Unit(Cross(a, b));
                        if (Dot(nn, nn) < 0.5f || Dot(nn, inward) < 0f) nn = Dot(nn, nn) < 0.5f ? inward : nn * -1f;
                        pit.N[ids[j * rows + r]] = Unit(nn + inward * 0.9f);      // (smoother than its facets: no glassy glints)
                    }
                }
                for (int j = 0; j + 1 < nS; j++)
                    for (int r = 0; r + 1 < rows; r++)
                    {
                        if (r < open && (e.Open[j] || e.Open[j + 1])) continue;
                        int a = ids[j * rows + r], b = ids[(j + 1) * rows + r], c = ids[j * rows + r + 1], d = ids[(j + 1) * rows + r + 1];
                        pit.T.Add(a); pit.T.Add(b); pit.T.Add(c); pit.T.Add(b); pit.T.Add(d); pit.T.Add(c);
                    }
                for (int j = 0; j < nS; j += 3)
                    if (!e.Open[j]) edgeSpots.Add((e.Pe[j] + e.Ne[j] * 0.0004f, e.We[j], mid[j] - e.Ne[j] * fh[j] * 0.9f));
                if (main) flapAt.Add((cs, e, sd, mid));
            }
            // a lid over it, 3 mm wider than it is on each side, on to 3 mm past its ends
            var lid = new (float U, float V, float Re)[nS + 2];
            for (int j = 0; j < nS; j++) lid[j + 1] = (cs[j].U, cs[j].V, Math.Max(sides[0].Re[j], sides[1].Re[j]));
            lid[0] = (cs[0].U - cs[0].Du * 0.003f, cs[0].V - cs[0].Dv * 0.003f, 0f);
            lid[nS + 1] = (cs[nS - 1].U + cs[nS - 1].Du * 0.003f, cs[nS - 1].V + cs[nS - 1].Dv * 0.003f, 0f);
            lids.Add(lid);
            // (a strand left across it, here and there: in the split up his face, across the bone's gap)
            for (int j = nS / 5; j < nS * 4 / 5; j += Math.Max(1, nS / (main ? 5 : 3)))
            {
                if (sides[0].Open[j] || sides[1].Open[j] || rnd.NextDouble() > (main ? 0.35 : 0.40)) continue;
                if (main)
                {
                    var (u1, v1, du, dv, _, g) = cs[j];
                    if (g < 0.003f) continue;
                    float px = -dv, py = du, ka = g * Fr(0.75f, 0.95f), kb = g * Fr(0.75f, 0.95f);
                    V3 a = Drawn(u1 - px * ka, v1 - py * ka, out _) - sides[0].Ne[j] * Fr(0.007f, 0.010f);
                    V3 b = Drawn(u1 + px * kb, v1 + py * kb, out _) - sides[1].Ne[j] * Fr(0.007f, 0.010f);
                    strandAt.Add((a, b, mid[j] - sides[0].Ne[j] * Fr(0.012f, 0.020f), sides[0].We[j], run[j]));
                    continue;
                }
                if (sides[0].Re[j] < 0.0026f || sides[1].Re[j] < 0.0026f) continue;
                V3 a2 = sides[0].Pe[j] - sides[0].Ne[j] * Fr(0.002f, 0.0045f), b2 = sides[1].Pe[j] - sides[1].Ne[j] * Fr(0.002f, 0.0045f);
                strandAt.Add((a2, b2, mid[j] - sides[0].Ne[j] * Fr(0.0045f, 0.008f), sides[0].We[j], run[j]));
            }
            // (93: his brain, mashed, pushed up between the broken edges of his skull)
            if (main && brainy)
                for (int j = nS / 8; j < nS * 7 / 8; j += Math.Max(2, nS / 9))
                {
                    float g = cs[j].G;
                    if (g < 0.004f || sides[0].Open[j] || sides[1].Open[j] || fh[j] < 0.024f || rnd.NextDouble() > 0.8) continue;
                    var ne = Unit(sides[0].Ne[j] + sides[1].Ne[j]);
                    float r = Math.Min(g * Fr(0.75f, 1.15f), 0.012f), top = Fr(0.0080f, 0.0115f);
                    brainAt.Add((mid[j] - ne * (top + r * 0.65f), ne, run[j], sides[0].We[j], r));
                }
            // (and pieces of his skull pushed in at its broken edge)
            // (93: more of them, and wider: a skull caved in by blows breaks into plates, driven in at its edge, many of them)
            if (main)
                for (int q = 0; q < 3 + (int)(5f * Math.Min(bad, 1.4f)); q++)
                {
                    if (rnd.NextDouble() > (q < 2 ? 0.55 + 0.35 * Math.Min(bad, 1f) : 0.45 * Math.Min(bad, 1.2f))) continue;
                    int j = (int)(nS * Fr(0.20f, 0.80f)), si = rnd.Next(2);
                    var e = sides[si];
                    float g = cs[j].G;
                    if (e.Open[j] || g < 0.003f) continue;
                    float sd = si == 0 ? -1f : 1f;
                    shardAt.Add((cs[j].U, cs[j].V, -cs[j].Dv * sd, cs[j].Du * sd, g, e.Ne[j], e.We[j], run[j]));
                }
        }

        // how much light gets in there (as for a hole torn open): the map of heights, from the walls and his skin
        half = 0.02f;
        for (int i = 0; i < NS; i++) { int q = i * NR; if (!ok[q]) continue; Lay(P[q], out float a, out float b); half = Math.Max(half, Math.Max(MathF.Abs(a), MathF.Abs(b))); }
        half += 0.012f;
        high = new float[Hn * Hn];
        Array.Fill(high, 99f);
        Onto(pit, 0, pit.T.Count);
        Onto(m, 0, m.T.Count);
        {
            var his = new float[Hn * Hn];
            Array.Fill(his, 99f);
            for (int j = 0; j + 1 < G; j++)
                for (int i = 0; i + 1 < G; i++)
                {
                    int a = j * G + i;
                    if (Dot(In[a], Out) > -0.1f) continue;
                    V3 p = S[a] + In[a] * D[a], q = S[a + 1] + In[a + 1] * D[a + 1], r = S[a + G] + In[a + G] * D[a + G], s = S[a + G + 1] + In[a + G + 1] * D[a + G + 1];
                    Into(his, p, q, r); Into(his, q, s, r);
                }
            for (int c = 0; c < high.Length; c++) if (high[c] > 90f) high[c] = his[c];
        }

        // strands, and pieces of skull
        foreach (var (a, b, mid, w, run) in strandAt)
        {
            int from = pit.P.Count;
            var path = new V3[7];
            for (int q = 0; q < 7; q++) { float t = q / 6f; path[q] = a + (b - a) * t + (mid - (a + b) * 0.5f) * (4f * t * (1f - t)); }
            Rope(pit, path, Fr(0.0005f, 0.0009f), false, s1 + from * 0.01f, 1f, new[] { w, w, w, w, w, w, w }, 0.9f);
            Tag(pit, from, 5f, run, 0.004f);
        }
        foreach (var (u1, v1, px, py, re, ne, w, run) in shardAt)
        {
            int from = pit.P.Count;
            float into = Fr(0.35f, 0.85f), sink = Fr(0.8f, 1.5f);
            // (along the split a little, as a plate lies: not straight across it)
            float ax = Fr(-0.5f, 0.5f), ux = px + ax * py, uy = py - ax * px, ul = MathF.Sqrt(ux * ux + uy * uy);
            ux /= ul; uy /= ul;
            // (94: straight bars with square sides read as rectangles (owner): bent along their length, uneven in width, the edges
            //  rounder, broken at both ends)
            float d1 = Fr(0.0075f, 0.0095f) * sink, d2 = Fr(0.011f, 0.018f) * sink, bow = Fr(-0.0015f, 0.0015f);
            var path = new V3[5];
            for (int q = 0; q < 5; q++)
            {
                float t = q / 4f;
                float su = q == 0 ? u1 + px * (re + 0.0030f) : u1 + ux * (re * (1f - into * t)), sv = q == 0 ? v1 + py * (re + 0.0030f) : v1 + uy * (re * (1f - into * t));
                float dd = t <= 0.5f ? 0.0062f + (d1 - 0.0062f) * (t / 0.5f) : d1 + (d2 - d1) * ((t - 0.5f) / 0.5f);
                path[q] = Drawn(su, sv, out _) - ne * (dd + bow * 4f * t * (1f - t));
            }
            Bar(pit, path, new[] { ne, ne, ne, ne, ne }, 0.0017f, Fr(0.0038f, 0.0075f), true, true, rnd, s1 + from * 0.01f, new[] { w, w, w, w, w }, 0.12f, 0.75f);
            Tag(pit, from, -1f, run, 0.008f);
        }
        foreach (var (bp, bn, brun, bw, br) in brainAt) Pulp(pit, bp, bn, brun, br * Fr(1.3f, 1.9f), br, br * Fr(0.55f, 0.75f), bw, s1 + pit.P.Count * 0.013f);
        CaveBrain = brainAt.Count;
        Shade(pit, m);

        // ---------------------------------------------------------------- his skin peeled back off the split, both sides
        CaveFlaps = 0;
        {
            foreach (var (cs, e, sd, mid) in flapAt) CaveFlaps += Flap(m, cs, e, sd, mid, rnd);
        }

        // ---------------------------------------------------------------- the lids: over all the game draws in the splits
        foreach (var l in lids)
        {
            var sl = new int[l.Length * 3];
            for (int j = 0; j < l.Length; j++)
            {
                int j0 = Math.Max(0, j - 1), j1 = Math.Min(l.Length - 1, j + 1);
                float du = l[j1].U - l[j0].U, dv = l[j1].V - l[j0].V, len = Math.Max(MathF.Sqrt(du * du + dv * dv), 1e-6f), px = -dv / len, py = du / len, w = l[j].Re + 0.003f;
                sl[j * 3] = LidPoint(pit, l[j].U - px * w, l[j].V - py * w);
                sl[j * 3 + 1] = LidPoint(pit, l[j].U, l[j].V);
                sl[j * 3 + 2] = LidPoint(pit, l[j].U + px * w, l[j].V + py * w);
            }
            for (int j = 0; j + 1 < l.Length; j++)
                for (int s = 0; s < 2; s++)
                {
                    int a = sl[j * 3 + s], b = sl[j * 3 + s + 1], c = sl[(j + 1) * 3 + s], d = sl[(j + 1) * 3 + s + 1];
                    V3 o = pit.N[b];
                    TriOut(pit, a, b, c, o); TriOut(pit, b, d, c, o);
                }
        }

        // ---- for blood: places on its edges (it drips from there, and stands in it up to the lowest) and its floor
        if (edgeSpots.Count > 0)
            for (int i = 0; i < 16; i++)
            {
                var (p, w, fl) = edgeSpots[(int)((i + 0.5f) * edgeSpots.Count / 16f) % edgeSpots.Count];
                EdgeAt.Add(p); EdgeW.Add(w); FloorAt.Add(fl);
                if (i % 2 == 0) m.Tips.Add(p);
            }
        if (m.Tips.Count == 0) m.Tips.Add(At);
        TornHead.Finish(m);
        TornHead.Finish(pit);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null;
        return (m, pit);
    }

    // (93) a lump of his brain, mashed, pushed up out of the split: torn, not round; drawn as the pit's layer 8 (CarlFlowFlesh: folds, blood in the grooves)
    public int CaveBrain;
    private void Pulp(TornHead.Part pit, V3 p, V3 n, V3 run, float a, float b, float c, V4 w, float sd)
    {
        const int Sides = 12, Rings = 9;
        V3 x = run - n * Dot(run, n);
        if (Dot(x, x) < 1e-8f) x = Cross(n, Math.Abs(n.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f));
        x = Unit(x);
        V3 y = Unit(Cross(n, x)), z = Cross(x, y);
        int start = pit.P.Count;
        pit.Bend = w;
        var ring = new int[Sides * Rings];
        for (int i = 0; i < Sides; i++)
            for (int k = 0; k < Rings; k++)
            {
                float f = -6.2831853f * i / Sides, t = 3.1415927f * k / (Rings - 1), st = MathF.Sin(t);
                var d = new V3(MathF.Cos(t), st * MathF.Cos(f), st * MathF.Sin(f));
                float r = 0.70f + 0.60f * Noise(d * 1.9f + new V3(sd, 0f, 0f)) + 0.45f * (Noise(d * 4.1f + new V3(0f, sd, 0f)) - 0.5f);
                ring[i * Rings + k] = pit.Add(p + x * (d.x * a * r) + y * (d.y * b * r) + z * (d.z * c * r), 1f, 8.0f, 0f, 1f);
            }
        TornHead.Sheet(pit, ring, Sides, Rings, null, true);
        OneNormal(pit, ring, 0, Rings); OneNormal(pit, ring, Rings - 1, Rings);
        Tag(pit, start, 8.0f, x, 0.012f);
    }

    // One side of the split up his face: his skin from the tear to where it still holds, peeled back in tongues (torn apart
    // between them, and where a crack runs off the split), each its own way: lying back on his face over a rounded lip (raw
    // side out), lifted off it, or standing out; twisted, its end curled up, rounded where it tore. Skin on one side, raw on
    // the other (CarlFlowTorn kinds 0 and 1), its torn edge between; laid on his skin where it would go into it. Its end
    // swings (uv2.x) as his head moves (FlowCore.Torn.cs StepRim): it flops; it opens out of where it was (tangent: Shut).
    // Returns how many rows of it were made.
    private int Flap(TornHead.Part m, List<(float U, float V, float Du, float Dv, float W, float G)> cs, Side e, float sd, V3[] mid, Random rnd)
    {
        const int K = 11, KL = 6, Step = 2;                  // (6 steps of it round the lip; a row every 3 mm along the split)
        const float Lift = 0.0012f, Pi = 3.1415927f;
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        int nS = cs.Count, made = 0;
        var top = new int[nS * (K + 1)]; var bot = new int[nS * (K + 1)];
        var fold = new V3[nS * (K + 1)];
        var endWay = new V3[nS];
        var on = new bool[nS];
        void Row(int j, float s, float th0, float twist, float curl, float kx, float loose0)
        {
            var (u1, v1, du, dv, _, g) = cs[j];
            float re = e.Re[j];
            float px = -dv * sd, py = du * sd;
            float a1 = Noise(new V3((u1 + U0) * 38f, (v1 + V0) * 38f, s1 + 21f + sd)), a3 = Noise(new V3((u1 + U0) * 260f, (v1 + V0) * 260f, s1 + 41f + sd));
            float prof = 0.30f + 0.70f * MathF.Sqrt(Math.Max(0f, 1f - (2f * s - 1f) * (2f * s - 1f)));      // (rounded where it tore off)
            float X = Math.Min((re - 0.4f * g) * kx, 0.027f) * prof + 0.0024f * (a3 - 0.5f);
            if (X < 0.003f) return;
            float th = th0 + twist * (s - 0.5f) + 0.15f * (a1 - 0.5f), cu2 = curl * (0.7f + 0.6f * a1), T0 = 0.0050f * (0.85f + 0.3f * a3);      // (93: his scalp is 5 mm with what is under it: 3.2 looked like shards)
            float lip = Math.Min(0.15f * X + 0.0018f, 0.5f * X);
            // (how far its end swings: not so far that it stretches)
            float loose = Math.Min(1.0f, X / 0.03f) * loose0;
            V3 n = e.Ne[j], toMid = mid[j] - e.Pe[j], dIn = toMid - n * Dot(toMid, n);
            if (Dot(dIn, dIn) < 1e-10f) return;
            dIn = Unit(dIn);
            V3 p = e.Pe[j] + n * Lift;
            float phiWas = 0f, xWas = 0f;
            m.Bend = e.We[j];
            for (int k = 0; k <= K; k++)
            {
                float x = k <= KL ? lip * k / KL : lip + (X - lip) * (k - KL) / (float)(K - KL);
                float phi = th * Math.Min(1f, x / lip) + cu2 * (x / X) * (x / X);
                if (k > 0)
                {
                    float pm = (phi + phiWas) * 0.5f;
                    p += (dIn * MathF.Cos(pm) + n * MathF.Sin(pm)) * (x - xWas);
                    // (laid back over his skin: it rests on that, never in it)
                    float outw = -Dot(p - e.Pe[j], dIn);
                    if (outw > 0.001f)
                    {
                        float uo = u1 + px * (re + outw), vo = v1 + py * (re + outw);
                        Skin(uo, vo, out V3 nso, out _, out _);
                        V3 under = Dented(uo, vo, nso, out V3 nu) + nu * (Lift + 0.0012f);
                        float h = Dot(p - under, nu);
                        if (h < 0f) p -= nu * h;
                    }
                }
                phiWas = phi; xWas = x;
                V3 nf = Unit(dIn * -MathF.Sin(phi) + n * MathF.Cos(phi));
                float T = T0 * (1f - 0.35f * x / X), soft = loose * MathF.Pow(x / X, 1.4f);
                // (where it was before it tore: over the split, on his skin as it was)
                float uc = u1 + px * (re - x), vc = v1 + py * (re - x);
                V3 sk = Skin(uc, vc, out V3 nsc, out _, out _);
                int a = top[j * (K + 1) + k] = m.Add(p, 0f, Math.Max(0f, X - x), soft, 1f);
                m.N[a] = nf; m.Shut[a] = sk + nsc * Lift - p; m.H[a] = 0.05f; m.Sk[a] = MapAt(uc, vc);
                V3 pb = p - nf * T;
                int b = bot[j * (K + 1) + k] = m.Add(pb, 6f, Math.Max(0f, X - x), soft, 0.85f);      // (93: its underside fat and blood, as a peeled flap's: kind 1 drew it as glossy red glass)
                m.N[b] = nf * -1f; m.Shut[b] = sk - nsc * T - pb; m.H[b] = 0.05f;
                fold[j * (K + 1) + k] = nf;
                if (k == K) endWay[j] = Unit(dIn * MathF.Cos(phi) + n * MathF.Sin(phi));
            }
            on[j] = true;
            made++;
            if (made % 5 == 2) m.Tips.Add(m.P[bot[j * (K + 1) + K]]);
        }
        // where his skin came off far enough to make one; there, tongues of it with gaps between
        var can = new bool[nS];
        for (int j = 0; j < nS; j += Step) can[j] = !e.Open[j] && e.Re[j] - 0.4f * cs[j].G > 0.005f;
        int at = 0;
        while (at < nS)
        {
            if (!can[at]) { at += Step; continue; }
            int want = Math.Max(3, (int)(Fr(0.012f, 0.032f) / (0.0015f * Step))), count = 0, to = at;
            while (to < nS && can[to] && count < want) { to += Step; count++; }
            if (count >= 2 && rnd.NextDouble() < 0.62)          // (93: not all of it: rows of tongues on both sides read as leaves on a stem)
            {
                double way = rnd.NextDouble();
                // (lying back on his face, or lifted off it. 93: no more standing out: those read as shards of glass sticking up)
                float th0 = way < 0.55 ? Pi + Fr(0.30f, 0.80f) : Pi - Fr(0.20f, 0.60f);
                float loose0 = way < 0.55 ? 0.5f : 0.85f;
                float twist = Fr(-0.55f, 0.55f), curl = -Fr(0.20f, 0.70f), kx = Fr(0.60f, 1.0f);
                for (int i = 0; i < count; i++) Row(at + i * Step, (i + 0.5f) / count, th0, twist, curl, kx, loose0);
            }
            at = to + Step * Math.Max(1, (int)(Fr(0.005f, 0.014f) / (0.0015f * Step)));
        }        int Copy(int v, float kind, V3 nn) { int c = m.Add(m.P[v], kind, 0f, m.Uv2[v].x, 0.8f); m.W[c] = m.W[v]; m.N[c] = nn; m.Shut[c] = m.Shut[v]; m.H[c] = 0.05f; return c; }
        for (int j = 0; j < nS; j += Step)
        {
            if (!on[j]) continue;
            int j2 = j + Step;
            bool next = j2 < nS && on[j2], prev = j - Step >= 0 && on[j - Step];
            if (next)
            {
                for (int k = 0; k < K; k++)
                {
                    int i0 = j * (K + 1) + k, i1 = j2 * (K + 1) + k;
                    V3 o = fold[i0] + fold[i1];
                    TriOut(m, top[i0], top[i1], top[i0 + 1], o); TriOut(m, top[i1], top[i1 + 1], top[i0 + 1], o);
                    TriOut(m, bot[i0], bot[i1], bot[i0 + 1], o * -1f); TriOut(m, bot[i1], bot[i1 + 1], bot[i0 + 1], o * -1f);
                }
                // its torn edge
                V3 w = endWay[j] + endWay[j2];
                int a = Copy(top[j * (K + 1) + K], 1f, endWay[j]), b = Copy(top[j2 * (K + 1) + K], 1f, endWay[j2]), c = Copy(bot[j * (K + 1) + K], 1f, endWay[j]), d = Copy(bot[j2 * (K + 1) + K], 1f, endWay[j2]);
                TriOut(m, a, b, c, w); TriOut(m, b, d, c, w);
            }
            // where a piece of it ends: torn across
            if (!next || !prev)
            {
                V3 along = Unit(m.P[top[Math.Min(j + 1, nS - 1) * (K + 1)]] - m.P[top[j * (K + 1)]]);
                V3 side = Unit((mid[Math.Min(j + 1, nS - 1)] - mid[Math.Max(j - 1, 0)]) * (next ? -1f : 1f));
                if (Dot(side, side) < 0.5f) side = along;
                for (int k = 0; k < K; k++)
                {
                    int i0 = j * (K + 1) + k;
                    int a = Copy(top[i0], 1f, side), b = Copy(top[i0 + 1], 1f, side), c = Copy(bot[i0], 1f, side), d = Copy(bot[i0 + 1], 1f, side);
                    TriOut(m, a, b, c, side); TriOut(m, b, d, c, side);
                }
            }
        }
        return made;
    }

    // a point of a lid: on the game's dent there, half a millimetre out; its tangent the way to just outside his skin as it
    // was (CarlFlowPit's cap)
    private int LidPoint(TornHead.Part pit, float u, float v)
    {
        Skin(u, v, out V3 ns, out V4 w, out _);
        pit.Bend = w;
        int q = LidAt(pit, u, v, Deep(u, v) - 0.0005f);
        pit.N[q] = ns; pit.H[q] = 0f;
        return q;
    }
}
}
