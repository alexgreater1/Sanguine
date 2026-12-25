using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood in fire (127, owner picked "blood in fire"; setting BloodInFire, 0 = off). The game's fires (FireSource.All: pools of burning
/// fuel, molotovs, the flamethrower's, chambers; lit, not gone cold) and his parts that are burning (HumanoidInjuries.OnFire /
/// flameNow) are heat: up to 8, the nearest, every 0.25 s, sent to the shaders (CarlFlowFire.cginc). In the sim blood there boils
/// off (~0.6 mm a second where hottest, a crust left), cooks (sets at once, dark brown) and, boiled dry, chars black (oxidation past
/// 1). Drawn boiling: bubbles swelling and bursting over it. Steam rises off it (the smoke of FlowCore.BurnFx.cs, kind 3) and it
/// sizzles (Sizzle.cs). Patches under the heat are kept awake (Doze).
/// </summary>
internal sealed partial class FlowCore
{
    private struct HeatSrc { public Vector3 P; public float R, K, D; public bool Part; public IntPtr Of; }
    private readonly List<HeatSrc> heats = new();
    private readonly HashSet<IntPtr> firesLogged = new();
    private readonly Dictionary<IntPtr, float> sizzleNext = new();
    private AudioClip[] sizzles;
    private float heatLookAt = -9f, steamDue;
    private bool heatSet, fireBloodBroken, sizzleBroken;
    private int heatFiresMost, heatPartsMost, heatTilesSinceLog, steamSinceLog, sizzlesSinceLog, fireLookErrors;
    private float heatHottestSinceLog;

    private static float FireBloodK => Math.Clamp(Settings.Blood(Settings.BloodInFire), 0f, 2f);

    private void UpdateFireBlood(float dt, float now)
    {
        if (fireBloodBroken || FireBloodK <= 0f) { if (heatSet) { Shader.SetGlobalVector(Id("_CFHeatK"), default(UnityEngine.Vector4)); heatSet = false; } heats.Clear(); return; }
        try
        {
            if (now - heatLookAt > 0.25f) { heatLookAt = now; FindHeat(); StirHeated(now); }
            SetHeat();
            if (dt > 0f && heats.Count > 0) SteamAndSizzle(dt, now);
        }
        catch (Exception e)
        {
            fireBloodBroken = true;
            heats.Clear();
            Shader.SetGlobalVector(Id("_CFHeatK"), default(UnityEngine.Vector4));
            Plugin.L.LogWarning($"Sanguine: blood in fire switched off: {e}");
        }
    }

