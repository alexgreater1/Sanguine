using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (161, 162) The hospital's lift: a car between two floors with doors on both. Called with the button beside its doors, sent from the panel in it; the key
/// beside the button opens that floor's doors wherever the car is, the brake release lets the car fall. What lies through a doorway as the car leaves is carried
/// along until its edge (or its ceiling's) meets the doorway's: there it is caught, crushed, and torn through raggedly once there is no room left for it (Pinch; a
/// falling car does all that at once, but only as it hits). Who is under it as it comes down is squashed flat; who is in it when it falls lands with it.
/// It never comes down on the player. Its floor, walls, ceiling and doors hold blood as fluid that goes along (FlowCore.Carried.cs).
/// And what squashes: SquashPart, also the ironer's.
/// </summary>
internal sealed partial class FlowCore
{
    private Transform lfCar;
    private Rigidbody lfRb;
    private readonly Transform[] lfDoor = new Transform[4];               // (floor x 2 + left / right; a [,] of interop types is broken)
    private readonly Vector3[] lfShut = new Vector3[4];
    private readonly float[] lfOpen = new float[2];
    private Vector3 lfAt;                                       // the car's middle at the ground floor (its floor's height)
    private float lfY, lfV, lfWaitAt, lfReadyAt, lfSoundAt, lfDoorAt, lfTop;
    private int lfFloor, lfTo = -1, lfRidesSL, lfUnderSL, lfDropsSL;
    private bool lfFalls;
    private string lfPlayerHow = "";
    private const float LfSlide = 0.93f, LfW = 1.2f, LfZ0 = 15.16f, LfZ1 = 17.4f, LfH = 2.57f, LfSpeed = 1.35f, LfPit = 0.13f;
    private float LfDoorZ => lfAt.z - 1.16f;                     // (the doors' plane, 15.12 with the car's middle at 16.28)

    private string SetupLift(float now)
    {
        lfCar = HpAt("Lift car");
        if (lfCar == null) return "lift MISSING";
        lfAt = lfCar.position;
        lfTop = 4.4f;
        try { lfRb = Kinematic(lfCar); } catch { lfRb = null; }
        // (its floor, walls, ceiling, top and underside: blood on them is fluid of their own, going along)
        AddCarrier("the lift's car", lfCar, HpCol(lfCar), new Vector3(-1.27f, -0.13f, -1.135f), new Vector3(1.27f, 2.75f, 1.195f), new Vector3(-LfW, 0f, -1.12f), new Vector3(LfW, 0f, 1.12f));        for (int f = 0; f < 2; f++)
            for (int k = 0; k < 2; k++)
            {
                var d = lfDoor[f * 2 + k] = HpAt($"Lift door {f} {(k == 0 ? "L" : "R")}");
                if (d == null) return "lift: a door MISSING";
                lfShut[f * 2 + k] = (Vector3)d.position + new Vector3(f == 0 ? (k == 0 ? LfSlide : -LfSlide) : 0f, 0f, 0f);
                try { Kinematic(d); } catch { }
                AddCarrier("a door of the lift", d, HpCol(d), new Vector3(-0.52f, 0.015f, -0.03f), new Vector3(0.52f, 2.33f, 0.03f), default, default, false);
            }
        lfTop = lfShut[2].y - lfShut[0].y;
        lfOpen[0] = 1f; lfOpen[1] = 0f;
        lfY = lfV = 0f; lfFloor = 0; lfTo = -1; lfFalls = false; lfReadyAt = 0f; lfKeyed[0] = lfKeyed[1] = false; lfShown = -1;
        return $"lift found (rises {lfTop:0.0} m{(lfRb != null ? "" : ", moved without a body of its own")})";
    }
    private void DropLift() { lfCar = null; lfRb = null; lfPinch.Clear(); squash.Clear(); lfTo = -1; lfFalls = false; DropCarriers(); }

    private readonly bool[] lfKeyed = new bool[2];               // that floor's doors held open with the key
    private int lfShown = -1;

