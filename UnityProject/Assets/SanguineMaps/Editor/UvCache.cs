using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SanguineMaps
{
    /// <summary>(161) Meshes with their light map's uv laid out, kept in Library/SanguineUv by a hash of what went in (points, normals, uv, triangles, pivot).</summary>
    static class UvCache
    {
        static readonly string Dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "SanguineUv");
        const int Version = 2;
        static byte[] Bytes<T>(T[] a) where T : struct => MemoryMarshal.AsBytes(a.AsSpan()).ToArray();

        public static string Key(MB mb, Vector3 pivot)
        {
            using var h = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.MD5);
            h.AppendData(Bytes(new[] { Version, mb.V.Count, mb.Mats.Count })); h.AppendData(Bytes(new[] { pivot })); h.AppendData(Bytes(mb.V.ToArray())); h.AppendData(Bytes(mb.N.ToArray())); h.AppendData(Bytes(mb.U.ToArray()));
            for (int i = 0; i < mb.Mats.Count; i++) { var t = mb.TrisOf(i); h.AppendData(Bytes(new[] { t.Count })); h.AppendData(Bytes(t.ToArray())); }
            return BitConverter.ToString(h.GetHashAndReset()).Replace("-", "");
        }
        public static void Save(string key, Mesh m)
        {
            Directory.CreateDirectory(Dir); using var w = new BinaryWriter(File.Create(Path.Combine(Dir, key + ".bin")));
            void A<T>(T[] a) where T : struct { w.Write(a.Length); w.Write(Bytes(a)); }
            A(m.vertices); A(m.normals); A(m.tangents); A(m.uv); A(m.uv2); w.Write(m.subMeshCount); for (int i = 0; i < m.subMeshCount; i++) A(m.GetTriangles(i));
        }
        public static Mesh Load(string key, string name)
        {
            var path = Path.Combine(Dir, key + ".bin"); if (!File.Exists(path)) return null;
            try
            {
                using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(path)));
                T[] A<T>() where T : struct { int n = r.ReadInt32(); return MemoryMarshal.Cast<byte, T>(r.ReadBytes(n * Marshal.SizeOf<T>())).ToArray(); }
                var m = new Mesh { name = name }; var v = A<Vector3>(); if (v.Length > 65000) m.indexFormat = IndexFormat.UInt32;
                m.vertices = v; m.normals = A<Vector3>(); m.tangents = A<Vector4>(); m.uv = A<Vector2>(); m.uv2 = A<Vector2>(); int s = r.ReadInt32(); m.subMeshCount = s; for (int i = 0; i < s; i++) m.SetTriangles(A<int>(), i);
                m.RecalculateBounds(); File.SetLastWriteTimeUtc(path, DateTime.UtcNow); return m;
            }
            catch (Exception e) { Debug.LogWarning($"MAP: kept mesh {key} can't be read ({e.Message}): made again"); return null; }
        }
    }
}