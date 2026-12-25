using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static SanguineMaps.MapTex;

namespace SanguineMaps
{
    /// <summary>
    /// (153) The subway station's textures, made here in code (nothing downloaded), in the same layout as the downloaded sets so MapKit.Surface takes them:
    /// glazed white wall tiles (crazed, chipped, dirt in the joints), mosaic stones (pale: tinted by the material), yellow platform-edge plates with worn
    /// domes, ribbed stainless steel, terrazzo. Made again when Version changes.
    /// </summary>
    public static class MapTexSubway
    {
        const int Version = 2;

        public static void Make(MapKit kit)
        {
            var root = $"{kit.Src}/Textures";
            Directory.CreateDirectory(root);
            var stamp = $"{root}/made.txt";
            if (File.Exists(stamp) && File.ReadAllText(stamp) == Version.ToString()) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Metro(root); Mosaic(root); Tactile(root); Ribs(root); Terrazzo(root); Treads(root);
            File.WriteAllText(stamp, Version.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"MAP: subway textures made in {sw.Elapsed.TotalSeconds:F0} s");
        }

        static float Fr(float x) => x - Mathf.Floor(x);

        // glazed tiles 15.2 x 7.6 cm in running bond: 8 across x 16 rows = 1.216 m
        static void Metro(string root)
        {
            const int n = 2048, nx = 8, ny = 16;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float tv = v * ny; int j = (int)tv; float tu = u * nx + ((j & 1) == 1 ? 0.5f : 0f); int i = (int)tu % nx;
                    float a = Fr(tu) * 0.152f, b = Fr(tv) * 0.076f;                          // metres inside the tile
                    float warp = (Noise(u * 64f, v * 64f, 64, 64, 9) - 0.5f) * 0.0006f;
                    float e = Mathf.Min(Mathf.Min(a, 0.152f - a), Mathf.Min(b, 0.076f - b)) + warp;
                    float grout = 1f - Step(0.0011f, 0.0021f, e);
                    float bevel = Step(0.0015f, 0.0065f, e);
                    float r1 = H(i, j, 1), r2 = H(i, j, 2), r3 = H(i, j, 3);
                    float big = Fbm(u * 5f, v * 5f, 5, 5, 21, 5), fine = Fbm(u * 60f, v * 60f, 60, 60, 23, 3);
                    var c = Color.Lerp(new Color(0.86f, 0.845f, 0.785f), new Color(0.79f, 0.785f, 0.72f), r1) * Mathf.Lerp(0.93f, 1.04f, r2);
                    if (r3 > 0.965f) c *= new Color(0.80f, 0.72f, 0.58f);                    // one here and there yellowed
                    // crazing: fine cracks in the glaze of some tiles
                    float craze = 0f;
                    if (r2 > 0.45f)
                    {
                        float n1 = Noise(u * 150f + r1 * 9f, v * 150f, 0, 0, 31 + i + j * nx), n2 = Noise(u * 90f + 4f, v * 90f + r1 * 7f, 0, 0, 37 + i + j * nx);
                        craze = (1f - Step(0f, 0.022f, Mathf.Abs(n1 - 0.5f))) * 0.5f + (1f - Step(0f, 0.02f, Mathf.Abs(n2 - 0.5f))) * 0.6f;
                    }
                    c = Color.Lerp(c, new Color(0.42f, 0.36f, 0.27f), Mathf.Clamp01(craze) * 0.34f * bevel);
                    // chips at corners, whole tiles gone to the mortar
                    float cx = Mathf.Min(a, 0.152f - a), cy = Mathf.Min(b, 0.076f - b);
                    float chip = r1 > 0.86f ? 1f - Step(0.006f, 0.0085f, Mathf.Sqrt(cx * cx + cy * cy) + (fine - 0.5f) * 0.012f) : 0f;
                    float gone = H(i, j, 7) > 0.985f ? 1f : 0f;
                    float bare = Mathf.Max(chip, gone * (1f - grout));
                    c = Color.Lerp(c, new Color(0.50f, 0.42f, 0.34f) * Mathf.Lerp(0.75f, 1.1f, fine), bare);
                    // dirt: in the joints, gathered low on each tile, broad stains
                    float dirt = Mathf.Clamp01(Step(0.48f, 0.80f, big) * 0.55f + (1f - bevel) * 0.35f + (1f - Step(0f, 0.03f, b)) * 0.12f);
                    c = Color.Lerp(c, c * new Color(0.52f, 0.45f, 0.36f), dirt * 0.62f);
                    c = Color.Lerp(c, new Color(0.235f, 0.215f, 0.185f) * Mathf.Lerp(0.7f, 1.2f, fine), grout);
                    c.a = 1f;
                    int k = y * n + x;
                    col[k] = c; hgt[k] = bevel * 1.6f - grout * 1.4f - bare * 2.2f + (r1 - 0.5f) * (a - 0.076f) * 5f - craze * 0.1f + fine * bare;
                    ro[k] = Mathf.Clamp01(Mathf.Lerp(0.10f + 0.10f * r2 + 0.32f * dirt, 0.9f, Mathf.Max(grout, bare)));
                }
            });
            SaveSet(root, "MetroTile", n, col, hgt, 0.9f, ro);
        }

        // 2 cm stones, 24 across = 0.48 m; pale, for a tint
        static void Mosaic(string root)
        {
            const int n = 1024, c0 = 24;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * c0, v = (y + 0.5f) / n * c0; int i = (int)u, j = (int)v;
                    float a = Fr(u) - 0.5f + (H(i, j, 4) - 0.5f) * 0.05f, b = Fr(v) - 0.5f + (H(i, j, 5) - 0.5f) * 0.05f;
                    float e = 0.5f - Mathf.Max(Mathf.Abs(a), Mathf.Abs(b)); float g = 1f - Step(0.035f, 0.075f, e);
                    float k = Mathf.Lerp(0.70f, 1.0f, H(i, j, 1)); if (H(i, j, 2) > 0.985f) k = 0.22f;
                    float f = Noise(u * 6f, v * 6f, c0 * 6, c0 * 6, 5);
                    var c = new Color(k, k * Mathf.Lerp(0.96f, 1f, H(i, j, 3)), k * Mathf.Lerp(0.92f, 1f, H(i, j, 6))) * Mathf.Lerp(0.92f, 1.04f, f);
                    c = Color.Lerp(c, new Color(0.30f, 0.28f, 0.25f), g); c.a = 1f;
                    int q = y * n + x; col[q] = c; hgt[q] = Step(0.03f, 0.12f, e) * 1.6f + a * (H(i, j, 8) - 0.5f) * 2.4f + b * (H(i, j, 9) - 0.5f) * 2.4f; ro[q] = Mathf.Lerp(0.22f + 0.2f * H(i, j, 7), 0.9f, g);
                }
            });
            SaveSet(root, "Mosaic", n, col, hgt, 1.1f, ro);
        }

        // yellow edge plates, 0.6 m square, 10 x 10 domes; the tops worn to grey, dirt between
        static void Tactile(string root)
        {
            const int n = 1024, d = 10;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n; int i = (int)(u * d), j = (int)(v * d);
                    float a = Fr(u * d) - 0.5f, b = Fr(v * d) - 0.5f, r = Mathf.Sqrt(a * a + b * b);
                    float dome = 1f - Step(0.17f, 0.29f, r);
                    float big = Fbm(u * 4f, v * 4f, 4, 4, 51, 5), fine = Fbm(u * 40f, v * 40f, 40, 40, 53, 3);
                    var c = new Color(0.86f, 0.63f, 0.10f) * Mathf.Lerp(0.82f, 1.05f, fine);
                    float wear = Mathf.Clamp01(Step(0.35f, 0.75f, big + (H(i, j, 3) - 0.5f) * 0.4f) * (0.25f + 0.75f * dome));
                    c = Color.Lerp(c, new Color(0.40f, 0.37f, 0.32f) * Mathf.Lerp(0.8f, 1.1f, fine), wear * 0.68f);
                    float ring = Step(0.24f, 0.31f, r) * (1f - Step(0.34f, 0.5f, r));
                    float dirt = Mathf.Clamp01(ring * 0.7f + Step(0.45f, 0.8f, Fbm(u * 6f + 2f, v * 6f, 6, 6, 57, 5)) * 0.5f) * (1f - dome * 0.7f);
                    c = Color.Lerp(c, new Color(0.13f, 0.11f, 0.085f), dirt * 0.7f);
                    float e = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)) * 0.6f; float seam = 1f - Step(0.0015f, 0.004f, e);
                    c = Color.Lerp(c, new Color(0.07f, 0.06f, 0.05f), seam); c.a = 1f;
                    int k = y * n + x; col[k] = c; hgt[k] = dome * 5f - seam * 4f + fine * 0.5f; ro[k] = Mathf.Clamp01(0.55f + 0.3f * dirt - 0.15f * dome);
                }
            });
            SaveSet(root, "Tactile", n, col, hgt, 0.8f, ro);
        }

        // stainless steel with lying ribs, 8 in 0.4 m, brushed and grimy
        static void Ribs(string root)
        {
            const int n = 1024;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n, t = Fr(v * 8f);
                    float rib = Step(0.08f, 0.26f, t) * (1f - Step(0.56f, 0.74f, t));
                    float brush = Noise(u * 12f, v * 900f, 12, 900, 61) * 0.6f + Noise(u * 40f, v * 420f, 40, 420, 63) * 0.4f;
                    float big = Fbm(u * 3f, v * 3f, 3, 3, 65, 5), run = Fbm(u * 30f, v * 2f, 30, 2, 67, 4);
                    float k = Mathf.Lerp(0.60f, 0.76f, brush) * Mathf.Lerp(0.86f, 1.05f, big);
                    var c = new Color(k, k * 0.995f, k * 0.985f);
                    float dirt = Mathf.Clamp01((1f - rib) * 0.5f + Step(0.5f, 0.75f, run) * 0.45f);
                    c = Color.Lerp(c, new Color(0.23f, 0.20f, 0.165f), dirt * 0.55f); c.a = 1f;
                    int q = y * n + x; col[q] = c; hgt[q] = rib * 9f + brush * 0.12f; ro[q] = Mathf.Clamp01(0.30f + 0.14f * brush + 0.4f * dirt);
                }
            });
            SaveSet(root, "Ribs", n, col, hgt, 0.75f, ro);
        }

        // terrazzo slabs 0.6 m (2 x 2 in 1.2 m), marble chips in cement, brass-dark joints, scuffed
        static void Terrazzo(string root)
        {
            const int n = 2048, cells = 110;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n, gx = u * cells, gy = v * cells; int cx = (int)gx, cy = (int)gy;
                    float f1 = 9f, f2 = 9f, id = 0f;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                    {
                        int wx = (cx + i + cells) % cells, wy = (cy + j + cells) % cells;
                        float dx = cx + i + H(wx, wy, 71) - gx, dy = cy + j + H(wx, wy, 72) - gy, dd = Mathf.Sqrt(dx * dx + dy * dy) * Mathf.Lerp(0.8f, 1.7f, H(wx, wy, 73));
                        if (dd < f1) { f2 = f1; f1 = dd; id = H(wx, wy, 74); } else if (dd < f2) f2 = dd;
                    }
                    float chip = Step(0.10f, 0.22f, f2 - f1) * (1f - Step(0.55f, 0.66f, f1));
                    float big = Fbm(u * 4f, v * 4f, 4, 4, 75, 5), fine = Fbm(u * 90f, v * 90f, 90, 90, 77, 2);
                    var chipC = id < 0.42f ? new Color(0.70f, 0.66f, 0.58f) : id < 0.68f ? new Color(0.36f, 0.33f, 0.29f) : id < 0.86f ? new Color(0.55f, 0.39f, 0.30f) : new Color(0.82f, 0.80f, 0.74f);
                    var c = Color.Lerp(new Color(0.52f, 0.49f, 0.42f) * Mathf.Lerp(0.88f, 1.08f, fine), chipC, chip);
                    float dirt = Step(0.42f, 0.78f, big);
                    c = Color.Lerp(c, c * new Color(0.56f, 0.50f, 0.42f), dirt * 0.6f);
                    float ju = Mathf.Abs(Fr(u * 2f + 0.5f) - 0.5f) * 0.6f, jv = Mathf.Abs(Fr(v * 2f + 0.5f) - 0.5f) * 0.6f, joint = 1f - Step(0.0014f, 0.0032f, Mathf.Min(ju, jv));
                    c = Color.Lerp(c, new Color(0.16f, 0.13f, 0.09f), joint); c.a = 1f;
                    int k = y * n + x; col[k] = c; hgt[k] = -joint * 1.5f + fine * 0.05f; ro[k] = Mathf.Clamp01(0.26f + 0.34f * dirt + 0.08f * fine + 0.3f * joint);
                }
            });
            SaveSet(root, "Terrazzo", n, col, hgt, 0.5f, ro);
        }

        // an escalator's tread: grooves along v, 40 in 0.4 m
        static void Treads(string root)
        {
            const int n = 1024;
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n, t = Fr(u * 40f), top = Step(0.18f, 0.32f, t) * (1f - Step(0.68f, 0.82f, t));
                    float big = Fbm(u * 5f, v * 5f, 5, 5, 81, 5);
                    float k = Mathf.Lerp(0.10f, Mathf.Lerp(0.42f, 0.60f, big), top);
                    int q = y * n + x; col[q] = new Color(k, k, k * 0.98f, 1f); hgt[q] = top * 4f; ro[q] = Mathf.Lerp(0.85f, 0.38f + 0.25f * big, top);
                }
            });
            SaveSet(root, "Treads", n, col, hgt, 0.7f, ro);
        }
    }
}