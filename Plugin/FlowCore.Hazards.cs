using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (133) The gas station's hazards (map "Last Stop", GasStationMap.cs; setting [Interaction] MapHazards).
/// Pumps: a round through the housing punches a hole and fuel sprays out of it (drops of the rinse's water layer marked Fuel, so it
/// lands as a real spreading puddle; FlowCore.Rinse.cs), each landing kept as a puddle of fuel (FuelSpot: merged within ~0.45 m, slowly
/// evaporating). Sparks off later rounds, a fire (the game's FireSource.All, burning parts of bodies) or a blast light it: the holes
/// then burn as jets (FireSource.Box), and after a few seconds the pump blows (the game's own grenade blast, FragBlast.Detonate, much
/// bigger; Grenades1065.Ignite sets CARLs near it alight), leaving its wreck, soot, a burning pool and debris (some of it on fire) out
/// of the map's "Hazard parts". A pump a blast hurts badly enough catches and goes too.
/// Propane tanks (in the cage): a round lets gas hiss out (white jets of FxBit steam); a spark or fire lights the jet; ~30 % take off
/// (a Rigidbody pushed away from the hole) and burst where they hit, the rest burst where they stand a few seconds later; a burst sets
/// off its neighbours. Cooked in a fire, they vent and burst too. Fuel cans leak, burn and (the metal one) burst.
/// Spilt fuel burns where any fire reaches it (the game's FireSource.Pool), and the fire runs along the puddles.
/// Glass: the store's windows and the coolers' doors are given to the game's own glass (Glass1081.FitMesh), so its bullets and blasts
/// crack and break them; an invisible blocker behind each window pane (layer 2 or 9, whichever stops the player and not the game's
/// rounds) keeps you out until its pane is broken.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool HazardsLive;
    private static readonly List<ShotLine> hazShots = new();
    private struct HazMark { public Vector3 P, N; public IntPtr G0, G1, G2; }
    private static readonly List<HazMark> hazMarks = new();
    private static readonly List<Vector3> hazBlasts = new();

    private const int KPump = 0, KTank = 1, KCan = 2;
    private const float FuelDropMl = 2.2f;

    private sealed class Leak { public Vector3 LP, LN; public float Rate, Due; public GameObject Jet; }
    private sealed class Hazard
    {
        public int Kind; public string Name = ""; public GameObject Go; public Transform Tr; public bool Metal = true;
        public float Hurt, Fuel, Gas, LitAt, BlowAt, ThrustUntil, LastSpeed, SoundAt, CookLogged;
        public readonly List<Leak> Leaks = new();
        public bool Lit, Gone, Rocket;
        public bool Oxy; public Steel Blows; public float SpentAt;       // (161) an oxygen bottle: nothing in it burns, a hole sends it flying till it is empty
        public string LitWhy = "";
        public Rigidbody Body;
        public Vector3 Base => (Vector3)Tr.position;
        public Vector3 Mid => Kind == KPump ? Base + new Vector3(0f, 1.0f, 0f) : (Vector3)Tr.position + new Vector3(0f, Oxy ? 0f : Kind == KTank ? 0.28f : 0.2f, 0f);
    }
    private sealed class FuelSpot { public Vector3 P; public float Ml, R, LitAt, Until; public bool Lit; public FireSource Fire; }
    private sealed class HazPart { public GameObject Go; public float EndAt = float.MaxValue, LastSpeed, Born; public Rigidbody Rb; public int Clanks; public bool RootFire; }

    private readonly List<Hazard> hazards = new();
    private readonly Dictionary<IntPtr, Hazard> hazardOf = new();
    private readonly List<FuelSpot> fuelSpots = new();
    private readonly List<HazPart> hazSpawned = new();
    private readonly List<(Vector3 P, float At)> recentLineHits = new();
    private readonly List<(Vector3 P, float R)> firesNow = new();
    private readonly List<(GameObject Go, Vector3 C)> glassBlockers = new();   // (its middle: a broken pane opens the nearest one)
    private readonly Dictionary<string, GameObject> hazParts = new();
    private IntPtr hazMap;
    private Transform hazRoot;
    private GameObject winGlassGo, coolGlassGo, cageBlocker;
    private readonly List<GameObject> winOwners = new(), coolOwners = new();
    private int blockerLayer = 2, winPanes, coolPanes;
    private string blockerHow = "", glassHow = "";
    private float hazTickAt, glassLookAt;
    private bool hazBroken, hazSoundBroken;
    private AudioClip[] hazClips;
    private int hazHitsSL, hazLeaksSL, hazLitSL, hazBlownSL, hazRocketsSL, hazCookedSL, spotsLitSL, hazDebrisSL, blockersOpened, hazLogs;
    private float hazFuelSL;
    private int pumpsBlown, tanksBurst, cansBurst, rocketsAll;

    // ---- from the game's hooks (GameHooks.BulletMarkPrefix, ExplosionPrefix; NoteShot) ----
    internal static void NoteHazardMark(RaycastHit hit)
    {
        if (hazMarks.Count >= 64) return;
        try
        {
            var c = hit.collider;
            if (c == null) return;
            var t = c.transform;
            var m = new HazMark { P = hit.point, N = hit.normal, G0 = t.gameObject.Pointer };
            var p1 = t.parent;
            if (p1 != null) { m.G1 = p1.gameObject.Pointer; var p2 = p1.parent; if (p2 != null) m.G2 = p2.gameObject.Pointer; }
            hazMarks.Add(m);
        }
        catch { }
    }

    internal static void NoteHazardBlast(UnityEngine.Vector3 at)
    {
        if (hazBlasts.Count < 16) hazBlasts.Add(at);
    }

    private void UpdateHazards(float dt, float now)
    {
        if (hazBroken) { HazardsLive = false; hazShots.Clear(); hazMarks.Clear(); hazBlasts.Clear(); return; }
        try
        {
            // (137: on the slaughterhouse only its glass: the office window; 145: on the factory the control room's windows)
            var live = OurMaps.Now?.Live;
            bool on = Settings.MapHazards.Value && live != null && !live.WasCollected;
            if (!on)
            {
                if (hazMap != IntPtr.Zero) DropHazards();
                HazardsLive = false;
                if (fuelShown) { Shader.SetGlobalVector(Id("_CFFuelK"), default(UnityEngine.Vector4)); fuelShown = false; }
                hazShots.Clear(); hazMarks.Clear(); hazBlasts.Clear();
                return;
            }
            if (live.Pointer != hazMap) SetupHazards(live, now);
            HazardsLive = hazMap != IntPtr.Zero;
            var session = player != null && !player.WasCollected ? player.Session : null;
            bool paused = dt <= 0f || (session != null && (session.InMenu || session.Paused));
            if (paused) { hazShots.Clear(); hazMarks.Clear(); return; }
            dt = Math.Min(dt, 0.05f);
            HazardHits(now);
            HazardBlasts(now);
            GlassCuts(now);
            StepShards(dt, now);
            if (now - hazTickAt > 0.1f) { hazTickAt = now; FindFiresNow(); CookAndSpread(now); }
            StepHazards(dt, now);
            StepFuel(dt, now);
            SetFuelLook();
            StepSpawned(now);
            if (now - glassLookAt > 0.5f) { glassLookAt = now; OpenBrokenPanes(); }
        }
        catch (Exception e)
        {
            hazBroken = true;
            HazardsLive = false;
            Plugin.L.LogWarning($"Sanguine: the gas station's hazards switched off: {e}");
        }
    }

    // ---- finding what is there ----
    private void SetupHazards(GameObject live, float now)
    {
        DropHazards();
        hazMap = live.Pointer;
        hazRoot = live.transform;
        var found = new List<Transform>(); var signs = new List<Transform>();
        Transform hp = null;
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm == "Hazard parts") { hp = c; continue; }
                if (nm.StartsWith("Pump ") && nm.Length > 5 && (nm[5] == '-' || char.IsDigit(nm[5]))) found.Add(c);
                else if (nm.StartsWith("Propane tank ") || nm.StartsWith("Oxygen bottle ") || nm.StartsWith("Jerrycan ")) found.Add(c);
                else if (nm == "Window glass") winGlassGo = c.gameObject;
                else if (nm == "Cooler glass") coolGlassGo = c.gameObject;
                else if (nm == "Cage blocker") cageBlocker = c.gameObject;
                else if (nm.StartsWith("Glass sign ")) signs.Add(c);
                else if (nm.StartsWith("Glass blocker")) glassBlockers.Add((c.gameObject, (Vector3)c.position));
                if (depth < 6) Walk(c, depth + 1);
            }
        }
        Walk(hazRoot, 0);
        foreach (var t in found)
        {
            string nm = t.name;
            var h = new Hazard { Go = t.gameObject, Tr = t, Name = nm };
            if (nm.StartsWith("Pump ")) { h.Kind = KPump; h.Fuel = 9000f; }
            else if (nm.StartsWith("Propane")) { h.Kind = KTank; h.Gas = 22f + 10f * Rand(); }
            else if (nm.StartsWith("Oxygen")) { h.Kind = KTank; h.Oxy = true; h.Gas = 3.2f + 2f * Rand(); }
            else { h.Kind = KCan; h.Fuel = 4500f; h.Metal = nm.Contains("metal"); }
            hazards.Add(h);
            hazardOf[h.Go.Pointer] = h;
        }
        // the templates
        if (hp != null)
        {
            void Parts(Transform t, int depth)
            {
                for (int i = 0; i < t.childCount; i++)
                {
                    var c = t.GetChild(i);
                    hazParts[c.name] = c.gameObject;
                    if (depth < 2) Parts(c, depth + 1);
                }
            }
            Parts(hp, 0);
        }
        ChooseBlockerLayer();
        FindShardLooks(signs);
        SetupGlass();
        int pumps = 0, tanks = 0, cans = 0;
        foreach (var h in hazards) { if (h.Kind == KPump) pumps++; else if (h.Kind == KTank) tanks++; else cans++; }
        string mapName = OurMaps.Now?.Name ?? "map";
        Plugin.L.LogInfo($"Sanguine: the {mapName}'s hazards ready: {pumps} pumps, {tanks} propane tanks, {cans} fuel cans; parts to put in {hazParts.Count}{(hp == null ? " (no 'Hazard parts' in the map: an old bundle?)" : "")}; " +
                         $"glass {glassHow}; blockers ({glassBlockers.Count} windows{(cageBlocker != null ? " + the cage" : "")}) {blockerHow}");
    }

    private void DropHazards()
    {
        foreach (var s in hazSpawned)
            if (s.RootFire && s.Go != null && !s.Go.WasCollected) { try { Object.Destroy(s.Go); } catch { } }
        foreach (var f in fuelSpots)
            if (f.Fire != null && !f.Fire.WasCollected) { try { Object.Destroy(f.Fire.gameObject); } catch { } }
        hazSpawned.Clear(); fuelSpots.Clear(); hazards.Clear(); hazardOf.Clear(); glassBlockers.Clear(); hazParts.Clear(); recentLineHits.Clear();
        winGlassGo = coolGlassGo = cageBlocker = null; winOwners.Clear(); coolOwners.Clear();
        DropShards();
        hazMap = IntPtr.Zero; hazRoot = null; winPanes = coolPanes = 0;
        paneGeo.Clear(); partSide.Clear(); cutThrough.Clear();
    }

    // a layer that stops the player but not the game's rounds (they skip 2 and 9) nor the blood's rays (they skip both too)
    private void ChooseBlockerLayer()
    {
        int pl = -1;
        try { pl = BloodDroplets.PlayerLayer; } catch { }
        try { if (pl <= 0 && player != null && !player.WasCollected) pl = player.gameObject.layer; } catch { }
        blockerLayer = 2;
        if (pl < 0) blockerHow = "on layer 2 (the player's layer not known)";
        else
        {
            bool l2 = false, l9 = false;
            try { l2 = !Physics.GetIgnoreLayerCollision(2, pl); l9 = !Physics.GetIgnoreLayerCollision(9, pl); } catch (Exception e) { blockerHow = $"on layer 2 (collisions can't be asked: {e.Message})"; }
            if (blockerHow.Length == 0)
            {
                if (l2) { blockerLayer = 2; blockerHow = $"on layer 2 (stops the player's layer {pl})"; }
                else if (l9) { blockerLayer = 9; blockerHow = $"on layer 9 (2 doesn't stop the player's layer {pl})"; }
                else blockerHow = $"on layer 2, BUT neither 2 nor 9 stops the player's layer {pl}: the windows and the cage can be walked through";
            }
        }
        foreach (var b in glassBlockers) if (b.Go != null) b.Go.layer = blockerLayer;
        if (cageBlocker != null) cageBlocker.layer = blockerLayer;
    }

    private void SetupGlass()
    {
        if (winGlassGo == null && coolGlassGo == null) { glassHow = "none found in the map"; return; }
        bool gameOn = false;
        try { gameOn = Glass1081.On; } catch { }
        MeshFilter win = null, cool = null;
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshFilter>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            IntPtr wp = winGlassGo != null ? winGlassGo.Pointer : IntPtr.Zero, cp = coolGlassGo != null ? coolGlassGo.Pointer : IntPtr.Zero;
            for (int i = 0; all != null && i < all.Length && (win == null || cool == null); i++)
            {
                var o = all[i];
                if (o == null) continue;
                var mf = new MeshFilter(o.Pointer);
                IntPtr g = mf.gameObject.Pointer;
                if (g == wp) win = mf; else if (g == cp) cool = mf;
            }
        }
        catch (Exception e) { glassHow = $"its mesh not found ({e.Message})"; return; }
        string Fit(MeshFilter mf, string name, List<GameObject> owners, ref int panes)
        {
            if (mf == null) return $"{name}: no mesh";
            try
            {
                // (186) the game's glass makes at most 32 panes of a mesh, the last of them all that is left over: the ski town's 128 windows ended in one
                // "pane" of 196 x 65 m, and whoever touched a window broke it (owner: "a HUGE, literally map sized piece of glass appeared and shattered")
                var parts = SplitGlass(mf);
                foreach (var one in parts)
                {
                    var owner = new GameObject($"Sanguine {name} glass {owners.Count}");
                    owner.transform.SetParent(hazRoot, false);
                    Glass1081.FitMesh(owner, one);
                    owners.Add(owner);
                    panes += Glass1081.PanesOf(owner);
                }
                return $"{name} {panes} panes{(parts.Count > 1 ? $" (in {parts.Count} meshes)" : "")}";
            }
            catch (Exception e) { return $"{name} couldn't be made breakable ({e.Message})"; }
        }
        string a = Fit(win, "windows", winOwners, ref winPanes), b = Fit(cool, "cooler doors", coolOwners, ref coolPanes);
        glassHow = $"{a}, {b} (the game's own glass{(gameOn ? "" : ", which says it is off")})";
        try { foreach (var w in winOwners) PaneShapes(w, true); foreach (var c in coolOwners) PaneShapes(c, false); } catch (Exception e) { glassHow += $"; panes' shapes not read ({e.Message}): nobody thrown through them gets cut"; }
        if (winPanes == 0) foreach (var bl in glassBlockers) if (bl.Go != null) bl.Go.layer = 0;   // (no breakable glass: the blockers are plain walls)
    }

    // a mesh of many panes as several of at most 28 (what hangs together by its corners is one pane); the first is itself if it is small enough
    private const int GlassAtOnce = 28;
    private List<MeshFilter> SplitGlass(MeshFilter mf)
    {
        var l = new List<MeshFilter>();
        var mesh = mf.sharedMesh;
        if (mesh == null) { l.Add(mf); return l; }
        var v = ReadV3(mesh.vertices);
        var to = new int[v.Length];
        for (int i = 0; i < to.Length; i++) to[i] = i;
        int Root(int i) { while (to[i] != i) i = to[i] = to[to[i]]; return i; }
        var tris = new List<int>();
        for (int s = 0; s < mesh.subMeshCount; s++) tris.AddRange(ReadTris(mesh, s));
        for (int i = 0; i + 2 < tris.Count; i += 3) { to[Root(tris[i + 1])] = Root(tris[i]); to[Root(tris[i + 2])] = Root(tris[i]); }
        var panes = new Dictionary<int, List<int>>();
        for (int i = 0; i + 2 < tris.Count; i += 3)
        {
            int r = Root(tris[i]);
            if (!panes.TryGetValue(r, out var q)) panes[r] = q = new List<int>();
            q.Add(tris[i]); q.Add(tris[i + 1]); q.Add(tris[i + 2]);
        }
        if (panes.Count <= GlassAtOnce) { l.Add(mf); return l; }
        MeshRenderer mr = null;
        var all = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; all != null && i < all.Length && mr == null; i++) if (all[i] != null) { var r = new MeshRenderer(all[i].Pointer); if (r.gameObject.Pointer == mf.gameObject.Pointer) mr = r; }
        if (mr == null) { l.Add(mf); return l; }
        var n = ReadV3(mesh.normals); var uv = ReadV2(mesh.uv);
        var src = mf.transform;
        var order = new List<List<int>>(panes.Values);
        for (int from = 0; from < order.Count; from += GlassAtOnce)
        {
            var map = new Dictionary<int, int>(); var ids = new List<int>(); var tr = new List<int>();
            for (int k = from; k < Math.Min(order.Count, from + GlassAtOnce); k++)
                foreach (int i in order[k]) { if (!map.TryGetValue(i, out int m)) { map[i] = m = ids.Count; ids.Add(i); } tr.Add(m); }
            var p = new Vector3[ids.Count]; var nn = new Vector3[ids.Count]; var uu = new V2[ids.Count];
            for (int i = 0; i < ids.Count; i++) { p[i] = v[ids[i]]; if (n != null && n.Length == v.Length) nn[i] = n[ids[i]]; if (uv != null && uv.Length == v.Length) uu[i] = uv[ids[i]]; }
            var go = new GameObject($"Window glass part {from / GlassAtOnce}");
            go.transform.SetParent(src.parent, false);
            go.transform.localPosition = src.localPosition; go.transform.localRotation = src.localRotation; go.transform.localScale = src.localScale;
            go.layer = mf.gameObject.layer;
            var f = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var r = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            var made = new Mesh { name = go.name, hideFlags = HideFlags.HideAndDontSave };
            made.vertices = p.Il(); made.normals = nn.Il(); made.uv = uu.Il(); made.triangles = tr.ToArray();
            made.RecalculateBounds();
            f.sharedMesh = made;
            r.sharedMaterial = mr.sharedMaterial;
            r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows; r.lightProbeUsage = mr.lightProbeUsage; r.reflectionProbeUsage = mr.reflectionProbeUsage;
            l.Add(f);
        }
        mr.enabled = false;
        return l;
    }

    // a window pane broken: the blocker behind it goes
    private void OpenBrokenPanes()
    {
        if (winOwners.Count == 0 || winPanes == 0 || glassBlockers.Count == 0) return;
        foreach (var w in winOwners) if (w != null && !w.WasCollected) OpenBrokenPanes(Glass1081.Of(w));
    }
    private void OpenBrokenPanes(Glass1081.Group g)
    {
        if (g == null) return;
        var ps = g.Panes;
        for (int i = 0; ps != null && i < ps.Count; i++)
        {
            var p = ps[i];
            if (p == null || !p.Broken || p.Go == null) continue;
            var v = p.V;
            if (v == null || v.Length == 0) continue;
            Vector3 c = default;
            for (int k = 0; k < v.Length; k++) c += (Vector3)v[k];
            c *= 1f / v.Length;
            Vector3 w = (Vector3)p.Go.transform.TransformPoint(c);
            if (OurMaps.Gas.Ours && w.y - hazRoot.position.y > 2.45f) continue;            // (the gas station's transom over its door)
            // (145) the blocker nearest the pane's middle (the factory's control room has one behind each pane, all at the same x, 5.4 m up;
            // the slaughterhouse's office one behind both its panes, 0.67 m from each middle)
            int best = -1;
            float bd = 0.9f * 0.9f;
            for (int k = 0; k < glassBlockers.Count; k++)
            {
                var bl = glassBlockers[k];
                if (bl.Go == null) continue;
                float d = (bl.C - w).sqrMagnitude;
                if (d < bd) { bd = d; best = k; }
            }
            if (best < 0 || !glassBlockers[best].Go.activeSelf) continue;
            glassBlockers[best].Go.SetActive(false);
            blockersOpened++;
        }
    }

    // ---- thrown through the glass (owner: "the glass should be able to break and cut him if he's thrown through") ----
    // Each pane's plane and size (world). A part of a CARL coming at an unbroken pane fast (> 2.2 m/s, within 32 cm, or across it
    // since the last frame) breaks it (the game's own Glass1081.Break: shards, sound) a moment before it meets the blocker behind it,
    // which goes at once; that part and those of him beside it are cut: gashes of our own (OpenWound Gash, Kind 4: a blade's look),
    // across the part where it met the glass, 0.4-1.8 cm deep by how fast, 4-14 cm long, and blood thrown on. Going through a pane
    // broken in the last 1.5 s (the jagged frame) cuts too, more lightly. Each part once a pane.
    private sealed class PaneGeo { public Glass1081.Pane P; public Vector3 C, N, U, V; public float HU, HV, BrokeAt = -99f; public bool Window, Was; }
    private readonly List<PaneGeo> paneGeo = new();
    private readonly Dictionary<(IntPtr, int), float> partSide = new();
    private readonly HashSet<(IntPtr, int)> cutThrough = new();
    private Vector3 glassLo, glassHi;
    private int thrownBrokeSL, glassCutsSL, glassCutsAll, glassBrokeAll;

    private void PaneShapes(GameObject owner, bool window)
    {
        if (owner == null) return;
        var g = Glass1081.Of(owner);
        var ps = g?.Panes;
        for (int i = 0; ps != null && i < ps.Count; i++)
        {
            var p = ps[i];
            if (p?.Go == null || p.V == null || p.V.Length < 3) continue;
            var tr = p.Go.transform;
            var v = p.V;
            var w = new Vector3[v.Length];
            Vector3 c = default;
            for (int k = 0; k < v.Length; k++) { w[k] = (Vector3)tr.TransformPoint(v[k]); c += w[k]; }
            c *= 1f / v.Length;
            Vector3 n = default;
            for (int k = 1; k + 1 < w.Length && n.sqrMagnitude < 1e-8f; k++) n = Cross(w[k] - w[0], w[k + 1] - w[0]);
            if (n.sqrMagnitude < 1e-10f) continue;
            n = Unit(n);
            Vector3 u = Math.Abs(n.y) < 0.7f ? Unit(Cross(new Vector3(0f, 1f, 0f), n)) : Unit(Cross(new Vector3(1f, 0f, 0f), n));
            Vector3 vv = Cross(n, u);
            float hu = 0f, hv = 0f;
            foreach (var q in w) { hu = Math.Max(hu, Math.Abs(Dot(q - c, u))); hv = Math.Max(hv, Math.Abs(Dot(q - c, vv))); }
            if (hu > 6f || hv > 6f) { Plugin.L.LogWarning($"Sanguine: a pane of {hu * 200f:0} x {hv * 200f:0} cm can't be one window: left alone"); continue; }      // (186)
            paneGeo.Add(new PaneGeo { P = p, C = c, N = n, U = u, V = vv, HU = hu, HV = hv, Window = window, Was = p.Broken });
            if (paneGeo.Count == 1) { glassLo = c; glassHi = c; }
            glassLo = new Vector3(Math.Min(glassLo.x, c.x - hu), Math.Min(glassLo.y, c.y - hv), Math.Min(glassLo.z, c.z - hu));
            glassHi = new Vector3(Math.Max(glassHi.x, c.x + hu), Math.Max(glassHi.y, c.y + hv), Math.Max(glassHi.z, c.z + hu));
        }
    }

    private void GlassCuts(float now)
    {
        if (paneGeo.Count == 0) return;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var parts = b.Parts;
            if (parts == null || parts.Count == 0 || parts[0]?.Body == null) continue;
            // (only bodies near the glass)
            Vector3 r = (Vector3)parts[0].Body.worldCenterOfMass;
            if (r.x < glassLo.x - 2.5f || r.x > glassHi.x + 2.5f || r.y < glassLo.y - 2.5f || r.y > glassHi.y + 2.5f || r.z < glassLo.z - 2.5f || r.z > glassHi.z + 2.5f) continue;
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null) continue;
                Vector3 p = (Vector3)rb.worldCenterOfMass, vel = (Vector3)rb.linearVelocity;
                for (int k = 0; k < paneGeo.Count; k++)
                {
                    var g = paneGeo[k];
                    Vector3 d = p - g.C;
                    if (Math.Abs(Dot(d, g.U)) > g.HU + 0.12f || Math.Abs(Dot(d, g.V)) > g.HV + 0.12f) { partSide.Remove((z.Pointer, k)); continue; }
                    float s = Dot(d, g.N), vn = Dot(vel, g.N);
                    bool crossed = partSide.TryGetValue((z.Pointer, k), out float was) && (was > 0f) != (s > 0f);
                    partSide[(z.Pointer, k)] = s;
                    if (Math.Abs(s) > 0.6f) continue;
                    bool broken = g.P.Broken;
                    float speed = vel.magnitude;
                    if (!broken)
                    {
                        bool coming = Math.Abs(s) < 0.32f && s * vn < 0f && Math.Abs(vn) > 2.2f;
                        if (!coming && !(crossed && Math.Abs(vn) > 1.2f)) continue;
                        Vector3 way = speed > 0.1f ? vel / speed : g.N * (s > 0f ? -1f : 1f);
                        try { Glass1081.Break(g.P, true, way); } catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: a pane couldn't be broken: {e.Message}"); continue; }
                        g.BrokeAt = now;
                        thrownBrokeSL++; glassBrokeAll++;
                        OpenBrokenPanes();
                        // him: this part and the others of his close to the pane
                        int cuts = 0;
                        for (int j = 0; j < parts.Count; j++)
                        {
                            var zj = parts[j];
                            if (zj?.Body == null || cutThrough.Contains((zj.Pointer, k))) continue;
                            Vector3 pj = (Vector3)zj.Body.worldCenterOfMass, dj = pj - g.C;
                            if (j != i && (Math.Abs(Dot(dj, g.N)) > 0.4f || Math.Abs(Dot(dj, g.U)) > g.HU + 0.1f || Math.Abs(Dot(dj, g.V)) > g.HV + 0.1f)) continue;
                            cutThrough.Add((zj.Pointer, k));
                            if (CutByGlass(b, zj, pj, way, Math.Max(speed, 2.2f), j == i ? 1f : 0.7f, now)) cuts++;
                        }
                        if (Settings.DebugLog.Value || hazLogs < 6) { hazLogs++; Plugin.L.LogInfo($"Sanguine: body {b.Id} thrown through {(g.Window ? "a window" : "a cooler door")} at {speed:0.0} m/s ({z.name} first): the pane broken, {cuts} cuts of glass on him"); }
                    }
                    else if (now - g.BrokeAt < 1.5f && (crossed || Math.Abs(s) < 0.12f) && !cutThrough.Contains((z.Pointer, k)) && speed > 1f)
                    {
                        cutThrough.Add((z.Pointer, k));
                        if (Rand() < 0.6f) CutByGlass(b, z, p, speed > 0.1f ? vel / speed : g.N, speed, 0.55f, now);
                    }
                }
            }
        }
    }

    private bool CutByGlass(RagdollBody b, HitZone z, Vector3 p, Vector3 way, float speed, float k, float now)
    {
        if (!GashesOn) return false;
        var reg = z.Region;
        int id = b.Id;
        bool head = reg == BodyRegion.Head;
        if (head && headStates.TryGetValue(id, out var hs) && (hs.Done != 0 || hs.Off)) return false;
        if (!head && !Trunkish(reg) && reg != BodyRegion.UpperArm && reg != BodyRegion.Forearm && reg != BodyRegion.Thigh && reg != BodyRegion.Shin) return false;
        if (tornStates.TryGetValue((id, z.Index), out var ts) && ts.Done > 0) return false;
        var tissue = HumanoidTissue.Of(b);
        if (tissue == null) return false;
        // where his skin met the glass (the side going first)
        if (!SkinHit(tissue, z, p, way * -1f, 0.30f, 0.16f, out Vector3 r0, out _)) return false;
        bool trunk = Trunkish(reg);
        int chain = HumanoidTissue.ChainOf(z);
        // (owner: "should cut him more") 2-3 gaping cuts a part (the axe's wide look), 0.8-3 cm deep by speed, the first one longest
        int lines = 2 + (Rand() < 0.5f * k ? 1 : 0), made = 0;
        Vector3 t0 = Unit(Cross(way, RandomDir()));
        OpenWound o = null;
        for (int c = 0; c < lines; c++)
        {
            float len = (trunk ? 0.10f + 0.12f * Rand() : head ? 0.05f + 0.04f * Rand() : 0.07f + 0.08f * Rand()) * (c == 0 ? 1f : 0.55f + 0.3f * Rand()) * (0.8f + 0.2f * k);
            Vector3 t = c == 0 ? t0 : Unit(t0 + RandomDir() * 0.6f);
            Vector3 mid = p + (c == 0 ? Vector3.zero : Unit(Cross(way, t)) * ((Rand() - 0.5f) * (trunk ? 0.12f : 0.06f)) + t * ((Rand() - 0.5f) * len * 0.5f));
            Vector3 ra = r0, rb = r0;
            bool okA = SkinHit(tissue, z, mid + t * (len * 0.5f), way * -1f, 0.30f, 0.16f, out Vector3 rau, out _);
            bool okB = SkinHit(tissue, z, mid - t * (len * 0.5f), way * -1f, 0.30f, 0.16f, out Vector3 rbu, out _);
            if (okA) ra = rau;
            if (okB) rb = rbu;
            if (!okA && !okB) continue;
            if ((ra - rb).magnitude < 0.01f) { if (okA) rb = r0; else ra = r0; }
            if ((ra - rb).magnitude < 0.008f) continue;
            float deep = Math.Clamp(0.006f + 0.004f * speed, 0.008f, 0.03f) * k * (c == 0 ? 1f : 0.6f) * (0.75f + 0.5f * Rand());
            if (o == null)
                foreach (var q in opens)
                    if (q.Gash && q.Id == id && q.Body == b.Pointer && q.Chain == chain && q.Into == null && q.Kind != 6 && NearCuts(q, r0, ra, rb, 0.06f)) { o = q; break; }
            if (o == null)
            {
                opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = z.Index, Chain = chain, Zone = z, Rest = (ra + rb) * 0.5f, Seed = 0.05f + 0.9f * Rand(), Gash = true, Kind = 2, Why = "glass", Weapon = "glass" });
                o.Cuts.Add((ra, rb, deep, 1));
            }
            else AddCut(o, ra, rb, deep, true);
            o.Wide = Math.Max(o.Wide, (ra - rb).magnitude * 0.5f);
            made++;
        }
        if (o == null || made == 0) return false;
        o.Places.Add((r0, 2f));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Hold = true;
        o.Hits++;
        o.Score = Math.Max(o.Score, 1f);
        o.Hard = Math.Max(o.Hard == 1f ? 0f : o.Hard, 0.9f);
        o.LastAt = now;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));      // (162: never set: the glass cuts were never made)
        // blood off it
        Vector3 at = HumanoidTissue.FromRest60(z, r0);
        if (IsFiniteV(at))
            for (int n = 0, m = 6 + (int)(8f * k * Rand()); n < m; n++)
                if (FlyBudget()) Droplets.Launch(at, way * (0.3f * speed) + RandomDir() * (0.6f + 1.2f * Rand()), 0.002f + 0.003f * Rand(), BloodDroplets.Kind.Spray, 0.03f + 0.08f * Rand());
        glassCutsSL++; glassCutsAll++;
        return true;
    }

    // ---- hits ----
    private Hazard HazardOf(IntPtr g0, IntPtr g1, IntPtr g2)
    {
        if (g0 != IntPtr.Zero && hazardOf.TryGetValue(g0, out var h)) return h;
        if (g1 != IntPtr.Zero && hazardOf.TryGetValue(g1, out h)) return h;
        if (g2 != IntPtr.Zero && hazardOf.TryGetValue(g2, out h)) return h;
        return null;
    }

    private void HazardHits(float now)
    {
        for (int i = recentLineHits.Count - 1; i >= 0; i--) if (now - recentLineHits[i].At > 0.6f) recentLineHits.RemoveAt(i);
        if (hazShots.Count == 0 && hazMarks.Count == 0) return;
        float e = GunPerShot();
        foreach (var s in hazShots)
        {
            if (glassLines.Count < 80) glassLines.Add((s.From, s.Dir, now));
            Vector3 from = s.From;
            float far = s.Far;
            for (int tries = 0; tries < 3; tries++)
            {
                if (!Physics.Raycast(from, s.Dir, out RaycastHit hit, far, unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore)) break;
                var col = hit.collider;
                Vector3 p = hit.point;
                if (IsPlayersOwn(col)) { far -= (p - from).magnitude + 0.01f; from = p + s.Dir * 0.01f; if (far <= 0f) break; continue; }
                recentLineHits.Add((p, now));
                var t = col.transform;
                var pa = t.parent;
                var h = HazardOf(t.gameObject.Pointer, pa != null ? pa.gameObject.Pointer : IntPtr.Zero, pa != null && pa.parent != null ? pa.parent.gameObject.Pointer : IntPtr.Zero);
                if (h != null) HitHazard(h, p, hit.normal, s.Dir, s.Pellet, e, now);
                else if (((Vector3)hit.normal).y > 0.6f) SparkOnGround(p, s.Pellet, now);
                break;
            }
        }
        hazShots.Clear();
        foreach (var m in hazMarks)
        {
            bool seen = false;
            foreach (var q in recentLineHits) if ((q.P - m.P).sqrMagnitude < 0.012f) { seen = true; break; }
            if (seen) continue;
            var h = HazardOf(m.G0, m.G1, m.G2);
            if (h != null) HitHazard(h, m.P, m.N, -m.N, false, e, now);
            else if (m.N.y > 0.6f) SparkOnGround(m.P, false, now);
        }
        hazMarks.Clear();
    }

    private void HitHazard(Hazard h, Vector3 p, Vector3 n, Vector3 dir, bool pellet, float e, float now)
    {
        if (h.Gone) return;
        hazHitsSL++;
        float add = h.Kind switch
        {
            KPump => pellet ? 0.05f : (e > 0f ? Math.Clamp(0.14f + e / 8000f, 0.16f, 0.5f) : 0.25f),
            KTank => pellet ? 0.12f : (e > 0f ? Math.Clamp(0.3f + e / 6000f, 0.3f, 0.8f) : 0.45f),
            _ => pellet ? 0.15f : 0.4f,
        };
        h.Hurt += add;
        var fx = LabEffects.Live;
        if (h.Metal && fx != null) { try { fx.FragmentSpark(p, n, dir, 3f); } catch { } }
        if (h.Metal && now - h.SoundAt > 0.06f) { h.SoundAt = now; HazSound(HazardSound.Ping, p, pellet ? 0.25f : 0.45f, 22f); }
        // a hole where it holds fuel or gas (a pump: its housing, not the concrete under it)
        bool holds = h.Kind != KPump || p.y - h.Base.y > 0.27f;
        bool left = h.Kind == KTank ? h.Gas > 0f : h.Fuel > 0f;
        if (holds && left)
        {
            Vector3 lp = (Vector3)h.Tr.InverseTransformPoint(p), ln = ((Vector3)h.Tr.InverseTransformDirection(n)).normalized;
            Leak near = null;
            foreach (var l in h.Leaks) if ((l.LP - lp).sqrMagnitude < 0.15f * 0.15f) { near = l; break; }
            if (near != null) near.Rate = Math.Min(near.Rate * 1.35f, 120f);
            else if (h.Leaks.Count < 3 && (!pellet || Rand() < 0.35f))
            {
                float rate = h.Kind switch { KPump => 32f + 22f * Rand(), KTank => 1f, _ => 22f + 12f * Rand() };
                var l = new Leak { LP = lp, LN = ln, Rate = rate };
                h.Leaks.Add(l);
                hazLeaksSL++;
                if (h.Lit) MakeJet(h, l);
            }
        }
        // a round off its metal: sparks light what leaks
        if (h.Oxy && h.Leaks.Count > 0 && !h.Rocket && h.Gas > 0f) { StartRocket(h, now); HazSound(HazardSound.Whoosh, h.Mid, 0.8f, 30f, 1.25f); }
        float spark = !h.Metal || h.Oxy ? 0f : h.Kind == KTank ? (pellet ? 0.10f : 0.30f) : (pellet ? 0.07f : 0.22f);
        if (!h.Lit && h.Leaks.Count > 0 && Rand() < spark) IgniteHazard(h, pellet ? "a spark off a pellet" : "a spark off a round", now);
        else if (!h.Lit && h.Hurt >= (h.Oxy ? 1.9f : 1f)) IgniteHazard(h, "shot to pieces", now);
        if (Settings.DebugLog.Value && hazLogs < 24)
        {
            hazLogs++;
            Plugin.L.LogInfo($"Sanguine: {h.Name} hit by a {(pellet ? "pellet" : "round")} ({e:0} J a shot): hurt {h.Hurt * 100f:0}%, {h.Leaks.Count} holes {(h.Kind == KTank ? $"(gas left {h.Gas:0} s)" : $"(fuel left {h.Fuel:0} ml)")}{(h.Lit ? ", burning" : "")}");
        }
    }

    // a round on the ground: may light fuel lying there
    private void SparkOnGround(Vector3 p, bool pellet, float now)
    {
        foreach (var f in fuelSpots)
        {
            if (f.Lit || (f.P - p).sqrMagnitude > f.R * f.R) continue;
            if (Rand() < (pellet ? 0.04f : 0.12f)) LightSpot(f, "a round sparked on the ground in it", now);
            return;
        }
    }

    private void HazardBlasts(float now)
    {
        if (hazBlasts.Count == 0) return;
        foreach (var b in hazBlasts)
        {
            shardBlasts.Add((b, now));
            foreach (var h in hazards)
            {
                if (h.Gone) continue;
                float d = (h.Mid - b).magnitude;
                if (d > 7f) continue;
                float add = h.Kind switch { KPump => (6.5f - d) / 3.2f, KTank => (5f - d) / 1.8f, _ => (4.5f - d) / 2f };
                if (add <= 0f) continue;
                h.Hurt += add;
                if (!h.Lit && (h.Hurt >= 1f || (h.Kind != KTank && d < 4f) || (h.Leaks.Count > 0 && !h.Oxy))) IgniteHazard(h, $"a blast {d:0.0} m off", now);
            }
            foreach (var f in fuelSpots)
                if (!f.Lit && (f.P - b).magnitude < 5f + f.R) LightSpot(f, "a blast", now);
        }
        hazBlasts.Clear();
    }

    // ---- fire ----
    private void FindFiresNow()
    {
        firesNow.Clear();
        try
        {
            var all = FireSource.All;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var f = all[i];
                if (f == null || f.WasCollected || !f.Lit || f.Cold919) continue;
                Vector3 p = (Vector3)f.transform.position;
                float r = f.Radius;
                if (f.Chamber) { Vector3 half = (Vector3)f.Half; r = Math.Max(half.x, half.z) + 0.1f; }
                if (!float.IsFinite(r) || r <= 0f) r = 0.5f;
                firesNow.Add((p, Math.Clamp(r, 0.15f, 4f)));
            }
        }
        catch { }
        foreach (var h in heats) if (h.Part) firesNow.Add((h.P, 0.35f));
    }

    private float NearestFire(Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var f in firesNow)
        {
            var d = f.P - p;
            float dy = Math.Abs(d.y);
            float dist = MathF.Sqrt(d.x * d.x + d.z * d.z) - f.R;
            if (dy > 1.6f) dist += dy - 1.6f;
            best = Math.Min(best, dist);
        }
        return best;
    }

    private void CookAndSpread(float now)
    {
        foreach (var h in hazards)
        {
            if (h.Gone) continue;
            if (h.Lit) continue;
            Vector3 at = h.Kind == KPump ? h.Base + new Vector3(0f, 0.3f, 0f) : h.Mid;
            float d = NearestFire(at);
            float reach = h.Kind switch { KPump => 0.9f, KTank => 0.6f, _ => 0.5f };
            if (d > reach) continue;
            // in the fire: what leaks catches at once, else it heats up until it gives
            if (h.Leaks.Count > 0) { IgniteHazard(h, "fire reached what leaks out of it", now); continue; }
            h.Hurt += h.Kind switch { KPump => 0.006f, KTank => 0.012f, _ => 0.016f };
            if (h.Hurt >= 1f) { hazCookedSL++; IgniteHazard(h, "cooked in a fire", now); }
        }
        foreach (var f in fuelSpots)
        {
            if (f.Lit) continue;
            if (NearestFire(f.P) < f.R + 0.25f) LightSpot(f, "a fire reached it", now);
        }
    }

    private void IgniteHazard(Hazard h, string why, float now)
    {
        if (h.Lit || h.Gone) return;
        h.Lit = true; h.LitAt = now; h.LitWhy = why;
        hazLitSL++;
        float k = Math.Clamp(h.Hurt, 0f, 1f);
        float fuse = h.Kind switch
        {
            KPump => 7f - 4f * k + 2f * Rand(),
            KTank => 2.5f + 2.5f * Rand(),
            _ => h.Metal ? 5f + 3f * Rand() : 6f + 4f * Rand(),
        };
        if (h.Hurt >= 1.6f) fuse = 0.4f + 0.8f * Rand();          // (blasted close by: it goes almost at once)
        h.BlowAt = now + fuse;
        // nothing open yet (a fire, a blast): a seal gives at its top
        if (h.Leaks.Count == 0)
        {
            Vector3 lp = h.Kind switch { KPump => new Vector3(0.26f, 1.5f, (Rand() - 0.5f) * 0.6f), KTank => new Vector3(0f, h.Oxy ? 0.6f : 0.55f, 0f), _ => new Vector3(0f, 0.38f, 0f) };
            Vector3 ln = h.Kind == KPump ? new Vector3(1f, 0.2f, 0f).normalized : new Vector3(0f, 1f, 0f);
            h.Leaks.Add(new Leak { LP = lp, LN = ln, Rate = h.Kind == KPump ? 30f : 20f });
        }
        foreach (var l in h.Leaks) MakeJet(h, l);
        HazSound(HazardSound.Whoosh, h.Mid, 0.7f, 30f);
        // a propane tank may take off
        if (h.Kind == KTank && !h.Oxy && Rand() < 0.3f)
        {
            Vector3 n = ((Vector3)h.Tr.TransformDirection(h.Leaks[0].LN)).normalized;
            if (Math.Abs(n.y) < 0.8f) StartRocket(h, now);
        }
        if (Settings.DebugLog.Value)
            Plugin.L.LogInfo($"Sanguine: {h.Name} CAUGHT FIRE ({why}; hurt {h.Hurt * 100f:0}%): {h.Leaks.Count} holes burning{(h.Rocket ? ", IT TAKES OFF" : "")}, {(h.Rocket ? "bursts where it hits" : $"blows in {fuse:0.0} s")}");
    }

    // a burning jet out of a hole (the game's fire in a box, turned along the hole)
    private void MakeJet(Hazard h, Leak l)
    {
        if (l.Jet != null) return;
        try
        {
            var holder = new GameObject("Sanguine fire jet");
            holder.transform.SetParent(h.Tr, false);
            holder.transform.localPosition = l.LP;
            holder.transform.localRotation = Quaternion.LookRotation(l.LN);
            float len = h.Kind switch { KPump => 0.32f, KTank => 0.42f, _ => 0.18f };
            FireSource.Box(holder.transform, new UnityEngine.Vector3(0f, 0f, len), new UnityEngine.Vector3(len * 0.42f, len * 0.42f, len), h.Kind == KCan ? 0.8f : 1.15f);
            l.Jet = holder;
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: a fire jet on {h.Name} couldn't be lit: {e.Message}"); }
    }

    private void StartRocket(Hazard h, float now)
    {
        try
        {
            var rb = new Rigidbody(h.Go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            rb.mass = h.Oxy ? 17f : 14f;
            if (h.Oxy) { rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; HospitalLoose(h.Tr); h.Blows = new Steel { T = h.Tr, Rb = rb, Col = HpCol(h.Tr), Name = "an oxygen bottle", Mass = 17f, R = 0.13f }; }
            rb.angularVelocity = new UnityEngine.Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * 4f;
            h.Body = rb;
            h.Rocket = true;
            h.ThrustUntil = now + (h.Oxy ? h.Gas : 1.4f + Rand());
            h.BlowAt = h.ThrustUntil + 1.5f;
            hazRocketsSL++; rocketsAll++;
        }
        catch (Exception e) { h.Rocket = false; if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: {h.Name} couldn't take off: {e.Message}"); }
    }

    private void StepHazards(float dt, float now)
    {
        foreach (var h in hazards)
        {
            if (h.Gone || h.Go == null || h.Go.WasCollected) continue;
            if (h.Lit)
            {
                if (h.Rocket && h.Body != null)
                {
                    float speed = ((Vector3)h.Body.linearVelocity).magnitude;
                    if (now < h.ThrustUntil && h.Leaks.Count > 0)
                    {
                        Vector3 way = -((Vector3)h.Tr.TransformDirection(h.Leaks[0].LN)).normalized + new Vector3(0f, 0.25f, 0f);
                        h.Body.linearVelocity = (UnityEngine.Vector3)((Vector3)h.Body.linearVelocity + way * (24f * dt));
                        h.Body.angularVelocity = (UnityEngine.Vector3)((Vector3)h.Body.angularVelocity + new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * (10f * dt));
                    }
                    bool hitSomething = now - h.LitAt > 0.35f && h.LastSpeed - speed > 5f;
                    h.LastSpeed = speed;
                    if (hitSomething) { ExplodeHazard(h, "it hit something in flight", now); continue; }
                }
                if (now - h.SoundAt > 2.2f) { h.SoundAt = now; HazSound(HazardSound.Roar, h.Mid, h.Kind == KPump ? 0.55f : 0.4f, 28f); }
                if (h.Kind == KTank) h.Gas -= dt; else h.Fuel -= dt * 40f;
                if (now >= h.BlowAt) ExplodeHazard(h, h.LitWhy, now);
                continue;
            }
            if (h.Leaks.Count == 0) continue;
            if (h.Oxy && h.Body != null && !h.Body.WasCollected) FlyBottle(h, dt, now);
            if (h.Kind == KTank)
            {
                // gas: a white jet hissing out
                if (h.Gas <= 0f) continue;
                h.Gas -= dt;
                foreach (var l in h.Leaks)
                {
                    Vector3 p = (Vector3)h.Tr.TransformPoint(l.LP), n = ((Vector3)h.Tr.TransformDirection(l.LN)).normalized;
                    l.Due += dt * 40f;
                    while (l.Due >= 1f)
                    {
                        l.Due -= 1f;
                        Vector3 j = new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f);
                        FxBit(3, p + n * 0.02f, n * (2.6f + 1.6f * Rand()) + j * 0.7f, 0.35f + 0.45f * Rand(), 0.025f + 0.035f * Rand());
                    }
                }
                if (now - h.SoundAt > 2f) { h.SoundAt = now; HazSound(HazardSound.Hiss, h.Mid, 0.4f, 18f); }
                continue;
            }
            // fuel spraying out
            if (h.Fuel <= 0f) continue;
            foreach (var l in h.Leaks)
            {
                Vector3 p = (Vector3)h.Tr.TransformPoint(l.LP), n = ((Vector3)h.Tr.TransformDirection(l.LN)).normalized;
                l.Due += dt * l.Rate / FuelDropMl;
                h.Fuel -= dt * l.Rate;
                hazFuelSL += dt * l.Rate;
                while (l.Due >= 1f && waterDrops.Count < MaxWaterDrops)
                {
                    l.Due -= 1f;
                    float sp = h.Kind == KPump ? 2.2f + 1.6f * Rand() : 0.7f + 0.7f * Rand();
                    Vector3 j = new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f);
                    waterDrops.Add(new WaterDrop
                    {
                        P = p + n * 0.02f, V = (n + j * 0.22f) * sp + new Vector3(0f, 0.25f, 0f),
                        Size = 0.003f + 0.003f * Rand(), Ml = FuelDropMl, Fuel = true
                    });
                }
                if (l.Due > 4f) l.Due = 4f;
            }
            if (now - h.SoundAt > 2f) { h.SoundAt = now; HazSound(HazardSound.Gush, h.Mid, 0.3f, 15f); }
        }
    }

    // (161) an oxygen bottle with a hole in it: two hundred bar go out of it, it goes the other way, off walls, doors and whoever is there, till it is empty
    private void FlyBottle(Hazard h, float dt, float now)
    {
        var rb = h.Body;
        Vector3 v = rb.linearVelocity, was = h.Blows?.V ?? v;
        float speed = v.magnitude;
        if (h.Gas > 0f)
        {
            Vector3 n = ((Vector3)h.Tr.TransformDirection(h.Leaks[0].LN)).normalized, p = h.Tr.TransformPoint(h.Leaks[0].LP);
            float k = Math.Clamp(h.Gas / 1.2f, 0.15f, 1f);
            var acc = n * (-34f * k) + new Vector3(0f, 5f * k, 0f);
            if (speed > 15f) acc = acc - v * 2.5f;
            Drive(rb, acc, dt);
            rb.angularVelocity = (UnityEngine.Vector3)((Vector3)rb.angularVelocity + (new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * 30f + Cross(p - (Vector3)rb.worldCenterOfMass, n * -1f) * 14f) * (k * dt));
            rb.WakeUp();
        }
        else if (h.SpentAt == 0f) { h.SpentAt = now; HpSay($"{h.Name} is empty"); }
        if (h.Blows == null) return;
        float hit = was.magnitude;
        if (hit - speed > 2.5f && now - h.SoundAt > 0.1f) { h.SoundAt = now - 1.6f; HazSound(HazardSound.Clank, h.Mid, Math.Clamp(hit / 12f, 0.3f, 0.9f), 28f, 1.15f); try { LabEffects.Live?.FragmentSpark(rb.worldCenterOfMass, UnityEngine.Vector3.up, Unit(v), 3f); } catch { } }
        if (Math.Max(hit, speed) > 3f) SteelStrikes(h.Blows, rb.worldCenterOfMass, hit > speed ? was : v, hit - speed, now);
        h.Blows.V = v;
    }

    // ---- blowing up ----
    private void ExplodeHazard(Hazard h, string why, float now)
    {
        if (h.Gone) return;
        h.Gone = true;
        Vector3 mid = h.Mid, foot = h.Kind == KPump ? h.Base : (Vector3)h.Tr.position;
        var rot = h.Tr.rotation;
        foreach (var l in h.Leaks) if (l.Jet != null) { try { Object.Destroy(l.Jet); } catch { } l.Jet = null; }
        try { h.Go.SetActive(false); } catch { }
        var fx = LabEffects.Live;
        var up = new UnityEngine.Vector3(0f, 1f, 0f);
        float charge = h.Kind switch { KPump => 3.0f, KTank => h.Oxy ? 0.9f : 1.4f, _ => h.Metal ? 0.5f : 0f };
        if (charge >= 2f) HugeBlastAt = Time.time;
        if (charge > 0f && fx != null) { try { FragBlast.Detonate(fx, mid, up, charge, MathF.Cbrt(charge)); } catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: the game's blast for {h.Name} failed: {e.Message}"); } }
        float igR = h.Kind switch { KPump => 3.2f, KTank => 2.0f, _ => 1.3f };
        try { Grenades1065.Ignite(mid, igR, h.Kind == KPump ? 14f : 9f); } catch { }
        try { Grenades1065.Smoke(mid + new Vector3(0f, 1.2f, 0f), h.Kind == KPump ? 16 : 6, h.Kind == KPump ? 1.4f : 0.7f, h.Kind == KPump ? 1.4f : 0.8f, h.Kind == KPump ? 12f : 6f, new Color(0.07f, 0.06f, 0.055f)); } catch { }
        // a fireball (the game's fire filling a box for a moment)
        RootFire(mid + new Vector3(0f, 0.5f, 0f), h.Kind == KPump ? new Vector3(1.3f, 1.1f, 1.3f) : h.Kind == KTank ? new Vector3(0.75f, 0.7f, 0.75f) : new Vector3(0.45f, 0.4f, 0.45f), 2f, now + (h.Kind == KPump ? 1.1f : 0.7f));
        // the floor under it burns
        Vector3 floor = foot;
        if (Physics.Raycast(mid, new Vector3(0f, -1f, 0f), out RaycastHit fh, 4f, SurfacesMask(), QueryTriggerInteraction.Ignore)) floor = fh.point;
        if (h.Kind != KTank)
        {
            float r = h.Kind == KPump ? 1.8f + 0.8f * Math.Clamp(h.Fuel / 9000f, 0f, 1f) : 1.2f;
            PoolFire(floor, r, h.Kind == KPump ? 40f : 18f, h.Kind == KPump ? 1.6f : 1.2f, now);
        }
        foreach (var f in fuelSpots) if (!f.Lit && (f.P - mid).magnitude < (h.Kind == KPump ? 5f : 2.5f) + f.R) LightSpot(f, $"{h.Name} blew up", now);
        // what is left, soot, pieces
        int pieces = 0;
        if (h.Kind == KPump)
        {
            var wreck = PlacePart("Pump wreck", foot, rot);
            if (wreck != null)
                AttachFire(wreck.transform, new Vector3(0f, 0.55f, 0f), new Vector3(0.32f, 0.45f, 0.55f), 1.2f, now + 60f + 30f * Rand());
            PlacePart("Scorch", foot, rot);
            foreach (var (name, n) in new[] { ("Cap", 1), ("Panel", 2), ("Block", 1), ("Sheet", 3), ("Hose", 1) })
                for (int i = 0; i < n; i++)
                {
                    bool burning = pieces < 2 && Rand() < 0.5f;
                    if (ThrowPart(name, mid + new Vector3(Rand() - 0.5f, Rand() * 0.6f, Rand() - 0.5f) * 0.6f, 3f + 5f * Rand(), 3f + 4f * Rand(),
                              name == "Cap" ? 25f : name == "Panel" ? 12f : name == "Block" ? 18f : 4f, burning, now)) pieces++;
                }
            pumpsBlown++;
        }
        else if (h.Kind == KTank)
        {
            PlacePart("Scorch small", floor, Quaternion.Euler(0f, 360f * Rand(), 0f));
            foreach (var name in new[] { "Tank shard", "Tank shard", "Tank shard small", Rand() < 0.6f ? "Tank shard small" : "Tank valve", "Tank valve" })
                if (ThrowPart(name, mid + new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * 0.2f, 1.5f + 4f * Rand(), 6f + 7f * Rand(), name == "Tank valve" ? 0.6f : 1.5f, false, now)) pieces++;
            tanksBurst++;
        }
        else
        {
            PlacePart("Scorch small", floor, Quaternion.Euler(0f, 360f * Rand(), 0f));
            cansBurst++;
        }
        hazDebrisSL += pieces;
        hazBlownSL++;
        if (Settings.DebugLog.Value || h.Kind == KPump)
            Plugin.L.LogInfo($"Sanguine: {h.Name} BLEW UP ({why}; burnt {now - h.LitAt:0.0} s): the game's blast at {charge:0.0}x a grenade, CARLs within {igR:0.0} m set alight, {pieces} pieces thrown, fuel left in it {Math.Max(0f, h.Fuel):0} ml");
    }

    private GameObject PlacePart(string part, Vector3 p, Quaternion q)
    {
        if (hazRoot == null || !hazParts.TryGetValue(part, out var t) || t == null) return null;
        try
        {
            var go = new GameObject(Object.Instantiate((Object)t, hazRoot, false).Pointer);
            go.transform.position = p;
            go.transform.rotation = q;
            go.SetActive(true);
            return go;
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: '{part}' couldn't be put in: {e.Message}"); return null; }
    }

    private bool ThrowPart(string part, Vector3 p, float upSpeed, float outSpeed, float mass, bool burning, float now)
    {
        var go = PlacePart(part, p, Quaternion.Euler(360f * Rand(), 360f * Rand(), 360f * Rand()));
        if (go == null) return false;
        try
        {
            var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            rb.mass = mass;
            float a = Rand() * MathF.PI * 2f;
            rb.linearVelocity = new UnityEngine.Vector3(MathF.Cos(a) * outSpeed, upSpeed, MathF.Sin(a) * outSpeed);
            rb.angularVelocity = new UnityEngine.Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * 18f;
            var s = new HazPart { Go = go, Rb = rb, Born = now, EndAt = now + 8f };
            hazSpawned.Add(s);
            if (burning) AttachFire(go.transform, new Vector3(0f, 0f, 0f), new Vector3(0.14f, 0.12f, 0.14f), 0.7f, now + 8f + 7f * Rand());
            return true;
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: '{part}' couldn't be thrown: {e.Message}"); return false; }
    }

    // the game's fire in a box, going with what it is on, put out after a while
    private void AttachFire(Transform on, Vector3 centre, Vector3 half, float intensity, float until)
    {
        try
        {
            var holder = new GameObject("Sanguine fire");
            holder.transform.SetParent(on, false);
            FireSource.Box(holder.transform, centre, half, intensity);
            hazSpawned.Add(new HazPart { Go = holder, EndAt = until });
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: a fire couldn't be lit: {e.Message}"); }
    }

    private void RootFire(Vector3 at, Vector3 half, float intensity, float until)
    {
        try
        {
            var holder = new GameObject("Sanguine fireball");
            holder.transform.position = at;
            FireSource.Box(holder.transform, new Vector3(0f, 0f, 0f), half, intensity);
            hazSpawned.Add(new HazPart { Go = holder, EndAt = until, RootFire = true });
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: a fireball couldn't be lit: {e.Message}"); }
    }

    private FireSource PoolFire(Vector3 at, float r, float life, float intensity, float now)
    {
        try
        {
            var f = FireSource.Pool(at, r, life, intensity);
            if (f != null) hazSpawned.Add(new HazPart { Go = f.gameObject, EndAt = now + life + 5f, RootFire = true });
            return f;
        }
        catch (Exception e) { if (hazLogs++ < 24) Plugin.L.LogWarning($"Sanguine: a pool of fire couldn't be lit: {e.Message}"); return null; }
    }

    private void StepSpawned(float now)
    {
        for (int i = hazSpawned.Count - 1; i >= 0; i--)
        {
            var s = hazSpawned[i];
            if (s.Go == null || s.Go.WasCollected) { hazSpawned.RemoveAt(i); continue; }
            if (s.Rb != null)
            {
                // a piece landing: a clank (twice at most)
                float sp = ((Vector3)s.Rb.linearVelocity).magnitude;
                if (s.Clanks < 2 && now - s.Born > 0.15f && s.LastSpeed - sp > 2.5f) { s.Clanks++; HazSound(HazardSound.Clank, (Vector3)s.Go.transform.position, Math.Min(0.6f, 0.15f + s.LastSpeed * 0.06f), 22f); }
                s.LastSpeed = sp;
                if (now >= s.EndAt) { hazSpawned.RemoveAt(i); continue; }     // (the piece stays; only no longer listened to)
                continue;
            }
            if (now >= s.EndAt) { try { Object.Destroy(s.Go); } catch { } hazSpawned.RemoveAt(i); }
        }
    }

    // ---- spilt fuel ----
    private void FuelLanded(Vector3 at, Vector3 n, float ml, float now)
    {
        if (!HazardsLive || n.y < 0.5f) return;
        FuelSpot best = null;
        float bd = float.MaxValue;
        foreach (var f in fuelSpots)
        {
            float d = (f.P - at).magnitude;
            if (d < Math.Max(0.45f, f.R) && d < bd) { bd = d; best = f; }
        }
        if (best == null && fuelSpots.Count >= 48)
            foreach (var f in fuelSpots) { float d = (f.P - at).magnitude; if (d < bd) { bd = d; best = f; } }
        if (best == null) { fuelSpots.Add(best = new FuelSpot { P = at }); }
        else if (!best.Lit) best.P = (best.P * best.Ml + at * ml) / Math.Max(1e-3f, best.Ml + ml);
        if (best.Lit)
        {
            // onto a burning puddle: it burns longer, and wider
            if (best.Fire != null && !best.Fire.WasCollected) { try { best.Fire.Life += ml / 45f; best.Until += ml / 45f; } catch { } }
            return;
        }
        best.Ml += ml;
        best.R = Math.Clamp(MathF.Sqrt(best.Ml * 1e-3f / MathF.PI) * 1.2f, 0.25f, 2.6f);
    }

    private void LightSpot(FuelSpot f, string why, float now)
    {
        if (f.Lit) return;
        f.Lit = true; f.LitAt = now;
        float life = Math.Clamp(f.Ml / 45f, 5f, 50f);
        f.Fire = PoolFire(f.P, f.R * 1.1f, life, 1.3f, now);
        f.Until = now + life;
        try { Grenades1065.Ignite(f.P, f.R, 8f); } catch { }
        HazSound(HazardSound.Whoosh, f.P, Math.Clamp(0.2f + f.Ml / 3000f, 0.2f, 0.6f), 25f);
        spotsLitSL++;
        if (Settings.DebugLog.Value && hazLogs < 40) { hazLogs++; Plugin.L.LogInfo($"Sanguine: spilt fuel caught fire ({why}): {f.Ml:0} ml over {f.R:0.0} m, burning {life:0} s"); }
        f.Ml = 0f;
    }

    // the puddles nearest the eye (8) to the surface shader: the rinse-water layer there is drawn as gasoline (CarlFlowFire.cginc FuelAt)
    private bool fuelShown;
    private static readonly string[] fuelNames = { "_CFFuel0", "_CFFuel1", "_CFFuel2", "_CFFuel3", "_CFFuel4", "_CFFuel5", "_CFFuel6", "_CFFuel7" };
    private void SetFuelLook()
    {
        if (fuelSpots.Count == 0) { if (fuelShown) { Shader.SetGlobalVector(Id("_CFFuelK"), default(UnityEngine.Vector4)); fuelShown = false; } return; }
        CameraPos(out Vector3 cam);
        var near = new List<FuelSpot>(fuelSpots);
        near.Sort((a, b) => (a.P - cam).sqrMagnitude.CompareTo((b.P - cam).sqrMagnitude));
        int n = Math.Min(8, near.Count);
        for (int i = 0; i < n; i++)
        {
            var f = near[i];
            // (burning: its fuel is going; the water layer under it still dries for a while, so it stays tinted)
            Shader.SetGlobalVector(Id(fuelNames[i]), new UnityEngine.Vector4(f.P.x, f.P.y, f.P.z, f.R));
        }
        Shader.SetGlobalVector(Id("_CFFuelK"), new UnityEngine.Vector4(n, 0f, 0f, 0f));
        fuelShown = true;
    }

    private void StepFuel(float dt, float now)
    {
        for (int i = fuelSpots.Count - 1; i >= 0; i--)
        {
            var f = fuelSpots[i];
            if (f.Lit) { if (now > f.Until + 20f) fuelSpots.RemoveAt(i); continue; }     // (kept a while for its tint: the puddle's water dries after)
            f.Ml -= dt * (0.5f + 0.003f * f.Ml);          // (evaporates: a big puddle in ~5 minutes)
            if (f.Ml < 3f) fuelSpots.RemoveAt(i);
        }
    }

    // ---- sounds ----
    private void HazSound(int kind, Vector3 p, float vol, float range, float pitch = -1f)
    {
        if (hazSoundBroken) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            hazClips ??= new AudioClip[HazardSound.Kinds * HazardSound.Each];
            int v = rng.Next(HazardSound.Each), i = kind * HazardSound.Each + v;
            if (hazClips[i] == null)
            {
                var d = HazardSound.Make(kind, v);
                var clip = AudioClip.Create($"Sanguine hazard {kind}.{v}", d.Length, 1, HazardSound.Rate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(d), 0);
                hazClips[i] = clip;
            }
            PlayHeard(fx, hazClips[i], p, vol, pitch > 0f ? pitch : 0.92f + 0.16f * Rand(), range);
        }
        catch (Exception e)
        {
            hazSoundBroken = true;
            Plugin.L.LogWarning($"Sanguine: the gas station's hazards are silent in this game build: {e.Message}");
        }
    }

    private string HazardStatus()
    {
        if (!Settings.MapHazards.Value) return "gas station hazards off";
        if (hazMap == IntPtr.Zero) return hazBroken ? "gas station hazards broken (see the warning)" : "gas station hazards: not on that map";
        int leaking = 0, burning = 0, puddles = 0, puddlesLit = 0, broken = 0;
        foreach (var h in hazards) { if (h.Gone) continue; if (h.Lit) burning++; else if (h.Leaks.Count > 0) leaking++; }
        foreach (var f in fuelSpots) { if (f.Lit) puddlesLit++; else puddles++; }
        try { foreach (var w in winOwners) if (w != null) broken += Glass1081.BrokenOf(w); foreach (var c in coolOwners) if (c != null) broken += Glass1081.BrokenOf(c); } catch { }
        string s = $"gas station hazards: hit {hazHitsSL}x (holes made {hazLeaksSL}), leaking now {leaking}, burning now {burning}, caught fire {hazLitSL} (cooked in a fire {hazCookedSL}), " +
                   $"blew up {hazBlownSL} (in all: pumps {pumpsBlown}, propane tanks {tanksBurst} ({rocketsAll} took off), cans {cansBurst}; pieces thrown {hazDebrisSL}); " +
                   $"fuel spilt {hazFuelSL:0} ml, puddles {puddles} (burning {puddlesLit}, caught fire {spotsLitSL}); fires of ours {hazSpawned.Count}; " +
                   $"glass broken {broken} of {winPanes + coolPanes} panes (by CARLs thrown through {thrownBrokeSL}, cuts of glass on them {glassCutsSL}; in all {glassBrokeAll} / {glassCutsAll}; window blockers opened {blockersOpened}; {blockerHow}); {ShardStatus()}; {EggStatus()}";
        hazHitsSL = hazLeaksSL = hazLitSL = hazBlownSL = hazRocketsSL = hazCookedSL = spotsLitSL = hazDebrisSL = thrownBrokeSL = glassCutsSL = 0;
        hazFuelSL = 0f;
        return s;
    }
}
