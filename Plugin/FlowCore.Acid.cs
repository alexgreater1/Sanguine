using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (172) The surgeon's acid sprayer (owner's pick: "melts in layers"). Where it lands it eats into him: his skin first, then fat, then muscle,
/// at last clean bone, slower the deeper it is (a Melt: a place, how wide, how deep, how much acid still stands there). It goes on for a few
/// seconds after the spray has moved on, and runs down him and eats there as well. One wound holds all that lies together: the kind his pulled off
/// skin has (OpenWound Kind 8, Surgical), its floor lowered by how far it is eaten (FleshOpen.Melt.cs), foaming and slimy while acid is at work in it
/// (_TornAcid), fuming, his skin round it burnt (FlowCore.Surgeon.Iron.cs Burned). On the screen: his chest, a thigh, his face, his belly, one after another.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Melt { public Vector3 Rest; public float R = 0.010f, Deep, Dose, RunAt, BurnAt; public bool Burnt; }
    private const float AcidGo = 0.0105f, AcidHalf = 0.0045f;      // (m/s into his skin; as deep as this it goes half as fast)
    private const int MeltsMost = 44;
    private float acFumeAt, acSoundAt, acDue, acSaidAt = -99f;
    private int sgAcids, acMeltsSL, acMadeSL, acRunsSL, acActive, acLogs;
    private float acDeepestSL;

    // ---------------------------------------------------------------- acid on his skin there (rest space of z's part): so many seconds of it
    private void AcidAt(RagdollBody b, HitZone z, Vector3 rest, float dose, float now)
    {
        if (b == null || z == null || !PeelOn || OpenK <= 0f || opensBroken || pitMat == null) return;
        if (tornStates.TryGetValue((b.Id, z.Index), out var ts) && ts.Done > 0) return;
        if (z.Region == BodyRegion.Head && headStates.TryGetValue(b.Id, out var hs) && (hs.Done > 0 || hs.Off || hs.SpineOff || hs.Caves.Count > 0)) return;
        int chain = HumanoidTissue.ChainOf(z);
        OpenWound o = null; Melt at = null;
        float near = 0.055f, close = 0.0105f;
        foreach (var q in opens)
        {
            if (!q.Pulled || q.Id != b.Id || q.Body != b.Pointer || q.Chain != chain || q.Into != null || q.Flayed) continue;
            if (q.Zone != null && (q.Zone.Region == BodyRegion.Head) != (z.Region == BodyRegion.Head)) continue;
            foreach (var m in q.Melts)
            {
                float d = (m.Rest - rest).magnitude;
                if (d < close) { close = d; at = m; o = q; }
                if (at == null && d < near && (q.Rest - rest).magnitude < 0.19f) { near = d; o = q; }
            }
            if (o == null && q.Rim != null && Covers(q, rest, 0.006f)) o = q;      // (where his skin was pulled off already)
        }
        if (o == null)
        {
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Chain = chain, Zone = z, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Kind = 8, Surgical = true, Wide = 0.04f, Why = "acid" });
            acMadeSL++;
        }
        if (at == null)
        {
            if (o.Melts.Count >= MeltsMost) return;
            o.Melts.Add(at = new Melt { Rest = rest });
            acMeltsSL++;
        }
        at.Dose = Math.Min(at.Dose + dose, 6f);
        o.AcidAt = now;
    }

    // ---------------------------------------------------------------- each frame
    private void StepAcid(float dt, float now)
    {
        acActive = 0;
        for (int k = 0; k < opens.Count; k++)
        {
            var o = opens[k];
            if (o.Melts.Count == 0) continue;
            if (o.Rim != null)
            {
                // (foaming while it works, the slime left on it a while longer)
                float want = now - o.AcidAt < 1.0f ? 1f : 0f, was = o.Rim.Acid;
                o.Rim.Acid += Math.Clamp(want - was, -dt / 7f, dt / 0.6f);
                if (MathF.Abs(o.Rim.Acid - o.Rim.ShownAcid) > 0.04f || (o.Rim.Acid <= 0f && o.Rim.ShownAcid > 0f)) { o.Rim.ShownAcid = o.Rim.Acid; o.Rim.Redo = true; }
            }
            if (o.Into != null || o.Zone == null || o.Zone.WasCollected || o.B == null || o.B.WasCollected) continue;
            float most = 0f, sum = 0f; int going = 0; Melt pick = null;
            int n = o.Melts.Count;
            for (int i = 0; i < n; i++)
            {
                var m = o.Melts[i];
                sum += m.Deep + m.R * 0.5f;
                most = Math.Max(most, m.Deep);
                if (m.Dose <= 0f) continue;
                going++;
                if (pick == null || Rand() < 1f / going) pick = m;
                m.Dose -= dt;
                // (176: never slower than some 4 mm a second, as deep as he is thick, and wider the deeper it is: it goes through him now)
                m.Deep = Math.Min(m.Deep + dt * AcidGo / (1f + Math.Min(m.Deep / AcidHalf, 1.7f)), 0.17f);
                m.R = Math.Max(m.R, 0.010f + Math.Min(0.0125f, m.Deep * 0.62f) + Math.Max(0f, m.Deep - 0.03f) * 0.34f);
                if (m.Dose > 0.9f && m.Deep > 0.0012f && now >= m.RunAt) { m.RunAt = now + 0.45f + 0.3f * Rand(); AcidRuns(o, m, now); }
                // his skin round it burnt by it: red, blistered a little
                if (now >= m.BurnAt && m.Deep > 0.0008f) { m.BurnAt = now + 0.5f; Burned(o.B, o.Zone, m.Rest, 0.35f, now, 0.40f, m.R + 0.013f); }
            }
            acDeepestSL = Math.Max(acDeepestSL, most);
            if (going > 0)
            {
                acActive += going;
                o.AcidAt = now;
                Fumes(o, pick, going, now);
                // (told to the game as cuts as it gets into him: it bleeds and hurts him)
                if (most > o.AcidStab + 0.009f && o.B == tbMan) { o.AcidStab = most; var w = (Vector3)HumanoidTissue.FromRest60(o.Zone, pick.Rest); if (IsFiniteV(w)) CutStab(o.Zone, w, Math.Min(most, 0.02f), now); }
            }
            if (most > 0.022f && going > 0 && now >= o.EatenAt) { o.EatenAt = now + 0.4f; if (EatenThrough(o, now)) continue; }
            // made anew as it eats on
            float said = sum + 0.004f * n;
            if (o.Work == null && MathF.Abs(said - o.MeltShown) > (o.Rim == null ? 0.0002f : Math.Min(0.0014f * MathF.Sqrt(n), 0.006f)) && now - o.MadeAt > 0.32f || (going == 0 && MathF.Abs(said - o.MeltShown) > 0.0004f && o.Work == null))
            {
                o.MeltShown = said;
                o.Places.Clear(); o.Places.Add((o.Melts[n - 1].Rest, 20f));
                o.Cc = 40f; o.Total = 4f; o.Score = 2f; o.Hits++; o.LastAt = now; o.Why = "acid"; o.Hard = 0.8f; o.Hold = true; o.Looks = 0;
                o.DueAt = Math.Min(o.DueAt, now);
            }
        }
    }

    // (176) how much of him across there it has eaten (0..1): past what holds him together that part comes off, his head goes, his trunk falls in two
    private float EatenShare(OpenWound o)
    {
        float R = Math.Max(0.02f, o.Rc), best = 0f;
        var at = new List<(float U, float V, float R, float D)>();
        foreach (var m in o.Melts) { Where(o, m.Rest, o.Th0, o.Y0, o.Rc, out float u, out float v); at.Add((u, v, m.R, Math.Max(0f, m.Deep - 0.010f))); }
        foreach (var c in at)
        {
            if (c.D < 0.02f) continue;
            float sum = 0f;
            for (float u = -MathF.PI * R; u < MathF.PI * R; u += 0.006f)
            {
                float d = 0f;
                foreach (var q in at)
                {
                    float du = u - q.U, dv = (c.V - q.V) * 0.6f, far = MathF.Sqrt(du * du + dv * dv) / q.R;
                    if (far < 1f) d = Math.Max(d, q.D * Math.Min(1f, 1.6f * (1f - far)));
                }
                if (d <= 0f) continue;
                float in1 = Math.Min(d, R), past = Math.Clamp(d - R, 0f, R);
                sum += 0.006f / R * 0.5f * (R * R - (R - in1) * (R - in1) + past * past);
            }
            best = Math.Max(best, sum / (MathF.PI * R * R));
        }
        return best;
    }

    private bool EatenThrough(OpenWound o, float now)
    {
        if (o.EatenThrough) return false;
        float share = EatenShare(o);
        o.EatenK = share;
        acEatenMost = Math.Max(acEatenMost, share);
        var region = o.Zone.Region;
        bool limb = region == BodyRegion.UpperArm || region == BodyRegion.Forearm || region == BodyRegion.Thigh || region == BodyRegion.Shin, head = region == BodyRegion.Head;
        if (share < (limb ? 0.34f : head ? 0.26f : 0.24f)) return false;
        Vector3 rest = default; float w = 0f;
        foreach (var m in o.Melts) { rest += m.Rest * m.Deep; w += m.Deep; }
        rest = w > 0f ? rest / w : o.Rest;
        Vector3 p = HumanoidTissue.FromRest60(o.Zone, rest);
        if (!IsFiniteV(p)) return false;
        string what;
        if (limb)
        {
            if (LimbsK <= 0f || limbsBroken || tornStates.TryGetValue((o.Id, o.Part), out var ts) && ts.Done > 0) return false;
            foreach (var j in limbJobs) if (j.Id == o.Id) return false;
            limbJobs.Add(new LimbJob { B = o.B, Zone = o.Zone, Id = o.Id, RestY = rest.y, Way = Unit(SgDown + RandomDir() * 0.2f), Hard = 0.45f, Hang = false, Burst = false, Why = "acid" });
            what = $"his {o.Zone.name} melted through";
        }
        else if (head)
        {
            if (HeadsK <= 0f || headsBroken || o.B.Head == null || HeadOf(o.Id).Off) return false;
            HeadFrame(o.B, o.B.Head, out Vector3 hc, out _, out Vector3 up, out _);
            BreakHead(o.B, o.Id, HeadBreak.Burst, hc - up * 0.04f, up, up, 0.5f, "acid", now, null, true);
            p = hc;
            what = "his head melted away";
        }
        else
        {
            foreach (var q in fallAparts) if (q.Id == o.Id) return false;
            if (cutOpen.ContainsKey(o.Body)) return false;
            fallAparts.Add(new FallApart { B = o.B, Id = o.Id, P = p, N = SgUp, Big = 0.1f, At = now, Waves = 0, Stage = 1, NextAt = now, Why = "acid", Gently = true });
            what = "his trunk melted in two";
        }
        o.EatenThrough = true;
        acThroughSL++;
        // (what it has made of him runs away from there)
        for (int i = 0; i < 26 && FlyBudget(); i++) Droplets.Launch(p + RandomDir() * 0.05f, RandomDir() * 0.35f + SgUp * 0.25f, 0.003f + 0.004f * Rand(), BloodDroplets.Kind.Drip, 0.25f + 0.4f * Rand());
        for (int i = 0; i < 22; i++) FxBit((byte)(i % 3 == 0 ? 0 : 3), p + RandomDir() * 0.07f, SgUp * (0.15f + 0.25f * Rand()) + RandomDir() * 0.12f, 1.2f + 1.6f * Rand(), 0.02f + 0.03f * Rand());
        HazSound(HazardSound.Fizz, p, 0.4f, 10f, 0.7f);
        SgNote(Rand() < 0.5f ? "All gone" : "It ate through", 2.5f);
        if (Settings.DebugLog.Value && acLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {o.Id}: ACID ATE THROUGH HIM: {what} ({share * 100f:0}% of him across eaten there, {o.Melts.Count} spots)");
        return true;
    }
    private int acThroughSL; private float acEatenMost;

    // it runs down him from there and eats on as it goes
    private void AcidRuns(OpenWound o, Melt m, float now)
    {
        var t = HumanoidTissue.Of(o.B);
        if (t == null) return;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, m.Rest.y);
        Vector3 w = HumanoidTissue.FromRest60(o.Zone, m.Rest), c = HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, m.Rest.y, ax.y));
        if (!IsFiniteV(w) || !IsFiniteV(c)) return;
        var n = Unit(w - c);
        var g = SgDown - n * Dot(SgDown, n);
        float steep = g.magnitude;
        if (steep < 0.30f) return;
        var p = w + (g * (1f / steep) + RandomDir() * 0.35f) * 0.017f;
        if (!SkinNear(t, o.Zone, p, n * -1f, out var rest) || (rest - m.Rest).magnitude > 0.05f) return;
        float some = Math.Min(m.Dose * 0.55f, 1.1f * steep);
        m.Dose -= some * 0.8f;
        AcidAt(o.B, o.Zone, rest, some, now);
        acRunsSL++;
    }

    private void Fumes(OpenWound o, Melt m, int going, float now)
    {
        if (m == null) return;
        if (now >= acFumeAt)
        {
            acFumeAt = now + 0.05f / Math.Min(1f + going * 0.12f, 2.5f);
            Vector3 w = HumanoidTissue.FromRest60(o.Zone, m.Rest);
            if (IsFiniteV(w))
            {
                w += RandomDir() * (m.R * 0.6f);
                if (Rand() < 0.75f) FxBit(3, w + SgUp * 0.006f, SgUp * (0.14f + 0.16f * Rand()) + RandomDir() * 0.05f, 1.1f + 1.3f * Rand(), 0.012f + 0.014f * Rand());
                else FxBit(0, w + SgUp * 0.006f, SgUp * 0.16f + RandomDir() * 0.04f, 1.4f + Rand(), 0.010f + 0.010f * Rand());
                // what it has dissolved runs off him
                if (Rand() < 0.10f && FlyBudget()) Droplets.Launch(w + RandomDir() * 0.01f, RandomDir() * 0.12f + SgUp * 0.1f, 0.0022f + 0.0015f * Rand(), BloodDroplets.Kind.Drip, 0.06f + 0.06f * Rand());
            }
        }
        if (now >= acSoundAt)
        {
            acSoundAt = now + 1.45f;
            Vector3 w = HumanoidTissue.FromRest60(o.Zone, m.Rest);
            if (IsFiniteV(w)) HazSound(HazardSound.Fizz, w, Math.Min(0.13f + 0.02f * going, 0.32f), 9f, 0.9f + 0.2f * Rand());
        }
    }

    // ---------------------------------------------------------------- the spray itself: green drops down out of its nozzle
    private void AcidSpray(Vector3 nozzle, float dt)
    {
        acDue = Math.Min(acDue + dt * 85f, 8f);
        while (acDue >= 1f && waterDrops.Count < MaxWaterDrops)
        {
            acDue -= 1f;
            waterDrops.Add(new WaterDrop { P = nozzle + RandomDir() * 0.003f, V = SgDown * (1.5f + 0.8f * Rand()) + RandomDir() * 0.24f, Size = 0.0022f + 0.0026f * Rand(), Ml = 0.02f, Acid = true });
        }
        if (Time.time >= sgAcidHiss) { sgAcidHiss = Time.time + 0.8f; HazSound(HazardSound.Hiss, nozzle, 0.05f, 8f, 1.7f); }
    }
    private float sgAcidHiss;
    // (StepWater) a drop of it has landed on something that isn't him
    private void AcidLanded(Vector3 at, Vector3 n)
    {
        if (Rand() < 0.10f) FxBit(3, at + n * 0.008f, n * 0.1f + SgUp * 0.15f, 0.8f + 0.7f * Rand(), 0.010f + 0.008f * Rand());
    }

    // under its nozzle now (top: his skin there)
    private void AcidUnder(HitZone z, Vector3 p, float dt, float now)
    {
        var t = HumanoidTissue.Of(tbMan);
        if (t == null) return;
        // (a patch some 2 cm wide)
        var q = p + new Vector3(Rand() - 0.5f, 0f, Rand() - 0.5f) * 0.020f;
        if (!SkinUnder(t, z, q, out var rest)) return;
        AcidAt(tbMan, z, rest, dt * 4.2f, now);
        sgBites = now;
        if (now >= irJerkAt)
        {
            irJerkAt = now + 0.35f + 0.4f * Rand();
            try { if (!tbMan.Dead && tbMan.Motor != null && tbMan.Motor.Conscious && z.Body != null && !z.Body.isKinematic) z.Body.AddForce(RandomDir() * 0.45f, ForceMode.VelocityChange); } catch { }
        }
        if (acDeepestSL > 0.02f && now > acSaidAt + 25f) { acSaidAt = now; SgNote(Rand() < 0.5f ? "There is a skeleton in there" : "Down to the bone", 2f); }
    }
    private void WorkAcid(bool on, HitZone z, float dt, float now)
    {
        AcidSpray(new Vector3(mhP.x, mhY + 0.004f, mhP.z), dt);
        if (on && z != null) AcidUnder(z, new Vector3(mhP.x, mhTop, mhP.z), dt, now);
    }

    // ---------------------------------------------------------------- on the screen
    private Strapped AcidOn()
    {
        // (176: each place once down to the bone, then once more, much more of it: right through him)
        for (; sgAcids < 8; sgAcids++)
        {
            int at = sgAcids % 4;
            var s = Held(at == 0 ? "Chest" : at == 1 ? "Right thigh" : at == 2 ? "Head" : "Pelvis");
            if (s == null || at == 2 && (HeadOf(tbId).Off || HeadOf(tbId).Done > 0)) continue;
            return s;
        }
        return null;
    }
    private IEnumerator<bool> OpAcid(Strapped s)
    {
        if (!HasSub(5)) yield break;
        int site = sgAcids % 4;
        bool through = sgAcids >= 4;
        var side = Unit(Cross(tbX, SgUp));
        Vector3 mid = (Vector3)s.Rb.worldCenterOfMass + (site == 0 ? tbX * 0.04f + side * 0.05f : site == 1 ? tbX * 0.02f : site == 2 ? tbX * -0.01f : tbX * 0.03f);
        float along = site == 1 ? 0.085f : site == 2 ? 0.030f : 0.055f, across = site == 1 ? 0.012f : site == 2 ? 0.028f : 0.045f;
        if (!HisTop(mid.x, mid.z, out _, out _, out _, out float top, out _, true)) top = tbTop + 0.15f;
        sgSub = 5;
        var r = Reach(new Vector3(mid.x, top + 0.065f, mid.z), 2, 0f);
        while (r.MoveNext()) yield return true;
        float Long = through ? 11f : 5.5f, much = through ? 3.2f : 1.2f;
        if (through) { along *= 0.45f; across = Math.Max(across, 0.050f); }
        float t0 = Time.time;
        while (Time.time - t0 < Long)
        {
            float now = Time.time, u = (now - t0) / Long;
            var p = mid + tbX * (along * MathF.Cos(u * 9.42f)) + side * (across * MathF.Sin(u * 34f));
            bool on = HisTop(p.x, p.z, out var z, out _, out _, out float h, out _, true);
            if (on) top += (h - top) * (1f - MathF.Exp(-6f * Time.deltaTime));
            sgSpeed = 0.5f;
            sgTo = new Vector3(p.x, top + 0.065f + SgLen[2], p.z);
            var tip = new Vector3(sgW.x, sgW.y - SgLen[2], sgW.z);
            AcidSpray(tip, Time.deltaTime);
            if (HisTop(tip.x, tip.z, out z, out _, out _, out h, out _, true) && z != null) AcidUnder(z, new Vector3(tip.x, h, tip.z), Time.deltaTime * much, now);
            yield return true;
        }
        sgAcids++;
        HpSay($"body {tbId}'s {s.Name} rinsed with acid{(through ? " until it goes through" : "")}");
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
        // (left to work a moment)
        t0 = Time.time;
        while (Time.time - t0 < 1.5f) yield return true;
    }

    private string AcidStatus()
    {
        int n = 0, places = 0;
        foreach (var o in opens) if (o.Melts.Count > 0) { n++; places += o.Melts.Count; }
        string s = $"acid: eaten into {n} places of his ({places} spots, at work in {acActive}; new wounds {acMadeSL}, spots {acMeltsSL}, ran on {acRunsSL}x, deepest {acDeepestSL * 100f:0.0} cm, the most of him across eaten {acEatenMost * 100f:0}%, right through him {acThroughSL})"; acThroughSL = 0; acEatenMost = 0f;
        acMadeSL = acMeltsSL = acRunsSL = 0; acDeepestSL = 0f;
        return s;
    }
}
