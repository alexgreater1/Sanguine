using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace CarlFlow;

/// <summary>
/// Where Sanguine's CPU time goes (0.6.0, DebugLog only): each part of the per-frame update is
/// timed, and the game hooks that run per droplet / deposit are timed where they run. The status
/// line ends with "cpu: ..." = Sanguine's average and worst frame next to the game's frame time,
/// then the parts that cost most. GPU time (the sim, drawing) isn't in it: compare frame times with
/// blood on and off for that.
/// </summary>
internal sealed partial class FlowCore
{
    private enum Sec { Marks, Flights, Deposits, AllBlood, Bodies, Pushers, Bullets, WallSmears, Footprints, Mop, Chunks, Organs, Cavities, Mouths, Bake, Sim, Drops, Drains, HeadGore, Crushing, Sheets, Strands, Count }
    private static readonly string[] SecNames =
        { "hiding game stains", "droplets followed", "deposits", "game marks fed", "body list", "objects pushing blood", "bullet hits",
          "wall smears", "footprints", "mop and rinse", "flesh chunks", "organs", "wound pools", "mouths", "floor scans", "sim", "flying drops drawn", "edge drips", "heads, torn ends, jaws, limbs, spines", "crushing and holes", "burnt and crushed skin", "strings and stuck weapons" };

    private readonly long[] secTicks = new long[(int)Sec.Count];
    private long perfMark, frameStart, perfWorst, perfTotal;
    private int perfFrames;
    private float gameFrameSum, gameFrameWorst;

    // the game hooks (static: they run inside the game's own calls)
    internal static long EmitHookTicks, DepositHookTicks;
    internal static int EmitHookCalls, DepositHookCalls;

    private static bool PerfOn => Settings.DebugLog.Value;

    private long perfWorstPart;            // (157: the longest any one part took in one frame, and which)
    private Sec perfWorstSec;
    private void PerfBegin()
    {
        if (!PerfOn) return;
        frameStart = perfMark = subMark = Stopwatch.GetTimestamp();
        subNow.Clear();
    }

    private void Lap(Sec s)
    {
        if (!PerfOn) return;
        long now = Stopwatch.GetTimestamp();
        secTicks[(int)s] += now - perfMark;
        if (now - perfMark > perfWorstPart) { perfWorstPart = now - perfMark; perfWorstSec = s; }
        if (perfMark == subMark || now - subMark > Stopwatch.Frequency / 100000) Note(SecNames[(int)s], now - subMark, now);      // (what no Sub in it has told)
        perfMark = subMark = now;
    }

