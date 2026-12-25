using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// The game tears limbs off by itself too: where the flesh and bone of one spot are shot away, or a weakened limb gives
/// way under its own weight (HumanoidSever.Step -> SeverBody.Finish -> Separate). It then closes his skin over that end in
/// a smooth round cap: the "organ thing" on a severed limb shot again (two captures: 'Right forearm past the break').
/// Inside that step its Separate is now refused for arms and legs (it has a switch of its own for that, so it copes), and
/// the limb is cut and torn here instead, where the game wanted it. Can't it be cut, the game may have its way after all.
/// (144) Its other ways of pulling a part off end in the same Finish -> Separate, outside HumanoidSever.Step: a rope on him, a part caught
/// short in a fall, overstretched, pulled apart, his trunk tearing (GameHooks: PullDepth / RopeDepth round them). Owner: a head or limb
/// pulled off with a rope had the game's own ends. Those are taken over the same way; a rope pulling counts as pulled however it was shot.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool InSeverStep;                        // set round the game's own step (GameHooks)
    internal static int SeverHooks, PullHooks;
    internal static int PullDepth, RopeDepth;                 // (144) inside the game's other pulls / a rope's (GameHooks)
    private int tearsByRope, tearsByPull, tearsOtherSL;
    private readonly HashSet<IntPtr> letGameTear = new();
    private readonly List<(int Id, int Chain, float Y)> limbCutsMade = new();
    private int tearsTaken, tearsHeld, tearsLeft, tearErrors;

    // true: the game is not to part it
    internal static bool TakeGameTear(SeverBody sb, SeverSite s, SeverCause cause)
    {
        var f = self;
        // (170: a tear by any other way of the game's too, but our own blade's)
        if (!(InSeverStep || PullDepth > 0 || (cause == SeverCause.Tear && !OwnChopping)) || f == null || f.tearErrors > 5 || s == null || sb == null || cause == SeverCause.Cut) return false;
        if (!InSeverStep && PullDepth == 0) f.tearsOtherSL++;
        try { return f.AskTear(sb, s, cause); }
        catch (Exception e)
        {
            if (f.tearErrors++ == 0) Plugin.L.LogWarning($"Sanguine: a limb the game tears off: {e}");
            return false;
        }
    }

    private bool AskTear(SeverBody sb, SeverSite s, SeverCause cause)
    {
        int chain = s.Chain;
        // (155) his neck, or his trunk: nothing that was only bumped, or is in the player's hands, comes apart
        if (chain == 0 && s.Slice == null && sb.Body != null && !sb.Body.WasCollected && sb.Body.Pointer != OwnBody() && !letGameTear.Contains(s.Pointer) && !necksCut.Contains(s.Pointer)
            && OnlyBumped(sb.Body.Pointer, s, cause, !InSeverStep && RopeDepth > 0, Time.time))
        {
            heldSparedSL++;
            tearsHeld++;
            if (s.Torn > 0.3f) s.Torn = 0.3f;
            return true;
        }
        // (168) being ripped off in stages already: it holds till that is through (FlowCore.Rip.cs)
        foreach (var q in rips) if (q.SitePtr == s.Pointer && q.Goes) { q.AskedAt = Time.time; q.Load = Math.Max(q.Load, s.Load); if (s.Torn > 0.95f) s.Torn = 0.95f; tearsHeld++; return true; }
        if (chain == 0 && s.Slice == null) return AskNeckTear(sb, s, cause);
        if (LimbsK <= 0f || limbsBroken || tornMat == null || tornBroken || chain < 1 || chain > 4 || s.Slice != null) return false;
        if (letGameTear.Contains(s.Pointer)) { tearsLeft++; return false; }
        var b = sb.Body;
        if (b == null || b.WasCollected || b.Pointer == OwnBody()) return false;
        float now = Time.time;
        int id = b.Id;
        var z = LimbPart(b, s.First);
        if (z == null) return false;
        float y = s.AnchorY, at = s.AtY;
        if (float.IsFinite(at) && at > 0.01f && MathF.Abs(at - y) < 0.12f) y = at;
        if (!tornStates.TryGetValue((id, z.Index), out var st)) { if (tornStates.Count > 600) tornStates.Clear(); tornStates[(id, z.Index)] = st = new TornState(); }
        // all gone there, pulled off by something strong, or (nearly) shot through by our own count; a limb no shot ever
        // touched is being pulled apart. Else it holds: a few wounds and its own weight aren't enough
        bool rope = !InSeverStep && RopeDepth > 0;
        bool gone = s.Soft < 0.05f && s.Bone < 0.05f, pulled = cause != SeverCause.Round && (s.Load > 400f || rope);
        bool goes = gone || pulled || st.Hurt >= 0.75f || (st.Hurt < 0.02f && now - s.LastRoundAt > 5f);
        if (goes && !gone && st.Hurt < 0.75f && OnlyBumped(b.Pointer, s, cause, rope, now)) { goes = false; heldSparedSL++; }
        if (goes) foreach (var q in limbCutsMade) if (q.Id == id && q.Chain == chain && MathF.Abs(q.Y - y) < 0.07f) { goes = false; break; }      // (it ends right there already)
        if (!goes || LimbBusy(id, chain, now))
        {
            tearsHeld++;
            if (s.Torn > 0.3f) s.Torn = 0.3f;
            return true;
        }
        // (168: pulled, not shot: in stages, his skin splitting, the bone out of its joint)
        if (st.Hurt < 0.6f && RipTake(sb, s, cause, now)) { tearsTaken++; return true; }
        limbCutAt[(id, chain)] = now;
        st.Done = 2;
        var way = RandomDir();
        limbJobs.Add(new LimbJob
        {
            B = b, Zone = z, Id = id, RestY = y, Way = way, Hard = 0.6f, Why = $"the game ({cause} at its {s.Zone}: flesh {s.Soft * 100f:0}%, bone {s.Bone * 100f:0}% left, pulled with {s.Load:0}{PullBy()})",
            Site = s.Pointer, Beside = s.Zone == SeverZone.Segment || s.Piece != null ? 0.03f : 0f
        });
        tearsTaken++;
        CountPull();
        return true;
    }

    // (155) A playtester: "pulling carl through a window/blunt trauma by hitting him against something rips his limbs off"; the log: a head off at
    // the neck by "Tear: flesh 100%, bone 100% left, pulled with 0". The game's sums for a part caught short (CatchDepth) and its pulls on somebody
    // in the player's hands don't take off what is still mostly there. A rope, a rack or a machine still does.
    internal static int CatchDepth;
    private bool OnlyBumped(IntPtr body, SeverSite s, SeverCause cause, bool rope, float now)
    {
        // (162) strapped to the operating table (and just let off it): nothing pulls him apart but what cuts him right through
        if (Strapped162(body, now)) return !(s.Soft < 0.05f && s.Bone < 0.05f);
        if (cause == SeverCause.Round || rope || (s.Soft < 0.35f && s.Bone < 0.35f)) return false;
        return CatchDepth > 0 || HeldLately(body, now, 1.5f);
    }

    // (144) which of the game's ways it was pulled off by, for the log
    private static string PullBy() => InSeverStep ? "" : RopeDepth > 0 ? ", by a rope" : PullDepth > 0 ? ", pulled off" : "";
    private void CountPull()
    {
        if (InSeverStep) return;
        if (RopeDepth > 0) tearsByRope++;
        else if (PullDepth > 0) tearsByPull++;
    }

    // (98) The game tearing his head off at the neck by itself (shot there: owner's capture 20261218-012547, the game's yellow fat cap
    // and torn skin on his neck, "flesh floats there"). Refused as for limbs; our own cut through his neck with torn ends of ours
    // (the spine's way, FlowCore.Spine.cs, without the spine) does it instead, this frame. Can't it be cut, the game has its way.
    private bool AskNeckTear(SeverBody sb, SeverSite s, SeverCause cause)
    {
        if (LimbsK <= 0f || limbsBroken || spinesBroken || tornMat == null || tornBroken || bladeFailed) return false;
        if (letGameTear.Contains(s.Pointer)) { tearsLeft++; return false; }
        // (one taken over and cut by us: the game asking again there is refused for good)
        if (necksCut.Contains(s.Pointer)) { tearsHeld++; if (s.Torn > 0.3f) s.Torn = 0.3f; return true; }
        var b = sb.Body;
        if (b == null || b.WasCollected || b.Pointer == OwnBody() || b.Head == null || b.Chest == null || b.Head.Body == null) return false;
        var z = s.First;
        if (z == null) return false;
        float y = s.AnchorY, at = s.AtY;
        if (float.IsFinite(at) && at > 0.01f && MathF.Abs(at - y) < 0.12f) y = at;
        // (only his neck: past it his head, or his chest with his head just above the place)
        bool neck = z.Region == BodyRegion.Head || (z.Region == BodyRegion.Chest && (HumanoidTissue.RegionOf(0, y + 0.06f) == 4 || HumanoidTissue.RegionOf(0, y - 0.06f) == 4));
        if (!neck)
        {
            // (168: his trunk at the waist, pulled in two: ours too)
            if (z.Region != BodyRegion.Chest && z.Region != BodyRegion.Pelvis || !RipTake(sb, s, cause, Time.time)) return false;
            tearsTaken++;
            return true;
        }
        int id = b.Id;
        foreach (var j in spineJobs) if (j.Id == id) { tearsHeld++; return true; }
        if (!headStates.TryGetValue(id, out var h)) headStates[id] = h = new HeadState();
        if (h.Off || h.Hinged || (h.Done > 0 && cause == SeverCause.Round)) return false;      // (already broken: as before; 170: pulled off all the same: ours)
        if (RipTake(sb, s, cause, Time.time)) { necksTaken++; tearsTaken++; return true; }      // (168: pulled off: in stages, his spine with it)
        if (h.Done > 0) return false;
        HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        spineJobs.Add(new SpineJob
        {
            B = b, Id = id, Way = up, At = hc, Sn = up, Holes = new List<(Vector3, float)>(), Hard = 0.8f, Chance = 1f, Alive = alive, Plain = true, Site = s.Pointer,
            Why = $"the game's own tear ({cause} at its {s.Zone}: flesh {s.Soft * 100f:0}%, bone {s.Bone * 100f:0}% left, pulled with {s.Load:0}{PullBy()})"
        });
        h.Off = true; h.SpineOff = true;
        h.Done = (int)HeadBreak.Burst;
        h.Hurt = 0f;
        h.BrokeAt = Time.time;
        spineAt[id] = Time.time;
        necksTaken++;
        CountPull();
        if (necksCut.Count > 200) necksCut.Clear();
        necksCut.Add(s.Pointer);
        return true;
    }
    private int necksTaken;
    private readonly HashSet<IntPtr> necksCut = new();

    private void CutFailed(LimbJob j)
    {
        if (j.Site != IntPtr.Zero) { if (letGameTear.Count > 400) letGameTear.Clear(); letGameTear.Add(j.Site); }
    }

    private void NoteCut(int id, int chain, float y)
    {
        if (limbCutsMade.Count > 200) limbCutsMade.RemoveAt(0);
        limbCutsMade.Add((id, chain, y));
    }

    private string AskStatus()
    {
        string s = $"tears of the game's own: taken over {tearsTaken} (necks {necksTaken}; pulled off by a rope {tearsByRope}, other pulls {tearsByPull}, asked some other way {tearsOtherSL}), held together {tearsHeld} steps, left to it {tearsLeft} (hooks {SeverHooks} of 2, pulls {PullHooks} of 6); {HeldStatus()}";
        s += "; " + RipStatus() + "; " + OthersStatus();
        tearsTaken = tearsHeld = tearsLeft = necksTaken = tearsByRope = tearsByPull = tearsOtherSL = 0;
        return s;
    }
}