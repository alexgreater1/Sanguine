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
/// Ghost patches (0.6.1): luminol's longer memory. Since 0.6.3 also the blood's: a ghost keeps
/// showing the blood its tile held as a dried stain (shader Hidden/CarlFlow/Stain, the ghost
/// atlas's g channel = depth + residue in mm, copied by sim pass 13), so a map covered in blood
/// stays covered after the fluid needs the tile elsewhere; a tile made there again takes the
/// stain back into its state (pass 14). How many: Settings.StainPatches (256 / 1024 / 4096,
/// applied when ClearAll runs). Older notes: The fluid atlas holds 256 tiles; when a full
/// atlas recycles one (Release), its luminol trace is copied into a separate ghost atlas
/// (GhostAtlasPx, half floats only: ~32 MB for 1024 more patches) and its surface kept as a light
/// 17x17 mesh. Ghosts draw nothing but the luminol glow (shader Hidden/CarlFlow/Ghost) and are
/// only switched on near sprayed luminol. A tile made again where a ghost lies takes its trace
/// back (restoreOps, after the new tile's clear) and the ghost goes. A new level clears them.
/// </summary>
internal sealed partial class FlowCore
{
    private const int GhostGrid = 16;

    private sealed class Ghost
    {
        public int Slot;
        public bool IsWall;
        public Vector3 Origin, N, U, V;
        public Vector3[] P;                                     // its surface (world): four corners a quad
        public Vector2[] Uv;                                    // .. places in the ghost atlas
        public bool Stained;                                    // its stain on show (off after the game's clear-blood key)
        public GhostGroup In;
    }

    // (0.6.4) ghosts near one another are drawn as one mesh: up to 1024 of them one by one took the
    // processor 1.9 ms a frame (768 on an i9), together 0.3
    private sealed class GhostGroup
    {
        public (int, int, int) Key;
        public readonly List<Ghost> Of = new();
        public GameObject Go;
        public MeshRenderer Mr;
        public Mesh Mesh;
        public Vector3 Lo, Hi;
        public bool Dirty, Glows;                               // Glows: luminol was sprayed near it
        public int Mats = -1;
    }
    private const int GhostsInGroup = 32;
    private readonly Dictionary<(int, int, int), List<GhostGroup>> ghostGroups = new();
    private readonly List<GhostGroup> ghostDirty = new();
    private readonly Stack<GhostGroup> ghostGroupPool = new();
    private int ghostGroupCount;
    private Material ghostMat, stainMat;
    private Il2CppReferenceArray<Material> ghostStainOnly, ghostStainAndGlow, ghostGlowOnly;
    private RenderTexture ghostTraceRT;
    private GameObject ghostRoot;
    private int ghostPerRow, ghostCap;
    private readonly List<Ghost> ghosts = new();                 // oldest first
    private readonly Stack<int> ghostFree = new();
    private readonly List<(int idx, int slot, bool stained)> restoreOps = new();
    private bool ghostsBroken, ghostBoxDirty;
    private int ghostsMade, ghostsRevived, ghostsShown;

    private const int PassCopyRect = 12, PassStainOut = 13, PassStainIn = 14;

    // ghost atlas rows for the StainPatches setting (a power of two, within the GPU's texture size)
    private int WantedGhostRows()
    {
        int want = Math.Clamp(Settings.StainPatches.Value, 64, 4096);
        int rows = 8;
        while (rows * rows < want) rows *= 2;
        const int maxPx = 8192;                                 // (SystemInfo.maxTextureSize is stripped in the game; DX11 does 16384)
        while (rows > 8 && rows * R > maxPx) rows /= 2;
        return rows;
    }

