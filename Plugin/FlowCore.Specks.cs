using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (165) The fine spray of blood on walls and ceilings ([Look] WallSpray). The fluid's cells are 8 mm, so a drop of a few hundredths of a ml
/// was drawn as a round blob over a centimetre wide. Drops under SpeckMl, and what a bigger one throws on from where it hits, are marks of
/// their own instead (1-8 mm, drawn out the way they were going, with a tail): quads in SpeckSheets meshes of SpeckPer each, drawn by
/// Hidden/CarlFlow/Speck just before the pools, so a run going over them covers them. Only the sheet being filled is uploaded. Full: the
/// oldest sheet starts anew. They hold no liquid: nothing runs from them, and luminol and the thermal scope don't see them.
/// </summary>
internal sealed partial class FlowCore
{
    private const float SpeckMl = 0.10f;        // drops smaller than this are only a mark
    private const int SpeckPer = 256, SpeckSheets = 24;

    private sealed class SpeckSheet
    {
        public GameObject Go; public Mesh M;
        public int N;
        public bool Dirty, Shown;
        public Vector3 Lo, Hi;
        public readonly Vector3[] P = new Vector3[SpeckPer * 4], What = new Vector3[SpeckPer * 4];
        public readonly Vector4[] Along = new Vector4[SpeckPer * 4];
        public readonly Vector2[] Uv = new Vector2[SpeckPer * 4], More = new Vector2[SpeckPer * 4];
    }

    private Material speckMat;
    private bool specksBroken;
    private readonly SpeckSheet[] speckSheets = new SpeckSheet[SpeckSheets];
    private int speckAt, specksMadeSinceLog, specksWipedSinceLog, speckFrame = -1, specksThisFrame;
    private Il2CppStructArray<UnityEngine.Vector3> spkPosIl, spkWhatIl;
    private Il2CppStructArray<UnityEngine.Vector4> spkAlongIl;
    private Il2CppStructArray<UnityEngine.Vector2> spkUvIl, spkMoreIl;

    private static float WallSpray => Math.Clamp(Settings.Blood(Settings.WallSpray), 0f, 3f);

    // can marks be laid on this wall at this place? (not on what moves or can break away: they'd stay in the air)
    private bool SpecksOn(WallPlane pl, Vector3 p)
    {
        if (speckMat == null || specksBroken || root == null || WallSpray <= 0f || pl.Holder != null || pl.Carry != null) return false;
        foreach (var g in paneGeo)
        {
            var d = p - g.C;
            if (MathF.Abs(Dot(d, g.N)) < 0.04f && MathF.Abs(Dot(d, g.U)) < g.HU + 0.02f && MathF.Abs(Dot(d, g.V)) < g.HV + 0.02f) return false;
        }
        return PortalAt(p) == null;
    }

    // One mark at p: `ml` its drop, going (vu, vv) along the wall and `into` it (m/s)
    private void LaySpeck(WallPlane pl, Vector3 p, float ml, float vu, float vv, float into)
    {
        if (!IsFiniteV(p) || !float.IsFinite(vu) || !float.IsFinite(vv)) return;
        int frame = Time.frameCount;
        if (frame != speckFrame) { speckFrame = frame; specksThisFrame = 0; }
        if (++specksThisFrame > 400) return;
        var s = SheetForSpeck();
        if (s == null) return;
        PutSpeck(s, s.N, p, pl.U, pl.V, pl.N, ml, vu, vv, into);
    }

