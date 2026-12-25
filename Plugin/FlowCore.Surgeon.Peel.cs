using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (168) The gripper peeling his skin back from a cut. Skin folded back over itself comes loose half as far as the hand goes: the line
/// it still hangs on at runs after the hand, bending as the hand turns, and all it has passed stays bare (owner: "if you turn it while
/// gripping, it removes the previously ripped part of skin in place for a straight line of ripped skin"). The flap reaches from that
/// line up into the jaws and goes with them each frame (TornRim.HeldAt); let go it falls back over his skin, rolled up where that part
/// of him ends ("it clips into his legs if you pull it far enough"). Where no more of his skin can come loose the hand is held back.
/// Taken hold of again, it goes on from there.
/// (169) Any number of strips, all of them in one wound where they meet (OpenWound.Peels, FleshOpen.MakePulled), and the edge of what is
/// bared can be taken hold of as a cut can. Owner: "if you take it off on one side and then rip it off on the other, the gore resets".
/// </summary>
internal sealed partial class FlowCore
{
    private const float PeelMost = 0.42f;                    // how far it comes loose at most (m; 171: was 0.27)
    private const float PeelWidest = 0.20f;                  // (171) half as wide as a strip can be: as wide as the cut it is pulled from is long
    // one strip of his skin pulled loose, as its wound knows it
    private sealed class PeelStrip
    {
        public readonly List<Vector3> Way = new();           // along where it has come loose, from the cut on (rest space); where it hangs on is the last
        public float Half, Free, Seed;                       // half as wide as it is; how much of it is loose
        public Vector3 Dir, Jaws;                            // the way it went last, where the jaws hold it (the world: the table doesn't move)
        public bool Held;
        // (171) torn off him: only what it bared is left; in the player's own hand (FlowCore.Skin.cs), and where that is; how the flap lay last
        public bool Off, ByHand; public Vector3 JawNow; public readonly FleshOpen.LaidBox Laid = new();
    }
    // .. the one in the gripper's jaws
    private sealed class Peel
    {
        public OpenWound O; public HitZone Z; public int Chain;
        public PeelStrip S = new();
        public Vector3 Front, Dir, Said;                     // where it still hangs on (the world, y his skin there), the way that went last; where the jaws were when it was last made
        public float Free, Half, Next, MadeFree;             // how much of it is loose
        public readonly List<Vector3> Way = new();
        public bool Held, Stuck;
        // (171) the cut (or the edge of what is bared) it was taken hold of at, until it is known which way it is pulled; from the middle of the strip to the hand; how long it has been pulled at in vain
        public List<Vector3> Edge; public bool Bare; public Vector3 Aside; public float Strain;
    }
    private Peel mhPeel;
    private int peelsAgainSL, peelsEdgeSL, peelsStuckSL, strokesTrimmedSL;
    private float pulledLongest;
    // where the gripper's jaws hold something, while they hold his skin
    private Vector3? JawsAt => mhPeel != null && mhPeel.Held ? new Vector3(sgW.x, sgW.y - SgLen[2] + 0.004f, sgW.z) : null;

    // his skin there, on the part it was on last or the next one of the same chain (his chest goes on into his belly)
    private bool PeelSkin(HumanoidTissue t, Peel p, Vector3 at, out Vector3 r)
    {
        if (SkinUnder(t, p.Z, at, out r)) return true;
        foreach (var (z, _, _, piece) in mhParts)
            if (!piece && z != null && z.Pointer != p.Z.Pointer && HumanoidTissue.ChainOf(z) == p.Chain && RegionOf(z) != BodyRegion.Head && SkinUnder(t, z, at, out r)) { p.Z = z; return true; }
        return false;
    }

    // (171) where it is held now, by whichever hand has it
    private Vector3? HeldNow(TornRim r) => r.HeldBy == null ? JawsAt : !r.HeldBy.Held ? null : r.HeldBy.ByHand ? r.HeldBy.JawNow : JawsAt;
    // the gripper's jaws while they hold a piece of his skin (mode 5)
    private Vector3? JawsOut => mhMode == 5 ? new Vector3(sgW.x, sgW.y - SgLen[2] + 0.004f, sgW.z) : null;

