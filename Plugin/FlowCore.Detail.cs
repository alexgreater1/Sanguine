using System;
using System.Collections.Generic;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (158) How fine a mesh each patch of blood gets. What makes big messes slow is the meshes: 64 patches filling the view cost
/// 17 ms with one point a cell, 8.4 at half that, 5.4 at a quarter and 4.1 at an eighth (TempCost.Floor, 1440p, MSAA 4), and
/// the pictures hardly differ (0.02 / 0.06 / 0.19 % of the pixels): outlines, rims and ripples are drawn per pixel. Level ground
/// already took coarse ones; uneven ground (a track bed, rubble, a platform's edge) kept fine ones out to 10 m, whether it needed
/// them or not. Now each uneven patch is measured once: the coarsest mesh that still follows its ground (Fit). And there is a
/// budget for all in front of the camera together: past it every patch steps down a little sooner.
/// </summary>
internal sealed partial class FlowCore
{
    // to the patch's nearest part (m). Uneven ground whose steps need it / level ground (and uneven ground a coarse mesh fits)
    private static readonly float[] LodFrom = { 1.2f, 3.5f, 8f, 18f };
    private static readonly float[] LodFromFlat = { 0.5f, 1.4f, 3.2f, 8f };
    // ms a patch in view (an RTX 3080 at 1440p with MSAA 4), by detail
    private static readonly float[] LodCost = { 0.22f, 0.08f, 0.031f, 0.011f, 0.004f };
    private const float DetailBudget = 1.9f, DetailBudgetSlow = 0.8f;      // (187: 2.4 / 1.2)
    private float detailTight = 1f, detailCost;
    private float[] fitP;

    // The coarsest of the meshes (0 = one point a cell) that still follows t's ground: nearly nowhere more than 4 mm off it, and nearly
    // nothing lost beside a step (the shader drops the quads that span one).
    private int FitDetail(Tile t)
    {
        if (t.Bed == null) return 0;
        const float off = 0.004f, blocked = 500f;
        for (int lod = 3; lod >= 1; lod--)
        {
            int g = Math.Max(8, gridQuads >> lod), n = g + 1;
            if (fitP == null || fitP.Length < n * n) fitP = new float[n * n];
            float per = (R + 1f) / g, jump = 0.015f * R / g;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    fitP[z * n + x] = GroundAt(t, Math.Clamp(x * per - 1f, 0f, R - 1f), Math.Clamp(z * per - 1f, 0f, R - 1f));
            int bad = 0, allowed = (int)(R * R / 2 * 0.004f);
            for (int cz = 0; cz < R && bad <= allowed; cz++)
                for (int cx = cz & 1; cx < R; cx += 2)
                {
                    int c = cz * R + cx;
                    if (MathF.Abs(t.Bed[c]) > blocked) continue;                     // (not drawn anyway)
                    float h = t.IsWall ? (t.Off != null ? t.Off[c] : 0f) : t.Bed[c];
                    float fx = (cx + 1f) / per, fz = (cz + 1f) / per;
                    int ix = Math.Min(g - 1, (int)fx), iz = Math.Min(g - 1, (int)fz), i = iz * n + ix;
                    fx -= ix; fz -= iz;
                    float a = fitP[i], b = fitP[i + 1], d = fitP[i + n], e = fitP[i + n + 1];
                    float lo = Math.Min(Math.Min(a, b), Math.Min(d, e)), hi = Math.Max(Math.Max(a, b), Math.Max(d, e));
                    if (hi > blocked || lo < -blocked) { if (!t.IsWall) bad++; continue; }
                    if (hi - lo > jump) { bad++; continue; }
                    float at = a + (b - a) * fx, to = d + (e - d) * fx;
                    if (MathF.Abs(at + (to - at) * fz - h) > off) bad++;
                }
            if (bad <= allowed) return lod;
        }
        return 0;
    }

