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
/// (176) The flat face of a head cut by a blade, drawn by us. The game's own stood round the emptied skull (owner: "the base game gore is
/// occasionally visible, mainly with ... cutting his head off or in half"): its triangles are taken out of its cut mesh as those of a cut part
/// way through are (FlowCore.Limbs.Part.cs) and drawn made finer, by where they lie: his scalp and a thin line of fat along his skin, the skull as
/// a ring of bone round the room his brain was in, meat with bits of bone below it. The hole is left open (FlowCore.Organs.Hollows.cs draws it).
/// </summary>
internal sealed partial class FlowCore
{
    private int headFacesSL, headFacesGoneSL, headFaceLogs, headFaceErrors;

    // a head the game has cut right through: its faces are looked at also while his brain is in it
    private static bool HeadCutThrough(CutBody cb)
    {
        var l = cb?.Slices;
        for (int i = 0; l != null && i < l.Count; i++)
        {
            var c = l[i];
            if (c == null || !(c.Split || c.Detached)) continue;
            var p = c.Part;
            if (p != null && p.Region == BodyRegion.Head) return true;
        }
        return false;
    }

    // faces of ours: the game's are out of its mesh, so what they were is put back into the list (the holes go by it)
    private void KeptHeadFaces(RagdollBody b, Il2CppReferenceArray<Transform> bones, List<CutFace> faces)
    {
        foreach (var pc in partCuts)
        {
            if (!pc.HeadFace || pc.Kept == null || pc.Body != b.Pointer || pc.KeptBone == null) continue;
            bool there = false;
            foreach (var f in faces) if (SameFace(pc, f)) { there = true; break; }
            if (there) continue;
            int bone = pc.Kept.Bone;
            if (bone < 0 || bone >= bones.Length || bones[bone] == null || bones[bone].Pointer != pc.KeptBone.Pointer)
            {
                bone = -1;
                for (int i = 0; i < bones.Length && bone < 0; i++) if (bones[i] != null && bones[i].Pointer == pc.KeptBone.Pointer) bone = i;
                if (bone < 0) continue;
                pc.Kept.Bone = bone;
            }
            faces.Add(pc.Kept);
        }
    }

    private static bool SameFace(SlotCut pc, CutFace f)
        => f.Area > 1e-9f && Dot(Unit(f.N), pc.N) > 0.9f && MathF.Abs(Dot(f.Sum / f.Area - pc.P, pc.N)) < 0.012f && (pc.Kept == null || pc.Kept.Bone == f.Bone);

    // signed distance (m, near enough) out of the room his brain was in, and the shape it is nearest to
    private static float OutOfRoom(List<SkullHollow.Egg> eggs, Vector3 p, out int which)
    {
        float best = 9f; which = 0;
        for (int i = 0; i < eggs.Count; i++)
        {
            var e = eggs[i];
            var d = p - e.C;
            float q = MathF.Sqrt(d.x * d.x / (e.S.x * e.S.x) + d.y * d.y / (e.S.y * e.S.y) + d.z * d.z / (e.S.z * e.S.z));
            float o = q < 1e-4f ? -Math.Min(e.S.x, Math.Min(e.S.y, e.S.z)) : d.magnitude * (1f - 1f / q);
            if (o < best) { best = o; which = i; }
        }
        return best;
    }

    // the game's own of that face, kept as it was taken out this time
    private static void KeepHeadFace(SlotCut pc, int bone, Transform by)
    {
        var f = new CutFace { Bone = bone };
        for (int i = 0; i + 2 < pc.GotP.Count; i += 3)
        {
            Vector3 p0 = pc.GotP[i], p1 = pc.GotP[i + 1], p2 = pc.GotP[i + 2], n = Cross(p1 - p0, p2 - p0);
            float two = n.magnitude;
            if (two < 1e-9f) continue;
            if (Dot(n, pc.N) < 0f) n = n * -1f;
            f.N += n; f.Sum += (p0 + p1 + p2) * (two / 3f); f.Area += two;
            f.T.Add(p0); f.T.Add(p1); f.T.Add(p2);
        }
        if (f.Area < 1e-7f) return;
        pc.Kept = f; pc.KeptBone = by;
    }

    // what lies at p on a cut head's face (edge: how far from his skin): his scalp and its fat, thin; the skull, a ring ~6 mm thick round the
    // room his brain was in; below that meat with bits of bone (his cheeks, the root of his nose, his jaws). A point in the room itself is
    // moved out to its edge (in the plane of the face)
    private static void HeadLayers(SlotCut pc, ref Vector3 p, float edge, ref float kind, ref float at, ref float sky, out bool hole)
    {
        float o = OutOfRoom(pc.Eggs, p, out int which);
        hole = o < 0f;
        if (hole)
        {
            // (from the middle of that shape's slice, out along the face)
            var e = pc.Eggs[which];
            Vector3 n = pc.N, s2 = new(e.S.x * e.S.x * n.x, e.S.y * e.S.y * n.y, e.S.z * e.S.z * n.z);
            float h = Dot(p - e.C, n), q = Dot(s2, n);
            Vector3 mid = e.C + s2 * (h / Math.Max(1e-9f, q)), d = p - mid;
            float Q(Vector3 v) { var w = v - e.C; return w.x * w.x / (e.S.x * e.S.x) + w.y * w.y / (e.S.y * e.S.y) + w.z * w.z / (e.S.z * e.S.z); }
            float m0 = Q(mid), m1 = Q(p);
            if (m1 - m0 > 1e-6f && m0 < 1f) p = mid + d * MathF.Sqrt((1f - m0) / (m1 - m0));      // (Q grows with the square of the way out)
            o = 0f;
        }
        var c = p * 100f + new Vector3(pc.Seed * 37f, pc.Seed * 11f, pc.Seed * 53f);
        float w1 = SkullHollow.Noise(c * 1.7f) - 0.5f, w2 = SkullHollow.Noise(c * 0.62f + new Vector3(9f, 4f, 2f));
        at = Math.Max(0.0004f, edge * 2.3f);                                    // (his scalp's fat is a few mm)
        float thick = 0.0062f + 0.0030f * w1, skull = (thick - o) / 0.0045f;
        // (never out through his scalp, and bits of the bones of his face)
        skull = Math.Min(skull, (edge - 0.0022f) / 0.0020f);
        float face = Math.Min((w2 - 0.60f) * 14f, (edge - 0.010f) / 0.004f);
        kind = 1.5f + Math.Clamp(Math.Max(skull, face), -0.5f, 0.5f);
        if (kind > 1.5f) at = 0.006f + 0.004f * w1;
        sky = 0.92f - 0.25f * Math.Clamp(edge / 0.05f, 0f, 1f);
    }

