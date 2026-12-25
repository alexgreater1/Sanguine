using System;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (187) Owner: "Burn wounds flicker and are also quite laggy". One burnt CARL took the frames from 9 to 27-37 ms with hardly any work of ours in them:
/// some fifteen sheets of 20-40 thousand points, each drawn again for every lamp that reaches it. And they write no depth and lie over one another where two
/// parts meet: what a lamp gave there came once or twice by the order they were drawn in, which changes as the eye moves. So burnt and crushed skin
/// is drawn once (CarlFlowTornSeamStill), its four strongest lamps handed to it (CarlFlowTornLamps.cginc: the same light, term by term); torn ends and the
/// sheets round gashes and caved heads likewise a few metres off, or nearer while frames are slow (their lamp shadows can't be told from there).
/// </summary>
internal sealed partial class FlowCore
{
    private Material tornStillMat, seamStillMat, woundStillMat;
    private bool burnStill;                                  // burnMat is the one-pass shader
    private int rimsStillNow, rimLampsSL;
    private static readonly string[] lmPNames = { "_LmP0", "_LmP1", "_LmP2", "_LmP3" }, lmCNames = { "_LmC0", "_LmC1", "_LmC2", "_LmC3" }, lmDNames = { "_LmD0", "_LmD1", "_LmD2", "_LmD3" };

    private sealed class RimLamps { public readonly Lamp[] Who = new Lamp[4]; public readonly Vector4[] P = new Vector4[4], D = new Vector4[4], C = new Vector4[4], To = new Vector4[4]; public float At = -9f; public bool Moving; }

