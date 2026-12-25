using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Sinew strands (0.6.4): where a part comes off (a limb, the head, a piece of it), sticky strings of flesh
/// hang on between the two sides, stretch, thin out and snap one after the other. Each end springs back and
/// dangles a few seconds, and the blood on it flies off. Drawn in the drop mesh, as the organs' slime is.
/// (84) Each is a string of points that sags, swings and lags behind as he moves (they were stiff straight rods with
/// a collar every few cm, owner: "don't look the best"). It gives as it is pulled: longer and thinner, palest where it is
/// stretched most, flared where it holds on; it snaps where it is thinnest. Drawn as one tapering band each (CarlFlowDrops
/// kinds 9: sinew, 10: meat), the clots on them as drops hanging under them. Shreds of meat hang off wounds the same way.
/// </summary>
internal sealed partial class FlowCore
{
    private const int StrandPts = 9, TailPts = 6;
    // Kind 0: sinew, 1: a rope of meat. Lump: a clot or a bit of meat stuck on it, its radius; LumpAt: how far along.
    // Lm: how long it is now (it gives as it is pulled: never shorter again), L0: as it was made; L: snaps at that.
    private sealed class Strand
    {
        public Transform A, B;
        public Vector3 La, Lb;
        public float R, L, Until, Lump, LumpAt, Seed, Lm, L0, Born, DripAt, FloorY = -1e9f, LookAt;
        public byte Kind;
        public readonly Vector3[] P = new Vector3[StrandPts], Q = new Vector3[StrandPts];
        public bool Laid;
    }
    // what is left hanging: a sinew's end that springs back (Kind 0), a shred of meat (1). Way: the way it leaves him (T's space)
    private sealed class Tail
    {
        public Transform T;
        public Vector3 At, Way;
        public float Len, Rest, R, Until, Lump, FloorY = -1e9f, LookAt, Seed, Pale, HoldUntil;     // HoldUntil: it leaves the wound outwards till then, then only hangs
        public byte Kind;
        public readonly Vector3[] P = new Vector3[TailPts], Q = new Vector3[TailPts];
        public TornRim Of;                                   // (a head's torn rim it hangs off: goes when that does)
    }
    private sealed class PartsSeen { public bool Looked; public readonly HashSet<int> Slices = new(); public readonly HashSet<int> Sites = new(); }

    private readonly List<Strand> strands = new();
    private readonly List<Tail> tails = new();
    private readonly Dictionary<int, PartsSeen> partsSeen = new();
    private const int MaxStrands = 200, MaxTails = 260;
    private const int StrandQuadsEach = 2 * (StrandPts - 1) + 1, TailQuadsEach = 2 * (TailPts - 1) + 1;
    private int StrandQuads => strands.Count * StrandQuadsEach + tails.Count * TailQuadsEach;
    private bool strandsBroken;
    private int strandsMadeSinceLog, strandsSnappedSinceLog, partsOffSinceLog, strandLogs, strandDripsSinceLog, strandsOffAwaySinceLog;
    private readonly HashSet<IntPtr> awayNow = new();
    private float strandStretchMost;

    private static float StrandK => Math.Clamp(Settings.Gore(Settings.SinewStrands), 0f, 3f);

