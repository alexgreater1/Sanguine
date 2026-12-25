using System;
using HarmonyLib;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

[HarmonyPatch]
internal static class Patches
{
    // Every time the game lays blood on a surface it goes through BloodPools.Deposit.
    // We copy the landing point and volume into the fluid simulation and let the game
    // carry on as normal (its pools are then hidden, not removed, so sounds and
    // gameplay that read pool data keep working).
    [HarmonyPatch(typeof(BloodPools), nameof(BloodPools.Deposit))]
    [HarmonyPrefix]
    private static void DepositPrefix(Vector3 point, Vector3 normal, Collider surface, float ml)
    {
        long t0 = Settings.DebugLog.Value ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try
        {
            if (normal.y >= 0.5f)
            {
                GameHooks.NoteFloorFed(point);
                FlowCore.QueueDeposit(point, normal, surface, ml);
            }
            else GameHooks.WallEnter(point, normal, surface, ml, fromPools: true);   // see GameHooks
        }
        catch (Exception e) { FlowCore.Fail("deposit hook", e); }
        if (t0 != 0)
        {
            FlowCore.DepositHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            FlowCore.DepositHookCalls++;
        }
    }

    [HarmonyPatch(typeof(BloodPools), nameof(BloodPools.Deposit))]
    [HarmonyPostfix]
    private static void DepositPostfix(Vector3 normal)
    {
        if (normal.y < 0.5f) GameHooks.WallExit();
    }

    // The game's protection stops mods from adding their own MonoBehaviours, so the
    // simulation runs from the end of the game's own effects update instead (once per frame
    // while a level is loaded). Running after the game's code also means the pools it just
    // drew are hidden again before rendering.
    private static FlowCore core;

    [HarmonyPatch(typeof(LabEffects), "LateUpdate")]
    // A finalizer, not a postfix: it runs when the game's own code failed, too. (A postfix then doesn't: the whole mod
    // stood still, and what was flying hung in the air, until that body was deleted.)
    [HarmonyFinalizer]
    private static Exception EffectsLateUpdateFinalizer(LabEffects __instance, Exception __exception)
    {
        core ??= new FlowCore();
        if (__exception != null) FlowCore.GameFailed(__instance, __exception);
        core.Update();
        core.LateUpdate();
        return null;
    }

    // The game's "clear blood" wipes its pools; wipe ours too.
    [HarmonyPatch(typeof(BloodPools), nameof(BloodPools.Clear))]
    [HarmonyPostfix]
    private static void ClearPostfix()
    {
        try { FlowCore.RequestClear(); }
        catch (Exception e) { FlowCore.Fail("clear hook", e); }
    }
}
