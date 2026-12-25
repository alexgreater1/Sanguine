using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (178) The ski town's lift: chairs on an endless cable up the mountain (179: 41 m up, 22 chairs; its bends are "Lift cable N" in the map) and down again (LiftAt: the same sums as the editor's SnowWild.cs), at three speeds, both ways to the
/// top a wheel at each end. A chair takes who stands or lies in its way: slowly he sits down on it and rides up; if it comes fast, or he lies badly, he is caught by an arm, a leg or his
/// head up at the chair's grip and hangs there, till the cable goes round a wheel: what was caught goes between cable and wheel, is crushed and torn off, and the rest of him falls.
/// The player rides by standing before a chair looking up the hill, or by jumping on. Token rides one of them.
/// </summary>
internal sealed partial class FlowCore
{
    private const float SkX = 28f, SkR = 1.8f, SkHang = 3.0f;
    private static (float Z, float Y)[] SkUp = { (3f, 3.6f), (11f, 6.0f), (26f, 11.2f), (35f, 12.0f) };      // (read from the map: SetupSkiLift)
    private static float SkTopZ => SkUp[^1].Z;
    private static readonly float[] SkSpeeds = { 1.8f, 3.3f, 6.2f };
    private sealed class SkiChair { public Transform T; public Rigidbody Rb; public float S; public Vector3 At, Was; public Quaternion Q; public readonly List<SkiRider> On = new(); }
    private sealed class SkiRider
    {
        public RagdollBody B; public int Id; public ConfigurableJoint J, J2; public Rigidbody Rb; public HitZone Z;
        public bool Hung, Head, Off; public float At, WheelAt, CrunchAt, TryAt; public int Tries, Wheels; public Vector3 A0, A1;
        public readonly List<Collider> Through = new();
    }
    private readonly List<SkiChair> sklChairs = new();
    private readonly Dictionary<IntPtr, float> sklFree = new();                  // not taken again till
    private Transform sklBase, sklTop, sklToken; private Station sklSt;
    private Vector3 sklTokenP; private Quaternion sklTokenQ; private int sklTokenOn = -1;
    private float sklNow, sklLen, sklHumAt, sklPlayerAt; private int sklLevel, sklSatSL, sklHungSL, sklWheelSL, sklFellSL, sklPlayerSL, sklHitSL;
    private string sklPlayerHow = "";

    private static float SkRun() { float l = 0f; for (int i = 0; i + 1 < SkUp.Length; i++) { float dz = SkUp[i + 1].Z - SkUp[i].Z, dy = SkUp[i + 1].Y - SkUp[i].Y; l += MathF.Sqrt(dz * dz + dy * dy); } return l; }
    // where the cable is s metres on (0 = the foot of the way up), and the way it goes there; wheel: 1 on the top one, -1 on the lower one, else 0
    private static void LiftAt(float s, out Vector3 at, out Vector3 dir, out int wheel)
    {
        float run = SkRun(), half = run + MathF.PI * SkR;
        s -= half * 2f * MathF.Floor(s / (half * 2f));
        bool down = s >= half;
        if (down) s -= half;
        float sg = down ? -1f : 1f;
        wheel = 0;
        if (s < run)
        {
            float q = down ? run - s : s;
            for (int i = 0; i + 1 < SkUp.Length; i++)
            {
                float dz = SkUp[i + 1].Z - SkUp[i].Z, dy = SkUp[i + 1].Y - SkUp[i].Y, l = MathF.Sqrt(dz * dz + dy * dy);
                if (q <= l || i + 2 == SkUp.Length) { float k = q / l; at = new Vector3(SkX + sg * SkR, SkUp[i].Y + dy * k, SkUp[i].Z + dz * k); dir = new Vector3(0f, dy / l * sg, dz / l * sg); return; }
                q -= l;
            }
        }
        float an = (s - run) / SkR;
        var c = down ? SkUp[0] : SkUp[^1];
        wheel = down ? -1 : 1;
        at = new Vector3(SkX + sg * MathF.Cos(an) * SkR, c.Y, c.Z + sg * MathF.Sin(an) * SkR);
        dir = new Vector3(-sg * MathF.Sin(an), 0f, sg * MathF.Cos(an));
    }

