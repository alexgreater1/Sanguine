using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (164) A machine of our maps driven by hand (owner: "you can control the machine yourself from a top down view"; "the crane ... could optionally be moveable
/// too"): the surgeon's arm (FlowCore.Surgeon.Hand.cs) and the building site's crane (FlowCore.Site.Crane.Drive.cs). This file is what they share: the view goes to
/// the machine (the game's own camera moved for our tick and for drawing, put back right after, so the game never sees it moved), the player stands still
/// meanwhile (LabPlayer.PlayInput and Move are skipped, his weapons' input too), he and what he holds aren't drawn, and what the keys do is written on the screen.
/// X hands the machine back; so does the game's menu. In VR: FlowCore.Drive.Vr.cs.
/// </summary>
internal sealed partial class FlowCore
{
    private enum Drives { None, Surgeon, Crane, Groomer }
    internal static bool Driving;                              // (GameHooks: the player's own input is held off)
    internal static IntPtr DrivingPlayer;
    internal static int KeyHooks;                              // of 4: the game's own controls (LabControls.Down / Held / Up / Axis)
    internal static int DriveHooks;                            // of 4: PlayInput, Move, before a camera culls, after it has drawn
    private Drives drOn;
    private float drGo, drAt;                                   // how far the view has gone over to the machine (0..1)
    private Vector3 drP; private Quaternion drR = Quaternion.identity; private float drFov = 60f;       // where it should be (the machine says so each frame)
    private bool drAimed;
    // the game's camera as it really is, kept while it is moved
    private bool drMoved, drDrawn;
    private Vector3 drRealP, drSetP; private Quaternion drRealR, drSetR; private float drRealFov;
    private Transform drCam; private Camera drCamera;
    private readonly List<Renderer> drHide = new();
    private readonly List<Renderer> drHidden = new();
    private float drHideAt;
    private int drErrors, drStartsAll, drViewsSL, drRestoredSL;
    private bool drBroken;
    private string drLast = "";

    private string StartDrive(Drives what, float now)
    {
        if (drBroken) return "It can't be driven in this game build (see the log)";
        if (drOn == what) { EndDrive("again"); return "Handed back"; }
        if (drOn != Drives.None) EndDrive("another machine");
        if (player == null || player.WasCollected || viewCam == null) return "";
        bool vr = VrNow();
        if (DriveHooks < 4 || vr && VrDriveHook < 1) return "It can't be driven in this game build (a hook is missing, see the log)";
        drOn = what; drAt = now; drAimed = false; drHideAt = 0f;
        drVr = vr; drVrRef = false; drVrStay = false; vrFor = Drives.None;
        if (vr && what == Drives.Groomer) gmView = 1;            // (its seat; from behind with A)
        if (vr && what == Drives.Crane) crView = 2;              // (from where one stands: nothing moves but the load)
        Driving = true; DrivingPlayer = player.Pointer;
        drStartsAll++;
        drLast = what.ToString();
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the {what.ToString().ToLower()} taken over by hand{(vr ? " in VR" : "")}");
        return "";
    }

    private void EndDrive(string why)
    {
        if (drOn == Drives.None) return;
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the {drOn.ToString().ToLower()} handed back after {Time.time - drAt:0} s ({why})");
        if (drOn == Drives.Surgeon) HandBack(); else if (drOn == Drives.Crane) CraneBack(); else GroomerBack();
        drOn = Drives.None;
        Driving = false;
        SanguineMenu.Hud(null, null);
    }

    // the first thing of our tick: the machine's view for everything of ours that asks where the camera is
    private void UpdateDrive(float dt)
    {
        PutBackView();
        if (drOn == Drives.None && drGo <= 0f) return;
        try
        {
            if (Time.unscaledTime - camScanAt > 1f) ScanCameras();
            bool gone = player == null || player.WasCollected || player.Pointer != DrivingPlayer || viewCam == null;
            if (gone) { EndDrive("the player is gone"); drGo = 0f; ShowPlayer(); return; }
            ReadPads();
            if (drVr != VrNow() && drOn != Drives.None) EndDrive("VR switched");
            var session = player.Session;
            if (drOn != Drives.None && session != null && (session.InMenu || session.Paused)) EndDrive("the menu");
            if (drOn != Drives.None && KeyPressed(KeyCode.X)) { EndDrive("X"); HazSound(HazardSound.Switch, viewCam.transform.position, 0.3f, 6f, 0.9f); }
            if (drOn == Drives.Surgeon && !HospitalLive) EndDrive("the hospital is gone");
            if (drOn == Drives.Crane && !SiteLive) EndDrive("the building site is gone");
            if (drOn == Drives.Groomer && !SnowLive) EndDrive("the ski town is gone");
            float u = Math.Min(Time.unscaledDeltaTime, 0.05f);
            drGo = Math.Clamp(drGo + (drOn != Drives.None && drAimed ? u / 0.55f : drOn == Drives.None ? -u / 0.40f : 0f), 0f, 1f);
            if (drVr) { drGo = drOn != Drives.None && drAimed ? 1f : 0f; if (drGo > 0f) VrStand(); }      // (at once: a view gliding along is what makes one sick)
            if (drGo <= 0f) { if (drOn == Drives.None) ShowPlayer(); return; }
            MoveView();
        }
        catch (Exception e) { DriveFailed(e); }
    }
    private void DriveFailed(Exception e)
    {
        PutBackView();
        ShowPlayer();
        drGo = 0f;
        try { EndDrive("an error"); } catch { }
        drOn = Drives.None; Driving = false;
        if (++drErrors < 3) { Plugin.L.LogWarning($"Sanguine: driving a machine by hand: {e}"); return; }
        drBroken = true;
        Plugin.L.LogWarning($"Sanguine: machines can't be driven by hand any more: {e.Message}");
    }

    // ---------------------------------------------------------------- the view
    private void MoveView()
    {
        if (viewCam == null || drMoved) return;
        drCamera = viewCam; drCam = viewCam.transform;
        drRealP = drCam.localPosition; drRealR = drCam.localRotation; drRealFov = viewCam.fieldOfView;
        drMoved = true;
        SetView();
    }
    private void SetView()
    {
        var par = drCam.parent;
        Vector3 rp = par != null ? par.TransformPoint(drRealP) : drRealP;
        var rr = par != null ? par.rotation * drRealR : drRealR;
        if (drVr) { VrView(rp, rr); return; }
        float k = drGo * drGo * (3f - 2f * drGo);
        drSetP = Vector3.Lerp(rp, drP, k); drSetR = Quaternion.Slerp(rr, drR, k);
        drCam.SetPositionAndRotation(drSetP, drSetR);
        drCamera.fieldOfView = drRealFov + (drFov - drRealFov) * k;
    }
    private void PutBackView()
    {
        if (!drMoved) return;
        drMoved = false;
        try
        {
            if (drCam == null || drCam.WasCollected || drCamera == null || drCamera.WasCollected) return;
            // (in VR the game has set it from the headset since: that is where it is)
            if (drVr && ((Vector3)drCam.position - drSetP).sqrMagnitude > 1e-8f) { ShowPlayer(false); return; }
            drCam.localPosition = drRealP; drCam.localRotation = drRealR;
            if (!drVr) drCamera.fieldOfView = drRealFov;
            drRestoredSL++;
        }
        catch { }
        ShowPlayer(false);
    }

    // GameHooks: right before a camera culls (after the game's own work on it), and once it has drawn
    internal static void DrivePreCull(Camera c)
    {
        var s = self;
        if (s == null || !s.drMoved || c == null || s.drCamera == null || c.Pointer != s.drCamera.Pointer) return;
        try
        {
            // (the game has set it since our tick: that is how it really is)
            Vector3 p = s.drCam.position;
            if ((p - s.drSetP).sqrMagnitude > 1e-8f || Quaternion.Angle(s.drCam.rotation, s.drSetR) > 0.02f)
            {
                s.drRealP = s.drCam.localPosition; s.drRealR = s.drCam.localRotation;
                s.SetView();
            }
            s.drViewsSL++;
            if (s.drGo > 0.15f && !(s.drVr && s.drVrStay)) s.HidePlayer();
        }
        catch (Exception e) { s.DriveFailed(e); }
    }
    internal static void DrivePostRender(Camera c)
    {
        var s = self;
        if (s == null || !s.drMoved || s.drVr || c == null || s.drCamera == null || c.Pointer != s.drCamera.Pointer) return;      // (VR: once for each eye: put back as the next frame begins)
        s.PutBackView();
    }

    // ---------------------------------------------------------------- the player out of the picture
    private void HidePlayer()
    {
        float now = Time.unscaledTime;
        if (now >= drHideAt) { drHideAt = now + 1.5f; ListPlayer(); }
        foreach (var r in drHide)
            try { if (r != null && !r.WasCollected && !r.forceRenderingOff) { r.forceRenderingOff = true; drHidden.Add(r); } } catch { }
    }
    private void ShowPlayer(bool forget = true)
    {
        foreach (var r in drHidden) try { if (r != null && !r.WasCollected) r.forceRenderingOff = false; } catch { }
        drHidden.Clear();
        if (forget) drHide.Clear();
    }
    // (170) what CARL Player Models puts on him stands at the top of the scene, not under him: its body stood in the way and its arms floated in the air (owner:
    // "the players model bugs out and gets in the way", "a floating pair of the players arms appear in the air when you control it")
    private static bool IsPlayersModel(Transform t)
    {
        for (int up = 0; up < 40 && t != null; up++, t = t.parent)
        {
            string n = t.name;
            if (n != null && n.StartsWith("CARL player model", StringComparison.Ordinal)) return true;
        }
        return false;
    }
    private int drHideMost;
    private void ListPlayer()
    {
        drHide.Clear();
        if (player == null) return;
        Transform me = null, weapon = null, body = null;
        try { me = player.transform; } catch { }
        try { weapon = player.Weapon; } catch { }
        try { var mb = player.mine; if (mb != null) body = mb.transform; } catch { }
        var also = new HashSet<IntPtr>();
        try { var rs = player.weaponRenderers; if (rs != null) for (int i = 0; i < rs.Length; i++) if (rs[i] != null) also.Add(rs[i].Pointer); } catch { }
        also.Add(FpArmsPtr());
        IntPtr skin = IntPtr.Zero;
        try { skin = player.mine?.Skin?.Pointer ?? IntPtr.Zero; } catch { }
        also.Add(skin);
        // (.. and the game's own lists of what is him, seen from outside and from his own eyes)
        try { var l = player.worldRends; for (int i = 0; l != null && i < l.Count; i++) if (l[i] != null) also.Add(l[i].Pointer); } catch { }
        try { var l = player.eyeRends; for (int i = 0; l != null && i < l.Count; i++) if (l[i] != null) also.Add(l[i].Pointer); } catch { }
        var all = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Renderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; all != null && i < all.Length; i++)
        {
            if (all[i] == null) continue;
            var r = new Renderer(all[i].Pointer);
            var t = r.transform;
            if (also.Contains(r.Pointer) || (me != null && t.IsChildOf(me)) || (weapon != null && t.IsChildOf(weapon)) || (body != null && t.IsChildOf(body)) || IsSillyCat(t) || IsPlayersModel(t)) drHide.Add(r);
        }
        drHideMost = Math.Max(drHideMost, drHide.Count);
    }

    // ---------------------------------------------------------------- the keys
    // (raw mouse movement: about a tenth of a unit a dot, as the game's own looking about takes it)
    private static void MouseMove(out float x, out float y, out float wheel)
    {
        x = y = wheel = 0f;
        try { if (LabControls.Typing975 || LabControls.Capturing) return; x = LabControls.MouseX; y = LabControls.MouseY; wheel = LabControls.Wheel; } catch { }
        float k = Math.Clamp(Settings.DriveMouse.Value, 0.1f, 5f);
        x = Math.Clamp(x * k, -40f, 40f); y = Math.Clamp(y * k, -40f, 40f);
        VrMouse(ref x, ref y, ref wheel);
    }

    private string DriveStatus()
    {
        string s = $"driven by hand: {(drBroken ? "BROKEN, see the warning" : drOn == Drives.None ? "nothing" : drOn.ToString().ToLower())} (taken over in all {drStartsAll}{(drLast.Length > 0 ? $", last the {drLast.ToLower()}" : "")}; views drawn {drViewsSL}, in VR {drVrViewsSL} (hook {VrDriveHook} of 1{(vbBroken ? ", its board BROKEN" : "")}), camera put back {drRestoredSL}, input held off {GameHooks.DriveBlocked}; hooks {DriveHooks} of 4; the game's own keys held off {GameHooks.KeysBlocked}x, hooks {KeyHooks} of 4; parts of the player out of the picture at most {drHideMost})";
        drViewsSL = drVrViewsSL = drRestoredSL = GameHooks.DriveBlocked = GameHooks.KeysBlocked = drHideMost = 0;
        return s;
    }
}
