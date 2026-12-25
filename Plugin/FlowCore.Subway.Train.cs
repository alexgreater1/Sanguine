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
/// (154) The express on the subway's west track (FlowCore.Subway.cs): out of the north tunnel, through the station at 13.5 m/s without stopping, into
/// the south one. By a timetable, or sent with the dispatcher's key (the emergency stop: it brakes, and the timetable stops). What its front meets bursts apart as in a fall from
/// a great height, or breaks part by part (the fall gore, FlowCore.Landing*.cs, with "the train" for its cause); that is worked out a little before
/// it gets there, while he still lies still: the game's blade misses on what flies along at that speed. What lies on a rail is cut there by its wheels,
/// what lies between them is dragged. The pictures are moved each frame, the boxes that push (a body of their own) in the game's physics steps.
/// </summary>
internal sealed partial class FlowCore
{
    private const float TnV = 13.5f, TnFrom = 66f, TnLen = 31.4f, TnX = -5.63f, TnHalf = 1.33f, TnRailY = -0.98f, TnBedY = -1.15f, TnLead = 0.15f;
    private static readonly float[] TnAxles = { 1.55f, 3.45f, 12.05f, 13.95f, 17.45f, 19.35f, 27.95f, 29.85f };       // (behind its front)
    private Transform tnT, tnHull, tnFront;
    private Rigidbody tnRb;
    private GameObject tnBoards;
    private int tnState;                                         // 0 nowhere, 1 announced, 2 on the way
    private float tnZ, tnNow, tnCalledAt, tnNextAt, tnRunAt, tnSquealAt, tnHornAt, tnStoodAt, tnPlayerAt = -9f;
    private bool tnBrake;
    private sealed class TrainBody { public readonly HashSet<IntPtr> Struck = new(), Thrown = new(); public float Roll, WheelAt, SideAt, SmearAt, HitAt = -1f; public bool Burst, Told; public Vector3 SmearP; public int Cuts;
        // (157) caught by it: drawn down under it (Side: +1 from the platform, through the gap, -1 from the wall's side, 0 under its front) and torn up there
        public bool Caught, Rolled, Two; public int Side, Tears; public float TearAt, SnagAt; public readonly HashSet<IntPtr> Through = new(); }
    private readonly List<Collider> tnHullCols = new();
    private readonly List<(Collider A, Collider B)> tnIgnored = new();
    private int tnCaughtSL, tnTearsSL;
    private readonly Dictionary<int, TrainBody> tnBodies = new();
    private readonly List<(HitZone Z, Rigidbody Rb, Bounds Bb, float Gap)> tnDue = new();
    private int tnRunsSL, tnHitSL, tnBurstSL, tnPartsSL, tnWheelSL, tnWheelTriesSL, tnDraggedSL, tnSideSL, tnGearSL, tnPlayerSL, tnRunsAll;

