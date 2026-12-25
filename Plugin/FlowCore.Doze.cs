using System;
using System.Collections.Generic;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Patches sleep (0.6.4; players: "it's laggy"). Every pass of the sim went over every live patch at every step, up
/// to 6 steps a frame, even where the blood had lain still for minutes: 1.7 ms a frame and 1 ms a step on an RTX
/// 3080 with all 256, several times that on smaller cards (and the slower the frames, the more steps in each).
/// Now only patches where something is going on are simulated, and the ones beside them (so blood has somewhere to
/// go): freshly bled on, pushed through, wiped, rinsed, or with blood still changing place (the stats pass adds
/// that up twice a second). A pool creeps for minutes after it looks still, so "still" is under ~0.1 ml/s, not zero.
///
/// Asleep, both halves of every ping-pong pair hold the same picture, so the swapping goes on over them; every
/// couple of seconds each one's drying, clotting and darkening is caught up in one go (the settled store's pass).
/// </summary>
internal sealed partial class FlowCore
{
    private const int PassDozeSkin = 20;
    private const float AwakeFor = 1.6f;                        // s after the last thing that happened on it
    private const int StatsPerTile = 3;
    private readonly List<Vector4> coverRects = new(), statRects = new();   // sleeping patches whose part of the wetness map / stats must be drawn again
    private readonly List<Vector4> mapDraw = new();
    private int[] dozeWant;                                     // per slot: 0 sleep, 1 beside an active one, 2 active
    private int awakeNow, activeNow, sleptSinceLog, wokenSinceLog, dozedSinceLog, dozeNext;
    private Vector4 simSigA, simSigB;
    private float simSigAt = -99f;
    private bool dozeBroken;

    /// something happens on t: it is simulated for a while
    private static void Stir(Tile t, float now) { if (t != null) t.StirredAt = now; }

    // Which patches are simulated this frame. In RunPasses: the pushers' mask is made, the passes not yet run.
    private void UpdateDoze(bool pushing)
    {
        float now = Time.time;
        int n = slots.Length;
        dozeWant ??= new int[n];

        // settings that decide how blood flows: everything wakes when one changes
        var a = new Vector4(Settings.ThickNow, Settings.Gravity.Value, Settings.SpreadDepth.Value, Settings.WallStick.Value);
        var b = new Vector4(Settings.YieldDepth.Value, Settings.FrontDepth.Value, Settings.FlowDamping.Value, Settings.PoolTendrils.Value);
        if (Differ(a, simSigA) || Differ(b, simSigB)) { simSigA = a; simSigB = b; simSigAt = now; }
        bool all = dozeBroken || !Settings.SleepStillBlood.Value || now - simSigAt < 3f;

        for (int i = 0, k = Math.Min(splatB.Count, MaxSplats * 2); i < k; i++)
        {
            int ti = (int)splatB[i].x;
            if ((uint)ti < (uint)n) Stir(slots[ti], now);
        }
        activeNow = 0;
        for (int i = 0; i < n; i++)
        {
            var t = slots[i];
            dozeWant[i] = 0;
            if (t == null || !t.Ready) continue;
            if (t.Wet || (pushing && (t.MaxDepth > 2e-6f || t.Heated) && pushMaskData != null && pushMaskData[i * 4] + pushMaskData[i * 4 + 1] > 0f)) t.StirredAt = now;
            bool on = all || now - t.StirredAt < AwakeFor || t.StirredAt > now
                      || t.StatAt <= t.StirredAt + 0.15f                          // (not looked at since)
                      || t.Moves > StillBelow(now - t.StirredAt)
                      || t.Ripple > 8e-5f
                      || (t.IsCeiling && t.MaxDepth > 0.0003f)                      // drops gather and fall
                      || (t.Frothy && now - t.LastFed < 200f);                      // bubbles pop
            if (!on) continue;
            dozeWant[i] = 2;
            activeNow++;
        }
        for (int i = 0; i < n; i++)
        {
            if (dozeWant[i] != 2) continue;
            foreach (var nb in slots[i].Nb)
                if (nb != null && nb.Ready && dozeWant[nb.Index] == 0) dozeWant[nb.Index] = 1;
        }

        awakeNow = 0;
        int fell = 0;
        bool changed = false;
        try
        {
            for (int i = 0; i < n; i++)
            {
                var t = slots[i];
                if (t == null || !t.Ready) continue;
                bool want = dozeWant[i] > 0;
                if (want && t.Asleep)
                {
                    if (now - t.DozedAt > 0.1f) Doze(t, now);
                    t.Asleep = false;
                    wokenSinceLog++;
                    changed = true;
                }
                else if (!want && !t.Asleep && fell < 24)
                {
                    FallAsleep(t, now);
                    fell++;
                    sleptSinceLog++;
                    changed = true;
                }
                if (!t.Asleep) awakeNow++;
                else if (t.MaxDepth > 1e-5f) t.LastWet = now;                        // (it still holds liquid)
            }
            // drying of the sleeping ones, a few a frame
            float every = Math.Clamp(1.5f / Math.Max(0.1f, Settings.DryingSpeed.Value), 0.3f, 2f);
            for (int looked = 0, done = 0; looked < n && done < 6; looked++)
            {
                if (++dozeNext >= n) dozeNext = 0;
                var t = slots[dozeNext];
                if (t == null || !t.Asleep || now - t.DozedAt < every) continue;
                // (nothing left to change: dry, and as dark as it gets)
                if (t.MaxDepth <= 1e-6f && now - t.StirredAt > Settings.OxidiseTime() + 20f) continue;
                Doze(t, now);
                done++;
            }
        }
        catch (Exception e)
        {
            dozeBroken = true;
            foreach (var t in slots) if (t != null) t.Asleep = false;
            changed = true;
            Plugin.L.LogWarning($"Sanguine: still blood can't be left out of the flow here (it works, just slower): {e.Message}");
        }
        if (changed)
        {
            simMeshDirty = true;
            UploadNeighbours();
        }
        if (simMeshDirty) RebuildSimMesh();
    }

