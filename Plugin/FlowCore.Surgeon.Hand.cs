using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (164) The surgeon's arm worked by hand, seen from above (owner: "you can control the machine yourself from a top down view ... another injection could be added
/// to keep him alive longer so you can mess with him more (but if it were to realistically kill him, then it should), and maybe even a feature to cut and pull
/// back some of his skin"). The mouse moves the tool over him, the left button puts it to work, the wheel (or 1-6) changes it:
/// saw (cuts along its blade, the deeper the longer it is held; a limb, his neck, his skull, his trunk right through), scalpel (his skin, wherever it is drawn),
/// gripper (at the edge of a shallow cut: peels his skin back the way it is pulled; at a deep one in his trunk: pulls it open; in an opening: takes out what is
/// behind it; an organ lying there: carries it), drill, and two injections. What is cut is cut for the game as well (its own stab, shallow or deep, its wound
/// made small under ours): it bleeds, and hits what lies there. Both injections, and his skin peeled back, are on the touch screen too (OpNeedle, OpPeel).
/// </summary>
internal sealed partial class FlowCore
{
    private enum Hand { Saw, Scalpel, Grip, Drill, Lethal, Alive, Claw, Iron, Acid, Frost, Staple, Hammer, Shock }
    private static readonly string[] HandWords = { "Saw", "Scalpel", "Gripper", "Drill", "Lethal injection", "Keep-alive injection", "Claw", "Cauterizer", "Acid sprayer", "Liquid nitrogen", "Stapler", "Hammer", "Defibrillator" };
    private const int HandN = 13;
    // (172) the keys 1-9, 0 and -; an older maps download hasn't all of them
    private static readonly KeyCode[] HandKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0, KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket };
    private bool HasTool(Hand h) => h == Hand.Saw || h == Hand.Drill || (h == Hand.Claw ? HasClaw : HasSub(SubOf(h)));
    private int ToolCount() { int n = 0; for (int i = 0; i < HandN; i++) if (HasTool((Hand)i)) n++; return n; }
    private string ToolKeys => HasTool(Hand.Shock) ? "1-9, 0, -, =, [" : HasTool(Hand.Staple) ? "1-9, 0, -" : HasClaw ? "1-7" : "1-6";
    private static int SlotOf(Hand h) => h == Hand.Saw ? 0 : h == Hand.Drill ? 1 : 2;
    // what is in the third place on the hub: 0 the lethal syringe, 1 the other, 2 the scalpel, 3 the gripper; (172) 4 the cauterizer, 5 acid, 6 liquid nitrogen, 7 the stapler; (173) 8 the hammer, 9 the defibrillator
    private const int SgSubN = 10;
    private Transform[] sgSubs = new Transform[SgSubN];
    private readonly Transform[] sgJaws = new Transform[2];
    private int sgSub, sgSubShown = -1;
    private float sgJaw = 1f, sgJawTo = 1f;                   // (1 open)
    private const float SgHand = 0.30f;                       // (from its wrist down to what the gripper holds)

    private Hand mhTool;
    private Vector3 mhWant, mhP, mhPress, mhOrg, mhTipWas;
    private float mhY, mhTop, mhDeep, mhLo, mhHi, mhAt, mhPulled, mhAdded, mhNext, mhWait, mhThroughAt = -9f, mhSquishAt, mhHudAt;
    private bool mhWas, mhLock, mhDone, mhReady;      // (mhLock: the button has to be let go of first)
    private int mhMode;                                       // the gripper: 1 peels, 2 pulls open, 3 carries, 4 reaches in
    private Slit mhSlit;
    private IntPtr mhSlitZ;
    private OpenWound mhWound;
    private HitZone mhZone;
    private Transform[] sgOverhead;                           // (the lamps over the table: not drawn while looking down from there)
    private int mhThroughsSL, mhPeelsSL, mhStabsSL, mhPullsSL, mhQuietSL, sgPeels;

    private string SetupHand()
    {
        sgSubs = new[] { sgNeedle, HpAt("Surgeon needle 2"), HpAt("Surgeon scalpel"), HpAt("Surgeon grip"), HpAt("Surgeon iron"), HpAt("Surgeon acid"), HpAt("Surgeon frost"), HpAt("Surgeon stapler"), HpAt("Surgeon hammer"), HpAt("Surgeon shock") };
        sgJaws[0] = HpAt("Surgeon jaw 0"); sgJaws[1] = HpAt("Surgeon jaw 1");
        sgSub = 0; sgSubShown = -1;
        var lamps = new List<Transform>();
        for (int i = 0; i < 3; i++) if (HpAt($"Surgical lamp {i}") is { } l && ((Vector3)l.position - tbMid).magnitude < 400f) lamps.Add(l);
        sgOverhead = lamps.ToArray();
        foreach (var t in sgSubs) if (HpCol(t) is { } c) c.enabled = false;
        foreach (var t in sgJaws) if (HpCol(t) is { } c) c.enabled = false;
        ShowSub();
        int n = 0;
        foreach (var t in sgSubs) if (t != null) n++;
        string more = SetupShock();
        return more + "; " + (n == SgSubN && sgJaws[0] != null ? $"all {n} of its small tools found" : $"only {n} of its {SgSubN} small tools found (an older maps download?)");
    }
    private bool HasSub(int i) => sgSubs[i] != null;
    private void ShowSub()
    {
        if (sgSubShown == sgSub) return;
        sgSubShown = sgSub;
        for (int i = 0; i < SgSubN; i++) try { if (sgSubs[i] != null && !sgSubs[i].WasCollected) sgSubs[i].gameObject.SetActive(i == sgSub); } catch { }
    }
    private void PoseSmall(float dt)
    {
        ShowSub();
        PoseHammer(dt);
        sgJaw += (sgJawTo - sgJaw) * (1f - MathF.Exp(-14f * dt));
        for (int i = 0; i < 2; i++) if (sgJaws[i] != null) sgJaws[i].localRotation = Quaternion.Euler((i == 0 ? 1f : -1f) * (1.5f + 15f * sgJaw), 0f, 0f);
    }

    // ======================================================================== taken over, handed back
    private string TakeOver(float now)
    {
        if (drOn == Drives.Surgeon) { EndDrive("the screen"); return "The surgeon works by itself again"; }
        if (sgTurret == null) return "";
        string how = StartDrive(Drives.Surgeon, now);
        if (drOn != Drives.Surgeon) return how;
        sgQueue.Clear();
        EndOp();
        clQueue.Clear();
        EndClawOp();
        NewPatient();
        if (tbMan == null) StrapsButton(true, now);
        NewPatient();
        mhWant = mhP = new Vector3(sgW.x, 0f, sgW.z) - tbX * 0.2f;
        mhY = sgW.y - SgLen[0]; mhTool = Hand.Saw; sgYaw = 0f; mhWas = false; mhLock = true; mhMode = 0;
        Lamps(false);
        return tbMan == null ? "Yours. Bring a CARL to the table and strap him down (the screen) to work on him" : "";
    }
    private void HandBack()
    {
        HandUp(Time.time);
        Lamps(true);
        EndOp();
        ClawLetGo(true, "handed back", Time.time);
        cwGoing = false;
    }
    private void Lamps(bool shown)
    {
        if (sgOverhead == null) return;
        foreach (var l in sgOverhead)
            foreach (var kv in hpRends)
                try { var r = kv.Value; if (r != null && !r.WasCollected && r.transform.IsChildOf(l)) r.enabled = shown; } catch { }
    }

    // the button let go, or another tool: whatever was going on ends there
    private void HandUp(float now)
    {
        if (mhSlit != null && mhSlit.O != null && mhDeep > 0f && mhTool == Hand.Saw) { mhSlit.At = -9f; try { SlitLine(now, true); } catch { } }
        if (mhPeel != null) try { PeelLetGo(now); } catch { mhPeel = null; }
        mhSlit = null; mhSlitZ = IntPtr.Zero; mhDeep = 0f; mhDone = false;
        if (mhMode == 3 || mhMode == 4) DropHeldOrgan();
        if (mhMode == 6) { mhMode = 0; for (int i = ropeGrips.Count - 1; i >= 0; i--) if (ropeGrips[i].By == 3) EndRopeGrip(i); }
        ToolsUp();
        mhMode = 0; mhWound = null; mhWait = 0f;
        sgJawTo = 1f;
    }

    // ======================================================================== each frame
    private void StepHand(float dt, float now)
    {
        var aside = Unit(Cross(tbX, SgUp));
        if (Dot(aside, sgBase - tbMid) < 0f) aside *= -1f;
        MouseMove(out float mx, out float my, out float wheel);
        bool down = KeyIsHeld(KeyCode.Mouse0), near = KeyIsHeld(KeyCode.Mouse1);
        // ---- which tool
        int pick = -1;
        for (int i = 0; i < HandN; i++) if (KeyPressed(HandKeys[i])) pick = i;
        if (KeyPressed(KeyCode.L)) SgNote(ToggleLights(now), 1.6f);
        if (MathF.Abs(wheel) > 0.01f && !down)
        {
            pick = (int)mhTool;
            for (int k = 0; k < HandN; k++) { pick = (pick + (wheel < 0f ? 1 : HandN - 1)) % HandN; if (HasTool((Hand)pick)) break; }
        }
        if (pick >= 0 && pick != (int)mhTool && HasTool((Hand)pick))
        {
            HandUp(now);
            if (mhTool == Hand.Claw) { cwGoing = false; mhWant = new Vector3(clG.x, 0f, clG.z); mhP = mhWant; mhHudAt = 0f; SanguineMenu.Hud(null, null); }
            mhTool = (Hand)pick; mhLock = down;
            if (mhTool == Hand.Claw) { ClawTaken(down); mhHudAt = 0f; }
            HazSound(HazardSound.Switch, sgW, 0.2f, 6f, 1.3f);
        }
        if (mhTool == Hand.Claw) { StepClawHand(mx, my, down && !mhLock, near, aside, dt, now); if (!down) mhLock = false; mhWas = false; return; }
        if (!down) { if (mhWas) HandUp(now); mhLock = false; }
        mhWas = down;
        int slot = SlotOf(mhTool);
        sgTool = slot;
        if (slot == 2) sgSub = SubOf(mhTool);
        float len = SgLen[slot];
        // ---- the blade turned
        bool blade = mhTool == Hand.Saw || mhTool == Hand.Scalpel;
        float turn = (KeyIsHeld(KeyCode.E) ? 1f : 0f) - (KeyIsHeld(KeyCode.Q) ? 1f : 0f);
        if (blade && turn != 0f && mhDeep < 0.012f) sgYaw = Mathf.Repeat(sgYaw + turn * 110f * dt + 180f, 360f) - 180f;
        // ---- moved, no faster than what it is in lets it
        var vr = (Vector3)(drR * UnityEngine.Vector3.right); vr.y = 0f; vr = vr.magnitude > 0.1f ? Unit(vr) : tbX * -1f;
        var vu = (Vector3)(drR * UnityEngine.Vector3.up); vu.y = 0f; vu = vu.magnitude > 0.1f ? Unit(vu) : aside;
        mhWant += (vr * mx + vu * my) * (near ? 0.006f : 0.011f);
        var from = mhWant - tbMid;
        mhWant = tbMid + tbX * Math.Clamp(Dot(from, tbX), -1.25f, 1.25f) + aside * Math.Clamp(Dot(from, aside), -1.0f, 1.0f);
        mhWant.y = 0f; mhP.y = 0f;
        var go = mhWant - mhP;
        var bd = BladeWay();                                  // (along its blade, over the table)
        bool inHim = mhDeep > 0.004f || mhMode != 0;
        if (mhTool == Hand.Saw && mhDeep > 0.008f)
        {
            var n0 = Unit(Cross(bd, SgUp));
            go = bd * Math.Clamp(Dot(go, bd), -0.17f * dt, 0.17f * dt) + n0 * Math.Clamp(Dot(go, n0), -0.012f * dt, 0.012f * dt);
        }
        else if ((mhTool == Hand.Drill || slot == 2 && sgSub < 2) && mhDeep > 0.004f) go = default;
        else
        {
            float most = (mhTool == Hand.Scalpel && mhDeep > 0.001f ? 0.20f : mhMode == 1 ? 0.26f : mhMode == 2 ? 0.30f : down && mhTool >= Hand.Iron ? 0.45f : 1.7f) * dt, l = go.magnitude;
            if (l > most) go *= most / l;
        }
        mhP += go;
        if (mhMode == 1 && mhPeel != null) try { PeelPull(mhPeel, ref mhP, now); mhP.y = 0f; } catch (Exception e) { HpSay($"his skin couldn't be pulled back: {e.Message}"); mhPeel = null; mhMode = 0; }
        // (it doesn't run far ahead of what it can do)
        { var ah = mhWant - mhP; float l = ah.magnitude, most = inHim ? 0.05f : 0.30f; if (l > most) mhWant = mhP + ah * (most / l); }

        // ---- what is under it
        bool on = HisTop(mhP.x, mhP.z, out var z, out var rb, out bool piece, out float top, out var com);
        bool neck = false;
        Rigidbody headRb = null;
        if (OnTable && (mhTool == Hand.Saw || mhTool == Hand.Scalpel)) neck = AtNeck(mhP, out headRb, out float neckTop) && Fix(neckTop, ref on, ref top, ref z);
        bool Fix(float t, ref bool o, ref float tp, ref HitZone zz) { if (tbMan.Chest == null) return false; if (!o) { tp = t; o = true; } zz = tbMan.Chest; return true; }
        mhTop += ((on ? top : tbTop) - mhTop) * (1f - MathF.Exp(-18f * dt));
        if (on && MathF.Abs(top - mhTop) < 0.004f) mhTop = top;
        mhZone = on ? z : null;
        // (over him and turned the right way before it goes in)
        mhReady = Turned && MathF.Abs(sgW.x - mhP.x) + MathF.Abs(sgW.z - mhP.z) < 0.05f;
        bool work = down && !mhLock && mhReady;
        float hover = mhTop + (on ? 0.055f : 0.10f), wantY = hover, rate = 0.9f;
        sgSpinTo = blade && mhTool == Hand.Saw ? (down ? 1f : 0.35f) : mhTool == Hand.Drill && down ? 1f : 0f;
        // (172) a part of him frozen solid breaks at a touch of anything hard; the two sprays work from above
        if (work && on && mhTool is Hand.Saw or Hand.Scalpel or Hand.Grip or Hand.Drill or Hand.Staple && work && on && mhY < mhTop + 0.006f && FrozenTouch(z, new Vector3(mhP.x, mhTop, mhP.z), HandWords[(int)mhTool], now)) { mhLock = true; work = false; mhDeep = 0f; }
        if (work && mhTool is Hand.Acid or Hand.Frost && work)
        {
            wantY = mhTop + 0.055f; rate = 0.6f;
            if (mhY < mhTop + 0.12f) { if (mhTool == Hand.Acid) WorkAcid(on, z, dt, now); else WorkFrost(on, z, rb, dt, now); }
        }
        else if (work && mhTool == Hand.Hammer) WorkHammer(ref wantY, ref rate, on, z, rb, dt, now);
        else if (work && (mhTool != Hand.Saw && mhTool != Hand.Drill || sgSpin > 0.55f))
        {
            float tip = mhY;
            if (tip > mhTop + 0.003f && mhDeep <= 0f) { wantY = mhTop; rate = 0.45f; }
            else if (mhTool == Hand.Saw) WorkSaw(ref wantY, ref rate, on, neck, headRb, z, rb, piece, com, bd, dt, now);
            else if (mhTool == Hand.Scalpel) WorkScalpel(ref wantY, ref rate, on, z, go, dt, now);
            else if (mhTool == Hand.Grip) WorkGrip(ref wantY, ref rate, on, z, go, dt, now);
            else if (mhTool == Hand.Drill) WorkDrill(ref wantY, ref rate, on, z, now);
            else if (mhTool == Hand.Iron) WorkIron(ref wantY, ref rate, on, z, rb, dt, now);
            else if (mhTool == Hand.Staple) WorkStaple(ref wantY, ref rate, on, z, rb, now);
            else if (mhTool == Hand.Shock) WorkShock(ref wantY, ref rate, on, z, rb, dt, now);
            else WorkNeedle(ref wantY, ref rate, on, z, dt, now);
        }
        else if (!down) mhDeep = 0f;
        mhY += Math.Clamp(wantY - mhY, -rate * dt, Math.Max(rate, 0.5f) * dt);
        sgSpeed = 2.4f;
        sgTo = new Vector3(mhP.x, Math.Max(mhY, tbTop + 0.012f) + len, mhP.z);
        HandView(aside, near || inHim, dt);
        if (now >= mhHudAt || now < mhHudAt - 1f) { mhHudAt = now + 0.2f; HandHud(now); }
    }
    private static int SubOf(Hand h) => h switch { Hand.Lethal => 0, Hand.Alive => 1, Hand.Scalpel => 2, Hand.Iron => 4, Hand.Acid => 5, Hand.Frost => 6, Hand.Staple => 7, Hand.Hammer => 8, Hand.Shock => 9, _ => 3 };
    // the line its blade cuts along
    private Vector3 BladeWay() => Unit(Cross((Vector3)(Quaternion.AngleAxis(sgYaw, UnityEngine.Vector3.up) * (UnityEngine.Vector3)tbX), SgUp));

    // from over him, a little from the side away from the arm; closer when it works
    private float mhNear;
    private Vector3 mhLook;
    // (168: the claw's arm comes from the near side and would lie over what it holds: for it the view leans over from the far side, the picture the same way up)
    private float mhOver = -1f;
    private void HandView(Vector3 aside, bool close, float dt, Vector3? at = null)
    {
        var mhP = at ?? this.mhP;
        bool claw = at != null;
        mhOver = !drAimed ? (claw ? 1f : -1f) : mhOver + Math.Clamp((claw ? 1f : -1f) - mhOver, -2.6f * dt, 2.6f * dt);
        float ov = 0.5f + 0.5f * mhOver; ov = ov * ov * (3f - 2f * ov);
        float k = 1f - MathF.Exp(-4f * Math.Min(dt, 0.05f));
        mhNear += ((close ? 1f : 0f) - mhNear) * k;
        var mid = tbMid + (new Vector3(mhP.x, tbMid.y, mhP.z) - tbMid) * (0.45f + 0.45f * mhNear);
        if (!drAimed) mhLook = mid; else mhLook += (mid - mhLook) * k;
        var look = mhLook + aside * (0.140f * mhNear * (1f - ov));        // (166: up a little when close, so its display stays in the picture)
        Vector3 far = SgUp * (1.62f - 0.58f * mhNear) - aside * (0.62f - 0.10f * mhNear), beyond = SgUp * (1.40f - 0.42f * mhNear) + aside * (0.95f - 0.28f * mhNear);
        drP = look + Vector3.Lerp(far, beyond, ov);
        drR = Quaternion.LookRotation(look + SgUp * 0.10f - aside * 0.02f - drP, aside);
        drFov = 58f;
        drAimed = true;
    }

    private void HandHud(float now)
    {
        // (166: on the arm's own display now, FlowCore.Surgeon.Screen.cs; only the keys, for the first seconds)
        if (dpArm != null) { SanguineMenu.Hud(null, now - drAt < 9f ? $"mouse: move    left button: work    right button: closer    wheel or {ToolKeys}: tool    Q / E: turn the blade    X: hand it back" : null); return; }
        var s = new System.Text.StringBuilder();
        for (int i = 0; i < HandN; i++)
        {
            if (i == 6 || !HasTool((Hand)i)) continue;
            if (i > 0) s.Append("   ");
            s.Append(i == (int)mhTool ? $"<b><color=#ffb040>[{i + 1} {HandWords[i]}]</color></b>" : $"<color=#b8c4c8>{i + 1} {HandWords[i]}</color>");
        }
        string keys = "mouse: move    left button: work    right button: closer    wheel or 1-6: tool    Q / E: turn the blade    X: hand it back";
        string him = "nobody on the table";
        if (tbMan != null)
            try
            {
                var inj = tbMan.Injuries;
                bool dead = tbMan.Dead, awake = tbMan.Motor != null && tbMan.Motor.Conscious;
                him = dead ? "<color=#ff6a5a>he is dead</color>" : $"heart {inj.HeartRate:0}   blood {Math.Clamp(inj.BloodFraction, 0f, 1.5f) * 100f:0}%   {(awake ? "awake" : "passed out")}{(DoseLeft(tbMan, now) is var left && left > 0f ? $"   <color=#60e090>kept alive {left:0} s</color>" : "")}";
            }
            catch { him = ""; }
        SanguineMenu.Hud(s.ToString(), $"{him}    |    {keys}");
    }

    // ======================================================================== his skin under a place over the table
    private readonly List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> mhParts = new();
    private float mhPartsAt;
    private bool HisTop(float x, float zz, out HitZone zone, out Rigidbody rb, out bool piece, out float top, out Vector3 com, bool noArms = false)
    {
        zone = null; rb = null; piece = false; top = tbTop; com = default;
        if (!OnTable) return false;
        float now = Time.time;
        if (now >= mhPartsAt || now < mhPartsAt - 1f) { mhPartsAt = now + 0.1f; mhParts.Clear(); mhParts.AddRange(PartsNow(tbMan)); }
        float best = tbTop - 0.05f;
        foreach (var (z, b, sh, pc) in mhParts)
        {
            if (z == null || b == null || sh == null || sh.WasCollected || b.WasCollected || !b.detectCollisions) continue;
            var bb = sh.bounds;
            Vector3 lo = bb.min, hi = bb.max;
            if (x < lo.x || x > hi.x || zz < lo.z || zz > hi.z || hi.y < best) continue;
            if (noArms && RegionOf(z) is not (BodyRegion.Pelvis or BodyRegion.Chest) && z.name is { } zn && (zn.EndsWith("arm") || zn.EndsWith("hand"))) continue;
            // (down onto it, each step as far as nothing of it is near)
            var p = new Vector3(x, hi.y + 0.002f, zz);
            for (int i = 0; i < 14 && p.y > lo.y; i++)
            {
                float d = ((Vector3)sh.ClosestPoint(p) - p).magnitude;
                if (d < 0.003f) { if (p.y > best) { best = p.y; zone = z; rb = b; piece = pc; } break; }
                p.y -= d;
            }
        }
        if (zone == null) return false;
        com = rb.worldCenterOfMass;
        top = best;
        // (his skin itself, where the game says it is)
        try
        {
            var t = HumanoidTissue.Of(tbMan);
            if (t != null && SkinUnder(t, zone, new Vector3(x, best, zz), out var rest))
            {
                Vector3 w = HumanoidTissue.FromRest60(zone, rest);
                if (IsFiniteV(w) && MathF.Abs(w.y - best) < 0.07f && MathF.Abs(w.x - x) + MathF.Abs(w.z - zz) < 0.05f) top = w.y;
            }
        }
        catch { }
        return true;
    }
    // between his head and his chest there is no part of the game's
    private bool AtNeck(Vector3 p, out Rigidbody head, out float top)
    {
        head = null; top = 0f;
        try
        {
            if (HeadOf(tbId).Off || tbMan.Head == null) return false;
            head = tbMan.Head.Body;
            if (head == null || !head.detectCollisions) return false;
            Vector3 c = head.worldCenterOfMass;
            var d = new Vector3(p.x - c.x, 0f, p.z - c.z);
            float al = Dot(d, tbX), si = MathF.Abs(Dot(d, Unit(Cross(tbX, SgUp))));
            top = c.y + 0.06f;
            return al > -0.235f && al < -0.125f && si < 0.085f && ((Vector3)tbMan.Chest.Body.worldCenterOfMass - c).magnitude < 0.6f;
        }
        catch { return false; }
    }

    // ======================================================================== the saw
    private void WorkSaw(ref float wantY, ref float rate, bool on, bool neck, Rigidbody headRb, HitZone z, Rigidbody rb, bool piece, Vector3 com, Vector3 bd, float dt, float now)
    {
        if (!on || z == null || now - mhThroughAt < 0.55f) { wantY = mhTop + 0.05f; mhDeep = 0f; mhSlit = null; return; }
        var region = RegionOf(z);
        bool trunk = !neck && Trunkish(region), head = !neck && region == BodyRegion.Head;
        float thick = neck ? 0.115f : trunk ? 0.110f : head ? 0.055f : Math.Clamp(2f * (mhTop - com.y), 0.07f, 0.24f);
        // deeper as long as it is held down, slower through bone
        bool bone = !trunk && !head && mhDeep > thick * 0.35f && mhDeep < thick * 0.7f;
        mhDeep = Math.Min(thick, Math.Max(mhDeep, mhTop - mhY) + (bone || head ? 0.030f : trunk ? 0.040f : 0.060f) * dt);
        wantY = mhTop - mhDeep; rate = 0.2f;
        var at = new Vector3(mhP.x, mhTop - Math.Min(mhDeep, 0.02f), mhP.z);
        SawSprays(at, bd * (Rand() < 0.5f ? 1f : -1f), 0.8f, now);
        if (trunk && region == BodyRegion.Chest && Rand() < 0.03f) GoreSound(GoreMix.Kind.Crunch, at, 0.4f, 1.2f);
        // the cut: as far along as the blade has been, wider the deeper it stands in him
        if (mhSlit == null || mhSlitZ != z.Pointer) { mhSlit = new Slit(); mhSlitZ = z.Pointer; mhOrg = mhP; mhLo = mhHi = 0f; }
        float s = Dot(mhP - mhOrg, bd), chord = 0.72f * MathF.Sqrt(Math.Max(0f, 2f * SgSawR * mhDeep - mhDeep * mhDeep));
        mhLo = Math.Min(mhLo, s - chord); mhHi = Math.Max(mhHi, s + chord);
        mhTipWas = bd;
        if (!head || HeadOf(tbId).Done == 0) try { SlitLine(now, false); } catch { }
        // ---- through
        var n = Unit(Cross(bd, SgUp));
        if (mhDeep < thick * 0.985f) { mhAt = now; return; }
        string words = "", what = z.name;
        int made = 0;
        if (neck)
        {
            if (MathF.Abs(Dot(n, tbX)) < 0.6f) return;
            Vector3 c = headRb.worldCenterOfMass;
            var cp = new Vector3(mhP.x, c.y, mhP.z);
            made = Chop(tbMan, headRb, cp, tbX, Vector3.down, 0.15f, true, true, ref words, 0.17f, false);
            if (made > 0) { sgDone.Add(10); sgDone.Add(9); }
            what = "neck";
            HeadBlood(cp, Unit(tbX + SgUp * 0.5f), 0.4f, 60, now);
            try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
        }
        else if (head)
        {
            // (our own head breaking, as the table saw's: FlowCore.Site.Saw.cs)
            if (now - mhAt < 0.25f || HeadsK <= 0f) return;
            var ch = tbMan.Chest;
            var hit = new Vector3(mhP.x, mhTop - 0.03f, mhP.z);
            if (ch == null || piece || HeadOf(tbId).Off) { HeadBlood(hit, SgUp, 0.4f, 3, now); return; }
            var to = Dot((Vector3)ch.transform.position - hit, n) >= 0f ? n : n * -1f;
            if (GrindHead(tbMan, tbId, hit, to, 0f, now, out string how, out bool broke, "the surgeon's saw") && broke)
            {
                mhThroughAt = now + 0.6f; mhDeep = 0f; mhSlit = null; mhThroughsSL++;
                HeadBlood(hit, Unit(SgUp + bd * 0.4f), 0.45f, 40, now);
                try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
                HpSay($"body {tbId}'s head opened with the surgeon's saw by hand: {how}");
            }
            return;
        }
        else if (trunk)
        {
            // (its blade is only 13 cm deep: held there across him a while longer)
            if (now - mhAt < 1.6f || MathF.Abs(Dot(n, tbX)) < 0.75f) return;
            made = Chop(tbMan, rb, new Vector3(mhP.x, com.y, mhP.z), n, Vector3.down, 0.30f, true, false, ref words, 0.42f, piece);
            if (made > 0) try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
        }
        else
        {
            var axis = Unit((Vector3)(rb.rotation * UnityEngine.Vector3.up));
            if (MathF.Abs(Dot(axis, n)) < 0.5f) return;       // (along it: only opened)
            // (the side away from his trunk goes)
            var root = tbMan.Chest?.Body;
            if (root != null && Dot(axis, com - (Vector3)root.worldCenterOfMass) < 0f) axis *= -1f;
            if (Dot(n, axis) < 0f) n *= -1f;
            made = Chop(tbMan, rb, new Vector3(mhP.x, com.y, mhP.z), n, Vector3.down, 0.15f, true, false, ref words, 0.17f, piece);
        }
        mhThroughAt = now;
        var p = new Vector3(mhP.x, neck ? mhTop - 0.05f : com.y, mhP.z);
        if (made > 0)
        {
            ownChopAt = -9f; sawCutBody = tbMan.Pointer; sawCutAt = now;      // (a machine's blade: cut ends of ours)
            sgCutsSL++; mhThroughsSL++;
            mhPartsAt = 0f;
            GoreSound(GoreMix.Kind.Burst, p, 0.6f, 1.05f);
            HeadBlood(p, Unit(n + SgUp * 0.5f), 0.5f, trunk ? 60 : 36, now);
            NoteBleeding(p);
        }
        mhDeep = 0f; mhSlit = null;
        HpSay($"body {tbId}'s {what} sawn through by hand ({thick * 100f:0} cm): {(made > 0 ? "off" : "not cut by the game")} ({words})");
    }
    // the cut so far, as a gash of ours
    private void SlitLine(float now, bool last)
    {
        if (mhSlit == null || mhZone == null || mhZone.Pointer != mhSlitZ) return;
        Vector3 a = mhOrg + mhTipWas * mhLo, c = mhOrg + mhTipWas * mhHi;
        a.y = c.y = mhTop;
        SlitAlong(mhSlit, mhZone, a, c, Math.Clamp(mhDeep, 0.006f, 0.10f), now);
    }

    // ======================================================================== the scalpel
    private void WorkScalpel(ref float wantY, ref float rate, bool on, HitZone z, Vector3 went, float dt, float now)
    {
        if (!on || z == null) { wantY = mhTop + 0.03f; mhDeep = 0f; mhSlit = null; return; }
        wantY = mhTop - 0.009f; rate = 0.12f;
        mhDeep = Math.Clamp(mhTop - mhY, 0.0011f, 0.009f);
        // its edge turned the way it goes
        if (went.magnitude > 0.05f * dt)
        {
            var x = Cross(Unit(went), SgUp);
            float want = Signed(tbX, x), off = Mathf.DeltaAngle(sgYaw, want);
            if (off > 90f) off -= 180f; else if (off < -90f) off += 180f;
            sgYaw += off * (1f - MathF.Exp(-7f * dt));
        }
        if (mhDeep < 0.003f) return;
        // (168: one line, as the hand goes; over a cut that is there: that one deeper. FlowCore.Open.Strokes.cs)
        mhSlit ??= new Slit();
        var tip = new Vector3(mhP.x, mhTop, mhP.z);
        if (!mhSlit.Any || (tip - mhSlit.LastW).magnitude > 0.005f)
        {
            mhSlit.LastW = tip;
            try { SlitTo(mhSlit, z, tip, 0.010f, now, "the surgeon's scalpel"); } catch (Exception e) { if (doseErrors++ < 2) Plugin.L.LogWarning($"Sanguine: a scalpel's cut: {e.Message}"); }
        }
        if (now >= mhNext && went.magnitude > 0.05f * dt)
        {
            mhNext = now + 0.14f;
            var at = new Vector3(mhP.x, mhTop, mhP.z);
            HeadBlood(at + SgUp * 0.004f, SgUp, 0.6f, 1, now);
            NoteBleeding(at);
            sgBites = now;
            if (now >= mhSquishAt) { mhSquishAt = now + 0.5f; GoreSound(GoreMix.Kind.Squish, at, 0.16f, 1.5f); }
        }
    }

    // ======================================================================== the gripper
    private void WorkGrip(ref float wantY, ref float rate, bool on, HitZone z, Vector3 went, float dt, float now)
    {
        var at = new Vector3(mhP.x, mhTop, mhP.z);
        if (mhMode == 0)
        {
            if (mhDone) { wantY = mhTop + 0.004f; rate = 0.3f; return; }
            wantY = mhTop - 0.006f; rate = 0.25f;
            if (mhY > mhTop + 0.002f) return;
            sgJawTo = 0f;
            if ((mhWait += dt) < 0.14f) return;
            mhWait = 0f; mhDone = true;
            Grab(on, z, at, now);
            return;
        }
        if (mhMode == 4)
        {
            // (its hand in the opening until the organ is there)
            wantY = mhTop - 0.05f; rate = 0.3f;
            if ((mhWait += dt) < 0.32f) return;
            TakeHold(mhAt);
            mhMode = sgOrgan != null ? 3 : 0;
            if (sgOrgan != null) GoreSound(GoreMix.Kind.Pull, at, 0.6f, 0.85f);
            return;
        }
        if (mhMode == 3)
        {
            wantY = Math.Max(mhTop + 0.13f, tbTop + 0.24f); rate = 0.35f;
            if (sgOrgan == null) mhMode = 0;
            else if (Rand() < 0.10f) Droplets.Launch(new Vector3(mhP.x, mhY - 0.02f, mhP.z) + RandomDir() * 0.02f, new Vector3(0f, -0.2f, 0f), 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, 0.3f);
            return;
        }
        if (mhMode == 6)
        {
            // (175) his intestines in its jaws: up with them, they come out after it
            wantY = Math.Max(mhTop + 0.26f, tbTop + 0.36f); rate = 0.40f;
            if (Rand() < 0.08f) Droplets.Launch(new Vector3(mhP.x, mhY - 0.02f, mhP.z) + RandomDir() * 0.02f, new Vector3(0f, -0.2f, 0f), 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, 0.25f);
            return;
        }
        if (mhMode == 5)
        {
            // (171) a piece of his skin in its jaws
            wantY = Math.Max(mhTop + 0.12f, tbTop + 0.20f); rate = 0.35f;
            return;
        }
        if (mhMode == 1)
        {
            // his skin pulled back the way it is dragged, lifted as it comes (PeelPull, from StepHand)
            if (mhPeel == null) { mhMode = 0; return; }
            float up = (new Vector3(mhP.x, 0f, mhP.z) - new Vector3(mhPeel.Front.x, 0f, mhPeel.Front.z)).magnitude;
            wantY = mhTop + 0.016f + 0.34f * Math.Min(up, 0.22f); rate = 0.35f;
        }
        else
        {
            // a deep cut pulled open, wider with every bit of pulling
            wantY = mhTop - 0.012f; rate = 0.3f;
            mhPulled += went.magnitude;
            if (mhPulled - mhAdded > 0.012f && now >= mhNext && mhWoundTotal < 9f)
            {
                mhNext = now + 0.12f;
                float add = Math.Min((mhPulled - mhAdded) * 32f, 1.4f);
                mhAdded = mhPulled; mhWoundTotal += add;
                try { mhWound = PullOpen(mhWound, mhZonePeel, mhPeelA, mhPeelB, add, now); } catch (Exception e) { HpSay($"the cut couldn't be pulled open: {e.Message}"); mhMode = 0; }
                mhPullsSL++;
                HeadBlood(at, SgUp, 0.5f, 3, now);
                if (Rand() < 0.3f && RegionOf(mhZonePeel) == BodyRegion.Chest) GoreSound(GoreMix.Kind.Crunch, at, 0.6f, 0.85f);
            }
        }
        if (went.magnitude > 0.03f * dt && now >= mhSquishAt)
        {
            mhSquishAt = now + 0.45f + 0.3f * Rand();
            GoreSound(mhMode == 1 ? GoreMix.Kind.Pull : GoreMix.Kind.Squish, at, 0.4f, 0.95f + 0.2f * Rand());
            HeadBlood(at, SgUp, 0.7f, 2, now);
            NoteBleeding(at);
            sgBites = now;
        }
    }
    private HitZone mhZonePeel;
    private Vector3 mhPeelA, mhPeelB;
    private float mhPeelHalf, mhWoundTotal;

    // what its jaws have closed on
    private void Grab(bool on, HitZone z, Vector3 at, float now)
    {
        // an organ lying or hanging there
        Gut best = null; float most = 0.055f;
        foreach (var g in guts)
        {
            if (g.Go == null || g.B == null || g.Jelly) continue;
            for (int k = 0; k < g.B.N; k++) { var d = g.B.X[k] - at; d.y *= 0.6f; float l = d.magnitude; if (l < most) { most = l; best = g; } }
        }
        if (best != null) { HoldGut(best); mhMode = 3; GoreSound(GoreMix.Kind.Squish, at, 0.35f, 1.1f); return; }
        if (JawsOnBowel(at, now)) return;                    // (175)
        // (171) a piece of his skin that lies there
        if (TakePeltAt(at, now)) return;
        var t = on && z != null ? HumanoidTissue.Of(tbMan) : null;
        if (t == null || !SkinUnder(t, z, at, out var rest)) { SgNote("Nothing there to take hold of", 1.6f); return; }
        int chain = HumanoidTissue.ChainOf(z);
        bool chest = RegionOf(z) == BodyRegion.Chest, trunk = Trunkish(RegionOf(z));
        // a flap of his skin that hangs there: on with that
        if (PeelAgain(at) is { } again) { mhPeel = again; mhZonePeel = again.Z; mhMode = 1; mhNext = 0f; GoreSound(GoreMix.Kind.Pull, at, 0.4f, 1.1f); return; }
        // in an opening: what is behind it
        foreach (var q in opens)
        {
            if (q.Gash || q.Rim == null || q.Bullet || q.Kind >= 6 && q.Kind <= 9 || q.Kind == 11 || q.Id != tbId || q.Body != tbMan.Pointer || q.Chain != chain || q.Into != null || !Covers(q, rest, 0.004f)) continue;
            if (!trunk) { SgNote("Nothing in there to take out", 1.6f); return; }
            if (JawsIntoBelly(q, at, now)) { HpSay($"the gripper in body {tbId}'s {z.name}: his intestines"); return; }
            int kind = TakeOut(z, at, chest, now, out string said);
            HpSay($"the gripper in body {tbId}'s {z.name}: {said}");
            if (kind < 0) { SgNote("Nothing left in there to take out", 1.6f); return; }
            mhMode = 4; mhAt = now; mhWait = 0f;
            GoreSound(GoreMix.Kind.Squish, at, 0.6f, 0.8f);
            return;
        }
        // at a cut
        bool cut = CutAt(rest, chain, out var gash, out float deep, out var ca, out var cb, out float whole, out var cutEdge);
        if (!cut && BaredEdge(rest, chain, out var edge, out float wide, out var bareEdge))
        {
            // (169: at the edge of where his skin is off already: on from there, any way)
            edge.y = mhTop;
            mhPeel = PeelFrom(z, edge, wide, bareEdge, true);
            if (mhPeel == null) { SgNote("His skin won't come off there", 1.8f); return; }
            mhZonePeel = z; mhMode = 1; mhNext = 0f; peelsEdgeSL++;
            GoreSound(GoreMix.Kind.Pull, at, 0.4f, 1.15f);
            return;
        }
        if (!cut) { SgNote("Cut him there first: the gripper takes hold of a cut's edge", 2.2f); return; }
        mhZonePeel = gash.Zone;
        mhPeelA = HumanoidTissue.FromRest60(mhZonePeel, ca); mhPeelB = HumanoidTissue.FromRest60(mhZonePeel, cb);
        mhPulled = mhAdded = 0f; mhWoundTotal = 0f; mhWound = null; mhNext = 0f;
        if (trunk && deep >= 0.022f) { mhMode = 2; GoreSound(GoreMix.Kind.Pull, at, 0.6f, 0.8f); return; }
        // (peeled as wide as that cut is long, from the nearest place on it)
        var ab = mhPeelB - mhPeelA;
        float len = ab.magnitude, half = Math.Clamp(Math.Min(whole, len) * 0.5f, 0.018f, 0.055f), k0 = len > 1e-3f ? Math.Clamp(Dot(at - mhPeelA, ab) / (len * len), 0f, 1f) : 0.5f;
        if (len > 1e-3f) { float m = Math.Min(0.5f, half / len); k0 = Math.Clamp(k0, m, 1f - m); }
        var press = mhPeelA + ab * k0;
        // (its cut bends: the place on it, not on the straight line between its ends)
        if ((new Vector3(press.x - at.x, 0f, press.z - at.z)).magnitude > 0.02f) press = at;
        press.y = mhTop;
        mhPeel = PeelFrom(z, press, half, cutEdge);
        if (mhPeel == null) { SgNote("His skin won't come off there", 1.8f); return; }
        mhMode = 1;
        GoreSound(GoreMix.Kind.Pull, at, 0.4f, 1.15f);
    }
    // ======================================================================== the drill, the syringes
    private void WorkDrill(ref float wantY, ref float rate, bool on, HitZone z, float now)
    {
        if (!on || z == null || !OnTable) { wantY = mhTop + 0.03f; mhDeep = 0f; return; }
        bool head = RegionOf(z) == BodyRegion.Head;
        float deepest = head ? 0.10f : 0.075f;
        wantY = mhTop - deepest; rate = mhDeep < 0.02f ? 0.035f : 0.05f;
        mhDeep = Math.Max(mhTop - mhY, 0.0045f);
        var top = new Vector3(mhP.x, mhTop, mhP.z);
        sgBites = now;
        if (!mhDone && mhDeep > 0.012f)
        {
            mhDone = true; mhAt = now;
            string stab = DrillInto(z, top, deepest, now);
            GoreSound(GoreMix.Kind.Crunch, top, 0.5f, 1.35f);
            HpSay($"body {tbId}'s {z.name} drilled by hand: {stab}");
        }
        DrillSpray(top, head, mhDeep, now);
        if (head && mhDeep > 0.06f && mhMode != 9)
        {
            mhMode = 9;                                       // (once; HandUp clears it)
            try { tbMan.Injuries?.InjureBrain(BrainInjury.Destroyed, 1f); } catch { }
            try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
        }
    }
    private void DrillSpray(Vector3 top, bool head, float deep, float now)
    {
        if (now >= sgSprayAt)
        {
            sgSprayAt = now + 0.06f;
            float a = 6.2832f * Rand();
            HeadBlood(top + new Vector3(0f, 0.01f, 0f), Unit(new Vector3(MathF.Cos(a), 0.7f, MathF.Sin(a))), 0.2f, 3, now);
            // (bone dust, and what is under it)
            if (Settings.Gore(Settings.FleshChunks) > 0f && Rand() < 0.6f) { var bit = Throw(top + new Vector3(0f, 0.012f, 0f), new Vector3(MathF.Cos(a) * 0.7f, 0.8f + 0.7f * Rand(), MathF.Sin(a) * 0.7f), 0.0015f + 0.003f * Rand(), head && deep > 0.03f && Rand() < 0.6f ? (byte)1 : (byte)2, tbMan.Pointer, tbId, now); if (bit != null) bit.Quiet = true; }
            SplatOn(sgMounts[sgTool] ?? sgHead, sgW - new Vector3(0f, 0.1f, 0f), 0.012f + 0.012f * Rand());
            NoteBleeding(top);
        }
        if (now >= sgSoundAt) { sgSoundAt = now + 0.55f; HazSound(HazardSound.SawCut, top, 0.3f, 14f, 1.8f + 0.2f * Rand()); }
    }
    private void WorkNeedle(ref float wantY, ref float rate, bool on, HitZone z, float dt, float now)
    {
        if (!on || z == null || !OnTable) { wantY = mhTop + 0.03f; mhDeep = 0f; return; }
        wantY = mhTop - 0.045f; rate = 0.25f;
        mhDeep = Math.Max(mhTop - mhY, 0.0045f);
        if (mhDone || mhDeep < 0.040f) return;
        if (mhWait == 0f) HazSound(HazardSound.Hiss, new Vector3(mhP.x, mhTop, mhP.z), 0.12f, 8f, 1.5f);
        if ((mhWait += dt) < 0.55f) return;
        mhDone = true;
        HeadBlood(new Vector3(mhP.x, mhTop, mhP.z), SgUp, 0.2f, 2, now);
        SgNote(mhTool == Hand.Alive ? KeepAlive(tbMan, now) : PutToDeath(tbMan, now), 2.6f);
    }

    // ======================================================================== what is in them
    private sealed class Dose { public RagdollBody B; public int Id; public float Until = -1f, LethalAt = -1f, SaidAt, Given; public bool Clenched, Back; }
    private readonly Dictionary<IntPtr, Dose> doses = new();
    private readonly List<IntPtr> doseGone = new();
    private int dosesAlive, dosesLethal, doseErrors;
    private float DoseLeft(RagdollBody b, float now) => b != null && doses.TryGetValue(b.Pointer, out var d) && d.Id == b.Id ? Math.Max(0f, d.Until - now) : 0f;
    private Dose DoseOf(RagdollBody b)
    {
        if (doses.TryGetValue(b.Pointer, out var d) && d.Id == b.Id) return d;
        return doses[b.Pointer] = new Dose { B = b, Id = b.Id };
    }
    private static string Vitals(RagdollBody b)
    {
        try
        {
            var i = b.Injuries;
            return $"blood {i.Blood:0} of {i.BloodCapacity:0} ({i.BloodFraction * 100f:0}%), heart {i.HeartRate:0} ({i.Rhythm}), oxygen debt {i.OxygenDebt:0.##}, brain {i.brainO2:0.##} / hypoxia {i.brainHypoxia:0.##}, burden {i.HypoxicBurden:0.##}, shock {i.shockDebt:0.##}{(i.shockDown ? " (down)" : "")}{(i.Fainted ? ", fainted" : "")}, conscious {b.Motor?.Conscious}";
        }
        catch (Exception e) { return e.Message; }
    }
    private string KeepAlive(RagdollBody b, float now)
    {
        bool dead = true;
        try { dead = b.Dead; } catch { }
        if (dead) return "Too late: he is dead";
        var d = DoseOf(b);
        if (d.LethalAt >= 0f) return "Too late: the other one is in him already";
        bool back = d.Back;
        d.Back = false;                                       // (173: brought back by the defibrillator: now it lasts)
        d.Until = Math.Min(Math.Max(now, d.Until) + 90f, now + 270f);
        d.SaidAt = now + 10f;
        dosesAlive++;
        HpSay($"body {b.Id} given something to keep him alive ({d.Until - now:0} s): {Vitals(b)}");
        return back ? $"That will hold him ({d.Until - now:0} s)" : $"He will last a while longer now ({d.Until - now:0} s)";
    }
    private string PutToDeath(RagdollBody b, float now)
    {
        bool dead = true;
        try { dead = b.Dead; } catch { }
        if (dead) return "He is dead already";
        var d = DoseOf(b);
        if (d.LethalAt < 0f) { d.LethalAt = now; d.Until = -1f; dosesLethal++; }
        return "Something for the pain";
    }
    // The one that keeps him alive: blood run into him as fast as a drip stand could (a cut that pours faster than that still empties him), his circulation, breath and wits held
    // up. What nobody lives through still kills him: no heart, no head or brain, no lung left to breathe with.
    private void StepDoses(float dt, float now)
    {
        if (doses.Count == 0) return;
        doseGone.Clear();
        foreach (var kv in doses)
        {
            var d = kv.Value;
            try
            {
                if (d.B == null || d.B.WasCollected || d.B.Id != d.Id || d.B.Dead) { if (Settings.DebugLog.Value && d.Until > now && d.B != null && !d.B.WasCollected) HpSay($"body {d.Id} died all the same, {d.Until - now:0} s of it left ({d.Given:0} ml given): {Vitals(d.B)}"); doseGone.Add(kv.Key); continue; }
                if (d.LethalAt >= 0f)
                {
                    float t = now - d.LethalAt;
                    if (t < 1.1f) continue;
                    if (t < 6.6f)
                    {
                        // every muscle clenches ..
                        d.Clenched |= Clench(d.B, 1f, 2f, dt);
                        sgBites = now;
                        if (tbMan != null && tbMan.Pointer == kv.Key) foreach (var h in tbHeld) if (!h.Off && Rand() < 0.35f) h.Rb.AddForce(RandomDir() * (0.6f * Math.Max(0.1f, 1f - t / 7f)), ForceMode.VelocityChange);
                        continue;
                    }
                    // .. then his heart stops
                    d.B.Kill();
                    HpSay($"body {d.Id} injected: {(d.Clenched ? "clenched by the game's own stun for 5 s, " : "")}his heart stopped");
                    doseGone.Add(kv.Key);
                    continue;
                }
                if (now >= d.Until && d.Back) { doseGone.Add(kv.Key); shLostSL++; d.B.Kill(); HpSay($"body {d.Id}'s heart stopped again {BackFor:0} s after he was brought back"); SgNote("His heart has stopped again", 3f); continue; }
                if (now >= d.Until) { HpSay($"body {d.Id}: what kept him alive has worn off ({d.Given:0} ml given): {Vitals(d.B)}"); SgNote("What kept him alive has worn off", 2.4f); doseGone.Add(kv.Key); continue; }
                var i = d.B.Injuries;
                if (i == null || i.HeartGone || HeadOf(d.Id).Off || HeadOf(d.Id).Done > 0) continue;
                float cap = i.BloodCapacity, has = i.Blood, to = cap * 0.70f;
                if (cap > 1f && has < to) { float add = Math.Min(to - has, cap * 0.007f * dt); i.Blood = has + add; d.Given += add; }
                float ease = MathF.Exp(-0.7f * dt);
                var hit = i.lungHit;
                bool breath = hit == null || hit.Length < 2 || !(hit[0] && hit[1]);
                if (breath)
                {
                    i.OxygenDebt *= ease; i.brainHypoxia *= ease; i.HypoxicBurden *= ease; i.HypoxicDeficit *= ease;
                    float o2 = i.brainO2;
                    if (o2 >= 0f && o2 < 1f) i.brainO2 = o2 + (1f - o2) * (1f - ease);
                    if (i.HypoxicComa) i.HypoxicComa = false;
                }
                i.shockDebt *= ease; i.shockDue = 0f;
                if (i.shockDown) { i.shockDown = false; i.shockDownFor = 0f; }
                if (i.Fainted) i.Fainted = false;
                i.faintLeft = 0f; i.faintDebt *= ease;
                var m = d.B.Motor;
                if (m != null && m.unconsciousTimer > 0f) m.unconsciousTimer = 0f;
                if (Settings.DebugLog.Value && now >= d.SaidAt) { d.SaidAt = now + 15f; HpSay($"body {d.Id} kept alive ({d.Until - now:0} s left, {d.Given:0} ml given): {Vitals(d.B)}"); }
            }
            catch (Exception e)
            {
                if (doseErrors++ < 2) Plugin.L.LogWarning($"Sanguine: an injection: {e.Message}");
                doseGone.Add(kv.Key);
            }
        }
        foreach (var k in doseGone) doses.Remove(k);
    }

    // ======================================================================== cut for the game as well
    // (its own stab, as deep as the blade went: it bleeds, and what lies there is hit; the hole it would show is made small under our cut)
    private readonly List<(IntPtr Body, Vector3 P, float Until, IntPtr Zone)> cutStabs = new();
    private bool cutting;                                    // (168: the game is being told right now: its mark for it is left out, StainIsOurs)
    private float cutStabAt = -9f;
    private void CutStab(HitZone z, Vector3 p, float deep, float now)
    {
        if (tbMan == null || z == null || now - cutStabAt < 0.10f) return;
        cutStabAt = now;
        if (cutStabs.Count > 60) cutStabs.RemoveRange(0, 20);
        cutStabs.Add((tbMan.Pointer, p, now + 0.8f, z.Pointer));
        NoteBodyWounded(tbMan.Pointer);
        mhStabsSL++;
        try
        {
        cutting = true;
        try { tbMan.Injuries.Stab(z, p, UnityEngine.Vector3.down, deep, deep, false, 1f, out _, 0.007f, 0.003f); }
        finally { cutting = false; }
        }
        catch (Exception e) { if (doseErrors++ < 2) Plugin.L.LogWarning($"Sanguine: a cut couldn't be told to the game: {e.Message}"); }
    }
    // (OpenShot asks as it looks at his new wounds: true = all of them were these)
    private bool SurgeonCuts(RagdollBody b, int id, float now)
    {
        if (cutStabs.Count == 0) return false;
        cutStabs.RemoveAll(c => now > c.Until + 1.5f || now < c.Until - 2f);
        bool any = false;
        foreach (var c in cutStabs) if (c.Body == b.Pointer && now <= c.Until) { any = true; break; }
        if (!any) return false;
        var keep = new List<(Vector3 P, Vector3 N, float Cc, bool Head, bool Exit, bool Trunk, Vector3 In, HitZone Zone, Vector3 RestP)>();
        var keepB = new List<(bool Cut, Vector3 A, Vector3 B, float Deep)>();
        otherBuf.Clear();
        for (int i = 0; i < burstBuf.Count; i++)
        {
            var w = burstBuf[i];
            bool ours = false;
            if (!DrillLately(b.Pointer) || !Drilled(b.Pointer, w.P))
                foreach (var c in cutStabs) if (c.Body == b.Pointer && (w.P - c.P).magnitude < 0.13f) { ours = true; break; }
            if (ours) otherBuf.Add(w);
            else { keep.Add(w); if (i < bladeBuf.Count) keepB.Add(bladeBuf[i]); }
        }
        if (otherBuf.Count == 0) return false;
        mhQuietSL += otherBuf.Count;
        burstBuf.Clear(); burstBuf.AddRange(otherBuf);
        try { QuietWounds(b, id); QuietHead(b, id); } catch { }
        burstBuf.Clear(); burstBuf.AddRange(keep);
        bladeBuf.Clear(); bladeBuf.AddRange(keepB);
        return burstBuf.Count == 0;
    }

    // ======================================================================== on the screen: his skin peeled back
    private IEnumerator<bool> OpPeel(Strapped s, int site)
    {
        var sh = ShapeNow(s);
        if (sh == null || !HasSub(2) || !HasSub(3)) yield break;
        var side = Unit(Cross(tbX, SgUp));
        Vector3 c = s.Rb.worldCenterOfMass, dir = tbX * -1f;
        bool chest = site < 2;
        // his chest, right and left of the middle, down towards his belly; then his thighs, down towards the knee
        var at = chest ? tbMid + tbX * 0.42f + side * (site == 0 ? 0.080f : -0.080f) : c + tbX * 0.10f;
        float half = chest ? 0.042f : 0.034f, far = chest ? 0.15f : 0.13f, now;
        var top = TopOf(sh, at);
        at = new Vector3(at.x, top.y, at.z);
        var a = at - side * half; var b = at + side * half;
        sgSub = 2;
        var r = Reach(a + SgUp * 0.03f, 2, Signed(tbX, Cross(side, SgUp)));
        while (r.MoveNext()) yield return true;
        sgSpeed = 0.10f;
        sgTo = new Vector3(a.x, a.y - 0.008f + SgLen[2], a.z);
        while (!There) yield return true;
        var slit = new Slit();
        sgSpeed = 0.055f;
        sgTo = new Vector3(b.x, b.y - 0.008f + SgLen[2], b.z);
        while (!There)
        {
            now = Time.time;
            try { SlitAlong(slit, s.Z, a, new Vector3(sgW.x, at.y, sgW.z), 0.010f, now, 4, "the surgeon's scalpel"); } catch { }
            if (now >= sgSprayAt) { sgSprayAt = now + 0.12f; sgBites = now; HeadBlood(new Vector3(sgW.x, at.y + 0.004f, sgW.z), SgUp, 0.6f, 1, now); NoteBleeding(new Vector3(sgW.x, at.y, sgW.z)); }
            yield return true;
        }
        slit.At = -9f;
        try { SlitAlong(slit, s.Z, a, b, 0.010f, Time.time, 4, "the surgeon's scalpel"); } catch { }
        sgSpeed = 0.5f;
        sgTo = new Vector3(sgW.x, at.y + 0.16f + SgLen[2], sgW.z);
        while (!There) yield return true;
        // takes hold of the edge ..
        sgSub = 3; sgJawTo = 1f;
        sgTo = new Vector3(at.x, at.y + 0.08f + SgLen[2], at.z);
        while (!There) yield return true;
        sgSpeed = 0.20f;
        sgTo = new Vector3(at.x, at.y - 0.005f + SgLen[2], at.z);
        while (!There) yield return true;
        sgJawTo = 0f;
        float t0 = Time.time;
        while (Time.time - t0 < 0.35f) yield return true;
        // .. and pulls it back
        GoreSound(GoreMix.Kind.Pull, at, 0.5f, 1.1f);
        mhTop = at.y;
        mhPeel = PeelFrom(s.Z, at, half);
        const float Long = 3.0f;
        t0 = Time.time;
        float nextPull = 0f, nextWet = t0 + 0.5f;
        while (Time.time - t0 < Long)
        {
            now = Time.time;
            float k = Math.Clamp((now - t0) / (Long - 0.3f), 0f, 1f); k = k * k * (3f - 2f * k);
            // (the hand goes twice as far as his skin comes loose)
            float d = 2f * far * k;
            var p = at + dir * d;
            if (mhPeel != null) try { PeelPull(mhPeel, ref p, now); } catch (Exception e) { HpSay($"his skin couldn't be pulled back: {e.Message}"); break; }
            sgSpeed = 0.5f;
            sgTo = new Vector3(p.x, at.y + 0.014f + 0.34f * Math.Min(d * 0.5f, 0.2f) + SgLen[2], p.z);
            if (now >= nextWet) { nextWet = now + 0.6f + 0.4f * Rand(); GoreSound(GoreMix.Kind.Pull, p, 0.4f, 0.95f + 0.2f * Rand()); HeadBlood(at, SgUp, 0.7f, 3, now); NoteBleeding(at); sgBites = now; }
            yield return true;
        }
        HpSay($"body {tbId}'s skin peeled back on his {s.Name}: {(mhPeel?.O != null ? $"{mhPeel.Free * 100f:0} cm of it" : "no flap (his skin not found there, or peeling is off)")}");
        sgPeels++;
        try { PeelLetGo(now = Time.time); } catch { mhPeel = null; }
        sgJawTo = 1f;
        t0 = Time.time;
        while (Time.time - t0 < 0.3f) yield return true;
        sgSpeed = 0.6f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }

    private string SurgeonHandStatus()
    {
        string s = $"worked by hand: {(drOn == Drives.Surgeon ? HandWords[(int)mhTool].ToLower() : "no")} (sawn through {mhThroughsSL}, skin peeled back {mhPeelsSL}, cuts pulled at {mhPullsSL}); cuts told to the game {mhStabsSL} (its wounds for them made small {mhQuietSL}); injections in all: kept alive {dosesAlive}, put to death {dosesLethal} (working now in {doses.Count}); {PeelStatus()}";
        mhThroughsSL = mhPeelsSL = mhPullsSL = mhStabsSL = mhQuietSL = 0;
        return s;
    }
}
