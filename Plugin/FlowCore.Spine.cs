using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (96) His spine pulled out (owner's pick from the list; setting SpinePulledOut). A blast or a shotgun close by that would
/// burst his head may tear it off whole at the neck instead (more often when it hit low on his head), and it drags the top of
/// his spine out with it: a string of vertebrae (OrganShapes.Vertebra: his neck's, the bottom one of his neck, the top of his
/// back; drawn by the flesh chunks' shader as kind 5) and his spinal cord (a Tail of FlowCore.Strands.cs) hanging from the
/// base of his skull, swinging, dripping, lying on the floor, shreds of muscle hanging off it.
/// The cut through his neck is the game's own blade (Chop), then both ends are torn ends of ours (FlowCore.Limbs.cs, a LimbTear
/// with Neck and SpineOut): his neck with the torn hole his backbone came out of (TornLimb.Rim spineOut 1), the head's end a
/// torn socket the vertebrae hang out of (2). The head stays whole: the caves in it stay (HeadState.SpineOff).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SpineJob
    {
        public RagdollBody B; public int Id;
        public Vector3 Way, At, Sn;                          // the blast's way; where it would have burst, and its way, if the neck can't be cut
        public List<(Vector3 P, float R)> Holes;
        public float Hard, Chance; public bool Alive, Blast; public string Why;
        public bool Ripped;                                  // (168) pulled off, not blown off (FlowCore.Rip.cs): it slides out of his neck as the last strings give
        public bool Plain; public IntPtr Site;               // (98) the game's own tear at his neck taken over (FlowCore.Limbs.Ask.cs): no spine, no pop
    }
    private sealed class Spine
    {
        public LampLit Lit; public float LitAt; public readonly List<MeshRenderer> Mrs = new();      // (158) the lamps' light on it (FlowCore.Lamps.cs)
        public RagdollBody B; public IntPtr Body; public int Id;
        public Transform HeadT, StumpT;                      // what came off (the head), what stays (his neck)
        public Vector3 LocA, LocOut, LocFront;               // on the head: where it comes out, the way out (down his neck), his front
        public Vector3 SLocA, SLocIn;                        // in his neck: where the hole opens, the way down into it
        public int N;                                        // vertebrae
        public int[] Shape;
        public Vector3[] X, Old;                             // X[0] on his skull, X[i + 1] the bottom of vertebra i
        public float[] L, FloorY;
        public float S, Seed, Born, Total, FloorAt, DripAt, Lowest = 9f;
        public bool AllOut, Said;
        public float HoldFor = 0.45f;                        // how long at most it is still in his neck
        public Rigidbody HeadRb;                             // (97: its speed held down its first moment: it pops off, not flies)
        public int Still; public Vector3 StillA;             // (97: frames it has hardly moved; where his skull was when it came to rest)
        public bool Frozen; public Vector3 StillOut, PrevA;  // (98: at rest it is held in his skull's own space, as one piece with it)
        public Vector3[] Loc;
        public GameObject[] Go;
        public Tail Cord;
        public readonly List<Tail> Tags = new();
        public readonly List<Strand> Ties = new();
    }

    private readonly List<SpineJob> spineJobs = new();
    private readonly List<Spine> spines = new();
    private readonly Dictionary<int, float> spineAt = new();
    private readonly OrganShape[] vertShapes = new OrganShape[OrganShapes.Vertebrae];
    private Mesh[] vertMeshes;
    private System.Threading.Thread vertThread;
    private volatile string vertError;
    private GameObject spineRoot;
    private bool spinesBroken;
    private float spineBodiesAt;
    private int spinesSinceLog, spinesBurstSinceLog, spineFloorSinceLog, spineDripsSinceLog, spineLogs, spineRestSinceLog, spineWokeSinceLog;
    private const int MaxSpines = 6;

    private static float SpineK => Math.Clamp(Settings.Gore(Settings.SpinePulledOut), 0f, 3f);
    private bool VertsReady => vertMeshes != null && vertMeshes[0] != null && vertMeshes[1] != null && vertMeshes[2] != null;
    private bool SpineTornLately(int id, float now) => spineAt.Count > 0 && spineAt.TryGetValue(id, out float at) && now - at < 3f && now >= at;

    // ================================================================ when

    // A head about to burst (HeadShot, kind Burst, by pellets or a blast) may be torn off at his neck instead: true = it is
    // (the cut follows in UpdateSpines, this frame; if his neck can't be cut, it bursts after all)
    private bool SpineTears(RagdollBody b, int id, HeadState h, Vector3 at, Vector3 way, float cc, bool pellets, bool blast, float now, bool holed = false)
    {
        float k = SpineK;
        if (k <= 0f || spinesBroken || chunkMat == null || bladeFailed || limbsBroken || tornMat == null) return false;
        if (h.Done > 0 || h.Off || h.Hinged || b.Head == null || b.Chest == null || b.Head.Body == null) return false;
        foreach (var j in headJobs) if (j.Id == id) return false;
        foreach (var j in spineJobs) if (j.Id == id) return false;
        HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
        // (hit low on his head, under its middle: the blast takes it off at the neck more often)
        bool low = Dot(at - hc, up) < -0.02f;
        // (97: owner, "much too often if you shoot low": was 0.22 x 1.6 for pellets, 0.5 x 1.6 for a blast)
        float chance = Math.Min(0.75f, (blast ? 0.32f : 0.12f) * (low ? 1.3f : 1f) * k);
        if (Rand() >= chance)
        {
            if (Settings.DebugLog.Value && spineLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {id}'s head {(holed ? "blown open where it was hit" : "bursts")}, not torn off at the neck (chance {chance * 100f:0}%{(low ? ", hit low" : "")})");
            return false;
        }
        // (as it would have burst, if his neck can't be cut)
        Vector3 e = Unit(at - hc), sn = Unit(e + up * 0.30f + RandomDir() * 0.10f);
        var holes = new List<(Vector3, float)>();
        foreach (var w in burstBuf) if (w.Head) holes.Add((w.P, MathF.Pow(w.Cc * 1e-6f / 2.09f, 1f / 3f)));
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        spineJobs.Add(new SpineJob
        {
            B = b, Id = id, Way = way.sqrMagnitude > 0.5f ? Unit(way) : up, At = hc - sn * 0.022f, Sn = sn, Holes = holes,
            Hard = Math.Clamp(cc / 150f, 0.6f, 1.6f) * (blast ? 1.25f : 1f), Chance = chance, Alive = alive, Blast = blast, Why = blast ? "an explosion" : "a shotgun"
        });
        h.Off = true; h.SpineOff = true;
        h.Done = (int)HeadBreak.Burst;
        h.Hurt = 0f;
        h.BrokeAt = now;
        spineAt[id] = now;
        LetLooseOf(id);                                      // (what stuck in it comes free)
        // (the head goes whole: the blast's wounds in it stay small, else the game's gore shows on it)
        try { QuietHead(b, id); } catch { }
        return true;
    }

    // ================================================================ each frame

    private void UpdateSpines(float dt, float now)
    {
        if (spinesBroken) return;
        try
        {
            if (SpineK > 0f) ShapeVertebrae();
            for (int i = 0; i < spineJobs.Count; i++)
            {
                var j = spineJobs[i];
                try { TearSpine(j, now); }
                catch (Exception e)
                {
                    // (his head is marked as gone: it still has to burst, else it stays whole for good)
                    spinesBroken = true;
                    Plugin.L.LogWarning($"Sanguine: spines pulled out turned off (tearing body {j.Id}'s head off at the neck failed): {e}");
                    try { NoSpine(j, "that failed", now); } catch { }
                }
            }
            spineJobs.Clear();
            if (spinesBroken) { ClearSpines(); return; }
            if (spines.Count == 0) return;
            Shader.SetGlobalVector(Id("_CFChunkT"), new Vector4(now, Math.Max(20f, Settings.OxidiseTime()), 0f, 0f));
            // (a CARL deleted from the level takes his along)
            if (now >= spineBodiesAt || now < spineBodiesAt - 1f)
            {
                spineBodiesAt = now + 0.25f;
                ListBodiesHere();
                for (int i = spines.Count - 1; i >= 0; i--)
                    if (!bodiesHere.Contains((spines[i].Body, spines[i].Id))) { DropSpine(spines[i]); spines.RemoveAt(i); }
            }
            while (spines.Count > MaxSpines) { DropSpine(spines[0]); spines.RemoveAt(0); }
            if (dt <= 0f) return;
            dt = Math.Min(dt, 0.05f);
            for (int i = spines.Count - 1; i >= 0; i--)
                if (!StepSpine(spines[i], dt, now)) { DropSpine(spines[i]); spines.RemoveAt(i); }
        }
        catch (Exception e)
        {
            spinesBroken = true;
            Plugin.L.LogWarning($"Sanguine: spines pulled out turned off: {e}");
            // (heads waiting to be torn off burst as they would have)
            foreach (var j in spineJobs.ToArray()) { try { NoSpine(j, "spines turned off", now); } catch { } }
            ClearSpines();
        }
    }

    // ================================================================ the tear

    private void TearSpine(SpineJob j, float now)
    {
        var b = j.B;
        int id = j.Id;
        if (b == null || b.WasCollected || b.Id != id || !Settings.GoreOn) return;
        var head = b.Head;
        var chest = b.Chest;
        if (head == null || head.Body == null || chest == null || chest.Body == null) { NoSpine(j, "no head or chest", now); return; }
        HeadFrame(b, head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd);
        var t = HumanoidTissue.Of(b);
        FindNeck(t, head, chest, hc, up, out Vector3 p, out Vector3 axis, out float neckR, out string how);
        // the cut: across his neck, leaning a little with the blast; his shoulders and trunk all on the side that stays
        var flat = j.Way - axis * Dot(j.Way, axis);
        Vector3 n = flat.sqrMagnitude > 0.01f ? Unit(axis + Unit(flat) * 0.12f) : axis;
        Span<Vector3> lies = stackalloc Vector3[4];
        int parts = TrunkLies(b, hc, lies);
        float past = NeckPast(p, n, hc, right, up, fwd, lies, parts);
        if (past >= -0.01f) { n = axis; past = NeckPast(p, n, hc, right, up, fwd, lies, parts); }
        for (int tries = 0; tries < 2 && past >= -0.01f; tries++) { p += axis * 0.015f; past = NeckPast(p, n, hc, right, up, fwd, lies, parts); }
        // (170: owner, "it doesnt show our gore if you forcefully rip it off", hung and pulled down, or by CARL Strength: his neck bent or drawn out,
        // the checks above were off by 1-90 mm and the game had its way, twice in his log at 0.1 and 0.3 cm). One pulled off is always cut: the
        // game carries the plane on through him as he is built, so what counts is that it lies under his head, square to it
        if (past >= -0.01f && (j.Ripped || j.Plain)) { BentNeck(ref p, out n, axis, hc, right, up, fwd, lies, parts, ref past, ref how); necksBentSinceLog++; }
        if (past >= -0.01f) { NoSpine(j, $"his trunk would be cut too ({past * 100f:0.0} cm past the cut; {how})", now); return; }
        var move = flat.sqrMagnitude > 0.01f ? Unit(flat) : Unit(Cross(n, right));
        move = Unit(move - n * Dot(move, n));
        float half = Math.Clamp(neckR * 1.25f + 0.015f, 0.055f, 0.11f), lead = neckR + 0.010f;
        string words = "";
        HitZone zone = head;
        // (his neck may be his head's part or his chest's: the game books a blade through it on either. That one alone first,
        // then whatever the blade meets there; once more 2 cm higher if nothing)
        int made = 0;
        float gap = j.Ripped ? JointGap(head.Joint) : 0f;    // (185: before the cut: the joint goes with it)
        for (int up2 = 0; up2 < 2 && made <= 0; up2++)
        {
            if (up2 > 0) p += axis * 0.02f;
            zone = head;
            made = Chop(b, head.Body, p, n, move, half, true, false, ref words, lead);
            if (made <= 0) { zone = chest; made = Chop(b, chest.Body, p, n, move, half, true, false, ref words, lead); }
            if (made <= 0) { zone = head; made = Chop(b, null, p, n, move, half, true, true, ref words, lead); }
        }
        if (made <= 0) { NoSpine(j, $"the game's blade cut nothing there ({words}; {how})", now); return; }
        // the two sides: his neck (stays) and what came off
        if (!CutSides(b, zone, p, n, out Rigidbody a, out Rigidbody d) && !CutSides(b, zone == head ? chest : head, p, n, out a, out d)) { a = chest.Body; d = head.Body; }
        if (Dot((Vector3)chest.transform.position - p, n) > 0f && Dot(hc - p, n) < 0.02f) { n = n * -1f; (a, d) = (d, a); }
        if (a == null || d == null || a.Pointer == d.Pointer) { NoSpine(j, "no two pieces after the cut", now); return; }
        var seg = zone.SegmentBodyAt(p);
        if (seg == null) seg = zone.Body;
        var frame = seg.transform;
        var side = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        var tear = new LimbTear
        {
            B = b, Zone = zone, Id = id, Seg = seg, P = frame.InverseTransformPoint(p), N = Unit(frame.InverseTransformDirection(n)), Side = Unit(frame.InverseTransformDirection(side)), Way = n,
            Hard = j.Hard, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + 3f, Alive = j.Alive, Parted = true, Neck = true, SpineOut = !j.Plain, Stump = a, Off = d, Gap = gap
        };
        PiecesAtCut(tear, p, n);
        limbTears.Add(tear);
        try { DropOpensAcross(b, id, p, n); } catch { }
        WatchLoose(b, id, now);
        if (j.Plain)
        {
            // (98) the game's own tear at his neck, ours now: torn neck ends, no spine; the head only parts (the shot pushed it already)
            LetLooseOf(id);
            try { QuietHead(b, id); } catch { }
            var pv = n * (0.25f + 0.2f * Rand()) + Vector3.up * 0.1f;
            try { var was = (Vector3)d.linearVelocity; if (IsFiniteV(was) && was.magnitude < 3f) d.linearVelocity = was + pv; } catch { }
            HeadBlood(p + n * 0.01f, n, 0.7f, (int)(35f * j.Hard), now);
            GoreSound(GoreMix.Kind.Burst, p, 0.9f, 0.95f);
            NoteBleeding(p);
            try { if (!b.Dead) b.Kill(); } catch { }
            if (j.Ripped) HoldRip(a, d, p, n, Math.Max(0.03f, neckR * 0.85f), 1f, id, "his neck", false, now);
            else if (StrandK > 0f) Between(a.transform, d.transform, p, n, Math.Max(0.03f, neckR * 0.8f), 8f, StrandK, now, id, "his head torn off at the neck by the game's own tear", 1);
            if (spineLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {id}'s head TORN OFF at the neck by {j.Why}: taken over, torn neck ends of ours; the game's cut through his {zone.name}: {words} (neck {neckR * 100f:0.0} cm thick, cut {-Dot(p - hc, up) * 100f:0.0} cm under the head's middle, {how})");
            return;
        }

        // it pops off: the head and whatever came off with it (97: owner, "it sends the head flying, it should sort of pop off": was
        // 2-4 m/s along the shot and off his neck; now a jerk off his neck, a little up, ~0.8-1.4 m/s, and a slower turn)
        var v = (n * (0.55f + 0.35f * Rand()) + move * (0.20f + 0.25f * Rand()) + Vector3.up * (0.35f + 0.25f * Rand())) * Math.Clamp(j.Hard, 0.8f, 1.3f);
        if (j.Ripped) v = n * 0.12f;                         // (168: whatever pulls at it goes on pulling)
        var thrown = new HashSet<IntPtr>();
        void Fling(Rigidbody rb)
        {
            if (rb == null || thrown.Contains(rb.Pointer) || rb.Pointer == a.Pointer) return;
            Vector3 c = rb.worldCenterOfMass;
            if (!IsFiniteV(c) || Dot(c - p, n) < 0.004f || (c - p).magnitude > 0.4f) return;
            thrown.Add(rb.Pointer);
            // (the shot's own push on it kept only in part: else the blast alone sent it across the room)
            try { var was = (Vector3)rb.linearVelocity; if (IsFiniteV(was)) rb.linearVelocity = was * (j.Ripped ? 0.8f : 0.3f) + v; else rb.AddForce(v, ForceMode.VelocityChange); }
            catch { rb.AddForce(v, ForceMode.VelocityChange); }
            try { rb.angularVelocity = (Vector3)rb.angularVelocity * 0.3f; } catch { }
            if (!j.Ripped) rb.AddTorque(RandomDir() * (1.5f + 1.5f * Rand()), ForceMode.VelocityChange);
        }
        Fling(d);
        Fling(head.Body);
        int pk = 0;
        for (var q = head.Piece; q != null && pk < 12; q = q.Next, pk++) Fling(q.Body);

        // blood, bits, the sound of it
        HeadBlood(p + n * 0.01f, Unit(n + move * 0.4f), 0.9f, (int)(55f * j.Hard), now);
        if (BlastSprayK > 0f && !j.Ripped) Cloud(p, Unit(n + move * 0.5f), 2.5f * BlastSprayK, 1f, 0.6f, now);
        GoreSound(ShotNow(b, now) ? GoreMix.Kind.Blast : GoreMix.Kind.Burst, p, 1.2f, 0.9f);
        GoreSoundLater(0.10f, GoreMix.Kind.Pull, p, 1.0f, 0.65f);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
        {
            int bits = (int)((j.Ripped ? 3f : 8f) * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)));
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            for (int i = 0; i < bits; i++)
            {
                var bv = (Unit(n * 0.6f + move * 0.5f + RandomDir() * 0.7f) * (0.6f + 1.4f * Rand()) + Vector3.up * (0.3f * Rand())) * far;
                Throw(p + RandomDir() * 0.02f, bv, 0.006f + 0.010f * Rand() * Rand(), i % 4 == 3 ? (byte)2 : (byte)0, b.Pointer, id, now);
            }
        }
        NoteBleeding(p);
        try { if (!b.Dead) b.Kill(); } catch { }
        float k2 = StrandK;
        if (j.Ripped) HoldRip(a, d, p, n, Math.Max(0.03f, neckR * 0.85f), 1f, id, "his neck", false, now);
        else if (k2 > 0f) Between(a.transform, d.transform, p, n, Math.Max(0.03f, neckR * 0.8f), 10f, k2, now, id, "his head torn off at the neck", 2);

        // his spine: from the base of his skull down into his neck, as it was; pulled out as the head goes
        Vector3 back = default;
        if (Trunk(b, out var tf)) back = tf.Fwd * -1f;
        if (back.sqrMagnitude < 0.5f) back = fwd * -1f;
        back = back - n * Dot(back, n);
        back = back.sqrMagnitude > 1e-4f ? Unit(back) : Unit(Cross(n, right));
        float offB = neckR * 0.40f;
        Vector3 hole = p + back * offB, a0 = hole + n * 0.004f;
        Transform ht = d.transform, st = a.transform;
        var s = new Spine
        {
            B = b, Body = b.Pointer, Id = id, HeadT = ht, StumpT = st, HeadRb = d,
            LocA = ht.InverseTransformPoint(a0), LocOut = ht.InverseTransformDirection(n * -1f), LocFront = ht.InverseTransformDirection(back * -1f),
            SLocA = st.InverseTransformPoint(hole), SLocIn = st.InverseTransformDirection(n * -1f),
            S = Math.Clamp(neckR / 0.055f, 0.8f, 1.15f), Seed = Rand() * 20f, Born = now, DripAt = now + 0.3f, HoldFor = j.Ripped ? 1.6f : 0.45f
        };
        float k = SpineK;
        s.N = Math.Clamp(6 + rng.Next(4) + (int)((k - 1f) * 1.5f), 5, 11);
        int neck = Math.Min(s.N, 7);
        s.Shape = new int[s.N];
        s.L = new float[s.N];
        s.X = new Vector3[s.N + 1];
        s.Old = new Vector3[s.N + 1];
        s.FloorY = new float[s.N + 1];
        s.X[0] = a0;
        for (int i = 0; i < s.N; i++)
        {
            s.Shape[i] = i < neck - 1 ? 0 : i == neck - 1 ? 1 : 2;
            s.L[i] = (s.Shape[i] == 2 ? 0.023f : s.Shape[i] == 1 ? 0.021f : 0.019f) * s.S;
            s.Total += s.L[i];
            s.X[i + 1] = s.X[i] - n * s.L[i];
        }
        for (int i = 0; i <= s.N; i++) { s.Old[i] = s.X[i]; s.FloorY[i] = -1e9f; }
        spines.Add(s);
        spinesSinceLog++;
        if (VertsReady) MakeBones(s, now);
        if (spineLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {id}'s head TORN OFF at the neck by {j.Why} (chance {j.Chance * 100f:0}%): {s.N} vertebrae and {(s.Cord != null ? $"{s.Cord.Len * 100f:0} cm of" : "")} spinal cord dragged out with it{(VertsReady ? "" : " (their shapes still being made)")}; the game's cut through his {zone.name}: {words} (neck {neckR * 100f:0.0} cm thick, cut {-Dot(p - hc, up) * 100f:0.0} cm under the head's middle, {how}); thrown at {v.magnitude:0.0} m/s");
    }

    // (185) the end on what came off lies elsewhere than he was cut (he was drawn out): his spine hangs out of it, and the strings hold on there
    private void EndMoved(LimbTear t)
    {
        try
        {
            var ot = t.Off.transform;
            Vector3 n = Unit(ot.TransformDirection(t.ON)), was = ot.TransformPoint(t.OP), now = t.OffBone.TransformPoint(t.OffP);
            float d = Dot(now - was, n);
            if (!float.IsFinite(d) || MathF.Abs(d) < 0.008f || MathF.Abs(d) > 0.2f) return;
            var by = n * d; Vector3 loc = ot.InverseTransformVector(by);
            foreach (var s in spines)
            {
                if (s.Id != t.Id || s.HeadT == null || s.HeadT.Pointer != ot.Pointer) continue;
                s.LocA += loc;
                for (int i = 0; i < s.X.Length; i++) { s.X[i] += by; s.Old[i] += by; }
            }
            foreach (var s in strands)
            {
                if (s.Born < t.Born - 0.3f) continue;
                if (s.A != null && s.A.Pointer == ot.Pointer) s.La += loc;
                if (s.B != null && s.B.Pointer == ot.Pointer) s.Lb += loc;
            }
        }
        catch { }
    }

    private int necksBentSinceLog;
    private static void BentNeck(ref Vector3 p, out Vector3 n, Vector3 axis, Vector3 hc, Vector3 right, Vector3 up, Vector3 fwd, Span<Vector3> lies, int parts, ref float past, ref string how)
    {
        var away = parts > 0 ? Unit(hc - lies[0]) : up;
        n = axis;
        float under = Math.Clamp(-Dot(p - hc, up), 0.09f, 0.19f);
        for (int fat = 0; fat < 2; fat++)                    // (first with room for his chest, then only past its middle)
            for (int k = 0; k < 4; k++)
                for (int w = 0; w < 6; w++)
                {
                    var m = w switch { 0 => axis, 1 => Unit(axis + up), 2 => up, 3 => Unit(up * 2f + away), 4 => Unit(up + away), _ => Unit(axis + away) };
                    if (Dot(m, up) < 0.75f) continue;
                    var q = p + up * (0.012f * k);
                    if (-Dot(q - hc, up) < 0.075f) continue;
                    float f = NeckPast(q, m, hc, right, up, fwd, lies, parts, fat == 0 ? 0.15f : 0.03f);
                    if (f >= -0.01f) continue;
                    p = q; n = m; past = f;
                    how += $"; bent or drawn out: cut {k * 1.2f:0.0} cm higher, {MathF.Acos(Math.Clamp(Dot(m, up), -1f, 1f)) * 57.3f:0} degrees off his head's up";
                    return;
                }
        p = hc - up * Math.Min(under, 0.15f); n = up; past = -0.011f;
        how += "; bent over: cut square to his head";
    }

    // his neck can't be cut: it bursts after all
    private void NoSpine(SpineJob j, string why, float now)
    {
        if (headStates.TryGetValue(j.Id, out var h)) { h.Off = false; h.SpineOff = false; h.Done = 0; }
        spineAt.Remove(j.Id);
        if (j.Plain || j.Ripped)
        {
            // (98: the game's own tear at his neck that we couldn't cut: the game has its way next time it asks; 168: one pulled off the same, it doesn't burst)
            if (j.Site != IntPtr.Zero) { necksCut.Remove(j.Site); if (letGameTear.Count > 400) letGameTear.Clear(); letGameTear.Add(j.Site); }
            if (spineLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {j.Id}'s head torn off at the neck by {j.Why}, but {why}: left to the game");
            return;
        }
        spinesBurstSinceLog++;
        if (spineLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {j.Id}'s head to be torn off at the neck, but {why}: it bursts instead");
        if (j.B != null && !j.B.WasCollected && j.B.Id == j.Id && j.B.Head != null)
            BreakHead(j.B, j.Id, HeadBreak.Burst, j.At, j.Sn, j.Way, Math.Clamp(j.Hard, 0.6f, 1.6f), j.Why, now, j.Holes);
    }

    // The middle of his neck: under the bottom of his head (the game's rest space: region 4 of his chain is his head), where it is
    // narrowest, a little more than half way down; its way up; how thick it is. Else a guess off his head.
    private static void FindNeck(HumanoidTissue t, HitZone head, HitZone chest, Vector3 hc, Vector3 up, out Vector3 p, out Vector3 axis, out float neckR, out string how)
    {
        p = hc - up * 0.11f; axis = up; neckR = 0.05f; how = "a guess";
        try
        {
            int chain = HumanoidTissue.ChainOf(head);
            if (t == null || chain < 0 || chain > 4) { how = "a guess (his tissue unknown)"; return; }
            Vector3 mid = t.RestPoint(head, hc);
            if (!IsFiniteV(mid)) { how = "a guess (his head's middle not in his rest space)"; return; }
            float bottom = mid.y;
            for (float y = mid.y - 0.005f; y > mid.y - 0.15f; y -= 0.005f) { if (HumanoidTissue.RegionOf(chain, y) != 4) break; bottom = y; }
            float bestY = bottom - 0.04f, bestR = 0.05f, score = float.MaxValue;
            for (float y = bottom - 0.01f; y >= bottom - 0.09f; y -= 0.01f)
            {
                float r = LimbThickness(t, chain, y, HumanoidTissue.AxisXZ(chain, y), BodyRegion.Head);
                float sc = r + 0.08f * MathF.Abs(y - (bottom - 0.04f));
                if (sc < score) { score = sc; bestR = r; bestY = y; }
            }
            Vector2 ax = HumanoidTissue.AxisXZ(chain, bestY);
            var rest = new Vector3(ax.x, bestY, ax.y);
            Vector3 pH = HumanoidTissue.FromRest60(head, rest), pC = HumanoidTissue.FromRest60(chest, rest);
            if (!IsFiniteV(pH)) { how = "a guess (no place for his neck)"; return; }
            var q = IsFiniteV(pC) && (pH - pC).magnitude < 0.06f ? (pH + pC) * 0.5f : pH;
            float under = -Dot(q - hc, up);
            if (under < 0.05f || under > 0.22f) { how = $"a guess (his neck's middle came out {under * 100f:0} cm under his head's)"; return; }
            Vector2 a1 = HumanoidTissue.AxisXZ(chain, bestY + 0.03f), a2 = HumanoidTissue.AxisXZ(chain, bestY - 0.03f);
            Vector3 q1 = HumanoidTissue.FromRest60(head, new Vector3(a1.x, bestY + 0.03f, a1.y)), q2 = HumanoidTissue.FromRest60(chest, new Vector3(a2.x, bestY - 0.03f, a2.y));
            var w = q1 - q2;
            if (IsFiniteV(w) && w.magnitude > 0.03f && w.magnitude < 0.12f && Dot(Unit(w), up) > 0.4f) axis = Unit(w);
            p = q;
            neckR = Math.Clamp(bestR, 0.035f, 0.075f);
            how = $"his neck {(bottom - bestY) * 100f:0} cm under the bottom of his head, {bestR * 100f:0.0} cm round, {MathF.Acos(Math.Clamp(Dot(axis, up), -1f, 1f)) * 57.3f:0} degrees off his head's up";
        }
        catch (Exception e) { how = $"a guess ({e.Message})"; }
    }

    // how far his shoulders and trunk reach past the plane (p, m): the head's own rings but the first (that is his neck)
    private static float NeckPast(Vector3 p, Vector3 m, Vector3 hc, Vector3 right, Vector3 up, Vector3 fwd, Span<Vector3> lies, int parts, float fat = 0.15f)
    {
        float mr = Dot(m, right), mu = Dot(m, up), mf = Dot(m, fwd), off = Dot(hc - p, m), far = float.MinValue;
        for (int i = 1; i < trunkRings.Length; i++)
        {
            var (down, wide, deep) = trunkRings[i];
            far = Math.Max(far, off - down * mu + MathF.Sqrt(mr * mr * wide * wide + mf * mf * deep * deep));
        }
        // (lies[1] lies between his chest and head: his neck too)
        for (int k = 0; k < parts; k++) if (k != 1) far = Math.Max(far, Dot(lies[k] - p, m) + fat);
        return far;
    }

    // ================================================================ the string of vertebrae

    private void ShapeVertebrae()
    {
        if (vertThread == null)
        {
            vertMeshes = new Mesh[OrganShapes.Vertebrae];
            vertThread = new System.Threading.Thread(() =>
            {
                try { for (int i = 0; i < vertShapes.Length; i++) System.Threading.Volatile.Write(ref vertShapes[i], OrganShapes.Vertebra(i)); }
                catch (Exception e) { vertError = e.Message; }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Sanguine vertebrae" };
            vertThread.Start();
            return;
        }
        if (vertError != null) throw new Exception("their shapes failed: " + vertError);
        for (int i = 0; i < vertMeshes.Length; i++)
        {
            if (vertMeshes[i] != null) continue;
            var sh = System.Threading.Volatile.Read(ref vertShapes[i]);
            if (sh != null) vertMeshes[i] = OrganMesh(sh);
            return;                                          // (one a frame)
        }
    }

    private void MakeBones(Spine s, float now)
    {
        if (spineRoot == null)
        {
            spineRoot = new GameObject("CarlFlowSpines");
            UnityEngine.Object.DontDestroyOnLoad(spineRoot);
        }
        chunkBlock ??= new MaterialPropertyBlock();
        s.Go = new GameObject[s.N];
        for (int i = 0; i < s.N; i++)
        {
            var go = new GameObject("CarlFlowVertebra");
            go.transform.SetParent(spineRoot.transform, false);
            var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            mf.sharedMesh = vertMeshes[s.Shape[i]];
            var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = chunkMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            chunkBlock.SetVector(Id("_Chunk"), new Vector4(5f, s.Seed + i * 1.37f, s.Born, 0.02f * s.S));
            chunkBlock.SetVector(Id("_ChunkN"), new Vector4(0f, 0f, 0f, 0f));
            LampBlock(chunkBlock, s.Lit);
            mr.SetPropertyBlock(chunkBlock);
            s.Mrs.Add(mr);
            float sc = 0.01f * s.S;                          // (its mesh is in cm)
            go.transform.localScale = new Vector3(sc, sc, sc);
            if (drawLayer >= 0) go.layer = drawLayer;
            s.Go[i] = go;
        }
        PlaceBones(s);
        if (strandsBroken) return;
        // his cord out of the bottom one, pale, as long as was pulled out with it
        var last = s.Go[s.N - 1].transform;
        if (tails.Count >= MaxTails) Drop(tails, 0);
        float len = Math.Min(0.20f, (0.05f + 0.09f * Rand()) * (0.7f + 0.3f * SpineK));
        var at = new Vector3(0f, -0.9f, 0f);
        Vector3 w0 = last.TransformPoint(at), down = Unit((Vector3)last.TransformDirection(new Vector3(0f, -1f, 0f)));
        var cord = new Tail { T = last, At = at, Way = new Vector3(0f, -1f, 0f), Len = len, Rest = len, R = 0.0042f * s.S, Kind = 0, Pale = 0.85f, Seed = Rand(), Until = now + 1e6f, HoldUntil = now };
        for (int q = 0; q < TailPts; q++) { cord.P[q] = w0 + down * (len * q / (TailPts - 1f)); cord.Q[q] = cord.P[q]; }
        tails.Add(cord);
        s.Cord = cord;
        // shreds of the muscle torn off with it, hanging from the gutters beside its spines
        int tags = 2 + rng.Next(2);
        for (int q = 0; q < tags; q++)
        {
            var tr = s.Go[rng.Next(s.N)].transform;
            float sd = Rand() < 0.5f ? -1f : 1f;
            Vector3 p = tr.TransformPoint(new Vector3(sd * 0.8f, -0.2f, -1.3f)), way = Unit((Vector3)tr.TransformDirection(new Vector3(sd, -0.6f, -0.8f)));
            var tag = HangTag(tr, p, way, now);
            if (tag != null) s.Tags.Add(tag);
        }
        // and a few strings from the hole in his neck to the bottom one: they stretch as it comes out, and snap
        if (StrandK > 0f && s.StumpT != null && !s.StumpT.WasCollected)
        {
            Vector3 hole = s.StumpT.TransformPoint(s.SLocA), inW = Unit((Vector3)s.StumpT.TransformDirection(s.SLocIn));
            for (int q = 0; q < 3; q++)
            {
                var st = AddStrand(s.StumpT, s.StumpT.InverseTransformPoint(hole + inW * 0.008f + RandomDir() * 0.006f), last, new Vector3(0f, -0.5f, 0f), 0.0012f + 0.0014f * Rand(), 0.06f + 0.14f * Rand(), now + 2f + 3f * Rand(), 0, 0f, 0.5f, now);
                if (st != null) s.Ties.Add(st);
            }
        }
    }

    // each vertebra from X[i] (its top) to X[i + 1], his front carried down the string
    private static void PlaceBones(Spine s)
    {
        if (s.Go == null || s.HeadT == null || s.HeadT.WasCollected) return;
        Vector3 f = Unit((Vector3)s.HeadT.TransformDirection(s.LocFront));
        for (int i = 0; i < s.N; i++)
        {
            Vector3 top = s.X[i], bot = s.X[i + 1], u = top - bot;
            float l = u.magnitude;
            u = l > 1e-6f ? u / l : Vector3.up;
            f = f - u * Dot(f, u);
            if (f.sqrMagnitude < 1e-6f) f = Cross(u, MathF.Abs(u.y) < 0.9f ? Vector3.up : Vector3.right);
            f = Unit(f);
            var go = s.Go[i];
            if (go == null) continue;
            go.transform.SetPositionAndRotation((top + bot) * 0.5f, Quaternion.LookRotation(f, u));
        }
    }

    // (98: owner, "still very floppy": was 0.70 / 0.38 rad a joint, now a stiff column that bends only a little at each disc)
    private static readonly float BendFirst = MathF.Cos(0.40f), BendNext = MathF.Cos(0.17f);
    private static readonly float SinFirst = MathF.Sin(0.40f), SinNext = MathF.Sin(0.17f);

    // one step: hung from his skull, swinging, bending only so far between two vertebrae, pulled out of his neck at first; false = gone
    private bool StepSpine(Spine s, float dt, float now)
    {
        if (s.HeadT == null || s.HeadT.WasCollected || s.B == null || s.B.WasCollected || s.B.Id != s.Id) return false;
        if (s.Go == null && VertsReady) MakeBones(s, now);
        Vector3 a0 = s.HeadT.TransformPoint(s.LocA), outW = Unit((Vector3)s.HeadT.TransformDirection(s.LocOut));
        if (!IsFiniteV(a0) || !IsFiniteV(outW)) return false;
        int n = s.N;
        // (put somewhere else at once: all of it with it)
        if ((a0 - s.X[0]).sqrMagnitude > 1f) { var by = a0 - s.X[0]; for (int i = 0; i <= n; i++) { s.X[i] += by; s.Old[i] += by; } }
        // (97: the head's first moment: never faster than a pop off his neck)
        if (s.HeadRb != null && now - s.Born < 0.35f)
            try
            {
                if (s.HeadRb.WasCollected) s.HeadRb = null;
                else { var hv = (Vector3)s.HeadRb.linearVelocity; float hs = hv.magnitude; if (IsFiniteV(hv) && hs > 2.0f) s.HeadRb.linearVelocity = hv * (2.0f / hs); }
            }
            catch { s.HeadRb = null; }
        // (97: owner, "the neck bones glitch out with the floor a little, they should sit still": at rest it stays as it lies till his
        // skull moves; the floor is kept inside the bending steps (it pushed against them every frame), bends give where it lies)
        // (98: owner, "still very floppy and doesn't sit still": at rest it is now held in his skull's own space, one piece with it,
        // so his head settling or rolling a little carries it along instead of starting it swinging again; it moves on its own
        // again only when his skull is moved 3 cm or turned ~14 degrees, or a point would be pushed into the floor)
        float rad0 = 0.012f * s.S;
        var headMove = a0 - s.PrevA;
        if (!IsFiniteV(headMove) || headMove.sqrMagnitude > 1f) headMove = default;
        s.PrevA = a0;
        if (s.Frozen && s.Loc != null)
        {
            bool moved = (a0 - s.StillA).sqrMagnitude > 0.03f * 0.03f || Dot(outW, s.StillOut) < 0.97f;
            for (int i = 1; i <= n && !moved; i++)
            {
                var p = (Vector3)s.HeadT.TransformPoint(s.Loc[i]);
                if (!IsFiniteV(p) || (s.FloorY[i] > -1e8f && p.y < s.FloorY[i] + rad0 - 0.010f)) { moved = true; break; }
                s.X[i] = p;
            }
            s.X[0] = s.Old[0] = a0;
            if (!moved)
            {
                for (int i = 1; i <= n; i++) s.Old[i] = s.X[i];
                PlaceBones(s);
                SpineDrips(s, dt, now, rad0);
                return true;
            }
            s.Frozen = false; s.Still = 0; spineWokeSinceLog++;
            for (int i = 1; i <= n; i++) s.Old[i] = s.X[i];
        }
        s.X[0] = s.Old[0] = a0;
        float lying = 0f;
        for (int i = 1; i <= n; i++) if (s.FloorY[i] > -1e8f && s.X[i].y < s.FloorY[i] + 0.012f * s.S + 0.004f) lying += 1f;
        lying /= n;
        // (98: damped more: it swung on and on)
        float damp = MathF.Exp(-(3.5f + 14f * lying) * dt), g = 9.81f * dt * dt;
        for (int i = 1; i <= n; i++)
        {
            var p = s.X[i];
            var v = (p - s.Old[i]) * damp;
            s.Old[i] = p;
            s.X[i] = new Vector3(p.x + v.x, p.y + v.y - g, p.z + v.z);
        }
        // still in his neck: it slides out of the hole there, till the head is far enough off (or a moment has passed)
        bool held = !s.AllOut && s.StumpT != null && !s.StumpT.WasCollected;
        Vector3 hole = default, inW = default;
        if (held)
        {
            hole = s.StumpT.TransformPoint(s.SLocA);
            inW = Unit((Vector3)s.StumpT.TransformDirection(s.SLocIn));
            if (now - s.Born > s.HoldFor || (a0 - hole).magnitude > s.Total * 1.1f || !IsFiniteV(hole)) { s.AllOut = true; held = false; }
        }
        // what is under it (looked at a few times a second, from a little over each point)
        if (now >= s.FloorAt)
        {
            s.FloorAt = now + 0.2f;
            int mask = SurfacesMask();
            for (int i = 1; i <= n; i++)
                s.FloorY[i] = Physics.Raycast(s.X[i] + new Vector3(0f, 0.25f, 0f), Vector3.down, out RaycastHit hit, 1.2f, mask, QueryTriggerInteraction.Ignore) ? hit.point.y : -1e9f;
        }
        float rad = 0.012f * s.S;
        bool touching = false;
        for (int it = 0; it < 4; it++)
        {
            Vector3 prev = outW;
            for (int i = 1; i <= n; i++)
            {
                var d = s.X[i] - s.X[i - 1];
                float l = d.magnitude;
                var dir = l > 1e-6f ? d / l : prev;
                float c = Dot(dir, prev), most = i == 1 ? BendFirst : BendNext;
                bool down = s.FloorY[i] > -1e8f && s.X[i].y < s.FloorY[i] + rad + 0.006f;
                if (c < most)
                {
                    var sd = dir - prev * c;
                    float sl = sd.magnitude;
                    sd = sl > 1e-6f ? sd / sl : Unit(Cross(prev, MathF.Abs(prev.y) < 0.9f ? Vector3.up : Vector3.right));
                    var want = prev * most + sd * (i == 1 ? SinFirst : SinNext);
                    // (lying on the floor its joints give: a hard limit there fought the floor every frame)
                    dir = down ? Unit(dir + (want - dir) * 0.25f) : want;
                }
                // (98: its discs and ligaments hold it straight: off the floor each joint springs back towards the one above)
                else if (!down) dir = Unit(dir + (prev - dir) * 0.10f);
                s.X[i] = s.X[i - 1] + dir * s.L[i - 1];
                prev = dir;
            }
            if (held)
                for (int i = 1; i <= n; i++)
                {
                    float depth = Dot(s.X[i] - hole, inW);
                    if (depth > 0f) s.X[i] = hole + inW * depth;
                }
            // it lies on the floor, not through it; what lies there drags (the floor last, so it wins)
            for (int i = 1; i <= n; i++)
            {
                if (s.FloorY[i] < -1e8f) continue;
                float lo = s.FloorY[i] + rad;
                if (s.X[i].y >= lo) continue;
                var p = s.X[i];
                s.X[i] = new Vector3(p.x, lo, p.z);
                var o = s.Old[i];
                s.Old[i] = new Vector3(p.x + (o.x - p.x) * 0.5f, Math.Min(o.y, lo), p.z + (o.z - p.z) * 0.5f);
                touching = true;
            }
        }
        if (touching && !s.Said) { s.Said = true; spineFloorSinceLog++; }
        // (barely moving against his skull: it comes to rest, lying (8 frames) or hanging still (30); then held in his skull's space)
        float most2 = 0f;
        for (int i = 1; i <= n; i++) most2 = Math.Max(most2, (s.X[i] - s.Old[i] - headMove).sqrMagnitude);
        float slow = 0.04f * Math.Max(dt, 1e-3f) + 0.0002f;          // (4 cm/s)
        if (!held && now - s.Born > 0.6f && most2 < slow * slow) s.Still++;
        else s.Still = 0;
        if (s.Still >= (touching ? 8 : 30))
        {
            s.Loc ??= new Vector3[n + 1];
            bool ok = true;
            for (int i = 1; i <= n && ok; i++) { s.Loc[i] = s.HeadT.InverseTransformPoint(s.X[i]); ok = IsFiniteV(s.Loc[i]); }
            if (ok) { s.Frozen = true; s.StillA = a0; s.StillOut = outW; spineRestSinceLog++; for (int i = 1; i <= n; i++) s.Old[i] = s.X[i]; }
            else s.Still = 0;
        }
        PlaceBones(s);
        SpineDrips(s, dt, now, rad);
        return true;
    }

    // its blood: flung off it as it whips out, then dripping off its lowest point for half a minute
    private void SpineDrips(Spine s, float dt, float now, float rad)
    {
        int n = s.N;
        float age = now - s.Born;
        if (age < 0.6f && FlyBudget())
        {
            int i = 1 + rng.Next(n);
            var vel = (s.X[i] - s.Old[i]) / Math.Max(dt, 1e-3f);
            if (IsFiniteV(vel) && vel.magnitude > 0.8f && Droplets.Launch(s.X[i], vel * 0.8f + RandomDir() * 0.3f, 0.0018f + 0.0016f * Rand(), BloodDroplets.Kind.Spurt, 0.06f + 0.08f * Rand()))
                TrackDrop(s.X[i], vel, 0.1f);
        }
        if (now >= s.DripAt && age < 35f)
        {
            s.DripAt = now + (0.5f + 1.0f * Rand()) * (1f + age / 12f);
            int low = 1;
            for (int i = 2; i <= n; i++) if (s.X[i].y < s.X[low].y) low = i;
            var p = s.X[low];
            if (p.y > s.FloorY[low] + 0.015f && FlyBudget() && Droplets.Launch(p + new Vector3(0f, -rad, 0f), (s.X[low] - s.Old[low]) / Math.Max(dt, 1e-3f) * 0.5f, 0.0025f + 0.0015f * Rand(), BloodDroplets.Kind.Drip, 0.04f + 0.05f * Rand()))
                spineDripsSinceLog++;
        }
    }

    // ================================================================ gone

    private void DropSpine(Spine s)
    {
        if (s.Cord != null) { int i = tails.IndexOf(s.Cord); if (i >= 0) Drop(tails, i); }
        foreach (var t in s.Tags) { int i = tails.IndexOf(t); if (i >= 0) Drop(tails, i); }
        foreach (var t in s.Ties) { int i = strands.IndexOf(t); if (i >= 0) Drop(strands, i); }
        s.Tags.Clear(); s.Ties.Clear(); s.Cord = null;
        if (s.Go != null) foreach (var go in s.Go) if (go != null) UnityEngine.Object.Destroy(go);
        s.Go = null;
    }

    private void ClearSpines()
    {
        foreach (var s in spines) DropSpine(s);
        spines.Clear();
        spineJobs.Clear();
        spineAt.Clear();
    }

    private string SpineStatus()
    {
        int lying = 0, still = 0;
        foreach (var s in spines) { if (s.Said) lying++; if (s.Frozen) still++; }
        string st = spinesBroken ? "spines pulled out can't run" :
            $"spines pulled out {spinesSinceLog} (heads to be torn off at the neck that burst instead {spinesBurstSinceLog}; showing {spines.Count}, {lying} of them on the floor, {still} held still with his skull (came to rest {spineRestSinceLog}, moved again {spineWokeSinceLog}), came to lie there {spineFloorSinceLog}, drips off them {spineDripsSinceLog}, necks cut though bent or drawn out {necksBentSinceLog}, brains kept in the head (popped off, or his jaw torn loose) {brainsKeptInSinceLog}; shapes {(VertsReady ? "made" : vertError != null ? "FAILED" : "being made")})";
        necksBentSinceLog = spinesSinceLog = spinesBurstSinceLog = spineFloorSinceLog = spineDripsSinceLog = brainsKeptInSinceLog = spineRestSinceLog = spineWokeSinceLog = 0;
        return st;
    }
}
