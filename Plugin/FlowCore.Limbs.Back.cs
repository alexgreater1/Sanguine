using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (177) His own skin under the game's behind every cut or torn end of an arm, a leg, his neck and his trunk (SkinBack.cs):
/// what the game's big triangles leave open there is closed by it. An object of its own beside the end's (TornRim.Back),
/// drawn with the same material as our torn skin, so it has his colour, his pallor and the game's blood on it.
/// It goes with the end's bone and the others his skin there goes with (worked out here, not in the shader), is dented as the game dents him, and is cut off where he is cut again.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SkinSleeve
    {
        public SkinBack S;                                   // (in the rest space of the game's cut mesh)
        public Matrix4x4 ToBody;                             // .. from there to his skin's bind space
        public Matrix4x4[] Binds; public int[] Chains;       // his skin's bones as they were read
        public OtherBone[] Others; public bool Bends;
        public GameObject Go; public Mesh Mesh; public MeshRenderer Mr;
        public long Sig = -1; public float LookAt; public float[] Dent;
        public Vector3[] Cp, Cn, V, N; public float[] Cw;    // the game's points there (in the end's bone's space), how much each goes with Others; ours as last worked out
        public Il2CppStructArray<UnityEngine.Vector3> Vil, Nil;
    }
    private int sleevesSL, sleevesBentSL, sleeveLogs, sleeveErrors, sleevesTrimmedSL, sleevesNoneSL;
    private double sleeveMs;

    // his skin's bones for the end on `piece`: 0 goes with it (its own, or on what came off), 1 on its own way, 2 another limb's
    private int[] SleeveKinds(RagdollBody b, HisGrip his, Transform end, Transform piece, int chain, bool trunk)
    {
        var bones = b.Skin != null ? b.Skin.bones : null;
        var k = new int[his.Binds.Length];
        for (int i = 0; i < k.Length; i++)
        {
            var t = bones != null && i < bones.Length ? bones[i] : null;
            int ch = i < his.Chains.Length ? his.Chains[i] : -1;
            if (t == null) continue;
            if (ch > 0 && ch != chain)
            {
                string nm = t.name;
                bool arm = nm.IndexOf("arm", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!trunk || arm) { k[i] = 2; continue; }
            }
            if (t.Pointer == end.Pointer || t.Pointer == piece.Pointer || (goneParts.Count > 0 && IsAway(t)) || ApartFrom(b, t, piece)) continue;
            k[i] = 1;
        }
        return k;
    }

    // his other ends of ours that bound the same piece (in the rest space): each faces away from this one's middle
    private List<SkinBack.Cut> SleeveCuts(RagdollBody b, int id, int chain, Vector3 mid, float deep)
    {
        List<SkinBack.Cut> l = null;
        foreach (var q in rims)
        {
            if (q.Id != id || q.Body != b.Pointer || q.Zone == null || q.Wound || q.BoneOut || q.JawPiece || q.Zone.WasCollected || HumanoidTissue.ChainOf(q.Zone) != chain) continue;
            RestPlane(q, out var p, out var n);
            if (Dot(mid - p, n) > -0.005f || (mid - p).magnitude > deep + 0.12f) continue;
            (l ??= new()).Add(new SkinBack.Cut { P = p, N = n });
        }
        return l;
    }
    private static void RestPlane(TornRim r, out Vector3 p, out Vector3 n)
    {
        var back = new Pose3(r.Bind.inverse);
        p = back.Point(r.At); n = Unit(back.Way(r.Out));
    }

    private static SkinBack.Hold[] HoldsOf(List<BoneHold> g)
    {
        var h = new SkinBack.Hold[g.Count];
        for (int i = 0; i < h.Length; i++) { var q = g[i]; h[i] = new SkinBack.Hold { A = q.A, B = q.B, C = q.C, D = q.D, Wa = q.Wa, Wb = q.Wb, Wc = q.Wc, Wd = q.Wd }; }
        return h;
    }

    // (the end's rim is made: its skin behind it)
    private void MakeSleeve(TornRim r, SkinSleeve s, float now)
    {
        if (s?.S == null || r.Bone == null) { sleevesNoneSL++; return; }
        try
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            r.Back = s;
            var bones = r.Of.Skin != null ? r.Of.Skin.bones : null;
            var back = s.ToBody * r.Bind.inverse;            // the end's bone -> his skin's bind space
            var to = new Pose3(r.Bind);
            s.Others = new OtherBone[s.S.Others.Length];
            for (int i = 0; i < s.Others.Length; i++)
            {
                int q = s.S.Others[i];
                var t = bones != null && q < bones.Length ? bones[q] : null;
                s.Others[i] = new OtherBone { T = t, Bind = s.Binds[q] * back, Seam = to.Point(s.S.Seams[i]), Joined = true };
            }
            s.Go = new GameObject("CarlFlowTornBack");
            s.Go.transform.SetParent(organRoot.transform, false);
            var mf = new MeshFilter(s.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            s.Mr = new MeshRenderer(s.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            s.Mesh = new Mesh { name = "CarlFlowTornBack", hideFlags = HideFlags.HideAndDontSave };
            int n = s.S.P.Count;
            var uv = new Il2CppStructArray<UnityEngine.Vector2>(n);
            var uv2 = new Il2CppStructArray<UnityEngine.Vector2>(n);
            var u0 = new Vector2[n]; var u1 = new Vector2[n];
            for (int i = 0; i < n; i++) { u0[i] = new Vector2(0f, 0.05f); u1[i] = new Vector2(0f, 1f); }
            int cn = s.S.Corners.Count;
            s.Cp = new Vector3[cn]; s.Cn = new Vector3[cn]; s.Cw = new float[cn * Math.Max(1, s.Others.Length)];
            for (int i = 0; i < cn; i++)
            {
                var c = s.S.Corners[i];
                s.Cp[i] = to.Point(c.P); s.Cn[i] = Unit(to.Way(c.N));
                for (int k = 0; k < s.Others.Length; k++) s.Cw[i * s.Others.Length + k] = c.H.Of(s.S.Others[k]);
            }
            s.Vil = new Il2CppStructArray<UnityEngine.Vector3>(n); s.Nil = new Il2CppStructArray<UnityEngine.Vector3>(n);
            s.V = new Vector3[n]; s.N = new Vector3[n];
            BendBones(r, s.Others, ref s.Bends);
            s.Sig = -1;
            Dents(r, s, now);
            SleevePoints(r, s);
            CopyIn(u0, uv, n); CopyIn(u1, uv2, n);
            s.Mesh.uv = uv; s.Mesh.uv2 = uv2;
            InTangents(s.Mesh, s.S.Sk, new List<float>(new float[n]));
            SleeveTris(s);
            mf.sharedMesh = s.Mesh;
            s.Mr.sharedMaterial = tornMat;
            s.Mr.shadowCastingMode = ShadowCastingMode.Off;
            s.Mr.receiveShadows = true;
            s.Mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            MatchHisLight(s.Mr, r.Of);
            s.Go.layer = r.Bone.gameObject.layer;
            s.Go.transform.localScale = r.Bone.lossyScale;
            s.Go.transform.SetPositionAndRotation(r.Bone.position, r.Bone.rotation);
            s.LookAt = now + 0.15f;
            sleevesSL++;
            // (cut through the skin another end carries back: that one's is cut off here)
            RestPlane(r, out var p0, out var n0);
            int chain = HumanoidTissue.ChainOf(r.Zone);
            foreach (var q in rims)
            {
                if (q == r || q.Back == null || q.Id != r.Id || q.Body != r.Body || q.Zone == null || q.Zone.WasCollected || HumanoidTissue.ChainOf(q.Zone) != chain) continue;
                RestPlane(q, out var p1, out _);
                if (Dot(p1 - p0, n0) > -0.005f || (p1 - p0).magnitude > 0.35f) continue;
                int had = q.Back.S.T.Count;
                bool left = q.Back.S.Trim(p0, n0);
                if (q.Back.S.T.Count == had) continue;
                sleevesTrimmedSL++;
                if (left) SleeveTris(q.Back); else DropSleeve(q);
            }
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            sleeveMs = Math.Max(sleeveMs, ms);
            if (Settings.DebugLog.Value && sleeveLogs++ < 24)
            {
                string with = "";
                foreach (var q in s.Others) with += (with.Length > 0 ? ", " : "") + (q.T != null ? q.T.name : "a bone that is gone");
                float most = 0f;
                foreach (float d in s.Dent) most = Math.Max(most, d);
                Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {r.Zone.name}: his own skin laid under the game's behind our end on '{r.Bone.name}': {n} points, {s.S.T.Count / 3} triangles, bends with {(with.Length > 0 ? with : "nothing else")}, dented at most {most * 100f:0.0} cm, {ms:0.0} ms");
            }
        }
        catch (Exception e)
        {
            DropSleeve(r);
            if (sleeveErrors++ < 3) Plugin.L.LogWarning($"Sanguine: his skin behind a cut can't be laid: {e}");
        }
    }

    // how deep the game dents him at each of its points
    private bool Dents(TornRim r, SkinSleeve s, float now)
    {
        long sig = LimbSig(r.Of, r.Id, r.Zone.Index);
        bool pressed = PressedLately(r.Id, now, 2.5f);
        if (sig == s.Sig && !pressed && s.Dent != null) return false;
        s.Sig = sig;
        var t = HumanoidTissue.Of(r.Of);
        int n = s.S.P.Count, own = HumanoidTissue.ChainOf(r.Zone);
        bool other = s.Dent == null;
        s.Dent ??= new float[n];
        for (int i = 0; i < n; i++)
        {
            float d = 0f;
            int m = s.S.Main[i], ch = m >= 0 && m < s.Chains.Length && s.Chains[m] >= 0 ? s.Chains[m] : own;
            try { if (t != null) d = t.DrawnAtRest60(ch, s.S.P[i]); } catch { }
            d = float.IsFinite(d) ? Math.Clamp(d, 0f, 0.2f) : 0f;
            if (MathF.Abs(d - s.Dent[i]) > 0.0008f) other = true;
            s.Dent[i] = d;
        }
        return other;
    }
    // where it all is now, in the end's bone's space: the game's own points moved by their bones, ours between them
    private void SleevePoints(TornRim r, SkinSleeve s)
    {
        int m = s.Others.Length;
        s.S.Posed(i =>
        {
            Vector3 p = s.Cp[i], n = s.Cn[i], q = default, w = default;
            float own = 1f;
            for (int k = 0; k < m; k++)
            {
                float f = s.Cw[i * m + k];
                if (f <= 0f) continue;
                var o = s.Others[k];
                own -= f;
                q += new Vector3(o.A.x * p.x + o.A.y * p.y + o.A.z * p.z + o.A.w, o.B.x * p.x + o.B.y * p.y + o.B.z * p.z + o.B.w, o.C.x * p.x + o.C.y * p.y + o.C.z * p.z + o.C.w) * f;
                w += new Vector3(o.A.x * n.x + o.A.y * n.y + o.A.z * n.z, o.B.x * n.x + o.B.y * n.y + o.B.z * n.z, o.C.x * n.x + o.C.y * n.y + o.C.z * n.z) * f;
            }
            return (q + p * own, w + n * own);
        }, s.Dent, s.V, s.N);
        RawArraysOk(s.Vil);
        CopyIn(s.V, s.Vil, s.V.Length); CopyIn(s.N, s.Nil, s.N.Length);
        s.Mesh.vertices = s.Vil; s.Mesh.normals = s.Nil;
        sleevesBentSL++;
    }
    private static void SleeveTris(SkinSleeve s)
    {
        // (where the game shows a deep wound, none of it: it would only stand in it)
        var keep = new List<int>(s.S.T.Count);
        for (int i = 0; i + 2 < s.S.T.Count; i += 3)
        {
            int a = s.S.T[i], b = s.S.T[i + 1], c = s.S.T[i + 2];
            if (Math.Max(s.Dent[a], Math.Max(s.Dent[b], s.Dent[c])) > 0.030f) continue;
            keep.Add(a); keep.Add(b); keep.Add(c);
        }
        var tri = new Il2CppStructArray<int>(keep.Count);
        CopyIn(keep.ToArray(), tri, keep.Count);
        s.Mesh.triangles = tri;
        s.Mesh.RecalculateBounds();
        var bx = s.Mesh.bounds;
        s.Mesh.bounds = new Bounds(bx.center, (Vector3)bx.size + new Vector3(0.5f, 0.5f, 0.5f));
    }

    private void StepSleeve(TornRim r, bool show, float now)
    {
        var s = r.Back;
        if (s.Go == null) { r.Back = null; return; }
        if (s.Go.activeSelf != show) s.Go.SetActive(show);
        if (!show) return;
        s.Go.transform.SetPositionAndRotation(r.Bone.position, r.Bone.rotation);
        bool changed = BendBones(r, s.Others, ref s.Bends);
        if (now >= s.LookAt || now < s.LookAt - 1f)
        {
            s.LookAt = now + 0.35f;
            if (Dents(r, s, now)) { SleevePoints(r, s); SleeveTris(s); }
            else if (changed) SleevePoints(r, s);
        }
        else if (changed) SleevePoints(r, s);
    }

    // drawn as our torn skin is, but not pressed onto what the end lies on (his own skin isn't either)
    private void SleeveLook(TornRim r)
    {
        var s = r.Back;
        if (s?.Mr == null) return;
        tornBlock ??= new MaterialPropertyBlock();
        tornBlock.Clear();
        tornBlock.SetVector(Id("_TornS"), new Vector4(r.Seed, 100f, r.Born, 0f));
        tornBlock.SetVector(Id("_TornSkin"), new Vector4(r.Skin.r, r.Skin.g, r.Skin.b, 1f));
        tornBlock.SetVector(Id("_TornSwing"), new Vector4(0f, 0f, 0f, 0f));
        RimBlock(r);
        bool film = r.Mapped && r.Film != null && !r.Film.WasCollected && r.Char < 0.5f;
        tornBlock.SetVector(Id("_TornWet"), new Vector4(r.Soak, film ? 1f : 0f, 0f, r.SpotCount));
        s.Mr.SetPropertyBlock(tornBlock);
    }

    private static void DropSleeve(TornRim r)
    {
        var s = r.Back;
        r.Back = null;
        if (s == null) return;
        if (s.Go != null) UnityEngine.Object.Destroy(s.Go);
        if (s.Mesh != null) UnityEngine.Object.Destroy(s.Mesh);
    }
    private string SleeveStatus()
    {
        int n = 0;
        foreach (var r in rims) if (r.Back != null) n++;
        string t = $"his own skin laid behind cut ends {sleevesSL} (now {n}, cut off by later cuts {sleevesTrimmedSL}, none to be had {sleevesNoneSL}, bent or dented anew {sleevesBentSL}x, longest {sleeveMs:0.0} ms)";
        sleevesBentSL = sleevesSL = sleevesTrimmedSL = sleevesNoneSL = 0; sleeveMs = 0;
        return t;
    }
}
