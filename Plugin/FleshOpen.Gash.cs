using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// (84) A chop or a slash (FlowCore.Open.cs, melee; owner: "it just reuses the gore from the current wounds"): not a hole
/// torn out of him but a gash along each line the blade took. The game's own blade wound under it is held flat
/// (FlowCore.Open.Dent.cs); over it lies his skin as ours (as on a caved-in head, FleshOpen.Cave.cs), cut along the lines.
/// In each cut, from his skin down: its pale cut edge, the yellow fat, a pale skin of fascia, the muscle, blood-soaked
/// lower down, a clot at the bottom. An axe's gapes wide, rough-edged and bruised, as deep as a rib (cut through in
/// stripes) or the bone of a limb (notched); a sword's or a knife's is a clean narrow slit, deep in the middle and running
/// out shallow where the blade left him. Lines are in the lattice's (u, v) (FlowCore: from the game's blade craters).
/// </summary>
internal sealed partial class FleshOpen
{
    public bool Gash, GashAxe;                               // melee: gashes along Cuts; by an axe (wide, rough, deep)
    public readonly List<(float Au, float Av, float Bu, float Bv, float Deep, float Gape)> Cuts = new();      // (u, v) of both ends, how deep, how far it gapes (half, m)
    // (168) lines that bend: a surgeon's, as his hand went (owner, "the cuts with the scalpel still arent fixed": each bend was a cut of its own,
    // running out thin at both ends, and a few of them took one another's place). Look: 0 a scalpel's, 1 an axe's, 2 a saw's (torn up, chewed)
    public readonly List<(float[] U, float[] V, float Deep, float Gape, byte Look)> Paths = new();
    // (174) how many blows each of Cuts has had: an axe's second, a blade's fourth leaves it hacked: torn as a saw's, tags, strings and lumps in it
    public readonly List<int> CutHits = new();
    public bool GashRough;                                   // an axe's or a hacked one: blood wide round it and running down (CarlFlowTorn 3.4)
    public float GashLong, GashOpen;                         // (the log) the longest, how far the widest gapes (all of it, m)
    public int GashBits;                                     // (the log) shreds, lumps and chips of bone on a saw's
    private float gashRag;
    private readonly List<float> rags = new();               // .. each line's own
    private readonly List<byte> looks = new();               // .. 0 a blade's, 1 an axe's, 2 a saw's, 3 ripped, 4 a scalpel's (Paths 0)
    private const byte Scalpel = 4;

    // how far one of them gapes (half, m)
    public static float PathGape(byte look, float deep) => look >= 2 ? Math.Min(0.0055f + 0.12f * deep, 0.0125f) : look == 1 ? 0.0045f + 0.13f * deep : Math.Min(0.0042f + 0.115f * deep, 0.0105f);      // (169: his skin springs back from a scalpel's cut: 0.6 cm wide none of the fat in it was seen)

    // a line as it was drawn, evenly: its corners rounded, a point every 3 mm (at most 200)
    private static bool Evenly(float[] u, float[] v, out float[] U, out float[] V, out float len)
    {
        var a = new List<(float X, float Y)>(u.Length);
        for (int i = 0; i < u.Length; i++)
            if (a.Count == 0 || MathF.Abs(u[i] - a[^1].X) + MathF.Abs(v[i] - a[^1].Y) > 0.0012f) a.Add((u[i], v[i]));
        U = V = null; len = 0f;
        if (a.Count < 2) return false;
        for (int it = 0; it < 2 && a.Count > 2; it++)
        {
            var b = new List<(float X, float Y)>(a.Count * 2) { a[0] };
            for (int i = 0; i + 1 < a.Count; i++)
            {
                var (p, q) = (a[i], a[i + 1]);
                if (i > 0) b.Add((p.X * 0.75f + q.X * 0.25f, p.Y * 0.75f + q.Y * 0.25f));
                if (i + 2 < a.Count) b.Add((p.X * 0.25f + q.X * 0.75f, p.Y * 0.25f + q.Y * 0.75f));
            }
            b.Add(a[^1]);
            a = b;
        }
        for (int i = 0; i + 1 < a.Count; i++) len += MathF.Sqrt(Sq(a[i + 1].X - a[i].X) + Sq(a[i + 1].Y - a[i].Y));
        if (len < 0.006f) return false;
        int n = Math.Clamp((int)(len / 0.003f) + 2, 6, 200), at = 0;
        U = new float[n]; V = new float[n];
        float gone = 0f, seg = MathF.Sqrt(Sq(a[1].X - a[0].X) + Sq(a[1].Y - a[0].Y));
        for (int j = 0; j < n; j++)
        {
            float to = len * j / (n - 1f);
            while (gone + seg < to && at + 2 < a.Count) { gone += seg; at++; seg = MathF.Sqrt(Sq(a[at + 1].X - a[at].X) + Sq(a[at + 1].Y - a[at].Y)); }
            float t = Math.Clamp((to - gone) / Math.Max(seg, 1e-6f), 0f, 1f);
            U[j] = a[at].X + (a[at + 1].X - a[at].X) * t; V[j] = a[at].Y + (a[at + 1].Y - a[at].Y) * t;
        }
        return true;
    }

