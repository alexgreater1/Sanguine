using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (168) Cuts that go as the hand went (the surgeon's scalpel and saw): a line of places on his skin, however it bends (FleshOpen.Paths),
/// not a handful of straight ones. Owner: "the cuts with the scalpel still arent fixed, and the games purple puncture wounds still show
/// up". A stroke was cut up into straight lines; each new one was taken for the old one going on (AddCut), and the next look wrote the
/// new short line over it: of 13 cm cut 2.5 were left. The purple rings were the game's own marks for the stabs it is told of
/// (LabEffects.SkinStain): left out where one of ours is.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Stroke
    {
        public readonly List<Vector3> P = new();             // along it (rest space)
        public float Deep;                                   // how deep it was cut (m)
        public byte Look;                                    // FleshOpen.Paths: 0 a blade's, 2 a saw's, 3 his skin ripped apart (FlowCore.Rip.cs)
        public float Open;                                   // .. how far it gapes (half, m; 0: by its depth)
        public float Long() { float l = 0f; for (int i = 0; i + 1 < P.Count; i++) l += (P[i + 1] - P[i]).magnitude; return l; }
    }
    private static float ToStroke(Stroke s, Vector3 p, out int at)
    {
        float best = 9f;
        at = 0;
        if (s.P.Count == 1) return (p - s.P[0]).magnitude;
        for (int i = 0; i + 1 < s.P.Count; i++) { float d = ToSegment(p, s.P[i], s.P[i + 1]); if (d < best) { best = d; at = i; } }
        return best;
    }
    private static float StrokeDeep(OpenWound o, Stroke s)
    {
        bool trunk = Trunkish(o.Zone.Region), saw = s.Look > 0;
        return Math.Clamp(s.Deep, 0.003f, Math.Max(0.008f, trunk ? saw ? 0.095f : 0.055f : o.Rc * (saw ? 0.85f : 0.55f)));
    }
    private static bool Sawn(OpenWound o) { foreach (var s in o.Strokes) if (s.Look >= 2) return true; return false; }
    private static float StrokeGape(OpenWound o, Stroke s) => s.Open > 0f ? s.Open : FleshOpen.PathGape(s.Look, StrokeDeep(o, s));

    // the wound's lattice goes round the middle of all its lines
    private void CentreOnLines(OpenWound o)
    {
        float y0 = 9f, y1 = -9f, a0 = 9f, a1 = -9f, r = 0f;
        int n = 0;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, o.Rest.y);
        float th0 = MathF.Atan2(o.Rest.z - ax.y, o.Rest.x - ax.x);
        void Take(Vector3 p)
        {
            Vector2 c = HumanoidTissue.AxisXZ(o.Chain, p.y);
            float x = p.x - c.x, z = p.z - c.y, a = MathF.Atan2(z, x) - th0;
            a -= 6.2831853f * MathF.Round(a / 6.2831853f);
            y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); a0 = Math.Min(a0, a); a1 = Math.Max(a1, a);
            r += MathF.Sqrt(x * x + z * z); n++;
        }
        foreach (var c in o.Cuts) { Take(c.A); Take(c.B); }
        foreach (var s in o.Strokes) foreach (var p in s.P) Take(p);
        foreach (var s in o.Peels) foreach (var p in s.Way) Take(p);
        foreach (var e in o.Melts) Take(e.Rest);
        if (n == 0) return;
        r /= n;
        float y = (y0 + y1) * 0.5f, th = th0 + (a0 + a1) * 0.5f;
        Vector2 m = HumanoidTissue.AxisXZ(o.Chain, y);
        var to = new Vector3(m.x + MathF.Cos(th) * r, y, m.y + MathF.Sin(th) * r);
        if (IsFiniteV(to)) o.Rest = to;
    }

    // a wound of his for a new stroke: one with cuts close by, else a new one. null: there is a hole there already
    private OpenWound StrokeWound(HitZone z, Vector3 a, Vector3 b, int kind, string why)
    {
        int chain = HumanoidTissue.ChainOf(z);
        var mid = (a + b) * 0.5f;
        foreach (var q in opens)
            if (!q.Gash && q.Kind != 6 && q.Kind != 7 && !q.Bullet && q.Id == tbId && q.Body == tbMan.Pointer && q.Chain == chain && q.Into == null && q.Rim != null && Covers(q, mid, -0.002f)) return null;
        foreach (var q in opens)
            if (q.Gash && !q.Ripped && q.Id == tbId && q.Body == tbMan.Pointer && q.Chain == chain && q.Into == null && q.Kind != 6 && q.Strokes.Count < 24 && q.Zone != null && (q.Zone.Region == BodyRegion.Head) == (z.Region == BodyRegion.Head) && NearCuts(q, mid, a, b, 0.04f)) return q;
        var o = new OpenWound { B = tbMan, Body = tbMan.Pointer, Id = tbId, Part = z.Index, Chain = chain, Zone = z, Rest = mid, Seed = 0.05f + 0.9f * Rand(), Gash = true, Kind = kind, Why = why, Weapon = why };
        opens.Add(o);
        sgSlitsSL++;
        return o;
    }
    private static void StrokeCut(OpenWound o, Vector3 at, float now)
    {
        o.Places.Add((at, 2f));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Hold = true; o.Hits++; o.Score = Math.Max(o.Score, 1f); o.Hard = 0.95f; o.LastAt = now;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.07f));
        o.Looks = 0;
    }
    // (its wound was taken into another: on in that one, if that has its lines)
    private bool SlitStands(Slit s)
    {
        if (s.O == null || s.S == null) return false;
        for (int k = 0; k < 6 && s.O.Into != null; k++) s.O = s.O.Into;
        if (s.O.Into == null && opens.Contains(s.O) && s.O.Strokes.Contains(s.S)) return true;
        s.O = null; s.S = null; s.On = null;
        return false;
    }

    // ---------------------------------------------------------------- the scalpel by hand: on to there (the world, at his skin). False: nothing to cut there
    private bool SlitTo(Slit s, HitZone z, Vector3 w, float deep, float now, string why)
    {
        if (!GashesOn || tbMan == null || z == null) return false;
        if (tornStates.TryGetValue((tbId, z.Index), out var ts) && ts.Done > 0) return false;
        var t = HumanoidTissue.Of(tbMan);
        if (t == null || !SkinUnder(t, z, w, out var r)) return false;
        int chain = HumanoidTissue.ChainOf(z);
        // (over onto an arm, a leg: another line there)
        if (s.Chain >= 0 && s.Chain != chain) { s.O = null; s.S = null; s.On = null; s.Any = false; s.HurtLen = 0f; }
        s.Chain = chain;
        if (!s.Any) { s.Any = true; s.Last = r; CutStab(z, w, deep, now); SeekStroke(s, r, chain); return true; }
        if (s.O != null && !SlitStands(s) && s.On == null) { s.Last = r; return true; }
        float went = (r - s.Last).magnitude;
        if (went > 0.09f) { s.S = null; s.O = null; s.On = null; s.Last = r; SeekStroke(s, r, chain); return true; }      // (jumped)
        if (went < 0.005f) return true;
        s.HurtLen += went;
        if (s.HurtLen > 0.035f) { s.HurtLen = 0f; CutStab(z, w, deep, now); }
        // along a cut that is there: that one goes deeper
        if (s.On != null)
        {
            if (s.OnO != null && s.OnO.Into != null) s.OnO = s.OnO.Into;
            if (s.OnO != null && opens.Contains(s.OnO) && s.OnO.Strokes.Contains(s.On) && ToStroke(s.On, r, out int at) < 0.010f)
            {
                s.OnWent += went;
                s.Last = r;
                float to = Math.Min(s.OnDeep, 0.045f);
                if (s.On.Deep < to && s.OnWent > 0.015f) { s.On.Deep = Math.Min(to, s.On.Deep + went * 0.25f); StrokeCut(s.OnO, r, now); }
                s.Join = s.On.P[Math.Clamp(at, 0, s.On.P.Count - 1)];
                return true;
            }
            // (off it: a new one from there)
            s.On = null; s.OnO = null;
        }
        if (s.S != null && s.S.Long() > 0.42f) { s.O = null; s.S = null; }
        if (s.S == null)
        {
            var o = StrokeWound(z, s.Last, r, 4, why);
            if (o == null) { s.Last = r; return true; }
            s.O = o;
            s.S = new Stroke { Deep = deep };
            if (s.Join is { } j && (j - s.Last).magnitude < 0.016f && (j - s.Last).magnitude > 0.002f) s.S.P.Add(j);
            s.Join = null;
            s.S.P.Add(s.Last);
            o.Strokes.Add(s.S);
        }
        s.S.P.Add(r);
        s.S.Deep = Math.Max(s.S.Deep, deep);
        s.Last = r;
        StrokeCut(s.O, r, now);
        return true;
    }
    private void SeekStroke(Slit s, Vector3 r, int chain)
    {
        s.On = null; s.OnWent = 0f;
        float most = 0.008f;
        foreach (var o in opens)
        {
            if (!o.Gash || o.Id != tbId || o.Body != tbMan.Pointer || o.Chain != chain || o.Into != null) continue;
            foreach (var q in o.Strokes) { float d = ToStroke(q, r, out _); if (d < most) { most = d; s.On = q; s.OnO = o; s.OnDeep = q.Deep + 0.008f; } }
        }
    }

    // ---------------------------------------------------------------- a line straight from a to c, longer and deeper as it goes on (the saw; the surgeon on its own)
    private readonly List<Vector3> lineBuf = new();
    private bool SlitAlong(Slit s, HitZone z, Vector3 a, Vector3 c, float deep, float now, int kind = 2, string why = "the surgeon's saw")
    {
        float len = (c - a).magnitude;
        if (!GashesOn || now - s.At < 0.13f || len < 0.012f) return s.O != null;
        s.At = now;
        // (164: and cut for the game, every few centimetres of it and as it goes deeper)
        if (len > s.HurtLen + 0.035f || deep > s.HurtDeep + 0.015f) { s.HurtLen = Math.Max(s.HurtLen, len); s.HurtDeep = Math.Max(s.HurtDeep, deep); CutStab(z, kind == 2 ? (a + c) * 0.5f : c, deep, now); }
        if (tornStates.TryGetValue((tbId, z.Index), out var ts) && ts.Done > 0) return false;
        var t = HumanoidTissue.Of(tbMan);
        if (t == null) return false;
        // his skin all along it (the longest stretch of it that is this part's)
        int n = Math.Clamp((int)(len / 0.013f) + 2, 3, 26);
        float hop = len / (n - 1f) * 2.2f + 0.012f;
        lineBuf.Clear();
        int from = 0, bestFrom = 0, bestN = 0;
        for (int i = 0; i < n; i++)
        {
            bool ok = SkinUnder(t, z, Vector3.Lerp(a, c, i / (n - 1f)), out var r);
            if (ok && lineBuf.Count > from && (r - lineBuf[^1]).magnitude > hop) from = lineBuf.Count;
            if (!ok) { from = lineBuf.Count; continue; }
            lineBuf.Add(r);
            if (lineBuf.Count - from > bestN) { bestN = lineBuf.Count - from; bestFrom = from; }
        }
        if (bestN < 2 || (lineBuf[bestFrom + bestN - 1] - lineBuf[bestFrom]).magnitude < 0.008f) return s.O != null;
        if (!SlitStands(s))
        {
            var o = StrokeWound(z, lineBuf[bestFrom], lineBuf[bestFrom + bestN - 1], kind, why);
            if (o == null) return false;
            s.O = o;
            s.S = null;
            byte look = (byte)(kind == 2 ? 2 : 0);
            // (in a cut that is there, the same way: on in that one)
            var mid = lineBuf[bestFrom + bestN / 2]; var way = Unit(lineBuf[bestFrom + bestN - 1] - lineBuf[bestFrom]);
            foreach (var q in o.Strokes)
                if (q.Look == look && ToStroke(q, mid, out int at) < 0.014f && q.P.Count > 1 && MathF.Abs(Dot(Unit(q.P[Math.Min(at + 1, q.P.Count - 1)] - q.P[Math.Max(at - 1, 0)]), way)) > 0.92f && (q.P.Count < 3 || Dot(Unit(q.P[^1] - q.P[0]), Unit(q.P[1] - q.P[0])) > 0.9f)) { s.S = q; s.Was = new List<Vector3>(q.P); break; }
            if (s.S == null) { s.S = new Stroke { Look = look, Deep = deep }; s.Was = null; o.Strokes.Add(s.S); }
        }
        var P = s.S.P;
        P.Clear();
        var first = lineBuf[bestFrom]; var dir = Unit(lineBuf[bestFrom + bestN - 1] - first);
        float hi = Dot(lineBuf[bestFrom + bestN - 1] - first, dir);
        // (what the old cut had beyond this one's ends stays)
        if (s.Was != null)
        {
            bool turned = Dot(s.Was[^1] - s.Was[0], dir) < 0f;
            for (int i = 0; i < s.Was.Count; i++) { var q = s.Was[turned ? s.Was.Count - 1 - i : i]; if (Dot(q - first, dir) < -0.004f) P.Add(q); }
            for (int i = 0; i < bestN; i++) P.Add(lineBuf[bestFrom + i]);
            for (int i = 0; i < s.Was.Count; i++) { var q = s.Was[turned ? s.Was.Count - 1 - i : i]; if (Dot(q - first, dir) > hi + 0.004f) P.Add(q); }
        }
        else for (int i = 0; i < bestN; i++) P.Add(lineBuf[bestFrom + i]);
        s.S.Deep = Math.Max(s.S.Deep, deep);
        s.O.Wide = Math.Max(s.O.Wide, hi * 0.5f);
        StrokeCut(s.O, P[P.Count / 2], now);
        return true;
    }

    // ---------------------------------------------------------------- the game's purple rings for the stabs it is told of (GameHooks: LabEffects.SkinStain)
    private int stainsOurs, stainLogs, stabWoundsOurs;
    internal static int StainHook, StabWoundHook;
    // (169: the wound the game would draw for a cut of ours it is being told of right now: none)
    internal static bool StabWoundOurs()
    {
        if (self == null || !self.cutting || !Settings.GoreOn) return false;
        if (self.stabWoundsOurs++ < 3 && Settings.DebugLog.Value) Plugin.L.LogInfo("Sanguine: the game's own (purple) wound for a cut of ours left out");
        return true;
    }
    internal static bool StainOurs(HitZone zone, Vector3 at) => self != null && Settings.GoreOn && self.StainIsOurs(zone, at);
    private bool StainIsOurs(HitZone zone, Vector3 at)
    {
        if (cutStabs.Count == 0 && drillHoles.Count == 0) return false;
        float now = Time.time;
        bool ours = cutting;
        IntPtr z = zone != null ? zone.Pointer : IntPtr.Zero;
        foreach (var c in cutStabs) { if (ours) break; if (now < c.Until + 1.5f && ((at - c.P).magnitude < 0.14f || (c.Zone == z && z != IntPtr.Zero && now < c.Until))) ours = true; }
        if (!ours) foreach (var d in drillHoles) if (now < d.Until + 1.5f && (at - d.P).magnitude < 0.09f) { ours = true; break; }
        if (!ours) return false;
        stainsOurs++;
        if (Settings.DebugLog.Value && stainLogs++ < 6) Plugin.L.LogInfo($"Sanguine: the game's mark on {zone?.name} at ({at.x:0.00} {at.y:0.00} {at.z:0.00}) left out: a cut of ours is there");
        return true;
    }
}