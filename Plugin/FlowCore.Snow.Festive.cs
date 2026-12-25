using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (178) The festive things of the ski town. Santa hats lie about in the shops, the stalls and the lodge: picked up with the game's own grab and let go over a CARL's head, he wears it, till
/// it is grabbed off him, shot or blown off, or his head goes. Presents under the tree and in the houses: opened with the grab, a shot, a blast or somebody falling onto them; some blow up
/// after a moment's fizzing, others hold a hat, a jelly brain, snow, somebody's leftovers. Icicles along the lodge's porch come down when shot, shaken or by themselves, and go into
/// whoever stands under them; they grow back.
/// </summary>
internal sealed partial class FlowCore
{
    // ======================================================================== Santa hats
    private sealed class SantaHat { public Transform T; public Rigidbody Rb; public BoxCollider Col; public RagdollBody On; public int Id; public Transform Head; public Vector3 LP, WasP, WasV; public Quaternion LQ; public bool Held, Fresh; public float WornAt; }
    private readonly List<SantaHat> santaHats = new();
    private SantaHat hatOffered;
    internal static int HatsWorn;
    private int hatPutSL, hatOffSL, hatTakenSL; private bool hatTold, hatsBroken;

    private SantaHat MakeHat(Transform t)
    {
        var h = new SantaHat { T = t };
        h.Col = new BoxCollider(t.gameObject.AddComponent(Il2CppType.Of<BoxCollider>()).Pointer) { center = new UnityEngine.Vector3(0f, 0.075f, 0f), size = new UnityEngine.Vector3(0.20f, 0.15f, 0.20f) };
        h.Rb = new Rigidbody(t.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.25f, linearDamping = 0.6f, angularDamping = 1.5f };
        h.Rb.maxDepenetrationVelocity = 0.5f;
        h.Rb.Sleep();                                             // (it lies as the map put it, till something touches it)
        siteLoose.Add(h.Col.Pointer); snLoose[h.Col.Pointer] = t;
        SnBloody(t);
        santaHats.Add(h);
        return h;
    }

    private static Vector3 HatMid(SantaHat h) => (Vector3)h.T.position + (Vector3)h.T.up * 0.07f;

