using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (182, owner: "With the groomer, maybe you could even drive it yourself, like the operating table and crane?") The left stick of its remote hands the groomer over
/// (FlowCore.Drive.cs): W / S forwards and back, A / D turn it (on the spot too, it has tracks), Shift faster, the mouse looks about, V changes the view (behind it, out of its cab, from
/// above), the left button sounds its horn. It goes wherever there is snow: round the town, up the piste, over the summit; houses, trees and lamp posts stop it, the pond's ice breaks before it.
/// Whoever gets under it fares as on its round (FlowCore.Snow.Groomer.cs). Handed back it stands where it was left; sent on its round again it first drives back the way it came.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly List<Vector3> gmTrail = new();            // the way it came since it left its round, a point every 0.7 m (its first: where it left it)
    private Vector3 gmOff;                                      // back on its round, how far beside it still
    private float gmYaw, gmTurn, gmLookYaw, gmLookPitch = 16f, gmFar = 8.5f, gmFarNow = 8.5f, gmLookAt, gmHudAt, gmBumpAt, gmHornAt, gmLess;
    private bool gmTurns, gmAgainst;
    private int gmView, gmDrivenSL, gmBumpsSL;
    private float gmDrivenM;
    private Vector3 gmCamAt;
    private Il2CppReferenceArray<Collider> gmHits;

    private string DriveGroomer(float now)
    {
        if (drOn == Drives.Groomer) { EndDrive("its stick"); return ""; }
        string how = StartDrive(Drives.Groomer, now);
        if (drOn != Drives.Groomer) return how;
        gmSt.Running = true;
        var f = (Vector3)(gmQ * new UnityEngine.Vector3(0f, 0f, 1f));
        gmYaw = MathF.Atan2(f.x, f.z) * 57.29578f;
        gmTurn = 0f; gmView = drVr ? 1 : 0; gmLookYaw = 0f; gmLookPitch = 16f; gmFar = gmFarNow = 8.5f; gmLookAt = now - 9f;
        gmCamAt = gmP + new Vector3(0f, 1.5f, 0f);
        if (gmTrail.Count == 0) gmTrail.Add(gmP);
        gmDrivenSL++;
        return "";
    }
    private void GroomerBack()
    {
        gmNow = 0f; gmTurn = 0f; gmTurns = false;
        if (gmSt != null) { gmSt.Running = false; ShowLamp(gmSt); }
        // (hardly moved: it is still on its round)
        if (gmTrail.Count == 1 && (gmTrail[0] - gmP).magnitude < 0.3f) gmTrail.Clear();
    }

    // one frame of it; how far it went (m, backwards negative)
    private float GroomerDriven(float dt, float now)
    {
        MouseMove(out float mx, out float my, out float wheel);
        if (KeyPressed(KeyCode.V)) gmView = (gmView + 1) % 3;
        if (MathF.Abs(wheel) > 0.01f && gmView != 1) gmFar = Math.Clamp(gmFar - wheel * 14f, 5f, 18f);
        if (MathF.Abs(mx) + MathF.Abs(my) > 0.02f) gmLookAt = now;
        gmLookYaw += mx * 2f; gmLookYaw -= 360f * MathF.Round(gmLookYaw / 360f);
        gmLookPitch = Math.Clamp(gmLookPitch - my * 2f, gmView == 1 ? -35f : -4f, gmView == 1 ? 40f : 72f);
        if (KeyPressed(KeyCode.Mouse0) && now >= gmHornAt) { gmHornAt = now + 0.9f; HazSound(HazardSound.Horn, gmP + new Vector3(0f, 1.7f, 0f), 0.55f, 60f, 1.5f); }

        float go = (KeyIsHeld(KeyCode.W) ? 1f : 0f) - (KeyIsHeld(KeyCode.S) ? 1f : 0f), side = (KeyIsHeld(KeyCode.D) ? 1f : 0f) - (KeyIsHeld(KeyCode.A) ? 1f : 0f);
        bool fast = KeyIsHeld(KeyCode.LeftShift);
        float climb = ((Vector3)(gmQ * new UnityEngine.Vector3(0f, 0f, 1f))).y;                                                    // (slower uphill)
        float want = go > 0f ? (fast ? 9f : 5f) * (1f - 0.55f * Math.Max(0f, climb)) : go < 0f ? -2.8f : 0f;
        gmNow = Approach(gmNow, want, dt * (want * gmNow < 0f || go == 0f ? 7f : 3.4f));
        gmTurn += (side * (58f - 2.6f * MathF.Abs(gmNow)) - gmTurn) * (1f - MathF.Exp(-6f * dt));
        gmTurns = MathF.Abs(gmTurn) > 1.5f;

        float moved = 0f;
        gmAgainst = false;
        if (gmTurns)
        {
            float to = gmYaw + gmTurn * dt;
            if (!GroomerHits(gmP, to)) gmYaw = to;
            else { gmTurn = 0f; gmAgainst = true; }
        }
        if (MathF.Abs(gmNow) > 0.01f)
        {
            float a = gmYaw / 57.29578f;
            var way = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
            float s = gmNow * dt * MathF.Sqrt(Math.Max(0.2f, 1f - climb * climb));
            var to = gmP + way * s;
            if (!GroomerHits(to, gmYaw)) { gmP = to; moved = gmNow * dt; }
            else
            {
                // (in something already, however it came there: only what is deeper in it still stops it)
                gmLess = 0f;
                while (gmLess < 0.9f && GroomerHits(gmP, gmYaw)) gmLess += 0.15f;
                bool frees = gmLess > 0f && !GroomerHits(to, gmYaw);
                gmLess = 0f;
                if (frees) { gmP = to; moved = gmNow * dt; }
                else
                {
                    if (MathF.Abs(gmNow) > 1.2f && now >= gmBumpAt)
                    {
                        gmBumpAt = now + 0.8f; gmBumpsSL++;
                        HazSound(HazardSound.Clank, gmP + way * (gmNow > 0f ? 2.3f : -2.4f), Math.Clamp(0.25f + 0.08f * MathF.Abs(gmNow), 0.25f, 0.8f), 34f, 0.5f + 0.1f * Rand());
                    }
                    gmNow *= -0.12f; gmAgainst = true;
                }
            }
        }
        GroomerLies(dt, now);
        if (gmNow > 0.3f && OverPond(gmP, 1.7f)) BreakBefore(now);
        gmDrivenM += MathF.Abs(moved);
        LayTrail();
        GroomerView(dt, now);
        if (now >= gmHudAt || now < gmHudAt - 1f)
        {
            gmHudAt = now + 0.2f;
            int under = 0; foreach (var m in groomMen.Values) if (m.Caught) under++;
            string view = gmView == 0 ? "behind it" : gmView == 1 ? "out of its cab" : "from above";
            SanguineMenu.Hud($"<b>PISTE GROOMER</b>    {MathF.Abs(gmNow) * 3.6f:0} km/h{(gmNow < -0.05f ? " backwards" : "")}    {(gmAgainst ? "<color=#ffb040>against something</color>" : under > 0 ? $"<color=#ff6a5a>under it: {under}</color>" : "groomed so far: " + $"{gmDrivenM:0} m")}    view: {view}",
                             "W / S: go, back    A / D: turn    Shift: faster    left button: horn    mouse: look    wheel: distance    V: view    X: hand it back");
        }
        return moved;
    }

    // how it lies: on the snow under its two tracks, a little way in it
    private void GroomerLies(float dt, float now)
    {
        float a = gmYaw / 57.29578f;
        Vector3 fw = new(MathF.Sin(a), 0f, MathF.Cos(a)), rt = new(fw.z, 0f, -fw.x);
        float from = gmP.y + 2.2f;
        float Y(Vector3 p, ref bool all) { if (SnGround(p.x, p.z, from, out float y)) return y; all = false; return gmP.y; }
        bool ok = true;
        float fr = Y(gmP + fw * 1.55f + rt * 0.98f, ref ok), fl = Y(gmP + fw * 1.55f - rt * 0.98f, ref ok), br = Y(gmP - fw * 1.55f + rt * 0.98f, ref ok), bl = Y(gmP - fw * 1.55f - rt * 0.98f, ref ok), mid = Y(gmP, ref ok);
        float sink = SnowDepth(gmP.x, gmP.z, out _, out float deep) ? Math.Min(0.5f * deep, 0.13f) : 0f;
        float y = Math.Max(mid, 0.25f * (fr + fl + br + bl)) + 0.01f - sink;
        float most = (1.5f + 1.5f * MathF.Abs(gmNow)) * dt;
        gmP.y += Math.Clamp(y - gmP.y, -most, most);
        Vector3 along = fw * 3.1f + new Vector3(0f, 0.5f * (fr + fl - br - bl), 0f), across = rt * 1.96f + new Vector3(0f, 0.5f * (fr + br - fl - bl), 0f);
        Vector3 up = Unit(Cross(along, across));
        if (up.y < 0.4f) up = Vector3.up;
        // (its yaw is what is steered; how it leans follows)
        var q = Quaternion.LookRotation(along, up) * Quaternion.Euler(MathF.Sin(now * 23f) * 0.10f, 0f, MathF.Sin(now * 17f) * 0.12f);
        gmQ = Quaternion.Slerp(gmQ, q, 1f - MathF.Exp(-9f * dt));
    }

    // does anything of the map stand where it would be? (Not the snow, nor what lies about loose, nor him)
    private readonly Dictionary<IntPtr, bool> gmPasses = new();
    private bool GroomerHits(Vector3 at, float yaw)
    {
        if (at.x < SnX0 + 3f || at.x > SnX0 + SnW - 3f || at.z < SnZ0 + 3f || at.z > SnZ0 + SnD - 3f) return true;
        // (its middle stays off the pond)
        float a = yaw / 57.29578f;
        var fw = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
        if (OverPond(at + fw * 1.2f, 1.02f) || OverPond(at - fw * 1.2f, 1.02f)) return true;
        gmHits ??= new Il2CppReferenceArray<Collider>(48);
        // (as it leans now, turned to where it would be)
        var was = (Vector3)(gmQ * new UnityEngine.Vector3(0f, 0f, 1f));
        var q = Quaternion.AngleAxis(yaw - MathF.Atan2(was.x, was.z) * 57.29578f, UnityEngine.Vector3.up) * gmQ;
        int n = Physics.OverlapBoxNonAlloc(at + (Vector3)(q * new UnityEngine.Vector3(0f, 1.05f, 0f)), new Vector3(1.42f - gmLess, 0.55f, 2.35f - gmLess), gmHits, q, SurfacesMask(), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = gmHits[i];
            if (c == null || snLoose.ContainsKey(c.Pointer) || c.attachedRigidbody != null) continue;
            if (!gmPasses.TryGetValue(c.Pointer, out bool pass))
            {
                string nm = "";
                try { nm = c.name ?? ""; if (nm == "Shape" && c.transform.parent != null) nm = c.transform.parent.name ?? ""; } catch { }
                pass = nm.StartsWith("Ground ") || nm.StartsWith("Slope ") || nm.StartsWith("Hard snow") || nm.StartsWith("Ice plate");
                if (gmPasses.Count > 900) gmPasses.Clear();
                gmPasses[c.Pointer] = pass;
            }
            if (!pass) return true;
        }
        return false;
    }

    // eight tons at the edge of the pond: the ice before its blade goes
    private void BreakBefore(float now)
    {
        var fw = (Vector3)(gmQ * new UnityEngine.Vector3(0f, 0f, 1f));
        var at = gmP + fw * 2.4f;
        if (!OverPond(at, 1.0f)) return;
        var p = PlateAt(at);
        if (p != null && !p.Gone) BreakIce(p, p.C, "the groomer", now);
    }

    // the way back to its round: where it has been. Loops of it are cut off; back on its round by itself, it is done
    private void LayTrail()
    {
        if (gmTrail.Count == 0) { gmTrail.Add(gmP); return; }
        if (gmTrail.Count > 1)
        {
            // (on its round again?)
            int best = -1; float d = 1.1f * 1.1f;
            for (int i = 0; i < gmWay.Count; i++) { float m = (gmWay[i] - gmP).sqrMagnitude; if (m < d) { d = m; best = i; } }
            if (best >= 0) { gmTrail.Clear(); gmS = gmLen[best]; gmOff = gmP - GroomAt(gmS); gmTrail.Add(gmP); return; }
        }
        else
        {
            // (still beside the way it left: it moves along with it)
            int best = -1; float d = 1.1f * 1.1f;
            for (int i = 0; i < gmWay.Count; i++) { float m = (gmWay[i] - gmP).sqrMagnitude; if (m < d) { d = m; best = i; } }
            if (best >= 0) { gmS = gmLen[best]; gmOff = gmP - GroomAt(gmS); gmTrail[0] = gmP; return; }
        }
        if ((gmTrail[^1] - gmP).sqrMagnitude < 0.49f) return;
        for (int i = 0; i < gmTrail.Count - 6; i++)
            if ((gmTrail[i] - gmP).sqrMagnitude < 0.8f) { gmTrail.RemoveRange(i + 1, gmTrail.Count - i - 1); break; }
        gmTrail.Add(gmP);
    }

    // back along it, by itself
    private float GroomerHome(float dt)
    {
        float left = gmNow * dt, gone = 0f;
        Vector3 way = default;
        for (int k = 0; k < 8 && left > 1e-5f && gmTrail.Count > 0; k++)
        {
            var d = gmTrail[^1] - gmP;
            float l = d.magnitude;
            if (l <= Math.Max(left, 0.02f)) { gmP = gmTrail[^1]; gmTrail.RemoveAt(gmTrail.Count - 1); left -= l; gone += l; if (l > 0.02f) way = d; continue; }
            gmP += d * (left / l); gone += left; way = d;
            left = 0f;
        }
        if (way.sqrMagnitude > 1e-8f)
        {
            // (towards a point a little farther on, or it would jerk from one to the next)
            var to = (gmTrail.Count > 3 ? gmTrail[^3] : gmTrail.Count > 0 ? gmTrail[0] : GroomAt(gmS + 1.5f)) - gmP;
            if (to.sqrMagnitude < 0.04f) to = way;
            gmQ = Quaternion.Slerp(gmQ, Quaternion.LookRotation(to), 1f - MathF.Exp(-3.2f * dt));
        }
        if (gmTrail.Count == 0) { gmOff = gmP - GroomAt(gmS); gmLevel = 0; }
        return gone;
    }

    // ---------------------------------------------------------------- the view
    private void GroomerView(float dt, float now)
    {
        float k = 1f - MathF.Exp(-9f * Math.Min(dt, 0.05f));
        // (after a while without the mouse it looks ahead again)
        if (now - gmLookAt > 1.6f && MathF.Abs(gmNow) > 0.5f) { gmLookYaw -= gmLookYaw * (1f - MathF.Exp(-1.8f * dt)); if (gmView == 0) gmLookPitch += (16f - gmLookPitch) * (1f - MathF.Exp(-1.2f * dt)); else if (gmView == 1) gmLookPitch += (4f - gmLookPitch) * (1f - MathF.Exp(-1.8f * dt)); }
        // (from where it is shown, which is a physics step behind where it was sent)
        Vector3 shown = gmT.position; var sq = gmT.rotation;
        var on = shown + new Vector3(0f, 1.5f, 0f);
        gmCamAt += (on - gmCamAt) * (1f - MathF.Exp(-14f * Math.Min(dt, 0.05f)));
        if ((on - gmCamAt).sqrMagnitude > 4f) gmCamAt = on;
        if (gmView == 1)
        {
            drP = shown + (Vector3)(sq * new UnityEngine.Vector3(0f, 1.74f, 0.32f));
            drR = sq * Quaternion.Euler(gmLookPitch, gmLookYaw, 0f);
            drFov = 74f;
        }
        else if (gmView == 2)
        {
            float a = (gmYaw + gmLookYaw) / 57.29578f;
            var f = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
            drP = gmCamAt + new Vector3(0f, 5f + gmFar, 0f) - f * 2.2f;
            drR = Quaternion.LookRotation(gmCamAt + f * 1.4f - drP, f);
            drFov = 62f;
        }
        else
        {
            var back = (Vector3)(Quaternion.Euler(gmLookPitch, gmYaw + gmLookYaw, 0f) * new UnityEngine.Vector3(0f, 0f, -1f));
            float far = gmFar;
            // (nothing of a house or the snow between it and the machine)
            if (Physics.SphereCast(gmCamAt + back * 2.6f, 0.22f, back, out RaycastHit hit, far - 2.6f, SurfacesMask(), QueryTriggerInteraction.Ignore) && (hit.collider == null || !snLoose.ContainsKey(hit.collider.Pointer))) far = Math.Max(3f, hit.distance + 2.5f);
            gmFarNow = far < gmFarNow ? far : gmFarNow + (far - gmFarNow) * k;
            drP = gmCamAt + back * gmFarNow;
            drR = Quaternion.LookRotation(gmCamAt + new Vector3(0f, 0.35f, 0f) - drP, UnityEngine.Vector3.up);
            drFov = 66f;
        }
        drAimed = true;
        if (drMoved) { if (drVr) VrStand(); SetView(); }                                  // (this frame already: at 30 km/h a frame late shows)
    }

    private string GroomerDriveStatus()
    {
        string s = $"driven {gmDrivenSL}x, {gmDrivenM:0} m by hand in all, ran into things {gmBumpsSL}x{(gmTrail.Count > 1 ? $", {gmTrail.Count * 0.7f:0} m off its round" : "")}";
        gmDrivenSL = gmBumpsSL = 0;
        return s;
    }
}
