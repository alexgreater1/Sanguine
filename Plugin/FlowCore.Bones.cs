using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Compound fractures of our own (151, owner: "The game has compound fractures that come out of his wounds normally, we should have our own compound
/// fractures instead of using the base games"; setting CompoundFractures). The game says where a broken bone comes out of him
/// (HumanoidInjuries.BoneEnds: a list per body, BoneEndsVersion counts its changes; Why 1 and Kind 2 = pushed out through the skin) and hangs a jagged tube
/// there (BoneEnds1040.drawn, the same order). Here that tube isn't drawn, and ours is instead: a snapped, splintered bone with its marrow and the meat it
/// tore through (OpenBone.cs), standing out of a small torn hole of ours (the look of an exit wound: OpenWound Kind 7). It goes with the same bone of his.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class BoneBreak
    {
        public int Part;
        public Vector3 At, Dir;                              // as the game has it (its frame)
        public GameObject Go;                                // the game's: not drawn while ours is there
        public Transform Frame;
        public TornRim Rim;                                  // ours; null = left to the game
        public bool Seen;
    }
    private sealed class BoneState { public IntPtr Body; public int Id, Version; public bool Missing; public float LookUntil; public readonly List<BoneBreak> Breaks = new(); }
    private readonly Dictionary<int, BoneState> boneStates = new();
    private readonly List<int> bonesGone = new();
    private readonly HashSet<(IntPtr, int)> bonesHere = new();
    private const float BoneInside = 0.030f;                 // how deep in him ours begins
    private int boneErrors, boneLogs, bonesMadeSinceLog, bonesLeftSinceLog, bonesDroppedSinceLog, bonesHiddenSinceLog, bonesPreCull = -1;
    private bool BonesOn => Settings.Gore(Settings.CompoundFractures) && tornMat != null && !tornBroken && boneErrors < 4;

    // every frame, and once more right before a camera draws (the game makes its own in its LateUpdate, which may come after ours)
    private void UpdateBones(float now)
    {
        if (boneErrors >= 4) return;
        if (!BonesOn) { if (boneStates.Count > 0) ClearBones(); return; }
        try
        {
            // (whose body is no longer on the level: from the list this goes through, not bodiesHere, which is only made now and then)
            bonesHere.Clear();
            foreach (var b in bodies) if (b != null && !b.WasCollected) bonesHere.Add((b.Pointer, b.Id));
            bonesGone.Clear();
            foreach (var kv in boneStates) if (!bonesHere.Contains((kv.Value.Body, kv.Key))) bonesGone.Add(kv.Key);
            foreach (int id in bonesGone) ForgetBones(id);
            if (bonesHere.Count == 0) return;
            IntPtr own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var inj = b.Injuries;
                if (inj == null) continue;
                int id = b.Id, version = inj.BoneEndsVersion;
                if (!boneStates.TryGetValue(id, out var st))
                {
                    if (version == 0) continue;
                    boneStates[id] = st = new BoneState { Body = b.Pointer, Id = id, Version = version - 1 };
                }
                if (st.Version != version) { st.Version = version; st.Missing = true; st.LookUntil = now + 0.6f; }
                if (st.Missing) { LookAtBones(b, st, inj, now); if (now > st.LookUntil) st.Missing = false; }
                for (int i = st.Breaks.Count - 1; i >= 0; i--) if (!KeepBone(st.Breaks[i])) st.Breaks.RemoveAt(i);
            }
        }
        catch (Exception e)
        {
            if (++boneErrors >= 4) { ClearBones(); Plugin.L.LogWarning($"Sanguine: broken bones of ours off (the game's shown again): {e}"); }
            else Plugin.L.LogWarning($"Sanguine: broken bones: {e.Message}");
        }
    }
    private static void BonesPreCull()
    {
        var s = self;
        if (s == null || s.boneStates.Count == 0 || Time.frameCount == s.bonesPreCull) return;
        s.bonesPreCull = Time.frameCount;
        s.UpdateBones(Time.time);
    }

    // what the game has sticking out of him now: ours made for what is new, taken away for what is gone
    private void LookAtBones(RagdollBody b, BoneState st, HumanoidInjuries inj, float now)
    {
        var list = inj.BoneEnds;
        int n = list != null ? list.Count : 0;
        var be = BoneEnds1040.Of(b);
        var drawn = be != null && !be.WasCollected ? be.drawn : null;
        // (not drawn by the game yet: the next look)
        if (n > 0 && (drawn == null || be.seen != inj.BoneEndsVersion)) return;
        st.Missing = false;
        foreach (var q in st.Breaks) q.Seen = false;
        for (int i = 0; i < n; i++)
        {
            var e = list[i];
            if (e.Why != 1 || e.Kind != 2) continue;
            var go = i < drawn.Count ? drawn[i] : null;
            if (go == null || go.WasCollected) { st.Missing = true; continue; }
            Vector3 at = e.At, dir = Unit((Vector3)e.Dir);
            BoneBreak had = null;
            foreach (var q in st.Breaks) if (!q.Seen && q.Part == e.Part && (q.At - at).magnitude < 0.03f && Dot(q.Dir, dir) > 0.75f) { had = q; break; }
            if (had == null)
            {
                had = new BoneBreak { Part = e.Part, At = at, Dir = dir };
                st.Breaks.Add(had);
                had.Go = go;
                string why = MakeBone(b, st, had, e.Radius, now);
                if (why != null)
                {
                    bonesLeftSinceLog++;
                    if (Settings.DebugLog.Value && boneLogs < 60) { boneLogs++; Plugin.L.LogInfo($"Sanguine: body {st.Id}: a broken bone out of him (part {e.Part}): the game's own left ({why})"); }
                }
            }
            had.Go = go;
            had.Seen = true;
        }
        for (int i = st.Breaks.Count - 1; i >= 0; i--) if (!st.Breaks[i].Seen) { DropBone(st.Breaks[i], false); st.Breaks.RemoveAt(i); bonesDroppedSinceLog++; }
    }

    // null = made; else why not
    private string MakeBone(RagdollBody b, BoneState st, BoneBreak k, float radius, float now)
    {
        int here = 0, all = 0;
        foreach (var s in boneStates.Values) foreach (var q in s.Breaks) if (q.Rim != null) { all++; if (s == st) here++; }
        if (here >= 6 || all >= 24) return "enough of them";
        var tr = k.Go.transform;
        var frame = tr.parent;
        if (frame == null) return "it hangs on nothing";
        if (IsAway(frame)) return "that piece is put away";
        HitZone zone = null;
        var parts = b.Parts;
        for (int i = 0; i < parts.Count; i++) { var z = parts[i]; if (z != null && z.Index == k.Part) { zone = z; break; } }
        if (zone == null || zone.WasCollected) return "no such part";
        if (zone.Region == BodyRegion.Head) return "his head";
        var tissue = HumanoidTissue.Of(b);
        if (tissue == null) return "no tissue";
        Vector3 at = tr.position, dir = Unit((Vector3)tr.forward);
        // where it comes out through his skin
        if (!SkinHit(tissue, zone, at, dir * -1f, 0.16f, 0.16f, out Vector3 rest, out Vector3 nRest)) return "his skin isn't found over it";
        Vector3 p = HumanoidTissue.FromRest60(zone, rest);
        if (!IsFiniteV(p) || (p - at).magnitude > 0.16f) return "his skin is far off it";
        Vector3 nW = (Vector3)HumanoidTissue.FromRest60(zone, rest + nRest * 0.01f) - p;
        nW = IsFiniteV(nW) && nW.sqrMagnitude > 1e-7f ? Unit(nW) : dir;
        if (Dot(nW, dir) < 0f) nW *= -1f;
        // under an end of ours (torn or cut off there): the end has its own bone
        foreach (var c in covers)
        {
            if (c.Body != b.Pointer || c.Cut != null || c.Rim == null || c.Rim.Bone == null || c.Rim.Bone.WasCollected) continue;
            Vector3 d = p - (Vector3)c.Rim.Bone.TransformPoint(c.Rim.At), cn = Unit(c.Rim.Bone.TransformDirection(c.Rim.Out));
            float up = Dot(d, cn);
            if (up > -0.10f && up < 0.08f && (d - cn * up).magnitude < c.R + 0.03f) return "a torn end of ours is there";
        }
        // how far the game's stands out of him; ours a little farther, and never lying flat along his skin
        float reach = 0f;
        try { var m = BoneEnds1040.jagged; if (m != null) reach = m.bounds.max.z * tr.lossyScale.z; } catch { }
        float was = Dot(at + dir * reach - p, dir), stick = Math.Clamp(was * 1.15f + 0.006f, 0.020f, 0.060f);
        float lean = Dot(dir, nW);
        if (lean < 0.5f) { var along = dir - nW * lean; dir = along.sqrMagnitude > 1e-6f ? Unit(nW * 0.5f + Unit(along) * 0.866f) : nW; }
        bool trunk = Trunkish(zone.Region);
        float r = radius > 0.0035f && radius < 0.018f ? radius : trunk ? 0.007f : 0.010f;
        float seed = 0.05f + 0.9f * Rand();
        var shape = OpenBone.Make(r, BoneInside, stick, seed);
        // from its own way (z out) into the space of the bone it goes with
        Vector3 from = p - dir * BoneInside, x = Unit(Cross(MathF.Abs(dir.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f), dir)), y = Cross(dir, x);
        for (int i = 0; i < shape.P.Count; i++)
        {
            var q = shape.P[i]; var u = shape.N[i];
            shape.P[i] = frame.InverseTransformPoint(from + x * q.x + y * q.y + dir * q.z);
            shape.N[i] = Unit((Vector3)frame.InverseTransformDirection(x * u.x + y * u.y + dir * u.z));
        }
        for (int i = 0; i < shape.Tips.Count; i++) { var q = shape.Tips[i]; shape.Tips[i] = frame.InverseTransformPoint(from + x * q.x + y * q.y + dir * q.z); }
        bool alive = false;
        try { alive = !b.Dead && b.Injuries.Rhythm != HeartRhythm.Asystole; } catch { }
        var rim = new TornRim
        {
            Wound = true, JawPiece = true, BoneOut = true, Of = b, Body = b.Pointer, Id = st.Id, Zone = zone, Bone = frame, Bind = Matrix4x4.identity,
            At = frame.InverseTransformPoint(p), Out = Unit((Vector3)frame.InverseTransformDirection(dir)), Way = Unit((Vector3)frame.InverseTransformDirection(dir)), Seed = seed, Born = now,
            Skin = SkinColor(b), Down = frame.InverseTransformDirection(UnityEngine.Vector3.down), Soak = 0.04f, DripAt = now + 0.1f, Pulses = alive ? 3 : 0, PulseAt = now + 0.05f
        };
        MakeRim(rim, shape);
        for (int i = 0; i < 2 && rim.Tips.Count > 0; i++) AddSpot(rim, rim.Tips[rng.Next(rim.Tips.Count)], 0.005f + 0.008f * Rand());
        RimLook(rim, 0f);
        k.Rim = rim;
        k.Frame = frame;
        if (k.Go.activeSelf) k.Go.SetActive(false);
        HangOffRim(rim, 1 + rng.Next(2), now);

        // the hole it tore on its way out, unless he is torn open there already
        string hole = "no hole of its own (wounds of ours are off)";
        if (OpenK > 0f && !opensBroken && pitMat != null)
        {
            int chain = HumanoidTissue.ChainOf(zone);
            OpenWound o = null;
            foreach (var q in opens)
                if (q.Id == st.Id && q.Body == b.Pointer && q.Chain == chain && q.Kind != 6 && !q.HeadHole && q.Into == null && ((q.Rim != null && Covers(q, rest, 0.004f)) || (q.Rest - rest).magnitude < 0.02f)) { o = q; break; }
            hole = "through a wound of ours that was there";
            if (o == null)
            {
                float total = Math.Clamp(r / 0.011f, 0.5f, 1.4f) * 0.7f;
                opens.Add(o = new OpenWound
                {
                    B = b, Body = b.Pointer, Id = st.Id, Part = zone.Index, Chain = chain, Zone = zone, Rest = rest, Seed = seed, Kind = 7, Total = total, Score = 1f, Hits = 1,
                    LastAt = now, Why = "a bone breaking out", Hard = 0.9f, Hold = true, DueAt = now, Wide = r * 1.6f
                });
                o.Places.Add((rest, 6f));
                hole = "through a torn hole of its own";
            }
        }
        HeadBlood(p, dir, 0.5f, 16, now);
        GoreSound(GoreMix.Kind.Crunch, p, 0.55f, 1.0f + 0.12f * Rand());
        for (int i = 0; i < 2; i++) Throw(p + dir * 0.01f, dir * (0.8f + 1.2f * Rand()) + RandomDir() * 0.5f, 0.003f + 0.004f * Rand(), i == 0 ? (byte)2 : (byte)0, b.Pointer, st.Id, now);
        bonesMadeSinceLog++;
        if (Settings.DebugLog.Value && boneLogs < 60)
        {
            boneLogs++;
            Plugin.L.LogInfo($"Sanguine: body {st.Id}'s {zone.name}: BROKEN BONE OUT THROUGH HIS SKIN, ours instead of the game's: {r * 1000f:0.0} mm thick, {stick * 100f:0.0} cm out of him (the game's {was * 100f:0.0}), {MathF.Acos(Math.Clamp(Dot(dir, nW), -1f, 1f)) * 57.3f:0} degrees off straight out, {hole}; going with '{frame.name}'");
        }
        return null;
    }

    // false = gone
    private bool KeepBone(BoneBreak k)
    {
        if (k.Rim == null) return true;                      // (the game's)
        bool gone = k.Rim.Dropped || k.Frame == null || k.Frame.WasCollected;
        // (pushed out by newer gore of ours: the game's shown again)
        if (gone) { DropBone(k, true); return true; }
        if (k.Go != null && !k.Go.WasCollected && k.Go.activeSelf) { k.Go.SetActive(false); bonesHiddenSinceLog++; }
        return true;
    }
    private void DropBone(BoneBreak k, bool show)
    {
        if (k.Rim != null) { rims.Remove(k.Rim); if (!k.Rim.Dropped) DropRim(k.Rim); k.Rim = null; if (show) try { if (k.Go != null && !k.Go.WasCollected) k.Go.SetActive(true); } catch { } }
    }
    private void ForgetBones(int id)
    {
        if (!boneStates.TryGetValue(id, out var st)) return;
        foreach (var k in st.Breaks) DropBone(k, false);
        boneStates.Remove(id);
    }
    private void ClearBones()
    {
        foreach (var st in boneStates.Values) foreach (var k in st.Breaks) DropBone(k, true);
        boneStates.Clear();
    }

    private string BonesStatus()
    {
        int now = 0;
        foreach (var st in boneStates.Values) foreach (var k in st.Breaks) if (k.Rim != null) now++;
        string s = !Settings.Gore(Settings.CompoundFractures) ? "broken bones: the game's own (switched off)" : boneErrors >= 4 ? "broken bones of ours can't run" :
            $"broken bones out of him, ours {now} now (made {bonesMadeSinceLog}, left to the game {bonesLeftSinceLog}, gone {bonesDroppedSinceLog}; the game's hidden again {bonesHiddenSinceLog}x)";
        bonesMadeSinceLog = bonesLeftSinceLog = bonesDroppedSinceLog = bonesHiddenSinceLog = 0;
        return s;
    }
}