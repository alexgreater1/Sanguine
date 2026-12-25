using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood out of sight isn't drawn (after 0.6.3; owner: looking towards blood lagged even with a
/// wall in front of it). Unity only skips what is outside the view, so blood behind a wall was still
/// drawn patch by patch, its pools' screen grab taken, and (the dear part) the whole level drawn a
/// second time for the depth texture that mirror reflections need (WetPoolInView).
/// Here every patch (live, settled, old stain) and every wound pool gets an invisible box a little
/// bigger than itself, all in one mesh (shader Hidden/CarlFlow/Vis). The GPU writes the frame number
/// into a box's own texel of visRT wherever the box isn't behind something solid; that is read back
/// without stalling a few frames later. In view but unseen for HideAfter frames: it is drawn with the
/// coarsest mesh (LodFor; its pixels are behind something, so that is next to nothing), and only
/// while the camera stands still is its renderer off (forceRenderingOff). Owner, of the first try,
/// which kept it off until the GPU had seen it again: blood could be seen appearing a moment late
/// (near a corner, a step uncovers far blood faster than the answer comes back). Glass writes no
/// depth, so blood behind it counts as seen. Shown patches are tested every 8th frame, hidden ones every
/// frame. A canary (a few pixels that are always seen) proves it all works: without it, all is shown.
/// The game stripped the calls for random-write targets, but the engine still has them: called
/// directly (as in NativeLoad). Should that ever crash, a marker file left behind turns the
/// setting off at the next start.
/// </summary>
internal sealed partial class FlowCore
{
    internal sealed class VisState
    {
        public int Id = -1;
        public int Since;                                      // frame it took this id (older writes there aren't its own)
        public int Seen;                                       // last frame the GPU saw its box
        public int InView;                                     // last frame it was out of the view (or too near to tell)
        public int HiddenAt;
        public bool Hidden;                                    // can't be seen: coarsest mesh
        public bool Off;                                       // and not drawn at all (camera still)
        public Vector3 At;
    }

    private struct VisEntry { public VisState St; public MeshRenderer R; public Vector3 Mid; public float Rad; }