    /// <summary>one of the lift's buttons was pressed (null: it isn't the lift's)</summary>
    private string LiftTouch(string n, float now)
    {
        if (!n.StartsWith("Lift ")) return null;
        if (lfCar == null) return "";
        int f = n.EndsWith("1") ? 1 : 0;
        if (n.StartsWith("Lift call")) return LiftGo(f, true, now);
        if (n.StartsWith("Lift go")) return LiftGo(f, false, now);
        if (n.StartsWith("Lift brake"))
        {
            if (lfFalls) return "";
            if (lfY < 0.4f) return "The lift is at the bottom: there is nowhere to fall";
            lfFalls = true; lfTo = 0; lfV = Math.Min(lfV, 0f);
            HazSound(HazardSound.Snap, LiftMid + new Vector3(0f, 2.6f, 0f), 0.9f, 30f, 0.8f);
            return "The lift's cable snaps!";
        }
        if (n.StartsWith("Lift doors"))
        {
            if (n.EndsWith("car")) { if (lfTo >= 0) return ""; f = lfFloor; }
            lfKeyed[f] = !lfKeyed[f];
            lfDoorAt = now;
            return lfKeyed[f] ? "The lift's doors are held open" : "The lift's doors close";
        }
        return "";
    }
    private string LiftGo(int f, bool call, float now)
    {
        if (lfFalls || now < lfReadyAt) return "The lift isn't answering";
        if (lfTo >= 0) return "The lift is on its way";
        if (f == lfFloor) return call ? "The lift is here" : "";
        lfTo = f; lfWaitAt = now; lfDoorAt = now;
        return f == 1 ? "The lift goes up" : "The lift comes down";
    }
    private void ShowLift()
    {
        for (int f = 0; f < 2; f++)
        {
            TouchLight(f == 0 ? "Lift call 0" : "Lift call 1", lfTo == f);
            TouchLight(f == 0 ? "Lift go 0" : "Lift go 1", lfTo == f);
            TouchLight(f == 0 ? "Lift doors 0" : "Lift doors 1", lfKeyed[f]);
        }
        TouchLight("Lift doors car", lfTo < 0 && lfKeyed[lfFloor]);
        TouchLight("Lift brake car", lfFalls); TouchLight("Lift brake 0", lfFalls); TouchLight("Lift brake 1", lfFalls);
        int at = lfY > lfTop * 0.5f ? 1 : 0;
        if (at == lfShown) return;
        lfShown = at;
        for (int f = 0; f < 2; f++) { HpAt(f == 0 ? "Lift shows 0" : "Lift shows 1")?.gameObject.SetActive(f == at); HpAt(f == 0 ? "Lift car shows 0" : "Lift car shows 1")?.gameObject.SetActive(f == at); }
    }    private Vector3 LiftMid => new Vector3(lfAt.x, lfAt.y + lfY, lfAt.z);

    private bool InCar(Vector3 p, float more = 0f) => MathF.Abs(p.x - lfAt.x) < LfW + more && p.z > LfDoorZ + 0.04f - more && p.z < lfAt.z + 1.12f + more && p.y > lfAt.y + lfY - 0.15f - more && p.y < lfAt.y + lfY + LfH;

