using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (148) The building site's hazards ("Hard Hat Area", OurMaps.Site; [Interaction] SiteHazards). Found by name in the map, as the editor
/// (Construction.cs) lays them out:
///  - bare reinforcing bars ("Bars N", a marker "Bar" at each tip): somebody falling on one is run through on it by the game's own impaler
///    (ImpactLab.Impaler), put on the bars only while a CARL is near them; the wounds, blood and sounds are ours (FlowCore.Site.Bars.cs);
///  - the open lift shaft ("Shaft min/max", "Shaft water", "Shaft board N"): boards across its doorways knocked out by who is thrown at them or a
///    shot, bars and standing water at its bottom (the same file);
///  - the crane's load ("Crane load/slings/rope/hook"): let go with its remote (red) or by a shot through a sling, it comes down on who stands under it
///    and breaks up into its blocks; green brings the next one (FlowCore.Site.Crane.cs);
///  - the table saw ("Table saw blade") and the concrete mixer ("Mixer drum/mouth") (FlowCore.Site.Saw.cs);
///  - the pad of wet concrete ("Wet concrete", "Wet min/max"): who falls in sinks, drowns, and is set fast in it (FlowCore.Site.Wet.cs).
/// The boxes are pressed as the steel works' are (the game's own MachineButton, FlowCore.Factory.cs).
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool SiteLive;
    private IntPtr stMap;
    private Transform stRoot, stHold;
    private bool stBroken;
    private int stErrors, stLogs;
    private string stHow = "";
    private readonly ControlBoard stBoard = new();
    private Station crSt, tsSt, mxSt;

    // what the fluid never lies on: the bars, boards, the load and its blocks, the mixer's drum, the wet concrete
    private static readonly HashSet<IntPtr> siteLoose = new();
    // .. and what blood landing on it stays on as a stain of its own, going along with it
    private static readonly Dictionary<IntPtr, Transform> siteStainOn = new();
    private static readonly Dictionary<IntPtr, Transform> siteBlockOf = new();      // (the load's broken blocks, by their Rigidbody)
    private static IntPtr stWetCol;
    private static readonly List<(Vector3 P, Vector3 N, Transform On, bool Wet, float Ml)> siteBlood = new();
    private static int siteDepositsSL;
    private static readonly List<ShotLine> siteShots = new();
    private float stStainAt;
    private int stStainsSL;

    internal static bool IsSiteLoose(Collider c)
    {
        if (siteLoose.Count == 0 || c == null) return false;
        try { return siteLoose.Contains(c.Pointer); } catch { return false; }
    }

    /// <summary>blood the game lays on one of them, or into the shaft's water: true = taken care of here</summary>
    internal static bool SiteDeposit(Vector3 p, Vector3 n, Collider c, float ml)
    {
        if (SubwayLive && SubwayDeposit(p, c, ml)) return true;           // (154) the subway's train and escalator
        if (SnowLive && SnowDeposit(p, c, ml)) return true;               // (178) the ski town's machines
        if (HospitalLive && HospitalDeposit(p, c, ml)) return true;       // (161) the hospital's robot, lift and rollers
        if (!SiteLive || c == null) return false;
        if (shOk && p.x > shMin.x && p.x < shMax.x && p.z > shMin.z && p.z < shMax.z && p.y < shWaterY + 0.03f) { shBlood += ml; siteDepositsSL++; return true; }
        IntPtr cp;
        try { cp = c.Pointer; } catch { return false; }
        Transform on = null;
        if (!siteLoose.Contains(cp))
        {
            if (siteBlockOf.Count == 0) return false;
            try { var rb = c.attachedRigidbody; if (rb == null || !siteBlockOf.TryGetValue(rb.Pointer, out on)) return false; } catch { return false; }
        }
        else siteStainOn.TryGetValue(cp, out on);
        siteDepositsSL++;
        if (on != null && siteBlood.Count < 64) siteBlood.Add((p, n, on, cp == stWetCol, ml));
        return true;
    }

    // a ray of ours from the grab, when the game's MachineButton couldn't be put on the buttons (GameHooks.GrabPrefix)
    internal static void PressSiteSwitch()
    {
        var s = self;
        if (s != null && SiteLive) s.PressBoard(s.stBoard);
    }

    // ======================================================================== each frame
    private void UpdateSite(float dt, float now)
    {
        if (stBroken) { SiteLive = false; siteBlood.Clear(); siteShots.Clear(); return; }
        try
        {
            var m = OurMaps.Site;
            var live = m.Live;
            bool on = Settings.SiteHazards.Value && m.Ours && live != null && !live.WasCollected;
            if (!on)
            {
                if (stMap != IntPtr.Zero) DropSite();
                SiteLive = false;
                siteBlood.Clear(); siteShots.Clear();
                return;
            }
            if (live.Pointer != stMap) SetupSite(live);
            SiteLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            bool paused = dt <= 0f || (session != null && (session.InMenu || session.Paused));
            if (paused) return;
            dt = Math.Min(dt, 0.05f);
            StepControls(stBoard, dt, now, SiteSwitched);
            StepSiteShots(now);
            StepBars(dt, now);
            StepShaft(dt, now);
            StepCrane(dt, now);
            StepTableSaw(dt, now);
            StepMixer(dt, now);
            StepWet(dt, now);
            StepGobs(dt, now);
            LaySiteStains(now);
            ShowBlockBlood();
            siteBlood.Clear();
            siteShots.Clear();
        }
        catch (Exception e)
        {
            siteBlood.Clear(); siteShots.Clear();
            if (++stErrors < 3) { Plugin.L.LogWarning($"Sanguine: the building site's hazards: {e}"); return; }
            stBroken = true;
            SiteLive = false;
            Plugin.L.LogWarning($"Sanguine: the building site's hazards turned off: {e.Message}");
        }
    }

    // ======================================================================== found in the map
    private void SetupSite(GameObject live)
    {
        DropSite();
        stMap = live.Pointer;
        stRoot = live.transform;
        var hold = new GameObject("Sanguine site");
        stHold = hold.transform;
        stHold.SetParent(stRoot, false);
        stHold.position = UnityEngine.Vector3.zero;
        stHold.rotation = Quaternion.identity;
        var bars = new List<Transform>();
        var boards = new List<Transform>();
        Transform sMin = null, sMax = null, sWater = null, cLoad = null, cSlings = null, cRope = null, cHook = null, cTop = null, cTrolley = null, saw = null, drum = null, mouth = null, wet = null, wMin = null, wMax = null, parts = null;
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Switch ") || nm.StartsWith("Lamp ") || nm.StartsWith("Needle ")) continue;
                if (nm.StartsWith("Bars ")) { bars.Add(c); continue; }
                if (nm.StartsWith("Shaft board ")) { boards.Add(c); continue; }
                switch (nm)
                {
                    case "Shaft min": sMin = c; break;
                    case "Shaft max": sMax = c; break;
                    case "Shaft water": sWater = c; break;
                    case "Crane load": cLoad = c; break;
                    case "Crane slings": cSlings = c; break;
                    case "Crane rope": cRope = c; break;
                    case "Crane hook": cHook = c; break;
                    case "Crane top": cTop = c; break;
                    case "Crane trolley": cTrolley = c; break;
                    case "Table saw blade": saw = c; break;
                    case "Mixer drum": drum = c; break;
                    case "Mixer mouth": mouth = c; break;
                    case "Wet concrete": wet = c; break;
                    case "Wet min": wMin = c; break;
                    case "Wet max": wMax = c; break;
                    case "Hazard parts": parts = c; continue;
                }
                if (depth < 7) Walk(c, depth + 1);
            }
        }
        Walk(stRoot, 0);
        for (int i = 0; parts != null && i < parts.childCount; i++) { var c = parts.GetChild(i); stParts[c.name ?? ""] = c.gameObject; }

        // their colliders and renderers (no GetComponent in this game: listed, matched by their object)
        var cols = new Dictionary<IntPtr, Collider>();
        foreach (var type in new[] { Il2CppType.Of<BoxCollider>(), Il2CppType.Of<MeshCollider>() })
        {
            try
            {
                var all = Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    var col = new Collider(all[i].Pointer);
                    cols[col.gameObject.Pointer] = col;
                }
            }
            catch { }
        }
        var rends = new Dictionary<IntPtr, MeshRenderer>();
        try
        {
            // (the twins of the bars that show in his wounds are switched off: listed too)
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                var r = new MeshRenderer(rs[i].Pointer);
                rends[r.gameObject.Pointer] = r;
            }
        }
        catch { }
        Collider ColOf(Transform t) => t != null && cols.TryGetValue(t.gameObject.Pointer, out var c) ? c : null;
        MeshRenderer RendOf(Transform t) => t != null && rends.TryGetValue(t.gameObject.Pointer, out var r) ? r : null;

        // what works them
        ReadControls(stBoard, stRoot);
        crSt = stBoard.Of("Crane"); tsSt = stBoard.Of("Saw"); mxSt = stBoard.Of("Mixer");

        string barHow = SetupBars(bars, ColOf, RendOf);
        string shaftHow = SetupShaft(sMin, sMax, sWater, boards, ColOf, RendOf);
        string craneHow = SetupCrane(cLoad, cSlings, cRope, cHook, cTop, cTrolley, ColOf);
        string sawHow = SetupTableSaw(saw);
        string mixHow = SetupMixer(drum, mouth, ColOf);
        string wetHow = SetupWet(wet, wMin, wMax, ColOf);
        foreach (var st in stBoard.Stations) ShowLamp(st);
        stHow = $"{stBoard.How}, {barHow}; {shaftHow}; {craneHow}; {sawHow}; {mixHow}; {wetHow}; parts to put in {stParts.Count}{(parts == null ? " (no 'Hazard parts' in the map: an old bundle?)" : "")}";
        Plugin.L.LogInfo($"Sanguine: the building site's hazards ready: {stHow}");
    }

    private void DropSite()
    {
        stBoard.Clear();
        crSt = tsSt = mxSt = null;
        siteLoose.Clear(); siteStainOn.Clear(); siteBlockOf.Clear(); stWetCol = IntPtr.Zero;
        DropBars();
        DropShaft();
        DropCrane();
        DropSawAndMixer();
        DropWet();
        gobs.Clear(); gobPool.Clear();
        stParts.Clear();
        stMap = IntPtr.Zero; stRoot = stHold = null;
    }

    // ======================================================================== the boxes
    private void SiteSwitched(Station s, int want, string by)
    {
        // (164: its left stick takes it over)
        if (want == 2) { if (s == crSt) { string how = DriveCrane(Time.time); if (how.Length > 0) SanguineMenu.Note(how, 2.8f); } return; }
        if (s == crSt) { CraneButton(want > 0, by, Time.time); return; }
        if (s.Running == want > 0) return;
        s.Running = want > 0;
        ShowLamp(s);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the building site's {(s == tsSt ? "table saw" : s == mxSt ? "concrete mixer" : s.Name)} switched {(want > 0 ? "ON" : "off")} ({by})");
    }

    // ======================================================================== shots: at the slings and the boards
    private void StepSiteShots(float now)
    {
        if (siteShots.Count == 0) return;
        foreach (var s in siteShots) { if (ShotAtCrane(s, now)) break; }
        foreach (var s in siteShots) ShotAtBoards(s, now);
    }

    // how near a line from `from` along the unit `dir`, `far` long, passes to the stretch a..b
    private static float LineToStretch(Vector3 from, Vector3 dir, float far, Vector3 a, Vector3 b, out Vector3 at)
    {
        Vector3 v = b - a, w = from - a;
        float bb = Dot(dir, v), cc = Dot(v, v), d = Dot(dir, w), e = Dot(v, w), den = cc - bb * bb;
        float s = den > 1e-8f ? (bb * e - cc * d) / den : 0f;
        s = Math.Clamp(s, 0f, far);
        float t = cc > 1e-10f ? Math.Clamp((e + bb * s) / cc, 0f, 1f) : 0f;
        s = Math.Clamp(Dot(a + v * t - from, dir), 0f, far);
        at = a + v * t;
        return (from + dir * s - at).magnitude;
    }

    // ======================================================================== the parts the map brings along (templates under its "Hazard parts")
    private readonly Dictionary<string, GameObject> stParts = new();
    private GameObject SitePart(string part, Vector3 p, Quaternion q, bool show = true)
    {
        if (stHold == null || !stParts.TryGetValue(part, out var t) || t == null) return null;
        try
        {
            var go = new GameObject(Object.Instantiate((Object)t, stHold, false).Pointer);
            go.transform.position = p;
            go.transform.rotation = q;
            go.SetActive(show);
            return go;
        }
        catch (Exception e) { if (stLogs++ < 20) Plugin.L.LogWarning($"Sanguine: '{part}' couldn't be put in: {e.Message}"); return null; }
    }

    // ---------------------------------------------------------------- gobs of concrete, slop and sawdust: thrown, flattening where they land
    private sealed class Gob { public GameObject Go; public string Kind, Lands; public Vector3 P, V, Spin; public float Born, Until; public bool Down; }
    private readonly List<Gob> gobs = new();
    private readonly Dictionary<string, Stack<GameObject>> gobPool = new();
    private int gobsSL;
    private const int MaxGobs = 90;

    private GameObject GobPart(string kind, Vector3 p, Quaternion q)
    {
        if (gobPool.TryGetValue(kind, out var st))
            while (st.Count > 0)
            {
                var go = st.Pop();
                if (go == null || go.WasCollected) continue;
                go.transform.SetPositionAndRotation(p, q);
                go.SetActive(true);
                return go;
            }
        return SitePart(kind, p, q);
    }
    private void GobAway(Gob g)
    {
        if (g.Go == null || g.Go.WasCollected) return;
        g.Go.SetActive(false);
        if (!gobPool.TryGetValue(g.Kind, out var st)) gobPool[g.Kind] = st = new Stack<GameObject>();
        st.Push(g.Go);
    }

    // kind: "Gob", "Slop" or "Dust"; size 0..2
    private void ThrowGob(string kind, int size, Vector3 p, Vector3 v, float now)
    {
        string name = $"{kind} {size}";
        while (gobs.Count >= MaxGobs) { int i = 0; for (int k = 1; k < gobs.Count; k++) if (gobs[k].Born < gobs[i].Born) i = k; GobAway(gobs[i]); gobs.RemoveAt(i); }
        var go = GobPart(name, p, Quaternion.Euler(360f * Rand(), 360f * Rand(), 360f * Rand()));
        if (go == null) return;
        gobs.Add(new Gob { Go = go, Kind = name, Lands = kind == "Gob" ? $"Splat {size}" : kind == "Slop" ? $"Slop splat {size}" : null, P = p, V = v, Spin = RandomDir() * (200f + 500f * Rand()), Born = now, Until = now + 4f });
        gobsSL++;
    }

    private void StepGobs(float dt, float now)
    {
        if (gobs.Count == 0) return;
        int mask = SurfacesMask();
        for (int i = gobs.Count - 1; i >= 0; i--)
        {
            var g = gobs[i];
            if (g.Go == null || g.Go.WasCollected) { gobs.RemoveAt(i); continue; }
            if (now > g.Until) { GobAway(g); gobs.RemoveAt(i); continue; }
            if (g.Down) continue;
            g.V += new Vector3(0f, -9.81f * dt, 0f);
            if (g.Lands == null) g.V = g.V * MathF.Exp(-2.5f * dt);      // (sawdust: the air slows it)
            Vector3 step = g.V * dt;
            float sm = step.magnitude;
            if (sm > 1e-5f && Physics.Raycast(g.P, step, out RaycastHit hit, sm + 0.008f, mask, QueryTriggerInteraction.Ignore))
            {
                Vector3 hp = hit.point, hn = hit.normal;
                if (g.Lands == null)
                {
                    // sawdust lies where it falls
                    if (hn.y < 0.5f) { g.V = new Vector3(0f, -0.3f, 0f); g.P = hp + hn * 0.01f; continue; }
                    g.Down = true; g.Until = now + 45f + 30f * Rand();
                    g.Go.transform.position = hp + hn * 0.002f;
                    continue;
                }
                GobAway(g);
                var f = Unit(Cross(hn, MathF.Abs(hn.y) < 0.9f ? Vector3.up : Vector3.right));
                float a = 6.2832f * Rand();
                f = f * MathF.Cos(a) + Cross(hn, f) * MathF.Sin(a);
                var flat = GobPart(g.Lands, hp + hn * 0.0015f, BasisRotation(Cross(hn, f), hn, f));
                if (flat == null) { gobs.RemoveAt(i); continue; }
                g.Go = flat; g.Kind = g.Lands; g.Down = true; g.Until = now + 60f + 40f * Rand();
                continue;
            }
            g.P += step;
            g.Go.transform.position = g.P;
            g.Go.transform.Rotate(g.Spin * dt, Space.World);
        }
    }

    // ---------------------------------------------------------------- blood on what moves: stains of its own that go along
    private void LaySiteStains(float now)
    {
        if (siteBlood.Count == 0) return;
        foreach (var (p, n, t, wet, ml) in siteBlood)
        {
            if (t == null || t.WasCollected) continue;
            // (149: on the crane's blocks it is in their own surface)
            if (SplatOn(t, p, Math.Clamp(0.012f + 0.042f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.012f, 0.08f))) { stStainsSL++; continue; }
            if (now < stStainAt || printMat == null) continue;
            stStainAt = now + 0.07f;
            var at = wet ? new Vector3(p.x, WetTop(p.x, p.z), p.z) : p;
            if (PutStuckStain(t, at, n, Math.Clamp(0.018f + 0.045f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.018f, 0.09f), Math.Clamp(0.55f + ml, 0.55f, 1.2f), default) != null) stStainsSL++;
        }
    }

    // ======================================================================== status line
    private string SiteStatus()
    {
        if (!Settings.SiteHazards.Value) return "building site hazards off";
        if (stMap == IntPtr.Zero) return stBroken ? "building site hazards broken (see the warning)" : "building site hazards: not on that map";
        string s = $"building site: {stHow}; {DriveStatus()}; {stBoard.Status()}; {BarStatus()}; {ShaftStatus()}; {CraneStatus()}; {SawStatus()}; {MixerStatus()}; {WetStatus()}; " +
                   $"gobs and dust thrown {gobsSL} (now {gobs.Count}), blood on what moves {stStainsSL} stains (deposits left out {siteDepositsSL})";
        gobsSL = stStainsSL = siteDepositsSL = 0;
        return s;
    }
}
