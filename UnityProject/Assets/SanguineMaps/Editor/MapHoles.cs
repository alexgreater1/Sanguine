using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (177) Where one sees into or through things: a face left out (the gas station's coffee counter had no front, its ice cream chest a gap round the
    /// lid). From everywhere somebody can stand (and crouch), rays all round: the first thing a ray meets is seen from its back = a hole there.
    /// Also what mirrors the game's own sky: things outside every reflection probe's box (the white square past the gas station's lot).
    /// Looks at the maps as laid out last (Built/*.unity). bench: -executeMethod SanguineMaps.MapHoles.Run (BENCH_MAPS; writes holes_*.txt into BENCH_OUT)
    /// </summary>
    public static class MapHoles
    {
        const int Front = 30, Back = 31;

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT") ?? "Temp";
            var maps = Environment.GetEnvironmentVariable("BENCH_MAPS");
            if (string.IsNullOrEmpty(maps)) maps = "GasStation,Slaughterhouse,Factory,Construction,Subway,Morgue,Snow";
            foreach (var m in maps.Split(','))
            {
                var sb = new StringBuilder();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try { One(m.Trim(), sb); }
                catch (Exception e) { sb.AppendLine("BENCH FAILED: " + e); Debug.LogError("BENCH FAILED: " + e); }
                sb.AppendLine($"({sw.Elapsed.TotalSeconds:0} s)");
                File.WriteAllText(Path.Combine(outDir, $"holes_{m.Trim()}.txt"), sb.ToString());
            }
        }

        static string PathOf(Transform t)
        {
            var p = t.name;
            for (var u = t.parent; u != null && u.parent != null; u = u.parent) p = u.name + "/" + p;
            return p;
        }
        static string F(Vector3 v) => $"({v.x:0.00} {v.y:0.00} {v.z:0.00})";

        static void One(string map, StringBuilder sb)
        {
            EditorSceneManager.OpenScene($"Assets/SanguineMaps/{map}/Built/{map}.unity", OpenSceneMode.Single);
            var rends = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r.enabled && r.GetComponent<MeshFilter>() is { sharedMesh: not null } && !r.name.Contains("Dome") && !r.name.Contains("dome") && !r.name.Contains("Sky") && !r.name.StartsWith("Tree") && !r.name.StartsWith("Pine") && !r.name.StartsWith("Hedge")).ToArray();
            // ---- outside the probes
            var probes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int bare = 0;
            foreach (var r in rends)
            {
                if (probes.Any(p => p.bounds.Intersects(r.bounds))) continue;
                if (bare++ < 12) sb.AppendLine($"  no reflection probe reaches '{PathOf(r.transform)}' at {F(r.bounds.center)}");
            }
            sb.AppendLine($"=== {map}: {rends.Length} things drawn, {bare} outside every reflection probe");
            // ---- each one twice: as it is, and inside out
            var holder = new GameObject("holes"); var who = new Dictionary<Collider, MeshRenderer>(); var turned = new Dictionary<Mesh, (Mesh F, Mesh B)>();
            foreach (var r in rends)
            {
                var me = r.GetComponent<MeshFilter>().sharedMesh; var ms = r.sharedMaterials;
                // (only solid surfaces: no glass, glow, dirt or cut-out nets)
                var keep = new List<int>();
                for (int s = 0; s < me.subMeshCount && s < ms.Length; s++)
                {
                    var n = ms[s] != null ? ms[s].shader.name : "";
                    if (n.EndsWith("MapGlass") || n.EndsWith("MapAir") || n.EndsWith("MapDecal") || (ms[s] != null && ms[s].HasProperty("_Cutoff") && ms[s].GetFloat("_Cutoff") > 0f)) continue;
                    keep.AddRange(me.GetTriangles(s));
                }
                if (keep.Count < 3) continue;
                bool flip = r.transform.localToWorldMatrix.determinant < 0f;
                var vs = me.vertices;
                Mesh Of(bool back)
                {
                    var t = keep.ToArray();
                    if (back) for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                    var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.vertices = vs.Select(v => Vector3.Scale(v, r.transform.lossyScale)).ToArray(); m.triangles = t; m.RecalculateBounds(); return m;
                }
                for (int k = 0; k < 2; k++)
                {
                    var g = new GameObject(r.name) { layer = k == 0 ? Front : Back };
                    g.transform.SetParent(holder.transform, false); g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = Of((k == 1) != flip); who[mc] = r;
                }
            }
            Physics.queriesHitBackfaces = false;
            Physics.SyncTransforms();
            int mF = 1 << Front, mB = 1 << Back, real = ~(mF | mB);
            // ---- places to stand: down rays over the map, room for a head there
            var all = new Bounds(Vector3.zero, Vector3.one); bool any = false;
            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c.gameObject.layer < Front && c.bounds.size.magnitude < 90f) { if (!any) { all = c.bounds; any = true; } else all.Encapsulate(c.bounds); }
            var spots = new List<Vector3>(); const float step = 0.45f; var feet = new List<Vector3>(); var cells = new Dictionary<(int, int), List<int>>();
            for (float x = Mathf.Max(all.min.x, -34f); x < Mathf.Min(all.max.x, 34f); x += step)
                for (float z = Mathf.Max(all.min.z, -34f); z < Mathf.Min(all.max.z, 64f); z += step)
                {
                    float y = 12f;
                    for (int k = 0; k < 6; k++)
                    {
                        if (!Physics.Raycast(new Vector3(x, y, z), Vector3.down, out var h, y + 4f, real)) break;
                        if (h.normal.y > 0.7f && h.point.y < 9f && !Physics.CheckCapsule(h.point + Vector3.up * 0.45f, h.point + Vector3.up * 1.6f, 0.25f, real)) { var cell = (Mathf.RoundToInt(x / step), Mathf.RoundToInt(z / step)); if (!cells.TryGetValue(cell, out var l)) cells[cell] = l = new List<int>(); l.Add(feet.Count); feet.Add(h.point); }
                        y = h.point.y - 0.25f; if (y < -3.5f) break;
                    }
                }
            // (only where one can walk to from the start)
            var start = map switch { "Slaughterhouse" => new Vector3(-3f, 0, -7f), "Factory" => new Vector3(-9.5f, 0, -6f), "Construction" => new Vector3(0, 0, -9f), "Subway" => new Vector3(0, 0, -3.6f), "Morgue" => new Vector3(0, 0, -14f), "Snow" => new Vector3(0, 0, -13.4f), _ => new Vector3(0, 0, -4f) };
            var seen = new bool[feet.Count]; var todo = new Queue<int>(); if (feet.Count > 0) { int s0 = Enumerable.Range(0, feet.Count).OrderBy(i => (feet[i] - start).sqrMagnitude).First(); seen[s0] = true; todo.Enqueue(s0); }
            while (todo.Count > 0)
            {
                int i = todo.Dequeue(); var a = feet[i]; int cx = Mathf.RoundToInt(a.x / step), cz = Mathf.RoundToInt(a.z / step);
                if (((cx + cz) & 1) == 0) { spots.Add(a + Vector3.up * 1.62f); if ((cx & 1) == 0) spots.Add(a + Vector3.up * 0.75f); }
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                {
                    if ((dx == 0 && dz == 0) || !cells.TryGetValue((cx + dx, cz + dz), out var l)) continue;
                    foreach (var j in l) { if (seen[j] || feet[j].y - a.y > 0.42f || a.y - feet[j].y > 1.4f || Physics.Linecast(a + Vector3.up * 0.65f, feet[j] + Vector3.up * 0.65f, real) || Physics.Linecast(a + Vector3.up * 1.3f, feet[j] + Vector3.up * 1.3f, real)) continue; seen[j] = true; todo.Enqueue(j); }
                }
            }
            sb.AppendLine($"places one can stand {feet.Count}, reached from the start {seen.Count(s => s)}");
            var ways = new List<Vector3>(); const int N = 300;
            for (int i = 0; i < N; i++) { float t = (i + 0.5f) / N, yy = 1f - 2f * t, rr = Mathf.Sqrt(1f - yy * yy), a = i * 2.39996f; ways.Add(new Vector3(Mathf.Cos(a) * rr, yy, Mathf.Sin(a) * rr)); }
            var found = new Dictionary<(MeshRenderer, Vector3Int), (int N, Vector3 At, Vector3 Eye, float Near)>();
            long cast = 0; int spotNo = 0;
            foreach (var p in spots)
            {
                var turn = Quaternion.Euler(0f, spotNo++ * 37f, 0f);
                // (a place shut in by walls nobody gets into: something solid seen from its back nearly all round)
                foreach (var w0 in ways)
                {
                    var w = turn * w0; cast++;
                    if (!Physics.Raycast(p, w, out var b, 9f, mB)) continue;
                    if (Physics.Raycast(p, w, out _, b.distance + 0.004f, mF)) continue;
                    if (Vector3.Dot(b.normal, w) > -0.05f) continue;
                    var r = who[b.collider]; var key = (r, Vector3Int.RoundToInt(b.point / 0.7f));
                    found.TryGetValue(key, out var was);
                    if (was.N == 0) was = (0, b.point, p, b.distance);
                    if (b.distance < was.Near) { was.At = b.point; was.Eye = p; was.Near = b.distance; }
                    was.N++; found[key] = was;
                }
            }
            sb.AppendLine($"--- seen from the back: {found.Count} places ({spots.Count} eyes, {cast} rays)");
            foreach (var o in found.GroupBy(k => k.Key.Item1).OrderByDescending(g => g.Sum(k => k.Value.N)).Take(45))
                sb.AppendLine($"  {o.Sum(k => k.Value.N)}x in {o.Count()} places '{PathOf(o.Key.transform)}': " + string.Join("; ", o.OrderByDescending(k => k.Value.N).Take(4).Select(kv => $"{kv.Value.N}x at {F(kv.Value.At)} from {F(kv.Value.Eye)} {kv.Value.Near:0.0} m")));
            UnityEngine.Object.DestroyImmediate(holder);
        }
    }
}
