using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// The empty skull in a cut head (0.6.4; owner: with a katana the brain fell out, and the game's own stayed in).
/// A brain in an opened skull is a mesh the game stops drawing when told (BrainCan55), but on the face of a cut
/// (CutBody.CutSmr, shader CutFace) the brain is painted from fixed shapes, whatever has become of it. So once his
/// brain is out, the game's cut mesh is read, and each flat face of it that goes through the brain's room gets a
/// real hole with the skull's inside behind it (SkullHollow, shader Hidden/CarlFlow/Hollow). Everything is in that
/// mesh's own rest space and goes with the bone that carries the face, so each piece of the head has its own.
/// (The first try hung a flat sheet where the cut had been: the piece had flown on by then, and it hung beside it.)
/// Some of the brain stays in there, torn (SkullHollow.Remains; owner: it looked too empty).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Hollowed { public Transform Bone; public GameObject Go; public Mesh Mesh; public MeshRenderer Mr; public float Seed, LitAt; public Vector3 At, N; public LampLit Lit; }
    private sealed class CutHead
    {
        public IntPtr Body;
        public long Sig, Faces;                                  // the game's mesh, and the flat faces in it, as last read
        public float Again, SettleUntil;
        public int ZeroLogs;
        public readonly List<Hollowed> Holes = new();
    }
    private sealed class CutFace { public int Bone; public Vector3 N, Sum; public float Area; public readonly List<Vector3> T = new(); }
    private readonly Dictionary<int, CutHead> cutHeads = new();
    private readonly List<int> cutHeadsGone = new();
    private Material hollowMat;
    private MaterialPropertyBlock hollowBlock;
    private float cutHeadsAt;
    private int hollowLogs, hollowErrors, hollowsMadeSinceLog;
    private bool hollowsBroken;

    private void UpdateHollows(float now)
    {
        if (hollowMat == null || hollowsBroken) return;
        try
        {
            if (now >= cutHeadsAt || now < cutHeadsAt - 1f || tears.Count > 0)
            {
                cutHeadsAt = now + 0.1f;
                if (cutHeads.Count > 0)
                {
                    ListBodiesHere();
                    cutHeadsGone.Clear();
                    foreach (var kv in cutHeads) if (!bodiesHere.Contains((kv.Value.Body, kv.Key))) cutHeadsGone.Add(kv.Key);
                    foreach (int id in cutHeadsGone) { DropHollows(cutHeads[id]); cutHeads.Remove(id); }
                    RimsOfGoneBodies();
                }
                foreach (var b in bodies)
                {
                    if (b == null || b.WasCollected) continue;
                    int id = b.Id;
                    // (155: a head that waits for its torn rim is looked at whatever became of his brain, and every one of them each time: with two
                    // broken at once the second ran out of time and kept the game's flat cut)
                    bool waits = tears.Count > 0 && TearWaits(id), empty = insides.TryGetValue(id, out var s) && s.Has(OrganKind.Brain);
                    var cb = HumanoidCut.Of(b);
                    // (176: a head cut through whose brain the cut didn't touch: its flat faces are ours to draw as well)
                    if (!waits && !empty && !HeadCutThrough(cb)) continue;
                    var smr = cb?.CutSmr;
                    if (smr == null) continue;
                    var mesh = smr.sharedMesh;
                    if (mesh == null) continue;
                    cutHeads.TryGetValue(id, out var h);
                    long sig = mesh.Pointer.ToInt64() * 31 + mesh.vertexCount * 7919L + (cb.Slices?.Count ?? 0) * 104729L;
                    bool changed = h == null || h.Sig != sig;
                    if (!changed) foreach (var q in h.Holes) if (q.Bone == null) { changed = true; break; }      // (the game made that piece anew)
                    if (!changed && (now >= h.SettleUntil || now < h.Again) && !waits) continue;
                    if (h == null) cutHeads[id] = h = new CutHead { Body = b.Pointer };
                    if (changed) h.SettleUntil = now + 3f;               // (the game may go on writing into the same mesh)
                    h.Sig = sig;
                    h.Again = now + 0.7f;
                    OpenSkull(b, cb, smr, mesh, h, empty);
                    if (waits) continue;
                    break;                                               // one a look
                }
            }
            foreach (var h in cutHeads.Values)
                foreach (var q in h.Holes)
                {
                    bool show = q.Bone != null && q.Bone.gameObject.activeInHierarchy && (goneParts.Count == 0 || !IsAway(q.Bone));
                    if (q.Go.activeSelf != show) q.Go.SetActive(show);
                    if (show) q.Go.transform.SetPositionAndRotation(q.Bone.position, q.Bone.rotation);
                }
        }
        catch (Exception e)
        {
            if (++hollowErrors < 4) { Plugin.L.LogWarning($"Sanguine: the empty skull: {(hollowErrors == 1 ? e.ToString() : e.Message)}"); return; }
            hollowsBroken = true;
            foreach (var h in cutHeads.Values) DropHollows(h);
            cutHeads.Clear();
            Plugin.L.LogWarning("Sanguine: cut heads keep the game's painted brain (reading its cuts failed)");
        }
    }

    private void OpenSkull(RagdollBody b, CutBody cb, SkinnedMeshRenderer smr, Mesh mesh, CutHead h, bool empty = true)
    {
        var head = b.Head;
        if (head == null) { DropHollows(h); return; }
        // (105) shot off down to his jaw: no skull left round a brain, and its holes showed the room behind through the game's flat faces
        // (owner: "if you fully destroy his head, some of the base gore is visible"); those faces go under the torn neck (NeckBones)
        // (108: but its faces are still read for a torn neck waiting for them: returning here first, the cut down to his jaw was never found
        // ("head stays cut flat"), nothing was put away and his head lay on the floor with the game's gore on it, owner)
        bool noSkull = headStates.TryGetValue(b.Id, out var hsN) && hsN.Off && !hsN.SpineOff;
        if (noSkull && !TearWaits(b.Id)) { DropHollows(h); return; }
        bool log = Settings.DebugLog.Value && hollowLogs < 60;
        var mats = smr.sharedMaterials;
        var bones = smr.bones;
        var binds = mesh.bindposes;
        int headBone = head.Body != null ? cb.BoneOf(head.Body) : -1;
        if (bones == null || binds == null || headBone < 0 || headBone >= bones.Length || headBone >= binds.Length || bones[headBone] == null)
        {
            if (log) { hollowLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id}: can't find the head in the game's cut mesh (bone {headBone} of {bones?.Length ?? 0})"); }
            return;
        }
        var eggs = BrainRoom(b, head, bones[headBone].localToWorldMatrix * binds[headBone], out string say);
        Vector3 room = eggs[0].C;

        // the flat faces in the head, by the bone that carries them and the way they face
        var verts = ReadV3(mesh.vertices);
        var norms = ReadV3(mesh.normals);
        var weights = ReadBoneW(mesh.boneWeights);
        var faces = new List<CutFace>();
        int subs = Math.Min(mesh.subMeshCount, mats != null ? mats.Length : 0), used = 0, queue = 0;
        string shaders = "";
        var skinParts = new List<int>();
        for (int s = 0; s < subs; s++)
        {
            var mat = mats[s];
            var shader = mat != null ? mat.shader : null;
            string name = shader != null ? shader.name : "";
            if (log && s < 12) shaders += $"{(s > 0 ? ", " : "")}{name} {(mat != null ? mat.renderQueue : 0)}";
            if (name.IndexOf("CutFace", StringComparison.OrdinalIgnoreCase) < 0) { skinParts.Add(s); continue; }
            used++;
            queue = Math.Max(queue, mat.renderQueue);
            SortFaces(mesh, s, verts, norms, weights, room, 0.18f, faces);
        }
        KeptHeadFaces(b, bones, faces);                      // (176)
        if (TearWaits(b.Id)) TearOpen(b, head, cb, smr, mesh, verts, norms, weights, faces, bones, binds, headBone, skinParts, eggs[0]);
        if (noSkull) { DropHollows(h); return; }
        if (!empty) { DropHollows(h); MakeHeadFaces(b, head, cb, faces, bones, eggs, false); return; }
        // the same faces as before (the game writes its mesh anew for many other reasons): what is there stays
        // (its bones count too: a piece that came off can get a new one later, and a hole made before that was left
        // behind where the piece had been: a head cut by a katana then showed no hole)
        long same = 17;
        foreach (var f in faces)
        {
            if (f.Area * 0.5f < 4e-4f) continue;
            same = same * 1000003 + f.Bone + f.T.Count * 31L + (long)(f.Area * 1e5f) * 1009L + (long)MathF.Round(Dot(f.Sum, Unit(f.N)) * 1e5f) * 7919L;
            if (f.Bone < 0 || f.Bone >= bones.Length || f.Bone >= binds.Length || bones[f.Bone] == null) continue;
            var bind = binds[f.Bone];
            same = same * 1000003 + bones[f.Bone].Pointer.ToInt64() + (long)MathF.Round((bind.m03 + 2f * bind.m13 + 3f * bind.m23) * 1e4f);
        }
        if (same == h.Faces && h.Holes.Count > 0) { MakeHeadFaces(b, head, cb, faces, bones, eggs, true); return; }
        h.Faces = same;
        DropHollows(h);
        if (rims.Count > 0) ClipRims(b.Id, faces, bones, binds);
        string made = "";
        foreach (var f in faces)
        {
            if (f.Area * 0.5f < 4e-4f || f.Bone < 0 || f.Bone >= bones.Length || bones[f.Bone] == null || GoesAway(bones[f.Bone])) continue;      // (or put away: FlowCore.Torn.cs)
            var cut = new SkullHollow.Plane { P = f.Sum / f.Area, N = Unit(f.N) };
            var others = new List<SkullHollow.Plane>();
            foreach (var q in faces)
            {
                if (q == f || q.Bone != f.Bone || q.Area * 0.5f < 4e-4f) continue;
                var o = new SkullHollow.Plane { P = q.Sum / q.Area, N = Unit(q.N) };
                if (Dot(o.N, cut.N) < -0.9f && MathF.Abs(Dot(o.P - cut.P, cut.N)) < 0.02f) continue;       // (the other side of the same slit)
                if (Dot(o.N, cut.N) > 0.9f) continue;
                others.Add(o);
            }
            // (made again it has to look the same)
            uint mix = unchecked((uint)(b.Id * 7919 + f.Bone * 104729 + (int)MathF.Round(cut.N.x * 3f) * 31 + (int)MathF.Round(cut.N.y * 3f) * 211 + (int)MathF.Round(cut.N.z * 3f) * 1543) * 2654435761u);
            float seed = (mix >> 8) % 1000 / 1000f, much = (mix >> 18) % 100 / 100f;
            var m = SkullHollow.Make(f.T, cut, others, eggs, seed, Unit(new Vector3(0f, -1f, 0f) - cut.N * 0.8f), 0.40f + 0.30f * much);
            string where = f.Bone >= 0 && f.Bone < bones.Length && bones[f.Bone] != null ? bones[f.Bone].name : "?";
            if (log) made += $"{(made.Length > 0 ? "; " : "")}a face of {f.Area * 5000f:0} cm2 on '{where}', {Dot(cut.P - room, cut.N) * 100f:0.#} cm from the brain's middle: {(m != null ? $"hole of {m.Area * 1e4f:0} cm2" : "misses the brain")}";
            if (m == null || where == "?" || f.Bone >= binds.Length) continue;
            h.Holes.Add(ShowHollow(m, bones[f.Bone], binds[f.Bone], seed));
            hollowsMadeSinceLog++;
        }
        MakeHeadFaces(b, head, cb, faces, bones, eggs, true);      // (176: the flat face round it ours as well)
        // after the game's own face, before what may lie in it
        if (queue > 0 && hollowMat.renderQueue <= queue)
        {
            hollowMat.renderQueue = queue + 1;
            if (tornMat != null && tornMat.renderQueue <= queue + 1) tornMat.renderQueue = queue + 2;
            if (organMat.renderQueue <= queue + 1) organMat.renderQueue = queue + 2;
        }
        if (log && (h.Holes.Count > 0 || h.ZeroLogs++ < 2))      // (149: a cut still settling made 60 lines of "0 cut faces" in a row)
        {
            hollowLogs++;
            Plugin.L.LogInfo($"Sanguine: body {b.Id}'s skull emptied on {h.Holes.Count} cut faces ({(made.Length > 0 ? made : "no flat face in the head")}; {say}; cut mesh {verts.Length} vertices, {used} of {subs} parts are faces: {shaders}; drawn at {hollowMat.renderQueue}, organs {organMat.renderQueue})");
        }
    }

    private Hollowed ShowHollow(SkullHollow m, Transform bone, Matrix4x4 bind, float seed)
    {
        int n = m.V.Count;
        var v = new UnityEngine.Vector3[n];
        var nn = new UnityEngine.Vector3[n];
        var uv = new UnityEngine.Vector2[n];
        var to = new Pose3(bind);
        for (int i = 0; i < n; i++)
        {
            var q = m.V[i];
            v[i] = to.Point(q.P);                           // (in the bone's own space: the object goes where the bone is)
            nn[i] = to.Way(q.N);
            uv[i] = new Vector2(q.Deep, q.Kind);
        }
        var mesh = new Mesh { name = "CarlFlowHollow", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        mesh.vertices = v;
        mesh.normals = nn;
        mesh.uv = uv;
        mesh.triangles = m.T.ToArray();
        mesh.RecalculateBounds();
        var h = new Hollowed { Bone = bone, Mesh = mesh, Go = new GameObject("CarlFlowHollow") };
        if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
        h.Go.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(h.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        var mr = new MeshRenderer(h.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = mesh;
        mr.sharedMaterial = hollowMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        if (drawLayer >= 0) h.Go.layer = drawLayer;
        h.Mr = mr; h.Seed = seed;
        // (its middle and the way it opens: where the lamps' light is asked for)
        Vector3 mid = default, way = default;
        for (int i = 0; i < n; i++) { mid += (Vector3)v[i]; way += (Vector3)nn[i]; }
        h.At = mid / Math.Max(1, n); h.N = Unit(way);
        HollowLook(h);
        h.Go.transform.localScale = bone.lossyScale;
        h.Go.transform.SetPositionAndRotation(bone.position, bone.rotation);
        return h;
    }

    private void HollowLook(Hollowed h)
    {
        if (h.Mr == null) return;
        hollowBlock ??= new MaterialPropertyBlock();
        hollowBlock.SetVector(Id("_HolS"), new Vector4(h.Seed, 0f, 0f, 0f));
        LampBlock(hollowBlock, h.Lit);
        h.Mr.SetPropertyBlock(hollowBlock);
    }

    // The room the game's brain takes up, in the cut mesh's rest space: the shapes its cut faces are painted from,
    // if they lie where the brain is; else the brain's own size there.
    private List<SkullHollow.Egg> BrainRoom(RagdollBody b, HitZone head, Matrix4x4 toWorld, out string say)
    {
        BrainPose(b, head, out Vector3 at, out _, out _, out _);
        Vector3 mid = toWorld.inverse.MultiplyPoint3x4(at);
        // (where the brain is in the cut mesh's rest space doesn't change; where it is in the world does, once half his
        // head hangs open: read through that half it lay 9 cm off, the shapes went unused, the holes were small and the
        // game's painted brain showed on the split. So the first reading of a body is kept, and with a half hanging on
        // the game's shapes are trusted)
        IntPtr key = b.Pointer;
        bool kept = brainMids.TryGetValue(key, out var km) && km.Id == b.Id, trust = kept || HingeOn(key);
        if (kept) mid = km.Mid;
        bool good = false;
        var list = new List<SkullHollow.Egg>();
        string words = "";
        void Add(Vector3 c, Vector3 s, float far, string name)
        {
            float off = (c - mid).magnitude;
            bool ok = IsFiniteV(c) && IsFiniteV(s) && Math.Min(s.x, Math.Min(s.y, s.z)) > 0.01f && Math.Max(s.x, Math.Max(s.y, s.z)) < 0.16f && (off < far || trust && !kept);
            if (ok && name == "brain" && off < far) good = true;
            words += $"{(words.Length > 0 ? ", " : "")}{name} {s.x * 200f:0} x {s.y * 200f:0} x {s.z * 200f:0} cm, {off * 100f:0} cm off{(ok ? "" : " (not used)")}";
            if (ok) list.Add(new SkullHollow.Egg { C = c, S = s * 1.03f });
        }
        Vector3 size = new(0.085f, 0.08f, 0.095f);
        try
        {
            HumanoidTissue.BrainShapes55(b);
            Vector3 semi = HumanoidTissue.brainSemi54;
            if (IsFiniteV(semi) && Math.Min(semi.x, Math.Min(semi.y, semi.z)) > 0.03f && Math.Max(semi.x, Math.Max(semi.y, semi.z)) < 0.16f) size = semi;
            Add(HumanoidTissue.brainAt54, semi, 0.07f, "brain");
            Add(HumanoidTissue.bellumAt55, HumanoidTissue.bellumSemi55, 0.14f, "little brain");
        }
        catch (Exception e) { words = "shapes not readable: " + e.Message; }
        if (good && !kept)
        {
            if (brainMids.Count > 200) brainMids.Clear();
            brainMids[key] = (b.Id, mid);
        }
        if (list.Count == 0) list.Add(new SkullHollow.Egg { C = mid, S = size * 1.03f });
        // All of the skull's inside, as the same faces show it (a shell round the brain, 1-2 cm bigger: with only the
        // brain's own shape gone a ring of what fills the rest was left, or near its end next to nothing was open)
        if (skullShell.S.x <= 0f) ReadSkull();
        if (skullShell.S.x > 0f && ((skullShell.C - mid).sqrMagnitude < 0.1f * 0.1f || trust && !kept))
        {
            list.Insert(0, skullShell);
            words += $", skull inside {skullShell.S.x * 200f:0.#} x {skullShell.S.y * 200f:0.#} x {skullShell.S.z * 200f:0.#} cm, {(skullShell.C - mid).magnitude * 100f:0.#} cm off";
        }
        else words += ", skull's own shape not found";
        say = (kept ? "the brain where it was first read: " : trust ? "the game's shapes trusted (half his head hangs open): " : "") + words;
        return list;
    }

    // The skull among the shapes the game paints its cut faces from (CutSkin.ell: middle, ellS: half sizes, and how
    // thick it is if it is a shell). They are one set for all, filled anew for each part of a body, so they are looked
    // at whenever the game has just filled them (GameHooks, CutSkin.FaceMaterial), and the skull kept. The same for all.
    private static SkullHollow.Egg skullShell;
    private readonly Dictionary<IntPtr, (int Id, Vector3 Mid)> brainMids = new();
    private bool HingeOn(IntPtr body) { foreach (var g in hinges) if (g.Body == body) return true; return false; }
    internal static void ReadSkull()
    {
        if (skullShell.S.x > 0f) return;
        try
        {
            var at = CutSkin.ell;
            var semi = CutSkin.ellS;
            if (at == null || semi == null) return;
            Vector3 brain = HumanoidTissue.brainAt54;
            float best = 0f;
            for (int i = 0; i < Math.Min(at.Length, semi.Length); i++)
            {
                var c = at[i];
                var s = semi[i];
                float least = Math.Min(s.x, Math.Min(s.y, s.z)) - s.w, most = Math.Max(s.x, Math.Max(s.y, s.z));
                if (!(s.w > 0.001f) || !(least > 0.05f) || !(most < 0.18f) || s.x <= best) continue;
                Vector3 mid = new(c.x, c.y, c.z);
                if ((mid - brain).sqrMagnitude > 0.08f * 0.08f) continue;
                best = s.x;
                skullShell = new SkullHollow.Egg { C = mid, S = new(s.x - s.w, s.y - s.w, s.z - s.w) };
            }
        }
        catch (Exception e)
        {
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the skull's shape can't be read: {e.Message}");
        }
    }

    private static void DropHollows(CutHead h)
    {
        foreach (var q in h.Holes)
        {
            if (q.Go != null) UnityEngine.Object.Destroy(q.Go);
            if (q.Mesh != null) UnityEngine.Object.Destroy(q.Mesh);
        }
        h.Holes.Clear();
    }
    private void ClearHollows() { foreach (var h in cutHeads.Values) DropHollows(h); cutHeads.Clear(); }

    // From one piece of a cut head to another, for something given where the first one is now: in the game's cut
    // mesh they share one rest pose, so it doesn't matter how far the second has flown since.
    private static bool PieceShift(RagdollBody b, Rigidbody from, Rigidbody to, out Matrix4x4 m)
    {
        m = Matrix4x4.identity;
        try
        {
            var cb = HumanoidCut.Of(b);
            var smr = cb?.CutSmr;
            if (smr == null || from == null || to == null) return false;
            var bones = smr.bones;
            var binds = smr.sharedMesh.bindposes;
            int i = cb.BoneOf(from), j = cb.BoneOf(to), n = Math.Min(bones.Length, binds.Length);
            if (i < 0 || j < 0 || i == j || i >= n || j >= n || bones[i] == null || bones[j] == null) return false;
            m = bones[j].localToWorldMatrix * binds[j] * (bones[i].localToWorldMatrix * binds[i]).inverse;
            Vector3 d = (Vector3)m.MultiplyPoint3x4(from.position) - from.position;
            return IsFiniteV(d) && d.sqrMagnitude < 4f;
        }
        catch { return false; }
    }

    private string HollowStatus()
    {
        int n = 0;
        foreach (var h in cutHeads.Values) n += h.Holes.Count;
        string s = $"empty skulls on cut faces {n} in {cutHeads.Count} heads (made {hollowsMadeSinceLog}){(hollowMat == null || hollowsBroken ? " (can't)" : "")}";
        hollowsMadeSinceLog = 0;
        return s;
    }
}