using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

// 98: the sun on our wounds, read off Unity's own shadow. Item 96's rays towards the sun said 0 % on a map where his skin round the
// hole was sunlit (capture 20261218-012417: our skin a grey band round a chest hole, his own lit; status "least of it reaching one
// 0%"): something the rays meet casts no shadow there. So now, round each wound of ours, 8 tiny invisible quads (Hidden/CarlFlow/
// SunProbe, queue 2450, where Unity still gives the sun's shadow) sit on his skin 2.5 cm out from its edge and write the shadow
// there into texels 8192+ of the out-of-sight check's texture (FlowCore.Seen.cs), read back with it: the share of the sun his own
// skin beside the wound gets, which is what ours must match. The rays stay as the fallback where the probes can't run.
internal sealed partial class FlowCore
{
    private const int ProbeBase = 8192, ProbesPer = 8, ProbeSlots = 64;
    private Material probeMat;
    private GameObject probeGo;
    private Mesh probeMesh;
    private Vector3[] prPos;
    private Vector2[] prUv;
    private Il2CppStructArray<UnityEngine.Vector3> prPosIl;
    private Il2CppStructArray<UnityEngine.Vector2> prUvIl;
    private int prCap, prInMesh;
    private readonly TornRim[] probeSlots = new TornRim[ProbeSlots];
    private bool probesShown;
    private float probeFreshAt = -99f;
    private int probeDrawnSinceLog, probeReadSinceLog, probeShadeSinceLog, probeLogs;
    private string probeWhyNot = "not started";

    private bool SunProbesWork(float now) => now - probeFreshAt < 2f;

    // wanted this frame: wounds of ours, the sun casting shadows, its shader and the GPU writes there
    private bool SunProbesWanted()
    {
        if (probeMat == null) { probeWhyNot = "its shader didn't load"; return false; }
        if (visBroken) { probeWhyNot = "the GPU's writes can't run here"; return false; }
        if (!sunCasts) { probeWhyNot = "no sun casting shadows"; return false; }
        foreach (var r in rims) if (r.Wound && !r.Burn && !r.Dropped) { probeWhyNot = "running"; return true; }
        probeWhyNot = "no wounds of ours";
        return false;
    }

    // (a wound made anew keeps its slot: no new start)
    private void TakeProbeSlot(TornRim from, TornRim to)
    {
        to.ProbeSun = from.ProbeSun; to.ProbeAt = from.ProbeAt; to.ProbeN = from.ProbeN;
        to.Lit = from.Lit; to.LitTo = from.LitTo; to.LitAt = from.LitAt;      // (177: and the lamps' light: without it each one made anew was dark till it was looked at again)
        if (from.ProbeSlot < 0 || from.ProbeSlot >= ProbeSlots || probeSlots[from.ProbeSlot] != from) return;
        to.ProbeSlot = from.ProbeSlot; to.ProbeSince = from.ProbeSince;
        probeSlots[to.ProbeSlot] = to;
        from.ProbeSlot = -1;
    }

