using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood brought up out of the mouth. Bodies whose lungs or airway are wounded cough it up
/// (frothy where it lands, see FrothAt); a wounded stomach or upper gut makes them vomit it.
/// Conscious bodies cough in fits and heave in gushes; unconscious ones and the freshly dead let
/// it well up and run out of the mouth. The blood leaves the game's own mouth point
/// (ActiveHumanoid.Mouth978) as the game's droplets, so it flies, lands and joins the fluid like
/// any other blood (wall hits too). No sound.
/// Wounds and states are read four times a second from the listed bodies; gushes run every frame.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class MouthState
    {
        public RagdollBody Body;
        public int Id;
        public float Cough, Gut;                  // lungs/airway, stomach/upper gut (0..1)
        public float WoundGut;                    // the gut wounds' share of Gut (Gut also takes SanguineApi.Vomit)
        public bool Alive, Awake;
        public float DeadAt = -1f;                // first seen dead (-1 = alive)
        public float NextCough, NextHeave, NextDribble;
        public int CoughsLeft;                    // coughs left in the current fit
        public float HeaveFrom, HeaveUntil, HeaveRate, HeaveAcc, HeaveDrop, NextSound;
        public float Side;                        // which corner of the mouth it runs out of when face up
        public float SeenAt;
        public int Logged;                        // 1: logged with lung wounds, 2: with gut wounds
    }

    private readonly Dictionary<int, MouthState> mouths = new();
    private readonly List<int> mouthGone = new();
    private bool mouthBroken;
    private float mouthPollAt, mouthTokens = 120f, mouthRefillAt;
    private int coughsSinceLog, heavesSinceLog, dribblesSinceLog, mouthLogged, mouthFailures, mouthStateLogs;
    private float mouthMlSinceLog;
    private static int gStomach = -2, gBowelUpper = -2;

    // recent coughs (xyz, time) and how frothy: blood landing near one comes out foamy
    private readonly Vector4[] coughs = new Vector4[16];
    private readonly float[] coughFroth = new float[16];
    private int coughNext;

    private void UpdateMouthBlood(float dt, float now)
    {
        float k = Math.Max(0f, Settings.Blood(Settings.MouthBlood));
        if (mouthBroken || k <= 0f) { if (mouths.Count > 0) mouths.Clear(); return; }
        if (dt <= 1e-5f) return;                                  // paused
        try
        {
            if (now >= mouthPollAt) { mouthPollAt = now + 0.25f; PollMouths(now); }
            foreach (var ms in mouths.Values)
            {
                try { StepMouth(ms, dt, now, k); }
                catch (Exception e)
                {
                    ms.SeenAt = -99f;                             // dropped at the next poll
                    if (++mouthFailures == 1 && Settings.DebugLog.Value)
                        Plugin.L.LogInfo($"Sanguine: blood from a mouth skipped: {e.Message}");
                    if (mouthFailures > 300) throw;               // keeps failing: turn it off
                }
            }
        }
        catch (Exception e)
        {
            mouthBroken = true;
            mouths.Clear();
            Plugin.L.LogWarning($"Sanguine: coughing / vomiting blood is off in this game build: {e.Message}");
        }
    }

    private void PollMouths(float now)
    {
        int playerLayer = BloodDroplets.PlayerLayer;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            var inj = b.Injuries;
            if (inj == null) continue;
            float cough = LungDamage(b);
            float gut = GutDamage(inj, out float stomachSev, out float bowelSev);
            int id = b.Id;
            float forced = SanguineApi.Forced(id);                       // another mod asked him to vomit (CARL Liquids' poison)
            mouths.TryGetValue(id, out var ms);
            if (ms == null)
            {
                if (cough <= 0f && gut <= 0f && forced <= 0f) continue;
                var go = b.gameObject;
                if (go == null || (playerLayer > 0 && go.layer == playerLayer)) continue;
                ms = new MouthState
                {
                    Id = id,
                    NextCough = now + 0.4f + 1.2f * Rand(),               // the first cough comes quickly
                    NextHeave = now + 1.2f + 2.3f * Rand(),
                    NextDribble = now + 1f + 2f * Rand(),
                    Side = Rand() < 0.5f ? -1f : 1f
                };
                mouths[id] = ms;
            }
            ms.Body = b;
            ms.Cough = Math.Max(ms.Cough, cough);                         // wounds don't heal
            ms.WoundGut = Math.Max(ms.WoundGut, gut);                    // wounds don't heal; an asked-for vomit ends
            ms.Gut = Math.Max(ms.WoundGut, forced);
            ms.SeenAt = now;
            bool alive = !b.Dead && inj.Rhythm != HeartRhythm.Asystole;
            if (!alive && ms.DeadAt < 0f) ms.DeadAt = now;
            else if (alive) ms.DeadAt = -1f;
            var motor = b.Motor;
            bool awake = alive && motor != null && motor.Conscious;
            if (Settings.DebugLog.Value && ms.Logged != 0 && (alive != ms.Alive || awake != ms.Awake) && mouthStateLogs < 16)
            {
                mouthStateLogs++;
                Plugin.L.LogInfo($"Sanguine: body {id} now {(alive ? awake ? "conscious" : "unconscious" : "dead")} (heart {inj.Rhythm}, dead flag {b.Dead})");
            }
            ms.Alive = alive;
            ms.Awake = awake;
            int seen = (ms.Cough > 0f ? 1 : 0) | (ms.Gut > 0f ? 2 : 0);
            if (Settings.DebugLog.Value && mouthLogged < 8 && (seen & ~ms.Logged) != 0)
            {
                ms.Logged |= seen;
                mouthLogged++;
                Plugin.L.LogInfo($"Sanguine: body {id} brings blood up: lungs/airway {ms.Cough:0.##}, stomach {stomachSev:0.###}, " +
                                 $"upper gut {bowelSev:0.###} (vomit strength {ms.Gut:0.##}), gut perforations {inj.GutPerforations}, " +
                                 $"alive {alive} (heart {inj.Rhythm}), conscious {ms.Awake}");
            }
        }
        mouthGone.Clear();
        foreach (var kv in mouths) if (now - kv.Value.SeenAt > 2f) mouthGone.Add(kv.Key);
        foreach (int id in mouthGone) mouths.Remove(id);
    }

    // how badly the stomach (or, half as much, the upper gut) is cut, as a vomiting strength 0..1
    private static float GutDamage(HumanoidInjuries inj, out float stomach, out float bowel)
    {
        stomach = bowel = 0f;
        if (gStomach == -2)
        {
            try { gStomach = HumanoidInjuries.GStomach; gBowelUpper = HumanoidInjuries.GBowelUpper; }
            catch { gStomach = gBowelUpper = -1; }
        }
        var sev = inj.gutSev;
        if (sev == null) return 0f;
        if (gStomach >= 0 && gStomach < sev.Length) stomach = sev[gStomach];
        if (gBowelUpper >= 0 && gBowelUpper < sev.Length) bowel = sev[gBowelUpper];
        float s = Math.Max(stomach, 0.5f * bowel);
        if (float.IsNaN(s) || s <= 0.01f) return 0f;
        return Math.Clamp(0.45f + 0.55f * s, 0f, 1f);                     // any real cut makes them vomit
    }

    private void StepMouth(MouthState ms, float dt, float now, float k)
    {
        var b = ms.Body;
        if (b == null || b.WasCollected) return;
        bool gushing = now < ms.HeaveUntil;
        // (the game marks badly hurt bodies unconscious within seconds, so alive is enough;
        // unconscious ones bring it up weaker and less often)
        bool cough = ms.Alive && ms.Cough > 0f && now >= ms.NextCough && !gushing;
        // VomitBlood off (a player asked for coughing only): no heaves, and a body with only a gut
        // wound doesn't dribble from the mouth either
        bool vomitOn = Settings.VomitBlood.Value;
        bool heave = vomitOn && ms.Alive && ms.Gut > 0f && now >= ms.NextHeave && !gushing;
        float force = ms.Awake ? 1f : 0.65f, pause = ms.Awake ? 1f : 1.5f;
        bool dribble = now >= ms.NextDribble && !gushing && (vomitOn || ms.Cough > 0f);
        if (!gushing && !cough && !heave && !dribble) return;
        if (!MouthFrame(b, out var mouth, out var fwd, out var up, out var right)) return;
        mouth += fwd * Math.Max(0f, LipsOut(b, mouth, fwd, now) - 0.02f);      // (the drops below start 1-6 cm in front)
        bool faceUp = fwd.y > 0.55f;

        if (heave)
        {
            // a gush: up to a second or so of blood pouring out, strongest in the middle
            float dur = 0.6f + 0.7f * Rand();
            float ml = (20f + 30f * Rand()) * (0.5f + ms.Gut) * k * force;
            ms.HeaveFrom = now;
            ms.HeaveUntil = now + dur;
            ms.HeaveRate = ml / dur;
            ms.HeaveAcc = 0f;
            ms.HeaveDrop = 1.2f + 1.2f * Rand();
            ms.NextHeave = ms.HeaveUntil + (6f + 9f * Rand()) * pause / (0.6f + 0.6f * ms.Gut);
            ms.NextSound = now;
            ms.NextCough = Math.Max(ms.NextCough, ms.HeaveUntil + 0.8f);
            ms.NextDribble = ms.HeaveUntil + 0.15f;                         // what's left runs out after
            heavesSinceLog++;
            NoteBleeding(mouth);                                           // the face and hands get bloody
            gushing = true;
        }
        if (gushing)
        {
            float t = Math.Clamp((now - ms.HeaveFrom) / Math.Max(0.05f, ms.HeaveUntil - ms.HeaveFrom), 0f, 1f);
            float shape = 0.35f + 0.65f * MathF.Sin(MathF.PI * t);        // weaker at the start and end
            ms.HeaveAcc += ms.HeaveRate * dt * 1.25f * shape;
            if (now >= ms.NextSound)
            {
                // a wet splattering, again every third of a second or so while it pours
                ms.NextSound = now + 0.3f + 0.15f * Rand();
                SpurtSound(mouth, (0.5f + 0.5f * shape) * Math.Clamp(0.6f + 0.4f * k, 0.6f, 1.2f));
            }
            for (int n = 0; n < 8 && ms.HeaveAcc >= ms.HeaveDrop; n++)
            {
                float ml1 = ms.HeaveDrop;
                ms.HeaveAcc -= ml1;
                Vector3 dir, from = mouth + fwd * 0.03f;
                float speed;
                if (faceUp)
                {
                    // lying on its back: it spurts up out of the mouth and rains back down round
                    // the head; some spills over the side of the mouth
                    from = mouth + fwd * 0.06f;
                    if (Rand() < 0.75f)
                    {
                        dir = (Vector3.up + right * (ms.Side * 0.25f) + Cone(0.3f)).normalized;
                        speed = Math.Max(0.8f, (1.6f + 1.4f * Rand()) * shape * force);
                    }
                    else
                    {
                        dir = (fwd * 0.4f + right * (ms.Side * (0.5f + 0.5f * Rand())) + Cone(0.2f)).normalized;
                        speed = 0.6f + 0.6f * Rand();
                    }
                }
                else
                {
                    dir = (fwd + Vector3.down * 0.35f + Cone(0.18f)).normalized;
                    speed = Math.Max(0.4f, (1.4f + 1.6f * Rand()) * shape * force);
                }
                MouthDrop(b, from, dir * speed, 0.007f + 0.005f * Rand(), BloodDroplets.Kind.Spurt, ml1);
            }
            return;
        }

        if (cough)
        {
            if (ms.CoughsLeft <= 0) ms.CoughsLeft = 1 + (int)(Rand() * 2.99f) + (ms.Cough >= 0.99f ? 1 : 0);
            ms.CoughsLeft--;
            ms.NextCough = ms.CoughsLeft > 0 ? now + 0.3f + 0.25f * Rand()
                                             : now + (4f + 7f * Rand()) * pause / (0.6f + 0.6f * ms.Cough);
            Cough(ms, mouth, fwd, right, faceUp, k * force);
            return;
        }

        if (dribble)
        {
            ms.NextDribble = now + 2.5f + 4f * Rand();
            float fade = 1f;
            if (ms.DeadAt >= 0f) fade = 1f - (now - ms.DeadAt) / 45f;      // the freshly dead, for under a minute
            else if (ms.Awake) fade = 0.35f;                                // awake: what's left after coughing / heaving
            if (fade <= 0f) return;
            float ml = ((0.4f + 0.8f * Rand()) * ms.Cough + (1.5f + 3f * Rand()) * ms.Gut) * k * fade;
            if (faceUp) ml *= 0.5f;                                         // most stays in the mouth
            if (ml < 0.05f) return;
            Dribble(b, mouth, fwd, right, faceUp, ms.Side, ml);
        }
    }

    // a cough: a spray of fine droplets out of the mouth, and a few heavier drops that fall close by
    private void Cough(MouthState ms, Vector3 mouth, Vector3 fwd, Vector3 right, bool faceUp, float k)
    {
        var b = ms.Body;
        float ml = (1f + 1.5f * Rand()) * (0.5f + 0.5f * ms.Cough) * k;
        Vector3 from = mouth + fwd * 0.03f;
        Vector3 aim = faceUp ? fwd : (fwd + Vector3.down * 0.15f).normalized;
        int n = 8 + (int)(Rand() * 8f);
        float spray = ml * 0.45f;
        for (int i = 0; i < n; i++)
        {
            var v = (aim + Cone(0.35f)).normalized * (2.5f + 3f * Rand());
            MouthDrop(b, from, v, 0.0016f + 0.0018f * Rand(), BloodDroplets.Kind.Spray, spray / n);
        }
        Dribble(b, mouth, fwd, right, faceUp, ms.Side, ml - spray, true);
        coughsSinceLog++;

        // blood landing near here soon is frothy (lungs)
        coughs[coughNext] = new Vector4(from.x, from.y, from.z, Time.time);
        coughFroth[coughNext] = Math.Max(0.6f, ms.Cough);
        coughNext = (coughNext + 1) % coughs.Length;
        NoteBleeding(mouth);
    }

    // blood running out of the mouth: a few heavy drops, or over the side of the mouth when face up
    private void Dribble(RagdollBody b, Vector3 mouth, Vector3 fwd, Vector3 right, bool faceUp, float side, float ml, bool cough = false)
    {
        int m = ml > 1.5f ? 3 : ml > 0.5f ? 2 : 1;
        for (int i = 0; i < m; i++)
        {
            Vector3 from, v;
            if (faceUp)
            {
                from = mouth + right * (side * 0.035f) + fwd * 0.01f;
                v = right * (side * (0.12f + 0.15f * Rand())) + Vector3.down * 0.1f;
            }
            else
            {
                from = mouth + fwd * 0.03f;
                v = (fwd * (cough ? 0.6f : 0.25f) + Vector3.down * 0.3f + Cone(0.15f)) * (0.4f + 0.8f * Rand());
            }
            MouthDrop(b, from, v, 0.004f + 0.002f * Rand(), BloodDroplets.Kind.Drip, ml / m);
        }
        if (!cough) { dribblesSinceLog++; NoteBleeding(mouth); }
    }

    // one drop out of the mouth; when it cannot fly, the blood goes straight to the floor below
    private void MouthDrop(RagdollBody b, Vector3 at, Vector3 v, float d, BloodDroplets.Kind kind, float ml)
    {
        if (ml <= 0f) return;
        mouthMlSinceLog += ml;
        float now = Time.time;
        if (now > mouthRefillAt) { mouthTokens = Math.Min(120f, mouthTokens + (now - mouthRefillAt) * 120f); mouthRefillAt = now; }
        if (mouthTokens >= 1f && Droplets.Available)
        {
            mouthTokens -= 1f;
            if (Droplets.Launch(at, v, d, kind, ml, b.Id)) { TrackDrop(at, v, ml); return; }
        }
        DropToFloor(at + v * 0.05f, ml);
    }

    private static bool MouthFrame(RagdollBody b, out Vector3 mouth, out Vector3 fwd, out Vector3 up, out Vector3 right)
    {
        mouth = fwd = up = right = default;
        var head = b.Head;
        if (head == null) return false;
        var t = head.transform;
        fwd = t.forward; up = t.up; right = t.right;
        var motor = b.Motor;
        mouth = motor != null ? motor.Mouth978 : t.position + fwd * 0.07f - up * 0.03f;
        return !float.IsNaN(mouth.x) && !float.IsInfinity(mouth.x);
    }

    // how frothy blood landing at p is from a recent cough near it
    private float CoughFrothAt(Vector3 p)
    {
        float best = 0f, now = Time.time;
        for (int i = 0; i < coughs.Length; i++)
        {
            var c = coughs[i];
            if (c.w <= 0f || now - c.w > 4f || p.y > c.y + 0.25f) continue;
            float dx = p.x - c.x, dz = p.z - c.z;
            float d = MathF.Sqrt(dx * dx + dz * dz);
            best = Math.Max(best, Math.Clamp(1.15f - d / 1.4f, 0f, 1f) * coughFroth[i]);
        }
        return best;
    }

    // The game's own blood spurt sounds (LabEffects.spurt988, sets of takes; drop988 if those are
    // missing), played at p through its PlayDetail989 like its other gore details. No voice.
    private bool soundBroken;
    private int soundsSinceLog;
    private void SpurtSound(Vector3 p, float vol, float pitch = 0f)
    {
        if (soundBroken) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            AudioClip clip = null;
            var sets = fx.spurt988;
            if (sets != null && sets.Length > 0)
            {
                var set = sets[(int)(Rand() * sets.Length) % sets.Length];
                if (set != null && set.Length > 0) clip = set[(int)(Rand() * set.Length) % set.Length];
            }
            if (clip == null)
            {
                var drops = fx.drop988;
                if (drops != null && drops.Length > 0) clip = drops[(int)(Rand() * drops.Length) % drops.Length];
            }
            if (clip == null) return;
            PlayHeard(fx, clip, p, Math.Clamp(vol, 0.05f, 1.2f), pitch > 0f ? pitch : 0.85f + 0.3f * Rand(), 15f);
            soundsSinceLog++;
        }
        catch (Exception e)
        {
            soundBroken = true;
            Plugin.L.LogWarning($"Sanguine: no sound for vomited blood in this game build: {e.Message}");
        }
    }

    private float Rand() => (float)rng.NextDouble();
    private Vector3 Cone(float r) => new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * (2f * r);

    private string MouthStatus()
    {
        int coughing = 0, vomiting = 0;
        foreach (var ms in mouths.Values) { if (ms.Cough > 0f) coughing++; if (ms.Gut > 0f) vomiting++; }
        return $"mouths: {coughing} coughing, {vomiting} vomiting, coughs {coughsSinceLog}, heaves {heavesSinceLog}, dribbles {dribblesSinceLog}, {mouthMlSinceLog:0.#} ml, sounds {soundsSinceLog}";
    }

    private void ResetMouthCounters()
    {
        coughsSinceLog = heavesSinceLog = dribblesSinceLog = soundsSinceLog = 0;
        mouthMlSinceLog = 0f;
    }
}
