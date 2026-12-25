using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (179) The avalanche (owner's pick): set off by the siren on the summit, or by any explosion high on the mountain. The siren wails, the snow breaks loose under the summit's edge and comes
/// down the piste: a front of powder with lumps of snow rolling in it, ~25 m of it, up to 17 m/s. Whoever is in it is struck, taken along, turned over and over, and left in the
/// run-out behind the town hall, some of them under the heaps it leaves. Who lies buried alive has a quarter of a minute. After a minute the heaps are gone.
/// </summary>
internal sealed partial class FlowCore
{
    private const float AvTop = 111f, AvStop = 23.5f, AvLong = 25f, AvHigh = 2.3f, AvBuried = 16f, AvStays = 55f;
    private sealed class AvMan { public RagdollBody B; public int Id; public float At, Seen, TurnAt, Under; public bool Buried, Dead; public Vector3 From; }
    private sealed class AvLump { public GameObject Go; public Transform T; public Rigidbody Rb; public float Back, X, Turn; }
    private sealed class AvHeap { public GameObject Go; public Vector3 P; public float K, Scale; public readonly List<Collider> Cols = new(); }
    private int avState;                                         // 0 quiet, 1 the siren wails, 2 it comes down, 3 it lies there
    private float avAt, avF, avV, avHumAt, avPuff, avNextAt, avWailAt; private string avWhy = "";
    private Transform avHorn;
    private readonly Dictionary<IntPtr, AvMan> avMen = new();
    private readonly List<AvLump> avLumps = new(); private readonly List<AvHeap> avHeaps = new();
    private int avRunsSL, avSweptSL, avBuriedSL, avChokedSL, avYouSL; private float avFastSL;

    private string SetupAvalanche()
    {
        DropAvalanche();
        avHorn = SnAt("Siren");
        int lumps = 0; while (snParts.ContainsKey($"Avalanche lump {lumps}")) lumps++;
        int heaps = 0; while (snParts.ContainsKey($"Avalanche heap {heaps}")) heaps++;
        return $"avalanche ready ({lumps} kinds of lumps, {heaps} heaps{(avHorn == null ? ", NO siren" : "")})";
    }
    private void DropAvalanche()
    {
        foreach (var l in avLumps) try { if (l.Go != null && !l.Go.WasCollected) Object.Destroy(l.Go); } catch { }
        foreach (var h in avHeaps) DropHeap(h);
        avLumps.Clear(); avHeaps.Clear(); avMen.Clear(); avState = 0; avNextAt = 0f; avHorn = null;
    }
    private void DropHeap(AvHeap h)
    {
        foreach (var c in h.Cols) { siteLoose.Remove(c.Pointer); snLoose.Remove(c.Pointer); }
        try { if (h.Go != null && !h.Go.WasCollected) Object.Destroy(h.Go); } catch { }
    }

    private string AvalancheButton(float now) => avState is 1 or 2 ? "It is coming down already!" : StartAvalanche("the siren", true, now) ? "Somebody will have heard that ..." : "The mountain has nothing left to give just now";
    private bool StartAvalanche(string why, bool siren, float now)
    {
        if (avState is 1 or 2 || slY == null || now < avNextAt) return false;
        foreach (var h in avHeaps) DropHeap(h);
        avHeaps.Clear(); avMen.Clear();
        avState = 1; avAt = now + (siren ? 3.4f : 0.7f); avWhy = why; avRunsSL++; avWailAt = 0f;
        if (siren) { avWailAt = now; }
        else HazSound(HazardSound.Creak, new Vector3(0f, 42f, 108f), 1f, 160f, 0.45f);
        SnSay($"the AVALANCHE set off by {why}");
        return true;
    }

    // ======================================================================== each frame
    private void StepAvalanche(float dt, float now)
    {
        if (slY == null) return;
        foreach (var at in snBlasts) if (at.y > 20f && at.z > 78f) { StartAvalanche("an explosion", false, now); break; }
        // the siren wails on while it comes
        if (avWailAt > 0f && now >= avWailAt)
        {
            HazSound(HazardSound.Siren, avHorn != null && !avHorn.WasCollected ? (Vector3)avHorn.position : new Vector3(-8.9f, 47f, 115.2f), 0.9f, 170f, 1f);
            avWailAt = avState is 1 or 2 ? now + 3.6f : 0f;
        }
        if (avState == 0) return;
        if (avState == 1)
        {
            if (now < avAt) return;
            avState = 2; avF = AvTop; avV = 2.5f; avPuff = 0f; avHumAt = 0f;
            HazSound(HazardSound.SnowBurst, new Vector3(0f, 42f, 109f), 1f, 180f, 0.55f);
            HazSound(HazardSound.Shatter, new Vector3(0f, 42f, 109f), 0.5f, 120f, 0.4f);
            return;
        }
        if (avState == 3) { StepHeaps(dt, now); return; }

        SlopeAt(PisteX(avF), avF, out Vector3 fn);
        float to = avF > 44f ? 17f : 17f * MathF.Sqrt(Math.Clamp((avF - AvStop) / (44f - AvStop), 0f, 1f)) + 0.8f;
        avV += Math.Clamp(to - avV, -9f * dt, 5.2f * dt);
        avF -= avV * dt * Math.Max(0.6f, fn.y);
        avFastSL = Math.Max(avFastSL, avV);
        LumpsOf(dt, now);
        Powder(dt, now);
        if (now >= avHumAt)
        {
            avHumAt = now + 0.95f;
            var from = new Vector3(PisteX(avF), 0f, avF + 4f);
            if (CameraPos(out Vector3 cam)) { from.z = Math.Clamp(cam.z, avF, avF + AvLong); from.x = PisteX(from.z) + Math.Clamp(cam.x - PisteX(from.z), -8f, 8f); }
            from.y = SlopeAt(from.x, from.z, out _) + 1f;
            HazSound(HazardSound.Rumble, from, Math.Min(1f, 0.35f + 0.045f * avV), 170f, 0.72f + 0.2f * Rand());
        }
        Sweep(dt, now);
        SweepYou(dt, now);
        if (avF <= AvStop + 0.4f || avV < 0.9f && avF < 40f) AvalancheEnds(now);
    }

    // how deep in it a place is: 0 out of it, 1 in the thick of it; q: how far behind the front
    private float InIt(Vector3 p, out float q, out float g, out Vector3 n)
    {
        q = p.z - avF; g = 0f; n = Vector3.up;
        if (q < -1.2f || q > AvLong || MathF.Abs(p.x) > 17.5f) return 0f;
        float side = MathF.Abs(p.x - PisteX(p.z)) - (p.z < 36f ? 7.8f : PisteHalf(p.z) + 1.5f);
        if (side > 1.5f) return 0f;
        g = SlopeAt(p.x, p.z, out n);
        float h = p.y - g;
        if (h > AvHigh || h < -1.5f) return 0f;
        return Math.Clamp((q + 1.2f) / 1.5f, 0f, 1f) * Math.Clamp((AvLong - q) / 6f, 0f, 1f) * Math.Clamp((1.5f - side) / 1.5f, 0f, 1f) * Math.Clamp((AvHigh - h) / 0.5f, 0f, 1f);
    }

    private void Sweep(float dt, float now)
    {
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || snCarried.Contains(b.Pointer) && !avMen.ContainsKey(b.Pointer)) continue;
            Vector3 c = ch.worldCenterOfMass;
            if (c.z < avF - 3f || c.z > avF + AvLong + 1f || c.y < -2f) continue;
            bool did = false;
            avMen.TryGetValue(b.Pointer, out var m);
            if (IsHeldNow(b)) continue;
            foreach (var (z, rb, _, _) in PartsOwn(b))
            {
                Vector3 p = rb.worldCenterOfMass;
                float k = InIt(p, out float q, out float g, out Vector3 n);
                if (k <= 0.02f) continue;
                did = true;
                var down = Unit(n * n.y - Vector3.up);
                if (n.y > 0.995f) down = new Vector3(0f, 0f, -1f);
                Vector3 v = rb.linearVelocity;
                float s = avV * (1.02f - 0.42f * q / AvLong);
                // in it he swims: carried on, up and down, never quite on the ground
                float churn = now * 5.3f + p.x * 1.7f + p.z * 0.9f;
                var want = down * s + new Vector3(MathF.Sin(churn) * 1.8f + (PisteX(p.z) - p.x) * 0.12f, MathF.Sin(churn * 1.31f + 1f) * 1.7f, MathF.Cos(churn * 0.83f) * 1.3f);
                float deep = p.y - g;
                want.y += deep < 0.30f ? 1.6f : deep > 1.3f ? -2.2f : 0f;
                Drive(rb, (want - v) * (5.5f * k) + new Vector3(0f, 9.81f * 0.75f * k, 0f), dt);
                rb.WakeUp();
            }
            if (!did) continue;
            if (m == null || m.Id != b.Id)
            {
                avMen[b.Pointer] = m = new AvMan { B = b, Id = b.Id, At = now, From = c };
                avSweptSL++;
                SnStrikes(b, "avalanche", c, Unit(new Vector3(0f, -0.3f, -1f)), Math.Max(avV, 6f), 3f, now, 330f);
                HazSound(HazardSound.SnowBurst, c, 0.6f, 60f, 1.05f);
                HeadBlood(c, Unit(new Vector3(0f, 0.5f, -1f)), 0.8f, 14, now);
                SnSay($"body {m.Id} SWEPT AWAY BY THE AVALANCHE ({avV:0.0} m/s, {c.y:0} m up)");
            }
            m.Seen = now;
            if (now < m.TurnAt) continue;
            m.TurnAt = now + 0.35f + 0.5f * Rand();
            var turn = RandomDir() * (4f + 0.35f * avV);
            foreach (var (z, rb, _, _) in PartsOwn(b)) rb.angularVelocity = (Vector3)rb.angularVelocity + turn * (Trunkish(RegionOf(z)) ? 1f : 0.5f);
            // struck by what comes along with it; now and then one of his limbs is wrenched off
            if (avV > 8f && Rand() < 0.35f) SnStrikes(b, "avalanche", c + RandomDir() * 0.2f, RandomDir(), avV * 0.8f, 0.8f, now, 200f);
            if (avV > 10f && LimbsK > 0f && !limbsBroken && Rand() < 0.05f * LimbsK) Wrenched(b, m.Id, now);
        }
    }

    private void Wrenched(RagdollBody b, int id, float now)
    {
        try
        {
            HitZone z = null; int seen = 0;
            foreach (var (q, rb, _, piece) in PartsOwn(b))
            {
                if (piece || IsAway(rb.transform) || RegionOf(q) is not (BodyRegion.UpperArm or BodyRegion.Forearm or BodyRegion.Thigh or BodyRegion.Shin)) continue;
                if (tornStates.TryGetValue((id, q.Index), out var st) && st != null && st.Done > 0) continue;
                if (rng.Next(++seen) == 0) z = q;
            }
            var t = HumanoidTissue.Of(b);
            if (z == null || t == null) return;
            Vector3 rest = t.RestPoint(z, z.Body.worldCenterOfMass);
            if (!IsFiniteV(rest)) return;
            if (!tornStates.TryGetValue((id, z.Index), out var ts) || ts == null) tornStates[(id, z.Index)] = ts = new TornState();
            ts.Done = 2;
            limbJobs.Add(new LimbJob { B = b, Zone = z, Id = id, RestY = rest.y, Way = RandomDir(), Hard = 1f, Hang = Rand() < 0.5f, Burst = false, Why = "the avalanche", Quick = true, Since = now, NotBefore = now, Fling = 1.5f });
            SnSay($"body {id}'s {z.name} wrenched off in the avalanche");
        }
        catch { }
    }

    private void SweepYou(float dt, float now)
    {
        if (player == null || player.WasCollected) return;
        Vector3 f = player.transform.position;
        float k = InIt(f + new Vector3(0f, 0.6f, 0f), out float q, out _, out Vector3 n);
        if (k < 0.1f) return;
        avYouSL++;
        try
        {
            var cc = player.Controller;
            if (cc == null || !cc.enabled) return;
            var down = Unit(n * n.y - Vector3.up);
            if (n.y > 0.995f) down = new Vector3(0f, 0f, -1f);
            cc.Move((down * (avV * (1f - 0.4f * q / AvLong) * 0.85f * k) + new Vector3(MathF.Sin(now * 4f) * 0.8f, 0f, 0f)) * dt);
        }
        catch { }
    }

    // ---- what one sees of it
    private void LumpsOf(float dt, float now)
    {
        // (thrown in as the front goes: rolling bodies of their own, driven along with it)
        const int all = 46;
        while (avLumps.Count < all && avLumps.Count < (AvTop - avF) * 4.2f + 8f)
        {
            float back = 0.5f + (AvLong - 6f) * Rand() * Rand(), z = Math.Min(avF + back, AvTop + 0.5f), x = PisteX(z) + (Rand() * 2f - 1f) * PisteHalf(z) * 0.95f;
            float y = SlopeAt(x, z, out _), size = 0.35f + 0.85f * Rand() * Rand();
            var go = SnowPart($"Avalanche lump {rng.Next(4)}", new Vector3(x, y + 0.4f, z), Quaternion.Euler(360f * Rand(), 360f * Rand(), 0f));
            if (go == null) break;
            go.transform.localScale = new UnityEngine.Vector3(size, size, size);
            var l = new AvLump { Go = go, T = go.transform, Back = back, X = x - PisteX(z), Turn = 2f + 4f * Rand() };
            try { l.Rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 5f + 18f * size }; l.Rb.linearVelocity = new Vector3(0f, 0f, -avV); } catch { }
            avLumps.Add(l);
        }
        foreach (var l in avLumps)
        {
            if (l.Rb == null || l.Rb.WasCollected) continue;
            Vector3 p = l.Rb.position, v = l.Rb.linearVelocity;
            float to = avF + l.Back;
            if (p.z < 21f || p.y < -3f) continue;
            SlopeAt(p.x, p.z, out Vector3 n);
            var down = Unit(n * n.y - Vector3.up);
            if (n.y > 0.995f) down = new Vector3(0f, 0f, -1f);
            float s = Math.Clamp(avV * 0.95f + (p.z - to) * 1.4f, 0f, 21f);
            var want = down * s + new Vector3((PisteX(p.z) + l.X * (p.z < 40f ? 0.62f : 1f) - p.x) * 0.8f, 0f, 0f);
            Drive(l.Rb, new Vector3((want.x - v.x) * 3f, 0f, (want.z - v.z) * 3f), dt);
            l.Rb.angularVelocity = Cross(Vector3.up, down) * (s / 0.5f * 0.6f);
        }
    }

    private void Powder(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) return;
        // (a wall of it at the front, thinner behind; no more than the eye can use)
        avPuff += dt * (90f + 13f * avV);
        while (avPuff >= 1f)
        {
            avPuff -= 1f;
            bool front = Rand() < 0.62f;
            float z = front ? avF + 2.2f * Rand() - 0.6f : avF + AvLong * Rand() * 0.85f, half = z < 36f ? 7.4f : PisteHalf(z), x = PisteX(z) + (Rand() * 2f - 1f) * half;
            float y = SlopeAt(x, z, out Vector3 n);
            var down = Unit(n * n.y - Vector3.up);
            if (n.y > 0.995f) down = new Vector3(0f, 0f, -1f);
            float big = front ? 0.30f + 0.38f * Rand() : 0.22f + 0.22f * Rand();
            FxBit(3, new Vector3(x, y + 0.2f + (front ? 1.9f : 0.9f) * Rand(), z), down * (avV * (front ? 1.05f : 0.6f)) + RandomDir() * 1.4f + Vector3.up * (front ? 0.9f : 0.5f), 1.0f + 1.3f * Rand(), big);
        }
        if ((cam - new Vector3(PisteX(avF), cam.y, avF)).sqrMagnitude > 3600f) return;
        for (int i = 0; i < 3; i++) { float x = PisteX(avF) + (Rand() * 2f - 1f) * 9f; FxBit(2, new Vector3(x, SlopeAt(x, avF, out _) + 0.8f * Rand(), avF - 0.3f), new Vector3((Rand() - 0.5f) * 3f, 2f + 3f * Rand(), -avV * 0.9f), 1.4f, 0.010f + 0.022f * Rand(), 0f); }
    }

    // it comes to rest: heaps over the run-out, one over some of those it brought
    private void AvalancheEnds(float now)
    {
        avState = 3; avAt = now; avNextAt = now + 12f;
        HazSound(HazardSound.SnowBurst, new Vector3(0f, 1f, avF + 5f), 0.8f, 120f, 0.6f);
        void Heap(float x, float z, float size)
        {
            var go = SnowPart($"Avalanche heap {avHeaps.Count % 3}", new Vector3(x, SlopeAt(x, z, out _) - size, z), Quaternion.Euler(0f, 360f * Rand(), 0f));
            if (go == null) return;
            go.transform.localScale = new UnityEngine.Vector3(size, size * (0.8f + 0.3f * Rand()), size);
            avHeaps.Add(new AvHeap { Go = go, P = new Vector3(x, SlopeAt(x, z, out _), z), Scale = size });
        }
        for (int i = 0; i < 7; i++) Heap((i - 3) * 2.3f + (Rand() - 0.5f) * 1.2f, avF + 1.5f + 7f * Rand(), 0.9f + 0.7f * Rand());
        int men = 0;
        foreach (var m in avMen.Values)
        {
            if (m.B == null || m.B.WasCollected || m.B.Id != m.Id || men >= 5 || m.B.Chest?.Body == null) continue;
            Vector3 c = m.B.Chest.Body.worldCenterOfMass;
            if (c.z > avF + 22f || c.y > SlopeAt(c.x, c.z, out _) + 1.6f || Rand() > 0.72f) continue;
            men++; avBuriedSL++; m.Buried = true;
            Heap(c.x, c.z, 0.62f + 0.22f * Rand());
            SnSay($"body {m.Id} BURIED by the avalanche ({(c - m.From).magnitude:0} m carried)");
        }
        // their colliders (listed among all: there is no asking a thing for its own here), let through by everybody lying there now
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshCollider>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var c = new Collider(all[i].Pointer); IntPtr g = c.gameObject.Pointer;
                foreach (var h in avHeaps) if (h.Go.Pointer == g) h.Cols.Add(c);
            }
            foreach (var h in avHeaps)
                foreach (var c in h.Cols)
                {
                    siteLoose.Add(c.Pointer); snLoose[c.Pointer] = h.Go.transform;
                    foreach (var m in avMen.Values) { if (m.B == null || m.B.WasCollected) continue; foreach (var (_, _, sh, _) in PartsOwn(m.B)) try { Physics.IgnoreCollision(sh, c, true); } catch { } }
                    foreach (var l in avLumps) if (l.Rb != null && !l.Rb.WasCollected) l.Rb.WakeUp();
                }
        }
        catch (Exception e) { SnSay($"the avalanche's heaps: {e.Message}"); }
        SnSay($"the avalanche came to rest at z {avF:0}: took {avMen.Count} CARL(s) along, {men} of them buried; {avHeaps.Count} heaps ({avWhy})");
    }

    private void StepHeaps(float dt, float now)
    {
        float t = now - avAt;
        bool away = t > AvStays;
        foreach (var h in avHeaps)
        {
            if (h.Go == null || h.Go.WasCollected) continue;
            float to = away ? 0f : 1f;
            if (h.K == to) continue;
            h.K = Approach(h.K, to, dt * (away ? 0.22f : 1.5f));
            float e = h.K * h.K * (3f - 2f * h.K);
            h.Go.transform.position = h.P - new Vector3(0f, (1f - e) * 1.1f * h.Scale, 0f);
        }
        // under it, alive: not for long
        foreach (var m in avMen.Values)
        {
            if (!m.Buried || m.Dead || m.B == null || m.B.WasCollected || m.B.Id != m.Id) continue;
            var head = m.B.Head?.Body;
            if (head == null || IsAway(head.transform)) { m.Dead = true; continue; }
            Vector3 c = head.worldCenterOfMass;
            bool under = !IsHeldNow(m.B) && !away;
            if (under) { under = false; foreach (var h in avHeaps) { float dx = c.x - h.P.x, dz = c.z - h.P.z; if (dx * dx + dz * dz < 1.7f * h.Scale * 1.7f * h.Scale && c.y < h.P.y + 0.7f * h.Scale) { under = true; break; } } }
            m.Under = Math.Max(0f, m.Under + (under ? dt : -2f * dt));
            if (m.Under < AvBuried) continue;
            m.Dead = true; avChokedSL++;
            try { if (!m.B.Dead) { m.B.Kill(); SnSay($"body {m.Id} SUFFOCATED under the snow"); } } catch { }
        }
        if (!away || t < AvStays + 5f) return;
        foreach (var h in avHeaps) DropHeap(h);
        foreach (var l in avLumps) try { if (l.Go != null && !l.Go.WasCollected) Object.Destroy(l.Go); } catch { }
        avHeaps.Clear(); avLumps.Clear(); avMen.Clear(); avState = 0;
    }

    private string AvalancheStatus()
    {
        string s = $"avalanche {(avState == 2 ? $"COMING DOWN at {avV:0.0} m/s, front at z {avF:0}" : avState == 1 ? "about to come" : avState == 3 ? $"lying there ({avHeaps.Count} heaps)" : "quiet")} (set off {avRunsSL}, swept away {avSweptSL}, buried {avBuriedSL}, suffocated {avChokedSL}, fastest {avFastSL:0.0} m/s, you in it {avYouSL} frames)";
        avRunsSL = avSweptSL = avBuriedSL = avChokedSL = avYouSL = 0; avFastSL = 0f;
        return s;
    }
}
