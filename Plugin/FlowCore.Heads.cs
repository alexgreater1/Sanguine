using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Heads break open and burst (0.6.4, owner's idea), by what hits them:
///  - bullets add up (HeadState.Hurt: 3-4 of an AK, ~7 of a pistol) until the far side is blown off;
///  - blunt blows add up too: a sledgehammer needs two or three. Then the struck side bursts, or it splits;
///  - an axe's cuts add up until it splits along the last of them;
///  - a shotgun close by, an explosion, or going on with one already open: all above the jaw bursts.
/// Split = it bursts open like a flower, skin and skull folding out in petals (owner's idea). Broken open = the side that
/// was hit flies off in bits. The brain either flops out whole or goes with it.
/// What other blades do to him (taking his head off too) stays the game's cut: a second cut beside it spoilt the
/// empty skull on it (FlowCore.Organs.Hollows.cs).
/// The head is really cut, with the game's own blade (CutEdge.Sweep1008, as its portals do), and that flat cut is then
/// made to look torn (FlowCore.Torn.cs), at whatever side was hit (what the flat cut took too much is put back): the part past it flies off as pieces of scalp and skull, the rest gets a ragged
/// rim. The brain comes in bits and jelly (FlowCore.Jelly.cs). The cut has to miss his neck and trunk (OffHisTrunk): the
/// game carries a cut's plane on through all that hangs together, and an upright one slit him down to the crotch.
/// Teeth are knocked out by hits to the mouth (a kind of flesh chunk), and he spits some more out after.
/// </summary>
internal sealed partial class FlowCore
{
    private enum HeadBreak : byte { Split = 1, Blown = 2, Burst = 3 }

    private sealed class HeadState
    {
        public float Hurt, SpitAt, BrokeAt = -9f, BlowAt = -9f;
        public int Done;                                     // the worst that was done to it (HeadBreak)
        public int TeethGone, SpitLeft, Blows;
        public int Shots, Jelly, StumpJelly;                 // hits that wounded it; blobs of jelly brain out of it, and still to slide out of the open skull
        public float Cc;                                     // .. the flesh those hits took
        public readonly List<Cave> Caves = new();            // where it is dented in (FlowCore.Heads.Cave.cs)
        public int Crushed;                                  // .. how often so far that it would have broken open
        public bool Off;                                     // shot off down to his jaw: nothing more of it breaks
        public bool SpineOff;                                // (96) .. torn off whole at his neck, his spine pulled out with it (FlowCore.Spine.cs): its caves' gore stays
        public bool Hinged;                                  // (88) split in two and hanging open: its caves' gore stays, cut along the split (FlowCore.Heads.Cave.cs)
        public Transform SplitT, SplitPiece; public Vector3 SplitP, SplitN;      // .. the split (in SplitT's space, N towards the half that hangs), that half
        public readonly Dictionary<int, float> PartCuts = new();      // a slice part-way through his head -> when first seen; once counted: -1 - how far through it was
        public float JawHurt;                                // (91) hits on his jaw added up: at 1 it tears loose (FlowCore.Jaw.cs)
        public bool Jaw, JawHung;                            // .. it has; what came off hangs on his face (made once)
        public Cave JawCave;                                 // .. his lower face pushed in where it was
    }

    private sealed class HeadJob
    {
        public RagdollBody B; public HitZone Head; public int Id;
        public HeadBreak Kind;
        public int Stage, NextFrame, Made;
        public Vector3 P, N, Dir;                            // where it breaks, N towards what goes (a split: the way it opens); the way that flies
        public List<(Vector3 P, float R)> Wounds;            // what hit it
        public float Hard = 1f;
        public bool Alive, Whole;                            // Whole: the brain is to flop out of it in one piece
        public bool Neck;                                    // what is left of it goes, down to his jaw (its own rim was broken too often)
        public bool Hinge;                                   // split in two, the cut-off half hanging on at the bottom of the split (FlowCore.Heads.Hinge.cs)
        public bool Flat;                                    // (111) crushed flat by a machine: all of it goes, jaw too, cut level low on his neck
        public Tear Torn;
        public string Why, Words = "";
        public float Since;                                  // (151) a fall: when he landed (cut once he has slowed down)
    }

    internal struct SkullHit { public IntPtr Inj; public float J, Brought; public Vector3 Site; public bool Other; }
    private static readonly List<SkullHit> skullHits = new();
    internal static int SkullBlowHook;
    internal static void NoteSkullBlow(IntPtr inj, float j, Vector3 site, float brought)
    {
        if (skullHits.Count < 32 && j > 0f && !float.IsInfinity(j)) skullHits.Add(new SkullHit { Inj = inj, J = j, Site = site, Brought = brought });
    }

    private readonly Dictionary<int, HeadState> headStates = new();
    private readonly List<HeadJob> headJobs = new();
    private int bladeSkullBlowsSinceLog;
    private int headCutsSinceLog, headsSplitSinceLog, headsBlownSinceLog, headsBurstSinceLog, headsUncutSinceLog, skullBlowsSinceLog, teethSinceLog, headHitLogs, headBreakLogs, headErrors;
    private float skullBlowMost;
    private bool headsBroken;

    private static float HeadsK => Math.Clamp(Settings.Gore(Settings.HeadBreaking), 0f, 3f);
    private static float TeethK => Math.Clamp(Settings.Gore(Settings.TeethKnockedOut), 0f, 3f);
    // (99) shots tear holes of our own in his head where they hit (FlowCore.Open.cs), not the caved-in look
    private bool HeadHolesOn => Settings.Gore(Settings.HeadBulletHoles) && OpenK > 0f && !opensBroken && pitMat != null && tornMat != null && !tornBroken;
    private bool BodyHolesOn => Settings.Gore(Settings.BodyBulletHoles) && OpenK > 0f && !opensBroken && pitMat != null && tornMat != null && !tornBroken;
    private int headShotsHoledSinceLog, headsHeldByHolesSinceLog, headHolesBlownSinceLog, headBesideFlatSinceLog, headsOldWaySinceLog, headsBigRifleSinceLog, headsShotInTwoSinceLog;
    private static bool HeadsOn => self != null && !self.headsBroken && (HeadsK > 0f || TeethK > 0f || JellyK > 0f || CaveK > 0f || JawK > 0f);

    private HeadState HeadOf(int id)
    {
        if (!headStates.TryGetValue(id, out var h))
        {
            if (headStates.Count > 200) headStates.Clear();
            headStates[id] = h = new HeadState();
        }
        return h;
    }

    private void HeadsFail(Exception e)
    {
        headJobs.Clear();
        if (++headErrors < 4) { Plugin.L.LogWarning($"Sanguine: heads: {(headErrors == 1 ? e.ToString() : e.Message)}"); return; }
        headsBroken = true;
        Plugin.L.LogWarning($"Sanguine: heads splitting and bursting turned off: {e.Message}");
    }

    // ================================================================ what hits them

    // one look's new wounds of one body (burstBuf)
    private void HeadShot(RagdollBody b, int id, float now)
    {
        float cc = 0f, most = 0f, into = 0f;
        bool exit = false;
        Vector3 at = default, way = default, inAt = default, inN = default;
        foreach (var w in burstBuf)
        {
            if (!w.Head) continue;
            cc += w.Cc;
            exit |= w.Exit;
            way += w.In * w.Cc;
            if (w.Cc > most) { most = w.Cc; at = w.P; }
            if (!w.Exit && w.Cc > into) { into = w.Cc; inAt = w.P; inN = w.N; }
        }
        if (cc <= 0f || b.Pointer == OwnBody()) return;
        // (a blade makes wounds too, and taking his head off big ones: that breaks nothing)
        bool shotNow = roundAt.TryGetValue(b.Pointer, out float hitAt) && now - hitAt < 0.35f && now >= hitAt;
        if (!shotNow && !(now - ExplodedAt < 0.8f && now >= ExplodedAt))
        {
            // (110) under one of the game's machines: its cuts for that made small; it caves in and bursts our way (FlowCore.Press.cs)
            if (PressedNow(b, now) && !BladeCutNow(now)) { PressQuiet(b, id, true); return; }
            // (a blow: the game's cut for it would show round our caved-in head. Not a blade's: those stay the game's)
            bool quiet = false;
            if (CaveK > 0f && !crushBroken && !BladeInHand() && headStates.TryGetValue(id, out var hq) && hq.Done == 0)
            {
                bool blow = hq.Caves.Count > 0 || now - hq.BlowAt < 0.6f;
                try { var inj = b.Injuries; if (inj != null) foreach (var q in skullHits) if (q.Inj == inj.Pointer) blow = true; } catch { }
                if (blow) { QuietHead(b, id); quiet = true; }
            }
            if (!quiet && FellNow(b, now) && (!headStates.TryGetValue(id, out var hf) || hf.Done == 0)) { QuietHead(b, id); quiet = true; }
            if (Settings.DebugLog.Value && headHitLogs < 120) { headHitLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s head wounded by no bullet ({cc:0.#} cc): not counted{(quiet ? "; the game's cut for that blow made small" : "")}"); }
            return;
        }
        // (breaking it opens wounds of the game's own: not another hit)
        if (headStates.TryGetValue(id, out var was) && now - was.BrokeAt < 0.4f && now >= was.BrokeAt) return;
        if (way.sqrMagnitude < 1e-6f) way = Vector3.forward;
        way = Unit(way);
        bool pellets = now - PelletsHitAt < 0.5f && now >= PelletsHitAt, blast = now - ExplodedAt < 0.8f && now >= ExplodedAt;

        // teeth: wounds in or beside the mouth
        if (TeethK > 0f && MouthAt(b, out Vector3 mouth, out Vector3 f, now))
        {
            float near = 0f;
            foreach (var w in burstBuf)
            {
                if (!w.Head) continue;
                float r = MathF.Pow(w.Cc * 1e-6f / 2.09f, 1f / 3f), d = (w.P - mouth).magnitude;
                if (d < 0.045f + r) near += w.Cc;
            }
            if (near > 0f) KnockTeeth(b, id, mouth, f, way * 0.8f + f * 0.5f, 1.5f + near * 0.12f, now, "a shot in the mouth");
        }

        // (91) his jaw: shots there add up till it tears loose (that hit is spent on it), and they hardly hurt his skull
        if (JawShot(b, id, cc, pellets, blast, way, now, out float jawCc)) return;
        if (jawCc > 0f) cc = Math.Max(0.5f, cc - 0.8f * jawCc);

        float k = HeadsK;
        bool ownHoles = HeadHolesOn;
        var h = HeadOf(id);
        if (k <= 0f) { JellyFromShot(b, id, h, cc, now); ShotCaves(false); return; }
        bool rifle = !pellets && !blast && cc >= 26f;
        // one bullet: a pistol's ~15 %, an AK's at most ~33 % (3-4 of them); only far stronger ones do it alone
        float add = pellets ? cc / 260f : blast ? cc / 75f : Math.Min(cc / 75f, 0.26f + 0.09f * Rand()) + Math.Clamp((cc - 60f) / 70f, 0f, 0.8f);
        // (99) with holes of our own where each shot goes in (FlowCore.Open.cs), a bullet's share is smaller: it isn't dented in two or
        // three times first any more, so it holds that much longer (an AK ~6-7 shots, a pistol ~12), its holes adding up meanwhile
        if (ownHoles && !pellets && !blast) add *= 0.55f;
        h.Hurt += add * k;
        HeadBreak kind = 0;
        // (106) with holes of ours: no head of the game's shapes while some of it stands. Its holes grow where it is hit (FleshOpen.HeadWide: a
        // shotgun close by blows the side of it out, FlowCore.Open.cs), and it only goes all at once when most of it is gone: a hit of 1000 cc
        // of pellets (500 of a blast), or all that hit it past 3.2 (two close blasts). Owner: "the head wounds are preset models ... you should be
        // able to blow the side of his head off and such, there should be much more variation"
        // (107) a heavy rifle round (the .308 bolt rifle, 3500 J; the Sako M23 is 1640): his head goes most of the time, owner: "some things
        // like the 308 bolt rifle should explode his head the majority of the time"
        bool bigRifle = !pellets && !blast && GunPerShot() >= 2500f;
        bool oldWay = false;
        if (bigRifle && h.Done == 0 && !h.Off && !h.Hinged && Rand() < 0.70f)
        {
            kind = Rand() < 0.65f ? HeadBreak.Burst : HeadBreak.Blown;
            headsBigRifleSinceLog++;
        }
        else if (ownHoles && h.Done == 0)
        {
            if ((pellets && cc >= 1800f / k) || (blast && cc >= 700f / k) || h.Hurt >= (pellets || blast ? 4.5f : 2.6f)) kind = HeadBreak.Burst;
            else if ((pellets && cc >= 170f / k) || (blast && cc >= 90f / k) || h.Hurt >= 1f)
            {
                // (107) a shotgun or a blast that would have broken it: about half the time as before (crushed in, burst, split, popped off),
                // else blown open where it was hit. Owner: "it should sometimes do the new deformation and other times do what it used to"
                if ((pellets || blast) && Rand() < 0.45f)
                {
                    oldWay = true; ownHoles = false; headsOldWaySinceLog++;
                    kind = HeadBreak.Burst;
                }
                else
                {
                    headsHeldByHolesSinceLog++;
                    // (the head torn off at the neck as often as before: that blast would have burst it. Owner: the spine's chance is good)
                    if ((pellets || blast) && b.Head != null && SpineTears(b, id, h, at, way, cc, pellets, blast, now, true)) return;
                }
            }
        }
        else if ((pellets && cc >= 170f / k) || (blast && cc >= 90f / k)) kind = HeadBreak.Burst;
        else if (h.Hurt >= 1f) kind = pellets || blast || h.Done > 0 ? HeadBreak.Burst : HeadBreak.Blown;
        // (a shotgun's burst too: crushed in first, owner)
        bool crushed = !ownHoles && (kind == HeadBreak.Blown || (kind == HeadBreak.Burst && pellets && h.Done == 0)) && into > 0f && CavesInstead(h, false, kind == HeadBreak.Burst, pellets);
        bool inTwo = kind != 0 && !blast && into > 0f && HingeSplits(h, false);
        // (143, owner: "his head doesnt ever seem to split open anymore, only ever exploding"): with holes of ours a head is never crushed in
        // first, and splitting in two needed crushes (HingeSplits), so shots only ever burst it (the log: "-> Burst" each time). Now a shot
        // that breaks it splits it in two some of the time by itself (the flower below takes another share)
        if (!inTwo && ownHoles && kind != 0 && !blast && into > 0f && Settings.Gore(Settings.HeadsSplitInTwo) && h.Done == 0 && !h.Off && !h.Jaw && !h.Hinged
            && !bladeFailed && !tornBroken && Rand() < (pellets ? 0.25f : 0.35f)) { inTwo = true; headsShotInTwoSinceLog++; }
        if (inTwo) crushed = false;
        if (crushed) kind = 0;
        if (kind == 0) JellyFromShot(b, id, h, cc, now);
        if (Settings.DebugLog.Value && headHitLogs < 120)
        {
            headHitLogs++;
            Plugin.L.LogInfo($"Sanguine: body {id}'s head hit: {cc:0.#} cc{(exit ? ", through" : "")}{(pellets ? ", pellets" : blast ? ", a blast" : bigRifle ? ", a heavy rifle round" : "")}{(oldWay ? " (broken the old way this time)" : "")}; skull at {h.Hurt * 100f:0}% of giving way -> {(inTwo ? $"IT SPLITS IN TWO (crushed in {h.Crushed}x before)" : crushed ? "it caves in" : kind == 0 ? "it holds" : kind.ToString())}");
        }
        if (inTwo && b.Head != null)
        {
            SplitInTwo(b, id, inAt, way.sqrMagnitude > 0.5f ? way : inN * -1f, Math.Clamp(cc / 150f, 0.6f, 1.6f), pellets ? "a shotgun" : "bullets", now);
            return;
        }
        // (96) torn off whole at his neck instead, the top of his spine pulled out with it (FlowCore.Spine.cs)
        if (kind == HeadBreak.Burst && (pellets || blast) && b.Head != null && SpineTears(b, id, h, at, way, cc, pellets, blast, now)) return;
        if (kind == 0) ShotCaves(crushed);
        // where a shot went in the skull is driven in a little (a 9 mm ~1 cm, an AK ~2)
        void ShotCaves(bool deep)
        {
            if (into <= 0f || b.Head == null || CaveK <= 0f) return;
            if (ownHoles) { headShotsHoledSinceLog++; return; }      // (99: a hole of ours there instead, where it went in)
            float size = 0.5f + 0.5f * CaveK, d = deep ? (pellets ? 0.075f : 0.070f) + 0.015f * Rand() : Math.Clamp(0.008f + into * 0.0006f, 0.010f, pellets || blast ? 0.045f : 0.036f);
            if (CaveIn(b, id, b.Head, inAt, inN, d * size, deep ? (pellets ? 0.075f : 0.060f) : 0.024f + Math.Min(0.026f, into * 0.0006f), pellets ? "pellets" : blast ? "a blast" : "a bullet") && deep) CrushLook(b, id, inAt, inN, now);
        }
        if (kind == 0 || b.Head == null) return;
        HeadFrame(b, b.Head, out Vector3 mid, out _, out Vector3 up, out Vector3 fwd);
        // it breaks where it was hit: a bullet's way out, the side a shotgun or a blast caught
        Vector3 e = Unit(at - mid), sn;
        if (h.Done == 0 && Settings.Gore(Settings.HeadFlower) && Rand() < (kind == HeadBreak.Burst ? (ownHoles && !pellets && !blast ? 0.45f : 0.30f) : rifle ? 0.35f : 0.15f))
        {
            kind = HeadBreak.Split;
            sn = Opens(up, fwd, e);
            at = mid;
        }
        else if (kind == HeadBreak.Burst) { sn = Unit(e + up * 0.30f + RandomDir() * 0.10f); at = mid - sn * 0.022f; }
        else { sn = Unit(way + up * 0.15f + RandomDir() * 0.10f); at = mid + sn * 0.020f; }
        var holes = new List<(Vector3, float)>();
        foreach (var w in burstBuf) if (w.Head) holes.Add((w.P, MathF.Pow(w.Cc * 1e-6f / 2.09f, 1f / 3f)));
        BreakHead(b, id, kind, at, sn, way, Math.Clamp(cc / 150f, 0.6f, 1.6f), pellets ? "a shotgun" : blast ? "an explosion" : rifle ? "rifle bullets" : "bullets", now, holes);
    }

    private void HeadBlows(float now)
    {
        if (skullHits.Count == 0) return;
        var own = OwnBody();
        foreach (var q in skullHits)
        {
            skullBlowsSinceLog++;
            skullBlowMost = Math.Max(skullBlowMost, q.J);
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var inj = b.Injuries;
                if (inj == null || inj.Pointer != q.Inj) continue;
                var head = b.Head;
                if (head == null) break;
                int id = b.Id;
                HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out Vector3 fwd);
                // (the game's point may be the head's own space)
                Vector3 site = q.Site, alt = head.transform.TransformPoint(q.Site);
                if ((alt - hc).sqrMagnitude < (site - hc).sqrMagnitude) site = alt;
                if ((site - hc).sqrMagnitude > 0.09f) site = hc + fwd * 0.09f;
                var way = Unit(hc - site);
                // (86: an axe's or a sword's blow is booked by the game as a blow on the skull too: it dented, caved in and cracked his
                // head like a hammer. Owner: "the axe seems to frequently cause blunt damage and ends up cracking his head open". A blade
                // cuts: its gash, FlowCore.Open.Gash.cs; deep chops add up in PartCut)
                if (BladeInHand() && !q.Other)
                {
                    bladeSkullBlowsSinceLog++;
                    if (q.J > 9f && TeethK > 0f && MouthAt(b, out Vector3 bm, out Vector3 bf, now) && (site - bm).magnitude < 0.06f)
                        KnockTeeth(b, id, bm, bf, bf * 0.4f + way * 0.5f, q.J / 20f, now, "a blade across the mouth");
                    if (Settings.DebugLog.Value && headHitLogs < 120) { headHitLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s skull struck by a blade: {q.J:0} J -> it cuts, no dent"); }
                    try { AxeOnHead(b, id, head, HeadOf(id), hc, up, fwd, site, way, q.J, now); }      // (176: FlowCore.Heads.Axe.cs)
                    catch (Exception e) { if (axeLogs++ < 80) Plugin.L.LogWarning($"Sanguine: an axe on a head: {e.Message}"); }
                    break;
                }
                float k = HeadsK;
                var h = HeadOf(id);
                if (q.J > 25f) h.BlowAt = now;
                // (91) a blow on his jaw: it may tear loose (that blow is spent on it); it hurts his skull less
                if (JawBlow(b, id, site, way, q.J, now, out float jawS)) { if (rims.Count > 0) BloodyRims(site, q.J * 0.3f); break; }
                HeadBreak kind = 0;
                if (k > 0f && !(now - h.BrokeAt < 0.3f && now >= h.BrokeAt))          // (the blow that broke it may be told twice)
                {
                    // never the first one, however hard: a sledgehammer (240-350 J) needs two or three, lighter things more
                    h.Hurt += Math.Min(q.J / 450f, 0.34f + q.J / 1900f) * k * (1f - 0.8f * jawS);
                    if (q.J > 25f) h.Blows++;
                    if (h.Hurt >= 1f && q.J > 25f && (h.Blows >= 2 || k >= 2f)) kind = h.Done > 0 ? HeadBreak.Burst : Settings.Gore(Settings.HeadFlower) && Rand() < 0.45f ? HeadBreak.Split : HeadBreak.Blown;
                }
                // what it does when it gives way: caves in (more), splits in two (half of it flopping open) or is smashed open
                // (owner: a sledgehammer always ended in a split; "it should be able to either split or smash it")
                int how = kind != 0 ? BlowGivesWay(h) : -1;
                bool crushed = how == 0, inTwo = how == 1;
                if (crushed) kind = 0;
                if (Settings.DebugLog.Value && headHitLogs < 120)
                {
                    headHitLogs++;
                    Plugin.L.LogInfo($"Sanguine: body {id}'s skull struck: {q.J:0} J (of {q.Brought:0}), {(site - hc).magnitude * 100f:0} cm from its middle; skull at {h.Hurt * 100f:0}% of giving way -> {(inTwo ? $"IT SPLITS IN TWO (crushed in {h.Crushed}x before)" : crushed ? $"it caves in ({h.Crushed}x now)" : kind == 0 ? "it holds" : $"SMASHED OPEN: {kind} (crushed in {h.Crushed}x before)")}");
                }
                if (inTwo)
                {
                    SplitInTwo(b, id, site, way, Math.Clamp(q.J / 260f, 0.6f, 1.6f), $"a blow of {q.J:0} J", now);
                    break;
                }
                if (q.J > 9f && TeethK > 0f && MouthAt(b, out Vector3 mouth, out Vector3 f, now) && (site - mouth).magnitude < 0.085f)
                    KnockTeeth(b, id, mouth, f, f * 0.4f + way * 0.5f, q.J / 14f, now, "a blow on the mouth");
                if (kind == 0 && k > 0f && q.J > 60f)
                {
                    HeadBlood(site, way * -1f, 0.7f, (int)(q.J / 14f), now);
                    GoreSound(GoreMix.Kind.Crunch, site, Math.Clamp(0.35f + q.J / 450f, 0.4f, 1f), q.J > 200f ? 0.9f : 1.05f);
                }
                if (rims.Count > 0) BloodyRims(site, q.J * 0.3f);
                // it is dented where it was struck: 2.4 cm by 100 J, 6.5 cm by 270 J, farther with every one after
                // (88: each crush after the first goes 1.2 cm deeper and 1 cm wider than the one before)
                if (kind == 0 && (q.J > 45f || crushed) && CaveIn(b, id, head, site, way * -1f, (crushed ? (0.080f + 0.012f * Math.Min(h.Crushed - 1, 5) + 0.015f * Rand()) * Math.Clamp(0.45f + q.J / 250f, 0.55f, 1f) : Math.Clamp(q.J * 0.00024f, 0.008f, 0.068f)) * (0.5f + 0.5f * CaveK),
                                                 crushed ? Math.Min(0.072f + 0.010f * h.Crushed, 0.125f) : 0.040f + Math.Min(0.020f, q.J * 0.00008f), $"a blow of {q.J:0} J") && crushed) CrushLook(b, id, site, way * -1f, now);
                if (kind == 0) LodgeBlunt(b, id, head, site, hc, way, q.J, now);
                else if (kind == HeadBreak.Split) BreakHead(b, id, kind, hc, Opens(up, fwd, way * -1f), Unit(way + up * 0.3f), Math.Clamp(q.J / 260f, 0.6f, 1.6f), $"a blow of {q.J:0} J", now);
                else
                {
                    // the side that was struck caves in, and bursts out round it
                    var side = Unit(way * -1f + up * 0.35f);
                    BreakHead(b, id, kind, hc + up * 0.02f + side * 0.022f, side, Unit(way * 0.45f + side * 0.5f + up * 0.45f), Math.Clamp(q.J / 260f, 0.6f, 1.6f), $"a blow of {q.J:0} J", now);
                }
                break;
            }
        }
        skullHits.Clear();
    }

    // the way a head opens when it splits: up, and to the side that was hit (hit: from its middle to there); from
    // behind it is his face that opens
    private Vector3 Opens(Vector3 up, Vector3 fwd, Vector3 hit) => Unit(up * 0.75f + Unit(Dot(hit, fwd) < -0.3f ? fwd : hit) * 0.65f + RandomDir() * 0.10f);

    // A blade stopped part-way through his head (WatchCuts): an axe's cuts add up until it splits. (All heavy
    // ones once went on through: the cut that made, right beside the game's own, hid the empty skull a katana leaves.)
    private void PartCut(RagdollBody b, HitZone head, int id, CutBody.Slice c, float now)
    {
        float k = HeadsK;
        if (k <= 0f || headsBroken || !c.Melee934) return;
        var h = HeadOf(id);
        if (!h.PartCuts.TryGetValue(c.Id, out float seen)) { h.PartCuts[c.Id] = now; return; }
        if (seen >= 0f && now - seen < 0.2f) return;         // (the swing may finish it by itself)
        // (CutShare only ever read 0: so counted)
        float share = c.CutShare;
        if (c.Count > 0) share = Math.Max(share, c.CutCount / (float)c.Count);
        if (seen < 0f && share < -1f - seen + 0.1f) return;  // (counted already, and no deeper since)
        h.PartCuts[c.Id] = -1f - share;
        // (through his neck it is his head coming off, not splitting)
        HeadFrame(b, head, out Vector3 mid, out _, out Vector3 up, out Vector3 fwd);
        SlicePlane(c, head, out Vector3 sp, out Vector3 sn);
        if (c.Neck969 || MathF.Abs(Dot(sp - mid, sn)) > 0.085f) return;
        float mass = 0f;
        string name = "a blade";
        bool heavy = false;
        try
        {
            var p = MeleeInHand();
            if (p != null)
            {
                mass = p.Mass;
                name = p.Name;
                var m = p.Model;
                heavy = m == WeaponModel.Axe;
            }
        }
        catch { }
        bool goes = false;
        if (heavy && share > 0.08f)
        {
            // (86: three deep chops or so; two went for a side of his head too often, owner)
            // (176: its blows are counted as they land now, FlowCore.Heads.Axe.cs; a deep one counts a little more)
            if (axeHeads.TryGetValue(id, out var ah) && ah.Body == b.Pointer) { ah.Hurt += 0.12f * Math.Min(share, 1f) * k; axeHeads[id] = ah; }
        }
        if (Settings.DebugLog.Value && headHitLogs < 120)
        {
            headHitLogs++;
            Plugin.L.LogInfo($"Sanguine: body {id}'s head cut {share * 100f:0}% through by {name} ({mass:0.##} kg); skull at {h.Hurt * 100f:0}% of giving way -> {(goes ? "that side comes off" : heavy ? "it holds" : "the game's cut, left as it is")}");
        }
        if (!goes) return;
        // the side without the neck
        if (Dot(mid - up * 0.12f - sp, sn) > 0f) sn = sn * -1f;
        if (h.Done > 0) BreakHead(b, id, HeadBreak.Burst, sp - sn * 0.012f, sn, Unit(sn + up * 0.5f), 0.8f, name, now);
        // (a blade takes that side off along its cut; it doesn't open like a flower, owner)
        else BreakHead(b, id, HeadBreak.Blown, sp - sn * 0.004f, sn, Unit(sn + up * 0.4f), 0.7f, name, now);
    }

    // its plane may be the world's or the part's own: the reading nearer the part
    private static void SlicePlane(CutBody.Slice c, HitZone part, out Vector3 p, out Vector3 n)
    {
        var t = part.transform;
        Vector3 at = t.position, pw = c.P, pl = t.TransformPoint(c.P);
        bool world = (pw - at).sqrMagnitude <= (pl - at).sqrMagnitude;
        p = world ? pw : pl;
        n = Unit(world ? (Vector3)c.N : (Vector3)t.TransformDirection(c.N));
    }

    // ================================================================ breaking one

    private void HeadFrame(RagdollBody b, HitZone head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd)
    {
        BrainPose(b, head, out Vector3 at, out right, out up, out fwd);
        hc = at - up * 0.03f;
    }

    private void BreakHead(RagdollBody b, int id, HeadBreak kind, Vector3 p, Vector3 n, Vector3 dir, float hard, string why, float now, List<(Vector3 P, float R)> holes = null, bool neck = false, bool hinge = false, bool flat = false, int breaks = 2)
    {
        if (!Settings.GoreOn) return;
        var h = HeadOf(id);
        if (h.Off) return;
        if (flat) { neck = true; hinge = false; }
        if (hinge && (h.Done > 0 || neck)) hinge = false;
        // (what still stands of an open one can go bit by bit; broken off twice already, the rest of it goes down to his jaw:
        // broken on and on, the game drew his head caved right in under it, and our rim stood in the air: owner, "skin will float")
        if (!neck && kind == HeadBreak.Burst && h.Done > 0 && HeadRimBreaks(id) >= breaks) neck = true;      // (177: an axe takes it off in more, smaller pieces)
        if (!neck && (int)kind <= h.Done && !(kind == HeadBreak.Burst && StillStands(id))) return;
        foreach (var j in headJobs) if (j.Id == id) return;
        var head = b.Head;
        if (head == null) return;
        if (neck) { kind = HeadBreak.Burst; h.Off = true; headsOffSinceLog++; }
        h.Done = Math.Max(h.Done, (int)kind);
        h.Hurt = 0f;
        h.BrokeAt = now;
        HeadFrame(b, head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd);
        if (dir.sqrMagnitude < 0.5f) dir = up;
        bool alive = false, whole = false;
        try { alive = !b.Dead; } catch { }
        LetLooseOf(id);                                      // (what stuck in it comes free)

        if (hinge)
        {
            h.Hinged = true;                                 // (88: its caved-in gore stays: cut along the split once it is made, HangHalf)
            // (the brain stays in it, cut in two with it by the game's cut: FlowCore.Organs.Halves.cs; half of it goes with the
            // half that flops open, and slides out of it)
            int bits = Settings.Gore(Settings.FleshChunks) > 0f ? (int)(7 * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks))) : 0;
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            for (int i = 0; i < bits; i++)
            {
                float f = Rand();
                var side = RandomDir();
                var v = (n * (0.4f + 0.8f * Rand()) + side * 0.4f + Vector3.up * (0.3f + 0.4f * Rand())) * ((0.6f + 0.4f * hard) * far);
                Throw(p + side * 0.04f, v, 0.006f + 0.010f * Rand() * Rand(), f < 0.3f ? (byte)2 : f < 0.7f ? (byte)1 : (byte)0, b.Pointer, id, now);
            }
            HeadBlood(p + up * 0.02f, Unit(n + up * 0.5f), 0.8f, (int)(55f * hard), now);
        }
        else if (flat)
        {
            // (111) squashed flat under a machine: brain, skull and scalp squeezed out all round between the plates, flat (FlowCore.Press.cs)
            SqueezeHead(b, id, hc, n, hard, now);
        }
        else if (why == "acid")
        {
            // (176) eaten away (FlowCore.Acid.cs): nothing is thrown about; his brain is gone with it
            var s = InsidesOf(id, out _);
            s.Wear[0] = 1f; s.Taken |= 1;
            StrengthLink.TakeBrain(id);
            HeadBlood(hc, up, 0.3f, 14, now);
        }
        else
        {
            var s = InsidesOf(id, out _);
            bool had = !s.Has(OrganKind.Brain) && !StrengthLink.HasBrain(id), organs = OrgansOn && organMeshes[0] != null;
            var way = kind == HeadBreak.Burst ? Unit(dir * 0.5f + up * 0.6f) : dir;
            if (kind != HeadBreak.Burst && had && organs && Rand() < (s.Wear[0] < 1f ? 0.65f : 0.35f) + (kind == HeadBreak.Split ? 0.15f : 0f))
            {
                // in one piece, when the head is open (BrainFlops). Off the list now: else the cut would halve it
                whole = true;
                s.Wear[0] = Math.Min(s.Wear[0], 0.9f);
                s.Taken |= 1;
                StrengthLink.TakeBrain(id);
            }
            else
            {
                // it goes with it, in bits (before the cuts: the same)
                s.Wear[0] = 1f;
                if (!TakeBrain(b, way, hard, true, why)) s.Taken |= 1;
            }
            JellyBurst(b, id, h, hc, up, way, kind == HeadBreak.Burst, had && !whole, hard, now);
            int bits = Settings.Gore(Settings.FleshChunks) > 0f ? (int)((kind == HeadBreak.Burst ? 30 : kind == HeadBreak.Split ? 14 : 18) * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks))) : 0;
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            for (int i = 0; i < bits; i++)
            {
                float f = Rand();
                var side = RandomDir();
                var v = (way * (0.5f + 1.5f * Rand()) + side * (kind == HeadBreak.Burst ? 1.3f : 0.6f) + Vector3.up * (0.3f + 0.6f * Rand())) * ((0.7f + 0.5f * hard) * far);
                Throw(hc + up * 0.05f + side * 0.05f, v, 0.007f + 0.014f * Rand() * Rand(), f < 0.16f ? (byte)2 : f < 0.55f ? (byte)1 : (byte)0, b.Pointer, id, now);
            }
            HeadBlood(hc + up * 0.03f, way, kind == HeadBreak.Burst ? 1.1f : 0.5f, (int)((kind == HeadBreak.Burst ? 75f : 45f) * hard), now);
            if (BlastSprayK > 0f) Cloud(hc + up * 0.04f, way, 3.5f * BlastSprayK, 1f, 0.6f, now);
            // (106) his brain went with it in bits: much more of it about (owner: "when his head is destroyed and his brain is too, there
            // should be more brain matter to make it more brutal"): lumps of it of every size, a few big ones, flung wide and low, some
            // still on strings to what is left of his head, smaller ones left lying round the stump
            if (had && !whole && bits > 0) BrainMatter(b, id, head, hc, up, way, kind == HeadBreak.Burst, hard, far, now);
        }
        try { var inj = b.Injuries; if (inj != null) inj.BluntSkull(BoneStage.Failed, 1f); } catch { }
        if (flat || why == "acid") { }                       // (its own sounds: SqueezeHead)
        else if (ShotNow(b, now)) GoreSound(GoreMix.Kind.Blast, hc, 1.2f, kind == HeadBreak.Burst ? 0.94f : 1.05f);
        else GoreSound(GoreMix.Kind.Burst, hc, 1.15f, kind == HeadBreak.Burst ? 0.92f : 1.04f);
        // opening like a flower: skin and bone tear on for a moment (and a head split in two as it falls open)
        if (kind == HeadBreak.Split) GoreSoundLater(0.16f, GoreMix.Kind.Pull, hc, 0.9f, 0.75f);
        if (hinge) { GoreSound(GoreMix.Kind.Cave, hc, 1.0f, 0.9f); GoreSoundLater(0.22f, GoreMix.Kind.Pull, hc, 0.95f, 0.7f); }
        NoteBleeding(hc);
        if (TeethK > 0f && MouthAt(b, out Vector3 mouth, out Vector3 mf, now))
            KnockTeeth(b, id, mouth, mf, mf + dir * 0.6f, why == "acid" ? 3f : kind == HeadBreak.Burst ? 9f + 8f * Rand() : hinge ? 2f : 3f, now, null);
        headJobs.Add(new HeadJob { B = b, Head = head, Id = id, Kind = kind, P = p, N = n, Dir = dir, Hard = hard, Alive = alive, Whole = whole, Wounds = holes, Neck = neck, Hinge = hinge, Flat = flat, Since = why.StartsWith("the fall", StringComparison.Ordinal) || why.StartsWith("the train", StringComparison.Ordinal) ? now : 0f, Why = why + (alive ? "" : "; dead already") });
    }

    private int headsOffSinceLog;
    private readonly List<(RagdollBody B, int Id)> neckAsks = new();

    // how often our own rim on his head has been broken off farther
    private int HeadRimBreaks(int id)
    {
        int most = 0;
        foreach (var r in rims) if (r.Id == id && r.Zone == null && !r.Wound && r.Breaks != null) most = Math.Max(most, r.Breaks.Count);
        return most;
    }
    private TornRim HeadRimOf(int id)
    {
        foreach (var r in rims) if (r.Id == id && r.Zone == null && !r.Wound && r.Src != null) return r;
        return null;
    }

    // the game drew what stands of his head caved right in, past what can be undone (SmoothWounds): it goes down to his jaw
    private void HeadsGoingOff(float now)
    {
        for (int i = neckAsks.Count - 1; i >= 0; i--)
        {
            var (b, id) = neckAsks[i];
            bool busy = false;
            foreach (var j in headJobs) if (j.Id == id) busy = true;
            if (busy && b != null && !b.WasCollected) continue;          // (once what it is doing now is done)
            neckAsks.RemoveAt(i);
            if (b == null || b.WasCollected || b.Id != id || b.Head == null) continue;
            if (headStates.TryGetValue(id, out var h) && h.Off) continue;
            HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
            BreakHead(b, id, HeadBreak.Burst, hc - up * 0.04f, up, up, 0.9f, "the game caving in what stood of it", now, null, true);
        }
    }

    private void UpdateHeads(float now)
    {
        UpdateGoreSounds(now);
        if (headsBroken) { skullHits.Clear(); shotLines.Clear(); return; }
        ShootRims(now);                                      // (125) shots into what stands of a torn head (FlowCore.Heads.Shot.cs)
        ShootRimMarks(now);                                  // (139) .. and where the game's own rounds hit its collider
        UpdateRimCols();
        try
        {
            HeadBlows(now);
            HeadsGoingOff(now);
            if (hinges.Count > 0) StepHinges(now);
            KeepCaves(now);
            for (int i = headJobs.Count - 1; i >= 0; i--)
                if (Time.frameCount >= headJobs[i].NextFrame && StepJob(headJobs[i], now)) headJobs.RemoveAt(i);
            SpitTeeth(now);
        }
        catch (Exception e) { skullHits.Clear(); HeadsFail(e); }
    }

    // one cut every other frame, then the pieces fly; true = done
    private bool StepJob(HeadJob j, float now)
    {
        if (j.B == null || j.B.WasCollected || j.Head == null || j.Head.WasCollected || j.B.Id != j.Id) return true;
        // (151: a head still flying along at 30 m/s was cut 10-15 cm beside where we looked for it: "stays cut flat")
        if (j.Stage == 0 && j.Since > 0f && StillFast(j.Head.Body, j.Since, now, j.Why.StartsWith("the train", StringComparison.Ordinal) ? 1.8f : 0.35f)) { j.NextFrame = Time.frameCount + 1; return false; }
        j.NextFrame = Time.frameCount + 2;
        HeadFrame(j.B, j.Head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd);
        int stage = j.Stage++;
        if (stage == 0)
        {
            string hit = $"{Side(Dot(j.N, fwd), "front", "back")} {Side(Dot(j.N, right), "right", "left")} {Side(Dot(j.N, up), "top", "bottom")}";
            if (j.Neck && j.Flat)
            {
                // (111: squashed flat by a machine: all of it goes, his jaw too, as low and level as misses his trunk)
                j.N = up;
                j.P = hc - up * 0.085f;
                hit = "all of it, crushed flat";
            }
            else if (j.Neck)
            {
                // (all that is left of it above his jaw goes: a cut as low as misses his neck, a little along the shot)
                var side = j.Dir - up * Dot(j.Dir, up);
                j.N = Unit(up + (side.sqrMagnitude > 1e-4f ? Unit(side) * 0.18f : default));
                j.P = hc - up * 0.04f;
                hit = "down to his jaw";
            }
            else if (!j.Hinge)
            {
                j.Torn = Retear(j, j.P, j.N, now);
                if (j.Torn != null) { j.Made = 1; j.Words = $"facing {hit}: no new cut, what stood of it broken off farther"; return false; }
            }
            BestCut(j, hc, right, up, fwd, out Vector3 cp, out Vector3 cn);
            j.Words = $"{(j.Neck ? "what was left of it shot off" : j.Hinge ? "split" : "facing")} {hit}; the game's cut {MathF.Acos(Math.Clamp(Dot(cn, j.N), -1f, 1f)) * 57.3f:0} degrees off that to miss his trunk, {Dot(cp - hc, cn) * 100f:0.0} cm from the middle";
            var before = new HashSet<IntPtr>();
            { int k = 0; for (var q = j.Head.Piece; q != null && k < 16; q = q.Next, k++) if (q.Body != null) before.Add(q.Body.Pointer); }
            SlicesNow(j.B);
            // (the half that is cut off falls open from it at once, where else it went its own way: FlowCore.Heads.Hinge.cs)
            j.Made += ChopHead(j, cp, cn, j.Hinge ? up * -1f : MathF.Abs(Dot(cn, up)) > 0.8f ? fwd * -1f : up * -1f, 0.13f, true);
            // (151: where the game really cut)
            if (j.Made > 0 && NewCutPlane(j.B, cp, cn, out Vector3 gp, out Vector3 gn))
            {
                if ((gp - cp).magnitude > 0.012f || Dot(gn, cn) < 0.9976f) { planesMovedSinceLog++; j.Words += $"; it cut {(gp - cp).magnitude * 100f:0.0} cm and {MathF.Acos(Math.Clamp(Dot(gn, cn), -1f, 1f)) * 57.3f:0} degrees off that"; }
                cp = gp; cn = gn;
            }
            if (j.Made > 0 && j.Hinge) HangHalf(j, cp, ref cn, hc, up, now);
            if (j.Made > 0)
            {
                // (a split in two is torn just where the game cut it: the half beyond is still there)
                j.Torn = j.Hinge ? TearLater(j, cp, cn, cp, cn, now) : TearLater(j, cp, cn, j.P, j.N, now);
                // (down to his jaw: a torn neck over all of the cut, and everything of ours up there goes when it shows)
                if (j.Torn != null && j.Neck) { j.Torn.Old = HeadRimOf(j.Id); j.Torn.Neck = true; }
                if (j.Torn != null && j.Hinge) j.Torn.Hinge = true;
                if (j.Torn != null) j.Torn.Before = before;
            }
            return false;
        }
        if (j.Torn != null && !j.Torn.Done && stage < 90) return false;      // (until the game has it in its mesh and its torn rim is worked out)
        if (!j.Hinge && j.Why != "acid" && (j.Torn == null || !j.Torn.Vanished)) FlingPieces(j, hc, j.Kind == HeadBreak.Split ? 0.55f : (j.Kind == HeadBreak.Burst ? 2.6f : 2.2f) * j.Hard);
        if (j.Whole) BrainFlops(j, now);
        if (j.Made == 0) headsUncutSinceLog++;
        else if (j.Hinge) { }
        else if (j.Kind == HeadBreak.Split) headsSplitSinceLog++;
        else if (j.Kind == HeadBreak.Blown) headsBlownSinceLog++;
        else headsBurstSinceLog++;
        // (the game sees to it when it is told the brain is gone; without organs falling out nobody tells it)
        try { if (!j.B.Dead) j.B.Kill(); } catch { }
        if (headBreakLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: body {j.Id}'s head {(j.Hinge ? "split in two" : j.Kind == HeadBreak.Split ? "split" : j.Kind == HeadBreak.Blown ? j.Whole ? "broken open, the brain whole," : "broken open" : "burst")} by {j.Why}: {j.Made} cuts made, it is in {HeadPieces(j.Head)} pieces{(j.Torn == null ? "" : j.Torn.Vanished ? ", the blown-off part put away" : ", the blown-off part still there")} ({j.Words})");
        return true;
    }

    // the brain out of the open side, pushed out by the hit
    private void BrainFlops(HeadJob j, float now)
    {
        j.Whole = false;
        Transform part = j.Head.transform;
        Vector3 p = j.P, n = j.N;
        if (j.Torn != null && j.Torn.StumpBone != null)
        {
            part = j.Torn.StumpBone;
            p = part.TransformPoint(j.Torn.OutP);
            n = part.TransformDirection(j.Torn.OutN);
        }
        n = Unit(n);
        organAsks.Add(new OrganAsk
        {
            B = j.B, Body = j.B.Pointer, Id = j.Id, Kind = OrganKind.Brain, At = now, Since = now, Part = part,
            LocP = part.InverseTransformPoint(p), LocN = (Vector3)part.InverseTransformPoint(p + n * 0.1f) - part.InverseTransformPoint(p),
            Hole = 0.082f, Curve = 0.088f, Push = 0.3f + 0.35f * j.Hard, Why = "his head broken open"
        });
    }

    // The game carries a cut's plane on through everything in one piece with his head, however far down: an upright one
    // slit him open to the crotch (owner's capture). So it is tipped, as little as it takes, until his neck, shoulders
    // and trunk all lie on the side that stays, as he is built and as he lies now.
    private static readonly (float Down, float Wide, float Deep)[] trunkRings = { (0.12f, 0.065f, 0.065f), (0.20f, 0.17f, 0.09f), (0.26f, 0.22f, 0.12f), (0.50f, 0.19f, 0.14f), (0.85f, 0.19f, 0.13f) };
    private static int TrunkLies(RagdollBody b, Vector3 hc, Span<Vector3> lies)
    {
        int parts = 0;
        try
        {
            Vector3 chest = b.Chest.Body.worldCenterOfMass, pelvis = b.Pelvis.worldCenterOfMass;
            if (IsFiniteV(chest) && (chest - hc).magnitude < 1f) { lies[parts++] = chest; lies[parts++] = Vector3.Lerp(chest, hc, 0.45f); }
            if (IsFiniteV(pelvis) && (pelvis - hc).magnitude < 1.6f) { lies[parts++] = pelvis; if (parts > 2) lies[parts++] = (chest + pelvis) * 0.5f; }
        }
        catch { }
        return parts;
    }
    // how far his trunk reaches past the plane (p, m); under -1 cm: the cut misses it
    private static float TrunkPast(Vector3 p, Vector3 m, Vector3 hc, Vector3 right, Vector3 up, Vector3 fwd, Span<Vector3> lies, int parts)
    {
        float mr = Dot(m, right), mu = Dot(m, up), mf = Dot(m, fwd), off = Dot(hc - p, m), far = float.MinValue;
        foreach (var (down, wide, deep) in trunkRings) far = Math.Max(far, off - down * mu + MathF.Sqrt(mr * mr * wide * wide + mf * mf * deep * deep));
        for (int k = 0; k < parts; k++) far = Math.Max(far, Dot(lies[k] - p, m) + (k == 1 ? 0.07f : 0.15f));
        return far;
    }

    private static string Side(float x, string plus, string minus) => x > 0.35f ? plus : x < -0.35f ? minus : "-";

    // The game's flat cut for a break at (j.P, j.N): it has to miss his trunk, take off as much of what is to go as it
    // can (and of what was shot to bits: the game's wounds there are big smooth craters), and no more than it must: that
    // is put back by our own skin and skull (TornHead).
    private static void BestCut(HeadJob j, Vector3 hc, Vector3 right, Vector3 up, Vector3 fwd, out Vector3 p, out Vector3 n)
    {
        Span<Vector3> lies = stackalloc Vector3[4];
        int parts = TrunkLies(j.B, hc, lies);
        var away = parts > 0 ? Unit(hc - lies[0]) : up;
        bool split = j.Kind == HeadBreak.Split || j.Hinge;
        // (a flower: the cut well below the middle, so all the top opens; in two: as near the middle and as upright as his trunk lets it)
        float want = j.Hinge ? Math.Clamp(Dot(j.P - hc, j.N), -0.03f, 0.045f) : -0.036f, offW = j.Hinge ? 600f : 900f;
        int offs = j.Hinge ? 11 : 8;                         // (the top of his skull: up to 4.8 cm above the middle)
        const int Many = 90;
        Span<Vector3> at = stackalloc Vector3[Many];
        Span<float> cost = stackalloc float[Many];           // (> 0: should go, else should stay)
        for (int i = 0; i < Many; i++)
        {
            float y = 1f - 2f * (i + 0.5f) / Many, r = MathF.Sqrt(1f - y * y), a = i * 2.3999632f;
            at[i] = hc + right * (0.100f * r * MathF.Cos(a)) + fwd * (0.108f * r * MathF.Sin(a)) + up * (0.118f * y);
            bool goes = split || Dot(at[i] - j.P, j.N) > 0f;
            cost[i] = goes ? 3f : -0.35f;
            if (j.Wounds != null) foreach (var w in j.Wounds) if (w.R > 0.018f && (at[i] - w.P).magnitude < w.R + 0.012f) cost[i] = Math.Max(cost[i], 1.5f);
        }
        float least = float.MaxValue;
        p = j.P;
        n = up;
        for (int way = 0; way < 3; way++)
        {
            var to = way == 0 ? up : way == 1 ? Unit(up + away) : away;
            for (int i = 0; i <= 14; i++)
            {
                var m = Unit(Vector3.Lerp(j.N, to, i / 14f));
                for (int k = 0; k <= offs; k++)
                {
                    float off = -0.072f + 0.012f * k;
                    var q = hc + m * off;
                    if (TrunkPast(q, m, hc, right, up, fwd, lies, parts) >= -0.01f) continue;
                    float sum = split ? 40f * MathF.Acos(Math.Clamp(Dot(m, j.N), -1f, 1f)) + offW * MathF.Abs(off - want) : 0f;
                    if (!split) for (int s = 0; s < Many; s++) { bool gone = Dot(at[s] - q, m) > 0f; if (cost[s] > 0f ? !gone : gone) sum += MathF.Abs(cost[s]); }
                    if (sum < least) { least = sum; p = q; n = m; }
                }
            }
        }
        if (least < float.MaxValue) return;
        p = hc - up * 0.02f;
        n = OffHisTrunk(j.B, p, j.N, hc, right, up, fwd);
    }

    private static Vector3 OffHisTrunk(RagdollBody b, Vector3 p, Vector3 n, Vector3 hc, Vector3 right, Vector3 up, Vector3 fwd)
    {
        Span<Vector3> lies = stackalloc Vector3[4];
        int parts = TrunkLies(b, hc, lies);
        Vector3 away = parts > 0 ? Unit(hc - lies[0]) : up, best = up;
        float least = float.MaxValue;
        for (int way = 0; way < 3; way++)
        {
            var to = way == 0 ? up : way == 1 ? Unit(up + away) : away;
            for (int i = 0; i <= 14; i++)
            {
                var m = Unit(Vector3.Lerp(n, to, i / 14f));
                float far = TrunkPast(p, m, hc, right, up, fwd, lies, parts);
                if (far < -0.01f) return m;
                if (far < least) { least = far; best = m; }
            }
        }
        return best;
    }

    // the cut-off pieces away from the middle, the way the hit went
    private void FlingPieces(HeadJob j, Vector3 hc, float hard)
    {
        int k = 0;
        for (var q = j.Head.Piece; q != null && k < 12; q = q.Next, k++)
        {
            var rb = q.Body;
            if (rb == null) continue;
            Vector3 from = (Vector3)rb.worldCenterOfMass - hc;
            if (!IsFiniteV(from) || from.magnitude > 0.4f) continue;
            var v = (Unit(from + RandomDir() * 0.03f) * 0.7f + j.Dir * 0.6f + Vector3.up * 0.45f) * (hard * (0.7f + 0.6f * Rand()));
            rb.AddForce(v, ForceMode.VelocityChange);
            rb.AddTorque(RandomDir() * (hard * 4f), ForceMode.VelocityChange);
        }
    }

    // blood thrown by a head giving way; wide: 0 a jet .. 1 all round
    // (106) his brain destroyed with his head: lumps of it (chunk kind 1) all over, on top of the bits of skull and meat
    private int brainMatterSinceLog, brainLumpsSinceLog;
    private void BrainMatter(RagdollBody b, int id, HitZone head, Vector3 hc, Vector3 up, Vector3 way, bool burst, float hard, float far, float now)
    {
        float k = Math.Min(1.8f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks));
        int lumps = (int)((burst ? 26f : 16f) * k * (0.85f + 0.3f * Rand()));
        var stump = head != null ? head.transform : null;
        int tied = 0;
        for (int i = 0; i < lumps; i++)
        {
            var side = RandomDir();
            float big = Rand();
            // (most small and many: a few the size of a plum; the big ones go less far)
            float size = big < 0.12f ? 0.018f + 0.012f * Rand() : big < 0.45f ? 0.009f + 0.007f * Rand() : 0.004f + 0.005f * Rand();
            float fly = (big < 0.12f ? 0.55f : 1f) * (0.4f + 1.4f * Rand());
            var v = (way * fly + side * (burst ? 1.1f : 0.7f) * Rand() + Vector3.up * (0.15f + 0.5f * Rand())) * ((0.7f + 0.4f * hard) * far);
            var c = Throw(hc + up * 0.04f + side * 0.04f, v, size, 1, b.Pointer, id, now);
            if (c != null) brainLumpsSinceLog++;
            // (a few hang on strings off what is left of his head: they stretch and snap)
            if (c != null && stump != null && tied < 4 && big < 0.45f && Rand() < 0.22f) { TetherChunk(stump, hc + side * 0.04f, c, now); tied++; }
        }
        // (and some dropped right round him, as if it slopped out)
        int slop = (int)((burst ? 9f : 6f) * k);
        for (int i = 0; i < slop; i++)
        {
            var side = RandomDir();
            var v = new Vector3(side.x, 0f, side.z) * (0.15f + 0.45f * Rand()) + Vector3.up * (0.1f * Rand());
            if (Throw(hc + side * 0.05f, v, 0.006f + 0.010f * Rand(), 1, b.Pointer, id, now) != null) brainLumpsSinceLog++;
        }
        brainMatterSinceLog++;
        if (Settings.DebugLog.Value && headLogs2++ < 16) Plugin.L.LogInfo($"Sanguine: body {id}'s brain destroyed with his head: {lumps + slop} lumps of it thrown ({tied} on strings to his stump)");
    }
    private int headLogs2;

    private void HeadBlood(Vector3 at, Vector3 dir, float wide, int want, float now)
    {
        if (now > blastRefillAt) { blastTokens = Math.Min(420f, blastTokens + (now - blastRefillAt) * 170f); blastRefillAt = now; }
        int n = (int)Math.Min(want, blastTokens);
        blastTokens -= n;
        for (int i = 0; i < n; i++)
        {
            var d = Unit(dir + RandomDir() * (0.25f + wide));
            bool big = Rand() < 0.3f;
            var v = d * (big ? 0.8f + 2.8f * Rand() : 1.5f + 5f * Rand() * Rand()) + Vector3.up * (0.2f + 0.9f * Rand());
            var p = at + d * 0.05f;
            float ml = big ? 0.2f + 0.5f * Rand() : 0.015f + 0.06f * Rand();
            blastSource = (blastSource + 1) & 0xFFFFF;
            if (Droplets.Launch(p, v, big ? 0.003f + 0.003f * Rand() : 0.0012f + 0.0014f * Rand(), big ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Spray, ml, 0x3E000000 + blastSource)) TrackDrop(p, v, ml);
        }
    }

    // ================================================================ the game's blade

    private GameObject bladeGo;
    private CutEdge blade;
    private bool bladeFailed;
    private static readonly List<Collider> ownOff = new();

    // One cut through his head: the blade is a rectangle in the plane (p, n) that arrives along `move` and ends
    // covering the whole cut. whole: the head itself (else the pieces already off it too). How many the game made.
    private int ChopHead(HeadJob j, Vector3 p, Vector3 n, Vector3 move, float half, bool whole)
    {
        headCutsSinceLog++;
        // (down to his jaw: what is left of his head was cut by this blade before. Told not to cut its own pieces, it cut nothing
        // ("that part only +0, anything +0"), and his head stood on, caved in past its middle, our rims on it: owner, 87)
        int made = Chop(j.B, j.Head.Body, p, n, move, half, whole, true, ref j.Words, -1f, j.Neck);
        if (made <= 0 && j.Neck) made = Chop(j.B, j.Head.Body, p - n * 0.015f, n, move, half, false, true, ref j.Words, -1f, true);      // (once more a little lower, its pieces too)
        return made;
    }
    // one: the body it is to cut; any: if that comes to nothing, whatever else the box meets; lead: how far its front edge ends up
    // past p (else half: a limb's blade stops just past his skin on the far side); own: it may cut what it cut before
    private int Chop(RagdollBody b, Rigidbody one, Vector3 p, Vector3 n, Vector3 move, float half, bool whole, bool any, ref string words, float lead = -1f, bool own = false)
    {
        if (!(lead > 0f)) lead = half;
        if (bladeFailed) return 0;
        ownChopAt = Time.time; ownChopBody = b.Pointer;        // (not a blade of the player's: FlowCore.Limbs.Clean.cs)
        OwnChopping = true;                                  // (96: the neck's toughness is for the player's blades, GameHooks.BoneCostPostfix)
        try
        {
            if (blade == null || bladeGo == null)
            {
                bladeGo = new GameObject("Sanguine blade") { layer = 2, hideFlags = HideFlags.HideAndDontSave };
                blade = new CutEdge(bladeGo.AddComponent(Il2CppType.Of<CutEdge>()).Pointer);
                blade.On = false;
                blade.Kerf = 0.006f;
                blade.MinSpeed = 0f;
                blade.Style = CutStyle.Chop;
            }
            Vector3 z = Unit(n), y = move * -1f;
            y = y - z * Dot(y, z);
            y = y.magnitude > 0.05f ? Unit(y) : Unit(Cross(z, MathF.Abs(z.y) < 0.9f ? Vector3.up : Vector3.right));
            var x = Cross(y, z);
            var shape = new Il2CppStructArray<UnityEngine.Vector2>(4);
            shape[0] = new UnityEngine.Vector2(-half, -lead); shape[1] = new UnityEngine.Vector2(half, -lead);
            shape[2] = new UnityEngine.Vector2(half, half); shape[3] = new UnityEngine.Vector2(-half, half);
            var sharp = new Il2CppStructArray<bool>(4);
            for (int i = 0; i < 4; i++) sharp[i] = true;
            blade.SetShape(shape, sharp);
            Matrix4x4 to = Frame(x, y, z, p), from = Frame(x, y, z, p + y * (lead + half + 0.05f));
            var cb = HumanoidCut.For(b);
            int before = CutCount(cb, b);
            blade.CutsOwnPieces1017 = !whole || own;
            // first only his head (arms and shoulders stay out of it), then whatever the box meets
            int made = 0;
            for (int go = whole && one != null ? 0 : 1; go < (any ? 2 : 1) && made <= 0; go++)
            {
                blade.OnlyBody1018 = go == 0 ? one : null;
                OwnCollidersOff();
                blade.On = true;
                try { blade.Sweep1008(from, to); }
                finally { blade.On = false; OwnCollidersOn(); blade.OnlyBody1018 = null; }
                cb = HumanoidCut.For(b);
                var inj = b.Injuries;
                for (int i = 0; i < 3; i++)
                {
                    if (cb != null) cb.Step();
                    if (inj != null) HumanoidSever.Step(inj);
                }
                Physics.SyncTransforms();
                made = CutCount(cb, b) - before;
                words += (words.Length > 0 ? ", " : "") + $"{(go == 0 ? "that part only" : whole ? "anything" : "its pieces")}{(own ? " (its own pieces too)" : "")} +{made}";
            }
            return Math.Max(0, made);
        }
        catch (Exception e)
        {
            bladeFailed = true;
            Plugin.L.LogWarning($"Sanguine: the game's blade can't cut here (heads and limbs only bleed and throw bits): {e}");
            return 0;
        }
        finally { OwnChopping = false; }
    }
    internal static bool OwnChopping;

    private static Matrix4x4 Frame(Vector3 x, Vector3 y, Vector3 z, Vector3 c)
    {
        Matrix4x4 m = default;
        m.m00 = x.x; m.m10 = x.y; m.m20 = x.z;
        m.m01 = y.x; m.m11 = y.y; m.m21 = y.z;
        m.m02 = z.x; m.m12 = z.y; m.m22 = z.z;
        m.m03 = c.x; m.m13 = c.y; m.m23 = c.z;
        m.m33 = 1f;
        return m;
    }

    // slices and parts come off
    private static int CutCount(CutBody cb, RagdollBody b)
    {
        int n = 0;
        try { var s = cb?.Slices; if (s != null) n = s.Count; } catch { }
        try { var sites = HumanoidSever.For(b)?.Sites; for (int i = 0; sites != null && i < sites.Count; i++) if (sites[i] != null && sites[i].Separated) n++; } catch { }
        return n;
    }

    // the player's own body is out of the blade's way for that one call (never the controller they walk with)
    private void OwnCollidersOff()
    {
        ownOff.Clear();
        var p = player;
        if (p == null || p.WasCollected) return;
        void One(Collider c)
        {
            try
            {
                if (c == null || c.WasCollected || !c.enabled || c.isTrigger || c.GetIl2CppType().Name == "CharacterController") return;
                c.enabled = false;
                ownOff.Add(c);
            }
            catch { }
        }
        void Body(RagdollBody pb)
        {
            if (pb == null || pb.WasCollected) return;
            var parts = pb.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++) { var z = parts[i]; if (z != null) One(z.Shape); }
        }
        try { var l = p.ownCols; for (int i = 0; l != null && i < l.Count; i++) One(l[i]); } catch { }
        try { var a = p.mineCols1004; for (int i = 0; a != null && i < a.Length; i++) { var l = a[i]; for (int q = 0; l != null && q < l.Count; q++) One(l[q]); } } catch { }
        try { var a = p.mineOwn1004; for (int i = 0; a != null && i < a.Length; i++) { var l = a[i]; for (int q = 0; l != null && q < l.Count; q++) One(l[q]); } } catch { }
        try { Body(p.mine); } catch { }
    }

    private static void OwnCollidersOn()
    {
        foreach (var c in ownOff) try { if (c != null && !c.WasCollected) c.enabled = true; } catch { }
        ownOff.Clear();
    }

    // ================================================================ teeth

    private bool MouthAt(RagdollBody b, out Vector3 m, out Vector3 f, float now)
    {
        if (!MouthFrame(b, out m, out f, out _, out _)) return false;
        m += f * (LipsOut(b, m, f, now) - 0.004f);
        return true;
    }

    private void KnockTeeth(RagdollBody b, int id, Vector3 mouth, Vector3 f, Vector3 way, float many, float now, string why)
    {
        var h = HeadOf(id);
        int n = Math.Min((int)(many * TeethK * (0.6f + 0.8f * Rand()) + Rand()), Math.Min(14, 32 - h.TeethGone));
        if (n <= 0) return;
        h.TeethGone += n;
        teethSinceLog += n;
        way = way.sqrMagnitude > 1e-4f ? Unit(way) : f;
        for (int i = 0; i < n; i++)
        {
            var v = (way * (0.5f + 1.3f * Rand()) + f * (0.4f * Rand()) + RandomDir() * 0.7f) * 1.2f + Vector3.up * (0.4f + 0.9f * Rand());
            Throw(mouth + RandomDir() * 0.012f, v, 0.0085f + 0.002f * Rand(), 3, b.Pointer, id, now);
        }
        if (why == null) return;                             // (his head is gone: nothing more to spit)
        HeadBlood(mouth, Unit(way + f * 0.5f), 0.4f, 6 + 2 * n, now);
        TickSound(mouth, 0.7f, 0.75f, now);
        if (h.TeethGone < 32) { h.SpitLeft = 1 + rng.Next(3); h.SpitAt = now + 0.9f + 1.6f * Rand(); }
        if (Settings.DebugLog.Value && headHitLogs < 60) { headHitLogs++; Plugin.L.LogInfo($"Sanguine: {why} knocks {n} teeth out of body {id} ({32 - h.TeethGone} left)"); }
    }

    // a little later he spits: blood, and a tooth or two that had come loose
    private void SpitTeeth(float now)
    {
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || !headStates.TryGetValue(b.Id, out var h) || h.SpitLeft <= 0 || now < h.SpitAt) continue;
            h.SpitLeft--;
            h.SpitAt = now + 1.2f + 2.5f * Rand();
            if (b.Dead || h.Done > 0 || !MouthAt(b, out Vector3 m, out Vector3 f, now)) { h.SpitLeft = 0; continue; }
            var way = Unit(f + new Vector3(0f, -0.25f, 0f) + RandomDir() * 0.15f);
            for (int i = 0; i < 9; i++)
                MouthDrop(b, m + f * 0.008f, (way + Cone(0.22f)) * (0.9f + 1.1f * Rand()), 0.0025f + 0.003f * Rand(), BloodDroplets.Kind.Spurt, 0.15f + 0.35f * Rand());
            int n = Math.Min(Rand() < 0.75f ? 1 + rng.Next(2) : 0, 32 - h.TeethGone);
            h.TeethGone += n;
            teethSinceLog += n;
            for (int i = 0; i < n; i++) Throw(m + f * 0.008f, (way + Cone(0.15f)) * (0.8f + 0.7f * Rand()), 0.0085f + 0.002f * Rand(), 3, b.Pointer, b.Id, now);
            SpurtSound(m, 0.35f, 1.25f);
        }
    }

    // ================================================================ sounds of their own (Cracks.cs)

    private readonly AudioClip[] crackClips = new AudioClip[Cracks.Count];
    private bool cracksBroken;
    private float tickAt;
    private void TickSound(Vector3 p, float vol, float pitch, float now)
    {
        if (now < tickAt && now > tickAt - 1f) return;
        tickAt = now + 0.03f;
        GoreSound(GoreMix.Kind.Tooth, p, vol, pitch * (0.9f + 0.2f * Rand()));
    }
    private void PlayCrack(int i, Vector3 p, float vol, float pitch)
    {
        if (cracksBroken || !Settings.ImpactSounds.Value) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            if (crackClips[i] == null)
            {
                var d = Cracks.Make(i);
                var clip = AudioClip.Create("Sanguine crack " + i, d.Length, 1, Cracks.Rate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(new Il2CppStructArray<float>(d), 0);
                crackClips[i] = clip;
            }
            PlayHeard(fx, crackClips[i], p, Math.Clamp(vol, 0.03f, 1.2f), pitch, 15f);
        }
        catch (Exception e) { cracksBroken = true; Plugin.L.LogWarning($"Sanguine: breaking heads and teeth are silent in this game build: {e.Message}"); }
    }

    private void ClearHeads() { shotHoles.Clear(); ClearJaws(); ClearStuck(); ClearTorn(); ClearLimbs(); headStates.Clear(); headJobs.Clear(); goreLater.Clear(); skullHits.Clear(); cavedIn.Clear(); }

    private string HeadStatus()
    {
        string s = headsBroken ? "heads can't break" :
            $"{AxeStatus()}; heads split {headsSplitSinceLog}, broken open {headsBlownSinceLog}, burst {headsBurstSinceLog}, shot off down to the jaw {headsOffSinceLog}, brains destroyed with them {brainMatterSinceLog} ({brainLumpsSinceLog} lumps thrown), shotgun / blast hits that broke it the old way {headsOldWaySinceLog}, burst by a heavy rifle round {headsBigRifleSinceLog}, shots that split it in two {headsShotInTwoSinceLog}, {RimShotStatus()}, {HingeStatus()}, not cut by the game {headsUncutSinceLog} (cuts tried {headCutsSinceLog}; blows on skulls {skullBlowsSinceLog}, hardest {skullBlowMost:0} J, of them by blades (cut, not dented) {bladeSkullBlowsSinceLog}; hook {SkullBlowHook}), teeth out {teethSinceLog}, {JawStatus()}, {CaveStatus()}, {TornStatus()}, {LimbStatus()}, {StrandStatus()}, {GoreSoundStatus()}";
        headsSplitSinceLog = headsBlownSinceLog = headsBurstSinceLog = headsUncutSinceLog = headCutsSinceLog = skullBlowsSinceLog = teethSinceLog = headsOffSinceLog = bladeSkullBlowsSinceLog = brainMatterSinceLog = brainLumpsSinceLog = headsOldWaySinceLog = headsBigRifleSinceLog = headsShotInTwoSinceLog = 0;
        skullBlowMost = 0f;
        return s;
    }
}
