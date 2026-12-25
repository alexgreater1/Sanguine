using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (176) His throat slit (owner: "maybe even add a feature or two to the melee wounds"). A blade's gash across the front or side of his neck while he lives: jets out
/// of it with every heartbeat, strong at first, weaker and slower as he runs dry; his windpipe is open, so he gurgles and breathes a red mist out of the cut, chokes
/// and coughs blood. It stops when his heart does, when his head is off, or when the cut is closed (burnt or stapled shut).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class ThroatCut { public OpenWound O; public RagdollBody B; public IntPtr Body; public int Id; public float Born, BeatAt, JetTo, BreathAt, Deep; public int Beats, SourceA, SourceB; public float AccA; }
    private readonly List<ThroatCut> slits = new();
    private float slitLookAt;
    private int slitsSL, slitBeatsSL, slitDropsSL, slitLogs;

    private void UpdateSlits(float dt, float now)
    {
        if (now >= slitLookAt || now < slitLookAt - 1f)
        {
            slitLookAt = now + 0.12f;
            foreach (var o in opens)
            {
                if (!o.Gash || o.Rim == null || o.Into != null || o.SlitSeen == o.Cuts.Count || o.Zone == null || o.Zone.WasCollected || o.B == null || o.B.WasCollected) continue;
                o.SlitSeen = o.Cuts.Count;
                if (o.Zone.Region != BodyRegion.Head && o.Zone.Region != BodyRegion.Chest) continue;
                foreach (var s in slits) if (s.O == o) goto next;
                if (IsThroat(o)) StartSlit(o, now);
                next: ;
            }
        }
        for (int i = slits.Count - 1; i >= 0; i--)
            if (!StepSlit(slits[i], dt, now)) slits.RemoveAt(i);
    }

    // across the front or a side of his neck: 6-17 cm under the middle of his head, not from behind
    private bool IsThroat(OpenWound o)
    {
        var head = o.B.Head;
        if (head == null || head.Body == null || o.B.Dead) return false;
        if (headStates.TryGetValue(o.Id, out var h) && (h.Off || h.SpineOff)) return false;
        HeadFrame(o.B, head, out Vector3 hc, out _, out Vector3 up, out Vector3 fwd);
        foreach (var c in o.Cuts)
        {
            Vector3 a = HumanoidTissue.FromRest60(o.Zone, c.A), b = HumanoidTissue.FromRest60(o.Zone, c.B);
            for (int k = 0; k <= 4; k++)
            {
                var d = Vector3.Lerp(a, b, k * 0.25f) - hc;
                if (!IsFiniteV(d)) continue;
                float down = -Dot(d, up);
                if (down < 0.060f || down > 0.170f) continue;
                var out1 = d + up * down;
                if (out1.magnitude < 0.115f && Dot(Unit(out1), fwd) > 0.10f) return true;
            }
        }
        return false;
    }

    private void StartSlit(OpenWound o, float now)
    {
        blastSource = (blastSource + 2) & 0xFFFFF;
        float deep = 0f;
        foreach (var c in o.Cuts) deep = Math.Max(deep, c.Deep);
        slits.Add(new ThroatCut { O = o, B = o.B, Body = o.Body, Id = o.Id, Born = now, BeatAt = now + 0.02f, BreathAt = now + 0.9f, Deep = deep, SourceA = 0x3E000000 + blastSource, SourceB = 0x3E000000 + ((blastSource + 1) & 0xFFFFF) });
        slitsSL++;
        // (his windpipe: the game's own flag for it, which our coughing and choking go by as well)
        try { var inj = o.B.Injuries; if (inj != null && !inj.airwayHit) inj.airwayHit = true; } catch { }
        if (Settings.DebugLog.Value && slitLogs++ < 20) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s THROAT SLIT with {(o.Weapon.Length > 0 ? o.Weapon : "a blade")} ({deep * 100f:0.0} cm deep)");
    }

    private bool StepSlit(ThroatCut s, float dt, float now)
    {
        var o = s.O;
        float age = now - s.Born;
        if (o.Rim == null || !opens.Contains(o) || s.B == null || s.B.WasCollected || s.B.Pointer != s.Body || o.Zone == null || o.Zone.WasCollected || o.Rim.Seared || age > 45f || age < 0f) return false;
        if (headStates.TryGetValue(s.Id, out var h) && (h.Off || h.SpineOff)) return false;
        bool dead = false;
        try { dead = s.B.Dead; } catch { }
        if (dead) return false;
        // (stapled shut: hardly anything gets out)
        float open = o.Pins.Count >= 3 ? 0.12f : 1f, k = (0.25f + 0.75f * MathF.Exp(-age / 9f)) * open;
        if (now >= s.BeatAt)
        {
            s.Beats++; slitBeatsSL++;
            s.BeatAt = now + 0.56f + Math.Min(0.7f, age * 0.03f) + 0.05f * Rand();
            s.JetTo = now + 0.20f;
        }
        if (now < s.JetTo && o.Cuts.Count > 0)
        {
            // out of both ends of the cut in turn (his two great arteries), in jets that hold together
            float u = Math.Clamp((s.JetTo - now) / 0.20f, 0f, 1f), push = MathF.Sin(MathF.PI * Math.Clamp(u, 0.05f, 1f));
            s.AccA += dt * 130f * k;
            var c = o.Cuts[0];
            foreach (var q in o.Cuts) if ((q.B - q.A).sqrMagnitude > (c.B - c.A).sqrMagnitude) c = q;
            while (s.AccA >= 1f)
            {
                s.AccA -= 1f;
                if (!FlyBudget()) { s.AccA = 0f; break; }
                bool two = (slitDropsSL & 1) != 0;
                float at = two ? 0.24f : 0.76f;
                Vector3 rest = Vector3.Lerp(c.A, c.B, at + 0.03f * (Rand() - 0.5f));
                Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, rest.y);
                Vector3 p = HumanoidTissue.FromRest60(o.Zone, rest), inn = HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, rest.y, ax.y)), away = p - inn;
                if (!IsFiniteV(p) || !IsFiniteV(away) || away.magnitude < 0.005f) break;
                away = Unit(away);
                var sideways = Unit(Cross(away, Vector3.up) + away * 0.001f) * (0.22f * MathF.Sin(s.Beats * 2.4f + (two ? 2f : 0f)));
                var v = Unit(away + sideways + Vector3.up * 0.16f + RandomDir() * 0.045f) * ((0.8f + 1.9f * push) * (0.45f + 0.55f * k)) + (Vector3)o.Zone.Body.linearVelocity;
                float ml = 0.10f + 0.18f * push;
                if (Droplets.Launch(p + away * 0.004f, v, 0.0028f + 0.0026f * push, BloodDroplets.Kind.Spurt, ml, two ? s.SourceB : s.SourceA)) TrackDrop(p, v, ml);
                slitDropsSL++;
                if (rims.Count > 0 && Rand() < 0.02f) NoteBleeding(p);
            }
        }
        // his breath through it
        if (now >= s.BreathAt && open > 0.5f)
        {
            s.BreathAt = now + 1.3f + 0.9f * Rand() + Math.Min(1.2f, age * 0.05f);
            var c = o.Cuts[0];
            Vector3 rest = (c.A + c.B) * 0.5f;
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, rest.y);
            Vector3 p = HumanoidTissue.FromRest60(o.Zone, rest), inn = HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, rest.y, ax.y)), away = Unit(p - inn);
            if (IsFiniteV(p) && IsFiniteV(away))
            {
                int n = (int)(16f * (0.5f + 0.5f * k));
                for (int i = 0; i < n && FlyBudget(); i++)
                    Droplets.Launch(p + RandomDir() * 0.012f, Unit(away + RandomDir() * 0.55f) * (0.7f + 1.5f * Rand()), 0.0009f + 0.0014f * Rand(), BloodDroplets.Kind.Spray, 0.006f + 0.01f * Rand());
                GurgleSound(p, Rand() < 0.4f, 0.55f, 1.12f);
            }
        }
        return true;
    }

    private string SlitStatus()
    {
        string s = $"throats slit {slitsSL} (now {slits.Count}, heartbeats {slitBeatsSL}, drops out of them {slitDropsSL})";
        slitsSL = slitBeatsSL = slitDropsSL = 0;
        return s;
    }
}