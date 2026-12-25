using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// A head cut in two cuts the brain in two (0.6.4; owner: CARL Strength's halves came out, not these). Each
/// half is the brain's own mesh closed with a flat cut face (OrganShapes.Halve). It sits in its piece of the
/// head with the face showing in the cut, goes about with that piece, and slides out when the cut is tipped
/// over, when it is pulled out by hand, shot or blown.
/// </summary>
internal sealed partial class FlowCore
{
    private int halfLogs;

    // True = taken care of (CARL Strength leaves it alone). p, n: the cut's plane in the world.
    internal static bool HeadCut(RagdollBody b, HitZone head, Vector3 p, Vector3 n, string why)
    {
        if (!OrgansOn || b == null || b.WasCollected || head == null || self.organMeshes[0] == null || b.Pointer == self.OwnBody() || n.sqrMagnitude < 1e-6f) return false;
        return self.CutBrain(b, head, p, Unit(n), why, Time.time);
    }

    private bool CutBrain(RagdollBody b, HitZone head, Vector3 p, Vector3 n, string why, float now)
    {
        int id = b.Id;
        var s = InsidesOf(id, out _);
        if (s.Has(OrganKind.Brain)) return true;
        if (StrengthLink.HasBrain(id)) { s.Taken |= 1; return true; }
        BrainPose(b, head, out Vector3 at, out Vector3 ax, out Vector3 ay, out Vector3 az);
        float wear = s.Wear[0];
        int slot = SlotFor(OrganKind.Brain, wear >= ShreddedAt ? 2 : wear >= TornAt ? 1 : 0);
        var shape = organShapes[slot];
        var mid = shape.Middle - organShapes[0].Middle;
        at = at + ax * mid.x + ay * mid.y + az * mid.z;
        // the cut in the brain's own space, and how far across it that is
        var m = new Vector3(Dot(n, ax), Dot(n, ay), Dot(n, az));
        float d = Dot(p - at, n), lo = float.MaxValue, hi = float.MinValue;
        foreach (var q in shape.V) { float e = Dot(q, m); lo = Math.Min(lo, e); hi = Math.Max(hi, e); }
        float share = (d - lo) / Math.Max(hi - lo, 1e-4f);
        bool log = Settings.DebugLog.Value && halfLogs++ < 60;
        if (share <= 0.05f || share >= 0.95f)
        {
            if (log) Plugin.L.LogInfo($"Sanguine: body {id}: {why}: the cut missed the brain ({share * 100f:0}% across it)");
            return true;
        }
        s.Taken |= 1;
        StrengthLink.TakeBrain(id);
        TellGame(b, OrganKind.Brain, n);
        gutCutsSinceLog++;
        // what the cut throws out
        for (int i = 0; i < 22 && FlyBudget(); i++)
        {
            var side = RandomDir();
            side = Unit(side - n * Dot(side, n));
            Droplets.Launch(at - n * Dot(at - p, n) + side * (0.03f + 0.05f * Rand()), side * (0.4f + 1.3f * Rand()) + Vector3.up * 0.4f + RandomDir() * 0.3f, 0.002f + 0.003f * Rand(), BloodDroplets.Kind.Spurt, 0.15f + 0.4f * Rand());
        }
        int bits = Settings.Gore(Settings.FleshChunks) > 0f ? 2 + rng.Next(3) : 0;
        for (int i = 0; i < bits; i++) Throw(at - n * Dot(at - p, n) + RandomDir() * 0.04f, RandomDir() * 0.6f + Vector3.up * 0.4f, 0.006f + 0.006f * Rand(), 1, b.Pointer, id, now);
        GoreSound(GoreMix.Kind.Squish, at, 0.85f, 0.8f);
        if (wear >= 1f)
        {
            if (log) Plugin.L.LogInfo($"Sanguine: body {id}: {why}: the brain was shot to pieces already");
            return true;
        }
        var one = OrganShapes.Halve(shape, m, d);
        var two = OrganShapes.Halve(shape, m * -1f, -d);
        Gut a = one != null ? SitIn(b, head, one, slot, at, ax, ay, az, shape.Middle, p, n, now) : null;
        Gut c = two != null ? SitIn(b, head, two, slot, at, ax, ay, az, shape.Middle, p, n * -1f, now) : null;
        if (a != null) a.Twin = c;
        if (c != null) c.Twin = a;
        gutsOutSinceLog += (a != null ? 1 : 0) + (c != null ? 1 : 0);
        if (log) Plugin.L.LogInfo($"Sanguine: body {id}: {why}: the brain is cut in two, {share * 100f:0}% across it ({(a != null ? "one" : "no")} half in {NameOf(a)}, {(c != null ? "one" : "no")} in {NameOf(c)}; the head is in {HeadPieces(head)} pieces)");
        return true;
    }

    private static string NameOf(Gut g) { try { return g?.Part != null ? $"'{g.Part.name}'" : "nothing"; } catch { return "?"; } }

