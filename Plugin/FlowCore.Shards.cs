using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (184, owner: "our glass doesn't have any physics yet, it just shatters into nothing") Broken panes of our maps' glass: the game hides the pane and throws a puff of
/// splinters; we add the pane itself in pieces (GlassCracks.cs), each a thing with a Rigidbody: thrown the way it was hit, falling, landing with a tinkle, kicked
/// about by the player's feet and by CARLs, some teeth left standing in the frame. They lie on layer 2: rounds and blood go through them. At most ShardsMost move at
/// once: the oldest pane's pieces are then made one still mesh where they lie. What hangs in a pane ("Glass sign N" in the map) comes down with it, neon goes out.
/// </summary>
internal sealed partial class FlowCore
{
    private const int ShardsMost = 190;
    private sealed class Shard { public GameObject Go; public Transform T; public Rigidbody Rb; public float Speed; public int Tinks; public V3[] V, N; public V2[] Uv; public int[] F, E; }
    private sealed class Shards { public int Pane; public List<Shard> All = new(); public GameObject Teeth, Still; public Mesh TeethMesh, StillMesh; public List<Mesh> Meshes = new(); public float At; }
    private sealed class PaneSign { public Transform T; public MeshRenderer Mr; public bool Neon; public Rigidbody Rb; public float FellAt = -1f, Speed, OutAt; public bool Out; public int Tinks; }
    private readonly List<Shards> shardSets = new();
    private readonly List<PaneSign> paneSigns = new();
    private readonly List<(int Pane, Vector3 Way, float Hard, Vector2 Hit)> paneFalls = new();
    private readonly List<(Vector3 P, Vector3 D, float At)> glassLines = new();
    private Material shardFace, shardEdge;
    private MaterialPropertyBlock signBlock;
    private Vector3 shardEye; private float shardTinkAt;
    private bool shardsBroken;
    private int panesFellSL, shardsMadeSL, shardsKickedSL, shardSetsStilled, signsFell, shardLogs;
    internal static int GlassBreakHook, GlassHitHook;
    // (187, owner: "Glass takes too many shots to break, either it could partially break, or just break in 1-2 shots") The game adds up a dose a pane and breaks it past what
    // it can take (3-8 rounds for a shop window): the first round leaves its cracks and all that is left is one more of the same; about half give way at once
    private static int paneHitsSL, paneEasedSL;
    internal static void NotePaneHit(Glass1081.Pane p, UnityEngine.Vector3 way, float dose)
    {
        if (!Settings.GlassBreaksFast.Value || !(dose > 0f)) return;
        paneHitsSL++;
        if (p.Broken) return;
        if (p.Dose > dose * 1.2f || (self != null && self.Rand() < 0.45f)) { paneEasedSL++; Glass1081.Break(p, true, way); return; }
        if (p.Tough > dose * 1.8f) { p.Tough = dose * 1.8f; paneEasedSL++; }
    }
    private static readonly Dictionary<IntPtr, (Vector3 Way, float At)> paneWays = new();

    // the game breaks a pane (any): which way
    internal static void NotePaneBreak(IntPtr pane, UnityEngine.Vector3 way) { if (paneWays.Count > 200) paneWays.Clear(); paneWays[pane] = (way, Time.time); }

