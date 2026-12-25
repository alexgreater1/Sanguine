using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (173) Two more tools for the surgeon (owner: "With the nitrogen, a hammer could be added to break it. An electric tool (or a defibrillator of sorts) could be used to
/// bring him back momentarily if his heart stops").
/// Hammer: a swing each 0.8 s while the button is held; a part frozen solid goes to pieces, one that isn't gets the blow (our dents; a skull adds them up), a knee kicks.
/// The screen's FREEZE + SMASH uses it as well.
/// Defibrillator: on his chest it charges for a second, then fires. Dead: his heart starts again, not always at the first try. The game has no way back for a CARL, but
/// dying only sets a flag and lets his joints go (read from its code: RagdollBody.Kill, HumanoidInjuries.AdvanceCardiac / AdvanceConsciousness): the flag is taken back,
/// and what killed him (oxygen debt of 1, no blood left) with it. He is held up as by the other injection for 26 s, then his heart stops again, unless he is given
/// that injection meanwhile. Without a heart, head or brain nothing comes back. Alive: he only feels it; three in a row stop his heart.
/// </summary>
internal sealed partial class FlowCore
{
    private const float ShockCharge = 0.95f, BackFor = 26f;
    private Transform sgHammer;
    private float hmT = -1f, hmUp, hmUpTo;
    private bool hmHit;
    private int hmBlowsSL, shShotsSL, shBackSL, shLostSL, shStoppedSL, shRow, shTry;
    private float shRowAt = -99f, shClenchTo, beepAt;
    private IntPtr shClench, tbWatched;
    private bool shWasDead;

    private string SetupShock()
    {
        sgHammer = HpAt("Surgeon hammer head");
        if (HpCol(sgHammer) is { } c) c.enabled = false;
        hmT = -1f; hmUp = hmUpTo = 0f; shRow = shTry = 0; tbWatched = IntPtr.Zero; shClench = IntPtr.Zero;
        return HasSub(8) && HasSub(9) ? "hammer and defibrillator found" : "no hammer / defibrillator (an older maps download?)";
    }
    // (PoseSmall) its handle turns about where it is held; up slowly, down fast
    private void PoseHammer(float dt)
    {
        hmUp += (hmUpTo - hmUp) * (1f - MathF.Exp((hmUpTo > hmUp ? -13f : -55f) * dt));
        try { if (sgHammer != null && !sgHammer.WasCollected) sgHammer.localRotation = Quaternion.Euler(38f * hmUp, 0f, 0f); } catch { sgHammer = null; }
    }

    // ================================================================ the hammer
    private void WorkHammer(ref float wantY, ref float rate, bool on, HitZone z, Rigidbody rb, float dt, float now)
    {
        if (hmT < 0f) { hmT = 0f; hmHit = false; }
        hmT += dt;
        rate = 1.3f;
        wantY = mhTop + (hmT > 0.30f && hmT < 0.46f ? 0f : 0.045f);
        hmUpTo = hmT < 0.30f ? 1f : 0f;
        if (!hmHit && hmT >= 0.30f && mhY < mhTop + 0.008f) { hmHit = true; hmT = 0.38f; hmUpTo = hmUp = 0f; HammerHit(on, z, rb, new Vector3(mhP.x, mhTop, mhP.z), now); }
        if (hmT > 0.85f) { hmT = 0f; hmHit = false; }
    }
    private void HammerDown() { hmT = -1f; hmHit = false; hmUpTo = 0f; }

    private void HammerHit(bool on, HitZone z, Rigidbody rb, Vector3 at, float now)
    {
        if (!on || z == null || rb == null || tbMan == null) { HazSound(HazardSound.Clank, at, 0.35f, 16f, 1.5f); return; }
        hmBlowsSL++;
        if (FrozenTouch(z, at, "hammer", now)) { SgNote(Rand() < 0.5f ? "Cleared up nicely" : "Mind the pieces", 1.8f); return; }
        bool dead = true;
        try { dead = tbMan.Dead; } catch { }
        var region = RegionOf(z);
        HazSound(HazardSound.Bonk, at, region == BodyRegion.Head ? 0.6f : 0.45f, 16f, region == BodyRegion.Head ? 1.15f : 0.85f + 0.1f * Rand());
        try { rb.AddForceAtPosition(new Vector3(0f, -1.6f, 0f), at, ForceMode.VelocityChange); } catch { }
        var c = ColdOf(rb);
        if (c != null && c.SolidAt < 0f && c.K > 0.05f) SgNote("Not frozen hard enough yet", 1.8f);
        else if (region == BodyRegion.Shin && !dead)
        {
            // (his knee: the lower leg jumps)
            try { rb.AddForce(new Vector3(0f, 2.6f, 0f), ForceMode.VelocityChange); } catch { }
            SgNote("His reflexes are fine", 1.8f);
        }
        else if (region == BodyRegion.Shin) SgNote("No reflexes", 1.6f);
        OtherBlow(tbMan, z, at, SgDown, region == BodyRegion.Head ? 95f : 125f, "the surgeon's hammer");
        if (Rand() < 0.5f) HeadBlood(at, SgUp, 0.35f, 3, now);
        SplatOn(sgMounts[2] ?? sgHead, sgW - new Vector3(0f, 0.12f, 0f), 0.008f + 0.010f * Rand());
    }

    // (OpFrost) one swing at what has just been frozen
    private IEnumerator<bool> HammerSwing(Cold c, float top)
    {
        sgSub = 8;
        SgNote("Hammer time", 1.6f);
        hmUpTo = 1f;
        float t0 = Time.time;
        while (Time.time - t0 < 0.7f) yield return true;
        sgSpeed = 1.8f;
        sgTo = new Vector3(sgW.x, top + SgLen[2], sgW.z);
        hmUpTo = 0f;
        while (!There) yield return true;
        var at = new Vector3(sgW.x, top, sgW.z);
        HazSound(HazardSound.Bonk, at, 0.5f, 16f, 1.1f);
        if (colds.Contains(c)) Shatter(c, at, SgDown, "the surgeon's hammer", Time.time);
        hmBlowsSL++;
        sgTo = new Vector3(sgW.x, top + 0.12f + SgLen[2], sgW.z);
        while (!There) yield return true;
        t0 = Time.time;
        while (Time.time - t0 < 0.8f) yield return true;
    }

    // ================================================================ the defibrillator
    private void WorkShock(ref float wantY, ref float rate, bool on, HitZone z, Rigidbody rb, float dt, float now)
    {
        if (!on || z == null || rb == null || !OnTable) { wantY = mhTop + 0.01f; return; }
        wantY = mhTop - 0.002f; rate = 0.3f;
        if (mhDone) return;
        var at = new Vector3(mhP.x, mhTop, mhP.z);
        if (mhWait == 0f) { HazSound(HazardSound.Charge, at, 0.30f, 12f, 1f); SgNote("Charging", 1f); }
        if ((mhWait += dt) < ShockCharge) return;
        mhDone = true;
        SgNote(ShockAt(z, rb, at, now), 3f);
    }

    // why nothing would bring him back (null: something might)
    private string NoWayBack(RagdollBody b)
    {
        try
        {
            var i = b.Injuries;
            var h = HeadOf(b.Id);
            if (i == null) return "Nothing happens";
            if (h.Off) return "He has no head to wake up in";
            if (i.HeartGone || InsidesOf(b.Id, out _).Has(OrganKind.Heart)) return "There is no heart in there to start";
            if (i.Brain == BrainInjury.Destroyed || InsidesOf(b.Id, out _).Has(OrganKind.Brain) || h.Done > 0) return "Nobody left in there to wake";
            return null;
        }
        catch (Exception e) { HpSay($"body {b.Id}: what is left of him couldn't be read: {e.Message}"); return "Nothing happens"; }
    }

    private string ShockAt(HitZone z, Rigidbody rb, Vector3 at, float now)
    {
        var b = tbMan;
        if (b == null) return "";
        shShotsSL++;
        bool dead = true, chest = RegionOf(z) == BodyRegion.Chest;
        try { dead = b.Dead; } catch { }
        HazSound(HazardSound.Thump, at, 0.75f, 26f, 1f);
        HazSound(HazardSound.Zap, at, 0.28f, 18f, 1.5f);
        for (int k = 0; k < 16; k++)
            FxBit(1, at + new Vector3(Gauss() * 0.04f, 0.004f, Gauss() * 0.02f), (RandomDir() + new Vector3(0f, 0.8f, 0f)) * (0.7f + 1.5f * Rand()), 0.25f + 0.4f * Rand(), 0.002f + 0.003f * Rand(), tbTop);
        for (int k = 0; k < 5; k++) FxBit(0, at + new Vector3(Gauss() * 0.05f, 0.01f, Gauss() * 0.02f), new Vector3(Gauss() * 0.06f, 0.20f + 0.15f * Rand(), Gauss() * 0.06f), 1.2f + 0.9f * Rand(), 0.018f + 0.015f * Rand());
        // every muscle at once: his back arches off the table (dead or not)
        foreach (var h in tbHeld)
        {
            if (h.Off || h.Rb == null || h.Rb.WasCollected) continue;
            float up = chest ? h.Name == "Chest" ? 2.3f : h.Name == "Pelvis" ? 1.3f : 0.5f + 0.7f * Rand() : h.Rb.Pointer == rb.Pointer ? 2.2f : 0.2f;
            try { h.Rb.AddForce(new Vector3(0f, up, 0f) + RandomDir() * (0.35f * up), ForceMode.VelocityChange); h.Rb.WakeUp(); } catch { }
        }
        // where the paddles lay: two red marks, a little darker each time
        var t = HumanoidTissue.Of(b);
        if (t != null) foreach (float s in new[] { -0.045f, 0.045f }) if (SkinNear(t, z, at + tbX * s, SgDown, out var rest)) Burned(b, z, rest, 0.45f, now, 0.42f, 0.017f);
        if (!chest) return dead ? "It twitches. His heart is in his chest" : "Not there. He noticed, though";
        if (!dead)
        {
            shClench = b.Pointer; shClenchTo = now + 0.8f;
            shRow = now - shRowAt < 9f ? shRow + 1 : 1; shRowAt = now;
            HpSay($"body {b.Id} shocked while alive ({shRow} in a row): {Vitals(b)}");
            if (shRow < 3 || DoseLeft(b, now) > 0f && !BackNow(b)) return shRow == 1 ? "He was alive. He felt all of that" : shRow == 2 ? "Once more and his heart gives up" : "What is in him keeps his heart going";
            StopHeart(b, "shocked three times while alive", now);
            shStoppedSL++;
            return "And now it has stopped";
        }
        shRow = 0;
        if (NoWayBack(b) is { } no) { HpSay($"body {b.Id} shocked, nothing: {no}"); return no; }
        shTry++;
        if (Rand() > (shTry == 1 ? 0.60f : shTry == 2 ? 0.85f : 2f)) { HpSay($"body {b.Id} shocked, nothing yet (try {shTry}): {Vitals(b)}"); return "Nothing. Again"; }
        return WakeUp(b, now) ? "He is back! Not for long" : "Nothing happens";
    }

    private bool BackNow(RagdollBody b) => b != null && doses.TryGetValue(b.Pointer, out var d) && d.Id == b.Id && d.Back;
    private bool wakeBroken;
    private bool WakeUp(RagdollBody b, float now)
    {
        if (wakeBroken) return false;
        string before = Vitals(b);
        try
        {
            var i = b.Injuries;
            // what he died of
            float cap = i.BloodCapacity;
            if (cap > 1f && i.Blood < cap * 0.52f) i.Blood = cap * 0.52f;
            i.OxygenDebt = 0f; i.brainO2 = 1f; i.brainHypoxia = 0f; i.HypoxicBurden = 0f; i.HypoxicDeficit = 0f; i.HypoxicComa = false;
            i.shockDebt = 0f; i.shockDue = 0f; i.shockDown = false; i.shockDownFor = 0f;
            i.Fainted = false; i.faintLeft = 0f; i.faintDebt = 0f; i.lieLeft = 0f; i.groggyLeft = 0f;
            // (what lack of air and his wounds left behind would keep him out cold)
            if (i._HypoxicInjury_k__BackingField > 0.15f) i._HypoxicInjury_k__BackingField = 0.15f;
            if (i._Trauma_k__BackingField > 0.45f) i._Trauma_k__BackingField = 0.45f;
            if (i.Brain != BrainInjury.None) { i.Brain = BrainInjury.None; i.BrainSeverity = 0f; }
            // his heart: beating, fast
            i.ElecArrest1028 = false; i.heartDose1028 = 0f;
            i.cardDeadSeen = false; i.cardIsch = 0.15f; i.cardRate = 1.2f; i.cardO2 = 1f; i.arrestAge = 0f; i.cardRhythm = HeartRhythm.Regular;
            i.pumpAfterDeath = 0f; i.pumpAge = 0f; i.stoppedClean = false; i.sevDeathRead = false;
            b.Dead = false;
            var m = b.Motor;
            if (m != null)
            {
                m.unconsciousTimer = 0f; m.collapsing = false; m.collapseDead = false; m.collapsePlanned = false;
                m.SetState(HumanoidState.Downed);
            }
        }
        catch (Exception e)
        {
            wakeBroken = true;
            Plugin.L.LogWarning($"Sanguine: the defibrillator can't bring him back: {e.Message}");
            return false;
        }
        shTry = 0;
        shBackSL++;
        shClench = b.Pointer; shClenchTo = now + 0.5f;
        var d = DoseOf(b);
        d.Until = now + BackFor; d.LethalAt = -1f; d.Back = true; d.SaidAt = now + 3f; d.Given = 0f;
        shWasDead = false;
        beepAt = now + 0.5f;
        HpSay($"body {b.Id} BROUGHT BACK by the defibrillator for {BackFor:0} s: before {before}; now {Vitals(b)}");
        return true;
    }
    private void StopHeart(RagdollBody b, string why, float now)
    {
        try { b.Kill(); } catch { }
        doses.Remove(b.Pointer);
        HpSay($"body {b.Id}'s heart stopped again: {why}");
    }

    // the monitor by the table: a beep a heartbeat for somebody brought back, one long tone as somebody on the table dies
    private void StepShock(float dt, float now)
    {
        if (shClench != IntPtr.Zero)
        {
            if (now >= shClenchTo || tbMan == null || tbMan.Pointer != shClench) shClench = IntPtr.Zero;
            else try { if (!tbMan.Dead) Clench(tbMan, 1f, 2f, dt); } catch { }
        }
        if (drOn != Drives.Surgeon && sgOp == null) hmUpTo = 0f;
        if (tbMan == null) { tbWatched = IntPtr.Zero; return; }
        bool dead;
        try { dead = tbMan.Dead; } catch { return; }
        if (tbMan.Pointer != tbWatched) { tbWatched = tbMan.Pointer; shWasDead = dead; shTry = shRow = 0; }
        if (dead && !shWasDead) { shTry = 0; HazSound(HazardSound.Flat, tbMid, 0.10f, 12f, 1f); }
        shWasDead = dead;
        if (dead || now < beepAt || !BackNow(tbMan)) return;
        float rate = 100f;
        try { rate = tbMan.Injuries.HeartRate; } catch { }
        beepAt = now + 60f / Math.Clamp(rate, 45f, 190f);
        HazSound(HazardSound.Beep, tbMid, 0.09f, 10f, 1f);
    }

    private IEnumerator<bool> OpShock(Strapped s)
    {
        if (!HasSub(9)) yield break;
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        var top = TopOf(sh, (Vector3)s.Rb.worldCenterOfMass);
        sgSub = 9;
        var r = Reach(top + new Vector3(0f, 0.10f, 0f), 2, 0f, 0.6f);
        while (r.MoveNext()) yield return true;
        for (int k = 0; k < 5; k++)
        {
            if (tbMan == null || s.Off || s.Rb == null || s.Rb.WasCollected) yield break;
            bool was = true;
            try { was = tbMan.Dead; } catch { }
            sh = ShapeNow(s);
            if (sh == null) yield break;
            top = TopOf(sh, new Vector3(sgW.x, top.y, sgW.z));
            sgSpeed = 0.7f;
            sgTo = new Vector3(sgW.x, top.y + SgLen[2], sgW.z);
            while (!There) yield return true;
            HazSound(HazardSound.Charge, top, 0.30f, 12f, 1f);
            SgNote(k == 0 ? "Charging. Hands off, please" : "Charging again", 1.2f);
            float t0 = Time.time;
            while (Time.time - t0 < ShockCharge) yield return true;
            string said = ShockAt(s.Z, s.Rb, top, Time.time);
            SgNote(said, 3f);
            sgTo = new Vector3(sgW.x, top.y + 0.12f + SgLen[2], sgW.z);
            while (!There) yield return true;
            t0 = Time.time;
            while (Time.time - t0 < 1.5f) yield return true;
            bool dead = true;
            try { dead = tbMan == null || tbMan.Dead; } catch { }
            if (!was || !dead || tbMan == null || NoWayBack(tbMan) != null) break;      // (one is enough for somebody alive)
        }
        sgSpeed = 0.7f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        while (!There) yield return true;
    }

    private string ShockStatus()
    {
        string s = $"hammer: blows {hmBlowsSL}; defibrillator: {(wakeBroken ? "can't bring anybody back (failed); " : "")}shocks {shShotsSL}, brought back {shBackSL}, lost again {shLostSL}, hearts stopped {shStoppedSL}";
        hmBlowsSL = shShotsSL = shBackSL = shLostSL = shStoppedSL = 0;
        return s;
    }
}
