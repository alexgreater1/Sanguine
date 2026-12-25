using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppInterop.Runtime.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>What a method of <see cref="Fast"/> stands in for: "Namespace.Type::member" (tools/fastcalls puts it there after the build).</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ForAttribute : Attribute { public ForAttribute(string what) { } }

/// <summary>
/// (182) The calls this mod makes thousands of times a frame, without the detour. In an IL2CPP game every call into Unity goes through
/// il2cpp_runtime_invoke, which boxes what it gives back: 0.1-0.3 us and some garbage in the GAME's heap each time, also for `x == null`,
/// `transform.position` or `Time.time`. That was most of this mod's own time, and what it left behind made the game stop to clean up.
/// Nothing in the rest of the code calls this class: after the build tools/fastcalls puts these in the place of the calls named by their
/// [For] (the DLL works without that step too, only slower). They ask the engine's own functions (the same "_Injected" ones Unity's code
/// ends in), read what is a plain field of the game's objects, and do vector and matrix sums here.
/// SelfTest compares every one of them with the usual way on real objects as the first level starts; one that differs is left out from then on.
/// </summary>
internal static unsafe class Fast
{
    // ---------------------------------------------------------------- the game's objects behind their wrappers
    private sealed class Raw { public IntPtr A, B, C; }
    internal static bool On;                                 // the wrapper's layout is as expected
    private static int slot;                                 // which of the wrapper's fields is the object's address
    internal static string Why = "not started";

    internal static void Start()
    {
        if (!Settings.DirectCalls.Value) { Why = "switched off in the config"; Plugin.L.LogInfo("Sanguine: the direct calls into the game are switched off ([Quality] DirectCalls): more lag"); return; }
        try
        {
            // (the game ended within a minute and a half of the first level twice in a row while they were on: not a third time)
            if (File.Exists(Marker)) { int.TryParse((File.ReadAllText(Marker) + "\n").Split('\n')[0].Trim(), out ended); File.Delete(Marker); }
            if (ended >= 2)
            {
                Settings.DirectCalls.Value = false; Settings.MarkDirty();
                Why = "switched off: the game ended early twice while they were on";
                Plugin.L.LogWarning("Sanguine: the game ended soon after a level started twice in a row, so the direct calls into it are switched off ([Quality] DirectCalls; everything works, only slower). To try them again set it to true");
                return;
            }
        }
        catch { ended = 0; }
        try
        {
            var none = IL2CPP.ManagedStringToIl2Cpp("Sanguine");
            var o = Il2CppObjectPool.Get<Il2CppSystem.Object>(none);
            var f = typeof(Il2CppObjectBase).GetField("pooledPtr", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (f == null || (IntPtr)f.GetValue(o) != none) throw new Exception("a wrapper doesn't hold its object's address");
            slot = -1;
            ref IntPtr first = ref Unsafe.As<Raw>(o).A;
            for (int i = 0; i < 3; i++) if (Unsafe.Add(ref first, i) == none) { slot = i; break; }
            if (slot < 0) throw new Exception("its address wasn't found in it");
            // (where the engine's side of an object stands in it: Native() reads it there)
            if (At<UnityEngine.Object>("m_CachedPtr") != 16) throw new Exception("the engine's objects are laid out differently");
            if (At<MaterialPropertyBlock>("m_Ptr") != 16) throw new Exception("the engine's property blocks are laid out differently");
            static int At<T>(string field) { var q = IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<T>.NativeClassPtr, field); return q == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(q); }
            Resolve();
            On = true;
            Why = "";
        }
        catch (Exception e) { On = false; Why = e.Message; Plugin.L.LogWarning($"Sanguine: the direct calls aren't used ({e.Message}): everything works, only slower"); }
    }

    /// <summary>The object's address (il2cpp doesn't move objects, and a wrapper holds on to its own).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IntPtr Ptr(Il2CppObjectBase o)
    {
        if (!On) return o.Pointer;
        IntPtr p = Unsafe.Add(ref Unsafe.As<Raw>(o).A, slot);
        return p != IntPtr.Zero ? p : o.Pointer;
    }
    /// <summary>The engine's side of a Unity object; 0 once it is destroyed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IntPtr Native(Il2CppObjectBase o) => On ? *(IntPtr*)((byte*)Ptr(o) + 16) : IntPtr.Zero;

