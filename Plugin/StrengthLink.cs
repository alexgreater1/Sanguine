using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// With CARL Strength installed too, each organ comes out of him once (0.6.4). Strength keeps who has lost
/// what in two sets (Organs.had = body, the game's organ model, the heart -1; Organs.brainsOut = body):
/// Sanguine writes what it lets out into them and leaves alone what is in them already (torn out by hand).
/// Where Strength would drop a brain (stomped, crushed, shot open) or cut one in two, Sanguine's comes out
/// instead, and at a cut through the trunk only Sanguine's organs spill: the ones Strength would show in the cut
/// (lungs, stretched and cut off flat: owner: "looks weird") are left out. Its files and settings aren't
/// touched, and with "Organs fall out" off it does everything itself as before.
/// </summary>
internal static class StrengthLink
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static bool done;
    private static int tries;
    private static float lookAgainAt;
    private static HashSet<(int, int)> had;
    private static HashSet<int> brainsOut;
    private static Harmony harmony;
    internal static string State = "not installed";

    internal static void Look()
    {
        if (done || Time.unscaledTime < lookAgainAt) return;
        lookAgainAt = Time.unscaledTime + 4f;
        if (++tries > 5) { done = true; return; }                 // not installed
        try
        {
            Type organs = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                organs = asm.GetType("CarlStrength.Organs", false);
                if (organs != null) break;
            }
            if (organs == null) return;
            done = true;
            had = organs.GetField("had", Any)?.GetValue(null) as HashSet<(int, int)>;
            brainsOut = organs.GetField("brainsOut", Any)?.GetValue(null) as HashSet<int>;
            harmony = new Harmony(Plugin.Guid + ".strength");
            int hooks = Patch(organs, "BrainOut", nameof(BrainOutPrefix)) + Patch(organs, "BrainCut", nameof(BrainCutPrefix)) + Patch(organs, "CutThrough", nameof(CutThroughPrefix), nameof(CutThroughFinalizer));
            // (168) parts it tears off: our stages, our ends (FlowCore.Rip.cs); its own strings and spine there left out
            var rip = organs.Assembly.GetType("CarlStrength.Rip", false);
            var strings = organs.Assembly.GetType("CarlStrength.Strings", false);
            var spine = organs.Assembly.GetType("CarlStrength.Spine", false);
            FlowCore.StrengthHooks = (rip == null ? 0 : Patch(rip, "Sever", nameof(TearPrefix), nameof(TearFinalizer)) + Patch(rip, "InTwo", nameof(TearPrefix), nameof(TearFinalizer)) + Patch(rip, "BandOff", nameof(TearPrefix), nameof(TearFinalizer)))
                                   + (strings == null ? 0 : Patch(strings, "Make", nameof(MakePrefix))) + (spine == null ? 0 : Patch(spine, "Make", nameof(MakePrefix)))
                                   // (170) what it tears short of off: his chest, side and belly opened, his skin round a joint or the middle of a limb, his waist
                                   + (rip == null ? 0 : Patch(rip, "Wound", nameof(WoundPrefix), null, 10) + Patch(rip, "SkinRips", nameof(SkinRipsPrefix), null, 9) + Patch(rip, "WaistRips", nameof(WaistRipsPrefix)));
            State = $"shares {(had != null ? 1 : 0) + (brainsOut != null ? 1 : 0)} of 2 lists, {hooks} of 3 hooks";
            Plugin.L.LogInfo($"Sanguine: CARL Strength found ({organs.Assembly.GetName().Version}): organs that fall out are Sanguine's, those torn out by hand stay its own ({State})");
        }
        catch (Exception e)
        {
            done = true;
            State = "installed, not linked";
            Plugin.L.LogWarning($"Sanguine: can't share organs with CARL Strength (some may come out twice): {e.Message}");
        }
    }

    private static int Patch(Type t, string name, string prefix, string finalizer = null, int args = -1)
    {
        try
        {
            MethodInfo m = null;
            if (args < 0) m = t.GetMethod(name, Any);
            else foreach (var q in t.GetMethods(Any)) if (q.Name == name && q.GetParameters().Length == args) m = q;
            if (m == null) return 0;
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(StrengthLink), prefix), finalizer: finalizer != null ? new HarmonyMethod(typeof(StrengthLink), finalizer) : null);
            return 1;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: CARL Strength's {name} can't be shared: {e.Message}");
            return 0;
        }
    }

    // (168) while one of these runs, what it has the game take apart (SeverBody.Separate) is cut and torn by us
    private static void TearPrefix() => FlowCore.StrengthDepth++;
    private static void TearFinalizer() { if (FlowCore.StrengthDepth > 0) FlowCore.StrengthDepth--; }
    private static V3 Of(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    // int Wound(RagdollBody b, HitZone z, V p, V outw, int n, float radius, float depth, float edge, V? toward, V? alongDir): its row of holes
    private static bool WoundPrefix(object[] __args, ref int __result)
    {
        try
        {
            if (__args[0] is not RagdollBody b || __args[1] is not HitZone z || __args[2] is not System.Numerics.Vector3 p || __args[3] is not System.Numerics.Vector3 o || __args[4] is not int n || __args[5] is not float r || __args[6] is not float d) return true;
            V3 along;
            if (__args[9] is System.Numerics.Vector3 a) along = Of(a);
            else
            {
                if (b.Chest == null || b.Pelvis == null) return true;
                along = (V3)b.Pelvis.worldCenterOfMass - (V3)b.Chest.transform.position;
            }
            if (!FlowCore.StrengthWound(b, z, Of(p), Of(o), along, n, r, d)) return true;
            __result = n;
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: a wound left to CARL Strength: {e.Message}"); return true; }
    }
    // int SkinRips(RagdollBody b, HitZone z, float ring, V jp, V axis, V pull, int n, float a, float bb): 3 of them = the skin tearing, 5 = half through
    private static bool SkinRipsPrefix(object[] __args, ref int __result)
    {
        try
        {
            if (__args[0] is not RagdollBody b || __args[1] is not HitZone z || __args[3] is not System.Numerics.Vector3 at || __args[6] is not int n) return true;
            if (!FlowCore.StrengthPull(b, z, Of(at), n >= 5 ? 0.66f : 0.34f)) return true;
            __result = n;
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: skin rips left to CARL Strength: {e.Message}"); return true; }
    }
    // int WaistRips(RagdollBody b, HitZone wz, float torn)
    private static bool WaistRipsPrefix(object[] __args, ref int __result)
    {
        try
        {
            if (__args[0] is not RagdollBody b || __args[1] is not HitZone z || __args[2] is not float torn || b.Pelvis == null) return true;
            if (!FlowCore.StrengthPull(b, z, b.Pelvis.worldCenterOfMass, Math.Clamp(torn * 0.85f, 0.2f, 0.7f))) return true;
            __result = 4;
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: his waist left to CARL Strength: {e.Message}"); return true; }
    }
    // Strings.Make / Spine.Make(RagdollBody b, ..): not where ours are
    private static bool MakePrefix(object[] __args) => !(__args.Length > 0 && __args[0] is RagdollBody b && FlowCore.RippedLately(b));

    internal static void Unlink()
    {
        try { harmony?.UnpatchSelf(); } catch { }
    }

    internal static bool Has(int body, int model) => had != null && had.Contains((body, model));
    internal static void Take(int body, int model) => had?.Add((body, model));
    internal static bool HasBrain(int body) => brainsOut != null && brainsOut.Contains(body);
    internal static void TakeBrain(int body) => brainsOut?.Add(body);

    // BrainOut(RagdollBody b, HitZone head, BrainWay way, Vector3 dir, float k, string why) -> bool.
    // way: 0 whole, 1 in halves (cut through: BrainCut below), 2 crushed. False = skip Strength's.
    private static bool BrainOutPrefix(object[] __args, ref bool __result)
    {
        if (!FlowCore.OrgansOn) return true;
        try
        {
            RagdollBody b = null;
            int way = 0;
            float k = 1f;
            V3 dir = default;
            string why = "";
            foreach (var a in __args)
            {
                if (a is RagdollBody rb) b = rb;
                else if (a is Enum e) way = Convert.ToInt32(e);
                else if (a is System.Numerics.Vector3 v) dir = new V3(v.X, v.Y, v.Z);
                else if (a is float f) k = f;
                else if (a is string s) why = s;
            }
            if (b == null || way == 1) return true;
            int id = b.Id;
            // (it counts the openings under a dent as holes: the skin over them is whole, nothing falls out there)
            if (way == 0 && FlowCore.OnlyCavedIn(b)) { __result = false; return false; }
            if (FlowCore.BrainKeptIn(id)) { FlowCore.brainsKeptInSinceLog++; __result = false; return false; }      // (105: his head popped off whole)
            if (HasBrain(id) || !FlowCore.TakeBrain(b, dir, k, way == 2, why)) return true;
            TakeBrain(id);
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: a brain left to CARL Strength: {e.Message}");
            return true;
        }
    }

    // BrainCut(RagdollBody b, HitZone head, Vector3 p, Vector3 n, string why, bool own): his head is cut in two
    private static bool BrainCutPrefix(object[] __args)
    {
        if (!FlowCore.OrgansOn) return true;
        try
        {
            if (__args.Length < 4 || __args[0] is not RagdollBody b || __args[1] is not HitZone head || __args[2] is not System.Numerics.Vector3 p || __args[3] is not System.Numerics.Vector3 n) return true;
            if (HasBrain(b.Id)) return true;                      // (out already: it does nothing then)
            return !FlowCore.HeadCut(b, head, new V3(p.X, p.Y, p.Z), new V3(n.X, n.Y, n.Z), __args.Length > 4 && __args[4] is string why ? why : "his head cut in two");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: a brain cut in two left to CARL Strength: {e.Message}");
            return true;
        }
    }

    // CutThrough(RagdollBody b, Vector3 p, Vector3 n, string why). While it runs, every organ he still has counts
    // as gone, so it makes none of its own there (ones already pulled loose are still its).
    private static void CutThroughPrefix(object[] __args, out List<(int, int)> __state)
    {
        __state = null;
        if (!FlowCore.OrgansOn) return;
        try
        {
            if (__args.Length < 3 || __args[0] is not RagdollBody b || __args[1] is not System.Numerics.Vector3 p || __args[2] is not System.Numerics.Vector3 n) return;
            FlowCore.CutOpen(b, new V3(p.X, p.Y, p.Z), new V3(n.X, n.Y, n.Z), __args.Length > 3 && __args[3] is string why ? why : "cut through");
            if (had == null) return;
            __state = new List<(int, int)>();
            foreach (int m in FlowCore.OrganModels()) if (had.Add((b.Id, m))) __state.Add((b.Id, m));
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: a cut left to CARL Strength: {e.Message}"); }
    }
    private static void CutThroughFinalizer(List<(int, int)> __state)
    {
        if (__state != null && had != null) foreach (var m in __state) had.Remove(m);
    }
}