    // One side of a gash, from his skin down (as wallRows; inset from the edge in m, 2 = the middle line); fat: how thick his
    // fat is there, fh: how deep the gash is here; rib: a rib is cut through here; bone: down into the bone of a limb.
    // (86: owner, "layers of skin that if you swing harder get cut (epidermis, dermis, and hypodermis, then muscles and bone)".
    // Each layer lies at its own depth, whatever the cut: a light one ends in his skin, a hard one goes on through the fat and the
    // muscle to the bone. Where two layers meet, two rows at the same depth: a sharp line between them, not a smear of
    // every colour between their numbers. Rows under the floor lie on it. Layers: CarlFlowFlesh.cginc, 7 the epidermis (thin,
    // his skin's own brown-pink), 6 the dermis (dense, pale pink-white), 0.7-0.75 the fat (fresh cut, yellow), 5 a pale sheet
    // (fascia; on his head its tough sheet), 2 muscle, 3 torn, 4 clotted blood.)
    private const int GashRows = 13, GashOpenRows = 7;
    private const float EpiD = 0.0004f, DermD = 0.0024f;      // epidermis, dermis: where each ends (m; a little thicker than his, to be seen)
    private static (float D, float In, float Kind, float Layer) GashRow(int r, float re, float fh, float fat, bool rib, bool bone, bool skull)
    {
        float In(float d) => Math.Min(re, re * MathF.Pow(Math.Clamp(d / Math.Max(fh, 1e-4f), 0f, 1f), 1.8f) * 0.95f);
        float bulge = Math.Min(0.0022f, re * 0.45f);
        // what the floor of the cut is: the layer it stopped in
        (float Kind, float Layer) bottom = skull
            ? fh <= DermD ? (1f, 6f) : fh <= 0.0045f ? (1f, 1f) : fh <= 0.0058f ? (1f, 5f) : fh <= 0.0074f ? (2f, 0.004f) : fh <= 0.0098f ? (3f, 0f) : fh <= 0.0112f ? (2f, 0.003f) : (1f, fh > 0.016f ? 5f : 4f)
            : fh <= DermD ? (1f, 6f) : fh <= DermD + fat ? (1f, 1f) : bone ? (3f, 0f) : (1f, 4f);
        // a row at depth d (on the floor if the cut stops above it): its inset, and the fat swells out into the cut
        (float, float, float, float) At(float d, float kind, float layer, float more = 0f)
        {
            if (d >= fh) return (fh, re, bottom.Kind, bottom.Layer);
            return (d, Math.Min(In(d) + more, re), kind, layer);
        }
        if (skull)
        {
            // (his head: scalp, its fat, its tough sheet, the skull's outer table, the spongy bone in it, the inner table, then pale brain)
            switch (r)
            {
                case 0: return (-0.0005f, 0f, 1f, 7f);                       // (its cut edge, a little rolled out)
                case 1: return At(EpiD, 1f, 7f);
                case 2: return At(EpiD, 1f, 6f);
                case 3: return At(DermD, 1f, 6f);
                case 4: return At(DermD, 1f, 0.7f, bulge * 0.5f);
                case 5: return At(0.0045f, 1f, 0.75f, bulge * 0.4f);
                case 6: return At(0.0045f, 1f, 5f);
                case 7: return At(0.0058f, 1f, 5f);
                case 8: return At(0.0058f, 2f, 0.004f, 0.0008f);           // skull: outer table
                case 9: return At(0.0074f, 3f, 0f, 0.0008f);               // .. spongy, bloody
                case 10: return At(0.0098f, 2f, 0.003f, 0.0006f);          // .. inner table
                case 11: return At(Math.Max(0.0112f, fh * 0.8f), 1f, 5f);  // (brain under it, pale)
                default: return (fh, re, bottom.Kind, bottom.Layer);
            }
        }
        float fe = DermD + fat, mid = fe + 0.0018f + (fh - fe - 0.0018f) * 0.5f;
        switch (r)
        {
            case 0: return (-0.0007f, 0f, 1f, 7f);                         // (its cut edge, a little rolled out)
            case 1: return At(EpiD, 1f, 7f);
            case 2: return At(EpiD, 1f, 6f);                                // dermis
            case 3: return At(DermD, 1f, 6f);
            // fat: thick, yellow, fresh cut (little blood on it: layer 0.7), swelling out into the cut
            case 4: return At(DermD, 1f, 0.7f, bulge);
            case 5: return At(DermD + fat * 0.5f, 1f, 0.72f, bulge * 1.1f);
            case 6: return At(fe, 1f, 0.75f, bulge * 0.6f);
            case 7: return At(fe, 1f, 5f);                                  // fascia
            case 8: return At(fe + 0.0008f, 1f, 5f);
            case 9: return At(fe + 0.0008f, 1f, 2f);                        // muscle
            case 10: return rib ? At(mid, 3f, 0f) : At(mid, 1f, 2f);
            case 11: return bone ? At(fh * 0.86f, 2f, 0.004f) : At(Math.Max(fh * 0.86f, fe + 0.002f), 1f, 3f);
            default: return (fh, re, bottom.Kind, bottom.Layer);
        }
    }

    public (TornHead.Part Stands, TornHead.Part Pit) MakeGash(bool ribs, int bones, float seed)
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
        Edge = false; Hangs = false;
        if (Cuts.Count + Paths.Count == 0) return (null, null);
        Drape();
        var rnd = new Random((int)(seed * 77731f) + 19);
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        bool axe = GashAxe;
        gashRag = axe ? 0.0011f : 0.00035f;
        bu = bv = 9f; burst = 0f;
        crk.Clear(); rags.Clear(); looks.Clear(); GashBits = 0;

