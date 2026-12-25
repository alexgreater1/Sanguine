using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Organs picked up with the game's own grab (0.6.4; owner: they "should be able to" be). The organs have no
/// colliders, so at the moment the player grabs (LabPlayer.StartGrab, the physics gun's GunGrab, a VR hand's
/// VrDragStart) a small ball is put where the organ is aimed at or touched: the game finds that, takes it and
/// carries it like any loose thing. The organ's points near it go where it goes (SoftBody.Grasp), the rest
/// hangs from them. Its collider is only there during that one call, so nothing else ever bumps into it.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Grip
    {
        public Gut G;
        public GameObject Go;
        public Rigidbody Rb;
        public SphereCollider Col;
        public int By;                                       // 0 the grab or the physics gun, 1 and 2 a VR hand
        public Vector3 At;                                   // where it took hold
        public Vector3[] Off;                                // each point from there, and how firmly it is held
        public float[] Firm;
        public Quaternion Turn0;
        public float Far;                                    // how long it has been out of reach (s)
    }

    internal static int GrabHooks;
    private Grip offered;
    private readonly List<Grip> grips = new();
    private bool gripsBroken;
    private int gripLogs, gutsHeldSinceLog, gutsMissedSinceLog;

    // ---------------------------------------------------------------- the game is about to take something

    internal static void OfferOrgan(LabPlayer pl, int by, Vector3 palm)
    {
        if (self == null || self.guts.Count == 0 || self.gripsBroken || pl == null) return;
        try { self.Offer(pl, by, palm); }
        catch (Exception e) { self.GripsFail(e); }
    }

    private void Offer(LabPlayer pl, int by, Vector3 palm)
    {
        TakeBack();
        if (player == null || player.WasCollected || pl.Pointer != player.Pointer) return;
        Gut best = null;
        Vector3 at = palm;
        if (by == 0)
        {
            if (pl.grabbed != null) return;                  // (it lets go of what it has)
            var view = pl.View;
            if (view == null) return;
            var tr = view.transform;
            Vector3 from = tr.position, dir = tr.forward;
            float reach = LabPlayer.GrabReach, t = reach > 0.5f && reach < 20f ? reach : 3f;
            foreach (var g in guts)
            {
                var to = g.B.C - from;
                float along = Dot(to, dir), r = g.Radius * 1.4f + 0.03f;
                if (along < -r || along > t + r || (to - dir * along).sqrMagnitude > r * r) continue;
                if (!g.B.Hit(from, dir, Math.Max(0f, along - r), Math.Min(t, along + r), 0.012f, out float h)) continue;
                t = h;
                best = g;
            }
            at = from + dir * (t + 0.012f);
        }
        else
        {
            float near = 0.06f;
            foreach (var g in guts)
            {
                if ((g.B.C - palm).sqrMagnitude > 0.16f) continue;
                float gap = g.B.Gap(palm);
                if (gap < near) { near = gap; best = g; }
            }
        }
        if (best == null) return;
        var go = new GameObject("CarlFlowOrganGrip");
        go.transform.position = at;                          // (on the default layer, as the game's props are)
        var col = new SphereCollider(go.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = by == 0 ? 0.028f : 0.05f };
        var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.7f, useGravity = false, interpolation = RigidbodyInterpolation.Interpolate };
        offered = new Grip { G = best, Go = go, Rb = rb, Col = col, By = by, At = at };
    }

    private void TakeBack()
    {
        if (offered == null) return;
        if (offered.Go != null) UnityEngine.Object.Destroy(offered.Go);
        offered = null;
    }

    private void GripsFail(Exception e)
    {
        gripsBroken = true;
        try { TakeBack(); for (int i = grips.Count - 1; i >= 0; i--) EndGrip(i); } catch { }
        Plugin.L.LogWarning($"Sanguine: organs can't be picked up: {e}");
    }

    // ---------------------------------------------------------------- did it?

    internal static void TookOrgan(LabPlayer pl, int by, Rigidbody got)
    {
        if (self == null || self.offered == null) return;
        try
        {
            var o = self.offered;
            if (got == null || got.Pointer != o.Rb.Pointer || o.G.Go == null)
            {
                self.gutsMissedSinceLog++;
                if (Settings.DebugLog.Value && self.gripLogs++ < 12)
                    Plugin.L.LogInfo($"Sanguine: the grab reached for the {OrganShapes.Name(o.G.Kind)} but took {(got == null ? "nothing" : $"'{got.name}'")}");
                self.TakeBack();
                return;
            }
            self.offered = null;
            self.BeginGrip(o);
        }
        catch (Exception e) { self.GripsFail(e); }
    }

    private void BeginGrip(Grip o)
    {
        o.Col.enabled = false;
        o.Rb.inertiaTensor = new UnityEngine.Vector3(0.002f, 0.002f, 0.002f);
        o.Turn0 = GripTurn(o);
        HoldPoints(o);
        grips.Add(o);
        var g = o.G;
        Unsit(g, Time.time);
        g.Parked = false;
        g.StuckFor = 0f;
        g.B.Wake();
        gutsHeldSinceLog++;
        ChunkSound(o.At, 0.45f, Time.time);
        if (Settings.DebugLog.Value && gripLogs++ < 12)
            Plugin.L.LogInfo($"Sanguine: the {OrganShapes.Name(g.Kind)} of body {g.Id} picked up with {(o.By == 0 ? "the grab" : "a VR hand")}{(g.InWound ? " (still in the wound)" : "")}");
    }

    // a fistful of it: the points round where it took hold
    private static void HoldPoints(Grip o)
    {
        var b = o.G.B;
        Vector3 at = o.Go.transform.position;
        o.Off = new Vector3[b.N];
        o.Firm = new float[b.N];
        b.Fist(at, o.Off, o.Firm);
    }

    // how the hand is turned: a VR hand turns it every way, the grab as the player looks round
    private Quaternion GripTurn(Grip o)
    {
        if (o.By > 0) return o.Go.transform.rotation;
        var view = player != null && !player.WasCollected ? player.View : null;
        return view != null ? Quaternion.Euler(0f, view.transform.eulerAngles.y, 0f) : Quaternion.identity;
    }

    // ---------------------------------------------------------------- one frame

    private void StepGrips(float dt)
    {
        if (grips.Count == 0) return;
        try
        {
            foreach (var o in grips) if (o.G.Go != null) o.G.B.Loose();
            for (int i = grips.Count - 1; i >= 0; i--)
            {
                var o = grips[i];
                if (o.G.Go == null || o.Go == null || !StillHeld(o)) { EndGrip(i); continue; }
                var b = o.G.B;
                if (o.Off.Length != b.N) HoldPoints(o);      // (it was torn in the hand)
                Vector3 at = o.Go.transform.position;
                if (!IsFiniteV(at)) { EndGrip(i); continue; }
                var turn = GripTurn(o) * Quaternion.Inverse(o.Turn0);
                float off = 0f, w = 0f;
                for (int k = 0; k < b.N; k++)
                {
                    if (o.Firm[k] <= 0f) continue;
                    Vector3 to = at + (Vector3)(turn * (UnityEngine.Vector3)o.Off[k]);
                    off += (b.X[k] - to).magnitude * o.Firm[k];
                    w += o.Firm[k];
                    b.Grasp(k, to, o.Firm[k]);
                }
                // caught behind something: it slips out of the hand
                o.Far = w > 0f && off / w > 0.35f ? o.Far + dt : 0f;
                if (o.Far > 0.4f) { b.Loose(); EndGrip(i); }
            }
        }
        catch (Exception e) { GripsFail(e); }
    }

    private bool StillHeld(Grip o)
    {
        var pl = player;
        if (pl == null || pl.WasCollected) return false;
        Rigidbody held = null;
        if (o.By == 0) held = pl.grabbed;
        else
        {
            var hands = pl.VrHands;
            if (hands != null && o.By - 1 < hands.Length) held = hands[o.By - 1]?.Drag;
        }
        return held != null && held.Pointer == o.Rb.Pointer;
    }

    private void EndGrip(int i)
    {
        var o = grips[i];
        grips.RemoveAt(i);
        if (o.Go != null) UnityEngine.Object.Destroy(o.Go);
        o.Go = null;
        var b = o.G.B;
        b.Loose();
        // thrown: it keeps the hand's speed
        for (int k = 0; k < b.N; k++) b.V[k] = Limit(b.V[k], 9f);
        b.Wake();
    }

    private void DropGripsOf(Gut g)
    {
        for (int i = grips.Count - 1; i >= 0; i--) if (grips[i].G == g) EndGrip(i);
        if (offered != null && offered.G == g) TakeBack();
    }

    private string GripStatus()
    {
        string s = $"in hand {grips.Count} (picked up {gutsHeldSinceLog}, missed {gutsMissedSinceLog}; {(gripsBroken ? "FAILED" : $"{GrabHooks} of 3 hooks")})";
        gutsHeldSinceLog = gutsMissedSinceLog = 0;
        return s;
    }
}
