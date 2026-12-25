using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// (91) His jaw broken loose (FlowCore.Jaw.cs; owner's pick, with the peeled skin). The game has no jaw in his skin to take off,
/// and one flat cut can't take it alone. So the game's press pushes his lower face in (a caved-in head's dent, Cave.Jaw: deep from
/// under his lip down to the bottom of his head), and over that dent lies a sheet of ours, laid as a caved-in head's is
/// (FleshOpen.Cave.cs): his skin round it (bruised and bloody, going on into his own), the torn edge of what is left (his lip above,
/// meat round the sides and under), in it the roof of his mouth and his throat (wet lining, dark going down) and torn meat under
/// that. His upper teeth hang out from under his lip. What came off is a third mesh: his chin and lower lip as they were (outside),
/// torn meat inside it and round its edge, his lower teeth standing up off it and his tongue in it. FlowCore hangs that off his
/// face on two joints and strings of sinew. All on the lattice of FleshOpen.cs (u round him, v up him), the notch's middle at the
/// lattice's middle. No pit: nothing of the game's is left in the notch to hide, the press took it in.
/// </summary>
internal sealed partial class FleshOpen
{
    public bool Jaw;                                         // (Why 6 too: the jaw's dent is a Cave with Jaw set)
    public float JawUw, JawHh;                               // the notch: half width round him, half height (m)
    public float JawMissing;                                 // share of his teeth knocked out before
    public int JawTeeth, JawLower;                           // teeth made: his upper ones (in the sheet), the lower ones (on the piece)
    public V3 JawHingeA, JawHingeB, JawLo, JawHi, JawMid;    // the piece: where it hangs from, its box, its middle (the lattice's space)
    public bool JawPieceToo = true;                          // (made anew once it hangs: only his face)
    public V3 JawBoxC, JawBoxS, JawBoxX, JawBoxY, JawBoxZ;   // .. a box round it as it lies: middle, size along its own ways (across, up, out)
    // (93) .. what it touches things with: a box round his chin and one along each side (one box round all of the U stood far out
    // past it, so it could never lie against his face)
    public readonly List<(V3 C, V3 S, V3 X, V3 Y, V3 Z)> JawBoxes = new();
    public readonly List<V3> JawEdge = new(), JawInner = new();      // on the piece, matching EdgeAt and FloorAt: strings go between them

    private float jawRag;

    // How far inside the notch a place is (m; < 0: outside it, that far). A rounded box: its top his upper lip's line (torn
    // nearly even), ragged round the rest, the same where it was each time it is made (U0, V0, s1).
    private float JawGap(float u, float v)
    {
        float x = MathF.Abs(u - cu), y = v - cv, rc = 0.42f * Math.Min(JawUw, JawHh);
        float px = x - (JawUw - rc), py = MathF.Abs(y) - (JawHh - rc);
        float g = rc - (MathF.Sqrt(Math.Max(px, 0f) * Math.Max(px, 0f) + Math.Max(py, 0f) * Math.Max(py, 0f)) + Math.Min(Math.Max(px, py), 0f));
        if (g < -0.008f) return g;
        float p = u + U0, q = v + V0, amp = jawRag + (0.0011f - jawRag) * Step01(0.35f * JawHh, 0.75f * JawHh, y);
        return g + amp * (0.85f * (Noise(new V3(p * 110f, q * 110f, s1 + 3f)) - 0.5f) + 0.45f * (Noise(new V3(p * 280f, q * 280f, s1 + 8f)) - 0.5f));
    }
    // how far out its edge is from the middle along (du, dv) (a unit way)
    private float JawR(float du, float dv)
    {
        float lo = 0f, hi = MathF.Sqrt(JawUw * JawUw + JawHh * JawHh) + 0.012f;
        for (int it = 0; it < 22; it++) { float x = (lo + hi) * 0.5f; if (JawGap(cu + du * x, cv + dv * x) > 0f) lo = x; else hi = x; }
        return (lo + hi) * 0.5f;
    }
    // its top (his lip) at u
    private float JawTop(float u)
    {
        float lo = cv, hi = cv + JawHh + 0.012f;
        for (int it = 0; it < 20; it++) { float x = (lo + hi) * 0.5f; if (JawGap(u, x) > 0f) lo = x; else hi = x; }
        return (lo + hi) * 0.5f;
    }