    private Peel PeelFrom(HitZone z, Vector3 at, float half, List<Vector3> edge = null, bool bare = false)
    {
        if (!PeelOn || Settings.Gore(Settings.FleshTearing) <= 0f) return null;
        if (tornStates.TryGetValue((tbId, z.Index), out var ts) && ts.Done > 0) return null;
        var t = HumanoidTissue.Of(tbMan);
        if (t == null) return null;
        var p = new Peel { Z = z, Chain = HumanoidTissue.ChainOf(z), Front = at, Half = half, Held = true, Edge = edge, Bare = bare };
        if (!PeelSkin(t, p, at, out var r)) return null;
        p.S.Seed = 0.05f + 0.9f * Rand();
        p.Way.Add(r);
        return p;
    }

    // the hand is there (the world, y ignored): what comes loose, and the hand held back where nothing does
    private void PeelPull(Peel p, ref Vector3 hand, float now)
    {
        var t = HumanoidTissue.Of(tbMan);
        if (t == null) return;
        if (p.Edge != null && !PeelWide(t, p, ref hand)) return;
        hand -= p.Aside;
        var d = hand - p.Front; d.y = 0f;
        float dist = d.magnitude;
        p.Stuck = false;
        if (dist > p.Free + 1e-4f)
        {
            var dir = d / dist;
            float e = (dist - p.Free) * 0.5f;
            // (over what is loose already nothing more comes off)
            if (p.Free > 0.025f && Dot(dir, p.Dir) < -0.3f) e = 0f;
            for (int k = 0; k < 40 && e > 1e-4f; k++)
            {
                float step = Math.Min(e, 0.006f);
                p.Dir = p.Dir.magnitude < 0.5f ? dir : Unit(p.Dir + (dir - p.Dir) * (1f - MathF.Exp(-step / Math.Max(0.013f, p.Half * 0.6f))));
                var to = p.Front + p.Dir * step;
                if (p.Free + step > PeelMost || !PeelSkin(t, p, to, out var r) || (r - p.Way[^1]).magnitude > 0.03f || BaredBy(p, r)) { p.Stuck = true; break; }
                Vector3 w = HumanoidTissue.FromRest60(p.Z, r);
                p.Front = new Vector3(to.x, IsFiniteV(w) && MathF.Abs(w.y - to.y) < 0.03f ? w.y : to.y, to.z);
                p.Free += step; e -= step;
                if (p.Way.Count < 2 || (p.Way[^1] - p.Way[^2]).magnitude > 0.007f) p.Way.Add(r); else p.Way[^1] = r;
            }
            d = hand - p.Front; d.y = 0f; dist = d.magnitude;
            float may = p.Free + 0.004f;
            // (171) pulled at in vain for a while: it tears off
            if (mhMode == 1 && dist > may && p.Stuck && p.Free > 0.012f && (mhWant - mhP).magnitude > 0.018f) p.Strain += Time.deltaTime; else p.Strain = Math.Max(0f, p.Strain - Time.deltaTime);
            if (dist > may) { hand = new Vector3(p.Front.x, hand.y, p.Front.z) + d * (may / dist); if (p.Stuck) peelsStuckSL++; }
        }
        hand += p.Aside;
        if (p.Strain > 0.35f + 1.2f * p.Half && p.O != null && p.S.Laid.Now != null) { PeelOff(p, now); return; }
        if (p.Free < 0.010f || now < p.Next) return;
        // (made anew as more comes loose, or once the jaws have gone far from where they were then: in between the flap goes along with them)
        var jaws = JawsAt ?? p.Front;
        if (p.O != null && p.Free - p.MadeFree < 0.004f && (jaws - p.Said).magnitude < 0.018f) return;
        p.Next = now + 0.10f;
        PeelShow(p, now);
    }

