using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (179) The sled run (owner's pick): a lever at the top sits the nearest CARL on the toboggan waiting there and lets it go; it runs down the ice channel ("Sled way N", 1 m apart)
/// by its own weight, up the banks in the turns, over whoever lies in it, and off the jump at the end: from there sled and rider fly by themselves, onto the frozen pond.
/// With nobody near the player may stand on it and ride. Four toboggans: the next one slides to the start by itself, those that lie about below come back after a while.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Sled
    {
        public Transform T; public Rigidbody Rb; public int I, State;            // 0 waits its turn, 1 at the start, 2 somebody is being put on it, 3 running, 4 let go, 5 on its way to the start
        public Vector3 SlotP; public Quaternion SlotQ;                          // where it waits
        public RagdollBody B; public int Id;
        public readonly List<SledSeat> Seats = new();
        public float S, V, U, Roll, At, HissAt, SprayAt; public bool You;
        public Vector3 P, Was; public Quaternion Q;
    }
    private sealed class SledSeat { public ConfigurableJoint J; public Rigidbody Rb; public Vector3 A0, A1; }
    private readonly List<Sled> sleds = new();
    private readonly List<Vector3> slWay = new(); private readonly List<float> slLen = new();
    private readonly List<(Vector3 P, Quaternion Q)> slSlots = new();
    private float slAll; private Vector3 slStartP; private Quaternion slStartQ; private Station slSt;
    private int slRunsSL, slRodeSL, slFellSL, slHitSL, slYouSL; private float slMostV;

    private string SetupSleds()
    {
        sleds.Clear(); slWay.Clear(); slLen.Clear(); slSlots.Clear(); slAll = 0f;
        slSt = snBoard.Of("Sled");
        for (int i = 0; i < 400; i++) { var t = SnAt($"Sled way {i}"); if (t == null) break; slWay.Add(t.position); }
        for (int i = 0; i < slWay.Count; i++) { if (i > 0) slAll += (slWay[i] - slWay[i - 1]).magnitude; slLen.Add(slAll); }
        for (int i = 0; i < 8; i++)
        {
            var t = SnAt($"Sled {i}");
            if (t == null) break;
            SnLoose(t); SnBloody(t);
            var s = new Sled { T = t, I = i, State = i == 0 ? 1 : 0, P = t.position, Was = t.position, Q = t.rotation, SlotP = t.position, SlotQ = t.rotation };
            try { s.Rb = Kinematic(t); s.Rb.interpolation = RigidbodyInterpolation.Interpolate; } catch { }
            sleds.Add(s);
            if (i > 0) slSlots.Add((s.P, s.Q));
        }
        if (sleds.Count == 0 || slWay.Count < 20) { sleds.Clear(); return "NO sled run"; }
        slStartP = sleds[0].P; slStartQ = sleds[0].Q;
        return $"sled run found ({slAll:0} m, {sleds.Count} sleds)";
    }
    private void DropSleds() { foreach (var s in sleds) SledLetsGo(s); sleds.Clear(); slWay.Clear(); slLen.Clear(); slSt = null; }

    // where the run is s metres on, which way it goes there
    private Vector3 SledWay(float s, out Vector3 dir)
    {
        s = Math.Clamp(s, 0f, slAll);
        int lo = 0, hi = slLen.Count - 1;
        while (lo < hi) { int m = (lo + hi + 1) / 2; if (slLen[m] <= s) lo = m; else hi = m - 1; }
        if (lo >= slWay.Count - 1) lo = slWay.Count - 2;
        float k = (s - slLen[lo]) / Math.Max(slLen[lo + 1] - slLen[lo], 1e-4f);
        Vector3 a = slWay[Math.Max(0, lo - 1)], b = slWay[lo], c = slWay[lo + 1], d = slWay[Math.Min(slWay.Count - 1, lo + 2)];
        // (a smooth line through its points)
        float k2 = k * k, k3 = k2 * k;
        dir = Unit(((c - a) + (a * 2f - b * 5f + c * 4f - d) * (2f * k) + (b * 3f - a - c * 3f + d) * (3f * k2)) * 0.5f);
        return (b * 2f + (c - a) * k + (a * 2f - b * 5f + c * 4f - d) * k2 + (b * 3f - a - c * 3f + d) * k3) * 0.5f;
    }

    private string SledButton(float now)
    {
        Sled s = null;
        foreach (var q in sleds) { if (q.State == 1) s = q; if (q.State == 2) return "It is just about to go"; }
        if (s == null) return "The next sled isn't there yet";
        // the nearest of them, no farther than the terrace reaches
        RagdollBody who = null; float d = 5.5f; IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own || b.Pelvis == null || snCarried.Contains(b.Pointer) || IsHeldNow(b)) continue;
            float m = ((Vector3)b.Pelvis.worldCenterOfMass - s.P).magnitude;
            if (m < d) { d = m; who = b; }
        }
        s.State = 2; s.At = now; s.S = 0f; s.V = 0f; s.U = s.Roll = 0f; s.You = false;
        if (who == null) return "Nobody to send down: stand on it, it leaves in three seconds";
        if (!SitOnSled(s, who, now)) return "He won't sit on it: it leaves without him";
        return "He takes his seat ...";
    }

    private bool SitOnSled(Sled s, RagdollBody b, float now)
    {
        try
        {
            s.B = b; s.Id = b.Id; s.Seats.Clear();
            var inv = Quaternion.Inverse(s.Q);
            void Seat(Rigidbody rb, Vector3 to, float spring, float most)
            {
                if (rb == null || rb.WasCollected || IsAway(rb.transform) || ApartFrom(b, rb.transform, b.Pelvis.transform)) return;
                Vector3 c = rb.worldCenterOfMass, a0 = (Vector3)(inv * (c - s.P));
                var j = LiftJoint(rb, rb.transform.InverseTransformPoint(c), s.Rb, a0, spring, most);
                s.Seats.Add(new SledSeat { J = j, Rb = rb, A0 = a0, A1 = to });
            }
            Seat(b.Pelvis, new Vector3(0f, 0.29f, -0.40f), 12000f, 4200f);
            Seat(b.Chest?.Body, new Vector3(0f, 0.68f, -0.60f), 2600f, 1500f);
            int feet = 0;
            foreach (var (z, rb, _, piece) in PartsOwn(b))
                if (!piece && RegionOf(z) == BodyRegion.Foot && feet < 2) { bool left = z.name != null && z.name.StartsWith("Left"); Seat(rb, new Vector3(left ? -0.13f : 0.13f, 0.22f, 0.50f), 1600f, 420f); feet++; }
            HazSound(HazardSound.WoodKnock, s.P, 0.35f, 16f, 0.8f);
            SnSay($"body {s.Id} put on sled {s.I}");
            return true;
        }
        catch (Exception e) { SnSay($"body {b.Id} couldn't be put on the sled: {e.Message}"); SledLetsGo(s); return false; }
    }
    private void SledLetsGo(Sled s)
    {
        foreach (var q in s.Seats) try { if (q.J != null && !q.J.WasCollected) Object.Destroy(q.J); } catch { }
        s.Seats.Clear(); s.B = null;
    }

    // ======================================================================== each frame
    private void StepSleds(float dt, float now)
    {
        if (sleds.Count == 0) return;
        bool start = false;
        foreach (var s in sleds)
        {
            if (s.T == null || s.T.WasCollected || s.Rb == null) continue;
            if (s.State is 1 or 2 or 5) start = true;
            switch (s.State)
            {
                case 2:
                {
                    float t = now - s.At;
                    if (s.B != null)
                    {
                        if (s.B.WasCollected || s.B.Id != s.Id) SledLetsGo(s);
                        float k = Math.Clamp(t / 1.5f, 0f, 1f); k = k * k * (3f - 2f * k);
                        foreach (var q in s.Seats) if (q.J != null && !q.J.WasCollected) { q.J.connectedAnchor = q.A0 + (q.A1 - q.A0) * k + new Vector3(0f, 0.75f * MathF.Sin(k * 3.1416f), 0f); q.Rb.WakeUp(); }
                    }
                    if (t < (s.B != null ? 2.3f : 3f)) break;
                    s.State = 3; s.S = SledStartS(s); s.V = 1.2f; slRunsSL++;
                    s.You = s.B == null && YouOn(s);
                    HazSound(HazardSound.WoodKnock, s.P, 0.5f, 22f, 0.7f);
                    SnSay($"sled {s.I} sets off ({(s.B != null ? $"body {s.Id} on it" : s.You ? "the player on it" : "empty")})");
                    break;
                }
                case 3: RunSled(s, dt, now); break;
                case 4:
                    s.P = s.T.position; s.Q = s.T.rotation;
                    if (now - s.At > 40f && (!CameraPos(out Vector3 cam) || (cam - s.P).sqrMagnitude > 36f || now - s.At > 90f)) SledBack(s);
                    break;
                case 5:
                {
                    float k = Math.Clamp((now - s.At) / 1.8f, 0f, 1f), e = k * k * (3f - 2f * k);
                    s.P = s.SlotP + (slStartP - s.SlotP) * e + new Vector3(0f, 0.55f * MathF.Sin(e * 3.1416f), 0f);
                    s.Q = Quaternion.Slerp(s.SlotQ, slStartQ, e);
                    s.Rb.MovePosition(s.P); s.Rb.MoveRotation(s.Q);
                    if (k >= 1f) { s.State = 1; HazSound(HazardSound.WoodKnock, s.P, 0.25f, 14f, 0.9f); }
                    break;
                }
            }
        }
        if (start) return;
        // the next one to the start
        foreach (var s in sleds) if (s.State == 0) { s.State = 5; s.At = now; return; }
    }
    private float SledStartS(Sled s)
    {
        float best = 0f, d = 1e9f;
        for (int i = 0; i < Math.Min(8, slWay.Count); i++) { float m = (slWay[i] - s.P).sqrMagnitude; if (m < d) { d = m; best = slLen[i]; } }
        return best;
    }
    private void SledBack(Sled s)
    {
        SledLetsGo(s);
        // (into the row beside the start, where no other waits)
        Vector3 p = s.SlotP; Quaternion q = s.SlotQ;
        foreach (var (sp, sq) in slSlots) { bool taken = false; foreach (var o in sleds) if (o != s && o.State == 0 && (o.SlotP - sp).sqrMagnitude < 0.09f) taken = true; if (!taken) { p = sp; q = sq; break; } }
        s.SlotP = p; s.SlotQ = q;
        s.Rb.isKinematic = true; s.Rb.useGravity = false;
        s.T.SetPositionAndRotation(p, q);
        s.P = s.Was = p; s.Q = q; s.State = 0;
        if (blockBlood.TryGetValue(s.T.Pointer, out var bl) && bl.S.Count > 0) { bl.S.Clear(); bl.Dirty = true; }
    }

    private bool YouOn(Sled s)
    {
        if (player == null || player.WasCollected) return false;
        Vector3 l = (Vector3)(Quaternion.Inverse(s.Q) * ((Vector3)player.transform.position - s.P));
        return MathF.Abs(l.x) < 0.75f && MathF.Abs(l.z) < 1.15f && l.y > -0.35f && l.y < 0.8f;
    }

    private void RunSled(Sled s, float dt, float now)
    {
        SledWay(s.S, out Vector3 d);
        s.V += (-9.81f * d.y * 0.93f - 0.0105f * s.V * s.V - 0.25f) * dt;
        if (s.S < 14f && s.V < 2.2f) s.V += 2.6f * dt;                        // (pushed off)
        s.V = Math.Clamp(s.V, 0.8f, 16.5f);
        s.S += s.V * dt;
        slMostV = Math.Max(slMostV, s.V);
        // how sharply it turns there: out up the bank, leaning in
        SledWay(s.S - 1.6f, out Vector3 da); SledWay(s.S + 1.6f, out Vector3 db);
        float ya = MathF.Atan2(da.x, da.z), yb = MathF.Atan2(db.x, db.z), turn = yb - ya; turn -= 6.28319f * MathF.Round(turn / 6.28319f);
        float side = turn / 3.2f * s.V * s.V;                                   // (m/s2, to the right)
        float uTo = Math.Clamp(side * -0.055f, -0.62f, 0.62f), rTo = Math.Clamp(MathF.Atan(side / 9.81f) * -0.75f, -0.62f, 0.62f), k = 1f - MathF.Exp(-dt * 6f);
        s.U += (uTo - s.U) * k; s.Roll += (rTo - s.Roll) * k;
        var p = SledWay(s.S, out d);
        var rt = Unit(Cross(Vector3.up, d));
        s.Was = s.P;
        s.P = p + rt * s.U + new Vector3(0f, 0.03f + 0.62f * MathF.Pow(MathF.Abs(s.U) / 1.13f, 2.5f) + 0.006f * MathF.Sin(now * 61f) * Math.Min(1f, s.V * 0.1f), 0f);
        s.Q = Quaternion.LookRotation(d, Vector3.up) * Quaternion.Euler(MathF.Sin(now * 43f) * 0.02f * s.V, 0f, s.Roll * 57.29578f);
        s.Rb.MovePosition(s.P); s.Rb.MoveRotation(s.Q);
        if (s.B != null)
        {
            if (s.B.WasCollected || s.B.Id != s.Id) SledLetsGo(s);
            else
            {
                Vector3 want = s.P + (Vector3)(s.Q * new Vector3(0f, 0.29f, -0.40f)), is1 = s.B.Pelvis.worldCenterOfMass;
                if ((want - is1).magnitude > 1.1f || IsHeldNow(s.B)) { slFellSL++; SnSay($"body {s.Id} came off sled {s.I} at {s.V:0.0} m/s"); SledLetsGo(s); }
                else foreach (var q in s.Seats) q.Rb.WakeUp();
            }
        }
        if (s.You) CarryYou(s, now);
        if (now >= s.HissAt) { s.HissAt = now + 1.45f; HazSound(HazardSound.SledRun, s.P, 0.10f + 0.022f * s.V, 38f, 0.8f + 0.03f * s.V); }
        if (now >= s.SprayAt && s.V > 4f && CameraPos(out Vector3 cam) && (cam - s.P).sqrMagnitude < 4900f)
        {
            s.SprayAt = now + 0.03f;
            float hard = Math.Min(1f, MathF.Abs(side) / 7f);
            var o = s.P - d * 0.7f + rt * (s.U >= 0f ? 0.25f : -0.25f);
            for (int i = 0; i < 1 + (int)(3f * hard); i++) FxBit(3, o + RandomDir() * 0.1f, d * (s.V * 0.35f) + Vector3.up * (0.6f + 1.6f * hard) + rt * (Math.Sign(s.U) * 1.5f * hard) + RandomDir() * 0.5f, 0.5f + 0.5f * Rand(), 0.05f + 0.07f * hard);
        }
        SledMeets(s, d, now);
        if (s.S < slAll - 0.02f) return;
        // off the jump: from here it flies by itself, and so does he
        s.State = 4; s.At = now;
        var v = d * s.V;
        try
        {
            s.Rb.isKinematic = false; s.Rb.useGravity = true; s.Rb.mass = 9f;
            s.Rb.linearVelocity = v; s.Rb.angularVelocity = rt * (0.8f + 1.4f * Rand()) + RandomDir() * 0.6f;
        }
        catch { }
        if (s.B != null)
        {
            slRodeSL++;
            var man = s.B;
            var spin = rt * (1.2f + 3.2f * Rand()) + RandomDir() * 1.2f;
            Vector3 c = man.Pelvis.worldCenterOfMass;
            foreach (var (_, rb, _, _) in PartsOwn(man)) { Vector3 r = (Vector3)rb.worldCenterOfMass - c; rb.linearVelocity = v * 1.03f + new Vector3(0f, 0.7f, 0f) + Cross(spin, r); }
            SnSay($"body {s.Id} OVER THE JUMP at {s.V:0.0} m/s, towards the pond");
            SledLetsGo(s);
        }
        HazSound(HazardSound.WoodKnock, s.P, 0.7f, 34f, 0.6f);
        if (s.You) { s.You = false; try { player.knock = v; } catch { } }
    }

    // the player goes with it (the game may do so by itself: then nothing is left to do)
    private void CarryYou(Sled s, float now)
    {
        if (player == null || player.WasCollected) { s.You = false; return; }
        try
        {
            Vector3 want = s.P + (Vector3)(s.Q * new Vector3(0f, 0.16f, -0.1f)), at = player.transform.position, d = want - at;
            if (d.magnitude > 2.5f) { s.You = false; return; }
            var cc = player.Controller;
            if (cc != null && cc.enabled) cc.Move(d);
            slYouSL++;
        }
        catch { s.You = false; }
    }

    // whoever lies or stands in the run
    private void SledMeets(Sled s, Vector3 d, float now)
    {
        if (s.V < 2.5f) return;
        IntPtr own = OwnBody();
        var inv = Quaternion.Inverse(s.Q);
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own || (s.B != null && b.Pointer == s.B.Pointer)) continue;
            var pel = b.Pelvis;
            if (pel == null || ((Vector3)pel.worldCenterOfMass - s.P).sqrMagnitude > 6f) continue;
            foreach (var (z, rb, _, _) in PartsOwn(b))
            {
                Vector3 c = rb.worldCenterOfMass, l = (Vector3)(inv * (c - s.P));
                if (MathF.Abs(l.x) > 0.52f || l.z < 0.2f || l.z > 1.35f || l.y < -0.3f || l.y > 1.6f) continue;
                if (!SnStrikes(b, "sled", c, d, s.V, 1.2f, now)) break;
                slHitSL++;
                var up = d * (s.V * 0.55f) + Vector3.up * (0.9f + 0.11f * s.V) + RandomDir() * 0.8f;
                foreach (var (_, q, _, _) in PartsOwn(b)) q.AddForce(up * (0.6f + 0.4f * Rand()), ForceMode.VelocityChange);
                HeadBlood(c, Unit(d + Vector3.up * 0.5f), 0.7f, (int)(6f + 1.6f * s.V), now);
                SplatOn(s.T, c, 0.10f);
                HazSound(HazardSound.WoodKnock, c, 0.6f, 24f, 0.8f);
                s.V *= 0.86f;
                SnSay($"body {b.Id} run over by sled {s.I} at {s.V:0.0} m/s (his {z.name})");
                break;
            }
        }
    }

    private string SledStatus()
    {
        if (sleds.Count == 0) return "sled run MISSING";
        int runs = 0; foreach (var s in sleds) if (s.State == 3) runs++;
        string r = $"sleds {sleds.Count} (running {runs}, runs {slRunsSL}, over the jump with somebody {slRodeSL}, fell off {slFellSL}, ran somebody over {slHitSL}, fastest {slMostV:0.0} m/s{(slYouSL > 0 ? $", you carried {slYouSL} frames" : "")})";
        slRunsSL = slRodeSL = slFellSL = slHitSL = slYouSL = 0; slMostV = 0f;
        return r;
    }
}
