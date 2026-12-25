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
        // wounds opening or growing (flesh chunks look at the craters right after, FlowCore.Chunks.cs)
        FlowCore.CraterHooks = Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.AddRound), null, nameof(RoundPostfix))
                             + Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.AddBlast), null, nameof(CraterPostfix))
                             + Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.AddSpots), null, nameof(CraterPostfix));
        FlowCore.GlassBreakHook = Hook(h, typeof(Glass1081), nameof(Glass1081.Break), null, nameof(GlassBreakPostfix));
        FlowCore.GlassHitHook = Hook(h, typeof(Glass1081), nameof(Glass1081.Hit), null, nameof(GlassHitPostfix));
        // a blade's cut (booked over a few frames of the swing, not through AddRound): looked at in the same frame (FlowCore.Open.Gash.cs)
        FlowCore.BladeHooks = Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.BladeSet56), null, nameof(BladeSetPostfix))
                            + Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.AddTear), null, nameof(CraterPostfix));
        Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.BrainCan55), null, nameof(BrainCanPostfix));
        // (128) the game's own bits of skull and brain off a head wound (ours are thrown instead: FlowCore.Chunks.cs)
        FlowCore.GameChunkHook = Hook(h, typeof(TissueChunks), nameof(TissueChunks.Spawn), nameof(TissueChunkPrefix), null);
        // our maps: added to the game's maps before its menu shows them (GasStationMap.cs; the test map of 128 is gone)
        FlowCore.MapHooks = Hook(h, typeof(LabSession), nameof(LabSession.OpenMenu), nameof(MenuPrefix), null) + Hook(h, typeof(LabSession), nameof(LabSession.BootMenu), nameof(MenuPrefix), null);
        // (149) a map being built: all of the old one forgotten (FlowCore.Numbers.cs)
        FlowCore.MapBuildHooks = Hook(h, typeof(LabMaps), nameof(LabMaps.BeginBuild), nameof(MapBuildPrefix), null) + Hook(h, typeof(LabMaps), nameof(LabMaps.FinishBuild), nameof(MapBuiltPrefix), null);
        // (155) the game's "reset": its own maps mend, ours is put up anew (GasStationMap.cs OurMaps.Reset)
        FlowCore.ResetHook = Hook(h, typeof(LabSession), nameof(LabSession.ResetLab85), nameof(ResetPrefix), null, Type.EmptyTypes);
        // the game's drawing of his insides, over our own holes (FlowCore.Open.Inside.cs)
        FlowCore.InsideHook = Hook(h, typeof(OrganXRay), nameof(OrganXRay.InsideRead), null, nameof(InsideReadPostfix), new[] { typeof(RagdollBody), typeof(HumanoidTissue), typeof(bool), typeof(Vector4).MakeByRefType() });
        Hook(h, typeof(CutSkin), nameof(CutSkin.FaceMaterial), null, nameof(FaceMaterialPostfix));
        // (89b) the game's cut mesh and its copy just built: what lies under cut ends of ours out before they are drawn (FlowCore.Limbs.Hide.cs)
        FlowCore.CutDrawHook = Hook(h, typeof(CutSkin), nameof(CutSkin.Draw), null, nameof(CutDrawPostfix));
        // (176) the game's torn skin (lips and flaps along its cuts), met as it updates itself: its list can't be read on 0.10.152j (FlowCore.Open.Inside.cs)
        FlowCore.TornTissueHook = Hook(h, typeof(TornTissue1050), nameof(TornTissue1050.LateUpdate), null, nameof(TornTissuePostfix));
        // (93) .. and once more right before a camera draws (a mesh the game built or swapped in after our LateUpdate showed for a frame:
        // sawing, owner: "the base game's gore does still flash")
        FlowCore.PreCullHook = Hook(h, typeof(Camera), "FireOnPreCull", null, nameof(PreCullPostfix));
        // (164) a machine driven by hand (FlowCore.Drive.cs): the player stands still, the view is the machine's while it is drawn
        FlowCore.DriveHooks = Hook(h, typeof(LabPlayer), nameof(LabPlayer.PlayInput), nameof(DriveSkips), null) + Hook(h, typeof(LabPlayer), nameof(LabPlayer.Move), nameof(DriveSkips), null)
                            + Hook(h, typeof(Camera), "FireOnPostRender", null, nameof(PostRenderPostfix)) + FlowCore.PreCullHook;
        // (183) .. in VR too: walking, turning and what his hands do are read in one place there; and the chords that open its menus
        FlowCore.VrDriveHook = Hook(h, typeof(LabPlayer), nameof(LabPlayer.VrPlayInput), nameof(DriveSkips), null);
        Hook(h, typeof(LabPlayer), nameof(LabPlayer.VrChords965), nameof(DriveSkips), null);
        // (170) .. and none of the game's own keys do anything meanwhile (owner: "You can still spawn carls or do other base game controls while in the mode"): each of
        // its controls is asked for by name; ours are read as plain keys. Its menu (Back) still opens, and hands the machine back
        FlowCore.KeyHooks = Hook(h, typeof(LabControls), nameof(LabControls.Down), nameof(DriveKeyPrefix), null) + Hook(h, typeof(LabControls), nameof(LabControls.Held), nameof(DriveKeyPrefix), null)
                          + Hook(h, typeof(LabControls), nameof(LabControls.Up), nameof(DriveKeyPrefix), null) + Hook(h, typeof(LabControls), nameof(LabControls.Axis), nameof(DriveAxisPrefix), null);
        // (108) the thermal scope's picture about to be turned into heat colours: our blood's heat first (FlowCore.Thermal.cs)
        FlowCore.ThermalHook = Hook(h, typeof(Thermal1086), nameof(Thermal1086.Composite86), nameof(ThermalPrefix), null);
        // (109) .. and the game's own blood we hide (its pools, its stain batches) left out of the heat: its Mark87 never looks whether a
        // renderer is drawn (owner: "the thermal scope works now, but it shows the base game blood")
        FlowCore.SnowStepHooks = Hook(h, typeof(LabPlayer), nameof(LabPlayer.StepPlay), nameof(StepPlayPrefix), null) + Hook(h, typeof(LabEffects), nameof(LabEffects.PlayLand988), nameof(PlayLandPrefix), null);
        FlowCore.HeatMarkHook = Hook(h, typeof(Thermal1086), "Mark87", nameof(Mark87Prefix), null);
        // (168) the game's purple rings where it is told of a cut of ours (FlowCore.Open.Strokes.cs)
        FlowCore.StainHook = Hook(h, typeof(LabEffects), nameof(LabEffects.SkinStain), nameof(SkinStainPrefix), null);
        // (169) .. and the wound itself it would draw there: that is what the purple rings were (a stab's crater, ~0.26 cc: too small for our looking at new
        // wounds to have made them small), his injuries (bleeding, what lies there hit) as before
        FlowCore.StabWoundHook = Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.Stab), nameof(StabWoundPrefix), null, new[] { typeof(HumanoidInjuries), typeof(HitZone), typeof(float), typeof(float) });
        FlowCore.StabHook = Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.Stab), nameof(StabPrefix), nameof(StabPostfix));
        // limbs the game tears off by itself (FlowCore.Limbs.Ask.cs)
        FlowCore.SeverHooks = Hook(h, typeof(HumanoidSever), nameof(HumanoidSever.Step), nameof(SeverStepPrefix), nameof(SeverStepPostfix))
                            + Hook(h, typeof(SeverBody), nameof(SeverBody.Separate), nameof(SeparatePrefix), null);
        // (144) .. and its other ways of pulling a part off (each ends in SeverBody.Finish -> Separate, outside HumanoidSever.Step): a rope on him
        // (RopeEndStep, LimbArrest under it), a part caught short in a fall or blow (DecelCatchStep), a limb overstretched (Overstretched), pulled
        // apart (TensileStep), his trunk tearing (TrunkTear). Owner: "if his head or a limb is pulled off (Like with rope) it uses the base gore".
        // CARL Strength's own pulls call SeverBody.DrawApart / Separate themselves, not through these: left to it as before.
        FlowCore.DrawHooks = Hook(h, typeof(SeverBody), nameof(SeverBody.DrawApart), null, nameof(DrawApartPostfix));
        // (170) his skin given to the bone of a piece just broken or cut off: our copy of its weights is old (FlowCore.Apart.cs)
        FlowCore.SkinSplitHooks = Hook(h, typeof(FracturePiece), nameof(FracturePiece.SkinSplit), null, nameof(SkinSplitPostfix))
                                + Hook(h, typeof(FracturePiece), nameof(FracturePiece.SkinSplitCut), null, nameof(SkinSplitPostfix));
        FlowCore.PullHooks = Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.RopeEndStep), nameof(RopePullPrefix), nameof(RopePullPostfix))
                           + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.LimbArrest), nameof(CatchPrefix), nameof(CatchPostfix))
                           + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.DecelCatchStep), nameof(CatchPrefix), nameof(CatchPostfix))
                           + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.Overstretched), nameof(PullPrefix), nameof(PullPostfix))
                           + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.TensileStep), nameof(PullPrefix), nameof(PullPostfix))
                           + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.TrunkTear), nameof(PullPrefix), nameof(PullPostfix));
        // his neck harder to cut through (FlowCore.Limbs.Clean.cs): the game's own cost of cutting bone, times NeckToughness there
        FlowCore.NeckHook = Hook(h, typeof(CutBody), nameof(CutBody.BoneCost937), null, nameof(BoneCostPostfix));
        // blunt blows on skulls (FlowCore.Heads.cs)
        FlowCore.SkullBlowHook = Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.SkullBlow960), null, nameof(SkullBlowPostfix));
        // .. and on the rest of him (FlowCore.Crush.cs): the game's melee code asks how heavy the struck part is, then the flesh takes it
        FlowCore.CrushHooks = Hook(h, typeof(MeleeInjury924), nameof(MeleeInjury924.PartMass), null, nameof(PartMassPostfix))
                            + Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.Impact), nameof(FleshImpactPrefix), null);
        // (110) crushed by the game's machines (the hydraulic press, anything slow and heavy: FlowCore.Press.cs): its crushing worked out on a
        // part, that part bursting open, and the split it opens on a flattened part
        FlowCore.PressHooks = Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.MachineCrush), nameof(MachineCrushPrefix), nameof(MachineCrushPostfix))
                            + Hook(h, typeof(HumanoidInjuries), nameof(HumanoidInjuries.CrushOpen), nameof(CrushOpenPrefix), null)
                            + Hook(h, typeof(HumanoidTissue), nameof(HumanoidTissue.OpenSplit1040), nameof(OpenSplitPrefix), null);
        // organs picked up: the game's grab, its physics gun, a VR hand (FlowCore.Organs.Hold.cs)
        FlowCore.GrabHooks = Hook(h, typeof(LabPlayer), nameof(LabPlayer.StartGrab), nameof(GrabPrefix), nameof(GrabPostfix), Type.EmptyTypes)
                           + Hook(h, typeof(LabPlayer), nameof(LabPlayer.GunGrab), nameof(GrabPrefix), nameof(GrabPostfix), Type.EmptyTypes)
                           + Hook(h, typeof(LabPlayer), nameof(LabPlayer.VrDragStart), nameof(VrGrabPrefix), nameof(VrGrabPostfix));
        // (175) his intestines are ours: the game's own never begin, and its reach into him finds none
        FlowCore.GutDoorHooks = Hook(h, typeof(HumanoidGut1040), nameof(HumanoidGut1040.Offer), nameof(GutOfferPrefix), null) + Hook(h, typeof(HumanoidGut1040), nameof(HumanoidGut1040.Expose), nameof(GutExposePrefix), null)
            + Hook(h, typeof(HumanoidGut1040), nameof(HumanoidGut1040.TakeAlong), nameof(GutTakePrefix), null) + Hook(h, typeof(HumanoidGut1040), nameof(HumanoidGut1040.TakeNear), nameof(GutTakePrefix), null);
        // (154: game 0.10.152j has two Records, one probably calling the other: whichever there are, only the outermost counts)
        int records = 0;
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(BloodContact)))
        {
            if (m.Name != nameof(BloodContact.Record)) continue;
            var ps = m.GetParameters();
            if (ps.Length < 2 || ps[0].ParameterType != typeof(Collision) || ps[1].ParameterType != typeof(bool)) continue;
            records += Hook(h, typeof(BloodContact), m.Name, nameof(ContactRecordPrefix), nameof(ContactRecordPostfix), System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(ps, p => p.ParameterType)));
        }
        SlamHook = records > 0;
        if (!SlamHook) Plugin.L.LogWarning("Sanguine: can't follow the game's BloodContact.Record: no body slams or falls of ours");
        // (125) the player's shots, to hit what stands of a torn head above the game's cut (FlowCore.Heads.Shot.cs). Not FireThrough:
        // it returns a game struct holding references (RoundResult)
        FlowCore.ShotHooks = Hook(h, typeof(LabPlayer), nameof(LabPlayer.FireRound), null, nameof(FireRoundPostfix))
                           + Hook(h, typeof(LabPlayer), nameof(LabPlayer.FireShell), null, nameof(FireShellPostfix));
    }

    // Names must match LabPlayer.FireRound's / FireShell's parameters.
    private static void FireRoundPostfix(Vector3 origin, Vector3 direction)
    {
        try { FlowCore.NoteShot(origin, direction, 300f, false); }
        catch { /* never disturb the game's shots */ }
    }
    private static void FireShellPostfix(LabPlayer __instance)
    {
        try
        {
            if (__instance == null) return;
            int n = __instance.LastPellets;
            var dirs = __instance.LastPelletDirs;
            var ends = __instance.LastPelletEnds;
            if (dirs == null || n <= 0) return;
            Vector3 o = __instance.LastShellOrigin;
            for (int i = 0; i < n && i < dirs.Length && i < 24; i++)
            {
                Vector3 d = dirs[i];
                float far = 300f;
                if (ends != null && i < ends.Length) { float e = (ends[i] - o).magnitude; if (e > 0.05f && e < 300f) far = e + 0.3f; }
                FlowCore.NoteShot(o, d, far, true);
            }
        }
        catch { /* never disturb the game's shots */ }
    }

    internal static bool SlamHook;
    private static bool slamHookBroken;

    private static void RoundPostfix(HumanoidTissue __instance) 
    {
        IntPtr body = IntPtr.Zero;
        try { body = __instance?.Body?.Pointer ?? IntPtr.Zero; } catch { }
        FlowCore.NoteRound(body);
        CraterPostfix(__instance);
    }
    // (a blade going in; its wound is booked as a round's while this runs)
    private static void SeverStepPrefix() { FlowCore.InSeverStep = true; }
    private static void SeverStepPostfix() { FlowCore.InSeverStep = false; }
    // (144) the game's other pulls (above); a tear finished inside one is the game's own, as in HumanoidSever.Step
    private static void PullPrefix() { FlowCore.PullDepth++; }
    private static void SkinSplitPostfix() => FlowCore.skinSplitAt = Time.time + 0.0001f;
    private static void PullPostfix() { if (FlowCore.PullDepth > 0) FlowCore.PullDepth--; }
    private static void CatchPrefix() { FlowCore.PullDepth++; FlowCore.CatchDepth++; }
    private static void CatchPostfix() { if (FlowCore.PullDepth > 0) FlowCore.PullDepth--; if (FlowCore.CatchDepth > 0) FlowCore.CatchDepth--; }
    private static void RopePullPrefix() { FlowCore.PullDepth++; FlowCore.RopeDepth++; }
    private static void RopePullPostfix() { if (FlowCore.PullDepth > 0) FlowCore.PullDepth--; if (FlowCore.RopeDepth > 0) FlowCore.RopeDepth--; }
    // Names must match SeverBody.Separate's parameters. Returns false: the game leaves it on.
    private static bool SeparatePrefix(SeverBody __instance, SeverSite s, SeverCause cause, ref bool __result)
    {
        if (broken) return true;
        if (FlowCore.RipCalling > 0) { __result = false; return false; }      // (168: we only loosen that joint)
        if (FlowCore.StrengthDepth > 0) { if (!FlowCore.StrengthTear(__instance, s)) return true; __result = true; return false; }      // (168: CARL Strength's: our cut, our ends)
        if (!FlowCore.TakeGameTear(__instance, s, cause)) return true;
        __result = false;
        return false;
    }
    // (168) a joint drawn part of the way apart (a rope tightening, CARL Strength pulling): our tears round it
    private static void DrawApartPostfix(SeverBody __instance, SeverSite s) { if (!broken) FlowCore.DrawnApart(__instance, s); }
    // (names must match LabEffects.SkinStain's parameters)
    private static bool SkinStainPrefix(HitZone zone, UnityEngine.Vector3 point) { try { return broken || !FlowCore.StainOurs(zone, point); } catch { return true; } }
    private static bool StabWoundPrefix() { try { return broken || !FlowCore.StabWoundOurs(); } catch { return true; } }
    private static void StabPrefix() { FlowCore.StabFrame = Time.frameCount; FlowCore.LastStabAt = Time.time; }
    private static void StabPostfix() { FlowCore.StabFrame = -1; }
    // (names must match HumanoidTissue.BladeSet56's parameters; static, no instance)
    private static void BladeSetPostfix(RagdollBody body)
    {
        FlowCore.WoundsTouched = true;
        FlowCore.BladeWoundAt = Time.time;
        try { FlowCore.NoteBodyWounded(body?.Pointer ?? IntPtr.Zero); } catch { }
    }
    private static void CraterPostfix(HumanoidTissue __instance)
    {
        FlowCore.WoundsTouched = true;
        FlowCore.NoteWounded(__instance);
        try { FlowCore.NoteBodyWounded(__instance?.Body?.Pointer ?? IntPtr.Zero); } catch { }
    }

    private static void GrabPrefix(LabPlayer __instance) { if (FlowCore.HatsWorn > 0) FlowCore.OfferHat(__instance, 0, default); if (FlowCore.OrgansOut > 0) FlowCore.OfferOrgan(__instance, 0, default); if (FlowCore.SkinOut > 0) FlowCore.OfferSkin(__instance, 0, default); if (FlowCore.BowelsOut > 0) FlowCore.OfferBowel(__instance, 0, default); if (FlowCore.FactoryLive) FlowCore.PressFactorySwitch(); if (FlowCore.SiteLive) FlowCore.PressSiteSwitch(); if (FlowCore.SubwayLive) FlowCore.PressSubwaySwitch(); if (FlowCore.SnowLive) FlowCore.PressSnowSwitch(); if (FlowCore.HospitalLive) FlowCore.PressHospitalSwitch(); }
    private static void GrabPostfix(LabPlayer __instance) { FlowCore.TookHat(__instance, 0, __instance.grabbed); if (FlowCore.OrgansOut > 0) FlowCore.TookOrgan(__instance, 0, __instance.grabbed); if (FlowCore.SkinOut > 0) FlowCore.TookSkin(__instance, 0, __instance.grabbed); if (FlowCore.BowelsOut > 0) FlowCore.TookBowel(__instance, 0, __instance.grabbed); }
    // (names must match LabPlayer.VrDragStart's parameters)
    private static void VrGrabPrefix(LabPlayer __instance, LabPlayer.VrHand x, Vector3 palm) { if (FlowCore.HatsWorn > 0) FlowCore.OfferHat(__instance, HandOf(__instance, x), palm); if (FlowCore.OrgansOut > 0) FlowCore.OfferOrgan(__instance, HandOf(__instance, x), palm); if (FlowCore.SkinOut > 0) FlowCore.OfferSkin(__instance, HandOf(__instance, x), palm); if (FlowCore.BowelsOut > 0) FlowCore.OfferBowel(__instance, HandOf(__instance, x), palm); }
    private static void VrGrabPostfix(LabPlayer __instance, LabPlayer.VrHand x) { if (x != null) FlowCore.TookHat(__instance, HandOf(__instance, x), x.Drag); if (FlowCore.OrgansOut > 0 && x != null) FlowCore.TookOrgan(__instance, HandOf(__instance, x), x.Drag); if (FlowCore.SkinOut > 0 && x != null) FlowCore.TookSkin(__instance, HandOf(__instance, x), x.Drag); if (FlowCore.BowelsOut > 0 && x != null) FlowCore.TookBowel(__instance, HandOf(__instance, x), x.Drag); }
    // (names must match HumanoidGut1040.Offer's and Expose's parameters)
    private static bool GutOfferPrefix(RagdollBody b, HitZone part, Vector3 at, Vector3 outward, float width, ref HumanoidGut1040 __result) { if (!FlowCore.OwnBowels) return true; __result = null; FlowCore.NoteGameGut(b, part, at, outward, width); return false; }
    private static bool GutExposePrefix(RagdollBody b, HitZone part, Vector3 at, Vector3 outward, float want, ref HumanoidGut1040 __result) { if (!FlowCore.OwnBowels) return true; __result = null; FlowCore.NoteGameGut(b, part, at, outward, 0.06f); return false; }
    private static bool GutTakePrefix(ref Rigidbody __result) { if (!FlowCore.OwnBowels) return true; __result = null; return false; }
    private static int HandOf(LabPlayer pl, LabPlayer.VrHand x)
    {
        var hands = pl.VrHands;
        for (int i = 0; hands != null && x != null && i < hands.Length; i++) if (hands[i] != null && hands[i].Pointer == x.Pointer) return i + 1;
        return 1;
    }

    // (names must match CutBody.BoneCost937's parameters: s, id)
    private static void BoneCostPostfix(CutBody.Slice s, ref float __result)
    {
        try
        {
            float k = FlowCore.NeckToughK;
            if (k <= 1.001f || s == null || !(__result > 0f) || FlowCore.OwnChopping) return;      // (96: not our own cut, his head torn off at the neck)
            if (!(s.Neck969 || CutBody.IsNeck969(s))) return;
            __result *= k;
            FlowCore.NeckCostsMade++;
        }
        catch { }
    }

    // (names must match HumanoidInjuries.SkullBlow960's parameters)
    private static void SkullBlowPostfix(HumanoidInjuries __instance, float lostJ, Vector3 site, float broughtJ)
    {
        try { FlowCore.NoteSkullBlow(__instance.Pointer, lostJ, site, broughtJ); } catch { }
    }

    // (names must match MeleeInjury924.PartMass' and HumanoidTissue.Impact's parameters)
    private static void PartMassPostfix(HitZone z) { try { if (z != null) FlowCore.NoteStruck(z.Pointer); } catch { } }
    private static void FleshImpactPrefix(HitZone zone, Vector3 point, Vector3 into, float energy, float footprint, float edge)
    {
        try
        {
            if (zone == null) return;
            if (FlowCore.InMachineNow) { FlowCore.NoteMachineImpact(zone.Pointer, energy); return; }      // (110: a machine crushing him, not a fall)
            FlowCore.NoteImpact(zone.Pointer, point, into, energy, footprint, edge);
        }
        catch { }
    }
    // (names must match HumanoidInjuries.MachineCrush's / CrushOpen's / HumanoidTissue.OpenSplit1040's parameters)
    private static void MachineCrushPrefix(HumanoidInjuries __instance, HitZone part, bool neck, float c, Vector3 at, Vector3 n, bool edge, float speed, float force)
    {
        try { if (FlowCore.CrushingMe) { FlowCore.InMachine = true; return; } if (__instance != null) FlowCore.NoteMachineCrush(__instance.Pointer, part == null ? IntPtr.Zero : part.Pointer, neck, c, at, n, edge, speed, force); } catch { }
    }
    private static void MachineCrushPostfix() { FlowCore.InMachine = false; }
    private static void CrushOpenPrefix(HumanoidInjuries __instance, HitZone part, bool neck, float c, Vector3 n)
    {
        try { if (__instance != null) FlowCore.NoteCrushOpen(__instance.Pointer, part == null ? IntPtr.Zero : part.Pointer, neck, c, n); } catch { }
    }
    private static void OpenSplitPrefix(HitZone zone, Vector3 point) { try { FlowCore.NoteOpenSplit(zone == null ? IntPtr.Zero : zone.Pointer, point); } catch { } }

    // the shapes a cut face is painted from have just been filled in: the skull may be among them
    private static void FaceMaterialPostfix() { try { FlowCore.ReadSkull(); } catch { } }
    // (names must match CutSkin.Draw's parameters; static)
    private static void CutDrawPostfix(CutBody cb) { if (!broken) FlowCore.OnCutDrawn(cb); }
    private static void TornTissuePostfix(TornTissue1050 __instance) { if (!broken) FlowCore.NoteTornTissue(__instance); }
    [HarmonyPriority(Priority.Last)]
    private static void PreCullPostfix(Camera __0) { if (broken) return; FlowCore.OnPreCull(); FlowCore.DrivePreCull(__0); FlowCore.DeepPreCull(__0); }
    private static void PostRenderPostfix(Camera __0) { if (!broken) FlowCore.DrivePostRender(__0); }
    internal static int KeysBlocked;
    private static bool DriveKeyPrefix(ref bool __result)
    {
        if (!FlowCore.Driving) return true;
        KeysBlocked++;
        __result = false;
        return false;
    }
    private static bool DriveAxisPrefix(ref float __result)
    {
        if (!FlowCore.Driving) return true;
        __result = 0f;
        return false;
    }
    internal static int DriveBlocked;
    private static bool DriveSkips(LabPlayer __instance)
    {
        if (!FlowCore.Driving || __instance == null || __instance.Pointer != FlowCore.DrivingPlayer) return true;
        DriveBlocked++;
        return false;
    }
    // (names must match Thermal1086.Composite86's parameters; static)
    private static void ThermalPrefix(Thermal1086.Cam86 v, RenderTexture src) { if (!broken) FlowCore.OnThermal(v, src); }
    // (names must match Thermal1086.Mark87's parameters) a renderer we hid isn't warm either
    // (182) the player's own steps on the ski town's snow: the game plays them as on a hard floor. It goes on counting them (our crunch follows its count), 60 dB quieter
    private static void StepPlayPrefix(LabPlayer __instance, ref float extraDb)
    {
        if (!FlowCore.StepsOnSnow || __instance == null || __instance.Pointer != FlowCore.StepsPlayer) return;
        extraDb -= 60f;
        FlowCore.StepsSilenced++;
    }
    private static bool PlayLandPrefix(bool remote, ref bool __result)
    {
        if (!FlowCore.StepsOnSnow || remote) return true;
        __result = true;
        FlowCore.StepsSilenced++;
        return false;
    }

    private static bool Mark87Prefix(Renderer r, ref bool __result)
    {
        if (broken || r == null) return true;
        try
        {
            if (!r.forceRenderingOff) return true;
            FlowCore.HeatMarksSkipped++;
            __result = false;
            return false;
        }
        catch { return true; }
    }

    // it has just looked whether anything of his insides lies bare: on a body with a hole of ours, no (FlowCore.InsidesOut)
    private static void InsideReadPostfix(OrganXRay __instance, RagdollBody d)
    {
        if ((FlowCore.InsidesOut.Count == 0 && FlowCore.InsidesWere.Count == 0) || d == null) return;
        try
        {
            var all = __instance.insideOf;
            if (!FlowCore.InsidesOut.Contains(d.Pointer))
            {
                // (as the game had it, when they are to be seen again)
                if (!FlowCore.InsidesWere.TryGetValue(d.Pointer, out var was)) return;
                FlowCore.InsidesWere.Remove(d.Pointer);
                if (all == null || !all.TryGetValue(d, out var r0) || r0 == null || r0.Any || r0.Open) return;
                r0.Any = was.Any; r0.Open = was.Open; r0.OrgOn = was.Org;
                return;
            }
            // (Any: his ribs and the like; Open: his organs. It draws him if either is set, and works them out again only
            // when something of him has gone)
            if (all == null || !all.TryGetValue(d, out var rec) || rec == null || !(rec.Any || rec.Open)) return;
            FlowCore.InsidesWere[d.Pointer] = (rec.Any, rec.Open, rec.OrgOn);
            rec.Any = false;
            rec.Open = false;
            rec.OrgOn = false;
            FlowCore.InsidesLeftOut++;
        }
        catch { }
    }

    // a skull whose brain fell out (FlowCore.Organs.cs) shows none inside any more
    private static void MenuPrefix() { try { GasStationMap.Register(); } catch { } }
    private static void ResetPrefix() { try { OurMaps.Reset(); } catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the map couldn't be put up anew: {e.Message}"); } }
    private static void MapBuildPrefix() => FlowCore.MapIsBuilt(true);
    private static void MapBuiltPrefix() => FlowCore.MapIsBuilt(false);

    private static bool TissueChunkPrefix(RagdollBody body, int part, bool skull, ref bool __result)
    {
        if (broken) return true;
        try { if (!FlowCore.GameHeadBitHidden(body, part, skull)) return true; } catch { return true; }
        __result = false;
        return false;
    }

    private static void BrainCanPostfix(HumanoidTissue __instance, ref bool __result)
    {
        if (!__result || FlowCore.Brainless.Count == 0) return;
        try { if (FlowCore.Brainless.TryGetValue(__instance.Pointer, out int id) && __instance.Body.Id == id) __result = false; }
        catch { }
    }

    internal static bool LandingHookBroken;
    private static int recordDepth;
    private static void ContactRecordPrefix() => recordDepth++;
    private static void ContactRecordPostfix(BloodContact __instance, Collision c, bool enter)
    {
        if (--recordDepth > 0) return;                       // (the same contact, passed on inside the game)
        recordDepth = 0;
        if (!enter) return;
        if (!slamHookBroken && FlowCore.SlamsOn)
        try
        {
            if (__instance.Impact)
            {
                float sp = __instance.ImpactSpeed;
                if (sp > FlowCore.SlamMinSpeed)
                {
                    var rb = __instance.body;
                    // (150: the getters, in the world. The fields are in the space of what he hit if that can move: blood of a body under the
                    // crane's blocks was thrown at the map's middle)
                    FlowCore.NoteSlam(__instance.ImpactPoint, __instance.ImpactNormal, sp, rb != null ? rb.Pointer : IntPtr.Zero);
                }
            }
        }
        catch (Exception e)
        {
            slamHookBroken = true;
            Plugin.L.LogWarning($"Sanguine: body slams off (can't read the game's impacts): {e.Message}");
        }
        // (150) how fast that part went straight into it, for our own gore (FlowCore.Landing.cs)
        if (LandingHookBroken || c == null || !FlowCore.FallsOn) return;
        try
        {
            Vector3 rel = c.relativeVelocity;
            if (!(rel.sqrMagnitude > FlowCore.FallFrom * FlowCore.FallFrom)) return;
            if (c.contactCount < 1) return;
            var at = c.GetContact(0);
            Vector3 n = at.normal;
            float v = MathF.Abs(rel.x * n.x + rel.y * n.y + rel.z * n.z);
            if (v < FlowCore.FallFrom) return;
            var me = __instance.body;
            var col = c.collider;
            var other = col != null ? col.attachedRigidbody : null;
            FlowCore.NoteLanding(me != null ? me.Pointer : IntPtr.Zero, other != null ? other.Pointer : IntPtr.Zero, at.point, n, v);
        }
        catch (Exception e)
        {
            LandingHookBroken = true;
            Plugin.L.LogWarning($"Sanguine: our own gore for hard landings off (can't read the game's collisions): {e.Message}");
        }
    }

    internal const int MopWeaponHookCount = 12;
    internal static int MopWeaponHooks, MopArmHooks, MopTriggersBlocked, MopShotsBlocked;
    private static bool inFpPose, fpHandBroken;

    private static bool MopBlocks(LabPlayer p)
        => p != null && ((FlowCore.MopHoldsHands && p.Pointer == FlowCore.MopPlayerPtr) || (FlowCore.Driving && p.Pointer == FlowCore.DrivingPlayer));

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
        try { V3 at = c; FlowCore.MopHand(__instance, h, ref at, ref r, __result); c = at; }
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

    // (187) a round on a pane of the game's glass (names must match Glass1081.Hit's parameters)
    private static void GlassHitPostfix(Glass1081.Pane p, UnityEngine.Vector3 dirWorld, float dose) { try { if (p != null) FlowCore.NotePaneHit(p, dirWorld, dose); } catch { } }
    // (184) a pane of the game's glass breaking: which way (names must match Glass1081.Break's parameters)
    private static void GlassBreakPostfix(Glass1081.Pane p, UnityEngine.Vector3 dirWorld) { try { if (p != null) FlowCore.NotePaneBreak(p.Pointer, dirWorld); } catch { } }

    private static int Hook(Harmony h, Type type, string method, string prefix, string postfix, Type[] args = null)
    {
        try
        {
            var m = AccessTools.Method(type, method, args);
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
        recordDepth = 0;
        // (out of every physics step by now: a step that threw left its count up)
        FlowCore.PullDepth = 0; FlowCore.RopeDepth = 0; FlowCore.CatchDepth = 0; FlowCore.InSeverStep = false;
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
    private static bool BodyPutPrefix(BodyBlood __instance, Vector3 p, ref float ml)
    {
        if (broken) return true;
        try { if (FlowCore.SearedPut(__instance, p)) return false; }      // (152) burnt shut by molten metal
        catch { }
        try { ml = FlowCore.PoolBleedPut(__instance, p, ml); }   // (129) upside down: more out by his head, less lower down
        catch { }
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
    internal static readonly System.Collections.Generic.List<Vector3> OrganHits = new();       // all of them, while organs lie about
    private static bool BulletMarkPrefix(RaycastHit hit)
    {
        try
        {
            if (FlowCore.NoteRimMark(hit)) return false;            // (139) a round into what stands of a torn head: ours (no decal of the game's on it)
            if (BulletHits.Count < 64 && hit.normal.y > 0.5f) BulletHits.Add(hit.point);
            if (FlowCore.SnowLive) FlowCore.NoteSnowMark(hit.point); if (FlowCore.HazardsLive) FlowCore.NoteHazardMark(hit); if (FlowCore.SlaughterLive) FlowCore.NoteSlaughterMark(hit);           // (133) bullets on the gas station's pumps, tanks, cans, spilt fuel
            if ((FlowCore.OrgansOut > 0 || FlowCore.BowelsOut > 0) && OrganHits.Count < 64) OrganHits.Add(hit.point);
        }
        catch { /* never disturb the game's bullets */ }
        return true;
    }

    // Explosions (0.6.3): pools round them burst. Names must match LabEffects.Explosion's parameters.
    internal static readonly System.Collections.Generic.List<Vector3> Blasts = new();
    private static void ExplosionPrefix(Vector3 at)
    {
        try { FlowCore.ExplodedAt = Time.time; if (Blasts.Count < 16) Blasts.Add(at); if (FlowCore.NewBlasts.Count < 16) FlowCore.NewBlasts.Add(at); if (FlowCore.HazardsLive) FlowCore.NoteHazardBlast(at); if (FlowCore.SnowLive) FlowCore.NoteSnowBlast(at); }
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