    private void StepLift(float dt, float now)
    {
        if (lfCar == null) return;
        StepSquash(now);
        // the player: carried, never crushed
        bool meIn = false, meUnder = false, meInDoor = false;
        Vector3 me = default;
        if (player != null && !player.WasCollected)
        {
            me = player.transform.position;
            meIn = InCar(me + new Vector3(0f, 0.3f, 0f));
            bool inShaft = MathF.Abs(me.x - lfAt.x) < LfW + 0.2f && me.z > LfDoorZ - 0.1f && me.z < lfAt.z + 1.2f;
            meUnder = inShaft && !meIn && me.y < lfAt.y + lfY;
            meInDoor = MathF.Abs(me.x - lfAt.x) < 1.15f && MathF.Abs(me.z - LfDoorZ) < 0.42f;
        }
        bool moving = lfTo >= 0;
        // the doors: shut before it goes (a moment later whatever stands in them, but the player)
        for (int f = 0; f < 2; f++)
        {
            float want = lfKeyed[f] || (!moving && f == lfFloor && now >= lfReadyAt) ? 1f : 0f, go = 0.75f * dt / LfSlide;
            if (want < lfOpen[f] && meInDoor && !lfFalls && MathF.Abs(me.y - (lfAt.y + f * lfTop)) < 1.2f) want = 1f;
            if (want < lfOpen[f] && lfOpen[f] < 0.45f && lfOpen[f] > 0.12f && SomebodyInDoor(f)) { want = lfOpen[f]; }          // (they lie against him)
            if (MathF.Abs(want - lfOpen[f]) < 1e-4f) continue;
            lfOpen[f] = want > lfOpen[f] ? Math.Min(want, lfOpen[f] + go) : Math.Max(want, lfOpen[f] - go * (lfFalls ? 3f : 1f));
            for (int k = 0; k < 2; k++) lfDoor[f * 2 + k].position = lfShut[f * 2 + k] + new Vector3((k == 0 ? -LfSlide : LfSlide) * lfOpen[f], 0f, 0f);
        }
        if (moving)
        {
            float to = lfTo * lfTop, gap = to - lfY;
            bool shut = lfOpen[lfFloor] < 0.02f || lfKeyed[lfFloor] && now - lfWaitAt > 0.8f || (lfOpen[lfFloor] < 0.5f && now - lfWaitAt > 2.6f);
            bool goes = lfFalls || (shut && !(meUnder && gap < 0f));
            if (goes)
            {
                if (lfFalls) lfV -= 9.81f * dt;
                else
                {
                    // eased off before it stops
                    // (and slow while it grinds through somebody in the doorway)
                    float want = MathF.Sign(gap) * Math.Min(now - lfGripAt < 0.12f ? 0.16f : LfSpeed, MathF.Sqrt(2f * 1.1f * Math.Abs(gap)) + 0.04f);
                    lfV += Math.Clamp(want - lfV, -1.6f * dt, 1.6f * dt);
                    if (MathF.Sign(want) == MathF.Sign(lfV) && MathF.Abs(lfV) > MathF.Abs(want)) lfV = want;
                }
                float dy = lfV * dt;
                bool there = lfFalls ? lfY + dy <= 0f : MathF.Abs(dy) >= MathF.Abs(gap) || MathF.Abs(gap) < 0.003f;
                if (there) dy = to - lfY;
                lfY += dy;
                var p = LiftMid;
                if (lfRb != null) lfRb.MovePosition(p); else lfCar.position = p;
                if (meIn && dy != 0f) RideLift(dy);
                if (now >= lfSoundAt && !lfFalls) { lfSoundAt = now + 1.0f; HazSound(HazardSound.LiftRun, p + new Vector3(0f, 1.2f, 0f), 0.32f, 13f); }
                Pinch(dt, now);
                if (lfV < 0f || dy < 0f) UnderCar(dt, now);
                if (there)
                {
                    float v = MathF.Abs(lfV);
                    lfFloor = lfTo; lfTo = -1; lfV = 0f; lfRidesSL++;
                    if (lfFalls) { lfFalls = false; lfReadyAt = now + 2.2f; LiftLands(v, now); }
                    else HazSound(HazardSound.Ding, p + new Vector3(0f, 2.2f, 0f), 0.35f, 16f, lfFloor == 1 ? 1.12f : 1f);
                }
            }
        }
        LetGoOfCaught(now);
        MoveCarriers();                                         // (its doors have just been moved: their blood with them)
        ShowLift();
    }

    private void RideLift(float dy)
    {
        try
        {
            var ride = player.RideBody1025();
            if (ride != null && lfRb != null && ride.Pointer == lfRb.Pointer) { lfPlayerHow = "by the game"; return; }
        }
        catch { }
        try { var cc = player.Controller; if (cc == null || !cc.enabled) return; cc.Move(new UnityEngine.Vector3(0f, dy, 0f)); lfPlayerHow = "by us"; }
        catch (Exception e) { lfPlayerHow = $"not: {e.Message}"; }
    }

