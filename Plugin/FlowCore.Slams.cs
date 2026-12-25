using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Bodies hitting the ground hard burst blood (0.6.2, owner: fall damage barely splattered).
/// The game records every body part's surface impacts itself (BloodContact.Record, hooked:
/// GameHooks.ContactRecordPostfix): an impact faster than SlamMinSpeed is queued here, and once a
/// frame hits close together (a whole body landing) become one slam: a smeared pool under it,
/// streaks flung out across the floor, and drops thrown out low and fast that land as spatter or
/// hit nearby walls. Wall and ceiling hits splash onto the wall and rain off it. Scales with the
/// speed (~1 m fall up to ~7 m) and FallSplatter. The player's own body is left out.
/// </summary>
internal sealed partial class FlowCore
{
    internal const float SlamMinSpeed = 9.5f;                     // m/s (a fall of about 5 m; the game's metres look small)
    private struct SlamHit { public Vector3 P, N; public float Speed; public IntPtr Rb; }
    private static readonly List<SlamHit> slamQueue = new();
    private readonly List<Vector4> recentSlams = new();           // xyz, time
    private int slamsSinceLog, slamHitsSinceLog, slamDropsSinceLog, slamLogged;
    private float slamFastestSinceLog, slamTokens = 120f, slamRefillAt;
    // thrown drops' own landings (the game's landing of a Sanguine drop left hardly any blood):
    // where and when each lands is worked out when it is thrown, and its blood laid there then
    private struct SlamLanding { public float At; public Vector3 P; public float Ml, Speed; }
    private readonly List<SlamLanding> slamLandings = new();
    private int slamLandedSinceLog;

    internal static bool SlamsOn => self != null && self.ready && !failed && Settings.Blood(Settings.FallSplatter) > 0f;

    // from the hook (physics time); worked through in Tick
    internal static void NoteSlam(Vector3 p, Vector3 n, float speed, IntPtr rb)
    {
        if (slamQueue.Count >= 64 || float.IsNaN(speed)) return;
        slamQueue.Add(new SlamHit { P = p, N = n, Speed = speed, Rb = rb });
    }

    private void UpdateSlams(float now)
    {
        if (slamLandings.Count > 0) LandSlamDrops(now);
        if (slamQueue.Count == 0) return;
        try
        {
            float amount = Math.Clamp(Settings.Blood(Settings.FallSplatter), 0f, 3f);
            if (amount <= 0f) { slamQueue.Clear(); return; }
            for (int i = recentSlams.Count - 1; i >= 0; i--)
                if (now - recentSlams[i].w > 0.4f) recentSlams.RemoveAt(i);
            if (now > slamRefillAt) { slamTokens = Math.Min(120f, slamTokens + (now - slamRefillAt) * 80f); slamRefillAt = now; }

            // the player's own body doesn't count
            Transform mine = null;
            try { var mb = player != null && !player.WasCollected ? player.mine : null; mine = mb != null ? mb.transform : null; } catch { }

            // hits close together this frame are one slam (a body landing on several parts at once)
            var used = new bool[slamQueue.Count];
            for (int i = 0; i < slamQueue.Count; i++)
            {
                if (used[i]) continue;
                var h = slamQueue[i];
                if (mine != null && IsMine(h.Rb, mine)) { used[i] = true; continue; }
                float best = h.Speed;
                Vector3 bp = h.P, bn = h.N;
                int parts = 1;
                for (int j = i + 1; j < slamQueue.Count; j++)
                {
                    if (used[j]) continue;
                    var o = slamQueue[j];
                    if ((o.P - h.P).sqrMagnitude > 0.7f * 0.7f) continue;
                    used[j] = true;
                    parts++;
                    if (o.Speed > best) { best = o.Speed; bp = o.P; bn = o.N; }
                }
                slamHitsSinceLog += parts;
                slamFastestSinceLog = Math.Max(slamFastestSinceLog, best);
                // the same landing reported again (bounces, parts settling): only a clearly harder one
                bool again = false;
                foreach (var r in recentSlams)
                {
                    float dx = r.x - bp.x, dy = r.y - bp.y, dz = r.z - bp.z;
                    if (dx * dx + dy * dy + dz * dz < 0.6f * 0.6f) { again = true; break; }
                }
                if (again) continue;
                recentSlams.Add(new Vector4(bp.x, bp.y, bp.z, now));
                Slam(bp, bn.sqrMagnitude > 0.5f ? bn.normalized : Vector3.up, best, parts, amount);
            }
        }
        catch (Exception e)
        {
            if (Settings.DebugLog.Value) Plugin.L.LogWarning($"Sanguine: body slam splatter failed: {e.Message}");
        }
        slamQueue.Clear();
    }

