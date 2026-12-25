using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SanguineMaps
{
    /// <summary>
    /// Bakes a map's light with Unity's lightmapper, then makes it the game's to use: the game can't give a renderer a lightmap,
    /// so each baked mesh gets a copy whose uv2 points straight into the atlas, and its materials a copy with that atlas as
    /// _MapLight (converted to gamma, as the game renders, BC6H). Reflection probes are baked to cubemaps of their own.
    /// Then the map is saved as a prefab and packed into dist/maps/&lt;name&gt;.bundle.
    /// </summary>
    public static class MapBake
    {
        public static void Bake(MapKit kit, float texels, int maxSize = 2048, int indirect = 512, int bounces = 3)
        {
            var path = $"{kit.Built}/Lighting.lighting";
            AssetDatabase.DeleteAsset(path);
            var ls = new LightingSettings { name = "MapLighting" };
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
            ls.lightmapResolution = texels;
            ls.lightmapMaxSize = maxSize;
            ls.lightmapPadding = 4;
            ls.directSampleCount = 64;
            ls.indirectSampleCount = indirect;
            ls.environmentSampleCount = 256;
            ls.maxBounces = bounces;
            ls.ao = true;
            ls.aoMaxDistance = 1.0f;
            ls.aoExponentIndirect = 1.0f;
            ls.aoExponentDirect = 0.0f;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            ls.lightmapCompression = LightmapCompression.None;
            ls.autoGenerate = false;
            AssetDatabase.CreateAsset(ls, path);
            Lightmapping.lightingSettings = ls;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool ok = Lightmapping.Bake();
            Debug.Log($"MAP: bake {(ok ? "done" : "FAILED")} in {sw.Elapsed.TotalSeconds:F0} s: {LightmapSettings.lightmaps.Length} lightmaps");
            if (!ok) throw new Exception("lightmap bake failed");
        }

        /// <summary>
        /// Baked meshes and materials made the game's (see the class).
        /// (147) `curve` > 0: the light as it really was baked, g (gamma, 0..1) drawn as `scale` x g ^ curve; SaveLightProbes given the same two lights
        /// bodies the same way. 0 = as the night maps were made (131-146): Unity takes every .exr to gamma itself when it is imported into this
        /// gamma project (measured), when the baked one is read and again when ours is, on top of the pow here, so those maps' walls hold light ^ (1 / 10.6):
        /// far brighter and flatter than the light their probes give CARLs. Left so there: their looks were tuned (and liked) that way.
        /// </summary>
        public static void Convert(MapKit kit, float boost = 1f, float curve = 0f, float scale = 1f)
        {
            var lms = LightmapSettings.lightmaps;
            var tex = new Texture2D[lms.Length];
            for (int i = 0; i < lms.Length; i++) tex[i] = ConvertLightmap(kit, lms[i].lightmapColor, i, curve, scale);
            var variants = new Dictionary<(Material, int), Material>();
            int n = 0;
            foreach (var r in kit.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                int li = r.lightmapIndex;
                if (li < 0 || li >= lms.Length) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var src = mf.sharedMesh;
                var uv2 = new List<Vector2>();
                src.GetUVs(1, uv2);
                if (uv2.Count == 0) continue;
                var so = r.lightmapScaleOffset;
                var copy = UnityEngine.Object.Instantiate(src);
                copy.name = src.name + "_lit";
                for (int k = 0; k < uv2.Count; k++) uv2[k] = new Vector2(uv2[k].x * so.x + so.z, uv2[k].y * so.y + so.w);
                copy.SetUVs(1, uv2);
                kit.Save(copy);
                mf.sharedMesh = copy;
                foreach (var mc in r.GetComponents<MeshCollider>()) if (mc.sharedMesh == src) mc.sharedMesh = copy;
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++)
                {
                    if (ms[k] == null || (ms[k].shader != kit.Lit && ms[k].shader != kit.Ground && !ms[k].shader.name.EndsWith("/MapSnow"))) continue;
                    if (!variants.TryGetValue((ms[k], li), out var v))
                    {
                        v = new Material(ms[k]) { name = $"{ms[k].name}_L{li}" };
                        v.SetTexture("_MapLight", tex[li]);
                        v.SetFloat("_MapLightK", 1f);
                        v.SetFloat("_MapBoost", boost);
                        AssetDatabase.CreateAsset(v, $"{kit.Built}/Materials/{v.name}.mat");
                        variants[(ms[k], li)] = v;
                    }
                    ms[k] = v;
                }
                r.sharedMaterials = ms;
                r.lightmapIndex = 65535;
                n++;
            }
            Debug.Log($"MAP: {n} renderers given their baked light ({variants.Count} materials, {lms.Length} lightmaps)");
        }

        /// <summary>(179) The GPU lightmapper now and then leaves a whole face pure black (the stone foot behind the ski lodge's porch in one bake of two): faces with no light at all
        /// on them get the mean of what lies round them on the same thing and faces the same way.</summary>
        static void MendBlack(MapKit kit, Color[] px, int w, int h, int li)
        {
            Color At(Vector2 u) => px[Mathf.Clamp((int)(u.y * h), 0, h - 1) * w + Mathf.Clamp((int)(u.x * w), 0, w - 1)];
            // (nearly black counts too: a 30th of what the map's faces get on the whole, so that a dark map's dark places stay as they are)
            double mean0 = 0; int nz = 0; foreach (var q in px) { float g0 = q.maxColorComponent; if (g0 > 1e-4f) { mean0 += g0; nz++; } } float none = Mathf.Clamp((float)(mean0 / Math.Max(1, nz)) / 30f, 2e-5f, 0.02f); int tris = 0, left = 0; float area = 0f; var ar0 = new List<(Vector3 c, Vector3 n, Color l, float a)>(); var todo = new List<(string, int[], List<Vector2>, List<(int t, Vector3 c, Vector3 n, float a)>, List<(Vector3 c, Vector3 n, Color l, float a)>)>(); var said = new List<string>();
            foreach (var r in kit.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.lightmapIndex != li) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; var me = mf.sharedMesh; var uv = new List<Vector2>(); me.GetUVs(1, uv); if (uv.Count == 0) continue;
                var vs = me.vertices; var ts = me.triangles; var so = r.lightmapScaleOffset; var m = r.localToWorldMatrix; for (int k = 0; k < uv.Count; k++) uv[k] = new Vector2(uv[k].x * so.x + so.z, uv[k].y * so.y + so.w); for (int k = 0; k < vs.Length; k++) vs[k] = m.MultiplyPoint3x4(vs[k]);
                var dark = new List<(int t, Vector3 c, Vector3 n, float a)>(); var lit = new List<(Vector3 c, Vector3 n, Color l, float a)>();
                for (int t = 0; t < ts.Length; t += 3)
                {
                    Vector3 a = vs[ts[t]], b = vs[ts[t + 1]], c = vs[ts[t + 2]], n = Vector3.Cross(b - a, c - a); float ar = n.magnitude * 0.5f; if (ar < 0.004f) continue; n /= ar * 2f; Vector2 ua = uv[ts[t]], ub = uv[ts[t + 1]], uc = uv[ts[t + 2]], um = (ua + ub + uc) / 3f; var l = At(um); int some = (At(Vector2.Lerp(um, ua, 0.6f)).maxColorComponent >= none ? 1 : 0) + (At(Vector2.Lerp(um, ub, 0.6f)).maxColorComponent >= none ? 1 : 0) + (At(Vector2.Lerp(um, uc, 0.6f)).maxColorComponent >= none ? 1 : 0);
                    var mid = (a + b + c) / 3f; if (l.maxColorComponent < none && some < 2) dark.Add((t, mid, n, ar)); else if (l.maxColorComponent > none) lit.Add((mid, n, l, ar));
                }
                if (ar0.Count < 60000) for (int q = 0; q < lit.Count; q++) if (lit[q].a > 0.05f) ar0.Add(lit[q]);
                if (dark.Count > 0) todo.Add((r.name, ts, uv, dark, lit));
            }
            foreach (var (name, ts, uv, dark, lit) in todo)
            {
                float here = 0f;
                foreach (var d in dark)
                {
                    Color sum = Color.clear; float ws = 0f; foreach (var from in new[] { lit, ar0 }) if (ws <= 0f) foreach (var q in from) { float same = Vector3.Dot(q.n, d.n); if (same < 0.5f) continue; float e = (q.c - d.c).sqrMagnitude; if (e > 64f) continue; float wt = q.a * same / (0.3f + e); sum += q.l * wt; ws += wt; } if (ws <= 0f) { left++; continue; } sum /= ws;
                    Vector2 a = uv[ts[d.t]] * new Vector2(w, h), b = uv[ts[d.t + 1]] * new Vector2(w, h), c = uv[ts[d.t + 2]] * new Vector2(w, h); int x0 = Mathf.Max(0, (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 1), x1 = Mathf.Min(w - 1, (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 1), y0 = Mathf.Max(0, (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 1), y1 = Mathf.Min(h - 1, (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + 1); float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y); if (Mathf.Abs(den) < 1e-9f) continue;
                    float mar = 1.3f / Mathf.Max(1f, Mathf.Sqrt(Mathf.Abs(den))); for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { if (px[y * w + x].maxColorComponent >= none) continue; float fx = x + 0.5f, fy = y + 0.5f, u = ((b.y - c.y) * (fx - c.x) + (c.x - b.x) * (fy - c.y)) / den, v = ((c.y - a.y) * (fx - c.x) + (a.x - c.x) * (fy - c.y)) / den; if (u < -mar || v < -mar || u + v > 1f + mar) continue; px[y * w + x] = sum; }
                    tris++; here += d.a;
                }
                area += here; if (here > 0.3f) said.Add($"{name} {here:F1}");
            }
            Debug.Log($"MAP: lightmap {li}: faces the baker left black mended: {tris} ({area:F1} m2{(left > 0 ? $"; {left} with nothing beside them left" : "")}){(said.Count > 0 ? ": " + string.Join(", ", said.OrderByDescending(x => x.Length).Take(14)) : "")}");
        }

        /// <summary>(180) A light probe graded as the surfaces round it are: each colour by what kit.Grade makes of the probe's mean light.</summary>
        static SphericalHarmonicsL2 GradeProbe(MapKit kit, SphericalHarmonicsL2 sh)
        {
            var a = new Color(Mathf.Pow(Mathf.Max(sh[0, 0], 1e-5f), 1f / 2.2f), Mathf.Pow(Mathf.Max(sh[1, 0], 1e-5f), 1f / 2.2f), Mathf.Pow(Mathf.Max(sh[2, 0], 1e-5f), 1f / 2.2f)); var b = kit.Grade(a);
            for (int c = 0; c < 3; c++) { float k = Mathf.Pow(b[c] / a[c], 2.2f); for (int j = 0; j < 9; j++) sh[c, j] *= k; }
            return sh;
        }

        static Texture2D ConvertLightmap(MapKit kit, Texture2D lm, int i, float curve, float scale)
        {
            var path = AssetDatabase.GetAssetPath(lm);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.isReadable = true;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var px = src.GetPixels();
            float most = 0;
            if (curve > 0f) MendBlack(kit, px, src.width, src.height, i);
            for (int k = 0; k < px.Length; k++)
            {
                var c = px[k];
                if (curve > 0f)
                {
                    // (c is gamma already; what is written comes back in gamma: written linear)
                    float P(float g) => scale * Mathf.Pow(Mathf.Max(g, 0f), curve); if (kit.Grade != null) { var q = kit.Grade(new Color(P(c.r), P(c.g), P(c.b), 1f)); most = Mathf.Max(most, q.maxColorComponent); px[k] = new Color(Mathf.GammaToLinearSpace(q.r), Mathf.GammaToLinearSpace(q.g), Mathf.GammaToLinearSpace(q.b), 1f); continue; }
                    float L(float g) => Mathf.GammaToLinearSpace(P(g));
                    most = Mathf.Max(most, scale * Mathf.Pow(Mathf.Max(c.maxColorComponent, 0f), curve));
                    px[k] = new Color(L(c.r), L(c.g), L(c.b), 1f);
                    continue;
                }
                px[k] = new Color(Mathf.Pow(Mathf.Max(c.r, 0), 1 / 2.2f), Mathf.Pow(Mathf.Max(c.g, 0), 1 / 2.2f), Mathf.Pow(Mathf.Max(c.b, 0), 1 / 2.2f), 1f);
                most = Mathf.Max(most, px[k].r, px[k].g, px[k].b);
            }
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBAFloat, false, true);
            t.SetPixels(px);
            t.Apply();
            var outPath = $"{kit.Built}/Light/Light{i}.exr";
            File.WriteAllBytes(outPath, t.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(outPath);
            var oi = (TextureImporter)AssetImporter.GetAtPath(outPath);
            oi.textureType = TextureImporterType.Default;
            oi.sRGBTexture = false;
            oi.mipmapEnabled = false;
            oi.wrapMode = TextureWrapMode.Clamp;
            oi.filterMode = FilterMode.Bilinear;
            oi.maxTextureSize = 4096;
            var ps = oi.GetPlatformTextureSettings("Standalone");
            ps.overridden = true;
            ps.format = TextureImporterFormat.BC6H;
            ps.maxTextureSize = 4096;
            oi.SetPlatformTextureSettings(ps);
            oi.SaveAndReimport();
            Debug.Log($"MAP: lightmap {i} {src.width}x{src.height}, brightest {most:F2} (gamma)");
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        /// <summary>`dim` (155): how bright the reflection probes are for bodies (a CARL mirrored the store's ceiling lights whole: shiny); the map's own surfaces take it back.</summary>
        public static void Probes(MapKit kit, float dim = 1f)
        {
            foreach (var r in kit.Root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_ProbeGain")) { m.SetFloat("_ProbeGain", 1f / dim); EditorUtility.SetDirty(m); }
            foreach (var p in kit.Root.GetComponentsInChildren<ReflectionProbe>(true))
            {
                var path = $"{kit.Built}/Light/{p.name}.exr";
                p.mode = ReflectionProbeMode.Baked;
                bool ok = Lightmapping.BakeReflectionProbe(p, path);
                AssetDatabase.ImportAsset(path);
                var cube = AssetDatabase.LoadAssetAtPath<Texture>(path);
                p.mode = ReflectionProbeMode.Custom;
                p.customBakedTexture = cube;
                p.intensity = dim;
                Debug.Log($"MAP: reflection probe {p.name} {(ok && cube != null ? "baked" : "FAILED")}");
            }
        }

        // in something hollow (155: props have their exact shapes now, only their skin is met): going out from p, is the first surface seen from its back nearly all round?
        static bool Inside(Vector3 p)
        {
            const float far = 2.5f;
            int back = 0;
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                float face = Physics.Raycast(p, d, out var h, far) ? h.distance : far, nearest = far;
                foreach (var q in Physics.RaycastAll(p + d * far, -d, far)) nearest = Mathf.Min(nearest, far - q.distance);
                if (nearest < face - 0.001f && nearest > 0.001f) back++;
            }
            return back >= 5;
        }

        /// <summary>
        /// Light probes on a lattice in each box (min, max, step), but not inside `skip` (unless the box is in it) nor in anything solid:
        /// how bodies (CARLs) are lit where they stand. Baked with the lightmaps; the game is given them (GasStationMap: the engine's own setter).
        /// </summary>
        public static void LightProbeGrid(MapKit kit, (Vector3 min, Vector3 max, Vector3 step)[] boxes, Bounds skip)
        {
            Physics.SyncTransforms();
            var pts = new List<Vector3>();
            foreach (var (mn, mx, st0) in boxes)
            {
                var st = new Vector3(Mathf.Max(0.05f, st0.x), Mathf.Max(0.05f, st0.y), Mathf.Max(0.05f, st0.z));       // (161) a flat box's step came out below 0: it went round for ever
                bool inside = skip.Contains((mn + mx) * 0.5f);
                for (float x = mn.x; x <= mx.x + 1e-3f; x += st.x)
                    for (float y = mn.y; y <= mx.y + 1e-3f; y += st.y)
                        for (float z = mn.z; z <= mx.z + 1e-3f; z += st.z)
                        {
                            var p = new Vector3(x, y, z);
                            if (!inside && skip.Contains(p)) continue;
                            if (Physics.CheckSphere(p, 0.12f) || Inside(p)) continue;
                            pts.Add(p);
                        }
            }
            // (144) a layer under the floor, under the lowest probe of every column: below the probes' hull Unity doesn't use them at all
            // but the scene's ambient probe (checked in the editor), on our maps the night's flat 0.02, so a CARL lying down (his box's middle
            // at 0.08-0.17 m, under the 0.15 m layer) drew black, and lifted he was fine (owner: "any slight touch after that turns him black
            // again"). These lie in the ground; SaveLightProbes gives each the light of the probe above it.
            underProbes.Clear();
            var lowest = new Dictionary<(int, int), float>();
            foreach (var p in pts)
            {
                var key = (Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.z * 20f));
                if (!lowest.TryGetValue(key, out float y) || p.y < y) lowest[key] = p.y;
            }
            int under = 0;
            foreach (var kv in lowest)
            {
                var q = new Vector3(kv.Key.Item1 / 20f, kv.Value - UnderDepth, kv.Key.Item2 / 20f);
                pts.Add(q);
                underProbes.Add(Key(q));
                under++;
            }
            // (155) and over the top of every column, coarse, up to 13 m: above the lattice it was the same (a CARL standing on the propane cage, his middle
            // at 2.8 m over probes that ended at 2.6: black). SaveLightProbes keeps each at a share of the light under it.
            overProbes.Clear();
            int over = 0;
            {
                var own = pts.Where(p => !underProbes.Contains(Key(p))).ToArray();
                float x0 = own.Min(p => p.x), x1 = own.Max(p => p.x), z0 = own.Min(p => p.z), z1 = own.Max(p => p.z);
                int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 3f)), nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / 3f));
                for (int i = 0; i <= nx; i++)
                    for (int j = 0; j <= nz; j++)
                    {
                        float x = Mathf.Lerp(x0, x1, i / (float)nx), z = Mathf.Lerp(z0, z1, j / (float)nz);
                        Vector3 top = default; float best = float.MinValue;
                        foreach (var p in own)
                        {
                            float d2 = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                            if (d2 < 9f && p.y - d2 * 0.02f > best) { best = p.y - d2 * 0.02f; top = p; }
                        }
                        if (best == float.MinValue) continue;
                        foreach (float y in new[] { 3.7f, 5.3f, 7.2f, 9.8f, 13f })
                        {
                            var q = new Vector3(x, y, z);
                            if (y < top.y + 0.7f || (y < 13f && (Physics.CheckSphere(q, 0.12f) || Inside(q)))) continue;
                            pts.Add(q); overProbes[Key(q)] = Key(top); over++;
                        }
                    }
            }
            var go = new GameObject("Light probes");
            go.transform.SetParent(kit.Root, false);
            go.AddComponent<LightProbeGroup>().probePositions = pts.ToArray();
            kit.ProbeGroup = go;
            Debug.Log($"MAP: {pts.Count} light probes placed ({under} of them under the floor, {over} over the top)");
        }

        const float UnderDepth = 0.6f;
        static readonly HashSet<(int, int, int)> underProbes = new();
        static readonly Dictionary<(int, int, int), (int, int, int)> overProbes = new();
        static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.y * 20f), Mathf.RoundToInt(p.z * 20f));

        /// <summary>The baked light probes as an asset of their own (for the bundle), or null.</summary>
        // (owner: CARLs "a bit too dark in spots that would only be a little dark, like in the corners of the store", and dark as soon as
        // they lie on the floor) The baked probes are lifted before they are kept: each at least fromAbove of the one over it (the floor
        // layers lie in the shade of curbs, shelves and the body itself) and fromNear of the brightest within 2.2 m on its own side of
        // the room's walls (corners and spots between lamps), its whole light scaled (its direction kept, at most 3x); then a little flat light.
        public static string SaveLightProbes(MapKit kit, Bounds room = default, float fromAbove = 0.85f, float fromNear = 0.5f, Color lift = default, float curve = 0f, float scale = 1f, float roomCurve = 0f, float roomScale = 1f, float openLeast = 0f)
        {
            var lp = LightmapSettings.lightProbes;
            if (lp == null || lp.count == 0) { Debug.LogWarning("MAP: no light probes were baked"); return null; }
            var path = $"{kit.Built}/Light/Probes.asset";
            AssetDatabase.DeleteAsset(path);
            var copy = UnityEngine.Object.Instantiate(lp);
            copy.name = "Probes";
            {
                var pos = copy.positions;
                var sh = copy.bakedProbes;
                int n = sh.Length, lifted = 0;
                // (140) the probes stay LINEAR. 138 took them to gamma like the lightmaps, but every shader that reads them (the game's
                // skin, CarlGore/SkinDeform, and Unity's ShadeSH9 in ours) takes them to gamma itself in this gamma project: CARLs were
                // lit twice over (bright lying in the dark), and 139's ProbeFix then made our gore darker than his skin (black organs,
                // a dark line round wounds).
                float most = 1f, sumBefore = 0f, sumAfter = 0f;
                float L0(UnityEngine.Rendering.SphericalHarmonicsL2 s) => s[0, 0] * 0.3f + s[1, 0] * 0.59f + s[2, 0] * 0.11f;
                var l0 = new float[n];
                for (int i = 0; i < n; i++) { l0[i] = Mathf.Max(L0(sh[i]), 0f); sumBefore += l0[i]; }
                bool hasRoom = room.size.sqrMagnitude > 0f;
                // (180) out in the open the probes stand metres apart, and one that ended up in a bank, a rock or a tree is black: whoever slid past it flickered black (the sled run).
                // None there gets less than `openLeast` of what those round it have (their middle one).
                if (openLeast > 0f)
                {
                    var l1 = (float[])l0.Clone(); var sh1 = (UnityEngine.Rendering.SphericalHarmonicsL2[])sh.Clone(); int mended = 0; var near = new List<(float d, int j)>();
                    for (int i = 0; i < n; i++)
                    {
                        if (underProbes.Contains(Key(pos[i]))) continue; near.Clear();
                        for (int j = 0; j < n; j++) { if (j == i) continue; Vector3 d = pos[j] - pos[i]; if (Mathf.Abs(d.x) > 6.5f || Mathf.Abs(d.z) > 6.5f || Mathf.Abs(d.y) > 4.5f || underProbes.Contains(Key(pos[j]))) continue; near.Add((d.sqrMagnitude + 3f * d.y * d.y, j)); }
                        if (near.Count < 5) continue; near.Sort((a, b) => a.d.CompareTo(b.d)); int m = Mathf.Min(near.Count, 11); var mid = near.Take(m).OrderBy(q => l0[q.j]).ToList()[m / 2].j; float least = l0[mid] * openLeast; if (l0[i] >= least) continue;
                        // (what it is short of, it gets as the light there is there)
                        sh1[i] = sh[i] + sh[mid] * ((least - l0[i]) / Mathf.Max(l0[mid], 1e-4f)); l1[i] = least; mended++;
                    }
                    sh = sh1; l0 = l1; Debug.Log($"MAP: light probes darker than those round them mended: {mended} of {n}");
                }
                var outSh = (UnityEngine.Rendering.SphericalHarmonicsL2[])sh.Clone();
                for (int i = 0; i < n; i++)
                {
                    bool inRoom = hasRoom && room.Contains(pos[i]);
                    float want = l0[i];
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i || (hasRoom && room.Contains(pos[j]) != inRoom)) continue;
                        Vector3 d = pos[j] - pos[i];
                        float h = new Vector2(d.x, d.z).magnitude;
                        if (h < 0.3f && d.y > 0.05f && d.y < 1.3f) want = Mathf.Max(want, l0[j] * fromAbove);
                        else if (h < 2.2f && Mathf.Abs(d.y) < 0.6f) want = Mathf.Max(want, l0[j] * fromNear);
                    }
                    float k = l0[i] > 1e-4f ? Mathf.Min(want / l0[i], 3f) : 1f;
                    if (k > 1.02f) { outSh[i] = sh[i] * k; lifted++; most = Mathf.Max(most, k); }
                    if (lift.maxColorComponent > 0f) outSh[i].AddAmbientLight(lift);
                    // (147) as Convert draws the walls: gamma light g as scale x g ^ curve (these are linear)
                    // (157) the night maps' walls (Convert with no curve) hold light far flatter than this: in the store's corners he stood nearly black
                    // before a bright wall. roomCurve / roomScale: the same for the probes in the room, where the walls are seen close by.
                    float cv = inRoom && roomCurve > 0f ? roomCurve : curve, sc = inRoom && roomCurve > 0f ? roomScale : scale;
                    if (cv > 0f) { float l = Mathf.Max(L0(outSh[i]), 1e-4f); outSh[i] = outSh[i] * (Mathf.Pow(sc, 2.2f) * Mathf.Pow(l, cv - 1f)); if (kit.Grade != null) outSh[i] = GradeProbe(kit, outSh[i]); }
                    sumAfter += Mathf.Max(L0(outSh[i]), 0f);
                }
                // (144) the probes under the floor: each the light of the one it was put under (it lies in the ground: baked black)
                int copied = 0, alone = 0;
                var byKey = new Dictionary<(int, int, int), int>();
                for (int i = 0; i < n; i++) byKey[Key(pos[i])] = i;
                for (int i = 0; i < n; i++)
                {
                    if (!underProbes.Contains(Key(pos[i]))) continue;
                    if (byKey.TryGetValue(Key(pos[i] + new Vector3(0f, UnderDepth, 0f)), out int j) && !underProbes.Contains(Key(pos[j]))) { outSh[i] = outSh[j]; copied++; }
                    else alone++;
                }
                // (155) those over the top: at least a share of the light of the highest one under them, less the higher up
                int dimOver = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!overProbes.TryGetValue(Key(pos[i]), out var below) || !byKey.TryGetValue(below, out int j)) continue;
                    float dy = pos[i].y - pos[j].y, want = Mathf.Max(L0(outSh[j]), 0f) * (dy < 1.6f ? 0.75f : dy < 3.5f ? 0.45f : 0.25f);
                    if (L0(outSh[i]) < want) { outSh[i] = outSh[j] * (want / Mathf.Max(L0(outSh[j]), 1e-5f)); dimOver++; }
                }
                copy.bakedProbes = outSh;
                Debug.Log($"MAP: light probes lifted: {lifted} of {n} (at most {most:0.00}x), mean light {sumBefore / Mathf.Max(1, n):0.000} -> {sumAfter / Mathf.Max(1, n):0.000}; under the floor {copied} given the light above them, over the top {dimOver} of {overProbes.Count} given a share of the light under them{(alone > 0 ? $", {alone} with none found above" : "")}");
            }
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();
            var back = AssetDatabase.LoadAssetAtPath<LightProbes>(path);
            Debug.Log($"MAP: {lp.count} light probes baked, kept as {path} ({(back != null ? back.count : -1)} in it, {lp.cellCount} cells)");
            return path;
        }

        /// <summary>(173) The same probes with those of one room at a share of their light (its lamps off), as an asset of their own.</summary>
        public static string DarkProbes(MapKit kit, string probes, Bounds room, float k)
        {
            var copy = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<LightProbes>(probes)); copy.name = "ProbesDark";
            var pos = copy.positions; var sh = copy.bakedProbes; int n = 0;
            for (int i = 0; i < sh.Length; i++) if (room.Contains(pos[i])) { sh[i] = sh[i] * k; n++; }
            copy.bakedProbes = sh;
            var path = $"{kit.Built}/Light/ProbesDark.asset"; AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(copy, path); AssetDatabase.SaveAssets();
            Debug.Log($"MAP: light probes for the dark room: {n} of {sh.Length}");
            return path;
        }

        /// <summary>Stand-ins for bodies in the bench pictures (pale capsules lit by the probes, as a CARL's skin is).</summary>
        public static List<GameObject> Mannequins(IEnumerable<Vector3> at)
        {
            var mat = new Material(Shader.Find("Standard")) { color = new Color(0.78f, 0.7f, 0.64f) };
            mat.SetFloat("_Glossiness", 0.35f);
            var list = new List<GameObject>();
            foreach (var p in at)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                g.name = "Mannequin";
                UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.position = p + new Vector3(0, 0.9f, 0);
                g.transform.localScale = new Vector3(0.5f, 0.9f, 0.35f);
                var r = g.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                list.Add(g);
            }
            return list;
        }

        public static string SavePrefab(MapKit kit)
        {
            foreach (var l in kit.BakedOnly) if (l != null) UnityEngine.Object.DestroyImmediate(l.gameObject);
            kit.BakedOnly.Clear();
            if (kit.ProbeGroup != null) UnityEngine.Object.DestroyImmediate(kit.ProbeGroup);   // (the game gets the baked probes themselves)
            var dome = kit.Root.Find("Sky dome");
            if (dome != null) dome.GetComponent<MeshRenderer>().enabled = true;     // the game's sky
            kit.SaveMeshes();
            var path = $"{kit.Built}/{kit.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(kit.Root.gameObject, path);
            return path;
        }

        /// <summary>dist/maps/&lt;bundle&gt;: the prefab as "Map", the sky material as "Sky" (with the map's scene still open, so its fog's variants stay).</summary>
        public static void Bundle(MapKit kit, string bundle, string prefab, Material sky, string probes = null, string dark = null)
        {
            var temp = Path.Combine(Path.GetTempPath(), "SanguineMapBuild");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            var names = new List<string> { prefab, AssetDatabase.GetAssetPath(sky) };
            var addr = new List<string> { "Map", "Sky" };
            if (probes != null) { names.Add(probes); addr.Add("Probes"); }
            if (dark != null) { names.Add(dark); addr.Add("ProbesDark"); }
            var b = new AssetBundleBuild
            {
                assetBundleName = bundle,
                assetNames = names.ToArray(),
                addressableNames = addr.ToArray(),
            };
            var man = BuildPipeline.BuildAssetBundles(temp, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            if (man == null) throw new Exception("map bundle build failed");
            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "maps"));
            Directory.CreateDirectory(outDir);
            File.Copy(Path.Combine(temp, bundle), Path.Combine(outDir, bundle), true);
            Debug.Log($"MAP: bundle written to {Path.Combine(outDir, bundle)} ({new FileInfo(Path.Combine(outDir, bundle)).Length / 1048576.0:F1} MB)");
        }

        // ------------------------------------------------------------------ pictures for checking
        public static void Shot(string dir, string name, Vector3 pos, Vector3 at, float fov = 65f, int w = 1600, int h = 900)
        {
            var go = new GameObject("BenchCam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(at);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 800f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.renderingPath = RenderingPath.Forward;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), t.EncodeToPNG());
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(go);
        }

        /// <summary>The map list's picture: raw RGBA32 ("SGTH", width, height, rows bottom up) in dist/maps (the game has no PNG reading).</summary>
        public static void Thumb(string file, Vector3 pos, Vector3 at, int w = 512, int h = 288)
        {
            var go = new GameObject("ThumbCam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(at);
            cam.fieldOfView = 55f;
            cam.farClipPlane = 800f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            var px = t.GetRawTextureData();
            for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "maps"));
            Directory.CreateDirectory(outDir);
            using (var f = File.Create(Path.Combine(outDir, file)))
            {
                f.Write(new[] { (byte)'S', (byte)'G', (byte)'T', (byte)'H' }, 0, 4);
                f.Write(BitConverter.GetBytes(w), 0, 4);
                f.Write(BitConverter.GetBytes(h), 0, 4);
                f.Write(px, 0, px.Length);
            }
            File.WriteAllBytes(Path.Combine(outDir, Path.ChangeExtension(file, ".png")), t.EncodeToPNG());
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(go);
        }

        public static void BenchQuality()
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 70f;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.pixelLightCount = 16;
            QualitySettings.antiAliasing = 4;
        }
    }
}
