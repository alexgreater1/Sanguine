using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (161) The hospital's crematory and its ironer. The retort: green = its charging table's rollers run him in, the steel door comes down (on whatever still sticks
/// out: cut off), it burns; after ~22 s ash and bones are left. Red = the burners off, the door up, and what is left of him comes out again.
/// The laundry's ironer: green = its two hot rollers turn: a part of him that comes between them is drawn through and comes out flat on the other side.
/// </summary>
internal sealed partial class FlowCore
{
    private enum RetIs { Open, Charging, Closing, Burning, Opening, Out }
    private RetIs rtIs;
    private Transform rtDoor, rtRemains, rtChamber;
    private Light rtFire;
    private float rtLight0, rtAt, rtDoorY, rtSoundAt, rtSmokeAt, rtDue;
    private Vector3 rtDoor0;
    private readonly HashSet<IntPtr> rtLit = new(), rtCut = new();
    private int rtBurntSL, rtGoneSL, rtCutsSL, rtTimes;
    private const float RtX0 = -3.85f, RtX1 = -2.85f, RtY0 = 0.85f, RtY1 = 1.70f, RtFront = 24.13f, RtBack = 26.5f, RtTable = 22.30f, RtDrop = 0.93f, RtBurn = 23f;

    private string SetupRetort()
    {
        rtDoor = HpAt("Retort door"); rtRemains = HpAt("Retort remains"); rtChamber = HpAt("Retort chamber");
        if (rtDoor == null || rtChamber == null) { rtDoor = null; return "retort MISSING"; }
        rtDoor0 = rtDoor.position; rtDoorY = 0f; rtIs = RetIs.Open;
        try { Kinematic(rtDoor); } catch { }
        HospitalLoose(rtDoor);
        var l = HpAt("Retort fire");
        rtFire = l != null && hpLights.TryGetValue(l.gameObject.Pointer, out var li) ? li : null;
        try { rtLight0 = rtFire != null ? rtFire.intensity : 0f; } catch { rtFire = null; }
        rtRemains?.gameObject.SetActive(false);
        return $"retort found{(rtFire != null ? "" : " (its light not)")}{(rtRemains != null ? "" : " (no remains: an old map?)")}";
    }
    private void DropRetort() { rtDoor = rtRemains = rtChamber = null; rtFire = null; rtLit.Clear(); rtCut.Clear(); rtIs = RetIs.Open; }

    private string RetortButton(Station s, bool on, float now)
    {
        if (rtDoor == null) return "";
        if (on)
        {
            if (rtIs != RetIs.Open) return rtIs == RetIs.Burning ? "It is burning" : "";
            rtIs = RetIs.Charging; rtAt = now; rtCut.Clear(); s.Running = true;
            HazSound(HazardSound.Belt, rtDoor0, 0.35f, 14f, 0.9f);
            return "In he goes";
        }
        if (rtIs == RetIs.Open) return "The retort is open";
        rtIs = RetIs.Opening; rtAt = now; s.Running = false;
        return "The burners go out";
    }

    private bool InRetort(Vector3 p, float zFrom) => p.x > RtX0 - 0.35f && p.x < RtX1 + 0.35f && p.y > RtY0 - 0.25f && p.y < RtY1 + 0.35f && p.z > zFrom && p.z < RtBack + 0.2f;

    private void StepRetort(float dt, float now)
    {
        if (rtDoor == null) return;
        float t = now - rtAt;
        if (rtIs == RetIs.Open) { RetFire(dt, 1f); return; }
        IntPtr own = OwnBody();
        // who is on its table or in it
        int inside = 0, outside = 0;
        float mid = (RtX0 + RtX1) * 0.5f;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body ?? b.Pelvis;
            if (ch == null || MathF.Abs(((Vector3)ch.worldCenterOfMass).x - mid) > 2.5f || ((Vector3)ch.worldCenterOfMass).z < RtTable - 1.5f || ((Vector3)ch.worldCenterOfMass).z > RtBack + 1f) continue;
            bool onIt = false;
            foreach (var (z, rb, sh, piece) in PartsOwn(b)) if (InRetort(rb.worldCenterOfMass, RtTable)) { onIt = true; break; }
            if (!onIt) continue;
            foreach (var (z, rb, sh, piece) in new List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>(PartsNow(b)))
            {
                Vector3 c = rb.worldCenterOfMass;
                var bb = sh.bounds;
                bool isIn = InRetort(c, RtFront + 0.05f);
                if (isIn) inside++;
                if (bb.min.z < RtFront + 0.03f) outside++;
                Vector3 v = rb.linearVelocity;
                if (rtIs == RetIs.Charging || rtIs == RetIs.Out)
                {
                    // the rollers: along with them, towards the middle of the opening; what hangs over the side pulled up
                    float way = rtIs == RetIs.Charging ? 1f : -1f;
                    if (rtIs == RetIs.Charging && bb.max.z > RtBack) way = 0f;
                    if (rtIs == RetIs.Out && c.z < RtTable + 0.2f) way = 0f;
                    var want = new Vector3((mid - c.x) * (MathF.Abs(c.x - mid) > 0.28f ? 2.4f : 0.6f), v.y, 0.62f * way);
                    if (c.y < RtY0 - 0.02f && MathF.Abs(c.x - mid) < 1.1f) want.y = 1.1f;
                    rb.linearVelocity = new Vector3(v.x + (want.x - v.x) * (1f - MathF.Exp(-7f * dt)), Math.Max(want.y, v.y), want.z);      // (set, not eased: friction would hold him)
                    rb.WakeUp();
                }
                if (rtIs == RetIs.Closing && bb.min.z < RtFront - 0.02f && bb.max.z > RtFront + 0.03f && c.x > RtX0 - 0.2f && c.x < RtX1 + 0.2f && rtDoor0.y - rtDoorY - 0.42f < bb.max.y && rtCut.Add(rb.Pointer)) DoorCuts(b, z, rb, c, piece, now);
                if (rtIs == RetIs.Burning && isIn) BurnIn(b, z, rb, c, t, dt, now, piece);
            }
        }
        switch (rtIs)
        {
            case RetIs.Charging:
                if ((outside == 0 && t > 0.8f) || t > 8f) { rtIs = RetIs.Closing; rtAt = now; HazSound(HazardSound.Clank, rtDoor0, 0.6f, 22f, 0.8f); }
                else if (now >= rtSoundAt) { rtSoundAt = now + 2f; HazSound(HazardSound.Belt, rtDoor0, 0.3f, 14f, 0.9f); }
                break;
            case RetIs.Closing:
                rtDoorY = Math.Min(RtDrop, rtDoorY + dt * 1.25f);
                if (rtDoorY >= RtDrop) { rtIs = RetIs.Burning; rtAt = now; rtTimes++; rtDue = 0f; HazSound(HazardSound.Clank, rtDoor0, 0.9f, 26f, 0.62f); HazSound(HazardSound.Whoosh, rtDoor0, 0.9f, 26f, 0.7f); HpSay($"the retort burns ({inside} parts of somebody in it)"); }
                break;
            case RetIs.Burning:
                RetFire(dt, 2.8f + 0.7f * MathF.Sin(now * 9f) * MathF.Sin(now * 5.3f));
                if (now >= rtSoundAt) { rtSoundAt = now + 2.1f; HazSound(HazardSound.Roar, rtDoor0, 0.6f, 20f, 0.72f); }
                if (now >= rtSmokeAt)
                {
                    rtSmokeAt = now + 0.09f;
                    // out of the gap round its door
                    float x = RtX0 + (RtX1 - RtX0) * Rand();
                    FxBit(0, new Vector3(x, RtY1 + 0.03f, RtFront - 0.05f), new Vector3(0f, 0.35f + 0.3f * Rand(), -0.12f), 1.6f + 1.2f * Rand(), 0.05f + 0.06f * Rand());
                    if (Rand() < 0.35f) FxBit(1, new Vector3(x, RtY0 + 0.02f, RtFront - 0.06f), new Vector3((Rand() - 0.5f) * 0.5f, 0.3f * Rand(), -0.7f - Rand()), 0.4f + 0.4f * Rand(), 0.004f, 0f);
                }
                if (t > RtBurn) { rtIs = RetIs.Opening; rtAt = now; HpLamp("Cremator", false); HpSay($"the retort is done: {(inside > 0 ? $"{inside} parts still in it" : "ash and bones")}"); }
                break;
            case RetIs.Opening:
                RetFire(dt, 1.4f);
                rtDoorY = Math.Max(0f, rtDoorY - dt * 0.7f);
                if (now >= rtSmokeAt) { rtSmokeAt = now + 0.05f; FxBit(0, new Vector3(RtX0 + (RtX1 - RtX0) * Rand(), RtY0 + (RtY1 - RtY0) * Rand(), RtFront - 0.05f), new Vector3(0f, 0.4f + 0.3f * Rand(), -0.35f), 1.8f + 1.4f * Rand(), 0.08f + 0.1f * Rand()); }
                if (rtDoorY <= 0f) { rtIs = inside > 0 ? RetIs.Out : RetIs.Open; rtAt = now; }
                break;
            case RetIs.Out:
                if (inside == 0 || t > 5f) rtIs = RetIs.Open;
                break;
        }
        var p = rtDoor0 - new Vector3(0f, rtDoorY, 0f);
        if (((Vector3)rtDoor.position - p).sqrMagnitude > 1e-8f) rtDoor.position = p;
    }
    private float rtFireNow = 1f;
    private void RetFire(float dt, float k) { if (rtFire == null) return; float was = rtFireNow; rtFireNow += (k - rtFireNow) * (1f - MathF.Exp(-8f * dt)); if (MathF.Abs(was - rtFireNow) > 1e-3f) try { rtFire.intensity = rtLight0 * rtFireNow; } catch { rtFire = null; } }

    // the door comes down on him
    private void DoorCuts(RagdollBody b, HitZone z, Rigidbody rb, Vector3 c, bool piece, float now)
    {
        var at = new Vector3(c.x, Math.Clamp(c.y, RtY0, RtY1), RtFront);
        var region = RegionOf(z);
        bool trunk = Trunkish(region), head = region == BodyRegion.Head, broke = false;
        string words = "";
        int made;
        if (head && HeadsK > 0f) { GrindHead(b, b.Id, at, new Vector3(0f, 0f, c.z > RtFront ? 1f : -1f), 0f, now, out words, out broke, "the retort's door"); made = broke ? 1 : 0; }
        else
        {
            made = Chop(b, rb, at, new Vector3(0f, 0f, 1f), Vector3.down, trunk ? 0.32f : 0.16f, true, false, ref words, trunk ? 0.42f : 0.2f, piece);
            if (made > 0) { ownChopAt = -9f; sawCutBody = b.Pointer; sawCutAt = now; }
        }
        if (made > 0) rtCutsSL++;
        HeadBlood(at, new Vector3(0f, 0.3f, -1f), 0.6f, made > 0 ? 42 : 14, now);
        GoreSound(GoreMix.Kind.Burst, at, 0.8f, 0.85f);
        NoteBleeding(at);
        SplatOn(rtDoor, at - new Vector3(0f, 0f, 0.03f), 0.08f);
        HpSay($"the retort's door came down on body {b.Id}'s {z.name}: {(made > 0 ? "cut off" : "not cut by the game")} ({words})");
    }

    // in the fire: burnt, dead before long, then one part after another gone to ash (his trunk last)
    private void BurnIn(RagdollBody b, HitZone z, Rigidbody rb, Vector3 c, float t, float dt, float now, bool piece)
    {
        if (!piece) Burn(b, z, z.Index, dt);
        if (rtLit.Add(rb.Pointer)) { rtBurntSL++; SearAt(b, z, rb, c, 0.3f, now); }
        if (rtLit.Count > 400) rtLit.Clear();
        if (t > 5f) { try { if (!b.Dead) b.Kill(); } catch { } }
        if (t < 8f || now < rtDue) return;
        var r = RegionOf(z);
        bool trunk = Trunkish(r);
        if (trunk && t < 17f) return;
        rtDue = now + (trunk ? 0.8f : 0.55f);
        rtGoneSL++;
        PutPieceAway(rb, rtChamber, rtChamber.InverseTransformPoint(new Vector3(c.x, RtY0 - 0.3f, c.z)), b);
        if (rtRemains != null) { var g = rtRemains.gameObject; if (!g.activeSelf) g.SetActive(true); }
    }

    // heat for blood (FlowCore.FireBlood.cs)
    private void HospitalHeats(Vector3 cam)
    {
        if (!HospitalLive) return;
        if (rtDoor != null && rtIs == RetIs.Burning)
        {
            var p = new Vector3((RtX0 + RtX1) * 0.5f, RtY0 + 0.1f, 25.3f);
            float d = (p - cam).magnitude - 1.3f;
            if (d < 40f) heats.Add(new HeatSrc { P = p, R = 1.35f, K = 1f, D = d, Of = new IntPtr(0x5A0F21) });
        }
    }

    private string RetortStatus()
    {
        if (rtDoor == null) return "retort MISSING";
        string s = $"retort {rtIs.ToString().ToLower()} (burnt in all {rtTimes}x; parts burnt {rtBurntSL}, gone to ash {rtGoneSL}, cut by its door {rtCutsSL})";
        rtBurntSL = rtGoneSL = rtCutsSL = 0;
        return s;
    }

    // ======================================================================== the ironer
    private Transform irA, irB;
    private Collider irCA, irCB;
    private Quaternion irRA, irRB;
    private Station irSt;
    private float irSpin, irAng, irSoundAt, irSteamAt;
    private readonly Dictionary<IntPtr, (Collider Sh, float At, bool Through)> irIn = new();
    private int irThroughSL, irGripSL;
    private const float IrZ = 20.9f, IrX0 = 10.62f, IrX1 = 14.38f, IrY = 0.985f, IrSpeed = 0.30f;

    private string SetupIroner()
    {
        irA = HpAt("Ironer roller A"); irB = HpAt("Ironer roller B"); irSt = HpStation("Ironer");
        if (irA == null || irB == null) { irA = null; return "ironer MISSING"; }
        irRA = irA.localRotation; irRB = irB.localRotation; irCA = HpCol(irA); irCB = HpCol(irB); irSpin = irAng = 0f;
        HospitalLoose(irA); HospitalLoose(irB);
        return "ironer found";
    }
    private void DropIroner() { foreach (var q in irIn.Values) try { if (q.Sh != null && !q.Sh.WasCollected) q.Sh.excludeLayers = 0; } catch { } irA = irB = null; irCA = irCB = null; irSt = null; irIn.Clear(); }
    private string IronerButton(Station s, bool on, float now)
    {
        if (irA == null) return "";
        if (s.Running == on) return "";
        s.Running = on;
        return on ? "The ironer runs: mind your fingers" : "The ironer stops";
    }

    private void StepIroner(float dt, float now)
    {
        if (irA == null) return;
        irSpin += ((irSt?.Running == true ? 1f : 0f) - irSpin) * (1f - MathF.Exp(-2.5f * dt));
        if (irSpin < 0.02f && irIn.Count == 0) return;
        irAng += irSpin * IrSpeed * dt;
        irA.localRotation = Quaternion.Euler(-irAng / 0.17f * 57.29578f, 0f, 0f) * irRA;
        irB.localRotation = Quaternion.Euler(irAng / 0.185f * 57.29578f, 0f, 0f) * irRB;
        var mid = new Vector3((IrX0 + IrX1) * 0.5f, IrY, IrZ);
        if (irSpin > 0.3f && now >= irSoundAt) { irSoundAt = now + 1.9f; HazSound(HazardSound.Rollers, mid, 0.28f * irSpin, 14f, 1.25f); }
        if (irSpin > 0.3f && now >= irSteamAt) { irSteamAt = now + 0.22f; FxBit(3, new Vector3(IrX0 + (IrX1 - IrX0) * Rand(), IrY, IrZ + (Rand() < 0.5f ? 0.17f : -0.17f)), new Vector3(0f, 0.25f + 0.2f * Rand(), 0f), 0.8f + 0.7f * Rand(), 0.05f + 0.05f * Rand()); }
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body ?? b.Pelvis;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - mid).magnitude > 3.6f) continue;
            bool any = false;
            if (irIn.Count > 0) foreach (var (_, rb0, _, _) in PartsOwn(b)) if (irIn.ContainsKey(rb0.Pointer)) { any = true; break; }
            foreach (var (z, rb, sh, piece) in new List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>(PartsNow(b)))
            {
                var bb = sh.bounds;
                Vector3 c = rb.worldCenterOfMass;
                bool has = irIn.TryGetValue(rb.Pointer, out var q);
                if (!has && irSpin > 0.3f)
                {
                    // the shelf before them is a belt too; what hangs off it follows him up
                    Vector3 w0 = rb.linearVelocity;
                    if (c.x > IrX0 - 0.05f && c.x < IrX1 + 0.05f && c.z > IrZ - 1.05f && c.z < IrZ && bb.min.y > 0.72f && bb.min.y < 1.12f) { if (w0.z < IrSpeed) { rb.linearVelocity = new Vector3(w0.x, w0.y, IrSpeed * irSpin); rb.WakeUp(); } }
                    else if (any && c.z < IrZ - 0.9f && c.z > IrZ - 2.6f && c.y < IrY + 0.03f) { rb.linearVelocity = new Vector3(w0.x * 0.9f, 0.7f, w0.z); rb.WakeUp(); }
                }
                if (!has)
                {
                    // touching the rollers from the side they turn in on
                    if (irSpin < 0.3f || c.x < IrX0 - 0.05f || c.x > IrX1 + 0.05f || bb.max.z < IrZ - 0.21f || c.z > IrZ || bb.max.y < 0.80f || bb.min.y > 1.22f) continue;
                    q = (sh, now, false);
                    irGripSL++;
                    try { sh.excludeLayers = ~0; } catch { }              // (between the rollers nothing else touches him)
                    HeadBlood(new Vector3(c.x, IrY, IrZ - 0.2f), new Vector3(0f, 0.5f, -1f), 0.5f, 6, now);
                }
                if (bb.min.z > IrZ + 0.20f || (has && now - q.At > 12f))
                {
                    // out on the other side
                    try { if (sh != null) sh.excludeLayers = 0; } catch { }
                    irIn.Remove(rb.Pointer);
                    continue;
                }
                float v = IrSpeed * irSpin;
                Vector3 w = rb.linearVelocity;
                rb.linearVelocity = new Vector3(w.x * 0.8f, Math.Clamp((IrY - c.y) * 6f, -0.6f, 0.6f), v);
                rb.angularVelocity = (Vector3)rb.angularVelocity * 0.8f;
                rb.WakeUp();
                if (!q.Through && c.z > IrZ - 0.06f)
                {
                    q.Through = true;
                    if (SquashPart(b, z, rb, sh, "the ironer", now)) irThroughSL++;
                    SplatOn(irB, new Vector3(c.x, IrY + 0.02f, IrZ - 0.05f), 0.09f);
                    SplatOn(irA, new Vector3(c.x, IrY - 0.02f, IrZ - 0.05f), 0.09f);
                    SizzleSound(c, 0.5f);
                    for (int k = 0; k < 5; k++) FxBit(3, new Vector3(c.x + (Rand() - 0.5f) * 0.3f, IrY + 0.05f, IrZ + 0.1f), new Vector3(0f, 0.5f + 0.4f * Rand(), 0.1f), 1f + Rand(), 0.07f + 0.07f * Rand());
                }
                if (q.Through && !piece && c.z < IrZ + 0.25f) try { Burn2(b, z, 0.55f, dt); } catch { }
                irIn[rb.Pointer] = q;
            }
        }
        if (irIn.Count > 200) irIn.Clear();
    }
    // the game's heat without its fire
    private void Burn2(RagdollBody b, HitZone z, float k, float dt)
    {
        if (fcHeatBroken || !fcNoneMade) { if (!fcNoneMade) { fcNoneMade = true; if (Il2CppInterop.Runtime.Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) fcNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>(); } if (fcHeatBroken) return; }
        b.Injuries?.Heat(z, k, dt, false, fcNone, fcNone);
    }

    private string IronerStatus()
    {
        if (irA == null) return "ironer MISSING";
        string s = $"ironer {(irSt?.Running == true ? "on" : "off")} (parts gripped {irGripSL}, ironed flat {irThroughSL})";
        irGripSL = irThroughSL = 0;
        return s;
    }
}