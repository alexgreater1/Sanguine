using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (169) Gore of ours for what other mods do to him: CARL Stomp's boots, CARL Torment's machines, CARL Liquids' acid, ice and swelling (owner:
/// "Yes, you can fix the other ones to work with our gore"). They ask through SanguineApi (by reflection), each time instead of making the game's own
/// wound; false = nothing of ours there, theirs is to be made. The injuries themselves (bones, bleeding, organs, death) stay theirs.
/// </summary>
internal sealed partial class FlowCore
{
    internal static string TearBy;                           // who has a part off just now (null: CARL Strength)
    internal static bool TearPlain;                          // .. it melted or shattered: no sleeve of skin, no strings
    private readonly Dictionary<IntPtr, float> othersBlade = new();
    private readonly Dictionary<string, int> othersMade = new();
    private readonly Dictionary<IntPtr, List<FlayLane>> flayed = new();
    private int othersErrors, othersLogs, othersNoSL;
    private string othersNo = "";
    private sealed class FlayLane { public int Part, Lane; public OpenWound O; public PeelStrip S; public Vector3 World; }

    private bool MachineBladeNow(RagdollBody b, float now) => othersBlade.Count > 0 && b != null && othersBlade.TryGetValue(b.Pointer, out float at) && now - at < 1.2f && now >= at;

    internal bool OtherBlade(RagdollBody b)
    {
        if (b == null || b.WasCollected || b.Pointer == OwnBody()) return false;
        if (othersBlade.Count > 60) othersBlade.Clear();
        if (!othersBlade.TryGetValue(b.Pointer, out float at) || Time.time - at > 5f) OthersDid("blade", true, b, b.Chest, "a machine's blade");
        othersBlade[b.Pointer] = Time.time;
        return true;
    }

    private bool OthersOk(RagdollBody b, HitZone z, UnityEngine.Vector3 at)
    {
        if (b == null || b.WasCollected || z == null || z.WasCollected || z.Body == null || !IsFiniteV(at) || b.Pointer == OwnBody()) return false;
        NoteBodyWounded(b.Pointer);
        return !TornOffNow(b.Id, z);
    }
    private bool OthersDid(string what, bool ok, RagdollBody b, HitZone z, string why, string more = "")
    {
        if (ok) othersMade[what] = othersMade.TryGetValue(what, out int n) ? n + 1 : 1;
        else { othersNoSL++; othersNo = $"{what} on {(z != null ? z.name : "nothing")}"; }
        if (Settings.DebugLog.Value && othersLogs < 80) { othersLogs++; Plugin.L.LogInfo($"Sanguine: another mod's {what} ({why}) on body {(b != null ? b.Id : -1)}'s {(z != null ? z.name : "?")}: {(ok ? "ours" : "left to it")}{more}"); }
        return ok;
    }
    // one of its calls: never an error of ours in another mod's frame
    internal static bool Other(string what, Func<FlowCore, bool> f)
    {
        var s = self;
        if (s == null || !Settings.GoreOn) return false;       // (183: gore off: the other mod's own, as without Sanguine)
        try { return f(s); }
        catch (Exception e) { if (s.othersErrors++ < 4) Plugin.L.LogWarning($"Sanguine: another mod's {what}: {(s.othersErrors == 1 ? e.ToString() : e.Message)}"); return false; }
    }

    // ---- blunt: dented, caved in, given way, as by a hammer
    internal bool OtherBlow(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, float j, string why)
    {
        if (!OthersOk(b, z, at)) return OthersDid("blow", false, b, z, why);
        bool ok = false;
        if (z.Region == BodyRegion.Head)
        {
            ok = HeadsK > 0f && CaveK > 0f && !headsBroken && b.Injuries != null && skullHits.Count < 32 && j > 0f;
            if (ok) skullHits.Add(new SkullHit { Inj = b.Injuries.Pointer, J = j, Brought = j, Site = at, Other = true });
        }
        else if (z.Region != BodyRegion.Hand && z.Region != BodyRegion.Foot)
        {
            ok = CrushK > 0f && !crushBroken && j >= 45f && bodyBlows.Count < 32;
            if (ok) { bodyBlows.Add(new BodyBlow { Zone = z.Pointer, At = at, In = into, J = j, Edge = 0.02f, Wide = 0.06f, Other = true }); BodyBlowAt = Time.time; }
        }
        return OthersDid("blow", ok, b, z, why, $" ({j:0} J)");
    }

