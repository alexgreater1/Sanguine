using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (114) Our gore pressed flat with him (owner: "some pieces of the gore float now", capture 20261219-113840: his head's torn rim stood
/// ~5 cm above his flattened head, his chest's holes up to 4.5 cm off his flattened chest). The game presses a part flat by moving every
/// point of it toward its chain's axis (rest space) by a share that goes by height (2 cm rows) and way round (16 ways): read from its
/// machine code (HumanoidTissue.PressedLocal54; PressDent51 = how far that moved his skin in).
/// (177) Owner: crushing "is good, but its kind of janky", "skin stretches or pops". Holes and the crushed skin were made over the dent as it was
/// then and only made anew every 0.8 s (or 6 mm later): in between the plate went on and they stood off him, then jumped. Now everything of ours
/// on a part (torn ends, holes with their insides and guards, crushed skin) knows the press it was made over and goes on with it, some 20 times a
/// second: what each point needs of it is worked out once, after that it is one multiplication a point.
/// </summary>
internal sealed partial class FlowCore
{
    // how much of its radius the press leaves, by row (2 cm) and way round (16): 1 = not pressed; -1 = not asked yet
    private sealed class PressTable
    {
        public HumanoidTissue T; public int Chain; public float At; public readonly float[] K = new float[1600];
        public PressTable() { Array.Fill(K, -1f); }
    }
    private sealed class WarpPart
    {
        public Mesh M; public TornHead.Part Of; public int N;
        public Vector3[] P, Nn, Out; public float[] Ty, Ts; public int[] Cell;       // as it was made; the way out from his axis times how far out it is; where it lies between the rows and ways
        public Vector3[] Pw, Nw; public Il2CppStructArray<UnityEngine.Vector3> IlP, IlN;
    }
    private sealed class PressWarp { public readonly List<WarpPart> Parts = new(); public int Chain; public float[] Last; public Vector3[] TipsOut; public float[] TipTy, TipTs; public int[] TipCell; }

    private int pressWarpI, pressWarpedSinceLog, pressRemadeSinceLog, pressWarpLogs;
    private float pressWarpMost;
    private double pressWarpMsMost;
    private readonly Dictionary<long, PressTable> pressTables = new();
    private readonly Dictionary<long, float> pressSkinR = new();                      // (his skin's radius unpressed, by body, chain, row, way: it stays)

    private void WarpPressedRims(float now)
    {
        if (pressFlat.Count == 0 || rims.Count == 0) return;
        try
        {
            double from = Time.realtimeSinceStartupAsDouble;
            for (int n = 0, many = rims.Count; n < many; n++)
            {
                var r = rims[(pressWarpI++ & 0x7FFFFFFF) % rims.Count];
                if (r.JawPiece || r.BoneOut || r.Hang != null || r.Part == null || r.Mesh == null || r.Bone == null || now < r.PressAt || !pressFlat.ContainsKey(r.Id)) continue;
                // (116: only while he is being pressed, and once for a rim made since: it went on for ever, part of the lag the owner saw)
                bool lately = PressedLately(r.Id, now, 1.5f);
                if (r.PressSig >= 0f && !lately) continue;
                r.PressAt = now + (lately ? Slow ? 0.11f : 0.045f : 0.35f);
                WarpRim(r, now);
                if (Time.realtimeSinceStartupAsDouble - from > (Slow ? 0.0006 : 0.0013)) break;
            }
            pressWarpMsMost = Math.Max(pressWarpMsMost, (Time.realtimeSinceStartupAsDouble - from) * 1000.0);
        }
        catch (Exception e) { if (pressWarpLogs++ < 4) Plugin.L.LogWarning($"Sanguine: our gore pressed flat with him: {e.Message}"); }
    }

    private PressTable PressNow(int id, int chain, float now)
    {
        if (!pressFlat.TryGetValue(id, out var t) || t == null || t.WasCollected) return null;
        long key = ((long)id << 4) ^ chain;
        if (pressTables.TryGetValue(key, out var p) && now - p.At < 0.03f && now >= p.At && p.T.Pointer == t.Pointer) return p;
        if (pressTables.Count > 64) pressTables.Clear();
        return pressTables[key] = new PressTable { T = t, Chain = chain, At = now };
    }
    // (the game's own rows: y / 2 cm; ways at (s + 0.5) pi/8 - pi)
    private float PressShare(PressTable p, int id, int cell)
    {
        float v = p.K[cell];
        if (v >= 0f) return v;
        v = 1f;
        try
        {
            int row = cell >> 4, way = cell & 15;
            float y = (row + 0.5f) * 0.02f, dent = p.T.PressDent51(p.Chain, y, way);
            if (float.IsFinite(dent) && dent > 0.0005f)
            {
                long key = ((long)id << 16) ^ ((long)p.Chain << 12) ^ (uint)cell;
                if (!pressSkinR.TryGetValue(key, out float skin))
                {
                    float th = (way + 0.5f) * MathF.PI / 8f - MathF.PI;
                    Vector2 ax = HumanoidTissue.AxisXZ(p.Chain, y);
                    skin = SkinRadius(p.T, p.Chain, new Vector3(ax.x + MathF.Cos(th) * 0.1f, y, ax.y + MathF.Sin(th) * 0.1f));
                    if (pressSkinR.Count > 20000) pressSkinR.Clear();
                    pressSkinR[key] = skin;
                }
                if (skin > 0.01f && skin < 0.6f) v = Math.Clamp(1f - dent / skin, 0.08f, 1f);
            }
        }
        catch { }
        return p.K[cell] = v;
    }
    // the press a wound is being made over (LookInto): all of its lattice's rows read now, as they change after that. null: not pressed
    private float[] PressMadeOver(OpenWound o, float now)
    {
        if (o.Chain < 0 || o.Chain > 4 || !Flattened(o.Id)) return null;
        var p = PressNow(o.Id, o.Chain, now);
        if (p == null) return null;
        int r0 = Math.Clamp((int)((o.Y0 - o.Hv) / 0.02f) - 2, 0, 99), r1 = Math.Clamp((int)((o.Y0 + o.Hv) / 0.02f) + 2, 0, 99);
        for (int c = r0 * 16; c < (r1 + 1) * 16; c++) PressShare(p, o.Id, c);
        return p.K;
    }

    private void WarpRim(TornRim r, float now)
    {
        var b = r.Of;
        if (b == null || b.WasCollected || r.Bone.WasCollected || !pressFlat.TryGetValue(r.Id, out var t) || t == null || t.WasCollected) return;
        if (r.Warp == null && !MakeWarp(r, b, t)) return;
        var w = r.Warp;
        var table = PressNow(r.Id, w.Chain, now);
        if (table == null) return;
        var was = r.PressedAs;
        bool first = w.Last == null;
        float least = 1f, off = 0f;
        var k = warpK;
        Array.Fill(k, -1f);
        // (what the cells it lies in have come to since it was made)
        float K(int cell)
        {
            float v = k[cell];
            if (v >= 0f) return v;
            v = PressShare(table, r.Id, cell);
            if (was != null && was[cell] > 0f) v = Math.Clamp(v / was[cell], 0.08f, 1.6f);
            least = Math.Min(least, v);
            off = Math.Max(off, MathF.Abs(v - (first ? 1f : w.Last[cell] >= 0f ? w.Last[cell] : 1f)));
            return k[cell] = v;
        }
        float At(int cell, float ty, float ts)
        {
            int row = cell >> 4, way = cell & 15, up = Math.Min(row + 1, 99) * 16, nx = (way + 1) & 15;
            return (K(cell) * (1f - ts) + K(row * 16 + nx) * ts) * (1f - ty) + (K(up + way) * (1f - ts) + K(up + nx) * ts) * ty;
        }
        // (does it differ at all? every 7th point asks for nearly every cell)
        foreach (var q in w.Parts) for (int i = 0; i < q.N; i += 7) if (q.Cell[i] >= 0) At(q.Cell[i], q.Ty[i], q.Ts[i]);
        if (off < 0.004f) { r.PressSig = 1f; if (first) w.Last = (float[])k.Clone(); return; }
        foreach (var q in w.Parts)
        {
            if (q.M == null) continue;
            for (int i = 0; i < q.N; i++)
            {
                float s = q.Cell[i] < 0 ? 1f : At(q.Cell[i], q.Ty[i], q.Ts[i]);
                if (MathF.Abs(s - 1f) < 0.0005f) { q.Pw[i] = q.P[i]; q.Nw[i] = q.Nn[i]; continue; }
                var d = q.Out[i];
                q.Pw[i] = q.P[i] + d * (s - 1f);
                // (pressed in along its radius: a surface's normal leans out along it as much more)
                var n = q.Nn[i];
                float dd = Dot(d, d);
                q.Nw[i] = dd > 1e-10f ? Unit(n + d * (Dot(n, d) / dd * (1f / s - 1f))) : n;
            }
            CopyIn(q.Pw, q.IlP, q.N);
            CopyIn(q.Nw, q.IlN, q.N);
            q.M.vertices = q.IlP;
            q.M.normals = q.IlN;
            for (int i = 0; i < q.N; i++) { q.Of.P[i] = q.Pw[i]; q.Of.N[i] = q.Nw[i]; }
            if (!r.Wound) q.M.RecalculateBounds();
        }
        if (w.TipCell != null && r.Tips != null && r.Tips.Count == w.TipCell.Length)
            for (int i = 0; i < w.TipCell.Length; i++) if (w.TipCell[i] >= 0) r.Tips[i] = r.PressTips[i] + w.TipsOut[i] * (At(w.TipCell[i], w.TipTy[i], w.TipTs[i]) - 1f);
        w.Last = (float[])k.Clone();
        r.PressSig = 1f;
        pressWarpedSinceLog++;
        pressWarpMost = Math.Max(pressWarpMost, 1f - least);
        if (Settings.DebugLog.Value && first && pressWarpLogs++ < 40)
            Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {(r.Crush ? "crushed skin on " + r.Zone?.name : r.Wound ? "hole in " + r.Zone?.name : r.Zone != null ? (r.CutEnd ? "cut end on " : "torn end on ") + r.Zone.name : r.NeckEnd ? "torn neck" : "head's torn rim")} goes on with the press ({w.Parts[0].N} points, {w.Parts.Count} mesh(es); down to {least * 100f:0}% of its radius as it was made)");
    }
    private readonly float[] warpK = new float[1600];

    // what each point of it needs, once: which of the press's cells it lies between, and the way out from his axis there
    private bool MakeWarp(TornRim r, RagdollBody b, HumanoidTissue t)
    {
        var z = r.Zone ?? b.Head;
        if (z == null || z.WasCollected || z.Body == null || z.Body.transform.Pointer != r.Bone.Pointer) { r.PressSig = 1f; r.PressAt = Time.time + 2f; return false; }      // (on a piece that broke off: it has no place in the press)
        int chain = HumanoidTissue.ChainOf(z);
        if (chain < 0 || chain > 4) { r.PressSig = 1f; r.PressAt = Time.time + 9f; return false; }
        // his rest space -> the bone's space, as the game carries it (affine: four points)
        var bone = r.Bone;
        Vector3 rest0 = t.RestPoint(z, bone.TransformPoint(r.At));
        var to = bone.worldToLocalMatrix;
        Vector3 L(Vector3 q) => to.MultiplyPoint3x4(HumanoidTissue.FromRest60(z, q));
        Vector3 p0 = L(rest0), ex = (L(rest0 + new Vector3(0.05f, 0f, 0f)) - p0) * 20f, ey = (L(rest0 + new Vector3(0f, 0.05f, 0f)) - p0) * 20f, ez = (L(rest0 + new Vector3(0f, 0f, 0.05f)) - p0) * 20f;
        if (!IsFiniteV(p0) || MathF.Abs(ex.magnitude - 1f) > 0.25f || MathF.Abs(ey.magnitude - 1f) > 0.25f || MathF.Abs(ez.magnitude - 1f) > 0.25f) return false;
        var m = Matrix4x4.identity;
        Vector3 at = p0 - ex * rest0.x - ey * rest0.y - ez * rest0.z;
        m.m00 = ex.x; m.m10 = ex.y; m.m20 = ex.z;
        m.m01 = ey.x; m.m11 = ey.y; m.m21 = ey.z;
        m.m02 = ez.x; m.m12 = ez.y; m.m22 = ez.z;
        m.m03 = at.x; m.m13 = at.y; m.m23 = at.z;
        var toRest = new Pose3(m.inverse);
        // (his axis every half centimetre)
        var axis = new Dictionary<int, Vector2>();
        void Where(Vector3 q, out int cell, out float ty, out float ts, out Vector3 way)
        {
            cell = -1; ty = ts = 0f; way = default;
            Vector3 rp = toRest.Point(q);
            if (!IsFiniteV(rp) || rp.y < 0f) return;
            int key = (int)MathF.Round(rp.y * 200f);
            if (!axis.TryGetValue(key, out var ax)) axis[key] = ax = HumanoidTissue.AxisXZ(chain, key / 200f);
            float dx = rp.x - ax.x, dz = rp.z - ax.y;
            if (dx * dx + dz * dz < 1e-10f) return;
            float fy = Math.Clamp(rp.y / 0.02f - 0.5f, 0f, 98.999f), fs = (MathF.Atan2(dz, dx) + MathF.PI) / (MathF.PI / 8f) - 0.5f;
            int y0 = (int)fy, s0 = (int)MathF.Floor(fs);
            ty = fy - y0; ts = fs - s0;
            cell = y0 * 16 + (s0 & 15);
            way = ex * dx + ez * dz;
        }
        var w = new PressWarp { Chain = chain };
        void Add(Mesh mesh, TornHead.Part part)
        {
            if (mesh == null || part == null || part.P.Count == 0 || mesh.vertexCount != part.P.Count) return;
            int n = part.P.Count;
            var q = new WarpPart
            {
                M = mesh, Of = part, N = n, P = part.P.ToArray(), Nn = part.N.ToArray(), Out = new Vector3[n], Ty = new float[n], Ts = new float[n], Cell = new int[n], Pw = new Vector3[n], Nw = new Vector3[n],
                IlP = new Il2CppStructArray<UnityEngine.Vector3>(n), IlN = new Il2CppStructArray<UnityEngine.Vector3>(n)
            };
            for (int i = 0; i < n; i++) Where(q.P[i], out q.Cell[i], out q.Ty[i], out q.Ts[i], out q.Out[i]);
            w.Parts.Add(q);
        }
        Add(r.Mesh, r.Part);
        Add(r.PitMesh, r.PitPart);
        Add(r.GuardMesh, r.GuardPart);
        if (w.Parts.Count == 0) { r.PressSig = 1f; r.PressAt = Time.time + 9f; return false; }
        if (r.Tips != null && r.Tips.Count > 0)
        {
            int n = r.Tips.Count;
            r.PressTips = r.Tips.ToArray();
            w.TipsOut = new Vector3[n]; w.TipTy = new float[n]; w.TipTs = new float[n]; w.TipCell = new int[n];
            for (int i = 0; i < n; i++) Where(r.PressTips[i], out w.TipCell[i], out w.TipTy[i], out w.TipTs[i], out w.TipsOut[i]);
        }
        r.Warp = w;
        return true;
    }

    // is he pressed in where this hole is? (his skin isn't where his bones say there)
    private bool PressedThere(OpenWound o)
    {
        if (!Flattened(o.Id)) return false;
        for (int i = 0; i < o.Probes; i++) if (PressIn(o.Id, o.Chain, o.ProbeP[i]) > 0.004f) return true;
        return false;
    }

    private string PressedGoreStatus()
    {
        string s = $"our gore going on with the press: {pressWarpedSinceLog}x (most {pressWarpMost * 100f:0}% in, at most {pressWarpMsMost:0.0} ms a frame), holes made anew in a deeper dent {pressRemadeSinceLog}x";
        pressWarpedSinceLog = pressRemadeSinceLog = 0;
        pressWarpMost = 0f; pressWarpMsMost = 0.0;
        return s;
    }
}
