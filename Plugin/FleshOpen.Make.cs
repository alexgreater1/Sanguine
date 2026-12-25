using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarlFlow
{

/// <summary>
/// What is made where flesh was torn open (the other half of FleshOpen.cs: where, how wide, how deep).
/// It was a window in a thin skin with whole ribs across a dark room ("just the top layer of skin comes off and you can
/// see in him, it looks very hollow"). Now it is flesh that was shot away: his skin is dragged in over the edge and torn
/// off raggedly; under it lie the layers of him, cut through: fat, muscle, going down in steps to a mess of torn lumps;
/// ribs stick out of that, broken off short and pushed in. One can't look past it into him.
/// All of it is a height over the plane across the way out (Lay, From): where a rib lies open and how much light gets
/// to each bit is read off a map of those heights.
/// The pit's points carry: uv.x what it is (1 flesh, 2 bone, 3 broken bone, 9 the lid), uv.y which layer (flesh: 1 fat,
/// 2 muscle, 3 torn up, 4 clotted blood, 5 pale: lung, sinew) or how far from where it broke (bone, m); uv2: how hollow
/// it is there, how much light gets to it; tangent: the way its fibres run, how deep in him (m). (CarlFlowFlesh.cginc)
/// The big loops run on all of the processor's cores (Parallel): it has to be there the moment he is hit.
/// The same seed has to give the same wound, only wider and deeper: it is made anew with every hit. So each thing on it
/// has a Random of its own, and what varies from place to place hangs on the place on him (U0, V0).
/// </summary>
internal sealed partial class FleshOpen
{
    private int spokes, rows;
    private float[] lip, eu, ev, sunkAt, rimH;               // the edge, spoke by spoke: how far from its middle, where (u, v), how far the game dents him there, how far down it lies
    private V3 side1, side2, fib, fibA, fibB;                // the plane across the way out; the way his fibres run there, and across them
    private float[] goesIn, ragged;                          // how far his skin goes on over the edge, how ragged it is there
    private float inner, ks, s1, roll, rollD, fatty, uneven; // how far in its innermost place is; how thick his layers are drawn
    private V3[] shaft;                                      // where it goes deeper: u, v (from its middle), how much
    private float shaftR;

    private float Lay(V3 p, out float a, out float b) { V3 d = p - At; a = Dot(d, side1); b = Dot(d, side2); return -Dot(d, Out); }
    private V3 From(float a, float b, float h) => At + side1 * a + side2 * b - Out * h;
    private static float Mix1(float a, float b, float t) => a + (b - a) * t;

    // (158) The same hole as he lies now: only what stands on him round it, point for point the same, so it can move there (FlowCore.
    // Hanging.cs). Works on a copy: can run beside the game.
    public TornHead.Part Turned(V3 down, bool ribs, int bones, float seed, float hard, Func<BodyNow> now = null)
    {
        var f = (FleshOpen)MemberwiseClone();
        f.EdgeAt = new(); f.FloorAt = new(); f.EdgeW = new();
        f.Down = down; f.onlySkin = true;
        f.Now = now; f.bodyNow = null; f.DrapeMs = f.DrapedIn = f.DrapedMost = 0f;
        var m = (f.Pulled ? f.MakePulled(ribs, bones, seed) : f.Make(ribs, bones, seed, hard)).Stands;
        DrapeMs = f.DrapeMs; DrapedIn = f.DrapedIn; DrapedMost = f.DrapedMost;
        return m;
    }

    // Stands: what stands on him round the hole (his skin dragged in, flaps of it, shreds). Pit: the hole itself, with a
    // lid over it that marks where it can be seen (CarlFlowPit.shader).
    // ribs: across a chest. bones: 0 none near (a trunk), 1 one (upper arm, thigh), 2 two alike, 3 a thick and a thin one.
    public (TornHead.Part Stands, TornHead.Part Pit) Make(bool ribs, int bones, float seed, float hard)
    {
        var m = new TornHead.Part { Bends = true };
        var pit = new TornHead.Part { Bends = true };
        var rnd = new Random((int)(seed * 99991f) + 71);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        s1 = seed * 41f + 5f;
        Skull = bones == 4;                                  // (99: a hole in his head)
        Small |= Skull;                                      // (100: or a bullet's hole anywhere: set by the caller)
        float Loop(float a, float f, float s) => Noise(new V3(MathF.Cos(a) * f + s, MathF.Sin(a) * f + s * 1.7f, s * 0.37f));
        float Apart(float a, float b) { float d = MathF.Abs(a - b) % 6.2831853f; return Math.Min(d, 6.2831853f - d); }
        V3 across = Cross(Up, Out);
        side1 = Unit(Dot(across, across) > 0.02f ? across : E2 - Out * Dot(E2, Out));
        side2 = Cross(Out, side1);

        // ---------------------------------------------------------------- its edge
        spokes = Math.Clamp((int)(6.2831853f * Mean / 0.0027f), 104, 280);
        rows = Math.Clamp((int)(Mean / 0.0015f), 24, 54);
        if (Small) rows = (Skull ? SkullHead : BodyHead) + Math.Clamp((int)(Mean / 0.0010f), 14, 34);      // (99: the rows through his scalp and skull, then his brain)
        skAt = null;
        lip = new float[spokes]; eu = new float[spokes]; ev = new float[spokes]; sunkAt = new float[spokes]; rimH = new float[spokes];
        float lead = Math.Clamp(0.09f * Mean, 0.0025f, 0.0065f);
        for (int i = 0; i < spokes; i++) { float q = i * (float)Round / spokes; int a = (int)q; lip[i] = Mix1(rim[a % Round], rim[(a + 1) % Round], q - a) + lead; }
        // (torn on into his skin here and there)
        // (87, an exit wound: split open in a star, 4-7 tears out from it, its edge turned out between them)
        bool exit = Why == 7, peel = Why == 8;
        // (110, crushed open by a machine: his skin bursts, torn on into it in many places)
        int tears = exit ? 4 + rnd.Next(4) : Why == 3 || peel ? rnd.Next(2) : Why == 10 ? 3 + rnd.Next(4) : rnd.Next(4);
        float star = exit ? F(0f, 6.2831853f) : 0f;
        var tearAt = new List<float>(tears);
        for (int q = 0; q < tears; q++)
        {
            float at = F(0f, 6.2831853f), len = Mean * F(0.06f, 0.17f), wide = Math.Max(len * F(0.60f, 1.05f), 0.0060f), bow = F(0.70f, 1.10f);      // (thin ones stood out of it like thorns)
            if (exit) { at = star + (q + F(-0.28f, 0.28f)) * 6.2831853f / tears; len = Mean * F(0.40f, 0.85f); wide = Math.Max(len * F(0.26f, 0.46f), 0.0042f); bow = F(0.55f, 0.85f); }
            tearAt.Add(at);
            for (int i = 0; i < spokes; i++)
            {
                float az = 6.2831853f * i / spokes, off = Apart(az, at) * lip[i] / Math.Max(wide, 2.1f * 6.2831853f * Mean / spokes);
                if (off < 1f) lip[i] += len * MathF.Pow(1f - off, bow);
            }
        }
        for (int i = 0; i < spokes; i++)
        {
            float az = 6.2831853f * i / spokes, x = MathF.Cos(az) * hand, y = MathF.Sin(az);
            // (never off the lattice, nor onto an arm, a leg or his head)
            for (; lip[i] > 0.008f; lip[i] -= 0.002f)
            {
                float u = cu + x * (lip[i] + 0.016f), v = cv + y * (lip[i] + 0.016f);
                if (MathF.Abs(u) > Hu * 0.985f || MathF.Abs(v) > Hv * 0.985f) continue;
                Cell(u, v, out int c, out float fx, out float fy);
                if (Mix(this.F, c, fx, fy) < 0.72f) break;
            }
            eu[i] = cu + x * lip[i]; ev[i] = cv + y * lip[i];
        }
        for (int i = 0; i < spokes; i++)
        {
            sunkAt[i] = Math.Min(Deep(eu[i], ev[i]), 0.010f);
            rimH[i] = Lay(Skin(eu[i], ev[i], out _, out _, out _), out _, out _);
        }

        // (8) Skin peeled off: one big flap of it, torn loose the way the pellets went and still on him at that end of it. As long
        // as the strip it came off, folded back over his skin past that end; or, as he lies, turned up off him or hanging from it
        // (bent about that end as one piece, so its strips never cross).
        float[] peelW = null;
        float peelU = 0f, peelV = 0f, peelCurl = 0f;
        PeelLong = 0f; PeelTurn = 0f; PeelHangs = false;
        if (peel)
        {
            peelW = new float[spokes];
            float pl = MathF.Sqrt(PeelU * PeelU + PeelV * PeelV);
            if (pl > 1e-4f) { peelU = PeelU / pl; peelV = PeelV / pl; }
            else
            {
                // (not known which way: it hangs on at its lowest side, or anywhere)
                float a0 = F(0f, 6.2831853f);
                if (Dot(Down, Down) > 0.5f)
                {
                    V3 p0 = Drawn(cu, cv, out _);
                    float lowest = -9f;
                    for (int a = 0; a < 24; a++)
                    {
                        int i = a * spokes / 24;
                        V3 d = Drawn(eu[i], ev[i], out _) - p0;
                        float by = Dot(d, Down) / Math.Max(d.magnitude, 1e-5f);
                        if (by > lowest) { lowest = by; a0 = a * 6.2831853f / 24f; }
                    }
                }
                peelU = MathF.Cos(a0) * hand; peelV = MathF.Sin(a0);
            }
            // (where it hangs on, his skin goes up and over into the flap: it isn't dragged in there)
            for (int i = 0; i < spokes; i++)
            {
                float az = 6.2831853f * i / spokes;
                peelW[i] = Step01(0.50f, 0.85f, MathF.Cos(az) * hand * peelU + MathF.Sin(az) * peelV);
            }
            float hingeAz = MathF.Atan2(peelV, peelU * hand);
            // how it turns as he lies: lying back over his skin (0), standing off it (pi/2), hanging out over the strip it came off
            // (up to 2.3); only gravity's pull about the end it hangs on counts, and skin is a little stiff
            int ic = ((int)MathF.Round(hingeAz / 6.2831853f * spokes) % spokes + spokes) % spokes;
            float hgU = eu[ic], hgV = ev[ic];
            _ = Skin(hgU, hgV, out V3 hn, out _, out _);
            V3 h3 = Skin(hgU + peelU * 0.004f, hgV + peelV * 0.004f, out _, out _, out _) - Skin(hgU - peelU * 0.004f, hgV - peelV * 0.004f, out _, out _, out _);
            h3 = Unit(h3 - hn * Dot(h3, hn));
            float ga = Dot(Down, Down) > 0.5f ? Dot(h3, Down) : 0f, gb = Dot(Down, Down) > 0.5f ? Math.Max(Dot(hn, Down), 0f) : 0f, pull = MathF.Sqrt(ga * ga + gb * gb);
            float th = pull > 1e-3f ? Math.Min(MathF.Atan2(gb, ga), 2.6f) : 0f;
            PeelTurn = 0.18f + (th - 0.18f) * Step01(0.25f, 0.65f, pull);
            PeelHangs = PeelTurn > 0.45f;
            peelCurl = F(0.002f, 0.007f);
        }

        // ---------------------------------------------------------------- how deep it goes, and through what
        var sink = (float[])rimH.Clone();
        Array.Sort(sink);
        float sag = Math.Max(0f, sink[spokes * 7 / 10]), dent = 0f;
        for (int k = 0; k < G * G; k++) if (D[k] > Torn && Holds((k % G) * 2f * Hu / (G - 1) - Hu, (k / G) * 2f * Hv / (G - 1) - Hv, -0.3f * Mean)) dent = Math.Max(dent, Dot(At - S[k] - In[k] * D[k], Out));
        Floor = Math.Clamp(Math.Max(dent * 1.04f + 0.004f, 0.75f * sag + 0.42f * Mean + 0.55f * Hits), 0.012f, Math.Max(0.014f, Thick * DeepShare));
        if (peel) Floor = Math.Clamp(0.0055f + 0.05f * Mean + 0.05f * Hits, 0.006f, 0.015f);      // (only his skin came off: the fat under it, torn into here and there)
        fatty = (0.35f + 0.75f * Fraction(seed * 37.7f)) * (bones > 0 ? 0.75f : 1f);
        // (98) a belly has more fat than a chest; at a knee, an elbow, a wrist or an ankle there is next to none over the bone
        Has = "";
        if (bones == 0 && !ribs) fatty *= 1.45f;
        if ((Joint == 2 || Joint == 3 || Joint == 5 || Joint == 6) && JointHere(out _, out _)) fatty *= 0.5f;
        // (100) a bullet's hole in his body or a limb: his skin, its fat (as thick as he has there), a thin sheet, then muscle, torn into
        // the deeper the more went in; the shot's own track going on deeper still (`shaft`)
        if (Small && !Skull)
            Floor = Why == 7 ? Math.Clamp(Math.Max(dent * 1.04f + 0.003f, 0.0040f + fatty * 0.0110f + 0.006f + 0.25f * Mean + 0.4f * Hits), 0.012f, Math.Max(0.014f, Thick * 0.40f))
                             : Math.Clamp(Math.Max(dent * 1.04f + 0.004f, 0.0040f + fatty * 0.0110f + 0.010f + 0.35f * Mean + 0.6f * Hits), 0.016f, Math.Max(0.018f, Thick * (bones > 0 ? 0.45f : 0.50f)));
        // (99) a hole in his head: under ~8 mm of scalp and skull his brain, torn into the deeper the more went in there (the shot's own
        // track goes on deeper still: `shaft` below); where a bullet came out only a shallow torn hollow
        if (Skull)
        {
            const float top = 0.0078f;
            Floor = exit ? Math.Clamp(Math.Max(dent * 1.04f + 0.003f, top + 0.004f + 0.25f * Mean + 0.4f * Hits), 0.012f, Math.Max(0.014f, Thick * 0.40f))
                         : Math.Clamp(Math.Max(dent * 1.04f + 0.004f, top + 0.006f + 0.30f * Mean + 0.6f * Hits), 0.014f, Math.Max(0.016f, Thick * 0.55f));
        }

        var x0 = new float[spokes * rows];
        inner = 0f;
        float least = 9f;
        foreach (float r in lip) least = Math.Min(least, r);
        float step = Math.Max(0.0006f, 6.2831853f * least / spokes);
        Parallel.For(0, spokes, i => { for (int k = 1; k < rows; k++) { Place(i, k, out float u, out float v, out float along); x0[i * rows + k] = FromEdge(u, v, i, along, step); } });
        foreach (float x in x0) inner = Math.Max(inner, x);
        ks = Math.Clamp(Math.Min(inner / 0.052f, Floor / 0.036f), 0.34f, 1.25f);
        roll = Math.Clamp(0.15f * inner, 0.0032f, 0.0105f); rollD = Math.Clamp(Math.Min(0.14f * inner, 0.20f * Floor), 0.0018f, 0.0100f);
        // (an exit wound: his skin is pushed out, it doesn't roll in first: that made a groove round it, a dark line outside its lips)
        if (exit) rollD = 0.0004f;
        // (99) his head: thin scalp rolled in a little, then the skull bared round the hole, broken off in a jagged line (a pellet's or a
        // blast's far more uneven), its broken edge going down through the bone, his brain under it. The bands are narrowed to fit a
        // small hole: a pistol's is ~1 cm across
        if (Skull)
        {
            roll = Math.Clamp(0.12f * inner, 0.0015f, 0.0060f); rollD = exit ? 0.0004f : Math.Clamp(0.10f * inner, 0.0008f, 0.0035f);
            shelfN = Why == 0 || Why == 1 ? 9 + rnd.Next(7) : 5 + rnd.Next(5);
            (shelfLo, shelfHi) = exit ? (0f, 0.0012f) : Why == 0 ? (0f, 0.0075f) : Why == 1 ? (0f, 0.0090f) : (0.0008f, 0.0045f);
            // (106) blown out (a hole past ~7 cm across): the skull broken back much farther from his scalp in big uneven plates, the scalp torn
            // back with it
            blowK = Math.Clamp((Math.Min(Mean, WantR > 0f ? WantR * 1.15f : Mean) - 0.032f) / 0.035f, 0f, 1f) * (exit ? 0.7f : 1f);      // (where it went out too: the back of his head blown out)
            if (blowK > 0f) { shelfN += (int)(9f * blowK); shelfLo += 0.002f * blowK; shelfHi += 0.016f * blowK; roll *= 1f + 0.6f * blowK; }
            float band = roll * 0.7f + 0.0016f + 0.0008f + shelfHi + 0.0013f + 0.0006f;
            hsc = Math.Min(1f, 0.62f * inner / band);
            SkullRows(x0);
            inner = 0f;
            foreach (float x in x0) inner = Math.Max(inner, x);
        }
        // (100) a bullet's hole in his body or a limb: the same, through his skin, fat, its sheet and into the muscle
        else if (Small)
        {
            roll = Math.Clamp(0.14f * inner, 0.0018f, 0.0065f); rollD = exit ? 0.0004f : Math.Clamp(0.12f * inner, 0.0010f, 0.0040f);
            float band = roll * 0.7f + 0.0010f + 0.0016f + 0.0006f;
            hsc = Math.Min(1f, 0.60f * inner / band);
            BodyRows(x0, exit);
            inner = 0f;
            foreach (float x in x0) inner = Math.Max(inner, x);
        }
        goesIn = new float[spokes]; ragged = new float[spokes];
        float frayed = F(0.75f, 1.35f);
        for (int i = 0; i < spokes; i++)
        {
            float az = 6.2831853f * i / spokes;
            ragged[i] = 0.42f * Step01(0.36f, 0.72f, Loop(az, 2.6f, s1)) + 0.36f * Step01(0.36f, 0.74f, Loop(az, 6.5f, s1 + 9f)) + 0.22f * Step01(0.36f, 0.76f, Loop(az, Math.Min(13f, spokes / 14f), s1 + 21f));
            goesIn[i] = Math.Min(roll * (0.30f + 0.48f * ragged[i] * frayed), lip[i] * 0.45f);      // (farther in it was a broad flat red band: the flesh has to begin right at the tear)
            if (exit) goesIn[i] = Math.Min(roll * (0.08f + 0.14f * ragged[i]), lip[i] * 0.2f);      // (pushed out, not dragged in)
            if (peel) goesIn[i] *= 1f - 0.85f * peelW[i];      // (where the flap still hangs on, its skin goes up and over, not in)
        }
        uneven = F(0.25f, 0.60f);
        shaft = new V3[Why == 2 || peel ? 0 : 1 + rnd.Next(3)];
        for (int i = 0; i < shaft.Length; i++) { float a = F(0f, 6.2831853f), s = Mean * F(0.05f, 0.42f); shaft[i] = new V3(MathF.Cos(a) * s, MathF.Sin(a) * s, F(0.14f, 0.38f)); }
        shaftR = F(0.15f, 0.26f) * Mean;
        // (an exit wound: the way the bullet came, a dark channel going in from its middle; torn up and lumpy round that, the
        // flesh pushed out with it)
        if (exit)
        {
            shaft = new V3[] { new(F(-0.12f, 0.12f) * Mean, F(-0.12f, 0.12f) * Mean, F(1.5f, 2.6f)), shaft.Length > 0 ? new V3(shaft[0].x * 0.6f, shaft[0].y * 0.6f, shaft[0].z * 0.6f) : default };
            shaftR = F(0.30f, 0.44f) * Mean;
            uneven = Math.Min(0.85f, uneven * 1.45f);
        }
        // (99) in his head: a bullet's own track, narrow and deep, near its middle; a shotgun's pellets several shallower ones
        else if (Small)
        {
            if (Why == 0 || Why == 1)
            {
                shaft = new V3[3 + rnd.Next(4)];
                for (int i = 0; i < shaft.Length; i++) { float a = F(0f, 6.2831853f), s = Mean * F(0.05f, 0.60f); shaft[i] = new V3(MathF.Cos(a) * s, MathF.Sin(a) * s, F(0.25f, 0.70f)); }
                shaftR = F(0.08f, 0.14f) * Mean;
            }
            else
            {
                shaft = new V3[] { new(F(-0.1f, 0.1f) * Mean, F(-0.1f, 0.1f) * Mean, F(1.0f, 1.7f)) };
                shaftR = F(0.13f, 0.20f) * Mean;
            }
        }
        // (his muscles run across a chest, down a belly, along an arm or a leg)
        float run = bones > 0 ? 1.5708f + F(-0.2f, 0.2f) : ribs ? (rnd.Next(2) == 0 ? 1f : -1f) * F(0.10f, 0.75f) : 1.5708f + F(-0.7f, 0.7f);
        fib = Unit(side1 * MathF.Cos(run) + side2 * MathF.Sin(run) - Out * 0.12f);
        fibA = Unit(Cross(fib, Out)); fibB = Cross(fib, fibA);

        // ---------------------------------------------------------------- the hole's wall and floor
        int all = spokes * rows;
        var at0 = new V3[all];
        var layer = new float[all];
        var deepAt = new float[all];
        var hold = new V4[all];
        Parallel.For(0, spokes, i => { for (int k = 0; k < rows; k++) { int q = i * rows + k; Place(i, k, out float u, out float v, out _); at0[q] = Wall(u, v, x0[q], i, out layer[q], out deepAt[q], out hold[q], q); } });
        var lumps = new V3[all];
        Parallel.For(0, spokes, i =>
        {
            for (int k = 0; k < rows; k++)
            {
                int q = i * rows + k, i0 = (i + spokes - 1) % spokes, i2 = (i + 1) % spokes;
                V3 n = k == rows - 1 ? Out : Cross(at0[i2 * rows + k] - at0[i0 * rows + k], at0[q + 1] - at0[k > 0 ? q - 1 : q]);
                n = Dot(n, n) > 1e-18f ? Unit(n) : Out;
                if (Dot(n, Out) < 0f) n = Unit(n - Out * (2f * Dot(n, Out)));
                float on = Step01(goesIn[i] - 0.002f, goesIn[i] + 0.005f, x0[q]);
                V3 p = at0[q];
                if (on > 0f) p += Torn3(p, n, layer[q]) * on * (skAt != null ? skRelief[k] : 1f);
                if (k > 0) p -= n * (0.0012f * (1f - on));   // (under his skin there)
                lumps[q] = p;
            }
            // (99: where one layer of his head gives way to the next two rows lie on each other, so neither band runs into the other)
            if (skAt != null) for (int k = 1; k < rows; k++) if (skDup[k]) lumps[i * rows + k] = lumps[i * rows + k - 1];
        });
        var wall = new int[all];
        for (int q = 0; q < all; q++)
        {
            pit.Bend = hold[q];
            // (99: his skull, Layers: 20 + how far from its broken end = its bared outer face, 30 = where it broke through)
            float kd = 1f, ly = layer[q];
            if (ly >= 29f) { kd = 3f; ly -= 30f; } else if (ly >= 19f) { kd = 2f; ly -= 20f; }
            wall[q] = pit.Add(lumps[q], kd, ly, 0f, 1f);
            pit.Shut[wall[q]] = fib; pit.H[wall[q]] = deepAt[q];
        }
        TornHead.Sheet(pit, wall, spokes, rows, null, true);
        OneNormal(pit, wall, rows - 1, rows);                // (its middle: one place, a point of every spoke)

        // ---------------------------------------------------------------- his skin, dragged in over the edge and torn off there
        // A few flaps of it are left hanging by one side: into the hole, standing up, or thrown back; none at all on many.
        rnd = new Random((int)(seed * 88887f) + 23);
        int most = Why == 1 || Why == 10 ? 4 : Why == 0 ? 3 : 2, flaps = peel ? 0 : Math.Max(0, rnd.Next(most + 2) - 1 + (Why == 1 || Why == 10 ? 1 : 0));
        var flapAt = new float[flaps]; var flapHalf = new float[flaps]; var flapLen = new float[flaps]; var flapTurn = new float[flaps];
        float first = F(0f, 6.2831853f), size = Math.Clamp(Mean / 0.045f, 0.5f, 1.6f);
        for (int i = 0; i < flaps; i++)
        {
            flapAt[i] = first + (i + F(-0.25f, 0.25f)) / flaps * 6.2831853f;
            flapHalf[i] = F(0.20f, 0.50f) * (flaps > 2 ? 0.8f : 1f);
            double kindOf = rnd.NextDouble();
            flapTurn[i] = kindOf < 0.40 ? F(-0.5f, 0.2f) : kindOf < 0.68 ? F(0.9f, 1.6f) : F(2.2f, 3.0f);
            flapLen[i] = Math.Clamp(Mean * (kindOf < 0.40 ? F(0.35f, 0.70f) : F(0.28f, 0.60f)), 0.008f, 0.042f) * hard;
        }
        // (an exit wound: between each two of its tears a petal of his skin turned out, its raw side up)
        if (exit && tearAt.Count > 1)
        {
            tearAt.Sort();
            flaps = tearAt.Count;
            flapAt = new float[flaps]; flapHalf = new float[flaps]; flapLen = new float[flaps]; flapTurn = new float[flaps];
            for (int i = 0; i < flaps; i++)
            {
                float a = tearAt[i], b = i + 1 < flaps ? tearAt[i + 1] : tearAt[0] + 6.2831853f;
                flapAt[i] = (a + b) * 0.5f + (b - a) * F(-0.08f, 0.08f);
                flapHalf[i] = (b - a) * 0.5f * F(0.70f, 0.92f);
                flapTurn[i] = F(1.65f, 2.25f);
                flapLen[i] = Math.Clamp(Mean * F(0.20f, 0.42f), 0.0035f, 0.014f) * hard;
            }
        }
        // Deep ones: a strip or two of his skin torn loose, hanging off the lower edge (owner: "Parts of skin should hang off
        // with deep wounds"). Which way is down comes with it (Down, his bone's space, when it was made); not into a hole that
        // faces up.
        // (158: picked once, on whatever side was lowest then or anywhere on somebody lying with it up, and kept: owner, "the skin that
        // hangs off carls seems to instantly swap from hanging to staying on him". Facing up they lie on his skin beside it)
        var hangs = new List<(float At, float Half, float Len)>();
        float upFace = Dot(Down, Down) > 0.5f ? Dot(Down, Out) : 0f;      // (-1: he lies with it up, 1: it faces the ground)
        if (!exit && Dot(Down, Down) > 0.5f && Floor > 0.038f && (!Small || Mean > 0.024f))      // (99: from a small hole in his head none)
        {
            if (Strips == null)
            {
                Strips = new();
                V3 p0 = Drawn(cu, cv, out _);
                float lowA = 0f, lowest = -9f;
                for (int a = 0; a < 24; a++)
                {
                    int i = a * spokes / 24;
                    V3 d = Drawn(eu[i], ev[i], out _) - p0;
                    float by = Dot(d, Down) / Math.Max(d.magnitude, 1e-5f);
                    if (by > lowest) { lowest = by; lowA = a * 6.2831853f / 24f; }
                }
                int many = 1 + (rnd.NextDouble() < 0.25 + 0.45 * Grown ? 1 : 0);
                for (int q = 0; q < many; q++)
                    Strips.Add((lowA + (q == 0 ? F(-0.45f, 0.45f) : (rnd.Next(2) == 0 ? 1f : -1f) * F(0.9f, 1.7f)), F(0.22f, 0.42f) * (q == 0 ? 1f : 0.8f), F(0.75f, 1.35f) * (q == 0 ? 1f : -1f)));
            }
            foreach (var h in Strips) hangs.Add((h.At, h.Half, Math.Clamp(Mean * MathF.Abs(h.Len) * (0.8f + 0.4f * Grown), 0.030f, 0.115f) * (h.Len > 0f ? 1f : 0.75f)));
        }
        // (into him it can't hang: what is left then is how it leans, and outwards over his skin)
        float lies = Step01(0.25f, 0.85f, -upFace);
        V3 hangLean = Down - Out * Math.Min(upFace, 0f);
        float hangOff = 0.30f * (1f - lies), hangOver = 1f - Math.Min(1f, hangLean.magnitude);
        Hangs = hangs.Count > 0 || (peel && Dot(Down, Down) > 0.5f);      // (8: the flap hangs another way as he is turned)
        const int MA = 8, Skirt = 4;
        const int MB = 6, M = MA + MB, Me = M + 2;
        var skirt = new int[spokes * Skirt];
        var skin = new int[spokes * (M + 1)];
        var meat = new int[spokes * Me];
        var line = new V3[M + 1];
        var dirs = new V3[M + 1];
        var lens = new float[M + 1];
        var was = new V3[M + 1];
        var skinN0 = new V3[spokes];
        var ends = new List<(V3 P, V3 T, V3 N, V4 W)>();
        for (int i = 0; i < spokes; i++)
        {
            float az = 6.2831853f * i / spokes, cx = MathF.Cos(az) * hand, cy = MathF.Sin(az), R = lip[i];
            float rag = ragged[i], goes = goesIn[i], tall = 0.0006f + 0.0042f * rag * size, turn = -0.5f + 1.1f * Loop(az, 5f, s1 + 33f), own = 0f;
            // (an exit wound: its edge turned out all round, a little lip of it)
            // (not all round alike: a lip of the same height and roll all the way round stood as a ring, an outline of its own)
            if (exit)
            {
                float lipOn = Step01(0.42f, 0.70f, 0.75f * Loop(az, 3.2f, s1 + 61f) + 0.25f * rag);
                tall = (0.0005f + (0.0008f + 0.0022f * (0.35f + 0.65f * rag)) * lipOn) * Math.Clamp(Mean / 0.016f, 0.7f, 1.4f);
                turn = 1.35f + (0.2f + 0.45f * Loop(az, 5f, s1 + 33f)) * lipOn;      // (up and a little out, as a crater's rim: rolled right over, all one saw of it was its raw side)
            }
            for (int q = 0; q < flaps; q++)
            {
                float d = Apart(az, flapAt[q]) / flapHalf[q];
                if (d >= 1f) continue;
                float f = MathF.Pow(1f - d * d, 0.65f) * (0.70f + 0.5f * Loop(az, 11f, s1 + 50f + q)), l = flapLen[q] * f;
                if (l <= tall) continue;
                own = Step01(0f, 0.45f, f);
                turn += (flapTurn[q] - turn) * own;
                tall = Math.Min(l, R * 0.9f);
            }
            float hang = 0f, hangLen = 0f;
            V3 hangWay = default;
            foreach (var h in hangs)
            {
                float d = Apart(az, h.At) / h.Half;
                if (d >= 1f) continue;
                float f = MathF.Pow(1f - d * d, 0.5f) * (0.72f + 0.48f * Loop(az, 9f, s1 + 70f + h.At)), l = h.Len * f;
                if (l > hangLen) { hangLen = l; hang = Step01(0.05f, 0.40f, f); }
            }
            if (hangLen > tall) { tall = hangLen; turn += (1.25f - turn) * hang; }      // (out over the edge first, then down)
            if (peel) tall *= 1f - 0.8f * peelW[i];      // (8: where the flap hangs on, nothing loose of its own)
            float soft = Math.Clamp(tall / 0.045f, 0f, 1f) * 0.8f;
            V4 w = WAt(eu[i], ev[i]);
            V3 p = Drawn(eu[i], ev[i], out V3 nn), beyond = Drawn(cu + cx * (R + 0.006f), cv + cy * (R + 0.006f), out _), o = beyond - p;
            o = Unit(o - nn * Dot(o, nn));
            if (hang > 0f) hangWay = Unit(hangLean + Out * hangOff + o * hangOver);
            skinN0[i] = nn;
            m.Bend = w;
            for (int k = 0; k < Skirt; k++)
            {
                // under his own skin, up to where ours begins
                float f = 1f - k / (Skirt - 1f), s = R + 0.0035f + 0.011f * f;
                V3 q = Drawn(cu + cx * s, cv + cy * s, out V3 qn);
                int v = skirt[i * Skirt + k] = m.Add(q - qn * (0.0010f + 0.0016f * f), 0f, 0.05f, 0f, 1f);
                m.N[v] = qn; m.H[v] = 0f; m.Sk[v] = MapAt(cu + cx * s, cv + cy * s);
            }
            // ---- down over the edge, as far in as it goes
            float len = 0f;
            for (int k = 0; k <= MA; k++)
            {
                float s = k == 0 ? R + 0.0035f : R - goes * (k - 1f) / (MA - 1f), u = cu + cx * s, v = cv + cy * s, x = s >= R ? 0f : FromEdge(u, v, i, R - s, step);
                V3 q = Skin(u, v, out V3 qn, out _, out V3 way), low = q + way * sunkAt[i];
                Layers(u, v, x, out _, out _, out float rolled);
                was[k] = low + qn * 0.0009f;
                line[k] = low + way * rolled + qn * (k == 0 ? -0.0010f : 0.0009f);
                if (k > 0) len += (line[k] - line[k - 1]).magnitude;
                lens[k] = len;
            }
            // ---- .. and what of it hangs loose
            V3 dir = Unit(line[MA] - line[MA - 1]), side = Unit(Cross(o, nn)), up = Cross(side, dir);
            if (Dot(up, nn) < 0f) { side = side * -1f; up = Cross(side, dir); }
            V3 at = line[MA];
            for (int k = 1; k <= MB; k++)
            {
                // (an exit wound's lips rise straight out of his skin first, then turn out: from flat they stood out over the hole)
                float a0 = exit ? 1.35f : 0f, a = a0 + (turn - a0) * Step01(0f, 0.75f, (k - 0.5f) / MB), c = MathF.Cos(a), si = MathF.Sin(a), g = hang * Step01(0.05f, 0.65f, (k - 0.5f) / MB);
                at += Unit((dir * c + up * si) * (1f - g) + hangWay * g) * (tall / MB);
                if (hang > 0f)
                {
                    // (it lies over his skin where that comes up under it: his skin sunk in round the hole rises again below it)
                    float s0 = Math.Min(R + Math.Max(0f, Dot(at - p, o)), R + 0.25f);
                    // (only where his skin there is known, and never more than 2 cm: past the lattice's edge the skin it found was
                    // somewhere else, and the strip was pushed out by all of that: it stood up off him, owner's capture)
                    float su = cu + cx * s0, sv = cv + cy * s0;
                    if (MathF.Abs(su) < Hu * 0.92f && MathF.Abs(sv) < Hv * 0.92f)
                    {
                        V3 sp = Drawn(su, sv, out V3 sn);
                        float above = Dot(at - sp, sn);
                        if (above < 0.0035f && above > -0.03f) at += sn * Math.Min(0.0035f - above, 0.02f);
                        else if (lies > 0f && above > 0.0035f && Dot(at - p, o) > 0f) at -= sn * (Math.Min(above - 0.0035f, 0.012f) * lies * g);      // (158: he lies with it up: it lies on him, round his curve)
                    }
                }
                line[MA + k] = at;
                lens[MA + k] = lens[MA] + tall * k / MB;
                float s = Math.Max(R - goes - tall * k / MB, 0.002f);
                was[MA + k] = Skin(cu + cx * s, cv + cy * s, out V3 qn, out _, out _) + qn * 0.0009f;
            }
            for (int k = 0; k <= M; k++)
            {
                V3 t = Unit(line[Math.Min(k + 1, M)] - line[Math.Max(k - 1, 0)]);
                dirs[k] = Unit(Cross(side, t));
                float past = Math.Max(0f, lens[k] - lens[MA]) / Math.Max(tall, 1e-4f), s = k <= MA ? (k == 0 ? R + 0.0035f : R - goes * (k - 1f) / (MA - 1f)) : R - goes - tall * (k - MA) / MB;
                int v = skin[i * (M + 1) + k] = m.Add(line[k], 0f, lens[M] - lens[k], soft * past * past, 1f);
                m.H[v] = lens[k]; m.Shut[v] = was[k] - line[k];
                m.Sk[v] = MapAt(cu + cx * Math.Max(s, 0f), cv + cy * Math.Max(s, 0f));
            }
            // ---- its raw edge and underside
            V3 tip = Unit(line[M] - line[M - 1]);
            float thickAt = Math.Clamp(0.0018f + 0.020f * Mean, 0.0022f, 0.0038f);
            if (exit) thickAt *= 0.55f + 0.45f * rag;      // (an exit wound: its torn edge thin and uneven, a thick raw band all round was a ring)
            for (int k = 0; k < Me; k++)
            {
                int q = Math.Clamp(M + 2 - k, 2, M);
                float lump = Noise(line[q] * 230f + new V3(s1, k * 0.7f, 0f)) - 0.5f, th = thickAt * (1f + 0.5f * lump), under = th;
                V3 z;
                if (k == 0) { z = line[M] - dirs[M] * 0.0002f; under = 0f; }
                else if (k == 1) { z = line[M] - dirs[M] * (th * 0.45f) + tip * (0.0006f + 0.0016f * (lump + 0.5f)); under = th * 0.45f; }
                else z = line[q] - dirs[q] * th;
                int n1 = meat[i * Me + k] = m.Add(z, 1f, under, soft * Math.Max(0f, (q - MA) / (float)MB) * Math.Max(0f, (q - MA) / (float)MB), k < 3 ? 1f : 0.85f);
                m.Shut[n1] = m.Shut[skin[i * (M + 1) + q]];
            }
            if (i % 6 == 0) m.Tips.Add(line[M]);
            if (!peel || peelW[i] < 0.2f) ends.Add((line[M] - dirs[M] * 0.0012f, tip, dirs[M], w));      // (8: none where the flap hangs on)
        }
        TornHead.Sheet(m, skirt, spokes, Skirt, null, false);
        TornHead.Sheet(m, skin, spokes, M + 1, null, true);
        TornHead.Sheet(m, meat, spokes, Me, null, true);
        // (where it goes on from his own skin it is lit as that is)
        for (int i = 0; i < spokes; i++) for (int k = 0; k < 4; k++) { int v = skin[i * (M + 1) + k]; m.N[v] = Unit(Unit(m.N[v]) * (k / 4f) + skinN0[i] * (1f - k / 4f)); }
        if (peel && !BenchNoFlap) PeelFlap(m, peelU, peelV, peelCurl, thick: Math.Clamp(0.0024f + 0.026f * Mean, 0.0030f, 0.0050f), seed);

        // ---- shreds off the torn edge
        rnd = new Random((int)(seed * 45454f) + 3);
        int shreds = ends.Count == 0 ? 0 : exit ? 6 + rnd.Next(7) : (int)(F(2f, 9f) * size * (peel ? 0.6f : 1f));
        for (int q = 0; q < shreds; q++)
        {
            rnd = new Random((int)(seed * 44444f) + q * 4093);
            var (p, t, nn, w) = ends[(int)(rnd.NextDouble() * ends.Count) % ends.Count];
            m.Bend = w;
            var any = new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f));
            var way = Unit(t * F(0.5f, 1f) + nn * F(-0.5f, 0.3f) + any * 0.35f);
            float len = 0.005f + 0.013f * F(0f, 1f), r = 0.0009f + 0.0016f * F(0f, 1f) * F(0f, 1f);
            // (an exit wound: short thick tags of meat pushed out with the bullet)
            if (exit) { way = Unit(t * F(0.3f, 0.8f) + Out * F(0.4f, 0.9f) + any * 0.3f); len = 0.003f + 0.007f * F(0f, 1f); r = 0.0012f + 0.0014f * F(0f, 1f); }
            var curl = new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f));
            var path = new V3[7];
            p = p - way * 0.003f;
            for (int k = 0; k < 7; k++) { path[k] = p; p += way * (len / 6f); way = Unit(way + curl * 0.22f); }
            Rope(m, path, r, true, s1 + q * 1.3f, 5f);
            if (q % 4 == 0) m.Tips.Add(p);
        }
        if (onlySkin) return (m, pit);                       // (158: only how what stands on him lies as he is turned: Turned)
        MapOf(pit, m);

        // ---------------------------------------------------------------- what is in it
        // (an exit wound: none; a splinter made for a torn hole lay over all of it, a pale slab)
        // (8, skin peeled off: only his fat and a little muscle lie open, nothing deeper)
        if (ribs && !exit && !peel && !Small) { Ribs(pit, seed); Splinters(pit, wall, x0, seed, 2 + (int)(5f * Grown)); }
        if (Small && !Skull) { if (ribs && !exit && Fraction(seed * 71.3f) < 0.45f) Splinters(pit, wall, x0, seed, 1 + (int)(2f * Grown), 0.30f); }      // (100: a bullet over his ribs: now and then a chip of one in it)
        else if (bones == 0) { if (!exit && !peel) Backbone(pit, seed); }      // (an exit wound is shallow: its breastbone / backbone lay flat over it, a pale slab)
        else if (Skull) Splinters(pit, wall, x0, seed, (Why == 0 || Why == 1 ? 4 : exit ? 1 : 2) + (int)(3f * Grown + 5f * blowK), Math.Clamp(Mean / 0.04f, 0.30f, 0.85f + 0.3f * blowK));      // (99: bits of his skull driven in onto his brain)
        else if (!peel) LimbBones(pit, wall, x0, bones, seed);
        if (!Small) ByPlace(pit, wall, x0, ribs, bones, seed, exit, peel);       // (98) what lies there by where on him it is: joints, collarbones, hip bone
        if (!peel && !Small) Strands(pit, wall, x0, layer, seed, bones > 0);
        Gobs(pit, wall, x0, layer, seed);
        Shade(pit, m);

        // ---------------------------------------------------------------- the lid: over all the game draws in there
        const int Lid = 10;
        var lid = new int[spokes * Lid];
        for (int i = 0; i < spokes; i++)
        {
            float az = 6.2831853f * i / spokes, cx = MathF.Cos(az) * hand, cy = MathF.Sin(az), R = lip[i];
            for (int k = 0; k < Lid; k++)
            {
                float s = k < 3 ? R - 0.0010f - 0.0012f * k : (R - 0.0034f) * (1f - (k - 2) / (Lid - 3f)), u = cu + cx * s, v = cv + cy * s;
                pit.Bend = WAt(u, v);
                lid[i * Lid + k] = LidAt(pit, u, v, Math.Min(Deep(u, v), sunkAt[i]) - (k == 0 ? 0.0002f : k == 1 ? 0.0008f : 0.0016f));
            }
        }
        TornHead.Sheet(pit, lid, spokes, Lid, null, true);

        // ---- for the blood that gathers in it: places on its edge and its floor
        for (int i = 0; i < 16; i++)
        {
            int q = i * spokes / 16;
            EdgeAt.Add(Drawn(eu[q], ev[q], out _)); EdgeW.Add(WAt(eu[q], ev[q]));
            for (int k = 0; k < 3; k++) FloorAt.Add(pit.P[wall[q * rows + rows * (5 + 2 * k) / 10]]);
        }
        // (shot right through: the game's tunnel. Its walls stood up out of the hole (owner: "the new holes stick up"): the lid
        // stays whole, so nothing of the game's shows in here; the floor gets a gap, a tunnel of flesh of our own goes on from it
        // to where it comes out of his back, and only where the eye sees clear through the game's tunnel is nothing of ours
        // drawn (CarlFlowPit: SeenThrough))
        if (ThroughR > 0f && Dot(ThroughD, ThroughD) > 0.5f) Through(pit, seed);
        TornHead.Finish(m);
        TornHead.Finish(pit);
        flesh.Clear();
        skinP = skinN = null; skinW = null; over = null;
        return (m, pit);
    }

    // Shot right through: the hole's floor and all in it cut away round the game's tunnel (not the lid), and a tunnel of flesh
    // from there on to where it comes out of his back, seen from inside.
    private void Through(TornHead.Part pit, float seed)
    {
        V3 A = ThroughA, D = ThroughD;
        float r = ThroughR, top = 9f;
        var keep = new List<int>(pit.T.Count);
        for (int q = 0; q + 2 < pit.T.Count; q += 3)
        {
            int a = pit.T[q], b = pit.T[q + 1], c = pit.T[q + 2];
            if (pit.Uv[a].x < 8.5f && pit.Uv[b].x < 8.5f && pit.Uv[c].x < 8.5f)
            {
                V3 d = (pit.P[a] + pit.P[b] + pit.P[c]) * (1f / 3f) - A;
                float along = Dot(d, D);
                V3 side = d - D * along;
                if (along > ThroughF + 0.004f && Dot(side, side) < r * r * 1.10f)
                {
                    top = Math.Min(top, Math.Min(Dot(pit.P[a] - A, D), Math.Min(Dot(pit.P[b] - A, D), Dot(pit.P[c] - A, D))));
                    continue;
                }
            }
            keep.Add(a); keep.Add(b); keep.Add(c);
        }
        pit.T.Clear();
        pit.T.AddRange(keep);
        float s0 = top < 8f ? Math.Max(ThroughF + 0.004f, top - 0.006f) : Dot(At - Out * Floor - A, D) - 0.006f, s1 = ThroughB - 0.003f;
        if (s1 < s0 + 0.01f) return;
        const int Sides = 20;
        int n = Math.Clamp((int)((s1 - s0) / 0.010f) + 2, 4, 40);
        V3 a0 = Unit(MathF.Abs(D.y) < 0.9f ? Cross(D, new V3(0f, 1f, 0f)) : Cross(D, new V3(1f, 0f, 0f))), b0 = Cross(D, a0);
        var ring = new int[Sides * n];
        pit.Bend = WAt(cu, cv);
        float sd = seed * 13.1f + 3f;
        for (int k = 0; k < n; k++)
        {
            float s = s0 + (s1 - s0) * k / (n - 1f), deep = (s - s0) / Math.Max(s1 - s0, 1e-3f);
            for (int c = 0; c < Sides; c++)
            {
                float g = -6.2831853f * c / Sides;           // (round the other way: it is seen from inside)
                V3 w = a0 * MathF.Cos(g) + b0 * MathF.Sin(g);
                float rr = r * (1.04f + 0.18f * (Noise(new V3(MathF.Cos(g) * 1.3f + sd, MathF.Sin(g) * 1.3f, s * 55f)) - 0.5f));
                V3 p = A + D * s + w * rr;
                int v = ring[c * n + k] = pit.Add(p, 1f, k == 0 ? 3f : Noise(p * 90f + new V3(sd, 0f, 0f)) > 0.62f ? 3f : 2f, 0f, Math.Clamp(0.55f - 0.5f * deep, 0.08f, 0.55f));
                pit.Shut[v] = D; pit.H[v] = Dot(At - p, Out);
            }
        }
        TornHead.Sheet(pit, ring, Sides, n, null, true);
    }

    // a point of the hole's own lattice: on spoke i, k rows in (closer together at the edge)
    private void Place(int i, int k, out float u, out float v, out float along)
    {
        float t = k / (rows - 1f);
        t *= MathF.Sqrt(t);
        along = lip[i] * t;
        if (skAt != null) { along = skAt[i * rows + k]; t = Math.Min(1f, along / Math.Max(lip[i], 1e-5f)); }      // (99: rows laid where his head's layers change)
        u = eu[i] + (cu - eu[i]) * t; v = ev[i] + (cv - ev[i]) * t;
    }

    // how far in from the edge a place is (near spoke i, `along` in on it: no more than that)
    private float FromEdge(float u, float v, int i, float along, float step)
    {
        float best = along * along;
        int reach = Math.Min(spokes / 2, 2 + (int)(2f * along / step));
        for (int q = -reach; q < reach; q++)
        {
            int a = i + q, b;
            if (a < 0) a += spokes; else if (a >= spokes) a -= spokes;
            b = a + 1 == spokes ? 0 : a + 1;
            float x = eu[b] - eu[a], y = ev[b] - ev[a], pu = u - eu[a], pv = v - ev[a], t = (pu * x + pv * y) / Math.Max(x * x + y * y, 1e-12f);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float du = pu - x * t, dv = pv - y * t, d = du * du + dv * dv;
            if (d < best) best = d;
        }
        return MathF.Sqrt(best);
    }

    // How deep his layers are cut through x in from the edge. rolled: how far his skin is dragged down there; past: how far
    // it is past the last of them.
    private float Layers(float u, float v, float x, out float layer, out float past, out float rolled)
    {
        float p = u + U0, q = v + V0;
        float a = Noise(new V3(p * 27f, q * 27f, s1)), b = Noise(new V3(p * 34f + 9f, q * 34f, s1 + 7f)), c = Noise(new V3(p * 23f, q * 23f + 4f, s1 + 15f)), d = Noise(new V3(p * 39f + 3f, q * 39f, s1 + 23f));
        float rw = roll * (0.28f + 0.42f * a), rd = rollD * (0.40f + 1.05f * b);
        float fw = ks * fatty * (0.0022f + 0.0042f * c), fd = ks * MathF.Sqrt(fatty) * (0.0030f + 0.0055f * a);
        float mw = ks * (0.004f + 0.019f * d), md = ks * (0.006f + 0.015f * c), mc = ks * (0.002f + 0.011f * b);
        float t = Math.Clamp(x / rw, 0f, 1f);
        if (Why == 8)
        {
            // (8: skin peeled off: what lies open is his fat, beaded and bloody, torn down to the muscle in patches where the pellets dug
            // in; shallow, no layers going down in steps)
            float gIn = Step01(0.0005f, 0.006f, x - rw * 0.6f), patch = Step01(0.56f, 0.76f, 0.55f * b + 0.45f * d);
            rolled = rd * t * t * 0.7f;
            layer = 1.0f + 0.12f * (c - 0.5f) + patch * gIn * 0.85f;
            past = -1f;
            return rolled + 0.0012f * Step01(0f, 0.0015f, x) + gIn * (0.0020f + 0.0034f * a + 0.0016f * c + patch * (0.0026f + 0.0034f * d));
        }
        if (Skull)
        {
            // (99) his head: the scalp (a little fat under its skin, then its tough sheet), the skull's outer face bared round the hole as far as
            // it is left (a jagged line, HeadShelf), its broken edge going down through the bone (spongy, bloody), a thin dark film under
            // it, then his brain, torn into a mash towards the middle. Layer codes for the wall: 20 + how far from the bone's broken end
            // = its bared face, 30 = where it broke (Make turns them into the point's kind)
            rolled = rd * t * t;
            float hd = rolled + 0.0010f * Step01(0f, 0.0010f, x), hy = x - rw;
            float sfw = hsc * 0.0013f * (0.8f + 0.4f * c), gw = hsc * 0.0008f, sh = hsc * HeadShelf(u, v), bw = hsc * (0.0009f + 0.0004f * d), dw = hsc * 0.0006f;
            layer = 1f;
            past = hy - sfw - gw - sh - bw - dw;
            if (hy <= 0f) return hd;
            float hg = Math.Clamp(hy / sfw, 0f, 1f);
            hd += (0.0022f + 0.0010f * a) * hg;
            layer = 0.9f + 0.25f * hg;
            hy -= sfw;
            if (hy <= 0f) return hd;
            hd += 0.0008f * Math.Clamp(hy / gw, 0f, 1f);
            layer = 5f;
            hy -= gw;
            if (hy <= 0f) return hd;
            hd += 0.0003f * Step01(0f, 0.0006f, hy);
            layer = 20f + Math.Max(0f, sh - hy);
            hy -= sh;
            if (hy <= 0f) return hd;
            hd += (0.0055f + 0.0015f * b) * Math.Clamp(hy / bw, 0f, 1f);
            layer = 30.001f;
            hy -= bw;
            if (hy <= 0f) return hd;
            hd += 0.0005f * Math.Clamp(hy / dw, 0f, 1f);
            layer = 4f;
            if (past <= 0f) return hd;
            layer = 8f + 0.3f * Step01(0f, 0.004f + 0.004f * ks, past);
            return hd;
        }
        rolled = rd * t * t;
        float deep = rolled + 0.0017f * Step01(0f, 0.0015f, x), y = x - rw;
        layer = 1f;
        past = y - fw - mw;
        if (y <= 0f) return deep;
        float g = Math.Clamp(y / fw, 0f, 1f);
        deep += fd * g * (0.55f + 0.45f * g);
        layer = 0.85f + 0.35f * g;
        y -= fw;
        if (y <= 0f) return deep;
        g = Math.Clamp(y / mw, 0f, 1f);
        deep += ks * 0.0022f * Step01(0f, 0.0012f, y) + md * g * (0.5f + 0.5f * g);
        layer = 1.65f + 0.60f * g;
        if (past <= 0f) return deep;
        deep += mc * Step01(0f, 0.001f + 0.003f * ks, past);
        layer = 2.5f + 0.7f * Step01(0f, 0.010f, past);
        return deep;
    }

    // (99) The wall of a hole in his head, row by row: each row lies where one of his head's layers gives way to the next, the same
    // row on every spoke, so a band never changes between the points of one row (that drew zigzag stripes across the wall). Where
    // one gives way two rows lie on each other: the first the end of one layer, the second the start of the next. Rows: 0-3 under
    // his rolled-in skin, 4-5 the fat of his scalp, 6-7 its tough sheet, 8-10 the skull's bared face up to where it broke, 11-14
    // its broken edge going down through the bone, 15-16 its inner face, then his brain.
    private const int SkullHead = 18;
    private float[] skAt, skDeep, skLay, skPast, skRelief;
    private bool[] skDup;
    private void SkullRows(float[] x0)
    {
        int n = spokes * rows;
        skAt = new float[n]; skDeep = new float[n]; skLay = new float[n]; skPast = new float[n];
        skRelief = new float[rows]; skDup = new bool[rows];
        for (int k = 0; k < rows; k++) skRelief[k] = 1f;
        foreach (int k in new[] { 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 }) skRelief[k] = 0f;
        foreach (int k in new[] { 6, 8, 11, 15, 17 }) skDup[k] = true;
        for (int i = 0; i < spokes; i++)
        {
            float p = eu[i] + U0, q = ev[i] + V0;
            float a = Noise(new V3(p * 27f, q * 27f, s1)), b = Noise(new V3(p * 34f + 9f, q * 34f, s1 + 7f)), c = Noise(new V3(p * 23f, q * 23f + 4f, s1 + 15f)), d = Noise(new V3(p * 39f + 3f, q * 39f, s1 + 23f));
            float rw = roll * (0.28f + 0.42f * a), rd = rollD * (0.40f + 1.05f * b);
            float fw = 0.0013f * (0.8f + 0.4f * c), gw = 0.0008f, sh = HeadShelf(eu[i], ev[i]), bw = 0.0009f + 0.0004f * d, tb = 0.0004f;
            float fd = 0.0022f + 0.0010f * a, T = 0.0055f + 0.0015f * b;
            float sc = Math.Min(hsc, 0.62f * lip[i] / Math.Max(rw + fw + gw + sh + bw + tb, 1e-5f));
            rw *= sc; fw *= sc; gw *= sc; sh *= sc; bw *= sc; tb *= sc;
            int o = i * rows;
            void Row(int k, float x, float deep, float lay) { skAt[o + k] = x; skDeep[o + k] = deep; skLay[o + k] = lay; skPast[o + k] = -1f; }
            float x1 = rw, d1 = rd + 0.0010f;
            Row(0, 0f, 0f, 1f);
            Row(1, rw * 0.33f, rd * 0.11f + 0.0010f * Step01(0f, 0.0010f, rw * 0.33f), 1f);
            Row(2, rw * 0.66f, rd * 0.44f + 0.0010f * Step01(0f, 0.0010f, rw * 0.66f), 1f);
            Row(3, x1, d1, 1f);
            Row(4, x1 + fw * 0.5f, d1 + fd * 0.6f, 1.02f);
            float x2 = x1 + fw, d2 = d1 + fd;
            Row(5, x2, d2, 1.12f);
            Row(6, x2, d2, 5f);                              // (its tough sheet)
            float x3 = x2 + gw, d3 = d2 + 0.0008f;
            Row(7, x3, d3, 5f);
            Row(8, x3, d3, 21f + sh);                        // (the skull's bared face: 21 + how far from where it broke; the shader takes uv.y > 0.5 on bone for that)
            Row(9, x3 + sh * 0.5f, d3 + 0.00015f, 21f + sh * 0.5f);
            float x4 = x3 + sh, d4 = d3 + 0.0003f;
            Row(10, x4, d4, 21f);
            Row(11, x4, d4, 30.001f);                        // (where it broke: down through the bone)
            Row(12, x4 + bw * 0.30f, d4 + T * 0.35f, 30.001f);
            Row(13, x4 + bw * 0.65f, d4 + T * 0.72f, 30.001f);
            float x5 = x4 + bw, d5 = d4 + T;
            Row(14, x5, d5, 30.001f);
            Row(15, x5, d5, 20.0015f);                       // (its inner face, a thin white line)
            float x6 = x5 + tb, d6 = d5 + 0.0002f;
            Row(16, x6, d6, 20.003f);
            Row(17, x6, d6, 8f);                             // (his brain)
            int left = rows - SkullHead;
            for (int k = SkullHead; k < rows; k++)
            {
                float t = (k - SkullHead + 1f) / left;
                t *= MathF.Sqrt(t);
                float x = x6 + (lip[i] - x6) * t, past = x - x6;
                Row(k, x, d6, 8f + 0.3f * Step01(0f, 0.004f + 0.004f * ks, past));
                skPast[o + k] = past;
            }
        }
        Array.Copy(skAt, x0, n);
    }

    // (100) The wall of a bullet's hole in his body or a limb, row by row as in his head: 0-3 under his rolled-in skin, 4-5 its
    // pale cut edge (dermis), 6-8 his fat (as thick as he has there: a belly's far more than a shin's), 9-10 the thin sheet over the
    // muscle, then muscle, torn into the deeper it goes, down to the floor and the bullet's track. An exit wound's bands are pushed
    // out (shallower, rougher)
    private const int BodyHead = 12;
    private void BodyRows(float[] x0, bool exit)
    {
        int n = spokes * rows;
        skAt = new float[n]; skDeep = new float[n]; skLay = new float[n]; skPast = new float[n];
        skRelief = new float[rows]; skDup = new bool[rows];
        for (int k = 0; k < rows; k++) skRelief[k] = 1f;
        foreach (int k in new[] { 4, 5, 6, 8, 9, 10, 11 }) skRelief[k] = 0f;
        skRelief[7] = 0.6f;                                  // (beads of fat in the middle of its band only)
        foreach (int k in new[] { 4, 6, 9, 11 }) skDup[k] = true;
        for (int i = 0; i < spokes; i++)
        {
            float p = eu[i] + U0, q = ev[i] + V0;
            float a = Noise(new V3(p * 27f, q * 27f, s1)), b = Noise(new V3(p * 34f + 9f, q * 34f, s1 + 7f)), c = Noise(new V3(p * 23f, q * 23f + 4f, s1 + 15f)), d = Noise(new V3(p * 39f + 3f, q * 39f, s1 + 23f));
            float rw = roll * (0.28f + 0.42f * a), rd = rollD * (0.40f + 1.05f * b);
            float dw = 0.0010f, fw = 0.0016f * (0.8f + 0.4f * c), gw = 0.0006f;
            float dd = 0.0016f + 0.0008f * d, fd = fatty * (0.0055f + 0.0055f * a) * (exit ? 0.7f : 1f), gd = 0.0007f;
            float sc = Math.Min(hsc, 0.60f * lip[i] / Math.Max(rw + dw + fw + gw, 1e-5f));
            rw *= sc; dw *= sc; fw *= sc; gw *= sc;
            int o = i * rows;
            void Row(int k, float x, float deep, float lay) { skAt[o + k] = x; skDeep[o + k] = deep; skLay[o + k] = lay; skPast[o + k] = -1f; }
            float x1 = rw, d1 = rd + 0.0010f;
            Row(0, 0f, 0f, 1f);
            Row(1, rw * 0.33f, rd * 0.11f + 0.0010f * Step01(0f, 0.0010f, rw * 0.33f), 1f);
            Row(2, rw * 0.66f, rd * 0.44f + 0.0010f * Step01(0f, 0.0010f, rw * 0.66f), 1f);
            Row(3, x1, d1, 1f);
            Row(4, x1, d1, 6.0f);                            // (his skin's cut edge, pale)
            float x2 = x1 + dw, d2 = d1 + dd;
            Row(5, x2, d2, 6.4f);
            Row(6, x2, d2, 0.72f);                           // (his fat: fresh and yellow at the cut)
            Row(7, x2 + fw * 0.5f, d2 + fd * 0.55f, 0.95f);
            float x3 = x2 + fw, d3 = d2 + fd;
            Row(8, x3, d3, 1.15f);
            Row(9, x3, d3, 5f);                              // (the sheet over the muscle)
            float x4 = x3 + gw, d4 = d3 + gd;
            Row(10, x4, d4, 5f);
            Row(11, x4, d4, 1.70f);                          // (muscle)
            int left = rows - BodyHead;
            for (int k = BodyHead; k < rows; k++)
            {
                float t = (k - BodyHead + 1f) / left;
                t *= MathF.Sqrt(t);
                float x = x4 + (lip[i] - x4) * t, past = x - x4;
                Row(k, x, d4, 1.70f + 1.40f * Step01(0f, 0.004f + 0.006f * ks, past));      // (muscle, then torn up towards the middle)
                skPast[o + k] = past;
            }
        }
        Array.Copy(skAt, x0, n);
    }

    // (99) how far the skull is left bared round a hole in his head there (m, before hsc): broken off in straight runs between
    // corners, uneven from one to the next
    private int shelfN = 7;
    private float shelfLo, shelfHi, hsc = 1f, blowK;
    private float HeadShelf(float u, float v)
    {
        float s = (MathF.Atan2(v - cv, u - cu) / 6.2831853f + 0.5f) * shelfN;
        int i0 = (int)MathF.Floor(s);
        float f = s - i0, h0 = ShelfHash(i0), h1 = ShelfHash(i0 + 1);
        return shelfLo + (shelfHi - shelfLo) * (h0 + (h1 - h0) * f);
    }
    private float ShelfHash(int i)
    {
        i = ((i % shelfN) + shelfN) % shelfN;
        float q = MathF.Sin(i * 12.9898f + s1 * 3.17f) * 43758.547f;
        return q - MathF.Floor(q);
    }

    // how far down its floor is there
    private float FloorHere(float u, float v)
    {
        float p = u + U0, q = v + V0, h = Floor * (1f - uneven * 0.55f + uneven * Noise(new V3(p * 41f, q * 41f, s1 + 31f)) + 0.10f * Noise(new V3(p * 90f, q * 90f, s1 + 37f)));
        foreach (var f in shaft) { float du = u - cu - f.x, dv = v - cv - f.y; h += Floor * f.z * MathF.Exp(-(du * du + dv * dv) / (2f * shaftR * shaftR)); }
        return Math.Min(h, Thick * (DeepShare + 0.06f));
    }

    // The hole at a place x in from the edge: first straight in from his skin, then down towards its floor.
    private V3 Wall(float u, float v, float x, int i, out float layer, out float deep, out V4 w, int q = -1)
    {
        V3 s = Skin(u, v, out _, out w, out V3 way);
        float hs = Lay(s, out _, out _), far = Step01(0.010f, 0.040f, x), hb = hs + (Math.Max(hs, rimH[i] * 0.92f) - hs) * far;
        float past;
        if (skAt != null && q >= 0) { deep = skDeep[q]; layer = skLay[q]; past = skPast[q]; }      // (99: his head, row by row)
        else deep = Layers(u, v, x, out layer, out past, out _);
        if (past > 0f)
        {
            float f = Math.Clamp(past / Math.Max((skAt != null ? lip[i] * 0.98f : inner * 0.96f) - (x - past), skAt != null ? 0.002f : 0.004f), 0f, 1f);
            deep += Math.Max(0f, FloorHere(u, v) - hb - deep) * MathF.Sin(f * 1.5707963f);
        }
        float m = Step01(0.006f, 0.045f, x);
        return s + Unit(way * (1f - m) - Out * m) * (deep + sunkAt[i] * MathF.Exp(-x / 0.02f)) - Out * (hb - hs);
    }

    // ---------------------------------------------------------------- lumps

    // the lump a place lies in (0 at its middle .. ~1), and how far it is from the border to the next one
    private static void Cells(float x, float y, float z, out float near, out float border)
    {
        int bx = (int)MathF.Floor(x - 0.5f), by = (int)MathF.Floor(y - 0.5f), bz = (int)MathF.Floor(z - 0.5f);
        float f1 = 9f, f2 = 9f;
        for (int k = 0; k < 8; k++)
        {
            int cx = bx + (k & 1), cy = by + (k >> 1 & 1), cz = bz + (k >> 2);
            uint h = (uint)(cx * 73856093) ^ (uint)(cy * 19349663) ^ (uint)(cz * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            float dx = cx + 0.15f + 0.7f * ((h & 1023) / 1023f) - x, dy = cy + 0.15f + 0.7f * ((h >> 10 & 1023) / 1023f) - y, dz = cz + 0.15f + 0.7f * ((h >> 20 & 1023) / 1023f) - z, d = dx * dx + dy * dy + dz * dz;
            if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
        }
        near = MathF.Sqrt(f1);
        border = MathF.Sqrt(f2) - near;
    }
    private static float Bump(float near, float border) => (1f - Math.Min(1f, near * near * 1.25f)) * 0.75f + 0.25f * Step01(0f, 0.30f, border) - 0.35f * (1f - Step01(0f, 0.14f, border));

    // how far the torn surface stands out of its even course there: beads of fat, bundles of muscle, lumps of what is torn up
    private V3 Torn3(V3 p, V3 n, float layer)
    {
        // (99, his head: bone keeps its own shape, the film and its tough sheet are smooth; his brain is torn into a mash, half as lumpy)
        if (layer >= 19f) return default;
        if (layer > 3.5f && layer < 7.5f) return n * (0.0004f * (Noise(p * 260f + new V3(s1, 0f, 0f)) - 0.5f));
        float mul = 1f;
        if (layer >= 7.5f) { mul = 0.55f; layer = 3f; }
        return Torn3Of(p, n, layer) * mul;
    }
    private V3 Torn3Of(V3 p, V3 n, float layer)
    {
        float fat = 1f - Step01(1.15f, 1.55f, layer), pulp = Step01(2.3f, 2.8f, layer), mus = Math.Max(0f, 1f - fat - pulp), up = 0f, near, border;
        float l = Dot(p, fib), a = Dot(p, fibA), b = Dot(p, fibB), k = 0.55f + 0.45f * ks, f = 1f / (0.75f + 0.25f * ks);
        if (fat > 0f) { Cells(p.x * 150f, p.y * 150f, p.z * 150f, out near, out border); up += fat * 0.0020f * (Bump(near, border) - 0.3f); }
        if (mus > 0f) { Cells(l * 23f * f + s1, a * 98f * f, b * 98f * f, out near, out border); up += mus * 0.0042f * k * (Bump(near, border) - 0.3f); }
        V3 off = default;
        if (pulp > 0f)
        {
            Cells(l * 31f * f + s1, a * 54f * f, b * 54f * f + 7f, out near, out border);
            up += pulp * 0.0105f * k * (Bump(near, border) - 0.35f);
            Cells(l * 60f * f, a * 118f * f + s1, b * 118f * f, out near, out border);
            up += pulp * 0.0034f * k * (Bump(near, border) - 0.3f);
            off = (side1 * (Noise(p * 70f + new V3(s1, 0f, 0f)) - 0.5f) + side2 * (Noise(p * 70f + new V3(0f, s1, 9f)) - 0.5f)) * (0.007f * k * pulp);
        }
        return n * up + off;
    }

    // ---------------------------------------------------------------- the map of heights

    private const int Hn = 96;
    private float[] high, sky, hollow;                       // how far down the first thing seen from outside lies; how much light gets there, how hollow it is
    private float half;

    private void MapOf(TornHead.Part pit, TornHead.Part stands)
    {
        half = 0.02f;
        for (int i = 0; i < spokes; i++) { Lay(Skin(eu[i], ev[i], out _, out _, out _), out float a, out float b); half = Math.Max(half, Math.Max(MathF.Abs(a), MathF.Abs(b))); }
        half += 0.045f;
        high = new float[Hn * Hn];
        Array.Fill(high, 99f);
        Onto(pit, 0, pit.T.Count);
        Onto(stands, 0, stands.T.Count);
        // (round it, his skin)
        var his = new float[Hn * Hn];
        Array.Fill(his, 99f);
        for (int j = 0; j + 1 < G; j++)
            for (int i = 0; i + 1 < G; i++)
            {
                int a = j * G + i;
                if (Dot(In[a], Out) > -0.1f) continue;
                V3 p = S[a] + In[a] * L[a], q = S[a + 1] + In[a + 1] * L[a + 1], r = S[a + G] + In[a + G] * L[a + G], s = S[a + G + 1] + In[a + G + 1] * L[a + G + 1];
                Into(his, p, q, r); Into(his, q, s, r);
            }
        for (int c = 0; c < high.Length; c++) if (high[c] > 90f) high[c] = his[c];
    }
    private void Onto(TornHead.Part m, int from, int until) { for (int t = from; t + 2 < until; t += 3) Into(high, m.P[m.T[t]], m.P[m.T[t + 1]], m.P[m.T[t + 2]]); }
    private void Into(float[] map, V3 p0, V3 p1, V3 p2)
    {
        float f = Hn / (2f * half);
        float h0 = Lay(p0, out float x0, out float y0), h1 = Lay(p1, out float x1, out float y1), h2 = Lay(p2, out float x2, out float y2);
        x0 = (x0 + half) * f - 0.5f; x1 = (x1 + half) * f - 0.5f; x2 = (x2 + half) * f - 0.5f;
        y0 = (y0 + half) * f - 0.5f; y1 = (y1 + half) * f - 0.5f; y2 = (y2 + half) * f - 0.5f;
        float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
        if (MathF.Abs(area) < 1e-7f) return;
        area = 1f / area;
        int lx = Math.Max(0, (int)MathF.Ceiling(Math.Min(x0, Math.Min(x1, x2)) - 0.01f)), hx = Math.Min(Hn - 1, (int)MathF.Floor(Math.Max(x0, Math.Max(x1, x2)) + 0.01f));
        int ly = Math.Max(0, (int)MathF.Ceiling(Math.Min(y0, Math.Min(y1, y2)) - 0.01f)), hy = Math.Min(Hn - 1, (int)MathF.Floor(Math.Max(y0, Math.Max(y1, y2)) + 0.01f));
        for (int y = ly; y <= hy; y++)
            for (int x = lx; x <= hx; x++)
            {
                float w1 = ((x - x0) * (y2 - y0) - (x2 - x0) * (y - y0)) * area, w2 = ((x1 - x0) * (y - y0) - (x - x0) * (y1 - y0)) * area;
                if (w1 < -0.02f || w2 < -0.02f || w1 + w2 > 1.02f) continue;
                float h = h0 + (h1 - h0) * w1 + (h2 - h0) * w2;
                if (h < map[y * Hn + x]) map[y * Hn + x] = h;
            }
    }
    private float At2(float[] map, float a, float b, float none)
    {
        float f = Hn / (2f * half), x = Math.Clamp((a + half) * f - 0.5f, 0f, Hn - 1.001f), y = Math.Clamp((b + half) * f - 0.5f, 0f, Hn - 1.001f);
        int i = (int)y * Hn + (int)x;
        float p = map[i], q = map[i + 1], r = map[i + Hn], s = map[i + Hn + 1];
        if (p > 90f || q > 90f || r > 90f || s > 90f) return none;
        x -= (int)x; y -= (int)y;
        return (p * (1f - x) + q * x) * (1f - y) + (r * (1f - x) + s * x) * y;
    }
    // how far something r thick stands out of the flesh there (m; < 0: it lies in it)
    private float Bare(V3 p, float r) { float h = Lay(p, out float a, out float b); return At2(high, a, b, 0f) - h - r; }

    private static readonly float[] skySteps = { 0.0045f, 0.009f, 0.017f, 0.032f, 0.058f };
    private static void Even(float[] f)
    {
        var g = (float[])f.Clone();
        for (int y = 1; y < Hn - 1; y++)
            for (int x = 1; x < Hn - 1; x++)
            {
                int i = y * Hn + x;
                f[i] = 0.25f * g[i] + 0.125f * (g[i - 1] + g[i + 1] + g[i - Hn] + g[i + Hn]) + 0.0625f * (g[i - Hn - 1] + g[i - Hn + 1] + g[i + Hn - 1] + g[i + Hn + 1]);
            }
    }
    // how much light gets to each point, and how hollow it is there
    private void Shade(TornHead.Part pit, TornHead.Part stands)
    {
        Onto(pit, 0, pit.T.Count);
        sky = new float[Hn * Hn];
        hollow = new float[Hn * Hn];
        float cell = 2f * half / Hn;
        const int Ways = 10;
        int Steps = skySteps.Length;
        // (where each look goes: every other field a little turned)
        var to = new (int X, int Y, float F)[2 * Ways * Steps];
        for (int odd = 0; odd < 2; odd++)
            for (int w = 0; w < Ways; w++)
                for (int s = 0; s < Steps; s++)
                {
                    float a = (w + 0.5f * odd) * 6.2831853f / Ways, r = Math.Max(skySteps[s], cell * (1f + s));
                    to[(odd * Ways + w) * Steps + s] = ((int)MathF.Round(MathF.Cos(a) * r / cell), (int)MathF.Round(MathF.Sin(a) * r / cell), 1f / (r + 0.005f));
                }
        Parallel.For(0, Hn, y =>
        {
            for (int x = 0; x < Hn; x++)
            {
                float h = high[y * Hn + x], sum = 0f, round = 0f;
                int many = 0, at = (x + y & 1) * Ways * Steps;
                if (h > 90f) { sky[y * Hn + x] = 1f; continue; }
                for (int w = 0; w < Ways; w++, at += Steps)
                {
                    float most = 0f;
                    for (int s = 0; s < Steps; s++)
                    {
                        var q = to[at + s];
                        int qx = x + q.X, qy = y + q.Y;
                        if (qx < 0 || qy < 0 || qx >= Hn || qy >= Hn) break;
                        float o = high[qy * Hn + qx];
                        if (o > 90f) break;
                        most = Math.Max(most, (h - o) * q.F);
                        if (s < 2) { round += o; many++; }
                    }
                    sum += 1f / (1f + most * most);
                }
                sky[y * Hn + x] = sum / Ways;
                hollow[y * Hn + x] = many > 0 ? Math.Clamp((h - round / many) / 0.0045f, -1f, 1f) : 0f;
            }
        });
        Even(sky); Even(hollow);
        for (int i = 0; i < pit.P.Count; i++)
        {
            float h = Lay(pit.P[i], out float a, out float b), over = h - At2(high, a, b, h), light = At2(sky, a, b, 1f);
            // (under something)
            if (over > 0.0012f) light *= 1f / (1f + (over - 0.0012f) / 0.006f);
            pit.Uv2[i] = new V2(0.5f + 0.5f * At2(hollow, a, b, 0f), Math.Clamp(light, 0.02f, 1f));
        }
        // (the raw underside of his skin, too)
        for (int i = 0; i < stands.P.Count; i++)
        {
            if (stands.Uv[i].x < 0.5f) continue;
            float h = Lay(stands.P[i], out float a, out float b), over = h - At2(high, a, b, h);
            stands.Uv2[i] = new V2(stands.Uv2[i].x, Math.Clamp(At2(sky, a, b, 1f) / (1f + Math.Max(0f, over - 0.0012f) / 0.006f), 0.1f, 1f));
        }
    }

    // ---------------------------------------------------------------- what is in it

    // what was added since `from`: which layer it is of (< 0: bone, as it is), the way its fibres run, how deep in him
    private static void Tag(TornHead.Part m, int from, float layer, V3 run, float deep)
    {
        for (int i = from; i < m.P.Count; i++) { m.Shut[i] = run; m.H[i] = deep; if (layer >= 0f) m.Uv[i] = new V2(m.Uv[i].x, layer); }
    }
    // points that are one place (the end of a ring): one normal
    private static void OneNormal(TornHead.Part m, int[] id, int first, int step)
    {
        V3 n = default;
        for (int i = first; i < id.Length; i += step) n += m.N[id[i]];
        for (int i = first; i < id.Length; i += step) m.N[id[i]] = n;
    }

    // Ribs run round him, one under the other, ~1 cm under his skin. Where the hole goes deeper than that they broke off:
    // short ends stand out of the meat on both sides, pushed in.
    private void Ribs(TornHead.Part pit, float seed)
    {
        float Lies = 0.0050f + 0.0150f * Math.Min(ks, 1f);
        var rnd = new Random((int)(seed * 77777f) + 13);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        int how = rnd.Next(4);                               // 0 snapped, 1 smashed, 2 driven in, 3 one or two stand out
        if (Why == 5 || Why == 10) how = how < 2 ? 1 : 2;      // (110: crushed by a machine too: smashed or driven in)
        float apart = F(0.026f, 0.033f), off = F(0f, apart), thick = F(0.9f, 1.15f), slope = F(0.14f, 0.34f);
        float side = Dot(Unit(Mix(In, G * G / 2, 0f, 0f)) * -1f, Right);
        slope *= MathF.Abs(side) > 0.15f ? MathF.Sign(side) : rnd.Next(2) == 0 ? -1f : 1f;
        int first = (int)MathF.Ceiling((V0 - Hv - off) / apart);
        for (int at = first; at * apart + off < V0 + Hv; at++)
        {
            rnd = new Random((int)(seed * 77777f) + at * 7919);
            float v0 = at * apart + off - V0 + F(-0.003f, 0.003f), tilt = slope * F(0.8f, 1.2f), r1 = F(0.0024f, 0.0031f) * thick, r2 = F(0.0045f, 0.0060f) * thick;
            float V(float u) => v0 + tilt * (u + U0);
            float len1 = F(0.003f, 0.026f), len2 = F(0.003f, 0.026f), in1 = Push(), in2 = Push();
            bool gone1 = rnd.NextDouble() < 0.22 + 0.2 * Grown, gone2 = rnd.NextDouble() < 0.22 + 0.2 * Grown, whole = rnd.NextDouble() < 0.4 - 0.5 * Grown;
            int parts = 0;
            for (float u = -Hu * 0.95f; u < Hu * 0.95f && parts < 3;)
            {
                float a = u;
                while (u < Hu * 0.95f && MathF.Abs(V(u)) < Hv * 0.95f && Holds(u, V(u), 0.004f) && Bare(Under(u, V(u), Lies), r1) > 0f) u += 0.0025f;
                float wide = u - a;
                if (wide < 0.007f) { u += 0.0025f; continue; }
                parts++;
                if (wide < 0.022f && whole) { Rib(a - 0.013f, u + 0.013f, 0f, 0f, false); continue; }
                float l1 = Math.Min(gone1 ? 0.003f : len1, wide * 0.46f), l2 = Math.Min(gone2 ? 0.003f : len2, wide * 0.46f);
                Rib(a - 0.013f, a + l1, in1, a, true);
                Rib(u + 0.013f, u - l2, in2, u, true);
            }
            float Push() => how == 2 ? F(0.006f, 0.022f) : how == 3 ? F(-0.016f, 0.006f) : F(-0.003f, 0.012f);
            void Rib(float a, float b, float push, float from, bool broken)
            {
                int n = Math.Max(5, (int)(MathF.Abs(b - a) / 0.0035f)), start = pit.P.Count;
                var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
                float free = Math.Max(MathF.Abs(b - from), 0.004f);
                push = Math.Clamp(push, -0.55f * free, 0.8f * free);
                for (int k = 0; k <= n; k++)
                {
                    float u = a + (b - a) * k / n, f = broken ? Math.Clamp((u - from) / (b - from), 0f, 1f) : 0f;
                    path[k] = Under(u, V(u), Lies + push * f * f);
                    Cell(u, V(u), out int q, out float fx, out float fy);
                    outs[k] = Unit(Mix(In, q, fx, fy)) * -1f;
                    ws[k] = Mix(W, q, fx, fy);
                }
                Bar(pit, path, outs, r1, r2, false, broken, rnd, s1 + at, ws, 0.10f);
                Tag(pit, start, -1f, Unit(path[n] - path[0]), Lies);
            }
        }
        // ---- the breastbone, down the middle of his front: a plate, broken through
        rnd = new Random((int)(seed * 66666f) + 5);
        float front = FrontAt(Fwd), back = FrontAt(Fwd * -1f);
        if (!float.IsNaN(front)) Plate(front, 0.0045f + 0.0085f * Math.Min(ks, 1f), 0.0034f, F(0.013f, 0.018f), 0.026f);
        if (!float.IsNaN(back))
        {
            // the backbone, seen from behind: a row of stumps
            for (int q = (int)MathF.Floor((V0 - Hv) / 0.029f); q * 0.029f < V0 + Hv; q++)
            {
                rnd = new Random((int)(seed * 66666f) + 91 + q * 1301);
                float lo = q * 0.029f - V0, hi = lo + 0.021f;
                if (lo < -Hv * 0.97f || hi > Hv * 0.97f || !Holds(back, (lo + hi) * 0.5f, 0f) || rnd.NextDouble() < 0.15 + 0.35 * Grown) continue;
                Stump(back + F(-0.002f, 0.002f), lo + F(0f, 0.004f), hi - F(0f, 0.004f), 0.032f, 0.0085f * F(0.8f, 1.1f), 0.0125f * F(0.8f, 1.1f));
                if (rnd.NextDouble() < 0.6) Stump(back + F(-0.003f, 0.003f), lo + 0.003f, hi - 0.003f, 0.021f, 0.0085f, 0.0030f);
            }
        }
        void Stump(float u, float lo, float hi, float lies, float r1, float r2)
        {
            if (Bare(Under(u, (lo + hi) * 0.5f, lies), r1 * -0.4f) < 0f) return;
            Along(u, lo, hi, lies, r1, r2, 0f, false, false, 0.8f);
        }
        void Plate(float u, float lies, float r1, float r2, float most)
        {
            for (float v = -Hv * 0.95f; v < Hv * 0.95f;)
            {
                float a = v;
                while (v < Hv * 0.95f && Holds(u, v, 0.004f) && Bare(Under(u, v, lies), r1) > 0f) v += 0.0025f;
                if (v - a < 0.008f) { v += 0.0025f; continue; }
                float l1 = Math.Min(F(0.004f, most), (v - a) * 0.45f), l2 = Math.Min(F(0.004f, most), (v - a) * 0.45f);
                Along(u, a - 0.016f, a + l1, lies, r1, r2, F(0.002f, 0.012f), false, true, 0.7f);
                Along(u, v + 0.016f, v - l2, lies, r1, r2, F(0.002f, 0.012f), false, true, 0.7f);
            }
        }
        void Along(float u, float a, float b, float lies, float r1, float r2, float push, bool brokenA, bool brokenB, float notched)
        {
            a = Math.Clamp(a, -Hv * 0.98f, Hv * 0.98f); b = Math.Clamp(b, -Hv * 0.98f, Hv * 0.98f);
            if (MathF.Abs(b - a) < 0.006f || MathF.Abs(u) > Hu * 0.95f) return;
            int n = Math.Max(5, (int)(MathF.Abs(b - a) / 0.0035f)), start = pit.P.Count;
            var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
            for (int k = 0; k <= n; k++)
            {
                float f = k / (float)n, v = a + (b - a) * f;
                path[k] = Under(u, v, lies + push * f * f);
                Cell(u, v, out int q, out float fx, out float fy);
                outs[k] = Unit(Mix(In, q, fx, fy)) * -1f;
                ws[k] = Mix(W, q, fx, fy);
            }
            Bar(pit, path, outs, r1, r2, brokenA, brokenB, rnd, s1 + u * 90f + a * 50f, ws, 0.10f, notched, !brokenA && !brokenB);
            Tag(pit, start, -1f, Unit(path[n] - path[0]), lies);
        }
    }

    // pieces of bone lying in what is torn up
    private void Splinters(TornHead.Part pit, int[] wall, float[] x0, float seed, int many, float size = 1f)
    {
        for (int q = 0; q < many; q++)
        {
            var rnd = new Random((int)(seed * 22222f) + q * 3571);
            float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            int id = Spot(wall, x0, rnd, 0.30f, 1f);
            V3 p = pit.P[id], n = Unit(pit.N[id]), way = Unit(new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)));
            way = Unit(way - n * (Dot(way, n) * F(0.35f, 1f)));
            V3 up = Unit(Cross(Cross(way, n), way));
            bool big = q % 4 == 0 && size > 0.99f;          // (99: bits of his skull: small, flat; size scales them to a small hole)
            float len = big ? F(0.016f, 0.034f) : F(0.006f, 0.015f), r1 = big ? F(0.0024f, 0.0031f) : F(0.0010f, 0.0019f), r2 = big ? F(0.0048f, 0.0062f) : F(0.0022f, 0.0046f);
            if (size < 0.99f) { len *= size; r1 *= MathF.Sqrt(size) * 0.8f; r2 *= MathF.Sqrt(size) * 1.1f; }
            int k1 = big ? 8 : 5, start = pit.P.Count;
            var path = new V3[k1]; var outs = new V3[k1]; var ws = new V4[k1];
            p += n * (r1 * F(0.1f, 0.9f));
            for (int k = 0; k < k1; k++) { path[k] = p + way * (len * (k / (k1 - 1f) - 0.5f)); outs[k] = up; ws[k] = pit.W[id]; }
            Bar(pit, path, outs, r1, r2, true, true, rnd, s1 + q, ws, 0.10f);
            Tag(pit, start, -1f, way, pit.H[id]);
        }
    }
    // a point of the hole's wall that far in (0 the edge .. 1 its middle)
    private int Spot(int[] wall, float[] x0, Random rnd, float from, float to)
    {
        int best = wall[(int)(rnd.NextDouble() * spokes) % spokes * rows + rows * 2 / 3];
        for (int t = 0; t < 12; t++)
        {
            // (as many to each bit of the floor: not crowded in the middle)
            int i = (int)(rnd.NextDouble() * spokes) % spokes, k = (int)((1.0 - Math.Pow(rnd.NextDouble(), 0.62) * 0.97) * (rows - 1));
            float x = x0[i * rows + k] / Math.Max(inner, 1e-4f);
            if (x < from || x > to) continue;
            best = wall[i * rows + k];
            break;
        }
        return best;
    }

    // his backbone, seen from the front, where it goes that deep
    private void Backbone(TornHead.Part pit, float seed)
    {
        if (Dot(Fwd, Fwd) < 0.5f || Dot(Out, Fwd) < 0.3f || Floor < Thick * 0.5f) return;
        var rnd = new Random((int)(seed * 11111f) + 29);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float tall = 0.023f, gap = 0.007f, off = F(0f, tall + gap), last = 0.10f;
        for (int q = (int)MathF.Floor((V0 - Hv - off) / (tall + gap)); q * (tall + gap) + off < V0 + Hv; q++)
        {
            rnd = new Random((int)(seed * 11111f) + q * 2221);
            float v = q * (tall + gap) + off - V0, v1 = v + tall;
            if (v < -Hv * 0.98f || v1 > Hv * 0.98f || MathF.Abs(v + tall * 0.5f - cv) > Mean * 1.2f) continue;
            float j = Math.Clamp((v / Hv + 1f) * 0.5f * (G - 1), 0f, G - 1.001f);
            V3 mid = Ax[(int)j] + (Ax[(int)j + 1] - Ax[(int)j]) * (j - (int)j);
            float behind = Far(mid, Fwd * -1f, 0.28f);
            if (behind < 0.04f) behind = last;
            last = behind;
            V3 at = mid - Fwd * Math.Max(behind - 0.047f, 0.004f);
            float swell = F(0.95f, 1.08f);
            if (Bare(at + Up * (tall * 0.5f), -0.007f) < 0f) continue;
            const int n = 7;
            int start = pit.P.Count;
            var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
            V4 w = WAt(Math.Clamp(cu, -Hu, Hu), v);
            for (int k = 0; k <= n; k++) { path[k] = at + Up * (tall * k / n); outs[k] = Fwd; ws[k] = w; }
            Bar(pit, path, outs, 0.0125f * swell, 0.0175f * swell, false, false, rnd, s1 + q, ws, 0.1f, 0.8f, true);
            Tag(pit, start, -1f, Up, Floor);
        }
    }

    // the bone of an arm or a leg, where it goes that deep: broken through there once he was hit hard enough
    private void LimbBones(TornHead.Part pit, int[] wall, float[] x0, int bones, float seed)
    {
        var rnd = new Random((int)(seed * 55555f) + 17);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        int many = bones == 1 ? 1 : 2, shown = 0;
        for (int q = 0; q < many; q++)
        {
            float r = bones == 1 ? Math.Clamp(R0 * 0.23f, 0.0080f, 0.0155f) : bones == 2 ? Math.Clamp(R0 * 0.17f, 0.0052f, 0.0085f) : Math.Clamp(R0 * 0.25f, 0.0075f, 0.0145f) * (q == 0 ? 1f : 0.5f);
            float aside = bones == 1 ? 0f : (q == 0 ? 0.32f : -0.38f) * R0, gap = F(0.006f, 0.022f), where = F(-0.25f, 0.25f), bend1 = F(0.002f, 0.009f), bend2 = F(0.002f, 0.009f), turn1 = F(0f, 6.28f), turn2 = F(0f, 6.28f);
            bool breaks = Grown > F(0.15f, 0.45f) || Why == 10;      // (110: crushed: always broken, pieces apart and bent)
            if (Why == 10) { gap = F(0.012f, 0.030f); bend1 = F(0.006f, 0.016f); bend2 = F(0.006f, 0.016f); }
            // (98) a shin: the shin bone lies right under the skin at his front (a hole there shows it at once), the thin one behind
            // it to the side. Away from his front the two were drawn round the middle of him, where a shin has neither.
            bool shin = bones == 3 && Dot(Fwd, Fwd) > 0.5f;
            V3 fw = shin ? Unit(Fwd - Up * Dot(Fwd, Up)) : default, sd = shin ? Unit(Cross(Up, fw)) * (Fraction(seed * 13.1f) < 0.5f ? -1f : 1f) : default;
            float frontR = 0f;
            if (shin)
            {
                frontR = Far(AxAt(cv), fw, 0.25f); if (frontR < 0.02f) frontR = R0;
                // (so close under his skin, a hole there smashes it: a stretch of it shot away, its ends splintered. Whole, it lay across the
                // hole as a smooth pale log)
                if (q == 0) { r = Math.Clamp(R0 * 0.2f, 0.007f, 0.012f); breaks = Grown > 0.08f; gap = Math.Max(gap, 0.012f + 0.03f * Grown); }
            }
            V3 On(float v, out V3 o, out V4 w)
            {
                Cell(cu, v, out int c, out float fx, out float fy);
                V3 inw = Unit(Mix(In, c, fx, fy));
                o = inw * -1f;
                w = Mix(W, c, fx, fy);
                if (shin) return q == 0 ? AxAt(v) + fw * Math.Max(frontR - 0.009f - r, r) : AxAt(v) - fw * (0.12f * R0) + sd * (0.52f * R0);
                return Mix(S, c, fx, fy) + inw * (R0 * 0.88f) + Unit(Cross(Up, o)) * aside;
            }
            // (where it lies open)
            float a = 9f, b = -9f;
            for (float v = -Hv * 0.95f; v < Hv * 0.95f; v += 0.003f) if (Holds(cu, v, 0f) && Bare(On(v, out _, out _), r * 0.2f) > 0f) { a = Math.Min(a, v); b = Math.Max(b, v); }
            if (b - a < 0.010f) continue;
            JointCut(ref a, ref b);      // (98) near a joint it ends there: the knob of it (ByPlace) stands for its end
            if (b - a < 0.010f) continue;
            if (shin && q == 0) gap = Math.Max(gap, (b - a) * (0.35f + 0.3f * Grown));
            shown++;
            float mid = (a + b) * 0.5f + where * (b - a);
            if (breaks) { Piece(a - 0.02f, Math.Max(mid - gap * 0.5f, a), bend1, turn1, true); Piece(b + 0.02f, Math.Min(mid + gap * 0.5f, b), bend2, turn2, true); }
            else Piece(a - 0.02f, b + 0.02f, 0f, 0f, false);
            void Piece(float from, float to, float off, float turn, bool broken)
            {
                from = Math.Clamp(from, -Hv * 0.98f, Hv * 0.98f); to = Math.Clamp(to, -Hv * 0.98f, Hv * 0.98f);
                if (MathF.Abs(to - from) < 0.008f) return;
                int n = Math.Max(6, (int)(MathF.Abs(to - from) / 0.005f)), start = pit.P.Count;
                var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
                for (int k = 0; k <= n; k++)
                {
                    float v = from + (to - from) * k / n, f = broken ? k / (float)n : 0f;
                    path[k] = On(v, out outs[k], out ws[k]);
                    path[k] += (outs[k] * MathF.Cos(turn) + Unit(Cross(Up, outs[k])) * MathF.Sin(turn)) * (off * f * f);
                }
                Bar(pit, path, outs, r, r * 1.05f, false, broken, rnd, s1 + q, ws, 0.06f);
                Tag(pit, start, -1f, Unit(path[n] - path[0]), Floor * 0.8f);
            }
        }
        if (shown > 0) Splinters(pit, wall, x0, seed, 2 + (int)(5f * Grown) + (Why == 10 ? 6 : 0));
    }

    // Torn muscle: tongues of it hang from where it was cut through, down the wall into the hole, frayed at their ends;
    // some thin and pale: sinew.
    private void Strands(TornHead.Part pit, int[] wall, float[] x0, float[] layer, float seed, bool limb)
    {
        var rnd = new Random((int)(seed * 12321f) + 3);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float size = Math.Clamp(Mean / 0.06f, 0.45f, 1.6f);
        int many = (int)(F(14f, 26f) * size);
        float stout = F(0.75f, 1.3f);
        const int Pts = 11;
        Lay(At + fib, out float fa, out float fb);
        Lay(Skin(cu, cv, out _, out _, out _), out float ma, out float mb);
        for (int q = 0; q < many; q++)
        {
            rnd = new Random((int)(seed * 33333f) + q * 6151);
            int i = (int)(rnd.NextDouble() * spokes) % spokes, k = 1;
            bool sinew = q % 6 == 5, deep = q % 3 == 2;
            float from = deep ? F(2.3f, 3.1f) : F(1.6f, 2.15f), len = F(0.009f, 0.026f) * Math.Clamp(size, 0.5f, 1.35f), wide = (sinew ? F(0.0006f, 0.0011f) : F(0.0024f, 0.0062f)) * stout * MathF.Sqrt(ks), flat = sinew ? 1f : F(0.34f, 0.62f);
            float loose = F(0f, 1f), sway = F(-0.9f, 0.9f), along = F(0f, 0.75f), lay = F(1.75f, 2.5f);
            while (k < rows - 3 && layer[i * rows + k] < from) k++;
            if (deep) k = Math.Min(rows - 3, k + (int)(F(0f, 0.6f) * (rows - k)));
            int id = wall[i * rows + Math.Max(k - 1, 0)];
            float h = Lay(pit.P[id], out float a, out float b), stepBy = len / (Pts - 1);
            // in towards the middle, and along the way the fibres run
            float da = ma - a, db = mb - b, dl = MathF.Sqrt(da * da + db * db) + 1e-5f;
            da /= dl; db /= dl;
            float s = da * fa + db * fb < 0f ? -1f : 1f;
            da = da * (1f - along) + fa * s * along; db = db * (1f - along) + fb * s * along;
            dl = MathF.Sqrt(da * da + db * db) + 1e-5f;
            da /= dl; db /= dl;
            a -= da * 0.003f; b -= db * 0.003f;
            var path = new V3[Pts]; var up = new V3[Pts]; var ws = new V4[Pts];
            for (int n = 0; n < Pts; n++)
            {
                float f = n / (Pts - 1f), turn = sway * f, ca = da * MathF.Cos(turn) - db * MathF.Sin(turn), cb = da * MathF.Sin(turn) + db * MathF.Cos(turn);
                const float e = 0.0035f;
                float g0 = At2(high, a, b, h), ha = Math.Clamp((At2(high, a + e, b, g0) - At2(high, a - e, b, g0)) / (2f * e), -2.2f, 2.2f), hb = Math.Clamp((At2(high, a, b + e, g0) - At2(high, a, b - e, g0)) / (2f * e), -2.2f, 2.2f);
                up[n] = Unit(Out + side1 * ha + side2 * hb);
                if (n > 0) up[n] = Unit(up[n] * 0.5f + up[n - 1] * 0.5f);
                // (lying on the flesh, its end off it)
                h = n == 0 ? g0 : Math.Min(h + stepBy, g0);
                path[n] = From(a, b, h) + up[n] * (wide * flat * 0.25f * Step01(0f, 0.25f, f) + 0.007f * loose * loose * f * f * size - 0.0016f * (1f - Step01(0f, 0.2f, f)));
                ws[n] = pit.W[id];
                float down = ha * ca + hb * cb, by = stepBy / MathF.Sqrt(1f + down * down);
                a += ca * by; b += cb * by;
            }
            int start = pit.P.Count;
            V3 run = Unit(path[Pts - 1] - path[0]);
            if (sinew) { Rope(pit, path, wide, true, s1 + q, 1f, ws, 1f); Tag(pit, start, 5f, run, pit.H[id]); continue; }
            Tongue(pit, path, up, wide, wide * flat, ws, s1 + q * 2.3f);
            Tag(pit, start, lay, run, pit.H[id]);
            // (its end frayed)
            V3 last = path[Pts - 1], over = Unit(Cross(run, up[Pts - 1]));
            int frays = 2 + rnd.Next(4);
            for (int e = 0; e < frays; e++)
            {
                var thin = new V3[6]; var tw = new V4[6];
                float across = frays > 1 ? (e / (frays - 1f) - 0.5f) * 1.3f : 0f;
                V3 p = path[Pts - 3] + over * (wide * across * 0.8f), d = Unit(last - path[Pts - 3] + over * (wide * across * 0.6f));
                float long1 = wide * F(0.35f, 0.95f);
                for (int n = 0; n < 6; n++) { thin[n] = p; tw[n] = ws[0]; p += d * long1; d = Unit(d + new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)) * 0.16f); }
                start = pit.P.Count;
                Rope(pit, thin, wide * F(0.13f, 0.24f), true, s1 + q + e * 3f, 1f, tw, 1f);
                Tag(pit, start, lay, run, pit.H[id]);
            }
        }
    }
    // a flat strip of flesh along a path, uneven and torn off to a ragged end
    private static void Tongue(TornHead.Part m, V3[] path, V3[] up, float wide, float thick, V4[] ws, float seed)
    {
        const int Sides = 10;
        int n = path.Length;
        var ring = new int[n * Sides];
        for (int k = 0; k < n; k++)
        {
            var way = Unit(path[Math.Min(k + 1, n - 1)] - path[Math.Max(k - 1, 0)]);
            var a = Unit(up[k] - way * Dot(up[k], way));
            var b = Cross(way, a);
            float s = k / (n - 1f), end = MathF.Sqrt(Math.Max(0f, 1f - Sq(Math.Max(0f, (s - 0.62f) / 0.38f))));
            m.Bend = ws[k];
            for (int c = 0; c < Sides; c++)
            {
                float g = 6.2831853f * c / Sides, cg = MathF.Cos(g), sg = MathF.Sin(g);
                float ragged = 0.72f + 0.56f * Noise(new V3(k * 0.55f, sg * 0.9f + seed, cg * 0.7f)), w = wide * (1f - 0.25f * s) * end * ragged, t = thick * (1f - 0.35f * s) * MathF.Sqrt(Math.Max(end, 0.05f)) * (0.75f + 0.5f * Noise(new V3(k * 0.8f + 9f, sg * 1.6f + seed, cg)));
                ring[c * n + k] = m.Add(path[k] + a * (cg * t) + b * (sg * w), 1f, 0f, 0f, 1f);
            }
        }
        TornHead.Sheet(m, ring, Sides, n, null, true);
    }
    // loose lumps: beads of fat along the edge, torn meat and clots further in
    private void Gobs(TornHead.Part pit, int[] wall, float[] x0, float[] layer, float seed)
    {
        var rnd = new Random((int)(seed * 54321f) + 7);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float big = Math.Clamp(Mean / 0.06f, 0.5f, 1.6f);
        int beads = (int)(F(10f, 26f) * Math.Clamp(fatty, 0.4f, 1.4f) * big * (Why == 10 ? 1.4f : 1f)), lumps = (int)(F(16f, 28f) * Math.Clamp(big, 0.6f, 1.5f) * (Why == 8 ? 0.25f : Why == 10 ? 1.7f : 1f));      // (8: skin peeled off: a few clots on the fat; 110: crushed: pulp squeezed up out of it)
        // (99, his head: no fat to bead; torn brain, clots, a little torn meat: as many as fit a small hole, more pushed out of an exit)
        if (Skull) { beads = 0; lumps = (int)(F(6f, 14f) * Math.Clamp(Mean / 0.03f, 0.3f, 1.4f) * (Why == 7 ? 1.4f : 1f) * (1f + 1.6f * blowK)); }
        // (100, a bullet's hole elsewhere: a few beads of fat in its band, clots and torn meat as many as fit)
        else if (Small) { beads = (int)(F(2f, 7f) * Math.Clamp(fatty, 0.4f, 1.4f)); lumps = (int)(F(5f, 12f) * Math.Clamp(Mean / 0.03f, 0.3f, 1.4f) * (Why == 7 ? 1.4f : 1f)); }
        for (int q = 0; q < beads; q++)
        {
            rnd = new Random((int)(seed * 54321f) + 11 + q * 5003);
            int i = (int)(rnd.NextDouble() * spokes) % spokes, k = 1;
            float to = F(0.9f, 1.25f), r = F(0.0016f, 0.0042f) * MathF.Sqrt(ks);
            while (k < rows - 3 && (layer[i * rows + k] < to || x0[i * rows + k] < roll * 0.8f)) k++;
            Gob(wall[i * rows + k], r, r * F(0.75f, 1f), r * F(0.6f, 0.9f), 1f, 0.35f, q);
        }
        for (int q = 0; q < lumps; q++)
        {
            rnd = new Random((int)(seed * 54321f) + 13 + q * 7001);
            float r = (0.0040f + 0.0075f * Sq(F(0f, 1f))) * MathF.Sqrt(ks) * Math.Clamp(big, 0.8f, 1.25f), what = F(0f, 1f);
            if (Why == 8) { r *= 0.55f; what = what < 0.5f ? 0.15f : 0.05f; }      // (small: clots, or fat)
            if (Small && !Skull)
            {
                r *= Math.Clamp(Mean / 0.035f, 0.45f, 1f);
                Gob(Spot(wall, x0, rnd, Why == 7 ? 0.05f : 0.30f, 1f), r * F(1.05f, 1.6f), r, r * F(0.55f, 0.9f), what < 0.10f ? 1f : what < 0.50f ? 4f : F(2.4f, 3.1f), Why == 7 ? F(0.3f, 0.9f) : F(0f, 0.35f), 100 + q);
                continue;
            }
            if (Skull)
            {
                r *= Math.Clamp(Mean / 0.035f, 0.45f, 1f);
                Gob(Spot(wall, x0, rnd, Why == 7 ? 0.05f : 0.28f, 1f), r * F(1.05f, 1.6f), r, r * F(0.55f, 0.9f), what < 0.58f ? 8f + F(0f, 0.3f) : what < 0.86f ? 4f : F(2.5f, 3.1f), Why == 7 ? F(0.3f, 0.9f) : F(0f, 0.35f), 100 + q);
                continue;
            }
            Gob(Spot(wall, x0, rnd, 0.28f, 1f), r * F(1.05f, 1.6f), r, r * F(0.55f, 0.9f), what < 0.09f ? 1f : what < 0.22f ? 4f : F(1.9f, 3.1f), F(0f, 0.40f), 100 + q);
        }
        void Gob(int id, float a, float b, float c, float lay, float out1, int no)
        {
            const int Sides = 12, Rings = 9;
            V3 n = Unit(pit.N[id]), x = Unit(new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)) + fib * 0.8f);
            x = Unit(x - n * (Dot(x, n) * 0.85f));
            V3 y = Unit(Cross(n, x)), z = Cross(x, y), p = pit.P[id] + n * (c * out1);
            float sd = s1 + no * 3.7f;
            int start = pit.P.Count;
            pit.Bend = pit.W[id];
            var ring = new int[Sides * Rings];
            for (int i = 0; i < Sides; i++)
                for (int k = 0; k < Rings; k++)
                {
                    float f = -6.2831853f * i / Sides, t = 3.1415927f * k / (Rings - 1), st = MathF.Sin(t);
                    var d = new V3(MathF.Cos(t), st * MathF.Cos(f), st * MathF.Sin(f));
                    // (torn, not round: a smooth one looked like a capsule)
                    float r = 0.60f + 0.80f * Noise(d * 1.7f + new V3(sd, 0f, 0f)) + 0.75f * (Noise(d * 3.4f + new V3(0f, sd, 0f)) - 0.5f);
                    ring[i * Rings + k] = pit.Add(p + x * (d.x * a * r) + y * (d.y * b * r) + z * (d.z * c * r), 1f, lay, 0f, 1f);
                }
            TornHead.Sheet(pit, ring, Sides, Rings, null, true);
            OneNormal(pit, ring, 0, Rings); OneNormal(pit, ring, Rings - 1, Rings);
            Tag(pit, start, lay, x, pit.H[id]);
        }
    }

    // where the middle of that side of him runs through the lattice (along u), NaN: not here
    private float FrontAt(V3 way)
    {
        if (Dot(way, way) < 0.5f) return float.NaN;
        int best = -1;
        float most = 0.97f;
        for (int i = 0; i < G; i++) { float d = -Dot(In[G / 2 * G + i], way); if (d > most) { most = d; best = i; } }
        return best < 0 ? float.NaN : (best * 2f / (G - 1) - 1f) * Hu;
    }
    // (8) The flap of skin a shotgun peeled off along him: as wide as the strip it came off and as long, or a little less (its end torn
    // off on the way), still on him at its far end, where the pellets went on. Folded back over his skin past that end, or, as he lies,
    // turned up off him and hanging from it (PeelTurn: 0 lying back, pi/2 standing out, more: hanging out over the strip), sagging the
    // farther out. Its skin side, the raw side under it (fat and blood) and a torn edge round it; opening, it peels back from where it
    // lay over the strip (Shut). Not made of the spokes: those run round the middle, so their strips crossed over the hole.
    internal static bool BenchNoFlap;
    private void PeelFlap(TornHead.Part m, float pu, float pv, float curl, float thick, float seed)
    {
        var rnd = new Random((int)(seed * 31313f) + 5);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float au = -pv, av = pu;
        // the hole's edge, across and along the way the shot went, from its middle
        var A = new float[spokes]; var S = new float[spokes];
        float aLo = 9f, aHi = -9f;
        for (int i = 0; i < spokes; i++)
        {
            float du = eu[i] - cu, dv = ev[i] - cv;
            A[i] = du * au + dv * av; S[i] = du * pu + dv * pv;
            aLo = Math.Min(aLo, A[i]); aHi = Math.Max(aHi, A[i]);
        }
        if (!(aHi - aLo > 0.012f)) return;
        bool Chord(float a, out float lo, out float hi)
        {
            lo = 9f; hi = -9f;
            for (int i = 0; i < spokes; i++)
            {
                int j = (i + 1) % spokes;
                if ((A[i] - a) * (A[j] - a) > 0f || A[i] == A[j]) continue;
                float s = S[i] + (S[j] - S[i]) * (a - A[i]) / (A[j] - A[i]);
                lo = Math.Min(lo, s); hi = Math.Max(hi, s);
            }
            return hi >= lo;
        }
        // it hangs on along a straight line across the end of the hole (a little in from its very end): the flap is what lay uprange
        // of that line, folded over about it. (Each strip hanging on at its own end of the hole put the outer ones mid-way along its
        // sides: a sliver along its edge.)
        float sEnd = -9f;
        for (int i = 0; i < spokes; i++) sEnd = Math.Max(sEnd, S[i]);
        float rho = (aHi - aLo) * 0.5f, sh = sEnd - 0.45f * rho, aL = 9f, aR = -9f;
        for (float a = aLo; a <= aHi; a += 0.001f)
            if (Chord(a, out float lo, out float hi) && lo < sh - 0.003f && hi > sh) { aL = Math.Min(aL, a); aR = Math.Max(aR, a); }
        if (!(aR - aL > 0.012f)) return;
        aLo = aL; aHi = aR;
        const int FC = 17, FR = 15;
        float inset = Math.Min(0.0015f, (aHi - aLo) * 0.05f), colW = (aHi - aLo - 2f * inset) / (FC - 1f), lenK = F(0.74f, 0.96f), s1 = seed * 41.3f;
        float c0 = MathF.Cos(PeelTurn), s0 = MathF.Sin(PeelTurn), mix = Step01(0.15f, 0.6f, PeelTurn), sagK = 0.25f + 0.60f * Step01(0.4f, 1.4f, PeelTurn);
        float swing = (0.12f + 0.88f * Step01(0.5f, 1.4f, PeelTurn)) * 0.8f;
        // (narrower towards its torn end, its sides torn raggedly, cupped a little: a flat strip with straight sides was a slab)
        float aMid = (aLo + aHi) * 0.5f, narrow = F(0.12f, 0.38f), cup = F(-0.005f, 0.009f);
        bool down = Dot(Down, Down) > 0.5f;
        int n = FC * FR;
        var P = new V3[n]; var Nr = new V3[n]; var Was = new V3[n]; var Wn = new V3[n]; var Sk = new V3[n];
        var Sf = new float[n]; var Hh = new float[n]; var Th = new float[n]; var Fr = new float[n]; var Wc = new V4[FC]; var len = new float[FC];
        float lastLo = 0f, lastHi = 0f;
        for (int c = 0; c < FC; c++)
        {
            float a = aLo + inset + colW * c, x = 2f * c / (FC - 1f) - 1f, ax = MathF.Abs(x);
            if (!Chord(a, out float lo, out float hi) || !(lo < sh)) { lo = lastLo; hi = lastHi; }
            lastLo = lo; lastHi = hi;
            hi = Math.Max(sh, hi - 0.30f * rho);      // (a little curved, as the end of the hole is)
            float L = Math.Max(0.002f, (hi - lo) * lenK * (0.90f + 0.20f * Noise(new V3(a * 25f, s1, 3.1f))) * (1f - 0.30f * MathF.Pow(ax, 2.5f)) * (0.97f + 0.06f * Noise(new V3(a * 140f, s1, 9.7f))));
            len[c] = L; PeelLong = Math.Max(PeelLong, L);
            float hu = cu + a * au + hi * pu, hv = cv + a * av + hi * pv;      // where it still hangs on
            Wc[c] = WAt(hu, hv);
            _ = Drawn(hu, hv, out V3 hn);
            V3 h3 = Drawn(hu + pu * 0.004f, hv + pv * 0.004f, out _) - Drawn(hu - pu * 0.004f, hv - pv * 0.004f, out _);
            h3 = Unit(h3 - hn * Dot(h3, hn));
            V3 a3 = Drawn(hu + au * 0.004f, hv + av * 0.004f, out _) - Drawn(hu - au * 0.004f, hv - av * 0.004f, out _);
            a3 = Unit(a3 - hn * Dot(a3, hn));
            // (it starts tucked into the edge, so no gap shows under the fold)
            V3 rig = Drawn(hu - pu * 0.0015f, hv - pv * 0.0015f, out _) - hn * 0.004f, lie1 = rig, lie2 = rig, nRig = h3 * s0 - hn * c0;
            for (int r = 0; r < FR; r++)
            {
                float f = r / (FR - 1f), t = L * f;
                int id = c * FR + r;
                float wf = 1f - narrow * MathF.Pow(f, 1.3f), da = (a - aMid) * (wf - 1f) + ax * ax * ax * (Noise(new V3(x * 3f, f * 6f, s1 + 5f)) - 0.5f) * 0.007f * Step01(0f, 0.25f, f);
                V3 lie, ln = hn;
                if (r == 0) lie = rig;
                else
                {
                    // lying back over his skin past where it hangs on, a little off it, curling up at its torn end and its sides
                    float lu = hu + pu * (0.0012f + t) + au * da, lv = hv + pv * (0.0012f + t) + av * da;
                    if (MathF.Abs(lu) < Hu * 0.96f && MathF.Abs(lv) < Hv * 0.96f)
                    {
                        V3 sp = Drawn(lu, lv, out ln);
                        float lift = 0.0012f + 0.0022f * MathF.Exp(-t / 0.004f) + curl * Step01(0.6f, 1f, f) * f + 0.0022f * ax * ax * ax * ax * f
                                   + 0.0016f * (Noise(new V3((lu + U0) * 28f, (lv + V0) * 28f, s1)) - 0.5f);
                        lie = sp + ln * lift;
                    }
                    else lie = r >= 2 ? lie1 + (lie1 - lie2) : lie1 + h3 * (L / (FR - 1f));      // (off the lattice: on as it went)
                    // .. or turned up off him about that end, sagging the more the farther out
                    rig += Unit(h3 * c0 + hn * s0 + Down * (down ? sagK * f : 0f)) * (L / (FR - 1f));
                }
                lie2 = lie1; lie1 = lie;
                V3 rigAt = r == 0 ? rig : rig + a3 * da + nRig * (cup * x * x * f);
                P[id] = lie + (rigAt - lie) * mix;
                Nr[id] = Unit(ln * -1f + (nRig + ln) * mix);      // (which way its skin side faces, roughly: only to tell the sides apart)
                // where it was: over the strip it came off, as his skin was
                float wu = hu - pu * t + au * da, wv = hv - pv * t + av * da;
                Was[id] = Skin(wu, wv, out V3 wn, out _, out _) + wn * 0.0009f; Wn[id] = wn;
                Sk[id] = MapAt(wu, wv);
                Hh[id] = 0.02f + t;
                Sf[id] = swing * Math.Clamp(L / 0.045f, 0f, 1f) * f * f;
                Fr[id] = Math.Max(0f, Math.Min(L - t, Math.Min(c, FC - 1 - c) * colW * wf));      // (how far from its torn edge)
                Th[id] = thick * (0.85f + 0.3f * Noise(new V3(c * 0.71f, r * 0.53f, s1 + 7f))) * (r == 0 ? 0.5f : 1f);
            }
        }
        Drape(FC, FR, P, Nr, Th, Wc, Sf, false);
        FlapMesh(m, FC, FR, P, Nr, Was, Wn, Sk, Sf, Hh, Th, Fr, Wc);
    }
    // (.. its two sides and its torn edge, from its points as they lie: FC strips of FR points)
    public static void FlapMesh(TornHead.Part m, int FC, int FR, V3[] P, V3[] Nr, V3[] Was, V3[] Wn, V3[] Sk, float[] Sf, float[] Hh, float[] Th, float[] Fr, V4[] Wc, bool all = false)
    {
        int n = FC * FR;
        // its skin side's normals, from the sheet as it lies
        for (int c = 0; c < FC; c++)
            for (int r = 0; r < FR; r++)
            {
                int id = c * FR + r;
                V3 dc = P[Math.Min(c + 1, FC - 1) * FR + r] - P[Math.Max(c - 1, 0) * FR + r], dr = P[c * FR + Math.Min(r + 1, FR - 1)] - P[c * FR + Math.Max(r - 1, 0)];
                V3 q = Cross(dc, dr);
                if (q.sqrMagnitude > 1e-14f) { q = Unit(q); Nr[id] = Dot(q, Nr[id]) < 0f ? q * -1f : q; }
            }
        var sk = new int[n]; var rw = new int[n];
        for (int c = 0; c < FC; c++)
        {
            m.Bend = Wc[c];
            for (int r = 0; r < FR; r++)
            {
                int id = c * FR + r;
                int v = sk[id] = m.Add(P[id], 0f, Fr[id], Sf[id], 1f);
                m.N[v] = Nr[id]; m.H[v] = Hh[id]; m.Shut[v] = Was[id] - P[id]; m.Sk[v] = Sk[id];
                // (the raw side: fat in lobules and blood, meat at the torn edge: kind 6 in CarlFlowTorn.cginc)
                V3 low = P[id] - Nr[id] * Th[id];
                int q = rw[id] = m.Add(low, 6f, Fr[id], Sf[id], 0.9f);
                m.N[q] = Nr[id] * -1f; m.H[q] = Hh[id]; m.Shut[q] = Was[id] - Wn[id] * Th[id] - low; m.Sk[q] = Sk[id];
            }
        }
        void Quad(int a, int b, int c2, int d) { m.T.Add(a); m.T.Add(b); m.T.Add(c2); m.T.Add(b); m.T.Add(d); m.T.Add(c2); }
        for (int c = 0; c + 1 < FC; c++)
            for (int r = 0; r + 1 < FR; r++)
            {
                Quad(sk[c * FR + r], sk[(c + 1) * FR + r], sk[c * FR + r + 1], sk[(c + 1) * FR + r + 1]);
                Quad(rw[c * FR + r], rw[c * FR + r + 1], rw[(c + 1) * FR + r], rw[(c + 1) * FR + r + 1]);
            }
        // its torn edge: down one side, across its end, up the other (where it hangs on it goes on into his skin)
        var edge = new List<int>();
        for (int r = 0; r < FR; r++) edge.Add(r);
        for (int c = 1; c < FC; c++) edge.Add(c * FR + FR - 1);
        for (int r = FR - 2; r >= 0; r--) edge.Add((FC - 1) * FR + r);
        if (all) for (int c = FC - 2; c >= 0; c--) edge.Add(c * FR);      // (171: torn off him: all the way round)
        var e0 = new int[edge.Count]; var e1 = new int[edge.Count]; var e2 = new int[edge.Count];
        for (int j = 0; j < edge.Count; j++)
        {
            int id = edge[j], c = id / FR, r = id % FR;
            V3 o = default;
            if (c == 0) o += P[id] - P[FR + r];
            if (c == FC - 1) o += P[id] - P[(FC - 2) * FR + r];
            if (r == FR - 1) o += P[id] - P[c * FR + FR - 2];
            if (all && r == 0) o += P[id] - P[c * FR + 1];
            o = o - Nr[id] * Dot(o, Nr[id]);
            o = o.sqrMagnitude > 1e-14f ? Unit(o) : Nr[id];
            float th = Th[id];
            V3 mid = P[id] - Nr[id] * (th * 0.5f) + o * (th * (0.30f + 0.3f * Noise(P[id] * 400f)));
            m.Bend = Wc[c];
            e0[j] = m.Add(P[id], 1f, 0.0001f, Sf[id], 0.85f); m.N[e0[j]] = Unit(o + Nr[id] * 0.6f);
            e1[j] = m.Add(mid, 1f, 0f, Sf[id], 0.85f); m.N[e1[j]] = o;
            e2[j] = m.Add(P[id] - Nr[id] * th, 1f, 0.0001f, Sf[id], 0.85f); m.N[e2[j]] = Unit(o - Nr[id] * 0.6f);
            V3 w0 = Was[id] - P[id], w2 = Was[id] - Wn[id] * th - (P[id] - Nr[id] * th);
            m.Shut[e0[j]] = w0; m.Shut[e2[j]] = w2; m.Shut[e1[j]] = (w0 + w2) * 0.5f;
            m.H[e0[j]] = m.H[e1[j]] = m.H[e2[j]] = Hh[id];
            m.Sk[e0[j]] = m.Sk[e1[j]] = m.Sk[e2[j]] = Sk[id];
        }
        for (int j = 0; j + 1 < edge.Count; j++) { Quad(e0[j], e0[j + 1], e1[j], e1[j + 1]); Quad(e1[j], e1[j + 1], e2[j], e2[j + 1]); }
        for (int c = 1; c < FC; c += 4) m.Tips.Add(P[c * FR + FR - 1]);
    }

    private V4 WAt(float u, float v) { Skin(u, v, out _, out V4 w, out _); return w; }
    private static float Fraction(float a) => a - MathF.Floor(a);
    private static float Sq(float a) => a * a;

    // a string of flesh along a path, thinner to a loose end
    private static void Rope(TornHead.Part m, V3[] path, float r0, bool loose, float seed, float kind = 1f, V4[] ws = null, float sky = 0.9f)
    {
        const int Sides = 7;
        int n = path.Length;
        var ring = new int[n * Sides];
        V3 a = default;
        for (int k = 0; k < n; k++)
        {
            var way = Unit(path[Math.Min(k + 1, n - 1)] - path[Math.Max(k - 1, 0)]);
            if (k == 0) a = MathF.Abs(way.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f);
            a = Unit(a - way * Dot(a, way));
            var b = Cross(way, a);
            float s = k / (n - 1f), r = r0 * (loose ? 1.25f - 1.0f * s + 0.5f * MathF.Exp(-Sq((s - 0.9f) / 0.08f)) : 1.15f - 0.45f * MathF.Sin(s * 3.1416f)) * (0.75f + 0.5f * Noise(new V3(k * 0.8f, seed, 1f)));
            if (k == n - 1 && loose) r *= 0.35f;
            if (ws != null) m.Bend = ws[k];
            for (int c = 0; c < Sides; c++)
            {
                float g = 6.2831853f * c / Sides;
                ring[c * n + k] = m.Add(path[k] + a * (MathF.Cos(g) * r) + b * (MathF.Sin(g) * r * 0.7f), kind, kind > 4f ? s * 0.02f : 0.012f, loose ? s * s * 0.55f : 0f, sky);
            }
        }
        TornHead.Sheet(m, ring, Sides, n, null, true);
    }

    // a bone along a path: r1 thick (the way out), r2 wide; either end broken off in splinters, or not
    private static void Bar(TornHead.Part m, V3[] path, V3[] outs, float r1, float r2, bool brokenA, bool brokenB, Random rnd, float seed, V4[] ws, float flat, float uneven = 0f, bool round = false)
    {
        const int Sides = 20, In1 = 5;
        int n = path.Length;
        var ring = new int[n * Sides];
        var inner0 = new int[In1 * Sides];
        var inner1 = new int[In1 * Sides];
        var jag0 = new float[Sides];
        var jag1 = new float[Sides];
        float slant0 = (float)rnd.NextDouble() * 6.2831853f, slant1 = (float)rnd.NextDouble() * 6.2831853f, s2 = (float)rnd.NextDouble() * 40f;
        float shardAt = (float)rnd.NextDouble() * 6.2831853f, shardBy = 1.2f + 1.6f * (float)rnd.NextDouble(), shard = 0.3f + 1.5f * (float)rnd.NextDouble();
        for (int c = 0; c < Sides; c++)
        {
            float g = 6.2831853f * c / Sides;
            float Shard(float at) { float d = MathF.Abs(g - at) % 6.2831853f; d = Math.Min(d, 6.2831853f - d) / 0.5f; return Math.Max(0f, 1f - d) * shard; }
            float Jag(float slant, float s) => r2 * (0.85f * MathF.Cos(g - slant) + 1.5f * (Noise(new V3(MathF.Cos(g) * 1.5f + s, MathF.Sin(g) * 1.5f, seed)) - 0.5f) + 0.9f * (Noise(new V3(MathF.Cos(g) * 4f + s, MathF.Sin(g) * 4f, seed + 5f)) - 0.5f) + Shard(slant + shardAt) + 0.6f * Shard(slant + shardAt + shardBy));
            jag0[c] = brokenA ? Jag(slant0, s2 + 11f) : 0f;
            jag1[c] = brokenB ? Jag(slant1, s2) : 0f;
        }
        for (int k = 0; k < n; k++)
        {
            var way = Unit(path[Math.Min(k + 1, n - 1)] - path[Math.Max(k - 1, 0)]);
            var a = Unit(outs[k] - way * Dot(outs[k], way));
            var b = Cross(way, a);
            m.Bend = ws[k];
            float last = Math.Min(4f, n * 0.5f), near1 = Math.Clamp((k - (n - 1 - last)) / last, 0f, 1f), near0 = Math.Clamp((last - k) / last, 0f, 1f), f = 0.92f + 0.16f * Noise(new V3(k * 0.35f, seed, s2));
            for (int c = 0; c < Sides; c++)
            {
                float g = 6.2831853f * c / Sides, cg = MathF.Cos(g), sg = MathF.Sin(g);
                // (a rib is flat: its sides rounded)
                float cf = MathF.Sign(cg) * MathF.Pow(MathF.Abs(cg), 1f - flat * 3f), wide = uneven <= 0f ? 1f : 1f - uneven * 0.62f * Step01(0.35f, 0.75f, Noise(new V3(k * 0.42f, seed + (sg > 0f ? 0f : 7f), 3f))) + uneven * 0.12f * Noise(new V3(k * 1.3f, seed + c * 0.2f, 9f));
                float shut = 1f;
                if (round) { float e = Math.Min(k, n - 1 - k) / 2.5f; if (e < 1f) shut = MathF.Sqrt(Math.Max(0f, 1f - (1f - e) * (1f - e))); }
                V3 off = (a * (cf * r1) + b * (sg * r2 * wide)) * (f * shut), p = path[k] + off + way * (jag1[c] * near1 - jag0[c] * near0);
                float edge = 0.05f;
                if (brokenB) edge = Math.Min(edge, (path[n - 1] - path[k]).magnitude);
                if (brokenA) edge = Math.Min(edge, (path[0] - path[k]).magnitude);
                ring[c * n + k] = m.Add(p, 2f, edge, 0f, 1f);
                if (brokenB && k == n - 1) Cap(inner1, jag1[c], 1f);
                if (brokenA && k == 0) Cap(inner0, jag0[c], -1f);
                void Cap(int[] to, float jag, float dir)
                {
                    for (int q = 0; q < In1; q++)
                    {
                        float h = q / (In1 - 1f), w = q == 0 ? 1f : 0.82f * (1f - h * h);
                        to[c * In1 + (dir > 0f ? q : In1 - 1 - q)] = m.Add(path[k] + off * w + way * (dir * (jag * (1f - h) - r1 * 1.3f * h)), 3f, 0f, 0f, 1f);
                    }
                }
            }
            if ((brokenB && k == n - 1) || (brokenA && k == 0)) m.Tips.Add(path[k]);
        }
        TornHead.Sheet(m, ring, Sides, n, null, true);
        if (brokenB) TornHead.Sheet(m, inner1, Sides, In1, null, true);
        if (brokenA) TornHead.Sheet(m, inner0, Sides, In1, null, true);
    }
}

}
