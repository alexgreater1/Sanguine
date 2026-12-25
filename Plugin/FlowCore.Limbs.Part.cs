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
/// (89b) A blade's cut that didn't go right through (owner: "partial cuts dont use our gore yet"). The game opens him along its slice
/// (a CutBody.Slice neither Split nor Detached) and draws the walls of that slot with its own cut faces (the CutFace parts of its cut
/// mesh). Those walls are drawn by us instead: the same triangles, made finer, in the look of our clean cut ends (FlowCore.Limbs.Clean.cs:
/// his fat along his skin, meat, the bone where the cut reached it; his trunk: what lies there inside him, as on a trunk cut in two),
/// and the game's are taken out (a cover of FlowCore.Limbs.Hide.cs that keeps what it takes). Made anew whenever the game's walls change
/// (the next blow cuts deeper); gone once the cut goes right through (then the clean cut ends take over).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SlotCut
    {
        public RagdollBody B; public IntPtr Body; public int Id; public int SliceId; public CutBody.Slice S; public HitZone Zone;
        public Vector3 P, N;                                 // the slice's plane in the cut mesh's rest space
        public float Reach;                                  // how far from P its walls may lie
        public int Kind;                                     // 0 a limb, 1 his neck, 2 his chest, 3 his belly, 4 a cut head's flat face (176)
        public bool HeadFace, Said;                          // (176: FlowCore.Organs.HeadFace.cs) that face is ours to draw as long as it is there
        public List<SkullHollow.Egg> Eggs;                   // .. the room his brain was in
        public CutFace Kept; public Transform KeptBone;      // .. what the game had there, for the hole in it
        public Vector3 BoneA, BoneB; public float BoneR;     // (rest) the bone the cut may reach: a line and its radius (0: none)
        public Vector4 Sec0, Sec1, Sec2, Sec3; public Vector4[] Org;     // (his trunk: where his insides are, in the world when found)
        public Vector3 SecO, SecR, SecU, SecB;               // .. that frame in the world
        public EndCover Cover; public TornRim Rim;
        public long Built;                                   // what the game's walls were when ours were made
        public bool Through;                                 // the cut went right through: the clean ends take over
        public float ThroughAt; public int EndsBefore;       // (92) when, and how many ends of ours he had then: ours stay till theirs come
        public float Born, Seed;
        public int Made, Walls, Lips, Ends, Sub;             // (for the log: its outline along his skin / inside him; how much finer)
        // what the game had there, as the cover took it out (rest space): three points, normals and point numbers a triangle
        public readonly List<Vector3> GotP = new(), GotN = new();
        public readonly List<int> GotI = new(), GotBone = new();
    }
    private readonly List<SlotCut> partCuts = new();
    private readonly Dictionary<long, float> partSeen = new();          // (body, slice) known: not again
    private float partCutsAt;
    private int partCutsMadeSinceLog, partCutsRemadeSinceLog, partCutsThroughSinceLog, partWallsTakenSinceLog, partLogs, partErrors;
    // (the game reuses its body objects: by the body's Id too)
    private static long PartKey(IntPtr body, int id, int slice) => (body.ToInt64() * 1000003L + id) * 1000003L + slice;

    // every frame (from UpdateLimbs): new cuts part way through, and the ones that went through or went
    private void UpdatePartCuts(float now)
    {
        if (!PartCutsOn) return;
        try
        {
            // (92: new ones every frame, and as the game builds its mesh (OnCutDrawn): looked for every 0.1 s, each saw stroke's new
            // slice showed the game's walls till then, owner: "the base gore shows up for a moment as you do it")
            var own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                ScanPartCuts(b, HumanoidCut.Of(b), now);
            }
            if (now < partCutsAt && now > partCutsAt - 1f) return;
            partCutsAt = now + 0.1f;
            for (int i = partCuts.Count - 1; i >= 0; i--)
            {
                var pc = partCuts[i];
                if (pc.HeadFace) { if (HeadFaceGoes(pc, now)) { headFacesGoneSL++; DropPartCut(i); } continue; }
                bool gone = pc.B == null || pc.B.WasCollected || pc.B.Pointer != pc.Body;
                bool through = !gone && (pc.Through || pc.S == null || pc.S.WasCollected || pc.S.Split || pc.S.Detached);
                // (its walls of ours taken away by something else: too many torn ends, its piece gone: the game's own back)
                bool lost = !gone && !through && pc.Rim != null && !rims.Contains(pc.Rim);
                if (through && !pc.Through) MarkThrough(pc, now);
                if (through && !lost && InThroughGrace(pc, now)) continue;
                if (!gone && !through && !lost) continue;
                if (through) partCutsThroughSinceLog++;
                DropPartCut(i);
            }
        }
        catch (Exception e) { if (partErrors++ < 3) Plugin.L.LogWarning($"Sanguine: cuts part way through: {(partErrors == 1 ? e.ToString() : e.Message)}"); }
    }
    private bool PartCutsOn => GashesOn && !tornBroken && !limbsBroken && tornMat != null && partErrors <= 3;

    // one body's slices: those cut part way that we don't know yet
    private void ScanPartCuts(RagdollBody b, CutBody cb, float now)
    {
        var slices = cb?.Slices;
        if (slices == null || slices.Count == 0) return;
        for (int i = 0; i < slices.Count; i++)
        {
            var c = slices[i];
            if (c == null) continue;
            long key = PartKey(b.Pointer, b.Id, c.Id);
            if (partSeen.ContainsKey(key)) continue;
            if (c.Split || c.Detached) { partSeen[key] = now; continue; }
            if (!c.HasCut) continue;
            partSeen[key] = now;
            if (partSeen.Count > 4000) partSeen.Clear();
            StartPartCut(b, cb, c, now);
        }
    }

    // (from OnCutDrawn: the game has just built its cut mesh) a new slice part way through covered in that same frame
    internal void PartCutsOnBuilt(CutBody cb)
    {
        if (!PartCutsOn) return;
        try
        {
            var b = cb.Body;
            if (b == null || b.Pointer == OwnBody()) return;
            ScanPartCuts(b, cb, Time.time);
        }
        catch (Exception e) { if (partErrors++ < 3) Plugin.L.LogWarning($"Sanguine: cuts part way through: {(partErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    // gone right through: its walls and the cover under them stay till the clean ends of ours are there (at most 0.8 s)
    private void MarkThrough(SlotCut pc, float now)
    {
        if (pc.Through) return;
        pc.Through = true;
        pc.ThroughAt = now;
        pc.EndsBefore = EndsOf(pc.Body);
    }
    private bool InThroughGrace(SlotCut pc, float now) => pc.Rim != null && now - pc.ThroughAt < 0.8f && now >= pc.ThroughAt && EndsOf(pc.Body) <= pc.EndsBefore;
    private int EndsOf(IntPtr body)
    {
        int n = 0;
        foreach (var c in covers) if (c.Cut == null && c.Rim != null && c.Body == body) n++;
        return n;
    }

    private void DropPartCut(int i)
    {
        var pc = partCuts[i];
        partCuts.RemoveAt(i);
        DropSawGash(pc);
        if (pc.Rim != null) { rims.Remove(pc.Rim); DropRim(pc.Rim); pc.Rim = null; }
        // (its cover goes with it in UpdateCovers: the game draws its own walls again, or its clean ends come)
    }

    private void StartPartCut(RagdollBody b, CutBody cb, CutBody.Slice c, float now)
    {
        var part = c.Part;
        if (part == null || part.Body == null || OwnChopNow(b, now)) return;
        // (a blade's: the game's own melee cut, or one made while a blade is in hand)
        bool melee = false;
        try { melee = c.Melee934; } catch { }
        if (!melee && !BladeInHand() && !SawNow(b, now)) return;
        var region = part.Region;
        int kind;
        string why = null;
        SlicePlane(c, part, out Vector3 wp, out Vector3 wn);
        if (!IsFiniteV(wp) || !IsFiniteV(wn) || wn.sqrMagnitude < 0.5f) return;
        if (region == BodyRegion.UpperArm || region == BodyRegion.Forearm || region == BodyRegion.Thigh || region == BodyRegion.Shin) kind = 0;
        else if (region == BodyRegion.Pelvis) kind = 3;
        else if (region == BodyRegion.Chest || region == BodyRegion.Head)
        {
            kind = region == BodyRegion.Chest ? 2 : -1;
            var hz = b.Head;
            if (hz != null && hz.Body != null)
            {
                HeadFrame(b, hz, out Vector3 hc, out _, out Vector3 up, out _);
                float under = -Dot(wp - hc, up);
                if (region == BodyRegion.Head && under < 0.055f) why = "into his skull (the emptied skull of the game's cut stays)";
                else if (region == BodyRegion.Head || under < 0.17f) kind = 1;
            }
            else if (kind < 0) why = "no head";
        }
        else { kind = -1; why = $"a {region}"; }
        if (why == null && kind < 0) why = $"a {region}";
        if (why == null && kind >= 2 && !Trunk(b, out _)) why = "his trunk's frame unknown";
        if (why != null)
        {
            if (Settings.DebugLog.Value && partLogs++ < 30) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {part.name} cut part way through: the game's own walls ({why})");
            return;
        }
        // the plane in the cut mesh's rest space, through the bone of the piece it is in
        var smr = cb.CutSmr;
        var mesh = smr != null ? smr.sharedMesh : null;
        if (mesh == null) return;
        var bones = smr.bones;
        var binds = mesh.bindposes;
        var seg = part.SegmentBodyAt(wp) ?? part.Body;
        int si = cb.BoneOf(seg);
        if (bones == null || binds == null || si < 0 || si >= bones.Length || si >= binds.Length || bones[si] == null) return;
        var bt = bones[si];
        var back = new Pose3(binds[si].inverse);
        Vector3 Rest(Vector3 w) => back.Point(bt.InverseTransformPoint(w));
        Vector3 RestWay(Vector3 w) => Unit(back.Way(bt.InverseTransformDirection(w)));
        var pc = new SlotCut
        {
            B = b, Body = b.Pointer, Id = b.Id, SliceId = c.Id, S = c, Zone = part, Kind = kind, Born = now, Seed = 0.05f + 0.9f * Rand(),
            P = Rest(wp), N = RestWay(wn), Reach = kind >= 2 ? 0.32f : kind == 1 ? 0.14f : 0.16f
        };
        // the bone it may reach: a limb's runs from its joint to the next one's; his neck's backbone a little behind its middle
        try
        {
            if (kind == 0)
            {
                Vector3 top = default, bottom = default;
                bool hasTop = false, hasBottom = false;
                var j = part.Joint;
                if (j != null && !j.WasCollected) { top = j.transform.TransformPoint(j.anchor); hasTop = true; }
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count && !hasBottom; i++)
                {
                    var z = parts[i];
                    if (z == null || z.Body == null || z.Pointer == part.Pointer) continue;
                    var zj = z.Joint;
                    if (zj == null || zj.WasCollected || zj.connectedBody == null || zj.connectedBody.Pointer != part.Body.Pointer) continue;
                    bottom = zj.transform.TransformPoint(zj.anchor); hasBottom = true;
                }
                Vector3 cm = part.Body.worldCenterOfMass;
                if (!hasTop && hasBottom) { top = cm + (cm - bottom); hasTop = true; }
                if (hasTop && !hasBottom) { bottom = cm + (cm - top); hasBottom = true; }
                if (hasTop && hasBottom && (top - bottom).magnitude > 0.08f)
                {
                    pc.BoneA = Rest(top); pc.BoneB = Rest(bottom);
                    pc.BoneR = region == BodyRegion.Thigh ? 0.0135f : region == BodyRegion.UpperArm ? 0.011f : region == BodyRegion.Shin ? 0.0115f : 0.0085f;
                }
            }
            else if (kind == 1 && Trunk(b, out var nf))
            {
                var hj = b.Head?.Joint;
                Vector3 at = hj != null && !hj.WasCollected ? (Vector3)hj.transform.TransformPoint(hj.anchor) : wp;
                at -= nf.Fwd * 0.012f;
                pc.BoneA = Rest(at + nf.Up * 0.06f); pc.BoneB = Rest(at - nf.Up * 0.14f); pc.BoneR = 0.0125f;
            }
            else if (kind >= 2 && Trunk(b, out var tf))
            {
                Vector3 mid = kind == 2 ? tf.Chest : tf.Pelvis, bk = tf.Fwd * -1f;
                pc.SecO = mid; pc.SecR = tf.Right; pc.SecU = tf.Up; pc.SecB = bk;
                Vector4 In(OrganKind k) { var w = OrganAt(b, k, tf) - mid; return new Vector4(Dot(w, tf.Right), Dot(w, tf.Up), Dot(w, bk), 1f); }
                try { pc.Org = new[] { In(OrganKind.Heart), In(OrganKind.Liver), In(OrganKind.Stomach), In(OrganKind.KidneyL), In(OrganKind.KidneyR) }; } catch { pc.Org = null; }
            }
        }
        catch { pc.BoneR = 0f; }
        partCuts.Add(pc);
        // the game's walls out from under ours, and ours made from them (FlowCore.Limbs.Hide.cs): now, and whenever it builds them anew
        var cover = new EndCover { B = b, Body = b.Pointer, Id = b.Id, Cut = pc, P = pc.P, N = pc.N, R = pc.Reach, Face = true };
        pc.Cover = cover;
        covers.Add(cover);
        StripUnder(b, cb, false, true);
        partCutsMadeSinceLog++;
        if (Settings.DebugLog.Value && partLogs++ < 30)
        {
            int count = 0, cut = 0;
            try { count = c.Count; cut = c.CutCount; } catch { }
            Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {(kind == 1 ? "neck" : part.name)} cut part way through by a blade (slice {c.Id}, {cut} of {count} cells cut, {(melee ? "the game's melee cut" : "a blade in hand")}): " +
                             (pc.Rim != null ? $"its walls drawn by us ({pc.Walls} of the game's triangles, {pc.Sub}x finer -> {pc.Rim.Part.P.Count} points; his skin along {(pc.Lips < 0 ? "NONE (fat along all)" : pc.Lips.ToString())} of its edges, {pc.Ends} inside him{(pc.BoneR > 0f ? $"; bone {pc.BoneR * 200f:0.0} cm thick" : kind >= 2 ? "; his insides by where they are" : "")})" : "no walls of the game's found there yet"));
        }
    }

    // (from StripMesh, the game's cut mesh: what it has just taken out for a cut part way through) its walls ours: made anew if they
    // changed. rebuilt: the game built that mesh anew (else it was only looked at again, and walls taken out before aren't in it)
    private void PartWallsTaken(RagdollBody b, Mesh mesh, SkinnedMeshRenderer smr, bool[] isFace, int nv, float now, bool rebuilt)
    {
        foreach (var c in coversOf)
        {
            var pc = c.Cut;
            if (pc == null || pc.Through) continue;
            if (pc.HeadFace && !OfMain(mesh)) continue;      // (176: its twin has the same faces)
            int n = pc.GotI.Count / 3;
            if (n == 0)
            {
                // (the game has no walls there now: none of ours either)
                if (rebuilt && pc.Rim != null) { rims.Remove(pc.Rim); DropRim(pc.Rim); pc.Rim = null; pc.Built = 0; if (pc.HeadFace) pc.Born = now - 9f; }
                continue;
            }
            long sig = n * 7919L;
            for (int i = 0; i < pc.GotP.Count; i += 7) { var p = pc.GotP[i]; sig = sig * 31 + (long)MathF.Round(p.x * 2000f) * 3 + (long)MathF.Round(p.y * 2000f) * 5 + (long)MathF.Round(p.z * 2000f) * 7; }
            if (sig == pc.Built && pc.Rim != null) continue;
            bool again = pc.Rim != null;
            pc.Built = sig;
            partWallsTakenSinceLog += n;
            try { BuildPartWalls(pc, b, mesh, smr, isFace, nv, now); }
            catch (Exception e) { if (partErrors++ < 3) Plugin.L.LogWarning($"Sanguine: walls of a cut part way through: {(partErrors == 1 ? e.ToString() : e.Message)}"); }
            if (again && pc.Rim != null) partCutsRemadeSinceLog++;
        }
    }

    private static long Cell(Vector3 p, float s) => ((long)MathF.Floor(p.x / s) & 0x1FFFFF) << 42 | ((long)MathF.Floor(p.y / s) & 0x1FFFFF) << 21 | ((long)MathF.Floor(p.z / s) & 0x1FFFFF);

    private void BuildPartWalls(SlotCut pc, RagdollBody b, Mesh mesh, SkinnedMeshRenderer smr, bool[] isFace, int nv, float now)
    {
        int nt = pc.GotI.Count / 3;
        var bones = smr.bones;
        var binds = mesh.bindposes;
        // the bone most of it goes with
        var votes = new Dictionary<int, int>();
        foreach (int k in pc.GotBone) votes[k] = (votes.TryGetValue(k, out int v) ? v : 0) + 1;
        int bi = -1, most = 0;
        foreach (var kv in votes) if (kv.Value > most && kv.Key >= 0 && bones != null && kv.Key < bones.Length && binds != null && kv.Key < binds.Length && bones[kv.Key] != null) { most = kv.Value; bi = kv.Key; }
        if (bi < 0) return;
        // where his skin is: points of the parts that aren't cut faces, near the cut (the walls meet his skin along the cut's lips)
        const float CellS = 0.0015f;
        var skinCells = new HashSet<long>();
        float far = pc.Reach + 0.05f;
        for (int s = 0; s < isFace.Length; s++)
        {
            if (isFace[s]) continue;
            var tri = mesh.GetTriangles(s);
            int n = tri != null ? tri.Length : 0;
            if (n < 3) continue;
            ReadOut(tri, ref hideT, n);
            for (int i = 0; i < n; i++)
            {
                int k = hideT[i];
                if ((uint)k >= (uint)nv) continue;
                var p = (Vector3)hideV[k];
                if ((p - pc.P).sqrMagnitude > far * far) continue;
                skinCells.Add(Cell(p, CellS));
            }
        }
        bool OnSkin(Vector3 p)
        {
            long x = (long)MathF.Floor(p.x / CellS), y = (long)MathF.Floor(p.y / CellS), z = (long)MathF.Floor(p.z / CellS);
            for (long a = -1; a <= 1; a++) for (long c = -1; c <= 1; c++) for (long d = -1; d <= 1; d++)
                if (skinCells.Contains(((x + a) & 0x1FFFFF) << 42 | ((y + c) & 0x1FFFFF) << 21 | ((z + d) & 0x1FFFFF))) return true;
            return false;
        }
        // its outline: edges of one triangle only; those along his skin are its lips (fat there), the rest ends inside him
        var edges = new Dictionary<long, int>();
        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        for (int t = 0; t < nt; t++)
            for (int e = 0; e < 3; e++)
            {
                long k = Key(pc.GotI[t * 3 + e], pc.GotI[t * 3 + (e + 1) % 3]);
                edges[k] = edges.TryGetValue(k, out int had) ? had + 1 : 1;
            }
        var lipA = new List<Vector3>(); var lipB = new List<Vector3>();
        var endA = new List<Vector3>(); var endB = new List<Vector3>();
        var lipPts = new List<Vector3>();
        float edgeSum = 0f; int edgeN = 0;
        for (int t = 0; t < nt; t++)
            for (int e = 0; e < 3; e++)
            {
                int ia = t * 3 + e, ib = t * 3 + (e + 1) % 3;
                Vector3 a = pc.GotP[ia], c = pc.GotP[ib];
                edgeSum += (c - a).magnitude; edgeN++;
                if (edges[Key(pc.GotI[ia], pc.GotI[ib])] != 1) continue;
                if (OnSkin(a) && OnSkin(c)) { lipA.Add(a); lipB.Add(c); lipPts.Add(a); }
                else { endA.Add(a); endB.Add(c); }
            }
        bool lipsFound = lipA.Count > 0;
        if (!lipsFound) { lipA.AddRange(endA); lipB.AddRange(endB); }
        // made finer: each triangle in sub x sub, ~5 mm a side (no seams: the same steps on every triangle; 176: a head's ~2.5 mm, for its thin layers)
        float mean = edgeN > 0 ? edgeSum / edgeN : 0.01f;
        int sub = Math.Clamp((int)MathF.Ceiling(mean / (pc.HeadFace ? 0.0025f : 0.005f)), 1, pc.HeadFace ? 12 : 6);
        while (sub > 1 && nt * (sub + 1) * (sub + 2) / 2 > 36000) sub--;
        var m = new TornHead.Part();
        bool trunk = pc.Kind is 2 or 3;
        float br = pc.BoneR;
        var inHole = pc.HeadFace ? new bool[(sub + 1) * (sub + 2) / 2] : null;
        if (pc.HeadFace) KeepHeadFace(pc, bi, bones[bi]);
        for (int t = 0; t < nt; t++)
        {
            Vector3 a = pc.GotP[t * 3], b2 = pc.GotP[t * 3 + 1], c2 = pc.GotP[t * 3 + 2];
            Vector3 na = pc.GotN[t * 3], nb = pc.GotN[t * 3 + 1], nc = pc.GotN[t * 3 + 2];
            int first = m.P.Count;
            for (int i = 0; i <= sub; i++)
                for (int j = 0; j <= sub - i; j++)
                {
                    float u = i / (float)sub, v = j / (float)sub, w = 1f - u - v;
                    Vector3 p = a * w + b2 * u + c2 * v, nn = na * w + nb * u + nc * v;
                    float edge = 9f;
                    for (int q = 0; q < lipA.Count; q++) edge = Math.Min(edge, ToSegment(p, lipA[q], lipB[q]));
                    if (edge > 8f) edge = 0.02f;
                    float kindAt = 1f, at = trunk ? Math.Max(0.0004f, edge) : Math.Max(0.0004f, edge);
                    if (br > 0f)
                    {
                        float db = ToSegment(p, pc.BoneA, pc.BoneB);
                        if (db < br) { kindAt = db < br * 0.68f ? 3f : 2f; at = kindAt == 2f ? 0.004f : 0f; }
                    }
                    float sky = 1f - 0.5f * Math.Clamp(edge / 0.05f, 0f, 1f);
                    if (pc.HeadFace) HeadLayers(pc, ref p, edge, ref kindAt, ref at, ref sky, out inHole[m.P.Count - first]);
                    int k = m.Add(p, kindAt, at, 0f, sky);
                    m.N[k] = nn.sqrMagnitude > 1e-10f ? Unit(nn) : pc.N;
                }
            int Ix(int i, int j) => first + i * (sub + 1) - i * (i - 1) / 2 + j;
            void Tri3(int a3, int b3, int c3)
            {
                if (inHole != null && inHole[a3 - first] && inHole[b3 - first] && inHole[c3 - first]) return;      // (176: the hole his brain was in)
                m.T.Add(a3); m.T.Add(b3); m.T.Add(c3);
            }
            for (int i = 0; i < sub; i++)
                for (int j = 0; j < sub - i; j++)
                {
                    Tri3(Ix(i, j), Ix(i + 1, j), Ix(i, j + 1));
                    if (j < sub - 1 - i) Tri3(Ix(i + 1, j), Ix(i + 1, j + 1), Ix(i, j + 1));
                }
        }
        for (int i = 0; i < lipPts.Count; i += Math.Max(1, lipPts.Count / 12)) m.Tips.Add(lipPts[i]);
        if (m.Tips.Count == 0 && m.P.Count > 0) m.Tips.Add(m.P[0]);
        // in its bone's space, as a cut end of ours (clean: fat along his skin, the bone cut flat; his trunk: his insides by where they are)
        var bone = bones[bi];
        var bind = binds[bi];
        var to = new Pose3(bind);
        Into(m, to);
        if (pc.Rim != null) { rims.Remove(pc.Rim); DropRim(pc.Rim); pc.Rim = null; }
        var r = new TornRim
        {
            Zone = pc.Zone, Of = b, Down = bone.InverseTransformDirection(Vector3.down), Soak = 0.12f, CutEnd = true, Way = to.Way(pc.N), Bind = bind, Bone = bone,
            Body = b.Pointer, Id = pc.Id, At = to.Point(pc.P), Out = Unit(to.Way(pc.N)), Seed = pc.Seed, Born = pc.Born, Skin = SkinColor(b), Pulses = 0, PulseAt = now + 9999f, DripAt = now + 0.4f
        };
        if (trunk && Dot(pc.SecU, pc.SecU) > 0.5f)
        {
            Vector3 O = bone.InverseTransformPoint(pc.SecO), R = Unit(bone.InverseTransformDirection(pc.SecR)), U = Unit(bone.InverseTransformDirection(pc.SecU)), B = Unit(bone.InverseTransformDirection(pc.SecB));
            int tk = pc.Kind == 2 ? 1 : 2;
            r.Trunk = tk;
            r.Sec0 = new Vector4(O.x, O.y, O.z, tk);
            r.Sec1 = new Vector4(R.x, R.y, R.z, pc.Seed);
            r.Sec2 = new Vector4(U.x, U.y, U.z, tk == 1 ? 0.11f : 0.105f);
            r.Sec3 = new Vector4(B.x, B.y, B.z, tk == 1 ? 0.042f : 0.029f);
            r.Org = new Vector4[5];
            if (pc.Org != null) for (int i = 0; i < 5 && i < pc.Org.Length; i++) r.Org[i] = pc.Org[i];
        }
        MakeRim(r, m);
        RimLook(r, 0f);
        pc.Rim = r;
        pc.Made++;
        pc.Walls = nt;
        if (Settings.DebugLog.Value && partLogs++ < 30 && pc.Made > 1)
            Plugin.L.LogInfo($"Sanguine: body {pc.Id}'s cut part way through (slice {pc.SliceId}) went on: its walls made anew ({nt} of the game's triangles, {sub}x finer, {m.P.Count} points; his skin along {lipA.Count} of {lipA.Count + endA.Count} of its edges{(lipsFound ? "" : ": NOT found, fat along all of them")})");
        pc.Lips = lipsFound ? lipA.Count : -1; pc.Ends = endA.Count; pc.Sub = sub;
        // (139) the chainsaw: a gash of ours in his skin along where it cut (FlowCore.Chainsaw.cs)
        if (lipsFound) try { ChainsawGash(pc, b, bone, to, lipPts, now); } catch (Exception e) { if (partErrors++ < 3) Plugin.L.LogWarning($"Sanguine: a chainsaw's gash: {e.Message}"); }
    }

    private string PartCutStatus()
        => $"{ChainsawStatus()}; cuts part way through with walls of ours {partCuts.Count} (made {partCutsMadeSinceLog}, made anew {partCutsRemadeSinceLog}, went right through {partCutsThroughSinceLog}; the game's wall triangles taken {partWallsTakenSinceLog})";
    private void PartCutStatusReset() { ChainsawStatusReset(); partCutsMadeSinceLog = partCutsRemadeSinceLog = partCutsThroughSinceLog = partWallsTakenSinceLog = 0; }
}
