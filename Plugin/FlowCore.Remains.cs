using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (174) What a machine leaves of him (owner: "its gore could be fixed/changed, it currently just completely erases him"; the fan: "it just kind of erases him after a
/// point"). The steel works' crusher lets what it has crushed through (FlowCore.Factory.cs, MillThrough): flattened and burst it drops into the bin; its shredder draws
/// a part all the way down before it is gone, chewing it as it goes, and throws some limbs back out (SpitOut); the fan cuts and tears him open at every blade and what it
/// shreds comes out as pieces one can see. Remains = lumps of meat as big as a fist, bone, now and then an organ.
/// </summary>
internal sealed partial class FlowCore
{
    private int remLumpsSL, remSpatSL, remThroughSL, remTornSL, remOrgansSL;
    private readonly Dictionary<IntPtr, float> spatTill = new();
    private readonly Dictionary<int, int> spatOf = new(), remOrgansOf = new();
    private readonly Dictionary<IntPtr, float> chewAt = new(), throughSince = new();
    private readonly List<(Rigidbody Rb, RagdollBody B)> crushedOut = new();

    private void Remains(Vector3 at, Vector3 way, float speed, float spread, float kg, bool head, bool trunk, IntPtr body, int id, float now)
    {
        if (Settings.Gore(Settings.FleshChunks) <= 0f) return;
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), many = Math.Clamp(Settings.Gore(Settings.FleshChunks), 0.3f, 2f);
        int n = (int)Math.Clamp((1.5f + kg * 0.8f) * many, 1f, trunk ? 9f : 6f);
        for (int i = 0; i < n; i++)
        {
            byte kind = head && i % 3 == 0 ? (byte)1 : i % 4 == 3 ? (byte)2 : (byte)0;
            float size = (kind == 2 ? 0.030f : 0.020f) + 0.026f * Rand() * Rand() + (trunk ? 0.006f : 0f);
            var v = (way * (speed * (0.45f + 0.8f * Rand())) + RandomDir() * (spread * (0.4f + 0.8f * Rand()))) * far;
            var bit = Throw(at + RandomDir() * 0.07f, v, size, kind, body, id, now, 0.05f);
            if (bit == null) continue;
            bit.Quiet = i > 1;
            remLumpsSL++;
        }
    }
    // his insides, a few a body, as a machine opens his trunk
    private void RemainsInside(RagdollBody b, int id, HitZone z, Vector3 at, Vector3 way, float now, string why)
    {
        if (!Trunkish(RegionOf(z))) return;
        remOrgansOf.TryGetValue(id, out int n);
        if (n >= 3) return;
        try
        {
            if (SqueezeOrgans(b, id, z, at, way, 0.7f, now, why) != null) { remOrgansOf[id] = n + 1; remOrgansSL++; }
        }
        catch (Exception e) { HpSay($"insides out of {why}: {e.Message}"); }
        if (remOrgansOf.Count > 80) remOrgansOf.Clear();
    }
    // torn open where a machine has him (a hole of ours; total: a shotgun's blast ~6)
    private bool MachineTear(RagdollBody b, int id, HitZone z, Vector3 at, Vector3 into, float total, string why, float now, int kind = 1)
    {
        try
        {
            if (z == null || z.WasCollected || OpenK <= 0f || !OthersPlace(b, z, at, into, out Vector3 rest)) return false;
            var o = OthersWound(b, z, rest, false, why, 0.07f);
            o.Bullet = false;
            if (o.Kind < 0) { o.Kind = kind; o.Hard = 1f; o.Why = why; }
            OthersOpen(o, rest, total, 40f, now);
            BodyBlowNow(now);
            remTornSL++;
            return true;
        }
        catch { return false; }
    }

    // a limb it has torn off, thrown back out of the shredder. false: it goes through
    private bool SpitOut(Mill m, RagdollBody b, Rigidbody rb, HitZone z, int id, float now)
    {
        var r = RegionOf(z);
        if (m.Rollers || Trunkish(r) || r == BodyRegion.Head || rb == null || !rb.detectCollisions) return false;
        spatOf.TryGetValue(id, out int n);
        float kg = 1f; try { kg = rb.mass; } catch { }
        if (n >= 5 || kg > 9f || Rand() > 0.5f) return false;
        if (z.Body != null && z.Body.Pointer == rb.Pointer && HangsOn(b, rb, out _) != null) return false;      // (something of him still hangs on it)
        spatOf[id] = n + 1;
        if (spatOf.Count > 80) spatOf.Clear();
        spatTill[rb.Pointer] = now + 40f;
        if (spatTill.Count > 200) spatTill.Clear();
        Vector3 c = rb.worldCenterOfMass;
        var outw = new Vector3((Rand() - 0.5f) * 1.6f, 0f, Rand() < 0.5f ? -1f : 1f);
        rb.linearVelocity = new Vector3(0f, 4.2f + 1.2f * Rand() + Math.Clamp((m.Nip.y - c.y) * 2.5f, 0f, 1.5f), 0f) + outw * (1.5f + 0.9f * Rand());
        rb.angularVelocity = RandomDir() * (6f + 10f * Rand());
        MachineTear(b, id, z, c + RandomDir() * 0.03f, Unit(RandomDir() + new Vector3(0f, -0.4f, 0f)), 3.2f, m.Why, now);
        remSpatSL++;
        return true;
    }

    // crushed and through the rollers: it falls into the bin as it is now, flat and burst; the oldest go once there are too many
    private float MillThrough(Mill m, RagdollBody b, Rigidbody rb, HitZone z, int id, float now)
    {
        if (rb == null || m.Eaten.Contains(rb.Pointer)) return 0f;
        float kg = 1f; try { kg = Math.Clamp(rb.mass, 0.2f, 20f); } catch { }
        m.Eaten.Add(rb.Pointer);
        if (m.Eaten.Count > 2000) m.Eaten.Clear();
        bool main = z.Body != null && z.Body.Pointer == rb.Pointer;
        // (177: it counts as pressed flat now, so that our wounds on it lie in the dent)
        if (main) FlattenUnder(b, z, rb, 1f, true, new Vector3(0f, 0f, 1f));
        try { rb.linearVelocity = new Vector3(0f, -1.6f, 0f) + RandomDir() * 0.2f; rb.WakeUp(); } catch { }
        KillIfVital(b, z, rb);
        crushedOut.Add((rb, b));
        for (int i = 0; crushedOut.Count > 26 && i < crushedOut.Count;)
        {
            var (old, of) = crushedOut[i];
            crushedOut.RemoveAt(i);
            if (old == null || old.WasCollected || of == null || of.WasCollected || !old.detectCollisions) continue;
            PutPieceAway(old, m.Mark, new Vector3(0f, -0.6f, 0f), of);
            break;
        }
        m.EatenSL++; m.EatenAll++;
        remThroughSL++;
        return kg * 0.35f;
    }

    // a part being drawn down through the shredder: chewed as long as it takes
    private void Chew(Mill m, RagdollBody b, int id, HitZone z, Rigidbody rb, Vector3 e, float now)
    {
        if (chewAt.TryGetValue(rb.Pointer, out float at) && now < at && at - now < 2f) return;
        chewAt[rb.Pointer] = now + 0.13f + 0.08f * Rand();
        if (chewAt.Count > 200) chewAt.Clear();
        var p = new Vector3(Math.Clamp(((Vector3)rb.worldCenterOfMass).x, m.Nip.x - m.Half + 0.1f, m.Nip.x + m.Half - 0.1f) + (Rand() - 0.5f) * 0.2f, m.Nip.y + 0.06f, m.Nip.z + (Rand() - 0.5f) * 0.15f);
        HeadBlood(p, Unit(Vector3.up + RandomDir() * 0.6f), 0.65f, 9 + rng.Next(8), now);
        Remains(p, Vector3.up, 2.6f, 0.9f, 0.4f, RegionOf(z) == BodyRegion.Head, false, b.Pointer, id, now);
        if (Rand() < 0.4f) HazSound(HazardSound.GrindBite, p, 0.35f, 18f, 0.9f + 0.2f * Rand());
        if (Rand() < 0.3f) CatchOnCutters(m, p, now);
    }

    private string RemainsStatus()
    {
        string s = $"what machines leave of him: lumps {remLumpsSL}, limbs thrown back out {remSpatSL}, crushed through into the bin {remThroughSL}, torn open {remTornSL}, insides {remOrgansSL}";
        remLumpsSL = remSpatSL = remThroughSL = remTornSL = remOrgansSL = 0;
        return s;
    }
}