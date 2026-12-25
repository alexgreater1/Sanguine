using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

// (125) Shooting what stands of a broken head. Owner: "the top parts of it have no collision with bullets, you cant shoot them or deform
// them unless you shoot lower where his base model is". The game's head ends at its flat cut, and its bullets (LabPlayer.FireThrough)
// cast against every layer but 2 and 9, skipping triggers; our torn rim above the cut has only a ball on layer 2 (to lie on floors).
// So the player's shots are followed here: FireRound (a round: from, way) and FireShell (each pellet: LastShellOrigin, LastPelletDirs,
// LastPelletEnds). Each line is tested against every torn head rim's own mesh (in its bone's space, its box first). Where it meets the
// rim more than 1 cm above the cut, with nothing in front of it on the game's own bullet layers (there the game took the hit), the hit
// is ours: blood out of it both ways, a bit of skull, scalp, meat or brain knocked off, a spot of blood on the rim, the thud of a bullet
// in meat; and it adds to how near what stands is to breaking farther (HeadState.Hurt: a rim is broken skull, so a pistol round ~0.35,
// an AK's ~1, a pellet ~0.24, x HeadBreaking). Past 1 it is broken off farther on that side (BreakHead -> Retear), as a shot lower down
// already did; broken twice, the rest goes down to his jaw.
internal sealed partial class FlowCore
{
    private struct ShotLine { public Vector3 From, Dir; public float Far; public bool Pellet; }
    private static readonly List<ShotLine> shotLines = new();
    internal static int ShotHooks;
    private int rimShotsSeen, rimHitsSinceLog, rimBitsSinceLog, rimBrokeSinceLog, rimBlockedSinceLog, rimShotLogs;

    internal static void NoteShot(UnityEngine.Vector3 from, UnityEngine.Vector3 dir, float far, bool pellet)
    {
        PlayerShotAt = Time.time;
        if (shotLines.Count >= 64) return;
        Vector3 o = from, d = dir;
        float m = d.magnitude;
        if (m < 1e-4f || !IsFiniteV(o) || !IsFiniteV(d)) return;
        shotLines.Add(new ShotLine { From = o, Dir = d * (1f / m), Far = Math.Clamp(far, 0.1f, 300f), Pellet = pellet });
        if (HazardsLive && hazShots.Count < 64) hazShots.Add(shotLines[^1]);   // (133) the gas station's hazards follow them too (FlowCore.Hazards.cs)
        if (EggLive && eggShots.Count < 40) eggShots.Add(shotLines[^1]);        // (184) the easter eggs
        if (SnowLive && snShots.Count < 64) snShots.Add(shotLines[^1]);         // (178) the ski town: icicles, presents, ice
        if (SiteLive && siteShots.Count < 64) siteShots.Add(shotLines[^1]);     // (148) and the building site's: slings, boards (FlowCore.Site.cs)
    }

