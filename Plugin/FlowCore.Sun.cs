using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

// 96: how much of the sun reaches a wound of ours. What draws after queue 2500 (a hole's skin and pit, the sheets of caved heads,
// gashes and the jaw's gap, organs in holes: they must come after the game's insides) gets no shadow from Unity, and the shadow map
// can't be read then either (bench TempOpen.LipLight: past 2500 it read 0.29 in sun and shade alike; Unity's own at 2450 read 1 and 0).
// So where the sun can't reach him (indoors, under a roof) our skin round a hole was sunlit while his own beside it wasn't: a pale
// ring (owner: "the outlines are still visible", most in dark rooms; capture 20261217-211936: 200-227 against his 120-150 all round).
// Now 5 rays from each wound of ours towards the sun (the brightest directional light, when it casts shadows), about 4 times a
// second; the share that gets through goes to the shaders as _CFSunVis (CarlFlowRoom.cginc SunShadow), eased over ~0.15 s.
// Not for heads' torn rims or limb ends (queue < 2500: Unity shadows them itself).
internal sealed partial class FlowCore
{
    private Light sunLight;
    private IntPtr sunPtr;
    private float sunFindAt, sunStrength = 1f;
    private bool sunCasts;
    private Vector3 toSun = new Vector3(0f, 1f, 0f);
    private string sunName = "none", sunWhyNot = "no directional light";
    private int sunRaysSinceLog, sunLooksSinceLog, sunLogs;
    private float sunLeastSinceLog = 1f;
    // (not TransparentFX, Ignore Raycast (our own bumps and jaw boxes are there), Water, UI)
    private const int SunMask = ~((1 << 1) | (1 << 2) | (1 << 4) | (1 << 5));

    // once a frame: which light is the sun, and whether it casts shadows now
    private void UpdateSun(float now)
    {
        if (now >= sunFindAt || now < sunFindAt - 3f)
        {
            sunFindAt = now + 2f;
            FindSun();
        }
        sunCasts = false;
        try
        {
            if (sunLight == null || sunLight.WasCollected) { sunWhyNot = "no directional light"; return; }
            if (!sunLight.isActiveAndEnabled) { sunWhyNot = "switched off"; return; }
            if (sunLight.shadows == LightShadows.None) { sunWhyNot = "casts no shadows"; return; }
            if (QualitySettings.shadows == ShadowQuality.Disable || QualitySettings.shadowDistance <= 0f) { sunWhyNot = "shadows off in the settings"; return; }
            // (Light.shadowStrength is stripped in the game: calling it kills it. Taken as 1, Unity's default)
            sunStrength = 1f;
            Vector3 f = sunLight.transform.forward;
            if (!IsFiniteV(f) || f.sqrMagnitude < 1e-6f) { sunWhyNot = "no way"; return; }
            toSun = Unit(f * -1f);
            sunCasts = true;
        }
        catch (Exception e) { sunCasts = false; sunWhyNot = "not read: " + e.Message; }
    }

