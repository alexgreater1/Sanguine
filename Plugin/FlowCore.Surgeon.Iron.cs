using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (172) The surgeon's cauterizer (owner: "maybe a cauterizer that could stop bleeding wounds, but burn parts of him if its held there too
/// long"). Its glowing tip on a wound or a cut end of ours: that one chars, what stands in it boils off, it drips and spurts no more, and once
/// nothing of ours on that part is open any longer the game's own wounds there are closed as well (FlowCore.Sear.cs, SearPlace.Iron). Held on his
/// skin, or on a wound that is done already: a brand, burnt deeper and wider the longer it stays, right down to the bone. Brands are burnt
/// skin like a fire's (FlowCore.Burns.cs, FleshOpen.Burn.cs), but over a small lattice of their own (OpenWound.Brands). Acid uses them as well,
/// for the burn round what it eats. On the screen: every bleeding thing of his in turn; with nothing to close it burns a smiley into his chest.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Brand { public Vector3 Rest; public float T, R, S; }
    private float irSmokeAt, irSizzAt, irJerkAt, irOver, irSaidAt;
    private int irSealedSL, irBrandsSL, irPartsSL, irLogs;
    private float irDeepestSL;

    // the hand has let go, or changed tools (FlowCore.Surgeon.Hand.cs HandUp)
    private void ToolsUp() { irOver = 0f; stPress = false; HammerDown(); }

    // ================================================================ brands
    // how badly it is burnt after that long: red at half a second, blistered at one, charred at three, down to the bone at five
    private static float BrandStrength(float t) => t < 0.12f ? 0f : 0.22f + 0.78f * Math.Clamp((t - 0.12f) / 4.6f, 0f, 1f);

    private void Burned(RagdollBody b, HitZone z, Vector3 rest, float dt, float now, float most = 1f, float radius = 0f)
    {
        if (BurnK <= 0f || burnsBroken || b == null || z == null) return;
        if (z.Region == BodyRegion.Head && headStates.TryGetValue(b.Id, out var hs) && (hs.Done > 0 || hs.Off || hs.SpineOff)) return;
        OpenWound o = null;
        float near = 0.085f;
        foreach (var q in burns) if (q.Brands != null && q.Id == b.Id && q.Body == b.Pointer && q.Part == z.Index) { float d = (q.Brands[0].Rest - rest).magnitude; if (d < near) { near = d; o = q; } }
        if (o == null)
        {
            int mine = 0;
            foreach (var q in burns) if (q.Brands != null && q.Id == b.Id) mine++;
            if (mine >= 12) return;
            burns.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Zone = z, Chain = HumanoidTissue.ChainOf(z), Seed = Rand(), Why = "the cauterizer", Kind = 9, Brands = new(), DueAt = 0f });
        }
        Brand at = null;
        near = 0.0075f;
        foreach (var q in o.Brands) { float d = (q.Rest - rest).magnitude; if (d < near) { near = d; at = q; } }
        if (at == null)
        {
            if (o.Brands.Count >= 48) return;
            o.Brands.Add(at = new Brand { Rest = rest });
            irBrandsSL++;
        }
        at.T += dt;
        at.S = Math.Max(at.S, Math.Min(BrandStrength(at.T), most));
        at.R = Math.Max(at.R, radius > 0f ? radius : 0.0095f + 0.0165f * Math.Clamp(at.T / 5f, 0f, 1f));
        irDeepestSL = Math.Max(irDeepestSL, at.S);
        if (most > 0.6f) o.FireAt = now;
    }

    // (LookForBurns, four times a second) their own burns: one begun or made anew, the one that has changed most. True: one was begun
    private bool BeginBrands(float now)
    {
        OpenWound best = null;
        float most = 0.05f;
        foreach (var o in burns)
        {
            if (o.Brands == null) continue;
            o.Heat = MathF.Exp(-(now - o.FireAt) / 5f);
            if (o.Rim != null && MathF.Abs(o.Heat - o.Rim.Heat) > 0.05f) { o.Rim.Heat = o.Heat < 0.02f ? 0f : o.Heat; o.Rim.Redo = true; }
            float sum = 0f;
            foreach (var q in o.Brands) sum += q.S + q.R * 12f;
            o.BrandAll = sum;
            if (o.Work != null || now < o.DueAt || now - o.MadeAt < 0.4f) continue;
            float d = MathF.Abs(sum - o.BrandSaid);
            if (d > most) { most = d; best = o; }
        }
        if (best == null) return false;
        best.BrandSaid = best.BrandAll;
        var c = best.Brands[0].Rest;
        float reach = 0.03f, s = 0f;
        foreach (var q in best.Brands) { reach = Math.Max(reach, (q.Rest - c).magnitude + q.R * 1.3f); s = Math.Max(s, q.S); }
        try { ReadBurnZones(best.B.Injuries); } catch { }
        BeginBurn(best, new Vector4(c.x, c.y, c.z, reach), s, now);
        return true;
    }

    // ================================================================ a wound of ours closed
    // the wound or cut end of ours the tip is at: null = none
    private TornRim BleedsAt(RagdollBody b, Vector3 p, float reach, bool open)
    {
        TornRim best = null;
        float most = reach;
        foreach (var r in rims)
        {
            if (r.Id != b.Id || r.Body != b.Pointer || r.Burn || r.Crush || r.JawPiece || r.BoneOut || r.Bone == null || r.Bone.WasCollected || (open && r.Seared)) continue;
            Vector3 q = r.Bone.InverseTransformPoint(p);
            float d = (q - r.At).magnitude;
            if (d > 0.32f) continue;
            var o = Unit(r.Out);
            float up = Dot(q - r.At, o), side = (q - r.At - o * up).magnitude;
            if (r.EdgeAt != null) for (int i = 0; i < r.EdgeAt.Count; i += 2) d = Math.Min(d, (r.EdgeAt[i] - q).magnitude);
            if (r.Tips != null) for (int i = 0; i < r.Tips.Count; i += 3) d = Math.Min(d, (r.Tips[i] - q).magnitude);
            // (over the middle of a cut end, or in a hole)
            if (!r.Wound && MathF.Abs(up) < 0.05f && side < EndWide(r)) d = 0f;
            if (r.Wound && r.Wide > 0f && up < 0.02f && side < r.Wide) d = 0f;
            if (d < most) { most = d; best = r; }
        }
        return best;
    }
    // how wide a cut end is (m, from its middle out)
    private static float EndWide(TornRim r)
    {
        if (r.Tips == null || r.Tips.Count == 0) return 0.04f;
        float s = 0f; int n = 0;
        var o = Unit(r.Out);
        for (int i = 0; i < r.Tips.Count; i += 2) { var d = r.Tips[i] - r.At; s += (d - o * Dot(d, o)).magnitude; n++; }
        return Math.Clamp(s / n, 0.012f, 0.16f);
    }
    // its wound bleeds no more (black: how charred, 0 = stapled)
    private void CloseRim(TornRim r, float black, float now)
    {
        r.Seared = true; r.SearK = 1f; r.CharTo = black; r.Pulses = 0; r.Blood = 0f; r.PitSoak = Math.Min(r.PitSoak, 0.15f); r.Redo = true;
        foreach (var o in opens) if (o.Rim == r) o.SearedAt = now;
    }
    // the game's own wounds on that part: closed, once none of ours there is open any more
    private bool CloseGame(RagdollBody b, HitZone z, Rigidbody rb, float now, bool sure = false)
    {
        if (b == null || z == null || rb == null) return false;
        if (!sure) foreach (var r in rims) if (r.Id == b.Id && r.Body == b.Pointer && !r.Seared && !r.Burn && !r.JawPiece && !r.BoneOut && r.Zone != null && !r.Zone.WasCollected && r.Zone.Pointer == z.Pointer) return false;
        if (sears.Count > 160) sears.RemoveAt(0);
        sears.Add(new SearPlace { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Z = z, T = rb.transform, Sh = null, From = now, Until = now + 1.2f, Iron = true });
        irPartsSL++;
        return true;
    }

    // the tip is on him there: true = that closed something just now
    private bool IronAt(HitZone z, Rigidbody rb, Vector3 p, float dt, float now)
    {
        sgBites = now;
        if (now >= irSmokeAt)
        {
            irSmokeAt = now + 0.06f;
            FxBit(0, p + SgUp * 0.012f + RandomDir() * 0.006f, SgUp * (0.22f + 0.15f * Rand()) + RandomDir() * 0.05f, 1.6f + 1.4f * Rand(), 0.014f + 0.014f * Rand());
            if (Rand() < 0.12f) FxBit(1, p + SgUp * 0.006f, SgUp * (0.6f + 0.8f * Rand()) + RandomDir() * 0.5f, 0.3f + 0.4f * Rand(), 0.0018f + 0.0012f * Rand());
            if (Rand() < 0.10f) SplatOn(sgHead, p + SgUp * 0.2f, 0.006f);
        }
        if (now >= irSizzAt) { irSizzAt = now + 0.9f + 0.3f * Rand(); SizzleSound(p, 0.16f); }
        if (now >= irJerkAt)
        {
            irJerkAt = now + 0.35f + 0.4f * Rand();
            try { if (!tbMan.Dead && tbMan.Motor != null && tbMan.Motor.Conscious && !rb.isKinematic) rb.AddForce(RandomDir() * 0.45f, ForceMode.VelocityChange); } catch { }
        }
        var r = BleedsAt(tbMan, p, 0.022f, true);
        if (r != null)
        {
            irOver = 0f;
            float need = Math.Clamp(0.45f + 14f * (r.Wound ? Math.Min(r.Wide, 0.1f) : EndWide(r)), 0.6f, 1.7f);
            r.SearK = Math.Min(1f, r.SearK + dt / need);
            float to = 0.70f * r.SearK;
            if (to > r.Char) { r.Char = to; if (r.Char - r.ShownChar > 0.03f) { r.ShownChar = r.Char; r.Redo = true; } }
            r.Blood *= MathF.Exp(-3f * dt); r.PitSoak *= MathF.Exp(-1.5f * dt);
            if (r.SearK < 1f) return false;
            CloseRim(r, 0.70f, now);
            irSealedSL++;
            bool all = CloseGame(tbMan, z, rb, now);
            if (Settings.DebugLog.Value && irLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {tbId}'s {(r.Zone != null && !r.Zone.WasCollected ? r.Zone.name : "neck")} cauterized: {(r.Wound ? "a wound" : "a cut end")} of ours, {(all ? "nothing of ours on that part is open now: the game's wounds there closed too" : "others on that part still open")}");
            SgNote(all ? "It has stopped bleeding" : "That one is shut", 1.4f);
            return true;
        }
        // nothing (left) to close: it burns him
        irOver += dt;
        if (irOver < 0.35f && BleedsAt(tbMan, p, 0.022f, false) != null) return false;      // (on the one it closed just now: a moment to take it away)
        var t = HumanoidTissue.Of(tbMan);
        if (t == null || !SkinUnder(t, z, p, out var rest)) return false;
        Burned(tbMan, z, rest, dt, now);
        if (irOver > 1.6f && now > irSaidAt + 6f)
        {
            irSaidAt = now;
            SgNote(irOver > 0f && Rand() < 0.34f ? "Smells like barbecue" : Rand() < 0.5f ? "He is getting a bit crispy" : "That was not bleeding", 1.8f);
        }
        return false;
    }

    // by hand
    private void WorkIron(ref float wantY, ref float rate, bool on, HitZone z, Rigidbody rb, float dt, float now)
    {
        if (!on || z == null || rb == null) { wantY = mhTop + 0.004f; rate = 0.4f; return; }
        wantY = mhTop - 0.003f; rate = 0.25f;
        IronAt(z, rb, new Vector3(mhP.x, mhTop, mhP.z), dt, now);
    }

    // ================================================================ on the screen
    private IEnumerator<bool> OpSear(Strapped s)
    {
        if (!HasSub(4)) yield break;
        var did = new HashSet<TornRim>();
        int shut = 0;
        for (int n = 0; n < 9; n++)
        {
            // the nearest one that bleeds still, and can be reached from above
            TornRim next = null; Vector3 at = default; float most = 9f;
            foreach (var r in rims)
            {
                if (r.Id != tbId || r.Body != tbMan.Pointer || r.Seared || r.Burn || r.Crush || r.JawPiece || r.BoneOut || r.Bone == null || r.Bone.WasCollected || IsAway(r.Bone) || did.Contains(r)) continue;
                Vector3 p = r.Bone.TransformPoint(r.At);
                if (p.y < tbTop - 0.12f || (p - tbMid).magnitude > 1.35f) continue;
                float d = (new Vector3(p.x, 0f, p.z) - new Vector3(sgW.x, 0f, sgW.z)).magnitude;
                if (d < most) { most = d; next = r; at = p; }
            }
            if (next == null) break;
            did.Add(next);
            bool on = HisTop(at.x, at.z, out var z, out var rb, out _, out float top, out _);
            if (!on) { z = next.Zone ?? tbMan.Head; rb = z?.Body; top = at.y; }
            if (z == null || rb == null) continue;
            top = Math.Min(top, at.y + 0.02f);
            sgSub = 4;
            var go = Reach(new Vector3(at.x, top + 0.05f, at.z), 2, 0f);
            while (go.MoveNext()) yield return true;
            sgSpeed = 0.30f;
            sgTo = new Vector3(at.x, top - 0.002f + SgLen[2], at.z);
            while (!There) yield return true;
            float t0 = Time.time;
            while (Time.time - t0 < 2.4f && !next.Seared && rims.Contains(next))
            {
                // (straight at that one: another may lie nearer to where the tip is)
                IronAt(z, rb, new Vector3(sgW.x, top, sgW.z), Time.deltaTime, Time.time);
                if (!next.Seared && BleedsAt(tbMan, new Vector3(sgW.x, top, sgW.z), 0.022f, true) != next)
                {
                    next.SearK = Math.Min(1f, next.SearK + Time.deltaTime / 1.1f);
                    if (next.SearK >= 1f) { CloseRim(next, 0.70f, Time.time); irSealedSL++; CloseGame(tbMan, next.Zone ?? z, rb, Time.time); }
                }
                yield return true;
            }
            if (next.Seared) shut++;
            sgSpeed = 0.7f;
            sgTo = new Vector3(sgW.x, top + 0.12f + SgLen[2], sgW.z);
            while (!There) yield return true;
        }
        HpSay($"the cauterizer went over body {tbId}: {shut} wounds and cut ends closed");
        if (did.Count == 0)
        {
            // nothing to close. It has come all this way, though
            var c = Held("Chest") ?? Held("Pelvis") ?? s;
            var side = Unit(Cross(tbX, SgUp));
            var mid = (Vector3)c.Rb.worldCenterOfMass + tbX * 0.05f;
            SgNote("Nothing to close. Well, since it is hot already", 3f);
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 5) * 0.42f;
                var p = i < 2 ? mid + side * (i == 0 ? 0.021f : -0.021f) + tbX * 0.022f : mid + side * (MathF.Sin(a) * 0.040f) + tbX * (0.004f - MathF.Cos(a) * 0.036f);
                if (!HisTop(p.x, p.z, out var z, out var rb, out _, out float top, out _, true) || z == null) continue;
                var t = HumanoidTissue.Of(tbMan);
                sgSub = 4;
                if (i == 0) { var go = Reach(new Vector3(p.x, top + 0.04f, p.z), 2, 0f); while (go.MoveNext()) yield return true; }
                sgSpeed = 0.45f;
                sgTo = new Vector3(p.x, top + 0.014f + SgLen[2], p.z);
                while (!There) yield return true;
                sgTo = new Vector3(p.x, top - 0.002f + SgLen[2], p.z);
                while (!There) yield return true;
                float t0 = Time.time, dwell = i < 2 ? 0.75f : 0.45f;
                Vector3 rest = default;
                bool skin = t != null && SkinUnder(t, z, new Vector3(p.x, top, p.z), out rest);
                while (Time.time - t0 < dwell)
                {
                    if (skin) Burned(tbMan, z, rest, Time.deltaTime * (i < 2 ? 5f : 6.5f), Time.time, 0.80f, i < 2 ? 0.0085f : 0.0065f);
                    var q = new Vector3(p.x, top, p.z);
                    if (Time.time >= irSmokeAt) { irSmokeAt = Time.time + 0.07f; FxBit(0, q + SgUp * 0.01f, SgUp * 0.3f + RandomDir() * 0.05f, 1.6f + Rand(), 0.016f + 0.01f * Rand()); }
                    if (Time.time >= irSizzAt) { irSizzAt = Time.time + 0.9f; SizzleSound(q, 0.14f); }
                    yield return true;
                }
                sgTo = new Vector3(p.x, top + 0.02f + SgLen[2], p.z);
                while (!There) yield return true;
            }
            SgNote("There. Cheer up", 2.4f);
        }
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }

    private string IronStatus()
    {
        int n = 0, shown = 0;
        foreach (var o in burns) if (o.Brands != null) { n += o.Brands.Count; if (o.Rim != null) shown++; }
        string s = $"cauterizer: wounds and ends closed {irSealedSL} (parts of the game's {irPartsSL}), burnt into him {irBrandsSL} places (now {n} in {shown} burns, the worst {irDeepestSL * 100f:0}%)";
        irSealedSL = irBrandsSL = irPartsSL = 0; irDeepestSL = 0f;
        return s;
    }
}
