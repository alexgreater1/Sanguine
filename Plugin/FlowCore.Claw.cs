using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (168) The second arm at the operating table (owner: "It could have a claw that you can grab him with and tear parts of him off"; asked: a second, heavier arm, worked
/// by hand and by itself). It takes hold of a part of him (its straps come undone), pulls, and that part comes off at its joint in stages, the faster the harder it is
/// pulled (FlowCore.Rip.cs RipPull). By hand it is the seventh tool (FlowCore.Surgeon.Hand.cs): the left button closes it and, held down, pulls; let go of the button and it
/// holds on while the other arm works; a tap lets go of him. By itself: the TEAR OFF tiles of the touch screen, in the order they were touched, beside whatever the
/// surgeon is doing. What it holds hangs on a joint to a body of ours that goes with the claw, no stronger than he can bear while he is still in one piece.
/// The arm stands at his head, its elbow out over the free floor (editor: MorgueClaw.cs; the same lengths and sums there).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Clutch
    {
        public RagdollBody B; public int Id; public HitZone Z; public Rigidbody Rb, Anchor; public GameObject Go; public ConfigurableJoint J;
        public Vector3 L;                                    // where its fingers hold, in that part's own space
        public bool Off;                                     // it hangs on nothing that is strapped down any more
        public float At, LookAt, OffAt, Most, Own, SaidAt; public Ripping R; public string Name;
        public readonly List<Strapped> Freed = new();        // the straps undone for it
    }
    private Clutch clGrip;
    private Transform clTurret, clUpper, clFore, clHand;
    private readonly Transform[] clFinger = new Transform[3];
    private static readonly float[] ClSide = { 1f, 1f, -1f };          // (two fingers on one side, the thumb on the other)
    private const float ClU = 1.42f, ClF = 1.36f, ClShoulder = 1.16f, ClHand = 0.275f;      // (from its wrist to the middle of what it holds)
    private Vector3 clBase, clG, clTo, clV, clHome, clDown = SgDown, clDownTo = SgDown, clAlong, clAlongTo;      // (clG: the middle between its fingers)
    private float clShut, clShutTo, clWide = 0.10f, clSpeed = 1f, clPull, clServoAt, clBleedAt, clDripAt;
    private bool clHop;                                      // up, over, down again on its way
    private readonly List<int> clQueue = new();
    private IEnumerator<bool> clOp;
    private int clNow = -1, clOpsAll, clGripsSL, clOffSL, clLostSL, clSwitchedSL;
    private float clOpAt;
    private bool HasClaw => clTurret != null;

    private string SetupClaw()
    {
        clTurret = HpAt("Claw turret"); clUpper = HpAt("Claw upper"); clFore = HpAt("Claw fore"); clHand = HpAt("Claw hand");
        for (int i = 0; i < 3; i++) clFinger[i] = HpAt($"Claw finger {i}");
        if (clTurret == null || clUpper == null || clFore == null || clHand == null || clFinger[0] == null || clFinger[2] == null) { clTurret = null; return "no claw (an older maps download?)"; }
        clBase = (Vector3)clTurret.position - new Vector3(0f, 0.62f, 0f);
        foreach (var t in new[] { clTurret, clUpper, clFore }) { HospitalLoose(t); if (HpCol(t) is { } c) try { c.excludeLayers = ~0; } catch { } }
        foreach (var t in new[] { clHand, clFinger[0], clFinger[1], clFinger[2] }) { if (HpCol(t) is { } c) c.enabled = false; if (HpRend(t) is { } r) blockBlood[t.Pointer] = new BlockBlood { Mr = r }; }
        clDown = clDownTo = SgDown; clAlong = clAlongTo = tbX;
        clHome = clG = clTo = (Vector3)clHand.position + clDown * ClHand;
        clV = default; clShut = 0.35f; clShutTo = 0.35f; clPull = 0f; clHop = true; clSpeed = 1f;
        clQueue.Clear(); clOp = null; clNow = -1; clGrip = null;
        return $"the claw found (at ({clG.x:0.0}, {clG.y:0.0}, {clG.z:0.0}))";
    }
    private void DropClaw() { EndClawOp(); ClawLetGo(false, "the hospital is gone", 0f); clQueue.Clear(); clTurret = clUpper = clFore = clHand = null; clFinger[0] = clFinger[1] = clFinger[2] = null; }

    // ======================================================================== taking hold, letting go
    // which straps come undone when it holds that part: its own and those beyond it, seen from the rest of him
    private static bool BeyondOf(string held, string other)
    {
        if (held == other) return true;
        static int Rank(string n) => n.EndsWith("upper arm") || n.EndsWith("thigh") ? 0 : n.EndsWith("forearm") || n.EndsWith("shin") ? 1 : n.EndsWith("hand") || n.EndsWith("foot") ? 2 : -1;
        static bool Arm(string n) => n.EndsWith("arm") || n.EndsWith("hand");
        int a = Rank(held), b = Rank(other);
        if (held == "Chest") return other == "Head" || (b >= 0 && Arm(other));
        if (held == "Pelvis") return b >= 0 && !Arm(other);
        return a >= 0 && b >= a && held[0] == other[0] && Arm(held) == Arm(other);
    }

    private bool ClawTake(RagdollBody b, HitZone z, Rigidbody rb, Vector3 at, float now)
    {
        if (b == null || z == null || rb == null || rb.WasCollected) return false;
        ClawLetGo(true, null, now);
        var g = new Clutch { B = b, Id = b.Id, Z = z, Rb = rb, At = now, Name = z.name ?? "part" };
        g.Go = new GameObject("Sanguine claw") { layer = 2 };
        g.Go.transform.SetParent(hpHold, false);
        g.Go.transform.SetPositionAndRotation(clG, clHand.rotation);
        g.Anchor = Kinematic(g.Go.transform);
        if (FrozenTouch(z, at, "claw", now)) { Object.Destroy(g.Go); return false; }
        clGrip = g;
        if (!HoldOn(g, rb, z, at)) { ClawLetGo(false, "it couldn't be held", now); return false; }
        if (tbMan != null && tbMan.Pointer == b.Pointer)
            foreach (var s in new List<Strapped>(tbHeld))
                if (!s.Off && BeyondOf(g.Name, s.Name)) { Unstrap(s); g.Freed.Add(s); }
        if (g.Freed.Count > 0) HazSound(HazardSound.Buckle, at, 0.4f, 12f, 0.85f);
        clGripsSL++;
        HazSound(HazardSound.ClawShut, at, 0.55f, 16f, 0.95f + 0.1f * Rand());
        GoreSound(GoreMix.Kind.Squish, at, 0.45f, 0.85f);
        HeadBlood(at + SgUp * 0.03f, SgUp, 0.8f, 6, now);
        NoteBleeding(at);
        sgBites = now;
        for (int i = 0; i < 3; i++) SplatOn(clFinger[i], (Vector3)clFinger[i].TransformPoint(new Vector3(0f, 0.17f, 0f)), 0.018f + 0.012f * Rand());
        LookGrip(g, now, true);
        HpSay($"the claw has hold of body {b.Id}'s {g.Name}{(g.Off ? " (loose already)" : "")}: {g.Freed.Count} straps undone");
        return true;
    }
    // the joint between it and a part of him
    private bool HoldOn(Clutch g, Rigidbody rb, HitZone z, Vector3 at)
    {
        try
        {
            if (g.J != null && !g.J.WasCollected) Object.Destroy(g.J);
            g.Rb = rb;
            if (z != null) g.Z = z;
            g.L = rb.transform.InverseTransformPoint(at);
            var j = g.J = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
            j.autoConfigureConnectedAnchor = false;
            j.anchor = g.L;
            j.connectedBody = g.Anchor;
            j.connectedAnchor = UnityEngine.Vector3.zero;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Free;
            j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
            j.enableCollision = false;
            j.rotationDriveMode = RotationDriveMode.Slerp;
            g.Most = 0f;
            Firm(g, 260f);
            rb.WakeUp();
            return true;
        }
        catch (Exception e) { HpSay($"the claw couldn't hold on to him: {e.Message}"); return false; }
    }
    private static void Firm(Clutch g, float most)
    {
        if (MathF.Abs(most - g.Most) < 40f || g.J == null || g.J.WasCollected) return;
        g.Most = most;
        var d = new JointDrive { positionSpring = 14000f, positionDamper = 420f, maximumForce = most };
        g.J.xDrive = d; g.J.yDrive = d; g.J.zDrive = d;
        g.J.slerpDrive = new JointDrive { positionSpring = 90f, positionDamper = 7f, maximumForce = g.Off ? 60f : 25f };
    }
    private void ClawLetGo(bool strapAgain, string why, float now)
    {
        var g = clGrip;
        clGrip = null; clPull = 0f; clShutTo = 0f; clDownTo = SgDown;
        if (g == null) return;
        try { if (g.J != null && !g.J.WasCollected) Object.Destroy(g.J); } catch { }
        try { if (g.Go != null && !g.Go.WasCollected) Object.Destroy(g.Go); } catch { }
        try { if (g.Rb != null && !g.Rb.WasCollected) g.Rb.WakeUp(); } catch { }
        if (clHand != null && now > 0f) HazSound(HazardSound.ClawShut, clG, 0.3f, 12f, 1.35f);
        // (still on him: strapped down again as he was)
        int back = 0;
        if (strapAgain && !g.Off && OnTable && tbMan.Pointer == g.B.Pointer)
            foreach (var s in g.Freed)
                try
                {
                    if (s.Rb == null || s.Rb.WasCollected || !s.Rb.detectCollisions || Held(s.Name) != null || !OnTheTable(g.B, s.Rb)) continue;
                    var n = Strap(new Hoist { Z = s.Z, Rb = s.Rb, Name = s.Name }, s.Strap);
                    n.To = s.To;
                    n.Go.transform.position = s.To;
                    tbHeld.Add(n);
                    back++;
                }
                catch { }
        if (why != null) HpSay($"the claw let go of body {g.Id}'s {g.Name} after {now - g.At:0.0} s: {why}{(back > 0 ? $"; {back} straps closed again" : "")}");
    }
    // does it still hang on something of his that is strapped down?
    private bool OnTheTable(RagdollBody b, Rigidbody rb)
    {
        var root = RootOf(b, rb.transform);
        if (root == IntPtr.Zero) return false;
        foreach (var s in tbHeld) if (!s.Off && s.Rb != null && !s.Rb.WasCollected && RootOf(b, s.Rb.transform) == root) return true;
        return false;
    }

    // what is really between its fingers: cut or torn, that part may have become another body of the game's; and whether it has come off
    private void LookGrip(Clutch g, float now, bool at)
    {
        if (!at && now < g.LookAt) return;
        g.LookAt = now + 0.07f;
        if (g.B == null || g.B.WasCollected || g.B.Id != g.Id) { ClawLetGo(false, "he is gone", now); return; }
        Rigidbody best = null; HitZone bz = null; Vector3 bp = default; float least = 0.13f, own = 9f; int count = 0;
        foreach (var (z, rb, sh, _) in PartsOwn(g.B))
        {
            if (rb == null || sh == null || rb.WasCollected || sh.WasCollected) continue;
            Vector3 p = sh.ClosestPoint(clG);
            float d = (p - clG).magnitude;
            if (g.Rb != null && !g.Rb.WasCollected && rb.Pointer == g.Rb.Pointer) own = d;
            if (d < least) { least = d; best = rb; bz = z; bp = d < 1e-4f ? clG : p; }
            count++;
        }
        bool had = g.Rb != null && !g.Rb.WasCollected && g.Rb.detectCollisions && own < 9f;
        if (best == null) { if (!had || own > 0.35f) { clLostSL++; ClawLetGo(false, "nothing of him is between its fingers any more", now); } return; }
        if (!had || (best.Pointer != g.Rb.Pointer && least < own - 0.02f))
        {
            clSwitchedSL++;
            if (!HoldOn(g, best, bz, bp)) { ClawLetGo(false, "it couldn't be held", now); return; }
        }
        bool off = !(tbMan != null && tbMan.Pointer == g.B.Pointer && tbDown && OnTheTable(g.B, g.Rb));
        if (off && !g.Off)
        {
            g.Off = true; g.OffAt = now;
            clOffSL++;
            clPull = 0f;
            HpSay($"body {g.Id}'s {g.Name} came away in the claw after {now - g.At:0.0} s ({count} parts of him, held by '{g.Rb.name}', {g.Rb.mass:0.0} kg)");
            if (now - g.At > 0.3f) { SgNote($"His {PartWord(g)} came off", 2.2f); SplatOn(clHand, clG, 0.05f); }
        }
        else if (!off) g.Off = false;
    }
    private static string PartWord(Clutch g) => g.Name == "Chest" ? "upper half" : g.Name == "Pelvis" ? "lower half" : g.Name.ToLower().Replace("upper arm", "arm").Replace("thigh", "leg").Replace("shin", "lower leg");

    // ======================================================================== each frame
    private void StepClaw(float dt, float now)
    {
        if (clTurret == null) return;
        bool hand = drOn == Drives.Surgeon && mhTool == Hand.Claw;
        if (clGrip != null) LookGrip(clGrip, now, false);
        if (clOp != null)
        {
            bool more = false;
            if (now - clOpAt < 45f) more = clOp.MoveNext();
            if (!more) EndClawOp();
        }
        else if (clQueue.Count > 0 && tbMan == null) clQueue.Clear();
        else if (clQueue.Count > 0 && OnTable) NextTear(now);
        else if (!hand && clGrip == null) { clTo = clHome; clHop = true; clSpeed = 1.0f; clShutTo = 0.35f; clDownTo = SgDown; clAlongTo = tbX; }
        // (holding him for the other arm: it stays where it is, no more than taut)
        else if (!hand && clGrip is { Off: false } held) { var p = (Vector3)held.Rb.transform.TransformPoint(held.L); clTo = p + SgUp * 0.03f; clHop = false; }
        MoveClaw(dt, now);
        PullOn(dt, now);
        PoseClaw(dt, now);
        SayTear(now);
    }

    private void MoveClaw(float dt, float now)
    {
        var to = clTo;
        if (clHop)
        {
            // up, over, down
            float safe = tbTop + 0.62f, off = MathF.Sqrt((to.x - clG.x) * (to.x - clG.x) + (to.z - clG.z) * (to.z - clG.z));
            if (off > 0.12f && clG.y < safe - 0.03f) to = new Vector3(clG.x + (to.x - clG.x) * 0.1f, safe, clG.z + (to.z - clG.z) * 0.1f);
            else if (off > 0.035f) to.y = Math.Max(safe, to.y);
        }
        bool tied = clGrip is { Off: false };
        var gap = to - clG;
        float far = gap.magnitude, top = clSpeed * (clGrip is { Off: true } ? 0.8f : 1f);
        var want = far > 1e-4f ? gap * (Math.Min(top, far * 9f) / far) : default;
        clV += (want - clV) * (1f - MathF.Exp(-10f * dt));
        var next = clG + clV * dt;
        if (tied)
        {
            // (no farther than he gives)
            Vector3 p = clGrip.Rb.transform.TransformPoint(clGrip.L), lead = next - p;
            float most = 0.030f + 0.045f * (clGrip.R?.X ?? 0f), l = lead.magnitude;
            if (l > most) { next = p + lead * (most / l); clV *= MathF.Exp(-12f * dt); }
        }
        // as far as the arm reaches
        clDown = Unit(clDown + (clDownTo - clDown) * (1f - MathF.Exp(-6f * dt)));
        {
            var sh = clBase + new Vector3(0f, ClShoulder, 0f); var d = next - clDown * ClHand - sh; float L = d.magnitude;
            if (L > ClU + ClF - 0.02f) next += d * ((ClU + ClF - 0.02f) / L - 1f);
            else if (L < 0.35f) next += d * (0.35f / Math.Max(L, 0.01f) - 1f);
        }
        next.y = Math.Max(next.y, 0.10f + clBase.y);
        clG = next;
        clAlong = Unit(clAlong + (Dot(clAlong, clAlongTo) < -0.9f ? Cross(SgUp, clAlongTo) : clAlongTo - clAlong) * (1f - MathF.Exp(-7f * dt)));
        clShut += Math.Clamp(clShutTo - clShut, -dt / 0.30f, dt / 0.13f);
        // how hard it pulls: how far short of where it wants to be he keeps it
        float pull = tied ? Math.Clamp(((clTo - clG).magnitude - 0.02f) / 0.28f, 0f, 1f) : 0f;
        clPull += (pull - clPull) * (1f - MathF.Exp((pull > clPull ? -7f : -14f) * dt));
        if (clGrip != null) Firm(clGrip, clGrip.Off ? 1500f : 180f + 620f * clPull);
        float moving = clV.magnitude + clPull * 0.9f;
        if (moving > 0.06f && now >= clServoAt) { clServoAt = now + 0.80f; HazSound(HazardSound.ClawMove, clG, Math.Clamp(0.08f + 0.20f * moving, 0f, 0.36f), 13f, 0.78f + 0.25f * Math.Min(moving, 1f) - 0.12f * clPull); }
    }

    private float clAlongWas;
    private void PullOn(float dt, float now)
    {
        var g = clGrip;
        if (g == null) return;
        if (g.Off)
        {
            // (what came off drips, less and less)
            float since = now - g.OffAt;
            if (now >= clDripAt && since < 9f) { clDripAt = now + 0.05f + 0.03f * since; var p = (Vector3)g.Rb.worldCenterOfMass; Droplets.Launch(clG + (p - clG) * Rand() + RandomDir() * 0.03f, new Vector3(0f, -0.2f, 0f), 0.002f + 0.003f * Rand(), BloodDroplets.Kind.Drip, 0.2f); }
            return;
        }
        // turned while it holds: that loosens the joint as well
        float turn = MathF.Abs(Signed(clAlong, clAlongTo)), twist = Math.Clamp(turn / 25f, 0f, 1f);
        if (clPull < 0.05f && twist < 0.05f) return;
        var kind = RegionOf(g.Z);
        float ease = kind == BodyRegion.Head ? 0.95f : Trunkish(kind) ? 0.55f : g.Name.EndsWith("thigh") ? 0.70f : g.Name.EndsWith("upper arm") ? 1f : g.Name.EndsWith("shin") ? 1f : 1.4f;
        float add = dt * ease * (0.03f + 0.80f * clPull * clPull + 0.18f * twist);
        // (pressed down on him it tears nothing)
        var way = clTo - clG;
        if (g.R != null && g.R.Away.sqrMagnitude > 0.5f && way.magnitude > 0.02f && Dot(Unit(way), g.R.Away) < -0.35f) add *= 0.3f;
        if (clPull > 0.25f) sgBites = now;
        var r = RipPull(g.B, g.Z, add, "the claw", now);
        if (r != null) g.R = r;
        else if ((g.Own += add) >= 1f)
        {
            g.Own = -9f;
            if (!RipsOn) WrenchOff(g, now);
            else { SgNote($"His {PartWord(g)} won't come off there", 2f); HpSay($"the claw can't tear body {g.Id}'s {g.Name} off: {(RegionOf(g.Z) == BodyRegion.Head ? "his head is broken already" : "no joint of his to tear it at, or it is cut there")}"); }
        }
        if (now >= clBleedAt && clPull > 0.3f)
        {
            clBleedAt = now + 0.12f;
            HeadBlood(clG + RandomDir() * 0.04f, SgUp, 0.8f, 2, now);
            NoteBleeding(clG);
            if (Rand() < 0.35f) { int f = Rand() < 0.34f ? 0 : Rand() < 0.5f ? 1 : 2; SplatOn(clFinger[f], (Vector3)clFinger[f].TransformPoint(new Vector3(0f, 0.08f + 0.12f * Rand(), 0f)), 0.012f + 0.014f * Rand()); }
        }
    }
    // (ripping in stages switched off in the settings: off all at once, as the concrete mixer does it)
    private void WrenchOff(Clutch g, float now)
    {
        var t = HumanoidTissue.Of(g.B);
        if (t == null || LimbsK <= 0f || Trunkish(RegionOf(g.Z))) return;
        if (RegionOf(g.Z) == BodyRegion.Head) { TwistHeadOff(g.B, g.Id, now, "the claw", Unit(clTo - clG)); return; }
        var cut = LimbPart(g.B, g.Z);
        if (cut == null || cut.Body == null) return;
        limbJobs.Add(new LimbJob { B = g.B, Zone = cut, Id = g.Id, RestY = ((Vector3)t.RestPoint(cut, cut.Body.worldCenterOfMass)).y, Way = Unit(clTo - clG), Hard = 1f, Hang = false, Burst = false, Why = "the claw" });
        if (!tornStates.TryGetValue((g.Id, cut.Index), out var ts)) tornStates[(g.Id, cut.Index)] = ts = new TornState();
        ts.Done = 2;
    }

    // as PoseClaw in the editor (MorgueClaw.cs): change both together
    private void PoseClaw(float dt, float now)
    {
        // (it strains: a tremble in the arm)
        var g = clG;
        if (clPull > 0.15f) g += new Vector3(MathF.Sin(now * 71f), MathF.Sin(now * 83f + 1f), MathF.Sin(now * 97f + 2f)) * (0.0022f * clPull);
        var w = g - clDown * ClHand;
        var sh = clBase + new Vector3(0f, ClShoulder, 0f);
        var d = w - sh;
        float L = Math.Clamp(d.magnitude, 0.30f, ClU + ClF - 0.012f);
        var dn = Unit(d);
        float a = (ClU * ClU + L * L - ClF * ClF) / (2f * L), h = MathF.Sqrt(Math.Max(0f, ClU * ClU - a * a));
        var side = Unit(new Vector3(dn.z, 0f, -dn.x)); var above = Unit(SgUp - dn * dn.y); var pole = Unit(side * 0.985f + above * 0.17f);
        var el = sh + dn * a + pole * h;
        var ud = Unit(el - sh); var fd = Unit(w - el); var rt = Unit(Cross(ud, fd)); var fw = Unit(new Vector3(ud.x, 0f, ud.z));
        clTurret.SetPositionAndRotation(clBase + new Vector3(0f, 0.62f, 0f), Quaternion.LookRotation(fw, SgUp));
        clUpper.SetPositionAndRotation(sh, Quaternion.LookRotation(Cross(rt, ud), ud));
        clFore.SetPositionAndRotation(el, Quaternion.LookRotation(Cross(rt, fd), fd));
        var x = Unit(clAlong - clDown * Dot(clAlong, clDown));
        var rot = Quaternion.LookRotation(Cross(x, clDown), clDown);
        clHand.SetPositionAndRotation(w, rot);
        // closed as far as what is between them lets them
        float shut = Math.Clamp(MathF.Atan2(0.088f - clWide * 0.5f, 0.125f) * 57.3f, -16f, 27f), open = -33f, at = open + (shut - open) * clShut + clPull * 2.5f * clShut;
        for (int i = 0; i < 3; i++) if (clFinger[i] != null) clFinger[i].localRotation = Quaternion.Euler(-ClSide[i] * at, 0f, 0f);
        if (clGrip != null && clGrip.Anchor != null && !clGrip.Anchor.WasCollected) { clGrip.Anchor.MovePosition(clG); clGrip.Anchor.MoveRotation(rot); }
    }

    // ======================================================================== by itself
    private static readonly string[] ClTiles = { "Head", "ArmR", "ArmL", "LegR", "LegL", "Two" };
    private static readonly string[] ClWords = { "Tearing his head off", "Tearing his right arm off", "Tearing his left arm off", "Tearing his right leg off", "Tearing his left leg off", "Tearing him in two" };
    private Strapped ClawOn(int i)
    {
        if (tbMan == null || !HasClaw) return null;
        switch (i)
        {
            case 0: { var h = HeadOf(tbId); return h.Off || h.Done > 0 || h.Hinged ? null : Held("Head"); }
            case 1: return Held("Right upper arm");
            case 2: return Held("Left upper arm");
            case 3: return Held("Right thigh");
            case 4: return Held("Left thigh");
            default: return Held("Pelvis") == null || ripInTwo.Contains((tbMan.Pointer, tbId)) ? null : Held("Chest");
        }
    }
    // (the surgeon's operations on the same part)
    private bool SurgeonBusyWith(int i) => sgNow >= 0 && i switch { 0 => sgNow == 9 || sgNow == 10, 1 => sgNow == 4, 2 => sgNow == 5, 3 => sgNow == 2 || sgNow == 0, 4 => sgNow == 3 || sgNow == 1, _ => sgNow == 6 || sgNow == 7 };

    private string ClawTouch(string op, float now)
    {
        if (!HasClaw) return "";
        int i = Array.IndexOf(ClTiles, op);
        if (i < 0) return "";
        if (tbMan == null) return "Nobody on the table: strap somebody down first";
        if (drOn == Drives.Surgeon) EndDrive("the screen");
        NewPatient();
        if (clQueue.Remove(i)) return $"Not that, then ({ClWords[i].ToLower()})";
        if (clNow == i) return "It is doing that";
        if (tbDown && ClawOn(i) == null) return "There is nothing left of that to tear off";
        clQueue.Add(i);
        return clOp != null || clQueue.Count > 1 ? $"After that: {ClWords[i].ToLower()}" : "";
    }
    private void ShowTear(float now, bool look)
    {
        for (int i = 0; i < ClTiles.Length; i++)
        {
            if (!hpTouch.TryGetValue("Op Tear" + ClTiles[i], out var t)) continue;
            TouchLit(t, clNow == i ? now % 0.5f < 0.3f : clQueue.Contains(i));
            if (look) TouchGone(t, !HasClaw || (OnTable && clNow != i && ClawOn(i) == null));
        }
    }
    private void NextTear(float now)
    {
        for (int k = 0; k < clQueue.Count; k++)
        {
            int i = clQueue[k];
            if (SurgeonBusyWith(i)) continue;
            clQueue.RemoveAt(k);
            var on = ClawOn(i);
            if (on == null) { SgNote("There is nothing left of that to tear off", 2f); return; }
            clOp = OpTear(i, on); clOpAt = now; clNow = i; clOpsAll++;
            SgNote(ClWords[i], 3f);
            HpSay($"the claw and body {tbId}: {ClWords[i]}");
            return;
        }
    }
    private void EndClawOp()
    {
        if (clOp != null) { try { clOp.Dispose(); } catch { } clOp = null; }
        if (clNow >= 0) { clNow = -1; ClawLetGo(true, "done", Time.time); }
    }

    private bool ClThere(float near = 0.012f) => (clG - clTo).magnitude < near;
    private IEnumerator<bool> OpTear(int i, Strapped s)
    {
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        var man = tbMan;
        Vector3 c = s.Rb.worldCenterOfMass, body = tbMan.Chest != null && tbMan.Chest.Body != null && i != 5 ? (Vector3)tbMan.Chest.Body.worldCenterOfMass : (Vector3)tbMan.Pelvis.worldCenterOfMass;
        bool arm = i == 1 || i == 2, leg = i == 3 || i == 4;
        // along what it takes hold of, away from the rest of him
        var axis = arm || leg ? Unit((Vector3)(s.Rb.rotation * UnityEngine.Vector3.up)) : tbX;
        if (Dot(axis, c - body) < 0f) axis *= -1f;
        axis = Unit(new Vector3(axis.x, 0f, axis.z));
        var site = c + axis * (arm ? 0.045f : leg ? 0.06f : i == 0 ? 0.015f : 0.05f);
        float top = TopOf(sh, site).y, thick = arm || leg ? Math.Clamp(2f * (top - c.y), 0.06f, 0.20f) : i == 0 ? 0.175f : 0.27f;
        var grip = new Vector3(site.x, Math.Max(top - Math.Min(thick * 0.5f, 0.085f), tbTop + 0.065f), site.z);
        clAlongTo = axis; clDownTo = SgDown; clShutTo = 0f; clHop = true; clSpeed = 1.15f;
        clTo = new Vector3(grip.x, top + 0.17f, grip.z);
        while (!ClThere()) yield return true;
        clHop = false; clSpeed = 0.55f; clTo = grip;
        while (!ClThere(0.006f)) yield return true;
        clWide = thick; clShutTo = 1f;
        float t0 = Time.time;
        while (Time.time - t0 < 0.17f) yield return true;
        if (tbMan == null || tbMan.Pointer != man.Pointer || s.Rb == null || s.Rb.WasCollected || !ClawTake(man, s.Z, s.Rb, clG, Time.time)) yield break;
        t0 = Time.time;
        while (Time.time - t0 < 0.45f) { clTo = clG; yield return true; }
        // it heaves, harder each time, a bit of slack between
        var side = Unit(Cross(tbX, SgUp));
        if (Dot(side, c - tbMid) < 0f) side *= -1f;
        var way = Unit(arm ? axis + SgUp * 0.55f : leg ? axis * 0.75f + SgUp * 0.80f + side * 0.35f : i == 0 ? tbX + SgUp * 0.45f : tbX + SgUp * 0.65f);
        clSpeed = 0.9f;
        float start = Time.time;
        for (int k = 0; clGrip is { Off: false } && Time.time - start < 14f; k++)
        {
            t0 = Time.time;
            float hard = Math.Min(0.17f + 0.05f * k, 0.34f), hold = 0.55f + 0.25f * Rand();
            var twist = Quaternion.AngleAxis((k % 2 == 0 ? 1f : -1f) * (5f + 3f * Math.Min(k, 4)), UnityEngine.Vector3.up);
            clAlongTo = twist * (UnityEngine.Vector3)axis;
            while (Time.time - t0 < hold && clGrip is { Off: false } g) { clTo = (Vector3)g.Rb.transform.TransformPoint(g.L) + way * hard; clDownTo = Unit(SgDown - way * (0.45f * clPull)); yield return true; }
            t0 = Time.time;
            while (Time.time - t0 < 0.20f && clGrip is { Off: false } g) { clTo = (Vector3)g.Rb.transform.TransformPoint(g.L) + way * 0.05f; yield return true; }
        }
        clDownTo = SgDown;
        if (clGrip == null) yield break;
        if (!clGrip.Off) { SgNote("It won't come off", 2f); HpSay($"the claw gave up on body {clGrip.Id}'s {clGrip.Name}: {(clGrip.R == null ? "no tearing there" : $"{clGrip.R.X * 100f:0}% apart")}"); ClawLetGo(true, "it wouldn't come off", Time.time); yield break; }
        // slowly up with it, held up for whoever is there, then over the side
        clSpeed = 0.42f; clHop = false;
        clTo = clG + way * 0.10f + SgUp * (i == 5 ? 0.22f : 0.34f);
        clTo.y = Math.Min(clTo.y, tbTop + 0.36f);            // (the lamps hang there)
        t0 = Time.time;
        while (!ClThere(0.03f) && Time.time - t0 < 2.2f && clGrip != null) yield return true;
        t0 = Time.time;
        while (Time.time - t0 < 1.0f && clGrip != null) yield return true;
        var away = Unit(Cross(tbX, SgUp));
        if (Dot(away, sgBase - tbMid) > 0f) away *= -1f;
        var drop = tbMid + tbX * (i == 5 ? 0.95f : 0.80f) + away * 1.12f;
        clSpeed = 0.85f;
        clTo = new Vector3(drop.x, tbTop + 0.36f, drop.z);
        t0 = Time.time;
        while (!ClThere(0.04f) && Time.time - t0 < 3.5f && clGrip != null) yield return true;
        clTo = new Vector3(drop.x, tbTop + 0.10f, drop.z);
        t0 = Time.time;
        while (!ClThere(0.04f) && Time.time - t0 < 1.2f && clGrip != null) yield return true;
        ClawLetGo(false, "dropped beside the table", Time.time);
        t0 = Time.time;
        while (Time.time - t0 < 0.35f) yield return true;
    }

    // how far along, on the surgeon's displays
    private int clSaid;
    private void SayTear(float now)
    {
        var r = clGrip?.R;
        if (r == null || clGrip.Off || clPull < 0.1f) { if (clGrip == null) clSaid = 0; return; }
        int p = (int)(r.X * 10f) * 10;
        if (p == clSaid || p <= 0 || now < clGrip.SaidAt) return;
        clSaid = p; clGrip.SaidAt = now + 0.25f;
        SgNote($"His {PartWord(clGrip)}: {p}% torn", 1.2f);
    }

    // ======================================================================== by hand (from StepHand)
    private Vector3 cwWant;
    private bool cwGoing, cwPress, cwTap;
    private float cwAt, cwMoved, cwShutAt, cwTurn, cwNoteAt;
    private void ClawTaken(bool down)
    {
        cwWant = new Vector3(clG.x, 0f, clG.z); cwGoing = false; cwPress = down; cwTap = false; cwTurn = 0f;
        if (clOp != null) EndClawOp();
        clQueue.Clear();
    }
    private void StepClawHand(float mx, float my, bool down, bool near, Vector3 aside, float dt, float now)
    {
        // (the other arm waits out of the way, beside his feet: the view is where it stands otherwise)
        var rest = sgBase + new Vector3(0f, 1.38f, 0f) - tbX * 1.30f + aside * 0.05f;
        { float o = MathF.Sqrt((sgW.x - rest.x) * (sgW.x - rest.x) + (sgW.z - rest.z) * (sgW.z - rest.z)), safe = sgHome.y - 0.10f; sgTo = o < 0.25f ? rest : sgW.y < safe - 0.05f ? new Vector3(sgW.x, safe, sgW.z) : new Vector3(rest.x, safe, rest.z); sgYaw = 0f; }
        sgSpeed = 1.2f; sgSpinTo = 0f; mhDeep = 0f;
        var vr = (Vector3)(drR * UnityEngine.Vector3.right); vr.y = 0f; vr = vr.magnitude > 0.1f ? Unit(vr) : tbX * -1f;
        var vu = (Vector3)(drR * UnityEngine.Vector3.up); vu.y = 0f; vu = vu.magnitude > 0.1f ? Unit(vu) : aside;
        var mouse = (vr * mx + vu * my) * (near ? 0.006f : 0.011f);
        cwWant += mouse;
        var from = cwWant - tbMid;
        cwWant = tbMid + tbX * Math.Clamp(Dot(from, tbX), -1.30f, 1.40f) + aside * Math.Clamp(Dot(from, aside), -1.35f, 1.05f);
        cwWant.y = 0f;
        float turn = (KeyIsHeld(KeyCode.E) ? 1f : 0f) - (KeyIsHeld(KeyCode.Q) ? 1f : 0f);
        bool hit = down && !cwPress;
        cwPress = down;
        clHop = false;
        var g = clGrip;
        if (g == null)
        {
            bool on = HisTop(clG.x, clG.z, out var z, out var rb, out _, out float top, out var com);
            var region = on ? RegionOf(z) : BodyRegion.Chest;
            bool head = on && region == BodyRegion.Head, trunk = on && Trunkish(region);
            float thick = !on ? 0.10f : head ? 0.175f : trunk ? 0.27f : Math.Clamp(2f * (top - com.y), 0.055f, 0.20f);
            var ax = on && !head && !trunk ? (Vector3)(rb.rotation * UnityEngine.Vector3.up) : tbX;
            ax = Unit(new Vector3(ax.x, 0f, ax.z));
            if (Dot(ax, clAlong) < 0f) ax *= -1f;
            cwTurn = Math.Clamp(cwTurn + turn * 100f * dt, -90f, 90f);
            clAlongTo = Quaternion.AngleAxis(cwTurn, UnityEngine.Vector3.up) * (UnityEngine.Vector3)ax;
            clDownTo = SgDown;
            float y0 = on ? top : tbTop;
            if (!cwGoing)
            {
                clShutTo = 0f; clSpeed = 1.7f;
                // (not far ahead of the arm)
                var ah = cwWant - new Vector3(clG.x, 0f, clG.z); float l = ah.magnitude;
                if (l > 0.35f) cwWant = new Vector3(clG.x, 0f, clG.z) + ah * (0.35f / l);
                clTo = new Vector3(cwWant.x, y0 + 0.17f, cwWant.z);
                if (hit) { cwGoing = true; cwAt = now; cwShutAt = 0f; cwWant = new Vector3(clG.x, 0f, clG.z); }
            }
            else
            {
                clSpeed = 0.9f;
                clTo = new Vector3(cwWant.x, Math.Max(y0 - Math.Min(thick * 0.5f, 0.085f), tbTop + 0.065f), cwWant.z);
                cwWant -= mouse;                               // (it goes straight down)
                if (cwShutAt == 0f && (ClThere(0.008f) || now - cwAt > 1.2f)) { cwShutAt = now; clWide = on ? thick : 0.03f; clShutTo = 1f; }
                if (cwShutAt > 0f && now - cwShutAt > 0.16f)
                {
                    cwGoing = false;
                    if (!on || !ClawTake(tbMan, z, rb, clG, now)) { clShutTo = 0f; HazSound(HazardSound.ClawShut, clG, 0.4f, 12f, 1.1f); SgNote(tbMan == null ? "Nobody on the table to take hold of" : "Nothing there to take hold of", 1.6f); }
                    cwTap = false; cwAt = now; cwWant = new Vector3(clG.x, 0f, clG.z);
                }
            }
        }
        else if (!g.Off)
        {
            Vector3 p = g.Rb.transform.TransformPoint(g.L), flat = new Vector3(p.x, 0f, p.z);
            if (hit) { cwTap = true; cwAt = now; cwMoved = 0f; }
            if (down)
            {
                cwMoved += mouse.magnitude;
                // (dragged: that way and up, the farther the harder)
                var lead = cwWant - flat; float l = lead.magnitude;
                if (l > 0.36f) { lead *= 0.36f / l; l = 0.36f; cwWant = flat + lead; }
                clTo = p + lead + SgUp * (0.02f + 0.60f * l);
                clDownTo = l > 0.02f ? Unit(SgDown - Unit(lead + SgUp * (0.6f * l)) * (0.45f * clPull)) : SgDown;
            }
            else
            {
                if (cwTap && now - cwAt < 0.28f && cwMoved < 0.03f) { ClawLetGo(true, "a tap", now); cwTap = false; cwWant = new Vector3(clG.x, 0f, clG.z); return; }
                cwTap = false;
                cwWant = flat;
                clTo = p + SgUp * 0.03f; clDownTo = SgDown;
            }
            clSpeed = 1.1f;
            if (turn != 0f) clAlongTo = Quaternion.AngleAxis(turn * 95f * dt, UnityEngine.Vector3.up) * (UnityEngine.Vector3)clAlongTo;
            // (it can't be turned far ahead of what he gives)
            if (Signed(clAlong, clAlongTo) is var ahead && MathF.Abs(ahead) > 28f) clAlongTo = Quaternion.AngleAxis(Math.Sign(ahead) * 28f, UnityEngine.Vector3.up) * (UnityEngine.Vector3)clAlong;
        }
        else
        {
            // it is off: carried about, dropped with the next click
            if (hit && now - g.OffAt > 0.25f) { ClawLetGo(false, "a click", now); cwGoing = false; cwWant = new Vector3(clG.x, 0f, clG.z); return; }
            var ah = cwWant - new Vector3(clG.x, 0f, clG.z); float l = ah.magnitude;
            if (l > 0.30f) cwWant = new Vector3(clG.x, 0f, clG.z) + ah * (0.30f / l);
            clTo = new Vector3(cwWant.x, tbTop + (near ? 0.30f : 0.46f), cwWant.z);
            clDownTo = SgDown; clSpeed = 1.2f;
            if (turn != 0f) clAlongTo = Quaternion.AngleAxis(turn * 110f * dt, UnityEngine.Vector3.up) * (UnityEngine.Vector3)clAlongTo;
        }
        HandView(aside, near || clGrip is { Off: false }, dt, clG);
        if (now >= mhHudAt || now < mhHudAt - 1f)
        {
            mhHudAt = now + 0.15f;
            string held = clGrip == null ? (cwGoing ? "closing" : "empty") : clGrip.Off ? $"has his {PartWord(clGrip)}" : $"holds his {PartWord(clGrip)}{(clGrip.R != null && clGrip.R.X > 0.01f ? $", <color=#ff8a60>{clGrip.R.X * 100f:0}% torn</color>" : "")}{(clPull > 0.05f ? $"   pull {clPull * 100f:0}%" : "")}";
            string keys = clGrip == null ? "mouse: move    left button: take hold    Q / E: turn    wheel or 1-7: tool    X: hand it back" : clGrip.Off ? "mouse: move    left button: drop it    Q / E: turn    X: hand it back" : "hold the left button and drag: pull (harder = faster)    Q / E: twist    tap it: let go    1-6: the other arm, while this one holds on";
            SanguineMenu.Hud($"<b><color=#ffb040>[7 Claw]</color></b>   {held}", keys);
        }
    }

    private string ClawStatus()
    {
        if (!HasClaw) return "claw: none (an older maps download?)";
        string s = $"claw: {(clGrip == null ? "empty" : $"{(clGrip.Off ? "has" : "holds")} body {clGrip.Id}'s {clGrip.Name}{(clGrip.R != null ? $" ({clGrip.R.X * 100f:0}% torn)" : "")}")} (took hold {clGripsSL}x, came off in it {clOffSL}, slipped {clLostSL}, held on to the piece instead {clSwitchedSL}x; torn off by the screen in all {clOpsAll})";
        clGripsSL = clOffSL = clLostSL = clSwitchedSL = 0;
        return s;
    }
}