    private string SetupSkiLift()
    {
        sklChairs.Clear();
        sklSt = snBoard.Of("Lift");
        sklBase = SnAt("Lift wheel base"); sklTop = SnAt("Lift wheel top");
        var bends = new List<(float, float)>();
        for (int i = 0; i < 40; i++) { var t = SnAt($"Lift cable {i}"); if (t == null) break; bends.Add((t.position.z, t.position.y)); }
        SkUp = bends.Count > 1 ? bends.ToArray() : new[] { (3f, 3.6f), (11f, 6.0f), (26f, 11.2f), (35f, 12.0f) };
        sklLen = 2f * (SkRun() + MathF.PI * SkR);
        int all = 0; while (all < 60 && SnAt($"Chair {all}") != null) all++;
        for (int i = 0; i < all; i++)
        {
            var t = SnAt($"Chair {i}");
            if (t == null) break;
            SnLoose(t);
            var c = new SkiChair { T = t, S = i * sklLen / all, At = t.position, Was = t.position, Q = t.rotation };
            try { c.Rb = Kinematic(t); c.Rb.interpolation = RigidbodyInterpolation.Interpolate; } catch { }
            sklChairs.Add(c);
        }
        sklToken = SnAt("Token"); sklTokenOn = -1;
        foreach (var k in snAt.Keys) if (k.StartsWith("Token rides ") && int.TryParse(k.Substring(12), out int n)) sklTokenOn = n;
        if (sklToken != null && sklTokenOn >= 0 && sklTokenOn < sklChairs.Count)
        {
            var c = sklChairs[sklTokenOn];
            var inv = Quaternion.Inverse(c.Q);
            sklTokenP = (Vector3)(inv * ((Vector3)sklToken.position - c.At));
            sklTokenQ = inv * sklToken.rotation;
        }
        if (sklSt != null) sklSt.Running = true;                    // (it runs from the start, slowly)
        sklLevel = 0; sklNow = 0f;
        return sklChairs.Count > 0 ? $"ski lift found ({sklChairs.Count} chairs, {sklLen:0} m of cable, {SkUp[^1].Y - SkUp[0].Y:0} m up)" : "NO ski lift";
    }
    private void DropSkiLift()
    {
        foreach (var c in sklChairs) foreach (var r in c.On) SkiLetGo(r);
        sklChairs.Clear(); sklFree.Clear(); sklBase = sklTop = sklToken = null; sklSt = null; sklNow = 0f;
    }

    private string SkiLiftButton(int want)
    {
        if (sklSt == null) return "";
        if (want == 2) { if (!sklSt.Running) { sklSt.Running = true; sklLevel = 0; return "The lift starts"; } sklLevel = (sklLevel + 1) % 3; return sklLevel == 0 ? "The lift slows down again" : sklLevel == 1 ? "The lift runs faster" : "The lift runs MUCH too fast"; }
        bool was = sklSt.Running;
        sklSt.Running = want > 0;
        if (want < 0) return was ? "The lift stops" : "The lift stands still already";
        return was ? "The lift is running already (blue: faster)" : "The lift starts";
    }

