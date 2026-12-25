using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (173) The operating room's lights switched off and on (owner: "maybe you could turn the lights off in the operating room"): the switch by its door ("Touch Theatre
/// lights"), the LIGHTS tile of the surgeon's screen, L while working its arm by hand.
/// Nearly all the room's light is baked into the map: dark, its things get copies of their materials that draw a small share of it (the light panels' glow out), CARLs
/// there the map's second set of light probes ("ProbesDark": the same but for this room), our gore as little light (OurMaps.GoreAirOver). What stays: the lamp over the
/// table (a live one, with shadows), and small lamps that only burn now ("Theatre dark": the screen's glow, the X-ray boxes', light in through the door).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class DarkRend { public MeshRenderer R; public Il2CppReferenceArray<Material> Lit, Dark; }
    private sealed class DarkMat { public Material M; public float Boost, Gain; public Color Amb, Glow; public bool Lamp; }
    private readonly List<DarkRend> dkRends = new();
    private readonly List<DarkMat> dkMats = new();
    private readonly List<ReflectionProbe> dkProbes = new();
    private static IntPtr setProbeK;
    private static bool setProbeLooked;
    // (ReflectionProbe.intensity is stripped from the game's managed side: the engine's own function, where it has it)
    private unsafe void ProbeLight(float k)
    {
        if (!setProbeLooked) { setProbeLooked = true; try { setProbeK = IL2CPP.il2cpp_resolve_icall("UnityEngine.ReflectionProbe::set_intensity_Injected"); } catch { } }
        if (setProbeK == IntPtr.Zero) return;
        foreach (var p in dkProbes) if (p != null && !p.WasCollected && p.GetCachedPtr() is var at && at != IntPtr.Zero) ((delegate* unmanaged[Cdecl]<IntPtr, float, void>)setProbeK)(at, MapProbeK * k);
    }
    private const float MapProbeK = 0.5f;                     // (as the map sets them: MapBake.Probes(K, 0.5f) in Morgue.cs)
    private Transform dkLamps;
    private Vector3 dkMin, dkMax;
    private bool dkRoom, dkOn, dkAsDark, dkBroken, dkLampsOn, dkInside;
    private float dkAt = -99f, dkShown = 1f;
    private int dkSwitched;
    private static readonly int DkBoost = Shader.PropertyToID("_MapBoost"), DkGain = Shader.PropertyToID("_ProbeGain"), DkAmb = Shader.PropertyToID("_Ambient"), DkGlow = Shader.PropertyToID("_EmissionColor");
    private const float DkK = 0.10f;

    private string SetupLights()
    {
        dkRoom = dkOn = dkAsDark = dkLampsOn = dkInside = false; dkShown = 1f;
        dkLamps = HpAt("Theatre dark");
        try
        {
            var cl = hpRoot.Find("Cells");
            for (int i = 0; cl != null && i < cl.childCount; i++)
            {
                var s = (cl.GetChild(i).name ?? "").Split('|');
                if (s.Length < 2 || s[0] != "Theatre up") continue;
                var q = s[1].Split(' ');
                float F(int k) => float.Parse(q[k], CultureInfo.InvariantCulture);
                var o = (Vector3)hpRoot.position;
                dkMin = o + new Vector3(F(0), F(1), F(2)); dkMax = o + new Vector3(F(3), F(4), F(5));
                dkRoom = true;
            }
        }
        catch (Exception e) { dkRoom = false; HpSay($"the operating room's place couldn't be read: {e.Message}"); }
        if (dkLamps == null || !hpTouch.ContainsKey("Theatre lights")) dkRoom = false;
        return dkRoom ? "its room's light switch found" : "no light switch (an older maps download?)";
    }
    private void DropLights()
    {
        try { if (dkAsDark) ShowDark(false); } catch { }
        OurMaps.SetDark(false);
        OurMaps.GoreAirOver = null;
        foreach (var m in dkMats) try { if (m.M != null && !m.M.WasCollected) Object.Destroy(m.M); } catch { }
        dkMats.Clear(); dkRends.Clear(); dkProbes.Clear(); dkLamps = null; dkRoom = dkOn = dkAsDark = dkLampsOn = dkInside = false; dkShown = 1f;
    }

    private string ToggleLights(float now)
    {
        if (!dkRoom || dkBroken) return "";
        dkOn = !dkOn;
        dkAt = now;
        dkSwitched++;
        if (hpTouch.TryGetValue("Theatre lights", out var t)) HazSound(HazardSound.Switch, (Vector3)t.T.position, 0.5f, 12f, dkOn ? 0.8f : 1f);
        HpSay($"the operating room's lights {(dkOn ? "OFF" : "ON")}: {dkRends.Count} things of it, {dkMats.Count} materials; light probes {OurMaps.DarkHow}");
        return dkOn ? "Lights out" : "Lights on";
    }

    // the room's own things: found the first time they are needed
    private void FindDark()
    {
        dkRends.Clear();
        var made = new Dictionary<IntPtr, Material>();
        dkProbes.Clear();
        var ps = Object.FindObjectsByType(Il2CppType.Of<ReflectionProbe>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; ps != null && i < ps.Length; i++)
        {
            if (ps[i] == null) continue;
            var p = new ReflectionProbe(ps[i].Pointer);
            Vector3 c = p.transform.position;
            if (c.x > dkMin.x && c.y > dkMin.y && c.z > dkMin.z && c.x < dkMax.x && c.y < dkMax.y && c.z < dkMax.z) dkProbes.Add(p);
        }
        foreach (var r in hpRends.Values)
        {
            if (r == null || r.WasCollected) continue;
            string n = r.name ?? "";
            var b = r.bounds;
            Vector3 lo = b.min, hi = b.max;
            const float e = 0.35f;
            if (lo.x < dkMin.x - e || lo.y < dkMin.y - e || lo.z < dkMin.z - e || hi.x > dkMax.x + e || hi.y > dkMax.y + e || hi.z > dkMax.z + e) continue;
            if (n.StartsWith("Lamp lenses") || n == "Sanguine display") continue;
            var was = r.sharedMaterials;
            if (was == null || was.Length == 0) continue;
            var now = new Il2CppReferenceArray<Material>(was.Length);
            bool any = false;
            for (int i = 0; i < was.Length; i++)
            {
                var m = was[i];
                now[i] = m;
                if (m == null || !m.HasProperty(DkBoost)) continue;
                if (!made.TryGetValue(m.Pointer, out var d))
                {
                    d = new Material(m) { name = m.name + " (dark)", hideFlags = HideFlags.HideAndDontSave };
                    made[m.Pointer] = d;
                    dkMats.Add(new DarkMat { M = d, Boost = m.GetFloat(DkBoost), Gain = m.HasProperty(DkGain) ? m.GetFloat(DkGain) : 1f, Amb = m.GetColor(DkAmb), Glow = m.GetColor(DkGlow), Lamp = n == "Panel" });
                }
                now[i] = d;
                any = true;
            }
            if (any) dkRends.Add(new DarkRend { R = r, Lit = was, Dark = now });
        }
    }
    private void ShowDark(bool dark)
    {
        if (dark && dkRends.Count == 0) FindDark();
        dkAsDark = dark;
        if (!dark) ProbeLight(1f);
        foreach (var d in dkRends) if (d.R != null && !d.R.WasCollected) d.R.sharedMaterials = dark ? d.Dark : d.Lit;
    }
    private void DarkLevel(float k)
    {
        dkShown = k;
        float s = DkK + (1f - DkK) * k;
        ProbeLight(0.10f + 0.90f * k);
        foreach (var d in dkMats)
        {
            if (d.M == null || d.M.WasCollected) continue;
            d.M.SetFloat(DkBoost, d.Boost * s);
            d.M.SetFloat(DkGain, d.Gain * (0.12f + 0.88f * k));
            d.M.SetColor(DkAmb, d.Amb * s);
            if (d.Lamp) d.M.SetColor(DkGlow, d.Glow * k);
        }
    }

    private void StepLights(float now)
    {
        if (!dkRoom || dkBroken) return;
        try
        {
            // off at once; on again with a stutter
            float a = now - dkAt, k = dkOn ? (a < 0.05f ? 0.35f : 0f) : a < 0.06f ? 0.8f : a < 0.20f ? 0.05f : a < 0.27f ? 0.6f : a < 0.55f ? 0.1f : 1f;
            bool dark = k < 1f;
            if (dark != dkAsDark) { ShowDark(dark); if (dark) dkShown = -1f; }
            if (dark && k != dkShown) DarkLevel(k);
            OurMaps.SetDark(dkOn);
            var eye = viewCam != null ? (Vector3)viewCam.transform.position : dkMin;
            float dx = Math.Max(0f, Math.Max(dkMin.x - eye.x, eye.x - dkMax.x)), dy = Math.Max(0f, Math.Max(dkMin.y - eye.y, eye.y - dkMax.y)), dz = Math.Max(0f, Math.Max(dkMin.z - eye.z, eye.z - dkMax.z));
            bool lamps = dkOn && dx * dx + dy * dy + dz * dz < 81f && dy < 1f;
            if (lamps != dkLampsOn) { dkLampsOn = lamps; dkLamps.gameObject.SetActive(lamps); }
            bool inside = dkOn && dx + dy + dz < 0.05f;
            if (inside != dkInside) { dkInside = inside; OurMaps.GoreAirOver = inside ? new[] { 0.05f, 0.85f } : null; OurMaps.GoreAirNow(); }
            TouchLight("Theatre lights", dkOn);
            TouchLight("Op Lights", dkOn);
        }
        catch (Exception e)
        {
            dkBroken = true;
            Plugin.L.LogWarning($"Sanguine: the operating room's lights: {e.Message}");
            try { ShowDark(false); } catch { }
            OurMaps.SetDark(false); OurMaps.GoreAirOver = null;
        }
    }

    private string LightsStatus()
    {
        string s = !dkRoom ? "operating room's lights: no switch" : dkBroken ? "operating room's lights: FAILED" : $"operating room's lights {(dkOn ? "off" : "on")} (switched {dkSwitched}x, {dkRends.Count} things, light probes {OurMaps.DarkHow}, reflections {(setProbeK == IntPtr.Zero ? "as they were" : "dimmed with them")})";
        dkSwitched = 0;
        return s;
    }
}
