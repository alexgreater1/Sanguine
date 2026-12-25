using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// A head caved in deep splits in two (owner: "it could actually split his head in two and make it flop around";
/// setting HeadsSplitInTwo). The game's blade cuts it through (as near the middle and as upright as his trunk lets
/// it: the game carries a cut on through all of him in one piece with the head), nothing is put away: the half beyond
/// the cut hangs on at the bottom of the split by a joint of ours, a hinge along that edge, sprung weakly towards
/// 70-95 degrees open and little damped, so it falls open, swings and flops whenever he moves (no projection: that
/// snapped it about). It splits along the blow, across it (the struck side off) or the top of the skull off (SplitInTwo).
/// Both flat faces get a torn rim (FlowCore.Torn.cs: Tear.Hinge) and sinew strings across, the brain is cut in two with
/// it (FlowCore.Organs.Halves.cs) and half of it goes with the half that falls open. The half bumps into the rest of
/// him, but not into what it lay in when cut until it is out of it (TouchHim). The joint is let go when either side is
/// put away or he is gone.
/// Which way a ConfigurableJoint opens was measured in Unity (TempHinge.cs): a right-hand turn about its axis is a
/// NEGATIVE angle for its X limits, so the opening side is lowAngularXLimit.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Hinge
    {
        public RagdollBody B; public IntPtr Body; public int Id;
        public Rigidbody Piece, Stay; public ConfigurableJoint Joint;
        public float At, Most;                               // when; how far it has fallen open at most (degrees)
        public Quaternion Rel;                               // the piece's turn against the stay when it was hung
        public Vector3 Axis;                                 // (in the stay's space)
        public Collider Shape;                               // the half's own
        public readonly List<Collider> Waits = new();        // parts of him it lay in when it was cut: it may touch them once it is out of them
        public readonly List<Collider> Touch = new();        // (93) parts of him it touches: one it is found deep in again goes back to Waits
        public float LookAt, DeepAt;
        public int Shook;                                    // (93) steps it turned against his head faster than 25 rad/s (the log)
    }

    // The half bumps into the rest of him (owner: the head gore "clips into him"), but never into what it lay in when it was
    // cut (pushed out of that at once, it jumped): those once it has swung out of them. The game's own choice (whether it
    // keeps a cut-off piece from touching him) is logged.
    private string TouchHim(Hinge g, RagdollBody b, HitZone head)
    {
        if (g.Shape == null) return "its own shape not found (it touches him as the game has it)";
        int his = 0, kept = 0, inside = 0;
        var mine = new HashSet<IntPtr>();
        if (head.Shape != null) mine.Add(head.Shape.Pointer);
        int k = 0;
        for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) if (q.Shape != null) mine.Add(q.Shape.Pointer);
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            Look(z.Shape);
            int w = 0;
            for (var q = z.Piece; q != null && w < 12; q = q.Next, w++) Look(q.Shape);
        }
        void Look(Collider c)
        {
            if (c == null || c.Pointer == g.Shape.Pointer || mine.Contains(c.Pointer) || !mine.Add(c.Pointer)) return;
            his++;
            if (Physics.GetIgnoreCollision(g.Shape, c)) kept++;
            if (In(g.Shape, c)) { inside++; Physics.IgnoreCollision(g.Shape, c, true); g.Waits.Add(c); }
            else { Physics.IgnoreCollision(g.Shape, c, false); g.Touch.Add(c); }
        }
        g.LookAt = Time.time + 0.3f;
        return $"of {his} parts of him the game kept {kept} from touching it; now it touches all but the {inside} it lay in";
    }
    private static bool In(Collider a, Collider c, float deeper = 0.002f)
    {
        try
        {
            Transform ta = a.transform, tc = c.transform;
            return Physics.ComputePenetration(a, ta.position, ta.rotation, c, tc.position, tc.rotation, out UnityEngine.Vector3 _, out float far) && far > deeper;
        }
        catch { return true; }
    }
    private readonly List<Hinge> hinges = new();
    private int hingesMadeSinceLog, hingesLostSinceLog, hingeLogs, hingeErrors, hingeTouchesSinceLog, hingeDeepSinceLog, hingeShookSinceLog;
    private float hingeOpenMost;

    // the head gives way, and was crushed in deep before: does it split in two? (blow: struck, not shot)
    // A blow the skull can't take any more: 0 it caves in (farther), 1 it splits in two, 2 it is smashed open (blown /
    // burst / the flower, as before the splitting). Caving in gets rarer with each crush; past that a little under
    // half split, the rest are smashed. The game's whole hits ran 4 crushes then always a split (owner: "the default
    // response is always to split it").
    private int blowsCavedSinceLog, blowsInTwoSinceLog, blowsSmashedSinceLog;
    private int BlowGivesWay(HeadState h)
    {
        int c = h.Crushed;
        // (88: up to 7 crushes, and more likely each time than before (85 / 45 / 25 / 10 %): owner, "it should basically
        // completely crush his face in after enough hits (unless it smashes it open or splits before it gets to that point)")
        bool cave = CaveK > 0f && !cavesBroken && c < 7 && h.Done == 0;
        bool two = Settings.Gore(Settings.HeadsSplitInTwo) && HeadsK > 0f && h.Done == 0 && !h.Off && !h.Jaw && !bladeFailed && !tornBroken && c >= 1;      // (91: not with his jaw torn loose: it hangs on that head)
        float pc = !cave ? 0f : Math.Min((c == 0 ? 0.90f : c == 1 ? 0.75f : c == 2 ? 0.65f : c == 3 ? 0.55f : c == 4 ? 0.45f : c == 5 ? 0.35f : 0.25f) * Math.Min(CaveK, 2f), 0.97f);
        if (Rand() < pc)
        {
            h.Crushed++;
            h.Hurt = Math.Min(0.35f + 0.13f * h.Crushed, 0.85f);
            blowsCavedSinceLog++;
            return 0;
        }
        if (two && Rand() < 0.45f) { blowsInTwoSinceLog++; return 1; }
        blowsSmashedSinceLog++;
        return 2;
    }

    private bool HingeSplits(HeadState h, bool blow)
    {
        if (!Settings.Gore(Settings.HeadsSplitInTwo) || HeadsK <= 0f || h.Done > 0 || h.Off || h.Jaw || bladeFailed || tornBroken || h.Crushed < 1) return false;
        float chance = blow ? (h.Crushed <= 1 ? 0.20f : h.Crushed == 2 ? 0.55f : h.Crushed == 3 ? 0.75f : 1f) : (h.Crushed <= 1 ? 0f : 0.45f);
        return Rand() < chance;
    }

    // at: where it was hit, way: into his head there
    // Three ways it goes (owner: "they should split in differing directions"): along the blow (one side from the other),
    // across it (the struck side, his face or the back of his head, comes away and hangs) or the top of his skull lifted
    // off like a lid, hinged on the far side. The game's cut is tipped from that as little as his trunk needs (BestCut).
    private void SplitInTwo(RagdollBody b, int id, Vector3 at, Vector3 way, float hard, string why, float now)
    {
        var head = b.Head;
        if (head == null) return;
        HeadFrame(b, head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd);
        var flat = way - up * Dot(way, up);
        flat = flat.magnitude < 0.3f ? fwd * (Rand() < 0.5f ? 1f : -1f) : Unit(flat);
        float pick = Rand();
        int family = pick < 0.4f ? 0 : pick < 0.75f ? 1 : 2;
        Vector3 n, p;
        if (family == 0)
        {
            n = Unit(Cross(flat, up));
            // (the half that falls open is the one on top as he lies, if one is)
            float lie = Dot(n, Vector3.up);
            if (lie < -0.25f || (MathF.Abs(lie) <= 0.25f && Rand() < 0.5f)) n = n * -1f;
            p = hc + n * Math.Clamp(Dot(at - hc, n), -0.02f, 0.02f);
        }
        else if (family == 1)
        {
            n = flat * -1f;                                   // (the side it came from)
            if (Dot(n, Vector3.up) < -0.55f) n = flat;        // (he lies on it: the other side)
            p = hc + n * (0.004f + 0.02f * Rand());
        }
        else
        {
            n = Unit(up + flat * (0.25f + 0.35f * Rand()));   // (lower on the far side: hinged there, the struck side lifts)
            p = hc + up * (0.022f + 0.016f * Rand());
        }
        // (never quite straight)
        n = Unit(n + RandomDir() * 0.12f);
        hingeWays[family]++;
        BreakHead(b, id, HeadBreak.Blown, p, n, Unit(n + up * 0.3f), hard, why + (family == 0 ? "; split along the blow" : family == 1 ? "; the struck side split off" : "; the top of his skull split off"), now, null, false, true);
    }
    private readonly int[] hingeWays = new int[3];

    // just cut (cp, cn: the game's cut, cn towards the half beyond it): that half hangs on at the bottom of the split
    // (cn is turned round if the game kept the other side as his head)
    private void HangHalf(HeadJob j, Vector3 cp, ref Vector3 cn, Vector3 hc, Vector3 up, float now)
    {
        string why = "";
        try
        {
            var stay = j.Head.Body;
            if (stay != null && Dot((Vector3)stay.worldCenterOfMass - cp, cn) > 0.003f) cn = cn * -1f;
            Rigidbody piece = null;
            Collider shape = null;
            float most = 0f;
            int k = 0;
            for (var q = j.Head.Piece; q != null && k < 12; q = q.Next, k++)
            {
                var rb = q.Body;
                if (rb == null || stay == null || rb.Pointer == stay.Pointer || IsAway(rb.transform)) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (!IsFiniteV(c) || Dot(c - cp, cn) <= 0.003f || (c - hc).magnitude > 0.25f) continue;
                if (piece == null || rb.mass > most) { piece = rb; most = rb.mass; shape = q.Shape; }
            }
            if (stay == null) why = "his head has no body";
            else if (piece == null) why = "no half beyond the cut";
            if (why.Length > 0) { HingeSay(j.Id, $"split in two, but nothing hangs on: {why}"); if (headStates.TryGetValue(j.Id, out var hn)) hn.Hinged = false; return; }
            // (88: what he had caved in stays, each half with its share: owner, "if you cave his head in, then split it, the caved in gore gets removed")
            SplitCaves(j, stay, piece, cp, cn);

            // the bottom of the split, towards his neck; the hinge along it
            Vector3 down = up * -1f, d = down - cn * Dot(down, cn);
            if (d.magnitude < 0.25f) d = Cross(cn, Cross(down, cn).magnitude > 0.1f ? Cross(down, cn) : Vector3.right);
            d = Unit(d);
            HeadFrame(j.B, j.Head, out _, out Vector3 right, out _, out Vector3 fwd);
            float dr = Dot(d, right) / 0.076f, df = Dot(d, fwd) / 0.095f, du = Dot(d, up) / 0.112f;
            float reach = 1f / MathF.Sqrt(Math.Max(dr * dr + df * df + du * du, 1e-4f));
            Vector3 o = hc - cn * Dot(hc - cp, cn), h = o + d * (reach * 0.80f), a = Unit(Cross(cn, d));
            Physics.SyncTransforms();
            // (a right-hand turn about a opens it: the cut face above the hinge goes off along cn. 81 held it with projection
            // and 7-degree side limits: once it lay against something the joint snapped it back every step = it "glitched
            // around", and it hardly opened. Now (TempHinge, a half-head hull on a jointed body on a floor): no projection,
            // soft side play, and a weak spring towards open, under-damped, so it falls open, swings past and wobbles back a
            // few times, and swings again whenever he is moved)
            var w = a * ((2.5f + 1.5f * Rand()) * Math.Clamp(j.Hard, 0.8f, 1.3f));
            piece.angularVelocity = (Vector3)stay.angularVelocity + w;
            piece.linearVelocity = (Vector3)stay.GetPointVelocity(h) + Cross(w, (Vector3)piece.worldCenterOfMass - h);
            var jt = new ConfigurableJoint(piece.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
            jt.autoConfigureConnectedAnchor = false;
            jt.enableCollision = false;
            jt.anchor = piece.transform.InverseTransformPoint(h);
            jt.connectedBody = stay;
            jt.connectedAnchor = stay.transform.InverseTransformPoint(h);
            jt.axis = piece.transform.InverseTransformDirection(a);
            jt.secondaryAxis = piece.transform.InverseTransformDirection(cn);
            jt.xMotion = jt.yMotion = jt.zMotion = ConfigurableJointMotion.Locked;
            jt.angularXMotion = ConfigurableJointMotion.Limited;
            jt.angularYMotion = jt.angularZMotion = ConfigurableJointMotion.Limited;
            jt.lowAngularXLimit = new SoftJointLimit { limit = -125f };
            jt.highAngularXLimit = new SoftJointLimit { limit = 2f };
            jt.angularYLimit = new SoftJointLimit { limit = 14f };
            jt.angularZLimit = new SoftJointLimit { limit = 14f };
            float open = 70f + 25f * Rand(), mass = Math.Clamp(piece.mass, 0.2f, 5f);
            jt.targetRotation = UnityEngine.Quaternion.Euler(-open, 0f, 0f);       // (negative: the opening side, as the limits)
            jt.angularXDrive = new JointDrive { positionSpring = 1.5f * mass, positionDamper = 0.03f * mass, maximumForce = 1e4f };
            jt.angularYZDrive = new JointDrive { positionSpring = 0.3f * mass, positionDamper = 0.015f * mass, maximumForce = 1e4f };
            jt.projectionMode = JointProjectionMode.None;
            piece.solverIterations = Math.Max(piece.solverIterations, 16);
            piece.solverVelocityIterations = Math.Max(piece.solverVelocityIterations, 4);
            piece.angularDamping = Math.Max(piece.angularDamping, 0.1f);
            piece.WakeUp();
            var hg = new Hinge
            {
                B = j.B, Body = j.B.Pointer, Id = j.Id, Piece = piece, Stay = stay, Joint = jt, At = now, Shape = shape,
                Rel = Quaternion.Inverse(stay.rotation) * piece.rotation, Axis = stay.transform.InverseTransformDirection(a)
            };
            string touch = TouchHim(hg, j.B, j.Head);
            hinges.Add(hg);
            while (hinges.Count > 12) { LetHingeGo(hinges[0], "too many"); hinges.RemoveAt(0); }
            hingesMadeSinceLog++;
            // (torn flesh and sinew strung across the split as it opens)
            // (owner: "more sinew / bits of flesh connected when it splits": strung over the whole face, thick ropes of meat
            // among them that hang on as long as it hangs open, shreds off both faces, bits torn out of it on strings)
            float sk = StrandK;
            if (sk > 0f)
            {
                var face = o - d * (reach * 0.10f);
                Between(stay.transform, piece.transform, face, cn, reach * 0.80f, 26f, sk, now, j.Id, "split in two", 4, 25f);
                HangFlesh(stay.transform, face, cn, 5, reach * 0.6f, now);
                HangFlesh(piece.transform, face, cn * -1f, 5, reach * 0.6f, now);
            }
            if (Settings.Gore(Settings.FleshChunks) > 0f)
            {
                int bits = 3 + rng.Next(3);
                for (int i = 0; i < bits; i++)
                {
                    var at = o + d * (reach * (Rand() - 0.6f)) + a * (reach * 0.8f * (Rand() - 0.5f));
                    var c = Throw(at, (Vector3)stay.GetPointVelocity(at) + cn * (0.4f + 0.8f * Rand()) + Vector3.up * (0.3f + 0.6f * Rand()) + RandomDir() * 0.3f,
                                  0.006f + 0.012f * Rand(), i < 2 && Rand() < 0.7f ? (byte)1 : (byte)0, j.B.Pointer, j.Id, now);
                    if (Rand() < 0.6f) TetherChunk(Rand() < 0.5f ? stay.transform : piece.transform, at, c, now);
                }
            }
            HingeSay(j.Id, $"split in two: '{piece.name}' ({piece.mass:0.00} kg) hangs on '{stay.name}' at the bottom of the split, {(h - hc).magnitude * 100f:0.0} cm from the head's middle, the hinge {Side(Dot(a, fwd), "front", "back")} {Side(Dot(a, right), "right", "left")} {Side(Dot(a, up), "up", "down")}; the half falls open {Side(Dot(cn, right), "right", "left")} {Side(Dot(cn, up), "up", "down")} {Side(Dot(cn, fwd), "forward", "back")}, sprung to {open:0} degrees; {touch}");
        }
        catch (Exception e)
        {
            if (hingeErrors++ < 3) Plugin.L.LogWarning($"Sanguine: hanging half a head on: {(hingeErrors == 1 ? e.ToString() : e.Message)}");
        }
    }

    private void HingeSay(int id, string s)
    {
        if (Settings.DebugLog.Value && hingeLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id}'s head {s}");
    }

    // every frame: let go of what is put away, gone or torn apart
    private void StepHinges(float now)
    {
        for (int i = hinges.Count - 1; i >= 0; i--)
        {
            var g = hinges[i];
            string why = null;
            try
            {
                if (g.B == null || g.B.WasCollected || g.B.Id != g.Id) why = "he is gone";
                else if (g.Joint == null || g.Joint.WasCollected || g.Piece == null || g.Piece.WasCollected || g.Stay == null || g.Stay.WasCollected) why = "its parts are gone";
                else if (goneParts.Count > 0 && (IsAway(g.Piece.transform) || IsAway(g.Stay.transform))) why = "a side of it was put away";
                else
                {
                    var j = g.Joint;
                    Vector3 a = j.transform.TransformPoint(j.anchor), c = g.Stay.transform.TransformPoint(j.connectedAnchor);
                    if ((a - c).magnitude > 0.12f) why = "torn apart";
                    if (why == null && g.Waits.Count > 0 && now >= g.LookAt && g.Shape != null && !g.Shape.WasCollected)
                    {
                        g.LookAt = now + 0.3f;
                        for (int k = g.Waits.Count - 1; k >= 0; k--)
                        {
                            var w = g.Waits[k];
                            if (w == null || w.WasCollected) { g.Waits.RemoveAt(k); continue; }
                            // (93: never while it still lies in it: after 8 s it was made to touch what it lay in anyway, and the
                            // two pushed each other apart every step against the joint: owner, "cracked open heads glitch around")
                            if (In(g.Shape, w)) continue;
                            Physics.IgnoreCollision(g.Shape, w, false);
                            g.Waits.RemoveAt(k);
                            g.Touch.Add(w);
                            hingeTouchesSinceLog++;
                        }
                    }
                    // (93) one it touches that it has got deep into (pushed in by the joint, his limbs folded over it): left alone again till it is out
                    if (why == null && now >= g.DeepAt && g.Shape != null && !g.Shape.WasCollected)
                    {
                        g.DeepAt = now + 0.25f;
                        for (int k = g.Touch.Count - 1; k >= 0; k--)
                        {
                            var w = g.Touch[k];
                            if (w == null || w.WasCollected) { g.Touch.RemoveAt(k); continue; }
                            if (!In(g.Shape, w, 0.012f)) continue;
                            Physics.IgnoreCollision(g.Shape, w, true);
                            g.Touch.RemoveAt(k);
                            g.Waits.Add(w);
                            hingeDeepSinceLog++;
                        }
                    }
                    if (why == null)
                    {
                        var rw = (Vector3)g.Piece.angularVelocity - (Vector3)g.Stay.angularVelocity;
                        if (rw.magnitude > 25f) { g.Shook++; hingeShookSinceLog++; }
                    }
                    if (why == null && now - g.At < 4f)
                    {
                        // (how far it fell open: the turn about the hinge since it was hung)
                        var rel = Quaternion.Inverse(g.Stay.rotation) * g.Piece.rotation * Quaternion.Inverse(g.Rel);
                        rel.ToAngleAxis(out float ang, out UnityEngine.Vector3 ax);
                        if (ang > 180f) ang -= 360f;
                        g.Most = Math.Max(g.Most, MathF.Abs(ang));
                        hingeOpenMost = Math.Max(hingeOpenMost, g.Most);
                    }
                }
            }
            catch { why = "its parts are gone"; }
            if (why == null) continue;
            if (why != "he is gone") HingeSay(g.Id, $"half let go: {why} (it had fallen open {g.Most:0} degrees)");
            LetHingeGo(g, why);
            hinges.RemoveAt(i);
            hingesLostSinceLog++;
        }
    }

    private static void LetHingeGo(Hinge g, string why)
    {
        try { if (g.Joint != null && !g.Joint.WasCollected) UnityEngine.Object.Destroy(g.Joint); } catch { }
    }

    private string HingeStatus()
    {
        string s = $"split in two and hanging {hingesMadeSinceLog} (now {hinges.Count}, let go {hingesLostSinceLog}, fallen open at most {hingeOpenMost:0} degrees; along the blow {hingeWays[0]}, the struck side off {hingeWays[1]}, the top off {hingeWays[2]}; touching parts of him it lay in once out of them {hingeTouchesSinceLog}, left alone again as it got deep into one {hingeDeepSinceLog}, frames it spun against his head over 25 rad/s {hingeShookSinceLog}); blows the skull gave way to: caved in {blowsCavedSinceLog}, split in two {blowsInTwoSinceLog}, smashed open {blowsSmashedSinceLog}";
        hingesMadeSinceLog = hingesLostSinceLog = hingeTouchesSinceLog = hingeDeepSinceLog = hingeShookSinceLog = blowsCavedSinceLog = blowsInTwoSinceLog = blowsSmashedSinceLog = 0;
        hingeWays[0] = hingeWays[1] = hingeWays[2] = 0;
        hingeOpenMost = 0f;
        return s;
    }
}