    // ---- his head between something and the floor: squashed flat
    internal bool OtherFlat(RagdollBody b, UnityEngine.Vector3 from, string why)
    {
        var head = b != null && !b.WasCollected ? b.Head : null;
        if (head == null || !OthersOk(b, head, head.transform.position) || HeadsK <= 0f || headsBroken || spinesBroken) return OthersDid("head crushed flat", false, b, head, why);
        int id = b.Id;
        float now = Time.time;
        var h = HeadOf(id);
        if (h.Off) return true;
        foreach (var q in headJobs) if (q.Id == id) return true;
        HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out _);
        Vector3 f = Unit((Vector3)from), side = Cross(f, up);
        if (side.sqrMagnitude < 1e-4f) side = Cross(f, RandomDir());
        BreakHead(b, id, HeadBreak.Burst, hc, f, Unit(side), 1.2f, why, now, null, true, false, true);
        return OthersDid("head crushed flat", true, b, head, why);
    }

    // ---- his jaw torn loose
    internal bool OtherJaw(RagdollBody b, UnityEngine.Vector3 at, UnityEngine.Vector3 way, string why)
    {
        var head = b != null && !b.WasCollected ? b.Head : null;
        bool ok = OthersOk(b, head, at) && JawK > 0f && TearJaw(b, b.Id, at, way, why, false, Time.time);
        return OthersDid("jaw torn loose", ok, b, head, why);
    }

    private OpenWound OthersWound(RagdollBody b, HitZone z, Vector3 rest, bool small, string why, float near)
    {
        int id = b.Id, chain = HumanoidTissue.ChainOf(z);
        bool head = z.Region == BodyRegion.Head;
        OpenWound o = null;
        float best = near;
        foreach (var q in opens)
        {
            if (q.Id != id || q.Body != b.Pointer || q.Chain != chain || q.Into != null || q.Gash || q.Pulled || q.Kind is 6 or 7 || q.HeadHole != head) continue;
            float d = q.Rim != null && Covers(q, rest, 0.004f) ? 0f : (q.Rest - rest).magnitude;
            if (d < best) { best = d; o = q; }
        }
        if (o != null) return o;
        opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = z.Index, Chain = chain, Zone = z, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Bullet = small && !head, HeadHole = head, Why = why, Wide = small ? 0.012f : 0.04f });
        return o;
    }
    // the place on his skin, and whether a hole of ours may be there at all
    private bool OthersPlace(RagdollBody b, HitZone z, Vector3 at, Vector3 into, out Vector3 rest)
    {
        rest = default;
        var r = z.Region;
        if (opensBroken || pitMat == null || (!Trunkish(r) && r is not (BodyRegion.Head or BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin))) return false;
        var t = HumanoidTissue.For(b);
        return t != null && SkinNear(t, z, at, Unit(into), out rest) && (r != BodyRegion.Head || (HeadHolesOn && HeadHoleMay(b, b.Id, rest)));
    }
    private void OthersOpen(OpenWound o, Vector3 rest, float total, float cc, float now)
    {
        o.Total += total;
        o.Cc += cc;
        o.Places.Add((rest, cc));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Score = Math.Max(o.Score, 1f);
        o.Hits++; o.LastAt = now; o.Hold = true; o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
    }

    // ---- something thin through his skin (total: a pistol's round 0.4, a rifle's 1)
    internal bool OtherHole(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, float total, string why)
    {
        if (!OthersOk(b, z, at) || !BodyHolesOn || !OthersPlace(b, z, at, into, out Vector3 rest)) return OthersDid("puncture", false, b, z, why);
        float now = Time.time;
        var o = OthersWound(b, z, rest, true, why, 0.018f);
        if (o.Kind < 0) { o.Kind = 3; o.Hard = 0.9f; o.Share = 0.2f; }
        OthersOpen(o, rest, total, 12f, now);
        HeadBlood(at, Unit((Vector3)into * -1f), 0.5f, 4, now);
        return OthersDid("puncture", true, b, z, why);
    }
    // ---- torn open (total: a shotgun's blast close by ~6)
    internal bool OtherTear(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, float total, string why)
    {
        if (!OthersOk(b, z, at) || OpenK <= 0f || !OthersPlace(b, z, at, into, out Vector3 rest)) return OthersDid("tear", false, b, z, why);
        float now = Time.time;
        var o = OthersWound(b, z, rest, false, why, 0.06f);
        o.Bullet = false;
        if (o.Kind < 0) { o.Kind = 1; o.Hard = 1f; o.Why = why; }
        OthersOpen(o, rest, total, 40f, now);
        HeadBlood(at, Unit((Vector3)into * -1f), 0.8f, 8, now);
        return OthersDid("tear", true, b, z, why);
    }
    // ---- (170) torn open by CARL Strength's hands: its row of holes (n of them 4 cm apart along `along`) as one hole of ours, torn that way
    internal static bool StrengthWound(RagdollBody b, HitZone z, Vector3 at, Vector3 outw, Vector3 along, int n, float radius, float depth) => Other("tear", f =>
    {
        if (z == null || z.WasCollected || !Trunkish(z.Region) && z.Region is not (BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin)) return false;
        var into = Unit(outw * -1f);
        if (!f.OthersOk(b, z, at) || OpenK <= 0f || !f.OthersPlace(b, z, at, into, out Vector3 rest)) return f.OthersDid("tear", false, b, z, "bare hands");
        float now = Time.time;
        var o = f.OthersWound(b, z, rest, false, "bare hands", 0.08f);
        o.Bullet = false;
        if (o.Kind < 0) { o.Kind = 1; o.Hard = 1f; o.Why = "bare hands"; }
        var t = HumanoidTissue.For(b);
        var way = Unit(along - outw * Dot(along, outw));
        float each = 1.35f * Math.Clamp(radius / 0.033f, 0.6f, 1.6f) * Math.Clamp(depth / 0.08f, 0.7f, 1.4f);
        int laid = 0;
        for (int i = 0; i < Math.Clamp(n, 1, 6); i++)
        {
            var p = at + way * ((i - (n - 1) * 0.5f) * 0.035f) + f.RandomDir() * 0.006f;
            if (!f.SkinNear(t, z, p, into, out Vector3 r1)) continue;
            f.OthersOpen(o, r1, each, 30f, now);
            laid++;
        }
        if (laid == 0) f.OthersOpen(o, rest, each * n, 40f, now);
        f.BodyBlowNow(now);
        f.HeadBlood(at, outw, 0.9f, 10, now);
        return f.OthersDid("tear", true, b, z, "bare hands", $" ({n} of its holes as one, {o.Total:0.0} in all)");
    });
    private void BodyBlowNow(float now) => BodyBlowAt = now;

    // ---- cut along a line (len, deep: m)
    internal bool OtherCut(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, UnityEngine.Vector3 along, float len, float deep, string why)
    {
        bool ok = OthersOk(b, z, at) && SiteGash(b, z, at, Unit((Vector3)into), Unit((Vector3)along), len, deep, why, Time.time);
        return OthersDid("cut", ok, b, z, why);
    }
    // ---- eaten into him by acid: one hole, as wide (its radius) and as deep as it is by now
    internal bool OtherEaten(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, float wide, float deep, string why)
    {
        if (!OthersOk(b, z, at) || OpenK <= 0f || !OthersPlace(b, z, at, into, out Vector3 rest)) return OthersDid("acid", false, b, z, why);
        float now = Time.time;
        var o = OthersWound(b, z, rest, wide < 0.026f, why, Math.Max(0.03f, wide * 1.2f));
        // (into a hole that was there: that one grows)
        bool own = o.Kind < 0 || o.Eaten;
        if (o.Kind < 0) { o.Kind = 1; o.Hard = 0.85f; o.Eaten = true; o.Surgical = true; }
        if (own)
        {
            // (only as it has really grown: it is asked five times a second)
            bool more = wide > o.SetWide + 0.0015f || deep > o.SetDeep + 0.004f;
            if (wide >= 0.026f) o.Bullet = false;
            if (!more && o.Rim != null) return true;
            o.SetWide = Math.Max(o.SetWide, wide); o.SetDeep = Math.Max(o.SetDeep, deep);
            o.Places.Clear(); o.Total = 0f;
            OthersOpen(o, o.Hits == 0 ? rest : o.Rest, 0.4f + deep * 60f, 12f, now);
        }
        else OthersOpen(o, rest, 0.6f, 12f, now);
        return OthersDid("acid", true, b, z, why, $" ({wide * 200f:0.0} cm wide, {deep * 100f:0.0} deep)");
    }

    // ---- his skin taken off strip by strip (CARL Torment's skinning rack): the blade is at `at` in that lane now, going `down`
    internal bool OtherFlay(RagdollBody b, HitZone z, UnityEngine.Vector3 at, UnityEngine.Vector3 into, UnityEngine.Vector3 down, int lane, float half, string why)
    {
        if (!OthersOk(b, z, at) || !PeelOn || OpenK <= 0f || opensBroken || pitMat == null) return OthersDid("skin off", false, b, z, why);
        var r = z.Region;
        if (r is BodyRegion.Head or BodyRegion.Hand or BodyRegion.Foot) return OthersDid("skin off", false, b, z, why);
        var t = HumanoidTissue.For(b);
        if (t == null || !SkinNear(t, z, at, Unit((Vector3)into), out Vector3 rest)) return OthersDid("skin off", false, b, z, why, " (no skin of his found there)");
        float now = Time.time;
        if (!flayed.TryGetValue(b.Pointer, out var lanes)) { if (flayed.Count > 40) flayed.Clear(); flayed[b.Pointer] = lanes = new(); }
        lanes.RemoveAll(q => q.O.Id != b.Id || !opens.Contains(q.O));
        var l = lanes.Find(q => q.Part == z.Index && q.Lane == lane && ((Vector3)at - q.World).magnitude < 0.12f);
        if (l == null)
        {
            OpenWound o = null;
            foreach (var q in lanes) if (q.Part == z.Index) o = q.O;
            if (o == null)
            {
                opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Chain = HumanoidTissue.ChainOf(z), Zone = z, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Kind = 8, Surgical = true, Wide = 0.04f, Why = why, Hard = 0.8f, Share = 0.4f, Flayed = true });
                OthersDid("skin off", true, b, z, why);
            }
            lanes.Add(l = new FlayLane { Part = z.Index, Lane = lane, O = o, S = new PeelStrip { Half = half, Seed = 0.05f + 0.9f * Rand() } });
            o.Peels.Add(l.S);
        }
        l.World = at;
        var w = l.S.Way;
        if (w.Count > 0 && (rest - w[^1]).magnitude is < 0.006f or > 0.12f) return true;
        if (w.Count > 0) l.S.Free += (rest - w[^1]).magnitude;
        w.Add(rest);
        l.S.Dir = Unit((Vector3)down);
        if (w.Count < 2) return true;
        var to = l.O;
        to.Places.Clear(); to.Places.Add((rest, 20f));
        to.Cc = 40f; to.Total = 4f; to.Score = 2f; to.Hits++; to.LastAt = now; to.Hold = true; to.Looks = 0;
        // (all of a band's lanes in one go)
        to.DueAt = Math.Min(to.DueAt, Math.Max(now + 0.05f, to.MadeAt + 0.25f));
        return true;
    }

    // ---- a limb eaten through just there
    internal bool OtherOff(RagdollBody b, HitZone z, UnityEngine.Vector3 at, string why)
    {
        var t = b != null && !b.WasCollected ? HumanoidTissue.For(b) : null;
        if (t == null || !OthersOk(b, z, at) || limbsBroken || LimbsK <= 0f || z.Region is not (BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin)) return OthersDid("limb off", false, b, z, why);
        Vector3 rest = t.RestPoint(z, at);
        if (!IsFiniteV(rest)) return OthersDid("limb off", false, b, z, why);
        limbJobs.Add(new LimbJob { B = b, Zone = z, Id = b.Id, RestY = rest.y, Way = Unit(Vector3.up * -1f + RandomDir() * 0.3f), Hard = 0.5f, Hang = false, Burst = false, Why = why });
        if (!tornStates.TryGetValue((b.Id, z.Index), out var ts)) tornStates[(b.Id, z.Index)] = ts = new TornState();
        ts.Done = 2;
        return OthersDid("limb off", true, b, z, why);
    }

    // ---- eaten or burst through at the waist
    internal bool OtherInTwo(RagdollBody b, string why)
    {
        var z = b != null && !b.WasCollected ? PelvisZoneOf(b) : null;
        if (z == null || !OthersOk(b, z, z.Body.worldCenterOfMass) || !RipsOn || b.Chest?.Body == null) return OthersDid("in two", false, b, z, why);
        if (ripInTwo.Contains((b.Pointer, b.Id))) return true;
        bool ok = RipInTwo(new Ripping { B = b, Body = b.Pointer, Id = b.Id, Kind = 2, Zone = z, Pulled = b.Chest, Why = why, By = why }, Time.time);
        return OthersDid("in two", ok, b, z, why);
    }

    // ---- parts of his gone: burst, shattered (their skin and what of ours was on them with them). Where one was cut from the rest of him just
    // now, that cut left a piece of the same part on either side of it: the one on their side goes, the stump with our torn end on it stays
    internal bool OtherGone(RagdollBody b, List<HitZone> parts, string why)
    {
        if (b == null || b.WasCollected || parts == null || parts.Count == 0) return false;
        float now = Time.time;
        var going = new HashSet<IntPtr>();
        foreach (var z in parts) if (z != null && !z.WasCollected && z.Body != null) going.Add(z.Body.Pointer);
        if (going.Count == 0) return false;
        var away = new List<Rigidbody>();
        var stays = new HashSet<IntPtr>();
        void Side(HitZone z, Vector3 p, Vector3 n)
        {
            bool parentGoes = false;
            try { var j = z.Joint; parentGoes = j != null && !j.WasCollected && j.connectedBody != null && going.Contains(j.connectedBody.Pointer); } catch { }
            void Of(Rigidbody rb)
            {
                if (rb == null || rb.WasCollected) return;
                bool below = Dot((Vector3)rb.worldCenterOfMass - p, n) > 0f;
                if (below != parentGoes) away.Add(rb); else stays.Add(rb.Pointer);
            }
            Of(z.Body);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Of(q.Body);
        }
        foreach (var t in limbTears)
            if (t.Id == b.Id && t.B != null && t.B.Pointer == b.Pointer && now - t.Born < 0.1f && t.Zone != null && t.Seg != null && !t.Seg.WasCollected && !Trunkish(t.Zone.Region) && t.Zone.Region != BodyRegion.Head)
                Side(t.Zone, t.Seg.transform.TransformPoint(t.P), Unit((Vector3)t.Seg.transform.TransformDirection(t.N)));
        foreach (var z in parts)
        {
            if (z == null || z.WasCollected || z.Body == null) continue;
            if (!stays.Contains(z.Body.Pointer)) away.Add(z.Body);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null && !stays.Contains(q.Body.Pointer)) away.Add(q.Body);
        }
        var gone = new HashSet<IntPtr>();
        foreach (var rb in away) if (rb != null && !rb.WasCollected) gone.Add(rb.Pointer);
        int n = 0;
        foreach (var rb in away)
        {
            if (rb == null || rb.WasCollected || IsAway(rb.transform)) continue;
            // (carried along inside the nearest of him that is left; nothing left: into the ground where he was)
            Transform to = null;
            float near = 9f;
            Vector3 c = rb.worldCenterOfMass;
            var all = b.Parts;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var q = all[i];
                if (q == null || q.WasCollected || q.Body == null || gone.Contains(q.Body.Pointer) || IsAway(q.Body.transform)) continue;
                float d = ((Vector3)q.Body.worldCenterOfMass - c).magnitude;
                if (d < near) { near = d; to = q.Body.transform; }
            }
            if (to != null) PutPieceAway(rb, to, default, b);
            else PutPieceAway(rb, b.transform, b.transform.InverseTransformPoint(c - Vector3.up * 1.5f), b);
            n++;
        }
        return OthersDid("parts burst", n > 0, b, parts[0], why, $" ({parts.Count} parts, {n} pieces put away, {stays.Count} stumps left)");
    }
    private void ForgetOthers(IntPtr body) { othersBlade.Remove(body); flayed.Remove(body); }

    private string OthersStatus()
    {
        string s = "";
        foreach (var kv in othersMade) s += $"{(s == "" ? "" : ", ")}{kv.Key} {kv.Value}";
        s = $"for other mods: {(s == "" ? "nothing asked" : s)}{(othersNoSL > 0 ? $", left to them {othersNoSL} (last: {othersNo})" : "")}";
        othersMade.Clear(); othersNoSL = 0;
        return s;
    }
}