    private void StepHats(float dt, float now)
    {
        int worn = 0;
        for (int i = santaHats.Count - 1; i >= 0; i--)
        {
            var h = santaHats[i];
            if (h.T == null || h.T.WasCollected || h.Rb == null || h.Rb.WasCollected) { santaHats.RemoveAt(i); continue; }
            if (h.On != null) { if (h == hatOffered || WearsOn(h, dt, now)) worn++; continue; }
            bool held = false;
            foreach (var r in heldNow) if (r != null && r.Pointer == h.Rb.Pointer) { held = true; break; }
            if (held)
            {
                if (!h.Held) { hatTakenSL++; if (!hatTold) { hatTold = true; SanguineMenu.Note("Let go of it over somebody's head", 3.5f); } }
                h.Held = true;
                continue;
            }
            if (!h.Held) continue;
            h.Held = false;
            // let go: over a head?
            RagdollBody best = null; float near = 0.34f;
            IntPtr own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own || b.Head?.Body == null || IsAway(b.Head.Body.transform) || HeadGone(b)) continue;
                if (((Vector3)b.Head.Body.worldCenterOfMass - (Vector3)h.T.position).sqrMagnitude > 0.5f) continue;
                bool taken = false;
                foreach (var o in santaHats) if (o != h && o.On != null && o.On.Pointer == b.Pointer) taken = true;
                if (taken) continue;
                HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
                float d = Math.Min((hc + up * 0.10f - (Vector3)h.T.position).magnitude, (hc + up * 0.12f - HatMid(h)).magnitude);
                if (d < near) { near = d; best = b; }
            }
            if (best != null) PutHatOn(h, best, now);
        }
        HatsWorn = worn;
    }
    private bool HeadGone(RagdollBody b) { try { return headStates.TryGetValue(b.Id, out var s) && (s.Off || (s.Done > 0 && !s.Hinged)); } catch { return false; } }

    private void PutHatOn(SantaHat h, RagdollBody b, float now)
    {
        try
        {
            HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out Vector3 fwd);
            var crown = hc + up * 0.112f;
            try
            {
                var t = HumanoidTissue.Of(b);
                if (t != null && SkinHit(t, b.Head, hc + up * 0.28f, up * -1f, 0f, 0.24f, out Vector3 rest, out _))
                {
                    Vector3 w = HumanoidTissue.FromRest60(b.Head, rest);
                    float hi = Dot(w - hc, up);
                    if (hi > 0.06f && hi < 0.19f) crown = hc + up * hi;
                }
            }
            catch { }
            var tilt = Quaternion.LookRotation(fwd, up) * Quaternion.Euler(-9f + 5f * Rand(), 40f * (Rand() - 0.5f), 7f * (Rand() - 0.5f));
            var at = crown - up * 0.060f - fwd * 0.006f;
            h.Rb.isKinematic = true;
            h.Col.enabled = false;
            h.On = b; h.Id = b.Id; h.Head = b.Head.Body.transform; h.WornAt = now; h.Fresh = true;
            var inv = Quaternion.Inverse(h.Head.rotation);
            h.LP = (Vector3)(inv * (at - (Vector3)h.Head.position));
            h.LQ = inv * tilt;
            h.T.SetPositionAndRotation(at, tilt);
            hatPutSL++;
            HazSound(HazardSound.Ding, at, 0.18f, 10f, 1.6f);
            SnSay($"body {h.Id} wears a Santa hat now");
        }
        catch (Exception e) { h.On = null; if (!hatsBroken) { hatsBroken = true; Plugin.L.LogWarning($"Sanguine: a hat couldn't be put on: {e.Message}"); } }
    }

    // false: it has come off
    private bool WearsOn(SantaHat h, float dt, float now)
    {
        bool gone = h.On.WasCollected || h.Head == null || h.Head.WasCollected || h.On.Id != h.Id;
        Vector3 mid = HatMid(h);
        if (gone) { HatOff(h, Vector3.up * 0.5f); return false; }
        if (IsAway(h.Head) || HeadGone(h.On)) { HatOff(h, Vector3.up * (2.6f + 1.4f * Rand()) + RandomDir() * 1.1f); return false; }
        foreach (var s in snShots) if (SnShotAt(s, mid + (Vector3)h.T.up * 0.05f, 0.10f, out _)) { HatOff(h, s.Dir * 2.8f + Vector3.up * 1.6f); SplatOn(h.T, mid, 0.03f); return false; }
        foreach (var at in snBlasts) if ((at - mid).sqrMagnitude < 25f) { HatOff(h, Unit(mid - at) * 4f + Vector3.up * 2.5f); return false; }
        Vector3 p = (Vector3)h.Head.position + (Vector3)(h.Head.rotation * h.LP);
        var v = dt > 1e-4f ? (p - h.WasP) * (1f / dt) : h.WasV;
        if (!h.Fresh && (v - h.WasV).magnitude > 7.5f && v.magnitude < 60f && now - h.WornAt > 0.3f) { HatOff(h, h.WasV * 0.7f + Vector3.up * 1.2f); return false; }
        h.Fresh = false;
        h.WasV = h.WasV + (v - h.WasV) * Math.Min(1f, dt * 20f); h.WasP = p;
        h.T.SetPositionAndRotation(p, h.Head.rotation * h.LQ);
        return true;
    }
    private void HatOff(SantaHat h, Vector3 v)
    {
        h.On = null; h.Head = null; h.WasV = default;
        hatOffSL++;
        try { h.Col.enabled = true; h.Rb.isKinematic = false; h.Rb.linearVelocity = v; h.Rb.angularVelocity = RandomDir() * 5f; } catch { }
    }

    /// <summary>before the game's grab: a worn hat the player looks at becomes something it can take</summary>
    internal static void OfferHat(LabPlayer pl, int by, Vector3 palm)
    {
        var s = self;
        if (s == null || pl == null || s.player == null || pl.Pointer != s.player.Pointer) return;
        try
        {
            s.HatBack();
            SantaHat best = null; float near = 9f;
            Vector3 from = default, dir = default;
            if (by == 0) { if (pl.grabbed != null || pl.View == null) return; from = pl.View.transform.position; dir = pl.View.transform.forward; }
            foreach (var h in s.santaHats)
            {
                if (h.On == null || h.T == null || h.T.WasCollected) continue;
                Vector3 m = HatMid(h) + (Vector3)h.T.up * 0.03f;
                float d;
                if (by == 0) { float along = Dot(m - from, dir); if (along < 0.1f || along > 3.2f || (from + dir * along - m).magnitude > 0.10f) continue; d = along; }
                else { d = (m - palm).magnitude; if (d > 0.14f) continue; }
                if (d < near) { near = d; best = h; }
            }
            if (best == null) return;
            best.Col.enabled = true;
            best.Rb.isKinematic = false;
            Physics.SyncTransforms();
            s.hatOffered = best;
        }
        catch { s.hatOffered = null; }
    }
    internal static void TookHat(LabPlayer pl, int by, Rigidbody got)
    {
        var s = self;
        if (s?.hatOffered == null) return;
        var h = s.hatOffered;
        try { if (got != null && got.Pointer == h.Rb.Pointer) { h.On = null; h.Head = null; h.Held = true; s.hatOffered = null; s.hatOffSL++; return; } } catch { }
        s.HatBack();
    }
    private void HatBack()
    {
        var h = hatOffered; hatOffered = null;
        if (h == null) return;
        try { h.Rb.isKinematic = true; h.Col.enabled = false; } catch { }
    }

    // ======================================================================== presents
    private const int GBomb = 0, GHat = 1, GBrain = 2, GSnow = 3, GGore = 4, GEmpty = 5;
    private sealed class Gift { public string Name; public Transform T, Box, Lid; public Vector3 C, Half; public int What; public MachineButton Btn; public int Seen; public bool Open; public float FuseAt = -1f, HissAt; }
    private readonly List<Gift> gifts = new();
    private readonly List<GameObject> giftHold = new();
    private Transform hatTemplate;
    private int giftOpenSL, giftBoomSL, giftBoomAll, giftSkinTurn;

    private string SetupGifts()
    {
        gifts.Clear(); giftHold.Clear();
        var had = ButtonsThere(giftHold);
        int buttons = 0;
        for (int i = 0; i < 60; i++)
        {
            var t = SnAt($"Present {i}");
            if (t == null) break;
            var g = new Gift { Name = $"Present {i}", T = t, Box = t.Find("Box"), Lid = t.Find("Lid") };
            var r = SnRend(g.Box);
            var c = SnCol(t);
            Vector3 mid = r != null ? (Vector3)r.bounds.center : (Vector3)t.position + Vector3.up * 0.12f, e = r != null ? (Vector3)r.bounds.extents : new Vector3(0.15f, 0.12f, 0.15f);
            g.C = mid; g.Half = e;
            float q = Rand();
            g.What = q < 0.36f ? GBomb : q < 0.50f ? GHat : q < 0.63f ? GBrain : q < 0.77f ? GSnow : q < 0.90f ? GGore : GEmpty;
            SnLoose(t, g.Box ?? t);
            if (g.Box != null) SnBloody(g.Box);
            try { g.Btn = ButtonOn(t, had); g.Seen = g.Btn.Presses; buttons++; } catch { g.Btn = null; }
            gifts.Add(g);
        }
        return $"presents {gifts.Count} (to be opened with the grab {buttons})";
    }

    private void StepPresents(float dt, float now)
    {
        if (gifts.Count == 0) return;
        foreach (var g in gifts)
        {
            if (g.T == null || g.T.WasCollected) continue;
            if (g.FuseAt >= 0f)
            {
                var at = g.C + Vector3.up * g.Half.y * 0.6f;
                for (int i = 0; i < 2; i++) FxBit(1, at, (Vector3.up + RandomDir() * 0.7f) * (0.8f + 1.8f * Rand()), 0.25f + 0.3f * Rand(), 0.003f + 0.003f * Rand());
                if (now >= g.HissAt) { g.HissAt = now + 0.9f; HazSound(HazardSound.Fizz, at, 0.5f, 18f, 1.5f); }
                if (now >= g.FuseAt) GiftBlows(g, now);
                continue;
            }
            if (g.Open) continue;
            string by = null; Vector3 way = Vector3.up;
            if (g.Btn != null) try { if (!g.Btn.WasCollected && g.Btn.Presses > g.Seen) { g.Seen = g.Btn.Presses; by = "by hand"; } } catch { g.Btn = null; }
            if (by == null) foreach (var s in snShots) if (SnShotAt(s, g.C, Math.Max(g.Half.x, Math.Max(g.Half.y, g.Half.z)) * 1.05f, out _)) { by = "shot"; way = s.Dir + Vector3.up * 0.8f; break; }
            if (by == null) foreach (var at in snBlasts) if ((at - g.C).magnitude < 3.2f) { by = "a blast"; way = Unit(g.C - at) + Vector3.up; break; }
            if (by != null) OpenGift(g, by, way, now);
        }
        // somebody thrown onto one
        if (bodies.Count == 0) return;
        var b = bodies[giftSkinTurn++ % bodies.Count];
        if (b == null || b.WasCollected || b.Pointer == OwnBody() || b.Chest?.Body == null) return;
        Vector3 cc = b.Chest.Body.worldCenterOfMass;
        if (((Vector3)b.Chest.Body.linearVelocity).sqrMagnitude < 6f) return;
        foreach (var g in gifts)
        {
            if (g.Open || (g.C - cc).sqrMagnitude > 1.4f) continue;
            foreach (var (_, rb, sh, _) in PartsOwn(b))
                if (((Vector3)rb.linearVelocity).magnitude > 2.8f && ((Vector3)sh.ClosestPoint(g.C) - g.C).magnitude < Math.Max(g.Half.x, g.Half.z) + 0.05f) { OpenGift(g, "somebody fell onto it", Vector3.up, now); return; }
        }
    }

    private void OpenGift(Gift g, string by, Vector3 way, float now)
    {
        g.Open = true;
        giftOpenSL++;
        Vector3 top = g.C + Vector3.up * g.Half.y;
        HazSound(HazardSound.Plop, top, 0.5f, 14f, 1.7f);
        try
        {
            if (g.Lid != null)
            {
                var go = g.Lid.gameObject;
                var bc = new BoxCollider(go.AddComponent(Il2CppType.Of<BoxCollider>()).Pointer);
                siteLoose.Add(bc.Pointer); snLoose[bc.Pointer] = g.Lid;
                g.Lid.SetParent(snHold, true);
                var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.3f, maxDepenetrationVelocity = 1.5f };
                rb.linearVelocity = Unit(way) * 1.1f + Vector3.up * (1.6f + 1.2f * Rand());
                rb.angularVelocity = RandomDir() * 6f;
            }
        }
        catch { }
        for (int i = 0; i < 4; i++) ThrowPiece($"Present scrap {i}", top + RandomDir() * 0.05f, RandomDir() * 1.2f + Vector3.up * (1.4f + 1.4f * Rand()), 0.05f);
        for (int i = 0; i < 14; i++) FxBit(1, top, (Vector3.up + RandomDir() * 0.8f) * (0.8f + 1.4f * Rand()), 0.5f + 0.5f * Rand(), 0.003f + 0.002f * Rand());
        bool hand = by == "by hand";
        string says = "";
        switch (g.What)
        {
            case GBomb: g.FuseAt = now + (by == "a blast" ? 0.08f + 0.35f * Rand() : hand ? 0.9f + 0.7f * Rand() : 0.3f + 0.5f * Rand()); g.HissAt = 0f; if (hand) says = "It's ticking. RUN."; break;
            case GHat:
                try
                {
                    if (hatTemplate != null)
                    {
                        var go = new GameObject(Object.Instantiate((Object)hatTemplate.gameObject, snHold, false).Pointer);
                        go.transform.SetPositionAndRotation(top + Vector3.up * 0.05f, Quaternion.Euler(0f, 360f * Rand(), 0f));
                        go.SetActive(true);
                        var r = FindRenderer(go);
                        if (r != null) { snKeep.Add(go); snRends[go.Pointer] = r; }
                        var h = MakeHat(go.transform);
                        h.Rb.WakeUp();
                        h.Rb.linearVelocity = Vector3.up * 2.2f + RandomDir() * 0.4f;
                    }
                }
                catch (Exception e) { SnSay($"no hat in the present: {e.Message}"); }
                if (hand) says = "A Santa hat! It would suit somebody";
                break;
            case GBrain:
                for (int i = 0; i < 3; i++) JellyAt(IntPtr.Zero, 0, rng.Next(6), top + RandomDir() * 0.04f, Vector3.up * (1.6f + Rand()) + RandomDir() * 0.7f, now);
                GoreSound(GoreMix.Kind.Squish, top, 0.7f, 1f);
                if (hand) says = "Just what you always wanted: brains";
                break;
            case GSnow:
                for (int i = 0; i < 5; i++) ThrowPiece($"Snow clod {rng.Next(3)}", top + RandomDir() * 0.05f, Vector3.up * (1.6f + 1.4f * Rand()) + RandomDir() * 1.1f, 0.4f);
                for (int i = 0; i < 20; i++) FxBit(2, top, (Vector3.up + RandomDir() * 0.8f) * (1f + 1.6f * Rand()), 1.4f, 0.004f + 0.005f * Rand(), g.C.y - g.Half.y);
                if (hand) says = "Snow. Somebody went to a lot of trouble";
                break;
            case GGore:
                HeadBlood(top, Vector3.up, 0.6f, 40, now);
                for (int i = 0; i < 9; i++) Throw(top + RandomDir() * 0.04f, Vector3.up * (1.2f + 1.6f * Rand()) + RandomDir() * 0.9f, 0.008f + 0.018f * Rand(), i % 3 == 0 ? (byte)2 : (byte)0, IntPtr.Zero, 0, now, 0.04f);
                GoreSound(GoreMix.Kind.Burst, top, 0.7f, 1.1f);
                if (g.Box != null) SplatOn(g.Box, top, 0.12f);
                if (hand) says = "Somebody's leftovers. It is the thought that counts";
                break;
            default: if (hand) says = "Socks. They got away"; break;
        }
        if (says.Length > 0) SanguineMenu.Note(says, 3f);
        SnSay($"{g.Name} opened ({by}): {g.What switch { GBomb => "A BOMB", GHat => "a hat", GBrain => "jelly brains", GSnow => "snow", GGore => "leftovers", _ => "nothing" }}");
    }

    private MeshRenderer FindRenderer(GameObject go)
    {
        try
        {
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++) { if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); if (r.gameObject.Pointer == go.Pointer) return r; }
        }
        catch { }
        return null;
    }

    private void GiftBlows(Gift g, float now)
    {
        g.FuseAt = -1f;
        giftBoomSL++; giftBoomAll++;
        var up = new UnityEngine.Vector3(0f, 1f, 0f);
        try { if (g.Box != null) g.Box.gameObject.SetActive(false); } catch { }
        foreach (var c in SnColsOf(g.T)) try { c.enabled = false; } catch { }
        var fx = LabEffects.Live;
        if (fx != null) try { FragBlast.Detonate(fx, g.C, up, 0.5f, MathF.Cbrt(0.5f)); } catch (Exception e) { SnSay($"the game's blast for a present failed: {e.Message}"); }
        try { Grenades1065.Ignite(g.C, 1.1f, 6f); } catch { }
        try { Grenades1065.Smoke(g.C + Vector3.up * 0.4f, 5, 0.6f, 0.8f, 5f, new Color(0.10f, 0.09f, 0.085f)); } catch { }
        for (int i = 0; i < 12; i++) ThrowPiece($"Present scrap {i % 4}", g.C + RandomDir() * 0.1f, RandomDir() * 4f + Vector3.up * (2f + 3f * Rand()), 0.05f);
        for (int i = 0; i < 40; i++) FxBit(1, g.C, RandomDir() * (2f + 5f * Rand()) + Vector3.up * 1.5f, 0.6f + 0.8f * Rand(), 0.004f + 0.004f * Rand(), g.C.y - g.Half.y);
        if (SnGround(g.C.x, g.C.z, g.C.y + 0.2f, out float y)) { if (OnSnow(g.C)) Press(new Vector3(g.C.x, y, g.C.z), 6.28f * Rand(), 0.55f, 0.60f, 0.9f); SnowPart("Scorch small", new Vector3(g.C.x, y + 0.012f, g.C.z), Quaternion.Euler(0f, 360f * Rand(), 0f)); }
    }

    // ======================================================================== icicles
    private sealed class Icy { public Transform T, Par; public Vector3 At, V; public Quaternion Q; public float H, R, Back, StuckAt, Grow = 1f, Shake; public int Is; public Collider Col; public RagdollBody In; public int Id; }     // Is: 0 hangs, 1 loosened, 2 falls, 3 in him, 4 gone
    private readonly List<Icy> icies = new();
    private float icyNextAt;
    private int icyFellSL, icyStuckSL, icyPlayerSL;

    private string SetupIcicles(float now)
    {
        icies.Clear();
        for (int i = 0; i < 80; i++)
        {
            var t = SnAt($"Icicle {i}");
            if (t == null) break;
            var q = new Icy { T = t, Par = t.parent, At = t.localPosition, Q = t.localRotation, Col = SnCol(t) };
            var r = SnRend(t);
            q.H = r != null ? Math.Clamp(((Vector3)r.bounds.extents).y * 2f - 0.045f, 0.08f, 1.6f) : 0.4f;
            q.R = 0.018f + q.H * 0.045f;
            SnLoose(t); SnBloody(t);
            icies.Add(q);
        }
        icyNextAt = now + 30f + 40f * Rand();
        return $"icicles {icies.Count}";
    }

    private void StepIcicles(float dt, float now)
    {
        if (icies.Count == 0) return;
        if (now >= icyNextAt) { icyNextAt = now + 28f + 45f * Rand(); var q = icies[rng.Next(icies.Count)]; if (q.Is == 0 && q.Grow >= 1f) { q.Is = 1; q.Shake = now + 0.5f + 0.6f * Rand(); } }
        foreach (var q in icies)
        {
            if (q.T == null || q.T.WasCollected) { q.Is = 5; continue; }
            switch (q.Is)
            {
                case 0:
                {
                    if (q.Grow < 1f) { q.Grow = Math.Min(1f, q.Grow + dt / 40f); q.T.localScale = new Vector3(q.Grow, q.Grow, q.Grow); }
                    Vector3 mid = (Vector3)q.T.position - new Vector3(0f, q.H * 0.45f * q.Grow, 0f);
                    foreach (var s in snShots)
                    {
                        if (LineToStretch(s.From, s.Dir, s.Far + 0.3f, q.T.position, (Vector3)q.T.position - new Vector3(0f, q.H * q.Grow, 0f), out _) < q.R + 0.035f) { Loosen(q, now, 0f); break; }
                        if ((s.From - mid).sqrMagnitude < 80f && Rand() < 0.02f) { q.Is = 1; q.Shake = now + 0.2f + 0.8f * Rand(); break; }       // (the bang)
                    }
                    if (q.Is == 0) foreach (var at in snBlasts) if ((at - mid).sqrMagnitude < 90f) { q.Is = 1; q.Shake = now + 0.05f + 0.5f * Rand(); break; }
                    break;
                }
                case 1: if (now >= q.Shake) Loosen(q, now, 0f); break;
                case 2: IcyFalls(q, dt, now); break;
                case 3:
                    if (q.In == null || q.In.WasCollected || q.In.Id != q.Id || now - q.StuckAt > 55f) IcyGone(q, now, false);
                    break;
                case 4:
                    if (now < q.Back) break;
                    q.Is = 0; q.Grow = 0.12f; q.V = default;
                    try { q.T.SetParent(q.Par, false); q.T.localPosition = q.At; q.T.localRotation = q.Q; q.T.localScale = new Vector3(q.Grow, q.Grow, q.Grow); if (q.Col != null) q.Col.enabled = true; q.T.gameObject.SetActive(true); } catch { q.Is = 5; }
                    break;
            }
        }
    }
    private void Loosen(Icy q, float now, float v)
    {
        q.Is = 2; q.V = new Vector3(0f, -v, 0f);
        icyFellSL++;
        try { if (q.Col != null) q.Col.enabled = false; } catch { }
        HazSound(HazardSound.Snap, q.T.position, 0.35f, 16f, 1.9f + 0.3f * Rand());
    }
    private void IcyGone(Icy q, float now, bool shards)
    {
        q.Is = 4; q.Back = now + 80f + 60f * Rand();
        Vector3 p = q.T.position;
        try { q.T.SetParent(q.Par, true); q.T.gameObject.SetActive(false); } catch { }
        q.In = null;
        if (!shards) return;
        HazSound(HazardSound.Shatter, p, 0.3f, 16f, 1.7f + 0.3f * Rand());
        for (int i = 0; i < 4; i++) ThrowPiece($"Icicle shard {rng.Next(3)}", p - new Vector3(0f, q.H * (0.2f + 0.7f * Rand()), 0f), RandomDir() * 1.1f + Vector3.up * (0.4f + 0.8f * Rand()), 0.1f);
        for (int i = 0; i < 8; i++) FxBit(2, p - new Vector3(0f, q.H, 0f), RandomDir() * 1.2f + Vector3.up, 0.8f, 0.004f + 0.004f * Rand(), p.y - q.H);
    }
    private void IcyFalls(Icy q, float dt, float now)
    {
        q.V += new Vector3(0f, -9.81f * dt, 0f);
        Vector3 top = q.T.position, tip = top - new Vector3(0f, q.H * q.Grow, 0f);
        float step = -q.V.y * dt;
        // the player under it
        if (player != null && !player.WasCollected)
        {
            Vector3 f = player.transform.position;
            if ((f.x - tip.x) * (f.x - tip.x) + (f.z - tip.z) * (f.z - tip.z) < 0.05f && tip.y < f.y + 1.8f && tip.y > f.y + 0.9f)
            {
                var b = HurtablePlayer();
                if (b != null) { var (z, at, d) = PlNearest(b, tip); if (z != null && d < 0.3f) { PlStab(b, z, at, Vector3.down, Math.Min(0.05f + 0.015f * -q.V.y, 0.14f), 0.012f, "an icicle"); icyPlayerSL++; } }
                IcyGone(q, now, true);
                return;
            }
        }
        if (Physics.Raycast(tip + new Vector3(0f, 0.05f, 0f), Vector3.down, out RaycastHit hit, step + 0.06f, unchecked((int)0xFFFFFFFB), QueryTriggerInteraction.Ignore))
        {
            if (-q.V.y > 2f && IcyInto(q, hit.collider, hit.point, now)) return;
            q.T.position = top - new Vector3(0f, Math.Min(step, 0.05f), 0f);
            IcyGone(q, now, true);
            return;
        }
        q.T.position = top - new Vector3(0f, step, 0f);
        if (tip.y < -6f) IcyGone(q, now, false);
    }
    private bool IcyInto(Icy q, Collider c, Vector3 p, float now)
    {
        if (c == null) return false;
        IntPtr cp = c.Pointer, own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own || b.Chest?.Body == null || ((Vector3)b.Chest.Body.worldCenterOfMass - p).magnitude > 2.2f) continue;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (sh.Pointer != cp) continue;
                float deep = Math.Clamp(0.05f + 0.022f * -q.V.y + 0.06f * q.H, 0.05f, 0.21f);
                q.T.position = p + new Vector3(0f, q.H * q.Grow - deep, 0f);
                q.T.SetParent(rb.transform, true);
                q.Is = 3; q.In = b; q.Id = b.Id; q.StuckAt = now;
                icyStuckSL++;
                if (!piece)
                {
                    try { SiteGash(b, z, p, Vector3.down, Unit(Cross(Vector3.down, Math.Abs(b.Chest.transform.forward.y) < 0.8f ? (Vector3)b.Chest.transform.forward : Vector3.right)), 0.035f, deep, "an icicle", now); } catch { }
                    try { b.Injuries.Stab(z, p, Vector3.down, deep, deep, false, 1f, out _, 0.012f, 0.006f); } catch { }
                }
                SplatOn(q.T, p, 0.05f);
                HeadBlood(p, Vector3.up, 0.5f, 22, now);
                GoreSound(GoreMix.Kind.Hit, p, 0.8f, 0.9f);
                HazSound(HazardSound.Skewer, p, 0.5f, 16f, 1.2f);
                NoteBleeding(p);
                rb.AddForce(new Vector3(0f, -1.2f, 0f), ForceMode.VelocityChange);
                SnSay($"an icicle came down into body {q.Id}'s {z.name}, {deep * 100f:0} cm deep");
                return true;
            }
        }
        return false;
    }

    // ======================================================================== all of it
    private string SetupFestive()
    {
        santaHats.Clear(); hatOffered = null; HatsWorn = 0; hatTemplate = null;
        for (int i = 0; i < 60; i++)
        {
            var t = SnAt($"Santa hat {i}");
            if (t == null) break;
            try { hatTemplate ??= CopyOfHat(t); MakeHat(t); }
            catch (Exception e) { return $"NO hats ({e.Message}); {SetupGifts()}; {SetupIcicles(Time.time)}"; }
        }
        return $"Santa hats {santaHats.Count}; {SetupGifts()}; {SetupIcicles(Time.time)}";
    }
    // (a bare one, before it has a body and a collider: what comes out of a present is made of it)
    private Transform CopyOfHat(Transform t)
    {
        var go = new GameObject(Object.Instantiate((Object)t.gameObject, snHold, false).Pointer) { name = "Sanguine hat to copy" };
        go.SetActive(false);
        return go.transform;
    }
    private void DropFestive()
    {
        // (switched off and on in the menu the map is still there: nothing gets a second body)
        foreach (var h in santaHats) try { if (h.T != null && !h.T.WasCollected) { if (h.Rb != null) Object.DestroyImmediate(h.Rb); if (h.Col != null) Object.DestroyImmediate(h.Col); } } catch { }
        santaHats.Clear(); hatOffered = null; HatsWorn = 0; hatTemplate = null;
        gifts.Clear(); giftHold.Clear();
        foreach (var q in icies) try { if (q.T != null && !q.T.WasCollected) { q.T.SetParent(q.Par, false); q.T.localPosition = q.At; q.T.localRotation = q.Q; q.T.localScale = UnityEngine.Vector3.one; if (q.Col != null) q.Col.enabled = true; q.T.gameObject.SetActive(true); } } catch { }
        icies.Clear();
        foreach (var b in snBits) try { if (b.Go != null && !b.Go.WasCollected) Object.Destroy(b.Go); } catch { }
        snBits.Clear();
    }

    private string FestiveStatus()
    {
        int shut = 0; foreach (var g in gifts) if (!g.Open) shut++;
        int hang = 0, stuck = 0; foreach (var q in icies) if (q.Is <= 1) hang++; else if (q.Is == 3) stuck++;
        string s = $"Santa hats {santaHats.Count}, worn {HatsWorn} (picked up {hatTakenSL}, put on {hatPutSL}, came off {hatOffSL}); presents shut {shut} of {gifts.Count} (opened {giftOpenSL}, blew up {giftBoomSL}, in all {giftBoomAll}); icicles hanging {hang} of {icies.Count} (fell {icyFellSL}, into somebody {icyStuckSL}, now in him {stuck}, into you {icyPlayerSL})";
        hatTakenSL = hatPutSL = hatOffSL = giftOpenSL = giftBoomSL = icyFellSL = icyStuckSL = icyPlayerSL = 0;
        return s;
    }
}
