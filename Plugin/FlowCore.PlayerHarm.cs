using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (174) The maps' machines hurt the player as well (owner: "the hazards on the maps dont work on the player, if they have player injuries enabled, it should hurt
/// them too"; [Interaction] HazardsHurtYou, on). Only while the game's own player injuries are on (PlayerInjuries926.On, its setting "Player injuries": 176, before that
/// an old flag of the game's was asked, LabPlayer.PlayerHarm923, which stays off whatever the setting says: nothing ever hurt the player) and not as a client in a network game.
/// The player's body is a RagdollBody as CARL's, led by the CharacterController while it stands: it is hurt with the game's own calls (Stab, Heat, Ignite, MachineCrush,
/// Kill), whose bleeding, falling and dying follow by themselves. None of our own gore is made on it, and no machine takes it to pieces.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<string, float> plDue = new();
    private readonly Dictionary<string, int> plTimes = new();
    private IntPtr plOf;
    private Vector3 plWas, plV;
    private bool plBroken, plHeatBroken, plWasFalling;
    private int plHitsSL, plHitsAll, plErrors;
    private float plLiftV;
    private string plLast = "", plWhy = "";
    internal static bool CrushingMe;                          // (GameHooks: that crushing is the player's; no gore of ours for it)

    /// <summary>the player's body, if it can be hurt now; else null (plWhy: why)</summary>
    private RagdollBody HurtablePlayer()
    {
        if (!Settings.HazardsHurtYou.Value) { plWhy = "switched off"; return null; }
        if (player == null || player.WasCollected) { plWhy = "no player"; return null; }
        // (off: what would have happened is only told, once in a while: plDry)
        plDry = !InjuriesOn();
        if (NetSession.IsClient) { plWhy = "a guest in somebody's game"; return null; }
        var b = player.Body;
        if (b == null || b.WasCollected) b = player.mine;
        if (b == null || b.WasCollected || b.Injuries == null) { plWhy = "no body that can be hurt"; return null; }
        if (b.Dead) { plWhy = "dead"; return null; }
        plWhy = plDry ? "the game's player injuries are off" : "";
        return b;
    }
    private bool plDry;
    private int plDrySL;
    private float plDryAt = -999f;
    private static bool InjuriesOn()
    {
        try { if (PlayerInjuries926.On) return true; } catch { }
        try { return LabPlayer.PlayerHarm923; } catch { return false; }
    }
    // a machine has the player, but the game's setting keeps them from being hurt: said on the screen (once a minute and a half)
    private bool PlDry(string what)
    {
        if (!plDry) return false;
        plDrySL++;
        if (Time.time - plDryAt < 90f && Time.time >= plDryAt) return true;
        plDryAt = Time.time;
        SanguineMenu.Note("That would have hurt. Turn on Player injuries in the game's settings.", 5f);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the player would have been hurt ({what}), but the game's player injuries are off");
        return true;
    }

    private bool PlDue(string what, float every, float now)
    {
        if (plDue.TryGetValue(what, out float t) && now < t && t - now < 60f) return false;
        plDue[what] = now + every;
        return true;
    }
    // how often in a row (forgotten after a few seconds away from it)
    private int PlCount(string what, float now)
    {
        string k = what + "#";
        int n = plDue.TryGetValue(k, out float till) && now < till && plTimes.TryGetValue(what, out int had) ? had + 1 : 1;
        plTimes[what] = n;
        plDue[k] = now + 5f;
        return n;
    }

    private void PlNote(string what)
    {
        plHitsSL++; plHitsAll++;
        if (what == plLast) return;
        plLast = what;
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the player hurt: {what}");
    }
    private void PlTry(Action a, string what)
    {
        try { a(); }
        catch (Exception e) { if (plErrors++ < 3) Plugin.L.LogWarning($"Sanguine: hurting the player ({what}): {e.Message}"); }
    }

    private void PlStab(RagdollBody b, HitZone z, Vector3 at, Vector3 dir, float deep, float wide, string what)
    {
        if (PlDry(what)) return;
        PlTry(() => b.Injuries.Stab(z, at, Unit(dir), 0.05f, deep, false, 1f, out _, wide, wide * 0.4f), what);
        HeadBlood(at, Unit(dir * -1f + new Vector3(0f, 0.4f, 0f)), 0.5f, 14, Time.time);
        PlNote($"{what} ({z.name}, {deep * 100f:0} cm deep)");
    }
    private void PlCrush(RagdollBody b, HitZone z, float c, Vector3 at, Vector3 n, string what)
    {
        if (PlDry(what)) return;
        CrushingMe = true;
        inMachineAt = Time.fixedTime;
        try { PlTry(() => b.Injuries.MachineCrush(z, false, Math.Clamp(c, 0.05f, 1f), at, n, false, 3f, 40000f, 2f), what); }
        finally { CrushingMe = false; InMachine = false; }
        HeadBlood(at, Unit(n + new Vector3(0f, 0.5f, 0f)), 0.4f, 8 + (int)(16 * c), Time.time);
        PlNote($"{what} ({z.name}, crushed {c:0.00})");
    }
    private void PlHeat(RagdollBody b, HitZone z, float k, float dt, bool fire, string what)
    {
        if (PlDry(what) || plHeatBroken) return;
        try
        {
            if (!fcNoneMade)
            {
                fcNoneMade = true;
                if (Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) fcNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            b.Injuries.Heat(z, k, dt, false, fcNone, fcNone);
            if (fire && PlDue("alight" + z.name, 6f, Time.time)) b.Injuries.Ignite(z, 8f, fcNone);
            PlNote(what);
        }
        catch (Exception e) { plHeatBroken = true; Plugin.L.LogWarning($"Sanguine: the player can't be burnt (the game's Heat / Ignite): {e.Message}"); }
    }
    private void PlKill(RagdollBody b, string what)
    {
        if (PlDry(what)) return;
        PlTry(() => { if (!b.Dead) b.Kill(); }, what);
        PlNote("killed: " + what);
        SanguineMenu.Note(what, 4f);
    }
    private void PlPush(Vector3 v) { if (plDry) return; PlTry(() => player.knock = v, "pushed"); }
    private void PlMove(Vector3 step)
    {
        if (plDry) return;
        try { var cc = player.Controller; if (cc != null && cc.enabled) cc.Move(step); } catch { }
    }

    private void StepPlayerHarm(float dt, float now)
    {
        if (plBroken || dt <= 0f) return;
        if (!FactoryLive && !SlaughterLive && !SubwayLive && !SiteLive && !HospitalLive && !SnowLive) return;
        try
        {
            var b = HurtablePlayer();
            if (b == null) { plOf = IntPtr.Zero; return; }
            Vector3 feet = player.transform.position;
            if (plOf != b.Pointer) { plOf = b.Pointer; plWas = feet; plV = default; plDue.Clear(); plTimes.Clear(); plWasFalling = false; }
            var v = (feet - plWas) * (1f / dt);
            plV = v.magnitude > 40f ? default : plV + (v - plV) * Math.Min(1f, dt * 25f);
            plWas = feet;
            var ps = PlParts(b);
            if (ps == null || ps.Count == 0) return;
            if (FactoryLive) FactoryOnPlayer(b, feet, dt, now);
            if (SlaughterLive) SlaughterOnPlayer(b, feet, dt, now);
            if (SubwayLive) SubwayOnPlayer(b, feet, dt, now);
            if (SiteLive) SiteOnPlayer(b, feet, dt, now);
            if (HospitalLive) HospitalOnPlayer(b, feet, dt, now);
            if (SnowLive) SnowOnPlayer(b, feet, dt, now);                    // (178)
        }
        catch (Exception e)
        {
            if (++plErrors > 6) { plBroken = true; Plugin.L.LogWarning($"Sanguine: the maps' machines no longer hurt the player: {e}"); }
        }
    }

    // his parts, whether they collide with anything just now or not (a list of its own: PartsNow's is used again by whatever is called meanwhile)
    private readonly List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> plParts = new();
    private List<(HitZone Z, Rigidbody Rb, Collider Sh, bool Piece)> PlParts(RagdollBody b)
    {
        plParts.Clear();
        var ps = b.Parts;
        for (int i = 0; ps != null && i < ps.Count; i++)
        {
            var z = ps[i];
            if (z?.Body != null && z.Shape != null) plParts.Add((z, z.Body, z.Shape, false));
        }
        return plParts;
    }
    // (a collider that is switched off gives back the very place it is asked for, as if it touched everything: then a ball round the part's middle)
    private static Vector3 PlClosest(Rigidbody rb, Collider sh, Vector3 p)
    {
        if (sh.enabled && sh.gameObject.activeInHierarchy) return sh.ClosestPoint(p);
        Vector3 c = rb.worldCenterOfMass, d = p - c;
        float m = d.magnitude;
        return m < 0.07f ? p : c + d * (0.07f / m);
    }

    // the part of his nearest to a place, and how near (m)
    private (HitZone Z, Vector3 At, float D) PlNearest(RagdollBody b, Vector3 p)
    {
        HitZone best = null; Vector3 at = default; float d = 9f;
        foreach (var (z, rb, sh, piece) in PlParts(b))
        {
            if (piece || sh == null) continue;
            Vector3 cp = PlClosest(rb, sh, p);
            float m = (cp - p).magnitude;
            if (m < d) { d = m; best = z; at = cp; }
        }
        return (best, at, d);
    }

    // ---------------------------------------------------------------- the steel works
    private void FactoryOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        foreach (var m in new[] { fcCrusher, fcShredder })
        {
            if (m == null || m.A == null || m.Spin < 0.5f) continue;
            if (MathF.Abs(feet.x - m.Nip.x) > m.Half + 0.5f || MathF.Abs(feet.z - m.Nip.z) > 1.1f || feet.y > m.Nip.y + 1.2f || feet.y < m.Nip.y - 1.6f) continue;
            // drawn in towards the nip, bitten from the feet up
            PlMove(new Vector3(0f, -0.4f, Math.Clamp(m.Nip.z - feet.z, -1f, 1f) * 1.6f) * dt);
            var (z, at, d) = PlNearest(b, new Vector3(Math.Clamp(feet.x, m.Nip.x - m.Half, m.Nip.x + m.Half), m.Nip.y + 0.05f, m.Nip.z));
            if (z == null || d > 0.24f || !PlDue(m.Name, 0.42f, now)) continue;
            int n = PlCount(m.Name, now);
            PlCrush(b, z, 0.25f + 0.2f * n, at, Vector3.up, $"in {m.Why}");
            if (!m.Rollers) PlStab(b, z, at, new Vector3(0f, 0.6f, 0.4f), 0.05f + 0.02f * n, 0.012f, $"torn by {m.Why}");
            HazSound(HazardSound.GrindBite, at, 0.6f, 18f, 0.8f);
            if (n >= 5) PlKill(b, m.Rollers ? "The rollers had you" : "The shredder had you");
        }
        if (fanBl != null && fanSpin > 0.3f)
        {
            var c = feet + new Vector3(0f, 1.0f, 0f);
            var rel = c - fanHub;
            float dist = rel.magnitude, front = Dot(rel, fanAxis);
            if (dist < FanFar && front > -0.5f)
            {
                // sucked in: from afar it can be walked away from, close by hardly
                float k = fanSpin * MathF.Pow(Math.Clamp(1f - (dist - 0.6f) / (FanFar - 0.6f), 0f, 1f), 1.5f);
                var to = rel * -1f; to.y = Math.Max(0f, to.y);
                PlMove(Unit(to) * (4.2f * k * dt));
                var (z, at, _) = PlNearest(b, fanHub + (rel - fanAxis * front) * Math.Min(1f, FanR / Math.Max(0.1f, (rel - fanAxis * front).magnitude)));
                if (z != null)
                {
                    var r = at - fanHub;
                    float f = Dot(r, fanAxis);
                    if (f < 0.30f && (r - fanAxis * f).magnitude < FanR + 0.1f && PlDue("fan", 0.24f, now))
                    {
                        int n = PlCount("fan", now);
                        var way = Unit(Cross(fanAxis, r));
                        PlStab(b, z, at, way * 0.7f - fanAxis * 0.5f, 0.07f + 0.02f * n, 0.02f, "cut by the fan");
                        HazSound(HazardSound.FanChop, at, 0.85f, 28f);
                        fanBlood = Math.Min(1.2f, fanBlood + 0.07f);
                        PlPush(fanAxis * 3.5f + way * 2f);
                        if (n >= 5) PlKill(b, "The fan had you");
                    }
                }
            }
        }
        bool inPit = molOk && feet.x > molMin.x && feet.x < molMax.x && feet.z > molMin.z && feet.z < molMax.z && feet.y < molY + 0.12f && feet.y > molMin.y - 1f;
        if (!inPit) foreach (var vt in vats) if (new Vector3(feet.x - vt.C.x, 0f, feet.z - vt.C.z).magnitude < vt.R && feet.y < vt.Top + 0.1f && feet.y > vt.Bot - 0.2f) { inPit = true; break; }
        if (inPit)
        {
            foreach (var (z, rb, _, piece) in PlParts(b)) if (!piece && ((Vector3)rb.worldCenterOfMass).y < feet.y + 0.7f) PlHeat(b, z, 1.6f, dt, true, "in the molten metal");
            if (PlDue("melt", 0.5f, now) && PlCount("melt", now) >= 5) PlKill(b, "That was molten steel");
        }
    }

    // ---------------------------------------------------------------- the slaughterhouse
    private void SlaughterOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        if (sawT != null)
        {
            Vector3 mid = sawT.position, up = sawT.up;
            if ((feet + new Vector3(0f, 1f, 0f) - mid).magnitude < 1.6f)
                for (int s = -2; s <= 2; s++)
                {
                    var (z, at, d) = PlNearest(b, mid + up * (s * 0.17f));
                    if (z == null || d > 0.05f) continue;
                    if (!PlDue("bandsaw", 0.45f, now)) break;
                    int n = PlCount("bandsaw", now);
                    PlStab(b, z, at, sawT.forward, 0.05f + 0.025f * n, 0.012f, "on the band saw");
                    HazSound(HazardSound.SawCut, at, 0.6f, 18f);
                    if (n >= 3 && RegionOf(z) == BodyRegion.Head) PlKill(b, "The band saw went through your head");
                    break;
                }
        }
        if (tankOk && feet.x > tankMin.x && feet.x < tankMax.x && feet.z > tankMin.z && feet.z < tankMax.z && feet.y < tankMax.y)
            foreach (var (z, rb, _, piece) in PlParts(b))
                if (!piece && ((Vector3)rb.worldCenterOfMass).y < tankMax.y + 0.05f) PlHeat(b, z, ScaldHeat, dt, false, "in the scald tank");
        if (grOk && grThroat != null)
        {
            Vector3 th = grThroat.position;
            var (z, at, d) = PlNearest(b, th);
            if (z != null && d < 0.16f && feet.y > grMin.y - 1.5f && PlDue("grinder", 0.5f, now))
            {
                int n = PlCount("grinder", now);
                PlCrush(b, z, 0.3f + 0.2f * n, at, Vector3.up, "in the grinder");
                PlStab(b, z, at, new Vector3(0f, 1f, 0.2f), 0.05f, 0.015f, "in the grinder");
                HazSound(HazardSound.GrindBite, at, 0.6f, 18f, 0.8f);
                if (n >= 5) PlKill(b, "Minced");
            }
        }
        // a hook's point, run or fallen into
        if (plV.magnitude > 3.2f)
            foreach (var h in slHooks)
            {
                if (h.Tip == null || h.Carcass != null || h.Held != null) continue;
                Vector3 tip = h.Tip.position;
                if ((tip - feet).magnitude > 2.4f) continue;
                var (z, at, d) = PlNearest(b, tip);
                if (z == null || d > 0.05f || !PlDue("hook", 1.5f, now)) continue;
                PlStab(b, z, at, plV, 0.07f, 0.01f, "on a meat hook");
                break;
            }
    }

    // ---------------------------------------------------------------- the subway
    private void SubwayOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        if (rlOk && rlSt != null && rlSt.Running && feet.y < 0.1f && MathF.Abs(feet.x) > 5.8f)
        {
            float rx = feet.x < 0f ? -RlX : RlX;
            HitZone hit = null; Vector3 on = default; float best = 0.05f;
            foreach (var (z, rb, sh, piece) in PlParts(b))
            {
                if (piece) continue;
                Vector3 c = rb.worldCenterOfMass;
                var r = new Vector3(rx + Math.Clamp(c.x - rx, -0.15f, 0.15f), Math.Clamp(c.y, RlLow, RlHigh), c.z);
                float d = (PlClosest(rb, sh, r) - r).magnitude;
                if (d < best) { best = d; hit = z; on = r; }
            }
            if (hit != null)
            {
                Clench(b, 1f, 1.2f, dt);
                PlHeat(b, hit, 0.6f, dt, false, "on the third rail");
                OurMaps.SurgeUntil = now + 0.25f;
                if (PlDue("rail", 0.4f, now))
                {
                    HazSound(HazardSound.Zap, on, 0.8f, 45f);
                    for (int i = 0; i < 10; i++) FxBit(1, on, (RandomDir() + Vector3.up * 0.6f) * (1.5f + 3f * Rand()), 0.35f + 0.5f * Rand(), 0.004f + 0.004f * Rand(), TnBedY);
                    if (PlCount("rail", now) >= 7) PlKill(b, "The third rail stopped your heart");
                }
            }
        }
        // hands, feet or head of somebody lying where the steps go under the floor
        if (esOk && MathF.Abs(esNow) > 0.2f && player.DownState != LabPlayer.Down924.Upright)
        {
            Vector3 comb = esNow > 0f ? esTop : esFoot;
            var (z, at, d) = PlNearest(b, new Vector3(Math.Clamp(feet.x, EsX0, EsX1), comb.y, comb.z));
            if (z != null && d < 0.09f && PlDue("comb", 0.5f, now)) { PlCrush(b, z, 0.35f + 0.1f * PlCount("comb", now), at, Vector3.up, "in the escalator's teeth"); HazSound(HazardSound.GrindBite, at, 0.45f, 16f); }
        }
    }
    // (PlayerOnTrack, FlowCore.Subway.Train.cs) struck by the express. false: not hurt (put back on the platform as before)
    private bool TrainOnPlayer(Vector3 feet, float speed, float now)
    {
        var b = HurtablePlayer();
        if (b == null || PlDry("struck by the express")) return false;
        try
        {
            var way = new Vector3(0f, 0f, -1f);
            foreach (var (z, rb, _, piece) in PlParts(b))
            {
                if (piece) continue;
                Vector3 c = rb.worldCenterOfMass;
                var r = RegionOf(z);
                PlCrush(b, z, Math.Clamp(speed / 16f, 0.15f, 0.9f) * (Trunkish(r) || r == BodyRegion.Head ? 1f : 0.7f), c, way, "struck by the express");
            }
            if (speed > 4f) PlKill(b, "The express. Mind the gap.");
            foreach (var (_, rb, _, piece) in PlParts(b)) if (!piece) rb.linearVelocity = way * (speed * 0.75f) + new Vector3(1.5f + 2f * Rand(), 1.5f + 2.5f * Rand(), 0f);
            return true;
        }
        catch (Exception e) { if (plErrors++ < 3) Plugin.L.LogWarning($"Sanguine: the express and the player: {e.Message}"); return false; }
    }

    // ---------------------------------------------------------------- the building site
    private void SiteOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        // steel bars: fallen onto
        if (plV.y < -2.6f || plV.magnitude > 5f)
        {
            int on = 0;
            foreach (var g in barGroups)
            {
                if (feet.x < g.Lo.x - 0.6f || feet.x > g.Hi.x + 0.6f || feet.z < g.Lo.z - 0.6f || feet.z > g.Hi.z + 0.6f || feet.y > g.Hi.y + 1.2f || feet.y < g.Lo.y - 1.5f) continue;
                foreach (var bar in g.Bars)
                {
                    if (Dot(plV, bar.Way) > -2f) continue;
                    var (z, at, d) = PlNearest(b, bar.Tip);
                    if (z == null || d > 0.10f || !PlDue($"bar {bar.Tip.x:0.00} {bar.Tip.z:0.00}", 2f, now)) continue;
                    PlStab(b, z, at, bar.Way, Trunkish(RegionOf(z)) ? 0.20f : 0.12f, bar.R, "run through on a steel bar");
                    HazSound(HazardSound.Clank, at, 0.25f, 16f, 1.4f);
                    if (++on >= 4) break;
                }
                if (on >= 4) break;
            }
        }
        if (tsT != null && tsSpin > 0.5f && (feet + new Vector3(0f, 1f, 0f) - tsC).magnitude < 1.7f)
        {
            var (z, at, d) = PlNearest(b, tsC + tsUp * (TsR * 0.7f));
            if (z != null && d < 0.07f && PlDue("tablesaw", 0.4f, now))
            {
                PlStab(b, z, at, tsUp, 0.05f + 0.02f * PlCount("tablesaw", now), 0.01f, "on the table saw");
                HazSound(HazardSound.SawCut, at, 0.6f, 18f);
            }
        }
        if (mxT != null && mxSpin > 0.4f)
        {
            var (z, at, d) = PlNearest(b, mxM);
            if (z != null && d < 0.10f && PlDue("mixer", 0.6f, now)) PlCrush(b, z, 0.3f + 0.15f * PlCount("mixer", now), at, mxU, "in the concrete mixer");
        }
        // under the crane's load as it comes down
        if (crIs == LoadIs.Falls || now - crLandedAt < 0.15f)
        {
            float bottom = crAt.y + crDy - LoadLow;
            Vector3 l = crLoad != null && !crLoad.WasCollected ? crLoad.position : crAt;
            if (MathF.Abs(feet.x - l.x) < LoadHalfX + 0.35f && MathF.Abs(feet.z - l.z) < LoadHalfZ + 0.35f && bottom < feet.y + 1.75f && bottom > feet.y - 1.5f && MathF.Abs(crV) > 2f && PlDue("load", 3f, now))
            {
                foreach (var (z, rb, _, piece) in PlParts(b)) if (!piece && RegionOf(z) is BodyRegion.Head or BodyRegion.Chest or BodyRegion.Pelvis) PlCrush(b, z, 0.95f, rb.worldCenterOfMass, Vector3.up, "under the crane's load");
                PlKill(b, "Flattened by the crane's load");
            }
        }
    }

    // ---------------------------------------------------------------- the hospital
    private void HospitalOnPlayer(RagdollBody b, Vector3 feet, float dt, float now)
    {
        // in the lift as its cable snaps: legs first
        if (lfFalls) { plWasFalling = InCar(feet + new Vector3(0f, 0.3f, 0f), 0.1f); plLiftV = Math.Max(plLiftV, MathF.Abs(lfV)); }
        else if (plWasFalling)
        {
            plWasFalling = false;
            float sp = plLiftV; plLiftV = 0f;
            if (sp > 3f)
                foreach (var (z, rb, _, piece) in PlParts(b))
                    if (!piece && ((Vector3)rb.worldCenterOfMass).y < feet.y + (sp > 7f ? 1.1f : 0.6f)) PlCrush(b, z, Math.Clamp((sp - 2f) / 10f, 0.1f, 0.8f), rb.worldCenterOfMass, Vector3.up, "in the falling lift");
        }
        else plLiftV = 0f;
        if (rtIs == RetIs.Burning && feet.x > RtX0 - 0.1f && feet.x < RtX1 + 0.1f && feet.z > RtFront && feet.z < RtBack + 0.2f)
        {
            foreach (var (z, _, _, piece) in PlParts(b)) if (!piece) PlHeat(b, z, 1.4f, dt, true, "in the retort");
            if (PlDue("retort", 0.5f, now) && PlCount("retort", now) >= 8) PlKill(b, "Cremated");
        }
        if (irA != null && irSpin > 0.3f && feet.x > IrX0 - 0.5f && feet.x < IrX1 + 0.5f && MathF.Abs(feet.z - IrZ) < 1.3f)
        {
            var (z, at, d) = PlNearest(b, new Vector3(Math.Clamp(feet.x, IrX0, IrX1), IrY, IrZ));
            if (z != null && d < 0.12f)
            {
                PlHeat(b, z, 0.6f, dt, false, "on the ironer's rollers");
                if (PlDue("ironer", 0.6f, now)) PlCrush(b, z, 0.35f + 0.1f * PlCount("ironer", now), at, Vector3.up, "in the ironer");
            }
        }
        if (mgOk && mgK > 0.05f)
            foreach (var t in mgThings)
            {
                if (t.T == null || t.Rb == null || t.Rb.WasCollected) continue;
                float sp = t.V.magnitude;
                Vector3 p = t.Rb.worldCenterOfMass;
                if (sp < 3f || (p - feet).magnitude > 2.4f) continue;
                var (z, at, d) = PlNearest(b, p);
                if (z == null || d > t.R + 0.08f || !PlDue("steel " + t.Name, 1f, now)) continue;
                PlCrush(b, z, Math.Clamp(sp * MathF.Sqrt(t.Mass) / 60f, 0.1f, 0.8f), at, Unit(t.V), $"struck by {t.Name}");
                PlPush(Unit(t.V) * Math.Min(6f, sp * t.Mass / 40f));
            }
    }

    private string PlayerHarmStatus()
    {
        string s = plBroken ? "machines hurt the player: broken (see the warning)" : $"machines hurt the player: {(plWhy.Length > 0 ? "not now (" + plWhy + ")" : "yes")}, {plHitsSL} times{(plDrySL > 0 ? $", would have {plDrySL}x" : "")} (in all {plHitsAll}{(plLast.Length > 0 ? ", last: " + plLast : "")})";
        plHitsSL = plDrySL = 0;
        return s;
    }
}
