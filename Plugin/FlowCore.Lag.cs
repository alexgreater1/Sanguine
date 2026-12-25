using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;
/// <summary>
/// What costs the frames. The status line only knows Sanguine's own code, not what drawing costs; so:
/// - with KeepFrameRate, when frames get slow, extras are tried off for a moment, and stay off while that really helps;
/// - a capture (F9, with DebugLog) is followed by some five seconds in which one kind of thing after the other is left
///   out, each timed against everything on: one log line "what the frames cost".
/// </summary>
internal sealed partial class FlowCore
{
    private bool lagNoDepth, lagNoShadows, lagNoSim;
    private bool leanDepth, leanShadows;
    private bool NoDepthNow => lagNoDepth || leanDepth;
    private bool NoGoreShadows => lagNoShadows || leanShadows;

    // ---- the test after a capture
    private sealed class LagPart { public string Name; public Action<bool> Out; public double On, Off; public int NOn, NOff; }
    private List<LagPart> lagTest;
    private int lagAt;
    private bool lagOut;
    private float lagPhase;
    private void StartLagTest()
    {
        if (!Settings.DebugLog.Value || lagTest != null) return;
        static void Show(GameObject go, bool on) { if (go != null) go.SetActive(on); }
        lagTest = new List<LagPart>
        {
            new() { Name = "reflections (the level drawn twice)", Out = o => lagNoDepth = o },
            new() { Name = "gore shadows", Out = o => { lagNoShadows = o; GoreShadows(); } },
            new() { Name = "blood patches", Out = o => Show(root, !o) },
            new() { Name = "old stains", Out = o => Show(ghostRoot, !o) },
            new() { Name = "flying drops", Out = o => Show(dropGo, !o) },
            new() { Name = "flesh chunks", Out = o => Show(chunkRoot, !o) },
            new() { Name = "organs, torn ends, strips", Out = o => Show(organRoot, !o) },
            new() { Name = "the fluid's own sums", Out = o => lagNoSim = o },
            new() { Name = "the game's bodies", Out = BodiesOut },
        };
        lagAt = 0;
        lagOut = false;
        lagPhase = -0.6f;                                            // (the capture itself)
        SanguineMenu.Note("Sanguine: capture saved; timing what is slow, hold still for 6 s");
    }

