using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (172) The surgeon's stapler (owner's pick: "staple and sew ... also in the wrong place"). A press puts a steel staple across the cut under it: that cut
/// no longer gapes there (OpenWound.Pins, FleshOpen.Pinch), and once there are enough along it it is shut and bleeds no more. On a cut end of his:
/// the loose piece that lies nearest (his own missing one counts as nearer; anybody's will do) is drawn there, set cut face to cut face, sewn on with black
/// thread and a few staples, and held by a joint of ours that gives when it is pulled at hard enough. Any piece fits any end.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Sewing
    {
        public RagdollBody B; public int Id; public TornRim To, From; public Rigidbody Stump, Piece; public HitZone Zone;
        public readonly List<(Rigidbody Rb, Vector3 P, Quaternion R, bool Hits, bool Falls)> Group = new();
        public Vector3 A2; public Quaternion Turn; public float T0; public bool Done, Own; public ConfigurableJoint J; public string What = "";
    }
    private readonly List<GameObject> staples = new();
    private readonly List<Sewing> sewn = new();
    private Mesh stapleMesh, threadMesh;
    private Material stSteel, stThread;
    private bool stPress;
    private int stPlacedSL, stShutSL, stSewnSL, stOffSL, stapErrors;
    private const float SewSeconds = 0.8f;
    private const int StaplesMost = 260;

    // ---------------------------------------------------------------- the staple and the stitch: a bent wire (x: across the cut, y: out of him)
    private static Mesh Wire(V3[] path, float r, string name)
    {
        const int S = 6;
        int n = path.Length;
        var p = new Il2CppStructArray<UnityEngine.Vector3>(n * S); var nr = new Il2CppStructArray<UnityEngine.Vector3>(n * S); var uv = new Il2CppStructArray<UnityEngine.Vector2>(n * S);
        var t = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var d = Unit(path[Math.Min(i + 1, n - 1)] - path[Math.Max(i - 1, 0)]);
            var a = new Vector3(0f, 0f, 1f); var b = Unit(Cross(d, a));
            for (int s = 0; s < S; s++)
            {
                float w = s * 6.2831853f / S;
                var o = a * MathF.Cos(w) + b * MathF.Sin(w);
                p[i * S + s] = path[i] + o * r; nr[i * S + s] = o; uv[i * S + s] = new UnityEngine.Vector2(s / (float)S * 0.02f, i * 0.004f);
                if (i + 1 == n) continue;
                int q = i * S + s, q1 = i * S + (s + 1) % S;
                t.Add(q); t.Add(q1); t.Add(q + S); t.Add(q1); t.Add(q1 + S); t.Add(q + S);
            }
        }
        // (whichever way round they came out: outwards)
        {
            Vector3 a = p[t[0]], b = p[t[1]], c = p[t[2]], m = nr[t[0]];
            if (Dot(Cross(b - a, c - a), m) < 0f) for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
        }
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = p; mesh.normals = nr; mesh.uv = uv;
        var ti = new Il2CppStructArray<int>(t.Count);
        for (int i = 0; i < t.Count; i++) ti[i] = t[i];
        mesh.triangles = ti;
        mesh.RecalculateBounds();
        return mesh;
    }
    private bool StapleThings()
    {
        if (stapleMesh == null) stapleMesh = Wire(new[] { new V3(-0.0052f, -0.0040f, 0f), new V3(-0.0057f, 0.0012f, 0f), new V3(-0.0050f, 0.0025f, 0f), new V3(0f, 0.0028f, 0f), new V3(0.0050f, 0.0025f, 0f), new V3(0.0057f, 0.0012f, 0f), new V3(0.0052f, -0.0040f, 0f) }, 0.00062f, "Sanguine staple");
        if (threadMesh == null) threadMesh = Wire(new[] { new V3(-0.0092f, -0.0030f, 0f), new V3(-0.0087f, 0.0010f, 0f), new V3(-0.0055f, 0.0025f, 0f), new V3(0f, 0.0030f, 0f), new V3(0.0055f, 0.0025f, 0f), new V3(0.0087f, 0.0010f, 0f), new V3(0.0092f, -0.0030f, 0f) }, 0.00085f, "Sanguine stitch");
        if (stSteel == null || stSteel.WasCollected)
        {
            // (what the stapler itself is made of)
            stSteel = stThread = null;
            var mats = HasSub(7) ? HpRend(sgSubs[7])?.sharedMaterials : null;
            for (int i = 0; mats != null && i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                string n = (m.name ?? "").ToLowerInvariant();
                if (n.Contains("brush")) stSteel = m;
                if (n.Contains("black") || (stThread == null && n.Contains("rubber"))) stThread = m;
            }
            if (mats != null && mats.Length > 0) { stSteel ??= mats[0]; stThread ??= mats[mats.Length - 1]; }
            // (drawn after the wet skin along a cut, which stands a few mm off him, and a hair nearer to the eye: under it they were gone)
            Material Over(Material m) { if (m == null) return null; var c = new Material(m) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2504 }; c.SetFloat("_OffF", -1f); c.SetFloat("_OffU", -40000f); return c; }
            stSteel = Over(stSteel); stThread = Over(stThread);
        }
        return stSteel != null;
    }
    // one of them put into him: p on his skin, n out of him, across: over the cut
    private void PutStaple(Transform on, Vector3 p, Vector3 n, Vector3 across, bool thread, float size = 1f)
    {
        if (on == null || !StapleThings() || !IsFiniteV(p)) return;
        across = Unit(across - n * Dot(across, n));
        var fw = Cross(across, n);
        if (fw.sqrMagnitude < 0.5f) return;
        while (staples.Count >= StaplesMost) { if (staples[0] != null) Object.Destroy(staples[0]); staples.RemoveAt(0); }
        var go = new GameObject(thread ? "Sanguine stitch" : "Sanguine staple") { layer = on.gameObject.layer };
        go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(fw, n));
        go.transform.localScale = Vector3.one * size;
        go.transform.SetParent(on, true);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        mf.sharedMesh = thread ? threadMesh : stapleMesh;
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = thread && stThread != null ? stThread : stSteel;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        staples.Add(go);
        stPlacedSL++;
    }
    private void DropStaples()
    {
        foreach (var g in staples) if (g != null) try { Object.Destroy(g); } catch { }
        staples.Clear(); sewn.Clear();
        try { if (stSteel != null && !stSteel.WasCollected) Object.Destroy(stSteel); if (stThread != null && !stThread.WasCollected) Object.Destroy(stThread); } catch { }
        stSteel = stThread = null;
    }

    // ---------------------------------------------------------------- a press of the stapler on his skin there. What came of it
    private string StapleAt(RagdollBody b, HitZone z, Rigidbody rb, Vector3 p, float now, bool auto = false)
    {
        var t = HumanoidTissue.Of(b);
        if (t == null || !SkinHit(t, z, p, SgDown, 0.10f, 0.10f, out var rest, out var nr)) return "";
        int chain = HumanoidTissue.ChainOf(z);
        // the cut nearest to there
        OpenWound o = null; Vector3 at = rest, along = default;
        float most = auto ? 0.012f : 0.026f;
        void Line(OpenWound q, Vector3 a, Vector3 c)
        {
            var d = c - a; float l2 = d.sqrMagnitude;
            if (l2 < 1e-8f) return;
            var e = a + d * Math.Clamp(Dot(rest - a, d) / l2, 0f, 1f);
            float m = (e - rest).magnitude;
            if (m < most) { most = m; o = q; at = e; along = d; }
        }
        foreach (var q in opens)
        {
            if (!q.Gash || q.Id != b.Id || q.Body != b.Pointer || q.Chain != chain || q.Into != null) continue;
            foreach (var c in q.Cuts) Line(q, c.A, c.B);
            foreach (var s in q.Strokes) for (int i = 0; i + 1 < s.P.Count; i++) Line(q, s.P[i], s.P[i + 1]);
        }
        HazSound(HazardSound.StapleShot, p, 0.42f, 13f, 0.95f + 0.1f * Rand());
        sgBites = now;
        Vector3 w = HumanoidTissue.FromRest60(z, at), nw = (Vector3)HumanoidTissue.FromRest60(z, at + Unit(nr) * 0.02f) - w;
        if (!IsFiniteV(w) || nw.sqrMagnitude < 1e-8f) return "";
        nw = Unit(nw);
        if (o == null)
        {
            // no cut there. It goes in all the same
            PutStaple(rb.transform, w, nw, BladeWay(), false);
            HeadBlood(w, nw, 0.3f, 1, now);
            var hole = BleedsAt(b, p, 0.03f, true);
            if (hole != null && hole.Wound)
            {
                // (round a hole: enough of them all round and it does stop)
                hole.SearK += 0.13f;
                if (hole.SearK >= 1f) { CloseRim(hole, hole.Char, now); CloseGame(b, z, rb, now); stShutSL++; return "It does not look good, but it holds"; }
                return Rand() < 0.4f ? "That is a big hole for a small staple" : "";
            }
            return Rand() < 0.25f ? "There was nothing to close there" : Rand() < 0.2f ? "Decorative" : "";
        }
        Vector3 lw = (Vector3)HumanoidTissue.FromRest60(z, at + Unit(along) * 0.01f) - w;
        PutStaple(rb.transform, w + nw * 0.0004f, nw, Cross(nw, Unit(lw)), false);
        HeadBlood(w, nw, 0.4f, 2, now);
        bool near = false;
        foreach (var q in o.Pins) if ((q - at).magnitude < 0.004f) near = true;
        if (!near) o.Pins.Add(at);
        o.Hold = true; o.Looks = 0; o.Score = Math.Max(o.Score, 1f);
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.07f));
        if (now - o.SearedAt < 900f && o.LastAt < o.SearedAt + 0.05f) return "";
        // enough of them all along?
        float len = 0f;
        foreach (var c in o.Cuts) len += (c.B - c.A).magnitude;
        foreach (var s in o.Strokes) len += s.Long();
        if (o.Pins.Count * 0.026f < len - 0.012f) return "";
        o.SearedAt = now;
        if (o.Rim != null) CloseRim(o.Rim, o.Rim.Char, now);
        CloseGame(b, z, rb, now);
        stShutSL++;
        return Rand() < 0.5f ? "Shut" : "Good as new. Nearly";
    }

    // by hand: one press, one staple; on a cut end of his, a piece sewn on
    private void WorkStaple(ref float wantY, ref float rate, bool on, HitZone z, Rigidbody rb, float now)
    {
        wantY = mhTop; rate = 0.35f;
        if (stPress) { wantY = mhTop + 0.03f; return; }
        if (mhY > mhTop + 0.004f) return;
        stPress = true;
        mhLock = true;
        var p = new Vector3(mhP.x, mhTop, mhP.z);
        if (!on || z == null || rb == null) { HazSound(HazardSound.StapleShot, p, 0.35f, 12f, 1.1f); SgNote(tbMan == null ? "" : "Missed him", 1.2f); return; }
        try
        {
            var end = EndNear(p);
            string said = end != null ? SewOn(end, null, now) : StapleAt(tbMan, z, rb, p, now);
            if (said.Length > 0) SgNote(said, 2.2f);
        }
        catch (Exception e) { if (stapErrors++ < 3) Plugin.L.LogWarning($"Sanguine: the stapler: {(stapErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    // ================================================================ sewing
    private static bool CutEndOf(TornRim r) => !r.Wound && !r.Burn && !r.Crush && !r.JawPiece && !r.BoneOut && r.Trunk == 0 && r.Bone != null && !r.Bone.WasCollected && r.Of != null && !r.Of.WasCollected;
    private bool LooseEnd(TornRim r)
    {
        var chest = r.Of.Chest?.Body;
        var root = RootOf(r.Of, RimBody(r)?.transform);
        return chest != null && root != IntPtr.Zero && root != RootOf(r.Of, chest.transform);
    }
    // the part or piece of him that end is on
    private Rigidbody RimBody(TornRim r)
    {
        var parts = PartsOwn(r.Of);
        var t = r.Bone;
        for (int i = 0; i < 4 && t != null; i++, t = t.parent) foreach (var (_, rb, _, _) in parts) if (rb.transform.Pointer == t.Pointer) return rb;
        return null;
    }
    private bool SewnAlready(TornRim r) { foreach (var s in sewn) if (s.To == r || s.From == r) return true; return false; }
    // a cut end that is still on him, there
    private TornRim EndNear(Vector3 p)
    {
        TornRim best = null; float most = 0.075f;
        foreach (var r in rims)
        {
            if (!CutEndOf(r) || r.Id != tbId || r.Body != tbMan.Pointer || IsAway(r.Bone) || SewnAlready(r) || LooseEnd(r)) continue;
            Vector3 q = r.Bone.TransformPoint(r.At);
            q.y = p.y;
            float d = Math.Max(0f, (q - p).magnitude - EndWide(r) * 0.8f);
            if (d < most) { most = d; best = r; }
        }
        return best;
    }
    // what could be sewn on there: the piece that lies nearest (null: chosen for it)
    private TornRim PieceFor(TornRim to, bool wrong)
    {
        Vector3 at = to.Bone.TransformPoint(to.At);
        TornRim best = null; float most = 9f;
        var some = new List<TornRim>();
        foreach (var r in rims)
        {
            if (r == to || !CutEndOf(r) || IsAway(r.Bone) || SewnAlready(r) || !LooseEnd(r)) continue;
            // (the other end of something sewn on already)
            var body = RimBody(r);
            if (body == null || sewn.Exists(s => s.Group.Exists(g => g.Rb != null && g.Rb.Pointer == body.Pointer))) continue;
            float d = ((Vector3)r.Bone.TransformPoint(r.At) - at).magnitude;
            if (d > 7f) continue;
            bool his = r.Body == to.Body && r.Id == to.Id && (r.Zone == null ? to.Zone == null : to.Zone != null && r.Zone.Pointer == to.Zone.Pointer);
            if (!his) some.Add(r);
            d -= his ? 1.0f : 0f;
            if (d < most) { most = d; best = r; }
        }
        return wrong && some.Count > 0 ? some[rng.Next(some.Count)] : best;
    }
    private string SewOn(TornRim to, TornRim from, float now)
    {
        from ??= PieceFor(to, false);
        if (from == null) return "Nothing lying about to sew on there";
        var stump = RimBody(to); var piece = RimBody(from);
        if (stump == null || piece == null) return "That end can't be reached";
        var s = new Sewing { B = to.Of, Id = to.Id, To = to, From = from, Stump = stump, Piece = piece, Zone = from.Zone, T0 = now, Own = from.Body == to.Body && from.Id == to.Id };
        bool his = s.Own && (from.Zone == null ? to.Zone == null : to.Zone != null && from.Zone.Pointer == to.Zone.Pointer);
        var root = RootOf(from.Of, piece.transform);
        foreach (var (_, rb, _, _) in PartsOwn(from.Of).ToArray())
        {
            if (RootOf(from.Of, rb.transform) != root || IsAway(rb.transform)) continue;
            foreach (var h in new List<Strapped>(tbHeld)) if (!h.Off && h.Rb != null && h.Rb.Pointer == rb.Pointer) Unstrap(h);
            s.Group.Add((rb, rb.position, rb.rotation, rb.detectCollisions, rb.useGravity));
        }
        if (s.Group.Count == 0 || s.Group.Count > 14) return "That is too much of somebody to sew on";
        s.A2 = from.Bone.TransformPoint(from.At);
        Vector3 n2 = Unit((Vector3)from.Bone.TransformDirection(from.Out)), n1 = Unit((Vector3)to.Bone.TransformDirection(to.Out)) * -1f;
        // (his own: turned as it was before it came off, if that fits; else the shortest way round)
        var turn = Quaternion.identity;
        if (his)
        {
            var q = stump.rotation * Quaternion.Inverse(piece.rotation);
            if (UnityEngine.Vector3.Angle(q * (UnityEngine.Vector3)n2, n1) < 40f) turn = q;
        }
        s.Turn = Quaternion.FromToRotation(turn * (UnityEngine.Vector3)n2, n1) * turn;
        string part = from.Zone != null && !from.Zone.WasCollected ? from.Zone.name.ToLower() : "head", where = to.Zone != null && !to.Zone.WasCollected ? to.Zone.name.ToLower() : "neck";
        s.What = $"{(s.Own ? "his own" : $"body {from.Id}'s")} {part} on his {where}{(his ? "" : " (not where it came from)")}";
        foreach (var g in s.Group) { g.Rb.detectCollisions = false; g.Rb.useGravity = false; }
        sewn.Add(s);
        GoreSound(GoreMix.Kind.Squish, s.A2, 0.4f, 1.1f);
        if (his) return Rand() < 0.5f ? "There it is" : "Back where it belongs";
        return part == "head" ? "Two heads are better than one" : where == "neck" ? "That is not a head" : !s.Own ? "It is a donation" : Rand() < 0.5f ? "Close enough" : "I am sure that goes there";
    }

    private void StepSewing(float dt, float now)
    {
        for (int i = sewn.Count - 1; i >= 0; i--)
        {
            var s = sewn[i];
            bool gone = s.B == null || s.B.WasCollected || s.B.Id != s.Id || s.Stump == null || s.Stump.WasCollected || s.Piece == null || s.Piece.WasCollected || s.To.Bone == null || s.To.Bone.WasCollected || IsAway(s.Stump.transform) || IsAway(s.Piece.transform);
            if (gone)
            {
                foreach (var g in s.Group) try { if (g.Rb != null && !g.Rb.WasCollected && !IsAway(g.Rb.transform)) { g.Rb.detectCollisions = g.Hits; g.Rb.useGravity = g.Falls; } } catch { }
                if (s.J != null && !s.J.WasCollected) try { Object.Destroy(s.J); } catch { }
                sewn.RemoveAt(i);
                continue;
            }
            if (s.Done)
            {
                if (s.J != null && !s.J.WasCollected) continue;
                // pulled off again
                sewn.RemoveAt(i);
                stOffSL++;
                Vector3 w = s.To.Bone.TransformPoint(s.To.At);
                GoreSound(GoreMix.Kind.Pull, w, 0.7f, 1f);
                HeadBlood(w, SgUp, 0.8f, 14, now);
                s.To.Seared = s.From.Seared = false; s.To.SearK = s.From.SearK = 0f;
                SgNote("It has come off again", 2f);
                HpSay($"what was sewn on body {s.Id} came off again: {s.What}");
                continue;
            }
            float k = Math.Clamp((now - s.T0) / SewSeconds, 0f, 1f), e = k * k * (3f - 2f * k);
            Vector3 a1 = (Vector3)s.To.Bone.TransformPoint(s.To.At) - Unit((Vector3)s.To.Bone.TransformDirection(s.To.Out)) * 0.003f;
            var mid = Vector3.Lerp(s.A2, a1, e) + SgUp * (0.16f * MathF.Sin(3.1415927f * e) * Math.Min(1f, (a1 - s.A2).magnitude * 2f));
            var q = Quaternion.Slerp(Quaternion.identity, s.Turn, e);
            foreach (var g in s.Group)
            {
                if (g.Rb == null || g.Rb.WasCollected) continue;
                g.Rb.transform.SetPositionAndRotation(mid + (Vector3)(q * (UnityEngine.Vector3)(g.P - s.A2)), q * g.R);
                g.Rb.linearVelocity = s.Stump.linearVelocity; g.Rb.angularVelocity = UnityEngine.Vector3.zero;
            }
            if (k >= 1f) Joined(s, a1, now);
        }
    }
    // there: held, and sewn round
    private void Joined(Sewing s, Vector3 a1, float now)
    {
        s.Done = true;
        try
        {
            // (it lies in what is beside the end now: they let one another through)
            var his = new List<Collider>(); foreach (var (_, rb, sh, _) in PartsOwn(s.B)) if (((Vector3)rb.worldCenterOfMass - a1).magnitude < 0.45f && !s.Group.Exists(g => g.Rb.Pointer == rb.Pointer)) his.Add(sh);
            foreach (var (_, rb, sh, _) in PartsOwn(s.From.Of).ToArray()) if (s.Group.Exists(g => g.Rb.Pointer == rb.Pointer) && ((Vector3)rb.worldCenterOfMass - a1).magnitude < 0.45f) foreach (var c in his) if (c != null && c.Pointer != sh.Pointer) Physics.IgnoreCollision(sh, c, true);
        }
        catch { }
        foreach (var g in s.Group) { if (g.Rb == null || g.Rb.WasCollected) continue; g.Rb.detectCollisions = true; g.Rb.useGravity = true; g.Rb.WakeUp(); }
        var j = new ConfigurableJoint(s.Piece.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.enableCollision = false;
        j.autoConfigureConnectedAnchor = true;
        j.anchor = s.Piece.transform.InverseTransformPoint(a1);
        j.connectedBody = s.Stump;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
        j.breakForce = 1700f; j.breakTorque = 330f;
        s.Piece.solverIterations = Math.Max(s.Piece.solverIterations, 12);
        s.J = j;
        if (s.Own) heldSlices.Add(new HeldSlice { Slice = s.Piece, To = s.Stump, Joint = j, Id = s.Id, Body = s.B.Pointer });
        CloseRim(s.To, s.To.Char, now); CloseRim(s.From, s.From.Char, now);
        // ---- the thread, all round where they meet
        var o = Unit((Vector3)s.To.Bone.TransformDirection(s.To.Out));
        var x = Unit(Cross(o, MathF.Abs(o.y) > 0.8f ? new Vector3(1f, 0f, 0f) : SgUp)); var y = Cross(o, x);
        const int N = 16;
        var r1 = Outline(s.To, a1, o, x, y, N); var r2 = Outline(s.From, a1, o, x, y, N);
        for (int i = 0; i < N; i++)
        {
            float a = i * 6.2831853f / N, r = Math.Max(r1[i], r2[i]);
            var d = x * MathF.Cos(a) + y * MathF.Sin(a);
            var side = Cross(o, d);
            // (from the wider of the two down to the other)
            float lean = Math.Clamp((r2[i] - r1[i]) / 0.016f, -0.8f, 0.8f);
            var over = Unit(o + d * lean + side * ((i & 1) == 0 ? 0.42f : -0.42f));
            var n = Unit(d - over * Dot(d, over));
            PutStaple(s.Stump.transform, a1 + d * ((r1[i] + r2[i]) * 0.5f + 0.0008f), n, over, i % 5 != 2, i % 5 != 2 ? 1.25f : 1.4f);
        }
        HazSound(HazardSound.StapleShot, a1, 0.5f, 13f, 0.9f);
        GoreSound(GoreMix.Kind.Squish, a1, 0.35f, 1.3f);
        HeadBlood(a1, SgUp, 0.8f, 6, now);
        stSewnSL++;
        HpSay($"sewn onto body {s.Id}: {s.What} ({s.Group.Count} part{(s.Group.Count == 1 ? "" : "s")} of it, {r1[0] * 200f:0.0} cm thick on {r2[0] * 200f:0.0})");
    }
    // how far his skin stands off the middle of that end, all round (off our own cut end's shape)
    private static float[] Outline(TornRim r, Vector3 at, Vector3 o, Vector3 x, Vector3 y, int n)
    {
        var to = new float[n];
        float wide = EndWide(r);
        var pose = new Pose3(r.Bone.localToWorldMatrix);
        var P = r.Part?.P; var uv = r.Part?.Uv;
        if (P != null)
            for (int i = 0; i < P.Count; i++)
            {
                if (uv[i].x > 0.5f) continue;
                Vector3 d = (Vector3)pose.Point(P[i]) - at;
                float up = Dot(d, o);
                if (MathF.Abs(up) > 0.011f) continue;
                float a = Dot(d, x), b = Dot(d, y), l = MathF.Sqrt(a * a + b * b);
                if (l > wide * 2f || l < wide * 0.4f) continue;
                int k = (int)(MathF.Atan2(b, a) / 6.2831853f * n + n + 0.5f) % n;
                to[k] = Math.Max(to[k], l);
            }
        for (int i = 0; i < n; i++) if (to[i] <= 0f) { float p = to[(i + n - 1) % n], q = to[(i + 1) % n]; to[i] = p > 0f && q > 0f ? (p + q) * 0.5f : Math.Max(p, q) > 0f ? Math.Max(p, q) : wide; }
        return to;
    }

    // ================================================================ on the screen
    private IEnumerator<bool> OpStaple(Strapped s)
    {
        if (!HasSub(7)) yield break;
        var at = new List<(Vector3 P, HitZone Z)>();
        foreach (var o in opens)
        {
            if (!o.Gash || o.Id != tbId || o.Body != tbMan.Pointer || o.Into != null || o.Zone == null || o.Zone.WasCollected) continue;
            void Along(IList<Vector3> l)
            {
                float left = 0.011f;
                for (int i = 0; i + 1 < l.Count; i++)
                {
                    var d = l[i + 1] - l[i]; float len = d.magnitude;
                    while (left < len)
                    {
                        var rest = l[i] + d * (left / len);
                        left += 0.020f;
                        bool has = false;
                        foreach (var q in o.Pins) if ((q - rest).magnitude < 0.010f) has = true;
                        Vector3 w = HumanoidTissue.FromRest60(o.Zone, rest);
                        if (!has && IsFiniteV(w) && w.y > tbTop - 0.05f && (w - tbMid).magnitude < 1.3f && at.Count < 22) at.Add((w, o.Zone));
                    }
                    left -= len;
                }
            }
            foreach (var c in o.Cuts) Along(new[] { c.A, c.B });
            foreach (var q in o.Strokes) Along(q.P);
        }
        bool none = at.Count == 0;
        if (none)
        {
            SgNote("No cuts. It will staple something anyway", 2.6f);
            var side = Unit(Cross(tbX, SgUp));
            for (int i = 0; i < 5; i++) at.Add(((Vector3)s.Rb.worldCenterOfMass + tbX * 0.06f + side * ((i - 2) * 0.022f), s.Z));
        }
        sgSub = 7;
        bool first = true;
        int n = 0;
        while (at.Count > 0)
        {
            // the nearest next
            int best = 0; float most = 99f;
            for (int i = 0; i < at.Count; i++) { float d = (new Vector3(at[i].P.x, 0f, at[i].P.z) - new Vector3(sgW.x, 0f, sgW.z)).magnitude; if (d < most) { most = d; best = i; } }
            var (p, z0) = at[best];
            at.RemoveAt(best);
            if (!HisTop(p.x, p.z, out var z, out var rb, out _, out float top, out _) || z == null || rb == null) continue;
            if (!none && MathF.Abs(top - p.y) > 0.05f) continue;      // (under another part of him)
            if (first || most > 0.30f) { var go = Reach(new Vector3(p.x, top + 0.04f, p.z), 2, 0f, 0.8f); while (go.MoveNext()) yield return true; first = false; }
            sgSpeed = 0.55f;
            sgTo = new Vector3(p.x, Math.Max(top, sgW.y - SgLen[2] - 0.02f) + 0.018f + SgLen[2], p.z);
            while (!There) yield return true;
            sgTo = new Vector3(p.x, top + SgLen[2], p.z);
            while (!There) yield return true;
            string said = "";
            try { said = StapleAt(tbMan, z, rb, new Vector3(p.x, top, p.z), Time.time, !none); } catch (Exception e) { if (stapErrors++ < 3) Plugin.L.LogWarning($"Sanguine: the stapler: {e.Message}"); }
            if (said.Length > 0 && !none) SgNote(said, 1.8f);
            n++;
            sgTo = new Vector3(p.x, top + 0.022f + SgLen[2], p.z);
            while (!There) yield return true;
        }
        HpSay($"body {tbId} stapled: {n} staples{(none ? " (nothing to close)" : "")}");
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }
    private IEnumerator<bool> OpSew(Strapped s)
    {
        if (!HasSub(7)) yield break;
        TornRim to = null, from = null; int ends = 0;
        foreach (var r in rims)
        {
            if (!CutEndOf(r) || r.Id != tbId || r.Body != tbMan.Pointer || IsAway(r.Bone) || SewnAlready(r) || LooseEnd(r)) continue;
            ends++;
            var p = PieceFor(r, Rand() < 0.35f);
            if (p != null && (to == null || Rand() < 0.5f)) { to = r; from = p; }
        }
        if (to == null) { SgNote(ends == 0 ? "Nothing has come off him. Yet" : "Nothing lying about to sew on", 2.6f); yield break; }
        Vector3 at = to.Bone.TransformPoint(to.At);
        sgSub = 7;
        var go = Reach(new Vector3(at.x, at.y + 0.12f, at.z), 2, 0f);
        while (go.MoveNext()) yield return true;
        string said = "";
        try { said = rims.Contains(to) && rims.Contains(from) ? SewOn(to, from, Time.time) : ""; } catch (Exception e) { if (stapErrors++ < 3) Plugin.L.LogWarning($"Sanguine: sewing: {e.Message}"); }
        if (said.Length > 0) SgNote(said, 2.6f);
        float t0 = Time.time;
        while (Time.time - t0 < SewSeconds + 0.1f) yield return true;
        // a few taps round it
        for (int i = 0; i < 4; i++)
        {
            var q = at + new Vector3(i % 2 == 0 ? 0.03f : -0.03f, 0f, i < 2 ? 0.03f : -0.03f);
            sgSpeed = 0.5f;
            sgTo = new Vector3(q.x, at.y + 0.055f + SgLen[2], q.z);
            while (!There) yield return true;
            HazSound(HazardSound.StapleShot, q, 0.4f, 13f, 0.95f + 0.1f * Rand());
            sgTo = new Vector3(q.x, at.y + 0.10f + SgLen[2], q.z);
            while (!There) yield return true;
        }
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }

    private string StapleStatus()
    {
        int on = 0; foreach (var q in sewn) if (q.Done) on++;
        string s = $"stapler: staples and stitches {stPlacedSL} (now {staples.Count}), wounds shut with it {stShutSL}; sewn on {stSewnSL} (now {on}, came off again {stOffSL}){(stapErrors > 0 ? $", FAILED {stapErrors}x" : "")}";
        stPlacedSL = stShutSL = stSewnSL = stOffSL = 0;
        return s;
    }
}
