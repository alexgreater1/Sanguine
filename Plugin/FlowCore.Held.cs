using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Object = UnityEngine.Object;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (155) Which CARLs the player holds (the game's grab, its physics gun, a VR hand), and which were let go a moment ago. A playtester: pulling him
/// through a window, or knocking him against something, tore his arms and legs off (the game's own "caught short" tears, which we took over, for
/// a limb nothing had ever hit; and our own hard landings): held, he only gets hurt (FlowCore.Limbs.Ask.cs, FlowCore.Landing.cs).
/// Also: he "moves around on his own / lags behind when you grab and move him after he's dead": what of ours is on him is written to the log when a
/// dead one is picked up.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<IntPtr, float> heldAt = new();
    private readonly List<Rigidbody> heldNow = new();
    private readonly HashSet<IntPtr> heldWas = new();
    private int heldErrors, heldLogs, heldGrabsSL, heldSparedSL, looseEndsDroppedSL;

    private void UpdateHeld(float now)
    {
        if (heldErrors > 3) return;
        try
        {
            heldNow.Clear();
            var pl = player;
            if (pl == null || pl.WasCollected) return;
            void Add(Rigidbody rb) { if (rb != null && !rb.WasCollected) heldNow.Add(rb); }
            Add(pl.grabbed);
            var hands = pl.VrHands;
            for (int i = 0; hands != null && i < hands.Length; i++) Add(hands[i]?.Drag);
            if (heldNow.Count == 0) { heldWas.Clear(); return; }
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || !Holds(b)) continue;
                heldAt[b.Pointer] = now;
                if (!heldWas.Add(b.Pointer)) continue;
                heldGrabsSL++;
                if (Settings.DebugLog.Value && heldLogs < 24 && b.Dead) { heldLogs++; SayHeld(b); }
            }
            if (heldAt.Count > 200) heldAt.Clear();
        }
        catch (Exception e) { if (heldErrors++ == 0) Plugin.L.LogWarning($"Sanguine: who is held can't be told: {e.Message}"); }
    }

    private bool Holds(RagdollBody b)
    {
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            foreach (var h in heldNow) if (z.Body != null && z.Body.Pointer == h.Pointer) return true;
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++)
                foreach (var h in heldNow) if (q.Body != null && q.Body.Pointer == h.Pointer) return true;
        }
        return false;
    }

    /// <summary>In the player's grab now, or let go less than `ago` seconds ago.</summary>
    private bool HeldLately(IntPtr body, float now, float ago) => heldAt.TryGetValue(body, out float at) && now >= at && now - at <= ago;

    // a dead one picked up: how he hangs together, and every joint and collider on him that isn't the game's
    private void SayHeld(RagdollBody b)
    {
        ListLooseParts(b);
        float kg = 0f;
        int asleep = 0, off = 0;
        var mine = new HashSet<IntPtr>();
        foreach (var p in loose)
        {
            mine.Add(p.Rb.Pointer);
            if (p.Shape != null) mine.Add(p.Shape.Pointer);
            kg += p.Rb.mass;
            if (p.Rb.IsSleeping()) asleep++;
            if (!p.Rb.detectCollisions) off++;
        }
        string tied = "", more = "";
        int ties = 0, extra = 0;
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Joint>()))
        {
            if (o == null) continue;
            var j = new Joint(o.Pointer);
            var to = j.connectedBody;
            var own = LooseAt(j.transform);
            var other = LooseOf(to);
            if ((own == null) == (other == null)) continue;
            if (ties++ < 6) tied += $"{(tied.Length > 0 ? ", " : "")}'{j.name}' to '{(to != null ? to.name : "the world")}'";
        }
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Collider>()))
        {
            if (o == null) continue;
            var c = new Collider(o.Pointer);
            if (mine.Contains(c.Pointer)) continue;
            var rb = c.attachedRigidbody;
            if (rb == null || !mine.Contains(rb.Pointer)) continue;
            if (extra++ < 8) more += $"{(more.Length > 0 ? ", " : "")}'{c.name}' on '{rb.name}'{(c.enabled ? "" : " (off)")}";
        }
        Plugin.L.LogInfo($"Sanguine: dead body {b.Id} picked up: {loose.Count} parts, {kg:0.0} kg, asleep {asleep}, touching nothing {off}; tied to what isn't him {ties}{(tied.Length > 0 ? $" ({tied})" : "")}; other colliders on him {extra}{(more.Length > 0 ? $" ({more})" : "")}");
    }

    private string HeldStatus()
    {
        string s = $"CARLs picked up {heldGrabsSL} (tears and breaks spared as he was held or only bumped {heldSparedSL}), loose ends dropped where his head was {looseEndsDroppedSL}";
        heldGrabsSL = heldSparedSL = looseEndsDroppedSL = 0;
        return s;
    }

    // ---- his head gone farther: what still hung where it had been ----
    // (a playtester's picture: dark strips standing upright in the air over a destroyed head's stump. Shreds and strings hung on his head's own
    // bone, at places 5-10 cm above his jaw; shot off down to there, the bone stays and they stood where his brain had been)
    // at, n: the cut, in the bone's space; over: how far our own torn edge stands past it; breaks: .. or where that is broken off
    private void DropLooseEnds(Transform bone, Vector3 at, Vector3 n, float over, List<SkullHollow.Plane> breaks, Matrix4x4 bind, TornRim keep)
    {
        if (bone == null) return;
        var to = new Pose3(bind);
        bool Past(Vector3 p)
        {
            if (Dot(p - at, n) > over + 0.010f) return true;
            if (breaks != null) foreach (var q in breaks) if (Dot(p - to.Point(q.P), Unit(to.Way(q.N))) > 0.015f) return true;
            return false;
        }
        for (int i = tails.Count - 1; i >= 0; i--)
        {
            var t = tails[i];
            if (t.T == null || t.T.WasCollected || t.T.Pointer != bone.Pointer || (keep != null && t.Of == keep) || !Past(t.At)) continue;
            Drop(tails, i);
            looseEndsDroppedSL++;
        }
        for (int i = strands.Count - 1; i >= 0; i--)
        {
            var s = strands[i];
            if (s.A == null || s.B == null || s.A.WasCollected || s.B.WasCollected) continue;
            bool a = s.A.Pointer == bone.Pointer && Past(s.La), b = s.B.Pointer == bone.Pointer && Past(s.Lb);
            if (!a && !b) continue;
            // (it goes on hanging, from the cut)
            Vector3 Down(Vector3 p) { var d = p - at; d = d - n * Dot(d, n); float l = d.magnitude; if (l > 0.035f) d = d * (0.035f / l); return at + d + n * 0.004f; }
            if (a) s.La = Down(s.La);
            if (b) s.Lb = Down(s.Lb);
            s.Laid = false;
            looseEndsDroppedSL++;
        }
    }
}
