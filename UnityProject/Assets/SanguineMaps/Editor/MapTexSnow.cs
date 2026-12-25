using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static SanguineMaps.MapTex;
using static SanguineMaps.MapTexMorgue;

namespace SanguineMaps
{
    /// <summary>
    /// (178) The ski town's textures, made here in code (nothing downloaded), laid out as the downloaded sets so MapKit.Surface takes them: snow, logs, floor boards,
    /// painted boards, rubble masonry, pond ice, knitted and tartan cloth, wrapping papers, a fir branch. Made again when Version changes.
    /// </summary>
    public static class MapTexSnow
    {
        const int Version = 4;

        public static void Make(MapKit kit)
        {
            var root = $"{kit.Src}/Textures"; Directory.CreateDirectory(root); var stamp = $"{root}/made.txt";
            if (File.Exists(stamp) && File.ReadAllText(stamp) == Version.ToString()) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            SnowT(root); Log(root); Floor(root); BoardsV(root); Stone(root); Ice(root); Knit(root); Plaid(root); Wraps(root); Fir(root); Rug(root);
            File.WriteAllText(stamp, Version.ToString()); AssetDatabase.Refresh();
            Debug.Log($"MAP: ski town textures made in {sw.Elapsed.TotalSeconds:F0} s");
        }

        static float Fr(float x) => x - Mathf.Floor(x);
        static Color C(float r, float g, float b) => new(r, g, b);

        // fallen snow: next to white, soft hollows, a fine grain; 1.6 m
        static void SnowT(string root) => Fill(root, "Snow", 1024, 1.0f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float big = Fbm(u * 5f, v * 5f, 5, 5, 311, 4), mid = Fbm(u * 26f, v * 26f, 26, 26, 313, 3), fine = Noise(u * 250f, v * 250f, 250, 250, 315);
            float k = Mathf.Lerp(0.93f, 1f, big * 0.6f + mid * 0.4f) - (fine > 0.8f ? 0.02f : 0f); c = new Color(k * 0.985f, k * 0.993f, k); h = big * 7f + mid * 2.2f + fine * 0.5f; r = 0.80f + 0.12f * fine;
        });

