using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (172) The surgeon's liquid nitrogen (owner's pick: "freeze and shatter"). Sprayed on a part of him it grows white from there on (Cold; drawn by
/// one more material on his skin, CarlFlowFrost.shader, as the blood settling in the dead is: FlowCore.Livor.cs; on somebody cut the game draws the
/// cut parts' skin with another mesh, which gets a second renderer of ours). Frozen solid after ~3 s: it bleeds no more, and the next hard thing that
/// meets it breaks it: any new wound, a blow, a fall, any of the surgeon's tools or its claw. A limb: the frozen stretch is gone, in angular pieces
/// (IceShards.cs, chunk kind 6) that skitter over the floor and thaw into meat; what hung on it below falls off whole, both with cut ends of ours. His
/// head: all of it but his neck. His trunk: a hole broken into him. Left alone it thaws after ~40 s.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Cold
    {
        public RagdollBody B; public IntPtr Body; public int Id; public HitZone Z; public Rigidbody Rb;
        public Vector3 At;                                   // where it was sprayed first (its own space): the frost grows out from there
        public Vector3 A, C; public float R;                 // its two ends (its own space), how thick it is
        public float K, LastAt, SolidAt = -1f, FogAt, SayAt; public Vector3 V; public bool HasV, Bone;
        public Task<List<IceShards.Shard>> Shards;
        public bool Trunk, Head;
    }
    private sealed class FrostSkin { public RagdollBody B; public Material Mat, None; public SkinnedMeshRenderer Smr, Copy; public IntPtr CopyOf, MeshOf; public GameObject Go; }
    private readonly List<Cold> colds = new();
    private readonly Dictionary<IntPtr, FrostSkin> frostSkins = new();
    private Shader frostShader;
    private bool frostBroken;
    private int frostErrors, frostLogs, frFrozenSL, frShatteredSL, frShardsSL, frThawedSL, sgColds;
    private float frHissAt, frCreakAt, frDue;
    private static readonly string[] frA = { "_FrA0", "_FrA1", "_FrA2", "_FrA3", "_FrA4", "_FrA5", "_FrA6", "_FrA7" }, frB = { "_FrB0", "_FrB1", "_FrB2", "_FrB3", "_FrB4", "_FrB5", "_FrB6", "_FrB7" };

    private Cold ColdOf(Rigidbody rb) { if (rb != null) foreach (var c in colds) if (c.Rb != null && c.Rb.Pointer == rb.Pointer) return c; return null; }

    // ---------------------------------------------------------------- sprayed on
    private void ChillAt(RagdollBody b, HitZone z, Rigidbody rb, Vector3 p, float dt, float now)
    {
        if (frostBroken || b == null || z == null || rb == null || rb.WasCollected || IsAway(rb.transform)) return;
        var c = ColdOf(rb);
        if (c == null)
        {
            if (colds.Count >= 24) return;
            var region = RegionOf(z);
            c = new Cold { B = b, Body = b.Pointer, Id = b.Id, Z = z, Rb = rb, At = rb.transform.InverseTransformPoint(p), Trunk = Trunkish(region), Head = region == BodyRegion.Head, Bone = region is not (BodyRegion.Pelvis) };
            if (!Measure(c)) return;
            colds.Add(c);
        }
        c.LastAt = now;
        if (c.SolidAt >= 0f) return;
        c.K = Math.Min(1f, c.K + dt / (c.Trunk ? 4.2f : 2.8f));
        if (now >= frCreakAt) { frCreakAt = now + 0.75f + 0.4f * Rand(); HazSound(HazardSound.Creak, p, 0.10f + 0.16f * c.K, 10f, 1.05f + 0.25f * Rand()); }
        if (c.K < 1f) return;
        c.SolidAt = now;
        c.HasV = false;
        frFrozenSL++;
        // (his blood in it frozen as well)
        CloseGame(b, z, rb, now, true);
        foreach (var r in rims) if (r.Id == b.Id && r.Body == b.Pointer && !r.Burn && r.Bone != null && r.Bone.Pointer == rb.transform.Pointer) { r.Ice = 1f; r.Redo = true; if (!r.Seared) { CloseRim(r, r.Char, now); r.Ice = 1f; } }
        // its pieces, made beside the game while it waits to be hit
        float half = (c.C - c.A).magnitude * 0.5f, thick = c.R;
        int seed = rng.Next(1 << 20);
        bool bone = c.Bone, ball = c.Trunk || c.Head;
        c.Shards = Task.Run(() => ball ? IceShards.Break(c.Head ? 0.085f : 0.062f, c.Head ? 0.085f : 0.062f, 0f, bone, c.Head ? 22 : 14, seed) : IceShards.Break(thick * 0.95f, thick, Math.Max(half - 0.03f, 0.03f), bone, Math.Clamp((int)(half * 150f), 9, 20), seed));
        SgNote("Frozen solid. Now hit it with something", 2.6f);
        if (Settings.DebugLog.Value && frostLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {z.name} frozen solid ({half * 200f:0} cm long, {thick * 200f:0} thick)");
    }
    // its ends and how thick it is, off its collider
    private bool Measure(Cold c)
    {
        Collider sh = null;
        foreach (var (z, rb, s, _) in PartsOwn(c.B)) if (rb.Pointer == c.Rb.Pointer) { sh = s; break; }
        if (sh == null) return false;
        Vector3 com = c.Rb.worldCenterOfMass, ax = Unit((Vector3)(c.Rb.rotation * UnityEngine.Vector3.up));
        Vector3 a = sh.ClosestPoint(com - ax * 0.8f), e = sh.ClosestPoint(com + ax * 0.8f);
        a = com + ax * Dot(a - com, ax); e = com + ax * Dot(e - com, ax);
        var side = Unit(Cross(ax, MathF.Abs(ax.y) > 0.8f ? new Vector3(1f, 0f, 0f) : SgUp));
        float r = 0f;
        for (int i = 0; i < 4; i++) { var d = i < 2 ? side : Cross(ax, side); if ((i & 1) == 1) d *= -1f; r += ((Vector3)sh.ClosestPoint(com + d * 0.8f) - com).magnitude * 0.25f; }
        var t = c.Rb.transform;
        c.R = Math.Clamp(r, 0.02f, c.Trunk ? 0.19f : 0.12f);
        c.A = t.InverseTransformPoint(a); c.C = t.InverseTransformPoint(e);
        return IsFiniteV(c.A) && IsFiniteV(c.C) && (e - a).magnitude > 0.02f;
    }

    // ---------------------------------------------------------------- each frame
    private void UpdateFrost(float dt, float now)
    {
        if (frostBroken || (colds.Count == 0 && frostSkins.Count == 0)) return;
        try
        {
            for (int i = colds.Count - 1; i >= 0; i--)
            {
                if (i >= colds.Count) continue;
                var c = colds[i];
                if (c.B == null || c.B.WasCollected || c.B.Id != c.Id || c.Rb == null || c.Rb.WasCollected || IsAway(c.Rb.transform)) { colds.RemoveAt(i); continue; }
                bool solid = c.SolidAt >= 0f;
                if (solid && now - c.LastAt > 40f) { c.K -= dt / 9f; if (c.K < 0.8f) { c.SolidAt = -1f; Thawed(c); } }
                else if (!solid && now - c.LastAt > 2.5f) c.K -= dt / 9f;
                if (c.K <= 0f) { colds.RemoveAt(i); continue; }
                // fog falling off it
                if (now >= c.FogAt)
                {
                    c.FogAt = now + (0.10f + 0.10f * Rand()) / Math.Max(0.3f, c.K);
                    Vector3 p = c.Rb.transform.TransformPoint(Vector3.Lerp(c.A, c.C, Rand()));
                    p += RandomDir() * (c.R * 0.9f);
                    ColdFog(p, RandomDir() * 0.05f, 1.2f + 1.0f * Rand(), 0.016f + 0.014f * Rand());
                }
                if (!solid) continue;
                // it meets something hard: its speed changes all at once
                Vector3 v = c.Rb.linearVelocity;
                if (c.HasV && dt > 0f && (v - c.V).magnitude is > 2.6f and < 60f && now - c.SolidAt > 0.25f && c.V.magnitude > v.magnitude) { Shatter(c, c.Rb.worldCenterOfMass, Unit(c.V), "striking something", now); continue; }
                c.V = v; c.HasV = true;
            }
            foreach (var kv in frostSkins) if (!colds.Exists(q => q.Body == kv.Key)) { DropFrostSkin(kv.Value); frostGone.Add(kv.Key); }
            foreach (var k in frostGone) frostSkins.Remove(k);
            frostGone.Clear();
            foreach (var c in colds) if (!frostSkins.ContainsKey(c.Body)) frostSkins[c.Body] = new FrostSkin { B = c.B };
            foreach (var kv in frostSkins) ShowFrost(kv.Value);
        }
        catch (Exception e)
        {
            if (++frostErrors < 4) { Plugin.L.LogWarning($"Sanguine: frozen parts: {(frostErrors == 1 ? e.ToString() : e.Message)}"); return; }
            frostBroken = true;
            foreach (var kv in frostSkins) DropFrostSkin(kv.Value);
            frostSkins.Clear(); colds.Clear();
            Plugin.L.LogWarning("Sanguine: freezing switched off (it failed)");
        }
    }
    private readonly List<IntPtr> frostGone = new();
    private void Thawed(Cold c)
    {
        frThawedSL++;
        foreach (var r in rims) if (r.Ice > 0f && r.Id == c.Id && r.Body == c.Body && r.Bone != null && r.Bone.Pointer == c.Rb.transform.Pointer) { r.Ice = 0f; r.Redo = true; }
    }
    private void ClearFrost()
    {
        foreach (var kv in frostSkins) DropFrostSkin(kv.Value);
        frostSkins.Clear(); colds.Clear();
    }

    // the material on his skin, and where he is frozen
    private void ShowFrost(FrostSkin f)
    {
        if (frostShader == null || f.B == null || f.B.WasCollected) return;
        var smr = f.B.Skin;
        if (smr == null) return;
        f.Mat ??= new Material(frostShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2499 };
        if (f.Smr == null || f.Smr.WasCollected || f.Smr.Pointer != smr.Pointer || !HasMat(smr, f.Mat))
        {
            if (f.Smr != null && !f.Smr.WasCollected && f.Smr.Pointer != smr.Pointer) RemoveMat(f.Smr, f.Mat);
            if (!HasMat(smr, f.Mat)) AddMat(smr, f.Mat);
            f.Smr = smr;
        }
        try { FrostCopy(f, smr); } catch (Exception e) { if (frostErrors++ == 0) Plugin.L.LogWarning($"Sanguine: frost on somebody cut: {e.Message}"); }
        // ---- where
        int n = 0;
        Vector3 mid = default;
        foreach (var c in colds)
        {
            if (c.Body != f.B.Pointer || n >= 8) continue;
            var t = c.Rb.transform;
            float k = Math.Clamp(c.K * 1.15f, 0f, 1f);
            Vector3 a = t.TransformPoint(Vector3.Lerp(c.At, c.A, k)), e = t.TransformPoint(Vector3.Lerp(c.At, c.C, k));
            f.Mat.SetVector(Id(frA[n]), new Vector4(a.x, a.y, a.z, c.R * (0.35f + 0.85f * k)));
            f.Mat.SetVector(Id(frB[n]), new Vector4(e.x, e.y, e.z, 0.15f + 0.85f * k));
            mid = (a + e) * 0.5f;
            n++;
        }
        for (; n < 8; n++) { f.Mat.SetVector(Id(frA[n]), default(UnityEngine.Vector4)); f.Mat.SetVector(Id(frB[n]), default(UnityEngine.Vector4)); }
        var pelvis = f.B.Pelvis;
        var m = pelvis != null ? pelvis.transform.worldToLocalMatrix : Matrix4x4.identity;
        f.Mat.SetVector(Id("_FrX"), new UnityEngine.Vector4(m.m00, m.m01, m.m02, m.m03));
        f.Mat.SetVector(Id("_FrY"), new UnityEngine.Vector4(m.m10, m.m11, m.m12, m.m13));
        f.Mat.SetVector(Id("_FrZ"), new UnityEngine.Vector4(m.m20, m.m21, m.m22, m.m23));
        LampLit lit = default;
        if (lamps.Count > 0) try { Relight(mid, SgUp, ref lit); } catch { }
        f.Mat.SetVector(Id("_FrL"), lit.Rgb);
    }
    // somebody cut: the game draws the parts it cut with a mesh of their own; that one once more, only the frost on its skin
    private void FrostCopy(FrostSkin f, SkinnedMeshRenderer skin)
    {
        var cut = HumanoidCut.Of(f.B)?.CutSmr;
        bool on = cut != null && !cut.WasCollected && cut.Pointer != skin.Pointer && cut.enabled && cut.gameObject.activeInHierarchy && cut.sharedMesh != null;
        if (!on) { if (f.Go != null && f.Go.activeSelf) f.Go.SetActive(false); return; }
        if (f.Go == null)
        {
            f.Go = new GameObject("Sanguine frost");
            f.Copy = new SkinnedMeshRenderer(f.Go.AddComponent(Il2CppType.Of<SkinnedMeshRenderer>()).Pointer);
            f.Copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            f.Copy.updateWhenOffscreen = true;
        }
        if (!f.Go.activeSelf) f.Go.SetActive(true);
        var mesh = cut.sharedMesh;
        if (f.CopyOf == cut.Pointer && f.MeshOf == mesh.Pointer) return;
        f.CopyOf = cut.Pointer; f.MeshOf = mesh.Pointer;
        f.Go.layer = cut.gameObject.layer;
        f.Go.transform.SetPositionAndRotation(cut.transform.position, cut.transform.rotation);
        f.Copy.sharedMesh = mesh;
        f.Copy.bones = cut.bones;
        f.Copy.rootBone = cut.rootBone;
        f.Copy.lightProbeUsage = cut.lightProbeUsage;
        // (its other parts, the cut faces: a frost that is nowhere)
        f.None ??= new Material(frostShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2499 };
        var was = cut.sharedMaterials;
        int n = Math.Min(was != null ? was.Length : 0, mesh.subMeshCount);
        var to = new Il2CppReferenceArray<Material>(n);
        for (int i = 0; i < n; i++)
        {
            string name = was[i] != null && was[i].shader != null ? was[i].shader.name : "";
            bool his = name.IndexOf("SkinDeform", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("Inside", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("Blood", StringComparison.OrdinalIgnoreCase) < 0;
            to[i] = his ? f.Mat : f.None;
        }
        f.Copy.sharedMaterials = to;
    }
    private static void DropFrostSkin(FrostSkin f)
    {
        try { if (f.Smr != null && !f.Smr.WasCollected && f.Mat != null) RemoveMat(f.Smr, f.Mat); } catch { }
        try { if (f.Go != null) Object.Destroy(f.Go); } catch { }
        try { if (f.Mat != null) Object.Destroy(f.Mat); if (f.None != null) Object.Destroy(f.None); } catch { }
        f.Smr = f.Copy = null; f.Mat = f.None = null; f.Go = null;
    }

    // ---------------------------------------------------------------- hit
    // one of the surgeon's tools, or its claw, on him there
    private bool FrozenTouch(HitZone z, Vector3 at, string what, float now)
    {
        if (colds.Count == 0 || tbMan == null || z == null) return false;
        foreach (var c in colds)
            if (c.SolidAt >= 0f && c.Body == tbMan.Pointer && c.Z.Pointer == z.Pointer && now - c.SolidAt > 0.4f) { Shatter(c, at, SgDown, "a touch of the " + what.ToLower(), now); return true; }
        return false;
    }
    // (LookForWoundsOn) new wounds of his: those on a frozen part break it, and are gone with it
    private void FrozenWounds(RagdollBody b, float now)
    {
        for (int k = colds.Count - 1; k >= 0; k--)
        {
            if (k >= colds.Count) continue;
            var c = colds[k];
            if (c.SolidAt < 0f || c.Body != b.Pointer) continue;
            bool hit = false; Vector3 at = default, way = default; float most = 0f;
            for (int i = burstBuf.Count - 1; i >= 0; i--)
            {
                var w = burstBuf[i];
                if (w.Zone == null || w.Zone.Pointer != c.Z.Pointer) continue;
                // (a frozen piece and the rest of the same part: the one that is nearest)
                Vector3 lp = c.Rb.transform.InverseTransformPoint(w.P);
                if (ToSegment(lp, c.A, c.C) > c.R * 1.8f + 0.03f) continue;
                hit = true;
                if (w.Cc >= most) { most = w.Cc; at = w.P; way = w.In; }
                burstBuf.RemoveAt(i);
                if (i < bladeBuf.Count) bladeBuf.RemoveAt(i);
            }
            if (hit) Shatter(c, at, way.sqrMagnitude > 0.1f ? Unit(way) : RandomDir(), "a hit", now);
        }
    }
    // (BodyStruck) a blow
    private bool FrozenBlow(IntPtr zone, Vector3 at, Vector3 into, float j, float now)
    {
        if (j < 12f) return false;
        foreach (var c in colds) if (c.SolidAt >= 0f && c.Z.Pointer == zone) { Shatter(c, at, into, "a blow", now); return true; }
        return false;
    }

    private void Shatter(Cold c, Vector3 at, Vector3 dir, string why, float now)
    {
        colds.Remove(c);
        Thawed(c); frThawedSL--;
        var b = c.B; var z = c.Z; var rb = c.Rb;
        if (b == null || b.WasCollected || rb == null || rb.WasCollected) return;
        frShatteredSL++;
        Vector3 com = rb.worldCenterOfMass, vel = rb.linearVelocity;
        HazSound(HazardSound.Shatter, at, 0.75f, 22f, 0.9f + 0.2f * Rand());
        GoreSound(GoreMix.Kind.Crunch, at, 0.5f, 1.25f);
        for (int i = 0; i < 26; i++) ColdFog(com + RandomDir() * (c.R * 1.2f), RandomDir() * (0.5f + 0.7f * Rand()), 0.8f + 0.9f * Rand(), 0.022f + 0.025f * Rand());
        string how;
        Vector3 up = Unit((Vector3)(rb.rotation * UnityEngine.Vector3.up));
        Quaternion turn = rb.rotation;
        if (c.Head) how = ShatterHead(c, at, dir, now);
        else if (c.Trunk)
        {
            Vector3 n = Unit(dir * -1f);
            var t = HumanoidTissue.Of(b);
            Vector3 p = at;
            if (t != null && SkinNear(t, z, at, dir, out var rest)) { Vector3 w = HumanoidTissue.FromRest60(z, rest); if (IsFiniteV(w)) p = w; }
            bool hole = false;
            try { hole = OtherTear(b, z, p, dir, 7.5f, "his frozen flesh breaking"); } catch { }
            how = hole ? "a hole broken into him" : "no hole (torn-open flesh is off)";
            com = p + dir * 0.02f; turn = Quaternion.FromToRotation(UnityEngine.Vector3.up, n);
        }
        else how = ShatterLimb(c, dir, now);
        ThrowIce(c, com, turn, vel, dir, now);
        HeadBlood(com, Unit(dir + SgUp * 0.4f), 1f, 10, now);
        SgNote(c.Head ? "He has lost his head" : Rand() < 0.5f ? "Mind the pieces" : "Like glass", 2f);
        if (Settings.DebugLog.Value && frostLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {c.Id}'s {z.name}, frozen solid, SHATTERED by {why}: {how}");
    }

    // the frozen stretch of a limb gone: what hung on it cut off below it, then the rest of him cut off it above
    private string ShatterLimb(Cold c, Vector3 dir, float now)
    {
        var b = c.B; var z = c.Z; var rb = c.Rb;
        var t = rb.transform;
        Vector3 a = t.TransformPoint(c.A), e = t.TransformPoint(c.C), ax = Unit(e - a);
        // (ax: away from the rest of him)
        Vector3 root = default; bool known = false;
        try { if (HingeOf(z, out var hinge)) { root = hinge; known = true; } } catch { }
        if (!known) try { root = b.Chest.Body.worldCenterOfMass; } catch { }
        if ((e - root).sqrMagnitude < (a - root).sqrMagnitude) { (a, e) = (e, a); ax *= -1f; }
        float len = (e - a).magnitude;
        bool loose = ApartFrom(b, rb.transform, b.Chest?.Body?.transform);      // (off him already)
        // does anything hang on it below?
        bool below = false;
        var region = RegionOf(z);
        if (region is BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin)
            foreach (var (_, q, _, _) in PartsOwn(b)) if (q.Pointer != rb.Pointer && ((Vector3)q.worldCenterOfMass - e).magnitude < 0.35f && Dot((Vector3)q.worldCenterOfMass - e, ax) > -0.02f && !ApartFrom(b, q.transform, rb.transform)) { below = true; break; }
        Vector3 pLo = e - ax * Math.Min(0.022f, len * 0.15f), pHi = a + ax * Math.Min(0.035f, len * 0.22f);
        string words = "";
        var move = Unit(Cross(ax, MathF.Abs(ax.y) > 0.8f ? new Vector3(1f, 0f, 0f) : SgUp));
        int lo = 0, hi = 0;
        if (below)
        {
            lo = Chop(b, rb, pLo, ax, move, 0.15f, true, false, ref words, 0.17f, false);
            if (lo <= 0) lo = Chop(b, rb, pLo, ax, move, 0.15f, false, true, ref words, 0.17f, true);
        }
        // (cut off below, the part above that cut may be another piece now)
        Rigidbody up = NearestOn(b, z, (pHi + pLo) * 0.5f) ?? rb;
        bool own = z.Body == null || up.Pointer != z.Body.Pointer;
        if (!loose)
        {
            hi = Chop(b, up, pHi, ax, move, 0.15f, true, false, ref words, 0.17f, own);
            if (hi <= 0) hi = Chop(b, up, pHi, ax, move, 0.15f, false, true, ref words, 0.17f, true);
        }
        if (lo > 0 || hi > 0) { ownChopAt = -9f; sawCutBody = b.Pointer; sawCutAt = now; }
        if (hi <= 0 && !loose)
        {
            // the game's blade wouldn't: torn off there our own way
            bool off = false;
            try { off = OtherOff(b, z, pHi, "his frozen limb breaking"); } catch { }
            return $"the game wouldn't cut it there ({words}): {(off ? "torn off instead" : "left on him")}";
        }
        // everything between the two goes
        int gone = 0;
        Transform to = null; float near = 9f;
        foreach (var (_, q, _, _) in PartsOwn(b)) { Vector3 w = q.worldCenterOfMass; float d = (w - pHi).magnitude; if (Dot(w - pHi, ax) < 0f && d < near) { near = d; to = q.transform; } }
        to ??= b.Chest?.Body?.transform;
        if (to != null)
            foreach (var (q0, q, _, _) in PartsOwn(b).ToArray())
            {
                if (q0.Pointer != z.Pointer || q.transform.Pointer == to.Pointer) continue;
                Vector3 w = q.worldCenterOfMass;
                float s = Dot(w - pHi, ax);
                if (!loose && s <= 0f || below && lo > 0 && Dot(w - pLo, ax) >= 0f || s > len + 0.05f) continue;
                PutPieceAway(q, to, new Vector3(0f, 0f, 0f), b);
                gone++;
            }
        mhPartsAt = 0f;
        try { if (tbMan != null && b.Pointer == tbMan.Pointer) foreach (var s in new List<Strapped>(tbHeld)) if (!s.Off && BeyondOf(z.name ?? "", s.Name)) Unstrap(s); } catch { }
        return $"{(below ? $"cut below ({lo}), " : "")}cut above ({hi}), {gone} piece{(gone == 1 ? "" : "s")} of it gone{(below && lo > 0 ? ", what hung on it falls off" : "")}";
    }
    private Rigidbody NearestOn(RagdollBody b, HitZone z, Vector3 p)
    {
        Rigidbody best = null; float most = 0.2f;
        foreach (var (q0, q, _, _) in PartsOwn(b)) { if (q0.Pointer != z.Pointer) continue; float d = ((Vector3)q.worldCenterOfMass - p).magnitude; if (d < most) { most = d; best = q; } }
        return best;
    }
    private string ShatterHead(Cold c, Vector3 at, Vector3 dir, float now)
    {
        var b = c.B;
        if (HeadsK <= 0f || b.Head == null || HeadOf(c.Id).Off) return "nothing of it left to break";
        HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
        BreakHead(b, c.Id, HeadBreak.Burst, hc, up, Unit(dir + up * 0.5f), 0.7f, "his head frozen", now, null, true);
        try { if (!b.Dead) b.Kill(); } catch { }
        return "nothing left of it above his jaw";
    }

    // its pieces, thrown about where it was
    private void ThrowIce(Cold c, Vector3 mid, Quaternion turn, Vector3 vel, Vector3 dir, float now)
    {
        if (chunkMat == null || chunksBroken || Settings.Gore(Settings.FleshChunks) <= 0f || c.Shards == null) return;
        List<IceShards.Shard> made = null;
        try { if (c.Shards.Wait(60)) made = c.Shards.Result; } catch { }
        if (made == null) return;
        var skin = SkinColor(c.B);
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        foreach (var s in made)
        {
            if (s.Mesh == null || s.Mesh.T.Count == 0) continue;
            Vector3 off = (Vector3)(turn * (UnityEngine.Vector3)s.Mid);
            var k = chunkPool.Count > 0 ? chunkPool.Pop() : NewChunk();
            k.SpinAxis = RandomDir();
            k.Spin = 200f + 900f * Rand();
            k.Rot = turn;
            k.Own = PartMesh(s.Mesh);
            k.Lo = s.Mesh.Lo; k.Hi = s.Mesh.Hi;
            k.Lift = s.Size * 0.45f;
            k.Skin = skin;
            k.Mf.sharedMesh = k.Own;
            k.Mr.sharedMaterial = chunkMat;
            Launch(k, mid + off, vel * 0.5f + (Unit(off + RandomDir() * 0.02f) * (0.5f + 1.1f * Rand()) + dir * (0.3f + 0.8f * Rand()) + SgUp * (0.4f + 0.9f * Rand())) * Math.Clamp(far, 0.3f, 2f), s.Size, 6, c.Body, c.Id, now);
            k.Quiet = true;
            k.Ml *= 0.12f;
            frShardsSL++;
        }
    }
    // a frozen piece meets something: it knocks and skips, and once broken loose of its speed lies there and thaws
    private void IceLands(FleshBit c, Vector3 at, Vector3 n, float into, float now)
    {
        if (into > 0.5f && c.Landings < 5) { TickSound(at, Math.Clamp(into * 0.10f, 0.05f, 0.45f), Math.Clamp(1.1f - c.Size * 7f, 0.55f, 1.05f), now); if (into > 1.4f) ColdFog(at + n * 0.01f, n * 0.2f + RandomDir() * 0.2f, 0.7f, 0.014f); }
        if (n.y <= 0.6f || (into > 0.7f && c.Landings < 6))
        {
            c.V = (c.V + n * into) * (0.62f + 0.2f * Rand()) + n * (into * (0.22f + 0.16f * Rand()) + (n.y > 0.6f ? 0f : 0.1f)) + RandomDir() * (into * 0.10f);
            c.SpinAxis = RandomDir();
            c.Spin *= 0.75f;
            Place(c);
            return;
        }
        c.V = (c.V + n * into) * 0.5f;
        c.State = ChunkState.Skid;
        c.Oozes = 0;
        c.LastLaid = c.LastLook = c.P;
        LieOn(c, n);
    }

    // ---------------------------------------------------------------- the spray
    // white fog that falls and spreads
    private void ColdFog(Vector3 p, Vector3 v, float life, float size) { if (FxBit(3, p, v, life, size)) bits[bitN - 1].Cold = true; }
    private void ColdSpray(Vector3 nozzle, float dt, float now)
    {
        frDue = Math.Min(frDue + dt * 70f, 6f);
        while (frDue >= 1f) { frDue -= 1f; ColdFog(nozzle + RandomDir() * 0.004f, SgDown * (0.8f + 0.7f * Rand()) + RandomDir() * 0.22f, 0.5f + 0.9f * Rand(), 0.009f + 0.012f * Rand()); }
        if (now >= frHissAt) { frHissAt = now + 1.7f; HazSound(HazardSound.Hiss, nozzle, 0.10f, 10f, 1.25f); }
    }
    private void WorkFrost(bool on, HitZone z, Rigidbody rb, float dt, float now)
    {
        ColdSpray(new Vector3(mhP.x, mhY + 0.004f, mhP.z), dt, now);
        if (!on || z == null || rb == null) return;
        sgBites = now;
        ChillAt(tbMan, z, rb, new Vector3(mhP.x, mhTop, mhP.z), dt, now);
    }

    // ---------------------------------------------------------------- on the screen: his left forearm, his right shin, his head: frozen, then a tap
    private static readonly string[] ColdSites = { "Left forearm", "Right shin", "Head", "Right forearm", "Left shin" };
    private Strapped ColdOn()
    {
        for (; sgColds < ColdSites.Length; sgColds++)
        {
            var s = Held(ColdSites[sgColds]);
            if (s == null || ColdSites[sgColds] == "Head" && HeadOf(tbId).Off) continue;
            return s;
        }
        return null;
    }
    private IEnumerator<bool> OpFrost(Strapped s)
    {
        if (!HasSub(6) || frostBroken) yield break;
        int site = sgColds;
        sgSub = 6;
        var mid = (Vector3)s.Rb.worldCenterOfMass;
        if (!HisTop(mid.x, mid.z, out _, out _, out _, out float top, out _)) top = mid.y + 0.05f;
        var r = Reach(new Vector3(mid.x, top + 0.065f, mid.z), 2, 0f);
        while (r.MoveNext()) yield return true;
        float t0 = Time.time;
        Cold c = null;
        while (Time.time - t0 < 8f)
        {
            float now = Time.time;
            if (s.Rb == null || s.Rb.WasCollected) break;
            var ax = Unit((Vector3)(s.Rb.rotation * UnityEngine.Vector3.up));
            var p = (Vector3)s.Rb.worldCenterOfMass + ax * (0.07f * MathF.Sin((now - t0) * 2.6f));
            sgSpeed = 0.35f;
            sgTo = new Vector3(p.x, top + 0.065f + SgLen[2], p.z);
            var tip = new Vector3(sgW.x, sgW.y - SgLen[2], sgW.z);
            ColdSpray(tip, Time.deltaTime, now);
            ChillAt(tbMan, s.Z, s.Rb, new Vector3(tip.x, top, tip.z), Time.deltaTime, now);
            c = ColdOf(s.Rb);
            if (c == null || c.SolidAt >= 0f) break;
            yield return true;
        }
        sgColds = site + 1;
        if (c == null || c.SolidAt < 0f) yield break;
        // a little way off, looks at it, and taps it
        sgSpeed = 0.8f;
        sgTo = new Vector3(sgW.x, top + 0.26f + SgLen[2], sgW.z);
        while (!There) yield return true;
        t0 = Time.time;
        while (Time.time - t0 < 0.9f) yield return true;
        if (HasSub(8)) { var hs = HammerSwing(c, top); while (hs.MoveNext()) yield return true; }
        else SgNote("Tap, tap", 1.2f);
        for (int k = HasSub(8) ? 2 : 0; k < 2; k++)
        {
            sgSpeed = k == 0 ? 0.5f : 1.6f;
            sgTo = new Vector3(sgW.x, top + (k == 0 ? 0.010f : -0.004f) + SgLen[2], sgW.z);
            while (!There) yield return true;
            var at = new Vector3(sgW.x, top, sgW.z);
            if (k == 0) HazSound(HazardSound.BlockKnock, at, 0.3f, 10f, 1.7f);
            else if (colds.Contains(c)) Shatter(c, at, SgDown, "a tap of the surgeon", Time.time);
            sgTo = new Vector3(sgW.x, top + 0.11f + SgLen[2], sgW.z);
            while (!There) yield return true;
            t0 = Time.time;
            while (Time.time - t0 < (k == 0 ? 0.35f : 0.8f)) yield return true;
        }
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }

    private string FrostStatus()
    {
        int solid = colds.FindAll(c => c.SolidAt >= 0f).Count;
        string s = frostBroken ? "freezing OFF (failed)" : $"frozen parts {solid} (cooling or thawing {colds.Count - solid}; froze {frFrozenSL}, shattered {frShatteredSL} into {frShardsSL} pieces, thawed {frThawedSL}{(frostShader == null ? "; NO frost shader" : "")})";
        frFrozenSL = frShatteredSL = frShardsSL = frThawedSL = 0;
        return s;
    }
}
