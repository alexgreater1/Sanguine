using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (152) Owner: "With the lava, he bleeds a lot after his limbs are melted. That shouldnt happen, as it should probably cauterize it and prevent
/// any bleeding." What has been in the molten metal is seared: while it is in it (and 12 s after) no drop, spray or wetting of the game's comes from
/// it, and every wound the game has on it is closed for good (its Hole.Open = 0, which is what it bleeds by; Cauter = 1 and Laser, as after its own
/// cutting laser). Where a part burns through, the place on what stays outside is seared too (only wounds as new as that). Cut and torn ends of
/// ours there don't drip or spurt and turn to black crust.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SearPlace
    {
        public RagdollBody B; public IntPtr Body; public int Id, Part; public HitZone Z; public Transform T; public Collider Sh;
        public Vector3 L; public float R;                    // R 0: all of it; else round L (in T's space)
        public float From, Until, SealAt;
        public bool Iron;                                    // (172) by the surgeon's cauterizer (or frozen shut): ends of ours go by themselves (FlowCore.Surgeon.Iron.cs)
    }
    private readonly List<SearPlace> sears = new();
    private int searPlacesSL, searHolesSL, searDropsSL, searEndsSL, searLogs, searErrors;

    private void Sear(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, float now)
    {
        var t = rb.transform;
        SearPlace s = null;
        foreach (var q in sears) if (q.R <= 0f && q.Body == b.Pointer && q.T != null && q.T.Pointer == t.Pointer) { s = q; break; }
        if (s == null)
        {
            if (sears.Count > 160) sears.RemoveAt(0);
            sears.Add(s = new SearPlace { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Z = z, T = t, From = now });
            searPlacesSL++;
        }
        s.Sh = sh;
        s.Until = now + 12f;
    }
    private void SearAt(RagdollBody b, HitZone z, Rigidbody rb, Vector3 at, float r, float now)
    {
        if (b == null || z == null || rb == null) return;
        if (sears.Count > 160) sears.RemoveAt(0);
        var t = rb.transform;
        sears.Add(new SearPlace { B = b, Body = b.Pointer, Id = b.Id, Part = z.Index, Z = z, T = t, L = t.InverseTransformPoint(at), R = r, From = now, Until = now + 12f });
        searPlacesSL++;
    }

    private void UpdateSears(float now)
    {
        for (int i = sears.Count - 1; i >= 0; i--)
        {
            var s = sears[i];
            if (now > s.Until || now < s.From - 1f || s.B == null || s.B.WasCollected || s.T == null || s.T.WasCollected || s.B.Id != s.Id) { sears.RemoveAt(i); continue; }
            if (now < s.SealAt) continue;
            s.SealAt = now + 0.15f;
            if (searErrors < 3) try { SealHoles(s, now); } catch (Exception e) { if (++searErrors == 1) Plugin.L.LogWarning($"Sanguine: the game's wounds can't be seared (only their drops are held back): {e.Message}"); }
        }
    }
    private void SealHoles(SearPlace s, float now)
    {
        var regions = s.B.Injuries?.regions;
        if (regions == null || !regions.TryGetValue(s.Z, out var w) || w == null) return;
        var holes = w.Holes;
        int n = holes != null ? Math.Min(w.HoleCount, holes.Length) : 0, shut = 0;
        for (int i = 0; i < n; i++)
        {
            var h = holes[i];
            if (h.Open <= 0f && h.Cauter >= 1f) continue;
            if (s.R > 0f && h.Age > now - s.From + 1.5f) continue;      // (a wound he had there before: it bleeds on)
            h.Open = 0f;
            h.Cauter = 1f;
            h.Laser = true;
            holes[i] = h;
            shut++;
        }
        searHolesSL += shut;
        if (shut > 0 && Settings.DebugLog.Value && searLogs++ < 24)
            Plugin.L.LogInfo($"Sanguine: body {s.Id}'s {s.Z.name} seared {(s.Iron ? "shut (cauterized or frozen)" : "by the molten metal")}: {shut} of its {n} wounds closed{(s.R > 0f ? " (where it burnt through)" : "")}");
    }

    // by the game's droplets (Droplets.EmitPrefix; source = the body's number, part = the part's) and its wetting of bodies (BodyPutPrefix)
    internal static bool SearedDrop(int source, int part, UnityEngine.Vector3 at)
    {
        var f = self;
        if (f == null || f.sears.Count == 0) return false;
        Vector3 p = at;
        foreach (var s in f.sears)
        {
            if (s.Id != source || (part >= 0 && s.R <= 0f && s.Part != part) || !InSear(s, p, part >= 0 && s.R <= 0f)) continue;
            f.searDropsSL++;
            return true;
        }
        return false;
    }
    internal static bool SearedPut(BodyBlood blood, UnityEngine.Vector3 at)
    {
        var f = self;
        if (f == null || f.sears.Count == 0 || blood == null) return false;
        var b = blood.Body;
        if (b == null) return false;
        Vector3 p = at;
        IntPtr bp = b.Pointer;
        foreach (var s in f.sears) if (s.Body == bp && InSear(s, p, false)) { f.searDropsSL++; return true; }
        return false;
    }
    // sure: the drop says it is this part's
    private static bool InSear(SearPlace s, Vector3 p, bool sure)
    {
        try
        {
            if (s.T == null || s.T.WasCollected) return false;
            if (s.R > 0f) return ((Vector3)s.T.TransformPoint(s.L) - p).magnitude < s.R;
            if (s.Sh == null || s.Sh.WasCollected) return sure;
            var box = s.Sh.bounds;
            Vector3 lo = box.min, hi = box.max;
            float m = sure ? 0.25f : 0.03f;                  // (a part cut in two: the piece outside is some way off)
            return p.x > lo.x - m && p.x < hi.x + m && p.y > lo.y - m && p.y < hi.y + m && p.z > lo.z - m && p.z < hi.z + m;
        }
        catch { return false; }
    }

    // a cut or torn end of ours, or a hole: seared there?
    private bool RimSeared(TornRim r, Vector3 mid)
    {
        foreach (var s in sears)
        {
            if (s.Iron || s.Body != r.Body || s.T == null) continue;
            if (s.R > 0f) { if (InSear(s, mid, false)) return true; continue; }
            var t = r.Bone;
            for (int i = 0; i < 3 && t != null; i++, t = t.parent) if (t.Pointer == s.T.Pointer) return true;
        }
        return false;
    }
    private bool SearedAt(RagdollBody b, Vector3 p)
    {
        if (sears.Count == 0 || b == null) return false;
        foreach (var s in sears) if (s.Body == b.Pointer && InSear(s, p, false)) return true;
        return false;
    }
    // each frame of a rim of ours: true = seared (it neither drips nor spurts)
    private bool Sears(TornRim r, Vector3 mid, float dt)
    {
        if (!r.Seared)
        {
            if (sears.Count == 0 || r.Burn || r.JawPiece || !RimSeared(r, mid)) return false;
            r.Seared = true;
            r.Pulses = 0;
            searEndsSL++;
        }
        if (r.Char < r.CharTo) { r.Char = Math.Min(r.CharTo, r.Char + dt / 1.2f); if (MathF.Abs(r.Char - r.ShownChar) > 0.04f || r.Char >= r.CharTo) { r.ShownChar = r.Char; r.Redo = true; } }
        return true;
    }
    // its look: the coat of blood on it baked to black crust, its skin with it
    private Color bloodColNow = new(0.31f, 0.04f, 0.04f, 1f);
    private static readonly Color charCol = new(0.050f, 0.036f, 0.030f, 1f);
    private void CharLook(TornRim r)
    {
        float k = r.Char;
        var c = bloodColNow;
        tornBlock.SetVector(Id("_CFColor"), new Vector4(c.r + (charCol.r - c.r) * k, c.g + (charCol.g - c.g) * k, c.b + (charCol.b - c.b) * k, 1f));
        tornBlock.SetVector(Id("_CFTint"), new Vector4(Math.Clamp(Settings.Brightness.Value, 0f, 4f) * (1f - k) + k, Math.Clamp(Settings.Shine.Value, 0f, 1f) * (1f - 0.9f * k), Math.Clamp(Settings.Variation.Value, 0f, 2f), ColorModLink.Opacity()));
    }

    // (172) frozen: its blood pale and dull with rime
    private void IceLook(TornRim r)
    {
        var c = bloodColNow;
        tornBlock.SetVector(Id("_CFColor"), new Vector4(c.r + (0.55f - c.r) * 0.6f, c.g + (0.42f - c.g) * 0.6f, c.b + (0.46f - c.b) * 0.6f, 1f));
    }

    private string SearStatus()
    {
        string s = $"seared by molten metal: places {searPlacesSL} (now {sears.Count}), the game's wounds closed {searHolesSL}, drops of blood held back {searDropsSL}, ends and holes of ours turned to crust {searEndsSL}{(searErrors >= 3 ? " (the game's wounds NOT reachable)" : "")}";
        searPlacesSL = searHolesSL = searDropsSL = searEndsSL = 0;
        return s;
    }
}