using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (85) Cut off by a blade: an arm, a leg, his head at the neck. The game's own cut stays (it parts him), but its flat faces get
/// cut ends of ours, as torn limbs do (FlowCore.Limbs.cs, TornLimb.Rim with clean set): a low lip of skin, a thick ring of fat,
/// meat cut flat, the bone cut flat. Owner: "amputated limbs have the same gore as the base game, they should use ours", "if you
/// saw his head off, the base game gore shows". Found by WatchParts (FlowCore.Strands.cs) as a new slice right through, with a
/// blade in the player's hand and none of our own cuts (Chop) made on him just then.
/// </summary>
internal sealed partial class FlowCore
{
    internal static int NeckHook, NeckCostsMade;
    internal static float NeckToughK => Math.Clamp((Settings.GoreOn ? Settings.NeckToughness.Value : 1f), 1f, 10f);
    private float ownChopAt = -9f;
    private IntPtr ownChopBody;
    private int cleanEndsSinceLog, cleanCutsSinceLog, cleanSkippedSinceLog, cleanLogs;

    // was that slice one of ours (a head broken, a limb torn off by a shot), made just now?
    private bool OwnChopNow(RagdollBody b, float now) => ownChopBody == b.Pointer && now - ownChopAt < 1f && now >= ownChopAt;