    // once a frame (UpdateSeen, with the texture bound): the quads round every wound shown now, facing the eye
    private void DrawSunProbes(int frame)
    {
        if (!CameraPos(out Vector3 cam)) { HideSunProbes(); return; }
        for (int s = 0; s < ProbeSlots; s++)
        {
            var r = probeSlots[s];
            if (r != null && (r.Dropped || r.Go == null || !rims.Contains(r))) { r.ProbeSlot = -1; probeSlots[s] = null; }
        }
        if (!EnsureProbeMesh()) return;
        int q = 0, layer = -1;
        float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue, hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
        Span<Vector3> edge = stackalloc Vector3[ProbesPer];
        foreach (var r in rims)
        {
            if (!r.Wound || r.Burn || r.Dropped || r.Bone == null || r.Go == null || q + ProbesPer > prCap) continue;
            try
            {
                if (!r.Go.activeSelf) continue;
                if (r.ProbeSlot < 0)
                {
                    int free = Array.IndexOf(probeSlots, null);
                    if (free < 0) continue;
                    probeSlots[free] = r; r.ProbeSlot = free; r.ProbeSince = frame;
                }
                Vector3 o = Unit(r.Bone.TransformDirection(r.Out)), mid = r.Bone.TransformPoint(r.At), c = default;
                if (!IsFiniteV(o) || !IsFiniteV(mid)) continue;
                int n = r.EdgeAt?.Count ?? 0;
                if (n >= ProbesPer)
                {
                    for (int k = 0; k < ProbesPer; k++) { edge[k] = EdgeOnHim(r, k * n / ProbesPer); c += edge[k]; }
                    c = c / ProbesPer;
                }
                else
                {
                    // (no edge known: a ring round its middle on his skin, as wide as the hole)
                    Vector3 t1 = Unit(Cross(o, MathF.Abs(o.y) < 0.9f ? Vector3.up : Vector3.right)), t2 = Cross(o, t1);
                    float w = Math.Clamp(r.Wide, 0.02f, 0.15f);
                    for (int k = 0; k < ProbesPer; k++) { float a = k * 6.2831853f / ProbesPer; edge[k] = mid + (t1 * MathF.Cos(a) + t2 * MathF.Sin(a)) * w; }
                    c = mid;
                }
                if (layer < 0) layer = r.Go.layer;
                for (int k = 0; k < ProbesPer; k++)
                {
                    var away = edge[k] - c;
                    away -= o * Dot(away, o);
                    float al = away.magnitude;
                    away = al > 1e-4f ? away / al : Unit(Cross(o, MathF.Abs(o.y) < 0.9f ? Vector3.up : Vector3.right));
                    // on his skin past the edge (his own, not ours), a little out of it and towards the eye: the pixel is the same,
                    // but it isn't hidden by his skin itself
                    Vector3 p = edge[k] + away * 0.025f + o * 0.003f, toC = cam - p;
                    float d = toC.magnitude;
                    if (!float.IsFinite(d) || d < 0.05f) continue;
                    toC /= d;
                    p += toC * 0.006f;
                    float h = Math.Max(0.003f, d * 0.0015f);
                    Vector3 a1 = Unit(Cross(toC, MathF.Abs(toC.y) < 0.95f ? Vector3.up : Vector3.right)), b1 = Cross(toC, a1);
                    float id = ProbeBase + r.ProbeSlot * ProbesPer + k;
                    int v = q++ * 4;
                    prPos[v] = p - a1 * h - b1 * h; prPos[v + 1] = p + a1 * h - b1 * h; prPos[v + 2] = p + a1 * h + b1 * h; prPos[v + 3] = p - a1 * h + b1 * h;
                    for (int e = 0; e < 4; e++) prUv[v + e] = new Vector2(id, 0f);
                    lx = Math.Min(lx, p.x); ly = Math.Min(ly, p.y); lz = Math.Min(lz, p.z);
                    hx = Math.Max(hx, p.x); hy = Math.Max(hy, p.y); hz = Math.Max(hz, p.z);
                }
            }
            catch { /* gone with its body: next frame */ }
        }
        if (q == 0) { HideSunProbes(); return; }
        int used = Math.Max(q, prInMesh);
        for (int v = q * 4; v < used * 4; v++) { prPos[v] = new Vector3(lx, ly, lz); prUv[v] = default; }
        CopyIn(prPos, prPosIl, used * 4);
        CopyIn(prUv, prUvIl, used * 4);
        prInMesh = q;
        probeMesh.vertices = prPosIl;
        probeMesh.uv = prUvIl;
        probeMesh.bounds = new Bounds(new Vector3((lx + hx) * 0.5f, (ly + hy) * 0.5f, (lz + hz) * 0.5f), new Vector3(hx - lx + 0.2f, hy - ly + 0.2f, hz - lz + 0.2f));
        // (on his layer: the sun lights and shadows what is there)
        if (layer >= 0 && probeGo.layer != layer) probeGo.layer = layer;
        if (!probesShown) { probeGo.SetActive(true); probesShown = true; }
        probeDrawnSinceLog++;
    }

