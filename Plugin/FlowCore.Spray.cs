using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// What a shotgun or a blast throws out of a body (0.6.4). The game sprays each pellet like a small bullet, and
/// Sanguine's own limits for repeated shots took ten pellets for ten shots, so the biggest wounds sprayed least.
/// Now a hit that tears out a lot at once over several wounds (the same look at the craters the flesh chunks use:
/// a pistol takes ~8 cc, a rifle ~40, a shotgun 200-1100) bursts: heavy drops and fine spray back out of the
/// entries and, farther and harder, out of the exits (the game's droplets, so they fly, land and run like any
/// other blood), a cloud of mist that hangs for a moment, and specks on whatever is near.
/// </summary>
internal sealed partial class FlowCore
{
    private struct Haze { public Vector3 P, V, N; public float Born, Life, Size, Grow, Far, Dens, Seed; public bool Hits; }
    // only a shotgun's shot or an explosion bursts like this (owner: a head cut open with a blade misted too)
    internal static float PelletsHitAt = -10f, ExplodedAt = -10f;
    // a round (or arrow) hit that body now; the game books a blade's stab the same way, that one doesn't count
    private static readonly Dictionary<IntPtr, float> roundAt = new();
    internal static int StabFrame = -1, StabHook;
    internal static float LastStabAt = -99f;                 // (92) when a blade last went in point first (a stab, not a slash)
    internal static void NoteRound(IntPtr body)
    {
        if (StabFrame == Time.frameCount) return;
        if (roundAt.Count > 200) roundAt.Clear();
        if (body != IntPtr.Zero) roundAt[body] = Time.time;
        if (gunPellets >= 4) PelletsHitAt = Time.time;
    }
    private int hazeSpecksSinceLog;
    private readonly List<Haze> haze = new();
    private struct LateMist { public MistShot M; public float At; }
    private readonly List<LateMist> lateMists = new();
    private const int MaxHaze = 260;
    private float blastTokens = 420f, blastRefillAt, pelletsReadAt;
    private static int gunPellets = 1;                         // of the player's gun (a shotgun's shot is one shot)
    private int blastSpraysSinceLog, blastDropsSinceLog, blastDropsRefused, hazeMost, blastsLogged;

    private static float BlastSprayK => Math.Clamp(Settings.Blood(Settings.BlastSpray), 0f, 4f);

    // one look's new wounds of one body (burstBuf)
    private void BlastSpray(int body, float cc, float now)
    {
        float k = BlastSprayK;
        if (k <= 0f || cc < 90f || burstBuf.Count < 3) return;
        if (!(now - PelletsHitAt < 0.5f && now >= PelletsHitAt) && !(now - ExplodedAt < 0.8f && now >= ExplodedAt)) return;
        float s = Math.Clamp(MathF.Sqrt(cc / 300f), 0.5f, 1.5f);
        Vector3 inP = default, inN = default, outP = default, outD = default;
        float ins = 0f, outs = 0f;
        foreach (var w in burstBuf)
        {
            if (w.Exit) { outP += w.P * w.Cc; outD += (w.N - w.In) * w.Cc; outs += w.Cc; }
            else { inP += w.P * w.Cc; inN += w.N * w.Cc; ins += w.Cc; }
        }
        if (now > blastRefillAt) { blastTokens = Math.Min(420f, blastTokens + (now - blastRefillAt) * 170f); blastRefillAt = now; }
        int want = (int)(150f * s * k), drops = (int)Math.Min(want, blastTokens), thrown = 0;
        blastTokens -= drops;
        float share = want > 0 ? drops / (float)want : 0f;         // shot after shot: less of it
        for (int i = 0; i < drops; i++)
        {
            // out of the wounds, the bigger the likelier; most of it on with the shot where it went through
            bool exit = outs > 0f && (ins <= 0f || Rand() < 0.62f);
            float pick = Rand() * (exit ? outs : ins);
            var w = burstBuf[0];
            foreach (var q in burstBuf) { if (q.Exit != exit) continue; w = q; pick -= q.Cc; if (pick <= 0f) break; }
            var aim = exit ? Unit(w.N * 0.6f - w.In) : w.N;
            var dir = Unit(aim + RandomDir() * (0.2f + 0.75f * Rand()));
            if (Dot(dir, w.N) < 0.05f) dir = Unit(dir + w.N * (0.3f - Dot(dir, w.N)));
            float f = Rand(), q2 = Rand(), d, ml, speed;
            BloodDroplets.Kind kind;
            if (f < 0.66f) { kind = BloodDroplets.Kind.Spray; d = 0.0012f + 0.0014f * Rand(); ml = 0.012f + 0.035f * Rand(); speed = 2.5f + 8f * q2; }
            else if (f < 0.93f) { kind = BloodDroplets.Kind.Spurt; d = 0.0024f + 0.0022f * Rand(); ml = 0.08f + 0.22f * Rand(); speed = 1.8f + 5.5f * q2; }
            else { kind = BloodDroplets.Kind.Spurt; d = 0.0045f + 0.0025f * Rand(); ml = 0.35f + 0.5f * Rand(); speed = 1.2f + 3.5f * q2; }
            if (exit) speed *= 1.35f;
            var v = dir * speed;
            v.y += 0.3f + 1.3f * Rand();
            var at = w.P + w.N * 0.03f + RandomDir() * 0.015f;
            // (a source of its own each: or neighbours were strung together as a stream)
            blastSource = (blastSource + 1) & 0xFFFFF;
            if (Droplets.Launch(at, v, d, kind, ml, 0x3E000000 + blastSource)) { TrackDrop(at, v, ml); thrown++; }
            else blastDropsRefused++;
        }
        blastDropsSinceLog += thrown;
        if (ins > 0f) Cloud(inP / ins, Unit(inN), (outs > 0f ? 3.5f : 5.5f) * s * k, 1f, share, now);
        if (outs > 0f) Cloud(outP / outs, Unit(outD), 6f * s * k, 1.5f, share, now);
        blastSpraysSinceLog++;
        if (Settings.DebugLog.Value && blastsLogged < 8)
        {
            blastsLogged++;
            Plugin.L.LogInfo($"Sanguine: blast spray out of body {body}: {cc:0} cc over {burstBuf.Count} wounds (exits {outs:0} cc) -> {thrown} of {want} drops, {haze.Count} mist puffs");
        }
    }
    private int blastSource;

