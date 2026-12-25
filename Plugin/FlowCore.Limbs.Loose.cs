using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;
/// <summary>
/// Parts of a body cut up by FlowCore.Limbs.cs that stay in the air (owner, after grenades; a capture showed a leg drawn
/// where none of his colliders was). Looked at for a minute after a cut, each reason told apart in the log:
/// a joint that holds on to nothing (Unity then pins it to the spot), one that no longer reaches from part to part,
/// a part asleep with nothing under it, and skin drawn by a bone that none of his parts moves.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class LoosePart { public Rigidbody Rb; public Collider Shape; public Transform T; public string Name; public bool Trunk; public int Group; }
    private sealed class LooseBody { public RagdollBody B; public int Id; public float Until, NextAt; public long Sig; public readonly Dictionary<IntPtr, int> Still = new(); }
    private readonly Dictionary<(IntPtr, int), LooseBody> looseBodies = new();
    private readonly List<LoosePart> loose = new();
    private int looseLogs, looseErrors, looseFreed, looseWoken, looseBones;

    private void WatchLoose(RagdollBody b, int id, float now)
    {
        if (!looseBodies.TryGetValue((b.Pointer, id), out var l)) looseBodies[(b.Pointer, id)] = l = new LooseBody { B = b, Id = id };
        l.Until = now + 60f;
        l.NextAt = now + 0.8f;
    }

    private void UpdateLoose(float now)
    {
        if (looseBodies.Count == 0 || looseErrors > 3) return;
        LooseBody due = null;
        foreach (var kv in looseBodies) if (now >= kv.Value.NextAt || now < kv.Value.NextAt - 61f) { due = kv.Value; break; }
        if (due == null) return;
        due.NextAt = now + 0.5f;
        if (now > due.Until || due.B == null || due.B.WasCollected || due.B.Id != due.Id) { looseBodies.Remove((due.B != null ? due.B.Pointer : IntPtr.Zero, due.Id)); if (due.B == null) looseBodies.Clear(); return; }
        try { LookForLoose(due, now); }
        catch (Exception e) { looseErrors++; Plugin.L.LogWarning($"Sanguine: looking for parts left in the air: {(looseErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    private void LooseLog(string s) { if (Settings.DebugLog.Value && looseLogs++ < 60) Plugin.L.LogInfo("Sanguine: " + s); }

    private void ListLooseParts(RagdollBody b)
    {
        loose.Clear();
        var seen = new HashSet<IntPtr>();
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            bool trunk = z.Region == BodyRegion.Head || z.Region == BodyRegion.Chest || z.Region == BodyRegion.Pelvis;
            void Add(Rigidbody rb, Collider c, string name)
            {
                if (rb == null || rb.WasCollected || !seen.Add(rb.Pointer)) return;
                loose.Add(new LoosePart { Rb = rb, Shape = c, T = rb.transform, Name = name, Trunk = trunk, Group = loose.Count });
            }
            Add(z.Body, z.Shape, z.name);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Add(q.Body, q.Shape, z.name + " piece " + (k + 1));
        }
    }
    private LoosePart LooseOf(Rigidbody rb) { if (rb != null) foreach (var p in loose) if (p.Rb.Pointer == rb.Pointer) return p; return null; }
    private LoosePart LooseAt(Transform t) { if (t != null) foreach (var p in loose) if (p.T.Pointer == t.Pointer) return p; return null; }

    private static void LetGo(ConfigurableJoint j)
    {
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Free;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
        var none = new JointDrive { positionSpring = 0f, positionDamper = 0f, maximumForce = 0f };
        j.slerpDrive = none;
        if (jointsLetGo.Count > 2000) jointsLetGo.Clear();
        jointsLetGo.Add(j.Pointer);
    }
    private static bool IsLetGo(ConfigurableJoint j) => j.xMotion == ConfigurableJointMotion.Free && j.zMotion == ConfigurableJointMotion.Free;   // (get_yMotion is stripped from the game)

    private void LookForLoose(LooseBody l, float now)
    {
        var b = l.B;
        ListLooseParts(b);
        var parts = b.Parts;
        // the game's joints, part to part
        void Link(ConfigurableJoint j, string name)
        {
            if (j == null || j.WasCollected || IsLetGo(j)) return;
            var own = LooseAt(j.transform);
            if (own == null) return;
            var to = j.connectedBody;
            if (to == null)
            {
                if (own.Trunk) return;
                LetGo(j);
                own.Rb.WakeUp();
                looseFreed++;
                LooseLog($"body {l.Id}: {own.Name} was pinned to the air by a joint with nothing at its other end: let go");
                return;
            }
            var other = LooseOf(to);
            if (other == null) { own.Trunk = true; return; }         // (held by something that isn't him)
            Vector3 a = j.transform.TransformPoint(j.anchor), c = to.transform.TransformPoint(j.connectedAnchor);
            float gap = (a - c).magnitude;
            if (gap > (own.Trunk && other.Trunk ? 0.4f : 0.15f))
            {
                LetGo(j);
                own.Rb.WakeUp();
                to.WakeUp();
                looseFreed++;
                LooseLog($"body {l.Id}: {own.Name} hung on {other.Name} from {gap * 100f:0} cm away: let go");
                return;
            }
            int x = own.Group, y = other.Group;
            if (x != y) foreach (var p in loose) if (p.Group == x) p.Group = y;
        }
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            Link(z.Joint, z.name);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Link(q.Joint, z.name);
        }
        foreach (var h in hangings)
        {
            if (h.Id != l.Id) continue;
            LoosePart a = LooseOf(h.A), c = LooseOf(h.B);
            if (a == null || c == null || a.Group == c.Group) continue;
            int x = a.Group;
            foreach (var p in loose) if (p.Group == x) p.Group = c.Group;
        }
        // (110: the slice by his jaw held on his neck by our joint: FlowCore.Torn.cs HoldSlice)
        foreach (var h in heldSlices)
        {
            if (h.Id != l.Id || h.Slice == null || h.Slice.WasCollected || h.To == null || h.To.WasCollected) continue;
            LoosePart a = LooseOf(h.Slice), c = LooseOf(h.To);
            if (a == null || c == null || a.Group == c.Group) continue;
            int x = a.Group;
            foreach (var p in loose) if (p.Group == x) p.Group = c.Group;
        }
        // (half a head hanging on by our hinge: FlowCore.Heads.Hinge.cs)
        foreach (var h in hinges)
        {
            if (h.Id != l.Id) continue;
            LoosePart a = LooseOf(h.Piece), c = LooseOf(h.Stay);
            if (a == null || c == null || a.Group == c.Group) continue;
            int x = a.Group;
            foreach (var p in loose) if (p.Group == x) p.Group = c.Group;
        }
        // each lot of parts still joined: does it lie on anything?
        var held = player != null && !player.WasCollected ? player.grabbed : null;
        int floors = SurfacesMask() | ~0 & ~(1 << 2);
        for (int g = 0; g < loose.Count; g++)
        {
            bool any = false, trunk = false, still = true, on = false;
            foreach (var p in loose)
            {
                if (p.Group != g) continue;
                any = true;
                trunk |= p.Trunk || held != null && held.Pointer == p.Rb.Pointer;
                if (trunk) break;
                Vector3 v = p.Rb.linearVelocity;
                still &= p.Rb.IsSleeping() || v.sqrMagnitude < 0.0036f;
            }
            if (!any || trunk) continue;
            LoosePart first = null;
            foreach (var p in loose)
            {
                if (p.Group != g) continue;
                first ??= p;
                if (!still || on || p.Shape == null || p.Shape.WasCollected) continue;
                var box = p.Shape.bounds;
                Vector3 mid = box.center, half = box.extents;
                foreach (var c in Physics.OverlapBox(mid, half + new Vector3(0.02f, 0.02f, 0.02f), Quaternion.identity, floors, QueryTriggerInteraction.Ignore))
                {
                    if (c == null) continue;
                    var rb = c.attachedRigidbody;
                    var of = LooseOf(rb);
                    if (of != null && of.Group == g) continue;       // (itself)
                    on = true;
                    break;
                }
            }
            if (first == null) continue;
            if (!still || on) { l.Still.Remove(first.Rb.Pointer); continue; }
            int times = l.Still.TryGetValue(first.Rb.Pointer, out int n) ? n + 1 : 1;
            l.Still[first.Rb.Pointer] = times;
            if (times == 1) continue;                                // (the top of a throw)
            foreach (var p in loose)
            {
                if (p.Group != g) continue;
                if (times == 2 || times == 4)
                    LooseLog($"body {l.Id}: {p.Name} stays in the air at {p.Rb.position.x:0.00}, {p.Rb.position.y:0.00}, {p.Rb.position.z:0.00}: asleep {p.Rb.IsSleeping()}, kinematic {p.Rb.isKinematic}, gravity {p.Rb.useGravity}, frozen {p.Rb.constraints}, {p.Rb.mass:0.00} kg, collider {(p.Shape != null ? p.Shape.enabled : false)}");
                if (p.Rb.isKinematic) p.Rb.isKinematic = false;
                p.Rb.useGravity = true;
                if (times >= 3) p.Rb.constraints = RigidbodyConstraints.None;
                p.Rb.WakeUp();
                p.Rb.AddForce(UnityEngine.Vector3.down * 0.3f, ForceMode.VelocityChange);
            }
            looseWoken++;
            if (times == 3) FreeAllJoints(l, g);
        }
        CheckBones(l);
    }

    // whatever else holds it: every joint from it to something that isn't part of the same lot
    private void FreeAllJoints(LooseBody l, int g)
    {
        var all = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<ConfigurableJoint>());
        foreach (var o in all)
        {
            if (o == null) continue;
            var j = new ConfigurableJoint(o.Pointer);
            if (IsLetGo(j)) continue;
            var to = j.connectedBody;
            LoosePart a = LooseAt(j.transform), c = LooseOf(to);
            bool ours = a != null && a.Group == g, theirs = c != null && c.Group == g;
            if (ours == theirs || (a == null && !ours)) continue;
            LetGo(j);
            looseFreed++;
            LooseLog($"body {l.Id}: a joint of '{j.name}' to '{(to != null ? to.name : "nothing")}' let go");
        }
    }

    // Skin drawn by a bone that none of his parts moves stands still in the air.
    private void CheckBones(LooseBody l)
    {
        var cb = HumanoidCut.Of(l.B);
        var smr = cb?.CutSmr;
        var mesh = smr != null ? smr.sharedMesh : null;
        if (mesh == null) return;
        long sig = mesh.Pointer.ToInt64() * 31 + mesh.vertexCount * 7919L + loose.Count * 104729L;
        for (int s = 0; s < mesh.subMeshCount; s++) sig = sig * 33 + mesh.GetIndexCount(s);
        if (sig == l.Sig) return;
        l.Sig = sig;
        var bones = smr.bones;
        if (bones == null) return;
        int n = bones.Length;
        var lost = new bool[n];
        bool any = false, changed = false;
        for (int i = 0; i < n; i++)
        {
            bool moved = false;
            if (bones[i] != null) foreach (var p in loose) if (bones[i].Pointer == p.T.Pointer || bones[i].IsChildOf(p.T)) { moved = true; break; }
            lost[i] = !moved;
            any |= !moved;
        }
        // a part whose bone is missing gets it back
        foreach (var p in loose)
        {
            int i = cb.BoneOf(p.Rb);
            if (i < 0 || i >= n || !lost[i]) continue;
            LooseLog($"body {l.Id}: the skin of {p.Name} was drawn by {(bones[i] != null ? $"'{bones[i].name}', which is no part of him" : "a bone that is gone")}: given back to it");
            bones[i] = p.T;
            lost[i] = false;
            changed = true;
            looseBones++;
        }
        if (changed) smr.bones = bones;
        if (!any) return;
        var w = mesh.boneWeights;
        var count = new int[n];
        for (int i = 0; i < w.Length; i++) { int q = w[i].boneIndex0; if (q >= 0 && q < n && lost[q]) count[q]++; }
        bool drawn = false;
        for (int i = 0; i < n; i++)
        {
            if (count[i] < 3) { lost[i] = false; continue; }
            drawn = true;
            looseBones++;
            LooseLog($"body {l.Id}: {count[i]} points of skin are drawn by {(bones[i] != null ? $"'{bones[i].name}' at {bones[i].position.x:0.00}, {bones[i].position.y:0.00}, {bones[i].position.z:0.00}" : "a bone that is gone")}, which no part of him moves: taken out of the game's cut mesh");
        }
        if (!drawn) return;
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var t = mesh.GetTriangles(s);
            var keep = new List<int>(t.Length);
            for (int i = 0; i + 2 < t.Length; i += 3)
                if (!lost[w[t[i]].boneIndex0] && !lost[w[t[i + 1]].boneIndex0] && !lost[w[t[i + 2]].boneIndex0]) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
            if (keep.Count < t.Length) mesh.SetTriangles((Il2CppStructArray<int>)keep.ToArray(), s);
        }
        l.Sig = 0;
    }

    // for a capture: every part of the nearest cut-up body, and what draws it
    private void WriteLooseInfo(System.Text.StringBuilder sb)
    {
        try
        {
            if (!CameraPos(out Vector3 eye)) return;
            RagdollBody near = null;
            float best = 25f;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
                ListLooseParts(b);
                foreach (var p in loose) { float d = ((Vector3)p.Rb.position - eye).sqrMagnitude; if (d < best) { best = d; near = b; } }
            }
            if (near == null) return;
            ListLooseParts(near);
            var cb = HumanoidCut.Of(near);
            var smr = cb?.CutSmr;
            var mesh = smr != null ? smr.sharedMesh : null;
            var bones = smr != null ? smr.bones : null;
            sb.AppendLine($"\nnearest body {near.Id}, dead {near.Dead}: {loose.Count} parts, {cb?.Slices?.Count ?? 0} cuts{(mesh != null ? $", cut mesh of {mesh.vertexCount} points, {mesh.subMeshCount} parts, {bones?.Length ?? 0} bones, waiting to be made again {cb.SkinStale}" : ", no cut mesh")}");
            WriteOpenInfo(sb, near);
            // (106) every mesh the game draws his cuts with: what is in each part of it now, and whether it is drawn
            void MeshSay(string what, Mesh m, Renderer r)
            {
                if (m == null) { sb.AppendLine($"  the game's {what}: none"); return; }
                var parts = new System.Text.StringBuilder();
                Il2CppReferenceArray<Material> ms = null;
                try { ms = r?.sharedMaterials; } catch { }
                for (int k = 0; k < m.subMeshCount; k++)
                    parts.Append($"{(k > 0 ? ", " : "")}{m.GetIndexCount(k) / 3} ('{(ms != null && k < ms.Length && ms[k] != null && ms[k].shader != null ? ms[k].shader.name : "?")}')");
                string drawn = r == null ? "no renderer of its own" : $"renderer '{r.name}' enabled {r.enabled}, off {r.forceRenderingOff}, showing {(r is SkinnedMeshRenderer sr ? sr.sharedMesh != null && sr.sharedMesh.Pointer == m.Pointer : false)}";
                sb.AppendLine($"  the game's {what} '{m.name}': {m.vertexCount} points, triangles {parts}; {drawn}; taken from {(stripped.ContainsKey(m.Pointer) ? "yes" : "never looked at")}");
            }
            try
            {
                if (cb != null)
                {
                    MeshSay("cut mesh", mesh, smr);
                    try { if (cb.CutMesh != null && (mesh == null || cb.CutMesh.Pointer != mesh.Pointer)) MeshSay("cut mesh (its own)", cb.CutMesh, smr); } catch { }
                    try { MeshSay("cut mesh's twin", cb.CutMeshB983K, smr); } catch (Exception e) { sb.AppendLine("  the game's cut mesh's twin: " + e.Message); }
                    try { MeshSay("second copy of its cut faces", cb.ExtrasSmr938?.sharedMesh, cb.ExtrasSmr938); } catch { }
                    try { MeshSay("lips mesh", cb.LipsMesh938, cb.ExtrasSmr938); } catch { }
                    try { MeshSay("lips mesh's twin", cb.LipsMeshB983K, cb.ExtrasSmr938); } catch (Exception e) { sb.AppendLine("  the game's lips mesh's twin: " + e.Message); }
                    try { MeshSay("inside", cb.InsideSmr936?.sharedMesh, cb.InsideSmr936); } catch (Exception e) { sb.AppendLine("  the game's inside: " + e.Message); }
                }
            }
            catch (Exception e) { sb.AppendLine("  the game's cut meshes can't be listed: " + e.Message); }
            int[] count = null;
            if (mesh != null && bones != null)
            {
                count = new int[bones.Length];
                var w = mesh.boneWeights;
                for (int i = 0; i < w.Length; i++) { int q = w[i].boneIndex0; if (q >= 0 && q < count.Length) count[q]++; }
            }
            foreach (var p in loose)
            {
                int i = cb != null ? cb.BoneOf(p.Rb) : -1;
                string bone = count != null && i >= 0 && i < count.Length ? (bones[i] == null ? $"bone {i} GONE" : $"bone {i} '{bones[i].name}' {((Vector3)bones[i].position - (Vector3)p.T.position).magnitude * 100f:0.0} cm from it") + $", {count[i]} points" : $"bone {i}";
                var bx = p.Shape != null && !p.Shape.WasCollected ? p.Shape.bounds : default;
                sb.AppendLine($"  {p.Name}: at ({p.T.position.x:0.00}, {p.T.position.y:0.00}, {p.T.position.z:0.00}), asleep {p.Rb.IsSleeping()}, kinematic {p.Rb.isKinematic}, collider {(p.Shape != null ? $"{p.Shape.enabled} {bx.size.x * 100f:0}x{bx.size.y * 100f:0}x{bx.size.z * 100f:0} cm round ({bx.center.x:0.00}, {bx.center.y:0.00}, {bx.center.z:0.00})" : "none")}; {bone}");
            }
            for (int i = 0; count != null && i < count.Length; i++)
                if (count[i] > 0 && (bones[i] == null || LooseAt(bones[i]) == null)) sb.AppendLine($"  bone {i} '{(bones[i] != null ? bones[i].name : "GONE")}' draws {count[i]} points and is no part's own");
            try { WriteEndsDrawn(sb, near); } catch (Exception e) { sb.AppendLine("  what of the game's is drawn at our cut ends can't be listed: " + e.Message); }
        }
        catch (Exception e) { sb.AppendLine("the nearest body can't be listed: " + e.Message); }
    }

    private string LooseStatus()
    {
        string s = $"left in the air: joints let go {looseFreed}, woken {looseWoken}, bones mended {looseBones}";
        looseFreed = looseWoken = looseBones = 0;
        return s;
    }
}