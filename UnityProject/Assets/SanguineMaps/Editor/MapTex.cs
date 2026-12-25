using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (147) Textures the maps need that no downloaded set covers, made here in code (nothing is downloaded): compacted dirt (the photo detail of the
    /// CC0 moss-and-soil set Ground037 with its green taken out), plywood sheets, weathered boards, a clump of leaves, orange barrier mesh, and a
    /// daytime sky with cumulus clouds (ray-marched once by SkyPaint.shader into a picture; the map's sky shader only looks it up).
    /// Written into the map's Source/Textures in the same layout as the downloaded sets, so MapKit.Surface takes them; made again when Version changes.
    /// </summary>
    public static class MapTex
    {
        const int Version = 4;

        public static void Make(MapKit kit, Vector3 toSun)
        {
            var root = $"{kit.Src}/Textures";
            Directory.CreateDirectory(root);
            var stamp = $"{root}/made.txt";
            var want = $"{Version} {toSun.x:F3} {toSun.y:F3} {toSun.z:F3}";
            if (File.Exists(stamp) && File.ReadAllText(stamp) == want) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Dirt(kit, root);
            Plywood(root);
            Boards(root);
            Leaves(root);
            BarrierMesh(root);
            Netting(root);
            PaintSky(root, toSun);
            File.WriteAllText(stamp, want);
            AssetDatabase.Refresh();
            Debug.Log($"MAP: textures made in {sw.Elapsed.TotalSeconds:F0} s");
        }

        // ------------------------------------------------------------------ noise (periodic: px, py cells across)
        internal static float H(int x, int y, int s)
        {
            unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return (h & 0xFFFFFF) / 16777215f; }
        }
        static int W(int v, int p) => p <= 0 ? v : ((v % p) + p) % p;
        static float S(float t) => t * t * t * (t * (t * 6 - 15) + 10);
        public static float Noise(float x, float y, int px, int py, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float u = S(x - x0), v = S(y - y0);
            float a = H(W(x0, px), W(y0, py), seed), b = H(W(x0 + 1, px), W(y0, py), seed);
            float c = H(W(x0, px), W(y0 + 1, py), seed), d = H(W(x0 + 1, px), W(y0 + 1, py), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }
        public static float Fbm(float x, float y, int px, int py, int seed, int oct)
        {
            float s = 0, a = 0.5f, t = 0;
            for (int i = 0; i < oct; i++) { s += a * Noise(x, y, px, py, seed + i * 31); t += a; x *= 2; y *= 2; px *= 2; py *= 2; a *= 0.5f; }
            return s / t;
        }
        internal static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        // ------------------------------------------------------------------ writing
        static void Save(string file, int w, int h, Color[] px, bool alpha = false)
        {
            var t = new Texture2D(w, h, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
            t.SetPixels(px); t.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }
        internal static void SaveSet(string root, string id, int n, Color[] col, float[] height, float bump, float[] rough, float[] opacity = null)
        {
            var nr = new Color[n * n]; var ro = new Color[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float l = height[y * n + (x + n - 1) % n], r = height[y * n + (x + 1) % n], d = height[((y + n - 1) % n) * n + x], u = height[((y + 1) % n) * n + x];
                    float dx = (l - r) * bump, dy = (d - u) * bump, il = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    nr[y * n + x] = new Color(dx * il * 0.5f + 0.5f, dy * il * 0.5f + 0.5f, il * 0.5f + 0.5f);
                    float k = rough[y * n + x]; ro[y * n + x] = new Color(k, k, k);
                }
            });
            Save($"{root}/{id}/{id}_Color.png", n, n, col);
            Save($"{root}/{id}/{id}_NormalGL.png", n, n, nr);
            Save($"{root}/{id}/{id}_Roughness.png", n, n, ro);
            if (opacity != null) { var op = new Color[n * n]; for (int i = 0; i < op.Length; i++) op[i] = new Color(opacity[i], opacity[i], opacity[i]); Save($"{root}/{id}/{id}_Opacity.png", n, n, op); }
        }

        // ------------------------------------------------------------------ dirt: Ground037's detail, its moss turned to earth
        static void Dirt(MapKit kit, string root)
        {
            var dir = kit.In("Textures/Ground037");
            Directory.CreateDirectory($"{root}/Dirt");
            foreach (var f in Directory.GetFiles(dir))
            {
                if (f.EndsWith(".meta")) continue;
                var name = Path.GetFileName(f).Replace("Ground037", "Dirt");
                if (name.IndexOf("_Color", StringComparison.OrdinalIgnoreCase) < 0) { File.Copy(f, $"{root}/Dirt/{name}", true); continue; }
                var t = new Texture2D(2, 2);
                t.LoadImage(File.ReadAllBytes(f));
                int w = t.width, h = t.height;
                var px = t.GetPixels();
                double sum = 0; foreach (var c in px) sum += c.r * 0.35 + c.g * 0.45 + c.b * 0.2;
                float mean = (float)(sum / px.Length);
                Parallel.For(0, h, y =>
                {
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[y * w + x];
                        float l = (c.r * 0.35f + c.g * 0.45f + c.b * 0.2f) / mean;
                        float big = Fbm(x * 5f / w, y * 5f / h, 5, 5, 3, 4);
                        l = Mathf.Pow(l, 1.15f) * Mathf.Lerp(0.86f, 1.12f, big);
                        // dark damp loam .. dry pale clay
                        var dark = new Color(0.20f, 0.145f, 0.10f); var pale = new Color(0.66f, 0.55f, 0.42f);
                        var e = Color.Lerp(dark, pale, Mathf.Clamp01(0.52f * l));
                        float grey = (c.r + c.g + c.b) / 3f;                       // its stones and twigs keep a little of their own hue
                        float stone = Mathf.Clamp01(1f - Mathf.Abs(c.g - c.r) * 9f) * Step(0.45f, 0.7f, grey);
                        px[y * w + x] = Color.Lerp(e, new Color(grey, grey * 0.95f, grey * 0.88f), stone * 0.5f);
                    }
                });
                Save($"{root}/Dirt/Dirt_Color.png", w, h, px);
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        // ------------------------------------------------------------------ plywood: two sheets of 1.22 x 2.44 m side by side (tile 2.44 m, grain along v)
        static void Plywood(string root)
        {
            const int n = 2048; const float size = 2.44f;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            var rnd = new System.Random(77);
            var knots = new List<(int s, float a, float l, float r)>();
            for (int s = 0; s < 2; s++) for (int i = 0; i < 7; i++) knots.Add((s, 0.06f + 1.1f * (float)rnd.NextDouble(), 0.1f + 2.2f * (float)rnd.NextDouble(), 0.006f + 0.012f * (float)rnd.NextDouble()));
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float a = (x + 0.5f) / n * size, l = (y + 0.5f) / n * size;
                    int s = a < 1.22f ? 0 : 1; if (s == 1) a -= 1.22f;
                    int sd = 100 + s * 50;
                    // the figure of peeled veneer: growth rings cut almost along themselves, wide wandering loops
                    float g = a * 5.5f + 3.6f * Fbm(a * 2.2f + 3f, l * 0.55f, 0, 0, sd, 3) + 0.5f * Fbm(a * 9f, l * 1.6f, 0, 0, sd + 7, 3);
                    float dark = 0f;
                    foreach (var k in knots)
                    {
                        if (k.s != s) continue;
                        float dx = a - k.a, dl = (l - k.l) * 0.55f, d = Mathf.Sqrt(dx * dx + dl * dl);
                        g += 1.3f * Mathf.Exp(-d * d / (k.r * k.r * 14f));
                        dark = Mathf.Max(dark, 1f - Step(k.r * 0.75f, k.r * 1.15f, d));
                    }
                    float ring = g * 3.4f; ring -= Mathf.Floor(ring);
                    float late = Step(0.35f, 0.93f, ring) * (1f - Step(0.94f, 1f, ring));
                    float fibre = Noise(a * 720f, l * 9f, 0, 0, sd + 11) * 0.6f + Noise(a * 1500f, l * 26f, 0, 0, sd + 13) * 0.4f;
                    float mott = Fbm(a * 3f, l * 2f, 0, 0, sd + 17, 4);
                    var c = Color.Lerp(new Color(0.80f, 0.655f, 0.465f), new Color(0.615f, 0.425f, 0.255f), late * 0.62f);
                    c *= Mathf.Lerp(0.90f, 1.07f, fibre) * Mathf.Lerp(0.86f, 1.1f, mott);
                    c = Color.Lerp(c, new Color(0.25f, 0.14f, 0.075f), dark * 0.85f);
                    // site dirt walked over it
                    float dirt = Step(0.52f, 0.78f, Fbm(a * 4f + 9f, l * 4f, 0, 0, sd + 23, 5));
                    c = Color.Lerp(c, c * new Color(0.62f, 0.58f, 0.54f), dirt * 0.3f);
                    float h0 = -late * 0.25f + fibre * 0.35f;
                    // screws every 30 cm along three supports, the sheets' edges
                    float su = Mathf.Min(Mathf.Abs(a - 0.02f), Mathf.Min(Mathf.Abs(a - 0.61f), Mathf.Abs(a - 1.2f)));
                    float sl = Mathf.Abs(l - (Mathf.Floor(l / 0.305f) + 0.5f) * 0.305f);
                    float scr = 1f - Step(0.0032f, 0.0048f, Mathf.Sqrt(su * su + sl * sl));
                    c = Color.Lerp(c, new Color(0.2f, 0.19f, 0.18f), scr * 0.85f); h0 -= scr * 2f;
                    float edge = Mathf.Min(Mathf.Min(a, 1.22f - a), Mathf.Min(l, size - l));
                    float seam = 1f - Step(0.0012f, 0.0035f, edge);
                    c = Color.Lerp(c, new Color(0.10f, 0.07f, 0.045f), seam * 0.9f); h0 -= seam * 3f;
                    c.a = 1f;
                    int i = y * n + x;
                    col[i] = c; hgt[i] = h0; ro[i] = Mathf.Clamp01(0.72f + 0.12f * fibre + 0.1f * dirt);
                }
            });
            SaveSet(root, "Plywood", n, col, hgt, 0.45f, ro);
        }

        // ------------------------------------------------------------------ boards: eight across 1.2 m (0.15 m each), grain along v, weathered softwood
        static void Boards(string root)
        {
            const int n = 1024;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 8f, v = (y + 0.5f) / n;
                    int b = (int)u; float a = u - b;                       // across the board 0..1
                    int sd = 300 + b * 41;
                    float bend = Fbm(a * 1.4f, v * 3f, 0, 3, sd, 3);
                    float g = (a - 0.5f) * (7f + 6f * H(b, 1, 9)) + 1.15f * bend;
                    // one or two knots a board
                    float dark = 0f;
                    for (int k = 0; k < 2; k++)
                    {
                        float ka = 0.18f + 0.64f * H(b, k, 21), kv = H(b, k, 22), kr = 0.045f + 0.05f * H(b, k, 23);
                        float dv = v - kv; dv -= Mathf.Round(dv);
                        float d = Mathf.Sqrt((a - ka) * (a - ka) + dv * dv * 30f);
                        g += 2.2f * Mathf.Exp(-d * d / (kr * kr * 7f));
                        dark = Mathf.Max(dark, 1f - Step(kr * 0.6f, kr * 1.1f, d));
                    }
                    float ring = g - Mathf.Floor(g);
                    float late = Step(0.3f, 0.9f, ring) * (1f - Step(0.92f, 1f, ring));
                    float fibre = Noise(u * 70f, v * 14f, 0, 14, sd + 3) * 0.6f + Noise(u * 160f, v * 40f, 0, 40, sd + 5) * 0.4f;
                    float tone = H(b, 5, 31);
                    var fresh = Color.Lerp(new Color(0.74f, 0.575f, 0.385f), new Color(0.50f, 0.335f, 0.20f), late * 0.5f);
                    var grey = Color.Lerp(new Color(0.60f, 0.555f, 0.49f), new Color(0.40f, 0.355f, 0.31f), late * 0.5f);
                    var c = Color.Lerp(fresh, grey, 0.25f + 0.5f * tone);
                    c *= Mathf.Lerp(0.82f, 1.1f, fibre) * Mathf.Lerp(0.85f, 1.08f, Fbm(u * 0.8f, v * 4f, 0, 4, 77, 4));
                    c = Color.Lerp(c, new Color(0.2f, 0.125f, 0.075f), dark * 0.8f);
                    float e = Mathf.Min(a, 1f - a);
                    float gap = 1f - Step(0.012f, 0.035f, e);
                    c = Color.Lerp(c, new Color(0.075f, 0.055f, 0.04f), gap * 0.9f);
                    c.a = 1f;
                    int i = y * n + x;
                    col[i] = c; hgt[i] = fibre * 0.5f - late * 0.35f - gap * 3f; ro[i] = Mathf.Clamp01(0.78f + 0.14f * fibre);
                }
            });
            SaveSet(root, "Boards", n, col, hgt, 0.6f, ro);
        }

        // ------------------------------------------------------------------ a clump of leaves (cut out), for tree crowns made of cards
        static void Leaves(string root)
        {
            const int n = 512;
            var rnd = new System.Random(4242);
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var leaves = new List<(float x, float y, float ca, float sa, float len, float wid, float shade, float hue)>();
            for (int i = 0; i < 190; i++)
            {
                float a = R(0, 6.283f), r = 0.43f * Mathf.Sqrt(R(0, 1)), ang = a + R(-1.1f, 1.1f);
                leaves.Add((0.5f + r * Mathf.Cos(a), 0.5f + r * Mathf.Sin(a), Mathf.Cos(ang), Mathf.Sin(ang), R(0.045f, 0.075f), R(0.018f, 0.03f), R(0.62f, 1.12f) * Mathf.Lerp(0.72f, 1f, i / 190f), R(0f, 1f)));
            }
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n]; var op = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    int i = y * n + x;
                    col[i] = new Color(0.19f, 0.27f, 0.09f); ro[i] = 0.75f;
                    for (int k = leaves.Count - 1; k >= 0; k--)
                    {
                        var f = leaves[k];
                        float dx = u - f.x, dy = v - f.y, al = (dx * f.ca + dy * f.sa) / f.len, ac = (-dx * f.sa + dy * f.ca) / f.wid;
                        if (Mathf.Abs(al) > 1f) continue;
                        float w = (1f - al * al) * (1f - 0.35f * al);                // pointed at its tip
                        if (Mathf.Abs(ac) > w) continue;
                        float vein = 1f - Step(0.04f, 0.14f, Mathf.Abs(ac));
                        var c = Color.Lerp(new Color(0.21f, 0.33f, 0.09f), new Color(0.37f, 0.44f, 0.13f), f.hue) * f.shade * (1f + 0.22f * vein) * Mathf.Lerp(0.82f, 1.1f, ac * 0.5f + 0.5f);
                        c.a = 1f; col[i] = c; op[i] = 1f; hgt[i] = ac * 0.6f; ro[i] = 0.55f;
                        break;
                    }
                }
            });
            SaveSet(root, "Leaves", n, col, hgt, 1f, ro, op);
        }

        // ------------------------------------------------------------------ orange plastic barrier mesh (tile 0.4 m: 4 x 4 oval holes)
        static void BarrierMesh(string root)
        {
            const int n = 256;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n]; var op = new float[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 4f, v = (y + 0.5f) / n * 4f;
                if (((int)v & 1) == 1) u += 0.5f;
                float a = u - Mathf.Floor(u) - 0.5f, b = v - Mathf.Floor(v) - 0.5f;
                float d = Mathf.Pow(Mathf.Abs(a / 0.40f), 3f) + Mathf.Pow(Mathf.Abs(b / 0.36f), 3f);
                int i = y * n + x;
                op[i] = d < 1f ? 0f : 1f;
                float k = Mathf.Lerp(0.82f, 1.06f, Noise(x * 0.12f, y * 0.12f, 0, 0, 5));
                col[i] = new Color(0.95f * k, 0.32f * k, 0.05f * k); hgt[i] = Mathf.Clamp01((d - 1f) * 0.8f); ro[i] = 0.45f;
            }
            SaveSet(root, "BarrierMesh", n, col, hgt, 1.5f, ro, op);
        }

        // ------------------------------------------------------------------ green debris netting (tile 0.24 m: 8 x 8 small holes; from afar it closes to solid green)
        static void Netting(string root)
        {
            const int n = 512;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n]; var op = new float[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 8f, v = (y + 0.5f) / n * 8f, a = Mathf.Abs(u - Mathf.Floor(u) - 0.5f), b = Mathf.Abs(v - Mathf.Floor(v) - 0.5f);
                int i = y * n + x; float e = Mathf.Max(a, b);
                op[i] = 1f - (1f - Step(0.29f, 0.33f, e));
                float k = Mathf.Lerp(0.8f, 1.08f, Noise(x * 0.06f, y * 0.06f, 0, 0, 15));
                col[i] = new Color(0.10f * k, 0.36f * k, 0.19f * k); hgt[i] = e; ro[i] = 0.8f;
            }
            SaveSet(root, "Netting", n, col, hgt, 1f, ro, op);
        }

        // ------------------------------------------------------------------ the day sky: 4096 x 1024, u = the way round, v = up (height^(1/1.6): most of it for the horizon)
        internal static void PaintSky(string root, Vector3 toSun, float dusk = 0f)
        {
            const int w = 4096, h = 1024, strips = 32;
            var sh = Shader.Find("Hidden/SanguineMaps/SkyPaint");
            if (sh == null) throw new Exception("SkyPaint shader not found (compile errors?)");
            var m = new Material(sh);
            m.SetVector("_ToSun", toSun.normalized); m.SetFloat("_Dusk", dusk);
            var rt = new RenderTexture(w, h / strips, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var t = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            var prev = RenderTexture.active;
            for (int i = 0; i < strips; i++)
            {
                m.SetVector("_Strip", new Vector4(0f, i / (float)strips, 1f, 1f / strips));
                Graphics.Blit(null, rt, m);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, w, h / strips), 0, i * h / strips);
            }
            RenderTexture.active = prev;
            t.Apply();
            // (alpha = how much of the sun gets through the clouds there)
            Save($"{root}/SkyDay/SkyDay_Color.png", w, h, t.GetPixels(), true);
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(t); UnityEngine.Object.DestroyImmediate(m);
        }

        /// <summary>The painted sky as the game's: BC7, no mip levels, round in u, clamped in v.</summary>
        public static Texture2D SkyTexture(MapKit kit)
        {
            var path = $"{kit.Src}/Textures/SkyDay/SkyDay_Color.png";
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.maxTextureSize = 4096;
            imp.alphaIsTransparency = false; imp.npotScale = TextureImporterNPOTScale.None;
            imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp; imp.filterMode = FilterMode.Bilinear;
            var ps = imp.GetPlatformTextureSettings("Standalone");
            ps.overridden = true; ps.maxTextureSize = 4096; ps.format = TextureImporterFormat.BC7;
            imp.SetPlatformTextureSettings(ps);
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
