using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (148) The pad of wet concrete in the building site's pit (FlowCore.Site.cs): 72 cm deep in its form. CARLs go through its surface (the player walks
/// on it): it drags on every part in it, so he sinks slowly, the surface giving way round what goes in and closing over it. Under with his head for
/// ~9 s he drowns in it, bubbles coming up. Concrete sticks to what comes out of it, and is flung about by what falls in. After ~55 s it has set: what
/// is under is held fast (a joint to the world that a hard enough pull still breaks). Blood on it is a stain of its own.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class WetMan { public RagdollBody B; public int Id; public float InAt, LastIn, HeadUnder, BubbleAt; public bool Drowned, Set; public int Held; }
    private sealed class WetPart { public Rigidbody Rb; public bool In, Set, Broke, Coated, Afloat; public float Deep; public ConfigurableJoint J; public int Look; }
    private sealed class WetCoat { public Gob G; public Transform T; public Vector3 Lp; public Quaternion Lr; }
    private readonly Dictionary<IntPtr, WetMan> wtMen = new();
    private readonly Dictionary<IntPtr, WetPart> wtParts = new();
    private readonly HashSet<IntPtr> wtThrough = new();
    private readonly List<WetCoat> wtCoats = new();
    private readonly List<IntPtr> wtGone = new();
    private bool wtOk, wtDirty;
    private Transform wtT;
    private Collider wtCol;
    private Vector3 wtMin, wtMax;
    private float wtHalf, wtPlopAt, wtMeshAt, wtLogs;
    private Mesh wtMesh;
    private Vector3[] wtV, wtN;
    private int[] wtNode;
    private const int WtN = 15;
    private readonly float[] wtBase = new float[WtN * WtN], wtDent = new float[WtN * WtN];
    private string wtMeshHow = "";
    private int wtPullSL, wtInSL, wtDrownedSL, wtDrownedAll, wtSetSL, wtBrokeSL, wtSunkSL;
    private const float WetSets = 55f, WetDrown = 9f, WetHold = 4200f;

    private string SetupWet(Transform t, Transform min, Transform max, Func<Transform, Collider> colOf)
    {
        if (t == null || min == null || max == null) return "wet concrete MISSING";
        Vector3 a = min.position, b = max.position;
        wtMin = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        wtMax = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        wtHalf = 0.5f * (wtMax.x - wtMin.x);
        wtT = t;
        wtCol = colOf(t);
        if (wtCol != null) { siteLoose.Add(wtCol.Pointer); siteStainOn[wtCol.Pointer] = t; stWetCol = wtCol.Pointer; }
        wtOk = true;
        try { ReadWetMesh(t); wtMeshHow = "its surface gives way"; }
        catch (Exception e) { wtMesh = null; wtMeshHow = $"its surface stays flat: {e.Message}"; }
        return $"wet concrete {wtMax.x - wtMin.x:0.0} x {wtMax.z - wtMin.z:0.0} m, {(wtMax.y - wtMin.y) * 100f:0} cm deep{(wtCol != null ? "" : " (its collider not found)")}, {wtMeshHow}";
    }

    private void DropWet()
    {
        foreach (var p in wtParts.Values) if (p.Afloat) { try { if (p.Rb != null && !p.Rb.WasCollected) p.Rb.useGravity = true; } catch { } }
        wtOk = false; wtT = null; wtCol = null; wtMesh = null; wtV = wtN = null; wtNode = null;
        wtMen.Clear(); wtParts.Clear(); wtThrough.Clear(); wtCoats.Clear();
        Array.Clear(wtDent, 0, wtDent.Length);
        wtDirty = false;
    }

    // ---------------------------------------------------------------- its surface: 15 x 15 points
    private void ReadWetMesh(Transform t)
    {
        MeshFilter mf = null;
        IntPtr go = t.gameObject.Pointer;
        var fs = Object.FindObjectsByType(Il2CppType.Of<MeshFilter>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; fs != null && i < fs.Length; i++)
        {
            if (fs[i] == null) continue;
            var f = new MeshFilter(fs[i].Pointer);
            if (f.gameObject.Pointer == go) { mf = f; break; }
        }
        if (mf == null) throw new InvalidOperationException("its mesh not found");
        var mesh = mf.mesh;                                       // (a copy of its own)
        var v = mesh.vertices;
        int n = v?.Length ?? 0;
        if (n < WtN * WtN) throw new InvalidOperationException($"its mesh has {n} points");
        wtV = new Vector3[n]; wtN = new Vector3[n]; wtNode = new int[n];
        Array.Clear(wtBase, 0, wtBase.Length);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = v[i];
            int a = Math.Clamp((int)MathF.Round((p.x + wtHalf) / (2f * wtHalf) * (WtN - 1)), 0, WtN - 1), b = Math.Clamp((int)MathF.Round((p.z + wtHalf) / (2f * wtHalf) * (WtN - 1)), 0, WtN - 1);
            wtV[i] = p;
            wtNode[i] = a * WtN + b;
            wtBase[a * WtN + b] = p.y;
        }
        mesh.MarkDynamic();
        wtMesh = mesh;
        ShowWet();
    }

    private void ShowWet()
    {
        if (wtMesh == null) return;
        float s = 2f * wtHalf / (WtN - 1);
        float H(int a, int b) { int i = Math.Clamp(a, 0, WtN - 1) * WtN + Math.Clamp(b, 0, WtN - 1); return wtBase[i] + wtDent[i]; }
        for (int i = 0; i < wtV.Length; i++)
        {
            int a = wtNode[i] / WtN, b = wtNode[i] % WtN;
            wtV[i].y = H(a, b);
            wtN[i] = Unit(new Vector3(-(H(a + 1, b) - H(a - 1, b)) / (2f * s), 1f, -(H(a, b + 1) - H(a, b - 1)) / (2f * s)));
        }
        wtMesh.vertices = wtV.Il();
        wtMesh.normals = wtN.Il();
    }

    // what its surface stands at there (world)
    private float WetTop(float x, float z)
    {
        if (!wtOk) return 0f;
        float u = Math.Clamp((x - wtMin.x) / (2f * wtHalf), 0f, 1f) * (WtN - 1), v = Math.Clamp((z - wtMin.z) / (2f * wtHalf), 0f, 1f) * (WtN - 1);
        int a = Math.Min((int)u, WtN - 2), b = Math.Min((int)v, WtN - 2);
        float fu = u - a, fv = v - b;
        float At(int i, int j) => wtBase[i * WtN + j] + wtDent[i * WtN + j];
        return wtMax.y + (At(a, b) * (1f - fv) + At(a, b + 1) * fv) * (1f - fu) + (At(a + 1, b) * (1f - fv) + At(a + 1, b + 1) * fv) * fu;
    }

    // it gives way under what goes in there, and stands up a little round it
    private void DentWet(Vector3 p, float r, float rate)
    {
        float s = 2f * wtHalf / (WtN - 1);
        for (int a = 1; a < WtN - 1; a++)
            for (int b = 1; b < WtN - 1; b++)
            {
                float dx = wtMin.x + a * s - p.x, dz = wtMin.z + b * s - p.z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > r * 3.2f) continue;
                float g = MathF.Exp(-(d / r) * (d / r)), o = (d - 1.8f * r) / (0.6f * r), ring = MathF.Exp(-o * o);
                float want = -0.045f * g + 0.014f * ring, w = Math.Min(1f, (g + ring) * rate);
                ref float at = ref wtDent[a * WtN + b];
                at += (want - at) * w;
            }
        wtDirty = true;
    }

    // ======================================================================== each frame
    private void StepWet(float dt, float now)
    {
        if (!wtOk) return;
        float top = wtMax.y;
        int frame = Time.frameCount;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null) continue;
            Vector3 cp = ch.transform.position;
            wtMen.TryGetValue(b.Pointer, out var man);
            if (man == null && (cp.x < wtMin.x - 1.5f || cp.x > wtMax.x + 1.5f || cp.z < wtMin.z - 1.5f || cp.z > wtMax.z + 1.5f || cp.y < wtMin.y - 0.5f || cp.y > top + 5f)) continue;
            var parts = b.Parts;
            int inside = 0;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                WetOne(b, z, z.Body, z.Shape, ref man, ref inside, dt, now, frame);
                int k = 0;
                for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) WetOne(b, z, q.Body, q.Shape, ref man, ref inside, dt, now, frame);
            }
            if (man == null) continue;
            if (inside > 0) man.LastIn = now;
            else if (now - man.LastIn > 4f) { wtMen.Remove(b.Pointer); continue; }
            if (inside >= 3 && !man.Set) PullUnder(man, dt, now);
            Drowning(man, dt, now);
            if (inside > 0 && !man.Set && now - man.InAt > WetSets)
            {
                man.Set = true;
                wtSetSL++;
                if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the concrete has SET round body {man.Id}: {inside} parts of him in it");
            }
        }
        // (deleted meanwhile)
        if (wtMen.Count > 0)
        {
            wtGone.Clear();
            foreach (var kv in wtMen) if (kv.Value.B == null || kv.Value.B.WasCollected || now - kv.Value.LastIn > 5f) wtGone.Add(kv.Key);
            foreach (var k in wtGone) wtMen.Remove(k);
        }
        if (wtParts.Count > 0 && frame % 120 == 0)
        {
            wtGone.Clear();
            foreach (var kv in wtParts) if (kv.Value.Look < frame - 200) wtGone.Add(kv.Key);
            foreach (var k in wtGone)
            {
                var p = wtParts[k];
                if (p.Afloat) { try { if (p.Rb != null && !p.Rb.WasCollected) p.Rb.useGravity = true; } catch { } }
                wtParts.Remove(k);
            }
        }
        if (wtThrough.Count > 600 || frame % 2000 == 0) wtThrough.Clear();      // (a cut makes new colliders where old ones were: told again)
        StepCoats(now);
        // it closes over again
        bool any = false;
        float ease = MathF.Exp(-dt / 14f);
        for (int i = 0; i < wtDent.Length; i++) { if (MathF.Abs(wtDent[i]) < 1e-4f) { wtDent[i] = 0f; continue; } wtDent[i] *= ease; any = true; }
        wtDirty |= any;
        if (wtDirty && now >= wtMeshAt && wtMesh != null)
        {
            wtMeshAt = now + 0.09f;
            wtDirty = false;
            try { ShowWet(); } catch { wtMesh = null; }
        }
    }

    private void WetOne(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, ref WetMan man, ref int inside, float dt, float now, int frame)
    {
        if (rb == null || !rb.detectCollisions) return;
        // he goes through its surface (the player doesn't)
        if (sh != null && wtCol != null && wtThrough.Add(sh.Pointer)) { try { Physics.IgnoreCollision(sh, wtCol, true); } catch { } }
        Vector3 c = rb.worldCenterOfMass;
        var region = RegionOf(z);
        bool whole = z.Body != null && z.Body.Pointer == rb.Pointer;
        float r = Trunkish(region) ? 0.115f : region == BodyRegion.Head ? 0.09f : region == BodyRegion.Thigh ? 0.07f : 0.045f;
        bool over = c.x > wtMin.x - 0.03f && c.x < wtMax.x + 0.03f && c.z > wtMin.z - 0.03f && c.z < wtMax.z + 0.03f;
        float top = over ? WetTop(c.x, c.z) : wtMax.y;
        float sub = over && c.y > wtMin.y - 0.4f ? Math.Clamp((top - (c.y - r)) / (2f * r), 0f, 1f) : 0f;
        wtParts.TryGetValue(rb.Pointer, out var p);
        if (sub <= 0f && p == null) return;
        if (p == null) wtParts[rb.Pointer] = p = new WetPart { Rb = rb };
        p.Look = frame;
        Vector3 v = rb.linearVelocity;
        if (!p.In)
        {
            if (sub < 0.2f) return;
            p.In = true; p.Deep = sub; p.Coated = false;
            float speed = Math.Max(0f, -v.y);
            if (man == null)
            {
                int id = 0; try { id = b.Id; } catch { }
                wtMen[b.Pointer] = man = new WetMan { B = b, Id = id, InAt = now, LastIn = now };
                wtInSL++;
                if (Settings.DebugLog.Value && wtLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {id} INTO THE WET CONCRETE ({z.name} first, {speed:0.0} m/s)");
            }
            if (speed > 0.5f && now >= wtPlopAt)
            {
                wtPlopAt = now + 0.09f;
                var at = new Vector3(c.x, top + 0.01f, c.z);
                HazSound(HazardSound.Plop, at, Math.Clamp(0.25f + 0.09f * speed, 0.25f, 0.9f), 24f, Trunkish(region) ? 0.85f : 1.1f);
                int n = (int)Math.Clamp(speed * (Trunkish(region) ? 2.2f : 1.1f), 1f, 12f);
                for (int i = 0; i < n; i++)
                {
                    float a = 6.2832f * Rand();
                    var d = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                    ThrowGob("Gob", rng.Next(3), at + d * (r * 0.9f) + new Vector3(0f, 0.02f, 0f), d * (0.4f + 0.35f * speed * Rand()) + new Vector3(0f, 0.8f + 0.42f * speed * Rand(), 0f), now);
                }
                DentWet(c, r * 1.9f, Math.Clamp(speed * 0.18f, 0.2f, 0.9f));
            }
        }
        p.Deep = Math.Max(p.Deep, sub);
        // out of it again: what sticks to him comes with him
        if (sub <= 0.02f)
        {
            p.In = false;
            if (p.Afloat) { p.Afloat = false; rb.useGravity = true; }
            if (p.Deep > 0.45f && !p.Coated) { p.Coated = true; CoatPart(b, z, rb, c, Trunkish(region) ? 5 : 3, now); if (now >= wtPlopAt) { wtPlopAt = now + 0.2f; HazSound(HazardSound.Plop, c, 0.35f, 16f, 1.25f); } }
            return;
        }
        inside++;
        // set: held where it lies
        if (p.Set)
        {
            bool held = p.J != null && !p.J.WasCollected;
            if (held) { try { held = p.J.connectedBody == null && p.J.breakForce > 0f; } catch { held = false; } }
            if (held) return;
            p.Set = false; p.Broke = true; p.J = null;
            wtBrokeSL++;
            HazSound(HazardSound.BlockKnock, c, 0.5f, 20f, 0.75f);
            for (int i = 0; i < 4; i++) ThrowGob("Gob", rng.Next(3), new Vector3(c.x, top + 0.02f, c.z), RandomDir() * 0.8f + new Vector3(0f, 1.2f, 0f), now);
        }
        if (man != null && man.Set && !p.Set && !p.Broke && sub > 0.55f)
        {
            try
            {
                var j = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
                j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
                j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
                j.breakForce = WetHold; j.breakTorque = WetHold;
                p.J = j; p.Set = true;
                man.Held++;
                return;
            }
            catch { p.Broke = true; }
        }
        // it drags on him; he goes down in it slower and slower
        float age = man != null ? now - man.InAt : 0f;
        bool bottom = c.y - r < wtMin.y + 0.025f;
        float sink = bottom || (man != null && man.Set) ? 0f : 0.035f * MathF.Exp(-age / 40f) * (p.Broke ? 0f : 1f);
        float f = 1f - MathF.Exp(-(6f + 22f * sub) * sub * dt);
        var to = new Vector3(0f, -sink, 0f);
        // (deep in it, it carries him: his weight off, not given back a bit a frame, which let him sink faster or slower with the frame rate)
        bool afloat = sub > 0.62f;
        if (afloat != p.Afloat) { p.Afloat = afloat; rb.useGravity = !afloat; }
        rb.linearVelocity = v + (to - v) * f + new Vector3(0f, afloat ? 0f : 9.81f * dt * sub * 1.6f, 0f);
        rb.angularVelocity = (Vector3)rb.angularVelocity * MathF.Exp(-6f * sub * dt);
        if (sink > 0.004f) rb.WakeUp();
        if (sub < 0.98f) DentWet(c, r * 1.7f, 1f - MathF.Exp(-2.2f * dt));
        if (whole && sub > 0.98f) wtSunkSL++;
    }

    // (149) Owner: "he doesnt seem to drown, his head never fully goes under". It is 72 cm deep: who went in upright came to sit on its bottom with his
    // head out. Two seconds after he is in, it draws his head and chest down (his body folds over, away from the edge) till they are well under it
    private void PullUnder(WetMan m, float dt, float now)
    {
        if (now - m.InAt < 2f) return;
        var hb = m.B.Head?.Body;
        var cb = m.B.Chest?.Body;
        var pb = m.B.Pelvis;
        if (hb == null || cb == null || pb == null || hb.WasCollected || cb.WasCollected || pb.WasCollected || !hb.detectCollisions || !cb.detectCollisions) return;
        Vector3 h = hb.worldCenterOfMass, c = cb.worldCenterOfMass, p = pb.worldCenterOfMass;
        float top = wtMax.y;
        if (h.x < wtMin.x + 0.02f || h.x > wtMax.x - 0.02f || h.z < wtMin.z + 0.02f || h.z > wtMax.z - 0.02f || h.y > top + 1.1f) return;
        float headTo = Math.Max(top - 0.18f, wtMin.y + 0.11f), chestTo = Math.Max(top - 0.24f, wtMin.y + 0.13f);
        bool head = h.y > headTo, chest = c.y > chestTo;
        if (!head && !chest) return;
        // which way he folds: the way he leans already, but towards the middle where the edge is near
        var lean = new Vector3(h.x - p.x, 0f, h.z - p.z);
        var mid = new Vector3(0.5f * (wtMin.x + wtMax.x) - h.x, 0f, 0.5f * (wtMin.z + wtMax.z) - h.z);
        float lm = lean.magnitude, mm = mid.magnitude;
        var to = (lm > 0.04f ? lean * (1f / lm) : new Vector3(MathF.Cos(m.Id * 2.4f), 0f, MathF.Sin(m.Id * 2.4f))) + (mm > 0.05f ? mid * (Math.Clamp(mm / Math.Max(wtHalf, 0.1f), 0f, 1f) * 1.6f / mm) : default);
        to = Unit(new Vector3(to.x, 0f, to.z));
        float upright = Math.Clamp((c.y - p.y) / 0.25f, 0f, 1f), k = 1f - MathF.Exp(-9f * dt);
        void Pull(Rigidbody rb, float down, float side)
        {
            Vector3 v = rb.linearVelocity;
            var want = new Vector3(to.x * side, -down, to.z * side);
            rb.linearVelocity = v + (want - v) * k;
            rb.WakeUp();
        }
        if (chest) Pull(cb, 0.16f, 0.30f * upright);
        if (head) Pull(hb, 0.20f, 0.38f * upright);
        wtPullSL++;
    }

    private void Drowning(WetMan m, float dt, float now)
    {
        try
        {
            var head = m.B.Head;
            if (m.Drowned || head?.Body == null || m.B.Dead) return;
            Vector3 h = head.Body.worldCenterOfMass;
            bool under = h.x > wtMin.x && h.x < wtMax.x && h.z > wtMin.z && h.z < wtMax.z && h.y < wtMax.y - 0.045f && h.y > wtMin.y - 0.3f;      // (149: under its level; the dent he lies in himself counted as its surface, so his head was never under)
            m.HeadUnder = Math.Max(0f, m.HeadUnder + (under ? dt : -2f * dt));
            if (!under) return;
            if (now >= m.BubbleAt)
            {
                m.BubbleAt = now + 0.35f + 0.6f * Rand();
                var at = new Vector3(h.x + 0.06f * (Rand() - 0.5f), WetTop(h.x, h.z) + 0.01f, h.z + 0.06f * (Rand() - 0.5f));
                HazSound(HazardSound.Plop, at, 0.22f, 12f, 1.35f + 0.4f * Rand());
                ThrowGob("Gob", 0, at, new Vector3((Rand() - 0.5f) * 0.3f, 0.7f + 0.5f * Rand(), (Rand() - 0.5f) * 0.3f), now);
                DentWet(at, 0.10f, 0.35f);
            }
            if (m.HeadUnder < WetDrown) return;
            m.Drowned = true;
            wtDrownedSL++; wtDrownedAll++;
            m.B.Kill();
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {m.Id} DROWNED in the wet concrete ({now - m.InAt:0} s after he went in)");
        }
        catch { }
    }

    // ---------------------------------------------------------------- lumps of it sticking to him
    private void CoatPart(RagdollBody b, HitZone z, Rigidbody rb, Vector3 c, int count, float now)
    {
        try
        {
            var tissue = HumanoidTissue.Of(b);
            if (tissue == null || z.Body == null || z.Body.Pointer != rb.Pointer) return;
            for (int i = 0; i < count; i++)
            {
                var d = RandomDir();
                if (!SkinHit(tissue, z, c, d * -1f, 0.34f, 0f, out Vector3 ru, out _)) continue;
                Vector3 p = HumanoidTissue.FromRest60(z, ru);
                if (!IsFiniteV(p) || (p - c).magnitude > 0.35f) continue;
                while (wtCoats.Count >= 48) { GobAway(wtCoats[0].G); wtCoats.RemoveAt(0); }
                string kind = $"Gob {rng.Next(3)}";
                var q = Quaternion.Euler(360f * Rand(), 360f * Rand(), 360f * Rand());
                var go = GobPart(kind, p, q);
                if (go == null) return;
                var t = rb.transform;
                wtCoats.Add(new WetCoat { G = new Gob { Go = go, Kind = kind, Until = now + 25f + 50f * Rand() }, T = t, Lp = t.InverseTransformPoint(p - d * 0.006f), Lr = Quaternion.Inverse(t.rotation) * q });
            }
        }
        catch { }
    }

    private void StepCoats(float now)
    {
        for (int i = wtCoats.Count - 1; i >= 0; i--)
        {
            var q = wtCoats[i];
            if (q.G.Go == null || q.G.Go.WasCollected) { wtCoats.RemoveAt(i); continue; }
            if (q.T == null || q.T.WasCollected || now > q.G.Until)
            {
                GobAway(q.G);
                if (q.T != null && !q.T.WasCollected) ThrowGob("Gob", q.G.Kind[^1] - '0', q.G.Go.transform.position, default, now);      // (it drops off)
                wtCoats.RemoveAt(i);
                continue;
            }
            q.G.Go.transform.SetPositionAndRotation(q.T.TransformPoint(q.Lp), q.T.rotation * q.Lr);
        }
    }

    private string WetStatus()
    {
        if (!wtOk) return "wet concrete MISSING";
        int held = 0;
        foreach (var p in wtParts.Values) if (p.Set) held++;
        string s = $"wet concrete ({wtMeshHow}): bodies gone in {wtInSL} (in it now {wtMen.Count}), under in it {wtSunkSL} part-frames, drawn under {wtPullSL} frames, drowned {wtDrownedSL} (in all {wtDrownedAll}), set round {wtSetSL}, parts held fast now {held} (broken loose {wtBrokeSL}), lumps stuck on them {wtCoats.Count}";
        wtPullSL = wtInSL = wtSunkSL = wtDrownedSL = wtSetSL = wtBrokeSL = 0;
        return s;
    }
}
