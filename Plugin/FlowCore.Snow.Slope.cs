using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (179) The ski town's mountain (owner: "they could fall down the mountain", picked: a long steep slope he tumbles and slides down, into trees and rocks): how high its snow lies
/// (once, by rays, for the avalanche and the snowball), and whoever lies on it going down it: held to about 14 m/s, rolling over and over, snow thrown up, a furrow behind him, a red
/// one if he was hurt. What he strikes on the way is FlowCore.Landing.cs's.
/// </summary>
internal sealed partial class FlowCore
{
    // ---- the piste and what lies below it, every 1.5 m
    private const float SlX0 = -18f, SlZ0 = 12f, SlStep = 1.5f;
    private const int SlNx = 25, SlNz = 70;
    private float[] slY;
    private int slHoles;
    internal static float PisteX(float z)
    {
        // (as Snow.PisteX in the editor's SnowMountain.cs)
        static float Sm(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }
        return 2.4f * MathF.Sin((z - 36f) * 0.062f) * Sm(36f, 52f, z) * (1f - Sm(98f, 111f, z));
    }
    private static float PisteHalf(float z) => z < 40f ? 8.3f : 8.6f + 4.4f * Math.Clamp((z - 40f) / 60f, 0f, 1f);

    private string SetupSlope()
    {
        slY = new float[SlNx * SlNz]; slHoles = 0;
        for (int j = 0; j < SlNz; j++)
            for (int i = 0; i < SlNx; i++)
            {
                float x = SlX0 + i * SlStep, z = SlZ0 + j * SlStep;
                if (SnowAt(x, z, 62f, out float y)) slY[j * SlNx + i] = y;
                else { slHoles++; slY[j * SlNx + i] = j > 0 ? slY[(j - 1) * SlNx + i] : 0f; }
            }
        slMen.Clear();
        return $"slope {slY[(SlNz - 1) * SlNx + SlNx / 2]:0} m high{(slHoles > 0 ? $" ({slHoles} places with no snow found)" : "")}";
    }
    // the snow itself: not a tree's top, a rock or a lamp on it
    private bool SnowAt(float x, float z, float from, out float y)
    {
        y = 0f; float at = from; int mask = SurfacesMask();
        for (int k = 0; k < 12; k++)
        {
            if (!Physics.Raycast(new Vector3(x, at, z), Vector3.down, out RaycastHit hit, at + 4f, mask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 p = hit.point; var c = hit.collider;
            if (c != null) { string nm = c.name ?? ""; if (nm.StartsWith("Ground") || nm.StartsWith("Slope")) { y = p.y; return true; } }
            at = p.y - 0.01f;
        }
        return false;
    }
    /// <summary>the snow's height there; n: which way it faces</summary>
    private float SlopeAt(float x, float z, out Vector3 n)
    {
        n = Vector3.up;
        if (slY == null) return 0f;
        float u = Math.Clamp((x - SlX0) / SlStep, 0f, SlNx - 1.001f), v = Math.Clamp((z - SlZ0) / SlStep, 0f, SlNz - 1.001f);
        int i = (int)u, j = (int)v; u -= i; v -= j;
        float a = slY[j * SlNx + i], b = slY[j * SlNx + i + 1], c = slY[(j + 1) * SlNx + i], d = slY[(j + 1) * SlNx + i + 1];
        float dx = ((b - a) * (1f - v) + (d - c) * v) / SlStep, dz = ((c - a) * (1f - u) + (d - b) * u) / SlStep;
        n = Unit(new Vector3(-dx, 1f, -dz));
        return (a * (1f - u) + b * u) * (1f - v) + (c * (1f - u) + d * u) * v;
    }

    // somebody the lift, a sled or the snowball has
    private readonly HashSet<IntPtr> snCarried = new();
    private void WhoIsCarried()
    {
        snCarried.Clear();
        foreach (var c in sklChairs) foreach (var r in c.On) if (r.B != null && !r.Off) snCarried.Add(r.B.Pointer);
        foreach (var s in sleds) if (s.B != null) snCarried.Add(s.B.Pointer);
        foreach (var m in ballMen.Values) snCarried.Add(m.B.Pointer);
    }

    // ======================================================================== down it he goes
    private sealed class SlideMan { public float Seen, SpinAt, Since, Fast, SprayAt, BleedAt, HissAt; public Vector3 Lane, From; public bool HasLane, Told, Hurt; }
    private readonly Dictionary<IntPtr, SlideMan> slMen = new();
    private int slNowSL, slTumblesSL, slMenSL; private float slFastSL, slLongSL;

    private void StepSlope(float dt, float now)
    {
        WhoIsCarried();
        if (slY == null) return;
        IntPtr own = OwnBody();
        int sliding = 0;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var pel = b.Pelvis;
            if (pel == null || pel.WasCollected) continue;
            Vector3 c = pel.worldCenterOfMass;
            if (c.z < 31f || c.z > 117f || c.y < 0.3f || c.x < -33f || c.x > 37f) continue;
            if (snCarried.Contains(b.Pointer) || IsHeldNow(b)) continue;
            if (!Physics.Raycast(c + new Vector3(0f, 0.25f, 0f), Vector3.down, out RaycastHit hit, 1.1f, SurfacesMask(), QueryTriggerInteraction.Ignore)) continue;
            Vector3 n = hit.normal, at = hit.point;
            // (standing on it is up to him; lying on it, or on his knees, he goes)
            if (c.y - at.y > 0.55f || n.y > 0.985f || n.y < 0.45f || IsLoose(hit)) continue;
            var down = Unit(n * n.y - Vector3.up);
            float steep = MathF.Sqrt(Math.Max(0f, 1f - n.y * n.y)), most = Math.Min(3f + 20f * steep, 14.5f);
            Vector3 v = pel.linearVelocity;
            float along = Dot(v, down);
            if (!slMen.TryGetValue(b.Pointer, out var m)) { if (slMen.Count > 60) slMen.Clear(); slMen[b.Pointer] = m = new SlideMan { Since = now, From = c, SpinAt = now + 0.7f }; }
            if (now - m.Seen > 2.5f) { m.Since = now; m.From = c; m.Fast = 0f; m.Told = m.HasLane = false; m.Hurt = false; try { m.Hurt = HurtBefore(b, b.Id, now); } catch { } }
            m.Seen = now;
            m.Fast = Math.Max(m.Fast, along);
            sliding++;
            slFastSL = Math.Max(slFastSL, along); slLongSL = Math.Max(slLongSL, (c - m.From).magnitude);
            // (its snow is slippery already: a push off where he sticks, held back where he gets too fast)
            float a = along < 3f ? 3.2f * steep * 1.6f : along > most ? (most - along) * 3.5f : 0f;
            bool spin = along > 4f && now >= m.SpinAt;
            Vector3 roll = default, hop = default;
            if (spin)
            {
                m.SpinAt = now + 0.45f + 1.1f * Rand();
                slTumblesSL++;
                roll = (Rand() < 0.62f ? Cross(n, down) : n * (Rand() < 0.5f ? 1f : -1f)) * (3.5f + 4.5f * Rand()) + RandomDir() * 1.5f;
                hop = n * (0.5f + 0.11f * along * Rand());
            }
            foreach (var (z, rb, _, _) in PartsOwn(b))
            {
                if (a != 0f) Drive(rb, down * a, dt);
                if (spin) { bool trunk = Trunkish(RegionOf(z)); rb.angularVelocity = (Vector3)rb.angularVelocity + roll * (trunk ? 1f : 0.35f); if (trunk) rb.AddForce(hop, ForceMode.VelocityChange); }
            }
            if (along < 0.4f) pel.WakeUp();
            if (along < 1.5f) { m.HasLane = false; continue; }
            // his furrow, a red one if he was hurt; snow off him
            if (!m.HasLane) { m.HasLane = true; m.Lane = at; }
            else if ((at - m.Lane).sqrMagnitude > 0.06f)
            {
                var step = at - m.Lane;
                if (step.sqrMagnitude < 6f)
                {
                    Press(m.Lane + step * 0.5f, MathF.Atan2(step.x, step.z), 0.21f + 0.06f * Rand(), Math.Min(step.magnitude * 0.62f, 0.6f), 0.55f + 0.2f * Rand(), StampLane);
                    if (m.Hurt && now >= m.BleedAt) { m.BleedAt = now + 0.05f; SmearLine(m.Lane + n * 0.015f, at + n * 0.015f, 0.5f + 1.3f * Rand(), 0.035f + 0.02f * Rand()); }
                }
                m.Lane = at;
            }
            if (now >= m.SprayAt && CameraPos(out Vector3 cam) && (cam - at).sqrMagnitude < 3600f)
            {
                m.SprayAt = now + 0.035f;
                int k = along > 8f ? 3 : along > 4f ? 2 : 1;
                for (int i = 0; i < k; i++) FxBit(3, at + RandomDir() * 0.2f, v * 0.45f + n * (0.8f + 0.12f * along) + RandomDir() * 0.7f, 0.5f + 0.6f * Rand(), 0.05f + 0.010f * along * Rand());
                FxBit(2, at + RandomDir() * 0.15f, v * 0.6f + n * (1.2f + 1.2f * Rand()) + RandomDir() * 0.8f, 1.1f, 0.006f + 0.010f * Rand(), at.y);
            }
            if (now >= m.HissAt) { m.HissAt = now + 1.45f; HazSound(HazardSound.SledRun, c, Math.Min(0.30f, 0.025f * along), 26f, 0.62f + 0.02f * along); }
            if (!m.Told && now - m.Since > 1.2f && along > 5f) { m.Told = true; slMenSL++; SnSay($"body {b.Id} goes DOWN THE MOUNTAIN ({along:0.0} m/s at {c.y:0} m up)"); }
        }
        slNowSL = Math.Max(slNowSL, sliding);
        if (slMen.Count > 0) { List<IntPtr> old = null; foreach (var kv in slMen) if (now - kv.Value.Seen > 6f || kv.Value.Seen > now + 1f) { (old ??= new()).Add(kv.Key); if (kv.Value.Told) SnSay($"a slide ended: {(kv.Value.Lane - kv.Value.From).magnitude:0} m, at most {kv.Value.Fast:0.0} m/s"); } if (old != null) foreach (var k in old) slMen.Remove(k); }
    }

    private string SlopeStatus()
    {
        string s = $"down the slope {slMenSL} (at once {slNowSL}, fastest {slFastSL:0.0} m/s, farthest {slLongSL:0} m, tumbles {slTumblesSL})";
        slMenSL = slNowSL = slTumblesSL = 0; slFastSL = slLongSL = 0f;
        return s;
    }

    // who of them a thing coming at him strikes: a blow to his chest, no more often than `every`
    private readonly Dictionary<(IntPtr, string), float> snStruckAt = new();
    private bool SnStrikes(RagdollBody b, string by, Vector3 at, Vector3 way, float v, float every, float now, float most = 460f)
    {
        if (snStruckAt.TryGetValue((b.Pointer, by), out float t) && now - t < every && now >= t) return false;
        if (snStruckAt.Count > 200) snStruckAt.Clear();
        snStruckAt[(b.Pointer, by)] = now;
        try { fallBlows.Add(new BodyBlow { Zone = b.Chest.Pointer, At = at, In = way, J = Math.Min(34f * v * v * 0.12f + 14f * v, most), Wide = 0.10f, Fall = true }); BodyBlowAt = now; } catch { }
        GoreSound(GoreMix.Kind.Crunch, at, 0.7f, 0.85f + 0.2f * Rand());
        return true;
    }
}
