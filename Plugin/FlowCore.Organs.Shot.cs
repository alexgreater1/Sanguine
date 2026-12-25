using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// What a shot does to the organs still in him, and which of them it can let out (0.6.4). Every new wound is
/// followed inwards along the shot: the organs on that line are wrecked by it, the more flesh it took the
/// more. One wrecked through and through never comes out, only bits of it; a half wrecked one comes out torn
/// or shredded (OrganShapes' other shapes). And an organ only comes out of an opening it lies right behind:
/// near the skin there, not off to the side, with no other organ in front of it, through a hole wide enough,
/// one a hit at the most and not every time.
/// </summary>
internal sealed partial class FlowCore
{
    // how easily each comes apart (Brain .. Spleen): solid ones burst, lungs let a round through
    private static readonly float[] organSoft = { 1f, 1f, 1.15f, 0.9f, 0.75f, 0.75f, 1.15f, 1.15f, 1.2f };
    private const float TornAt = 0.28f, ShreddedAt = 0.6f;
    private const float OrganDeepest = 0.11f;                // its near side no farther in than this (m)
    private readonly List<(int K, float Along, float Miss)> pathBuf = new();
    private int struckLogs, organsWreckedSinceLog, organsHeldBackSinceLog;

    // one hit's new wounds are in burstBuf (FlowCore.Chunks.cs)
    private void OrgansStruck(RagdollBody b, int id)
    {
        if (!OrgansOn || b.Pointer == OwnBody()) return;
        bool entry = false, trunk = false;
        int holes = 0;
        foreach (var w in burstBuf) { entry |= !w.Exit; trunk |= w.Trunk; if (!w.Exit) holes++; }
        // a shotgun's pellets each count less: together they tear an organ, the second blast shreds it (owner: it
        // always destroyed them, so a kidney only came out after two)
        float spread = 1f / (1f + 0.15f * Math.Max(0, holes - 1));
        var s = InsidesOf(id, out _);
        TrunkFrame f = default;
        if (trunk && !Trunk(b, out f)) trunk = false;
        string said = null;
        foreach (var w in burstBuf)
        {
            if (w.Exit && entry) continue;                   // the same path, seen from its other end
            float cc = Math.Min(w.Cc, 600f), power = 0.8f * spread * MathF.Pow(cc / 450f, 0.75f), r = MathF.Cbrt(cc * 1e-6f / 2.09f);
            if (w.Head)
            {
                if (s.Has(OrganKind.Brain)) continue;
                var head = b.Head;
                if (head == null) continue;
                BrainPose(b, head, out Vector3 at, out _, out _, out _);
                float miss = Line(at, w.P, w.In, 0.25f, out _) - 0.07f;
                Wreck(s, 0, Math.Min(power * (holes > 3 ? 1.2f : 3f), 0.85f), miss, r, ref said);
                continue;
            }
            if (!w.Trunk || !trunk) continue;
            pathBuf.Clear();
            for (int k = 1; k < OrganShapes.Kinds; k++)
            {
                var shape = organShapes[k];
                if (shape == null || s.Has((OrganKind)k)) continue;
                var c = OrganAt(b, (OrganKind)k, f);
                if (Line(c, w.P, w.In, 0.34f, out _) > shape.Radius + 0.03f) continue;
                float miss = float.MaxValue, along = 0f;
                for (int i = 0; i < shape.Points.Length; i++)
                {
                    var q = shape.Points[i];
                    float m = Line(c + f.Right * q.x + f.Up * q.y + f.Fwd * q.z, w.P, w.In, 0.34f, out float t) - shape.PointR[i] - 0.01f;
                    if (m < miss) { miss = m; along = t; }
                }
                pathBuf.Add((k, along, miss));
            }
            pathBuf.Sort((x, y) => x.Along.CompareTo(y.Along));
            float left = 1f;
            foreach (var (k, along, miss) in pathBuf)
                if (Wreck(s, k, power * left * MathF.Exp(-Math.Max(0f, along - 0.08f) / 0.16f), miss, r, ref said)) left *= 0.6f;
        }
        if (said != null && Settings.DebugLog.Value && struckLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id} hit through:{said}");
    }