    // ---- (182) each function by itself: which of them, and which one made a long frame long
    private long subMark;
    private readonly Dictionary<string, (long Sum, long Worst)> subs = new();
    private readonly List<(string Name, long T)> subNow = new();
    private void Sub(string name)
    {
        if (!PerfOn) return;
        long now = Stopwatch.GetTimestamp();
        Note(name, now - subMark, now);
    }
    private void Note(string name, long t, long now)
    {
        subMark = now;
        subs.TryGetValue(name, out var v);
        subs[name] = (v.Sum + t, Math.Max(v.Worst, t));
        if (t * 4000 > Stopwatch.Frequency) subNow.Add((name, t));        // (over a quarter of a millisecond)
    }
    private int longFrames, gcGameWas = -1, gcOwnWas = -1, gcGameAt = -1;
    private long longWorst;
    private string longWhat = "";
    private static bool gcGameOff;
    private static int GameCollections() { if (gcGameOff) return 0; try { return Il2CppSystem.GC.CollectionCount(0); } catch { gcGameOff = true; return 0; } }
    private void LongFrame(long t)
    {
        int gc = GameCollections();
        bool collected = gcGameAt >= 0 && gc != gcGameAt;
        gcGameAt = gc;
        if (t * 125 < Stopwatch.Frequency) return;                         // (under 8 ms of ours)
        longFrames++;
        if (t <= longWorst) return;
        longWorst = t;
        subNow.Sort((a, b) => b.T.CompareTo(a.T));
        var sb = new StringBuilder();
        for (int i = 0; i < subNow.Count && i < 6; i++) sb.Append(i > 0 ? ", " : "").Append($"{subNow[i].Name} {Ms(subNow[i].T):0.0}");
        if (collected) sb.Append(", the game cleaned its memory in it");
        longWhat = sb.ToString();
    }
    private string SubStatus(int frames)
    {
        var l = new List<(string N, long S, long W)>();
        foreach (var kv in subs) l.Add((kv.Key, kv.Value.Sum, kv.Value.Worst));
        l.Sort((a, b) => b.S.CompareTo(a.S));
        var sb = new StringBuilder("; by function (ms a frame, longest):");
        for (int i = 0; i < l.Count && i < 16 && Ms(l[i].S) / frames >= 0.01; i++) sb.Append(i > 0 ? "," : "").Append($" {l[i].N} {Ms(l[i].S) / frames:0.00} ({Ms(l[i].W):0.0})");
        int gg = GameCollections(), go = GC.CollectionCount(0);
        sb.Append($"; frames with over 8 ms of ours {longFrames}{(longWhat.Length > 0 ? $" (the longest {Ms(longWorst):0.0} ms: {longWhat})" : "")}; memory cleaned: the game's {(gcGameWas < 0 ? 0 : gg - gcGameWas)}x, .NET's {(gcOwnWas < 0 ? 0 : go - gcOwnWas)}x; {Fast.Status}; {Early.Status}; the game's wounds {GameWounds.How}; rays for the map's lamps {OurMaps.lampRays}");
        OurMaps.lampRays = 0;
        gcGameWas = gg; gcOwnWas = go;
        subs.Clear(); longFrames = 0; longWorst = 0; longWhat = "";
        return sb.ToString();
    }

    private void PerfEnd(float gameDt)
    {
        if (!PerfOn) return;
        long t = Stopwatch.GetTimestamp() - frameStart;
        perfTotal += t;
        if (t > perfWorst) perfWorst = t;
        LongFrame(t);
        perfFrames++;
        gameFrameSum += gameDt;
        if (gameDt > gameFrameWorst) gameFrameWorst = gameDt;
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private string CpuStatus()
    {
        int f = Math.Max(1, perfFrames);
        var sb = new StringBuilder();
        sb.Append($"cpu: Sanguine {Ms(perfTotal) / f:0.00} ms a frame (worst {Ms(perfWorst):0.0} ms), game frames {gameFrameSum * 1000f / f:0.0} ms (worst {gameFrameWorst * 1000f:0.0} ms); most:");
        var order = new int[(int)Sec.Count];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (a, b) => secTicks[b].CompareTo(secTicks[a]));
        int shown = 0;
        foreach (int i in order)
        {
            double ms = Ms(secTicks[i]) / f;
            if (ms < 0.005 || shown >= 6) break;
            sb.Append(shown == 0 ? " " : ", ").Append($"{SecNames[i]} {ms:0.00}");
            shown++;
        }
        sb.Append($"; longest at once {SecNames[(int)perfWorstSec]} {Ms(perfWorstPart):0.0}");
        sb.Append(TookStatus());
        sb.Append(SubStatus(f));
        perfWorstPart = 0;
        sb.Append($"; droplet hook {Ms(EmitHookTicks) / f:0.00} ms ({EmitHookCalls / (float)f:0.#} a frame), deposit hook {Ms(DepositHookTicks) / f:0.00} ms ({DepositHookCalls / (float)f:0.#} a frame)");
        Array.Clear(secTicks, 0, secTicks.Length);
        perfTotal = perfWorst = 0;
        perfFrames = 0;
        gameFrameSum = gameFrameWorst = 0f;
        EmitHookTicks = DepositHookTicks = 0;
        EmitHookCalls = DepositHookCalls = 0;
        return sb.ToString();
    }
}
