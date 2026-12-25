using System;
using System.Collections.Generic;
using System.Text;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (140) Owner: "the very first time head gore loads, it completely freezes the game for a moment (and it can do it for the next time after
/// that too), then it works without freezing. The same thing applies to other wounds." The log had game frames of 1.8-2.4 s there while
/// Sanguine's own work in them was under 0.1 s: the graphics driver making the gore's shaders the first time they draw (the game's own
/// cut faces, insides, skin and torn tissue are some of the biggest shaders there are; ours for torn rims and holes too).
/// So when a level starts (and again when the view has moved far, at most every 20 s, for lights of other kinds) every material of the
/// gore's shaders loaded (Sanguine's Hidden/CarlFlow/*, the game's CarlGore/* and ImpactLab/*), one of each shader and keywords, is drawn once
/// on a mesh of one triangle with no size, in front of the eye, lit and shadowed as a body there would be: nothing shows, but the shaders
/// are made then (one wait as the level starts) and not in the middle of the fight. [Quality] WarmShaders.
/// (152) Owner: "every now and then, the game freezes for a moment". The log: frames of 3.9, 2.4 and 0.5 s right as this ran again after a
/// walk of 8-32 m (64 materials in one frame, with lights of another kind: all of their shaders made at once). Now only as the level starts are
/// they all drawn in one frame. After a walk nothing is done unless the lights round there are of kinds not met before (LightKinds), and then
/// one material every few frames, those that are in use only.
/// (162) The hospital's log still had 1.7 s frames after walks: its lamps are of other kinds inside than where one starts. As the level starts lamps of ours of every kind
/// the level has anywhere (on or off) now burn there for those few frames, next to nothing bright: all versions are made in the one wait.
/// </summary>
internal sealed partial class FlowCore
{
    private GameObject warmGo;
    private MeshRenderer warmMr;
    private Mesh warmMesh;
    private IntPtr warmLevel;
    private bool warmBroken, warmDoneLevel, warmMeasure;
    private float warmLevelAt, warmNextAt;
    private Vector3 warmAt;
    private int warmFrame = -9, warmsDone, warmLogs;
    private string warmWhy = "", warmWhat = "";
    private readonly Dictionary<string, Material> warmOwn = new();
    private readonly HashSet<string> warmKinds = new();      // the kinds of light it was done under (this session: the driver keeps what it made)
    private readonly List<GameObject> warmLamps = new();     // lamps of ours, of the kinds that aren't round the start
    private readonly List<Material> warmQueue = new();
    private int warmQueued, warmSkipped, warmPeakFrames;
    private float warmPeak, warmLastAt = -99f;

    private void UpdateWarm(float now)
    {
        if (warmBroken) return;
        try
        {
            int f = Time.frameCount;
            if (warmGo != null && warmGo.activeSelf && f >= warmFrame + 3)
            {
                warmGo.SetActive(false);
                foreach (var g in warmLamps) if (g != null) UnityEngine.Object.Destroy(g);
                warmLamps.Clear();
                warmMr.sharedMaterials = new Material[0];      // (no hold on the game's materials)
            }
            // (the driver makes them a frame or two later, on a thread of its own: the longest of the next four frames)
            if (warmMeasure && f >= warmFrame + 1) { warmPeak = Math.Max(warmPeak, Time.unscaledDeltaTime * 1000f); warmPeakFrames++; }
            if (warmMeasure && warmPeakFrames >= 4)
            {
                warmMeasure = false;
                float ms = warmPeak;
                if (warmLogs++ < 2 || Settings.DebugLog.Value)
                    Plugin.L.LogInfo($"Sanguine: the gore's shaders made ready ({warmWhy}): {warmWhat}; the longest frame of it took {ms:0} ms");
            }
            if (!Settings.WarmShaders.Value) return;
            var fx = LabEffects.Live;
            IntPtr lvl = fx != null ? fx.Pointer : IntPtr.Zero;
            if (lvl == IntPtr.Zero) return;
            if (lvl != warmLevel) { warmLevel = lvl; warmLevelAt = now; warmDoneLevel = false; warmQueue.Clear(); }
            var cam = viewCam;
            if (cam == null || !cam.isActiveAndEnabled) return;
            var ct = cam.transform;
            Vector3 cp = (Vector3)ct.position;
            // (one of those waiting, every third frame)
            if (warmDoneLevel && warmQueue.Count > 0)
            {
                if (f < warmFrame + 3) return;
                var one = warmQueue[^1];
                warmQueue.RemoveAt(warmQueue.Count - 1);
                if (one != null && !one.WasCollected) { DrawWarm(ct, cp, new[] { one }); warmQueued++; }
                return;
            }
            if (!warmDoneLevel)
            {
                if (now - warmLevelAt < 1.2f) return;           // (the level and the player first)
                warmWhy = "the level started";
            }
            else
            {
                if (now < warmNextAt || (cp - warmAt).magnitude < 8f) return;
                warmWhy = $"moved {(cp - warmAt).magnitude:0} m";
                warmNextAt = now + 3f;
                warmAt = cp;
                bool fresh = false;
                var here = LightKinds(cp, false);
                foreach (var k in here) if (warmKinds.Add(k)) fresh = true;
                if (!fresh) { warmSkipped++; return; }
                string kinds = string.Join(", ", here);
                Warm(ct, cp, false);
                if (warmLogs++ < 6 || Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: lights of another kind here ({kinds}): the gore's shaders made ready for them one by one ({warmQueue.Count} materials, {warmWhy})");
                return;
            }
            warmDoneLevel = true;
            warmNextAt = now + 20f;
            warmAt = cp;
            var round = LightKinds(cp, false);
            foreach (var k in round) warmKinds.Add(k);
            string lamps = "";
            foreach (var k in LightKinds(cp, true)) if (warmKinds.Add(k) && WarmLamp(k, cp + (Vector3)ct.forward * 1.3f)) lamps += (lamps.Length > 0 ? ", " : "") + k;
            Warm(ct, cp, true);
            if (lamps.Length > 0) warmWhat += $"; also for the level's lamps of other kinds ({lamps})";
        }
        catch (Exception e)
        {
            warmBroken = true;
            try { if (warmGo != null) warmGo.SetActive(false); } catch { }
            Plugin.L.LogWarning($"Sanguine: getting the gore's shaders ready turned off: {e.Message}");
        }
    }

    // the kinds of real-time light that reach here: what decides which of a shader's versions is drawn
    private static SortedSet<string> LightKinds(Vector3 cp, bool anywhere)
    {
        var kinds = new SortedSet<string>();
        try
        {
            var all = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Light>(), anywhere ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var l = new Light(all[i].Pointer);
                var t = l.type;
                if (anywhere) { if (t == LightType.Directional || t == LightType.Point || t == LightType.Spot) kinds.Add(t + (l.shadows != LightShadows.None ? " with shadows" : "")); continue; }
                if (!l.enabled || l.intensity <= 0.01f) continue;
                if (t != LightType.Directional && ((Vector3)l.transform.position - cp).magnitude > l.range + 2f) continue;
                kinds.Add(t + (l.shadows != LightShadows.None ? " with shadows" : ""));
            }
        }
        catch { }
        return kinds;
    }

