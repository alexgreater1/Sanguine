using System;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (183) The machines one drives by hand, in VR (owner: "make it so the machines you operate yourself work in vr mode"). FlowCore.Drive.cs moves the game's own camera while it is drawn; in VR
/// the head goes on moving it there: the machine only says where one stands and which way is ahead (level, never tilted), and what the headset did since the machine was taken over is laid on top.
/// The controllers stand in for the keys (VrKeyHeld / VrKeyPressed / VrMouse, asked by KeyIsHeld, KeyPressed and MouseMove), and what is written along the bottom of a screen hangs on a small
/// board in front of one: IMGUI can't be seen in a headset.
/// </summary>
internal sealed partial class FlowCore
{
    internal static int VrDriveHook;                           // LabPlayer.VrPlayInput held off (walking, turning, his hands)
    private bool drVr, drVrRef, drVrStay;                      // stay: this view is one's own eyes (the crane from where one stands)
    private Vector3 drVrRefP; private float drVrRefYaw;        // where the head was, and looked, as the machine was taken over
    private Vector3 drVrP; private float drVrYaw;              // where one stands at the machine, and which way is ahead (degrees)
    private int drVrViewsSL;

    private bool VrNow() { try { return player != null && !player.WasCollected && player.VrDriving; } catch { return false; } }

    private void VrView(Vector3 rp, Quaternion rr)
    {
        if (!drVrRef)
        {
            drVrRef = true; drVrRefP = rp;
            var f = (Vector3)(rr * UnityEngine.Vector3.forward);
            if (f.x * f.x + f.z * f.z < 0.05f) f = (Vector3)(rr * UnityEngine.Vector3.up) * (f.y < 0f ? 1f : -1f);      // (looking straight down or up)
            drVrRefYaw = MathF.Atan2(f.x, f.z) * 57.29578f;
        }
        drVrViewsSL++;
        if (drVrStay) { drSetP = rp; drSetR = rr; return; }
        var turn = Quaternion.AngleAxis(drVrYaw - drVrRefYaw, UnityEngine.Vector3.up);
        drSetP = drVrP + (Vector3)(turn * (UnityEngine.Vector3)(rp - drVrRefP)); drSetR = turn * rr;
        drCam.SetPositionAndRotation(drSetP, drSetR);
    }
    // where one stands at each machine
    private void VrStand()
    {
        drVrStay = false;
        var f = (Vector3)(drR * UnityEngine.Vector3.forward);
        if (drOn == Drives.Surgeon)
        {
            // beside the table, on the side away from the arm, still: his own eyes go to the work, not the view
            var aside = Unit(Cross(tbX, SgUp));
            if (Dot(aside, sgBase - tbMid) < 0f) aside *= -1f;
            drVrP = tbMid + SgUp * 0.74f - aside * 0.60f; f = aside;
        }
        else if (drOn == Drives.Crane && crView != 0) { drVrStay = true; return; }
        else
        {
            drVrP = drP;
            // (from over it: a little behind, or one had to look straight down)
            if (f.y < -0.8f) { var u = (Vector3)(drR * UnityEngine.Vector3.up); u.y = 0f; f = u.magnitude > 0.1f ? Unit(u) : new Vector3(0f, 0f, 1f); drVrP -= f * 3f; }
            if (drOn == Drives.Groomer && gmView == 1) f = (Vector3)(gmT.rotation * UnityEngine.Vector3.forward);
        }
        if (f.x * f.x + f.z * f.z > 1e-4f) drVrYaw = MathF.Atan2(f.x, f.z) * 57.29578f;
    }

