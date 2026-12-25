using System;
using System.Collections.Generic;
using System.Threading.Tasks;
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
/// Arms and legs torn off (0.6.4, owner's pick; setting LimbTearing). A shotgun close by or an explosion does it at
/// once, rifle and pistol rounds add up (TornState.Hurt); blades keep the game's clean cut. As with heads, the game's own
/// blade cuts the limb flat where it was hit, and both flat ends then get a torn one over them (TornLimb, made on a
/// thread of its own; shown, bled on and moved by the same code as torn heads: FlowCore.Torn.cs, TornRim.Zone).
/// Or it isn't quite off: then it hangs on by a strip of skin (FleshStrap) and a few sinews, swings on it, and comes off
/// when it is pulled hard enough or shot again. The strip pulls only once it is stretched (Pull), nothing of the
/// game's knows about it: for the game the limb is off.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class TornState { public float Hurt; public int Done; }       // Done: 1 hangs by a strip, 2 off
    private sealed class LimbJob { public RagdollBody B; public HitZone Zone; public int Id; public float RestY, Hard; public Vector3 Way; public bool Hang, Burst; public string Why; public IntPtr Site; public float Beside; public bool Hand; public float HandCut; public int HandSide; public bool Quick; public float Since, NotBefore, Fling; public bool Rip, Broken; }      // (151: Since: a fall, wait till he has slowed down; Quick: burst apart by one, several at once; Fling: thrown off that fast, m/s)
    private sealed class LimbTear
    {
        public RagdollBody B; public HitZone Zone; public int Id;
        public Rigidbody Seg;                                // the limb's own body, as it was cut: P, N, Side are in its space
        public Vector3 P, N, Side, Way;                      // N: to what comes off; Side: the way out to where it hangs on
        public float Hard, Seed, Until, Born;
        public bool Alive, Hang, Parted;
        public bool Clean;                                   // cut off by a blade (the game's own cut, FlowCore.Limbs.Clean.cs): cut ends, not torn
        public bool Neck;                                    // .. through his neck: the backbone behind the middle, his windpipe in front
        public bool SpineOut;                                // (96) his head torn off with his spine pulled out (FlowCore.Spine.cs): a hole in his neck where it was
        public string Why = "its mesh was never looked at";
        public Rigidbody Stump, Off;
        // (87) the cut in each piece's own space as it was made, and the one piece's space in the other's: at his neck the game made
        // the face for the stump in another frame than the head's (or none), and it was never found ("no face of that cut in its mesh")
        public bool Rel; public Vector3 SP, SN, OP, ON; public Matrix4x4 OffToStump;
        public int Trunk;                                    // .. his trunk cut through (1 chest, 2 belly): a cut face of ours with his insides in it
        public Vector3 SecO, SecR, SecU, SecB, OffSecO, OffSecR, OffSecU, OffSecB;      // .. where his insides lie (in the stump's / the piece's own space)
        public Vector4[] Org;                                // .. heart, liver, stomach, kidneys (left, right) in that frame (m: his right, up, his back)
        public float BackSkin = -1f, FrontSkin = -1f;        // .. how far his back's / front's skin is from its middle (m; < 0 unknown)
        public long Sig;
        public Task<LimbMade> Work;
        public Transform StumpBone, OffBone;
        public Matrix4x4 StumpBind, OffBind;
        public Vector3 StumpP, StumpN, OffP, OffN;           // (in their bones' spaces)
        // (88b) the game's own faces of the cut in its cut mesh's rest space, how far out they reach, whether the game made them (not copied)
        public Vector3 FaceSP, FaceSN, FaceOP, FaceON; public float FaceSR, FaceOR; public bool FaceSReal, FaceOReal;
        public int TrimS, TrimO;                             // other faces of the same bone that trim each end
        public string OffHow;                                // (89b) where the end on what came off came from, for the log
        public Color Skin;
        public Hanging Held;
        public float Fling;                                  // (151) thrown off that fast as it comes apart (a fall that bursts him)
        public float Gap;                                    // (185) how far his joint there was drawn out as he was cut (m)
        public bool Quick, Paired;                           // .. more than one at once; its two faces found by one another, not by place
        public bool Rip; public int JointS, JointO;          // (168) pulled off him: his skin off like a sleeve, the bone out of its joint (TornLimb.Rip.cs: which end each side shows)
        public bool Lost;                                    // (186) the game's cut mesh has no bone for one of its pieces: no face of the game's will ever come
        public bool SameRest, AtJoint;                       // (187) its plane worked out in his skin's own space for both pieces; he came apart at a joint there, not cut (FlowCore.Limbs.Joints.cs)
        public bool SynthTried, Synth, Nudged;                       // (143) no face of the game's anywhere near: ours made from his skin's own section at the cut
    }
    private sealed class LimbMade { public TornHead.Part Stump, Off; public Vector3 A, Na, Ra, B, Nb, Rb; public SkinSleeve BackS, BackO; public float R, Stretch = 1f; public double Ms; public float Seen; public float BackSkin = -1f, FrontSkin = -1f, Real = 1f; }
    // a strip of skin: between two ends, or (B null) hanging loose from one
    private sealed class Strip
    {
        public Transform A, B;
        public Vector3 La, Na, Ra, Lb, Nb, Rb;               // (in A's and B's space)
        public float Rest, Seed, Born, ColorAt, DripAt;
        public FleshStrap Shape;
        public GameObject Go; public Mesh Mesh; public MeshRenderer Mr;
        public Il2CppStructArray<UnityEngine.Vector3> Nil; public Il2CppStructArray<UnityEngine.Vector4> Til;
        public Vector4[] Off;
        public Color Skin; public RagdollBody Of; public IntPtr Body; public int Id;
        public Vector3 P, V, WasP, WasN;                     // its loose tip (world); as last drawn
        public bool Drawn;
    }
    private sealed class Hanging
    {
        public Rigidbody A, B; public Transform Ta, Tb; public Vector3 La, Lb;
        public float Rest, Mass, Most, Born, Seed, R, Wide; public Strip Strip;
        public RagdollBody Of; public IntPtr Body; public int Id, Part; public string Name; public bool Alive;
    }

    private readonly Dictionary<(int, int), TornState> tornStates = new();
    private readonly List<LimbJob> limbJobs = new();
    private readonly List<LimbTear> limbTears = new();
    private readonly List<Hanging> hangings = new();
    private readonly List<Strip> strips = new();
    private bool limbsBroken;
    private int limbErrors, limbLogs, limbsOffSinceLog, limbsHungSinceLog, limbsSnappedSinceLog, limbsUncutSinceLog;
    private float limbFixedAt, limbBodiesAt, hangMost;
    private const float StripRest = 0.045f, StripWide = 0.60f;

    private static float LimbsK => Math.Clamp(Settings.Gore(Settings.LimbTearing), 0f, 3f);

    private void LimbsFail(Exception e)
    {
        limbJobs.Clear();
        limbTears.Clear();
        if (++limbErrors < 4) { Plugin.L.LogWarning($"Sanguine: torn limbs: {(limbErrors == 1 ? e.ToString() : e.Message)}"); return; }
        limbsBroken = true;
        Plugin.L.LogWarning($"Sanguine: arms and legs tearing off turned off: {e.Message}");
    }

    // ================================================================ what hits them

    // the part of an arm or a leg a wound on it counts for (a hand: the forearm it hangs on)
    private static HitZone LimbPart(RagdollBody b, HitZone z)
    {
        if (z == null) return null;
        var r = z.Region;
        if (r == BodyRegion.UpperArm || r == BodyRegion.Forearm || r == BodyRegion.Thigh || r == BodyRegion.Shin) return z;
        if (r != BodyRegion.Hand && r != BodyRegion.Foot) return null;
        var to = z.Joint != null ? z.Joint.connectedBody : null;
        var parts = b.Parts;
        if (to == null || parts == null) return null;
        for (int i = 0; i < parts.Count; i++)
        {
            var q = parts[i];
            if (q == null || q.Region != (r == BodyRegion.Hand ? BodyRegion.Forearm : BodyRegion.Shin)) continue;
            if (q.Body != null && q.Body.Pointer == to.Pointer) return q;
            int k = 0;
            for (var s = q.Piece; s != null && k < 12; s = s.Next, k++) if (s.Body != null && s.Body.Pointer == to.Pointer) return q;
        }
        return null;
    }

    private sealed class LimbHit { public HitZone Zone; public float Cc, Y; public Vector3 Way, At; }
    private readonly Dictionary<int, LimbHit> limbHits = new();

    // one look's new wounds of one body (burstBuf)
    private void LimbShot(RagdollBody b, int id, float now)
    {
        float k = LimbsK;
        if (k <= 0f || limbsBroken || tornMat == null || tornBroken || b.Pointer == OwnBody()) return;
        bool any = false;
        foreach (var w in burstBuf) any |= !w.Head && !w.Trunk;
        if (!any) return;
        bool blast = now - ExplodedAt < 0.8f && now >= ExplodedAt, shotNow = roundAt.TryGetValue(b.Pointer, out float hitAt) && now - hitAt < 0.35f && now >= hitAt;
        if (!shotNow && !blast) return;                      // (a blade, or what came off by it)
        bool pellets = now - PelletsHitAt < 0.5f && now >= PelletsHitAt;
        limbHits.Clear();
        handHits.Clear();
        foreach (var w in burstBuf)
        {
            if (w.Head || w.Trunk) continue;
            if (HandTakes(b, id, w, pellets, blast, now)) continue;      // (119: the outer part of his hand: FlowCore.Hands.cs)
            var z = LimbPart(b, w.Zone);
            if (z == null) continue;
            if (!limbHits.TryGetValue(z.Index, out var h)) limbHits[z.Index] = h = new LimbHit { Zone = z };
            h.Cc += w.Cc; h.Y += w.RestP.y * w.Cc; h.Way += w.In * w.Cc; h.At += w.P * w.Cc;
        }
        HandsHit(b, id, pellets, blast, now);
        int cuts = 0, most = blast ? (k > 1.5f ? 3 : 2) : 2;
        // a blast wounds him for several looks on end: what it may tear off is counted over all of them, and of one arm or
        // leg only one piece (cut twice within moments, the game drew the far piece standing in the air)
        if (blast) { if (blastLimbs.Id != id || now - blastLimbs.At > 2f) blastLimbs = (id, now, 0); cuts = blastLimbs.N; }
        foreach (var kv in limbHits)
        {
            var h = kv.Value;
            if (!tornStates.TryGetValue((id, kv.Key), out var st)) { if (tornStates.Count > 600) tornStates.Clear(); tornStates[(id, kv.Key)] = st = new TornState(); }
            float add = (pellets ? h.Cc / 300f : blast ? h.Cc / 160f : Math.Min(h.Cc / 340f, 0.10f + 0.04f * Rand()) + Math.Clamp((h.Cc - 60f) / 200f, 0f, 0.6f)) * k;   // (AK: ~12 hits in the same part; owner: 3-4 was far too easy)
            st.Hurt += add;
            string does = "it holds";
            var at = h.At / h.Cc;
            if (st.Done == 1)
            {
                // (it hangs on by a strip: a hit close to that, or a hard one anywhere on it, and it is off)
                foreach (var q in hangings)
                {
                    if (q.Id != id || q.Part != kv.Key || q.Ta == null) continue;
                    if (add < 0.45f && ((Vector3)q.Ta.TransformPoint(q.La) - at).magnitude > 0.09f) continue;
                    Snap(q, Unit(h.Way) * Math.Min(2f, 0.6f + add), now, "shot off");
                    does = "it comes off";
                    break;
                }
            }
            else if (st.Done == 0 && (cuts >= most || LimbBusy(id, HumanoidTissue.ChainOf(h.Zone), now))) { st.Hurt = Math.Min(st.Hurt, 0.92f); does = "it holds (another just went)"; }
            else if (st.Done == 0)
            {
                bool goes = st.Hurt >= 1f, hang = goes ? Rand() < (pellets || blast ? (st.Hurt < 1.7f ? 0.50f : 0.15f) : 0.65f) : st.Hurt >= 0.9f && Rand() < 0.30f;
                if (goes || hang)
                {
                    st.Done = hang ? 1 : 2;
                    cuts++;
                    if (blast) blastLimbs.N = cuts;
                    limbCutAt[(id, HumanoidTissue.ChainOf(h.Zone))] = now;
                    limbJobs.Add(new LimbJob { B = b, Zone = h.Zone, Id = id, RestY = h.Y / h.Cc, Way = h.Way.sqrMagnitude > 1e-6f ? Unit(h.Way) : RandomDir(), Hard = Math.Clamp(h.Cc / 170f, 0.5f, 1.6f), Hang = hang, Burst = pellets || blast, Why = pellets ? "a shotgun" : blast ? "an explosion" : "bullets" });
                    does = hang ? "it is torn off but for a strip" : "it is torn off";
                }
            }
            else does = "already off";
            if (Settings.DebugLog.Value && limbLogs < 160) { limbLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {h.Zone.name} hit: {h.Cc:0.#} cc{(pellets ? ", pellets" : blast ? ", a blast" : "")}; at {st.Hurt * 100f:0}% of coming off -> {does}"); }
        }
    }

    private (int Id, float At, int N) blastLimbs;
    private readonly Dictionary<(int, int), float> limbCutAt = new();
    private bool LimbBusy(int id, int chain, float now) => limbCutAt.TryGetValue((id, chain), out float at) && now - at < 1.5f && now >= at;

    // ================================================================ the cut

    private static bool HingeOf(HitZone z, out Vector3 at)
    {
        at = default;
        var j = z.Joint;
        if (j == null || j.WasCollected) return false;
        at = j.transform.TransformPoint(j.anchor);
        return IsFiniteV(at);
    }

    private void CutLimb(LimbJob j, float now)
    {
        var b = j.B;
        var z = j.Zone;
        if (b == null || b.WasCollected || z == null || z.WasCollected || z.Body == null) return;
        var t = HumanoidTissue.Of(b);
        if (t == null) return;
        int chain = HumanoidTissue.ChainOf(z);
        var region = z.Region;
        // between its two joints, not right at either (in the game's rest space a limb stands along Y)
        float mid = ((Vector3)t.RestPoint(z, z.Body.worldCenterOfMass)).y, y0 = float.NaN, y1 = float.NaN;
        if (HingeOf(z, out Vector3 near)) y0 = ((Vector3)t.RestPoint(z, near)).y;
        var next = region == BodyRegion.UpperArm ? BodyRegion.Forearm : region == BodyRegion.Forearm ? BodyRegion.Hand : region == BodyRegion.Thigh ? BodyRegion.Shin : BodyRegion.Foot;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var q = parts[i];
            if (q == null || q.Region != next || HumanoidTissue.ChainOf(q) != chain || !HingeOf(q, out Vector3 far)) continue;
            float y = ((Vector3)t.RestPoint(z, far)).y;
            if (MathF.Abs(y - mid) < 0.45f) y1 = y;
        }
        if (float.IsNaN(y0)) y0 = float.IsNaN(y1) ? mid + 0.15f : 2f * mid - y1;
        if (float.IsNaN(y1)) y1 = 2f * mid - y0;
        float dir = y1 >= y0 ? 1f : -1f, len = MathF.Abs(y1 - y0), a0 = region == BodyRegion.UpperArm ? 0.075f : region == BodyRegion.Thigh ? 0.10f : 0.045f, a1 = 0.045f;
        if (j.Rip) { a0 = region == BodyRegion.UpperArm ? 0.045f : region == BodyRegion.Thigh ? 0.065f : 0.020f; a1 = 0.018f; }      // (168: as near its joint as his skin allows)
        float on = (j.RestY - y0) * dir;
        on = len > a0 + a1 + 0.02f ? Math.Clamp(on, a0, len - a1) : len * 0.5f;
        if (j.Beside > 0f) on += on > len * 0.5f ? -j.Beside : j.Beside;      // (it is broken right there: cut whole limb beside it)
        float cut = y0 + dir * on;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, cut);
        Vector3 c = HumanoidTissue.FromRest60(z, new Vector3(ax.x, cut, ax.y)), c2 = HumanoidTissue.FromRest60(z, new Vector3(ax.x, cut + dir * 0.05f, ax.y));
        Vector3 along = c2 - c, com = z.Body.worldCenterOfMass;
        if (along.magnitude < 0.035f || along.magnitude > 0.07f)
        {
            // (it is in two there already, and the two have moved apart: along the near one)
            c2 = HumanoidTissue.FromRest60(z, new Vector3(ax.x, cut - dir * 0.05f, ax.y));
            along = c - c2;
        }
        if (!IsFiniteV(c) || !IsFiniteV(along) || along.magnitude < 0.035f || along.magnitude > 0.07f || (c - com).magnitude > 0.45f)
        {
            limbsUncutSinceLog++;
            CutFailed(j);
            if (Settings.DebugLog.Value && limbLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {j.Id}'s {z.name} can't be torn: no place found on it ({along.magnitude * 100f:0.0} cm for 5, {(c - com).magnitude * 100f:0} cm from its middle; rest {mid:0.00}, from {y0:0.00} to {y1:0.00}, cut at {cut:0.00})");
            return;
        }
        var n = Unit(Unit(along) + RandomDir() * 0.20f);
        var move = j.Way - n * Dot(j.Way, n);
        if (move.sqrMagnitude < 0.02f) move = Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right);
        var seg = z.SegmentBodyAt(c);
        if (seg == null) seg = z.Body;
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        // it hangs on at the far side, as the shot came
        var side = Unit(Unit(move) + Cross(n, Unit(move)) * (1.4f * (Rand() - 0.5f)));
        var frame = seg.transform;
        var tear = new LimbTear
        {
            B = b, Zone = z, Id = j.Id, Seg = seg, P = frame.InverseTransformPoint(c), N = Unit(frame.InverseTransformDirection(n)), Side = Unit(frame.InverseTransformDirection(side)), Way = j.Way,
            Hard = j.Hard, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + (j.Quick ? 3f : 1.5f), Alive = alive, Hang = j.Hang, Fling = j.Fling, Quick = j.Quick || j.Rip, Rip = j.Rip
        };
        if (j.Rip && !j.Broken)
        {
            bool upper = region == BodyRegion.UpperArm || region == BodyRegion.Thigh, atTop = on < a0 + 0.02f, atEnd = !atTop && on > len - a1 - 0.02f;
            (tear.JointS, tear.JointO) = upper && atTop ? (2, 1) : (upper && atEnd) || (!upper && atTop) ? (3, 4) : atEnd ? (5, 5) : (0, 0);
        }
        string words = "";
        SlicesNow(b);
        // (the game cuts whatever its blade passes on the way in, not only that part: a 32 cm blade swept in from the side the shot came
        // from cut into his hip when an arm hanging down was torn off near the elbow or wrist (owner, 87). So it is as wide as the limb,
        // and comes in from the side away from the rest of him)
        float thick = LimbThickness(t, chain, cut, ax, region), half = Math.Clamp(1.2f * thick + 0.008f, 0.035f, 0.11f);
        var inWay = BladeWayIn(b, z, c, n, move, out string from);
        int made = Chop(b, seg, c, n, inWay, half, true, false, ref words, thick + 0.006f);
        if (Settings.DebugLog.Value && limbLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {j.Id}'s {z.name} torn {(j.Hang ? "off but for a strip" : "off")} by {j.Why}: {on * 100f:0} cm down its {len * 100f:0}, cut by the game: {words} (blade {half * 200f:0} cm wide for a limb {thick * 100f:0.0} cm round, coming in {from})");
        if (made > 0) NoteCut(j.Id, chain, cut); else CutFailed(j);
        if (made <= 0) { limbsUncutSinceLog++; if (tornStates.TryGetValue((j.Id, z.Index), out var st)) { st.Done = 0; st.Hurt = 0.4f; } return; }
        // (151) where the game really cut: on a limb still moving fast its blade lands where that was a physics step before (a fall at 39 m/s:
        // 14 cm off, 30 degrees round), and neither our ends nor what hides the game's were found there
        if (NewCutPlane(b, c, n, out Vector3 cp, out Vector3 cn))
        {
            float offBy = (c - cp).magnitude, turnBy = MathF.Acos(Math.Clamp(Dot(cn, n), -1f, 1f)) * 57.3f;
            if (offBy > 0.012f || turnBy > 4f)
            {
                planesMovedSinceLog++;
                if (Settings.DebugLog.Value && limbLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {j.Id}'s {z.name}: the game cut it {offBy * 100f:0.0} cm and {turnBy:0} degrees off where it was told to: taken from its own cut");
            }
            c = cp; n = cn;
            tear.P = frame.InverseTransformPoint(c); tear.N = Unit(frame.InverseTransformDirection(n));
        }
        if (j.Hang) limbsHungSinceLog++; else limbsOffSinceLog++;
        if (Settings.GoreOn) limbTears.Add(tear);              // (183: gore off: a machine's cut with the game's own ends)
        WatchStretch(b, j.Id, z.name, c, now);
        DropOpens(j.Id, z.Index);
        DropCrushes(j.Id, t, z.Index);
        WatchLoose(b, j.Id, now);

        // blood and bits, mostly on the way the shot went
        float size = region == BodyRegion.Thigh ? 1.4f : region == BodyRegion.Forearm ? 0.75f : 1f;
        HeadBlood(c, j.Rip ? n : Unit(j.Way + n * 0.3f), j.Burst ? 0.8f : 0.5f, (int)((j.Burst ? 46f : 26f) * size), now);
        GoreSound(ShotNow(b, now) ? GoreMix.Kind.Blast : GoreMix.Kind.Burst, c, j.Burst ? 1f : 0.75f, 1.10f);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
        {
            int bits = (int)((j.Burst ? 9f : 4f) * size * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)));
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            for (int i = 0; i < bits; i++)
            {
                var v = Unit(j.Way * 0.7f + RandomDir()) * ((0.4f + 1.5f * Rand()) * far);
                v.y += 0.5f * Rand() * far;
                Throw(c + RandomDir() * 0.02f, v, (0.006f + 0.008f * Rand()) * MathF.Sqrt(size), i % 4 == 3 ? (byte)2 : (byte)0, b.Pointer, j.Id, now);
            }
        }
        NoteBleeding(c);
    }

    // How far his skin is from the limb's axis there at most (the game's own skin model), else a guess by the part.
    private static float LimbThickness(HumanoidTissue t, int chain, float y, Vector2 ax, BodyRegion region)
    {
        float most = 0f;
        for (int a = 0; a < 8; a++)
        {
            float c = MathF.Cos(a * 0.7853982f), s = MathF.Sin(a * 0.7853982f), r = -1f;
            try { r = t.RestRadius47(chain, new Vector3(ax.x + c * 0.05f, y, ax.y + s * 0.05f)); } catch { }
            if (r > 0.012f && r < 0.14f) most = Math.Max(most, r);
        }
        return most > 0f ? most : region == BodyRegion.Thigh ? 0.075f : region == BodyRegion.UpperArm ? 0.05f : 0.042f;
    }

    // Which way the game's blade is to travel (in the cut's plane) so it comes in from the side away from the rest of him:
    // towards the middle of his trunk (or of what lies nearest beside the limb), else as the shot went.
    private static Vector3 BladeWayIn(RagdollBody b, HitZone z, Vector3 c, Vector3 n, Vector3 shot, out string from)
    {
        Vector3 Flat(Vector3 v) => v - n * Dot(v, n);
        Vector3 best = default; float bestD = float.MaxValue;
        var parts = b.Parts;
        int chain = HumanoidTissue.ChainOf(z);
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var q = parts[i];
            try
            {
                if (q == null || q.Body == null || HumanoidTissue.ChainOf(q) == chain) continue;
                var p = q.Body.worldCenterOfMass;
                var d = Flat(p - c);
                // (what lies beside the limb, within reach of its cut: the blade must not start on that side)
                float dist = d.magnitude, off = MathF.Abs(Dot(p - c, n));
                if (dist < 0.03f || off > 0.25f || dist > 0.45f) continue;
                if (dist < bestD) { bestD = dist; best = d; }
            }
            catch { }
        }
        if (bestD < float.MaxValue) { from = $"away from his {NearestName(b, c, n, chain)} ({bestD * 100f:0} cm beside it)"; return Unit(best); }
        var w = Flat(shot);
        from = "as the shot went";
        return w.sqrMagnitude > 1e-4f ? Unit(w) : Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
    }
    private static string NearestName(RagdollBody b, Vector3 c, Vector3 n, int chain)
    {
        string name = "body"; float bestD = float.MaxValue;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            try
            {
                var q = parts[i];
                if (q == null || q.Body == null || HumanoidTissue.ChainOf(q) == chain) continue;
                var p = q.Body.worldCenterOfMass; var d = (p - c) - n * Dot(p - c, n);
                if (d.magnitude < 0.03f || MathF.Abs(Dot(p - c, n)) > 0.25f || d.magnitude > 0.45f) continue;
                if (d.magnitude < bestD) { bestD = d.magnitude; name = q.name; }
            }
            catch { }
        }
        return name;
    }

    // ================================================================ its torn ends

    private void StepLimbTear(int i, float now)
    {
        var t = limbTears[i];
        bool there = t.B != null && !t.B.WasCollected && t.Seg != null && !t.Seg.WasCollected && t.Zone != null && !t.Zone.WasCollected;
        if (!there) { limbTears.RemoveAt(i); return; }
        if (!t.Parted)
        {
            Vector3 p = t.Seg.transform.TransformPoint(t.P), n = Unit(t.Seg.transform.TransformDirection(t.N));
            Rigidbody a = PieceFor(t.Zone, p, n, p - n * 0.04f), d = PieceFor(t.Zone, p, n * -1f, p + n * 0.04f);
            if (a != null && d != null && a.Pointer != d.Pointer)
            {
                t.Parted = true;
                t.Sig = 0;                                   // (its mesh looked at again: before, it was still one piece)
                t.Stump = a;
                t.Off = d;
                PiecesAtCut(t, p, n);
                Part(t, p, n, now);
            }
        }
        if (t.Work == null)
        {
            // (143, owner: the grinder's cuts "just put a clean cut there and appear hollow": after its first bite the game's cut mesh held
            // no face at all ("0 cut faces within 25 cm"), so nothing of ours was made and nothing of the game's drew there either.
            // Near the end of the wait, with no face of the game's anywhere near, the end is made from his skin cut across at our plane)
            // (143) the grinder's body: after its first bite the game never built its cut mesh again (161 points, no faces, "to be made again
            // False"), so neither our ends nor a burst head's face were ever found ("the top of the head comes off"). Asked once, 0.25 s on
            if (t.Parted && !t.Nudged && now - t.Born > 0.25f) { t.Nudged = true; NudgeCutMesh(t.B); }
            // (177, owner: "cutting him in half has a variety of things that happen": his halves got whichever of six ways of finding the game's
            // face worked that time, some of them half a face, some half a second late. Now both always get the same: his own skin cut across
            // at the plane he was cut at, at once; the game's faces only if that can't be had)
            if (t.Parted && t.Trunk > 0 && !t.SynthTried)
            {
                t.Sig = 0;
                FindLimbEnds(t, now, true);
                if (t.Work != null)
                {
                    t.SynthTried = true;
                    trunkEndsOursSL++;
                    if (!t.Clean || !t.Work.Wait(EndsWaitMs)) return;
                }
                else if (now - t.Born < 0.4f) return;
                else t.Sig = 0;
            }
            if (t.Work == null && t.Parted && !t.SynthTried && (now > t.Until - 0.6f || ((t.Quick || t.Trunk > 0) && now - t.Born > 0.55f) || (t.Lost && now - t.Born > 0.15f)))      // (158: several cuts in one moment, a blast or the train: the game's own flat end stood there for a second and more)
            {
                t.SynthTried = true;
                t.Sig = 0;
                FindLimbEnds(t, now, true);
                if (t.Work != null) return;
            }
            if (t.Work == null && now > t.Until)
            {
                limbTears.RemoveAt(i);
                tornLostSinceLog++;
                if (t.Held != null) Snap(t.Held, default, now, "came off (no strip to hang by)");
                if (Settings.DebugLog.Value && limbLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {t.Id}'s {t.Zone.name} keeps the game's own end: {(t.Parted ? "no face of that cut in its mesh" : "it is still in one piece")}; {t.Why}");
                return;
            }
            if (t.Work == null) { long from = TookFrom(); FindLimbEnds(t, now); Took("cut faces looked for", from); }
            // (176: a blade's cut: waited for, ~10-20 ms once a cut, so it never stands there with the game's flat faces)
            if (t.Work == null || !t.Clean) return;
            long w0 = TookFrom();
            bool done = t.Work.Wait(EndsWaitMs);
            Took("cut ends waited for", w0);
            endsWaitedSL++;
            endsWaitMost = Math.Max(endsWaitMost, (float)((System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            if (!done) return;
        }
        if (!t.Work.IsCompleted) return;
        limbTears.RemoveAt(i);
        if (t.Work.IsFaulted) throw t.Work.Exception?.InnerException ?? t.Work.Exception;
        var m = t.Work.Result;
        if (t.StumpBone == null) return;
        t.BackSkin = m.BackSkin; t.FrontSkin = m.FrontSkin;
        TornRim rS = null, rO = null;
        if (m.Stump != null) { rS = LimbRim(t, m.Stump, t.StumpBone, t.StumpBind, t.StumpP, t.StumpN, t.Alive ? 6 : 0, now, false, m.BackS); tornSinceLog++; }
        if (m.Off != null && t.OffBone != null) { rO = LimbRim(t, m.Off, t.OffBone, t.OffBind, t.OffP, t.OffN, 0, now, true, m.BackO); tornSinceLog++; }
        if (t.Neck && t.Rel && rO != null) EndMoved(t);                                              // (185: his spine and strings start at the end, wherever it is)
        DropRipLinesOf(t.Id, t.Trunk > 0 ? 2 : t.Neck ? 1 : 0, HumanoidTissue.ChainOf(t.Zone));      // (168: the tears round it while it was pulled)
        // (88b) the game's own gore there taken away from under them (FlowCore.Limbs.Hide.cs)
        var cS = AddCover(t, rS, t.FaceSP, t.FaceSN, t.FaceSR, t.FaceSReal, t.StumpBind);
        var cO = AddCover(t, rO, t.FaceOP, t.FaceON, t.FaceOR, t.FaceOReal, t.OffBind);
        if (cS != null && cO != null) { cS.Partner = cO; cO.Partner = cS; }
        // (88: his trunk cut in two: where both ends are a second later, for the log)
        if (t.Trunk > 0 && Settings.DebugLog.Value) endsToSay.Add((rS, rO, t.Stump, t.Off, now + 1.2f, t.Id));
        if (t.Held != null && m.R > 0f && t.OffBone != null && hangings.Contains(t.Held))
        {
            // where it hangs on, exactly: the strip grows out from under the skin of both
            var h = t.Held;
            h.Ta = t.StumpBone; h.Tb = t.OffBone;
            h.La = m.A; h.Lb = m.B;
            h.R = m.R; h.Wide = m.R * StripWide;
            h.Strip = MakeStrip(t.StumpBone, t.OffBone, m.A - m.Na * 0.008f - m.Ra * 0.0026f, m.Na, m.Ra, m.B + m.Nb * 0.008f - m.Rb * 0.0026f, m.Nb, m.Rb, h.Wide, h.R, h.Rest, t.Seed, false, t.B, t.Skin, now);
            // and some sinew beside it, farther in
            float k = StrandK;
            if (k > 0f && strands.Count < MaxStrands - 4)
            {
                var back = new Pose3(t.OffBind * t.StumpBind.inverse);
                for (int q = 0; q < 3; q++)
                {
                    var at = m.A - m.Ra * (m.R * (0.25f + 0.45f * Rand())) + Unit(Cross(m.Na, m.Ra)) * (m.R * 0.8f * (Rand() - 0.5f));
                    AddStrand(t.StumpBone, at - m.Na * 0.004f, t.OffBone, back.Point(at) + m.Nb * 0.004f, 0.0014f + 0.0016f * Rand(), 0.10f + 0.08f * Rand(), now + 9999f, 0, 0f, 0.5f, now);
                }
            }
        }
        if (Settings.DebugLog.Value && limbLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {t.Id}'s {t.Zone.name}: torn ends {(m.Stump != null ? $"of {m.Stump.P.Count}" : "NOT made")} and {(m.Off != null ? $"{m.Off.P.Count} points" : "none on what came off")}, {m.R * 100f:0.0} cm thick{(t.Clean ? ", cut clean" : "")}{(t.Neck ? " through his neck" : "")}{(m.Stretch > 2.4f && !t.Neck ? $", lengthwise ({m.Stretch:0.0}x as long as wide)" : "")}, its skin known {m.Seen * 100f:0}%, {m.Stump?.T.Count / 3 ?? 0} and {m.Off?.T.Count / 3 ?? 0} triangles (trimmed by {t.TrimS} and {t.TrimO} other faces; the game's faces {(t.FaceSReal ? "" : "NOT ")}there and {(t.FaceOReal ? "" : "NOT ")}there, {t.FaceSR * 100f:0} and {t.FaceOR * 100f:0} cm out; the end on what came off: {t.OffHow}), worked out in {m.Ms:0} ms beside the game, shown {(now - t.Born) * 1000f:0} ms after the cut{(t.Held != null ? $"; hangs by a strip ({(h1(t) ? "still" : "gone already")})" : "")}");
        bool h1(LimbTear q) => hangings.Contains(q.Held);
    }

    // it just came apart: it flies, or stays on by a strip
    private void Part(LimbTear t, Vector3 p, Vector3 n, float now)
    {
        if (t.Rip)
        {
            // (168: held by its last strings, parting slowly)
            HoldRip(t.Stump, t.Off, p, n, Math.Clamp(t.Zone.BuiltRadius * (t.JointS == 5 ? 0.7f : 0.9f), 0.022f, 0.075f), t.Hard, t.Id, t.Zone.name, false, now);
            return;
        }
        if (!t.Hang)
        {
            t.Off.AddForce((t.Way * (0.9f + 1.1f * Rand()) + n * 0.5f + Vector3.up * (0.4f + 0.5f * Rand())) * t.Hard, ForceMode.VelocityChange);
            t.Off.AddTorque(RandomDir() * (5f * t.Hard), ForceMode.VelocityChange);
            if (t.Fling > 0f) t.Off.AddForce(Unit(t.Way) * t.Fling, ForceMode.VelocityChange);
            return;
        }
        float r = Math.Clamp(t.Zone.BuiltRadius, 0.030f, 0.085f);
        Vector3 side = Unit(t.Seg.transform.TransformDirection(t.Side)), at = p + side * r;
        var h = new Hanging
        {
            A = t.Stump, B = t.Off, Ta = t.Stump.transform, Tb = t.Off.transform, La = t.Stump.transform.InverseTransformPoint(at), Lb = t.Off.transform.InverseTransformPoint(at),
            Rest = StripRest * Math.Clamp(r / 0.05f, 0.8f, 1.3f), Born = now, Seed = t.Seed, R = r, Wide = r * StripWide, Of = t.B, Body = t.B.Pointer, Id = t.Id, Part = t.Zone.Index, Name = t.Zone.name, Alive = t.Alive
        };
        // (all that hangs on it: the hand too)
        h.Mass = t.Off.mass;
        var with = new HashSet<IntPtr> { t.Off.Pointer };
        var parts = t.B.Parts;
        for (int go = 0; go < 3; go++)
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var q = parts[i];
                if (q == null || q.Body == null || with.Contains(q.Body.Pointer)) continue;
                var to = q.Joint != null && !q.Joint.WasCollected ? q.Joint.connectedBody : null;
                if (to == null || !with.Contains(to.Pointer) || q.Body.Pointer == t.Stump.Pointer) continue;
                with.Add(q.Body.Pointer);
                h.Mass += q.Body.mass;
            }
        // it carries its own weight some ten times over
        h.Most = Math.Clamp(h.Mass * 9.81f * 11f, 160f, 900f);
        t.Held = h;
        hangings.Add(h);
        t.Off.AddForce((t.Way * 0.6f + RandomDir() * 0.2f) * t.Hard, ForceMode.VelocityChange);
    }

    private int facesCopiedSinceLog, facesOfOursSinceLog, cutMeshNudgesSinceLog;
    private int trunkEndsOursSL;
    private static void NudgeCutMeshOf(RagdollBody b) { var cb = HumanoidCut.Of(b); if (cb != null && !cb.SkinStale) cb.SkinStale = true; }
    private void NudgeCutMesh(RagdollBody b)
    {
        try { if (b != null && !b.WasCollected) { NudgeCutMeshOf(b); cutMeshNudgesSinceLog++; } } catch { }
    }
    // (143) his skin cut across by the plane (p, n), as seen from p: going out every way, the first skin met; a fan of triangles over it
    // (facing n), as the game's own face would be. False if his skin doesn't go round p there.
    // (160: far = how far out his skin may be: 16 cm is a limb or his neck; his trunk is wider, and a waist torn through never got its ends)
    private static bool Section(List<Vector3> tri, Vector3 p, Vector3 n, List<Vector3> face, float far = 0.16f)
    {
        if (SectionAt(tri, p, n, face, far, out Vector3 mid)) return true;
        // (187: the place he was asked to be cut at may lie outside him: once more from the middle of what the plane cuts there)
        return (mid - p).magnitude > 0.004f && SectionAt(tri, mid, n, face, far, out _);
    }
    private static bool SectionAt(List<Vector3> tri, Vector3 p, Vector3 n, List<Vector3> face, float far, out Vector3 mid)
    {
        mid = p; float msum = 0f; Vector3 ms = default;
        Vector3 u = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right)), v = Cross(n, u);
        var segs = new List<(Vector2 A, Vector2 B)>();
        var q = new Vector3[3];
        for (int i = 0; i + 2 < tri.Count; i += 3)
        {
            float d0 = Dot(tri[i] - p, n), d1 = Dot(tri[i + 1] - p, n), d2 = Dot(tri[i + 2] - p, n);
            int k = 0;
            if ((d0 < 0f) != (d1 < 0f)) q[k++] = tri[i] + (tri[i + 1] - tri[i]) * (d0 / (d0 - d1));
            if ((d1 < 0f) != (d2 < 0f)) q[k++] = tri[i + 1] + (tri[i + 2] - tri[i + 1]) * (d1 / (d1 - d2));
            if (k < 3 && (d2 < 0f) != (d0 < 0f)) q[k++] = tri[i + 2] + (tri[i] - tri[i + 2]) * (d2 / (d2 - d0));
            if (k < 2) continue;
            Vector3 a0 = q[0] - p, b0 = q[1] - p;
            if (a0.magnitude > far && b0.magnitude > far) continue;
            float ml = (b0 - a0).magnitude; ms += (a0 + b0) * (0.5f * ml); msum += ml;
            segs.Add((new Vector2(Dot(a0, u), Dot(a0, v)), new Vector2(Dot(b0, u), Dot(b0, v))));
        }
        if (msum > 1e-6f) mid = p + ms / msum;
        const int Ways = 128;                                // (155: 32, and 0.5 % inside: a hair's breadth of a gap all round it, bench TempNeck)
        var r = new float[Ways];
        int miss = 0;
        for (int w = 0; w < Ways; w++)
        {
            float ang = w * (MathF.PI * 2f / Ways);
            float dx = MathF.Cos(ang), dy = MathF.Sin(ang), best = far;
            foreach (var sg in segs)
            {
                float ex = sg.B.x - sg.A.x, ey = sg.B.y - sg.A.y, den = dx * ey - dy * ex;
                if (MathF.Abs(den) < 1e-9f) continue;
                float tt = (sg.A.x * ey - sg.A.y * ex) / den, ss = (sg.A.x * dy - sg.A.y * dx) / den;
                if (tt > 0.004f && ss >= 0f && ss <= 1f && tt < best) best = tt;
            }
            if (best >= far) { r[w] = -1f; miss++; } else r[w] = best;
        }
        if (miss > Ways / 4) return false;
        for (int w = 0; w < Ways; w++)
            if (r[w] < 0f)
            {
                float a = -1f, b = -1f;
                for (int s = 1; s < Ways && (a < 0f || b < 0f); s++) { if (a < 0f && r[(w - s + Ways) % Ways] >= 0f) a = r[(w - s + Ways) % Ways]; if (b < 0f && r[(w + s) % Ways] >= 0f) b = r[(w + s) % Ways]; }
                r[w] = 0.5f * (Math.Max(a, 0f) + Math.Max(b, 0f));
            }
        var ring = new Vector3[Ways];
        Vector3 c = default;
        for (int w = 0; w < Ways; w++) { float ang = w * (MathF.PI * 2f / Ways); ring[w] = p + (u * MathF.Cos(ang) + v * MathF.Sin(ang)) * r[w]; c += ring[w]; }
        c = c / Ways;
        face.Clear();
        for (int w = 0; w < Ways; w++) { face.Add(c); face.Add(ring[w]); face.Add(ring[(w + 1) % Ways]); }       // (u x v = n: turning u to v faces n)
        return true;
    }
    // how far along a ray from p the nearest of these triangles is (m; -1 none within 0.45 m)
    private static float ToSkin(List<Vector3> tri, Vector3 p, Vector3 d)
    {
        float best = 0.45f;
        bool any = false;
        for (int i = 0; i + 2 < tri.Count; i += 3)
        {
            Vector3 a = tri[i], e1 = tri[i + 1] - a, e2 = tri[i + 2] - a, h = Cross(d, e2);
            float det = Dot(e1, h);
            if (MathF.Abs(det) < 1e-9f) continue;
            float f = 1f / det;
            Vector3 s = p - a;
            float u = f * Dot(s, h);
            if (u < 0f || u > 1f) continue;
            var q = Cross(s, e1);
            float v = f * Dot(d, q);
            if (v < 0f || u + v > 1f) continue;
            float k = f * Dot(e2, q);
            if (k > 0.004f && k < best) { best = k; any = true; }
        }
        return any ? best : -1f;
    }
    // (87) a cut's plane kept in a piece's space (lp, ln) as it is in the game's rest space, through that piece's bone
    private static void PlaneIn(Transform bone, Matrix4x4 bind, Transform piece, Vector3 lp, Vector3 ln, out Vector3 p, out Vector3 n)
    {
        var back = bind.inverse;
        Vector3 w = piece.TransformPoint(lp), wn = piece.TransformDirection(ln);
        p = back.MultiplyPoint3x4(bone.InverseTransformPoint(w));
        n = Unit(back.MultiplyVector(bone.InverseTransformDirection(wn)));
    }
    // a cut face of one piece (in the game's rest space through its bone) put where the other piece's face is, turned over: from
    // the one's rest space to its bone, to the other piece's space as they lay when cut (rel), to the other's rest space
    private static CutFace FaceOnto(CutFace f, Matrix4x4 fromBind, Matrix4x4 rel, Matrix4x4 toBind, int toBone)
    {
        var m = toBind.inverse * rel * fromBind;
        var q = new CutFace { Bone = toBone, Area = f.Area };
        foreach (var x in f.T) q.T.Add(m.MultiplyPoint3x4(x));
        q.N = (Vector3)m.MultiplyVector(f.N) * -1f;
        q.Sum = (Vector3)m.MultiplyPoint3x4(f.Sum / f.Area) * f.Area;
        return q;
    }

    // the flat faces of one part of the game's cut mesh near `room`, by the bone that carries them and the way they face
    private static void SortFaces(Mesh mesh, int s, Vector3[] verts, Vector3[] norms, BoneW[] weights, Vector3 room, float reach, List<CutFace> faces)
    {
        var tris = ReadTris(mesh, s);
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            int ia = tris[i], ib = tris[i + 1], ic = tris[i + 2];
            Vector3 p0 = verts[ia], p1 = verts[ib], p2 = verts[ic];
            if (((p0 + p1 + p2) / 3f - room).sqrMagnitude > reach * reach) continue;
            var n = Cross(p1 - p0, p2 - p0);
            float two = n.magnitude;
            if (two < 1e-9f) continue;
            n /= two;
            if (Dot(n, norms[ia]) < 0f) n = n * -1f;
            int bone = weights[ia].I0;
            CutFace f = null;
            foreach (var q in faces)
                if (q.Bone == bone && Dot(q.N, n) > 0.9f * q.N.magnitude && MathF.Abs(Dot(q.Sum / q.Area - p0, q.N)) < 0.012f * q.N.magnitude) { f = q; break; }
            if (f == null) faces.Add(f = new CutFace { Bone = bone });
            f.N += n * two;                                          // (sums, weighed by area)
            f.Sum += (p0 + p1 + p2) * (two / 3f);
            f.Area += two;
            f.T.Add(p0); f.T.Add(p1); f.T.Add(p2);
        }
    }

    // (151) A fall: what comes off him is cut once he has slowed down (at most a third of a second later)
    private static bool StillFast(Rigidbody rb, float since, float now, float most = 0.35f)
    {
        if (now - since > most || now < since || rb == null || rb.WasCollected) return false;
        Vector3 v = rb.linearVelocity;
        return IsFiniteV(v) && v.magnitude > 4.5f;
    }

    // (151) the cuts the game has on him now, and the plane of the one it just made nearest where it was asked to (n kept the same way round)
    private readonly HashSet<int> slicesWere = new();
    private int planesMovedSinceLog, facesPairedSinceLog;
    private void SlicesNow(RagdollBody b)
    {
        slicesWere.Clear();
        var l = HumanoidCut.Of(b)?.Slices;
        for (int i = 0; l != null && i < l.Count; i++) if (l[i] != null) slicesWere.Add(l[i].Id);
    }
    private bool NewCutPlane(RagdollBody b, Vector3 p, Vector3 n, out Vector3 sp, out Vector3 sn)
    {
        sp = p; sn = n;
        bool any = false;
        float least = 0.30f;
        try
        {
            var l = HumanoidCut.Of(b)?.Slices;
            for (int i = 0; l != null && i < l.Count; i++)
            {
                var c = l[i];
                if (c == null || slicesWere.Contains(c.Id) || c.Part == null) continue;
                SlicePlane(c, c.Part, out Vector3 q, out Vector3 m);
                if (!IsFiniteV(q) || !IsFiniteV(m)) continue;
                float same = Dot(m, n);
                if (MathF.Abs(same) < 0.55f) continue;
                if (same < 0f) m = m * -1f;
                // (its point may lie anywhere on the plane: the place on it nearest where we asked)
                var on = p - m * Dot(p - q, m);
                float off = (on - p).magnitude;
                if (off >= least || (q - p).magnitude > 0.5f) continue;
                least = off; sp = on; sn = m; any = true;
            }
        }
        catch { any = false; sp = p; sn = n; }
        return any;
    }
    // two of the game's cut faces that lie on one another and face apart: one on the piece that stays, one on what came off
    private static bool PairedFaces(List<CutFace> faces, int sb, int ob, Vector3 n, float apart, out CutFace stay, out CutFace go)
    {
        stay = go = null;
        if (sb < 0 || ob < 0 || sb == ob) return false;
        float best = 0f;
        foreach (var f in faces)
        {
            if (f.Bone != sb || f.Area * 0.5f < 4e-4f) continue;
            Vector3 fm = f.Sum / f.Area, fn = Unit(f.N);
            if (Dot(fn, n) < 0.3f) continue;
            foreach (var g in faces)
            {
                if (g.Bone != ob || g.Area * 0.5f < 4e-4f || Dot(Unit(g.N), fn) > -0.93f) continue;
                var d = g.Sum / g.Area - fm;
                if (MathF.Abs(Dot(d, fn)) > 0.02f || d.magnitude > apart) continue;
                float a = Math.Min(f.Area, g.Area);
                if (a <= best) continue;
                best = a; stay = f; go = g;
            }
        }
        return stay != null;
    }

    // (185, capture 211359: his head pulled off by a rope: our end hung 9 cm under it, the game's flat face stood bare above) Pulled, a joint is
    // drawn out before it goes: the plane he is cut at lies that much farther from the piece than from the rest of him, but the game cuts his skin where
    // it ends on that piece. So its face there isn't where the cut was, but some cm nearer: the one on that bone that faces the same way
    private static CutFace DrawnFace(List<CutFace> faces, int bone, Vector3 p, Vector3 n, CutFace like, out float off)
    {
        CutFace best = null; off = 0f;
        foreach (var f in faces)
        {
            if (f.Bone != bone || f == like || f.Area * 0.5f < 4e-4f || f.Area < like.Area * 0.25f || f.Area > like.Area * 6f || Dot(Unit(f.N), n) < 0.70f) continue;
            var d = f.Sum / f.Area - p; float along = Dot(d, n);
            if (MathF.Abs(along) > 0.17f || (d - n * along).magnitude > 0.08f || (best != null && f.Area <= best.Area)) continue;
            best = f; off = along;
        }
        return best;
    }
    private static float JointGap(ConfigurableJoint j)
    {
        try
        {
            if (j == null || j.WasCollected || j.connectedBody == null) return 0f;
            float d = ((Vector3)j.transform.TransformPoint(j.anchor) - (Vector3)j.connectedBody.transform.TransformPoint(j.connectedAnchor)).magnitude;
            return float.IsFinite(d) ? Math.Min(d, 0.15f) : 0f;
        }
        catch { return 0f; }
    }

    // the cut's two faces in the game's cut mesh; once there, the torn ends are worked out
    private void FindLimbEnds(LimbTear t, float now, bool synth = false)
    {
        var b = t.B;
        var cb = HumanoidCut.Of(b);
        var smr = cb?.CutSmr;
        var mesh = smr != null ? smr.sharedMesh : null;
        // (187) never cut at all, come apart at a joint: no cut mesh, his whole skin is drawn
        bool onWhole = mesh == null;
        if (onWhole) { if (!synth) return; smr = b.Skin; mesh = smr != null ? smr.sharedMesh : null; }
        if (mesh == null) return;
        int subs = mesh.subMeshCount;
        long sig = mesh.Pointer.ToInt64() * 31 + mesh.vertexCount * 7919L;
        for (int s = 0; s < subs; s++) sig = sig * 33 + mesh.GetIndexCount(s);
        if (sig == t.Sig) return;
        t.Sig = sig;
        var bones0 = smr.bones;
        var binds0 = mesh.bindposes;
        if (bones0 == null || binds0 == null) return;
        var bones = new Transform[Math.Min(bones0.Length, binds0.Length)];
        var binds = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++) { bones[i] = bones0[i]; binds[i] = binds0[i]; }
        int seg = Known(t.Seg);
        if (seg < 0) { t.Why = $"'{t.Seg.name}' is on no bone of his cut mesh ({bones0.Length}) nor of his whole skin"; return; }
        var back = binds[seg].inverse;
        Vector3 P = back.MultiplyPoint3x4(t.P), N = Unit(back.MultiplyVector(t.N)), Side = Unit(back.MultiplyVector(t.Side));
        var verts = ReadV3(mesh.vertices);
        var norms = ReadV3(mesh.normals);
        var weights = ReadBoneW(mesh.boneWeights);
        var mats = smr.sharedMaterials;
        var faces = new List<CutFace>();
        var skinParts = new List<int>();
        bool trunkCut = t.Trunk > 0;
        float reach = trunkCut ? 0.42f : 0.25f, midOff = trunkCut ? 0.26f : 0.12f;
        for (int s = 0; s < Math.Min(subs, mats != null ? mats.Length : 0); s++)
        {
            var shader = mats[s] != null ? mats[s].shader : null;
            if ((shader != null ? shader.name : "").IndexOf("CutFace", StringComparison.OrdinalIgnoreCase) >= 0) SortFaces(mesh, s, verts, norms, weights, P, reach, faces);
            else skinParts.Add(s);
        }
        // (186) after a dozen cuts the game stops building his cut mesh (18 bones), while his pieces go on: no end was ever made on those, neither ours
        // nor the game's ("its mesh was never looked at"; owner: "he appears hollow"). His whole skin has them all: such a bone is taken from there
        int Known(Rigidbody rb)
        {
            if (rb == null || rb.WasCollected) return -1;
            if (onWhole) return BoneAmong(smr, rb.transform);
            int q = cb.BoneOf(rb);
            if (q >= 0 && q < bones0.Length && q < binds0.Length && bones[q] != null) return q;
            var tf = rb.transform;
            for (int i = bones0.Length; i < bones.Length; i++) if (bones[i] != null && bones[i].Pointer == tf.Pointer) return i;
            var skin = b.Skin;
            var whole0 = skin != null ? skin.sharedMesh : null;
            if (whole0 == null) return -1;
            int w = BoneAmong(skin, tf);
            var wb = whole0.bindposes;
            if (w < 0 || wb == null || w >= wb.Length) return -1;
            // (from the one rest space into the other: by any part both have)
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var rp = parts[i]?.Body;
                if (rp == null) continue;
                int c = cb.BoneOf(rp);
                if (c < 0 || c >= bones0.Length || c >= binds0.Length || bones[c] == null) continue;
                int j = BoneAmong(skin, rp.transform);
                if (j < 0 || j >= wb.Length) continue;
                int at = bones.Length;
                Array.Resize(ref bones, at + 1); Array.Resize(ref binds, at + 1);
                bones[at] = tf; binds[at] = wb[w] * (wb[j].inverse * binds0[c]);
                t.Lost = true; endsLostSL++;
                return at;
            }
            return -1;
        }
        // (87) each side looked for in its own piece's frame, as it lay when cut: the game's cut mesh holds only the parts cut (a
        // head cut off: only his head's points), and at his neck the stump's face never lay where the head's frame put it
        int sb = t.Rel ? Known(t.Stump) : -1, ob = t.Rel ? Known(t.Off) : -1;
        if (sb >= bones.Length || sb >= binds.Length || (sb >= 0 && bones[sb] == null)) sb = -1;
        if (ob >= bones.Length || ob >= binds.Length || (ob >= 0 && bones[ob] == null)) ob = -1;
        if (synth && trunkCut && sb < 0 && now - t.Born < 0.4f) { t.Why = "his half that stays isn't among the cut mesh's bones yet"; return; }
        Vector3 Ps = P, Ns = N, Po = P, No = N;
        if (sb >= 0) PlaneIn(bones[sb], binds[sb], t.Stump.transform, t.SP, t.SN, out Ps, out Ns);
        if (ob >= 0) PlaneIn(bones[ob], binds[ob], t.Off.transform, t.OP, t.ON, out Po, out No);
        if (t.SameRest) { Ps = Po = P; Ns = No = N; }                 // (187: one plane in the space all his pieces were made in)
        CutFace stay = null, go = null;
        foreach (var f in faces)
        {
            if (f.Area * 0.5f < 4e-4f || f.Bone < 0 || f.Bone >= bones.Length || f.Bone >= binds.Length || bones[f.Bone] == null) continue;
            var mid = f.Sum / f.Area;
            for (int way = 0; way < 2; way++)
            {
                // (in the frame of the piece it is on, else of the part as it was cut)
                Vector3 fp = way == 0 ? P : f.Bone == sb ? Ps : f.Bone == ob ? Po : P, fn = way == 0 ? N : f.Bone == sb ? Ns : f.Bone == ob ? No : N;
                if (way == 1 && fp == P) break;
                float same = Dot(Unit(f.N), fn);
                if (MathF.Abs(Dot(mid - fp, fn)) > 0.02f || (mid - fp).magnitude > midOff) continue;
                if (same > 0.93f && (stay == null || f.Area > stay.Area)) stay = f;
                if (same < -0.93f && (go == null || f.Area > go.Area)) go = f;
            }
        }
        if (synth && trunkCut && sb >= 0) stay = go = null;         // (177: his trunk: never the game's own, see StepLimbTears)
        if (go != null && stay != null && go.Bone == stay.Bone) go = null;
        // (151) none where the cut was thought to be: the two faces that lie on one another, one on each of the two pieces, facing apart
        if (stay == null && t.Parted && !(synth && trunkCut) && PairedFaces(faces, sb, ob, N, trunkCut ? 0.08f : 0.04f, out var ps, out var pg))
        {
            stay = ps; go = pg;
            if (!t.Paired) facesPairedSinceLog++;
            t.Paired = true;
        }
        // (185) .. or, pulled off, some way nearer to the piece
        float drawnOff = 0f; bool drawnFace = false;
        if (t.Parted && t.Rel && (t.Neck || t.Rip) && sb >= 0 && ob >= 0 && ob != sb)
        {
            if (go == null && stay != null) { go = DrawnFace(faces, ob, Po, No * -1f, stay, out drawnOff); drawnFace = go != null; }
            else if (stay == null && go != null) { stay = DrawnFace(faces, sb, Ps, Ns, go, out drawnOff); drawnFace = stay != null; }
        }
        // (187, owner: "some of the base gore is still visible with train wounds"; log: "2 cut faces within 25 cm, the nearest 3.2 cm off" and both sides were left
        // the game's for good: one on that piece near there that faces that way is the one it drew for this cut)
        if (synth && t.Parted && !trunkCut && !t.AtJoint && stay == null)
        {
            CutFace Loose(int bone, Vector3 p0, Vector3 n0)
            {
                CutFace best = null; float least = float.MaxValue;
                foreach (var f in faces)
                {
                    if (f.Bone != bone || bone < 0 || f.Area * 0.5f < 4e-4f || Dot(Unit(f.N), n0) < 0.75f) continue;
                    var dd = f.Sum / f.Area - p0; float along = Dot(dd, n0), aside = (dd - n0 * along).magnitude;
                    if (MathF.Abs(along) > 0.08f || aside > 0.09f || MathF.Abs(along) + aside >= least) continue;
                    least = MathF.Abs(along) + aside; best = f;
                }
                return best;
            }
            stay = Loose(sb, Ps, Ns);
            go = Loose(ob, Po, No * -1f);
            if (stay != null || go != null) facesLooseSL++;
        }
        // (only one side's face in its mesh: the other's made from it, turned over, where that piece lay when it was cut)
        bool copied = false;
        if (t.Parted && t.Rel && sb >= 0 && ob >= 0 && ob != sb)
        {
            // (bone to bone as they lay when cut: each bone in its piece's space doesn't change)
            Matrix4x4 bs = t.Stump.transform.worldToLocalMatrix * bones[sb].localToWorldMatrix, bo = t.Off.transform.worldToLocalMatrix * bones[ob].localToWorldMatrix;
            var rel = bs.inverse * t.OffToStump * bo;
            if (stay == null && go != null && go.Bone == ob) { stay = FaceOnto(go, binds[ob], rel, binds[sb], sb); copied = true; }
            else if (go == null && stay != null && stay.Bone == sb) { go = FaceOnto(stay, binds[sb], rel.inverse, binds[ob], ob); copied = true; ShiftFace(go, No * t.Gap); }
        }
        // (89b) still none on what came off (his head off at his neck: "torn ends of 10109 and none on what came off", the head's
        // piece not among the cut mesh's bones, or on the stump's): the face that stays, turned over, carried by that piece's own
        // transform, put where it lay against the stump when cut (rest space -> the stump's bone -> the stump -> the piece that came off)
        Transform offOwn = null;
        Matrix4x4 offOwnBind = default;
        string offHow = go == null ? "none" : copied ? $"copied onto its bone{(t.Gap > 0f ? $", {t.Gap * 100f:0.0} cm nearer to it as its joint was drawn out that far" : "")}" : drawnFace ? $"the game's, {MathF.Abs(drawnOff) * 100f:0.0} cm from where he was cut, as he was drawn out" : "the game's";
        static void ShiftFace(CutFace f, Vector3 d) { if (f == null || Dot(d, d) < 1e-8f) return; f.Sum += d * f.Area; for (int i = 0; i < f.T.Count; i++) f.T[i] += d; }
        if (go == null && stay != null && t.Parted && t.Rel && t.Stump != null && t.Off != null && stay.Bone >= 0 && stay.Bone < bones.Length && stay.Bone < binds.Length && bones[stay.Bone] != null)
        {
            var fbT = bones[stay.Bone];
            var st = t.Stump.transform;
            if (stay.Bone == sb || fbT.Pointer == st.Pointer || fbT.IsChildOf(st))
            {
                Matrix4x4 bs = st.worldToLocalMatrix * fbT.localToWorldMatrix;
                offOwnBind = t.OffToStump.inverse * bs * binds[stay.Bone];
                offOwn = t.Off.transform;
                go = new CutFace { Bone = -1, Area = stay.Area, N = stay.N * -1f, Sum = stay.Sum };
                go.T.AddRange(stay.T);
                ShiftFace(go, Unit(stay.N) * t.Gap);
                copied = true;
                offHow = $"made on '{t.Off.name}' itself (its bone {ob} in the cut mesh, the stump's {sb}, the face's {stay.Bone})";
            }
            else offHow = $"none (the face's bone {stay.Bone} '{fbT.name}' isn't on the stump '{t.Stump.name}'; its bone {sb}, what came off {ob})";
        }
        t.OffHow = offHow;
        bool synthFace = false;
        // (187: whatever else the game drew near there: an end of ours always)
        if (synth && t.Parted && stay == null)
        {
            go = null; offOwn = null;
            int fb = sb >= 0 ? sb : seg;
            if (fb >= 0 && fb < bones.Length && fb < binds.Length && bones[fb] != null)
            {
                Vector3 fp = sb >= 0 ? Ps : P, fn = sb >= 0 ? Ns : N;
                stay = new CutFace { Bone = fb, Area = 1e-3f, N = fn * 1e-3f, Sum = fp * 1e-3f };
                synthFace = true;
                t.Synth = true;
                t.OffHow = "none (the game drew no face of this cut: ours made from his skin cut across at our own plane)";
                // (160) and on what came off the same one turned over: his trunk torn in two stood open there, with the game's lungs in it
                if (t.Rel && sb >= 0 && fb == sb && t.Stump != null && t.Off != null)
                {
                    Matrix4x4 bs = t.Stump.transform.worldToLocalMatrix * bones[fb].localToWorldMatrix;
                    offOwnBind = t.OffToStump.inverse * bs * binds[fb];
                    offOwn = t.Off.transform;
                    go = new CutFace { Bone = -1, Area = 1e-3f, N = stay.N * -1f, Sum = stay.Sum };
                    t.OffHow = "the same, turned over (the game drew no face of this cut: ours made from his skin cut across at our own plane)";
                }
            }
        }
        if (stay == null || !t.Parted)
        {
            if (stay != null) t.Sig = 0;
            // (for the log: what there was instead)
            float off = 99f, turn = 0f; int which = -1;
            foreach (var f in faces) { float d = (f.Sum / f.Area - P).magnitude; if (d < off) { off = d; which = f.Bone; turn = Dot(Unit(f.N), N); } }
            t.Why = $"{faces.Count} cut faces within {reach * 100f:0} cm, the nearest {off * 100f:0.0} cm off, facing {turn:0.00} along it, on bone {which} of {bones.Length}; cut on bone {seg} at rest {P.x:0.00}, {P.y:0.00}, {P.z:0.00} (the stump on bone {sb}, {(Ps - P).magnitude * 100f:0.0} cm and {MathF.Acos(Math.Clamp(Dot(Ns, N), -1f, 1f)) * 57.3f:0} degrees from there in its own frame; what came off on bone {ob}); {subs} parts, {mesh.vertexCount} points, {cb.Slices?.Count ?? 0} cuts, to be made again {cb.SkinStale}";
            return;
        }
        if (copied) facesCopiedSinceLog++;
        // (88b: where the game's own face lies, to take it out from under ours once it shows)
        float Reach(CutFace f) { var c = f.Sum / f.Area; var u = Unit(f.N); float r = 0f; foreach (var p in f.T) { var d = p - c; r = Math.Max(r, (d - u * Dot(d, u)).magnitude); } return r; }
        t.FaceSP = stay.Sum / stay.Area; t.FaceSN = Unit(stay.N); t.FaceSR = Reach(stay); t.FaceSReal = faces.IndexOf(stay) >= 0;
        if (synthFace) { t.FaceSR = trunkCut ? 0.24f : Math.Clamp(t.Zone.BuiltRadius * 1.5f, 0.04f, 0.13f); facesOfOursSinceLog++; }
        if (go != null) { t.FaceOP = go.Sum / go.Area; t.FaceON = Unit(go.N); t.FaceOR = synthFace ? t.FaceSR : Reach(go); t.FaceOReal = faces.IndexOf(go) >= 0; }
        t.StumpBone = bones[stay.Bone];
        t.StumpBind = binds[stay.Bone];
        if (offOwn != null) { t.OffBone = offOwn; t.OffBind = offOwnBind; }
        else if (go != null) { t.OffBone = bones[go.Bone]; t.OffBind = binds[go.Bone]; }
        t.Skin = SkinColor(b);

        // his skin there, as it was when all of him was whole
        ReadBodySkin(b, now);
        var tri = new List<Vector3>();
        var nor = new List<Vector3>();
        Pose3 from = default;
        bool whole = false;
        if (bodySkin != null)
        {
            int own = BoneAmong(b.Skin, t.Zone.Body != null ? t.Zone.Body.transform : null), inCut = t.Zone.Body != null ? Known(t.Zone.Body) : -1;
            if (own >= 0 && own < bodyBinds.Length && inCut >= 0 && inCut < binds.Length) { whole = true; from = new Pose3(binds[inCut].inverse * bodyBinds[own]); }
        }
        // (his skin round either face: one made from the other's lies where its own piece put it)
        Vector3 cS = stay.Sum / stay.Area, cO = go != null ? go.Sum / go.Area : cS;
        float gr = trunkCut ? 0.36f : 0.2f;
        bool NearFace(Vector3 c) => (c - cS).sqrMagnitude <= gr * gr || (c - cO).sqrMagnitude <= gr * gr;
        if (synthFace && !whole) { t.Why = "no face of the game's, and his whole skin isn't known to make one from"; t.Synth = false; t.StumpBone = null; return; }
        if (!whole)
            foreach (int s in skinParts)
            {
                var ix = ReadTris(mesh, s);
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    int ia = ix[i], ib = ix[i + 1], ic = ix[i + 2];
                    Vector3 p0 = verts[ia], p1 = verts[ib], p2 = verts[ic];
                    if (!NearFace((p0 + p1 + p2) / 3f)) continue;
                    tri.Add(p0); tri.Add(p1); tri.Add(p2);
                    nor.Add(norms[ia]); nor.Add(norms[ib]); nor.Add(norms[ic]);
                }
            }
        Pose3 bindS = new(t.StumpBind), bindO = new(go != null ? t.OffBind : t.StumpBind);
        t.StumpP = bindS.Point(stay.Sum / stay.Area); t.StumpN = Unit(bindS.Way(stay.N));
        if (go != null) { t.OffP = bindO.Point(go.Sum / go.Area); t.OffN = Unit(bindO.Way(go.N)); }
        List<SkullHollow.Plane> Others(CutFace f)
        {
            List<SkullHollow.Plane> l = null;
            var fm = f.Sum / f.Area;
            foreach (var q in faces)
            {
                if (q == f || q.Bone != f.Bone || q.Area * 0.5f < 4e-4f || MathF.Abs(Dot(Unit(q.N), Unit(f.N))) >= 0.9f) continue;
                Vector3 qp = q.Sum / q.Area, qn = Unit(q.N);
                // (88b) a face with this one's own middle past it doesn't bound it (owner, him cut in half: "only the top half uses our
                // gore"; log: both ends of one cut kept 0 triangles, another's lower end 1 in 7)
                if (Dot(fm - qp, qn) > -0.01f) continue;
                (l ??= new()).Add(new SkullHollow.Plane { P = qp, N = qn });
            }
            return l;
        }
        // (his trunk: one big flat face, nothing else of that bone trims it)
        var oS = trunkCut ? null : Others(stay);
        var oO = go != null && !trunkCut ? Others(go) : null;
        t.TrimS = oS?.Count ?? 0; t.TrimO = oO?.Count ?? 0;
        var region = t.Zone.Region;
        bool hand = region == BodyRegion.Hand || region == BodyRegion.Foot;   // (119: a piece of his hand torn off: low flaps, a row of finger bones; 142: a foot cut across, the bones of his foot)
        int kind = hand ? 4 : region == BodyRegion.Forearm ? 2 : region == BodyRegion.Shin ? 3 : 1;
        float seed = t.Seed, hard = Math.Clamp(0.8f + 0.25f * t.Hard, 0.85f, 1.2f);
        bool hang = t.Hang, clean = t.Clean, rip = t.Rip && !hand && !trunkCut && !t.Neck;
        int jS = t.JointS, jO = t.JointO;
        // (through his neck: which way his back is, in the mesh's own space, where his head and chest lie as they did whole)
        Vector3 spine = default;
        if (t.Neck && Trunk(b, out var tf))
            try { spine = Unit(binds[stay.Bone].inverse.MultiplyVector(bones[stay.Bone].InverseTransformDirection(tf.Fwd * -1f))); } catch { spine = default; }
        bool neckCut = t.Neck, spineOut = t.Neck && t.SpineOut && !t.Clean;
        // (his trunk: the middle of his insides and his back's way in the mesh's rest space, to find how deep he is there)
        Vector3 secO = default, secB = default;
        bool sec = false;
        if (trunkCut && sb >= 0 && t.Stump != null)
            try
            {
                var st = t.Stump.transform;
                var toRest = binds[sb].inverse;
                secO = toRest.MultiplyPoint3x4(bones[sb].InverseTransformPoint(st.TransformPoint(t.SecO)));
                secB = Unit(toRest.MultiplyVector(bones[sb].InverseTransformDirection(st.TransformDirection(t.SecB))));
                sec = Dot(secB, secB) > 0.5f;
            }
            catch { sec = false; }
        List<Vector3> allP = bodySkin, allN = bodySkinN;
        var allUv = bodySkinUv;
        // (177) his own skin behind each end (FlowCore.Limbs.Back.cs): what the game's big triangles leave open there
        HisGrip his = null;
        int[] kindS = null, kindO = null;
        List<SkinBack.Cut> cutS = null, cutO = null;
        Matrix4x4 toBody = default;
        float deepS = t.Neck ? 0.055f : trunkCut ? 0.21f : 0.175f, deepO = t.Neck ? 0.03f : deepS;
        if (whole && b.Skin != null && t.Stump != null)
            try
            {
                his = GripOf(b);
                int own = BoneAmong(b.Skin, t.Zone.Body.transform), inCut = Known(t.Zone.Body), chain = HumanoidTissue.ChainOf(t.Zone);
                toBody = bodyBinds[own].inverse * binds[inCut];
                kindS = SleeveKinds(b, his, t.StumpBone, t.Stump.transform, chain, trunkCut || t.Neck);
                cutS = SleeveCuts(b, t.Id, chain, stay.Sum / stay.Area, deepS);
                if (go != null && t.Off != null)
                {
                    kindO = SleeveKinds(b, his, t.OffBone, t.Off.transform, chain, trunkCut || t.Neck);
                    cutO = SleeveCuts(b, t.Id, chain, go.Sum / go.Area, deepO);
                }
            }
            catch (Exception e) { his = null; if (sleeveErrors++ < 3) Plugin.L.LogWarning($"Sanguine: his skin behind a cut can't be read: {e.Message}"); }
        float reachS = t.FaceSR, reachO = go != null ? t.FaceOR : 0f, fine = trunkCut ? 0.040f : 0.030f;
        t.Work = Task.Run(() =>
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            List<Vector2> uv = null;
            if (whole)
            {
                if (allUv != null) uv = new List<Vector2>();
                for (int i = 0; i + 2 < allP.Count; i += 3)
                {
                    Vector3 p0 = from.Point(allP[i]), p1 = from.Point(allP[i + 1]), p2 = from.Point(allP[i + 2]);
                    if (!NearFace((p0 + p1 + p2) / 3f)) continue;
                    tri.Add(p0); tri.Add(p1); tri.Add(p2);
                    for (int e = 0; e < 3; e++) { nor.Add(Unit(from.Way(allN[i + e]))); uv?.Add(allUv[i + e]); }
                }
            }
            var made = new LimbMade();
            if (his != null)
            {
                var hold = HoldsOf(his.Grip);
                if (hold.Length == allP.Count)
                {
                    var bp = new List<Vector3>(allP.Count); var bn = new List<Vector3>(allP.Count);
                    for (int i = 0; i < allP.Count; i++) { bp.Add(from.Point(allP[i])); bn.Add(Unit(from.Way(allN[i]))); }
                    SkinSleeve One(CutFace f, float reach0, float deep0, int[] kinds, List<SkinBack.Cut> cuts)
                    {
                        var k = SkinBack.Make(bp, bn, allUv, hold, f.Sum / f.Area, Unit(f.N), reach0, deep0, kinds, cuts, fine);
                        return k == null ? null : new SkinSleeve { S = k, ToBody = toBody, Binds = his.Binds, Chains = his.Chains };
                    }
                    made.BackS = One(stay, reachS, deepS, kindS, cutS);
                    if (kindO != null) made.BackO = One(go, reachO, deepO, kindO, cutO);
                }
            }
            if (sec) { made.BackSkin = ToSkin(tri, secO, secB); made.FrontSkin = ToSkin(tri, secO, secB * -1f); }
            if (synthFace && !Section(tri, stay.Sum / stay.Area, Unit(stay.N), stay.T, trunkCut ? 0.34f : 0.16f)) { made.Ms = w.Elapsed.TotalMilliseconds; return made; }
            if (synthFace && go != null) go.T.AddRange(stay.T);
            var s = new TornLimb(tri, nor, uv, stay.T, stay.N, trunkCut);
            if (s.Ok)
            {
                float high = Math.Clamp(s.R * 1.15f, 0.032f, 0.075f) * hard, bone = Math.Clamp(s.R * 0.95f, 0.026f, 0.058f);
                if (spineOut) high = Math.Clamp(s.R * 0.62f, 0.020f, 0.040f) * hard;      // (his neck torn: ragged skin, not long flaps)
                if (trunkCut && !clean) high = Math.Clamp(s.R * 0.40f, 0.038f, 0.064f) * hard;      // (151: his trunk torn in two by a fall: ragged, not 9 cm flaps)
                if (hand) { high = Math.Clamp(s.R * 0.55f, 0.008f, 0.018f) * hard; bone = Math.Clamp(s.R * 0.65f, 0.011f, 0.019f); }
                var o = go != null ? new TornLimb(tri, nor, uv, go.T, go.N, trunkCut) : null;
                if (o != null && !o.Ok) o = null;
                bool strap = hang && o != null;
                made.Seen = s.Seen;
                made.R = s.R;
                made.Stretch = s.Stretch;
                // (cut lengthwise, along the bone: no round bone end on it; his trunk: his insides drawn by the shader, _TornSec)
                int bonesHere = trunkCut || (!neckCut && !hand && s.Stretch > 2.4f) ? 0 : kind;
                if (rip && s.Stretch <= 2.4f)
                {
                    s.Bare = Math.Clamp(s.R * 0.80f, 0.020f, 0.042f); s.Joint = jS;
                    if (o != null) { o.Sleeve = Math.Clamp(s.R * 1.7f, 0.05f, 0.095f); o.Joint = jO; }
                }
                // (176: both at the same time: each its own shape, nothing shared)
                Parallel.Invoke(
                    () => made.Stump = s.Rim(high, bone, bonesHere, seed, seed, oS, strap ? s.Around(Side) : -99f, StripWide, clean, spine, trunkCut, spineOut ? 1 : 0),
                    () => { if (o != null) made.Off = o.Rim(high * 0.85f, bone * 0.55f, trunkCut || (!neckCut && !hand && o.Stretch > 2.4f) ? 0 : kind, seed * 0.7f + 0.1f, seed, oO, strap ? o.Around(Side) : -99f, StripWide, clean, spine, trunkCut, spineOut ? 2 : 0); });
                if (strap)
                {
                    Vector3 ea = s.OnEdge(s.Around(Side), out V3 ra), eb = o.OnEdge(o.Around(Side), out V3 rb);
                    made.A = bindS.Point(ea); made.Na = Unit(bindS.Way(s.Out)); made.Ra = Unit(bindS.Way(ra));
                    made.B = bindO.Point(eb); made.Nb = Unit(bindO.Way(s.Out)); made.Rb = Unit(bindO.Way(rb));
                }
                Into(made.Stump, bindS);
                if (made.Off != null) Into(made.Off, bindO);
            }
            made.Ms = w.Elapsed.TotalMilliseconds;
            return made;
        });
    }

    private int endsLostSL, facesLooseSL;
    private readonly List<(TornRim S, TornRim O, Rigidbody Sp, Rigidbody Op, float At, int Id)> endsToSay = new();
    private void SayEnds(float now)
    {
        for (int i = endsToSay.Count - 1; i >= 0; i--)
        {
            var e = endsToSay[i];
            if (now < e.At) continue;
            endsToSay.RemoveAt(i);
            string Piece(Rigidbody rb) { try { return rb == null || rb.WasCollected ? "gone" : $"'{rb.name}'"; } catch { return "?"; } }
            Plugin.L.LogInfo($"Sanguine: body {e.Id}'s trunk ends a second on: the side that stays ({Piece(e.Sp)}): {(e.S == null ? "NOT made" : rims.Contains(e.S) ? RimSay(e.S) : "made, but gone again")}; the other ({Piece(e.Op)}): {(e.O == null ? "NOT made" : rims.Contains(e.O) ? RimSay(e.O) : "made, but gone again")}");
        }
    }

    private TornRim LimbRim(LimbTear t, TornHead.Part m, Transform bone, Matrix4x4 bind, Vector3 at, Vector3 n, int pulses, float now, bool offSide = false, SkinSleeve back = null)
    {
        var r = new TornRim { Zone = t.Zone, Of = t.B, Dim = t.Rip ? 0.36f : 0f, Down = bone.InverseTransformDirection(Vector3.down), Soak = t.Clean ? 0.15f : t.Trunk > 0 ? 0.85f : 0.40f, CutEnd = t.Clean, Way = n, Bind = bind, Bone = bone, Body = t.B.Pointer, Id = t.Id, At = at, Out = n, Seed = t.Seed, Born = now, Skin = t.Skin, Pulses = pulses, PulseAt = now + 0.15f, DripAt = now + 0.2f };
        if (t.Trunk > 0) SectionOf(t, r, bone, offSide);
        bool seared = sears.Count > 0 && RimSeared(r, bone.TransformPoint(at));      // (152: burnt through by molten metal: nothing bleeds or hangs there)
        if (seared) { r.Pulses = 0; r.Seared = true; r.Char = 0.6f; searEndsSL++; }
        MakeRim(r, m);
        for (int i = 0; i < 4 && m.Tips.Count > 0 && !seared; i++) AddSpot(r, m.Tips[rng.Next(m.Tips.Count)] - n * (0.02f + 0.03f * Rand()), 0.008f + 0.012f * Rand());
        if (r.Trunk == 0)
        {
            AddBump(r);
            SmoothLimb(r, now);
        }
        MakeSleeve(r, back, now);
        FindWhatItLiesOn(r, now);
        RimLook(r, 0f);
        if (seared) { if (t.Clean) cleanEndsSinceLog++; }
        else if (!t.Clean) HangOffRim(r, t.Zone.Region == BodyRegion.Hand ? 2 : t.Trunk > 0 ? 12 : 6, now);                 // (shreds of flesh hanging off the torn end; none off a clean cut)
        else cleanEndsSinceLog++;
        return r;
    }

    // (87) his trunk cut in two: where his insides lie, in the space of the bone the cut face goes with (CarlFlowTorn _TornSec0-3:
    // middle of the part and w = 1 chest / 2 belly; his right, w = a seed; up; his back, w = how far behind the middle his backbone is)
    private static void SectionOf(LimbTear t, TornRim r, Transform bone, bool offSide)
    {
        var piece = offSide ? t.Off : t.Stump;
        if (piece == null || bone == null) return;
        try
        {
            var pt = piece.transform;
            Vector3 o = offSide ? t.OffSecO : t.SecO, ri = offSide ? t.OffSecR : t.SecR, up = offSide ? t.OffSecU : t.SecU, bk = offSide ? t.OffSecB : t.SecB;
            if (Dot(up, up) < 0.5f || Dot(bk, bk) < 0.5f) return;
            Vector3 O = bone.InverseTransformPoint(pt.TransformPoint(o)), R = Unit(bone.InverseTransformDirection(pt.TransformDirection(ri))),
                    U = Unit(bone.InverseTransformDirection(pt.TransformDirection(up))), B = Unit(bone.InverseTransformDirection(pt.TransformDirection(bk)));
            // (his backbone's body ~6 cm in from his back's skin, where that was found)
            float zs = t.Trunk == 1 ? 0.045f : 0.040f;
            if (t.BackSkin > 0.05f) zs = Math.Clamp(t.BackSkin - (t.Trunk == 1 ? 0.058f : 0.066f), -0.03f, t.BackSkin - 0.035f);
            r.Trunk = t.Trunk;
            r.Sec0 = new Vector4(O.x, O.y, O.z, t.Trunk);
            r.Sec1 = new Vector4(R.x, R.y, R.z, t.Seed);
            r.Sec2 = new Vector4(U.x, U.y, U.z, t.FrontSkin);
            r.Sec3 = new Vector4(B.x, B.y, B.z, zs);
            r.Org = new Vector4[5];
            if (t.Org != null) for (int i = 0; i < 5 && i < t.Org.Length; i++) r.Org[i] = t.Org[i];
        }
        catch { r.Trunk = 0; }
    }

    // The limb was cut again farther up: the game gives one of the two pieces a new bone, and the torn end goes with the
    // piece it is on. false = it is made again there (or its piece is gone)
    private bool StaysOnLimb(TornRim r, float now)
    {
        if (now < r.CutsAt && now > r.CutsAt - 1f) return true;
        r.CutsAt = now + 0.25f;
        if (r.Of == null || r.Of.WasCollected || r.Zone.WasCollected) return true;
        // (88: his trunk's cut ends stay on the bone they were made on: the same swing cuts his arms a frame later, and a moved
        // end may have gone onto the other half; owner: "for cutting him in half, only the top half uses our gore")
        if (r.Trunk > 0) return true;
        var cb = HumanoidCut.Of(r.Of);
        int cuts = cb?.Slices != null ? cb.Slices.Count : 0;
        if (r.Cuts < 0) r.Cuts = cuts;
        if (cuts == r.Cuts || cb == null) return true;
        Vector3 at = r.Bone.TransformPoint(r.At), o = Unit(r.Bone.TransformDirection(r.Out)), inside = at - o * 0.04f;
        Rigidbody on = null;
        float least = float.MaxValue;
        void Look(Rigidbody rb)
        {
            if (rb == null) return;
            Vector3 d = (Vector3)rb.worldCenterOfMass - inside;
            if (!IsFiniteV(d) || Dot(d, o) > 0.03f || d.sqrMagnitude >= least) return;
            least = d.sqrMagnitude;
            on = rb;
        }
        Look(r.Zone.Body);
        int k = 0;
        for (var q = r.Zone.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body);
        if (on == null || least > 0.09f || r.Bone.IsChildOf(on.transform)) { r.Cuts = cuts; return true; }
        var smr = cb.CutSmr;
        var mesh = smr != null ? smr.sharedMesh : null;
        int bone = cb.BoneOf(on);
        if (mesh == null || bone < 0) return true;           // (not in the game's mesh yet)
        var bones = smr.bones;
        var binds = mesh.bindposes;
        if (bones == null || bone >= bones.Length || bone >= binds.Length || bones[bone] == null) return true;
        if (bones[bone].Pointer == r.Bone.Pointer) { r.Cuts = cuts; return true; }
        var to = new Pose3(binds[bone] * r.Bind.inverse);
        Into(r.Part, to);
        var n = new TornRim { Zone = r.Zone, Of = r.Of, Dim = r.Dim, Down = r.Down, Soak = r.Soak, CutEnd = r.CutEnd, Way = Unit(to.Way(r.Way)), Bind = binds[bone], Bone = bones[bone], Body = r.Body, Id = r.Id, At = to.Point(r.At), Out = Unit(to.Way(r.Out)), Seed = r.Seed, Born = r.Born, Skin = r.Skin, DripAt = now + 0.2f, CutsAt = now + 0.25f, Cuts = cuts };
        if (r.Trunk > 0)
        {
            // (his insides go with it: the same frame in the new bone's space)
            Vector3 o0 = to.Point(new Vector3(r.Sec0.x, r.Sec0.y, r.Sec0.z)), r1 = Unit(to.Way(new Vector3(r.Sec1.x, r.Sec1.y, r.Sec1.z))),
                    u2 = Unit(to.Way(new Vector3(r.Sec2.x, r.Sec2.y, r.Sec2.z))), b3 = Unit(to.Way(new Vector3(r.Sec3.x, r.Sec3.y, r.Sec3.z)));
            n.Trunk = r.Trunk; n.Org = r.Org;
            n.Sec0 = new Vector4(o0.x, o0.y, o0.z, r.Sec0.w); n.Sec1 = new Vector4(r1.x, r1.y, r1.z, r.Sec1.w);
            n.Sec2 = new Vector4(u2.x, u2.y, u2.z, r.Sec2.w); n.Sec3 = new Vector4(b3.x, b3.y, b3.z, r.Sec3.w);
        }
        // (177) and his skin behind it: made anew there from the same shape
        if (r.Back != null) n.Back = new SkinSleeve { S = r.Back.S, ToBody = r.Back.ToBody, Binds = r.Back.Binds, Chains = r.Back.Chains };
        moved.Add((n, r.Part));
        return false;
    }
    private readonly List<(TornRim R, TornHead.Part M)> moved = new();

    // The game dents his skin where he was shot; right at the tear that left a gap between his skin and ours: the wounds
    // that reach over it go (what stands there now is torn anyway), and flesh it counts as blown away just there.
    private void SmoothLimb(TornRim r, float now)
    {
        try
        {
            var b = r.Of;
            if (b == null || b.WasCollected || r.Zone == null || r.Zone.WasCollected) return;
            var tissue = HumanoidTissue.Of(b);
            var items = GameWounds.Of(tissue);
            if (!items.There) return;
            var back = r.Bind.inverse;
            Vector3 P = back.MultiplyPoint3x4(r.At), N = Unit(back.MultiplyVector(r.Out));
            int chain = HumanoidTissue.ChainOf(r.Zone), n = items.Count, done = 0, rows = 0;
            for (int i = 0; i < n; i++)
            {
                var c = items[i];
                float size = c.Radius;
                if (!(size > 0.003f && size < 0.4f)) continue;
                Vector3 rest = c.Rest;
                if ((rest - P).magnitude > 0.30f || MathF.Abs(Dot(rest - P, N)) > size * Math.Clamp(c.Stretch, 1f, 1.8f) * 1.15f + 0.020f) continue;
                var zone = ZoneFor(b, c);
                if (zone == null || HumanoidTissue.ChainOf(zone) != chain) continue;
                c.Radius = 0.002f; c.Amount = 0f; c.Cap = 0f; c.Opening = 0f;
                c.Save();
                done++;
            }
            int row = (int)(P.y / SinkRow);
            foreach (var a in new[] { tissue.pressShare, tissue.mapGone })
                for (int q = Math.Max(0, row - 2); a != null && q <= Math.Min(SinkRows - 1, row + 2); q++)
                    for (int i = (chain * SinkRows + q) * SinkWays * 2, end = i + SinkWays * 2; i < end && i < a.Length; i++) if (a[i] > 0f) { a[i] = 0f; rows++; }
            if (done > 0 || rows > 0)
            {
                if (rows > 0) { tissue.pulpDirty = true; tissue.pressVer54++; tissue.UploadSink(); }
                tissue.packed = false;
                tissue.Version++;
                tissue.Upload();
                tissue.Show();
                smoothedSinceLog += done;
                if (Settings.DebugLog.Value && smoothLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {r.Id}'s torn {r.Zone.name}: {done} wounds and {rows} blown-away spots at the tear smoothed away");
            }
            if (!r.CutEnd) KeepOnBone(r, tissue, chain, P);      // (cut by a blade: nothing blown away round it)
            long sig = LimbSig(b, r.Id, r.Zone.Index);
            foreach (var q in rims) if (q.Id == r.Id && q.Body == r.Body && q.Zone != null && q.Zone.Pointer == r.Zone.Pointer) { q.SmoothSig = sig; q.SmoothAt = now + 0.35f; }
        }
        catch (Exception e) { if (touchErrors++ < 3) Plugin.L.LogWarning($"Sanguine: smoothing a torn limb's wounds: {e.Message}"); }
    }

    private long LimbSig(RagdollBody b, int id, int part) => DentSig(b) * 31L + (tornStates.TryGetValue((id, part), out var st) ? (long)(st.Hurt * 1000f) : 0L);

    // Shot again, the limb's flesh was blown away all round and the game drew his skin in on the bone there, while it
    // stayed whole right at the tear: a ball of flesh on a stick (owner: "this organ thing"). So next to a tear the game's
    // dents may only go so deep on the whole round, deeper the farther from it.
    private int ringsMended;
    private void KeepOnBone(TornRim r, HumanoidTissue tissue, int chain, Vector3 P)
    {
        float before = 0f;
        for (int pass = 0; pass < 4; pass++)
        {
            bool any = false;
            var items = GameWounds.Of(tissue);
            if (!items.There) return;
            int n = items.Count;
            for (int q = -9; q <= 9; q += 2)
            {
                float y = P.y + q * SinkRow, sum = 0f;
                int of = 0;
                Vector2 ax = HumanoidTissue.AxisXZ(chain, y);
                for (int a = 0; a < 6; a++)
                {
                    float c = MathF.Cos(a * 1.0472f), s = MathF.Sin(a * 1.0472f), wide = tissue.RestRadius47(chain, new Vector3(ax.x + c * 0.05f, y, ax.y + s * 0.05f));
                    if (!(wide > 0.012f && wide < 0.14f)) continue;
                    float d = tissue.DrawnAtRest60(chain, new Vector3(ax.x + c * wide, y, ax.y + s * wide));
                    if (!float.IsFinite(d)) continue;
                    sum += Math.Clamp(d / wide, 0f, 1f);
                    of++;
                }
                if (of < 4) continue;
                float gone = sum / of, may = 0.16f + 0.022f * Math.Abs(q);
                if (gone <= may + 0.03f) continue;
                before = Math.Max(before, gone);
                any = true;
                float k = Math.Clamp(may / gone, 0.2f, 0.9f);
                int row = (int)(y / SinkRow);
                foreach (var m in new[] { tissue.pressShare, tissue.mapGone })
                    for (int w = Math.Max(0, row - 1); m != null && w <= Math.Min(SinkRows - 1, row + 1); w++)
                        for (int i = (chain * SinkRows + w) * SinkWays * 2, end = i + SinkWays * 2; i < end && i < m.Length; i++) if (m[i] > 0f) m[i] *= k;
                for (int i = 0; i < n; i++)
                {
                    var c = items[i];
                    if (!(c.Radius > 0.004f && c.Radius < 0.4f) || MathF.Abs(c.Rest.y - y) > c.Radius + 0.01f) continue;
                    Vector3 rest = c.Rest;
                    if (new Vector2(rest.x - ax.x, rest.z - ax.y).magnitude > 0.16f) continue;
                    var zone = ZoneFor(r.Of, c);
                    if (zone == null || HumanoidTissue.ChainOf(zone) != chain) continue;
                    c.Radius *= MathF.Sqrt(k); c.Amount *= k; c.Cap *= k; c.Opening *= k;
                    c.Save();
                }
            }
            if (!any) break;
            tissue.pulpDirty = true; tissue.pressVer54++; tissue.UploadSink();
            tissue.packed = false;
            tissue.Version++;
            tissue.Upload();
            tissue.Show();
        }
        if (before <= 0f) return;
        ringsMended++;
        if (Settings.DebugLog.Value && smoothLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {r.Id}'s torn {r.Zone.name} was shot down to {before * 100f:0}% of the way to the bone all round: flesh put back near the tear");
    }

    // A whole body's skin in the space its mesh rests in: read once, off one without a cut (of one that is cut, the game's
    // own mesh of him still has it whole, only where his bones are in it differs).
    private static List<Vector3> bodySkin, bodySkinN;
    private static List<Vector2> bodySkinUv;
    private static List<BoneHold> bodySkinGrip;                  // .. and which bones hold it
    private readonly struct BoneHold { public readonly int A, B, C, D; public readonly float Wa, Wb, Wc, Wd; public BoneHold(BoneWeight w) { A = w.boneIndex0; B = w.boneIndex1; C = w.boneIndex2; D = w.boneIndex3; Wa = w.weight0; Wb = w.weight1; Wc = w.weight2; Wd = w.weight3; } public float Of(int bone) => (A == bone ? Wa : 0f) + (B == bone ? Wb : 0f) + (C == bone ? Wc : 0f) + (D == bone ? Wd : 0f); }
    private static Matrix4x4[] bodyBinds;
    private static int[] bodyBoneChain;                      // .. and which arm, leg or trunk each bone is part of (the game's chains; -1: not known)
    private static int bodySkinTries;
    private static List<int> bodySkinIx; private static int bodySkinVerts; private static bool bodySkinBroken;      // (Broken: read off one with broken bones)
    private float bodySkinAt;

    // His own: when the game breaks a bone of his (also his breastbone or spine: two shotgun blasts do), the part is in two
    // and it hands the skin past the break to the new piece (FracturePiece.SkinBone).
    private sealed class HisGrip { public int Pieces; public List<BoneHold> Grip; public Matrix4x4[] Binds; public int[] Chains; }
    private readonly Dictionary<int, HisGrip> hisGrips = new();
    private static int PiecesOf(RagdollBody b)
    {
        int n = 0;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) n++;
        }
        return n;
    }
    private HisGrip GripOf(RagdollBody b)
    {
        int pieces = PiecesOf(b);
        if (pieces == 0 && !bodySkinBroken) return new HisGrip { Grip = bodySkinGrip, Binds = bodyBinds, Chains = bodyBoneChain };
        if (hisGrips.TryGetValue(b.Id, out var h) && h.Pieces == pieces) return h;
        h = new HisGrip { Pieces = pieces, Grip = bodySkinGrip, Binds = bodyBinds, Chains = bodyBoneChain };
        if (hisGrips.Count > 40) hisGrips.Clear();
        hisGrips[b.Id] = h;
        try
        {
            var mesh = b.Skin != null ? b.Skin.sharedMesh : null;
            if (mesh == null || bodySkinIx == null || mesh.vertexCount != bodySkinVerts) return h;
            var weights = mesh.boneWeights;
            var binds = mesh.bindposes;
            if (weights == null || weights.Length != bodySkinVerts || binds.Length == 0) return h;
            var grip = new BoneHold[weights.Length];
            for (int i = 0; i < grip.Length; i++) grip[i] = new BoneHold(weights[i]);
            var all = new List<BoneHold>(bodySkinIx.Count);
            foreach (int i in bodySkinIx) all.Add(grip[i]);
            var bb = new Matrix4x4[binds.Length];
            for (int i = 0; i < bb.Length; i++) bb[i] = binds[i];
            var chains = new int[bb.Length];
            for (int i = 0; i < chains.Length; i++) chains[i] = i < bodyBoneChain.Length ? bodyBoneChain[i] : -1;
            var parts = b.Parts;
            string said = "";
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                int k = 0;
                for (var q = z.Piece; q != null && k < 12; q = q.Next, k++)
                {
                    int at = q.SkinBone;
                    if (at >= 0 && at < chains.Length) chains[at] = HumanoidTissue.ChainOf(z);
                    said += $" {z.name}->{at}";
                }
            }
            h.Grip = all; h.Binds = bb; h.Chains = chains;
            if (Settings.DebugLog.Value && openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {b.Id} has {pieces} broken-off pieces of bone under his skin ({said.Trim()}); his skin read again, {bb.Length} bones");
        }
        catch (Exception e) { if (openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: the skin of a body with broken bones can't be read: {e.Message}"); }
        return h;
    }

    private void ReadBodySkin(RagdollBody b, float now)
    {
        if (bodySkin != null && !bodySkinBroken || bodySkinTries >= 6) return;
        bool broken = PiecesOf(b) > 0;
        if (bodySkin != null && broken) return;              // (that one is no better)
        bodySkinTries++;
        try
        {
            var smr = b.Skin;
            var mesh = smr != null ? smr.sharedMesh : null;
            if (mesh == null) return;
            var verts = ReadV3(mesh.vertices);
            var norms = ReadV3(mesh.normals);
            var maps = ReadV2(mesh.uv);
            var binds = mesh.bindposes;
            int n = verts.Length;
            if (n < 300 || binds.Length == 0) return;
            var p = new Vector3[n];
            var nn = new Vector3[n];
            for (int i = 0; i < n; i++) p[i] = verts[i];
            bool own = norms != null && norms.Length == n, uv = maps != null && maps.Length == n;
            var ix = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = ReadTris(mesh, s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = t[i], c = t[i + 1], d = t[i + 2];
                    ix.Add(a); ix.Add(c); ix.Add(d);
                    if (own) continue;
                    var f = Cross(p[c] - p[a], p[d] - p[a]);
                    nn[a] += f; nn[c] += f; nn[d] += f;
                }
            }
            if (ix.Count < 900) return;
            var at = new List<Vector3>(ix.Count);
            var ways = new List<Vector3>(ix.Count);
            var where = uv ? new List<Vector2>(ix.Count) : null;
            foreach (int i in ix) { at.Add(p[i]); ways.Add(own ? (Vector3)norms[i] : Unit(nn[i])); where?.Add(maps[i]); }
            try
            {
                var weights = mesh.boneWeights;
                if (weights != null && weights.Length == n)
                {
                    var grip = new BoneHold[n];
                    for (int i = 0; i < n; i++) grip[i] = new BoneHold(weights[i]);
                    bodySkinGrip = new List<BoneHold>(ix.Count);
                    foreach (int i in ix) bodySkinGrip.Add(grip[i]);
                }
            }
            catch (Exception e) { bodySkinGrip = null; Plugin.L.LogInfo($"Sanguine: which bones hold his skin can't be read (wounds don't bend with him): {e.Message}"); }
            bodyBinds = new Matrix4x4[binds.Length];
            for (int i = 0; i < binds.Length; i++) bodyBinds[i] = binds[i];
            bodyBoneChain = new int[binds.Length];
            Array.Fill(bodyBoneChain, -1);
            var bones = smr.bones;
            var parts = b.Parts;
            for (int i = 0; bones != null && i < bones.Length && i < binds.Length; i++)
                for (int q = 0; parts != null && bones[i] != null && q < parts.Count; q++)
                {
                    var z = parts[q];
                    if (z != null && z.Body != null && z.Body.transform.Pointer == bones[i].Pointer) { bodyBoneChain[i] = HumanoidTissue.ChainOf(z); break; }
                }
            bodySkinIx = ix;
            bodySkinVerts = n;
            bodySkinBroken = broken;
            bodySkinN = ways;
            bodySkinUv = where;
            bodySkin = at;
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: a whole body's skin read off body {b.Id}: {ix.Count / 3} triangles, {binds.Length} bones (on the trunk, arms and legs: {string.Join(" ", bodyBoneChain)}), {(uv ? "with" : "WITHOUT")} its place on the skin map");
        }
        catch (Exception e) { Plugin.L.LogInfo($"Sanguine: a whole body's skin can't be read: {e.Message}"); }
    }
    private static int BoneAmong(SkinnedMeshRenderer smr, Transform t)
    {
        var bones = smr != null ? smr.bones : null;
        for (int i = 0; bones != null && t != null && i < bones.Length; i++) if (bones[i] != null && bones[i].Pointer == t.Pointer) return i;
        return -1;
    }

    // ================================================================ hanging by a strip

    private void UpdateLimbs(float dt, float now)
    {
        UpdateLoose(now);
        if (moved.Count > 0)
        {
            foreach (var (r, m) in moved)
            {
                if (r.Bone == null) continue;
                MakeRim(r, m);
                if (r.Trunk == 0) AddBump(r);
                if (r.Back is { } was) { r.Back = null; MakeSleeve(r, was, now); }
                RimLook(r, 0f);
            }
            moved.Clear();
        }
        if (limbsBroken || tornMat == null) return;
        if (bodySkin == null && LimbsK > 0f && (now >= bodySkinAt || now < bodySkinAt - 3f))
        {
            bodySkinAt = now + 1f;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
                var cut = HumanoidCut.Of(b);
                if (cut != null && cut.Slices != null && cut.Slices.Count > 0) continue;
                ReadBodySkin(b, now);
                break;
            }
        }
        if (endsToSay.Count > 0) try { SayEnds(now); } catch (Exception e) { endsToSay.Clear(); Plugin.L.LogInfo($"Sanguine: trunk ends: {e.Message}"); }
        WatchJoints(now);                                    // (187: come apart at a joint with nothing of ours to close it)
        UpdatePartCuts(now);
        UpdateCovers(now);
        UpdateClothes(now); UpdateApart(now);                // (185: his shirt and jeans) (152) skin drawn out between his pieces
        if (stretchWatches.Count > 0) UpdateStretchWatches(now);
        if (limbJobs.Count == 0 && limbTears.Count == 0 && hangings.Count == 0 && strips.Count == 0)
        {
            // (torn heads are looked after where skulls are emptied: limbs alone never get there)
            if (rims.Count > 0 && (now >= limbBodiesAt || now < limbBodiesAt - 1f)) { limbBodiesAt = now + 0.5f; ListBodiesHere(); RimsOfGoneBodies(); }
            return;
        }
        try
        {
            // (one at a time on a body: the next once the game has drawn the last)
            for (int i = 0; i < limbJobs.Count; i++)
            {
                var j = limbJobs[i];
                bool wait = now < j.NotBefore || (j.Since > 0f && StillFast(j.Zone?.Body, j.Since, now, j.Why == "the train" ? 1.8f : 0.35f));
                foreach (var q in limbTears) wait |= q.Id == j.Id && now - q.Born < (j.Quick && q.Quick && q.Zone?.Pointer != j.Zone?.Pointer ? 0.05f : 0.6f);
                if (wait) continue;
                limbJobs.RemoveAt(i);
                if (j.Hand) CutHand(j, now); else CutLimb(j, now);
                break;
            }
            // (186: several at once took 17-21 ms of one frame: after 3 ms the rest a frame later)
            long ends0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = limbTears.Count - 1; i >= 0; i--)
            {
                StepLimbTear(i, now);
                if (i > 0 && (System.Diagnostics.Stopwatch.GetTimestamp() - ends0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency > 3.0) { endsPutOffSL++; break; }
            }
            if (now >= limbBodiesAt || now < limbBodiesAt - 1f)
            {
                limbBodiesAt = now + 0.5f;
                ListBodiesHere();
                RimsOfGoneBodies();
                hangings.RemoveAll(h => !bodiesHere.Contains((h.Body, h.Id)));
                for (int i = strips.Count - 1; i >= 0; i--) if (!bodiesHere.Contains((strips[i].Body, strips[i].Id))) { DropStrip(strips[i]); strips.RemoveAt(i); }
            }
            // the pull of the strips: once for every step the game's physics took
            float fixedNow = Time.fixedTime, took = fixedNow - limbFixedAt;
            limbFixedAt = fixedNow;
            if (took > 0f && dt > 0f)
                for (int i = hangings.Count - 1; i >= 0; i--) Pull(hangings[i], Math.Min(took, 0.05f), now);
            for (int i = strips.Count - 1; i >= 0; i--) if (!StepStrip(strips[i], dt, now)) { DropStrip(strips[i]); strips.RemoveAt(i); }
        }
        catch (Exception e) { LimbsFail(e); }
    }

    private void Pull(Hanging h, float dt, float now)
    {
        if (h.A == null || h.A.WasCollected || h.B == null || h.B.WasCollected || h.Ta == null || h.Tb == null) { hangings.Remove(h); return; }
        Vector3 a = h.Ta.TransformPoint(h.La), b = h.Tb.TransformPoint(h.Lb), d = b - a;
        float len = d.magnitude;
        if (!IsFiniteV(d) || len > 1.5f) { Snap(h, default, now, "torn off"); return; }
        float over = len - h.Rest, most = h.Most;
        hangMost = Math.Max(hangMost, over);
        if (over > 0.085f && now - h.Born > 0.4f) { Snap(h, d * (2f / len), now, "pulled off"); return; }
        Vector3 va = h.A.GetPointVelocity(a), vb = h.B.GetPointVelocity(b);
        if (over > 0f && len > 1e-4f)
        {
            d = d / len;
            // (back to its length within 70 ms, never a bounce)
            float want = -over / 0.07f, rel = Dot(vb - va, d), need = want - rel;
            // as much as those two ends really weigh that way (a limb held by its end gives way far more easily than by
            // its middle: pushed by its whole weight it shook), and what hangs on it carried as soon as it is stretched
            float push = need < 0f ? -need * 0.8f / (Gives(h.A, a, d) + Gives(h.B, b, d)) : 0f;
            push += h.Mass * 9.81f * dt * Math.Max(0f, -d.y) * Math.Min(1f, over / 0.015f);
            push = Math.Min(push, most * dt * (1f + over / 0.05f));
            if (push > 0f)
            {
                h.B.AddForceAtPosition(d * -push, b, ForceMode.Impulse);
                h.A.AddForceAtPosition(d * push, a, ForceMode.Impulse);
            }
        }
        // skin is tough to twist: it doesn't spin on and on
        Vector3 spin = (Vector3)h.B.angularVelocity - h.A.angularVelocity;
        if (IsFiniteV(spin) && spin.sqrMagnitude > 0.01f) h.B.AddTorque(spin * (-2.2f * dt), ForceMode.VelocityChange);
    }

    // how fast a push of 1 Ns at p along d makes that place of it move
    private static float Gives(Rigidbody rb, Vector3 p, Vector3 d)
    {
        var turn = rb.rotation * rb.inertiaTensorRotation;
        Vector3 c = Cross(p - (Vector3)rb.worldCenterOfMass, d), l = Quaternion.Inverse(turn) * c, i = rb.inertiaTensor;
        return 1f / Math.Max(rb.mass, 0.05f) + l.x * l.x / Math.Max(i.x, 1e-5f) + l.y * l.y / Math.Max(i.y, 1e-5f) + l.z * l.z / Math.Max(i.z, 1e-5f);
    }

    // the strip gives: off it goes, a rag of skin left on either end
    private void Snap(Hanging h, Vector3 push, float now, string why)
    {
        if (!hangings.Remove(h)) return;
        limbsSnappedSinceLog++;
        if (tornStates.TryGetValue((h.Id, h.Part), out var st)) st.Done = 2;
        if (h.Ta == null || h.Tb == null) { if (h.Strip != null && strips.Remove(h.Strip)) DropStrip(h.Strip); return; }
        Vector3 a = h.Ta.TransformPoint(h.La), b = h.Tb.TransformPoint(h.Lb), m = (a + b) * 0.5f;
        if (h.Strip != null && strips.Remove(h.Strip))
        {
            var s = h.Strip;
            DropStrip(s);
            float part = 0.35f + 0.3f * Rand();
            var one = MakeStrip(s.A, null, s.La, s.Na, s.Ra, default, default, default, h.Wide * 0.9f, h.R, (h.Rest + 0.02f) * (0.4f + part), s.Seed + 0.31f, true, h.Of, s.Skin, now);
            var two = MakeStrip(s.B, null, s.Lb, s.Nb * -1f, s.Rb, default, default, default, h.Wide * 0.8f, h.R, (h.Rest + 0.02f) * (1.4f - part), s.Seed + 0.62f, true, h.Of, s.Skin, now);
            foreach (var q in new[] { one, two }) if (q != null) { q.P = m; q.V = RandomDir() * 0.5f; }
        }
        if (push.sqrMagnitude > 0f && h.B != null && !h.B.WasCollected) h.B.AddForce(push * 0.5f, ForceMode.VelocityChange);
        HeadBlood(m, Vector3.up * 0.3f + RandomDir() * 0.5f, 0.9f, 14, now);
        GoreSound(GoreMix.Kind.Pull, m, 0.85f, 1.05f);
        NoteBleeding(m);
        foreach (var r in rims) if (r.Zone != null && r.Id == h.Id && r.Zone.Index == h.Part && h.Alive && r.Bone != null && r.Bone.Pointer == h.Ta.Pointer && now - h.Born < 20f) { r.Pulses = Math.Max(r.Pulses, 3); r.PulseAt = now + 0.1f; }
        if (Settings.DebugLog.Value && limbLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {h.Id}'s {h.Name} {why} after hanging {now - h.Born:0.0} s by a strip ({((b - a).magnitude - h.Rest) * 100f:0.0} cm over its length)");
    }

    private Strip MakeStrip(Transform a, Transform b, Vector3 la, Vector3 na, Vector3 ra, Vector3 lb, Vector3 nb, Vector3 rb, float half, float curve, float rest, float seed, bool tip, RagdollBody of, Color skin, float now)
    {
        if (a == null || of == null || of.WasCollected) return null;
        while (strips.Count >= 24) { DropStrip(strips[0]); strips.RemoveAt(0); }
        var s = new Strip { A = a, B = b, La = la, Na = na, Ra = ra, Lb = lb, Nb = nb, Rb = rb, Rest = rest, Seed = seed, Born = now, DripAt = now + 0.2f, Skin = skin, Of = of, Body = of.Pointer, Id = of.Id, Shape = new FleshStrap(half, curve, rest, seed, tip) };
        int n = s.Shape.Flat.Length;
        var v = new Il2CppStructArray<UnityEngine.Vector3>(n);
        var uv = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var uv2 = new Il2CppStructArray<UnityEngine.Vector2>(n);
        s.Nil = new Il2CppStructArray<UnityEngine.Vector3>(n);
        s.Til = new Il2CppStructArray<UnityEngine.Vector4>(n);
        s.Off = new Vector4[n];
        RawArraysOk(v);
        CopyIn(s.Shape.Flat, v, n);
        CopyIn(s.Shape.Uv, uv, n);
        CopyIn(s.Shape.Uv2, uv2, n);
        s.Mesh = new Mesh { name = "CarlFlowStrip", hideFlags = HideFlags.HideAndDontSave };
        s.Mesh.MarkDynamic();
        s.Mesh.vertices = v;
        s.Mesh.uv = uv;
        s.Mesh.uv2 = uv2;
        s.Mesh.triangles = s.Shape.T;
        s.Mesh.bounds = new Bounds(la, new UnityEngine.Vector3(0.6f, 0.6f, 0.6f));
        s.Go = new GameObject("CarlFlowStrip") { layer = a.gameObject.layer };
        if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
        s.Go.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(s.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        s.Mr = new MeshRenderer(s.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = s.Mesh;
        s.Mr.sharedMaterial = tornMat;
        s.Mr.shadowCastingMode = goreShadowsOff ? ShadowCastingMode.Off : ShadowCastingMode.On;
        s.Mr.receiveShadows = true;
        s.Mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        s.P = a.TransformPoint(la + na * rest);
        strips.Add(s);
        // (how far each point is from where it lies in the mesh is in the tangents: 1 = all of it)
        TornLook(s.Mr, s.Seed, 100f, s.Born, s.Skin, default, 1f);
        return s;
    }

    private bool StepStrip(Strip s, float dt, float now)
    {
        if (s.A == null || s.Go == null || (s.Shape == null)) return false;
        bool loose = s.Rb.sqrMagnitude < 0.5f;
        if (!loose && s.B == null) return false;
        s.Go.transform.SetPositionAndRotation(s.A.position, s.A.rotation);
        Vector3 b, nb, rb;
        if (loose)
        {
            Vector3 w = s.A.TransformPoint(s.La), o = s.A.TransformDirection(s.Na);
            if (dt > 0f)
            {
                // a weight on a string; its root stands out a little
                float h = Math.Min(dt, 0.04f);
                s.V += (Vector3.down * 9.81f + (w + o * (s.Rest * 0.7f) - s.P) * 45f) * h;
                s.V = s.V * MathF.Exp(-5f * h);
                s.P += s.V * h;
                var d = s.P - w;
                float l = d.magnitude;
                if (!(l < 3f)) { s.P = w + o * s.Rest; s.V = default; }
                else if (l > s.Rest) { d = d / l; s.P = w + d * s.Rest; float away = Dot(s.V, d); if (away > 0f) s.V -= d * away; }
                // (not into the limb it hangs on)
                float inside = Dot(s.P - w, o);
                if (inside < 0.004f) s.P += (Vector3)s.A.TransformDirection(s.Ra) * Math.Min(0.004f, (0.004f - inside) * 0.3f);
            }
            b = s.A.InverseTransformPoint(s.P);
            nb = Unit(b - s.La);
            rb = s.Ra;
        }
        else
        {
            b = s.A.InverseTransformPoint(s.B.TransformPoint(s.Lb));
            nb = s.A.InverseTransformDirection(s.B.TransformDirection(s.Nb));
            rb = s.A.InverseTransformDirection(s.B.TransformDirection(s.Rb));
        }
        if (!IsFiniteV(b)) return false;
        if (!s.Drawn || (b - s.WasP).sqrMagnitude > 1e-7f || (nb - s.WasN).sqrMagnitude > 1e-5f)
        {
            s.Drawn = true;
            s.WasP = b;
            s.WasN = nb;
            s.Shape.Pose(s.La, s.Na, s.Ra, b, nb, rb, s.Rest, loose ? 0.6f : 1f);
            int n = s.Off.Length;
            for (int i = 0; i < n; i++) { var q = s.Shape.Off[i]; s.Off[i] = new Vector4(q.x, q.y, q.z, 1f); }
            CopyIn(s.Shape.N, s.Nil, n);
            CopyIn(s.Off, s.Til, n);
            s.Mesh.normals = s.Nil;
            s.Mesh.tangents = s.Til;
        }
        if (now >= s.ColorAt || now < s.ColorAt - 1f)
        {
            s.ColorAt = now + 0.25f;
            if (s.Of == null || s.Of.WasCollected) return false;
            var c = SkinColor(s.Of);
            if (MathF.Abs(c.r - s.Skin.r) + MathF.Abs(c.g - s.Skin.g) + MathF.Abs(c.b - s.Skin.b) > 0.004f) { s.Skin = c; TornLook(s.Mr, s.Seed, 100f, s.Born, c, default, 1f); }
        }
        if (dt > 0f && now >= s.DripAt && now - s.Born < 35f)
        {
            s.DripAt = now + (0.12f + 0.03f * (now - s.Born)) * (0.5f + Rand());
            Vector3 p = s.A.TransformPoint(s.Shape.At(rng.Next(s.Off.Length)));
            if (IsFiniteV(p) && FlyBudget()) Droplets.Launch(p, default, 0.0026f + 0.0014f * Rand(), BloodDroplets.Kind.Drip, 0.06f + 0.08f * Rand());
        }
        return true;
    }

    private static void DropStrip(Strip s)
    {
        if (s.Go != null) UnityEngine.Object.Destroy(s.Go);
        if (s.Mesh != null) UnityEngine.Object.Destroy(s.Mesh);
        s.Shape = null;
    }

    private void ClearLimbs()
    {
        foreach (var s in strips) DropStrip(s);
        strips.Clear();
        hangings.Clear();
        limbTears.Clear();
        limbJobs.Clear();
        tornStates.Clear();
        handStates.Clear();
        handGeos.Clear();
        looseBodies.Clear();
        limbCutAt.Clear();
        letGameTear.Clear();
        limbCutsMade.Clear();
        ClearRips();
        foreach (var o in opens) DropSeen(o);
        opens.Clear();
        ClearBurns();
        ClearCrushSheets();
        HoledBodies.Clear();
        tissueOff.Clear();
        ClearCrush();
    }

    private string LimbStatus()
    {
        int of = 0;
        foreach (var r in rims) if (r.Zone != null && !r.Wound) of++;
        string s = limbsBroken ? "limbs can't be torn off" : $"limbs torn off {limbsOffSinceLog}, left hanging {limbsHungSinceLog}, come off the strip {limbsSnappedSinceLog}, not cut by the game {limbsUncutSinceLog}, cuts that landed elsewhere {planesMovedSinceLog}, faces found by one another {facesPairedSinceLog} (torn ends {of}, hanging now {hangings.Count}, strips {strips.Count}; {SleeveStatus()}; stretched at most {hangMost * 100f:0.0} cm; {HandStatus()}; flesh put back round the bone {ringsMended}x; {CleanStatus()}; {AskStatus()};{LooseStatus()}); {CrushStatus()}; {OpenStatus()}";
        ringsMended = 0;
        limbsOffSinceLog = limbsHungSinceLog = limbsSnappedSinceLog = limbsUncutSinceLog = planesMovedSinceLog = facesPairedSinceLog = 0;
        hangMost = 0f;
        return s;
    }
}
