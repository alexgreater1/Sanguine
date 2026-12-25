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
/// (88b) What the game draws on a cut where an end of ours stands is taken away there (owner, him cut in half: "the top half seems
/// to just be layered over it instead of replacing, so you can see the game's gore through it"):
///  - its flat face: the CutFace parts of its cut mesh lying on that cut, and what stands on them there (walls, slivers);
///  - (89b) its second copy of the cut: CutSkin.Lips938 builds a mesh of its own out of the cut faces (`CutBody.LipsMesh938`, two of
///    them swapped in turn) that `CutBody.ExtrasSmr938` draws with the faces' own materials, its blood film over them (`FilmOver938`)
///    and the body's inside (`InsideOf970`): that copy lay over ours (owner: "the gore is still visible through both");
///  - (89b) at once: the game builds its cut mesh anew many times a second while a cut settles (log: 15896 triangles taken out in 5 s
///    on one body), and each new one showed for a frame. A postfix on CutSkin.Draw (which builds both meshes) takes them out before
///    they are ever drawn; every frame the meshes drawn are looked at again (in case one was swapped in some other way);
///  - the skin flaps it hangs at its cuts (cut mesh points on bones named 'Flap hang') near that cut;
///  - its bone and vessel stubs standing out of the face (BoneEnds1040.drawn / drawnV): not drawn while they are near the cut;
///  - his trunk cut in two: his insides and its torn skin, as for a hole of ours (cutOpen, FlowCore.Open.Inside.cs).
/// When the end of ours goes, the game is asked to build its cut mesh anew (SkinStale) and the stubs are drawn again.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class EndCover
    {
        public RagdollBody B; public IntPtr Body; public int Id; public TornRim Rim;
        public Vector3 P, N; public float R;                 // the game's face in its cut mesh's rest space; how far out of its middle it reaches
        public bool Face;                                    // the game made a face there (not one copied from the other side)
        public bool Took;                                    // something of the game's was taken out for it
        public SlotCut Cut;                                  // (89b) a cut part way through: all of the game's walls near its plane, kept for ours (FlowCore.Limbs.Part.cs)
        public bool Paired;                                  // (97) the other side of its cut has an end of ours too
        public float Made = Time.time;                       // (98: when: a lip left beside a newer one is logged only once both have been there a moment)
        public Matrix4x4 Bind; public bool HasBind;          // (110) its cut mesh's rest space -> Rim.Bone's own space, as the end was made
        public EndCover Partner;                             // (110) the end of ours on the other side of the same cut
        public bool Apart; public float LookAt;              // (110) the two pieces seen apart (from then on it is known which of its bones go with which end)
    }
    private readonly List<IntPtr> headBonesOf = new();
    private readonly HashSet<IntPtr> neckBonesOf = new();
    private int neckFacesTaken, neckFacesTakenWas;
    private readonly HashSet<IntPtr> headStripNow = new(), copySaid = new(), flapSaid = new(), collarSaid = new(), filmSaid = new();
    private int collarTakenSinceLog, collarSideBones;
    private readonly List<Vector3> headAt = new();
    private int copyHeadTakenSinceLog, headFlapsTaken, headFlapsTakenWas;

    // the bones his head's torn rims of ours stand on (not wounds, the jaw or limb ends)
    private void HeadRimBones(IntPtr body, List<IntPtr> into)
    {
        into.Clear();
        foreach (var r in rims)
        {
            if (r.Body != body || r.Zone != null || r.Wound || r.JawPiece || r.JawGap || r.Dropped || r.Bone == null) continue;
            try { if (!r.Bone.WasCollected && !into.Contains(r.Bone.Pointer)) into.Add(r.Bone.Pointer); } catch { }
        }
        // (151) and those of a head a blade cut flat, emptied by us (FlowCore.Organs.Hollows.cs): the game's flat lips stood round the hole there
        // too (capture 20261222-162234, the table saw; owner: "shows the shapes again")
        foreach (var pc in partCuts)
            if (pc.HeadFace && pc.Body == body && pc.KeptBone != null) try { if (!pc.KeptBone.WasCollected && !into.Contains(pc.KeptBone.Pointer)) into.Add(pc.KeptBone.Pointer); } catch { }
        foreach (var h in cutHeads.Values)
            if (h.Body == body) foreach (var q in h.Holes) try { if (q.Bone != null && !q.Bone.WasCollected && !into.Contains(q.Bone.Pointer)) into.Add(q.Bone.Pointer); } catch { }
    }
    private bool EmptiedCut(RagdollBody b) { foreach (var h in cutHeads.Values) if (h.Body == b.Pointer && h.Holes.Count > 0) return true; return false; }

    // (97) bodies with head rims of ours, each frame: their copies looked at as for ends of ours; one whose rims went gets the game's back
    private void UpdateHeadCopies()
    {
        headStripNow.Clear();
        foreach (var r in rims)
        {
            if (r.Zone != null || r.Wound || r.JawPiece || r.JawGap || r.Dropped || r.Bone == null) continue;
            if (!headStripNow.Add(r.Body)) continue;
            var b = r.Of;
            if (b == null || b.WasCollected || b.Pointer != r.Body) continue;
            bool covered = false;
            foreach (var c in covers) if (c.Body == r.Body) { covered = true; break; }
            if (covered) continue;                           // (UpdateCovers looks at it)
            try { var cb = HumanoidCut.Of(b); if (cb != null && StripUnder(b, cb, false)) frameStripsSinceLog++; } catch (Exception e) { CoverFailed(e); }
        }
        // (151: heads cut flat by a blade and emptied, without a torn rim of ours)
        if (cutHeads.Count > 0)
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || headStripNow.Contains(b.Pointer) || !EmptiedCut(b)) continue;
                headStripNow.Add(b.Pointer);
                bool covered = false;
                foreach (var c in covers) if (c.Body == b.Pointer) { covered = true; break; }
                if (covered) continue;
                try { var cb = HumanoidCut.Of(b); if (cb != null && StripUnder(b, cb, false)) frameStripsSinceLog++; } catch (Exception e) { CoverFailed(e); }
            }
        // (rims gone from a head: the game builds its copy anew, whole)
        foreach (var kv in lastHeadOf)
            if (!headStripNow.Contains(kv.Key))
                try { var b = kv.Value; if (b != null && !b.WasCollected && b.Pointer == kv.Key) { var cb = HumanoidCut.Of(b); if (cb != null) cb.SkinStale = true; } } catch { }
        lastHeadOf.Clear();
        foreach (var r in rims)
            if (r.Zone == null && !r.Wound && !r.JawPiece && !r.JawGap && !r.Dropped && r.Of != null && !lastHeadOf.ContainsKey(r.Body))
                lastHeadOf[r.Body] = r.Of;
        if (cutHeads.Count > 0) foreach (var b in bodies) if (b != null && !b.WasCollected && !lastHeadOf.ContainsKey(b.Pointer) && EmptiedCut(b)) lastHeadOf[b.Pointer] = b;
    }
    private readonly Dictionary<IntPtr, RagdollBody> lastHeadOf = new();
    private readonly Dictionary<IntPtr, long> headSigOf = new();
    private readonly List<EndCover> covers = new();
    private readonly Dictionary<IntPtr, long> stripped = new();           // mesh: what it was once we had taken out what lies under ours
    internal readonly Dictionary<IntPtr, RagdollBody> cutOpen = new();   // bodies whose trunk is cut through with ends of ours
    private readonly Dictionary<IntPtr, BoneEnds1040> stubsOf = new();
    private readonly List<GameObject> stubsOff = new();
    private readonly HashSet<IntPtr> stubsOffSet = new(), coverBodies = new(), coverSaid = new();
    private readonly List<GameObject> stubsKeep = new();
    private readonly List<EndCover> coversOf = new();
    private float stubsListAt;
    private int coverErrors, coverLogs, facesTakenSinceLog, flapsTakenSinceLog, copyTakenSinceLog, stubsHiddenMost, coversGivenBackSinceLog,
                drawnStripsSinceLog, frameStripsSinceLog;
    // (managed copies of the game's mesh arrays, read in one go)
    private V3[] hideV = new V3[0], hideN = new V3[0];
    private int[] hideT = new int[0];
    private BoneW[] hideW = new BoneW[0];
    private struct BoneW { public float W0, W1, W2, W3; public int I0, I1, I2, I3; }   // = UnityEngine.BoneWeight

    private EndCover AddCover(LimbTear t, TornRim r, Vector3 p, Vector3 n, float reach, bool face, Matrix4x4 bind)
    {
        if (r == null || t.B == null) return null;
        var c = new EndCover { B = t.B, Body = t.B.Pointer, Id = t.Id, Rim = r, P = p, N = Unit(n), R = reach, Face = face, Bind = bind, HasBind = true };
        covers.Add(c);
        try { var cb = HumanoidCut.Of(t.B); if (cb != null) { OrientCover(c, t); StripUnder(t.B, cb, false, true); } } catch (Exception e) { CoverFailed(e); }
        return c;
    }

    // (125) an end's N must point out of its own piece: everything past it is what goes. The end on what came off pointed INTO its piece
    // (capture 20261220-201044: the shin's skin 8-15 cm "past" it), so the skin of that piece by the cut was taken (a window into the leg
    // behind our end) and the sleeve standing out past our end was kept: owner, "it seems like its two disconnected parts there". Told
    // from where the piece's mass lies (it and everything jointed to it): behind its face
    private void OrientCover(EndCover c, LimbTear t)
    {
        var bone = c.Rim?.Bone;
        if (bone == null || bone.WasCollected || t.B == null || t.B.WasCollected) return;
        var b = t.B;
        IntPtr root = IntPtr.Zero;
        var up = bone;
        Transform own = null;
        for (int i = 0; i < 4 && up != null && root == IntPtr.Zero; i++, up = up.parent) { root = RootOf(b, up); if (root != IntPtr.Zero) own = up; }
        if (root == IntPtr.Zero) return;
        // (140) both sides of the cut still hanging together when it is made (his head popped off at the neck: the game lets it go a moment
        // later): all of him lay "past" the head's end, it was turned round, and his head's own skin was taken off under it (capture
        // 20261221-183825: his brain in a shell of black spikes). Then only the piece the end is on counts
        bool joined = false;
        try { joined = t.Stump != null && t.Off != null && RootOf(b, t.Stump.transform) != IntPtr.Zero && RootOf(b, t.Stump.transform) == RootOf(b, t.Off.transform); } catch { }
        if (joined) root = IntPtr.Zero;
        Vector3 sum = default; float mass = 0f;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            Add(z.Body);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Add(q.Body);
        }
        if (mass <= 1e-4f) return;
        var e = new Pose3(bone.localToWorldMatrix * c.Bind);
        Vector3 wp = e.Point(c.P), wn = Unit(e.Way(c.N));
        float past = Dot(sum / mass - wp, wn);
        if (past < 0.01f) return;
        c.N = c.N * -1f;
        coversTurnedSinceLog++;
        if (Settings.DebugLog.Value && coverLogs < 40) { coverLogs++; Plugin.L.LogInfo($"Sanguine: body {t.Id}: our end on '{bone.name}' faced into its own piece (its mass {past * 100f:0.0} cm past it, {mass:0.0} kg): turned round"); }

        void Add(Rigidbody rb)
        {
            if (rb == null) return;
            try
            {
                if (rb.WasCollected) return;
                if (root == IntPtr.Zero ? rb.transform.Pointer != own.Pointer : RootOf(b, rb.transform) != root) return;
                float m = rb.mass;
                if (!(m > 0f)) return;
                sum += (Vector3)rb.worldCenterOfMass * m; mass += m;
            }
            catch { }
        }
    }
    // (110) the pieces on either side of a cut with ends of ours: once they have moved apart (> 3 cm where the cut was), looked at again,
    // now that it shows which of the game's bones go with which end (StripMesh: WithEnd). Every 0.15 s for 8 s after the end was made
    private void WatchApart(float now)
    {
        foreach (var c in covers)
        {
            if (c.Apart || c.Partner == null || c.Cut != null || !c.HasBind || !c.Partner.HasBind || now < c.LookAt || now - c.Made > 8f) continue;
            c.LookAt = now + 0.15f;
            try
            {
                var a = c.Rim?.Bone; var o = c.Partner.Rim?.Bone;
                if (a == null || o == null || a.WasCollected || o.WasCollected) continue;
                Pose3 E = new(a.localToWorldMatrix * c.Bind), F = new(o.localToWorldMatrix * c.Partner.Bind);
                float gap = 0f;
                foreach (var q in TestPoints(c)) gap = Math.Max(gap, (E.Point(q) - F.Point(q)).magnitude);
                if (gap < 0.03f) continue;
                c.Apart = c.Partner.Apart = true;
                apartSinceLog++;
                var cb = HumanoidCut.Of(c.B);
                if (cb != null) StripUnder(c.B, cb, false, true);
            }
            catch (Exception e) { CoverFailed(e); }
        }
    }
    private static Vector3[] TestPoints(EndCover c)
    {
        var s = Unit(MathF.Abs(c.N.y) < 0.9f ? Cross(c.N, new Vector3(0f, 1f, 0f)) : Cross(c.N, new Vector3(1f, 0f, 0f)));
        return new[] { c.P, c.P - c.N * 0.06f, c.P + s * Math.Max(c.R, 0.03f) };
    }
    private int apartSinceLog, movedTakenSinceLog, stretchTakenSinceLog;
    private Vector3[] worldAt = new Vector3[0];
    private int[] worldSeen = new int[0];
    private int worldPass;
    private bool[] skinOk = new bool[0];
    private readonly HashSet<IntPtr> movedSaid = new(), breakSaid = new();
    private int breakTakenSinceLog;

    private void CoverFailed(Exception e)
    {
        if (coverErrors++ < 3) Plugin.L.LogWarning($"Sanguine: the game's gore under our cut ends: {(coverErrors == 1 ? e.ToString() : e.Message)}");
    }

    // (89b) the game has just built a body's cut mesh (and its copy) anew: what lies under ours out before it is drawn (GameHooks.CutDrawPostfix)
    internal static void OnCutDrawn(CutBody cb)
    {
        var s = self;
        if (s == null || cb == null || s.coverErrors > 3) return;
        s.PartCutsOnBuilt(cb);
        s.EndsOnBuilt(cb);
        if (s.covers.Count == 0 && s.lastHeadOf.Count == 0) return;
        try
        {
            var b = cb.Body;
            if (b == null) return;
            IntPtr bp = b.Pointer;
            bool any = s.lastHeadOf.ContainsKey(bp);
            foreach (var c in s.covers) if (c.Body == bp) { any = true; break; }
            if (!any) return;
            if (s.StripUnder(b, cb, true)) s.drawnStripsSinceLog++;
        }
        catch (Exception e) { s.CoverFailed(e); }
    }

    // every frame (from UpdateLimbs)
    private void UpdateCovers(float now)
    {
        if (coverErrors > 3) return;
        if (rims.Count > 0 || lastHeadOf.Count > 0 || cutHeads.Count > 0)
            try { UpdateHeadCopies(); } catch (Exception e) { CoverFailed(e); }
        bool headRims = false;
        foreach (var r in rims) if (HeadRimStubs(r)) { headRims = true; break; }
        if (covers.Count == 0 && stubsOff.Count == 0 && cutOpen.Count == 0 && !headRims && wholeSaved.Count == 0) return;
        try
        {
            // ends of ours that went: the game's own back
            for (int i = covers.Count - 1; i >= 0; i--)
            {
                var c = covers[i];
                bool gone = c.B == null || c.B.WasCollected || c.B.Pointer != c.Body;
                if (!gone && (c.Cut != null ? partCuts.Contains(c.Cut) : rims.Contains(c.Rim))) continue;
                covers.RemoveAt(i);
                if (gone || !c.Took) continue;
                try { var cb = HumanoidCut.Of(c.B); if (cb != null) cb.SkinStale = true; coversGivenBackSinceLog++; } catch { }
            }
            GiveBackWholes();
            cutOpen.Clear();
            foreach (var c in covers) if ((c.Cut != null ? c.Cut.Rim : c.Rim) is { Trunk: > 0 }) cutOpen[c.Body] = c.B;
            // the meshes it draws now (a swap or a rewrite we didn't see built): again if they changed
            coverBodies.Clear();
            foreach (var c in covers)
            {
                if (!coverBodies.Add(c.Body)) continue;
                var cb = HumanoidCut.Of(c.B);
                if (cb != null && StripUnder(c.B, cb, false)) frameStripsSinceLog++;
            }
            HideStubs(now);
            WatchApart(now);
        }
        catch (Exception e) { CoverFailed(e); }
    }

    private static long MeshSig(Mesh mesh)
    {
        int subs = mesh.subMeshCount;
        long s = mesh.Pointer.ToInt64() * 31 + mesh.vertexCount * 7919L + subs;
        for (int k = 0; k < subs; k++) s = s * 33 + mesh.GetIndexCount(k);
        return s;
    }

    // whether that is the cut mesh the game draws now (its twin has the same faces)
    private bool OfMain(Mesh mesh) => filmMain != null && filmMain.Pointer == mesh.Pointer;

    // both of the game's meshes of a body's cuts: what lies under ends of ours taken out of them; true when anything was.
    // force: looked at again though the game hasn't built them anew (a new end of ours)
    private bool StripUnder(RagdollBody b, CutBody cb, bool justBuilt, bool force = false)
    {
        long from = TookFrom();
        bool took = StripUnderNow(b, cb, justBuilt, force);
        Took(took ? "the game's gore taken from under ours" : "its meshes looked at", from);
        return took;
    }
    private bool StripUnderNow(RagdollBody b, CutBody cb, bool justBuilt, bool force)
    {
        coversOf.Clear();
        foreach (var c in covers)
        {
            if (c.Body != b.Pointer) continue;
            if (c.Cut == null) { if (c.Rim != null) coversOf.Add(c); continue; }
            // (a cut part way through that has just gone right through: its faces are for the clean ends now)
            var pc = c.Cut;
            if (pc.HeadFace) { coversOf.Add(c); continue; }      // (176)
            if (!pc.Through) try { if (pc.S == null || pc.S.WasCollected || pc.S.Split || pc.S.Detached) MarkThrough(pc, Time.time); } catch { MarkThrough(pc, Time.time); }
            // (92: kept a moment past that, till the clean ends are there: sawing showed the game's faces between, owner)
            if (!pc.Through || InThroughGrace(pc, Time.time)) coversOf.Add(c);
        }
        // (97) his head's torn rims of ours (split, blown, burst): the game's copy of the cut faces on those bones goes too (owner: "the
        // shapes are also still visible in split / cracked open heads": its flat lips round the cut stood between our rims)
        HeadRimBones(b.Pointer, headBonesOf);
        if (coversOf.Count == 0 && headBonesOf.Count == 0) return false;
        long hs = 17;
        foreach (var p in headBonesOf) hs = hs * 31 + p.ToInt64();
        hs = hs * 31 + goneParts.Count;                      // (98: a part put away: its lips go too)
        foreach (var r in rims) if (r.NeckEnd && r.Body == b.Pointer) hs = hs * 31 + 7;      // (105: a torn neck: its bone's faces go)
        foreach (var r in rims) if (r.Body == b.Pointer && r.Breaks != null && r.Zone == null) hs = hs * 31 + r.Breaks.Count * 131 + (long)(r.Born * 10f);   // (110: broken farther)
        if (!headSigOf.TryGetValue(b.Pointer, out long hw) || hw != hs) { headSigOf[b.Pointer] = hs; force = true; }
        // (both ends of one cut ours: the copy's faces of either side may go under either)
        foreach (var c in coversOf)
        {
            c.Paired = false;
            if (c.Cut != null) continue;
            foreach (var o in coversOf)
                if (o != c && o.Cut == null && Dot(o.N, c.N) < -0.8f && (o.P - c.P).magnitude < 0.06f) { c.Paired = true; break; }
        }
        bool took = false;
        var smr = cb.CutSmr;
        var main = smr != null ? smr.sharedMesh : null;
        filmMain = main; filmMainBy = smr; filmMainSig = 0;
        // (100: and with only his head's rims: its flaps of skin at his head's cut, below)
        if (main != null && (coversOf.Count > 0 || headBonesOf.Count > 0)) took |= StripMesh(b, main, smr, false, justBuilt, force);
        var ex = cb.ExtrasSmr938;
        var copy = ex != null ? ex.sharedMesh : null;
        if (copy != null && (main == null || copy.Pointer != main.Pointer)) took |= StripMesh(b, copy, ex, true, justBuilt, force);
        // (106) the game's other meshes of the same cuts: each of its two has a twin it swaps in (`CutMeshB983K`, `LipsMeshB983K`: its
        // "caps"), and `InsideSmr936` draws his inside along them. None of them was ever looked at: the flat pink and grey sleeves and fans
        // round our heads' rims and limb ends (captures 20261218-185352 / -185619) though the log had the copy fully taken (owner: "the shapes
        // are back on the arms, legs, and certain head gore models")
        stripSeen.Clear();
        if (main != null) stripSeen.Add(main.Pointer);
        if (copy != null) stripSeen.Add(copy.Pointer);
        void Also(Mesh m, SkinnedMeshRenderer by, bool asCopy)
        {
            if (m == null || by == null || !stripSeen.Add(m.Pointer)) return;
            if (asCopy || coversOf.Count > 0 || headBonesOf.Count > 0) { int was = copyTakenSinceLog + facesTakenSinceLog + flapsTakenSinceLog; if (StripMesh(b, m, by, asCopy, justBuilt, force)) { took = true; twinsLookedAt++; } twinTakenSinceLog += copyTakenSinceLog + facesTakenSinceLog + flapsTakenSinceLog - was; }
        }
        try { Also(cb.CutMesh, smr, false); } catch { }
        try { Also(cb.CutMeshB983K, smr, false); } catch { }
        try { Also(cb.LipsMesh938, ex, true); } catch { }
        try { Also(cb.LipsMeshB983K, ex, true); } catch { }
        try { var ins = cb.InsideSmr936; if (ins != null) Also(ins.sharedMesh, ins, true); } catch { }
        // (124) his whole skin ('Connected humanoid surface'): on the bone of a piece cut off, part of it stood past our end as a flat plate off a
        // leg shot off (capture 20261220-185502: 27 of its triangles on 'Left thigh past the cut', up to 8 cm past our end; owner, "a sort of part
        // that hangs off the leg where its shot off"). Only our cut ends' rules for it (its skin past the cut, as it lies and as drawn), only a mesh
        // of his own; what it was is kept, and given back when our ends go
        if (coversOf.Exists(c => c.Cut == null && c.Rim != null))
            try
            {
                var ws = b.Skin;
                var wm = ws != null ? ws.sharedMesh : null;
                if (wm != null && stripSeen.Add(wm.Pointer) && WholeIsHis(b, wm))
                {
                    if (!(stripped.TryGetValue(wm.Pointer, out var wsig) && wsig == MeshSig(wm))) SaveWhole(b, wm);
                    if (StripMesh(b, wm, ws, false, justBuilt, force, true)) took = true;
                }
            }
            catch (Exception e) { CoverFailed(e); }
        return took;
    }

    // (124) his whole skin as the game had it before we took from it, per mesh
    private sealed class WholeSave { public RagdollBody B; public IntPtr Body; public Mesh M; public int[][] Tris; }
    private readonly Dictionary<IntPtr, WholeSave> wholeSaved = new();
    private readonly Dictionary<IntPtr, bool> wholeHis = new();
    private int wholeTakenSinceLog, wholeGivenBackSinceLog, coversTurnedSinceLog, wholeTurned;

    private bool WholeIsHis(RagdollBody b, Mesh m)
    {
        if (wholeHis.TryGetValue(m.Pointer, out bool his)) return his;
        his = true;
        foreach (var o in bodies)
        {
            if (o == null || o.Pointer == b.Pointer) continue;
            try { var s = o.Skin; var om = s != null ? s.sharedMesh : null; if (om != null && om.Pointer == m.Pointer) { his = false; break; } } catch { }
        }
        if (wholeHis.Count > 256) wholeHis.Clear();
        wholeHis[m.Pointer] = his;
        if (!his && Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s whole skin mesh '{m.name}' is shared with another body: left alone");
        return his;
    }

    private void SaveWhole(RagdollBody b, Mesh m)
    {
        int subs = m.subMeshCount;
        var tris = new int[subs][];
        for (int s = 0; s < subs; s++)
        {
            var tri = m.GetTriangles(s);
            int nt = tri != null ? tri.Length : 0;
            var a = new int[0];
            if (nt > 0) ReadOut(tri, ref a, nt);
            if (a.Length != nt) Array.Resize(ref a, nt);
            tris[s] = a;
        }
        wholeSaved[m.Pointer] = new WholeSave { B = b, Body = b.Pointer, M = m, Tris = tris };
    }

    // ends of ours gone from a body: his whole skin back as it was (unless the game has made it anew since)
    private void GiveBackWholes()
    {
        if (wholeSaved.Count == 0) return;
        List<IntPtr> done = null;
        foreach (var kv in wholeSaved)
        {
            var w = kv.Value;
            bool still = false;
            foreach (var c in covers) if (c.Body == w.Body && c.Cut == null) { still = true; break; }
            if (still || (inPieces.TryGetValue(w.Body, out var ap) && ap.Whole)) continue;      // (152: or he is still in pieces)
            (done ??= new()).Add(kv.Key);
            try
            {
                if (w.B == null || w.B.WasCollected || w.B.Pointer != w.Body || w.M == null || w.M.WasCollected) continue;
                if (!(stripped.TryGetValue(kv.Key, out var sig) && sig == MeshSig(w.M))) continue;      // (the game's newer one stands)
                for (int s = 0; s < w.Tris.Length && s < w.M.subMeshCount; s++) w.M.SetTriangles((Il2CppStructArray<int>)w.Tris[s], s);
                stripped.Remove(kv.Key);
                wholeGivenBackSinceLog++;
                ApartAgain(w.B);
            }
            catch (Exception e) { CoverFailed(e); }
        }
        if (done != null) foreach (var k in done) wholeSaved.Remove(k);
    }
    private readonly HashSet<IntPtr> stripSeen = new();
    private int twinsLookedAt, twinTakenSinceLog;

    // (108) the copy's first part (BloodSkinDeform) is the game's blood on the skin of the parts it cut, the same triangles as its cut
    // mesh's skin. Taking it with the rest (97/98) left his skin there bare: a straight line where the blood on him stopped, a bare strip,
    // then ours (capture 20261218-205215; owner, "the cutoff is still there"). Over skin the cut mesh still draws, it stays now
    private Mesh filmMain;
    private SkinnedMeshRenderer filmMainBy;
    private long filmMainSig;
    private readonly HashSet<long> filmSkin = new();
    private Vector3[] filmV = new Vector3[0];
    private int[] filmT = new int[0];
    private int filmKeptSinceLog;
    private bool filmBroken;
    private static long FilmKey(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
    private bool FilmSkinReady()
    {
        if (filmBroken || filmMain == null || filmMainBy == null) return false;
        try
        {
            long sig = MeshSig(filmMain);
            if (sig == filmMainSig && filmSkin.Count > 0) return true;
            filmMainSig = sig;
            filmSkin.Clear(); filmTri.Clear();
            var mats = filmMainBy.sharedMaterials;
            int nm = mats != null ? mats.Length : 0, subs = filmMain.subMeshCount, nv = filmMain.vertexCount;
            if (nv <= 0) return false;
            ReadOut(filmMain.vertices, ref filmV, nv);
            for (int s = 0; s < subs && s < nm; s++)
            {
                var sh = mats[s] != null ? mats[s].shader : null;
                string name = sh != null ? sh.name : "";
                if (name.IndexOf("SkinDeform", StringComparison.OrdinalIgnoreCase) < 0 || name.IndexOf("Blood", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Inside", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var tri = filmMain.GetTriangles(s);
                int nt = tri != null ? tri.Length : 0;
                if (nt < 3) continue;
                ReadOut(tri, ref filmT, nt);
                for (int i = 0; i + 2 < nt; i += 3)
                {
                    int a = filmT[i], b = filmT[i + 1], c = filmT[i + 2];
                    if ((uint)a >= (uint)nv || (uint)b >= (uint)nv || (uint)c >= (uint)nv) continue;
                    Vector3 pa = filmV[a], pb = filmV[b], pc = filmV[c], m = (pa + pb + pc) / 3f;
                    filmSkin.Add(Key(pa)); filmSkin.Add(Key(pb)); filmSkin.Add(Key(pc));
                    filmTri.Add(Key(m));
                }
            }
            return filmSkin.Count > 0;
            static long Key(Vector3 p) => FilmKey((int)MathF.Round(p.x * 1000f), (int)MathF.Round(p.y * 1000f), (int)MathF.Round(p.z * 1000f));
        }
        catch (Exception e) { filmBroken = true; Plugin.L.LogWarning($"Sanguine: the game's blood on his cut skin can't be kept (taken with the rest): {e.Message}"); return false; }
    }
    private bool OnFilmSkin(Vector3 p) => Near(filmSkin, p);
    // (109) and the triangle itself is one the cut mesh still draws (by its middle): film over the game's skin collar that was taken past an
    // end of ours (its corners on the ring are shared with skin that stays) drew a see-through pink collar with spikes (capture 20261218-232017)
    private readonly HashSet<long> filmTri = new();
    private bool OnFilmTri(Vector3 m) => Near(filmTri, m);
    private static bool Near(HashSet<long> set, Vector3 p)
    {
        int x = (int)MathF.Round(p.x * 1000f), y = (int)MathF.Round(p.y * 1000f), z = (int)MathF.Round(p.z * 1000f);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    if (set.Contains(FilmKey(x + dx, y + dy, z + dz))) return true;
        return false;
    }

    private static unsafe void ReadOut<T, U>(Il2CppStructArray<U> src, ref T[] dst, int n) where T : unmanaged where U : unmanaged
    {
        if (dst.Length < n) dst = new T[Math.Max(n, dst.Length * 2)];
        if (n <= 0) return;
        if (rawArrays == 0) RawArraysOk(new Il2CppStructArray<UnityEngine.Vector3>(2));
        if (rawArrays > 0 && sizeof(T) == sizeof(U))
        {
            long bytes = (long)n * sizeof(T);
            fixed (T* d = dst) Buffer.MemoryCopy((byte*)src.Pointer + IntPtr.Size * 4, d, bytes, bytes);
        }
        else for (int i = 0; i < n; i++) { U v = src[i]; dst[i] = System.Runtime.CompilerServices.Unsafe.As<U, T>(ref v); }
    }

    // (176) a whole array of the game's copied out in one go: read one by one, each value is some native calls, and a cut head's faces were
    // read that way each time the game built its mesh (owner: "very laggy if you cut off his head")
    private static Vector3[] ReadV3(Il2CppStructArray<UnityEngine.Vector3> a) { if (a == null) return null; var d = new Vector3[0]; ReadOut(a, ref d, a.Length); return d; }
    private static Vector2[] ReadV2(Il2CppStructArray<UnityEngine.Vector2> a) { if (a == null) return null; var d = new Vector2[0]; ReadOut(a, ref d, a.Length); return d; }
    private static BoneW[] ReadBoneW(Il2CppStructArray<BoneWeight> a) { if (a == null) return null; var d = new BoneW[0]; ReadOut(a, ref d, a.Length); return d; }
    private static int[] ReadTris(Mesh m, int s) { var a = m.GetTriangles(s); if (a == null) return new int[0]; var d = new int[0]; ReadOut(a, ref d, a.Length); return d; }

    // (176) what takes long within one frame, by name: total, longest and how often since the last status line (DebugLog)
    private static readonly Dictionary<string, (double Sum, double Most, int N)> tookBuf = new();
    private static long TookFrom() => System.Diagnostics.Stopwatch.GetTimestamp();
    private static void Took(string what, long from)
    {
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        tookBuf.TryGetValue(what, out var t);
        tookBuf[what] = (t.Sum + ms, Math.Max(t.Most, ms), t.N + 1);
    }
    private static string TookStatus()
    {
        var l = new List<(string W, double Sum, double Most, int N)>();
        foreach (var kv in tookBuf) if (kv.Value.Most >= 0.4 || kv.Value.Sum >= 4.0) l.Add((kv.Key, kv.Value.Sum, kv.Value.Most, kv.Value.N));
        tookBuf.Clear();
        if (l.Count == 0) return "";
        l.Sort((a, b) => b.Sum.CompareTo(a.Sum));
        var sb = new System.Text.StringBuilder("; gore work: ");
        for (int i = 0; i < l.Count && i < 9; i++) sb.Append($"{(i > 0 ? ", " : "")}{l[i].W} {l[i].Sum:0.0} ms in {l[i].N}x (longest {l[i].Most:0.0})");
        return sb.ToString();
    }

    // one of the game's meshes: its cut faces (and, in its copy, whatever it draws) lying under an end of ours taken out
    // (176) the bones of one of the game's meshes, once a frame and mesh (six loops below each asked for them anew: a wrapper a bone every time),
    // null where the bone is gone; and whether a bone is a flap's, by its name, asked once
    private readonly Dictionary<IntPtr, (int Look, Transform[] B)> bonesNow = new();
    private int stripLook;                                   // (one more with each look at a mesh)
    private readonly Dictionary<IntPtr, bool> flapBone = new();
    private Transform[] BonesOf(SkinnedMeshRenderer by)
    {
        if (bonesNow.TryGetValue(by.Pointer, out var was) && was.Look == stripLook) return was.B;
        if (bonesNow.Count > 40) bonesNow.Clear();
        var bones = by.bones;
        var l = new Transform[bones != null ? bones.Length : 0];
        for (int i = 0; i < l.Length; i++) { var t = bones[i]; l[i] = t == null ? null : t; }
        bonesNow[by.Pointer] = (stripLook, l);
        return l;
    }
    private bool IsFlap(Transform t)
    {
        if (flapBone.TryGetValue(t.Pointer, out bool is1)) return is1;
        if (flapBone.Count > 4000) flapBone.Clear();
        return flapBone[t.Pointer] = t.name.StartsWith("Flap", StringComparison.OrdinalIgnoreCase);
    }
    private bool StripMesh(RagdollBody b, Mesh mesh, SkinnedMeshRenderer by, bool isCopy, bool justBuilt, bool force, bool whole = false)
    {
        long sig = MeshSig(mesh);
        bool rebuilt = !(stripped.TryGetValue(mesh.Pointer, out var was) && was == sig);
        if (!rebuilt && !force) return false;
        stripLook++;
        int nv = mesh.vertexCount, subs = mesh.subMeshCount;
        // (cuts part way through: what they take is kept, for their walls of ours)
        bool keep = false;
        if (!isCopy)
            foreach (var c in coversOf)
                if (c.Cut != null && c.Cut.HeadFace && !OfMain(mesh)) keep = true;
                else if (c.Cut != null) { keep = true; c.Cut.GotP.Clear(); c.Cut.GotN.Clear(); c.Cut.GotI.Clear(); c.Cut.GotBone.Clear(); }
        var mats = by != null ? by.sharedMaterials : null;
        int nm = mats != null ? mats.Length : 0;
        // which parts are the game's cut faces (its copy: all of them, its film and the inside too)
        var isFace = new bool[subs];
        bool anyFace = false, flapsToo = !isCopy && !whole;
        string[] names = new string[subs];
        for (int s = 0; s < subs; s++)
        {
            var sh = s < nm && mats[s] != null ? mats[s].shader : null;
            names[s] = sh != null ? sh.name : "?";
            isFace[s] = !whole && (isCopy || names[s].IndexOf("CutFace", StringComparison.OrdinalIgnoreCase) >= 0);
            anyFace |= isFace[s];
        }
        // (its skin flaps: points on bones named 'Flap ...')
        bool[] flap = null;
        if (flapsToo && by != null)
        {
            var bones = BonesOf(by);
            int nb = bones.Length;
            for (int i = 0; i < nb; i++)
            {
                var t = bones[i];
                if (t == null || !IsFlap(t)) continue;
                (flap ??= new bool[nb])[i] = true;
            }
        }
        // (97) in its copy: what lies on the bones of his head's torn rims of ours
        // (98: also on a bone put away (shrunk inside him: its skin there was drawn as a crumpled sheet of lips), and a triangle goes
        // when any corner of it is on one: those with a corner on his neck stayed, owner: "the geometry bug appears on any part where he is
        // separated by the mod ... if his head cracks open it occurs")
        bool[] onHead = null, gone = null;
        if (isCopy && by != null && (headBonesOf.Count > 0 || goneParts.Count > 0))
        {
            var bones = BonesOf(by);
            int nb = bones.Length;
            for (int i = 0; i < nb; i++)
            {
                var t = bones[i];
                if (t == null) continue;
                bool away = false;
                if (goneParts.Count > 0) try { var ls = t.lossyScale; away = MathF.Abs(ls.x) < 0.1f && MathF.Abs(ls.y) < 0.1f && MathF.Abs(ls.z) < 0.1f; } catch { }
                if (away) (gone ??= new bool[nb])[i] = true;
                if (!away && !headBonesOf.Contains(t.Pointer)) continue;
                (onHead ??= new bool[nb])[i] = true;
            }
        }
        // (108) the game's blood on skin its cut mesh still draws: kept (in its copy only; its film part)
        bool[] isFilm = null;
        if (isCopy)
            for (int s = 0; s < subs; s++)
                if (names[s].IndexOf("BloodSkinDeform", StringComparison.OrdinalIgnoreCase) >= 0) (isFilm ??= new bool[subs])[s] = true;
        if (isFilm != null && !FilmSkinReady()) isFilm = null;
        int filmKept = 0;
        // (105) his head shot off down to his jaw (a torn neck of ours, TornRim.NeckEnd): every one of the game's cut faces on that bone goes from its
        // cut mesh too. Earlier bursts had left faces of their own lower than the neck's cut (one 10 cm under the brain's middle), drawn as flat pale
        // plates round our neck: owner, "if you fully destroy his head, some of the base gore is visible"
        bool[] onNeck = null;
        if (!isCopy && !whole && by != null)
        {
            neckBonesOf.Clear();
            foreach (var r in rims) if (r.NeckEnd && r.Body == b.Pointer && !r.Dropped && r.Bone != null) try { if (!r.Bone.WasCollected) neckBonesOf.Add(r.Bone.Pointer); } catch { }
            if (neckBonesOf.Count > 0)
            {
                var bones = BonesOf(by);
                int nb = bones.Length;
                for (int i = 0; i < nb; i++) { var t = bones[i]; if (t != null && neckBonesOf.Contains(t.Pointer)) (onNeck ??= new bool[nb])[i] = true; }
            }
        }
        // (100) the skin flaps it hangs at the cuts of a head with torn rims of ours (owner: "the flat shapes typically occur with split
        // into two heads, mainly sledgehammer damage"): split in two, nothing of his head is put away, and its flaps (low strips of skin
        // with the cut face along their edge, on bones named 'Flap ...') stood out of the split between our rims. Those under one of his
        // head's rim bones, or within 16 cm of one, go; in its copy too
        bool[] headFlap = null;
        if (by != null && !whole && headBonesOf.Count > 0)
        {
            var bones = BonesOf(by);
            int nb = bones.Length;
            headAt.Clear();
            for (int i = 0; i < nb; i++) { var t = bones[i]; if (t != null && headBonesOf.Contains(t.Pointer)) headAt.Add((Vector3)t.position); }
            for (int i = 0; i < nb && headAt.Count > 0; i++)
            {
                var t = bones[i];
                if (t == null || !IsFlap(t)) continue;
                bool mine = false;
                var up = t.parent;
                for (int k = 0; k < 6 && up != null && !mine; k++, up = up.parent) mine = headBonesOf.Contains(up.Pointer);
                if (!mine) { Vector3 at = (Vector3)t.position; foreach (var h in headAt) if ((at - h).magnitude < 0.16f) { mine = true; break; } }
                if (mine) (headFlap ??= new bool[nb])[i] = true;
            }
        }
        // (107) its own skin at the cut, standing on past an end of ours on that end's bone: a faceted collar of skin round a neck's stump and
        // half of one on the head that came off (captures 20261218-194622 / -195858 / -194750: its faces all taken, 96 skin triangles left)
        int[] collarBone = null;
        if (!isCopy && by != null)
        {
            var bones = BonesOf(by);
            int nb = bones.Length;
            bool any = false;
            var cbn = new int[coversOf.Count];
            for (int ci = 0; ci < coversOf.Count; ci++)
            {
                cbn[ci] = -1;
                var c = coversOf[ci];
                if (c.Cut != null || c.Rim == null || c.Rim.Bone == null) continue;
                IntPtr want = IntPtr.Zero;
                try { if (!c.Rim.Bone.WasCollected) want = c.Rim.Bone.Pointer; } catch { }
                if (want == IntPtr.Zero) continue;
                for (int k = 0; k < nb; k++)
                {
                    var t = bones[k];
                    if (t == null || t.Pointer != want) continue;
                    cbn[ci] = k; any = true;
                    break;
                }
            }
            if (any) collarBone = cbn;
        }
        bool wantWorld = !isCopy && by != null && coversOf.Exists(c => c.Cut == null && c.HasBind);
        // (110) his head's torn rims broken on another side than the game's cut (TornRim.Breaks, in this mesh's rest space; N towards what
        // is broken away): the game's own skin and faces on that bone past a break stood up round our rim as big flat plates, dark seen from
        // inside (capture 20261219-004033: 54 skin triangles of the low head left on 'Head'; owner, "the shapes also still appear on some headshots")
        List<(int Bone, List<SkullHollow.Plane> Planes)> breakAt = null;
        if (!isCopy && !whole && by != null)
        {
            var bones = BonesOf(by);
            int nb = bones.Length;
            foreach (var r in rims)
            {
                if (r.Body != b.Pointer || r.Dropped || r.Zone != null || r.Wound || r.JawPiece || r.Breaks == null || r.Breaks.Count == 0 || r.Bone == null) continue;
                IntPtr want;
                try { if (r.Bone.WasCollected) continue; want = r.Bone.Pointer; } catch { continue; }
                for (int k = 0; k < nb; k++) if (bones[k] != null && bones[k].Pointer == want) { (breakAt ??= new()).Add((k, r.Breaks)); break; }
            }
        }
        if (!anyFace && flap == null && headFlap == null && collarBone == null && !wantWorld && breakAt == null) { stripped[mesh.Pointer] = sig; return false; }
        ReadOut(mesh.vertices, ref hideV, nv);
        var nrm = mesh.normals;
        bool haveN = nrm != null && nrm.Length == nv, haveW = false;
        if (haveN) ReadOut(nrm, ref hideN, nv);
        if (flap != null || keep || onHead != null || headFlap != null || onNeck != null || collarBone != null || wantWorld || breakAt != null) { var w = mesh.boneWeights; if (w != null && w.Length == nv) { ReadOut(w, ref hideW, nv); haveW = true; } else { flap = null; onHead = null; headFlap = null; onNeck = null; collarBone = null; breakAt = null; } }
        // (109) which bones are an end's own side of its cut: the bone it goes with, and every bone that holds his skin 3-15 cm behind the cut
        // but hardly any past it. A limb shot before it came off has its skin there on a piece of broken bone ('Right thigh past the break',
        // capture 20261218-232017: our end on 'Right thigh'), so the collar standing past our end was never on the end's own bone and stayed:
        // owner, "the shapes are visible on limbs that come off, still"
        bool[][] sideOf = null;
        if (collarBone != null && haveW)
        {
            int nbw = 1;
            for (int v = 0; v < nv; v++) { var w = hideW[v]; nbw = Math.Max(nbw, Math.Max(Math.Max(w.I0, w.I1), Math.Max(w.I2, w.I3)) + 1); }
            nbw = Math.Min(nbw, 4096);
            sideOf = new bool[coversOf.Count][];
            var cThis = new int[nbw]; var cOther = new int[nbw];
            for (int ci = 0; ci < coversOf.Count; ci++)
            {
                int own = collarBone[ci];
                if (own < 0) continue;
                var c = coversOf[ci];
                Array.Clear(cThis, 0, nbw); Array.Clear(cOther, 0, nbw);
                int nThis = 0;
                for (int v = 0; v < nv; v++)
                {
                    var d = hideV[v] - c.P;
                    float up = Dot(d, c.N);
                    if (up > 0.15f || up < -0.15f || (d - c.N * up).magnitude > c.R + 0.04f) continue;
                    int k = hideW[v].I0;
                    if (k < 0 || k >= nbw) continue;
                    if (up < -0.03f) { cThis[k]++; nThis++; }
                    else if (up > 0.03f) cOther[k]++;
                }
                var side = new bool[nbw];
                if (own < nbw) side[own] = true;
                int sideBones = 0;
                for (int k = 0; k < nbw; k++)
                    if (k != own && cThis[k] >= Math.Max(3, nThis / 10) && cOther[k] * 4 <= cThis[k]) { side[k] = true; sideBones++; }
                sideOf[ci] = side;
                collarSideBones = Math.Max(collarSideBones, sideBones);
            }
        }
        // (110) where it is drawn now, not only which bone: the end's own piece and the other's as they lie, and the game's skin as it is
        // skinned. The rest-space test above found nothing on legs or necks (log: "taken ... on the end's own side 0" on every body; a thigh's
        // end hung on a bone outside the cut mesh's bones), owner: "the limb fix works on arms, but not legs or the neck"
        bool[][] wholeOurs = null;
        Pose3[] skinM = null;
        Pose3[] endE = null, endF = null;
        Vector3[] wP = null, wN = null;
        bool[] apart = null;
        if (!isCopy && haveW && by != null && coversOf.Count > 0)
        {
            try
            {
                var bones = BonesOf(by);
                var binds = mesh.bindposes;
                int nb = binds != null ? Math.Min(bones.Length, binds.Length) : 0;
                if (nb > 0)
                {
                    skinM = new Pose3[nb];
                    var okM = new bool[nb];
                    for (int k = 0; k < nb; k++) { var t = bones[k]; if (t == null) continue; skinM[k] = new Pose3(t.localToWorldMatrix * binds[k]); okM[k] = true; }
                    skinOk = okM;
                    endE = new Pose3[coversOf.Count]; endF = new Pose3[coversOf.Count];
                    wP = new Vector3[coversOf.Count]; wN = new Vector3[coversOf.Count];
                    apart = new bool[coversOf.Count];
                    for (int ci = 0; ci < coversOf.Count; ci++)
                    {
                        var c = coversOf[ci];
                        if (c.Cut != null || !c.HasBind || c.Rim?.Bone == null || c.Rim.Bone.WasCollected) continue;
                        endE[ci] = new Pose3(c.Rim.Bone.localToWorldMatrix * c.Bind);
                        wP[ci] = endE[ci].Point(c.P); wN[ci] = Unit(endE[ci].Way(c.N));
                        var o = c.Partner;
                        if (o == null || !o.HasBind || o.Rim?.Bone == null || o.Rim.Bone.WasCollected || !covers.Contains(o)) continue;
                        endF[ci] = new Pose3(o.Rim.Bone.localToWorldMatrix * o.Bind);
                        float gap = 0f;
                        foreach (var q in TestPoints(c)) gap = Math.Max(gap, (endE[ci].Point(q) - endF[ci].Point(q)).magnitude);
                        if (gap >= 0.03f) c.Apart = o.Apart = true;
                        apart[ci] = c.Apart;
                    }
                    if (worldAt.Length < nv) { worldAt = new Vector3[nv]; worldSeen = new int[nv]; }
                    worldPass++;
                    if (whole) WholeSides();
                }
            }
            catch { skinM = null; }
        }
        int movedHere = 0, stretchHere = 0, theirsNear = 0, breakHere = 0;
        int collarNear = 0, collarHere = 0; float collarLo = 9f, collarHi = -9f;
        int headTaken = 0, headFlapsWas = headFlapsTaken;
        string leftNear = null;
        int faces = 0, flaps = 0;
        string said = null;
        for (int s = 0; s < subs; s++)
        {
            if (!isFace[s] && flap == null && headFlap == null && collarBone == null && skinM == null && breakAt == null) continue;
            var tri = mesh.GetTriangles(s);
            int nt = tri != null ? tri.Length : 0;
            if (nt < 3) continue;
            ReadOut(tri, ref hideT, nt);
            var left = new List<int>(nt);
            int dropped = 0;
            for (int i = 0; i + 2 < nt; i += 3)
            {
                int ia = hideT[i], ib = hideT[i + 1], ic = hideT[i + 2];
                if ((uint)ia >= (uint)nv || (uint)ib >= (uint)nv || (uint)ic >= (uint)nv) { left.Add(ia); left.Add(ib); left.Add(ic); continue; }
                Vector3 p0 = hideV[ia], p1 = hideV[ib], p2 = hideV[ic], mid = (p0 + p1 + p2) / 3f;
                if (isFilm != null && isFilm[s] && OnFilmSkin(p0) && OnFilmSkin(p1) && OnFilmSkin(p2) && OnFilmTri(mid) && !(gone != null && haveW && (Gone(ia) || Gone(ib) || Gone(ic))))
                {
                    left.Add(ia); left.Add(ib); left.Add(ic);
                    filmKept++;
                    continue;
                }
                bool drop = false;
                if (headFlap != null && (HeadFlap(ia) ? 1 : 0) + (HeadFlap(ib) ? 1 : 0) + (HeadFlap(ic) ? 1 : 0) >= (isCopy ? 1 : 2)) { drop = true; headFlapsTaken++; }
                else if (onHead != null && (OnHead(ia) || OnHead(ib) || OnHead(ic))) { drop = true; headTaken++; }
                else if (onNeck != null && isFace[s] && (OnNeck(ia) || OnNeck(ib) || OnNeck(ic))) { drop = true; neckFacesTaken++; }
                else if (isFace[s])
                {
                    var fn = Cross(p1 - p0, p2 - p0);
                    float two = fn.magnitude;
                    if (two > 1e-12f) fn /= two;
                    if (haveN && Dot(fn, hideN[ia] + hideN[ib] + hideN[ic]) < 0f) fn = fn * -1f;
                    foreach (var c in coversOf)
                    {
                        var d = mid - c.P;
                        float up = Dot(d, c.N);
                        if (c.Cut != null)
                        {
                            // (a cut part way through: both walls of its slot and whatever closes it, near its plane)
                            // (176: a cut head's flat face: only what lies in it and faces its way; the other half's has its own)
                            if (c.Cut.HeadFace && !isCopy && (MathF.Abs(up) > 0.012f || Dot(fn, c.N) < 0.5f)) continue;
                            if (MathF.Abs(up) > 0.03f || (d - c.N * up).magnitude > c.R) continue;
                            drop = true; c.Took = true;
                            if (!isCopy && !(c.Cut.HeadFace && !OfMain(mesh)))
                            {
                                var pc = c.Cut;
                                pc.GotP.Add(p0); pc.GotP.Add(p1); pc.GotP.Add(p2);
                                if (haveN) { pc.GotN.Add(hideN[ia]); pc.GotN.Add(hideN[ib]); pc.GotN.Add(hideN[ic]); }
                                else { pc.GotN.Add(fn); pc.GotN.Add(fn); pc.GotN.Add(fn); }
                                pc.GotI.Add(ia); pc.GotI.Add(ib); pc.GotI.Add(ic);
                                pc.GotBone.Add(haveW ? hideW[ia].I0 : -1);
                            }
                            break;
                        }
                        // (on our side of the cut, up to 3 cm into him, and just above it; within the face and a little past its edge)
                        // (97: its copy wider: its lips round a neck's stump stood farther off the face and were left, owner: "the weird
                        // shapes thing is back, but on his neck")
                        // (98: its copy is a sleeve of lips round the cut, lying on his skin 5 cm and more down the stump (log: "up -5.0 cm,
                        // 6.2 cm from its middle (the face reaches 6.1), facing 0.03"; at a neck "up 3.0 cm ..., facing -1.00"): a cylinder
                        // round the cut 15 cm each way, 6 cm wider than the face, whichever way it faces)
                        float side = (d - c.N * up).magnitude;
                        // (105: both ends of the cut ours (a head popped off at the neck): either side's face, whichever way it faces. The head's
                        // own cover missed its face (log: "under 1 cut ends of ours", part 1 'CutFace' left), and it stood round the socket as a
                        // flat 16-24-sided ring: owner, "with the heads popping off, the geometry shows up there")
                        if (isCopy ? MathF.Abs(up) > 0.15f || side > c.R + 0.06f
                                   : c.Paired ? MathF.Abs(up) > 0.035f || side > c.R + 0.03f
                                   : up < -0.032f || up > 0.010f || side > c.R + 0.016f) continue;
                        // (the other side's face, turned the other way: that side's own end takes it, if it has one)
                        if (!isCopy && !c.Paired && Dot(fn, c.N) < -0.5f) continue;
                        drop = true; c.Took = true; break;
                    }
                    if (!drop && isCopy && leftNear == null && Settings.DebugLog.Value)
                        foreach (var c in coversOf)
                        {
                            if (c.Cut != null || Time.time - c.Made < 1f) continue;
                            var d = mid - c.P;
                            float up = Dot(d, c.N), side = (d - c.N * up).magnitude;
                            if (MathF.Abs(up) > 0.30f || side > c.R + 0.15f) continue;
                            leftNear = $"up {up * 100f:0.0} cm, {side * 100f:0.0} cm from its middle (the face reaches {c.R * 100f:0.0}), facing {Dot(fn, c.N):0.00}{(c.Paired ? ", both ends ours" : "")}";
                            break;
                        }
                }
                else if (flap != null && Flap(ia) && Flap(ib) && Flap(ic))
                    foreach (var c in coversOf)
                    {
                        var d = mid - c.P;
                        float up = Dot(d, c.N);
                        if ((c.Cut != null ? MathF.Abs(up) > 0.05f : up < -0.05f || up > 0.16f) || (d - c.N * up).magnitude > c.R + 0.06f) continue;
                        drop = true; c.Took = true; break;
                    }
                // (125: not his whole skin: its rest space needn't be the cut mesh's, where our ends' planes are; it is looked at as drawn, below)
                if (!drop && collarBone != null && !isFace[s] && !whole)
                    for (int ci = 0; ci < coversOf.Count; ci++)
                    {
                        int k = collarBone[ci];
                        if (k < 0) continue;
                        var c = coversOf[ci];
                        var d = mid - c.P;
                        float up = Dot(d, c.N), side = (d - c.N * up).magnitude;
                        if (MathF.Abs(up) > 0.12f || side > c.R + 0.06f) continue;
                        collarNear++; collarLo = Math.Min(collarLo, up); collarHi = Math.Max(collarHi, up);
                        var sd = sideOf != null ? sideOf[ci] : null;
                        if (up < 0.003f || (sd != null ? (OnSide(ia, sd) ? 1 : 0) + (OnSide(ib, sd) ? 1 : 0) + (OnSide(ic, sd) ? 1 : 0)
                                                       : (On(ia, k) ? 1 : 0) + (On(ib, k) ? 1 : 0) + (On(ic, k) ? 1 : 0)) < 2) continue;
                        drop = true; c.Took = true; collarHere++; break;
                    }
                if (!drop && breakAt != null && !isFace[s])         // (its faces left: our skull's hollow is cut into them)
                    foreach (var (k, planes) in breakAt)
                    {
                        if ((On(ia, k) ? 1 : 0) + (On(ib, k) ? 1 : 0) + (On(ic, k) ? 1 : 0) < 2) continue;
                        foreach (var pl in planes) if (Dot(mid - pl.P, pl.N) > 0.002f) { drop = true; break; }
                        if (drop) { breakHere++; break; }
                    }
                if (!drop && whole && skinM != null && wholeOurs != null)
                    for (int ci = 0; ci < coversOf.Count; ci++)
                    {
                        // (125) his whole skin, all as drawn: going with our end (2 corners on its bones) and standing out past it, or stretched
                        // across the gap the pieces left
                        var ours = wholeOurs[ci];
                        if (ours == null) continue;
                        Vector3 w0 = World(ia), w1 = World(ib), w2 = World(ic);
                        if (!IsFiniteV(w0) || !IsFiniteV(w1) || !IsFiniteV(w2)) continue;
                        var wm = (w0 + w1 + w2) / 3f - wP[ci];
                        float wu = Dot(wm, wN[ci]), ws = (wm - wN[ci] * wu).magnitude;
                        if (MathF.Abs(wu) > 0.15f || ws > coversOf[ci].R + 0.06f) continue;
                        float rest = Math.Max((p1 - p0).magnitude, Math.Max((p2 - p1).magnitude, (p0 - p2).magnitude));
                        float drawn = Math.Max((w1 - w0).magnitude, Math.Max((w2 - w1).magnitude, (w0 - w2).magnitude));
                        if (MathF.Abs(wu) < 0.08f && drawn > 0.025f && drawn > rest * 1.8f) { drop = true; coversOf[ci].Took = true; stretchHere++; break; }
                        if (wu < 0.003f || (OnSide(ia, ours) ? 1 : 0) + (OnSide(ib, ours) ? 1 : 0) + (OnSide(ic, ours) ? 1 : 0) < 2) continue;
                        drop = true; coversOf[ci].Took = true; collarHere++; break;
                    }
                if (!drop && skinM != null && !isFace[s] && !whole)
                    for (int ci = 0; ci < coversOf.Count; ci++)
                    {
                        var c = coversOf[ci];
                        if (c.Cut != null || !c.HasBind || wN[ci].sqrMagnitude < 0.5f) continue;
                        var d = mid - c.P;
                        float up = Dot(d, c.N), side = (d - c.N * up).magnitude;
                        if (MathF.Abs(up) > 0.15f || side > c.R + 0.06f) continue;
                        Vector3 w0 = World(ia), w1 = World(ib), w2 = World(ic);
                        // (stretched across the gap the pieces left: a triangle drawn > 1.8x as long as it is, near the cut)
                        float rest = Math.Max((p1 - p0).magnitude, Math.Max((p2 - p1).magnitude, (p0 - p2).magnitude));
                        float drawn = Math.Max((w1 - w0).magnitude, Math.Max((w2 - w1).magnitude, (w0 - w2).magnitude));
                        if (MathF.Abs(up) < 0.08f && drawn > 0.025f && drawn > rest * 1.8f) { drop = true; c.Took = true; stretchHere++; break; }
                        if (!apart[ci]) continue;
                        // (which piece each corner goes with: ours, the other end's, or neither)
                        int ce = 0, cf = 0;
                        var eE = endE[ci]; var eF = endF[ci];
                        Corner(p0, w0); Corner(p1, w1); Corner(p2, w2);
                        void Corner(Vector3 rp, Vector3 wv)
                        {
                            if ((eE.Point(rp) - wv).magnitude < 0.012f) ce++;
                            else if ((eF.Point(rp) - wv).magnitude < 0.012f) cf++;
                        }
                        if (cf > 0 && ce > 0) { drop = true; c.Took = true; stretchHere++; break; }
                        if (cf > 0) { theirsNear++; continue; }
                        if (ce < 2) continue;
                        // (going with our end, but standing past it as it lies now: the collar)
                        var wm = (w0 + w1 + w2) / 3f - wP[ci];
                        float wu = Dot(wm, wN[ci]);
                        if (wu < 0.003f || wu > 0.15f || (wm - wN[ci] * wu).magnitude > c.R + 0.06f) continue;
                        drop = true; c.Took = true; movedHere++; break;
                    }
                if (drop) { dropped++; if (isFace[s]) faces++; else flaps++; continue; }
                left.Add(ia); left.Add(ib); left.Add(ic);
            }
            if (dropped == 0) continue;
            mesh.SetTriangles((Il2CppStructArray<int>)left.ToArray(), s);
            if (Settings.DebugLog.Value && !coverSaid.Contains(b.Pointer)) said = (said == null ? "" : said + ", ") + $"part {s} '{names[s]}' {dropped} of {nt / 3}";
        }
        stripped[mesh.Pointer] = MeshSig(mesh);
        filmKeptSinceLog += filmKept;
        if (filmKept > 0 && Settings.DebugLog.Value && coverLogs < 40 && filmSaid.Add(b.Pointer)) { coverLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's blood on his cut skin kept in its copy '{mesh.name}' ({filmKept} triangles over skin its cut mesh still draws)"); }
        if (isCopy) copyTakenSinceLog += faces; else facesTakenSinceLog += faces;
        if (whole) wholeTakenSinceLog += flaps; else flapsTakenSinceLog += flaps;
        copyHeadTakenSinceLog += headTaken;
        if (Settings.DebugLog.Value && coverLogs < 40)
        {
            if (headFlapsTaken > headFlapsWas && flapSaid.Add(b.Pointer)) { coverLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's flaps of skin at his head's cut taken out of its {(isCopy ? "second copy of its cut faces" : "cut mesh")} under our torn rims ({headFlapsTaken - headFlapsWas} triangles)"); }
            if (headTaken > 0 && copySaid.Add(b.Pointer)) { coverLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's second copy of its cut faces '{mesh.name}' taken off his head under our torn rims there ({headTaken} triangles on {headBonesOf.Count} bones)"); }
            if (leftNear != null && copySaid.Add(b.Pointer + 1)) { coverLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id}: a triangle of the game's second copy of its cut faces left near an end of ours: {leftNear}"); }
        }
        collarTakenSinceLog += collarHere;
        movedTakenSinceLog += movedHere; stretchTakenSinceLog += stretchHere; breakTakenSinceLog += breakHere;
        if (breakHere > 0 && Settings.DebugLog.Value && coverLogs < 40 && breakSaid.Add(b.Pointer))
        {
            coverLogs++;
            Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's own skin and faces past where our torn rim on his head is broken taken out of its {(mesh.Pointer == filmMain?.Pointer ? "cut mesh" : "cut mesh's twin")} ({breakHere} triangles, {breakAt.Count} rims)");
        }
        if (skinM != null && Settings.DebugLog.Value && coverLogs < 40 && (movedHere + stretchHere > 0 || Array.Exists(apart, a => a)) && movedSaid.Add(b.Pointer + (Array.Exists(apart, a => a) ? 1 : 0)))
        {
            coverLogs++;
            string ends = "";
            for (int ci = 0; ci < coversOf.Count; ci++)
            {
                var c = coversOf[ci];
                if (c.Cut != null || !c.HasBind) continue;
                ends += $"{(ends.Length > 0 ? "; " : "")}'{(c.Rim?.Bone != null ? c.Rim.Bone.name : "?")}' {(apart[ci] ? "apart from the other end" : c.Partner == null ? "no end of ours beside it" : "still against the other end")}";
            }
            Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's skin at our cut ends as it is drawn now ({ends}): going with our end but standing past it taken {movedHere}, stretched across the gap taken {stretchHere}, the other piece's own left {theirsNear}");
        }
        if (collarNear > 0 && Settings.DebugLog.Value && coverLogs < 40 && collarSaid.Add(b.Pointer))
        {
            coverLogs++;
            Plugin.L.LogInfo($"Sanguine: body {b.Id}: the game's own skin at the cut beside our ends: {collarNear} triangles, {collarLo * 100f:0.0} to {collarHi * 100f:0.0} cm off the cut; taken where it stands past it on the end's own side {collarHere} (bones on its side besides its own: up to {collarSideBones})");
        }
        if (keep) PartWallsTaken(b, mesh, by, isFace, nv, Time.time, rebuilt);
        if (said != null && coverLogs++ < 40)
        {
            if (isCopy) coverSaid.Add(b.Pointer);
            Plugin.L.LogInfo($"Sanguine: body {b.Id}: under {coversOf.Count} cut ends of ours taken out of the game's {(isCopy ? $"second copy of its cut faces '{mesh.name}' (its film and the inside)" : whole ? $"whole skin of him '{mesh.name}'" : "cut mesh")}{(justBuilt ? ", as it was built" : "")}: {said}");
        }
        return faces + flaps > 0;

        bool On(int v, int k) { var w = hideW[v]; float s = (w.I0 == k ? w.W0 : 0f) + (w.I1 == k ? w.W1 : 0f) + (w.I2 == k ? w.W2 : 0f) + (w.I3 == k ? w.W3 : 0f); return s >= 0.5f; }
        Vector3 World(int v)
        {
            if (worldSeen[v] == worldPass) return worldAt[v];
            var w = hideW[v]; var p = hideV[v];
            Vector3 r = default; float sum = 0f;
            Add(w.I0, w.W0); Add(w.I1, w.W1); Add(w.I2, w.W2); Add(w.I3, w.W3);
            void Add(int k, float wt) { if (wt <= 0f || k < 0 || k >= skinM.Length || !skinOk[k]) return; r += skinM[k].Point(p) * wt; sum += wt; }
            worldAt[v] = sum > 1e-4f ? r / sum : new Vector3(float.NaN, float.NaN, float.NaN);
            worldSeen[v] = worldPass;
            return worldAt[v];
        }
        // (125) his whole skin near each end, as drawn: which of its bones go with our end (their skin lies behind it, hardly any past it);
        // an end whose own bone's skin lies past it faces into its piece, and is turned round here
        void WholeSides()
        {
            int nb = skinM.Length;
            wholeOurs = new bool[coversOf.Count][];
            var below = new int[nb]; var above = new int[nb];
            for (int ci = 0; ci < coversOf.Count; ci++)
            {
                var c = coversOf[ci];
                if (c.Cut != null || !c.HasBind || wN[ci].sqrMagnitude < 0.5f) continue;
                Array.Clear(below, 0, nb); Array.Clear(above, 0, nb);
                int nBelow = 0;
                for (int v = 0; v < nv; v++)
                {
                    int k = hideW[v].I0;
                    if (k < 0 || k >= nb) continue;
                    var w = World(v);
                    if (!IsFiniteV(w)) continue;
                    var d = w - wP[ci];
                    float up = Dot(d, wN[ci]);
                    if (MathF.Abs(up) > 0.15f || (d - wN[ci] * up).magnitude > c.R + 0.04f) continue;
                    if (up < -0.03f) { below[k]++; nBelow++; } else if (up > 0.03f) above[k]++;
                }
                int own = collarBone != null && ci < collarBone.Length ? collarBone[ci] : -1;
                if (own >= 0 && own < nb && above[own] >= 6 && above[own] > below[own] * 2) wholeTurned++;   // (only counted: OrientCover turns ends)
                var ours = new bool[nb];
                if (own >= 0 && own < nb) ours[own] = true;
                for (int k = 0; k < nb; k++)
                    if (below[k] >= Math.Max(3, nBelow / 10) && above[k] * 4 <= below[k]) ours[k] = true;
                wholeOurs[ci] = ours;
            }
        }
        bool OnSide(int v, bool[] sd) { var w = hideW[v]; float s = S1(w.I0, w.W0) + S1(w.I1, w.W1) + S1(w.I2, w.W2) + S1(w.I3, w.W3); return s >= 0.5f; float S1(int k, float wt) => k >= 0 && k < sd.Length && sd[k] ? wt : 0f; }
        bool Flap(int v) { int k = hideW[v].I0; return k >= 0 && k < flap.Length && flap[k]; }
        bool OnHead(int v) { int k = hideW[v].I0; return k >= 0 && k < onHead.Length && onHead[k]; }
        bool Gone(int v) { var w = hideW[v]; return G(w.I0, w.W0) || G(w.I1, w.W1) || G(w.I2, w.W2) || G(w.I3, w.W3); }
        bool G(int k, float wt) => wt > 0.01f && k >= 0 && k < gone.Length && gone[k];
        bool OnNeck(int v) { int k = hideW[v].I0; return k >= 0 && k < onNeck.Length && onNeck[k]; }
        bool HeadFlap(int v) { int k = hideW[v].I0; return k >= 0 && k < headFlap.Length && headFlap[k]; }
    }

    private int headStubsSeen;
    private static bool HeadRimStubs(TornRim r)
        => r.Zone == null && !r.Wound && !r.JawPiece && !r.JawGap && !r.Dropped && r.Bone != null && !r.Bone.WasCollected && r.Body != IntPtr.Zero;

    // its bone and vessel stubs near our ends: not drawn
    private void HideStubs(float now)
    {
        if (now >= stubsListAt || now < stubsListAt - 2f)
        {
            stubsListAt = now + 1f;
            stubsOf.Clear();
            bool heads = false;
            foreach (var r in rims) if (HeadRimStubs(r)) { heads = true; break; }
            if (covers.Count > 0 || heads)
            {
                Il2CppReferenceArray<UnityEngine.Object> all = null;
                try { all = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<BoneEnds1040>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
                if (all != null)
                    foreach (var o in all)
                    {
                        if (o == null) continue;
                        var be = new BoneEnds1040(o.Pointer);
                        var body = be.body;
                        if (body != null) stubsOf[body.Pointer] = be;
                    }
            }
        }
        stubsKeep.Clear();
        foreach (var c in covers)
        {
            if (c.Cut != null || c.Rim == null || !stubsOf.TryGetValue(c.Body, out var be) || be == null || be.WasCollected || c.Rim.Bone == null) continue;
            Vector3 p = c.Rim.Bone.TransformPoint(c.Rim.At), n = Unit(c.Rim.Bone.TransformDirection(c.Rim.Out));
            Look(be.drawn);
            Look(be.drawnV);

            void Look(Il2CppSystem.Collections.Generic.List<GameObject> list)
            {
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var go = list[i];
                    if (go == null || go.WasCollected) continue;
                    var d = (Vector3)go.transform.position - p;
                    float up = Dot(d, n), side = (d - n * up).magnitude;
                    if (up < -0.10f || up > 0.08f || side > c.R + 0.03f) continue;
                    stubsKeep.Add(go);
                }
            }
        }
        // (108) and those under his head's torn rims (its skull's stub at the game's cut showed through them)
        int headStubsNow = 0;
        foreach (var r in rims)
        {
            if (!HeadRimStubs(r) || !stubsOf.TryGetValue(r.Body, out var be) || be == null || be.WasCollected) continue;
            Vector3 p = r.Bone.TransformPoint(r.At);
            HeadLook(be.drawn);
            HeadLook(be.drawnV);

            void HeadLook(Il2CppSystem.Collections.Generic.List<GameObject> list)
            {
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var go = list[i];
                    if (go == null || go.WasCollected) continue;
                    if (((Vector3)go.transform.position - p).magnitude > 0.15f) continue;
                    stubsKeep.Add(go);
                    headStubsNow++;
                }
            }
        }
        headStubsSeen = Math.Max(headStubsSeen, headStubsNow);
        // (123) its "Cut lining": a plain mesh the game hangs under a cut part (the skin's ragged inner edge along the cut, drawn with
        // the Standard shader), which stood past our leg ends as a pink, jagged, see-through sleeve (captures 20261220-1325.. and
        // -135840: 26 cm across, 1.6 cm from our end). Under every end of ours, on that part and on the piece that came off
        // (looked for 4x a second: its name read off every child each frame was too dear; the ones found are kept off between)
        if (now >= liningsAt || now < liningsAt - 1f)
        {
            liningsAt = now + 0.25f;
            liningsFound.Clear();
            foreach (var c in covers) if (c.Cut == null && c.Rim != null) Linings(c.Rim.Bone);
            foreach (var r in rims) if (HeadRimStubs(r)) Linings(r.Bone);
            // (143) and under every piece put away (a head's top past our torn rim: capture 20261222-000259 had 'Head past the cut/Cut
            // lining' drawn, a guess for the owner's "fleshy bulb above the head gore")
            foreach (var g in goneParts) if (g.Rb != null && !g.Rb.WasCollected) Linings(g.Rb.transform);
            liningsMost = Math.Max(liningsMost, liningsFound.Count);
        }
        foreach (var go in liningsFound)
        {
            if (go == null || go.WasCollected) continue;
            bool had = false;
            foreach (var k in stubsKeep) if (k.Pointer == go.Pointer) { had = true; break; }
            if (!had) stubsKeep.Add(go);
        }
        if (stubsKeep.Count == 0 && stubsOff.Count == 0) return;
        // (what is no longer under one of ours drawn again)
        for (int i = stubsOff.Count - 1; i >= 0; i--)
        {
            var go = stubsOff[i];
            bool still = false;
            if (go != null && !go.WasCollected) foreach (var k in stubsKeep) if (k.Pointer == go.Pointer) { still = true; break; }
            if (still) continue;
            stubsOff.RemoveAt(i);
            try { if (go != null && !go.WasCollected) { stubsOffSet.Remove(go.Pointer); go.SetActive(true); } } catch { }
        }
        foreach (var go in stubsKeep)
        {
            if (go.activeSelf) go.SetActive(false);
            if (stubsOffSet.Add(go.Pointer)) stubsOff.Add(go);
        }
        stubsOffSet.RemoveWhere(q => { foreach (var g in stubsOff) if (g != null && !g.WasCollected && g.Pointer == q) return false; return true; });
        stubsHiddenMost = Math.Max(stubsHiddenMost, stubsOff.Count);

        void Linings(Transform bone)
        {
            if (bone == null || bone.WasCollected) return;
            int n;
            try { n = bone.childCount; } catch { return; }
            for (int i = 0; i < n; i++)
            {
                Transform ch;
                try { ch = bone.GetChild(i); if (ch == null || ch.name != "Cut lining") continue; } catch { continue; }
                var go = ch.gameObject;
                bool had = false;
                foreach (var k in liningsFound) if (k.Pointer == go.Pointer) { had = true; break; }
                if (had) continue;
                liningsFound.Add(go);
                if (Settings.DebugLog.Value && liningLogs < 8 && liningSaid.Add(go.Pointer)) { liningLogs++; Plugin.L.LogInfo($"Sanguine: the game's 'Cut lining' on '{bone.name}' not drawn under our end there"); }
            }
        }
    }
    private int liningsMost, liningLogs;
    private float liningsAt;
    private readonly List<GameObject> liningsFound = new();
    private readonly HashSet<IntPtr> liningSaid = new();

    private string CoverStatus()
    {
        string s = $"the game's own gore under our cut ends taken out: faces {facesTakenSinceLog} triangles, of its second copy (film, inside) {copyTakenSinceLog} (of them under heads' torn rims {copyHeadTakenSinceLog}; its blood over skin still drawn kept {filmKeptSinceLog}{(filmBroken ? ", CAN'T" : "")}),flaps {flapsTakenSinceLog} (at heads' cuts {headFlapsTaken - headFlapsTakenWas}), his whole skin past them {wholeTakenSinceLog} triangles (given back {wholeGivenBackSinceLog}x), ends of ours turned to face out of their piece {coversTurnedSinceLog} (of his whole skin's still facing in as drawn {wholeTurned}), its skin standing on past them {collarTakenSinceLog} triangles (as drawn now: going with our end past it {movedTakenSinceLog}, stretched across the gap {stretchTakenSinceLog}; pieces seen apart {apartSinceLog}), its skin past where our torn rims on heads are broken {breakTakenSinceLog} triangles, faces under torn necks {neckFacesTaken - neckFacesTakenWas} triangles, its twin meshes and the inside looked at {twinsLookedAt}x (taken from them {twinTakenSinceLog} triangles) " +
                   $"(right as it was built {drawnStripsSinceLog}x, hook {CutDrawHook}; found in the frame {frameStripsSinceLog}x, only right before a camera drew it {preCullStripsSinceLog}x, hook {PreCullHook}), bone and vessel stubs at most {stubsHiddenMost} (under heads' torn rims {headStubsSeen}; its cut linings {liningsMost}), given back {coversGivenBackSinceLog}x; trunks cut in two with ours {cutOpen.Count}; " + PartCutStatus();
        headFlapsTakenWas = headFlapsTaken;
        neckFacesTakenWas = neckFacesTaken;
        twinsLookedAt = twinTakenSinceLog = 0;
        movedTakenSinceLog = stretchTakenSinceLog = apartSinceLog = breakTakenSinceLog = 0;
        facesTakenSinceLog = copyTakenSinceLog = copyHeadTakenSinceLog = filmKeptSinceLog = flapsTakenSinceLog = wholeTakenSinceLog = wholeGivenBackSinceLog = coversTurnedSinceLog = wholeTurned = collarTakenSinceLog = stubsHiddenMost = headStubsSeen = liningsMost = coversGivenBackSinceLog = drawnStripsSinceLog = frameStripsSinceLog = preCullStripsSinceLog = 0;
        PartCutStatusReset();
        return s;
    }
    internal static int CutDrawHook, PreCullHook;
    private int preCullStripsSinceLog, preCullFrame = -1;

    // (93: GameHooks.PreCullPostfix, before each camera culls) once a frame, the game's cut meshes looked at again: one it built or
    // swapped in after our LateUpdate was drawn as it was for a frame (sawing: "the base game's gore does still flash", owner)
    internal static void OnPreCull()
    {
        ApartPreCull(); BonesPreCull();      // (151) the game's broken bones, made after our LateUpdate
        var s = self;
        if (s == null || (s.covers.Count == 0 && s.lastHeadOf.Count == 0) || s.coverErrors > 3) return;
        int f = Time.frameCount;
        if (f == s.preCullFrame) return;
        s.preCullFrame = f;
        try
        {
            s.coverBodies.Clear();
            foreach (var c in s.covers)
            {
                if (c.B == null || c.B.WasCollected || c.B.Pointer != c.Body || !s.coverBodies.Add(c.Body)) continue;
                var cb = HumanoidCut.Of(c.B);
                if (cb != null && s.StripUnder(c.B, cb, false)) s.preCullStripsSinceLog++;
            }
            foreach (var kv in s.lastHeadOf)
            {
                var b = kv.Value;
                if (b == null || b.WasCollected || b.Pointer != kv.Key || !s.coverBodies.Add(kv.Key)) continue;
                var cb = HumanoidCut.Of(b);
                if (cb != null && s.StripUnder(b, cb, false)) s.preCullStripsSinceLog++;
            }
        }
        catch (Exception e) { s.CoverFailed(e); }
    }
}