    // ---------------------------------------------------------------- the controllers as keys
    private struct Pad { public float X, Y; public bool Trigger, Grip, A, B, Stick; public Vector3 P; public bool Ok; }
    private static Pad vrMove, vrWork, vrMoveWas, vrWorkWas;   // the hand that walks, the other one; as they are and as they were a frame ago
    private static bool vrPads;
    private static float vrWheelTo; private static Vector3 vrHandD;
    private static Drives vrFor;
    private void ReadPads()
    {
        vrPads = false; vrHandD = default;
        if (!drVr || drOn == Drives.None) return;
        var hs = VrInput.Hands;
        if (hs == null || hs.Length < 2) return;
        int mv = 0;
        try { mv = VrControls.MoveHand == 1 ? 1 : 0; } catch { }
        static Pad Of(VrInput.Hand h) => new() { Ok = h.Valid || h.Tracked, X = h.Stick.x, Y = h.Stick.y, Trigger = h.TriggerOn, Grip = h.GripOn, A = h.Primary, B = h.Secondary, Stick = h.StickClick, P = h.Pos };
        var m = Of(hs[mv]); var w = Of(hs[1 - mv]);
        bool fresh = vrFor != drOn;
        vrMoveWas = fresh ? m : vrMove; vrWorkWas = fresh ? w : vrWork;                 // (what is held down as it begins was the press that began it)
        vrMove = m; vrWork = w; vrFor = drOn; vrPads = true;
        if (!fresh && w.Grip && vrWorkWas.Grip && w.Ok && vrWorkWas.Ok)
        {
            // how his hand went, as he sees it: the room's own way round, taken from the head (the game's camera against the headset)
            var d = w.P - vrWorkWas.P;
            if (d.sqrMagnitude < 0.04f && drCam != null)
            {
                var par = drCam.parent;
                var real = (par != null ? par.rotation * drRealR : drRealR) * Quaternion.Inverse(VrInput.HeadRot);
                var f = (Vector3)(real * UnityEngine.Vector3.forward);
                float yaw = MathF.Atan2(f.x, f.z) - drVrRefYaw / 57.29578f, c = MathF.Cos(yaw), s = MathF.Sin(yaw);
                vrHandD = new Vector3(d.x * c + d.z * s, d.y, -d.x * s + d.z * c);
            }
        }
    }
    private static bool PadKey(KeyCode k, in Pad m, in Pad w)
    {
        const float On = 0.35f;
        if (k == KeyCode.X) return w.B;
        switch (vrFor)
        {
            case Drives.Groomer:
                return k switch { KeyCode.W => m.Y > On, KeyCode.S => m.Y < -On, KeyCode.A => m.X < -On, KeyCode.D => m.X > On, KeyCode.LeftShift => m.Grip || m.Stick, KeyCode.Mouse0 => w.Trigger, KeyCode.V => w.A, _ => false };
            case Drives.Crane:
                return k switch
                {
                    KeyCode.W => m.Y > On, KeyCode.S => m.Y < -On, KeyCode.A => m.X < -On, KeyCode.D => m.X > On, KeyCode.LeftShift => m.Grip || m.Stick,
                    KeyCode.E => w.Y > On, KeyCode.Q => w.Y < -On, KeyCode.Mouse0 => w.Trigger, KeyCode.R => w.A, KeyCode.V => m.A, _ => false
                };
            case Drives.Surgeon:
                return k switch { KeyCode.Mouse0 => w.Trigger, KeyCode.Mouse1 => m.Trigger, KeyCode.E => m.X > On, KeyCode.Q => m.X < -On, KeyCode.L => m.B, _ => false };
        }
        return false;
    }
    private static bool VrKeyHeld(KeyCode k) => vrPads && PadKey(k, vrMove, vrWork);
    private static bool VrKeyPressed(KeyCode k) => vrPads && PadKey(k, vrMove, vrWork) && !PadKey(k, vrMoveWas, vrWorkWas);
    // the mouse: the working hand's stick, or that hand itself while its grip is held
    private static void VrMouse(ref float x, ref float y, ref float wheel)
    {
        if (!vrPads) return;
        float dt = Math.Min(Time.unscaledDeltaTime, 0.05f);
        static float Soft(float v) => MathF.Abs(v) < 0.15f ? 0f : (v - MathF.Sign(v) * 0.15f) / 0.85f;
        if (vrFor == Drives.Surgeon)
        {
            float per = vrMove.Trigger ? 0.006f : 0.011f;       // (metres a unit: StepHand)
            x += Soft(vrWork.X) * 0.42f * dt / per + vrHandD.x * 1.25f / per; y += Soft(vrWork.Y) * 0.42f * dt / per + vrHandD.z * 1.25f / per;
            if (vrWork.A && !vrWorkWas.A) wheel -= 1f;
            if (vrMove.A && !vrMoveWas.A) wheel += 1f;
        }
        else if (vrFor == Drives.Crane) { if (MathF.Abs(vrWork.Y) < 0.35f) x += Soft(vrWork.X) * 34f * dt; }
    }
    private static string VrHelp(Drives d) => d switch
    {
        Drives.Groomer => "left stick: drive and turn     left grip: faster\nright trigger: horn     A: view     B: hand it back",
        Drives.Crane => "left stick: move the load     left grip: faster\nright stick: up / down, turn the view     right trigger: LET GO\nA: next load     X: view     B: hand it back",
        Drives.Surgeon => "right stick, or hold the right grip and move your hand: move the tool\nright trigger: work     left trigger: slower, closer     left stick: turn the blade\nA / X: next / last tool     Y: lights     B: hand it back",
        _ => ""
    };

