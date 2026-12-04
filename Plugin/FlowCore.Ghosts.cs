using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarlFlow;

/// <summary>
/// Ghost patches (0.6.1): luminol's longer memory. The fluid atlas holds 256 tiles; when a full
/// atlas recycles one (Release), its luminol trace is copied into a separate ghost atlas
/// (GhostAtlasPx, half floats only: ~32 MB for 1024 more patches) and its surface kept as a light
/// 17x17 mesh. Ghosts draw nothing but the luminol glow (shader Hidden/CarlFlow/Ghost) and are
/// only switched on near sprayed luminol. A tile made again where a ghost lies takes its trace
/// back (restoreOps, after the new tile's clear) and the ghost goes. A new level clears them.
/// </summary>
internal sealed partial class FlowCore
{
    private const int GhostAtlasPx = 4096, GhostGrid = 16;

    private sealed class Ghost
    {
        public int Slot;
        public bool IsWall;
        public Vector3 Origin, N, Lo, Hi;
        public GameObject Go;
        public MeshRenderer Mr;
        public MeshFilter Mf;
        public Mesh Mesh;
        public bool Shown;
    }

    private Material ghostMat;
    private RenderTexture ghostTraceRT;
    private GameObject ghostRoot;
    private int ghostPerRow, ghostCap;
    private readonly List<Ghost> ghosts = new();                 // oldest first
    private readonly Stack<int> ghostFree = new();
    private readonly Stack<Ghost> ghostPool = new();             // objects and meshes to reuse
    private readonly List<(int idx, int slot)> restoreOps = new();
    private bool ghostsBroken, ghostBoxDirty;
    private int ghostsMade, ghostsRevived, ghostsShown;
    private Vector3[] gVerts;
    private Vector2[] gUv, gUv2;
    private int[] gTris;

    private const int PassCopyRect = 12;

    private bool GhostsReady()
    {
        if (ghostsBroken || ghostMat == null || traceRT == null) return false;
        if (ghostTraceRT != null) return true;
        try
        {
            ghostPerRow = Math.Max(1, GhostAtlasPx / R);
            ghostCap = ghostPerRow * ghostPerRow;
            ghostTraceRT = MakeRT(ghostPerRow * R, ghostPerRow * R, RenderTextureFormat.RHalf, FilterMode.Bilinear, "CarlFlowGhostTrace");
            var prev = RenderTexture.active;
            RenderTexture.active = ghostTraceRT;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
            for (int i = ghostCap - 1; i >= 0; i--) ghostFree.Push(i);
            ghostRoot = new GameObject("CarlFlowGhosts");
            UnityEngine.Object.DontDestroyOnLoad(ghostRoot);
            Shader.SetGlobalTexture(Id("_CFGhostTrace"), ghostTraceRT);
            Shader.SetGlobalVector(Id("_CFGhostAtlas"), new Vector4(1f / (ghostPerRow * R), 0, 0, 0));
            return true;
        }
        catch (Exception e)
        {
            ghostsBroken = true;
            Plugin.L.LogWarning($"Sanguine: no ghost patches for luminol: {e.Message}");
            return false;
        }
    }

    private Vector4 GhostRect(int slot)
    {
        float w = 1f / ghostPerRow;
        return new Vector4(slot % ghostPerRow * w, slot / ghostPerRow * w, w, w);
    }

