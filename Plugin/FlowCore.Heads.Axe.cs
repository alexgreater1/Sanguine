using System;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (176) An axe (a machete and a longsword a good deal slower, other blades hardly) on his head, blow after blow. Owner: "axe/strong weapons like that wounds
/// to the head ... could do a lot more damage than it currently does and basically smash his head open with enough strikes (though not identical to the
/// headshot smashing)". The first blow cuts to the bone (its gash, FlowCore.Open.Gash.cs) and chips it. From the second on the skull is hacked open there: a jagged
/// hole of its own with his brain in it, bigger with every blow, pieces of skull and scalp chopped out of it. About the fourth cleaves his head: in two along
/// the blade, half of it falling open, or that side of it comes off along the blade. What stands is hacked down farther by those after that.
/// </summary>
internal sealed partial class FlowCore
{
    private int axeHeadBlowsSL, axeHeadHolesSL, axeCleavedSL, axeSmashedSL, axeBitesSL, axeLogs;
    private const int AxeBites = 4;                          // (177) how often what stands of it is broken off farther, before the rest goes down to his jaw
    private readonly System.Collections.Generic.Dictionary<int, (IntPtr Body, float Hurt, int N, float At, int Mode, int Bites, OpenWound On)> axeHeads = new();

    // how much a blow of the blade in hand does to a skull (an axe 1), and what it is
    private float SkullChops(out string name)
    {
        name = "a blade";
        try
        {
            var p = MeleeInHand();
            if (p == null) return 0f;
            name = p.Name;
            var m = p.Model;
            return m == WeaponModel.Axe ? 1f : m == WeaponModel.Machete ? 0.55f : m == WeaponModel.Longsword ? 0.6f : m == WeaponModel.Katana ? 0.35f : m == WeaponModel.Knife ? 0.10f : m == WeaponModel.Chainsaw ? 0f : 0.35f;
        }
        catch { return 0f; }
    }