    // Blood (ml/s) changing place on a patch under which it counts as still: more the longer ago anything happened
    // (a big pool goes on creeping; nobody misses that)
    private float StillBelow(float since) => 0.12f * Math.Min(5f, 1f + since / 25f) * (Settings.KeepFrameRate.Value ? Math.Clamp(leanFrame / 0.0085f, 1f, 3f) : 1f);      // (183: sooner while frames are slow)
    private static bool Differ(Vector4 a, Vector4 b) => a.x != b.x || a.y != b.y || a.z != b.z || a.w != b.w;

    private void FallAsleep(Tile t, float now)
    {
        Vector4 r = TileRect(t.Index);
        CopyRect(sCur, r, sNext, r);
        CopyRect(drCur, r, drNext, r);
        CopyRect(skCur, r, skNext, r);
        CopyRect(frCur, r, frNext, r);
        DrawPass(fCur, 3, t.Index);
        DrawPass(fNext, 3, t.Index);
        DrawPass(wCur, 3, t.Index);
        DrawPass(wNext, 3, t.Index);
        t.Asleep = true;
        t.DozedAt = now;
        MapChanged(r);
    }

    // what happened to a sleeping patch since it was last looked at: it dried, aged, darkened
    private void Doze(Tile t, float now)
    {
        float dt = now - t.DozedAt, oxT = Settings.OxidiseTime();
        t.DozedAt = now;
        if (dt <= 0f) return;
        Vector4 r = TileRect(t.Index);
        Shader.SetGlobalVector(Id("_CFWake"), new Vector4(dt, oxT > 0f && oxT < 1e8f ? dt / oxT : 0f, t.IsWall ? 1f : 0f, 0f));
        Shader.SetGlobalTexture(Id("_CFSrcBed"), bedRT);
        CopyRect(sCur, r, sNext, r, PassSettleDry);
        CopyRect(sNext, r, sCur, r);
        Shader.SetGlobalTexture(Id("_CFState"), sCur);
        if (skinOn)
        {
            Shader.SetGlobalTexture(Id("_CFSkin"), skCur);
            DrawPass(skNext, PassDozeSkin, t.Index);
            CopyRect(skNext, r, skCur, r);
        }
        DrawPass(showRT, 5, t.Index);
        MapChanged(r);
        dozedSinceLog++;
    }

    // the parts of the wetness map / stats that have changed: the simulated patches', and the sleeping ones' that dried
    private void MapChanged(Vector4 rect) { coverRects.Add(rect); statRects.Add(rect); }
    private List<Vector4> MapRects(List<Vector4> also)
    {
        mapDraw.Clear();
        mapDraw.AddRange(simRects);
        mapDraw.AddRange(also);
        also.Clear();
        return mapDraw;
    }

    // Steps a frame at most: on a machine that is behind already, every further one puts it further behind
    private float frameSmooth = 0.012f;
    private int StepCap()
    {
        int most = Math.Clamp(Settings.MaxStepsPerFrame.Value, 1, 32);
        frameSmooth += (Math.Min(Time.unscaledDeltaTime, 0.2f) - frameSmooth) * 0.05f;
        // (187, owner: "The blood does contribute to the lag a bit, especially when a lot of it is moving around at once": sooner, the more of it moves)
        float busy = awakeNow > 90 ? 0.75f : awakeNow > 45 ? 0.88f : 1f;
        return frameSmooth > 0.030f * busy ? Math.Min(most, 2) : frameSmooth > 0.020f * busy ? Math.Min(most, 3) : most;
    }

    private string DozeStatus()
    {
        string s = dozeBroken ? "still patches can't sleep here" : $"patches simulated {awakeNow} ({activeNow} with something going on), fell asleep {sleptSinceLog}, woke {wokenSinceLog}, dried asleep {dozedSinceLog}";
        sleptSinceLog = wokenSinceLog = dozedSinceLog = 0;
        return s;
    }
}