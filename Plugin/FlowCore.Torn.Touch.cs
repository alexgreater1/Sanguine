using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Torn heads among the rest of the world (0.6.4, owner's test):
///  - blood gets on them: what the game has on the skin goes on over ours (its skin map, SkinBlood.texture), they soak
///    through while they bleed or lie in blood, and wounds near them leave spots that run;
///  - they lie on floors and walls instead of reaching into them (planes found by rays, the shader flattens them there);
///  - nothing of the part put away is drawn any more: the game pushes its wounds' dents into the skin after that part
///    was shrunk, so a wedge as big as the wound stood out of the speck, in the middle of the open skull.
/// </summary>
internal sealed partial class FlowCore
{
    private int stripLogs, smoothLogs, strippedSinceLog, smoothedSinceLog, touchErrors, marksMended;
    private static float markFixAt = -9f;
    private static int gameFails;

    // ================================================================ what is left of the blown-off part

    // out of the game's cut mesh with it (again whenever the game has built that anew)
    private void StripGone(Gone g)
    {
        if (g.B == null || g.B.WasCollected || g.Looks > 400) return;
        try
        {
            var cb = HumanoidCut.Of(g.B);
            var smr = cb?.CutSmr;
            var mesh = smr != null ? smr.sharedMesh : null;
            if (mesh == null) return;
            int subs = mesh.subMeshCount;
            long Sig() { long s = mesh.Pointer.ToInt64() * 31 + mesh.vertexCount * 7919L; for (int k = 0; k < subs; k++) s = s * 33 + mesh.GetIndexCount(k); return s; }
            if (Sig() == g.Sig) return;
            g.Looks++;
            var lost = new HashSet<int>();
            foreach (var q in goneParts) if (q.B != null && !q.B.WasCollected && q.B.Pointer == g.B.Pointer && q.Rb != null && !q.Rb.WasCollected) { int bone = cb.BoneOf(q.Rb); if (bone >= 0) lost.Add(bone); }
            var weights = mesh.boneWeights;
            var his = new bool[weights.Length];
            for (int i = 0; i < his.Length; i++)
            {
                var w = weights[i];
                his[i] = (lost.Contains(w.boneIndex0) ? w.weight0 : 0f) + (lost.Contains(w.boneIndex1) ? w.weight1 : 0f) + (lost.Contains(w.boneIndex2) ? w.weight2 : 0f) + (lost.Contains(w.boneIndex3) ? w.weight3 : 0f) > 0.3f;
            }
            int cut = 0, across = 0, all = 0;
            for (int s = 0; s < subs; s++)
            {
                var t = mesh.GetTriangles(s);
                var left = new List<int>(t.Length);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], of = (his[a] ? 1 : 0) + (his[b] ? 1 : 0) + (his[c] ? 1 : 0);
                    all++;
                    if (of == 0) { left.Add(a); left.Add(b); left.Add(c); continue; }
                    cut++;
                    if (of < 3) across++;
                }
                if (left.Count < t.Length) mesh.SetTriangles((Il2CppStructArray<int>)left.ToArray(), s);
            }
            long sig = Sig();
            foreach (var q in goneParts) if (q.B != null && q.B.Pointer == g.B.Pointer) q.Sig = sig;
            if (cut == 0) return;
            strippedSinceLog += cut;
            if (Settings.DebugLog.Value && stripLogs++ < 40)
                Plugin.L.LogInfo($"Sanguine: body {g.B.Id}: the blown-off part taken out of the game's cut mesh ({cut} of {all} triangles, {across} of them stretched to what stays)");
        }
        catch (Exception e) { g.Looks = 9999; if (touchErrors++ < 3) Plugin.L.LogWarning($"Sanguine: taking a blown-off part out of the game's mesh: {e.Message}"); }
    }

    // What dents a broken head's skin near the break: our own torn skin stands there now, and the dents went on past it,
    // into the open skull, down to the middle of the head ("the crater"). Four things do, all kept by the game: wounds
    // (Craters), holes in the skull (skullHoles49: only where there is one may the skin go deeper than the 8 mm over the
    // bone), what was pressed in (presses, pressShare) or blown away over a wide area (mapGone); and once a skull was
    // beaten to pieces (skullShatter) the game drops that 8 mm limit for the whole head, and every small dent of it
    // goes all the way in.
    private void SmoothWounds(RagdollBody b, int id, float now)
    {
        try
        {
            if (b == null || b.WasCollected) return;
            var tissue = HumanoidTissue.Of(b);
            var head = b.Head;
            var items = GameWounds.Of(tissue);
            if (!items.There || head == null) return;
            // the breaks, in the space the game keeps wounds in (that of its cut mesh)
            var at = new List<(Vector3 P, Vector3 N)>();
            foreach (var rim in rims)
            {
                if (rim.Id != id || rim.Body != b.Pointer || rim.Bone == null || rim.Zone != null || rim.JawPiece) continue;
                var back = rim.Bind.inverse;
                at.Add((back.MultiplyPoint3x4(rim.At), Unit(back.MultiplyVector(rim.Out))));
                if (rim.NeckEnd && rim.Gone != null) foreach (var q in rim.Gone) at.Add((q.P, q.N));      // (156: its older cuts have meat of ours too)
            }
            if (at.Count == 0) return;
            // (a dent goes up to ~9 cm in, towards the head's middle)
            bool Over(Vector3 p, Vector3 inward, float r) { foreach (var q in at) if (Dot(p - q.P, q.N) + r + 0.022f + 0.09f * Math.Max(0f, Dot(inward, q.N)) > 0f) return true; return false; }

            int chain = HumanoidTissue.ChainOf(head), n = items.Count, done = 0, heads = 0, holes = 0;
            float was = DentMost(tissue, chain, b.Pointer, id), shatter = tissue.skullShatter, left = tissue.HeadLeft;
            bool gone = tissue.HeadGone, dropped = tissue.shellDropped50;
            float now1 = was;
            int pressed = 0;
            for (int go = 0; go < 2; go++)
            {
                bool all = go > 0;                           // (still dented: everything there is in this head)
                for (int i = 0; i < n; i++)
                {
                    var c = items[i];
                    float r = c.Radius;
                    if (!(r > 0.003f && r < 0.4f)) continue;
                    var zone = ZoneFor(b, c);
                    if (zone == null || zone.Region != BodyRegion.Head) continue;
                    if (go == 0) heads++;
                    if (!all && !Over(c.Rest, Unit((Vector3)c.Normal) * -1f, r * Math.Clamp(c.Stretch, 1f, 1.8f) * 1.15f)) continue;
                    c.Radius = 0.002f;
                    c.Amount = 0f;
                    c.Cap = 0f;
                    c.Opening = 0f;
                    c.Save();
                    done++;
                }
                // holes in the skull
                var had = tissue.skullHoles49;
                int hn = had != null ? Math.Min(tissue.skullHoleN49, had.Length) : 0, kept = 0;
                for (int i = 0; i < hn; i++)
                {
                    Vector4 q = had[i];
                    var p = new Vector3(q.x, q.y, q.z);
                    Vector2 ax = HumanoidTissue.AxisXZ(chain, p.y);
                    if (all || Over(p, Unit(new Vector3(ax.x - p.x, 0f, ax.y - p.z)), q.w * 1.2f)) { holes++; continue; }
                    had[kept++] = new UnityEngine.Vector4(q.x, q.y, q.z, q.w);
                }
                for (int i = kept; i < hn; i++) had[i] = default;
                if (kept < hn) tissue.skullHoleN49 = kept;
                // what is pressed in or blown away; caved-in places away from the break stay (FlowCore.Heads.Cave.cs)
                if (headStates.TryGetValue(id, out var h) && h.Caves.Count > 0)
                    h.Caves.RemoveAll(q => all || Over(q.Rest, q.In, Math.Max(q.Wide, q.High)));
                pressed += FlattenHead(tissue, head, chain);
                if (h != null) foreach (var q in h.Caves) LayCave(tissue, chain, q);
                tissue.pulpDirty = true;
                tissue.pressVer54++;
                tissue.UploadSink();
                // and the bone under the rest holds again
                tissue.skullShatter = 0f;
                tissue.shellDropped50 = false;
                if (left < 0.5f) tissue.HeadLeft = 0.5f;
                if (gone) tissue.HeadGone = false;
                try { if (tissue.scratchFloors != null && b.Injuries != null) tissue.Floors(b.Injuries); } catch (Exception e) { if (touchErrors++ < 3) Plugin.L.LogInfo($"Sanguine: the skull's hold can't be read anew: {e.Message}"); }
                tissue.packed = false;
                tissue.Version++;
                tissue.Upload();
                tissue.Show();
                now1 = DentMost(tissue, chain, b.Pointer, id);
                if (now1 < 0.014f) break;
            }
            long sig = DentSig(b);
            foreach (var rim in rims) if (rim.Id == id && rim.Body == b.Pointer && rim.Zone == null) { rim.SmoothSig = sig; rim.SmoothAt = now + 0.35f; }
            // (still caved right in under our rim: the game drew his head gone, and the rim stood in the air (capture 20261215-194351:
            // 12.6 cm, before and after). What is left of it goes, down to his jaw: FlowCore.Heads.cs)
            if (now1 > 0.06f && HeadsK > 0f && !(headStates.TryGetValue(id, out var hs) && hs.Off) && !neckAsks.Exists(q => q.Id == id)) neckAsks.Add((b, id));
            smoothedSinceLog += done;
            dentLeftMost = Math.Max(dentLeftMost, now1);
            if (Settings.DebugLog.Value && smoothLogs < 60 && (done > 0 || holes > 0 || pressed > 0 || shatter > 0.01f || was > 0.01f))
            {
                smoothLogs++;
                var fl = tissue.floors;
                Plugin.L.LogInfo($"Sanguine: body {id}'s broken head: his skin dented {was * 100f:0.0} cm at the break, now {now1 * 100f:0.0} cm ({done} of {heads} wounds, {holes} holes in the skull, {pressed} pressed-in spots smoothed away; skull shattered {shatter:0.00}, {left * 100f:0}% of it left{(gone ? ", HEAD GONE" : "")}{(dropped ? ", no hold left in it" : "")}; skin may go {(fl != null && fl.Length > 4 ? ((Vector4)fl[4]).y * 1000f : -1f):0} mm in)");
            }
        }
        catch (Exception e) { if (touchErrors++ < 3) Plugin.L.LogWarning($"Sanguine: smoothing a broken head's wounds: {e.Message}"); }
    }
    private float dentLeftMost;

    // whether anything changed there since
    private static long DentSig(RagdollBody b)
    {
        var t = HumanoidTissue.Of(b);
        if (t == null) return 0;
        var l = t.Craters;
        return (l != null ? l.Count : 0) * 1000003L + t.skullHoleN49 * 7919L + (t.skullShatter > 0.01f ? 1 : 0) + (t.HeadGone ? 2 : 0) + (t.shellDropped50 ? 4 : 0);
    }

    // how deep his own skin is dented just under the break, as the game draws it
    private float DentMost(HumanoidTissue t, int chain, IntPtr body, int id)
    {
        float most = 0f;
        foreach (var r in rims)
        {
            if (r.Id != id || r.Body != body || r.Zone != null || r.JawPiece) continue;
            var p = r.Part;
            var back = new Pose3(r.Bind.inverse);
            int looked = 0;
            for (int i = 0; i < p.P.Count && looked < 48; i += 41)
            {
                if (p.Uv[i].x > 0.5f || p.H[i] > 0f) continue;
                looked++;
                float d = t.DrawnAtRest60(chain, back.Point(p.P[i]));
                if (float.IsFinite(d)) most = Math.Max(most, d);
            }
        }
        return most;
    }
    // The game's own update failed (Patches.cs). Once seen: marks laid on skin without any size, with numbers that are none.
    internal static void GameFailed(LabEffects fx, Exception e)
    {
        float now = Time.unscaledTime;
        if (gameFails++ < 3) Plugin.L.LogWarning($"Sanguine: the game's own effects update failed, going on without it: {e.Message}");
        if (now < markFixAt + 1f && now >= markFixAt) return;
        markFixAt = now;
        try
        {
            var marks = fx?.bodyMarks;
            if (marks == null || self == null) return;
            int bad = 0;
            foreach (var b in self.bodies)
            {
                if (b == null || b.WasCollected || !marks.TryGetValue(b, out var m) || m == null) continue;
                var at = m.At;
                for (int i = 0; at != null && i < at.Length; i++)
                {
                    Vector2 q = at[i];
                    if (float.IsFinite(q.x) && float.IsFinite(q.y) && MathF.Abs(q.x) < 50f && MathF.Abs(q.y) < 50f) continue;
                    at[i] = new UnityEngine.Vector2(0.33f, 0.33f);
                    bad++;
                }
            }
            self.marksMended += bad;
            if (bad > 0) { Plugin.L.LogInfo($"Sanguine: {bad} of the game's marks on skin were nowhere: mended"); return; }
            // (something else of them: the game starts them anew)
            if (gameFails > 30) { gameFails = 4; fx.ForgetBodyMarks(); Plugin.L.LogInfo("Sanguine: the game's marks on bodies started anew"); }
        }
        catch (Exception x) { if (self != null && self.touchErrors++ < 3) Plugin.L.LogWarning($"Sanguine: mending the game's marks: {x.Message}"); }
    }

    // ================================================================ blood on it

    // wounds opened close by (burstBuf), or a blow landed: blood on what stands open there
    private void BloodyRims(Vector3 p, float cc)
    {
        foreach (var r in rims)
        {
            if (r.Bone == null || r.Part.P.Count == 0) continue;
            float far = ((Vector3)r.Bone.TransformPoint(r.Mid) - p).magnitude;
            if (!(far < 0.45f + Math.Min(cc, 200f) * 0.002f)) continue;
            Vector3 from = r.Bone.InverseTransformPoint(p);
            int many = 1 + (int)(Math.Min(cc, 120f) / 30f);
            for (int k = 0; k < many; k++)
            {
                // the nearest of some places on it
                Vector3 at = default;
                float least = float.MaxValue;
                for (int i = 0; i < 10; i++) { var q = r.Part.P[rng.Next(r.Part.P.Count)]; float d = (q - from).sqrMagnitude; if (d < least) { least = d; at = q; } }
                AddSpot(r, at, 0.010f + 0.018f * Rand() + Math.Min(cc, 150f) * 0.00008f);
            }
            r.Soak = Math.Min(1f, r.Soak + 0.05f + Math.Min(cc, 150f) * 0.0012f);
        }
    }
    private void AddSpot(TornRim r, Vector3 at, float size)
    {
        r.Redo = true;
        if (r.SpotCount < r.Spots.Length) { r.Spots[r.SpotCount++] = new Vector4(at.x, at.y, at.z, size); return; }
        int near = 0;
        float least = float.MaxValue;
        for (int i = 0; i < r.Spots.Length; i++) { var s = r.Spots[i]; float d = (new Vector3(s.x, s.y, s.z) - at).sqrMagnitude; if (d < least) { least = d; near = i; } }
        r.Spots[near].w = Math.Min(0.07f, r.Spots[near].w + size * 0.35f);
    }

    private void GetBloody(TornRim r, float dt, float now)
    {
        float age = now - r.Born;
        // it bleeds for a while: from the torn edges over the rest, and down
        if (age < 45f && !r.Seared)
        {
            // (91: his jaw on its own only bleeds from its edge: soaked like a head's rim it was a red slab)
            r.Soak = Math.Min(r.JawPiece ? 0.16f : 1f, r.Soak + dt * 0.030f * (r.JawPiece ? 0.2f : 1f) * Math.Max(0f, 1f - age / 45f));
            if (age > 0.5f && now >= r.SpotAt && r.Tips.Count > 0)
            {
                r.SpotAt = now + (0.7f + 0.12f * age) * (0.6f + 0.8f * Rand());
                AddSpot(r, r.Tips[rng.Next(r.Tips.Count)], 0.007f + 0.013f * Rand());
            }
        }
        // in a pool
        if (r.Lies && r.Soak < 1f)
        {
            Vector3 p = r.Bone.TransformPoint(r.Mid);
            var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.4f, CarrierAt(p));
            if (t != null && t.Ready && !t.IsWall && WetAt(t, p) > 0.0003f) r.Soak = Math.Min(1f, r.Soak + dt * 0.12f);
        }
        Vector3 down = r.Bone.InverseTransformDirection(Vector3.down);
        r.Down = r.Down + (down - r.Down) * Math.Min(1f, dt * 0.6f);
        if (!r.FilmAsked || (r.Film == null && age < 6f && Time.frameCount % 30 == 0))
        {
            r.FilmAsked = true;
            try { if (r.Of != null && !r.Of.WasCollected) { var paint = BloodOf(r.Of)?.SkinPaint; if (paint != null && paint.texture != null) { r.Film = paint.texture; r.Redo = true; } } }
            catch (Exception e) { if (touchErrors++ < 3) Plugin.L.LogInfo($"Sanguine: the game's blood on skin can't be read: {e.Message}"); }
        }
        if (MathF.Abs(r.Soak - r.ShownSoak) > 0.01f) r.Redo = true;
    }
    private static BodyBlood BloodOf(RagdollBody b)
    {
        var fx = LabEffects.Live;
        return fx != null ? fx.BloodOf(b) : null;
    }

    // ================================================================ what it lies on

    // Something solid where the torn rim stands, so that his head comes to rest on it and not on the flat cut under it
    // (a ball out of every ray's way, part of what is left of his head; his own parts and the player pass through it).
    private void AddBump(TornRim r)
    {
        try
        {
            Rigidbody body = null;
            var head = r.Of != null && !r.Of.WasCollected ? (r.Zone != null ? r.Zone : r.Of.Head) : null;
            if (head == null) return;
            void Look(Rigidbody rb) { if (body == null && rb != null && r.Bone.IsChildOf(rb.transform)) body = rb; }
            Look(head.Body);
            int k = 0;
            for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Body);
            if (body == null) return;
            // how far it stands out: what most of it reaches past the cut
            float high = 0f, wide = 0f;
            int n = 0;
            Vector3 mid = default;
            foreach (var p in r.Tips)
            {
                var d = p - r.At;
                float over = Dot(d, r.Out);
                if (over < 0.004f) continue;
                high += over;
                wide += (d - r.Out * over).magnitude;
                mid += d - r.Out * over;
                n++;
            }
            if (n < 4) return;
            high /= n; wide /= n; mid *= 1f / n;
            float size = Math.Clamp(Math.Min(high * 0.62f, wide * 0.75f), 0.018f, 0.045f), far = Math.Max(0.004f, high * 0.85f - size);
            Vector3 com = body.centerOfMass, inertia = body.inertiaTensor;
            var turn = body.inertiaTensorRotation;
            var go = new GameObject("CarlFlowBump") { layer = 2 };
            go.transform.SetParent(r.Bone, false);
            go.transform.localPosition = r.At + r.Out * far + mid * 0.5f;
            var col = new SphereCollider(go.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = size };
            r.Bump = go;
            int floors = SurfacesMask();
            bool passes = false;
            for (int l = 0; l < 32; l++) if ((floors >> l & 1) != 0 && Physics.GetIgnoreLayerCollision(2, l)) passes = true;
            // (155: nor any part of a body, whichever piece it is or becomes)
            if (BloodDroplets.BodyLayer >= 0) { col.excludeLayers = 1 << BloodDroplets.BodyLayer; floors &= ~(1 << BloodDroplets.BodyLayer); }
            if (passes) col.includeLayers = floors;          // (the game lets that layer through some of them)
            var parts = r.Of.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++) { var z = parts[i]; if (z == null) continue; if (z.Shape != null) Physics.IgnoreCollision(col, z.Shape, true); int w = 0; for (var q = z.Piece; q != null && w < 12; q = q.Next, w++) if (q.Shape != null) Physics.IgnoreCollision(col, q.Shape, true); }
            // (nor do two torn ends push each other: a limb hanging by a strip has them face to face)
            foreach (var q in rims) if (q != r && q.Body == r.Body && q.Ball != null) Physics.IgnoreCollision(col, q.Ball, true);
            r.Ball = col;
            var own = player != null && !player.WasCollected ? player.ownCols : null;
            for (int i = 0; own != null && i < own.Count; i++) if (own[i] != null) Physics.IgnoreCollision(col, own[i], true);
            // (it weighs nothing)
            body.centerOfMass = com;
            body.inertiaTensor = inertia;
            body.inertiaTensorRotation = turn;
            bumpsSinceLog++;
            if (Settings.DebugLog.Value && bumpLogs++ < 12) Plugin.L.LogInfo($"Sanguine: the torn rim on body {r.Id} is solid: a ball of {size * 100f:0.0} cm, {far * 100f:0.0} cm past the cut (it stands {high * 100f:0.0} cm out, {wide * 100f:0.0} cm from the middle), on {body.name}{(passes ? "; the game lets its layer through floors: told not to" : "")}");
        }
        catch (Exception e) { if (touchErrors++ < 3) Plugin.L.LogWarning($"Sanguine: a torn rim can't be made solid: {e.Message}"); }
    }
    private int bumpsSinceLog, bumpLogs, rimsOnBodiesSinceLog;

    private void FindWhatItLiesOn(TornRim r, float now)
    {
        Vector3 c = r.Bone.TransformPoint(r.At);
        Vector3 o = r.Bone.TransformDirection(r.Out);
        Vector3 tip = c + o * 0.1f;
        if ((tip - r.LaidP).magnitude < 0.003f && now < r.LaidAt + 0.4f && now >= r.LaidAt) return;
        r.LaidP = tip;
        r.LaidAt = now;
        int had = r.PlaneCount;
        Vector4 w0 = r.Planes[0], w1 = r.Planes[1], w2 = r.Planes[2];
        r.PlaneCount = 0;
        r.Lies = false;
        int mask = SurfacesMask();
        // (from inside what is left of his head: he may lie with the break right on the floor, and from there on a ray
        // started under it and found nothing)
        Vector3 from = c - o * 0.055f;
        Look(from, Vector3.down, 0.36f);
        Look(from, o, 0.20f);
        // then wherever some of its torn ends would reach into something, and what lies under each of those: the edge
        // of a step, a plate on the floor
        int many = r.Tips.Count, step = Math.Max(1, many / 18);      // (was 10: petals and flaps between them reached into floors no ray had looked at)
        for (int k = 0; k < many; k += step)
        {
            Vector3 end = r.Bone.TransformPoint(r.Tips[k]), to = end - from;
            float far = to.magnitude;
            if (far < 0.02f || far > 0.6f) continue;
            Look(from, to * (1f / far), far + 0.02f);
            var over = new Vector3(end.x, Math.Max(from.y, end.y) + 0.02f, end.z);
            Look(over, Vector3.down, over.y - end.y + 0.05f);
        }
        // how far round each one counts: everywhere, unless something as level lies higher or lower beside it
        for (int i = 0; i < r.PlaneCount; i++)
        {
            bool beside = false;
            for (int k = 0; k < r.PlaneCount; k++) beside |= k != i && SameWay(r.Planes[i], r.Planes[k], 0.94f);
            r.Around[i].w = beside ? Math.Max(r.Around[i].w, 0f) + 0.030f : 0f;
        }
        // then his own shoulders and chest, and other bodies, where torn ends would reach into them (owner: the head gore
        // "clips into him"): each only round where it was met (his own head's parts, both halves of a split one, never)
        int bl = BloodDroplets.BodyLayer;
        if (bl >= 0 && bl < 32 && !r.Wound && r.PlaneCount < 3 && r.Of != null && !r.Of.WasCollected)
        {
            var own = r.Zone != null ? r.Zone : r.Of.Head;
            var skip = new HashSet<IntPtr>();
            if (own != null)
            {
                if (own.Shape != null) skip.Add(own.Shape.Pointer);
                int w = 0;
                for (var q = own.Piece; q != null && w < 12; q = q.Next, w++) if (q.Shape != null) skip.Add(q.Shape.Pointer);
            }
            int bodyMask = 1 << bl;
            for (int k = 0; k < many && r.PlaneCount < 3; k += step)
            {
                Vector3 end = r.Bone.TransformPoint(r.Tips[k]), to = end - from;
                float far = to.magnitude;
                if (far < 0.02f || far > 0.6f) continue;
                if (!Physics.Raycast(from, to * (1f / far), out RaycastHit hit, far + 0.015f, bodyMask, QueryTriggerInteraction.Ignore)) continue;
                var col = hit.collider;
                if (col == null || skip.Contains(col.Pointer)) continue;
                Vector3 n = hit.normal, p = hit.point;
                if (Dot(n, to) > -0.05f * far || !IsFiniteV(p)) continue;
                bool same = false;
                for (int i = 0; i < r.PlaneCount && !same; i++)
                {
                    var q = r.Planes[i];
                    same = q.x * n.x + q.y * n.y + q.z * n.z > 0.9f && Math.Abs(q.x * p.x + q.y * p.y + q.z * p.z - q.w) < 0.015f;
                }
                if (same) continue;
                r.Around[r.PlaneCount] = new Vector4(p.x, p.y, p.z, 0.06f);
                r.Planes[r.PlaneCount++] = new Vector4(n.x, n.y, n.z, Dot(n, p));
                rimsOnBodiesSinceLog++;
            }
        }
        void Look(Vector3 p0, Vector3 d, float far)
        {
            if (!Physics.Raycast(p0, d, out RaycastHit hit, far, mask, QueryTriggerInteraction.Ignore)) return;
            Vector3 n = hit.normal, p = hit.point;
            if (Dot(n, d) > -0.05f || !IsFiniteV(p)) return;
            if (n.y > 0.6f && Math.Abs(p.y - from.y) < 0.28f) r.Lies = true;
            for (int i = 0; i < r.PlaneCount; i++)
            {
                var q = r.Planes[i];
                if (q.x * n.x + q.y * n.y + q.z * n.z < 0.94f || Math.Abs(q.x * p.x + q.y * p.y + q.z * p.z - q.w) > 0.010f) continue;
                // (the same one: it reaches as far as this too)
                Vector3 m = Xyz(r.Around[i]);
                float w = r.Around[i].w, off = (p - m).magnitude;
                if (off > w) { float wide = (w + off) * 0.5f; m += (p - m) * ((wide - w) / Math.Max(off, 1e-4f)); r.Around[i] = new Vector4(m.x, m.y, m.z, wide); }
                return;
            }
            if (r.PlaneCount >= 3) return;
            r.Around[r.PlaneCount] = new Vector4(p.x, p.y, p.z, 0f);
            r.Planes[r.PlaneCount++] = new Vector4(n.x, n.y, n.z, Dot(n, p));
        }
        static bool SameWay(Vector4 x, Vector4 y, float least) => x.x * y.x + x.y * y.y + x.z * y.z > least;
        static bool Moved(Vector4 x, Vector4 y) => MathF.Abs(x.x - y.x) + MathF.Abs(x.y - y.y) + MathF.Abs(x.z - y.z) > 0.01f || MathF.Abs(x.w - y.w) > 0.001f;
        if (had != r.PlaneCount || (had > 0 && Moved(w0, r.Planes[0])) || (had > 1 && Moved(w1, r.Planes[1])) || (had > 2 && Moved(w2, r.Planes[2]))) r.Redo = true;
    }

    // ================================================================ how it looks now

    private void RimLook(TornRim r, float shut)
    {
        r.Redo = false;
        r.ShownSoak = r.Soak;
        if (!r.Opening && !r.MapSet) { r.MapSet = true; r.Mapped = InTangents(r.Mesh, r.Part.Sk, r.Part.H); }
        TornLook(r.Mr, r.Burn && r.BindRows != null ? r.BodySeed : r.Seed, 100f, r.Born, r.Skin, r.S, shut, r);
        if (r.Back != null) SleeveLook(r);
    }
    private static readonly string[] spotNames = { "_TornB0", "_TornB1", "_TornB2", "_TornB3", "_TornB4", "_TornB5", "_TornB6", "_TornB7", "_TornB8", "_TornB9", "_TornB10", "_TornB11" };
    private static readonly string[] planeNames = { "_TornPl0", "_TornPl1", "_TornPl2" };
    private static readonly string[] boneNames = { "_TornO0", "_TornO1", "_TornO2", "_TornO3", "_TornO4", "_TornO5", "_TornO6", "_TornO7", "_TornO8", "_TornO9", "_TornO10", "_TornO11" };
    private static readonly OtherBone noBone = new();
    private static readonly string[] aroundNames = { "_TornPlM0", "_TornPlM1", "_TornPlM2" };
    private void RimBlock(TornRim r)
    {
        bool film = r.Mapped && r.Film != null && !r.Film.WasCollected;
        if (r.Char > 0f) { film &= r.Char < 0.5f; CharLook(r); }
        else if (r.Ice > 0f) IceLook(r);
        tornBlock.SetVector(Id("_TornWet"), new Vector4(r.Soak + (0.93f - r.Soak) * r.Char, film ? 1f : 0f, r.Wound && !r.Caved ? 0f : r.PlaneCount, r.SpotCount));      // (a caved-in head: only its flaps lie on things)
        tornBlock.SetVector(Id("_TornDown"), new Vector4(r.Down.x, r.Down.y, r.Down.z, r.Wound ? r.Caved ? r.Gash ? r.Burn ? r.Crush ? 4.4f : 3.9f : r.Clean ? 3.6f : r.Sawn ? 3.4f : 3.3f : r.JawGap ? 3.05f : 3f : r.Exit ? 2.2f : 2f : r.CutEnd ? 1.2f : 1f));
        // (94: blood runs down from it, not up; 95: from a hole's lower edge too. Set for every rim: the block is shared)
        bool gap = r.JawGap || r.Sawn || (r.Wound && !r.Gash && !r.Exit);
        tornBlock.SetVector(Id("_TornGap"), new Vector4(r.At.x, r.At.y, r.At.z, gap ? 1f : 0f));
        tornBlock.SetFloat(Id("_TornDim"), r.Dim);           // (170: what was ripped, darker)
        tornBlock.SetVector(Id("_CFSunVis"), SunVisOf(r));
        tornBlock.SetVector(Id("_TornHeat"), new Vector4(r.Burn ? r.Heat : 0f, r.Seed * 13.7f, 0f, 0f));      // (96: drawn after 2500, Unity doesn't shade it from the sun: our rays do)
        // (109) burnt skin: its fine pattern in his skin's bind space, the same on every part's sheet (each sheet's own space drew a line where
        // two met: owner, "still sort of segmented")
        var bm = r.Burn ? r.BindRows : null;
        bool bindOk = bm != null && bm.Length >= 12;
        tornBlock.SetVector(Id("_TornBX"), bindOk ? new Vector4(bm[0], bm[1], bm[2], bm[3]) : new Vector4(0f, 0f, 0f, 0f));
        tornBlock.SetVector(Id("_TornBY"), bindOk ? new Vector4(bm[4], bm[5], bm[6], bm[7]) : new Vector4(0f, 0f, 0f, 0f));
        tornBlock.SetVector(Id("_TornBZ"), bindOk ? new Vector4(bm[8], bm[9], bm[10], bm[11]) : new Vector4(0f, 0f, 0f, 0f));
        if (r.Trunk > 0)
        {
            tornBlock.SetVector(Id("_TornSec0"), r.Sec0); tornBlock.SetVector(Id("_TornSec1"), r.Sec1);
            tornBlock.SetVector(Id("_TornSec2"), r.Sec2); tornBlock.SetVector(Id("_TornSec3"), r.Sec3);
            if (r.Org != null)
            {
                tornBlock.SetVector(Id("_TornOrg0"), r.Org[0]); tornBlock.SetVector(Id("_TornOrg1"), r.Org[1]); tornBlock.SetVector(Id("_TornOrg2"), r.Org[2]);
                tornBlock.SetVector(Id("_TornOrg3"), r.Org[3]); tornBlock.SetVector(Id("_TornOrg4"), r.Org[4]);
            }
        }
        if (film)
        {
            tornBlock.SetTexture(Id("_TornFilm"), r.Film);
            // (its size: read smoothly between its texels, not a block each)
            float fw = Math.Max(1, r.Film.width), fh = Math.Max(1, r.Film.height);
            tornBlock.SetVector(Id("_TornFilmSize"), new Vector4(fw, fh, 1f / fw, 1f / fh));
        }
        // (a wound's edge lies level with his skin: lifted off the floor with the torn ends of heads, it stood off him)
        if (r.Bends) for (int i = 0; i < 4; i++)
        {
            var q = i < r.Others.Length ? r.Others[i] : noBone;
            tornBlock.SetVector(Id(boneNames[i * 3]), q.A); tornBlock.SetVector(Id(boneNames[i * 3 + 1]), q.B); tornBlock.SetVector(Id(boneNames[i * 3 + 2]), q.C);
        }
        for (int i = 0; i < r.SpotCount; i++) tornBlock.SetVector(Id(spotNames[i]), r.Spots[i]);
        for (int i = 0; i < r.PlaneCount; i++) { tornBlock.SetVector(Id(planeNames[i]), r.Planes[i]); tornBlock.SetVector(Id(aroundNames[i]), r.Around[i]); }
        if (ShotHolesShown(r)) RimShotHoles(r);      // (130)
        RimLampBlock(r);                             // (187)
    }

    private string TouchStatus()
    {
        int lying = 0, filmed = 0;
        float soak = 0f;
        foreach (var r in rims) { if (r.PlaneCount > 0) lying++; if (r.Film != null && r.Mapped) filmed++; soak = Math.Max(soak, r.Soak); }
        string s = $"against a floor or wall {lying} (and his own body or another's: met {rimsOnBodiesSinceLog}x), with the game's blood on them {filmed}, the bloodiest {soak * 100f:0}%, triangles of blown-off parts taken out {strippedSinceLog}, made solid {bumpsSinceLog}, wounds smoothed {smoothedSinceLog} (his skin dented at most {dentLeftMost * 100f:0.0} cm after it){(gameFails > 0 ? $", the game's own update failed {gameFails}x, marks mended {marksMended}" : "")}";
        strippedSinceLog = smoothedSinceLog = rimsOnBodiesSinceLog = 0;
        dentLeftMost = 0f;
        bumpsSinceLog = 0;
        return s;
    }
}