    private void LoadStillShaders(AssetBundle bundle)
    {
        Material Make(string name, string shader, int queue)
        {
            try
            {
                var s = NativeLoad.LoadShader(bundle, name, shader);
                if (s == null || !s.isSupported) { Plugin.L.LogWarning($"Sanguine: {shader} missing or unsupported: torn flesh is drawn once for every lamp"); return null; }
                return new Material(s) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: torn flesh is drawn once for every lamp ({shader} did not load): {e.Message}"); return null; }
        }
        if (tornMat != null)
        {
            tornStillMat = Make("CarlFlowTornStill", "Hidden/CarlFlow/TornStill", tornMat.renderQueue);
            if (tornStillMat != null) woundStillMat = new Material(tornStillMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2503 };
        }
        if (seamMat == null) return;
        seamStillMat = Make("CarlFlowTornSeamStill", "Hidden/CarlFlow/TornSeamStill", 2503);
        if (seamStillMat == null) return;
        burnMat = new Material(seamStillMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2460 };
        burnMat.SetFloat(Id("_ZWr"), 0f);
        burnStill = true;
    }

    private Material RimMat(TornRim r)
    {
        if (r.Burn && burnMat != null) return burnMat;
        bool still = r.Lamps != null;
        if (r.Wound && (r.Caved || r.Exit) && seamMat != null) return still && seamStillMat != null ? seamStillMat : seamMat;
        if (r.Wound && woundMat != null) return still && woundStillMat != null ? woundStillMat : woundMat;
        return still && tornStillMat != null ? tornStillMat : tornMat;
    }

    // which of them are drawn once, and the lamps of those
    private void LightRims(float now)
    {
        if (tornStillMat == null && seamStillMat == null) return;
        int still = 0;
        Vector3 eye = viewCam != null && !viewCam.WasCollected ? viewCam.transform.position : default;
        float far = Slow ? 2.0f : 4.5f, dt = Math.Clamp(Time.deltaTime, 0f, 0.1f);
        bool read = false;
        int left = 6;
        if (tornStillMat != null && tornMat != null && tornStillMat.renderQueue != tornMat.renderQueue) tornStillMat.renderQueue = tornMat.renderQueue;
        foreach (var r in rims)
        {
            if (r.Dropped || r.Mr == null || r.Bone == null || r.Bone.WasCollected) continue;
            bool burn = r.Burn && burnStill, want = burn;
            if (!burn && !r.Burn)
            {
                float d = ((Vector3)r.Bone.position - eye).magnitude;
                want = r.Lamps != null ? d > far * 0.85f : d > far;
                if ((r.Wound && (r.Caved || r.Exit) ? seamStillMat : r.Wound ? woundStillMat : tornStillMat) == null) want = false;
            }
            if (!want)
            {
                if (r.Lamps != null) { r.Lamps = null; r.Mr.sharedMaterial = RimMat(r); r.Redo = true; }
                continue;
            }
            still++;
            bool fresh = r.Lamps == null;
            if (fresh && left <= 0 && !burn) continue;
            r.Lamps ??= new RimLamps();
            var l = r.Lamps;
            if (fresh || ((now > l.At + 0.3f || now < l.At) && left > 0))
            {
                left--;
                if (!read) { read = true; ReadLamps(now); }
                l.At = now + 0.06f * Rand();
                LampsOf(r, l, fresh);
                rimLampsSL++;
                if (fresh) { r.Mr.sharedMaterial = RimMat(r); r.Redo = true; }
            }
            if (!l.Moving) continue;
            // (a little each frame towards what they were found to give last)
            float k = 1f - MathF.Exp(-dt * 7f);
            l.Moving = false;
            for (int i = 0; i < 4; i++)
            {
                Vector4 a = l.C[i], b = l.To[i];
                float off = MathF.Abs(a.x - b.x) + MathF.Abs(a.y - b.y) + MathF.Abs(a.z - b.z);
                if (off < 0.004f) { l.C[i] = new Vector4(b.x, b.y, b.z, b.x + b.y + b.z > 0.001f ? 1f : 0f); continue; }
                l.C[i] = new Vector4(a.x + (b.x - a.x) * k, a.y + (b.y - a.y) * k, a.z + (b.z - a.z) * k, 1f);
                l.Moving = true;
            }
            r.Redo = true;
        }
        rimsStillNow = still;
    }

    // the four lamps that give it the most now. A lamp keeps its place among them; one that isn't among them any more fades out before another takes it
    private void LampsOf(TornRim r, RimLamps l, bool at0)
    {
        Vector3 at = r.Bone.TransformPoint(r.At), way = r.Burn ? default : Unit(r.Bone.TransformDirection(r.Out));
        if (!IsFiniteV(at)) return;
        at += way * 0.03f;
        Span<int> best = stackalloc int[4]; Span<float> lum = stackalloc float[4]; 
        for (int i = 0; i < 4; i++) { best[i] = -1; lum[i] = 0f; }
        for (int q = 0; q < lamps.Count; q++)
        {
            var p = lamps[q];
            if (!p.On) continue;
            Vector3 to = p.At - at;
            float d = to.magnitude, x = d / p.Range, c = 1f;
            // (a whole part's sheet: a lamp may reach one end of it only)
            if (d < 1e-3f || x >= (r.Burn ? 1.12f : 1f)) continue;
            if (p.Spot)
            {
                float cs = -Dot(to, p.Way) / d;
                // (the cone's edge is worked out in the shader, place by place: half of him may lie in it)
                float edge = p.CosOut - Math.Min(0.35f, (r.Burn ? 0.25f : 0.08f) / d);
                c = Math.Clamp((cs - edge) / Math.Max(1e-4f, p.CosIn - edge), 0f, 1f);
                if (c <= 0.01f) continue;
            }
            float g = (p.Rgb.x * 0.3f + p.Rgb.y * 0.59f + p.Rgb.z * 0.11f) * c / (1f + 25f * x * x) * Math.Clamp((1.12f - x) * 5f, 0f, 1f);
            if (g < 0.003f || g <= lum[3]) continue;
            int s = 3;
            while (s > 0 && g > lum[s - 1]) { lum[s] = lum[s - 1]; best[s] = best[s - 1]; s--; }
            lum[s] = g; best[s] = q;
        }
        int mask = SurfacesMask();
        Span<bool> given = stackalloc bool[4];
        for (int i = 0; i < 4; i++) l.To[i] = new Vector4(0f, 0f, 0f, 0f);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < 4; i++)
            {
                if (best[i] < 0 || given[i]) continue;
                var p = lamps[best[i]];
                int slot = -1;
                for (int s = 0; s < 4; s++) if (l.Who[s] != null && l.Who[s].L != null && p.L != null && l.Who[s].L.Pointer == p.L.Pointer) { slot = s; break; }
                if (pass == 1 && slot < 0) for (int s = 0; s < 4 && slot < 0; s++) if (l.Who[s] == null || (l.C[s].w <= 0f && l.To[s].w <= 0f)) slot = s;
                if (slot < 0) continue;
                given[i] = true;
                Vector3 to = p.At - at;
                float d = to.magnitude;
                bool dark = d > 0.5f && WallBetween(at, to * (1f / d), d - 0.40f, mask);
                l.Who[slot] = p;
                l.P[slot] = new Vector4(p.At.x, p.At.y, p.At.z, 1f / p.Range);
                l.D[slot] = p.Spot ? new Vector4(p.Way.x, p.Way.y, p.Way.z, p.CosOut) : new Vector4(0f, 0f, 0f, -2f);
                float k = dark ? 0f : 1f;
                l.To[slot] = new Vector4(p.Rgb.x * k, p.Rgb.y * k, p.Rgb.z * k, dark ? 0f : 1f);
            }
        if (at0) for (int i = 0; i < 4; i++) l.C[i] = l.To[i];
        else l.Moving = true;
    }

    private void RimLampBlock(TornRim r)
    {
        var l = r.Lamps;
        if (l == null) return;
        for (int i = 0; i < 4; i++) { tornBlock.SetVector(Id(lmPNames[i]), l.P[i]); tornBlock.SetVector(Id(lmCNames[i]), l.C[i]); tornBlock.SetVector(Id(lmDNames[i]), l.D[i]); }
    }

    private string RimLampStatus()
    {
        string s = $"torn flesh drawn once {rimsStillNow} of {rims.Count}{(burnStill ? "" : " (burnt skin NOT: no shader)")}, their lamps worked out {rimLampsSL}x";
        rimLampsSL = 0;
        return s;
    }
}