    private readonly List<Renderer> lagBodies = new();
    private void BodiesOut(bool o)
    {
        if (o)
        {
            lagBodies.Clear();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
                void One(Renderer q) { if (q != null && !q.forceRenderingOff) { q.forceRenderingOff = true; lagBodies.Add(q); } }
                One(b.Skin);
                var cb = HumanoidCut.Of(b);
                if (cb != null) { One(cb.CutSmr); One(cb.ExtrasSmr938); One(cb.InsideSmr936); }
            }
        }
        else { foreach (var q in lagBodies) if (q != null && !q.WasCollected) q.forceRenderingOff = false; lagBodies.Clear(); }
    }

    private void UpdateLag()
    {
        float dt = Time.unscaledDeltaTime;
        if (Time.unscaledTime >= shadeNextAt) GoreShadows();
        if (lagTest != null)
        {
            try { StepLagTest(dt); }
            catch (Exception e)
            {
                try { if (lagAt < lagTest.Count) lagTest[lagAt].Out(false); } catch { }
                lagTest = null;
                Plugin.L.LogWarning($"Sanguine: timing what is slow: {e.Message}");
            }
            return;
        }
        StepLean(dt);
    }

    private void StepLagTest(float dt)
    {
        var p = lagTest[lagAt];
        lagPhase += dt;
        if (lagPhase > 0.10f && dt < 0.25f) { if (lagOut) { p.Off += dt; p.NOff++; } else { p.On += dt; p.NOn++; } }
        if (lagPhase < 0.36f) return;
        lagPhase = 0f;
        lagOut = !lagOut;
        p.Out(lagOut);
        if (lagOut) return;
        if (++lagAt < lagTest.Count) return;
        double all = 0; int n = 0;
        foreach (var q in lagTest) { all += q.On; n += q.NOn; }
        var rows = new List<(double Ms, string S)>();
        foreach (var q in lagTest)
        {
            if (q.NOn == 0 || q.NOff == 0) continue;
            double on = q.On / q.NOn * 1000, off = q.Off / q.NOff * 1000;
            rows.Add((on - off, $"{q.Name} {on - off:0.0} ms ({on:0.0} -> {off:0.0})"));
        }
        rows.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        string s = $"Sanguine: what the frames cost here ({all / Math.Max(1, n) * 1000:0.0} ms a frame; each left out in turn): {string.Join("; ", rows.ConvertAll(q => q.S))}";
        Plugin.L.LogInfo(s);
        try { if (!string.IsNullOrEmpty(capDir)) System.IO.File.AppendAllText(System.IO.Path.Combine(capDir, "info.txt"), "\n" + s + "\n"); } catch { }
        SanguineMenu.Note("Sanguine: timing done (in the log and the capture's info.txt)");
        lagTest = null;
        lagNoDepth = lagNoShadows = lagNoSim = false;
    }

    // ---- leaving extras out while frames are slow
    // (182: as it is / without / as it is / without, a third of a second each and the middle frame of each compared: timed one after the other, a frame rate that was
    // getting better by itself (the shot over) was taken for the extra's doing. And from ~9 ms a frame on, not only from 13.5)
    // (186, owner: "large deformation/gore is the main cause of the lag") Somebody being torn to pieces, crushed or blown up: 10-18 ms a frame of ours. While frames are slow, wounds
    // are made anew less often, fewer things begin in one frame, scans and bowels take less. Wrecked = he is going to pieces right now: no small wounds on him besides
    private bool Slow => Settings.KeepFrameRate.Value && leanFrame > 0.0125f;
    private readonly Dictionary<int, float> wreckTill = new();
    private void Wreck(int id, float now, float secs) { if (wreckTill.Count > 200) wreckTill.Clear(); wreckTill[id] = Math.Max(now + secs, wreckTill.TryGetValue(id, out float t) && t < now + 10f ? t : 0f); }
    private bool Wrecked(int id, float now) => wreckTill.TryGetValue(id, out float t) && now < t && t < now + 10f;
    private int wreckQuietSL, openWaitsSL, endsPutOffSL;
    private float leanFrame = 0.007f, leanPhase, leanNextAt, leanBackAt;
    private int leanStep, leanLogs, leanTried;                       // step: 0 watching, 1..6 timing (odd: as it is, even: without)
    private readonly List<float>[] leanMs = { new(), new() };
    private static float Middle(List<float> l) { if (l.Count == 0) return 0f; l.Sort(); return l[l.Count / 2]; }
    private void LeanOut(bool o) { if (leanTried == 0) leanDepth = o; else { leanShadows = o; GoreShadows(); } }
    private void StepLean(float dt)
    {
        float now = Time.unscaledTime;
        if (!Settings.KeepFrameRate.Value)
        {
            if (leanDepth || leanShadows) { leanDepth = leanShadows = false; GoreShadows(); }
            leanStep = 0;
            return;
        }
        if (dt > 0.2f) { if (leanStep > 0) LeanOut(false); leanStep = 0; return; }
        leanFrame += (dt - leanFrame) * Math.Min(1f, dt / 0.7f);
        if (leanStep == 0)
        {
            // fast again for good: back on, one after the other
            if ((leanDepth || leanShadows) && now > leanBackAt && leanFrame < 0.0068f)
            {
                if (leanShadows) leanShadows = false; else leanDepth = false;
                GoreShadows();
                leanBackAt = now + 20f;
                leanNextAt = now + 8f;
                return;
            }
            if (leanFrame < 0.0090f || now < leanNextAt) return;
            // (the next thing to try)
            bool canDepth = !leanDepth && depthWanted, canShadows = !leanShadows && shadeNow > 0;
            if (!canDepth && !canShadows) { leanNextAt = now + 2f; return; }
            leanTried = canDepth && (!canShadows || leanTried != 0) ? 0 : 1;
            leanStep = 1; leanPhase = 0f; leanMs[0].Clear(); leanMs[1].Clear();
            return;
        }
        leanPhase += dt;
        if (leanPhase > 0.09f) leanMs[(leanStep & 1) == 0 ? 1 : 0].Add(dt * 1000f);
        if (leanPhase < 0.33f) return;
        leanPhase = 0f;
        leanStep++;
        if (leanStep <= 4) { LeanOut((leanStep & 1) == 0); return; }
        float with = Middle(leanMs[0]), ms = Middle(leanMs[1]);
        bool helps = with - ms > Math.Max(0.6f, with * 0.05f);
        LeanOut(helps);
        leanBackAt = now + 45f;
        leanNextAt = now + (helps ? 2f : 25f);
        if (Settings.DebugLog.Value && leanLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: slow frames: {with:0.0} ms, {ms:0.0} ms without {(leanTried == 0 ? "reflections in pools" : "shadows of torn flesh")} (each timed twice, in turns) -> {(helps ? "left out for now" : "no help, back on")}");
        leanStep = 0;
    }
    private bool goreShadowsOff;
    private void GoreShadows()
    {
        // (157) every lamp with shadows draws every piece again (a point lamp up to six times): with one body torn up by the train that was 15 ms of a
        // 34 ms frame. So only the few nearest pieces throw one, within a few metres: farther off a torn end's shadow can't be told from his.
        goreShadowsOff = NoGoreShadows;
        shadeNextAt = Time.unscaledTime + 0.3f;
        shadeNow = 0;
        if (rims.Count + guts.Count + strips.Count == 0) return;
        Vector3 eye = viewCam != null && !viewCam.WasCollected ? viewCam.transform.position : default;
        shadeBy.Clear();
        if (!goreShadowsOff)
        {
            foreach (var r in rims) if (r.Mr != null && !r.Wound) shadeBy.Add(((r.Was - eye).magnitude, r));      // (105: wounds never)
            foreach (var g in guts) if (g.Mr != null && !g.Jelly) shadeBy.Add((((Vector3)g.Mr.bounds.center - eye).magnitude + 0.8f, g));
            shadeBy.Sort((a, b) => a.D.CompareTo(b.D));
        }
        shadeOn.Clear();
        for (int i = 0; i < shadeBy.Count && shadeOn.Count < ShadeMost && shadeBy[i].D < ShadeFar; i++) shadeOn.Add(shadeBy[i].O);
        shadeNow = shadeOn.Count;
        foreach (var r in rims)
            if (r.Mr != null && !r.Wound && r.NoShade == shadeOn.Contains(r)) { r.NoShade = !r.NoShade; r.Mr.shadowCastingMode = r.NoShade ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On; }
        foreach (var g in guts)
            if (g.Mr != null && !g.Jelly && g.NoShade == shadeOn.Contains(g)) { g.NoShade = !g.NoShade; g.Mr.shadowCastingMode = g.NoShade ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On; }
        foreach (var s in strips) if (s.Mr != null) s.Mr.shadowCastingMode = goreShadowsOff ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
    }
    private const int ShadeMost = 2;                             // (182: was 5 within 4.5 m: each is drawn again for every side of every shadowed lamp)
    private const float ShadeFar = 3f;
    private float shadeNextAt;
    private int shadeNow;
    private readonly List<(float D, object O)> shadeBy = new();
    private readonly HashSet<object> shadeOn = new();

    private string WreckStatus() { string s = $"while he goes to pieces: wounds made small {wreckQuietSL}, holes waiting to be made anew {openWaitsSL} frames, torn ends put off a frame {endsPutOffSL}, pieces without a bone in the game's cut mesh {endsLostSL}, blood on the fan {fanSplatsSL}"; wreckQuietSL = openWaitsSL = endsPutOffSL = endsLostSL = fanSplatsSL = 0; return s; }
    private string LagStatus() => WreckStatus() + ", " + FreezeStatus() + ", " + ApartStatus() + ", " + $"torn pieces throwing shadows {shadeNow}, left out for speed: {(leanDepth ? "reflections" : "")}{(leanDepth && leanShadows ? ", " : "")}{(leanShadows ? "gore shadows" : "")}{(leanDepth || leanShadows ? "" : "nothing")}; {WarmStatus}; {LampStatus()}";
}