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
/// (137) The slaughterhouse's machines ("Plant 4", OurMaps.Slaughter; [Interaction] SlaughterMachines). Found by name in the map, as the
/// editor (Slaughterhouse.cs) lays them out:
///  - the rail: "Hook N" go round the kill floor's loop ("Rail 0..3") at 0.16 m/s; "Cold hook N" stay. Carcasses ("Carcass", pivot at the
///    hook) swing as a pendulum: from the trolley's turns, the player walking into them, rounds hitting them. A CARL's part coming at an empty
///    hook's "Tip" (> 1 m/s, or held in the player's grab) is hooked: a joint to a kinematic body at the tip (comes off when yanked, 6 kN),
///    the game's own stab wound there (HumanoidInjuries.Stab), blood, and he goes round on the rail, dripping.
///  - the band saw ("Saw blade": right = the cut's normal, forward = the way things are pushed in): a part touching the blade is cut through
///    there by the game's blade (Chop), and the cut ends are ours (WatchParts treats it as a blade's cut: SawNow). Hums while you're near.
///  - the scald tank ("Scald min/max"): parts in it float (buoyancy, drag), splash going in, steam off it; the water reddens as bodies lie in it.
///  - the gutter ("Gutter A/B") and the cold room's drain ("Drain N"): liquid blood reaching them drains away.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool SlaughterLive;
    private IntPtr slMap;
    private Transform slRoot;
    private bool slBroken;
    private int slErrors;

    private sealed class RailHook
    {
        public Transform Go, Tip, Carcass; public IntPtr Box; public bool Loop;
        public float S, Y, Seed; public Vector3 U, Uv, LastP, LastV; public bool Moved;
        public Rigidbody TipRb; public Hooked Held;
    }
    private sealed class Hooked { public RagdollBody B; public int Id; public Rigidbody Rb; public ConfigurableJoint J; public string Part = ""; public float At, DripAt, PullAt; public RailHook H; }
    private readonly List<RailHook> slHooks = new();
    private readonly List<Hooked> slHeld = new();
    private readonly List<Vector3> railPts = new();
    private float railLen;
    private Transform sawT;
    private Vector3 tankMin, tankMax;
    private bool tankOk, gutOk;
    private Material tankMat;
    private Color tank0;
    private float tankBlood, tankShown = -1f, tankSteamDue, sawHumAt, slTintAt;
    private Vector3 gutA, gutB;
    private readonly List<Vector3> drainPts = new();
    private readonly Dictionary<IntPtr, float> sawPartAt = new(), hookFreeAt = new();
    private readonly HashSet<IntPtr> underWater = new();
    private float sawCutAt = -9f, sawNear = 9f;
    private int slSawRunSL, slScaldSL, slScaldAll;
    private Il2CppSystem.Nullable<UnityEngine.Vector3> slNone;
    private bool slNoneMade, slHeatBroken;
    private const float ScaldHeat = 0.4f, ScaldMost = 0.5f;
    private IntPtr sawCutBody;
    private int slDrainRead;
    private static readonly List<(Vector3 P, IntPtr C)> slMarks = new();
    private int slSawHeadsSL, slHookedSL, slReleasedSL, slSawCutsSL, slSawTriesSL, slSplashSL, slSwingSL, slStabSL, slHookedAll, slSawAll, slFloatMost, slFloatNow;
    private float slDrainedMl;
    private string slHow = "";

    private const float RailSpeed = 0.16f, PendL = 0.7f;

    // ---------------------------------------------------------------- (140) blood on the hanging carcasses
    // Owner: "If you get blood on a piece of meat that is hanging, it floats there once it moves". The fluid's wall patches were scanned on
    // the carcass's box and stayed where it hung. Now a carcass is never a surface for the fluid (IsLoose); blood that hits one is a stain of
    // the footprint shader's Blot on it (stuck to it, swinging and going round with it) that runs down and drips off its bottom for a while.
    private static readonly HashSet<IntPtr> carcassCols = new();
    private readonly Dictionary<IntPtr, (Transform T, Vector3 Bottom, Vector3 Size)> carcassOfCol = new();
    private sealed class CarcassDrip { public Transform T; public Vector3 L; public float Ml, NextAt, Until; }
    private readonly List<CarcassDrip> carcassDrips = new();
    private int carcassSplatsSL, carcassDripsSL;
    private static int carcassScansSL;

    internal static bool IsCarcass(Collider c)
    {
        if (carcassCols.Count == 0 || c == null) return false;
        try { return carcassCols.Contains(c.Pointer); } catch { return false; }
    }

    private void CarcassSplat(Collider col, Vector3 at, Vector3 n, float ml, Vector3 vel, float now)
    {
        if (col == null || !carcassOfCol.TryGetValue(col.Pointer, out var cc) || cc.T == null || cc.T.WasCollected) return;
        carcassSplatsSL++;
        float size = Math.Clamp(0.014f + 0.05f * MathF.Sqrt(Math.Max(ml, 0f)), 0.014f, 0.09f);
        PutStuckStain(cc.T, at, n, size, Math.Clamp(0.55f + ml, 0.6f, 1.2f), vel);
        // it runs down and drips off the carcass's bottom (a drip a second or so while it lasts)
        if (ml > 0.04f)
        {
            CarcassDrip d = null;
            foreach (var o in carcassDrips) if (o.T != null && o.T.Pointer == cc.T.Pointer) { d = o; break; }
            if (d == null && carcassDrips.Count < 48)
            {
                var off = new Vector3((Rand() - 0.5f) * cc.Size.x * 0.6f, 0.004f, (Rand() - 0.5f) * cc.Size.z * 0.6f);
                carcassDrips.Add(d = new CarcassDrip { T = cc.T, L = cc.Bottom + off, NextAt = now + 0.6f + 0.8f * Rand() });
            }
            if (d != null) { d.Ml = Math.Min(d.Ml + ml * 0.6f, 25f); d.Until = Math.Max(d.Until, now + 14f + 20f * Math.Min(1f, ml)); }
        }
    }

    private void StepCarcassDrips(float now)
    {
        for (int i = carcassDrips.Count - 1; i >= 0; i--)
        {
            var d = carcassDrips[i];
            if (d.T == null || d.T.WasCollected || d.Ml <= 0f || now > d.Until) { carcassDrips.RemoveAt(i); continue; }
            if (now < d.NextAt) continue;
            float age = d.Until - now;
            d.NextAt = now + (age > 12f ? 0.5f : 1.2f) * (0.6f + 0.8f * Rand());
            float ml = Math.Min(d.Ml, 0.04f + 0.08f * Rand());
            d.Ml -= ml;
            var p = (Vector3)d.T.TransformPoint(d.L) + new Vector3((Rand() - 0.5f) * 0.02f, -0.006f, (Rand() - 0.5f) * 0.02f);
            if (Droplets.Launch(p, new Vector3(0f, -0.15f, 0f), 0.0025f + 0.0015f * Rand(), BloodDroplets.Kind.Drip, ml)) carcassDripsSL++;
        }
    }

    // was that cut through him made by the band saw just now? (then it is a blade's cut: cut ends of ours, FlowCore.Strands.cs)
    private bool SawNow(RagdollBody b, float now) => b != null && ((sawCutBody == b.Pointer && now - sawCutAt < 1.2f && now >= sawCutAt) || MachineBladeNow(b, now));

    internal static void NoteSlaughterMark(RaycastHit hit)
    {
        if (slMarks.Count >= 64) return;
        try { var c = hit.collider; slMarks.Add(((Vector3)hit.point, c != null ? c.Pointer : IntPtr.Zero)); } catch { }
    }

    private void UpdateSlaughter(float dt, float now)
    {
        if (slBroken) { SlaughterLive = false; slMarks.Clear(); return; }
        try
        {
            var m = OurMaps.Slaughter;
            var live = m.Live;
            bool on = Settings.SlaughterMachines.Value && m.Ours && live != null && !live.WasCollected;
            if (!on)
            {
                if (slMap != IntPtr.Zero) DropSlaughter();
                SlaughterLive = false;
                slMarks.Clear();
                return;
            }
            if (live.Pointer != slMap) SetupSlaughter(live);
            SlaughterLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            bool paused = dt <= 0f || (session != null && (session.InMenu || session.Paused));
            if (paused) { slMarks.Clear(); return; }
            dt = Math.Min(dt, 0.05f);
            StepRail(dt, now);
            StepHooks(now);
            StepSaw(now);
            StepGrinder(dt, now);
            StepCarcassDrips(now);
            StepTank(dt, now);
            DrainGutter(now);
            slMarks.Clear();
        }
        catch (Exception e)
        {
            slMarks.Clear();
            if (++slErrors < 3) { Plugin.L.LogWarning($"Sanguine: the slaughterhouse's machines: {e}"); return; }
            slBroken = true;
            SlaughterLive = false;
            Plugin.L.LogWarning($"Sanguine: the slaughterhouse's machines turned off: {e.Message}");
        }
    }

    private void SetupSlaughter(GameObject live)
    {
        DropSlaughter();
        slMap = live.Pointer;
        slRoot = live.transform;
        var hooks = new List<Transform>();
        var rails = new SortedDictionary<int, Vector3>();
        Transform smin = null, smax = null, water = null, ga = null, gb = null, gmin = null, gmax = null, gth = null, gno = null;
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Hook ") || nm.StartsWith("Cold hook ")) { hooks.Add(c); continue; }
                if (nm.StartsWith("Rail ") && int.TryParse(nm.Substring(5), out int ri)) rails[ri] = (Vector3)c.position;
                else if (nm == "Saw blade") sawT = c;
                else if (nm == "Scald min") smin = c;
                else if (nm == "Scald max") smax = c;
                else if (nm == "Scald water") water = c;
                else if (nm == "Grinder min") gmin = c;
                else if (nm == "Grinder max") gmax = c;
                else if (nm == "Grinder throat") gth = c;
                else if (nm == "Grinder nozzle") gno = c;
                else if (nm == "Gutter A") ga = c;
                else if (nm == "Gutter B") gb = c;
                else if (nm.StartsWith("Drain ")) drainPts.Add((Vector3)c.position);
                if (depth < 6) Walk(c, depth + 1);
            }
        }
        Walk(slRoot, 0);
        foreach (var p in rails.Values) railPts.Add(p);
        railLen = 0f;
        for (int i = 0; i < railPts.Count && railPts.Count > 1; i++) railLen += (railPts[(i + 1) % railPts.Count] - railPts[i]).magnitude;
        // the carcasses' box colliders (no GetComponent in this game: listed, matched by their object)
        var boxes = new Dictionary<IntPtr, IntPtr>();
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<BoxCollider>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var bc = new BoxCollider(all[i].Pointer);
                var go = bc.gameObject;
                if ((go.name ?? "") == "Carcass") boxes[go.Pointer] = bc.Pointer;
            }
        }
        catch { }
        // (155: hulls of their own shape in newer bundles)
        var hulls = new HashSet<IntPtr>();
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshCollider>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var mc = new MeshCollider(all[i].Pointer);
                var go = mc.gameObject;
                if ((go.name ?? "") == "Carcass" && !boxes.ContainsKey(go.Pointer) && mc.sharedMesh != null) { boxes[go.Pointer] = mc.Pointer; hulls.Add(mc.Pointer); }
            }
        }
        catch { }
        foreach (var t in hooks)
        {
            var h = new RailHook { Go = t, Tip = t.Find("Tip"), Carcass = t.Find("Carcass"), Loop = t.name.StartsWith("Hook "), Y = t.position.y, Seed = Rand() * 6.28f };
            if (h.Carcass != null && boxes.TryGetValue(h.Carcass.gameObject.Pointer, out var bp))
            {
                h.Box = bp;
                // (140) its blood goes with it, it is never a wall for the fluid
                carcassCols.Add(bp);
                Vector3 cen, sz;
                if (hulls.Contains(bp)) { var bd = new MeshCollider(bp).sharedMesh.bounds; cen = (Vector3)bd.center; sz = (Vector3)bd.size; }
                else { var bc = new BoxCollider(bp); cen = (Vector3)bc.center; sz = (Vector3)bc.size; }
                carcassOfCol[bp] = (h.Carcass, new Vector3(cen.x, cen.y - sz.y * 0.5f, cen.z), sz);
            }
            h.LastP = (Vector3)t.position;
            if (h.Loop && railLen > 1f) h.S = RailS(h.LastP);
            slHooks.Add(h);
        }
        if (smin != null && smax != null)
        {
            Vector3 a = (Vector3)smin.position, b = (Vector3)smax.position;
            tankMin = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
            tankMax = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
            tankOk = true;
        }
        if (water != null)
        {
            try
            {
                var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; rs != null && i < rs.Length; i++)
                {
                    if (rs[i] == null) continue;
                    var r = new MeshRenderer(rs[i].Pointer);
                    if (r.gameObject.Pointer != water.gameObject.Pointer) continue;
                    tankMat = r.material;
                    tank0 = tankMat.GetColor("_Color");
                    break;
                }
            }
            catch { tankMat = null; }
        }
        if (ga != null && gb != null) { gutA = (Vector3)ga.position; gutB = (Vector3)gb.position; gutOk = true; }
        SetupGrinder(gmin, gmax, gth, gno);
        int loop = 0, cold = 0, empty = 0;
        foreach (var h in slHooks) { if (h.Loop) loop++; else cold++; if (h.Carcass == null) empty++; }
        slHow = $"{loop} hooks going round a rail of {railLen:0.0} m, {cold} in the cold room ({empty} empty to hang CARLs on), saw {(sawT != null ? "found" : "MISSING")}, " +
                $"scald tank {(tankOk ? $"{(tankMax.x - tankMin.x):0.0} x {(tankMax.z - tankMin.z):0.0} m{(tankMat != null ? "" : " (its water's colour not found)")}" : "MISSING")}, gutter {(gutOk ? $"{(gutB - gutA).magnitude:0.0} m" : "MISSING")}, drains {drainPts.Count}, {GrinderHow}";
        Plugin.L.LogInfo($"Sanguine: the slaughterhouse's machines ready: {slHow}");
    }

    private void DropSlaughter()
    {
        foreach (var k in slHeld) { try { if (k.J != null && !k.J.WasCollected) Object.Destroy(k.J); } catch { } }
        slHeld.Clear(); slHooks.Clear(); railPts.Clear(); drainPts.Clear(); sawPartAt.Clear(); hookFreeAt.Clear(); underWater.Clear();
        carcassCols.Clear(); carcassOfCol.Clear(); carcassDrips.Clear();
        grOk = false; grThroat = grNozzle = null;
        slMap = IntPtr.Zero; slRoot = null; sawT = null; tankOk = gutOk = false; tankMat = null; tankBlood = 0f; tankShown = -1f; railLen = 0f;
    }

    // ---------------------------------------------------------------- the rail
    private float RailS(Vector3 p)
    {
        float best = float.MaxValue, s = 0f, acc = 0f;
        int n = railPts.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 a = railPts[i], b = railPts[(i + 1) % n], ab = b - a;
            float len = ab.magnitude;
            if (len < 1e-4f) continue;
            float u = Math.Clamp(Dot(p - a, ab) / (len * len), 0f, 1f);
            Vector3 q = a + ab * u, d = p - q;
            float dd = d.x * d.x + d.z * d.z;
            if (dd < best) { best = dd; s = acc + u * len; }
            acc += len;
        }
        return s;
    }

    private Vector3 RailAt(float s)
    {
        int n = railPts.Count;
        s %= railLen; if (s < 0f) s += railLen;
        for (int i = 0; i < n; i++)
        {
            Vector3 a = railPts[i], b = railPts[(i + 1) % n];
            float len = (b - a).magnitude;
            if (s <= len || i == n - 1) return a + (b - a) * Math.Clamp(s / Math.Max(len, 1e-4f), 0f, 1f);
            s -= len;
        }
        return railPts[0];
    }

    private void StepRail(float dt, float now)
    {
        Vector3 me = default;
        bool haveMe = false;
        try { if (player != null && !player.WasCollected) { me = (Vector3)player.transform.position; haveMe = true; } } catch { }
        Vector3 cam = default;
        try { var c = Camera.main; if (c != null) cam = (Vector3)c.transform.position; } catch { }
        foreach (var h in slHooks)
        {
            if (h.Go == null || h.Go.WasCollected) continue;
            Vector3 acc = default;
            if (h.Loop && railLen > 1f)
            {
                h.S += RailSpeed * dt;
                var r = RailAt(h.S);
                var p = new Vector3(r.x, h.Y, r.z);
                var v = (p - h.LastP) * (1f / dt);
                if (h.Moved) acc = (v - h.LastV) * (1f / dt);
                h.Go.position = p;
                h.LastP = p; h.LastV = v; h.Moved = true;
            }
            if (h.Carcass == null) continue;
            // the carcass: a pendulum from the hook (U = how far its bottom is out, m)
            var top = (Vector3)h.Carcass.position;
            var mid = top + new Vector3(h.U.x, -PendL, h.U.z);
            float ax = Math.Clamp(acc.x, -3f, 3f), az = Math.Clamp(acc.z, -3f, 3f);
            const float w2 = 9.81f / PendL;
            var push = new Vector3(-w2 * h.U.x - ax - 0.7f * h.Uv.x, 0f, -w2 * h.U.z - az - 0.7f * h.Uv.z);
            if (haveMe)
            {
                Vector3 d = mid - me; d.y = 0f;
                float dm = d.magnitude;
                if (dm < 0.5f && me.y < top.y && me.y > top.y - 2.4f)
                {
                    var away = dm > 1e-3f ? d * (1f / dm) : new Vector3(1f, 0f, 0f);
                    push += away * ((0.5f - dm) * 30f);
                }
            }
            foreach (var mk in slMarks)
            {
                if (mk.C != h.Box || h.Box == IntPtr.Zero) continue;
                Vector3 way = mk.P - cam; way.y = 0f;
                if (way.magnitude > 1e-3f) h.Uv += Unit(way) * 0.55f;
                GoreSound(GoreMix.Kind.Hit, mk.P, 0.45f, 0.85f);
                slSwingSL++;
            }
            h.Uv += push * dt;
            h.U += h.Uv * dt;
            float um = h.U.magnitude;
            if (um > 0.45f) { h.U *= 0.45f / um; h.Uv *= 0.5f; }
            if (h.U.sqrMagnitude + h.Uv.sqrMagnitude * 0.05f > 1e-8f)
                h.Carcass.rotation = Quaternion.FromToRotation(UnityEngine.Vector3.down, new UnityEngine.Vector3(h.U.x, -PendL, h.U.z));
        }
    }

    // ---------------------------------------------------------------- CARLs on hooks
    private void StepHooks(float now)
    {
        // those hanging: let go when the joint broke or he is gone; drip
        for (int i = slHeld.Count - 1; i >= 0; i--)
        {
            var k = slHeld[i];
            bool gone = k.B == null || k.B.WasCollected || k.Rb == null || k.Rb.WasCollected || k.J == null || k.J.WasCollected;
            if (!gone) { try { gone = k.J.connectedBody == null; } catch { gone = true; } }
            if (!gone && TornOffHook(k, now)) gone = true;
            if (gone)
            {
                if (k.H != null) k.H.Held = null;
                if (k.B != null) hookFreeAt[k.B.Pointer] = now + 1.5f;
                slHeld.RemoveAt(i);
                slReleasedSL++;
                if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {k.Id} off the hook after {now - k.At:0} s");
                continue;
            }
            if (now >= k.DripAt && k.H?.Tip != null)
            {
                float age = now - k.At;
                k.DripAt = now + (age < 20f ? 0.25f : age < 60f ? 0.6f : 1.6f) * (0.6f + 0.8f * Rand());
                var p = (Vector3)k.H.Tip.position + new Vector3((Rand() - 0.5f) * 0.04f, -0.05f - 0.06f * Rand(), (Rand() - 0.5f) * 0.04f);
                Droplets.Launch(p, new Vector3(0f, -0.2f, 0f), 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, 0.25f);
            }
        }
        if ((Time.frameCount & 1) != 0) return;
        // a part coming at an empty hook's tip
        IntPtr own = OwnBody();
        Rigidbody held = null;
        try { held = player != null && !player.WasCollected ? player.grabbed : null; } catch { }
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            if (hookFreeAt.TryGetValue(b.Pointer, out float free) && now < free) continue;
            bool onOne = false;
            foreach (var k in slHeld) if (k.B != null && k.B.Pointer == b.Pointer) { onOne = true; break; }
            if (onOne) continue;
            var ch = b.Chest;
            if (ch == null) continue;
            Vector3 c = (Vector3)ch.transform.position;
            foreach (var h in slHooks)
            {
                if (h.Carcass != null || h.Held != null || h.Tip == null) continue;
                Vector3 tip = (Vector3)h.Tip.position;
                if ((tip - c).magnitude > 1.6f) continue;
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z == null || z.Body == null || z.Shape == null) continue;
                    // (138: the hooks are big now: the tip catches within 13 cm, 20 cm of a part in the player's grab)
                    bool grabbed = held != null && held.Pointer == z.Body.Pointer;
                    Vector3 cp = (Vector3)z.Shape.ClosestPoint(tip);
                    if ((cp - tip).magnitude > (grabbed ? 0.26f : 0.17f)) continue;
                    Vector3 rel = (Vector3)z.Body.GetPointVelocity(cp) - h.LastV;
                    if (rel.magnitude < 0.5f && !grabbed) continue;
                    Impale(h, b, z, tip, cp, rel, now);
                    goto nextBody;
                }
            }
            nextBody:;
        }
    }

    // taken hold of again and pulled well away from the hook: it rips out of him
    private int slTornOffSL;
    private bool TornOffHook(Hooked k, float now)
    {
        try
        {
            if (k.H?.Tip == null || now - k.At < 1f || player == null || player.WasCollected || !CameraPos(out Vector3 cam)) return false;
            var g = player.grabbed;
            if (g == null || g.WasCollected) { k.PullAt = 0f; return false; }
            Vector3 tip = k.H.Tip.position;
            if ((cam - tip).magnitude < 2.5f) { k.PullAt = 0f; return false; }
            bool his = false;
            foreach (var (_, rb, _, _) in PartsOwn(k.B)) if (rb.Pointer == g.Pointer) { his = true; break; }
            if (!his) { k.PullAt = 0f; return false; }
            if (k.PullAt <= 0f) { k.PullAt = now; return false; }
            if (now - k.PullAt < 0.45f) return false;
            var way = Unit(cam - tip);
            HitZone z = null;
            foreach (var (q, rb, _, piece) in PartsOwn(k.B)) if (rb.Pointer == k.Rb.Pointer) { z = q; break; }
            Object.Destroy(k.J);
            if (z != null) MachineTear(k.B, k.Id, z, tip, Unit((Vector3)k.Rb.worldCenterOfMass - tip), 2.6f, "a meat hook", now);
            HeadBlood(tip, way, 0.8f, 26, now);
            GoreSound(GoreMix.Kind.Pull, tip, 0.8f, 0.9f);
            slTornOffSL++;
            return true;
        }
        catch { return false; }
    }

    private void Impale(RailHook h, RagdollBody b, HitZone z, Vector3 tip, Vector3 cp, Vector3 rel, float now)
    {
        var rb = z.Body;
        if (h.TipRb == null || h.TipRb.WasCollected)
        {
            h.TipRb = new Rigidbody(h.Tip.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            h.TipRb.isKinematic = true;
            h.TipRb.useGravity = false;
        }
        // the hook goes in a little past his skin
        var into = (Vector3)rb.worldCenterOfMass - cp;
        var at = cp + (into.magnitude > 1e-3f ? Unit(into) * Math.Min(0.025f, into.magnitude) : default);
        var j = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.autoConfigureConnectedAnchor = false;
        j.anchor = rb.transform.InverseTransformPoint(at);
        j.connectedBody = h.TipRb;
        j.connectedAnchor = UnityEngine.Vector3.zero;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
        j.enableCollision = false;
        // (174) 6000 N broke in the very step he was caught, swinging: nearly every one of the owner's was "off the hook after 0 s". It holds now; what he
        // brings along is taken out of him first, and he comes off only when he is torn off it (TornOffHook)
        j.breakForce = float.PositiveInfinity;
        j.breakTorque = float.PositiveInfinity;
        try
        {
            foreach (var (_, prb, _, _) in PartsOwn(b)) { prb.linearVelocity = h.LastV + ((Vector3)prb.linearVelocity - h.LastV) * 0.2f; prb.angularVelocity = (Vector3)prb.angularVelocity * 0.3f; }
        }
        catch { }
        j.projectionMode = JointProjectionMode.PositionAndRotation;
        j.projectionDistance = 0.02f;
        int id = 0;
        try { id = b.Id; } catch { }
        var k = new Hooked { B = b, Id = id, Rb = rb, J = j, Part = z.name ?? "", At = now, DripAt = now + 0.2f, H = h };
        h.Held = k;
        slHeld.Add(k);
        slHookedSL++; slHookedAll++;
        // the game's own wound where it went in
        string stab = "no wound (the game's stab can't be asked)";
        try
        {
            var inj = b.Injuries;
            if (inj != null)
            {
                var dir = into.magnitude > 1e-3f ? Unit(into) : new Vector3(0f, -1f, 0f);
                int r = inj.Stab(z, cp, dir, 0.05f, 0.05f, false, 1f, out float energy, 0.01f, 0.004f);
                stab = $"the game's stab wound ({r}, energy {energy:0.#})";
                slStabSL++;
            }
        }
        catch (Exception e) { stab = $"no wound ({e.Message})"; }
        HeadBlood(cp, Unit(rel * -0.5f + new Vector3(0f, 0.6f, 0f)), 0.45f, 16, now);
        GoreSound(GoreMix.Kind.Hit, cp, 0.7f, 0.85f);
        NoteBleeding(cp);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {id} HUNG ON A HOOK by his {z.name} ({rel.magnitude:0.0} m/s, {(h.Loop ? "on the moving rail" : "in the cold room")}): {stab}");
    }

    // ---------------------------------------------------------------- the band saw
    private void StepSaw(float now)
    {
        if (sawT == null) return;
        Vector3 mid = (Vector3)sawT.position, right = (Vector3)sawT.right, fwd = (Vector3)sawT.forward, up = (Vector3)sawT.up;
        Vector3 cam = default;
        try { var c = Camera.main; if (c != null) cam = (Vector3)c.transform.position; } catch { }
        IntPtr own = OwnBody();
        sawNear = 9f;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || ((Vector3)ch.transform.position - mid).magnitude > 2.2f) continue;
            if (sawPartAt.TryGetValue(b.Pointer, out float bt) && now < bt) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                if (z.Body != null && z.Shape != null && SawTouch(b, z, z.Body, z.Shape, mid, right, fwd, up, now)) goto nextBody;
                int k = 0;
                for (var q = z.Piece; q != null && k < 12; q = q.Next, k++)
                    if (q.Body != null && q.Shape != null && SawTouch(b, z, q.Body, q.Shape, mid, right, fwd, up, now)) goto nextBody;
            }
            nextBody:;
        }
        // (138) it only runs (is heard) while a CARL is pressed to it: quietly
        if (sawNear < 0.45f && now >= sawHumAt) { sawHumAt = now + 1.95f; HazSound(HazardSound.Saw, mid, 0.1f, 10f, 1f); slSawRunSL++; }
    }

    private bool SawTouch(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, Vector3 mid, Vector3 right, Vector3 fwd, Vector3 up, float now)
    {
        if (sawPartAt.TryGetValue(rb.Pointer, out float pt) && now < pt) return false;
        Vector3 hit = default;
        bool touch = false;
        for (int s = -2; s <= 2 && !touch; s++)
        {
            var bp = mid + up * (s * 0.17f);
            var cp = (Vector3)sh.ClosestPoint(bp);
            float dd = (cp - bp).magnitude;
            if (dd < sawNear) sawNear = dd;
            if (dd < 0.05f) { touch = true; hit = bp; }
        }
        if (!touch) return false;
        sawPartAt[rb.Pointer] = now + 0.7f;
        sawPartAt[b.Pointer] = now + 0.3f;
        var region = z.Region;
        bool trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis;
        float half = trunk ? 0.3f : region == BodyRegion.Head ? 0.16f : 0.14f, lead = trunk ? 0.45f : region == BodyRegion.Head ? 0.24f : 0.2f;
        string words = "";
        slSawTriesSL++;
        // (149) through his skull: our own head breaking, as on the building site's table saw (the game's flat cut there kept its own gore and flaps)
        if (region == BodyRegion.Head && HeadsK > 0f && z.Body != null && z.Body.Pointer == rb.Pointer)
        {
            HeadFrame(b, z, out Vector3 hc, out _, out Vector3 hup, out _);
            var ch = b.Chest;
            if (-Dot(hit - hc, hup) < 0.06f && ch != null)
            {
                int hid = 0; try { hid = b.Id; } catch { }
                var toHim = Dot((Vector3)ch.transform.position - mid, right) >= 0f ? right : right * -1f;
                if (GrindHead(b, hid, hit, toHim, 0f, now, out string hh, out bool broke, "the band saw"))
                {
                    if (!broke) return false;
                    sawPartAt[b.Pointer] = now + 1.3f;
                    slSawHeadsSL++;
                    HeadBlood(hit, Unit(fwd * -0.7f + up * 0.4f), 0.6f, 44, now);
                    HazSound(HazardSound.SawCut, hit, 0.75f, 18f);
                    NoteBleeding(hit);
                    if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {hid}'s head INTO THE BAND SAW: {hh}");
                    return true;
                }
            }
        }
        int made = Chop(b, rb, hit, right, fwd * -1f, half, true, false, ref words, lead);
        ownChopAt = -9f;                                   // (a blade's cut, not one of ours: cut ends, FlowCore.Strands.cs)
        sawCutBody = b.Pointer; sawCutAt = now;
        if (made > 0) { slSawCutsSL++; slSawAll++; }
        // blood thrown off the blade at whoever pushes, bone dust, a scream of metal
        HeadBlood(hit, Unit(fwd * -0.7f + up * 0.4f), 0.6f, made > 0 ? 40 : 10, now);
        HazSound(HazardSound.SawCut, hit, made > 0 ? 0.75f : 0.4f, 18f);
        if (made > 0) GoreSound(GoreMix.Kind.Burst, hit, 0.6f, 1.05f);
        NoteBleeding(hit);
        if (made > 0 && Settings.Gore(Settings.FleshChunks) > 0f)
        {
            int id0 = 0; try { id0 = b.Id; } catch { }
            for (int i = 0; i < 4; i++)
                Throw(hit + RandomDir() * 0.02f, Unit(fwd * -1f + RandomDir() * 0.7f) * (0.6f + 1.2f * Rand()) + new Vector3(0f, 0.5f, 0f), 0.004f + 0.005f * Rand(), i == 3 ? (byte)2 : (byte)0, b.Pointer, id0, now);
        }
        if (Settings.DebugLog.Value)
        {
            int id = 0; try { id = b.Id; } catch { }
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} INTO THE BAND SAW: cut by the game: {words}");
        }
        return true;
    }

    // ---------------------------------------------------------------- the scald tank
    private void StepTank(float dt, float now)
    {
        if (!tankOk) return;
        float surf = tankMax.y;
        Vector3 cam = default;
        try { var c = Camera.main; if (c != null) cam = (Vector3)c.transform.position; } catch { }
        var tc = (tankMin + tankMax) * 0.5f;
        bool near = (cam - tc).magnitude < 30f;
        if (near)
        {
            tankSteamDue += dt * 5f;
            while (tankSteamDue >= 1f)
            {
                tankSteamDue -= 1f;
                SteamPuff(new Vector3(tankMin.x + (tankMax.x - tankMin.x) * Rand(), surf + 0.02f, tankMin.z + (tankMax.z - tankMin.z) * Rand()), 0.16f + 0.14f * Rand());
            }
        }
        int floating = 0;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null) continue;
            Vector3 c = (Vector3)ch.transform.position;
            if (c.x < tankMin.x - 1.2f || c.x > tankMax.x + 1.2f || c.z < tankMin.z - 1.2f || c.z > tankMax.z + 1.2f) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null) continue;
                Vector3 p = (Vector3)rb.worldCenterOfMass;
                bool inside = p.x > tankMin.x && p.x < tankMax.x && p.z > tankMin.z && p.z < tankMax.z && p.y < surf + 0.08f && p.y > tankMin.y - 0.1f;
                if (!inside) { underWater.Remove(rb.Pointer); continue; }
                float depth = Math.Clamp((surf - p.y + 0.06f) / 0.14f, 0f, 1f);
                Vector3 v = (Vector3)rb.linearVelocity;
                if (depth > 0.3f && underWater.Add(rb.Pointer) && v.y < -1.2f) Splash(new Vector3(p.x, surf, p.z), -v.y, now);
                if (depth > 0.3f) Scald(b, z, i, dt);
                float bob = MathF.Sin(now * 1.3f + i * 0.9f) * 0.25f;
                var dv = new Vector3(0f, (9.81f * 1.16f + bob) * depth * dt, 0f) - v * Math.Min(1f, 2.5f * depth * dt);
                rb.AddForce((UnityEngine.Vector3)dv, ForceMode.VelocityChange);
                if (depth > 0.2f) { floating++; tankBlood = Math.Min(1f, tankBlood + dt * 0.0012f * depth); }
            }
        }
        slFloatNow = floating;
        slFloatMost = Math.Max(slFloatMost, floating);
        if (tankMat != null && now >= slTintAt && Math.Abs(tankBlood - tankShown) > 0.01f)
        {
            slTintAt = now + 0.25f;
            tankShown = tankBlood;
            var red = new Color(0.2f, 0.012f, 0.01f);
            try { tankMat.SetColor("_Color", Color.Lerp(tank0, red, tankBlood * 0.9f)); } catch { tankMat = null; }
        }
    }

    // (138) the water is scalding: the game's own heat on each part under it (HumanoidInjuries.Heat: its burns, pain, panic; our burnt skin
    // follows its burn zones), until that part is burnt half way (BurnDepth 0.5): scalded, blistered and peeling, never charred
    private void Scald(RagdollBody b, HitZone z, int i, float dt)
    {
        if (slHeatBroken) return;
        try
        {
            var inj = b.Injuries;
            if (inj == null) return;
            var depth = inj.BurnDepth;
            if (depth != null && i < depth.Length && depth[i] >= ScaldMost) return;
            if (!slNoneMade)
            {
                slNoneMade = true;
                if (Il2CppInterop.Runtime.Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) slNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            float was = depth != null && i < depth.Length ? depth[i] : 0f;
            inj.Heat(z, ScaldHeat, dt, false, slNone, slNone);
            slScaldSL++;
            if (was < 0.02f && depth != null && i < depth.Length && Settings.DebugLog.Value && slScaldAll++ < 12)
            {
                int id = 0; try { id = b.Id; } catch { }
                Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} in the scald tank: the game's heat on it (burn depth {was:0.000})");
            }
        }
        catch (Exception e) { slHeatBroken = true; Plugin.L.LogWarning($"Sanguine: the scald tank can't burn (the game's Heat): {e.Message}"); }
    }

    private void Splash(Vector3 at, float speed, float now, bool hot = true)
    {
        if (hot) slSplashSL++;
        int n = (int)Math.Clamp(8f + 9f * speed, 8f, 40f);
        for (int i = 0; i < n && waterDrops.Count < MaxWaterDrops; i++)
        {
            float a = Rand() * 6.283f, o = 0.6f + 1.6f * Rand() * Math.Min(speed, 4f) * 0.4f;
            waterDrops.Add(new WaterDrop
            {
                P = at + new Vector3(MathF.Cos(a) * 0.08f, 0.03f, MathF.Sin(a) * 0.08f),
                V = new Vector3(MathF.Cos(a) * o, 1.4f + 2.2f * Rand() * Math.Min(1.5f, speed * 0.4f), MathF.Sin(a) * o),
                Size = 0.004f + 0.004f * Rand(), Ml = 1.5f
            });
        }
        for (int i = 0; hot && i < 5; i++) SteamPuff(at + new Vector3((Rand() - 0.5f) * 0.4f, 0.05f, (Rand() - 0.5f) * 0.4f), 0.25f + 0.2f * Rand());
        HazSound(HazardSound.Splash, at, Math.Min(0.8f, 0.3f + 0.12f * speed), 18f);
    }

    // ---------------------------------------------------------------- the gutter and drains: blood reaching them runs away
    private void DrainGutter(float now)
    {
        bool reading = coverageReads != slDrainRead;
        if (reading) slDrainRead = coverageReads;
        float vs = Math.Max(0.05f, Settings.VolumeScale.Value);
        void Seg(Vector3 a, Vector3 b, float sigma, float width)
        {
            var q = (a + b) * 0.5f;
            var t = FindTile(q);
            if (t == null || !t.Ready) return;
            float wet = WetAtLocal(t, q);
            if (wet < 2e-6f) return;
            int tx = t.Index % T, tz = t.Index / T;
            splatA.Add(new Vector4(tx * R + t.LocalU(a) / cell, tz * R + t.LocalV(a) / cell, sigma / cell, -0.01f));
            splatB.Add(new Vector4(t.Index, 2500f, tx * R + t.LocalU(b) / cell, tz * R + t.LocalV(b) / cell));
            Stir(t, now);
            if (reading) slDrainedMl += Math.Min(wet * ((b - a).magnitude + sigma) * width * 0.5f / vs * 1e6f, 200f);
        }
        if (gutOk)
        {
            float len = (gutB - gutA).magnitude;
            int n = Math.Max(1, (int)(len / 0.45f));
            for (int i = 0; i < n; i++) Seg(gutA + (gutB - gutA) * (i / (float)n), gutA + (gutB - gutA) * ((i + 1) / (float)n), 0.06f, 0.3f);
        }
        foreach (var d in drainPts) Seg(d + new Vector3(-0.05f, 0f, 0f), d + new Vector3(0.05f, 0f, 0f), 0.09f, 0.3f);
    }

    private string SlaughterStatus()
    {
        if (!Settings.SlaughterMachines.Value) return "slaughterhouse machines off";
        if (slMap == IntPtr.Zero) return slBroken ? "slaughterhouse machines broken (see the warning)" : "slaughterhouse machines: not on that map";
        string s = $"slaughterhouse: {slHow}; hung on hooks {slHookedSL} (in all {slHookedAll}, hanging now {slHeld.Count}, came off {slReleasedSL}, the game's stab wounds {slStabSL}), " +
                   $"band saw cuts {slSawCutsSL} of {slSawTriesSL} touches (in all {slSawAll}; heads broken open on it {slSawHeadsSL}; heard running {slSawRunSL}x), scalded {slScaldSL} part-frames{(slHeatBroken ? " (the game's heat NOT usable)" : "")}, carcasses hit {slSwingSL} (blood stuck on them {carcassSplatsSL}, drips off them {carcassDripsSL}, scans that looked through one {carcassScansSL}), splashes {slSplashSL}, parts floating in the scald tank {slFloatNow} (most {slFloatMost}, water {tankBlood * 100f:0}% red), drained off the floor ~{slDrainedMl:0} ml; {GrinderStatus()}";
        GrinderStatusReset();
        slSawHeadsSL = slHookedSL = slReleasedSL = slSawCutsSL = slSawTriesSL = slSplashSL = slSwingSL = slStabSL = slSawRunSL = slScaldSL = 0;
        carcassSplatsSL = carcassDripsSL = 0; carcassScansSL = 0;
        slDrainedMl = 0f;
        return s;
    }
}
