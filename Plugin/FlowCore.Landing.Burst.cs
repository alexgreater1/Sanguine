using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// Falls from a massive height (151, owner: "If its from a massive height, he should basically splatter and kind of explode from a fall that high up";
/// part of FallGore): from about 25 m/s (some 31 m) on he bursts apart where he lands. At once: a big splatter all round, flesh and bone thrown
/// out, his head flat. Once he has stopped moving: chest and belly burst open on both sides, his organs squeezed out, arms and legs torn off
/// and thrown aside, and his trunk torn in two at the waist. The game's own blade makes the cuts; every end is ours (LimbTear, ragged).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class FallApart { public RagdollBody B; public int Id, Stage, Waves; public Vector3 P, N; public float Big, At, NextAt, CutAt; public HitZone CutPart; public bool Gently, Ripped, Whole; public Vector3 CutP, CutN, CutLP, CutLN; public Transform CutT; public string Said = "", Why = "the fall"; public float SplatAt; }
    private string fallWhy = "the fall";                        // (154: or "the train", FlowCore.Subway.Train.cs)
    private readonly List<FallApart> fallAparts = new();
    private const float FallApartFrom = 1.3f;                    // PartLands' hardness
    private int fallApartSL, fallApartLimbsSL, fallApartHalvesSL;

    private void BurstApart(RagdollBody b, int id, FallState f, Vector3 p, Vector3 n, float s, float v, float now)
    {
        if (!Settings.GoreOn) return;
        f.Apart = true; f.ApartAt = now;
        fallApartSL++;
        Wreck(id, now, 2.5f);
        BodyBlowAt = now;
        var q = new FallApart { B = b, Id = id, P = p, N = n, Big = Math.Clamp((s - FallApartFrom) / 0.7f, 0f, 1f), At = now, Waves = 3, Why = fallWhy };
        fallAparts.Add(q);
        try { if (!b.Dead) b.Kill(); } catch { }
        // his head
        string head = "his head: nothing of ours";
        var hz = b.Head;
        if (hz != null && hz.Body != null && HeadsOn && !headsBroken && HeadsK > 0f && !bladeFailed && !tornBroken && !HeadOf(id).Off)
        {
            HeadFrame(b, hz, out Vector3 hc, out _, out _, out _);
            HeadOf(id).BlowAt = now;
            fallFlatSL++;
            BreakHead(b, id, HeadBreak.Burst, hc, n, FallSide(hc, n), 1.5f, fallWhy, now, null, true, false, fallWhy != "an explosion");      // (158: blown off down to his jaw, not flat)
            head = fallWhy == "an explosion" ? "his head blown off" : "his head splattered flat";
        }
        // his arms and legs. (186, owner: "too many of his limbs fly off": all four, always) A fall takes one or two, three only from the very top, about a third of
        // them left hanging; the others break and burst where they are. A pump or the train: two or three
        bool fell = fallWhy == "the fall", blown = fallWhy == "an explosion";
        int limbs = 0, most = fell ? 1 + (Rand() < 0.35f + 0.4f * q.Big ? 1 : 0) + (q.Big > 0.75f && Rand() < 0.3f ? 1 : 0) : blown ? 2 + (Rand() < 0.4f ? 1 : 0) : 3;
        // his trunk in two: never by a blast (owner: "the explosions from the gas pumps seem to cut him in half, oddly"), seldom by a fall
        q.Whole = blown || (fell && Rand() > 0.10f + 0.30f * q.Big);
        var uppers = new List<HitZone>();
        var t = HumanoidTissue.Of(b);
        var parts = b.Parts;
        Vector3 mid = b.Chest?.Body != null ? (Vector3)b.Chest.Body.worldCenterOfMass : p;
        if (LimbsK > 0f && !limbsBroken && !tornBroken && t != null)
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null || z.Body == null) continue;
                var r = z.Region;
                if (r == BodyRegion.UpperArm || r == BodyRegion.Thigh) uppers.Insert(rng.Next(uppers.Count + 1), z);
            }
        int opened = 0;
        foreach (var z in uppers)
            {
                HitZone lower = null;
                int chain = HumanoidTissue.ChainOf(z);
                for (int k = 0; k < parts.Count && lower == null; k++) { var w = parts[k]; if (w != null && w.Body != null && (w.Region == BodyRegion.Forearm || w.Region == BodyRegion.Shin) && HumanoidTissue.ChainOf(w) == chain) lower = w; }
                var one = lower == null || Rand() < 0.5f ? z : lower;
                if (limbs < most) { limbs += Tear(one, 0.07f * limbs); continue; }
                // (broken and crushed where he struck, one of them burst open)
                Vector3 oc = one.Body.worldCenterOfMass;
                fallBlows.Add(new BodyBlow { Zone = one.Pointer, At = oc - n * 0.04f, In = n, J = 330f + 90f * Rand(), Wide = 0.06f, Fall = true });
                if (opened == 0 && Rand() < 0.7f) { opened++; try { FallBurst(b, id, one, oc - n * 0.04f, n, 1f, false, now); } catch { } }
            }
        int Tear(HitZone z, float after)
        {
            if (tornStates.TryGetValue((id, z.Index), out var st) && st.Done > 0) return 0;
            Vector3 c = z.Body.worldCenterOfMass, rest = t.RestPoint(z, c);
            if (!IsFiniteV(rest)) return 0;
            if (st == null) tornStates[(id, z.Index)] = st = new TornState();
            bool hangs = fell && Rand() < 0.35f;
            st.Done = hangs ? 1 : 2;
            limbCutAt[(id, HumanoidTissue.ChainOf(z))] = now;
            var way = c - mid;
            way = way - n * Dot(way, n);
            way = way.magnitude > 0.04f ? Unit(way) : FallSide(c, n);
            limbJobs.Add(new LimbJob
            {
                B = b, Zone = z, Id = id, RestY = rest.y + 0.05f * (Rand() - 0.5f), Way = Unit(way + n * (0.45f + 0.35f * Rand()) + RandomDir() * 0.25f), Hard = 1.4f, Burst = true, Why = fallWhy,
                Quick = true, Since = now, NotBefore = now + after, Hang = hangs, Fling = hangs ? 0f : fell ? 0.9f + 1.2f * Rand() + 0.6f * q.Big : 1.8f + 1.6f * Rand() + 1.4f * q.Big
            });
            fallOffSL++; fallApartLimbsSL++;
            return 1;
        }
        GoreSound(GoreMix.Kind.Burst, p, 1f, 0.82f);
        GoreSound(GoreMix.Kind.Cave, p, 0.9f, 0.8f);
        q.Said = $"{head}, {limbs} arms and legs to be torn off";
        if (Settings.DebugLog.Value && fallLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {id} BURSTS APART: {(fallWhy == "an explosion" ? "blown up" : $"{(fallWhy == "the fall" ? "landed" : $"hit by {fallWhy}")} at {v:0.0} m/s (as from {v * v / 19.62f:0} m")}{(fallWhy == "an explosion" ? " (" : "; ")}hardness {s * 100f:0}%): {q.Said}, his chest and belly to burst{(q.Whole ? "" : ", his trunk to be torn in two")}");
    }

    private void UpdateAparts(float now)
    {
        for (int i = fallAparts.Count - 1; i >= 0; i--)
        {
            bool done;
            var q = fallAparts[i];
            fallWhy = q.Why;
            try { done = q.B == null || q.B.WasCollected || q.B.Id != q.Id || StepApart(q, now); }
            catch (Exception e) { done = true; if (fallErrors++ < 6) Plugin.L.LogWarning($"Sanguine: a body bursting apart: {e.Message}"); }
            fallWhy = "the fall";
            if (done) fallAparts.RemoveAt(i);
        }
    }

    private bool StepApart(FallApart q, float now)
    {
        if (now - q.At > 4f || now < q.At) return true;
        if (q.Waves > 0 && now >= q.SplatAt) { q.Waves--; FallSplat(q, now); }
        if (q.Stage == 9) return q.Waves <= 0;                 // (160: a grenade: only the splatter, FlowCore.Grenade.cs)
        HitZone chest = q.B.Chest, pelvis = null;
        var ps = q.B.Parts;
        for (int i = 0; ps != null && i < ps.Count && pelvis == null; i++) { var z = ps[i]; if (z != null && z.Region == BodyRegion.Pelvis) pelvis = z; }
        if (chest?.Body == null || pelvis?.Body == null) return q.Waves <= 0;
        switch (q.Stage)
        {
            case 0:
                if (StillFast(chest.Body, q.At, now, q.Why == "the train" ? 1.8f : 0.35f)) return false;
                foreach (var z in new[] { chest, pelvis })
                {
                    Vector3 c = z.Body.worldCenterOfMass;
                    FallBurst(q.B, q.Id, z, c - q.N * 0.08f, q.N, 1.5f, true, now);
                }
                q.Stage = 1; q.NextAt = now + 0.14f;
                return false;
            case 1:
                if (now < q.NextAt) return false;
                if (q.Whole) return q.Waves <= 0;
                return !TearInTwo(q, chest, pelvis, now);
            case 2:
            {
                if (now < q.NextAt) return false;
                // (186: the cut goes along with him while the game takes a moment to split him: his own two pieces are waited for)
                if (q.CutT != null && !q.CutT.WasCollected) { q.CutP = q.CutT.TransformPoint(q.CutLP); q.CutN = Unit(q.CutT.TransformDirection(q.CutLN)); }
                if (!OwnHalves(q.B, q.CutPart, q.CutP, q.CutN, out var a, out var d) && !CutSides(q.B, q.CutPart, q.CutP, q.CutN, out a, out d, now - q.CutAt < 0.9f))
                {
                    if (now - q.CutAt < 1.6f) { q.NextAt = now + 0.03f; return false; }
                    if (Settings.DebugLog.Value && fallLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {q.Id} burst apart, but the two halves of his trunk aren't found: the game's own ends there");
                    return true;
                }
                DropOpensAcross(q.B, q.Id, q.CutP, q.CutN);
                CleanCut(q.B, q.Id, q.CutPart, q.CutP, q.CutN, a, d, now, true);
                // (and thrown apart along it)
                var way = q.CutN - q.N * Dot(q.CutN, q.N) * 0.7f;
                if (q.Ripped) HoldRip(a, d, q.CutP, q.CutN, 0.125f, 1f, q.Id, "his waist", true, now);      // (168: long ropes of flesh between, giving one after another)
                if (q.Gently) { fallApartHalvesSL++; HeadBlood(q.CutP, q.N, 0.8f, 30, now); FallPool(q.CutP, q.N, 40f, 0.10f); return true; }      // (162: crushed through by the lift)
                a.AddForce(way * (-0.8f - 0.7f * Rand()) + q.N * (0.3f + 0.4f * Rand()), ForceMode.VelocityChange);
                d.AddForce(way * (0.8f + 0.7f * Rand()) + q.N * (0.3f + 0.4f * Rand()), ForceMode.VelocityChange);
                fallApartHalvesSL++;
                HeadBlood(q.CutP, q.N, 1.2f, 40, now);
                FallPool(q.CutP, q.N, 60f, 0.12f);
                return true;
            }
        }
        return true;
    }

    // his waist, across: false = nothing cut there
    private bool TearInTwo(FallApart q, HitZone chest, HitZone pelvis, float now)
    {
        if (bladeFailed || tornBroken || limbsBroken || tornMat == null || LimbsK <= 0f) return false;
        Vector3 pc = pelvis.Body.worldCenterOfMass, cc = chest.Body.worldCenterOfMass, up = cc - pc;
        float far = up.magnitude;
        if (!(far > 0.12f && far < 0.7f)) return false;
        Vector3 p = pc + up * (0.42f + 0.10f * Rand()), n = Unit(Unit(up) + RandomDir() * 0.18f), move = q.N * -1f;
        if (MathF.Abs(Dot(move, n)) > 0.9f) move = Cross(n, Vector3.right);
        string words = "";
        SlicesNow(q.B);
        q.CutPart = pelvis;
        int made = Chop(q.B, pelvis.Body, p, n, move, 0.27f, true, false, ref words, 0.30f);
        if (made <= 0) { q.CutPart = chest; made = Chop(q.B, chest.Body, p, n, move, 0.27f, true, false, ref words, 0.30f); }
        if (made > 0) NewCutPlane(q.B, p, n, out p, out n);
        if (Settings.DebugLog.Value && fallLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {q.Id} {(made > 0 ? $"TORN IN TWO at the waist by {q.Why} (his {q.CutPart.name}; {words.Trim()})" : $"burst apart, but the game wouldn't cut his trunk ({words.Trim()})")}");
        if (made <= 0) return false;
        q.CutT = q.CutPart.Body.transform; q.CutLP = q.CutT.InverseTransformPoint(p); q.CutLN = q.CutT.InverseTransformDirection(n);
        q.CutP = p; q.CutN = n; q.CutAt = now; q.NextAt = now; q.Stage = 2;
        return true;
    }

    // a third of the splatter (over three frames): pools and long crooked streaks out from where he hit, drops, flesh, mist
    private void FallSplat(FallApart q, float now)
    {
        float amount = Math.Clamp(Settings.Blood(Settings.FallSplatter), 0f, 3f), big = 0.75f + 0.5f * q.Big;
        Vector3 p = q.P, n = q.N;
        var t1 = Unit(Cross(n, MathF.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up));
        var t2 = Cross(n, t1);
        bool floor = n.y > 0.6f;
        float F(float a, float b) => a + (b - a) * Rand();
        Vector3 Round(float a) => t1 * MathF.Cos(a) + t2 * MathF.Sin(a);
        if (amount > 0f)
        {
            if (floor)
            {
                if (q.Waves == 2) Route(p + n * 0.02f, 70f * big * amount, 0f, 0.17f);
                for (int i = 0; i < 3; i++) Route(p + n * 0.02f + Round(F(0f, 6.283f)) * F(0.12f, 0.55f), F(6f, 18f) * big * amount, 0f, F(0.05f, 0.10f));
                int streaks = (int)(F(6f, 9f) * big);
                float a0 = F(0f, 6.283f);
                for (int i = 0; i < streaks; i++)
                {
                    float a = a0 + i * 6.2831853f / streaks + Gauss() * 0.35f, len = F(0.5f, 2.3f) * (0.45f + 0.55f * Rand()) * big, bend = Gauss() * 0.10f, ml = F(1.6f, 5.0f) * big * amount;
                    var dir = Round(a);
                    // (not on through a wall)
                    if (Physics.Raycast(p + n * 0.12f, dir, out var wall, len + 0.15f, SurfacesMask(), QueryTriggerInteraction.Ignore)) len = Math.Max(wall.distance - 0.05f, 0f);
                    if (len < 0.15f) continue;
                    var cur = p + dir * 0.10f;
                    const int segs = 7;
                    for (int s = 0; s < segs; s++)
                    {
                        a += bend + Gauss() * 0.09f;
                        dir = Round(a);
                        var next = cur + dir * (len / segs * F(0.7f, 1.3f));
                        float left = 1f - s / (float)segs;
                        // (broken here and there, more towards its end)
                        if (Rand() < 0.94f - 0.30f * (1f - left)) SmearLine(cur, next, ml * 0.25f * left, (0.006f + 0.017f * left) * F(0.75f, 1.25f));
                        cur = next;
                    }
                    Route(cur + dir * 0.01f, ml * 0.10f, 0f, F(0.007f, 0.016f));
                    if (Rand() < 0.6f) Route(cur + dir * F(0.04f, 0.22f), ml * 0.04f, 0f, F(0.004f, 0.008f));
                }
            }
            int drops = (int)(38f * big * Math.Min(amount, 1.6f));
            for (int i = 0; i < drops; i++)
            {
                var side = Round(F(0f, 6.283f));
                var v = side * F(1.2f, 6.5f) + n * F(0.6f, 4.6f);
                var at = p + n * 0.05f + side * F(0.03f, 0.18f);
                float dm = F(0.15f, 1.0f) * amount;
                var kind = Rand() < 0.55f ? BloodDroplets.Kind.Spray : BloodDroplets.Kind.Spurt;
                bool lands = PredictLanding(at, v, out Vector3 hitP, out Vector3 hitN, out float tFly, out float vHit);
                if (lands && hitN.y > 0.6f) { slamLandings.Add(new SlamLanding { At = now + tFly, P = hitP, Ml = dm, Speed = vHit }); Droplets.Launch(at, v, SlamDropSize(dm), kind, 0.0005f); }
                else if (Droplets.Launch(at, v, SlamDropSize(dm), kind, dm)) TrackDrop(at, v, dm);
                slamDropsSinceLog++;
            }
            Cloud(p + n * 0.15f, Unit(n + RandomDir() * 0.5f), 6f * big, 1f, 0.6f, now);
        }
        float many = Math.Clamp(Settings.Gore(Settings.FleshChunks), 0f, 3f), far = Math.Min(Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f), 2.5f);
        int bits = (int)(14f * big * many);
        for (int i = 0; i < bits; i++)
        {
            var side = Round(F(0f, 6.283f));
            float size = F(0.005f, 0.012f) + (Rand() < 0.35f ? F(0.004f, 0.016f) : 0f), r = Rand();
            Throw(p + n * 0.06f + side * F(0.02f, 0.2f), (side * F(0.8f, 4.2f) + n * F(0.8f, 3.6f)) * (far * (size > 0.016f ? 0.7f : 1f)), size, r < 0.74f ? (byte)0 : r < 0.88f ? (byte)2 : (byte)1, q.B.Pointer, q.Id, now);
        }
    }
}