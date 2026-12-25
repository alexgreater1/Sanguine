using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (139) The slaughterhouse's meat grinder (owner: "maybe we could add a grinder?"). Laid out by the editor in the back hall: a hopper
/// ("Grinder min" / "Grinder max" = the space inside it), its throat ("Grinder throat": up = up, the auger under it) and the nozzle the
/// mince comes out of ("Grinder nozzle": forward = out).
/// (140) Owner: "it completely erases the limb rather than grinding it up after a moment, and very little mince comes out from the front. It
/// also does seem to be unable to grind his torso", "it has no special sound". Now the throat is open 16 cm down (the editor's own boxes round
/// it): what is pulled in goes end first and sinks into the black there; every bite (0.45 s) the part in the throat is cut across just below
/// the throat's mouth by the game's blade (Chop, its own pieces too, so a part goes on being cut: the log had "+0 shoved about" for every
/// second bite) and only what is below the cut is taken in. A small stub left goes in whole. Nothing goes in whole that sticks out of it.
/// What goes in comes out of the die as mince: strings of it pushed out and breaking off, lumps falling into the tray, and blood, as much as went
/// in (by its weight). Its own sounds (HazardSound.Grind / GrindBite: the motor and auger, each bite forced through), no gore squish.
/// </summary>
internal sealed partial class FlowCore
{
    private Transform grThroat, grNozzle;
    private Vector3 grMin, grMax;
    private bool grOk;
    private readonly HashSet<IntPtr> grEaten = new();
    private readonly Dictionary<IntPtr, float> grBiteAt = new(), grStuckSince = new();
    private readonly Dictionary<IntPtr, int> grFails = new();
    private float grBusyUntil = -9f, grMinceAt, grHumAt, grStrandAt;
    private float grQueue;                                  // lumps of mince still to come out
    private IntPtr grQueueBody; private int grQueueId;
    private readonly List<FleshBit> grMince = new();
    private readonly List<(Tail T, float Drop)> grStrings = new();
    private int grBitesSL, grEndsSL, grCutsSL, grEatenSL, grEatenAll, grMinceSL, grPulledSL, grStringsSL, grWholeSL, grLogs;
    private float grKgSL;

    private const float GrThroatHalf = 0.21f, GrThroatDeep = 0.16f;
    private const int GrMinceKept = 90;

    private void SetupGrinder(Transform min, Transform max, Transform throat, Transform nozzle)
    {
        grOk = false; grEaten.Clear(); grBiteAt.Clear(); grStuckSince.Clear(); grFails.Clear(); grQueue = 0f; grMince.Clear(); grStrings.Clear();
        grThroat = throat; grNozzle = nozzle;
        if (min == null || max == null || throat == null || nozzle == null) return;
        Vector3 a = (Vector3)min.position, b = (Vector3)max.position;
        grMin = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        grMax = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        grOk = true;
    }

    private string GrinderHow => grOk ? $"grinder {(grMax.x - grMin.x):0.0} x {(grMax.z - grMin.z):0.0} m" : "grinder MISSING";

    private bool InHopper(Vector3 p) =>
        p.x > grMin.x - 0.1f && p.x < grMax.x + 0.1f && p.z > grMin.z - 0.1f && p.z < grMax.z + 0.1f && p.y > grMin.y - 0.35f && p.y < grMax.y + 0.25f;

    private static bool InThroat(Vector3 p, Vector3 th) =>
        MathF.Abs(p.x - th.x) < GrThroatHalf + 0.03f && MathF.Abs(p.z - th.z) < GrThroatHalf + 0.03f && p.y < th.y + 0.05f && p.y > th.y - GrThroatDeep - 0.08f;

