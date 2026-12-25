using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

// (130) Owner: "the dynamic bullet holes disappear when his head crushes/splits, along with the head gore not showing bullet holes in it when
// it's shot". Two things here:
// - Our holes in his head (item 99) were all taken away when his head broke or caved in. Now: split in two, each is cut along the split like
//   the caves' gore (SplitCaves, both halves kept); broken open, one that lies wholly below the game's cut stays, cut to what lies below it
//   (TornRim.Kept, never made anew); one a cave comes over goes, but its place is kept as a shot hole on the cave's gore.
// - Shot holes in our own gore: where a shot meets a torn rim of his head (ShootRims) or the caved-in skin over his dents, the place goes into
//   a list per body (the bone it was on, the place in that bone's space, its size). Every rim of his gets the nearest 8 as _TornH0-7: torn
//   rims are shot right through there (clipped, a ring of torn meat round it), sheets over his dents get a dark torn hole.
internal sealed partial class FlowCore
{
    private sealed class ShotHole { public Transform T; public Vector3 L; public float R, At; }
    private readonly Dictionary<int, List<ShotHole>> shotHoles = new();
    private int shotHolesSinceLog, shotHolesWidenedSinceLog, holesKeptBelowSinceLog, holesSplitSinceLog, holesToCaveSinceLog, holesTrimmedSinceLog;
    private const int ShotHolesMost = 24;

    // a shot's hole at `world` on what `on` carries, `r` m across its middle (radius)
    private void AddShotHole(int id, Transform on, Vector3 world, float r, float now)
    {
        if (on == null || on.WasCollected) return;
        if (!shotHoles.TryGetValue(id, out var l)) shotHoles[id] = l = new();
        l.RemoveAll(h => h.T == null || h.T.WasCollected);
        Vector3 lp = on.InverseTransformPoint(world);
        ShotHole same = null;
        foreach (var h in l) if (h.T.Pointer == on.Pointer && (h.L - lp).magnitude < h.R * 0.8f + r * 0.5f) { same = h; break; }
        if (same != null) { same.R = Math.Min(0.022f, same.R + r * 0.35f); same.At = now; shotHolesWidenedSinceLog++; }
        else
        {
            if (l.Count >= ShotHolesMost) l.RemoveAt(0);
            l.Add(new ShotHole { T = on, L = lp, R = r, At = now });
            shotHolesSinceLog++;
        }
        foreach (var q in rims) if (q.Id == id) q.Redo = true;
    }

    private static readonly string[] holeNames = { "_TornH0", "_TornH1", "_TornH2", "_TornH3", "_TornH4", "_TornH5", "_TornH6", "_TornH7" };
    private readonly List<(float D, Vector4 H)> holeTmp = new();

    // the rim's shot holes for its block (in its bone's space), the nearest 8 to it
    private void RimShotHoles(TornRim r)
    {
        int n = 0;
        if (r.Bone != null && !r.Bone.WasCollected && shotHoles.TryGetValue(r.Id, out var l) && l.Count > 0)
        {
            holeTmp.Clear();
            float scale = Math.Max(1e-4f, ((Vector3)r.Bone.lossyScale).x);
            Vector3 mid = r.At;
            foreach (var h in l)
            {
                if (h.T == null || h.T.WasCollected) continue;
                Vector3 p = r.Bone.InverseTransformPoint(h.T.TransformPoint(h.L));
                holeTmp.Add(((p - mid).sqrMagnitude, new Vector4(p.x, p.y, p.z, h.R / scale)));
            }
            holeTmp.Sort((a, b) => a.D.CompareTo(b.D));
            for (; n < holeTmp.Count && n < holeNames.Length; n++) tornBlock.SetVector(Id(holeNames[n]), holeTmp[n].H);
        }
        tornBlock.SetFloat(Id("_TornHN"), n);
    }

    // ================================================================ our holes in his head as it breaks

