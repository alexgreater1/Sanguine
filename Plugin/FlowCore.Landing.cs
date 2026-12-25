using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Our own gore for hard landings (150, owner: "fall damage from the base game has the same gore. We should add our own"; setting FallGore).
/// Each part of him that hits something is worked out by itself, by how fast it went straight into it (the game's own ImpactSpeed counts
/// sliding along it too) and no more than his trunk was moving that way just before: what hits HIM, or a limb flailing, is no fall.
/// s = 0 at 9 m/s (~4 m), 1 at 21 m/s (~25 m). His head is dented, caved in, split, smashed or splattered flat; his chest and belly are
/// crushed and burst at their sides, organs squeezed out; arms and legs go flat, tear open, or come off. All of it is the gore blows and
/// machines have already (FlowCore.Crush.cs, .Press.cs, .Heads.cs, .Limbs.cs). The game's cuts for a fall are made small (FellNow).
/// </summary>
internal sealed partial class FlowCore
{
    internal const float FallFrom = 9f;                                 // m/s: toppling over where he stands is ~5-7
    private const float FallSpan = 12.5f;      // (bench TempFall: flat from 6.8 m 0.25, 10 m 0.43, 15 m 0.66, 25 m 1.03)
    private struct FallHit { public IntPtr Rb, Other; public Vector3 P, N; public float V; }
    private sealed class FallState { public bool Apart; public float ApartAt = -9f; public IntPtr Body; public Vector3 Fast; public float FastAt, At = -9f, Most; public int TornOff, Opened; }
    private static readonly List<FallHit> fallHits = new();
    private readonly List<BodyBlow> fallBlows = new();                  // dents still to be pressed in: landing flat, all of him strikes in one frame, and each is ~1 ms
    private readonly Dictionary<int, FallState> fallStates = new();
    private readonly Dictionary<IntPtr, (float At, float V)> fallPartAt = new();
    private readonly Dictionary<(int, int), PressPart> fallParts = new();
    private bool fallsBroken;
    private int fallErrors, fallLogs, fallPartsSL, fallNotHisSL, fallDentSL, fallCaveSL, fallSplitSL, fallSmashSL, fallFlatSL, fallTrunkSL, fallBurstSL, fallLimbSL, fallOpenSL, fallOffSL, fallBodiesSL;
    private float fallFastest;

    private static float FallK => Math.Clamp(Settings.Gore(Settings.FallGore), 0f, 3f);
    internal static bool FallsOn => self != null && self.ready && !failed && Settings.Gore(Settings.FallGore) > 0f && !self.fallsBroken;

    // from the hook (physics time): a part of somebody hit something at v m/s straight into it
    internal static void NoteLanding(IntPtr rb, IntPtr other, Vector3 p, Vector3 n, float v)
    {
        if (fallHits.Count >= 128 || rb == IntPtr.Zero || !float.IsFinite(v) || !IsFiniteV(p) || !IsFiniteV(n)) return;
        fallHits.Add(new FallHit { Rb = rb, Other = other, P = p, N = n, V = v });
    }