    private void StepGrinder(float dt, float now)
    {
        if (!grOk || grThroat == null || grThroat.WasCollected) return;
        Vector3 th = (Vector3)grThroat.position, deep = th + new Vector3(0f, -GrThroatDeep, 0f);
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || ((Vector3)ch.transform.position - th).magnitude > 3f) continue;
            var parts = b.Parts;
            if (parts == null) continue;
            // in the hopper: pulled down and in, the part nearest the throat end first into it
            Rigidbody bite = null; HitZone biteZ = null; Vector3 biteE = default; float lowest = float.MaxValue;
            Rigidbody lead = null; Vector3 leadE = default; float leadD = 0.55f;
            bool any = false;
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Pull(z, z.Body, z.Shape);
                int k = 0;
                for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Pull(z, q.Body, q.Shape);
            }
            void Pull(HitZone z, Rigidbody rb, Collider sh)
            {
                if (rb == null || sh == null || grEaten.Contains(rb.Pointer)) return;
                Vector3 c = (Vector3)rb.worldCenterOfMass;
                var e = (Vector3)sh.ClosestPoint(deep);           // its end nearest the auger
                bool inHop = InHopper(c), inTh = InThroat(e, th);
                if (!inHop && !inTh) return;
                any = true;
                Vector3 to = th - c;
                var side = new Vector3(to.x, 0f, to.z);
                var acc = side * 9f + new Vector3(0f, inTh ? -9f : -5f, 0f) + RandomDir() * 1.5f - (Vector3)rb.linearVelocity * 1.2f;
                Drive(rb, acc * 1.6f, dt);                    // (146: by time; as a force a frame it came out 1.6 x as strong at 144 fps, which is how it was tuned)
                rb.WakeUp();
                float d = (e - deep).magnitude;
                if (d < leadD) { leadD = d; lead = rb; leadE = e; }
                if (inTh && e.y < lowest) { lowest = e.y; bite = rb; biteZ = z; biteE = e; }
            }
            // (the one nearest it is turned to go in end first: pulled at its end)
            if (lead != null)
            {
                var way = deep - leadE;
                float wm = way.magnitude;
                if (wm > 0.01f) lead.AddForceAtPosition(way * (1f / wm) * (lead.mass * 7f * 1.6f * dt), leadE, ForceMode.Impulse);
            }
            if (any) grPulledSL++;
            if (bite == null) { grStuckSince.Remove(b.Pointer); continue; }
            if (grBiteAt.TryGetValue(b.Pointer, out float due) && now < due) continue;
            // how far it is in below the throat's mouth: bite once it is in, or when it has stuck at the mouth a while
            float sunk = th.y - biteE.y;
            if (!grStuckSince.TryGetValue(b.Pointer, out float stuck)) { stuck = now; grStuckSince[b.Pointer] = now; }
            if (sunk < 0.045f && now - stuck < 1.2f) continue;
            grStuckSince[b.Pointer] = now;
            var region = biteZ.Region;
            bool trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis;
            grBiteAt[b.Pointer] = now + (trunk ? 0.6f : 0.45f);
            Bite(b, biteZ, bite, biteE, sunk, th, trunk, now);
        }
        StepGrinderOut(now, th);
    }

    // one bite: the part in the throat cut across just under the mouth, what is below taken in; a small stub in whole
    private void Bite(RagdollBody b, HitZone z, Rigidbody rb, Vector3 e, float sunk, Vector3 th, bool trunk, float now)
    {
        grBitesSL++;
        grBusyUntil = now + 2.5f;
        int id = 0; try { id = b.Id; } catch { }
        bool isPiece = z.Body == null || z.Body.Pointer != rb.Pointer;
        var sh = isPiece ? FindShape(z, rb) : z.Shape;
        var c = (Vector3)rb.worldCenterOfMass;
        var n = c - e;
        float reach = n.magnitude;                 // from its end in the throat to its middle
        n = reach > 1e-3f ? n * (1f / reach) : Vector3.up;
        if (n.y < 0.2f) n = Unit(n + Vector3.up * (0.2f - n.y));   // (lying across the mouth: the cut still across the throat)
        float size = 0.3f;
        try { var bc = sh?.bounds; if (bc.HasValue) { var ex = bc.Value.extents; size = 2f * Math.Max(ex.x, Math.Max(ex.y, ex.z)); } } catch { }
        // the slice: what is below the mouth (a little under it, so the cut face stays in the black), at least 4 cm
        float slice = Math.Clamp(sunk - 0.012f, 0.04f, trunk ? 0.13f : 0.10f);
        string how;
        float kg = 0f;
        // (142) his head: broken open our way (torn rims, his brain in bits), farther with each bite and at last down to his jaw;
        // the game's flat cut through it showed its own cut face (owner: "our gore doesnt show up when hes grinded")
        if (!isPiece && region(z) == BodyRegion.Head && HeadsK > 0f && GrindHead(b, id, e, n, slice, now, out how, out bool broke))
        {
            if (broke) kg += 0.9f;
        }
        else if (reach < slice * 0.5f + 0.03f || size < slice + 0.045f)
        {
            kg += Swallow(b, rb);
            grWholeSL++;
            how = $"what was left of it ({size * 100f:0} cm) taken in";
        }
        else
        {
            string words = "";
            var p = e + n * slice;
            var move = Unit(Cross(n, RandomDir()) + new Vector3(0.001f, 0f, 0f));
            float half = trunk ? 0.34f : region(z) == BodyRegion.Head ? 0.2f : 0.16f;
            int made = Chop(b, rb, p, n, move, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, rb, p, n, move, half, false, true, ref words, half, true);
            // (141) cut ends of ours, as the band saw's: without them the game's flat faces, its skin collars and its insides showed on
            // what stuck up out of the throat between bites (owner: "the shapes from earlier appear, and the base games cuts and gore show up")
            int taken = 0;
            if (made > 0)
            {
                ownChopAt = -9f;
                sawCutBody = b.Pointer; sawCutAt = now;
                grEndsSL++;
                grCutsSL++;
                grFails.Remove(rb.Pointer);
                // what is now on the end's side of the cut goes in: the part itself if the game kept the end on it, or its new piece
                void Take(Rigidbody q)
                {
                    if (q == null || grEaten.Contains(q.Pointer)) return;
                    var qc = (Vector3)q.worldCenterOfMass;
                    if (Dot(qc - p, n) < 0f && new Vector3(qc.x - th.x, 0f, qc.z - th.z).magnitude < 0.45f) { kg += Swallow(b, q); taken++; }
                }
                Take(z.Body);
                int k = 0;
                for (var q = z.Piece; q != null && k < 24; q = q.Next, k++) Take(q.Body);
            }
            else
            {
                // the game wouldn't cut it there: once it has failed a few times, a small one well in goes in whole; else shoved and tried again
                grFails.TryGetValue(rb.Pointer, out int f);
                grFails[rb.Pointer] = ++f;
                if (f >= 3 && size < 0.26f && sunk > 0.05f) { kg += Swallow(b, rb); taken++; grWholeSL++; grFails.Remove(rb.Pointer); }
                else rb.AddForce(RandomDir() * 1.6f + new Vector3(0f, -1.2f, 0f), ForceMode.VelocityChange);
            }
            how = made > 0 ? $"cut across {slice * 100f:0} cm from its end ({words}), {taken} piece(s) below it taken in" : taken > 0 ? $"not cut by the game ({words}) after 3 tries: in whole" : $"not cut by the game ({words}): shoved about";
        }
        // blood welling up out of the throat, a bite forced through
        if (kg > 0f)
        {
            grKgSL += kg;
            grQueue = Math.Min(grQueue + Math.Clamp(kg * 7f, 4f, 45f), 160f);
            grQueueBody = b.Pointer; grQueueId = id;
        }
        var up = Vector3.up;
        HeadBlood(th + up * 0.06f, Unit(up + RandomDir() * 0.6f), 0.45f + 0.4f * Math.Min(1f, kg), (int)(14 + 18 * Math.Min(1f, kg)), now);
        NoteBleeding(th);
        HazSound(HazardSound.GrindBite, th, 0.55f, 16f, 0.9f + 0.2f * Rand());
        if (Settings.Gore(Settings.FleshChunks) > 0f && Rand() < 0.6f)
            for (int i = 0; i < 2; i++)
            {
                var bit = Throw(th + up * 0.08f + RandomDir() * 0.03f, (up * (0.9f + 1.2f * Rand()) + RandomDir() * 0.7f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.004f + 0.006f * Rand(), i == 1 && Rand() < 0.5f ? (byte)2 : (byte)0, b.Pointer, id, now);
                if (bit != null) bit.Quiet = true;
            }
        if (Settings.DebugLog.Value && grLogs++ < 40)
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(isPiece ? " (a piece of it)" : "")} INTO THE GRINDER ({size * 100f:0} cm, {sunk * 100f:0} cm into the throat): {how}{(kg > 0f ? $"; {kg:0.0} kg of him to come out as mince" : "")}");

        static BodyRegion region(HitZone hz) { try { return hz.Region; } catch { return BodyRegion.Chest; } }
    }

    // (142) a bite on his head goes through the head-breaking code (FlowCore.Heads.cs BreakHead): first broken open where it is in
    // the throat, then what stands of it broken off farther, then down to his jaw. false: left to the usual cut (only his jaw's slice left)
    private int grHeadsSL;
    private bool GrindHead(RagdollBody b, int id, Vector3 e, Vector3 n, float slice, float now, out string how, out bool broke, string why = "the grinder")
    {
        how = null; broke = false;
        foreach (var j in headJobs) if (j.Id == id) { how = "his head still breaking from the last bite: waits"; return true; }
        var h = HeadOf(id);
        if (h.Off) return false;
        int before = h.Done;
        // (n points out of the throat; what goes is on the other side)
        BreakHead(b, id, before > 0 ? HeadBreak.Burst : HeadBreak.Blown, e + n * slice, n * -1f, Vector3.up, 1.0f, why, now);
        foreach (var j in headJobs) if (j.Id == id) broke = true;
        if (!broke && before > 0)
        {
            // (nothing of it stands any more for another break: down to his jaw)
            BreakHead(b, id, HeadBreak.Burst, e + n * slice, n * -1f, Vector3.up, 1.0f, why, now, null, true);
            foreach (var j in headJobs) if (j.Id == id) broke = true;
        }
        if (!broke) return false;
        grHeadsSL++;
        how = h.Off ? "what was left of his head broken off down to his jaw" : before > 0 ? "what stood of his head broken off farther" : $"his head broken open where it is in {(why == "the grinder" ? "the throat" : why)}";
        return true;
    }

    // mince out of the die while there is any: strings of it pushed out that break off into the tray, lumps, blood; the motor runs
    private void StepGrinderOut(float now, Vector3 th)
    {
        for (int i = grStrings.Count - 1; i >= 0; i--)
        {
            var (t, drop) = grStrings[i];
            if (now < drop) continue;
            grStrings.RemoveAt(i);
            if (t == null || t.Until < now) continue;
            // it breaks off: falls as lumps where it hung
            if (Settings.Gore(Settings.FleshChunks) > 0f)
                for (int q = 2; q < TailPts; q += 2) Mince(t.P[q], new Vector3((Rand() - 0.5f) * 0.2f, -0.2f, (Rand() - 0.5f) * 0.2f), 0.007f + 0.006f * Rand(), now);
            t.Until = now - 1f;
        }
        bool busy = now < grBusyUntil || grQueue > 0.5f;
        if (busy && now >= grHumAt) { grHumAt = now + 1.95f; HazSound(HazardSound.Grind, th, 0.3f, 16f, 0.97f + 0.06f * Rand()); }
        if (grQueue <= 0f || grNozzle == null || grNozzle.WasCollected) return;
        Vector3 np = (Vector3)grNozzle.position, nf = Unit((Vector3)grNozzle.forward);
        var ri = Unit(Cross(Vector3.up, nf));
        var nu = Cross(nf, ri);
        // strings pushed out of the die's holes
        if (now >= grStrandAt && StrandK > 0f)
        {
            grStrandAt = now + 0.18f + 0.3f * Rand();
            float a = 6.2832f * Rand(), o = 0.11f * MathF.Sqrt(Rand());
            var at = np + nf * 0.006f + ri * (MathF.Cos(a) * o) + nu * (MathF.Sin(a) * o);
            var t = HangTag(grNozzle, at, nf, now);
            if (t != null)
            {
                t.Rest = 0.05f + 0.11f * Rand();
                t.Len = 0.008f;
                t.R = 0.0022f + 0.0012f * Rand();
                t.Pale = 0.35f + 0.3f * Rand();
                t.Lump = Rand() < 0.4f ? 0.003f + 0.003f * Rand() : 0f;
                t.HoldUntil = now + 0.45f + 0.4f * Rand();
                t.Until = now + 6f;
                grStrings.Add((t, now + 0.9f + 1.8f * Rand()));
                grStringsSL++;
                grQueue -= 0.6f;
            }
        }
        // lumps and blood
        if (now >= grMinceAt)
        {
            grMinceAt = now + 0.09f + 0.08f * Rand();
            int k = 1 + (grQueue > 30f ? 1 : 0) + (Rand() < 0.3f ? 1 : 0);
            for (int i = 0; i < k && grQueue > 0f; i++)
            {
                float a = 6.2832f * Rand(), o = 0.1f * MathF.Sqrt(Rand());
                var at = np + nf * 0.03f + ri * (MathF.Cos(a) * o) + nu * (MathF.Sin(a) * o);
                var v = (nf * (0.25f + 0.35f * Rand()) + RandomDir() * 0.1f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f);
                if (Settings.Gore(Settings.FleshChunks) > 0f) Mince(at, v, 0.009f + 0.014f * Rand(), now);
                grQueue -= 1f;
            }
            if (Rand() < 0.6f) HeadBlood(np + nf * 0.02f, Unit(nf + new Vector3(0f, -0.8f, 0f)), 0.3f, 4 + rng.Next(5), now);
        }
    }

    private void Mince(Vector3 at, Vector3 v, float size, float now)
    {
        var bit = Throw(at, v, size, Rand() < 0.08f ? (byte)2 : (byte)0, grQueueBody, grQueueId, now);
        if (bit == null) return;
        bit.Quiet = true;
        grMinceSL++;
        grMince.Add(bit);
        // (the oldest mince goes first, not the rest of the level's gore)
        while (grMince.Count > GrMinceKept)
        {
            var old = grMince[0];
            grMince.RemoveAt(0);
            int idx = chunks.IndexOf(old);
            if (idx >= 0) { PutAway(old); chunks.RemoveAt(idx); }
        }
    }

    private static Collider FindShape(HitZone z, Rigidbody rb)
    {
        int k = 0;
        for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) if (q.Body != null && q.Body.Pointer == rb.Pointer) return q.Shape;
        return null;
    }

    // taken in: shrunk inside the machine; its weight (kg) comes out as mince
    private float Swallow(RagdollBody b, Rigidbody rb)
    {
        if (rb == null || grEaten.Contains(rb.Pointer)) return 0f;
        float kg = 1f;
        try { kg = Math.Clamp(rb.mass, 0.2f, 20f); } catch { }
        grEaten.Add(rb.Pointer);
        if (grEaten.Count > 2000) grEaten.Clear();
        PutPieceAway(rb, grThroat, new Vector3(0f, -0.35f, 0f), b);
        grEatenSL++; grEatenAll++;
        return kg;
    }

    private string GrinderStatus() => $"grinder bites {grBitesSL} (cut across {grCutsSL}, pieces taken in {grEatenSL} ({grKgSL:0.0} kg), of them in whole {grWholeSL}, in all {grEatenAll}; cuts given ends of ours {grEndsSL}, bites on his head broken our way {grHeadsSL}; bodies pulled in {grPulledSL} frames, mince out {grMinceSL} lumps and {grStringsSL} strings, still to come {grQueue:0})";
    private void GrinderStatusReset() { grBitesSL = grEndsSL = grHeadsSL = grCutsSL = grEatenSL = grMinceSL = grPulledSL = grStringsSL = grWholeSL = 0; grKgSL = 0f; }
}