    // wrappers used lately (the pool behind them asks for the object's class and goes through a dictionary and a weak reference each time). A wrapper in
    // here keeps its object from being collected, so its address can't be somebody else's; a few slots are let go of each frame.
    private static readonly Il2CppObjectBase[] lately = new Il2CppObjectBase[8192];
    private static int sweep;
    private static string Marker => Path.Combine(Plugin.Folder ?? "", "fast-check.tmp");
    private static int ended, watch;                         // how often in a row the game ended early; the watch: 0 not begun, 1 on, 2 done
    private static long watchTo;
    private static void Watch()
    {
        try
        {
            if (watch == 0)
            {
                watch = On ? 1 : 2;
                if (!On) return;
                watchTo = Environment.TickCount64 + 90000;
                File.WriteAllText(Marker, $"{ended + 1}\nSanguine watches its direct calls into the game for the first minute and a half of a level; this file goes once they have worked.");
            }
            else if (Environment.TickCount64 >= watchTo) { watch = 2; File.Delete(Marker); }
        }
        catch { watch = 2; }
    }
    internal static void NewFrame()
    {
        if (watch != 2) Watch();
        for (int i = 0; i < 4; i++) { lately[sweep] = null; sweep = (sweep + 1) & 8191; }      // (all of them once in ~15 s)
    }
    internal static void Forget() => Array.Clear(lately, 0, lately.Length);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T Wrap<T>(IntPtr p) where T : Il2CppObjectBase
    {
        if (p == IntPtr.Zero) return null;
        int i = (int)(((ulong)p >> 4) * 0x9E3779B97F4A7C15UL >> 51);
        var o = lately[i];
        if (o != null && Unsafe.Add(ref Unsafe.As<Raw>(o).A, slot) == p && o is T t) return t;
        return WrapNew<T>(p, i);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T WrapNew<T>(IntPtr p, int i) where T : Il2CppObjectBase
    {
        var t = Il2CppObjectPool.Get<T>(p);
        if (On) lately[i] = t;
        return t;
    }
    // `new T(pointer)`, our way of a cast: such a wrapper never knows its object's address (it asks for it each time); one out of the pool does
    internal static T NewOf<T>(IntPtr p) where T : Il2CppObjectBase
    {
        if (p == IntPtr.Zero) throw new NullReferenceException();
        return Wrap<T>(p);
    }
    // what an engine function gives back for one of Unity's objects: a handle to it
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T FromHandle<T>(IntPtr h) where T : Il2CppObjectBase => h == IntPtr.Zero ? null : Wrap<T>(IL2CPP.il2cpp_gchandle_get_target(h));

    /// <summary>Where a field lies in the game's objects of a class (tools/fastcalls makes the field readers, each asking once).</summary>
    internal static int Offset(IntPtr field) => (int)IL2CPP.il2cpp_field_get_offset(field);
    internal static int OffsetOf(RuntimeTypeHandle type, string field)
    {
        var t = Type.GetTypeFromHandle(type);
        return Offset((IntPtr)t.GetField(field, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly).GetValue(null));
    }

    [For("Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase::get_Pointer")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IntPtr Pointer(Il2CppObjectBase o) => Ptr(o);

    // (a wrapper holds a strong handle: what it stands for is never collected before it)
    [For("Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase::get_WasCollected")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool WasCollected(Il2CppObjectBase o) => On ? o is null && Null() : o.WasCollected;
    private static bool Null() => throw new NullReferenceException();

    // ---------------------------------------------------------------- "is it there"
    [For("UnityEngine.Object::op_Equality")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Eq(Object a, Object b)
    {
        if (On)
        {
            if (b is null) { if (a is null) return true; if (Native(a) != IntPtr.Zero) return false; }
            else if (a is null) { if (Native(b) != IntPtr.Zero) return false; }
            else
            {
                IntPtr p = Ptr(a), q = Ptr(b);
                if (p == q) return true;
                if (*(IntPtr*)((byte*)p + 16) != IntPtr.Zero && *(IntPtr*)((byte*)q + 16) != IntPtr.Zero) return false;
            }
        }
        return EqSlow(a, b);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool EqSlow(Object a, Object b) => a == b;
    [For("UnityEngine.Object::op_Inequality")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Ne(Object a, Object b) => !Eq(a, b);
    [For("UnityEngine.Object::op_Implicit")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool There(Object a) => !Eq(a, null);

    // ---------------------------------------------------------------- the engine's functions
    private static delegate* unmanaged[Cdecl]<float> timeNow, timeDt, timeUn, timeUnDt;
    private static delegate* unmanaged[Cdecl]<int> timeFrame;
    private static delegate* unmanaged[Cdecl]<IntPtr, Vector3*, void> tPos, tLocPos, tLocScale, tSetPos, tSetLocPos, tSetLocScale, tLossy, rCom, rVel, rAng, rPos, rSetVel, rSetAng, rMovePos;
    private static delegate* unmanaged[Cdecl]<IntPtr, Quaternion*, void> tRot, tLocRot, tSetRot, tSetLocRot, rRot, rMoveRot;
    private static delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Vector3*, void> tPoint, tInvPoint, tDir, tInvDir, tVec, tInvVec, rPointVel, cClosest;
    private static delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Quaternion*, void> tSetBoth;
    private static delegate* unmanaged[Cdecl]<IntPtr, Matrix4x4*, void> tL2W, tW2L;
    private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr> compTr, compGo, goTr, cRb, tUp;
    private static delegate* unmanaged[Cdecl]<IntPtr, int> goLayer, tKids;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte> goSelf, goInAll, rKin, rCols, rAsleep, cOn, cTrig, mrOn, mrOff, mrSeen;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte, void> mrSetOff, mrSetOn;
    private static delegate* unmanaged[Cdecl]<IntPtr, float> rMass;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> rWake;
    private static delegate* unmanaged[Cdecl]<IntPtr, Vector3*, int, void> rForce;
    private static delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Vector3*, int, void> rForceAt;
    private static delegate* unmanaged[Cdecl]<IntPtr, Bounds*, void> cBounds, mrBounds;
    private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> mrBlock;
    private static delegate* unmanaged[Cdecl]<IntPtr, int, Vector4*, void> pbVec;
    private static delegate* unmanaged[Cdecl]<IntPtr, int, float, void> pbFloat, matFloat;
    private static delegate* unmanaged[Cdecl]<IntPtr, int, Color*, void> matCol;
    private static delegate* unmanaged[Cdecl]<int, Vector4*, void> gVec;
    private static delegate* unmanaged[Cdecl]<int, float, void> gFloat;
    private static delegate* unmanaged[Cdecl]<float, float, float, void> glV3;
    private static int missing;
    private static IntPtr F(string name)
    {
        IntPtr p = IL2CPP.il2cpp_resolve_icall("UnityEngine." + name);
        if (p == IntPtr.Zero) missing++;
        return p;
    }

    private static void Resolve()
    {
        timeNow = (delegate* unmanaged[Cdecl]<float>)F("Time::get_time"); timeDt = (delegate* unmanaged[Cdecl]<float>)F("Time::get_deltaTime");
        timeUn = (delegate* unmanaged[Cdecl]<float>)F("Time::get_unscaledTime"); timeUnDt = (delegate* unmanaged[Cdecl]<float>)F("Time::get_unscaledDeltaTime");
        timeFrame = (delegate* unmanaged[Cdecl]<int>)F("Time::get_frameCount");
        delegate* unmanaged[Cdecl]<IntPtr, Vector3*, void> V(string n) => (delegate* unmanaged[Cdecl]<IntPtr, Vector3*, void>)F(n);
        delegate* unmanaged[Cdecl]<IntPtr, Quaternion*, void> Q(string n) => (delegate* unmanaged[Cdecl]<IntPtr, Quaternion*, void>)F(n);
        delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Vector3*, void> VV(string n) => (delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Vector3*, void>)F(n);
        delegate* unmanaged[Cdecl]<IntPtr, byte> B(string n) => (delegate* unmanaged[Cdecl]<IntPtr, byte>)F(n);
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr> O(string n) => (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)F(n);
        tPos = V("Transform::get_position_Injected"); tSetPos = V("Transform::set_position_Injected"); tLocPos = V("Transform::get_localPosition_Injected"); tSetLocPos = V("Transform::set_localPosition_Injected");
        tLocScale = V("Transform::get_localScale_Injected"); tSetLocScale = V("Transform::set_localScale_Injected"); tLossy = V("Transform::get_lossyScale_Injected");
        tRot = Q("Transform::get_rotation_Injected"); tSetRot = Q("Transform::set_rotation_Injected"); tLocRot = Q("Transform::get_localRotation_Injected"); tSetLocRot = Q("Transform::set_localRotation_Injected");
        tPoint = VV("Transform::TransformPoint_Injected"); tInvPoint = VV("Transform::InverseTransformPoint_Injected"); tDir = VV("Transform::TransformDirection_Injected"); tInvDir = VV("Transform::InverseTransformDirection_Injected");
        tVec = VV("Transform::TransformVector_Injected"); tInvVec = VV("Transform::InverseTransformVector_Injected");
        tSetBoth = (delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Quaternion*, void>)F("Transform::SetPositionAndRotation_Injected");
        tL2W = (delegate* unmanaged[Cdecl]<IntPtr, Matrix4x4*, void>)F("Transform::get_localToWorldMatrix_Injected"); tW2L = (delegate* unmanaged[Cdecl]<IntPtr, Matrix4x4*, void>)F("Transform::get_worldToLocalMatrix_Injected");
        tKids = (delegate* unmanaged[Cdecl]<IntPtr, int>)F("Transform::get_childCount_Injected");
        compTr = O("Component::get_transform_Injected"); compGo = O("Component::get_gameObject_Injected"); goTr = O("GameObject::get_transform_Injected"); cRb = O("Collider::get_attachedRigidbody_Injected"); tUp = O("Transform::GetParent_Injected");
        goLayer = (delegate* unmanaged[Cdecl]<IntPtr, int>)F("GameObject::get_layer_Injected"); goSelf = B("GameObject::get_activeSelf_Injected"); goInAll = B("GameObject::get_activeInHierarchy_Injected");
        rCom = V("Rigidbody::get_worldCenterOfMass_Injected"); rVel = V("Rigidbody::get_linearVelocity_Injected"); rAng = V("Rigidbody::get_angularVelocity_Injected"); rPos = V("Rigidbody::get_position_Injected");
        rSetVel = V("Rigidbody::set_linearVelocity_Injected"); rSetAng = V("Rigidbody::set_angularVelocity_Injected"); rMovePos = V("Rigidbody::MovePosition_Injected"); rRot = Q("Rigidbody::get_rotation_Injected"); rMoveRot = Q("Rigidbody::MoveRotation_Injected");
        rPointVel = VV("Rigidbody::GetPointVelocity_Injected"); rKin = B("Rigidbody::get_isKinematic_Injected"); rCols = B("Rigidbody::get_detectCollisions_Injected"); rAsleep = B("Rigidbody::IsSleeping_Injected");
        rMass = (delegate* unmanaged[Cdecl]<IntPtr, float>)F("Rigidbody::get_mass_Injected"); rWake = (delegate* unmanaged[Cdecl]<IntPtr, void>)F("Rigidbody::WakeUp_Injected");
        rForce = (delegate* unmanaged[Cdecl]<IntPtr, Vector3*, int, void>)F("Rigidbody::AddForce_Injected"); rForceAt = (delegate* unmanaged[Cdecl]<IntPtr, Vector3*, Vector3*, int, void>)F("Rigidbody::AddForceAtPosition_Injected");
        cBounds = (delegate* unmanaged[Cdecl]<IntPtr, Bounds*, void>)F("Collider::get_bounds_Injected"); cClosest = VV("Collider::ClosestPoint_Injected"); cOn = B("Collider::get_enabled_Injected"); cTrig = B("Collider::get_isTrigger_Injected");
        mrBounds = (delegate* unmanaged[Cdecl]<IntPtr, Bounds*, void>)F("Renderer::get_bounds_Injected"); mrOn = B("Renderer::get_enabled_Injected"); mrOff = B("Renderer::get_forceRenderingOff_Injected"); mrSeen = B("Renderer::get_isVisible_Injected");
        mrSetOff = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)F("Renderer::set_forceRenderingOff_Injected"); mrSetOn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)F("Renderer::set_enabled_Injected");
        mrBlock = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)F("Renderer::Internal_SetPropertyBlock_Injected");
        pbVec = (delegate* unmanaged[Cdecl]<IntPtr, int, Vector4*, void>)F("MaterialPropertyBlock::SetVectorImpl_Injected"); pbFloat = (delegate* unmanaged[Cdecl]<IntPtr, int, float, void>)F("MaterialPropertyBlock::SetFloatImpl_Injected");
        matFloat = (delegate* unmanaged[Cdecl]<IntPtr, int, float, void>)F("Material::SetFloatImpl_Injected"); matCol = (delegate* unmanaged[Cdecl]<IntPtr, int, Color*, void>)F("Material::SetColorImpl_Injected");
        gVec = (delegate* unmanaged[Cdecl]<int, Vector4*, void>)F("Shader::SetGlobalVectorImpl_Injected"); gFloat = (delegate* unmanaged[Cdecl]<int, float, void>)F("Shader::SetGlobalFloatImpl");
        glV3 = (delegate* unmanaged[Cdecl]<float, float, float, void>)F("GL::Vertex3");
    }

    [For("UnityEngine.Time::get_time")] private static float Now() => timeNow != null ? timeNow() : Time.time;
    [For("UnityEngine.Time::get_deltaTime")] private static float Dt() => timeDt != null ? timeDt() : Time.deltaTime;
    [For("UnityEngine.Time::get_unscaledTime")] private static float Un() => timeUn != null ? timeUn() : Time.unscaledTime;
    [For("UnityEngine.Time::get_unscaledDeltaTime")] private static float UnDt() => timeUnDt != null ? timeUnDt() : Time.unscaledDeltaTime;
    [For("UnityEngine.Time::get_frameCount")] private static int Frame() => timeFrame != null ? timeFrame() : Time.frameCount;

    // ---- transforms
    [For("UnityEngine.Component::get_transform")]
    private static Transform TrOf(Component c) { if (compTr != null && Native(c) is var n && n != IntPtr.Zero) return FromHandle<Transform>(compTr(n)); return c.transform; }
    [For("UnityEngine.Component::get_gameObject")]
    private static GameObject GoOf(Component c) { if (compGo != null && Native(c) is var n && n != IntPtr.Zero) return FromHandle<GameObject>(compGo(n)); return c.gameObject; }
    [For("UnityEngine.GameObject::get_transform")]
    private static Transform TrOfGo(GameObject g) { if (goTr != null && Native(g) is var n && n != IntPtr.Zero) return FromHandle<Transform>(goTr(n)); return g.transform; }
    [For("UnityEngine.GameObject::get_layer")]
    private static int Layer(GameObject g) { if (goLayer != null && Native(g) is var n && n != IntPtr.Zero) return goLayer(n); return g.layer; }
    [For("UnityEngine.GameObject::get_activeSelf")]
    private static bool SelfOn(GameObject g) { if (goSelf != null && Native(g) is var n && n != IntPtr.Zero) return goSelf(n) != 0; return g.activeSelf; }
    [For("UnityEngine.GameObject::get_activeInHierarchy")]
    private static bool AllOn(GameObject g) { if (goInAll != null && Native(g) is var n && n != IntPtr.Zero) return goInAll(n) != 0; return g.activeInHierarchy; }

    [For("UnityEngine.Transform::get_position")]
    private static Vector3 Pos(Transform t) { if (tPos != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tPos(n, &v); return v; } return t.position; }
    [For("UnityEngine.Transform::set_position")]
    private static void SetPos(Transform t, Vector3 v) { if (tSetPos != null && Native(t) is var n && n != IntPtr.Zero) tSetPos(n, &v); else t.position = v; }
    [For("UnityEngine.Transform::get_rotation")]
    private static Quaternion Rot(Transform t) { if (tRot != null && Native(t) is var n && n != IntPtr.Zero) { Quaternion v; tRot(n, &v); return v; } return t.rotation; }
    [For("UnityEngine.Transform::set_rotation")]
    private static void SetRot(Transform t, Quaternion v) { if (tSetRot != null && Native(t) is var n && n != IntPtr.Zero) tSetRot(n, &v); else t.rotation = v; }
    [For("UnityEngine.Transform::get_localPosition")]
    private static Vector3 LocPos(Transform t) { if (tLocPos != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tLocPos(n, &v); return v; } return t.localPosition; }
    [For("UnityEngine.Transform::set_localPosition")]
    private static void SetLocPos(Transform t, Vector3 v) { if (tSetLocPos != null && Native(t) is var n && n != IntPtr.Zero) tSetLocPos(n, &v); else t.localPosition = v; }
    [For("UnityEngine.Transform::get_localRotation")]
    private static Quaternion LocRot(Transform t) { if (tLocRot != null && Native(t) is var n && n != IntPtr.Zero) { Quaternion v; tLocRot(n, &v); return v; } return t.localRotation; }
    [For("UnityEngine.Transform::set_localRotation")]
    private static void SetLocRot(Transform t, Quaternion v) { if (tSetLocRot != null && Native(t) is var n && n != IntPtr.Zero) tSetLocRot(n, &v); else t.localRotation = v; }
    [For("UnityEngine.Transform::get_localScale")]
    private static Vector3 LocScale(Transform t) { if (tLocScale != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tLocScale(n, &v); return v; } return t.localScale; }
    [For("UnityEngine.Transform::set_localScale")]
    private static void SetLocScale(Transform t, Vector3 v) { if (tSetLocScale != null && Native(t) is var n && n != IntPtr.Zero) tSetLocScale(n, &v); else t.localScale = v; }
    [For("UnityEngine.Transform::get_lossyScale")]
    private static Vector3 Lossy(Transform t) { if (tLossy != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tLossy(n, &v); return v; } return t.lossyScale; }
    [For("UnityEngine.Transform::SetPositionAndRotation")]
    private static void SetBoth(Transform t, Vector3 p, Quaternion q) { if (tSetBoth != null && Native(t) is var n && n != IntPtr.Zero) tSetBoth(n, &p, &q); else t.SetPositionAndRotation(p, q); }
    [For("UnityEngine.Transform::get_forward")]
    private static Vector3 Fwd(Transform t) => Turn(Rot(t), V(0f, 0f, 1f));
    [For("UnityEngine.Transform::get_up")]
    private static Vector3 Up(Transform t) => Turn(Rot(t), V(0f, 1f, 0f));
    [For("UnityEngine.Transform::get_right")]
    private static Vector3 Right(Transform t) => Turn(Rot(t), V(1f, 0f, 0f));
    [For("UnityEngine.Transform::TransformPoint")]
    private static Vector3 Point(Transform t, Vector3 p) { if (tPoint != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tPoint(n, &p, &v); return v; } return t.TransformPoint(p); }
    [For("UnityEngine.Transform::InverseTransformPoint")]
    private static Vector3 InvPoint(Transform t, Vector3 p) { if (tInvPoint != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tInvPoint(n, &p, &v); return v; } return t.InverseTransformPoint(p); }
    [For("UnityEngine.Transform::TransformDirection")]
    private static Vector3 Dir(Transform t, Vector3 p) { if (tDir != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tDir(n, &p, &v); return v; } return t.TransformDirection(p); }
    [For("UnityEngine.Transform::InverseTransformDirection")]
    private static Vector3 InvDir(Transform t, Vector3 p) { if (tInvDir != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tInvDir(n, &p, &v); return v; } return t.InverseTransformDirection(p); }
    [For("UnityEngine.Transform::TransformVector")]
    private static Vector3 Vec(Transform t, Vector3 p) { if (tVec != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tVec(n, &p, &v); return v; } return t.TransformVector(p); }
    [For("UnityEngine.Transform::InverseTransformVector")]
    private static Vector3 InvVec(Transform t, Vector3 p) { if (tInvVec != null && Native(t) is var n && n != IntPtr.Zero) { Vector3 v; tInvVec(n, &p, &v); return v; } return t.InverseTransformVector(p); }
    [For("UnityEngine.Transform::get_localToWorldMatrix")]
    private static Matrix4x4 L2W(Transform t) { if (tL2W != null && Native(t) is var n && n != IntPtr.Zero) { Matrix4x4 v; tL2W(n, &v); return v; } return t.localToWorldMatrix; }
    [For("UnityEngine.Transform::get_worldToLocalMatrix")]
    private static Matrix4x4 W2L(Transform t) { if (tW2L != null && Native(t) is var n && n != IntPtr.Zero) { Matrix4x4 v; tW2L(n, &v); return v; } return t.worldToLocalMatrix; }
    [For("UnityEngine.Transform::get_childCount")]
    private static int Kids(Transform t) { if (tKids != null && Native(t) is var n && n != IntPtr.Zero) return tKids(n); return t.childCount; }

    [For("UnityEngine.Transform::get_parent")]
    private static Transform Parent(Transform t) { if (tUp != null && Native(t) is var n && n != IntPtr.Zero) return FromHandle<Transform>(tUp(n)); return t.parent; }

    // ---- rays (Rays.cs asks the same function; it compares its first 200 answers itself)
    [For("UnityEngine.Physics::Raycast")]
    private static bool Ray6(Vector3 o, Vector3 d, out RaycastHit hit, float far, int mask, QueryTriggerInteraction q)
    {
        if (!On || q != QueryTriggerInteraction.Ignore) return Physics.Raycast(o, d, out hit, far, mask, q);
        float l = MathF.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
        if (!(l > 1e-6f)) return Physics.Raycast(o, d, out hit, far, mask, q);
        return Rays.Cast(o, V(d.x / l, d.y / l, d.z / l), out hit, far, mask);
    }

    // ---- bodies
    [For("UnityEngine.Rigidbody::get_worldCenterOfMass")]
    private static Vector3 Com(Rigidbody r) { if (rCom != null && Native(r) is var n && n != IntPtr.Zero) { Vector3 v; rCom(n, &v); return v; } return r.worldCenterOfMass; }
    [For("UnityEngine.Rigidbody::get_linearVelocity")]
    private static Vector3 Vel(Rigidbody r) { if (rVel != null && Native(r) is var n && n != IntPtr.Zero) { Vector3 v; rVel(n, &v); return v; } return r.linearVelocity; }
    [For("UnityEngine.Rigidbody::set_linearVelocity")]
    private static void SetVel(Rigidbody r, Vector3 v) { if (rSetVel != null && Native(r) is var n && n != IntPtr.Zero) rSetVel(n, &v); else r.linearVelocity = v; }
    [For("UnityEngine.Rigidbody::get_angularVelocity")]
    private static Vector3 Ang(Rigidbody r) { if (rAng != null && Native(r) is var n && n != IntPtr.Zero) { Vector3 v; rAng(n, &v); return v; } return r.angularVelocity; }
    [For("UnityEngine.Rigidbody::set_angularVelocity")]
    private static void SetAng(Rigidbody r, Vector3 v) { if (rSetAng != null && Native(r) is var n && n != IntPtr.Zero) rSetAng(n, &v); else r.angularVelocity = v; }
    [For("UnityEngine.Rigidbody::get_position")]
    private static Vector3 BodyPos(Rigidbody r) { if (rPos != null && Native(r) is var n && n != IntPtr.Zero) { Vector3 v; rPos(n, &v); return v; } return r.position; }
    [For("UnityEngine.Rigidbody::get_rotation")]
    private static Quaternion BodyRot(Rigidbody r) { if (rRot != null && Native(r) is var n && n != IntPtr.Zero) { Quaternion v; rRot(n, &v); return v; } return r.rotation; }
    [For("UnityEngine.Rigidbody::MovePosition")]
    private static void MovePos(Rigidbody r, Vector3 v) { if (rMovePos != null && Native(r) is var n && n != IntPtr.Zero) rMovePos(n, &v); else r.MovePosition(v); }
    [For("UnityEngine.Rigidbody::MoveRotation")]
    private static void MoveRot(Rigidbody r, Quaternion v) { if (rMoveRot != null && Native(r) is var n && n != IntPtr.Zero) rMoveRot(n, &v); else r.MoveRotation(v); }
    [For("UnityEngine.Rigidbody::GetPointVelocity")]
    private static Vector3 PointVel(Rigidbody r, Vector3 p) { if (rPointVel != null && Native(r) is var n && n != IntPtr.Zero) { Vector3 v; rPointVel(n, &p, &v); return v; } return r.GetPointVelocity(p); }
    [For("UnityEngine.Rigidbody::get_mass")]
    private static float Mass(Rigidbody r) { if (rMass != null && Native(r) is var n && n != IntPtr.Zero) return rMass(n); return r.mass; }
    [For("UnityEngine.Rigidbody::get_isKinematic")]
    private static bool Kin(Rigidbody r) { if (rKin != null && Native(r) is var n && n != IntPtr.Zero) return rKin(n) != 0; return r.isKinematic; }
    [For("UnityEngine.Rigidbody::get_detectCollisions")]
    private static bool Cols(Rigidbody r) { if (rCols != null && Native(r) is var n && n != IntPtr.Zero) return rCols(n) != 0; return r.detectCollisions; }
    [For("UnityEngine.Rigidbody::IsSleeping")]
    private static bool Asleep(Rigidbody r) { if (rAsleep != null && Native(r) is var n && n != IntPtr.Zero) return rAsleep(n) != 0; return r.IsSleeping(); }
    [For("UnityEngine.Rigidbody::WakeUp")]
    private static void Wake(Rigidbody r) { if (rWake != null && Native(r) is var n && n != IntPtr.Zero) rWake(n); else r.WakeUp(); }
    [For("UnityEngine.Rigidbody::AddForce")]
    private static void Force(Rigidbody r, Vector3 f, ForceMode m) { if (rForce != null && Native(r) is var n && n != IntPtr.Zero) rForce(n, &f, (int)m); else r.AddForce(f, m); }
    [For("UnityEngine.Rigidbody::AddForceAtPosition")]
    private static void ForceAt(Rigidbody r, Vector3 f, Vector3 p, ForceMode m) { if (rForceAt != null && Native(r) is var n && n != IntPtr.Zero) rForceAt(n, &f, &p, (int)m); else r.AddForceAtPosition(f, p, m); }

    [For("UnityEngine.Collider::get_bounds")]
    private static Bounds Box(Collider c) { if (cBounds != null && Native(c) is var n && n != IntPtr.Zero) { Bounds v; cBounds(n, &v); return v; } return c.bounds; }
    [For("UnityEngine.Collider::ClosestPoint")]
    private static Vector3 Closest(Collider c, Vector3 p) { if (cClosest != null && Native(c) is var n && n != IntPtr.Zero) { Vector3 v; cClosest(n, &p, &v); return v; } return c.ClosestPoint(p); }
    [For("UnityEngine.Collider::get_enabled")]
    private static bool ColOn(Collider c) { if (cOn != null && Native(c) is var n && n != IntPtr.Zero) return cOn(n) != 0; return c.enabled; }
    [For("UnityEngine.Collider::get_isTrigger")]
    private static bool Trig(Collider c) { if (cTrig != null && Native(c) is var n && n != IntPtr.Zero) return cTrig(n) != 0; return c.isTrigger; }
    [For("UnityEngine.Collider::get_attachedRigidbody")]
    private static Rigidbody RbOf(Collider c) { if (cRb != null && Native(c) is var n && n != IntPtr.Zero) return FromHandle<Rigidbody>(cRb(n)); return c.attachedRigidbody; }

    // ---- drawing
    [For("UnityEngine.Renderer::get_bounds")]
    private static Bounds RBox(Renderer r) { if (mrBounds != null && Native(r) is var n && n != IntPtr.Zero) { Bounds v; mrBounds(n, &v); return v; } return r.bounds; }
    [For("UnityEngine.Renderer::get_enabled")]
    private static bool ROn(Renderer r) { if (mrOn != null && Native(r) is var n && n != IntPtr.Zero) return mrOn(n) != 0; return r.enabled; }
    [For("UnityEngine.Renderer::set_enabled")]
    private static void SetROn(Renderer r, bool v) { if (mrSetOn != null && Native(r) is var n && n != IntPtr.Zero) mrSetOn(n, v ? (byte)1 : (byte)0); else r.enabled = v; }
    [For("UnityEngine.Renderer::get_forceRenderingOff")]
    private static bool ROff(Renderer r) { if (mrOff != null && Native(r) is var n && n != IntPtr.Zero) return mrOff(n) != 0; return r.forceRenderingOff; }
    [For("UnityEngine.Renderer::set_forceRenderingOff")]
    private static void SetROff(Renderer r, bool v) { if (mrSetOff != null && Native(r) is var n && n != IntPtr.Zero) mrSetOff(n, v ? (byte)1 : (byte)0); else r.forceRenderingOff = v; }
    [For("UnityEngine.Renderer::get_isVisible")]
    private static bool RSeen(Renderer r) { if (mrSeen != null && Native(r) is var n && n != IntPtr.Zero) return mrSeen(n) != 0; return r.isVisible; }
    [For("UnityEngine.Renderer::SetPropertyBlock")]
    private static void Block(Renderer r, MaterialPropertyBlock b) { if (mrBlock != null && b is not null && Native(r) is var n && n != IntPtr.Zero && Native(b) is var q && q != IntPtr.Zero) mrBlock(n, q); else r.SetPropertyBlock(b); }
    [For("UnityEngine.MaterialPropertyBlock::SetVector")]
    private static void PbVec(MaterialPropertyBlock b, int id, Vector4 v) { if (pbVec != null && Native(b) is var n && n != IntPtr.Zero) pbVec(n, id, &v); else b.SetVector(id, v); }
    [For("UnityEngine.MaterialPropertyBlock::SetFloat")]
    private static void PbFloat(MaterialPropertyBlock b, int id, float v) { if (pbFloat != null && Native(b) is var n && n != IntPtr.Zero) pbFloat(n, id, v); else b.SetFloat(id, v); }
    [For("UnityEngine.Material::SetVector")]
    private static void MatVec(Material m, int id, Vector4 v) { if (matCol != null && Native(m) is var n && n != IntPtr.Zero) matCol(n, id, (Color*)&v); else m.SetVector(id, v); }
    [For("UnityEngine.Material::SetFloat")]
    private static void MatFloat(Material m, int id, float v) { if (matFloat != null && Native(m) is var n && n != IntPtr.Zero) matFloat(n, id, v); else m.SetFloat(id, v); }
    [For("UnityEngine.Shader::SetGlobalVector")]
    private static void GVec(int id, Vector4 v) { if (gVec != null) gVec(id, &v); else Shader.SetGlobalVector(id, v); }
    [For("UnityEngine.Shader::SetGlobalFloat")]
    private static void GFloat(int id, float v) { if (gFloat != null) gFloat(id, v); else Shader.SetGlobalFloat(id, v); }
    [For("UnityEngine.GL::Vertex3")]
    private static void V3(float x, float y, float z) { if (glV3 != null) glV3(x, y, z); else GL.Vertex3(x, y, z); }

    // ---------------------------------------------------------------- the game's lists and arrays
    // (what a list or array of T holds: 0 addresses of objects, 1 plain values, 2 leave it to the usual way: strings, structs that live boxed)
    private static class Of<T>
    {
        public static readonly int Kind = typeof(T) == typeof(string) ? 2 : typeof(T).IsValueType ? (RuntimeHelpers.IsReferenceOrContainsReferences<T>() ? 2 : 1)
            : typeof(Il2CppObjectBase).IsAssignableFrom(typeof(T)) && !typeof(Il2CppSystem.ValueType).IsAssignableFrom(typeof(T)) && !typeof(T).IsAbstract ? 0 : 2;
        public static int Checked, CheckedList;
        public static bool Off;
    }
    private static int listsOff;
    private static bool Same<T>(T a, T b)
    {
        if (Of<T>.Kind == 1) { ref byte x = ref Unsafe.As<T, byte>(ref a); ref byte y = ref Unsafe.As<T, byte>(ref b); for (int i = 0; i < Unsafe.SizeOf<T>(); i++) if (Unsafe.Add(ref x, i) != Unsafe.Add(ref y, i)) return false; return true; }
        var p = a as Il2CppObjectBase; var q = b as Il2CppObjectBase;
        return p is null ? q is null : q is not null && p.Pointer == q.Pointer;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T Read<T>(byte* data, int i)
    {
        if (Of<T>.Kind == 1) return Unsafe.Read<T>(data + (long)i * Unsafe.SizeOf<T>());
        IntPtr p = ((IntPtr*)data)[i];
        if (p == IntPtr.Zero) return default;
        int k = (int)(((ulong)p >> 4) * 0x9E3779B97F4A7C15UL >> 51);
        var o = lately[k];
        if (o != null && Unsafe.Add(ref Unsafe.As<Raw>(o).A, slot) == p && o is T t) return t;
        t = Il2CppObjectPool.Get<T>(p);
        lately[k] = Unsafe.As<T, Il2CppObjectBase>(ref t);
        return t;
    }

    [For("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase`1::get_Item")]
    private static T Item<T>(Il2CppArrayBase<T> a, int i)
    {
        if (!On || Of<T>.Kind == 2 || Of<T>.Off) return a[i];
        byte* p = (byte*)Ptr(a);
        if ((uint)i >= *(uint*)(p + 24)) return a[i];           // (throws as it should)
        var v = Read<T>(p + 32, i);
        if (Of<T>.Checked < 6) { Of<T>.Checked++; var w = a[i]; if (!Same(v, w)) { Of<T>.Off = true; listsOff++; return w; } }
        return v;
    }
    [For("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase`1::set_Item")]
    private static void SetItem<T>(Il2CppArrayBase<T> a, int i, T v)
    {
        if (On && Of<T>.Kind == 1 && !Of<T>.Off && Of<T>.Checked >= 6)
        {
            byte* p = (byte*)Ptr(a);
            if ((uint)i < *(uint*)(p + 24)) { Unsafe.Write(p + 32 + (long)i * Unsafe.SizeOf<T>(), v); return; }
        }
        a[i] = v;
    }
    [For("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase`1::get_Length")]
    [For("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase`1::get_Count")]
    private static int Length<T>(Il2CppArrayBase<T> a) => On ? *(int*)((byte*)Ptr(a) + 24) : a.Length;
    [For("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase::get_Length")]
    private static int Length0(Il2CppArrayBase a) => On ? *(int*)((byte*)Ptr(a) + 24) : a.Length;

    // a List<T> of the game's: _items at 16, _size at 24
    [For("Il2CppSystem.Collections.Generic.List`1::get_Item")]
    private static T ListItem<T>(Il2CppSystem.Collections.Generic.List<T> a, int i)
    {
        if (!On || Of<T>.Kind == 2 || Of<T>.Off) return a[i];
        byte* p = (byte*)Ptr(a);
        if ((uint)i >= *(uint*)(p + 24)) return a[i];
        byte* q = *(byte**)(p + 16);
        if (q == null || (uint)i >= *(uint*)(q + 24)) return a[i];
        var v = Read<T>(q + 32, i);
        if (Of<T>.CheckedList < 6) { Of<T>.CheckedList++; var w = a[i]; if (!Same(v, w)) { Of<T>.Off = true; listsOff++; return w; } }
        return v;
    }
    private static int listChecked; private static bool listOff;
    [For("Il2CppSystem.Collections.Generic.List`1::get_Count")]
    private static int ListCount<T>(Il2CppSystem.Collections.Generic.List<T> a)
    {
        if (!On || listOff) return a.Count;
        int n = *(int*)((byte*)Ptr(a) + 24);
        if (listChecked < 60) { listChecked++; int m = a.Count; if (m != n) { listOff = true; return m; } }
        return n;
    }

    // ---------------------------------------------------------------- sums (FastMath: compared with Unity's in the editor, bench TempFast)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 V(float x, float y, float z) { Unsafe.SkipInit(out Vector3 v); v.x = x; v.y = y; v.z = z; return v; }
    [For("UnityEngine.Vector3::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Vector3 New3(float x, float y, float z) => V(x, y, z);
    [For("UnityEngine.Vector3::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void New3(ref Vector3 v, float x, float y, float z) { v.x = x; v.y = y; v.z = z; }
    [For("UnityEngine.Vector2::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Vector2 New2(float x, float y) { Unsafe.SkipInit(out Vector2 v); v.x = x; v.y = y; return v; }
    [For("UnityEngine.Vector2::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void New2(ref Vector2 v, float x, float y) { v.x = x; v.y = y; }
    [For("UnityEngine.Vector4::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Vector4 New4(float x, float y, float z, float w) { Unsafe.SkipInit(out Vector4 v); v.x = x; v.y = y; v.z = z; v.w = w; return v; }
    [For("UnityEngine.Vector4::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void New4(ref Vector4 v, float x, float y, float z, float w) { v.x = x; v.y = y; v.z = z; v.w = w; }
    [For("UnityEngine.Quaternion::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Quaternion NewQ(float x, float y, float z, float w) { Unsafe.SkipInit(out Quaternion v); v.x = x; v.y = y; v.z = z; v.w = w; return v; }
    [For("UnityEngine.Quaternion::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void NewQ(ref Quaternion v, float x, float y, float z, float w) { v.x = x; v.y = y; v.z = z; v.w = w; }
    [For("UnityEngine.Color::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Color NewC(float r, float g, float b, float a) { Unsafe.SkipInit(out Color v); v.r = r; v.g = g; v.b = b; v.a = a; return v; }
    [For("UnityEngine.Color::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void NewC(ref Color v, float r, float g, float b, float a) { v.r = r; v.g = g; v.b = b; v.a = a; }
    [For("UnityEngine.Color::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Color NewC3(float r, float g, float b) => NewC(r, g, b, 1f);
    [For("UnityEngine.Color::.ctor")] [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void NewC3(ref Color v, float r, float g, float b) { v.r = r; v.g = g; v.b = b; v.a = 1f; }
    [For("UnityEngine.Bounds::.ctor")] private static Bounds NewB(Vector3 c, Vector3 s) { Unsafe.SkipInit(out Bounds b); b.m_Center = c; b.m_Extents = V(s.x * 0.5f, s.y * 0.5f, s.z * 0.5f); return b; }
    [For("UnityEngine.Bounds::.ctor")] private static void NewB(ref Bounds b, Vector3 c, Vector3 s) { b.m_Center = c; b.m_Extents = V(s.x * 0.5f, s.y * 0.5f, s.z * 0.5f); }

    [For("UnityEngine.Vector3::get_up")] private static Vector3 VUp() => V(0f, 1f, 0f);
    [For("UnityEngine.Vector3::get_down")] private static Vector3 VDown() => V(0f, -1f, 0f);
    [For("UnityEngine.Vector3::get_right")] private static Vector3 VRight() => V(1f, 0f, 0f);
    [For("UnityEngine.Vector3::get_left")] private static Vector3 VLeft() => V(-1f, 0f, 0f);
    [For("UnityEngine.Vector3::get_forward")] private static Vector3 VFwd() => V(0f, 0f, 1f);
    [For("UnityEngine.Vector3::get_back")] private static Vector3 VBack() => V(0f, 0f, -1f);
    [For("UnityEngine.Vector3::get_zero")] private static Vector3 VZero() => default;
    [For("UnityEngine.Vector3::get_one")] private static Vector3 VOne() => V(1f, 1f, 1f);
    [For("UnityEngine.Vector3::op_Multiply")] private static Vector3 VMul(Vector3 a, float k) => V(a.x * k, a.y * k, a.z * k);
    [For("UnityEngine.Vector3::op_Multiply")] private static Vector3 VMul(float k, Vector3 a) => V(a.x * k, a.y * k, a.z * k);
    [For("UnityEngine.Vector3::op_Division")] private static Vector3 VDiv(Vector3 a, float k) => V(a.x / k, a.y / k, a.z / k);
    [For("UnityEngine.Vector3::op_Addition")] private static Vector3 VAdd(Vector3 a, Vector3 b) => V(a.x + b.x, a.y + b.y, a.z + b.z);
    [For("UnityEngine.Vector3::op_Subtraction")] private static Vector3 VSub(Vector3 a, Vector3 b) => V(a.x - b.x, a.y - b.y, a.z - b.z);
    [For("UnityEngine.Vector3::op_UnaryNegation")] private static Vector3 VNeg(Vector3 a) => V(-a.x, -a.y, -a.z);
    [For("UnityEngine.Quaternion::get_identity")] private static Quaternion QId() => NewQ(0f, 0f, 0f, 1f);
    [For("UnityEngine.Color::get_clear")] private static Color CClear() => default;
    [For("UnityEngine.Color::op_Implicit")] private static Vector4 CToV(Color c) => New4(c.r, c.g, c.b, c.a);
    [For("UnityEngine.Color::op_Implicit")] private static Color VToC(Vector4 c) => NewC(c.x, c.y, c.z, c.w);
    [For("UnityEngine.Mathf::Max")] private static float Max(float a, float b) => a > b ? a : b;
    [For("UnityEngine.Mathf::Min")] private static float Min(float a, float b) => a < b ? a : b;
    [For("UnityEngine.Mathf::Max")] private static int Max(int a, int b) => a > b ? a : b;
    [For("UnityEngine.Mathf::Min")] private static int Min(int a, int b) => a < b ? a : b;

    [For("UnityEngine.RaycastHit::get_point")] private static Vector3 HitAt(ref RaycastHit h) => h.m_Point;
    [For("UnityEngine.RaycastHit::get_normal")] private static Vector3 HitN(ref RaycastHit h) => h.m_Normal;
    [For("UnityEngine.RaycastHit::get_distance")] private static float HitFar(ref RaycastHit h) => h.m_Distance;
    [For("UnityEngine.Bounds::get_center")] private static Vector3 BMid(ref Bounds b) => b.m_Center;
    [For("UnityEngine.Bounds::get_extents")] private static Vector3 BExt(ref Bounds b) => b.m_Extents;
    [For("UnityEngine.Bounds::get_size")] private static Vector3 BSize(ref Bounds b) => V(b.m_Extents.x * 2f, b.m_Extents.y * 2f, b.m_Extents.z * 2f);
    [For("UnityEngine.Bounds::get_min")] private static Vector3 BMin(ref Bounds b) => VSub(b.m_Center, b.m_Extents);
    [For("UnityEngine.Bounds::get_max")] private static Vector3 BMax(ref Bounds b) => VAdd(b.m_Center, b.m_Extents);
    [For("UnityEngine.Bounds::Contains")] private static bool BHas(ref Bounds b, Vector3 p) => MathF.Abs(p.x - b.m_Center.x) <= b.m_Extents.x && MathF.Abs(p.y - b.m_Center.y) <= b.m_Extents.y && MathF.Abs(p.z - b.m_Center.z) <= b.m_Extents.z;

    [For("UnityEngine.Quaternion::op_Multiply")]
    private static Quaternion QMul(Quaternion a, Quaternion b) => NewQ(a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z, a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
    [For("UnityEngine.Quaternion::op_Multiply")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 Turn(Quaternion q, Vector3 p)
    {
        float x = q.x * 2f, y = q.y * 2f, z = q.z * 2f, xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
        return V((1f - (yy + zz)) * p.x + (xy - wz) * p.y + (xz + wy) * p.z, (xy + wz) * p.x + (1f - (xx + zz)) * p.y + (yz - wx) * p.z, (xz - wy) * p.x + (yz + wx) * p.y + (1f - (xx + yy)) * p.z);
    }
    [For("UnityEngine.Quaternion::Inverse")] private static Quaternion QInv(Quaternion q) => NewQ(-q.x, -q.y, -q.z, q.w);
    [For("UnityEngine.Quaternion::AngleAxis")]
    private static Quaternion Around(float deg, Vector3 a)
    {
        float l = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
        if (!(l > 1e-5f)) return Quaternion.AngleAxis(deg, a);
        float h = deg * 0.5f * (MathF.PI / 180f), s = MathF.Sin(h) / l;
        return NewQ(a.x * s, a.y * s, a.z * s, MathF.Cos(h));
    }
    [For("UnityEngine.Quaternion::Euler")]
    private static Quaternion Euler(float x, float y, float z)
    {
        const float k = 0.5f * (MathF.PI / 180f);
        float sx = MathF.Sin(x * k), cx = MathF.Cos(x * k), sy = MathF.Sin(y * k), cy = MathF.Cos(y * k), sz = MathF.Sin(z * k), cz = MathF.Cos(z * k);
        return NewQ(cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
    }
    [For("UnityEngine.Quaternion::LookRotation")]
    private static Quaternion Look(Vector3 f, Vector3 up)
    {
        float l = MathF.Sqrt(f.x * f.x + f.y * f.y + f.z * f.z);
        if (!(l > 1e-4f)) return Quaternion.LookRotation(f, up);
        f = V(f.x / l, f.y / l, f.z / l);
        var r = V(up.y * f.z - up.z * f.y, up.z * f.x - up.x * f.z, up.x * f.y - up.y * f.x);
        l = MathF.Sqrt(r.x * r.x + r.y * r.y + r.z * r.z);
        if (!(l > 1e-3f)) return Quaternion.LookRotation(f, up);
        r = V(r.x / l, r.y / l, r.z / l);
        var u = V(f.y * r.z - f.z * r.y, f.z * r.x - f.x * r.z, f.x * r.y - f.y * r.x);
        float tr = r.x + u.y + f.z;
        if (tr > 0f) { float s = MathF.Sqrt(tr + 1f), k = 0.5f / s; return NewQ((u.z - f.y) * k, (f.x - r.z) * k, (r.y - u.x) * k, s * 0.5f); }
        if (r.x >= u.y && r.x >= f.z) { float s = MathF.Sqrt(1f + r.x - u.y - f.z), k = 0.5f / s; return NewQ(0.5f * s, (r.y + u.x) * k, (r.z + f.x) * k, (u.z - f.y) * k); }
        if (u.y > f.z) { float s = MathF.Sqrt(1f + u.y - r.x - f.z), k = 0.5f / s; return NewQ((u.x + r.y) * k, 0.5f * s, (f.y + u.z) * k, (f.x - r.z) * k); }
        { float s = MathF.Sqrt(1f + f.z - r.x - u.y), k = 0.5f / s; return NewQ((f.x + r.z) * k, (f.y + u.z) * k, 0.5f * s, (r.y - u.x) * k); }
    }
    [For("UnityEngine.Quaternion::LookRotation")]
    private static Quaternion Look(Vector3 f) => Look(f, V(0f, 1f, 0f));

    [For("UnityEngine.Matrix4x4::MultiplyPoint3x4")]
    private static Vector3 MPoint(ref Matrix4x4 m, Vector3 p) => V(m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13, m.m20 * p.x + m.m21 * p.y + m.m22 * p.z + m.m23);
    [For("UnityEngine.Matrix4x4::MultiplyVector")]
    private static Vector3 MVec(ref Matrix4x4 m, Vector3 p) => V(m.m00 * p.x + m.m01 * p.y + m.m02 * p.z, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z, m.m20 * p.x + m.m21 * p.y + m.m22 * p.z);
    // (Unity keeps columns, .NET rows: the same numbers in memory are the turned-over matrix, so a * b is b' * a' there)
    [For("UnityEngine.Matrix4x4::op_Multiply")]
    private static Matrix4x4 MMul(Matrix4x4 a, Matrix4x4 b)
    {
        var r = Unsafe.As<Matrix4x4, System.Numerics.Matrix4x4>(ref b) * Unsafe.As<Matrix4x4, System.Numerics.Matrix4x4>(ref a);
        return Unsafe.As<System.Numerics.Matrix4x4, Matrix4x4>(ref r);
    }
    [For("UnityEngine.Matrix4x4::get_inverse")]
    private static Matrix4x4 MInv(ref Matrix4x4 m)
    {
        if (!System.Numerics.Matrix4x4.Invert(Unsafe.As<Matrix4x4, System.Numerics.Matrix4x4>(ref m), out var r)) return m.inverse;
        return Unsafe.As<System.Numerics.Matrix4x4, Matrix4x4>(ref r);
    }
    [For("UnityEngine.Matrix4x4::get_identity")]
    private static Matrix4x4 MId() { Matrix4x4 m = default; m.m00 = m.m11 = m.m22 = m.m33 = 1f; return m; }

    // Where the middle of a limb or his trunk runs at a height (the game: a few points a chain, straight between them; the same for every body, for good).
    // Asked for with every place on his skin that is worked out; kept here for each millimetre, straight between those.
    private const int AxLow = -300, AxMany = 3000, AxChains = 8;
    private static readonly Vector2[] axis = new Vector2[AxMany * AxChains];
    private static readonly bool[] axisKnown = new bool[AxMany * AxChains];
    [For("ImpactLab.HumanoidTissue::AxisXZ")]
    private static Vector2 AxisXZ(int chain, float y)
    {
        float f = y * 1000f - AxLow;
        if (!((uint)chain < AxChains && f >= 0f && f < AxMany - 2)) return ImpactLab.HumanoidTissue.AxisXZ(chain, y);
        int i = (int)f, k = chain * AxMany + i;
        if (!axisKnown[k] && !AskAxis(chain, i) || !axisKnown[k + 1] && !AskAxis(chain, i + 1)) return ImpactLab.HumanoidTissue.AxisXZ(chain, y);
        f -= i;
        Vector2 a = axis[k], b = axis[k + 1];
        a.x += (b.x - a.x) * f; a.y += (b.y - a.y) * f;
        return a;
    }
    private static bool AskAxis(int chain, int i)
    {
        var v = ImpactLab.HumanoidTissue.AxisXZ(chain, (i + AxLow) * 0.001f);
        if (v.x == 0f && v.y == 0f) return false;                    // (the game hasn't made its table yet)
        axis[chain * AxMany + i] = v;
        return axisKnown[chain * AxMany + i] = true;
    }

    // ---------------------------------------------------------------- against the usual way, once, on real things
    internal static bool Tested;
    private static string saidOff = "";
    /// <summary>Every function above asked both ways on a camera, somebody's part and its collider and renderer; what differs isn't used.</summary>
    internal static void SelfTest(Transform t, Rigidbody rb, Collider col, Renderer mr)
    {
        if (Tested || !On || t is null || rb is null || col is null || mr is null) return;
        Tested = true;
        int n = 0, bad = 0;
        var off = new StringBuilder();
        void Say(string what, bool same) { n++; if (!same) { bad++; off.Append(off.Length > 0 ? ", " : "").Append(what); } }
        static bool C(Vector3 a, Vector3 b) => MathF.Abs(a.x - b.x) + MathF.Abs(a.y - b.y) + MathF.Abs(a.z - b.z) < 1e-3f + 1e-4f * (MathF.Abs(a.x) + MathF.Abs(a.y) + MathF.Abs(a.z));
        static bool CQ(Quaternion a, Quaternion b) => MathF.Abs(MathF.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w) - 1f) < 1e-3f;
        static bool CM(Matrix4x4 a, Matrix4x4 b) { float* x = &a.m00, y = &b.m00; for (int i = 0; i < 16; i++) if (MathF.Abs(x[i] - y[i]) > 1e-3f + 1e-3f * MathF.Abs(x[i])) return false; return true; }
        try
        {
            var go = t.gameObject;
            var part = rb.transform;
            Vector3 p = V(0.31f, -0.22f, 0.57f), w = part.position;
            if (compTr != null && !(TrOf(rb).Pointer == part.Pointer)) { compTr = null; Say("transform", false); } else Say("transform", true);
            if (compGo != null && !(GoOf(t).Pointer == go.Pointer)) { compGo = null; Say("gameObject", false); } else Say("gameObject", true);
            if (goTr != null && !(TrOfGo(go).Pointer == t.Pointer)) { goTr = null; Say("gameObject.transform", false); } else Say("gameObject.transform", true);
            { bool s = Layer(go) == go.layer; Say("layer", s); if (!s) goLayer = null; }
            { bool s = SelfOn(go) == go.activeSelf && AllOn(go) == go.activeInHierarchy; Say("active", s); if (!s) goSelf = goInAll = null; }
            { var a = Parent(part); var b = part.parent; bool s = a is null ? b is null : b is not null && a.Pointer == b.Pointer; Say("parent", s); if (!s) tUp = null; }
            { bool s = C(Pos(part), part.position); Say("position", s); if (!s) tPos = null; }
            { bool s = CQ(Rot(part), part.rotation); Say("rotation", s); if (!s) tRot = null; }
            { bool s = C(LocPos(part), part.localPosition); Say("localPosition", s); if (!s) tLocPos = null; }
            { bool s = CQ(LocRot(part), part.localRotation); Say("localRotation", s); if (!s) tLocRot = null; }
            { bool s = C(LocScale(part), part.localScale); Say("localScale", s); if (!s) tLocScale = null; }
            { bool s = C(Lossy(part), part.lossyScale); Say("lossyScale", s); if (!s) tLossy = null; }
            { bool s = C(Fwd(part), part.forward) && C(Up(part), part.up) && C(Right(part), part.right); Say("forward, up, right", s); if (!s) tRot = null; }
            { bool s = C(Point(part, p), part.TransformPoint(p)); Say("TransformPoint", s); if (!s) tPoint = null; }
            { bool s = C(InvPoint(part, w), part.InverseTransformPoint(w)) && C(InvPoint(part, p), part.InverseTransformPoint(p)); Say("InverseTransformPoint", s); if (!s) tInvPoint = null; }
            { bool s = C(Dir(part, p), part.TransformDirection(p)); Say("TransformDirection", s); if (!s) tDir = null; }
            { bool s = C(InvDir(part, p), part.InverseTransformDirection(p)); Say("InverseTransformDirection", s); if (!s) tInvDir = null; }
            { bool s = CM(L2W(part), part.localToWorldMatrix); Say("localToWorldMatrix", s); if (!s) tL2W = null; }
            { bool s = CM(W2L(part), part.worldToLocalMatrix); Say("worldToLocalMatrix", s); if (!s) tW2L = null; }
            { bool s = Kids(part) == part.childCount; Say("childCount", s); if (!s) tKids = null; }
            { bool s = C(Com(rb), rb.worldCenterOfMass); Say("worldCenterOfMass", s); if (!s) rCom = null; }
            { bool s = C(Vel(rb), rb.linearVelocity); Say("linearVelocity", s); if (!s) rVel = null; }
            { bool s = C(Ang(rb), rb.angularVelocity); Say("angularVelocity", s); if (!s) rAng = null; }
            { bool s = C(BodyPos(rb), rb.position); Say("body position", s); if (!s) rPos = null; }
            { bool s = CQ(BodyRot(rb), rb.rotation); Say("body rotation", s); if (!s) rRot = null; }
            { bool s = C(PointVel(rb, w), rb.GetPointVelocity(w)); Say("GetPointVelocity", s); if (!s) rPointVel = null; }
            { bool s = MathF.Abs(Mass(rb) - rb.mass) < 1e-4f; Say("mass", s); if (!s) rMass = null; }
            { bool s = Kin(rb) == rb.isKinematic; Say("isKinematic", s); if (!s) rKin = null; }
            { bool s = Cols(rb) == rb.detectCollisions; Say("detectCollisions", s); if (!s) rCols = null; }
            { bool s = Asleep(rb) == rb.IsSleeping(); Say("IsSleeping", s); if (!s) rAsleep = null; }
            { var a = Box(col); var b = col.bounds; bool s = C(a.m_Center, b.m_Center) && C(a.m_Extents, b.m_Extents); Say("collider bounds", s); if (!s) cBounds = null; }
            { bool s = C(Closest(col, w), col.ClosestPoint(w)); Say("ClosestPoint", s); if (!s) cClosest = null; }
            { bool s = ColOn(col) == col.enabled; Say("collider enabled", s); if (!s) cOn = null; }
            { bool s = Trig(col) == col.isTrigger; Say("isTrigger", s); if (!s) cTrig = null; }
            { var a = RbOf(col); var b = col.attachedRigidbody; bool s = a is null ? b is null : b is not null && a.Pointer == b.Pointer; Say("attachedRigidbody", s); if (!s) cRb = null; }
            { var a = RBox(mr); var b = mr.bounds; bool s = C(a.m_Center, b.m_Center) && C(a.m_Extents, b.m_Extents); Say("renderer bounds", s); if (!s) mrBounds = null; }
            { bool s = ROn(mr) == mr.enabled && ROff(mr) == mr.forceRenderingOff && RSeen(mr) == mr.isVisible; Say("renderer on", s); if (!s) mrOn = mrOff = mrSeen = null; }
            { bool s = Now() == Time.time && Dt() == Time.deltaTime && Un() == Time.unscaledTime && UnDt() == Time.unscaledDeltaTime && Frame() == Time.frameCount; Say("time", s); if (!s) { timeNow = timeDt = timeUn = timeUnDt = null; timeFrame = null; } }
            Object nothing = null;
            { bool s = Eq(t, nothing) == (t == nothing) && Eq(rb, rb) && !Eq(t, part) && Ne(col, null) && There(mr); Say("is it there", s); if (!s) On = false; }
            Say("turning", CQ(QMul(t.rotation, part.rotation), t.rotation * part.rotation) && C(Turn(part.rotation, p), part.rotation * p) && CQ(Euler(20f, -130f, 47f), Quaternion.Euler(20f, -130f, 47f)) && CQ(Around(77f, p), Quaternion.AngleAxis(77f, p)) && CQ(Look(p, VUp()), Quaternion.LookRotation(p, VUp())) && CQ(QInv(part.rotation), Quaternion.Inverse(part.rotation)));
            { var a = part.localToWorldMatrix; var b = t.localToWorldMatrix; Say("matrices", CM(MMul(a, b), a * b) && CM(MInv(ref a), a.inverse) && C(MPoint(ref a, p), a.MultiplyPoint3x4(p)) && C(MVec(ref a, p), a.MultiplyVector(p))); }
        }
        catch (Exception e) { bad++; off.Append(" (stopped: " + e.Message + ")"); }
        saidOff = off.ToString();
        if (bad > 0) Plugin.L.LogWarning($"Sanguine: direct calls: {bad} of {n} answered differently and are left out: {off}");
        else Plugin.L.LogInfo($"Sanguine: direct calls into the game: {n} kinds checked against the usual way, all the same{(missing > 0 ? $" ({missing} not there)" : "")}");
        if (Settings.DebugLog.Value) Measure(rb.transform, rb);
    }

    // what it saves (the log: how long each takes, both ways)
    private static void Measure(Transform t, Rigidbody rb)
    {
        const int N = 2000;
        static double Us(Action a) { a(); long s = System.Diagnostics.Stopwatch.GetTimestamp(); a(); return (System.Diagnostics.Stopwatch.GetTimestamp() - s) * 1e6 / System.Diagnostics.Stopwatch.Frequency / N; }
        float sum = 0f; int c = 0;
        double p0 = Us(() => { for (int i = 0; i < N; i++) sum += t.position.x; }), p1 = Us(() => { for (int i = 0; i < N; i++) sum += Pos(t).x; });
        double e0 = Us(() => { for (int i = 0; i < N; i++) if (t == null) c++; }), e1 = Us(() => { for (int i = 0; i < N; i++) if (Eq(t, null)) c++; });
        double t0 = Us(() => { for (int i = 0; i < N; i++) if (rb.transform is null) c++; }), t1 = Us(() => { for (int i = 0; i < N; i++) if (TrOf(rb) is null) c++; });
        double w0 = Us(() => { for (int i = 0; i < N; i++) if (t.WasCollected) c++; }), w1 = Us(() => { for (int i = 0; i < N; i++) if (WasCollected(t)) c++; });
        Plugin.L.LogInfo($"Sanguine: direct calls save (microseconds each, the usual way -> direct): position {p0:0.000} -> {p1:0.000}, == null {e0:0.000} -> {e1:0.000}, transform {t0:0.000} -> {t1:0.000}, WasCollected {w0:0.000} -> {w1:0.000}{(sum == 1.5f || c < 0 ? "." : "")}");
    }
    internal static string Status => !On ? $"direct calls off ({Why})" : !Tested ? "direct calls on (not checked yet)" : saidOff.Length > 0 ? $"direct calls on but for {saidOff}" : $"direct calls on{(listOff || listsOff > 0 ? $" (lists left out {listsOff + (listOff ? 1 : 0)})" : "")}";
}
