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
/// Blood settling in the dead (127, livor mortis; owner picked it; setting BloodSettling, 0 = off). Once his heart has stopped, the
/// side of him that lies lowest goes purple-red over a few minutes: blotches at first that run together, pale where he presses on
/// the floor, dark pinpoint spots late where it is deepest. Lying: the floor under his pelvis and chest (rays) is what he lies on,
/// it reaches 16 cm up from it; hanging or upright: his lowest part, 50 cm up (legs and hands). Turned over (his pelvis turned
/// > 40 degrees), it shifts: half of it goes and builds up again on the new low side.
/// Drawn by one more material on his own skin renderer (the game's skin mesh has one part and two materials, his skin and the
/// blood on it; a third one draws the same skin once more): Hidden/CarlFlow/Livor at queue 2499 multiplies what the game drew there.
/// It isn't on the game's cut mesh (parts cut off him) nor on our gore's skin.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Livor
    {
        public RagdollBody B; public IntPtr Ptr; public int Id;
        public SkinnedMeshRenderer Smr; public Material Mat;
        public float DeadAt, Age, SeenAt;
        public Vector3 RefUp; public bool HasRef, Lying, Logged;
        public float Seed;
        // (128) blood held in his head and the ropes' marks (FlowCore.Congest.cs)
        public float C, I, Y, P, InvFull;
        public bool CongLogged, InvLogged, TintSet, DeadSeen;
        public readonly List<RopeMark> Marks = new();
        public readonly List<BruiseMark> Bruises = new();     // (174) FlowCore.Bruises.cs
        public bool BruisesSet;
        public bool Holds => C > 0.003f || I > 0.003f || Marks.Count > 0 || Bruises.Count > 0;
    }
    private readonly Dictionary<IntPtr, Livor> livors = new();
    private Shader livorShader;
    private float livorLookAt = -9f;
    private bool livorBroken;
    private int livorMadeSinceLog, livorShiftedSinceLog, livorReaddedSinceLog, livorLogs;
    private float livorMost;
    private const int LivorsMost = 24;

    private static float LivorK => Math.Clamp(Settings.Gore(Settings.BloodSettling), 0f, 2f);

    private void UpdateLivor(float now)
    {
        if (livorBroken || livorShader == null) return;
        if (LivorK <= 0f && CongestK <= 0f && CrushK <= 0f) { if (livors.Count > 0) DropLivors(); return; }
        foreach (var l0 in livors.Values) if (l0.Bruises.Count > 0 && l0.B != null && !l0.B.WasCollected) PoseBruises(l0, Time.deltaTime);
        if (now - livorLookAt < 0.25f) { PoseTints(); return; }
        float dt = Math.Min(now - livorLookAt, 1f);
        livorLookAt = now;
        try
        {
            IntPtr own = OwnBody();
            ReadRopes();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                bool alive;
                try { var inj = b.Injuries; alive = !b.Dead && inj != null && inj.Rhythm != HeartRhythm.Asystole; } catch { continue; }
                livors.TryGetValue(b.Pointer, out var l);
                l = StepCongest(b, l, alive, dt, now);
                if (alive)
                {
                    if (l == null) continue;
                    l.DeadSeen = false;
                    l.Age = 0f;
                    if (!l.Holds) { TakeLivorOff(l); livors.Remove(b.Pointer); continue; }
                    l.SeenAt = now;
                    if (PutOnSkin(l)) l.Mat.SetVector(Id("_LivorN"), new UnityEngine.Vector4(0f, 1f, 0f, 0f));
                    continue;
                }
                if (l == null)
                {
                    if (LivorK <= 0f || livors.Count >= LivorsMost) continue;
                    l = new Livor { B = b, Ptr = b.Pointer, Id = b.Id, Seed = (b.Id * 0.6180339f) % 1f };
                    livors[b.Pointer] = l;
                }
                if (!l.DeadSeen) { l.DeadSeen = true; l.DeadAt = now; l.Age = 0f; }
                l.SeenAt = now;
                if (LivorK > 0f) l.Age += dt;
                else if (!l.Holds) continue;
                StepLivor(l, now);
            }
            List<IntPtr> gone = null;
            foreach (var kv in livors)
                if (now - kv.Value.SeenAt > 2f || kv.Value.B == null || kv.Value.B.WasCollected) (gone ??= new()).Add(kv.Key);
            if (gone != null) foreach (var p in gone) { TakeLivorOff(livors[p]); livors.Remove(p); }
            PoseTints();
        }
        catch (Exception e)
        {
            livorBroken = true;
            Plugin.L.LogWarning($"Sanguine: blood settling in the dead switched off: {e}");
            DropLivors();
        }
    }

    // its material on his skin renderer (again, if the game set its materials anew)
    private bool PutOnSkin(Livor l)
    {
        SkinnedMeshRenderer smr = null;
        try { smr = l.B.Skin; } catch { }
        if (smr == null) return false;
        if (l.Mat == null)
        {
            l.Mat = new Material(livorShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2499 };
            livorMadeSinceLog++;
        }
        if (l.Smr == null || l.Smr.Pointer != smr.Pointer || !HasMat(smr, l.Mat))
        {
            if (l.Smr != null && l.Smr.Pointer != smr.Pointer && !l.Smr.WasCollected) RemoveMat(l.Smr, l.Mat);
            if (!HasMat(smr, l.Mat)) { AddMat(smr, l.Mat); if (l.Smr != null) livorReaddedSinceLog++; }
            l.Smr = smr;
        }
        return true;
    }
    private void StepLivor(Livor l, float now)
    {
        var b = l.B;
        if (!PutOnSkin(l)) return;
        var smr = l.Smr;

        var pelvis = b.Pelvis;
        if (pelvis == null) return;
        Vector3 pc = (Vector3)pelvis.worldCenterOfMass;
        Vector3 chest = pc;
        try { var cz = b.Chest; if (cz != null && cz.Body != null) chest = (Vector3)cz.Body.worldCenterOfMass; } catch { }
        // turned over: it shifts to the new low side
        Vector3 up = (Vector3)pelvis.transform.up;
        if (!l.HasRef) { l.RefUp = up; l.HasRef = true; }
        else if (Dot(up, l.RefUp) < 0.766f) { l.Age *= 0.5f; l.RefUp = up; livorShiftedSinceLog++; }

        // what he lies on: rays down under his pelvis and chest
        int mask = SurfacesMask();
        float lowest = float.MaxValue;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null || z.Body == null) continue;
            lowest = Math.Min(lowest, ((Vector3)z.Body.worldCenterOfMass).y);
        }
        if (lowest == float.MaxValue) lowest = pc.y;
        Vector3 P, N = new Vector3(0f, 1f, 0f);
        float band;
        bool hp = Physics.Raycast(pc + new Vector3(0f, 0.05f, 0f), UnityEngine.Vector3.down, out RaycastHit hP, 1.2f, mask, QueryTriggerInteraction.Ignore);
        bool hc = Physics.Raycast(chest + new Vector3(0f, 0.05f, 0f), UnityEngine.Vector3.down, out RaycastHit hC, 1.2f, mask, QueryTriggerInteraction.Ignore);
        float dP = hp ? pc.y - hP.point.y : 9f, dC = hc ? chest.y - hC.point.y : 9f;
        if (dP < 0.45f || dC < 0.45f)
        {
            // lying (or sitting): on the floor under him
            l.Lying = true;
            if (hp && hc && dP < 0.45f && dC < 0.45f)
            {
                P = hP.point.y < hC.point.y ? (Vector3)hP.point : (Vector3)hC.point;
                N = Unit((Vector3)hP.normal + (Vector3)hC.normal);
            }
            else if (dP < 0.45f) { P = (Vector3)hP.point; N = (Vector3)hP.normal; }
            else { P = (Vector3)hC.point; N = (Vector3)hC.normal; }
            if (N.y < 0.5f) N = new Vector3(0f, 1f, 0f);
            band = 0.16f;
        }
        else
        {
            // hanging or upright: from his lowest part up
            l.Lying = false;
            P = new Vector3(pc.x, lowest - 0.07f, pc.z);
            band = 0.5f;
        }

        // how far along: from ~20 s after death, set in ~4 minutes
        float t = l.Age;
        float k = LivorK > 0f ? Smooth(20f, 240f, t) : 0f;
        livorMost = Math.Max(livorMost, k);
        var m = pelvis.transform.worldToLocalMatrix;
        var mat = l.Mat;
        mat.SetVector(Id("_LivorP"), new UnityEngine.Vector4(P.x, P.y, P.z, band));
        mat.SetVector(Id("_LivorN"), new UnityEngine.Vector4(N.x, N.y, N.z, k));
        // (Matrix4x4.GetRow is stripped in the game: rows from its fields)
        mat.SetVector(Id("_LivorX"), new UnityEngine.Vector4(m.m00, m.m01, m.m02, m.m03));
        mat.SetVector(Id("_LivorY"), new UnityEngine.Vector4(m.m10, m.m11, m.m12, m.m13));
        mat.SetVector(Id("_LivorZ"), new UnityEngine.Vector4(m.m20, m.m21, m.m22, m.m23));
        mat.SetVector(Id("_LivorS"), new UnityEngine.Vector4(l.Seed, Smooth(150f, 400f, t), LivorK, 0f));

        if (Settings.DebugLog.Value && livorLogs < 12 && k > 0.02f && !l.Logged)
        {
            livorLogs++;
            l.Logged = true;
            Plugin.L.LogInfo($"Sanguine: body {b.Id} dead {now - l.DeadAt:0} s: his blood settles ({(l.Lying ? $"lying, on '{(hp && dP < 0.45f ? hP.collider?.name : hC.collider?.name)}' {Math.Min(dP, dC) * 100f:0} cm under his middle" : $"hanging or upright, his lowest part at {lowest:0.00} m")}); his skin '{smr.name}' with {smr.sharedMaterials.Length} materials");
        }
    }

    private static float Smooth(float a, float b, float x) { float u = Math.Clamp((x - a) / (b - a), 0f, 1f); return u * u * (3f - 2f * u); }

    private static bool HasMat(Renderer r, Material m)
    {
        var mats = r.sharedMaterials;
        for (int i = 0; mats != null && i < mats.Length; i++) if (mats[i] != null && mats[i].Pointer == m.Pointer) return true;
        return false;
    }

    private static void AddMat(Renderer r, Material m)
    {
        var mats = r.sharedMaterials;
        int n = mats != null ? mats.Length : 0;
        var arr = new Il2CppReferenceArray<Material>(n + 1);
        for (int i = 0; i < n; i++) arr[i] = mats[i];
        arr[n] = m;
        r.sharedMaterials = arr;
    }

    private static void RemoveMat(Renderer r, Material m)
    {
        var mats = r.sharedMaterials;
        if (mats == null) return;
        var keep = new List<Material>();
        for (int i = 0; i < mats.Length; i++) if (mats[i] == null || mats[i].Pointer != m.Pointer) keep.Add(mats[i]);
        if (keep.Count == mats.Length) return;
        var arr = new Il2CppReferenceArray<Material>(keep.Count);
        for (int i = 0; i < keep.Count; i++) arr[i] = keep[i];
        r.sharedMaterials = arr;
    }

    private void TakeLivorOff(Livor l)
    {
        try { if (l.Smr != null && !l.Smr.WasCollected && l.Mat != null) RemoveMat(l.Smr, l.Mat); } catch { }
        try { if (l.Mat != null) UnityEngine.Object.Destroy(l.Mat); } catch { }
        l.Smr = null; l.Mat = null;
    }

    private void DropLivors()
    {
        foreach (var l in livors.Values) TakeLivorOff(l);
        livors.Clear();
    }

    private string LivorStatus()
    {
        string s = livorBroken ? "blood settling in the dead broken" : livorShader == null ? "blood settling in the dead: no shader"
            : LivorK <= 0f ? "blood settling in the dead off"
            : $"blood settling in the dead: on {livors.Count} bodies (new {livorMadeSinceLog}, furthest set {livorMost * 100f:0}%, shifted as they were turned {livorShiftedSinceLog}, put back on his skin after the game changed it {livorReaddedSinceLog})";
        livorMadeSinceLog = livorShiftedSinceLog = livorReaddedSinceLog = 0;
        livorMost = 0f;
        return s;
    }
}
