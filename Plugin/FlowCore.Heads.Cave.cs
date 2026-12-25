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
/// Heads cave in (0.6.4, owner's idea; setting HeadCaving): a blow or a shot the skull holds leaves a dent where it
/// landed, deeper with every one after, and sometimes, when it gives way, it is crushed in there instead of breaking open.
/// It is the game's own skin that is pushed in, the way its hydraulic press does it: pressShare says for 100 rows of
/// 2 cm up the body and 16 ways round its axis how much of the flesh there is gone from between skin and axis (twice:
/// the outer 3 cm, and the rest). On a head the skin may only go in 8 mm, to the bone, but for where the skull has a
/// hole, so each dent has one of those too.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Cave
    {
        public Vector3 Rest, In;                             // its middle on the skin, and the way in, as the game keeps wounds
        public float Theta, Wide, High, Deep, Seed;          // (half sizes, m)
        public bool Skin;                                    // on a body, not a head: no skull under it (FlowCore.Crush.cs)
        public bool Jaw;                                     // (91) his jaw torn loose: his lower face pushed in, from his mouth down (FlowCore.Jaw.cs LayJaw)
        public readonly List<Vector4> Holes = new();         // where the skull is open for it: place, radius (a wide one takes three)
    }

    private const int SinkRows = 100, SinkWays = 16;
    private const float SinkRow = 0.02f, SinkShell = 0.03f;

    private static float CaveK => Math.Clamp(Settings.Gore(Settings.HeadCaving), 0f, 3f);
    private bool cavesBroken;
    private int cavesSinceLog, cavesDeepSinceLog, caveLogs, caveErrors;
    private float caveDeepest, caveDrawn, cavesLookedAt;
    private readonly Dictionary<IntPtr, int> cavedIn = new();      // whose head was: the game uses the same ones again for a new CARL

    // at: on his head (world); out: away from it there; deep: how far in this one drives it (m)
    private bool CaveIn(RagdollBody b, int id, HitZone head, Vector3 at, Vector3 outward, float deep, float wide, string why)
    {
        if (CaveK <= 0f || cavesBroken || head == null || deep < 0.004f) return false;
        var h = HeadOf(id);
        if (h.Done > 0) return false;                        // (broken open already)
        try
        {
            var t = HumanoidTissue.For(b);
            if (t == null || HeadPieces(head) > 1) return false;
            int chain = HumanoidTissue.ChainOf(head);
            if (chain < 0 || chain > 4) return false;
            HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out _);
            Vector3 rest = t.RestPoint(head, at), mid = t.RestPoint(head, hc), top = t.RestPoint(head, hc + up * 0.1f);
            if (!IsFiniteV(rest) || !IsFiniteV(mid) || MathF.Abs(top.y - mid.y) < 0.05f) return false;
            // (the crown can't be pushed down this way, only the sides and the face in)
            float lowest = mid.y - 0.10f, highest = mid.y + 0.085f;
            rest.y = Math.Clamp(rest.y, lowest, highest);
            Vector2 ax = HumanoidTissue.AxisXZ(chain, rest.y);
            float dx = rest.x - ax.x, dz = rest.z - ax.y;
            if (dx * dx + dz * dz < 0.03f * 0.03f)
            {
                Vector3 d = t.RestDirection(head, at, outward);
                if (d.x * d.x + d.z * d.z > 0.01f) { dx = d.x; dz = d.z; }
            }
            if (dx * dx + dz * dz < 1e-8f) { float a = Rand() * 6.2832f; dx = MathF.Cos(a); dz = MathF.Sin(a); }
            float theta = MathF.Atan2(dz, dx), r = t.CoreTo(chain, rest.y, theta);
            if (!(r > 0.03f && r < 0.2f)) return false;
            var q = new Vector3(ax.x + MathF.Cos(theta) * r, rest.y, ax.y + MathF.Sin(theta) * r);
            // (91) where his jaw was torn loose there is nothing left to push in
            foreach (var o in h.Caves) if (o.Jaw && InJawGap(o, theta, r, rest.y)) return false;

            // on an older one: that goes in farther
            Cave c = null;
            // (88: crushed again and again, the blows near it go into the same one: his face goes in as one)
            float same = Math.Min(0.045f + 0.010f * h.Crushed, 0.085f);
            foreach (var o in h.Caves) if (!o.Jaw && (o.Rest - q).magnitude < same && (c == null || o.Deep > c.Deep)) c = o;
            bool again = c != null;
            if (!again)
            {
                if (h.Caves.Count >= (h.Jaw ? 6 : 5)) return false;
                h.Caves.Add(c = new Cave { Rest = q, Theta = theta, Wide = wide, High = wide * (0.85f + 0.35f * Rand()), Deep = deep, Seed = Rand() * 50f });
            }
            else
            {
                // (88: owner, "it should basically completely crush his face in after enough hits": wider each time (to 13 cm half
                // width), and down to all but the middle of his head)
                float grow = 0.010f + 0.004f * Math.Min(h.Crushed, 4);
                c.Deep = Math.Max(c.Deep, deep) + Math.Min(c.Deep, deep) * 0.8f;
                c.Wide = Math.Min(0.130f, Math.Max(c.Wide, wide) + grow);
                c.High = Math.Min(0.130f, Math.Max(c.High, wide) + grow);
            }
            c.In = new Vector3(-MathF.Cos(c.Theta), 0f, -MathF.Sin(c.Theta));
            c.Deep = Math.Min(c.Deep, r * 0.97f);
            cavedIn[t.Pointer] = id;
            ShowCaves(t, chain, h);
            float drawn = t.SkullDepth51b(c.Rest, r, false);
            try { CaveGore(b, id, head, chain, c, !ShotNow(b, Time.time), Time.time); } catch (Exception e) { if (caveGoreErrors++ < 2) Plugin.L.LogWarning($"Sanguine: a caved-in head's own gore: {e}"); }
            cavesSinceLog++;
            if (c.Deep > 0.045f) cavesDeepSinceLog++;
            caveDeepest = Math.Max(caveDeepest, c.Deep);
            caveDrawn = Math.Max(caveDrawn, drawn);
            // the deeper it goes in, the louder and lower
            GoreSound(ShotNow(b, Time.time) ? GoreMix.Kind.Hit : GoreMix.Kind.Crunch, at, Math.Clamp(0.35f + deep * 10f, 0.4f, 1f), Math.Clamp(1.15f - deep * 4f, 0.85f, 1.12f));
            if (Settings.DebugLog.Value && caveLogs++ < 60)
                Plugin.L.LogInfo($"Sanguine: body {id}'s head caves in{(again ? " farther" : "")} by {why}: {c.Deep * 100f:0.0} cm deep, {c.Wide * 200f:0} cm wide, {(rest.y - mid.y) * 100f:+0;-0} cm from the middle's height; the game draws it {drawn * 100f:0.0} cm in ({h.Caves.Count} dents, {t.skullHoleN49} holes in the skull)");
            return true;
        }
        catch (Exception e)
        {
            if (caveErrors++ < 2) Plugin.L.LogWarning($"Sanguine: caving a head in: {(caveErrors == 1 ? e.ToString() : e.Message)}");
            else { cavesBroken = true; Plugin.L.LogWarning("Sanguine: heads don't cave in (it failed)"); }
            return false;
        }
    }

    // all of them into the game's table, and that onto his skin
    private static void ShowCaves(HumanoidTissue t, int chain, HeadState h)
    {
        foreach (var c in h.Caves) LayCave(t, chain, c);
        t.pulpDirty = true;
        t.pressVer54++;
        t.UploadSink();
        t.packed = false;
        t.Version++;
        t.Upload();
        t.Show();
    }

    private static void LayCave(HumanoidTissue t, int chain, Cave c)
    {
        var a = t.pressShare;
        if (a == null)
        {
            var like = t.sinkShare;
            if (like == null) return;
            t.pressShare = a = new Il2CppStructArray<float>(like.Length);
        }
        if (c.Jaw) { LayJaw(t, chain, c, a); return; }      // (91: his jaw torn loose, FlowCore.Jaw.cs)
        var floors = t.floors;
        int lo = Math.Max(0, (int)((c.Rest.y - c.High) / SinkRow) - 1), hi = Math.Min(SinkRows - 1, (int)((c.Rest.y + c.High) / SinkRow) + 1);
        for (int row = lo; row <= hi; row++)
        {
            float y = (row + 0.5f) * SinkRow;
            int region = HumanoidTissue.RegionOf(chain, y), at = chain * 5 + region;
            if (c.Skin && chain == 0 && region == 4) continue;      // (a wound high on his chest: not his head; on a limb that is the hand or the foot)
            float least = floors != null && at < floors.Length ? ((Vector4)floors[at]).x : 0f;
            for (int way = 0; way < SinkWays; way++)
            {
                float th = (way + 0.5f) / SinkWays * 6.2831853f - MathF.PI, off = th - c.Theta;
                off -= 6.2831853f * MathF.Round(off / 6.2831853f);
                if (MathF.Abs(off) > 1.5f) continue;
                float r = t.CoreTo(chain, y, th), u = off * r / c.Wide, v = (y - c.Rest.y) / c.High, far = MathF.Sqrt(u * u + v * v);
                if (far >= 1f || !(r > 0.02f)) continue;
                // flat in the middle, steep round it, and not quite even: broken bone lies under it
                float x = Math.Clamp((far - 0.2f) / 0.8f, 0f, 1f), rough = MathF.Sin(row * 12.9898f + way * 78.233f + c.Seed) * 43758.547f;
                float d = c.Deep * (1f - x * x * (3f - 2f * x)) * (0.86f + 0.28f * (rough - MathF.Floor(rough)));
                d = Math.Min(d, Math.Max(0f, r * 0.98f - least));
                float shell = Math.Max(r - SinkShell, least), d1 = Math.Min(d, r - shell), d2 = Math.Min(d - d1, shell - least);
                int i = ((chain * SinkRows + row) * SinkWays + way) * 2;
                if (i + 1 >= a.Length) continue;
                float all1 = r * r - shell * shell, all2 = shell * shell - least * least;
                float s1 = all1 > 1e-8f ? (r * r - (r - d1) * (r - d1)) / all1 : 0f, s2 = d2 > 0f && all2 > 1e-8f ? (shell * shell - (shell - d2) * (shell - d2)) / all2 : 0f;
                if (a[i] < s1) a[i] = Math.Clamp(s1, 0f, 1f);
                if (a[i + 1] < s2) a[i + 1] = Math.Clamp(s2, 0f, 1f);
            }
        }
        // the skull open under it
        if (c.Skin || c.Deep < 0.007f) return;
        var holes = t.skullHoles49;
        if (holes == null) return;
        // (one is full open over ~2/3 of its radius, and 6 cm is the widest the game takes: a wide dent has one to either side too)
        float want = Math.Clamp(Math.Max(c.Wide, c.High) * 1.25f, 0.03f, 0.06f);
        bool three = c.Wide > 0.050f;
        c.Holes.Clear();
        Vector2 ax = HumanoidTissue.AxisXZ(chain, c.Rest.y);
        float out1 = MathF.Sqrt((c.Rest.x - ax.x) * (c.Rest.x - ax.x) + (c.Rest.z - ax.y) * (c.Rest.z - ax.y)), turn = three ? (c.Wide - 0.020f) / Math.Max(out1, 0.05f) : 0f;
        for (int k = 0; k < (three ? 3 : 1); k++)
        {
            float th = c.Theta + (k == 0 ? 0f : k == 1 ? turn : -turn);
            c.Holes.Add(new Vector4(ax.x + MathF.Cos(th) * out1, c.Rest.y, ax.y + MathF.Sin(th) * out1, want));
        }
        SkullHoles(t, c);
    }

    // a cave's holes (c.Holes) into the game's own list of where his skull is open
    private static void SkullHoles(HumanoidTissue t, Cave c)
    {
        var holes = t.skullHoles49;
        if (holes == null) return;
        int n = Math.Min(t.skullHoleN49, holes.Length);
        foreach (var w in c.Holes)
        {
            // (the same spot's older one grows; else a new one while the game has room for it)
            int at = -1;
            for (int i = 0; i < n && at < 0; i++) if ((Xyz(holes[i]) - Xyz(w)).magnitude < 0.012f) at = i;
            if (at < 0)
            {
                if (n >= holes.Length) break;
                at = n++;
            }
            else if (((Vector4)holes[at]).w >= w.w) continue;
            holes[at] = new UnityEngine.Vector4(w.x, w.y, w.z, w.w);
        }
        t.skullHoleN49 = n;
    }

    private static Vector3 Xyz(Vector4 q) => new Vector3(q.x, q.y, q.z);

    // How wide a hole in the skull is for the brain to get out by: not those made here (the skin over them is whole),
    // and less of one a shot has since widened.
    private float OpenFor(int id, Vector4 hole)
    {
        if (!headStates.TryGetValue(id, out var h)) return hole.w;
        foreach (var c in h.Caves)
        {
            foreach (var w in c.Holes)
            {
                float off = (Xyz(hole) - Xyz(w)).magnitude;
                if (off < 0.001f && hole.w < w.w + 1e-4f) return 0f;
                if (off < 0.03f) return Math.Min(hole.w, 0.03f + Math.Max(0f, hole.w - w.w));
            }
        }
        return hole.w;
    }

    // dented in, but nowhere really open
    // (105) his head torn off whole at the neck (FlowCore.Spine.cs): the brain stays in it, however open the blast left his skull
    // (owner: "when his head pops off, his brain falls out. It should stay in")
    internal static bool BrainKeptIn(int id)
    {
        var me = self;
        if (me == null || !me.headStates.TryGetValue(id, out var h)) return false;
        if (h.SpineOff) return true;
        // (106: his jaw torn loose and his head not broken open: the gap is under his skull, the skull holes it took are no way out
        // for the brain; a shotgun's own holes there counted. Owner: "if his jaw comes off, his brain shouldnt come out")
        if (h.Done == 0) foreach (var c in h.Caves) if (c.Jaw) return true;
        // (107) his head whole but for holes of ours: the game's skull holes under them (13 cm after one rifle round) aren't a way out. Only a
        // hole blown out 9 cm and more lets it out. Owner: "his brain appears to fall out with every headshot wound that isnt a pistol, smg,
        // or lever action rifle"
        if (h.Done == 0 && !h.Off && !h.Hinged && h.Caves.Count == 0 && me.HeadHolesOn)
        {
            bool any = false, wide = false;
            foreach (var o in me.opens)
            {
                if (!o.HeadHole || o.Id != id || o.Rim == null) continue;
                any = true;
                if (o.MadeBlown && o.Mean >= 0.045f) wide = true;
            }
            if (any && !wide) return true;
        }
        return false;
    }
    internal static int brainsKeptInSinceLog;

    internal static bool OnlyCavedIn(RagdollBody b)
    {
        var me = self;
        if (me == null || !me.headStates.TryGetValue(b.Id, out var h) || h.Done > 0 || h.Caves.Count == 0) return false;
        // (our own gore lies over it, whole but for its split: nothing falls out of that, though the game's blows opened his skull too)
        foreach (var o in me.opens) if (o.Kind == 6 && o.Id == b.Id && o.Body == b.Pointer && o.Rim != null) return true;
        var t = HumanoidTissue.Of(b);
        if (t == null) return false;
        for (int i = 0, n = Math.Min(t.skullHoleN49, 64); i < n; i++) if (me.OpenFor(b.Id, t.SkullHoleAt49(i)) > 0.035f) return false;
        return true;
    }

    // everything pressed into his head or blown off it is as it was: how many spots
    private static int FlattenHead(HumanoidTissue t, HitZone head, int chain)
    {
        int n = 0, first = -1;
        var a = t.pressShare;
        var g = t.mapGone;
        for (int row = 0; row < SinkRows; row++) if (HumanoidTissue.RegionOf(chain, (row + 0.5f) * SinkRow) == 4) { first = row; break; }
        if (first < 0) return 0;
        for (int i = (chain * SinkRows + Math.Max(0, first - 1)) * SinkWays * 2, end = (chain + 1) * SinkRows * SinkWays * 2; i < end; i++)
        {
            if (a != null && i < a.Length && a[i] > 0f) { a[i] = 0f; n++; }
            if (g != null && i < g.Length && g[i] > 0f) { g[i] = 0f; n++; }
        }
        var presses = t.presses;
        for (int i = 0; presses != null && i < presses.Length; i++)
        {
            var p = presses[i];
            if (!p.On || p.Part != head.Index) continue;
            p.On = false;
            p.Depth = 0f;
            presses[i] = p;
            n++;
        }
        return n;
    }

    // The game lays its own dents anew now and then (a press near, its holes worked out again): they go in again.
    private void KeepCaves(float now)
    {
        if (cavesBroken || (now < cavesLookedAt && now > cavesLookedAt - 2f)) return;
        cavesLookedAt = now + 0.5f;
        foreach (var b in bodies)
        {
            if (cavedIn.Count == 0) break;
            if (b == null || b.WasCollected) continue;
            var t = HumanoidTissue.Of(b);
            var head = b.Head;
            if (t == null || head == null || !cavedIn.TryGetValue(t.Pointer, out int whose)) continue;
            int chain = HumanoidTissue.ChainOf(head), n = t.skullHoleN49;
            HeadState h = null;
            if (whose != b.Id || !headStates.TryGetValue(b.Id, out h) || h.Caves.Count == 0)
            {
                // somebody new in the same body, or nothing left of it: the skin as it was
                cavedIn.Remove(t.Pointer);
                if (whose != b.Id && FlattenHead(t, head, chain) > 0) { t.pulpDirty = true; t.pressVer54++; t.UploadSink(); t.Show(); }
                continue;
            }
            var a = t.pressShare;
            var holes = t.skullHoles49;
            bool lost = a == null, reset = true;
            foreach (var c in h.Caves)
            {
                int way = (int)((c.Theta + MathF.PI) / 6.2831853f * SinkWays) & (SinkWays - 1), i = ((chain * SinkRows + Math.Clamp((int)(c.Rest.y / SinkRow), 0, SinkRows - 1)) * SinkWays + way) * 2;
                bool flat = a == null || (i < a.Length && a[i] <= 0f);
                bool open = c.Holes.Count == 0;
                for (int k = 0; !open && holes != null && k < Math.Min(n, holes.Length); k++) open = (Xyz(holes[k]) - c.Rest).magnitude < 0.035f;
                lost |= flat || (!open && n < 8);
                reset &= flat && !(open && c.Holes.Count > 0);
            }
            // (dents and holes gone together: the game made him whole again)
            if (reset) { h.Caves.Clear(); h.Crushed = 0; h.Hurt = 0f; h.Jaw = h.JawHung = false; h.JawHurt = 0f; h.JawCave = null; cavedIn.Remove(t.Pointer); continue; }
            if (lost) ShowCaves(t, chain, h);
        }
    }

    // It gives way: crushed in first, not broken open (owner: "nearly every time the head is destroyed it should cave in,
    // especially with the sledgehammer, deeply deform inwards"). A blow crushes it in up to four times (nearly always the
    // first three), a bullet or a shotgun blast twice; only then does it break open.
    private bool CavesInstead(HeadState h, bool blow, bool burst = false, bool pellets = false)
    {
        int most = blow ? 7 : 3;                             // (88: was 4 / 2: his face goes right in first)
        if (CaveK <= 0f || cavesBroken || h.Crushed >= most || h.Done > 0) return false;
        // (a shotgun close up mostly still blows it apart: owner: "caving in happens too commonly with the shotguns")
        float chance = blow ? (h.Crushed < 3 ? 0.97f : 0.60f) : pellets ? (h.Crushed == 0 ? 0.28f : 0.12f) : h.Crushed == 0 ? (burst ? 0.75f : 0.85f) : h.Crushed == 1 ? 0.55f : 0.40f;
        if (Rand() > Math.Min(chance * Math.Min(CaveK, 2f), 0.99f)) return false;
        h.Crushed++;
        h.Hurt = Math.Min(0.35f + 0.13f * h.Crushed, 0.85f);
        return true;
    }

    // crushed in deep: blood bursts out of it, a duller crunch, and his brain is hurt through
    private void CrushLook(RagdollBody b, int id, Vector3 at, Vector3 outward, float now)
    {
        HeadBlood(at, outward, 0.9f, 34, now);
        if (ShotNow(b, now)) GoreSound(GoreMix.Kind.Blast, at, 0.95f, 1.1f);
        else GoreSound(GoreMix.Kind.Cave, at, 1.1f, 0.95f);
        NoteBleeding(at);
        if (MouthAt(b, out Vector3 mouth, out Vector3 f, now)) HeadBlood(mouth + f * 0.01f, Unit(f + Vector3.up * -0.4f), 0.5f, 10, now);
        // (owner: more bits of flesh when it gets crushed): scalp, meat and bits of skull burst out of it, some still on
        // strings, and shreds left hanging out of the dent
        var head = b.Head != null ? b.Head.transform : null;
        if (head == null) return;
        HangFlesh(head, at - outward * 0.006f, outward, 4 + rng.Next(3), 0.03f, now);
        if (Settings.Gore(Settings.FleshChunks) <= 0f) return;
        int bits = 3 + rng.Next(4);
        for (int i = 0; i < bits; i++)
        {
            var p = at + RandomDir() * 0.015f;
            byte kind = i == 0 ? (byte)2 : i == 1 && Rand() < 0.5f ? (byte)1 : (byte)0;
            var c = Throw(p, Unit(outward + RandomDir() * 0.7f + Vector3.up * 0.4f) * (0.6f + 1.2f * Rand()), 0.005f + 0.010f * Rand(), kind, b.Pointer, id, now);
            if (kind != 2 && Rand() < 0.5f) TetherChunk(head, p, c, now);
        }
    }

    private string CaveStatus()
    {
        int gore = 0;
        foreach (var o in opens) if (o.Kind == 6 && o.Rim != null) gore++;
        string s = cavesBroken ? "heads can't cave in" : $"heads caved in {cavesSinceLog} (crushed {cavesDeepSinceLog}, deepest {caveDeepest * 100f:0.0} cm, drawn {caveDrawn * 100f:0.0}; split with our own gore {gore} now, made {caveGoreMadeSinceLog}, {cavesWaitedSinceLog - cavesLateSinceLog} of {cavesWaitedSinceLog} in the frame of the blow (that frame waited at most {waitedMost:0} ms; gashes made anew without waiting {gashNotWaitedSinceLog}); the game's own head wounds for those blows made small {headQuietSinceLog})";
        caveGoreMadeSinceLog = 0; headQuietSinceLog = 0; cavesWaitedSinceLog = cavesLateSinceLog = gashNotWaitedSinceLog = 0;
        waitedMost = 0f;
        cavesSinceLog = cavesDeepSinceLog = 0;
        caveDeepest = caveDrawn = 0f;
        return s;
    }

    // ================================================================ our own gore over it (FleshOpen.Cave.cs)
    // Owner: "the caving in seems to work, but it uses the base game's gore, so we should have our own for it, his face
    // should sort of split". Made by the same code as flesh torn open (an OpenWound of Kind 6, shown as a TornRim): his skin
    // as ours over the game's dent, split in cracks, the cracks holes with torn scalp, broken skull and what is under it.
    // Made anew each time it goes in farther; gone when his head breaks open.
    private int caveGoreErrors, caveGoreLogs, caveGoreMadeSinceLog;

    private void CaveGore(RagdollBody b, int id, HitZone head, int chain, Cave c, bool blunt, float now)
    {
        if (c.Skin || c.Jaw || pitMat == null || tornMat == null || tornBroken || opensBroken || c.Deep < 0.008f) return;
        // (one for the whole head, round its deepest dent: one each, made anew in turn as the others changed his head, lay
        // over one another and flickered. 93: his jaw's gap is a wound of its own beside it (it took this one over, and the
        // caves' gore went: owner); each draws only its own side of his face, FleshOpen.Theirs)
        OpenWound o = null;
        foreach (var q in opens) if (q.Kind == 6 && q.Id == id && q.Body == b.Pointer && !q.IsJaw) { o = q; break; }
        if (o == null)
        {
            float s = c.Seed * 0.618034f;
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = head.Index, Chain = chain, Zone = head, Rest = c.Rest, Seed = 0.05f + 0.9f * (s - MathF.Floor(s)), Kind = 6, Caved = c });
        }
        else if (o.Caved != c && (o.Caved == null || c.Deep > o.Caved.Deep + 0.01f || !HeadOf(id).Caves.Contains(o.Caved))) { o.Caved = c; o.Rest = c.Rest; }
        // (the jaw's gap made anew too: it may reach over to here)
        foreach (var q in opens) if (q.IsJaw && q.Id == id && q.Body == b.Pointer && q.Rim != null && !q.Rim.Split) q.DueAt = Math.Min(q.DueAt, now + 0.15f);
        o.Blunt |= blunt;
        o.Why = o.Blunt ? "blows" : "bullets";
        o.Hits++;
        o.LastAt = now;
        o.Score = 1f;
        o.Total = c.Deep * 100f;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
        o.Looks = 0;
    }

    // still a dent in a head that holds
    // (88: or split in two and hanging open, nothing broken off it since: SplitCaves)
    private bool CaveStands(OpenWound o) => o.Caved != null && headStates.TryGetValue(o.Id, out var h) && (h.Done == 0 || HingedOnly(h) || h.SpineOff) && h.Caves.Contains(o.Caved);
    private static bool HingedOnly(HeadState h) => h.Hinged && !h.Off && h.Done == (int)HeadBreak.Blown;

    // ================================================================ (88) caved in, then split in two
    // The split runs through the gore of its caves: what lies on the side that stays is kept on it, the rest goes onto the half
    // that hangs open (a copy of it, put on that half's bone where it was in the moment of the cut). Neither is made anew after.
    private int cavesSplitSinceLog, cavesSplitHalvesSinceLog;
    private void SplitCaves(HeadJob j, Rigidbody stay, Rigidbody piece, Vector3 cp, Vector3 cn)
    {
        if (!headStates.TryGetValue(j.Id, out var h)) return;
        h.SplitT = stay.transform;
        h.SplitP = h.SplitT.InverseTransformPoint(cp);
        h.SplitN = h.SplitT.InverseTransformDirection(cn);
        h.SplitPiece = piece.transform;
        foreach (var o in opens)
            if ((o.Kind == 6 || ((o.HeadHole || (o.Gash && o.Zone != null && !o.Zone.WasCollected && o.Zone.Region == BodyRegion.Head)) && o.Work == null)) && o.Id == j.Id && o.Body == j.B.Pointer && o.Rim != null && !o.Rim.Split) { CutCave(o.Rim, h); if (o.HeadHole) holesSplitSinceLog++; }      // (130: a shot's hole too)
    }

    private void CutCave(TornRim r, HeadState h)
    {
        if (r.Split || r.Bone == null || h.SplitT == null || h.SplitT.WasCollected) return;
        r.Split = true;
        Vector3 wp = h.SplitT.TransformPoint(h.SplitP), wn = h.SplitT.TransformDirection(h.SplitN);
        Vector3 P = r.Bone.InverseTransformPoint(wp), N = Unit((Vector3)r.Bone.InverseTransformDirection(wn));
        bool Beyond(Vector3 p) => Dot(p - P, N) > 0.003f;
        bool Here(Vector3 p) => Dot(p - P, N) < -0.003f;
        // (the half that hangs: what lies past the split, first, from the whole of it)
        if (h.SplitPiece != null && !h.SplitPiece.WasCollected)
        {
            try { if (CaveHalf(r, h.SplitPiece, Here, p => Dot(p - P, N) < 0.025f)) cavesSplitHalvesSinceLog++; }
            catch (Exception e) { if (tornErrors++ < 4) Plugin.L.LogWarning($"Sanguine: caved-in gore on the half of his head that hangs: {e.Message}"); }
        }
        int left = KeepTris(r.Mesh, r.Part, Beyond);
        if (left >= 0) r.Triangles = left;
        // (94: and its lids near the split: past them the pit is cut open, and the flat meat each lid draws behind itself, where no wall
        //  of the pit is, stood in the open split as large pink and grey shapes (owner: "a weird shape on the ends of split open heads"))
        KeepTris(r.PitMesh, r.PitPart, Beyond, p => Dot(p - P, N) > -0.025f);
        KeepTris(r.GuardMesh, r.GuardPart, Beyond);
        r.Tips.RemoveAll(Beyond);
        r.EdgeAt = null; r.FloorAt = null;                   // (drips from its tips: the edge's places may lie on the other half)
        cavesSplitSinceLog++;
        if (Settings.DebugLog.Value && openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {r.Id}'s {(r.Gash ? "cut head" : r.Caved ? "caved-in head" : "head with a shot's hole of ours")} split in two: its gore cut along the split ({left / 3} triangles left on '{r.Bone.name}', the rest onto '{h.SplitPiece?.name}')");
    }

    // the triangles of `part` with no corner `gone`, into its mesh (and its list); how many indices are left (-1: none there)
    private static int KeepTris(Mesh mesh, TornHead.Part part, Func<Vector3, bool> gone, Func<Vector3, bool> lidGone = null)
    {
        if (mesh == null || part == null || mesh.WasCollected) return -1;
        var all = part.T;
        var past = new bool[part.P.Count];
        for (int k = 0; k < past.Length; k++) past[k] = gone(part.P[k]) || (lidGone != null && part.Uv[k].x > 8.5f && lidGone(part.P[k]));
        var left = new List<int>(all.Count);
        for (int k = 0; k + 2 < all.Count; k += 3) if (!past[all[k]] && !past[all[k + 1]] && !past[all[k + 2]]) { left.Add(all[k]); left.Add(all[k + 1]); left.Add(all[k + 2]); }
        if (left.Count != all.Count) { mesh.triangles = left.ToArray(); all.Clear(); all.AddRange(left); }
        return left.Count;
    }

    // a part (in the space of a bone) put into another's space by m, only its triangles with no corner `gone`
    private static TornHead.Part MovedPart(TornHead.Part s, Pose3 m, Func<Vector3, bool> gone, Func<Vector3, bool> lidGone = null)
    {
        var d = new TornHead.Part { Bends = s.Bends, Bend = s.Bend, Bare = s.Bare };
        int n = s.P.Count;
        var past = new bool[n];
        for (int i = 0; i < n; i++)
        {
            past[i] = gone(s.P[i]) || (lidGone != null && s.Uv[i].x > 8.5f && lidGone(s.P[i]));
            d.P.Add(m.Point(s.P[i]));
            d.N.Add(m.Way(s.N[i]));
            d.Shut.Add(m.Way(s.Shut[i]));
            d.Uv.Add(s.Uv[i]); d.Uv2.Add(s.Uv2[i]); d.Sk.Add(s.Sk[i]); d.H.Add(s.H[i]); d.W.Add(s.W[i]);
        }
        for (int k = 0; k + 2 < s.T.Count; k += 3) if (!past[s.T[k]] && !past[s.T[k + 1]] && !past[s.T[k + 2]]) { d.T.Add(s.T[k]); d.T.Add(s.T[k + 1]); d.T.Add(s.T[k + 2]); }
        foreach (var q in s.Tips) if (!gone(q)) d.Tips.Add(m.Point(q));
        return d;
    }

    private bool CaveHalf(TornRim r, Transform to, Func<Vector3, bool> here, Func<Vector3, bool> lidNear = null)
    {
        var m = new Pose3(to.worldToLocalMatrix * r.Bone.localToWorldMatrix);
        var part = MovedPart(r.Part, m, here);
        if (part.T.Count < 90) return false;
        var c = new TornRim
        {
            Wound = true, Caved = r.Caved, Exit = r.Exit, Gash = r.Gash, Clean = r.Clean, Split = true, Copy = true, Zone = r.Zone, Of = r.Of, Bone = to, Bind = r.Bind, Body = r.Body, Id = r.Id,
            At = m.Point(r.At), Out = Unit(m.Way(r.Out)), Way = Unit(m.Way(r.Way)), Seed = r.Seed, Born = r.Born, Skin = r.Skin,
            Down = Unit((Vector3)to.InverseTransformDirection(Vector3.down)), Soak = r.Soak, Deep = r.Deep, Wide = r.Wide,
            Film = r.Film, FilmAsked = r.FilmAsked, Blood = r.Blood, BloodAt = r.BloodAt
        };
        for (int i = 0; i < r.SpotCount; i++) { var s = r.Spots[i]; var p = m.Point(new Vector3(s.x, s.y, s.z)); c.Spots[i] = new Vector4(p.x, p.y, p.z, s.w); }
        c.SpotCount = r.SpotCount;
        MakeRim(c, part);
        if (r.PitPart != null)
        {
            var pit = MovedPart(r.PitPart, m, here, lidNear);
            if (pit.T.Count > 0) MakePit(c, pit);
        }
        if (part.Tips.Count == 0) c.Mid = m.Point(r.Mid);
        RimLook(c, 0f);
        return true;
    }

    private void BeginCave(OpenWound o, HumanoidTissue t, float now)
    {
        var c = o.Caved;
        if (c == null || !CaveStands(o)) return;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, c.Rest.y);
        o.ThFirst = o.Th0 = MathF.Atan2(c.Rest.z - ax.y, c.Rest.x - ax.x);
        o.Y0 = c.Rest.y;
        o.Rc = SkinRadius(t, o.Chain, new Vector3(ax.x + MathF.Cos(o.Th0) * 0.1f, o.Y0, ax.y + MathF.Sin(o.Th0) * 0.1f));
        if (!(o.Rc > 0.03f && o.Rc < 0.2f)) return;
        if (o.Rim == null) try { o.Alive = !o.B.Dead; } catch { o.Alive = false; }
        o.LookU = o.LookV = 0f;
        o.Edge = false;
        o.Hold = false;
        // (all his head's dents under it: as wide as they reach from this one)
        o.CavA = c.Wide; o.CavB = c.High; o.CavDeep = c.Deep;
        if (headStates.TryGetValue(o.Id, out var h))
            foreach (var q in h.Caves)
            {
                if (q == c || q.Skin || q.Jaw != c.Jaw) continue;      // (93: the jaw's gap and the caves are wounds of their own)
                Where(o, q.Rest, o.Th0, o.Y0, o.Rc, out float u, out float v);
                if (MathF.Abs(u) > 0.12f || MathF.Abs(v) > 0.12f) continue;
                o.CavA = Math.Max(o.CavA, MathF.Abs(u) + q.Wide * 0.85f);
                o.CavB = Math.Max(o.CavB, MathF.Abs(v) + q.High * 0.85f);
                o.CavDeep = Math.Max(o.CavDeep, q.Deep);
            }
        o.CavA = Math.Min(o.CavA, 0.14f); o.CavB = Math.Min(o.CavB, 0.145f);      // (88: was 0.115 / 0.12)
        if (c.Jaw) o.CavB = Math.Max(o.CavB, c.High * 1.6f + 0.01f);         // (91: the gap goes on down to the bottom of his head)
        // (wide enough that the end of the game's dent is on it, wherever that is: our skin goes on past it)
        o.Hv = Math.Clamp(Math.Max(o.CavA, o.CavB) * 1.55f + 0.03f, 0.07f, 0.24f);
        QuietUnder(o, t);
        if (Lattice(o)) LookInto(o, now);
    }

    // the game's own cuts and shots under our skin there, whatever made them: all but nothing (their gore stood out round it)
    private void QuietUnder(OpenWound o, HumanoidTissue t)
    {
        if (crushBroken) return;
        var items = GameWounds.Of(t);
        if (!items.There) return;
        int n = items.Count;
        Crushed c = null;
        for (int i = 0; i < n; i++)
        {
            var q = items[i];
            if (q.Part != o.Part || !(q.Radius > 0.0035f && q.Radius < 0.4f)) continue;
            Vector3 rest = q.Rest;
            Where(o, rest, o.Th0, o.Y0, o.Rc, out float u, out float v);
            u /= o.CavA * 1.15f + 0.01f; v /= o.CavB * 1.15f + 0.01f;
            if (u * u + v * v > 1f) continue;
            c ??= CrushedOf(o.B, o.Id, t);
            bool has = false;
            foreach (var p in c.Quiet) if ((p - rest).sqrMagnitude < 4e-6f) { has = true; break; }
            if (has || c.Quiet.Count >= 80) continue;
            c.Quiet.Add(rest); c.QuietR.Add(0.003f);
            headQuietSinceLog++;
        }
        if (c != null) Requiet(t, c);
    }

    // how far in the game draws his skin there: on his head the skull's own reckoning (it holds his skin out but where it has holes)
    private static float DrawnFor(OpenWound o, HumanoidTissue t, Vector3 p)
    {
        if (o.Kind != 6 || HumanoidTissue.RegionOf(o.Chain, p.y) != 4) return t.DrawnAtRest60(o.Chain, p);
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, p.y);
        float core = t.CoreTo(o.Chain, p.y, MathF.Atan2(p.z - ax.y, p.x - ax.x));
        float d = core > 0.02f && core < 0.2f ? t.SkullDepth51b(p, core, false) : float.NaN;
        return float.IsFinite(d) ? d : t.DrawnAtRest60(o.Chain, p);
    }

    private void CaveGoreMade(OpenWound o, FleshOpen f, OpenMade m, bool again, string with, float now)
    {
        caveGoreMadeSinceLog++;
        if (!Settings.DebugLog.Value || caveGoreLogs++ >= 60) return;
        Plugin.L.LogInfo($"Sanguine: body {o.Id}'s caved-in head {(again ? "split farther" : "split")} (by {o.Why}): our own skin over the game's dent {f.CaveDeep * 100f:0.0} cm deep, {f.CaveA * 200f:0} x {f.CaveB * 200f:0} cm, reaching {f.CaveReach * 200f:0} cm across (on a lattice {o.Hu * 200f:0} x {o.Hv * 200f:0} cm, looked at {o.Looks + 1}x{(f.CaveCut > 0.06f ? $", the dent still past its edge in {f.CaveCut * 100f:0}% of ways" : "")}); split up his face {f.SplitLong * 100f:0.0} cm long, the bone gaping {f.SplitGape * 100f:0.0} cm, his skin peeled back {f.SplitPeel * 100f:0.0} cm each side ({f.CaveFlaps} rows of flaps), {f.CaveCracks - 1} more cracks, down to {f.Floor * 100f:0.0} cm; {m.Part.P.Count} + {m.Pit.P.Count} points, {m.Part.T.Count / 3} + {m.Pit.T.Count / 3} triangles, his skin known {f.Seen * 100f:0}%, {(with.Length > 0 ? "bends with " + with : "on one bone")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after");
    }}
