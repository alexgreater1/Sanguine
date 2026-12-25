using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (161, owner: "a trashcan clips into a desk") Things standing in one another: every solid of a map (a connected piece of any mesh, >= 12 cm thick, >= 30 cm
    /// long) against every other: do edges of the one go through faces of the other, >= 3 cm deep on both sides? Lists the pairs (materials, where, how deep), the deepest first.
    /// Things meant to stand in one another (a bracket in a wall) are among them: read the list. Bench: MapClip.Run, BENCH_MAPS = the maps.
    /// </summary>
    public static class MapClip
    {
        class Solid { public string Name; public Bounds B; public Vector3[] V; public int[] T; }
        public static void Run()
        {
            var o = Environment.GetEnvironmentVariable("BENCH_OUT"); var maps = Environment.GetEnvironmentVariable("BENCH_MAPS"); if (string.IsNullOrEmpty(maps)) maps = "GasStation,Slaughterhouse,Factory,Construction,Subway,Morgue,Snow"; var sb = new StringBuilder();
            foreach (var map in maps.Split(','))
            {
                try { One(map.Trim(), sb); } catch (Exception e) { sb.AppendLine($"{map}: BENCH FAILED {e}"); }
            }
            File.WriteAllText(Path.Combine(o, "clip.txt"), sb.ToString());
        }
        static void One(string map, StringBuilder sb)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/SanguineMaps/{map}/Built/{map}.prefab"); var all = new List<Solid>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mr = mf.GetComponent<MeshRenderer>(); if (mf.sharedMesh == null || mr == null || !mf.gameObject.activeSelf) continue; var me = mf.sharedMesh; var v = me.vertices; var mtx = mf.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = mtx.MultiplyPoint3x4(v[i]);
                // connected pieces: points at one place are one point
                var id = new Dictionary<Vector3Int, int>(); var of = new int[v.Length]; for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 5000f); if (!id.TryGetValue(k, out int q)) { q = id.Count; id[k] = q; } of[i] = q; }
                var up = Enumerable.Range(0, id.Count).ToArray(); int F(int a) { while (up[a] != a) { up[a] = up[up[a]]; a = up[a]; } return a; }
                var tris = new List<(int a, int b, int c, int s)>(); for (int s = 0; s < me.subMeshCount; s++) { var t = me.GetTriangles(s); for (int i = 0; i < t.Length; i += 3) { tris.Add((t[i], t[i + 1], t[i + 2], s)); up[F(of[t[i]])] = F(of[t[i + 1]]); up[F(of[t[i + 1]])] = F(of[t[i + 2]]); } }
                foreach (var gr in tris.GroupBy(t => F(of[t.a])))
                {
                    var l = gr.ToList(); var b = new Bounds(v[l[0].a], Vector3.zero); foreach (var t in l) { b.Encapsulate(v[t.a]); b.Encapsulate(v[t.b]); b.Encapsulate(v[t.c]); }
                    float mn = Mathf.Min(b.size.x, b.size.y, b.size.z), mx = Mathf.Max(b.size.x, b.size.y, b.size.z); if (mn < 0.12f || mx < 0.30f || l.Count > 20000 || l.Count < 8) continue;
                    var sub = l.GroupBy(t => t.s).OrderByDescending(x => x.Count()).First().Key; var mt = sub < mr.sharedMaterials.Length && mr.sharedMaterials[sub] != null ? mr.sharedMaterials[sub].name : "?"; if (mt.Contains("glass") && !mt.Contains("cab") || mt.Contains("bark") || mt.Contains("needles") || mt.Contains("covered_car") || mt.Contains("hedge")) continue;
                    all.Add(new Solid { Name = $"{mf.name}/{mt.Replace("_lit0", "").Replace("_lit1", "").Replace("_lit2", "")}", B = b, V = l.SelectMany(t => new[] { v[t.a], v[t.b], v[t.c] }).ToArray() });
                }
            }
            all.Sort((a, b) => a.B.min.x.CompareTo(b.B.min.x)); var found = new List<(float d, string s)>(); int pairs = 0;
            for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count && all[j].B.min.x < all[i].B.max.x - 0.03f; j++)
            {
                var a = all[i]; var b = all[j]; var lo = Vector3.Max(a.B.min, b.B.min); var hi = Vector3.Min(a.B.max, b.B.max); var s = hi - lo; if (s.x < 0.03f || s.y < 0.03f || s.z < 0.03f) continue; pairs++;
                Vector3 pa = default, pb = default; float d = Mathf.Max(Shell(a) ? 0f : Through(a, b, lo, hi, out pa), Shell(b) ? 0f : Through(b, a, lo, hi, out pb));      // (a room's own long edges run through whatever stands flush against its walls) if (d >= 0.03f) found.Add((d, $"{a.Name} ({Sz(a)}) in {b.Name} ({Sz(b)}) at {(pa != default ? pa : pb)}, {d * 100:0} cm"));
            }
            sb.AppendLine($"{map}: {all.Count} solids, {pairs} pairs near one another, {found.Count} go into one another ({sw.Elapsed.TotalSeconds:0} s)"); foreach (var gr in found.GroupBy(f => f.s.Split(" at ")[0]).OrderByDescending(x => x.Max(f => f.d)).Take(90)) sb.AppendLine($"   {gr.Count()}x {gr.OrderByDescending(f => f.d).First().s}");
        }
        static bool Shell(Solid s) => (s.B.size.x > 3f ? 1 : 0) + (s.B.size.y > 2.7f ? 1 : 0) + (s.B.size.z > 3f ? 1 : 0) >= 2;
        static string Sz(Solid s) => $"{s.B.size.x:0.00} x {s.B.size.y:0.00} x {s.B.size.z:0.00}";
        // the deepest an edge of a goes through a face of b (the shorter of its two ends past the face)
        static float Through(Solid a, Solid b, Vector3 lo, Vector3 hi, out Vector3 at)
        {
            at = default; float best = 0f; var near = new List<int>(); for (int i = 0; i < b.V.Length; i += 3) if (Hits(b.V[i], b.V[i + 1], b.V[i + 2], lo, hi)) near.Add(i); if (near.Count == 0) return 0f;
            for (int i = 0; i < a.V.Length; i += 3)
            {
                if (!Hits(a.V[i], a.V[i + 1], a.V[i + 2], lo, hi)) continue;
                for (int e = 0; e < 3; e++)
                {
                    Vector3 p = a.V[i + e], q = a.V[i + (e + 1) % 3], d = q - p; float len = d.magnitude; if (len < 0.06f) continue; d /= len;
                    foreach (var k in near)
                    {
                        Vector3 v0 = b.V[k], e1 = b.V[k + 1] - v0, e2 = b.V[k + 2] - v0, h = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, h); if (Mathf.Abs(det) < 1e-9f) continue; float f = 1f / det; var s = p - v0; float u = f * Vector3.Dot(s, h); if (u < 0.001f || u > 0.999f) continue; var c = Vector3.Cross(s, e1); float w = f * Vector3.Dot(d, c); if (w < 0.001f || u + w > 0.999f) continue; float t = f * Vector3.Dot(e2, c); if (t < 0f || t > len) continue;
                        var n = Vector3.Cross(e1, e2).normalized; float cs = Mathf.Abs(Vector3.Dot(n, d)), dep = Mathf.Min(t, len - t) * cs; if (dep > best) { best = dep; at = p + d * t; }
                    }
                }
            }
            return best;
        }
        static bool Hits(Vector3 a, Vector3 b, Vector3 c, Vector3 lo, Vector3 hi) { var mn = Vector3.Min(a, Vector3.Min(b, c)); var mx = Vector3.Max(a, Vector3.Max(b, c)); return mn.x <= hi.x && mx.x >= lo.x && mn.y <= hi.y && mx.y >= lo.y && mn.z <= hi.z && mx.z >= lo.z; }
    }
}