    private void UpdateStrands(float dt, float now)
    {
        if (strandsBroken) return;
        try
        {
            float k = StrandK;
            if ((k > 0f || GashesOn) && (headJobs.Count > 0 || (Time.frameCount & 1) == 0)) WatchParts(k, now);
            if (dt <= 0f) return;
            dt = Math.Min(dt, 0.05f);
            // (at a low frame rate two steps: a long step lets them stretch through themselves)
            int steps = dt > 0.021f ? 2 : 1;
            float h = dt / steps;
            // (88: what hangs on a part that was put away (shrunk to a speck inside him) hung in the air where that part was:
            // owner, "the flesh drips/strings float in air". A string to it snaps, leaving only the end on him; what hangs off it goes)
            awayNow.Clear();
            foreach (var g in goneParts) if (g.Rb != null && !g.Rb.WasCollected) awayNow.Add(g.Rb.transform.Pointer);
            for (int i = strands.Count - 1; i >= 0; i--)
            {
                var s = strands[i];
                if (s.A == null || s.B == null || s.A.WasCollected || s.B.WasCollected) { Drop(strands, i); continue; }
                if (awayNow.Count > 0 && (awayNow.Contains(s.A.Pointer) || awayNow.Contains(s.B.Pointer)))
                {
                    bool aGone = awayNow.Contains(s.A.Pointer), bGone = awayNow.Contains(s.B.Pointer);
                    Drop(strands, i);
                    strandsOffAwaySinceLog++;
                    if (aGone && bGone) continue;
                    int at = StrandPts / 2;
                    if (!aGone) LeaveTail(s.A, s.La, s.P, 0, at, 0.8f, ThinNow(s) * 0.8f, s.Kind, 0.4f, 4f + 8f * Rand(), 0f, s.Seed, now);
                    else LeaveTail(s.B, s.Lb, s.P, StrandPts - 1, at, 0.8f, ThinNow(s) * 0.8f, s.Kind, 0.4f, 4f + 8f * Rand(), 0f, s.Seed, now);
                    continue;
                }
                Vector3 a = s.A.TransformPoint(s.La), b = s.B.TransformPoint(s.Lb);
                if (!IsFiniteV(a) || !IsFiniteV(b)) { Drop(strands, i); continue; }
                float len = (b - a).magnitude;
                if (!s.Laid || (a - s.P[0]).sqrMagnitude > 0.25f || (b - s.P[StrandPts - 1]).sqrMagnitude > 0.25f) LayStrand(s, a, b);
                float was = s.Lm;
                // it gives as it is pulled (and stays as long)
                if (len > s.Lm) s.Lm = len;
                float speed = Math.Clamp((s.Lm - was) / dt, 0f, 6f);
                if (len >= s.L || now >= s.Until)
                {
                    Drop(strands, i);
                    strandsSnappedSinceLog++;
                    strandStretchMost = Math.Max(strandStretchMost, s.Lm / Math.Max(s.L0, 0.005f));
                    if (len > 1.2f) continue;                    // (what it hung on was put somewhere else: no ends to leave)
                    Snap(s, a, b, speed, now);
                    continue;
                }
                for (int st = 0; st < steps; st++) StepStrand(s, a, b, h);
                // (sagging: it lies on what is under it, not through it)
                if (now >= s.LookAt)
                {
                    s.LookAt = now + 0.35f + 0.3f * Rand();
                    int low = Lowest(s.P, StrandPts);
                    var p = s.P[low];
                    s.FloorY = p.y < Math.Min(a.y, b.y) - 0.004f && Physics.Raycast(p + new Vector3(0f, 0.05f, 0f), Vector3.down, out RaycastHit hit, 0.4f, SurfacesMask(), QueryTriggerInteraction.Ignore) ? hit.point.y : -1e9f;
                }
                // blood runs down to where it hangs lowest and drips off there, while it is fresh
                if (now >= s.DripAt)
                {
                    float age = now - s.Born;
                    s.DripAt = now + (0.7f + 1.8f * Rand()) * (1f + age / 5f);
                    int low = Lowest(s.P, StrandPts);
                    if (age < 25f && s.P[low].y < Math.Min(a.y, b.y) - 0.005f && s.P[low].y > s.FloorY + 0.01f && FlyBudget())
                    {
                        Droplets.Launch(s.P[low] + new Vector3(0f, -Math.Max(s.R, 0.001f), 0f), (s.P[low] - s.Q[low]) / Math.Max(h, 1e-3f) * 0.5f, Math.Clamp(s.R * 2.2f, 0.0018f, 0.0045f), BloodDroplets.Kind.Drip, 0.03f + 0.05f * Rand());
                        strandDripsSinceLog++;
                    }
                }
            }
            for (int i = tails.Count - 1; i >= 0; i--)
            {
                var t = tails[i];
                if (t.T == null || t.T.WasCollected || t.Of != null && t.Of.Dropped) { Drop(tails, i); continue; }
                if (awayNow.Count > 0 && awayNow.Contains(t.T.Pointer)) { Drop(tails, i); strandsOffAwaySinceLog++; continue; }
                Vector3 w = t.T.TransformPoint(t.At);
                if (now > t.Until || !IsFiniteV(w))
                {
                    Drop(tails, i);
                    var tip = t.P[TailPts - 1];
                    if (IsFiniteV(tip) && Rand() < 0.6f && FlyBudget()) Droplets.Launch(tip, Vector3.zero, 0.003f, BloodDroplets.Kind.Drip, 0.04f);
                    continue;
                }
                if ((w - t.P[0]).sqrMagnitude > 0.25f) { var by = w - t.P[0]; for (int q = 0; q < TailPts; q++) { t.P[q] += by; t.Q[q] += by; } }
                // (88: only at first: held out for good, shreds stood up off the top of a head like hooks)
                Vector3 way = t.Kind == 1 && now < t.HoldUntil && t.Way.sqrMagnitude > 0.5f ? Unit((Vector3)t.T.TransformDirection(t.Way)) : default;
                if (way.y > 0.2f) way = Unit(new Vector3(way.x, 0.2f, way.z));
                for (int st = 0; st < steps; st++) StepTail(t, w, way, h);
                // (the longer ones hang down to the floor under him: lie on it)
                if (t.Len >= 0.012f || t.Lump > 0f)
                {
                    if (now >= t.LookAt)
                    {
                        t.LookAt = now + 0.3f + 0.25f * Rand();
                        t.FloorY = Physics.Raycast(w + new Vector3(0f, 0.03f, 0f), Vector3.down, out RaycastHit hit, 0.08f + t.Len, SurfacesMask(), QueryTriggerInteraction.Ignore) ? hit.point.y : -1e9f;
                    }
                }
            }
        }
        catch (Exception e)
        {
            strandsBroken = true;
            ClearStrands();
            Plugin.L.LogWarning($"Sanguine: sinew strands turned off: {e}");
        }
    }

    private static int Lowest(Vector3[] p, int n)
    {
        int low = 1;
        for (int q = 2; q < n - 1; q++) if (p[q].y < p[low].y) low = q;
        return low;
    }

    private static void LayStrand(Strand s, Vector3 a, Vector3 b)
    {
        for (int q = 0; q < StrandPts; q++) s.P[q] = s.Q[q] = Vector3.Lerp(a, b, q / (StrandPts - 1f));
        s.Laid = true;
    }

