using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Project Carl's build strips AssetBundle.LoadAsset from the managed API, but Unity's
/// native implementation is still in UnityPlayer.dll. We call it directly (an "icall").
///
/// Unity 6 signature of the native side:
///   IntPtr AssetBundle::LoadAsset_Internal_Injected(IntPtr self, ref ManagedSpanWrapper name, Type type)
/// where self is the native object pointer, name is a UTF-16 span, and the result is a GC handle.
/// </summary>
internal static unsafe class NativeLoad
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SpanWrapper
    {
        public void* Begin;
        public int Length;
    }

    private static readonly string[] Names =
    {
        "UnityEngine.AssetBundle::LoadAsset_Internal_Injected",
        "UnityEngine.AssetBundle::LoadAsset_Internal_Injected(System.IntPtr,UnityEngine.Bindings.ManagedSpanWrapper&,System.Type)",
        "UnityEngine.AssetBundle::LoadAsset_Internal",
    };

    private static IntPtr fn;

    private static IntPtr Fn()
    {
        if (fn == IntPtr.Zero)
        {
            foreach (var n in Names)
            {
                fn = IL2CPP.il2cpp_resolve_icall(n);
                if (fn != IntPtr.Zero) break;
            }
            if (fn == IntPtr.Zero) throw new Exception("this game build has no AssetBundle.LoadAsset native function");
        }
        return fn;
    }

    /// <summary>Any asset of the bundle by name and il2cpp type: its object's pointer (0 if not found). Wrap it (new T(ptr)), never cast.</summary>
    public static IntPtr LoadObject(AssetBundle bundle, string assetName, Il2CppSystem.Type il2cppType)
    {
        var f = Fn();
        IntPtr result;
        fixed (char* chars = assetName)
        {
            var span = new SpanWrapper { Begin = chars, Length = assetName.Length };
            result = ((delegate* unmanaged[Cdecl]<IntPtr, SpanWrapper*, IntPtr, IntPtr>)f)(bundle.GetCachedPtr(), &span, il2cppType.Pointer);
        }
        return result == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_gchandle_get_target(result);
    }

    public static Shader LoadShader(AssetBundle bundle, string assetName, string shaderName)
    {
        var found = UnityEngine.Shader.Find(shaderName);
        if (found != null) return found;

        var f = Fn();
        IntPtr self = bundle.GetCachedPtr();
        IntPtr type = Il2CppType.Of<Shader>().Pointer;
        IntPtr result;
        fixed (char* chars = assetName)
        {
            var span = new SpanWrapper { Begin = chars, Length = assetName.Length };
            result = ((delegate* unmanaged[Cdecl]<IntPtr, SpanWrapper*, IntPtr, IntPtr>)f)(self, &span, type);
        }

        // Once loaded, the shader is also registered by name: prefer that lookup, since it
        // needs no guessing about the native return value.
        var byName = UnityEngine.Shader.Find(shaderName);
        if (byName != null) return byName;
        return FromHandle(result, shaderName);
    }

    // Unity 6 returns UnityEngine.Object results from icalls as a GC handle (pointer-sized,
    // so its value can be any size). Same approach as CARLBloodColors' content loading.
    // Never TryCast/Cast here: the game's protection breaks il2cpp's type checks and that
    // reads invalid memory. Wrap the pointer directly and check the name instead.
    // The handle is deliberately never freed: freeing a value that turned out not to be our
    // handle would corrupt other mods' and the game's objects, and two handles cost nothing.
    private static Shader FromHandle(IntPtr handle, string shaderName)
    {
        if (handle == IntPtr.Zero) return null;
        IntPtr obj = IL2CPP.il2cpp_gchandle_get_target(handle);
        if (obj == IntPtr.Zero) return null;
        var shader = new Shader(obj);
        return shader.name == shaderName ? shader : null;
    }
}
