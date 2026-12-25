using System;
using System.Collections.Generic;
using System.Text;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

// 86: the player's weapon drawn after the gore. Owner: "the gore is visible through weapons, when it shouldn't be (if you aim a
// gun at a part of his gore, you can see it through the gun)". Holes, organs and wound sheets are drawn after everything solid
// (queues 2500-2504: they must come after the game's own insides). A weapon drawn before them that doesn't keep its depth, or
// one in a queue between, lets them through. So the weapon's materials go to 2505, just after them; drawn later with its own
// depth it still stands in front of what it is in front of. (Not seen in a capture: F9 now lists the weapon's materials and
// the cameras.) With it: CarlFlowPit / CarlFlowHollow clear any stencil marks they didn't set before marking (a weapon's
// shader leaving those bits would have let the hole's own depth reset go over it).
internal sealed partial class FlowCore
{
    private const int GunQueue = 2505;
    private float gunCheckAt;
    private readonly HashSet<IntPtr> gunMatsSeen = new();
    private readonly Dictionary<IntPtr, Material> gunCopies = new();
    private readonly HashSet<IntPtr> gunCopyPtrs = new();
    private int gunMatsLifted, gunMatsLiftedSinceLog;
    private string gunLiftedFrom = "";

    private void KeepGunOverGore(float now)
    {
        if (now < gunCheckAt || player == null) return;
        gunCheckAt = now + 1.5f;
        try
        {
            var rs = player.weaponRenderers;
            if (rs == null) return;
            if (gunMatsSeen.Count > 400) gunMatsSeen.Clear();
            IntPtr arms = FpArmsPtr();
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                // (not his arms: their skin may be the material every body is drawn with; drawn after the holes, it would cover them)
                if (r == null || r.Pointer == arms) continue;
                var ms = r.sharedMaterials;
                if (ms == null) continue;
                bool swapped = false;
                for (int k = 0; k < ms.Length; k++)
                {
                    var m = ms[k];
                    if (m == null || gunCopyPtrs.Contains(m.Pointer)) continue;            // (one of our copies already)
                    int q = m.renderQueue;
                    string sh = m.shader != null ? m.shader.name : "?";
                    bool skin = sh.Contains("Skin", StringComparison.OrdinalIgnoreCase) || sh.Contains("Blood", StringComparison.OrdinalIgnoreCase) || sh.Contains("Gore", StringComparison.OrdinalIgnoreCase);
                    bool say = gunMatsSeen.Add(m.Pointer) && Settings.DebugLog.Value;
                    if (skin)
                    {
                        if (say) Plugin.L.LogInfo($"Sanguine: the weapon's '{r.name}' drawn with '{m.name}' (shader '{sh}', queue {q}): left where it is (skin or blood)");
                        continue;
                    }
                    if (say) Plugin.L.LogInfo($"Sanguine: the weapon's '{r.name}' drawn with '{m.name}' (shader '{sh}', queue {q}, layer {r.gameObject.layer}){(q < GunQueue ? $": a copy of it at {GunQueue}, after the gore" : "")}");
                    if (q >= GunQueue) continue;
                    // (123) a copy of its own: the material can be the level's too (the AK's sleeve is drawn with the lab's 'Floor', others
                    // with 'Graphite', 'Joint rubber'), and moving that one put the level's floors and pads after the gore as well
                    if (!gunCopies.TryGetValue(m.Pointer, out var copy) || copy == null || copy.WasCollected)
                    {
                        copy = new Material(m) { name = m.name + " (Sanguine: drawn after the gore)" };
                        copy.renderQueue = GunQueue;
                        gunCopies[m.Pointer] = copy;
                        gunCopyPtrs.Add(copy.Pointer);
                        gunMatsLifted++;
                        gunMatsLiftedSinceLog++;
                        if (gunLiftedFrom.Length < 80) gunLiftedFrom += (gunLiftedFrom.Length > 0 ? ", " : "") + q;
                    }
                    ms[k] = copy;
                    swapped = true;
                }
                if (swapped) r.sharedMaterials = ms;
            }
        }
        catch (Exception e) { if (Settings.DebugLog.Value && gunMatsLifted >= 0) { Plugin.L.LogWarning($"Sanguine: the weapon's materials not read: {e.Message}"); gunMatsLifted = -1000000; } }
    }

    private string GunOverStatus()
    {
        string s = $"weapon materials drawn after the gore {Math.Max(0, gunMatsLifted)} (now {gunMatsLiftedSinceLog}; were at queues {(gunLiftedFrom.Length > 0 ? gunLiftedFrom : "-")})";
        gunMatsLiftedSinceLog = 0;
        return s;
    }

    // (F9) the weapon's materials and the cameras, for a capture where gore shows through it
    private void GunCaptureInfo(StringBuilder sb)
    {
        try
        {
            sb.AppendLine("the player's weapon:");
            var rs = player?.weaponRenderers;
            if (rs != null)
                for (int i = 0; i < rs.Length; i++)
                {
                    var r = rs[i];
                    if (r == null) continue;
                    var ms = r.sharedMaterials;
                    string mats = "";
                    if (ms != null) for (int k = 0; k < ms.Length; k++) if (ms[k] != null) mats += $" '{ms[k].name}' ({(ms[k].shader != null ? ms[k].shader.name : "?")}, queue {ms[k].renderQueue})";
                    sb.AppendLine($"  '{r.name}' layer {r.gameObject.layer}, shown {r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy}:{mats}");
                }
            sb.AppendLine("cameras:");
            var cams = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Camera>());
            for (int i = 0; cams != null && i < cams.Length; i++)
            {
                var c = new Camera(cams[i].Pointer);
                if (c == null || !c.isActiveAndEnabled) continue;
                sb.AppendLine($"  '{c.name}' depth {c.depth}, culling mask 0x{c.cullingMask:X8}, clears {c.clearFlags}, near {c.nearClipPlane:0.###}, to a texture {c.targetTexture != null}");
            }
        }
        catch (Exception e) { sb.AppendLine($"  (not read: {e.Message})"); }
    }
}