    private bool EnsureProbeMesh()
    {
        if (probeMat == null || root == null) return false;
        if (probeGo == null)
        {
            probeGo = new GameObject("CarlFlowSunProbes");
            probeGo.transform.SetParent(root.transform, false);
            probeGo.transform.position = Vector3.zero;
            probeGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(probeGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var mr = new MeshRenderer(probeGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = probeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;                        // (else Unity draws it without the sun's shadow)
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            probeMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            probeMesh.MarkDynamic();
            mf.sharedMesh = probeMesh;
            probeGo.SetActive(false);
            probesShown = false;
        }
        if (prCap > 0) return true;
        int cap = ProbeSlots * ProbesPer;
        prCap = cap;
        prPos = new Vector3[cap * 4];
        prUv = new Vector2[cap * 4];
        prPosIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        prUvIl = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        RawArraysOk(prPosIl);
        var tri = new int[cap * 6];
        for (int k = 0; k < cap; k++)
        {
            int v = k * 4, t = k * 6;
            tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2;
            tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
        }
        probeMesh.Clear();
        probeMesh.vertices = prPosIl;
        probeMesh.uv = prUvIl;
        probeMesh.triangles = tri;
        return true;
    }

    private void HideSunProbes()
    {
        if (probesShown && probeGo != null) { try { probeGo.SetActive(false); } catch { } }
        probesShown = false;
    }

    // what came back: each texel = (frame mod 4096) + 0.1 + 0.8 x the shadow there (1 = sunlit)
    private void UseSunProbes(int asked)
    {
        if (visRaw == null) return;
        float now = Time.time;
        for (int s = 0; s < ProbeSlots; s++)
        {
            var r = probeSlots[s];
            if (r == null) continue;
            float sum = 0f;
            int got = 0;
            for (int k = 0; k < ProbesPer; k++)
            {
                float v = visRaw[ProbeBase + s * ProbesPer + k];
                if (!(v > 0f) || v > 4097f) continue;
                int whole = (int)MathF.Floor(v);
                int age = ((asked & 4095) - whole + 4096) & 4095;
                if (age > 40 || asked - age < r.ProbeSince) continue;
                sum += Math.Clamp((v - whole - 0.1f) / 0.8f, 0f, 1f);
                got++;
            }
            if (got == 0) continue;
            float was = r.ProbeSun;
            // (117: with only 1-3 of 8 probes seen (a body lying still, his own parts in front of the rest) one reading said 45 %, the next 100 %:
            // his skin round our wounds blinked darker and brighter (owner: "his skin flickers", also on the dead). A reading counts as much as
            // the probes it saw, and only creeps from what it was)
            float read = sum / got;
            r.ProbeSun = r.ProbeAt <= 0f ? read : was + (read - was) * (0.08f + 0.27f * got / ProbesPer);
            r.ProbeN = got;
            bool first = r.ProbeAt <= 0f;
            r.ProbeAt = now;
            probeFreshAt = now;
            probeReadSinceLog++;
            if (r.ProbeSun < 0.5f) probeShadeSinceLog++;
            if (Settings.DebugLog.Value && probeLogs < 30 && (first || MathF.Abs(was - r.ProbeSun) > 0.35f))
            {
                probeLogs++;
                float rays = SunReaching(r);
                Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {(r.Zone != null ? r.Zone.name : "wound")}: Unity's shadow on his skin round it reads {r.ProbeSun * 100f:0}% sun ({got} of {ProbesPer} probes seen; the rays towards '{sunName}' say {rays * 100f:0}%)");
            }
        }
    }

    private string SunProbeStatus()
    {
        int slots = 0;
        foreach (var r in probeSlots) if (r != null) slots++;
        string s = probeMat == null ? "sun probes: shader missing" : $"sun probes {probeWhyNot}: on {slots} wounds, drawn {probeDrawnSinceLog}x, read {probeReadSinceLog}x, in shade {probeShadeSinceLog}x{(SunProbesWork(Time.time) ? "" : " (no fresh answers: rays used)")}";
        probeDrawnSinceLog = probeReadSinceLog = probeShadeSinceLog = 0;
        return s;
    }
}