    private const int VisW = 128, VisH = 80, VisCanary = VisW * VisH - 1;
    private const int VisSettled = 1024, VisWounds = 2048, VisGhosts = 4096;   // ids: live tiles from 0
    private const int MaxVisWounds = 64, VisStagger = 8, HideAfter = 32;
    private const float VisMargin = 0.5f;
    private static readonly int[] BoxTris = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };

    private Material visMat;
    private RenderTexture visRT;
    private GameObject visGo;
    private Mesh visMesh;
    private Vector3[] visPos;
    private Vector2[] visUv;
    private Il2CppStructArray<UnityEngine.Vector3> visPosIl;
    private Il2CppStructArray<UnityEngine.Vector2> visUvIl;
    private readonly List<VisEntry> visEntries = new();
    private int visCap, visBuiltAt = -99, visUsed, visStartFrame;
    private bool visDirty = true, visUvDirty, visBroken, visOn, visWorking, visPending, visMarked;
    private AsyncGPUReadbackRequest visReq;
    private int visReqFrame;
    private float[] visRaw;
    private int visHidden, visHides, visShows, visReads;
    private string visWhyNot = "not started";
    private static IntPtr visSetTarget, visClearTargets, visSetRandom;

    private static string VisMarker => Path.Combine(Plugin.Folder ?? "", "seen-check.tmp");

    private static IntPtr Icall(string name)
    {
        IntPtr f = IL2CPP.il2cpp_resolve_icall(name);
        if (f == IntPtr.Zero) throw new Exception($"this game build has no {name}");
        return f;
    }

    private unsafe bool SeenReady()
    {
        if (visBroken || visMat == null) return false;
        if (visRT != null) return true;
        try
        {
            if (File.Exists(VisMarker))
            {
                // the last try never got as far as its first answer: most likely it took the game down
                File.Delete(VisMarker);
                Settings.SkipUnseen.Value = false;
                Settings.MarkDirty();
                visBroken = true;
                visWhyNot = "turned off: the game closed while it was starting last time";
                Plugin.L.LogWarning("Sanguine: the game closed while the out-of-sight check was starting last time, so SkipUnseenBlood is now off");
                return false;
            }
            File.WriteAllText(VisMarker, "Sanguine is trying its out-of-sight check; this file goes once it works.");
            visMarked = true;
            visSetTarget = Icall("UnityEngine.Graphics::Internal_SetRandomWriteTargetRT_Injected");
            visClearTargets = Icall("UnityEngine.Graphics::ClearRandomWriteTargets");
            visSetRandom = Icall("UnityEngine.RenderTexture::set_enableRandomWrite_Injected");

            var rt = new RenderTexture(VisW, VisH, 0, RenderTextureFormat.RFloat)
            {
                name = "CarlFlowSeen", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave
            };
            ((delegate* unmanaged[Cdecl]<IntPtr, byte, void>)visSetRandom)(rt.GetCachedPtr(), 1);
            if (!rt.Create()) throw new Exception("its texture could not be made");
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
            visRT = rt;

            visGo = new GameObject("CarlFlowSeen");
            visGo.transform.SetParent(root.transform, false);
            visGo.transform.position = Vector3.zero;
            visGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(visGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var mr = new MeshRenderer(visGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = visMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            visMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            visMesh.MarkDynamic();
            mf.sharedMesh = visMesh;
            visGo.SetActive(false);
            visStartFrame = Time.frameCount;
            return true;
        }
        catch (Exception e) { SeenFailed(e); return false; }
    }

    private void SeenFailed(Exception e)
    {
        visBroken = true;
        visWhyNot = "can't run here: " + e.Message;
        Plugin.L.LogWarning($"Sanguine: blood out of sight is drawn as before: {e.Message}");
        ClearSeenMarker();
        SeenOff();
    }

    private void ClearSeenMarker()
    {
        if (!visMarked) return;
        visMarked = false;
        try { File.Delete(VisMarker); } catch { /* tried again next start */ }
    }

    private unsafe void SeenOff()
    {
        visWorking = false;
        ShowAllSeen();
        if (!visOn) return;
        visOn = false;
        visPending = false;
        try { visGo?.SetActive(false); } catch { }
        try { if (visClearTargets != IntPtr.Zero) ((delegate* unmanaged[Cdecl]<void>)visClearTargets)(); } catch { }
    }

    private void ShowAllSeen()
    {
        if (visHidden == 0) return;
        foreach (var e in visEntries) if (e.St.Hidden) SetSeen(e.St, e.R, true);
        visUvDirty = visDirty = true;
    }

    private void SetSeen(VisState st, MeshRenderer r, bool show)
    {
        if (st.Hidden != show) return;
        st.Hidden = !show;
        SetOff(st, r, !show && visStill);
        visHidden += show ? -1 : 1;
        if (show) visShows++;
        else { visHides++; st.HiddenAt = Time.frameCount; }
        visUvDirty = true;
    }

    private static void SetOff(VisState st, MeshRenderer r, bool off)
    {
        if (st.Off == off) return;
        st.Off = off;
        try { if (r != null) r.forceRenderingOff = off; } catch { /* gone with its level */ }
    }

    private Vector3 visAnchor;
    private int visMovedAt;
    private bool visStill;

    // The camera moved more than a head's sway: everything hidden is drawn again (coarse) that very
    // frame, before it can come into view. Still for a while: off.
    private void WatchCamera(int frame)
    {
        if (!CameraPos(out Vector3 cam)) return;
        bool still = visStill;
        if ((cam - visAnchor).sqrMagnitude > 0.03f * 0.03f) { visAnchor = cam; visMovedAt = frame; still = false; }
        else if (frame - visMovedAt > 45) still = true;
        if (still == visStill) return;
        visStill = still;
        foreach (var e in visEntries) if (e.St.Hidden && e.St.Id >= 0) SetOff(e.St, e.R, still);
    }

    // a renderer put to a new use (or back in the pool): shown, and nothing known about it yet
    private void ResetSeen(VisState st, MeshRenderer r)
    {
        if (st.Hidden) SetSeen(st, r, true);
        st.Id = -1;
        st.Since = st.Seen = st.InView = Time.frameCount;
        visDirty = true;
    }

    /// <summary>Seen on screen lately (or too new to tell). Only meaningful while visWorking.</summary>
    private static bool SeenLately(VisState st) => Time.frameCount - Math.Max(st.Seen, st.Since) < 45;

    // the tile's lowest and highest surface, over BaseY (walls: out of the plane)
    private void MeasureTile(Tile t)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        bool open = true;                                         // no blocked cell, no drop-off
        for (int i = 0; i < R * R; i++)
        {
            if (MathF.Abs(t.Bed[i]) > 500f) { open = false; continue; }
            float h = t.IsWall ? (t.Off != null ? t.Off[i] : 0f) : t.Bed[i] - t.BaseY;
            if (h < lo) lo = h;
            if (h > hi) hi = h;
        }
        if (lo > hi) lo = hi = 0f;
        t.Lo = Math.Clamp(lo, -2f, 2f);
        t.Hi = Math.Clamp(hi, -2f, 2f);
        t.Flat = open && t.Hi - t.Lo < (t.IsWall ? 0.0015f : 0.005f);   // (floors are drawn 8 mm nearer the eye: FLOOR_PULL)
        t.Fit = t.Flat ? 3 : FitDetail(t);
    }

    // once a frame, before the reflections decide whether they need the depth texture
    private unsafe void UpdateSeen()
    {
        // (98: the same texture also carries the sun probes round our wounds, FlowCore.SunProbe.cs: it runs for them alone too)
        bool hide = Settings.SkipUnseen.Value, probes = SunProbesWanted();
        if (!hide && !probes) { if (visOn || visHidden > 0) SeenOff(); HideSunProbes(); visWhyNot = "off"; return; }
        if (!SeenReady()) { HideSunProbes(); return; }
        try
        {
            int frame = Time.frameCount;
            if (!visOn) { visOn = true; visDirty = true; visStartFrame = frame; visWhyNot = hide ? "waiting for the first answer" : "off (the texture only used for the sun probes)"; }
            if (visGo.activeSelf != hide)
            {
                visGo.SetActive(hide);
                if (hide) { visDirty = true; visStartFrame = frame; visWhyNot = "waiting for the first answer"; }
                else { visWorking = false; ShowAllSeen(); visWhyNot = "off (the texture only used for the sun probes)"; }
            }

            if (hide) WatchCamera(frame);
            if (visPending && visReq.done)
            {
                visPending = false;
                if (visReq.hasError) { if (++visReads > 20 && !visWorking) throw new Exception("the GPU read kept failing"); }
                else
                {
                    int n = VisW * VisH;
                    if (visReq.layerDataSize < n * 4) throw new Exception($"got {visReq.layerDataSize} bytes back, expected {n * 4}");
                    visRaw ??= new float[n];
                    System.Runtime.InteropServices.Marshal.Copy(visReq.GetDataRaw(0), visRaw, 0, n);
                    visReads++;
                    if (hide) UseSeen(visReqFrame, frame);
                    UseSunProbes(visReqFrame);
                    if (!hide && SunProbesWork(Time.time)) ClearSeenMarker();
                }
            }
            if (visMarked && frame - visStartFrame > 600) ClearSeenMarker();      // no answer, but no crash either

            if (hide && frame - visBuiltAt >= 4 && (visDirty || WoundsMoved())) BuildSeenBoxes(frame);
            else if (hide && visUvDirty && visEntries.Count > 0)
            {
                for (int i = 0; i < visEntries.Count; i++)
                {
                    float h = visEntries[i].St.Hidden ? 1f : 0f;
                    int v = (i + 1) * 8;                                          // (box 0 = the canary)
                    if (visUv[v].y == h) continue;
                    for (int k = 0; k < 8; k++) visUv[v + k].y = h;
                }
                CopyIn(visUv, visUvIl, visUsed * 8);
                visMesh.uv = visUvIl;
                visUvDirty = false;
            }

            if (!visPending)
            {
                visReq = AsyncGPUReadback.Request(visRT, 0, (Il2CppSystem.Action<AsyncGPUReadbackRequest>)null);
                visPending = true;
                visReqFrame = frame;                                              // holds what was seen before this frame
            }
            Shader.SetGlobalVector(Id("_CFVisInfo"), new Vector4(frame, VisStagger, VisW, VisCanary));
            ((delegate* unmanaged[Cdecl]<int, IntPtr, void>)visSetTarget)(1, visRT.GetCachedPtr());
            if (probes) DrawSunProbes(frame); else HideSunProbes();
        }
        catch (Exception e) { HideSunProbes(); SeenFailed(e); }
    }

    private void UseSeen(int asked, int frame)
    {
        // without a fresh canary nothing here can be trusted: show everything
        if (asked - (int)visRaw[VisCanary] > 8)
        {
            if (frame - visStartFrame > 120) visWhyNot = "its boxes don't come back (no camera draws them?)";
            if (visWorking) { visWorking = false; ShowAllSeen(); }
            return;
        }
        if (!visWorking)
        {
            visWorking = true;
            ClearSeenMarker();
            foreach (var e in visEntries) e.St.Seen = e.St.InView = frame;
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: blood out of sight is no longer drawn (the GPU's first answer took {frame - visStartFrame} frames)");
        }
        if (!CameraPos(out Vector3 cam)) { ShowAllSeen(); return; }
        Vector3 f, r, u;
        float tv, th;
        try
        {
            var tr = viewCam.transform;
            f = tr.forward; r = tr.right; u = tr.up;
            tv = MathF.Tan(Math.Clamp(viewCam.fieldOfView, 10f, 160f) * 0.5f * MathF.PI / 180f);
            th = tv * Math.Clamp(viewCam.aspect, 0.3f, 4f);
        }
        catch { ShowAllSeen(); return; }

        foreach (var e in visEntries)
        {
            var st = e.St;
            if (st.Id < 0) continue;                                             // reused since the boxes were built
            int s = (int)visRaw[st.Id];
            if (s >= st.Since && s > st.Seen) st.Seen = s;
            float dx = e.Mid.x - cam.x, dy = e.Mid.y - cam.y, dz = e.Mid.z - cam.z;
            bool near = dx * dx + dy * dy + dz * dz < (e.Rad + 0.3f) * (e.Rad + 0.3f);   // maybe inside its box
            float z = dx * f.x + dy * f.y + dz * f.z;
            bool inView = z > 0f && MathF.Abs(dx * r.x + dy * r.y + dz * r.z) < z * th && MathF.Abs(dx * u.x + dy * u.y + dz * u.z) < z * tv;
            if (near && z > -e.Rad) st.Seen = frame;
            if (e.R == null) continue;                                           // wound pools: only seen or not
            if (near || !inView)
            {
                // Unity skips it itself while it is outside the view; on again, so it is there when
                // the player turns back
                st.InView = frame;
                if (st.Hidden) SetSeen(st, e.R, true);
            }
            else if (st.Hidden) { if (st.Seen >= st.HiddenAt) SetSeen(st, e.R, true); }
            else if (asked - Math.Max(st.Seen, Math.Max(st.InView, st.Since)) > HideAfter) SetSeen(st, e.R, false);
        }
    }

    private bool WoundsMoved()
    {
        int n = 0;
        foreach (var h in hollows)
        {
            if (h.View == null || n >= MaxVisWounds) continue;
            bool on = h.View.activeSelf;
            if (on != h.Vis.Id >= 0) return true;
            if (!on) continue;
            n++;
            if ((h.View.transform.position - h.Vis.At).sqrMagnitude > 0.04f * 0.04f) return true;
        }
        return false;
    }

    private void BuildSeenBoxes(int frame)
    {
        visBuiltAt = frame;
        visDirty = visUvDirty = false;
        visEntries.Clear();
        EnsureSeenMesh(1 + slots.Length - free.Count + settled.Count + ghosts.Count + MaxVisWounds);
        int had = visUsed;
        visUsed = 1;
        for (int k = 0; k < 8; k++)
        {
            visPos[k] = new Vector3((k & 1) - 0.5f, ((k >> 1) & 1) - 0.5f, 0f);
            visUv[k] = new Vector2(VisCanary, 1f);
        }
        foreach (var t in slots)
            if (t?.View != null) AddTileBox(t, t.View, t.Index, frame);
        foreach (var s in settled)
            if (s.View != null) AddTileBox(s.T, s.View, VisSettled + s.Slot, frame);
        // (ghosts are drawn as a few merged meshes now, too cheap to hide: FlowCore.Ghosts.cs)
        int w = 0;
        foreach (var h in hollows)
        {
            bool on = h.View != null && h.View.activeSelf && w < MaxVisWounds;
            if (!on) { h.Vis.Id = -1; continue; }
            var p = h.View.transform.position;
            // (a box round its middle: 0.5 m + the margin each way)
            AddSeenBox(VisWounds + w++, h.Vis, null, p, new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1), 0f, -0.2f, 0.1f, frame);
            h.Vis.At = p;
        }
        for (int i = visUsed * 8; i < had * 8; i++) { visPos[i] = default; visUv[i] = default; }   // boxes gone: collapsed
        int n = Math.Max(had, visUsed) * 8;
        CopyIn(visPos, visPosIl, n);
        CopyIn(visUv, visUvIl, n);
        visMesh.vertices = visPosIl;
        visMesh.uv = visUvIl;
        visMesh.bounds = new Bounds(Vector3.zero, new Vector3(2e4f, 2e4f, 2e4f));          // never outside the view itself
    }

    private void AddTileBox(Tile t, TileView v, int id, int frame) =>
        AddSeenBox(id, v.Vis, v.Renderer, t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0), t.U, t.N, t.V, S, t.Lo, t.Hi, frame);

    private void AddSeenBox(int id, VisState st, MeshRenderer r, Vector3 o, Vector3 u, Vector3 n, Vector3 v, float size, float lo, float hi, int frame)
    {
        if (id >= VisCanary || visUsed >= visCap) return;
        if (st.Id != id)
        {
            // (a tile that only moved to the settled store stays hidden if it was)
            st.Id = id;
            st.Since = frame;
            if (st.Hidden) st.HiddenAt = frame; else st.Seen = st.InView = frame;
        }
        float a = -VisMargin, b = size + VisMargin;
        lo -= 0.03f;
        hi += 0.3f;
        int i = visUsed++ * 8;
        for (int k = 0; k < 8; k++)
        {
            float x = (k & 1) == 0 ? a : b, y = (k & 2) == 0 ? lo : hi, z = (k & 4) == 0 ? a : b;
            visPos[i + k] = new Vector3(o.x + u.x * x + n.x * y + v.x * z, o.y + u.y * x + n.y * y + v.y * z, o.z + u.z * x + n.z * y + v.z * z);
            visUv[i + k] = new Vector2(id, st.Hidden ? 1f : 0f);
        }
        float half = (a + b) * 0.5f, mid = (lo + hi) * 0.5f, e = (b - a) * 0.5f, tall = (hi - lo) * 0.5f;
        visEntries.Add(new VisEntry
        {
            St = st, R = r,
            Mid = new Vector3(o.x + (u.x + v.x) * half + n.x * mid, o.y + (u.y + v.y) * half + n.y * mid, o.z + (u.z + v.z) * half + n.z * mid),
            Rad = MathF.Sqrt(2f * e * e + tall * tall)
        });
    }

    private void EnsureSeenMesh(int boxes)
    {
        if (boxes <= visCap) return;
        int cap = 256;
        while (cap < boxes) cap *= 2;
        cap = Math.Min(cap, 8191);                                  // 16-bit indices
        if (cap <= visCap) return;
        visCap = cap;
        visUsed = 0;
        visPos = new Vector3[cap * 8];
        visUv = new Vector2[cap * 8];
        visPosIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 8);
        visUvIl = new Il2CppStructArray<UnityEngine.Vector2>(cap * 8);
        RawArraysOk(visPosIl);
        var tri = new int[cap * 36];
        for (int i = 0; i < cap; i++)
            for (int k = 0; k < 36; k++) tri[i * 36 + k] = i * 8 + BoxTris[k];
        visMesh.Clear();
        visMesh.vertices = visPosIl;
        visMesh.uv = visUvIl;
        visMesh.triangles = tri;
    }

    private string SeenStatus()
    {
        string s = visWorking
            ? $"out of sight: {visHidden} of {visEntries.Count} patches in the view direction hidden ({(visStill ? "camera still: not drawn" : "camera moving: drawn coarse")}; went out of sight {visHides}, came back {visShows}, GPU answers {visReads})"
            : $"out of sight check {visWhyNot}";
        visHides = visShows = visReads = 0;
        return s;
    }
}
