using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (168) Parts pulled off him (owner: "if you use ropes and a winch to rip them off, the gore is still the base games there, so we need our
/// own. It could rip in stages, and if his head comes off, you can see the spine"). Asked what it should look like, the owner picked all of:
/// his skin stretches and splits round the joint, muscle and tendons stretch and snap one by one, the bone pops out of its socket, his skin
/// comes off with the part like a sleeve; for ropes and winches, CARL Strength's yanks, him pulled in two, and the head always with its spine.
/// How it goes: Ripping.X runs from 0 to 1 as hard as he is pulled. The game loosens the joint itself (SeverBody.DrawApart: it really comes
/// apart and his skin stretches over it); ragged tears of ours (Stroke.Look 3) open round it, wider with each stage; at 0.8 the bone pops; at 1
/// the game's blade cuts it (CutLimb) and both ends are ours (TornLimb.Rip.cs). Then the last strings hold the two together for a moment
/// (RipHold: no force, only how fast they may part) and snap one after another.
/// Who pulls: the game's ropes, racks and falls (AskTear), its own part-way tears (DrawApart, hooked), CARL Strength (StrengthLink), the claw at
/// the operating table (RipPull).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Ripping
    {
        public RagdollBody B; public IntPtr Body; public int Id, Chain, Kind;      // Kind: 0 an arm or a leg, 1 his head at the neck, 2 his trunk at the waist
        public HitZone Zone;                                 // the part it is cut on (a limb), his head, his pelvis
        public HitZone Pulled;                               // what is being pulled off
        public SeverBody Sb; public SeverSite Site; public IntPtr SitePtr;
        public float Y;                                      // where round him (rest height)
        public float X, To, Rate = 1f;                       // how far it has come apart, how far it has been pulled, how fast it follows (a second)
        public bool Goes, Popped, Claw;                      // on to the end by itself; the bone is out; by the surgeon's claw
        public float Born, AskedAt, MadeAt, Load, Gap0 = -1f, Gap; public int Stage;
        public string Why = "", By = "";
        public readonly List<(OpenWound O, Stroke S, float Mid, float Half, float Off, float Seed)> Lines = new();
        public Vector3 Away;                                 // off his body (world), when last looked at
    }
    private sealed class RipHold
    {
        public Rigidbody A, B; public Vector3 La, Lb; public float Born, Most, Next, R; public int Id, Snaps; public string Name; public float Hard;
    }

    private readonly List<Ripping> rips = new();
    private readonly List<RipHold> ripHolds = new();
    internal static int RipCalling, StrengthDepth, DrawHooks, StrengthHooks;      // inside our own DrawApart; inside CARL Strength's tears
    private bool ripsBroken;
    private int ripErrors, ripLogs, ripsStartedSL, ripsOffSL, ripsHeldSL, ripPopsSL, ripTearsSL, ripStrengthSL, ripWaistsSL, ripNecksSL, ripSnapsSL, ripClawSL;
    private static readonly float[] RipStages = { 0.03f, 0.16f, 0.30f, 0.46f, 0.62f, 0.80f };

    private static float RipK => Math.Clamp(Settings.Gore(Settings.RippingGore), 0f, 2f);
    private bool RipsOn => RipK > 0f && !ripsBroken && !limbsBroken && !tornBroken && !bladeFailed && tornMat != null && LimbsK > 0f;

    private void RipsFail(string what, Exception e)
    {
        if (ripErrors++ < 4) Plugin.L.LogWarning($"Sanguine: ripping ({what}): {(ripErrors == 1 ? e.ToString() : e.Message)}");
        if (ripErrors < 8) return;
        ripsBroken = true;
        rips.Clear(); ripHolds.Clear();
        Plugin.L.LogWarning("Sanguine: parts ripping off in stages turned off");
    }

    // ================================================================ who pulls

    private Ripping RipOf(RagdollBody b, int kind, int chain, float y)
    {
        foreach (var r in rips) if (r.Id == b.Id && r.Body == b.Pointer && r.Kind == kind && (kind > 0 || (r.Chain == chain && MathF.Abs(r.Y - y) < 0.09f))) return r;
        return null;
    }
    private Ripping StartRip(RagdollBody b, int kind, HitZone zone, HitZone pulled, SeverBody sb, SeverSite site, float y, string by, float now)
    {
        int chain = kind == 0 ? HumanoidTissue.ChainOf(zone) : 0;
        var r = RipOf(b, kind, chain, y);
        if (r != null) { if (r.Site == null && site != null) { r.Site = site; r.SitePtr = site.Pointer; r.Sb = sb; } return r; }
        r = new Ripping { B = b, Body = b.Pointer, Id = b.Id, Chain = chain, Kind = kind, Zone = zone, Pulled = pulled ?? zone, Sb = sb, Site = site, SitePtr = site?.Pointer ?? IntPtr.Zero, Y = y, By = by, Born = now, AskedAt = now };
        rips.Add(r);
        ripsStartedSL++;
        BodyBlowAt = now;
        return r;
    }
    // the joint a part hangs on, among the game's own places (null: none, or it is off there)
    private static SeverSite SiteOf(RagdollBody b, HitZone z, out SeverBody sb)
    {
        sb = null;
        try
        {
            sb = HumanoidSever.For(b);
            var l = sb?.Sites;
            for (int i = 0; l != null && i < l.Count; i++)
            {
                var s = l[i];
                if (s != null && !s.Separated && s.Slice == null && s.Piece == null && s.First != null && s.First.Pointer == z.Pointer) return s;
            }
        }
        catch { }
        return null;
    }
    private static bool NeckSite(SeverSite s)
    {
        var z = s.First;
        if (z == null) return false;
        float y = RipHeight(s);
        return z.Region == BodyRegion.Head || (z.Region == BodyRegion.Chest && (HumanoidTissue.RegionOf(0, y + 0.06f) == 4 || HumanoidTissue.RegionOf(0, y - 0.06f) == 4));
    }
    private static float RipHeight(SeverSite s)
    {
        float y = s.AnchorY, at = s.AtY;
        return float.IsFinite(at) && at > 0.01f && MathF.Abs(at - y) < 0.12f ? at : y;
    }
    // what of him comes off at one of the game's places, and what of ours goes there (false: nothing of ours there)
    private bool RipAt(RagdollBody b, SeverSite s, out int kind, out HitZone zone, out float y)
    {
        kind = -1; zone = null; y = RipHeight(s);
        if (s.Slice != null || s.First == null) return false;
        if (s.Chain >= 1 && s.Chain <= 4) { kind = 0; zone = LimbPart(b, s.First); return zone != null && zone.Body != null; }
        if (s.Chain != 0) return false;
        if (NeckSite(s)) { kind = 1; zone = b.Head; return zone != null && zone.Body != null && b.Chest != null; }
        kind = 2; zone = b.Pelvis != null ? PelvisZoneOf(b) : null;
        return zone != null && zone.Body != null && b.Chest != null && b.Chest.Body != null;
    }
    private static HitZone PelvisZoneOf(RagdollBody b)
    {
        var ps = b.Parts;
        for (int i = 0; ps != null && i < ps.Count; i++) { var z = ps[i]; if (z != null && z.Region == BodyRegion.Pelvis) return z; }
        return null;
    }
    private bool RipDone(Ripping r)
    {
        if (r.Kind == 0) return CutThere(r.Id, r.Chain, r.Y);
        if (r.Kind == 1) return headStates.TryGetValue(r.Id, out var h) && (h.Off || h.SpineOff);
        return ripInTwo.Contains((r.Body, r.Id));
    }
    private bool CutThere(int id, int chain, float y)
    {
        foreach (var q in limbCutsMade) if (q.Id == id && q.Chain == chain && MathF.Abs(q.Y - y) < 0.07f) return true;
        return false;
    }
    private readonly HashSet<(IntPtr, int)> ripInTwo = new();

    // the game has a part off that was pulled, not shot (AskTear: limbs; AskNeckTear: heads and his waist): ripped our way instead, in stages. True: refused
    private bool RipTake(SeverBody sb, SeverSite s, SeverCause cause, float now)
    {
        if (!RipsOn || cause == SeverCause.Round || sb.Body == null) return false;
        var b = sb.Body;
        if (!RipAt(b, s, out int kind, out var zone, out float y)) return false;
        if (kind == 1 && headStates.TryGetValue(b.Id, out var h) && (h.Off || h.Hinged)) return false;
        if (kind == 2 && ripInTwo.Contains((b.Pointer, b.Id))) return false;
        var r = StartRip(b, kind, zone, s.First, sb, s, y, RopeDepth > 0 && !InSeverStep ? "a rope" : InSeverStep ? "its own weight" : "being pulled apart", now);
        if (!r.Goes)
        {
            r.Goes = true;
            r.Load = Math.Max(r.Load, s.Load);
            r.Rate = 1f / Math.Clamp(1.7f - s.Load / 1500f, 0.45f, 1.7f);
            r.Why = $"the game ({cause} at its {s.Zone}: flesh {s.Soft * 100f:0}%, bone {s.Bone * 100f:0}% left, pulled with {s.Load:0}{PullBy()})";
            CountPull();
        }
        r.AskedAt = now;
        if (s.Torn > 0.95f) s.Torn = 0.95f;                  // (loose, but not off)
        return true;
    }

    // the game (a rope tightening) or CARL Strength has drawn a joint that far apart: our tears round it follow (GameHooks: SeverBody.DrawApart)
    internal static void DrawnApart(SeverBody sb, SeverSite s)
    {
        var f = self;
        if (RipCalling > 0 || f == null || s == null || sb == null || !f.RipsOn) return;
        try
        {
            float torn = s.Torn;
            var b = sb.Body;
            if (!(torn > 0.04f) || s.Separated || b == null || b.WasCollected || b.Pointer == f.OwnBody()) return;
            foreach (var q in f.rips) if (q.SitePtr == s.Pointer) { q.To = Math.Max(q.To, Math.Min(0.78f, torn * 0.8f)); q.AskedAt = Time.time; q.Load = Math.Max(q.Load, s.Load); return; }
            if (torn < 0.10f || !f.RipAt(b, s, out int kind, out var zone, out float y)) return;
            if (f.OnlyBumped(b.Pointer, s, SeverCause.Tear, RopeDepth > 0 || StrengthDepth > 0, Time.time)) return;
            var r = f.StartRip(b, kind, zone, s.First, sb, s, y, StrengthDepth > 0 ? "bare hands" : RopeDepth > 0 ? "a rope" : "being pulled apart", Time.time);
            r.To = Math.Max(r.To, Math.Min(0.78f, torn * 0.8f));
            r.Rate = StrengthDepth > 0 ? 5f : 1.6f;
        }
        catch (Exception e) { f.RipsFail("drawn apart", e); }
    }

    // CARL Strength tears it off now (it has pulled at it in stages of its own already): our cut and our ends at once. True: done here
    internal static bool StrengthTear(SeverBody sb, SeverSite s)
    {
        var f = self;
        if (f == null || s == null || sb == null || !f.RipsOn) return false;
        try
        {
            var b = sb.Body;
            float now = Time.time;
            if (b == null || b.WasCollected || b.Pointer == f.OwnBody() || !f.RipAt(b, s, out int kind, out var zone, out float y)) return false;
            if (kind == 2 && f.ripInTwo.Contains((b.Pointer, b.Id))) return true;      // (it asks again, another way, as the game doesn't call him in two)
            if (kind == 1 && f.headStates.TryGetValue(b.Id, out var h) && (h.Off || h.Hinged)) return TearBy != null && h.Off;
            if (kind == 0 && f.CutThere(b.Id, s.Chain, y)) return TearBy != null;      // (169: off already, by us: the game needn't)
            var r = f.StartRip(b, kind, zone, s.First, sb, s, y, TearBy ?? "bare hands", now);
            r.Why = TearBy ?? "CARL Strength's hands"; r.Goes = true; r.X = r.To = 1f; r.Load = 900f;
            bool ok = f.RipOff(r, now);
            f.rips.Remove(r);
            if (ok && TearBy == null) f.ripStrengthSL++;
            return ok;
        }
        catch (Exception e) { f.RipsFail("CARL Strength's", e); return false; }
    }
    // (170) .. and its pulls short of that: "skin tearing", "half through", in the middle of a limb too, and round his waist. It draws the joint apart with
    // no more than its own rips in his skin (the game's holes): our tears round that place instead. False: nothing of ours there, its own stay
    internal static bool StrengthPull(RagdollBody b, HitZone z, Vector3 at, float to)
    {
        var f = self;
        if (f == null || b == null || b.WasCollected || z == null || z.WasCollected || z.Body == null || !f.RipsOn || !GashesOn || b.Pointer == f.OwnBody()) return false;
        try
        {
            int kind = z.Region == BodyRegion.Head ? 1 : Trunkish(z.Region) ? 2 : 0;
            HitZone zone = kind == 1 ? b.Head : kind == 2 ? PelvisZoneOf(b) : LimbPart(b, z), pulled = kind == 2 ? b.Chest : z;
            if (zone == null || zone.Body == null || pulled == null) return false;
            if (kind == 1 && f.headStates.TryGetValue(b.Id, out var h) && (h.Off || h.Hinged)) return false;
            if (kind == 2 && f.ripInTwo.Contains((b.Pointer, b.Id))) return false;
            var t = HumanoidTissue.Of(b);
            if (t == null) return false;
            float y = float.NaN;
            var site = SiteOf(b, pulled, out var sb);
            if (site != null && MathF.Abs(RipHeight(site) - ((Vector3)t.RestPoint(zone, at)).y) < 0.07f) y = RipHeight(site);
            else { site = null; y = kind == 2 && HingeOf(pulled, out var hinge) ? ((Vector3)t.RestPoint(zone, hinge)).y : ((Vector3)t.RestPoint(zone, at)).y; }
            if (!float.IsFinite(y) || (kind == 0 && f.CutThere(b.Id, HumanoidTissue.ChainOf(zone), y))) return false;
            float now = Time.time;
            var r = f.StartRip(b, kind, zone, pulled, sb, site, y, "bare hands", now);
            r.Why = "CARL Strength's hands";
            r.Rate = 5f;
            r.To = Math.Max(r.To, to);
            r.AskedAt = now;
            NoteBodyWounded(b.Pointer);
            f.ripStrengthPullsSL++;
            return true;
        }
        catch (Exception e) { f.RipsFail("CARL Strength's pull", e); return false; }
    }
    private int ripStrengthPullsSL, ripFarSL;

    // how far the joint has been drawn out of its place (m)
    private static float RipGap(Ripping r)
    {
        try
        {
            var j = r.Kind == 1 ? r.B.Head?.Joint : r.Kind == 2 ? r.B.Chest?.Joint : r.Pulled?.Joint;
            if (j == null || j.WasCollected || j.connectedBody == null) return 0f;
            var d = (Vector3)j.transform.TransformPoint(j.anchor) - (Vector3)j.connectedBody.transform.TransformPoint(j.connectedAnchor);
            return IsFiniteV(d) ? d.magnitude : 0f;
        }
        catch { return 0f; }
    }

    internal static bool RippedLately(RagdollBody b) { var f = self; return f != null && b != null && f.ripOffAt.TryGetValue(b.Pointer, out float at) && Time.time - at < 1f && Time.time >= at; }
    private readonly Dictionary<IntPtr, float> ripOffAt = new();

    // the claw at the operating table pulls at a part it holds: `add` more of it comes apart. Null: nothing there that can come off
    private Ripping RipPull(RagdollBody b, HitZone z, float add, string why, float now)
    {
        if (!RipsOn || b == null || b.WasCollected || z == null || z.Body == null) return null;
        int kind = z.Region == BodyRegion.Head ? 1 : z.Region == BodyRegion.Chest || z.Region == BodyRegion.Pelvis ? 2 : 0;
        HitZone zone = kind == 1 ? b.Head : kind == 2 ? PelvisZoneOf(b) : LimbPart(b, z), pulled = kind == 2 ? b.Chest : z;
        if (zone == null || zone.Body == null) return null;
        if (kind == 1 && headStates.TryGetValue(b.Id, out var h) && (h.Done > 0 || h.Off || h.Hinged)) return null;
        if (kind == 2 && ripInTwo.Contains((b.Pointer, b.Id))) return null;
        var t = HumanoidTissue.Of(b);
        if (t == null) return null;
        var site = SiteOf(b, pulled, out var sb);
        float y = float.NaN;
        if (site != null) y = RipHeight(site);
        else if (HingeOf(pulled, out var at)) y = ((Vector3)t.RestPoint(zone, at)).y;
        if (!float.IsFinite(y) || (kind == 0 && CutThere(b.Id, HumanoidTissue.ChainOf(zone), y))) return null;
        var r = StartRip(b, kind, zone, pulled, sb, site, y, "the claw", now);
        if (!r.Claw) { r.Claw = true; ripClawSL++; }
        r.Why = why;
        r.Rate = 3f;
        r.To = Math.Min(1f, r.To + add);
        r.AskedAt = now;
        return r;
    }

    // ================================================================ each frame

    private void UpdateRips(float dt, float now)
    {
        for (int i = ripHolds.Count - 1; i >= 0; i--)
        {
            bool on = false;
            try { on = StepRipHold(ripHolds[i], dt, now); } catch (Exception e) { RipsFail("the last strings", e); }
            if (!on && i < ripHolds.Count) ripHolds.RemoveAt(i);
        }
        for (int i = rips.Count - 1; i >= 0; i--)
        {
            var r = rips[i];
            bool on = false;
            try { on = StepRip(r, dt, now); } catch (Exception e) { RipsFail("a part coming off", e); }
            if (!on && rips.Contains(r)) rips.Remove(r);
        }
        if (ripLinesLeft.Count > 0) DropRipLinesOf(-1, -1, 0);      // (their time is up, whether the ends came or not)
        if (ripOffAt.Count > 60) ripOffAt.Clear();
    }

    private bool StepRip(Ripping r, float dt, float now)
    {
        var b = r.B;
        if (b == null || b.WasCollected || b.Id != r.Id || r.Zone == null || r.Zone.WasCollected || r.Zone.Body == null) return false;
        if (RipDone(r)) { DropRipLines(r); return false; }
        if (!r.Goes && now - r.AskedAt > 25f) return false;      // (let go: its tears stay as they are)
        // (170) yanked hard, the joint is drawn out of its place long before its stages are through, his skin with it like rubber (owner: "a stretching
        // issue when you pull limbs off"): as far as it is out, it has torn, and 4.5 cm out it is off
        float gap = RipGap(r);
        if (r.Gap0 < 0f) r.Gap0 = Math.Min(gap, 0.02f);
        gap -= r.Gap0;
        r.Gap = Math.Max(r.Gap, gap);
        if (gap > 0.012f && (r.Claw || !Strapped162(r.Body, now)))
        {
            r.To = Math.Max(r.To, Math.Min(1f, gap / 0.045f));
            r.Rate = Math.Max(r.Rate, 6f);
            if (gap > 0.045f && now - r.Born > 0.05f) { if (!r.Goes) ripFarSL++; r.Goes = true; r.X = 1f; if (r.Why.Length == 0) r.Why = r.By; }
        }
        if (r.Goes) r.To = 1f;
        if (r.X < r.To) r.X = Math.Min(r.To, r.X + Math.Min(dt, 0.05f) * r.Rate);
        int stage = 0;
        while (stage < RipStages.Length && r.X >= RipStages[stage]) stage++;
        if (stage > r.Stage && now - r.MadeAt > 0.06f)
        {
            r.Stage++;
            r.MadeAt = now;
            RipTears(r, now);
            if (r.Site != null && r.Sb != null && StrengthDepth == 0)
            {
                // (the joint itself: the game loosens it, he really comes apart there and his skin stretches over it)
                RipCalling++;
                try { if (!r.Site.Separated) r.Sb.DrawApart(r.Site, Math.Clamp(0.10f + 0.84f * r.X, 0.1f, 0.94f)); } catch { }
                RipCalling--;
            }
            RipFeel(r, now);
        }
        if (r.X >= 1f)
        {
            if (r.Kind == 1 && spineJobs.Exists(q => q.Id == r.Id)) return true;
            if (r.Why.Length == 0) r.Why = r.By;
            RipOff(r, now);
            return false;
        }
        return true;
    }

    // where it is in the world: the middle of the tear, and off his body. False: no place found
    private bool RipPlace(Ripping r, out Vector3 c, out Vector3 away, out float rad)
    {
        c = away = default; rad = 0.05f;
        int chain = r.Chain;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, r.Y);
        c = HumanoidTissue.FromRest60(r.Zone, new Vector3(ax.x, r.Y, ax.y));
        if (!IsFiniteV(c) || (c - (Vector3)r.Zone.Body.worldCenterOfMass).magnitude > 0.6f) return false;
        Vector3 to = r.Pulled != null && !r.Pulled.WasCollected && r.Pulled.Body != null ? (Vector3)r.Pulled.Body.worldCenterOfMass : r.Zone.Body.worldCenterOfMass;
        if (r.Kind == 2) to = r.B.Chest.Body.worldCenterOfMass;
        away = to - c;
        away = away.magnitude > 0.01f ? Unit(away) : Vector3.up;
        r.Away = away;
        rad = r.Kind == 2 ? 0.14f : r.Kind == 1 ? 0.055f : LimbThickness(HumanoidTissue.Of(r.B), chain, r.Y, ax, r.Zone.Region);
        return true;
    }

    // blood, sound, a jerk: each stage of it
    private void RipFeel(Ripping r, float now)
    {
        if (!RipPlace(r, out Vector3 c, out Vector3 away, out float rad)) return;
        float hard = 0.35f + 0.65f * r.X;
        var side = Unit(Cross(away, RandomDir()) + away * 0.2f);
        HeadBlood(c + side * (rad * 0.9f), side, 0.20f + 0.30f * r.X, 5 + (int)(12f * r.X), now);
        NoteBleeding(c);
        HazSound(HazardSound.RipFlesh, c, 0.16f + 0.24f * hard, 12f, 0.92f + 0.2f * Rand());
        GoreSound(GoreMix.Kind.Pull, c, 0.45f + 0.35f * r.X, 0.9f + 0.2f * Rand());
        // strings between the two sides of it: they show in the tears, and hold on as it comes apart
        float k = StrandK;
        var a = StumpBodyOf(r);
        var d = r.Pulled?.Body;
        if (k > 0f && r.Stage >= 2 && a != null && d != null && a.Pointer != d.Pointer && r.Kind < 2)
            for (int i = 0; i < (int)(1 + 2f * k); i++)
            {
                var u = Unit(Cross(away, RandomDir()));
                Vector3 at = c + u * (rad * (0.80f + 0.12f * Rand())), p0 = at - away * 0.010f, p1 = at + away * 0.012f + RandomDir() * 0.004f;
                AddStrand(a.transform, a.transform.InverseTransformPoint(p0), d.transform, d.transform.InverseTransformPoint(p1), 0.0007f + 0.0014f * Rand(), 0.012f + 0.05f * Rand(), now + 6f + 8f * Rand(), 0, 0f, 0.5f, now);
            }
        if (r.Stage >= RipStages.Length && !r.Popped)
        {
            r.Popped = true;
            ripPopsSL++;
            HazSound(HazardSound.BonePop, c, 0.75f, 16f, r.Kind == 0 && rad < 0.04f ? 1.25f : r.Kind == 2 ? 0.72f : 1f);
            GoreSound(GoreMix.Kind.Crunch, c, 0.9f, 0.95f);
            if (d != null) d.AddForce(away * 0.55f, ForceMode.VelocityChange);
            if (a != null) a.AddForce(away * -0.12f, ForceMode.VelocityChange);
            if (FlyChunks > 0f) for (int i = 0; i < 2; i++) Throw(c + RandomDir() * (rad * 0.6f), (RandomDir() + away * 0.4f) * (0.5f + 0.6f * Rand()), 0.004f + 0.004f * Rand(), (byte)0, r.Body, r.Id, now);
        }
        if (Settings.DebugLog.Value && ripLogs++ < 200)
            Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {RipWhat(r)} coming off, pulled by {r.By}: {r.X * 100f:0}% apart (stage {r.Stage} of {RipStages.Length}, {r.Lines.Count} tears round it at {r.Y:0.00}, the game's joint {(r.Site == null ? "not found" : $"{r.Site.Torn * 100f:0}% loose")}{(r.Popped && r.Stage == RipStages.Length ? ", THE BONE POPS OUT" : "")})");
    }
    private static float FlyChunks => Settings.Gore(Settings.FleshChunks);
    private static string RipWhat(Ripping r) => r.Kind == 1 ? "head" : r.Kind == 2 ? "upper half" : r.Pulled?.name ?? "limb";
    private static Rigidbody StumpBodyOf(Ripping r)
    {
        if (r.Kind == 2) return r.Zone.Body;
        try { var j = r.Pulled?.Joint; if (j != null && !j.WasCollected && j.connectedBody != null) return j.connectedBody; } catch { }
        return r.Kind == 1 ? r.B.Chest?.Body : null;
    }

    // ================================================================ his skin splitting round it

    // three or four ragged tears round him there, each growing both ways; the wider the farther it has come apart
    private void RipTears(Ripping r, float now)
    {
        if (!GashesOn) return;
        var t = HumanoidTissue.Of(r.B);
        if (t == null) return;
        int chain = r.Chain, many = r.Kind == 2 ? 4 : 3;
        float x = Math.Clamp(r.X, 0f, 1f);
        if (r.Lines.Count == 0)
        {
            float a0 = 6.2832f * Rand();
            for (int i = 0; i < many; i++)
            {
                float mid = a0 + 6.2831853f * i / many + Gauss() * 0.12f;
                var o = new OpenWound { B = r.B, Body = r.Body, Id = r.Id, Part = r.Zone.Index, Chain = chain, Zone = r.Zone, Seed = 0.05f + 0.9f * Rand(), Gash = true, Kind = 2, Why = "being ripped apart", Weapon = r.By, Ripped = true };
                r.Lines.Add((o, new Stroke { Look = 3 }, mid, 3.1416f / many, Gauss() * (r.Kind == 2 ? 0.012f : 0.006f), 40f * Rand()));
            }
        }
        for (int q = 0; q < r.Lines.Count; q++)
        {
            var (o, s, mid, half, off, seed) = r.Lines[q];
            // (each at its own pace: the first is wide open while the last only starts)
            float mine = Math.Clamp((x - 0.10f * q) / (1f - 0.10f * q), 0f, 1f);
            if (mine <= 0f) continue;
            float span = half * (0.22f + 0.70f * MathF.Pow(mine, 0.8f));
            s.P.Clear();
            Vector2 ax0 = HumanoidTissue.AxisXZ(chain, r.Y);
            float wide = 0.05f;
            for (int k = 0; k < 4; k++)
            {
                float g = mid + (k - 1.5f) * 0.2f, rr = -1f;
                try { rr = t.RestRadius47(chain, new Vector3(ax0.x + MathF.Cos(g) * 0.05f, r.Y, ax0.y + MathF.Sin(g) * 0.05f)); } catch { }
                if (rr > 0.012f && rr < 0.24f) { wide = rr; break; }
            }
            int n = Math.Clamp((int)(2f * span * wide / 0.007f) + 3, 5, 40);
            for (int i = 0; i < n; i++)
            {
                float f = i / (n - 1f), g = mid + (f * 2f - 1f) * span;
                // (it runs in jags: along the skin's own weak lines, up and down)
                float jag = (SkullHollow.Noise(new Vector3(g * wide * 55f, seed, 1f)) - 0.5f) * 0.020f + (SkullHollow.Noise(new Vector3(g * wide * 160f, seed, 7f)) - 0.5f) * 0.007f;
                float y = r.Y + off + jag * (r.Kind == 2 ? 1.4f : wide / 0.05f * 0.8f + 0.2f);
                Vector2 ax = HumanoidTissue.AxisXZ(chain, y);
                float rr = wide;
                try { float m = t.RestRadius47(chain, new Vector3(ax.x + MathF.Cos(g) * wide, y, ax.y + MathF.Sin(g) * wide)); if (m > 0.012f && m < 0.24f) rr = m; } catch { }
                var p = new Vector3(ax.x + MathF.Cos(g) * rr, y, ax.y + MathF.Sin(g) * rr);
                if (IsFiniteV(p) && (s.P.Count == 0 || (p - s.P[^1]).magnitude > 0.003f)) s.P.Add(p);
            }
            if (s.P.Count < 3) continue;
            float len = s.Long();
            s.Open = Math.Min((0.0022f + 0.0125f * mine * mine) * (r.Kind == 2 ? 1.5f : 1f) * (0.7f + 0.3f * RipK), len * 0.16f);
            s.Deep = Math.Min(0.005f + 0.030f * mine, wide * 0.62f) * (r.Kind == 2 ? 1.3f : 1f);
            if (o.Strokes.Count == 0)
            {
                o.Rest = s.P[s.P.Count / 2];
                o.Strokes.Add(s);
                opens.Add(o);
                ripTearsSL++;
            }
            else if (o.Into != null || !opens.Contains(o)) continue;
            o.Wide = Math.Max(o.Wide, len * 0.5f);
            StrokeCut(o, s.P[s.P.Count / 2], now);
            o.DueAt = now;
        }
    }
    private void DropRipLines(Ripping r)
    {
        foreach (var l in r.Lines)
        {
            int i = opens.IndexOf(l.O);
            if (i < 0) continue;
            if (l.O.Rim != null) { rims.Remove(l.O.Rim); DropRim(l.O.Rim); }
            DropSeen(l.O);
            opens.RemoveAt(i);
        }
        r.Lines.Clear();
    }
    // (kept while the two ends are still being made, taken away as those show)
    private readonly List<(Ripping R, float Until)> ripLinesLeft = new();
    private void DropRipLinesOf(int id, int kind, int chain)
    {
        for (int i = ripLinesLeft.Count - 1; i >= 0; i--)
        {
            var (r, until) = ripLinesLeft[i];
            if (id >= 0 ? r.Id != id || (kind >= 0 && r.Kind != kind) || (kind == 0 && r.Chain != chain) : Time.time < until) continue;
            DropRipLines(r);
            ripLinesLeft.RemoveAt(i);
        }
    }

    // ================================================================ off

    private bool RipOff(Ripping r, float now)
    {
        bool ok = false;
        string what = RipWhat(r);
        switch (r.Kind)
        {
            case 0:
            {
                if (!tornStates.TryGetValue((r.Id, r.Zone.Index), out var st)) { if (tornStates.Count > 600) tornStates.Clear(); tornStates[(r.Id, r.Zone.Index)] = st = new TornState(); }
                int cutBefore = limbTears.Count;
                st.Done = 2;
                limbCutAt[(r.Id, r.Chain)] = now;
                CutLimb(new LimbJob { B = r.B, Zone = r.Zone, Id = r.Id, RestY = r.Y, Way = r.Away.sqrMagnitude > 0.5f ? r.Away : RandomDir(), Hard = 0.6f, Why = r.Why, Site = r.SitePtr, Rip = !TearPlain, Broken = r.Site != null && (r.Site.Zone == SeverZone.Segment || r.Site.Piece != null) }, now);
                ok = limbTears.Count > cutBefore;
                break;
            }
            case 1:
            {
                var b = r.B;
                if (!headStates.TryGetValue(r.Id, out var h)) headStates[r.Id] = h = new HeadState();
                HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
                bool alive = false;
                try { alive = !b.Dead; } catch { }
                bool plain = SpineK <= 0f || spinesBroken || chunkMat == null;
                var j = new SpineJob { B = b, Id = r.Id, Way = up, At = hc, Sn = up, Holes = new List<(Vector3, float)>(), Hard = 0.8f, Chance = 1f, Alive = alive, Plain = plain || TearPlain, Ripped = !TearPlain, Site = r.SitePtr, Why = r.Why };
                h.Off = true; h.SpineOff = true; h.Done = (int)HeadBreak.Burst; h.Hurt = 0f; h.BrokeAt = now;
                spineAt[r.Id] = now;
                if (r.SitePtr != IntPtr.Zero) { if (necksCut.Count > 200) necksCut.Clear(); necksCut.Add(r.SitePtr); }
                LetLooseOf(r.Id);
                try { QuietHead(b, r.Id); } catch { }
                int cutBefore = limbTears.Count;
                TearSpine(j, now);
                ok = limbTears.Count > cutBefore;
                if (ok) ripNecksSL++;
                break;
            }
            default:
                ok = RipInTwo(r, now);
                break;
        }
        if (ok)
        {
            ripsOffSL++;
            ripOffAt[r.Body] = now;
            ripLinesLeft.Add((r, now + 1.6f));
            if (RipPlace(r, out Vector3 c, out _, out _)) { HazSound(HazardSound.RipFlesh, c, 0.5f, 16f, 0.8f); if (!r.Popped) HazSound(HazardSound.BonePop, c, 0.6f, 16f, 0.95f); }
        }
        else
        {
            DropRipLines(r);
            // (his waist: the game has its way next time it asks; his neck and limbs: NoSpine, CutFailed)
            if (r.Kind == 2 && r.SitePtr != IntPtr.Zero) { if (letGameTear.Count > 400) letGameTear.Clear(); letGameTear.Add(r.SitePtr); }
        }
        if (Settings.DebugLog.Value && ripLogs++ < 200)
            Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {what} {(ok ? "RIPPED OFF" : "was to be ripped off, but the game wouldn't cut it: left to the game")} by {r.Why}, {now - r.Born:0.0} s after it began to tear ({r.Lines.Count} tears, its joint drawn out {r.Gap * 100f:0.0} cm at most)");
        return ok;
    }

    // his trunk, pulled apart at the waist: the game's blade across it, both halves ours (FlowCore.Landing.Burst.cs), long ropes of flesh between
    private bool RipInTwo(Ripping r, float now)
    {
        var chest = r.B.Chest; var pelvis = r.Zone;
        if (chest?.Body == null || pelvis?.Body == null) return false;
        Vector3 pc = pelvis.Body.worldCenterOfMass, cc = chest.Body.worldCenterOfMass;
        var q = new FallApart { B = r.B, Id = r.Id, P = (pc + cc) * 0.5f, N = MathF.Abs(Unit(cc - pc).y) > 0.8f ? Unit(Cross(cc - pc, Vector3.right)) : Vector3.up, Big = 0.1f, At = now, Waves = 0, Why = r.Why, Gently = true, Ripped = !TearPlain };
        if (!TearInTwo(q, chest, pelvis, now)) return false;
        fallAparts.Add(q);
        if (ripInTwo.Count > 100) ripInTwo.Clear();
        ripInTwo.Add((r.Body, r.Id));
        ripWaistsSL++;
        try { if (!r.B.Dead) r.B.Kill(); } catch { }
        return true;
    }

    // ================================================================ the last strings

    // the two just came apart: ropes of meat, tendons and sinew between them, each as long as it lasts; while they hold, the two part only slowly
    private void HoldRip(Rigidbody a, Rigidbody b, Vector3 p, Vector3 n, float rad, float hard, int id, string name, bool waist, float now)
    {
        if (a == null || b == null || a.Pointer == b.Pointer) return;
        float k = StrandK, most = Math.Clamp(rad * 4.2f, 0.12f, waist ? 0.42f : 0.27f);
        if (k > 0f)
        {
            Vector3 u = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right)), w = Cross(n, u);
            void One(float o, float r, float extra, byte kind, float lump, float apart)
            {
                float t = 6.2832f * Rand(), t2 = t + (Rand() - 0.5f) * apart;
                var at = p + (u * MathF.Cos(t) + w * MathF.Sin(t)) * (rad * o);
                var to = p + (u * MathF.Cos(t2) + w * MathF.Sin(t2)) * (rad * o * (0.85f + 0.25f * Rand()));
                AddStrand(a.transform, a.transform.InverseTransformPoint(at - n * 0.006f), b.transform, b.transform.InverseTransformPoint(to + n * 0.006f), r, extra, now + 25f + 20f * Rand(), kind, lump, 0.25f + 0.5f * Rand(), now);
            }
            float size = Math.Clamp(rad / 0.05f, 0.6f, 2f);
            int thin = (int)((waist ? 26f : 14f) * k), tendons = (int)((waist ? 6f : 5f) * k + 0.5f), ropes = (int)((waist ? 14f : 6f) * Math.Min(k, 2f) + 0.5f);
            for (int i = 0; i < thin; i++) One(0.35f + 0.6f * MathF.Sqrt(Rand()), 0.0004f + 0.0010f * Rand(), most * (0.12f + 0.75f * Rand()), 0, 0f, 0.8f);
            // (tendons: thick and pale, near the joint; ropes of meat: they stretch the farthest)
            for (int i = 0; i < tendons; i++) One(0.15f + 0.4f * Rand(), (0.0017f + 0.0012f * Rand()) * MathF.Sqrt(size), most * (0.30f + 0.60f * Rand()), 0, 0f, 0.3f);
            for (int i = 0; i < ropes; i++) One(0.25f + 0.6f * MathF.Sqrt(Rand()), (0.0026f + 0.0030f * Rand()) * MathF.Sqrt(size), most * (0.45f + 0.65f * Rand()), 1, Rand() < 0.5f ? 0.0035f + 0.0045f * Rand() : 0f, 0.5f);
        }
        ripHolds.Add(new RipHold { A = a, B = b, La = a.transform.InverseTransformPoint(p), Lb = b.transform.InverseTransformPoint(p), Born = now, Most = most, Next = most * 0.18f, R = rad, Id = id, Name = name, Hard = hard });
        ripsHeldSL++;
    }
    private bool StepRipHold(RipHold h, float dt, float now)
    {
        if (h.A == null || h.A.WasCollected || h.B == null || h.B.WasCollected || now - h.Born > 4f || now < h.Born) return false;
        Vector3 pa = h.A.transform.TransformPoint(h.La), pb = h.B.transform.TransformPoint(h.Lb), d = pb - pa;
        float far = d.magnitude;
        if (!IsFiniteV(d) || far > h.Most) return false;
        // (one string after another gives)
        if (far > h.Next)
        {
            h.Next = far + h.Most * (0.09f + 0.10f * Rand());
            h.Snaps++;
            ripSnapsSL++;
            HazSound(HazardSound.Snap, (pa + pb) * 0.5f, 0.10f + 0.10f * Rand(), 10f, 1.5f + 0.7f * Rand());
            HeadBlood((pa + pb) * 0.5f, Unit(d + RandomDir() * 0.1f), 0.18f, 4, now);
        }
        if (dt <= 0f || far < 0.004f) return true;
        // (how fast they may part: slow at first, faster the fewer hold; what pulls at it goes on pulling)
        float f = far / h.Most, may = 0.28f + 1.5f * f * f, v = Dot((Vector3)h.B.GetPointVelocity(pb) - (Vector3)h.A.GetPointVelocity(pa), d / far);
        if (v > may)
        {
            float over = Math.Min(v - may, 4f) * Math.Min(1f, dt * 40f), ma = Math.Max(h.A.mass, 1f), mb = Math.Max(h.B.mass, 0.3f), sa = mb / (ma + mb);
            h.B.AddForce(d / far * (-over * (1f - sa)), ForceMode.VelocityChange);
            h.A.AddForce(d / far * (over * sa), ForceMode.VelocityChange);
        }
        return true;
    }

    private void ClearRips()
    {
        rips.Clear(); ripHolds.Clear(); ripLinesLeft.Clear(); ripInTwo.Clear(); ripOffAt.Clear();
    }
    private void ForgetRips(int id)
    {
        rips.RemoveAll(r => r.Id == id);
        ripHolds.RemoveAll(r => r.Id == id);
        ripLinesLeft.RemoveAll(r => r.R.Id == id);
        ripInTwo.RemoveWhere(r => r.Item2 == id);
    }

    private string RipStatus()
    {
        string s = ripsBroken ? "ripping in stages turned off (errors)" : $"parts pulled off him in stages {ripsStartedSL} (ripped off {ripsOffSL}: heads {ripNecksSL}, in two {ripWaistsSL}, by CARL Strength {ripStrengthSL}, its pulls short of that {ripStrengthPullsSL}; drawn out of their joints {ripFarSL}; by the claw {ripClawSL}; tearing now {rips.Count}, tears round joints {ripTearsSL}, bones popped out {ripPopsSL}, held by their last strings {ripsHeldSL} ({ripSnapsSL} snapped); hooks {DrawHooks} of 1, CARL Strength's {StrengthHooks} of 8, his skin given to a new bone {SkinSplitHooks} of 2)";
        ripStrengthPullsSL = ripFarSL = ripsStartedSL = ripsOffSL = ripNecksSL = ripWaistsSL = ripStrengthSL = ripClawSL = ripTearsSL = ripPopsSL = ripsHeldSL = ripSnapsSL = 0;
        return s;
    }
}