    private void PeelShow(Peel p, float now)
    {
        var o = p.O;
        for (int k = 0; k < 6 && o != null && o.Into != null; k++) o = o.Into;
        if (o == null || !o.Pulled || o.Into != null || !opens.Contains(o))
        {
            // (beside where his skin was pulled off already: another strip of that wound)
            o = null;
            foreach (var q in opens) if (q.Pulled && q.Id == tbId && q.Body == tbMan.Pointer && q.Chain == p.Chain && q.Into == null && q.Rim != null && Covers(q, p.Way[0], 0.02f)) { o = q; break; }
            if (o == null) opens.Add(o = new OpenWound { B = tbMan, Body = tbMan.Pointer, Id = tbId, Part = p.Z.Index, Chain = p.Chain, Zone = p.Z, Rest = p.Way[^1], Seed = 0.05f + 0.9f * Rand(), Kind = 8, Surgical = true, Wide = 0.04f });
            mhPeelsSL++;
            HpSay($"body {tbId}'s skin taken hold of on his {p.Z.name}, {p.Half * 200f:0.0} cm wide{(o.Peels.Count > 0 ? $", beside {o.Peels.Count} strips pulled off him there" : "")}");
        }
        p.O = o;
        p.MadeFree = p.Free;
        pulledLongest = Math.Max(pulledLongest, p.Free);
        var s = p.S;
        s.Way.Clear(); s.Way.AddRange(p.Way);
        s.Half = p.Half; s.Free = p.Free; s.Dir = p.Dir; s.Held = p.Held;
        p.Said = s.Jaws = JawsAt ?? p.Front;
        if (!o.Peels.Contains(s)) o.Peels.Add(s);
        o.Places.Clear(); o.Places.Add((p.Way[^1], 20f));
        o.Cc = 40f; o.Total = 4f; o.Score = 2f; o.Hits++; o.LastAt = now; o.Why = "the surgeon"; o.Hard = 0.8f; o.Hold = true; o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.07f));
    }
    // (171) as wide as the cut is long, across the way it is pulled: known once the hand has gone a little way. Owner: "depending on how long
    // the cut is, it should pull that amount of skin (if its cut all the way, you could take his whole chest off, or if its just a little bit,
    // it'd be a little strip of skin)"
    private bool PeelWide(HumanoidTissue t, Peel p, ref Vector3 hand)
    {
        var d = hand - p.Front; d.y = 0f;
        float dist = d.magnitude;
        if (dist < 0.012f) return false;
        Vector3 dir = d / dist, ac = new(-dir.z, 0f, dir.x), grab = p.Front;
        float lo = 0f, hi = 0f;
        foreach (var q in p.Edge)
        {
            var e = q - grab; e.y = 0f;
            // (at the edge of what is bared: only the side of it that is pulled)
            if (p.Bare && (Dot(e, dir) < -0.045f || e.magnitude > 0.24f)) continue;
            float a = Dot(e, ac);
            lo = Math.Min(lo, a); hi = Math.Max(hi, a);
        }
        if (hi - lo > 2f * PeelWidest) { float m = Math.Clamp(0f, lo + PeelWidest, hi - PeelWidest); lo = m - PeelWidest; hi = m + PeelWidest; }
        float half = Math.Clamp((hi - lo) * 0.485f, 0.010f, PeelWidest), mid = (lo + hi) * 0.5f;
        // the middle of it, on the cut
        for (int k = 0; k < 4; k++, mid *= 0.5f)
        {
            float along = 0f; int n = 0;
            foreach (var q in p.Edge) { var e = q - grab; e.y = 0f; if (p.Bare && Dot(e, dir) < -0.045f) continue; if (MathF.Abs(Dot(e, ac) - mid) < Math.Max(0.012f, half * 0.35f)) { along += Dot(e, dir); n++; } }
            var at = grab + ac * mid + dir * (n > 0 ? Math.Clamp(along / n, -0.10f, 0.05f) : 0f);
            if (k == 3) at = grab;
            if (!PeelSkin(t, p, at, out var r)) continue;
            Vector3 w = HumanoidTissue.FromRest60(p.Z, r);
            if (IsFiniteV(w) && MathF.Abs(w.y - at.y) < 0.12f) at.y = w.y;
            p.Front = at; p.Aside = new Vector3(grab.x - at.x, 0f, grab.z - at.z);
            p.Way[0] = r;
            break;
        }
        p.Half = p.S.Half = half;
        p.Edge = null;
        HpSay($"the strip is {half * 200f:0.0} cm wide: {(p.Bare ? "the edge of what is bared" : "the cut")} is {(hi - lo) * 100f:0.0} cm across the way it is pulled");
        return true;
    }

    // it tears off in the gripper's jaws, which keep it
    private void PeelOff(Peel p, float now)
    {
        var o = Into(p.O);
        mhPeel = null;
        if (o == null) { mhMode = 0; return; }
        p.Held = false;
        var jaws = new Vector3(sgW.x, sgW.y - SgLen[2] + 0.004f, sgW.z);
        var piece = TearSkin(o, p.S, jaws, "the gripper", now);
        mhMode = 5;
        if (piece != null) TakePelt(piece, piece.S.End, now);
        SgNote("Torn off", 1.4f);
    }
    private void TakePelt(Pelt piece, Vector3 at, float now)
    {
        var g = new SkinGrip { By = 3, P = piece, Last = at };
        BeginSkinGrip(g, now);
        mhMode = 5;
    }
    // a piece of his skin lying there
    private bool TakePeltAt(Vector3 at, float now)
    {
        Pelt best = null; Vector3 where = default;
        float most = 0.045f;
        foreach (var p in pelts) foreach (var q in p.S.X) { var d = q - at; d.y *= 0.5f; float l = d.magnitude; if (l < most) { most = l; best = p; where = q; } }
        if (best == null) return false;
        TakePelt(best, where, now);
        return true;
    }

    private void PeelLetGo(float now)
    {
        var p = mhPeel;
        mhPeel = null;
        if (p == null) return;
        p.Held = p.S.Held = false;
        var o = p.O;
        for (int k = 0; k < 6 && o != null && o.Into != null; k++) o = o.Into;
        if (o == null || !opens.Contains(o)) return;
        if (p.Edge != null || p.Free < 0.010f || p.S.Off) return;
        PeelShow(p, now);
        p.O.DueAt = now;
        HpSay($"body {tbId}'s skin let go of on his {p.Z.name}: {p.Free * 100f:0} cm of it loose, {p.Way.Count} places along the way it went{(p.Stuck ? ", no more would come" : "")}");
    }
    // a flap that hangs there already, taken hold of again (at: the world)
    private Peel PeelAgain(Vector3 at)
    {
        float most = 0.040f;
        OpenWound best = null; PeelStrip strip = null;
        Vector3 front = default;
        var q = new Vector3(at.x, 0f, at.z);
        foreach (var o in opens)
        {
            if (!o.Pulled || o.Id != tbId || o.Body != tbMan.Pointer || o.Into != null || o.Zone == null || o.Zone.WasCollected) continue;
            foreach (var s in o.Peels)
            {
                if (s.Way.Count < 2 || s.Off || s.ByHand) continue;
                // (171: where it lies now; a wide one hung on as far as 20 cm off its middle)
                if (s.Laid.Now is { } lay && o.Rim != null && o.Rim.Bone != null && lay.Space == o.Rim.Bone.Pointer.ToInt64())
                {
                    var pose = new Pose3(o.Rim.Bone.localToWorldMatrix);
                    float near = 9f;
                    for (int i = 0; i < lay.X.Length; i++) { if (i % lay.FR < 3) continue; var w = pose.Point(lay.X[i]); near = Math.Min(near, (q - new Vector3(w.x, 0f, w.z)).sqrMagnitude); }
                    near = MathF.Sqrt(near);
                    if (near < Math.Min(most, 0.028f)) { Vector3 fw = HumanoidTissue.FromRest60(o.Zone, s.Way[^1]); if (IsFiniteV(fw)) { most = near; best = o; strip = s; front = fw; } }
                    continue;
                }
                Vector3 f = HumanoidTissue.FromRest60(o.Zone, s.Way[^1]), c = HumanoidTissue.FromRest60(o.Zone, s.Way[0]);
                if (!IsFiniteV(f)) continue;
                float d = ToSegment(q, new Vector3(f.x, 0f, f.z), new Vector3(f.x, 0f, f.z) + s.Dir * Math.Min(s.Free, 0.14f));
                // (nearer to where it came off first: the edge there is meant, not this flap)
                if (IsFiniteV(c) && s.Free > 0.02f && (q - new Vector3(c.x, 0f, c.z)).magnitude < d) continue;
                if (d < most || (d < s.Half && best == null)) { most = Math.Min(most, d); best = o; strip = s; front = f; }
            }
        }
        if (best == null) return null;
        var p = new Peel { O = best, S = strip, Z = best.Zone, Chain = best.Chain, Front = front, Dir = strip.Dir, Free = strip.Free, MadeFree = strip.Free, Half = strip.Half, Held = true };
        p.Way.AddRange(strip.Way);
        peelsAgainSL++;
        return p;
    }

    // is that place of his bared by another strip already? (from the cut on: not what lies behind it)
    private bool BaredBy(Peel p, Vector3 r)
    {
        foreach (var o in opens) if (o.Pulled && o.Id == tbId && o.Body == tbMan.Pointer && o.Chain == p.Chain && BaredBy(o, p.S, r)) return true;
        return false;
    }
    private static bool BaredBy(OpenWound o, PeelStrip but, Vector3 r)
    {
        foreach (var s in o.Peels)
        {
            if (s == but) continue;
            for (int i = 0; i + 1 < s.Way.Count; i++)
            {
                var d = s.Way[i + 1] - s.Way[i];
                float l2 = d.sqrMagnitude, k = l2 > 1e-10f ? Dot(r - s.Way[i], d) / l2 : 0f;
                if (k < 0f && i == 0) continue;
                if ((r - (s.Way[i] + d * Math.Clamp(k, 0f, 1f))).magnitude < s.Half * 0.55f) return true;
            }
        }
        return false;
    }

    // the edge of what is bared, near there: his skin can be taken hold of at it as at a cut (at: the world; how wide the strip beside it is)
    private bool BaredEdge(Vector3 rest, int chain, out Vector3 at, out float half, out List<Vector3> edge)
    {
        edge = null;
        at = default; half = 0.03f;
        float most = 0.026f;
        bool any = false;
        foreach (var o in opens)
        {
            if (!o.Pulled || o.Id != tbId || o.Body != tbMan.Pointer || o.Chain != chain || o.Into != null || o.Made == null || o.Zone == null || o.Zone.WasCollected) continue;
            Where(o, rest, o.MadeTh, o.MadeY, o.MadeRc, out float u, out float v);
            float d = o.Made.EdgeNear(u, v, out float eu, out float ev);
            if (d >= most) continue;
            Vector3 w = HumanoidTissue.FromRest60(o.Zone, PlaceOf(o, eu, ev));
            if (!IsFiniteV(w)) continue;
            most = d; at = w; any = true;
            float near = 9f;
            foreach (var s in o.Peels) foreach (var q in s.Way) { float l = (q - rest).magnitude; if (l < near) { near = l; half = Math.Clamp(s.Half, 0.018f, 0.055f); } }
            // (171: all of that edge: the strip will be as wide as the side of it that is pulled)
            edge ??= new List<Vector3>(); edge.Clear();
            for (int i = 0; i < FleshOpen.Around; i++) { o.Made.EdgePlace(i, out float pu, out float pv); Vector3 e = HumanoidTissue.FromRest60(o.Zone, PlaceOf(o, pu, pv)); if (IsFiniteV(e)) edge.Add(e); }
        }
        return any;
    }

    // (Lattice) its strips, as its shape takes them; the holes beside them, that stay as they are
    private void PeelShape(OpenWound o)
    {
        var f = o.Shape;
        o.PeelJawsAt = null; o.PeelHeld = null;
        f.Acid = o.Melts.Count > 0;
        f.Melts.Clear();
        foreach (var m in o.Melts) { Where(o, m.Rest, o.Th0, o.Y0, o.Rc, out float mu, out float mv); f.Melts.Add((mu, mv, m.R, m.Deep)); }
        foreach (var s in o.Peels)
        {
            if (s.Way.Count < 2) continue;
            var to = new FleshOpen.PullStrip { Half = s.Half, Seed = s.Seed, Held = s.Held, Off = s.Off, Laid = s.Laid };
            foreach (var q in s.Way) { Where(o, q, o.Th0, o.Y0, o.Rc, out float qu, out float qv); to.Way.Add((qu, qv)); }
            // (the way it went last, over ~2 cm)
            int i = to.Way.Count - 1;
            float back = 0f, x = 0f, y = 0f;
            while (i > 0 && back < 0.018f) { x = to.Way[i].U - to.Way[i - 1].U; y = to.Way[i].V - to.Way[i - 1].V; back += MathF.Sqrt(x * x + y * y); i--; }
            x = to.Way[^1].U - to.Way[i].U; y = to.Way[^1].V - to.Way[i].V;
            float l = MathF.Sqrt(x * x + y * y);
            if (!(l > 1e-4f)) continue;
            to.Pu = x / l; to.Pv = y / l;
            if (s.Held) { to.To = o.Bone.InverseTransformPoint(s.Jaws); o.PeelJawsAt = to.To; o.PeelHeld = s; }
            f.Pulls.Add(to);
        }
        foreach (var q in opens)
        {
            if (q == o || q.Id != o.Id || q.Body != o.Body || q.Chain != o.Chain || q.Into != null || q.Rim == null || q.Made == null || q.Gash || q.Pulled || q.Kind == 6) continue;
            float th = o.Th0 - q.MadeTh;
            th -= 6.2831853f * MathF.Round(th / 6.2831853f);
            f.Spare.Add((q.Made, -th * q.MadeRc, q.MadeRc / o.Rc, o.Y0 - q.MadeY));
        }
    }

    // a hole made over a line a hand cut: what of the line lies in it goes, the rest stays
    private bool TrimStrokes(OpenWound gash, OpenWound hole, float now)
    {
        if (hole.Made == null) return false;
        bool any = false;
        var left = new List<Stroke>();
        foreach (var s in gash.Strokes)
        {
            var run = new Stroke { Deep = s.Deep, Look = s.Look };
            int gone = 0, kept = 0;
            void End() { if (run.P.Count > 1 && run.Long() > 0.009f) left.Add(run); run = new Stroke { Deep = s.Deep, Look = s.Look }; }
            for (int i = 0; i < s.P.Count; i++)
            {
                int n = i == 0 ? 1 : Math.Max(1, (int)MathF.Ceiling((s.P[i] - s.P[i - 1]).magnitude / 0.004f));
                for (int k = 1; k <= n; k++)
                {
                    var p = i == 0 ? s.P[0] : Vector3.Lerp(s.P[i - 1], s.P[i], k / (float)n);
                    if (Covers(hole, p, 0.0035f)) { if (gone++ == 0 || run.P.Count > 0) End(); }
                    else { kept++; if (k == n || run.P.Count == 0) run.P.Add(p); }
                }
            }
            if (gone == 0) { left.Add(s); continue; }
            any = true;
            End();
        }
        if (!any) return false;
        strokesTrimmedSL++;
        gash.Strokes.Clear();
        gash.Strokes.AddRange(left);
        if (left.Count + gash.Cuts.Count == 0) { gash.Into = hole; hole.DueAt = Math.Min(hole.DueAt, now); return true; }
        gash.Hold = true; gash.Looks = 0;
        gash.DueAt = Math.Min(gash.DueAt, now);
        return true;
    }

    // what the gripper takes hold of at a cut: the nearest place on one, and the line of it round there
    private bool CutAt(Vector3 rest, int chain, out OpenWound gash, out float deep, out Vector3 a, out Vector3 b, out float len, out List<Vector3> edge)
    {
        edge = null;
        gash = null; deep = 0f; a = b = default; len = 0f;
        float most = 0.035f;
        Stroke best = null;
        int at = 0;
        foreach (var q in opens)
        {
            if (!q.Gash || q.Id != tbId || q.Body != tbMan.Pointer || q.Chain != chain || q.Into != null) continue;
            foreach (var c in q.Cuts) { float l = ToSegment(rest, c.A, c.B); if (l < most) { most = l; gash = q; best = null; deep = c.Deep; a = c.A; b = c.B; len = (b - a).magnitude; } }
            foreach (var s in q.Strokes) { if (s.P.Count < 2) continue; float l = ToStroke(s, rest, out int i); if (l < most) { most = l; gash = q; best = s; at = i; deep = StrokeDeep(q, s); } }
        }
        if (gash == null) return false;
        if (best != null)
        {
            // (up to 8 cm along it each way)
            int i0 = at, i1 = Math.Min(at + 1, best.P.Count - 1);
            for (float w = 0f; i0 > 0 && w < 0.08f; i0--) w += (best.P[i0] - best.P[i0 - 1]).magnitude;
            for (float w = 0f; i1 + 1 < best.P.Count && w < 0.08f; i1++) w += (best.P[i1 + 1] - best.P[i1]).magnitude;
            a = best.P[i0]; b = best.P[i1];
            len = best.Long();
        }
        // (171) all of that cut, and the ones that go on from its ends (the world)
        var rests = new List<Vector3>();
        if (best == null) for (int k = 0; k <= 8; k++) rests.Add(Vector3.Lerp(a, b, k / 8f));
        else
        {
            var left = new List<Stroke>(gash.Strokes); left.RemoveAll(s => s.P.Count < 2);
            left.Remove(best); rests.AddRange(best.P);
            for (bool more = true; more;)
            {
                more = false;
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    Vector3 e0 = left[i].P[0], e1 = left[i].P[^1];
                    bool meets = false;
                    foreach (var q in rests) if ((q - e0).sqrMagnitude < 0.0004f || (q - e1).sqrMagnitude < 0.0004f) { meets = true; break; }
                    if (!meets) continue;
                    rests.AddRange(left[i].P); left.RemoveAt(i); more = true;
                }
            }
        }
        edge = new List<Vector3>(rests.Count);
        foreach (var q in rests) { Vector3 w = HumanoidTissue.FromRest60(gash.Zone, q); if (IsFiniteV(w)) edge.Add(w); }
        return true;
    }

    private string PeelStatus()
    {
        string s = $"peeled skin: taken hold of again {peelsAgainSL}, at the edge of what was bared {peelsEdgeSL}, strips in one place at most {peelsMostSL} (places joined {peelsJoinedSL}), longest {pulledLongest * 100f:0} cm, held back where no more would come {peelsStuckSL} frames, cuts trimmed by holes over them {strokesTrimmedSL}; the game's wounds for our cuts left out {stabWoundsOurs}, its marks {stainsOurs} (hooks {StabWoundHook} and {StainHook} of 1)";
        peelsAgainSL = peelsStuckSL = strokesTrimmedSL = stainsOurs = stabWoundsOurs = peelsEdgeSL = peelsMostSL = peelsJoinedSL = 0; pulledLongest = 0f;
        return s;
    }
}