    // a lamp of that kind over the spot, too weak to be seen (not another sun: that would shade the whole level anew)
    private bool WarmLamp(string kind, Vector3 at)
    {
        if (kind.StartsWith("Directional")) return false;
        try
        {
            var g = new GameObject("CarlFlowWarmLamp") { hideFlags = HideFlags.HideAndDontSave };
            warmLamps.Add(g);
            var l = new Light(g.AddComponent(Il2CppType.Of<Light>()).Pointer);
            l.type = kind.StartsWith("Spot") ? LightType.Spot : LightType.Point;
            l.shadows = kind.EndsWith("shadows") ? LightShadows.Soft : LightShadows.None;
            l.range = 2f; l.intensity = 0.012f;
            g.transform.position = at + Vector3.up * 0.8f;
            g.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            return true;
        }
        catch { return false; }
    }

    // all: every one of them in this frame (as the level starts); else one by one from here on
    private void Warm(Transform ct, Vector3 cp, bool all0)
    {
        // one of each shader and keywords among the gore's materials loaded now
        var mats = new List<Material>();
        var seen = new HashSet<string>();
        var covered = new HashSet<string>();
        int ours = 0, game = 0;
        var names = new SortedSet<string>();
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
        for (int i = 0; all != null && i < all.Length && mats.Count < 120; i++)
        {
            var o = all[i];
            if (o == null) continue;
            var m = new Material(o.Pointer);
            Shader sh = null;
            try { sh = m.shader; } catch { }
            if (sh == null) continue;
            string sn = sh.name ?? "";
            bool our = sn.StartsWith("Hidden/CarlFlow/");
            bool theirs = sn.StartsWith("CarlGore/") || sn.StartsWith("ImpactLab/");
            if (!our && !theirs) continue;
            // (drawn on whole-screen quads or into textures, never on a mesh: left out)
            if (our && (sn.EndsWith("/Sim") || sn.EndsWith("/Vis") || sn.EndsWith("/SunProbe") || sn.EndsWith("/Heat"))) continue;
            string key = sn;
            try { var kw = m.shaderKeywords; if (kw != null) for (int k = 0; k < kw.Length; k++) key += " " + kw[k]; } catch { }
            if (!seen.Add(key)) continue;
            mats.Add(m);
            covered.Add(sn);
            names.Add(sn.Substring(sn.IndexOf('/') + 1));
            if (our) ours++; else game++;
        }
        // the game's gore shaders that no material uses yet (it makes them for a body the first time he is cut): one of our own for each
        int made = 0;
        var shs = all0 ? Resources.FindObjectsOfTypeAll(Il2CppType.Of<Shader>()) : null;
        for (int i = 0; all0 && shs != null && i < shs.Length && mats.Count < 140; i++)
        {
            if (shs[i] == null) continue;
            var sh = new Shader(shs[i].Pointer);
            string sn = sh.name ?? "";
            if (!(sn.StartsWith("CarlGore/") || sn.StartsWith("ImpactLab/")) || covered.Contains(sn)) continue;
            covered.Add(sn);
            if (!warmOwn.TryGetValue(sn, out var m) || m == null || m.WasCollected)
            {
                m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                warmOwn[sn] = m;
            }
            mats.Add(m);
            names.Add(sn.Substring(sn.IndexOf('/') + 1) + "*");
            game++; made++;
        }
        if (mats.Count == 0) { warmWhat = "no gore materials loaded yet"; warmMeasure = all0; warmPeak = 0f; warmPeakFrames = 0; warmFrame = Time.frameCount; return; }
        if (!all0) { warmQueue.Clear(); warmQueue.AddRange(mats); warmsDone++; return; }
        DrawWarm(ct, cp, mats.ToArray());
        if (warmPasses == 0) WarmSim();
        warmMeasure = true; warmPeak = 0f; warmPeakFrames = 0;
        warmsDone++;
        var sb = new StringBuilder();
        sb.Append($"{mats.Count} materials (ours {ours}, the game's {game}, of them made for shaders nothing uses yet {made}: *) drawn once out of sight, the fluid's passes {warmPasses}: ");
        int n = 0;
        foreach (var s in names) { if (n++ > 0) sb.Append(", "); if (n > 40) { sb.Append("..."); break; } sb.Append(s); }
        warmWhat = sb.ToString();
    }

