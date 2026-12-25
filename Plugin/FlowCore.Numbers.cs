using System;
using System.Collections.Generic;
using ImpactLab;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (149) Whose number is it? Nearly everything Sanguine keeps about a CARL (how hurt his head is, whether his brain is out, his teeth, what is torn
/// off or crushed) is kept under his number, `RagdollBody.Id`, and the game counts those anew whenever a map is loaded: the new body 11 was
/// taken for the old one, whose head had long gone. So a shot "broke" a head that counted as broken already, no hole of ours was made, and the
/// game's own gore stayed on him for good (owner: "occasionally ... our gore just doesnt show up. But then after you press clear all carls, it
/// starts showing up", as clearing moves the numbers on). Now a number seen before on another body means: forget all that was kept under it.
/// A map being built also clears everything of the old one: its patches of blood stayed (Night Shift began with all 256 held by the building site).
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<int, (IntPtr Body, IntPtr Native)> numbered = new();
    private readonly List<int> numbersAgain = new();
    private static bool mapBuilding;
    private static int mapsBuilt;
    internal static int MapBuildHooks, ResetHook;
    private int numbersAgainAll, statesForgotten, mapsCleared;

    // (as it begins, and once more as it is done: a frame of ours may lie between)
    private static bool mapBegun;
    internal static void MapIsBuilt(bool begins) { mapBuilding = true; mapBegun = begins; if (begins) mapsBuilt++; }

    // before anything of the frame: a map was built since the last one
    private void NewMap()
    {
        if (!mapBuilding) return;
        mapBuilding = false;
        mapsCleared++;
        TakeModeNow();
        ClearAll();
        bodies.Clear();
        bodiesListedAt = -9f;
        tilesPlayer = IntPtr.Zero;
        if (!mapBegun && Settings.DebugLog.Value) Plugin.L.LogInfo("Sanguine: the game built a map: all blood and gore of the old one forgotten");
    }

    // each time the scene's bodies are listed
    private void CheckNumbers()
    {
        numbersAgain.Clear();
        IntPtr own = OwnBody();
        bool earlier = false;
        foreach (var b in bodies)
        {
            try
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                int id = b.Id;
                var me = (b.Pointer, b.GetCachedPtr());
                if (numbered.TryGetValue(id, out var was)) { if (was == me) earlier = true; else numbersAgain.Add(id); }
                numbered[id] = me;
            }
            catch { }
        }
        if (numbersAgain.Count == 0) return;
        numbersAgainAll += numbersAgain.Count;
        int kept = 0;
        foreach (int id in numbersAgain) if (KeptUnder(id)) kept++;
        if (kept > 0)
        {
            statesForgotten += kept;
            // nobody of before is left: all that is kept per body goes at once (as on a new level, but the blood on the floors stays)
            if (!earlier) ForgetBodies();
            else foreach (int id in numbersAgain) ForgetBody(id);
        }
        if (Settings.DebugLog.Value)
            Plugin.L.LogInfo($"Sanguine: {numbersAgain.Count} CARL(s) with numbers used before ({string.Join(", ", numbersAgain)}): {(kept == 0 ? "nothing was kept under them" : $"what was kept of the earlier ones forgotten ({kept} of them had something{(earlier ? "" : "; nobody of before is left: all of it")})")}");
    }

    private bool KeptUnder(int id)
    {
        if (headStates.ContainsKey(id) || insides.ContainsKey(id) || crushed.ContainsKey(id) || shotHoles.ContainsKey(id) || cratersSeen.ContainsKey(id) || bodiesWatched.Contains(id)
            || spineAt.ContainsKey(id) || pressFlat.ContainsKey(id) || realSize.ContainsKey(id) || breathers.ContainsKey(id) || throats.ContainsKey(id) || mouths.ContainsKey(id) || limbHits.ContainsKey(id)) return true;
        foreach (var k in tornStates.Keys) if (k.Item1 == id) return true;
        foreach (var k in handStates.Keys) if (k.Item1 == id) return true;
        foreach (var o in opens) if (o.Id == id) return true;
        return false;
    }

    private void ForgetBodies()
    {
        DropLivors();
        mouths.Clear();
        limbs.Clear();
        slamLandings.Clear();
        ClearChunks();
        ClearSpray();
        ClearOrgans(true);
        ClearHeads();
        ClearSpines();
        ClearStrands();
        partsSeen.Clear();
        realSize.Clear();
        limbHits.Clear();
        hisGrips.Clear();
        cutHeads.Clear();
        brainMids.Clear();
        pressLastAt.Clear();
        ClearLandings();
        spineAt.Clear();
        pooledById.Clear();
        necksCut.Clear();
        letGameTear.Clear();
        ClearCrush();
        othersBlade.Clear(); flayed.Clear();
    }

    // one of them, others of before still being there
    private void ForgetBody(int id)
    {
        numbered.TryGetValue(id, out var me);
        axeHeads.Remove(id);
        headStates.Remove(id); insides.Remove(id); crushed.Remove(id); shotHoles.Remove(id); cratersSeen.Remove(id); bodiesWatched.Remove(id); dentChanges.Remove(id); dentBackSeen.Remove(id);
        spineAt.Remove(id); pressFlat.Remove(id); pressLastAt.Remove(id); fallStates.Remove(id); pressOrgans.Remove(id); realSize.Remove(id); breathers.Remove(id); throats.Remove(id); lips.Remove(id);
        mouths.Remove(id); limbHits.Remove(id); hisGrips.Remove(id); cutHeads.Remove(id); partsSeen.Remove(id); pooledById.Remove(id);
        ForgetOthers(me.Body);
        cavedIn.Remove(me.Body); brainMids.Remove(me.Body); necksCut.Remove(me.Body); letGameTear.Remove(me.Body);
        bowelsGone.Remove(id); ForgetBones(id); ForgetRips(id); faceBars.Remove(id);
        for (int i = pelts.Count - 1; i >= 0; i--) if (pelts[i].Id == id) DropPelt(i);
        sears.RemoveAll(s => s.Id == id); colds.RemoveAll(c => c.Id == id);
        ForgetPairs(tornStates, id); ForgetPairs(handStates, id); ForgetPairs(handGeos, id); ForgetPairs(limbCutAt, id); ForgetPairs(pressParts, id);
        foreach (var kv in new List<KeyValuePair<IntPtr, JointBody>>(jointBodies)) if (kv.Value.Id == id) jointBodies.Remove(kv.Key);
        headJobs.RemoveAll(j => j.Id == id); spineJobs.RemoveAll(j => j.Id == id); limbJobs.RemoveAll(j => j.Id == id);
        for (int i = opens.Count - 1; i >= 0; i--)
        {
            var o = opens[i];
            if (o.Id != id) continue;
            DropSeen(o);
            if (o.Rim != null) { rims.Remove(o.Rim); DropRim(o.Rim); }
            opens.RemoveAt(i);
        }
    }

    private static void ForgetPairs<T>(Dictionary<(int, int), T> of, int id)
    {
        List<(int, int)> gone = null;
        foreach (var k in of.Keys) if (k.Item1 == id) (gone ??= new()).Add(k);
        if (gone != null) foreach (var k in gone) of.Remove(k);
    }

    private string NumbersStatus() => $"bodies with a number used before {numbersAgainAll} (what was kept of {statesForgotten} earlier ones forgotten); maps built {mapsBuilt} (all cleared {mapsCleared}x, hooks {MapBuildHooks} of 2)";
}