        // a peeled, oiled log: grain along u, long drying cracks, knots; u 1.2 m
        static void Log(string root) => Fill(root, "Log", 1024, 0.9f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float warp = Fbm(u * 3f, v * 5f, 3, 5, 321, 3), g = Noise(u * 7f, v * 150f + warp * 6f, 7, 0, 323), g2 = Noise(u * 16f, v * 330f, 16, 330, 325), broad = Fbm(u * 2f, v * 7f, 2, 7, 327, 3);
            float crack = 0f; for (int i = 0; i < 5; i++) { float cv = H(i, 3, 329), cu = H(i, 5, 329), len = 0.12f + 0.25f * H(i, 7, 329), du = Mathf.Abs(Fr(u - cu + 0.5f) - 0.5f), dv = Mathf.Abs(Fr(v - cv - 0.012f * Mathf.Sin(u * 18.85f + i) + 0.5f) - 0.5f); if (du < len) crack = Mathf.Max(crack, (1f - Step(0f, 0.0045f * (1f - du / len) + 0.0004f, dv))); }
            float knot = 0f, ring = 0f; for (int i = 0; i < 4; i++) { float du = (Fr(u - H(i, 11, 331) + 0.5f) - 0.5f) * 1.2f, dv = (Fr(v - H(i, 13, 331) + 0.5f) - 0.5f) * 1.2f * 0.8f, d = Mathf.Sqrt(du * du * 0.6f + dv * dv); knot = Mathf.Max(knot, 1f - Step(0.010f, 0.022f, d)); ring = Mathf.Max(ring, (1f - Step(0.02f, 0.06f, d)) * (0.5f + 0.5f * Mathf.Sin(d * 700f))); }
            c = Color.Lerp(C(0.46f, 0.27f, 0.135f), C(0.70f, 0.47f, 0.26f), Mathf.Clamp01(g * 0.5f + g2 * 0.25f + broad * 0.35f)); c = Color.Lerp(c, C(0.33f, 0.17f, 0.08f), ring * 0.35f); c = Color.Lerp(c, C(0.22f, 0.11f, 0.05f), knot * 0.85f); c = Color.Lerp(c, C(0.10f, 0.055f, 0.03f), crack * 0.9f);
            h = g * 0.7f + g2 * 0.3f - crack * 5f - knot * 0.6f; r = 0.46f + 0.18f * g2 + 0.3f * crack;
        });

        // floor boards along u, 1/7 m wide (as the soak zones' seams), 10 across = 10/7 m
        static void Floor(string root) => Fill(root, "Floor", 2048, 0.8f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int N = 10; int j = (int)(v * N); float b = Fr(v * N) / 7f, e = Mathf.Min(b, 1f / 7f - b), off = H(j, 1, 341), end = Mathf.Abs(Fr(u + off + 0.5f) - 0.5f) * 10f / 7f, r1 = H(j, (int)(u + off), 343);
            float warp = Fbm(u * 4f, v * 20f, 4, 20, 345, 3), g = Noise(u * 9f + r1 * 40f, v * 220f + warp * 7f, 0, 0, 347), g2 = Noise(u * 24f, v * 520f, 24, 520, 349), wear = Fbm(u * 3f, v * 3f, 3, 3, 351, 4);
            c = Color.Lerp(C(0.36f, 0.205f, 0.105f), C(0.60f, 0.385f, 0.215f), Mathf.Clamp01(g * 0.45f + g2 * 0.2f + r1 * 0.45f)); c = Color.Lerp(c, c * 1.18f, Step(0.5f, 0.8f, wear) * 0.5f);
            float seam = 1f - Step(0.0008f, 0.0022f, Mathf.Min(e, end)); c = Color.Lerp(c, C(0.07f, 0.04f, 0.022f), seam * 0.9f); h = Step(0.0006f, 0.004f, Mathf.Min(e, end)) * 1.6f + g * 0.25f + (r1 - 0.5f) * 0.5f; r = 0.30f + 0.14f * g + 0.10f * Step(0.5f, 0.8f, wear) + 0.4f * seam;
        });

        // upright boards 14 cm wide, painted (tinted by the material), 8 across = 1.12 m
        static void BoardsV(string root) => Fill(root, "BoardsV", 1024, 1.0f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int N = 8; int i = (int)(u * N); float a = Fr(u * N) * 0.14f, e = Mathf.Min(a, 0.14f - a), r1 = H(i, 2, 361), g = Noise(u * 260f, v * 9f + r1 * 30f, 260, 0, 363), wear = Fbm(u * 4f, v * 4f, 4, 4, 365, 4), seam = 1f - Step(0.0025f, 0.0055f, e);
            float k = 0.90f + 0.07f * r1 + 0.05f * (g - 0.5f); c = new Color(k, k, k); c = Color.Lerp(c, C(0.62f, 0.56f, 0.48f), Step(0.72f, 0.9f, g) * Step(0.55f, 0.8f, wear) * 0.55f); c = Color.Lerp(c, C(0.10f, 0.09f, 0.08f), seam * 0.85f);
            h = -seam * 5f + g * 0.5f + (r1 - 0.5f) * 0.8f; r = 0.55f + 0.12f * g + 0.3f * seam;
        });

        // rubble masonry: rounded field stones 20-40 cm in pale mortar; 2 m
        static void Stone(string root) => Fill(root, "Stone", 2048, 2.2f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int NX = 6, NY = 9; float wx = (Fbm(u * 9f, v * 9f, 9, 9, 371, 3) - 0.5f) * 0.35f, wy = (Fbm(u * 9f, v * 9f, 9, 9, 373, 3) - 0.5f) * 0.35f, x = u * NX + wx, y = v * NY + wy, best = 9f, second = 9f; int bi = 0, bj = 0; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            for (int j = y0 - 1; j <= y0 + 1; j++) for (int i = x0 - 1; i <= x0 + 1; i++)
            {
                int wi = ((i % NX) + NX) % NX, wj = ((j % NY) + NY) % NY; float dx = x - (i + 0.18f + 0.64f * H(wi, wj, 375)), dy = (y - (j + 0.18f + 0.64f * H(wi, wj, 377))) * 0.8f, d = Mathf.Sqrt(dx * dx + dy * dy); if (d < best) { second = best; best = d; bi = wi; bj = wj; } else if (d < second) second = d;
            }
            float e = (second - best) * 0.5f, mortar = 1f - Step(0.035f, 0.075f, e), r1 = H(bi, bj, 379), r2 = H(bi, bj, 381), sp = Fbm(u * 40f, v * 40f, 40, 40, 383, 4), fine = Noise(u * 300f, v * 300f, 300, 300, 385);
            var s = Color.Lerp(C(0.30f, 0.29f, 0.29f), C(0.56f, 0.52f, 0.47f), r1); s = Color.Lerp(s, C(0.50f, 0.40f, 0.31f), Step(0.72f, 0.95f, r2) * 0.8f); s *= 0.76f + 0.48f * sp; c = Color.Lerp(s, C(0.60f, 0.57f, 0.52f) * (0.85f + 0.2f * fine), mortar);
            h = Mathf.Sqrt(Mathf.Clamp01(e * 3.2f)) * 11f + sp * 2.2f - mortar * 1.5f + (r2 - 0.5f) * 3f; r = Mathf.Lerp(0.72f + 0.15f * sp, 0.95f, mortar);
        });

        // pond ice: milky blue-green, long white cracks, skate marks, frost; 4 m
        static void Ice(string root) => Fill(root, "Ice", 2048, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float w1 = Fbm(u * 4f, v * 4f, 4, 4, 391, 5), w2 = Fbm(u * 6f, v * 6f, 6, 6, 393, 5), big = Fbm(u * 3f, v * 3f, 3, 3, 395, 4), fine = Noise(u * 380f, v * 380f, 380, 380, 397);
            float cr = Mathf.Max(1f - Step(0f, 0.010f, Mathf.Abs(w1 - 0.5f)), (1f - Step(0f, 0.006f, Mathf.Abs(w2 - 0.46f))) * 0.7f), haze = (1f - Step(0f, 0.09f, Mathf.Abs(w1 - 0.5f))) * 0.35f;
            float sk = 0f; for (int i = 0; i < 26; i++) { float a = H(i, 1, 399) * 6.283f, px = H(i, 2, 399), py = H(i, 3, 399), R0 = 0.18f + 0.35f * H(i, 4, 399), dx = Fr(u - px + 0.5f) - 0.5f, dy = Fr(v - py + 0.5f) - 0.5f, d = Mathf.Sqrt(dx * dx + dy * dy), an = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(dy, dx) * 57.3f, a * 57.3f)); if (d < 0.49f && an < 50f) sk = Mathf.Max(sk, (1f - Step(0.0004f, 0.0012f, Mathf.Abs(d - R0))) * (1f - an / 50f)); }
            c = Color.Lerp(C(0.30f, 0.45f, 0.52f), C(0.55f, 0.70f, 0.76f), big); float white = Mathf.Clamp01(cr * 0.75f + haze + sk * 0.6f + Step(0.6f, 0.85f, big) * 0.35f); c = Color.Lerp(c, C(0.90f, 0.95f, 0.98f), white); h = -cr * 0.8f - sk * 0.7f + fine * 0.1f; r = 0.07f + 0.35f * white + 0.05f * fine;
        });

        // red knit with a row of white pattern; 0.6 m
        static void Knit(string root) => Fill(root, "Knit", 1024, 1.4f, (float u, float v, out Color c, out float h, out float r) =>
        {
            const int N = 60; int i = (int)(u * N), j = (int)(v * N); float a = Fr(u * N), b = Fr(v * N + Mathf.Abs(a - 0.5f) * 1.1f), st = Mathf.Sin(b * Mathf.PI) * Mathf.Clamp01(Mathf.Sin(a * 2f * Mathf.PI) * 0.5f + 0.75f); int jj = (int)(v * N + Mathf.Abs(a - 0.5f) * 1.1f) % N, m = jj % 30, x = i % 12, dx = Math.Abs(x - 6);
            bool w = m == 2 || m == 14 || m >= 4 && m <= 12 && (dx == Math.Abs(m - 8) || dx == 0 && m != 8 || m == 8 && dx < 5 && dx > 0) || m == 20 && x % 2 == 0 || m == 24 && x % 4 == 0; float n = Noise(u * 300f, v * 300f, 300, 300, 401), k = 0.72f + 0.34f * st + (n - 0.5f) * 0.12f;
            c = (w ? C(0.90f, 0.87f, 0.80f) : C(0.56f, 0.055f, 0.06f)) * k; h = st * 3f + n * 0.5f; r = 0.95f;
        });
        // tartan: red, dark green, navy, a yellow thread; 0.4 m
        static void Plaid(string root) => Fill(root, "Plaid", 1024, 0.7f, (float u, float v, out Color c, out float h, out float r) =>
        {
            Color S(float t) { t = Fr(t) * 16f; return t < 5.2f ? C(0.60f, 0.05f, 0.05f) : t < 6.0f ? C(0.08f, 0.09f, 0.16f) : t < 8.6f ? C(0.07f, 0.20f, 0.12f) : t < 9.4f ? C(0.08f, 0.09f, 0.16f) : t < 12.2f ? C(0.60f, 0.05f, 0.05f) : t < 12.6f ? C(0.85f, 0.68f, 0.18f) : C(0.60f, 0.05f, 0.05f); }
            bool tw = (((int)(u * 256f) + (int)(v * 256f)) & 3) < 2; float n = Noise(u * 200f, v * 200f, 200, 200, 411); c = Color.Lerp(S(u), S(v), tw ? 0.32f : 0.68f) * (0.86f + 0.2f * n); h = (tw ? 0.5f : 0f) + n * 0.6f; r = 0.93f;
        });
        // a woven rug: warm reds and creams, bands and diamonds; 2 m
        static void Rug(string root) => Fill(root, "Rug", 1024, 0.9f, (float u, float v, out Color c, out float h, out float r) =>
        {
            float x = Mathf.Abs(Fr(u * 4f) - 0.5f) * 2f, y = Mathf.Abs(Fr(v * 4f) - 0.5f) * 2f, d = x + y, tuft = Noise(u * 256f, v * 256f, 256, 256, 421), wear = Fbm(u * 3f, v * 3f, 3, 3, 423, 4); d = Mathf.Floor(d * 9f) / 9f;
            c = d < 0.24f ? C(0.78f, 0.62f, 0.34f) : d < 0.46f ? C(0.42f, 0.05f, 0.05f) : d < 0.68f ? C(0.80f, 0.72f, 0.58f) : d < 1.2f ? C(0.46f, 0.07f, 0.06f) : d < 1.45f ? C(0.10f, 0.13f, 0.20f) : C(0.60f, 0.12f, 0.09f); c *= Mathf.Lerp(0.72f, 1.05f, tuft) * Mathf.Lerp(0.9f, 1.05f, wear); h = tuft * 1.8f; r = 0.96f;
        });

        // wrapping papers, 0.5 m: 0 red with gold stars, 1 green and white stripes, 2 blue with snowflakes, 3 brown paper with red dots
        static void Wraps(string root)
        {
            for (int w = 0; w < 4; w++)
            {
                int kind = w; Fill(root, "Wrap" + w, 512, 0.5f, (float u, float v, out Color c, out float h, out float r) =>
                {
                    float crease = Mathf.Abs(Fbm(u * 5f, v * 5f, 5, 5, 431 + kind, 4) - 0.5f), n = Noise(u * 128f, v * 128f, 128, 128, 433); float a = Fr(u * 4f + (((int)(v * 4f) & 1) == 1 ? 0.5f : 0f)) - 0.5f, b = Fr(v * 4f) - 0.5f, d = Mathf.Sqrt(a * a + b * b), an = Mathf.Atan2(b, a);
                    if (kind == 0) { bool st = d < 0.13f + 0.09f * Mathf.Cos(an * 5f); c = st ? C(0.86f, 0.66f, 0.22f) : C(0.66f, 0.05f, 0.06f); r = st ? 0.25f : 0.32f; }
                    else if (kind == 1) { bool st = Fr((u + v) * 5f) < 0.5f; c = st ? C(0.05f, 0.33f, 0.15f) : C(0.92f, 0.90f, 0.85f); r = 0.30f; }
                    else if (kind == 2) { float f = Mathf.Abs(Mathf.Sin(an * 3f)) * d; bool fl = d < 0.30f && (f < 0.022f || Mathf.Abs(d - 0.18f) < 0.02f && Mathf.Abs(Mathf.Sin(an * 3f)) < 0.35f); c = fl ? C(0.93f, 0.95f, 0.98f) : C(0.09f, 0.20f, 0.45f); r = 0.34f; }
                    else { c = d < 0.11f ? C(0.70f, 0.08f, 0.07f) : C(0.58f, 0.42f, 0.26f) * (0.9f + 0.2f * n); r = 0.7f; }
                    h = -(1f - Step(0f, 0.03f, crease)) * 1.5f + n * 0.05f;
                });
            }
        }

        // a fir branch seen from above, its foot at v 0: twigs to both sides, needles, snow lying on it
        static void Fir(string root)
        {
            const int n = 1024; var col = new Color[n * n]; var hgt = new float[n * n]; var ro = new float[n * n]; var op = new float[n * n]; var rng = new System.Random(77);
            for (int i = 0; i < n * n; i++) { col[i] = C(0.055f, 0.105f, 0.06f); ro[i] = 0.8f; }
            void Dab(float x, float y, float rad, Color c, float hh, bool solid = true) { int x0 = Mathf.Max(0, (int)(x - rad)), x1 = Mathf.Min(n - 1, (int)(x + rad) + 1), y0 = Mathf.Max(0, (int)(y - rad)), y1 = Mathf.Min(n - 1, (int)(y + rad) + 1); for (int yy = y0; yy <= y1; yy++) for (int xx = x0; xx <= x1; xx++) { float dx = xx - x, dy = yy - y; if (dx * dx + dy * dy > rad * rad) continue; int k = yy * n + xx; if (!solid && op[k] < 0.5f) continue; col[k] = c; op[k] = 1f; hgt[k] = hh; } }
            void Ln(float ax, float ay, float bx, float by, float ra, float rb, Color c, float hh) { float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)); int st = Mathf.Max(1, (int)(len / 1.2f)); for (int i = 0; i <= st; i++) { float t = i / (float)st; Dab(Mathf.Lerp(ax, bx, t), Mathf.Lerp(ay, by, t), Mathf.Lerp(ra, rb, t), c, hh); } }
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            void Twig(float x, float y, float dx, float dy, float len, float rad)
            {
                Ln(x, y, x + dx * len, y + dy * len, rad, rad * 0.4f, C(0.17f, 0.11f, 0.07f), 0f); int m = (int)(len / 3.4f);
                for (int i = 0; i < m; i++) { float t = i / (float)m, px = x + dx * len * t, py = y + dy * len * t, nl = R(24f, 36f) * (1f - 0.45f * t); foreach (var s in new[] { -1f, 1f }) { float a = s * R(0.75f, 1.05f), qx = dx * Mathf.Cos(a) - dy * Mathf.Sin(a), qy = dx * Mathf.Sin(a) + dy * Mathf.Cos(a); float g = R(0.6f, 1.35f); Ln(px, py, px + qx * nl, py + qy * nl, 1.7f, 0.9f, C(0.050f * g, 0.120f * g, 0.062f * g), 1f); } }
            }
            const float cx = n / 2f; Twig(cx, 4f, 0f, 1f, n - 60f, 6f);
            for (int i = 0; i < 17; i++) { float t = i / 17f, y = 40f + t * (n - 170f), len = Mathf.Lerp(430f, 60f, t * t * 0.4f + t * 0.6f) * R(0.86f, 1.05f); foreach (var s in new[] { -1f, 1f }) { float a = 0.98f - 0.35f * t; Twig(cx, y + (s > 0 ? 18f : 0f), s * Mathf.Sin(a), Mathf.Cos(a), Mathf.Min(len, (cx - 34f) / Mathf.Sin(a)), 3.4f); } }
            // snow in clumps along the twigs, only where there is branch
            // (179: by day the round dabs looked like camouflage: now pads with broken edges, thick along the branches, needles showing through where they thin out)
            var near = new float[n * n]; Parallel.For(0, n, y => { float s = 0; for (int x = 0; x < n; x++) { s = s * 0.86f + op[y * n + x] * 0.14f; near[y * n + x] = s; } s = 0; for (int x = n - 1; x >= 0; x--) { s = s * 0.86f + op[y * n + x] * 0.14f; near[y * n + x] = (near[y * n + x] + s) * 0.5f; } });
            var opN = (float[])op.Clone(); Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { int k = y * n + x; float cv = MapTex.Fbm(x / 74f + 9f, y / 52f + 9f, 0, 0, 841, 4) * 0.66f + MapTex.Fbm(x / 15f + 5f, y / 15f + 5f, 0, 0, 843, 3) * 0.34f + 0.10f * near[k] - 0.05f * Mathf.Abs(x - cx) / cx; float s = MapTex.Step(0.485f, 0.60f, cv); if (s > 0.55f && near[k] > 0.30f) opN[k] = 1f; if (opN[k] < 0.5f) continue; var c = new Color(0.78f, 0.84f, 0.93f) * (0.88f + 0.22f * MapTex.Noise(x / 7f, y / 7f, 0, 0, 845)); col[k] = Color.Lerp(col[k], c, s); hgt[k] = Mathf.Lerp(hgt[k], 2.2f + cv * 2f, s); } }); op = opN;
            SaveSet(root, "Fir", n, col, hgt, 1.2f, ro, op);
        }
    }
}