    // ======================================================================== each frame
    private void StepSkiLift(float dt, float now)
    {
        if (sklChairs.Count == 0 || sklSt == null) return;
        sklNow = Approach(sklNow, sklSt.Running ? SkSpeeds[sklLevel] : 0f, dt * 1.1f);
        float turn = -sklNow / SkR * 57.29578f * dt;
        if (sklNow > 0.001f)
        {
            if (sklBase != null) sklBase.localRotation = sklBase.localRotation * Quaternion.Euler(0f, turn, 0f);
            if (sklTop != null) sklTop.localRotation = sklTop.localRotation * Quaternion.Euler(0f, turn, 0f);
            if (now >= sklHumAt)
            {
                sklHumAt = now + 1.95f;
                // (heard at whichever wheel is nearer, softer at the towers on the way up)
                Vector3 p = new(SkX, SkUp[0].Y, SkUp[0].Z);
                float vol = 1f;
                if (CameraPos(out Vector3 cam))
                {
                    float d = 1e9f;
                    for (int i = 0; i < SkUp.Length; i++) { var q = new Vector3(SkX, SkUp[i].Y, SkUp[i].Z); float m = (q - cam).sqrMagnitude; if (m < d) { d = m; p = q; vol = i == 0 || i == SkUp.Length - 1 ? 1f : 0.6f; } }
                }
                HazSound(HazardSound.EscRun, p, (0.12f + 0.07f * sklLevel) * vol, 24f, 0.7f + 0.22f * sklLevel);
            }
        }
        for (int i = 0; i < sklChairs.Count; i++)
        {
            var c = sklChairs[i];
            if (c.T == null || c.T.WasCollected) continue;
            c.S += sklNow * dt;
            if (c.S >= sklLen) c.S -= sklLen;
            LiftAt(c.S, out Vector3 at, out Vector3 dir, out int wheel);
            c.Was = c.At; c.At = at;
            // it swings out as it goes round, the faster the farther; a little in the wind
            float sway = MathF.Sin(now * 0.9f + i * 1.7f) * 0.8f, outw = wheel != 0 ? Math.Min(26f, sklNow * sklNow / (SkR * 9.81f) * 40f) : 0f;
            var q = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z)) * Quaternion.Euler(sway * 0.6f, 0f, sway + outw);
            c.Q = Quaternion.Slerp(c.Q, q, 1f - MathF.Exp(-5f * dt));
            if (sklNow > 0.001f || MathF.Abs(sway) > 0f) { if (c.Rb != null) { c.Rb.MovePosition(at); c.Rb.MoveRotation(c.Q); } else c.T.SetPositionAndRotation(at, c.Q); }
            if (i == sklTokenOn && sklToken != null && !sklToken.WasCollected) sklToken.SetPositionAndRotation(at + (Vector3)(c.Q * sklTokenP), c.Q * sklTokenQ);
            for (int k = c.On.Count - 1; k >= 0; k--) if (!RideOn(c, c.On[k], wheel, dt, now)) { SkiLetGo(c.On[k]); c.On.RemoveAt(k); }
        }
        if (sklNow > 0.25f) TakeOnLift(now);
        PlayerOnLift(dt, now);
    }

    // who is in a chair's way
    private void TakeOnLift(float now)
    {
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var pel = b.Pelvis;
            if (pel == null || pel.WasCollected || !pel.detectCollisions) continue;
            Vector3 p = pel.worldCenterOfMass;
            if (p.x < 24.5f || p.x > 31.6f || p.z < -1f || p.z > SkTopZ + 4f) continue;
            if (sklFree.TryGetValue(b.Pointer, out float till) && now < till) continue;
            if (IsHeldNow(b)) continue;
            foreach (var c in sklChairs)
            {
                if (c.On.Count >= 2) continue;
                Vector3 l = (Vector3)(Quaternion.Inverse(c.Q) * (p - c.At));
                if (MathF.Abs(l.x) > 0.72f || l.z < -0.35f || l.z > 0.62f || l.y > -SkHang + 0.75f || l.y < -SkHang - 0.75f) continue;
                if (sklNow > 2.0f) { sklHitSL++; try { fallBlows.Add(new BodyBlow { Zone = b.Chest.Pointer, At = p, In = Unit((Vector3)(c.Q * new Vector3(0f, 0.1f, 1f))), J = Math.Min(30f * sklNow * sklNow, 480f), Wide = 0.09f, Fall = true }); BodyBlowAt = now; } catch { } GoreSound(GoreMix.Kind.Crunch, p, 0.8f, 0.85f); }
                bool up = b.Chest?.Body != null && ((Vector3)b.Chest.Body.worldCenterOfMass).y > p.y + 0.10f;
                float hang = sklLevel == 0 ? up ? 0.12f : 0.45f : sklLevel == 1 ? 0.55f : 0.85f;
                bool did = Rand() < hang && HangOnLift(c, b, now) || SitOnLift(c, b, l.x, now);
                if (did) sklFree[b.Pointer] = now + 6f; else sklFree[b.Pointer] = now + 3f;
                return;
            }
        }
    }
    private bool IsHeldNow(RagdollBody b) { try { return HeldLately(b.Pointer, Time.time, 0.4f); } catch { return false; } }

    private ConfigurableJoint LiftJoint(Rigidbody rb, Vector3 anchor, Rigidbody on, Vector3 to, float spring, float most)
    {
        var j = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.autoConfigureConnectedAnchor = false;
        j.anchor = anchor;
        j.connectedBody = on;
        j.connectedAnchor = to;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Free;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
        var d = new JointDrive { positionSpring = spring, positionDamper = spring * 0.075f, maximumForce = most };
        j.xDrive = d; j.yDrive = d; j.zDrive = d;
        j.enableCollision = true;
        return j;
    }

    private bool SitOnLift(SkiChair c, RagdollBody b, float x, float now)
    {
        try
        {
            if (c.Rb == null) return false;
            var pel = b.Pelvis; var chest = b.Chest?.Body;
            if (chest == null) return false;
            x = c.On.Count > 0 ? (c.On[0].A1.x > 0f ? -0.27f : 0.27f) : Math.Clamp(x, -0.27f, 0.27f);
            var r = new SkiRider { B = b, Id = b.Id, Rb = pel, At = now, A1 = new Vector3(x, 0f, 0f) };
            r.J = LiftJoint(pel, pel.transform.InverseTransformPoint(pel.worldCenterOfMass), c.Rb, new Vector3(x, -SkHang + 0.175f, -0.06f), 9000f, 2600f);
            r.J2 = LiftJoint(chest, chest.transform.InverseTransformPoint(chest.worldCenterOfMass), c.Rb, new Vector3(x, -SkHang + 0.53f, -0.10f), 900f, 420f);
            c.On.Add(r);
            sklSatSL++;
            HazSound(HazardSound.WoodKnock, pel.worldCenterOfMass, 0.35f, 14f, 0.8f);
            SnSay($"body {r.Id} TAKEN UP BY THE SKI LIFT, sitting ({sklNow:0.0} m/s)");
            return true;
        }
        catch (Exception e) { SnSay($"the lift couldn't seat body {b.Id}: {e.Message}"); return false; }
    }

    // caught by what of him is nearest the chair's hanger: a hand, a foot, his head
    private bool HangOnLift(SkiChair c, RagdollBody b, float now)
    {
        try
        {
            if (c.Rb == null) return false;
            HitZone best = null; Rigidbody rbB = null; float far = 1.7f;
            var grip = c.At + (Vector3)(c.Q * new Vector3(0f, -1.9f, -0.2f));
            foreach (var (z, rb, _, piece) in PartsOwn(b))
            {
                if (piece) continue;
                var r = RegionOf(z);
                float d = ((Vector3)rb.worldCenterOfMass - grip).magnitude + (r == BodyRegion.Head ? 0.55f : r == BodyRegion.Foot ? 0.1f : 0f);
                if (r is not (BodyRegion.Hand or BodyRegion.Foot or BodyRegion.Head) || d > far + 1f) continue;
                if (best == null || d < far) { far = d; best = z; rbB = rb; }
            }
            if (best == null || ApartFrom(b, rbB.transform, b.Chest.Body.transform)) return false;
            var h = new SkiRider { B = b, Id = b.Id, Z = best, Rb = rbB, Hung = true, Head = RegionOf(best) == BodyRegion.Head, At = now };
            Vector3 a = rbB.transform.InverseTransformPoint(rbB.worldCenterOfMass);
            h.A0 = (Vector3)(Quaternion.Inverse(c.Q) * ((Vector3)rbB.worldCenterOfMass - c.At));
            h.A1 = new Vector3(0f, h.Head ? -0.42f : -0.22f, -0.03f);
            h.J = LiftJoint(rbB, a, c.Rb, h.A0, 16000f, 5200f);
            // (the chair is no wall for what is caught on its hanger)
            foreach (var q in ChainOut(b, best)) if (q.Shape != null) foreach (var cc in SnColsOf(c.T)) { try { Physics.IgnoreCollision(q.Shape, cc, true); } catch { } }
            c.On.Add(h);
            sklHungSL++;
            HazSound(HazardSound.Clank, rbB.worldCenterOfMass, 0.5f, 22f, 0.7f);
            GoreSound(GoreMix.Kind.Crunch, rbB.worldCenterOfMass, 0.6f, 1.05f);
            SnSay($"body {h.Id} CAUGHT BY THE SKI LIFT by his {best.name}: hangs on the chair's grip ({sklNow:0.0} m/s)");
            return true;
        }
        catch (Exception e) { SnSay($"the lift couldn't catch body {b.Id}: {e.Message}"); return false; }
    }

    private void SkiLetGo(SkiRider r)
    {
        try { if (r.J != null && !r.J.WasCollected) Object.Destroy(r.J); } catch { }
        try { if (r.J2 != null && !r.J2.WasCollected) Object.Destroy(r.J2); } catch { }
        r.J = r.J2 = null;
    }

    // false: he is off it
    private bool RideOn(SkiChair c, SkiRider r, int wheel, float dt, float now)
    {
        if (r.B == null || r.B.WasCollected || r.Rb == null || r.Rb.WasCollected || r.B.Id != r.Id || r.J == null || r.J.WasCollected || IsAway(r.Rb.transform)) return false;
        Vector3 p = r.Rb.worldCenterOfMass;
        r.Rb.WakeUp();
        if (!r.Hung)
        {
            var want = c.At + (Vector3)(c.Q * new Vector3(r.A1.x, -SkHang + 0.175f, -0.06f));
            if (now - r.At > 1.5f && (p - want).magnitude > 0.55f) { sklFellSL++; SnSay($"body {r.Id} fell off the ski lift"); return false; }
            if (IsHeldNow(r.B) && now - r.At > 0.6f) return false;
            // the top: slowly he gets off there as often as not; round the wheel too fast he is thrown off
            if (wheel != 0 && r.Wheels == 0)
            {
                r.Wheels = 1;
                bool off = wheel > 0 && sklLevel == 0 && Rand() < 0.6f, thrown = sklNow > 2.2f && Rand() < 0.35f + 0.12f * sklNow;
                if (off || thrown)
                {
                    sklFellSL++;
                    if (thrown)
                    {
                        var outw = Unit(new Vector3(c.At.x - SkX, 0.25f, c.At.z - (wheel > 0 ? SkTopZ : SkUp[0].Z)));
                        LiftAt(c.S, out _, out Vector3 along, out _);
                        foreach (var (_, rb, _, _) in PartsOwn(r.B)) rb.AddForce(outw * (sklNow * 0.75f) + along * (sklNow * 0.5f), ForceMode.VelocityChange);
                    }
                    SnSay($"body {r.Id} {(thrown ? "THROWN OFF the ski lift as it went round its wheel" : "got off the ski lift at the top")}");
                    sklFree[r.B.Pointer] = now + 10f;
                    return false;
                }
            }
            if (wheel == 0) r.Wheels = 0;
            return true;
        }
        // hanging by a part of him: drawn up to the grip, then up the hill
        float t = Math.Clamp((now - r.At) / 1.3f, 0f, 1f);
        r.J.connectedAnchor = r.A0 + (r.A1 - r.A0) * (t * t * (3f - 2f * t));
        if (r.Off) return now - r.WheelAt < 90f;                  // (what was torn off goes on round and round)
        bool apart = false;
        try { apart = ApartFrom(r.B, r.Rb.transform, r.B.Chest.Body.transform); } catch { }
        if (apart)
        {
            r.Off = true; r.WheelAt = now;
            sklFellSL++;
            sklFree[r.B.Pointer] = now + 12f;
            HeadBlood(p, Vector3.down, 0.6f, 26, now);
            SnSay($"body {r.Id}'s {r.Z.name} stays on the ski lift, the rest of him falls");
            return true;
        }
        if (wheel == 0 || t < 1f) { if (now - r.At > 6f && Rand() < dt * 0.5f) NoteBleeding(p); return true; }
        // between cable and wheel
        if (r.WheelAt <= 0f) { r.WheelAt = now; r.TryAt = now + 0.45f; sklWheelSL++; SnSay($"body {r.Id}'s {r.Z.name} goes BETWEEN THE CABLE AND THE WHEEL"); HazSound(HazardSound.GrindBite, p, 0.7f, 30f, 0.8f); }
        if (now >= r.CrunchAt)
        {
            r.CrunchAt = now + 0.16f;
            HeadBlood(p, Unit(Vector3.down + RandomDir() * 0.7f), 0.7f, 12, now);
            GoreSound(Rand() < 0.6f ? GoreMix.Kind.Crunch : GoreMix.Kind.Squish, p, 0.6f, 0.8f + 0.25f * Rand());
            NoteBleeding(p);
            SplatOn(wheel > 0 ? sklTop : sklBase, p, 0.10f);
            try
            {
                var inj = r.B.Injuries;
                if (inj != null && PressK > 0f && !r.Head) { OwnCrush = true; NoteMachineCrush(inj.Pointer, r.Z.Pointer, false, 0.9f, p, Vector3.up, false, 4f, 50000f); NoteCrushOpen(inj.Pointer, r.Z.Pointer, false, 0.9f, Vector3.up); }
                else if (r.Head) CaveIn(r.B, r.Id, r.Z, p + RandomDir() * 0.08f, RandomDir(), 0.04f, 0.06f, "the ski lift's wheel");
            }
            catch { }
            finally { OwnCrush = false; }
        }
        if (now < r.TryAt) return true;
        r.TryAt = now + 0.6f;
        if (++r.Tries > (r.Head ? 9 : 4)) { SnSay($"body {r.Id}'s {r.Z.name} couldn't be torn off by the lift's wheel: let go"); return false; }
        if (r.Head) { if (!TwistHeadOff(r.B, r.Id, now, "the ski lift's wheel", Vector3.up)) r.Tries = 9; return true; }
        var up = ChainOut(r.B, r.Z);
        var cut = up.Count > 1 ? up[Math.Min(r.Tries, up.Count - 1)] : up[0];
        var tissue = HumanoidTissue.Of(r.B);
        if (tissue == null || LimbsK <= 0f) return false;
        if (tornStates.TryGetValue((r.Id, cut.Index), out var ts) && ts.Done > 0) return true;
        limbJobs.Add(new LimbJob { B = r.B, Zone = cut, Id = r.Id, RestY = ((Vector3)tissue.RestPoint(cut, cut.Body.worldCenterOfMass)).y, Way = Unit(Vector3.down + RandomDir() * 0.3f), Hard = 1.1f, Hang = false, Burst = false, Why = "the ski lift's wheel" });
        if (ts == null) tornStates[(r.Id, cut.Index)] = ts = new TornState();
        ts.Done = 2;
        return true;
    }

    // ======================================================================== the player rides too
    private void PlayerOnLift(float dt, float now)
    {
        if (player == null || player.WasCollected || sklNow < 0.05f) return;
        Vector3 p = player.transform.position;
        if (p.x < 25f || p.x > 31f || p.z < -1f || p.z > SkTopZ + 3.5f) return;
        foreach (var c in sklChairs)
        {
            Vector3 l = (Vector3)(Quaternion.Inverse(c.Q) * (p - c.At));
            if (MathF.Abs(l.x) > 0.66f || l.z < -0.42f || l.z > 0.55f || l.y < -SkHang - 0.75f || l.y > -SkHang + 0.45f) continue;
            float top = -SkHang + 0.055f;
            bool on = l.y > top - 0.09f;
            try
            {
                if (on) { var ride = player.RideBody1025(); if (ride != null && c.Rb != null && ride.Pointer == c.Rb.Pointer) { sklPlayerHow = "by the game"; sklPlayerSL++; sklPlayerAt = now; return; } }
            }
            catch { }
            try
            {
                var cc = player.Controller;
                if (cc == null || !cc.enabled) return;
                if (!on)
                {
                    // standing before it and looking the way it goes: it takes the player up from behind
                    if (now - sklPlayerAt > 1f && (viewCam == null || Dot((Vector3)viewCam.transform.forward, (Vector3)(c.Q * new Vector3(0f, 0f, 1f))) < 0.25f || l.z < -0.1f)) return;
                    cc.Move(new Vector3(0f, Math.Min(top - l.y + 0.02f, dt * 3.5f), 0f) + (c.At - c.Was));
                    sklPlayerAt = now;
                }
                else { cc.Move((c.At - c.Was) + new Vector3(0f, Math.Clamp(top - l.y, 0f, 0.05f), 0f)); sklPlayerAt = now; }
                sklPlayerHow = "by us"; sklPlayerSL++;
            }
            catch (Exception e) { sklPlayerHow = "not: " + e.Message; }
            return;
        }
    }

    private string SkiLiftStatus()
    {
        if (sklChairs.Count == 0) return "ski lift MISSING";
        int sit = 0, hung = 0;
        foreach (var c in sklChairs) foreach (var r in c.On) if (r.Hung) hung++; else sit++;
        string s = $"ski lift at {sklNow:0.0} m/s: sitting on it {sit}, hanging {hung} (taken up {sklSatSL}, caught {sklHungSL}, struck {sklHitSL}, into a wheel {sklWheelSL}, off it {sklFellSL}{(sklPlayerSL > 0 ? $", you carried {sklPlayerSL} frames {sklPlayerHow}" : "")})";
        sklSatSL = sklHungSL = sklWheelSL = sklFellSL = sklPlayerSL = sklHitSL = 0;
        return s;
    }
}
