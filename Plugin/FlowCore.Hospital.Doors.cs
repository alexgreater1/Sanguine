using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (176) The hospital's doors stand shut now (owner: "with them open, the light from outside gets into the operating room"; the map's light is baked with them shut).
/// They are the powered kind: they swing open for the player and for anyone moving at them, stay open while somebody lies in the way, and swing shut again. The map
/// has each leaf as "Door leaf N" (its origin its hinge, as it stands shut) and an empty "Door open N" turned as it stands open; leaves close by one another
/// belong to one doorway.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class DoorLeaf { public Transform T; public Rigidbody Rb; public Collider Col; public Quaternion Shut, Open, Other, Way; public bool HasOther; public Vector3 Hinge, End; }
    private sealed class Doorway { public readonly List<DoorLeaf> Leaves = new(); public Vector3 Mid; public float Wide, K, Until, SaidAt; public bool Want; }
    private readonly List<Doorway> doorways = new();
    private int doorOpensSL, doorHeldSL, doorTurn;
    private const float DoorOpens = 0.75f, DoorShuts = 1.25f, DoorWaits = 1.1f;      // (s)

    // (178) the ski town's houses have doors of wood on hinges: another sound, else as these
    private bool doorWood;
    private void SetupDoors(Dictionary<string, Transform> at, Func<Transform, Collider> colOf, Action<Transform> loose, string whose)
    {
        doorways.Clear();
        int leaves = 0;
        foreach (var kv in at)
        {
            if (!kv.Key.StartsWith("Door leaf ", StringComparison.Ordinal) || kv.Value == null) continue;
            var t = kv.Value;
            at.TryGetValue("Door open " + kv.Key.Substring(10), out var open);
            var col = colOf(t);
            if (open == null || col == null) continue;
            var l = new DoorLeaf { T = t, Col = col, Shut = t.rotation, Open = open.rotation, Hinge = t.position };
            Vector3 half = (Vector3)col.bounds.center - l.Hinge;
            l.End = l.Hinge + new Vector3(half.x, 0f, half.z) * 2f;
            try { l.Rb = Kinematic(t); } catch { }
            loose(t);
            Doorway d = null;
            foreach (var q in doorways) if (q.Leaves.Count == 1 && MathF.Abs(q.Leaves[0].Hinge.y - l.Hinge.y) < 0.3f && (q.Leaves[0].End - l.End).magnitude < 0.35f) { d = q; break; }
            if (d == null) doorways.Add(d = new Doorway());
            d.Leaves.Add(l);
            l.Way = l.Open;
            leaves++;
        }
        foreach (var d in doorways)
        {
            d.Mid = d.Leaves.Count > 1 ? (d.Leaves[0].Hinge + d.Leaves[1].Hinge) * 0.5f : (d.Leaves[0].Hinge + d.Leaves[0].End) * 0.5f;
            d.Wide = d.Leaves.Count > 1 ? (d.Leaves[0].Hinge - d.Leaves[1].Hinge).magnitude : (d.Leaves[0].Hinge - d.Leaves[0].End).magnitude;
        }
        int both = 0;
        foreach (var d in doorways) { bool all = true; foreach (var l in d.Leaves) { OtherWay(l); all &= l.HasOther; } if (!all) foreach (var l in d.Leaves) l.HasOther = false; else both++; }
        DoorsPassYou();
        if (doorways.Count > 0) Plugin.L.LogInfo($"Sanguine: the {whose}'s doors: {doorways.Count} doorways, {leaves} leaves, shut until somebody comes; {both} of them have room to swing either way");
    }

    // (181, owner: "doors always open forwards so you get stuck in them, rather than opening in the direction you come from") the way a leaf swings to the other side of its doorway: as far
    // as there is room for it there (furniture, walls), at least 65 degrees, else it only opens the way the map has it
    private void OtherWay(DoorLeaf l)
    {
        l.HasOther = false;
        try
        {
            var shut = new Vector3(l.End.x - l.Hinge.x, 0f, l.End.z - l.Hinge.z);
            float w = shut.magnitude;
            var turn = l.Open * Quaternion.Inverse(l.Shut);
            Vector3 open = turn * (UnityEngine.Vector3)shut;
            float deg = MathF.Atan2(shut.z * open.x - shut.x * open.z, shut.x * open.x + shut.z * open.z) * 57.29578f;      // (about the upright, as Unity turns)
            if (w < 0.3f || MathF.Abs(deg) < 20f) return;
            float sign = deg > 0f ? -1f : 1f, most = Math.Min(MathF.Abs(deg), 100f), got = 0f;
            var b = l.Col.bounds;
            float high = Math.Max(0.4f, b.size.y * 0.5f - 0.08f), y = ((Vector3)b.center).y + 0.03f;
            for (float a = 12f; a <= most + 0.1f; a += Math.Max(1f, Math.Min(8f, most - a)))
            {
                var q = Quaternion.AngleAxis(sign * a, UnityEngine.Vector3.up);
                Vector3 dir = q * (UnityEngine.Vector3)(shut * (1f / w));
                var mid = new Vector3(l.Hinge.x, y, l.Hinge.z) + dir * (w * 0.58f);
                bool hit = false;
                var found = Physics.OverlapBox(mid, new UnityEngine.Vector3(0.03f, high, w * 0.40f), Quaternion.LookRotation(dir, UnityEngine.Vector3.up), SurfacesMask(), QueryTriggerInteraction.Ignore);
                for (int i = 0; found != null && i < found.Length && !hit; i++)
                {
                    var c = found[i];
                    if (c == null || c.attachedRigidbody != null) continue;                    // (what can move gets out of its way; the other leaves)
                    string nm = c.name ?? "";
                    hit = !nm.StartsWith("Door leaf") && !nm.StartsWith("Ground ") && !nm.StartsWith("Hard snow");
                }
                if (hit) break;
                got = a;
                if (a >= most) break;
            }
            if (got < 65f) return;
            l.Other = Quaternion.AngleAxis(sign * got, UnityEngine.Vector3.up) * l.Shut;
            l.HasOther = true;
        }
        catch { l.HasOther = false; }
    }
    // away from whoever comes
    private void SwingFrom(Doorway d, Vector3 who)
    {
        foreach (var l in d.Leaves)
        {
            l.Way = l.Open;
            if (!l.HasOther) continue;
            var shut = new Vector3(l.End.x - l.Hinge.x, 0f, l.End.z - l.Hinge.z);
            var across = new Vector3(-shut.z, 0f, shut.x);
            Vector3 open = (l.Open * Quaternion.Inverse(l.Shut)) * (UnityEngine.Vector3)shut;
            if (Dot(across, open) * Dot(across, who - d.Mid) > 0f) { l.Way = l.Other; doorAwaySL++; }
        }
    }
    private int doorAwaySL; private Vector3 doorWho;

    // (a leaf swinging never gets stuck on the player)
    private void DoorsPassYou()
    {
        if (player == null || player.WasCollected || doorways.Count == 0) return;
        try
        {
            void Past(Collider c)
            {
                if (c == null || c.WasCollected) return;
                foreach (var d in doorways) foreach (var l in d.Leaves) try { Physics.IgnoreCollision(l.Col, c, true); } catch { }
            }
            // (ignored pairs are forgotten when either of them is switched off and on: the layers as well)
            int mask = 0;
            foreach (int ly in new[] { BloodDroplets.PlayerLayer, player.Controller != null ? player.Controller.gameObject.layer : -1 }) if (ly > 0 && ly < 32) mask |= 1 << ly;
            if (mask != 0) foreach (var d in doorways) foreach (var l in d.Leaves) try { l.Col.excludeLayers = mask; } catch { }
            var own = player.ownCols;
            for (int i = 0; own != null && i < own.Count; i++) Past(own[i]);
            var cc = player.Controller;
            if (cc != null) Past(new Collider(cc.Pointer));
        }
        catch { }
        doorPlayer = player.Pointer;
    }
    private IntPtr doorPlayer;

    private void StepDoors(float dt, float now)
    {
        if (doorways.Count == 0) return;
        if (player != null && !player.WasCollected && player.Pointer != doorPlayer) DoorsPassYou();
        Vector3 you = player != null && !player.WasCollected ? player.transform.position : new Vector3(0f, -999f, 0f);
        doorTurn++;
        for (int i = 0; i < doorways.Count; i++)
        {
            var d = doorways[i];
            var to = you - d.Mid;
            float side = MathF.Sqrt(to.x * to.x + to.z * to.z);
            bool near = side < 1.35f + d.Wide * 0.5f && to.y > -1.2f && to.y < 1.6f;
            // (bodies: each doorway looked at every sixth frame)
            var who = you;
            if (!near && (doorTurn + i) % 6 == 0 && BodyAtDoor(d)) { near = true; who = doorWho; }
            if (near && d.K <= 0f) SwingFrom(d, who);
            if (near) { d.Until = now + DoorWaits; if (!d.Want) { d.Want = true; doorOpensSL++; if (side < 14f) { if (doorWood) HazSound(HazardSound.Creak, d.Mid + Vector3.up, 0.07f, 9f, 0.55f + 0.1f * Rand()); else HazSound(HazardSound.LiftRun, d.Mid + Vector3.up, 0.10f, 9f, 1.7f); } } }
            else if (d.Want && now >= d.Until) d.Want = false;
            float was = d.K;
            d.K = Math.Clamp(d.K + (d.Want ? dt / DoorOpens : -dt / DoorShuts), 0f, 1f);
            if (d.K == was) continue;
            float e = d.K * d.K * (3f - 2f * d.K);
            foreach (var l in d.Leaves)
            {
                if (l.T == null || l.T.WasCollected) continue;
                var q = Quaternion.Slerp(l.Shut, l.Way, e);
                if (l.Rb != null) l.Rb.MoveRotation(q); else l.T.rotation = q;
            }
            if (d.K <= 0f && was > 0f && side < 12f) HazSound(HazardSound.WoodKnock, d.Mid + Vector3.up, 0.12f, 9f, 0.7f);
        }
    }

    // somebody moving at it, or lying where its leaves swing
    private bool BodyAtDoor(Doorway d)
    {
        var own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var pv = b.Pelvis;
            if (pv == null || pv.WasCollected) continue;
            Vector3 far = (Vector3)pv.worldCenterOfMass - d.Mid;
            if (far.sqrMagnitude > 9f) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var rb = parts[i]?.Body;
                if (rb == null || rb.WasCollected) continue;
                Vector3 p = (Vector3)rb.worldCenterOfMass - d.Mid;
                if (p.y < -0.4f || p.y > 2.4f) continue;
                float side = MathF.Sqrt(p.x * p.x + p.z * p.z);
                doorWho = rb.worldCenterOfMass;
                if (side < 0.30f + d.Wide * 0.5f) { doorHeldSL++; return true; }
                if (side < 1.5f && Dot((Vector3)rb.linearVelocity, p) < -0.8f * side) return true;
            }
        }
        return false;
    }

    private void DropDoors() { doorways.Clear(); doorPlayer = IntPtr.Zero; }
    private string DoorStatus()
    {
        int open = 0;
        foreach (var d in doorways) if (d.K > 0.5f) open++;
        string s = $"doors: {doorways.Count} doorways, {open} open (opened {doorOpensSL}x, held by somebody in them {doorHeldSL} looks, swung to the other side away from somebody {doorAwaySL} leaves)";
        doorOpensSL = doorAwaySL = doorHeldSL = 0;
        return s;
    }
}