    private string SetupTrain(Transform train, Transform hull, Transform boards, Func<Transform, Collider> colOf, Func<Transform, MeshRenderer> rendOf, float now)
    {
        if (train == null || hull == null) return "train MISSING (an old bundle?)";
        tnT = train; tnHull = hull;
        tnBoards = boards != null ? boards.gameObject : null;
        for (int i = 0; i < train.childCount && tnFront == null; i++)
        {
            var car = train.GetChild(i);
            for (int k = 0; k < car.childCount; k++) { var c = car.GetChild(k); if (c.name == "Car front") { tnFront = c; break; } }
        }
        if (tnFront != null && rendOf(tnFront) is { } mr) blockBlood[tnFront.Pointer] = new BlockBlood { Mr = mr };
        int boxes = 0;
        tnHullCols.Clear(); tnIgnored.Clear();
        for (int i = 0; i < hull.childCount; i++) if (colOf(hull.GetChild(i)) is { } c) { SubwayLoose(c, tnFront); tnHullCols.Add(c); boxes++; }
        tnRb = new Rigidbody(hull.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
        tnRb.isKinematic = true;
        tnRb.useGravity = false;
        train.gameObject.SetActive(false); hull.gameObject.SetActive(false);
        if (tnBoards != null) tnBoards.SetActive(false);
        tnState = 0; tnBrake = false;
        tnNextAt = now + 50f + 30f * Rand();
        return $"train found ({boxes} boxes{(tnFront == null ? ", its front NOT found" : "")})";
    }

    private void DropTrain()
    {
        if (tnFront != null) blockBlood.Remove(tnFront.Pointer);
        tnT = tnHull = tnFront = null; tnRb = null; tnBoards = null; tnState = 0; tnBodies.Clear(); tnHullCols.Clear(); tnIgnored.Clear();
    }

    private string TrainButton(bool green, float now)
    {
        if (tnT == null) return "";
        if (green)
        {
            tnSt.Running = true;
            if (tnState == 0) { CallTrain(now); return "The express is coming"; }
            if (tnBrake) { tnBrake = false; return "The express goes on"; }
            return "The express is on its way already";
        }
        if (tnState == 2 && !tnBrake) { tnBrake = true; tnSquealAt = 0f; return "The express brakes"; }
        if (tnState == 1) { tnState = 0; Boards(false); tnNextAt = now + 90f; return "The express is held back"; }
        tnSt.Running = false;
        return "No more trains till you send one";
    }

    private void CallTrain(float now) { tnState = 1; tnCalledAt = now; tnRunAt = 0f; tnHornAt = now + 0.4f; Boards(true); }
    private void Boards(bool on) { try { if (tnBoards != null && !tnBoards.WasCollected) tnBoards.SetActive(on); } catch { } }

    private void StepTrain(float dt, float now)
    {
        if (tnT == null || tnT.WasCollected || tnRb == null) return;
        if (tnState == 0)
        {
            if (tnSt == null || !tnSt.Running || now < tnNextAt) return;
            CallTrain(now);
        }
        float wait = now - tnCalledAt;
        if (tnState == 1)
        {
            // heard before it is seen: out of the north tunnel
            var mouth = new Vector3(TnX, 0.5f, 40f);
            if (now >= tnHornAt && tnHornAt > 0f) { tnHornAt = -1f; HazSound(HazardSound.Horn, mouth, 0.55f, 95f, 0.97f); }
            Rumble(mouth, 0.55f * Math.Clamp(wait / 3f, 0f, 1f), now);
            if (wait < 3f) return;
            tnState = 2; tnZ = TnFrom; tnNow = TnV; tnBrake = false; tnBodies.Clear(); tnHornAt = -1f; tnStoodAt = 0f;
            if (tnFront != null && blockBlood.TryGetValue(tnFront.Pointer, out var fb) && fb.S.Count > 0) { fb.S.Clear(); fb.Dirty = true; }
            tnT.position = new UnityEngine.Vector3(0f, 0f, tnZ);
            tnHull.position = new UnityEngine.Vector3(0f, 0f, tnZ);
            tnT.gameObject.SetActive(true); tnHull.gameObject.SetActive(true);
            tnRb.position = new UnityEngine.Vector3(0f, 0f, tnZ);
            tnRunsSL++; tnRunsAll++;
        }
        // stopped by the emergency stop, it goes on by itself after a while
        if (tnBrake && tnNow <= 0.01f) { if (tnStoodAt <= 0f) tnStoodAt = now; else if (now - tnStoodAt > 40f) { tnBrake = false; tnStoodAt = 0f; } } else tnStoodAt = 0f;
        tnNow = Approach(tnNow, tnBrake ? 0f : TnV, dt * (tnBrake ? 5.0f : 1.3f));
        if (tnBrake && tnNow > 1f && now >= tnSquealAt) { tnSquealAt = now + 1.25f; HazSound(HazardSound.Squeal, NearestOnTrain(), 0.4f, 55f, 0.8f + 0.2f * tnNow / TnV); }
        float step = tnNow * dt;
        tnZ -= step;
        var to = new UnityEngine.Vector3(0f, 0f, tnZ);
        tnT.position = to;
        tnRb.MovePosition(to);
        if (tnNow > 0.3f) Rumble(NearestOnTrain(), 0.18f + 0.62f * tnNow / TnV, now);
        if (tnZ < -62.5f - TnLen)
        {
            tnState = 0;
            LetTouchAgain();
            tnT.gameObject.SetActive(false); tnHull.gameObject.SetActive(false);
            Boards(false);
            tnNextAt = now + 80f + 80f * Rand();
            return;
        }
        PlayerOnTrack(now);
        TrainMeets(step, dt, now);
    }

    private void Rumble(Vector3 p, float vol, float now)
    {
        if (now < tnRunAt || vol < 0.02f) return;
        tnRunAt = now + 0.85f;                                   // (each stretch 1.5 s, faded at both ends: they run into one another)
        HazSound(HazardSound.TrainRun, p, vol, 80f, 0.72f + 0.3f * (tnState == 2 ? tnNow / TnV : 0.6f));
    }

    private Vector3 NearestOnTrain()
    {
        float z = tnZ + TnLen * 0.5f;
        if (CameraPos(out Vector3 cam)) z = Math.Clamp(cam.z, tnZ, tnZ + TnLen);
        return new Vector3(TnX + 0.6f, 0.2f, z);
    }

    // the player isn't hurt by it: knocked out of its way, back onto the platform
    private void PlayerOnTrack(float now)
    {
        if (player == null || player.WasCollected || tnNow < 1.5f || now - tnPlayerAt < 1f) return;
        Vector3 p = player.transform.position;
        float ahead = tnZ - p.z;
        // a long blast if somebody stands there as it comes
        if (tnHornAt <= 0f && ahead > 6f && ahead < 40f && MathF.Abs(p.x - TnX) < 1.7f && p.y < 0.2f) { tnHornAt = now + 6f; HazSound(HazardSound.Horn, new Vector3(TnX, 0.6f, tnZ), 0.9f, 110f, 1f); }
        if (tnHornAt > 0f && now > tnHornAt) tnHornAt = 0f;
        if (MathF.Abs(p.x - TnX) > TnHalf + 0.22f || p.y > 2.3f || p.y < -1.6f || ahead > tnNow * 0.06f + 0.35f || ahead < -TnLen) return;
        tnPlayerAt = now;
        tnPlayerSL++;
        HazSound(HazardSound.TrainHit, p, 0.9f, 40f, 0.95f);
        if (TrainOnPlayer(p, tnNow, now)) return;                // (174: player injuries on)
        var at = new UnityEngine.Vector3(-2.5f, 0.06f, Math.Clamp(p.z, -23f, 23f));
        try { player.PlaceAt(at, new UnityEngine.Vector3(-1f, 0f, 0f)); }
        catch
        {
            try { var cc = player.Controller; if (cc != null) cc.enabled = false; player.transform.position = at; if (cc != null) cc.enabled = true; } catch { }
        }
        SanguineMenu.Note("The express knocked you off the track. Mind the gap.", 4f);
    }

    // ======================================================================== what it meets
    private void TrainMeets(float step, float dt, float now)
    {
        IntPtr own = OwnBody();
        float x0 = TnX - TnHalf - 0.02f, x1 = TnX + TnHalf + 0.02f, tail = tnZ + TnLen;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            int id = b.Id;
            tnBodies.TryGetValue(id, out var th);
            var ch = b.Chest?.Body;
            if (ch == null) continue;
            Vector3 cc = ch.worldCenterOfMass;
            if (th == null && (cc.x > x1 + 1.6f || cc.y > 3.6f || cc.z > tail + 1.5f || cc.z < tnZ - tnNow * TnLead - 2.2f)) continue;
            tnDue.Clear();
            bool core = false, touches = false, under = false;
            Vector3 touch = default, underAt = default;
            float nearest = 99f;
            var all = PartsOwn(b);
            foreach (var (z, rb, sh, piece) in all)
            {
                Bounds bb = sh.bounds;
                Vector3 lo = bb.min, hi = bb.max;
                if (th != null && th.Caught && OutOfPlatform(rb)) continue;
                if (hi.x < x0 || lo.x > x1 || lo.z > tail + 0.3f || hi.y < TnBedY - 0.1f) continue;
                float gap = tnZ - hi.z;                             // (still before it: > 0)
                Vector3 c = rb.worldCenterOfMass;
                bool level = hi.y > -0.26f && lo.y < 2.7f;
                if (th != null && th.Caught && gap <= step + 0.05f && c.z < tail && c.y > -0.45f)
                {
                    GoesUnder(th, rb, c, dt, now);
                    continue;
                }
                if (level && gap > -0.55f && gap < tnNow * TnLead + 0.05f)
                {
                    th ??= NewTrainBody(id);
                    if (!piece && tnNow > 5f && !th.Struck.Contains(rb.Pointer)) { tnDue.Add((z, rb, bb, gap)); if (Trunkish(RegionOf(z))) core = true; }
                    nearest = Math.Min(nearest, gap);
                    if (gap < step + 0.05f)
                    {
                        // met: no slower than it from here on, the first time thrown on ahead of it
                        Vector3 v = rb.linearVelocity;
                        if (tnNow > 0.2f && v.z > -tnNow)
                        {
                            if (tnNow > 4f && th.Thrown.Add(rb.Pointer))
                            {
                                touches = true; touch = c;
                                rb.linearVelocity = new Vector3(v.x * 0.4f + (c.x - TnX) * 1.6f + Gauss() * 0.9f, Math.Max(v.y, 0f) * 0.4f + 0.4f + 2.6f * Rand(), -tnNow * (1.0f + 0.16f * Rand()));
                                rb.angularVelocity = RandomDir() * (6f + 10f * Rand());
                            }
                            else rb.linearVelocity = new Vector3(v.x, v.y, -tnNow);
                        }
                        rb.WakeUp();
                    }
                    continue;
                }
                if (gap > 0f) continue;
                // beside it, into its side as it goes by
                if (level && MathF.Abs(c.x - TnX) > TnHalf - 0.12f && tnNow > 2f)
                {
                    th ??= NewTrainBody(id);
                    // (157, owner: "it could drag him under it if hes on the side of it and tear him apart more gruesomely")
                    if (!th.Rolled && !piece && tnNow > 4f)
                    {
                        th.Rolled = true;
                        if (Rand() < 0.85f) { CatchUnder(b, id, th, all, c.x > TnX ? 1 : -1, c, now); continue; }
                    }
                    Drive(rb, new Vector3(c.x > TnX ? 14f : -14f, 0f, -10f), dt);
                    if (now - th.SideAt > 0.5f && !piece)
                    {
                        th.SideAt = now; tnSideSL++;
                        var f = FallOf(b, id);
                        fallWhy = "the train";
                        try { PartLands(b, id, z, f, new Vector3(c.x > TnX ? x1 : x0, c.y, c.z), new Vector3(c.x > TnX ? 1f : -1f, 0f, -0.3f), 9f + 0.25f * tnNow, now); } finally { fallWhy = "the fall"; }
                        HazSound(HazardSound.TrainHit, c, 0.45f, 30f, 1.25f);
                    }
                    continue;
                }
                // under it
                if (hi.y < 0.1f && MathF.Abs(c.x - TnX) < TnHalf && c.z > tnZ && c.z < tail)
                {
                    th ??= NewTrainBody(id);
                    if (tnNow > 1f)
                    {
                        // (157: rolled along at a walk, the train going over him: slow enough for the game's blade to meet him, and he stays about where
                        // he was caught; at 6 m/s he lay in the tunnel afterwards)
                        Vector3 v = rb.linearVelocity;
                        float up = th.Caught ? Math.Clamp((-0.80f - c.y) * 60f, -30f, 12f) : 0f;
                        Drive(rb, new Vector3(Gauss() * 9f + (th.Caught ? (TnX - c.x) * 8f : 0f), Gauss() * 12f + up, Math.Clamp((-Math.Min(tnNow * 0.27f, 3.4f) - v.z) * 9f, -40f, 24f)), dt);
                        if (th.Caught && Rand() < dt * 7f) rb.angularVelocity = RandomDir() * (5f + 9f * Rand());
                        rb.WakeUp();
                        tnDraggedSL++;
                        if (Trunkish(RegionOf(z)) || !under) { under = true; underAt = c; }
                    }
                    if (Wheels(b, id, th, z, rb, sh, bb, piece, step, now)) break;      // (his pieces aren't what they were)
                    // what hangs under it (motors, brake gear, by its wheels) tears at him where he lies
                    if (!piece && !th.Caught && tnNow > 4f && now > th.SnagAt && hi.y > -1.0f && UnderGear(c.z) && MathF.Abs(c.x - TnX) < 0.7f)
                    {
                        th.SnagAt = now + 0.2f; tnGearSL++;
                        if (Rand() < 0.6f) CatchUnder(b, id, th, all, 0, c, now);
                    }
                    if (!piece && Trunkish(RegionOf(z)) && now > th.SmearAt && th.Cuts > 0)
                    {
                        var q = new Vector3(c.x, TnBedY + 0.02f, c.z);
                        if (th.SmearAt > 0f && (q - th.SmearP).magnitude is > 0.05f and < 1.2f) SmearLine(th.SmearP, q, th.Caught ? 4.5f : 1.6f, th.Caught ? 0.085f : 0.05f);
                        th.SmearP = q; th.SmearAt = now + 0.06f;
                    }
                }
            }
            if (tnDue.Count > 0) TrainStrikes(b, id, th, core, nearest, now);
            if (th != null && th.Caught && under && tnNow > 2.5f && now >= th.TearAt) TearsUnder(b, id, th, underAt, now);
            if (touches)
            {
                float hard = Math.Clamp(tnNow / TnV, 0.2f, 1f);
                if (th.HitAt < 0f || now - th.HitAt > 0.6f)
                {
                    th.HitAt = now; tnHitSL++;
                    HazSound(HazardSound.TrainHit, touch, 1f * hard, 60f, 0.92f + 0.14f * Rand());
                    GoreSound(GoreMix.Kind.Burst, touch, 0.9f * hard, 0.85f);
                }
                NoteBleeding(touch);
                HeadBlood(new Vector3(touch.x, touch.y, tnZ - 0.05f), new Vector3(0f, 0.35f, -1f), 0.9f, (int)(40f * hard), now);
                for (int i = 0; i < 2 + (th.Burst ? 3 : 0); i++)
                    FrontSplat(new Vector3(touch.x + Gauss() * 0.25f, touch.y + Gauss() * 0.28f, tnZ), (0.07f + 0.16f * Rand()) * hard * (th.Burst ? 1.3f : 1f));
            }
        }
        if (tnBodies.Count > 200) tnBodies.Clear();
    }

