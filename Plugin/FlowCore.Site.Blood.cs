using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (149) Blood on the crane's blocks (owner: "the blocks cant get blood on them"). The decals laid on them before never showed; now it is in their own
/// surface: the map's shader (SanguineMaps MapLit.shader) draws up to 8 ragged round patches in a block's own space, set for each block by a property
/// block. Whatever lands on one adds a patch, or makes the one there bigger.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class BlockBlood { public MeshRenderer Mr; public readonly List<Vector4> S = new(); public bool Dirty; }
    private readonly Dictionary<IntPtr, BlockBlood> blockBlood = new();      // by the block's Transform
    private MaterialPropertyBlock splatBlock;
    private readonly int[] splatIds = new int[8];
    private int blockSplatsSL, blockRenderers;

    // the renderers of a set of blocks just made (no GetComponent here: looked for among all of them, once a set)
    private void FindBlockRenderers(List<SiteBlock> set)
    {
        var want = new Dictionary<IntPtr, IntPtr>();
        foreach (var q in set) if (q.Go != null && !q.Go.WasCollected) want[q.Go.Pointer] = q.Go.transform.Pointer;
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length && want.Count > 0; i++)
            {
                if (all[i] == null) continue;
                var mr = new MeshRenderer(all[i].Pointer);
                if (!want.Remove(mr.gameObject.Pointer, out var t)) continue;
                blockBlood[t] = new BlockBlood { Mr = mr };
                blockRenderers++;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: blood on the crane's blocks: {e.Message}"); }
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the crane's blocks can take blood: {set.Count - want.Count} of {set.Count}");
    }

    // a patch of blood on that thing at p (world), r in m. false: not one that can take it
    private bool SplatOn(Transform t, Vector3 p, float r, float most = 0.15f)
    {
        if (t == null) return false;
        if (TakesMarks(t) && MarksOn(t, p, r)) return true;           // (166) the hospital's machines: drops in our own blood's look
        if (!blockBlood.TryGetValue(t.Pointer, out var b)) return false;
        Vector3 l = t.InverseTransformPoint(p);
        if (!IsFiniteV(l) || l.magnitude > 3f) return false;
        int near = -1;
        float nd = float.MaxValue;
        for (int i = 0; i < b.S.Count; i++)
        {
            var s = b.S[i];
            float d = (new Vector3(s.x, s.y, s.z) - l).magnitude - 0.35f * s.w;
            if (d < nd) { nd = d; near = i; }
        }
        if (near >= 0 && (b.S.Count >= 8 || nd < 0.35f * Math.Max(r, b.S[near].w)))
        {
            // more on what is there: it spreads, a little towards where this landed
            var s = b.S[near];
            float w = Math.Min(Math.Max(most, s.w), MathF.Sqrt(s.w * s.w + 0.7f * r * r)), k = Math.Min(0.5f, r / Math.Max(s.w + r, 0.01f));
            b.S[near] = new Vector4(s.x + (l.x - s.x) * k, s.y + (l.y - s.y) * k, s.z + (l.z - s.z) * k, w);
        }
        else b.S.Add(new Vector4(l.x, l.y, l.z, r));
        b.Dirty = true;
        blockSplatsSL++;
        return true;
    }

    private void ShowBlockBlood()
    {
        if (blockBlood.Count == 0) return;
        foreach (var b in blockBlood.Values)
        {
            if (!b.Dirty) continue;
            b.Dirty = false;
            if (b.Mr == null || b.Mr.WasCollected) continue;
            splatBlock ??= new MaterialPropertyBlock();
            if (splatIds[0] == 0) for (int i = 0; i < 8; i++) splatIds[i] = Shader.PropertyToID("_Splat" + i);
            splatBlock.Clear();
            splatBlock.SetFloat(Id("_SplatN"), b.S.Count);
            splatBlock.SetFloat(Id("_SplatAt"), Time.timeSinceLevelLoad);
            for (int i = 0; i < b.S.Count && i < 8; i++) splatBlock.SetVector(splatIds[i], b.S[i]);
            b.Mr.SetPropertyBlock(splatBlock);
        }
    }

    // the heap is taken away for the next load: its blocks are clean again
    private void CleanBlocks(List<SiteBlock> set)
    {
        foreach (var q in set)
        {
            if (q.Go == null || q.Go.WasCollected || !blockBlood.TryGetValue(q.Go.transform.Pointer, out var b) || b.S.Count == 0) continue;
            b.S.Clear();
            b.Dirty = true;
        }
    }

    // blood of whoever lay under it on the blocks that came down on him: on the side of each that lay towards him
    private int BloodyBlocks(List<SiteBlock> set, float ground)
    {
        int n = 0;
        foreach (var q in set)
        {
            if (q.Go == null || q.Go.WasCollected) continue;
            var t = q.Go.transform;
            Vector3 p = t.position;
            if (p.y > ground + 1.0f) continue;
            var half = q.Pallet ? new Vector3(0.58f, 0.15f, 0.48f) : new Vector3(0.195f, 0.09f, 0.095f);
            foreach (var u in crUnder)
            {
                if (u.Rb == null || u.Rb.WasCollected) continue;
                Vector3 c = u.Rb.worldCenterOfMass;
                float side = MathF.Sqrt((p.x - c.x) * (p.x - c.x) + (p.z - c.z) * (p.z - c.z));
                if (side > (q.Pallet ? 0.8f : 0.5f) || Rand() < (p.y > ground + 0.45f ? 0.75f : 0.25f)) continue;
                bool close = side < 0.3f;
                for (int i = 0; i < (q.Pallet ? 2 : close ? 2 : 1); i++)
                {
                    Vector3 l = t.InverseTransformPoint(c);
                    l += RandomDir() * 0.09f;
                    l = new Vector3(Math.Clamp(l.x, -half.x, half.x), Math.Clamp(l.y, -half.y, half.y), Math.Clamp(l.z, -half.z, half.z));
                    if (SplatOn(t, t.TransformPoint(l), close ? 0.05f + 0.07f * Rand() : 0.02f + 0.045f * Rand())) n++;
                }
            }
        }
        return n;
    }
}