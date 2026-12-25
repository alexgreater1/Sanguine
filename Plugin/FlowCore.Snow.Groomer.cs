using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (178) The piste groomer goes round the town by itself, on a closed way through the street and the square ("Groom N"), at two speeds. Its blade shoves whoever is in the way along
/// before it, till he goes down under it; under the tracks he is squashed flat part by part, the tiller behind them tears at what comes out, and a red smear with cleat marks in
/// it is all that is left on the snow.
/// </summary>
internal sealed partial class FlowCore
{
    private static readonly float[] GmSpeeds = { 2.0f, 4.2f };
    private Transform gmT, gmTop, gmBottom, gmTiller, gmBlade, gmLamp; private Rigidbody gmRb; private Station gmSt;
    private readonly List<Vector3> gmWay = new(); private readonly List<float> gmLen = new();
    private float gmAll, gmS, gmNow, gmRoll, gmHumAt, gmStampAt, gmBeepAt, gmBloody; private int gmLevel, gmStampN;
    private Vector3 gmP; private Quaternion gmQ, gmLampQ; private Vector3 gmLampP;
    private sealed class GroomMan { public RagdollBody B; public int Id; public float Since = -1f, Seen, CaughtAt, TearAt, HitAt; public bool Caught, Told; public int Tears; public Vector3 Smear; public bool HasSmear; public readonly HashSet<IntPtr> Tilled = new(); }
    private readonly Dictionary<int, GroomMan> groomMen = new();
    private readonly List<(Collider A, Collider B, int Id)> gmIgnored = new();
    private int gmHitSL, gmCaughtSL, gmSquashSL, gmTornSL, gmPlayerSL;

    private string SetupGroomer()
    {
        gmWay.Clear(); gmLen.Clear(); groomMen.Clear();
        gmT = SnAt("Groomer"); gmSt = snBoard.Of("Groomer");
        for (int i = 0; i < 300; i++) { var t = SnAt($"Groom {i}"); if (t == null) break; gmWay.Add(t.position); }
        if (gmT == null || gmWay.Count < 4) { gmT = null; return "NO groomer"; }
        SnLoose(gmT);
        gmTop = SnAt("Groomer cleats top"); gmBottom = SnAt("Groomer cleats bottom"); gmTiller = SnAt("Groomer tiller"); gmBlade = SnAt("Groomer blade"); gmLamp = SnAt("Groomer lamp");
        foreach (var t in new[] { gmBlade, gmTiller, gmTop, gmBottom }) if (t != null) { SnLoose(t); SnBloody(t); }
        SnBloody(gmT);
        gmRb = Kinematic(gmT);
        gmRb.interpolation = RigidbodyInterpolation.Interpolate;
        gmAll = 0f;
        for (int i = 0; i < gmWay.Count; i++) { gmLen.Add(gmAll); gmAll += (gmWay[(i + 1) % gmWay.Count] - gmWay[i]).magnitude; }
        // the snow's height all along it, once
        for (int i = 0; i < gmWay.Count; i++) if (SnGround(gmWay[i].x, gmWay[i].z, gmWay[i].y + 2.6f, out float y)) gmWay[i] = new Vector3(gmWay[i].x, y, gmWay[i].z);
        gmS = 0f; gmNow = 0f; gmLevel = 0;
        gmP = gmT.position; gmQ = gmT.rotation;
        if (gmLamp != null) { var inv = Quaternion.Inverse(gmQ); gmLampP = (Vector3)(inv * ((Vector3)gmLamp.position - gmP)); gmLampQ = inv * gmLamp.rotation; if (gmLamp.parent != null && gmLamp.parent.Pointer == gmT.Pointer) gmLamp = null; }
        return $"groomer found (its way {gmWay.Count} points, {gmAll:0} m)";
    }
    private void DropGroomer()
    {
        foreach (var (a, b, _) in gmIgnored) try { if (a != null && !a.WasCollected && b != null && !b.WasCollected) Physics.IgnoreCollision(a, b, false); } catch { }
        if (drOn == Drives.Groomer) EndDrive("the ski town is gone");
        gmTrail.Clear(); gmPasses.Clear(); gmOff = default; gmTurns = false;
        gmIgnored.Clear(); groomMen.Clear(); gmWay.Clear(); gmLen.Clear();
        gmT = gmTop = gmBottom = gmTiller = gmBlade = gmLamp = null; gmRb = null; gmSt = null; gmNow = 0f;
    }
    // that it can take blood on its own surface (FlowCore.Site.Blood.cs)
    private void SnBloody(Transform t) { var r = SnRend(t); if (r != null && !blockBlood.ContainsKey(t.Pointer)) blockBlood[t.Pointer] = new BlockBlood { Mr = r }; }

