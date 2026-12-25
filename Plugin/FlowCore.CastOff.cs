using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Cast-off (126, owner picked "cast-off from weapons"; setting CastOff, 0 = off): a melee weapon that has gone into him carries
/// blood on its head or blade. Swung, the blood is flung off it in a line of drops along the swing (the arcs of spots on
/// walls and ceilings behind a beating); held still it drips off its lowest point. What it carries runs out after a few
/// swings and dries on it over a minute or two.
///
/// Each hit into a body part (the game's MeleeHand.HitAt with a HitZone, or its weapon's EdgeCutAt958 into a part of a
/// body) adds blood: more the harder it went in, up to what the weapon holds (blades less, heavy heads more). Each frame
/// the outer part of it (from 45 % of the way from the grip to its tip, more near the tip) lets drops go at a rate that
/// grows with how fast that point moves past ~3 m/s; each drop leaves with that point's own velocity (a little spread),
/// as the game's droplets (Spray small, Spurt big), followed for wall hits.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Coat
    {
        public IntPtr Hand;
        public float Ml, HitAt = -1f, EdgeAt = -1f, Due, DripAt, SeenAt, Peak, AddAt = -9f;
        public float Drippy;                                  // what of it hangs in drops and will drip off (the rest stays on as a film)
        public bool Known;
        public string Name = "";
    }
    private readonly List<Coat> coats = new();
    private bool castBroken;
    private int castErrors, castLogs, castSource;
    private int castBloodiedSinceLog, castDropsSinceLog, castDripsSinceLog;
    private float castMlSinceLog, castMostMl, castFastest;

    private static float CastK => Math.Clamp(Settings.Blood(Settings.CastOff), 0f, 3f);

    private void UpdateCastOff(float dt, float now)
    {
        if (castBroken || CastK <= 0f || dt <= 0f) { coats.Clear(); return; }
        try
        {
            foreach (var r in RigsNow())
            {
                if (r == null || r.Fists || !r.Alive) continue;
                var hands = r.Hands;
                for (int i = 0; hands != null && i < hands.Length; i++) if (hands[i] != null) CoatStep(r, hands[i], dt, now);
            }
            for (int i = coats.Count - 1; i >= 0; i--) if (now - coats[i].SeenAt > 3f) coats.RemoveAt(i);      // dropped, switched
        }
        catch (Exception e)
        {
            if (++castErrors < 3) { Plugin.L.LogWarning($"Sanguine: cast-off: {(castErrors == 1 ? e.ToString() : e.Message)}"); return; }
            castBroken = true;
            Plugin.L.LogWarning("Sanguine: weapons no longer fling blood (it keeps failing)");
        }
    }

    // how much blood a weapon can carry (ml): a blade's thin film, a hammer's or bat's whole head
    private static float CoatHolds(MeleeRig r)
    {
        var m = r.Model;
        if (IsHammer(r)) return 4.5f;
        if (m == WeaponModel.Axe) return 3.5f;
        if (m == WeaponModel.Machete || m == WeaponModel.Longsword) return 2.5f;
        return 3f;
    }

    private void CoatStep(MeleeRig r, MeleeHand h, float dt, float now)
    {
        var rb = h.Body;
        var w = h.W;
        if (rb == null || w == null) return;
        Coat c = null;
        foreach (var q in coats) if (q.Hand == h.Pointer) { c = q; break; }
        if (c == null) coats.Add(c = new Coat { Hand = h.Pointer });
        c.SeenAt = now;
        // the grip and the tip: the point of it farthest out from the grip
        Vector3 grip = w.MainGrip != null ? (Vector3)w.MainGrip.position : (Vector3)rb.worldCenterOfMass;
        Vector3 mid = (Vector3)rb.worldCenterOfMass;
        Vector3 axis = mid - grip;
        if (axis.sqrMagnitude < 1e-6f) axis = (Vector3)rb.transform.forward;
        axis = Unit(axis);
        if (!Foremost(h, axis, out Vector3 tip) || !IsFiniteV(tip)) return;
        float len = Dot(tip - grip, axis);
        if (len < 0.08f) return;

        // a hit into him: blood on it
        float hitAt = h.HitAt, edgeAt = w.EdgeCutAt958;
        bool hit = c.Known && hitAt != c.HitAt && h.HitZone != null;
        bool edge = c.Known && edgeAt != c.EdgeAt && IsBodyPart(w.EdgeCutRb958);
        c.Known = true;
        c.HitAt = hitAt;
        c.EdgeAt = edgeAt;
        Vector3 vTip = (Vector3)rb.GetPointVelocity(tip);
        float sTip = IsFiniteV(vTip) ? vTip.magnitude : 0f;
        c.Peak = Math.Max(sTip, c.Peak * MathF.Exp(-dt / 0.15f));       // (it has stopped by the time the game says it hit)
        // (126b: owner, "even a small stab drips a lot of blood and it doesn't seem to stop dripping": the game says it cuts every frame a blade
        // stays in him, and each one added blood. One add a blow now, less of it, and only a share of it hangs in drops that fall off)
        if ((hit || edge) && c.Peak > 2.5f && now - c.AddAt > 0.4f)
        {
            c.AddAt = now;
            float holds = CoatHolds(r) * Math.Min(CastK, 1.5f);
            float add = (0.3f + 0.12f * Math.Min(c.Peak, 18f)) * (edge ? 1.3f : 1f) * CastK;
            float was = c.Ml;
            c.Ml = Math.Min(holds, c.Ml + add);
            c.Drippy = Math.Min(Math.Min(c.Ml, 1.0f * Math.Min(CastK, 1.5f)), c.Drippy + add * 0.35f);
            c.Name = r.Model.ToString();
            castBloodiedSinceLog++;
            castMostMl = Math.Max(castMostMl, c.Ml);
            if (Settings.DebugLog.Value && castLogs++ < 10)
                Plugin.L.LogInfo($"Sanguine: the {c.Name} bloodied by {(edge ? "cutting into" : "a hit on")} {(edge ? "a body" : h.HitZone.name)} at {c.Peak:0.0} m/s: +{c.Ml - was:0.0} ml, it carries {c.Ml:0.0} ml (holds {holds:0.0}; {len * 100f:0} cm from its grip to its tip)");
        }
        if (c.Ml < 0.05f) { c.Ml = c.Drippy = 0f; return; }
        // it dries on it: what flies off goes in the first half minute; the drops on it run off or set within ~10 s
        c.Ml *= MathF.Exp(-dt / 25f);
        c.Drippy = Math.Min(c.Drippy * MathF.Exp(-dt / 10f), c.Ml);

        // flung off: at a rate growing with the speed of its outer part, each drop with that point's velocity
        float fast = sTip - 3f;
        if (fast > 0f)
        {
            c.Due += dt * CastK * MathF.Pow(fast, 1.2f) * (2f + 5f * Math.Min(c.Ml / 2f, 1.5f));
            castFastest = Math.Max(castFastest, sTip);
            int n = 0;
            while (c.Due >= 1f && c.Ml > 0.05f && n < 4)
            {
                c.Due -= 1f;
                n++;
                if (!FlyBudget()) { c.Due = 0f; break; }
                float along = 0.45f + 0.55f * MathF.Sqrt(Rand());
                Vector3 p = grip + (tip - grip) * along + RandomDir() * 0.008f;
                Vector3 v = (Vector3)rb.GetPointVelocity(p);
                if (!IsFiniteV(v)) break;
                float sp = v.magnitude;
                v = v * (0.92f + 0.12f * Rand()) + RandomDir() * (0.06f * sp);
                bool big = Rand() < 0.3f;
                float d = big ? 0.0022f + 0.0018f * Rand() : 0.0009f + 0.0012f * Rand();
                float ml = Math.Min(c.Ml, MathF.PI / 6f * d * d * d * 1e6f * 1.6f);
                if (Droplets.Launch(p, v, d, big ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Spray, ml, 0x39000000 + (++castSource & 0xFFFFF)))
                {
                    TrackDrop(p, v, ml);
                    c.Ml -= ml;
                    c.Drippy = Math.Max(0f, c.Drippy - ml);
                    castDropsSinceLog++;
                    castMlSinceLog += ml;
                }
            }
            if (n > 0 && Settings.DebugLog.Value && castLogs++ < 24 && Rand() < 0.15f)
                Plugin.L.LogInfo($"Sanguine: cast-off: {n} drops flung off the {c.Name} at {sTip:0.0} m/s ({c.Ml:0.0} ml left on it)");
            if (c.Due > 1f) c.Due = 1f;
        }
        else c.Due = 0f;

        // held still: it drips off its lowest point
        if (sTip < 0.8f && c.Drippy > 0.05f && now >= c.DripAt)
        {
            c.DripAt = now + (0.4f + 0.8f * Rand()) / Math.Clamp(c.Drippy * 3f, 0.35f, 2f);      // quick at first, slower as it runs out
            Vector3 low = tip.y < grip.y ? tip : grip + (tip - grip) * 0.55f;
            if (Droplets.Launch(low + new Vector3(0f, -0.004f, 0f), vTip * 0.5f, 0.003f + 0.0015f * Rand(), BloodDroplets.Kind.Drip, Math.Min(c.Drippy, 0.07f), 0x39000000 + (++castSource & 0xFFFFF)))
            {
                float took = Math.Min(c.Drippy, 0.07f);
                c.Ml -= took;
                c.Drippy -= took;
                castDripsSinceLog++;
            }
        }
    }

    private bool IsBodyPart(Rigidbody rb)
    {
        if (rb == null) return false;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var q = parts[i];
                if (q != null && q.Body != null && q.Body.Pointer == rb.Pointer) return true;
            }
        }
        return false;
    }

    private string CastOffStatus()
    {
        float on = 0f;
        foreach (var c in coats) on = Math.Max(on, c.Ml);
        string s = castBroken ? "cast-off broken" : CastK <= 0f ? "cast-off off"
            : $"cast-off: weapons bloodied {castBloodiedSinceLog}x (most on one {castMostMl:0.0} ml, now {on:0.0}), drops flung {castDropsSinceLog} ({castMlSinceLog:0.0} ml, fastest swing {castFastest:0.0} m/s), drips off it {castDripsSinceLog}";
        castBloodiedSinceLog = castDropsSinceLog = castDripsSinceLog = 0;
        castMlSinceLog = castMostMl = castFastest = 0f;
        return s;
    }
}