    private bool Wreck(Insides s, int k, float power, float miss, float r, ref string said)
    {
        float hit = 1f - Math.Clamp(miss / (0.006f + r * 0.35f), 0f, 1f);
        if (hit <= 0f) return false;
        float add = power * organSoft[k] * hit * (0.15f + 1.45f * Rand());
        if (add < 0.004f) return true;
        s.Wear[k] += add;
        said += $" {OrganShapes.Name((OrganKind)k)} +{add * 100f:0}% ({s.Wear[k] * 100f:0}% wrecked)";
        return true;
    }

    // how far q is from the line into him, and how far along that is
    private static float Line(Vector3 q, Vector3 from, Vector3 dir, float len, out float along)
    {
        var d = q - from;
        along = Math.Clamp(Dot(d, dir), 0f, len);
        return (d - dir * along).magnitude;
    }

    // a hit's flesh wounds have opened: can it let something out?
    private void LookBehindOpenings(RagdollBody b, Insides s, int id, float amount, float now)
    {
        s.DueAt = 0f;
        if (s.Out >= (amount < 1.5f ? 3 : 6) || !Trunk(b, out var f)) return;
        float k1 = (1f + 0.12f * s.Out) / MathF.Sqrt(Math.Max(amount, 0.05f));
        bool log = Settings.DebugLog.Value && openingLogs < 40;
        Span<float> front = stackalloc float[OrganShapes.Kinds], share = stackalloc float[OrganShapes.Kinds], off = stackalloc float[OrganShapes.Kinds];
        int best = -1;
        float bestScore = float.MaxValue;
        Opening hole = default, waits = default;
        bool waiting = false;
        string said = null;
        foreach (var o in s.Openings)
        {
            if (o.Part == null) continue;
            Vector3 p = o.Part.TransformPoint(o.LocP), n = (Vector3)o.Part.TransformPoint(o.LocP + o.LocN) - p;
            if (!IsFiniteV(p) || n.sqrMagnitude < 1e-8f) continue;
            n = Unit(n);
            // (he lies on it, or it is against a wall: nothing gets out there)
            string against = null;
            bool pressed = n.y <= FallsBelow && Pressed(b, p, n, o.R, out against);
            // what lies behind it, and how far in
            for (int k = 1; k < OrganShapes.Kinds; k++)
            {
                share[k] = 0f;
                front[k] = float.MaxValue;
                var shape = organShapes[k];
                if (shape == null || organMeshes[k] == null || s.Has((OrganKind)k) || ModelTaken(s, id, (OrganKind)k)) continue;
                var c = OrganAt(b, (OrganKind)k, f);
                var rel = c - p;
                off[k] = (rel - n * Dot(rel, n)).magnitude;
                if (off[k] > o.R + shape.Radius) continue;
                int under = 0;
                for (int i = 0; i < shape.Points.Length; i++)
                {
                    var q = shape.Points[i];
                    var d = rel + f.Right * q.x + f.Up * q.y + f.Fwd * q.z;
                    float up = Dot(d, n);
                    if ((d - n * up).magnitude > o.R + shape.PointR[i] * 0.5f) continue;
                    under++;
                    front[k] = Math.Min(front[k], -up - shape.PointR[i]);
                }
                share[k] = under / (float)shape.Points.Length;
                if (front[k] > 0.2f || front[k] < -0.12f) share[k] = 0f;        // (on his far side, or not in front of it at all)
            }
            string list = null;
            for (int k = 1; k < OrganShapes.Kinds; k++)
            {
                if (share[k] <= 0f) continue;
                float need = organNeeds[k] * k1;
                string not = null;
                if (front[k] > OrganDeepest) not = "too deep";
                else if (off[k] > o.R * 1.0f + 0.015f && share[k] < 0.4f) not = "off to the side";
                else
                    for (int j = 1; j < OrganShapes.Kinds && not == null; j++)
                        if (j != k && share[j] >= 0.25f && front[j] < front[k] - 0.012f) not = "behind the " + OrganShapes.Name((OrganKind)j);
                if (not == null && 2f * o.R < need) not = $"needs {need * 100f:0.#} cm";
                // (shot to pieces: the shot itself drives the bits out)
                if (not == null && n.y > FallsBelow && s.Wear[k] < 1f) { not = "would fall out, but he lies with that side up"; waiting = true; waits = o; }
                if (not == null && pressed) { not = $"would fall out, but that side lies against {against}"; waiting = true; waits = o; organsPressedSinceLog++; }
                if (log) list += $"{(list == null ? "" : "; ")}{OrganShapes.Name((OrganKind)k)} {front[k] * 100f:0} cm in, {off[k] * 100f:0} off{(s.Wear[k] >= 0.01f ? $", {s.Wear[k] * 100f:0}% wrecked" : "")}: {not ?? "can come out"}";
                if (not != null) continue;
                float score = Math.Max(0f, front[k]) * 6f + off[k] / o.R + need / (2f * o.R);
                if (score < bestScore) { bestScore = score; best = k; hole = o; }
            }
            if (log) said += $" [{o.Region}, {o.R * 200f:0.#} cm, {o.Count} wounds: {list ?? "no organ behind it"}]";
        }
        s.WaitPart = null;
        if (waiting) { s.WaitPart = waits.Part; s.WaitP = waits.LocP; s.WaitN = waits.LocN; s.WaitR = waits.R; s.WaitAt = now + 0.5f; }
        string end = waiting ? "nothing comes out as he lies now" : "nothing comes out";
        if (best >= 0)
        {
            float need = organNeeds[best] * k1, chance = Math.Clamp(0.72f + 1.0f * (2f * hole.R / need - 1f), 0.72f, 0.97f) * Math.Clamp(amount, 0.4f, 1.3f);
            bool pulp = s.Wear[best] >= 1f;
            if (pulp || Rand() < chance)
            {
                Take(s, id, (OrganKind)best);
                if (!pulp) s.Out++;
                organAsks.Add(new OrganAsk
                {
                    B = b, Body = b.Pointer, Id = id, Kind = (OrganKind)best, At = now + 0.05f + 0.3f * Rand(), Since = now, Part = hole.Part, LocP = hole.LocP, LocN = hole.LocN,
                    Hole = Math.Clamp(hole.R * 0.95f, 0.035f, 0.11f), Curve = 0.145f, Push = 0.15f, Why = $"his {hole.Region} was open {hole.R * 200f:0} cm wide"
                });
                end = $"the {OrganShapes.Name((OrganKind)best)} {(pulp ? "is shot to pieces" : "comes out")}";
                s.NextAt = now + 1f + Rand();
            }
            else
            {
                organsHeldBackSinceLog++;
                end = $"the {OrganShapes.Name((OrganKind)best)} could have come out but stays in this time";
                s.NextAt = now + 0.6f;
            }
        }
        if (log && said != null) { openingLogs++; Plugin.L.LogInfo($"Sanguine: body {id} open:{said} -> {end}"); }
    }