    private string GroomerButton(int want, float now)
    {
        if (gmSt == null || gmT == null) return "";
        if (want == 2) return DriveGroomer(now);
        if (drOn == Drives.Groomer) EndDrive(want > 0 ? "its other stick" : "its button");
        bool was = gmSt.Running;
        gmSt.Running = want > 0;
        if (want < 0) return was ? "The groomer stops" : "The groomer stands still already";
        if (was) { gmLevel = 1 - gmLevel; return gmLevel == 1 ? "The groomer goes faster" : "The groomer slows down again"; }
        gmLevel = 0;
        return gmTrail.Count > 1 ? "The groomer goes back to its round" : "The groomer sets off on its round";
    }

    // the snow under it, about it (it goes up the piste too)
    private float GmFloor(Vector3 p) { var up = (Vector3)(gmQ * new Vector3(0f, 1f, 0f)); return gmP.y - (up.x * (p.x - gmP.x) + up.z * (p.z - gmP.z)) / Math.Max(up.y, 0.4f); }

    private Vector3 GroomAt(float s)
    {
        s -= gmAll * MathF.Floor(s / gmAll);
        int lo = 0, hi = gmLen.Count - 1;
        while (lo < hi) { int m = (lo + hi + 1) / 2; if (gmLen[m] <= s) lo = m; else hi = m - 1; }
        Vector3 a = gmWay[lo], b = gmWay[(lo + 1) % gmWay.Count];
        float l = (b - a).magnitude;
        return a + (b - a) * (l > 1e-4f ? (s - gmLen[lo]) / l : 0f);
    }

