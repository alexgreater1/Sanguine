using System;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (182) The game's wounds of one body (HumanoidTissue.Craters), read and changed where they lie. Since 0.10.148b each `items[i]` made a boxed copy
/// of the whole wound (~250 bytes, a wrapper and a handle), and a shot-up body has a hundred of them, looked through several times for every hole of ours:
/// a good part of what made shooting somebody slow. The first ones are compared with such copies; if they differ, copies are used as before.
/// </summary>
internal readonly unsafe struct GameWounds
{
    private static bool tried, off;
    private static int size, checks;
    internal static int oRest, oNormal, oAxis, oRadius, oStretch, oAmount, oCap, oOpening, oChain, oPart, oExit, oTwin, oLook, oCoreC, oWave1, oWave2;
    internal static string How => off ? "copied one by one" : checks > 0 ? "read where they lie" : "none yet";

    private readonly Il2CppArrayBase<HumanoidTissue.Crater> items;
    private readonly byte* at;
    public readonly int Count;
    public bool There => items != null;

    private GameWounds(Il2CppArrayBase<HumanoidTissue.Crater> a, int n) { items = a; Count = n; at = off ? null : (byte*)Fast.Ptr(a) + 32; }
    public static GameWounds Of(HumanoidTissue t)
    {
        var l = t?.Craters;
        var a = l?._items;
        if (a == null) return default;
        if (!tried) Look();
        return new GameWounds(a, Math.Min(l.Count, a.Length));
    }
    public GameWound this[int i]
    {
        get
        {
            if ((uint)i >= (uint)Count) throw new IndexOutOfRangeException();
            if (at == null) return new GameWound(null, items[i], items, i);
            var w = new GameWound(at + (long)i * size, null, items, i);
            if (checks >= 60) return w;
            checks++;
            var c = items[i];
            if (Same(w, c)) return w;
            off = true;
            Plugin.L.LogWarning("Sanguine: the game's wounds lie differently than expected: copied one by one (slower)");
            return new GameWound(null, c, items, i);
        }
    }
    private static bool Same(GameWound w, HumanoidTissue.Crater c)
    {
        Vector4 l = c.Look, w2 = c.Wave2;
        return w.Radius == c.Radius && w.Part == c.Part && w.Chain == c.Chain && w.Exit == c.Exit && w.Twin == c.Twin && w.Cap == c.Cap && w.Amount == c.Amount && w.Stretch == c.Stretch && w.CoreC == c.CoreC && w.Opening == c.Opening
            && w.Rest.x == c.Rest.x && w.Rest.z == c.Rest.z && w.Normal.y == c.Normal.y && w.Axis.x == c.Axis.x && w.Look.x == l.x && w.Look.w == l.w && w.Wave2.x == w2.x;
    }
    private static void Look()
    {
        tried = true;
        try
        {
            if (!Fast.On) { off = true; return; }
            IntPtr k = Il2CppClassPointerStore<HumanoidTissue.Crater>.NativeClassPtr;
            uint align = 0;
            size = IL2CPP.il2cpp_class_value_size(k, ref align);
            int O(string n) { IntPtr f = IL2CPP.GetIl2CppField(k, n); if (f == IntPtr.Zero) throw new Exception("no " + n); return (int)IL2CPP.il2cpp_field_get_offset(f) - 16; }      // (told as for a boxed one: 16 bytes of header)
            oRest = O("Rest"); oNormal = O("Normal"); oAxis = O("Axis"); oRadius = O("Radius"); oStretch = O("Stretch"); oAmount = O("Amount"); oCap = O("Cap"); oOpening = O("Opening"); oChain = O("Chain"); oPart = O("Part");
            oExit = O("Exit"); oTwin = O("Twin"); oLook = O("Look"); oCoreC = O("CoreC"); oWave1 = O("Wave1"); oWave2 = O("Wave2");
            if (size < 100 || size > 2000 || oRest < 0) throw new Exception($"{size} bytes, its place at {oRest}");
        }
        catch (Exception e) { off = true; Plugin.L.LogInfo($"Sanguine: the game's wounds copied one by one ({e.Message})"); }
    }
}

/// <summary>One of them. What is set counts at once; Save() after it all the same (for the copies).</summary>
internal readonly unsafe struct GameWound
{
    private readonly byte* p;
    private readonly HumanoidTissue.Crater c;
    private readonly Il2CppArrayBase<HumanoidTissue.Crater> from;
    private readonly int i;
    internal GameWound(byte* p, HumanoidTissue.Crater c, Il2CppArrayBase<HumanoidTissue.Crater> from, int i) { this.p = p; this.c = c; this.from = from; this.i = i; }
    public void Save() { if (p == null) from[i] = c; }

    public Vector3 Rest => p != null ? *(Vector3*)(p + GameWounds.oRest) : (Vector3)c.Rest;
    public Vector3 Normal => p != null ? *(Vector3*)(p + GameWounds.oNormal) : (Vector3)c.Normal;
    public Vector3 Axis => p != null ? *(Vector3*)(p + GameWounds.oAxis) : (Vector3)c.Axis;
    public Vector4 Look => p != null ? *(Vector4*)(p + GameWounds.oLook) : (Vector4)c.Look;
    public Vector4 Wave1 => p != null ? *(Vector4*)(p + GameWounds.oWave1) : (Vector4)c.Wave1;
    public Vector4 Wave2 => p != null ? *(Vector4*)(p + GameWounds.oWave2) : (Vector4)c.Wave2;
    public int Chain => p != null ? *(int*)(p + GameWounds.oChain) : c.Chain;
    public int Part => p != null ? *(int*)(p + GameWounds.oPart) : c.Part;
    public bool Exit => p != null ? p[GameWounds.oExit] != 0 : c.Exit;
    public bool Twin => p != null ? p[GameWounds.oTwin] != 0 : c.Twin;
    public float Stretch => p != null ? *(float*)(p + GameWounds.oStretch) : c.Stretch;
    public float CoreC => p != null ? *(float*)(p + GameWounds.oCoreC) : c.CoreC;
    public float Radius { get => p != null ? *(float*)(p + GameWounds.oRadius) : c.Radius; set { if (p != null) *(float*)(p + GameWounds.oRadius) = value; else c.Radius = value; } }
    public float Amount { get => p != null ? *(float*)(p + GameWounds.oAmount) : c.Amount; set { if (p != null) *(float*)(p + GameWounds.oAmount) = value; else c.Amount = value; } }
    public float Cap { get => p != null ? *(float*)(p + GameWounds.oCap) : c.Cap; set { if (p != null) *(float*)(p + GameWounds.oCap) = value; else c.Cap = value; } }
    public float Opening { get => p != null ? *(float*)(p + GameWounds.oOpening) : c.Opening; set { if (p != null) *(float*)(p + GameWounds.oOpening) = value; else c.Opening = value; } }
}