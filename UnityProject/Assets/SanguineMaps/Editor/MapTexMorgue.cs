using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static SanguineMaps.MapTex;

namespace SanguineMaps
{
    /// <summary>
    /// (161) The hospital's textures, made here in code (nothing downloaded), laid out as the downloaded sets so MapKit.Surface takes them. All of it clean:
    /// rolled paint, porcelain floor slabs, sheet vinyl, glazed wall tiles, small hexagons, ceiling panels, light oak, linen, carpet, padding. Made again when Version changes.
    /// </summary>
    public static class MapTexMorgue
    {
        const int Version = 5;

        public static void Make(MapKit kit)
        {
            var root = $"{kit.Src}/Textures";
            Directory.CreateDirectory(root);
            var stamp = $"{root}/made.txt";
            if (File.Exists(stamp) && File.ReadAllText(stamp) == Version.ToString()) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Roller(root); Porcelain(root); Vinyl(root); WallTile(root); HexClean(root); CeilPanel(root); Oak(root); Linen(root); Carpet(root); Padding(root);
            File.WriteAllText(stamp, Version.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"MAP: hospital textures made in {sw.Elapsed.TotalSeconds:F0} s");
        }

        // (177) the gas station's shop: the hospital's wall tiles and ceiling panels, and its own checkered vinyl and pegboard
        const int GasVersion = 2;
        public static void Gas(MapKit kit)
        {
            var root = $"{kit.Src}/Textures"; Directory.CreateDirectory(root); var stamp = $"{root}/made.txt";
            if (File.Exists(stamp) && File.ReadAllText(stamp) == GasVersion.ToString()) return;
            WallTile(root); CeilPanel(root); Checker(root); Pegboard(root);
            File.WriteAllText(stamp, GasVersion.ToString()); AssetDatabase.Refresh();
        }
        // vinyl squares 40 cm across, two colours by turns (2 x 2 = 0.8 m), waxed, scuffed where people walk
        static void Checker(string root) => Fill(root, "Checker", 2048, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
        {
            int i = (int)(u * 2f), j = (int)(v * 2f); bool d = ((i + j) & 1) == 1; float a = Fr(u * 2f) * 0.4f, b = Fr(v * 2f) * 0.4f, e = Mathf.Min(Mathf.Min(a, 0.4f - a), Mathf.Min(b, 0.4f - b)), r1 = H(i, j, 261);
            float marb = Fbm(u * 9f + r1 * 5f, v * 9f + r1 * 3f, 0, 0, 263, 5), fine = Noise(u * 260f, v * 260f, 260, 260, 265), big = Fbm(u * 3f, v * 3f, 3, 3, 267, 4);
            var k = d ? Color.Lerp(new Color(0.055f, 0.155f, 0.165f), new Color(0.12f, 0.26f, 0.27f), Step(0.35f, 0.75f, marb)) : Color.Lerp(new Color(0.80f, 0.765f, 0.68f), new Color(0.90f, 0.87f, 0.80f), Step(0.3f, 0.7f, marb));
            float scuff = Step(0.60f, 0.80f, Noise(u * 40f, v * 7f, 40, 7, 269)) * Step(0.45f, 0.7f, big); k = Color.Lerp(k, new Color(0.42f, 0.40f, 0.36f), scuff * 0.22f + Step(0.5f, 0.85f, big) * 0.12f); k *= 0.96f + 0.08f * fine;
            float seam = 1f - Step(0.0006f, 0.0016f, e); c = Color.Lerp(k, new Color(0.10f, 0.09f, 0.08f), seam * 0.75f); h = -seam * 0.8f + (r1 - 0.5f) * 0.1f + fine * 0.05f; r = 0.16f + 0.16f * Step(0.4f, 0.8f, big) + 0.22f * scuff + 0.35f * seam;
        });
        // pegboard: 5 mm holes every 2.5 cm, 20 x 20 = 0.5 m
        static void Pegboard(string root) => Fill(root, "Pegboard", 1024, 1.2f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float a = Fr(u * 20f) - 0.5f, b = Fr(v * 20f) - 0.5f, d = Mathf.Sqrt(a * a + b * b) * 0.025f, hole = 1f - Step(0.0022f, 0.0030f, d), fine = Noise(u * 200f, v * 200f, 200, 200, 271);
            float k = 0.93f + 0.04f * fine; c = Color.Lerp(new Color(k, k, k), new Color(0.05f, 0.05f, 0.05f), hole); h = -hole * 3f; r = Mathf.Lerp(0.45f + 0.1f * fine, 0.95f, hole);
        });