    // the mark itself, as number `at` of that sheet (166: also on things that move, in their own space)
    private void PutSpeck(SpeckSheet s, int at, Vector3 p, Vector3 U, Vector3 V, Vector3 N, float ml, float vu, float vv, float into)
    {
        float along = MathF.Sqrt(vu * vu + vv * vv), k = along / MathF.Max(0.3f, MathF.Abs(into));
        // a drop spreads to about twice its own width; hit at a slant it is an ellipse, with a tail the way it was going
        float w = Math.Clamp(0.0062f * MathF.Cbrt(MathF.Max(ml, 1e-5f) / 0.1f) * (0.7f + 0.6f * Rand()), 0.0004f, 0.0075f);
        float el = Math.Clamp(MathF.Sqrt(1f + k * k) * (0.8f + 0.4f * Rand()), 1f, 4.5f);
        float tail = along > 0.5f ? Math.Clamp(k * (0.8f + 2.2f * Rand()), 0f, 7f) : 0f;
        w /= MathF.Sqrt(MathF.Sqrt(el));
        float a = along > 0.05f ? MathF.Atan2(vv, vu) + 0.10f * Gauss() : Rand() * 6.2832f;
        float ca = MathF.Cos(a), sa = MathF.Sin(a);
        var x = new Vector3(U.x * ca + V.x * sa, U.y * ca + V.y * sa, U.z * ca + V.z * sa);
        var y = Cross(N, x);
        float x0 = -el * 1.15f - 0.3f, x1 = el * 1.1f + tail + 2f;
        var what = new Vector3(w, Math.Clamp(splatOx, -2f, 1f), Rand());
        var way = new Vector4(x.x, x.y, x.z, tail);
        var more = new Vector2(el, Time.time);
        int o = at * 4;
        for (int i = 0; i < 4; i++)
        {
            float qx = i == 0 || i == 3 ? x0 : x1, qy = i < 2 ? -1.45f : 1.45f;
            s.P[o + i] = p + x * (qx * w) + y * (qy * w);
            s.What[o + i] = what; s.Along[o + i] = way; s.Uv[o + i] = new Vector2(qx, qy); s.More[o + i] = more;
        }
        const float r = 0.08f;
        if (s.N == 0) { s.Lo = p - new Vector3(r, r, r); s.Hi = p + new Vector3(r, r, r); }
        else
        {
            s.Lo = new Vector3(MathF.Min(s.Lo.x, p.x - r), MathF.Min(s.Lo.y, p.y - r), MathF.Min(s.Lo.z, p.z - r));
            s.Hi = new Vector3(MathF.Max(s.Hi.x, p.x + r), MathF.Max(s.Hi.y, p.y + r), MathF.Max(s.Hi.z, p.z + r));
        }
        s.N = Math.Max(s.N, at + 1);
        s.Dirty = true;
        specksMadeSinceLog++;
    }

    // What a drop throws on from where it hit: fine marks, most ahead of it, the farther out the smaller and the more drawn out
    private void ThrowSpecks(WallPlane pl, Vector3 p, float ml, int n, float dir, bool ahead, float sigma)
    {
        for (int i = 0; i < n; i++)
        {
            float a = dir + Gauss() * (ahead ? 0.36f : 0.88f), r = Rand();
            float d = sigma * (1.6f + (ahead ? 9f : 5f) * r * r + 0.8f * r), speed = (1.5f + 3f * r) * (ahead ? 1.5f : 0.7f);
            float ca = MathF.Cos(a), sa = MathF.Sin(a);
            var q = new Vector3(p.x + (pl.U.x * ca + pl.V.x * sa) * d, p.y + (pl.U.y * ca + pl.V.y * sa) * d, p.z + (pl.U.z * ca + pl.V.z * sa) * d);
            if (d > 0.03f && !WallGoesOn(pl, q)) continue;          // (past a corner or a wall's end)
            LaySpeck(pl, q, ml / n * (0.2f + 1.6f * Rand() * (1f - 0.6f * r)), ca * speed, sa * speed, 1.6f);
        }
    }

    private bool WallGoesOn(WallPlane pl, Vector3 q)
    {
        if (!Rays.Cast(q + pl.N * 0.03f, pl.N * -1f, out RaycastHit h, 0.045f, bakeMask)) return false;
        return h.distance > 0.015f;
    }

    private SpeckSheet SheetForSpeck()
    {
        var s = speckSheets[speckAt];
        if (s != null && s.N >= SpeckPer)
        {
            speckAt = (speckAt + 1) % SpeckSheets;
            s = speckSheets[speckAt];
            if (s != null) EmptySheet(s);                           // the oldest ones
        }
        return s ?? (speckSheets[speckAt] = MakeSheet());
    }

    private static void EmptySheet(SpeckSheet s)
    {
        s.N = 0;
        Array.Clear(s.P, 0, s.P.Length);
        s.Dirty = true;
    }

