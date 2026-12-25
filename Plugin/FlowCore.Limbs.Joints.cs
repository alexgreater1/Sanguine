using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (187) Owner, twice after a fix: "He still appears hollow". Two causes, both read from the log and a capture:
///  - He came apart at a JOINT: chest and pelvis a metre from one another with no cut through either (18 parts, 4 cuts, none of them in his trunk). The
///    skin stretched between them was taken out (FlowCore.Apart.cs) and nothing knew there was anything to close: two open shells. Every joint of his is
///    remembered as he stood whole, and where one has come apart without an end of ours there, both sides get torn ends.
///  - The two sides of a cut were told apart by where they lie: flung apart by the train, "the two halves of his trunk aren't found", or his other arm was
///    taken for one of them. A cut is a plane in the space his skin was made in, and every piece has a way back there: now they are told apart there.
/// </summary>
internal sealed partial class FlowCore
{
    // his whole skin's own space (as he was made) -> the world, for any of his parts and pieces
    private sealed class BodyRest
    {
        private Transform[] wt; private Matrix4x4[] wb;
        private Transform[] ct; private Matrix4x4[] cb;
        private Matrix4x4 cutToWhole; private bool cut;
        private CutBody cbo;

        public static BodyRest Of(RagdollBody b)
        {
            var skin = b?.Skin;
            var mesh = skin != null ? skin.sharedMesh : null;
            if (mesh == null) return null;
            var r = new BodyRest();
            if (!Read(skin, mesh, out r.wt, out r.wb)) return null;
            try
            {
                r.cbo = HumanoidCut.Of(b);
                var cs = r.cbo?.CutSmr;
                var cm = cs != null ? cs.sharedMesh : null;
                if (cm != null && Read(cs, cm, out r.ct, out r.cb))
                {
                    var parts = b.Parts;
                    for (int i = 0; parts != null && i < parts.Count && !r.cut; i++)
                    {
                        var rb = parts[i]?.Body;
                        if (rb == null) continue;
                        int c = r.InCut(rb), w = r.InWhole(rb.transform);
                        if (c < 0 || w < 0) continue;
                        r.cutToWhole = r.wb[w].inverse * r.cb[c];
                        r.cut = true;
                    }
                }
            }
            catch { r.cut = false; }
            return r;
        }
        private static bool Read(SkinnedMeshRenderer smr, Mesh m, out Transform[] t, out Matrix4x4[] b)
        {
            t = null; b = null;
            var bones = smr.bones; var binds = m.bindposes;
            if (bones == null || binds == null) return false;
            int n = Math.Min(bones.Length, binds.Length);
            if (n == 0) return false;
            t = new Transform[n]; b = new Matrix4x4[n];
            for (int i = 0; i < n; i++) { t[i] = bones[i]; b[i] = binds[i]; }
            return true;
        }
        private int InWhole(Transform x) { for (int i = 0; i < wt.Length; i++) if (wt[i] != null && wt[i].Pointer == x.Pointer) return i; return -1; }
        private int InCut(Rigidbody rb) { int q = cbo.BoneOf(rb); return q >= 0 && q < ct.Length && ct[q] != null ? q : -1; }
        public bool ToWorld(Rigidbody rb, out Matrix4x4 m)
        {
            m = default;
            if (rb == null || rb.WasCollected) return false;
            int c = cut ? InCut(rb) : -1;
            if (c >= 0) { m = ct[c].localToWorldMatrix * cb[c] * cutToWhole.inverse; return true; }
            int w = InWhole(rb.transform);
            if (w < 0) return false;
            m = wt[w].localToWorldMatrix * wb[w];
            return true;
        }
    }

