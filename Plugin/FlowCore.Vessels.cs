using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

// (124) Big arteries bleed harder than small ones (owner: every artery bled out at the same rate; the neck's and the aorta's
// should come faster, in bigger drops, the lesser ones slower and smaller). The game's spurts (BloodDroplets.Emit, Kind Spurt)
// carry the body (source) and the part (zone index) they come from, not the vessel; the part says which vessel it is:
// neck / chest / belly = carotid, jugular, subclavian, aorta, iliac; head = scalp and the neck's vessels where the game books
// them on the head; thigh = femoral; upper arm = brachial; forearm, shin = radial, ulnar, popliteal; hands and feet less still.
// Each spurt drop is scaled there (diameter, volume = diameter cubed, speed), and the rate by leaving some drops out (small
// vessels) or emitting a second one beside it (big ones). Only what is seen: the game's own blood loss (when he dies) is its own.
internal sealed partial class FlowCore
{
    private readonly Dictionary<int, sbyte> vesselOf = new();     // (body id, part) -> class: 0 big, 1 femoral, 2 brachial, 3 small, 4 hand / foot, -1 unknown
    private static int spurtsBig, spurtsSmall, spurtsLeftOut, spurtsAdded, spurtsUnknown;

    private sbyte VesselClass(int source, int part)
    {
        if (part < 0) return -1;
        int key = (source << 8) ^ (part & 0xFF);
        if (vesselOf.TryGetValue(key, out var c)) return c;
        c = -1;
        try
        {
            if (bodyById.TryGetValue(source, out var b) && b != null && !b.WasCollected)
            {
                var parts = b.Parts;
                var items = parts?._items;
                int n = items == null ? 0 : Math.Min(parts.Count, items.Length);
                HitZone z = null;
                for (int i = 0; i < n && z == null; i++) { var q = items[i]; if (q != null && q.Index == part) z = q; }
                if (z == null && part < n) z = items[part];
                if (z != null)
                {
                    var r = z.Region;
                    c = r == BodyRegion.Chest || r == BodyRegion.Pelvis || r == BodyRegion.Head ? (sbyte)0
                      : r == BodyRegion.Thigh ? (sbyte)1
                      : r == BodyRegion.UpperArm ? (sbyte)2
                      : r == BodyRegion.Forearm || r == BodyRegion.Shin ? (sbyte)3
                      : (sbyte)4;
                }
            }
        }
        catch { c = -1; }
        if (vesselOf.Count > 512) vesselOf.Clear();
        vesselOf[key] = c;
        return c;
    }

    //                                        big   femoral brachial small  hand/foot
    private static readonly float[] VesselD = { 1.22f, 1.09f, 1.0f, 0.82f, 0.72f };   // drop diameter
    private static readonly float[] VesselS = { 1.15f, 1.05f, 1.0f, 0.86f, 0.8f };    // how fast it comes out
    private static readonly float[] VesselR = { 1.35f, 1.12f, 1.0f, 0.72f, 0.58f };   // how many drops

    /// For one of the game's spurt drops: how much bigger / faster, and whether to leave it out (false) or add one more (more).
    internal static bool ScaleSpurt(int source, int part, ref float diameter, ref float volume, ref UnityEngine.Vector3 velocity, out bool more)
    {
        more = false;
        var core = self;
        float k = Math.Clamp(Settings.Blood(Settings.ArteryStrength), 0f, 2f);
        if (core == null || k <= 0f) return true;
        int c = core.VesselClass(source, part);
        if (c < 0) { spurtsUnknown++; return true; }
        float d = 1f + (VesselD[c] - 1f) * k, s = 1f + (VesselS[c] - 1f) * k, rate = Math.Max(0.15f, 1f + (VesselR[c] - 1f) * k);
        if (rate < 1f && rng.NextDouble() > rate) { spurtsLeftOut++; return false; }
        if (rate > 1f && rng.NextDouble() < rate - 1f) { more = true; spurtsAdded++; }
        diameter *= d;
        volume *= d * d * d;
        velocity.x *= s; velocity.y *= s; velocity.z *= s;          // (fields: Unity's operators are native calls here)
        if (c == 0) spurtsBig++; else if (c >= 3) spurtsSmall++;
        return true;
    }

    private string VesselStatus()
    {
        string s = $"spurts from big arteries {spurtsBig} (one more beside them {spurtsAdded}), from small ones {spurtsSmall} (left out {spurtsLeftOut}), part not known {spurtsUnknown}";
        spurtsBig = spurtsSmall = spurtsLeftOut = spurtsAdded = spurtsUnknown = 0;
        return s;
    }
}
