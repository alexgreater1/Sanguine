using System;
using System.Collections.Generic;
using System.Diagnostics;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// (152) Owner: "Im not sure why it happens, but every now and then, the game freezes for a moment." Three of the log's were ours (FlowCore.Warm.cs),
/// others came with a map being built; some have no cause in the log. So with DebugLog every frame of over a quarter of a second is written down with
/// what had just happened: how long this mod itself took in it, what was collected as garbage, shaders made ready, bodies, weapon, map, burning, and
/// how much memory the game had. Lines "the game stood still for ...".
/// </summary>
internal sealed partial class FlowCore
{
    private long frzTick0, frzTickWas, frzGc0Mem;
    private int frzGc0, frzGc1, frzGc2, frzLogs, frzBodies = -1, frzCount, frzOwn;
    private string frzWeapon = "";
    private IntPtr frzMap;
    private float frzBodiesAt = -99f, frzWeaponAt = -99f, frzMapAt = -99f, frzFireAt = -99f, frzRimAt = -99f, frzWorst;
    private int frzRims, frzLit, frzMaps;
    private string frzBodiesHow = "", frzWeaponHow = "";

    // at the start and the end of our own work each frame
    private void FreezeBegin() { frzTick0 = Stopwatch.GetTimestamp(); }
    private void FreezeEnd(float now)
    {
        double took = (Stopwatch.GetTimestamp() - frzTick0) * 1000.0 / Stopwatch.Frequency;      // this frame's; dt below is the frame before's length
        try
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            double was = frzTickWas / 1000.0;
            frzTickWas = (long)(took * 1000.0);
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            if (ms > 250f && Time.frameCount > 10)
            {
                frzCount++;
                frzWorst = Math.Max(frzWorst, ms);
                if (was > ms * 0.5f) frzOwn++;
                if (Settings.DebugLog.Value && frzLogs++ < 60)
                {
                    string s = $"Sanguine: the game stood still for {ms:0} ms (this mod's own work in that frame {was:0} ms)";
                    var why = new List<string>();
                    void Lately(float at, string what) { if (now - at < 3f + ms / 1000f && now >= at) why.Add($"{what} {Math.Max(0f, now - at - ms / 1000f):0.0} s before"); }
                    Lately(frzMapAt, "a map was built");
                    Lately(warmLastAt, "gore shaders made ready");
                    Lately(frzBodiesAt, frzBodiesHow);
                    Lately(frzWeaponAt, frzWeaponHow);
                    Lately(frzFireAt, "somebody caught fire");
                    Lately(frzRimAt, "a wound of ours was first shown");
                    if (g2 > frzGc2 || g1 > frzGc1) why.Add($"garbage of the mods collected ({g0 - frzGc0}/{g1 - frzGc1}/{g2 - frzGc2})");
                    long heap = 0;
                    try { heap = Il2CppSystem.GC.GetTotalMemory(false); } catch { }
                    if (frzGc0Mem > 0 && heap > 0 && heap < frzGc0Mem * 0.8) why.Add($"the game's own garbage collected ({frzGc0Mem / 1048576} -> {heap / 1048576} MB)");
                    frzGc0Mem = heap;
                    long ram = 0;
                    try { using var p = Process.GetCurrentProcess(); ram = p.WorkingSet64; } catch { }
                    Plugin.L.LogInfo($"{s}: {(why.Count > 0 ? string.Join("; ", why) : "nothing known happened")}; {frzBodies} bodies, holding {(frzWeapon.Length > 0 ? frzWeapon : "nothing")}, the game's heap {heap / 1048576} MB, {ram / 1048576} MB in memory");
                }
            }
            else if ((Time.frameCount & 127) == 0) { try { frzGc0Mem = Il2CppSystem.GC.GetTotalMemory(false); } catch { } }
            frzGc0 = g0; frzGc1 = g1; frzGc2 = g2;
            // what changed in this frame
            int nb = bodies.Count;
            if (nb != frzBodies) { frzBodiesHow = nb > frzBodies ? "a CARL came" : "a CARL went"; frzBodies = nb; frzBodiesAt = now; }
            if (rims.Count > frzRims) frzRimAt = now;
            frzRims = rims.Count;
            if (molLitSL > frzLit) frzFireAt = now;
            frzLit = molLitSL;
            if ((Time.frameCount & 7) == 0)
            {
                string w = "";
                try { var d = player != null && !player.WasCollected ? player.CurrentWeapon : null; if (d != null) w = d.name ?? "a weapon"; } catch { }
                if (w != frzWeapon) { frzWeaponHow = $"the weapon changed to {(w.Length > 0 ? w : "nothing")}"; frzWeapon = w; frzWeaponAt = now; }
            }
            var fx = LabEffects.Live;
            IntPtr lvl = fx != null ? fx.Pointer : IntPtr.Zero;
            if (lvl != frzMap || mapsBuilt != frzMaps) { frzMap = lvl; frzMaps = mapsBuilt; frzMapAt = now; }
        }
        catch { }
    }
    private string FreezeStatus()
    {
        string s = frzCount == 0 ? "no freezes" : $"freezes {frzCount} (longest {frzWorst:0} ms; mostly this mod's own work {frzOwn})";
        frzCount = frzOwn = 0; frzWorst = 0f;
        return s;
    }
}