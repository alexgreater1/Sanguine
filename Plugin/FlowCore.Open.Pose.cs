using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (170) What a flap of his skin can come to lie on: all of him as he is at this moment and what he lies on (FleshOpen.Drape.cs), and
/// where his face, his neck are for what lies bare under his skin (FleshOpen.Flay.cs).
/// </summary>
internal sealed partial class FlowCore
{
    private int posesReadSL, drapesSL;
    private float drapeMsMost, drapedInMost, drapedLeftMost;

    private static float[] Rows12(Matrix4x4 m) => new[] { m.m00, m.m01, m.m02, m.m03, m.m10, m.m11, m.m12, m.m13, m.m20, m.m21, m.m22, m.m23 };
    private static float[] Mul12(float[] a, float[] b)
    {
        var o = new float[12];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 4; c++)
                o[r * 4 + c] = a[r * 4] * b[c] + a[r * 4 + 1] * b[4 + c] + a[r * 4 + 2] * b[8 + c] + (c == 3 ? a[r * 4 + 3] : 0f);
        return o;
    }

    // read off the game now; worked out beside it once asked (others: the wound's other bones, known by then)
    private Func<FleshOpen.BodyNow> PoseNow(OpenWound o, Func<int[]> others)
    {
        try
        {
            var g = o.Grip;
            if (g == null || o.Own < 0 || o.Own >= g.Binds.Length) return null;
            var skin = PoseOf(o.B, g, o.Bone.worldToLocalMatrix, out var m);
            if (skin == null) return null;
            var back = Rows12(g.Binds[o.Own].inverse);
            Vector3 mid = o.Rim != null ? o.Bone.TransformPoint(o.Rim.At) : HumanoidTissue.FromRest60(o.Zone, o.Rest);
            var ground = GroundUnder(mid, o.Bone);
            return () =>
            {
                var b = new FleshOpen.BodyNow { Tris = skin(), Ground = ground };
                var ix = others?.Invoke();
                if (ix != null && ix.Length > 0) { b.Bones = new float[ix.Length][]; for (int i = 0; i < ix.Length; i++) b.Bones[i] = ix[i] < m.Length && m[ix[i]] != null ? Mul12(m[ix[i]], back) : null; }
                return b;
            };
        }
        catch (Exception e) { if (openLogs++ < 160 && Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: how body {o.Id} lies can't be read for his loose skin: {e.Message}"); return null; }
    }

    // all of his skin as he is at this moment, in a space of ours (to: from the world into it); m: each bone's way there
    private Func<List<Vector3>> PoseOf(RagdollBody b, HisGrip g, Matrix4x4 to, out float[][] m)
    {
        m = null;
        if (bodySkin == null || g?.Grip == null || g.Grip.Count != bodySkin.Count || b.Skin == null) return null;
        var bones = b.Skin.bones;
        int n = Math.Min(bones.Length, g.Binds.Length);
        var mm = m = new float[n][];
        for (int i = 0; i < n; i++)
        {
            var t = bones[i];
            if (t == null || (goneParts.Count > 0 && IsAway(t))) continue;
            mm[i] = Rows12(to * t.localToWorldMatrix * g.Binds[i]);
        }
        posesReadSL++;
        List<Vector3> skin = bodySkin;
        var grip = g.Grip;
        return () =>
        {
            var tris = new List<Vector3>(skin.Count);
            var p = new Vector3[3];
            for (int i = 0; i + 2 < skin.Count; i += 3)
            {
                bool ok = true;
                for (int e = 0; e < 3 && ok; e++)
                {
                    var h = grip[i + e];
                    Vector3 s = skin[i + e], sum = default;
                    float all = 0f;
                    void Add(int bone, float w)
                    {
                        if (w < 1e-4f) return;
                        if (bone < 0 || bone >= mm.Length || mm[bone] == null) { ok = false; return; }
                        var a = mm[bone];
                        sum += new Vector3(a[0] * s.x + a[1] * s.y + a[2] * s.z + a[3], a[4] * s.x + a[5] * s.y + a[6] * s.z + a[7], a[8] * s.x + a[9] * s.y + a[10] * s.z + a[11]) * w;
                        all += w;
                    }
                    Add(h.A, h.Wa); Add(h.B, h.Wb); Add(h.C, h.Wc); Add(h.D, h.Wd);
                    if (all < 0.5f) ok = false; else p[e] = sum * (1f / all);
                }
                if (ok) { tris.Add(p[0]); tris.Add(p[1]); tris.Add(p[2]); }
            }
            return tris;
        };
    }

    // (171) how high the floor or the table is round there, every 7 cm: it was one endless plane as high as the table under his middle, and
    // skin hanging over the table's edge stood straight out on it (owner: "Skin also sticks up diagonally on some parts")
    private FleshOpen.GroundNow GroundUnder(Vector3 mid, Transform frame)
    {
        if (!IsFiniteV(mid)) return null;
        const int N = 13;
        var g = new FleshOpen.GroundNow { N = N, Step = 0.07f, High = new float[N * N], O = frame.InverseTransformPoint(mid) };
        g.X = Unit(frame.InverseTransformDirection(new Vector3(1f, 0f, 0f))); g.Y = Unit(frame.InverseTransformDirection(Vector3.up)); g.Z = Unit(frame.InverseTransformDirection(new Vector3(0f, 0f, 1f)));
        int mask = SurfacesMask();
        bool any = false;
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                var from = mid + new Vector3((i - N / 2) * g.Step, 0.06f, (j - N / 2) * g.Step);
                bool hit = Rays.Cast(from, new Vector3(0f, -1f, 0f), out RaycastHit h, 1.0f, mask);
                Vector3 p = hit ? h.point : default, q = hit ? h.normal : default;
                g.High[j * N + i] = hit && q.y > 0.4f ? p.y - mid.y : -9f;
                any |= hit;
            }
        return any ? g : null;
    }
    // has he moved a limb since his loose skin was last laid over him? (its parts, seen from the wound's bone)
    private bool LimbsMoved(OpenWound o, bool keep)
    {
        var parts = o.B.Parts;
        int n = parts != null ? Math.Min(parts.Count, 24) : 0;
        bool moved = o.PoseAt == null;
        o.PoseAt ??= new Vector3[24];
        for (int i = 0; i < n; i++)
        {
            var z = parts[i];
            if (z == null || z.Body == null) continue;
            Vector3 p = o.Bone.InverseTransformPoint(z.Body.transform.position);
            if ((p - o.PoseAt[i]).sqrMagnitude > 0.007f * 0.007f) moved = true;
            if (keep) o.PoseAt[i] = p;
        }
        return moved;
    }

    // where his eyes, his mouth, his neck are (in the wound's bone's space)
    private void PlacesOn(OpenWound o)
    {
        var f = o.Shape;
        var b = o.B;
        try
        {
            var head = b.Head;
            if (head == null || head.WasCollected) return;
            var ht = head.transform;
            if (o.Zone.Region != BodyRegion.Head)
            {
                if (Trunkish(o.Zone.Region) && !HeadIsOff(b, head) && HingeOf(head, out Vector3 neck)) { f.NeckAt = o.Bone.InverseTransformPoint(neck); f.HasNeck = true; neckOf[o.Id] = (o.Bone.Pointer, f.NeckAt); }
                else if (neckOf.TryGetValue(o.Id, out var was) && was.Bone == o.Bone.Pointer) { f.NeckAt = was.At; f.HasNeck = true; }
                return;
            }
            Vector3 fwd = ht.forward, up = ht.up, right = ht.right, mid = head.Body != null ? head.Body.worldCenterOfMass : ht.position;
            Vector3 Eye(int e)
            {
                try
                {
                    Vector3 local = HumanoidInjuries.EyeAt1001(e);
                    if (local.sqrMagnitude > 1e-8f)
                    {
                        Vector3 w = head.ToWorld(local);
                        float d = (w - mid).magnitude;
                        if (d > 0.02f && d < 0.16f) return w;
                        w = ht.TransformPoint(local);
                        d = (w - mid).magnitude;
                        if (d > 0.02f && d < 0.16f) return w;
                    }
                }
                catch { }
                return mid + fwd * 0.075f + up * 0.035f + right * (e == 0 ? -0.032f : 0.032f);
            }
            Vector3 e0 = Eye(0), e1 = Eye(1), mouth = default;
            if ((e1 - e0).magnitude < 0.035f || (e1 - e0).magnitude > 0.11f) { e0 = mid + fwd * 0.075f + up * 0.035f - right * 0.032f; e1 = e0 + right * 0.064f; }
            bool got = false;
            try { if (b.Motor != null) { mouth = b.Motor.Mouth978; got = IsFiniteV(mouth) && (mouth - mid).magnitude < 0.16f; } } catch { }
            if (!got) mouth = mid + fwd * 0.07f - up * 0.03f;
            float r = 0.012f;
            try { r = HumanoidInjuries.EyeR1001; } catch { }
            f.EyeR = Math.Clamp(r > 0.004f ? r : 0.012f, 0.0105f, 0.0145f);
            f.Eye0 = o.Bone.InverseTransformPoint(e0); f.Eye1 = o.Bone.InverseTransformPoint(e1); f.MouthAt = o.Bone.InverseTransformPoint(mouth);
            f.Fwd = Unit(o.Bone.InverseTransformDirection(fwd)); f.Right = Unit(o.Bone.InverseTransformDirection(right));
            f.HasFace = true;
            BarPlace(o, head, (e0 + e1) * 0.5f, fwd, up, right);
        }
        catch (Exception e) { if (openLogs++ < 160 && Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: where body {o.Id}'s face is can't be read: {e.Message}"); }
    }
    private readonly Dictionary<int, (IntPtr Bone, Vector3 At)> neckOf = new();

    private void NoteDraped(FleshOpen f)
    {
        if (f == null || f.DrapeMs <= 0f) return;
        drapesSL++;
        drapeMsMost = Math.Max(drapeMsMost, f.DrapeMs); drapedInMost = Math.Max(drapedInMost, f.DrapedIn); drapedLeftMost = Math.Max(drapedLeftMost, f.DrapedMost);
    }
    private string DrapeStatus()
    {
        string s = $"loose skin laid over him {drapesSL}x (at most {drapeMsMost:0} ms beside the game; lay up to {drapedInMost * 100f:0.0} cm in him, {drapedLeftMost * 1000f:0.0} mm after)";
        posesReadSL = drapesSL = 0; drapeMsMost = drapedInMost = drapedLeftMost = 0f;
        return s;
    }
}