    // shot to pieces inside him: what comes out of the wound is bits of it
    private void PulpOut(OrganAsk a, Vector3 p, Vector3 n, float now)
    {
        organsWreckedSinceLog++;
        var t = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, Vector3.up) : Cross(n, Vector3.right));
        var u = Cross(n, t);
        float size = organShapes[(int)a.Kind].Radius;
        int bits = Settings.Gore(Settings.FleshChunks) > 0f ? 4 + (int)(size * 60f) : 0;
        for (int i = 0; i < bits + 12; i++)
        {
            float ang = Rand() * 6.283f, r = a.Hole * 0.7f * MathF.Sqrt(Rand());
            var at = p + (t * MathF.Cos(ang) + u * MathF.Sin(ang)) * r + n * 0.012f;
            var v = n * (0.35f + 1.2f * Rand()) + RandomDir() * 0.45f;
            if (i < bits) Throw(at, v, 0.008f + 0.017f * Rand(), a.Kind == OrganKind.Brain ? (byte)1 : (byte)0, a.Body, a.Id, now);
            else if (FlyBudget()) Droplets.Launch(at, v * 1.3f, 0.002f + 0.004f * Rand(), BloodDroplets.Kind.Spurt, 0.2f + 0.5f * Rand());
        }
        SpurtSound(p, 0.8f);
        if (a.Kind == OrganKind.Brain) JellySpill(a.Body, a.Id, p + n * 0.03f, n, (int)(4f * JellyK + Rand()), 0.6f, 0.6f, now);
        if (organLogs >= 60) return;
        organLogs++;
        Plugin.L.LogInfo($"Sanguine: body {a.Id}: the {OrganShapes.Name(a.Kind)} is shot to pieces: {bits} bits of it come out ({a.Why})");
    }

    // ---------------------------------------------------------------- shapes by how wrecked it is

    private int SlotFor(OrganKind k, int torn)
    {
        for (; torn > 0; torn--)
        {
            int i = OrganShapes.Kinds * torn + (int)k;
            if (organMeshes[i] != null) return i;
        }
        return (int)k;
    }

    // shot or blown while it lies there: a piece goes, the rest lies as it lay
    private void TearGut(Gut g, int torn, Vector3 dir, float now)
    {
        int slot = SlotFor(g.Kind, torn);
        if (slot == g.Slot || slot < OrganShapes.Kinds) return;
        OrganShape was = organShapes[g.Slot], s = organShapes[slot];
        var old = g.B;
        var b = old.Into(s.Points, s.PointR, s.Skin, s.Middle - was.Middle);
        for (int i = 0; i < goo.Count; i++) if (goo[i].G == g) { var q = goo[i]; q.I = b.Nearest(old.X[q.I]); goo[i] = q; }
        LetLeaners(old);
        g.B = b;
        g.Slot = slot;
        g.Radius = s.Radius;
        g.Mf.sharedMesh = organMeshes[slot];
        g.Dirty = true;
        gutsTornSinceLog++;
        int bits = Settings.Gore(Settings.FleshChunks) > 0f ? 2 + rng.Next(3) : 0;
        for (int i = 0; i < bits; i++)
            Throw(b.C + RandomDir() * (g.Radius * 0.4f), b.Speed * 0.5f + (dir * 0.8f + RandomDir() + Vector3.up * 0.6f) * (0.5f + 0.9f * Rand()), 0.008f + 0.014f * Rand(), g.Kind == OrganKind.Brain ? (byte)1 : (byte)0, g.Body, g.Id, now);
        foreach (var o in grips) if (o.G == g) HoldPoints(o);
    }

    private void HurtGut(Gut g, Vector3 dir, float k, float now)
    {
        float share = g.Hurt / (g.Jelly ? 0.4f : organTough[(int)g.Kind]);
        if (share >= 1f) { BurstGut(g, dir, k, now); return; }
        if (g.Own != null) return;                           // (half a brain only bursts)
        if (share >= 0.66f) { if (g.Slot < OrganShapes.Kinds * 2) TearGut(g, 2, dir, now); }
        else if (share >= 0.33f && g.Slot < OrganShapes.Kinds) TearGut(g, 1, dir, now);
    }

    // what lay on it falls
    private void LetLeaners(SoftBody b)
    {
        foreach (var g in guts)
        {
            if (g.B.LeansOn != b) continue;
            g.B.LeansOn = null;
            g.B.Wake();
        }
    }
}