    // (from OpenSkull) every flat face in his head without one of ours yet
    private void MakeHeadFaces(RagdollBody b, HitZone head, CutBody cb, List<CutFace> faces, Il2CppReferenceArray<Transform> bones, List<SkullHollow.Egg> eggs, bool empty)
    {
        if (!PartCutsOn || headFaceErrors > 3 || OwnChopNow(b, Time.time)) return;
        if (headStates.TryGetValue(b.Id, out var hs) && (hs.Done > 0 || hs.Off || hs.SpineOff)) return;      // (broken: torn rims of ours stand there)
        foreach (var r in rims) if (r.Body == b.Pointer && r.Zone == null && !r.Wound && !r.JawPiece && !r.JawGap && !r.Dropped) return;
        foreach (var t in limbTears) if (t.Clean && t.B != null && t.B.Pointer == b.Pointer) return;            // (his neck: ends of ours are on their way)
        bool any = false;
        foreach (var f in faces)
        {
            if (f.Area * 0.5f < 6e-4f || f.Bone < 0 || f.Bone >= bones.Length || bones[f.Bone] == null || GoesAway(bones[f.Bone])) continue;
            bool had = false;
            foreach (var pc0 in partCuts) if (pc0.HeadFace && pc0.Body == b.Pointer && SameFace(pc0, f)) { had = true; break; }
            if (had) continue;
            Vector3 p = f.Sum / f.Area, n = Unit(f.N);
            float reach = 0f, inside = 9f;
            foreach (var q in f.T) { reach = Math.Max(reach, (q - p).magnitude); inside = Math.Min(inside, OutOfRoom(eggs, q, out _)); }
            inside = Math.Min(inside, OutOfRoom(eggs, p, out _));
            if (!empty && inside < 0f) continue;                       // (his brain still in it: the game paints it on its face)
            var pc = new SlotCut
            {
                B = b, Body = b.Pointer, Id = b.Id, SliceId = -1, Zone = head, Kind = 4, HeadFace = true, Eggs = eggs, Kept = f, KeptBone = bones[f.Bone],
                Born = Time.time, Seed = 0.05f + 0.9f * Rand(), P = p, N = n, Reach = reach + 0.004f
            };
            partCuts.Add(pc);
            covers.Add(pc.Cover = new EndCover { B = b, Body = b.Pointer, Id = b.Id, Cut = pc, P = pc.P, N = pc.N, R = pc.Reach, Face = true });
            any = true;
        }
        if (!any) return;
        try
        {
            StripUnder(b, cb, false, true);
            foreach (var pc in partCuts)
            {
                if (!pc.HeadFace || pc.Body != b.Pointer || pc.Said) continue;
                pc.Said = true;
                if (pc.Rim != null) headFacesSL++;
                if (Settings.DebugLog.Value && headFaceLogs++ < 40)
                    Plugin.L.LogInfo($"Sanguine: body {b.Id}'s head cut by a blade: the flat face on '{pc.KeptBone.name}' ({pc.Kept.Area * 5000f:0} cm2) " +
                                     (pc.Rim != null ? $"drawn by us ({pc.Walls} of the game's triangles -> {pc.Rim.Part.P.Count} points; {(empty ? "his skull empty" : "his brain not touched")})" : "stays the game's: none of its triangles found"));
            }
        }
        catch (Exception e) { if (headFaceErrors++ < 3) Plugin.L.LogWarning($"Sanguine: a cut head's face: {(headFaceErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    // each look at the cuts part way through: whether a face of ours on a cut head still belongs there
    private bool HeadFaceGoes(SlotCut pc, float now)
    {
        if (pc.B == null || pc.B.WasCollected || pc.B.Pointer != pc.Body || pc.KeptBone == null || pc.KeptBone.WasCollected) return true;
        if (pc.Rim == null) return now - pc.Born > 0.3f || now < pc.Born;
        if (!rims.Contains(pc.Rim) || GoesAway(pc.KeptBone)) return true;
        // (his head broken open since: a torn rim of ours on that same cut)
        foreach (var r in rims)
            if (r.Body == pc.Body && r.Zone == null && !r.Wound && !r.JawPiece && !r.JawGap && !r.Dropped && r.Bone != null && r.Bone.Pointer == pc.KeptBone.Pointer
                && Dot(r.Out, pc.Rim.Out) > 0.9f && MathF.Abs(Dot(r.At - pc.Rim.At, r.Out)) < 0.025f) return true;
        return false;
    }

    private string HeadFaceStatus() => $"flat faces of heads cut by blades drawn by us {headFacesSL} (gone {headFacesGoneSL})";
}