        // ---------------------------------------------------------------- the lines the blade took
        var cutDeep = new List<float>();
        float lu = 9f, hu = -9f, lv = 9f, hv = -9f;
        GashLong = GashOpen = 0f;
        GashRough = axe;
        for (int cn = 0; cn < Cuts.Count; cn++)
        {
            var (au0, av0, bu0, bv0, deep, gape0) = Cuts[cn];
            // (174, owner: "Too clean / same shape") each cut its own: wider or narrower, bowed, widest somewhere else along it, its edges bitten
            var own = new Random((int)(seed * 77731f) + 7001 * (cn + 1));
            float Ow(float a, float b) => a + (b - a) * (float)own.NextDouble();
            int hits = cn < CutHits.Count ? CutHits[cn] : 1;
            bool hacked = hits >= (axe ? 2 : 4);
            GashRough |= hacked;
            float gape = gape0 * Ow(0.82f, 1.22f), bow = Ow(-0.85f, 0.85f) * gape0, fat1 = Ow(0.32f, 0.68f), bite = axe ? 0.55f : hacked ? 0.45f : 0.22f;
            float au = au0, av = av0, bu1 = bu0, bv1 = bv0, du = bu1 - au, dv = bv1 - av, len = MathF.Sqrt(du * du + dv * dv);
            // (never shorter than 2.5 cm: a stab of the point is a short slit)
            if (len < 0.025f)
            {
                float x = len > 1e-4f ? du / len : 0f, y = len > 1e-4f ? dv / len : 1f, mu = (au + bu1) * 0.5f, mv = (av + bv1) * 0.5f;
                len = 0.025f; au = mu - x * len * 0.5f; av = mv - y * len * 0.5f; bu1 = mu + x * len * 0.5f; bv1 = mv + y * len * 0.5f; du = x * len; dv = y * len;
            }
            float ux = du / len, uy = dv / len, px = -uy, py = ux;
            int M = Math.Clamp((int)(len / 0.004f) + 2, 8, 72);
            var U = new float[M]; var V = new float[M]; var W = new float[M];
            float wob = Fr(0f, 50f), tail = Fr(0.22f, 0.42f), drift = (axe ? 0.0028f : 0.0009f) * Math.Min(1f, len / 0.08f);
            bool flip = rnd.Next(2) == 0;
            for (int j = 0; j < M; j++)
            {
                float t = j / (M - 1f), s;
                if (axe) { float q = t < fat1 ? 0.5f * t / fat1 : 0.5f + 0.5f * (t - fat1) / (1f - fat1); s = MathF.Pow(Math.Max(0f, MathF.Sin(3.1415927f * q)), 0.42f); }
                else
                {
                    // (deepest a third of the way in, running out long and shallow where the blade left him)
                    float q = flip ? 1f - t : t, peak = 1f - tail;
                    s = q < peak ? MathF.Sin(1.5707963f * q / peak) : MathF.Cos(1.5707963f * (q - peak) / tail);
                    s = MathF.Pow(Math.Max(0f, s), 0.65f);
                }
                float off = (Noise(new V3(t * len * 30f, wob, 3f)) - 0.5f) * 2f * drift + bow * 4f * t * (1f - t);
                U[j] = au + du * t + px * off;
                V[j] = av + dv * t + py * off;
                float even = 1f - 0.5f * bite + bite * Noise(new V3(t * len * 55f, wob, 9f)) + bite * 0.7f * (Noise(new V3(t * len * 170f, wob, 19f)) - 0.5f);
                W[j] = gape * s * even * Pinch(U[j], V[j]) + 0.0002f;
                lu = Math.Min(lu, U[j]); hu = Math.Max(hu, U[j]); lv = Math.Min(lv, V[j]); hv = Math.Max(hv, V[j]);
            }
            W[0] = W[M - 1] = 0.0002f;
            crk.Add(Boxed(U, V, W)); rags.Add(hacked ? 0.0030f : axe ? 0.0021f : 0.0006f); looks.Add(hacked ? (byte)2 : axe ? (byte)1 : (byte)0);
            cutDeep.Add(deep);
            GashLong = Math.Max(GashLong, len);
            GashOpen = Math.Max(GashOpen, gape * 2f);
        }
        // (168: .. and those that bend: as wide all along, running out only at their two ends; a saw's edges uneven, bitten into)
        foreach (var (pu0, pv0, deep, gape, look) in Paths)
        {
            float wob = Fr(0f, 50f);
            if (!Evenly(pu0, pv0, out var U, out var V, out float len)) continue;
            int M = U.Length;
            var W = new float[M];
            bool saw = look >= 2;
            float inA = look == 3 ? 0.016f : saw ? 0.007f : 0.011f, inB = look == 3 ? 0.016f : saw ? 0.007f : 0.019f;      // (3: his skin ripped apart: pointed ends)
            if (inA + inB > len * 0.9f) { float k = len * 0.9f / (inA + inB); inA *= k; inB *= k; }
            for (int j = 0; j < M; j++)
            {
                float at = len * j / (M - 1f), s = MathF.Pow(Math.Clamp(at / inA, 0f, 1f), 0.55f) * MathF.Pow(Math.Clamp((len - at) / inB, 0f, 1f), 0.65f);
                float even = saw ? 0.60f + 0.55f * Noise(new V3(at * 85f, wob, 9f)) + 0.30f * Noise(new V3(at * 210f, wob, 19f)) : look == 1 ? 0.80f + 0.4f * Noise(new V3(at * 45f, wob, 9f)) : 0.90f + 0.20f * Noise(new V3(at * 25f, wob, 9f));
                // (never rounder than this at its ends: a cut is round places along a line, and past its end they opened his skin farther than its
                // walls and lid go, a pale sliver of skin at both ends of a saw's)
                W[j] = Math.Min(gape * s * even * Pinch(U[j], V[j]), 0.75f * Math.Min(at, len - at)) + 0.0002f;
                lu = Math.Min(lu, U[j]); hu = Math.Max(hu, U[j]); lv = Math.Min(lv, V[j]); hv = Math.Max(hv, V[j]);
            }
            W[0] = W[M - 1] = 0.0002f;
            crk.Add(Boxed(U, V, W)); rags.Add(saw ? 0.0030f : look == 1 ? 0.0011f : 0.00035f); looks.Add(look == 0 ? Scalpel : look);
            cutDeep.Add(deep);
            GashLong = Math.Max(GashLong, len);
            GashOpen = Math.Max(GashOpen, gape * 2f);
        }
        if (crk.Count == 0) return (null, null);
        bool sawn = looks.Contains(2) || looks.Contains(3);
        // (it runs off what was looked at: looked at again wider, FlowCore OpenUp)
        const float Margin = 0.042f;                         // (the blood along it fades out well inside this, CarlFlowTorn)
        if (lu - Margin < -Hu * 0.97f || hu + Margin > Hu * 0.97f || lv - Margin < -Hv * 0.97f || hv + Margin > Hv * 0.97f)
        {
            Edge = true;
            if (Hv < 0.299f) return (null, null);
        }
        cu = Math.Clamp((lu + hu) * 0.5f, -Hu * 0.5f, Hu * 0.5f); cv = Math.Clamp((lv + hv) * 0.5f, -Hv * 0.5f, Hv * 0.5f);
        Skin(cu, cv, out V3 n0, out _, out _);
        Out = n0;
        At = Dented(cu, cv, n0, out _);
        V3 across = Cross(Up, Out);
        side1 = Unit(Dot(across, across) > 0.02f ? across : E2 - Out * Dot(E2, Out));
        side2 = Cross(Out, side1);
        snapMost = 0.006f;
        foreach (var c in crk) foreach (var w in c.W) snapMost = Math.Max(snapMost, w * 1.3f + 0.006f);
        // its outline, as for a hole (whether a place is in it, whether two of them meet); each way on a core of its own
        Parallel.For(0, Round, i =>
        {
            float a = 6.2831853f * i / Round, x = MathF.Cos(a) * hand, y = MathF.Sin(a), last = 0f;
            for (float s = 0f; s < 0.32f;)
            {
                float u = cu + x * s, v = cv + y * s;
                if (MathF.Abs(u) > Hu || MathF.Abs(v) > Hv) break;
                float g = Gap(u, v);
                if (g > 0f) last = s;
                // (87: well away from every cut, on in bigger steps, as far as it surely stays outside them (half the way to the
                // nearest, at most 2 cm: those it didn't look at are farther than that). 15-70 ms of a gash in the bench, now a few)
                s += g < -0.006f ? Math.Clamp((-g - 0.004f) * 0.5f, 0.0015f, 0.02f) : 0.0015f;
            }
            rim[i] = Math.Max(last, 0.004f);
        });
        Mean = 0f;
        foreach (float f in rim) Mean += f / Round;
        Deepest = 0f;
        foreach (float d in cutDeep) Deepest = Math.Max(Deepest, d);
        Thick = Far(At + Out * 0.01f, Out * -1f, R0 * 3.2f) - 0.01f;
        if (!(Thick > R0 * 0.9f)) Thick = R0 * 1.8f;
        Thick = Math.Min(Thick, R0 * 2.6f);

