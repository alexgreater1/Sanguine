using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (154) The subway's third rails (FlowCore.Subway.cs), one along each track on the wall's side, live till the lever on the platform cuts the current. What touches one
/// is held on it: his muscles clamp, all of him jerks, arcs stand between him and the rail, sparks, smoke off him; he burns there (the game's own heat,
/// so our burnt skin, and at last fire). (157: it takes its time: he is held rigid by the game's own stun (ActiveHumanoid.StunAsk1027, what its stun gun
/// asks for), shaking, with heavy spasms; his heart stops after 8-13 s, and he hangs on some seconds more before it lets him go.) The station's failing tubes gutter
/// while it draws. The dead only twitch.
/// </summary>
internal sealed partial class FlowCore
{
    private const float RlX = 7.08f, RlLow = -0.95f, RlHigh = -0.69f;          // the rail's side and the board over it: 0.2..0.46 over the bed
    private bool rlOk;
    private sealed class Shock { public RagdollBody B; public int Id; public float First, Last = -9f, Total, NextJerk, NextSpark, NextSmoke, BuzzAt, Die, LitAt, Throw, FreeTo, SpasmTo, SpasmAt; public bool Killed, Lit, Told, Clenched; public int Kicks; }
    private readonly Dictionary<int, Shock> shocks = new();
    private readonly List<(GameObject Go, float Off)> rlArcs = new();
    private GameObject rlLight;
    private Vector3 rlLightAt;
    private float rlLightTo, rlLightNext;
    private bool rlHeatBroken, rlNoneMade;
    private Il2CppSystem.Nullable<UnityEngine.Vector3> rlNone;
    private int rlTouchSL, rlShockSL, rlKillSL, rlThrownSL, rlLitSL;

    private string SetupRails(Transform w, Transform e)
    {
        rlOk = w != null && e != null;
        rlArcs.Clear();
        for (int i = 0; i < 4; i++) { var go = SubwayPart($"Arc {i}"); if (go != null) rlArcs.Add((go, 0f)); }
        rlLight = SubwayPart("Arc light");
        return rlOk ? $"third rails live ({rlArcs.Count} arcs{(rlLight != null ? " and their light" : "")})" : "third rails MISSING";
    }

    private void DropRails() { rlOk = false; shocks.Clear(); rlArcs.Clear(); rlLight = null; }

    private string RailButton(bool green, float now)
    {
        bool was = rlSt.Running;
        rlSt.Running = green;
        if (was != green) HazSound(HazardSound.Zap, new Vector3(-RlX, -0.8f, 5f), green ? 0.35f : 0.15f, 30f, green ? 1.1f : 0.7f);
        return green ? "Third rails: LIVE" : "Third rails: power off";
    }