    // ======================================================================== under it (157)
    private void CatchUnder(RagdollBody b, int id, TrainBody th, List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> all, int side, Vector3 at, float now)
    {
        if (th.Caught || th.Burst) return;
        th.Caught = true; th.Side = side; th.TearAt = now + 0.22f;
        Wreck(id, now, 2.5f);
        tnCaughtSL++;
        // nothing of him meets the train's boxes or the platform while it has him: through the gap, and under
        var others = new List<Collider>(tnHullCols);
        try
        {
            foreach (var c in Physics.OverlapBox(new UnityEngine.Vector3(-4.2f, -0.5f, 0f), new UnityEngine.Vector3(0.25f, 0.6f, 30f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (c != null && c.attachedRigidbody == null && (c.transform.parent?.name.StartsWith("Platform", StringComparison.Ordinal) == true || c.name.StartsWith("Platform", StringComparison.Ordinal))) others.Add(c);
        }
        catch { }
        if (tnIgnored.Count < 6000)
            foreach (var (_, rb, sh, _) in all)
            {
                foreach (var o in others) if (o != null && !o.WasCollected) { Physics.IgnoreCollision(sh, o, true); tnIgnored.Add((sh, o)); }
                rb.WakeUp();
            }
        HazSound(HazardSound.TrainHit, at, 0.8f, 45f, 0.9f);
        if (Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id} CAUGHT BY THE EXPRESS and drawn under it ({(side > 0 ? "off the platform, through the gap" : side < 0 ? "from the wall's side" : "under its front")}; {others.Count - tnHullCols.Count} pieces of the platform let him by)");
    }

    private void LetTouchAgain()
    {
        foreach (var (a, o) in tnIgnored)
            try { if (a != null && !a.WasCollected && o != null && !o.WasCollected) Physics.IgnoreCollision(a, o, false); } catch { }
        tnIgnored.Clear();
    }

    // it lets him by the platform's edge: what sinks into the platform goes back out over the track (and nothing of him falls through the track's bed)
    private static bool OutOfPlatform(Rigidbody rb)
    {
        Vector3 c = rb.worldCenterOfMass, v = rb.linearVelocity;
        if (c.y < TnBedY - 0.25f && c.y > TnBedY - 6f && MathF.Abs(c.x - TnX) < 2.4f)
        {
            rb.position = (Vector3)rb.position + new Vector3(0f, TnBedY + 0.15f - c.y, 0f);
            rb.linearVelocity = new Vector3(v.x * 0.3f, 0f, v.z * 0.3f);
            return true;
        }
        if (c.y > 0.05f || c.y < -3f || c.x < -4.2f || c.x > -2f || (c.x < -3.95f && c.y < -0.24f)) return false;
        rb.linearVelocity = new Vector3(-5f, Math.Max(v.y, 0.3f), v.z * 0.8f);
        rb.WakeUp();
        return true;
    }

    // a part of him it has, still over the edge: along to the gap, down, then in under it
    private void GoesUnder(TrainBody th, Rigidbody rb, Vector3 c, float dt, float now)
    {
        float lane = th.Side == 0 ? Math.Clamp(c.x, TnX - 0.6f, TnX + 0.6f) : TnX + th.Side * (TnHalf + 0.03f);
        bool at = th.Side == 0 || MathF.Abs(c.x - lane) < 0.22f;
        // (under its front: pushed along before it while he goes down, else his head went through the cab)
        bool ahead = th.Side == 0 && c.z - tnZ < 0.5f && c.y > -0.3f;
        var want = new Vector3(Math.Clamp((lane - c.x) * 12f, -6f, 6f), at ? -7.5f : 0f, ahead ? -tnNow * 1.03f : -Math.Min(tnNow * 0.3f, 4f));
        Vector3 v = rb.linearVelocity;
        if (ahead) v.z = want.z;
        float k = 1f - MathF.Exp(-dt * 16f);
        rb.linearVelocity = v + (want - v) * k;
        rb.WakeUp();
        if (c.y > 0.25f || !th.Through.Add(rb.Pointer)) return;
        // ground through between the two
        var edge = new Vector3(th.Side == 0 ? c.x : lane, th.Side == 0 ? -0.2f : 0.02f, c.z);
        HeadBlood(edge, new Vector3(th.Side * 0.35f, 1f, -0.5f), 0.7f, 20, now);
        NoteBleeding(edge);
        if (th.Side > 0) SmearLine(new Vector3(-4.12f, 0.01f, c.z + 0.1f), new Vector3(-4.12f, 0.01f, c.z - 0.5f - 0.8f * Rand()), 5f, 0.05f);
        FrontSplat(new Vector3(c.x, 0.1f, tnZ), 0.1f + 0.1f * Rand());
        if (th.Through.Count % 3 == 1) GoreSound(GoreMix.Kind.Burst, edge, 0.8f, 0.9f + 0.15f * Rand());
    }

    // what hangs under it has him: first his trunk ripped open, then something off him every fifth of a second, at last torn in two
    private void TearsUnder(RagdollBody b, int id, TrainBody th, Vector3 p, float now)
    {
        th.TearAt = now + 0.13f + 0.13f * Rand();
        th.Tears++; tnTearsSL++;
        Wreck(id, now, 2f);
        th.Cuts = Math.Max(th.Cuts, 1);
        var up = new Vector3(0f, 1f, 0f);
        string did = "";
        fallWhy = "the train";
        try
        {
            var f = FallOf(b, id);
            var t = HumanoidTissue.Of(b);
            var parts = b.Parts;
            if (th.Tears == 1)
            {
                try { if (!b.Dead) b.Kill(); } catch { }
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z?.Body == null || !Trunkish(RegionOf(z))) continue;
                    did += FallBurst(b, id, z, (Vector3)z.Body.worldCenterOfMass - up * 0.08f, up, 1.4f, true, now);
                }
                did = "his trunk ripped open";
            }
            else if (th.Tears < 16)
            {
                var limbs = new List<HitZone>();
                for (int i = 0; t != null && parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z?.Body == null) continue;
                    var r = z.Region;
                    if (r != BodyRegion.UpperArm && r != BodyRegion.Thigh && r != BodyRegion.Forearm && r != BodyRegion.Shin) continue;
                    if (tornStates.TryGetValue((id, z.Index), out var st) && st.Done > 0) continue;
                    if (limbCutAt.TryGetValue((id, HumanoidTissue.ChainOf(z)), out float at) && now - at < 0.35f && now >= at) continue;
                    limbs.Add(z);
                }
                var head = b.Head;
                bool headOn = head?.Body != null && HeadsOn && !headsBroken && HeadsK > 0f && !bladeFailed && !tornBroken && !HeadOf(id).Off;
                float roll = Rand();
                if (th.Tears >= 4 && !th.Two && (roll < 0.35f || limbs.Count == 0))
                {
                    th.Two = true; f.Apart = true; f.ApartAt = now;
                    fallAparts.Add(new FallApart { B = b, Id = id, P = p, N = up, Big = 0.6f, At = now, Waves = 0, Stage = 1, NextAt = now, Why = "the train" });
                    did = "torn in two";
                }
                else if (headOn && (roll < 0.5f || limbs.Count == 0))
                {
                    HeadFrame(b, head, out Vector3 hc, out _, out _, out _);
                    HeadOf(id).BlowAt = now;
                    BreakHead(b, id, HeadBreak.Burst, hc, up, FallSide(hc, up), 1.4f, fallWhy, now, null, true, false, true);
                    did = "his head crushed under it";
                }
                else if (limbs.Count > 0 && LimbsK > 0f && !limbsBroken && !tornBroken)
                {
                    var z = limbs[rng.Next(limbs.Count)];
                    Vector3 c = z.Body.worldCenterOfMass, rest = t.RestPoint(z, c);
                    if (IsFiniteV(rest))
                    {
                        if (!tornStates.TryGetValue((id, z.Index), out var st) || st == null) tornStates[(id, z.Index)] = st = new TornState();
                        st.Done = 2;
                        limbCutAt[(id, HumanoidTissue.ChainOf(z))] = now;
                        limbJobs.Add(new LimbJob { B = b, Zone = z, Id = id, RestY = rest.y + 0.05f * (Rand() - 0.5f), Way = Unit(new Vector3(Gauss() * 0.7f, 0.2f, -1f)), Hard = 1.4f, Burst = true, Why = fallWhy, Quick = true, Since = now, NotBefore = now, Fling = 1.4f + 1.8f * Rand() });
                        did = $"his {z.name} torn off";
                    }
                }
            }
        }
        finally { fallWhy = "the fall"; }
        HeadBlood(p + up * 0.05f, new Vector3(Gauss() * 0.4f, 0.35f, -1f), 1.2f, 30, now);
        Route(new Vector3(p.x, TnBedY + 0.02f, p.z), 16f + 10f * Rand(), 0f, 0.11f);
        // (186) rolled out along the bed in broad broken streaks, meat with it, now and then something out of him
        for (int i = 0; i < 3; i++)
        {
            var a = new Vector3(p.x + Gauss() * 0.22f, TnBedY + 0.02f, p.z + 0.2f - 0.5f * Rand());
            SmearLine(a, a + new Vector3(Gauss() * 0.10f, 0f, -0.35f - 0.7f * Rand()), 5f + 5f * Rand(), 0.03f + 0.06f * Rand());
        }
        Remains(p, Unit(new Vector3(Gauss() * 0.4f, 0.4f, -1f)), 3f, 1.6f, 2.2f, false, true, b.Pointer, id, now);
        if (th.Tears is 2 or 5 or 8 && b.Chest != null) RemainsInside(b, id, b.Chest, p, up, now, "the train");
        NoteBleeding(p);
        HazSound(HazardSound.TrainHit, p, 0.5f, 35f, 1.1f + 0.3f * Rand());
        GoreSound(th.Tears % 2 == 1 ? GoreMix.Kind.Burst : GoreMix.Kind.Crunch, p, 0.85f, 0.85f + 0.2f * Rand());
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int i = 0; i < 6; i++)
            {
                float r = Rand();
                var bit = Throw(p + RandomDir() * 0.08f, new Vector3(Gauss() * 1.4f, 0.3f + 1.2f * Rand(), -1f - 3f * Rand()) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.006f + 0.016f * Rand() * Rand(), r < 0.75f ? (byte)0 : (byte)2, b.Pointer, id, now);
                if (bit != null) bit.Quiet = i > 0;
            }
        if (did != "" && Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id} under the express ({th.Tears}): {did}");
    }

    private bool UnderGear(float z)
    {
        float o = z - tnZ;
        if (o > 15.9f) o -= 15.9f;
        return o is > 1.2f and < 3.9f or > 11.7f and < 14.3f;
    }

    private TrainBody NewTrainBody(int id) { if (!tnBodies.TryGetValue(id, out var t)) tnBodies[id] = t = new TrainBody { Roll = Rand() }; return t; }

    private FallState FallOf(RagdollBody b, int id)
    {
        if (!fallStates.TryGetValue(id, out var f) || f.Body != b.Pointer) fallStates[id] = f = new FallState { Body = b.Pointer };
        return f;
    }

    // about to be hit, all of him that is in its way
    private void TrainStrikes(RagdollBody b, int id, TrainBody th, bool core, float gap, float now)
    {
        if (th.Burst) return;
        var f = FallOf(b, id);
        var n = new Vector3(0f, 0f, -1f);
        fallWhy = "the train";
        try
        {
            if (core && tnNow > 9f && th.Roll < 0.72f && FallsOn && !(f.Apart && now - f.ApartAt < 20f))
            {
                th.Burst = true; tnBurstSL++;
                foreach (var d in tnDue) th.Struck.Add(d.Rb.Pointer);
                Vector3 c = b.Chest.Body.worldCenterOfMass;
                BurstApart(b, id, f, new Vector3(c.x, c.y, Math.Min(c.z + 0.1f, tnZ)), n, 1.45f + 0.5f * Rand(), tnNow, now);
                // (186) and it carries on through him: big pieces, something of his insides
                Remains(c, Unit(new Vector3(Gauss() * 0.3f, 0.35f, -1f)), 6.5f, 2.6f, 9f, false, true, b.Pointer, id, now);
                RemainsInside(b, id, b.Chest, c, n, now, "the train");
                if (fallAparts.Count > 0 && fallAparts[^1].Id == id) fallAparts[^1].SplatAt = now + Math.Max(0f, gap) / Math.Max(tnNow, 1f);
                return;
            }
            // (157) not burst: mostly it goes over him
            if (!th.Rolled && core && tnNow > 5f)
            {
                th.Rolled = true;
                if (Rand() < 0.7f) CatchUnder(b, id, th, PartsOwn(b), 0, b.Chest.Body.worldCenterOfMass, now);
            }
            int did = 0;
            foreach (var d in tnDue)
            {
                if (did >= 5) break;                                // (the rest next frame)
                th.Struck.Add(d.Rb.Pointer);
                did++; tnPartsSL++;
                var region = RegionOf(d.Z);
                Vector3 c = d.Rb.worldCenterOfMass;
                // (as hard as landing that fast on stone, and harder: it weighs seventy tons and doesn't stop)
                float v = tnNow * (region == BodyRegion.Head ? 1.45f : Trunkish(region) ? 1.35f : 1.65f);
                if (v < FallFrom) continue;
                PartLands(b, id, d.Z, f, new Vector3(c.x, c.y, ((Vector3)d.Bb.max).z), n, v, now);
                if (Trunkish(region) || region == BodyRegion.Head) { try { if (tnNow > 8f && !b.Dead) b.Kill(); } catch { } }
            }
        }
        finally { fallWhy = "the fall"; }
        if (!th.Told && Settings.DebugLog.Value && sbLogs++ < 80) { th.Told = true; Plugin.L.LogInfo($"Sanguine: body {id} HIT BY THE EXPRESS at {tnNow:0.0} m/s, part by part ({tnDue.Count} parts in its way{(core ? ", his trunk among them" : "")})"); }
    }

    // a wheel over what lies on a rail: cut there. true: something was cut
    private bool Wheels(RagdollBody b, int id, TrainBody th, HitZone z, Rigidbody rb, Collider sh, Bounds bb, bool piece, float step, float now)
    {
        if (now < th.WheelAt || th.Cuts >= 24 || step <= 0f) return false;
        Vector3 lo = bb.min, hi = bb.max;
        if (lo.y > TnRailY + 0.10f || hi.y < TnRailY - 0.03f) return false;
        for (int s = -1; s <= 1; s += 2)
        {
            float rx = TnX + s * 0.7525f;
            if (hi.x < rx - 0.03f || lo.x > rx + 0.03f) continue;
            foreach (float off in TnAxles)
            {
                float za = tnZ + off;                               // (it came from za + step)
                if (lo.z > za + step + 0.05f || hi.z < za - 0.05f) continue;
                var p = new Vector3(rx, TnRailY + 0.045f, Math.Clamp(rb.worldCenterOfMass.z, za - 0.04f, za + step + 0.04f));
                if (((Vector3)sh.ClosestPoint(p) - p).sqrMagnitude > 0.03f * 0.03f) continue;
                return WheelOver(b, id, th, z, rb, bb, piece, p, s, now);
            }
        }
        return false;
    }

    private bool WheelOver(RagdollBody b, int id, TrainBody th, HitZone z, Rigidbody rb, Bounds bb, bool piece, Vector3 p, int side, float now)
    {
        tnWheelTriesSL++;
        th.WheelAt = now + 0.09f;
        var region = RegionOf(z);
        bool trunk = Trunkish(region), head = region == BodyRegion.Head;
        Vector3 ex = bb.size;
        Wreck(id, now, 1.5f);
        if (!head && WheelPulps(b, id, z, rb, ex, piece, trunk, p, now)) return true;
        // across the rail: cut along it; lying along it: crushed, and parted across
        bool across = trunk || ex.x >= ex.z * 0.55f;
        var n = across ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 0f, 1f);
        string how = "";
        bool cut = false;
        float k = tnNow > 3f ? 1f : 0.7f;
        if (!piece && PressK > 0f && !head)
        {
            var inj = b.Injuries;
            if (inj != null)
            {
                OwnCrush = true;                                // (157: cut and crushed at the rail, not pressed flat all over)
                try { NoteMachineCrush(inj.Pointer, z.Pointer, false, 0.75f, p, Vector3.up, false, 4f, 60000f); NoteCrushOpen(inj.Pointer, z.Pointer, false, 0.75f, Vector3.up); }
                finally { OwnCrush = false; }
            }
        }
        if (head && HeadsK > 0f)
        {
            if (piece || HeadOf(id).Off) { HeadBlood(p, Vector3.up, 0.8f, 10, now); return false; }
            var toHim = b.Chest?.Body != null && ((Vector3)b.Chest.Body.worldCenterOfMass).x >= p.x ? new Vector3(1f, 0f, 0f) : new Vector3(-1f, 0f, 0f);
            if (GrindHead(b, id, p, toHim, 0f, now, out how, out bool broke, "the train")) cut = broke;
            th.WheelAt = now + 0.2f;
        }
        else
        {
            string words = "";
            Vector3 c = rb.worldCenterOfMass;
            var through = trunk ? new Vector3(p.x, c.y, c.z) : across ? new Vector3(p.x, c.y, p.z) : new Vector3(c.x, c.y, p.z);
            cut = Chop(b, rb, through, n, new Vector3(0f, -1f, 0f), trunk ? 0.32f : 0.16f, true, false, ref words, trunk ? 0.36f : 0.2f, piece) > 0;
            if (cut) { ownChopAt = -9f; sawCutBody = b.Pointer; sawCutAt = now; TornCut(b, now); }      // (cut ends of ours; 186: torn ones, a wheel is no blade, owner: "the cuts it makes are too clean")
            how = (cut ? across ? "cut off at the rail" : "parted across" : "not cut by the game") + $" ({words.Trim()})";
        }
        if (trunk || head) { try { if (!b.Dead) b.Kill(); } catch { } }
        // (186) smeared along the rail it was crushed on, and his insides out of a trunk it went through
        RailSmear(p, trunk ? 1f : 0.6f);
        if (trunk && cut) RemainsInside(b, id, z, p + new Vector3(0f, 0.08f, 0f), new Vector3(0f, 0.6f, -0.8f), now, "the train");
        th.Cuts++;
        if (cut) tnWheelSL++;
        HeadBlood(p, new Vector3(0f, 0.6f, -0.8f), 0.8f, (int)((cut ? 36 : 12) * k), now);
        Route(p + new Vector3(0f, -0.05f, 0f), trunk ? 26f : 9f, 0f, trunk ? 0.10f : 0.06f);
        NoteBleeding(p);
        GoreSound(cut ? GoreMix.Kind.Burst : GoreMix.Kind.Crunch, p, 0.85f, 0.95f + 0.1f * Rand());
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int i = 0; i < 6; i++)
            {
                var bit = Throw(p + RandomDir() * 0.04f, (new Vector3(Gauss() * 0.8f, 0.6f + 1.2f * Rand(), -0.8f - 2.2f * Rand())) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.004f + 0.011f * Rand() * Rand(), i > 3 ? (byte)2 : (byte)0, b.Pointer, id, now);
                if (bit != null) bit.Quiet = i > 1;
            }
        if (Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(piece ? " (a piece of it)" : "")} UNDER THE EXPRESS'S WHEELS on the {(side < 0 ? "far" : "near")} rail: {how}");
        return cut;
    }

    private int tnPulpSL;
    // (186, owner: "it wasn't brutal enough") a piece of him that is off him already doesn't get cut once more: it is ground to pulp between wheel and rail
    private bool WheelPulps(RagdollBody b, int id, HitZone z, Rigidbody rb, Vector3 ex, bool piece, bool trunk, Vector3 p, float now)
    {
        float size = Math.Max(ex.x, Math.Max(ex.y, ex.z));
        if (size > (trunk ? 0.36f : 0.44f) || Settings.Gore(Settings.FleshChunks) <= 0f || Rand() > 0.85f) return false;
        if (!piece && (trunk || HangsOn(b, rb, out _) != null)) return false;
        Transform to = null;
        try { var pv = b.Pelvis; if (pv != null && pv.Pointer != rb.Pointer && !IsAway(pv.transform)) to = pv.transform; else if (b.Chest?.Body != null && b.Chest.Body.Pointer != rb.Pointer) to = b.Chest.Body.transform; } catch { }
        if (to == null) return false;
        float kg = 1f; try { kg = rb.mass; } catch { }
        PutPieceAway(rb, to, default, b);
        tnPulpSL++;
        var back = Unit(new Vector3(Gauss() * 0.3f, 0.55f, -1f));
        Remains(p + new Vector3(0f, 0.05f, 0f), back, 3.4f, 1.7f, 2f + kg, false, true, b.Pointer, id, now);
        RailSmear(p, 1.2f);
        HeadBlood(p, new Vector3(0f, 0.6f, -0.8f), 1f, 34, now);
        HeadBlood(p, new Vector3(p.x < TnX ? -0.8f : 0.8f, 0.4f, -0.3f), 0.8f, 16, now);
        NoteBleeding(p);
        GoreSound(GoreMix.Kind.Burst, p, 0.95f, 0.8f + 0.15f * Rand());
        if (Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(piece ? " (a piece of it)" : "")} GROUND TO PULP under the express's wheels ({size * 100f:0} cm, {kg:0.0} kg)");
        return true;
    }
    // blood and flesh drawn out along the rail the way it goes, and down beside it onto the bed: broken, thinning out
    private void RailSmear(Vector3 p, float k)
    {
        float z = p.z + 0.05f, left = 1f;
        for (int i = 0; i < 6; i++)
        {
            float len = (0.22f + 0.30f * Rand()) * (0.6f + 0.6f * k);
            if (Rand() < 0.88f) SmearLine(new Vector3(p.x + Gauss() * 0.008f, TnRailY + 0.01f, z), new Vector3(p.x + Gauss() * 0.008f, TnRailY + 0.01f, z - len), 3.2f * k * left, 0.018f + 0.014f * left);
            float side = p.x + (Rand() < 0.5f ? -1f : 1f) * (0.07f + 0.10f * Rand());
            if (Rand() < 0.75f) SmearLine(new Vector3(side, TnBedY + 0.02f, z), new Vector3(side + Gauss() * 0.05f, TnBedY + 0.02f, z - len * 1.1f), 3.6f * k * left, 0.03f + 0.05f * left * Rand());
            z -= len * (0.8f + 0.4f * Rand());
            left *= 0.78f;
        }
    }

    // a patch of blood on its front, r in m (the map's shader: up to 8 in the front's own space)
    private void FrontSplat(Vector3 p, float r)
    {
        if (tnFront == null || tnFront.WasCollected || !blockBlood.TryGetValue(tnFront.Pointer, out var b)) return;
        p = new Vector3(Math.Clamp(p.x, TnX - 1.25f, TnX + 1.25f), Math.Clamp(p.y, -0.2f, 2.4f), tnT.position.z);
        Vector3 l = tnFront.InverseTransformPoint(p);
        if (!IsFiniteV(l)) return;
        int near = -1; float nd = float.MaxValue;
        for (int i = 0; i < b.S.Count; i++) { var s = b.S[i]; float d = (new Vector3(s.x, s.y, s.z) - l).magnitude - 0.35f * s.w; if (d < nd) { nd = d; near = i; } }
        if (near >= 0 && (b.S.Count >= 8 || nd < 0.3f * r))
        {
            var s = b.S[near];
            float k = Math.Min(0.5f, r / Math.Max(s.w + r, 0.01f));
            b.S[near] = new Vector4(s.x + (l.x - s.x) * k, s.y + (l.y - s.y) * k, s.z, Math.Min(0.42f, MathF.Sqrt(s.w * s.w + 0.6f * r * r)));
        }
        else b.S.Add(new Vector4(l.x, l.y, l.z, r));
        b.Dirty = true;
    }

    private string TrainStatus()
    {
        if (tnT == null) return "train MISSING";
        string s = $"express {(tnState == 0 ? tnSt?.Running == true ? $"in {Math.Max(0f, tnNextAt - Time.time):0} s" : "held (no timetable)" : tnState == 1 ? "announced" : $"at z {tnZ:0} with {tnNow:0.0} m/s{(tnBrake ? ", braking" : "")}")} (runs {tnRunsSL}, in all {tnRunsAll}; hit {tnHitSL} (burst apart {tnBurstSL}, part by part {tnPartsSL} parts), against its side {tnSideSL}, caught and drawn under it {tnCaughtSL}, torn at there {tnTearsSL}x, what lay under it touched by it {tnGearSL}x, cut by its wheels {tnWheelSL} of {tnWheelTriesSL}, dragged {tnDraggedSL} part-frames, you {tnPlayerSL}x)";
        s += $", pieces ground to pulp {tnPulpSL}"; tnPulpSL = 0;
        tnCaughtSL = tnTearsSL = tnRunsSL = tnHitSL = tnBurstSL = tnPartsSL = tnSideSL = tnGearSL = tnWheelSL = tnWheelTriesSL = tnDraggedSL = tnPlayerSL = 0;
        return s;
    }
}