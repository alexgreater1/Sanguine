using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (185, owner: "a couple bugs with clothed carls, such as cut off limbs stretching and our burning taking patches out of his clothes rather
/// than really burning it") His shirt and jeans are skinned meshes of their own ("Garment shirt987", CarlGore/Cloth987), on the same bones.
///  - stretching: nothing looked at them as he came apart: a sleeve stayed drawn between his shoulder and an arm 3 m off (capture 210931).
///    Now what spans two of his pieces is taken out of them as out of his skin (FlowCore.Apart.cs).
///  - burning: our burnt and crushed skin is drawn a few mm nearer the eye than his own (so that it covers the game's), and that was in front of
///    the cloth, which lies closer than that: bare burnt skin showed through whole jeans. Now the cloth is drawn right after those sheets
///    (they write no depth), so it covers them; the game singes, chars and burns it through by itself, and our burnt skin shows in the holes.
/// </summary>
internal sealed partial class FlowCore
{
    private const int ClothQueue = 2465;                     // (burnt and crushed skin: 2460)
    private readonly List<SkinnedMeshRenderer> garments = new();
    private readonly Dictionary<IntPtr, int> garmentMeshes = new();
    private float garmentsAt = -1f; private int garmentsQueuedSL, apartClothSinceLog, garmentErrors, clothLogs;

    private void LookForGarments(float now)
    {
        if (garmentErrors > 3 || (now < garmentsAt && now > garmentsAt - 1f)) return;
        garmentsAt = now + 0.4f;
        garments.Clear(); garmentMeshes.Clear();
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<SkinnedMeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var r = new SkinnedMeshRenderer(all[i].Pointer);
                if (!(r.name ?? "").StartsWith("Garment", StringComparison.Ordinal)) continue;
                garments.Add(r);
                var m = r.sharedMesh;
                if (m != null) { garmentMeshes.TryGetValue(m.Pointer, out int n); garmentMeshes[m.Pointer] = n + 1; }
                var mats = r.sharedMaterials;
                for (int k = 0; mats != null && k < mats.Length; k++)
                    if (mats[k] != null && mats[k].renderQueue < ClothQueue) { mats[k].renderQueue = ClothQueue; garmentsQueuedSL++; }
            }
        }
        catch (Exception e) { if (++garmentErrors < 3) Plugin.L.LogWarning($"Sanguine: his clothes: {e}"); }
    }

    // while anybody is burnt, crushed or in pieces
    private void UpdateClothes(float now) { if (burns.Count > 0 || crushSheets.Count > 0 || inPieces.Count > 0) LookForGarments(now); }

    // his clothes' meshes (one that several wear is nobody's to cut)
    private IEnumerable<(SkinnedMeshRenderer R, Mesh M)> ClothesOf(RagdollBody b)
    {
        var t = b.transform;
        foreach (var r in garments)
        {
            if (r == null || r.WasCollected || !r.enabled || !r.transform.IsChildOf(t)) continue;
            var m = r.sharedMesh;
            if (m == null || garmentMeshes.TryGetValue(m.Pointer, out int n) && n > 1) continue;
            yield return (r, m);
        }
    }

    // how far the game has burnt what he wears (cells of its cloth: singed, charred, burnt through)
    private static string ClothBurnt(RagdollBody b)
    {
        try { var d = Garment990.Of(b, false); return d == null ? "wears nothing, or nothing damaged" : $"singed {d.Singed}, charred {d.Charred}, burnt through {d.Through}"; }
        catch (Exception e) { return "not readable: " + e.Message; }
    }
    private string ClothStatus()
    {
        string say = ""; int left = 3;
        foreach (var o in burns) { if (o.B == null || o.B.WasCollected || left == 0 || say.Contains($"body {o.Id}:")) continue; left--; say += $" body {o.Id}: {ClothBurnt(o.B)};"; }
        string s = $"clothes: {garments.Count} worn, drawn over burnt and crushed skin (queue set {garmentsQueuedSL}x), stretched between his pieces taken out {apartClothSinceLog} triangles;{say}";
        garmentsQueuedSL = apartClothSinceLog = 0;
        return s;
    }
}
