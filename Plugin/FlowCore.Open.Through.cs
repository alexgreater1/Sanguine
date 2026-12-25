using System;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Shot right through (owner: "if you do shoot through him it could leave an actual hole in him"; setting ShotThrough).
/// Nothing drawn after him can show what is behind him, so the hole is the game's own: its laser cuts tunnels through a
/// body (Bore1017: the skin is cut away by them, their walls are drawn, they are seen through). When a shot goes in at one
/// of our torn-open holes and out of his other side (or in at his back and out in our hole), one straight tunnel is laid
/// from the one to the other with the same call the laser makes (Bore1017.Step, in its rest space: ToRest of the part's
/// frame), and our hole is made anew with a gap in its lid and its floor where the tunnel goes (FleshOpen.ThroughA/D/R).
/// </summary>
internal sealed partial class FlowCore
{
    // (switched off, owner: "it still sticks out and is a straight cylinder shape through him instead of a ragged hole")
    private const bool TunnelsOn = false;
    private static float ThroughK => TunnelsOn ? Math.Clamp(Settings.Gore(Settings.ShotThrough), 0f, 3f) : 0f;
    private bool boreBroken;
    private int boreErrors, boreLogs, tunnelsSinceLog, tunnelsRefusedSinceLog, boreKeys;
    private float tunnelWidest;

    // after a shot: was one of these holes shot through?
    private void ThroughCheck(RagdollBody b, int id, float now)
    {
        if (boreBroken || ThroughK <= 0f || opens.Count == 0) return;
        var t = HumanoidTissue.Of(b);
        if (t == null) return;
        foreach (var o in opens)
        {
            if (o.Id != id || o.Body != b.Pointer || o.Rim == null || o.Made == null || o.Into != null || !Trunkish(o.Zone.Region) || o.Tunnels >= 3) continue;
            // the hole's middle on his skin, and the way into him from there
            float r0 = SkinRadius(t, o.Chain, PlaceAt(o, o.MidU, o.MidV, 0.1f));
            if (!(r0 > 0.03f && r0 < 0.4f)) continue;
            Vector3 front = PlaceAt(o, o.MidU, o.MidV, r0);
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, front.y);
            Vector3 inw = Unit(new Vector3(ax.x - front.x, 0f, ax.y - front.z));
            float wide = Math.Max(o.Want, 0.04f);
            Vector3 far = default; bool found = false; float bestSide = 9f; string how = "";
            foreach (var w in burstBuf)
            {
                if (w.Head || w.Zone == null || HumanoidTissue.ChainOf(w.Zone) != o.Chain) continue;
                Vector3 d = w.RestP - front;
                float along = Dot(d, inw), side = (d - inw * along).magnitude;
                // (out of his other side, in line with the hole; or in at his back, when this shot came out in the hole)
                bool lined = along > r0 * 1.1f && side < wide + 0.04f;
                if (!lined) continue;
                bool outBack = w.Exit, inBack = !w.Exit && ExitIn(o, b, id);
                if (!outBack && !inBack) continue;
                if (side < bestSide) { bestSide = side; far = w.RestP; found = true; how = outBack ? "out of his other side" : "in at his other side, out of the hole"; }
            }
            if (!found) continue;
            float len = (far - front).magnitude;
            float r = Math.Clamp(0.30f * wide + 0.004f * o.Tunnels, 0.018f, 0.045f) * Math.Clamp(ThroughK, 0.5f, 2f);
            r = Math.Min(r, Math.Min(0.22f * len, 0.06f));
            if (o.TunR > 0f && r < o.TunR + 0.004f) continue;            // (as wide already)
            Vector3 way = Unit(far - front), a = front - way * 0.045f, bb = far + way * 0.045f;
            if (Bore(o, a, bb, r, out string why))
            {
                o.TunA = a; o.TunB = bb; o.TunR = r; o.Tunnels++;
                o.DueAt = Math.Min(o.DueAt, Math.Max(now, o.MadeAt + 0.05f));     // (our hole made anew with a gap where it goes)
                tunnelsSinceLog++;
                tunnelWidest = Math.Max(tunnelWidest, r);
                if (Settings.DebugLog.Value && boreLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id} shot right through the hole in its {o.Zone.name} ({how}): a tunnel {r * 200f:0.0} cm wide, {len * 100f:0} cm through him{why}");
            }
            else
            {
                tunnelsRefusedSinceLog++;
                if (Settings.DebugLog.Value && boreLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id} shot through the hole in its {o.Zone.name} ({how}), but no tunnel: {why}");
            }
        }
    }

    // did a shot this time come out in this hole?
    private bool ExitIn(OpenWound o, RagdollBody b, int id)
    {
        foreach (var w in burstBuf) if (w.Exit && w.Zone != null && HumanoidTissue.ChainOf(w.Zone) == o.Chain && Covers(o, w.RestP, 0.02f)) return true;
        return false;
    }

    // the game's own laser tunnel from a to b (our rest space), r wide
    private bool Bore(OpenWound o, Vector3 a, Vector3 b, float r, out string why)
    {
        why = "";
        try
        {
            var bore = Bore1017.For(o.B);
            var zone = o.Zone;
            if (bore == null || zone == null) { why = "the game has no tunnels for him"; return false; }
            var shape = zone.Shape;
            var frame = shape != null ? zone.FrameOf(shape) : zone.Body?.transform;
            if (frame == null) { why = "no frame"; return false; }
            if (!bore.ToRest(frame, out UnityEngine.Matrix4x4 m)) { why = "its rest space isn't known"; return false; }
            // (its rest space and the tissue's should be the same one: else taken from the world)
            UnityEngine.Vector3 wa = HumanoidTissue.FromRest60(zone, a), wb = HumanoidTissue.FromRest60(zone, b);
            Vector3 ra = m.MultiplyPoint3x4(wa), rb = m.MultiplyPoint3x4(wb);
            float apart = ((ra - a).magnitude + (rb - b).magnitude) * 0.5f;
            if (!IsFiniteV(ra) || !IsFiniteV(rb)) { why = "not a place in him"; return false; }
            if (apart < 0.02f) { ra = a; rb = b; }
            int part = zone.Index, mask = Bore1017.OwnChains(part), bone = bore.BoneOf(frame), key = 0x5A000000 + (++boreKeys & 0xFFFFF);
            bool ok = bore.Step(key, 0, part, mask, ra, rb, r, true, key, bone);
            why = $" (the game's rest space {apart * 1000f:0} mm from ours; part {part}, chains {mask:X}, bone {bone}{(ok ? "" : ", the game said no")})";
            if (!ok) return false;
            try { bore.Show(); } catch { }
            return true;
        }
        catch (Exception e)
        {
            why = e.Message;
            if (boreErrors++ < 2) Plugin.L.LogWarning($"Sanguine: a tunnel through him: {(boreErrors == 1 ? e.ToString() : e.Message)}");
            else { boreBroken = true; Plugin.L.LogWarning("Sanguine: shots don't leave tunnels through bodies (it failed)"); }
            return false;
        }
    }

    private string ThroughStatus()
    {
        string s = boreBroken ? "shot right through: off (it failed)" : $"tunnels right through {tunnelsSinceLog} (widest {tunnelWidest * 200f:0.0} cm, the game refused {tunnelsRefusedSinceLog})";
        tunnelsSinceLog = tunnelsRefusedSinceLog = 0;
        tunnelWidest = 0f;
        return s;
    }
}
