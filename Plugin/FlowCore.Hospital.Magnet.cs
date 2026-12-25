using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (161) The MRI's magnet (its panel in the control room): whatever is steel and loose in its room flies into its bore, through whoever is
/// between. The heavy things ("Magnet thing N": an oxygen bottle, a stool, a trolley, a drip stand, an extinguisher) are bodies of their own, their blows ours (a
/// head caves in, a chest is crushed in); the knives and scissors on the trolley ("Magnet blade N") fly by themselves and stay stuck in him.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Steel { public Transform T; public Rigidbody Rb; public Collider Col; public string Name = ""; public float Mass, R; public Vector3 V; public readonly Dictionary<IntPtr, float> Hit = new(); public Rigidbody Aim; public float Struck = -9f; }
    private sealed class Blade { public Transform T; public Vector3 V, Home; public Quaternion Q0; public int Is; public RagdollBody B; public int Id; public float At, Free, OutAt; public Rigidbody Aim, In; public Vector3 Lp; public Quaternion Lr; }      // Is: 0 lying, 1 flying, 2 in him, 3 on the magnet, 4 falling, 6 dropped
    private readonly List<Steel> mgThings = new();
    private readonly List<Blade> mgBlades = new();
    private Vector3 mgC;
    private bool mgOk;
    private Station mgSt;
    private float mgK, mgSoundAt;
    private int mgBlowsSL, mgStuckSL, mgFlewSL;
    private float mgFastest;
    private static readonly (string Name, float Mass)[] MgKinds = { ("an oxygen bottle", 16f), ("a stool", 6f), ("a trolley", 13f), ("a drip stand", 5f), ("a fire extinguisher", 8f) };

    private string SetupMagnet()
    {
        var m = HpAt("MRI");
        mgSt = HpStation("Magnet");
        if (m == null) return "MRI MISSING";
        mgC = new Vector3(15.9f, 1.16f, 3.6f);                    // (the middle of its bore, along x)
        mgK = 0f; mgOk = true;
        for (int i = 0; i < 12; i++) if (HpAt($"Magnet thing {i}") is { } t) { var kd = i < MgKinds.Length ? MgKinds[i] : ("a steel thing", 8f); mgThings.Add(new Steel { T = t, Col = HpCol(t), Name = kd.Item1, Mass = kd.Item2, R = i == 0 ? 0.13f : i == 2 ? 0.3f : 0.18f }); }
        for (int i = 0; i < 24; i++) if (HpAt($"Magnet blade {i}") is { } t) mgBlades.Add(new Blade { T = t, Home = t.position, Q0 = t.rotation });
        return $"magnet found ({mgThings.Count} loose steel things, {mgBlades.Count} blades)";
    }
    private void DropMagnet() { mgOk = false; mgSt = null; mgThings.Clear(); mgBlades.Clear(); mgK = 0f; }

    private string MagnetButton(Station s, bool on, float now)
    {
        if (!mgOk) return "";
        if (s.Running == on) return on ? "The magnet is on" : "";
        s.Running = on;
        if (!on) { HazSound(HazardSound.Hiss, mgC, 0.5f, 24f, 0.7f); return "The magnet lets go"; }
        foreach (var t in mgThings)
        {
            if (t.Rb != null || t.T == null) continue;
            try { t.Rb = new Rigidbody(t.T.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer); t.Rb.mass = t.Mass; t.Rb.angularDamping = 0.6f; t.Rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; HospitalLoose(t.T); mgFlewSL++; } catch (Exception e) { HpSay($"{t.Name} can't fly: {e.Message}"); }
        }
        HazSound(HazardSound.MagnetHum, mgC, 0.7f, 26f, 0.8f);
        FindMgIn();
        mgOut = false;
        mgTurnAt = now + 4.2f;
        foreach (var t in mgThings) t.Aim = MgPart();
        return mgIn.Count > 0 ? "The magnet is on" : "The magnet is on. Nobody is in there yet";
    }

    // (181, owner: "its pretty hard to get it to do any damage") it hauls whoever is in its room to the bore as well, the steel goes for him on its way, and it surges: every few seconds
    // it throws everything back out across the room, through him, and draws it all in again
    private sealed class MgIn { public RagdollBody B; public Vector3 P; }
    private readonly List<MgIn> mgIn = new();
    private bool mgOut; private float mgTurnAt; private int mgSurgesSL, mgHauledSL, mgTornOutSL; private string mgLast = "";
    private bool InMri(Vector3 p) => p.x > 10.1f && p.x < 19.8f && p.z > 0.2f && p.z < 7.5f && p.y > -0.6f && p.y < 3.2f;
    private Vector3 MgMouth(Vector3 p, float off) => mgC + new Vector3((p.x < mgC.x ? -1f : 1f) * off, 0f, 0f);

    private void FindMgIn()
    {
        mgIn.Clear();
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var pv = b.Pelvis;
            if (pv == null || pv.WasCollected) continue;
            Vector3 p = pv.worldCenterOfMass;
            if (InMri(p)) mgIn.Add(new MgIn { B = b, P = p });
        }
    }
    // some part of somebody in there: his head or trunk as often as an arm or a leg
    private Rigidbody MgPart()
    {
        if (mgIn.Count == 0) return null;
        var b = mgIn[Math.Min((int)(Rand() * mgIn.Count), mgIn.Count - 1)].B;
        var some = new List<Rigidbody>();
        foreach (var (z, rb, _, piece) in PartsOwn(b))
        {
            var rg = RegionOf(z);
            int n = piece ? 1 : rg == BodyRegion.Head ? 5 : Trunkish(rg) ? 4 : 1;
            for (int i = 0; i < n; i++) some.Add(rb);
        }
        return some.Count == 0 ? null : some[Math.Min((int)(Rand() * some.Count), some.Count - 1)];
    }

    private void StepMagnet(float dt, float now)
    {
        if (!mgOk) return;
        bool on = mgSt?.Running == true;
        mgK += ((on ? 1f : 0f) - mgK) * (1f - MathF.Exp(-(on ? 1.6f : 5f) * dt));
        if (on && now >= mgSoundAt) { mgSoundAt = now + 1.7f; HazSound(HazardSound.MagnetHum, mgC, 0.45f * mgK, 22f, 1f); }
        if (on) FindMgIn(); else { mgIn.Clear(); mgOut = false; mgTurnAt = now + 4.2f; }
        bool surge = false;
        if (on && now >= mgTurnAt)
        {
            if (mgOut) { mgOut = false; mgTurnAt = now + 3.3f; foreach (var t in mgThings) t.Aim = MgPart(); foreach (var k in mgBlades) k.Aim = MgPart(); }
            else if (mgIn.Count > 0)
            {
                mgOut = surge = true; mgTurnAt = now + 0.85f; mgSurgesSL++;
                HazSound(HazardSound.MagnetHum, mgC, 0.8f, 26f, 1.7f);
                HazSound(HazardSound.Clank, mgC, 0.6f, 26f, 0.6f);
            }
        }
        if (on) foreach (var q in mgIn) HaulIn(q, surge, dt);
        foreach (var t in mgThings)
        {
            if (t.T == null || t.Rb == null || t.Rb.WasCollected) continue;
            Vector3 p = t.Rb.worldCenterOfMass, v = t.Rb.linearVelocity;
            if (on && surge)
            {
                // thrown back out: at somebody if he is far enough off, else away from the ring, to come back through him
                t.Aim = MgPart();
                t.Struck = -9f;
                Vector3 to = t.Aim != null && !t.Aim.WasCollected ? (Vector3)t.Aim.worldCenterOfMass - p : default;
                var fling = to.magnitude > 1.5f ? Unit(to) * (12f + 4f * Rand()) + new Vector3(0f, 0.8f, 0f)
                                                : new Vector3((p.x < mgC.x ? -1f : 1f) * (6f + 3f * Rand()), 1f + 1.5f * Rand(), 1.5f + 4f * Rand());
                t.Rb.AddForce(fling - v, ForceMode.VelocityChange);
                t.Rb.WakeUp();
            }
            else if (on && mgOut) Drive(t.Rb, new Vector3(0f, 7f, 0f), dt);
            else if (on)
            {
                // to whoever it is going for, till it has struck him; then to the nearer mouth of the bore and into it
                bool him = t.Aim != null && !t.Aim.WasCollected && now - t.Struck > 1.6f && mgTurnAt - now > 0.7f;
                Vector3 goal = him ? (Vector3)t.Aim.worldCenterOfMass : MgMouth(p, MathF.Abs(p.x - mgC.x) > 1.1f ? 0.85f : 0.35f);
                if (him && !InMri(goal)) { t.Aim = null; him = false; goal = MgMouth(p, 0.85f); }
                var d = goal - p;
                float far = Math.Max(d.magnitude, 0.05f);
                var dir = d * (1f / far);
                float a = mgK * Math.Min((him ? 30f : 14f) + 90f / (far * far + 0.7f), 75f);
                var acc = dir * a + new Vector3(0f, mgK * 9.81f, 0f) - (v - dir * Dot(v, dir)) * 3.5f;      // (it comes round to him, not in circles about him)
                if (!him && far < 0.5f) acc = acc - v * 14f;             // (caught on it)
                else if (v.magnitude > 16f) acc = acc - v * 3f;
                Drive(t.Rb, acc, dt);
                t.Rb.WakeUp();
            }
            float speed = v.magnitude;
            mgFastest = Math.Max(mgFastest, speed);
            // it struck something: a clank
            if (t.V.magnitude - speed > 3f && now - mgClankAt > 0.12f) { mgClankAt = now; HazSound(HazardSound.Clank, p, Math.Clamp(t.V.magnitude / 12f, 0.25f, 0.9f), 26f, 1.1f - t.Mass * 0.02f); }
            if (Math.Max(speed, t.V.magnitude) > 3f && !surge) SteelStrikes(t, p, t.V.magnitude > speed ? t.V : v, t.V.magnitude - speed, now);
            t.V = surge ? default : v;
        }
        StepBlades(on, surge, dt, now);
    }
    private float mgClankAt;

    // whoever is in its room: off his feet, his head first, up against the ring, and thrown back when it surges
    private void HaulIn(MgIn q, bool surge, float dt)
    {
        bool held = Holds(q.B);
        mgHauledSL++;
        foreach (var (z, rb, _, piece) in PartsOwn(q.B))
        {
            if (rb.isKinematic) continue;
            Vector3 p = rb.worldCenterOfMass, v = rb.linearVelocity;
            if (surge) { if (!held) rb.AddForce(new Vector3((q.P.x < mgC.x ? -1f : 1f) * 4.5f, 1.6f, 1.2f), ForceMode.VelocityChange); continue; }
            if (mgOut) continue;
            var d = MgMouth(q.P, 0.95f) - p;
            float far = Math.Max(d.magnitude, 0.05f);
            var dir = d * (1f / far);
            float a = Math.Min(13f + 26f / (far * far + 0.8f), 30f) * (RegionOf(z) == BodyRegion.Head && !piece ? 1.4f : 1f) * (held ? 0.35f : 1f);
            if (Dot(v, dir) > 11f) a = 0f;
            var acc = dir * (mgK * a) + new Vector3(0f, mgK * (held ? 4f : 9.2f), 0f);
            if (far < 0.6f) acc = acc - v * 5f;
            Drive(rb, acc, dt);
            rb.WakeUp();
        }
    }

    // a heavy thing at speed against somebody
    private void SteelStrikes(Steel t, Vector3 p, Vector3 v, float lost, float now)
    {
        IntPtr own = OwnBody();
        float speed = v.magnitude, reach = lost > 0.3f * speed ? 0.07f + 0.012f * speed : 0.07f;      // (it has bounced off him since the last frame)
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - p).magnitude > 2.4f) continue;
            if (t.Hit.TryGetValue(b.Pointer, out float at) && now - at < 0.5f) continue;
            HitZone hz = null; Rigidbody hrb = null; bool hpiece = false; Vector3 cp = default, tp = default; float best = reach;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                Vector3 c = sh.ClosestPoint(p);
                Vector3 s = t.Col != null ? (Vector3)t.Col.ClosestPoint(c) : p;
                float d = (c - s).magnitude;
                if (d > best || Dot(v, (Vector3)rb.worldCenterOfMass - p) < 0f) continue;                 // (going away from him)
                best = d; hz = z; hrb = rb; hpiece = piece; cp = c; tp = s;
            }
            if (hz == null) continue;
            t.Hit[b.Pointer] = now;
            t.Struck = now;
            float j = 0.5f * t.Mass * speed * speed;
            var into = Unit(v);
            mgBlowsSL++;
            var region = RegionOf(hz);
            string did = "a loose piece of him";
            if (!hpiece && j > 45f)
            {
                // as hard as a fall that breaks him as much: 1700 J is about 20 m
                int id = b.Id;
                float s = Math.Clamp(j / 1700f, 0.04f, 1.15f);
                if (!fallStates.TryGetValue(id, out var fs) || fs.Body != b.Pointer) fallStates[id] = fs = new FallState { Body = b.Pointer };
                fallWhy = t.Name;
                try { PartLands(b, id, hz, fs, cp, into, FallFrom + FallSpan * s, now); }
                finally { fallWhy = "the fall"; }
                did = $"{j:0} J, hardness {s * 100f:0}%";
                if (j > 500f && (region == BodyRegion.Head || (Trunkish(region) && j > 900f))) { try { if (!b.Dead) b.Kill(); } catch { } }
            }
            GoreSound(region == BodyRegion.Head ? GoreMix.Kind.Cave : GoreMix.Kind.Crunch, cp, 0.85f, 0.9f);
            BodyBlowAt = now;
            HeadBlood(cp, Unit(into * -0.6f + new Vector3(0f, 0.5f, 0f)), 0.6f, (int)Math.Clamp(j / 14f, 4f, 40f), now);
            SplatOn(t.T, tp, 0.05f);
            hrb.AddForce(into * Math.Min(speed * 0.35f, 5f), ForceMode.VelocityChange);
            NoteBleeding(cp);
            mgLast = $"{t.Name} into his {hz.name} at {speed:0.0} m/s";
            HpSay($"{t.Name} flew into body {b.Id}'s {hz.name} at {speed:0.0} m/s: {did}");
            return;
        }
    }

    private void StepBlades(bool on, bool surge, float dt, float now)
    {
        foreach (var k in mgBlades)
        {
            if (k.T == null || k.T.WasCollected) continue;
            // (lying on the trolley, or dropped on the floor when it was switched off)
            if (k.Is is 0 or 6)
            {
                if (on && !mgOut && mgK > 0.25f && Rand() < 2.2f * dt) { k.Is = 1; k.V = new Vector3(0f, 1.2f, 0f); k.At = now; k.Aim = MgPart(); k.Free = now; }
                continue;
            }
            if (k.Is == 2)
            {
                // in him: with him, till the magnet tears it out of him again; gone with him it drops
                bool gone = k.B == null || k.B.WasCollected || k.In == null || k.In.WasCollected;
                if (!gone) try { gone = k.B.Id != k.Id; } catch { gone = true; }
                if (gone) { k.Is = 4; k.V = default; k.In = null; continue; }
                var pt = k.In.transform;
                Quaternion q = pt.rotation;
                k.T.SetPositionAndRotation((Vector3)pt.position + (Vector3)(q * (UnityEngine.Vector3)k.Lp), q * k.Lr);
                if (on && !mgOut && mgK > 0.6f && now > k.OutAt) TearOut(k, now);
                continue;
            }
            if (k.Is == 3)
            {
                if (!on) { k.Is = 4; k.V = default; }
                else if (surge)
                {
                    k.Aim = MgPart();
                    Vector3 to = k.Aim != null && !k.Aim.WasCollected ? (Vector3)k.Aim.worldCenterOfMass - (Vector3)k.T.position : default;
                    k.V = to.magnitude > 1.2f ? Unit(to) * (11f + 4f * Rand()) : new Vector3((((Vector3)k.T.position).x < mgC.x ? -1f : 1f) * 8f, 1.5f, 3f * Rand());
                    k.Is = 1; k.At = now; k.Free = now;
                }
                continue;
            }
            if (k.Is > 4) continue;
            Vector3 p = k.T.position;
            if (k.Is == 1 && !on) k.Is = 4;
            if (k.Is == 1)
            {
                bool him = k.Aim != null && !k.Aim.WasCollected && now - k.At < 3f && now >= k.Free;
                Vector3 goal = him ? (Vector3)k.Aim.worldCenterOfMass : MgMouth(p, 0.8f);
                if (him && !InMri(goal)) { k.Aim = null; him = false; goal = MgMouth(p, 0.8f); }
                var d = goal - p;
                float far = Math.Max(d.magnitude, 0.05f);
                var dir = d * (1f / far);
                if (!mgOut) k.V += (dir * (20f + 70f / (far * far + 0.8f)) - (k.V - dir * Dot(k.V, dir)) * 4f) * dt;
                float s = k.V.magnitude;
                if (s > 17f) k.V *= 17f / s;
                if (!him && far < 0.25f) { k.Is = 3; HazSound(HazardSound.Ping, p, 0.3f, 16f, 1.3f); continue; }
                if (now - k.At > 7f) { k.Is = 4; continue; }            // (caught behind something: it drops, and tries again)
            }
            else k.V += new Vector3(0f, -9.81f * dt, 0f);
            float step = k.V.magnitude * dt;
            if (step < 1e-5f) continue;
            var way = Unit(k.V);
            if (Physics.Raycast(p, way, out RaycastHit hit, step + 0.09f, unchecked((int)0xFFFFFFFB), QueryTriggerInteraction.Ignore))
            {
                Vector3 hp = hit.point;
                if (k.Is == 1 && now >= k.Free && StickIn(k, hit.collider, hp, way, now)) continue;
                if (k.Is == 1 && now < k.Free) { k.T.position = p + k.V * dt; continue; }            // (on its way out of him)
                if (k.Is == 4) { k.T.SetPositionAndRotation(hp + new Vector3(0f, 0.004f, 0f), Quaternion.Euler(0f, 360f * Rand(), 0f)); k.Is = 6; if (Rand() < 0.5f) HazSound(HazardSound.Ping, hp, 0.15f, 10f, 1.5f); continue; }
                // off a wall, a bench, the ring itself: stuck to it if that is the magnet
                if (((Vector3)hp - mgC).magnitude < 1.5f) { k.T.SetPositionAndRotation(hp - way * 0.03f, Quaternion.LookRotation(way)); k.Is = 3; HazSound(HazardSound.Ping, hp, 0.35f, 18f, 1.2f); continue; }
                k.V = (k.V - (Vector3)hit.normal * (1.6f * Dot(k.V, hit.normal))) * 0.6f;
                continue;
            }
            k.T.SetPositionAndRotation(p + k.V * dt, k.Is == 1 ? Quaternion.Slerp(k.T.rotation, Quaternion.LookRotation(way), 1f - MathF.Exp(-14f * dt)) : k.T.rotation);
        }
    }

    // drawn back out through him, the wound torn longer, and on to the magnet
    private void TearOut(Blade k, float now)
    {
        Vector3 p = k.T.position;
        var way = Unit(MgMouth(p, 0.8f) - p);
        HitZone zone = null;
        foreach (var (z, rb, _, piece) in PartsOwn(k.B)) if (rb.Pointer == k.In.Pointer && !piece) zone = z;
        if (zone != null)
        {
            var into = Unit((Vector3)k.In.worldCenterOfMass - p);
            var along = way - into * Dot(way, into);
            along = along.sqrMagnitude > 0.02f ? Unit(along) : Unit(Cross(into, MathF.Abs(into.y) < 0.8f ? Vector3.up : Vector3.right));
            try { SiteGash(k.B, zone, p + along * 0.03f, into, along, 0.08f + 0.05f * Rand(), 0.035f + 0.02f * Rand(), "a knife torn out by the magnet", now); } catch { }
        }
        HeadBlood(p, Unit(way + new Vector3(0f, 0.3f, 0f)), 0.4f, 12, now);
        GoreSound(GoreMix.Kind.Pull, p, 0.55f, 1.1f);
        try { k.In.AddForce(way * 1.2f, ForceMode.VelocityChange); } catch { }
        NoteBleeding(p);
        mgTornOutSL++;
        HpSay($"the magnet tore a knife out of body {k.Id}'s {(zone != null ? zone.name : "loose piece")}");
        k.Is = 1; k.V = way * 5f; k.At = now; k.Free = now + 0.35f; k.Aim = null; k.In = null;
    }
    // a knife into him, and there it stays
    private bool StickIn(Blade k, Collider c, Vector3 p, Vector3 way, float now)
    {
        if (c == null) return false;
        IntPtr own = OwnBody(), cp = c.Pointer;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - p).magnitude > 2.2f) continue;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (sh.Pointer != cp) continue;
                float deep = 0.05f + 0.03f * Rand();
                k.T.SetPositionAndRotation(p + way * (deep - 0.10f), Quaternion.LookRotation(way) * Quaternion.Euler(0f, 0f, 360f * Rand()));
                var pt = rb.transform;
                Quaternion inv = Quaternion.Inverse(pt.rotation);
                k.Lp = inv * (UnityEngine.Vector3)((Vector3)k.T.position - (Vector3)pt.position);
                k.Lr = inv * k.T.rotation;
                k.Is = 2; k.B = b; k.Id = b.Id; k.In = rb; k.OutAt = now + 1.6f + 3.5f * Rand();
                mgStuckSL++;
                string stab = "";
                if (!piece)
                {
                    try { SiteGash(b, z, p, way, Unit(Cross(way, MathF.Abs(way.y) < 0.8f ? Vector3.up : Vector3.right)), 0.03f, deep, "a flying knife", now); } catch { }
                    try { int r = b.Injuries.Stab(z, p, way, deep, deep, false, 1f, out float e, 0.006f, 0.002f); stab = $" (the game's stab {r}, {e:0.#})"; } catch (Exception e) { stab = $" (no stab: {e.Message})"; }
                }
                HeadBlood(p, Unit(way * -0.8f + new Vector3(0f, 0.4f, 0f)), 0.35f, 7, now);
                GoreSound(GoreMix.Kind.Hit, p, 0.5f, 1.15f);
                NoteBleeding(p);
                rb.AddForce(way * 0.35f, ForceMode.VelocityChange);
                HpSay($"a knife stuck in body {b.Id}'s {z.name}{stab}");
                return true;
            }
        }
        return false;
    }

    private string MagnetStatus()
    {
        if (!mgOk) return "MRI MISSING";
        int stuck = 0; foreach (var k in mgBlades) if (k.Is == 2) stuck++;
        string s = $"magnet {(mgSt?.Running == true ? "on" : "off")} at {mgK * 100f:0}% (things that flew {mgFlewSL}, in its room {mgIn.Count}, hauled {mgHauledSL} body-frames, surges {mgSurgesSL}, blows on somebody {mgBlowsSL}{(mgLast.Length > 0 ? ", last: " + mgLast : "")}, fastest {mgFastest:0.0} m/s; blades stuck in him {mgStuckSL}, now {stuck}, torn out again {mgTornOutSL})";
        mgSurgesSL = mgHauledSL = mgTornOutSL = 0;
        mgFlewSL = mgBlowsSL = mgStuckSL = 0; mgFastest = 0f;
        return s;
    }
}