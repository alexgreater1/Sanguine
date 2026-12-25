using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (164) The building site's crane driven by hand (owner: "The crane on the construction map could optionally be moveable too"). The left stick of its remote takes it over
/// (FlowCore.Drive.cs): W / A / S / D move the load as seen on the screen (the crane turns and its trolley runs out or in for that), E / Q or the wheel lift and lower
/// it, the left button lets go of it, R brings the next, V changes the view. The load swings on its rope as it is moved, stops at what it runs into, knocks
/// over who stands in its way, and let down on somebody it crushes him slowly (the machine-crushing gore, in steps, as the press's).
/// </summary>
internal sealed partial class FlowCore
{
    private Transform crTop, crTrolley;
    private Vector3 crMast, crOut0;                           // the mast; which way its jib lies as built (unit, along the ground)
    private float crReach, crReach0, crYaw, crLoadYaw, crBaseY, crHookUp, crTrolY, crHookDy, crComeTo;
    private Quaternion crTopR, crTrolR, crLoadR, crSlingR, crHookR, crRopeR;
    private Vector3 crRun, crSwing, crSwingV;                 // how fast its trolley's place moves; how far the load hangs off straight under it (m, along the ground), and that's speed
    private float crLift;
    private Vector3 crRopeAt0;                                // (its trolley's place as built)
    private bool crPlaced;
    private Rigidbody crRb;
    private bool crCanDrive, crBlocked;
    private int crView, crLayer;
    private float crCamYaw, crCamPitch = 32f, crCamFar = 8f, crCamNow = 8f, crHudAt, crMotorAt, crBumpAt, crGapAt, crUnderY;
    private Vector3 crCamAt;
    private Il2CppReferenceArray<Collider> crHits;
    private const float CrLeast = 4.2f, CrMost = 35.5f;
    private int crDrivenSL, crBumpsSL, crPressedSL;
    private sealed class CranePress { public RagdollBody B; public HitZone Z; public Rigidbody Rb; public Collider Sh; public int Step; public float Seen, Flat; }
    private readonly Dictionary<IntPtr, CranePress> crPress = new();
    private readonly List<IntPtr> crPressGone = new();

    private string SetupCraneDrive(Transform top, Transform trolley)
    {
        crTop = top; crTrolley = trolley;
        crCanDrive = top != null && trolley != null && crLoad != null;
        crYaw = crLoadYaw = 0f; crRun = crSwing = crSwingV = default; crLift = 0f; crHookDy = 0f; crComeTo = 0f; crRb = null; crBlocked = false;
        if (!crCanDrive) return "can't be driven (an older maps download?)";
        crMast = top.position;
        var o = crRopeAt - crMast; o.y = 0f;
        crReach = crReach0 = o.magnitude; crOut0 = Unit(o);
        crBaseY = crAt.y; crHookUp = crHookAt.y - crAt.y; crTrolY = trolley.position.y;
        crTopR = top.rotation; crTrolR = trolley.rotation; crLoadR = crLoad.rotation; crSlingR = crSlings.rotation; crHookR = crHook.rotation; crRopeR = crRope.rotation;
        return "can be driven";
    }