    // called by Release while the tile's trace is still in traceRT
    private void MakeGhost(Tile t)
    {
        if (!t.Ready || t.Bed == null || !GhostsReady()) return;
        try
        {
            int slot;
            Ghost g;
            if (ghostFree.Count > 0) { slot = ghostFree.Pop(); g = ghostPool.Count > 0 ? ghostPool.Pop() : null; }
            else if (ghosts.Count > 0) { g = ghosts[0]; ghosts.RemoveAt(0); slot = g.Slot; }   // the oldest goes
            else return;

            // its trace, into the ghost atlas
            var prev = RenderTexture.active;
            Shader.SetGlobalTexture(Id("_CFSrc"), traceRT);
            Shader.SetGlobalVector(Id("_CFSrcRect"), TileRect(t.Index));
            DrawQuads(ghostTraceRT, PassCopyRect, GhostRect(slot), UnitRect);
            RenderTexture.active = prev;

            g ??= NewGhostObject();
            g.Slot = slot;
            g.IsWall = t.IsWall;
            g.Origin = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
            g.N = t.N;
            FillGhostMesh(g.Mesh, t);
            g.Go.transform.position = g.Origin;
            g.Go.transform.rotation = t.IsWall ? BasisRotation(t.U, t.N, t.V) : NoRotation();
            mpb.Clear();
            mpb.SetVector(Id("_TileRect"), GhostRect(slot));
            g.Mr.SetPropertyBlock(mpb);
            // a box round it, to switch it on near sprayed luminol
            Vector3 a = g.Origin, b = g.Origin + t.U * S + t.V * S;
            g.Lo = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z)) - new Vector3(0.5f, 0.6f, 0.5f);
            g.Hi = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z)) + new Vector3(0.5f, 0.6f, 0.5f);
            g.Shown = false;
            g.Go.SetActive(false);
            ghosts.Add(g);
            ghostsMade++;
            ghostBoxDirty = true;
        }
        catch (Exception e)
        {
            ghostsBroken = true;
            Plugin.L.LogWarning($"Sanguine: ghost patches for luminol stopped: {e.Message}");
        }
    }

    private Ghost NewGhostObject()
    {
        var go = new GameObject("CarlFlowGhost");
        go.transform.SetParent(ghostRoot.transform, false);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = ghostMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mf.sharedMesh = m;
        go.SetActive(false);
        return new Ghost { Go = go, Mr = mr, Mf = mf, Mesh = m };
    }

    // the tile's surface on a 17 x 17 grid (local y = height: floors over BaseY, walls out of the
    // plane); uv2.x = 0 at points over a gap or beside a step, whose triangles are clipped
    private void FillGhostMesh(Mesh m, Tile t)
    {
        int n = GhostGrid + 1;
        if (gVerts == null)
        {
            gVerts = new Vector3[n * n];
            gUv = new Vector2[n * n];
            gUv2 = new Vector2[n * n];
            gTris = new int[GhostGrid * GhostGrid * 6];
            int k = 0;
            for (int z = 0; z < GhostGrid; z++)
                for (int x = 0; x < GhostGrid; x++)
                {
                    int i = z * n + x;
                    gTris[k++] = i; gTris[k++] = i + n; gTris[k++] = i + 1;
                    gTris[k++] = i + 1; gTris[k++] = i + n; gTris[k++] = i + n + 1;
                }
        }
        float lo = float.MaxValue, hi = float.MinValue;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                int cx = Math.Min(R - 1, x * R / GhostGrid), cz = Math.Min(R - 1, z * R / GhostGrid);
                int c = cz * R + cx;
                bool open = MathF.Abs(t.Bed[c]) < 500f;
                float h = open ? (t.IsWall ? t.Off[c] : t.Off[c] - t.BaseY) : 0f;
                gVerts[i] = new Vector3(x * S / GhostGrid, h + 0.002f, z * S / GhostGrid);
                gUv[i] = new Vector2((float)x / GhostGrid, (float)z / GhostGrid);
                gUv2[i] = new Vector2(open ? 1f : 0f, 0f);
                if (open) { lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
            }
        // a step between neighbouring points: neither side draws across it
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                if (x + 1 < n && MathF.Abs(gVerts[i].y - gVerts[i + 1].y) > 0.06f) { gUv2[i] = default; gUv2[i + 1] = default; }
                if (z + 1 < n && MathF.Abs(gVerts[i].y - gVerts[i + n].y) > 0.06f) { gUv2[i] = default; gUv2[i + n] = default; }
            }
        if (lo > hi) { lo = 0f; hi = 0f; }
        m.vertices = gVerts;
        m.uv = gUv;
        m.uv2 = gUv2;
        m.triangles = gTris;
        m.bounds = new Bounds(new Vector3(S / 2, (lo + hi) / 2, S / 2), new Vector3(S, hi - lo + 0.1f, S));
    }

    // a tile is being made again where a ghost lies: it takes the trace back (after its clear)
    private void GhostRevive(Tile t)
    {
        if (ghosts.Count == 0) return;
        Vector3 o = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
        for (int i = ghosts.Count - 1; i >= 0; i--)
        {
            var g = ghosts[i];
            if (g.IsWall != t.IsWall) continue;
            bool same = t.IsWall
                ? (g.Origin - o).sqrMagnitude < 0.25f * 0.25f && Vector3.Dot(g.N, t.N) > 0.95f
                : MathF.Abs(g.Origin.x - o.x) < 0.05f && MathF.Abs(g.Origin.z - o.z) < 0.05f && MathF.Abs(g.Origin.y - o.y) < 0.9f;
            if (!same) continue;
            ghosts.RemoveAt(i);
            g.Go.SetActive(false);
            g.Shown = false;
            ghostPool.Push(g);
            restoreOps.Add((t.Index, g.Slot));                  // its slot is freed once copied back
            ghostsRevived++;
            return;
        }
    }

    // RunPasses, after the new tiles' clears
    private void RunGhostRestores()
    {
        if (restoreOps.Count == 0) return;
        foreach (var (idx, slot) in restoreOps)
        {
            if (ghostTraceRT != null && slots[idx] != null)
            {
                Shader.SetGlobalTexture(Id("_CFSrc"), ghostTraceRT);
                Shader.SetGlobalVector(Id("_CFSrcRect"), GhostRect(slot));
                DrawQuads(traceRT, PassCopyRect, TileRect(idx), UnitRect);
            }
            ghostFree.Push(slot);
        }
        restoreOps.Clear();
    }

    // switched on only near sprayed luminol (UpdateLuminol)
    private void ShowGhosts(bool any, Vector3 lo, Vector3 hi)
    {
        if (ghosts.Count == 0) return;
        if (!any)
        {
            if (ghostsShown == 0) return;
            foreach (var g in ghosts) if (g.Shown) { g.Go.SetActive(false); g.Shown = false; }
            ghostsShown = 0;
            return;
        }
        if (!ghostBoxDirty) return;
        ghostBoxDirty = false;
        ghostsShown = 0;
        foreach (var g in ghosts)
        {
            bool on = g.Lo.x < hi.x && g.Hi.x > lo.x && g.Lo.y < hi.y && g.Hi.y > lo.y && g.Lo.z < hi.z && g.Hi.z > lo.z;
            if (on != g.Shown) { g.Go.SetActive(on); g.Shown = on; }
            if (on) ghostsShown++;
        }
    }

    private void ClearGhosts()
    {
        foreach (var g in ghosts)
        {
            try { g.Go.SetActive(false); } catch { }
            g.Shown = false;
            ghostPool.Push(g);
        }
        ghosts.Clear();
        restoreOps.Clear();
        ghostFree.Clear();
        for (int i = ghostCap - 1; i >= 0; i--) ghostFree.Push(i);
        ghostsShown = 0;
    }

    private string GhostStatus() =>
        ghostTraceRT == null ? "ghost patches none yet" : $"ghost patches {ghosts.Count}/{ghostCap} (made {ghostsMade}, taken back {ghostsRevived}, shown {ghostsShown})";
}
