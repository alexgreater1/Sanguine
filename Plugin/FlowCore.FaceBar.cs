using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (171) The dark bar on his face is all the game gives him there ("Brow marker", a thing of its own on his head). Under his skin sits
/// another one of bone (FleshOpen.Flay.cs, FaceParts), as big and in the same place; and with the skin gone from under it his own bar has
/// nothing to hold on to: it slips down and hangs crooked across his cheek. Owner: "Some kind of more comedic element to it would be better".
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class FaceBar { public IntPtr Body; public int Id; public Transform T; public Vector3 Size; public Quaternion Rot0, Rot1; public UnityEngine.Vector3 At0, At1; public bool Slid; public float Since; }
    private readonly Dictionary<int, FaceBar> faceBars = new();
    private int barsSlidSL, faceBarLogs;

    private FaceBar BarOf(RagdollBody b, HitZone head)
    {
        if (faceBars.TryGetValue(b.Id, out var f) && f.Body == b.Pointer && (f.T == null || !f.T.WasCollected)) return f;
        f = new FaceBar { Body = b.Pointer, Id = b.Id };
        faceBars[b.Id] = f;
        try
        {
            var ht = head.transform;
            float most = 0.22f;
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<MeshFilter>());
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || all[i].name != "Brow marker") continue;
                var mf = new MeshFilter(all[i].Pointer);
                var t = mf.transform;
                float d = ((Vector3)t.position - (Vector3)ht.position).magnitude;
                if (d >= most || mf.sharedMesh == null) continue;
                most = d;
                f.T = t;
                Vector3 s = mf.sharedMesh.bounds.size, k = t.lossyScale;
                f.Size = new Vector3(MathF.Abs(s.x * k.x), MathF.Abs(s.y * k.y), MathF.Abs(s.z * k.z));
            }
            if (Settings.DebugLog.Value && faceBarLogs++ < 8) Plugin.L.LogInfo(f.T == null ? $"Sanguine: no bar found on body {b.Id}'s face: the bone one goes where his eyes would be" : $"Sanguine: the bar on body {b.Id}'s face: {f.Size.x * 100f:0.0} x {f.Size.y * 100f:0.0} x {f.Size.z * 100f:0.0} cm, {most * 100f:0.0} cm from his head's own place");
        }
        catch (Exception e) { if (faceBarLogs++ < 8) Plugin.L.LogWarning($"Sanguine: the bar on his face can't be read: {e.Message}"); }
        return f;
    }

    // where the one of bone goes (the wound's bone's space)
    private void BarPlace(OpenWound o, HitZone head, Vector3 eyes, Vector3 fwd, Vector3 up, Vector3 right)
    {
        var f = o.Shape;
        var bar = BarOf(o.B, head);
        Vector3 at = eyes, x = right, y = up;
        float half = 0.052f, tall = 0.009f;
        if (bar.T != null && !bar.T.WasCollected)
        {
            // (as it sat before it slipped)
            var par = bar.T.parent;
            Vector3 Dir(UnityEngine.Vector3 a) => Unit(bar.Slid && par != null ? par.TransformDirection(bar.Rot0 * a) : bar.T.TransformDirection(a));
            Vector3 p = bar.Slid && par != null ? par.TransformPoint(bar.At0) : bar.T.position;
            var ways = new[] { Dir(new UnityEngine.Vector3(1f, 0f, 0f)), Dir(new UnityEngine.Vector3(0f, 1f, 0f)), Dir(new UnityEngine.Vector3(0f, 0f, 1f)) };
            var size = new[] { bar.Size.x, bar.Size.y, bar.Size.z };
            int ix = 0, iy = 0;
            for (int i = 1; i < 3; i++) { if (MathF.Abs(Dot(ways[i], right)) > MathF.Abs(Dot(ways[ix], right))) ix = i; if (MathF.Abs(Dot(ways[i], up)) > MathF.Abs(Dot(ways[iy], up))) iy = i; }
            if (IsFiniteV(p) && (p - eyes).magnitude < 0.12f && ix != iy && size[ix] is > 0.03f and < 0.24f && size[iy] is > 0.004f and < 0.08f)
            {
                at = p; half = size[ix] * 0.5f; tall = size[iy] * 0.5f;
                x = ways[ix] * MathF.Sign(Dot(ways[ix], right)); y = Unit(ways[iy] * MathF.Sign(Dot(ways[iy], up)));
            }
        }
        f.HasBar = true;
        f.BarHalf = Math.Clamp(half, 0.025f, 0.075f); f.BarTall = Math.Clamp(tall, 0.0055f, Math.Min(0.018f, f.BarHalf * 0.5f));
        f.BarAt = o.Bone.InverseTransformPoint(at); f.BarX = Unit(o.Bone.InverseTransformDirection(x)); f.BarY = Unit(o.Bone.InverseTransformDirection(y));
    }

    private void UpdateBars(float now)
    {
        if (faceBars.Count == 0) return;
        foreach (var f in faceBars.Values)
        {
            if (f.T == null || f.T.WasCollected) continue;
            try
            {
                OpenWound on = null;
                foreach (var o in opens) if (o.Pulled && o.Id == f.Id && o.Body == f.Body && o.Rim != null && o.Made != null && o.Made.FaceBar > 0.35f && o.Zone != null && o.Zone.Region == BodyRegion.Head) { on = o; break; }
                if (on == null)
                {
                    if (!f.Slid) continue;
                    f.Slid = false;
                    f.T.localPosition = f.At0; f.T.localRotation = f.Rot0;
                    continue;
                }
                if (!f.Slid)
                {
                    f.Slid = true; f.Since = now;
                    f.At0 = f.T.localPosition; f.Rot0 = f.T.localRotation;
                    // (one end lets go: turned about the way his face looks, down and to that side, and a little off him)
                    var par = f.T.parent;
                    var m = on.Made; var bone = on.Bone;
                    Vector3 fwd = bone.TransformDirection(m.Fwd), up = bone.TransformDirection(m.BarY), right = bone.TransformDirection(m.BarX);
                    float to = (f.Id & 1) == 0 ? 1f : -1f, turn = 15f + 7f * Rand();
                    Vector3 at = (Vector3)f.T.position - up * (m.BarTall * 2f + 0.012f) + right * (0.006f * to) + fwd * 0.005f;
                    var rot = Quaternion.AngleAxis(turn * to, fwd) * f.T.rotation;
                    f.At1 = par != null ? par.InverseTransformPoint(at) : at;
                    f.Rot1 = par != null ? Quaternion.Inverse(par.rotation) * rot : rot;
                    barsSlidSL++;
                    GoreSound(GoreMix.Kind.Squish, at, 0.3f, 1.25f);
                }
                // (it slips, goes a little too far, swings back)
                float t = Math.Max(0f, now - f.Since), k = 1f - MathF.Exp(-5f * t) * MathF.Cos(9f * t);
                f.T.localPosition = UnityEngine.Vector3.LerpUnclamped(f.At0, f.At1, Math.Min(k, 1.1f));
                f.T.localRotation = Quaternion.SlerpUnclamped(f.Rot0, f.Rot1, k);
            }
            catch (Exception e) { f.T = null; if (faceBarLogs++ < 8) Plugin.L.LogWarning($"Sanguine: the bar on his face: {e.Message}"); }
        }
    }
    private void ClearBars()
    {
        foreach (var f in faceBars.Values) try { if (f.Slid && f.T != null && !f.T.WasCollected) { f.T.localPosition = f.At0; f.T.localRotation = f.Rot0; } } catch { }
        faceBars.Clear();
    }
}