    private void UpdateLandings(float now)
    {
        if (fallsBroken || FallK <= 0f) { fallHits.Clear(); fallBlows.Clear(); return; }
        try
        {
            var own = OwnBody();
            if (fallAparts.Count > 0) UpdateAparts(now);
            if (fallHits.Count > 0)
            {
                foreach (var b in bodies)
                {
                    if (b == null || b.WasCollected || b.Pointer == own) continue;
                    BodyLands(b, now);
                }
                fallHits.Clear();
            }
            // (the hardest first, two a frame)
            for (int k = 0; k < 2 && fallBlows.Count > 0; k++)
            {
                int at = 0;
                for (int i = 1; i < fallBlows.Count; i++) if (fallBlows[i].J > fallBlows[at].J) at = i;
                bodyBlows.Add(fallBlows[at]);
                fallBlows.RemoveAt(at);
            }
            // how fast each of them moves, for what hits next: the fastest of the last quarter second
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var ch = b.Chest?.Body;
                if (ch == null) continue;
                Vector3 v = ch.linearVelocity;
                if (!IsFiniteV(v)) continue;
                int id = b.Id;
                if (!fallStates.TryGetValue(id, out var f) || f.Body != b.Pointer) fallStates[id] = f = new FallState { Body = b.Pointer };
                if (v.sqrMagnitude >= f.Fast.sqrMagnitude || now - f.FastAt > 0.25f || now < f.FastAt) { f.Fast = v; f.FastAt = now; }
            }
            if (fallStates.Count > 200) fallStates.Clear();
            if (fallPartAt.Count > 600) fallPartAt.Clear();
            if (fallParts.Count > 300) fallParts.Clear();
        }
        catch (Exception e)
        {
            fallHits.Clear();
            if (fallErrors++ < 3) { Plugin.L.LogWarning($"Sanguine: hard landings: {(fallErrors == 1 ? e.ToString() : e.Message)}"); return; }
            fallsBroken = true;
            Plugin.L.LogWarning("Sanguine: hard landings left to the game (it failed)");
        }
    }

    private const float HeldMost = 15.5f;                     // (hardness ~0.55: dents, caves in, opens; nothing comes off)
    private void BodyLands(RagdollBody b, float now)
    {
        var parts = b.Parts;
        if (parts == null) return;
        int id = b.Id;
        fallStates.TryGetValue(id, out var f);
        for (int i = 0; i < parts.Count; i++)
        {
            var z = parts[i];
            var rb = z?.Body;
            if (rb == null) continue;
            IntPtr me = rb.Pointer;
            FallHit h = default;
            foreach (var q in fallHits) if (q.Rb == me && q.V > h.V) h = q;
            if (!(h.V > 0f)) continue;
            // (a part of his own, not a floor)
            bool his = false;
            if (h.Other != IntPtr.Zero) for (int k = 0; k < parts.Count && !his; k++) { var w = parts[k]?.Body; his = w != null && w.Pointer == h.Other; }
            if (his) continue;
            var n = Unit(h.N);
            // no faster than he was going that way himself
            float into = f != null && f.Body == b.Pointer && now - f.FastAt < 0.4f ? MathF.Abs(Dot(f.Fast, n)) * 1.15f + 0.5f : 0f;
            float v = Math.Min(h.V, into);
            if (v < FallFrom) { fallNotHisSL++; continue; }
            if (fallPartAt.TryGetValue(me, out var was) && now - was.At < 0.6f && now >= was.At && v < was.V * 1.3f) continue;      // (the same landing)
            fallPartAt[me] = (now, v);
            // (the normal away from what he hit)
            if (Dot((Vector3)rb.worldCenterOfMass - h.P, n) < 0f) n = n * -1f;
            if (now - f.At > 1.5f || now < f.At) { f.TornOff = f.Opened = 0; f.Most = 0f; fallBodiesSL++; }
            f.At = now;
            f.Most = Math.Max(f.Most, v);
            fallPartsSL++;
            fallFastest = Math.Max(fallFastest, v);
            // (151) from a massive height: all of him at once
            if (f.Apart && now - f.ApartAt < 3f && now >= f.ApartAt) continue;
            // (155: swung against something in the player's hands, or pulled through a window: hurt, never torn apart)
            if (HeldLately(b.Pointer, now, 0.35f) && v > HeldMost) { v = HeldMost; heldSparedSL++; }
            float hardness = (v - FallFrom) / FallSpan * (0.5f + 0.5f * FallK) + 0.04f;
            if (!f.Apart && hardness >= FallApartFrom) { BurstApart(b, id, f, h.P, n, Math.Min(hardness, 2f), v, now); continue; }
            PartLands(b, id, z, f, h.P, n, v, now);
        }
    }

    private void PartLands(RagdollBody b, int id, HitZone z, FallState f, Vector3 p, Vector3 n, float v, float now)
    {
        float s = Math.Clamp((v - FallFrom) / FallSpan * (0.5f + 0.5f * FallK) + 0.04f, 0.03f, 2f);
        BodyBlowAt = now;                                                // (the cuts the game books for it are looked for every frame, made small at once)
        var region = RegionOf(z);
        string did;
        if (region == BodyRegion.Head) did = HeadLands(b, id, z, p, n, s, now);
        else if (Trunkish(region)) did = TrunkLands(b, id, z, p, n, s, now);
        else did = LimbLands(b, id, z, f, p, n, s, now);
        if (Settings.DebugLog.Value && fallLogs++ < 120)
            Plugin.L.LogInfo($"Sanguine: body {id} LANDED on his {z.name} at {v:0.0} m/s (as from {v * v / 19.62f:0} m; {(n.y > 0.6f ? "a floor" : n.y < -0.6f ? "a ceiling" : "a wall")}; hardness {s * 100f:0}%): {did}");
    }

    // a pool where it struck, on floors
    private void FallPool(Vector3 p, Vector3 n, float ml, float wide) { if (n.y > 0.6f) Route(p + n * 0.02f, ml, 0f, wide); }

    // sideways out from between him and what he hit: towards the eye if there is one
    private Vector3 FallSide(Vector3 at, Vector3 n)
    {
        Vector3 d = RandomDir();
        try { if (viewCam != null && Rand() < 0.75f) d = Unit((Vector3)viewCam.transform.position - at) + RandomDir() * 0.35f; } catch { }
        d = d - n * Dot(d, n);
        return d.sqrMagnitude > 1e-4f ? Unit(d) : Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
    }

    // ---------------------------------------------------------------- his head
    private string HeadLands(RagdollBody b, int id, HitZone head, Vector3 p, Vector3 n, float s, float now)
    {
        if (!HeadsOn || headsBroken) return "his head: nothing of ours (switched off)";
        var h = HeadOf(id);
        if (h.Off) return "his head is off already";
        HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out _);
        var site = (p - hc).magnitude < 0.22f ? p : hc - n * 0.09f;
        var way = Unit(hc - site);
        float j = 60f + 500f * s, hard = Math.Clamp(0.6f + 0.6f * s, 0.6f, 1.6f);
        h.BlowAt = now;
        string why = fallWhy, more = "";
        if (TeethK > 0f && MouthAt(b, out Vector3 mouth, out Vector3 mf, now) && (site - mouth).magnitude < 0.09f)
        {
            KnockTeeth(b, id, mouth, mf, mf * 0.4f + way * 0.5f, j / 14f, now, "landing on his mouth");
            more = ", teeth knocked out";
        }
        if (rims.Count > 0) BloodyRims(site, j * 0.3f);
        if (s > 0.12f && JawBlow(b, id, site, way, Math.Min(j, 420f), now, out _)) { FallPool(p, n, 12f, 0.05f); return "his jaw torn loose" + more; }

        // what it does to it: 0 dent, 1 caved in, 2 split in two, 3 smashed open, 4 flat
        bool breaks = HeadsK > 0f && !bladeFailed && !tornBroken;
        bool two = breaks && Settings.Gore(Settings.HeadsSplitInTwo) && h.Done == 0 && !h.Jaw && !h.Hinged;
        float r = Rand();
        int does = s < 0.30f ? 0
            : s < 0.60f ? (r < 0.25f ? 0 : r < 0.78f ? 1 : r < 0.90f ? 2 : 3)
            : s < 0.90f ? (r < 0.25f ? 1 : r < 0.55f ? 2 : 3)
            : s < 1.15f ? (r < 0.15f ? 2 : r < 0.75f ? 3 : 4)
            : r < 0.35f ? 3 : 4;
        // (right on the crown there is nothing to press in sideways: it splits, mostly)
        if (does == 1 && Dot(way, up) < -0.75f && Rand() < 0.6f) does = 2;
        if (h.Done > 0 || h.Hinged) { if (s < 0.3f) does = 0; else does = does == 4 ? 4 : 3; }
        if (does == 2 && !two) does = 3;
        if (!breaks && does > 1) does = 1;
        FallPool(p, n, 4f + 45f * s, 0.045f + 0.03f * Math.Min(s, 1f));
        if (does == 4)
        {
            fallFlatSL++;
            BreakHead(b, id, HeadBreak.Burst, hc, n, FallSide(hc, n), hard, why, now, null, true, false, true);
            return "HIS HEAD SPLATTERED FLAT" + more;
        }
        if (does == 3)
        {
            fallSmashSL++;
            // (it bursts out to the side and up, not into the floor)
            var side = Unit(FallSide(hc, n) * 0.85f + n * 0.4f + up * 0.35f);
            var kind = h.Done > 0 || s >= 0.8f ? HeadBreak.Burst : Settings.Gore(Settings.HeadFlower) && Rand() < 0.35f ? HeadBreak.Split : HeadBreak.Blown;
            BreakHead(b, id, kind, hc + up * 0.02f + side * 0.02f, side, Unit(side + n * 0.6f), hard, why, now);
            return $"HIS HEAD SMASHED OPEN ({kind})" + more;
        }
        if (does == 2) { fallSplitSL++; SplitInTwo(b, id, site, way, hard, why, now); return "HIS HEAD SPLITS IN TWO" + more; }
        bool deep = does == 1;
        HeadBlood(site, Unit(FallSide(site, n) + n * 0.5f), 0.9f, (int)(6f + 30f * s), now);
        if (h.Done > 0) return "his broken head: blood" + more;
        if (deep) { h.Crushed++; h.Hurt = Math.Min(0.35f + 0.13f * h.Crushed, 0.85f); }
        else h.Hurt = Math.Min(h.Hurt + 0.5f * s, 0.95f);
        float d = deep ? 0.065f + 0.035f * Math.Min(s, 1f) + 0.012f * Rand() : 0.010f + 0.14f * Math.Min(s, 0.3f);
        bool went = CaveIn(b, id, head, site, way * -1f, d * (0.5f + 0.5f * CaveK), deep ? 0.075f + 0.02f * Math.Min(s, 1f) : 0.036f + 0.05f * Math.Min(s, 0.3f), why);
        if (went && deep) { CrushLook(b, id, site, way * -1f, now); fallCaveSL++; } else if (went) fallDentSL++;
        return (went ? $"his head {(deep ? "CAVED IN" : "dented")} {d * 100f:0.0} cm" : "his head holds (nothing to press in there)") + more;
    }

    // ---------------------------------------------------------------- his chest and belly
    private string TrunkLands(RagdollBody b, int id, HitZone z, Vector3 p, Vector3 n, float s, float now)
    {
        fallTrunkSL++;
        var c = (Vector3)z.Body.worldCenterOfMass;
        fallBlows.Add(new BodyBlow { Zone = z.Pointer, At = p, In = Unit(c - p), J = 50f + 430f * s, Wide = 0.1f, Fall = true });
        FallPool(p, n, 6f + 70f * s * s, 0.07f + 0.04f * Math.Min(s, 1f));
        string said = "crushed in";
        // blood out of his mouth and nose
        if (s > 0.35f && MouthAt(b, out Vector3 mouth, out Vector3 f, now)) HeadBlood(mouth + f * 0.01f, Unit(f + Vector3.up * 0.2f), 0.35f, (int)(6f + 22f * Math.Min(s, 1.2f)), now);
        bool belly = RegionOf(z) == BodyRegion.Pelvis;
        float chance = Math.Clamp((s - (belly ? 0.45f : 0.60f)) / 0.45f, 0f, 1f);
        if (chance > 0f && Rand() < chance) said += FallBurst(b, id, z, p, n, s, true, now);
        return said;
    }

    // it bursts at the side, as under a machine
    private string FallBurst(RagdollBody b, int id, HitZone z, Vector3 p, Vector3 n, float s, bool trunk, float now)
    {
        var key = (id, z.Index);
        if (!fallParts.TryGetValue(key, out var pp) || now - pp.LastAt > 20f) fallParts[key] = pp = new PressPart();
        pp.LastAt = now;
        int was = pp.Bursts;
        PressBursts(b, id, z, pp, Math.Clamp(s * 0.75f, 0.1f, 1f), p, n, now, fallWhy, !trunk || s >= 0.85f);
        if (pp.Bursts == was) return "";
        if (trunk) fallBurstSL++; else fallOpenSL++;
        return trunk ? ", BURST OPEN at the side" : ", TORN OPEN";
    }

    // ---------------------------------------------------------------- arms and legs (hands and feet: the part they hang on)
    private string LimbLands(RagdollBody b, int id, HitZone z, FallState f, Vector3 p, Vector3 n, float s, float now)
    {
        var to = LimbPart(b, z);
        if (to?.Body == null) return "nothing there to break";
        if (tornStates.TryGetValue((id, to.Index), out var st) && st.Done > 0) return "it is torn off already";
        fallLimbSL++;
        FallPool(p, n, 2f + 20f * s * s, 0.035f);
        // it comes off (at most two a landing)
        if (LimbsK > 0f && !limbsBroken && !tornBroken && s >= 0.85f && f.TornOff < 2 && !LimbBusy(id, HumanoidTissue.ChainOf(to), now) && Rand() < (0.12f + 0.45f * (s - 0.85f)) * (0.5f + 0.5f * LimbsK))
        {
            var t = HumanoidTissue.Of(b);
            Vector3 mid = to.Body.worldCenterOfMass, at = to.Pointer == z.Pointer ? p : mid;
            Vector3 rest = t != null ? (Vector3)t.RestPoint(to, at) : default;
            if (t != null && IsFiniteV(rest))
            {
                if (st == null) tornStates[(id, to.Index)] = st = new TornState();
                bool hang = Rand() < 0.5f;
                st.Done = hang ? 1 : 2;
                f.TornOff++;
                limbCutAt[(id, HumanoidTissue.ChainOf(to))] = now;
                limbJobs.Add(new LimbJob { B = b, Zone = to, Id = id, RestY = rest.y, Way = Unit(FallSide(at, n) + n * 0.35f), Hard = Math.Clamp(0.7f + 0.5f * s, 0.7f, 1.6f), Hang = hang, Burst = s > 1.2f, Why = fallWhy, Since = now, Quick = true });
                fallOffSL++;
                return hang ? "TORN OFF but for a strip" : "TORN OFF";
            }
        }
        Vector3 c = to.Body.worldCenterOfMass, hit = to.Pointer == z.Pointer ? p : c - n * 0.04f;
        fallBlows.RemoveAll(q => q.Zone == to.Pointer && q.J <= 45f + 330f * s);
        if (!fallBlows.Exists(q => q.Zone == to.Pointer)) fallBlows.Add(new BodyBlow { Zone = to.Pointer, At = hit, In = n, J = 45f + 330f * s, Wide = 0.06f, Fall = true });
        string said = to.Pointer == z.Pointer ? "crushed flat" : $"his {to.name} crushed flat";
        float chance = Math.Clamp((s - 0.40f) / 0.7f, 0f, 0.75f);
        if (chance > 0f && f.Opened < 3 && Rand() < chance)
        {
            string open = FallBurst(b, id, to, hit, n, s, false, now);
            if (open.Length > 0) { f.Opened++; said += open; }
        }
        return said;
    }

    private void ClearLandings() { ClearBlasts(); fallAparts.Clear(); fallHits.Clear(); fallBlows.Clear(); fallStates.Clear(); fallPartAt.Clear(); fallParts.Clear(); }

    private string LandingStatus()
    {
        string s = FallK <= 0f ? "hard landings: the game's own gore (off)" : fallsBroken ? "hard landings: left to the game (it failed)"
            : $"hard landings {fallBodiesSL} (burst apart by a massive fall {fallApartSL}: arms and legs off {fallApartLimbsSL}, torn in two {fallApartHalvesSL}; parts that struck at over {FallFrom:0} m/s {fallPartsSL}, fastest {fallFastest:0.0} m/s; not his own speed {fallNotHisSL}; heads dented {fallDentSL}, caved in {fallCaveSL}, split {fallSplitSL}, smashed {fallSmashSL}, flat {fallFlatSL}; chest or belly {fallTrunkSL}, burst {fallBurstSL}; arms and legs {fallLimbSL}, torn open {fallOpenSL}, off {fallOffSL}{(GameHooks.LandingHookBroken ? "; THE HOOK FAILED" : "")})";
        fallApartSL = fallApartLimbsSL = fallApartHalvesSL = 0;
        fallBodiesSL = fallPartsSL = fallNotHisSL = fallDentSL = fallCaveSL = fallSplitSL = fallSmashSL = fallFlatSL = fallTrunkSL = fallBurstSL = fallLimbSL = fallOpenSL = fallOffSL = 0;
        fallFastest = 0f;
        return s + "; " + BlastStatus();
    }
}