    private bool SomebodyInDoor(int f)
    {
        float y = lfAt.y + f * lfTop;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - new Vector3(lfAt.x, y + 0.8f, LfDoorZ)).magnitude > 2.6f) continue;
            foreach (var (_, rb, sh, _) in PartsOwn(b))
            {
                var bb = sh.bounds;
                if (bb.min.z < LfDoorZ + 0.03f && bb.max.z > LfDoorZ - 0.03f && bb.max.x > lfAt.x - 1f && bb.min.x < lfAt.x + 1f && bb.max.y > y && bb.min.y < y + 2.3f) return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------------ caught in the doorway
    // What lies through a doorway goes along with the car (its floor lifts it, or it hangs over the doorway's sill as the car goes down) until one of the car's edges comes
    // to the doorway's other one. From where there is less room than it is thick it is caught: let through the car and held between the two, blood out both ways, crushed
    // flatter as the car grinds on (slowly: the motor has to work), and torn through, ragged, once there is a third of the room it needs.
    private sealed class Caught { public float Thick, Since, SprayAt, NextAt, Seen, Flat; public int Step, Tries; public bool Through; public Collider Sh; }
    private readonly Dictionary<IntPtr, Caught> lfPinch = new();
    private float lfGripAt = -9f;
    private int lfCaughtSL, lfTornSL;

    private void Pinch(float dt, float now)
    {
        bool rising = lfV > 0f;
        IntPtr own = OwnBody();
        for (int f = 0; f < 2; f++)
        {
            float floor = lfAt.y + f * lfTop, sill = lfAt.y + lfY, lintel = floor + 2.32f;
            for (int k = 0; k < 2; k++)
            {
                // the two gaps that close this way: its floor's edge and its roof's against the doorway's top, its ceiling's and its underside's against the sill
                float lo = rising ? (k == 0 ? sill + 0.01f : sill + LfH) : floor, hi = rising ? lintel : (k == 0 ? sill + 2.45f : sill - 0.10f);
                float gap = hi - lo;
                if (gap > 0.7f || gap < -0.45f) continue;
                bool closing = gap + MathF.Abs(lfV) * dt * 1.6f > 0f;              // (an edge that went by the other one long ago catches nobody any more)
                foreach (var b in bodies)
                {
                    if (b == null || b.WasCollected || b.Pointer == own) continue;
                    var ch = b.Chest?.Body;
                    if (ch == null) continue;
                    Vector3 cc = ch.worldCenterOfMass;
                    if (MathF.Abs(cc.x - lfAt.x) > 2.6f || MathF.Abs(cc.z - LfDoorZ) > 2.6f || cc.y < lo - 2.2f || cc.y > hi + 2.2f) continue;
                    foreach (var (z, rb, sh, piece) in new List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>(PartsNow(b)))
                    {
                        var bb = sh.bounds;
                        if (bb.min.z > LfDoorZ - 0.03f || bb.max.z < LfDoorZ + 0.03f || bb.max.x < lfAt.x - 1.0f || bb.min.x > lfAt.x + 1.0f || bb.max.y < Math.Min(lo, hi) - 0.02f || bb.min.y > Math.Max(lo, hi) + 0.02f) continue;
                        lfPinch.TryGetValue(rb.Pointer, out var q);
                        if (q != null && q.Through) continue;
                        if (!SpanAt(sh, bb, LfDoorZ, lfAt.x - 1.0f, lfAt.x + 1.0f, out float y0, out float y1, out float xm)) continue;
                        if (q == null)
                        {
                            if (!closing) continue;
                            float thick = y1 - y0;
                            if (thick < 0.02f || thick < gap + 0.004f || (y0 + y1) * 0.5f < Math.Min(lo, hi) - 0.03f || (y0 + y1) * 0.5f > Math.Max(lo, hi) + 0.03f) continue;
                            lfPinch[rb.Pointer] = q = new Caught { Thick = Math.Clamp(thick, 0.04f, 0.45f), Since = now, Sh = sh };
                            lfCaughtSL++;
                            if (HpCol(lfCar) is { } car) try { Physics.IgnoreCollision(sh, car, true); } catch { }
                            HpSay($"body {b.Id}'s {z.name} caught between the lift and its doorway ({q.Thick * 100f:0} cm thick there, the car {(lfFalls ? "falling" : rising ? "going up" : "going down")} at {MathF.Abs(lfV):0.0} m/s)");
                        }
                        q.Seen = now;
                        lfGripAt = now;
                        CrushAt(b, b.Id, z, rb, sh, piece, q, new Vector3(xm, (lo + hi) * 0.5f, LfDoorZ), (y0 + y1) * 0.5f, gap, now, dt);
                    }
                }
            }
        }
    }

    private void CrushAt(RagdollBody b, int id, HitZone z, Rigidbody rb, Collider sh, bool piece, Caught q, Vector3 at, float mid, float gap, float now, float dt)
    {
        float c = Math.Clamp(1f - gap / q.Thick, 0f, 1f);
        var region = RegionOf(z);
        bool trunk = Trunkish(region), head = region == BodyRegion.Head;
        // held where he is caught
        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(v.x * 0.5f, Math.Clamp((at.y - mid) * 32f, -1.2f, 1.2f) + StepFall, v.z * 0.5f);
        rb.WakeUp();
        // (177: pressed in as the edges close on him, not in three jumps)
        if (!head && c > 0.05f && Math.Min(c * 1.55f, 0.9f) > q.Flat + 0.05f) { q.Flat = Math.Min(c * 1.55f, 0.9f); FlattenUnder(b, z, rb, q.Flat, false); }
        int step = c > 0.55f ? 3 : c > 0.32f ? 2 : c > 0.08f ? 1 : 0;
        if (step > q.Step)
        {
            q.Step = step;
            GoreSound(GoreMix.Kind.Crunch, at, trunk || head ? 0.9f : 0.7f, 0.95f - 0.08f * step);
            NoteBleeding(at);
            HeadBlood(at, new Vector3(Gauss() * 0.3f, 0.25f, -1f), 0.45f + 0.15f * step, 8 + 8 * step, now);
            HeadBlood(at, new Vector3(Gauss() * 0.3f, 0.25f, 1f), 0.45f + 0.15f * step, 8 + 8 * step, now);
            if (!head) { q.Flat = Math.Max(q.Flat, 0.3f * step); FlattenUnder(b, z, rb, Math.Min(q.Flat, 0.9f)); }
            if ((trunk || head) && step >= 2) { try { if (!b.Dead) b.Kill(); } catch { } }
            if (head && step == 2 && HeadsK > 0f) { GrindHead(b, id, at, new Vector3(0f, 0f, rb.worldCenterOfMass.z > LfDoorZ ? 1f : -1f), 0f, now, out _, out bool broke, "the lift"); if (broke) q.NextAt = now + 0.35f; }
        }
        if (c > 0.05f)
        {
            try
            {
                var inj = b.Injuries;
                if (inj != null)
                {
                    NoteMachineCrush(inj.Pointer, z.Pointer, false, Math.Clamp(0.25f + 0.75f * c, 0.25f, 0.95f), at + new Vector3(0f, 0.05f, 0f), Vector3.up, true, 0.4f, 40000f);
                    if (!head && c > 0.35f) NoteCrushOpen(inj.Pointer, z.Pointer, false, Math.Clamp(c, 0.35f, 0.9f), Vector3.up);
                }
            }
            catch { }
            if (now >= q.SprayAt)
            {
                q.SprayAt = now + 0.09f;
                HeadBlood(at + new Vector3(Gauss() * 0.05f, 0f, 0f), new Vector3(Gauss() * 0.7f, 0.1f + 0.4f * Rand(), Rand() < 0.5f ? -1f : 1f), 0.35f + 0.5f * c, 5, now);
            }
        }
        if (gap > Math.Max(0.35f * q.Thick, 0.025f) || now < q.NextAt) return;
        // no room left: torn through there
        q.Tries++;
        bool done = TearAtEdge(b, id, z, rb, sh, piece, at, trunk, head, now, out string how);
        q.NextAt = now + 0.25f;
        q.Through = done || q.Tries >= 3;
        if (!q.Through) return;
        if (done) lfTornSL++;
        else SquashPart(b, z, rb, sh, "the lift's edge", now, HpCol(lfCar));
        for (int s = -1; s <= 1; s += 2) HeadBlood(at, new Vector3(Gauss() * 0.4f, 0.35f, s), 0.9f, trunk || head ? 34 : 18, now);
        GoreSound(GoreMix.Kind.Burst, at, 0.95f, 0.85f);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int i = 0; i < (trunk ? 7 : 4); i++)
                Throw(at + new Vector3(Gauss() * 0.06f, 0f, 0f), new Vector3(Gauss() * 0.8f, 0.2f + 0.6f * Rand(), (Rand() < 0.5f ? -1f : 1f) * (0.4f + 1.1f * Rand())), 0.007f + 0.016f * Rand() * Rand(), Rand() < 0.75f ? (byte)0 : (byte)2, b.Pointer, id, now);
        HpSay($"body {id}'s {z.name} crushed through between the lift and its doorway {now - q.Since:0.00} s after it was caught: {how}");
    }

    // torn across where the edges met, by what it is; along the doorway rather than through it: squashed only
    private bool TearAtEdge(RagdollBody b, int id, HitZone z, Rigidbody rb, Collider sh, bool piece, Vector3 at, bool trunk, bool head, float now, out string how)
    {
        how = "";
        var n = new Vector3(0f, 0f, 1f);
        if (head)
        {
            if (HeadsK <= 0f) { how = "his head only squashed (heads don't break: the setting)"; return false; }
            GrindHead(b, id, at, new Vector3(0f, 0f, rb.worldCenterOfMass.z > LfDoorZ ? 1f : -1f), 0f, now, out how, out bool broke, "the lift");
            return broke;
        }
        var t = HumanoidTissue.Of(b);
        float along = 1f;
        Vector3 rest = default;
        if (t != null)
        {
            rest = t.RestPoint(z, at);
            Vector3 r2 = t.RestPoint(z, at + n * 0.05f);
            if (IsFiniteV(rest) && IsFiniteV(r2)) { var d = r2 - rest; float m = d.magnitude; if (m > 1e-4f) along = MathF.Abs(d.y) / m; }
            else rest = new Vector3(float.NaN, 0f, 0f);
        }
        if (along < 0.42f) { how = "he lies along it: squashed, not torn"; return false; }
        if (!trunk && !piece && t != null && IsFiniteV(rest) && LimbsK > 0f && !limbsBroken && !tornBroken && !bladeFailed)
        {
            if (!tornStates.TryGetValue((id, z.Index), out var st) || st == null) tornStates[(id, z.Index)] = st = new TornState();
            if (st.Done > 0) { how = "its end is torn already"; return true; }
            st.Done = 2;
            limbCutAt[(id, HumanoidTissue.ChainOf(z))] = now;
            limbJobs.Add(new LimbJob { B = b, Zone = z, Id = id, RestY = rest.y, Way = Unit(new Vector3(Gauss() * 0.2f, 0.15f, rb.worldCenterOfMass.z > LfDoorZ ? 1f : -1f)), Hard = 1.2f, Burst = true, Why = "the lift", Quick = true, Since = now, NotBefore = now, Fling = 0.25f });
            how = "torn off there";
            return true;
        }
        string words = "";
        if (trunk && !piece && LimbsK > 0f && !limbsBroken && !tornBroken && !bladeFailed && tornMat != null)
        {
            var p = at;
            var cn = Unit(n + new Vector3(Gauss() * 0.10f, Gauss() * 0.10f, 0f));
            SlicesNow(b);
            int made = Chop(b, rb, p, cn, new Vector3(0f, lfV >= 0f ? 1f : -1f, 0f), 0.30f, true, false, ref words, 0.40f);
            if (made <= 0) { how = $"the game wouldn't cut his trunk ({words.Trim()})"; return false; }
            NewCutPlane(b, p, cn, out p, out cn);
            fallAparts.Add(new FallApart { B = b, Id = id, P = at, N = Vector3.up, Big = 0.2f, At = now, Waves = 0, Stage = 2, CutPart = z, CutP = p, CutN = cn, CutAt = now, NextAt = now, Why = "the lift", Gently = true });
            how = $"his trunk torn through ({words.Trim()})";
            return true;
        }
        int cut = Chop(b, rb, at, n, new Vector3(0f, lfV >= 0f ? 1f : -1f, 0f), trunk ? 0.32f : 0.16f, true, false, ref words, trunk ? 0.45f : 0.22f, piece);
        if (cut > 0) { ownChopAt = -9f; sawCutBody = b.Pointer; sawCutAt = now; }
        how = cut > 0 ? $"cut ({words.Trim()})" : $"not cut by the game ({words.Trim()})";
        return cut > 0;
    }

    // how thick it is where the doorway's plane goes through it, and where
    private static bool SpanAt(Collider sh, Bounds bb, float z, float xLo, float xHi, out float y0, out float y1, out float xm)
    {
        y0 = float.MaxValue; y1 = float.MinValue; xm = 0f;
        float x0 = Math.Max(bb.min.x, xLo), x1 = Math.Min(bb.max.x, xHi), h = (bb.max.y - bb.min.y) / 14f;
        int n = 0;
        for (int i = 0; i < 6; i++)
            for (int j = 0; j < 14; j++)
            {
                var p = new Vector3(x0 + (x1 - x0) * (i + 0.5f) / 6f, bb.min.y + h * (j + 0.5f), z);
                Vector3 q = sh.ClosestPoint(p);
                if ((q - p).sqrMagnitude > 1e-7f) continue;
                y0 = Math.Min(y0, p.y - h * 0.5f); y1 = Math.Max(y1, p.y + h * 0.5f); xm += p.x; n++;
            }
        if (n == 0) return false;
        xm /= n;
        return true;
    }

    private void LetGoOfCaught(float now)
    {
        if (lfPinch.Count == 0 || lfTo >= 0) return;
        foreach (var q in lfPinch.Values) if (!q.Through && q.Sh != null && !q.Sh.WasCollected && HpCol(lfCar) is { } car) try { Physics.IgnoreCollision(q.Sh, car, false); } catch { }
        lfPinch.Clear();
    }
    // who is under it goes down with it, and is squashed at the bottom
    private void UnderCar(float dt, float now)
    {
        float bottom = lfAt.y + lfY - 0.10f, ground = lfAt.y - LfPit;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || !((Vector3)ch.worldCenterOfMass is var cc) || MathF.Abs(cc.x - lfAt.x) > 1.9f || MathF.Abs(cc.z - lfAt.z) > 2.2f || cc.y > bottom + 0.8f) continue;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                Vector3 c = rb.worldCenterOfMass;
                if (MathF.Abs(c.x - lfAt.x) > LfW || c.z < LfDoorZ + 0.05f || c.z > lfAt.z + 1.15f || c.y > bottom + 0.05f) continue;
                var bb = sh.bounds;
                if (bb.max.y < bottom - 0.01f) continue;
                Vector3 v = rb.linearVelocity;
                if (v.y > lfV) { rb.linearVelocity = new Vector3(v.x * 0.7f, lfV, v.z * 0.7f); rb.WakeUp(); }
                if (bottom - ground < 0.24f) { if (SquashPart(b, z, rb, sh, "the lift", now, HpCol(lfCar))) lfUnderSL++; }
            }
        }
    }

    // the car at the bottom at `v` m/s: who stood in it lands with it
    private void LiftLands(float v, float now)
    {
        lfDropsSL++;
        var mid = LiftMid;
        HazSound(HazardSound.TrainHit, mid, 1f, 60f, 0.75f);
        HazSound(HazardSound.Clank, mid, 0.9f, 40f, 0.7f);
        for (int i = 0; i < 26; i++) { float a = 6.2832f * Rand(); FxBit(0, mid + new Vector3(MathF.Cos(a) * 1.1f, 0.05f, MathF.Sin(a) * 1.0f), new Vector3(MathF.Cos(a) * 0.5f, 0.3f + 0.5f * Rand(), MathF.Sin(a) * 0.5f), 1.6f + 1.5f * Rand(), 0.12f + 0.18f * Rand()); }
        IntPtr own = OwnBody();
        int men = 0;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || !InCar(ch.worldCenterOfMass, 0.3f)) continue;
            int id = b.Id;
            men++;
            if (!fallStates.TryGetValue(id, out var f) || f.Body != b.Pointer) fallStates[id] = f = new FallState { Body = b.Pointer };
            fallWhy = "the lift's fall";
            try
            {
                foreach (var (z, rb, sh, piece) in new List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>(PartsNow(b)))
                {
                    if (piece || !InCar(rb.worldCenterOfMass, 0.1f)) continue;
                    Vector3 c = rb.worldCenterOfMass;
                    // (what stands lowest takes most of it)
                    float low = Math.Clamp(1f - (c.y - mid.y) / 1.9f, 0.35f, 1f);
                    PartLands(b, id, z, f, new Vector3(c.x, mid.y + 0.02f, c.z), Vector3.up, 9f + v * 0.95f * low, now);
                }
            }
            finally { fallWhy = "the fall"; }
        }
        HpSay($"the lift fell and struck the bottom at {v:0.0} m/s with {men} CARL(s) in it");
    }

    // ======================================================================== squashed flat (the lift, the ironer)
    private sealed class Squash { public RagdollBody B; public HitZone Z; public Rigidbody Rb; public float Since; public int Step; public string Why; }
    private readonly List<Squash> squash = new();
    private readonly HashSet<IntPtr> squashed = new();
    private int squashSL;
    // this part pressed flat from above in three steps, the machine-crushing gore over it; `off` is let through it. false: done already
    private bool SquashPart(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, string why, float now, Collider off = null)
    {
        if (squashed.Count > 400) squashed.Clear();
        if (!squashed.Add(rb.Pointer)) return false;
        squash.Add(new Squash { B = b, Z = z, Rb = rb, Since = now, Why = why });
        squashSL++;
        if (off != null) try { Physics.IgnoreCollision(sh, off, true); } catch { }
        var r = RegionOf(z);
        bool vital = Trunkish(r) || r == BodyRegion.Head;
        Vector3 c = rb.worldCenterOfMass;
        float a = 6.2832f * Rand();
        HeadBlood(c, Unit(new Vector3(MathF.Cos(a), 0.12f, MathF.Sin(a))), 0.9f, vital ? 30 : 11, now);
        GoreSound(vital ? GoreMix.Kind.Burst : GoreMix.Kind.Crunch, c, vital ? 0.9f : 0.6f, 0.8f + 0.15f * Rand());
        NoteBleeding(c);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int k = 0; k < (vital ? 5 : 2); k++) { float q = 6.2832f * Rand(); Throw(c, new Vector3(MathF.Cos(q), 0.2f + 0.3f * Rand(), MathF.Sin(q)) * ((0.9f + 2f * Rand()) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f)), 0.005f + 0.01f * Rand(), r == BodyRegion.Head && Rand() < 0.6f ? (byte)1 : (byte)0, b.Pointer, b.Id, now); }
        if (vital) { try { if (!b.Dead) b.Kill(); } catch { } }
        HpSay($"body {b.Id}'s {z.name} squashed flat by {why}");
        return true;
    }
    private void StepSquash(float now)
    {
        for (int i = squash.Count - 1; i >= 0; i--)
        {
            var u = squash[i];
            bool gone = u.B == null || u.B.WasCollected || u.Z == null || u.Z.WasCollected || u.Rb == null || u.Rb.WasCollected;
            if (gone || now - u.Since > 1.3f) { squash.RemoveAt(i); continue; }
            if (u.Step < 9 && now - u.Since >= u.Step * 0.036f) { u.Step++; FlattenUnder(u.B, u.Z, u.Rb, u.Step / 9f, u.Step % 3 == 0); }      // (177: smoothly; in three jumps his skin popped flat)
            try
            {
                var inj = u.B.Injuries;
                if (inj == null) continue;
                Vector3 c = u.Rb.worldCenterOfMass;
                NoteMachineCrush(inj.Pointer, u.Z.Pointer, false, 0.95f, c + new Vector3(0f, 0.07f, 0f), Vector3.up, false, 3f, 40000f);
                if (RegionOf(u.Z) != BodyRegion.Head) NoteCrushOpen(inj.Pointer, u.Z.Pointer, false, 0.95f, Vector3.up);
            }
            catch { }
        }
    }

    private string LiftStatus()
    {
        if (lfCar == null) return "lift MISSING";
        string s = $"lift {(lfFalls ? "falling" : lfTo >= 0 ? "moving" : "waiting")} at {lfY:0.0} m (rides {lfRidesSL}, caught in its doorways {lfCaughtSL}, torn through there {lfTornSL}, under it {lfUnderSL}, dropped {lfDropsSL}{(lfPlayerHow.Length > 0 ? $"; you carried {lfPlayerHow}" : "")}); squashed flat {squashSL}";
        lfRidesSL = lfCaughtSL = lfTornSL = lfUnderSL = lfDropsSL = squashSL = 0;
        return s;
    }
}