using System.Collections.Generic;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// For other mods (found by reflection, no reference needed): CARL Liquids' poison makes a body vomit blood
/// through Sanguine's own heaves (FlowCore.Mouth.cs). Vomit(body id, strength 0..1, seconds) keeps him heaving
/// as a stomach wound of that strength would, until the time runs out (call again to keep it going).
/// The "Vomiting blood" setting still applies.
/// (169) The others (FlowCore.Others.cs) make our own gore where another mod hurts him: each returns true if it shows, and then that mod
/// leaves the game's own wound out (its bones, bleeding and death stay its own). `why` is for the log. All on the main thread.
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

    /// 2: everything below.
    public static int Version => 2;

    /// A blunt blow of so many joules (a sledgehammer: 180-350): dented, caved in, given way.
    public static bool Blow(RagdollBody b, HitZone z, Vector3 at, Vector3 into, float joules, string why) => FlowCore.Other("blow", f => f.OtherBlow(b, z, at, into, joules, why));
    /// His head crushed flat, `from` that side.
    public static bool Flat(RagdollBody b, Vector3 from, string why) => FlowCore.Other("head crushed flat", f => f.OtherFlat(b, from, why));
    /// His jaw torn loose, that way.
    public static bool Jaw(RagdollBody b, Vector3 at, Vector3 way, string why) => FlowCore.Other("jaw torn loose", f => f.OtherJaw(b, at, way, why));
    /// Something thin through his skin (size: a pistol's round 0.4, a rifle's 1).
    public static bool Hole(RagdollBody b, HitZone z, Vector3 at, Vector3 into, float size, string why) => FlowCore.Other("puncture", f => f.OtherHole(b, z, at, into, size, why));
    /// Torn open, wider each time (size: a shotgun close by 6).
    public static bool Tear(RagdollBody b, HitZone z, Vector3 at, Vector3 into, float size, string why) => FlowCore.Other("tear", f => f.OtherTear(b, z, at, into, size, why));
    /// A cut, so long and deep (m).
    public static bool Cut(RagdollBody b, HitZone z, Vector3 at, Vector3 into, Vector3 along, float length, float deep, string why) => FlowCore.Other("cut", f => f.OtherCut(b, z, at, into, along, length, deep, why));
    /// Eaten away: the same hole, as wide (radius) and deep (m) as it is by now.
    public static bool Eaten(RagdollBody b, HitZone z, Vector3 at, Vector3 into, float wide, float deep, string why) => FlowCore.Other("acid", f => f.OtherEaten(b, z, at, into, wide, deep, why));
    /// Skin taken off in lanes: called along each, `half` as wide as it is.
    public static bool Flay(RagdollBody b, HitZone z, Vector3 at, Vector3 into, Vector3 down, int lane, float half, string why) => FlowCore.Other("skin off", f => f.OtherFlay(b, z, at, into, down, lane, half, why));
    /// A machine's blade (the game's CutEdge) is in him now: its cuts get walls and ends of ours. Called while it is.
    public static void Blade(RagdollBody b) => FlowCore.Other("blade", f => f.OtherBlade(b));
    /// Between these two, what is taken apart with SeverBody.Separate comes off with torn ends of ours. plain: melted or shattered, no strings.
    public static void Tearing(string by, bool plain) { FlowCore.StrengthDepth++; FlowCore.TearBy = by; FlowCore.TearPlain = plain; }
    public static void TearingDone() { if (FlowCore.StrengthDepth > 0) FlowCore.StrengthDepth--; FlowCore.TearBy = null; FlowCore.TearPlain = false; }
    /// An arm or a leg off right there, with torn ends of ours.
    public static bool Off(RagdollBody b, HitZone z, Vector3 at, string why) => FlowCore.Other("limb off", f => f.OtherOff(b, z, at, why));
    /// Through at the waist: both halves with torn ends of ours.
    public static bool InTwo(RagdollBody b, string why)
    {
        FlowCore.TearPlain = true;
        try { return FlowCore.Other("in two", f => f.OtherInTwo(b, why)); }
        finally { FlowCore.TearPlain = false; }
    }
    /// These parts are gone (burst, shattered): put away with their skin.
    public static bool Gone(RagdollBody b, List<HitZone> parts, string why) => FlowCore.Other("parts burst", f => f.OtherGone(b, parts, why));

    /// The vomit strength asked for this body now (0 = none).
    internal static float Forced(int bodyId)
    {
        if (!asked.TryGetValue(bodyId, out var a)) return 0f;
        if (Time.time < a.Until) return a.Strength;
        asked.Remove(bodyId);
        return 0f;
    }
}