    private sealed class JointLink
    {
        public HitZone Child, Parent; public string Name;
        public Vector3 At, N;                                // in his skin's own space: the joint's middle, the way from the parent to the child
        public float ApartAt = -1f; public int Kind, Tries; public bool Done;      // Kind: 0 a limb, 1 his waist, 2 his neck
    }
    private sealed class JointBody
    {
        public RagdollBody B; public int Id; public float NextAt; public readonly List<JointLink> L = new();
        // his trunk's frame as he stood whole (his skin's own space): middle of chest / belly, his right, up, his back; his organs round either
        public bool HasTrunk; public Vector3 O1, O2, R, U, Bk; public Vector4[] Org1, Org2;
    }
    private readonly Dictionary<IntPtr, JointBody> jointBodies = new();
    private int jointErrors, jointLogs, jointEndsSL, jointTurn, ownHalvesSL;

    private JointBody JointsOf(RagdollBody b) => b != null && jointBodies.TryGetValue(b.Pointer, out var j) && j.Id == b.Id ? j : null;

    private JointBody NoteJoints(RagdollBody b, int id)
    {
        var rest = BodyRest.Of(b);
        if (rest == null) return null;
        var jb = new JointBody { B = b, Id = id };
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            var j = z?.Joint;
            if (j == null || j.WasCollected || z.Body == null) continue;
            var to = j.connectedBody;
            if (to == null) continue;
            HitZone par = null;
            for (int k = 0; k < parts.Count && par == null; k++) { var q = parts[k]; if (q?.Body != null && q.Pointer != z.Pointer && q.Body.Pointer == to.Pointer) par = q; }
            if (par == null) continue;
            Vector3 a = j.transform.TransformPoint(j.anchor), a2 = to.transform.TransformPoint(j.connectedAnchor);
            if (!IsFiniteV(a) || (a - a2).magnitude > 0.03f) continue;      // (apart already as he is first seen)
            if (!rest.ToWorld(z.Body, out var m)) continue;
            var back = m.inverse;
            Vector3 n = Unit((Vector3)z.Body.worldCenterOfMass - (Vector3)to.worldCenterOfMass);
            BodyRegion rz = z.Region, rp = par.Region;
            bool Tr(BodyRegion r) => r == BodyRegion.Chest || r == BodyRegion.Pelvis;
            int kind = Tr(rz) && Tr(rp) ? 1 : rz == BodyRegion.Head || rp == BodyRegion.Head ? 2 : 0;
            jb.L.Add(new JointLink { Child = z, Parent = par, Name = $"{par.name} and {z.name}", At = back.MultiplyPoint3x4(a), N = Unit(back.MultiplyVector(n)), Kind = kind });
        }
        try
        {
            var pz = PelvisZoneOf(b);
            bool whole = (HumanoidCut.Of(b)?.Slices?.Count ?? 0) == 0;
            if (whole && b.Chest?.Body != null && pz?.Body != null && Trunk(b, out var tf) && rest.ToWorld(b.Chest.Body, out var mc) && rest.ToWorld(pz.Body, out var mp))
            {
                Matrix4x4 bc = mc.inverse, bp = mp.inverse;
                jb.O1 = bc.MultiplyPoint3x4(tf.Chest); jb.O2 = bp.MultiplyPoint3x4(tf.Pelvis);
                jb.R = Unit(bc.MultiplyVector(tf.Right)); jb.U = Unit(bc.MultiplyVector(tf.Up)); jb.Bk = Unit(bc.MultiplyVector(tf.Fwd * -1f));
                Vector4[] Round(Vector3 mid)
                {
                    Vector4 In(OrganKind k) { var w = OrganAt(b, k, tf) - mid; return new Vector4(Dot(w, tf.Right), Dot(w, tf.Up), Dot(w, tf.Fwd * -1f), 1f); }
                    return new[] { In(OrganKind.Heart), In(OrganKind.Liver), In(OrganKind.Stomach), In(OrganKind.KidneyL), In(OrganKind.KidneyR) };
                }
                try { jb.Org1 = Round(tf.Chest); jb.Org2 = Round(tf.Pelvis); } catch { jb.Org1 = jb.Org2 = null; }
                jb.HasTrunk = true;
            }
        }
        catch { jb.HasTrunk = false; }
        return jb;
    }

    // where his insides lie, for a cut or tear through his trunk, however the two halves lie now. false: not known
    private bool TrunkSection(LimbTear t, BodyRest rest)
    {
        var jb = JointsOf(t.B);
        if (jb == null || !jb.HasTrunk || rest == null || t.Stump == null || t.Off == null) return false;
        if (!rest.ToWorld(t.Stump, out var ms) || !rest.ToWorld(t.Off, out var mo)) return false;
        Matrix4x4 s = t.Stump.transform.worldToLocalMatrix * ms, o = t.Off.transform.worldToLocalMatrix * mo;
        Vector3 mid = t.Trunk == 1 ? jb.O1 : jb.O2;
        t.SecO = s.MultiplyPoint3x4(mid); t.SecR = Unit(s.MultiplyVector(jb.R)); t.SecU = Unit(s.MultiplyVector(jb.U)); t.SecB = Unit(s.MultiplyVector(jb.Bk));
        t.OffSecO = o.MultiplyPoint3x4(mid); t.OffSecR = Unit(o.MultiplyVector(jb.R)); t.OffSecU = Unit(o.MultiplyVector(jb.U)); t.OffSecB = Unit(o.MultiplyVector(jb.Bk));
        t.Org = t.Trunk == 1 ? jb.Org1 : jb.Org2;
        return IsFiniteV(t.SecO) && IsFiniteV(t.OffSecO);
    }

    // the cut's plane (at, n in his skin's own space) in either piece's own space, and the one's space in the other's
    private static bool RestPlane(LimbTear t, BodyRest rest, Vector3 at, Vector3 n)
    {
        if (rest == null || t.Stump == null || t.Off == null || !rest.ToWorld(t.Stump, out var ms) || !rest.ToWorld(t.Off, out var mo)) return false;
        Matrix4x4 s = t.Stump.transform.worldToLocalMatrix * ms, o = t.Off.transform.worldToLocalMatrix * mo;
        Vector3 sp = s.MultiplyPoint3x4(at), op = o.MultiplyPoint3x4(at);
        if (!IsFiniteV(sp) || !IsFiniteV(op)) return false;
        t.SP = sp; t.SN = Unit(s.MultiplyVector(n));
        t.OP = op; t.ON = Unit(o.MultiplyVector(n));
        t.OffToStump = s * o.inverse;
        t.Rel = t.SameRest = true;
        return true;
    }

    private static bool OwnPiece(HitZone z, Rigidbody rb)
    {
        if (z == null || rb == null) return false;
        if (z.Body != null && z.Body.Pointer == rb.Pointer) return true;
        int k = 0;
        for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null && q.Body.Pointer == rb.Pointer) return true;
        return false;
    }

    // the part's own two pieces on either side of a cut through it (p, n: in the world, as the part's own body lies now), wherever they have flown to
    private bool OwnHalves(RagdollBody b, HitZone part, Vector3 p, Vector3 n, out Rigidbody a, out Rigidbody d)
    {
        a = d = null;
        try
        {
            if (part?.Body == null || part.Piece == null) return false;
            var rest = BodyRest.Of(b);
            if (rest == null || !rest.ToWorld(part.Body, out var m)) return false;
            var back = m.inverse;
            Vector3 at = back.MultiplyPoint3x4(p), rn = Unit(back.MultiplyVector(n));
            float la = 0.6f, ld = 0.6f;
            Rigidbody aa = null, dd = null;
            void Look(Rigidbody rb, Collider sh)
            {
                if (rb == null || !rest.ToWorld(rb, out var q)) return;
                Vector3 c = q.inverse.MultiplyPoint3x4(LiesAt(rb, sh));
                if (!IsFiniteV(c)) return;
                float s = Dot(c - at, rn), far = (c - at).magnitude;
                if (MathF.Abs(s) < 0.004f) return;
                if (s < 0f) { if (far < la) { la = far; aa = rb; } }
                else if (far < ld) { ld = far; dd = rb; }
            }
            Look(part.Body, part.Shape);
            int k = 0;
            for (var q = part.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body, q.Shape);
            if (aa == null || dd == null || aa.Pointer == dd.Pointer) return false;
            a = aa; d = dd;
            ownHalvesSL++;
            return true;
        }
        catch { return false; }
    }

    // which of a part's pieces holds that end of it (at: his skin's own space), and where that place is now
    private static bool PieceAt(BodyRest rest, HitZone z, Vector3 at, out Rigidbody rb, out Matrix4x4 m)
    {
        Rigidbody best = null; Matrix4x4 bm = default; float least = 0.12f;
        void Look(Rigidbody q, Collider sh)
        {
            if (q == null || !rest.ToWorld(q, out var w)) return;
            Vector3 p = w.MultiplyPoint3x4(at);
            if (!IsFiniteV(p)) return;
            float far;
            try { far = sh != null && !sh.WasCollected && sh.enabled ? ((Vector3)sh.ClosestPoint(p) - p).magnitude : Math.Max((p - (Vector3)q.worldCenterOfMass).magnitude - 0.08f, 0f); }
            catch { far = Math.Max((p - (Vector3)q.worldCenterOfMass).magnitude - 0.08f, 0f); }
            if (far >= least) return;
            least = far; best = q; bm = w;
        }
        Look(z.Body, z.Shape);
        int k = 0;
        for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body, q.Shape);
        rb = best; m = bm;
        return best != null;
    }

    private void WatchJoints(float now)
    {
        if (jointErrors > 3 || bodySkin == null || LimbsK <= 0f || tornBroken || limbsBroken || tornMat == null || bodies.Count == 0) return;
        try
        {
            IntPtr own = OwnBody();
            if (jointBodies.Count > 80) jointBodies.Clear();
            // (one body a frame)
            for (int turn = 0; turn < bodies.Count; turn++)
            {
                var b = bodies[++jointTurn % bodies.Count];
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                int id = b.Id;
                if (!jointBodies.TryGetValue(b.Pointer, out var jb) || jb.Id != id)
                {
                    jb = NoteJoints(b, id);
                    if (jb != null) jointBodies[b.Pointer] = jb;
                    return;
                }
                if (now < jb.NextAt && now > jb.NextAt - 2f) continue;
                jb.NextAt = now + 0.12f;
                LookAtJoints(jb, now);
                return;
            }
        }
        catch (Exception e) { if (jointErrors++ < 3) Plugin.L.LogWarning($"Sanguine: joints that came apart: {(jointErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    private void LookAtJoints(JointBody jb, float now)
    {
        var b = jb.B; int id = jb.Id;
        BodyRest rest = null;
        foreach (var l in jb.L)
        {
            if (l.Done) continue;
            if (l.Child.WasCollected || l.Parent.WasCollected) { l.Done = true; continue; }
            var j = l.Child.Joint;
            Rigidbody to = null; bool alive = false;
            if (j != null && !j.WasCollected && (to = j.connectedBody) != null)
            {
                alive = !(jointsLetGo.Count > 0 && jointsLetGo.Contains(j.Pointer)) || !IsLetGo(j);
                float gap0 = ((Vector3)j.transform.TransformPoint(j.anchor) - (Vector3)to.transform.TransformPoint(j.connectedAnchor)).magnitude;
                if (alive && !(gap0 > 0.13f)) { l.ApartAt = -1f; continue; }
            }
            if (l.Kind == 2 && (HeadOf(id).Off || HeadOf(id).SpineOff)) { l.Done = true; continue; }
            // something is at work there already: its own ends come
            if (limbTears.Exists(q => q.Id == id && (Same(q.Zone, l.Child) || Same(q.Zone, l.Parent))) || limbJobs.Exists(q => q.Id == id) || headJobs.Exists(q => q.Id == id) || spineJobs.Exists(q => q.Id == id) || fallAparts.Exists(q => q.Id == id && q.Stage is 1 or 2) || rips.Exists(q => q.Id == id)) continue;
            rest ??= BodyRest.Of(b);
            if (rest == null) return;
            if (!PieceAt(rest, l.Child, l.At + l.N * 0.02f, out var cp, out var mc) || !PieceAt(rest, l.Parent, l.At - l.N * 0.02f, out var pp, out var mp))
            {
                if (++l.Tries > 12) { l.Done = true; Say($"{l.Name} came apart, but no piece of him holds that end of either"); }
                continue;
            }
            if (cp.Pointer == pp.Pointer || IsAway(cp.transform) || IsAway(pp.transform)) { l.Done = true; continue; }
            Vector3 wc = mc.MultiplyPoint3x4(l.At), wp = mp.MultiplyPoint3x4(l.At);
            float gap = (wc - wp).magnitude;
            if (gap < 0.045f || (alive && (gap < 0.22f || HeldLately(b.Pointer, now, 0.6f)))) { l.ApartAt = -1f; if (!alive) jb.NextAt = Math.Max(jb.NextAt, now + 0.35f); continue; }
            if (l.ApartAt < 0f || now < l.ApartAt) { l.ApartAt = now; continue; }
            if (now - l.ApartAt < (alive ? 0.4f : 0.2f)) continue;
            l.Done = true;
            // an end of ours there already?
            float lim = l.Kind == 1 ? 0.17f : l.Kind == 2 ? 0.13f : 0.09f;
            bool had = false;
            foreach (var r in rims)
            {
                if (r.Body != b.Pointer || r.Wound || r.JawPiece || r.JawGap || r.Dropped || r.Bone == null || r.Bone.WasCollected) continue;
                Vector3 at = r.Bone.TransformPoint(r.At);
                if ((at - wc).magnitude < lim || (at - wp).magnitude < lim) { had = true; break; }
            }
            if (had) continue;
            if (alive) FreeJoint(j);
            // (a hand or a foot off at its joint: it tears through the end of his forearm / shin, bones as there)
            bool small = l.Child.Region == BodyRegion.Hand || l.Child.Region == BodyRegion.Foot;
            var zone = small ? l.Parent : l.Child;
            if (l.Kind == 1) zone = l.Child.Region == BodyRegion.Pelvis ? l.Child : l.Parent.Region == BodyRegion.Pelvis ? l.Parent : l.Child;
            if (l.Kind == 2 && l.Child.Region != BodyRegion.Head) zone = l.Parent;
            bool living = false;
            try { living = !b.Dead; } catch { }
            Vector3 n = Unit(mc.MultiplyVector(l.N)), side = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
            var ct = cp.transform;
            var t = new LimbTear
            {
                B = b, Zone = zone, Id = id, Seg = cp, P = ct.InverseTransformPoint(wc), N = Unit(ct.InverseTransformDirection(n)), Side = Unit(ct.InverseTransformDirection(side)), Way = n,
                Hard = 1f, Seed = 0.05f + 0.9f * Rand(), Born = now - 1f, Until = now + 2f, Alive = living, Parted = true, Nudged = true, Neck = l.Kind == 2, Stump = pp, Off = cp, Trunk = l.Kind == 1 ? 2 : 0, Quick = true, AtJoint = true
            };
            if (!RestPlane(t, rest, l.At, l.N)) { Say($"{l.Name} came apart {gap * 100f:0} cm, but its place in his skin can't be worked out"); continue; }
            if (t.Trunk > 0 && !TrunkSection(t, rest)) t.Trunk = 0;
            if (l.Kind == 1) DropOpensAcross(b, id, wc, n);
            limbTears.Add(t);
            jointEndsSL++;
            Say($"{l.Name} came apart at the joint with no cut ({gap * 100f:0} cm; the game's joint {(alive ? "still there: let go of" : "gone")}): torn ends of ours on both to come");
        }
        void Say(string s) { if (Settings.DebugLog.Value && jointLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {id}: {s}"); }
        static bool Same(HitZone x, HitZone y) => x != null && y != null && x.Pointer == y.Pointer;
    }

    private string JointStatus()
    {
        string s = $"come apart at a joint and closed by ends of ours {jointEndsSL}, sides of a cut told apart in his skin's own space {ownHalvesSL}";
        jointEndsSL = ownHalvesSL = 0;
        return s;
    }
}