    // (176) The fluid's own passes as well: the first blood on a level stopped the game for 1.3 s (log: "longest at once sim 1329.8"), the driver making
    // all of them at that moment. Each drawn once into the kind of texture it writes, on quads without any size: nothing is changed by it
    private static readonly List<V4> NoRect = new() { new V4(0.5f, 0.5f, 0f, 0f) };
    private int warmPasses;
    private void WarmSim()
    {
        if (simMat == null || sCur == null) return;
        var was = RenderTexture.active;
        int n = 0;
        void One(RenderTexture rt, params int[] passes)
        {
            if (rt == null) return;
            foreach (int p in passes) try { DrawQuads(rt, p, FullRect, NoRect); n++; } catch { }
        }
        try
        {
            One(fNext, 0, 3);
            One(sNext, 1, 3, PassWick, PassStainIn);
            One(bedRT, 2, 3);
            One(statsRT, 4);
            One(showRT, 5, 3);
            One(wNext, 6, 3);
            One(drNext, PassDrain, 3);
            One(coverRT, PassCover);
            One(frNext, PassFroth, 3);
            One(skNext, PassSkin, PassDozeSkin);
            One(traceRT, PassTrace, PassCopyRect, 3);
            One(ghostTraceRT, PassCopyRect, PassStainOut);
        }
        finally { RenderTexture.active = was; }
        warmPasses = n;
    }

    private void DrawWarm(Transform ct, Vector3 cp, Material[] mats)
    {
        if (warmGo == null)
        {
            warmGo = new GameObject("CarlFlowWarm") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(warmGo);
            var mf = new MeshFilter(warmGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            warmMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            var z = new UnityEngine.Vector3(0f, 0f, 0f);
            warmMesh.vertices = new[] { z, z, z };
            warmMesh.normals = new[] { UnityEngine.Vector3.up, UnityEngine.Vector3.up, UnityEngine.Vector3.up };
            warmMesh.tangents = new[] { new UnityEngine.Vector4(1, 0, 0, 1), new UnityEngine.Vector4(1, 0, 0, 1), new UnityEngine.Vector4(1, 0, 0, 1) };
            warmMesh.uv = new[] { new UnityEngine.Vector2(0, 0), new UnityEngine.Vector2(1, 0), new UnityEngine.Vector2(0, 1) };
            warmMesh.uv2 = new[] { new UnityEngine.Vector2(0, 0), new UnityEngine.Vector2(1, 0), new UnityEngine.Vector2(0, 1) };
            warmMesh.colors = new[] { Color.white, Color.white, Color.white };
            warmMesh.triangles = new[] { 0, 1, 2 };
            warmMesh.bounds = new Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.4f, 0.4f, 0.4f));
            mf.sharedMesh = warmMesh;
            warmMr = new MeshRenderer(warmGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            warmMr.shadowCastingMode = ShadowCastingMode.On;
            warmMr.receiveShadows = true;
            warmMr.lightProbeUsage = LightProbeUsage.BlendProbes;
            warmMr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }
        warmGo.layer = drawLayer >= 0 ? drawLayer : 0;
        warmGo.transform.position = cp + (Vector3)ct.forward * 1.3f;
        // (a mesh with one part draws every material after the first on that part again: all of them in one renderer)
        warmMr.sharedMaterials = mats;
        warmGo.SetActive(true);
        warmFrame = Time.frameCount;
        warmLastAt = Time.unscaledTime;
    }

    private string WarmStatus => !Settings.WarmShaders.Value ? "gore shaders not made ready ahead (WarmShaders off)" : warmBroken ? "getting gore shaders ready broke (see the warning)" : $"gore shaders made ready {warmsDone}x (one by one {warmQueued}, waiting {warmQueue.Count}; walks with nothing new to make {warmSkipped})";
}
