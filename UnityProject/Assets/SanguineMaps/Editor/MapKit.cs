using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SanguineMaps
{
    /// <summary>
    /// Builds a map's pieces in the editor: materials (Hidden/CarlFlow/MapLit) from the downloaded texture sets, meshes made in
    /// code, CC0 models placed and given our materials, lights. Everything made is saved under the map's Built folder
    /// (git-ignored); MapBake then bakes its light and packs it into a bundle.
    /// </summary>
    public class MapKit
    {
        public readonly string Name, Src, Built;
        public Transform Root;
        public GameObject ProbeGroup;                            // the light probes' group (removed before the prefab is saved)
        public readonly Shader Lit, Glass, Sky, Decal, SkyDay, Ground;
        public Func<Color, Color> Grade;                                // (180) what becomes of a colour of baked light (gamma) on surfaces and in the probes; null: as it is
        public readonly List<Light> BakedOnly = new();          // lights whose light is only baked (removed before the prefab is saved)
        public readonly List<Renderer> Moving = new();           // renderers left out of the bake (props that move, small clutter)
        readonly Dictionary<string, Material> mats = new();
        readonly Dictionary<Material, float> tileOf = new();
        readonly List<Mesh> meshes = new();
        int meshNo, made;
        readonly string[] alsoFrom;

        /// <summary>`alsoFrom`: other maps whose Source folders are searched for textures and models this map has no copy of (shared art isn't downloaded twice).</summary>
        public MapKit(string name, params string[] alsoFrom)
        {
            Name = name;
            Src = $"Assets/SanguineMaps/{name}/Source";
            this.alsoFrom = alsoFrom.Select(n => $"Assets/SanguineMaps/{n}/Source").ToArray();
            Built = $"Assets/SanguineMaps/{name}/Built";
            Lit = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/SanguineMaps/Shaders/{(name == "Morgue" ? "MapLitFog" : "MapLit")}.shader");      // (161) the hospital has a fog of its own
            Glass = AssetDatabase.LoadAssetAtPath<Shader>("Assets/SanguineMaps/Shaders/MapGlass.shader");
            Sky = AssetDatabase.LoadAssetAtPath<Shader>("Assets/SanguineMaps/Shaders/MapSky.shader");
            Decal = AssetDatabase.LoadAssetAtPath<Shader>("Assets/SanguineMaps/Shaders/MapDecal.shader");
            SkyDay = AssetDatabase.LoadAssetAtPath<Shader>("Assets/SanguineMaps/Shaders/MapSkyDay.shader");           // (147) a day sky, open ground
            Ground = AssetDatabase.LoadAssetAtPath<Shader>("Assets/SanguineMaps/Shaders/MapGround.shader");
            if (Lit == null || Glass == null || Sky == null || Decal == null || SkyDay == null || Ground == null) throw new Exception("map shaders not found (compile errors?)");
            Folder(Built); Folder(Built + "/Materials"); Folder(Built + "/Light");
        }

        /// <summary>Where a texture set or model folder (`sub`, e.g. Textures/Rust004) is: this map's Source, else the first other map's that has it.</summary>
        public string In(string sub)
        {
            var own = $"{Src}/{sub}";
            if (Directory.Exists(own) || File.Exists(own)) return own;
            foreach (var o in alsoFrom) { var p = $"{o}/{sub}"; if (Directory.Exists(p) || File.Exists(p)) return p; }
            return own;
        }

        public static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ textures
        public enum TexKind { Color, Normal, Linear }

        public Texture2D Tex(string path, TexKind kind, int max = 1024)
        {
            if (!File.Exists(path)) return null;
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) { AssetDatabase.ImportAsset(path); imp = (TextureImporter)AssetImporter.GetAtPath(path); }
            bool dirty = false;
            void Set<T>(T now, T want, Action<T> set) { if (!EqualityComparer<T>.Default.Equals(now, want)) { set(want); dirty = true; } }
            Set(imp.textureType, kind == TexKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default, v => imp.textureType = v);
            Set(imp.sRGBTexture, kind == TexKind.Color, v => imp.sRGBTexture = v);
            Set(imp.maxTextureSize, max, v => imp.maxTextureSize = v);
            Set(imp.mipmapEnabled, true, v => imp.mipmapEnabled = v);
            Set(imp.anisoLevel, 8, v => imp.anisoLevel = v);
            Set(imp.textureCompression, TextureImporterCompression.Compressed, v => imp.textureCompression = v);
            Set(imp.wrapMode, TextureWrapMode.Repeat, v => imp.wrapMode = v);
            // one channel (roughness, metal, occlusion, smudges: the shaders read .r): BC4, half of DXT5 and a quarter of the BC6H an .exr gets
            var ps = imp.GetPlatformTextureSettings("Standalone");
            bool one = kind == TexKind.Linear;
            if (ps.overridden != one || (one && (ps.format != TextureImporterFormat.BC4 || ps.maxTextureSize != max)))
            {
                ps.overridden = one;
                ps.format = one ? TextureImporterFormat.BC4 : TextureImporterFormat.Automatic;
                ps.maxTextureSize = max;
                imp.SetPlatformTextureSettings(ps);
                dirty = true;
            }
            if (dirty) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string Find(string folder, params string[] patterns)
        {
            if (!Directory.Exists(folder)) return null;
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToArray();
            foreach (var p in patterns)
            {
                var hit = files.FirstOrDefault(f => Path.GetFileName(f).IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0);
                if (hit != null) return hit;
            }
            return null;
        }

        // ------------------------------------------------------------------ materials
        /// <summary>(178) A set's picture into any texture of a material (`part` = "_Color", "_NormalGL", "_Roughness").</summary>
        public void SetTex(Material m, string prop, string set, string part) => m.SetTexture(prop, Tex(Find(In($"Textures/{set}"), part), part == "_NormalGL" ? TexKind.Normal : part == "_Color" ? TexKind.Color : TexKind.Linear, 2048));
        public Material New(string key, Shader sh)
        {
            var path = $"{Built}/Materials/{key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else { m.shader = sh; var clean = new Material(sh); m.CopyPropertiesFromMaterial(clean); UnityEngine.Object.DestroyImmediate(clean); }       // (161) nothing left of what it was in an earlier build of the map (rust on the new hospital's steel)
            m.name = key;
            // (155) every material a hair nearer or farther than the next: where two lie in one plane one of them always wins (they flickered)
            if (sh == Lit) { int k = made++ % 11; m.SetFloat("_OffF", -0.1f * k); m.SetFloat("_OffU", -2f * k); }
            return m;
        }

        public float TileOf(Material m) => m != null && tileOf.TryGetValue(m, out var t) ? t : 1f;

        /// <summary>An ambientCG set (Source/Textures/id): `tile` metres a repeat, roughness lerp(r0, r1, map).</summary>
        public Material Surface(string id, float tile, Color? tint = null, float r0 = 0f, float r1 = 1f, float metal = -1f, float bump = 1f, string key = null, float occ = 1f, bool big = false, float cutout = 0f)
        {
            key ??= id;
            if (mats.TryGetValue(key, out var have)) return have;
            var dir = In($"Textures/{id}");
            var m = New(key, Lit);
            m.SetTexture("_MainTex", Tex(Find(dir, "_Color"), TexKind.Color, big ? 2048 : 1024));
            m.SetTexture("_BumpMap", Tex(Find(dir, "_NormalGL"), TexKind.Normal, big ? 2048 : 1024));
            m.SetTexture("_RoughMap", Tex(Find(dir, "_Roughness"), TexKind.Linear, 1024));
            var ao = Tex(Find(dir, "_AmbientOcclusion"), TexKind.Linear, 512);
            m.SetTexture("_OccMap", ao);
            m.SetFloat("_OccStrength", ao != null ? occ : 0f);
            var mt = Tex(Find(dir, "_Metalness"), TexKind.Linear);
            if (metal >= 0f) { m.SetFloat("_Metallic", metal); m.SetTexture("_MetalMap", null); }
            else { m.SetFloat("_Metallic", mt != null ? 1f : 0f); m.SetTexture("_MetalMap", mt); }
            m.SetColor("_Color", tint ?? Color.white);
            m.SetVector("_Rough", new Vector4(r0, r1, 0, 0));
            m.SetFloat("_BumpScale", bump);
            if (cutout > 0f) { var op = Tex(Find(dir, "_Opacity"), TexKind.Linear, 1024); if (op != null) { m.SetTexture("_OpacityMap", op); m.SetFloat("_Cutoff", cutout); } }
            mats[key] = m; tileOf[m] = tile;
            return m;
        }

        /// <summary>A plain colour, no textures.</summary>
        public Material Plain(string key, Color albedo, float smooth = 0.3f, float metal = 0f)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Lit);
            m.SetColor("_Color", albedo);
            m.SetVector("_Rough", new Vector4(1f - smooth, 1f - smooth, 0, 0));
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_OccStrength", 0f);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        /// <summary>A plain colour that glows (counts as light in the bake when `bakes`).</summary>
        public Material Glow(string key, Color albedo, Color emission, bool bakes = true, string emissionTex = null, string albedoTex = null, float cutout = 0f, float smooth = 0.5f)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Lit);
            m.SetColor("_Color", albedo);
            if (albedoTex != null) m.SetTexture("_MainTex", Tex(albedoTex, TexKind.Color));
            if (emissionTex != null) m.SetTexture("_EmissionMap", Tex(emissionTex, TexKind.Color));
            if (cutout > 0f) { m.SetTexture("_OpacityMap", Tex(albedoTex, TexKind.Color)); m.SetFloat("_Cutoff", cutout); }
            m.SetColor("_EmissionColor", emission);
            m.SetVector("_Rough", new Vector4(1f - smooth, 1f - smooth, 0, 0));
            m.SetFloat("_OccStrength", 0f);
            m.globalIlluminationFlags = bakes ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        /// <summary>A sign from Source/Signs: albedo, optional glow (its own picture or the same), cut out by alpha if `cutout`.</summary>
        public Material Sign(string key, string png, float glow, string glowPng = null, float cutout = 0f, float smooth = 0.55f, bool bakes = true, int size = 1024)
        {
            var path = In($"Signs/{png}");
            var m = Glow(key, Color.white, new Color(glow, glow, glow, 1f), bakes, glowPng != null ? $"{Src}/Signs/{glowPng}" : path, path, cutout, smooth);
            if (size > 1024) Tex(path, TexKind.Color, size);
            m.SetFloat("_OffF", -1.2f); m.SetFloat("_OffU", -24f);
            return m;
        }

        /// <summary>Paint on a floor (lines, stencils): lies ~1.5 mm over it whatever gap it was built with, and nearer than anything there.</summary>
        public Material Painted(Material m) { m.SetFloat("_OffF", -1.4f); m.SetFloat("_OffU", -28f); m.SetFloat("_Sink", 0.0025f); return m; }

        public Material GlassMat(string key, Color tint, float smudge = 0.25f)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Glass);
            m.SetColor("_Color", tint);
            m.SetTexture("_Smudge", Tex($"{Src}/Signs/smudge.png", TexKind.Linear, 512));
            m.SetFloat("_SmudgeK", smudge);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        /// <summary>(173) Light in the air round a lamp, or (cone) the shaft under one: MB.Halo, MB.Shaft.</summary>
        public Material Air(string key, Color c, bool cone = false)
        {
            key = (cone ? "shaft_" : "air_") + key;
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Shader.Find("Hidden/CarlFlow/MapAir"));
            m.SetColor("_Color", c * 1.7f); m.SetFloat("_Cone", cone ? 1f : 0f);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        /// <summary>Soot / scorch laid over a surface (Hidden/CarlFlow/MapDecal: its shape made in the shader).</summary>
        public Material DecalMat(string key, Color soot, float strength, float streaks = 0.6f)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Decal);
            m.SetColor("_Color", soot);
            m.SetFloat("_Strength", strength);
            m.SetFloat("_Streaks", streaks);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        /// <summary>(147) A daytime sky: the picture painted by MapTex, the sun drawn over it.</summary>
        public Material SkyDayMat(Texture2D painted, Vector3 toSun)
        {
            var m = New("Sky", SkyDay);
            m.SetTexture("_SkyTex", painted);
            m.SetVector("_ToSun", toSun.normalized);
            return m;
        }

        /// <summary>(147) Open ground (Hidden/CarlFlow/MapGround): dirt, gravel and grass blended by vertex colour.</summary>
        public Material GroundMat(string key, string dirt, Color cDirt, string gravel, Color cGravel, string grass, Color cGrass, Vector4 scales)
        {
            var m = New(key, Ground);
            string D(string id) => In($"Textures/{id}");
            m.SetTexture("_MainTex", Tex(Find(D(dirt), "_Color"), TexKind.Color)); m.SetTexture("_BumpMap", Tex(Find(D(dirt), "_NormalGL"), TexKind.Normal)); m.SetTexture("_RoughMap", Tex(Find(D(dirt), "_Roughness"), TexKind.Linear));
            m.SetTexture("_Main2", Tex(Find(D(gravel), "_Color"), TexKind.Color)); m.SetTexture("_Bump2", Tex(Find(D(gravel), "_NormalGL"), TexKind.Normal)); m.SetTexture("_Main3", Tex(Find(D(grass), "_Color"), TexKind.Color));
            m.SetColor("_Color", cDirt); m.SetColor("_Color2", cGravel); m.SetColor("_Color3", cGrass); m.SetVector("_Scales", scales);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        public Material SkyMat()
        {
            var m = New("Sky", Sky);
            return m;
        }

        // ------------------------------------------------------------------ meshes
        public Mesh Save(Mesh m)
        {
            m.name = $"{Name}_{meshNo++}_{m.name}";
            meshes.Add(m);
            return m;
        }

        /// <summary>Every mesh made, into one asset (before the prefab is saved).</summary>
        public void SaveMeshes(string file = "Meshes.asset")
        {
            var path = $"{Built}/{file}";
            AssetDatabase.DeleteAsset(path);
            var holder = new Mesh { name = "holder" };
            AssetDatabase.CreateAsset(holder, path);
            var used = new HashSet<Mesh>();
            if (Root != null)
            {
                foreach (var mf in Root.GetComponentsInChildren<MeshFilter>(true)) used.Add(mf.sharedMesh);
                foreach (var mc in Root.GetComponentsInChildren<MeshCollider>(true)) used.Add(mc.sharedMesh);
            }
            foreach (var m in meshes) if (used.Contains(m) && !AssetDatabase.Contains(m)) AssetDatabase.AddObjectToAsset(m, path);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Box = a box where a box is what it looks like; where it holds air (155: a playtester, "the vast majority of custom models in the maps have
        /// incorrect collision") a hull if that lies on it, else the exact shape (Fit). Solid = the box, whatever is in it. Hull = for what gets a Rigidbody
        /// in the game (an exact shape can't have one). Soft = the exact shape on layer 2: stops bodies and the player, not rounds and not blood (fences of mesh).
        /// </summary>
        public enum Col { None, Box, Mesh, Solid, Hull, Soft }
        public readonly List<string> Fitted = new();

        /// <summary>How much of `outer` (null = the box lb itself) stands more than `tol` off what is really there: share of its area seen from outside.</summary>
        static float Air(Bounds lb, Matrix4x4 m, Collider outer, MeshCollider exact, float tol)
        {
            float area = 0, empty = 0;
            for (int ax = 0; ax < 3; ax++)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    int u = (ax + 1) % 3, v = (ax + 2) % 3;
                    var ln = Vector3.zero; ln[ax] = sg;
                    var wn = m.MultiplyVector(ln).normalized;
                    if (wn.y < -0.7f) continue;                                 // (what it stands on)
                    float su = m.MultiplyVector(Axis(u) * lb.size[u]).magnitude, sv = m.MultiplyVector(Axis(v) * lb.size[v]).magnitude, thick = m.MultiplyVector(Axis(ax) * lb.size[ax]).magnitude;
                    int nu = Mathf.Clamp(Mathf.RoundToInt(su / 0.05f), 4, 16), nv = Mathf.Clamp(Mathf.RoundToInt(sv / 0.05f), 4, 16);
                    float cell = su * sv / (nu * nv);
                    for (int i = 0; i < nu; i++)
                        for (int j = 0; j < nv; j++)
                        {
                            var p = lb.center; p[ax] += sg * lb.extents[ax];
                            p[u] += lb.extents[u] * (2f * (i + 0.5f) / nu - 1f); p[v] += lb.extents[v] * (2f * (j + 0.5f) / nv - 1f);
                            Vector3 w = m.MultiplyPoint3x4(p), n = wn;
                            if (outer != null)
                            {
                                if (!outer.Raycast(new Ray(w + wn * 0.02f, -wn), out var o, thick + 0.04f)) continue;
                                w = o.point; n = o.normal;
                            }
                            area += cell;
                            if (!exact.Raycast(new Ray(w + n * 0.01f, -n), out var h, thick + 0.5f) || h.distance - 0.01f > tol) empty += cell;
                        }
                }
            return area > 0 ? empty / area : 0f;
        }
        static Vector3 Axis(int a) => a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward;

        /// <summary>`go` a collider that fits `shape` (in its own space): see Col.</summary>
        void Fit(GameObject go, Mesh shape, Col col)
        {
            if (col == Col.None) return;
            var lb = shape.bounds;
            void AsBox() { var bc = go.AddComponent<BoxCollider>(); bc.center = lb.center; bc.size = lb.size; }
            void AsMesh(bool convex) { var mc = go.AddComponent<MeshCollider>(); mc.convex = convex; mc.sharedMesh = shape; }
            if (col == Col.Solid) { AsBox(); return; }
            if (col == Col.Mesh) { AsMesh(false); return; }
            if (col == Col.Hull) { AsMesh(true); return; }
            if (col == Col.Soft) { AsMesh(false); go.layer = 2; return; }
            // things thrown about in the game (parts of what blows up): a Rigidbody is put on them
            bool moves = false;
            for (var t = go.transform.parent; t != null; t = t.parent) if (t.name.IndexOf("parts", StringComparison.OrdinalIgnoreCase) >= 0) moves = true;
            var probe = new GameObject("fit");
            probe.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
            probe.transform.localScale = go.transform.lossyScale;
            try
            {
                var m = probe.transform.localToWorldMatrix;
                var sz = m.MultiplyVector(lb.size);
                float tol = Mathf.Clamp(0.05f * Mathf.Max(Mathf.Abs(sz.x), Mathf.Max(Mathf.Abs(sz.y), Mathf.Abs(sz.z))), 0.015f, 0.04f);
                var exact = probe.AddComponent<MeshCollider>(); exact.sharedMesh = shape;
                Physics.SyncTransforms();
                float box = Air(lb, m, null, exact, tol);
                if (box < 0.08f) { AsBox(); return; }
                var hull = probe.AddComponent<MeshCollider>(); hull.convex = true; hull.sharedMesh = shape;
                Physics.SyncTransforms();
                float hl = Air(lb, m, hull, exact, tol);
                bool useHull = moves || hl < 0.15f;
                AsMesh(useHull);
                Fitted.Add($"{(go.name == "Shape" ? go.transform.parent.name : go.name)}: box {box * 100f:0}% air, hull {hl * 100f:0}% -> {(useHull ? "hull" : "exact")} ({shape.triangles.Length / 3} triangles)");
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        readonly Dictionary<string, Mesh> shapes = new();
        /// <summary>A model's renderers as one plain mesh in `go`'s space for its collider (points only, welded; a dense one thinned), one for all copies of the model.</summary>
        Mesh Shape(string key, Transform go, Renderer[] rs)
        {
            if (shapes.TryGetValue(key, out var have)) return have;
            var src = new List<(Vector3 A, Vector3 B, Vector3 C)>();
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            foreach (var r in rs)
            {
                if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                var m = go.worldToLocalMatrix * r.transform.localToWorldMatrix;
                bool flip = m.determinant < 0f;
                var vs = mf.sharedMesh.vertices; for (int i = 0; i < vs.Length; i++) { vs[i] = m.MultiplyPoint3x4(vs[i]); lo = Vector3.Min(lo, vs[i]); hi = Vector3.Max(hi, vs[i]); }
                var ts = mf.sharedMesh.triangles;
                for (int i = 0; i + 2 < ts.Length; i += 3) src.Add(flip ? (vs[ts[i]], vs[ts[i + 2]], vs[ts[i + 1]]) : (vs[ts[i]], vs[ts[i + 1]], vs[ts[i + 2]]));
            }
            float most = Mathf.Max(hi.x - lo.x, Mathf.Max(hi.y - lo.y, hi.z - lo.z));
            float cell = most * (src.Count > 20000 ? 0.012f : src.Count > 6000 ? 0.006f : 0.0004f);
            var at = new Dictionary<(int, int, int), int>(); var pts = new List<Vector3>(); var idx = new List<int>(); var done = new HashSet<(int, int, int)>();
            int P(Vector3 p)
            {
                var k = (Mathf.RoundToInt((p.x - lo.x) / cell), Mathf.RoundToInt((p.y - lo.y) / cell), Mathf.RoundToInt((p.z - lo.z) / cell));
                if (!at.TryGetValue(k, out int i)) { at[k] = i = pts.Count; pts.Add(p); }
                return i;
            }
            foreach (var (a, b, c) in src)
            {
                int i = P(a), j = P(b), k = P(c);
                if (i == j || j == k || i == k) continue;
                var first = i < j && i < k ? (i, j, k) : j < k ? (j, k, i) : (k, i, j);
                if (!done.Add(first)) continue;
                idx.Add(i); idx.Add(j); idx.Add(k);
            }
            var o = new Mesh { name = key + "_shape" };
            if (pts.Count > 65000) o.indexFormat = IndexFormat.UInt32;
            o.SetVertices(pts); o.SetTriangles(idx, 0); o.RecalculateBounds();
            Save(o);
            shapes[key] = o;
            return o;
        }

        /// <summary>A GameObject for what `mb` holds, its pivot at `pivot` (mb in world space).</summary>
        public GameObject Put(string name, MB mb, Vector3 pivot, Transform parent = null, Col col = Col.Mesh, float lm = 1f, bool shadows = true, bool baked = true, Color? ambient = null)
        {
            if (mb.Empty) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : Root, false);
            go.transform.position = pivot;
            var mesh = Save(mb.Make(name, pivot, baked));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            bool tinted = !baked && mb.C.Count > 0 && mb.C.Count == mb.V.Count;
            mr.sharedMaterials = mb.Mats.Select(m => { var a = ambient.HasValue ? Ambient(m, ambient.Value) : m; return tinted ? Tinted(a) : a; }).ToArray();
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            if (baked)
            {
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
                mr.receiveGI = ReceiveGI.Lightmaps;
                mr.scaleInLightmap = lm;
            }
            else Moving.Add(mr);
            Fit(go, mesh, col);
            return go;
        }

        /// <summary>(177) A copy of `m` that takes its points' colours (MB.C) as shade and tint.</summary>
        public Material Tinted(Material m)
        {
            var key = m.name + "_vc"; if (mats.TryGetValue(key, out var have)) return have;
            var c = New(key, m.shader); c.CopyPropertiesFromMaterial(m); c.SetFloat("_VCol", 1f); c.globalIlluminationFlags = m.globalIlluminationFlags; mats[key] = c; tileOf[c] = TileOf(m); return c;
        }

        /// <summary>A copy of `m` for things that aren't baked: lit by a set ambient instead.</summary>
        public Material Ambient(Material m, Color amb)
        {
            var key = $"{m.name}_amb{(int)(amb.r * 100)}_{(int)(amb.g * 100)}_{(int)(amb.b * 100)}";
            if (mats.TryGetValue(key, out var have)) return have;
            var c = New(key, m.shader);
            c.CopyPropertiesFromMaterial(m);
            c.SetColor("_Ambient", new Color(amb.r, amb.g, amb.b, 1f));
            c.globalIlluminationFlags = m.globalIlluminationFlags;
            mats[key] = c; tileOf[c] = TileOf(m);
            return c;
        }

        /// <summary>A box, world-mapped uv (continues across neighbours); `faces` order +x -x +y -y +z -z (null = not made).</summary>
        public GameObject Box(string name, Vector3 mn, Vector3 mx, Material m, Transform parent = null, Col col = Col.Box, float lm = 1f, bool shadows = true, bool baked = true)
        {
            var mb = new MB(this);
            mb.Box(mn, mx, m);
            return Put(name, mb, (mn + mx) * 0.5f, parent, col, lm, shadows, baked);
        }

        // ------------------------------------------------------------------ models (Poly Haven, Source/Models/id)
        /// <summary>A model standing on `at` (its bottom there, centred on it), turned `yaw` degrees, scaled to `height` metres high.</summary>
        public GameObject Model(string id, Vector3 at, float yaw, float height, Transform parent = null, Col col = Col.Mesh, float lm = 1f, bool baked = true, Color? ambient = null, bool shadows = true, string keep = null)
        {
            var dir = In($"Models/{id}");
            var path = $"{dir}/{id}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) { Debug.LogWarning($"MAP: no model {path}"); return null; }
            bool dirty = false;
            if (!imp.generateSecondaryUV) { imp.generateSecondaryUV = true; dirty = true; }
            if (!imp.isReadable) { imp.isReadable = true; dirty = true; }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportStandard) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; dirty = true; }
            if (imp.importAnimation) { imp.importAnimation = false; dirty = true; }
            if (imp.importCameras || imp.importLights) { imp.importCameras = false; imp.importLights = false; dirty = true; }
            if (dirty) imp.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = UnityEngine.Object.Instantiate(src);
            go.name = id;
            go.transform.SetParent(parent != null ? parent : Root, false);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
            // only the finest level of detail (each piece is baked with a mesh of its own: the coarser ones only add to the bundle)
            foreach (var lg in go.GetComponentsInChildren<LODGroup>())
            {
                var lods = lg.GetLODs();
                for (int i = 1; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null) UnityEngine.Object.DestroyImmediate(r.gameObject);
                UnityEngine.Object.DestroyImmediate(lg);
            }
            var rs = go.GetComponentsInChildren<Renderer>();
            if (keep != null)
            {
                // a file holding variants side by side: only the one named (its object or first material), centred where it stands
                var names = string.Join(", ", rs.Select(r => $"{r.name} [{(r.sharedMaterial != null ? r.sharedMaterial.name : "-")}]"));
                var kept = rs.Where(r => r.name == keep || (r.sharedMaterial != null && r.sharedMaterial.name == keep)).ToArray();
                if (kept.Length == 0) kept = rs.Where(r => r.name.StartsWith(keep) || (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith(keep))).Take(1).ToArray();
                if (kept.Length == 0) Debug.LogWarning($"MAP: model {id}: nothing named {keep} in {names}");
                else
                {
                    foreach (var r in rs) if (!kept.Contains(r)) UnityEngine.Object.DestroyImmediate(r.gameObject);
                    rs = kept;
                }
                Debug.Log($"MAP: model {id} holds {names}; kept {string.Join(", ", rs.Select(r => r.name))}");
            }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float s = height > 0f && b.size.y > 1e-4f ? height / b.size.y : 1f;
            go.transform.localScale *= s;
            b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            go.transform.position += at - new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (var r in rs)
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var mat = ModelMat(id, dir, slots[i] != null ? slots[i].name : id);
                    slots[i] = ambient.HasValue ? Ambient(mat, ambient.Value) : mat;
                }
                r.sharedMaterials = slots;
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (baked)
                {
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
                    if (r is MeshRenderer mr) { mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = lm; }
                }
                else Moving.Add(r);
            }
            if (col != Col.None)
            {
                // the collider on a child in real metres: these files are 3 mm big and scaled up 100 times, at that size the physics engine drops
                // most of the triangles (the exact shape had holes, a hull was three quarters of its size)
                var sh = new GameObject("Shape").transform;
                sh.SetParent(go.transform, false);
                var ls = go.transform.lossyScale;
                sh.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
                Fit(sh.gameObject, Shape($"{id}|{keep}|{ls.x:F3}", sh, rs), col);
            }
            Debug.Log($"MAP: model {id} at {at} scale {s:F3} size {b.size}");
            return go;
        }

        Material ModelMat(string id, string dir, string slot)
        {
            var key = $"m_{id}_{slot}".Replace(' ', '_').Replace('.', '_');
            if (mats.TryGetValue(key, out var have)) return have;
            var m = New(key, Lit);
            string Pick(params string[] kinds) => PickOwn(true, kinds);
            string PickOwn(bool any, params string[] kinds)
            {
                foreach (var k in kinds)
                {
                    var f = Find(dir, $"{slot}_{k}") ?? null;
                    if (f != null) return f;
                }
                foreach (var k in kinds) { var f = Find(dir, $"{id}_{k}"); if (f != null) return f; }
                if (any) foreach (var k in kinds) { var f = Find(dir, $"_{k}"); if (f != null) return f; }
                return null;
            }
            m.SetTexture("_MainTex", Tex(Pick("diff"), TexKind.Color, 1024));
            m.SetTexture("_BumpMap", Tex(Pick("nor_gl"), TexKind.Normal, 512));
            m.SetTexture("_RoughMap", Tex(Pick("rough"), TexKind.Linear, 512));
            var mt = Tex(Pick("metal"), TexKind.Linear, 512);
            m.SetTexture("_MetalMap", mt);
            m.SetFloat("_Metallic", mt != null ? 1f : 0f);
            // (177: only its own mask: a fire extinguisher's body took its paper label's, a cash register its window's, a clock its glass's: holes in them, or nothing left but the shadow)
            var op = PickOwn(false, "opacity", "alpha");
            if (op != null) { m.SetTexture("_OpacityMap", Tex(op, TexKind.Linear, 512)); m.SetFloat("_Cutoff", 0.5f); }
            m.SetVector("_Rough", new Vector4(0f, 1f, 0, 0));
            m.SetFloat("_OccStrength", 0f);
            mats[key] = m; tileOf[m] = 1f;
            return m;
        }

        // ------------------------------------------------------------------ lights
        /// <summary>A light. `realtime`: kept in the game (its direct light real-time, what bounces baked); else only baked.</summary>
        public bool SoftBakes;
        /// <summary>(173) How the baked light is drawn (MapBake.Convert): the map's own numbers, or BENCH_CURVE / BENCH_SCALE while looking for them.</summary>
        public static float Env(string name, float own) => float.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : own;
        public Light Lamp(string name, LightType type, Vector3 pos, Quaternion rot, Color col, float intensity, float range, float spot = 60f, bool shadows = false, bool realtime = true, Transform parent = null, float bounce = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : Root, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spot;
            l.innerSpotAngle = spot * 0.55f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.92f;
            l.shadowBias = 0.03f; l.shadowNormalBias = 0.3f;
            l.bounceIntensity = bounce;
            l.lightmapBakeType = realtime ? LightmapBakeType.Mixed : LightmapBakeType.Baked;
            if (!realtime) BakedOnly.Add(l);
            // (173) as the hospital: what is only baked throws soft shadows as well (without them light went through shelves and walls, and everything was lit alike)
            if (!realtime && SoftBakes) { l.shadows = LightShadows.Soft; if (type != LightType.Directional) l.shadowRadius = 0.12f; else l.shadowAngle = 3f; }
            else if (SoftBakes && type != LightType.Directional) l.shadowRadius = 0.12f;
            return l;
        }
    }

    /// <summary>Mesh builder (world space, one submesh per material).</summary>
    public class MB
    {
        readonly MapKit kit;
        public readonly List<Vector3> V = new(), N = new();
        public readonly List<Vector2> U = new();
        public readonly List<Color> C = new();
        public readonly List<Material> Mats = new();
        readonly List<List<int>> tris = new();
        public List<int> TrisOf(int i) => tris[i];
        public bool Empty => V.Count == 0;
        public MB(MapKit k) { kit = k; }

        // (173) a glow round a lamp at c, `size` m out (MapAir.shader); two points more give the mesh its box
        public void Halo(Material m, Vector3 c, float size)
        {
            int o = V.Count;
            foreach (var (x, y) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) }) { V.Add(c); N.Add(new Vector3(x * size, y * size, 0f)); U.Add(new Vector2(x, y)); }
            foreach (var s in new[] { -0.6f, 0.6f }) { V.Add(c + Vector3.one * (s * size)); N.Add(Vector3.zero); U.Add(new Vector2(1f, 1f)); }
            var t = Sub(m); foreach (int i in new[] { 0, 1, 2, 0, 2, 3, 4, 5, 4 }) t.Add(o + i);
        }
        public void Shaft(Material m, Vector3 a, float r0, Vector3 b, float r1, int seg = 28)
        {
            var d = (b - a).normalized; var x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var y = Vector3.Cross(d, x);
            int o = V.Count; const int R = 6; float len = (b - a).magnitude;
            for (int k = 0; k <= R; k++) for (int i = 0; i <= seg; i++)
            {
                float t = k / (float)R, an = i * 6.2831853f / seg; var q = x * Mathf.Cos(an) + y * Mathf.Sin(an);
                V.Add(Vector3.Lerp(a, b, t) + q * Mathf.Lerp(r0, r1, t)); N.Add((q - d * ((r1 - r0) / len)).normalized); U.Add(new Vector2(t, 0f));
            }
            var tr = Sub(m); for (int k = 0; k < R; k++) for (int i = 0; i < seg; i++) { int p = o + k * (seg + 1) + i; tr.Add(p); tr.Add(p + seg + 1); tr.Add(p + 1); tr.Add(p + 1); tr.Add(p + seg + 1); tr.Add(p + seg + 2); }
        }

        public List<int> Sub(Material m)
        {
            int i = Mats.IndexOf(m);
            if (i < 0) { Mats.Add(m); tris.Add(new List<int>()); i = Mats.Count - 1; }
            return tris[i];
        }

        /// <summary>A quad a b c d clockwise seen from its front.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            if (n.sqrMagnitude < 0.5f) n = Vector3.Cross(c - a, d - a).normalized;
            int o = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            N.Add(n); N.Add(n); N.Add(n); N.Add(n);
            U.Add(ua); U.Add(ub); U.Add(uc); U.Add(ud);
            var t = Sub(m);
            t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3);
        }

        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int o = V.Count;
            V.Add(a); V.Add(b); V.Add(c); N.Add(n); N.Add(n); N.Add(n); U.Add(ua); U.Add(ub); U.Add(uc);
            var t = Sub(m); t.Add(o); t.Add(o + 1); t.Add(o + 2);
        }

        /// <summary>A quad with its picture laid whole on it (u 0..1 a->d, v 0..1 a->b).</summary>
        public void Picture(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0 = 0, float v0 = 0, float u1 = 1, float v1 = 1)
            => Quad(m, a, b, c, d, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));

        /// <summary>A box with world-mapped uv; faces +x -x +y -y +z -z, each its own material (null = left out).</summary>
        public void Box(Vector3 mn, Vector3 mx, Material px, Material nx, Material py, Material ny, Material pz, Material nz)
        {
            float X0 = mn.x, X1 = mx.x, Y0 = mn.y, Y1 = mx.y, Z0 = mn.z, Z1 = mx.z;
            Vector2 W(Material m, float u, float v) { float t = kit.TileOf(m); return new Vector2(u / t, v / t); }
            if (py != null) Quad(py, new(X0, Y1, Z0), new(X0, Y1, Z1), new(X1, Y1, Z1), new(X1, Y1, Z0), W(py, X0, Z0), W(py, X0, Z1), W(py, X1, Z1), W(py, X1, Z0));
            if (ny != null) Quad(ny, new(X0, Y0, Z0), new(X1, Y0, Z0), new(X1, Y0, Z1), new(X0, Y0, Z1), W(ny, X0, -Z0), W(ny, X1, -Z0), W(ny, X1, -Z1), W(ny, X0, -Z1));
            if (nz != null) Quad(nz, new(X0, Y0, Z0), new(X0, Y1, Z0), new(X1, Y1, Z0), new(X1, Y0, Z0), W(nz, X0, Y0), W(nz, X0, Y1), W(nz, X1, Y1), W(nz, X1, Y0));
            if (pz != null) Quad(pz, new(X1, Y0, Z1), new(X1, Y1, Z1), new(X0, Y1, Z1), new(X0, Y0, Z1), W(pz, -X1, Y0), W(pz, -X1, Y1), W(pz, -X0, Y1), W(pz, -X0, Y0));
            if (nx != null) Quad(nx, new(X0, Y0, Z1), new(X0, Y1, Z1), new(X0, Y1, Z0), new(X0, Y0, Z0), W(nx, -Z1, Y0), W(nx, -Z1, Y1), W(nx, -Z0, Y1), W(nx, -Z0, Y0));
            if (px != null) Quad(px, new(X1, Y0, Z0), new(X1, Y1, Z0), new(X1, Y1, Z1), new(X1, Y0, Z1), W(px, Z0, Y0), W(px, Z0, Y1), W(px, Z1, Y1), W(px, Z1, Y0));
        }

        public void Box(Vector3 mn, Vector3 mx, Material m) => Box(mn, mx, m, m, m, m, m, m);

        /// <summary>A box turned about y by `yaw` degrees round its centre (local uv).</summary>
        public void BoxTurned(Vector3 centre, Vector3 size, float yaw, Material m)
        {
            int o = V.Count;
            Box(-size * 0.5f, size * 0.5f, m);
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = o; i < V.Count; i++) { V[i] = q * V[i] + centre; N[i] = q * N[i]; }
        }

        /// <summary>An upright cylinder (or prism with few sides) from `b` up `h`.</summary>
        public void Cyl(Material m, Vector3 b, float r, float h, int seg, bool top = true, bool bottom = false, float u0 = 0, float uLen = -1, Material capMat = null)
        {
            float t = kit.TileOf(m);
            float circ = 2 * Mathf.PI * r;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * 2 * Mathf.PI / seg, a1 = (i + 1) * 2 * Mathf.PI / seg;
                var p0 = b + new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
                var p1 = b + new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
                float s0 = uLen > 0 ? u0 + uLen * i / seg : i * circ / seg / t, s1 = uLen > 0 ? u0 + uLen * (i + 1) / seg : (i + 1) * circ / seg / t;
                float vh = uLen > 0 ? 1f : h / t;
                int o = V.Count;
                var n0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
                var n1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                V.Add(p0); V.Add(p0 + Vector3.up * h); V.Add(p1 + Vector3.up * h); V.Add(p1);
                N.Add(n0); N.Add(n0); N.Add(n1); N.Add(n1);
                U.Add(new Vector2(s0, 0)); U.Add(new Vector2(s0, vh)); U.Add(new Vector2(s1, vh)); U.Add(new Vector2(s1, 0));
                var tr = Sub(m);
                tr.Add(o); tr.Add(o + 1); tr.Add(o + 2); tr.Add(o); tr.Add(o + 2); tr.Add(o + 3);
            }
            var cm = capMat ?? m;
            if (top) Disc(cm, b + Vector3.up * h, r, seg, true);
            if (bottom) Disc(cm, b, r, seg, false);
        }

        public void Disc(Material m, Vector3 c, float r, int seg, bool up)
        {
            float t = kit.TileOf(m);
            int o = V.Count;
            var n = up ? Vector3.up : Vector3.down;
            V.Add(c); N.Add(n); U.Add(new Vector2(c.x / t, c.z / t));
            for (int i = 0; i <= seg; i++)
            {
                float a = i * 2 * Mathf.PI / seg;
                var p = c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                V.Add(p); N.Add(n); U.Add(new Vector2(p.x / t, p.z / t));
            }
            var tr = Sub(m);
            for (int i = 0; i < seg; i++)
            {
                if (up) { tr.Add(o); tr.Add(o + i + 2); tr.Add(o + i + 1); }
                else { tr.Add(o); tr.Add(o + i + 1); tr.Add(o + i + 2); }
            }
        }

        /// <summary>A tube along `pts` (hoses, rails), radius r.</summary>
        public void Tube(Material m, IList<Vector3> pts, float r, int seg = 8)
        {
            float along = 0;
            int baseIdx = V.Count;
            for (int i = 0; i < pts.Count; i++)
            {
                var fwd = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                var side = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var up = Vector3.Cross(side, fwd);
                if (i > 0) along += (pts[i] - pts[i - 1]).magnitude;
                for (int k = 0; k <= seg; k++)
                {
                    float a = k * 2 * Mathf.PI / seg;
                    var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    V.Add(pts[i] + n * r); N.Add(n); U.Add(new Vector2(k / (float)seg, along * 4));
                }
            }
            var tr = Sub(m);
            for (int i = 0; i < pts.Count - 1; i++)
                for (int k = 0; k < seg; k++)
                {
                    int a = baseIdx + i * (seg + 1) + k, b = a + seg + 1;
                    tr.Add(a); tr.Add(b); tr.Add(a + 1); tr.Add(a + 1); tr.Add(b); tr.Add(b + 1);
                }
        }

        // (177) shapes the maps share: what was added since `from` turned and moved; a ball; something soft (a box with round edges, full in the middle)
        /// <summary>(182) told of every Turn: what was laid beside a mesh (small lights) goes along with it</summary>
        internal static System.Action<MB, int, Vector3, Quaternion, float> Turned;
        public void Turn(int from, Vector3 at, Quaternion q, float scale = 1f) { for (int i = from; i < V.Count; i++) { V[i] = q * (V[i] * scale) + at; N[i] = q * N[i]; } Turned?.Invoke(this, from, at, q, scale); }
        public void Turn(int from, Vector3 at, float yaw) => Turn(from, at, Quaternion.Euler(0, yaw, 0));
        public void Ball(Material m, Vector3 c, float r, int seg = 14, int rows = 8, float flat = 1f, float from = -1f)
        {
            var tr = Sub(m); int o = V.Count; float t = kit.TileOf(m);
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= seg; i++) { float a = i * 6.2831853f / seg, b = Mathf.Lerp(Mathf.Asin(from), Mathf.PI * 0.5f, j / (float)rows); var n = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)); V.Add(c + new Vector3(n.x * r, n.y * r * flat, n.z * r)); N.Add(new Vector3(n.x, n.y / flat, n.z).normalized); U.Add(new Vector2(a * r / t, b * r / t)); }
            for (int j = 0; j < rows; j++) for (int i = 0; i < seg; i++) { int p = o + j * (seg + 1) + i, q = p + seg + 1; tr.Add(p); tr.Add(q); tr.Add(p + 1); tr.Add(p + 1); tr.Add(q); tr.Add(q + 1); }
        }
        public void Cushion(Material m, Vector3 c, Vector3 s, Quaternion q, float pw = 0.32f, int nu = 24, int nv = 10)
        {
            float t = kit.TileOf(m); int o = V.Count; var tr = Sub(m); float P(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);
            for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++)
            {
                float u = i / (float)nu * Mathf.PI * 2f, v = (j / (float)nv - 0.5f) * Mathf.PI, cv = Mathf.Cos(v), sv = Mathf.Sin(v), cu = Mathf.Cos(u), su = Mathf.Sin(u);
                var p = new Vector3(s.x * 0.5f * P(cv, pw) * P(cu, pw), s.y * 0.5f * P(sv, 0.6f), s.z * 0.5f * P(cv, pw) * P(su, pw)); var n = new Vector3(P(cv, 2f - pw) * P(cu, 2f - pw) / s.x, P(sv, 1.4f) / s.y, P(cv, 2f - pw) * P(su, 2f - pw) / s.z);
                V.Add(c + q * p); N.Add(q * (n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up * Mathf.Sign(sv))); U.Add(new Vector2((p.x + p.y) / t, (p.z + p.y) / t));
            }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { int a = o + j * (nu + 1) + i, b = a + 1, d = a + nu + 1, e = d + 1; tr.Add(a); tr.Add(d); tr.Add(b); tr.Add(b); tr.Add(d); tr.Add(e); }
        }

        public Mesh Make(string name, Vector3 pivot, bool uv2)
        {
            // (161) laying the light map's uv out is slow for round, dense shapes (90 s for the hospital): kept between runs by what the mesh is
            string kept = uv2 ? UvCache.Key(this, pivot) : null; if (kept != null) { var have = UvCache.Load(kept, name); if (have != null) return have; }
            var m = new Mesh { name = name };
            if (V.Count > 20000) m.indexFormat = IndexFormat.UInt32;       // (161) laying the uv out splits points: past 65535 of them 16-bit triangles came out scrambled
            m.SetVertices(V.Select(v => v - pivot).ToList());
            m.SetNormals(N);
            m.SetUVs(0, U); if (!uv2 && C.Count == V.Count && C.Count > 0) m.SetColors(C);
            m.subMeshCount = Mats.Count;
            for (int i = 0; i < Mats.Count; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            m.RecalculateTangents();
            if (uv2)
            {
                UnwrapParam.SetDefaults(out var p);
                p.packMargin = 0.01f;
                Unwrapping.GenerateSecondaryUVSet(m, p);
                UvCache.Save(kept, m);
            }
            return m;
        }
    }
}
