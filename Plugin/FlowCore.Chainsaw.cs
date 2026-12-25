using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (139) The chainsaw's wounds (owner: "with the chainsaw, our melee wounds dont show up"). The chainsaw books no craters: it cuts with
/// the game's slices (CutBody.Slice, part way through), whose walls are ours already (FlowCore.Limbs.Part.cs). What was missing is the
/// gash in his skin along it. Where those walls meet his skin (their lips) is the line the chainsaw cut: taken into his rest space
/// (HumanoidTissue.RestHit from outside each lip point) and laid as one gash line on an OpenWound (the axe's gaping look, "a chainsaw"),
/// fitted again as the slice grows, deeper as it goes in.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<SlotCut, OpenWound> sawGashes = new();
    private int sawGashesSL, sawGashRefitSL, sawGashNoneSL, sawGashLogs;

    private bool ChainsawInHand() { var p = MeleeInHand(); return p != null && p.Model == WeaponModel.Chainsaw; }

    // lips: points where the slice's walls meet his skin, in the cut mesh's rest space; bone / to: how they go to the world
    private void ChainsawGash(SlotCut pc, RagdollBody b, Transform bone, Pose3 to, List<Vector3> lips, float now)
    {
        if (!GashesOn || lips.Count < 2 || !ChainsawInHand()) return;
        var z = pc.Zone;
        if (z == null || z.Body == null) return;
        var reg = z.Region;
        if (reg == BodyRegion.Head || (!Trunkish(reg) && reg != BodyRegion.UpperArm && reg != BodyRegion.Forearm && reg != BodyRegion.Thigh && reg != BodyRegion.Shin)) return;
        if (tornStates.TryGetValue((pc.Id, z.Index), out var ts) && ts.Done > 0) return;
        var tissue = HumanoidTissue.Of(b);
        if (tissue == null) return;
        Vector3 mid = (Vector3)z.Body.worldCenterOfMass;
        // up to 40 lip points into his rest space
        var rest = new List<Vector3>();
        int step = Math.Max(1, lips.Count / 40);
        for (int i = 0; i < lips.Count; i += step)
        {
            Vector3 w = (Vector3)bone.TransformPoint(to.Point(lips[i]));
            if (!IsFiniteV(w)) continue;
            Vector3 o = w - mid;
            if (o.sqrMagnitude < 1e-6f) continue;
            o = Unit(o);
            if (SkinNear(tissue, z, w, o * -1f, out Vector3 r)) rest.Add(r);
        }
        if (rest.Count < 2) { sawGashNoneSL++; return; }
        int chain = HumanoidTissue.ChainOf(z);
        // (183: the way the slot really runs over his skin, kept from look to look and only ever longer. It was one straight line fitted anew each time: 7 cm long, then 20, 14, 26:
        // the gash jumped about and the slot's own coarse walls stood out beside it; owner: "the chainsaw gore has those shapes from earlier and is quite buggy")
        if (!sawLines.TryGetValue(pc, out var ln)) { if (sawLines.Count > 200) sawLines.Clear(); sawLines[pc] = ln = new SawLine { Chain = chain }; }
        if (!ln.Take(rest)) { sawGashNoneSL++; return; }
        var path = ln.Path();
        if (path.Count < 2) { sawGashNoneSL++; return; }
        Vector3 A = path[0], B = path[^1], mean = path[path.Count / 2];
        float along = 0f;
        for (int i = 0; i + 1 < path.Count; i++) along += (path[i + 1] - path[i]).magnitude;
        // as deep as the chainsaw has gone in (the share of the slice cut), at least through his skin and fat
        float share = 0f;
        try { int n = pc.S.Count; share = n > 0 ? pc.S.CutCount / (float)n : 0f; } catch { }
        float thick = Trunkish(reg) ? 0.11f : 0.05f;
        float deep = Math.Clamp(0.016f + share * thick * 1.6f, 0.016f, Trunkish(reg) ? 0.095f : 0.06f);
        if (!sawGashes.TryGetValue(pc, out var o2) || !opens.Contains(o2) || o2.Into != null || ln.S == null || !o2.Strokes.Contains(ln.S))
        {
            o2 = null;
            foreach (var q in opens)
                if (q.Gash && !q.Ripped && q.Id == pc.Id && q.Body == b.Pointer && q.Chain == chain && q.Into == null && q.Kind != 6 && q.Strokes.Count < 12 && NearSawn(q, path)) { o2 = q; break; }
            if (o2 == null)
                opens.Add(o2 = new OpenWound { B = b, Body = b.Pointer, Id = pc.Id, Part = z.Index, Chain = chain, Zone = z, Rest = mean, Seed = 0.05f + 0.9f * Rand(), Gash = true, Kind = 2, Why = "a chainsaw", Weapon = "Chainsaw" });
            // (sawn over again where it has cut already: that cut goes on)
            ln.S = null;
            foreach (var q in o2.Strokes) if (q.Look == 2 && ToStroke(q, mean, out _) < 0.012f && ToStroke(q, A, out _) < 0.018f && ToStroke(q, B, out _) < 0.018f) { ln.S = q; ln.Shared = true; break; }
            if (ln.S == null) { ln.S = new Stroke { Look = 2, Deep = deep }; ln.Shared = false; o2.Strokes.Add(ln.S); }
            sawGashes[pc] = o2;
            sawGashesSL++;
        }
        else sawGashRefitSL++;
        // (nothing new worth drawing: it stays as it is)
        bool more = along > ln.Drawn + 0.008f || deep > ln.S.Deep + 0.004f || o2.Rim == null;
        if (!more) return;
        ln.Drawn = Math.Max(ln.Drawn, along);
        if (!ln.Shared) { ln.S.P.Clear(); ln.S.P.AddRange(path); }
        ln.S.Deep = Math.Max(ln.S.Deep, deep);
        // (as wide as the slot is there, so that nothing of its blocky edges stands beside it)
        ln.S.Open = Math.Clamp(Math.Max(Math.Max(ln.S.Open, FleshOpen.PathGape(2, ln.S.Deep)), ln.Half + 0.0025f), 0.003f, Trunkish(reg) ? 0.016f : 0.011f);
        o2.Wide = Math.Max(o2.Wide, along * 0.5f);
        o2.ChopAt = now;
        o2.Places.Add((mean, 2f));
        if (o2.Places.Count > 16) o2.Places.RemoveAt(0);
        o2.Hold = true;
        o2.Hits++;
        o2.Score = Math.Max(o2.Score, 1f);
        o2.Hard = Math.Max(o2.Hard == 1f ? 0f : o2.Hard, 0.9f);
        o2.LastAt = now;
        if (o2.Rim == null) o2.Rest = (A + B) * 0.5f;
        o2.DueAt = Math.Min(o2.DueAt, o2.Rim == null ? now : Math.Max(now, o2.MadeAt + 0.09f));
        o2.Looks = 0;
        if (Settings.DebugLog.Value && sawGashLogs++ < 16)
            Plugin.L.LogInfo($"Sanguine: body {pc.Id}'s {z.name} cut by the chainsaw (slice {pc.SliceId}, {share * 100f:0}% through): a gash of ours along its lips, {along * 100f:0.0} cm long, gaping {ln.S.Open * 200f:0.0}, {deep * 100f:0.0} cm deep ({rest.Count} of its lip points on his skin)");
    }

    private void DropSawGash(SlotCut pc) { sawGashes.Remove(pc); sawLines.Remove(pc); }

    // is there a cut of ours beside that line, on the same stretch of him?
    private static bool NearSawn(OpenWound q, List<Vector3> path)
    {
        foreach (var s in q.Strokes) for (int i = 0; i < path.Count; i += 2) if (ToStroke(s, path[i], out _) < 0.035f) return true;
        foreach (var c in q.Cuts) for (int i = 0; i < path.Count; i += 2) if (ToSegment(path[i], c.A, c.B) < 0.035f) return true;
        return false;
    }

    /// <summary>Where one slot of the chainsaw runs over his skin: every lip point it ever had, on his skin laid flat (round him, up him), in slices along the way it runs.</summary>
    private sealed class SawLine
    {
        public int Chain; public Stroke S; public bool Shared; public float Drawn, Half;
        private readonly List<(float A, float Y, float R)> pts = new();
        private readonly HashSet<long> had = new();
        private float th0, y0, r0, dx, dy;
        private bool set, fixedWay;
        public bool Take(List<Vector3> rest)
        {
            foreach (var p in rest)
            {
                Vector2 m = HumanoidTissue.AxisXZ(Chain, p.y);
                float x = p.x - m.x, z = p.z - m.y, r = MathF.Sqrt(x * x + z * z), a = MathF.Atan2(z, x);
                if (!(r > 0.01f)) continue;
                if (!set) { set = true; th0 = a; y0 = p.y; r0 = r; }
                a -= th0; a -= 6.2831853f * MathF.Round(a / 6.2831853f);
                if (MathF.Abs(a) > 2.7f || pts.Count > 900) continue;      // (round at his other side)
                float u = a * r0, v = p.y - y0;
                if (had.Add((long)MathF.Floor(u / 0.003f) * 100003L + (long)MathF.Floor(v / 0.003f))) pts.Add((u, v, r));
            }
            if (pts.Count < 2) return false;
            if (fixedWay) return true;
            float mu = 0f, mv = 0f; foreach (var q in pts) { mu += q.A; mv += q.Y; } mu /= pts.Count; mv /= pts.Count;
            float a2 = 0f, b2 = 0f, c2 = 0f; foreach (var q in pts) { float u = q.A - mu, v = q.Y - mv; a2 += u * u; b2 += u * v; c2 += v * v; }
            float an = 0.5f * MathF.Atan2(2f * b2, a2 - c2); dx = MathF.Cos(an); dy = MathF.Sin(an);
            float lo = 9f, hi = -9f; foreach (var q in pts) { float t = q.A * dx + q.Y * dy; lo = Math.Min(lo, t); hi = Math.Max(hi, t); }
            fixedWay = hi - lo > 0.05f;
            return hi - lo > 0.004f;
        }
        public List<Vector3> Path()
        {
            const float Step = 0.009f;
            var o = new List<Vector3>();
            float lo = 9f, hi = -9f; foreach (var q in pts) { float t = q.A * dx + q.Y * dy; lo = Math.Min(lo, t); hi = Math.Max(hi, t); }
            int n = Math.Clamp((int)MathF.Ceiling((hi - lo) / Step), 1, 60) + 1;
            var s = new float[n]; var r = new float[n]; var k = new int[n]; float step = Math.Max((hi - lo) / (n - 1), 1e-4f);
            foreach (var q in pts) { int i = Math.Clamp((int)MathF.Round((q.A * dx + q.Y * dy - lo) / step), 0, n - 1); s[i] += q.Y * dx - q.A * dy; r[i] += q.R; k[i]++; }
            for (int i = 0; i < n; i++) if (k[i] > 0) { s[i] /= k[i]; r[i] /= k[i]; }
            // (places with no point of its own: between their neighbours)
            for (int i = 0; i < n; i++)
            {
                if (k[i] > 0) continue;
                int a = i - 1, b = i + 1; while (a >= 0 && k[a] <= 0) a--; while (b < n && k[b] <= 0) b++;
                if (a < 0 && b >= n) return o;
                float w = a < 0 ? 1f : b >= n ? 0f : (i - a) / (float)(b - a);
                s[i] = a < 0 ? s[b] : b >= n ? s[a] : s[a] + (s[b] - s[a]) * w; r[i] = a < 0 ? r[b] : b >= n ? r[a] : r[a] + (r[b] - r[a]) * w; k[i] = -1;
            }
            for (int pass = 0; pass < 2; pass++) { var t = (float[])s.Clone(); for (int i = 1; i + 1 < n; i++) s[i] = (t[i - 1] + 2f * t[i] + t[i + 1]) * 0.25f; }
            float off = 0f; foreach (var q in pts) { int i = Math.Clamp((int)MathF.Round((q.A * dx + q.Y * dy - lo) / step), 0, n - 1); off += MathF.Abs(q.Y * dx - q.A * dy - s[i]); }
            Half = Math.Max(Half, Math.Min(off / pts.Count, 0.012f));
            for (int i = 0; i < n; i++)
            {
                float t = lo + i * step, u = t * dx - s[i] * dy, v = t * dy + s[i] * dx, a = th0 + u / r0, y = y0 + v;
                Vector2 m = HumanoidTissue.AxisXZ(Chain, y);
                o.Add(new Vector3(m.x + MathF.Cos(a) * r[i], y, m.y + MathF.Sin(a) * r[i]));
            }
            return o;
        }
    }
    private readonly Dictionary<SlotCut, SawLine> sawLines = new();

    private string ChainsawStatus() => $"chainsaw gashes along its cuts {sawGashesSL} (fitted again as it went on {sawGashRefitSL}, lips not found on his skin {sawGashNoneSL})";
    private void ChainsawStatusReset() { sawGashesSL = sawGashRefitSL = sawGashNoneSL = 0; }
}
