using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (179) The giant snowball (owner's pick): it waits on the summit's edge behind a chock; its lever lets it go. It rolls down the piste by its own weight, jumps off the bumps, grows from
/// 0.6 to over 2 m, steers a little towards whoever is in its way and picks them up: every part of him it rolls over sticks to it and goes round with it, is pressed into the snow each
/// time it comes under (red all round it, a red mark on the snow every turn), till it bursts on the tree in the square and throws out all it carries. A new one lies up there after a while.
/// </summary>
internal sealed partial class FlowCore
{
    private const float BlR0 = 0.64f, BlR1 = 2.25f, BlTreeX = 0f, BlTreeZ = 10f, BlTreeR = 3.1f, BlBack = 26f;
    private sealed class BallMan { public RagdollBody B; public int Id; public float At, CrunchAt; public int Passes; public readonly Dictionary<IntPtr, Stuck> Parts = new(); }
    private sealed class Stuck { public Rigidbody Rb; public HitZone Z; public Collider Sh; public Vector3 L; public bool Under, Flat; public float Deep; }
    private Transform blT, blChock; private Rigidbody blRb; private Collider blCol;
    private Vector3 blP0, blP, blV, blChockP; private Quaternion blQ, blChockQ;
    private float blR, blRun, blAt, blHumAt, blPuffAt, blChockK, blYouAt; private int blState;      // 0 waits, 1 rolls, 2 burst (a new one comes)
    private Vector3 blLane;
    private readonly Dictionary<IntPtr, BallMan> ballMen = new();
    private int blRollsSL, blCaughtSL, blPressSL, blYouSL; private float blFastSL;

    private string SetupBall()
    {
        ballMen.Clear(); blState = 0;
        blT = SnAt("Snowball"); blChock = SnAt("Snowball chock");
        if (blT == null) return "NO snowball";
        SnLoose(blT); SnBloody(blT);
        blCol = SnCol(blT);
        try { blRb = Kinematic(blT); blRb.interpolation = RigidbodyInterpolation.Interpolate; } catch { blRb = null; }
        blP0 = blP = blT.position; blQ = blT.rotation; blR = BlR0;
        if (blChock != null) { blChockP = blChock.position; blChockQ = blChock.rotation; }
        blChockK = 0f;
        return $"giant snowball found{(blCol == null ? " (NO collider)" : "")}";
    }
    private void DropBall()
    {
        foreach (var m in ballMen.Values) BallLetsGo(m, default);
        ballMen.Clear();
        try { if (blT != null && !blT.WasCollected && blState != 0) BallBack(); } catch { }
        blT = blChock = null; blRb = null; blCol = null; blState = 0;
    }

    private string BallButton(float now)
    {
        if (blT == null || blRb == null) return "";
        if (blState == 1) return "It is on its way already";
        if (blState == 2) return "Somebody has to roll a new one first";
        blState = 1; blAt = now; blRun = 0f; blR = BlR0; blV = new Vector3(0f, 0f, -0.5f); blLane = blP; blRollsSL++;
        HazSound(HazardSound.WoodKnock, blP, 0.7f, 26f, 0.7f);
        SnSay("the giant snowball let go");
        return "Look out below!";
    }

    // ======================================================================== each frame
    private void StepBall(float dt, float now)
    {
        if (blT == null || blT.WasCollected || blRb == null) return;
        // its chock slides aside as it goes
        float ck = blState == 0 ? 0f : 1f;
        if (blChock != null && !blChock.WasCollected && blChockK != ck)
        {
            blChockK = Approach(blChockK, ck, dt * 3f);
            blChock.SetPositionAndRotation(blChockP + new Vector3(0.95f, 0f, 0.25f) * blChockK, blChockQ * Quaternion.Euler(0f, 35f * blChockK, 0f));
        }
        if (blState == 2) { if (now - blAt > BlBack && (!CameraPos(out Vector3 eye) || (eye - blP0).sqrMagnitude > 9f)) BallBack(); return; }
        if (blState != 1) return;

        // the way it goes: down the piste, a little towards whoever is before it, straight at the tree in the end
        float aim = blP.z > 44f ? PisteX(blP.z - 4f) : BlTreeX;
        IntPtr own = OwnBody();
        float near = 15f;
        if (blP.z > 26f)
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own || ballMen.ContainsKey(b.Pointer) || b.Pelvis == null) continue;
                Vector3 c = b.Pelvis.worldCenterOfMass;
                float ahead = blP.z - c.z;
                if (ahead < 0.5f || ahead > near || MathF.Abs(c.x - blP.x) > 5.5f || c.y > blP.y + 2f) continue;
                near = ahead; aim = c.x;
            }
        float flat = MathF.Sqrt(blV.x * blV.x + blV.z * blV.z);
        blV.x += (Math.Clamp((aim - blP.x) * 1.1f, -4.5f, 4.5f) * Math.Min(1f, flat / 5f) - blV.x) * Math.Min(1f, dt * 1.6f);
        SlopeAt(blP.x, blP.z, out Vector3 n);
        float steep = Math.Max(0f, -n.z) / Math.Max(n.y, 0.3f);
        steep = steep / MathF.Sqrt(1f + steep * steep);
        float v = -blV.z;
        v += (9.81f * steep * 0.66f - 0.0125f * v * v - 0.35f + (blRun < 3f ? 1.8f : 0f)) * dt;
        v = Math.Clamp(v, 0.3f, 14f);
        blV.z = -v;
        blFastSL = Math.Max(blFastSL, v);
        // it lies on the snow, or flies off a bump of it
        float x = blP.x + blV.x * dt, z = blP.z + blV.z * dt, g0 = SlopeAt(x, z, out _), gy = SnGround(x, z, blP.y + 0.8f, out float g1) && g1 < g0 + 1.2f ? g1 : g0, to = gy + blR / Math.Max(n.y, 0.6f) - 0.05f * blR;
        blV.y -= 9.81f * dt;
        float y = blP.y + blV.y * dt, along0 = -v * steep / MathF.Sqrt(Math.Max(1f - steep * steep, 0.2f));      // (how fast the snow under it falls away)
        if (y <= to)
        {
            float up = (to - blP.y) / Math.Max(dt, 0.002f);
            if (blV.y < along0 - 3.2f) { HazSound(HazardSound.SnowBurst, blP, 0.45f, 60f, 0.8f); for (int i = 0; i < 14; i++) FxBit(3, new Vector3(x, gy + 0.1f, z) + RandomDir() * blR * 0.5f, RandomDir() * 2.4f + Vector3.up * 1.2f, 0.7f + 0.5f * Rand(), 0.12f + 0.12f * Rand()); }
            // (small bumps it rolls flat; only a real step throws it up)
            y = to; blV.y = Math.Clamp(up, along0 - 0.5f, along0 + 1.3f);
        }
        var was = blP;
        blP = new Vector3(x, y, z);
        float go = (blP - was).magnitude;
        blRun += go;
        blR = Math.Min(BlR1, BlR0 + 0.0165f * blRun);
        var dir = Unit(new Vector3(blV.x, 0f, blV.z));
        var turn = Quaternion.AngleAxis(go / blR * 57.29578f, Cross(Vector3.up, dir));
        blQ = turn * blQ;
        blRb.MovePosition(blP); blRb.MoveRotation(blQ);
        if (blR - blT.localScale.x > 0.02f || blR < blT.localScale.x) blT.localScale = new UnityEngine.Vector3(blR, blR, blR);
        // the lane it leaves, the snow it throws up
        if ((blP - blLane).sqrMagnitude > 0.09f) { blLane = blP; if (y <= to + 0.05f) Press(new Vector3(x, gy, z), MathF.Atan2(dir.x, dir.z), blR * 0.62f, 0.30f, 0.8f, StampLane); }
        if (now >= blHumAt) { blHumAt = now + 1.7f; HazSound(HazardSound.Rumble, blP, 0.14f + 0.045f * v, 90f, 1.25f - 0.18f * blR); }
        if (now >= blPuffAt && v > 3f && CameraPos(out Vector3 cam) && (cam - blP).sqrMagnitude < 10000f)
        {
            blPuffAt = now + 0.03f;
            for (int i = 0; i < 3; i++) FxBit(3, new Vector3(x, gy, z) + RandomDir() * blR * 0.6f + Vector3.up * 0.1f, dir * (v * 0.25f) + RandomDir() * 1.1f + Vector3.up * (0.7f + 0.1f * v), 0.7f + 0.6f * Rand(), 0.07f + 0.05f * blR * Rand());
        }
        BallPicksUp(dt, now, gy, dir, v);
        // (the player is knocked aside, not taken along)
        if (now >= blYouAt && player != null && !player.WasCollected)
        {
            Vector3 you = (Vector3)player.transform.position + new Vector3(0f, 0.9f, 0f), o = you - blP;
            if (o.magnitude < blR + 0.45f)
            {
                blYouAt = now + 1.2f; blYouSL++;
                o.y = 0f;
                try { player.knock = dir * (v * 0.75f) + Unit(o + dir * 0.3f) * 3.5f + new Vector3(0f, 2.6f, 0f); } catch { }
                HazSound(HazardSound.SnowBurst, you, 0.6f, 40f, 1.1f);
            }
        }
        // the tree in the square, or it runs dry
        float tx = blP.x - BlTreeX, tz = blP.z - BlTreeZ;
        if (tx * tx + tz * tz < (blR + BlTreeR) * (blR + BlTreeR) || blP.z < 13.2f || (blP.z < 60f && v < 0.9f) || now - blAt > 45f) BallBursts(now, dir, v);
    }

    private void BallPicksUp(float dt, float now, float gy, Vector3 dir, float v)
    {
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null) continue;
            ballMen.TryGetValue(b.Pointer, out var m);
            if (m != null && m.Id != b.Id) { ballMen.Remove(b.Pointer); m = null; }
            float far = blR + 1.6f;
            if (m == null && ((Vector3)ch.worldCenterOfMass - blP).sqrMagnitude > far * far) continue;
            if (m == null && IsHeldNow(b)) continue;
            foreach (var (z, rb, sh, _) in PartsOwn(b))
            {
                if (IsAway(rb.transform)) continue;
                IntPtr k = rb.Pointer;
                if (m != null && m.Parts.ContainsKey(k)) continue;
                Vector3 c = rb.worldCenterOfMass, o = c - blP;
                float d = o.magnitude;
                if (d > blR + 0.17f || d < 0.05f) continue;
                if (m == null)
                {
                    if (ballMen.Count >= 8) break;
                    ballMen[b.Pointer] = m = new BallMan { B = b, Id = b.Id, At = now };
                    blCaughtSL++;
                    SnStrikes(b, "snowball", c, dir, v, 2f, now, 380f);
                    HazSound(HazardSound.SnowBurst, c, 0.35f, 40f, 1.3f);
                    // (nothing of him meets the ball or the snow while he goes round with it: he would be torn from under it)
                    foreach (var (_, q, _, _) in PartsOwn(b)) q.detectCollisions = false;
                    snCarried.Add(b.Pointer);
                    SnSay($"body {b.Id} PICKED UP BY THE GIANT SNOWBALL by his {z.name} ({v:0.0} m/s, {blR:0.0} m to its middle)");
                }
                m.Parts[k] = new Stuck { Rb = rb, Z = z, Sh = sh, L = (Vector3)(Quaternion.Inverse(blQ) * (o * (1f / d))), Deep = 0.02f - 0.10f * Rand() };
            }
        }
        List<IntPtr> gone = null;
        var spin = Cross(Vector3.up, dir) * (v / blR);
        foreach (var kv in ballMen)
        {
            var m = kv.Value;
            if (m.B == null || m.B.WasCollected || m.B.Id != m.Id) { (gone ??= new()).Add(kv.Key); continue; }
            if (IsHeldNow(m.B)) { BallLetsGo(m, blV); (gone ??= new()).Add(kv.Key); continue; }
            foreach (var q in m.Parts.Values)
            {
                if (q.Rb == null || q.Rb.WasCollected || IsAway(q.Rb.transform)) continue;
                var up = (Vector3)(blQ * q.L);
                var at = blP + up * (blR + q.Deep);
                // (under it: between it and the snow, not in the ground)
                if (at.y < gy + 0.03f) at.y = gy + 0.03f;
                var want = (at - (Vector3)q.Rb.worldCenterOfMass) * 16f + new Vector3(blV.x, blV.y, blV.z) + Cross(spin, up * blR);
                float w = want.magnitude; if (w > 34f) want *= 34f / w;
                q.Rb.linearVelocity = want;
                q.Rb.angularVelocity = (Vector3)q.Rb.angularVelocity * 0.6f + spin * 0.4f;
                q.Rb.WakeUp();
                bool under = up.y < -0.80f;
                if (under && !q.Under) BallPresses(m, q, at, gy, now, v);
                q.Under = under;
            }
        }
        if (gone != null) foreach (var k in gone) ballMen.Remove(k);
    }

    // a part of him goes under it once more
    private void BallPresses(BallMan m, Stuck q, Vector3 at, float gy, float now, float v)
    {
        m.Passes++; blPressSL++;
        var r = RegionOf(q.Z);
        bool trunk = Trunkish(r);
        var on = new Vector3(at.x, gy + 0.02f, at.z);
        float hard = Math.Clamp(blR / BlR1, 0.3f, 1f);
        SplatOn(blT, at, 0.13f + 0.14f * hard * Rand(), 0.44f);      // (in the ball's own size: its radius is 1)
        Route(on, (trunk ? 14f : 6f) * hard * (0.4f + 0.8f * Rand()), 0f, trunk ? 0.11f : 0.07f);
        NoteBleeding(at);
        if (now < m.CrunchAt) return;
        m.CrunchAt = now + 0.09f;
        HeadBlood(on + Vector3.up * 0.05f, Unit(RandomDir() + Vector3.up * 0.4f), 0.8f, trunk ? 14 : 7, now);
        GoreSound(Rand() < 0.6f ? GoreMix.Kind.Crunch : GoreMix.Kind.Squish, at, 0.55f + 0.3f * hard, 0.8f + 0.3f * Rand());
        try
        {
            if (r == BodyRegion.Head) { if (Rand() < 0.55f * hard) CaveIn(m.B, m.Id, q.Z, at + RandomDir() * 0.09f, RandomDir(), 0.03f + 0.03f * hard, 0.06f, "the giant snowball"); return; }
            // (once a part, and not every one: he should still be somebody when it lets go of him)
            if (!q.Flat && hard > 0.45f && Rand() < (trunk ? 0.16f : 0.30f) * hard) { q.Flat = true; SquashPart(m.B, q.Z, q.Rb, q.Sh, "the giant snowball", now); return; }
            var inj = m.B.Injuries;
            if (inj != null && PressK > 0f) { OwnCrush = true; NoteMachineCrush(inj.Pointer, q.Z.Pointer, false, Math.Min(0.75f, 0.22f + 0.10f * m.Passes * hard), at, Vector3.up, false, 3f, 30000f * hard); }
        }
        catch { }
        finally { OwnCrush = false; }
    }

    private void BallLetsGo(BallMan m, Vector3 v)
    {
        if (m.B == null || m.B.WasCollected) return;
        try
        {
            foreach (var (z, rb, _, _) in PartsOwn(m.B))
            {
                if (IsAway(rb.transform)) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (SnGround(c.x, c.z, c.y + 1.2f, out float g) && c.y < g + 0.14f) rb.position = (Vector3)rb.position + new Vector3(0f, g + 0.14f - c.y, 0f);
                rb.detectCollisions = true;
                rb.linearVelocity = v;
            }
        }
        catch { }
    }

    private void BallBursts(float now, Vector3 dir, float v)
    {
        blState = 2; blAt = now;
        HazSound(HazardSound.SnowBurst, blP, 1f, 110f, 0.75f);
        HazSound(HazardSound.Blocks, blP, 0.35f, 60f, 0.7f);
        float k = blR / BlR1;
        for (int i = 0; i < (int)(30 * k) + 6; i++)
        {
            var d = Unit(RandomDir() + dir * 0.5f + Vector3.up * 0.25f);
            var rb = ThrowPiece($"Avalanche lump {rng.Next(4)}", blP + d * (blR * (0.3f + 0.6f * Rand())), d * (2f + 3.5f * Rand()) + dir * (v * 0.45f) + Vector3.up * (0.8f + 1.8f * Rand()), 6f);
            if (rb != null) { float q = 0.22f + 0.60f * Rand() * Rand(); rb.transform.localScale = new UnityEngine.Vector3(q, q, q); }
        }
        for (int i = 0; i < 70; i++) FxBit(3, blP + RandomDir() * (blR * 0.8f), RandomDir() * (2.5f + 3f * Rand()) + dir * (v * 0.3f) + Vector3.up, 0.9f + 1.3f * Rand(), 0.18f + 0.30f * k * Rand());
        for (int i = 0; i < 40; i++) FxBit(2, blP + RandomDir() * blR, RandomDir() * 4f + dir * (v * 0.5f) + Vector3.up * 2.5f, 1.8f, 0.008f + 0.014f * Rand(), blP.y - blR);
        int men = ballMen.Count;
        foreach (var m in ballMen.Values)
        {
            if (m.B == null || m.B.WasCollected) continue;
            var o = Unit((Vector3)m.B.Pelvis.worldCenterOfMass - blP + Vector3.up * 0.4f);
            BallLetsGo(m, dir * (v * 0.85f) + o * (2.5f + 2f * Rand()) + Vector3.up * (1.2f + 1.5f * Rand()));
            HeadBlood(m.B.Pelvis.worldCenterOfMass, o, 0.9f, 40, now);
        }
        SnSay($"the giant snowball BURST at {blP.x:0.0} {blP.z:0.0} ({v:0.0} m/s, {blR * 2f:0.0} m across, {men} CARL(s) in it, {blRun:0} m rolled)");
        ballMen.Clear();
        blT.gameObject.SetActive(false);
    }

    private void BallBack()
    {
        blState = 0; blR = BlR0; blP = blP0; blV = default; blQ = Quaternion.identity;
        blT.localScale = new UnityEngine.Vector3(BlR0, BlR0, BlR0);
        blT.SetPositionAndRotation(blP0, blQ);
        blT.gameObject.SetActive(true);
        if (blockBlood.TryGetValue(blT.Pointer, out var bl)) { bl.S.Clear(); bl.Dirty = true; }
    }

    private string BallStatus()
    {
        if (blT == null) return "giant snowball MISSING";
        string s = $"snowball {(blState == 1 ? $"rolling ({blR * 2f:0.0} m across, {ballMen.Count} stuck to it)" : blState == 2 ? "burst" : "waiting")} (let go {blRollsSL}, picked up {blCaughtSL}, pressed under it {blPressSL}, fastest {blFastSL:0.0} m/s, you {blYouSL})";
        blRollsSL = blCaughtSL = blPressSL = blYouSL = 0; blFastSL = 0f;
        return s;
    }
}
