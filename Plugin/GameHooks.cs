using System;
using HarmonyLib;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Where wall hits come from. Project C.A.R.L. has wall blood of its own (marks on its blood
/// canvas, rivulets, drops hanging off edges), so a hit on a wall may reach LabEffects.Deposit
/// without ever reaching BloodPools.Deposit, which is where floor blood comes from. Wall hits
/// are taken from whichever of the two the game calls first; when it calls one from inside the
/// other, that is the same blood and is counted once. LabEffects.Hang (drops hanging off
/// surfaces) is only counted and logged, to learn how the game handles walls.
/// Every hook here is optional: if one cannot be installed, the rest of CarlFlow carries on.
/// </summary>
internal static class GameHooks
{
    private static int depth;                       // inside a wall deposit (reset every frame)
    internal static int FromPools, FromEffects, EffectsOnFloors, Hangs, HangsOnWalls;
    private static bool loggedFxWall, loggedFxFloor, broken;
    private static int loggedHangs;

    internal static void Install(Harmony h)
    {
        try
        {
            var m = AccessTools.Method(typeof(LabEffects), nameof(LabEffects.Deposit),
                new[] { typeof(Vector3), typeof(Vector3), typeof(Collider), typeof(float) });
            if (m == null) throw new MissingMethodException("LabEffects.Deposit");
            h.Patch(m, prefix: new HarmonyMethod(typeof(GameHooks), nameof(FxDepositPrefix)),
                       postfix: new HarmonyMethod(typeof(GameHooks), nameof(FxDepositPostfix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: can't watch the game's own wall blood calls (walls only get what reaches the pools): {e.Message}");
        }
        try
        {
            var m = AccessTools.Method(typeof(LabEffects), nameof(LabEffects.Footprint));
            if (m == null) throw new MissingMethodException("LabEffects.Footprint");
            h.Patch(m, prefix: new HarmonyMethod(typeof(GameHooks), nameof(FootprintPrefix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: can't hold back the game's own footprints (both kinds may show): {e.Message}");
        }
        try
        {
            var m = AccessTools.Method(typeof(LabEffects), nameof(LabEffects.BulletMark));
            if (m == null) throw new MissingMethodException("LabEffects.BulletMark");
            h.Patch(m, prefix: new HarmonyMethod(typeof(GameHooks), nameof(BulletMarkPrefix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: can't see bullet impacts (bullets won't splash blood): {e.Message}");
        }
        try
        {
            var m = AccessTools.Method(typeof(LabEffects), nameof(LabEffects.Hang));
            if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(GameHooks), nameof(HangPrefix)));
        }
        catch (Exception e)
        {
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: not counting hanging drops: {e.Message}");
        }
    }

    internal static void NewFrame() => depth = 0;

    internal static void WallEnter(Vector3 point, Vector3 normal, Collider surface, float ml, bool fromPools)
    {
        if (depth++ > 0) return;                      // the same blood, passed on inside the game
        if (fromPools) FromPools++; else FromEffects++;
        FlowCore.QueueDeposit(point, normal, surface, ml);
    }

    internal static void WallExit()
    {
        if (depth > 0) depth--;
    }

    // Names must match LabEffects.Deposit's parameters.
    private static void FxDepositPrefix(Vector3 point, Vector3 normal, Collider surface, float ml)
    {
        if (broken) return;
        try
        {
            bool wall = normal.y < 0.5f;
            if (Settings.DebugLog.Value && (wall ? !loggedFxWall : !loggedFxFloor))
            {
                if (wall) loggedFxWall = true; else loggedFxFloor = true;
                Plugin.L.LogInfo($"Sanguine: game blood call LabEffects.Deposit on a {(wall ? "wall" : "floor")}: " +
                                 $"at ({point.x:0.##}, {point.y:0.##}, {point.z:0.##}), facing ({normal.x:0.##}, {normal.y:0.##}, {normal.z:0.##}), {ml:0.####} ml");
            }
            if (wall) WallEnter(point, normal, surface, ml, fromPools: false);
            else EffectsOnFloors++;
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: stopped watching the game's wall blood calls: {e.Message}");
        }
    }

    private static void FxDepositPostfix(Vector3 normal)
    {
        if (normal.y < 0.5f) WallExit();
    }

    // The game's own footprints: skipped where CarlFlow is printing the player's (returns false).
    private static bool FootprintPrefix(Vector3 point)
    {
        try { return !FlowCore.IsPlayerFootprint(point); }
        catch { return true; }
    }

    // Bullet impacts on surfaces: queued, and turned into splashes where they hit a pool.
    internal static readonly System.Collections.Generic.List<Vector3> BulletHits = new();
    private static void BulletMarkPrefix(RaycastHit hit)
    {
        try
        {
            if (BulletHits.Count < 64 && hit.normal.y > 0.5f) BulletHits.Add(hit.point);
        }
        catch { /* never disturb the game's bullets */ }
    }

    // Names must match LabEffects.Hang's parameters.
    private static void HangPrefix(Vector3 point, Vector3 normal, float ml, bool landed, float area)
    {
        try
        {
            Hangs++;
            if (normal.y < 0.5f && normal.y > -0.4f) HangsOnWalls++;
            if (Settings.DebugLog.Value && loggedHangs < 3)
            {
                loggedHangs++;
                Plugin.L.LogInfo($"Sanguine: game blood call LabEffects.Hang: at ({point.x:0.##}, {point.y:0.##}, {point.z:0.##}), " +
                                 $"facing ({normal.x:0.##}, {normal.y:0.##}, {normal.z:0.##}), {ml:0.####} ml, landed {landed}, area {area:0.#####}");
            }
        }
        catch { /* counting only */ }
    }
}
