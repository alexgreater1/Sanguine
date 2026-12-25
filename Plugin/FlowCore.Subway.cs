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
/// (154) The subway station's hazards ("Mind the Gap", OurMaps.Subway; [Interaction] SubwayHazards). Found by name in the map, as the editor
/// (UnityProject/Assets/SanguineMaps/Editor/SubwayHazards.cs) put it there: the express that comes through on the empty west track (.Train.cs), the
/// live third rails (.Rail.cs), the escalator, which runs and has teeth (.Escalator.cs). Worked with a key, levers and stops (163: FlowCore.Controls.cs) with the game's own buttons on them.
/// This file: finding it all, the boxes, blood on what moves.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool SubwayLive;
    private IntPtr sbMap;
    private Transform sbRoot, sbHold;
    private bool sbBroken, sbButtonsOk;
    private int sbErrors, sbLogs, sbStainsSL;
    private static int sbDepositsSL;
    private string sbHow = "";
    private readonly ControlBoard sbBoard = new();
    private readonly Dictionary<string, GameObject> sbParts = new();
    private Station tnSt, rlSt, esSt;

    // what the fluid never lies on (also in siteLoose, which the scans ask): the train's boxes and the escalator's steps -> what the blood stays on
    private static readonly Dictionary<IntPtr, Transform> sbLoose = new();
    private static readonly List<(Vector3 P, Transform On, float Ml)> sbBlood = new();

    /// <summary>blood laid on the train or on the escalator's steps: it goes along with them. true = taken care of here</summary>
    internal static bool SubwayDeposit(Vector3 p, Collider c, float ml)
    {
        if (!SubwayLive || c == null || sbLoose.Count == 0) return false;
        try { if (!sbLoose.TryGetValue(c.Pointer, out var on)) return false; sbDepositsSL++; if (on != null && sbBlood.Count < 64) sbBlood.Add((p, on, ml)); return true; }
        catch { return false; }
    }

    // a ray of ours from the grab, when the game's MachineButton couldn't be put on the buttons (GameHooks.GrabPrefix)
    internal static void PressSubwaySwitch()
    {
        var s = self;
        if (s != null && SubwayLive) s.PressBoard(s.sbBoard);
    }

    // ======================================================================== each frame
    private void UpdateSubway(float dt, float now)
    {
        if (sbBroken) { SubwayLive = false; sbBlood.Clear(); return; }
        try
        {
            var m = OurMaps.Subway;
            var live = m.Live;
            bool on = Settings.SubwayHazards.Value && m.Ours && live != null && !live.WasCollected;
            if (!on)
            {
                if (sbMap != IntPtr.Zero) DropSubway();
                SubwayLive = false;
                sbBlood.Clear();
                return;
            }
            if (live.Pointer != sbMap) SetupSubway(live, now);
            SubwayLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            if (dt <= 0f || (session != null && (session.InMenu || session.Paused))) return;
            dt = Math.Min(dt, 0.05f);
            StepControls(sbBoard, dt, now, SubwaySwitched);
            // (the dispatcher's lamp: a train is called; it flashes till it comes)
            if (tnSt != null) { bool called = tnState != 0; if (tnSt.Lit != called) { tnSt.Lit = called; ShowLamp(tnSt); } bool waits = tnState == 1, was = tnSt.Flash; tnSt.Flash = waits; if (was && !waits) ShowLamp(tnSt); }
            StepTrain(dt, now);
            StepRails(dt, now);
            StepEscalator(dt, now);
            foreach (var (p, t, ml) in sbBlood)
            {
                if (t == null || t.WasCollected) continue;
                float r = Math.Clamp(0.014f + 0.045f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.014f, 0.10f);
                if (tnFront != null && t.Pointer == tnFront.Pointer) FrontSplat(p, r * 1.4f); else SplatOn(t, p, r);
                sbStainsSL++;
            }
            sbBlood.Clear();
            ShowBlockBlood();
        }
        catch (Exception e)
        {
            sbBlood.Clear();
            if (++sbErrors < 3) { Plugin.L.LogWarning($"Sanguine: the subway's hazards: {e}"); return; }
            sbBroken = true;
            SubwayLive = false;
            Plugin.L.LogWarning($"Sanguine: the subway's hazards turned off: {e.Message}");
        }
    }

    // ======================================================================== found in the map
    private void SetupSubway(GameObject live, float now)
    {
        DropSubway();
        sbMap = live.Pointer;
        sbRoot = live.transform;
        var hold = new GameObject("Sanguine subway");
        sbHold = hold.transform;
        sbHold.SetParent(sbRoot, false);
        sbHold.position = UnityEngine.Vector3.zero;
        sbHold.rotation = Quaternion.identity;
        var sw = new Dictionary<string, (Transform On, Transform Off)>();
        var lamps = new Dictionary<string, Transform>();
        var steps = new List<(int I, Transform T)>();
        var at = new Dictionary<string, Transform>();
        Transform parts = null;
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Switch ") || nm.StartsWith("Lamp ") || nm.StartsWith("Needle ")) continue;
                if (nm.StartsWith("Escalator step ") && int.TryParse(nm.Substring(15), out int no)) { steps.Add((no, c)); continue; }
                switch (nm)
                {
                    case "Hazard parts": parts = c; continue;
                    case "Running train": case "Train hull": case "Boards arriving": at[nm] = c; continue;
                    case "Escalator foot": case "Escalator top": case "Third rail W from": case "Third rail W to": case "Third rail E from": case "Third rail E to": at[nm] = c; break;
                }
                if (depth < 7) Walk(c, depth + 1);
            }
        }
        Walk(sbRoot, 0);
        for (int i = 0; parts != null && i < parts.childCount; i++) { var c = parts.GetChild(i); sbParts[c.name ?? ""] = c.gameObject; }
        Transform At(string n) => at.TryGetValue(n, out var t) ? t : null;

        // their colliders and renderers (no GetComponent in this game: listed, matched by their object; the train is switched off: listed too)
        var cols = new Dictionary<IntPtr, Collider>();
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<BoxCollider>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++) { if (all[i] == null) continue; var col = new Collider(all[i].Pointer); cols[col.gameObject.Pointer] = col; }
        }
        catch { }
        var rends = new Dictionary<IntPtr, MeshRenderer>();
        try
        {
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++) { if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); rends[r.gameObject.Pointer] = r; }
        }
        catch { }
        Collider ColOf(Transform t) => t != null && cols.TryGetValue(t.gameObject.Pointer, out var c) ? c : null;
        MeshRenderer RendOf(Transform t) => t != null && rends.TryGetValue(t.gameObject.Pointer, out var r) ? r : null;

        // what works them
        ReadControls(sbBoard, sbRoot);
        tnSt = sbBoard.Of("Train"); rlSt = sbBoard.Of("Rail"); esSt = sbBoard.Of("Escalator");
        foreach (var st in sbBoard.Stations) st.Running = true;      // (the timetable, the current and the escalator are on from the start)

        string trainHow = SetupTrain(At("Running train"), At("Train hull"), At("Boards arriving"), ColOf, RendOf, now);
        string railHow = SetupRails(At("Third rail W from"), At("Third rail E from"));
        string escHow = SetupEscalator(steps, At("Escalator foot"), At("Escalator top"), ColOf, RendOf);
        foreach (var st in sbBoard.Stations) ShowLamp(st);
        sbHow = $"{sbBoard.How}, {trainHow}; {railHow}; {escHow}; parts to put in {sbParts.Count}{(parts == null ? " (no 'Hazard parts' in the map: an old bundle?)" : "")}";
        Plugin.L.LogInfo($"Sanguine: the subway's hazards ready: {sbHow}");
    }

    private void DropSubway()
    {
        sbBoard.Clear();
        tnSt = rlSt = esSt = null;
        foreach (var k in sbLoose.Keys) siteLoose.Remove(k);
        sbLoose.Clear();
        DropTrain(); DropRails(); DropEscalator();
        sbParts.Clear();
        sbMap = IntPtr.Zero; sbRoot = sbHold = null;
    }

    private void SubwayLoose(Collider c, Transform on) { if (c == null) return; siteLoose.Add(c.Pointer); sbLoose[c.Pointer] = on; }

    private GameObject SubwayPart(string part)
    {
        if (sbHold == null || !sbParts.TryGetValue(part, out var t) || t == null) return null;
        try
        {
            var go = new GameObject(Object.Instantiate((Object)t, sbHold, false).Pointer);
            go.SetActive(false);
            return go;
        }
        catch (Exception e) { if (sbLogs++ < 20) Plugin.L.LogWarning($"Sanguine: '{part}' couldn't be put in: {e.Message}"); return null; }
    }

    // ======================================================================== the boxes
    private void SubwaySwitched(Station s, int want, string by)
    {
        string did = s == tnSt ? TrainButton(want > 0, Time.time) : s == rlSt ? RailButton(want > 0, Time.time) : s == esSt ? EscalatorButton(want) : "";
        ShowLamp(s);
        if (did.Length > 0) SanguineMenu.Note(did, 2.2f);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the subway's {s.Name}, {by}: {did}");
    }

    // his parts and the pieces they broke into, as they are now
    private readonly List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> sbPartsOf = new();
    private List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> PartsNow(RagdollBody b)
    {
        sbPartsOf.Clear();
        var ps = b.Parts;
        for (int i = 0; ps != null && i < ps.Count; i++)
        {
            var z = ps[i];
            if (z == null) continue;
            var rb = z.Body;
            var sh = z.Shape;
            if (rb != null && sh != null && rb.detectCollisions) sbPartsOf.Add((z, rb, sh, false));
            int k = 0;
            for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) { var r = q.Body; var s = q.Shape; if (r != null && s != null && r.detectCollisions && (rb == null || r.Pointer != rb.Pointer)) sbPartsOf.Add((z, r, s, true)); }
        }
        return sbPartsOf;
    }

    /// <summary>(179) the same as a list of its own, for a loop that calls anything that may look at a body's parts itself: PartsNow hands out ONE list, and a loop over it breaks when it is
    /// filled again (the ski town's ice: every hazard of the map was off after it)</summary>
    private readonly Stack<List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>> partLists = new();
    private readonly List<List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>> partListsOut = new();
    private int partListsFrame;
    private List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> PartsOwn(RagdollBody b)
    {
        int f = Time.frameCount;
        if (f != partListsFrame) { partListsFrame = f; foreach (var q in partListsOut) partLists.Push(q); partListsOut.Clear(); }       // (all of the last frame's are free again)
        var l = partLists.Count > 0 ? partLists.Pop() : new List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)>(24);
        l.Clear(); l.AddRange(PartsNow(b)); partListsOut.Add(l);
        return l;
    }

    private string SubwayStatus()
    {
        if (!Settings.SubwayHazards.Value) return "subway hazards off";
        if (sbMap == IntPtr.Zero) return sbBroken ? "subway hazards broken (see the warning)" : "subway hazards: not on that map";
        string s = $"subway: {sbHow}; {sbBoard.Status()}; {TrainStatus()}; {RailStatus()}; {EscalatorStatus()}; blood on what moves {sbStainsSL} (deposits left out {sbDepositsSL})";
        sbStainsSL = sbDepositsSL = 0;
        return s;
    }
}