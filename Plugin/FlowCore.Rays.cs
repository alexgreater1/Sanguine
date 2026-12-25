using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (157) The physics questions the floor and wall scans ask by the hundred thousand, asked of the engine directly (the same functions
/// Physics.Raycast / CheckSphere / CheckBox end in): the way through the wrappers costs more than the question itself. The first ones are
/// asked both ways; if an answer differs, or the engine has no such function, the usual way is used from then on.
/// </summary>
internal static unsafe class Rays
{
    private struct Ray6 { public Vector3 O, D; }
    private static delegate* unmanaged[Cdecl]<PhysicsScene*, Ray6*, float, RaycastHit*, int, int, byte> ray;
    private static delegate* unmanaged[Cdecl]<PhysicsScene*, Vector3*, float, int, int, byte> sphere;
    private static delegate* unmanaged[Cdecl]<PhysicsScene*, Vector3*, Vector3*, Quaternion*, int, int, byte> box;
    private static bool tried, off;
    private static int checkedRays, checkedSpheres, checkedBoxes, sceneFrame = -1;
    private static PhysicsScene scene;
    internal static string Why = "";
    internal static bool Direct => tried && !off;

    private static bool Ready()
    {
        if (off) return false;
        if (!tried)
        {
            tried = true;
            try
            {
                if (sizeof(Vector3) != 12 || Unsafe.SizeOf<Ray>() != sizeof(Ray6)) throw new Exception("its shapes aren't as expected");
                ray = (delegate* unmanaged[Cdecl]<PhysicsScene*, Ray6*, float, RaycastHit*, int, int, byte>)Find("UnityEngine.PhysicsScene::Internal_Raycast_Injected");
                sphere = (delegate* unmanaged[Cdecl]<PhysicsScene*, Vector3*, float, int, int, byte>)Find("UnityEngine.Physics::CheckSphere_Internal_Injected");
                box = (delegate* unmanaged[Cdecl]<PhysicsScene*, Vector3*, Vector3*, Quaternion*, int, int, byte>)Find("UnityEngine.Physics::CheckBox_Internal_Injected");
            }
            catch (Exception e) { Off(e.Message); return false; }
        }
        int f = Time.frameCount;
        if (f != sceneFrame) { sceneFrame = f; scene = Physics.defaultPhysicsScene; }
        return true;
    }
    private static IntPtr Find(string name)
    {
        IntPtr p = IL2CPP.il2cpp_resolve_icall(name);
        return p != IntPtr.Zero ? p : throw new Exception($"no {name}");
    }
    private static void Off(string why)
    {
        off = true; Why = why;
        Plugin.L.LogWarning($"Sanguine: floors are scanned the slower way ({why})");
    }

    internal static bool Cast(Vector3 o, Vector3 d, out RaycastHit hit, float far, int mask)
    {
        if (!Ready()) return Physics.Raycast(o, d, out hit, far, mask, QueryTriggerInteraction.Ignore);
        var r = new Ray6 { O = o, D = d };
        RaycastHit h = default;
        bool got;
        fixed (PhysicsScene* s = &scene) got = ray(s, &r, far, &h, mask, 1) != 0;
        if (checkedRays < 200)
        {
            checkedRays++;
            bool want = Physics.Raycast(o, d, out hit, far, mask, QueryTriggerInteraction.Ignore);
            if (want != got || (got && (((Vector3)hit.point - (Vector3)h.m_Point).sqrMagnitude > 1e-8f || Key(hit) != Key(h)))) Off("the engine's own ray answered differently");
            return want;
        }
        hit = h;
        return got;
    }

    internal static bool Sphere(Vector3 o, float r, int mask)
    {
        if (!Ready()) return Physics.CheckSphere(o, r, mask, QueryTriggerInteraction.Ignore);
        bool got;
        fixed (PhysicsScene* s = &scene) got = sphere(s, &o, r, mask, 1) != 0;
        if (checkedSpheres < 200)
        {
            checkedSpheres++;
            bool want = Physics.CheckSphere(o, r, mask, QueryTriggerInteraction.Ignore);
            if (want != got) Off("the engine's own sphere test answered differently");
            return want;
        }
        return got;
    }

    internal static bool Box(Vector3 c, Vector3 half, Quaternion q, int mask)
    {
        if (!Ready()) return Physics.CheckBox(c, half, q, mask, QueryTriggerInteraction.Ignore);
        bool got;
        fixed (PhysicsScene* s = &scene) got = box(s, &c, &half, &q, mask, 1) != 0;
        if (checkedBoxes < 200)
        {
            checkedBoxes++;
            bool want = Physics.CheckBox(c, half, q, mask, QueryTriggerInteraction.Ignore);
            if (want != got) Off("the engine's own box test answered differently");
            return want;
        }
        return got;
    }

    /// <summary>The collider a ray hit, as a number (no wrapper made for it).</summary>
    internal static ulong Key(in RaycastHit h)
    {
        var id = h.m_Collider;
        return Unsafe.SizeOf<EntityId>() == 8 ? Unsafe.As<EntityId, ulong>(ref id) : Unsafe.As<EntityId, uint>(ref id);
    }
}

internal sealed partial class FlowCore
{
    // (157) what a scan's rays hit, asked once per BakeStep for each collider (IsLoose goes through half a dozen of the game's wrappers)
    private readonly Dictionary<ulong, bool> looseKnown = new();
    private readonly Dictionary<ulong, bool> looseKnownOn = new();      // (162: .. while a patch on something that moves is scanned)
    private Carrier looseKnownFor;
    private bool LooseHit(in RaycastHit hit, Carrier on)
    {
        ulong k = Rays.Key(hit);
        if (on != null && on != looseKnownFor) { looseKnownFor = on; looseKnownOn.Clear(); }
        var known = on != null ? looseKnownOn : looseKnown;
        if (known.TryGetValue(k, out bool loose)) return loose;
        scanning = true; scanOn = on;
        try { loose = IsLoose(hit); }
        finally { scanning = false; scanOn = null; }
        known[k] = loose;
        return loose;
    }

    // Patches scanned roughly (while many waited): looked at again in full once nothing waits, the nearest first.
    private readonly List<Tile> refineQueue = new();
    private int refinedSinceLog, roughSinceLog;
    private Tile refining;
    private float refinePickAt;

    private void RefineStep()
    {
        if (refineQueue.Count == 0 || bedOps.Count >= MaxBedOps) return;
        if (refining == null || slots[refining.Index] != refining)
        {
            refining = null;
            int best = -1; float bd = float.MaxValue;
            CameraPos(out Vector3 eye);
            for (int i = refineQueue.Count - 1; i >= 0; i--)
            {
                var q = refineQueue[i];
                if (slots[q.Index] != q || q.Rough <= 1) { refineQueue.RemoveAt(i); best = -1; bd = float.MaxValue; i = Math.Min(i, refineQueue.Count); continue; }
                Vector3 c = q.IsWall ? q.Origin + (q.U + q.V) * (S * 0.5f) : new Vector3(q.X0 + S * 0.5f, q.BaseY, q.Z0 + S * 0.5f);
                float d = (c - eye).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return;
            refining = refineQueue[best];
            refining.Rough = 1;
            refining.BakeRow = 0;
            refineQueue.RemoveAt(best);
        }
        int budget = Math.Max(R, Settings.BakeRaysPerFrame.Value);
        if (!BakeTile(refining, ref budget)) return;
        var t = refining;
        refining = null;
        if (t.IsWall && !FinishWallScan(t, true)) return;
        UploadBed(t);
        MeasureTile(t);
        Stir(t, Time.time);
        simMeshDirty = nbrDirty = true;
        refinedSinceLog++;
    }

    private string ScanStatus()
    {
        string s = $"scanned roughly at first {roughSinceLog}, then in full {refinedSinceLog} (to do {refineQueue.Count}); rays {(Rays.Direct ? "straight from the engine" : Rays.Why == "" ? "not asked yet" : $"the slower way ({Rays.Why})")}; far specks left out while many patches waited {specksSkipped}";
        roughSinceLog = refinedSinceLog = specksSkipped = 0;
        return s;
    }
    private int specksSkipped;
}