        // ---------------------------------------------------------------- his skin round it, cut along the lines
        // (a grid laid along the longest cut, out to Margin round all of them: laid round a middle, its spokes ran along a long
        // thin cut and drew slivers of skin over it. Points in a cut, or less than a step outside one, are moved onto its edge,
        // so his skin goes right up to it)
        const float Lift = 0.0012f;
        float ex = 1f, ey = 0f, longest = 0f;
        foreach (var (U, V, _, _, _, _, _) in crk)
        {
            float du = U[^1] - U[0], dv = V[^1] - V[0], l = MathF.Sqrt(du * du + dv * dv);
            if (l > longest) { longest = l; ex = du / l; ey = dv / l; }
        }
        float nx = -ey, ny = ex, la = 9f, ha = -9f, lb = 9f, hb = -9f;
        foreach (var (U, V, W, _, _, _, _) in crk)
            for (int j = 0; j < U.Length; j++)
            {
                float a = (U[j] - cu) * ex + (V[j] - cv) * ey, b = (U[j] - cu) * nx + (V[j] - cv) * ny;
                la = Math.Min(la, a - W[j]); ha = Math.Max(ha, a + W[j]); lb = Math.Min(lb, b - W[j]); hb = Math.Max(hb, b + W[j]);
            }
        la -= Margin; ha += Margin; lb -= Margin; hb += Margin;
        float step = Math.Clamp(MathF.Sqrt((ha - la) * (hb - lb) / (Paths.Count == 0 ? 15000f : 9000f)), 0.0015f, 0.004f);
        int NA = (int)MathF.Ceiling((ha - la) / step) + 1, NB = (int)MathF.Ceiling((hb - lb) / step) + 1;
        int all = NA * NB;
        var pu = new float[all]; var pv = new float[all]; var gap0 = new float[all]; var ou = new float[all]; var ov = new float[all];
        var ok = new bool[all];
        var P = new V3[all]; var Nn = new V3[all]; var Sh = new V3[all]; var Hh = new float[all]; var Ed = new float[all]; var Skm = new V3[all]; var Wt = new V4[all]; var St = new float[all];
        bool clean = looks.TrueForAll(l => l == Scalpel);
        float lipUp = clean ? 0f : sawn ? 0.0013f : axe ? 0.0009f : 0.0005f;
        Parallel.For(0, NB, j =>
        {
            for (int i = 0; i < NA; i++)
            {
                int q = j * NA + i;
                float a = la + i * step, b = lb + j * step, u = cu + ex * a + nx * b, v = cv + ey * a + ny * b;
                if (MathF.Abs(u) > Hu * 0.985f || MathF.Abs(v) > Hv * 0.985f) continue;
                float g = gap0[q] = Gap(u, v);
                if (g < -Margin) continue;
                ou[q] = u; ov[q] = v;
                if (g > -0.6f * step) Snap(ref u, ref v);
                Cell(u, v, out int c, out float fx, out float fy);
                if (Seen > 0.35f && Mix(this.F, c, fx, fy) > 0.5f) continue;      // (none of this part's skin there)
                ok[q] = true;
                pu[q] = u; pv[q] = v;
                // (101: at most 6 cm: past a cut's box Gap jumps to ~12 m, and across that jump the shader's value overshot to ~0 at the triangles'
                // edges, dots of blood along the box's straight sides)
                float ed = Math.Min(Math.Max(0f, -Gap(u, v)), 0.06f);
                V3 s = Skin(u, v, out V3 ns, out V4 w, out _), p = Dented(u, v, ns, out V3 nd);
                // (its lips a little swollen)
                P[q] = p + nd * (Lift + lipUp * (1f - Step01(0f, 0.006f, ed))); Nn[q] = nd;
                Sh[q] = s + ns * Lift - P[q];
                Hh[q] = Math.Clamp(Margin + Math.Min(g, 0f), 0f, Margin);
                Ed[q] = ed;
                Skm[q] = MapAt(u, v); Wt[q] = w;
                // (an axe tears it along the cut: raw and bloody there)
                St[q] = axe || sawn ? 0.9f * (1f - Step01(0.001f, 0.012f, ed)) * Noise(new V3((u + U0) * 60f, (v + V0) * 60f, s1 + 77f)) : 0f;
            }
        });
        var id = new int[all];
        for (int q = 0; q < all; q++)
        {
            id[q] = -1;
            if (!ok[q]) continue;
            m.Bend = Wt[q];
            int v1 = id[q] = m.Add(P[q], 0.4f * St[q], Ed[q], 0f, 1f);
            m.N[v1] = Nn[q]; m.Shut[v1] = Sh[q]; m.H[v1] = Hh[q]; m.Sk[v1] = Skm[q];
        }
        // (whether a triangle is kept: 0 not, 1 as it is, -1 turned round to face out, as his skin)
        sbyte SkinTri(int a, int b, int c)
        {
            if (id[a] < 0 || id[b] < 0 || id[c] < 0) return 0;
            float ga = gap0[a], gb = gap0[b], gc = gap0[c];
            if (ga > 0f && gb > 0f && gc > 0f) return 0;
            V3 cr = Cross(P[b] - P[a], P[c] - P[a]);
            if (cr.magnitude < 1e-9f) return 0;
            if (ga > -step || gb > -step || gc > -step)
            {
                const float Not = 0.00015f;
                if (Gap((pu[a] + pu[b] + pu[c]) / 3f, (pv[a] + pv[b] + pv[c]) / 3f) > Not || Gap((pu[a] + pu[b]) * 0.5f, (pv[a] + pv[b]) * 0.5f) > Not
                    || Gap((pu[b] + pu[c]) * 0.5f, (pv[b] + pv[c]) * 0.5f) > Not || Gap((pu[c] + pu[a]) * 0.5f, (pv[c] + pv[a]) * 0.5f) > Not) return 0;
                float was = (ou[b] - ou[a]) * (ov[c] - ov[a]) - (ov[b] - ov[a]) * (ou[c] - ou[a]), now = (pu[b] - pu[a]) * (pv[c] - pv[a]) - (pv[b] - pv[a]) * (pu[c] - pu[a]);
                if (now * was <= 0f || MathF.Abs(now) < 0.02f * MathF.Abs(was)) return 0;
            }
            return Dot(cr, Nn[a]) >= 0f ? (sbyte)1 : (sbyte)-1;
        }
        // (87: decided on all cores, then added in order: the same mesh)
        var triWay = new sbyte[Math.Max(0, (NA - 1) * (NB - 1) * 2)];
        Parallel.For(0, Math.Max(0, NB - 1), j =>
        {
            for (int i = 0; i + 1 < NA; i++) { int a = j * NA + i, b = a + 1, c = a + NA, d = c + 1, k = (j * (NA - 1) + i) * 2; triWay[k] = SkinTri(a, b, c); triWay[k + 1] = SkinTri(b, d, c); }
        });
        void AddTri(sbyte way, int a, int b, int c)
        {
            if (way == 0) return;
            if (way > 0) { m.T.Add(id[a]); m.T.Add(id[b]); m.T.Add(id[c]); }
            else { m.T.Add(id[a]); m.T.Add(id[c]); m.T.Add(id[b]); }
        }
        int sheetT0 = m.T.Count;
        for (int j = 0; j + 1 < NB; j++)
            for (int i = 0; i + 1 < NA; i++) { int a = j * NA + i, b = a + 1, c = a + NA, d = c + 1, k = (j * (NA - 1) + i) * 2; AddTri(triWay[k], a, b, c); AddTri(triWay[k + 1], b, d, c); }
        m.FromOuterEdge(sheetT0, m.T.Count, 0.003f);
        // (169) The blood along a scalpel's lips: the shader draws it as wide as uv.y says (how far from the cut), an even 2 mm all the way round, a red
        // pen line (owner: "they also have a red outline around them"). Its lips are clean but where it wells up over them, here and there.
        if (clean)
            for (int q = 0; q < all; q++)
            {
                if (id[q] < 0) continue;
                // (drawn out the way it runs down him)
                V3 at = P[q] - Down * (Dot(P[q], Down) * 0.72f);
                float well = Math.Min((Noise(at * 34f + new V3(s1, 0f, 0f)) - 0.55f) * 0.052f, 0.0085f) + 0.0035f * (Noise(at * 130f + new V3(0f, s1, 0f)) - 0.5f);
                m.Uv[id[q]] = new V2(m.Uv[id[q]].x, Math.Clamp(0.0022f + 1.5f * (Ed[q] - well), 0f, 0.06f));
            }
        // (174, owner: "Neon red outlines appear around the blood") a blade's lips had the same even 3 mm band of blood all the way round. Now its lips are clean
        // but where it wells up over them, and from under it it runs down him in a few streaks of different lengths
        else if (Paths.Count == 0)
        {
            // (177: measured from the line itself. From the nearest of its few corners, what lay below jumped from corner to corner on slanted cuts: saw teeth)
            var line = new List<(V3 A, V3 AB, float Inv, bool First, bool Last)>();
            foreach (var (U, V, _, _, _, _, _) in crk)
            {
                var pts = new V3[U.Length];
                for (int j = 0; j < U.Length; j++) pts[j] = Drawn(U[j], V[j], out _);
                for (int j = 0; j + 1 < pts.Length; j++) { V3 ab = pts[j + 1] - pts[j]; line.Add((pts[j], ab, 1f / Math.Max(Dot(ab, ab), 1e-12f), j == 0, j + 2 == pts.Length)); }
            }
            // (an axe's and hacked ones: blood wider over their lips)
            float more = GashRough ? 0.0035f : 0f;
            Parallel.For(0, all, q =>
            {
                if (id[q] < 0) return;
                V3 p = P[q], to = default; float near = 9f, past = 0f;
                foreach (var (l, ab, inv, first, last) in line)
                {
                    float t = Dot(p - l, ab) * inv, tc = Math.Clamp(t, 0f, 1f);
                    V3 d = p - l - ab * tc; float dd = Dot(d, d);
                    if (dd >= near) continue;
                    near = dd; to = d;
                    // (how far past the cut's own end)
                    past = (t < 0f && first) || (t > 1f && last) ? MathF.Abs(t - tc) * MathF.Sqrt(Dot(ab, ab)) : 0f;
                }
                float below = Dot(to, Down);
                V3 at = p - Down * (Dot(p, Down) * 0.70f), flatP = p - Down * Dot(p, Down);
                float well = Math.Min((Noise(at * 46f + new V3(s1, 0f, 0f)) - (GashRough ? 0.49f : 0.52f)) * (GashRough ? 0.050f : 0.040f), 0.0055f + more) + 0.0030f * (Noise(p * 170f + new V3(0f, s1, 0f)) - 0.5f);
                float f1 = Ed[q] - well;
                // (a run: 5-8 mm wide, 0.5-3 cm long, thinner towards its end; none past the cut's own ends. Slopes near 1, or the sheet's points draw its sides as saw teeth)
                float strip = Noise(flatP * 88f + Down * (Dot(p, Down) * 9f) + new V3(s1, s1, 0f)) - 0.55f, far = 0.004f + 0.032f * Noise(flatP * 60f + new V3(0f, 0f, s1 + 9f));
                float f2 = -strip * 0.011f + Math.Max(0f, below / far) * 0.0016f + Math.Max(0f, below - far) * 0.7f + Math.Max(0f, -below) * 1.5f + past * 1.4f + Math.Max(0f, 0.45f * MathF.Sqrt(near) - below) * 1.5f;
                m.Uv[id[q]] = new V2(m.Uv[id[q]].x, Math.Clamp(0.0022f + 3f * Math.Min(f1, f2), -0.006f, 0.013f));
            });
        }        // ---------------------------------------------------------------- in the cuts
        // (his fat: chest ~1.1 cm, belly ~1.8, limbs ~0.8; owner, "melee wounds don't show enough fat". bones 4: his head)
        bool skull = bones == 4;
        // (86: more of it, owner: "more fat should be visible in the wound")
        float fatK = skull ? 0.003f : bones == 0 ? ribs ? 0.014f : 0.022f : 0.010f;
        Floor = 0f;
        var edgeSpots = new List<(V3 P, V4 W, V3 Floor)>();
        var lids = new List<(float U, float V, float Re, float Re1)[]>();
        var strandAt = new List<(V3 A, V3 B, V3 Mid, V4 W, V3 Run)>();
        int ribsCut = 0;
        for (int ci = 0; ci < crk.Count; ci++)
        {
            var (U, V, W, _, _, _, _) = crk[ci];
            bool fine = looks[ci] == Scalpel, chewed = looks[ci] >= 2 && !fine, axe1 = looks[ci] > 0 && !fine;
            float deep = Math.Min(cutDeep[ci], Math.Max(0.010f, 0.70f * Thick));
            var cs = new List<(float U, float V, float Du, float Dv, float W, float G)>();
            for (int j = 0; j + 1 < U.Length; j++)
            {
                float du = U[j + 1] - U[j], dv = V[j + 1] - V[j], l = MathF.Sqrt(du * du + dv * dv);
                if (l < 1e-6f) continue;
                int n = Math.Max(1, (int)MathF.Ceiling(l / 0.0015f));
                for (int s = 0; s < n; s++) { float t = s / (float)n; cs.Add((U[j] + du * t, V[j] + dv * t, du / l, dv / l, W[j] + (W[j + 1] - W[j]) * t, 0f)); }
                if (j + 2 == U.Length) cs.Add((U[j + 1], V[j + 1], du / l, dv / l, W[j + 1], 0f));
            }
            int nS = cs.Count;
            if (nS < 3) continue;
            float wTop = 0f;
            foreach (var c in cs) wTop = Math.Max(wTop, c.W);
            var sides = new Side[2];
            float upDown = MathF.Abs(V[^1] - V[0]) / Math.Max(MathF.Sqrt((U[^1] - U[0]) * (U[^1] - U[0]) + (V[^1] - V[0]) * (V[^1] - V[0])), 1e-5f);      // (how far it runs up and down him)
            var mid = new V3[nS]; var run = new V3[nS]; var fh = new float[nS]; var fat = new float[nS]; var rib = new bool[nS]; var bone = new bool[nS];
            // (87: each Drawn looks for his skin's own triangle there: on all cores, as the sheet)
            Parallel.For(0, nS, j =>
            {
                var (u1, v1, du, dv, _, _) = cs[j];
                mid[j] = Drawn(u1, v1, out _);
                run[j] = Unit(Drawn(u1 + du * 0.0015f, v1 + dv * 0.0015f, out _) - Drawn(u1 - du * 0.0015f, v1 - dv * 0.0015f, out _));
            });
            for (int j = 0; j < nS; j++)
            {
                var (u1, v1, du, dv, w, _) = cs[j];
                float share = Math.Min(1f, w / Math.Max(wTop, 1e-4f));
                // (a wedge: deep where it gapes, shallow at its ends)
                fh[j] = Math.Max(0.0012f, deep * (0.22f + 0.78f * MathF.Pow(share, 0.6f)) * (axe1 ? 0.88f + 0.24f * Noise(new V3((u1 + U0) * 60f, (v1 + V0) * 60f, s1 + 3f)) : 1f));
                fat[j] = fatK * (chewed ? 0.62f : fine ? 1.15f : 1f) * (0.8f + 0.4f * Noise(new V3((u1 + U0) * 14f, (v1 + V0) * 14f, s1 + 31f)));
                // (an axe through his ribs: they run round him one under the other, cut through where it went past them)
                float rv = (v1 + V0) / 0.027f + s1 * 0.13f;
                // (only where it crosses them: chopped along them it went between two, or along one)
                rib[j] = axe1 && ribs && fh[j] > DermD + fat[j] + 0.012f && upDown > 0.4f && rv - MathF.Floor(rv) < 0.42f;
                if (rib[j]) ribsCut++;
                bone[j] = axe1 && bones > 0 && !skull && fh[j] > R0 * 0.55f;
            }
            for (int j = 0; j < nS; j++) Floor = Math.Max(Floor, fh[j]);
            for (int si = 0; si < 2; si++)
            {
                float sd = si == 0 ? -1f : 1f;
                var e = sides[si] = new Side { Re = new float[nS], Open = new bool[nS], Ne = new V3[nS], Pe = new V3[nS], We = new V4[nS] };
                int cci = ci;
                Parallel.For(0, nS, j =>
                {
                    var (u1, v1, du, dv, w, _) = cs[j];
                    float px = -dv * sd, py = du * sd, lo = 0f, hi = w * 1.25f + 0.006f;
                    if (Gap(u1, v1, cci) <= 0f) lo = hi = 0.0001f;
                    else for (int it = 0; it < 14; it++) { float h = (lo + hi) * 0.5f; if (Gap(u1 + px * h, v1 + py * h, cci) > 0f) lo = h; else hi = h; }
                    float re = e.Re[j] = Math.Max((lo + hi) * 0.5f, 0.0001f);
                    if (Gap(u1 + px * (re + 0.0009f), v1 + py * (re + 0.0009f)) > 0f) e.Open[j] = true;
                    float ue = u1 + px * re, ve = v1 + py * re;
                    Skin(ue, ve, out V3 ns, out e.We[j], out _);
                    e.Pe[j] = Dented(ue, ve, ns, out e.Ne[j]);
                });
                var ids = new int[nS * GashRows];
                var pos = new V3[nS * GashRows];
                var kindAt = new float[nS * GashRows]; var layerAt = new float[nS * GashRows]; var downAt = new float[nS * GashRows];
                // (87: worked out on all cores, then added in order: the same mesh as before, in a third of the time)
                Parallel.For(0, nS, j =>
                {
                    var (u1, v1, du, dv, _, _) = cs[j];
                    float px = -dv * sd, py = du * sd, re = e.Re[j];
                    float bump = (chewed ? 0.0060f : axe1 ? 0.0024f : 0.0007f) * (Noise(new V3((u1 + U0) * 160f, (v1 + V0) * 160f, s1 + 61f + sd)) - 0.5f);
                    for (int r = 0; r < GashRows; r++)
                    {
                        var (d, inset, kind, layer) = GashRow(r, re, fh[j], fat[j], rib[j], bone[j], skull);
                        // (uneven, less so in his skin; both rows where two layers meet the same, so the line stays sharp)
                        if (r >= 1 && r < GashRows - 1) d = Math.Min(d + bump * Math.Min(1f, d / 0.004f), fh[j]);
                        // (169: a scalpel's: his fat swells out into it in lobules, over a clean straight edge of skin)
                        if (fine && layer < 0.95f && kind < 1.5f && r >= 5) inset += Math.Min(re * 0.34f, 0.0032f) * Math.Max(0f, 1.5f * Noise(new V3((u1 + U0) * 260f, (v1 + V0) * 260f, s1 + sd * 9f + r * 1.7f)) - 0.35f);
                        if (kind > 2.5f && r < GashRows - 1) inset += 0.0016f;      // (a rib cut through stands out of the meat)
                        // (168: a saw tears: no layer of it even, bits of each hanging out over the next, the muscle torn up)
                        if (chewed && r >= 1 && r < GashRows - 1)
                        {
                            inset += Math.Min(re * 0.75f, 0.0045f) * (Noise(new V3((u1 + U0) * 230f, (v1 + V0) * 230f, s1 + sd * 7f + (r >> 1) * 5.3f)) - 0.42f) * (r < 4 ? 0.5f : 1f);
                            inset = Math.Max(inset, r < 4 ? 0f : 0.0002f);
                            // (its fat and its muscle torn into one another: clean yellow beads all along it looked like a cobbled path, bench)
                            if (kind < 1.5f && layer < 1.0f) layer = 0.95f + 1.15f * Noise(new V3((u1 + U0) * 110f, (v1 + V0) * 110f, s1 + 3.7f + r * 0.6f));
                            else if (kind < 1.5f && layer > 1.5f && layer < 3.5f) layer = 1.9f + 1.35f * Noise(new V3((u1 + U0) * 140f, (v1 + V0) * 140f, s1 + r * 2.1f));
                        }
                        if (fine && r == 0) d = -0.0011f;      // (up to where the blood on his skin lies: a sliver of skin showed between the two)
                        inset = Math.Min(inset, re);
                        float u = u1 + px * (re - inset), v = v1 + py * (re - inset);
                        V3 p = Drawn(u, v, out _) - e.Ne[j] * d;
                        int k = j * GashRows + r;
                        pos[k] = p;
                        kindAt[k] = kind;
                        layerAt[k] = layer + (r == GashRows - 1 && kind < 1.5f ? 0.4f * (Noise(p * 300f) - 0.5f) : 0f);
                        downAt[k] = Math.Max(0f, d);
                    }
                });
                for (int j = 0; j < nS; j++)
                {
                    pit.Bend = e.We[j];
                    for (int r = 0; r < GashRows; r++)
                    {
                        int k = j * GashRows + r;
                        int q = ids[k] = pit.Add(pos[k], kindAt[k], layerAt[k], 0f, 1f);
                        pit.Shut[q] = run[j]; pit.H[q] = downAt[k];
                    }
                }
                for (int j = 0; j < nS; j++)
                {
                    V3 inward = Unit(mid[j] - e.Pe[j] + e.Ne[j] * 0.0008f);
                    for (int r = 0; r < GashRows; r++)
                    {
                        V3 a = pos[Math.Min(j + 1, nS - 1) * GashRows + r] - pos[Math.Max(j - 1, 0) * GashRows + r], b = pos[j * GashRows + Math.Min(r + 1, GashRows - 1)] - pos[j * GashRows + Math.Max(r - 1, 0)];
                        V3 nn = Unit(Cross(a, b));
                        if (Dot(nn, nn) < 0.5f || Dot(nn, inward) < 0f) nn = Dot(nn, nn) < 0.5f ? inward : nn * -1f;
                        pit.N[ids[j * GashRows + r]] = Unit(nn + inward * 0.9f);
                    }
                }
                for (int j = 0; j + 1 < nS; j++)
                    for (int r = 0; r + 1 < GashRows; r++)
                    {
                        if (r < GashOpenRows && (e.Open[j] || e.Open[j + 1])) continue;
                        int a = ids[j * GashRows + r], b = ids[(j + 1) * GashRows + r], c = ids[j * GashRows + r + 1], d = ids[(j + 1) * GashRows + r + 1];
                        pit.T.Add(a); pit.T.Add(b); pit.T.Add(c); pit.T.Add(b); pit.T.Add(d); pit.T.Add(c);
                    }
                for (int j = 0; j < nS; j += 3)
                    if (!e.Open[j]) edgeSpots.Add((e.Pe[j] + e.Ne[j] * 0.0004f, e.We[j], mid[j] - e.Ne[j] * fh[j] * 0.9f));
            }
            // a lid over it, 3 mm wider than it is on each side, on to 3 mm past its ends
            // (169: a scalpel's just as wide as it is: no blood along its lips covers what of the lid stands past them, and it showed as a dark red
            // ring; the game draws nothing there to be covered, GameHooks StabWoundPrefix)
            var lid = new (float U, float V, float Re, float Re1)[nS + 2];
            float past = fine ? 0.0002f : 0.003f;
            for (int j = 0; j < nS; j++)
            {
                float most = Math.Max(sides[0].Re[j], sides[1].Re[j]) + 0.003f;
                lid[j + 1] = fine ? (cs[j].U, cs[j].V, sides[0].Re[j] + 0.0001f, sides[1].Re[j] + 0.0001f) : (cs[j].U, cs[j].V, most, most);
            }
            lid[0] = (cs[0].U - cs[0].Du * past, cs[0].V - cs[0].Dv * past, fine ? 0.0001f : 0.0012f, fine ? 0.0001f : 0.0012f);      // (narrow at its ends: square, they showed)
            lid[nS + 1] = (cs[nS - 1].U + cs[nS - 1].Du * past, cs[nS - 1].V + cs[nS - 1].Dv * past, lid[0].Re, lid[0].Re1);
            lids.Add(lid);
            // (strings of tissue left across it: an axe tears, a blade cuts clean)
            if (fine) { Fatty(m, pit, sides, mid, run, fh, fat, s1 + ci * 3.1f); continue; }
            if (chewed) { Chewed(m, pit, sides, mid, run, fh, fat, bones, ribs, s1 + ci * 3.1f, looks[ci] == 3); continue; }
            for (int j = nS / 6; j < nS * 5 / 6; j += Math.Max(1, looks[ci] == 0 && nS > 90 ? 26 : nS / 7))
            {
                if (sides[0].Open[j] || sides[1].Open[j] || rnd.NextDouble() > (axe1 ? 0.65 : 0.18)) continue;
                if (sides[0].Re[j] < 0.0022f || sides[1].Re[j] < 0.0022f) continue;
                float dd = Fr(0.0025f, Math.Max(0.003f, fh[j] * 0.45f));
                V3 a2 = sides[0].Pe[j] - sides[0].Ne[j] * dd, b2 = sides[1].Pe[j] - sides[1].Ne[j] * (dd + Fr(-0.0015f, 0.0015f));
                strandAt.Add((a2, b2, mid[j] - sides[0].Ne[j] * (dd + Fr(0.002f, 0.006f)), sides[0].We[j], run[j]));
            }
        }

