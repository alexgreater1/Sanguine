using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (84) Melee wounds of their own (owner: "currently it just reuses the gore from the current wounds", capture of axe damage:
/// round torn holes). A blade's hit is booked by the game as craters marked as cuts (Crater.Look.x = 3, IsBlade56), one or
/// more along the line it took. Each blow's become one line (rest space) on its OpenWound; a blow along the same line
/// again makes that one deeper and longer. The shape: FleshOpen.Gash.cs; shown like a caved-in head's (its skin ours, cut
/// along the lines; CarlFlowTorn _TornDown.w 3, 3.5 for a clean blade: hardly bruised).
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<OpenWound, List<(Vector3 A, Vector3 B, float Deep)>> chopBuf = new();
    private int stabsSinceLog;
    private int gashesSinceLog, gashCutsSinceLog, gashLinesBadSinceLog, meleeNotCutSinceLog, gashCapsHeldSinceLog, gashSwingsSinceLog, gashHeadsSinceLog;
    private float gashLongest;
    private static bool GashesOn => Settings.Gore(Settings.BladeGashes);

    // is that place, or the line a blade took there, within d of one of its lines (rest space)?
    private static bool NearCuts(OpenWound o, Vector3 p, Vector3 a, Vector3 b, float d)
    {
        foreach (var c in o.Cuts)
            if (ToSegment(p, c.A, c.B) < d || ToSegment(a, c.A, c.B) < d * 0.5f || ToSegment(b, c.A, c.B) < d * 0.5f || ToSegment((a + b) * 0.5f, c.A, c.B) < d) return true;
        foreach (var s in o.Strokes)
            if (ToStroke(s, p, out _) < d || ToStroke(s, a, out _) < d * 0.5f || ToStroke(s, b, out _) < d * 0.5f) return true;
        return false;
    }

    // the line a blade's crater runs along (rest space), and how deep the game makes it there
    private (bool Cut, Vector3 A, Vector3 B, float Deep) BladeLine(GameWound c, Vector3 rest, float r, int id, HitZone zone)
    {
        Vector3 ax = (Vector3)c.Axis, nrm = (Vector3)c.Normal;
        float al = ax.magnitude;
        ax = al > 0.5f && al < 2f ? ax / al : default;
        var w2 = c.Wave2;
        float a0 = Math.Min(w2.x, w2.y), a1 = Math.Max(w2.x, w2.y), deep = c.Cap * c.CoreC * 0.85f;
        Vector3 A = rest, B = rest;
        string how;
        // (the game's machine code, HumanoidTissue.BladeF60: a cut is as deep as it gets out to half of radius x stretch along its axis,
        // and none past radius x stretch; Wave2.xy only trims that further. Taken alone, Wave2 made every cut 30-50 cm long, so each
        // frame's new crater of one swing lay off the lines and became a gash of its own: owner, "4-5 extra cuts on his arm")
        float reach = Math.Clamp(r * Math.Max(c.Stretch, 1f), 0.004f, 0.12f);
        if (ax.sqrMagnitude > 0.5f)
        {
            float lo = -reach, hi = reach;
            how = "its size";
            if (float.IsFinite(a0) && float.IsFinite(a1) && Math.Min(a1, reach) - Math.Max(a0, -reach) > 0.003f) { lo = Math.Max(a0, -reach); hi = Math.Min(a1, reach); how = "its run within its size"; }
            A = rest + ax * lo; B = rest + ax * hi;
        }
        else { how = "none"; gashLinesBadSinceLog++; }
        if (!(deep > 0.002f && deep < 0.2f)) deep = 0f;
        if (Settings.DebugLog.Value && bladeLogs++ < 12)
        {
            var lk = c.Look; var w1 = c.Wave1;
            Plugin.L.LogInfo($"Sanguine: a blade's cut in body {id}'s {zone?.name}: radius {r * 1000f:0.0} mm, stretch {c.Stretch:0.00}, cap {c.Cap:0.0000}, core {c.CoreC:0.000}, look ({lk.x:0.##} {lk.y:0.##} {lk.z:0.##} {lk.w:0.##}), its axis {Dot(ax, Unit(nrm)):0.00} along its normal, wave1 ({w1.x:0.###} {w1.y:0.###} {w1.z:0.###} {w1.w:0.###}), wave2 ({a0:0.####} {a1:0.####} {w2.z:0.###} {w2.w:0.###}) -> a line {(B - A).magnitude * 100f:0.0} cm from {how}, {deep * 100f:0.0} cm deep");
        }
        return (true, A, B, deep);
    }

    // is that place (rest space) within d of one of the places it was hit?
    private static bool NearPlaces(OpenWound o, Vector3 p, float d)
    {
        foreach (var q in o.Places) if ((q.At - p).sqrMagnitude < d * d) return true;
        return false;
    }

    private void NoteChop(OpenWound o, Vector3 a, Vector3 b, float deep)
    {
        if (!chopBuf.TryGetValue(o, out var l)) chopBuf[o] = l = new();
        l.Add((a, b, deep));
    }

    // How hard the blade is swung: its fastest point's speed, held a moment (m/s). Seen in the log: 4.5 m/s a push, 12 a swing,
    // 20-23 a full chop. (86: owner, "layers of skin that if you swing harder get cut (epidermis, dermis, and hypodermis, then
    // muscles and bone)": how deep a gash goes is by this, the game's own depth only a floor under it)
    private float swingPeak, swingStrengthMost;
    private int swingsMeasuredSinceLog, seamSheetsMade;
    private void TrackSwing(float dt)
    {
        if (!GashesOn || dt <= 0f) return;
        float v = 0f;
        try
        {
            foreach (var r in RigsNow())
            {
                if (r == null || r.Fists || !r.Alive) continue;
                var hands = r.Hands;
                for (int i = 0; hands != null && i < hands.Length; i++)
                {
                    var h = hands[i];
                    var rb = h?.Body;
                    if (rb == null) continue;
                    var tool = h.W?.Blade926;
                    Vector3 vel = tool != null && tool.Length > 0 && tool[0] != null ? rb.GetPointVelocity(tool[0].bounds.center) : rb.linearVelocity;
                    if (IsFiniteV(vel)) { v = Math.Max(v, vel.magnitude); if (vel.magnitude > swingPeak && vel.magnitude > 2f) swingDir = Unit(vel); }
                }
            }
        }
        catch { }
        swingPeak = Math.Max(v, swingPeak * MathF.Exp(-dt / 0.15f));
    }
    // 0 a push .. 1 a full chop (up to 1.25)
    private float SwingStrength() => Math.Clamp((swingPeak - 4f) / 16f, 0f, 1.25f);
    // how deep this blow cuts (m): a light one only through his skin, a hard one through fat and muscle, an axe to the bone
    private static float SwingDeep(bool axe, float s, float game) =>
        Math.Max(axe ? 0.013f + 0.056f * MathF.Pow(s, 1.1f) : 0.0055f + 0.040f * MathF.Pow(s, 1.15f), Math.Min(game, 0.10f) * 0.35f);      // (174: a machete's were 0.4-2 cm deep in the owner's log: a third deeper all round)

    // one look's cuts on each wound: all its craters' lines as one line (a blow), and that onto the lines it already has
    private void FoldChops(float now)
    {
        float strength = SwingStrength();
        // (92: a stab is slow, so it was cut as deep as a push, 0.4-1.3 cm, and only as long as the game's little crater: owner, "stab
        // wounds are very small". A blade that went in point first goes in deep, and the hole is as wide as the blade)
        bool stab = Time.time - LastStabAt < 0.5f && Time.time >= LastStabAt;
        foreach (var (o, l) in chopBuf)
        {
            Vector3 mean = default;
            float deep = 0f;
            foreach (var (a, b, d) in l) { mean += a + b; deep = Math.Max(deep, d); }
            deep = SwingDeep(o.Kind == 2, strength, deep);
            if (stab && o.Kind != 2) { deep = Math.Max(deep, Math.Clamp(0.035f + 0.4f * deep, 0.035f, 0.06f)); stabsSinceLog++; }
            swingsMeasuredSinceLog++;
            swingStrengthMost = Math.Max(swingStrengthMost, strength);
            mean = mean / (2f * l.Count);
            Vector3 way = default;
            float far = 0f;
            foreach (var (a, b, _) in l) { var d = b - a; if (d.sqrMagnitude > far) { far = d.sqrMagnitude; way = d; } }
            foreach (var (a, b, _) in l) foreach (var p in new[] { a, b }) { var d = p - mean; if (d.sqrMagnitude * 4f > far) { far = d.sqrMagnitude * 4f; way = d; } }
            if (far > 1e-10f)
            {
                way = Unit(way);
                // (the way they lie along, most of all)
                for (int it = 0; it < 4; it++)
                {
                    Vector3 nw = default;
                    foreach (var (a, b, _) in l) { var da = a - mean; var db = b - mean; nw += da * Dot(da, way) + db * Dot(db, way); }
                    if (nw.sqrMagnitude > 1e-14f) way = Unit(nw);
                }
            }
            float lo = 0f, hi = 0f;
            foreach (var (a, b, _) in l) { float ta = Dot(a - mean, way), tb = Dot(b - mean, way); lo = Math.Min(lo, Math.Min(ta, tb)); hi = Math.Max(hi, Math.Max(ta, tb)); }
            if (stab && o.Kind != 2 && far > 1e-10f)
            {
                float want = 0.045f + 0.02f * Rand();
                if (hi - lo < want) { float m = (lo + hi) * 0.5f; lo = m - want * 0.5f; hi = m + want * 0.5f; }
            }
            // (174) a real swing lays him open along more of the blade than the game's little craters say: 3-16 cm in the log, most under 7
            else if (!stab && far > 1e-10f && strength > 0.12f)
            {
                var rg = o.Zone.Region;
                float full = Trunkish(rg) ? 0.24f : rg == BodyRegion.Head ? 0.11f : 0.115f;
                float want = Math.Min((o.Kind == 2 ? 0.075f + 0.045f * strength : 0.085f + 0.13f * strength) * (0.8f + 0.4f * Rand()), full);
                if (hi - lo < want) { float m = (lo + hi) * 0.5f + (Rand() - 0.5f) * 0.2f * want; lo = m - want * 0.5f; hi = m + want * 0.5f; }
            }
            // (the same swing still: its line goes on; a blow of its own: onto the lines it has, or a new one)
            if (CleftFold(o, mean + way * lo, mean + way * hi, deep, now)) gashCutsSinceLog++;
            else if (now - o.ChopAt < 0.45f && o.ChopCut >= 0 && o.ChopCut < o.Cuts.Count) { o.Cuts[o.ChopCut] = Refit(o.Cuts[o.ChopCut], mean + way * lo, mean + way * hi, deep); gashSwingsSinceLog++; }
            else
            {
                o.ChopCut = AddCut(o, mean + way * lo, mean + way * hi, deep, true); gashCutsSinceLog++;
                if (o.ChopCut >= 0 && o.ChopCut < o.Cuts.Count) HackLoose(o, o.Cuts[o.ChopCut].Hits, mean, strength, now);
            }
            o.ChopAt = now;
        }
        chopBuf.Clear();
    }

    // (174, owner: "repeated hits should hack pieces loose, flaps hanging, chunks chopped out") the third chop of an axe on one place, the fifth of a blade: a
    // piece of him comes out, and what was a gash is a torn hole that grows with every blow after
    private int hackedSinceLog;
    private void HackLoose(OpenWound o, int hits, Vector3 rest, float strength, float now)
    {
        bool axe = o.Kind == 2;
        if (hits < (axe ? 3 : 5) || o.Zone == null || o.Zone.WasCollected || o.Zone.Region == BodyRegion.Head || o.Why is not ("an axe" or "a blade")) return;
        try
        {
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, rest.y);
            Vector3 p = HumanoidTissue.FromRest60(o.Zone, rest), inn = HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, rest.y, ax.y));
            if (!IsFiniteV(p) || !IsFiniteV(inn) || (p - inn).magnitude < 0.01f) return;
            Vector3 outw = Unit(p - inn);
            if (!MachineTear(o.B, o.Id, o.Zone, p, outw * -1f, (axe ? 1.1f : 0.8f) + 0.5f * strength, o.Why, now, axe ? 2 : 4)) return;
            hackedSinceLog++;
            var way = Unit(outw + (swingDir.sqrMagnitude > 0.5f ? swingDir * 0.9f : default));
            Remains(p + outw * 0.02f, way, 2.2f, 0.8f, 1.6f, false, false, o.B.Pointer, o.Id, now);
            HeadBlood(p, way, 0.55f, 22, now);
            GoreSound(GoreMix.Kind.Pull, p, 0.7f, 0.85f);
            if (Settings.DebugLog.Value && hackLogs++ < 30) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: a piece HACKED OUT of him (blow {hits} on one place, {o.Weapon})");
        }
        catch { }
    }
    private int hackLogs;
    private Vector3 swingDir;                                // the way the blade went at its fastest

    // one line through both: the way they run together, as far as either goes (at most 35 cm)
    private static (Vector3 A, Vector3 B, float Deep, int Hits) Refit((Vector3 A, Vector3 B, float Deep, int Hits) c, Vector3 a, Vector3 b, float deep)
    {
        Vector3 mean = (c.A + c.B + a + b) * 0.25f, way = c.B - c.A, nw = b - a;
        if (Dot(way, nw) < 0f) nw = nw * -1f;
        way = way + nw;
        if (way.sqrMagnitude < 1e-10f) return (c.A, c.B, Math.Max(c.Deep, deep), c.Hits);
        way = Unit(way);
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var p in new[] { c.A, c.B, a, b }) { float t = Dot(p - mean, way); lo = Math.Min(lo, t); hi = Math.Max(hi, t); }
        if (hi - lo > 0.35f) { float m = (lo + hi) * 0.5f; lo = m - 0.175f; hi = m + 0.175f; }
        return (mean + way * lo, mean + way * hi, Math.Max(c.Deep, deep), c.Hits);
    }

    private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var d = b - a;
        float l2 = d.sqrMagnitude, t = l2 > 1e-10f ? Math.Clamp(Dot(p - a, d) / l2, 0f, 1f) : 0f;
        return (p - (a + d * t)).magnitude;
    }

    // a blow: along a line it already has (chopped again), that one goes deeper and on as far as this one; else a new one
    // (blow: a new one, one more along the line it lies on; else a line of another gash taken in: its blows as they were. Returns which)
    // (88: owner, "melee injuries don't get deeper as you hit them more": a blow was the same line only with its middle within
    // 2 cm of it and lying along it (37 degrees); a swing never lands quite where the last one did, so most made a new shallow
    // line beside it. Now within 3 cm and 50 degrees; and a blow across a line (closer than 1.5 cm to it) cuts that one deeper too)
    private static int AddCut(OpenWound o, Vector3 a, Vector3 b, float deep, bool blow, int hits = 1)
    {
        for (int i = 0; i < o.Cuts.Count; i++)
        {
            var c = o.Cuts[i];
            Vector3 cw = c.B - c.A, nw = b - a;
            float cl = cw.magnitude, nl = nw.magnitude, along = cl > 0.005f && nl > 0.005f ? MathF.Abs(Dot(cw / cl, nw / nl)) : 1f;
            if (ToSegment((a + b) * 0.5f, c.A, c.B) > (blow ? 0.03f : 0.02f) || along < (blow ? 0.64f : 0.8f)) continue;
            int h = blow ? c.Hits + 1 : Math.Max(c.Hits, hits);
            if (cl > 0.005f)
            {
                var dir = cw / cl;
                float ta = Dot(a - c.A, dir), tb = Dot(b - c.A, dir), lo = Math.Min(0f, Math.Min(ta, tb)), hi = Math.Max(cl, Math.Max(ta, tb));
                o.Cuts[i] = (c.A + dir * lo, c.A + dir * hi, Math.Max(c.Deep, deep), h);
            }
            else o.Cuts[i] = (a, b, Math.Max(c.Deep, deep), h);
            return i;
        }
        int first = blow ? 1 : hits;
        if (blow)
            for (int i = 0; i < o.Cuts.Count; i++)
            {
                var c = o.Cuts[i];
                float met = float.MaxValue;
                for (int q = 0; q <= 6; q++) met = Math.Min(met, ToSegment(Vector3.Lerp(a, b, q / 6f), c.A, c.B));
                if (met > 0.015f) continue;
                // (where they cross the old one goes deeper; the new one starts as deep as that is there)
                o.Cuts[i] = (c.A, c.B, c.Deep, c.Hits + 1);
                deep = Math.Max(deep, c.Deep * 0.8f);
                first = Math.Max(first, c.Hits);
            }
        o.Cuts.Add((a, b, deep, first));
        if (o.Cuts.Count > 8) { o.Cuts.RemoveAt(0); if (o.ChopCut >= 0) o.ChopCut--; }
        return o.Cuts.Count - 1;
    }

    // how deep a gash is (m): by how hard the hardest blow along it was swung (SwingDeep: a blade 3.5 mm - 3 cm, an axe 0.8 - 6 cm),
    // deeper with each blow after along the same line; never through him
    private static float GashDeep(OpenWound o, (Vector3 A, Vector3 B, float Deep, int Hits) c)
    {
        bool trunk = Trunkish(o.Zone.Region), axe = o.Kind == 2;
        // (88: each blow after along it 1.7 cm (axe) / 0.9 cm deeper, was 1.2 / 0.5: owner couldn't see it go deeper)
        float d = (c.Deep > 0f ? c.Deep : axe ? 0.02f : 0.008f) + (axe ? 0.019f : 0.012f) * (c.Hits - 1);
        float most = trunk ? axe ? 0.095f : 0.070f : o.Rc * (axe ? 0.85f : 0.70f);
        return Math.Clamp(d, 0.003f, Math.Max(0.008f, most));
    }
    // .. and how far it gapes (half, m)
    private static float GashGape(bool axe, float deep) => axe ? 0.0055f + 0.165f * deep : 0.0030f + 0.125f * deep;

    // where the game's dent is held flat: along the lines, as wide as they gape and a little more (FlowCore.Open.Dent.cs)
    private void GashDiscs(OpenWound o)
    {
        discs.Clear();
        bool axe = o.Kind == 2;
        float widest = 0f;
        foreach (var s in o.Strokes)
        {
            float g = StrokeGape(o, s);
            for (int i = 0; i < s.P.Count; i++)
            {
                Where(o, s.P[i], o.Th0, o.Y0, o.Rc, out float bu, out float bv);
                if (i == 0) { discs.Add((bu, bv, g + 0.004f)); continue; }
                Where(o, s.P[i - 1], o.Th0, o.Y0, o.Rc, out float au, out float av);
                float len = MathF.Sqrt((bu - au) * (bu - au) + (bv - av) * (bv - av));
                int n = Math.Max(1, (int)MathF.Ceiling(len / 0.007f));
                for (int k = 1; k <= n; k++) { float t = k / (float)n; discs.Add((au + (bu - au) * t, av + (bv - av) * t, g + 0.004f)); }
            }
            widest = Math.Max(widest, g);
        }
        if (o.Cuts.Count > 0)
        {
            var c0 = o.Cuts[0];
            Where(o, (c0.A + c0.B) * 0.5f, o.Th0, o.Y0, o.Rc, out float mu, out float mv);
            CutSize(o, 0, out _, out float g0);
            discs.Add((mu, mv, g0 + 0.004f));
        }
        for (int ci = 0; ci < o.Cuts.Count; ci++)
        {
            var c = o.Cuts[ci];
            Where(o, c.A, o.Th0, o.Y0, o.Rc, out float au, out float av);
            Where(o, c.B, o.Th0, o.Y0, o.Rc, out float bu, out float bv);
            CutSize(o, ci, out _, out float g);
            float len = MathF.Sqrt((bu - au) * (bu - au) + (bv - av) * (bv - av));
            int n = Math.Max(1, (int)MathF.Ceiling(len / 0.006f));
            for (int k = 0; k <= n; k++) { float t = k / (float)n; discs.Add((au + (bu - au) * t, av + (bv - av) * t, g + 0.004f)); }
            widest = Math.Max(widest, g);
        }
        o.Want = widest;
    }

    // the lines on the lattice it is made on
    private void GashShape(OpenWound o)
    {
        var f = o.Shape;
        f.Gash = true;
        f.GashAxe = o.Kind == 2;
        f.Cuts.Clear();
        f.CutHits.Clear();
        for (int ci = 0; ci < o.Cuts.Count; ci++)
        {
            var c = o.Cuts[ci];
            Where(o, c.A, o.Th0, o.Y0, o.Rc, out float au, out float av);
            Where(o, c.B, o.Th0, o.Y0, o.Rc, out float bu, out float bv);
            CutSize(o, ci, out float d, out float gp);
            f.Cuts.Add((au, av, bu, bv, d, gp));
            f.CutHits.Add(c.Hits);
        }
        f.Pins.Clear();
        foreach (var p in o.Pins) { Where(o, p, o.Th0, o.Y0, o.Rc, out float pu, out float pv); f.Pins.Add((pu, pv)); }
        f.Paths.Clear();
        foreach (var s in o.Strokes)
        {
            if (s.P.Count < 2) continue;
            var u = new float[s.P.Count]; var v = new float[s.P.Count];
            for (int i = 0; i < u.Length; i++) Where(o, s.P[i], o.Th0, o.Y0, o.Rc, out u[i], out v[i]);
            float d = StrokeDeep(o, s);
            f.Paths.Add((u, v, d, StrokeGape(o, s), s.Look));
        }
    }

    // a gash and a hole meet: the hole keeps its looks (the gash's lines widen it); two gashes: one, with the lines of both
    private static bool TakeInGash(OpenWound keep, OpenWound go)
    {
        if (!keep.Gash || !go.Gash) return false;
        foreach (var c in go.Cuts) AddCut(keep, c.A, c.B, c.Deep, false, c.Hits);
        foreach (var s in go.Strokes) if (!keep.Strokes.Contains(s)) keep.Strokes.Add(s);
        keep.Pins.AddRange(go.Pins);
        if (go.ChopAt > keep.ChopAt) { keep.ChopAt = go.ChopAt; keep.ChopCut = -1; }
        return true;
    }

    private string GashStatus()
    {
        string s = $"{SlitStatus()}; gashes cut {gashesSinceLog} (blade hooks {BladeHooks} of 2, blows {gashCutsSinceLog}, the same swing going on {gashSwingsSinceLog}, on heads {gashHeadsSinceLog}, longest {gashLongest * 100f:0} cm, the game's cuts under them held flat {gashCapsHeldSinceLog}x, blade cuts with no line {gashLinesBadSinceLog}, melee wounds that weren't cuts {meleeNotCutSinceLog}, stabs cut deep {stabsSinceLog})";
        s += $", pieces hacked out {hackedSinceLog}, split by blunt blows {bluntSplitsSL}, bones broken through by them {bluntBonesSL}, bruises {bruisesSL}";
        hackedSinceLog = bluntSplitsSL = bluntBonesSL = bruisesSL = 0;
        stabsSinceLog = 0;
        gashesSinceLog =gashCutsSinceLog = gashLinesBadSinceLog = meleeNotCutSinceLog = gashCapsHeldSinceLog = gashSwingsSinceLog = gashHeadsSinceLog = 0;
        s += $", blade cuts thrown no bits ({bladeCcSinceLog:0} cc), swings measured {swingsMeasuredSinceLog} (hardest {swingStrengthMost * 100f:0}% of a full chop)";
        s += seamMat != null ? $", sheets of skin going on into his without a line {seamSheetsMade}" : ", NO seam shader (sheets of skin end in a line)";
        s += ", " + GunOverStatus();
        swingsMeasuredSinceLog = seamSheetsMade = 0;
        swingStrengthMost = 0f;
        gashLongest = 0f;
        bladeCcSinceLog = 0f;
        return s;
    }
}