    private void FindSun()
    {
        Light best = null;
        float most = 0f;
        try
        {
            Il2CppReferenceArray<UnityEngine.Object> all = null;
            try { all = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Light>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
            if (all == null) all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Light>());
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var l = new Light(all[i].Pointer);
                if (l.type != LightType.Directional || !l.isActiveAndEnabled) continue;
                var c = l.color;
                float w = l.intensity * (0.3f * c.r + 0.59f * c.g + 0.11f * c.b);
                if (w > most) { most = w; best = l; }
            }
        }
        catch { }
        IntPtr p = best != null ? best.Pointer : IntPtr.Zero;
        if (p == sunPtr) return;
        sunPtr = p;
        sunLight = best;
        try { sunName = best != null ? best.name : "none"; } catch { sunName = "?"; }
        if (Settings.DebugLog.Value && sunLogs < 12)
        {
            sunLogs++;
            string how = "";
            try { if (best != null) how = $" (intensity {best.intensity:0.00}, shadows {best.shadows}; shadows in the settings {QualitySettings.shadows}, out to {QualitySettings.shadowDistance:0} m)"; } catch { }
            Plugin.L.LogInfo($"Sanguine: the sun for our wounds' shade is '{sunName}'{how}");
        }
    }

    // how much of the sun reaches it (0..1), by rays from just off it towards the sun
    private float SunReaching(TornRim r)
    {
        if (!sunCasts || r.Bone == null) return 1f;
        try { return SunReaching(r.Bone.TransformPoint(r.At), Unit(r.Bone.TransformDirection(r.Out)), r.Deep); }
        catch { return 1f; }
    }

    // (also for the game's own bullet holes that suck air: FlowCore.Sucking.cs)
    private float SunReaching(Vector3 mid, Vector3 o, float deep)
    {
        if (!sunCasts) return 1f;
        try
        {
            if (!IsFiniteV(mid) || !IsFiniteV(o)) return 1f;
            // (no shadow is drawn that far from the eye: none on his skin either)
            float near = 1f;
            if (viewCam != null)
            {
                float d = (mid - (Vector3)viewCam.transform.position).magnitude, sd = QualitySettings.shadowDistance;
                near = Math.Clamp((sd - d) / Math.Max(0.1f * sd, 0.5f), 0f, 1f);
            }
            if (near <= 0f) return 1f;
            // (from out of the hole: its middle lies down in him)
            Vector3 from = mid + o * (Math.Clamp(deep, 0f, 0.15f) + 0.04f);
            Vector3 t1 = Unit(Cross(o, MathF.Abs(o.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f))), t2 = Cross(o, t1);
            // (97: bodies' colliders stand well out of their skin (his chest's box is 44 x 60 x 59 cm): rays from a hole hit his own and
            // put it in the dark while his skin beside it was sunlit: a black ring, owner. Bodies only count from 35 cm along the ray on:
            // a limb or another body over him still shades it; the player never does)
            int bl = BloodDroplets.BodyLayer, pl = BloodDroplets.PlayerLayer;
            int scenery = SunMask, bodies = 0;
            if (bl > 0) { scenery &= ~(1 << bl); bodies = (1 << bl) & SunMask; }
            if (pl > 0) scenery &= ~(1 << pl);
            int lit = 0;
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = from;
                if (i == 1) p += t1 * 0.04f; else if (i == 2) p -= t1 * 0.04f; else if (i == 3) p += t2 * 0.04f; else if (i == 4) p -= t2 * 0.04f;
                sunRaysSinceLog++;
                if (Physics.Raycast(p, toSun, out RaycastHit _, 80f, scenery, QueryTriggerInteraction.Ignore)) continue;
                if (bodies != 0 && Physics.Raycast(p + toSun * 0.35f, toSun, out RaycastHit _, 80f, bodies, QueryTriggerInteraction.Ignore)) continue;
                lit++;
            }
            float vis = 1f - sunStrength * (1f - lit / 5f);
            return 1f - near * (1f - vis);
        }
        catch { return 1f; }
    }

    // each frame for a wound of ours: looked at again now and then, eased, and shown when it changed (RimBlock)
    private void StepSun(TornRim r, float dt, float now)
    {
        if (!r.Wound || r.Burn) return;                      // (103: burnt skin draws at 2460, where Unity shades it itself)
        // (98: Unity's own shadow on his skin round it, when the sun probes read it: FlowCore.SunProbe.cs)
        if (r.ProbeAt > 0f && now - r.ProbeAt < 1f) { r.SunWant = r.ProbeSun; sunLeastSinceLog = Math.Min(sunLeastSinceLog, r.SunWant); }
        else if (SunProbesWork(now)) { }                     // (out of view or hidden now: as it was)
        else if (now >= r.SunAt || now < r.SunAt - 1f)
        {
            r.SunAt = now + 0.22f + 0.06f * Rand();
            float was = r.SunWant;
            r.SunWant = SunReaching(r);
            sunLooksSinceLog++;
            sunLeastSinceLog = Math.Min(sunLeastSinceLog, r.SunWant);
            if (Settings.DebugLog.Value && sunLogs < 24 && MathF.Abs(was - r.SunWant) > 0.3f)
            {
                sunLogs++;
                Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {(r.Zone != null ? r.Zone.name : "wound")} ({(r.Burn ? "burnt skin" : r.Caved ? r.Gash ? "gash" : r.JawGap ? "jaw's gap" : "caved in" : r.Exit ? "exit" : "hole")}): the sun ('{sunName}') reaches {r.SunWant * 100f:0}% of it");
            }
        }
        float k = 1f - MathF.Exp(-Math.Max(dt, 0f) / 0.6f);      // (117: 0.15 s let every change in the reading show as a blink)
        r.Sun += (r.SunWant - r.Sun) * k;
        if (MathF.Abs(r.SunWant - r.Sun) < 0.01f) r.Sun = r.SunWant;
        if (MathF.Abs(r.Sun - r.SunShown) > 0.01f || (r.Sun == r.SunWant && r.SunShown != r.SunWant)) r.Redo = true;
    }

    // (RimBlock: into tornBlock, which its pit gets too)
    private Vector4 SunVisOf(TornRim r)
    {
        if (!r.Wound || r.Burn) return default;
        if (r.SunShown < 0f && r.SunAt == 0f)
        {
            // (the first time: at once, not eased from the full sun; another wound of his the probes have read, else the rays)
            float guess = -1f, now = Time.time;
            if (SunProbesWork(now)) foreach (var q in rims) if (q != r && q.Id == r.Id && q.Wound && now - q.ProbeAt < 1f) { guess = q.ProbeSun; break; }
            r.SunWant = r.Sun = guess >= 0f ? guess : SunReaching(r);
            r.SunAt = Time.time + 0.22f;
        }
        r.SunShown = r.Sun;
        return new Vector4(r.Sun, 1f, 0f, 0f);
    }

    private string SunStatus()
    {
        string s = $"sun on our wounds: '{sunName}' {(sunCasts ? "casting shadows" : $"not used ({sunWhyNot})")}, looked at {sunLooksSinceLog}x ({sunRaysSinceLog} rays), least of it reaching one {sunLeastSinceLog * 100f:0}%";
        sunLooksSinceLog = sunRaysSinceLog = 0;
        sunLeastSinceLog = 1f;
        return s + "; " + SunProbeStatus();
    }
}