    // one step: pinned at both ends, the rest falls, swings and lags behind, held together only where it is pulled
    // (a string: slack, it sags)
    private static void StepStrand(Strand s, Vector3 a, Vector3 b, float dt)
    {
        const int n = StrandPts;
        float damp = MathF.Exp(-2.6f * dt), g = 9.81f * (s.Kind == 1 ? 0.75f : 1f) * dt * dt;
        s.P[0] = s.Q[0] = a;
        s.P[n - 1] = s.Q[n - 1] = b;
        for (int i = 1; i < n - 1; i++)
        {
            var p = s.P[i];
            var v = (p - s.Q[i]) * damp;
            s.Q[i] = p;
            s.P[i] = new Vector3(p.x + v.x, p.y + v.y - g, p.z + v.z);
        }
        float seg = s.Lm / (n - 1);
        for (int it = 0; it < 6; it++)
            for (int i = 0; i < n - 1; i++)
            {
                var d = s.P[i + 1] - s.P[i];
                float l = d.magnitude;
                if (l <= seg || l < 1e-7f) continue;
                float wi = i == 0 ? 0f : 1f, wj = i + 1 == n - 1 ? 0f : 1f, w = wi + wj;
                if (w <= 0f) continue;
                var c = d * ((l - seg) / (l * w));
                s.P[i] += c * wi;
                s.P[i + 1] -= c * wj;
            }
        if (s.FloorY > -1e8f)
        {
            float lo = s.FloorY + Math.Max(s.R, 0.0008f);
            for (int i = 1; i < n - 1; i++)
                if (s.P[i].y < lo) { var p = s.P[i]; s.P[i] = new Vector3(p.x, lo, p.z); var q = s.Q[i]; s.Q[i] = new Vector3(p.x + (q.x - p.x) * 0.3f, lo, p.z + (q.z - p.z) * 0.3f); }
        }
    }

    private static void StepTail(Tail t, Vector3 w, Vector3 way, float dt)
    {
        const int n = TailPts;
        t.Len += (t.Rest - t.Len) * Math.Min(1f, dt * 10f);
        float damp = MathF.Exp(-(t.Kind == 1 ? 3.2f : 2.4f) * dt), g = 9.81f * dt * dt, seg = t.Len / (n - 1);
        t.P[0] = t.Q[0] = w;
        for (int i = 1; i < n; i++)
        {
            var p = t.P[i];
            var v = (p - t.Q[i]) * damp;
            t.Q[i] = p;
            t.P[i] = new Vector3(p.x + v.x, p.y + v.y - g, p.z + v.z);
        }
        for (int it = 0; it < 4; it++)
        {
            // (a shred leaves the wound outwards before it droops)
            if (way.sqrMagnitude > 0.5f) t.P[1] = Vector3.Lerp(t.P[1], w + way * seg, 0.30f);
            for (int i = 0; i < n - 1; i++)
            {
                var d = t.P[i + 1] - t.P[i];
                float l = d.magnitude;
                if (l < 1e-7f) continue;
                float wi = i == 0 ? 0f : 0.5f, wj = i == 0 ? 1f : 0.5f;
                var c = d * ((l - seg) / l);
                t.P[i] += c * wi;
                t.P[i + 1] -= c * wj;
            }
            // (meat is stiff enough to curl, not fold)
            if (t.Kind == 1)
                for (int i = 0; i + 2 < n; i++)
                {
                    var d = t.P[i + 2] - t.P[i];
                    float l = d.magnitude, least = seg * 1.45f;
                    if (l >= least || l < 1e-7f) continue;
                    var c = d * ((least - l) / l);
                    if (i == 0) t.P[i + 2] += c; else { t.P[i] -= c * 0.5f; t.P[i + 2] += c * 0.5f; }
                }
        }
        if (t.FloorY > -1e8f)
        {
            float lo = t.FloorY + Math.Max(t.R, 0.0008f) * 1.1f;
            for (int i = 1; i < n; i++)
            {
                float l2 = i == n - 1 ? Math.Max(lo, t.FloorY + t.Lump * 0.9f) : lo;
                if (t.P[i].y < l2) { var p = t.P[i]; t.P[i] = new Vector3(p.x, l2, p.z); var q = t.Q[i]; t.Q[i] = new Vector3(p.x + (q.x - p.x) * 0.3f, l2, p.z + (q.z - p.z) * 0.3f); }
            }
        }
    }

    private static void Drop(List<Strand> l, int i) { l[i] = l[l.Count - 1]; l.RemoveAt(l.Count - 1); }
    private static void Drop(List<Tail> l, int i) { l[i] = l[l.Count - 1]; l.RemoveAt(l.Count - 1); }

    // a string between two things: la, lb in their own spaces; r its thickness; it snaps pulled out past `extra` (m) more than
    // it is now, or at `until`
    private Strand AddStrand(Transform a, Vector3 la, Transform b, Vector3 lb, float r, float extra, float until, byte kind, float lump, float lumpAt, float now)
    {
        if (a == null || b == null || strands.Count >= MaxStrands) return null;
        Vector3 pa = a.TransformPoint(la), pb = b.TransformPoint(lb);
        if (!IsFiniteV(pa) || !IsFiniteV(pb)) return null;
        float d = (pb - pa).magnitude;
        var s = new Strand
        {
            A = a, B = b, La = la, Lb = lb, R = r, Kind = kind, Lump = lump, LumpAt = lumpAt, Until = until, Born = now, Seed = Rand(),
            // (a little slack from the start: it hangs)
            L0 = d * (1.05f + 0.3f * Rand()) + 0.004f + 0.006f * Rand(), DripAt = now + 0.3f + Rand(), LookAt = now + 0.1f * Rand()
        };
        s.Lm = s.L0;
        s.L = Math.Max(d + extra, s.L0 * 1.6f + 0.02f);
        LayStrand(s, pa, pb);
        strands.Add(s);
        strandsMadeSinceLog++;
        return s;
    }