    // 1: it stays, 0: not known yet (wait), -1: it goes
    private int HeadHoleFate(OpenWound o, HeadState h, float now)
    {
        if (h.SpineOff) return 1;                                           // (popped off at his neck whole: it goes with it, as its caves do)
        if (h.Off) return -1;
        if (o.HeadHole && UnderCave(h, o.Rest)) { HoleToCave(o, now); return -1; }
        if (h.Done == 0) return 1;
        var hr = o.Rim;
        // (177: hit on what still stands of it after it broke: made as on a whole one, cut to what is there as it shows)
        if (hr == null) return o.LastAt >= h.BrokeAt - 0.3f && now - o.LastAt < 5f ? 1 : -1;
        if (hr.Part == null || hr.Bone == null || hr.Bone.WasCollected || IsAway(hr.Bone)) return -1;
        if (hr.Split && HingedOnly(h)) return 1;
        if (o.BreakSeenAt < h.BrokeAt) o.BreakSeenAt = now;
        bool late = now - o.BreakSeenAt > 3f;
        if (h.Hinged && !hr.Split) return late ? -1 : 0;                    // (split in two: SplitCaves cuts it once the half hangs)
        TornRim tr = null;
        foreach (var q in rims)
            if (q.Id == o.Id && q.Body == o.Body && q.Zone == null && !q.Wound && !q.JawPiece && !q.NeckEnd && q.Bone != null && !q.Bone.WasCollected && q.Part != null) { tr = q; break; }
        if (tr == null) return hr.Kept || hr.Split ? 1 : late ? -1 : 0;
        // (177: already cut to what stands: again when that was broken off farther)
        int breaks = tr.Breaks?.Count ?? 0;
        if (hr.Kept && hr.KeptBy == tr && hr.KeptBreaks == breaks) return 1;
        // the game's cut in the hole's bone's space: what lies past it is put away (or ours: the torn rim)
        var m = new Pose3(hr.Bone.worldToLocalMatrix * tr.Bone.localToWorldMatrix);
        Vector3 P = m.Point(tr.At), N = Unit(m.Way(tr.Out));
        // (177, owner: "when his head does break, the previous cuts gore disappears": it had to lie wholly below the cut, with room to
        // spare. Now what of it lies below stays, and only a scrap goes)
        float mid = Dot(hr.At - P, N);
        // (and where our rim is broken farther: Breaks lie in the game's cut mesh's rest space, Bind takes them to the rim's bone; the
        // game's skin past them is taken away (110), so a hole there would hang over nothing)
        var planes = new List<(Vector3 P, Vector3 N)> { (P, N) };
        if (tr.Breaks != null && tr.Breaks.Count > 0)
        {
            var mb = new Pose3(hr.Bone.worldToLocalMatrix * tr.Bone.localToWorldMatrix * tr.Bind);
            foreach (var pl in tr.Breaks)
            {
                Vector3 bp = mb.Point(pl.P), bn = Unit(mb.Way(pl.N));
                planes.Add((bp, bn));
            }
        }
        bool Past(Vector3 p) { foreach (var (pp, pn) in planes) if (Dot(p - pp, pn) > -0.002f) return true; return false; }
        int before = hr.Triangles;
        // (its lids end a little before the break: past them the hole is cut open, and what is drawn behind a lid stood in it, 94)
        bool Lid(Vector3 p) { foreach (var (pp, pn) in planes) if (Dot(p - pp, pn) > -0.006f) return true; return false; }
        int left = KeepTris(hr.Mesh, hr.Part, Past);
        if (left >= 0) hr.Triangles = left;
        if (left >= 0 && left < Math.Max(180, before / 10)) { if (o.HeadHole) HoleToCave(o, now); return -1; }
        KeepTris(hr.PitMesh, hr.PitPart, Past, Lid);
        KeepTris(hr.GuardMesh, hr.GuardPart, Past);
        hr.Tips?.RemoveAll(Past);
        hr.EdgeAt = null; hr.FloorAt = null;
        hr.Kept = true; hr.KeptBy = tr; hr.KeptBreaks = breaks;
        holesKeptBelowSinceLog++;
        if (left >= 0 && left < before) holesTrimmedSinceLog++;
        if (Settings.DebugLog.Value && openLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s head broke open, but {(o.Gash ? "the cut" : "the hole")} of ours {-mid * 100f:0.0} cm below the game's cut stays ({(left >= 0 ? left / 3 : 0)} of {before / 3} triangles left below it)");
        return 1;
    }

    // (177) one made or grown on a head already broken: cut to what stands in the frame it shows
    private void HeadTrimNow(OpenWound o, float now)
    {
        if (!(o.Gash || o.HeadHole) || o.Rim == null || o.Zone == null || o.Zone.WasCollected || o.Zone.Region != BodyRegion.Head) return;
        if (!headStates.TryGetValue(o.Id, out var h) || h.Done == 0 || h.Off || o.Rim.Split) return;
        if (HeadHoleFate(o, h, now) < 0 && o.Rim?.Go != null) o.Rim.Go.SetActive(false);      // (taken away at the next look)
    }
    // does that place (rest space) lie on what still stands of his head, clear of where it was broken off?
    private bool OnWhatStands(RagdollBody b, int id, Vector3 rest)
    {
        bool any = false;
        foreach (var q in rims)
        {
            if (q.Id != id || q.Body != b.Pointer || q.Zone != null || q.Wound || q.JawPiece || q.Bone == null || q.Bone.WasCollected || IsAway(q.Bone)) continue;
            if (q.NeckEnd) return false;
            RestPlane(q, out var p, out var n);
            if (Dot(rest - p, n) > -0.015f) return false;
            if (q.Breaks != null) foreach (var k in q.Breaks) if (Dot(rest - k.P, k.N) > -0.015f) return false;
            any = true;
        }
        return any;
    }

    // a hole of ours that goes as his head caves in over it, or breaks: its place stays as a shot hole on what is there now (the caves' gore)
    private void HoleToCave(OpenWound o, float now)
    {
        if (o.Rim == null || o.Rim.Bone == null || o.Rim.Bone.WasCollected) return;
        try
        {
            Vector3 w = o.Rim.Bone.TransformPoint(o.Rim.At);
            AddShotHole(o.Id, o.Rim.Bone, w, Math.Clamp(o.Mean > 0f ? o.Mean * 0.75f : 0.007f, 0.004f, 0.018f), now);
            holesToCaveSinceLog++;
        }
        catch { }
    }

    private void ForgetShotHoles(int id) => shotHoles.Remove(id);

    // which rims show them: his head's torn rims (not a torn neck, not the jaw), and our sheets over his head's dents (caves, the jaw's gap)
    private static bool ShotHolesShown(TornRim r)
    {
        if (r.Zone == null) return !r.Wound && !r.JawPiece && !r.NeckEnd;
        try { return r.Wound && r.Caved && !r.Gash && !r.Burn && !r.Crush && !r.Zone.WasCollected && r.Zone.Region == BodyRegion.Head; }
        catch { return false; }
    }

    // a shot into his head where our sheet lies over a dent (HeadHoleMay refused a hole of its own there): its hole on that sheet
    private void CaveShot(int id, HitZone z, Vector3 rest, bool pellets, float now)
    {
        TornRim on = null;
        foreach (var o in opens) if (o.Id == id && o.Kind == 6 && o.Rim != null && o.Rim.Bone != null && !o.Rim.Bone.WasCollected) { on = o.Rim; if (!o.IsJaw) break; }
        if (on == null) return;
        Vector3 w;
        try { w = HumanoidTissue.FromRest60(z, rest); } catch { return; }
        AddShotHole(id, on.Bone, w, pellets ? 0.0042f + 0.0016f * Rand() : 0.0062f + 0.0025f * Rand(), now);
        caveShotsSinceLog++;
    }
    private int caveShotsSinceLog;

    private string ShotHoleStatus()
    {
        int n = 0;
        foreach (var l in shotHoles.Values) n += l.Count;
        string s = $"shot holes in our head gore {shotHolesSinceLog} (widened {shotHolesWidenedSinceLog}, now {n}; of them shots into a caved-in head {caveShotsSinceLog}); our holes in his head kept as it broke below the cut {holesKeptBelowSinceLog} (cut to it {holesTrimmedSinceLog}), cut along a split {holesSplitSinceLog}, left as shot holes on what came over them {holesToCaveSinceLog}";
        caveShotsSinceLog = 0;
        shotHolesSinceLog = shotHolesWidenedSinceLog = holesKeptBelowSinceLog = holesSplitSinceLog = holesToCaveSinceLog = holesTrimmedSinceLog = 0;
        return s;
    }
}