    private static bool IsMine(IntPtr rb, Transform mine)
    {
        if (rb == IntPtr.Zero) return false;
        try { return new Rigidbody(rb).transform.IsChildOf(mine); }
        catch { return false; }
    }

    private void Slam(Vector3 p, Vector3 n, float speed, int parts, float amount)
    {
        // 0 at ~1.5 m, 1 at ~9 m falls. Owner's test: small falls threw far too much (was 8 ml + 70 k^1.5
        // from 4.5 m/s), so it now starts at a couple of ml and climbs steeply only for big falls.
        // Then (owner, with the game's 15 m drop on screen): starts much higher, mid falls far less.
        // k: 0 at ~5 m, ~0.4 at 15 m, ~0.75 at 30 m, 1 at ~45 m.
        float k = Math.Clamp((speed - SlamMinSpeed) / 20f, 0f, 1.3f);
        float ml = (1.5f + 70f * MathF.Pow(k, 2.2f)) * amount * Math.Min(1.6f, 1f + 0.25f * (parts - 1));
        ml = Math.Min(ml, 250f);
        bool floor = n.y > 0.6f;
        slamsSinceLog++;
        if (Settings.DebugLog.Value && slamLogged < 8)
        {
            slamLogged++;
            Plugin.L.LogInfo($"Sanguine: body slam at ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) ({(floor ? "floor" : n.y < -0.6f ? "ceiling" : "wall")}), {speed:0.0} m/s, {parts} parts -> {ml:0} ml");
        }

        SlamChunks(p, n, k);                                  // very hard: bits of flesh come off too

        // a tangent frame on the surface
        Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        Vector3 t2 = Vector3.Cross(n, t1);

        if (floor)
        {
            // pool smeared under where it hit, and streaks thrown out across the floor
            Route(p, ml * 0.35f, 0f, 0.07f + 0.08f * k);
            // Spines: short, tapering, a little crooked, ending in a drop (straight even lines read
            // as painted on; owner's test). Each is a few pieces whose heading drifts, narrower and
            // carrying less blood towards the tip; now and then a separate drop lands past it.
            int streaks = 1 + (int)(9f * MathF.Pow(Math.Min(k, 1f), 1.5f) * (0.6f + 0.8f * (float)rng.NextDouble()));
            float streakMl = ml * 0.3f / streaks;
            float a0 = (float)(rng.NextDouble() * Math.PI * 2);
            for (int i = 0; i < streaks; i++)
            {
                float a = a0 + i * MathF.PI * 2f / streaks + Gauss() * 0.3f;
                float r0 = 0.05f + 0.05f * k;
                float len = (0.07f + 0.4f * k) * (0.35f + 0.95f * (float)rng.NextDouble());
                float bend = Gauss() * 0.22f;                              // the whole spine curves a little
                var cur = p + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r0;
                var dir = Vector3.zero;
                const int segs = 4;
                for (int s = 0; s < segs; s++)
                {
                    a += bend + Gauss() * 0.14f;
                    dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                    var next = cur + dir * (len / segs * (0.7f + 0.6f * (float)rng.NextDouble()));
                    float share = (segs - s) / 10f;                           // 0.4, 0.3, 0.2, 0.1 of the spine's blood
                    float width = (0.012f - 0.0022f * s) * (0.7f + 0.5f * k);
                    SmearLine(cur, next, streakMl * 0.8f * share, width);
                    cur = next;
                }
                Route(cur + dir * 0.008f, streakMl * 0.14f, 0f, 0.007f + 0.006f * (float)rng.NextDouble());   // the drop at its tip
                if (rng.NextDouble() < 0.45)
                    Route(cur + dir * (0.025f + 0.07f * (float)rng.NextDouble()), streakMl * 0.06f, 0f, 0.005f);
            }
        }
        else
        {
            // a wall or ceiling: the blood slaps onto it (followed onto the wall fluid)
            int slaps = 2 + (int)(8f * Math.Min(k, 1f));
            for (int i = 0; i < slaps; i++)
            {
                var off = (t1 * Gauss() + t2 * Gauss()) * (0.05f + 0.06f * k);
                var at = p + n * 0.05f + off;
                var v = -n * (2f + 2f * (float)rng.NextDouble()) + off * 6f;
                float dm = ml * 0.55f / slaps;
                if (Droplets.Launch(at, v, SlamDropSize(dm), BloodDroplets.Kind.Spurt, dm)) { TrackDrop(at, v, dm); slamDropsSinceLog++; }
                else Route(p, dm);
            }
        }

        // drops thrown out low and fast, landing as spatter (and on walls nearby)
        int drops = Math.Min((int)((2f + 38f * MathF.Pow(Math.Min(k, 1f), 1.5f)) * (0.6f + 0.4f * amount)), 60);
        float dropMl = ml * (floor ? 0.35f : 0.45f) / Math.Max(1, drops);
        for (int i = 0; i < drops; i++)
        {
            if (slamTokens < 1f) { Route(p, dropMl * (drops - i)); break; }
            slamTokens -= 1f;
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            var side = t1 * MathF.Cos(a) + t2 * MathF.Sin(a);
            float out1 = (1.2f + 3.3f * (float)rng.NextDouble()) * (0.55f + 0.6f * k);
            float lift = (0.3f + 1.6f * (float)rng.NextDouble()) * (0.5f + 0.5f * k);
            var v = side * out1 + n * lift;
            var at = p + n * 0.03f + side * 0.05f;
            float dm = dropMl * (0.3f + 1.4f * (float)rng.NextDouble());
            var kind = rng.NextDouble() < 0.7 ? BloodDroplets.Kind.Spray : BloodDroplets.Kind.Spurt;
            bool lands = PredictLanding(at, v, out Vector3 hitP, out Vector3 hitN, out float tFly, out float vHit);
            if (lands && hitN.y > 0.6f)
            {
                // a floor: its blood is laid where and when it lands (the drop itself is only seen)
                slamLandings.Add(new SlamLanding { At = Time.time + tFly, P = hitP, Ml = dm, Speed = vHit });
                if (Droplets.Launch(at, v, SlamDropSize(dm), kind, 0.0005f)) slamDropsSinceLog++;
            }
            else if (Droplets.Launch(at, v, SlamDropSize(dm), kind, dm)) { TrackDrop(at, v, dm); slamDropsSinceLog++; }   // a wall: followed onto it
            else if (lands) Route(hitP, dm);
        }
    }

