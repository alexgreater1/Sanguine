using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// How big flesh torn open gets (FlowCore.Open.cs). The game dents him 25-33 cm wide with one shotgun blast, and as our
/// hole had to cover that it took his whole chest after two (owner: "much too large"). Now the hole is as wide and as
/// deep as what hit it makes it (FleshOpen.WideFor, DeepFor), and the game's dent is held to that: its wounds (Craters)
/// there are made smaller, those beside it small holes of their own, and what it counts as blown away round it
/// (mapGone) goes. His injuries and how he bleeds stay the game's.
/// What their size was is kept for what else asks (does an organ come out: FlowCore.Organs.cs).
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<int, List<(Vector3 At, float R)>> realSize = new();      // body -> its wounds as they were before they were made smaller
    private readonly List<(int I, float Gap, float U, float V)> dentBuf = new();
    private float[] dentR = new float[96]; private bool[] dentExit = new bool[96];
    private readonly List<(float U, float V, float R)> discs = new();
    private readonly List<(float U, float V)> placeBuf = new();
    private readonly List<(int Row, int Way)> cellBuf = new();
    private int dentsHeldSinceLog, dentsNotHeldSinceLog, dentsPutBackSinceLog, exitsFlattenedSinceLog, requietSinceLog;
    private float dentBesideMost;

    // a wound's own size, whatever it was made since
    private float RealSize(int id, Vector3 rest, float r)
    {
        if (realSize.TryGetValue(id, out var l)) foreach (var q in l) if ((q.At - rest).sqrMagnitude < 4e-6f) r = Math.Max(r, q.R);
        return r;
    }
    // is this one the game has put back as it was? (then it isn't a new one)
    private bool PutBack(int id, Vector3 rest, float r)
    {
        if (realSize.TryGetValue(id, out var l)) foreach (var q in l) if (MathF.Abs(q.R - r) < 2e-4f && (q.At - rest).sqrMagnitude < 4e-6f) return true;
        return false;
    }
    private void NoteSize(int id, int part, Vector3 rest, float was, float now)
    {
        if (!realSize.TryGetValue(id, out var l))
        {
            if (realSize.Count > 48) realSize.Clear();
            realSize[id] = l = new();
        }
        int at = l.FindIndex(q => (q.At - rest).sqrMagnitude < 4e-6f);
        if (at < 0) l.Add((rest, was));
        else if (was > l[at].R) l[at] = (rest, was);
        if (!cratersSeen.TryGetValue(id, out var seen)) return;
        for (int i = 0; i < seen.Count; i++)
        {
            var s = seen[i];
            if (s.Part != part || (s.Rest - rest).sqrMagnitude > 4e-6f) continue;
            s.R = now;
            seen[i] = s;
        }
    }

    // where it should be torn away, in the (u, v) of its lattice
    private readonly List<(float U, float V)> wayBuf = new();
    private void DiscsOf(OpenWound o)
    {
        if (o.Gash && o.Cuts.Count + o.Strokes.Count > 0)
        {
            GashDiscs(o);
            foreach (var (rest, r) in o.Also) { Where(o, rest, o.Th0, o.Y0, o.Rc, out float au, out float av); discs.Add((au, av, r)); }
            return;
        }
        // (107: a shotgun's and a blast's wider: owner, "shotgun wounds arent large enough, especially on the chest and face", and "there
        // aren't any exit wounds with the shotgun" (they were 3-5 cm). A close blast: ~19 cm on his chest (was 14), his face ~13-16)
        bool shot = o.Why is "a shotgun" or "pellets going out" or "an explosion" or "a shotgun along his skin";
        bool trunkW = Trunkish(o.Zone.Region);
        o.Want = o.HeadHole ? (o.Kind == 7 ? FleshOpen.HeadExitWide(o.Total * (shot ? 4f : 1f), o.Rc) : FleshOpen.HeadWide(o.Total * (shot ? 1.7f : 1f), o.Rc, shot ? 0.95f : 0.85f))
                 : o.Bullet && o.Kind != 7 ? FleshOpen.BulletWide(o.Total, trunkW, o.Rc)
                 : o.Kind == 7 ? FleshOpen.ExitWide(o.Total * (shot ? 3f : 1f), trunkW, o.Rc)
                 : o.Kind == 8 ? FleshOpen.PeelWide(o.Total, trunkW, o.Rc)
                 : shot ? Math.Min(FleshOpen.WideFor(o.Total * 1.5f, trunkW, o.Rc) * 1.15f, trunkW ? 0.14f : o.Rc * 1.1f) : FleshOpen.WideFor(o.Total, trunkW, o.Rc);
        if (o.SetWide > 0f) o.Want = Math.Min(o.SetWide, o.Rc * (o.HeadHole ? 0.85f : trunkW ? 1.1f : 1.05f));      // (169: another mod's acid)
        discs.Clear();
        placeBuf.Clear();
        Where(o, o.Rest, o.Th0, o.Y0, o.Rc, out float mu, out float mv);
        foreach (var (rest, _) in o.Places) { Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v); placeBuf.Add((u, v)); }
        // (164: peeled back by the surgeon: as wide as he took hold of it, from there to as far as it has been pulled)
        if (o.Kind == 8 && o.Surgical)
        {
            float bared = 0f;
            foreach (var s in o.Peels)
            {
                wayBuf.Clear();
                foreach (var q in s.Way) { Where(o, q, o.Th0, o.Y0, o.Rc, out float u, out float v); wayBuf.Add((u, v)); }
                FleshOpen.PulledWay(wayBuf, s.Half, s.Seed, discs);
                bared += s.Half * 1.1f * Math.Max(0.02f, s.Free * 0.5f);
            }
            foreach (var m in o.Melts) { Where(o, m.Rest, o.Th0, o.Y0, o.Rc, out float u, out float v); discs.Add((u, v, m.R)); bared += m.R * m.R; }      // (172: eaten by acid)
            o.Want = Math.Max(0.012f, MathF.Sqrt(bared));
            foreach (var (rest, r) in o.Also) { Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v); discs.Add((u, v, r)); }
            return;
        }
        // (8: skin peeled off: a long strip along the way the pellets went)
        if (o.Kind == 8 && PeelUV(o, out float pu, out float pv)) FleshOpen.PeelDiscs(o.Want, mu, mv, pu, pv, placeBuf, o.Seed, discs);
        else FleshOpen.Discs(o.Want, mu, mv, placeBuf, o.Seed, discs);
        foreach (var (rest, r) in o.Also) { Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v); discs.Add((u, v, r)); }
    }
    // how far outside all of them (m; < 0: inside)
    private float Beyond(float u, float v)
    {
        float best = 9f;
        foreach (var (a, b, r) in discs) { float x = u - a, y = v - b; best = Math.Min(best, MathF.Sqrt(x * x + y * y) - r); }
        return best;
    }
    private bool InAnother(OpenWound o, Vector3 rest)
    {
        foreach (var q in opens) if (q != o && q.Id == o.Id && q.Body == o.Body && q.Chain == o.Chain && q.Rim != null && q.Into == null && Covers(q, rest, 0.015f)) return true;
        return false;
    }

    private void HoldDent(OpenWound o)
    {
        var t = HumanoidTissue.Of(o.B);
        var items = GameWounds.Of(t);
        if (!items.There) return;
        DiscsOf(o);
        bool trunk = Trunkish(o.Zone.Region);
        // (the first time, our hole shows 40-100 ms after the hit: until then the game's own wound showed in it. Now nothing of
        // it is left under the hole the first time: his skin there is only sunk in, and then our hole is made on that)
        bool first = o.Rim == null;
        float far = o.Bullet ? 0.07f : trunk ? 0.24f : o.HeadHole ? 0.10f : 0.16f, half = 3.1415927f * o.Rc;
        int n = items.Count, changed = 0, cells = 0;
        dentBuf.Clear();
        // (176: each one's size and whether it is an exit kept here: every items[i] copies the whole wound out of the game (item 92), and the looks
        // round the hole below ask for them thousands of times, with every blow of a blade)
        if (dentR.Length < n) { dentR = new float[n + 32]; dentExit = new bool[n + 32]; }
        long heldFrom = TookFrom();
        for (int i = 0; i < n; i++)
        {
            var c = items[i];
            dentR[i] = c.Radius; dentExit[i] = c.Exit;
            if (!(c.Radius < 0.4f) || c.Chain != o.Chain) continue;
            if (!(c.Radius > 0.003f) && !(o.Gash && c.Look.x > 2.5f && c.Look.x < 3.5f)) continue;
            Vector3 rest = c.Rest;
            Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v);
            float gap = Beyond(u, v);
            if (gap > far || MathF.Abs(u) > half * 0.8f) continue;
            var zone = ZoneFor(o.B, c);
            // (what went into his throat beside a wound high on his chest belongs to that; not his head)
            if (zone == null || (zone.Region == BodyRegion.Head && o.Zone.Region != BodyRegion.Head && (!trunk || HumanoidTissue.RegionOf(c.Chain, rest.y) == 4))) continue;      // (a gash or a hole on his head holds the head's)
            if (o.HeadHole && zone.Region != BodyRegion.Head) continue;      // (99: and only those: not his neck's or his chest's)
            if (gap > 0f && InAnother(o, rest)) continue;
            dentBuf.Add((i, gap, u, v));
        }
        // (those in its middle first: three of them make the dent under the hole, the others go)
        dentBuf.Sort((a, b) => a.Gap.CompareTo(b.Gap));
        int inside = 0;
        foreach (var (i, gap, _, _) in dentBuf)
        {
            // (an exit wound bulges his skin OUT, in front of our hole's lid: there our hole wasn't drawn and the game's dark exit
            // wound showed over it, owner: "where the base game's exit wound deformation appears". None under or near a hole)
            if (dentExit[i] && gap < Math.Max(0.035f, dentR[i] * 1.5f)) { if (dentR[i] > 0.0036f) { Shrink(i, 0.0031f); changed++; exitsFlattenedSinceLog++; } continue; }
            float r = dentR[i], may = gap < 0f ? first ? 0.0031f : inside++ < 3 ? Math.Max(0.008f, (0.010f - gap) * 0.5f) : 0f : (gap - 0.018f) / 2.2f;
            // (87: a gash's sheet is see-through but for the blood along its lips, so the game's own cut under it is kept inside them:
            // no sink is made round a gash, it needs none of the game's dent)
            if ((first || o.Gash) && gap < 0f) { if (r > 0.0036f) { Shrink(i, 0.0031f); changed++; } continue; }
            if (may < 0.004f) may = 0.002f;
            if (r > may + 0.0005f) { Shrink(i, may); changed++; }
        }
        // (a blade's cuts under and beside a gash: their depth is their Cap, not their size, however small. Ours shows instead)
        if (o.Gash)
            foreach (var (i, gap, _, _) in dentBuf)
            {
                var c = items[i];
                if (gap > 0.03f || !(c.Look.x > 2.5f && c.Look.x < 3.5f) || !(c.Cap > 1e-4f)) continue;
                c.Cap *= 0.05f;
                c.Save();
                changed++;
                gashCapsHeldSinceLog++;
            }
        // what was blown away round it
        cellBuf.Clear();
        int rows = (int)(far / SinkRow) + 4, mid = (int)(o.Y0 / SinkRow);
        for (int row = Math.Max(0, mid - rows); row <= Math.Min(SinkRows - 1, mid + rows); row++)
            for (int way = 0; way < SinkWays; way++)
            {
                float th = (way + 0.5f) / SinkWays * 6.2831853f - 3.1415927f - o.Th0, v = (row + 0.5f) * SinkRow - o.Y0;
                th -= 6.2831853f * MathF.Round(th / 6.2831853f);
                float u = -th * o.Rc, gap = Beyond(u, v);
                if ((gap < -0.05f && !first) || gap > far || MathF.Abs(u) > half * 0.8f) continue;
                if (gap > 0f && InAnother(o, PlaceAt(o, u, v, o.Rc))) continue;
                if (trunk && HumanoidTissue.RegionOf(o.Chain, (row + 0.5f) * SinkRow) == 4) continue;      // (his head)
                if (o.HeadHole && HumanoidTissue.RegionOf(o.Chain, (row + 0.5f) * SinkRow) != 4) continue;      // (99: a hole in his head: his head's only)
                cellBuf.Add((row, way));
            }
        var gone = t.mapGone;
        foreach (var (row, way) in cellBuf) cells += NoneGone(gone, o.Chain, row, way);
        // (87: the game's readings below pack its wounds again by themselves (SurfaceDepth -> Pack, when not `packed`): what
        // it draws is sent to it once, at the end. It was up to six uploads a hold, with every blow on a gash)
        bool dirty = false;
        if (changed > 0 || cells > 0) { Mark(t, cells > 0); dirty = true; }

        // looked at, and what still lies dented beside the hole is taken down further
        float beside = 0f, deepest = 0f;
        for (int pass = 0; pass < 4; pass++)
        {
            beside = 0f;
            int did = 0, sunk = 0;
            for (int ring = 0; ring < 3; ring++)
                for (int a = 0; a < 12; a++)
                {
                    float az = (a + ring * 0.33f) * 0.5235988f, x = MathF.Cos(az), y = MathF.Sin(az), s = 0.01f, out1 = ring == 0 ? 0.013f : ring == 1 ? 0.034f : 0.07f;
                    float mu = discs[0].U, mv = discs[0].V;
                    while (s < 0.36f && Beyond(mu + x * s, mv + y * s) < out1) s += 0.004f;
                    float u = mu + x * s, v = mv + y * s;
                    if (MathF.Abs(u) > half * 0.7f) continue;
                    float r = SkinRadius(t, o.Chain, PlaceAt(o, u, v, 0.1f));
                    if (!(r > 0.010f && r < 0.5f)) continue;
                    var p = PlaceAt(o, u, v, r);
                    float d = t.DrawnAtRest60(o.Chain, p);
                    if (!float.IsFinite(d) || d < 0.0055f) continue;
                    d -= CrushedIn(o.Id, o.Chain, p, r);
                    if (d < 0.0055f || InAnother(o, p)) continue;
                    // (a small hole of its own, a little way off, may stay)
                    bool own = false;
                    if (ring > 0) foreach (var (i, gap, cu, cv) in dentBuf) own |= gap > 0.026f && dentR[i] is > 0.003f and < 0.016f && MathF.Sqrt((cu - u) * (cu - u) + (cv - v) * (cv - v)) < dentR[i] * 2.2f;
                    if (own) continue;
                    beside = Math.Max(beside, d);
                    if (pass == 3) continue;
                    bool any = false;
                    foreach (var (i, gap, cu, cv) in dentBuf)
                    {
                        float size = dentR[i];
                        if (size < 0.003f || MathF.Sqrt((cu - u) * (cu - u) + (cv - v) * (cv - v)) > size * 3.2f + 0.012f) continue;
                        Shrink(i, size * 0.72f < 0.004f ? 0.002f : size * 0.72f);
                        any = true;
                        did++;
                    }
                    if (any) continue;
                    int row0 = (int)((o.Y0 + v) / SinkRow - 0.5f), way0 = (int)MathF.Floor((o.Th0 - u / o.Rc + 3.1415927f) / 6.2831853f * SinkWays - 0.5f);
                    for (int q = -1; q <= 2; q++) for (int w = -1; w <= 2; w++) sunk += NoneGone(gone, o.Chain, row0 + q, ((way0 + w) % SinkWays + SinkWays) % SinkWays);
                }
            changed += did;
            cells += sunk;
            if (did + sunk == 0) break;
            Mark(t, sunk > 0); dirty = true;
        }
        // .. and not deeper than the hole
        {
            float mu = discs[0].U, mv = discs[0].V, r = SkinRadius(t, o.Chain, PlaceAt(o, mu, mv, 0.1f)), may = o.HeadHole ? 0.014f + 0.3f * o.Want + 0.6f * FleshOpen.HeadDeep(o.Total) : o.Bullet ? 0.028f + 0.35f * o.Want + 0.6f * FleshOpen.BulletDeep(o.Total) : 0.18f * o.Want + 0.75f * FleshOpen.DeepFor(o.Total, trunk) + 0.006f;
            for (int pass = 0; pass < 2 && r > 0.01f && r < 0.5f; pass++)
            {
                deepest = t.DrawnAtRest60(o.Chain, PlaceAt(o, mu, mv, r)) - CrushedIn(o.Id, o.Chain, PlaceAt(o, mu, mv, r), r);
                if (!(deepest > may * 1.1f)) break;
                foreach (var (i, gap, _, _) in dentBuf)
                {
                    if (gap > 0f || dentR[i] < 0.003f) continue;
                    var c = items[i];
                    c.Cap *= may / deepest;
                    c.Save();
                    changed++;
                }
                foreach (var (row, way) in cellBuf) cells += NoneGone(gone, o.Chain, row, way);
                Mark(t, true); dirty = true;
            }
        }
        // (107) a hole in his head with the game's dent still standing beside it (log: "at most 13 mm beside it" after a strong rifle
        // round or a blast: the game's gore showed there, owner, "with some headshots, the base gore is visible"). Every one of the game's
        // wounds on his head that is under no hole of ours is his skull's and ours to draw: taken down
        if (o.HeadHole && beside > 0.007f)
        {
            int flat = 0;
            for (int i = 0; i < n; i++)
            {
                var c = items[i];
                if (c.Chain != o.Chain || !(c.Radius > 0.0032f)) continue;
                var zone = ZoneFor(o.B, c);
                if (zone == null || zone.Region != BodyRegion.Head) continue;
                Vector3 rest = c.Rest;
                Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v);
                if (Beyond(u, v) < 0f || InAnother(o, rest)) continue;
                Shrink(i, 0.002f);
                flat++;
            }
            if (flat > 0)
            {
                changed += flat; headBesideFlatSinceLog += flat;
                Mark(t, false); dirty = true;
                float mu = discs[0].U, mv = discs[0].V, now2 = 0f;
                for (int a = 0; a < 12; a++)
                {
                    float az = a * 0.5235988f, s = 0.01f;
                    while (s < 0.36f && Beyond(mu + MathF.Cos(az) * s, mv + MathF.Sin(az) * s) < 0.02f) s += 0.004f;
                    float u = mu + MathF.Cos(az) * s, v = mv + MathF.Sin(az) * s, r = SkinRadius(t, o.Chain, PlaceAt(o, u, v, 0.1f));
                    if (!(r > 0.010f && r < 0.5f)) continue;
                    var p = PlaceAt(o, u, v, r);
                    if (InAnother(o, p)) continue;
                    float d = t.DrawnAtRest60(o.Chain, p) - CrushedIn(o.Id, o.Chain, p, r);
                    if (float.IsFinite(d)) now2 = Math.Max(now2, d);
                }
                beside = Math.Min(beside, now2);
            }
        }
        if (dirty) { Redraw(t, false); dentUploadsSinceLog++; }       // (its sink already sent by Mark)
        Took("the game's dent held", heldFrom);
        if (changed + cells == 0) return;
        dentChanges[o.Id] = dentChanges.TryGetValue(o.Id, out int dcn) ? dcn + 1 : 1;
        dentsHeldSinceLog++;
        if (beside > 0.008f) dentsNotHeldSinceLog++;
        dentBesideMost = Math.Max(dentBesideMost, beside);
        if (Settings.DebugLog.Value && openLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: the game's dent held to a hole {o.Want * 200f:0.0} cm wide: {dentBuf.Count} wounds there ({changed} times one made smaller), {cells} blown-away spots; now {deepest * 100f:0.0} cm deep in the middle, at most {beside * 1000f:0} mm beside it");

        void Shrink(int i, float to)
        {
            var c = items[i];
            float was = c.Radius;
            c.Radius = to;
            dentR[i] = to;
            if (to < 0.003f) c.Amount = 0f;
            c.Save();
            NoteSize(o.Id, c.Part, c.Rest, RealSize(o.Id, c.Rest, was), to);
        }
    }

    private static Vector3 PlaceAt(OpenWound o, float u, float v, float r)
    {
        float y = o.Y0 + v, th = o.Th0 - u / o.Rc;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, y);
        return new Vector3(ax.x + MathF.Cos(th) * r, y, ax.y + MathF.Sin(th) * r);
    }
    private static int NoneGone(Il2CppStructArray<float> a, int chain, int row, int way)
    {
        if (a == null || row < 0 || row >= SinkRows) return 0;
        int i = ((chain * SinkRows + row) * SinkWays + way) * 2, n = 0;
        for (int q = i; q < i + 2 && q < a.Length; q++) if (a[q] > 0f) { a[q] = 0f; n++; }
        return n;
    }
    // (87) changed, for the game's own readings: they pack its wounds again themselves (SurfaceDepth -> Pack when not `packed`),
    // but take the sink from `sinkShare`, which only UploadSink makes (SinkAt). What it draws (Upload: its materials' wound
    // arrays, batches; Show) is sent once, at the end of the hold (Redraw)
    private static void Mark(HumanoidTissue t, bool sink)
    {
        if (sink) { t.pulpDirty = true; t.pressVer54++; t.UploadSink(); }
        t.packed = false;
        t.Version++;
    }
    private int dentUploadsSinceLog;
    private static void Redraw(HumanoidTissue t, bool sink)
    {
        if (sink) { t.pulpDirty = true; t.pressVer54++; t.UploadSink(); }
        t.packed = false;
        t.Version++;
        t.Upload();
        t.Show();
    }
}