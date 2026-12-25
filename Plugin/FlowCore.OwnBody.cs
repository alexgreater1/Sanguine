using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (149) Owner: "occasionally on Night Shift, the players model will bug and start glitching out". Nothing of ours was found to move the player's own
/// body, so with DebugLog it is watched: which of its parts comes out of its joint or flies about, where, and what it is stuck in.
/// (150) The owner's log named it: a forearm 276 cm out of its joint at the scaffold's boards, a foot 84 cm at the concrete's form: a hand or a foot gets caught
/// on the level while he walks on. So a part more than 12 cm out of its joint (and all that hangs on it) touches nothing until it is back in it.
/// </summary>
internal sealed partial class FlowCore
{
    private float ownLookAt, ownSaidAt = -99f, ownSince = -1f;
    private int ownSaid, ownOffSL;
    private float ownGapMost, ownFastMost;
    private Il2CppReferenceArray<Collider> ownBuf;

    private void WatchOwnBody(float now)
    {
        if (now < ownLookAt) return;
        ownLookAt = now + 0.1f;
        try
        {
            var b = player != null && !player.WasCollected ? player.mine : null;
            if (b == null || b.WasCollected) { ownSince = -1f; if (ownFree.Count > 0) LetOwnTouch(); return; }
            var parts = b.Parts;
            var pb = b.Pelvis;
            if (parts == null || pb == null) return;
            Vector3 pc = pb.worldCenterOfMass, pv = pb.linearVelocity;
            string worst = null;
            Rigidbody worstRb = null;
            float score = 0f;
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null || rb.WasCollected || rb.isKinematic) continue;
                float gap = 0f, fast = ((Vector3)rb.linearVelocity - pv).magnitude;
                var j = z.Joint;
                if (j != null && !j.WasCollected)
                {
                    var to = j.connectedBody;
                    if (to != null) gap = ((Vector3)j.transform.TransformPoint(j.anchor) - (Vector3)to.transform.TransformPoint(j.connectedAnchor)).magnitude;
                }
                ownGapMost = Math.Max(ownGapMost, gap);
                FreeOwnPart(rb, j, gap);
                ownFastMost = Math.Max(ownFastMost, fast);
                float s = Math.Max(gap / 0.05f, fast / 14f);
                if (s <= Math.Max(1f, score)) continue;
                score = s; worstRb = rb;
                worst = $"{z.name}: {gap * 100f:0} cm out of its joint, {fast:0.0} m/s against his pelvis, {((Vector3)rb.worldCenterOfMass - pc).magnitude:0.00} m from it";
            }
            GiveBackOwnParts(now);
            if (worstRb == null || !Settings.DebugLog.Value) { ownSince = -1f; return; }
            ownOffSL++;
            if (ownSince < 0f) { ownSince = now; return; }
            if (now - ownSince < 0.4f || now - ownSaidAt < 4f || ownSaid >= 40) return;
            ownSaidAt = now;
            ownSaid++;
            Vector3 at = worstRb.worldCenterOfMass;
            ownBuf ??= new Il2CppReferenceArray<Collider>(24);
            int n = Physics.OverlapSphereNonAlloc(at, 0.25f, ownBuf, ~0, QueryTriggerInteraction.Collide);
            var names = new List<string>();
            for (int i = 0; i < n && i < 24 && names.Count < 8; i++)
            {
                var c = ownBuf[i];
                if (c == null || c.transform.IsChildOf(b.transform)) continue;
                names.Add($"'{c.name}' (layer {c.gameObject.layer}{(c.isTrigger ? ", trigger" : "")})");
            }
            Plugin.L.LogInfo($"Sanguine: the player's own body is out of shape for {now - ownSince:0.0} s: {worst}; at {at.x:0.00} {at.y:0.00} {at.z:0.00}, in or beside it: {(names.Count > 0 ? string.Join(", ", names) : "nothing")}");
        }
        catch (Exception e) { if (ownSaid++ < 3) Plugin.L.LogWarning($"Sanguine: watching the player's own body: {e.Message}"); }
    }

    private readonly Dictionary<IntPtr, (Rigidbody Rb, float Gap)> ownFree = new();   // touching nothing for now
    private float ownCloseSince = -1f;
    private int ownFreedSL;
    private void FreeOwnPart(Rigidbody rb, Joint j, float gap)
    {
        IntPtr p = rb.Pointer;
        bool out1 = ownFree.ContainsKey(p);
        var to = j != null && !j.WasCollected ? j.connectedBody : null;
        // (what hangs on a part that is out goes with it: a caught hand pulls the forearm out too)
        if (!out1 && !(gap > 0.12f && gap < 100f) && !(to != null && ownFree.ContainsKey(to.Pointer))) return;
        ownFree[p] = (rb, gap);
        if (out1) return;
        ownFreedSL++;
        rb.detectCollisions = false;
    }
    private void GiveBackOwnParts(float now)
    {
        if (ownFree.Count == 0) { ownCloseSince = -1f; return; }
        float most = 0f;
        foreach (var q in ownFree.Values) most = Math.Max(most, q.Gap);
        if (most > 0.03f) { ownCloseSince = -1f; return; }
        if (ownCloseSince < 0f || now < ownCloseSince) { ownCloseSince = now; return; }
        if (now - ownCloseSince < 0.3f) return;
        LetOwnTouch();
    }
    private void LetOwnTouch()
    {
        foreach (var q in ownFree.Values) try { if (q.Rb != null && !q.Rb.WasCollected) q.Rb.detectCollisions = true; } catch { }
        ownFree.Clear();
        ownCloseSince = -1f;
    }

    private string OwnBodyStatus()
    {
        string s = $"; the player's own body out of shape {ownOffSL} looks (joints at most {ownGapMost * 100f:0.0} cm apart, fastest part {ownFastMost:0.0} m/s; parts of it caught on something let through it {ownFreedSL})";
        ownOffSL = ownFreedSL = 0; ownGapMost = ownFastMost = 0f;
        return s;
    }
}