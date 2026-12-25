using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// (101) Burnt skin (FlowCore.Burns.cs; owner: "burnt skin first"). The game knows how badly each place of his skin is burnt
/// (HumanoidInjuries.BurnStageAt: 0 none .. 5 charred) and colours it so, but has no blisters, no skin coming off and no splits.
/// Over a burnt part lies his skin as ours, as a gash's sheet: see-through but for what is ours, so the game's own burn colours
/// show through it, and nothing of it ends in a line. Ours: blisters where he is burnt partway through (stage ~2-3.5: domes of
/// pale fluid-filled skin, some burst, their roof wrinkled and torn off a raw pink base); where deeper (~3-4.3) the dead skin
/// come off in patches, raw wet pink-red under it, its loose edge curled up and pale; where he is burnt through (4.2-5) the
/// stiff charred skin split open in spindles, mostly along a limb: a black crust, the skin under it cooked to leather, fat
/// rendered yellow and greasy, cooked grey-brown muscle, raw red at the bottom unless it is cooked right through.
/// Each sheet point: uv.x = 0.08 x the stage; uv.y = how far from a split (m); uv2.x = a blister: 0.0009 x (0.5 + 0.5 x (1 - d)),
/// d = how far out in it (its foot 1: 0.5; 0 from 2 out), negative if burst; tangent.w (H) = 0.005 plain (a lip's width and more off a
/// patch), up to 0.05 at the curled loose edge of a peeled patch, 0.05 + 20 x m in (to 0.35) raw under it; never under 0.004: the wound shader
/// pushes skin under that 7 mm away from the eye (blisters vanished). uv.y at most 6 cm (Gap jumps far past a split's box: dots along its sides).
/// All straight across the foot / edge, so the shader finds it where it is between the sheet's points.
/// </summary>
internal sealed partial class FleshOpen
{
    public bool Burn;
    // (113) crushed skin over a part a machine pressed flat (FlowCore.Crushed.cs): the same sheet, its stage how far it is pressed in
    // (0..5: reddened, bruised purple, dark and taut with burst vessels, split, burst open and mashed), no blisters, smoke or char
    public bool Crush;
    public float CrushSmoothed;                              // (.. how far its hollows between the game's creases were filled, m, most)
    public readonly float[] Stage = new float[G * G];        // how burnt each point of the lattice is (the game's stage, 0..5)
    public float BurnK = 1f;                                 // the setting: more of everything
    public int BurnBlisters, BurnPopped, BurnPeels, BurnSplits, BurnTheirs;      // (the log; Theirs: places of the sheet left to another part's sheet)
    public bool BurnRound;                                   // (103) .. all the way round the part
    public float BurnTop, BurnWide;                          // .. the most burnt place, how far the blistered part reaches (m, across)
    // (104) how burnt he is, one field over all of him in his skin's own (bind) space, so every part's sheet reads the same where two of
    // them meet. Each part's burn went by its own zone (the game's, per chain) and the chest was black right up to a tan belly: owner,
    // "the burns seem segmented, they are visibly separated from each other"
    public V4[] BindZ;                                       // the game's burn zones there: middle (m) + reach
    public float[] BindS;                                    // .. and how strong
    public int BindN;
    public float[] ToBindM;                                  // its bone's space -> his skin's bind space (3 rows of 4)
    public float BodySeed;                                   // (his own mottle: the same on every part of him, another on the next body)
    public bool BurnEdgeHot;                                 // burnt out to the lattice's two ends: wider next time
    public int BurnCraters;                                  // (104) places burnt right through, down to the bone
    public readonly List<(V3 P, V3 N)> BurnCraterAt = new();   // .. where (its bone's space), and the way out there
    public V3[] BurnHotP, BurnHotN;                          // (104) places on it burnt black, its bone's space: smoke, sparks and ash come off there
    public float[] BurnHotS;
    public V3 BindOf(V3 p)
    {
        var m = ToBindM;
        return m == null ? p : new V3(m[0] * p.x + m[1] * p.y + m[2] * p.z + m[3], m[4] * p.x + m[5] * p.y + m[6] * p.z + m[7], m[8] * p.x + m[9] * p.y + m[10] * p.z + m[11]);
    }
    // the game's sum of its zones (0..1) as a stage, 0..5, not in steps (its steps: 0.05 -> 1, 0.28 -> 2, 0.535 -> 3, 0.7 -> 4, 0.83 -> 5)
    public static float StageOfSum(float v, bool even = false)
    {
        if (v < 0.05f) return v / 0.05f * (even ? 1f : 0.5f);
        if (v < 0.28f) return 1f + (v - 0.05f) / 0.23f;
        if (v < 0.535f) return 2f + (v - 0.28f) / 0.255f;
        if (v < 0.70f) return 3f + (v - 0.535f) / 0.165f;
        if (v < 0.83f) return 4f + (v - 0.70f) / 0.13f;
        return 5f;
    }
    // (its zones fade out over 0.70..1.25 of their reach: the game's 0.75..1.08 stopped short at the joins between parts)
    public float BindStage(V3 b, bool even = false)
    {
        float v = 0f;
        for (int i = 0; i < BindN; i++)
        {
            var z = BindZ[i];
            float dx = b.x - z.x, dy = b.y - z.y, dz = b.z - z.z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz), R = z.w;
            float t = Math.Clamp((d - 0.70f * R) / (0.55f * R), 0f, 1f);
            v = Math.Max(v, (1f - t * t * (3f - 2f * t)) * BindS[i]);
        }
        return StageOfSum(v, even);
    }
    // (104) its mottle, in his skin's bind space: the same where two parts' sheets meet (each sheet's own, in the shader, wasn't)
    private float Mottle(V3 b)
    {
        V3 o = new V3(BodySeed, BodySeed * 0.7f, BodySeed * 1.3f);
        return 0.55f * (Noise(b * 80f + o) - 0.5f) + 0.20f * (Noise(b * 150f + o + new V3(9f, 9f, 9f)) - 0.5f);
    }

    private static float[] Part(float[] a, int from, int n) { var r = new float[n]; Array.Copy(a, from, r, 0, n); return r; }
    // (172) a brand or a small burn (the cauterizer, round acid): asked exactly where it is wanted, not off the lattice (3 mm and more between its places: square brands)
    public bool FineStage;
    private float StageAt(float u, float v)
    {
        Cell(u, v, out int a, out float x, out float y);
        if (!FineStage || BindN == 0 || ToBindM == null) return Mix(Stage, a, x, y);
        var p = (S[a] * (1f - x) + S[a + 1] * x) * (1f - y) + (S[a + G] * (1f - x) + S[a + G + 1] * x) * y;
        float s = BindStage(BindOf(p), true);
        return s + 0.55f * Math.Clamp(s, 0f, 1f) * (Noise(new V3(u * 230f, v * 230f, 5.3f)) - 0.5f);
    }
    // (115) how far our crushed sheet stands off the game's flattened skin there (SmoothPress): a split cuts down from his skin, not from ours
    private float[] Lifted;
    private float MaxLiftAlong(float[] U, float[] V) { float m = 0f; for (int i = 0; i < U.Length; i++) m = Math.Max(m, LiftAt(U[i], V[i])); return m; }
    private float LiftAt(float u, float v) { if (Lifted == null) return 0f; Cell(u, v, out int a, out float x, out float y); return Mix(Lifted, a, x, y); }

    // One side of a split in burnt skin, from his skin down (as GashRow): CarlFlowFlesh layers 9 the charred crust, 9.3 the skin
    // under it cooked to leather, 9.6 the fat rendered (yellow, greasy), 9.85 cooked muscle; raw muscle (2), torn (3) at the
    // bottom unless it is cooked through. Two rows at each change of layer: a sharp line, not a smear.
    private static (float D, float In, float Kind, float Layer) BurnRow(int r, float re, float fh, float fat, float crust, bool through, int crater = 0)
    {
        // (104) burnt right through, the charred flesh gone: steep walls of crust, cooked skin, the little fat left (most of it rendered out and run
        // off), cooked then blackened muscle; a wide floor of charred bone (crater 2) or blackened muscle (1). CarlFlowFlesh 9.93 / 9.97
        if (crater > 0)
        {
            float fl = crater == 2 ? 9.97f : 9.93f, ft = fat * 0.45f, dm = DermD + 0.0006f, fe2 = dm + ft, mm = fe2 + (fh - fe2) * 0.35f;
            float In2(float d) => Math.Min(re, re * MathF.Pow(Math.Clamp(d / Math.Max(fh, 1e-4f), 0f, 1f), 1.2f) * 0.42f);
            (float, float, float, float) A(float d, float layer) => d >= fh ? (fh, re * 0.45f, 1f, fl) : (d, In2(d), 1f, layer);
            switch (r)
            {
                case 0: return (-0.0011f, 0f, 1f, 9.0f);
                case 1: return A(crust * 1.4f, 9.0f);
                case 2: return A(crust * 1.4f, 9.3f);
                case 3: return A(dm, 9.3f);
                case 4: return A(dm, 9.6f);
                case 5: return A(fe2, 9.62f);
                case 6: return A(fe2, 9.85f);
                case 7: return A(mm, 9.85f);
                case 8: return A(mm, 9.93f);
                case 9: return (fh * 0.93f, re * 0.40f, 1f, 9.93f);
                case 10: return (fh * 0.96f, re * 0.46f, 1f, fl);
                case 11: return (fh, re * 0.82f, 1f, fl);
                default: return (fh, re, 1f, fl);
            }
        }
        float In(float d) => Math.Min(re, re * MathF.Pow(Math.Clamp(d / Math.Max(fh, 1e-4f), 0f, 1f), 1.5f) * 0.9f);
        float bulge = Math.Min(0.0016f, re * 0.35f), derm = DermD + 0.0006f, fe = derm + fat;
        (float Kind, float Layer) bottom = fh <= crust ? (1f, 9.05f) : fh <= derm ? (1f, 9.3f) : fh <= fe ? (1f, 9.62f) : through ? (1f, 9.9f) : (1f, 3f);
        (float, float, float, float) At(float d, float kind, float layer, float more = 0f)
        {
            if (d >= fh) return (fh, re, bottom.Kind, bottom.Layer);
            return (d, Math.Min(In(d) + more, re), kind, layer);
        }
        float mid = fe + 0.0025f + (fh - fe - 0.0025f) * 0.5f;
        switch (r)
        {
            case 0: return (-0.0009f, 0f, 1f, 9.0f);                       // (the crust's edge, curled out and up)
            case 1: return At(crust, 1f, 9.0f);
            case 2: return At(crust, 1f, 9.3f);                             // his skin under it, cooked to leather
            case 3: return At(derm, 1f, 9.3f);
            case 4: return At(derm, 1f, 9.6f, bulge);                       // fat, rendered: it swells out, wet with grease
            case 5: return At(derm + fat * 0.5f, 1f, 9.6f, bulge * 1.2f);
            case 6: return At(fe, 1f, 9.62f, bulge * 0.5f);
            case 7: return At(fe, 1f, 9.85f);                               // muscle, cooked grey-brown
            case 8: return At(fe + 0.0025f, 1f, 9.85f);
            case 9: return At(fe + 0.0025f, 1f, through ? 9.88f : 2f);      // .. raw under that, unless he is cooked through there
            case 10: return At(mid, 1f, through ? 9.9f : 2f);
            case 11: return At(Math.Max(fh * 0.86f, fe + 0.003f), 1f, through ? 9.9f : 3f);
            default: return (fh, re, bottom.Kind, bottom.Layer);
        }
    }

    // (113) One side of a split in crushed skin (as GashRow): his skin burst as it was squeezed flat, its edge rolled out, the dermis, the fat
    // squeezed up out of it (bulging, yellow), then mashed muscle (torn, 3), clotted blood (4) at the bottom of the deep ones. Two rows at each
    // change of layer: a sharp line between them
    private static (float D, float In, float Kind, float Layer) CrushRow(int r, float re, float fh, float fat, bool deep)
    {
        float In(float d) => Math.Min(re, re * MathF.Pow(Math.Clamp(d / Math.Max(fh, 1e-4f), 0f, 1f), 1.4f) * 0.9f);
        float bulge = Math.Min(0.0026f, re * 0.5f), fe = DermD + fat, mid = fe + 0.002f + (fh - fe - 0.002f) * 0.5f;
        (float Kind, float Layer) bottom = fh <= DermD ? (1f, 6f) : fh <= fe ? (1f, 0.74f) : deep ? (1f, 4f) : (1f, 3f);
        (float, float, float, float) At(float d, float layer, float more = 0f) => d >= fh ? (fh, re, bottom.Kind, bottom.Layer) : (d, Math.Min(In(d) + more, re), 1f, layer);
        switch (r)
        {
            case 0: return (-0.0008f, 0f, 1f, 7f);                         // (its torn edge, rolled out)
            case 1: return At(EpiD, 7f);
            case 2: return At(EpiD, 6f);
            case 3: return At(DermD, 6f);
            case 4: return At(DermD, 0.72f, bulge);                         // fat squeezed up out of it
            case 5: return At(DermD + fat * 0.5f, 0.74f, bulge * 1.5f);
            case 6: return At(fe, 0.74f, bulge * 0.9f);
            case 7: return At(fe, 3f, bulge * 0.4f);                        // mashed muscle
            case 8: return At(fe + 0.002f, 3f);
            case 9: return At(fe + 0.002f, 2f);
            case 10: return At(mid, 3f);
            case 11: return At(Math.Max(fh * 0.86f, fe + 0.003f), deep ? 4f : 3f);
            default: return (fh, re, bottom.Kind, bottom.Layer);
        }
    }

    // (113) The game's flattening lies on its own coarse grid (16 ways round him, 2 cm rows): flat facets with hard creases between, like
    // clay (owner: "the effect that the base game uses where it literally squishes him flat doesnt look good"). Ours lies over it smoothed:
    // never deeper than the game draws it (so always in front of his skin there), the hollows between its creases filled
    private void SmoothPress()
    {
        var a = (float[])Pp.Clone();
        var b = new float[G * G];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    float s = 0f; int n = 0;
                    for (int d = -2; d <= 2; d++) { int x = i + d; if (x < 0 || x >= G) continue; s += a[j * G + x]; n++; }
                    b[j * G + i] = s / n;
                }
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    float s = 0f; int n = 0;
                    for (int d = -2; d <= 2; d++) { int y = j + d; if (y < 0 || y >= G) continue; s += b[y * G + i]; n++; }
                    a[j * G + i] = s / n;
                }
        }
        CrushSmoothed = 0f;
        Lifted = new float[G * G];
        for (int q = 0; q < G * G; q++)
        {
            if (!(Pp[q] > 0f) && !(a[q] > 0f)) continue;
            float lift = Pp[q] - Math.Min(Pp[q], a[q]);
            // (bench 113: where the flattened face meets his side the game's edge is sharp, and the lattice (cm apart) cut across it: that
            // corner stood out past ours. There the blur is deeper than the dent: the sheet goes out by the difference, past his skin if need be)
            float corner = Math.Max(0f, a[q] - Math.Max(Pp[q], 0f)) * 1.3f;
            D[q] = Math.Max(Math.Min(0f, -corner), D[q] - lift - corner);
            lift += corner;
            Lifted[q] = lift;
            CrushSmoothed = Math.Max(CrushSmoothed, lift);
        }
    }
    public (TornHead.Part Stands, TornHead.Part Pit) MakeBurn(bool ribs, int bones, float seed)
    {
        var m = new TornHead.Part { Bends = true };
        var pit = new TornHead.Part { Bends = true };
        s1 = seed * 41f + 5f;
        if (Seen < 0.5f)
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    int k0 = j * G + i;
                    V3 a = S[j * G + Math.Min(i + 1, G - 1)] - S[j * G + Math.Max(i - 1, 0)], b = S[Math.Min(j + 1, G - 1) * G + i] - S[Math.Max(j - 1, 0) * G + i];
                    var nn = Unit(Cross(a, b));
                    N[k0] = Dot(nn, In[k0]) > 0f ? nn * -1f : nn;
                }
        { int c = G * G / 2; hand = Dot(Cross(S[c + 1] - S[c - 1], S[c + G] - S[c - G]), In[c]) > 0f ? -1f : 1f; }
        Edge = false; Hangs = false;
        if (Crush) SmoothPress();
        int seedI = (int)(seed * 77731f) + 23;
        Random CellRnd(int ci, int cj, int salt) => new Random(unchecked(seedI * 73856093 ^ ci * 19349663 ^ cj * 83492791 ^ salt * 100003));
        var rnd = new Random(seedI);
        float Fr(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float k = Math.Clamp(BurnK, 0.2f, 3f), sk = MathF.Sqrt(k);
        gashRag = 0.0009f;
        bu = bv = 9f; burst = 0f;
        crk.Clear();
        BurnBlisters = BurnPopped = BurnPeels = BurnSplits = BurnCraters = 0;
        BurnCraterAt.Clear();
        BurnHotP = BurnHotN = null; BurnHotS = null;

        // ---------------------------------------------------------------- whose skin is whose (103)
        // A part's sheet lies only on its own skin: where another bone holds more of his skin than this part's does (his shoulder, his
        // neck, the other leg) it fades out (claim -0.15..0.10) and the neighbour's own sheet takes over. Over all of a part it went with
        // the wrong bones there and hung in the air when he moved (owner: "the burns float above his skin")
        bool OtherF(float u, float v) { if (Seen <= 0.35f) return false; Cell(u, v, out int c, out float fx, out float fy); return Mix(F, c, fx, fy) > 0.5f; }
        bool MineAt(float u, float v, float need)
        {
            if (!HasClaim) return !OtherF(u, v);
            Cell(u, v, out int c, out float fx, out float fy);
            return Mix(Cl, c, fx, fy) >= need && Mix(Cv, c, fx, fy) >= 0.8f;
        }
        bool MineK(int q, float need) => HasClaim ? Cl[q] >= need && Cv[q] >= 0.8f : !(Seen > 0.35f && F[q] > 0.5f);
        // (103: all the way round a part: its two ends meet behind it, nothing of its features across that seam)
        float halfRound = MathF.PI * R0;
        bool wrapOk = Hu >= halfRound * 1.02f;

        // (104) how burnt: the one field over all of him (each place of the lattice where his skin is, in his bind space)
        if (BindN > 0 && ToBindM != null) for (int q = 0; q < G * G; q++) Stage[q] = BindStage(BindOf(S[q]));
        {
            int edge = 0, hot = 0;
            for (int j = 0; j < G; j += G - 1) for (int i = 0; i < G; i++) { int q = j * G + i; if (!MineK(q, 0f)) continue; edge++; if (Stage[q] >= 0.5f) hot++; }
            BurnEdgeHot = edge > 0 && hot > edge * 0.3f;
        }

        // ---------------------------------------------------------------- how far it is burnt enough to show
        float lu = 9f, hu = -9f, lv = 9f, hv = -9f, cellU = 2f * Hu / (G - 1), cellV = 2f * Hv / (G - 1);
        int keptCells = 0;
        BurnTop = 0f;
        for (int j = 0; j < G; j++)
            for (int i = 0; i < G; i++)
            {
                int q = j * G + i;
                float s = Stage[q], u = (i * 2f / (G - 1) - 1f) * Hu, v = (j * 2f / (G - 1) - 1f) * Hv;
                if (wrapOk && MathF.Abs(u) > halfRound + cellU) continue;      // (past the seam: the same skin again)
                if (!MineK(q, -0.15f)) continue;
                BurnTop = Math.Max(BurnTop, s);
                if (s < 0.15f) continue;
                keptCells++;
                lu = Math.Min(lu, u); hu = Math.Max(hu, u); lv = Math.Min(lv, v); hv = Math.Max(hv, v);
            }
        if (BurnTop < 0.4f || hu < lu) return (null, null);
        // (113: crushed skin reaches 3 cm past where it is pressed in: its see-through outer band showed the game's flattened edge under it)
        float pad = Crush ? 0.03f : 0f;
        lu -= cellU + pad; hu += cellU + pad; lv = Math.Max(lv - cellV - pad, -Hv * 0.985f); hv = Math.Min(hv + cellV + pad, Hv * 0.985f);
        // (burnt most of the way round: all the way round, its ends one place on him)
        bool full = wrapOk && hu - lu > halfRound * 1.2f;
        BurnRound = full;
        if (full) { lu = -halfRound; hu = halfRound; }
        else { lu = Math.Max(lu, wrapOk ? -halfRound : -Hu * 0.985f); hu = Math.Min(hu, wrapOk ? halfRound : Hu * 0.985f); }
        float uMost = full ? halfRound : Hu;
        BurnWide = Math.Max(hu - lu, hv - lv);
        bool limb = bones > 0 && bones != 4;
        // (a blister, a patch or a split: on its own skin, all of it, and clear of the seam)
        bool Fits(float u, float v, float r)
        {
            if (MathF.Abs(u) > uMost * 0.97f - r - (full ? 0.01f : 0f) || MathF.Abs(v) > Hv * 0.93f - r) return false;
            return MineAt(u, v, 0.25f) && MineAt(u + r, v, 0.05f) && MineAt(u - r, v, 0.05f) && MineAt(u, v + r, 0.05f) && MineAt(u, v - r, 0.05f);
        }

        // ---------------------------------------------------------------- splits where it is burnt through (4.2-5)
        // (103: fewer, longer, and never touching another along any of it: the old test went by their middles only, and long ones
        // crossed; owner, "the amount of splits seems a little excessive too, and they overlap with each other")
        var cutDeep = new List<float>();
        var cutThrough = new List<bool>();
        var cutKind = new List<int>();          // (104) 0 a split, 1 burnt away to the muscle, 2 down to the bone
        var mids = new List<(float U, float V, float R)>();
        float fatK = bones == 4 ? 0.003f : bones == 0 ? ribs ? 0.012f : 0.019f : 0.009f;
        bool TooNear(float[] U, float[] V, float[] W)
        {
            foreach (var c in crk)
                for (int a = 0; a < U.Length; a++)
                    for (int b = 0; b < c.U.Length; b++)
                    {
                        float du0 = U[a] - c.U[b], dv0 = V[a] - c.V[b], need = W[a] + c.W[b] + 0.016f;
                        if (du0 * du0 + dv0 * dv0 < need * need) return true;
                    }
            return false;
        }
        // ---------------------------------------------------------------- (104) burnt right through (~4.8-5): the charred flesh gone in places
        // Owner: "the burning has no depth, once it reaches the black stage, it would be 4th degree burns or such, so some bone could be visible
        // and burnt". A few uneven holes, steep walls of crust and cooked meat, charred bone at the bottom (ribs, a limb's bone, his skull);
        // on his belly blackened muscle. Laid first: the splits, patches and blisters keep clear of them
        {
            float sp = (Crush ? 0.070f : 0.090f) / sk;
            int most = Crush ? 0 : (int)MathF.Round(2f + sk);      // (117: crushed: none of these small mashed places, one or two big splits below instead)
            bool toBone = bones != 0 || ribs;
            for (int cj = (int)MathF.Floor(lv / sp); cj <= (int)MathF.Ceiling(hv / sp); cj++)
                for (int ci = (int)MathF.Floor(lu / sp); ci <= (int)MathF.Ceiling(hu / sp); ci++)
                {
                    if (BurnCraters >= most) break;
                    float gu = ci * sp, gv = cj * sp;
                    rnd = CellRnd(ci, cj, 4);
                    float u = gu + Fr(-0.35f, 0.35f) * sp, v = gv + Fr(-0.35f, 0.35f) * sp;
                    float s = StageAt(u, v);
                    if (s < (Crush ? 4.2f : 4.8f)) continue;
                    float q = Crush ? Math.Clamp((s - 4.2f) / 0.8f, 0f, 1f) : Math.Clamp((s - 4.8f) / 0.2f, 0f, 1f);
                    if (rnd.NextDouble() > (Crush ? 0.45 + 0.45 * q : 0.30 + 0.40 * q) * Math.Min(1.3f, k)) continue;
                    float len = (0.024f + 0.022f * q) * Fr(0.8f, 1.25f) * Math.Min(1.3f, sk);
                    float gape = (0.0065f + 0.0055f * q) * Fr(0.8f, 1.2f) * Math.Min(1.3f, sk);
                    if (!Fits(u, v, gape + 0.008f)) continue;
                    float dir = limb ? 1.5708f + Fr(-0.5f, 0.5f) : Fr(0f, 3.1416f);
                    int M = Math.Clamp((int)(len / 0.0025f) + 2, 10, 40);
                    var U = new float[M]; var V = new float[M]; var W = new float[M];
                    float wob = Fr(0f, 50f), du = MathF.Cos(dir) * len, dv = MathF.Sin(dir) * len, px = -MathF.Sin(dir), py = MathF.Cos(dir);
                    for (int j = 0; j < M; j++)
                    {
                        float t = j / (M - 1f), off = (Noise(new V3(t * len * 30f, wob, 5f)) - 0.5f) * 2f * 0.003f;
                        U[j] = u + du * (t - 0.5f) + px * off;
                        V[j] = v + dv * (t - 0.5f) + py * off;
                        float jag = 0.70f + 0.55f * Noise(new V3(t * len * 55f, wob, 11f));
                        W[j] = gape * MathF.Pow(Math.Max(0f, MathF.Sin(3.1415927f * t)), 0.45f) * jag + 0.0002f;
                        // (172: a brand's: its ends never rounder than its walls and lid go, else a sliver of bare skin past both)
                        if (FineStage) W[j] = Math.Min(W[j], 0.0002f + 0.70f * len * Math.Min(t, 1f - t));
                    }
                    bool Along(int j) => StageAt(U[j], V[j]) >= (Crush ? 4.0f : 4.6f) && MathF.Abs(U[j]) < uMost * 0.95f - (full ? 0.012f : 0f) && MathF.Abs(V[j]) < Hv * 0.95f && MineAt(U[j], V[j], 0.05f);
                    int mid = M / 2, e0 = mid, e1 = mid;
                    while (e1 + 1 < M && Along(e1 + 1)) e1++;
                    while (e0 - 1 >= 0 && Along(e0 - 1)) e0--;
                    int n = e1 - e0 + 1;
                    if (n < 6) continue;
                    if (n < M)
                    {
                        U = Part(U, e0, n); V = Part(V, e0, n); W = Part(W, e0, n);
                        W[1] *= 0.55f; W[n - 2] *= 0.55f;
                    }
                    W[0] = W[n - 1] = 0.0002f;
                    float realLen = MathF.Sqrt((U[n - 1] - U[0]) * (U[n - 1] - U[0]) + (V[n - 1] - V[0]) * (V[n - 1] - V[0]));
                    if (realLen < 0.012f || TooNear(U, V, W)) continue;
                    crk.Add(Boxed(U, V, W));
                    // (how far down to the bone: a limb's about half its radius, his ribs under fat and a thin muscle, his skull under the scalp)
                    float down = Crush ? (bones == 0 ? fatK + (ribs ? 0.010f : 0.020f) : Math.Clamp(R0 * 0.40f, 0.010f, 0.035f)) + MaxLiftAlong(U, V) + 0.002f      // (113: mashed muscle, not to the bone; 115: from his skin, under our sheet)
                        : bones == 4 ? 0.0065f : bones == 0 ? fatK + (ribs ? 0.012f : 0.022f) : Math.Clamp(R0 * 0.55f, 0.012f, 0.045f);
                    cutDeep.Add(down);
                    cutThrough.Add(true);
                    cutKind.Add(toBone && !Crush ? 2 : 1);
                    mids.Add((u, v, realLen * 0.5f));
                    BurnCraters++;
                    { V3 cp = Skin(u, v, out V3 cn, out _, out _); BurnCraterAt.Add((cp, cn)); }
                }
        }
        // (117) crushed: one or two big splits where he is pressed hardest (owner: "having one or two big splits rather than a bunch of small
        // ones would look better"): 8-18 cm long, gaping 1-2.6 cm, burst down into mashed muscle, ragged
        if (Crush)
        {
            float best0 = 0f;
            for (float gv = lv; gv <= hv; gv += 0.015f) for (float gu = lu; gu <= hu; gu += 0.015f) best0 = Math.Max(best0, StageAt(gu, gv));
            int want = best0 >= 4.2f ? 2 : best0 >= 2.9f ? 1 : 0;
            float dir0 = 0f;
            for (int w = 0, tries = 0; w < want && tries < 5; tries++)
            {
                float bu = 0f, bv = 0f, bs = -99f, bst = 0f;
                for (float gv = lv; gv <= hv; gv += 0.015f)
                    for (float gu = lu; gu <= hu; gu += 0.015f)
                    {
                        float s0 = StageAt(gu, gv);
                        if (s0 < 2.9f || MathF.Abs(gu) > uMost * 0.6f || MathF.Abs(gv) > Hv * 0.6f) continue;
                        // (towards the middle of the sheet, the side the eye was on: the hardest-pressed place alone was often at its edge)
                        float sc = s0 - 2.5f * ((gu / Math.Max(uMost, 0.02f)) * (gu / Math.Max(uMost, 0.02f)) + (gv / Hv) * (gv / Hv));
                        if (sc <= bs || !Fits(gu, gv, 0.012f) || !MineAt(gu, gv, 0.05f)) continue;
                        bool clear = true;
                        foreach (var m0 in mids) { float a0 = gu - m0.U, b0 = gv - m0.V, r0 = m0.R + 0.045f + 0.02f * tries; if (a0 * a0 + b0 * b0 < r0 * r0) { clear = false; break; } }
                        if (clear) { bs = sc; bst = s0; bu = gu; bv = gv; }
                    }
                // (the second beside the first, roughly along it: off on its own it went to the edge of what was pressed, where the game's
                // flattening showed at its ends, bench)
                if (w == 1 && mids.Count > 0)
                {
                    var m1 = mids[mids.Count - 1];
                    float pxs = -MathF.Sin(dir0), pys = MathF.Cos(dir0);
                    bs = -99f;
                    for (int side = -1; side <= 1; side += 2)
                        for (float off1 = 0.065f; off1 <= 0.096f; off1 += 0.015f)
                        {
                            float gu = m1.U + pxs * off1 * side, gv = m1.V + pys * off1 * side;
                            float s0 = StageAt(gu, gv);
                            if (s0 < 2.9f || !Fits(gu, gv, 0.012f) || !MineAt(gu, gv, 0.05f)) continue;
                            float sc = s0 - 2.5f * ((gu / Math.Max(uMost, 0.02f)) * (gu / Math.Max(uMost, 0.02f)) + (gv / Hv) * (gv / Hv));
                            if (sc > bs) { bs = sc; bst = s0; bu = gu; bv = gv; }
                        }
                }
                if (bs <= -99f) break;
                rnd = CellRnd((int)MathF.Round(bu / 0.05f), (int)MathF.Round(bv / 0.05f), 7 + w);
                float u = bu + Fr(-0.01f, 0.01f), v = bv + Fr(-0.01f, 0.01f);
                float q = Math.Clamp((bst - 2.9f) / 2.1f, 0f, 1f);
                float len = (0.08f + 0.10f * q) * Fr(0.85f, 1.15f) * Math.Min(1.3f, sk);
                float dir = w == 1 ? dir0 + Fr(-0.45f, 0.45f) : limb ? 1.5708f + Fr(-0.3f, 0.3f) : Fr(0f, 3.1416f);
                dir0 = dir;
                float gape = (0.008f + 0.010f * q) * Fr(0.85f, 1.15f) * Math.Min(1.4f, sk);
                int M = Math.Clamp((int)(len / 0.003f) + 2, 16, 64);
                var U = new float[M]; var V = new float[M]; var W = new float[M];
                float wob = Fr(0f, 50f), du = MathF.Cos(dir) * len, dv = MathF.Sin(dir) * len, px = -MathF.Sin(dir), py = MathF.Cos(dir);
                for (int j = 0; j < M; j++)
                {
                    float t = j / (M - 1f);
                    float off = (Noise(new V3(t * len * 18f, wob, 3f)) - 0.5f) * 2f * 0.008f + (Noise(new V3(t * len * 90f, wob, 13f)) - 0.5f) * 0.004f;
                    U[j] = u + du * (t - 0.5f) + px * off;
                    V[j] = v + dv * (t - 0.5f) + py * off;
                    float jag = 0.55f + 0.85f * Noise(new V3(t * len * 45f, wob, 9f));
                    W[j] = gape * MathF.Pow(Math.Max(0f, MathF.Sin(3.1415927f * t)), 0.4f) * jag + 0.0002f;
                }
                bool Along(int j) => StageAt(U[j], V[j]) >= 2.3f && MathF.Abs(U[j]) < uMost * 0.8f - (full ? 0.012f : 0f) && MathF.Abs(V[j]) < Hv * 0.8f && MineAt(U[j], V[j], 0.06f);
                int mid = M / 2, e0 = mid, e1 = mid;
                while (e1 + 1 < M && Along(e1 + 1)) e1++;
                while (e0 - 1 >= 0 && Along(e0 - 1)) e0--;
                int n = e1 - e0 + 1;
                if (n < 8) continue;
                if (n < M)
                {
                    U = Part(U, e0, n); V = Part(V, e0, n); W = Part(W, e0, n);
                    W[1] *= 0.55f; W[n - 2] *= 0.55f;
                }
                W[0] = W[n - 1] = 0.0002f;
                float realLen = MathF.Sqrt((U[n - 1] - U[0]) * (U[n - 1] - U[0]) + (V[n - 1] - V[0]) * (V[n - 1] - V[0]));
                if (realLen < 0.03f || TooNear(U, V, W)) continue;
                crk.Add(Boxed(U, V, W));
                cutDeep.Add((bones == 0 ? fatK + (ribs ? 0.014f : 0.026f) : Math.Clamp(R0 * 0.45f, 0.012f, 0.04f)) + MaxLiftAlong(U, V) + 0.002f);
                cutThrough.Add(true);
                cutKind.Add(1);
                mids.Add((u, v, realLen * 0.5f));
                BurnSplits++;
                w++;
            }
        }
        else
        {
            float sp = (Crush ? 0.062f : 0.080f) / sk;
            for (int cj = (int)MathF.Floor(lv / sp); cj <= (int)MathF.Ceiling(hv / sp); cj++)
                for (int ci = (int)MathF.Floor(lu / sp); ci <= (int)MathF.Ceiling(hu / sp); ci++)
                {
                    if (BurnSplits >= (Crush ? 16 : 10)) break;
                    float gu = ci * sp, gv = cj * sp;
                    rnd = CellRnd(ci, cj, 1);      // (each place its own: made anew as the burn grows, nothing moves)
                    float u = gu + Fr(-0.40f, 0.40f) * sp, v = gv + Fr(-0.40f, 0.40f) * sp;
                    if (!Fits(u, v, 0.01f)) continue;
                    float s = StageAt(u, v);
                    float sFrom = Crush ? 2.9f : 4.2f;      // (113: crushed skin bursts where it is squeezed hard, before it is mashed)
                    if (s < sFrom) continue;
                    float q = Math.Clamp((s - sFrom) / (5f - sFrom), 0f, 1f);
                    if (rnd.NextDouble() > (Crush ? 0.42 + 0.45 * q : 0.25 + 0.40 * q)) continue;
                    float len = (0.030f + 0.045f * q) * Fr(0.7f, 1.3f) * Math.Min(1.4f, sk);
                    // (on an arm or a leg the charred skin shrinks round it and splits along it; on his trunk any way)
                    float dir = limb || rnd.NextDouble() < 0.35 ? 1.5708f + Fr(-0.45f, 0.45f) : Fr(0f, 3.1416f);
                    float gape = (0.0015f + 0.0045f * q) * Fr(0.75f, 1.25f) * Math.Min(1.5f, sk) * (Crush ? 1.45f : 1f);      // (115: crushed, burst wider)
                    int M = Math.Clamp((int)(len / 0.003f) + 2, 8, 40);
                    var U = new float[M]; var V = new float[M]; var W = new float[M];
                    float wob = Fr(0f, 50f), du = MathF.Cos(dir) * len, dv = MathF.Sin(dir) * len, px = -MathF.Sin(dir), py = MathF.Cos(dir);
                    for (int j = 0; j < M; j++)
                    {
                        float t = j / (M - 1f), off = (Noise(new V3(t * len * 40f, wob, 3f)) - 0.5f) * 2f * (Crush ? 0.0050f : 0.0022f) * Math.Min(1f, len / 0.04f)
                            + (Crush ? (Noise(new V3(t * len * 110f, wob, 13f)) - 0.5f) * 0.0024f : 0f);      // (115: burst, ragged: they were neat almonds)
                        U[j] = u + du * (t - 0.5f) + px * off;
                        V[j] = v + dv * (t - 0.5f) + py * off;
                        float jag = Crush ? 0.45f + 1.0f * Noise(new V3(t * len * 70f, wob, 9f)) : 0.78f + 0.44f * Noise(new V3(t * len * 70f, wob, 9f));
                        W[j] = gape * MathF.Pow(Math.Max(0f, MathF.Sin(3.1415927f * t)), Crush ? 0.5f : 0.55f) * jag + 0.0002f;
                    }
                    // (only as far as he is burnt through: it runs out where the skin under it still gives)
                    // (and on its own skin, clear of the seam behind it)
                    bool Along(int j) => StageAt(U[j], V[j]) >= (Crush ? 2.6f : 3.9f) && MathF.Abs(U[j]) < uMost * 0.95f - (full ? 0.012f : 0f) && MathF.Abs(V[j]) < Hv * 0.95f && MineAt(U[j], V[j], 0.05f);
                    int mid = M / 2, e0 = mid, e1 = mid;
                    while (e1 + 1 < M && Along(e1 + 1)) e1++;
                    while (e0 - 1 >= 0 && Along(e0 - 1)) e0--;
                    int n = e1 - e0 + 1;
                    if (n < 5) continue;
                    if (n < M)
                    {
                        U = Part(U, e0, n); V = Part(V, e0, n); W = Part(W, e0, n);
                        W[1] *= 0.55f; W[n - 2] *= 0.55f;
                    }
                    W[0] = W[n - 1] = 0.0002f;
                    float realLen = MathF.Sqrt((U[n - 1] - U[0]) * (U[n - 1] - U[0]) + (V[n - 1] - V[0]) * (V[n - 1] - V[0]));
                    if (realLen < 0.015f || TooNear(U, V, W)) continue;
                    crk.Add(Boxed(U, V, W));
                    float fatHere = fatK * (0.8f + 0.4f * Noise(new V3((u + U0) * 14f, (v + V0) * 14f, s1 + 31f)));
                    // (115: crushed, the sheet stands off his flattened skin by up to a cm: the split as deep again, or the game's skin showed in it, bench)
                    cutDeep.Add(DermD + 0.0006f + fatHere * (0.35f + 0.65f * q) + q * q * 0.010f + (Crush ? MaxLiftAlong(U, V) + 0.002f : 0f));
                    cutThrough.Add(q > 0.7f);
                    cutKind.Add(0);
                    mids.Add((u, v, realLen * 0.5f));
                    BurnSplits++;
                }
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
        // its outline (for the log, and whether two of them meet): the burnt part
        for (int i = 0; i < Round; i++)
        {
            float a = 6.2831853f * i / Round, x = MathF.Cos(a) * hand, y = MathF.Sin(a), last = 0.004f;
            for (float s = 0.004f; s < 0.32f; s += 0.004f)
            {
                float u = cu + x * s, v = cv + y * s;
                if (MathF.Abs(u) > Hu || MathF.Abs(v) > Hv) break;
                if (StageAt(u, v) >= 0.4f) last = s;
            }
            rim[i] = last;
        }
        Mean = 0f;
        foreach (float f in rim) Mean += f / Round;
        Deepest = 0f;
        foreach (float d in cutDeep) Deepest = Math.Max(Deepest, d);
        Thick = Far(At + Out * 0.01f, Out * -1f, R0 * 3.2f) - 0.01f;
        if (!(Thick > R0 * 0.9f)) Thick = R0 * 1.8f;
        Thick = Math.Min(Thick, R0 * 2.6f);

        // ---------------------------------------------------------------- where his dead skin has come off (stage ~2.7-4.4)
        var peels = new List<(float U, float V, float R, float Lip, float LipH, float Sd)>();
        {
            // (103: fewer, in places (a slow noise says where), never over one another)
            float sp = 0.065f / sk;
            for (int cj = (int)MathF.Floor(lv / sp); cj <= (int)MathF.Ceiling(hv / sp); cj++)
                for (int ci = (int)MathF.Floor(lu / sp); ci <= (int)MathF.Ceiling(hu / sp); ci++)
                {
                    if (peels.Count >= (FineStage ? 0 : Crush ? 8 : 14)) break;      // (117: crushed, fewer: the big splits are what it is about)
                    float gu = ci * sp, gv = cj * sp;
                    rnd = CellRnd(ci, cj, 2);      // (each place its own: made anew as the burn grows, nothing moves)
                    float u = gu + Fr(-0.42f, 0.42f) * sp, v = gv + Fr(-0.42f, 0.42f) * sp;
                    float s = StageAt(u, v);
                    if (Crush ? s < 2.5f : s < 2.8f || s > 4.5f) continue;      // (113: crushed: skin torn off the mashed flesh, the more the flatter)
                    float ramp = Math.Clamp((s - (Crush ? 2.5f : 2.8f)) / (Crush ? 1.5f : 0.8f), 0f, 1f);
                    float patch = Step01(0.42f, 0.62f, Noise(new V3((u + U0) * 8f, (v + V0) * 8f, s1 + 77f)));
                    if (Crush) patch = 0.45f + 0.55f * patch;      // (115: torn off all over where it is crushed hard, not in a few places)
                    if (rnd.NextDouble() > (Crush ? 0.28 + 0.45 * ramp : 0.15 + 0.35 * ramp) * patch) continue;
                    float R = (0.012f + 0.020f * ramp) * Fr(0.75f, 1.3f) * Math.Min(1.3f, sk);      // (wider as it burns deeper: never smaller when made anew)
                    if (!Fits(u, v, R * 1.25f)) continue;
                    if (Gap(u, v) > -(R * 1.3f + 0.012f)) continue;
                    bool over = false;
                    foreach (var p in peels) { float du0 = u - p.U, dv0 = v - p.V, rr = (R + p.R) * 1.3f + 0.006f; if (du0 * du0 + dv0 * dv0 < rr * rr) { over = true; break; } }
                    if (over) continue;
                    peels.Add((u, v, R, Fr(0.0018f, 0.0042f), Fr(0.0012f, 0.0028f), Fr(0f, 50f)));
                    BurnPeels++;
                }
        }
        // how far into a peeled patch (m: > 0 raw under it, -lip..0 its loose edge), its edge's height, which way its middle is
        float PeelAt(float u, float v, out float lip, out float lipH, out float tu, out float tv)
        {
            float best = -9f; lip = 0.004f; lipH = 0f; tu = tv = 0f;
            foreach (var p in peels)
            {
                float du0 = u - p.U, dv0 = v - p.V;
                if (MathF.Abs(du0) > p.R * 1.3f + p.Lip || MathF.Abs(dv0) > p.R * 1.3f + p.Lip) continue;
                float d = MathF.Sqrt(du0 * du0 + dv0 * dv0), th = MathF.Atan2(dv0, du0);
                float rr = p.R * (0.74f + 0.36f * Noise(new V3(MathF.Cos(th) * 1.7f + p.Sd, MathF.Sin(th) * 1.7f, s1)) + 0.14f * Noise(new V3(MathF.Cos(th) * 5f + p.Sd, MathF.Sin(th) * 5f, s1 + 3f)));
                float into = rr - d;
                if (into + p.Lip > best + lip) { best = into; lip = p.Lip; lipH = p.LipH; tu = d > 1e-5f ? -du0 / d : 0f; tv = d > 1e-5f ? -dv0 / d : 0f; }
            }
            return best;
        }

        // ---------------------------------------------------------------- blisters where he is burnt partway through (~1.7-3.7)
        var blis = new List<(float U, float V, float R, float E, float Ca, float Sa, float H, bool Popped)>();
        {
            // (103: owner, "too many blisters. There should be some, just not enough to make him look completely spotted all over": a
            // few, bigger, in groups where a slow noise lets them be, none over another, a patch or a split)
            float sp = 0.028f / sk;
            for (int cj = (int)MathF.Floor(lv / sp); cj <= (int)MathF.Ceiling(hv / sp); cj++)
                for (int ci = (int)MathF.Floor(lu / sp); ci <= (int)MathF.Ceiling(hu / sp); ci++)
                {
                    float gu = ci * sp, gv = cj * sp;
                    rnd = CellRnd(ci, cj, 3);      // (each place its own: made anew as the burn grows, nothing moves)
                    if (blis.Count >= 40 || Crush) break;
                    float u = gu + Fr(-0.42f, 0.42f) * sp, v = gv + Fr(-0.42f, 0.42f) * sp;
                    float s = StageAt(u, v);
                    if (s < 1.6f || s > 4.0f) continue;
                    float ramp = Math.Clamp((s - 1.6f) / 0.8f, 0f, 1f), fade = 1f - Step01(3.4f, 4.0f, s);      // (Step01 wants its edges low to high: the other way round it is 0)
                    float patch = Step01(0.38f, 0.58f, Noise(new V3((u + U0) * 11f, (v + V0) * 11f, s1 + 51f)));
                    if (rnd.NextDouble() > (0.12 + 0.40 * ramp) * patch * fade * Math.Min(1.5f, k)) continue;
                    float R = (0.006f + 0.008f * ramp * Fr(0.35f, 1f)) * (rnd.NextDouble() < 0.15 ? 1.6f : 1f);      // (they swell as it burns on)
                    float E = Fr(1f, 1.6f), A = Fr(0f, 3.1416f);
                    if (!Fits(u, v, R * E * 1.1f)) continue;
                    if (Gap(u, v) > -(R * E + 0.006f)) continue;
                    if (PeelAt(u, v, out float lip0, out _, out _, out _) > -(lip0 + R * E + 0.006f)) continue;
                    bool over = false;
                    foreach (var b in blis) { float du0 = u - b.U, dv0 = v - b.V, rr = R * E + b.R * b.E + 0.003f; if (du0 * du0 + dv0 * dv0 < rr * rr) { over = true; break; } }
                    if (over) continue;
                    bool popped = s > 2.6f && (s > 3.5f || rnd.NextDouble() < 0.15 + 0.45 * Math.Clamp((s - 2.6f) / 1.0f, 0f, 1f));      // (burnt deeper, burst: never whole again)
                    blis.Add((u, v, R, E, MathF.Cos(A), MathF.Sin(A), Math.Min(R * Fr(0.20f, 0.36f), 0.0045f), popped));
                    BurnBlisters++;
                    if (popped) BurnPopped++;
                }
        }
        // a blister there: how high its roof stands (m), and where in it that is: 0.5 + 0.5 x (1 - d), d = how far out (1 its foot, 0 its
        // middle; 0 from 2 out), < 0 if burst. Straight in d, so the foot lies where it should between the points of the sheet (cut off at
        // the foot, its outline was spiky, bench 101)
        float BlisterAt(float u, float v, out float share)
        {
            float best = 0f; share = 0f;
            foreach (var b in blis)
            {
                float du0 = u - b.U, dv0 = v - b.V, reach = b.R * b.E * 2.05f;
                if (MathF.Abs(du0) > reach || MathF.Abs(dv0) > reach) continue;
                float x = (du0 * b.Ca + dv0 * b.Sa) / b.E, y = -du0 * b.Sa + dv0 * b.Ca;
                float d = MathF.Sqrt(x * x + y * y) / b.R;
                d += 0.07f * (Noise(new V3((u + U0) * 260f, (v + V0) * 260f, s1 + 17f)) - 0.5f);
                if (d >= 2f) continue;
                float at = 0.5f + 0.5f * Math.Clamp(1f - d, -1f, 1f);
                if (at <= MathF.Abs(share)) continue;
                if (b.Popped)
                {
                    // (burst: its roof fallen in, wrinkled, torn off the raw base in places)
                    share = -at;
                    best = b.H * 0.22f * MathF.Pow(Math.Max(0f, 1f - d * d), 0.6f) * (0.6f + 0.8f * Noise(new V3((u + U0) * 520f, (v + V0) * 520f, s1 + 29f)));
                }
                else
                {
                    share = at;
                    best = d < 1f ? b.H * MathF.Pow(1f - d * d, 0.7f) : 0f;
                }
            }
            return best;
        }

        // ---------------------------------------------------------------- his skin as ours over all of it
        const float Lift = 0.0011f;
        // (103: about as many points whatever the part: the sheet covers all of it now, burnt a little or a lot; ~20k, up to 16 parts a body)
        float area = Math.Max(keptCells * cellU * cellV, 1e-4f);
        // (116: crushed, ~11k: a flattened chest's sheet had 76k points, 13 of them over a body, part of the lag the owner saw; its look is the shader's)
        float step = Crush ? Math.Clamp(MathF.Sqrt(area / 11000f), 0.0022f, 0.0045f) : Math.Clamp(MathF.Sqrt(area / (FineStage ? 20000f : 13000f)), FineStage ? 0.0009f : 0.0021f, FineStage ? 0.0034f : 0.0040f);
        int NA = (int)MathF.Ceiling((hu - lu) / step) + 1, NB = (int)MathF.Ceiling((hv - lv) / step) + 1;
        float stepU = full ? (hu - lu) / (NA - 1) : step;      // (all the way round: its last column the first one again)
        int all = NA * NB;
        var pu = new float[all]; var pv = new float[all]; var gap0 = new float[all]; var ou = new float[all]; var ov = new float[all];
        var ok = new bool[all];
        var P = new V3[all]; var B0 = new V3[all]; var Nn = new V3[all]; var Hh = new float[all]; var Ed = new float[all]; var Skm = new V3[all]; var Wt = new V4[all]; var Kd = new float[all]; var Bl = new float[all]; var Ca = new float[all];
        int theirs = 0;
        Parallel.For(0, NB, j =>
        {
            for (int i = 0; i < NA; i++)
            {
                int q = j * NA + i;
                float u = lu + i * stepU, v = lv + j * step;
                if ((!full && MathF.Abs(u) > Hu * 0.985f) || MathF.Abs(v) > Hv * 0.985f) continue;
                float g = gap0[q] = Gap(u, v), s = StageAt(u, v);
                if (s < (FineStage ? 0.02f : 0.15f) && g < -0.012f) continue;
                ou[q] = u; ov[q] = v;
                if (g > -0.6f * step) Snap(ref u, ref v);
                if (!HasClaim && OtherF(u, v)) continue;
                pu[q] = u; pv[q] = v;
                // (at most 6 cm: past a split's box Gap jumps to ~12 m, and across that jump the shader's value overshot to ~0 at the triangles'
                // edges, a dotted line of crust along the box's straight sides, bench 101)
                float ed = Math.Min(Math.Max(0f, -Gap(u, v)), 0.06f);
                float into = PeelAt(u, v, out float lip, out float lipH, out float tu, out float tv);
                float bh = BlisterAt(u, v, out float share);
                // (the loose edge of a peeled patch: curled up, a little over the raw part)
                // (H straight across both its edges, on out past it to 0.005, so the shader finds them where they are between the points: cut off at
                // 0.02 outside it, its outline was a saw, bench 101. Never under 0.004: the wound shader pushes that in under his skin)
                float lu1 = u, lv1 = v, up = 0f, H = 0.02f + 0.03f * Math.Max(-0.5f, 1f + into / lip);
                if (into > 0f) H = 0.05f + Math.Min(0.30f, 20f * into);
                else if (into > -lip)
                {
                    float l = 1f + into / lip;
                    up = lipH * MathF.Pow(l, 1.3f);
                    lu1 += tu * up * 0.6f; lv1 += tv * up * 0.6f;
                }
                // (a split's edge: the crust curls up off it)
                up += 0.0011f * (1f - Step01(0f, 0.005f, ed)) * (crk.Count > 0 ? 1f : 0f);
                V3 sn = Skin(lu1, lv1, out V3 ns, out V4 w, out _, out float cl, out float cv, out float rb);
                // (103: another part's skin: its own sheet lies there. In between both fade, cl -0.15..0.10: uv2.y)
                if (cl < -0.15f || cv < 0.8f) { System.Threading.Interlocked.Increment(ref theirs); continue; }
                ok[q] = true;
                V3 p = Dented(lu1, lv1, ns, out V3 nd);
                P[q] = p + nd * (Lift + up + bh + (Crush ? 0.0015f * Math.Min(1f, s / 2f) : 0f));      // (113: a little more over the game's flattened skin)
                Nn[q] = nd; B0[q] = p;
                Hh[q] = H;
                Ed[q] = ed;
                Kd[q] = 0.08f * Math.Clamp(s + (ToBindM != null ? Mottle(BindOf(sn)) : 0f), 0f, 5f);      // (104: its mottle baked in, the same on both sheets where two meet)
                Bl[q] = 0.0009f * Math.Clamp(share, -1f, 1f);
                // (its share fades out over the claim -0.15..0: there the part beside it claims the skin, its own sheet all there, so
                // the two together cover it; and over the last of the lattice where the burn would end in a straight line, bench 103)
                // (182: towards skin that isn't burnt that border ran straight along his triangles: frayed)
                float fr = cl - 0.34f * (1f - Math.Clamp(rb, 0f, 1f)) * Noise((ToBindM != null ? BindOf(sn) : sn) * 75f + new V3(3f, 7f, 1f));
                Ca[q] = Step01(-0.15f, 0.6f * (1f - Math.Clamp(rb, 0f, 1f)), fr) * Step01(0.80f, 0.88f, cv) * (1f - Step01(Hv * 0.90f, Hv * 0.985f, MathF.Abs(ov[q])))
                        * (full ? 1f : 1f - Step01(Hu * 0.92f, Hu * 0.985f, MathF.Abs(ou[q])));
                Skm[q] = MapAt(u, v); Wt[q] = w;
            }
        });
        BurnTheirs = theirs;
        // (all the way round: its two ends one place on him, so nothing shows where they meet)
        if (full)
            for (int j = 0; j < NB; j++)
            {
                int a = j * NA, b = a + NA - 1;
                ok[b] = ok[a]; P[b] = P[a]; B0[b] = B0[a]; Nn[b] = Nn[a]; Hh[b] = Hh[a]; Ed[b] = Ed[a]; Kd[b] = Kd[a]; Bl[b] = Bl[a]; Ca[b] = Ca[a]; Skm[b] = Skm[a]; Wt[b] = Wt[a];
            }
        // (normals off the sheet as it now stands: the domes lit as domes)
        var Nf = new V3[all];
        Parallel.For(0, NB, j =>
        {
            for (int i = 0; i < NA; i++)
            {
                int q = j * NA + i;
                if (!ok[q]) continue;
                int il = i > 0 && ok[q - 1] ? q - 1 : q, ir = i + 1 < NA && ok[q + 1] ? q + 1 : q, jd = j > 0 && ok[q - NA] ? q - NA : q, ju = j + 1 < NB && ok[q + NA] ? q + NA : q;
                // (182: how it stands off his skin tilts it, on top of his skin's own smooth shading: its flat triangles showed)
                V3 nn = Nn[q], n0 = nn;
                if (il != ir && jd != ju) { nn = Unit(Cross(P[ir] - P[il], P[ju] - P[jd])); n0 = Unit(Cross(B0[ir] - B0[il], B0[ju] - B0[jd])); }
                if (Dot(nn, Nn[q]) < 0f) nn = nn * -1f;
                if (Dot(n0, Nn[q]) < 0f) n0 = n0 * -1f;
                Nf[q] = Dot(nn, Nn[q]) <= 0.05f ? Nn[q] : Dot(n0, Nn[q]) > 0.3f ? Unit(Nn[q] + nn - n0) : nn;
            }
        });
        if (full) for (int j = 0; j < NB; j++) { int a = j * NA, b = a + NA - 1; if (ok[a]) Nf[a] = Nf[b] = Unit(Nf[a] + Nf[b]); }
        // (104) where it is burnt black: smoke, sparks and flakes of ash come off there (FlowCore.BurnFx.cs), most off the blackest
        {
            var hot = new List<int>();
            for (int q = 0; q < all && !Crush; q++) if (ok[q] && Kd[q] >= 0.08f * 4.1f && Ca[q] > 0.5f) hot.Add(q);
            int nh = Math.Min(hot.Count, 40);
            if (nh > 0)
            {
                BurnHotP = new V3[nh]; BurnHotN = new V3[nh]; BurnHotS = new float[nh];
                for (int i = 0; i < nh; i++) { int q = hot[(int)((i + 0.5f) * hot.Count / nh) % hot.Count]; BurnHotP[i] = P[q]; BurnHotN[i] = Nf[q]; BurnHotS[i] = Kd[q] / 0.08f; }
            }
        }
        var id = new int[all];
        for (int q = 0; q < all; q++)
        {
            id[q] = -1;
            if (!ok[q]) continue;
            m.Bend = Wt[q];
            int v1 = id[q] = m.Add(P[q], Kd[q], Ed[q], Bl[q], Ca[q]);
            m.N[v1] = Nf[q]; m.H[v1] = Hh[q]; m.Sk[v1] = Skm[q];
        }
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
        var triWay = new sbyte[Math.Max(0, (NA - 1) * (NB - 1) * 2)];
        Parallel.For(0, Math.Max(0, NB - 1), j =>
        {
            for (int i = 0; i + 1 < NA; i++) { int a = j * NA + i, b = a + 1, c = a + NA, d = c + 1, kk = (j * (NA - 1) + i) * 2; triWay[kk] = SkinTri(a, b, c); triWay[kk + 1] = SkinTri(b, d, c); }
        });
        for (int j = 0; j + 1 < NB; j++)
            for (int i = 0; i + 1 < NA; i++)
            {
                int a = j * NA + i, b = a + 1, c = a + NA, d = c + 1, kk = (j * (NA - 1) + i) * 2;
                for (int h = 0; h < 2; h++)
                {
                    sbyte way = triWay[kk + h];
                    if (way == 0) continue;
                    int x = h == 0 ? a : b, y = h == 0 ? b : d, z = c;
                    if (way > 0) { m.T.Add(id[x]); m.T.Add(id[y]); m.T.Add(id[z]); } else { m.T.Add(id[x]); m.T.Add(id[z]); m.T.Add(id[y]); }
                }
            }
        if (m.T.Count == 0) return (null, null);

        // ---------------------------------------------------------------- in the splits
        Floor = 0f;
        var edgeSpots = new List<(V3 P, V4 W, V3 Floor)>();
        var lids = new List<(float U, float V, float Re)[]>();
        for (int ci = 0; ci < crk.Count; ci++)
        {
            var (U, V, W, _, _, _, _) = crk[ci];
            float deep = Math.Min(cutDeep[ci], Math.Max(0.006f, 0.60f * Thick));
            bool through = cutThrough[ci];
            int crater = cutKind[ci];
            var cs = new List<(float U, float V, float Du, float Dv, float W)>();
            for (int j = 0; j + 1 < U.Length; j++)
            {
                float du = U[j + 1] - U[j], dv = V[j + 1] - V[j], l = MathF.Sqrt(du * du + dv * dv);
                if (l < 1e-6f) continue;
                int n = Math.Max(1, (int)MathF.Ceiling(l / 0.0015f));
                for (int s = 0; s < n; s++) { float t = s / (float)n; cs.Add((U[j] + du * t, V[j] + dv * t, du / l, dv / l, W[j] + (W[j + 1] - W[j]) * t)); }
                if (j + 2 == U.Length) cs.Add((U[j + 1], V[j + 1], du / l, dv / l, W[j + 1]));
            }
            int nS = cs.Count;
            if (nS < 3) continue;
            float wTop = 0f;
            foreach (var c in cs) wTop = Math.Max(wTop, c.W);
            var sides = new Side[2];
            var mid = new V3[nS]; var run = new V3[nS]; var fh = new float[nS]; var fat = new float[nS]; var crust = new float[nS];
            Parallel.For(0, nS, j =>
            {
                var (u1, v1, du, dv, _) = cs[j];
                mid[j] = Drawn(u1, v1, out _);
                run[j] = Unit(Drawn(u1 + du * 0.0015f, v1 + dv * 0.0015f, out _) - Drawn(u1 - du * 0.0015f, v1 - dv * 0.0015f, out _));
            });
            for (int j = 0; j < nS; j++)
            {
                var (u1, v1, _, _, w) = cs[j];
                float share = Math.Min(1f, w / Math.Max(wTop, 1e-4f));
                fh[j] = Math.Max(0.0012f, deep * (0.25f + 0.75f * MathF.Pow(share, 0.6f)) * (0.85f + 0.3f * Noise(new V3((u1 + U0) * 60f, (v1 + V0) * 60f, s1 + 3f))));
                fat[j] = fatK * (0.8f + 0.4f * Noise(new V3((u1 + U0) * 14f, (v1 + V0) * 14f, s1 + 31f)));
                crust[j] = 0.0009f + 0.0008f * Noise(new V3((u1 + U0) * 90f, (v1 + V0) * 90f, s1 + 41f));
            }
            for (int j = 0; j < nS; j++) Floor = Math.Max(Floor, fh[j]);
            for (int si = 0; si < 2; si++)
            {
                float sd = si == 0 ? -1f : 1f;
                var e = sides[si] = new Side { Re = new float[nS], Open = new bool[nS], Ne = new V3[nS], Pe = new V3[nS], We = new V4[nS] };
                int cci = ci;
                Parallel.For(0, nS, j =>
                {
                    var (u1, v1, du, dv, w) = cs[j];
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
                Parallel.For(0, nS, j =>
                {
                    var (u1, v1, du, dv, _) = cs[j];
                    float px = -dv * sd, py = du * sd, re = e.Re[j];
                    float bump = 0.0016f * (Noise(new V3((u1 + U0) * 160f, (v1 + V0) * 160f, s1 + 61f + sd)) - 0.5f);
                    for (int r = 0; r < GashRows; r++)
                    {
                        var (d, inset, kind, layer) = Crush ? CrushRow(r, re, fh[j], fat[j], crater > 0 || through) : BurnRow(r, re, fh[j], fat[j], crust[j], through, crater);
                        if (r >= 1 && r < GashRows - 1) d = Math.Min(d + bump * Math.Min(1f, d / 0.004f), fh[j]);
                        inset = Math.Min(inset, re);
                        float u = u1 + px * (re - inset), v = v1 + py * (re - inset);
                        // (the crust's edge curls up off the split, as the sheet's lip beside it)
                        V3 p = Drawn(u, v, out _) - e.Ne[j] * d + (r == 0 ? e.Ne[j] * 0.0011f : default);
                        int kq = j * GashRows + r;
                        pos[kq] = p;
                        kindAt[kq] = kind;
                        layerAt[kq] = layer;
                        downAt[kq] = Math.Max(0f, d);
                    }
                });
                for (int j = 0; j < nS; j++)
                {
                    pit.Bend = e.We[j];
                    for (int r = 0; r < GashRows; r++)
                    {
                        int kq = j * GashRows + r;
                        int q = ids[kq] = pit.Add(pos[kq], kindAt[kq], layerAt[kq], 0f, 1f);
                        pit.Shut[q] = run[j]; pit.H[q] = downAt[kq];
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
            var lid = new (float U, float V, float Re)[nS + 2];
            for (int j = 0; j < nS; j++) lid[j + 1] = (cs[j].U, cs[j].V, Math.Max(sides[0].Re[j], sides[1].Re[j]));
            lid[0] = (cs[0].U - cs[0].Du * 0.0012f, cs[0].V - cs[0].Dv * 0.0012f, 0f);      // (its ends only just past the split: farther a red tip of the meat behind it showed, bench 101)
            lid[nS + 1] = (cs[nS - 1].U + cs[nS - 1].Du * 0.0012f, cs[nS - 1].V + cs[nS - 1].Dv * 0.0012f, 0f);
            lids.Add(lid);
        }

        bool anyPit = pit.T.Count > 0;
        if (anyPit)
        {
            // how much light gets in there: the map of heights, from the walls and his skin
            half = 0.02f;
            for (int q = 0; q < all; q++) { if (!ok[q] || gap0[q] < -0.03f) continue; Lay(P[q], out float a, out float b); half = Math.Max(half, Math.Max(MathF.Abs(a), MathF.Abs(b))); }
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
            Shade(pit, m);
            foreach (var l in lids)
            {
                var sl = new int[l.Length * 3];
                for (int j = 0; j < l.Length; j++)
                {
                    int j0 = Math.Max(0, j - 1), j1 = Math.Min(l.Length - 1, j + 1);
                    float du = l[j1].U - l[j0].U, dv = l[j1].V - l[j0].V, len = Math.Max(MathF.Sqrt(du * du + dv * dv), 1e-6f), px = -dv / len, py = du / len, w = l[j].Re + (j == 0 || j == l.Length - 1 ? 0.0006f : 0.0012f) + (Crush ? 0.0036f : 0f);      // (113: its sheet stands off the game's flattened skin: the lid wider, none of that seen beside the split)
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
                // (115: crushed, a cap past each end: the hole in the sheet runs on a little past its last point, and the game's flattened
                // skin showed there as green wedges at the tips, bench)
                if (Crush && l.Length >= 2)
                    for (int e = 0; e < 2; e++)
                    {
                        int j = e == 0 ? 0 : l.Length - 1, jn = e == 0 ? 1 : l.Length - 2;
                        float tu = l[j].U - l[jn].U, tv = l[j].V - l[jn].V, tl = Math.Max(MathF.Sqrt(tu * tu + tv * tv), 1e-6f), w = l[j].Re + 0.0006f + 0.0036f;
                        int cap = LidPoint(pit, l[j].U + tu / tl * w, l[j].V + tv / tl * w);
                        V3 o = pit.N[sl[j * 3 + 1]];
                        TriOut(pit, sl[j * 3], sl[j * 3 + 1], cap, o); TriOut(pit, sl[j * 3 + 1], sl[j * 3 + 2], cap, o);
                    }
            }
        }

        // ---- places on it (it goes when he is cut apart through them) and its floor
        if (edgeSpots.Count == 0)
        {
            var pts = new List<int>();
            for (int q = 0; q < all; q++) if (ok[q] && Kd[q] >= 0.08f * 0.4f) pts.Add(q);
            for (int i = 0; i < 16 && pts.Count > 0; i++) { int q = pts[(int)((i + 0.5f) * pts.Count / 16f) % pts.Count]; edgeSpots.Add((P[q], Wt[q], P[q] - Nn[q] * 0.004f)); }
        }
        if (edgeSpots.Count > 0)
            for (int i = 0; i < 16; i++)
            {
                var (p, w, fl) = edgeSpots[(int)((i + 0.5f) * edgeSpots.Count / 16f) % edgeSpots.Count];
                EdgeAt.Add(p); EdgeW.Add(w); FloorAt.Add(fl);
            }
        TornHead.Finish(m);
        if (anyPit) TornHead.Finish(pit);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null; skinCl = skinCv = null;
        return (m, anyPit ? pit : null);
    }
}
}
