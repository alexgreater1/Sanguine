using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (175) His intestines, ours instead of the game's (owner: "have our own intestines that can be pulled out"; "both, by the wound").
/// A hole or a deep cut of ours in his belly lets them out: a big one a tangled heap at once, as he stands, hangs or lies (GutRope.cs; lying
/// on his back only a mound of it; lying on the wound nothing until he is turned); a small one a loop that looks out. Taken hold of there or
/// in the hole itself - the game's own grab, a VR hand, the surgeon's gripper - they come out as a long wet rope, some five metres of it, until
/// an end tears off (the upper end brings his stomach). Cut in two, they hang between his halves.
/// They bleed and smear like everything else, are shot through, blown and kicked about, and go with their body.
/// The game's own (HumanoidGut1040) never begin while this is on: its two ways of making one (Offer, Expose) are refused, and its reach into him
/// (TakeAlong, TakeNear) finds nothing. Where it wanted one and none of our holes is there, ours come out of the place it named (NoteGameGut).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Mouth { public Transform T; public Vector3 P, N, S; public float R; }      // where an end goes back into him (in that part's space)
    private sealed class Bowel
    {
        public GutRope R; public RagdollBody B; public IntPtr Body; public int Id;
        public Mouth A, Z;
        public OpenWound Of;                                 // the hole it came out of
        public float Target;                                 // how much of it falls out by itself (m), if he doesn't lie on his back
        public float Born, Seed, Coat, Bleed, DripAt, OozeAt, KickAt, SoundAt, LookAt, Paid, LitAt, DrawAt, PartedAt = -9f, PartedGap = -1f;
        public bool Shut, Dirty = true, Alive;
        public float Laid, Hurt;                             // (176) how much trail it has left (m); shot at so much
        public readonly Vector3[] TrP = new Vector3[1024]; public readonly float[] TrT = new float[1024], TrS = new float[1024];      // each point's last mark: where, touching since, lying still since
        public GameObject Go; public MeshRenderer Mr; public Mesh Mesh; public LampLit Lit;
        public Il2CppStructArray<UnityEngine.Vector3> Vi, Ni; public Il2CppStructArray<UnityEngine.Vector2> Ui, Wi; public Il2CppStructArray<UnityEngine.Vector4> Ti;
        public RopeGrip Held;
        public bool Tied => R.A.Tied || R.B.Tied;
        public readonly BodyNow3 Him = new(); public Vector3[] LayOn; public Transform[] Bones; public int BonesOf = -1; public float BonesAt;      // his skin, for it to lie on
        public bool Two => R.A.Tied && R.B.Tied && A.T.Pointer != Z.T.Pointer;
    }
    private sealed class RopeGrip
    {
        public int By;                                       // 0 the grab or the physics gun, 1 and 2 a VR hand, 3 the surgeon's gripper
        public GameObject Go; public Rigidbody Rb; public SphereCollider Col;
        public Vector3 Off, Last; public Bowel W; public int Pt; public float Far;
        public BellyHole Hole;                               // reached for in the hole itself: they are drawn out of there
    }
    private sealed class BellyHole { public OpenWound O; public RagdollBody B; public IntPtr Body; public int Id; public Transform T; public Vector3 Lp, Ln, P, N; public float R, Size, Tried = -1f, AskAt; }
    private struct GameGut { public RagdollBody B; public int Id; public Transform T; public Vector3 Lp, Ln; public float R, At; }

    private const float BowelLong = 5.2f, BowelLargeFrom = 4.1f;                     // all of it; from there on the large one (m)
    private const int MaxBowels = 8;
    private Material bowelMat, bowelInMat;
    private MaterialPropertyBlock bowelBlock;
    private static Il2CppStructArray<int> bowelTris;
    private readonly List<Bowel> bowels = new();
    private readonly List<BellyHole> bellies = new();
    private readonly List<GameGut> gameGuts = new();
    private readonly List<RopeGrip> ropeGrips = new();
    private readonly List<Vector3> bowelBlasts = new();
    private readonly Dictionary<int, bool> bowelsGone = new();      // body Id: all of it is out or handed out
    private RopeGrip ropeOffered;
    private bool bowelsBroken, bowelCamKnown;
    private int bowelErrors, bowelLogs;
    private float bellyLookAt, bowelBodiesAt;
    private Vector3 bowelCam;
    internal static int BowelsOut;                           // ropes and open bellies (GameHooks: is there anything to take hold of)
    internal static int GutDoors, GutDoorHooks, GutsRefused;
    private int bowelsSL, bowelsHeldSL, bowelsMissedSL, bowelsCutSL, bowelsEndsSL, bowelsRippedSL, bowelsSlippedSL, bowelsFromGameSL; private float bowelsPaidSL, bowelsLongest;
    private static readonly Vector3[] bwV = new Vector3[GutRope.Verts], bwN = new Vector3[GutRope.Verts];
    private static readonly Vector2[] bwU = new Vector2[GutRope.Verts], bwW = new Vector2[GutRope.Verts];
    private static readonly Vector4[] bwT = new Vector4[GutRope.Verts];

    private static float BowelK => Math.Clamp(Settings.Gore(Settings.Intestines), 0f, 3f);
    // (asked by the hooks on the game's own: refused while ours can come out)
    internal static bool OwnBowels => self != null && self.ready && !failed && !self.bowelsBroken && self.bowelMat != null && Settings.Gore(Settings.Intestines) > 0f;

    // ================================================================ one frame

    private void UpdateBowels(float dt, float now)
    {
        if (bowelsBroken || bowelMat == null) { bowelBlasts.Clear(); return; }
        try
        {
            if (BowelK > 0f)
            {
                if (now >= bellyLookAt || now < bellyLookAt - 1f) { bellyLookAt = now + 0.1f; LookForBellies(now); }
                TakeGameGuts(now);
            }
            else { bellies.Clear(); gameGuts.Clear(); }
            BowelsOut = bowels.Count + bellies.Count;
            if (bowels.Count == 0) { bowelBlasts.Clear(); bowelCamKnown = false; if (ropeGrips.Count > 0) StepRopeGrips(dt, now); return; }
            Shader.SetGlobalVector(Id("_CFChunkT"), new Vector4(now, Math.Max(20f, Settings.OxidiseTime()), 0f, 0f));
            if (now >= bowelBodiesAt || now < bowelBodiesAt - 1f)
            {
                bowelBodiesAt = now + 0.25f;
                ListBodiesHere();
                for (int i = bowels.Count - 1; i >= 0; i--) if (!bodiesHere.Contains((bowels[i].Body, bowels[i].Id))) DropBowel(i);
            }
            HitBowels(now);
            if (dt <= 0f) return;
            dt = Math.Min(dt, 0.05f);
            KickBowels(dt, now);
            StepRopeGrips(dt, now);
            for (int i = bowels.Count - 1; i >= 0; i--) if (i < bowels.Count) StepBowel(bowels[i], dt, now);
            while (bowels.Count > MaxBowels) { int at = bowels.FindIndex(q => !q.Tied && q.Held == null); if (at < 0) at = bowels.FindIndex(q => q.Held == null); DropBowel(Math.Max(at, 0)); }
        }
        catch (Exception e)
        {
            bowelBlasts.Clear();
            if (++bowelErrors < 5) { Plugin.L.LogWarning($"Sanguine: intestines: {(bowelErrors == 1 ? e.ToString() : e.Message)}"); return; }
            bowelsBroken = true;
            Plugin.L.LogWarning("Sanguine: intestines turned off (they failed 5 times): the game's own come out again");
            ClearBowels(true);
        }
    }

    // ================================================================ out of which holes

    private void LookForBellies(float now)
    {
        var own = OwnBody();
        for (int i = bellies.Count - 1; i >= 0; i--) if (!opens.Contains(bellies[i].O) || bowelsGone.ContainsKey(bellies[i].Id) && !bowels.Exists(q => q.Of == bellies[i].O && q.Tied)) bellies.RemoveAt(i);
        foreach (var o in opens)
        {
            if (o.Rim == null || o.Bone == null || o.Made == null || o.Into != null || o.B == null || o.B.WasCollected || o.Body == own || o.HeadHole || o.Caved != null || !Trunkish(RegionOf(o.Zone))) continue;
            if (o.Kind == 5 || o.Kind == 6 || o.Kind == 8 || o.Kind == 9 || o.Kind == 11 || o.Rim.JawPiece) continue;       // (a chest given way, a cave, skin peeled off, burnt or crushed skin)
            // how big an opening it makes for them: a round one's radius; a cut's by its length, if it goes right through the wall of his belly
            float size = o.Mean;
            if (o.Gash)
            {
                float deep = 0f, len = 0f;
                foreach (var c in o.Cuts) { len = Math.Max(len, (c.B - c.A).magnitude); }
                deep = o.Made.Floor;
                if (deep < 0.030f || len < 0.085f) continue;
                size = Math.Clamp(len * 0.27f, 0.024f, 0.075f);
            }
            else if (o.Made.Floor < 0.022f) continue;
            if (size < (o.Bullet ? 0.026f : 0.022f)) continue;
            Vector3 p = o.Bone.TransformPoint(o.Rim.At), n = Unit(o.Bone.TransformDirection(o.Rim.Out));
            if (!IsFiniteV(p) || !IsFiniteV(n)) continue;
            var h = bellies.Find(q => q.O == o);
            if (h == null)
            {
                if (bowelsGone.ContainsKey(o.Id) || !Trunk(o.B, out var f) || !InBelly(f, p, n, size)) continue;
                bellies.Add(h = new BellyHole { O = o, B = o.B, Body = o.Body, Id = o.Id });
            }
            h.T = o.Bone; h.Lp = o.Rim.At; h.Ln = o.Rim.Out; h.P = p; h.N = n; h.R = size; h.Size = size;
            var w = bowels.Find(q => q.Of == o && q.Tied);
            if (w != null)
            {
                // (opened wider: more of it)
                float r = MouthR(size);
                if (w.A.T.Pointer == o.Bone.Pointer) { w.A.P = o.Rim.At; w.A.N = o.Rim.Out; w.A.R = r; }
                if (w.Z.T.Pointer == o.Bone.Pointer) { w.Z.P = o.Rim.At; w.Z.N = o.Rim.Out; w.Z.R = r; }
                if (size > h.Tried + 0.012f) { h.Tried = size; w.Target = Math.Max(w.Target, HowMuch(size)); }
                continue;
            }
            // out by themselves from about 7 cm across on; what is smaller only shows them to a hand that reaches in
            if (size < 0.034f / MathF.Sqrt(Math.Max(BowelK, 0.3f)) || size <= h.Tried + 0.012f || now < h.AskAt) continue;
            if (Pressed(o.B, p, n, size, out _)) { h.AskAt = now + 0.3f; continue; }
            h.Tried = size;
            NewBowel(o.B, o.Id, At(o.Bone, o.Rim.At, o.Rim.Out, MouthR(size)), null, o, HowMuch(size), 0.45f + 5f * size, $"{(o.Gash ? "cut open" : "torn open")} {size * 200f:0} cm across", now);
        }
    }
    // (from his hips to the bottom of his ribs; not out of his back, where his backbone is, unless that is gone as well)
    private static bool InBelly(in TrunkFrame f, Vector3 p, Vector3 n, float size)
    {
        float len = (f.Chest - f.Pelvis).magnitude, t = Dot(p - f.Pelvis, f.Up) / Math.Max(len, 0.05f);
        return t < 0.68f && t > -0.75f && Dot(n, f.Fwd) > (size > 0.06f ? -0.75f : -0.40f);
    }
    private static float MouthR(float size) => Math.Clamp(size * 0.75f, 0.017f, 0.075f);
    private float HowMuch(float size) => Math.Min(0.30f + 24f * Math.Max(0f, size - 0.030f), 2.4f) * (0.75f + 0.5f * Rand()) * MathF.Sqrt(BowelK);
    private static Mouth At(Transform t, Vector3 lp, Vector3 ln, float r) => new() { T = t, P = lp, N = ln, R = r };

    private Bowel NewBowel(RagdollBody b, int id, Mouth a, Mouth z, OpenWound of, float target, float fast, string why, float now)
    {
        // how much there is: all of it the first time, else a stretch out of the middle of what another loop of his still has in him
        float lo = 0f, hi = BowelLong;
        if (bowelsGone.ContainsKey(id))
        {
            Bowel from = null; bool endA = false; float most = 0.5f;
            foreach (var q in bowels)
            {
                if (q.Id != id || q.Body != b.Pointer) continue;
                if (q.R.A.Tied && q.R.A.Store > most) { most = q.R.A.Store; from = q; endA = true; }
                if (q.R.B.Tied && q.R.B.Store > most) { most = q.R.B.Store; from = q; endA = false; }
            }
            if (from == null) return null;
            float take = most * 0.6f;
            if (endA) { lo = Math.Max(0f, from.R.U[0] - most); hi = lo + take; from.R.A.Store -= take; } else { hi = from.R.U[from.R.N - 1] + most; lo = hi - take; from.R.B.Store -= take; }
        }
        bowelsGone[id] = true;
        if (bowelsGone.Count > 200) { bowelsGone.Clear(); bowelsGone[id] = true; }
        float u = lo + (hi - lo) * (0.40f + 0.25f * Rand());
        bool alive = false; try { alive = !b.Dead; } catch { }
        var w = new Bowel
        {
            B = b, Body = b.Pointer, Id = id, A = a, Z = z ?? a, Of = of, Target = target, Born = now, Seed = 50f * Rand(), Coat = 0.74f + 0.22f * Rand(), Bleed = 30f + 26f * target, Alive = alive,
            R = new GutRope(rng.Next()) { LargeFrom = BowelLargeFrom, PushFast = Math.Clamp(fast, 0.4f, 1.1f), RootLen = 0.10f + 0.14f * Rand() }
        };
        Side(w.A); if (w.Z != w.A) Side(w.Z);
        var ea = new GutRope.End { Tied = true, Store = Math.Max(0.02f, u - lo) }; var ez = new GutRope.End { Tied = true, Store = Math.Max(0.02f, hi - u) };
        if (!PlaceEnd(w.A, ref ea, w.Z == w.A ? 0.42f : 0f) || !PlaceEnd(w.Z, ref ez, w.Z == w.A ? -0.42f : 0f)) return null;
        w.R.Begin(ea, ez, u);
        ShowBowel(w);
        bowels.Add(w);
        bowelsSL++;
        GoreSound(GoreMix.Kind.Squish, w.R.A.P, 0.35f + Math.Min(0.4f, 0.25f * target), 0.85f + 0.15f * Rand());
        for (int i = 0; i < 6 + (int)(6f * target) && FlyBudget(); i++)
            Droplets.Launch(w.R.A.P + RandomDir() * (w.A.R * 0.6f), w.R.A.N * (0.4f + 0.9f * Rand()) + RandomDir() * 0.4f, 0.002f + 0.0025f * Rand(), BloodDroplets.Kind.Spurt, 0.1f + 0.2f * Rand());
        if (Settings.DebugLog.Value && bowelLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: body {id}{(alive ? "" : " (dead)")}: HIS INTESTINES COME OUT ({why}): {target:0.0} m of them by themselves out of an opening {w.A.R * 200f:0} cm wide, {hi - lo:0.0} m to be had there{(w.Two ? ", hanging between his two halves" : "")}; facing {w.R.A.N.y:0.0} up");
        return w;
    }
    private static void Side(Mouth m) => m.S = Unit(Cross(m.N, MathF.Abs(m.N.y) < 0.9f ? Vector3.up : Vector3.right));
    private bool PlaceEnd(Mouth m, ref GutRope.End e, float side)
    {
        if (m.T == null || m.T.WasCollected) return false;
        var t = m.T.localToWorldMatrix;
        Vector3 p = On(t, m.P), n = On(t, m.P + m.N) - p, s = On(t, m.P + m.S) - p;
        // (a part put away is shrunk to nothing)
        if (!IsFiniteV(p) || !(n.sqrMagnitude > 0.05f) || awayNow.Contains(m.T.Pointer)) return false;
        e.P = p; e.N = Unit(n); e.T = Unit(s - e.N * Dot(s, e.N)); e.R = m.R; e.Side = m.R * side;
        return IsFiniteV(e.N) && IsFiniteV(e.T);
    }

    // cut through at the waist or lower: they hang between his halves; cut lengthwise they fall out of the half that keeps his hips
    private void BowelsAtCut(RagdollBody b, int id, Vector3 p, Vector3 n, string why, float now)
    {
        if (!OwnBowels || !Trunk(b, out var f) || bowels.Exists(q => q.Id == id && q.Body == b.Pointer && q.Two)) return;
        float t = Dot(p - f.Pelvis, f.Up) / Math.Max((f.Chest - f.Pelvis).magnitude, 0.05f);
        if (t > 0.85f || t < -0.4f) return;
        bool across = MathF.Abs(Dot(f.Up, n)) > 0.5f;
        var mid = f.Pelvis + f.Up * Dot(p - f.Pelvis, f.Up) + f.Fwd * 0.035f;
        mid = mid - n * Dot(mid - p, n);
        if (Dot(f.Up, n) < 0f) n *= -1f;
        float r = 0.055f;
        Mouth In(Transform h, Vector3 o) { Vector3 lp = h.InverseTransformPoint(mid); return At(h, lp, (Vector3)h.InverseTransformPoint(mid + o) - lp, r); }
        if (across) NewBowel(b, id, In(f.ChestT, n * -1f), In(f.PelvisT, n), null, (0.9f + 0.7f * Rand()) * MathF.Sqrt(BowelK), 0.9f, why, now);
        else NewBowel(b, id, In(f.PelvisT, Dot(f.Pelvis - p, n) > 0f ? n * -1f : n), null, null, (0.8f + 0.6f * Rand()) * MathF.Sqrt(BowelK), 0.8f, why, now);
    }

    // The game let a gut of its own out (refused): if no hole of ours lets one out there soon, ours come out of the place it named
    internal static void NoteGameGut(RagdollBody b, HitZone part, UnityEngine.Vector3 at, UnityEngine.Vector3 outward, float width)
    {
        GutsRefused++;
        if (self == null || b == null || part == null || self.gameGuts.Count > 8) return;
        try
        {
            if (b.Pointer == self.OwnBody() || !Trunkish(RegionOf(part)) || self.gameGuts.Exists(q => q.Id == b.Id)) return;
            var t = part.transform;
            Vector3 a = at, o = outward, c = t.position;
            // (given in the world or in the part's own space: whichever lands on him)
            bool world = (a - c).magnitude < 0.45f;
            var lp = world ? (Vector3)t.InverseTransformPoint(a) : a;
            var ln = world ? (Vector3)t.InverseTransformPoint(a + o) - lp : o;
            if (!IsFiniteV(lp) || lp.magnitude > 0.6f || ln.sqrMagnitude < 1e-4f) return;
            self.gameGuts.Add(new GameGut { B = b, Id = b.Id, T = t, Lp = lp, Ln = Unit(ln), R = Math.Clamp(float.IsFinite(width) ? width * 0.5f : 0.03f, 0.022f, 0.06f), At = Time.time + 0.9f });
        }
        catch { }
    }
    private void TakeGameGuts(float now)
    {
        for (int i = gameGuts.Count - 1; i >= 0; i--)
        {
            var g = gameGuts[i];
            if (now < g.At) continue;
            gameGuts.RemoveAt(i);
            if (g.B == null || g.B.WasCollected || g.B.Id != g.Id || g.T == null || bowelsGone.ContainsKey(g.Id) || bellies.Exists(q => q.Id == g.Id)) continue;
            Vector3 p = g.T.TransformPoint(g.Lp), n = Unit(g.T.TransformDirection(g.Ln));
            if (!Trunk(g.B, out var f) || !InBelly(f, p, n, 0.07f) || Pressed(g.B, p, n, g.R, out _)) continue;
            bowelsFromGameSL++;
            NewBowel(g.B, g.Id, At(g.T, g.Lp, g.Ln, g.R), null, null, HowMuch(g.R), 0.5f, "where the game let its own out", now);
        }
    }

    // ================================================================ one of them

    private static int gutFloorMask;
    private static readonly SoftRay gutFloor = (Vector3 from, Vector3 dir, float len, out Vector3 at, out Vector3 n) => GutRay(from, dir, len, gutFloorMask, out at, out n);
    private static bool GutRay(Vector3 from, Vector3 dir, float len, int mask, out Vector3 at, out Vector3 n)
    {
        if (Rays.Cast(from, dir, out RaycastHit hit, len, mask)) { at = hit.point; n = hit.normal; return true; }
        at = n = default;
        return false;
    }

    private void StepBowel(Bowel w, float dt, float now)
    {
        var r = w.R;
        // its ends go with him
        bool moved = false;
        if (r.A.Tied) { var was = r.A.P; if (!PlaceEnd(w.A, ref r.A, w.Z == w.A ? 0.42f : 0f)) { r.A.Tied = false; r.Stir(); } else moved |= (r.A.P - was).sqrMagnitude > 4e-6f; }
        if (r.B.Tied) { var was = r.B.P; if (!PlaceEnd(w.Z, ref r.B, w.Z == w.A ? -0.42f : 0f)) { r.B.Tied = false; r.Stir(); } else moved |= (r.B.P - was).sqrMagnitude > 4e-6f; }
        if (moved) r.Wake();
        if (now >= w.LookAt || now < w.LookAt - 2f)
        {
            w.LookAt = now + 0.25f;
            try { w.Alive = !w.B.Dead; } catch { w.Alive = false; }
            // how much of it may fall out as he is now: on his back only a mound, lying on it nothing more
            float want = 0f;
            if (w.Tied && w.Target > 0f && now - w.Born < 90f)
            {
                var n = r.A.Tied ? r.A.N : r.B.N;
                want = w.Target * (w.Two ? 1f : 0.32f + 0.68f * Falls(n));
                if (!w.Two && Pressed(w.B, r.A.Tied ? r.A.P : r.B.P, n, w.A.R, out _)) want = 0f;
            }
            if (want > r.Want && r.Out < want - 0.02f) r.Wake();
            r.Want = want;
            // (what it lies on was moved or taken away)
            if (r.Asleep && StirredBowel(w, now)) r.Stir();
        }
        // his halves drifting apart draw it out
        bool parted = false;
        if (w.Two)
        {
            float gap = (r.A.P - r.B.P).magnitude;
            if (w.PartedGap >= 0f && dt > 0f && (gap - w.PartedGap) / dt > 0.12f) w.PartedAt = now;
            w.PartedGap = gap;
            parted = now - w.PartedAt < 0.4f;
        }
        r.Yield = w.Held != null || parted;
        if (r.Asleep) { if (!w.Dirty) { Squirm(w, now); return; } }
        else
        {
            gutFloorMask = SurfacesMask();
            r.Fell = 0f;
            r.Run(Slow ? Math.Min(dt, 0.0168f) : dt, gutFloor, HisSkinNow(w, now) ? w.Him.Ask : null);
            if (r.Asleep) { w.LayOn = new Vector3[w.Him.Parts.Count]; for (int i = 0; i < w.LayOn.Length; i++) w.LayOn[i] = w.Him.Parts[i].O; }
            if (!r.Sound()) { DropBowel(bowels.IndexOf(w)); return; }
            w.Dirty = true;
            bowelsPaidSL += r.PaidSL; w.Paid += r.PaidSL;
            bowelsLongest = Math.Max(bowelsLongest, r.Out);
            if (w.Paid > 0.11f && now >= w.SoundAt) { w.Paid = 0f; w.SoundAt = now + 0.16f + 0.12f * Rand(); GoreSound(GoreMix.Kind.Squish, r.A.Tied ? r.A.P : r.B.P, w.Held != null ? 0.30f : 0.20f, 1.1f + 0.35f * Rand()); }
            if (r.WebsRipped > 0)
            {
                bowelsRippedSL += r.WebsRipped;
                if (Rand() < 0.35f) ChunkSound(r.RippedAt, 0.18f, now);
                if (FlyBudget()) Droplets.Launch(r.RippedAt, RandomDir() * 0.6f, 0.0015f + 0.0015f * Rand(), BloodDroplets.Kind.Spray, 0.05f);
            }
            if (r.TornA > 0) EndOff(w, true, now);
            if (r.TornB > 0) EndOff(w, false, now);
            if (r.Tear >= 0) CutBowel(w, r.Tear, default, "pulled apart", now);
            BowelBlood(w, dt, now);
        }
        DrawBowel(w, now);
    }

    // Where his skin is now (BodyShape.cs): each part's columns by its bone, and how far it is pressed in round the hole they come out of
    private static BodyShape hisShape; private static int hisShapeTries;
    private bool HisSkinNow(Bowel w, float now)
    {
        var h = w.Him;
        h.Parts.Clear(); h.Dents.Clear();
        if (w.B == null || w.B.WasCollected || w.B.Skin == null) return false;
        if (hisShape == null)
        {
            if (hisShapeTries > 200) return false;
            hisShapeTries++;
            if (bodySkin == null) ReadBodySkin(w.B, now);
            if (bodySkin == null || bodySkinGrip == null || bodyBinds == null || bodySkinGrip.Count != bodySkin.Count) return false;
            var s = new BodyShape();
            var hold = new float[bodySkin.Count];
            // (his trunk's line: from his hips to his neck)
            Vector3 low = default, high = default; float lo = 0f, hi = 0f;
            var chainOf = bodyBoneChain ?? Array.Empty<int>();
            for (int bone = 0; bone < Math.Min(2, bodyBinds.Length); bone++)
                for (int i = 0; i < hold.Length; i++) { float k = bodySkinGrip[i].Of(bone); if (bone == 0) { low += bodySkin[i] * k; lo += k; } else { high += bodySkin[i] * k; hi += k; } }
            Vector3? up = lo > 1f && hi > 1f ? high * (1f / hi) - low * (1f / lo) : null;
            for (int bone = 0; bone < Math.Min(bodyBinds.Length, 15); bone++)
            {
                for (int i = 0; i < hold.Length; i++) hold[i] = bodySkinGrip[i].Of(bone);
                s.Fit(bone, bodySkin, hold, bone < chainOf.Length && chainOf[bone] == 0 ? up : null);
            }
            if (s.Columns.Count == 0) return false;
            hisShape = s;
            if (Settings.DebugLog.Value)
            {
                string said = "";
                foreach (var c in s.Columns) { float a = 0f; foreach (var r in c.R) a += r; said += $" {c.Bone}: {c.Rows * c.Dy * 100f:0} cm long, {a / c.R.Length * 100f:0.0} thick;"; }
                Plugin.L.LogInfo($"Sanguine: his skin as his intestines lie on it, by bone:{said}");
            }
        }
        if (w.Bones == null || now >= w.BonesAt)
        {
            w.BonesAt = now + 1f;
            var bs = w.B.Skin.bones;
            w.Bones = new Transform[bs != null ? bs.Length : 0];
            for (int i = 0; i < w.Bones.Length; i++) w.Bones[i] = bs[i];
        }
        foreach (var c in hisShape.Columns)
        {
            var t = c.Bone < w.Bones.Length ? w.Bones[c.Bone] : null;
            if (t == null || t.WasCollected || awayNow.Contains(t.Pointer)) continue;
            h.Add(c, Rows12(t.localToWorldMatrix * bodyBinds[c.Bone]));
        }
        var o = w.Of;
        if (o != null && !o.Gash && o.Rim != null && o.Bone != null && !o.Bone.WasCollected && opens.Contains(o))
        {
            bool trunk = Trunkish(RegionOf(o.Zone));
            h.Dents.Add(new BodyNow3.Dent { P = o.Bone.TransformPoint(o.Rim.At), Deep = FleshOpen.SinkFor(o.Total, trunk, o.Rc), Wide = Math.Max(0.05f, FleshOpen.SinkWide(FleshOpen.WideFor(o.Total, trunk, o.Rc), trunk, o.Rc)) });
        }
        return h.Parts.Count > 0;
    }

    // still something under it? (a few of its points that lay on something; him: has a part of him moved)
    private bool StirredBowel(Bowel w, float now)
    {
        var r = w.R;
        int asked = 0, gone = 0;
        gutFloorMask = SurfacesMask();
        bool his = HisSkinNow(w, now);
        if (w.LayOn != null && his)
        {
            r.Bounds(out Vector3 lo, out Vector3 hi);
            var mid = (lo + hi) * 0.5f; float reach = (hi - lo).magnitude * 0.5f + 0.35f;
            if (w.LayOn.Length != w.Him.Parts.Count) return true;
            for (int i = 0; i < w.LayOn.Length; i++) if ((w.Him.Parts[i].O - w.LayOn[i]).sqrMagnitude > 1.5e-4f && ((w.LayOn[i] - mid).sqrMagnitude < reach * reach || (w.Him.Parts[i].O - mid).sqrMagnitude < reach * reach)) return true;
        }
        for (int i = 3; i < r.N && asked < 5; i += Math.Max(3, r.N / 6))
        {
            if (r.Pt[i] == 0 || r.Inside(i)) continue;
            asked++;
            if (!GutRay(r.X[i] + r.Pn[i] * 0.05f, r.Pn[i] * -1f, 0.05f + r.Radius(i) + 0.035f, gutFloorMask, out _, out _) && !(his && w.Him.Near(r.X[i], r.Radius(i) + 0.035f, out _, out _))) gone++;
        }
        return gone * 2 > asked;
    }

    // one end of it has come off in him
    private void EndOff(Bowel w, bool upper, float now)
    {
        bowelsEndsSL++;
        var r = w.R;
        var p = upper ? r.X[0] : r.X[r.N - 1];
        GoreSound(GoreMix.Kind.Pull, p, 0.7f, 0.9f + 0.2f * Rand());
        HeadBlood(upper ? r.A.P : r.B.P, upper ? r.A.N : r.B.N, 0.5f, 14, now);
        bool stomach = false;
        // (the upper end hangs on his stomach)
        if (upper && r.U[0] < 0.35f && OrgansOn && w.A.T != null && !w.A.T.WasCollected && organMeshes[(int)OrganKind.Stomach] != null)
        {
            var s = InsidesOf(w.Id, out _);
            if (!s.Has(OrganKind.Stomach) && !ModelTaken(s, w.Id, OrganKind.Stomach))
            {
                Take(s, w.Id, OrganKind.Stomach);
                organAsks.Add(new OrganAsk { B = w.B, Body = w.Body, Id = w.Id, Kind = OrganKind.Stomach, At = now, Since = now, Part = w.A.T, LocP = w.A.P, LocN = w.A.N * 0.1f, Hole = 0.05f, Curve = 0.145f, Push = 0.5f, Squeeze = 0.7f, Why = "pulled out by his intestines" });
                stomach = true;
            }
        }
        if (Settings.DebugLog.Value && bowelLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {w.Id}'s intestines: the {(upper ? "upper" : "lower")} end torn off in him, {r.Out:0.0} m out{(stomach ? ", his stomach comes with it" : "")}{(w.Tied ? "" : "; all loose now")}");
    }

    // cut, shot or pulled through at one of its points: two of them now
    private void CutBowel(Bowel w, int at, Vector3 dir, string why, float now)
    {
        var r = w.R;
        if (r.N < 8) return;
        at = Math.Clamp(at, 3, r.N - 4);
        Vector3 p = r.X[at], v = r.Vel(at);
        var q = r.Split(at, rng.Next());
        if (q == null) return;
        bowelsCutSL++;
        var o = new Bowel { R = q, B = w.B, Body = w.Body, Id = w.Id, A = w.A, Z = w.Z, Of = w.Of, Target = 0f, Born = w.Born, Seed = w.Seed, Coat = Math.Min(1f, w.Coat + 0.1f), Bleed = w.Bleed * 0.5f, Alive = w.Alive };
        w.Bleed *= 0.5f; w.Target = 0f; w.Coat = o.Coat;
        ShowBowel(o);
        bowels.Add(o);
        if (w.Held != null && w.Held.Pt >= q.First) { o.Held = w.Held; o.Held.W = o; w.Held = null; }
        var along = Unit(q.X[Math.Min(3, q.N - 1)] - p);
        for (int i = 0; i < 12 && FlyBudget(); i++)
            Droplets.Launch(p, v * 0.5f + (RandomDir() + dir * 0.8f + along * (i % 2 == 0 ? 0.6f : -0.6f)) * (0.5f + 1.1f * Rand()), 0.0018f + 0.0028f * Rand(), BloodDroplets.Kind.Spurt, 0.12f + 0.2f * Rand());
        GoreSound(GoreMix.Kind.Squish, p, 0.55f, 1.05f + 0.2f * Rand());
        if (Settings.DebugLog.Value && bowelLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {w.Id}'s intestines {why}: {r.Out:0.0} m and {q.Out:0.0} m");
    }

    // ================================================================ blood

    private void BowelBlood(Bowel w, float dt, float now)
    {
        var r = w.R;
        float keepOx = splatOx;
        splatOx = -0.45f;
        try
        {
            // landing: a wet slap
            if (r.Fell > 0.9f)
            {
                float k = Math.Clamp(r.Fell / 4f, 0.2f, 1f);
                if (now >= w.SoundAt) { w.SoundAt = now + 0.18f; ChunkSound(r.FellAt, 0.25f + 0.45f * k, now); }
                if (w.Bleed > 1f && Solid(r.FellAt, Vector3.up, out Vector3 at, out Vector3 sn) && sn.y > 0.55f)
                {
                    float ml = Math.Min(w.Bleed * 0.10f, 1.6f) * k;
                    w.Bleed -= ml;
                    Route(at, ml - (r.Fell > 1.8f ? FallSplash(at, ml, r.Fell, 0.02f, 0f) : 0f), 0f, 0.016f + 0.01f * Rand());
                }
            }
            BowelTrail(w, now);
            // drops off its lowest loops, blood out of it where it lies
            if (now >= w.DripAt && w.Bleed > 1f)
            {
                w.DripAt = now + (0.05f + 0.16f * Rand()) * (1f + 12f / w.Bleed);
                int j = rng.Next(r.N), low = j;
                for (int i = Math.Max(0, j - 14); i < Math.Min(r.N, j + 14); i++) if (r.X[i].y < r.X[low].y) low = i;
                if (r.Touch[low] == 0 && !r.Inside(low) && FlyBudget())
                {
                    float ml = 0.10f + 0.25f * Rand();
                    w.Bleed -= ml;
                    Droplets.Launch(r.X[low] - Vector3.up * (r.Radius(low) + 0.003f), r.Vel(low) * 0.7f, 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, ml);
                }
            }
            if (now >= w.OozeAt && w.Bleed > 1f)
            {
                w.OozeAt = now + 0.2f + 0.35f * Rand();
                int j = rng.Next(r.N);
                if (r.Touch[j] != 0 && !r.Inside(j) && Solid(r.X[j], Vector3.up, out Vector3 at, out Vector3 sn) && sn.y > 0.55f)
                {
                    float ml = Math.Min(w.Bleed * 0.05f, 0.8f);
                    w.Bleed -= ml;
                    Route(at, ml, 0f, 0.012f + 0.010f * Rand());
                }
            }
        }
        finally { splatOx = keepOx; }
    }

    // (176) What it leaves where it goes (owner: "dont leave any blood behind when they move": the streaks came out of the blood that also drips off
    // it, and that was gone some 15 s after they fell out). Every second point of it draws its own way over the floor or a wall now, however slowly
    // it goes, a coat that gets thinner with what it has laid but never dries off; where a coil lay still its print stays
    private void BowelTrail(Bowel w, float now)
    {
        var r = w.R;
        float k = (0.42f + 0.58f * MathF.Exp(-w.Laid / 70f)) * (0.25f + 0.75f * w.Coat), scale = 1f / Math.Max(0.05f, Settings.VolumeScale.Value);
        int left = 12, off = r.N > 1 ? rng.Next(r.N) : 0;
        for (int q = 0; q < r.N && left > 0; q++)
        {
            int j = (q + off) % r.N, key = (r.First + j) & 1023;
            if ((key & 1) != 0) continue;
            if (r.Touch[j] == 0 || r.Pt[j] == 0 || r.Inside(j))
            {
                if (now - w.TrT[key] > 0.12f) w.TrT[key] = 0f;
                continue;
            }
            float rad = r.Radius(j);
            Vector3 n = r.Pn[j], x = r.X[j] - n * rad;
            if (w.TrT[key] <= 0f || now < w.TrT[key]) { w.TrT[key] = now; w.TrP[key] = x; w.TrS[key] = now; continue; }
            w.TrT[key] = now;
            var d = x - w.TrP[key]; d -= n * Dot(d, n);
            float len = d.magnitude;
            if (len < 0.013f)
            {
                // (lain still for a moment: its print, once)
                if (w.TrS[key] > 0f && now - w.TrS[key] > 0.35f && j + 2 < r.N)
                {
                    w.TrS[key] = 0f;
                    if (!Solid(r.X[j], n, out Vector3 pa, out Vector3 pn)) continue;
                    left--;
                    var pb = pa + (r.X[j + 2] - r.X[j]) - n * Dot(r.X[j + 2] - r.X[j], n);
                    if (pn.y > 0.55f) { if (!StainLine(pa, pb, 0.000045f * k, rad * 0.42f)) Route(pa, 0.06f, 0f, 0.012f); }
                    else if (pn.y > -0.4f && Settings.Blood(Settings.WallBlood) && PlaneFor(pa, pn) is { } pw) WallStainLine(pw, pa, pb, 0.00004f * k, rad * 0.40f);
                    bowelPrintsSL++;
                }
                continue;
            }
            if (len > 0.35f) { w.TrP[key] = x; continue; }
            w.TrS[key] = now;
            if (!Solid(r.X[j], n, out Vector3 at, out Vector3 sn)) { w.TrP[key] = x; continue; }      // (on him: he keeps his own)
            left--;
            Vector3 a = at - d;
            // (uneven: here and there it touches less)
            float some = Math.Clamp((SkullHollow.Noise(at * 24f + new Vector3(key * 0.31f, 0f, 0f)) - 0.24f) * 2.6f, 0f, 1f), sigma = rad * (0.26f + 0.24f * Rand());
            if (sn.y > 0.55f)
            {
                if (!StainLine(a, at, (0.00003f + 0.00006f * some) * k, sigma * 1.25f))
                {
                    if (Rand() < 0.25f) Route(at, 0.10f, 0f, 0.012f);      // (no patch of floor there yet: one is made)
                    continue;
                }
                if (some > 0.1f) SmearLine(a, at, len * sigma * 2.5f * 0.00017f * some * k * 1e6f * scale, sigma);
            }
            else if (sn.y > -0.4f && Settings.Blood(Settings.WallBlood) && PlaneFor(at, sn) is { } pl) WallStainLine(pl, a, at, (0.00003f + 0.00004f * some) * k, sigma);
            w.TrP[key] = x;
            w.Laid += len;
            bowelTrailSL += len;
        }
    }
    private float bowelTrailSL; private int bowelPrintsSL;

    // ================================================================ things acting on them

    // (before UpdateOrgans, which empties the list of bullet marks)
    private void HitBowels(float now)
    {
        var hits = GameHooks.OrganHits;
        if (hits.Count > 0 && CameraPos(out Vector3 cam))
        {
            float e = BulletSplashK() / 1.7f;
            foreach (var mark in hits)
            {
                Vector3 d = (Vector3)mark - cam;
                float len = d.magnitude;
                if (len < 0.15f) continue;
                d = d / len;
                Bowel best = null; int at = -1; float most = len + 0.03f;
                foreach (var w in bowels)
                {
                    if (now - w.Born < 0.25f) continue;       // (the shot that opened him)
                    int i = w.R.OnLine(cam, d, most, 0.004f, out float t);
                    if (i >= 0) { best = w; at = i; most = t; }
                }
                if (best == null) continue;
                best.R.Shove(best.R.X[at], 0.10f, d * (1.6f * e) + Vector3.up * (0.6f * e));
                best.Coat = Math.Min(1f, best.Coat + 0.1f);
                // (176: it takes a few: the shotgun's pellets cut it six times in one shot)
                best.Hurt += (0.16f + 0.24f * e) * (0.7f + 0.6f * Rand());
                if (best.Hurt > 1f) { best.Hurt = 0f; CutBowel(best, at, d, "shot through", now); }
                else for (int i = 0; i < 5 && FlyBudget(); i++) Droplets.Launch(best.R.X[at], (d * 0.6f + RandomDir()) * (0.8f + 1.4f * Rand()), 0.0015f + 0.002f * Rand(), BloodDroplets.Kind.Spray, 0.08f);
            }
        }
        foreach (var at in bowelBlasts)
            for (int k = bowels.Count - 1; k >= 0; k--)
            {
                var w = bowels[k];
                if (now - w.Born < 0.25f) continue;
                int i = w.R.Closest(at, 3.5f, out float m);
                if (i < 0) continue;
                for (int j = 0; j < w.R.N; j++)
                {
                    var d = w.R.X[j] - at;
                    float l = d.magnitude;
                    w.R.O[j] -= (d / Math.Max(l, 0.05f) + Vector3.up * 0.45f) * (Math.Min(4.5f / (l + 0.5f), 7f) * GutRope.Step);
                }
                w.R.Stir();
                if (m < 0.8f) CutBowel(w, i, Vector3.up, "blown apart", now);
            }
        bowelBlasts.Clear();
    }

    // the player walking through them
    private void KickBowels(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) { bowelCamKnown = false; return; }
        var v = bowelCamKnown ? (cam - bowelCam) / dt : Vector3.zero;
        bowelCam = cam;
        if (!bowelCamKnown) { bowelCamKnown = true; return; }
        v.y = 0f;
        float speed = v.magnitude;
        if (speed < 0.5f || speed > 20f) return;
        foreach (var w in bowels)
        {
            if (w.Held != null || now < w.KickAt) continue;
            var r = w.R;
            for (int i = 0; i < r.N; i += 2)
            {
                float below = cam.y - r.X[i].y, dx = r.X[i].x - cam.x, dz = r.X[i].z - cam.z;
                if (below < 0.9f || below > 2.3f || dx * dx + dz * dz > 0.17f * 0.17f) continue;
                w.KickAt = now + 0.20f;
                r.Shove(r.X[i], 0.16f, v * (0.55f * Math.Min(speed, 4f) / speed) + Vector3.up * 0.25f);
                ChunkSound(r.X[i], 0.16f + 0.04f * Math.Min(speed, 5f), now);
                break;
            }
        }
    }

    // the mop, or the rinse's jet (wash > 0: blood comes off them)
    private void PushBowels(Vector3 at, float r, Vector3 v, float wash)
    {
        foreach (var w in bowels)
        {
            int i = w.R.Closest(at, r, out _);
            if (i < 0) continue;
            var go = Limit(v, 2.2f);
            if (go.sqrMagnitude > 0.01f)
            {
                for (int j = 0; j < w.R.N; j++)
                {
                    if ((w.R.X[j] - at).sqrMagnitude > r * r || w.R.Inside(j)) continue;
                    w.R.O[j] += (w.R.X[j] - go * GutRope.Step - w.R.O[j]) * 0.30f;
                }
                w.R.Stir();
            }
            if (wash > 0f && w.Coat > 0.06f) { w.Coat = Math.Max(0.06f, w.Coat - wash * 0.6f); w.Bleed *= 1f - 0.3f * wash; w.Dirty = true; }
        }
    }

    // ================================================================ taking hold of them (as organs and loose skin: FlowCore.Organs.Hold.cs, FlowCore.Skin.cs)

    internal static void OfferBowel(LabPlayer pl, int by, UnityEngine.Vector3 palm)
    {
        if (self == null || !OwnBowels || self.offered != null || self.skinOffered != null || pl == null) return;
        try { self.OfferRope(pl, by, palm); }
        catch (Exception e) { self.RopeFail(e); }
    }
    private void RopeFail(Exception e) { bowelErrors++; TakeRopeBack(); Plugin.L.LogWarning($"Sanguine: intestines can't be taken hold of: {(bowelErrors == 1 ? e.ToString() : e.Message)}"); }
    private void TakeRopeBack()
    {
        if (ropeOffered == null) return;
        if (ropeOffered.Go != null) UnityEngine.Object.Destroy(ropeOffered.Go);
        ropeOffered = null;
    }
    private void OfferRope(LabPlayer pl, int by, Vector3 palm)
    {
        TakeRopeBack();
        if (player == null || player.WasCollected || pl.Pointer != player.Pointer) return;
        if (by == 0 && pl.grabbed != null) return;
        Vector3 from = palm, dir = default, at = palm;
        float best = 0.055f;
        Bowel w = null; int pt = -1; BellyHole hole = null;
        if (by == 0)
        {
            var view = pl.View;
            if (view == null) return;
            from = view.transform.position; dir = view.transform.forward;
            best = LabPlayer.GrabReach is > 0.5f and < 20f ? LabPlayer.GrabReach : 3f;
        }
        foreach (var q in bowels)
        {
            if (q.Held != null) continue;
            int i = by == 0 ? q.R.OnLine(from, dir, best, 0.016f, out float d) : q.R.Closest(palm, best, out d);
            if (i < 0) continue;
            w = q; pt = i; best = d; at = q.R.X[i];
        }
        // none of it out there: into the hole for them
        if (w == null)
            foreach (var h in bellies)
            {
                if (h.T == null || h.T.WasCollected || bowels.Exists(q => q.Of == h.O && q.Tied)) continue;
                Vector3 p = h.T.TransformPoint(h.Lp), n = Unit(h.T.TransformDirection(h.Ln));
                if (by == 0)
                {
                    var to = p - from;
                    float along = Dot(to, dir), r = Math.Max(h.R, 0.03f);
                    if (along < 0.15f || along > best || (to - dir * along).sqrMagnitude > r * r || Dot(dir, n) > 0.1f) continue;
                    best = along;
                }
                else { float d = (p - palm).magnitude - h.R; if (d > best) continue; best = d; }
                hole = h; at = p;
            }
        if (w == null && hole == null) return;
        // (in front of whatever the game would take there instead: his own colliders)
        var ball = at;
        if (by == 0)
        {
            if (Rays.Cast(from, dir, out RaycastHit _, best - 0.05f, SurfacesMask())) return;
            float d = best;
            if (Rays.Cast(from + dir * 0.12f, dir, out RaycastHit first, best, ~(1 << 2))) d = Math.Min(d, first.distance + 0.12f);
            ball = from + dir * Math.Max(d - 0.04f, 0.16f);
        }
        var go = new GameObject("CarlFlowGutGrip");
        go.transform.position = ball;
        var col = new SphereCollider(go.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = by == 0 ? 0.03f : 0.05f };
        var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.7f, useGravity = false, interpolation = RigidbodyInterpolation.Interpolate };
        ropeOffered = new RopeGrip { By = by, Go = go, Rb = rb, Col = col, Off = at - ball, Last = at, W = w, Pt = w != null ? w.R.First + pt : 0, Hole = hole };
    }

    internal static void TookBowel(LabPlayer pl, int by, Rigidbody got)
    {
        if (self == null || self.ropeOffered == null) return;
        var g = self.ropeOffered;
        try
        {
            if (got == null || got.Pointer != g.Rb.Pointer)
            {
                self.bowelsMissedSL++;
                if (Settings.DebugLog.Value && self.bowelLogs++ < 80) Plugin.L.LogInfo($"Sanguine: the grab reached for his intestines but took {(got == null ? "nothing" : $"'{got.name}'")}");
                self.TakeRopeBack();
                return;
            }
            self.ropeOffered = null;
            g.Col.enabled = false;
            g.Rb.inertiaTensor = new UnityEngine.Vector3(0.002f, 0.002f, 0.002f);
            if (!self.BeginRopeGrip(g, Time.time) && g.Go != null) UnityEngine.Object.Destroy(g.Go);
        }
        catch (Exception e) { self.RopeFail(e); }
    }

    private bool BeginRopeGrip(RopeGrip g, float now)
    {
        if (g.W == null)
        {
            var h = g.Hole;
            if (h == null || h.T == null || h.B == null || h.B.WasCollected) return false;
            g.W = NewBowel(h.B, h.Id, At(h.T, h.Lp, h.Ln, MouthR(h.R)), null, h.O, 0.12f, 0.5f, "drawn out by hand", now);
            if (g.W == null) return false;
            h.Tried = Math.Max(h.Tried, h.R);
            g.Pt = g.W.R.First + g.W.R.N / 2;
        }
        if (g.W.Held != null || !bowels.Contains(g.W)) return false;
        g.W.Held = g;
        ropeGrips.Add(g);
        bowelsHeldSL++;
        g.W.R.Stir();
        GoreSound(GoreMix.Kind.Squish, g.Last, 0.4f, 1.1f + 0.1f * Rand());
        if (Settings.DebugLog.Value && bowelLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {g.W.Id}'s intestines taken hold of with {(g.By == 0 ? "the grab" : g.By == 3 ? "the gripper" : "a VR hand")}, {g.W.R.Out:0.0} m out, {(g.W.R.A.Tied ? g.W.R.A.Store : 0f):0.0} + {(g.W.R.B.Tied ? g.W.R.B.Store : 0f):0.0} m still in him");
        return true;
    }
    private void EndRopeGrip(int i)
    {
        var g = ropeGrips[i];
        ropeGrips.RemoveAt(i);
        if (g.Go != null) UnityEngine.Object.Destroy(g.Go);
        g.Go = null;
        if (g.W != null && g.W.Held == g) { g.W.Held = null; g.W.R.Hand = -1; g.W.R.Stir(); }
        if (g.By == 3 && mhMode == 6) mhMode = 0;
    }
    private Vector3? RopeJaws => mhMode == 6 ? new Vector3(sgW.x, sgW.y - SgLen[2] + 0.004f, sgW.z) : null;

    private void StepRopeGrips(float dt, float now)
    {
        for (int i = ropeGrips.Count - 1; i >= 0; i--)
        {
            var g = ropeGrips[i];
            if (g.W == null || !bowels.Contains(g.W)) { g.W = null; EndRopeGrip(i); continue; }
            Vector3 hand;
            if (g.By == 3)
            {
                if (RopeJaws is not { } jaws) { EndRopeGrip(i); continue; }
                g.Off *= MathF.Exp(-dt * 8f);
                hand = jaws + g.Off;
            }
            else
            {
                if (g.Go == null || !RopeStillHeld(g)) { EndRopeGrip(i); continue; }
                g.Off *= MathF.Exp(-dt * 2.5f);
                hand = (Vector3)g.Go.transform.position + g.Off;
            }
            if (!IsFiniteV(hand)) { EndRopeGrip(i); continue; }
            g.Last = hand;
            var r = g.W.R;
            if (g.Pt < r.First || g.Pt >= r.First + r.N) { EndRopeGrip(i); continue; }
            r.Hand = g.Pt; r.HandAt = hand;
            r.Wake();
            // wet: pulled much faster than they come, they slip out of the hand
            g.Far = r.HandOff > 0.30f ? g.Far + dt : 0f;
            if (g.Far > 0.45f) { bowelsSlippedSL++; GoreSound(GoreMix.Kind.Squish, r.X[g.Pt - r.First], 0.5f, 1.3f); EndRopeGrip(i); }
        }
    }
    private bool RopeStillHeld(RopeGrip g)
    {
        var pl = player;
        if (pl == null || pl.WasCollected) return false;
        Rigidbody held = null;
        if (g.By == 0) held = pl.grabbed;
        else { var hands = pl.VrHands; if (hands != null && g.By - 1 < hands.Length) held = hands[g.By - 1]?.Drag; }
        return held != null && held.Pointer == g.Rb.Pointer;
    }

    // the surgeon's gripper: a loop lying where its jaws close ..
    private bool JawsOnBowel(Vector3 at, float now)
    {
        if (!OwnBowels) return false;
        Bowel w = null; int pt = -1; float best = 0.05f;
        foreach (var q in bowels) { if (q.Held != null) continue; int i = q.R.Closest(at, best, out float d); if (i >= 0) { w = q; pt = i; best = d; } }
        if (w == null) return false;
        mhMode = 6;
        if (BeginRopeGrip(new RopeGrip { By = 3, W = w, Pt = w.R.First + pt, Last = w.R.X[pt], Off = w.R.X[pt] - (RopeJaws ?? at) }, now)) return true;
        mhMode = 0;
        return false;
    }
    // .. or into the opening for them
    private bool JawsIntoBelly(OpenWound o, Vector3 at, float now)
    {
        if (!OwnBowels) return false;
        var h = bellies.Find(q => q.O == o);
        if (h == null || bowels.Exists(q => q.Of == o && q.Tied)) return false;
        mhMode = 6;
        if (BeginRopeGrip(new RopeGrip { By = 3, Hole = h, Last = at, Off = h.P - (RopeJaws ?? at) }, now)) return true;
        mhMode = 0;
        return false;
    }

    // ================================================================ drawn

    private void ShowBowel(Bowel w)
    {
        if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
        int n = GutRope.Verts;
        w.Vi = new Il2CppStructArray<UnityEngine.Vector3>(n); w.Ni = new Il2CppStructArray<UnityEngine.Vector3>(n);
        w.Ui = new Il2CppStructArray<UnityEngine.Vector2>(n); w.Wi = new Il2CppStructArray<UnityEngine.Vector2>(n); w.Ti = new Il2CppStructArray<UnityEngine.Vector4>(n);
        if (bowelTris == null) { var t = GutRope.Triangles(); bowelTris = new Il2CppStructArray<int>(t.Length); for (int i = 0; i < t.Length; i++) bowelTris[i] = t[i]; }
        w.Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        w.Mesh.MarkDynamic();
        w.Go = new GameObject("CarlFlowGut");
        w.Go.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(w.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        w.Mr = new MeshRenderer(w.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = w.Mesh;
        // (as organs: once more after the holes, only in them)
        if (bowelInMat != null) { var two = new Il2CppReferenceArray<Material>(2); two[0] = bowelMat; two[1] = bowelInMat; w.Mr.sharedMaterials = two; }
        else w.Mr.sharedMaterial = bowelMat;
        w.Mr.shadowCastingMode = goreShadowsOff ? ShadowCastingMode.Off : ShadowCastingMode.On;
        w.Mr.receiveShadows = true;
        w.Mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        if (drawLayer >= 0) w.Go.layer = drawLayer;
        w.DrawAt = 0f;
    }

    // it goes on creeping a little for a while after everything else lies still
    private void Squirm(Bowel w, float now)
    {
        if (now < w.DrawAt || SquirmOf(w, now) < 0.06f || viewCam == null) { if (now >= w.LitAt) LightBowel(w, now); return; }
        var d = w.R.X[w.R.N / 2] - (Vector3)viewCam.transform.position;
        if (d.sqrMagnitude > 49f) return;
        w.Dirty = true;
        DrawBowel(w, now);
        w.DrawAt = now + 0.03f;
    }
    private static float SquirmOf(Bowel w, float now) => w.Tied && w.Alive ? 0.9f : 0.9f * MathF.Exp(-(now - w.Born) / 16f);

    private bool LightBowel(Bowel w, float now)
    {
        if (!organsStill || now < w.LitAt) return false;
        w.LitAt = now + 0.3f;
        if (!Relight(w.R.X[w.R.N / 2] + Vector3.up * 0.03f, default, ref w.Lit)) return false;
        w.Dirty = true;
        return true;
    }

    private void DrawBowel(Bowel w, float now)
    {
        LightBowel(w, now);
        if (!w.Dirty || w.Go == null) return;
        w.Dirty = false;
        var r = w.R;
        r.Bounds(out Vector3 lo, out Vector3 hi);
        var mid = (lo + hi) * 0.5f;
        r.Skin(mid, bwV, bwN, bwU, bwW, bwT, now % 500f, SquirmOf(w, now), w.Seed);
        int n = GutRope.Verts;
        if (rawArrays == 0) RawArraysOk(w.Vi);
        CopyIn(bwV, w.Vi, n); CopyIn(bwN, w.Ni, n); CopyIn(bwU, w.Ui, n); CopyIn(bwW, w.Wi, n); CopyIn(bwT, w.Ti, n);
        var m = w.Mesh;
        bool first = m.vertexCount != n;
        m.vertices = w.Vi; m.normals = w.Ni; m.uv = w.Ui; m.uv2 = w.Wi; m.tangents = w.Ti;
        if (first) { m.indexFormat = IndexFormat.UInt16; m.triangles = bowelTris; }
        m.bounds = new Bounds(Vector3.zero, (hi - lo) + new Vector3(0.08f, 0.08f, 0.08f));
        w.Go.transform.position = mid;
        bowelBlock ??= new MaterialPropertyBlock();
        var k = bowelBlock;
        k.SetVector(Id("_Organ"), new Vector4(10f, w.Seed, w.Born, w.Coat));
        k.SetVector(Id("_Organ2"), new Vector4(0f, 0f, now % 100f, 0f));
        LampBlock(k, w.Lit);
        w.Mr.SetPropertyBlock(k);
    }

    private void DropBowel(int i)
    {
        if (i < 0 || i >= bowels.Count) return;
        var w = bowels[i];
        bowels.RemoveAt(i);
        for (int k = ropeGrips.Count - 1; k >= 0; k--) if (ropeGrips[k].W == w) { ropeGrips[k].W = null; EndRopeGrip(k); }
        if (ropeOffered != null && ropeOffered.W == w) TakeRopeBack();
        if (w.Go != null) UnityEngine.Object.Destroy(w.Go);
        if (w.Mesh != null) UnityEngine.Object.Destroy(w.Mesh);
    }
    private void ClearBowels(bool newLevel)
    {
        for (int i = bowels.Count - 1; i >= 0; i--) DropBowel(i);
        TakeRopeBack();
        for (int i = ropeGrips.Count - 1; i >= 0; i--) EndRopeGrip(i);
        bowelBlasts.Clear();
        gameGuts.Clear();
        bowelCamKnown = false;
        BowelsOut = 0;
        if (!newLevel) return;
        bellies.Clear();
        bowelsGone.Clear();
    }

    private string BowelStatus()
    {
        int awake = 0; float m = 0f;
        foreach (var w in bowels) { if (!w.R.Asleep) awake++; m += w.R.Out; }
        string s = bowelMat == null ? "intestines can't run (no shader)" : bowelsBroken ? "intestines FAILED (the game's own come out)" : BowelK <= 0f ? "intestines off (the game's own)" :
            $"intestines {bowels.Count} ({m:0.0} m lying or hanging out, {awake} moving; came out {bowelsSL}, {bowelsFromGameSL} of them where the game let its own out; paid out {bowelsPaidSL:0.0} m, the longest {bowelsLongest:0.0} m; taken hold of {bowelsHeldSL}, missed {bowelsMissedSL}, " +
            $"slipped out of the hand {bowelsSlippedSL}, in hand {ropeGrips.Count}; membrane ripped {bowelsRippedSL}, cut through {bowelsCutSL}, ends torn off in him {bowelsEndsSL}; blood left where they went {bowelTrailSL:0.0} m, prints where they lay {bowelPrintsSL}; bellies open {bellies.Count}; the game's own refused {GutsRefused}, hooks {GutDoorHooks} of 4)";
        bowelsSL = bowelsFromGameSL = bowelsHeldSL = bowelsMissedSL = bowelsSlippedSL = bowelsRippedSL = bowelsCutSL = bowelsEndsSL = 0; bowelsPaidSL = bowelsLongest = 0f; GutsRefused = 0;
        return s;
    }
}