    // ======================================================================== each frame
    private void StepGroomer(float dt, float now)
    {
        if (gmT == null || gmT.WasCollected || gmSt == null) return;
        float step;
        if (drOn == Drives.Groomer) step = GroomerDriven(dt, now);                       // (182: FlowCore.Snow.Groomer.Drive.cs)
        else if (gmTrail.Count > 0) { gmNow = Approach(gmNow, gmSt.Running ? 3.2f : 0f, dt * 2.6f); step = gmSt.Running ? GroomerHome(dt) : 0f; }
        else
        {
            gmNow = Approach(gmNow, gmSt.Running ? GmSpeeds[gmLevel] : 0f, dt * 1.3f);
            step = gmNow * dt;
            if (gmNow >= 0.01f)
            {
                gmS += step; if (gmS > gmAll) gmS -= gmAll;
                Vector3 f = GroomAt(gmS + 1.5f), r = GroomAt(gmS - 1.5f), at = GroomAt(gmS), d = f - r;
                gmOff *= MathF.Exp(-1.6f * dt);
                gmP = new Vector3(at.x * 0.5f + (f.x + r.x) * 0.25f, Math.Max(at.y, 0.5f * (f.y + r.y)) + 0.01f, at.z * 0.5f + (f.z + r.z) * 0.25f) + gmOff;
                gmQ = Quaternion.Slerp(gmQ, Quaternion.LookRotation(d) * Quaternion.Euler(MathF.Sin(now * 23f) * 0.10f, 0f, MathF.Sin(now * 17f) * 0.12f), 1f - MathF.Exp(-7f * dt));
            }
        }
        if (MathF.Abs(gmNow) < 0.01f && !gmTurns) { if (gmIgnored.Count > 0) GroomerLetsTouch(now, true); return; }
        gmRb.MovePosition(gmP);
        gmRb.MoveRotation(gmQ);
        if (gmLamp != null) gmLamp.SetPositionAndRotation(gmP + (Vector3)(gmQ * gmLampP), gmQ * gmLampQ);
        gmRoll += step; gmRoll -= 0.17f * MathF.Floor(gmRoll / 0.17f);
        if (gmTop != null) gmTop.localPosition = new Vector3(0f, 0f, gmRoll) + gmTop0(gmTop);
        if (gmBottom != null) gmBottom.localPosition = new Vector3(0f, 0f, -gmRoll) + gmTop0(gmBottom);
        if (gmTiller != null) gmTiller.localRotation = gmTiller.localRotation * Quaternion.Euler(gmNow < -0.05f ? 900f * dt : -900f * dt, 0f, 0f);
        if (now >= gmHumAt) { gmHumAt = now + 1.95f; HazSound(HazardSound.TrainRun, gmP + new Vector3(0f, 0.8f, 0f), 0.34f, 34f, 0.62f + 0.06f * Math.Min(MathF.Abs(gmNow), 6f)); }
        if (drOn != Drives.Groomer && now >= gmBeepAt && player != null && !player.WasCollected)
        {
            Vector3 l = (Vector3)(Quaternion.Inverse(gmQ) * ((Vector3)player.transform.position - gmP));
            if (l.z > 2f && l.z < 7f && MathF.Abs(l.x) < 1.6f) { gmBeepAt = now + 3f; HazSound(HazardSound.Horn, gmP + (Vector3)(gmQ * new Vector3(0f, 1.6f, 1.5f)), 0.4f, 45f, 1.5f); }
        }
        // its tracks and the groomed snow behind it
        gmStampAt += MathF.Abs(step) + (gmTurns ? 0.4f * dt : 0f);
        while (gmStampAt >= 0.17f)
        {
            gmStampAt -= 0.17f; gmStampN++;
            Vector3 fw = (Vector3)(gmQ * new Vector3(0f, 0f, 1f)), rt = (Vector3)(gmQ * new Vector3(1f, 0f, 0f));
            float yaw = MathF.Atan2(fw.x, fw.z);
            if (gmStampN % 2 == 0) foreach (float x in new[] { -0.98f, 0.98f }) Press(gmP + rt * x - fw * 1.6f, yaw, 0.38f, 0.19f, 0.55f, StampCleats, gmStampN * 0.17f);
            // what sticks to its tracks comes off again, a little farther on
            if (gmBloody > 0.3f && gmStampN % 3 == 0)
            {
                float ml = Math.Min(gmBloody, 0.5f + 0.05f * gmBloody);
                gmBloody -= ml;
                float x = (gmStampN % 2 == 0 ? -0.98f : 0.98f) + 0.25f * (Rand() - 0.5f);
                var a = gmP + rt * x - fw * 1.7f;
                var a2 = new Vector3(a.x - fw.x * 0.30f, 0f, a.z - fw.z * 0.30f);
                SmearLine(new Vector3(a.x, GmFloor(a) + 0.02f, a.z), new Vector3(a2.x, GmFloor(a2) + 0.02f, a2.z), ml, 0.05f);
            }
        }
        GroomerMeets(dt, now);
        GroomerLetsTouch(now, false);
    }
    private readonly Dictionary<IntPtr, Vector3> gmRest = new();
    private Vector3 gmTop0(Transform t) { if (!gmRest.TryGetValue(t.Pointer, out var p)) gmRest[t.Pointer] = p = t.localPosition; return p; }

