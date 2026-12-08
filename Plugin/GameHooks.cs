using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
            var m = AccessTools.Method(typeof(LabEffects), nameof(LabEffects.Explosion));
            if (m == null) throw new MissingMethodException("LabEffects.Explosion");
            h.Patch(m, prefix: new HarmonyMethod(typeof(GameHooks), nameof(ExplosionPrefix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: can't see explosions (they won't splash pools): {e.Message}");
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

        // a body's own bleeding reaching a surface: near a wound hollow holding blood it wells up
        // into the hollow instead (FlowCore.Cavities)
        if (Hook(h, typeof(BodyBlood), nameof(BodyBlood.Put), nameof(BodyPutPrefix), null) == 0)
            Plugin.L.LogWarning("Sanguine: pools in wounds only fill from the game's drips (the body's bleeding onto the floor isn't followed)");
        // (0.6.4) clothes soak up a covered wound's bleeding first (10-20 s with no drips or Puts):
        // a share of it wells up into the wound's pool too
        int cloth = Hook(h, typeof(BodyBlood), nameof(BodyBlood.ClothTake988), null, nameof(ClothTakePostfix))
                  + Hook(h, typeof(BodyBlood), nameof(BodyBlood.ClothTake987), null, nameof(ClothTakePostfix));
        if (cloth == 0) Plugin.L.LogWarning("Sanguine: pools in wounds under clothes fill only once the clothes are soaked");

        // "All blood is fluid": blood the game only ever paints as marks (FlowCore.AllBlood)
        // Not SmearCut / SmearSegment / SmearLay: they take `ref SmearPiece` (see SafeToHook).
        int fed = 0;
        fed += Hook(h, typeof(LabEffects), nameof(LabEffects.Mist), nameof(MistPrefix), nameof(MistPostfix));
        fed += Hook(h, typeof(LabEffects), nameof(LabEffects.MistAt), nameof(MistPrefix), nameof(MistPostfix));
        fed += Hook(h, typeof(LabEffects), nameof(LabEffects.SmearEnd), nameof(SmearEndPrefix), nameof(SmearPostfix));
        fed += Hook(h, typeof(BloodShapes), nameof(BloodShapes.Smear), nameof(ShapeSmearPrefix), null);
        fed += Hook(h, typeof(LabEffects), nameof(LabEffects.Wipe), nameof(WipePrefix), nameof(WipePostfix));
        // drops landing that the game only paints (LabEffects.LandOn draws them with BloodShapes.Splat
        // and only sometimes passes them to the pools), and prints of bloody bodies pressed on floors
        fed += Hook(h, typeof(BloodShapes), nameof(BloodShapes.Splat), nameof(SplatPrefix), null);
        fed += Hook(h, typeof(LabEffects), nameof(LabEffects.Print), nameof(PrintPrefix), null);
        if (fed < 7) Plugin.L.LogWarning($"Sanguine: only {fed} of 7 hooks for the game's mist, splats, prints and body smears are in (those not hooked stay hidden when all blood is fluid)");
        // the mop (0.6.1): while it is out, the player's weapon takes no input (no firing, no
        // switching): the left mouse button scrubs instead
        // (0.6.2: WeaponInput is only the melee path; guns fire through PlayInput -> GunInput /
        // HandleTrigger -> Fire, so every weapon's input is held off, for the local player only)
        MopWeaponHooks = 0;
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.WeaponInput), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.FistInput), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.GunInput), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.WheelInput), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.BowInput993), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.StunInput1026), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.LaserInput1015), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.RopeInput), nameof(MopSkips), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.HandleTrigger), nameof(MopSkipsTrigger), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.Fire), nameof(MopSkipsFire), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.ChainsawInput1010), nameof(MopSkipsBool), null);
        MopWeaponHooks += Hook(h, typeof(LabPlayer), nameof(LabPlayer.PortalFire1006), nameof(MopSkipsBool), null);
        // the first-person arms hold the mop: their hand targets are moved onto its handle, only
        // while LabPlayer.FpArmsPose asks (FpHandWant is also asked where the weapon itself goes)
        MopArmHooks = Hook(h, typeof(LabPlayer), nameof(LabPlayer.FpArmsPose), nameof(FpArmsPosePrefix), nameof(FpArmsPosePostfix))
                    + Hook(h, typeof(LabPlayer), nameof(LabPlayer.FpHandWant), null, nameof(FpHandWantPostfix));
        // body parts hitting things: hard hits burst blood (FlowCore.Slams.cs)
        SlamHook = Hook(h, typeof(BloodContact), nameof(BloodContact.Record), null, nameof(ContactRecordPostfix)) > 0;
    }

    internal static bool SlamHook;
    private static bool slamHookBroken;

    private static void ContactRecordPostfix(BloodContact __instance, bool enter)
    {
        if (!enter || slamHookBroken || !FlowCore.SlamsOn) return;
        try
        {
            if (!__instance.Impact) return;
            float sp = __instance.ImpactSpeed;
            if (!(sp > FlowCore.SlamMinSpeed)) return;
            var rb = __instance.body;
            FlowCore.NoteSlam(__instance.impactPoint, __instance.impactNormal, sp, rb != null ? rb.Pointer : IntPtr.Zero);
        }
        catch (Exception e)
        {
            slamHookBroken = true;
            Plugin.L.LogWarning($"Sanguine: body slams off (can't read the game's impacts): {e.Message}");
        }
    }

    internal const int MopWeaponHookCount = 12;
    internal static int MopWeaponHooks, MopArmHooks, MopTriggersBlocked, MopShotsBlocked;
    private static bool inFpPose, fpHandBroken;

    private static bool MopBlocks(LabPlayer p)
        => FlowCore.MopHoldsHands && p != null && p.Pointer == FlowCore.MopPlayerPtr;

    private static bool MopSkips(LabPlayer __instance) => !MopBlocks(__instance);

    private static bool MopSkipsBool(LabPlayer __instance, ref bool __result)
    {
        if (!MopBlocks(__instance)) return true;
        __result = false;
        return false;
    }

    // Names must match LabPlayer.HandleTrigger's parameters.
    private static bool MopSkipsTrigger(LabPlayer __instance, bool pressed, ref bool __result)
    {
        if (!MopBlocks(__instance)) return true;
        if (pressed) MopTriggersBlocked++;
        __result = false;
        return false;
    }

    private static bool MopSkipsFire(LabPlayer __instance, ref bool __result)
    {
        if (!MopBlocks(__instance)) return true;
        MopShotsBlocked++;
        __result = false;
        return false;
    }

    private static void FpArmsPosePrefix() => inFpPose = true;
    private static void FpArmsPosePostfix() => inFpPose = false;

    // Names must match LabPlayer.FpHandWant's parameters.
    private static void FpHandWantPostfix(LabPlayer __instance, int h, ref Vector3 c, ref Quaternion r, ref bool __result)
    {
        if (!inFpPose || fpHandBroken || !MopBlocks(__instance)) return;
        try { FlowCore.MopHand(__instance, h, ref c, ref r, __result); }
        catch (Exception e)
        {
            fpHandBroken = true;
            Plugin.L.LogWarning($"Sanguine: the arms can't hold the mop in this game build: {e.Message}");
        }
    }

    // ---- floor blood the fluid got this frame: the game may draw a splat or a print at the same
    // spot for the same blood, which is then not fed twice ----
    private static readonly System.Collections.Generic.List<Vector3> fedFloor = new();
    private static int fxFloorDepth, wipeDepth;
    private static bool fxFloorPooled;
    internal static int FxFloorFed, SplatsSeen, PrintsSeen;
    private static int loggedSplats, loggedPrints;

    internal static void NoteFloorFed(Vector3 p)
    {
        if (fxFloorDepth > 0) fxFloorPooled = true;
        if (fedFloor.Count < 512) fedFloor.Add(p);
    }

    private static bool FedNear(Vector3 p, float r)
    {
        float r2 = r * r;
        foreach (var q in fedFloor)
        {
            float dx = q.x - p.x, dy = q.y - p.y, dz = q.z - p.z;
            if (dx * dx + dy * dy + dz * dz < r2) return true;
        }
        return false;
    }

    private static int Hook(Harmony h, Type type, string method, string prefix, string postfix)
    {
        try
        {
            var m = AccessTools.Method(type, method);
            if (m == null) throw new MissingMethodException(type.Name + "." + method);
            if (!SafeToHook(m, out string why)) throw new NotSupportedException(why);
            h.Patch(m, prefix: prefix == null ? null : new HarmonyMethod(typeof(GameHooks), prefix),
                       postfix: postfix == null ? null : new HarmonyMethod(typeof(GameHooks), postfix));
            return 1;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: can't follow the game's {type.Name}.{method}: {e.Message}");
            return 0;
        }
    }

    // Il2CppInterop can't build a working hook for a method that takes a game struct which holds
    // object references (it becomes an Il2CppSystem.ValueType class in the interop) by ref, or
    // anything else by ref that isn't a plain struct: the game crashes (jumps to address 0) the
    // first time it calls the method. 0.5.0 hooked LabEffects.SmearCut (`ref SmearPiece`) and
    // crashed as soon as a level loaded. Such a method is never hooked.
    private static bool SafeToHook(System.Reflection.MethodInfo m, out string why)
    {
        foreach (var p in m.GetParameters())
        {
            var t = p.ParameterType;
            if (t.IsByRef && !t.GetElementType().IsValueType)
            {
                why = $"its parameter {p.Name} ({t.GetElementType().Name}) is passed by ref, which can't be hooked safely";
                return false;
            }
            var v = t.IsByRef ? t.GetElementType() : t;
            if (typeof(Il2CppSystem.ValueType).IsAssignableFrom(v))
            {
                why = $"its parameter {p.Name} is a game struct holding references ({v.Name}), which can't be hooked safely";
                return false;
            }
        }
        why = null;
        return true;
    }

    internal static void NewFrame()
    {
        depth = 0; mistDepth = 0; smearDepth = 0; fxFloorDepth = 0; wipeDepth = 0;
        inFpPose = false;
        fedFloor.Clear();
    }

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

    // Names must match BodyBlood.Put's parameters. Returns false: the game skips it (the wound took it).
    private static bool BodyPutPrefix(BodyBlood __instance, Vector3 p, float ml)
    {
        if (broken) return true;
        try { FlowCore.NoteBleeding(p); }                 // body parts near it get bloody (smears)
        catch { /* never disturb the game's bleeding */ }
        try { return !FlowCore.OnBodyPut(__instance, p, ml); }
        catch { return true; }
    }

    // Names must match BodyBlood.ClothTake987/988's parameter p; __result = ml the clothes took.
    private static void ClothTakePostfix(BodyBlood __instance, Vector3 p, float __result)
    {
        if (broken || !(__result > 0f)) return;
        try { FlowCore.OnClothTake(__instance, p, __result); }
        catch { /* never disturb the game's bleeding */ }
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
            else
            {
                EffectsOnFloors++;
                if (fxFloorDepth++ == 0) fxFloorPooled = false;
            }
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: stopped watching the game's wall blood calls: {e.Message}");
        }
    }

    // A floor call that never reached BloodPools.Deposit (the game only painted it): while all
    // blood is fluid that blood would be lost with the hidden stain, so the fluid gets it here.
    private static void FxDepositPostfix(Vector3 point, Vector3 normal, Collider surface, float ml)
    {
        if (normal.y < 0.5f) { WallExit(); return; }
        if (fxFloorDepth <= 0 || --fxFloorDepth > 0 || fxFloorPooled || broken) return;
        try
        {
            if (!FlowCore.AllBloodActive) return;
            FlowCore.QueueDeposit(point, normal, surface, ml);
            NoteFloorFed(point);
            FxFloorFed++;
        }
        catch { /* never disturb the game's blood */ }
    }

    // ---- the game's drop splats: BloodShapes.Splat, inside LabEffects.LandOn (and blades) ----
    // The mark is framed (MarkBuilder.Frame) at the landing point before it is drawn.
    // Names must match BloodShapes.Splat's parameters.
    private static void SplatPrefix(MarkBuilder m, float D, float mm, float coverage)
    {
        try
        {
            if (m == null || !FlowCore.AllBloodActive) return;
            var o = m.Origin;
            var n = m.Normal;
            SplatsSeen++;
            if (Settings.DebugLog.Value && loggedSplats < 3)
            {
                loggedSplats++;
                Plugin.L.LogInfo($"Sanguine: game splat at ({o.x:0.##}, {o.y:0.##}, {o.z:0.##}), facing ({n.x:0.##}, {n.y:0.##}, {n.z:0.##}), D {D:0.####}, {mm:0.###} mm, coverage {coverage:0.##}");
            }
            if (n.y < 0.5f) return;                               // walls: followed droplets already
            if (fxFloorDepth > 0 || FedNear(o, 0.06f)) return;    // the same blood, already fed
            FlowCore.QueueGameSplat(o, m.U, D, mm, coverage);
        }
        catch { /* never disturb the game's splats */ }
    }

    // ---- prints of bloody bodies pressed on floors (and the game's own drop prints) ----
    // Names must match LabEffects.Print's parameters.
    private static void PrintPrefix(Vector3 point, Vector3 normal, Collider surface, float radius, float mm, float ml)
    {
        try
        {
            if (!FlowCore.AllBloodActive) return;
            PrintsSeen++;
            if (Settings.DebugLog.Value && loggedPrints < 3)
            {
                loggedPrints++;
                Plugin.L.LogInfo($"Sanguine: game print at ({point.x:0.##}, {point.y:0.##}, {point.z:0.##}), facing ({normal.x:0.##}, {normal.y:0.##}, {normal.z:0.##}), radius {radius:0.####}, {mm:0.###} mm, {ml:0.####} ml");
            }
            if (normal.y < 0.5f) return;
            if (fxFloorDepth > 0 || FedNear(point, 0.06f)) return;   // inside LabEffects.Deposit: fed there
            FlowCore.QueueGamePrint(point, normal, surface, radius, mm, ml);
        }
        catch { /* never disturb the game's prints */ }
    }

    // ---- LabEffects.Wipe redraws marks a body slides over as smears: blood already there ----
    private static void WipePrefix() => wipeDepth++;
    private static void WipePostfix() { if (wipeDepth > 0) wipeDepth--; }

    // The game's own footprints: skipped where CarlFlow is printing the player's (returns false);
    // while all blood is fluid, everyone else's are drawn as Sanguine's prints instead.
    // Names must match LabEffects.Footprint's parameters.
    private static bool FootprintPrefix(Vector3 point, Vector3 normal, Vector3 forward, float length, float width, float side,
                                        Il2CppStructArray<float> cover)
    {
        try
        {
            if (FlowCore.IsPlayerFootprint(point)) return false;
            if (!FlowCore.AllBloodActive) return true;
            return !FlowCore.QueueOtherPrint(point, normal, forward, length, width, side, PrintAmount(cover));
        }
        catch { return true; }
    }

    // how much of the sole the game inks (0..1 per part of the foot): the print's strength
    private static float PrintAmount(Il2CppStructArray<float> cover)
    {
        try
        {
            if (cover == null || cover.Length == 0) return 0.8f;
            float sum = 0f;
            int n = Math.Min(cover.Length, 16);
            for (int i = 0; i < n; i++) sum += Math.Clamp(cover[i], 0f, 1f);
            return Math.Clamp(sum / n, 0.25f, 1f);
        }
        catch { return 0.8f; }
    }

    // ---- mist: LabEffects.Mist calls MistAt (or the other way round): counted once ----
    private static int mistDepth, smearDepth;

    // Names must match LabEffects.Mist's / MistAt's parameters.
    private static void MistPrefix(Vector3 origin, Vector3 axis, float spread, int rays, float reach, float median, float density)
    {
        if (mistDepth++ > 0) return;
        try { FlowCore.QueueMist(origin, axis, spread, rays, reach, median, density); }
        catch { /* never disturb the game's mist */ }
    }

    private static void MistPostfix()
    {
        if (mistDepth > 0) mistDepth--;
    }

    // ---- body smears: every piece is drawn by BloodShapes.Smear; SmearEnd (the blob where a
    // smear stops) draws through it too, and is taken whole, so pieces inside it are skipped ----
    // Names must match BloodShapes.Smear's parameters.
    private static void ShapeSmearPrefix(Vector3 fromL, Vector3 fromR, Vector3 toL, Vector3 toR, float fromMm, float toMm)
    {
        if (smearDepth > 0 || wipeDepth > 0) return;
        try { FlowCore.QueueShapeSmear(fromL, fromR, toL, toR, fromMm, toMm); }
        catch { /* never disturb the game's smears */ }
    }

    // Names must match LabEffects.SmearEnd's parameters.
    private static void SmearEndPrefix(Vector3 fromL, Vector3 fromR, Vector3 dir, Vector3 normal, Collider surface,
                                       float width, float reach, float ml)
    {
        if (smearDepth++ > 0) return;
        try
        {
            var from = new Vector3((fromL.x + fromR.x) * 0.5f, (fromL.y + fromR.y) * 0.5f, (fromL.z + fromR.z) * 0.5f);
            float d = MathF.Sqrt(dir.x * dir.x + dir.y * dir.y + dir.z * dir.z);
            float r = Math.Clamp(reach, 0f, 0.5f);
            var to = d > 1e-4f ? new Vector3(from.x + dir.x / d * r, from.y + dir.y / d * r, from.z + dir.z / d * r) : from;
            FlowCore.QueueSmear(from, to, normal, surface, width, 0f, ml);
        }
        catch { /* never disturb the game's smears */ }
    }

    private static void SmearPostfix()
    {
        if (smearDepth > 0) smearDepth--;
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

    // Explosions (0.6.3): pools round them burst. Names must match LabEffects.Explosion's parameters.
    internal static readonly System.Collections.Generic.List<Vector3> Blasts = new();
    private static void ExplosionPrefix(Vector3 at)
    {
        try { if (Blasts.Count < 16) Blasts.Add(at); }
        catch { /* never disturb the game's explosions */ }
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
