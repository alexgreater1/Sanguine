using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (178) The frozen pond: ~48 plates of ice side by side ("Ice plate N"). Each holds one man standing still; shots, blasts, falls and a second man crack it (it creaks, sinks a
/// little, tips), till it breaks into floes and whoever is on it goes into the water: he floats a moment, sinks, his parts freeze solid one after another (FlowCore.Frost.cs), he
/// drowns. After a while a hole freezes over again, whoever is under it or not. The player is let out at the shore.
/// </summary>
internal sealed partial class FlowCore
{
    private const float PdX = -25f, PdZ = 11.5f, PdRx = 7.5f, PdRz = 6.5f, PdIce = -0.12f, PdWater = -0.29f, PdBottom = -2.3f;
    private const float PdDrown = 11f, PdRefreeze = 50f;
    private sealed class IcePlate { public Transform T; public Vector3 At, C; public Quaternion Q; public float R, Health, Full, Load, Hit, Shown = 1f, GoneAt = -1f, SaidAt; public bool Gone; public int Scrub; public Vector3 Tip; }
    private readonly List<IcePlate> icePlates = new();
    private sealed class WaterMan { public RagdollBody B; public int Id; public float InAt, Seen, Under, BubbleAt; public bool Drowned; public readonly HashSet<IntPtr> Wet = new(); }
    private readonly Dictionary<int, WaterMan> waterMen = new();
    private readonly Dictionary<IntPtr, float> pdFellV = new();
    private Material pdMat; private Color pdCol0;
    private float pdBlood, pdShown, pdPlayerIn, pdPlayerVy, pdPlayerY; private bool pdPlayerOver;
    private int pdBrokeSL, pdBrokeAll, pdInSL, pdDrownedSL, pdRefrozeSL, pdPlayerSL, pdCracksSL, pdMostWet;

    private static bool OverPond(Vector3 p, float k = 1f) { float x = (p.x - PdX) / (PdRx * k), z = (p.z - PdZ) / (PdRz * k); return x * x + z * z < 1f; }

    private string SetupPond()
    {
        icePlates.Clear(); waterMen.Clear(); pdFellV.Clear();
        pdBlood = pdShown = pdPlayerIn = 0f;
        for (int i = 0; i < 80; i++)
        {
            var t = SnAt($"Ice plate {i}");
            if (t == null) break;
            var r = SnRend(t);
            Vector3 c = r != null ? (Vector3)r.bounds.center : (Vector3)t.position, e = r != null ? (Vector3)r.bounds.extents : new Vector3(0.8f, 0.05f, 0.8f);
            float ex = (c.x - PdX) / PdRx, ez = (c.z - PdZ) / PdRz, rim = Math.Clamp(ex * ex + ez * ez, 0f, 1f);
            float full = 0.74f + 0.36f * rim + 0.08f * Rand();             // (thin in the middle)
            icePlates.Add(new IcePlate { T = t, At = t.localPosition, Q = t.localRotation, C = c, R = 0.5f * (e.x + e.z), Health = full, Full = full, Tip = new Vector3(Rand() - 0.5f, 0f, Rand() - 0.5f) });
        }
        pdMat = null;
        var w = SnRend(SnAt("Pond water"));
        if (w != null) try { pdMat = w.material; pdCol0 = pdMat.GetColor("_Color"); } catch { pdMat = null; }
        return icePlates.Count > 0 ? $"pond of {icePlates.Count} plates of ice{(pdMat == null ? " (its water can't redden)" : "")}" : "NO pond";
    }
    private void DropPond()
    {
        foreach (var p in icePlates) try { if (p.T != null && !p.T.WasCollected) { p.T.gameObject.SetActive(true); p.T.localPosition = p.At; p.T.localRotation = p.Q; } } catch { }
        icePlates.Clear(); waterMen.Clear(); pdFellV.Clear(); pdMat = null;
    }

    private IcePlate PlateAt(Vector3 p)
    {
        IcePlate best = null; float d = 9f;
        foreach (var q in icePlates) { float x = q.C.x - p.x, z = q.C.z - p.z, m = x * x + z * z; if (m < d) { d = m; best = q; } }
        return best;
    }

    private void HurtIce(IcePlate p, float by, Vector3 at, string why, float now)
    {
        if (p == null || p.Gone || by <= 0f) return;
        p.Health -= by;
        p.Hit += by;
        if (p.Health <= 0f) { BreakIce(p, at, why, now); return; }
        if (now > p.SaidAt)
        {
            p.SaidAt = now + 0.35f + 0.6f * Rand();
            pdCracksSL++;
            HazSound(by > 0.05f ? HazardSound.Snap : HazardSound.Creak, at, by > 0.05f ? 0.55f : 0.34f, 26f, (by > 0.05f ? 1.35f : 1.2f) + 0.3f * Rand());
            for (int i = 0; i < 5; i++) FxBit(2, new Vector3(at.x, PdIce + 0.02f, at.z), new Vector3(Rand() - 0.5f, 0.5f + 0.9f * Rand(), Rand() - 0.5f) * 1.4f, 0.8f, 0.004f + 0.004f * Rand(), PdIce);
        }
    }

    private void BreakIce(IcePlate p, Vector3 at, string why, float now)
    {
        if (p.Gone) return;
        p.Gone = true; p.GoneAt = now; p.Scrub = 4;
        pdBrokeSL++; pdBrokeAll++;
        try { p.T.gameObject.SetActive(false); } catch { }
        HazSound(HazardSound.Shatter, p.C, 0.9f, 42f, 0.62f + 0.12f * Rand());
        Splash(new Vector3(p.C.x, PdWater + 0.05f, p.C.z), 2.4f, now, false);
        for (int i = 0; i < 5; i++)
        {
            float a = 6.283f * (i + 0.6f * Rand()) / 5f, o = p.R * (0.25f + 0.45f * Rand());
            var rb = ThrowPiece($"Ice shard {rng.Next(4)}", new Vector3(p.C.x + MathF.Cos(a) * o, PdIce - 0.02f, p.C.z + MathF.Sin(a) * o), new Vector3((Rand() - 0.5f) * 0.8f, 0.3f + 0.7f * Rand(), (Rand() - 0.5f) * 0.8f), 5f);
            if (rb != null) { snBits[^1].Floats = true; snBits[^1].Till = now + PdRefreeze - 4f; }
        }
        // those beside it lose their hold
        foreach (var q in icePlates)
            if (!q.Gone && q != p) { float x = q.C.x - p.C.x, z = q.C.z - p.C.z; if (x * x + z * z < (q.R + p.R) * (q.R + p.R) * 1.1f) q.Health = Math.Max(0.12f, q.Health - 0.16f - 0.12f * Rand()); }
        SnSay($"the pond's ice BROKE at {p.C.x:0.0} {p.C.z:0.0} ({why}; {p.Load:0} kg on it)");
    }

    // ======================================================================== each frame
    private void StepPond(float dt, float now)
    {
        if (icePlates.Count == 0) return;
        foreach (var p in icePlates) { p.Load = 0f; p.Hit = 0f; }
        // shots and blasts
        foreach (var s in snShots)
        {
            if (s.Dir.y > -0.02f) continue;
            float t = (PdIce - s.From.y) / s.Dir.y;
            if (t < 0f || t > s.Far + 0.4f) continue;
            var at = s.From + s.Dir * t;
            if (OverPond(at, 1.02f)) HurtIce(PlateAt(at), s.Pellet ? 0.075f : 0.36f, at, "shot", now);
        }
        foreach (var at in snBlasts)
            foreach (var p in icePlates)
            {
                float d = (p.C - at).magnitude;
                if (d < 4.5f) HurtIce(p, Math.Clamp(1.5f - d * 0.33f, 0.05f, 1.5f), p.C, "a blast", now);
            }
        // who is on it, who is in it
        IntPtr own = OwnBody();
        int wet = 0;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null) continue;
            Vector3 cc = ch.worldCenterOfMass;
            if (cc.y > 3f || cc.y < PdBottom - 1.5f || !OverPond(cc, 1.25f)) continue;
            int id = b.Id;
            waterMen.TryGetValue(id, out var w);
            float thrash = 0f;
            try { if (w != null && !b.Dead && now - w.InAt < 9f) thrash = 1f; } catch { }
            int i = -1;
            foreach (var (z, rb, sh, _) in PartsOwn(b))
            {
                i++;
                if (IsAway(rb.transform)) continue;
                Vector3 c = rb.worldCenterOfMass, v = rb.linearVelocity;
                if (!OverPond(c, 1.08f)) continue;
                IntPtr k = rb.Pointer;
                if (c.y > PdWater + 0.05f)
                {
                    // on the ice: his weight, and how hard he strikes it
                    pdFellV.TryGetValue(k, out float was);
                    pdFellV[k] = v.y;
                    if (c.y > PdIce + 0.55f && z.Blood?.Touching != true) continue;
                    var p = PlateAt(c);
                    if (p == null) continue;
                    if (p.Gone) { Drive(rb, new Vector3(0f, -4f, 0f), dt); continue; }
                    // (a standing man's weight goes down through his feet; what doesn't touch it hangs on what does)
                    p.Load += rb.mass;
                    float hit = v.y - was;
                    if (was < -1.4f && hit > 1.1f && c.y < PdIce + 0.5f) HurtIce(p, 0.5f * rb.mass * hit * hit / 620f, new Vector3(c.x, PdIce, c.z), "he fell on it", now);
                    continue;
                }
                // in the water
                wet++;
                if (w == null) waterMen[id] = w = new WaterMan { B = b, Id = id, InAt = now };
                w.Seen = now;
                float depth = Math.Clamp((PdWater - c.y + 0.07f) / 0.16f, 0f, 1f);
                if (w.Wet.Add(k) && v.y < -0.9f) { Splash(new Vector3(c.x, PdWater, c.z), -v.y * 0.7f, now, false); pdInSL++; }
                float up = now - w.InAt < 5f && !w.Drowned ? 1.05f : 0.965f;
                var dv = new Vector3(MathF.Sin(now * 5.1f + i * 1.9f) * 2.2f * thrash, 9.81f * up + MathF.Sin(now * 6.3f + i * 2.3f) * 3.2f * thrash, MathF.Cos(now * 4.7f + i * 1.3f) * 2.2f * thrash) * (depth * dt) - v * Math.Min(1f, 2.2f * depth * dt);
                rb.AddForce(dv, ForceMode.VelocityChange);
                // (he would hold on by a hand lying on the edge for ever: what is still out is drawn after him)
                if (depth > 0.5f) ChillAt(b, z, rb, c, dt * 0.55f, now);
                pdBlood = Math.Min(1f, pdBlood + dt * 0.0016f * depth);
            }
            if (w == null) continue;
            var head = b.Head?.Body;
            bool under = head != null && !IsAway(head.transform) && ((Vector3)head.worldCenterOfMass).y < PdWater - 0.02f && OverPond(head.worldCenterOfMass);
            w.Under = Math.Max(0f, w.Under + (under ? dt : -1.5f * dt));
            if (under && !w.Drowned && now >= w.BubbleAt)
            {
                w.BubbleAt = now + 0.4f + 0.7f * Rand();
                Vector3 h = head.worldCenterOfMass;
                var over = PlateAt(h);
                HazSound(HazardSound.Plop, new Vector3(h.x, PdWater, h.z), over != null && !over.Gone ? 0.08f : 0.2f, 12f, 1.5f + 0.4f * Rand());
                if (over != null && over.Gone) for (int k = 0; k < 3 && waterDrops.Count < MaxWaterDrops; k++) waterDrops.Add(new WaterDrop { P = new Vector3(h.x, PdWater + 0.02f, h.z), V = new Vector3((Rand() - 0.5f) * 0.5f, 0.6f + 0.6f * Rand(), (Rand() - 0.5f) * 0.5f), Size = 0.004f, Ml = 0.3f });
            }
            if (w.Under > PdDrown && !w.Drowned)
            {
                w.Drowned = true; pdDrownedSL++;
                try { if (!b.Dead) { b.Kill(); SnSay($"body {id} DROWNED in the frozen pond ({now - w.InAt:0} s after he went in)"); } } catch { }
            }
        }
        pdMostWet = Math.Max(pdMostWet, wet);
        if (waterMen.Count > 0) { List<int> old = null; foreach (var kv in waterMen) if (now - kv.Value.Seen > 6f) (old ??= new()).Add(kv.Key); if (old != null) foreach (int k in old) waterMen.Remove(k); }
        if (pdFellV.Count > 500) pdFellV.Clear();
        PlayerOnIce(dt, now);

        foreach (var p in icePlates)
        {
            if (p.Gone)
            {
                if (p.Scrub > 0) { p.Scrub--; float r = p.R * 0.55f; for (int i = -2; i <= 2; i++) { float o = i * p.R * 0.42f; MopSplat(new Vector3(p.C.x - r, PdIce, p.C.z + o), new Vector3(p.C.x + r, PdIce, p.C.z + o), -0.03f, 0.98f); } }
                if (now - p.GoneAt > PdRefreeze) Refreeze(p, now);
                continue;
            }
            if (p.Load > 98f) HurtIce(p, (p.Load - 80f) / 70f * 0.22f * dt, p.C, "too many on it", now);
            else if (p.Load > 6f && p.Health < 0.58f) HurtIce(p, p.Load / 75f * 0.13f * dt, p.C, "it gave way under him", now);
            else if (p.Load < 1f && p.Health < p.Full) p.Health = Math.Min(p.Full, p.Health + dt * 0.008f);
            if (p.Gone) continue;
            // a cracked plate lies lower and a little askew
            float to = Math.Clamp(p.Health / 0.62f, 0f, 1f);
            if (MathF.Abs(to - p.Shown) < 0.004f) continue;
            p.Shown += (to - p.Shown) * Math.Min(1f, dt * 9f);
            float low = 1f - p.Shown;
            var tilt = Quaternion.Euler(p.Tip.x * 3.4f * low, 0f, p.Tip.z * 3.4f * low);
            // (turned about its own middle)
            Vector3 off = p.C - (Vector3)p.T.parent.TransformPoint(p.At);
            p.T.localRotation = tilt * p.Q;
            p.T.localPosition = p.At + off - (Vector3)(tilt * off) - new Vector3(0f, 0.022f * low, 0f);
        }
        if (pdMat != null && MathF.Abs(pdBlood - pdShown) > 0.01f) { pdShown = pdBlood; try { pdMat.SetColor("_Color", Color.Lerp(pdCol0, new Color(0.16f, 0.012f, 0.012f, pdCol0.a), pdBlood * 0.85f)); } catch { pdMat = null; } }
        StepSnowBits(dt, now);
    }

    // frozen over again, once nothing sticks up through the hole
    private void Refreeze(IcePlate p, float now)
    {
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            var ch = b.Chest?.Body;
            if (ch == null || !OverPond(ch.worldCenterOfMass, 1.4f)) continue;
            foreach (var (_, rb, _, _) in PartsOwn(b)) { Vector3 c = rb.worldCenterOfMass; if (c.y > PdWater - 0.22f && c.y < PdIce + 0.5f && (c.x - p.C.x) * (c.x - p.C.x) + (c.z - p.C.z) * (c.z - p.C.z) < p.R * p.R * 1.3f) { p.GoneAt = now - PdRefreeze + 4f; return; } }
        }
        if (player != null && !player.WasCollected) { Vector3 f = player.transform.position; if (f.y < PdIce + 0.05f && (f.x - p.C.x) * (f.x - p.C.x) + (f.z - p.C.z) * (f.z - p.C.z) < 4f) { p.GoneAt = now - PdRefreeze + 3f; return; } }
        p.Gone = false; p.Health = p.Full; p.Shown = 1f;
        try { p.T.localPosition = p.At; p.T.localRotation = p.Q; p.T.gameObject.SetActive(true); } catch { }
        pdRefrozeSL++;
    }

    private void FloatBit(SnowBit b, float dt, float now)
    {
        if (b.Rb == null || b.Rb.WasCollected) return;
        Vector3 c = b.Rb.worldCenterOfMass;
        if (!OverPond(c, 1.05f)) return;
        float depth = Math.Clamp((PdWater + 0.03f - c.y) / 0.08f, 0f, 1f);
        if (depth <= 0f) return;
        Vector3 v = b.Rb.linearVelocity;
        b.Rb.AddForce(new Vector3(0f, 9.81f * 1.9f * depth * dt, 0f) - v * Math.Min(1f, 3f * depth * dt), ForceMode.VelocityChange);
    }

    // the player's weight on it, and out of the water again
    private void PlayerOnIce(float dt, float now)
    {
        if (player == null || player.WasCollected) return;
        Vector3 f = player.transform.position;
        float vy = dt > 1e-5f ? (f.y - pdPlayerY) / dt : 0f;
        float before = pdPlayerVy;
        pdPlayerY = f.y; pdPlayerVy = vy;
        bool over = OverPond(f, 1.02f) && f.y < 1.5f;
        if (!over) { pdPlayerIn = 0f; pdPlayerOver = false; return; }
        if (!pdPlayerOver) { pdPlayerOver = true; pdPlayerVy = 0f; return; }
        if (f.y > PdIce - 0.12f)
        {
            pdPlayerIn = 0f;
            if (f.y > PdIce + 0.3f) return;
            var p = PlateAt(f);
            if (p == null) return;
            p.Load += 70f;
            if (before < -2.6f && vy > before * 0.4f && MathF.Abs(before) < 25f) HurtIce(p, 0.022f * before * before, new Vector3(f.x, PdIce, f.z), "you landed on it", now);
            return;
        }
        if (pdPlayerIn <= 0f)
        {
            pdPlayerIn = now;
            pdPlayerSL++;
            Splash(new Vector3(f.x, PdWater, f.z), 3f, now, false);
            SanguineMenu.Note("That is VERY cold water", 2.2f);
        }
        if (now - pdPlayerIn < 1.7f) return;
        pdPlayerIn = 0f;
        // out at the shore nearest to where it went in
        var d = new Vector3((f.x - PdX) / PdRx, 0f, (f.z - PdZ) / PdRz);
        float m = d.magnitude;
        d = m > 0.05f ? d * (1f / m) : new Vector3(1f, 0f, 0f);
        if (d.x < 0.2f) d = Unit(new Vector3(0.6f, 0f, d.z));                  // (the woods' side has no way back)
        var at = new Vector3(PdX + d.x * (PdRx + 1.5f), 0.4f, PdZ + d.z * (PdRz + 1.5f));
        at.y = SnGround(at.x, at.z, 3f, out float y) ? y + 0.05f : 0.3f;
        try { player.PlaceAt(at, new UnityEngine.Vector3(0f, 0f, 0f)); }
        catch { try { var cc = player.Controller; if (cc != null) cc.enabled = false; player.transform.position = at; if (cc != null) cc.enabled = true; } catch { } }
        SanguineMenu.Note("Out again. Thin ice, the sign said.", 3f);
    }

    /// <summary>the snow's (or a floor's) height there, whatever of the machines stands on it</summary>
    private bool SnGround(float x, float z, float from, out float y)
    {
        y = 0f;
        float at = from;
        int mask = SurfacesMask();
        for (int k = 0; k < 8; k++)
        {
            if (!Physics.Raycast(new Vector3(x, at, z), Vector3.down, out RaycastHit hit, at + 4f, mask, QueryTriggerInteraction.Ignore)) return false;
            var c = hit.collider;
            Vector3 p = hit.point;
            if (c != null && !snLoose.ContainsKey(c.Pointer) && c.attachedRigidbody == null) { y = p.y; return true; }
            at = p.y - 0.005f;
        }
        return false;
    }

    private string PondStatus()
    {
        if (icePlates.Count == 0) return "pond MISSING";
        int gone = 0; foreach (var p in icePlates) if (p.Gone) gone++;
        string s = $"pond: ice plates broken now {gone} of {icePlates.Count} (new {pdBrokeSL}, in all {pdBrokeAll}, cracks {pdCracksSL}, frozen over again {pdRefrozeSL}), men in the water {waterMen.Count} (parts in it at most {pdMostWet}, splashes in {pdInSL}, drowned {pdDrownedSL}; you {pdPlayerSL}x), its water {pdBlood * 100f:0}% red";
        pdBrokeSL = pdCracksSL = pdRefrozeSL = pdInSL = pdDrownedSL = pdPlayerSL = pdMostWet = 0;
        return s;
    }
}
