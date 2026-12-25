using System;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (166) A place on his skin, asked of the game: HumanoidTissue.RestHit. Read from its machine code: it takes only skin within 8 cm of the point it
/// is given (before or past it along the way), and where it finds none it still says yes and gives that very point back, in his rest space (its
/// triangle is -1 then). Asked from 45 cm over him, as the surgeon's cuts, the glass, the chainsaw, shrapnel and the saws did, every place came out half a
/// metre off his axis, and a cut 28 cm long was drawn 5 cm long. Here it is asked every 14 cm along the way, and what it says is checked in the world.
/// </summary>
internal sealed partial class FlowCore
{
    private int skinAskedSL, skinNoneSL;

    // the first skin met along `into` (a unit vector), looked for from `before` m short of `at` to `after` m past it
    private bool SkinHit(HumanoidTissue t, HitZone z, Vector3 at, Vector3 into, float before, float after, out Vector3 rest, out Vector3 normal)
    {
        rest = normal = default;
        if (t == null || z == null || !IsFiniteV(at) || !IsFiniteV(into)) return false;
        skinAskedSL++;
        for (float s = -before + 0.07f; ; s += 0.14f)
        {
            if (SkinAsk(t, z, at, into, s, out rest, out normal)) return true;
            if (s + 0.08f >= after) break;
        }
        skinNoneSL++;
        return false;
    }

    // his skin nearest to `at` along that way, up to 20 cm off (a place that ought to be on it already)
    private bool SkinNear(HumanoidTissue t, HitZone z, Vector3 at, Vector3 into, out Vector3 rest)
    {
        rest = default;
        if (t == null || z == null || !IsFiniteV(at) || !IsFiniteV(into)) return false;
        skinAskedSL++;
        for (int i = 0; i < 3; i++) if (SkinAsk(t, z, at, into, i == 0 ? 0f : i == 1 ? -0.14f : 0.14f, out rest, out _)) return true;
        skinNoneSL++;
        return false;
    }

    private static bool SkinAsk(HumanoidTissue t, HitZone z, Vector3 at, Vector3 into, float s, out Vector3 rest, out Vector3 normal)
    {
        rest = normal = default;
        if (!t.RestHit(z, at + into * s, into, true, out var ru, out var nu, out _, out _, out int tri, out _) || tri < 0) return false;
        rest = ru; normal = nu;
        if (!IsFiniteV(rest) || rest.sqrMagnitude < 1e-9f) return false;
        // (there in the world as well: beside the line by no more than his bent skin explains)
        Vector3 d = (Vector3)HumanoidTissue.FromRest60(z, rest) - at;
        return IsFiniteV(d) && (d - into * Dot(d, into)).magnitude < 0.07f;
    }
}