    // where a thrown drop comes down: its arc stepped 40 ms at a time (at most ~1.6 s)
    private static bool PredictLanding(Vector3 p, Vector3 v, out Vector3 hit, out Vector3 nrm, out float t, out float speed)
    {
        hit = nrm = default; t = speed = 0f;
        int mask = SurfacesMask();
        const float dt = 0.04f, g = -9.81f;
        var pos = p;
        for (int i = 0; i < 40; i++)
        {
            var next = new Vector3(pos.x + v.x * dt, pos.y + v.y * dt + 0.5f * g * dt * dt, pos.z + v.z * dt);
            var seg = next - pos;
            float L = seg.magnitude;
            if (L > 1e-5f && Physics.Raycast(pos, seg / L, out RaycastHit h, L, mask, QueryTriggerInteraction.Ignore))
            {
                hit = h.point; nrm = h.normal;
                t = (i + h.distance / L) * dt;
                speed = v.magnitude;
                return true;
            }
            pos = next;
            v.y += g * dt;
        }
        return false;
    }

    // thrown drops landing now: a small splat, bursting a little if it came down fast
    private void LandSlamDrops(float now)
    {
        for (int i = slamLandings.Count - 1; i >= 0; i--)
        {
            var d = slamLandings[i];
            if (d.At > now) continue;
            slamLandings.RemoveAt(i);
            float ml = d.Ml;
            float landR = 0.006f + 0.01f * MathF.Sqrt(Math.Min(ml, 4f));
            if (d.Speed > 2.5f) ml -= FallSplash(d.P, ml, d.Speed, landR, 0f);
            Route(d.P, ml, 0f, landR);
            slamLandedSinceLog++;
        }
    }

    // a drop's diameter (m) from its blood (ml), kept to what reads as a drop
    private static float SlamDropSize(float ml) =>
        Math.Clamp(MathF.Pow(6f * Math.Max(ml, 1e-4f) * 1e-6f / MathF.PI, 1f / 3f), 0.0012f, 0.006f);

    private string SlamStatus()
    {
        string s = $"body slams {slamsSinceLog} (hits over {SlamMinSpeed:0.#} m/s {slamHitsSinceLog}, fastest {slamFastestSinceLog:0.0} m/s, drops thrown {slamDropsSinceLog}, landed on floors {slamLandedSinceLog})";
        slamsSinceLog = slamHitsSinceLog = slamDropsSinceLog = slamLandedSinceLog = 0;
        slamFastestSinceLog = 0f;
        return s;
    }
}