    // it snaps where it is thinnest (near its middle): both ends spring back, the blood on it goes flying; what stuck on it
    // stays on the end nearer to it
    private void Snap(Strand s, Vector3 a, Vector3 b, float speed, float now)
    {
        int at = StrandPts / 2 + rng.Next(-1, 2);
        float share = at / (StrandPts - 1f), r = ThinNow(s) * 0.8f;
        var d = (b - a).sqrMagnitude > 1e-8f ? Unit(b - a) : Vector3.up;
        bool meaty = s.Kind == 1 || s.R > 0.0024f;
        float pale = Math.Clamp(0.15f + 0.85f * Stretch(s), 0f, 0.97f);
        LeaveTail(s.A, s.La, s.P, 0, at, (0.6f + 0.5f * speed), r, s.Kind, pale, meaty ? 10f + 25f * Rand() : 3f + 9f * Rand(), s.LumpAt < share ? s.Lump : 0f, s.Seed, now);
        LeaveTail(s.B, s.Lb, s.P, StrandPts - 1, at, (0.6f + 0.5f * speed), r, s.Kind, pale, meaty ? 10f + 25f * Rand() : 3f + 9f * Rand(), s.LumpAt >= share ? s.Lump : 0f, s.Seed + 0.5f, now);
        float len = (b - a).magnitude;
        int n = 1 + (int)Math.Min(4f, len / 0.06f);
        for (int q = 0; q < n && FlyBudget(); q++)
            Droplets.Launch(Vector3.Lerp(a, b, (q + Rand()) / n), RandomDir() * (0.3f + 0.25f * speed) + d * ((Rand() - 0.5f) * (0.8f + speed)), Math.Clamp(s.R * 1.8f, 0.0016f, 0.0045f), BloodDroplets.Kind.Drip, 0.05f + 0.06f * Rand());
    }

    // how much it has been pulled out (0: as made, 1: four times as long)
    private static float Stretch(Strand s) => Math.Clamp((s.Lm / Math.Max(s.L0, 0.003f) - 1f) / 3f, 0f, 1f);
    // .. and so how thick it is now (what it is made of stays: longer is thinner)
    private static float ThinNow(Strand s) => s.R * Math.Max(MathF.Sqrt(s.L0 / Math.Max(s.Lm, s.L0)), 0.3f);

    // what is left of a snapped string: its points from `from` to `to` (along p), on t at `at` (t's space), the rest
    // springing back towards t
    private void LeaveTail(Transform t, Vector3 at, Vector3[] p, int from, int to, float recoil, float r, byte kind, float pale, float life, float lump, float seed, float now)
    {
        if (t == null) return;
        if (tails.Count >= MaxTails) Drop(tails, 0);
        var tl = new Tail { T = t, At = at, R = r, Kind = kind, Pale = pale, Lump = lump, Seed = seed, Until = now + life };
        // its points, evenly along what it was
        int step = to >= from ? 1 : -1;
        float all = 0f;
        for (int q = from; q != to; q += step) all += (p[q + step] - p[q]).magnitude;
        // (105: only the first few cm of it: a string pulled out to half a metre (a head popping off) left ends as long, drawn as straight
        // dark rods with a clot on each (capture 20261218-175601). Meat 4-11 cm, sinew 8 cm at most (it springs back shorter still)
        tl.Len = Math.Max(Math.Min(all, kind == 1 ? 0.04f + 0.07f * Rand() : 0.08f), 0.004f);
        // (sinew springs back short; meat hangs as long as it was)
        tl.Rest = kind == 1 ? tl.Len : Math.Min(tl.Len, Math.Max(0.006f, tl.Len * (0.3f + 0.35f * Rand())));
        int k = from;
        float done = 0f, segAt = 0f;
        for (int q = 0; q < TailPts; q++)
        {
            float want = tl.Len * q / (TailPts - 1f);
            while (k != to && done + (p[k + step] - p[k]).magnitude < want) { done += (p[k + step] - p[k]).magnitude; k += step; }
            Vector3 x = p[k];
            if (k != to) { float l = (p[k + step] - p[k]).magnitude; segAt = l > 1e-7f ? (want - done) / l : 0f; x = Vector3.Lerp(p[k], p[k + step], Math.Clamp(segAt, 0f, 1f)); }
            tl.P[q] = x;
        }
        // (it flies back towards where it holds on: its points a step behind that)
        for (int q = 0; q < TailPts; q++)
        {
            var back = q > 0 ? Unit(tl.P[q - 1] - tl.P[q]) : default;
            tl.Q[q] = tl.P[q] - back * (recoil * (q / (TailPts - 1f)) * 0.016f);
        }
        tails.Add(tl);
    }

    // Shreds of flesh hanging off a wound or a torn edge (owner: "more sinew / bits of flesh connected"): tags of meat on
    // a string, some with a clot at the end, swinging with him, for half a minute or so. at: on him (world), out: the way
    // off his skin there, spread: how far round at they hang from. t: what they go with.
    private int fleshHungSinceLog, chunksTetheredSinceLog;
    private void HangFlesh(Transform t, Vector3 at, Vector3 way, int count, float spread, float now)
    {
        float k = StrandK;
        if (t == null || k <= 0f || strandsBroken || !IsFiniteV(at)) return;
        count = (int)(count * Math.Min(k, 2f) + Rand());
        var u = Unit(Cross(way, MathF.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right));
        var w = Cross(way, u);
        for (int i = 0; i < count; i++)
        {
            float a = 6.2832f * Rand(), o = spread * MathF.Sqrt(Rand());
            HangTag(t, at + (u * MathF.Cos(a) + w * MathF.Sin(a)) * o, way, now);
        }
    }