        static float Fr(float x) => x - Mathf.Floor(x);
        internal delegate void Px(float u, float v, out Color c, out float h, out float r);
        internal static void Fill(string root, string id, int n, float bump, Px f)
        {
            var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n];
            Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { int k = y * n + x; f((x + 0.5f) / n, (y + 0.5f) / n, out col[k], out hgt[k], out ro[k]); col[k].a = 1f; ro[k] = Mathf.Clamp01(ro[k]); } });
            SaveSet(root, id, n, col, hgt, bump, ro);
        }

        // paint put on with a roller: next to no colour of its own, a fine orange peel; 1 m
        static void Roller(string root) => Fill(root, "Roller", 1024, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float p = Noise(u * 190f, v * 190f, 190, 190, 211) * 0.6f + Noise(u * 90f, v * 90f, 90, 90, 213) * 0.4f, big = Fbm(u * 3f, v * 3f, 3, 3, 215, 4);
            float k = Mathf.Lerp(0.955f, 0.985f, big) + (p - 0.5f) * 0.012f; c = new Color(k, k, k); h = p * 0.8f; r = 0.52f + 0.12f * p + 0.06f * big;
        });

        // porcelain slabs 60 cm square, 2 x 2 = 1.2 m: polished, a breath of marbling, hair-thin joints
        static void Porcelain(string root) => Fill(root, "Porcelain", 2048, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int N = 2; int i = (int)(u * N), j = (int)(v * N); float a = Fr(u * N) * 0.6f, b = Fr(v * N) * 0.6f, e = Mathf.Min(Mathf.Min(a, 0.6f - a), Mathf.Min(b, 0.6f - b)), r1 = H(i, j, 221);
            float ox = r1 * 7f, oy = H(i, j, 222) * 7f, m = Fbm(a * 3.2f + ox, b * 3.2f + oy, 0, 0, 223, 5), vein = 1f - Step(0f, 0.035f, Mathf.Abs(Fbm(a * 2.1f + oy, b * 2.1f + ox, 0, 0, 225, 5) - 0.5f)), fine = Noise(u * 300f, v * 300f, 300, 300, 227);
            float k = Mathf.Lerp(0.93f, 0.985f, m) - vein * 0.035f + (fine - 0.5f) * 0.012f; c = new Color(k, k * 0.998f, k * 0.992f);
            float joint = 1f - Step(0.0010f, 0.0020f, e); c = Color.Lerp(c, new Color(0.62f, 0.63f, 0.63f), joint);
            h = -joint * 1.2f + Step(0.001f, 0.004f, e) * 0.5f; r = Mathf.Lerp(0.10f + 0.05f * m, 0.7f, joint);
        });

        // sheet vinyl with a fine fleck, a welded seam every 1.2 m
        static void Vinyl(string root) => Fill(root, "Vinyl", 1024, 0.4f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float s1 = Noise(u * 240f, v * 240f, 240, 240, 231), s2 = Noise(u * 170f, v * 170f, 170, 170, 233), big = Fbm(u * 2f, v * 2f, 2, 2, 235, 4);
            float k = Mathf.Lerp(0.94f, 0.98f, big); c = new Color(k, k, k);
            c = Color.Lerp(c, new Color(0.70f, 0.76f, 0.78f), Step(0.74f, 0.84f, s1) * 0.55f); c = Color.Lerp(c, new Color(1f, 1f, 1f), Step(0.72f, 0.82f, s2) * 0.6f);
            float e = Mathf.Min(u, 1f - u) * 1.2f, seam = 1f - Step(0.0010f, 0.0024f, e); c = Color.Lerp(c, new Color(0.72f, 0.75f, 0.76f), seam * 0.8f); h = -seam * 0.7f + s2 * 0.12f; r = 0.20f + 0.08f * big + 0.05f * s1;
        });

        // glazed tiles 20 x 10 cm laid straight, 6 x 12 = 1.2 m: soft pillowed edges, pale joints
        static void WallTile(string root) => Fill(root, "WallTile", 2048, 0.8f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int NX = 6, NY = 12; int i = (int)(u * NX), j = (int)(v * NY); float a = Fr(u * NX) * 0.2f, b = Fr(v * NY) * 0.1f, e = Mathf.Min(Mathf.Min(a, 0.2f - a), Mathf.Min(b, 0.1f - b)), r1 = H(i, j, 241), r2 = H(i, j, 242);
            float joint = 1f - Step(0.0009f, 0.0018f, e), bevel = Step(0.0012f, 0.006f, e), wav = Fbm(u * 14f, v * 14f, 14, 14, 243, 3);
            float k = Mathf.Lerp(0.935f, 0.985f, r1); c = new Color(k, k, k * 0.997f); c = Color.Lerp(c, new Color(0.72f, 0.74f, 0.74f), joint);
            h = bevel * 1.5f - joint * 1.0f + (r1 - 0.5f) * (a - 0.1f) * 2.4f + (r2 - 0.5f) * (b - 0.05f) * 3f + wav * 0.25f; r = Mathf.Lerp(0.07f + 0.05f * r2, 0.8f, joint);
        });

        // white hexagons 2.5 cm across, 24 to a row = 0.6 m
        static void HexClean(string root) => Fill(root, "HexClean", 1024, 0.8f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int NX = 24, NY = 28; float x = u * NX, y = v * NY, best = 9f, second = 9f; int bi = 0, bj = 0, j0 = Mathf.FloorToInt(y);
            for (int j = j0 - 1; j <= j0 + 1; j++)
            {
                float off = (j & 1) != 0 ? 0.5f : 0f; int i0 = Mathf.FloorToInt(x - off);
                for (int i = i0 - 1; i <= i0 + 1; i++) { float dx = x - (i + off + 0.5f), dy = (y - (j + 0.5f)) * 0.866f, d = Mathf.Sqrt(dx * dx + dy * dy); if (d < best) { second = best; best = d; bi = i; bj = j; } else if (d < second) second = d; }
            }
            bi = ((bi % NX) + NX) % NX; bj = ((bj % NY) + NY) % NY;
            float e = (second - best) * 0.5f, joint = 1f - Step(0.035f, 0.06f, e), r1 = H(bi, bj, 251), k = Mathf.Lerp(0.90f, 0.98f, r1); c = new Color(k, k, k * 0.99f);
            c = Color.Lerp(c, new Color(0.60f, 0.63f, 0.64f), joint); h = Step(0.03f, 0.12f, e) * 1.4f + (r1 - 0.5f) * 0.2f; r = Mathf.Lerp(0.16f + 0.06f * r1, 0.85f, joint);
        });

        // mineral ceiling panels 60 cm in a white grid, 2 x 2 = 1.2 m
        static void CeilPanel(string root) => Fill(root, "CeilPanel", 1024, 0.9f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float a = Fr(u * 2f) * 0.6f, b = Fr(v * 2f) * 0.6f, e = Mathf.Min(Mathf.Min(a, 0.6f - a), Mathf.Min(b, 0.6f - b)), bar = 1f - Step(0.0115f, 0.0125f, e), gap = Step(0.0115f, 0.013f, e) * (1f - Step(0.0145f, 0.018f, e));
            float pin = Step(0.80f, 0.88f, Noise(u * 210f, v * 210f, 210, 210, 261)) * (1f - bar), n = Noise(u * 120f, v * 120f, 120, 120, 263), k = Mathf.Lerp(0.95f, 0.975f, n) - pin * 0.09f;
            c = new Color(k, k, k); c = Color.Lerp(c, new Color(0.97f, 0.97f, 0.97f), bar); c *= 1f - gap * 0.22f; h = bar * 1.2f - pin * 0.7f + n * 0.2f; r = Mathf.Lerp(0.92f, 0.45f, bar);
        });

        // light oak veneer, grain upright, 1.2 m
        static void Oak(string root) => Fill(root, "Oak", 1024, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float warp = Fbm(u * 6f, v * 2f, 6, 2, 271, 3), rings = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (u * 46f + warp * 5f)), broad = Fbm(u * 8f, v * 2f, 8, 2, 273, 3), fine = Noise(u * 420f, v * 9f, 420, 9, 275), g = Mathf.Lerp(rings, broad, 0.6f);
            c = Color.Lerp(new Color(0.60f, 0.45f, 0.30f), new Color(0.79f, 0.64f, 0.46f), g * 0.6f + fine * 0.4f); h = fine * 0.2f; r = 0.40f + 0.10f * fine;
        });

        // linen, washed: a fine weave, soft creases; 1 m
        static void Linen(string root) => Fill(root, "Linen", 1024, 0.9f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float w = Mathf.Sin(u * 2f * Mathf.PI * 200f) * Mathf.Sin(v * 2f * Mathf.PI * 200f), slub = Noise(u * 8f, v * 300f, 8, 300, 181) * 0.5f + Noise(u * 300f, v * 8f, 300, 8, 183) * 0.5f;
            float cr = Mathf.Abs(Fbm(u * 4f, v * 5f, 4, 5, 185, 4) - 0.5f) * 2f, k = 0.93f + 0.045f * slub + 0.015f * w; c = new Color(k, k, k); h = w * 0.10f + slub * 0.35f - (1f - Step(0f, 0.10f, cr)) * 2.0f; r = 0.92f;
        });

        // short pile, plain, tinted by the material; 0.6 m
        static void Carpet(string root) => Fill(root, "Carpet", 1024, 0.7f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float tuft = Noise(u * 220f, v * 220f, 220, 220, 171), t2 = Noise(u * 90f, v * 90f, 90, 90, 173), wear = Fbm(u * 3f, v * 3f, 3, 3, 175, 4), k = Mathf.Lerp(0.62f, 0.98f, tuft * 0.6f + t2 * 0.4f) * Mathf.Lerp(0.94f, 1.04f, wear);
            c = new Color(k, k, k); h = tuft * 1.6f + t2 * 0.8f; r = 0.96f;
        });

        // quilted padding, squares 40 cm with a button at each corner, 2 x 2 = 0.8 m
        static void Padding(string root) => Fill(root, "Padding", 1024, 2.4f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float a = Fr(u * 2f), b = Fr(v * 2f), e = Mathf.Min(Mathf.Min(a, 1f - a), Mathf.Min(b, 1f - b)), px = Mathf.Sin(a * Mathf.PI), py = Mathf.Sin(b * Mathf.PI), puff = Mathf.Pow(Mathf.Max(px * py, 0f), 0.42f);
            float ca = Mathf.Min(a, 1f - a) * 0.4f, cb = Mathf.Min(b, 1f - b) * 0.4f, dd = Mathf.Sqrt(ca * ca + cb * cb), button = 1f - Step(0.011f, 0.014f, dd), crease = Fbm(u * 10f, v * 10f, 10, 10, 281, 3), pull = Mathf.Sin(Mathf.Atan2(ca, cb + 1e-4f) * 14f) * Mathf.Exp(-dd * 22f);
            float seam = 1f - Step(0.002f, 0.008f, e), k = Mathf.Lerp(0.90f, 0.97f, crease) - seam * 0.16f; c = new Color(k, k * 0.995f, k * 0.97f); c = Color.Lerp(c, new Color(0.80f, 0.80f, 0.78f), button);
            h = puff * 15f + pull * 1.0f + crease * 0.8f + button * 3.5f; r = 0.42f + 0.1f * crease;
        });
    }
}