    private bool GhostsReady()
    {
        if (ghostsBroken || (ghostMat == null && stainMat == null) || traceRT == null) return false;
        if (ghostTraceRT != null) return true;
        try
        {
            ghostPerRow = WantedGhostRows();
            ghostCap = ghostPerRow * ghostPerRow;
            // r = luminol trace, g = the stain shown (mm)
            ghostTraceRT = MakeRT(ghostPerRow * R, ghostPerRow * R, RenderTextureFormat.RGHalf, FilterMode.Bilinear, "CarlFlowGhostTrace");
            if (stainMat != null && ghostStainOnly == null)
            {
                ghostStainOnly = new Il2CppReferenceArray<Material>(1);
                ghostStainOnly[0] = stainMat;
                if (ghostMat != null)
                {
                    ghostGlowOnly = new Il2CppReferenceArray<Material>(1);
                    ghostGlowOnly[0] = ghostMat;
                    ghostStainAndGlow = new Il2CppReferenceArray<Material>(2);
                    ghostStainAndGlow[0] = stainMat;
                    ghostStainAndGlow[1] = ghostMat;
                }
            }
            ghostFree.Clear();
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
    private void MakeGhost(Tile t) => MakeGhost(t, traceRT, TileRect(t.Index), showRT, TileRect(t.Index), true);

    // (0.6.4) also from the settled store (FlowCore.Settled.cs): its trace and drawn blood from there
    private void MakeGhost(Tile t, Texture traceSrc, Vector4 traceRect, Texture showSrc, Vector4 showRect, bool stained)
    {
        if (!t.Ready || t.Bed == null || !GhostsReady()) return;
        try
        {
            int slot;
            Ghost g;
            if (ghostFree.Count > 0) { slot = ghostFree.Pop(); g = new Ghost(); }
            else if (ghosts.Count > 0) { g = ghosts[0]; ghosts.RemoveAt(0); slot = g.Slot; LeaveGroup(g); }   // the oldest goes
            else return;

            // its trace, into the ghost atlas
            var prev = RenderTexture.active;
            Shader.SetGlobalTexture(Id("_CFSrc"), traceSrc);
            Shader.SetGlobalVector(Id("_CFSrcRect"), traceRect);
            DrawQuads(ghostTraceRT, PassCopyRect, GhostRect(slot), UnitRect);
            // and the blood drawn there, kept on show as a dried stain
            Shader.SetGlobalTexture(Id("_CFSrc"), showSrc);
            Shader.SetGlobalVector(Id("_CFSrcRect"), showRect);
            DrawQuads(ghostTraceRT, PassStainOut, GhostRect(slot), UnitRect);
            RenderTexture.active = prev;

            g.Slot = slot;
            g.IsWall = t.IsWall;
            g.Origin = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
            g.N = t.N;
            g.U = t.U;
            g.V = t.V;
            g.Stained = stained;
            GhostSurface(g, t);
            JoinGroup(g);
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

    // The tile's surface as quads (four points each): a level one (nearly all floors) as one, else split in four, and those again,
    // wherever the ground isn't level within 4 mm, down to a sixteenth of the patch; the ones over a gap or a step aren't there.
    // (158: it was a 16 x 16 grid as soon as one place wasn't level: a thousand old stains round a track bed were half a million
    // triangles, 4 ms a frame.)
    private readonly List<Vector3> gsP = new();
    private readonly List<Vector2> gsUv = new();
    private void GhostSurface(Ghost g, Tile t)
    {
        Vector4 rect = GhostRect(g.Slot);
        float hp = 0.5f / (ghostPerRow * R);
        Vector3 up = t.IsWall ? t.N : new Vector3(0f, 1f, 0f), u = t.IsWall ? t.U : new Vector3(1f, 0f, 0f), v = t.IsWall ? t.V : new Vector3(0f, 0f, 1f);
        gsP.Clear();
        gsUv.Clear();
        float High(int c) => t.IsWall ? t.Off[c] : t.Off[c] - t.BaseY;
        Part(0, 0, R);
        g.P = gsP.ToArray();
        g.Uv = gsUv.ToArray();

        void Part(int x0, int z0, int size)
        {
            int x1 = x0 + size, z1 = z0 + size, step = size >= 64 ? 2 : 1;
            float lo = float.MaxValue, hi = float.MinValue;
            bool all = true, some = false;
            for (int z = z0; z < z1; z += step)
                for (int x = x0 + (step == 2 ? z / 2 & 1 : 0); x < x1; x += step)
                {
                    int c = z * R + x;
                    if (MathF.Abs(t.Bed[c]) >= 500f) { all = false; continue; }
                    some = true;
                    float h = High(c);
                    if (h < lo) lo = h;
                    if (h > hi) hi = h;
                }
            if (!some) return;
            bool least = size <= R / GhostGrid;
            if (all && hi - lo <= 0.004f || least)
            {
                if (hi - lo > 0.06f) return;                         // a step inside it: not drawn across
                float a = hi, b = hi, d = hi, e = hi;
                if (hi - lo > 0.004f && all)
                {
                    // (a slope: its corners at their own heights)
                    a = High(z0 * R + x0); b = High(z0 * R + x1 - 1); d = High((z1 - 1) * R + x0); e = High((z1 - 1) * R + x1 - 1);
                }
                Add(x0, z0, a); Add(x1, z0, b); Add(x0, z1, d); Add(x1, z1, e);
                return;
            }
            int half = size / 2;
            Part(x0, z0, half);
            Part(x0 + half, z0, half);
            Part(x0, z0 + half, half);
            Part(x0 + half, z0 + half, half);
        }
        void Add(int x, int z, float h)
        {
            float fx = (float)x / R, fz = (float)z / R;
            gsP.Add(g.Origin + u * (fx * S) + v * (fz * S) + up * (h + 0.002f));
            gsUv.Add(new Vector2(rect.x + hp + fx * (rect.z - 2f * hp), rect.y + hp + fz * (rect.w - 2f * hp)));
        }
    }
    // ---- groups

    private void JoinGroup(Ghost g)
    {
        Vector3 c = g.Origin + (g.U + g.V) * (S * 0.5f);
        var key = ((int)MathF.Floor(c.x / 8f), (int)MathF.Floor(c.y / 5f), (int)MathF.Floor(c.z / 8f));
        if (!ghostGroups.TryGetValue(key, out var list)) ghostGroups[key] = list = new List<GhostGroup>();
        GhostGroup into = null;
        foreach (var q in list) if (q.Of.Count < GhostsInGroup) { into = q; break; }
        if (into == null)
        {
            into = ghostGroupPool.Count > 0 ? ghostGroupPool.Pop() : NewGhostGroup();
            into.Key = key;
            into.Glows = false;
            list.Add(into);
            ghostGroupCount++;
        }
        into.Of.Add(g);
        g.In = into;
        GroupChanged(into);
    }

    private void LeaveGroup(Ghost g)
    {
        if (g.In == null) return;
        g.In.Of.Remove(g);
        GroupChanged(g.In);
        g.In = null;
    }

    private void GroupChanged(GhostGroup q)
    {
        if (q.Dirty) return;
        q.Dirty = true;
        ghostDirty.Add(q);
    }

    private GhostGroup NewGhostGroup()
    {
        var go = new GameObject("CarlFlowGhosts");
        go.transform.SetParent(ghostRoot.transform, false);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = stainMat ?? ghostMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mf.sharedMesh = m;
        go.SetActive(false);
        return new GhostGroup { Go = go, Mr = mr, Mesh = m };
    }

    private Vector3[] ggP;
    private Vector2[] ggUv, ggFlag;
    private int[] ggTri;

    // the groups something joined or left since: their meshes made again (once a frame, before it is drawn)
    private void RebuildGhostGroups()
    {
        if (ghostDirty.Count == 0) return;
        foreach (var q in ghostDirty)
        {
            q.Dirty = false;
            try { RebuildGhostGroup(q); }
            catch (Exception e)
            {
                ghostsBroken = true;
                Plugin.L.LogWarning($"Sanguine: old stains stopped being kept: {e.Message}");
                break;
            }
        }
        ghostDirty.Clear();
    }

    private void RebuildGhostGroup(GhostGroup q)
    {
        if (q.Of.Count == 0)
        {
            q.Go.SetActive(false);
            if (ghostGroups.TryGetValue(q.Key, out var list) && list.Remove(q))
            {
                ghostGroupCount--;
                ghostGroupPool.Push(q);
                if (list.Count == 0) ghostGroups.Remove(q.Key);
            }
            return;
        }
        int nv = 0, nt = 0;
        foreach (var g in q.Of) { nv += g.P.Length; nt += g.P.Length / 4 * 6; }
        if (nv == 0) { q.Mesh.Clear(); q.Go.SetActive(false); q.Lo = q.Hi = q.Of[0].Origin; return; }
        // (exactly sized: a mesh takes whole arrays; kept only if the size is the same as last time)
        if (ggP == null || ggP.Length != nv) { ggP = new Vector3[nv]; ggUv = new Vector2[nv]; ggFlag = new Vector2[nv]; }
        if (ggTri == null || ggTri.Length != nt) ggTri = new int[nt];
        Vector3 lo = new(1e9f, 1e9f, 1e9f), hi = new(-1e9f, -1e9f, -1e9f);
        int v = 0, k = 0;
        foreach (var g in q.Of)
        {
            for (int i = 0; i < g.P.Length; i++)
            {
                var p = g.P[i];
                ggP[v + i] = p;
                ggUv[v + i] = g.Uv[i];
                ggFlag[v + i] = new Vector2(1f, g.Stained ? 1f : 0f);
                if (p.x < lo.x) lo.x = p.x; if (p.y < lo.y) lo.y = p.y; if (p.z < lo.z) lo.z = p.z;
                if (p.x > hi.x) hi.x = p.x; if (p.y > hi.y) hi.y = p.y; if (p.z > hi.z) hi.z = p.z;
            }
            for (int i = v; i < v + g.P.Length; i += 4)
            {
                ggTri[k++] = i; ggTri[k++] = i + 2; ggTri[k++] = i + 1;
                ggTri[k++] = i + 1; ggTri[k++] = i + 2; ggTri[k++] = i + 3;
            }
            v += g.P.Length;
        }
        q.Lo = lo;
        q.Hi = hi;
        q.Mesh.Clear();
        q.Mesh.vertices = ggP.Il();
        q.Mesh.uv = ggUv.Il();
        q.Mesh.uv2 = ggFlag.Il();
        q.Mesh.triangles = ggTri;
        q.Mesh.bounds = new Bounds((lo + hi) * 0.5f, hi - lo + new Vector3(0.1f, 0.1f, 0.1f));
        GroupLook(q);
    }

    // its stains (if any is kept and the shader loaded) and/or the luminol glow (near sprayed luminol)
    private void GroupLook(GhostGroup q)
    {
        bool stain = false;
        if (ghostStainOnly != null) foreach (var g in q.Of) stain |= g.Stained;
        bool glow = q.Glows && ghostMat != null;
        int want = (stain ? 1 : 0) | (glow ? 2 : 0);
        if (want == 0) { q.Go.SetActive(false); return; }
        var mats = want == 3 ? ghostStainAndGlow : want == 1 ? ghostStainOnly : ghostGlowOnly;
        if (mats != null && q.Mats != want) { q.Mr.sharedMaterials = mats; q.Mats = want; }
        q.Go.SetActive(true);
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
            LeaveGroup(g);
            restoreOps.Add((t.Index, g.Slot, g.Stained));                  // its slot is freed once copied back
            ghostsRevived++;
            return;
        }
    }

    // RunPasses, after the new tiles' clears
    private void RunGhostRestores()
    {
        if (restoreOps.Count == 0) return;
        foreach (var (idx, slot, stained) in restoreOps)
        {
            if (ghostTraceRT != null && slots[idx] != null)
            {
                Shader.SetGlobalTexture(Id("_CFSrc"), ghostTraceRT);
                Shader.SetGlobalVector(Id("_CFSrcRect"), GhostRect(slot));
                DrawQuads(traceRT, PassCopyRect, TileRect(idx), UnitRect);
                if (stainMat != null && stained)
                {
                    // its stain back into the new tile's state (both halves of the ping-pong)
                    DrawQuads(sCur, PassStainIn, TileRect(idx), UnitRect);
                    DrawQuads(sNext, PassStainIn, TileRect(idx), UnitRect);
                }
            }
            ghostFree.Push(slot);
        }
        restoreOps.Clear();
    }

    // the glow is switched on only near sprayed luminol (UpdateLuminol)
    private void ShowGhosts(bool any, Vector3 lo, Vector3 hi)
    {
        if (ghosts.Count == 0 || (!any && ghostsShown == 0) || (any && !ghostBoxDirty)) return;
        ghostBoxDirty = false;
        ghostsShown = 0;
        foreach (var list in ghostGroups.Values)
            foreach (var q in list)
            {
                if (q.Dirty) { ghostBoxDirty = true; continue; }        // (its box isn't known yet)
                bool on = any && q.Lo.x - 0.5f < hi.x && q.Hi.x + 0.5f > lo.x && q.Lo.y - 0.5f < hi.y && q.Hi.y + 0.5f > lo.y && q.Lo.z - 0.5f < hi.z && q.Hi.z + 0.5f > lo.z;
                if (on != q.Glows) { q.Glows = on; GroupLook(q); }
                if (on) ghostsShown += q.Of.Count;
            }
    }

    // the game's clear-blood key: the stains go, luminol still finds them (ClearBlood)
    private void ClearGhostStains()
    {
        foreach (var g in ghosts)
        {
            if (!g.Stained) continue;
            g.Stained = false;
            if (g.In != null) GroupChanged(g.In);
        }
    }

    private void ClearGhosts()
    {
        foreach (var list in ghostGroups.Values)
            foreach (var q in list)
            {
                q.Of.Clear();
                q.Dirty = false;
                try { q.Go.SetActive(false); } catch { }
                ghostGroupPool.Push(q);
            }
        ghostGroups.Clear();
        ghostDirty.Clear();
        ghostGroupCount = 0;
        ghosts.Clear();
        restoreOps.Clear();
        ghostFree.Clear();
        for (int i = ghostCap - 1; i >= 0; i--) ghostFree.Push(i);
        ghostsShown = 0;
        // StainPatches changed: a new ghost atlas next time one is needed
        if (ghostTraceRT != null && WantedGhostRows() != ghostPerRow)
        {
            try { ghostTraceRT.Release(); UnityEngine.Object.Destroy(ghostTraceRT); } catch { }
            ghostTraceRT = null;
            ghostFree.Clear();
            ghostCap = 0;
        }
    }

    private string GhostStatus() =>
        ghostTraceRT == null ? "ghost patches none yet" : $"ghost patches (old blood kept as stains{(ghostStainOnly == null ? ", NOT: no stain shader" : "")}) {ghosts.Count}/{ghostCap} (made {ghostsMade}, taken back {ghostsRevived}, shown {ghostsShown}, drawn as {ghostGroupCount} meshes)";
}