    // the mist: a few puffs of specks that slow down, spread and sink, each leaving its specks where it ends
    // up (owner: it hung about in clouds and nothing got bloody from it)
    private void Cloud(Vector3 at, Vector3 dir, float puffs, float hard, float share, float now)
    {
        int n = (int)(puffs * (0.4f + 0.6f * share) + Rand());
        for (int i = 0; i < n && haze.Count < MaxHaze; i++)
        {
            var d = Unit(dir + RandomDir() * 0.6f);
            float far = 4f;
            bool hits = Physics.Raycast(at + dir * 0.03f, d, out RaycastHit hit, far, SurfacesMask(), QueryTriggerInteraction.Ignore);
            Vector3 hn = default;
            if (hits) { far = hit.distance; hn = hit.normal; hits = WallSurfaceOk(hit.collider); }
            haze.Add(new Haze
            {
                P = at + dir * 0.04f + RandomDir() * 0.02f, V = d * ((1.5f + 6f * Rand()) * hard), Far = far, Hits = hits, N = hn, Born = now,
                Life = 0.3f + 0.35f * Rand(), Size = 0.03f + 0.04f * Rand(), Grow = 0.14f + 0.2f * Rand(), Dens = 0.014f + 0.024f * Rand(), Seed = Rand()
            });
        }
        if (haze.Count > hazeMost) hazeMost = haze.Count;
        if (lateMists.Count < 16 && share > 0.15f)
            lateMists.Add(new LateMist { At = now + 0.07f, M = new MistShot { Origin = at + dir * 0.03f, Axis = dir, Spread = 0.75f, Reach = 2.2f * hard, Blast = (int)(26f * hard * share * BlastSprayK) } });
    }

