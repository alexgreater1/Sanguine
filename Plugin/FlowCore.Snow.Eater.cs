using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (178) The two machines of the ski town that take him in at one end and throw him out at the other: the wood chipper (a wide hopper, two toothed rollers, a chute) and the snow
/// blower (an auger just over the ground, a chute; once started it goes round the yard by itself and turns towards whoever is near). What gets into the mouth is drawn on to the nip and
/// taken off him there bite by bite, end first, as the slaughterhouse's grinder does (FlowCore.Grinder.cs): cut across by the game's blade with cut ends of ours on what stays,
/// his head broken our way, small ends in whole. All of it comes flying out of the chute a moment later: a red spray, lumps, bone, over the snow.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Eater
    {
        public string Name, Why;
        public Station St;
        public Transform Mouth, Nip, Chute, Stomach;
        public Vector3 StomachAt;                            // where what it has taken in is kept (its Stomach's space)
        public float Sign;                                   // the mouth's forward goes into it (1) or out of it (-1)
        public float Wide, High, Reach, BiteFrom, Slice;     // half its mouth (m), how far before it it takes hold, how far past the nip's middle an end must be, most it takes a bite
        public readonly List<(Transform T, float Rev)> Turns = new();
        public float K, HumAt, Queue, OutAt, BitAt, PlumeAt, JamAt, HazeAt, TagAt;
        public IntPtr QBody; public int QId;
        public readonly HashSet<IntPtr> Eaten = new();
        public readonly Dictionary<IntPtr, int> Fails = new(), Bitten = new();
        public List<Collider> Hopper;                        // (the chipper: its sheets are no wall for a part well inside: shoulders and arms wedged in the funnel)
        public readonly Dictionary<IntPtr, Collider> Loose = new();
        public int BitesSL, CutsSL, WholeSL, HeadsSL, BitsSL, PulledSL; public float KgSL, KgAll;
        public Vector3 Into => Unit((Vector3)Mouth.forward * Sign);
    }
    private Eater chipper, blower;

    private string SetupEaters()
    {
        string how = "";
        var cm = SnAt("Chipper mouth"); var cn = SnAt("Chipper nip"); var cc = SnAt("Chipper chute");
        if (cm != null && cn != null && cc != null)
        {
            chipper = new Eater { Name = "wood chipper", Why = "the wood chipper", St = snBoard.Of("Chipper"), Mouth = cm, Nip = cn, Chute = cc, Stomach = cn, StomachAt = new Vector3(0f, 0f, 0.55f), Sign = 1f, Wide = 0.70f, High = 0.62f, Reach = 0.75f, BiteFrom = 0.015f, Slice = 0.15f };
            var a = SnAt("Chipper roller A"); var b = SnAt("Chipper roller B");
            if (a != null) chipper.Turns.Add((a, 520f)); if (b != null) chipper.Turns.Add((b, -520f));
            chipper.Hopper = SnColsOf(SnAt("Chipper"));
            foreach (var n in new[] { "Chipper", "Chipper roller A", "Chipper roller B" }) { var t = SnAt(n); if (t != null) SnBloody(t); }
            how += $"wood chipper found ({chipper.Hopper.Count} collider)";
        }
        else how += "NO wood chipper";
        var root = SnAt("Blower"); var bm = SnAt("Blower mouth"); var ba = SnAt("Blower auger"); var bc = SnAt("Blower chute");
        blowT = null; blowRb = null; blowWay.Clear();
        if (root != null && bm != null && ba != null && bc != null)
        {
            blower = new Eater { Name = "snow blower", Why = "the snow blower", St = snBoard.Of("Blower"), Mouth = bm, Nip = ba, Chute = bc, Stomach = root, StomachAt = new Vector3(0f, 0.45f, 0.1f), Sign = -1f, Wide = 0.44f, High = 0.36f, Reach = 0.38f, BiteFrom = -0.17f, Slice = 0.13f };
            blower.Turns.Add((ba, 760f));
            blowT = root;
            SnLoose(root); SnBloody(root); SnBloody(ba);
            blowRb = Kinematic(root);
            for (int i = 0; i < 12; i++) { var w = SnAt($"Blower way {i}"); if (w == null) break; blowWay.Add(w.position); }
            blowP = root.position; blowYaw = root.eulerAngles.y; blowNext = 1; blowBack = false;
            how += $", snow blower found (its way {blowWay.Count} points)";
        }
        else how += ", NO snow blower";
        return how;
    }
    private void DropEaters() { chipper = blower = null; blowT = null; blowRb = null; blowWay.Clear(); }

    private string EaterButton(Eater m, bool on)
    {
        if (m?.St == null) return "";
        if (on && m.St.Running) return $"The {m.Name} is running already";
        m.St.Running = on;
        HazSound(HazardSound.Clank, m.Mouth.position, 0.3f, 18f, on ? 0.8f : 0.6f);
        return on ? m == blower ? "The snow blower starts, and goes off by itself" : "The wood chipper roars into life" : $"The {m.Name} stops";
    }

    // ======================================================================== each frame
    private void StepEater(Eater m, float dt, float now)
    {
        if (m == null || m.Mouth == null || m.Mouth.WasCollected || m.St == null) return;
        m.K = Approach(m.K, m.St.Running ? 1f : 0f, dt * (m.St.Running ? 0.8f : 0.45f));
        StepEaterOut(m, dt, now);
        if (m.K < 0.03f) return;
        foreach (var (t, rev) in m.Turns) if (t != null && !t.WasCollected) t.localRotation = t.localRotation * Quaternion.Euler(rev * m.K * dt, 0f, 0f);
        Vector3 mouth = m.Mouth.position, nip = m.Nip.position, into = m.Into;
        bool busy = m.Queue > 1f || now - m.BitAt < 0.6f;
        if (now >= m.HumAt)
        {
            m.HumAt = now + 1.93f;
            HazSound(m == blower ? HazardSound.FanDrone : HazardSound.Grind, nip, (m == blower ? 0.16f : 0.26f) * m.K, 26f, (m == blower ? 1.25f : 1.35f) * (0.7f + 0.3f * m.K) * (busy ? 0.86f : 1f));
        }
        if (m.K < 0.4f) return;
        IntPtr own = OwnBody();
        var deep = nip + into * 0.30f;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - mouth).sqrMagnitude > 7.5f) continue;
            Rigidbody lead = null; HitZone leadZ = null; Collider leadS = null; Vector3 leadE = default; float leadD = 1.4f; bool leadP = false;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (m.Eaten.Contains(rb.Pointer) || IsAway(rb.transform)) continue;
                Vector3 c = rb.worldCenterOfMass, e = sh.ClosestPoint(deep);
                float along = Dot(e - mouth, into);
                if (along < -m.Reach) continue;
                Vector3 off = e - nip; off -= into * Dot(off, into);
                var flat = new Vector3(off.x, 0f, off.z);
                if (flat.magnitude > m.Wide + 0.08f || MathF.Abs(off.y) > m.High + 0.1f) continue;
                m.PulledSL++;
                // drawn in: hard once it is in the mouth, from just before it only its near end
                var to = Unit(deep - e);
                Vector3 v = rb.linearVelocity;
                float k = along > 0f ? 1f : 1f + along / m.Reach, fast = 1.5f + 1.7f * k;
                // (what has reached the rollers waits there till it is bitten: he slid through them faster than they took him apart)
                float over = Dot(e - nip, into) - m.BiteFrom;
                if (m.Hopper != null && over > -0.10f) { fast = Math.Clamp((0.10f - over) * 9f, -1.2f, fast); to = into; }
                Drive(rb, (to * fast - v) * (11f * k * m.K) + new Vector3(0f, along > 0f ? 9.8f : 3f * k, 0f), dt);
                rb.WakeUp();
                if (m.Hopper != null) DownTheHopper(m, rb, sh, c, mouth, nip, into, dt);
                float d = (e - deep).magnitude;
                if (d < leadD) { leadD = d; lead = rb; leadZ = z; leadS = sh; leadE = e; leadP = piece; }
            }
            if (lead == null) continue;
            var way = deep - leadE;
            float wm = way.magnitude;
            if (wm > 0.02f) lead.AddForceAtPosition(way * (1f / wm) * (lead.mass * 16f * m.K * dt), leadE, ForceMode.Impulse);
            float past = Dot(leadE - nip, into);
            if (past < m.BiteFrom || now - m.BitAt < 0.24f) continue;
            m.BitAt = now;
            EaterBites(m, b, leadZ, lead, leadS, leadE, leadP, past, now);
        }
    }

    // well inside the hopper: through its sheets, kept in its shape by us (68 cm half wide at the mouth, 31 at the rollers; 54 and 23 half high)
    private void DownTheHopper(Eater m, Rigidbody rb, Collider sh, Vector3 c, Vector3 mouth, Vector3 nip, Vector3 into, float dt)
    {
        float s = Dot(c - mouth, into), all = Dot(nip - mouth, into);
        if (s < 0.12f)
        {
            if (s < -0.05f && m.Loose.Remove(sh.Pointer)) foreach (var h in m.Hopper) try { Physics.IgnoreCollision(sh, h, false); } catch { }
            return;
        }
        if (m.Loose.TryAdd(sh.Pointer, sh)) foreach (var h in m.Hopper) try { Physics.IgnoreCollision(sh, h, true); } catch { }
        float k = Math.Clamp(s / Math.Max(all, 0.1f), 0f, 1f), w = Math.Max(0.68f + (0.31f - 0.68f) * k - 0.11f, 0.05f), hi = Math.Max(0.54f + (0.23f - 0.54f) * k - 0.11f, 0.04f);
        var mid = mouth + (nip - mouth) * (s / Math.Max(all, 0.1f));
        var side = Unit(Cross(Vector3.up, into));
        float x = Dot(c - mid, side), y = c.y - mid.y, ox = x - Math.Clamp(x, -w, w), oy = y - Math.Clamp(y, -hi, hi);
        if (ox == 0f && oy == 0f) return;
        Vector3 v = rb.linearVelocity;
        Drive(rb, side * (ox * -160f - Dot(v, side) * 9f) + new Vector3(0f, oy * -160f - v.y * 9f, 0f), dt);
    }

    // one bite: what is past the nip taken off, the rest stays and is drawn on
    private void EaterBites(Eater m, RagdollBody b, HitZone z, Rigidbody rb, Collider sh, Vector3 e, bool piece, float past, float now)
    {
        m.BitesSL++;
        int id = b.Id;
        Vector3 nip = m.Nip.position, n = m.Into * -1f, c = rb.worldCenterOfMass;
        var region = RegionOf(z);
        bool trunk = Trunkish(region);
        float size = 0.3f;
        try { var ex = sh.bounds.extents; size = 2f * Math.Max(ex.x, Math.Max(ex.y, ex.z)); } catch { }
        float slice = Math.Clamp(past - m.BiteFrom + 0.05f, 0.05f, m.Slice), reach = MathF.Abs(Dot(c - e, n));
        string how;
        float kg = 0f;
        m.Bitten.TryGetValue(rb.Pointer, out int times);
        m.Bitten[rb.Pointer] = ++times;
        if (m.Bitten.Count > 400) m.Bitten.Clear();
        if (times > (trunk ? 14 : 7)) { kg = EaterTakes(m, b, z, rb); m.WholeSL++; how = $"bitten {times}x and still there: taken in whole"; }
        else if (!piece && region == BodyRegion.Head && HeadsK > 0f && GrindHead(b, id, e, n, slice, now, out how, out bool broke, m.Why)) { if (broke) { kg = 0.9f; m.HeadsSL++; } }
        else if (size < slice + 0.06f || (!trunk && reach < slice * 0.4f)) { kg = EaterTakes(m, b, z, rb); m.WholeSL++; how = $"the {size * 100f:0} cm of it taken in whole"; }
        else
        {
            string words = "";
            var p = e + n * slice;
            var move = Unit(Cross(n, RandomDir()) + new Vector3(0.001f, 0f, 0f));
            float half = trunk ? 0.34f : region == BodyRegion.Head ? 0.2f : 0.16f;
            int made = Chop(b, rb, p, n, move, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, rb, p, n, move, half, false, true, ref words, half, true);
            int taken = 0;
            if (made > 0)
            {
                ownChopAt = -9f;                                       // (a machine's: cut ends of ours on what stays)
                sawCutBody = b.Pointer; sawCutAt = now; TornCut(b, now);
                m.CutsSL++;
                m.Fails.Remove(rb.Pointer);
                foreach (var (qz, q, _, _) in PartsOwn(b))
                {
                    if (qz.Pointer != z.Pointer || m.Eaten.Contains(q.Pointer)) continue;
                    Vector3 qc = q.worldCenterOfMass;
                    if (Dot(qc - p, n) < 0f && (qc - nip).magnitude < 0.55f) { kg += EaterTakes(m, b, qz, q); taken++; }
                }
                if (trunk) RemainsInside(b, id, z, p, n, now, m.Why);
            }
            else
            {
                m.Fails.TryGetValue(rb.Pointer, out int f);
                m.Fails[rb.Pointer] = ++f;
                if (f >= 3 && (size < 0.34f || f >= 6)) { kg += EaterTakes(m, b, z, rb); taken++; m.WholeSL++; }
                else rb.AddForce(RandomDir() * 1.4f, ForceMode.VelocityChange);
            }
            how = made > 0 ? $"cut across {slice * 100f:0} cm from its end ({words.Trim()}), {taken} piece(s) taken in" : taken > 0 ? "not cut by the game: in whole" : $"not cut by the game ({words.Trim()}): shoved about";
        }
        if (trunk || region == BodyRegion.Head) { try { if (!b.Dead) b.Kill(); } catch { } }
        if (kg > 0f)
        {
            m.KgSL += kg; m.KgAll += kg;
            m.Queue = Math.Min(m.Queue + Math.Clamp(kg * 15f, 12f, 95f), 420f);
            m.QBody = b.Pointer; m.QId = id;
        }
        // back out of the mouth over whoever stands before it
        HeadBlood(e + n * 0.12f, Unit(n + new Vector3(0f, 0.45f, 0f)), 0.7f, (int)(22 + 34 * Math.Min(1f, kg)), now);
        if (kg > 0f) Remains(e + n * 0.10f, Unit(n + new Vector3(0f, 0.5f, 0f)), 1.5f, 0.9f, Math.Min(kg, 3f), region == BodyRegion.Head, trunk, b.Pointer, id, now);
        NoteBleeding(e);
        HazSound(HazardSound.GrindBite, nip, 0.7f, 24f, m == blower ? 1.1f + 0.2f * Rand() : 0.8f + 0.2f * Rand());
        if (kg > 0f) GoreSound(Rand() < 0.5f ? GoreMix.Kind.Crunch : GoreMix.Kind.Burst, e, 0.7f, 0.85f + 0.2f * Rand());
        SplatOn(m == blower ? m.Stomach : m.Turns.Count > 0 ? m.Turns[0].T : m.Stomach, e, 0.09f);
        SnSay($"body {id}'s {z.name}{(piece ? " (a piece of it)" : "")} INTO THE {m.Name.ToUpperInvariant()} ({size * 100f:0} cm long, {past * 100f:0} cm past the nip): {how}{(kg > 0f ? $"; {kg:0.0} kg of him to come out of the chute" : "")}");
    }

    private float EaterTakes(Eater m, RagdollBody b, HitZone z, Rigidbody rb)
    {
        if (rb == null || !m.Eaten.Add(rb.Pointer)) return 0f;
        if (m.Eaten.Count > 2000) m.Eaten.Clear();
        float kg = 1f;
        try { kg = Math.Clamp(rb.mass, 0.2f, 20f); } catch { }
        KillIfVital(b, z, rb);
        PutPieceAway(rb, m.Stomach, m.StomachAt, b);
        return kg;
    }

    // out of the chute, a moment after it went in
    private void StepEaterOut(Eater m, float dt, float now)
    {
        if (m.Chute == null || m.Chute.WasCollected || m.K < 0.15f) return;
        Vector3 at = m.Chute.position, dir = Unit((Vector3)m.Chute.forward);
        // the blower throws snow as it goes; red as he comes with it
        if (m == blower && now >= m.PlumeAt && CameraPos(out Vector3 cam) && (cam - at).sqrMagnitude < 900f)
        {
            m.PlumeAt = now + 0.03f;
            for (int i = 0; i < 2; i++) FxBit(3, at + RandomDir() * 0.04f, (dir + RandomDir() * 0.10f) * (4.5f + 2f * Rand()) * m.K, 0.7f + 0.5f * Rand(), 0.05f + 0.06f * Rand());
            for (int i = 0; i < 2; i++) FxBit(2, at + RandomDir() * 0.05f, (dir + RandomDir() * 0.14f) * (4.5f + 2.5f * Rand()) * m.K, 1.6f, 0.004f + 0.006f * Rand(), blowP.y);
        }
        if (m.Queue <= 0f || now - m.BitAt < 0.30f) return;
        // (179, owner: "it should spit out more blood and gore": a slurry of him in surges, lumps up to 5 cm, bone, strings of meat off its lip, a red mist, all of it over the snow)
        m.OutAt += dt * 42f;
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0.5f, 2f), surge = 0.86f + 0.20f * MathF.Sin(now * 7.3f) + 0.10f * MathF.Sin(now * 17.1f);
        while (m.OutAt >= 1f && m.Queue > 0f)
        {
            m.OutAt -= 1f; m.Queue -= 1f;
            // the slurry: one body of blood, in ropes and lumps
            for (int i = 0; i < 2 && globs.Count < MaxGlobs - 50; i++)
            {
                var v = (dir + RandomDir() * 0.055f) * (5.4f * surge * (0.9f + 0.2f * Rand()));
                AddGlob(at + RandomDir() * 0.045f, v, 0.8f + 0.7f * Rand(), true);
                globs[^1].V = v;                                       // (it is thrown, not let fall)
            }
            // round it a fan of drops, fat ones and fine ones
            for (int i = 0; i < 5; i++)
            {
                bool fat = Rand() < 0.35f;
                var v = (dir + RandomDir() * (fat ? 0.10f : 0.19f)) * ((3.4f + 4.8f * Rand()) * surge);
                float ml = fat ? 0.35f + 0.9f * Rand() : 0.05f + 0.25f * Rand();
                blastSource = (blastSource + 1) & 0xFFFFF;
                if (Droplets.Launch(at + RandomDir() * 0.05f, v, fat ? 0.004f + 0.005f * Rand() : 0.0015f + 0.002f * Rand(), fat ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Spray, ml, 0x3E000000 + blastSource)) TrackDrop(at, v, ml);
            }
            if (Settings.Gore(Settings.FleshChunks) <= 0f || Rand() > 0.62f) continue;
            float r = Rand();
            bool big = Rand() < 0.28f;
            byte kind = r < 0.68f ? (byte)0 : r < 0.90f ? (byte)2 : (byte)1;
            var bit = Throw(at + RandomDir() * 0.03f, (dir + RandomDir() * 0.12f) * ((3.0f + 3.8f * Rand()) * far * surge), big ? 0.024f + 0.024f * Rand() : 0.008f + 0.016f * Rand(), kind, m.QBody, m.QId, now, 0.05f);
            if (bit == null) continue;
            bit.Quiet = Rand() < (big ? 0.4f : 0.8f); m.BitsSL++;
            if (big && Rand() < 0.35f) TetherChunk(m.Chute, at + RandomDir() * 0.05f, bit, now);
        }
        if (now - m.HazeAt > 0.07f && BlastSprayK > 0f && haze.Count < MaxHaze - 60)
        {
            m.HazeAt = now;
            haze.Add(new Haze { P = at + dir * 0.06f, V = (dir + RandomDir() * 0.25f) * (3.5f + 2.5f * Rand()), Far = 6f, Born = now, Life = 0.45f + 0.35f * Rand(), Size = 0.05f + 0.05f * Rand(), Grow = 0.30f + 0.25f * Rand(), Dens = 0.016f + 0.018f * Rand(), Seed = Rand() });
        }
        if (now - m.TagAt > 0.5f) { m.TagAt = now; HangTag(m.Chute, at + new Vector3(0f, -0.06f, 0f) + RandomDir() * 0.07f, dir * 0.4f + Vector3.down, now); SplatOn(m == blower ? m.Stomach : SnAt("Chipper") ?? m.Chute, at + RandomDir() * 0.10f, 0.08f); }
        if (now - m.JamAt > 0.45f) { m.JamAt = now; HazSound(HazardSound.Gush, at, 0.4f, 20f, 0.8f + 0.2f * Rand()); }
    }

    // ======================================================================== the snow blower goes about
    private Transform blowT;
    private Rigidbody blowRb;
    private readonly List<Vector3> blowWay = new();
    private Vector3 blowP, blowLane;
    private float blowYaw, blowLookAt, blowY;
    private int blowNext, blowChasesSL;
    private bool blowBack;
    private Vector3 blowPrey; private bool blowHunts;
    private const float BlowX0 = 18.6f, BlowX1 = 32.4f, BlowZ0 = -13.0f, BlowZ1 = -3.0f;

    private void StepBlowerWay(float dt, float now)
    {
        if (blower == null || blowT == null || blowT.WasCollected || blowRb == null || blowWay.Count < 2) return;
        float k = blower.K;
        if (k < 0.3f || !blower.St.Running) return;
        // somebody near, low enough for it: it turns to them (nobody holds it)
        if (now >= blowLookAt)
        {
            blowLookAt = now + 0.3f;
            bool was = blowHunts;
            blowHunts = false;
            float best = 6.5f;
            IntPtr own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                foreach (var (z, rb, sh, _) in PartsOwn(b))
                {
                    if (blower.Eaten.Contains(rb.Pointer) || IsAway(rb.transform)) continue;
                    Vector3 c = rb.worldCenterOfMass;
                    if (c.y > blowP.y + 0.62f || c.x < BlowX0 - 0.6f || c.x > BlowX1 + 0.6f || c.z < BlowZ0 - 0.6f || c.z > BlowZ1 + 0.6f) continue;
                    float d = new Vector3(c.x - blowP.x, 0f, c.z - blowP.z).magnitude;
                    if (d < best) { best = d; blowPrey = c; blowHunts = true; }
                }
            }
            if (blowHunts && !was) blowChasesSL++;
        }
        Vector3 goal = blowHunts ? blowPrey : blowWay[blowNext];
        var to = new Vector3(goal.x - blowP.x, 0f, goal.z - blowP.z);
        float far = to.magnitude;
        if (!blowHunts && far < 0.35f)
        {
            if (blowNext == blowWay.Count - 1) blowBack = true; else if (blowNext == 0) blowBack = false;
            blowNext = Math.Clamp(blowNext + (blowBack ? -1 : 1), 0, blowWay.Count - 1);
            return;
        }
        float want = MathF.Atan2(to.x, to.z) * 57.29578f, off = want - blowYaw;
        off -= 360f * MathF.Round(off / 360f);
        blowYaw += Math.Clamp(off, -85f * dt, 85f * dt);
        float yaw = blowYaw / 57.29578f, speed = (blowHunts ? 1.25f : 0.85f) * k * Math.Max(0.12f, MathF.Cos(off / 57.29578f));
        if (now - blower.BitAt < 0.4f || (blowHunts && far < 0.75f)) speed *= 0.3f;     // (busy with him)
        var step = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * (speed * dt);
        blowP = new Vector3(Math.Clamp(blowP.x + step.x, BlowX0, BlowX1), blowP.y, Math.Clamp(blowP.z + step.z, BlowZ0, BlowZ1));
        if (Physics.Raycast(new Vector3(blowP.x, blowP.y + 0.9f, blowP.z), Vector3.down, out RaycastHit hit, 2f, SurfacesMask(), QueryTriggerInteraction.Ignore) && ((Vector3)hit.normal).y > 0.7f && MathF.Abs(hit.point.y - blowP.y) < 0.25f) blowP.y += (hit.point.y - blowP.y) * Math.Min(1f, dt * 8f);
        float shake = MathF.Sin(now * 71f) * 0.25f * k;
        blowRb.MovePosition(blowP);
        blowRb.MoveRotation(Quaternion.Euler(shake, blowYaw, shake * 0.7f));
        if ((blowP - blowLane).sqrMagnitude > 0.04f) { blowLane = blowP; Press(blowP + new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * 0.5f, yaw, 0.40f, 0.17f, 0.7f, StampLane); }
    }

    private string EaterStatus()
    {
        string One(Eater m)
        {
            if (m == null) return "";
            string s = $"{m.Name} {(m.St?.Running == true ? "on" : "off")}, bites {m.BitesSL} (cut {m.CutsSL}, in whole {m.WholeSL}, heads {m.HeadsSL}; {m.KgSL:0.0} kg, in all {m.KgAll:0}), parts pulled {m.PulledSL} frames, out of its chute {m.BitsSL} bits, still to come {m.Queue:0}";
            m.BitesSL = m.CutsSL = m.WholeSL = m.HeadsSL = m.BitsSL = m.PulledSL = 0; m.KgSL = 0f;
            return s;
        }
        string r = $"{One(chipper)}; {One(blower)} (at {blowP.x:0.0} {blowP.z:0.0}{(blowHunts ? ", after somebody" : "")}, went after somebody {blowChasesSL}x)";
        blowChasesSL = 0;
        return r;
    }
}