    // ======================================================================== what it meets
    private void GroomerMeets(float dt, float now)
    {
        IntPtr own = OwnBody();
        var inv = Quaternion.Inverse(gmQ);
        Vector3 fw = (Vector3)(gmQ * new Vector3(0f, 0f, 1f));
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - gmP).sqrMagnitude > 30f) continue;
            int id = b.Id;
            groomMen.TryGetValue(id, out var m);
            var all = PartsOwn(b);
            bool front = false; Vector3 touch = default; float hitV = 0f;
            foreach (var (z, rb, sh, piece) in all)
            {
                if (IsAway(rb.transform)) continue;
                Vector3 c = rb.worldCenterOfMass, l = (Vector3)(inv * (c - gmP));
                if (MathF.Abs(l.x) > 1.62f || l.y > 1.5f || l.y < -0.4f) continue;
                if (l.y < 1.05f && (gmNow >= 0f ? l.z > 2.05f && l.z < 2.62f : l.z < -2.35f && l.z > -2.95f)) { front = true; touch = c; hitV = Math.Max(hitV, (gmNow - Dot(rb.linearVelocity, fw)) * (gmNow >= 0f ? 1f : -1f)); }
                if (m == null || !m.Caught || l.z > 2.75f || l.z < -3.0f) continue;
                m.Seen = now;
                // under it: down on the snow, dragged along a little
                Vector3 v = rb.linearVelocity;
                float drag = l.z > 1.7f ? 0.55f : 0.16f, k = 1f - MathF.Exp(-dt * 14f);
                var want = new Vector3(fw.x * gmNow * drag, l.y > 0.24f ? -3.2f : Math.Min(v.y, 0.1f + Math.Max(0f, fw.y * gmNow * drag)), fw.z * gmNow * drag);
                // (what isn't under a track is drawn towards one: it has two, he has fourteen parts)
                if (l.z < 1.8f && MathF.Abs(l.x) < 0.55f) want += (Vector3)(gmQ * new Vector3(l.x >= 0f ? 1f : -1f, 0f, 0f)) * 1.3f;
                rb.linearVelocity = v + (want - v) * k;
                rb.WakeUp();
                if (l.y < 0.62f && l.z < 1.85f && l.z > -1.8f && MathF.Abs(l.x) > 0.42f && MathF.Abs(l.x) < 1.5f && SquashPart(b, z, rb, sh, "the groomer's tracks", now))
                {
                    gmSquashSL++;
                    gmBloody = Math.Min(60f, gmBloody + 7f);
                    if (gmBottom != null) SplatOn(gmBottom, c, 0.14f);
                    Route(new Vector3(c.x, GmFloor(c) + 0.03f, c.z), 9f + 8f * Rand(), 0f, 0.09f);
                }
                // the tiller: once a part
                if (l.z < -1.92f && l.z > -2.5f && l.y < 0.5f && m.Tilled.Add(rb.Pointer)) TillerBites(m, b, id, z, rb, c, fw, piece, now);
                // smeared along
                if (Trunkish(RegionOf(z)) && l.y < 0.4f)
                {
                    if (!m.HasSmear) { m.Smear = c; m.HasSmear = true; }
                    else if ((c - m.Smear).magnitude > 0.22f) { SmearLine(new Vector3(m.Smear.x, GmFloor(m.Smear) + 0.02f, m.Smear.z), new Vector3(c.x, GmFloor(c) + 0.02f, c.z), 6f, 0.07f); m.Smear = c; }
                }
            }
            if (!front) { if (m != null && !m.Caught && now - m.Seen > 1.2f) m.Since = -1f; continue; }
            if (m == null) groomMen[id] = m = new GroomMan { B = b, Id = id };
            m.Seen = now;
            if (m.Since < 0f)
            {
                m.Since = now;
                gmHitSL++;
                HazSound(HazardSound.Clank, touch, 0.5f, 26f, 0.6f);
                if (hitV > 1.4f)
                {
                    GoreSound(GoreMix.Kind.Crunch, touch, 0.6f, 0.9f);
                    try { fallBlows.Add(new BodyBlow { Zone = b.Chest.Pointer, At = touch, In = gmNow >= 0f ? fw : fw * -1f, J = Math.Min(40f * hitV * hitV, 420f), Wide = 0.1f, Fall = true }); BodyBlowAt = now; } catch { }
                    if (gmBlade != null && gmNow >= 0f) SplatOn(gmBlade, touch, 0.10f);
                }
                SnSay($"body {id} struck by the groomer's {(gmNow >= 0f ? "blade" : "back end")} ({gmNow:0.0} m/s)");
            }
            if (m.Caught) continue;
            bool low = ((Vector3)ch.worldCenterOfMass).y < GmFloor(ch.worldCenterOfMass) + 0.55f;
            if (now - m.Since > (low || gmNow < 0f ? 0.45f : 1.5f) / Math.Max(1f, MathF.Abs(gmNow) / 3f)) { m.Caught = true; m.CaughtAt = now; gmCaughtSL++; GroomerTakes(b, id, all); SnSay($"body {id} goes UNDER THE GROOMER"); HazSound(HazardSound.GrindBite, touch, 0.8f, 32f, 0.65f); }
        }
        if (groomMen.Count > 0) { List<int> old = null; foreach (var kv in groomMen) if (now - kv.Value.Seen > 8f) (old ??= new()).Add(kv.Key); if (old != null) foreach (int k in old) groomMen.Remove(k); }
    }

    // nothing of him meets the machine while he is under it
    private void GroomerTakes(RagdollBody b, int id, List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> all)
    {
        if (gmIgnored.Count > 3000) return;
        var its = SnColsOf(gmT);
        foreach (var t in new[] { gmBlade, gmTiller, gmTop, gmBottom }) if (t != null) its.AddRange(SnColsOf(t));
        foreach (var (_, _, sh, _) in all) foreach (var c in its) { try { Physics.IgnoreCollision(sh, c, true); gmIgnored.Add((sh, c, id)); } catch { } }
    }
    private void GroomerLetsTouch(float now, bool stopped)
    {
        for (int i = gmIgnored.Count - 1; i >= 0; i--)
        {
            var (a, c, id) = gmIgnored[i];
            bool gone = a == null || a.WasCollected || c == null || c.WasCollected;
            if (!gone)
            {
                Vector3 l = (Vector3)(Quaternion.Inverse(gmQ) * ((Vector3)a.bounds.center - gmP));
                if (MathF.Abs(l.x) < 2.1f && MathF.Abs(l.z) < 3.4f) continue;
                try { Physics.IgnoreCollision(a, c, false); } catch { }
            }
            gmIgnored.RemoveAt(i);
        }
    }

    private void TillerBites(GroomMan m, RagdollBody b, int id, HitZone z, Rigidbody rb, Vector3 c, Vector3 fw, bool piece, float now)
    {
        gmTornSL++;
        m.Tears++;
        var up = Vector3.up;
        var back = Unit(fw * -1f + up * 0.55f);
        HeadBlood(c + up * 0.06f, back, 0.8f, 26, now);
        HazSound(HazardSound.GrindBite, c, 0.6f, 28f, 0.9f + 0.2f * Rand());
        GoreSound(m.Tears % 2 == 1 ? GoreMix.Kind.Burst : GoreMix.Kind.Squish, c, 0.8f, 0.85f + 0.2f * Rand());
        NoteBleeding(c);
        if (gmTiller != null) SplatOn(gmTiller, c, 0.12f);
        Remains(c + up * 0.05f, back, 2.6f, 1.2f, 1.2f, RegionOf(z) == BodyRegion.Head, Trunkish(RegionOf(z)), b.Pointer, id, now);
        if (piece) return;
        var r = RegionOf(z);
        try
        {
            if (Trunkish(r))
            {
                MachineTear(b, id, z, c + up * 0.1f, Vector3.down, 7f, "the groomer's tiller", now);
                RemainsInside(b, id, z, c, up, now, "the groomer's tiller");
                return;
            }
            if (r is not (BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin) || LimbsK <= 0f || limbsBroken || Rand() > 0.65f) return;
            if (tornStates.TryGetValue((id, z.Index), out var st) && st != null && st.Done > 0) return;
            if (limbCutAt.TryGetValue((id, HumanoidTissue.ChainOf(z)), out float at) && now - at < 0.4f && now >= at) return;
            var t = HumanoidTissue.Of(b);
            if (t == null) return;
            Vector3 rest = t.RestPoint(z, c);
            if (!IsFiniteV(rest)) return;
            if (st == null) tornStates[(id, z.Index)] = st = new TornState();
            st.Done = 2;
            limbCutAt[(id, HumanoidTissue.ChainOf(z))] = now;
            limbJobs.Add(new LimbJob { B = b, Zone = z, Id = id, RestY = rest.y + 0.05f * (Rand() - 0.5f), Way = back, Hard = 1.2f, Burst = true, Why = "the groomer's tiller", Quick = true, Since = now, NotBefore = now, Fling = 1.2f + 1.4f * Rand() });
        }
        catch (Exception e) { SnSay($"the groomer's tiller: {e.Message}"); }
    }

    private string GroomerStatus()
    {
        if (gmT == null) return "groomer MISSING";
        string s = $"groomer {(drOn == Drives.Groomer ? "DRIVEN BY YOU" : gmSt?.Running == true ? gmTrail.Count > 0 ? "on its way back to its round" : "on its round" : "standing")} ({GroomerDriveStatus()}) at {gmNow:0.0} m/s (struck {gmHitSL}, went under it {gmCaughtSL}, parts squashed {gmSquashSL}, torn at by its tiller {gmTornSL}, you {gmPlayerSL}; blood on its tracks {gmBloody:0} ml; let through {gmIgnored.Count})";
        gmHitSL = gmCaughtSL = gmSquashSL = gmTornSL = gmPlayerSL = 0;
        return s;
    }

    // ======================================================================== the player and the town's machines (FlowCore.PlayerHarm.cs)
    private void SnowOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        FiresOnPlayer(b, feet, dt);
        foreach (var m in new[] { chipper, blower })
        {
            if (m?.Mouth == null || m.K < 0.5f) continue;
            Vector3 nip = m.Nip.position, into = m.Into;
            var mid = feet + new Vector3(0f, Math.Clamp(nip.y - feet.y, 0.1f, 1.5f), 0f);
            if ((mid - nip).magnitude > 1.7f) continue;
            float along = Dot(mid - (Vector3)m.Mouth.position, into);
            var off = mid - nip; off -= into * Dot(off, into); off.y = 0f;
            if (along > -0.15f && off.magnitude < m.Wide) PlMove(into * (1.5f * dt));
            var (z, at, d) = PlNearest(b, nip);
            if (z == null || d > (m == blower ? 0.24f : 0.17f) || !PlDue(m.Name, 0.45f, now)) continue;
            int n = PlCount(m.Name, now);
            PlCrush(b, z, 0.25f + 0.2f * n, at, into * -1f, $"in {m.Why}");
            PlStab(b, z, at, into * -1f, 0.05f + 0.02f * n, 0.014f, $"torn by {m.Why}");
            HazSound(HazardSound.GrindBite, at, 0.6f, 18f, 0.9f);
            m.Queue = Math.Min(420f, m.Queue + 10f);
            if (n >= 5) PlKill(b, m == blower ? "The snow blower had you" : "Chipped");
        }
        if (gmT != null && gmNow > 0.4f)
        {
            Vector3 l = (Vector3)(Quaternion.Inverse(gmQ) * (feet - gmP));
            if (MathF.Abs(l.x) < 1.55f && l.z < 2.75f && l.z > -2.3f && l.y > -0.5f && l.y < 0.45f)
            {
                Vector3 fw = (Vector3)(gmQ * new Vector3(0f, 0f, 1f));
                if (l.z > 1.9f) PlMove(fw * (gmNow * 0.8f * dt));
                if (PlDue("groomer", 0.4f, now))
                {
                    int n = PlCount("groomer", now);
                    var (z, at, _) = PlNearest(b, gmP + (Vector3)(gmQ * new Vector3(l.x, 0.3f, Math.Min(l.z, 2.2f))));
                    if (z != null) { gmPlayerSL++; PlCrush(b, z, 0.18f * gmNow * 0.5f + 0.16f * n, at, fw, n < 3 && l.z > 1.9f ? "struck by the groomer" : "under the groomer"); }
                    if (n >= 6 || (l.z < 1.4f && n >= 3)) PlKill(b, "You have been groomed");
                }
            }
        }
        // a chair coming round much too fast
        if (sklNow > 3.5f)
            foreach (var c in sklChairs)
            {
                Vector3 l = (Vector3)(Quaternion.Inverse(c.Q) * (feet - c.At));
                if (MathF.Abs(l.x) > 0.7f || l.z < 0.1f || l.z > 0.6f || l.y > -SkHang + 0.1f || l.y < -SkHang - 1.3f || !PlDue("chair", 1.5f, now)) continue;
                var (z, at, _) = PlNearest(b, c.At + (Vector3)(c.Q * new Vector3(0f, -SkHang, 0.3f)));
                if (z == null) continue;
                PlCrush(b, z, 0.06f * sklNow, at, (Vector3)(c.Q * new Vector3(0f, 0f, 1f)), "struck by the ski lift");
                PlPush((Vector3)(c.Q * new Vector3(0f, 0.25f, 1f)) * (sklNow * 0.9f));
            }
        // (179) under the giant snowball; what comes along in an avalanche
        var body = feet + new Vector3(0f, 0.9f, 0f);
        if (blState == 1 && (body - blP).magnitude < blR + 0.55f && PlDue("snowball", 1.0f, now))
        {
            var (z, at, _) = PlNearest(b, blP);
            float v = MathF.Sqrt(blV.x * blV.x + blV.z * blV.z);
            if (z != null) PlCrush(b, z, Math.Min(0.12f + 0.05f * v * blR / BlR1, 0.9f), at, Unit(new Vector3(blV.x, -2f, blV.z)), "under the giant snowball");
            if (blR > 1.5f && v > 8f) PlKill(b, "Rolled flat by a snowball");
        }
        if (avState == 2)
        {
            float k = InIt(body, out _, out _, out _);
            if (k > 0.3f && avV > 5f && PlDue("avalanche", 0.8f, now))
            {
                int n = PlCount("avalanche", now);
                var (z, at, _) = PlNearest(b, body + RandomDir() * 0.7f);
                if (z != null) PlCrush(b, z, Math.Min(0.02f * avV * (0.6f + 0.8f * Rand()), 0.5f), at, new Vector3(0f, -0.3f, -1f), "struck in the avalanche");
                if (n >= 7) PlKill(b, "Buried");
            }
        }
    }
}
