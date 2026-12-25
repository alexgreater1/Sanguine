using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// (108) He goes pale as he bleeds out: CARL Blood Colors sets `_Color` in the block of his skin renderer's first material.
/// Once he is cut (a head or limb of ours), the game draws the parts it cut with another renderer ('Cut surface', its cut mesh,
/// material CarlGore/SkinDeform), and that one never went pale. Our gore takes the pale colour (SkinColor), so it stood out against
/// the skin right beside it: owner, "the skin tone of the gore doesn't fully match the original Carl's skintone ... because of my
/// other mod, which makes him get paler as he loses blood". The same colour is put on the cut mesh's skin, so all of him matches.
/// Only read from Blood Colors, never written to it.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class PaleCut
    {
        public SkinnedMeshRenderer R;
        public readonly List<int> Slots = new();
        public Color Tint;
        public bool On, Own;                                 // Own: the game keeps a block of its own on those slots: left alone
        public float Seen;
    }
    private readonly Dictionary<IntPtr, PaleCut> paleCuts = new();
    private readonly HashSet<IntPtr> paleSeen = new();
    private MaterialPropertyBlock paleRead, paleWrite;
    private float pallorAt;
    private bool pallorBroken;
    private int pallorErrors, pallorSetSinceLog, pallorClearedSinceLog, pallorOwnSinceLog, pallorBodiesMost;

    private void UpdatePallor(float now)
    {
        if (pallorBroken || (now < pallorAt && now > pallorAt - 1f)) return;
        pallorAt = now + 0.2f;
        try
        {
            paleSeen.Clear();
            int id = Id("_Color"), bodiesNow = 0;
            foreach (var r in rims)
            {
                var b = r.Of;
                if (b == null || r.Body == IntPtr.Zero || !paleSeen.Add(r.Body)) continue;
                if (b.WasCollected || b.Pointer != r.Body) continue;
                var cb = HumanoidCut.Of(b);
                var cut = cb != null ? cb.CutSmr : null;
                var skin = b.Skin;
                if (cut == null || skin == null || cut.Pointer == skin.Pointer) continue;
                if (!paleCuts.TryGetValue(r.Body, out var pc) || pc.R == null || pc.R.WasCollected || pc.R.Pointer != cut.Pointer)
                {
                    if (pc != null) Unpale(pc);
                    pc = new PaleCut { R = cut };
                    var mats = cut.sharedMaterials;
                    int n = mats != null ? mats.Length : 0;
                    for (int s = 0; s < n; s++)
                    {
                        var sh = mats[s] != null ? mats[s].shader : null;
                        string name = sh != null ? sh.name : "";
                        if (name.IndexOf("SkinDeform", StringComparison.OrdinalIgnoreCase) < 0 || name.IndexOf("Blood", StringComparison.OrdinalIgnoreCase) >= 0
                            || name.IndexOf("Inside", StringComparison.OrdinalIgnoreCase) >= 0 || !mats[s].HasProperty(id)) continue;
                        var q = paleRead ??= new MaterialPropertyBlock();
                        cut.GetPropertyBlock(q, s);
                        if (!q.isEmpty) { pc.Own = true; pallorOwnSinceLog++; break; }
                        pc.Slots.Add(s);
                    }
                    paleCuts[r.Body] = pc;
                }
                pc.Seen = now;
                if (pc.Own || pc.Slots.Count == 0) continue;
                bodiesNow++;
                // what Blood Colors has on his skin now (nothing: he isn't pale, or it is off)
                var read = paleRead ??= new MaterialPropertyBlock();
                skin.GetPropertyBlock(read, 0);
                bool pale = !read.isEmpty && read.HasColor(id);
                if (!pale) { if (pc.On) { Unpale(pc); pallorClearedSinceLog++; } continue; }
                var tint = read.GetColor(id);
                // (the renderer's own block, the game's (its blood on him etc.), copied in each time: a slot's block replaces it)
                var w = paleWrite ??= new MaterialPropertyBlock();
                foreach (int s in pc.Slots)
                {
                    cut.GetPropertyBlock(w);
                    w.SetColor(id, tint);
                    cut.SetPropertyBlock(w, s);
                }
                if (!pc.On || MathF.Abs(tint.r - pc.Tint.r) + MathF.Abs(tint.g - pc.Tint.g) + MathF.Abs(tint.b - pc.Tint.b) > 0.004f)
                {
                    if (!pc.On && Settings.DebugLog.Value && pallorLogs++ < 8) Plugin.L.LogInfo($"Sanguine: body {b.Id} is pale ({tint.r:0.00} {tint.g:0.00} {tint.b:0.00}, CARL Blood Colors): the game's cut mesh '{cut.name}' made as pale (its skin on {pc.Slots.Count} part(s))");
                    pallorSetSinceLog++;
                }
                pc.On = true;
                pc.Tint = tint;
            }
            pallorBodiesMost = Math.Max(pallorBodiesMost, bodiesNow);
            // (bodies gone, or no gore of ours on them any more: their cut mesh as it was)
            if (paleCuts.Count > paleSeen.Count)
            {
                var gone = new List<IntPtr>();
                foreach (var kv in paleCuts) if (!paleSeen.Contains(kv.Key) && now - kv.Value.Seen > 1f) gone.Add(kv.Key);
                foreach (var k in gone) { Unpale(paleCuts[k]); paleCuts.Remove(k); }
            }
        }
        catch (Exception e)
        {
            if (++pallorErrors < 3) Plugin.L.LogWarning($"Sanguine: his cut skin as pale as the rest of him: {(pallorErrors == 1 ? e.ToString() : e.Message)}");
            else { pallorBroken = true; Plugin.L.LogWarning("Sanguine: the game's cut skin keeps its own colour (making it pale failed)"); }
        }
    }
    private int pallorLogs;

    private void Unpale(PaleCut pc)
    {
        if (!pc.On) return;
        pc.On = false;
        try { if (pc.R != null && !pc.R.WasCollected) foreach (int s in pc.Slots) pc.R.SetPropertyBlock(null, s); } catch { }
    }

    private string PallorStatus()
    {
        string s = $"his cut skin made as pale as he is (CARL Blood Colors) {pallorSetSinceLog}x on at most {pallorBodiesMost} bodies (given back {pallorClearedSinceLog}x, left alone: the game's own block there {pallorOwnSinceLog}{(pallorBroken ? ", BROKEN" : "")})";
        pallorSetSinceLog = pallorClearedSinceLog = pallorOwnSinceLog = pallorBodiesMost = 0;
        return s;
    }
}