    // the material of the glass itself; what hangs in the panes
    private void FindShardLooks(List<Transform> signs)
    {
        DropShards();
        shardsBroken = false;
        try
        {
            var want = new Dictionary<IntPtr, PaneSign>();
            foreach (var t in signs) { var g = new PaneSign { T = t, Neon = (t.name ?? "").EndsWith("neon") }; paneSigns.Add(g); want[t.gameObject.Pointer] = g; }
            IntPtr wp = winGlassGo != null ? winGlassGo.Pointer : IntPtr.Zero, cp = coolGlassGo != null ? coolGlassGo.Pointer : IntPtr.Zero;
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            Material m = null;
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var r = new MeshRenderer(all[i].Pointer);
                IntPtr g = r.gameObject.Pointer;
                if (g == wp || g == cp && m == null) m = r.sharedMaterial;
                else if (want.TryGetValue(g, out var s)) s.Mr = r;
            }
            if (m == null) { shardsBroken = true; return; }
            shardFace = m;
            shardEdge = new Material(m) { hideFlags = HideFlags.HideAndDontSave };
            shardEdge.SetColor(Id("_Color"), new Color(0.34f, 0.58f, 0.50f, 0.62f));
            shardEdge.SetFloat(Id("_SmudgeK"), 0f);
        }
        catch (Exception e) { shardsBroken = true; Plugin.L.LogWarning($"Sanguine: broken glass stays the game's own: {e.Message}"); }
    }

    private void DropShards()
    {
        foreach (var s in shardSets) DropSet(s);
        shardSets.Clear(); paneSigns.Clear(); paneFalls.Clear(); glassLines.Clear(); paneWays.Clear();
        if (shardEdge != null && !shardEdge.WasCollected) { try { Object.Destroy(shardEdge); } catch { } }
        shardEdge = null; shardFace = null;
    }
    private static void DropSet(Shards s)
    {
        void Off(Object o) { try { if (o != null && !o.WasCollected) Object.Destroy(o); } catch { } }
        foreach (var q in s.All) Off(q.Go);
        Off(s.Teeth); Off(s.Still); Off(s.TeethMesh); Off(s.StillMesh);
        foreach (var m in s.Meshes) Off(m);
        s.All.Clear(); s.Meshes.Clear();
    }

    private void StepShards(float dt, float now)
    {
        if (shardsBroken || paneGeo.Count == 0) return;
        try
        {
            for (int i = glassLines.Count - 1; i >= 0; i--) if (now - glassLines[i].At > 0.35f) glassLines.RemoveAt(i);
            for (int k = 0; k < paneGeo.Count; k++)
            {
                var g = paneGeo[k];
                bool broken = g.P.Broken;
                if (broken == g.Was) continue;
                g.Was = broken;
                if (!broken) { for (int i = shardSets.Count - 1; i >= 0; i--) if (shardSets[i].Pane == k) { DropSet(shardSets[i]); shardSets.RemoveAt(i); } continue; }      // (mended)
                // which way, how hard, where
                Vector3 way = default; float hard = 1.1f;
                if (paneWays.TryGetValue(g.P.Pointer, out var w) && now - w.At < 0.5f && w.Way.sqrMagnitude > 1e-4f) { way = Unit(w.Way); hard = Math.Clamp(w.Way.magnitude, 1f, 1.4f); }
                var hit = new Vector2((Rand() - 0.5f) * g.HU, (Rand() - 0.5f) * g.HV);
                bool Into(Vector3 p) { var d = p - g.C; if (MathF.Abs(Dot(d, g.U)) > g.HU || MathF.Abs(Dot(d, g.V)) > g.HV || MathF.Abs(Dot(d, g.N)) > 0.12f) return false; hit = new Vector2(Dot(d, g.U), Dot(d, g.V)); return true; }
                bool shot = false;
                foreach (var l in glassLines)
                {
                    float dn = Dot(l.D, g.N); if (MathF.Abs(dn) < 1e-3f) continue;
                    float t = Dot(g.C - l.P, g.N) / dn;
                    if (t > 0f && t < 200f && Into(l.P + l.D * t)) { shot = true; if (way.sqrMagnitude < 0.5f) way = l.D; break; }
                }
                if (!shot) try { Into((Vector3)Glass1081.LastAt); } catch { }
                foreach (var b in shardBlasts) if (now - b.At < 0.5f && (b.P - g.C).magnitude < 14f) { way = Unit(g.C - b.P); hard = Math.Clamp(26f / (2f + (b.P - g.C).magnitude), 2.5f, 8f); }
                if (now - g.BrokeAt < 0.3f) hard = Math.Max(hard, 2.6f);            // (somebody thrown through it)
                if (way.sqrMagnitude < 0.5f) way = g.N * (Rand() < 0.5f ? 1f : -1f);
                paneFalls.Add((k, way, hard, hit));
                foreach (var s in paneSigns)
                    if (s.FellAt < 0f && s.T != null && !s.T.WasCollected) { var d = (Vector3)s.T.position - g.C; if (MathF.Abs(Dot(d, g.U)) < g.HU && MathF.Abs(Dot(d, g.V)) < g.HV && MathF.Abs(Dot(d, g.N)) < 0.2f) SignFalls(s, way, hard, now); }
            }
            shardBlasts.RemoveAll(b => now - b.At > 0.6f);
            // two panes a frame, the more at once the fewer pieces each
            int each = Math.Clamp(170 / Math.Max(1, paneFalls.Count), 12, 46);
            for (int i = 0; i < 2 && paneFalls.Count > 0; i++) { var f = paneFalls[0]; paneFalls.RemoveAt(0); PaneFalls(f.Pane, f.Way, f.Hard, f.Hit, each, now); }
            MoveShards(dt, now);
            StepSigns(now);
        }
        catch (Exception e) { shardsBroken = true; Plugin.L.LogWarning($"Sanguine: broken glass switched off: {e}"); }
    }
    private readonly List<(Vector3 P, float At)> shardBlasts = new();

    private int ShardTouch()
    {
        int m = SurfacesMask();
        try { if (BloodDroplets.BodyLayer >= 0) m |= 1 << BloodDroplets.BodyLayer; } catch { }
        return m & ~(1 << 2);
    }
    private static int ShardSkip()
    {
        int m = 1 << 2;                                        // (not one another: they begin side by side)
        try { if (BloodDroplets.PlayerLayer > 0) m |= 1 << BloodDroplets.PlayerLayer; } catch { }
        return m;
    }

    private void PaneFalls(int pane, Vector3 way, float hard, Vector2 hit, int want, float now)
    {
        var g = paneGeo[pane];
        want = Math.Min(want, 12 + (int)(g.HU * g.HV * 4f * 16f));
        var bits = GlassCracks.Break(g.HU, g.HV, hit, want, new System.Random(rng.Next()));
        var set = new Shards { Pane = pane, At = now };
        shardSets.Add(set);
        int touch = ShardTouch(), skip = ShardSkip();
        const float thick = 0.006f;
        List<V3> tv = new(), tn = new(); List<V2> tu = new(); List<int> tf = new(), te = new();
        foreach (var b in bits)
        {
            Vector3 at = g.C + g.U * b.C.x + g.V * b.C.y;
            if (b.Frame)
            {
                int o = tv.Count;
                GlassCracks.Slab(b, thick, 0f, tv, tn, tu, tf, te, out _);
                for (int i = o; i < tv.Count; i++) { var q = tv[i]; tv[i] = g.U * (q.x + b.C.x) + g.V * (q.y + b.C.y) + g.N * q.z; q = tn[i]; tn[i] = g.U * q.x + g.V * q.y + g.N * q.z; }
                continue;
            }
            List<V3> v = new(), n = new(); List<V2> uv = new(); List<int> f = new(), e = new();
            float an = GlassCracks.Along(b);
            GlassCracks.Slab(b, thick, an, v, n, uv, f, e, out V3 half);
            var s = new Shard { V = v.ToArray(), N = n.ToArray(), Uv = uv.ToArray(), F = f.ToArray(), E = e.ToArray() };
            var mesh = ShardMesh(s.V, s.N, s.Uv, s.F, s.E);
            set.Meshes.Add(mesh);
            Vector3 x = g.U * MathF.Cos(an) + g.V * MathF.Sin(an), y = g.V * MathF.Cos(an) - g.U * MathF.Sin(an);
            s.Go = ShardGo("CarlFlowShard", mesh, at, Quaternion.LookRotation(Cross(x, y), y));
            s.T = s.Go.transform;
            var bc = new BoxCollider(s.Go.AddComponent(Il2CppType.Of<BoxCollider>()).Pointer);
            bc.size = new Vector3(Math.Max(0.012f, half.x * 1.7f), Math.Max(0.012f, half.y * 1.7f), 0.013f);
            bc.excludeLayers = skip; bc.includeLayers = touch;
            var rb = new Rigidbody(s.Go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            rb.mass = Math.Clamp(b.Area * thick * 2500f, 0.004f, 1.2f);
            rb.maxDepenetrationVelocity = 0.8f;
            rb.angularDamping = 0.4f; rb.linearDamping = 0.06f;
            if (half.x > 0.05f) rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // close to the hit thrown on, the rest mostly just comes down
            float near = MathF.Exp(-(b.C - hit).magnitude * 3.2f), push = hard > 2f ? hard * (0.55f + 0.5f * Rand()) : hard * (0.18f + 2.6f * near) * (0.6f + 0.8f * Rand());
            var side = g.U * (b.C.x - hit.x) + g.V * (b.C.y - hit.y);
            rb.linearVelocity = way * push + side * (0.5f + hard * 0.35f) * Rand() + RandomDir() * 0.25f;
            rb.angularVelocity = (Vector3)(RandomDir() * (0.6f + hard * 1.1f + 5f * near));
            s.Rb = rb;
            set.All.Add(s);
            shardsMadeSL++;
        }
        if (tv.Count > 0) { set.TeethMesh = ShardMesh(tv.ToArray(), tn.ToArray(), tu.ToArray(), tf.ToArray(), te.ToArray()); set.Teeth = ShardGo("CarlFlowShard teeth", set.TeethMesh, g.C, Quaternion.identity); }
        panesFellSL++;
        if (Settings.DebugLog.Value && shardLogs++ < 30) Plugin.L.LogInfo($"Sanguine: a pane {g.HU * 200f:0} x {g.HV * 200f:0} cm came apart: {set.All.Count} pieces, {bits.Count - set.All.Count} teeth in its frame, thrown at {hard:0.0}");
        // too many moving: the oldest ones lie still for good
        int all = 0; foreach (var q in shardSets) all += q.All.Count;
        for (int i = 0; i < shardSets.Count - 1 && all > ShardsMost; i++) { all -= shardSets[i].All.Count; StillNow(shardSets[i]); }
        while (shardSets.Count > 40) { DropSet(shardSets[0]); shardSets.RemoveAt(0); }
    }

    private static Mesh ShardMesh(V3[] v, V3[] n, V2[] uv, int[] f, int[] e)
    {
        var m = new Mesh { name = "CarlFlowShard", hideFlags = HideFlags.HideAndDontSave };
        if (v.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.vertices = v.Il(); m.normals = n.Il(); m.uv = uv.Il();
        m.subMeshCount = 2;
        m.SetTriangles(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(f), 0);
        m.SetTriangles(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(e), 1);
        m.RecalculateBounds();
        return m;
    }
    private GameObject ShardGo(string name, Mesh m, Vector3 at, Quaternion q)
    {
        var go = new GameObject(name) { layer = 2 };
        if (hazRoot != null) go.transform.SetParent(hazRoot, false);
        go.transform.position = at; go.transform.rotation = q;
        new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer).sharedMesh = m;
        var r = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        r.sharedMaterials = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(new[] { shardFace, shardEdge });
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        return go;
    }

    private void StillNow(Shards s)
    {
        if (s.All.Count == 0) return;
        Vector3 mid = paneGeo[s.Pane].C;
        List<V3> v = new(), n = new(); List<V2> uv = new(); List<int> f = new(), e = new();
        foreach (var q in s.All)
        {
            if (q.T == null || q.T.WasCollected) continue;
            Vector3 o = q.T.position, x = q.T.right, y = q.T.up, z = q.T.forward; int b = v.Count;
            if ((o - mid).sqrMagnitude > 900f) continue;
            for (int i = 0; i < q.V.Length; i++) { v.Add(o + x * q.V[i].x + y * q.V[i].y + z * q.V[i].z - mid); n.Add(x * q.N[i].x + y * q.N[i].y + z * q.N[i].z); uv.Add(q.Uv[i]); }
            foreach (int t in q.F) f.Add(b + t);
            foreach (int t in q.E) e.Add(b + t);
        }
        foreach (var q in s.All) try { Object.Destroy(q.Go); } catch { }
        foreach (var m in s.Meshes) try { Object.Destroy(m); } catch { }
        s.All.Clear(); s.Meshes.Clear();
        if (v.Count > 0) { s.StillMesh = ShardMesh(v.ToArray(), n.ToArray(), uv.ToArray(), f.ToArray(), e.ToArray()); s.Still = ShardGo("CarlFlowShard still", s.StillMesh, mid, Quaternion.identity); }
        shardSetsStilled++;
    }

    // they land with a tinkle; feet kick them along
    private void MoveShards(float dt, float now)
    {
        if (shardSets.Count == 0) return;
        Vector3 eye = viewCam != null && !viewCam.WasCollected ? (Vector3)viewCam.transform.position : shardEye;
        Vector3 go = dt > 1e-4f ? (eye - shardEye) / dt : default; shardEye = eye; go.y = 0f;
        float walk = go.magnitude; if (walk > 12f) walk = 0f;
        foreach (var s in shardSets)
        {
            bool fresh = now - s.At < 5f, near = walk > 0.5f && (paneGeo[s.Pane].C - eye).sqrMagnitude < 144f;
            if (!fresh && !near) continue;
            foreach (var q in s.All)
            {
                if (q.Rb == null || q.Rb.WasCollected) continue;
                if (fresh)
                {
                    float sp = ((Vector3)q.Rb.linearVelocity).magnitude;
                    if (q.Speed - sp > 1.3f && q.Tinks < 2 && now >= shardTinkAt && now - s.At > 0.12f) { q.Tinks++; shardTinkAt = now + 0.03f + 0.05f * Rand(); HazSound(HazardSound.Clink, q.T.position, Math.Clamp(0.10f + q.Speed * 0.035f, 0.1f, 0.34f), 16f, 0.8f + 0.55f * Rand()); }
                    q.Speed = sp;
                }
                if (near)
                {
                    Vector3 d = (Vector3)q.T.position - eye;
                    if (d.y > -0.9f || d.y < -2.3f || d.x * d.x + d.z * d.z > 0.10f || ((Vector3)q.Rb.linearVelocity).sqrMagnitude > 0.5f) continue;
                    q.Rb.AddForce(go * (0.45f + 0.5f * Rand()) + new Vector3((Rand() - 0.5f) * 0.8f, 0.5f + 0.6f * Rand(), (Rand() - 0.5f) * 0.8f), ForceMode.VelocityChange);
                    q.Rb.AddTorque(RandomDir() * (3f + 4f * Rand()), ForceMode.VelocityChange);
                    shardsKickedSL++;
                    if (now >= shardTinkAt) { shardTinkAt = now + 0.06f; HazSound(HazardSound.Clink, q.T.position, 0.10f + 0.06f * Rand(), 10f, 0.9f + 0.5f * Rand()); }
                }
            }
        }
    }

    // ---- what hung in the pane ----
    private void SignFalls(PaneSign s, Vector3 way, float hard, float now)
    {
        s.FellAt = now; s.OutAt = now + 0.5f + 0.9f * Rand(); signsFell++;
        try
        {
            Vector3 half = s.Mr != null ? (Vector3)s.Mr.bounds.extents : new Vector3(0.45f, 0.25f, 0.01f);
            var go = s.T.gameObject; go.layer = 2;
            var bc = new BoxCollider(go.AddComponent(Il2CppType.Of<BoxCollider>()).Pointer);
            bc.size = new Vector3(Math.Max(0.02f, half.x * 1.8f), Math.Max(0.02f, half.y * 1.8f), Math.Max(0.02f, half.z * 1.8f));
            bc.excludeLayers = ShardSkip(); bc.includeLayers = ShardTouch();
            s.Rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            s.Rb.mass = s.Neon ? 2f : 0.2f;
            s.Rb.linearDamping = s.Neon ? 0.05f : 1.6f;
            s.Rb.linearVelocity = way * Math.Min(hard, 4f) * 0.5f + new Vector3(0f, 0.2f, 0f);
            s.Rb.angularVelocity = (Vector3)(RandomDir() * 1.8f);
        }
        catch (Exception e) { s.Rb = null; try { s.T.gameObject.SetActive(false); } catch { } Plugin.L.LogWarning($"Sanguine: a sign in a window just goes with it: {e.Message}"); }
    }
    private void StepSigns(float now)
    {
        foreach (var s in paneSigns)
        {
            if (s.FellAt < 0f || s.Rb == null || s.Rb.WasCollected || now - s.FellAt > 8f) continue;
            float sp = ((Vector3)s.Rb.linearVelocity).magnitude;
            bool struck = s.Speed - sp > 1.2f && now - s.FellAt > 0.15f; s.Speed = sp;
            if (struck && s.Tinks++ < 2) HazSound(s.Neon ? HazardSound.Clank : HazardSound.Plop, s.T.position, s.Neon ? 0.22f : 0.08f, 16f, s.Neon ? 1.5f : 1.4f);
            if (!s.Neon || s.Out || s.Mr == null) continue;
            signBlock ??= new MaterialPropertyBlock();
            bool last = struck || now >= s.OutAt;
            float k = last ? 0.02f : Rand() < 0.4f ? 0.1f : 1f;
            var c = s.Mr.sharedMaterial.GetColor(Id("_EmissionColor"));
            signBlock.SetColor(Id("_EmissionColor"), new Color(c.r * k, c.g * k, c.b * k, c.a));
            s.Mr.SetPropertyBlock(signBlock);
            if (!last) continue;
            s.Out = true;
            Vector3 at = s.T.position;
            for (int i = 0; i < 16; i++) FxBit(1, at + RandomDir() * 0.15f, (RandomDir() + Vector3.up) * (0.8f + 2f * Rand()), 0.3f + 0.5f * Rand(), 0.003f + 0.003f * Rand());
            HazSound(HazardSound.Zap, at, 0.28f, 20f, 1.5f);
        }
    }

    private string ShardStatus()
    {
        if (shardsBroken) return "broken glass: the game's own only";
        int n = 0, still = 0; foreach (var s in shardSets) { n += s.All.Count; if (s.Still != null) still++; }
        string t = $"broken glass: panes in pieces {shardSets.Count} ({panesFellSL} new, {shardsMadeSL} pieces; loose now {n}, sets lying still {still}, kicked along {shardsKickedSL}x), signs down with their panes {signsFell} of {paneSigns.Count} (hook {GlassBreakHook} of 1), rounds on panes {paneHitsSL} (made to give way sooner {paneEasedSL}, hook {GlassHitHook} of 1)"; paneHitsSL = paneEasedSL = 0;
        panesFellSL = shardsMadeSL = shardsKickedSL = 0;
        return t;
    }
}