    // (from HeadBlows) site: where it met him, way: into his head
    private void AxeOnHead(RagdollBody b, int id, HitZone head, HeadState h, Vector3 hc, Vector3 up, Vector3 fwd, Vector3 site, Vector3 way, float J, float now)
    {
        float chops = SkullChops(out string name), k = HeadsK;
        if (chops <= 0f || k <= 0f || J < 18f || h.Off || h.SpineOff || now - h.BrokeAt < 0.3f && now >= h.BrokeAt) return;
        axeHeads.TryGetValue(id, out var a);
        if (a.Body != b.Pointer) a = (b.Pointer, 0f, 0, -9f, 0, 0, null);
        if (now - a.At < 0.28f && now >= a.At) return;       // (one swing may be told more than once)
        a.At = now; a.N++;
        float add = chops * (0.20f + Math.Clamp(J / 620f, 0.02f, 0.24f)) * k * (0.9f + 0.2f * Rand());
        a.Hurt += add;
        axeHeadBlowsSL++;
        if (axeHeads.Count > 200) axeHeads.Clear();
        float hard = Math.Clamp(0.45f + J / 300f, 0.5f, 1.4f) * (0.5f + 0.5f * chops);
        var outw = way * -1f;
        var side = swingDir.sqrMagnitude > 0.5f ? Unit(outw + swingDir * 0.8f) : outw;
        // chips of skull, blood with the swing; from the second blow on bits of what is under it
        HeadBlood(site, side, 0.55f, (int)((14f + 26f * Math.Min(1f, a.Hurt)) * hard), now);
        GoreSound(GoreMix.Kind.Crunch, site, Math.Clamp(0.45f + 0.35f * hard, 0.4f, 1f), 0.92f);
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f), many = Settings.Gore(Settings.FleshChunks) > 0f ? Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)) : 0f;
        int bits = (int)((2f + 9f * Math.Min(1f, a.Hurt) * chops) * many);
        for (int i = 0; i < bits; i++)
        {
            float f = Rand();
            var v = (side * (0.6f + 1.3f * Rand()) + RandomDir() * 0.6f + Vector3.up * (0.2f + 0.5f * Rand())) * ((0.6f + 0.5f * hard) * far);
            var c = Throw(site + RandomDir() * 0.015f, v, 0.005f + 0.013f * Rand() * Rand(), f < 0.42f ? (byte)2 : f < 0.42f + 0.38f * Math.Min(1f, a.Hurt) ? (byte)1 : (byte)0, b.Pointer, id, now);
            if (c != null && i < 2 && a.Hurt > 0.4f && Rand() < 0.5f) TetherChunk(head.transform, site, c, now);
        }
        string did;
        // (177, owner: "kind of a mix": one head is split by blow after blow into the same cleft, till it falls open in two halves; another is
        // smashed off bit by bit, lower and more ruined with each, till little of it is left)
        if (a.Mode == 0) a.Mode = Settings.Gore(Settings.HeadsSplitInTwo) && chops > 0.3f && Rand() < 0.5f ? 1 : 2;
        if (h.Hinged && h.Done <= (int)HeadBreak.Blown)
        {
            if (a.Hurt >= 0.8f)
            {
                a.Hurt = 0.3f;
                var sn = Unit(outw + up * 0.35f + RandomDir() * 0.12f);
                BreakHead(b, id, HeadBreak.Burst, hc + sn * 0.012f, sn, Unit(side + up * 0.4f), 0.75f * hard, name, now, breaks: AxeBites);
                did = "the half that stood hacked down";
            }
            else did = "it hangs open, it holds a while yet";
        }
        else if (h.Done > 0)
        {
            // what stands of it: every blow takes some more of it off
            if (a.Hurt >= 0.55f || a.Bites >= AxeBites)
            {
                a.Hurt = 0.35f;
                a.Bites++;
                var sn = Unit(outw * (0.9f - 0.12f * a.Bites) + up * (0.45f + 0.16f * a.Bites) + RandomDir() * 0.16f);
                BreakHead(b, id, HeadBreak.Burst, hc + sn * (0.032f - 0.019f * Math.Min(a.Bites, 5)), sn, Unit(side + up * 0.4f), 0.7f * hard, name, now, breaks: AxeBites);
                axeBitesSL++;
                did = $"broken off farther, the {a.Bites}. piece of it";
            }
            else did = "it holds a while yet";
        }
        else if (a.Mode == 1 && a.Hurt >= 1f && a.N >= 3)
        {
            a.Hurt = 0.3f;
            axeCleavedSL++;
            // the blade's plane: along the cleft and into his head
            var along = CleftWorld(b, id, out var mid) is { } cw ? cw : CutAlong(b, id, site, up);
            if (mid.sqrMagnitude > 0f) site = mid;
            var n = Cross(along, way);
            n = n.sqrMagnitude > 1e-4f ? Unit(n) : up;
            if (Dot(n, up) < 0f) n = n * -1f;                // (the half with the crown goes)
            BreakHead(b, id, HeadBreak.Blown, hc + n * Math.Clamp(Dot(site - hc, n), -0.015f, 0.030f), Unit(n + RandomDir() * 0.04f), Unit(n + up * 0.3f), hard, name + "; cleft along the blade", now, null, false, true);
            did = "CLEFT IN TWO along the blade";
        }
        else if (a.Mode == 2 && a.Hurt >= 0.62f && a.N >= 2)
        {
            a.Hurt = 0.35f;
            a.Bites = 1;
            axeSmashedSL++;
            // a piece of it off where he was hit: the crown on that side, no more yet
            var sn = Unit(outw * 0.8f + up * 0.5f + RandomDir() * 0.14f);
            BreakHead(b, id, HeadBreak.Blown, hc + sn * 0.032f, sn, Unit(side + up * 0.5f), 0.7f * hard, name, now);
            did = "SMASHED OPEN: a piece of it off where it was hit";
        }
        else if (a.Mode == 1)
        {
            did = $"into the cleft: {Math.Min(a.Hurt, 1f) * 100f:0}% of the way through";
            if (a.On != null && opens.Contains(a.On) && a.On.Rim != null) { a.On.LastAt = now; a.On.DueAt = Math.Min(a.On.DueAt, now); a.On.Hold = true; }
            if (a.N > 1)
            {
                GoreSoundLater(0.05f, GoreMix.Kind.Cave, site, 0.7f, 1.05f);
                HangFlesh(head.transform, site, outw, 2, 0.02f, now);
            }
        }
        else if (a.Hurt >= 0.36f && HeadHolesOn && !h.Jaw && HackedHole(b, id, head, h, site, way, a.Hurt, now)) did = "his skull hacked open there";
        else did = "to the bone";
        axeHeads[id] = a;
        if (Settings.DebugLog.Value && axeLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: body {id}'s head chopped at with {name} ({J:0} J, blow {a.N}, {(site - hc).magnitude * 100f:0} cm from its middle): {(a.Mode == 1 ? "split" : "smashed")}, {a.Hurt * 100f:0}% -> {did}");
    }

    // the way the blade lay across his head: its newest cut there, else level round it
    private Vector3 CutAlong(RagdollBody b, int id, Vector3 site, Vector3 up)
    {
        float best = -1f; Vector3 way = default;
        foreach (var o in opens)
        {
            if (!o.Gash || o.Id != id || o.Body != b.Pointer || o.Zone == null || o.Zone.WasCollected || o.Zone.Region != BodyRegion.Head || o.LastAt <= best) continue;
            int i = o.ChopCut >= 0 && o.ChopCut < o.Cuts.Count ? o.ChopCut : o.Cuts.Count - 1;
            if (i < 0) continue;
            Vector3 p = HumanoidTissue.FromRest60(o.Zone, o.Cuts[i].A), q = HumanoidTissue.FromRest60(o.Zone, o.Cuts[i].B), d = q - p;
            if (!IsFiniteV(d) || d.magnitude < 0.01f) continue;
            best = o.LastAt; way = Unit(d);
        }
        if (best < 0f) way = Unit(Cross(up, RandomDir()) + up * 0.2f);
        return way;
    }

    // ================================================================ (177) the cleft: one line in his skull every blow goes into, wider and deeper each time

    // his head's cleft, if a blow there (rest space) goes into it
    private OpenWound CleftAt(RagdollBody b, int id, Vector3 rest)
    {
        if (!axeHeads.TryGetValue(id, out var a) || a.Body != b.Pointer || a.Mode != 1 || a.On == null || a.On.Cuts.Count == 0 || a.On.Kind != 2 || !opens.Contains(a.On)) return null;
        int i = CleftCut(a.On);
        return ToSegment(rest, a.On.Cuts[i].A, a.On.Cuts[i].B) < 0.075f ? a.On : null;
    }
    private static int CleftCut(OpenWound o)
    {
        int best = 0;
        for (int i = 1; i < o.Cuts.Count; i++) if (o.Cuts[i].Hits > o.Cuts[best].Hits) best = i;
        return best;
    }
    // how far open it is (0: no cleft)
    private float CleftK(OpenWound o) => o.Gash && o.Kind == 2 && axeHeads.TryGetValue(o.Id, out var a) && a.Body == o.Body && a.Mode == 1 && a.On == o ? Math.Clamp(a.Hurt, 0.1f, 1f) : 0f;

    // a blow's cut on his head, going into the cleft (or the first one: that is where it will be)
    private bool CleftFold(OpenWound o, Vector3 a0, Vector3 b0, float deep, float now)
    {
        if (o.Kind != 2 || o.Zone.Region != BodyRegion.Head || !axeHeads.TryGetValue(o.Id, out var a) || a.Body != o.Body || a.Mode != 1) return false;
        if (a.On == null || !opens.Contains(a.On)) { a.On = o; axeHeads[o.Id] = a; }
        if (a.On != o || o.Cuts.Count == 0) return false;
        int i = CleftCut(o);
        var c = o.Cuts[i];
        if (ToSegment((a0 + b0) * 0.5f, c.A, c.B) > 0.075f) return false;
        bool same = now - o.ChopAt < 0.45f && o.ChopCut == i;
        var d = c.B - c.A;
        float l = d.magnitude;
        if (l > 0.01f && !same)
        {
            // (a hand's breadth longer in all by the time it gives way)
            float more = Math.Min(0.013f, Math.Max(0f, 0.20f - l) * 0.5f);
            d = d / l;
            c.A -= d * more; c.B += d * more;
        }
        o.Cuts[i] = (c.A, c.B, Math.Max(c.Deep, deep), same ? c.Hits : c.Hits + 1);
        o.ChopCut = i;
        return true;
    }

    // how deep and how wide (half) one of its cuts is
    private void CutSize(OpenWound o, int i, out float deep, out float gape)
    {
        deep = GashDeep(o, o.Cuts[i]);
        gape = GashGape(o.Kind == 2, deep);
        float k = CleftK(o);
        if (k <= 0f || i != CleftCut(o)) return;
        deep = Math.Min(Math.Max(deep, 0.026f + 0.050f * k), o.Rc * 0.85f);
        gape = Math.Max(gape, 0.006f + 0.020f * MathF.Pow(k, 1.3f));
    }

    private Vector3? CleftWorld(RagdollBody b, int id, out Vector3 mid)
    {
        mid = default;
        if (!axeHeads.TryGetValue(id, out var a) || a.Body != b.Pointer || a.On == null || a.On.Cuts.Count == 0 || a.On.Zone == null || a.On.Zone.WasCollected) return null;
        var c = a.On.Cuts[CleftCut(a.On)];
        Vector3 p = HumanoidTissue.FromRest60(a.On.Zone, c.A), q = HumanoidTissue.FromRest60(a.On.Zone, c.B), d = q - p;
        if (!IsFiniteV(d) || d.magnitude < 0.01f) return null;
        mid = (p + q) * 0.5f;
        return Unit(d);
    }

    // a hole hacked in his skull, or the one there already made bigger
    private bool HackedHole(RagdollBody b, int id, HitZone head, HeadState h, Vector3 site, Vector3 way, float hurt, float now)
    {
        var t = HumanoidTissue.Of(b);
        if (t == null || opensBroken || pitMat == null || h.Done > 0) return false;
        if (!SkinNear(t, head, site, way, out var rest)) return false;
        if (UnderCave(h, rest)) return false;
        OpenWound o = null;
        foreach (var q in opens)
            if (q.Id == id && q.Body == b.Pointer && q.HeadHole && q.Kind != 7 && q.Into == null && ((q.Rest - rest).magnitude < 0.05f || (q.Rim != null && Covers(q, rest, 0.02f)))) { o = q; break; }
        bool made = o == null;
        if (made)
        {
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = head.Index, Chain = HumanoidTissue.ChainOf(head), Zone = head, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Kind = 2, HeadHole = true });
            axeHeadHolesSL++;
        }
        o.Places.Add((rest, 60f));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.SetWide = Math.Max(o.SetWide, Math.Clamp(0.017f + 0.036f * hurt, 0.026f, 0.054f));
        o.Wide = Math.Max(o.Wide, o.SetWide);
        o.Cc += 60f; o.Total += 1.6f; o.Score = 2f; o.Hits++; o.LastAt = now; o.Hold = true; o.Looks = 0;
        o.Why = "an axe"; o.Hard = 1f;
        o.DueAt = Math.Min(o.DueAt, now);
        GoreSoundLater(0.05f, GoreMix.Kind.Cave, site, 0.75f, 1.05f);
        HangFlesh(head.transform, site, way * -1f, 2, 0.02f, now);
        return true;
    }

    private string AxeStatus()
    {
        string s = $"axes and heavy blades on heads: blows {axeHeadBlowsSL}, skulls hacked open {axeHeadHolesSL}, heads cleft {axeCleavedSL}, smashed open {axeSmashedSL} (and farther {axeBitesSL}x)";
        axeHeadBlowsSL = axeHeadHolesSL = axeCleavedSL = axeSmashedSL = axeBitesSL = 0;
        return s;
    }
}