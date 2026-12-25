using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (161) the hospital's furniture (Morgue.cs: the building; MorgueRooms.cs: what stands where)
    public static partial class Morgue
    {        /// <summary>Somebody lying on his back under a sheet (or in a bag: drop 0): head at -z, `len` long, the sheet `half` wide each side of the middle at the top, hanging `drop` over the edges.</summary>
        static void Shroud(MB mb, Material m, Vector3 at, float yaw, float half, float len, float drop, float size = 1f)
        {
            const int N = 52, M = 34; float tile = K.TileOf(m); int o = mb.V.Count, seed = rng.Next(1, 9999);
            // along him: (place 0..1, how high, how wide each side)
            var body = new (float t, float h, float w)[] { (0.0f, 0.03f, 0.05f), (0.05f, 0.17f, 0.075f), (0.10f, 0.205f, 0.085f), (0.155f, 0.10f, 0.08f), (0.20f, 0.17f, 0.19f), (0.30f, 0.225f, 0.205f), (0.42f, 0.185f, 0.18f), (0.52f, 0.175f, 0.19f), (0.62f, 0.15f, 0.17f), (0.72f, 0.125f, 0.14f), (0.84f, 0.10f, 0.12f), (0.92f, 0.13f, 0.11f), (0.955f, 0.235f, 0.10f), (0.985f, 0.10f, 0.09f), (1f, 0.02f, 0.06f) };
            (float h, float w) At(float t) { int i = 1; while (i < body.Length - 1 && body[i].t < t) i++; float k = Mathf.Clamp01((t - body[i - 1].t) / (body[i].t - body[i - 1].t)); k = k * k * (3 - 2 * k); return (Mathf.Lerp(body[i - 1].h, body[i].h, k), Mathf.Lerp(body[i - 1].w, body[i].w, k)); }
            float wide = half + drop; var p = new Vector3[N + 1, M + 1];
            for (int i = 0; i <= N; i++)
                for (int j = 0; j <= M; j++)
                {
                    float t = i / (float)N, s = (j / (float)M * 2f - 1f) * wide, a = Mathf.Abs(s), x = Mathf.Min(a, half), hang = Mathf.Max(0f, a - half);
                    var (h, w) = At(Mathf.Clamp01((t - 0.04f) / 0.92f)); h *= size; w *= size;
                    // the sheet spans from the body's top out to the table in a slack slope
                    float y = h * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x - w * 0.45f) / (w * 0.75f + 0.03f)))) + 0.012f;
                    float fold = (MapTex.Fbm(t * 9f + seed, s * 7f, 0, 0, seed, 3) - 0.5f), pleat = Mathf.Sin(t * len * 26f + MapTex.Noise(t * 5f, 0.5f, 0, 0, seed) * 5f);
                    y += fold * 0.028f * Mathf.Clamp01(y * 14f); float outw = hang > 0f ? 0.012f + pleat * 0.016f * Mathf.Clamp01(hang * 8f) : 0f;
                    p[i, j] = V(Mathf.Sign(s) * (x + outw), y - hang * (0.97f + 0.06f * fold), (t - 0.5f) * len);
                }
            var q = Quaternion.Euler(0, yaw, 0); var tr = mb.Sub(m);
            for (int i = 0; i <= N; i++)
                for (int j = 0; j <= M; j++)
                {
                    var n = Vector3.Cross(p[Mathf.Min(i + 1, N), j] - p[Mathf.Max(i - 1, 0), j], p[i, Mathf.Min(j + 1, M)] - p[i, Mathf.Max(j - 1, 0)]).normalized;
                    mb.V.Add(q * p[i, j] + at); mb.N.Add(q * n); mb.U.Add(V2((j / (float)M) * 2f * wide / tile, i / (float)N * len / tile));
                }
            for (int i = 0; i < N; i++) for (int j = 0; j < M; j++) { int a = o + i * (M + 1) + j, b = a + M + 1; tr.Add(a); tr.Add(b); tr.Add(a + 1); tr.Add(a + 1); tr.Add(b); tr.Add(b + 1); }
        }

        static int gurneys, beds;
        /// <summary>A trolley (its length along z before turning): load 0 empty, 1 a sheet over somebody, 2 a body bag.</summary>
        static void Gurney(Transform g, Vector3 at, float yaw, int load)
        {
            var mb = new MB(K); const float L = 1.0f, W = 0.33f, H = 0.80f;
            foreach (var s in new[] { -1f, 1f })
            {
                mb.Tube(chrome, new[] { V(s * W, H, -L), V(s * W, H, L) }, 0.016f, 8); mb.Tube(chrome, new[] { V(-W, H, s * L), V(W, H, s * L) }, 0.016f, 8);
                mb.Tube(chrome, new[] { V(s * W * 0.9f, H, -0.72f), V(s * W * 0.9f, 0.18f, 0.62f) }, 0.014f, 7); mb.Tube(chrome, new[] { V(s * W * 0.82f, H, 0.72f), V(s * W * 0.82f, 0.18f, -0.62f) }, 0.014f, 7);
                mb.Tube(chrome, new[] { V(s * W * 0.9f, 0.18f, -0.78f), V(s * W * 0.9f, 0.18f, 0.78f) }, 0.015f, 7);
                foreach (var z in new[] { -0.74f, 0.74f }) { mb.Tube(steelDark, new[] { V(s * W * 0.9f, 0.19f, z), V(s * W * 0.9f, 0.09f, z + 0.03f) }, 0.012f, 6); Drum(mb, rubber, V(s * W * 0.9f - 0.018f, 0.075f, z + 0.03f), V(s * W * 0.9f + 0.018f, 0.075f, z + 0.03f), 0.075f, 16, steelDark); }
                mb.Tube(chrome, new[] { V(-W * 0.9f, 0.18f, s * 0.7f), V(W * 0.9f, 0.18f, s * 0.7f) }, 0.013f, 7);
            }
            mb.Box(V(-W + 0.01f, H - 0.01f, -L + 0.02f), V(W - 0.01f, H + 0.005f, L - 0.02f), stain);
            if (load != 2) mb.Box(V(-W + 0.03f, H + 0.005f, -L + 0.04f), V(W - 0.03f, H + 0.07f, L - 0.04f), load == 0 ? black : linen);
            Place(mb, 0, at, yaw);
            var top = at + V(0, H + (load == 2 ? 0.006f : 0.072f), 0);
            if (load == 1) Shroud(mb, linen, top, yaw, W, 1.98f, 0.26f, 1f);
            if (load == 2) { Shroud(mb, bag, top, yaw, W - 0.02f, 1.94f, 0f, 1.08f); }
            K.Put($"Gurney {gurneys++}", mb, at + V(0, 0.5f, 0), g, MapKit.Col.Mesh, 0.7f);
        }

        // a cupboard under a worktop along x (z1 = the wall behind it when back > 0), doors, a top, a splash-back
        static void Counter(MB mb, float x0, float x1, float zWall, float dir, float depth, Material body, Material top, float h = 0.9f)
        {
            float zf = zWall + dir * depth; void B(float xa, float xb, float y0, float y1, float za, float zb, Material m) => mb.Box(V(xa, y0, Mathf.Min(za, zb)), V(xb, y1, Mathf.Max(za, zb)), m);
            B(x0, x1, 0.1f, h - 0.04f, zWall, zf - dir * 0.03f, body); B(x0 + 0.03f, x1 - 0.03f, 0f, 0.1f, zWall, zf - dir * 0.08f, black); B(x0 - 0.01f, x1 + 0.01f, h - 0.04f, h, zWall, zf, top); B(x0, x1, h, h + 0.12f, zWall, zWall + dir * 0.02f, top);
            int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 0.55f)); float w = (x1 - x0) / n;
            for (int i = 0; i < n; i++) { float a = x0 + i * w; B(a + 0.008f, a + w - 0.008f, 0.13f, h - 0.07f, zf - dir * 0.03f, zf - dir * 0.012f, body); B(i % 2 == 0 ? a + w - 0.06f : a + 0.04f, i % 2 == 0 ? a + w - 0.04f : a + 0.06f, h - 0.3f, h - 0.14f, zf - dir * 0.012f, zf + dir * 0.012f, chrome); }
        }
        // a basin let into a worktop at (x, y, z): drawn as a dark-sided tray standing just proud of it, a tall tap behind
        static void Sink(MB mb, float x, float y, float z, float dir, float w = 0.5f, float d = 0.38f)
        {
            float t = 0.02f, hh = 0.035f; mb.Box(V(x - w / 2, y, z - d / 2), V(x + w / 2, y + 0.006f, z + d / 2), steelDark);
            mb.Box(V(x - w / 2, y, z - d / 2), V(x - w / 2 + t, y + hh, z + d / 2), brushed); mb.Box(V(x + w / 2 - t, y, z - d / 2), V(x + w / 2, y + hh, z + d / 2), brushed); mb.Box(V(x - w / 2 + t, y, z - d / 2), V(x + w / 2 - t, y + hh, z - d / 2 + t), brushed); mb.Box(V(x - w / 2 + t, y, z + d / 2 - t), V(x + w / 2 - t, y + hh, z + d / 2), brushed);
            CapDisc(mb, dark, V(x, y + 0.008f, z), Vector3.up, 0.028f, 14); float b = z - dir * (d / 2 + 0.04f);
            mb.Tube(chrome, new[] { V(x, y, b), V(x, y + 0.34f, b), V(x, y + 0.40f, b + dir * 0.05f), V(x, y + 0.40f, b + dir * 0.17f), V(x, y + 0.35f, b + dir * 0.20f) }, 0.012f, 8); foreach (var s in new[] { -0.1f, 0.1f }) { mb.Cyl(chrome, V(x + s, y, b), 0.012f, 0.06f, 8); mb.Tube(chrome, new[] { V(x + s, y + 0.06f, b), V(x + s * 1.2f, y + 0.07f, b + dir * 0.12f) }, 0.008f, 6); }
        }
        // a bottle or jar with a lid (and a label from the jars picture, 0..7; -1 none, facing `face`)
        static void Jar(MB mb, Vector3 at, float r, float h, Material m, int lab, Vector3 face)
        {
            Lathe(mb, m, at, new[] { (r * 0.94f, 0.002f), (r, 0.012f), (r, h * 0.82f), (r * 0.74f, h * 0.93f), (r * 0.74f, h) }, 14); mb.Cyl(lab >= 0 ? steelDark : black, at + V(0, h - 0.002f, 0), r * 0.8f, 0.018f, 14, true, true);
            if (lab < 0) return; var rt = Vector3.Cross(Vector3.up, -face).normalized * (r * 0.72f); var c = at + face * (r + 0.0015f) + V(0, h * 0.42f, 0); var u = V(0, r * 0.38f, 0); float u0 = lab % 4 * 0.25f, v0 = lab < 4 ? 0.5f : 0f;
            mb.Picture(jars, c - rt - u, c - rt + u, c + rt + u, c + rt - u, u0, v0, u0 + 0.25f, v0 + 0.5f);
        }
        // shelving against a wall: uprights and boards along z (or x), full of whatever `fill` puts on (place along it, height, depth middle)
        static void Shelves(MB mb, bool alongX, float wall, float dir, float s0, float s1, float depth, float[] ys, Material m, Action<float, float, float, int> fill)
        {
            float a = wall, b = wall + dir * depth, lo = Mathf.Min(a, b), hi = Mathf.Max(a, b), top = ys[^1] + 0.35f;
            void B(float p, float q, float y0, float y1, float c, float e, Material mm) { if (alongX) mb.Box(V(p, y0, c), V(q, y1, e), mm); else mb.Box(V(c, y0, p), V(e, y1, q), mm); }
            foreach (var s in new[] { s0, s1 - 0.03f }) foreach (var c in new[] { lo, hi - 0.03f }) B(s, s + 0.03f, 0f, top, c, c + 0.03f, m);
            for (int k = 0; k < ys.Length; k++) { B(s0 + 0.002f, s1 - 0.002f, ys[k] - 0.022f, ys[k], lo + 0.002f, hi - 0.002f, m); if (fill == null) continue; float s = s0 + 0.12f; while (s < s1 - 0.12f) { fill(s, ys[k], (lo + hi) / 2, k); s += R(0.15f, 0.24f); } }
        }
        /// <summary>A coffin with shouldered sides, its length along z (head at -z), standing on `at`: lid 0 off (its lining to be seen), 1 on.</summary>
        static void Coffin(MB mb, Vector3 at, float yaw, Material m, int lid, float h = 0.36f)
        {
            int o = mb.V.Count; var pl = new[] { V2(-0.20f, -0.99f), V2(-0.335f, -0.52f), V2(-0.19f, 0.99f), V2(0.19f, 0.99f), V2(0.335f, -0.52f), V2(0.20f, -0.99f) }; float t = K.TileOf(m);
            void Ring(float y0, float y1, float g0, float g1, Material mm, bool inwards)
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector2 a = pl[i], b = pl[(i + 1) % 6]; Vector3 P(Vector2 v, float y, float gr) => V(v.x * (1f + gr / 0.3f), y, v.y * (1f + gr / 1f)); var mid = (a + b) * 0.5f; var outw = V(mid.x * 3f, 0, mid.y).normalized; float len = (b - a).magnitude;
                    // (its boards' grain runs along it)
                    Face(mb, mm, inwards ? -outw : outw, P(a, y0, g0), P(a, y1, g1), P(b, y1, g1), P(b, y0, g0), V2(y0 / t, 0), V2(y1 / t, 0), V2(y1 / t, len / t), V2(y0 / t, len / t));
                }
            }
            void Flat(float y, float gr, Material mm, bool up)
            {
                Vector3 P(int i) => V(pl[i].x * (1f + gr / 0.3f), y, pl[i].y * (1f + gr)); foreach (var (a, b, c, d) in new[] { (0, 1, 4, 5), (1, 2, 3, 4) }) { Vector2 U(int i) => V2(P(i).x / t, P(i).z / t); Face(mb, mm, up ? Vector3.up : Vector3.down, P(a), P(b), P(c), P(d), U(a), U(b), U(c), U(d)); }
            }
            Ring(0.03f, h, 0f, 0f, m, false); Ring(0f, 0.03f, 0.015f, 0.015f, m, false); Flat(0.03f, 0.015f, m, true); Flat(0f, 0.015f, m, false);
            if (lid == 0) { Ring(0.06f, h, -0.022f, -0.022f, coffinLining, true); Flat(0.06f, -0.022f, coffinLining, true); // the rim between
                for (int i = 0; i < 6; i++) { Vector2 a = pl[i], b = pl[(i + 1) % 6]; Vector3 P(Vector2 v, float gr) => V(v.x * (1f + gr / 0.3f), h, v.y * (1f + gr)); Face(mb, m, Vector3.up, P(a, 0), P(b, 0), P(b, -0.022f), P(a, -0.022f), V2(0, 0), V2(0, 1), V2(0.02f, 1), V2(0.02f, 0)); }
                int c = mb.V.Count; Lathe(mb, coffinLining, Vector3.zero, new[] { (0.001f, 0f), (0.15f, 0.01f), (0.17f, 0.045f), (0.13f, 0.08f), (0.001f, 0.095f) }, 16); Place(mb, c, V(0, 0.06f, -0.76f), 0); }
            else { Ring(h, h + 0.022f, 0.02f, 0.02f, m, false); Flat(h, 0.02f, m, false); Ring(h + 0.022f, h + 0.06f, 0.02f, -0.05f, m, false); Flat(h + 0.06f, -0.05f, m, true); }
            foreach (var s in new[] { -1f, 1f }) foreach (var z in new[] { -0.62f, 0f, 0.6f }) { float x = z < -0.52f ? 0.31f : Mathf.Lerp(0.335f, 0.19f, (z + 0.52f) / 1.51f); mb.Tube(brass, new[] { V(s * x, h * 0.62f, z - 0.1f), V(s * (x + 0.045f), h * 0.55f, z - 0.09f), V(s * (x + 0.045f), h * 0.55f, z + 0.09f), V(s * (x - 0.004f), h * 0.62f, z + 0.1f) }, 0.010f, 7); }
            Place(mb, o, at, yaw);
        }
        // a round clock on a wall, stopped at twenty to four
        static void WallClock(MB m, Vector3 at, Vector3 n, float r)
        {
            Drum(m, black, at, at + n * 0.035f, r, 28, white); CapDisc(m, black, at + n * 0.038f, n, r, 28, r * 0.9f); var rt = Vector3.Cross(Vector3.up, n);
            void Bar(float deg, float from, float to, float w, float h, Material mm) { var q = Quaternion.LookRotation(n, Vector3.up) * Quaternion.Euler(0, 0, deg); BoxQ(m, at + n * h + q * V(0, (from + to) * 0.5f * r, 0), V(w, (to - from) * r, 0.002f), q, mm); }
            for (int i = 0; i < 12; i++) Bar(i * 30f, 0.72f, 0.86f, i % 3 == 0 ? 0.010f : 0.005f, 0.0365f, black); Bar(-110f, -0.1f, 0.5f, 0.011f, 0.0385f, black); Bar(120f, -0.12f, 0.74f, 0.008f, 0.0405f, black);
        }
        // a round rod bent into a ring round xis (a tube's own frame turns over where it runs straight up)
        static void Hoop(MB m, Material mat, Vector3 c, Vector3 axis, float R0, float r, int seg = 40, int k = 10)
        {
            var q = Quaternion.LookRotation(axis); int o = m.V.Count; var tr = m.Sub(mat); for (int i = 0; i <= seg; i++) { float a = i / (float)seg * 6.2831853f; var u = V(Mathf.Cos(a), Mathf.Sin(a), 0); for (int j = 0; j <= k; j++) { float b = j / (float)k * 6.2831853f; var n = u * Mathf.Cos(b) + V(0, 0, Mathf.Sin(b)); m.V.Add(c + q * (u * R0 + n * r)); m.N.Add(q * n); m.U.Add(V2(a * R0, b * r)); } }
            for (int i = 0; i < seg; i++) for (int j = 0; j < k; j++) { int a = o + i * (k + 1) + j, b = a + k + 1; var t = new[] { a, b, a + 1, a + 1, b, b + 1 }; if (Vector3.Dot(Vector3.Cross(m.V[b] - m.V[a], m.V[a + 1] - m.V[a]), m.N[a]) < 0f) (t[1], t[2], t[4], t[5]) = (t[2], t[1], t[5], t[4]); tr.AddRange(t); }
        }
        static void Papers(MB mb, Vector3 at, int n, float spread) { for (int i = 0; i < n; i++) FloorMark(mb, form, at + V(R(-spread, spread), 0.002f + i * 0.0012f, R(-spread, spread)), 0.21f, 0.29f, R(0, 360)); }
        static void Drain(MB mb, float x, float z, float y)
        {
            CapDisc(mb, brushed, V(x, y + 0.006f, z), Vector3.up, 0.11f, 24, 0.085f); CapDisc(mb, dark, V(x, y + 0.0045f, z), Vector3.up, 0.086f, 24);
            for (int i = -2; i <= 2; i++) { float w = Mathf.Sqrt(0.086f * 0.086f - i * i * 0.0009f); mb.Box(V(x - w, y + 0.002f, z + i * 0.03f - 0.006f), V(x + w, y + 0.0065f, z + i * 0.03f + 0.006f), brushed); }
        }
        // a worktop along a wall at x (dir: into the room)
        static void CounterX(MB mb, float wx, float dir, float z0, float z1, float depth, Material body, Material top, float h = 0.9f)
        {
            int o = mb.V.Count; if (dir > 0) { Counter(mb, -z1, -z0, 0f, 1f, depth, body, top, h); Place(mb, o, V(wx, 0, 0), 90f); } else { Counter(mb, z0, z1, 0f, 1f, depth, body, top, h); Place(mb, o, V(wx, 0, 0), -90f); }
        }
        // cupboards on a wall (along x at z, or along z at x), white doors
        static void WallUnits(MB mb, bool alongX, float wall, float dir, float s0, float s1, float y0 = 1.5f, float y1 = 2.2f, float depth = 0.33f, bool glassy = false)
        {
            void B(float a, float b, float ya, float yb, float d0, float d1, Material m) { float p = wall + dir * d0, q = wall + dir * d1; if (alongX) Bx(mb, m, a, ya, p, b, yb, q); else Bx(mb, m, p, ya, a, q, yb, b); }
            B(s0, s1, y0, y1, 0f, depth, white); int n = Mathf.Max(1, Mathf.RoundToInt((s1 - s0) / 0.55f)); float w = (s1 - s0) / n;
            for (int i = 0; i < n; i++) { B(s0 + i * w + 0.006f, s0 + (i + 1) * w - 0.006f, y0 + 0.006f, y1 - 0.006f, depth, depth + 0.016f, glassy ? cabGlass : enamel); float h = i % 2 == 0 ? s0 + (i + 1) * w - 0.05f : s0 + i * w + 0.03f; B(h, h + 0.02f, y0 + 0.05f, y0 + 0.2f, depth + 0.016f, depth + 0.036f, chrome); }
        }
        // something soft: a box with round edges, full in the middle
        static void Cushion(MB mb, Material m, Vector3 c, Vector3 s, Quaternion q, float pw = 0.32f, int nu = 24, int nv = 10)
        {
            float t = K.TileOf(m); int o = mb.V.Count; var tr = mb.Sub(m); float P(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);
            for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++)
            {
                float u = i / (float)nu * Mathf.PI * 2f, v = (j / (float)nv - 0.5f) * Mathf.PI, cv = Mathf.Cos(v), sv = Mathf.Sin(v), cu = Mathf.Cos(u), su = Mathf.Sin(u);
                var p = V(s.x * 0.5f * P(cv, pw) * P(cu, pw), s.y * 0.5f * P(sv, 0.6f), s.z * 0.5f * P(cv, pw) * P(su, pw)); var n = V(P(cv, 2f - pw) * P(cu, 2f - pw) / s.x, P(sv, 1.4f) / s.y, P(cv, 2f - pw) * P(su, 2f - pw) / s.z);
                mb.V.Add(c + q * p); mb.N.Add((q * (n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up * Mathf.Sign(sv)))); mb.U.Add(V2((p.x + p.y) / t, (p.z + p.y) / t));
            }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { int a = o + j * (nu + 1) + i, b = a + 1, d = a + nu + 1, e = d + 1; tr.Add(a); tr.Add(d); tr.Add(b); tr.Add(b); tr.Add(d); tr.Add(e); }
        }
        // a hanging curtain along a path (x, z), pleated, seen from both sides; its rail on short hangers
        static void Curtain(Transform g, string name, Material m, Vector2[] path, float y0, float y1, float drawn0 = 0f, float drawn1 = 1f)
        {
            var mb = new MB(K); float len = 0f; for (int i = 0; i + 1 < path.Length; i++) len += (path[i + 1] - path[i]).magnitude;
            (Vector2 p, Vector2 n) At(float s) { for (int i = 0; i + 1 < path.Length; i++) { var d = path[i + 1] - path[i]; float l = d.magnitude; if (s <= l || i + 2 == path.Length) { d /= l; return (path[i] + d * s, V2(-d.y, d.x)); } s -= l; } return (path[0], V2(0, 1)); }
            float a = len * drawn0, b = len * drawn1, seed = R(0, 9f), t = K.TileOf(m); int N = Mathf.CeilToInt((b - a) / 0.026f); var tr = mb.Sub(m);
            foreach (float side in new[] { 1f, -1f })
            {
                int o = mb.V.Count;
                for (int i = 0; i <= N; i++) for (int j = 0; j < 2; j++)
                {
                    float s = Mathf.Lerp(a, b, i / (float)N); var (p, n) = At(s); float ph = s * 46f + Mathf.Sin(s * 7f + seed) * 0.9f, am = j == 0 ? 0.045f : 0.030f, w = Mathf.Sin(ph) * am, sl = Mathf.Cos(ph) * am * 46f; var al = V2(n.y, -n.x); var nn = (n - al * sl).normalized * side;
                    mb.V.Add(V(p.x + n.x * w + nn.x * 0.0025f, j == 0 ? y0 : y1, p.y + n.y * w + nn.y * 0.0025f)); mb.N.Add(V(nn.x, 0, nn.y)); mb.U.Add(V2(s * 1.6f / t, (j == 0 ? y0 : y1) / t));
                }
                for (int i = 0; i < N; i++) { int q = o + i * 2; var tri = side > 0 ? new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3 } : new[] { q, q + 2, q + 1, q + 2, q + 3, q + 1 }; var e1 = mb.V[tri[1]] - mb.V[tri[0]]; var e2 = mb.V[tri[2]] - mb.V[tri[0]]; if (Vector3.Dot(Vector3.Cross(e1, e2), mb.N[tri[0]]) < 0f) (tri[1], tri[2], tri[4], tri[5]) = (tri[2], tri[1], tri[5], tri[4]); tr.AddRange(tri); }
            }
            K.Put(name, mb, V(path[0].x, (y0 + y1) / 2, path[0].y), g, MapKit.Col.None, 0.8f);
        }
        static void CurtainRail(MB mb, Vector2[] path, float y, float ceil) { mb.Tube(white, path.Select(p => V(p.x, y, p.y)).ToArray(), 0.014f, 8); for (int i = 0; i < path.Length; i++) mb.Tube(white, new[] { V(path[i].x, y, path[i].y), V(path[i].x, ceil, path[i].y) }, 0.007f, 6); }

        // a light panel let into a ceiling at height y: S lit in the game with shadows (one a room: each such lamp has all it reaches drawn once more), R as bright but baked (162), B its light only baked, N it only glows
        static void Led(Transform g, float x, float z, float y, float sx, float sz, char st, float k = 1f, float range = 7f, Color? col = null, float ang = 148f)
        {
            var go = Group("Light panel", g); go.position = V(x, y, z); var m = new MB(K); Top(m, led, x - sx / 2, x + sx / 2, z - sz / 2, z + sz / 2, y - 0.006f, false); foreach (var s in new[] { -1f, 1f }) { Bx(m, white, x + s * sx / 2, y - 0.012f, z - sz / 2 - 0.015f, x + s * (sx / 2 + 0.015f), y, z + sz / 2 + 0.015f); Bx(m, white, x - sx / 2, y - 0.012f, z + s * sz / 2, x + sx / 2, y, z + s * (sz / 2 + 0.015f)); }
            K.Put("Panel", m, V(x, y, z), go, MapKit.Col.None, 0.3f, shadows: false, baked: false); if (st == 'N') return; var c = col ?? Day;
            if (st == 'B') K.Lamp("Light", LightType.Point, V(x, y - 0.42f, z), Quaternion.identity, c, k * 0.86f, range, realtime: false, parent: go);
            else { var la = K.Lamp("Light", LightType.Spot, V(x, y - 0.03f, z), Quaternion.LookRotation(Vector3.down, Vector3.forward), c, k * 1.25f, cur == gU ? Mathf.Min(range, 4.7f) : range, ang, true, realtime: st == 'S', parent: go, bounce: 1.25f); if (st == 'S') Pixel(la); }
        }

        // ------------------------------------------------------------------ beds and what stands by them
        /// <summary>A hospital bed, its head at -z before turning: load 0 made, 1 somebody under the sheet, 2 empty, the blanket turned back.</summary>
        static void Bed(Transform g, Vector3 at, float yaw, int load)
        {
            var m = new MB(K); const float W = 0.45f, T = 0.56f;
            m.Box(V(-W + 0.02f, 0.34f, -1.0f), V(W - 0.02f, 0.40f, 1.0f), white); foreach (var z in new[] { -0.55f, 0.55f }) { m.Box(V(-0.12f, 0.14f, z - 0.12f), V(0.12f, 0.34f, z + 0.12f), steel); } m.Box(V(-0.34f, 0.12f, -0.9f), V(0.34f, 0.19f, 0.9f), steel);
            foreach (var x in new[] { -0.36f, 0.36f }) foreach (var z in new[] { -0.85f, 0.85f }) { m.Box(V(x - 0.02f, 0.10f, z - 0.02f), V(x + 0.02f, 0.18f, z + 0.02f), steelDark); Drum(m, rubber, V(x - 0.017f, 0.06f, z), V(x + 0.017f, 0.06f, z), 0.06f, 14, galv); }
            foreach (var s in new[] { -1f, 1f }) { Cushion(m, enamel, V(0, s < 0 ? 0.74f : 0.62f, s * 1.035f), V(0.94f, s < 0 ? 0.60f : 0.42f, 0.06f), Quaternion.identity, 0.25f); m.Box(V(-0.28f, s < 0 ? 0.80f : 0.64f, s * 1.035f - 0.034f), V(0.28f, s < 0 ? 0.92f : 0.74f, s * 1.035f + 0.034f), teal); }
            // side rails half down
            foreach (var s in new[] { -1f, 1f }) { foreach (var y in new[] { 0.56f, 0.66f, 0.76f }) m.Tube(white, new[] { V(s * (W + 0.03f), y, -0.42f), V(s * (W + 0.03f), y, 0.32f) }, 0.012f, 7); foreach (var z in new[] { -0.42f, -0.05f, 0.32f }) m.Tube(white, new[] { V(s * (W + 0.03f), 0.38f, z), V(s * (W + 0.03f), 0.76f, z) }, 0.012f, 7); }
            bool up = load != 1; if (up) { Cushion(m, linen, V(0, 0.48f, 0.36f), V(0.86f, 0.16f, 1.26f), Quaternion.identity, 0.16f); Cushion(m, linen, V(0, 0.60f, -0.59f), V(0.86f, 0.16f, 0.82f), Quaternion.Euler(22f, 0, 0), 0.16f); Cushion(m, linen, V(0, 0.82f, -0.78f), V(0.62f, 0.15f, 0.40f), Quaternion.Euler(26f, 0, 0), 0.5f); }
            else { Cushion(m, linen, V(0, 0.48f, 0f), V(0.86f, 0.16f, 1.98f), Quaternion.identity, 0.12f); }
            if (load == 0) { m.Box(V(-0.455f, 0.355f, -0.14f), V(0.455f, 0.578f, 1.004f), linenTeal); Cushion(m, linen, V(0, 0.572f, -0.12f), V(0.92f, 0.05f, 0.30f), Quaternion.identity, 0.2f); }
            if (load == 2) { Cushion(m, linenTeal, V(0.05f, 0.60f, 0.62f), V(0.88f, 0.16f, 0.62f), Quaternion.Euler(4f, 7f, -3f), 0.45f); Cushion(m, linen, V(-0.02f, 0.62f, 0.30f), V(0.86f, 0.09f, 0.24f), Quaternion.Euler(0, 11f, 5f), 0.6f); }
            Place(m, 0, at, yaw); if (load == 1) Shroud(m, linen, at + V(0, T, 0), yaw, W, 1.94f, 0.2f);
            Put($"Bed {beds++}", m, at + V(0, 0.5f, 0), g, lm: 0.8f);
        }
        static void DripStand(MB m, Vector3 at, float yaw, bool blood)
        {
            int o = m.V.Count; for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0, i * 72f, 0); m.Tube(chrome, new[] { V(0, 0.10f, 0), q * V(0, 0.055f, 0.26f) }, 0.011f, 7); m.Cyl(rubber, q * V(0, 0f, 0.26f), 0.022f, 0.045f, 10, true); } m.Tube(chrome, new[] { V(0, 0.08f, 0), V(0, 1.92f, 0) }, 0.012f, 9); foreach (var s in new[] { -1f, 1f }) m.Tube(chrome, new[] { V(0, 1.90f, 0), V(s * 0.12f, 1.93f, 0), V(s * 0.14f, 1.96f, 0) }, 0.006f, 6);
            Cushion(m, blood ? bloodBag : clearBag, V(0.13f, 1.76f, 0), V(0.12f, 0.24f, 0.045f), Quaternion.identity, 0.45f, 14, 8); m.Tube(blood ? bloodBag : ivTube, new[] { V(0.13f, 1.64f, 0), V(0.13f, 1.46f, 0), V(0.08f, 1.2f, 0.05f), V(0.05f, 1.02f, 0.06f) }, 0.004f, 5); m.Box(V(-0.06f, 1.0f, 0.02f), V(0.07f, 1.18f, 0.11f), white); m.Box(V(-0.04f, 1.09f, 0.11f), V(0.05f, 1.15f, 0.112f), ledSoft); Place(m, o, at, yaw);
        }
        // a cabinet beside a bed with a jug and a glass
        static void BedCabinet(MB m, Vector3 at, float yaw) { int o = m.V.Count; m.Box(V(-0.22f, 0.06f, -0.23f), V(0.22f, 0.78f, 0.23f), white); m.Box(V(-0.235f, 0.78f, -0.245f), V(0.235f, 0.80f, 0.245f), oak); for (int i = 0; i < 2; i++) { m.Box(V(-0.21f, 0.10f + i * 0.44f, 0.23f), V(0.21f, 0.50f + i * 0.26f, 0.245f), oak); m.Tube(chrome, new[] { V(-0.06f, 0.44f + i * 0.26f, 0.262f), V(0.06f, 0.44f + i * 0.26f, 0.262f) }, 0.006f, 6); } Lathe(m, clearBag, V(-0.08f, 0.80f, 0.02f), new[] { (0.05f, 0f), (0.055f, 0.12f), (0.045f, 0.18f), (0.05f, 0.19f) }, 16); m.Cyl(clearBag, V(0.07f, 0.80f, 0.06f), 0.03f, 0.10f, 12, true); Place(m, o, at, yaw); }
        // the strip over a bed's head on a wall (centre c, facing n): sockets, gas, a soft light, a monitor on an arm
        static void BedHead(MB m, Vector3 c, Vector3 n, Material screen, float side = 1f)
        {
            var q = Quaternion.LookRotation(n); int o = m.V.Count; m.Box(V(-0.95f, -0.12f, 0f), V(0.95f, 0.12f, 0.05f), white); m.Box(V(-0.93f, 0.12f, 0.004f), V(0.93f, 0.14f, 0.045f), ledSoft); for (int i = 0; i < 4; i++) { m.Box(V(-0.80f + i * 0.13f, -0.05f, 0.05f), V(-0.72f + i * 0.13f, 0.03f, 0.055f), black); } for (int i = 0; i < 3; i++) Drum(m, new[] { greenP, white, yellow }[i], V(0.30f + i * 0.16f, 0f, 0.05f), V(0.30f + i * 0.16f, 0f, 0.075f), 0.032f, 14);
            m.Tube(white, new[] { V(side * 0.78f, 0.30f, 0f), V(side * 0.78f, 0.30f, 0.16f), V(side * 0.66f, 0.34f, 0.26f) }, 0.018f, 8); m.Box(V(side * 0.66f - 0.23f, 0.18f, 0.255f), V(side * 0.66f + 0.23f, 0.50f, 0.30f), housing); PanelN(m, screen, V(side * 0.66f, 0.345f, 0.302f), Vector3.forward, 0.42f, 0.28f); Place(m, o, c, q);
        }
        static void WheelChair(Transform g, Vector3 at, float yaw, float tip = 0f)
        {
            var m = new MB(K); foreach (var s in new[] { -1f, 1f }) { var c = V(s * 0.29f, 0.30f, -0.10f); var ring = Enumerable.Range(0, 25).Select(i => { float a = i / 24f * 6.2832f; return c + V(0, Mathf.Cos(a) * 0.29f, Mathf.Sin(a) * 0.29f); }).ToArray(); Hoop(m, rubber, c, Right, 0.29f, 0.015f, 36, 8); Hoop(m, chrome, c + V(s * 0.03f, 0, 0), Right, 0.255f, 0.007f, 36, 6); for (int i = 0; i < 8; i++) m.Tube(chrome, new[] { c, c + (ring[i * 3] - c) * 0.97f }, 0.003f, 4); Drum(m, black, c - V(0.02f, 0, 0), c + V(0.02f, 0, 0), 0.03f, 10);
                Drum(m, rubber, V(s * 0.25f - 0.014f, 0.08f, 0.36f), V(s * 0.25f + 0.014f, 0.08f, 0.36f), 0.08f, 14); m.Tube(chrome, new[] { V(s * 0.24f, 0.95f, -0.36f), V(s * 0.24f, 0.93f, -0.24f), V(s * 0.24f, 0.50f, -0.20f), V(s * 0.24f, 0.50f, 0.28f), V(s * 0.24f, 0.16f, 0.36f) }, 0.012f, 8); m.Tube(chrome, new[] { V(s * 0.24f, 0.50f, -0.2f), V(s * 0.24f, 0.30f, -0.12f), V(s * 0.24f, 0.28f, 0.30f) }, 0.011f, 7); m.Box(V(s * 0.24f - 0.03f, 0.68f, -0.18f), V(s * 0.24f + 0.03f, 0.71f, 0.16f), foam); m.Tube(chrome, new[] { V(s * 0.24f, 0.69f, 0.14f), V(s * 0.24f, 0.50f, 0.18f) }, 0.010f, 7); m.Tube(chrome, new[] { V(s * 0.2f, 0.30f, 0.30f), V(s * 0.16f, 0.12f, 0.50f) }, 0.010f, 7); BoxQ(m, V(s * 0.10f, 0.11f, 0.52f), V(0.16f, 0.01f, 0.14f), Quaternion.Euler(-12f, 0, 0), black); }
            Cushion(m, teal, V(0, 0.52f, 0.05f), V(0.46f, 0.06f, 0.44f), Quaternion.identity, 0.25f); Cushion(m, teal, V(0, 0.74f, -0.22f), V(0.46f, 0.42f, 0.04f), Quaternion.Euler(-4f, 0, 0), 0.25f); Place(m, 0, at, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, tip)); Put("Wheelchair", m, at + V(0, 0.5f, 0), g, lm: 0.7f);
        }

        // ------------------------------------------------------------------ seats, screens, plants
        static void SeatRow(MB m, Vector3 at, float yaw, int n, Material c)
        {
            int o = m.V.Count; float w = 0.56f, L = n * w; m.Box(V(-L / 2 + 0.04f, 0.34f, -0.03f), V(L / 2 - 0.04f, 0.39f, 0.03f), steel); foreach (var x in new[] { -L / 2 + 0.3f, L / 2 - 0.3f }) { m.Box(V(x - 0.025f, 0.03f, -0.025f), V(x + 0.025f, 0.34f, 0.025f), steel); m.Box(V(x - 0.03f, 0f, -0.26f), V(x + 0.03f, 0.03f, 0.28f), steel); }
            for (int i = 0; i < n; i++) { float x = -L / 2 + (i + 0.5f) * w; Cushion(m, c, V(x, 0.42f, 0.04f), V(0.51f, 0.07f, 0.46f), Quaternion.Euler(-4f, 0, 0), 0.25f); Cushion(m, c, V(x, 0.66f, -0.22f), V(0.51f, 0.46f, 0.055f), Quaternion.Euler(-12f, 0, 0), 0.25f); } Place(m, o, at, yaw);
        }
        static void Chair(MB m, Vector3 at, float yaw, Material c) { int o = m.V.Count; Cushion(m, c, V(0, 0.45f, 0), V(0.44f, 0.045f, 0.43f), Quaternion.identity, 0.28f); Cushion(m, c, V(0, 0.70f, -0.21f), V(0.43f, 0.34f, 0.035f), Quaternion.Euler(-9f, 0, 0), 0.3f); foreach (var s in new[] { -1f, 1f }) { m.Tube(chrome, new[] { V(s * 0.20f, 0f, 0.21f), V(s * 0.17f, 0.43f, 0.16f), V(s * 0.17f, 0.43f, -0.16f), V(s * 0.20f, 0f, -0.23f) }, 0.010f, 7); m.Tube(chrome, new[] { V(s * 0.17f, 0.43f, -0.16f), V(s * 0.17f, 0.62f, -0.20f) }, 0.009f, 6); } Place(m, o, at, yaw); }
        static void DeskChair(MB m, Vector3 at, float yaw, Material c) { int o = m.V.Count; for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0, i * 72f, 0); m.Tube(steelDark, new[] { V(0, 0.11f, 0), q * V(0, 0.07f, 0.29f) }, 0.016f, 7); m.Cyl(rubber, q * V(0, 0f, 0.29f), 0.026f, 0.055f, 10, true); } m.Tube(chrome, new[] { V(0, 0.1f, 0), V(0, 0.44f, 0) }, 0.025f, 10); Cushion(m, c, V(0, 0.48f, 0.02f), V(0.50f, 0.09f, 0.49f), Quaternion.identity, 0.3f); m.Tube(steelDark, new[] { V(0, 0.45f, -0.16f), V(0, 0.52f, -0.28f), V(0, 0.78f, -0.29f) }, 0.018f, 8); Cushion(m, c, V(0, 0.86f, -0.25f), V(0.46f, 0.54f, 0.08f), Quaternion.Euler(-7f, 0, 0), 0.35f); Place(m, o, at, yaw); }
        // a screen on a foot, a keyboard before it (looking along +z before turning)
        static void Pc(MB m, Vector3 at, float yaw, Material scr, float w = 0.52f, bool keys = true) { int o = m.V.Count; float h = w * 0.625f; m.Box(V(-0.12f, 0f, -0.08f), V(0.12f, 0.012f, 0.08f), steelDark); m.Box(V(-0.02f, 0.01f, -0.04f), V(0.02f, 0.18f, -0.015f), steelDark); m.Box(V(-w / 2 - 0.012f, 0.10f, -0.015f), V(w / 2 + 0.012f, 0.10f + h + 0.024f, 0.012f), black); PanelN(m, scr, V(0, 0.112f + h / 2, 0.0135f), Vector3.forward, w, h); if (keys) { m.Box(V(-0.21f, 0f, 0.16f), V(0.21f, 0.018f, 0.30f), white); m.Box(V(0.27f, 0f, 0.19f), V(0.33f, 0.026f, 0.29f), white); } Place(m, o, at, yaw); }
        static void Plant(Transform g, Vector3 at, float s = 1f)
        {
            var m = new MB(K); Lathe(m, white, Vector3.zero, new[] { (0.13f, 0f), (0.17f, 0.02f), (0.20f, 0.36f), (0.205f, 0.40f), (0.185f, 0.40f), (0.18f, 0.36f) }, 26); CapDisc(m, soil, V(0, 0.355f, 0), Vector3.up, 0.183f, 22);
            for (int i = 0; i < 30; i++) { float a = i * 2.4f, l = R(0.55f, 1.05f), bend = R(0.15f, 0.55f); var q = Quaternion.Euler(0, a * Mathf.Rad2Deg, 0); Vector3 p = q * V(0, 0.35f, 0.05f); float an = R(4f, 20f); for (int k = 0; k < 5; k++) { float seg = l / 5f, w = 0.075f * Mathf.Sin((k + 0.7f) / 5.6f * Mathf.PI) + 0.008f; var d = q * (Quaternion.Euler(an, 0, 0) * Vector3.up); BoxQ(m, p + d * seg * 0.5f, V(w, seg * 1.04f, 0.0035f), q * Quaternion.Euler(an, 0, 0), leaf); p += d * seg; an += bend * 34f; } }
            for (int i = 0; i < m.V.Count; i++) m.V[i] *= s; Place(m, 0, at, R(0, 360f)); K.Put("Plant", m, at + V(0, 0.5f, 0), g, MapKit.Col.None, 0.5f); Blocker("Plant pot", at + V(-0.17f, 0, -0.17f) * s, at + V(0.17f, 0.42f, 0.17f) * s, g).layer = 0;
        }
        static void Bin(MB m, Vector3 at, Material c, float h = 0.62f) { Lathe(m, c, at, new[] { (0.15f, 0f), (0.17f, 0.02f), (0.175f, h * 0.82f), (0.178f, h * 0.83f), (0.16f, h * 0.95f), (0.06f, h), (0.001f, h) }, 24); m.Box(at + V(-0.05f, 0.01f, 0.14f), at + V(0.05f, 0.03f, 0.23f), black); }
        static void Extinguisher(MB m, Vector3 at) { Lathe(m, redP, at, new[] { (0.07f, 0f), (0.075f, 0.02f), (0.075f, 0.38f), (0.05f, 0.44f), (0.025f, 0.46f), (0.025f, 0.50f), (0.001f, 0.50f) }, 18); m.Box(at + V(-0.02f, 0.50f, -0.06f), at + V(0.02f, 0.53f, 0.05f), black); m.Tube(black, new[] { at + V(0, 0.48f, 0.03f), at + V(0.09f, 0.44f, 0.05f), at + V(0.10f, 0.2f, 0.04f) }, 0.010f, 7); }
        static void Plate(MB m, string key, float x, float y, float z, Vector3 n) => Pic(m, plates[key], V(x, y, z), n, 0.32f, 0.2f);
        // a board hung from the ceiling across a corridor (its two faces along x), at x
        static void Way(MB m, float x, float z, float ceil, Material west, Material east) { const float w = 1.5f, h = 0.47f; float y = ceil - 0.36f; Bx(m, white, x - 0.02f, y - h / 2 - 0.012f, z - w / 2 - 0.012f, x + 0.02f, y + h / 2 + 0.012f, z + w / 2 + 0.012f); if (west != null) PanelN(m, west, V(x - 0.022f, y, z), Vector3.left, w, h); if (east != null) PanelN(m, east, V(x + 0.022f, y, z), Vector3.right, w, h); foreach (var s in new[] { -0.6f, 0.6f }) m.Tube(chrome, new[] { V(x, y + h / 2, z + s), V(x, ceil, z + s) }, 0.006f, 5); }
        static void Stack(MB m, Vector3 at, float w, float d, int n, Material a, Material b) { float y = at.y; for (int i = 0; i < n; i++) { float h = R(0.035f, 0.05f); Cushion(m, i % 3 == 2 ? b : a, V(at.x + R(-0.008f, 0.008f), y + h / 2, at.z + R(-0.008f, 0.008f)), V(w, h * 1.08f, d), Quaternion.Euler(0, R(-2f, 2f), 0), 0.18f, 16, 6); y += h; } }

        // ------------------------------------------------------------------ theatre and mortuary        // a table to lie on: a sloped tray with a rim, gutters and a drain at its foot; `round` = one porcelain foot, else a steel cabinet and a sink at its foot
        static void Slab(MB mb, Vector3 at, float yaw, Material m, bool round)
        {
            int o = mb.V.Count; const float L = 1.08f, W = 0.38f, H = 0.90f;
            mb.Box(V(-W, H - 0.06f, -L), V(W, H, L), m); foreach (var s in new[] { -1f, 1f }) { mb.Box(V(Mathf.Min(s * W, s * (W - 0.035f)), H, -L), V(Mathf.Max(s * W, s * (W - 0.035f)), H + 0.045f, L), m); mb.Box(V(-W + 0.035f, H, Mathf.Min(s * L, s * (L - 0.035f))), V(W - 0.035f, H + 0.045f, Mathf.Max(s * L, s * (L - 0.035f))), m); }
            mb.Box(V(-W + 0.09f, H, -L + 0.09f), V(W - 0.09f, H + 0.016f, L - 0.32f), m); for (int i = 0; i < 9; i++) CapDisc(mb, dark, V((i % 3 - 1) * 0.16f, H + 0.0175f, -0.6f + i / 3 * 0.55f), Vector3.up, 0.012f, 10);
            CapDisc(mb, chrome, V(0, H + 0.003f, L - 0.17f), Vector3.up, 0.05f, 18, 0.03f); CapDisc(mb, dark, V(0, H + 0.002f, L - 0.17f), Vector3.up, 0.031f, 14);
            mb.Box(V(-0.16f, H + 0.016f, -L + 0.14f), V(0.16f, H + 0.085f, -L + 0.27f), rubber);       // the block under his neck
            if (round) { Lathe(mb, m, Vector3.zero, new[] { (0.30f, 0f), (0.29f, 0.05f), (0.16f, 0.14f), (0.13f, 0.4f), (0.16f, 0.7f), (0.30f, H - 0.06f) }, 24); mb.Tube(galv, new[] { V(0, H - 0.06f, L - 0.17f), V(0, 0.34f, L - 0.17f) }, 0.02f, 8); Lathe(mb, galv, V(0, 0, L - 0.17f), new[] { (0.11f, 0f), (0.14f, 0.28f) }, 18, true); }
            else
            {
                mb.Box(V(-0.2f, 0.06f, -0.55f), V(0.2f, H - 0.06f, 0.45f), stain); mb.Box(V(-0.24f, 0f, -0.6f), V(0.24f, 0.06f, 0.5f), steelDark); mb.Box(V(-0.205f, 0.2f, -0.4f), V(0.205f, 0.66f, 0.3f), brushed);
                mb.Box(V(-0.3f, H - 0.24f, L), V(0.3f, H - 0.02f, L + 0.36f), stain); Sink(mb, 0f, H - 0.02f, L + 0.18f, 1f, 0.56f, 0.32f); mb.Tube(galv, new[] { V(0, H - 0.24f, L + 0.18f), V(0, 0.1f, L + 0.18f), V(0, 0.03f, L + 0.05f) }, 0.024f, 8);
                mb.Tube(rubber, new[] { V(W + 0.012f, H - 0.03f, 0.8f), V(W + 0.05f, H - 0.25f, 0.7f), V(W + 0.05f, H - 0.42f, 0.45f), V(W + 0.05f, H - 0.25f, 0.2f), V(W + 0.02f, H + 0.0f, 0.1f), V(W + 0.0f, H + 0.055f, 0.05f) }, 0.012f, 7); mb.Tube(chrome, new[] { V(W, H + 0.055f, 0.05f), V(W - 0.03f, H + 0.058f, -0.1f) }, 0.014f, 8);
            }
            Place(mb, o, at, yaw);
        }
        // a round lamp on a jointed arm from the ceiling, looking straight down
        static void SurgicalLamp(Transform parent, int n, Vector3 c, Vector3 ceil, float size = 1f)
        {
            var go = Group($"Surgical lamp {n}", parent); var m = new MB(K); m.Cyl(white, ceil - V(0, 0.05f, 0), 0.13f, 0.05f, 24, true, true); var j = V(ceil.x, ceil.y - 0.24f, ceil.z); m.Tube(white, new[] { ceil - V(0, 0.04f, 0), j }, 0.035f, 12); Drum(m, steel, j - V(0, 0.05f, 0), j + V(0, 0.05f, 0), 0.055f, 16); var e = V(c.x, c.y + 0.34f, c.z); m.Tube(white, new[] { j, e }, 0.026f, 12); Drum(m, steel, e - V(0, 0.05f, 0), e + V(0, 0.05f, 0), 0.045f, 16); m.Tube(chrome, new[] { e, c + V(0, 0.12f, 0) }, 0.02f, 10);
            Lathe(m, enamel, c, new[] { (0.33f, 0f), (0.345f, 0.02f), (0.32f, 0.06f), (0.18f, 0.11f), (0.05f, 0.13f), (0.001f, 0.132f) }.Select(p => (p.Item1 * size, p.Item2)).ToArray(), 36); CapDisc(m, steel, c + V(0, 0.004f, 0), Vector3.down, 0.332f * size, 36); m.Tube(chrome, new[] { c, c - V(0, 0.12f, 0) }, 0.014f, 10);
            K.Put("Lamp body", m, c, go, MapKit.Col.Mesh, 0.7f, shadows: false);
            var l = new MB(K); for (int k = 0; k < 13; k++) { var p = k == 0 ? Vector3.zero : Quaternion.Euler(0, k < 7 ? k * 60f : k * 60f + 30f, 0) * V((k < 7 ? 0.135f : 0.25f) * size, 0, 0); CapDisc(l, lens, c + p + V(0, 0.001f, 0), Vector3.down, 0.048f * size, 16, k == 0 ? 0.018f : 0f); } K.Put("Lamp lenses", l, c, go, MapKit.Col.None, 0.4f, shadows: false, baked: false);
        }
        // an instrument trolley with a cloth, tools; `saw` also has the bone saw
        static void Tray(Transform g, Vector3 at, float yaw, int n, bool saw = false)
        {
            var m = new MB(K); foreach (var x in new[] { -0.2f, 0.2f }) foreach (var z in new[] { -0.3f, 0.3f }) { m.Tube(chrome, new[] { V(x, 0.05f, z), V(x, 0.9f, z) }, 0.010f, 7); m.Cyl(rubber, V(x, 0, z), 0.025f, 0.05f, 10, true); } foreach (var y in new[] { 0.30f, 0.84f }) { m.Box(V(-0.22f, y, -0.32f), V(0.22f, y + 0.012f, 0.32f), brushed); } m.Box(V(-0.19f, 0.852f, -0.29f), V(0.19f, 0.857f, 0.29f), linenTeal);
            for (int i = 0; i < 8; i++) { float z = -0.25f + i * 0.055f; if (saw && i > 3) break; BoxQ(m, V(R(-0.02f, 0.02f), 0.862f, z), V(0.15f + (i % 3) * 0.03f, 0.005f, 0.008f), Quaternion.Euler(0, R(-5, 5), 0), chrome); if (i % 2 == 0) BoxQ(m, V(-0.10f, 0.863f, z), V(0.05f, 0.004f, 0.016f), Quaternion.Euler(0, R(-5, 5), 0), brushed); }
            m.Box(V(-0.12f, 0.312f, -0.2f), V(0.1f, 0.40f, 0.1f), white); Place(m, 0, at, yaw); K.Put($"Instruments {n}", m, at + V(0, 0.6f, 0), g, MapKit.Col.Mesh, 0.8f); if (!saw) return;
            var s = new MB(K); Drum(s, steel, V(0, 0, -0.14f), V(0, 0, 0.05f), 0.032f, 16); Drum(s, black, V(0, 0, 0.05f), V(0, 0, 0.085f), 0.026f, 14); s.Box(V(-0.004f, -0.012f, 0.085f), V(0.004f, 0.012f, 0.14f), chrome); CapDisc(s, chrome, V(0.005f, 0, 0.15f), Vector3.right, 0.036f, 26); CapDisc(s, chrome, V(0.004f, 0, 0.15f), Vector3.left, 0.036f, 26); s.Tube(black, new[] { V(0, 0, -0.14f), V(0.03f, -0.02f, -0.24f), V(0.16f, -0.02f, -0.27f), V(0.2f, -0.2f, -0.2f) }, 0.006f, 6);
            Place(s, 0, at + Quaternion.Euler(0, yaw, 0) * V(0, 0.892f, 0.13f), yaw + 15f); K.Put("Bone saw", s, at + V(0, 0.9f, 0.13f), g, MapKit.Col.None, 0.8f);
        }

        // two tubes in a fitting: F flickering in the game ("Flicker N": the game side), R lit
        static int flickers;
        static void Tubes(Transform parent, Vector3 c, bool alongX, char st, float k, float range, Color col)
        {
            var go = Group(st == 'F' ? $"Flicker {flickers++}" : "Tubes", parent); go.position = c; float y = alongX ? 90f : 0f; var mb = new MB(K); mb.Box(V(-0.14f, 0.02f, -0.68f), V(0.14f, 0.09f, 0.68f), housing); foreach (var e in new[] { -0.065f, 0.065f }) mb.Tube(tubeDead, new[] { V(e, 0, -0.61f), V(e, 0, 0.61f) }, 0.0135f, 8);
            Place(mb, 0, c, y); K.Put("Housing", mb, c, go, MapKit.Col.Mesh, 0.3f, shadows: false); var on = new MB(K); foreach (var e in new[] { -0.065f, 0.065f }) on.Tube(tube, new[] { V(e, 0, -0.61f), V(e, 0, 0.61f) }, 0.0145f, 8); Place(on, 0, c, y); K.Put("Tube on", on, c, go, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            Pixel(K.Lamp("Light", LightType.Spot, c + V(0, -0.05f, 0), Quaternion.LookRotation(Vector3.down, Vector3.forward), col, k, range, 150f, false, parent: go, bounce: st == 'F' ? 0.15f : 0.9f));
        }
    }
}