    private string DriveCrane(float now)
    {
        if (drOn == Drives.Crane) { EndDrive("its stick"); return ""; }
        if (!crCanDrive) return "It can't be moved: a newer maps download is needed";
        if (crIs == LoadIs.Falls) return "";
        string how = StartDrive(Drives.Crane, now);
        if (drOn != Drives.Crane) return how;
        try
        {
            if (crRb == null)
            {
                crRb = new Rigidbody(crLoad.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
                crRb.isKinematic = true; crRb.useGravity = false;
                crRb.interpolation = RigidbodyInterpolation.Interpolate;
            }
            // (its own box isn't something it can run into)
            crLayer = crLoad.gameObject.layer;
            crLoad.gameObject.layer = 2;
            crHookLayer = crHook.gameObject.layer; crHook.gameObject.layer = 2;
        }
        catch (Exception e) { crRb = null; Plugin.L.LogWarning($"Sanguine: the crane's load has no body of its own: {e.Message}"); }
        crView = drVr ? 2 : 0; crCamFar = crCamNow = 8f; crCamPitch = 34f;
        Vector3 d = crAt + new Vector3(0f, crDy, 0f) - (Vector3)viewCam.transform.position;
        crCamYaw = MathF.Atan2(d.x, d.z) * 57.29578f;
        crCamAt = crAt + new Vector3(0f, crDy, 0f);
        crDrivenSL++;
        return "";
    }
    private int crHookLayer;
    // everything moved shown where it is now
    private void ShowCrane()
    {
        if (!crCanDrive || crTop == null || crTop.WasCollected || crTrolley == null || crTrolley.WasCollected) return;
        bool moves = drOn == Drives.Crane || crIs == LoadIs.Comes || crIs == LoadIs.Fetches || crSwing.sqrMagnitude > 0f || crSwingV.sqrMagnitude > 0f || crRun.sqrMagnitude > 1e-8f;
        // (once more after it has come to rest)
        if (moves || crPlaced) PlaceCrane(crIs == LoadIs.Hangs || crIs == LoadIs.Comes);
        crPlaced = moves;
    }
    // (its hazards switched off in the menu, or the map gone: back to how it was built, as it is read again)
    private void CraneAsBuilt()
    {
        crPress.Clear(); crLight.Clear();
        if (!crCanDrive) return;
        try
        {
            if (crTop == null || crTop.WasCollected || crLoad == null || crLoad.WasCollected || crRope == null || crRope.WasCollected || crTrolley == null || crTrolley.WasCollected) return;
            crYaw = crLoadYaw = 0f; crDy = crHookDy = 0f; crSwing = crSwingV = crRun = default; crLift = 0f;
            crRopeAt = crRopeAt0;
            if (crEmpty != null && !crEmpty.WasCollected) crEmpty.SetActive(false);
            crLoad.gameObject.SetActive(true); crSlings.gameObject.SetActive(true);
            if (crCol != null && !crCol.WasCollected) crCol.enabled = true;
            PlaceCrane(true);
            crRope.rotation = crRopeR; crRope.localScale = UnityEngine.Vector3.one;
        }
        catch { }
        finally { crCanDrive = false; crTop = crTrolley = null; crRb = null; }
    }
    private void CraneBack()
    {
        crRun = default; crLift = 0f;
        if (crPress.Count > 0) DropPressed();
        try { if (crLoad != null && !crLoad.WasCollected && crLoad.gameObject.layer == 2) crLoad.gameObject.layer = crLayer; if (crHook != null && !crHook.WasCollected && crHook.gameObject.layer == 2) crHook.gameObject.layer = crHookLayer; } catch { }
    }

    // every frame: its load goes on swinging when nobody drives it
    private void StepCraneDrive(float dt, float now)
    {
        if (!crCanDrive || crTop == null || crTop.WasCollected) return;
        bool mine = drOn == Drives.Crane;
        float wantLift = 0f;
        Vector3 want = default;
        if (mine)
        {
            MouseMove(out float mx, out float my, out float wheel);
            if (KeyPressed(KeyCode.V)) { crView = (crView + 1) % 3; if (drVr && crView == 1) crView = 2; }
            if (crView == 0) { crCamYaw += mx * 2.0f; crCamPitch = Math.Clamp(crCamPitch - my * 2.0f, -8f, 84f); }
            else if (crView == 1) crCamYaw += mx * 2.0f;
            var f = new Vector3(MathF.Sin(crCamYaw / 57.29578f), 0f, MathF.Cos(crCamYaw / 57.29578f));
            if (crView == 2) { f = crAt - (Vector3)drP; f.y = 0f; f = f.magnitude > 0.5f ? Unit(f) : crOut0; }
            var r = new Vector3(f.z, 0f, -f.x);
            want = f * ((KeyIsHeld(KeyCode.W) ? 1f : 0f) - (KeyIsHeld(KeyCode.S) ? 1f : 0f)) + r * ((KeyIsHeld(KeyCode.D) ? 1f : 0f) - (KeyIsHeld(KeyCode.A) ? 1f : 0f));
            bool fast = KeyIsHeld(KeyCode.LeftShift);
            if (want.magnitude > 0.1f) want = Unit(want) * (fast ? 5.5f : 3.0f);
            wantLift = ((KeyIsHeld(KeyCode.E) ? 1f : 0f) - (KeyIsHeld(KeyCode.Q) ? 1f : 0f)) * (fast ? 3.2f : 1.7f);
            if (MathF.Abs(wheel) > 0.01f) { if (KeyIsHeld(KeyCode.Mouse1)) crCamFar = Math.Clamp(crCamFar - wheel * 14f, 3.5f, 26f); else crWheel = Math.Clamp(crWheel + (wheel > 0f ? 0.45f : -0.45f), -1.4f, 1.4f); }
            if (crWheel != 0f && wantLift == 0f) { wantLift = MathF.Sign(crWheel) * 2.4f; crWheel -= MathF.Sign(crWheel) * Math.Min(MathF.Abs(crWheel), 2.4f * dt); }
            if (KeyPressed(KeyCode.Mouse0) && (crIs == LoadIs.Hangs || crIs == LoadIs.Comes)) { LetGo("its driver", now); crHookDy = crDy; }
            if (KeyPressed(KeyCode.R)) { if (crIs == LoadIs.Gone) CraneButton(true, "driver", now); else if (crIs == LoadIs.Hangs) SanguineMenu.Note("Let go of this one first", 1.6f); }
        }
        if (crIs == LoadIs.Fetches)
        {
            // up empty, down with the next one
            crHookDy = Math.Min(crHookDy + 7f * dt, crRopeLen - 1.5f);
            if (crHookDy >= Math.Min(11f, crRopeLen - 1.5f) - 0.01f) BringLoad();
        }
        // ---- the trolley's place: turned and run out or in, whichever way it is wanted
        var o = crRopeAt - crMast; o.y = 0f;
        float reach = Math.Max(o.magnitude, 0.5f);
        var outw = o / reach;
        crRun += CrLimit(want - crRun, (want.magnitude > 0.1f ? 2.6f : 3.6f) * dt);
        if (mine || crRun.magnitude > 0.002f)
        {
            var side = new Vector3(outw.z, 0f, -outw.x);
            float vr = Dot(crRun, outw), vs = Math.Clamp(Dot(crRun, side), -0.45f * reach, 0.45f * reach);
            float nr = Math.Clamp(reach + vr * dt, CrLeast, CrMost);
            float turn = vs * dt / reach;                     // (radians, clockwise from above)
            float c = MathF.Cos(turn), s = MathF.Sin(turn);
            var no = new Vector3(outw.x * c + outw.z * s, 0f, outw.z * c - outw.x * s);
            var t = crMast + no * nr;
            // (its trolley stays over the site: what hangs on it does too)
            if (t.x > -21.6f && t.x < 21.6f && t.z > -10.6f && t.z < 33.6f)
            {
                var was = crRopeAt;
                crRopeAt = new Vector3(t.x, crRopeAt.y, t.z);
                crReach = nr;
                crYaw += turn * 57.29578f;
                crSwing -= new Vector3(crRopeAt.x - was.x, 0f, crRopeAt.z - was.z);      // (what hangs there stays behind at first)
            }
            else crRun = default;
        }
        // ---- it swings: a pendulum as long as its rope (never slower than a 9 m one, or it would take all day)
        bool hangs = crIs == LoadIs.Hangs || crIs == LoadIs.Comes;
        float len = Math.Clamp(crRopeLen - (hangs ? crDy : crHookDy), 2f, 9f);
        var acc = crSwing * (-9.81f / len) - crSwingV * (mine ? 0.75f : 0.30f);
        crSwingV += acc * dt;
        if (crSwing.magnitude < 0.004f && crSwingV.magnitude < 0.01f) { crSwing = default; crSwingV = default; }
        crLift += Math.Clamp(wantLift - crLift, -4f * dt, 4f * dt);
        float up = crLift * dt;
        if (crIs == LoadIs.Comes && (MathF.Abs(crLift) > 0.1f)) crIs = LoadIs.Hangs;
        var moved = crSwingV * dt;
        if (hangs)
        {
            // each way by itself, as far as nothing is in its way
            Vector3 at = LoadAtNow();
            bool sideways = moved.sqrMagnitude > 1e-10f || (new Vector3(crRopeAt.x + crSwing.x - crAt.x, 0f, crRopeAt.z + crSwing.z - crAt.z)).sqrMagnitude > 1e-10f;
            crBlocked = false;
            // (what hangs there turns after the crane, unless something is beside it)
            float turnTo = Mathf.DeltaAngle(crLoadYaw, crYaw);
            if (MathF.Abs(turnTo) > 0.02f)
            {
                float was = crLoadYaw;
                TurnLoad(crLoadYaw + Math.Clamp(turnTo, -35f * dt, 35f * dt));
                if (LoadHits(at)) TurnLoad(was);
            }
            if (sideways)
            {
                var to = new Vector3(crRopeAt.x + crSwing.x + moved.x, at.y, crRopeAt.z + crSwing.z + moved.z);
                if (!LoadHits(to)) crSwing += moved;
                else
                {
                    // (in something already, however it came there: only what is deeper in it still stops it, so it comes free again)
                    crLess = 0f;
                    while (crLess < 0.5f && LoadHits(at)) crLess += 0.12f;
                    if (crLess > 0f && !LoadHits(to)) { crSwing += moved; crLess = 0f; goto free; }
                    // (stays where it is; the rope pulls at it more and more)
                    bool xOk = !LoadHits(new Vector3(to.x, at.y, at.z)), zOk = !xOk && !LoadHits(new Vector3(at.x, at.y, to.z));
                    var stay = new Vector3(xOk ? to.x : at.x, 0f, zOk ? to.z : at.z);
                    if (!xOk && !zOk)
                    {
                        // (rubbing along an edge: a centimetre off it, it goes on)
                        float ox = to.x > at.x ? -0.01f : 0.01f, oz = to.z > at.z ? -0.01f : 0.01f;
                        if (MathF.Abs(crSwing.x) > MathF.Abs(crSwing.z) ? !LoadHits(new Vector3(to.x, at.y, at.z + oz)) : false) { xOk = true; stay = new Vector3(to.x, 0f, at.z + oz); }
                        else if (!LoadHits(new Vector3(at.x + ox, at.y, to.z))) { zOk = true; stay = new Vector3(at.x + ox, 0f, to.z); }
                        else if (!LoadHits(new Vector3(to.x, at.y, at.z + oz))) { xOk = true; stay = new Vector3(to.x, 0f, at.z + oz); }
                    }
                    float hit = crSwingV.magnitude;
                    crSwing = new Vector3(stay.x - crRopeAt.x, 0f, stay.z - crRopeAt.z);
                    crSwingV = new Vector3(xOk ? crSwingV.x : -0.18f * crSwingV.x, 0f, zOk ? crSwingV.z : -0.18f * crSwingV.z);
                    crBlocked = true;
                    if (hit > 0.7f && now >= crBumpAt) { crBumpAt = now + 1.1f; crBumpsSL++; HazSound(HazardSound.Clank, at, Math.Clamp(0.25f + 0.15f * hit, 0.25f, 0.8f), 26f, 0.62f + 0.1f * Rand()); }
                    crLess = 0f;
                    if (crSwing.magnitude > 3.5f) { crRun = default; crRopeAt = new Vector3(stay.x - crSwing.x * (3.5f / crSwing.magnitude), crRopeAt.y, stay.z - crSwing.z * (3.5f / crSwing.magnitude)); crSwing *= 3.5f / crSwing.magnitude; Retake(); }
                }
                free:
                at = new Vector3(crRopeAt.x + crSwing.x, at.y, crRopeAt.z + crSwing.z);
            }
            up = LowerOnto(up, at, now);
            if (up != 0f)
            {
                float dy = Math.Clamp(crDy + up, -7.5f, crRopeLen - 1.5f);
                if (dy < crDy && LoadHits(new Vector3(at.x, at.y + dy - crDy, at.z))) { if (crLift < -0.8f && now >= crBumpAt) { crBumpAt = now + 0.5f; HazSound(HazardSound.Clank, at, 0.35f, 22f, 0.55f); } crLift = 0f; }
                else crDy = dy;
            }
            crHookDy = crDy;
        }
        else
        {
            crSwing += moved;
            if (crIs == LoadIs.Gone) crHookDy = Math.Clamp(crHookDy + up, -9f, crRopeLen - 1.5f);
        }
        if (mine)
        {
            float busy = Math.Max(crRun.magnitude * 0.6f, MathF.Abs(crLift));
            if (busy > 0.15f && now >= crMotorAt) { crMotorAt = now + 0.72f; HazSound(HazardSound.Servo, crView == 0 ? crCamAt : (Vector3)drP, 0.10f + 0.03f * busy, 12f, 0.42f + 0.05f * busy); }
            CraneView(dt);
            if (now >= crHudAt || now < crHudAt - 1f) { crHudAt = now + 0.2f; CraneHud(); }
        }
    }
    private float crWheel;
    private static Vector3 CrLimit(Vector3 v, float most) { float l = v.magnitude; return l > most ? v * (most / l) : v; }
    private float crLess;
    private void TurnLoad(float yaw)
    {
        crLoadYaw = yaw;
        float a = (12f + yaw) * MathF.PI / 180f;
        crX = new Vector3(MathF.Cos(a), 0f, -MathF.Sin(a));
        crZ = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
    }
    private void Retake() { var o = crRopeAt - crMast; o.y = 0f; crReach = o.magnitude; var u = Unit(o); crYaw = Signed(crOut0, u); }
    private Vector3 LoadAtNow() => new(crAt.x, crBaseY + crDy, crAt.z);

    // everything where it is now: the jib turned, the trolley on it, the rope down to what hangs there
    private void PlaceCrane(bool load)
    {
        if (!crCanDrive) return;
        var q = Quaternion.AngleAxis(crYaw, UnityEngine.Vector3.up);
        crTop.rotation = q * crTopR;
        crTrolley.SetPositionAndRotation(new Vector3(crRopeAt.x, crTrolY, crRopeAt.z), q * crTrolR);
        if (load)
        {
            TurnLoad(crLoadYaw);
            crAt = new Vector3(crRopeAt.x + crSwing.x, crBaseY, crRopeAt.z + crSwing.z); crHookAt = new Vector3(crAt.x, crBaseY + crHookUp, crAt.z);
        }
        Vector3 hook = new Vector3(crRopeAt.x + crSwing.x, crBaseY + crHookUp + crHookDy, crRopeAt.z + crSwing.z);
        if (load && crLoad.gameObject.activeSelf)
        {
            var lq = Quaternion.AngleAxis(crLoadYaw, UnityEngine.Vector3.up);
            var to = crAt + new Vector3(0f, crDy, 0f); var rot = lq * crLoadR;
            // (a body the physics move: it pushes what it meets)
            if (crRb != null && drOn == Drives.Crane && (to - (Vector3)crLoad.position).sqrMagnitude < 0.25f) { crRb.MovePosition(to); crRb.MoveRotation(rot); }
            else crLoad.SetPositionAndRotation(to, rot);
            Vector3 shown = crLoad.position;
            crSlings.SetPositionAndRotation(shown, lq * crSlingR);
            hook = shown + new Vector3(0f, crHookUp, 0f);
        }
        var hq = Quaternion.AngleAxis(crLoadYaw, UnityEngine.Vector3.up);
        crHook.SetPositionAndRotation(hook, hq * crHookR);
        if (crEmpty != null && crEmpty.activeSelf) crEmpty.transform.SetPositionAndRotation(hook + new Vector3(0f, -0.33f, 0f), hq);
        var d = hook + new Vector3(0f, 0.42f, 0f) - crRopeAt;
        float l = Math.Max(d.magnitude, 0.3f);
        crRope.SetPositionAndRotation(crRopeAt, Quaternion.FromToRotation(UnityEngine.Vector3.down, d * (1f / l)) * q * crRopeR);
        crRope.localScale = new Vector3(1f, l / crRopeLen, 1f);
    }

    // (cones, signs on their stands, cables: they don't stop two tons)
    private readonly Dictionary<IntPtr, bool> crLight = new();
    private bool TooLight(Collider c)
    {
        if (crLight.TryGetValue(c.Pointer, out bool l)) return l;
        string n = "";
        try { n = c.name ?? ""; if (n == "Shape" && c.transform.parent != null) n = c.transform.parent.name ?? ""; } catch { }
        l = n == "Cones" || n == "Wheelbarrow" || n == "Cable" || n == "Pit fence" || n == "Pit fence pins" || n == "Sawdust" || n == "Rubbish" || n.EndsWith(" signs") || n.StartsWith("Festoon");
        if (crLight.Count > 400) crLight.Clear();
        return crLight[c.Pointer] = l;
    }

    // is anything of the level where the load would be (not him, nor loose blocks: those it pushes)
    private bool LoadHits(Vector3 at)
    {
        // (inside the hoarding)
        if (at.x < -22.3f || at.x > 22.3f || at.z < -11.3f || at.z > 34.3f) return true;
        crHits ??= new Il2CppReferenceArray<Collider>(24);
        int n = Physics.OverlapBoxNonAlloc(at + new Vector3(0f, 0.08f, 0f), new Vector3(0.66f - crLess, 0.63f - crLess * 0.8f, 0.60f - crLess), crHits, BasisRotation(crX, Vector3.up, crZ), SurfacesMask(), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = crHits[i];
            if (c == null || (crCol != null && c.Pointer == crCol.Pointer)) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;
            if (TooLight(c)) continue;
            if (c.transform.IsChildOf(crHook) || c.transform.IsChildOf(crSlings) || c.transform.IsChildOf(crTop)) continue;
            return true;
        }
        return false;
    }

    // let down on somebody: slower, and what is under it is pressed flat between it and the ground
    private float LowerOnto(float up, Vector3 at, float now)
    {
        float bottom = at.y - LoadLow;
        if (now >= crGapAt || now < crGapAt - 1f)
        {
            crGapAt = now + 0.08f;
            crUnderY = float.NegativeInfinity;
            for (int i = 0; i < 5; i++)
            {
                var from = at + new Vector3(0f, -0.2f, 0f) + (i == 0 ? default : crX * ((i & 1) == 0 ? 0.45f : -0.45f) + crZ * (i < 3 ? 0.4f : -0.4f));
                if (Physics.Raycast(from, new Vector3(0f, -1f, 0f), out RaycastHit hit, 9f, SurfacesMask(), QueryTriggerInteraction.Ignore) && !IsLoose(hit)) crUnderY = Math.Max(crUnderY, hit.point.y);
            }
        }
        float gap = bottom - crUnderY;
        if (!(gap < 0.42f) || drOn != Drives.Crane) { if (crPress.Count > 0) DropPressed(); return up; }
        IntPtr own = OwnBody();
        bool any = false;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || !UnderLoad(ch.transform.position, 1.5f)) continue;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (z == null || rb == null || sh == null || !rb.detectCollisions) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (!UnderLoad(c, 0.02f) || c.y > bottom + 0.10f || c.y < crUnderY - 0.25f) continue;
                var r = RegionOf(z);
                bool trunk = Trunkish(r), head = r == BodyRegion.Head;
                float thick = trunk ? 0.24f : head ? 0.20f : 0.12f, k = Math.Clamp((thick - gap) / (thick * 0.80f), 0f, 1f);
                if (gap > thick + 0.01f) continue;
                any = true;
                if (!crPress.TryGetValue(rb.Pointer, out var p))
                {
                    crPress[rb.Pointer] = p = new CranePress { B = b, Z = z, Rb = rb, Sh = sh };
                    crPressedSL++;
                    if (crCol != null) try { Physics.IgnoreCollision(sh, crCol, true); } catch { }
                    if (Settings.DebugLog.Value && crPressLogs++ < 30) Plugin.L.LogInfo($"Sanguine: the crane's load let down on body {b.Id}'s {z.name} ({gap * 100f:0} cm of room for {thick * 100f:0})");
                }
                p.Seen = now;
                // (held where it is: it can't be shoved out from under it any more)
                Vector3 v = rb.linearVelocity;
                rb.linearVelocity = new Vector3(v.x * 0.75f, Math.Min(v.y, 0f), v.z * 0.75f);
                if (k <= 0.02f) continue;
                var inj = b.Injuries;
                if (inj == null) continue;
                var top = c + new Vector3(0f, 0.06f, 0f);
                NoteMachineCrush(inj.Pointer, z.Pointer, false, k * 0.95f, top, Vector3.up, false, 0.3f, 6000f + 34000f * k);
                if (k > 0.45f && !head) NoteCrushOpen(inj.Pointer, z.Pointer, false, k * 0.95f, Vector3.up);
                // (177: pressed in as it comes down, not in three jumps)
                if (!head && k < 0.9f && k > p.Flat + 0.05f) { p.Flat = k; FlattenUnder(b, z, rb, k, false); }
                int step = k > 0.93f ? 3 : k > 0.62f ? 2 : k > 0.30f ? 1 : 0;
                if (step <= p.Step) continue;
                p.Step = step;
                p.Flat = Math.Max(p.Flat, step / 3f);
                FlattenUnder(b, z, rb, step >= 3 ? 1f : Math.Min(p.Flat, 0.95f));
                var o = c - at; o.y = 0f;
                var way = Unit((o.magnitude > 0.05f ? Unit(o) : default) + RandomDir() * 0.5f); way.y = 0.12f;
                HeadBlood(new Vector3(c.x, crUnderY + 0.05f, c.z), Unit(way), 0.9f, (trunk ? 26 : head ? 24 : 8) * step / 2, now);
                GoreSound(step == 3 ? GoreMix.Kind.Burst : GoreMix.Kind.Cave, c, trunk || head ? 0.8f : 0.45f, 0.85f + 0.1f * Rand());
                NoteBleeding(new Vector3(c.x, crUnderY + 0.05f, c.z));
                if (step == 3 && (trunk || head)) try { if (!b.Dead) b.Kill(); } catch { }
            }
        }
        if (!any) return up;
        // (2.3 t: he gives way slowly, and it comes to rest on what is left of him)
        if (up < 0f) up = Math.Max(up, -0.22f * Math.Min(Time.deltaTime, 0.05f));
        if (gap + up < 0.045f) { up = Math.Max(0f, up); if (crLift < 0f) crLift = 0f; }
        return up;
    }
    private int crPressLogs;
    private void DropPressed()
    {
        foreach (var p in crPress.Values)
            try { if (crCol != null && p.Sh != null && !p.Sh.WasCollected) Physics.IgnoreCollision(p.Sh, crCol, false); } catch { }
        crPress.Clear();
    }

    // ---------------------------------------------------------------- the view: round the load (the mouse turns it), from the trolley straight down, from where you stand
    private void CraneView(float dt)
    {
        float k = 1f - MathF.Exp(-7f * Math.Min(dt, 0.05f));
        bool hangs = crIs == LoadIs.Hangs || crIs == LoadIs.Comes || crIs == LoadIs.Falls;
        var on = new Vector3(crRopeAt.x + crSwing.x, crBaseY + (hangs ? crDy : crHookDy + crHookUp), crRopeAt.z + crSwing.z);
        if (crIs == LoadIs.Gone && Time.time - crLandedAt < 2.2f) on = new Vector3(crAt.x, crBaseY + crDy + 0.4f, crAt.z);      // (what came of it)
        crCamAt += (on - crCamAt) * k;
        if (crView == 0)
        {
            var back = (Vector3)(Quaternion.Euler(crCamPitch, crCamYaw, 0f) * new UnityEngine.Vector3(0f, 0f, -1f));
            float far = crCamFar;
            // (nothing of the building between it and the load)
            if (Physics.SphereCast(crCamAt + back * 1.3f, 0.25f, back, out RaycastHit hit, far - 1.3f, SurfacesMask(), QueryTriggerInteraction.Ignore)) far = Math.Max(1.6f, hit.distance + 1.2f);
            crCamNow = far < crCamNow ? far : crCamNow + (far - crCamNow) * k;
            drP = crCamAt + back * crCamNow;
            drR = Quaternion.LookRotation(back * -1f, UnityEngine.Vector3.up);
            drFov = 66f;
        }
        else if (crView == 1)
        {
            drP = crRopeAt + new Vector3(0f, -1.0f, 0f) + new Vector3(MathF.Sin(crCamYaw / 57.29578f), 0f, MathF.Cos(crCamYaw / 57.29578f)) * -1.5f;
            drR = Quaternion.LookRotation(crCamAt - drP, new Vector3(MathF.Sin(crCamYaw / 57.29578f), 0f, MathF.Cos(crCamYaw / 57.29578f)));
            drFov = Math.Clamp(2f * 57.29578f * MathF.Atan(6.5f / Math.Max(4f, drP.y - crCamAt.y)), 16f, 70f);
        }
        else
        {
            Vector3 eye = player.transform.position; eye.y += 1.65f;
            if (viewCam != null && drRealFov > 0f) { var par = viewCam.transform.parent; eye = drMoved ? (par != null ? par.TransformPoint(drRealP) : drRealP) : viewCam.transform.position; }
            drP = eye;
            drR = Quaternion.LookRotation(crCamAt - eye, UnityEngine.Vector3.up);
            drFov = 60f;
        }
        drAimed = true;
    }
    private void CraneHud()
    {
        string load = crIs switch
        {
            LoadIs.Hangs => crBlocked ? "<color=#ffb040>the load is against something</color>" : $"load {Math.Max(0f, crAt.y + crDy - LoadLow - (float.IsFinite(crUnderY) ? crUnderY : 0f)):0.0} m up",
            LoadIs.Falls => "<color=#ff6a5a>let go</color>", LoadIs.Gone => "<color=#60e090>nothing on the hook: R brings the next load</color>", _ => "the next load is coming"
        };
        string view = crView == 0 ? "round the load" : crView == 1 ? "from the trolley" : "from where you stand";
        SanguineMenu.Hud($"<b>TOWER CRANE</b>    {load}    reach {crReach:0} m    view: {view}", "W A S D: move    E / Q or wheel: up / down    Shift: faster    left button: LET GO    R: next load    V: view    X: hand it back");
    }
    private string CraneDriveStatus()
    {
        string s = $"{(crCanDrive ? $"driven {crDrivenSL}x{(drOn == Drives.Crane ? " (now)" : "")}, turned {Mathf.DeltaAngle(0f, crYaw):0} degrees, reach {crReach:0.0} m, hanging {crSwing.magnitude:0.0} m off straight, ran into things {crBumpsSL}x, let down on parts of CARLs {crPressedSL}" : "can't be driven")}";
        crDrivenSL = crBumpsSL = crPressedSL = 0;
        return s;
    }
}
