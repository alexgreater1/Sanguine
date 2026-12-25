using System;
using System.Collections.Generic;
using System.Text;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (120) Owner: "limbs that come off stretch weirdly for a moment", and "the shapes are still there on cutoff legs".
/// The stretch: holes of ours near a joint bent with the bone across it until that was 14-25 cm away (BendWound now lets go at once
/// of a piece that hangs on nothing holding the hole's own bone, RootOf). In case the game's own skin stretches too: for 1.2 s after
/// each arm, leg or hand torn off by us, every frame, the game's meshes of that body are skinned as drawn and the most stretched
/// triangle within 30 cm of the cut is logged (DebugLog: "... came off: the most stretched of the game's drawn skin ...").
/// The shapes: not to be found in the log (its skin near those cuts reads as each piece's own). A capture (F9) now lists, near each cut
/// end of ours, what of the game's is drawn there as it is now: mesh, part, bone, how many triangles, how far past our end.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class StretchWatch { public RagdollBody B; public int Id; public string Name; public Vector3 At; public float From, Until; public float Worst; public string What = "", How = "came off"; public int Frames; }
    private readonly List<StretchWatch> stretchWatches = new();
    private int stretchSaid;

    private void WatchStretch(RagdollBody b, int id, string name, Vector3 at, float now, string how = "came off")
    {
        if (!Settings.DebugLog.Value || stretchSaid >= 16 || stretchWatches.Count >= 3 || b == null) return;
        stretchWatches.Add(new StretchWatch { B = b, Id = id, Name = name, At = at, From = now, Until = now + (how == "came off" ? 1.2f : 2.5f), How = how });
    }

    private void UpdateStretchWatches(float now)
    {
        for (int i = stretchWatches.Count - 1; i >= 0; i--)
        {
            var w = stretchWatches[i];
            bool gone = w.B == null || w.B.WasCollected;
            if (!gone && now <= w.Until)
            {
                try { Stretched(w, now); } catch (Exception e) { w.What += $" (looking failed: {e.Message})"; w.Until = now - 0.001f; }
                continue;
            }
            stretchWatches.RemoveAt(i);
            if (gone) continue;
            stretchSaid++;
            string his = "?";
            try { var s = w.B.Skin; his = s == null ? "none" : $"'{s.name}' {(s.enabled && !s.forceRenderingOff ? "drawn" : "not drawn")}"; } catch { }
            Plugin.L.LogInfo(w.Worst >= 1.5f
                ? $"Sanguine: body {w.Id}'s {w.Name} {w.How}: the most stretched of the game's drawn skin within 30 cm of the cut over {now - w.From:0.0} s ({w.Frames} frames): {w.What}; his whole skin {his}"
                : $"Sanguine: body {w.Id}'s {w.Name} {w.How}: nothing of the game's drawn skin within 30 cm of the cut stretched over {now - w.From:0.0} s ({w.Frames} frames; at most {(w.What.Length > 0 ? w.What : "1x")}); his whole skin {his}");
        }
    }

    // one frame: every drawn mesh of the game's for him, skinned as it is now
    private void Stretched(StretchWatch w, float now)
    {
        w.Frames++;
        var b = w.B;
        void One(string label, SkinnedMeshRenderer r)
        {
            if (r == null || r.WasCollected || !r.enabled || r.forceRenderingOff) return;
            var m = r.sharedMesh;
            if (m == null || !DrawnNow(m, r, out int nv)) return;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s);
                int nt = tri != null ? tri.Length : 0;
                if (nt < 3) continue;
                ReadOut(tri, ref drT, nt);
                for (int i = 0; i + 2 < nt; i += 3)
                {
                    int a = drT[i], c = drT[i + 1], d = drT[i + 2];
                    if ((uint)a >= (uint)nv || (uint)c >= (uint)nv || (uint)d >= (uint)nv) continue;
                    Vector3 w0 = drWorld[a], w1 = drWorld[c], w2 = drWorld[d];
                    if (!IsFiniteV(w0) || !IsFiniteV(w1) || !IsFiniteV(w2)) continue;
                    if ((w0 - w.At).sqrMagnitude > 0.09f && (w1 - w.At).sqrMagnitude > 0.09f && (w2 - w.At).sqrMagnitude > 0.09f) continue;
                    float rest = Math.Max((drV[c] - drV[a]).magnitude, Math.Max((drV[d] - drV[c]).magnitude, (drV[a] - drV[d]).magnitude)) * drScale[a];
                    if (rest < 0.002f) continue;
                    float drawn = Math.Max((w1 - w0).magnitude, Math.Max((w2 - w1).magnitude, (w0 - w2).magnitude)), k = drawn / rest;
                    if (k <= w.Worst) continue;
                    w.Worst = k;
                    string shader = "?";
                    try { var ms = r.sharedMaterials; if (ms != null && s < ms.Length && ms[s] != null && ms[s].shader != null) shader = ms[s].shader.name; } catch { }
                    w.What = $"{k:0.0}x (a triangle {rest * 100f:0.0} cm across drawn {drawn * 100f:0.0} cm) in its {label} '{m.name}' part {s} ('{shader}'), on bones {BoneName(r, drW[a].I0)} / {BoneName(r, drW[c].I0)} / {BoneName(r, drW[d].I0)}, {(now - w.From) * 1000f:0} ms after the cut";
                }
            }
        }
        One("whole skin of him", b.Skin);
        var cb = HumanoidCut.Of(b);
        if (cb == null) return;
        try { One("cut mesh", cb.CutSmr); } catch { }
        try { One("second copy of its cut faces", cb.ExtrasSmr938); } catch { }
        try { One("inside", cb.InsideSmr936); } catch { }
    }
    private static string BoneName(SkinnedMeshRenderer r, int k)
    {
        try { var bs = r.bones; return bs != null && k >= 0 && k < bs.Length && bs[k] != null ? $"'{bs[k].name}'" : $"#{k}"; } catch { return $"#{k}"; }
    }

    // a mesh of the game's as it is drawn now: each point in the world (drWorld) and how much bigger the world is than its rest space there (drScale)
    private V3[] drV = new V3[0], drWorld = new V3[0];
    private float[] drScale = new float[0];
    private BoneW[] drW = new BoneW[0];
    private int[] drT = new int[0];
    private bool DrawnNow(Mesh m, SkinnedMeshRenderer by, out int nv)
    {
        nv = m.vertexCount;
        if (nv <= 0) return false;
        var bw = m.boneWeights;
        if (bw == null || bw.Length != nv) return false;
        ReadOut(m.vertices, ref drV, nv);
        ReadOut(bw, ref drW, nv);
        var bones = by.bones;
        var binds = m.bindposes;
        int nb = bones != null && binds != null ? Math.Min(bones.Length, binds.Length) : 0;
        if (nb == 0) return false;
        var M = new Pose3[nb];
        var ok = new bool[nb];
        var sc = new float[nb];
        for (int k = 0; k < nb; k++)
        {
            var t = bones[k];
            if (t == null) continue;
            M[k] = new Pose3(t.localToWorldMatrix * binds[k]);
            ok[k] = true;
            sc[k] = M[k].Way(new Vector3(1f, 0f, 0f)).magnitude;
        }
        if (drWorld.Length < nv) { drWorld = new V3[Math.Max(nv, drWorld.Length * 2)]; drScale = new float[drWorld.Length]; }
        for (int v = 0; v < nv; v++)
        {
            var w = drW[v];
            var p = drV[v];
            Vector3 r = default;
            float sum = 0f, s = 0f;
            Add(w.I0, w.W0); Add(w.I1, w.W1); Add(w.I2, w.W2); Add(w.I3, w.W3);
            drWorld[v] = sum > 1e-4f ? r * (1f / sum) : new Vector3(float.NaN, float.NaN, float.NaN);
            drScale[v] = sum > 1e-4f ? s / sum : 1f;
            void Add(int k, float wt) { if (wt <= 0f || k < 0 || k >= nb || !ok[k]) return; r += M[k].Point(p) * wt; s += sc[k] * wt; sum += wt; }
        }
        return true;
    }

    // for a capture: near each cut end of ours on him, what of the game's is drawn there now (by mesh, part and bone), and how far past our end
    private void WriteEndsDrawn(StringBuilder sb, RagdollBody b)
    {
        var ends = new List<(EndCover C, Vector3 P, Vector3 N)>();
        foreach (var c in covers)
        {
            if (c.Body != b.Pointer || c.Cut != null || !c.HasBind || c.Rim?.Bone == null || c.Rim.Bone.WasCollected) continue;
            var e = new Pose3(c.Rim.Bone.localToWorldMatrix * c.Bind);
            ends.Add((c, e.Point(c.P), Unit(e.Way(c.N))));
        }
        if (ends.Count == 0) { sb.AppendLine("  no cut ends of ours on him"); return; }
        var cb = HumanoidCut.Of(b);
        var meshes = new List<(string Label, SkinnedMeshRenderer R)> { ("whole skin of him", b.Skin) };
        if (cb != null)
        {
            try { meshes.Add(("cut mesh", cb.CutSmr)); } catch { }
            try { meshes.Add(("second copy of its cut faces", cb.ExtrasSmr938)); } catch { }
            try { meshes.Add(("inside", cb.InsideSmr936)); } catch { }
        }
        try { var tt = TornTissueOf(b, out string why); if (tt != null) meshes.Add(("torn skin (its lips and flaps)", tt)); else sb.AppendLine("  the game's torn skin of his: " + why); } catch { }
        Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object> rends = null;
        try { rends = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Renderer>()); } catch { }
        for (int ei = 0; ei < ends.Count; ei++)
        {
            var (c, wp, wn) = ends[ei];
            sb.AppendLine($"  cut end of ours {ei + 1} on '{c.Rim.Bone.name}' ({(c.Rim.Zone != null ? c.Rim.Zone.name : "?")}{(c.Partner != null ? ", the other side ours too" : "")}{(c.Apart ? ", apart" : "")}), its face reaching {c.R * 100f:0.0} cm; of the game's drawn within 15 cm of it:");
            int lines = 0;
            foreach (var (label, r) in meshes)
            {
                try
                {
                    if (r == null || r.WasCollected) continue;
                    var m = r.sharedMesh;
                    bool drawn = r.enabled && !r.forceRenderingOff;
                    if (m == null || !DrawnNow(m, r, out int nv)) continue;
                    var groups = new Dictionary<(int, int), (int N, int Past, int Stretched, float Lo, float Hi, float Far)>();
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var tri = m.GetTriangles(s);
                        int nt = tri != null ? tri.Length : 0;
                        if (nt < 3) continue;
                        ReadOut(tri, ref drT, nt);
                        for (int i = 0; i + 2 < nt; i += 3)
                        {
                            int a = drT[i], q = drT[i + 1], d = drT[i + 2];
                            if ((uint)a >= (uint)nv || (uint)q >= (uint)nv || (uint)d >= (uint)nv) continue;
                            Vector3 w0 = drWorld[a], w1 = drWorld[q], w2 = drWorld[d];
                            if (!IsFiniteV(w0) || !IsFiniteV(w1) || !IsFiniteV(w2)) continue;
                            var mid = (w0 + w1 + w2) * (1f / 3f) - wp;
                            float up = Dot(mid, wn), side = (mid - wn * up).magnitude;
                            if (MathF.Abs(up) > 0.15f || side > c.R + 0.08f) continue;
                            float rest = Math.Max((drV[q] - drV[a]).magnitude, Math.Max((drV[d] - drV[q]).magnitude, (drV[a] - drV[d]).magnitude)) * drScale[a];
                            float dr = Math.Max((w1 - w0).magnitude, Math.Max((w2 - w1).magnitude, (w0 - w2).magnitude));
                            var key = (s, drW[a].I0);
                            groups.TryGetValue(key, out var g);
                            if (g.N == 0) { g.Lo = 9f; g.Hi = -9f; }
                            g.N++;
                            if (up > 0.003f) g.Past++;
                            if (rest > 0.002f && dr > rest * 1.8f) g.Stretched++;
                            g.Lo = Math.Min(g.Lo, up); g.Hi = Math.Max(g.Hi, up); g.Far = Math.Max(g.Far, side);
                            groups[key] = g;
                        }
                    }
                    if (groups.Count == 0) continue;
                    Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> ms = null;
                    try { ms = r.sharedMaterials; } catch { }
                    foreach (var kv in groups)
                    {
                        if (lines++ > 40) break;
                        var (s, bone) = kv.Key;
                        var g = kv.Value;
                        string shader = ms != null && s < ms.Length && ms[s] != null && ms[s].shader != null ? ms[s].shader.name : "?";
                        sb.AppendLine($"    {label} '{m.name}' ({(drawn ? "drawn" : "NOT drawn")}) part {s} ('{shader}') on bone {BoneName(r, bone)}: {g.N} triangles, {g.Lo * 100f:0.0} to {g.Hi * 100f:0.0} cm off our end (past it {g.Past}), out to {g.Far * 100f:0.0} cm from its middle, stretched {g.Stretched}");
                    }
                }
                catch (Exception e) { sb.AppendLine($"    {label}: can't be looked at: {e.Message}"); }
            }
            if (lines == 0) sb.AppendLine("    nothing");
            // every renderer at all whose box comes within its face's reach + 8 cm of it (ours too: their shaders are Hidden/CarlFlow/...)
            if (rends == null) continue;
            int near = 0;
            for (int i = 0; i < rends.Length && near < 40; i++)
            {
                try
                {
                    var o = rends[i];
                    if (o == null) continue;
                    var r = new Renderer(o.Pointer);
                    if (r.gameObject == null || !r.gameObject.activeInHierarchy) continue;
                    var bb = r.bounds;
                    Vector3 lo = bb.min, hi = bb.max;
                    var q = new Vector3(Math.Clamp(wp.x, lo.x, hi.x), Math.Clamp(wp.y, lo.y, hi.y), Math.Clamp(wp.z, lo.z, hi.z));
                    if ((q - wp).magnitude > c.R + 0.08f) continue;
                    Vector3 mid = bb.center;
                    string path = r.gameObject.name;
                    var tp = r.transform.parent;
                    for (int k = 0; tp != null && k < 4; k++, tp = tp.parent) path = tp.name + "/" + path;
                    string shaders = "";
                    try { var ms = r.sharedMaterials; for (int k = 0; ms != null && k < ms.Length && k < 4; k++) shaders += (k > 0 ? ", " : "") + (ms[k] != null && ms[k].shader != null ? $"'{ms[k].shader.name}' {ms[k].renderQueue}" : "none"); } catch { }
                    string kind = "?";
                    try { kind = r.GetIl2CppType().Name; } catch { }
                    near++;
                    sb.AppendLine($"    renderer '{path}' ({kind}, {(r.enabled && !r.forceRenderingOff ? "drawn" : "NOT drawn")}, layer {r.gameObject.layer}): {shaders}; its box {(hi - lo).x * 100f:0} x {(hi - lo).y * 100f:0} x {(hi - lo).z * 100f:0} cm, middle {Dot(mid - wp, wn) * 100f:0.0} cm off our end");
                }
                catch { }
            }
        }
    }
}
