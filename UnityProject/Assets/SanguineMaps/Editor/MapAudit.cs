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
    /// (155) What a playtester ran into on every map: things that stop you where there is nothing to be seen (one box round a whole prop), things you walk
    /// through, and surfaces lying in one another (they flicker). Looks through the maps as they were laid out last (Built/*.unity):
    ///  A) box / sphere / capsule colliders: how deep under each face what is drawn begins; reported when much of it is empty air
    ///  B) what is drawn within reach (below 2.6 m) and has no collider at its surface
    ///  C) triangles of different things lying in one plane, facing the same way, less than 8 mm apart and overlapping
    /// bench: -executeMethod SanguineMaps.MapAudit.Run (BENCH_MAPS=GasStation,Factory,... ; writes audit_*.txt into BENCH_OUT)
    /// </summary>
    public static class MapAudit
    {
        const int Drawn = 30;

        /// <summary>The maps laid out anew without baking or pictures, then looked through: one start of Unity for all.</summary>
        public static void Layout()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            var maps = Environment.GetEnvironmentVariable("BENCH_MAPS");
            if (string.IsNullOrEmpty(maps)) maps = "GasStation,Slaughterhouse,Factory,Construction,Subway,Morgue,Snow";
            Environment.SetEnvironmentVariable("BENCH_NOBAKE", "1");
            Environment.SetEnvironmentVariable("BENCH_OUT", "");
            foreach (var m in maps.Split(','))
                typeof(MapAudit).Assembly.GetType("SanguineMaps." + m.Trim()).GetMethod("Run", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Invoke(null, null);
            Environment.SetEnvironmentVariable("BENCH_OUT", outDir);
            Run();
        }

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
                File.WriteAllText(Path.Combine(outDir, $"audit_{m.Trim()}.txt"), sb.ToString());
            }
        }

        static string PathOf(Transform t)
        {
            var p = t.name;
            for (var u = t.parent; u != null && u.parent != null; u = u.parent) p = u.name + "/" + p;
            return p;
        }
        static string F(Vector3 v) => $"({v.x:0.00} {v.y:0.00} {v.z:0.00})";

        struct Tri { public Vector3 A, B, C, N; public float D, Lo, Hi; public int R, M; }

        static void One(string map, StringBuilder sb)
        {
            EditorSceneManager.OpenScene($"Assets/SanguineMaps/{map}/Built/{map}.unity", OpenSceneMode.Single);
            var rends = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r.enabled && r.GetComponent<MeshFilter>() is { sharedMesh: not null } && r.bounds.size.magnitude < 500f && !r.name.Contains("Dome") && !r.name.Contains("Sky")).ToArray();
            var cols = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            sb.AppendLine($"=== {map}: {rends.Length} things drawn, {cols.Length} colliders");

            // everything drawn as a mesh collider of its own on a layer nothing else is on
            var seen = new GameObject("audit drawn");
            foreach (var r in rends)
            {
                var g = new GameObject(r.name) { layer = Drawn };
                g.transform.SetParent(seen.transform, false);
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                g.transform.localScale = r.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
            }
            Physics.SyncTransforms();
            int mDrawn = 1 << Drawn, mReal = ~mDrawn;

            // A
            var bad = new List<(float Score, string Say)>();
            foreach (var c in cols)
            {
                if (c.isTrigger || c is MeshCollider { convex: false } || c is TerrainCollider) continue;
                Bounds lb; Matrix4x4 m = c.transform.localToWorldMatrix;
                if (c is BoxCollider bc) lb = new Bounds(bc.center, bc.size);
                else if (c is SphereCollider sc) lb = new Bounds(sc.center, Vector3.one * (sc.radius * 2f));
                else if (c is CapsuleCollider cc) { var s = Vector3.one * (cc.radius * 2f); s[cc.direction] = cc.height; lb = new Bounds(cc.center, s); }
                else if (c is MeshCollider mc && mc.sharedMesh != null) lb = mc.sharedMesh.bounds;
                else continue;
                var size = Vector3.Scale(lb.size, c.transform.lossyScale);
                if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 30f || (Mathf.Abs(size.y) < 0.45f && Mathf.Min(size.x, size.z) > 1.8f)) continue;     // (floors)
                float area = 0, empty = 0, depths = 0; var faces = new StringBuilder();
                for (int ax = 0; ax < 3; ax++)
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        int u = (ax + 1) % 3, v = (ax + 2) % 3;
                        var ln = Vector3.zero; ln[ax] = sg;
                        var wn = m.MultiplyVector(ln).normalized;
                        if (wn.y < -0.7f) continue;                         // (what it stands on)
                        int nu = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(size[u]) / 0.06f), 3, 14), nv = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(size[v]) / 0.06f), 3, 14);
                        float thick = Mathf.Abs(size[ax]), fa = Mathf.Abs(size[u] * size[v]), fe = 0, dd = 0;
                        for (int i = 0; i < nu; i++)
                            for (int j = 0; j < nv; j++)
                            {
                                var p = lb.center; p[ax] += sg * lb.extents[ax];
                                p[u] += lb.extents[u] * (2f * (i + 0.5f) / nu - 1f); p[v] += lb.extents[v] * (2f * (j + 0.5f) / nv - 1f);
                                var w = m.MultiplyPoint3x4(p);
                                float d = Physics.Raycast(w + wn * 0.02f, -wn, out var h, thick + 0.02f, mDrawn) ? Mathf.Max(h.distance - 0.02f, 0f) : thick;
                                if (d > 0.05f) fe++;
                                dd += Mathf.Min(d, 1f);
                            }
                        fe /= nu * nv; dd /= nu * nv;
                        area += fa; empty += fa * fe; depths += fa * dd;
                        if (fe > 0.2f) faces.Append($" {(sg > 0 ? "+" : "-")}{"xyz"[ax]} {fe * 100f:0}% by {dd * 100f:0} cm;");
                    }
                if (area <= 0) continue;
                float share = empty / area;
                if (share > 0.12f) bad.Add((share * Mathf.Sqrt(area), $"  {share * 100f:0}% of it over 5 cm of air (mean {depths / area * 100f:0} cm): {c.GetType().Name} on '{PathOf(c.transform)}' layer {c.gameObject.layer}, {F(size)} at {F(m.MultiplyPoint3x4(lb.center))}:{faces}"));
            }
            sb.AppendLine($"--- A) colliders with air in them: {bad.Count}");
            foreach (var b in bad.OrderByDescending(b => b.Score)) sb.AppendLine(b.Say);

            // B
            var rnd = new System.Random(3);
            var none = new List<(float Score, string Say)>();
            foreach (var r in rends)
            {
                if (r.bounds.min.y > 2.6f + (map == "Subway" ? 4.5f : map is "Construction" ? 7f : map == "Factory" ? 4.6f : map == "Snow" ? 4.2f : 0f) || r.bounds.size.magnitude < 0.12f || PathOf(r.transform).Contains("Tree")) continue;
                var me = r.GetComponent<MeshFilter>().sharedMesh;
                var vs = me.vertices; var ts = me.triangles; var tm = r.transform.localToWorldMatrix;
                int nt = ts.Length / 3; if (nt == 0) continue;
                var cum = new float[nt]; float sum = 0;
                for (int k = 0; k < nt; k++) { sum += Vector3.Cross(tm.MultiplyVector(vs[ts[3 * k + 1]] - vs[ts[3 * k]]), tm.MultiplyVector(vs[ts[3 * k + 2]] - vs[ts[3 * k]])).magnitude * 0.5f; cum[k] = sum; }
                int many = Mathf.Clamp((int)(sum / 0.01f), 40, 300), off = 0; Vector3 at = default;
                for (int k = 0; k < many; k++)
                {
                    int q = Array.BinarySearch(cum, (float)rnd.NextDouble() * sum); if (q < 0) q = ~q; q = Mathf.Min(q, nt - 1);
                    float a = (float)rnd.NextDouble(), b = (float)rnd.NextDouble(); if (a + b > 1) { a = 1 - a; b = 1 - b; }
                    var p = tm.MultiplyPoint3x4(vs[ts[3 * q]] + (vs[ts[3 * q + 1]] - vs[ts[3 * q]]) * a + (vs[ts[3 * q + 2]] - vs[ts[3 * q]]) * b);
                    if (!Physics.CheckSphere(p, 0.03f, mReal)) { off++; at = p; }
                }
                float share = off / (float)many;
                if (share > 0.2f) none.Add((share * sum, $"  {share * 100f:0}% of {sum:0.00} m2 with no collider: '{PathOf(r.transform)}' {F(r.bounds.size)} at {F(r.bounds.center)}, e.g. {F(at)}{(r.GetComponent<Collider>() is { } cx ? " (has " + cx.GetType().Name + ")" : "")}"));
            }
            sb.AppendLine($"--- B) drawn without a collider there: {none.Count}");
            foreach (var b in none.OrderByDescending(b => b.Score)) sb.AppendLine(b.Say);

            // C
            var tris = new Dictionary<(int, int, int, int), List<Tri>>();
            var matName = new List<string>(); var matOff = new List<float>(); var matId = new Dictionary<Material, int>();
            for (int ri = 0; ri < rends.Length; ri++)
            {
                var r = rends[ri]; var me = r.GetComponent<MeshFilter>().sharedMesh; var tm = r.transform.localToWorldMatrix;
                var vs = me.vertices; var w = new Vector3[vs.Length]; for (int i = 0; i < vs.Length; i++) w[i] = tm.MultiplyPoint3x4(vs[i]);
                var ms = r.sharedMaterials;
                for (int s = 0; s < me.subMeshCount; s++)
                {
                    var mat = s < ms.Length ? ms[s] : null; if (mat == null) continue;
                    if (!matId.TryGetValue(mat, out int mi)) { matId[mat] = mi = matName.Count; matName.Add(mat.name); matOff.Add(mat.HasProperty("_OffF") ? mat.GetFloat("_OffF") : mat.shader.name.EndsWith("MapDecal") ? -2f : 0f); }
                    var ts = me.GetTriangles(s);
                    for (int k = 0; k < ts.Length; k += 3)
                    {
                        Vector3 a = w[ts[k]], b = w[ts[k + 1]], c = w[ts[k + 2]]; var n = Vector3.Cross(b - a, c - a); float ar = n.magnitude;
                        if (ar < 6e-4f) continue;
                        n /= ar; float d = Vector3.Dot(n, a);
                        int ax = Dominant(n), u = (ax + 1) % 3;
                        var t = new Tri { A = a, B = b, C = c, N = n, D = d, R = ri, M = mi, Lo = Mathf.Min(a[u], Mathf.Min(b[u], c[u])), Hi = Mathf.Max(a[u], Mathf.Max(b[u], c[u])) };
                        var key = (Mathf.RoundToInt(n.x * 40), Mathf.RoundToInt(n.y * 40), Mathf.RoundToInt(n.z * 40), Mathf.FloorToInt(d / 0.01f));
                        if (!tris.TryGetValue(key, out var l)) tris[key] = l = new List<Tri>(); l.Add(t);
                    }
                }
            }
            var pairs = new Dictionary<(int, int, int, int), (float Area, float Gap, float Most, Vector3 At, float Big)>();
            var clipA = new List<Vector2>(); var clipB = new List<Vector2>();
            foreach (var l in tris.Values) l.Sort((x, y) => x.Lo.CompareTo(y.Lo));
            foreach (var kv in tris)
                for (int up = 0; up <= 1; up++)
                {
                    var la = kv.Value; var k2 = kv.Key; k2.Item4 += up;
                    if (!tris.TryGetValue(k2, out var lb)) continue;
                    float wide = 0; foreach (var t in lb) wide = Mathf.Max(wide, t.Hi - t.Lo);
                    int start = 0;
                    for (int i = 0; i < la.Count; i++)
                    {
                        var a = la[i];
                        while (start < lb.Count && lb[start].Lo < a.Lo - wide) start++;
                        for (int j = up == 0 ? Mathf.Max(start, 0) : start; j < lb.Count && lb[j].Lo < a.Hi; j++)
                        {
                            if (up == 0 && j <= i) continue;
                            var b = lb[j];
                            if (b.Hi <= a.Lo || (a.R == b.R && a.M == b.M)) continue;
                            float gap = Mathf.Abs(a.D - b.D);
                            if (gap > 0.008f) continue;
                            float o = Overlap(a, b, clipA, clipB, out var mid);
                            if (o < 2e-4f) continue;
                            bool sw = a.R > b.R || (a.R == b.R && a.M > b.M);
                            var key = sw ? (b.R, b.M, a.R, a.M) : (a.R, a.M, b.R, b.M);
                            pairs.TryGetValue(key, out var was);
                            if (was.Area == 0) was.Gap = 9f;
                            pairs[key] = (was.Area + o, Mathf.Min(was.Gap, gap), Mathf.Max(was.Most, gap), o > was.Big ? mid : was.At, Mathf.Max(was.Big, o));
                        }
                    }
                }
            // (an overlap nobody can see: buried in something. Looked at from 25 cm off the surface: is there a way out?)
            var fights = new List<(float Score, string Say)>();
            int buried = 0;
            foreach (var kv in pairs)
            {
                var (ra, ma, rb, mb) = kv.Key; var v = kv.Value;
                if (v.Area < 0.0015f) continue;
                if (Mathf.Abs(matOff[ma] - matOff[mb]) > 0.05f) { buried++; continue; }        // (told apart by their depth offsets: MapKit.New)
                string tag = v.Gap < 0.0009f ? "IN ONE PLANE" : $"{v.Gap * 1000f:0.0} mm apart";
                fights.Add((v.Area / Mathf.Max(v.Gap, 0.0005f), $"  {tag}, {v.Area:0.000} m2: '{PathOf(rends[ra].transform)}' [{matName[ma]}] and '{PathOf(rends[rb].transform)}' [{matName[mb]}] at {F(v.At)}"));
            }
            sb.AppendLine($"--- C) surfaces in one another: {fights.Count}{(buried > 0 ? $" ({buried} more told apart by their materials' depth offsets)" : "")}");
            foreach (var b in fights.OrderByDescending(b => b.Score)) sb.AppendLine(b.Say);
            UnityEngine.Object.DestroyImmediate(seen);
        }

        static int Dominant(Vector3 n) { float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z); return x >= y && x >= z ? 0 : y >= z ? 1 : 2; }

        static float Overlap(in Tri a, in Tri b, List<Vector2> p, List<Vector2> q, out Vector3 mid)
        {
            int ax = Dominant(a.N), u = (ax + 1) % 3, v = (ax + 2) % 3;
            Vector2 P(Vector3 w) => new(w[u], w[v]);
            p.Clear(); p.Add(P(a.A)); p.Add(P(a.B)); p.Add(P(a.C));
            Vector2 b0 = P(b.A), b1 = P(b.B), b2 = P(b.C);
            if ((b1.x - b0.x) * (b2.y - b0.y) - (b1.y - b0.y) * (b2.x - b0.x) < 0) (b1, b2) = (b2, b1);
            for (int e = 0; e < 3 && p.Count > 0; e++)
            {
                Vector2 s = e == 0 ? b0 : e == 1 ? b1 : b2, t = e == 0 ? b1 : e == 1 ? b2 : b0, d = t - s;
                q.Clear();
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 c = p[i], n = p[(i + 1) % p.Count];
                    float sc = d.x * (c.y - s.y) - d.y * (c.x - s.x), sn = d.x * (n.y - s.y) - d.y * (n.x - s.x);
                    if (sc >= 0) q.Add(c);
                    if ((sc >= 0) != (sn >= 0)) q.Add(c + (n - c) * (sc / (sc - sn)));
                }
                (p, q) = (q, p);
            }
            mid = default;
            if (p.Count < 3) return 0;
            float area = 0; Vector2 m = default;
            for (int i = 0; i < p.Count; i++) { var c = p[i]; var n = p[(i + 1) % p.Count]; area += c.x * n.y - c.y * n.x; m += c; }
            m /= p.Count;
            mid[u] = m.x; mid[v] = m.y; mid[ax] = (a.D - a.N[u] * m.x - a.N[v] * m.y) / a.N[ax];
            return Mathf.Abs(area) * 0.5f / Mathf.Abs(a.N[ax]);
        }
    }
}