    private SpeckSheet MakeSheet(Transform on = null)
    {
        try
        {
            if (spkPosIl == null)
            {
                spkPosIl = new Il2CppStructArray<UnityEngine.Vector3>(SpeckPer * 4);
                spkWhatIl = new Il2CppStructArray<UnityEngine.Vector3>(SpeckPer * 4);
                spkAlongIl = new Il2CppStructArray<UnityEngine.Vector4>(SpeckPer * 4);
                spkUvIl = new Il2CppStructArray<UnityEngine.Vector2>(SpeckPer * 4);
                spkMoreIl = new Il2CppStructArray<UnityEngine.Vector2>(SpeckPer * 4);
                RawArraysOk(spkPosIl);
            }
            var s = new SpeckSheet { Go = new GameObject("CarlFlowSpecks") };
            s.Go.transform.SetParent(on ?? root.transform, false);
            if (on != null) s.Go.layer = on.gameObject.layer;
            else
            {
                if (drawLayer >= 0) s.Go.layer = drawLayer;
                s.Go.transform.position = Vector3.zero;
                s.Go.transform.rotation = NoRotation();
            }
            var mf = new MeshFilter(s.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var mr = new MeshRenderer(s.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = speckMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            s.M = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            s.M.MarkDynamic();
            UploadSheet(s);
            var tri = new int[SpeckPer * 6];
            for (int q = 0; q < SpeckPer; q++)
            {
                int v = q * 4, t = q * 6;
                tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2;
                tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
            }
            s.M.triangles = tri;
            mf.sharedMesh = s.M;
            s.Go.SetActive(false);
            return s;
        }
        catch (Exception e)
        {
            specksBroken = true;
            Plugin.L.LogWarning($"Sanguine: no fine spray on walls: {e.Message}");
            return null;
        }
    }

    private void UploadSheet(SpeckSheet s)
    {
        CopyIn(s.P, spkPosIl, SpeckPer * 4);
        CopyIn(s.What, spkWhatIl, SpeckPer * 4);
        CopyIn(s.Along, spkAlongIl, SpeckPer * 4);
        CopyIn(s.Uv, spkUvIl, SpeckPer * 4);
        CopyIn(s.More, spkMoreIl, SpeckPer * 4);
        s.M.vertices = spkPosIl;
        s.M.normals = spkWhatIl;
        s.M.tangents = spkAlongIl;
        s.M.uv = spkUvIl;
        s.M.uv2 = spkMoreIl;
        s.Dirty = false;
    }

    private void UpdateSpecks(float now)
    {
        if (speckMat == null || specksBroken) return;
        bool any = false;
        foreach (var s in speckSheets)
        {
            if (s != null) any |= ShowSheet(s);
        }
        any |= UpdateMarks();
        if (any) Shader.SetGlobalVector(Id("_CFSpeckP"), new Vector4(now, 1f / Math.Max(1f, Settings.OxidiseTime() * 0.5f), oxActive ? OxStrength : 0f, 0f));
    }

    private bool ShowSheet(SpeckSheet s)
    {
        if (s.Dirty)
        {
            UploadSheet(s);
            if (s.N > 0) s.M.bounds = new Bounds((s.Lo + s.Hi) * 0.5f, s.Hi - s.Lo);
        }
        bool show = s.N > 0;
        if (show != s.Shown) { s.Go.SetActive(show); s.Shown = show; }
        return show;
    }

    // rinse water landing on a wall washes the marks there off
    private void WipeSpecks(Vector3 p, float reach)
    {
        float r2 = reach * reach;
        foreach (var s in speckSheets)
        {
            if (s == null || s.N == 0 || p.x < s.Lo.x || p.y < s.Lo.y || p.z < s.Lo.z || p.x > s.Hi.x || p.y > s.Hi.y || p.z > s.Hi.z) continue;
            for (int i = 0; i < s.N; i++)
            {
                int o = i * 4;
                if (s.More[o].x <= 0f || (s.P[o] - p).sqrMagnitude > r2) continue;
                s.P[o + 1] = s.P[o + 2] = s.P[o + 3] = s.P[o];
                for (int k = 0; k < 4; k++) s.More[o + k] = new Vector2(0f, 0f);
                s.Dirty = true;
                specksWipedSinceLog++;
            }
        }
    }

    private void ClearSpecks()
    {
        foreach (var s in speckSheets) if (s != null && s.N > 0) EmptySheet(s);
        speckAt = 0;
        ClearMarks();
    }

    private string SpeckStatus()
    {
        int n = 0, sheets = 0;
        foreach (var s in speckSheets) if (s != null && s.N > 0) { n += s.N; sheets++; }
        string r = speckMat == null ? "fine spray on walls: off (no shader)" : specksBroken ? "fine spray on walls: off (failed)"
            : $"fine spray on walls: {specksMadeSinceLog} marks made, {n} of {SpeckPer * SpeckSheets} there (in {sheets} meshes, washed off {specksWipedSinceLog}); on things that move {marksMovedSL} on {markSheets.Count} of them (nothing of it there {marksMissedSL}x)";
        specksMadeSinceLog = specksWipedSinceLog = marksMovedSL = marksMissedSL = 0;
        return r;
    }
}