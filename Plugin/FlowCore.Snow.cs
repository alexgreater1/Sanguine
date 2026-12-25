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
/// (178) The ski town ("Slay Bells", OurMaps.Snow; [Interaction] SnowHazards). Found by name in the map, as the editor (UnityProject/Assets/SanguineMaps/Editor/Snow*.cs)
/// put it there: the wood chipper and the snow blower (.Eater.cs), the ski lift (.Lift.cs), the frozen pond (.Pond.cs), the groomer (.Groomer.cs), Santa hats, presents,
/// icicles (.Festive.cs), what presses into the snow (.Tracks.cs); (179) the mountain: who falls down it (.Slope.cs), the sled run (.Sled.cs), the giant snowball (.Ball.cs), the avalanche
/// (.Avalanche.cs). This file: finding it all, the controls, the houses' doors, the fires, blood on what moves.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool SnowLive;
    private IntPtr snMap;
    private Transform snRoot, snHold;
    private bool snBroken;
    private int snErrors, snLogs, snStainsSL;
    private static int snDepositsSL;
    private string snHow = "";
    private readonly ControlBoard snBoard = new();
    private readonly Dictionary<string, GameObject> snParts = new();
    private readonly Dictionary<string, Transform> snAt = new();
    private readonly Dictionary<IntPtr, Collider> snCols = new();               // by their object
    private readonly Dictionary<IntPtr, MeshRenderer> snRends = new();

    // what the fluid never lies on (also in siteLoose, which the scans ask): machines, plates, presents -> what the blood stays on
    private static readonly Dictionary<IntPtr, Transform> snLoose = new();
    private static readonly List<(Vector3 P, Transform On, float Ml)> snBlood = new();

    /// <summary>blood laid on something of the town that moves: it goes along with it. true = taken care of here</summary>
    internal static bool SnowDeposit(Vector3 p, Collider c, float ml)
    {
        if (!SnowLive || c == null || snLoose.Count == 0) return false;
        try { if (!snLoose.TryGetValue(c.Pointer, out var on)) return false; snDepositsSL++; if (on != null && snBlood.Count < 64) snBlood.Add((p, on, ml)); return true; }
        catch { return false; }
    }
    internal static void PressSnowSwitch() { var s = self; if (s != null && SnowLive) s.PressBoard(s.snBoard); }

    private Transform SnAt(string n) => snAt.TryGetValue(n, out var t) ? t : null;
    private Collider SnCol(Transform t) => t != null && snCols.TryGetValue(t.gameObject.Pointer, out var c) ? c : null;
    private MeshRenderer SnRend(Transform t) => t != null && snRends.TryGetValue(t.gameObject.Pointer, out var r) ? r : null;
    private void SnLoose(Transform t, Transform on = null) { foreach (var c in SnColsOf(t)) { siteLoose.Add(c.Pointer); snLoose[c.Pointer] = on ?? t; } }
    // (several boxes may be on one object)
    private readonly List<(IntPtr Go, Collider C)> snAllCols = new();
    private readonly List<GameObject> snKeep = new();                          // (a wrapper let go of may come back at another address: those compared are kept)
    private List<Collider> SnColsOf(Transform t)
    {
        var l = new List<Collider>();
        if (t == null) return l;
        IntPtr go = t.gameObject.Pointer;
        foreach (var (g, c) in snAllCols) if (g == go) l.Add(c);
        return l;
    }
    private void SnSay(string what) { if (Settings.DebugLog.Value && snLogs++ < 180) Plugin.L.LogInfo("Sanguine: " + what); }

    // ======================================================================== each frame
    private void UpdateSnow(float dt, float now)
    {
        if (snBroken) { SnowLive = false; snBlood.Clear(); return; }
        try
        {
            var m = OurMaps.Snow;
            var live = m.Live;
            bool there = m.Ours && live != null && !live.WasCollected;
            StepTracks(there, dt, now);
            if (!there || !Settings.SnowHazards.Value)
            {
                if (snMap != IntPtr.Zero) DropSnow();
                SnowLive = false;
                snBlood.Clear();
                return;
            }
            if (live.Pointer != snMap) SetupSnow(live, now);
            SnowLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            if (dt <= 0f || (session != null && (session.InMenu || session.Paused))) return;
            dt = Math.Min(dt, 0.05f);
            // (each by itself: an error in one is no reason to stop the others)
            SnTry(0, "controls", now, () => { StepControls(snBoard, dt, now, SnowSwitched); StepDoors(dt, now); StepSquash(now); });
            SnTry(1, "wood chipper", now, () => StepEater(chipper, dt, now));
            SnTry(2, "snow blower", now, () => { StepBlowerWay(dt, now); StepEater(blower, dt, now); });
            SnTry(3, "ski lift", now, () => StepSkiLift(dt, now));
            SnTry(4, "pond", now, () => StepPond(dt, now));
            SnTry(5, "groomer", now, () => StepGroomer(dt, now));
            SnTry(6, "weapons on things", now, () => StepSnowMelee(now));
            SnTry(7, "hats", now, () => StepHats(dt, now));
            SnTry(8, "presents", now, () => StepPresents(dt, now));
            SnTry(9, "icicles", now, () => StepIcicles(dt, now));
            SnTry(10, "fires", now, () => StepSnowFires(dt, now));
            SnTry(11, "slope", now, () => StepSlope(dt, now));
            SnTry(12, "sleds", now, () => StepSleds(dt, now));
            SnTry(13, "snowball", now, () => StepBall(dt, now));
            SnTry(14, "avalanche", now, () => StepAvalanche(dt, now));
            snShots.Clear();
            snBlasts.Clear();
            foreach (var (p, t, ml) in snBlood)
            {
                if (t == null || t.WasCollected) continue;
                SplatOn(t, p, Math.Clamp(0.014f + 0.045f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.014f, 0.10f));
                snStainsSL++;
            }
            snBlood.Clear();
            ShowBlockBlood();
        }
        catch (Exception e)
        {
            snBlood.Clear(); snShots.Clear(); snBlasts.Clear();
            if (++snErrors < 4) { Plugin.L.LogWarning($"Sanguine: the ski town's hazards: {e}"); return; }
            snBroken = true;
            SnowLive = false;
            Plugin.L.LogWarning($"Sanguine: the ski town's hazards turned off: {e.Message}");
        }
    }

    // an error in one hazard: said (the first few), and that one alone left alone for a moment, longer each time
    private readonly int[] snFails = new int[16];
    private readonly float[] snRest = new float[16];
    private string snFailed = "";
    private void SnTry(int i, string what, float now, Action step)
    {
        if (snFails[i] > 0 && now < snRest[i] && snRest[i] - now < 31f) return;
        try { step(); }
        catch (Exception e)
        {
            snRest[i] = now + Math.Min(30f, 0.25f * ++snFails[i]);
            if (snFails[i] < 4) Plugin.L.LogWarning($"Sanguine: the ski town's {what}: {e}");
            if (!snFailed.Contains(what)) snFailed += (snFailed.Length > 0 ? ", " : "") + what;
        }
    }

    // shots and blasts since the last frame (NoteShot, NoteHazardBlast)
    private static readonly List<ShotLine> snShots = new();
    private static readonly List<Vector3> snBlasts = new();
    internal static void NoteSnowBlast(UnityEngine.Vector3 at) { if (snBlasts.Count < 16) snBlasts.Add(at); }

    // how near a shot's line goes by a place (m), where that is; far if something of the level is in front of it
    private bool SnShotAt(ShotLine s, Vector3 p, float r, out Vector3 at)
    {
        at = p;
        float along = Dot(p - s.From, s.Dir);
        if (along < 0.1f || along > s.Far + r) return false;
        at = s.From + s.Dir * along;
        return (at - p).sqrMagnitude <= r * r;
    }

    // ======================================================================== found in the map
    private void SetupSnow(GameObject live, float now)
    {
        DropSnow();
        snMap = live.Pointer;
        snRoot = live.transform;
        var hold = new GameObject("Sanguine ski town");
        snHold = hold.transform;
        snHold.SetParent(snRoot, false);
        snHold.position = UnityEngine.Vector3.zero;
        snHold.rotation = Quaternion.identity;
        Transform parts = null;
        var hearths = new List<Transform>();
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Switch ") || nm.StartsWith("Lamp ") || nm.StartsWith("Needle ")) continue;
                if (nm == "Hazard parts") { parts = c; continue; }
                if (nm is "Hearth" or "Stove" or "Hearth flames") { hearths.Add(c); continue; }
                snAt[nm] = c;
                if (nm.StartsWith("Present ")) continue;
                if (depth < 6) Walk(c, depth + 1);
            }
        }
        Walk(snRoot, 0);
        for (int i = 0; parts != null && i < parts.childCount; i++) { var c = parts.GetChild(i); snParts[c.name ?? ""] = c.gameObject; }

        // their colliders and renderers (no GetComponent in this game: listed, matched by their object)
        void Cols(Il2CppSystem.Type of)
        {
            try
            {
                var all = Object.FindObjectsByType(of, FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    var col = new Collider(all[i].Pointer);
                    var o = col.gameObject; snKeep.Add(o);
                    IntPtr g = o.Pointer;
                    snCols[g] = col;
                    snAllCols.Add((g, col));
                }
            }
            catch { }
        }
        Cols(Il2CppType.Of<BoxCollider>()); Cols(Il2CppType.Of<CapsuleCollider>()); Cols(Il2CppType.Of<MeshCollider>()); Cols(Il2CppType.Of<SphereCollider>());
        try
        {
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++) { if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); var o = r.gameObject; snKeep.Add(o); snRends[o.Pointer] = r; }
        }
        catch { }

        ReadControls(snBoard, snRoot);
        doorWood = true;
        SetupDoors(snAt, SnCol, t => SnLoose(t), "ski town");
        string eatHow = SetupEaters();
        string liftHow = SetupSkiLift();
        string pondHow = SetupPond();
        string groomHow = SetupGroomer();
        string festHow = SetupFestive();
        string fireHow = SetupSnowFires(hearths);
        string hillHow = $"{SetupBall()}, {SetupSleds()}, {SetupSlope()}, {SetupAvalanche()}";      // (the slope after what moves on it: its rays pass that)
        foreach (var st in snBoard.Stations) ShowLamp(st);
        snHow = $"{snBoard.How}; {eatHow}; {liftHow}; {pondHow}; {groomHow}; {festHow}; {fireHow}; {hillHow}; parts to put in {snParts.Count}{(parts == null ? " (no 'Hazard parts' in the map)" : "")}";
        Plugin.L.LogInfo($"Sanguine: the ski town's hazards ready: {snHow}");
    }

    private void DropSnow()
    {
        snBoard.Clear();
        foreach (var k in snLoose.Keys) siteLoose.Remove(k);
        snLoose.Clear();
        DropEaters(); DropSkiLift(); DropPond(); DropGroomer(); DropFestive(); DropBall(); DropSleds(); DropAvalanche(); slY = null;
        if (snMap != IntPtr.Zero) { DropDoors(); doorWood = false; }
        snFires.Clear();
        try { if (snHold != null && !snHold.WasCollected) Object.Destroy(snHold.gameObject); } catch { }
        snAt.Clear(); snCols.Clear(); snRends.Clear(); snAllCols.Clear(); snParts.Clear(); snKeep.Clear();
        snMap = IntPtr.Zero; snRoot = snHold = null;
    }

    private GameObject SnowPart(string part, Vector3 p, Quaternion q, bool body = false, float mass = 1f)
    {
        if (snHold == null || !snParts.TryGetValue(part, out var t) || t == null) return null;
        try
        {
            var go = new GameObject(Object.Instantiate((Object)t, snHold, false).Pointer);
            go.transform.SetPositionAndRotation(p, q);
            go.SetActive(true);
            if (body) { var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = mass }; snBits.Add(new SnowBit { Go = go, Rb = rb, Till = Time.time + 25f + 10f * Rand() }); }
            return go;
        }
        catch (Exception e) { if (snLogs++ < 20) Plugin.L.LogWarning($"Sanguine: '{part}' couldn't be put in: {e.Message}"); return null; }
    }
    // bits of ice, snow, paper lying about: gone after a while, the oldest first
    private sealed class SnowBit { public GameObject Go; public Rigidbody Rb; public float Till; public bool Floats; }
    private readonly List<SnowBit> snBits = new();
    private Rigidbody ThrowPiece(string part, Vector3 p, Vector3 v, float mass)
    {
        while (snBits.Count > 90) { try { if (snBits[0].Go != null) Object.Destroy(snBits[0].Go); } catch { } snBits.RemoveAt(0); }
        int had = snBits.Count;
        if (SnowPart(part, p, Quaternion.Euler(360f * Rand(), 360f * Rand(), 360f * Rand()), true, mass) == null || snBits.Count == had) return null;
        var rb = snBits[^1].Rb;
        rb.linearVelocity = v;
        rb.angularVelocity = RandomDir() * (8f * Rand());
        return rb;
    }
    private void StepSnowBits(float dt, float now)
    {
        for (int i = snBits.Count - 1; i >= 0; i--)
        {
            var b = snBits[i];
            bool gone = b.Go == null || b.Go.WasCollected;
            if (!gone && now < b.Till) { if (b.Floats) FloatBit(b, dt, now); continue; }
            if (!gone) try { Object.Destroy(b.Go); } catch { }
            snBits.RemoveAt(i);
        }
    }

    // ======================================================================== what works them
    private void SnowSwitched(Station s, int want, string by)
    {
        float now = Time.time;
        string did = s.Name switch { "Chipper" => EaterButton(chipper, want > 0), "Blower" => EaterButton(blower, want > 0), "Lift" => SkiLiftButton(want), "Groomer" => GroomerButton(want, now),
                                      "Sled" => SledButton(now), "Snowball" => BallButton(now), "Avalanche" => AvalancheButton(now), _ => "" };
        ShowLamp(s);
        if (did.Length > 0) SanguineMenu.Note(did, 2.2f);
        SnSay($"the ski town's {s.Name}, {by}: {did}");
    }

    // ======================================================================== the fires: the game's own in the hearths and stoves, only near ones lit
    // (181, owner: "the fires dont work or do anything yet") The game's own box fire shows nothing in a hearth, and it had the map's flames switched off. The map's flames burn all the time now
    // (MapFlame.shader); here is what they do: burn who gets into them (the game's Heat and Ignite), boil blood (SnowHeats), hurt the player, crackle, spark and smoke.
    private sealed class SnowFire { public Vector3 At; public bool Stove; public float R, SoundAt, SparkAt; }
    private readonly List<SnowFire> snFires = new();
    private readonly Dictionary<IntPtr, float> snInFire = new();
    private int snFireFails, snBurntSL, snFireLitSL;
    private string SetupSnowFires(List<Transform> found)
    {
        snFires.Clear(); snInFire.Clear();
        int flames = 0;
        foreach (var t in found) { if (t.name == "Hearth flames") { flames++; continue; } bool stove = t.name == "Stove"; snFires.Add(new SnowFire { At = t.position, Stove = stove, R = stove ? 0.17f : 0.42f }); }
        return $"fires {snFires.Count} (flames {flames})";
    }
    private void StepSnowFires(float dt, float now)
    {
        if (snFires.Count == 0 || snFireFails > 2 || !CameraPos(out Vector3 cam)) return;
        IntPtr own = OwnBody();
        foreach (var f in snFires)
        {
            float d = (f.At - cam).magnitude;
            if (d > 40f) continue;
            if (d < 16f)
            {
                if (now >= f.SoundAt) { f.SoundAt = now + 2.1f; HazSound(HazardSound.Roar, f.At, f.Stove ? 0.05f : 0.10f, 9f, 1.25f); }
                if (!f.Stove && now >= f.SparkAt)
                {
                    f.SparkAt = now + 0.10f + 0.5f * Rand();
                    var at = f.At + new Vector3((Rand() - 0.5f) * 0.4f, 0.15f + 0.3f * Rand(), (Rand() - 0.5f) * 0.3f);
                    FxBit(1, at, new Vector3((Rand() - 0.5f) * 0.4f, 0.7f + 0.9f * Rand(), (Rand() - 0.5f) * 0.4f), 0.6f + 0.8f * Rand(), 0.0022f + 0.002f * Rand());
                }
            }
            // whoever is in it
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var pel = b.Pelvis;
                if (pel == null || pel.WasCollected || ((Vector3)pel.worldCenterOfMass - f.At).sqrMagnitude > 2.4f * 2.4f) continue;
                foreach (var (_, rb, _, _) in PartsOwn(b))
                {
                    if (rb == null || rb.WasCollected) continue;
                    Vector3 c = (Vector3)rb.worldCenterOfMass - f.At;
                    if (c.y < -0.25f || c.y > (f.Stove ? 0.35f : 0.75f) || c.x * c.x + c.z * c.z > f.R * f.R * 1.15f) continue;
                    BurnInFire(b, rb, dt, now);
                }
            }
        }
        if (snInFire.Count > 300) snInFire.Clear();
    }
    private void BurnInFire(RagdollBody b, Rigidbody rb, float dt, float now)
    {
        HitZone z = null;
        var ps = b.Parts;
        for (int i = 0; ps != null && i < ps.Count; i++) { var q = ps[i]; if (q?.Body != null && q.Body.Pointer == rb.Pointer) { z = q; break; } }
        var inj = b.Injuries;
        if (z == null || inj == null) return;
        try
        {
            if (!fcNoneMade)
            {
                fcNoneMade = true;
                if (Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) fcNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            inj.Heat(z, 1.1f, dt, false, fcNone, fcNone);
            snBurntSL++;
            float had = snInFire.TryGetValue(rb.Pointer, out float t) ? t : 0f, sum = had + dt;
            if (had < 0.6f && sum >= 0.6f) { inj.Ignite(z, 10f, fcNone); snFireLitSL++; SnSay($"body {b.Id}'s {z.name} caught fire in a hearth"); }
            if (sum > 9f) sum = 0f;                               // (put out and still in it: alight again)
            snInFire[rb.Pointer] = sum;
        }
        catch (Exception e) { if (snFireFails++ < 3) Plugin.L.LogWarning($"Sanguine: a hearth can't burn him (the game's Heat / Ignite): {e.Message}"); }
    }
    // the player standing in one (SnowOnPlayer)
    private void FiresOnPlayer(RagdollBody b, Vector3 feet, float dt)
    {
        foreach (var f in snFires)
        {
            if (f.Stove) continue;
            float x = feet.x - f.At.x, z = feet.z - f.At.z;
            if (x * x + z * z > 0.42f * 0.42f || feet.y < f.At.y - 0.6f || feet.y > f.At.y + 0.5f) continue;
            var ps = b.Parts;
            for (int i = 0; ps != null && i < ps.Count; i++) { var q = ps[i]; if (q?.Body != null && RegionOf(q) == BodyRegion.Foot) PlHeat(b, q, 0.8f, dt, true, "stood in a fire"); }
        }
    }
    // heat for blood (FlowCore.FireBlood.cs)
    private void SnowHeats(Vector3 cam)
    {
        if (!SnowLive) return;
        for (int i = 0; i < snFires.Count; i++)
        {
            var f = snFires[i];
            float d = (f.At - cam).magnitude - f.R;
            if (d < 25f) heats.Add(new HeatSrc { P = f.At, R = f.R + 0.12f, K = f.Stove ? 0.5f : 0.9f, D = d, Of = new IntPtr(0x5A0F40 + i) });
        }
    }
    // a hammer, an axe or a bat on the ice, a present, an icicle (the game only tells what of him it hits)
    private readonly Dictionary<IntPtr, float> snSwung = new();
    private int snSwingsSL;
    private void StepSnowMelee(float now)
    {
        if (player == null || player.WasCollected) return;
        foreach (var r in RigsNow())
        {
            if (r == null || r.Fists || !r.Alive) continue;
            var hands = r.Hands;
            for (int i = 0; hands != null && i < hands.Length; i++)
            {
                var h = hands[i];
                var rb = h?.Body; var w = h?.W;
                if (rb == null || w == null || (snSwung.TryGetValue(h.Pointer, out float at) && now - at < 0.35f && now >= at)) continue;
                Vector3 grip = w.MainGrip != null ? (Vector3)w.MainGrip.position : (Vector3)rb.worldCenterOfMass, axis = (Vector3)rb.worldCenterOfMass - grip;
                if (axis.sqrMagnitude < 1e-6f) axis = (Vector3)rb.transform.forward;
                axis = Unit(axis);
                if (!Foremost(h, axis, out Vector3 tip) || !IsFiniteV(tip)) continue;
                Vector3 v = rb.GetPointVelocity(tip);
                float fast = v.magnitude;
                if (!(fast > 1.8f) || fast > 80f) continue;
                bool did = false;
                if (v.y < -1.2f && tip.y < PdIce + 0.07f && tip.y > PdIce - 0.4f && OverPond(tip, 1.02f))
                {
                    bool heavy = IsHammer(r) || r.Model == WeaponModel.Axe;
                    HurtIce(PlateAt(tip), Math.Clamp(fast / 9f, 0.3f, 1.2f) * (heavy ? 0.55f : 0.20f), new Vector3(tip.x, PdIce, tip.z), "struck", now);
                    did = true;
                }
                var mid = (grip + tip) * 0.5f;
                if (!did) foreach (var g in gifts)
                {
                    if (g.Open || (g.C - tip).sqrMagnitude > 1f) continue;
                    float most = Math.Max(g.Half.x, Math.Max(g.Half.y, g.Half.z)) + 0.05f;
                    if ((g.C - tip).magnitude > most) continue;
                    OpenGift(g, "struck", v * 0.2f + Vector3.up, now); did = true; break;
                }
                if (!did) foreach (var q in icies)
                {
                    if (q.Is > 1) continue;
                    Vector3 top = q.T.position;
                    if ((top - tip).sqrMagnitude > 4f) continue;
                    var low = top - new Vector3(0f, q.H * q.Grow, 0f);
                    var way = tip - mid; float len = way.magnitude;
                    if (len < 0.02f || LineToStretch(mid, way * (1f / len), len, top, low, out _) > q.R + 0.05f) continue;
                    Loosen(q, now, 0f); did = true; break;
                }
                if (did) { snSwung[h.Pointer] = now; snSwingsSL++; if (snSwung.Count > 40) snSwung.Clear(); }
            }
        }
    }

    private string SnowStatus()
    {
        if (!Settings.SnowHazards.Value) return "ski town hazards off; " + TrackStatus();
        if (snMap == IntPtr.Zero) return snBroken ? "ski town hazards broken (see the warning)" : "ski town: not on that map";
        string s = $"ski town: {(snFailed.Length > 0 ? $"ERRORS in {snFailed}; " : "")}{snHow}; {snBoard.Status()}; {EaterStatus()}; {SkiLiftStatus()}; {PondStatus()}; {GroomerStatus()}; {SlopeStatus()}; {SledStatus()}; {BallStatus()}; {AvalancheStatus()}; {FestiveStatus()}; fires {snFires.Count} (parts burnt in them {snBurntSL}, caught fire {snFireLitSL}); {DoorStatus()}; {TrackStatus()}; things struck {snSwingsSL}; loose bits {snBits.Count}; blood on what moves {snStainsSL} (deposits left out {snDepositsSL})";
        snStainsSL = snDepositsSL = snSwingsSL = snBurntSL = snFireLitSL = 0;
        return s;
    }
}
