using System;
using System.Collections.Generic;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (128) Floors that soak blood up (owner: "surfaces soaking differently", with a test map to have them: SurfaceMap.cs). The game's own floors are
/// all smooth, so only boxes registered here soak: up to 8, each one kind (CarlFlowSoak.cginc: 1 carpet, 2 varnished planks (only at their seams),
/// 3 raw plywood (along its grain), 4 rough concrete, 5 tiles (only the grout), 6 soil, 7 metal plate). In the sim liquid goes into the floor (the
/// stain) as fast as it takes it and as much as it holds, and what it holds wicks on through it while fresh; drawn as the floor itself darkened.
/// Setting [Look] SoakIn (1, 0 = nothing soaks). Patches in a zone are kept awake while blood is wet or fresh on them (Doze would stop the soaking).
/// </summary>
internal sealed partial class FlowCore
{
    internal struct SoakZone { public Vector3 Min, Max; public int Kind; public string Name; }
    internal static readonly List<SoakZone> soakZones = new();
    internal static int soakVersion;
    private int soakSent = -1;
    private float soakSentK = -1f, soakStirAt;
    private int soakStirredSinceLog;
    private bool soakFailed, gasFailed;
    internal static int MapHooks;
    private float mapCheckAt;

    internal static readonly string[] SoakNames = { "none", "carpet", "varnished planks", "raw plywood", "rough concrete", "tiles", "soil", "metal plate", "snow" };
    internal static int SoakElse;                      // (178) the kind of ground everywhere outside the boxes (0: none; 8 = the ski town's snow, its houses boxes of kind 0)

    private static string soakMap = "";               // the map the zones are on

    internal static void SetSoakZones(List<SoakZone> z, string map = "", int elsewhere = 0)
    {
        SoakElse = elsewhere;
        soakMap = map;
        soakZones.Clear();
        if (z != null) for (int i = 0; i < z.Count && soakZones.Count < 8; i++) soakZones.Add(z[i]);
        soakVersion++;
    }

    internal static float SoakK => Math.Clamp(Settings.SoakIn.Value, 0f, 2f);

    private static bool flickerFailed, rendersFailed, cellsFailed;

