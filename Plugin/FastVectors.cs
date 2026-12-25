using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using U2 = UnityEngine.Vector2;
using U3 = UnityEngine.Vector3;
using U4 = UnityEngine.Vector4;

namespace CarlFlow;

// (after 0.6.3) In an IL2CPP game nearly every member of Unity's vector types (even `new Vector3(...)`
// and `a + b`) is a call into the game's runtime, ~0.1 us each. Posing the wound hollows alone made
// thousands a frame (2-3 ms while bodies moved). These are the same vectors with the maths done here.
// The FlowCore files take them by alias (`using Vector3 = CarlFlow.V3;`); same memory layout, and they
// turn into Unity's and back by themselves. Harmony hooks and il2cpp arrays keep Unity's types.

internal static class FastVectorArrays
{
    // the same vectors as an array of Unity's (for a mesh's vertices and the like)
    internal static U2[] Il(this V2[] a) => MemoryMarshal.Cast<V2, U2>(a).ToArray();
    internal static U3[] Il(this V3[] a) => MemoryMarshal.Cast<V3, U3>(a).ToArray();
    internal static U4[] Il(this V4[] a) => MemoryMarshal.Cast<V4, U4>(a).ToArray();
}

[StructLayout(LayoutKind.Sequential)]
internal struct V2
{
    public float x, y;
    public V2(float x, float y) { this.x = x; this.y = y; }
    public static implicit operator U2(V2 v) => Unsafe.As<V2, U2>(ref v);
    public static implicit operator V2(U2 v) => Unsafe.As<U2, V2>(ref v);
    public static V2 operator +(V2 a, V2 b) => new(a.x + b.x, a.y + b.y);
    public static V2 operator -(V2 a, V2 b) => new(a.x - b.x, a.y - b.y);
    public static V2 operator *(V2 a, float k) => new(a.x * k, a.y * k);
    public static V2 operator *(float k, V2 a) => new(a.x * k, a.y * k);
    public float sqrMagnitude => x * x + y * y;
    public float magnitude => MathF.Sqrt(x * x + y * y);
}

[StructLayout(LayoutKind.Sequential)]
internal struct V3 : IEquatable<V3>
{
    public float x, y, z;
    public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

    public static implicit operator U3(V3 v) => Unsafe.As<V3, U3>(ref v);
    public static implicit operator V3(U3 v) => Unsafe.As<U3, V3>(ref v);

    public static V3 zero => default;
    public static V3 one => new(1f, 1f, 1f);
    public static V3 up => new(0f, 1f, 0f);
    public static V3 down => new(0f, -1f, 0f);
    public static V3 right => new(1f, 0f, 0f);
    public static V3 forward => new(0f, 0f, 1f);

    public static V3 operator +(V3 a, V3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static V3 operator -(V3 a, V3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    // (one side still Unity's: without these the compiler can't choose between the two types)
    public static V3 operator +(V3 a, U3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static V3 operator -(V3 a, U3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static V3 operator +(U3 a, V3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static V3 operator -(U3 a, V3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static V3 operator -(V3 a) => new(-a.x, -a.y, -a.z);
    public static V3 operator *(V3 a, float k) => new(a.x * k, a.y * k, a.z * k);
    public static V3 operator *(float k, V3 a) => new(a.x * k, a.y * k, a.z * k);
    public static V3 operator /(V3 a, float k) => new(a.x / k, a.y / k, a.z / k);
    // (Unity's own idea of equal: within 1e-5)
    public static bool operator ==(V3 a, V3 b) => (a - b).sqrMagnitude < 9.99999944e-11f;
    public static bool operator !=(V3 a, V3 b) => !(a == b);
    public bool Equals(V3 o) => x == o.x && y == o.y && z == o.z;
    public override bool Equals(object o) => o is V3 v && Equals(v);
    public override int GetHashCode() => HashCode.Combine(x, y, z);
    public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";

    public float sqrMagnitude => x * x + y * y + z * z;
    public float magnitude => MathF.Sqrt(x * x + y * y + z * z);
    public V3 normalized
    {
        get { float m = magnitude; return m > 1e-5f ? new V3(x / m, y / m, z / m) : default; }
    }

    public static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    public static float Distance(V3 a, V3 b) => (a - b).magnitude;
    public static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    public static V3 Lerp(V3 a, V3 b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct V4
{
    public float x, y, z, w;
    public V4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    public static implicit operator U4(V4 v) => Unsafe.As<V4, U4>(ref v);
    public static implicit operator V4(U4 v) => Unsafe.As<U4, V4>(ref v);
    public static V4 zero => default;
    public static V4 operator +(V4 a, V4 b) => new(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
    public static V4 operator *(V4 a, float k) => new(a.x * k, a.y * k, a.z * k, a.w * k);
}