    private void ShootRims(float now)
    {
        if (shotLines.Count == 0) return;
        try
        {
            if (rims.Count == 0 || headsBroken) return;
            rimShotsSeen += shotLines.Count;
            float e = GunPerShot();
            IntPtr own = OwnBody();
            // per rim: how much it took this frame, where most of it
            Dictionary<TornRim, (float Add, Vector3 At, Vector3 Way, int Hits, bool Pellet, float High)> took = null;
            foreach (var s in shotLines)
            {
                TornRim best = null;
                float bestT = s.Far;
                Vector3 bestP = default, bestB = default;
                foreach (var r in rims)
                {
                    if (r.Zone != null || r.Wound || r.JawPiece || r.NeckEnd || r.Part == null || r.Bone == null || r.Go == null || r.Of == null || r.Of.WasCollected || r.Body == own) continue;
                    if (!r.Go.activeInHierarchy) continue;
                    // the line in the bone's space (it may be scaled)
                    Vector3 o = r.Bone.InverseTransformPoint(s.From), end = r.Bone.InverseTransformPoint(s.From + s.Dir * bestT);
                    Vector3 d = end - o;
                    float len = d.magnitude;
                    if (len < 1e-5f) continue;
                    d *= 1f / len;
                    if (!RimBox(r, o, d, len)) continue;
                    if (!RayMesh(r.Part, o, d, len, out float tb)) continue;
                    Vector3 hb = o + d * tb;
                    Vector3 wp = r.Bone.TransformPoint(hb);
                    float tw = Dot(wp - s.From, s.Dir);
                    if (tw <= 0f || tw >= bestT) continue;
                    best = r; bestT = tw; bestP = wp; bestB = hb;
                }
                if (best == null) continue;
                // above the game's own head only (lower down the game takes it, and HeadShot books it)
                float high = Dot(bestB - best.At, best.Out);
                if (high < 0.010f) continue;
                // nothing of the game's in front of it (its head, a wall): the round stopped there or the game hit him there itself
                if (Physics.Raycast(s.From, s.Dir, out RaycastHit hit, Math.Max(0f, bestT - 0.004f), unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore) && !IsPlayersOwn(hit.collider))
                {
                    rimBlockedSinceLog++;
                    continue;
                }
                float add = s.Pellet ? (e > 0f ? Math.Clamp(0.06f + e / 1600f, 0.10f, 0.40f) : 0.24f)
                                     : (e > 0f ? Math.Clamp(0.12f + e / 2200f, 0.15f, 1.0f) : 0.35f);
                took ??= new();
                took.TryGetValue(best, out var t);
                took[best] = (t.Add + add, t.Hits == 0 ? bestP : t.At, t.Way + s.Dir, t.Hits + 1, s.Pellet, Math.Max(t.High, high));
                rimHitsSinceLog++;
                RimHitLooks(best, bestP, bestB, s.Dir, s.Pellet, high, now);
            }
            if (took == null) return;
            foreach (var kv in took) RimTakes(kv.Key, kv.Value.Add, kv.Value.At, Unit(kv.Value.Way), kv.Value.Hits, kv.Value.Pellet, kv.Value.High, now);
        }
        catch (Exception x) { if (headErrors++ < 4) Plugin.L.LogWarning($"Sanguine: a shot at a torn head couldn't be followed: {x.Message}"); }
        finally { shotLines.Clear(); }
    }

    // (139) Owner: "shooting the head gore still doesnt leave any bullet holes and it seems to have no collision" (log: the pump shotgun's
    // pellets were never followed: FireShell's pellet lines aren't there when it returns). Now each torn head rim also has a collider of
    // its own mesh, on layer 1 (TransparentFX: the game's rounds hit it, our blood and scans skip it, as the game's blood mask does), kept
    // on its bone every frame, not touching him or the player. The game's round stops on it and asks for a bullet mark there
    // (LabEffects.BulletMark): that one is ours (NoteRimMark: no decal of the game's), and does what a followed line did.
    private sealed class RimCol { public GameObject Go; public MeshCollider Col; public Mesh Mesh; public TornHead.Part Of; public int N; }
    private readonly Dictionary<TornRim, RimCol> rimCols = new();
    private static readonly Dictionary<IntPtr, TornRim> rimOfCol = new();
    private static readonly List<(TornRim R, Vector3 P, Vector3 N)> rimMarks = new();
    private int rimColsMadeSL, rimMarkHitsSL, rimColErrors;
    private bool rimColsBroken;

    internal static bool NoteRimMark(RaycastHit hit)
    {
        if (rimOfCol.Count == 0) return false;
        var c = hit.collider;
        if (c == null || !rimOfCol.TryGetValue(c.Pointer, out var r)) return false;
        if (rimMarks.Count < 64) rimMarks.Add((r, (Vector3)hit.point, (Vector3)hit.normal));
        return true;
    }

    private bool RimShootable(TornRim r, IntPtr own) =>
        r.Zone == null && !r.Wound && !r.JawPiece && !r.NeckEnd && r.Part != null && r.Bone != null && r.Go != null && r.Of != null && !r.Of.WasCollected && r.Body != own && r.Go.activeInHierarchy;

