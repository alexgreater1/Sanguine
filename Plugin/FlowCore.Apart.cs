using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (152) Owner: "The lava stretching bug still happens", "When his arm falls off with a fall, it sometimes stretches, along with his torso
/// stretching occasionally". The log's stretch watch had it: triangles of the game's skin with their corners on two pieces that had come apart
/// (or on one put away) stayed drawn between them: in his whole skin for the first frames after a cut (3x: his arm in a fall), in the cut mesh
/// and its copy for as long as nothing of ours looked there (up to 500x). They were only taken out beside cut ends of ours (Limbs.Hide.cs), and
/// parts put away only out of the cut mesh (StripGone): somebody melted without ever being cut has none, his whole skin is drawn.
/// So: a body that was cut, torn, or had a part put away is looked at as it is drawn (every frame for 2.5 s, then now and then while it moves):
/// what has a corner on a part put away goes, and what spans two pieces and is drawn stretched goes, wherever it is and whichever mesh it is in.
/// Pieces: by their joints (RootOf). His whole skin is kept as it was (SaveWhole) and given back when nothing of him is apart any more.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class ApartBody { public RagdollBody B; public int Id; public long Sig; public float Until, NextAt; public int Taken, Off; public bool Whole, Crushed; public bool Said; public float Longest, LongestRest; public string Where = ""; }
    private readonly Dictionary<IntPtr, ApartBody> inPieces = new();
    private readonly List<IntPtr> inPiecesGone = new();
    private int apartErrors, apartLogs, apartLooksSinceLog, apartWholeSinceLog, apartCutSinceLog, apartCopySinceLog, apartLateSinceLog, apartTurn, apartFrame = -1;

    // a mesh of the game's as it was read last (its points and weights only change when it is built anew)
    private sealed class MeshRest { public long Sig; public int N, Used, Bones; public float ReadAt; public Vector3[] V = new Vector3[0]; public BoneW[] W = new BoneW[0]; public int[][] T; public Matrix4x4[] Binds; }
    private readonly Dictionary<IntPtr, MeshRest> meshRests = new();
    private Vector3[] apWorld = new Vector3[0];
    private float[] apScale = new float[0];
    private int[] apGroup = new int[0];                      // the piece its corner is on; -1 several, -2 on a part put away
    private readonly Dictionary<IntPtr, int> apGroupOf = new();

    internal static float skinSplitAt = -1f;                 // (170) the game gave the skin of a piece to a bone of its own, last (GameHooks)
    internal static int SkinSplitHooks;
    private static readonly HashSet<IntPtr> jointsLetGo = new();
    // every joint of his to this part let go of: it is put away, and what hung on it would be drawn after it (the game's joints set a part back to
    // where it hangs when it is more than 1.8 cm off, however light the other end is: "Carl glitches out and teleports away")
    private static void LetGoOf(RagdollBody b, Rigidbody rb)
    {
        if (b == null || rb == null) return;
        try
        {
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Free(z.Joint, z.Body);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) Free(q.Joint, q.Body);
            }
            void Free(ConfigurableJoint j, Rigidbody own)
            {
                if (j == null || j.WasCollected) return;
                var con = j.connectedBody;
                if (con == null) return;
                bool mine = own != null && own.Pointer == rb.Pointer;
                if (!mine && con.Pointer != rb.Pointer) return;
                FreeJoint(j);
            }
        }
        catch { }
    }
    private static void FreeJoint(ConfigurableJoint j)
    {
        j.projectionMode = JointProjectionMode.None;
        LetGo(j);
    }

    private void UpdateApart(float now)
    {
        if (apartErrors > 3) return;
        try
        {
            IntPtr own = OwnBody();
            int f = Time.frameCount;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                inPieces.TryGetValue(b.Pointer, out var a);
                int id = b.Id;
                if (a != null && a.Id != id) { inPieces.Remove(b.Pointer); a = null; }
                // what has come off or been put away so far
                long sig = 0;
                var slices = HumanoidCut.Of(b)?.Slices;
                if (slices != null) sig += slices.Count;
                foreach (var g in goneParts) if (g.B != null && g.B.Pointer == b.Pointer) sig += 1000;
                if (a == null || (f + id & 3) == 0)
                {
                    int off = 0;
                    var sites = HumanoidSever.For(b)?.Sites;
                    for (int i = 0; sites != null && i < sites.Count; i++) if (sites[i] != null && sites[i].Separated) off++;
                    if (a != null) a.Off = off; else if (off > 0) sig += off * 1000000L;
                }
                if (a != null) sig += a.Off * 1000000L;
                // (158) nothing of ours or the game's says so, but parts of him hang on nothing that holds the rest: a leg the train's wheels took was
                // drawn stretched to the rest of him 4 m off for as long as he lay there (nothing looked at him any more)
                // (177) a body a machine is crushing: its parts are shoved apart faster than their joints pull them back, and his skin was drawn out between them
                bool crushed = PressedLately(id, now, 1.2f);
                if (sig == 0) { if (a != null) sig = a.Sig; else if (crushed) sig = 700; else if ((f + id * 7) % 45 == 0) sig = ApartNow(b); }
                if (sig == 0) continue;
                if (a == null)
                {
                    if (inPieces.Count > 64) inPieces.Clear();
                    inPieces[b.Pointer] = a = new ApartBody { B = b, Id = id };
                    a.Off = (int)(sig / 1000000L);
                }
                a.Crushed = crushed;
                if (a.Sig != sig) { a.Sig = sig; a.Until = now + 2.5f; }
                if (crushed) a.Until = Math.Max(a.Until, now + 1.2f);
                // (176: each frame for 0.8 s after something came off, then every third till those 2.5 s are over: four meshes with all their bones a look)
                if (now <= a.Until && now > a.Until - 1.7f && (f + id) % 3 != 0) continue;
                if (now > a.Until && (now < a.NextAt || !StirsNow(b))) { if (now >= a.NextAt) a.NextAt = now + 0.4f; continue; }
                a.NextAt = now + 0.4f + 0.2f * Rand();
                StripApart(a, false);
            }
            if ((f & 63) == 0)
            {
                inPiecesGone.Clear();
                foreach (var kv in inPieces) if (kv.Value.B == null || kv.Value.B.WasCollected || kv.Value.B.Pointer != kv.Key) inPiecesGone.Add(kv.Key);
                foreach (var k in inPiecesGone) inPieces.Remove(k);
                if (meshRests.Count > 48) meshRests.Clear();
            }
        }
        catch (Exception e) { ApartFail(e); }
    }
    private readonly HashSet<IntPtr> pieceRoots = new();
    private long ApartNow(RagdollBody b)
    {
        pieceRoots.Clear();
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null || z.Body == null) continue;
            var r = RootOf(b, z.Body.transform);
            if (r != IntPtr.Zero) pieceRoots.Add(r);
        }
        return pieceRoots.Count > 1 ? 500 + pieceRoots.Count : 0;
    }
    // (his whole skin was given back as the game had it: looked at again)
    private void ApartAgain(RagdollBody b) { if (b != null && inPieces.TryGetValue(b.Pointer, out var a)) a.Until = Math.Max(a.Until, Time.time + 1f); }
    private void ApartFail(Exception e)
    {
        if (++apartErrors < 3) Plugin.L.LogWarning($"Sanguine: skin stretched between pieces: {e}");
        else if (apartErrors == 4) Plugin.L.LogWarning($"Sanguine: skin stretched between pieces is no longer looked for: {e.Message}");
    }

    // right before a camera draws: what the game built since our look
    private static void ApartPreCull()
    {
        var s = self;
        if (s == null || s.inPieces.Count == 0 || s.apartErrors > 3) return;
        int f = Time.frameCount;
        if (f == s.apartFrame) return;
        s.apartFrame = f;
        try
        {
            float now = Time.time;
            foreach (var kv in s.inPieces)
            {
                var a = kv.Value;
                if (now > a.Until || a.B == null || a.B.WasCollected) continue;
                s.StripApart(a, true);
            }
        }
        catch (Exception e) { s.ApartFail(e); }
    }

    private static bool StirsNow(RagdollBody b)
    {
        try
        {
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                if (z.Body != null && !z.Body.IsSleeping()) return true;
                int k = 0;
                for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null && !q.Body.IsSleeping()) return true;
            }
        }
        catch { }
        return false;
    }

    // late: only meshes that are not as they were left (the game built them since)
    private void StripApart(ApartBody a, bool late)
    {
        long from = TookFrom();
        StripApartNow(a, late);
        Took("skin between his pieces looked at", from);
    }
    private void StripApartNow(ApartBody a, bool late)
    {
        var b = a.B;
        apartLooksSinceLog += late ? 0 : 1;
        apGroupOf.Clear();
        int took = 0;
        try
        {
            var ws = b.Skin;
            var wm = ws != null ? ws.sharedMesh : null;
            if (wm != null && ws.enabled && WholeIsHis(b, wm)) { int n = Strip(ws, wm, true, "whole skin"); took += n; apartWholeSinceLog += n; }
        }
        catch (Exception e) { ApartFail(e); }
        var cb = HumanoidCut.Of(b);
        if (cb != null)
        {
            void One(SkinnedMeshRenderer r, string what, bool copy)
            {
                if (r == null || r.WasCollected) return;
                var m = r.sharedMesh;
                if (m == null) return;
                int n = Strip(r, m, false, what);
                took += n;
                if (copy) apartCopySinceLog += n; else apartCutSinceLog += n;
            }
            try { One(cb.CutSmr, "cut mesh", false); } catch (Exception e) { ApartFail(e); }
            try { One(cb.ExtrasSmr938, "copy of its cut faces", true); } catch (Exception e) { ApartFail(e); }
            try { One(cb.InsideSmr936, "inside", true); } catch (Exception e) { ApartFail(e); }
        }
        // (185) and his clothes
        try { foreach (var (r, m) in ClothesOf(b)) { int n = Strip(r, m, false, "clothes"); took += n; apartClothSinceLog += n; } } catch (Exception e) { ApartFail(e); }
        if (took == 0) return;
        a.Taken += took;
        if (late) apartLateSinceLog += took;
        if (Settings.DebugLog.Value && !a.Said && apartLogs++ < 30)
        {
            a.Said = true;
            Plugin.L.LogInfo($"Sanguine: body {a.Id}: the game's skin drawn out between his pieces taken out ({took} triangles; the longest {a.LongestRest * 100f:0.0} cm across, drawn {a.Longest * 100f:0} cm, in his {a.Where}){(late ? ", right before it was drawn" : "")}");
        }

        int Strip(SkinnedMeshRenderer r, Mesh m, bool whole, string what)
        {
            long sig = MeshSig(m);
            if (!meshRests.TryGetValue(m.Pointer, out var rest)) meshRests[m.Pointer] = rest = new MeshRest { Sig = sig + 1 };
            // (170: a piece coming off: the game gives its skin to a new bone of its own (FracturePiece.SkinSplit) in the mesh that was there, with not a
            // triangle more or less: read before that, it went by the old bones, and a thigh the claw pulled off stayed drawn 110 cm long)
            var bones = r.bones;
            int nbNow = bones != null ? bones.Length : 0;
            bool built = rest.Sig != sig || rest.Bones != nbNow || skinSplitAt > rest.ReadAt || (!late && Time.time > rest.ReadAt + (whole ? 0.08f : 0.3f)) || Time.time < rest.ReadAt;
            if (late && !built) return 0;
            if (built)
            {
                rest.N = m.vertexCount;
                rest.Bones = nbNow; rest.ReadAt = Time.time;
                rest.T = null;
                var bw = m.boneWeights;
                if (rest.N <= 0 || bw == null || bw.Length != rest.N) { rest.N = 0; rest.Sig = sig; return 0; }
                ReadOut(m.vertices, ref rest.V, rest.N);
                ReadOut(bw, ref rest.W, rest.N);
                int subs = m.subMeshCount;
                var t = new int[subs][];
                for (int s = 0; s < subs; s++)
                {
                    var tri = m.GetTriangles(s);
                    int nt = tri != null ? tri.Length : 0;
                    var into = new int[nt];
                    if (nt > 0) ReadOut(tri, ref into, nt);
                    t[s] = into;
                }
                rest.T = t;
                var bp = m.bindposes;
                rest.Binds = new Matrix4x4[bp != null ? bp.Length : 0];
                for (int k = 0; k < rest.Binds.Length; k++) rest.Binds[k] = bp[k];
                rest.Sig = sig;
            }
            if (rest.N <= 0 || rest.T == null) return 0;
            int nv = rest.N;
            int nb = Math.Min(nbNow, rest.Binds.Length);
            if (nb == 0) return 0;
            // each bone: where it is, and which piece it goes with
            var M = new Pose3[nb];
            var piece = new int[nb];                         // 0 = not known (none of his parts), -2 = put away
            var sc = new float[nb];
            int first = 0;
            bool several = false, wide = false;
            Vector3 seen0 = default; bool any0 = false;
            for (int k = 0; k < nb; k++)
            {
                var t = bones[k];
                if (t == null) { piece[k] = -3; continue; }
                M[k] = new Pose3(t.localToWorldMatrix * rest.Binds[k]);
                sc[k] = M[k].Way(new Vector3(1f, 0f, 0f)).magnitude;
                int p = PieceOf(b, t);
                piece[k] = p;
                // (157: bones farther apart than he is long: something of him is drawn across the gap, whatever hangs together)
                Vector3 bp0 = t.position;
                if (!any0) { any0 = true; seen0 = bp0; } else if ((bp0 - seen0).sqrMagnitude > 1.3f * 1.3f) wide = true;
                if (p == -2) several = true;
                else if (p > 0) { if (first == 0) first = p; else if (first != p) several = true; }
            }
            if (a.Crushed) wide = true;                      // (177: also what no skin does within one piece: three times its size and over 15 cm)
            if (!several && !wide) return 0;
            if (apWorld.Length < nv) { int n = Math.Max(nv, apWorld.Length * 2); apWorld = new Vector3[n]; apScale = new float[n]; apGroup = new int[n]; }
            var W = rest.W; var V = rest.V;
            for (int v = 0; v < nv; v++)
            {
                var w = W[v];
                float gone = 0f;
                int g = 0;
                Of(w.I0, w.W0); Of(w.I1, w.W1); Of(w.I2, w.W2); Of(w.I3, w.W3);
                void Of(int k, float wt)
                {
                    if (wt < 0.02f || (uint)k >= (uint)nb) return;
                    int p = piece[k];
                    if (p == -2) gone += wt;
                    if (p == 0 || p == -3) return;
                    if (g == 0) g = p; else if (g != p) g = -1;
                }
                apGroup[v] = gone > 0.3f ? -2 : g;
                apScale[v] = -1f;                            // (its place only worked out when asked for)
            }
            int taken = 0;
            bool kept = !whole;
            for (int s = 0; s < rest.T.Length; s++)
            {
                var T = rest.T[s];
                List<int> left = null;
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    int ia = T[i], ib = T[i + 1], ic = T[i + 2];
                    bool drop = false;
                    if ((uint)ia < (uint)nv && (uint)ib < (uint)nv && (uint)ic < (uint)nv)
                    {
                        int ga = apGroup[ia], gb = apGroup[ib], gc = apGroup[ic];
                        bool apart = ga == -1 || gb == -1 || gc == -1 || Differ(ga, gb) || Differ(gb, gc) || Differ(ga, gc);
                        if (ga == -2 || gb == -2 || gc == -2) drop = true;
                        else if (apart || wide)
                        {
                            Vector3 w0 = At(ia), w1 = At(ib), w2 = At(ic);
                            if (IsFiniteV(w0) && IsFiniteV(w1) && IsFiniteV(w2))
                            {
                                float had = Math.Max((V[ib] - V[ia]).magnitude, Math.Max((V[ic] - V[ib]).magnitude, (V[ia] - V[ic]).magnitude)) * Math.Max(apScale[ia], Math.Max(apScale[ib], apScale[ic]));
                                float drawn = Math.Max((w1 - w0).magnitude, Math.Max((w2 - w1).magnitude, (w0 - w2).magnitude));
                                // (157: on one piece, or on bones we know nothing of: only what no skin does, three times its size and over 15 cm)
                                if (apart ? drawn > 0.02f && drawn > had * 1.7f : drawn > 0.15f && drawn > had * 3f)
                                {
                                    drop = true;
                                    if (drawn > a.Longest) { a.Longest = drawn; a.LongestRest = had; a.Where = what; }
                                }
                            }
                        }
                    }
                    if (drop)
                    {
                        if (left == null) { left = new List<int>(T.Length); for (int k = 0; k < i; k++) left.Add(T[k]); }
                        taken++;
                        continue;
                    }
                    if (left != null) { left.Add(ia); left.Add(ib); left.Add(ic); }
                }
                if (left == null) continue;
                // (kept as the game had it, before the first of it goes; again when the game made it anew)
                if (!kept) { kept = true; a.Whole = true; if (!wholeSaved.ContainsKey(m.Pointer) || !(stripped.TryGetValue(m.Pointer, out var was) && was == sig)) SaveWhole(b, m); }
                var arr = left.ToArray();
                m.SetTriangles((Il2CppStructArray<int>)arr, s);
                rest.T[s] = arr;
            }
            if (taken == 0) return 0;
            long now1 = MeshSig(m);
            // (what Limbs.Hide.cs knows of it: as it left it, less what went here; not looked at by it yet: left for it to look)
            if (stripped.TryGetValue(m.Pointer, out var seen) ? seen == sig : whole) stripped[m.Pointer] = now1;
            rest.Sig = now1;
            return taken;

            static bool Differ(int x, int y) => x > 0 && y > 0 && x != y;
            Vector3 At(int v)
            {
                if (apScale[v] >= 0f) return apWorld[v];
                var w = W[v]; var p = V[v];
                Vector3 q = default; float sum = 0f, sz = 0f;
                Add(w.I0, w.W0); Add(w.I1, w.W1); Add(w.I2, w.W2); Add(w.I3, w.W3);
                void Add(int k, float wt) { if (wt <= 0f || (uint)k >= (uint)nb || piece[k] == -3) return; q += M[k].Point(p) * wt; sz += sc[k] * wt; sum += wt; }
                apWorld[v] = sum > 1e-4f ? q * (1f / sum) : new Vector3(float.NaN, float.NaN, float.NaN);
                apScale[v] = sum > 1e-4f ? sz / sum : 1f;
                return apWorld[v];
            }
        }
    }

    // which piece of him a bone goes with: a number per lot of parts still jointed; 0 not known, -2 put away
    private int PieceOf(RagdollBody b, Transform t)
    {
        if (apGroupOf.TryGetValue(t.Pointer, out int g)) return g;
        g = 0;
        var up = t;
        for (int i = 0; i < 5 && up != null; i++, up = up.parent)
        {
            if (goneParts.Count > 0 && IsAway(up)) { g = -2; break; }
            var root = RootOf(b, up);
            if (root == IntPtr.Zero) continue;
            if (!apGroupOf.TryGetValue(root + 1, out g)) apGroupOf[root + 1] = g = apGroupOf.Count + 1;      // (root + 1: no object's own address)
            break;
        }
        apGroupOf[t.Pointer] = g;
        return g;
    }

    private string ApartStatus()
    {
        string s = $"skin drawn out between his pieces taken out: whole skin {apartWholeSinceLog}, cut mesh {apartCutSinceLog}, its copy {apartCopySinceLog} triangles (right before it was drawn {apartLateSinceLog}; {inPieces.Count} bodies apart, looked at {apartLooksSinceLog}x{(apartErrors > 0 ? $", errors {apartErrors}" : "")})";
        apartWholeSinceLog = apartCutSinceLog = apartCopySinceLog = apartLateSinceLog = apartLooksSinceLog = 0;
        return s;
    }
}