using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (174) Blunt blows (owner: "Bruises that build up", "Skin splitting open", "Bones breaking through"). Every blow leaves a bruise where it landed, coming up over a few
/// seconds; more on one place make it darker and wider. Drawn by the material that draws blood settling and rope marks (FlowCore.Livor.cs, CarlFlowLivor.shader _Bru0-7):
/// it multiplies what the game drew of his skin, so nothing lies over him. Hard blows on one part split the skin there (a ragged gash of ours), and a limb beaten on bursts
/// open with its bone broken out through it (as in a press, PressBursts).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class BruiseMark { public Transform T; public Vector3 C; public float R, K, Shown, At; }
    private const int BruisesMost = 8;
    private static readonly string[] BruC = { "_Bru0", "_Bru1", "_Bru2", "_Bru3", "_Bru4", "_Bru5", "_Bru6", "_Bru7" };
    private int bruisesSL, bluntSplitsSL, bluntBonesSL, bluntLogs;
    private readonly Dictionary<(int, int), float> splitWorn = new(), limbWorn = new();
    private readonly Dictionary<(int, int), PressPart> bluntParts = new();

    private void Bruise(RagdollBody b, HitZone z, Vector3 at, float j, float wide, float now)
    {
        if (livorBroken || livorShader == null || CrushK <= 0f || z?.Body == null || !IsFiniteV(at) || j < 8f) return;
        if (!livors.TryGetValue(b.Pointer, out var l))
        {
            if (livors.Count >= LivorsMost) return;
            livors[b.Pointer] = l = new Livor { B = b, Ptr = b.Pointer, Id = b.Id, Seed = (b.Id * 0.6180339f) % 1f, SeenAt = now };
        }
        var t = z.Body.transform;
        float hard = Math.Clamp(j / 220f, 0.05f, 1.2f);
        BruiseMark m = null; float best = 0.055f;
        foreach (var q in l.Bruises)
        {
            if (q.T == null || q.T.WasCollected || q.T.Pointer != t.Pointer) continue;
            float d = ((Vector3)q.T.TransformPoint(q.C) - at).magnitude;
            if (d < best) { best = d; m = q; }
        }
        if (m == null)
        {
            if (l.Bruises.Count >= BruisesMost)
            {
                int least = 0;
                for (int i = 1; i < l.Bruises.Count; i++) if (l.Bruises[i].K < l.Bruises[least].K) least = i;
                l.Bruises.RemoveAt(least);
            }
            l.Bruises.Add(m = new BruiseMark { T = t, C = t.InverseTransformPoint(at), R = Math.Clamp(0.026f + 0.5f * Math.Clamp(wide, 0f, 0.06f) + 0.014f * hard, 0.028f, 0.065f), At = now });
        }
        m.K = Math.Min(1f, m.K + (0.22f + 0.38f * hard) * (0.6f + 0.4f * Math.Min(CrushK, 1.5f)));
        m.R = Math.Min(0.095f, m.R + 0.006f);
        bruisesSL++;
    }

    private void PoseBruises(Livor l, float dt)
    {
        if (l.Mat == null || (l.Bruises.Count == 0 && !l.BruisesSet)) return;
        l.BruisesSet = l.Bruises.Count > 0;
        Vector4 ka = default, kb = default;
        for (int i = 0; i < BruisesMost; i++)
        {
            float k = 0f;
            if (i < l.Bruises.Count && l.Bruises[i].T != null && !l.Bruises[i].T.WasCollected)
            {
                var m = l.Bruises[i];
                m.Shown += (m.K - m.Shown) * (1f - MathF.Exp(-dt / 2.5f));       // (it comes up over a few seconds)
                k = m.Shown;
                Vector3 c = m.T.TransformPoint(m.C);
                l.Mat.SetVector(Id(BruC[i]), new UnityEngine.Vector4(c.x, c.y, c.z, m.R));
            }
            if (i < 4) ka[i] = k; else kb[i - 4] = k;
        }
        l.Mat.SetVector(Id("_BruKA"), ka);
        l.Mat.SetVector(Id("_BruKB"), kb);
    }

    // hard blows on one part: the skin splits over the bone; a limb beaten on breaks right open
    private void BluntOpens(RagdollBody b, int id, HitZone z, BodyBlow q, Vector3 outward, float hard, bool limb, float flat, float now)
    {
        var key = (id, z.Index);
        if (splitWorn.Count > 300) { splitWorn.Clear(); limbWorn.Clear(); bluntParts.Clear(); }
        splitWorn.TryGetValue(key, out float worn);
        worn += hard * (limb ? 1.15f : 0.8f) * (0.5f + 0.5f * CrushK);
        if (worn >= 0.85f)
        {
            var along = Unit(Cross(outward, RandomDir()));
            float len = (0.028f + 0.030f * Rand()) * (0.8f + 0.4f * hard);
            if (SiteGash(b, z, q.At, outward * -1f, along, len, 0.006f + 0.008f * hard, "a blunt blow", now))
            {
                bluntSplitsSL++;
                HeadBlood((Vector3)q.At + outward * 0.01f, outward, 0.8f, 12, now);
                if (Settings.DebugLog.Value && bluntLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}: his skin SPLIT OPEN by a blunt blow ({q.J:0} J)");
            }
            worn = 0.25f;
        }
        splitWorn[key] = worn;
        if (!limb) return;
        limbWorn.TryGetValue(key, out float lw);
        limbWorn[key] = lw += hard * (0.5f + 0.5f * CrushK);
        if (lw < 2.3f || hard < 0.35f || flat < 0.30f) return;
        limbWorn[key] = 1.2f;
        if (!bluntParts.TryGetValue(key, out var pp)) bluntParts[key] = pp = new PressPart();
        PressBursts(b, id, z, pp, 0.55f, q.At, outward, now, "a blunt blow", false);
        bluntBonesSL++;
        if (Settings.DebugLog.Value && bluntLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}: beaten OPEN, its bone broken out through it ({q.J:0} J, flattened {flat * 100f:0}%)");
    }
}