    // half a brain in its piece of the head; o: out of the cut
    private Gut SitIn(RagdollBody b, HitZone head, OrganShape half, int slot, Vector3 at, Vector3 ax, Vector3 ay, Vector3 az, Vector3 was, Vector3 p, Vector3 o, float now)
    {
        var off = half.Middle - was;
        // a piece already cut off has moved on since: where the cut is on it now
        var piece = PieceFor(head, p, o, at + ax * off.x + ay * off.y + az * off.z);
        if (piece != null && head.Body != null && piece.Pointer != head.Body.Pointer && PieceShift(b, head.Body, piece, out var m))
        {
            at = m.MultiplyPoint3x4(at); p = m.MultiplyPoint3x4(p);
            ax = Unit(m.MultiplyVector(ax)); ay = Unit(m.MultiplyVector(ay)); az = Unit(m.MultiplyVector(az)); o = Unit(m.MultiplyVector(o));
        }
        var mid = at + ax * off.x + ay * off.y + az * off.z + o * 0.008f;        // (the face stands a little out of the game's own)
        var g = new Gut
        {
            Kind = OrganKind.Brain, Slot = slot, Own = half, Body = b.Pointer, Id = b.Id, Head = head, Radius = half.Radius, Hole = 0.14f, DrawHole = 0.14f, Push = 0.13f,
            Born = now, PushAt = now, Seed = 20f * Rand(), Coat = 0.6f + 0.25f * Rand(), Bleed = organBlood[0] * 0.5f, InWound = true, Parked = true, Sit = true, Dirty = true,
            SitMost = 0.25f + 2.2f * Rand(), LookAt = now + 6f
        };
        g.P = mid - o * Dot(mid - p, o);
        g.N = o;
        g.T = Unit(MathF.Abs(o.y) < 0.9f ? Cross(o, Vector3.up) : Cross(o, Vector3.right));
        var body = new SoftBody(half.Points, half.PointR) { Skin = half.Skin };
        Tune(body, OrganKind.Brain);
        // a small piece is firmer: as soft as the whole brain it flapped about
        float big = Math.Clamp((half.Radius - 0.035f) / 0.05f, 0f, 1f);
        body.Give *= 0.35f + 0.65f * big;
        body.Most *= 0.5f + 0.5f * big;
        body.Reach *= 0.4f + 0.6f * big;
        body.Place(mid, ax, ay, az, Vector3.zero);
        body.RingP = g.P; body.RingN = o; body.RingR = g.Hole;
        g.B = body;
        g.Pieces = HeadPieces(head);
        Hang(g, piece != null ? piece.transform : head.transform);
        g.OwnMesh = OrganMesh(half);
        ShowGut(g, g.OwnMesh);
        return g;
    }

    private static void Hang(Gut g, Transform part)
    {
        g.Part = part;
        g.LocP = part.InverseTransformPoint(g.P);
        g.LocN = (Vector3)part.InverseTransformPoint(g.P + g.N * 0.1f) - g.LocP;
        g.LocT = (Vector3)part.InverseTransformPoint(g.P + g.T * 0.1f) - g.LocP;
    }

    // the pieces the game has cut (or broken) the head into, itself counted
    private static int HeadPieces(HitZone head)
    {
        int n = 1;
        try { for (var q = head.Piece; q != null && n < 12; q = q.Next) n++; } catch { }
        return n;
    }
    // the one that lies behind this half's cut face
    private static Transform PieceOf(Gut g) => PieceFor(g.Head, g.P, g.N, g.B.C)?.transform;
    private static Rigidbody PieceFor(HitZone head, Vector3 p, Vector3 n, Vector3 mid)
    {
        Rigidbody best = null;
        float least = float.MaxValue;
        void Look(Rigidbody rb)
        {
            if (rb == null) return;
            Vector3 c = rb.worldCenterOfMass;
            float s = Dot(c - p, n) + 0.4f * (c - mid).magnitude;
            if (!IsFiniteV(c) || (c - mid).sqrMagnitude > 0.09f || s >= least) return;
            least = s;
            best = rb;
        }
        try
        {
            Look(head.Body);
            int k = 0;
            for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body);
        }
        catch { }
        return best;
    }

    private void SitHalf(Gut g, float dt, float now)
    {
        // the cut may part the head some frames later: each half then goes with its own piece
        if (g.Head != null && !g.Head.WasCollected && (now - g.Born < 8f || (organFrame & 15) == 0))
        {
            int pieces = HeadPieces(g.Head);
            if (pieces != g.Pieces)
            {
                g.Pieces = pieces;
                var part = PieceOf(g);
                if (part != null && (g.Part == null || part.Pointer != g.Part.Pointer))
                {
                    Hang(g, part);
                    if (Settings.DebugLog.Value && halfLogs++ < 30) Plugin.L.LogInfo($"Sanguine: body {g.Id}'s head is in {pieces} pieces now: half the brain goes with '{part.name}'");
                }
            }
        }
        var o = g.Twin;
        bool apart = o == null || o.Go == null || !o.InWound || (o.P - g.P).sqrMagnitude > 0.06f * 0.06f || Dot(o.N, g.N) > -0.85f;
        g.SitFor = apart && g.N.y < 0.2f ? g.SitFor + dt * (g.N.y < -0.5f ? 2f : 1f) : Math.Max(0f, g.SitFor - dt);
        if (g.SitFor > g.SitMost) Unsit(g, now);
    }

    private static void Unsit(Gut g, float now)
    {
        if (!g.Sit) return;
        g.Sit = g.Parked = false;
        g.PushAt = now;
        g.LookAt = now + 6f;
        g.StuckFor = 0f;
    }
}