using System;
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
    private enum Sec { Marks, Flights, Deposits, AllBlood, Bodies, Pushers, Bullets, WallSmears, Footprints, Mop, Cavities, Mouths, Bake, Sim, Drops, Drains, Count }
    private static readonly string[] SecNames =
        { "hiding game stains", "droplets followed", "deposits", "game marks fed", "body list", "objects pushing blood", "bullet hits",
          "wall smears", "footprints", "mop", "wound pools", "mouths", "floor scans", "sim", "flying drops drawn", "edge drips" };

    private readonly long[] secTicks = new long[(int)Sec.Count];
    private long perfMark, frameStart, perfWorst, perfTotal;
    private int perfFrames;
    private float gameFrameSum, gameFrameWorst;

    // the game hooks (static: they run inside the game's own calls)
    internal static long EmitHookTicks, DepositHookTicks;
    internal static int EmitHookCalls, DepositHookCalls;

    private static bool PerfOn => Settings.DebugLog.Value;

    private void PerfBegin()
    {
        if (!PerfOn) return;
        frameStart = perfMark = Stopwatch.GetTimestamp();
    }

    private void Lap(Sec s)
    {
        if (!PerfOn) return;
        long now = Stopwatch.GetTimestamp();
        secTicks[(int)s] += now - perfMark;
        perfMark = now;
    }

    private void PerfEnd(float gameDt)
    {
        if (!PerfOn) return;
        long t = Stopwatch.GetTimestamp() - frameStart;
        perfTotal += t;
        if (t > perfWorst) perfWorst = t;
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