    private void UpdateRimCols()
    {
        if (rimColsBroken) return;
        try
        {
            IntPtr own = OwnBody();
            // gone or no longer one to shoot: away
            List<TornRim> drop = null;
            foreach (var kv in rimCols)
                if (!rims.Contains(kv.Key) || !RimShootable(kv.Key, own) || kv.Key.Bone == null || kv.Key.Bone.WasCollected) (drop ??= new()).Add(kv.Key);
            if (drop != null) foreach (var r in drop) DropRimCol(r);
            foreach (var r in rims)
            {
                if (!RimShootable(r, own)) continue;
                var m = r.Part;
                if (m.T.Count < 3 || m.P.Count < 3) continue;
                if (!rimCols.TryGetValue(r, out var rc))
                {
                    var go = new GameObject("Sanguine torn head (shot)") { layer = 1 };
                    rc = new RimCol { Go = go, Col = new MeshCollider(go.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshCollider>()).Pointer) };
                    // (155: it stops rounds and touches nothing. Only the parts he had when it was made were told to pass it: bones broken later
                    // were pushed about by it, a playtester: "carl seems to move around on his own / lag behind when you grab him")
                    rc.Col.excludeLayers = ~0;
                    rimCols[r] = rc;
                    rimOfCol[rc.Col.Pointer] = r;
                    // not him, not the player: only rounds
                    var b = r.Of;
                    var parts = b.Parts;
                    for (int i = 0; parts != null && i < parts.Count; i++)
                    {
                        var z = parts[i];
                        if (z == null) continue;
                        if (z.Shape != null) Physics.IgnoreCollision(rc.Col, z.Shape, true);
                        int w = 0;
                        for (var q = z.Piece; q != null && w < 12; q = q.Next, w++) if (q.Shape != null) Physics.IgnoreCollision(rc.Col, q.Shape, true);
                    }
                    if (r.Ball != null) Physics.IgnoreCollision(rc.Col, r.Ball, true);
                    try { var ownCols = player != null && !player.WasCollected ? player.ownCols : null; for (int i = 0; ownCols != null && i < ownCols.Count; i++) if (ownCols[i] != null) Physics.IgnoreCollision(rc.Col, ownCols[i], true); } catch { }
                    rimColsMadeSL++;
                }
                if (rc.Of != m || rc.N != m.P.Count)
                {
                    rc.Of = m; rc.N = m.P.Count;
                    var mesh = rc.Mesh ?? (rc.Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave });
                    mesh.Clear();
                    if (m.P.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = m.P.ToArray().Il();
                    mesh.triangles = m.T.ToArray();
                    rc.Col.sharedMesh = null;
                    rc.Col.sharedMesh = mesh;
                }
                var bt = r.Bone;
                rc.Go.transform.SetPositionAndRotation(bt.position, bt.rotation);
                rc.Go.transform.localScale = bt.lossyScale;
            }
        }
        catch (Exception e) { if (rimColErrors++ >= 2) rimColsBroken = true; Plugin.L.LogWarning($"Sanguine: colliders for torn heads{(rimColsBroken ? " turned off" : "")}: {e.Message}"); }
    }

    private void DropRimCol(TornRim r)
    {
        if (!rimCols.TryGetValue(r, out var rc)) return;
        rimCols.Remove(r);
        try { if (rc.Col != null) rimOfCol.Remove(rc.Col.Pointer); if (rc.Go != null && !rc.Go.WasCollected) Object.Destroy(rc.Go); if (rc.Mesh != null && !rc.Mesh.WasCollected) Object.Destroy(rc.Mesh); } catch { }
    }

    // the game's rounds that hit those colliders: as a followed line that met the rim
    private void ShootRimMarks(float now)
    {
        if (rimMarks.Count == 0) return;
        try
        {
            if (headsBroken) return;
            bool pellet = false;
            try { var w = GunInHand(); pellet = w != null && w.Pellets > 1; } catch { }
            float e = GunPerShot();
            Vector3 eye = default;
            bool haveEye = false;
            try { if (viewCam != null) { eye = (Vector3)viewCam.transform.position; haveEye = true; } } catch { }
            Dictionary<TornRim, (float Add, Vector3 At, Vector3 Way, int Hits, float High)> took = null;
            foreach (var (r, p, n) in rimMarks)
            {
                if (!rims.Contains(r) || r.Bone == null || r.Of == null || r.Of.WasCollected) continue;
                Vector3 hb = (Vector3)r.Bone.InverseTransformPoint(p);
                float high = Math.Max(0.011f, Dot(hb - r.At, r.Out));
                Vector3 way = haveEye && (p - eye).sqrMagnitude > 1e-4f ? Unit(p - eye) : n * -1f;
                float add = pellet ? (e > 0f ? Math.Clamp(0.06f + e / 1600f, 0.10f, 0.40f) : 0.24f)
                                   : (e > 0f ? Math.Clamp(0.12f + e / 2200f, 0.15f, 1.0f) : 0.35f);
                took ??= new();
                took.TryGetValue(r, out var t);
                took[r] = (t.Add + add, t.Hits == 0 ? p : t.At, t.Way + way, t.Hits + 1, Math.Max(t.High, high));
                rimHitsSinceLog++; rimMarkHitsSL++;
                RimHitLooks(r, p, hb, way, pellet, high, now);
            }
            if (took != null) foreach (var kv in took) RimTakes(kv.Key, kv.Value.Add, kv.Value.At, Unit(kv.Value.Way), kv.Value.Hits, pellet, kv.Value.High, now);
        }
        catch (Exception x) { if (headErrors++ < 4) Plugin.L.LogWarning($"Sanguine: a round into a torn head: {x.Message}"); }
        finally { rimMarks.Clear(); }
    }
    private bool IsPlayersOwn(Collider c)
    {
        if (c == null) return false;
        try
        {
            var l = player != null && !player.WasCollected ? player.ownCols : null;
            for (int i = 0; l != null && i < l.Count; i++) if (l[i] != null && l[i].Pointer == c.Pointer) return true;
        }
        catch { }
        return false;
    }

    // what is seen at once: blood both ways, a bit knocked off, blood on the rim, a thud
    private void RimHitLooks(TornRim r, Vector3 wp, Vector3 bone, Vector3 way, bool pellet, float high, float now)
    {
        Vector3 up = Vector3.up;
        HeadBlood(wp + way * 0.005f, Unit(way + up * 0.25f), 0.40f, pellet ? 2 : 6, now);
        HeadBlood(wp - way * 0.005f, Unit(way * -1f + up * 0.35f), 0.50f, pellet ? 1 : 3, now);
        AddSpot(r, bone, 0.008f + 0.010f * Rand() + (pellet ? 0f : 0.006f));
        if (r.Bone != null) AddShotHole(r.Id, r.Bone, wp, pellet ? 0.0048f + 0.0018f * Rand() : 0.0078f + 0.0028f * Rand(), now);      // (130: shot right through it there)
        r.Soak = Math.Min(1f, r.Soak + (pellet ? 0.015f : 0.04f));
        float k = Settings.Gore(Settings.FleshChunks), far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        if (k > 0f && Rand() < (pellet ? 0.30f : 0.75f) * Math.Min(1.5f, k))
        {
            float f = Rand();
            byte kind = high > 0.022f && f < 0.50f ? (byte)2 : f < 0.80f ? (byte)0 : (byte)1;      // skull high up, else meat, some brain
            var v = (way * (1.0f + 1.8f * Rand()) + RandomDir() * 0.7f + up * (0.4f + 0.6f * Rand())) * far;
            if (Throw(wp + way * 0.01f, v, 0.005f + 0.008f * Rand(), kind, r.Body, r.Id, now) != null) rimBitsSinceLog++;
        }
    }

    // what it adds up to: past 1, what stands of it breaks off farther on that side
    private void RimTakes(TornRim r, float add, Vector3 at, Vector3 way, int hits, bool pellet, float high, float now)
    {
        GoreSound(GoreMix.Kind.Hit, at, Math.Clamp(0.45f + 0.08f * hits, 0.5f, 0.85f), 1.1f);
        var b = r.Of;
        float k = HeadsK;
        if (b == null || b.WasCollected || b.Id != r.Id || k <= 0f) return;
        var h = HeadOf(r.Id);
        if (h.Off || (now - h.BrokeAt < 0.4f && now >= h.BrokeAt)) return;
        h.Hurt += add * k;
        bool broke = false;
        if (h.Hurt >= 1f && b.Head != null)
        {
            bool busy = false;
            foreach (var j in headJobs) if (j.Id == r.Id) busy = true;
            if (!busy)
            {
                HeadFrame(b, b.Head, out Vector3 mid, out _, out Vector3 up, out _);
                Vector3 e = Unit(at - mid);
                Vector3 sn = Unit(e + up * 0.30f + RandomDir() * 0.10f);
                float was = h.Hurt;
                BreakHead(b, r.Id, HeadBreak.Burst, mid - sn * 0.022f, sn, way, Math.Clamp(0.7f + 0.15f * hits, 0.7f, 1.4f), pellet ? "pellets into what stood of it" : "bullets into what stood of it", now);
                broke = h.Hurt < was;           // (BreakHead sets it back to 0 when it breaks)
                if (broke) rimBrokeSinceLog++;
            }
        }
        if (Settings.DebugLog.Value && rimShotLogs < 16)
        {
            rimShotLogs++;
            Plugin.L.LogInfo($"Sanguine: body {r.Id}'s torn head shot above his skin ({hits} {(pellet ? "pellets" : hits == 1 ? "round" : "rounds")}, the highest {high * 100f:0.0} cm over the cut): what stands at {Math.Min(h.Hurt, 9.99f) * 100f:0}% of breaking farther{(broke ? " -> BROKEN OFF FARTHER" : "")}");
        }
    }

    // its box in the bone's space (1 cm more all round), made again when its shape changed
    private static bool RimBox(TornRim r, Vector3 o, Vector3 d, float len)
    {
        var m = r.Part;
        if (r.ShotOf != m || r.ShotN != m.P.Count)
        {
            r.ShotOf = m; r.ShotN = m.P.Count;
            Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = new(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in m.P) { lo = new Vector3(Math.Min(lo.x, p.x), Math.Min(lo.y, p.y), Math.Min(lo.z, p.z)); hi = new Vector3(Math.Max(hi.x, p.x), Math.Max(hi.y, p.y), Math.Max(hi.z, p.z)); }
            r.ShotLo = lo - new Vector3(0.01f, 0.01f, 0.01f); r.ShotHi = hi + new Vector3(0.01f, 0.01f, 0.01f);
        }
        if (r.ShotN == 0) return false;
        float t0 = 0f, t1 = len;
        return Slab(o.x, d.x, r.ShotLo.x, r.ShotHi.x, ref t0, ref t1) && Slab(o.y, d.y, r.ShotLo.y, r.ShotHi.y, ref t0, ref t1) && Slab(o.z, d.z, r.ShotLo.z, r.ShotHi.z, ref t0, ref t1);
        static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-8f) return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Math.Max(t0, a); t1 = Math.Min(t1, b);
            return t0 <= t1;
        }
    }

    // the nearest of its triangles along the line (both faces)
    private static bool RayMesh(TornHead.Part m, Vector3 o, Vector3 d, float len, out float best)
    {
        best = len;
        bool any = false;
        var P = m.P; var T = m.T;
        for (int i = 0; i + 2 < T.Count; i += 3)
        {
            Vector3 a = P[T[i]], b = P[T[i + 1]], c = P[T[i + 2]];
            float e1x = b.x - a.x, e1y = b.y - a.y, e1z = b.z - a.z, e2x = c.x - a.x, e2y = c.y - a.y, e2z = c.z - a.z;
            float px = d.y * e2z - d.z * e2y, py = d.z * e2x - d.x * e2z, pz = d.x * e2y - d.y * e2x;
            float det = e1x * px + e1y * py + e1z * pz;
            if (MathF.Abs(det) < 1e-12f) continue;
            float inv = 1f / det, sx = o.x - a.x, sy = o.y - a.y, sz = o.z - a.z;
            float u = (sx * px + sy * py + sz * pz) * inv;
            if (u < 0f || u > 1f) continue;
            float qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
            float v = (d.x * qx + d.y * qy + d.z * qz) * inv;
            if (v < 0f || u + v > 1f) continue;
            float t = (e2x * qx + e2y * qy + e2z * qz) * inv;
            if (t > 1e-4f && t < best) { best = t; any = true; }
        }
        return any;
    }

    private string RimShotStatus()
    {
        string s = $"torn heads shot above his skin {rimHitsSinceLog} (rounds into their colliders {rimMarkHitsSL}, colliders now {rimCols.Count}, made {rimColsMadeSL}{(rimColsBroken ? ", OFF" : "")}; shots followed {rimShotsSeen}, stopped in front of it {rimBlockedSinceLog}; bits knocked off {rimBitsSinceLog}, broken off farther {rimBrokeSinceLog}; hooks {ShotHooks} of 2)";
        rimMarkHitsSL = rimColsMadeSL = 0; rimShotsSeen = rimHitsSinceLog = rimBitsSinceLog = rimBrokeSinceLog = rimBlockedSinceLog = 0;
        return s;
    }
}