    private void UpdateSoak(float now)
    {
        if (now > mapCheckAt)
        {
            mapCheckAt = now + 1f;
            try { GasStationMap.Register(); } catch { }               // (in case the menu hooks never ran)
            try { GasStationMap.Tick(cams); } catch (Exception e) { if (!gasFailed) { gasFailed = true; Plugin.L.LogWarning($"Sanguine: the gas station map's night failed: {e}"); } }
            // the zones are their map's: gone on any other map
            if (soakZones.Count > 0) { var cur = ImpactLab.LabMaps.Current; if (cur == null || cur.Key != soakMap) SetSoakZones(null); }
        }
        try { OurMaps.FlickerFrame(); } catch (Exception e) { if (!flickerFailed) { flickerFailed = true; Plugin.L.LogWarning($"Sanguine: the map's flickering tubes failed: {e}"); } }
        if (!cellsFailed)
            try
            {
                // (161) the fog eased as he goes in or out; the rooms that can't be seen from here not drawn
                var eye = viewCam != null && !viewCam.WasCollected ? (Vector3)viewCam.transform.position : new Vector3(0f, -500f, 0f);
                OurMaps.EyeAt = eye;
                OurMaps.FogFrame();
                OurMaps.CellsFrame(cams, eye);
            }
            catch (Exception e) { cellsFailed = true; Plugin.L.LogWarning($"Sanguine: the map's rooms / fog by where one stands failed: {e}"); }
        try { OurMaps.RenderersFrame(); } catch (Exception e) { if (!rendersFailed) { rendersFailed = true; Plugin.L.LogWarning($"Sanguine: the map's look at renderers taking probes failed: {e}"); } }
        float k = SoakK * (SoakElse > 0 ? 0.4f : 1f);                 // (181, owner: "The snow is a bit too absorbent of blood")
        int n = k > 0f ? soakZones.Count : 0;
        if (soakSent != soakVersion || Math.Abs(soakSentK - k) > 1e-4f)
        {
            soakSent = soakVersion; soakSentK = k;
            Shader.SetGlobalVector(Id("_CFSoakK"), new UnityEngine.Vector4(n, k, n > 0 ? SoakElse : 0f, 0f));
            for (int i = 0; i < 8; i++)
            {
                var z = i < soakZones.Count ? soakZones[i] : default;
                Shader.SetGlobalVector(Id(SoakAName(i)), new UnityEngine.Vector4(z.Min.x, z.Min.z, z.Max.x, z.Max.z));
                Shader.SetGlobalVector(Id(SoakBName(i)), new UnityEngine.Vector4(z.Min.y, z.Max.y, z.Kind, 0f));
            }
            if (n > 0 && Settings.DebugLog.Value)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var z in soakZones) sb.Append($"{(sb.Length > 0 ? "; " : "")}{SoakNames[Math.Clamp(z.Kind, 0, 8)]} x {z.Min.x:0.0}..{z.Max.x:0.0}, z {z.Min.z:0.0}..{z.Max.z:0.0}");
                Plugin.L.LogInfo($"Sanguine: floors that soak blood up ({k:0.0}x): {(SoakElse > 0 ? SoakNames[SoakElse] + " everywhere but " : "")}{sb}");
            }
        }
        if (n == 0 || slots == null || now - soakStirAt < 0.25f) return;
        soakStirAt = now;
        // patches in a zone with wet or fresh blood: kept awake, else the soaking and wicking stop as they fall asleep
        for (int i = 0; i < slots.Length; i++)
        {
            var t = slots[i];
            if (t == null || !t.Ready || t.IsWall) continue;
            if (t.MaxDepth <= 0f && now - t.LastFed > (SoakElse > 0 ? 25f : 90f)) continue;
            if (!InSoakZone(t.X0, t.Z0, t.X0 + S, t.Z0 + S, t.BaseY)) continue;
            Stir(t, now);
            soakStirredSinceLog++;
        }
    }

    // (129) owner: on tiles blood "should seep and move through the tiles like real blood would". The grout is a channel 2 mm below the tiles
    // and a plank seam one 1 mm deep, one cell wide (as CarlFlowSoak.cginc's lines), put into the scanned floor: blood that reaches one runs
    // along it, so a pool spreads out along the grid, and what is in it soaks in slowly
    internal static float SoakGroove(float x, float z, float y, float halfCell)
    {
        for (int i = 0; i < soakZones.Count; i++)
        {
            var zn = soakZones[i];
            if (x < zn.Min.x || x > zn.Max.x || z < zn.Min.z || z > zn.Max.z || y < zn.Min.y - 0.05f || y > zn.Max.y + 0.05f) continue;
            if (zn.Kind == 5) return LineDist(x, 2f / 7f) <= halfCell || LineDist(z, 2f / 7f) <= halfCell ? 0.002f : 0f;
            if (zn.Kind == 2) return LineDist(z, 1f / 7f) <= halfCell ? 0.001f : 0f;
            return 0f;
        }
        return 0f;
    }

    private static float LineDist(float x, float every) { float f = x / every + 0.5f; return MathF.Abs(f - MathF.Floor(f) - 0.5f) * every; }
    private static bool InSoakZone(float x0, float z0, float x1, float z1, float y)
    {
        if (SoakElse > 0)
        {
            foreach (var z in soakZones) if (x0 >= z.Min.x && x1 <= z.Max.x && z0 >= z.Min.z && z1 <= z.Max.z && y >= z.Min.y && y <= z.Max.y) return z.Kind > 0;
            return true;
        }
        foreach (var z in soakZones)
            if (x1 >= z.Min.x && x0 <= z.Max.x && z1 >= z.Min.z && z0 <= z.Max.z && y >= z.Min.y - 0.3f && y <= z.Max.y + 0.3f) return true;
        return false;
    }

    private static readonly string[] soakANames = { "_CFSoakA0", "_CFSoakA1", "_CFSoakA2", "_CFSoakA3", "_CFSoakA4", "_CFSoakA5", "_CFSoakA6", "_CFSoakA7" };
    private static readonly string[] soakBNames = { "_CFSoakB0", "_CFSoakB1", "_CFSoakB2", "_CFSoakB3", "_CFSoakB4", "_CFSoakB5", "_CFSoakB6", "_CFSoakB7" };
    private static string SoakAName(int i) => soakANames[i];
    private static string SoakBName(int i) => soakBNames[i];

    private string SoakStatus()
    {
        string map = $"map menu hooks {MapHooks} of 2; {GasStationMap.Status()}";
        if (soakZones.Count == 0) return $"floors that soak blood: none here; {map}";
        string s = $"floors that soak blood: {soakZones.Count}{(SoakElse > 0 ? $" and {SoakNames[SoakElse]} all round" : "")} ({SoakK:0.0}x; patches on them kept awake {soakStirredSinceLog}x); {map}";
        soakStirredSinceLog = 0;
        return s;
    }
}
