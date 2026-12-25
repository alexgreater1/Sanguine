using System;
using System.Collections.Generic;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Settled patches (0.6.4). The live fluid atlas holds a few hundred tiles, each with the whole
/// simulation's textures (~1 MB). When it is full and a tile has to make room (AllocIndex ->
/// Release), that tile is no longer frozen into a dried ghost stain: it is copied whole, at full
/// detail, into the settled store (~0.45 MB a tile: liquid depth, stain, age, oxidation, its
/// drawn depth/residue, floor shape, froth, clot skin and luminol trace; no flow, no ripples).
/// A settled tile is drawn by the same surface shader as a live one (its renderer's property
/// block points the shader's textures and _CFAtlas at the store), so a wet pool stays a wet pool.
/// It wakes up exactly as it was when blood lands on it or runs onto it (CreateTile /
/// CreateWallTile find it, SettledRevive: no floor scan needed, its state copied back by sim pass
/// 15 SETTLEIN with the settled time caught up), or, if it still holds liquid, when the camera
/// comes within WakeNear m and a live tile is free or dry. While settled it doesn't change (no
/// drying). When the store is full its oldest tile becomes a ghost stain as before (MakeGhost).
/// How many: Settings.SettledPatches (0 = off, 256, 1024), applied at the next level load.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SettledTile
    {
        public int Slot;
        public Tile T;                                         // the released tile (its Bed / Off and placing)
        public TileView View;
        public float At;                                       // Time.time it settled
        public float DriedAt;                                  // Time.time it was last dried to (DrySettled)
        public bool Liquid;                                    // held liquid when it settled
    }

    private RenderTexture stTmpState, stTmpShow;
    private int settledDryIdx, settledDried;
    private const int PassSettleDry = 16, PassSettleShow = 17;
    private const int DryPerFrame = 8;

    // (stage 2) settled tiles holding liquid dry on the live clock: each frame the next few in turn
    // (each about once a second or more often), in RunPasses (the drying settings are set there)
    private void DrySettled()
    {
        if (settled.Count == 0 || stState == null) return;
        float now = Time.time;
        float oxT = Settings.OxidiseTime();
        int done = 0, looked = 0;
        try
        {
            while (done < DryPerFrame && looked < settled.Count)
            {
                looked++;
                if (settledDryIdx >= settled.Count) settledDryIdx = 0;
                var s = settled[settledDryIdx++];
                float dt = now - s.DriedAt;
                if (!s.Liquid || dt < 1f) continue;
                if (stTmpState == null)
                {
                    stTmpState = MakeRT(R, R, RenderTextureFormat.ARGBHalf, FilterMode.Point, "CarlFlowSettledDryState");
                    stTmpShow = MakeRT(R, R, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowSettledDryShow");
                }
                Vector4 rect = SettledRect(s.Slot);
                Shader.SetGlobalVector(Id("_CFWake"), new Vector4(dt, oxT > 0f && oxT < 1e8f ? dt / oxT : 0f, s.T.IsWall ? 1f : 0f, 0));
                Shader.SetGlobalTexture(Id("_CFSrcBed"), stBed);
                Shader.SetGlobalTexture(Id("_CFSrc"), stState);
                Shader.SetGlobalVector(Id("_CFSrcRect"), rect);
                DrawQuads(stTmpState, PassSettleDry, FullRect, UnitRect);
                Shader.SetGlobalTexture(Id("_CFSrc2"), stTmpState);
                Shader.SetGlobalTexture(Id("_CFSrc3"), stShow);
                DrawQuads(stTmpShow, PassSettleShow, FullRect, UnitRect);
                CopyRect(stTmpState, FullRect, stState, rect);
                CopyRect(stTmpShow, FullRect, stShow, rect);
                s.DriedAt = now;
                settledDried++;
                done++;
                // surely dry by now (clotted, then its deepest liquid dried away): no more updates,
                // and it no longer wakes when the camera comes near
                float dryR = Settings.DryRateNow() + Settings.EvaporationNow();
                if (dryR > 0f && now - s.At > Settings.ClotTime() + s.T.MaxDepth / dryR + 5f) s.Liquid = false;
            }
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: settled blood stopped drying (it dries once woken): {e.Message}");
            foreach (var s in settled) s.Liquid = false;
        }
    }

    private RenderTexture stState, stBed, stShow, stFroth, stSkin, stTrace;
    private Texture2D noWave;
    private int stPerRow, stCap;
    private readonly List<SettledTile> settled = new();        // oldest first
    private readonly Stack<int> stFree = new();
    private readonly List<(int idx, int slot, float elapsed)> settleRestores = new();
    private bool settledBroken;
    private int settledMade, settledWoken, settledWokenNear, settledToGhosts;
    private float settledWakeTimer;
    private const int PassSettleIn = 15;
    private const float WakeNear = 4f;

    private int WantedSettledRows()
    {
        int want = Settings.SettledPatches.Value;
        if (want <= 0) return 0;
        want = Math.Clamp(want, 16, 1024);
        int rows = 4;
        while (rows * rows < want) rows *= 2;
        while (rows > 4 && rows * R > 8192) rows /= 2;
        return rows;
    }

    private bool SettledReady()
    {
        if (settledBroken || surfMat == null || sCur == null) return false;
        if (stState != null) return true;
        int rows = WantedSettledRows();
        if (rows <= 0) return false;
        try
        {
            stPerRow = rows;
            stCap = rows * rows;
            int px = rows * R;
            stState = MakeRT(px, px, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear, "CarlFlowSettledState");
            stBed = MakeRT(px, px, RenderTextureFormat.RGFloat, FilterMode.Point, "CarlFlowSettledBed");
            stShow = MakeRT(px, px, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowSettledShow");
            stFroth = MakeRT(px, px, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowSettledFroth");
            stSkin = MakeRT(px, px, RenderTextureFormat.RHalf, FilterMode.Point, "CarlFlowSettledSkin");
            stTrace = MakeRT(px, px, RenderTextureFormat.RHalf, FilterMode.Point, "CarlFlowSettledTrace");
            if (noWave == null)
            {
                noWave = MakeTex(4, 4, TextureFormat.RGBAFloat);       // zeros: settled blood doesn't ripple
                UploadRaw(noWave, new float[4 * 4 * 4]);
            }
            var prev = RenderTexture.active;
            foreach (var rt in new[] { stState, stBed, stShow, stFroth, stSkin, stTrace })
            {
                RenderTexture.active = rt;
                GL.Clear(false, true, Color.clear);
            }
            RenderTexture.active = prev;
            SettledMaterial();
            stFree.Clear();
            for (int i = stCap - 1; i >= 0; i--) stFree.Push(i);
            if (Settings.DebugLog.Value)
                Plugin.L.LogInfo($"Sanguine: settled patches store made: {stCap} patches ({px} px, ~{(long)px * px * 28 / (1024 * 1024)} MB)");
            return true;
        }
        catch (Exception e)
        {
            settledBroken = true;
            Plugin.L.LogWarning($"Sanguine: no settled patches (full tiles become stains as before): {e.Message}");
            return false;
        }
    }

    private Vector4 SettledRect(int slot)
    {
        float w = 1f / stPerRow;
        return new Vector4(slot % stPerRow * w, slot / stPerRow * w, w, w);
    }

    private void CopyRect(Texture src, Vector4 srcRect, RenderTexture dst, Vector4 dstRect, int pass = PassCopyRect)
    {
        Shader.SetGlobalTexture(Id("_CFSrc"), src);
        Shader.SetGlobalVector(Id("_CFSrcRect"), srcRect);
        DrawQuads(dst, pass, dstRect, UnitRect);
    }

    // Release, while the tile's blood is still in the live atlas: true = it settled (no ghost)
    private bool TrySettle(Tile t)
    {
        if (!t.Ready || t.Bed == null || !SettledReady()) return false;
        try
        {
            int slot;
            if (stFree.Count > 0) slot = stFree.Pop();
            else if (settled.Count > 0)
            {
                var old = settled[0];
                settled.RemoveAt(0);
                DemoteSettled(old, true);                            // the oldest becomes a dried stain
                slot = old.Slot;
            }
            else return false;

            var prev = RenderTexture.active;
            Vector4 src = TileRect(t.Index), dst = SettledRect(slot);
            CopyRect(sCur, src, stState, dst);
            CopyRect(bedRT, src, stBed, dst);
            CopyRect(showRT, src, stShow, dst);
            CopyRect(frCur, src, stFroth, dst);
            CopyRect(skCur, src, stSkin, dst);
            CopyRect(traceRT, src, stTrace, dst);
            RenderTexture.active = prev;

            // its renderer stays where it is, now drawing from the store
            var v = t.View;
            t.View = null;
            if (v == null) v = TakeView();
            v.SettledSlot = slot;
            v.Rect = SettledRect(slot);
            v.Info = new Vector4(t.IsWall ? 1f : 0f, t.IsCeiling ? 1f : 0f, 0, 0);
            v.Lod = -1;
            SetLod(v, LodFor(t, v, CameraPos()));
            v.Go.SetActive(true);
            settled.Add(new SettledTile { Slot = slot, T = t, View = v, At = Time.time, DriedAt = Time.time, Liquid = t.MaxDepth > 2e-5f || Time.time - t.LastWet < 1f });
            settledMade++;
            visDirty = true;
            return true;
        }
        catch (Exception e)
        {
            settledBroken = true;
            Plugin.L.LogWarning($"Sanguine: settled patches stopped (full tiles become stains as before): {e.Message}");
            return false;
        }
    }

    private Material settledMat;

    // the shader's textures and atlas size pointed at the settled store (a material of its own, so settled
    // patches are drawn together like the live ones: SetLod)
    private void SettledMaterial()
    {
        if (settledMat == null) settledMat = new Material(surfMat) { hideFlags = HideFlags.HideAndDontSave };
        settledMat.enableInstancing = true;
        settledMat.renderQueue = surfMat.renderQueue;
        if (settledSoft == null) settledSoft = SoftOf(settledMat);
        settledSoft.renderQueue = settledMat.renderQueue + 1;
        float px = stPerRow * R;
        foreach (var m in new[] { settledMat, settledSoft })
        {
            m.SetTexture(Id("_CFStateTex"), stState);
            m.SetTexture(Id("_CFBedTex"), stBed);
            m.SetTexture(Id("_CFShowTex"), stShow);
            m.SetTexture(Id("_CFFrothTex"), stFroth);
            m.SetTexture(Id("_CFSkinTex"), stSkin);
            m.SetTexture(Id("_CFTraceTex"), stTrace);
            m.SetTexture(Id("_CFWaveTex"), noWave);
            m.SetVector(Id("_CFAtlas"), new Vector4(px, 1f / px, R, stPerRow));
        }
    }

    // the settled tile's blood as a ghost stain (store full, or the clear-blood key: stain off)
    private void DemoteSettled(SettledTile s, bool stained)
    {
        try
        {
            var prev = RenderTexture.active;
            MakeGhost(s.T, stTrace, SettledRect(s.Slot), stShow, SettledRect(s.Slot), stained);
            RenderTexture.active = prev;
            settledToGhosts++;
        }
        catch { }
        FreeView(s.View);
    }

    // CreateTile / CreateWallTile: a settled tile at this place comes back as it was
    private bool SettledRevive(Tile t)
    {
        if (settled.Count == 0) return false;
        for (int i = settled.Count - 1; i >= 0; i--)
        {
            var s = settled[i];
            var o = s.T;
            if (o.IsWall != t.IsWall) continue;
            bool same = t.IsWall
                ? (o.Plane == t.Plane && o.Ix == t.Ix && o.Iz == t.Iz)
                  || ((o.Origin - t.Origin).sqrMagnitude < 0.25f * 0.25f && Vector3.Dot(o.N, t.N) > 0.95f)
                : o.Ix == t.Ix && o.Iz == t.Iz && MathF.Abs(o.BaseY - t.BaseY) < 0.9f;
            if (!same) continue;
            settled.RemoveAt(i);
            // its scanned surface, as it was (no new scan)
            t.Bed = o.Bed;
            t.Off = o.Off;
            t.Rough = o.Rough;
            if (t.Rough > 1) refineQueue.Add(t);                 // (157: it went before it was scanned in full)
            if (!t.IsWall) { t.BaseY = o.BaseY; t.Origin = new Vector3(t.X0, t.BaseY, t.Z0); }
            t.LastWet = s.Liquid ? Time.time : o.LastWet;
            t.MaxDepth = o.MaxDepth;
            t.Thin = o.Thin;
            t.Frothy = o.Frothy;
            settleRestores.Add((t.Index, s.Slot, Time.time - s.DriedAt));   // its slot is freed once copied back (only the time not yet dried is caught up)
            FreeView(s.View);
            settledWoken++;
            return true;
        }
        return false;
    }

    // RunPasses, after the new tiles' clears
    private void RunSettledRestores()
    {
        if (settleRestores.Count == 0) return;
        float oxT = Settings.OxidiseTime();
        foreach (var (idx, slot, elapsed) in settleRestores)
        {
            if (stState != null && slots[idx] != null)
            {
                Vector4 src = SettledRect(slot), dst = TileRect(idx);
                Shader.SetGlobalVector(Id("_CFWake"), new Vector4(elapsed, oxT > 0f && oxT < 1e8f ? elapsed / oxT : 0f, 0, 0));
                CopyRect(stState, src, sCur, dst, PassSettleIn);
                CopyRect(stState, src, sNext, dst, PassSettleIn);
                CopyRect(stBed, src, bedRT, dst);
                CopyRect(stShow, src, showRT, dst);
                CopyRect(stFroth, src, frCur, dst);
                CopyRect(stFroth, src, frNext, dst);
                CopyRect(stSkin, src, skCur, dst);
                CopyRect(stSkin, src, skNext, dst);
                CopyRect(stTrace, src, traceRT, dst);
            }
            stFree.Push(slot);
        }
        settleRestores.Clear();
    }

    // settled tiles that still hold liquid wake when the camera comes near (to dry, be walked
    // through, take footprints), one every 0.25 s, only when a live tile is free or dry (so two
    // wet tiles near the player can't keep swapping places)
    private void UpdateSettledWake()
    {
        if (settled.Count == 0 || (settledWakeTimer += Time.unscaledDeltaTime) < 0.25f) return;
        settledWakeTimer = 0f;
        if (!CameraPos(out Vector3 cam)) return;
        SettledTile best = null;
        float bestD = WakeNear;
        foreach (var s in settled)
        {
            if (!s.Liquid) continue;
            var t = s.T;
            float h = S * 0.5f;
            Vector3 mid = t.IsWall ? t.Origin + (t.U + t.V) * h : new Vector3(t.X0 + h, t.BaseY, t.Z0 + h);
            float d = Math.Max(0f, Vector3.Distance(mid, cam) - h * 1.41f);
            if (d < bestD) { bestD = d; best = s; }
        }
        if (best == null || !RoomToWake()) return;
        var o = best.T;
        Tile made = o.IsWall ? (o.Plane != null ? CreateWallTile(o.Plane, o.Ix, o.Iz) : null) : CreateTile(o.Ix, o.Iz, o.BaseY);
        if (made != null) settledWokenNear++;
        else if (settled.Contains(best)) best.Liquid = false;            // couldn't: don't keep trying it
    }

    private bool RoomToWake()
    {
        if (free.Count > 0) return true;
        float now = Time.time;
        foreach (var t in slots) if (t != null && t.Ready && now - t.LastWet >= 1f) return true;
        return false;
    }

    private void SettledOnClearBlood()
    {
        foreach (var s in settled) { DemoteSettled(s, false); stFree.Push(s.Slot); }   // luminol still finds them
        settled.Clear();
        settleRestores.Clear();
    }

    private void ClearSettled()
    {
        foreach (var s in settled) FreeView(s.View);
        settled.Clear();
        settleRestores.Clear();
        stFree.Clear();
        for (int i = stCap - 1; i >= 0; i--) stFree.Push(i);
        // SettledPatches changed: a new store next time one is needed
        if (stState != null && WantedSettledRows() != stPerRow)
        {
            foreach (var rt in new[] { stState, stBed, stShow, stFroth, stSkin, stTrace })
                try { rt.Release(); UnityEngine.Object.Destroy(rt); } catch { }
            stState = stBed = stShow = stFroth = stSkin = stTrace = null;
            stFree.Clear();
            stCap = 0;
        }
    }

    private void FreeView(TileView v)
    {
        if (v == null) return;
        v.SettledSlot = -1;
        ResetSeen(v.Vis, v.Renderer);
        try { v.Go.SetActive(false); } catch { }
        viewPool.Push(v);
    }

    private string SettledStatus() =>
        stState == null ? (Settings.SettledPatches.Value <= 0 ? "settled patches off" : "settled patches none yet")
        : $"settled patches (full detail, out of the live fluid) {settled.Count}/{stCap} (settled {settledMade}, woken by blood {settledWoken - settledWokenNear}, woken nearby {settledWokenNear}, made stains {settledToGhosts}, drying updates {settledDried})";
}
