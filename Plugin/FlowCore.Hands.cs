using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (119) Hands torn apart (owner's pick from the gore list, "fingers shot or cut off"). CARL's hands are smooth paddles: the
/// game has no finger bones and no fingers in his skin, so the owner picked "a mangled paddle": shots into the outer part of a
/// hand tear its end off, straight across or slanting off one side, a piece at a time, each cut nearer his wrist (down to about
/// a third of the hand). The game's own blade (Chop, only that hand) cuts it, so the piece that comes off is the game's own
/// loose piece of him (it falls and tumbles as he does), and both faces get torn ends of ours (TornLimb.Rim bones 4: low ragged
/// skin, meat, a row of 3-4 small finger bones broken off in it). Hits near his wrist count for his forearm, as before
/// (LimbPart); a blade through his hand gets clean cut ends (FlowCore.Limbs.Clean.cs).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class HandState { public float Tip, SideA, SideB, Cut = 1f; public int Cuts; public float CutAt = -9f; }
    private sealed class HandGeo { public float Y0, Dir, Len, HalfW, ThinR; public Vector2 Wide; public float At; public bool FromSkin; public Vector2[] Mid; }   // (Mid: the middle of his hand across it, rest x and z, at 8 steps along it)
    private readonly Dictionary<(int, int), HandState> handStates = new();
    private readonly Dictionary<(int, int), HandGeo> handGeos = new();
    private int handHitsSinceLog, handCutsSinceLog, handUncutSinceLog, handLogs, handTipsSinceLog, handSidesSinceLog, handWristSinceLog;

    // where his hand lies in the game's rest space: from his wrist (Y0) along Dir, Len long; its wide way and half width
    private HandGeo MeasureHand(RagdollBody b, HumanoidTissue t, HitZone z)
    {
        if (t == null || z == null || z.Body == null || !HingeOf(z, out Vector3 wrist)) return null;
        int chain = HumanoidTissue.ChainOf(z);
        float y0 = ((Vector3)t.RestPoint(z, wrist)).y, mid = ((Vector3)t.RestPoint(z, z.Body.worldCenterOfMass)).y;
        float dir = mid >= y0 ? 1f : -1f;
        try { var fromSkin = HandFromSkin(b, t, z, y0, dir); if (fromSkin != null) return fromSkin; } catch { }
        float Most(float y, out float bestA, out float least)
        {
            Vector2 ax = HumanoidTissue.AxisXZ(chain, y);
            float most = 0f; bestA = 0f; least = 9f;
            for (int a = 0; a < 16; a++)
            {
                float an = a * 0.3926991f, r = -1f;
                try { r = t.RestRadius47(chain, new Vector3(ax.x + MathF.Cos(an) * 0.05f, y, ax.y + MathF.Sin(an) * 0.05f)); } catch { }
                if (!(r > 0.004f && r < 0.14f)) continue;
                if (r > most) { most = r; bestA = an; }
                least = Math.Min(least, r);
            }
            return most;
        }
        // (guessed: the skin model's radius never ends past his fingertips, so no farther than a hand's length)
        float len = 0f;
        for (float d = 0.02f; d <= 0.19f; d += 0.005f) { if (Most(y0 + dir * d, out _, out _) > 0.006f) len = d; else if (len > 0f) break; }
        if (len < 0.06f) len = Math.Clamp(2f * MathF.Abs(mid - y0), 0.10f, 0.19f);
        float half = Most(y0 + dir * len * 0.5f, out float wa, out float thin);
        if (half < 0.012f) { half = 0.042f; thin = 0.014f; }
        return new HandGeo { Y0 = y0, Dir = dir, Len = len, HalfW = half, ThinR = Math.Min(thin, half), Wide = new Vector2(MathF.Cos(wa), MathF.Sin(wa)) };
    }

    // (120) measured off his skin: the points his hand's own bone holds, carried into the game's rest space. The skin model's radius
    // along his arm never ends past his fingertips (log: every hand "28 cm" long, as long as his forearm), so a hit on most of his hand
    // counted as his wrist, for his forearm, and the forearm tore off at the wrist first (owner: "our previous shooting limbs off
    // feature takes his hand off before it can do it"); and a cut at 56-66 % of 28 cm passed his fingertips ("+0": nothing cut)
    private HandGeo HandFromSkin(RagdollBody b, HumanoidTissue t, HitZone z, float y0, float dir)
    {
        if (bodySkin == null || bodySkinIx == null || b == null || b.Skin == null) return null;
        var hg = GripOf(b);
        var grip = hg?.Grip; var binds = hg?.Binds;
        int hb = BoneAmong(b.Skin, z.Body.transform);
        if (hb < 0 || grip == null || binds == null || hb >= binds.Length || grip.Count != bodySkin.Count) return null;
        var m = new Pose3(z.Body.transform.localToWorldMatrix * binds[hb]);
        var seen = new HashSet<int>();
        var pts = new List<Vector3>();
        for (int i = 0; i < bodySkin.Count && i < bodySkinIx.Count; i++)
        {
            if (grip[i].Of(hb) < 0.5f || !seen.Add(bodySkinIx[i])) continue;
            Vector3 rp = t.RestPoint(z, m.Point(bodySkin[i]));
            if (IsFiniteV(rp)) pts.Add(rp);
        }
        if (pts.Count < 12) return null;
        var ds = new List<float>(pts.Count);
        foreach (var p in pts) ds.Add((p.y - y0) * dir);
        ds.Sort();
        float len = ds[Math.Min(ds.Count - 1, (int)(ds.Count * 0.97f))];      // (its tip, a stray point or two aside)
        if (len < 0.05f || len > 0.32f) return null;
        int chain = HumanoidTissue.ChainOf(z);
        // its middle across it at 8 steps along it
        var mids = new Vector2[8];
        for (int k = 0; k < 8; k++)
        {
            float lo = len * k / 8f, hi = len * (k + 1) / 8f;
            Vector2 sum = default; int n = 0;
            for (float grow = 0f; n < 3 && grow < 0.05f; grow += 0.01f)
            {
                sum = default; n = 0;
                foreach (var p in pts) { float d = (p.y - y0) * dir; if (d >= lo - grow && d <= hi + grow) { sum += new Vector2(p.x, p.z); n++; } }
            }
            mids[k] = n >= 3 ? sum * (1f / n) : HumanoidTissue.AxisXZ(chain, y0 + dir * (lo + hi) * 0.5f);
        }
        // its wide way: the longest way across it over its middle (30-70 % along), round the middle there
        double cxx = 0, cxz = 0, czz = 0; int nm = 0;
        var c = mids[3] * 0.5f + mids[4] * 0.5f;
        foreach (var p in pts)
        {
            float d = (p.y - y0) * dir;
            if (d < len * 0.3f || d > len * 0.7f) continue;
            double x = p.x - c.x, zz = p.z - c.y;
            cxx += x * x; cxz += x * zz; czz += zz * zz; nm++;
        }
        if (nm < 6) return null;
        float ang = 0.5f * MathF.Atan2((float)(2.0 * cxz), (float)(cxx - czz));
        var wide = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
        float half = 0f, thin = 0f;
        foreach (var p in pts)
        {
            float d = (p.y - y0) * dir;
            if (d < len * 0.3f || d > len * 0.7f) continue;
            Vector2 q = new Vector2(p.x, p.z) - c;
            half = Math.Max(half, MathF.Abs(q.x * wide.x + q.y * wide.y));
            thin = Math.Max(thin, MathF.Abs(-q.x * wide.y + q.y * wide.x));
        }
        if (half < 0.012f || thin < 0.004f) return null;
        return new HandGeo { Y0 = y0, Dir = dir, Len = len, HalfW = half, ThinR = Math.Min(thin, half), Wide = wide, FromSkin = true, Mid = mids };
    }
    private static Vector2 HandMid(HandGeo g, int chain, float f, float y)
        => g.Mid != null ? g.Mid[Math.Clamp((int)(f * 8f), 0, 7)] : HumanoidTissue.AxisXZ(chain, y);

    // a wound on his hand: the outer part's (true: counted here), or his wrist's (false: for his forearm)
    private readonly Dictionary<(int, int, int), (HitZone Z, float Add, Vector3 Way, Vector3 At)> handHits = new();
    private bool HandTakes(RagdollBody b, int id, (Vector3 P, Vector3 N, float Cc, bool Head, bool Exit, bool Trunk, Vector3 In, HitZone Zone, Vector3 RestP) w, bool pellets, bool blast, float now)
    {
        var z = w.Zone;
        if (z == null || z.Region != BodyRegion.Hand) return false;
        var key = (id, z.Index);
        handStates.TryGetValue(key, out var st0);
        // (measured once; a guess again after a while, unless a piece is off already: its length is what the cuts are counted in)
        if (!handGeos.TryGetValue(key, out var g) || (!g.FromSkin && now - g.At > 20f && (st0 == null || st0.Cuts == 0)))
        {
            if (handGeos.Count > 200) handGeos.Clear();
            g = MeasureHand(b, HumanoidTissue.Of(b), z);
            if (g == null) return false;
            g.At = now;
            handGeos[key] = g;
        }
        if (!handStates.TryGetValue(key, out var st)) { if (handStates.Count > 300) handStates.Clear(); handStates[key] = st = new HandState(); }
        float f = (w.RestP.y - g.Y0) * g.Dir / g.Len;
        if (f < 0.12f || st.Cut <= 0.40f) { handWristSinceLog++; return false; }      // (his wrist, or little of his hand left: his forearm's)
        if (f > st.Cut + 0.03f) return true;                  // (the piece that came off already)
        Vector2 ax = HandMid(g, HumanoidTissue.ChainOf(z), f, w.RestP.y);
        float side = ((w.RestP.x - ax.x) * g.Wide.x + (w.RestP.z - ax.y) * g.Wide.y) / g.HalfW;
        // (a hand is small: a pistol round takes two, a rifle's one; pellets and blasts at once)
        float add = (pellets ? w.Cc / 45f : blast ? w.Cc / 60f : Math.Min(0.38f + w.Cc / 35f, 1.15f)) * LimbsK;
        int piece = side < -0.38f ? 1 : side > 0.38f ? 2 : 0;
        var k3 = (id, z.Index, piece);
        handHits.TryGetValue(k3, out var h);
        handHits[k3] = (z, h.Add + add, h.Way + w.In * w.Cc, h.At + w.P * w.Cc);
        handHitsSinceLog++;
        return true;
    }

    // after a look's wounds: what tears off
    private void HandsHit(RagdollBody b, int id, bool pellets, bool blast, float now)
    {
        if (handHits.Count == 0) return;
        foreach (var kv in handHits)
        {
            var (_, zi, piece) = kv.Key;
            var h = kv.Value;
            if (!handStates.TryGetValue((id, zi), out var st)) continue;
            // (a blast's hits all over his hand: one piece, the biggest)
            if (piece == 0) st.Tip += h.Add; else if (piece == 1) st.SideA += h.Add; else st.SideB += h.Add;
            float most = Math.Max(st.Tip, Math.Max(st.SideA, st.SideB));
            string does = "it holds";
            int chain = HumanoidTissue.ChainOf(h.Z);
            if (most >= 1f && (LimbBusy(id, chain, now) || now - st.CutAt < 0.9f)) { does = "it holds (a cut there just now)"; }
            else if (most >= 1f)
            {
                int which = st.Tip >= most ? 0 : st.SideA >= most ? 1 : 2;
                float cf = st.Cuts == 0 ? 0.56f + 0.10f * Rand() : Math.Max(0.36f, st.Cut - 0.09f - 0.06f * Rand());
                if (which == 0) st.Tip = 0f; else if (which == 1) st.SideA = 0f; else st.SideB = 0f;
                // (what is left goes on adding up, a little)
                st.Tip *= 0.5f; st.SideA *= 0.5f; st.SideB *= 0.5f;
                st.CutAt = now;
                limbCutAt[(id, chain)] = now;
                var way = h.Way.sqrMagnitude > 1e-6f ? Unit(h.Way) : RandomDir();
                limbJobs.Add(new LimbJob { B = b, Zone = h.Z, Id = id, Way = way, Hard = pellets || blast ? 1.2f : 0.9f, Burst = pellets || blast, Why = pellets ? "a shotgun" : blast ? "an explosion" : "bullets", Hand = true, HandCut = cf, HandSide = which == 0 ? 0 : which == 1 ? -1 : 1 });
                does = which == 0 ? $"ITS END TORN OFF ({cf * 100f:0}% of it stays)" : $"A PIECE TORN OFF ITS {(which == 1 ? "ONE" : "OTHER")} SIDE (aslant, {cf * 100f:0}% of it stays)";
            }
            if (Settings.DebugLog.Value && handLogs < 60) { handLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {h.Z.name} hit ({(piece == 0 ? "its end" : "a side of it")}{(pellets ? ", pellets" : blast ? ", a blast" : "")}): tip {st.Tip * 100f:0}%, sides {st.SideA * 100f:0}% / {st.SideB * 100f:0}% of tearing off -> {does}"); }
        }
        handHits.Clear();
    }

    private void CutHand(LimbJob j, float now)
    {
        var b = j.B;
        var z = j.Zone;
        if (b == null || b.WasCollected || z == null || z.WasCollected || z.Body == null) return;
        var t = HumanoidTissue.Of(b);
        if (t == null || !handStates.TryGetValue((j.Id, z.Index), out var st)) return;
        var g = handGeos.TryGetValue((j.Id, z.Index), out var g0) ? g0 : MeasureHand(b, t, z);
        if (g == null) { handUncutSinceLog++; return; }
        int chain = HumanoidTissue.ChainOf(z);
        // the plane in rest space: across his hand at HandCut of its length, or slanting off one side
        float y = g.Y0 + g.Dir * g.Len * j.HandCut;
        Vector2 ax = HandMid(g, chain, j.HandCut, y);
        Vector3 wide = new Vector3(g.Wide.x, 0f, g.Wide.y), along = new Vector3(0f, g.Dir, 0f);
        Vector3 pr = new Vector3(ax.x, y, ax.y), nr;
        if (j.HandSide == 0) nr = Unit(along + wide * ((Rand() - 0.5f) * 0.35f));
        else { pr += wide * (j.HandSide * g.HalfW * 0.10f); nr = Unit(along * 0.85f + wide * (j.HandSide * (0.75f + 0.35f * Rand()))); }
        Vector3 c = HumanoidTissue.FromRest60(z, pr), c2 = HumanoidTissue.FromRest60(z, pr + nr * 0.05f), com = z.Body.worldCenterOfMass;
        var dn = c2 - c;
        if (!IsFiniteV(c) || !IsFiniteV(dn) || dn.magnitude < 0.035f || dn.magnitude > 0.07f || (c - com).magnitude > 0.30f)
        {
            handUncutSinceLog++;
            if (Settings.DebugLog.Value && handLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {j.Id}'s {z.name} can't be torn there: no place found ({dn.magnitude * 100f:0.0} cm for 5, {(c - com).magnitude * 100f:0} cm from its middle)");
            return;
        }
        var n = Unit(dn);
        var seg = z.SegmentBodyAt(c);
        if (seg == null) seg = z.Body;
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        var move = j.Way - n * Dot(j.Way, n);
        if (move.sqrMagnitude < 0.02f) move = Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right);
        var frame = seg.transform;
        var side = Unit(Cross(n, Unit(move)));
        var tear = new LimbTear
        {
            B = b, Zone = z, Id = j.Id, Seg = seg, P = frame.InverseTransformPoint(c), N = Unit(frame.InverseTransformDirection(n)), Side = Unit(frame.InverseTransformDirection(side)), Way = j.Way,
            Hard = j.Hard, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + 1.5f, Alive = alive
        };
        string words = "";
        float half = Math.Clamp(1.7f * g.HalfW + 0.012f, 0.045f, 0.11f);
        var inWay = BladeWayIn(b, z, c, n, move, out string from);
        int made = Chop(b, seg, c, n, inWay, half, true, false, ref words, g.HalfW * 1.6f + 0.012f, st.Cuts > 0);
        if (Settings.DebugLog.Value && handLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {j.Id}'s {z.name} TORN by {j.Why}: {(j.HandSide == 0 ? "its end" : "aslant off a side")}, {j.HandCut * 100f:0}% of its {g.Len * 100f:0} cm left on (it is {g.HalfW * 200f:0.0} cm wide, {g.ThinR * 200f:0.0} thick, {(g.FromSkin ? "measured off his skin" : "a guess")}); cut by the game: {words} (coming in {from})");
        if (made <= 0) { handUncutSinceLog++; return; }
        st.Cut = j.HandCut;
        st.Cuts++;
        handCutsSinceLog++;
        if (j.HandSide == 0) handTipsSinceLog++; else handSidesSinceLog++;
        limbTears.Add(tear);
        WatchStretch(b, j.Id, z.name, c, now);
        DropOpens(j.Id, z.Index);
        WatchLoose(b, j.Id, now);
        // blood and small bits (meat, now and then a bone), mostly the way the shot went
        HeadBlood(c, Unit(j.Way + n * 0.3f), j.Burst ? 0.45f : 0.3f, j.Burst ? 18 : 10, now);
        GoreSound(ShotNow(b, now) ? GoreMix.Kind.Hit : GoreMix.Kind.Squish, c, j.Burst ? 0.8f : 0.6f, 1.25f);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
        {
            int bits = (int)((j.Burst ? 5f : 2f) * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)));
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            for (int i = 0; i < bits; i++)
            {
                var v = Unit(j.Way * 0.7f + RandomDir()) * ((0.4f + 1.2f * Rand()) * far);
                v.y += 0.4f * Rand() * far;
                Throw(c + RandomDir() * 0.01f, v, 0.004f + 0.005f * Rand(), i % 3 == 2 ? (byte)2 : (byte)0, b.Pointer, j.Id, now);
            }
        }
        NoteBleeding(c);
    }

    private string HandStatus()
    {
        string s = $"hands torn: pieces off {handCutsSinceLog} (ends {handTipsSinceLog}, aslant off a side {handSidesSinceLog}; hits on the outer part of hands {handHitsSinceLog}, by the wrist (his forearm's) {handWristSinceLog}, not cut by the game {handUncutSinceLog})";
        handCutsSinceLog = handTipsSinceLog = handSidesSinceLog = handHitsSinceLog = handUncutSinceLog = handWristSinceLog = 0;
        return s;
    }
}
