using System;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (187) Owner: "Moving around in deep snow on the map makes the player models chest clip into your head". The player goes down in the snow to the hard ground
/// under it, his body (what CARL Player Models dresses) finds its floor by rays, which meet the snow's surface: it stands up to 30 cm higher than his eyes think.
/// How his chest lies to his eyes on firm ground is remembered; in the snow the model worn is set back to that, for his own eyes only, right before they draw.
/// </summary>
internal sealed partial class FlowCore
{
    private float dsBaseY, dsBaseF, dsUp, dsAhead, dsIn, dsRootAt, dsMostSL; private bool dsHas;
    private Transform dsRoot; private Vector3 dsSet; private int dsErrors, dsLogs, dsShiftedSL;

    internal static void DeepPreCull(Camera cam)
    {
        var s = self;
        if (s == null || !dpOn || cam == null || s.player == null || s.dsErrors > 3) return;
        try { s.SetModelBack(cam); }
        catch (Exception e) { if (++s.dsErrors == 4) Plugin.L.LogWarning($"Sanguine: the worn model in deep snow: {e.Message}"); }
    }

    private void SetModelBack(Camera cam)
    {
        if (player.WasCollected || !player.FirstPerson) return;
        var eye = player.View;
        if (eye == null || eye.Pointer != cam.Pointer) return;
        var mine = player.mine;
        var chest = mine != null && !mine.WasCollected ? mine.Chest?.Body : null;
        if (chest == null) return;
        Vector3 e = eye.transform.position, f = eye.transform.forward, v = (Vector3)chest.transform.position - e;
        f.y = 0f;
        if (f.sqrMagnitude < 0.01f || !IsFiniteV(v) || v.magnitude > 1.5f) return;
        f = Unit(f);
        float dt = Math.Clamp(Time.deltaTime, 0f, 0.1f), ahead = Dot(v, f);
        bool low = player.Crouching924;
        if (dsIn < 0.06f)
        {
            // (on firm ground: how it ought to be)
            if (!low && v.y < -0.05f)
            {
                float k = dsHas ? 1f - MathF.Exp(-dt * 1.5f) : 1f;
                dsBaseY += (v.y - dsBaseY) * k; dsBaseF += (ahead - dsBaseF) * k;
                dsHas = true;
            }
            dsUp *= MathF.Exp(-dt * 8f); dsAhead *= MathF.Exp(-dt * 8f);
        }
        else if (dsHas && !low)
        {
            float up = Math.Clamp(v.y - dsBaseY - 0.015f, 0f, 0.45f), fw = Math.Clamp(ahead - dsBaseF - 0.05f, 0f, 0.35f), k = 1f - MathF.Exp(-dt * 14f);
            dsUp += (up - dsUp) * k; dsAhead += (fw - dsAhead) * k;
            dsMostSL = Math.Max(dsMostSL, up);
        }
        if (dsUp < 0.004f && dsAhead < 0.004f) return;
        if (dsRoot == null || dsRoot.WasCollected)
        {
            if (Time.unscaledTime < dsRootAt) return;
            dsRootAt = Time.unscaledTime + 2f;
            var go = GameObject.Find("CARL player model");
            dsRoot = go != null ? go.transform : null;
            if (dsRoot == null) return;
        }
        Vector3 at = dsRoot.position;
        if ((at - dsSet).sqrMagnitude < 1e-8f) return;       // (not posed again since: it is there already)
        dsSet = at - Vector3.up * dsUp - f * dsAhead;
        dsRoot.position = dsSet;
        dsShiftedSL++;
        if (Settings.DebugLog.Value && dsUp > 0.05f && dsLogs < 4) { dsLogs++; Plugin.L.LogInfo($"Sanguine: {dsIn * 100f:0} cm deep in the snow the player's body stands {dsUp * 100f:0} cm too high for his eyes ({dsAhead * 100f:0} cm too far ahead): the model he wears set back by that"); }
    }

    private string ModelInSnowStatus() { string s = $"the worn model set back in it {dsShiftedSL}x (at most {dsMostSL * 100f:0} cm)"; dsShiftedSL = 0; dsMostSL = 0f; return s; }
}
