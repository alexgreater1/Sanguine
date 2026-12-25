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
/// Weapons get stuck in him (0.6.4, owner's idea; setting WeaponsStick, 0 = off): a hammer sunk into his skull (only there, owner), an
/// axe, machete or longsword chopped deep into any part. Then it has to be yanked out: by pulling back, or with a few
/// clicks. It comes free with a squelch and a gush of blood.
///
/// The weapon in the player's hand is a rigid body the game pulls towards the hand with limited force (MeleeHand: Body,
/// Goal). Stuck = a joint between that and the body part, so he is dragged along by it. The game does the rest.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Lodged
    {
        public MeleeRig Rig; public MeleeHand Hand; public Rigidbody Weapon; public HitZone Zone; public Rigidbody Part;
        public ConfigurableJoint Joint;
        public IntPtr Body; public int Id, Resets, Clicks;
        public Vector3 LocP, LocOut, WeaponP;                // where it went in and the way out, in the part's space; that place in the weapon's
        public float At, Loose, DripAt, WobbleAt, Tug, Pulled;
        public Vector3 HandWas; public int HandBy = -1;      // where the hand last was (of the body part), and by which reading
        public bool Head;
        public string Name;
        public Apart Off;                                    // it and the whole of him don't touch while it is in him
        public int Solver, SolverV;
        public JointDrive Turn; public bool Turns;           // the hand's own turning force
    }
    private sealed class Striker                             // one hand's weapon, watched for a chop that stays in
    {
        public IntPtr Hand;
        public float Peak, HitAt = -1f, EdgeAt = -1f, Since = -9f, Force, Goes;      // Goes: how deep it is to stick (m)
        public HitZone Zone; public RagdollBody B;
        public Vector3 In;                                   // where it met him, in that part's space
        public Vector3 Way, Dir;                             // how it swings; how it went in
        public bool Known, Live;
    }
    private sealed class Apart { public List<Collider> Cols, Others; public float Until; }

    private readonly List<Lodged> lodged = new();
    private readonly List<Striker> strikers = new();
    private readonly List<Apart> aparts = new();
    private readonly List<MeleeRig> rigBuf = new();
    private bool stuckBroken;
    private int stuckErrors, stuckLogs, lodgedSinceLog, yankedSinceLog, slippedSinceLog, chopsSinceLog;

    private static float StickK => Math.Clamp(Settings.Gore(Settings.WeaponsStick), 0f, 3f);
    private bool StickOn => !stuckBroken && StickK > 0f;

    private void StuckFail(Exception e)
    {
        if (++stuckErrors < 3) { Plugin.L.LogWarning($"Sanguine: weapons sticking: {(stuckErrors == 1 ? e.ToString() : e.Message)}"); return; }
        stuckBroken = true;
        Plugin.L.LogWarning("Sanguine: weapons no longer get stuck (it keeps failing)");
        for (int i = lodged.Count - 1; i >= 0; i--) LetLoose(i, 0f);
    }

    // the melee weapons the player holds: one on a screen, up to two in VR
    private List<MeleeRig> RigsNow()
    {
        rigBuf.Clear();
        var p = player;
        if (p == null || p.WasCollected) return rigBuf;
        var r = p.MeleeRigNow;
        if (r != null) rigBuf.Add(r);
        var hands = p.VrHands;
        for (int i = 0; hands != null && i < hands.Length; i++)
        {
            var it = hands[i]?.Item;
            if (it == null || it.WasCollected || it.Kind != VrItemKind.Melee) continue;
            r = it.Rig;
            if (r != null && !rigBuf.Exists(q => q.Pointer == r.Pointer)) rigBuf.Add(r);
        }
        return rigBuf;
    }

    private bool HandStuck(MeleeHand h) { foreach (var s in lodged) if (s.Hand.Pointer == h.Pointer) return true; return false; }

    private void UpdateStuck(float dt, float now)
    {
        if (stuckBroken) return;
        try
        {
            for (int i = aparts.Count - 1; i >= 0; i--)
            {
                if (now < aparts[i].Until && now > aparts[i].Until - 5f) continue;
                Part2(aparts[i], false);
                aparts.RemoveAt(i);
            }
            if (!StickOn || player == null || player.WasCollected)
            {
                for (int i = lodged.Count - 1; i >= 0; i--) LetLoose(i, 0f);
                strikers.Clear();
                return;
            }
            if (dt <= 0f) return;
            var rigs = RigsNow();
            for (int i = lodged.Count - 1; i >= 0; i--) StepLodged(i, rigs, dt, now);
            foreach (var r in rigs)
            {
                if (r.Fists || !r.Alive) continue;
                var m = r.Model;
                if (m != WeaponModel.Axe && m != WeaponModel.Machete && m != WeaponModel.Longsword) continue;      // (a hammer only sticks in the head: LodgeBlunt)
                var hands = r.Hands;
                for (int i = 0; hands != null && i < hands.Length; i++) if (hands[i] != null && !HandStuck(hands[i])) WatchChop(r, hands[i], m, dt, now);
            }
            if (strikers.Count > 6) strikers.RemoveAt(0);
        }
        catch (Exception e) { StuckFail(e); }
    }

    // ================================================================ in it goes

    // the game's hammer, or a heavy one another mod brings (the Sledgehammer mod's is number 101: so it never stuck)
    private static bool IsHammer(MeleeRig r)
    {
        var m = r.Model;
        if (m == WeaponModel.Hammer) return true;
        if ((int)m < 100) return false;
        try { var p = r.P; return p != null && p.Mass >= 2.5f || (int)m == 101; } catch { return (int)m == 101; }
    }

    // the point of it farthest along `way` (its blade or head first)
    private static bool Foremost(MeleeHand h, Vector3 way, out Vector3 at)
    {
        at = default;
        var cols = h.W?.Blade926;
        if (cols == null || cols.Length == 0) cols = h.W?.Colliders955;
        float most = float.MinValue;
        for (int c = 0; cols != null && c < cols.Length; c++)
        {
            if (cols[c] == null || cols[c].isTrigger) continue;
            Vector3 q = cols[c].ClosestPoint((Vector3)cols[c].bounds.center + way * 2f);
            float d = Dot(q, way);
            if (IsFiniteV(q) && d > most) { most = d; at = q; }
        }
        return most > float.MinValue;
    }

    // a blunt weapon struck his head, and the skull held (HeadBlows). site: where; hc: the head's middle; way: into it
    private void LodgeBlunt(RagdollBody b, int id, HitZone head, Vector3 site, Vector3 hc, Vector3 way, float J, float now)
    {
        if (!StickOn || J < 110f || lodged.Count >= 2 || head.Body == null) return;
        try
        {
            float chance = Math.Clamp(0.30f + (J - 110f) / 450f, 0.30f, 0.75f) * StickK;
            string say = "no sledgehammer in hand";
            bool goes = Rand() < chance;
            foreach (var r in RigsNow())
            {
                if (r.Fists || !r.Alive) continue;
                if (!IsHammer(r)) { say = $"a {r.Model}: never sticks in bone"; continue; }
                var hands = r.Hands;
                for (int i = 0; hands != null && i < hands.Length; i++)
                {
                    var h = hands[i];
                    var rb = h?.Body;
                    if (rb == null || HandStuck(h)) continue;
                    if (!goes) { say = "it doesn't stick"; continue; }
                    // the part of it nearest his head (it may have bounced off already)
                    var cols = h.W?.Blade926;
                    if (cols == null || cols.Length == 0) cols = h.W?.Colliders955;
                    float near = 9f;
                    Vector3 at = default;
                    for (int c = 0; cols != null && c < cols.Length; c++)
                    {
                        if (cols[c] == null || cols[c].isTrigger) continue;
                        Vector3 q = cols[c].ClosestPoint(hc);
                        float d = (q - hc).magnitude;
                        if (IsFiniteV(q) && d < near) { near = d; at = q; }
                    }
                    // sunk ~3 cm into it
                    var move = near < 0.068f ? default : hc - way * 0.068f - at;
                    say = $"its nearest point {near * 100f:0} cm from the head's middle, to be moved {move.magnitude * 100f:0} cm";
                    if (near > 0.5f || move.magnitude > 0.40f) { say += ": too far"; continue; }
                    Lodge(r, h, b, id, head, hc - way * 0.095f, way * -1f, move, now, $"{J:0} J");
                    return;
                }
            }
            if (Settings.DebugLog.Value && stuckLogs++ < 80) Plugin.L.LogInfo($"Sanguine: a blow of {J:0} J on body {id}'s head (chance to stick {Math.Min(chance, 1f) * 100f:0}%): {say}");
        }
        catch (Exception e) { StuckFail(e); }
    }

    // A weapon swung into him: whether it sticks is settled the moment it meets him, and then it is stopped as deep in
    // as it was to go. (First it had to come to rest inside him by itself: a hard chop goes on through, all the more
    // when he lies there, so it only ever stuck in him standing.)
    private void WatchChop(MeleeRig r, MeleeHand h, WeaponModel m, float dt, float now)
    {
        var rb = h.Body;
        if (rb == null) return;
        Striker s = null;
        foreach (var q in strikers) if (q.Hand == h.Pointer) s = q;
        if (s == null) strikers.Add(s = new Striker { Hand = h.Pointer });
        float hitAt = h.HitAt, edgeAt = h.W != null ? h.W.EdgeCutAt958 : -1f;
        // how its blade or head moves
        var tool = h.W?.Blade926;
        Vector3 v = tool != null && tool.Length > 0 && tool[0] != null ? rb.GetPointVelocity(tool[0].bounds.center) : rb.linearVelocity;
        s.Peak *= MathF.Exp(-dt / 0.10f);
        if (v.magnitude > s.Peak) { s.Peak = v.magnitude; s.Way = Unit(v); }
        bool hit = s.Known && hitAt != s.HitAt, edge = s.Known && edgeAt != s.EdgeAt;
        s.Known = true;
        s.HitAt = hitAt;
        s.EdgeAt = edgeAt;
        if ((hit || edge) && !s.Live && now - s.Since > 0.35f && s.Peak > 4.5f)
        {
            HitZone z = null;
            RagdollBody of = null;
            var want = edge ? h.W.EdgeCutRb958 : null;
            var zone = hit ? h.HitZone : null;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count && z == null; i++)
                {
                    var q = parts[i];
                    if (q == null || q.Body == null) continue;
                    if ((zone != null && q.Pointer == zone.Pointer) || (want != null && q.Body.Pointer == want.Pointer)) { z = q; of = b; }
                }
                if (z != null) break;
            }
            if (z != null && z.Shape != null)
            {
                s.Since = now;
                s.Force = s.Peak;
                s.Dir = s.Way;
                chopsSinceLog++;
                float chance = Math.Clamp(0.15f + 0.05f * (s.Force - 5f), 0.1f, 0.6f) * (m == WeaponModel.Axe ? 1f : m == WeaponModel.Machete ? 0.6f : 0.4f);
                chance *= StickK;
                bool goes = Rand() < chance;
                if (Settings.DebugLog.Value && stuckLogs++ < 80)
                    Plugin.L.LogInfo($"Sanguine: {m} into body {of.Id}'s {z.name} at {s.Force:0.0} m/s ({(edge ? "cutting" : "a hit")}{(of.Dead ? ", dead" : "")}; chance to stick {Math.Min(chance, 1f) * 100f:0}%) -> {(goes ? "to stick" : "free")}");
                // where it met him: the game's own point, else where its blade is now, on that part. (The side of the part it came from
                // put a chop at his neck into his chest, 30-70 cm from where it hit: owner, "it automatically puts it into his chest")
                Vector3 met = h.HitPt937;
                if (goes && (!hit || !IsFiniteV(met) || ((Vector3)z.Shape.ClosestPoint(met) - met).magnitude > 0.06f))
                {
                    met = default;
                    if (Foremost(h, s.Dir, out Vector3 tipNow) && IsFiniteV(tipNow))
                    {
                        Vector3 on = z.Shape.ClosestPoint(tipNow);
                        if ((on - tipNow).magnitude < 0.10f) met = on;
                    }
                    if (met.sqrMagnitude == 0f) { goes = false; stuckRefusedSinceLog++; if (Settings.DebugLog.Value && stuckLogs++ < 80) Plugin.L.LogInfo($"Sanguine: the {m} doesn't stick after all: where it met him isn't known"); }
                }
                // (at his neck: a blade cuts there, it doesn't stay in)
                if (goes && NeckAt(of, met, out float under))
                {
                    goes = false;
                    stuckRefusedSinceLog++;
                    if (Settings.DebugLog.Value && stuckLogs++ < 80) Plugin.L.LogInfo($"Sanguine: the {m} doesn't stick: it met him at the neck ({under * 100f:0} cm under his head's middle)");
                }
                if (goes)
                {
                    s.Zone = z;
                    s.B = of;
                    s.In = z.Body.transform.InverseTransformPoint(met);
                    s.Goes = 0.035f + 0.035f * Rand() + 0.0015f * Math.Min(s.Force, 14f);
                    s.Live = true;
                }
            }
        }
        if (!s.Live) return;
        float age = now - s.Since;
        if (age > 0.25f || age < 0f || s.Zone == null || s.Zone.WasCollected || s.Zone.Body == null || s.Zone.Shape == null || s.B == null || s.B.WasCollected || lodged.Count >= 2)
        {
            s.Live = false;
            if (Settings.DebugLog.Value && stuckLogs++ < 80) Plugin.L.LogInfo($"Sanguine: the {m} didn't stick after all ({(age > 0.25f ? "it never got that deep" : "the part is gone")})");
            return;
        }
        if (!Foremost(h, s.Dir, out Vector3 tip)) { s.Live = false; return; }
        // where it went in: his skin, met from outside along the swing
        Vector3 into = s.Zone.Body.transform.TransformPoint(s.In);
        float deep = Dot(tip - into, s.Dir);
        // (a moment for the game's own cut; then at the depth it was to reach, or where it stopped)
        if (age < 0.02f || (deep < s.Goes && age < 0.06f)) return;
        s.Live = false;
        // (in a frame or two a hard swing is half a metre on: back to where it met him)
        var move = into + s.Dir * s.Goes - tip;
        bool sits = move.magnitude < 0.14f;                  // (moved 30-70 cm, it jumped into another part of him)
        if (!sits) stuckRefusedSinceLog++;
        if (Settings.DebugLog.Value && stuckLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: the {m} is {deep * 100f:0.0} cm in after {age * 1000f:0} ms, {move.magnitude * 100f:0.0} cm from where it is to stick: {(sits ? $"stopped {s.Goes * 100f:0.0} cm in" : "too far off to stick")}");
        if (sits) Lodge(r, h, s.B, s.B.Id, s.Zone, into, s.Dir * -1f, move, now, $"{s.Force:0.0} m/s");
    }
    // is that place at his neck: under his head's middle, over his shoulders, near the line down from it?
    private int stuckRefusedSinceLog;
    private bool NeckAt(RagdollBody b, Vector3 at, out float under)
    {
        under = 0f;
        var hz = b?.Head;
        if (hz == null || hz.Body == null) return false;
        HeadFrame(b, hz, out Vector3 hc, out _, out Vector3 up, out _);
        var d = at - hc;
        under = -Dot(d, up);
        var side = d + up * under;
        return under > 0.045f && under < 0.20f && side.magnitude < 0.085f;
    }

    // into: where it went in; o: the way out; move: what it is shifted by first (so it is sunk in)
    private void Lodge(MeleeRig r, MeleeHand h, RagdollBody b, int id, HitZone z, Vector3 into, Vector3 o, Vector3 move, float now, string how)
    {
        Rigidbody rb = h.Body, part = z.Body;
        if (!IsFiniteV(into) || !IsFiniteV(move) || !(o.sqrMagnitude > 0.5f)) return;
        if (move.sqrMagnitude > 1e-8f)
        {
            Vector3 to = (Vector3)rb.position + move;
            rb.position = to;
            rb.transform.position = to;
        }
        foreach (var a in aparts) Part2(a, false);           // (the last one it came out of)
        aparts.Clear();
        // It and the rest of him must not touch any more: his arms and shoulders pushing at what is fast in him shook both.
        var off = new Apart { Cols = new List<Collider>(), Others = new List<Collider>(), Until = float.MaxValue };
        var his = h.W?.Colliders955;
        for (int k = 0; his != null && k < his.Length; k++) if (his[k] != null) off.Cols.Add(his[k]);
        var zones = b.Parts;
        for (int k = 0; zones != null && k < zones.Count; k++) if (zones[k] != null && zones[k].Shape != null) off.Others.Add(zones[k].Shape);
        Part2(off, true);
        rb.linearVelocity = part.GetPointVelocity(into);
        rb.angularVelocity = part.angularVelocity;
        Physics.SyncTransforms();
        var j = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.autoConfigureConnectedAnchor = false;
        j.enableCollision = false;
        j.anchor = rb.transform.InverseTransformPoint(into);
        j.connectedBody = part;
        j.connectedAnchor = part.transform.InverseTransformPoint(into);
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
        j.projectionMode = JointProjectionMode.PositionAndRotation;
        j.projectionDistance = 0.01f;
        j.projectionAngle = 2f;
        var s = new Lodged
        {
            Off = off, Solver = rb.solverIterations, SolverV = rb.solverVelocityIterations,
            Rig = r, Hand = h, Weapon = rb, Zone = z, Part = part, Joint = j, Body = b.Pointer, Id = id, At = now, DripAt = now + 0.1f, Head = z.Region == BodyRegion.Head,
            LocP = part.transform.InverseTransformPoint(into), LocOut = part.transform.InverseTransformDirection(o), WeaponP = rb.transform.InverseTransformPoint(into),
            Resets = player.MeleeResets, Name = r.Model.ToString()
        };
        // (worked out as carefully as his own joints are)
        rb.solverIterations = Math.Max(s.Solver, 30);
        rb.solverVelocityIterations = Math.Max(s.SolverV, 14);
        if (h.Joint != null) { s.Turn = h.Joint.slerpDrive; s.Turns = s.Turn.maximumForce > 0f && s.Turn.positionSpring > 0f; }
        lodged.Add(s);
        lodgedSinceLog++;
        HeadBlood(into, o, 0.5f, 12, now);
        GoreSound(s.Head ? GoreMix.Kind.Crunch : GoreMix.Kind.Squish, into, 0.9f, s.Head ? 0.95f : 0.85f);
        NoteBleeding(into);
        if (Settings.DebugLog.Value && stuckLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: the {s.Name} is stuck in body {id}'s {z.name} ({how}, moved {move.magnitude * 100f:0.0} cm to sit in it)");
    }

    // ================================================================ and out again

    private void StepLodged(int i, List<MeleeRig> rigs, float dt, float now)
    {
        var s = lodged[i];
        bool there = s.Weapon != null && !s.Weapon.WasCollected && s.Part != null && !s.Part.WasCollected && s.Joint != null && !s.Joint.WasCollected && s.Rig.Alive;
        bool held = false;
        foreach (var r in rigs) held |= r.Pointer == s.Rig.Pointer;
        bool body = false;
        foreach (var b in bodies) body |= b != null && !b.WasCollected && b.Pointer == s.Body && b.Id == s.Id;
        if (!there || !held || !body || MopHoldsHands || player.MeleeResets != s.Resets)
        {
            slippedSinceLog++;
            LetLoose(i, 0f);
            return;
        }
        Vector3 p = s.Part.transform.TransformPoint(s.LocP), o = Unit(s.Part.transform.TransformDirection(s.LocOut));
        // (it was torn out some other way)
        if (((Vector3)s.Weapon.transform.TransformPoint(s.WeaponP) - p).magnitude > 0.2f) { slippedSinceLog++; LetLoose(i, 0f); return; }

        // The hand wants to hold it its own way, he pulls it his: it gives way to him, else the two of them shake.
        if (s.Turns && s.Hand.Joint != null)
        {
            var d0 = s.Turn;
            d0.positionSpring *= 0.12f;
            d0.positionDamper *= 0.5f;
            d0.maximumForce *= 0.2f;
            s.Hand.Joint.slerpDrive = d0;
        }

        // How the hand pulls. Only its own movement counts: by itself it goes back to its place after the swing, and
        // would work the weapon loose with nobody pulling.
        float tug = 0f, pull = 0f;
        var grip = s.Hand.W?.MainGrip;
        if (grip != null)
        {
            Vector3 g = grip.position, hand = s.Hand.Handle != null ? (Vector3)s.Hand.Handle.position : g, goal = s.Hand.Goal;
            var d = hand - g;
            int by = IsFiniteV(goal) && (goal - g).magnitude < 1.6f ? 1 : 0;
            if (by == 1) hand = goal;
            d = hand - g;
            if (IsFiniteV(d))
            {
                tug = d.magnitude;
                var rel = hand - p;
                var step = rel - s.HandWas;
                if (s.HandBy == by && now - s.At > 0.8f && step.magnitude < 0.5f)
                {
                    // outwards, or towards the player
                    var back = viewCam != null ? Unit((Vector3)viewCam.transform.position - p) : o;
                    pull = Math.Max(Math.Max(Dot(step, o), Dot(step, back)), 0f);
                    if (pull < 0.35f * dt) pull = 0f;        // (he sways, the hand trembles)
                }
                s.HandWas = rel;
                s.HandBy = by;
            }
        }
        s.Tug = Math.Max(s.Tug, tug);
        // ~half a metre of pulling, or three or four clicks
        if (tug > 0.08f) { s.Loose += 1.9f * pull; s.Pulled += pull; }
        var session = player.Session;
        bool paused = session != null && (session.InMenu || session.Paused);
        if (!paused && now - s.At > 0.25f && now - s.WobbleAt > 0.12f && KeyPressed(KeyCode.Mouse0))
        {
            s.Clicks++;
            s.Loose += 0.24f + 0.14f * Rand();
            Wrench(s, p, o, 1f, now);
        }
        else if (pull > 0.8f * dt && now - s.WobbleAt > 0.5f) Wrench(s, p, o, 0f, now);
        if (now >= s.DripAt && now - s.At < 30f)
        {
            s.DripAt = now + 0.12f + 0.02f * (now - s.At) + 0.2f * Rand();
            if (FlyBudget()) Droplets.Launch(p + RandomDir() * 0.012f, (Vector3)s.Part.GetPointVelocity(p), 0.0028f + 0.0014f * Rand(), BloodDroplets.Kind.Drip, 0.08f + 0.12f * Rand());
        }
        if (s.Loose >= 1f) Yank(i, p, o, now);
    }

    // it gives a little: he is jerked by it, and it squelches
    private void Wrench(Lodged s, Vector3 p, Vector3 o, float k, float now)
    {
        s.WobbleAt = now;
        if (k > 0f) s.Part.AddForceAtPosition((o + RandomDir() * 0.35f) * (1.1f * k), p, ForceMode.VelocityChange);
        HeadBlood(p, o, 0.5f, (int)(3 + 5 * k), now);
        GoreSound(GoreMix.Kind.Squish, p, 0.35f + 0.25f * k, 1.1f);
    }

    private void Yank(int i, Vector3 p, Vector3 o, float now)
    {
        var s = lodged[i];
        yankedSinceLog++;
        if (Settings.DebugLog.Value && stuckLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: the {s.Name} yanked out of body {s.Id}'s {s.Zone.name} after {now - s.At:0.0} s ({s.Clicks} clicks, pulled over {s.Pulled * 100f:0} cm, the hand {s.Tug * 100f:0} cm from it at most)");
        LetLoose(i, 1.6f);
        HeadBlood(p, o, 0.35f, 26, now);
        GoreSound(GoreMix.Kind.Pull, p, 1f, s.Head ? 0.95f : 0.85f);
        NoteBleeding(p);
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 2f);
        int bits = Settings.Gore(Settings.FleshChunks) > 0f ? 2 + rng.Next(3) : 0;
        bool brain = s.Head && !InsidesOf(s.Id, out _).Has(OrganKind.Brain);
        for (int k = 0; k < bits; k++)
            Throw(p + o * 0.01f, (o * (0.5f + 0.9f * Rand()) + RandomDir() * 0.5f + Vector3.up * 0.4f) * far, 0.006f + 0.008f * Rand(), s.Head ? Rand() < 0.5f ? (byte)2 : brain ? (byte)1 : (byte)0 : (byte)0, s.Body, s.Id, now);
        if (brain)
        {
            int n = (int)(1.2f * JellyK + Rand());
            for (int k = 0; k < n; k++) JellyAt(s.Body, s.Id, 3 + rng.Next(3), p + o * 0.025f, o * (0.5f + 0.8f * Rand()) + RandomDir() * 0.3f + Vector3.up * 0.3f, now);
        }
    }

    // the joint goes; kick: how fast it comes out (m/s)
    private void LetLoose(int i, float kick)
    {
        var s = lodged[i];
        lodged.RemoveAt(i);
        if (s.Off != null) { s.Off.Until = Time.time + 0.45f; aparts.Add(s.Off); }
        try
        {
            if (s.Joint != null && !s.Joint.WasCollected) UnityEngine.Object.Destroy(s.Joint);
            if (s.Weapon == null || s.Weapon.WasCollected || s.Part == null || s.Part.WasCollected) return;
            // they still overlap: pushed apart by the physics it would shoot out and hit him again
            s.Weapon.solverIterations = s.Solver;
            s.Weapon.solverVelocityIterations = s.SolverV;
            if (s.Turns && s.Hand.Joint != null) s.Hand.Joint.slerpDrive = s.Turn;
            if (kick > 0f) s.Weapon.linearVelocity = (Vector3)s.Weapon.linearVelocity + (Vector3)s.Part.transform.TransformDirection(s.LocOut) * kick;
        }
        catch (Exception e) { if (stuckErrors++ < 3) Plugin.L.LogWarning($"Sanguine: letting a stuck weapon go: {e.Message}"); }
    }

    private static void Part2(Apart a, bool off)
    {
        foreach (var o in a.Others)
        {
            if (o == null || o.WasCollected) continue;
            foreach (var c in a.Cols) if (c != null && !c.WasCollected) Physics.IgnoreCollision(c, o, off);
        }
    }

    // his head breaks open: whatever stuck in it comes free
    private void LetLooseOf(int id) { for (int i = lodged.Count - 1; i >= 0; i--) if (lodged[i].Id == id && lodged[i].Head) LetLoose(i, 0.6f); }

    private void ClearStuck()
    {
        for (int i = lodged.Count - 1; i >= 0; i--) LetLoose(i, 0f);
        try { foreach (var a in aparts) Part2(a, false); } catch { }
        aparts.Clear();
        strikers.Clear();
    }

    private string StuckStatus()
    {
        string s = stuckBroken ? "weapons can't stick" : $"weapons stuck {lodged.Count} (went in {lodgedSinceLog}, yanked out {yankedSinceLog}, slipped out {slippedSinceLog}; chops watched {chopsSinceLog}, not stuck after all {stuckRefusedSinceLog} (at the neck, too far off, place unknown){(lodged.Count > 0 ? $"; {lodged[0].Loose * 100f:0}% loose, pulled over {lodged[0].Pulled * 100f:0} cm" : "")})";
        lodgedSinceLog = yankedSinceLog = slippedSinceLog = chopsSinceLog = stuckRefusedSinceLog = 0;
        return s;
    }
}
