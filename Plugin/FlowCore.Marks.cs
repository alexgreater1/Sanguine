using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (166) Blood on what moves in the hospital: the surgeon's arm, the ironer's rollers, the retort's door, what the magnet throws (owner: "it uses the decals like
/// on the elevator rather than our blood"). The fluid can't go along with a thing that turns, so it is the fine spray's marks (FlowCore.Specks.cs: the same shader,
/// colour and drying) laid in the thing's own space, each where a ray meets its surface: a splash is a few drops of different sizes, the heavy ones drawn out
/// downwards. 256 a thing, the oldest go first. Gone with the clear-blood key.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class MarkSheet { public SpeckSheet S; public Transform T; public int At; }
    private readonly Dictionary<IntPtr, MarkSheet> markSheets = new();
    private readonly List<IntPtr> markGone = new();
    private int marksMovedSL, marksMissedSL;

    private bool TakesMarks(Transform t) => hpMap != IntPtr.Zero && speckMat != null && !specksBroken && (t == sgSaw || HpCol(t) != null);

    // a splash of about r (m) on that thing, at or near p. false: nothing of it is there
    private bool MarksOn(Transform t, Vector3 p, float r)
    {
        if (t == null || t.WasCollected || !IsFiniteV(p)) return false;
        if (t == sgSaw) return MarksOnBlade(r);
        var c = HpCol(t);
        if (c == null || c.WasCollected) return false;
        bool was = c.enabled;
        if (!was) c.enabled = true;
        try
        {
            // its surface nearest to there
            Vector3 at = default, n = default;
            float best = 0.13f;
            for (int i = 0; i < 6; i++)
            {
                Vector3 d = t.TransformDirection(new UnityEngine.Vector3(i == 0 ? 1f : i == 1 ? -1f : 0f, i == 2 ? 1f : i == 3 ? -1f : 0f, i == 4 ? 1f : i == 5 ? -1f : 0f));
                if (!c.Raycast(new Ray(p + d * 0.12f, d * -1f), out RaycastHit h, 0.24f)) continue;
                float off = ((Vector3)h.point - p).magnitude;
                if (off < best) { best = off; at = h.point; n = h.normal; }
            }
            if (best > 0.125f) { marksMissedSL++; return false; }
            var s = SheetOn(t);
            if (s == null) return false;
            var u = Unit(Cross(MathF.Abs(n.y) < 0.9f ? Vector3.up : new Vector3(1f, 0f, 0f), n));
            var v = Cross(n, u);
            var down = Vector3.down - n * Dot(Vector3.down, n);
            int count = Math.Clamp((int)(2.5f + r * 190f * (0.7f + 0.6f * Rand())), 2, 18);
            for (int i = 0; i < count; i++)
            {
                float a = 6.2832f * Rand(), d = i == 0 ? 0f : r * (0.15f + 0.95f * MathF.Sqrt(Rand())), big = i == 0 ? 0.9f : Rand() * Rand();
                var to = u * MathF.Cos(a) + v * MathF.Sin(a);
                Vector3 q = at, m = n;
                if (i > 0)
                {
                    if (!c.Raycast(new Ray(at + to * d + n * 0.035f, n * -1f), out RaycastHit h, 0.08f)) continue;
                    q = h.point; m = h.normal;
                }
                // (a heavy one runs down a little before it holds)
                var way = to * (0.6f + 1.6f * Rand());
                float into = 1.6f;
                if (big > 0.35f && down.sqrMagnitude > 0.12f && Rand() < 0.75f) { way = Unit(down) * (2.4f + 2.6f * Rand()) + to * 0.2f; into = 0.9f; }
                LayMark(s, q, m, 0.004f + 0.16f * big, way, into);
            }
            return true;
        }
        catch (Exception e)
        {
            if (doseErrors++ < 3) Plugin.L.LogWarning($"Sanguine: blood on what moves: {e.Message}");
            return false;
        }
        finally { if (!was) c.enabled = false; }
    }

    // the saw's blade has no collider: both its sides, 13 cm round
    private bool MarksOnBlade(float r)
    {
        var s = SheetOn(sgSaw);
        if (s == null) return false;
        for (int i = 0, n = Math.Clamp((int)(2 + r * 100f), 2, 6); i < n; i++)
        {
            float a = 6.2832f * Rand(), d = 0.045f + 0.070f * MathF.Sqrt(Rand()), side = Rand() < 0.5f ? 1f : -1f, ca = MathF.Cos(a), sa = MathF.Sin(a);
            // (flung out along it as it spins)
            LayLocal(s, new Vector3(side * 0.0014f, ca * d, sa * d), new Vector3(side, 0f, 0f), 0.004f + 0.05f * Rand() * Rand(), new Vector3(0f, ca - 0.6f * sa, sa + 0.6f * ca) * (1.5f + 2f * Rand()), 1.2f);
        }
        return true;
    }

    private void LayMark(MarkSheet s, Vector3 p, Vector3 n, float ml, Vector3 way, float into)
        => LayLocal(s, s.T.InverseTransformPoint(p), s.T.InverseTransformDirection(n), ml, s.T.InverseTransformDirection(way), into);
    private void LayLocal(MarkSheet s, Vector3 p, Vector3 n, float ml, Vector3 way, float into)
    {
        if (!IsFiniteV(p) || !IsFiniteV(n) || n.sqrMagnitude < 0.5f) return;
        n = Unit(n);
        var u = Unit(Cross(MathF.Abs(n.y) < 0.9f ? Vector3.up : new Vector3(1f, 0f, 0f), n));
        var v = Cross(n, u);
        PutSpeck(s.S, s.At, p + n * 0.0006f, u, v, n, ml, Dot(way, u), Dot(way, v), into);
        s.At = (s.At + 1) % SpeckPer;
        marksMovedSL++;
    }

    private MarkSheet SheetOn(Transform t)
    {
        if (markSheets.TryGetValue(t.Pointer, out var s) && s.S.Go != null && !s.S.Go.WasCollected) return s;
        if (markSheets.Count > 48) return null;
        var made = MakeSheet(t);
        if (made == null) return null;
        return markSheets[t.Pointer] = new MarkSheet { S = made, T = t };
    }

    private bool UpdateMarks()
    {
        if (markSheets.Count == 0) return false;
        bool any = false;
        markGone.Clear();
        foreach (var kv in markSheets)
        {
            var s = kv.Value;
            if (s.T == null || s.T.WasCollected || s.S.Go == null || s.S.Go.WasCollected) { markGone.Add(kv.Key); continue; }
            any |= ShowSheet(s.S);
        }
        foreach (var k in markGone) { try { if (markSheets[k].S.M != null) Object.Destroy(markSheets[k].S.M); } catch { } markSheets.Remove(k); }
        return any;
    }
    private void ClearMarks() { foreach (var s in markSheets.Values) { EmptySheet(s.S); s.At = 0; } }
    private void DropMarks()
    {
        foreach (var s in markSheets.Values) try { if (s.S.Go != null && !s.S.Go.WasCollected) Object.Destroy(s.S.Go); if (s.S.M != null) Object.Destroy(s.S.M); } catch { }
        markSheets.Clear();
    }

    // (166: the clear-blood key left the blood on the crane's blocks, the train's front and the machines)
    private void ClearBlockBlood()
    {
        foreach (var b in blockBlood.Values) if (b.S.Count > 0) { b.S.Clear(); b.Dirty = true; }
        fanBlood = 0f;
    }
}