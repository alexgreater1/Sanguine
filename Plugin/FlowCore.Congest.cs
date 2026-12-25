using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood held in his head (128, owner's idea after the livor; setting BloodToHead, 0 = off; UpsideDownKills). A rope round his neck (the game's
/// Rope.All, an end with Neck set, its tension) or the game's own NeckSqueeze: above it his face goes dusky purple-red over ~30 s (the veins
/// shut, the arteries still fill it), then blue as his blood loses its oxygen (HumanoidInjuries.ArterialSaturation), pinpoint bleeds after a
/// minute or so. Held or hung upside down (his trunk pointing down, his pelvis not on a floor), the blood runs into his head over ~1 min (129),
/// deepest at the lowest; with UpsideDownKills he dies of it ~45 s after it is full. Every rope end on him leaves its mark: a furrow as wide
/// as the rope with the strands' twist in it, bruised at its edges, riding up under a noose's knot, deeper the harder he hung on it; it stays
/// after the rope is gone (fades over ~15 min). Drawn by the livor material (CarlFlowLivor.shader), posed every frame (he swings).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class RopeMark
    {
        public IntPtr End; public Transform T; public string Part;
        public Vector3 C, A, Knot; public float R, Hw, K, SeenAt; public bool Neck;
    }
    private readonly Dictionary<IntPtr, List<(RopeEnd e, float tension)>> ropesOn = new();
    private int congLogs, markLogs, invLogs, hangedNow, invNow, marksNow, invKilledSinceLog, ropeReadErrors;
    private float congMost, invMost, squeezeMost, tensionMost;

    private static float CongestK => Math.Clamp(Settings.Gore(Settings.BloodToHead), 0f, 2f);

    // every rope end that holds a body, by body
    private void ReadRopes()
    {
        foreach (var l in ropesOn.Values) l.Clear();
        if (CongestK <= 0f) return;
        try
        {
            var all = Rope.All;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var r = all[i];
                if (r == null || r.WasCollected) continue;
                float ten = 0f;
                try { ten = r.Tension; } catch { }
                if (!float.IsFinite(ten)) ten = 0f;
                RopeOn(r.A, ten);
                RopeOn(r.B, ten);
            }
        }
        catch (Exception e) { if (++ropeReadErrors <= 2) Plugin.L.LogWarning($"Sanguine: the game's ropes can't be read for rope marks: {e.Message}"); }
    }

    private void RopeOn(RopeEnd e, float tension)
    {
        if (e == null) return;
        RagdollBody c = null;
        try { if (e.Gone || e.Body == null) return; c = e.Carl; } catch { return; }
        if (c == null) return;
        if (!ropesOn.TryGetValue(c.Pointer, out var l)) ropesOn[c.Pointer] = l = new();
        l.Add((e, tension));
    }

    // One look (every 0.25 s) at a body for blood held in his head and the ropes on him. Makes l if something shows. Returns l.
    private Livor StepCongest(RagdollBody b, Livor l, bool alive, float dt, float now)
    {
        congestNow = now;
        float k = CongestK;
        if (k <= 0f)
        {
            if (l != null) { l.C = l.I = l.Y = l.P = 0f; l.Marks.Clear(); }
            pooledById.Remove(b.Id);
            return l;
        }
        HumanoidInjuries inj = null;
        try { inj = b.Injuries; } catch { }
        ropesOn.TryGetValue(b.Pointer, out var ends);

        // a rope round his neck, or the game's own squeeze on it
        float sq = 0f, ropeNeck = 0f, neckTension = 0f;
        try { if (inj != null) sq = inj.NeckSqueeze; } catch { }
        if (!float.IsFinite(sq)) sq = 0f;
        sq = Math.Clamp(sq, 0f, 1f);
        if (ends != null)
            foreach (var (e, ten) in ends)
            {
                bool neck = false;
                try { neck = e.Neck; } catch { }
                if (!neck) continue;
                neckTension = Math.Max(neckTension, ten);
                ropeNeck = Math.Max(ropeNeck, Math.Clamp(ten / 350f, 0f, 1f));
            }
        float load = Math.Max(sq, ropeNeck);
        squeezeMost = Math.Max(squeezeMost, sq);
        tensionMost = Math.Max(tensionMost, neckTension);

        // upside down: his trunk pointing down and his pelvis off the floor
        float inv = 0f, trunkDown = 0f;
        Vector3 head = default, pelvis = default;
        bool haveHead = HeadAndPelvis(b, out head, out pelvis);
        if (haveHead)
        {
            Vector3 d = head - pelvis;
            float len = d.magnitude;
            if (len > 0.05f)
            {
                trunkDown = -d.y / len;
                inv = Smooth(0.35f, 0.85f, trunkDown);
                if (inv > 0f && Physics.Raycast(pelvis + new Vector3(0f, 0.05f, 0f), UnityEngine.Vector3.down, out RaycastHit hit, 0.45f, SurfacesMask(), QueryTriggerInteraction.Ignore)
                    && pelvis.y - hit.point.y < 0.35f) inv = 0f;
            }
        }

        bool anything = load > 0.05f || inv > 0.05f || (ends != null && ends.Count > 0);
        if (l == null)
        {
            if (!anything || livors.Count >= LivorsMost) return null;
            l = new Livor { B = b, Ptr = b.Pointer, Id = b.Id, Seed = (b.Id * 0.6180339f) % 1f, SeenAt = now };
            livors[b.Pointer] = l;
        }

        // above the rope: dusky as it fills (~30 s at a full hang), slowly back once it lets go (alive)
        if (alive)
        {
            if (load > 0.05f) l.C = Math.Min(1f, l.C + dt * k * (0.2f + 0.8f * load) / 30f);
            else l.C = Math.Max(0f, l.C - dt / 150f);
        }
        // upside down: into his head over ~1 min (129, owner: 2.5 min took too long; still, once dead: it is only blood running down)
        if (inv > 0.05f) l.I = Math.Min(1f, l.I + dt * k * inv / 60f);
        else if (alive) l.I = Math.Max(0f, l.I - dt / 90f);
        // blue where his blood has no oxygen left in it, while it is held there
        float sat = 1f;
        try { if (inj != null) sat = inj.ArterialSaturation; } catch { }
        if (!float.IsFinite(sat)) sat = 1f;
        if (sat > 1.5f) sat /= 100f;
        float held = Math.Max(l.C, l.I);
        float blueWant = held > 0.05f ? Smooth(0.94f, 0.6f, sat) * Smooth(0.05f, 0.4f, held) : 0f;
        if (!alive) blueWant = Math.Max(blueWant, 0.8f * l.C);
        l.Y += (blueWant - l.Y) * Math.Min(1f, dt / 8f);
        // pinpoint bleeds, once it has been full a while
        l.P = Math.Min(1f, l.P + dt * k * Smooth(0.6f, 0.95f, held) / 90f);
        congMost = Math.Max(congMost, l.C);
        invMost = Math.Max(invMost, l.I);
        // (129) where his blood is, his wounds bleed: kept for the game's bleeding (EmitPrefix, BodyPutPrefix) by his id
        if (l.I > 0.02f && haveHead) pooledById[b.Id] = new Pooled { I = l.I, Head = head, Pelvis = pelvis, At = now };
        else pooledById.Remove(b.Id);
        if (load > 0.05f) hangedNow++;
        if (inv > 0.05f) invNow++;

        if (Settings.DebugLog.Value && congLogs < 10 && load > 0.05f && (l.C > 0.25f && !l.CongLogged))
        {
            congLogs++;
            l.CongLogged = true;
            Plugin.L.LogInfo($"Sanguine: body {b.Id} held by the neck ({(ropeNeck > 0f ? $"a rope, tension {neckTension:0}" : "no rope of the game's on it")}, the game's neck squeeze {sq:0.00}): his face congested {l.C * 100f:0}%, blood oxygen {sat:0.00}, blue {l.Y * 100f:0}%{(alive ? "" : ", dead")}");
        }
        if (Settings.DebugLog.Value && invLogs < 8 && inv > 0.05f && l.I > 0.25f && !l.InvLogged)
        {
            invLogs++;
            l.InvLogged = true;
            Plugin.L.LogInfo($"Sanguine: body {b.Id} upside down (his trunk {MathF.Asin(Math.Clamp(trunkDown, -1f, 1f)) * 57.3f:0} degrees below level): blood to his head {l.I * 100f:0}%");
        }

        // dying of it: ~45 s after it is full (129; was 2 minutes)
        if (alive && Settings.UpsideDownKills.Value && l.I >= 0.999f && inv > 0.5f)
        {
            l.InvFull += dt * k;
            if (l.InvFull > 45f)
            {
                try { if (!b.Dead) { b.Kill(); invKilledSinceLog++; Plugin.L.LogInfo($"Sanguine: body {b.Id} died hanging upside down (the blood in his head full for {l.InvFull / k:0} s)"); } } catch { }
                l.InvFull = 0f;
            }
        }
        else if (inv < 0.3f) l.InvFull = Math.Max(0f, l.InvFull - dt);

        StepMarks(b, l, ends, alive, dt, now, k);
        return l;
    }

    // (129) owner: upside down, with his blood pooled in his head, his lower body should bleed less and his head / neck wounds more.
    // Along his trunk from his head (0) to his pelvis (1) and on down his legs: wounds there bleed x(1 + 1.3 I) at his head and neck,
    // x(1 - 0.7 I) at his pelvis and legs (I = how full his head is), as the game's drops (more / fewer, bigger / smaller, faster) and its
    // Puts (BodyBlood.Put, the blood a wound lets out where it runs down him) say.
    private struct Pooled { public float I, At; public Vector3 Head, Pelvis; }
    private static readonly Dictionary<int, Pooled> pooledById = new();
    private static float congestNow;
    private static int pooledMore, pooledLess, pooledLeftOut, pooledAdded;
    private static float pooledMlIn, pooledMlOut;

    private static float PoolBleedK(int id, Vector3 p)
    {
        if (pooledById.Count == 0 || !pooledById.TryGetValue(id, out var q) || q.I < 0.02f || congestNow - q.At > 1.5f) return 1f;
        Vector3 ax = q.Pelvis - q.Head;
        float L2 = ax.sqrMagnitude;
        if (L2 < 0.01f) return 1f;
        float t = Vector3.Dot(p - q.Head, ax) / L2;
        float u = Smooth(0.25f, 1.05f, t);
        return (1f + 1.3f * q.I) * (1f - u) + (1f - 0.7f * q.I) * u;
    }

    /// For one of the game's wound drops (spurt or drip) of body source: false = left out; more = emit one more beside it.
    internal static bool PoolBleed(int source, UnityEngine.Vector3 at, ref float diameter, ref float volume, ref UnityEngine.Vector3 velocity, bool spurt, ref bool more)
    {
        float f = PoolBleedK(source, at);
        if (f == 1f) return true;
        if (f < 1f)
        {
            pooledLess++;
            if (rng.NextDouble() > 0.35f + 0.65f * f) { pooledLeftOut++; return false; }
            float d = MathF.Pow(f, 0.12f);
            diameter *= d; volume *= d * d * d;
            if (spurt) { float s = 0.6f + 0.4f * f; velocity.x *= s; velocity.y *= s; velocity.z *= s; }
            return true;
        }
        pooledMore++;
        float dd = 1f + 0.18f * (f - 1f);
        diameter *= dd; volume *= dd * dd * dd;
        if (spurt) { float s = 1f + 0.2f * (f - 1f); velocity.x *= s; velocity.y *= s; velocity.z *= s; }
        if (!more && rng.NextDouble() < Math.Min(1f, 0.75f * (f - 1f))) { more = true; pooledAdded++; }
        return true;
    }

    /// How much of a BodyBlood.Put is let out (x f).
    internal static float PoolBleedPut(BodyBlood bb, UnityEngine.Vector3 p, float ml)
    {
        if (pooledById.Count == 0) return ml;
        var body = bb.Body;
        if (body == null) return ml;
        float f = PoolBleedK(body.Id, p);
        if (f == 1f) return ml;
        pooledMlIn += ml; pooledMlOut += ml * f;
        return ml * f;
    }

    private bool HeadAndPelvis(RagdollBody b, out Vector3 head, out Vector3 pelvis)
    {
        head = pelvis = default;
        try
        {
            var p = b.Pelvis;
            var h = b.Head;
            if (p == null || h == null || h.Body == null) return false;
            pelvis = (Vector3)p.worldCenterOfMass;
            head = (Vector3)h.Body.worldCenterOfMass;
            return true;
        }
        catch { return false; }
    }

    // every rope end on him leaves its mark, deeper the harder it held; it stays once the rope is gone
    private void StepMarks(RagdollBody b, Livor l, List<(RopeEnd e, float tension)> ends, bool alive, float dt, float now, float k)
    {
        if (ends != null)
            foreach (var (e, ten) in ends)
            {
                RopeMark m = null;
                foreach (var x in l.Marks) if (x.End == e.Pointer) { m = x; break; }
                if (m == null)
                {
                    m = NewMark(b, e);
                    if (m == null) continue;
                    if (l.Marks.Count >= 4)
                    {
                        RopeMark weakest = null;
                        foreach (var x in l.Marks) if (weakest == null || x.K < weakest.K) weakest = x;
                        if (weakest.K > 0.3f) continue;
                        l.Marks.Remove(weakest);
                    }
                    l.Marks.Add(m);
                }
                m.SeenAt = now;
                float pull = Math.Clamp(ten / 300f, 0f, 1f);
                m.K = Math.Min(1f, m.K + dt * k * (0.02f + 0.25f * pull) * (m.Neck ? 1.5f : 1f));
            }
        for (int i = l.Marks.Count - 1; i >= 0; i--)
        {
            var m = l.Marks[i];
            if (m.T == null || m.T.WasCollected) { l.Marks.RemoveAt(i); continue; }
            if (now - m.SeenAt > 0.6f) m.K -= dt / 900f;
            if (m.K <= 0f) l.Marks.RemoveAt(i);
        }
        marksNow += l.Marks.Count;
    }

    private RopeMark NewMark(RagdollBody b, RopeEnd e)
    {
        try
        {
            var rb = e.Body;
            if (rb == null) return null;
            var tr = rb.transform;
            Vector3 world = (Vector3)e.World;
            Vector3 la = (Vector3)e.LoopAt, ax = (Vector3)e.LoopAxis;
            var ls = e.LoopSize;
            bool loop = ls.x > 0.005f;
            // its loop's middle and axis: given in the world or in its body's space (not known which: whichever lies by the end)
            Vector3 cW = world, aW = default;
            bool asWorld = true;
            if ((la - world).magnitude < 0.25f) cW = la;
            else
            {
                Vector3 p2 = (Vector3)tr.TransformPoint((UnityEngine.Vector3)la);
                if ((p2 - world).magnitude < 0.25f) { cW = p2; asWorld = false; }
            }
            if (loop && ax.magnitude > 0.5f) aW = Unit(asWorld ? ax : (Vector3)tr.TransformDirection((UnityEngine.Vector3)ax));
            float r = Math.Max(ls.x, ls.y);
            if (r > 0.14f) r *= 0.5f;                                   // (a diameter, then)
            r = loop ? Math.Clamp(r, 0.03f, 0.12f) : 0f;
            float hw = 0.008f;
            try { hw = Math.Clamp(RopeVisual.Radius * 1.25f, 0.004f, 0.016f); } catch { }
            Vector3 knot = default;
            bool neck = false;
            try { neck = e.Neck; } catch { }
            try
            {
                if (e.KnotSet && aW.sqrMagnitude > 0.25f)
                {
                    Vector3 kw = (Vector3)tr.TransformPoint((UnityEngine.Vector3)(Vector3)e.KnotLocal);
                    Vector3 kd = kw - cW;
                    kd -= aW * Dot(kd, aW);
                    if (kd.magnitude > 0.005f) knot = (Vector3)tr.InverseTransformDirection((UnityEngine.Vector3)Unit(kd));
                }
            }
            catch { }
            string part = "?";
            try { part = e.Zone != null ? e.Zone.name : rb.name; } catch { }
            var m = new RopeMark
            {
                End = e.Pointer, T = tr, Part = part, Neck = neck, R = r, Hw = hw,
                C = (Vector3)tr.InverseTransformPoint((UnityEngine.Vector3)cW),
                A = aW.sqrMagnitude > 0.25f ? (Vector3)tr.InverseTransformDirection((UnityEngine.Vector3)aW) : default,
                Knot = knot,
            };
            if (Settings.DebugLog.Value && markLogs < 8)
            {
                markLogs++;
                Plugin.L.LogInfo($"Sanguine: a rope on body {b.Id}'s {part}{(neck ? " (round his neck)" : "")}: {(loop ? $"a loop {r * 100f:0.0} cm round (its size {ls.x:0.000} {ls.y:0.000}, its middle given {(asWorld ? "in the world" : "in its body's space")}, {(la - world).magnitude * 100f:0.0} cm from the end as given)" : "no loop: a pressed spot")}, rope {hw * 200f:0.0} mm thick{(knot.sqrMagnitude > 0.25f ? ", a knot" : "")}: its mark to come");
            }
            return m;
        }
        catch { return null; }
    }

    // posed every frame (he swings): his head, the rope round his neck, the lowest point of him, the marks
    private void PoseTints()
    {
        if (CongestK <= 0f) return;
        foreach (var l in livors.Values)
        {
            if (l.Mat == null || l.B == null || l.B.WasCollected) continue;
            bool any = l.C > 0.003f || l.I > 0.003f || l.Marks.Count > 0;
            if (!any && !l.TintSet) continue;
            var mat = l.Mat;
            if (!any)
            {
                mat.SetVector(Id("_TintL"), default(UnityEngine.Vector4));
                mat.SetVector(Id("_TintN"), default(UnityEngine.Vector4));
                for (int i = 0; i < 4; i++) mat.SetVector(Id(LigK[i]), default(UnityEngine.Vector4));
                l.TintSet = false;
                continue;
            }
            l.TintSet = true;
            if (!HeadAndPelvis(l.B, out Vector3 head, out Vector3 pelvis)) continue;
            // the rope round his neck (its loop, turned towards his head), else between his chest and head
            Vector3 lig = default, toHead = default;
            bool found = false;
            foreach (var m in l.Marks)
            {
                if (!m.Neck || m.T == null) continue;
                lig = (Vector3)m.T.TransformPoint((UnityEngine.Vector3)m.C);
                toHead = m.A.sqrMagnitude > 0.25f ? Unit((Vector3)m.T.TransformDirection((UnityEngine.Vector3)m.A)) : Unit(head - lig);
                if (Dot(toHead, head - lig) < 0f) toHead = toHead * -1f;
                found = true;
                break;
            }
            if (!found)
            {
                Vector3 chest = pelvis;
                try { var cz = l.B.Chest; if (cz != null && cz.Body != null) chest = (Vector3)cz.Body.worldCenterOfMass; } catch { }
                toHead = Unit(head - chest);
                lig = head - toHead * 0.11f;
            }
            mat.SetVector(Id("_TintH"), new UnityEngine.Vector4(head.x, head.y, head.z, l.Y));
            mat.SetVector(Id("_TintL"), new UnityEngine.Vector4(lig.x, lig.y, lig.z, l.C * Math.Min(1f, CongestK)));
            mat.SetVector(Id("_TintN"), new UnityEngine.Vector4(toHead.x, toHead.y, toHead.z, l.I * Math.Min(1f, CongestK)));
            mat.SetVector(Id("_TintI"), new UnityEngine.Vector4(head.x, head.y - 0.12f, head.z, l.P));
            for (int i = 0; i < 4; i++)
            {
                if (i >= l.Marks.Count || l.Marks[i].T == null || l.Marks[i].T.WasCollected) { mat.SetVector(Id(LigK[i]), default(UnityEngine.Vector4)); continue; }
                var m = l.Marks[i];
                Vector3 c = (Vector3)m.T.TransformPoint((UnityEngine.Vector3)m.C);
                Vector3 a = m.A.sqrMagnitude > 0.25f ? Unit((Vector3)m.T.TransformDirection((UnityEngine.Vector3)m.A)) : default;
                Vector3 kn = m.Knot.sqrMagnitude > 0.25f ? Unit((Vector3)m.T.TransformDirection((UnityEngine.Vector3)m.Knot)) : default;
                mat.SetVector(Id(LigC[i]), new UnityEngine.Vector4(c.x, c.y, c.z, m.Hw));
                mat.SetVector(Id(LigA[i]), new UnityEngine.Vector4(a.x, a.y, a.z, m.R));
                mat.SetVector(Id(LigK[i]), new UnityEngine.Vector4(kn.x, kn.y, kn.z, Math.Clamp(m.K, 0f, 1f)));
            }
        }
    }
    private static readonly string[] LigC = { "_Lig0", "_Lig1", "_Lig2", "_Lig3" };
    private static readonly string[] LigA = { "_LigA0", "_LigA1", "_LigA2", "_LigA3" };
    private static readonly string[] LigK = { "_LigK0", "_LigK1", "_LigK2", "_LigK3" };

    private string CongestStatus()
    {
        string s = CongestK <= 0f ? "blood to the head off"
            : $"blood to the head: held by the neck {hangedNow / 20} (most congested {congMost * 100f:0}%, the game's neck squeeze at most {squeezeMost:0.00}, rope tension at most {tensionMost:0}), upside down {invNow / 20} (most {invMost * 100f:0}%, died of it {invKilledSinceLog}; his wounds bleeding by it: by his head harder {pooledMore} drops (one more beside them {pooledAdded}), lower down less {pooledLess} (left out {pooledLeftOut}), let out down him {pooledMlIn:0.#} ml -> {pooledMlOut:0.#} ml), rope marks {marksNow / 20}";
        hangedNow = invNow = marksNow = invKilledSinceLog = 0;
        pooledMore = pooledLess = pooledLeftOut = pooledAdded = 0; pooledMlIn = pooledMlOut = 0f;
        congMost = invMost = squeezeMost = tensionMost = 0f;
        return s;
    }
}