        // how much light gets in there: the map of heights, from the walls and his skin
        half = 0.02f;
        for (int q = 0; q < all; q++) { if (!ok[q]) continue; Lay(P[q], out float a, out float b); half = Math.Max(half, Math.Max(MathF.Abs(a), MathF.Abs(b))); }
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
        foreach (var (a, b, mid, w, run) in strandAt)
        {
            int from = pit.P.Count;
            var path = new V3[7];
            for (int q = 0; q < 7; q++) { float t = q / 6f; path[q] = a + (b - a) * t + (mid - (a + b) * 0.5f) * (4f * t * (1f - t)); }
            Rope(pit, path, Fr(0.0004f, axe ? 0.0009f : 0.0006f), false, s1 + from * 0.01f, 1f, new[] { w, w, w, w, w, w, w }, 0.9f);
            Tag(pit, from, 5f, run, 0.004f);
        }
        Shade(pit, m);

        // ---------------------------------------------------------------- the lids: over all the game draws in the cuts
        foreach (var l in lids)
        {
            var sl = new int[l.Length * 3];
            for (int j = 0; j < l.Length; j++)
            {
                int j0 = Math.Max(0, j - 1), j1 = Math.Min(l.Length - 1, j + 1);
                float du = l[j1].U - l[j0].U, dv = l[j1].V - l[j0].V, len = Math.Max(MathF.Sqrt(du * du + dv * dv), 1e-6f), px = -dv / len, py = du / len, w = l[j].Re, w1 = l[j].Re1;
                sl[j * 3] = LidPoint(pit, l[j].U - px * w, l[j].V - py * w);
                sl[j * 3 + 1] = LidPoint(pit, l[j].U, l[j].V);
                sl[j * 3 + 2] = LidPoint(pit, l[j].U + px * w1, l[j].V + py * w1);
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
        GashRibs = ribsCut;
        TornHead.Finish(m);
        TornHead.Finish(pit);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null;
        return (m, pit);
    }
    public int GashRibs;                                     // (the log) points along it where a rib was cut through

    // (168) What a saw leaves (owner, "with the saw cuts, i feel like it could be made more gruesome, it doesnt look like our cuts"): his skin along
    // both lips torn into tags that stand up or hang in, strings of meat across and torn off, lumps of it and of fat thrown up on the edges, chips
    // of bone where it went through one. What stands past the edges goes into m (Stands), what lies in the cut into the pit.
    private void Chewed(TornHead.Part m, TornHead.Part pit, Side[] sides, V3[] mid, V3[] run, float[] fh, float[] fat, int bones, bool ribs, float sd, bool ripped = false)
    {
        // (ripped: his skin pulled apart, not sawn: long strings of meat and pale sinew across it, few tags, no chips of bone)
        int nS = mid.Length, every = ripped ? 2 : 3;
        for (int j = 3; j < nS - 3; j += every)
        {
            // (each place its own: the same wound as it is made anew, longer or deeper)
            var rnd = new Random((int)(sd * 7919f) + j * 104729);
            float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            for (int si = 0; si < 2; si++)
            {
                var e = sides[si]; var o = sides[1 - si];
                float wide = e.Re[j] + o.Re[j];
                if (e.Open[j] || e.Re[j] < 0.0016f || !(fh[j] > 0.004f)) { _ = F(0f, 1f); continue; }
                V3 n = e.Ne[j], out1 = Unit(e.Pe[j] - mid[j]), al = run[j];      // (off his skin; away from the cut; along it)
                out1 = Unit(out1 - n * Dot(out1, n));
                var w = e.We[j];
                double what = rnd.NextDouble();
                if (ripped) what = what < 0.22 ? 0.2 : what < 0.86 ? 0.6 : 0.8;
                if (what < 0.50)
                {
                    // a tag of his skin: up and over the lip, or hanging into the cut
                    float len = F(0.0035f, 0.0075f) + 0.0065f * Sq(F(0f, 1f)), lean = F(-0.8f, 1f) < 0f ? F(-1f, -0.3f) : F(0.1f, 1f);
                    const int K = 6;
                    var path = new V3[K]; var up = new V3[K]; var ws = new V4[K];
                    V3 p = e.Pe[j] - n * 0.0014f + out1 * 0.0012f, way = Unit(n * F(0.7f, 1f) + al * F(-0.6f, 0.6f));
                    for (int k = 0; k < K; k++)
                    {
                        path[k] = p; ws[k] = w; up[k] = Unit(out1 * lean + n * 0.4f);
                        way = Unit(way + out1 * (lean * 0.34f) - n * (0.16f * k * MathF.Abs(lean)));
                        p += way * (len / (K - 1f));
                    }
                    int from = m.P.Count;
                    Tongue(m, path, up, F(0.0016f, 0.0046f), F(0.0007f, 0.0013f), ws, sd + j);
                    for (int q = from; q < m.P.Count; q++) { m.Uv[q] = new V2(1f, 0.0008f); m.H[q] = 0.02f; }
                    GashBits++;
                }
                else if (what < 0.74)
                {
                    // a string of meat: across it, sagging; or torn off, its end hanging in
                    bool across = !o.Open[j] && o.Re[j] > 0.0016f && rnd.NextDouble() < (ripped ? 0.82 : 0.55);
                    float d0 = F(0.0025f, Math.Max(0.004f, fh[j] * 0.45f)), sag = F(0.003f, 0.009f);
                    V3 a = e.Pe[j] - n * d0 - out1 * (e.Re[j] * 0.10f), b = across ? o.Pe[Math.Clamp(j + rnd.Next(-4, 5), 0, nS - 1)] - n * (d0 + F(-0.002f, 0.003f)) : mid[j] - out1 * F(-0.2f, 0.5f) * e.Re[j] - n * Math.Min(d0 + F(0.006f, 0.014f), fh[j] * 0.9f);
                    var path = new V3[7];
                    for (int q = 0; q < 7; q++) { float t = q / 6f; path[q] = a + (b - a) * t - n * (sag * 4f * t * (1f - t)); }
                    int from = pit.P.Count;
                    Rope(pit, path, F(0.0005f, 0.0012f) + (ripped ? 0.0019f : 0.0010f) * Sq(F(0f, 1f)), !across, sd + j * 0.7f, 1f, new[] { w, w, w, w, w, w, w }, 0.9f);
                    Tag(pit, from, rnd.NextDouble() < (ripped ? 0.45 : 0.3) ? 5f : 2.3f, al, 0.004f);
                    GashBits++;
                }
                else if (what < 0.93)
                {
                    // a lump: thrown up on the lip, or lying in the cut
                    float r = 0.0011f + 0.0028f * Sq(F(0f, 1f));
                    bool on = rnd.NextDouble() < 0.45;
                    if (on) Bit(m, e.Pe[j] + out1 * F(-0.001f, 0.0045f) + n * (r * 0.35f), al, n, r * F(1f, 1.8f), r * 0.75f, r, w, 1f, 0.0006f, sd + j * 1.3f, false);
                    else Bit(pit, mid[j] + out1 * (e.Re[j] * F(0.1f, 0.7f)) - n * (fh[j] * F(0.35f, 0.85f)), al, n, r * F(1.2f, 2f), r, r * 1.2f, w, 1f, rnd.NextDouble() < 0.35 ? 1f : F(2.2f, 3.1f), sd + j * 1.3f, true);
                    GashBits++;
                }
                else if (fh[j] > 0.022f && (ribs || bones > 0))
                {
                    // a chip of bone, sticking in its edge
                    float l = F(0.004f, 0.010f), r = F(0.0008f, 0.0018f);
                    V3 p = e.Pe[j] - n * F(0.001f, 0.006f) - out1 * (e.Re[j] * 0.25f), way = Unit(n * F(0.1f, 0.8f) + al * F(-1f, 1f) + out1 * F(-0.5f, 0.3f)), q2 = Unit(Cross(way, out1));
                    int from = pit.P.Count;
                    Bar(pit, new[] { p - way * (l * 0.5f), p, p + way * (l * 0.5f) }, new[] { q2, q2, q2 }, r, r * 2f, true, true, rnd, sd + j, new[] { w, w, w }, 0.3f, 0.7f);
                    Tag(pit, from, -1f, al, 0.004f);
                    GashBits++;
                }
            }
        }
    }
    // (169) What a scalpel lays open (owner: "should also show more fat/be as gruesome as the saw (though it should be a cleaner cut)"): his skin cut
    // clean, under it lobules of fat swelling out of both walls, thin pale strings between them, small vessels cut through, blood lying at the bottom.
    // Nothing torn on his skin.
    private void Fatty(TornHead.Part m, TornHead.Part pit, Side[] sides, V3[] mid, V3[] run, float[] fh, float[] fat, float sd)
    {
        int nS = mid.Length;
        for (int j = 2; j < nS - 2; j += 2)
        {
            var rnd = new Random((int)(sd * 7919f) + j * 104729);
            float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            for (int si = 0; si < 2; si++)
            {
                var e = sides[si]; var o = sides[1 - si];
                float what = F(0f, 1f), re = e.Re[j];
                if (e.Open[j] || re < 0.0014f || !(fh[j] > DermD + 0.0015f)) continue;
                V3 n = e.Ne[j], out1 = Unit(e.Pe[j] - mid[j]), al = run[j];
                out1 = Unit(out1 - n * Dot(out1, n));
                var w = e.We[j];
                float fe = Math.Min(DermD + fat[j], fh[j]);
                V3 Wall(float d) => e.Pe[j] - n * d - out1 * (re * MathF.Pow(Math.Clamp(d / fh[j], 0f, 1f), 1.8f) * 0.95f);
                if (what < 0.62f)
                {
                    // a lobule of fat, half in the wall
                    float r = Math.Min(0.0013f + 0.0022f * Sq(F(0f, 1f)), 0.0007f + re * 0.42f), d = F(DermD + r * 0.8f, Math.Max(DermD + r, fe - r * 0.4f));
                    Bit(pit, Wall(d) - out1 * (r * F(0.1f, 0.5f)), al, n, r * F(1f, 1.7f), r * F(0.8f, 1f), r * F(0.7f, 1f), w, 1f, F(0.70f, 0.80f), sd + j * 1.3f + si, true);
                    GashBits++;
                }
                else if (what < 0.68f)
                {
                    // a small vessel cut through: a dark bead of blood out of the wall
                    float r = F(0.0006f, 0.0012f);
                    Bit(pit, Wall(F(DermD, fe)), al, n, r, r, r, w, 1f, 4f, sd + j * 1.9f, true);
                    GashBits++;
                }
                else if (what < 0.76f && fh[j] > 0.006f)
                {
                    // clotted blood and a crumb of fat at the bottom
                    float r = Math.Min(F(0.0012f, 0.0026f), re * 0.6f);
                    Bit(pit, mid[j] + out1 * (re * F(0f, 0.4f)) - n * (fh[j] - r * 0.5f), al, n, r * F(1.2f, 2.2f), r, r * 0.8f, w, 1f, rnd.NextDouble() < 0.7 ? 4f : 1f, sd + j * 2.3f, true);
                    GashBits++;
                }
                else if (what < 0.82f && si == 0 && !o.Open[j] && o.Re[j] > 0.0018f)
                {
                    // a thin pale string of what holds his fat together, across it
                    float d0 = F(DermD + 0.001f, Math.Max(DermD + 0.002f, fh[j] * 0.55f));
                    V3 a = Wall(d0), b = o.Pe[Math.Clamp(j + rnd.Next(-5, 6), 0, nS - 1)] - n * F(d0 * 0.7f, d0 * 1.2f), sag = n * F(0.0008f, 0.003f);
                    var path = new V3[7];
                    for (int q = 0; q < 7; q++) { float t = q / 6f; path[q] = a + (b - a) * t - sag * (4f * t * (1f - t)); }
                    int from = pit.P.Count;
                    Rope(pit, path, F(0.0003f, 0.0007f), false, sd + j * 0.7f, 1f, new[] { w, w, w, w, w, w, w }, 0.9f);
                    Tag(pit, from, 5f, al, 0.004f);
                    GashBits++;
                }
            }
        }
    }
    // a small torn lump
    private static void Bit(TornHead.Part to, V3 p, V3 x, V3 n, float a, float b, float c, V4 w, float kind, float layer, float sd, bool inPit)
    {
        const int Sides = 13, Rings = 10;
        V3 z = Unit(Cross(x, n)), y = Cross(z, x);
        int start = to.P.Count;
        to.Bend = w;
        var ring = new int[Sides * Rings];
        for (int i = 0; i < Sides; i++)
            for (int k = 0; k < Rings; k++)
            {
                float f = -6.2831853f * i / Sides, t = 3.1415927f * k / (Rings - 1), st = MathF.Sin(t);
                var d = new V3(MathF.Cos(t), st * MathF.Cos(f), st * MathF.Sin(f));
                float r = 0.60f + 0.80f * Noise(d * 1.7f + new V3(sd, 0f, 0f)) + 0.75f * (Noise(d * 3.4f + new V3(0f, sd, 0f)) - 0.5f);
                ring[i * Rings + k] = to.Add(p + x * (d.x * a * r) + y * (d.y * b * r) + z * (d.z * c * r), kind, layer, 0f, 1f);
            }
        TornHead.Sheet(to, ring, Sides, Rings, null, true);
        OneNormal(to, ring, 0, Rings); OneNormal(to, ring, Rings - 1, Rings);
        if (inPit) Tag(to, start, layer, x, 0.006f);
        else for (int q = start; q < to.P.Count; q++) to.H[q] = 0.02f;
    }
}
}
