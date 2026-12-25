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
/// (161) The hospital's hazards ("Toe Tag", OurMaps.Morgue; [Interaction] HospitalHazards). Found by name in the map, as the editor put it there
/// (UnityProject/Assets/SanguineMaps/Editor/MorgueRooms.cs, MorgueHazards.cs): the operating table with its straps and the robot over it
/// (FlowCore.Surgeon.cs), the lift (.Hospital.Lift.cs), the crematory's retort and the laundry's ironer (.Hospital.Fire.cs), the MRI's magnet
/// (.Hospital.Magnet.cs). Worked by a touch screen, call buttons and panels (162) with the game's own buttons on them. This file: finding it all, the boxes, blood on what moves.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool HospitalLive;
    private IntPtr hpMap;
    private Transform hpRoot, hpHold;
    private bool hpBroken, hpButtonsOk;
    private int hpErrors, hpLogs, hpSwitchedSL, hpOwnPressSL, hpStainsSL;
    private static int hpDepositsSL;
    private string hpHow = "";
    private readonly List<Station> hpStations = new();
    // (162) what is touched or pressed instead of a yellow box: "Touch <name>" in the map, a collider with what lights up on it ("Lit"), what covers it once it can't be
    // done any more ("Gone") and what is pushed in ("Cap")
    private sealed class Touch { public string Name; public Transform T; public GameObject LitGo, GoneGo; public bool IsLit, IsGone, Pending; public MachineButton B; public int Seen, Presses; }
    private readonly Dictionary<string, Touch> hpTouch = new();
    private readonly Dictionary<IntPtr, Touch> hpTouchCols = new();
    private static void TouchLit(Touch t, bool on) { if (t.IsLit == on || t.LitGo == null) return; t.IsLit = on; t.LitGo.SetActive(on); }
    private static void TouchGone(Touch t, bool on) { if (t.IsGone == on || t.GoneGo == null) return; t.IsGone = on; t.GoneGo.SetActive(on); }
    private void TouchLight(string n, bool on) { if (hpTouch.TryGetValue(n, out var t)) TouchLit(t, on); }
    private readonly Dictionary<IntPtr, (Station S, bool On)> hpSwitchCols = new();
    private readonly Dictionary<string, Transform> hpAt = new();
    private readonly Dictionary<IntPtr, Collider> hpCols = new();
    private readonly Dictionary<IntPtr, MeshRenderer> hpRends = new();
    private readonly Dictionary<IntPtr, Light> hpLights = new();

    // what moves: the fluid never lies on it, blood landing there stays on it
    private static readonly Dictionary<IntPtr, Transform> hpLoose = new();
    private static readonly List<(Vector3 P, Transform On, float Ml)> hpBlood = new();
    internal static bool HospitalDeposit(Vector3 p, Collider c, float ml)
    {
        if (!HospitalLive || c == null || hpLoose.Count == 0) return false;
        try { if (!hpLoose.TryGetValue(c.Pointer, out var on)) return false; hpDepositsSL++; if (on != null && hpBlood.Count < 64) hpBlood.Add((p, on, ml)); return true; }
        catch { return false; }
    }
    private void HospitalLoose(Transform t, Transform on = null)
    {
        if (HpCol(t) is not { } c) return;
        siteLoose.Add(c.Pointer);
        hpLoose[c.Pointer] = on ?? t;
        if (HpRend(on ?? t) is { } r) blockBlood[(on ?? t).Pointer] = new BlockBlood { Mr = r };
    }

    internal static void PressHospitalSwitch()
    {
        var s = self;
        if (s == null || !HospitalLive || s.hpButtonsOk || s.hpSwitchCols.Count + s.hpTouchCols.Count == 0 || s.viewCam == null) return;
        try
        {
            var t = s.viewCam.transform;
            if (!Physics.Raycast(t.position, t.forward, out RaycastHit hit, 4f, unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore)) return;
            var c = hit.collider;
            if (c != null && s.hpSwitchCols.TryGetValue(c.Pointer, out var sw)) { sw.S.Pending = sw.On ? 1 : -1; s.hpOwnPressSL++; }
            else if (c != null && s.hpTouchCols.TryGetValue(c.Pointer, out var to)) { to.Pending = true; s.hpOwnPressSL++; }
        }
        catch { }
    }

    private Transform HpAt(string n) => hpAt.TryGetValue(n, out var t) ? t : null;
    private Collider HpCol(Transform t) => t != null && hpCols.TryGetValue(t.gameObject.Pointer, out var c) ? c : null;
    private MeshRenderer HpRend(Transform t) => t != null && hpRends.TryGetValue(t.gameObject.Pointer, out var r) ? r : null;
    private void HpSay(string what) { if (Settings.DebugLog.Value && hpLogs++ < 160) Plugin.L.LogInfo("Sanguine: " + what); }

    // a thing of the map moved by us: a body the physics know is moved from outside
    private static Rigidbody Kinematic(Transform t)
    {
        var rb = new Rigidbody(t.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
        rb.isKinematic = true;
        rb.useGravity = false;
        return rb;
    }

    // ======================================================================== each frame
    private void UpdateHospital(float dt, float now)
    {
        if (hpBroken) { HospitalLive = false; hpBlood.Clear(); return; }
        try
        {
            var m = OurMaps.Morgue;
            var live = m.Live;
            bool on = Settings.HospitalHazards.Value && m.Ours && live != null && !live.WasCollected;
            if (!on)
            {
                if (hpMap != IntPtr.Zero) DropHospital();
                HospitalLive = false;
                hpBlood.Clear();
                return;
            }
            if (live.Pointer != hpMap) SetupHospital(live, now);
            HospitalLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            if (dt <= 0f || (session != null && (session.InMenu || session.Paused))) return;
            dt = Math.Min(dt, 0.05f);
            StepHospitalStations(now);
            StepDoses(dt, now);
            StepTable(dt, now);
            StepSurgeon(dt, now);
            StepClaw(dt, now);
            StepAcid(dt, now);
            UpdateFrost(dt, now);
            StepSewing(dt, now);
            StepShock(dt, now);
            StepLights(now);
            StepDoors(dt, now);
            StepLift(dt, now);
            StepRetort(dt, now);
            StepIroner(dt, now);
            StepMagnet(dt, now);
            foreach (var (p, t, ml) in hpBlood)
            {
                if (t == null || t.WasCollected) continue;
                if (SplatOn(t, p, Math.Clamp(0.014f + 0.045f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.014f, 0.10f))) hpStainsSL++;
            }
            hpBlood.Clear();
            ShowBlockBlood();
        }
        catch (Exception e)
        {
            hpBlood.Clear();
            if (++hpErrors < 3) { Plugin.L.LogWarning($"Sanguine: the hospital's hazards: {e}"); return; }
            hpBroken = true;
            HospitalLive = false;
            Plugin.L.LogWarning($"Sanguine: the hospital's hazards turned off: {e.Message}");
        }
    }

    // ======================================================================== found in the map
    private void SetupHospital(GameObject live, float now)
    {
        DropHospital();
        hpMap = live.Pointer;
        hpRoot = live.transform;
        var hold = new GameObject("Sanguine hospital");
        hpHold = hold.transform;
        hpHold.SetParent(hpRoot, false);
        hpHold.position = UnityEngine.Vector3.zero;
        hpHold.rotation = Quaternion.identity;
        var sw = new Dictionary<string, (Transform On, Transform Off)>();
        var lamps = new Dictionary<string, Transform>();
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm == "Cells") continue;
                if (nm.StartsWith("Switch "))
                {
                    string rest = nm.Substring(7);
                    if (rest.EndsWith(" on")) { string k = rest.Substring(0, rest.Length - 3); sw.TryGetValue(k, out var v); sw[k] = (c, v.Off); }
                    else if (rest.EndsWith(" off")) { string k = rest.Substring(0, rest.Length - 4); sw.TryGetValue(k, out var v); sw[k] = (v.On, c); }
                    continue;
                }
                if (nm.StartsWith("Lamp ")) { lamps[nm.Substring(5)] = c; continue; }
                if (nm.StartsWith("Touch "))
                {
                    var tc = new Touch { Name = nm.Substring(6), T = c };
                    var li = c.Find("Lit"); var go = c.Find("Gone");
                    if (li != null) { tc.LitGo = li.gameObject; tc.LitGo.SetActive(false); }
                    if (go != null) { tc.GoneGo = go.gameObject; tc.GoneGo.SetActive(false); }
                    hpTouch[tc.Name] = tc;
                    continue;
                }
                if (nm.StartsWith("Door leaf ") || nm.StartsWith("Door open ") || nm.StartsWith("Strap ") || nm.StartsWith("Table ") || nm.StartsWith("Surgeon") || nm.StartsWith("Claw") || nm.StartsWith("Surgical lamp") || nm.StartsWith("Lift ") || nm.StartsWith("Retort") || nm.StartsWith("Ironer roller") || nm.StartsWith("Magnet ") || nm == "Charging table" || nm == "MRI" || nm == "Theatre dark") hpAt[nm] = c;
                if (depth < 7) Walk(c, depth + 1);
            }
        }
        Walk(hpRoot, 0);
        try
        {
            foreach (var ty in new[] { Il2CppType.Of<BoxCollider>(), Il2CppType.Of<MeshCollider>() })
            {
                var all = Object.FindObjectsByType(ty, FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; all != null && i < all.Length; i++) { if (all[i] == null) continue; var col = new Collider(all[i].Pointer); hpCols[col.gameObject.Pointer] = col; }
            }
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++) { if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); hpRends[r.gameObject.Pointer] = r; }
            var ls = Object.FindObjectsByType(Il2CppType.Of<Light>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; ls != null && i < ls.Length; i++) { if (ls[i] == null) continue; var l = new Light(ls[i].Pointer); hpLights[l.gameObject.Pointer] = l; }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the hospital's things couldn't all be listed: {e.Message}"); }

        int buttons = 0, buttonFails = 0;
        var kept = new List<GameObject>();
        var had = ButtonsThere(kept);
        string buttonWhy = "";
        foreach (var kv in sw)
        {
            var st = new Station { Name = kv.Key, On = kv.Value.On, Off = kv.Value.Off };
            if (lamps.TryGetValue(kv.Key, out var lt) && HpRend(lt) is { } lr) { try { st.Lamp = lr.material; st.Lamp0 = st.Lamp.GetColor("_EmissionColor"); } catch { st.Lamp = null; } }
            foreach (var (tr, isOn) in new[] { (st.On, true), (st.Off, false) })
            {
                if (tr == null) continue;
                if (HpCol(tr) is { } bc) hpSwitchCols[bc.Pointer] = (st, isOn);
                try
                {
                    var mb = ButtonOn(tr, had);
                    if (isOn) { st.BOn = mb; st.SeenOn = mb.Presses; } else { st.BOff = mb; st.SeenOff = mb.Presses; }
                    buttons++;
                }
                catch (Exception e) { buttonFails++; buttonWhy = e.Message; }
            }
            hpStations.Add(st);
        }
        foreach (var tc in hpTouch.Values)
        {
            if (HpCol(tc.T) is { } bc) hpTouchCols[bc.Pointer] = tc;
            try
            {
                var mb = ButtonOn(tc.T, had);
                tc.B = mb; tc.Seen = mb.Presses;
                buttons++;
            }
            catch (Exception e) { buttonFails++; buttonWhy = e.Message; }
        }
        GC.KeepAlive(kept);
        // (what has a lamp but no box of its own)
        foreach (var kv in lamps)
        {
            if (HpStation(kv.Key) != null) continue;
            var st = new Station { Name = kv.Key };
            if (HpRend(kv.Value) is { } lr) { try { st.Lamp = lr.material; st.Lamp0 = st.Lamp.GetColor("_EmissionColor"); } catch { st.Lamp = null; } }
            hpStations.Add(st);
        }
        foreach (var n in new[] { "Cremator", "Ironer", "Magnet" }) if (HpStation(n) == null) hpStations.Add(new Station { Name = n });
        hpButtonsOk = buttons > 0 && buttonFails == 0;
        string how = string.Join("; ", SetupTable(), SetupSurgeon(), SetupClaw(), SetupLift(now), SetupRetort(), SetupIroner(), SetupMagnet(), SetupLights());
        SetupDoors(hpAt, HpCol, t => HospitalLoose(t), "hospital");
        foreach (var st in hpStations) ShowLamp(st);
        hpHow = $"things to press {hpTouch.Count + sw.Count * 2} ({(hpButtonsOk ? $"the game's own buttons on them ({buttons})" : $"pressed by a ray of ours ({buttonFails} of the game's buttons couldn't be made: {buttonWhy})")}), {how}";
        Plugin.L.LogInfo($"Sanguine: the hospital's hazards ready: {hpHow}");
    }

    private void DropHospital()
    {
        DropLights(); ClearFrost(); DropStaples(); DropMarks(); DropClaw(); DropTable(); DropSurgeon(); DropLift(); DropRetort(); DropIroner(); DropMagnet(); DropDoors();
        foreach (var s in hpStations) LampTo(s, false);
        hpStations.Clear(); hpSwitchCols.Clear(); hpTouch.Clear(); hpTouchCols.Clear(); hpAt.Clear(); hpCols.Clear(); hpRends.Clear(); hpLights.Clear();
        foreach (var k in hpLoose.Keys) siteLoose.Remove(k);
        foreach (var t in hpLoose.Values) if (t != null) blockBlood.Remove(t.Pointer);
        hpLoose.Clear();
        hpMap = IntPtr.Zero; hpRoot = hpHold = null; hpButtonsOk = false;
    }

    // ======================================================================== the boxes
    private void StepHospitalStations(float now)
    {
        foreach (var s in hpStations)
        {
            int want = 0;
            if (hpButtonsOk)
            {
                try
                {
                    if (s.BOn != null && !s.BOn.WasCollected) { int p = s.BOn.Presses; if (p > s.SeenOn) { s.SeenOn = p; want = 1; } }
                    if (s.BOff != null && !s.BOff.WasCollected) { int p = s.BOff.Presses; if (p > s.SeenOff) { s.SeenOff = p; want = -1; } }
                }
                catch { }
            }
            if (s.Pending != 0) { want = s.Pending; s.Pending = 0; }
            if (want == 0) continue;
            hpSwitchedSL++;
            s.Switched++;
            if (s.On != null) HazSound(HazardSound.Switch, (Vector3)s.On.position, 0.45f, 10f, want > 0 ? 1f : 0.9f);
            bool go = want > 0;
            string did = Machine(s, go, now);
            if (did.Length > 0) SanguineMenu.Note(did, 2.6f);
            HpSay($"the hospital's {s.Name} box, its {(go ? "green" : "red")} button: {did}");
        }
        foreach (var t in hpTouch.Values)
        {
            bool pressed = t.Pending;
            t.Pending = false;
            if (hpButtonsOk) try { if (t.B != null && !t.B.WasCollected) { int p = t.B.Presses; if (p > t.Seen) { t.Seen = p; pressed = true; } } } catch { }
            if (!pressed) continue;
            hpSwitchedSL++;
            t.Presses++;
            Vector3 at = t.T.position;
            string did, n = t.Name;
            if (n.StartsWith("Op ")) { HazSound(HazardSound.Ding, at, 0.10f, 6f, 1.9f); did = SurgeonTouch(n.Substring(3), now); sgShowAt = 0f; }
            else
            {
                HazSound(HazardSound.Switch, at, 0.40f, 10f, 1f);
                did = n == "Theatre lights" ? ToggleLights(now) : LiftTouch(n, now);
                if (did == null)
                {
                    int k = n.LastIndexOf(' ');
                    var st = k > 0 ? HpStation(n.Substring(0, k)) : null;
                    did = st != null ? Machine(st, n.EndsWith(" on"), now) : "";
                }
            }
            if (did.Length > 0) { if (n.StartsWith("Op ")) SgNote(did, 2.6f); else SanguineMenu.Note(did, 2.6f); }
            HpSay($"the hospital's '{n}' pressed: {did}");
        }
        ShowScreen(now);
    }
    private string Machine(Station s, bool go, float now)
    {
        string did = s.Name switch
        {
            "Straps" => StrapsButton(go, now),
            "Cremator" => RetortButton(s, go, now), "Ironer" => IronerButton(s, go, now), "Magnet" => MagnetButton(s, go, now), _ => ""
        };
        ShowLamp(s);
        return did;
    }
    private Station HpStation(string n) { foreach (var s in hpStations) if (s.Name == n) return s; return null; }
    private void HpLamp(string n, bool on) { var s = HpStation(n); if (s != null && s.Running != on) { s.Running = on; ShowLamp(s); } }

    // the nearest CARL whose chest is within `most` of p (never the player's own body)
    private RagdollBody NearestTo(Vector3 p, float most, float down = 99f)
    {
        RagdollBody best = null;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || !ch.detectCollisions) continue;
            var d = (Vector3)ch.worldCenterOfMass - p;
            if (MathF.Abs(d.y) > down) continue;
            float m = d.magnitude;
            if (m < most) { most = m; best = b; }
        }
        return best;
    }

    private string HospitalStatus()
    {
        if (!Settings.HospitalHazards.Value) return "hospital hazards off";
        if (hpMap == IntPtr.Zero) return hpBroken ? "hospital hazards broken (see the warning)" : "hospital hazards: not on that map";
        string s = $"hospital: {hpHow}; {DoorStatus()}; {DriveStatus()}; switched {hpSwitchedSL}x{(hpOwnPressSL > 0 ? $" (by a ray of ours {hpOwnPressSL}x)" : "")}; {SurgeonStatus()}; {ClawStatus()}; {IronStatus()}; {AcidStatus()}; {FrostStatus()}; {StapleStatus()}; {ShockStatus()}; {LightsStatus()}; {LiftStatus()}; {RetortStatus()}; {IronerStatus()}; {MagnetStatus()}; {CarriedStatus()}; blood on what moves {hpStainsSL} (deposits left out {hpDepositsSL})";
        hpSwitchedSL = hpOwnPressSL = hpStainsSL = hpDepositsSL = 0;
        return s;
    }
}