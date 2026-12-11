using System.Collections.Generic;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// For other mods (found by reflection, no reference needed): CARL Liquids' poison makes a body vomit blood
/// through Sanguine's own heaves (FlowCore.Mouth.cs). Vomit(body id, strength 0..1, seconds) keeps him heaving
/// as a stomach wound of that strength would, until the time runs out (call again to keep it going).
/// The "Vomiting blood" setting still applies.
/// </summary>
public static class SanguineApi
{
    private static readonly Dictionary<int, (float Strength, float Until)> asked = new();

    public static void Vomit(int bodyId, float strength, float seconds)
    {
        if (strength <= 0f || seconds <= 0f) return;
        float until = Time.time + seconds;
        if (asked.TryGetValue(bodyId, out var was) && was.Until > Time.time) strength = Mathf.Max(strength, was.Strength * 0.5f);
        asked[bodyId] = (Mathf.Clamp01(strength), until);
    }

    /// The vomit strength asked for this body now (0 = none).
    internal static float Forced(int bodyId)
    {
        if (!asked.TryGetValue(bodyId, out var a)) return 0f;
        if (Time.time < a.Until) return a.Strength;
        asked.Remove(bodyId);
        return 0f;
    }
}