    // ---------------------------------------------------------------- the board (and every note of ours, which can't be seen in a headset either)
    private GameObject vbGo; private TextMesh vbText; private string vbSaid = ""; private bool vbBroken; private float vbLook;
    private Vector3 vbP; private float vbYaw; private bool vbUp;
    private void UpdateVrBoard(float now)
    {
        if (vbBroken) return;
        try
        {
            bool vr = VrNow();
            string say = "";
            if (vr)
            {
                string note = SanguineMenu.NoteNow;
                if (note != null) say = $"<color=#ffd890>{note}</color>";
                if (drOn != Drives.None) say = $"{SanguineMenu.HudTop}\n<color=#c8d2d6>{VrHelp(drOn)}</color>{(say.Length > 0 ? "\n" + say : "")}";
            }
            if (say.Length == 0) { if (vbGo != null && vbUp) { vbGo.SetActive(false); vbUp = false; vbSaid = ""; } return; }
            if (vbGo == null || vbGo.WasCollected) { MakeVrBoard(); if (vbGo == null) return; }
            Vector3 eye; float yaw;
            if (drOn != Drives.None && !drVrStay && drVrRef) { eye = drVrP; yaw = drVrYaw; }
            else
            {
                if (viewCam == null) return;
                var t = viewCam.transform; eye = drMoved ? drSetP : (Vector3)t.position;
                var f = (Vector3)((drMoved ? drSetR : t.rotation) * UnityEngine.Vector3.forward);
                yaw = MathF.Atan2(f.x, f.z) * 57.29578f;
                // (it comes along only when one has turned away from it)
                if (vbUp && MathF.Abs(yaw - vbYaw - 360f * MathF.Round((yaw - vbYaw) / 360f)) < 38f && now < vbLook) yaw = vbYaw; else vbLook = now + 3f;
            }
            vbYaw = yaw;
            float a = yaw / 57.29578f;
            // (at the table a little to the left, out of the way of the work)
            float side = drOn == Drives.Surgeon ? -0.62f : 0f, down = drOn == Drives.None ? -0.22f : -0.34f;
            vbP = eye + new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) * 1.15f + new Vector3(MathF.Cos(a), 0f, -MathF.Sin(a)) * side + new Vector3(0f, down, 0f);
            vbGo.transform.SetPositionAndRotation(vbP, Quaternion.LookRotation(vbP - eye, UnityEngine.Vector3.up));
            if (say != vbSaid) { vbSaid = say; vbText.text = say; }
            if (!vbUp) { vbGo.SetActive(true); vbUp = true; }
        }
        catch (Exception e) { vbBroken = true; Plugin.L.LogWarning($"Sanguine: the help board in VR isn't shown: {e.Message}"); }
    }
    private void MakeVrBoard()
    {
        Font font = SanguineMenu.TheFont;
        if (font == null)
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Font>());
            for (int i = 0; all != null && i < all.Length && font == null; i++) if (all[i] != null) { var f = new Font(all[i].Pointer); if (f.material != null) font = f; }
        }
        if (font == null) return;                                // (not there yet: looked for again)
        vbGo = new GameObject("CarlFlowVrBoard") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(vbGo);
        var mr = new MeshRenderer(vbGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        vbText = new TextMesh(vbGo.AddComponent(Il2CppType.Of<TextMesh>()).Pointer);
        vbText.font = font; mr.sharedMaterial = font.material;
        vbText.fontSize = 48; vbText.characterSize = 0.0062f; vbText.richText = true;
        vbText.anchor = TextAnchor.MiddleCenter; vbText.alignment = TextAlignment.Center;
        vbText.color = Color.white;
        vbUp = false; vbGo.SetActive(false); vbSaid = "";
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the help board for VR is ready (font '{font.name}')");
    }
}