    public (TornHead.Part Stands, TornHead.Part Pit, TornHead.Part Piece) MakeJaw(float seed)
    {
        var m = new TornHead.Part { Bends = true };
        var none = new TornHead.Part { Bends = true };       // (Shade looks at a pit: there is none)
        s1 = seed * 41f + 5f;
        EdgeAt.Clear(); EdgeW.Clear(); FloorAt.Clear();
        // (as MakeCave: normals off the lattice if his skin wasn't read, and which way round it goes)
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
        crk.Clear(); burst = 0f; bu = bv = 0f;
        var rnd = new Random((int)(seed * 77731f) + 17);
        float Fr(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
        jawRag = Fr(0.0018f, 0.0030f);
        var game = (float[])D.Clone();
        // (96: away from the gap his skin lies over the dent as on a caved head: where the caves' sheet meets this one they lay up to
        // a centimetre apart, and its skirt stood there as a ledge; the gap itself as deep and steep as before)
        Drape(false, true);
        var asCave = (float[])D.Clone();
        Array.Copy(game, D, D.Length);
        Drape(true);
        for (int k = 0; k < G * G; k++)
        {
            float u = ((k % G) / (G - 1f) * 2f - 1f) * Hu, v = ((k / G) / (G - 1f) * 2f - 1f) * Hv;
            float w = Step01(-0.014f, -0.003f, JawGap(u, v));
            D[k] = asCave[k] + (D[k] - asCave[k]) * w;
        }
        Skin(cu, cv, out V3 n0, out _, out _);
        Out = n0;
        At = Dented(cu, cv, n0, out _);
        V3 across = Cross(Up, Out);
        side1 = Unit(Dot(across, across) > 0.02f ? across : E2 - Out * Dot(E2, Out));
        side2 = Cross(Out, side1);
        // (Reaches: our skin goes out past the notch's corners at least, and past all of the game's dent)
        CaveA = JawUw * 1.2f + 0.008f; CaveB = JawHh * 1.25f + 0.008f;
        Mean = MathF.Sqrt(JawUw * JawHh);
        for (int i = 0; i < Round; i++) { float az = 6.2831853f * i / Round; rim[i] = JawR(MathF.Cos(az), MathF.Sin(az)); }
        Deepest = CaveDeep;
        Thick = R0 * 1.8f;
        Floor = Math.Max(0.012f, CaveDeep * 0.8f);

        // ---------------------------------------------------------------- the sheet over the dent
        const int NS = 132, NR = 38;
        const float Lift = 0.0012f;
        // (how far the game's own dent goes, not ours over it: ours lies shallower, and its see-through edge lay on the game's dent)
        var ours = (float[])D.Clone();
        Array.Copy(game, D, D.Length);
        var reach = Reaches(NS);
        Array.Copy(ours, D, D.Length);
        { float wide = 0f; foreach (float x in reach) wide += x / NS; CaveReach = wide; }
        if (Edge) return (null, null, null);
        int all = NS * NR;
        var ok = new bool[all];
        var pu = new float[all]; var pv = new float[all]; var gp = new float[all]; var St = new float[all]; var Dp = new float[all]; var Hh = new float[all]; var Gd = new float[all];
        var P = new V3[all]; var Nn = new V3[all]; var Sh = new V3[all]; var Skm = new V3[all]; var Wt = new V4[all];
        Parallel.For(0, NS, i =>
        {
            float az = 6.2831853f * i / NS, ca = MathF.Cos(az), sa = MathF.Sin(az), Rs = reach[i];
            for (int r = 0; r < NR; r++)
            {
                int q = i * NR + r;
                float f = MathF.Pow(1f - r / (NR - 1f), 1.1f), u = cu + ca * hand * Rs * f, v = cv + sa * Rs * f;
                if (MathF.Abs(u) > Hu * 0.985f || MathF.Abs(v) > Hv * 0.985f) continue;
                Cell(u, v, out int c, out float fx, out float fy);
                if (Seen > 0.35f && Mix(this.F, c, fx, fy) > 0.5f) continue;      // (none of his head's skin there)
                ok[q] = true;
                pu[q] = u; pv[q] = v;
                gp[q] = JawGap(u, v);
                V3 s = Skin(u, v, out V3 ns, out V4 w, out _), p = Dented(u, v, ns, out V3 nd);
                P[q] = p + nd * Lift; Nn[q] = nd;
                Sh[q] = s + ns * Lift - P[q];                // (before it opens: where his skin was)
                Hh[q] = Math.Max(0f, (1f - f) * Rs);
                Skm[q] = MapAt(u, v); Wt[q] = w;
                St[q] = Math.Clamp((1f / Math.Max(Dot(nd, ns), 0.25f) - 1.10f) / 0.75f, 0f, 1f);
                Dp[q] = Deep(u, v);
                // (93: how deep the game draws its dent here, for the seam: where it is shallow his own skin shows through ours, as on a
                // caved head (92). Without it our skin went on to a ring round the gap: owner, "there's an outline around it")
                Gd[q] = 1e-6f + 0.01f * Math.Clamp(Mix(game, c, fx, fy) - Mix(L, c, fx, fy), 0f, 0.098f);
            }
        });
        // which part of it a triangle is: 0 his skin, 1 torn meat, 2 the lining of his mouth (roof, throat; the sides and under are meat)
        int Zone(float u, float v)
        {
            float g = JawGap(u, v);
            if (g <= 0f) return 0;
            return Lining(u, v, g) > 0f ? 2 : 1;
        }
        // (94) how far (m) a place in the gap lies on the lining's side of where the torn meat gives way to it (< 0: meat). Kept per
        // point (H), so the shader makes the change per pixel: by triangles, on the dent's steep walls (long thin ones), it was a comb of
        // spikes, and bits of meat stood about in the lining like flakes (owner: "the texture where his jaw is missing doesn't look good")
        float Lining(float u, float v, float g)
        {
            float band = 0.0045f + 0.003f * Noise(new V3((u + U0) * 60f, (v + V0) * 60f, s1 + 31f));
            float y = (v - cv) / JawHh, x = (u - cu) / JawUw;
            float line = -0.30f + 0.45f * (Noise(new V3((u + U0) * 45f, (v + V0) * 45f, s1 + 37f)) - 0.5f) + 0.40f * x * x;
            return Math.Min(g - band, (y - line) * JawHh);
        }
        var vid = new int[all * 3];
        Array.Fill(vid, -1);
        var qOfVert = new List<int>();
        int vFirst = m.P.Count;
        int Vert(int q, int zone)
        {
            int key = q * 3 + zone;
            if (vid[key] >= 0) return vid[key];
            m.Bend = Wt[q];
            float g = gp[q];
            int id;
            if (zone == 0)
            {
                id = m.Add(P[q], 0.4f * St[q], Math.Max(0f, -g), Gd[q], 1f);
                m.Shut[id] = Sh[q]; m.H[id] = Hh[q]; m.Sk[id] = Skm[q];
            }
            else
            {
                // (94: meat and lining one kind, 8.6, the gap's inside (CarlFlowTorn.cginc): edge = how deep in (darker down his throat),
                // H = 0.10 m + Lining: which of them it is, per pixel)
                id = m.Add(P[q], 8.6f, Math.Max(0f, 0.35f * Math.Max(g, 0f) + 0.6f * Dp[q]), 0f, zone == 1 ? 0.9f : 0.8f);
                m.H[id] = 0.10f + Math.Clamp(Lining(pu[q], pv[q], Math.Max(g, 0f)), -0.03f, 0.03f);
            }
            m.N[id] = Nn[q];
            qOfVert.Add(q);
            return vid[key] = id;
        }
        int sheetT0 = m.T.Count;
        var inner = new List<(int A, int B, int C, int Z)>();
        void Tri(int a, int b, int c)
        {
            if (!ok[a] || !ok[b] || !ok[c]) return;
            // (only none at all: the ring round its middle is ~2 mm across, and its triangles left out were a pinhole there, bench)
            if (Cross(P[b] - P[a], P[c] - P[a]).sqrMagnitude < 1e-22f) return;
            int z = Zone((pu[a] + pu[b] + pu[c]) / 3f, (pv[a] + pv[b] + pv[c]) / 3f);
            if (z == 0) { m.T.Add(Vert(a, 0)); m.T.Add(Vert(b, 0)); m.T.Add(Vert(c, 0)); }
            else inner.Add((a, b, c, z));
        }
        for (int i = 0; i < NS; i++)
        {
            int i1 = (i + 1) % NS;
            for (int r = 0; r + 1 < NR; r++) { int a = i * NR + r, b = i1 * NR + r, c = i * NR + r + 1, d = i1 * NR + r + 1; Tri(a, b, c); Tri(b, d, c); }
        }
        // (its outer edge goes on into his skin; the edge round the notch is its lip, not that)
        m.FromOuterEdge(sheetT0, m.T.Count, 0.0045f);
        LeaveTheirs(m, sheetT0, v => (pu[qOfVert[v - vFirst]], pv[qOfVert[v - vFirst]]));
        foreach (var (a, b, c, z) in inner) { m.T.Add(Vert(a, z)); m.T.Add(Vert(b, z)); m.T.Add(Vert(c, z)); }

        // how much light gets in there (as for a hole torn open): the map of heights, from the sheet and his skin
        half = 0.02f;
        for (int i = 0; i < NS; i++) { int q = i * NR; if (!ok[q]) continue; Lay(P[q], out float la, out float lb); half = Math.Max(half, Math.Max(MathF.Abs(la), MathF.Abs(lb))); }
        half += 0.012f;
        high = new float[Hn * Hn];
        Array.Fill(high, 99f);
        Onto(m, 0, m.T.Count);
        {
            var his = new float[Hn * Hn];
            Array.Fill(his, 99f);
            for (int j = 0; j + 1 < G; j++)
                for (int i = 0; i + 1 < G; i++)
                {
                    int a = j * G + i;
                    if (Dot(In[a], Out) > -0.1f) continue;
                    V3 p0 = S[a] + In[a] * D[a], p1 = S[a + 1] + In[a + 1] * D[a + 1], p2 = S[a + G] + In[a + G] * D[a + G], p3 = S[a + G + 1] + In[a + G + 1] * D[a + G + 1];
                    Into(his, p0, p1, p2); Into(his, p1, p3, p2);
                }
            for (int c = 0; c < high.Length; c++) if (high[c] > 90f) high[c] = his[c];
        }

        // ---------------------------------------------------------------- his upper teeth, out from under his lip
        JawTeeth = Teeth(m, rnd, true, 0f);
        Shade(none, m);

        // ---- for blood: places round its edge (it drips from the sides and under) and inside it
        for (int i = 0; i < 16; i++)
        {
            float az = 6.2831853f * (i + 0.5f) / 16f, du = MathF.Cos(az) * hand, dv = MathF.Sin(az);
            float re = JawR(du, dv) - 0.0015f, eu = cu + du * re, ev = cv + dv * re, fu = cu + du * re * 0.4f, fv = cv + dv * re * 0.4f;
            Skin(eu, ev, out V3 ens, out V4 ew, out _);
            V3 ep = Dented(eu, ev, ens, out V3 end) + end * Lift;
            Skin(fu, fv, out V3 fns, out _, out _);
            EdgeAt.Add(ep); EdgeW.Add(ew); FloorAt.Add(Dented(fu, fv, fns, out _));
            if (dv < 0.3f) m.Tips.Add(ep);
        }
        if (m.Tips.Count == 0) m.Tips.Add(At);

        // ---------------------------------------------------------------- what came off
        var piece = JawPieceToo ? JawPiece(rnd) : null;
        TornHead.Finish(m);
        if (piece != null) TornHead.Finish(piece);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null;
        return (m, null, piece);
    }

    // ---------------------------------------------------------------- teeth

    // incisor, the one beside it, canine, two premolars, a molar: across (m) and crown (m), upper and lower; front to back (half, m)
    private static readonly float[] upW = { 0.0086f, 0.0066f, 0.0077f, 0.0071f, 0.0068f, 0.0100f }, upL = { 0.0102f, 0.0090f, 0.0108f, 0.0082f, 0.0078f, 0.0070f };
    private static readonly float[] loW = { 0.0054f, 0.0060f, 0.0070f, 0.0071f, 0.0073f }, loL = { 0.0088f, 0.0088f, 0.0102f, 0.0082f, 0.0078f };
    private static readonly float[] toothD = { 0.0034f, 0.0031f, 0.0040f, 0.0043f, 0.0045f, 0.0052f };
    // (how wide and thick each ring is from its root to its end: a front tooth thins to an edge, a canine to a point, the back ones stay blunt)
    private static readonly float[] frontWf = { 0.80f, 0.92f, 1.00f, 1.00f, 0.97f, 0.92f }, frontDf = { 0.95f, 0.90f, 0.75f, 0.52f, 0.32f, 0.16f };
    private static readonly float[] fangWf = { 0.85f, 0.95f, 1.00f, 0.88f, 0.58f, 0.14f }, fangDf = { 0.95f, 0.95f, 0.90f, 0.75f, 0.52f, 0.18f };
    private static readonly float[] backWf = { 0.85f, 0.95f, 1.00f, 1.00f, 0.95f, 0.72f }, backDf = { 0.85f, 0.95f, 1.00f, 1.00f, 0.92f, 0.62f };
    private static readonly float[] toothZ = { 0f, 0.22f, 0.45f, 0.68f, 0.86f, 1f };
    private const int Lv0 = 6;                               // (rings a tooth has: toothZ, the Df tables)

    // A row of teeth along an arch under the notch's top: upper, his own, hanging down from under his lip in front of the sheet
    // (pulled out towards his lip where the dent is too shallow behind them); else the piece's, standing up off its rim (thick: how
    // thick it is there). The back ones go in deeper, round the arch. How many were made.
    private int Teeth(TornHead.Part m, Random rnd, bool upper, float thick)
    {
        float Fr(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
        var ws = upper ? upW : loW; var ls = upper ? upL : loL;
        // (the lower ones stay in the piece's own flesh: it is only the front of his jaw)
        float x1 = Math.Min(0.62f * JawUw, 0.034f), back = upper ? 0.016f : 0.002f, d0 = upper ? 0.0042f : 0.42f * thick;
        float Dee(float x) => d0 + back * MathF.Pow(Math.Clamp(x / x1, 0f, 1f), 2.2f);
        const int Steps = 120;
        var arc = new float[Steps + 1];
        for (int i = 1; i <= Steps; i++) { float xa = x1 * (i - 1) / Steps, xb = x1 * i / Steps, dd = Dee(xb) - Dee(xa); arc[i] = arc[i - 1] + MathF.Sqrt((xb - xa) * (xb - xa) + dd * dd); }
        float sum = 0f;
        foreach (float x in ws) sum += x;
        float k = Math.Min(1.08f, arc[Steps] / sum);
        int made = 0;
        for (int side = 0; side < 2; side++)
        {
            float sd = side == 0 ? -1f : 1f, along = 0f;
            for (int t = 0; t < ws.Length; t++)
            {
                float w = ws[t] * k, mid = along + w * 0.5f;
                along += w;
                // (all its chances drawn first: made anew, the others stay as they were whatever is left out)
                double miss = rnd.NextDouble(), brk = rnd.NextDouble();
                float lj = Fr(0.88f, 1.10f), bj = Fr(0.45f, 0.75f), turn = Fr(-0.12f, 0.12f);
                if (miss < JawMissing) continue;             // (knocked out before)
                int at = 1;
                while (at < Steps && arc[at] < mid) at++;
                float xm = x1 * (at - 1 + Math.Clamp((mid - arc[at - 1]) / Math.Max(arc[at] - arc[at - 1], 1e-7f), 0f, 1f)) / Steps;
                float u = cu + sd * xm, inset = Dee(xm), vE = JawTop(u), len = ls[t] * k * lj;
                bool broken = brk < (upper ? 0.14 : 0.10);
                if (broken) len *= bj;
                float v0, v1, gumZ;
                if (upper)
                {
                    // (the front of its end out in the open, in front of our sheet; the front of its root behind his lip and our sheet,
                    // raised till it is; between, it goes into our sheet: his gum. Under his lip our sheet goes in no steeper than the
                    // game's dent lets it (Drape(true)): pulled out towards his lip where that is shallow)
                    v1 = vE - len;
                    var dfs = t <= 1 ? frontDf : t == 2 ? fangDf : backDf;
                    float hdT = toothD[t] * k;
                    inset = Math.Min(inset, Deep(u, v1 + 0.002f) - 0.001f + hdT * dfs[Lv0 - 1]);
                    float rootFront = inset - hdT * dfs[0];
                    if (rootFront < 0.0005f) continue;       // (no room: it would stand out of his face)
                    v0 = vE + 0.0025f;
                    while (v0 < vE + 0.010f && Deep(u, v0) > rootFront - 0.0005f) v0 += 0.001f;
                    if (Deep(u, v0) > rootFront - 0.0005f) continue;
                    // (where its front comes out of our sheet: his gum, blood round it)
                    gumZ = 1f;
                    for (int s = 0; s <= 16; s++)
                    {
                        float z = s / 16f, li = z * (Lv0 - 1);
                        int l0 = Math.Min((int)li, Lv0 - 2);
                        float dz = dfs[l0] + (dfs[l0 + 1] - dfs[l0]) * (li - l0);
                        if (Deep(u, v0 + (v1 - v0) * z) > inset - hdT * dz) { gumZ = z; break; }
                    }
                    if (gumZ > 0.85f) continue;              // (hardly any of it would show)
                }
                else { v0 = vE - 0.006f; v1 = vE - 0.006f + len; gumZ = 0.0055f / len; }
                Tooth(m, u, v0, v1, inset, w * 0.5f, toothD[t] * k, t, upper, broken, turn, gumZ);
                made++;
            }
        }
        return made;
    }

    // One tooth: from its root at v0 to its end at v1 (along his skin as it was, at u), inset under it; hw, hd: half across and
    // half front to back; gumZ: where along it the gum is (0..1). Eight round, six rings, closed at its end (CarlFlowTorn kind 7:
    // edge = how far past the gum, m).
    private void Tooth(TornHead.Part m, float u, float v0, float v1, float inset, float hw, float hd, int type, bool upper, bool broken, float turn, float gumZ)
    {
        const int Ring = 8, Lv = 6;
        var wf = type <= 1 ? frontWf : type == 2 ? fangWf : backWf;
        var df = type <= 1 ? frontDf : type == 2 ? fangDf : backDf;
        Skin(u, v0, out _, out V4 w0, out _);
        m.Bend = w0;
        var id = new int[Ring * Lv];
        V3 tipC = default, tipD = new V3(0f, 1f, 0f);
        float len = MathF.Abs(v1 - v0), ct = MathF.Cos(turn), st = MathF.Sin(turn);
        for (int l = 0; l < Lv; l++)
        {
            float z = toothZ[l], v = v0 + (v1 - v0) * z;
            // (the front ones lean out a little towards their edge)
            float ins = inset - (type <= 2 && upper ? 0.0012f * z : 0f);
            V3 c = Under(u, v, ins), c2 = Under(u, v + (v1 - v0) * 0.02f, ins);
            Skin(u, v, out V3 ns, out _, out _);
            V3 d = Unit(c2 - c), o = Unit(ns - d * Dot(ns, d)), sAx = Cross(o, d);
            // (turned a little in its socket)
            V3 sx = sAx * ct + o * st, ox = o * ct - sAx * st;
            float wl = wf[l], dl = df[l];
            if (broken && l == Lv - 1) { wl = wf[l - 1] * 0.92f; dl = df[l - 1] * 0.92f; }      // (snapped off: a stump, no edge or point)
            for (int i = 0; i < Ring; i++)
            {
                float th = 6.2831853f * (i + 0.5f) / Ring, cs = MathF.Cos(th), sn = MathF.Sin(th);
                float x = MathF.Sign(cs) * MathF.Pow(MathF.Abs(cs), 0.7f), y = MathF.Sign(sn) * MathF.Pow(MathF.Abs(sn), 0.7f);
                int q = id[i * Lv + l] = m.Add(c + sx * (hw * wl * x) + ox * (hd * dl * y), 7f, Math.Max(0f, (z - gumZ) * len), 0f, 0.85f);
                m.H[q] = 0.05f;
            }
            if (l == Lv - 1) { tipC = c; tipD = d; }
        }
        TornHead.Sheet(m, id, Ring, Lv, null, true);
        int tip = m.Add(tipC + tipD * (broken ? 0.0003f : 0.0009f), 7f, Math.Max(0f, (1f - gumZ) * len), 0f, 0.85f);
        m.H[tip] = 0.05f;
        for (int i = 0; i < Ring; i++) JawTri(m, id[i * Lv + Lv - 1], id[((i + 1) % Ring) * Lv + Lv - 1], tip);
    }
    private static void JawTri(TornHead.Part m, int a, int b, int c)
    {
        m.T.Add(a); m.T.Add(b); m.T.Add(c);
        V3 f = Cross(m.P[b] - m.P[a], m.P[c] - m.P[a]);
        m.N[a] = m.N[a] + f; m.N[b] = m.N[b] + f; m.N[c] = m.N[c] + f;
    }

    // ---------------------------------------------------------------- the piece: his lower jaw

    // (93) Owner: "the jaw looks pretty unrealistic, it's just a flap of flesh, it should look like an actual jaw and be pretty
    // gruesome". What came off is a solid now: one distance field (JawParts) made a mesh (JawNet), each point what the nearest of
    // its parts is:
    //  - the bone: a U round under his mouth, its front ~1.5 cm under his chin following his face as far round as the gap, its
    //    sides going back under his cheeks and in; rounded below, narrow along the teeth. Each side snapped off before its corner
    //    (broken, spongy), or whole to it with a broken stub of the part that goes up towards his ear;
    //  - his gums and lower teeth in a full arch (only where the bone still is): some broken, some knocked loose, some gone;
    //  - his chin and lower lip over its front: his skin outside as far as the gap in his face goes (so it fits where it came from),
    //    the lip slack and often split; past the gap's sides torn muscle, thin and lumpy, the bone bare in patches, lumps of meat
    //    round its broken ends;
    //  - his tongue lying in the U, its root torn off, on the torn floor of his mouth.
    private sealed class JawBuild
    {
        public V3 O, X, Y, Z;                                // its frame: his middle at the gap's height; across, up him, out to the gap
        public float Top, Crest, Hb, Half, MaxX;             // his mouth's line, the bone's upper edge at his chin, its height there; half the arch's length, how far out its ends are
        public readonly List<float> Px = new(), Pz = new(), Pl = new();      // the middle of the bone round one half of the arch (x >= 0), and 3 cm on past its end; arc length
        public readonly float[] Cut = new float[2], Slant = new float[2], RamLen = new float[2];
        public readonly bool[] Ramus = new bool[2];          // that side whole to its corner, with the stub going up
        public readonly float[] RamFull = new float[2];      // .. from its bottom to where it broke
        public V3 RamBase, RamUp, RamW;                      // (the +x side's, at its bottom; the other is its mirror)
        public readonly List<V3> Lip = new(); public readonly List<float> LipR = new();
        public V3 TgC, TgA, TgN, TgB; public float TgRa, TgRt, TgRb, TgCut;
        public float FloorTear;
        public readonly List<(V3 C, V3 R)> Lumps = new();
        public float[] Rm;                                   // his skin's distance from his middle at each place of the lattice
        public float S1;
    }
    private JawBuild jb;
    private struct JawHere
    {
        public float Bone, Body, End, RamBox, RamEnd, Soft, SoftRam, SoftBody, Lip, Tongue, TongueE, TongueCut, TongueZ, Floor, FloorY, Lump;
        public float S, T, Vx, Vy, Gap, R, Rs, U, V;
        public int Side;
    }
    private float SecCrest(float s) => jb.Crest - 0.0028f * Math.Min(s, 1.1f) * Math.Min(s, 1.1f);
    private float SecHb(float s) => jb.Hb * (1f - 0.22f * Math.Min(s, 1f));
    private static float SecRb(float s) => 0.0058f + 0.0016f * (1f - Step01(0f, 0.3f, s)) - 0.0008f * Math.Min(s, 1f);
    private static float SecRt(float s) => 0.0034f + 0.0004f * Math.Min(s, 1f);

    // every part's distance at L (its frame), and where L is
    private JawHere JawParts(V3 L)
    {
        var b = jb;
        JawHere h = default;
        int side = L.x < 0f ? 1 : 0;
        h.Side = side;
        float ax = MathF.Abs(L.x), lz = L.z, ly = L.y;
        // the nearest place on the arch: how far along it, how far out of it (> 0: out of the U)
        float best = 1e9f, bt = 0f, bl = 0f;
        for (int i = 0; i + 1 < b.Px.Count; i++)
        {
            float x0 = b.Px[i], z0 = b.Pz[i], dx = b.Px[i + 1] - x0, dz = b.Pz[i + 1] - z0, ll = dx * dx + dz * dz;
            float k = Math.Clamp(((ax - x0) * dx + (lz - z0) * dz) / Math.Max(ll, 1e-12f), 0f, 1f);
            float ex = ax - x0 - dx * k, ez = lz - z0 - dz * k, d2 = ex * ex + ez * ez;
            if (d2 >= best) continue;
            best = d2;
            float l = MathF.Sqrt(ll);
            bt = (-ex * dz + ez * dx) / Math.Max(l, 1e-9f);
            bl = b.Pl[i] + l * k;
        }
        float s = bl / b.Half;
        h.S = s; h.T = bt;
        float crest = SecCrest(s), hb = SecHb(s), rb = SecRb(s), rt = SecRt(s);
        float y0 = crest - hb + rb, y1 = crest - rt;
        h.Body = UnevenCapsule(bt, ly - y0, rb, rt, Math.Max(y1 - y0, 1e-4f));
        // its end: snapped off ragged, or its corner (rounded, the stub going up from there)
        float past = bl - b.Half;
        if (b.Ramus[side]) h.End = past - 0.0035f;
        else
        {
            float jag = 0.0042f * (Noise(new V3(bt * 170f + side * 13f, ly * 170f, b.S1 + 61f)) - 0.5f) * 2f + 0.25f * b.Slant[side] * (ly - (y0 + y1) * 0.5f);
            h.End = past - b.Cut[side] - jag;
        }
        h.Bone = Math.Max(h.Body, h.End);
        h.RamBox = h.RamEnd = 9f;
        float softRam = 9f;
        if (b.Ramus[side])
        {
            // (the corner and the part going up from it: a plate 6 mm thick, 2.4 cm wide, tipped back; broken off above the teeth's
            // height; muscle torn on it, the bone bare in patches, none on the last 4-9 mm under the break)
            V3 q = new V3(ax, ly, lz) - b.RamBase;
            float a = Dot(q, b.RamUp), w = Dot(q, b.RamW), c = Dot(q, Cross(b.RamUp, b.RamW));
            float lo = -0.003f, hi = b.RamFull[side] + 0.008f;
            h.RamBox = RoundBox(new V3(c, a - (lo + hi) * 0.5f, w), new V3(0.0031f, (hi - lo) * 0.5f, 0.012f), 0.0024f);
            float jag2 = 0.0040f * (Noise(new V3(w * 170f, c * 170f, b.S1 + 71f + side * 5f)) - 0.5f) * 2f + 0.3f * b.Slant[side] * w;
            h.RamEnd = a - b.RamFull[side] - jag2;
            h.Bone = SMin(h.Bone, Math.Max(h.RamBox, h.RamEnd), 0.004f);
            float gR = 0.0035f + 0.0065f * Noise(L * 120f + new V3(b.S1, 7f, 3f)) - 0.0040f * Step01(0.58f, 0.74f, Noise(L * 90f + new V3(5f, b.S1, 1f)));
            softRam = Math.Max(h.RamBox - gR, h.RamEnd + 0.004f + 0.005f * Noise(new V3(w * 110f, c * 110f, b.S1 + 77f)));
        }
        // which way from the section's middle: out of the U, down, up
        float vx = bt, vy = ly - (y0 + y1) * 0.5f, vl = MathF.Sqrt(vx * vx + vy * vy) + 1e-5f;
        h.Vx = vx / vl; h.Vy = vy / vl;
        float wOut = Step01(-0.25f, 0.55f, h.Vx), wDown = Step01(0.15f, 0.75f, -h.Vy), wUp = Step01(0.25f, 0.85f, h.Vy);
        // where it was in him: in the gap (his chin, up to his skin) or past it (torn off his cheek)
        V3 wp = b.O + b.X * L.x + b.Y * L.y + b.Z * L.z;
        h.R = Round0(wp, out h.U, out h.V, out _, out _);
        Cell(h.U, h.V, out int ca, out float cx, out float cy);
        h.Rs = Mix(b.Rm, ca, cx, cy);
        h.Gap = JawGap(h.U, h.V);
        float inN = Step01(-0.004f, 0.002f, h.Gap);
        float torn = Math.Max(wOut, wDown) * (0.0005f + 0.0055f * Step01(0.30f, 0.72f, Noise(L * 140f + new V3(b.S1, 3f, 0f))) + 0.0015f * (Noise(L * 330f + new V3(0f, b.S1, 5f)) - 0.5f))
                   - 0.0024f * Step01(0.56f, 0.74f, Noise(L * 85f + new V3(7f, 0f, b.S1)));      // (the bone bare in patches)
        // (his chin out to his skin only below the bone's upper edge: above it his lower lip, with a groove behind it before his teeth.
        // All the way up it buried his front teeth)
        float below = 1f - Step01(crest - 0.0075f, crest + 0.0005f, ly);
        float grow = 0.0014f * (1f - wOut) + 0.0024f * wUp * (1f - 0.6f * wOut) + inN * 0.0185f * Math.Max(wOut, 0.8f * wDown) * below + (1f - inN) * torn;
        float meatEnd = b.Ramus[side] ? past - 0.0045f : past - b.Cut[side] + 0.003f + 0.006f * Noise(new V3(ly * 120f, bt * 120f, b.S1 + 81f + side));
        float skinB = h.R - h.Rs - 0.0004f;
        h.Soft = Math.Max(Math.Max(h.Body - grow, meatEnd), skinB);
        h.SoftBody = h.Soft; h.SoftRam = 9f;
        if (softRam < 1f) { h.SoftRam = Math.Max(softRam, skinB); h.Soft = SMin(h.Soft, h.SoftRam, 0.004f); }
        // his lower lip
        h.Lip = 9f;
        if (b.Lip.Count > 1 && ly > b.Top - 0.022f)
            for (int i = 0; i + 1 < b.Lip.Count; i++)
            {
                float r0 = b.LipR[i], r1 = b.LipR[i + 1];
                if (r0 + r1 <= 0.0004f) continue;
                V3 a0 = b.Lip[i], d = b.Lip[i + 1] - a0;
                float k = Math.Clamp(Dot(L - a0, d) / Math.Max(Dot(d, d), 1e-12f), 0f, 1f);
                V3 e = L - a0 - d * k;
                h.Lip = Math.Min(h.Lip, MathF.Sqrt(Dot(e, e)) - (r0 + (r1 - r0) * k));
            }
        // his tongue: thinner and narrower to its tip, a groove down its middle, its root torn off
        {
            V3 q0 = L - b.TgC;
            V3 q = new V3(Dot(q0, b.TgA), Dot(q0, b.TgN), Dot(q0, b.TgB));
            float along = q.z / b.TgRb;
            float rt0 = b.TgRt * (0.60f + 0.40f * Step01(-1f, 0.1f, along)), ra0 = b.TgRa * (0.68f + 0.32f * Step01(-1f, -0.3f, along));
            float e = Ellipsoid(q, new V3(ra0, rt0, b.TgRb));
            e += 0.0012f * MathF.Exp(-q.x * q.x / (0.0045f * 0.0045f)) * Step01(0f, 0.6f, q.y / rt0);
            h.TongueE = e;
            h.TongueCut = q.z - (b.TgCut + 0.0035f * (Noise(new V3(q.x * 150f, q.y * 150f, b.S1 + 91f)) - 0.5f) * 2f);
            h.TongueZ = q.z + b.TgRb;
            h.Tongue = Math.Max(e, h.TongueCut);
        }
        // the floor of his mouth: between its sides under his tongue, sagging, torn across at the back
        {
            float sag = Math.Clamp(L.x / Math.Max(b.MaxX, 0.01f), -1f, 1f);
            h.FloorY = SecCrest(Math.Min(s, 1f)) - SecHb(Math.Min(s, 1f)) * 0.52f - 0.0050f * (1f - sag * sag);
            float tear = b.FloorTear + 0.012f * (Noise(new V3(L.x * 70f, 0f, b.S1 + 101f)) - 0.5f);
            h.Floor = Math.Max(Math.Max(MathF.Abs(ly - h.FloorY) - 0.0034f, bt + 0.0030f), tear - lz);
        }
        // lumps of torn muscle round its ends
        h.Lump = 9f;
        foreach (var (c, r) in b.Lumps) h.Lump = Math.Min(h.Lump, Ellipsoid(L - c, r));
        if (h.Lump < 0.01f) h.Lump += 0.0016f * (Noise(L * 240f + new V3(b.S1, 11f, 0f)) - 0.5f);
        return h;
    }
    private float JawField(V3 L)
    {
        var h = JawParts(L);
        float d = Math.Min(h.Bone, h.Soft);
        d = SMin(d, h.Lip, 0.0025f);
        d = SMin(d, h.Tongue, 0.0035f);
        d = SMin(d, h.Floor, 0.004f);
        return SMin(d, h.Lump, 0.003f);
    }
    private static float SMin(float a, float b, float k) { float h = Math.Clamp(0.5f + 0.5f * (b - a) / k, 0f, 1f); return b + (a - b) * h - k * h * (1f - h); }
    private static float Ellipsoid(V3 p, V3 r)
    {
        V3 a = new(p.x / r.x, p.y / r.y, p.z / r.z), b = new(p.x / (r.x * r.x), p.y / (r.y * r.y), p.z / (r.z * r.z));
        float k0 = MathF.Sqrt(Dot(a, a)), k1 = MathF.Sqrt(Dot(b, b));
        return k1 > 1e-9f ? k0 * (k0 - 1f) / k1 : -Math.Min(r.x, Math.Min(r.y, r.z));
    }
    // (iq's: round at r1 below, r2 at h above it)
    private static float UnevenCapsule(float px, float py, float r1, float r2, float h)
    {
        px = MathF.Abs(px);
        float b = (r1 - r2) / h, a = MathF.Sqrt(Math.Max(1f - b * b, 0f)), k = -b * px + a * py;
        if (k < 0f) return MathF.Sqrt(px * px + py * py) - r1;
        if (k > a * h) return MathF.Sqrt(px * px + (py - h) * (py - h)) - r2;
        return px * a + py * b - r1;
    }
    private static float RoundBox(V3 p, V3 half, float r)
    {
        float qx = MathF.Abs(p.x) - half.x + r, qy = MathF.Abs(p.y) - half.y + r, qz = MathF.Abs(p.z) - half.z + r;
        float ox = Math.Max(qx, 0f), oy = Math.Max(qy, 0f), oz = Math.Max(qz, 0f);
        return MathF.Sqrt(ox * ox + oy * oy + oz * oz) + Math.Min(Math.Max(qx, Math.Max(qy, qz)), 0f) - r;
    }
    // where on the arch (one half) at arc length l: its middle, and the way out of the U
    private void ArchAt(float l, out float x, out float z, out float nx, out float nz)
    {
        var b = jb;
        int i = 0;
        while (i + 2 < b.Pl.Count && b.Pl[i + 1] < l) i++;
        float dx = b.Px[i + 1] - b.Px[i], dz = b.Pz[i + 1] - b.Pz[i], len = Math.Max(b.Pl[i + 1] - b.Pl[i], 1e-9f), k = Math.Clamp((l - b.Pl[i]) / len, 0f, 1f);
        x = b.Px[i] + dx * k; z = b.Pz[i] + dz * k;
        nx = -dz / len; nz = dx / len;
    }

    // Surface nets (as OrganShapes.Net), its field worked out on all cores: one point in every box of the lattice the surface goes
    // through, joined across every edge of it that crosses it; blocks far from it are skipped by a coarse look first.
    private static void JawNet(Func<V3, float> f, V3 lo, V3 hi, float cell, List<V3> verts, List<int> tris)
    {
        const int B = 4;
        int nx = ((int)MathF.Ceiling((hi.x - lo.x) / cell) + B) / B * B + 1, ny = ((int)MathF.Ceiling((hi.y - lo.y) / cell) + B) / B * B + 1, nz = ((int)MathF.Ceiling((hi.z - lo.z) / cell) + B) / B * B + 1;
        int bx = (nx - 1) / B, by = (ny - 1) / B, bz = (nz - 1) / B;
        var d = new float[nx * ny * nz];
        var got = new bool[d.Length];
        int At(int i, int j, int k) => (k * ny + j) * nx + i;
        V3 Pos(int i, int j, int k) => new(lo.x + i * cell, lo.y + j * cell, lo.z + k * cell);
        float skip = cell * B * 3f;      // (the field climbs up to ~2.5x as fast as the distance where his chin stops below his lip)
        Parallel.For(0, bz + 1, kb => { for (int jb = 0; jb <= by; jb++) for (int ib = 0; ib <= bx; ib++) { int c = At(ib * B, jb * B, kb * B); d[c] = f(Pos(ib * B, jb * B, kb * B)); got[c] = true; } });
        var full = new bool[bx * by * bz];
        for (int kb = 0; kb < bz; kb++) for (int jb = 0; jb < by; jb++) for (int ib = 0; ib < bx; ib++)
        {
            float least = float.MaxValue, sum = 0f;
            for (int q = 0; q < 8; q++) { float w = d[At((ib + (q & 1)) * B, (jb + ((q >> 1) & 1)) * B, (kb + (q >> 2)) * B)]; least = Math.Min(least, MathF.Abs(w)); sum += w > 0f ? 1f : -1f; }
            full[(kb * by + jb) * bx + ib] = !(least > skip && MathF.Abs(sum) > 7.5f);
        }
        Parallel.For(0, bz, kb =>
        {
            for (int jb = 0; jb < by; jb++) for (int ib = 0; ib < bx; ib++)
            {
                if (!full[(kb * by + jb) * bx + ib]) continue;
                for (int kk = kb * B; kk <= kb * B + B; kk++) for (int jj = jb * B; jj <= jb * B + B; jj++) for (int ii = ib * B; ii <= ib * B + B; ii++)
                {
                    int c = At(ii, jj, kk);
                    if (got[c]) continue;
                    d[c] = f(Pos(ii, jj, kk)); got[c] = true;
                }
            }
        });
        for (int kb = 0; kb < bz; kb++) for (int jb = 0; jb < by; jb++) for (int ib = 0; ib < bx; ib++)
        {
            if (full[(kb * by + jb) * bx + ib]) continue;
            float sg = d[At(ib * B, jb * B, kb * B)] > 0f ? skip : -skip;
            for (int kk = kb * B; kk <= kb * B + B; kk++) for (int jj = jb * B; jj <= jb * B + B; jj++) for (int ii = ib * B; ii <= ib * B + B; ii++)
            {
                int c = At(ii, jj, kk);
                if (!got[c]) { d[c] = sg; got[c] = true; }
            }
        }
        var id = new int[nx * ny * nz];
        Array.Fill(id, -1);
        for (int k = 0; k < nz - 1; k++) for (int j = 0; j < ny - 1; j++) for (int i = 0; i < nx - 1; i++)
        {
            int c = At(i, j, k), mask = 0;
            for (int q = 0; q < 8; q++) if (d[c + (q & 1) + ((q >> 1) & 1) * nx + (q >> 2) * nx * ny] < 0f) mask |= 1 << q;
            if (mask == 0 || mask == 255) continue;
            float sx = 0f, sy = 0f, sz = 0f;
            int m = 0;
            for (int a = 0; a < 8; a++) for (int e = 0; e < 3; e++)
            {
                int b2 = a | (1 << e);
                if (b2 == a || ((mask >> a) & 1) == ((mask >> b2) & 1)) continue;
                float da = d[c + (a & 1) + ((a >> 1) & 1) * nx + (a >> 2) * nx * ny], db = d[c + (b2 & 1) + ((b2 >> 1) & 1) * nx + (b2 >> 2) * nx * ny];
                float t = da / (da - db);
                sx += (a & 1) + (e == 0 ? t : 0f);
                sy += ((a >> 1) & 1) + (e == 1 ? t : 0f);
                sz += (a >> 2) + (e == 2 ? t : 0f);
                m++;
            }
            id[c] = verts.Count;
            verts.Add(new V3(lo.x + (i + sx / m) * cell, lo.y + (j + sy / m) * cell, lo.z + (k + sz / m) * cell));
        }
        void Quad(int a, int b2, int c, int e, bool turn)
        {
            if (a < 0 || b2 < 0 || c < 0 || e < 0) return;
            if (turn) (b2, e) = (e, b2);
            if ((verts[a] - verts[c]).sqrMagnitude <= (verts[b2] - verts[e]).sqrMagnitude) { tris.Add(a); tris.Add(b2); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(e); }
            else { tris.Add(b2); tris.Add(c); tris.Add(e); tris.Add(b2); tris.Add(e); tris.Add(a); }
        }
        for (int k = 1; k < nz - 1; k++) for (int j = 1; j < ny - 1; j++) for (int i = 1; i < nx - 1; i++)
        {
            int c = At(i, j, k);
            bool inside = d[c] < 0f;
            if (inside != d[c + 1] < 0f) Quad(id[At(i, j - 1, k - 1)], id[At(i, j, k - 1)], id[c], id[At(i, j - 1, k)], !inside);
            if (inside != d[c + nx] < 0f) Quad(id[At(i - 1, j, k - 1)], id[At(i - 1, j, k)], id[c], id[At(i, j, k - 1)], !inside);
            if (inside != d[c + nx * ny] < 0f) Quad(id[At(i - 1, j - 1, k)], id[At(i, j - 1, k)], id[c], id[At(i - 1, j, k)], !inside);
        }
    }

    // one tooth from its root up its axis (lab: out of the U), as Tooth but in a frame given
    private static void Tooth3(TornHead.Part m, V3 root, V3 up, V3 lab, float hw, float hd, float len, int type, bool broken, float turn, float gumZ)
    {
        const int Ring = 8, Lv = 6;
        var wf = type <= 1 ? frontWf : type == 2 ? fangWf : backWf;
        var df = type <= 1 ? frontDf : type == 2 ? fangDf : backDf;
        var id = new int[Ring * Lv];
        V3 o = Unit(lab - up * Dot(lab, up)), sAx = Unit(Cross(o, up));
        float ct = MathF.Cos(turn), st = MathF.Sin(turn);
        V3 sx = sAx * ct + o * st, ox = o * ct - sAx * st;
        for (int l = 0; l < Lv; l++)
        {
            float z = toothZ[l];
            V3 c = root + up * (len * z);
            float wl = wf[l], dl = df[l];
            if (broken && l == Lv - 1) { wl = wf[l - 1] * 0.92f; dl = df[l - 1] * 0.92f; }
            for (int i = 0; i < Ring; i++)
            {
                float th = 6.2831853f * (i + 0.5f) / Ring, cs = MathF.Cos(th), sn = MathF.Sin(th);
                float x = MathF.Sign(cs) * MathF.Pow(MathF.Abs(cs), 0.7f), y = MathF.Sign(sn) * MathF.Pow(MathF.Abs(sn), 0.7f);
                int q = id[i * Lv + l] = m.Add(c + sx * (hw * wl * x) + ox * (hd * dl * y), 7f, Math.Max(0f, (z - gumZ) * len), 0f, 0.85f);
                m.H[q] = 0.05f;
            }
        }
        TornHead.Sheet(m, id, Ring, Lv, null, true);
        int tip = m.Add(root + up * (len + (broken ? 0.0003f : 0.0009f)), 7f, Math.Max(0f, (1f - gumZ) * len), 0f, 0.85f);
        m.H[tip] = 0.05f;
        for (int i = 0; i < Ring; i++) JawTri(m, id[i * Lv + Lv - 1], id[((i + 1) % Ring) * Lv + Lv - 1], tip);
    }

    // What came off, where it was (the lattice's space; FlowCore gives it a body of its own)
    private TornHead.Part JawPiece(Random rnd)
    {
        float Fr(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
        var pc = new TornHead.Part();
        var b = jb = new JawBuild { S1 = s1 };
        // its frame: his middle at the gap's height, out to the gap's middle
        b.Y = Unit(Up);
        b.O = Ax[G / 2];
        {
            V3 zz = Skin(cu, cv, out _, out _, out _) - b.O;
            b.Z = Unit(zz - b.Y * Dot(zz, b.Y)); b.X = Cross(b.Y, b.Z);
        }
        b.Rm = new float[G * G];
        for (int k = 0; k < G * G; k++) { V3 d = S[k] - Ax[k / G]; d = d - b.Y * Dot(d, b.Y); b.Rm[k] = MathF.Sqrt(Dot(d, d)); }
        V3 Loc(V3 p) { V3 d = p - b.O; return new V3(Dot(d, b.X), Dot(d, b.Y), Dot(d, b.Z)); }
        V3 World(V3 l) => b.O + b.X * l.x + b.Y * l.y + b.Z * l.z;
        V3 Way(V3 l) => b.X * l.x + b.Y * l.y + b.Z * l.z;
        // how high: his mouth's line, the bottom of the gap; the bone's upper edge ~1 cm under his lip, its height
        b.Top = Loc(Skin(cu, JawTop(cu), out _, out _, out _)).y;
        float bot = Loc(Skin(cu, cv - JawR(0f, -1f), out _, out _, out _)).y, hN = Math.Max(b.Top - bot, 0.03f);
        b.Crest = b.Top - Math.Clamp(0.17f * hN, 0.008f, 0.012f);
        b.Hb = Math.Clamp(0.55f * hN, 0.022f, 0.036f);
        float yMid = b.Crest - b.Hb * 0.5f;
        float RsAt(float ang)
        {
            Round0(World(new V3(MathF.Sin(ang) * 0.05f, yMid, MathF.Cos(ang) * 0.05f)), out float u, out float v, out _, out _);
            Cell(u, v, out int a, out float x, out float y);
            return Mix(b.Rm, a, x, y);
        }
        // the arch: under his skin all the way round, 1.45 cm in under his chin, ~1.9 under his cheeks, back to its corners a
        // little in front of his head's middle (out on arms of its own it stood out past his cheeks, bench)
        float rc = RsAt(0f), thEnd = Fr(1.08f, 1.26f);
        void Push(float x, float z) { int n = b.Px.Count; float dx = x - b.Px[n - 1], dz = z - b.Pz[n - 1]; b.Px.Add(x); b.Pz.Add(z); b.Pl.Add(b.Pl[n - 1] + MathF.Sqrt(dx * dx + dz * dz)); }
        b.Px.Add(0f); b.Pz.Add(rc - 0.0145f); b.Pl.Add(0f);
        for (int i = 1; i <= 48; i++) { float ang = thEnd * i / 48f, r = RsAt(ang) - (0.0145f + 0.0045f * Step01(0.35f, 1.0f, ang)); Push(MathF.Sin(ang) * r, MathF.Cos(ang) * r); }
        float SecCrestAt(float s) => b.Crest - 0.0028f * Math.Min(s, 1.1f) * Math.Min(s, 1.1f);
        float SecHbAt(float s) => b.Hb * (1f - 0.22f * Math.Min(s, 1f));
        {
            int n = b.Px.Count;
            b.Half = b.Pl[n - 1];
            b.MaxX = b.Px[n - 1];
            float ex = b.Px[n - 1] - b.Px[n - 2], ez = b.Pz[n - 1] - b.Pz[n - 2], el = MathF.Sqrt(ex * ex + ez * ez);
            Push(b.Px[n - 1] + ex / el * 0.03f, b.Pz[n - 1] + ez / el * 0.03f);
            // (the +x side's corner: the part going up from its bottom, up him and a little back)
            V3 along = new(ex / el, 0f, ez / el);
            b.RamBase = new V3(b.Px[n - 1], SecCrestAt(1f) - SecHbAt(1f) + 0.004f, b.Pz[n - 1]) - along * 0.008f;
            b.RamUp = Unit(new V3(0f, 1f, 0f) + along * 0.30f);
            b.RamW = Unit(along - b.RamUp * Dot(along, b.RamUp));
        }
        // each side: whole to its corner with the part going up broken off 1.2-2.6 cm over the teeth, or snapped off up to 1.6 cm before it
        for (int sd = 0; sd < 2; sd++)
        {
            b.Ramus[sd] = rnd.NextDouble() < 0.55;
            b.Cut[sd] = b.Ramus[sd] ? 0f : -Fr(0f, 0.016f);
            b.Slant[sd] = Fr(-1f, 1f);
            b.RamLen[sd] = Fr(0.012f, 0.026f);
            b.RamFull[sd] = SecHbAt(1f) - 0.004f + b.RamLen[sd];
        }
        // his lower lip: along the gap's top, slack, hanging out a little; split on one side more often than not
        {
            const int LN = 28;
            float uw = 0.84f * JawUw, droop = Fr(0.0010f, 0.0030f), splitAt = Fr(-0.6f, 0.6f) * uw, splitW = Fr(0.0025f, 0.0055f);
            bool split = rnd.NextDouble() < 0.65;
            for (int i = 0; i <= LN; i++)
            {
                float u = cu - uw + 2f * uw * i / LN, x = (u - cu) / uw, vt = JawTop(u) - 0.0068f;
                V3 s = Skin(u, vt, out V3 ns, out _, out V3 way);
                V3 c = s + way * 0.0058f + ns * droop - b.Y * (droop * 0.6f);
                float r = 0.0062f * MathF.Sqrt(Math.Max(0f, 1f - x * x * x * x)) * (0.9f + 0.2f * Noise(new V3(x * 6f, s1, 113f)));
                if (split) r *= Step01(splitW * 0.6f, splitW * 1.6f, MathF.Abs(u - splitAt));
                b.Lip.Add(Loc(c)); b.LipR.Add(r);
            }
        }
        // his tongue: in the U from behind his front teeth, turned a little; its root torn off
        {
            float zTip = b.Pz[0] - 0.0075f, len = Math.Clamp(0.95f * (b.Pz[0] - b.Pz[b.Px.Count - 2]) + 0.012f, 0.040f, 0.075f);
            b.TgRb = len * 0.5f;
            b.TgRa = Math.Clamp(0.42f * b.MaxX, 0.015f, 0.026f);
            b.TgRt = Fr(0.0054f, 0.0066f);
            float yaw = Fr(-0.14f, 0.14f), roll = Fr(-0.10f, 0.10f), pitch = Fr(-0.05f, 0.15f);
            b.TgB = Unit(new V3(MathF.Sin(yaw), -MathF.Sin(pitch), -MathF.Cos(yaw)));
            V3 acr = Unit(Cross(new V3(0f, 1f, 0f), b.TgB)), upw = Cross(b.TgB, acr);
            float cr = MathF.Cos(roll), sr = MathF.Sin(roll);
            b.TgA = acr * cr + upw * sr; b.TgN = upw * cr - acr * sr;
            b.TgC = new V3(0f, b.Crest - 0.0040f - b.TgRt * 0.6f, zTip) + b.TgB * b.TgRb;
            b.TgCut = b.TgRb * Fr(0.55f, 0.85f);
        }
        b.FloorTear = b.Pz[b.Px.Count - 2] + Fr(0.006f, 0.016f);
        // lumps of torn muscle round its ends (out from it and under it, a few inside)
        for (int sd = 0; sd < 2; sd++)
        {
            float sx = sd == 0 ? 1f : -1f, endL = b.Half + b.Cut[sd];
            int many = 3 + rnd.Next(2);
            for (int k = 0; k < many; k++)
            {
                float l = endL - Fr(0.002f, 0.022f);
                ArchAt(l, out float x, out float z, out float nx, out float nz);
                float outw = Fr(0.004f, 0.010f) * (rnd.NextDouble() < 0.75 ? 1f : -0.6f), down = Fr(-0.004f, 0.012f), s = l / b.Half;
                b.Lumps.Add((new V3(sx * (x + nx * outw), SecCrestAt(s) - SecHbAt(s) * 0.5f - down, z + nz * outw), new V3(Fr(0.004f, 0.008f), Fr(0.004f, 0.009f), Fr(0.005f, 0.011f))));
            }
        }

        // ---- the field made a mesh, smoothed a little
        var verts = new List<V3>();
        var tris = new List<int>();
        float zBack = b.Pz[b.Px.Count - 2] - 0.04f, yHi = Math.Max(b.Top + 0.010f, b.RamBase.y + Math.Max(b.RamFull[0], b.RamFull[1]) + 0.014f);
        V3 boxLo = new(-(b.MaxX + 0.035f), Math.Min(bot, b.Crest - b.Hb - 0.02f) - 0.006f, zBack), boxHi = new(b.MaxX + 0.035f, yHi, rc + 0.012f);
        JawNet(JawField, boxLo, boxHi, 0.0021f, verts, tris);
        int nv = verts.Count;
        if (nv < 50) return null;
        var vp = verts.ToArray();
        {
            var sum = new V3[nv]; var cnt = new int[nv];
            for (int round = 0; round < 2; round++)
            {
                Array.Clear(sum, 0, nv); Array.Clear(cnt, 0, nv);
                for (int t = 0; t + 2 < tris.Count; t += 3)
                    for (int e = 0; e < 3; e++) { int a = tris[t + e], c = tris[t + (e + 1) % 3]; sum[a] = sum[a] + vp[c]; cnt[a]++; sum[c] = sum[c] + vp[a]; cnt[c]++; }
                for (int i = 0; i < nv; i++) if (cnt[i] > 0) vp[i] = vp[i] * 0.5f + sum[i] * (0.5f / cnt[i]);
            }
        }
        var nn = new V3[nv];
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            V3 f = Cross(vp[tris[t + 1]] - vp[tris[t]], vp[tris[t + 2]] - vp[tris[t]]);
            nn[tris[t]] = nn[tris[t]] + f; nn[tris[t + 1]] = nn[tris[t + 1]] + f; nn[tris[t + 2]] = nn[tris[t + 2]] + f;
        }
        // (out of it, by the field: else the skin would be drawn as its underside)
        {
            int outw = 0, tried = 0;
            for (int i = 0; i < nv; i += Math.Max(1, nv / 60)) { var n = Unit(nn[i]); tried++; if (JawField(vp[i] + n * 0.0012f) > JawField(vp[i] - n * 0.0012f)) outw++; }
            if (outw * 2 < tried) for (int i = 0; i < nv; i++) nn[i] = nn[i] * -1f;
        }
        // ---- what each point is
        var hereOf = new JawHere[nv];
        Parallel.For(0, nv, i => hereOf[i] = JawParts(vp[i]));
        // (kinds: 0 his skin, 1 meat, 2 bone, 3 where it broke, 8 his gums and the lining of his mouth, 8.3 his tongue)
        var kOf = new float[nv]; var eOf = new float[nv]; var skyOf = new float[nv];
        int skins = 0;
        var lowest = new Dictionary<int, int>();
        for (int i = 0; i < nv; i++)
        {
            var h = hereOf[i];
            V3 L = vp[i];
            float kind, edge, sky = 1f;
            float m0 = Math.Min(Math.Min(h.Bone, h.Soft), Math.Min(Math.Min(h.Lip, h.Tongue), Math.Min(h.Floor, h.Lump)));
            if (m0 == h.Bone)
            {
                bool brk = b.Ramus[h.Side] ? h.RamEnd > h.RamBox - 0.0007f && h.RamEnd > -0.002f : h.End > h.Body - 0.0007f;
                kind = brk ? 3f : 2f; edge = brk ? 0.0008f : 0.0012f + 0.004f * Noise(L * 200f);
            }
            else if (m0 == h.Soft)
            {
                float crest = SecCrestAt(Math.Min(h.S, 1f));
                if (h.SoftRam < h.SoftBody) { kind = 1f; edge = 0.004f + 0.010f * Noise(L * 150f); }                       // muscle torn off the part going up to his ear
                else if (h.Gap > 0.0012f && h.R > h.Rs - 0.0022f && h.Vx > -0.2f) { kind = 0f; edge = h.Gap; }                  // his chin, under it: as far as the gap
                else if (h.Vy > 0.30f && h.Vx < 0.75f && h.S < 1.02f) { kind = 8f; edge = 0.0015f; }                         // his gums
                else if (h.Gap > 0f && L.y > crest - 0.008f && h.Vx > 0f) { kind = 8f; edge = 0.0012f; }                       // the groove between his teeth and his lip
                else if (h.Vx < -0.30f) { kind = 8f; edge = 0.004f; sky = 0.75f; }                                             // the lining of his mouth inside it
                else { kind = 1f; edge = h.Gap > 0f ? Math.Clamp(h.Rs - h.R, 0.0003f, 0.03f) : 0.004f + 0.012f * Noise(L * 160f); }      // meat: fat under his skin, torn muscle past the gap
            }
            else if (m0 == h.Lip)
            {
                if (L.y > b.Top - 0.0032f || h.R < h.Rs - 0.0060f) { kind = 8f; edge = 0.001f; }                                 // its red, and inside it
                else { kind = 0f; edge = Math.Max(0f, h.Gap); }
            }
            else if (m0 == h.Tongue)
            {
                if (h.TongueCut > h.TongueE - 0.0006f) { kind = 1f; edge = 0.006f; }                                             // where it tore off
                else { kind = 8.3f; edge = Math.Clamp(0.002f + 0.25f * h.TongueZ, 0.002f, 0.02f); sky = 0.9f; }
            }
            else if (m0 == h.Floor) { bool top = L.y > h.FloorY; kind = top ? 8f : 1f; edge = top ? 0.008f : 0.005f; sky = 0.7f; }
            else { kind = 1f; edge = Noise(L * 180f) > 0.62f ? 0.0025f : 0.009f; }
            kOf[i] = kind; eOf[i] = edge; skyOf[i] = sky;
            // (blood drips off its lowest places: one in each stretch along it)
            int bin = (h.Side * 16) + Math.Clamp((int)(h.S * 8f), 0, 15);
            if (!lowest.TryGetValue(bin, out int was) || L.y < vp[was].y) lowest[bin] = i;
        }
        // each triangle one kind (most of its corners'), a point made again for each kind it is a corner of: the shader reads the kind
        // as a number, so a triangle from meat (1) to gums (8) went through bone, a tooth and peeled skin, pale lines in zigzags (bench)
        var copyOf = new Dictionary<long, int>();
        int PointOf(int i, float k)
        {
            long key = (long)i * 64 + (int)MathF.Round(k * 10f);
            if (copyOf.TryGetValue(key, out int q)) return q;
            float e = k == kOf[i] ? eOf[i] : k < 0.5f ? Math.Max(0.0012f, hereOf[i].Gap) : k < 1.5f ? 0.006f : k < 2.5f ? 0.002f : k < 3.5f ? 0.0008f : k > 8.15f ? 0.004f : 0.0015f;
            q = pc.Add(World(vp[i]), k, e, 0f, skyOf[i]);
            pc.N[q] = Unit(Way(nn[i]));
            if (k < 0.5f) { var h = hereOf[i]; pc.Sk[q] = MapAt(h.U, h.V); pc.H[q] = 0.006f; skins++; }
            else pc.H[q] = 0.05f;
            return copyOf[key] = q;
        }
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            float ka = kOf[tris[t]], kb = kOf[tris[t + 1]], kc = kOf[tris[t + 2]];
            float k = kb == kc ? kb : ka;
            pc.T.Add(PointOf(tris[t], k)); pc.T.Add(PointOf(tris[t + 1], k)); pc.T.Add(PointOf(tris[t + 2], k));
        }
        foreach (var kv in lowest) pc.Tips.Add(World(vp[kv.Value]));
        // what it touches things with: his chin (its front 38 %), and each side along its own way
        JawBoxes.Clear();
        for (int g = 0; g < 3; g++)
        {
            V3 ax, az;
            if (g == 0) { ax = new V3(1f, 0f, 0f); az = new V3(0f, 0f, 1f); }
            else
            {
                float sx = g == 1 ? 1f : -1f;
                ArchAt(b.Half * 0.38f, out float x0, out float z0, out _, out _);
                ArchAt(b.Half, out float x1, out float z1, out _, out _);
                ax = Unit(new V3(sx * (x1 - x0), 0f, z1 - z0));
                az = Cross(ax, new V3(0f, 1f, 0f));
            }
            V3 ay = new(0f, 1f, 0f), lo = new(9f, 9f, 9f), hi = new(-9f, -9f, -9f);
            int n = 0;
            for (int i = 0; i < nv; i++)
            {
                var h = hereOf[i];
                int gi = h.S < 0.38f ? 0 : h.Side == 0 ? 1 : 2;
                if (gi != g || h.Tongue < Math.Min(h.Soft, h.Bone)) continue;     // (not his tongue: it gives)
                V3 a = new(Dot(vp[i], ax), Dot(vp[i], ay), Dot(vp[i], az));
                lo = new V3(Math.Min(lo.x, a.x), Math.Min(lo.y, a.y), Math.Min(lo.z, a.z)); hi = new V3(Math.Max(hi.x, a.x), Math.Max(hi.y, a.y), Math.Max(hi.z, a.z));
                n++;
            }
            if (n < 20) continue;
            hi = new V3(hi.x, hi.y + 0.006f, hi.z);                 // (its teeth)
            V3 c = (lo + hi) * 0.5f, cl = ax * c.x + ay * c.y + az * c.z;
            JawBoxes.Add((World(cl), (hi - lo) * 0.88f, Unit(Way(ax)), Unit(Way(ay)), Unit(Way(az))));
        }
        // ---- his lower teeth: a full arch along the bone's upper edge, out of his gums
        {
            float[] lw = { 0.0054f, 0.0060f, 0.0070f, 0.0071f, 0.0073f, 0.0110f, 0.0105f }, lc = { 0.0090f, 0.0092f, 0.0106f, 0.0082f, 0.0078f, 0.0073f, 0.0069f };
            float[] ld = { 0.0029f, 0.0031f, 0.0038f, 0.0040f, 0.0042f, 0.0051f, 0.0049f }, procl = { 0.22f, 0.20f, 0.12f, 0.05f, 0.04f, -0.02f, -0.03f };
            float sum = 0f;
            foreach (float w in lw) sum += w;
            float kk = Math.Min(1.08f, (b.Half - 0.006f) / sum);
            int made = 0;
            for (int sd = 0; sd < 2; sd++)
            {
                float sx = sd == 0 ? 1f : -1f, along = 0.0004f, endL = b.Half + b.Cut[sd] - 0.004f;
                for (int t = 0; t < lw.Length; t++)
                {
                    float w = lw[t] * kk, mid = along + w * 0.5f;
                    along += w;
                    // (all its chances drawn first: made anew, the others stay as they were)
                    double miss = rnd.NextDouble(), brk = rnd.NextDouble(), loose = rnd.NextDouble();
                    float lj = Fr(0.9f, 1.08f), bj = Fr(0.35f, 0.7f), turn = Fr(-0.14f, 0.14f), tilt = Fr(0.30f, 0.62f) * (rnd.NextDouble() < 0.7 ? 1f : -1f), lift = Fr(0.0015f, 0.0035f);
                    if (mid + w * 0.5f > endL) continue;              // (where the bone broke off: gone with it)
                    if (miss < JawMissing + 0.06f) continue;          // (knocked out: its socket empty)
                    ArchAt(mid, out float x, out float z, out float nx, out float nz);
                    float s = mid / b.Half;
                    V3 lab = new(sx * nx, 0f, nz), up = Unit(new V3(0f, 1f, 0f) + lab * procl[t]);
                    bool isLoose = loose < 0.11;
                    if (isLoose) up = Unit(up + lab * tilt);
                    const float GumUp = 0.0058f;
                    float len = GumUp + lc[t] * kk * lj;
                    bool broken = brk < 0.13;
                    if (broken) len = GumUp + (len - GumUp) * bj;
                    V3 root = new V3(sx * x, SecCrestAt(s) - 0.0030f, z) + (isLoose ? up * lift : default);
                    Tooth3(pc, World(root), Unit(Way(up)), Unit(Way(lab)), w * 0.48f, ld[t] * kk, len, t, broken, turn, (GumUp - (isLoose ? lift : 0f)) / len);
                    made++;
                }
            }
            JawLower = made;
        }
        // where it hangs from (its top corners, in his chin), its box, its middle
        JawHingeA = Under(cu - 0.80f * JawUw, cv + 0.30f * JawHh, 0.007f);
        JawHingeB = Under(cu + 0.80f * JawUw, cv + 0.30f * JawHh, 0.007f);
        V3 bl = pc.P[0], bh = pc.P[0], mean = default;
        foreach (var p in pc.P) { bl = new V3(Math.Min(bl.x, p.x), Math.Min(bl.y, p.y), Math.Min(bl.z, p.z)); bh = new V3(Math.Max(bh.x, p.x), Math.Max(bh.y, p.y), Math.Max(bh.z, p.z)); mean = mean + p; }
        JawLo = bl; JawHi = bh; JawMid = mean * (1f / pc.P.Count);
        if (pc.Tips.Count == 0) pc.Tips.Add(JawMid);
        jawSkinPoints = skins;
        jb = null;
        return JawPieceEnd(pc);
    }
    public int jawSkinPoints;

    // its box, and where strings go to on it
    private TornHead.Part JawPieceEnd(TornHead.Part pc)
    {
        {
            V3 lo = new(9f, 9f, 9f), hi = new(-9f, -9f, -9f);
            foreach (var p in pc.P)
            {
                V3 d = p - JawMid, a = new(Dot(d, side1), Dot(d, side2), Dot(d, Out));
                lo = new V3(Math.Min(lo.x, a.x), Math.Min(lo.y, a.y), Math.Min(lo.z, a.z)); hi = new V3(Math.Max(hi.x, a.x), Math.Max(hi.y, a.y), Math.Max(hi.z, a.z));
            }
            V3 c = (lo + hi) * 0.5f;
            JawBoxC = JawMid + side1 * c.x + side2 * c.y + Out * c.z;
            JawBoxS = hi - lo;
            JawBoxX = side1; JawBoxY = side2; JawBoxZ = Out;
        }
        JawEdge.Clear(); JawInner.Clear();
        for (int i = 0; i < 16; i++)
        {
            float az = 6.2831853f * (i + 0.5f) / 16f, du = MathF.Cos(az) * hand, dv = MathF.Sin(az);
            float re = JawR(du, dv) - 0.003f;
            JawEdge.Add(Under(cu + du * re, cv + dv * re, 0.004f));
            JawInner.Add(Under(cu + du * re * 0.4f, cv + dv * re * 0.4f, 0.010f));
        }
        return pc;
    }
}

}