    // the ground at (x, z) in cells, blended as the shader does (BedSmooth); > 500 where it is blocked
    private float GroundAt(Tile t, float x, float z)
    {
        int x0 = (int)x, z0 = (int)z, x1 = Math.Min(x0 + 1, R - 1), z1 = Math.Min(z0 + 1, R - 1);
        int near = (int)(z + 0.5f) * R + (int)(x + 0.5f);
        if (MathF.Abs(t.Bed[near]) > 500f) return 1000f;
        float H(int c) => t.IsWall ? (t.Off != null ? t.Off[c] : 0f) : t.Bed[c];
        int a = z0 * R + x0, b = z0 * R + x1, d = z1 * R + x0, e = z1 * R + x1;
        if (MathF.Abs(t.Bed[a]) > 500f || MathF.Abs(t.Bed[b]) > 500f || MathF.Abs(t.Bed[d]) > 500f || MathF.Abs(t.Bed[e]) > 500f) return H(near);
        float fx = x - x0, fz = z - z0;
        float p = H(a) + (H(b) - H(a)) * fx, q = H(d) + (H(e) - H(d)) * fx;
        return p + (q - p) * fz;
    }

    private Vector3 TileMid(Tile t)
    {
        float h = S * 0.5f;
        return t.IsWall
            ? new Vector3(t.Origin.x + (t.U.x + t.V.x) * h, t.Origin.y + (t.U.y + t.V.y) * h, t.Origin.z + (t.U.z + t.V.z) * h)
            : new Vector3(t.X0 + h, t.BaseY, t.Z0 + h);
    }

    private int LodFor(Tile t, TileView v, Vector3? cam, Vector3 ahead = default)
    {
        if (v.Vis.Hidden) return lodMesh.Length - 1;                    // behind something: kept drawn, nearly free (FlowCore.Seen.cs)
        if (cam is not Vector3 c) return 0;
        var to = TileMid(t) - c;
        float far = to.magnitude, d = Math.Max(0f, far - S * 0.7f);     // to its nearest corner, about
        int lod;
        if (t.Flat && t.Thin) lod = soakZones.Count > 0 && d < 6f ? lodMesh.Length - 2 : lodMesh.Length - 1;   // (the kind of floor comes per point)
        else
        {
            float at = d / detailTight;
            int even = Step(LodFromFlat, at, v.Lod);
            if (t.Flat) lod = even;
            else
            {
                if (t.Thin) even = lodMesh.Length - 1;
                lod = Math.Max(Step(LodFrom, at, v.Lod), Math.Min(even, t.Fit));
            }
        }
        // (behind the camera: not drawn at all, so not in the budget)
        if (far < S || Vector3.Dot(to, ahead) > -0.2f * far) detailCost += LodCost[lod];
        return lod;

        static int Step(float[] from, float d, int was)
        {
            int k = 0;
            // a little hysteresis, so a patch right at the distance doesn't flip back and forth
            while (k < from.Length && d > from[k] * (was > k ? 0.9f : 1.1f)) k++;
            return k;
        }
    }

    private void UpdateLods()
    {
        var cam = CameraPos();
        if (cam == null) return;
        Vector3 ahead = default;
        try { if (viewCam != null && !viewCam.WasCollected) ahead = viewCam.transform.forward; } catch { }
        detailCost = 0f;
        foreach (var t in slots)
            if (t?.View != null) SetLod(t.View, LodFor(t, t.View, cam, ahead));
        foreach (var s in settled) if (s.View != null) SetLod(s.View, LodFor(s.T, s.View, cam, ahead));
        // over the budget: all of them step down sooner, till they fit; back up slowly once there is room
        float budget = Settings.KeepFrameRate.Value && leanFrame > 0.0110f ? DetailBudgetSlow : DetailBudget;
        if (detailCost > budget) detailTight = Math.Max(0.2f, detailTight * 0.95f);
        else if (detailCost < budget * 0.75f) detailTight = Math.Min(1f, detailTight * 1.01f);
    }

    private string DetailStatus()
    {
        int[] n = new int[lodMesh.Length];
        foreach (var t in slots) if (t?.View != null && t.View.Lod >= 0 && t.View.Lod < n.Length) n[t.View.Lod]++;
        foreach (var s in settled) if (s.View != null && s.View.Lod >= 0 && s.View.Lod < n.Length) n[s.View.Lod]++;
        return $"tile meshes by detail full {n[0]}/half {n[1]}/quarter {n[2]}/eighth {n[3]}/sixteenth {n[4]} (about {detailCost:0.0} ms of drawing on a fast card, distances x{detailTight:0.00})";
    }
}