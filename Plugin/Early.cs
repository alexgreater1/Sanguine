using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// (182) .NET makes a method into machine code the first time it runs: with the first wound, the first head, the first organ .. some hundred of ours at once,
/// 0.1-0.3 s in which the game stood still. Now a thread of the lowest priority does it as the game starts. (Nothing is run: only made ready.)
/// </summary>
internal static class Early
{
    private static int made, failed;
    private static float ms = -1f;
    internal static string Status => ms < 0f ? $"own code being made ready ({made} so far)" : $"own code made ready beforehand ({made} methods in {ms / 1000f:0.0} s{(failed > 0 ? $", {failed} not" : "")})";
    internal static void Start()
    {
        try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
        var t = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "Sanguine getting ready" };
        t.Start();
    }
    private static void Run()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Type[] all;
            try { all = typeof(Early).Assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { all = Array.FindAll(e.Types, q => q != null); }
            foreach (var c in all)
            {
                if (c.ContainsGenericParameters || c.IsInterface) continue;
                foreach (var m in c.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                {
                    if (m is not MethodBase b || b.IsAbstract || b.ContainsGenericParameters || b.IsConstructor && b.IsStatic || (b.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                    try { RuntimeHelpers.PrepareMethod(b.MethodHandle); made++; } catch { failed++; }
                }
            }
        }
        catch (Exception e) { Plugin.L.LogInfo($"Sanguine: getting its own code ready: {e.Message}"); }
        ms = (float)sw.Elapsed.TotalMilliseconds;
    }
}

internal sealed partial class FlowCore
{
    // the direct calls into the game against the usual way, on the first body there is (Fast.cs)
    private void TestFast()
    {
        if (viewCam == null || bodies.Count == 0) return;
        foreach (var b in bodies)
        {
            if (b == null) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                var col = z.Shape;
                var rb = col != null ? col.attachedRigidbody : null;
                var skin = b.Skin;
                if (rb == null || skin == null) continue;
                try { Fast.SelfTest(viewCam.transform, rb, col, skin); } catch (Exception e) { Plugin.L.LogWarning($"Sanguine: checking the direct calls: {e.Message}"); }
                return;
            }
        }
    }
}