    // The two sides of a cut through `part` (p, n its plane): a on the -n side, d on the +n side. First among the part's own
    // pieces, as they lie on either side; else (cut at his neck: the head goes whole, the other side is his chest; a part come off
    // at its joint) the nearest of his other parts on the side that has none. Pieces of the part and those joined to it first.
    // (186) ownOnly: only the part's own pieces (a trunk just cut: for a moment the game has not split it yet, and his pelvis was taken for the other half
    // of his chest: that half stood open, owner: "he appears hollow"). And where a piece lies is where its collider is: its centre of mass is still the whole part's then
    private static Vector3 LiesAt(Rigidbody rb, Collider sh)
    {
        try { if (sh != null && !sh.WasCollected && sh.enabled) { var b = sh.bounds; if (((Vector3)b.extents).sqrMagnitude > 1e-6f) return b.center; } } catch { }
        return rb.worldCenterOfMass;
    }
    private static bool CutSides(RagdollBody b, HitZone part, Vector3 p, Vector3 n, out Rigidbody a, out Rigidbody d, bool ownOnly = false, bool joinedOnly = false)
    {
        a = d = null;
        float la = float.MaxValue, ld = float.MaxValue;
        IntPtr own = part.Body != null ? part.Body.Pointer : IntPtr.Zero, parent = IntPtr.Zero;
        try { var j = part.Joint; if (j != null && !j.WasCollected && j.connectedBody != null) parent = j.connectedBody.Pointer; } catch { }
        Rigidbody aa = null, dd = null;
        void Look(Rigidbody rb, Collider sh, float extra)
        {
            if (rb == null) return;
            Vector3 c = LiesAt(rb, sh);
            if (!IsFiniteV(c)) return;
            float s = Dot(c - p, n), far = (c - p).magnitude + extra;
            if (far > 0.55f || MathF.Abs(s) < 0.004f) return;
            if (s < 0f) { if (far < la) { la = far; aa = rb; } }
            else if (far < ld) { ld = far; dd = rb; }
        }
        try
        {
            Look(part.Body, part.Shape, 0f);
            int k = 0;
            for (var q = part.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body, q.Shape, 0f);
            if (!ownOnly && (aa == null || dd == null))
            {
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z == null || z.Pointer == part.Pointer || z.Body == null) continue;
                    bool joined = z.Body.Pointer == parent;
                    try { var j = z.Joint; if (!joined && j != null && !j.WasCollected && j.connectedBody != null && j.connectedBody.Pointer == own) joined = true; } catch { }
                    if (joinedOnly && !joined) continue;      // (187: an arm cut through: his other arm lay nearer, and got the end)
                    Look(z.Body, z.Shape, joined ? 0.05f : 0.15f);
                }
            }
        }
        catch { }
        a = aa; d = dd;
        return a != null && d != null && a.Pointer != d.Pointer;
    }

    // our wounds the cut ran through (a gash at his neck sawn through, a hole on both sides of it): they went with both sides, and
    // stood in the air once those were apart (owner: floating skin at a severed head). The game's own cut ends are covered by ours.
    private int opensCutAwaySinceLog;
    private void DropOpensAcross(RagdollBody b, int id, Vector3 p, Vector3 n)
    {
        for (int i = opens.Count - 1; i >= 0; i--)
        {
            var o = opens[i];
            if (o.Id != id || o.B == null || o.B.Pointer != b.Pointer || o.Zone == null || o.Zone.WasCollected || o.Ripped) continue;
            bool across = false;
            try
            {
                Vector3 w = HumanoidTissue.FromRest60(o.Zone, o.Rest);
                float reach = 0.035f + Math.Max(o.Wide, o.Hu) * 0.5f;
                if (IsFiniteV(w) && (w - p).magnitude < 0.35f && MathF.Abs(Dot(w - p, n)) < reach) across = true;
                foreach (var c in o.Cuts)
                {
                    if (across) break;
                    Vector3 ca = HumanoidTissue.FromRest60(o.Zone, c.A), cb = HumanoidTissue.FromRest60(o.Zone, c.B);
                    float sa = Dot(ca - p, n), sb = Dot(cb - p, n);
                    if ((ca - p).magnitude < 0.35f && (sa * sb < 0f || MathF.Abs(sa) < 0.03f || MathF.Abs(sb) < 0.03f)) across = true;
                }
                // (168: and those a hand cut, along all of them)
                foreach (var s in o.Strokes)
                {
                    float last = 0f;
                    for (int k = 0; k < s.P.Count && !across; k++)
                    {
                        Vector3 q = HumanoidTissue.FromRest60(o.Zone, s.P[k]);
                        float d = Dot(q - p, n);
                        if ((q - p).magnitude < 0.35f && (MathF.Abs(d) < 0.02f || (k > 0 && last * d < 0f))) across = true;
                        last = d;
                    }
                }
            }
            catch { }
            if (!across) continue;
            if (o.Rim != null) { rims.Remove(o.Rim); DropRim(o.Rim); }
            DropSeen(o);
            opens.RemoveAt(i);
            opensCutAwaySinceLog++;
            if (Settings.DebugLog.Value && cleanLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id}'s {(o.Gash ? "gash" : "hole")} in its {o.Zone.name} was cut through: taken away (the cut's own ends of ours instead)");
        }
    }

    // a blade's cut right through `part` (p, n its plane; a, d the two pieces): cut ends of ours on both faces
    private void CleanCut(RagdollBody b, int id, HitZone part, Vector3 p, Vector3 n, Rigidbody sideA, Rigidbody sideD, float now, bool ragged = false, bool saw = false)      // (183) saw: a chainsaw's: torn, not cut flat
    {
        if ((!GashesOn && !ragged) || tornBroken || limbsBroken || tornMat == null || part == null || part.Body == null) return;
        var region = part.Region;
        // (142: feet too: the grinder starts at his feet, and their ends stayed the game's, owner: "our gore doesnt show up when hes grinded")
        bool limb = region == BodyRegion.UpperArm || region == BodyRegion.Forearm || region == BodyRegion.Thigh || region == BodyRegion.Shin || region == BodyRegion.Hand || region == BodyRegion.Foot;
        bool neck = false;
        int trunk = 0;
        string why = null;
        if (!limb)
        {
            var hz = b.Head;
            if (region == BodyRegion.Pelvis) trunk = 2;
            // (160: torn in two at the waist: his head may lie metres off by then, blown away, and measured from it that was "his neck")
            else if (region == BodyRegion.Chest && (ragged || HeadIsOff(b, hz) && !NearNeck(b, p))) trunk = 1;
            else if (region == BodyRegion.Head || region == BodyRegion.Chest)
            {
                if (hz == null || hz.Body == null) { if (region == BodyRegion.Chest) trunk = 1; else why = "no head"; }
                else
                {
                    // (only through his neck, under his jaw: through his skull the game's own cut stays, with the emptied skull of
                    // FlowCore.Organs.Hollows.cs)
                    HeadFrame(b, hz, out Vector3 hc, out _, out Vector3 up, out _);
                    float under = -Dot(p - hc, up);
                    if (region == BodyRegion.Head && under < 0.055f) why = $"through his head ({under * 100f:0.0} cm under its middle)";
                    else if (region == BodyRegion.Chest && under > 0.17f) trunk = 1;      // (87: cut in half: his chest with ours too)
                    else neck = true;
                }
            }
            else why = $"a {region}";
        }
        if (trunk > 0 && !Trunk(b, out _) && !(JointsOf(b)?.HasTrunk ?? false)) why = $"a {region} (his trunk's frame unknown)";
        if (why != null)
        {
            cleanSkippedSinceLog++;
            if (Settings.DebugLog.Value && cleanLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id}'s {part.name} cut through by a blade: the game's own ends ({why})");
            return;
        }
        // (n away from his trunk: the face that stays looks along it; his trunk itself cut: away from the middle of his chest)
        Transform root = null;
        if (region == BodyRegion.Thigh || region == BodyRegion.Shin || region == BodyRegion.Foot || trunk == 2) { var pv = b.Pelvis; if (pv != null) root = pv.transform; }
        else { var ch = b.Chest; if (ch != null) root = ch.transform; }
        bool flip = root != null && Dot((Vector3)root.position - p, n) > 0f;
        if (flip) n = n * -1f;
        Rigidbody stump = flip ? sideD : sideA, off = flip ? sideA : sideD;      // (a lay on the -n side)
        foreach (var q in limbTears) if (q.Id == id && q.B != null && q.B.Pointer == b.Pointer && q.Zone != null && q.Zone.Pointer == part.Pointer) return;
        var seg = part.SegmentBodyAt(p);
        if (seg == null) seg = part.Body;
        var frame = seg.transform;
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        var side = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        var t = new LimbTear
        {
            B = b, Zone = part, Id = id, Seg = seg, P = frame.InverseTransformPoint(p), N = Unit(frame.InverseTransformDirection(n)), Side = Unit(frame.InverseTransformDirection(side)), Way = n,
            Hard = 1f, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + 3f, Alive = alive, Parted = true, Clean = !ragged && !saw, Neck = neck, Stump = stump, Off = off, Trunk = trunk, Quick = saw || ragged
        };
        PiecesAtCut(t, p, n);
        // (187: both pieces of that very part: its plane in either from the space his skin was made in, however far apart they have got)
        BodyRest rest = null;
        try
        {
            if (OwnPiece(part, stump) && OwnPiece(part, off) && (rest = BodyRest.Of(b)) != null && rest.ToWorld(part.Body, out var mb))
            {
                var back = mb.inverse;
                Vector3 rp = back.MultiplyPoint3x4(p), rn = Unit(back.MultiplyVector(n));
                if (IsFiniteV(rp) && RestPlane(t, rest, rp, rn)) { t.Seg = part.Body; var pt = part.Body.transform; t.P = pt.InverseTransformPoint(p); t.N = Unit(pt.InverseTransformDirection(n)); t.Side = Unit(pt.InverseTransformDirection(side)); }
            }
        }
        catch { }
        if (trunk > 0 && TrunkSection(t, rest ?? BodyRest.Of(b))) { }
        else if (trunk > 0 && Trunk(b, out var tf))
        {
            // (his insides as they lay when cut: round the middle of the part, his right, up, his back; his organs where the game's
            // anatomy has them, in that frame)
            Vector3 mid = trunk == 1 ? tf.Chest : tf.Pelvis, bk = tf.Fwd * -1f;
            var st = stump.transform; var ot = off.transform;
            t.SecO = st.InverseTransformPoint(mid); t.SecR = st.InverseTransformDirection(tf.Right); t.SecU = st.InverseTransformDirection(tf.Up); t.SecB = st.InverseTransformDirection(bk);
            t.OffSecO = ot.InverseTransformPoint(mid); t.OffSecR = ot.InverseTransformDirection(tf.Right); t.OffSecU = ot.InverseTransformDirection(tf.Up); t.OffSecB = ot.InverseTransformDirection(bk);
            Vector4 In(OrganKind k)
            {
                var w = OrganAt(b, k, tf) - mid;
                return new Vector4(Dot(w, tf.Right), Dot(w, tf.Up), Dot(w, bk), 1f);
            }
            try { t.Org = new[] { In(OrganKind.Heart), In(OrganKind.Liver), In(OrganKind.Stomach), In(OrganKind.KidneyL), In(OrganKind.KidneyR) }; }
            catch { t.Org = null; }
        }
        limbTears.Add(t);
        cleanCutsSinceLog++;
        if (trunk > 0) trunkCutsSinceLog++;
        NoteBleeding(p);
        if (Settings.DebugLog.Value && cleanLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {id}'s {(neck ? "neck" : trunk > 0 ? $"{part.name} (his trunk: cut in two there)" : part.name)} {(ragged ? "torn through: torn ends" : "cut through by a blade: cut ends")} of ours on it to come ({(alive ? "alive" : "dead")})");
    }
    // (176) The game has just built that body's cut mesh: a blade's cut right through seen now, not at our next look, and its ends made and shown
    // before the mesh is drawn once. They came some 100 ms after the cut (log), and till then the game's own flat faces stood there (owner: "the cutting
    // gore is delayed", "the base game gore is occasionally visible, mainly with arm injuries and cutting his head off")
    private bool endsBusy;
    private int endsAtOnceSL, endsWaitedSL; private float endsWaitMost;
    private const int EndsWaitMs = 30;
    private readonly Dictionary<IntPtr, (int Id, int N)> headSliceN = new();
    private void EndsOnBuilt(CutBody cb)
    {
        if (endsBusy || limbsBroken || tornBroken || tornMat == null || cb == null) return;
        float now = Time.time;
        try
        {
            endsBusy = true;
            RagdollBody b = null;
            if (GashesOn && BladeInHand())
            {
                b = cb.Body;
                if (b != null && !b.WasCollected && b.Pointer != OwnBody() && partsSeen.TryGetValue(b.Id, out var seen) && seen.Looked) WatchSlices(b, b.Id, seen, false, StrandK, now);
            }
            b ??= cb.Body;
            if (b == null) return;
            // (a head just cut through: its faces looked at in this frame's UpdateHollows, not up to 0.1 s later)
            if (HeadCutThrough(cb))
            {
                int slices = cb.Slices?.Count ?? 0;
                if (!headSliceN.TryGetValue(b.Pointer, out var was) || was.Id != b.Id || was.N != slices) { headSliceN[b.Pointer] = (b.Id, slices); cutHeadsAt = 0f; }
            }
            if (limbTears.Count == 0) return;
            for (int i = limbTears.Count - 1; i >= 0; i--)
            {
                var t = limbTears[i];
                if (!t.Clean || !t.Parted || t.B == null || t.B.Pointer != b.Pointer || t.Work != null) continue;
                StepLimbTear(i, now);
                if (!limbTears.Contains(t)) endsAtOnceSL++;
            }
        }
        catch (Exception e) { if (cleanLogs++ < 60) Plugin.L.LogWarning($"Sanguine: cut ends as the game built its mesh: {e.Message}"); }
        finally { endsBusy = false; }
    }

    private int trunkCutsSinceLog;
    // (160) his head not where his chest is any more; a place up by the end of his chest his neck is at
    private static bool HeadIsOff(RagdollBody b, HitZone hz)
    {
        try { return hz?.Body == null || b.Chest?.Body == null || ((Vector3)hz.Body.worldCenterOfMass - (Vector3)b.Chest.Body.worldCenterOfMass).magnitude > 0.55f; } catch { return false; }
    }
    private static bool NearNeck(RagdollBody b, Vector3 p)
    {
        try { return Trunk(b, out var tf) && Dot(p - tf.Chest, tf.Up) > 0.12f; } catch { return true; }
    }

    // (87) the cut in each of the two pieces' own space, and the one's space in the other's, as they lay when it was made
    private static void PiecesAtCut(LimbTear t, Vector3 p, Vector3 n)
    {
        if (t.Stump == null || t.Off == null) return;
        try
        {
            Transform s = t.Stump.transform, o = t.Off.transform;
            t.SP = s.InverseTransformPoint(p); t.SN = Unit(s.InverseTransformDirection(n));
            t.OP = o.InverseTransformPoint(p); t.ON = Unit(o.InverseTransformDirection(n));
            t.OffToStump = s.worldToLocalMatrix * o.localToWorldMatrix;
            t.Rel = true;
        }
        catch { t.Rel = false; }
    }

    private string CleanStatus()
    {
        int strokes = 0, refused = 0;
        try { strokes = CutBody.NeckStrokes969; refused = CutBody.NeckStrokesRefused969; } catch { }
        string s = $"{HeadFaceStatus()}; cut off by blades {cleanCutsSinceLog} (ends shown in the frame the game drew the cut {endsAtOnceSL}, waited for {endsWaitedSL}, at most {endsWaitMost:0} ms; of them through his trunk {trunkCutsSinceLog} (both ends from his own skin {trunkEndsOursSL}); cut ends made {cleanEndsSinceLog}, of them faces the game didn't make copied from the other side {facesCopiedSinceLog}, made from his skin where the game drew no face {facesOfOursSinceLog}, the game asked to build its cut mesh anew as no face showed {cutMeshNudgesSinceLog}, left to the game {cleanSkippedSinceLog}, our wounds the cut went through taken away {opensCutAwaySinceLog}), " +
                   $"neck harder to cut: bone there cost x{NeckToughK:0.0} {NeckCostsMade}x (hook {NeckHook}; the game's neck strokes {strokes}, refused {refused}), " + JointStatus() + ", " + CoverStatus() + ", " + PallorStatus() + ", " + ThermalStatus();
        cleanCutsSinceLog = cleanEndsSinceLog = cleanSkippedSinceLog = opensCutAwaySinceLog = trunkCutsSinceLog = trunkEndsOursSL = facesCopiedSinceLog = facesOfOursSinceLog = cutMeshNudgesSinceLog = 0;
        NeckCostsMade = 0;
        headFacesSL = headFacesGoneSL = endsAtOnceSL = endsWaitedSL = 0; endsWaitMost = 0f;
        return s;
    }
}