    // .. off a torn edge (head, limb) or the edge of flesh torn open: from points along it, hanging outwards and down
    private void HangOffRim(TornRim r, int count, float now, bool tie = false)
    {
        float k = StrandK;
        if (r == null || r.Bone == null || k <= 0f || strandsBroken) return;
        bool edge = r.Wound && r.EdgeAt != null && r.EdgeAt.Count > 0;
        if (!edge && (r.Tips == null || r.Tips.Count == 0)) return;
        count = (int)(count * Math.Min(k, 2f) + Rand());
        Vector3 mid = r.Bone.TransformPoint(r.Mid), o = Unit(r.Bone.TransformDirection(r.Out));
        for (int i = 0; i < count; i++)
        {
            Vector3 p = edge ? EdgeOnHim(r, rng.Next(r.EdgeAt.Count)) : r.Bone.TransformPoint(r.Tips[rng.Next(r.Tips.Count)]);
            if (!IsFiniteV(p) || (p - mid).sqrMagnitude > 0.09f) continue;
            var way = Unit(Unit(p - mid) * 0.6f + o * 0.45f + Vector3.down * 0.3f);
            HangTag(r.Bone, p - way * 0.004f, way, now, tie ? r : null);
        }
    }

    private Tail HangTag(Transform t, Vector3 p, Vector3 way, float now, TornRim of = null)
    {
        if (t == null || !IsFiniteV(p)) return null;
        if (tails.Count >= MaxTails) Drop(tails, 0);
        // (88: out and down, never up: on the top of a head they stood up)
        if (way.y > 0.1f) way = new Vector3(way.x, 0.1f, way.z);
        if (way.sqrMagnitude < 0.04f) way = way + Vector3.down * 0.5f;
        way = Unit(way + Vector3.down * 0.25f);
        float len = 0.015f + 0.055f * Rand() * (0.4f + 0.6f * Rand()), r = 0.0010f + 0.0018f * Rand();
        var tl = new Tail
        {
            T = t, Of = of, At = t.InverseTransformPoint(p), Way = t.InverseTransformDirection(way), Len = len, Rest = len, R = r, Kind = 1, Pale = 0.2f + 0.5f * Rand(),
            Lump = Rand() < 0.65f ? 0.0022f + 0.004f * Rand() : 0f, Seed = Rand(), Until = now + 18f + 30f * Rand(), HoldUntil = now + 0.35f + 0.3f * Rand()
        };
        // (out of the wound, then it falls: let go a little way out)
        var side = RandomDir() * 0.35f;
        for (int q = 0; q < TailPts; q++)
        {
            float f = q / (TailPts - 1f);
            tl.P[q] = p + Unit(way + side * f) * (len * f * 0.8f) + new Vector3(0f, -len * f * f * 0.3f, 0f);
            tl.Q[q] = tl.P[q] - way * (0.004f * f);
        }
        tails.Add(tl);
        fleshHungSinceLog++;
        return tl;
    }

    // a piece flying off on strings of sinew that stretch and snap (from: what it came off, at: where on it)
    private void TetherChunk(Transform from, Vector3 at, FleshBit c, float now)
    {
        if (c == null || c.Go == null || from == null || StrandK <= 0f || strandsBroken || strands.Count >= MaxStrands - 2) return;
        var to = c.Go.transform;
        int n = 1 + (Rand() < 0.5f ? 1 : 0);
        for (int i = 0; i < n; i++)
        {
            float big = Rand();
            AddStrand(from, from.InverseTransformPoint(at + RandomDir() * 0.008f), to, Vector3.zero, 0.0006f + 0.0020f * big, 0.10f + 0.30f * Rand() * (0.5f + big),
                      now + 0.8f + 2.5f * Rand(), 0, Rand() < 0.3f ? 0.002f + 0.003f * Rand() : 0f, 0.3f + 0.4f * Rand(), now);
        }
        chunksTetheredSinceLog++;
    }