    private void StepRails(float dt, float now)
    {
        // arcs stand a few hundredths of a second
        for (int i = 0; i < rlArcs.Count; i++) if (rlArcs[i].Off > 0f && now > rlArcs[i].Off) { rlArcs[i].Go.SetActive(false); rlArcs[i] = (rlArcs[i].Go, 0f); }
        if (rlLight != null)
        {
            bool lit = now < rlLightTo;
            if (lit && now >= rlLightNext) { rlLightNext = now + 0.02f + 0.05f * Rand(); rlLight.transform.position = rlLightAt; rlLight.SetActive(Rand() < 0.7f); }
            else if (!lit && rlLightNext > 0f) { rlLightNext = 0f; rlLight.SetActive(false); }
        }
        if (!rlOk || rlSt == null || !rlSt.Running) return;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null) continue;
            Vector3 cc = ch.worldCenterOfMass;
            if (MathF.Abs(cc.x) < 5.3f || cc.y > 1.1f) continue;
            float rx = cc.x < 0f ? -RlX : RlX;
            int id = b.Id;
            shocks.TryGetValue(id, out var s);
            if (s != null && (s.B == null || s.B.Pointer != b.Pointer)) { shocks.Remove(id); s = null; }
            if (s != null && now < s.FreeTo) continue;               // (just thrown off it)
            HitZone hit = null; Rigidbody hrb = null; Vector3 on = default; float best = 0.028f;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (piece) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (MathF.Abs(c.x - rx) > 0.5f || c.y > -0.2f) continue;
                // against the rail's side, or the board over it (the board is wet and rotten: it holds nothing back)
                var r = new Vector3(rx + Math.Clamp(c.x - rx, -0.15f, 0.15f), Math.Clamp(c.y, RlLow, RlHigh), c.z);
                float d = ((Vector3)sh.ClosestPoint(r) - r).magnitude;
                if (d < best) { best = d; hit = z; hrb = rb; on = r; }
            }
            if (hit == null) continue;
            if (s == null) shocks[id] = s = new Shock { B = b, Id = id, First = now, Die = 8f + 5f * Rand(), LitAt = 6f + 6f * Rand(), Throw = 1e9f };
            Shocked(b, s, hit, hrb, on, rx, dt, now);
        }
        if (shocks.Count > 60) shocks.Clear();
    }

    private void Shocked(RagdollBody b, Shock s, HitZone z, Rigidbody rb, Vector3 on, float rx, float dt, float now)
    {
        rlTouchSL++;
        bool fresh = now - s.Last > 0.35f;
        s.Last = now;
        s.Total += dt;
        bool dead = b.Dead;
        // the dead: the current still jerks them, less and less
        if (dead && s.Throw > 1e8f) s.Throw = s.Total + 3.5f + 4f * Rand();
        float k = dead ? Math.Clamp(0.12f * (s.Throw - s.Total), 0.1f, 0.6f) : 1f;
        // every muscle clenched: the game's stun gun's own, at its hardest
        if (!dead) s.Clenched |= Clench(b, 1f, 2f, dt);
        Vector3 c = rb.worldCenterOfMass, v = rb.linearVelocity;
        if (fresh)
        {
            rlShockSL++;
            HazSound(HazardSound.Zap, on, 0.9f, 45f, 0.95f + 0.1f * Rand());
            for (int i = 0; i < 14; i++) FxBit(1, on, (RandomDir() + Vector3.up * 0.6f) * (1.5f + 3f * Rand()), 0.35f + 0.5f * Rand(), 0.004f + 0.004f * Rand(), TnBedY);
            if (!s.Told && Settings.DebugLog.Value && sbLogs++ < 80) { s.Told = true; Plugin.L.LogInfo($"Sanguine: body {s.Id} ON THE THIRD RAIL by his {z.name}{(dead ? " (dead already)" : "")}: his heart stops after {s.Die:0.0} s of it{(s.Clenched ? ", clenched by the game's own stun" : dead ? "" : ", the game's stun NOT usable")}"); }
        }
        if (now >= s.BuzzAt) { s.BuzzAt = now + 0.62f; HazSound(HazardSound.ArcBuzz, on, 0.55f * (0.5f + 0.5f * k), 38f, 0.96f + 0.08f * Rand()); }
        OurMaps.SurgeUntil = now + 0.25f;
        // clamped to it
        Drive(rb, (on - c) * 60f - v * 9f, dt);
        rb.WakeUp();
        // held rigid he shakes, finely and fast; every second or two a heavy spasm goes through all of him. (The dead only have the jerks.)
        if (now >= s.SpasmAt) { s.SpasmAt = now + 0.9f + 1.5f * Rand(); s.SpasmTo = now + 0.18f + 0.25f * Rand(); }
        bool limp = dead || !s.Clenched;
        if (now >= s.NextJerk)
        {
            s.NextJerk = now + 0.045f + 0.035f * Rand();
            float hard = now < s.SpasmTo ? 0.8f : limp ? 1f : 0.22f;
            s.Kicks++;
            foreach (var (q, qb, _, piece) in PartsOwn(b))
            {
                if (piece) continue;
                bool trunk = Trunkish(RegionOf(q));
                float a = (trunk ? 0.30f : RegionOf(q) == BodyRegion.Head ? 0.45f : 0.75f) * k * hard * (0.5f + Rand());
                Vector3 av = qb.angularVelocity;
                qb.angularVelocity = av * (limp ? 0.55f : 0.9f) + RandomDir() * (trunk ? 2.2f : 7f) * k * hard * (limp ? 1f : 0.6f);
                qb.AddForce(RandomDir() * a + new Vector3(0f, trunk ? 0.12f * k : 0f, 0f), ForceMode.VelocityChange);
                qb.WakeUp();
            }
        }
        // arcs from the rail to him, their light, sparks
        if (now >= s.NextSpark)
        {
            s.NextSpark = now + 0.03f + 0.05f * Rand();
            for (int n = Rand() < 0.4f ? 2 : 1; n > 0; n--)
            {
                var from = new Vector3(rx + (Rand() - 0.5f) * 0.08f, RlLow + 0.10f, on.z + Gauss() * 0.10f);
                Arc(from, c + RandomDir() * 0.09f, now);
            }
            rlLightAt = on + new Vector3(rx < 0f ? 0.25f : -0.25f, 0.25f, 0f); rlLightTo = now + 0.10f; if (rlLightNext <= 0f) rlLightNext = now;
            if (Rand() < 0.5f) FxBit(1, on, (RandomDir() + new Vector3(rx < 0f ? 0.6f : -0.6f, 0.7f, 0f)) * (1f + 3f * Rand()), 0.3f + 0.5f * Rand(), 0.003f + 0.004f * Rand(), TnBedY);
            if (Rand() < 0.15f) { var fx = LabEffects.Live; if (fx != null) try { fx.FragmentSpark(on, Vector3.up, new UnityEngine.Vector3(rx < 0f ? 1f : -1f, 0.4f, 0f), 3f); } catch { } }
        }
        if (s.Total > 1.2f && now >= s.NextSmoke) { s.NextSmoke = now + (s.Total < 5f ? 0.25f : 0.10f) + 0.1f * Rand(); FxBit(0, c + RandomDir() * 0.06f, new Vector3(Gauss() * 0.1f, 0.35f + 0.3f * Rand(), Gauss() * 0.1f), 1.6f + 1.4f * Rand(), 0.05f + 0.05f * Rand()); }
        RailBurn(b, s, z, dt);
        if (!s.Killed && s.Total > s.Die) { s.Killed = true; if (!dead) { rlKillSL++; try { b.Kill(); } catch { } } }
        // thrown off it
        if (s.Total > s.Throw)
        {
            s.Throw = s.Total + 5f + 4f * Rand();
            s.FreeTo = now + 1.6f;
            rlThrownSL++;
            float inward = rx < 0f ? 1f : -1f;
            foreach (var (_, qb, _, piece) in PartsOwn(b))
                if (!piece) { qb.AddForce(new Vector3(inward * (2.6f + 1.2f * Rand()), 1.5f + 1.0f * Rand(), Gauss() * 0.4f), ForceMode.VelocityChange); qb.WakeUp(); }
            HazSound(HazardSound.Zap, on, 1f, 50f, 0.85f);
            for (int i = 0; i < 30; i++) FxBit(1, on, (RandomDir() + new Vector3(inward * 0.5f, 0.7f, 0f)) * (2f + 4f * Rand()), 0.4f + 0.7f * Rand(), 0.004f + 0.005f * Rand(), TnBedY);
        }
    }

    private bool rlStunBroken;
    // asked for each frame, and for the physics steps up to the next one (it lasts one and a half of them: at 30 frames a second he would go limp in between)
    private bool Clench(RagdollBody b, float level, float drive, float dt)
    {
        if (rlStunBroken) return false;
        try
        {
            var m = b.Motor;
            if (m == null) return false;
            m.StunAsk1027(level, drive);
            m.stunAskAt1026 = Time.fixedTime + Math.Min(dt * 1.5f, 0.08f);
            return true;
        }
        catch (Exception e) { rlStunBroken = true; Plugin.L.LogWarning($"Sanguine: the third rail can't clench him (the game's stun): {e.Message}"); return false; }
    }

    private void RailBurn(RagdollBody b, Shock s, HitZone z, float dt)
    {
        if (rlHeatBroken) return;
        try
        {
            var inj = b.Injuries;
            if (inj == null) return;
            if (!rlNoneMade)
            {
                rlNoneMade = true;
                if (Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) rlNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            inj.Heat(z, s.Total < 4f ? 0.7f : 1.2f, dt, false, rlNone, rlNone);
            if (!s.Lit && s.Total > s.LitAt) { s.Lit = true; rlLitSL++; inj.Ignite(z, 9f, rlNone); }
        }
        catch (Exception e) { rlHeatBroken = true; Plugin.L.LogWarning($"Sanguine: the third rail can't burn (the game's Heat / Ignite): {e.Message}"); }
    }

    private void Arc(Vector3 from, Vector3 to, float now)
    {
        if (rlArcs.Count == 0) return;
        int i = -1;
        for (int k = 0, o = rng.Next(rlArcs.Count); k < rlArcs.Count && i < 0; k++) if (rlArcs[(k + o) % rlArcs.Count].Off <= 0f) i = (k + o) % rlArcs.Count;
        if (i < 0) return;
        var go = rlArcs[i].Go;
        if (go == null || go.WasCollected) return;
        Vector3 d = to - from;
        float len = d.magnitude;
        if (!(len > 0.02f && len < 1.2f)) return;
        go.transform.position = from;
        go.transform.rotation = Quaternion.AngleAxis(360f * Rand(), d * (1f / len)) * Quaternion.FromToRotation(UnityEngine.Vector3.right, d);
        float w = Math.Clamp(len * 1.1f, 0.18f, 0.5f);
        go.transform.localScale = new UnityEngine.Vector3(len, w, w);
        go.SetActive(true);
        rlArcs[i] = (go, now + 0.03f + 0.04f * Rand());
    }

    private string RailStatus()
    {
        if (!rlOk) return "third rails MISSING";
        string s = $"third rails {(rlSt?.Running == true ? "live" : "off")} (touched {rlTouchSL} frames, shocks {rlShockSL}, killed {rlKillSL}, thrown off {rlThrownSL}, set alight {rlLitSL}{(rlHeatBroken ? ", the game's heat NOT usable" : "")})";
        rlTouchSL = rlShockSL = rlKillSL = rlThrownSL = rlLitSL = 0;
        return s;
    }
}