    private void FindHeat()
    {
        heats.Clear();
        if (!CameraPos(out Vector3 cam)) return;
        int fires = 0, parts = 0;
        // the game's fires
        try
        {
            var all = FireSource.All;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var f = all[i];
                if (f == null || f.WasCollected || !f.Lit || f.Cold919) continue;
                Vector3 p = (Vector3)f.transform.position;
                float r = f.Radius;
                if (f.Chamber)
                {
                    Vector3 half = (Vector3)f.Half;
                    p.y -= half.y;
                    r = Math.Max(half.x, half.z) + 0.1f;
                }
                if (!float.IsFinite(r) || r <= 0f) r = 0.5f;
                r = Math.Clamp(r, 0.15f, 4f);
                float lvl = f.Level, k = 1f;
                if (lvl > 0f && lvl < 1.5f) k = Math.Clamp(0.35f + lvl, 0.35f, 1f);
                float d = (p - cam).magnitude - r;
                if (d > 40f) continue;
                heats.Add(new HeatSrc { P = p, R = r, K = k, D = d, Of = f.Pointer });
                fires++;
                if (Settings.DebugLog.Value && firesLogged.Count < 12 && firesLogged.Add(f.Pointer))
                    Plugin.L.LogInfo($"Sanguine: fire '{f.name}' at {p.x:0.00} {p.y:0.00} {p.z:0.00}: radius {f.Radius:0.00} m, height {f.Height:0.00}, intensity {f.Intensity:0.##}, level {f.Level:0.##}, life {f.Life:0.#} s, age {f.Age:0.#} s{(f.Gas ? ", gas" : "")}{(f.Chamber ? ", a chamber" : "")}{(f.Floating ? ", floating" : "")}, spots {f.SpotCount} -> heat for blood {r:0.00} m round it at {k:0.##}");
            }
        }
        catch (Exception e) { if (++fireLookErrors <= 2) Plugin.L.LogWarning($"Sanguine: the game's fires can't be read for blood in fire: {e.Message}"); }
        // (146) the steel works' molten metal and furnace pot
        try { int before = heats.Count; FactoryHeats(cam); HospitalHeats(cam); SnowHeats(cam); fires += heats.Count - before; } catch { }
        // his parts that are burning
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> on = null, flame = null;
            try { var inj = b.Injuries; if (inj == null) continue; on = inj.OnFire; flame = inj.flameNow; } catch { continue; }
            var ps = b.Parts;
            for (int i = 0; ps != null && i < ps.Count; i++)
            {
                float fl = 0f;
                if (on != null && i < on.Length && on[i] > 0f) fl = 0.6f;
                if (flame != null && i < flame.Length) fl = Math.Max(fl, Math.Min(1f, flame[i] * 2f));
                if (fl < 0.05f) continue;
                var z = ps[i];
                if (z == null || z.Body == null) continue;
                Vector3 p = (Vector3)z.Body.worldCenterOfMass;
                float d = (p - cam).magnitude - 0.3f;
                if (d > 30f) continue;
                heats.Add(new HeatSrc { P = p, R = 0.3f, K = 0.5f + 0.5f * fl, D = d, Part = true, Of = z.Pointer });
                parts++;
            }
        }
        heatFiresMost = Math.Max(heatFiresMost, fires);
        heatPartsMost = Math.Max(heatPartsMost, parts);
        if (heats.Count > 8) heats.Sort((a, c) => a.D.CompareTo(c.D));
        if (heats.Count > 8) heats.RemoveRange(8, heats.Count - 8);
        foreach (var h in heats) heatHottestSinceLog = Math.Max(heatHottestSinceLog, h.K);
    }

    // patches under the heat: kept awake (a sleeping one isn't simulated)
    private void StirHeated(float now)
    {
        foreach (var h in heats)
        {
            int x0 = Cell(h.P.x - h.R), x1 = Cell(h.P.x + h.R), z0 = Cell(h.P.z - h.R), z1 = Cell(h.P.z + h.R);
            for (int ix = x0; ix <= x1; ix++)
                for (int iz = z0; iz <= z1; iz++)
                {
                    var t = FindNear(ix, iz, h.P.y, 0.8f, CarrierAt(h.P));
                    if (t == null || !t.Ready || t.IsWall) continue;
                    t.Heated = true;                       // (128) its charred crust breaks under feet however long it has been dry
                    if (t.MaxDepth <= 0f && now - t.LastWet > 5f) continue;
                    Stir(t, now);
                    heatTilesSinceLog++;
                }
        }
    }

    private void SetHeat()
    {
        int n = heats.Count;
        Shader.SetGlobalVector(Id("_CFHeatK"), new UnityEngine.Vector4(n, FireBloodK, 0f, 0f));
        heatSet = true;
        if (n == 0) return;
        var s = new float[8];
        for (int i = 0; i < n; i++)
        {
            var h = heats[i];
            Shader.SetGlobalVector(Id(HeatName(i)), new UnityEngine.Vector4(h.P.x, h.P.y, h.P.z, h.R));
            s[i] = h.K;
        }
        Shader.SetGlobalVector(Id("_CFHeatS0"), new UnityEngine.Vector4(s[0], s[1], s[2], s[3]));
        Shader.SetGlobalVector(Id("_CFHeatS1"), new UnityEngine.Vector4(s[4], s[5], s[6], s[7]));
    }
    private static readonly string[] heatNames = { "_CFHeat0", "_CFHeat1", "_CFHeat2", "_CFHeat3", "_CFHeat4", "_CFHeat5", "_CFHeat6", "_CFHeat7" };
    private static string HeatName(int i) => heatNames[i];

    // steam off wet blood in the heat, and its sizzle
    private void SteamAndSizzle(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) return;
        float k = FireBloodK;
        foreach (var h in heats)
        {
            if (h.D > 25f) continue;
            // how wet it is under it: a few looks at the wetness map
            float wet = 0f;
            Vector3 at = h.P;
            for (int j = 0; j < 3; j++)
            {
                float a = Rand() * 6.283f, rr = h.R * 0.7f * MathF.Sqrt(Rand());
                var q = h.P + new Vector3(MathF.Cos(a) * rr, 0f, MathF.Sin(a) * rr);
                var t = FindNear(Cell(q.x), Cell(q.z), h.P.y, 0.8f, CarrierAt(h.P));
                if (t == null || !t.Ready || t.IsWall) continue;
                float w = WetAt(t, q);
                if (w > wet) { wet = w; at = new Vector3(q.x, t.BaseY, q.z); }
            }
            if (wet < 0.0001f) continue;
            float wk = Math.Min(1f, wet / 0.001f) * h.K * k;
            // steam: a puff where it is wettest, ~12 a second at full
            steamDue += dt * 12f * wk;
            while (steamDue >= 1f)
            {
                steamDue -= 1f;
                float floorY = at.y;
                var t = FindNear(Cell(at.x), Cell(at.z), h.P.y, 0.8f, CarrierAt(h.P));
                if (t != null) floorY = BedHeightAt(t, at, floorY);
                if (SteamPuff(new Vector3(at.x + (Rand() - 0.5f) * 0.06f, floorY + 0.01f, at.z + (Rand() - 0.5f) * 0.06f), 0.02f + 0.03f * Rand())) steamSinceLog++;
            }
            // the sizzle: one clip at a time per heat source
            if (!sizzleNext.TryGetValue(h.Of, out float next) || now >= next)
            {
                sizzleNext[h.Of] = now + 1.1f + 0.5f * Rand();
                if ((at - cam).magnitude < 18f) SizzleSound(at, Math.Clamp(0.15f + 0.45f * wk, 0.1f, 0.6f));
            }
        }
        if (sizzleNext.Count > 64) sizzleNext.Clear();
    }

    // the floor's height under a point of a floor patch (its bed), or `or` if not known
    private float BedHeightAt(Tile t, Vector3 p, float or) => float.IsFinite(t.BaseY) ? t.BaseY : or;

    private void SizzleSound(Vector3 p, float vol)
    {
        if (sizzleBroken) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            sizzles ??= new AudioClip[Sizzle.Count];
            int i = rng.Next(Sizzle.Count);
            if (sizzles[i] == null)
            {
                var d = Sizzle.Make(i);
                var clip = AudioClip.Create("Sanguine sizzle " + i, d.Length, 1, Sizzle.Rate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(d), 0);
                sizzles[i] = clip;
            }
            PlayHeard(fx, sizzles[i], p, vol * 0.22f, 0.9f + 0.2f * Rand(), 8f);   // (128) about half as loud (owner: a bit too loud)
            sizzlesSinceLog++;
        }
        catch (Exception e)
        {
            sizzleBroken = true;
            Plugin.L.LogWarning($"Sanguine: boiling blood is silent in this game build: {e.Message}");
        }
    }

    private string FireBloodStatus()
    {
        string s = fireBloodBroken ? "blood in fire broken" : FireBloodK <= 0f ? "blood in fire off"
            : $"blood in fire: heat on it now {heats.Count} (most fires {heatFiresMost}, burning parts of bodies {heatPartsMost}, hottest {heatHottestSinceLog:0.##}), patches kept awake under it {heatTilesSinceLog}x, steam puffs {steamSinceLog}, sizzles heard {sizzlesSinceLog}, blood on feet / smears rubbed off on charred crust instead of laid red {charRubbed}x ({charRubbedMl:0.#} ml)";
        heatFiresMost = heatPartsMost = heatTilesSinceLog = steamSinceLog = sizzlesSinceLog = 0;
        heatHottestSinceLog = 0f;
        charRubbed = 0; charRubbedMl = 0f;
        return s;
    }
}