    // parts come off since the last look: cuts right through, and the game's joints come apart
    private void WatchParts(float k, float now)
    {
        var own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            int id = b.Id;
            if (!partsSeen.TryGetValue(id, out var seen))
            {
                if (partsSeen.Count > 200) partsSeen.Clear();
                partsSeen[id] = seen = new PartsSeen();
            }
            bool first = !seen.Looked;                        // what was off before is left alone
            seen.Looked = true;
            WatchSlices(b, id, seen, first, k, now);
            if (!first && (Time.frameCount & 3) != 0) continue;
            var sites = HumanoidSever.For(b)?.Sites;
            for (int i = 0; sites != null && i < sites.Count; i++)
            {
                if (seen.Sites.Contains(i)) continue;
                var s = sites[i];
                if (s == null || !s.Separated) continue;
                seen.Sites.Add(i);
                if (first || SpineTornLately(id, now)) continue;
                HitZone x = s.First, y = s.Stump;
                if (x == null || y == null || x.Pointer == y.Pointer) continue;
                Transform tx = x.transform, ty = y.transform;
                Vector3 px = tx.position, py = ty.position, p = (px + py) * 0.5f;
                try { var j = x.Joint; if (j != null) p = j.transform.TransformPoint(j.anchor); } catch { }
                var n = py - px;
                if (n.sqrMagnitude < 1e-6f || !IsFiniteV(p) || n.magnitude > 1.2f) continue;
                BodyRegion rx = x.Region, ry = y.Region;
                bool waist = (rx == BodyRegion.Chest || rx == BodyRegion.Pelvis) && (ry == BodyRegion.Chest || ry == BodyRegion.Pelvis);
                if (k > 0f && !SearedAt(b, p)) Between(tx, ty, p, Unit(n), waist ? 0.10f : rx == BodyRegion.Head ? 0.045f : 0.035f, waist ? 12f : 6f, k, now, id, $"{x.name} off");
            }
        }
    }

    // (176: a body's cuts right through since the last look; also as the game has just built its cut mesh, FlowCore.Limbs.Clean.cs EndsOnBuilt)
    private readonly Dictionary<(int, int), float> sliceSince = new();
    private IntPtr tornCutBody; private float tornCutAt = -9f;
    private void TornCut(RagdollBody b, float now) { tornCutBody = b.Pointer; tornCutAt = now; }
    private void WatchSlices(RagdollBody b, int id, PartsSeen seen, bool first, float k, float now)
    {
            var slices = HumanoidCut.Of(b)?.Slices;
            for (int i = 0; slices != null && i < slices.Count; i++)
            {
                var c = slices[i];
                if (c == null || seen.Slices.Contains(c.Id)) continue;
                var part = c.Part;
                if (part == null) { seen.Slices.Add(c.Id); continue; }
                if (!(c.Split || c.Detached)) continue;
                SlicePlane(c, part, out Vector3 p, out Vector3 n);
                // (86: the two sides by which side of the cut they lie on; at his neck the other side is his chest, not a piece of the
                // head, and cut lengthwise both halves lay as near: the same piece came back for both, and it was skipped for good)
                bool body = part.Region == BodyRegion.Chest || part.Region == BodyRegion.Pelvis;
                // (187: told apart in his skin's own space first: two pieces flung apart, or his other arm lying nearer, went wrong)
                bool sides = OwnHalves(b, part, p, n, out Rigidbody a, out Rigidbody d) || CutSides(b, part, p, n, out a, out d, true);
                if (!sides && !first)
                {
                    // (186: its own two pieces first; his other parts only once those haven't come for a while: cut at his neck, his head goes whole)
                    if (!sliceSince.TryGetValue((id, c.Id), out float since) || now < since) { if (sliceSince.Count > 200) sliceSince.Clear(); sliceSince[(id, c.Id)] = since = now; }
                    if (now - since >= (body ? 0.35f : 0.12f)) sides = CutSides(b, part, p, n, out a, out d, false, !body);
                }
                if (!first && !sides) continue;      // (not in two pieces yet, or a joint: below)
                seen.Slices.Add(c.Id);
                if (first) continue;
                var region = part.Region;
                // (a head just blown open: nothing hangs on to what flew off)
                if (region == BodyRegion.Head && headStates.TryGetValue(id, out var hs) && hs.Done >= (int)HeadBreak.Blown && now - hs.BrokeAt < 3f) continue;
                if (SpineTornLately(id, now)) continue;      // (96: his head torn off at the neck: FlowCore.Spine.cs sees to the strings there)
                bool head = region == BodyRegion.Head, trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis;
                // (a blade's cut: clean ends of ours, and only a few strings; FlowCore.Limbs.Clean.cs)
                bool ripped = tornCutBody == b.Pointer && now - tornCutAt < 1.2f && now >= tornCutAt;      // (186: by wheels, rollers or a fan: torn, not cut)
                bool blade = (BladeInHand() || SawNow(b, now)) && !OwnChopNow(b, now);      // (137: the slaughterhouse's band saw too)
                if (blade) try { DropOpensAcross(b, id, p, n); CleanCut(b, id, part, p, n, a, d, now, saw: ripped || ChainsawInHand()); } catch (Exception e) { if (cleanLogs++ < 40) Plugin.L.LogWarning($"Sanguine: cut ends: {e.Message}"); }
                if (k > 0f && !SearedAt(b, p)) Between(a.transform, d.transform, p, n, head ? 0.065f : trunk ? 0.11f : 0.035f, (head ? 8f : trunk ? 12f : 6f) * (blade && !ripped ? 0.3f : 1f), k, now, id, $"{part.name} cut through", ripped ? 2 : 0);
            }
    }

    // strings between the two sides of a cut (p, its normal n, r across), each stuck to the same spot of both now.
    // ropes: that many thick ropes of meat besides (they stretch far, some with clots on them); life: the thin ones hang on
    // at least that long (0: 4-18 s)
    private void Between(Transform a, Transform b, Vector3 p, Vector3 n, float r, float many, float k, float now, int id, string why, int ropes = 0, float life = 0f)
    {
        partsOffSinceLog++;
        var u = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        var w = Cross(n, u);
        int count = Math.Min((int)(many * (0.6f + 0.8f * Rand()) * k + Rand()), MaxStrands - strands.Count), made = 0;
        for (int i = 0; i < count; i++)
        {
            float t = 6.2832f * Rand(), o = r * (0.35f + 0.6f * MathF.Sqrt(Rand())), t2 = t + (Rand() - 0.5f) * 0.7f;
            var at = p + (u * MathF.Cos(t) + w * MathF.Sin(t)) * o;
            var to = p + (u * MathF.Cos(t2) + w * MathF.Sin(t2)) * (o * (0.8f + 0.35f * Rand()));
            // (most of them thin wisps; a few thick: those hold on the longest)
            float big = Rand() * Rand();
            if (AddStrand(a, a.InverseTransformPoint(at), b, b.InverseTransformPoint(to), 0.0004f + 0.0022f * big, 0.04f + 0.14f * Rand() + 0.26f * big,
                          now + (life > 0f ? life * (0.5f + Rand()) : 4f + 14f * Rand()), 0, big > 0.3f && Rand() < 0.35f ? 0.002f + 0.003f * Rand() : 0f, 0.25f + 0.5f * Rand(), now) != null) made++;
        }
        int thick = Math.Min((int)(ropes * Math.Min(k, 2f) + Rand() * 0.8f), MaxStrands - strands.Count), ropesMade = 0;
        for (int i = 0; i < thick; i++)
        {
            float t = 6.2832f * Rand(), o = r * (0.2f + 0.7f * MathF.Sqrt(Rand()));
            var at = p + (u * MathF.Cos(t) + w * MathF.Sin(t)) * o;
            var to = at + (u * (Rand() - 0.5f) + w * (Rand() - 0.5f)) * 0.012f;
            if (AddStrand(a, a.InverseTransformPoint(at), b, b.InverseTransformPoint(to), 0.0024f + 0.0020f * Rand(), 0.18f + 0.26f * Rand(),
                          now + 20f + 40f * Rand(), 1, Rand() < 0.55f ? 0.0035f + 0.0045f * Rand() : 0f, 0.3f + 0.4f * Rand(), now) != null) ropesMade++;
        }
        if (Settings.DebugLog.Value && strandLogs++ < 16) Plugin.L.LogInfo($"Sanguine: body {id}: {why}: {made} strands of sinew{(ropesMade > 0 ? $" and {ropesMade} ropes of meat" : "")} hold on between '{a.name}' and '{b.name}'");
    }

    // ---------------------------------------------------------------- drawn: one tapering band each, rounded across

    private readonly Vector3[] ribP = new Vector3[2 * StrandPts], ribA = new Vector3[2 * StrandPts], ribN = new Vector3[2 * StrandPts];
    private readonly float[] ribW = new float[2 * StrandPts], ribU = new float[2 * StrandPts], ribH = new float[2 * StrandPts], ribT = new float[2 * StrandPts];

    // a smooth line through n points (one more between each two), into ribP
    private int Smooth(Vector3[] p, int n)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            ribP[m++] = p[i];
            if (i + 1 == n) break;
            Vector3 a = i > 0 ? p[i - 1] : p[0] * 2f - p[1], d = i + 2 < n ? p[i + 2] : p[n - 1] * 2f - p[n - 2];
            ribP[m++] = (p[i] + p[i + 1]) * 0.5625f - (a + d) * 0.0625f;
        }
        return m;
    }

    private int AddStrands(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        foreach (var s in strands)
        {
            if (!s.Laid || drawn + StrandQuadsEach > dropCap) continue;
            var mid = s.P[StrandPts / 2];
            float far = (mid - cam).magnitude;
            if (far > 25f || !IsFiniteV(mid)) continue;
            int m = Smooth(s.P, StrandPts);
            float r = ThinNow(s), st = Stretch(s);
            // flared where it holds on, thinnest in its middle the more it is pulled, a little uneven, swollen round a clot
            for (int i = 0; i < m; i++)
            {
                float t = i / (m - 1f), e = MathF.Abs(2f * t - 1f);
                float flare = 1f + (s.Kind == 1 ? 0.5f : 1.0f) * (MathF.Exp(-t / 0.09f) + MathF.Exp(-(1f - t) / 0.09f));
                float neck = 1f - st * (0.45f - 0.45f * e * MathF.Sqrt(e));
                float wob = 1f + (s.Kind == 1 ? 0.30f : 0.18f) * (0.6f * MathF.Sin(t * 13f + s.Seed * 40f) + 0.4f * MathF.Sin(t * 31f + s.Seed * 17f));
                float w = r * flare * neck * wob;
                if (s.Lump > 0f) { float x = (t - s.LumpAt) / 0.07f; w += s.Lump * 0.55f * MathF.Exp(-x * x); }
                ribW[i] = w;
            }
            float kind = s.Kind == 1 ? 10.35f : 9f + Math.Clamp(0.12f + 0.85f * st, 0f, 0.97f);
            drawn = Ribbon(cam, drawn, m, kind, s.Seed * 37f, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            if (s.Lump > 0f && drawn < dropCap)
            {
                // a clot hangs under it: a drop, pointed up where it holds on
                float f = s.LumpAt * (m - 1);
                int i0 = Math.Min((int)f, m - 2);
                var q = Vector3.Lerp(ribP[i0], ribP[i0 + 1], f - i0) + new Vector3(0f, -s.Lump * 0.45f, 0f);
                drawn = Clot(drawn, cam, q, new Vector3(0f, -1f, 0f), s.Lump, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            }
        }
        foreach (var t in tails)
        {
            if (t.T == null || drawn + TailQuadsEach > dropCap) continue;
            var tip = t.P[TailPts - 1];
            if ((tip - cam).magnitude > 25f || !IsFiniteV(tip)) continue;
            int m = Smooth(t.P, TailPts);
            for (int i = 0; i < m; i++)
            {
                float f = i / (m - 1f), w;
                if (t.Kind == 1)
                {
                    // a shred of meat: uneven, rounded off at its end, or swelling into the clot on it
                    w = t.R * (1.2f + 0.35f * MathF.Sin(f * 9f + t.Seed * 30f) + 0.6f * MathF.Exp(-f / 0.12f)) * (t.Lump > 0f ? 1f : 1f - 0.45f * f * f);
                    if (t.Lump > 0f) w = Math.Max(w, t.Lump * 0.85f * Step01(0.55f, 1f, f));
                }
                // a sinew's end: flared where it holds, frayed thin where it snapped
                else w = t.R * (1f + 1.3f * MathF.Exp(-f / 0.12f)) * (1f - 0.7f * f) * (1f + 0.15f * MathF.Sin(f * 17f + t.Seed * 20f));
                ribW[i] = w;
            }
            float kind = t.Kind == 1 ? 10f + Math.Clamp(0.25f + 0.5f * t.Pale, 0f, 0.97f) : 9f + Math.Clamp(t.Pale, 0f, 0.97f);
            drawn = Ribbon(cam, drawn, m, kind, t.Seed * 37f, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            if (t.Lump > 0f && drawn < dropCap)
            {
                var way = tip - t.P[TailPts - 2];
                way = way.sqrMagnitude > 1e-10f ? Unit(way) : new Vector3(0f, -1f, 0f);
                drawn = Clot(drawn, cam, tip + way * (t.Lump * 0.35f), way, t.Lump, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            }
        }
        return drawn;
    }
    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6f), 0f, 1f); return t * t * (3f - 2f * t); }

    // the band through ribP[0..m) with widths ribW: quads sharing their corners, so it is one piece; uv = (along it in m,
    // across -1..1), uv2 = (kind, share of its pixels left out when it is under a pixel wide)
    private int Ribbon(Vector3 cam, int drawn, int m, float kind, float u0, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        Vector3 lastB = default;
        float u = u0;
        for (int i = 0; i < m; i++)
        {
            var p = ribP[i];
            var n = cam - p;
            float dist = n.magnitude;
            if (dist < 0.03f) return drawn;
            n = n / dist;
            var a = ribP[Math.Min(i + 1, m - 1)] - ribP[Math.Max(i - 1, 0)];
            a = a - n * Dot(a, n);
            float la = a.magnitude;
            if (la > 1e-7f) a = a / la;
            else if (lastB.sqrMagnitude > 0.5f) a = Cross(lastB, n);
            else a = Unit(Cross(n, Vector3.up));
            var b = Cross(n, a);
            lastB = b;
            if (i > 0) u += (p - ribP[i - 1]).magnitude;
            float w = Math.Max(ribW[i], 1e-5f), half = Math.Max(w, dist * 0.0008f);
            // (its corners, kept in ribA / ribN / ribH: the next quad starts from the same ones)
            ribA[i] = a; ribN[i] = n; ribH[i] = half; ribU[i] = u; ribT[i] = 1f - w / half;
            lx = Math.Min(lx, p.x - 0.1f); ly = Math.Min(ly, p.y - 0.1f); lz = Math.Min(lz, p.z - 0.1f);
            hx = Math.Max(hx, p.x + 0.1f); hy = Math.Max(hy, p.y + 0.1f); hz = Math.Max(hz, p.z + 0.1f);
        }
        for (int i = 0; i + 1 < m && drawn < dropCap; i++)
        {
            int o = drawn * 4;
            Corner(o,     i,     -1f, kind);
            Corner(o + 1, i + 1, -1f, kind);
            Corner(o + 2, i + 1,  1f, kind);
            Corner(o + 3, i,      1f, kind);
            drawn++;
        }
        return drawn;
    }
    private void Corner(int v, int i, float side, float kind)
    {
        Vector3 a = ribA[i], n = ribN[i], b = Cross(n, a), p = ribP[i] + b * (ribH[i] * side);
        mPos[v] = p;
        mNor[v] = n;
        mTan[v] = new Vector4(a.x, a.y, a.z, 1f);
        mUv[v] = new Vector2(ribU[i], side);
        mUv2[v] = new Vector2(kind, ribT[i]);
    }

    // a clot: a dark drop, pointed where it hangs from (way: the way it hangs)
    private int Clot(int drawn, Vector3 cam, Vector3 p, Vector3 way, float r, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        var nrm = cam - p;
        float dist = nrm.magnitude;
        if (dist < 0.03f || dist > 25f || !IsFiniteV(p)) return drawn;
        nrm = nrm / dist;
        var a = way - nrm * Dot(way, nrm);
        a = a.sqrMagnitude < 1e-8f ? Unit(Cross(nrm, Vector3.up)) : Unit(a);
        drawn = Bead(drawn, p, a, nrm, r * 1.3f, Math.Max(r * 0.95f, dist * 0.0008f), -0.9f);
        lx = Math.Min(lx, p.x - 0.1f); ly = Math.Min(ly, p.y - 0.1f); lz = Math.Min(lz, p.z - 0.1f);
        hx = Math.Max(hx, p.x + 0.1f); hy = Math.Max(hy, p.y + 0.1f); hz = Math.Max(hz, p.z + 0.1f);
        return drawn;
    }

    private void ClearStrands() { strands.Clear(); tails.Clear(); }

    private string StrandStatus()
    {
        string s = strandsBroken ? "sinew strands can't run" : $"sinew strands {strands.Count} and {tails.Count} loose ends (parts come off {partsOffSinceLog}, made {strandsMadeSinceLog}, snapped {strandsSnappedSinceLog} after being pulled out to at most {strandStretchMost:0.0}x, drips off them {strandDripsSinceLog}; shreds of flesh hung {fleshHungSinceLog}, pieces flying off on strings {chunksTetheredSinceLog}, let go of parts put away {strandsOffAwaySinceLog})";
        partsOffSinceLog = strandsMadeSinceLog = strandsSnappedSinceLog = fleshHungSinceLog = chunksTetheredSinceLog = strandDripsSinceLog = strandsOffAwaySinceLog = 0;
        strandStretchMost = 0f;
        return s;
    }
}