    private void UpdateSpray(float dt, float now)
    {
        if (now >= pelletsReadAt || now < pelletsReadAt - 1f)
        {
            pelletsReadAt = now + 0.3f;
            int n = 1;
            try { var w = GunInHand(); if (w != null) n = Math.Max(1, w.Pellets); }
            catch { /* no gun */ }
            gunPellets = n;
        }
        for (int i = lateMists.Count - 1; i >= 0; i--)
        {
            if (now < lateMists[i].At) continue;
            var m = lateMists[i].M;
            lateMists.RemoveAt(i);
            if (AllBloodActive) SprayMist(m);
        }
        if (dt <= 1e-5f) return;
        float slow = MathF.Exp(-3.2f * dt);
        for (int i = haze.Count - 1; i >= 0; i--)
        {
            var h = haze[i];
            if (now - h.Born > h.Life || now < h.Born - 1f)
            {
                SettleHaze(h);
                haze[i] = haze[haze.Count - 1];
                haze.RemoveAt(haze.Count - 1);
                continue;
            }
            h.V = h.V * slow;
            h.V.y -= 1.6f * dt;
            float go = h.V.magnitude * dt;
            h.Far -= go;
            if (h.Far > 0.03f) h.P += h.V * dt;
            else if (h.Hits) { SettleHaze(h); h.Hits = false; h.Far = -1f; h.Life = Math.Min(h.Life, now - h.Born + 0.12f); h.V = h.N * 0.2f; }
            haze[i] = h;
        }
    }

    // what a puff carried: on the wall it ran into, else on the floor below where it thinned out
    private void SettleHaze(Haze h)
    {
        if (h.Far <= -1f || !AllBloodActive) return;                  // (laid already)
        var n = h.N;
        var at = h.P;
        if (!h.Hits || h.Far > 0.06f)
        {
            if (!Physics.Raycast(h.P, new UnityEngine.Vector3(0f, -1f, 0f), out RaycastHit hit, 4f, SurfacesMask(), QueryTriggerInteraction.Ignore) || !WallSurfaceOk(hit.collider)) return;
            at = hit.point;
            n = hit.normal;
        }
        else at = h.P + Unit(h.V) * Math.Max(h.Far, 0f);
        var a = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        var b = Cross(n, a);
        int m = 5 + rng.Next(6);
        float wide = h.Size + h.Grow * 0.6f;
        for (int i = 0; i < m; i++)
        {
            float t = 6.2832f * Rand(), r = wide * MathF.Sqrt(Rand()), big = Rand();
            RouteSpeck(at + a * (r * MathF.Cos(t)) + b * (r * MathF.Sin(t)), n, 0.008f + 0.045f * big * big * big);
            hazeSpecksSinceLog++;
        }
    }

    // in the drop mesh: uv2.x 3..4 = mist (the rest of it: its seed), uv2.y = how many specks
    private int AddHaze(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        float now = Time.time;
        for (int i = 0; i < haze.Count && drawn < dropCap; i++)
        {
            var h = haze[i];
            var to = cam - h.P;
            float dist = to.magnitude;
            if (dist < 0.25f || dist > 30f) continue;
            float t = Math.Clamp((now - h.Born) / h.Life, 0f, 1f), half = h.Size + h.Grow * (1f - (1f - t) * (1f - t)) * 0.6f;
            float dens = h.Dens * Math.Min(1f, (1f - t) * 1.6f);
            var nrm = to / dist;
            var a = Unit(Vector3.Cross(nrm, Vector3.up) + new Vector3(1e-4f, 0f, 0f));
            var b = Cross(nrm, a);
            float ox = 3.02f + 0.9f * h.Seed;
            int o = drawn * 4;
            SetDropVertex(o,     h.P, a, b, -half, -half, nrm, -half, -half, ox, dens);
            SetDropVertex(o + 1, h.P, a, b,  half, -half, nrm,  half, -half, ox, dens);
            SetDropVertex(o + 2, h.P, a, b,  half,  half, nrm,  half,  half, ox, dens);
            SetDropVertex(o + 3, h.P, a, b, -half,  half, nrm, -half,  half, ox, dens);
            lx = Math.Min(lx, h.P.x - half); ly = Math.Min(ly, h.P.y - half); lz = Math.Min(lz, h.P.z - half);
            hx = Math.Max(hx, h.P.x + half); hy = Math.Max(hy, h.P.y + half); hz = Math.Max(hz, h.P.z + half);
            drawn++;
        }
        return drawn;
    }

    private void ClearSpray() { haze.Clear(); lateMists.Clear(); ClearChoke(); ClearSucking(); }

    private string SprayStatus()
    {
        string s = $"blast sprays {blastSpraysSinceLog} (drops {blastDropsSinceLog}, refused by the game {blastDropsRefused}, most mist puffs {hazeMost}, specks they left {hazeSpecksSinceLog}, gun pellets {gunPellets})";
        blastSpraysSinceLog = blastDropsSinceLog = blastDropsRefused = hazeMost = hazeSpecksSinceLog = 0;
        return s;
    }
}