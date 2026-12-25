using System;
using System.Collections.Generic;
using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (177, owner: "change the way the gas stations main room interior looks ... to look as good as the other rooms") The shop made anew: a seventies food mart.
    // Checkered vinyl, tiled dado and painted stripes, a coffee bar with its menu board, stocked shelves and coolers, a checkout under its own lit canopy.
    public static partial class GasStation
    {
        const float FL = 0.15f, IX0 = -SX + 0.25f, IX1 = SX - 0.25f, IZ0 = SZ0 + 0.25f, IZ1 = SZ1 - 0.25f, CH = 3.0f;
        static Material dadoT, shopWall, stRust, stOrange, stGold, stTeal, checker, panelC, peg, cab, cabTop, chrome, brushed, dept, menuB, packs, mags, chips, scratch, atmM, tags, muralM, tubeW, trofS,
            coolIn, warmLamp, floorMat, boardW, capR, capW, clearAcr, slushR, slushB, gumM, bun, sausage, paperC;
        static Material[] drinks;
        static System.Random mrng;
        static float MR(float a, float b) => a + (b - a) * (float)mrng.NextDouble();

        static void MartMaterials()
        {
            mrng = new System.Random(4177);
            dadoT = K.Surface("WallTile", 1.2f, new Color(0.86f, 0.83f, 0.74f), key: "gs_dado", big: true);
            shopWall = K.Surface("Plaster004", 2.0f, new Color(0.88f, 0.80f, 0.66f), key: "gs_shopwall");
            checker = K.Surface("Checker", 0.8f, null, key: "gs_checker", big: true);
            panelC = K.Surface("CeilPanel", 1.2f, new Color(0.80f, 0.79f, 0.76f), key: "gs_ceil");
            peg = K.Surface("Pegboard", 0.5f, new Color(0.66f, 0.62f, 0.55f), key: "gs_peg");
            stRust = K.Plain("gs_rust", new Color(0.50f, 0.11f, 0.07f), 0.4f); stOrange = K.Plain("gs_orange", new Color(0.82f, 0.33f, 0.07f), 0.4f); stGold = K.Plain("gs_gold", new Color(0.88f, 0.60f, 0.16f), 0.4f); stTeal = K.Plain("gs_teal", new Color(0.07f, 0.25f, 0.27f), 0.45f);
            cab = K.Plain("gs_cab", new Color(0.10f, 0.31f, 0.32f), 0.45f); cabTop = K.Surface("Plastic010", 1.5f, new Color(0.80f, 0.76f, 0.66f), 0.12f, 0.35f, key: "gs_top");
            chrome = K.Plain("gs_chrome", new Color(0.72f, 0.72f, 0.72f), 0.86f, 0.95f); brushed = K.Plain("gs_brushed", new Color(0.56f, 0.56f, 0.55f), 0.62f, 0.85f);
            dept = K.Sign("gs_dept", "dept.png", 0.85f); menuB = K.Sign("gs_menu", "menuboard.png", 1.0f); packs = K.Sign("gs_packs", "packs.png", 0.10f, smooth: 0.6f); mags = K.Sign("gs_mags", "mags.png", 0f, smooth: 0.6f, bakes: false);
            chips = K.Sign("gs_chips", "chips.png", 0f, smooth: 0.72f, bakes: false); scratch = K.Sign("gs_scratch", "scratch.png", 0.12f); atmM = K.Sign("gs_atm", "atm.png", 1.0f, "atm_glow.png"); tags = K.Sign("gs_tags", "pricetags.png", 0f, smooth: 0.3f, bakes: false);
            muralM = K.Sign("gs_mural", "mural.png", 0f, smooth: 0.3f);
            trofS = K.Glow("gs_trof", new Color(0.9f, 0.92f, 0.94f), new Color(0.60f, 0.64f, 0.66f), bakes: false); tubeW = K.Glow("gs_tube", Color.white, new Color(1.5f, 1.55f, 1.6f), bakes: false);
            coolIn = K.Plain("gs_coolin", new Color(0.72f, 0.75f, 0.77f), 0.4f); warmLamp = K.Glow("gs_warm", new Color(1f, 0.9f, 0.7f), new Color(2.3f, 1.6f, 0.8f), bakes: false);
            floorMat = K.Plain("gs_mat", new Color(0.035f, 0.036f, 0.038f), 0.15f); boardW = K.Plain("gs_white", new Color(0.78f, 0.77f, 0.73f), 0.45f);
            capR = K.Plain("gs_capr", new Color(0.65f, 0.06f, 0.05f), 0.5f); capW = K.Plain("gs_capw", new Color(0.85f, 0.85f, 0.85f), 0.5f); clearAcr = K.GlassMat("gs_acrylic", new Color(0.86f, 0.90f, 0.92f, 0.10f), 0.10f);
            slushR = K.Glow("gs_slushr", new Color(0.8f, 0.05f, 0.09f), new Color(0.55f, 0.02f, 0.05f), smooth: 0.75f); slushB = K.Glow("gs_slushb", new Color(0.05f, 0.25f, 0.85f), new Color(0.02f, 0.16f, 0.60f), smooth: 0.75f); gumM = K.Plain("gs_gum", new Color(0.8f, 0.5f, 0.1f), 0.6f);
            bun = K.Plain("gs_bun", new Color(0.72f, 0.44f, 0.18f), 0.35f); sausage = K.Plain("gs_dog", new Color(0.42f, 0.13f, 0.07f), 0.7f); paperC = K.Plain("gs_paper", new Color(0.86f, 0.82f, 0.72f), 0.2f);
            drinks = new[] { K.Plain("gs_d0", new Color(0.09f, 0.035f, 0.02f), 0.85f), K.Plain("gs_d1", new Color(0.05f, 0.30f, 0.12f), 0.85f), K.Plain("gs_d2", new Color(0.42f, 0.18f, 0.03f), 0.85f), K.Plain("gs_d3", new Color(0.70f, 0.78f, 0.82f), 0.85f), K.Plain("gs_d4", new Color(0.88f, 0.36f, 0.04f), 0.8f), K.Plain("gs_d5", new Color(0.78f, 0.10f, 0.22f), 0.8f), K.Plain("gs_d6", new Color(0.10f, 0.30f, 0.80f), 0.8f), K.Plain("gs_d7", new Color(0.82f, 0.78f, 0.14f), 0.8f) };
        }

        // ------------------------------------------------------------------ small shapes
        // a part of a picture on a face turned to n
        static void Pc(MB m, Material mat, Vector3 c, Vector3 n, float w, float h, float u0 = 0f, float v0 = 0f, float u1 = 1f, float v1 = 1f)
        {
            var up = Mathf.Abs(n.y) > 0.99f ? Vector3.forward : Vector3.up; var r = Vector3.Cross(up, -n).normalized * (w * 0.5f); up = Vector3.Cross(-n, r).normalized * (h * 0.5f);
            m.Picture(mat, c - r - up, c - r + up, c + r + up, c + r - up, u0, v0, u1, v1);
        }
        static void Dept(MB m, int row, Vector3 c, Vector3 n, float w, float h) => Pc(m, dept, c, n, w, h, 0f, 1f - (row + 1) / 8f, 1f, 1f - row / 8f);
        // points added since the last call: shaded by f
        static void Tone(MB m, Func<Vector3, float> f) { for (int i = m.C.Count; i < m.V.Count; i++) { float k = Mathf.Clamp01(f(m.V[i])); m.C.Add(new Color(k, k, k, 1f)); } }
        // the round side of a can or a label, from an atlas cell
        static void Label(MB m, Material mat, Vector3 b, float r, float h, int seg, float u0, float v0, float u1, float v1, float turn)
        {
            var tr = m.Sub(mat); int o = m.V.Count;
            for (int i = 0; i <= seg; i++) { float a = turn + i * 6.2831853f / seg; var d = V(Mathf.Cos(a), 0, Mathf.Sin(a)); float u = Mathf.Lerp(u0, u1, (i / (float)seg * 2f) % 1.0001f); m.V.Add(b + d * r); m.V.Add(b + d * r + Vector3.up * h); m.N.Add(d); m.N.Add(d); m.U.Add(V2(u, v0)); m.U.Add(V2(u, v1)); }
            for (int i = 0; i < seg; i++) { int a = o + i * 2; tr.Add(a); tr.Add(a + 1); tr.Add(a + 2); tr.Add(a + 2); tr.Add(a + 1); tr.Add(a + 3); }
        }
        static (float, float, float, float) Cell(int c) { const float e = 0.004f; float u = (c % 8) / 8f, v = 1f - (c / 8 + 1) / 8f; return (u + e, v + e, u + 0.125f - e, v + 0.125f - e); }
        static void Can(MB m, Vector3 at, float r, float h, int cell, int seg = 10) { var (a, b, c, d) = Cell(cell); Label(m, products, at + V(0, 0.004f, 0), r, h - 0.010f, seg, a, b, c, d, cell * 1.3f); m.Disc(brushed, at + V(0, h - 0.004f, 0), r * 0.93f, seg, true); }
        static void Bottle(MB m, Vector3 at, float r, float h, Material juice, Material cap, int cell, int seg = 10)
        {
            Lathe(m, juice, at, new[] { (r * 0.9f, 0f), (r, 0.012f), (r, h * 0.56f), (r * 0.80f, h * 0.68f), (r * 0.40f, h * 0.80f), (r * 0.36f, h * 0.93f) }, seg);
            m.Cyl(cap, at + V(0, h * 0.92f, 0), r * 0.44f, h * 0.08f, seg, true); var (a, b, c, d) = Cell(cell); Label(m, products, at + V(0, h * 0.20f, 0), r * 1.012f, h * 0.30f, seg, a, b, c, d, cell * 0.7f);
        }
        // a bag of chips standing: its front to n
        static void Bag(MB m, Vector3 at, Vector3 n, float w, float h, float t, int kind)
        {
            var r = Vector3.Cross(Vector3.up, -n).normalized; const int S = 6; int o = m.V.Count; float u0 = kind % 4 * 0.25f, v0 = kind < 4 ? 0.5f : 0f; var tr = m.Sub(chips);
            float B(float x, float y) { float a = 2f * x - 1f, b = 2f * y - 1f; return (1f - a * a * a * a) * (1f - b * b * b * b * b * b) * (0.9f + 0.1f * Mathf.Sin(x * 11f + y * 7f + kind)); }
            for (int j = 0; j <= S; j++) for (int i = 0; i <= S; i++)
            {
                float x = i / (float)S, y = j / (float)S; const float e = 0.05f; var g = r * -((B(x + e, y) - B(x - e, y)) / (2f * e) * t / w) + Vector3.up * -((B(x, y + e) - B(x, y - e)) / (2f * e) * t / h) + n;
                m.V.Add(at + r * ((x - 0.5f) * w) + Vector3.up * (y * h) + n * (B(x, y) * t)); m.N.Add(g.normalized); m.U.Add(V2(u0 + x * 0.25f, v0 + y * 0.5f));
            }
            for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) { int a = o + j * (S + 1) + i, b = a + S + 1; tr.Add(a); tr.Add(b); tr.Add(a + 1); tr.Add(a + 1); tr.Add(b); tr.Add(b + 1); }
            Pc(m, chips, at + Vector3.up * (h * 0.5f), -n, w, h, u0, v0, u0 + 0.25f, v0 + 0.5f);
        }
        static void Pack(MB m, Vector3 a, Vector3 b, int cell)      // a box of goods between two corners, its label on every face
        {
            int o = m.V.Count; m.Box(Vector3.Min(a, b), Vector3.Max(a, b), products, products, products, null, products, products); var (u0, v0, u1, v1) = Cell(cell);
            for (int i = o; i < m.U.Count; i += 4) { m.U[i] = V2(u0, v0); m.U[i + 1] = V2(u0, v1); m.U[i + 2] = V2(u1, v1); m.U[i + 3] = V2(u1, v0); }
        }
        // a shelf's row of goods from `a` (on the shelf, at its front edge) along `al`, fronts to n: the same thing side by side a few times, then the next
        static void Row(MB m, Vector3 a, Vector3 al, Vector3 n, float len, float room, float deep, float soft)
        {
            float s = 0.02f; var up = Vector3.up;
            while (s < len - 0.10f)
            {
                float pick = MR(0f, 1f); int cell = mrng.Next(64), many = mrng.Next(2, 6);
                if (pick < soft)
                {
                    float w = MR(0.15f, 0.21f), h = Mathf.Min(room - 0.02f, MR(0.21f, 0.28f)); int kind = mrng.Next(8);
                    for (int i = 0; i < many - 1 && s + w < len; i++, s += w + 0.006f) { if (MR(0, 1) < 0.08f) continue; for (int q = 1; q >= 0; q--) Bag(m, a + al * (s + w / 2) - n * (0.09f + q * 0.085f + MR(0, 0.02f)), n, w, h, 0.045f, kind); }
                }
                else if (pick < soft + 0.28f)
                {
                    float r = MR(0.032f, 0.05f), h = Mathf.Min(room - 0.03f, MR(0.09f, 0.14f)); int up2 = Mathf.Clamp((int)((room - 0.02f) / h), 1, 2);
                    for (int i = 0; i < many && s + 2 * r < len; i++, s += 2 * r + 0.005f) { if (MR(0, 1) < 0.06f) continue; for (int q = 0; q < 2; q++) for (int k = 0; k < up2; k++) if (k == 0 || MR(0, 1) < 0.8f) Can(m, a + al * (s + r) - n * (r + 0.012f + q * (2 * r + 0.006f)) + up * (k * h), r, h, cell); }
                }
                else if (pick < soft + 0.42f)
                {
                    float r = MR(0.030f, 0.042f), h = Mathf.Min(room - 0.02f, MR(0.17f, 0.26f)); var j = drinks[mrng.Next(8)]; var c = mrng.Next(2) == 0 ? capR : capW;
                    for (int i = 0; i < many + 1 && s + 2 * r < len; i++, s += 2 * r + 0.006f) { if (MR(0, 1) < 0.07f) continue; for (int q = 0; q < 2; q++) Bottle(m, a + al * (s + r) - n * (r + 0.012f + q * (2 * r + 0.006f)), r, h, j, c, cell); }
                }
                else
                {
                    float w = MR(0.09f, 0.19f), h = Mathf.Min(room - 0.02f, MR(0.10f, 0.26f)), d = Mathf.Min(deep - 0.03f, MR(0.10f, 0.24f)); int up2 = h < room * 0.45f ? 2 : 1;
                    for (int i = 0; i < many - 1 && s + w < len; i++, s += w + 0.004f) { if (MR(0, 1) < 0.06f) continue; for (int k = 0; k < up2; k++) { float back = 0.012f + MR(0, 0.012f); Pack(m, a + al * s - n * back + up * (k * h), a + al * (s + w) - n * (back + d) + up * ((k + 1) * h - 0.002f), cell); } }
                }
                s += MR(0.004f, 0.03f);
            }
            float ya = a.y; Tone(m, p => { float back = Vector3.Dot(a - p, n); return Mathf.Lerp(1f, 0.22f, Mathf.Clamp01((back - 0.03f) / (deep * 0.8f))) * Mathf.Lerp(0.74f, 1.06f, Mathf.Clamp01((p.y - ya) / room)); });
        }
        // the price strip along a shelf's edge: from a along al
        static void Tags(MB m, Vector3 a, Vector3 al, Vector3 n, float len, float h = 0.036f)
        {
            for (float s = 0; s < len - 0.02f; s += 1.15f) { float l = Mathf.Min(1.15f, len - s); var c = a + al * (s + l / 2) + n * 0.0015f; float u = MR(0f, 0.3f); Pc(m, tags, c, n, l, h, u, 0f, u + l / 1.15f, 1f); }
        }

        // ------------------------------------------------------------------ the room
        static void Interior(Transform parent, float fl)
        {
            var t = new GameObject("Interior").transform; t.SetParent(parent, false);
            Trim(t); ShopCeiling(t); Coolers(t, fl);
            Gondola(t, -4.0f, 16.95f, 20.95f, 3, 0); Gondola(t, -1.2f, 16.95f, 20.95f, 4, 1);
            Counter(t, fl); Behind(t); CoffeeBar(t); Odds(t);
        }

        // dado of tiles with a chrome edge, stripes round the room, the mural
        static void Trim(Transform t)
        {
            var w = new MB(K);
            void Seg(float y0, float y1, float d, Material m, Material top, bool overDoors)
            {
                w.Box(V(IX0, y0, IZ0), V(IX0 + d, y1, IZ1), m, null, top, null, null, null); w.Box(V(IX1 - d, y0, IZ0), V(IX1, y1, IZ1), null, m, top, null, null, null);
                foreach (var (a, b) in overDoors ? new[] { (1.2f, IX1) } : new[] { (1.2f, 2.0f), (3.0f, 4.25f), (5.35f, IX1) }) w.Box(V(a, y0, IZ1 - d), V(b, y1, IZ1), null, null, top, null, null, m);
                w.Box(V(IX0, y0, IZ0), V(-5.7f, y1, IZ0 + d), null, null, top, null, m, null); w.Box(V(3.4f, y0, IZ0), V(IX1, y1, IZ0 + d), null, m, top, null, m, null);
                if (y1 < 0.75f) foreach (var (a, b) in new[] { (-5.7f, -1.25f), (1.25f, 3.4f) }) w.Box(V(a, y0, IZ0), V(b, y1, IZ0 + d), null, null, top, null, m, null);
            }
            Seg(FL, FL + 0.10f, 0.018f, stTeal, stTeal, false); Seg(FL + 0.10f, 0.69f, 0.010f, dadoT, null, false); Seg(0.69f, 1.16f, 0.010f, dadoT, null, false); Seg(1.16f, 1.19f, 0.022f, chrome, chrome, false);
            foreach (var (a, b, m) in new[] { (2.44f, 2.53f, stRust), (2.55f, 2.64f, stOrange), (2.66f, 2.75f, stGold), (2.77f, 2.86f, stTeal) }) Seg(a, b, 0.004f, m, m, true);
            // under the windows a sill to put a cup on
            foreach (var (a, b) in new[] { (-5.7f, -1.25f), (1.25f, 3.4f) }) w.Box(V(a, 0.70f, IZ0 - 0.06f), V(b, 0.735f, IZ0 + 0.10f), cabTop);
            K.Put("Shop trim", w, V(0, 1.4f, 19f), t, MapKit.Col.Mesh, 1.6f, shadows: false);
            var mu = new MB(K); Pc(mu, muralM, V(IX1 - 0.012f, 1.80f, 21.65f), Vector3.left, 2.3f, 1.12f); K.Put("Mural", mu, V(IX1, 1.8f, 21.6f), t, MapKit.Col.None, 1.6f, shadows: false);
            // the mats by the door
            var fm = new MB(K); fm.Box(V(-1.05f, FL, 15.32f), V(1.05f, FL + 0.010f, 16.75f), floorMat, floorMat, floorMat, null, floorMat, floorMat); for (int i = 0; i < 26; i++) { float x = -0.98f + i * 0.0784f; fm.Box(V(x - 0.012f, FL + 0.010f, 15.39f), V(x + 0.012f, FL + 0.014f, 16.68f), floorMat, floorMat, floorMat, null, null, null); }
            fm.Box(V(3.62f, FL, 16.35f), V(5.35f, FL + 0.012f, 19.25f), floorMat, floorMat, floorMat, null, floorMat, floorMat); K.Put("Door mat", fm, V(0, FL, 16f), t, MapKit.Col.Mesh, 1f, shadows: false);
        }

        static void ShopCeiling(Transform t)
        {
            var c = new MB(K);
            c.Box(V(IX0, CH, IZ0), V(IX1, CH + 0.05f, IZ1), null, null, null, panelC, null, null);
            K.Put("Ceiling", c, V(0, CH, 19), t, MapKit.Col.None, 1.6f, shadows: false);
            var l = new MB(K);
            foreach (var (x, z) in new[] { (-5.1f, 17.1f), (-2.6f, 17.1f), (0.3f, 17.1f), (-5.1f, 20.7f), (-2.6f, 20.7f), (0.3f, 20.7f), (3.6f, 21.9f) })
            {
                l.Box(V(x - 0.31f, CH - 0.025f, z - 0.61f), V(x + 0.31f, CH, z - 0.57f), boardW); l.Box(V(x - 0.31f, CH - 0.025f, z + 0.57f), V(x + 0.31f, CH, z + 0.61f), boardW); foreach (var s in new[] { -0.31f, -0.015f, 0.28f }) l.Box(V(x + s, CH - 0.025f, z - 0.57f), V(x + s + 0.03f, CH, z + 0.57f), boardW);
                Pc(l, trofS, V(x, CH - 0.004f, z), Vector3.down, 0.56f, 1.14f); foreach (var s in new[] { -0.147f, 0.147f }) Pc(l, tubeW, V(x + s, CH - 0.006f, z), Vector3.down, 0.075f, 1.08f);
            }
            foreach (var (x, z) in new[] { (-1.2f, 18.9f), (1.7f, 19.2f), (-4.0f, 22.0f) }) { l.Box(V(x - 0.30f, CH - 0.012f, z - 0.30f), V(x + 0.30f, CH, z + 0.30f), boardW); for (int i = 0; i < 9; i++) l.Box(V(x - 0.25f, CH - 0.016f, z - 0.25f + i * 0.058f), V(x + 0.25f, CH - 0.012f, z - 0.222f + i * 0.058f), grey); }
            foreach (var (x, z) in new[] { (-3.9f, 18.9f), (1.2f, 16.1f) }) { l.Cyl(boardW, V(x, CH - 0.03f, z), 0.075f, 0.03f, 18, false, true); Lathe(l, black, V(x, CH - 0.095f, z), new[] { (0.002f, 0f), (0.035f, 0.006f), (0.055f, 0.030f), (0.06f, 0.066f) }, 18); }      // (cameras)
            foreach (var (x, z) in new[] { (-3.2f, 19.4f), (2.1f, 17.9f), (-0.4f, 22.0f) }) { l.Tube(brushed, new[] { V(x, CH, z), V(x, CH - 0.05f, z) }, 0.008f, 6); l.Disc(brushed, V(x, CH - 0.052f, z), 0.028f, 12, false); l.Disc(brushed, V(x, CH - 0.050f, z), 0.028f, 12, true); }
            // boards hung over the shelves
            foreach (var (x, row) in new[] { (-4.0f, 3), (-1.2f, 4) }) foreach (var z in new[] { 17.6f, 20.3f })
            {
                l.Box(V(x - 0.62f, 2.40f, z - 0.018f), V(x + 0.62f, 2.70f, z + 0.018f), stTeal); Dept(l, row, V(x, 2.55f, z - 0.0195f), Vector3.back, 1.16f, 0.25f); Dept(l, row, V(x, 2.55f, z + 0.0195f), Vector3.forward, 1.16f, 0.25f);
                foreach (var s in new[] { -0.5f, 0.5f }) l.Tube(black, new[] { V(x + s, 2.70f, z), V(x + s, CH, z) }, 0.003f, 4);
            }
            K.Put("Ceiling things", l, V(0, 2.9f, 19), t, MapKit.Col.None, 0.8f, shadows: false);
            var cs = new MB(K);
            Neon(cs, neonPink, V(IX0 + 0.04f, 2.93f, IZ0 + 0.04f), V(IX0 + 0.04f, 2.93f, IZ1 - 0.85f)); Neon(cs, neonPink, V(IX0 + 0.04f, 2.93f, IZ0 + 0.04f), V(2.2f, 2.93f, IZ0 + 0.04f));
            Neon(cs, neonPink, V(1.3f, 2.93f, IZ1 - 0.04f), V(IX1 - 0.04f, 2.93f, IZ1 - 0.04f), V(IX1 - 0.04f, 2.93f, 20.75f));
            K.Put("Ceiling neon", cs, V(0, 2.96f, 19), t, MapKit.Col.None, 1f, shadows: false);
        }

        static void Coolers(Transform parent, float fl)
        {
            var mb = new MB(K); var g = new MB(K);
            float x0 = -6.0f, x1 = 1.2f, zf = 22.45f, zb = 23.22f, top = 2.25f; const int doors = 9; float dw = (x1 - x0) / doors, y0 = fl + 0.2f;
            // its body: solid ends and back, a grille at the foot, the lit board on top
            mb.Box(V(x0 - 0.25f, fl, zf - 0.02f), V(x0, CH, zb + 0.03f), null, null, null, null, null, stTeal); mb.Box(V(x1 - 0.03f, fl, zf - 0.02f), V(x1 + 0.03f, CH, zb + 0.03f), cab, coolIn, null, null, null, cab);
            mb.Box(V(x0, fl, zf), V(x1 - 0.03f, y0, zb), null, null, coolIn, null, null, bronze); for (int i = 0; i < 4; i++) mb.Box(V(x0 + 0.05f, fl + 0.035f + i * 0.037f, zf - 0.008f), V(x1 - 0.08f, fl + 0.052f + i * 0.037f, zf), grey);
            mb.Box(V(x0, top, zf - 0.05f), V(x1, CH, zb), stTeal, null, null, coolIn, null, stTeal);
            mb.Quad(coolIn, V(x0, y0, zb - 0.01f), V(x0, top, zb - 0.01f), V(x1, top, zb - 0.01f), V(x1, y0, zb - 0.01f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            foreach (var (a, m) in new[] { (2.34f, stGold), (2.37f, stOrange), (2.85f, stOrange), (2.89f, stGold) }) mb.Box(V(x0, a, zf - 0.055f), V(x1, a + 0.022f, zf - 0.05f), null, null, m, m, null, m);
            Dept(mb, 0, V(-3.6f, 2.63f, zf - 0.053f), Vector3.back, 2.6f, 0.36f); Dept(mb, 1, V(-0.35f, 2.63f, zf - 0.053f), Vector3.back, 2.2f, 0.36f);
            Neon(mb, neonCyan, V(x0, top + 0.03f, zf - 0.07f), V(x1, top + 0.03f, zf - 0.07f));
            int look = 0;
            for (int i = 0; i <= doors; i++)
            {
                float x = x0 + i * dw;
                mb.Box(V(x - 0.03f, y0, zf - 0.02f), V(x + 0.03f, top, zf + 0.04f), bronze);
                if (i > 0 && i < doors) Pc(mb, coolerBack, V(x, (y0 + top) / 2, zf + 0.0415f), Vector3.forward, 0.045f, top - y0 - 0.1f);      // (the light strips inside, on the posts)
                if (i == doors) break;
                mb.Box(V(x + 0.03f, y0, zf - 0.018f), V(x + dw - 0.03f, y0 + 0.045f, zf + 0.012f), bronze); mb.Box(V(x + 0.03f, top - 0.05f, zf - 0.018f), V(x + dw - 0.03f, top, zf + 0.012f), bronze);
                float hx = i % 2 == 0 ? x + dw - 0.075f : x + 0.075f; mb.Tube(chrome, new[] { V(hx, 1.02f, zf - 0.02f), V(hx, 1.05f, zf - 0.06f), V(hx, 1.60f, zf - 0.06f), V(hx, 1.63f, zf - 0.02f) }, 0.011f, 8);
                Pc(mb, coolerBack, V(x + dw / 2, top - 0.052f, zf + 0.10f), Vector3.down, dw - 0.08f, 0.05f);
                for (int k = 0; k < 5; k++)
                {
                    float y = y0 + 0.03f + k * 0.372f; mb.Box(V(x + 0.012f, y, zf + 0.07f), V(x + dw - 0.012f, y + 0.012f, zb - 0.02f), null, null, boardW, boardW, null, boardW); Tags(mb, V(x + 0.02f, y + 0.002f, zf + 0.068f), Vector3.right, Vector3.back, dw - 0.04f, 0.03f);
                    // drinks: a door mostly of one kind of thing, a few brands a shelf
                    int kind = (look + k / 2) % 4; float s = 0.045f;
                    while (s < dw - 0.09f)
                    {
                        int cell = mrng.Next(64), many = mrng.Next(3, 7); var j = drinks[mrng.Next(8)]; var cp = mrng.Next(2) == 0 ? capR : capW; float r = kind == 0 ? 0.033f : kind == 1 ? MR(0.031f, 0.038f) : kind == 2 ? 0.030f : 0.052f, h = kind == 0 ? MR(0.12f, 0.155f) : kind == 1 ? MR(0.22f, 0.27f) : kind == 2 ? MR(0.21f, 0.24f) : MR(0.29f, 0.32f);
                        for (int n = 0; n < many && s + 2 * r < dw - 0.03f; n++, s += 2 * r + 0.006f)
                            for (int q = 0; q < 3; q++)
                            {
                                if (q < 2 && MR(0, 1) < 0.10f) continue; var at = V(x + s + r, y + 0.012f, zf + 0.085f + r + q * (2 * r + 0.008f)); int seg = q == 0 ? 10 : 7;
                                if (kind == 0) { Can(g, at, r, h, cell, seg); if (MR(0, 1) < 0.75f) Can(g, at + V(0, h, 0), r, h, cell, seg); } else if (kind == 2) Bottle(g, at, r, h, drinks[(cell & 1) + 1], cp, cell, seg); else Bottle(g, at, r, h, j, cp, cell, seg);
                            }
                        s += 0.008f;
                    }
                    float ya = y; Tone(g, p => Mathf.Lerp(1.0f, 0.45f, Mathf.Clamp01((p.z - zf - 0.10f) / 0.45f)) * Mathf.Lerp(0.70f, 1.0f, Mathf.Clamp01((p.y - ya) / 0.3f)));
                }
                look += mrng.Next(1, 3);
            }
            K.Put("Coolers", mb, V((x0 + x1) * 0.5f, 1.5f, 22.8f), parent, MapKit.Col.Box, 1.6f);
            // (stage 2) a pane a door (breakable in the game), 1.5 cm in front of the unit's collider, so a bullet's line meets the glass first
            var cgl = new MB(K);
            for (int i = 0; i < doors; i++)
            {
                float xa = x0 + i * dw + 0.031f, xb = x0 + (i + 1) * dw - 0.031f, gz = zf - 0.015f, ya = y0 + 0.045f, yb = top - 0.05f;
                cgl.Quad(coolerGlass, V(xa, ya, gz), V(xa, yb, gz), V(xb, yb, gz), V(xb, ya, gz), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            }
            K.Put("Cooler glass", cgl, V((x0 + x1) * 0.5f, 1.2f, zf), parent, MapKit.Col.None, 1f, shadows: false, baked: false);
            K.Put("Cooler drinks", g, V((x0 + x1) * 0.5f, 1.2f, 22.6f), parent, MapKit.Col.Mesh, 1f, shadows: false, baked: false, ambient: new Color(0.66f, 0.72f, 0.78f));
        }

        // a shelf unit along z: goods on both sides of a pegboard, chips on its ends
        static void Gondola(Transform parent, float x, float z0, float z1, int row, int look)
        {
            var mb = new MB(K); var g = new MB(K); const float half = 0.45f, ht = 1.42f; float[] ys = { 0.14f, 0.50f, 0.82f, 1.12f }, dp = { 0.42f, 0.36f, 0.33f, 0.30f };
            mb.Box(V(x - half, FL, z0), V(x + half, FL + 0.115f, z1), stTeal, stTeal, null, null, null, null); mb.Box(V(x - half, FL + 0.115f, z0), V(x + half, FL + 0.14f, z1), boardW);
            mb.Box(V(x - 0.022f, FL + 0.14f, z0), V(x + 0.022f, FL + ht, z1), peg, peg, boardW, null, null, null); mb.Box(V(x - 0.03f, FL + ht, z0), V(x + 0.03f, FL + ht + 0.03f, z1), chrome);
            for (int i = 0; i <= 4; i++) { float z = Mathf.Lerp(z0 + 0.02f, z1 - 0.02f, i / 4f); mb.Box(V(x - 0.032f, FL + 0.14f, z - 0.015f), V(x + 0.032f, FL + ht, z + 0.015f), brushed); }
            foreach (var s in new[] { -1f, 1f })
            {
                var n = V(s, 0, 0); var al = V(0, 0, s); float zs = s > 0 ? z0 : z1;
                for (int k = 0; k < ys.Length; k++)
                {
                    float y = FL + ys[k], a = x + s * 0.022f, b = x + s * (k == 0 ? half : dp[k]); if (k > 0) mb.Box(V(Mathf.Min(a, b), y - 0.022f, z0 + 0.004f), V(Mathf.Max(a, b), y, z1 - 0.004f), boardW);
                    float f = b + s * 0.006f; mb.Box(V(Mathf.Min(b, f), y - 0.03f, z0), V(Mathf.Max(b, f), y + 0.010f, z1), stTeal); Tags(mb, V(f, y - 0.010f, zs), al, n, z1 - z0);
                    float room = (k + 1 < ys.Length ? ys[k + 1] - ys[k] - 0.03f : 0.30f); Row(g, V(b - s * 0.010f, y, zs), al, n, z1 - z0, room, dp[k], k == 3 ? 0.34f : look == 0 ? 0.26f : 0.10f);
                }
            }
            // its ends: a board with bags of chips on three shelves, a sign over them
            foreach (var s in new[] { -1f, 1f })
            {
                float zw = s < 0 ? z0 : z1; var n = V(0, 0, s);
                mb.Box(V(x - half, FL, Mathf.Min(zw, zw + s * 0.03f)), V(x + half, FL + ht + 0.03f, Mathf.Max(zw, zw + s * 0.03f)), boardW, boardW, boardW, null, peg, peg); foreach (var e in new[] { -half, half - 0.025f }) mb.Box(V(x + e, FL, Mathf.Min(zw, zw + s * 0.34f)), V(x + e + 0.025f, FL + 0.30f, Mathf.Max(zw, zw + s * 0.34f)), stTeal);
                mb.Box(V(x - half, FL + ht + 0.03f, Mathf.Min(zw, zw + s * 0.03f)), V(x + half, FL + ht + 0.27f, Mathf.Max(zw, zw + s * 0.03f)), stTeal); Dept(mb, row, V(x, FL + ht + 0.15f, zw + s * 0.0315f), n, half * 2f - 0.03f, 0.19f);
                for (int k = 0; k < 3; k++)
                {
                    float y = FL + 0.16f + k * 0.42f, d = 0.34f - k * 0.05f, zf = zw + s * d; mb.Box(V(x - half + 0.002f, y - 0.022f, Mathf.Min(zw, zf)), V(x + half - 0.002f, y, Mathf.Max(zw, zf)), boardW); mb.Box(V(x - half, y - 0.03f, Mathf.Min(zf, zf + s * 0.006f)), V(x + half, y + 0.035f, Mathf.Max(zf, zf + s * 0.006f)), stOrange); Tags(mb, V(x + s * half, y, zf + s * 0.006f), V(-s, 0, 0), n, half * 2f);
                    for (int i = 0; i < 4; i++) for (int q = 1; q >= 0; q--) if (q == 1 || MR(0, 1) < 0.85f) Bag(g, V(x - half + 0.12f + i * 0.217f + MR(-0.008f, 0.008f), y, zf - s * (0.075f + q * 0.10f)), n, 0.20f, MR(0.28f, 0.31f), 0.05f, (i / 2 + k * 2 + row) % 8);
                    float ya = y; Tone(g, p => Mathf.Lerp(1.0f, 0.4f, Mathf.Clamp01((d - Mathf.Abs(p.z - zw)) / 0.25f)) * Mathf.Lerp(0.72f, 1.05f, Mathf.Clamp01((p.y - ya) / 0.3f)));
                }
            }
            K.Put($"Gondola {x}", mb, V(x, 0.9f, (z0 + z1) * 0.5f), parent, MapKit.Col.Mesh, 1.3f);
            K.Put($"Goods {x}", g, V(x, 0.9f, (z0 + z1) * 0.5f), parent, MapKit.Col.Mesh, 1f, shadows: true, baked: false, ambient: Amb * 1.05f);
        }

        // ------------------------------------------------------------------ the checkout
        static void Counter(Transform parent, float fl)
        {
            var m = new MB(K); var g = new MB(K); const float xa = 2.6f, xb = 3.3f, za = 16.2f, zb = 19.6f, zc = 20.3f, xe = 4.70f;      // (184: the way in was 0.80 m, one had to crouch: 1.5 now)
            void Front(float x0, float z0, float x1, float z1) { m.Box(V(x0, fl + 0.10f, z0), V(x1, 0.99f, z1), cab); m.Box(V(x0 + 0.03f, fl, z0 + 0.03f), V(x1 - 0.03f, fl + 0.10f, z1 - 0.03f), black, black, null, null, black, black); }
            Front(xa, za, xb, zb); Front(xa, zb, xe, zc);
            // stripes along what the customers see, the worktop with its steel edge
            foreach (var (y, s) in new[] { (0.70f, stRust), (0.76f, stOrange), (0.82f, stGold) }) { m.Box(V(xa - 0.004f, y, za), V(xa, y + 0.05f, zc), null, s, s, s, null, null); m.Box(V(xa, y, zc), V(xe, y + 0.05f, zc + 0.004f), null, null, s, s, s, null); }
            m.Box(V(xa - 0.06f, 0.99f, za - 0.05f), V(xb + 0.05f, 1.05f, zb + 0.02f), cabTop); m.Box(V(xa - 0.06f, 0.99f, zb + 0.02f), V(xe + 0.03f, 1.05f, zc + 0.06f), cabTop);
            m.Box(V(xa - 0.068f, 1.0f, za - 0.058f), V(xa - 0.06f, 1.04f, zc + 0.068f), chrome); m.Box(V(xa - 0.06f, 1.0f, zc + 0.06f), V(xe + 0.038f, 1.04f, zc + 0.068f), chrome); m.Box(V(xa - 0.06f, 1.0f, za - 0.058f), V(xb + 0.05f, 1.04f, za - 0.05f), chrome);
            // the way in behind it: a half door, open
            { int o = m.V.Count; m.Box(V(-0.02f, fl + 0.12f, 0f), V(0.02f, 0.99f, 0.82f), cab); m.Box(V(-0.025f, 0.99f, -0.01f), V(0.025f, 1.03f, 0.83f), cabTop); SetIn(m, o, V(IX1 - 0.035f, 0, 20.36f), 0f); }
            // candy before the till: three steps of boxes with bars standing in them
            for (int k = 0; k < 3; k++)
            {
                float y = 0.27f + k * 0.17f, x = xa - 0.30f + k * 0.09f; m.Box(V(x, y - 0.012f, 16.55f), V(xa - 0.004f, y, 18.75f), chrome); m.Box(V(x - 0.006f, y - 0.016f, 16.55f), V(x, y + 0.045f, 18.75f), boardW); Tags(m, V(x - 0.006f, y + 0.014f, 18.75f), Vector3.back, Vector3.left, 2.2f, 0.03f);
                for (float z = 16.58f; z < 18.62f;) { int cell = mrng.Next(64); float w = MR(0.10f, 0.15f); for (int b = 0; b < 4; b++) Pack(g, V(x + 0.012f + b * 0.020f, y + 0.002f, z + 0.004f), V(x + 0.026f + b * 0.020f, y + MR(0.085f, 0.12f), z + w - 0.004f), cell); z += w + 0.004f; }
                float yy = y; Tone(g, p => Mathf.Lerp(0.6f, 1.05f, Mathf.Clamp01((p.y - yy) / 0.10f)));
            }
            foreach (var z in new[] { 16.55f, 17.65f, 18.735f }) { m.Box(V(xa - 0.30f, 0.20f, z), V(xa - 0.29f, 0.32f, z + 0.015f), chrome); m.Tube(chrome, new[] { V(xa - 0.296f, 0.22f, z + 0.007f), V(xa - 0.10f, 0.68f, z + 0.007f) }, 0.007f, 5); }
            // tickets under a clear box, a rack of gum, lighters, jerky, the card machine, a bell, tips
            for (int i = 0; i < 8; i++) { Pc(m, scratch, V(xa + 0.16f, 1.11f + 0.0f * i, 17.52f + i * 0.082f), V(-0.92f, 0.38f, 0f).normalized, 0.076f, 0.14f, i / 8f, 0f, (i + 1) / 8f, 1f); }
            m.Box(V(xa + 0.10f, 1.05f, 17.46f), V(xa + 0.30f, 1.06f, 18.16f), black); m.Box(V(xa + 0.21f, 1.05f, 17.46f), V(xa + 0.25f, 1.21f, 18.16f), black);
            Lathe(g, clearJar(), V(xa + 0.17f, 1.05f, 18.42f), new[] { (0.07f, 0f), (0.085f, 0.02f), (0.085f, 0.18f), (0.06f, 0.21f) }, 18); g.Cyl(capR, V(xa + 0.17f, 1.26f, 18.42f), 0.065f, 0.025f, 18, true); for (int i = 0; i < 9; i++) g.Tube(sausage, new[] { V(xa + 0.17f + MR(-0.04f, 0.04f), 1.06f, 18.42f + MR(-0.04f, 0.04f)), V(xa + 0.17f + MR(-0.05f, 0.05f), 1.23f, 18.42f + MR(-0.05f, 0.05f)) }, 0.009f, 6);
            g.Cyl(boardW, V(xa + 0.12f, 1.05f, 16.42f), 0.045f, 0.11f, 16, false); Pc(g, scratch, V(xa + 0.072f, 1.11f, 16.42f), Vector3.left, 0.06f, 0.05f, 0.125f, 0.72f, 0.25f, 0.94f);
            for (int i = 0; i < 20; i++) g.Cyl(i % 3 == 0 ? capR : i % 3 == 1 ? stGold : slushB, V(xa + 0.07f + (i % 4) * 0.024f, 1.075f, 18.66f + (i / 4) * 0.026f), 0.009f, 0.07f, 6, true); g.Box(V(xa + 0.05f, 1.05f, 18.64f), V(xa + 0.165f, 1.10f, 18.785f), black);
            foreach (var z in new[] { 17.0f, 18.95f }) { int o = g.V.Count; g.Box(V(-0.045f, 0f, -0.075f), V(0.045f, 0.035f, 0.075f), black); BoxQ(g, V(-0.012f, 0.055f, 0f), V(0.09f, 0.03f, 0.15f), Quaternion.Euler(0, 0, 24f), black); BoxQ(g, V(-0.028f, 0.069f, 0.035f), V(0.045f, 0.003f, 0.06f), Quaternion.Euler(0, 0, 24f), cam0()); SetIn(g, o, V(xa + 0.10f, 1.05f, z), 0f); }
            Lathe(g, chrome, V(3.0f, 1.05f, 17.95f), new[] { (0.045f, 0f), (0.045f, 0.01f), (0.036f, 0.03f), (0.012f, 0.045f), (0.006f, 0.055f), (0.001f, 0.056f) }, 18);
            Tone(g, p => 1f);
            // the glass case of donuts on the short side
            var gl = new MB(K); const float ca = 2.72f, cb = 3.72f, da = 19.72f, db = 20.18f; m.Box(V(ca, 1.05f, da), V(cb, 1.08f, db), chrome); m.Box(V(ca, 1.47f, da), V(cb, 1.49f, db), chrome); foreach (var (x, z) in new[] { (ca, da), (cb - 0.015f, da), (ca, db - 0.015f), (cb - 0.015f, db - 0.015f) }) m.Box(V(x, 1.08f, z), V(x + 0.015f, 1.47f, z + 0.015f), chrome);
            m.Box(V(ca + 0.015f, 1.265f, da + 0.02f), V(cb - 0.015f, 1.272f, db - 0.02f), chrome); foreach (var (n, c, w) in new[] { (Vector3.forward, V((ca + cb) / 2, 1.275f, db - 0.004f), cb - ca), (Vector3.left, V(ca + 0.004f, 1.275f, (da + db) / 2), db - da), (Vector3.right, V(cb - 0.004f, 1.275f, (da + db) / 2), db - da) }) { Pc(gl, clearAcr, c, n, w - 0.03f, 0.39f); }
            var icing = new[] { K.Plain("gs_ice0", new Color(0.86f, 0.38f, 0.55f), 0.7f), K.Plain("gs_ice1", new Color(0.16f, 0.07f, 0.04f), 0.7f), K.Plain("gs_ice2", new Color(0.90f, 0.86f, 0.78f), 0.7f) };
            for (int k = 0; k < 2; k++) for (int i = 0; i < 8; i++) for (int q = 0; q < 3; q++) if (MR(0, 1) < 0.82f) Donut(g, V(ca + 0.085f + i * 0.119f, (k == 0 ? 1.082f : 1.274f) + 0.017f, da + 0.10f + q * 0.125f), 0.036f, 0.017f, icing[(i / 3 + k) % 3]);
            Tone(g, p => 0.95f);
            K.Put("Counter", m, V(4.0f, 0.6f, 18), parent, MapKit.Col.Mesh, 1.7f);
            K.Put("Counter things", g, V(2.8f, 1.1f, 18), parent, MapKit.Col.None, 1f, shadows: true, baked: false, ambient: Amb * 1.1f);
            K.Put("Donut case", gl, V((ca + cb) / 2, 1.27f, 19.95f), parent, MapKit.Col.None, 1f, shadows: false, baked: false);
            K.Model("CashRegister_01", V(3.02f, 1.05f, 17.28f), 90f, 0.36f, parent, MapKit.Col.Box, 3f);
            K.Model("CashRegister_01", V(3.02f, 1.05f, 18.6f), 90f, 0.36f, parent, MapKit.Col.Box, 3f);
            // the canopy over it: striped edge, its name, lamps in its underside
            var s2 = new MB(K); const float cx = 2.25f, cz0 = 15.95f, cz1 = 20.62f, cy = 2.52f;
            s2.Box(V(cx, cy, cz0), V(IX1, CH, cz1), null, shopWall, null, cabTop, shopWall, shopWall);
            foreach (var (a, b, c) in new[] { (cy, cy + 0.035f, chrome), (cy + 0.04f, cy + 0.07f, stRust), (cy + 0.075f, cy + 0.105f, stOrange), (CH - 0.075f, CH - 0.045f, stGold), (CH - 0.04f, CH - 0.01f, stOrange) }) { s2.Box(V(cx - 0.006f, a, cz0 - 0.006f), V(cx, b, cz1 + 0.006f), null, c, c, c, c, c); s2.Box(V(cx, a, cz1), V(IX1, b, cz1 + 0.006f), null, null, c, c, c, null); s2.Box(V(cx, a, cz0 - 0.006f), V(IX1, b, cz0), null, null, c, c, null, c); }
            Dept(s2, 6, V(cx - 0.004f, 2.765f, 18.3f), Vector3.left, 2.0f, 0.27f);
            foreach (var x in new[] { 2.85f, 4.5f, 5.6f }) foreach (var z in new[] { 16.6f, 18.2f, 19.8f }) { s2.Disc(chrome, V(x, cy - 0.002f, z), 0.075f, 20, false); s2.Disc(warmLamp, V(x, cy - 0.004f, z), 0.056f, 18, false); }
            K.Put("Checkout canopy", s2, V(4.2f, 2.8f, 18.3f), parent, MapKit.Col.Mesh, 1.4f);
        }
        static Material clearJar() => K.Plain("gs_jar", new Color(0.55f, 0.42f, 0.32f), 0.9f);
        static Material cam0() => K.Glow("gs_card", new Color(0.3f, 0.5f, 0.4f), new Color(0.25f, 0.5f, 0.35f), bakes: false);
        static void Donut(MB m, Vector3 c, float R, float r, Material ice)
        {
            const int A = 16, B = 8;
            for (int half = 0; half < 2; half++) { var tr = m.Sub(half == 0 ? ice : bun); int o = m.V.Count; int S = B / 2; for (int j = 0; j <= S; j++) for (int i = 0; i <= A; i++) { float a = i * 6.2831853f / A, b = (half == 0 ? 0f : Mathf.PI) + j * Mathf.PI / S; var d = V(Mathf.Cos(a), 0, Mathf.Sin(a)); var n = d * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b); m.V.Add(c + d * R + n * r); m.N.Add(n); m.U.Add(Vector2.zero); } for (int j = 0; j < S; j++) for (int i = 0; i < A; i++) { int p = o + j * (A + 1) + i, q = p + A + 1; tr.Add(p); tr.Add(q); tr.Add(p + 1); tr.Add(p + 1); tr.Add(q); tr.Add(q + 1); } }
        }

        // the clerk's side: a low cabinet, smokes up the wall under their sign, bottles over them
        static void Behind(Transform t)
        {
            var m = new MB(K); var g = new MB(K); const float d = 0.55f, x = IX1 - d, z0 = 16.0f, z1 = 19.2f;
            m.Box(V(x, FL + 0.08f, z0), V(IX1, 0.91f, z1), null, cab, null, null, cab, cab); m.Box(V(x + 0.05f, FL, z0 + 0.03f), V(IX1, FL + 0.08f, z1 - 0.03f), null, black, null, null, black, black); m.Box(V(x - 0.03f, 0.91f, z0 - 0.02f), V(IX1, 0.95f, z1 + 0.02f), cabTop);
            for (int i = 0; i < 6; i++) { float a = z0 + i * 0.5333f; m.Box(V(x - 0.016f, FL + 0.11f, a + 0.008f), V(x, 0.88f, a + 0.525f), null, cab, cab, cab, cab, cab); m.Box(V(x - 0.036f, 0.62f, a + (i % 2 == 0 ? 0.46f : 0.06f)), V(x - 0.016f, 0.78f, a + (i % 2 == 0 ? 0.48f : 0.08f)), chrome); }
            // the rack: five rows, every pack standing with its face out
            const float ra = 16.0f, rb = 19.2f, ry = 1.28f, rh = 0.98f, rd = 0.16f; m.Box(V(IX1 - rd, ry - 0.03f, ra), V(IX1, ry, rb), boardW); m.Box(V(IX1 - rd, ry + rh, ra), V(IX1, ry + rh + 0.02f, rb), boardW); m.Box(V(IX1 - 0.012f, ry, ra), V(IX1 - 0.010f, ry + rh, rb), null, boardW, null, null, null, null);
            for (int i = 0; i <= 4; i++) { float z = Mathf.Lerp(ra, rb - 0.02f, i / 4f); m.Box(V(IX1 - rd, ry, z), V(IX1, ry + rh, z + 0.02f), boardW); }
            for (int k = 0; k < 7; k++)
            {
                float y = ry + k * 0.14f; if (k > 0) m.Box(V(IX1 - rd + 0.01f, y - 0.008f, ra + 0.02f), V(IX1 - 0.012f, y, rb - 0.02f), boardW);
                for (int b = 0; b < 4; b++) { float a = Mathf.Lerp(ra, rb - 0.02f, b / 4f) + 0.026f, e = Mathf.Lerp(ra, rb - 0.02f, (b + 1) / 4f) - 0.006f; int cell = mrng.Next(16); int left = mrng.Next(3, 6);
                    for (float z = a; z + 0.058f < e; z += 0.0605f) { if (left-- <= 0) { cell = mrng.Next(16); left = mrng.Next(3, 6); } if (MR(0, 1) < 0.05f) continue; float bk = MR(0, 0.012f); g.Box(V(IX1 - rd + 0.014f + bk, y, z), V(IX1 - rd + 0.075f + bk, y + 0.092f, z + 0.057f), null, null, paperC, null, paperC, paperC); float u = (cell % 8) / 8f, v = cell < 8 ? 0.5f : 0f; Pc(g, packs, V(IX1 - rd + 0.0135f + bk, y + 0.046f, z + 0.0285f), Vector3.left, 0.057f, 0.092f, u, v, u + 0.125f, v + 0.5f); } }
                float yy = y; Tone(g, p => Mathf.Lerp(1.05f, 0.45f, Mathf.Clamp01((p.x - IX1 + rd - 0.02f) / 0.06f)) * Mathf.Lerp(0.82f, 1.0f, (p.y - yy) / 0.09f));
            }
            Dept(m, 5, V(IX1 - rd - 0.002f, ry + rh + 0.11f, 17.6f), Vector3.left, 1.9f, 0.18f); m.Box(V(IX1 - rd, ry + rh + 0.02f, ra), V(IX1, ry + rh + 0.21f, rb), null, stTeal, stTeal, null, stTeal, stTeal);
            // on the cabinet: the lottery's machine, a screen of the cameras, coffee of the clerk's own, the phone, a stool before it
            { int o = m.V.Count; m.Box(V(-0.17f, 0f, -0.19f), V(0.17f, 0.10f, 0.19f), black); BoxQ(m, V(-0.04f, 0.22f, 0f), V(0.03f, 0.26f, 0.36f), Quaternion.Euler(0, 0, -16f), black); BoxQ(m, V(-0.056f, 0.224f, 0f), V(0.004f, 0.21f, 0.30f), Quaternion.Euler(0, 0, -16f), K.Glow("gs_lotto", new Color(0.5f, 0.1f, 0.4f), new Color(0.42f, 0.10f, 0.34f), bakes: false)); m.Box(V(-0.171f, 0.03f, -0.08f), V(-0.17f, 0.05f, 0.08f), paperC); SetIn(m, o, V(IX1 - 0.28f, 0.95f, 16.45f), 0f); }
            m.Box(V(IX1 - 0.40f, 0.95f, 17.30f), V(IX1 - 0.12f, 0.97f, 17.55f), black); m.Box(V(IX1 - 0.27f, 0.97f, 17.18f), V(IX1 - 0.22f, 1.25f, 17.67f), black); for (int i = 0; i < 4; i++) Pc(m, K.Glow("gs_cam" + i, new Color(0.3f, 0.34f, 0.3f), new Color(0.16f + 0.06f * i, 0.24f + 0.05f * i, 0.18f + 0.05f * i), bakes: false), V(IX1 - 0.2715f, i < 2 ? 1.18f : 1.05f, 17.31f + (i % 2) * 0.23f), Vector3.left, 0.22f, 0.12f);
            m.Cyl(capR, V(IX1 - 0.36f, 0.95f, 17.95f), 0.042f, 0.10f, 16, false); m.Disc(drinks[0], V(IX1 - 0.36f, 1.035f, 17.95f), 0.040f, 16, true); m.Tube(capR, new[] { V(IX1 - 0.36f, 1.03f, 17.99f), V(IX1 - 0.36f, 1.02f, 18.02f), V(IX1 - 0.36f, 0.98f, 18.02f), V(IX1 - 0.36f, 0.97f, 17.99f) }, 0.007f, 6);
            m.Box(V(IX1 - 0.40f, 0.95f, 18.35f), V(IX1 - 0.18f, 1.0f, 18.55f), boardW); m.Tube(boardW, new[] { V(IX1 - 0.29f, 1.03f, 18.33f), V(IX1 - 0.29f, 1.045f, 18.38f), V(IX1 - 0.29f, 1.045f, 18.52f), V(IX1 - 0.29f, 1.03f, 18.57f) }, 0.018f, 8);
            Factory.Clock(m, V(IX1 - 0.001f, 1.98f, 20.35f - 0.85f), Vector3.left, 0.15f, stRust, boardW);
            K.Put("Clerk's side", m, V(5.9f, 1.0f, 17.6f), t, MapKit.Col.Mesh, 1.6f); K.Put("Smokes", g, V(6.1f, 1.8f, 17.6f), t, MapKit.Col.None, 1f, shadows: false, baked: false, ambient: new Color(0.60f, 0.54f, 0.46f));
            var st = new MB(K); Lathe(st, chrome, V(4.75f, FL, 17.0f), new[] { (0.20f, 0f), (0.20f, 0.012f), (0.05f, 0.04f), (0.028f, 0.06f), (0.028f, 0.60f) }, 24); Lathe(st, stRust, V(4.75f, FL + 0.60f, 17.0f), new[] { (0.02f, 0f), (0.17f, 0.005f), (0.185f, 0.03f), (0.18f, 0.065f), (0.12f, 0.085f), (0.001f, 0.09f) }, 26); K.Put("Stool", st, V(4.75f, 0.5f, 17.0f), t, MapKit.Col.Box, 1.6f);
        }

        // ------------------------------------------------------------------ the coffee bar
        static void CoffeeBar(Transform t)
        {
            var m = new MB(K); var g = new MB(K); var gl = new MB(K); const float z0 = 15.95f, z1 = 20.45f, d = 0.64f, xf = IX0 + d, H = 1.02f;
            m.Box(V(IX0, FL + 0.10f, z0), V(xf - 0.02f, H - 0.05f, z1), cab, null, null, null, cab, cab); m.Box(V(IX0, FL, z0 + 0.03f), V(xf - 0.07f, FL + 0.10f, z1 - 0.03f), black, null, null, null, black, black); m.Box(V(IX0, H - 0.05f, z0 - 0.03f), V(xf + 0.02f, H, z1 + 0.03f), cabTop); m.Box(V(xf + 0.02f, H - 0.043f, z0 - 0.03f), V(xf + 0.027f, H - 0.007f, z1 + 0.03f), chrome);
            for (int i = 0; i < 8; i++) { float w = (z1 - z0) / 8f, a = z0 + i * w; m.Box(V(xf - 0.02f, FL + 0.13f, a + 0.008f), V(xf, H - 0.23f, a + w - 0.008f), cab); m.Box(V(xf - 0.02f, H - 0.21f, a + 0.008f), V(xf, H - 0.07f, a + w - 0.008f), i % 4 == 1 ? black : cab); if (i % 4 != 1) m.Box(V(xf, H - 0.155f, a + w / 2 - 0.07f), V(xf + 0.020f, H - 0.135f, a + w / 2 + 0.07f), chrome); float hz = i % 2 == 0 ? a + w - 0.06f : a + 0.04f; m.Box(V(xf, H - 0.46f, hz), V(xf + 0.020f, H - 0.29f, hz + 0.02f), chrome); }
            // tiles behind it up to the board, the lit menu leaning out over it, a lamp's strip under
            m.Box(V(IX0 + 0.010f, 1.19f, z0), V(IX0 + 0.016f, 1.80f, z1), dadoT, null, null, null, dadoT, dadoT); m.Box(V(IX0, 1.80f, z0), V(IX0 + 0.26f, 1.84f, z1), chrome);
            { int o = m.V.Count; m.Box(V(-0.05f, 0f, -1.80f), V(0f, 0.62f, 1.80f), black); m.Box(V(0f, -0.015f, -1.815f), V(0.012f, 0.0f, 1.815f), chrome); Pc(m, menuB, V(0.0015f, 0.31f, 0f), Vector3.right, 3.56f, 0.59f); var q = Quaternion.Euler(0, 0, -11f); for (int i = o; i < m.V.Count; i++) { m.V[i] = q * m.V[i] + V(IX0 + 0.20f, 1.86f, 18.2f); m.N[i] = q * m.N[i]; } }
            Pc(m, tubeW, V(IX0 + 0.13f, 1.798f, (z0 + z1) / 2), Vector3.down, 0.05f, z1 - z0 - 0.3f);
            // three urns on their stand, cups beside
            m.Box(V(IX0 + 0.08f, H, 16.10f), V(IX0 + 0.50f, H + 0.07f, 17.02f), brushed);
            for (int i = 0; i < 3; i++) { var c = V(IX0 + 0.27f, H + 0.07f, 16.26f + i * 0.30f); Lathe(m, chrome, c, new[] { (0.115f, 0f), (0.122f, 0.012f), (0.118f, 0.03f), (0.118f, 0.36f), (0.124f, 0.37f), (0.110f, 0.40f), (0.05f, 0.425f), (0.02f, 0.43f), (0.02f, 0.45f), (0.03f, 0.46f), (0.001f, 0.47f) }, 26); m.Tube(black, new[] { c + V(0.115f, 0.09f, 0), c + V(0.165f, 0.09f, 0), c + V(0.172f, 0.05f, 0) }, 0.012f, 8); m.Box(c + V(0.135f, 0.095f, -0.008f), c + V(0.15f, 0.135f, 0.008f), i == 2 ? stOrange : black); Pc(m, dept, c + V(0.1235f, 0.24f, 0), Vector3.right, 0.15f, 0.045f, 0.18f, 0.625f, 0.82f, 0.75f); m.Tube(clearAcr2(), new[] { c + V(0.120f, 0.12f, 0.055f), c + V(0.120f, 0.33f, 0.055f) }, 0.006f, 6); }
            for (int i = 0; i < 3; i++) { float z = 17.16f + i * 0.105f; for (int k = 0; k < 3 + i; k++) Lathe(g, i == 1 ? stOrange : paperC, V(IX0 + 0.20f, H + k * 0.028f, z), new[] { (0.034f, 0f), (0.045f, 0.10f), (0.047f, 0.102f) }, 14, true, paperC); }
            // hot dogs turning under their hood
            m.Box(V(IX0 + 0.08f, H, 17.62f), V(IX0 + 0.56f, H + 0.11f, 18.52f), brushed); m.Box(V(IX0 + 0.56f, H + 0.03f, 17.70f), V(IX0 + 0.563f, H + 0.08f, 18.44f), black); foreach (var z in new[] { 17.62f, 18.505f }) m.Box(V(IX0 + 0.08f, H + 0.11f, z), V(IX0 + 0.54f, H + 0.40f, z + 0.015f), brushed); m.Box(V(IX0 + 0.08f, H + 0.40f, 17.62f), V(IX0 + 0.40f, H + 0.42f, 18.52f), brushed);
            for (int i = 0; i < 9; i++) { float x = IX0 + 0.12f + i * 0.048f; m.Tube(chrome, new[] { V(x, H + 0.122f, 17.64f), V(x, H + 0.122f, 18.50f) }, 0.016f, 10); if (i < 8 && i != 5) for (int k = 0; k < 4; k++) if (MR(0, 1) < 0.8f) { float z = 17.68f + k * 0.205f; g.Tube(sausage, new[] { V(x + 0.024f, H + 0.150f, z), V(x + 0.024f, H + 0.153f, z + 0.012f), V(x + 0.024f, H + 0.153f, z + 0.158f), V(x + 0.024f, H + 0.150f, z + 0.17f) }, 0.0135f, 8); } }
            { Vector3 a = V(IX0 + 0.40f, H + 0.42f, 17.635f), b = V(IX0 + 0.555f, H + 0.22f, 17.635f), e = V(0, 0, 0.87f); gl.Quad(clearAcr, b, a, a + e, b + e, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); }
            for (int i = 0; i < 5; i++) { int o = g.V.Count; Lathe(g, bun, Vector3.zero, new[] { (0.004f, -0.075f), (0.022f, -0.066f), (0.027f, -0.04f), (0.027f, 0.04f), (0.022f, 0.066f), (0.004f, 0.075f) }, 10); var q = Quaternion.Euler(90f, 0, 0) * Quaternion.identity; for (int k = o; k < g.V.Count; k++) { g.V[k] = q * g.V[k] + V(IX0 + 0.15f + (i % 3) * 0.06f, H + 0.447f + (i / 3) * 0.045f, 17.9f + (i / 3) * 0.02f); g.N[k] = q * g.N[k]; } }
            // two slushes turning in their barrels
            m.Box(V(IX0 + 0.08f, H, 18.66f), V(IX0 + 0.50f, H + 0.14f, 19.24f), black); m.Box(V(IX0 + 0.08f, H + 0.14f, 18.66f), V(IX0 + 0.18f, H + 0.56f, 19.24f), black); m.Box(V(IX0 + 0.08f, H + 0.56f, 18.66f), V(IX0 + 0.46f, H + 0.68f, 19.24f), boardW); Pc(m, menuB, V(IX0 + 0.4615f, H + 0.62f, 18.95f), Vector3.right, 0.5f, 0.10f, 0.70f, 0.79f, 0.98f, 0.97f);
            for (int i = 0; i < 2; i++) { float z = 18.80f + i * 0.30f; var mat = i == 0 ? slushR : slushB; Drum(m, mat, V(IX0 + 0.18f, H + 0.34f, z), V(IX0 + 0.44f, H + 0.34f, z), 0.115f, 24); Drum(m, chrome, V(IX0 + 0.44f, H + 0.34f, z), V(IX0 + 0.452f, H + 0.34f, z), 0.124f, 24, mat, 0.0f); for (int k = 0; k < 5; k++) { float a = k * 1.2566f + i; BoxQ(m, V(IX0 + 0.455f, H + 0.34f + Mathf.Sin(a) * 0.055f, z + Mathf.Cos(a) * 0.055f), V(0.004f, 0.09f, 0.022f), Quaternion.Euler(a * -57.3f + 30f, 0, 0), i == 0 ? K.Plain("gs_sr2", new Color(0.9f, 0.32f, 0.36f), 0.6f) : K.Plain("gs_sb2", new Color(0.35f, 0.6f, 0.95f), 0.6f)); } m.Box(V(IX0 + 0.452f, H + 0.20f, z - 0.016f), V(IX0 + 0.50f, H + 0.25f, z + 0.016f), black); m.Box(V(IX0 + 0.47f, H + 0.25f, z - 0.007f), V(IX0 + 0.484f, H + 0.31f, z + 0.007f), chrome); }
            // the soda fountain, napkins, sauces, the microwave
            m.Box(V(IX0 + 0.08f, H, 19.36f), V(IX0 + 0.40f, H + 0.72f, 19.98f), boardW, null, boardW, null, boardW, boardW); m.Box(V(IX0 + 0.40f, H + 0.42f, 19.36f), V(IX0 + 0.54f, H + 0.72f, 19.98f), boardW); m.Box(V(IX0 + 0.40f, H, 19.36f), V(IX0 + 0.56f, H + 0.05f, 19.98f), chrome); Pc(m, vendPop, V(IX0 + 0.5415f, H + 0.61f, 19.67f), Vector3.right, 0.56f, 0.19f, 0.06f, 0.70f, 0.72f, 0.95f);
            for (int i = 0; i < 6; i++) { float z = 19.41f + i * 0.103f; m.Box(V(IX0 + 0.541f, H + 0.445f, z - 0.036f), V(IX0 + 0.546f, H + 0.50f, z + 0.036f), new[] { capR, stOrange, slushB, stGold, stTeal, capW }[i]); m.Tube(black, new[] { V(IX0 + 0.47f, H + 0.42f, z), V(IX0 + 0.47f, H + 0.36f, z) }, 0.012f, 8); }
            m.Box(V(IX0 + 0.10f, H, 20.06f), V(IX0 + 0.50f, H + 0.30f, 20.44f), black); m.Box(V(IX0 + 0.50f, H + 0.03f, 20.08f), V(IX0 + 0.505f, H + 0.27f, 20.33f), K.Plain("gs_mw", new Color(0.04f, 0.045f, 0.05f), 0.92f)); m.Box(V(IX0 + 0.505f, H + 0.05f, 20.345f), V(IX0 + 0.53f, H + 0.25f, 20.36f), chrome); Pc(m, cam0(), V(IX0 + 0.5015f, H + 0.24f, 20.40f), Vector3.right, 0.05f, 0.022f);
            g.Box(V(IX0 + 0.42f, H, 17.12f), V(IX0 + 0.54f, H + 0.14f, 17.26f), chrome); g.Box(V(IX0 + 0.541f, H + 0.02f, 17.14f), V(IX0 + 0.545f, H + 0.12f, 17.24f), paperC); foreach (var (z, c) in new[] { (17.36f, capR), (17.44f, stGold), (17.52f, capR) }) Lathe(g, c, V(IX0 + 0.48f, H, z), new[] { (0.026f, 0f), (0.028f, 0.01f), (0.028f, 0.12f), (0.020f, 0.14f), (0.006f, 0.185f), (0.001f, 0.19f) }, 12);
            Tone(g, p => 1f);
            K.Put("Coffee counter", m, V(IX0 + 0.3f, 1.1f, 18.2f), t, MapKit.Col.Mesh, 1.7f); K.Put("Coffee things", g, V(IX0 + 0.3f, 1.2f, 18f), t, MapKit.Col.None, 1f, shadows: true, baked: false, ambient: Amb * 1.05f); K.Put("Coffee glass", gl, V(IX0 + 0.5f, H + 0.3f, 18f), t, MapKit.Col.None, 1f, shadows: false, baked: false);
        }
        static Material clearAcr2() => K.Plain("gs_gauge", new Color(0.16f, 0.08f, 0.04f), 0.9f);

        // ------------------------------------------------------------------ what stands about
        static void Odds(Transform t)
        {
            // the ice cream chest by the right window: a rim, sliding panes, tubs and lollies inside
            var m = new MB(K); var g = new MB(K); var gl = new MB(K); const float xa = 1.42f, xb = 2.42f, za = 15.42f, zb = 16.05f, y1 = 0.98f, yi = 0.80f, r = 0.05f;
            m.Box(V(xa, FL + 0.06f, za), V(xb, y1, zb), boardW, boardW, null, null, boardW, boardW); m.Box(V(xa + 0.03f, FL, za + 0.03f), V(xb - 0.03f, FL + 0.06f, zb - 0.03f), black, black, null, null, black, black);
            foreach (var (a, b) in new[] { (V(xa, y1 - 0.002f, za), V(xb, y1, za + r)), (V(xa, y1 - 0.002f, zb - r), V(xb, y1, zb)), (V(xa, y1 - 0.002f, za + r), V(xa + r, y1, zb - r)), (V(xb - r, y1 - 0.002f, za + r), V(xb, y1, zb - r)) }) m.Box(a, b, null, null, brushed, null, null, null);
            m.Box(V(xa + r, yi, za + r), V(xb - r, yi + 0.005f, zb - r), null, null, coolIn, null, null, null); m.Box(V(xa, yi, za), V(xa + r, y1, zb), coolIn, null, null, null, null, null); m.Box(V(xb - r, yi, za), V(xb, y1, zb), null, coolIn, null, null, null, null); m.Box(V(xa + r, yi, za), V(xb - r, y1, za + r), null, null, null, null, coolIn, null); m.Box(V(xa + r, yi, zb - r), V(xb - r, y1, zb), null, null, null, null, null, coolIn);
            foreach (var (y, s) in new[] { (0.40f, stRust), (0.46f, stOrange), (0.52f, stGold) }) m.Box(V(xa - 0.003f, y, za), V(xb + 0.003f, y + 0.05f, zb + 0.003f), s, s, s, s, s, null);
            for (int i = 0; i < 4; i++) { float a = xa + r + 0.012f + i * 0.222f; m.Box(V(a + 0.212f, yi, za + r), V(a + 0.217f, yi + 0.13f, zb - r), chrome); int cell = mrng.Next(64), kind = mrng.Next(8); for (int k = 0; k < 9; k++) { int o = g.V.Count; if (i % 2 == 0) Pack(g, V(-0.05f, 0, -0.035f), V(0.05f, 0.035f, 0.035f), cell); else { Pc(g, chips, V(0, 0.022f, 0), Vector3.up, 0.10f, 0.15f, kind % 4 * 0.25f, kind < 4 ? 0.5f : 0f, kind % 4 * 0.25f + 0.25f, kind < 4 ? 1f : 0.5f); g.Box(V(-0.05f, 0, -0.075f), V(0.05f, 0.021f, 0.075f), paperC); } SetIn(g, o, V(a + 0.055f + (k % 2) * 0.10f, yi + 0.006f + (k / 6) * 0.04f, za + 0.13f + (k / 2 % 3) * 0.17f), MR(-14f, 14f)); } }
            for (int i = 0; i < 2; i++) { float a = xa + r - 0.005f + i * 0.45f; gl.Quad(clearAcr, V(a, y1 + 0.004f + i * 0.012f, za + r - 0.005f), V(a, y1 + 0.004f + i * 0.012f, zb - r + 0.005f), V(a + 0.46f, y1 + 0.004f + i * 0.012f, zb - r + 0.005f), V(a + 0.46f, y1 + 0.004f + i * 0.012f, za + r - 0.005f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); m.Box(V(a + (i == 0 ? 0.44f : 0f), y1, za + 0.02f), V(a + (i == 0 ? 0.46f : 0.02f), y1 + 0.022f, zb - 0.02f), chrome); }
            Tone(g, p => Mathf.Lerp(0.62f, 1.0f, (p.y - yi) / 0.12f)); K.Put("Ice cream chest", m, V(1.9f, 0.5f, 15.75f), t, MapKit.Col.Mesh, 1.6f); K.Put("Ice creams", g, V(1.9f, 0.7f, 15.75f), t, MapKit.Col.None, 1f, shadows: false, baked: false, ambient: Amb * 1.1f); K.Put("Ice cream glass", gl, V(1.9f, y1, 15.75f), t, MapKit.Col.Solid, 1f, shadows: false, baked: false);
            // the cash machine between the two doors
            var a2 = new MB(K); a2.Box(V(3.30f, FL, 22.72f), V(3.95f, 1.62f, 23.22f), grey, grey, grey, null, null, grey); Pc(a2, atmM, V(3.625f, 0.985f, 22.7185f), Vector3.back, 0.62f, 1.22f); a2.Box(V(3.36f, FL + 0.02f, 22.70f), V(3.89f, 0.36f, 22.72f), steelDoor); K.Put("Cash machine", a2, V(3.6f, 0.9f, 22.95f), t, MapKit.Col.Box, 2f);
            var rs = new MB(K); rs.Box(V(2.35f, 2.30f, IZ1 - 0.03f), V(2.65f, 2.42f, IZ1), K.Plain("restroomsign", new Color(0.1f, 0.25f, 0.6f), 0.5f)); Panel(rs, exit, V(4.8f, 2.385f, IZ1 - 0.035f), Vector3.right, 0.4f, 0.14f); K.Put("Back doors", rs, V(3.6f, 2.3f, IZ1), t, MapKit.Col.None, 2f);
            // two gumball machines by the coolers' end
            var gm = new MB(K); var gb = new MB(K); var gc = new[] { capR, stGold, slushB, capW, stOrange, K.Plain("gs_gumg", new Color(0.12f, 0.6f, 0.2f), 0.7f) };
            for (int i = 0; i < 2; i++)
            {
                var c = V(1.44f + i * 0.36f, FL, 22.98f); Lathe(gm, stRust, c, new[] { (0.15f, 0f), (0.15f, 0.02f), (0.03f, 0.05f), (0.03f, 0.55f), (0.10f, 0.58f), (0.12f, 0.62f), (0.12f, 0.80f), (0.085f, 0.83f) }, 22); gm.Box(c + V(-0.045f, 0.64f, -0.135f), c + V(0.045f, 0.76f, -0.11f), chrome); Drum(gm, chrome, c + V(0, 0.71f, -0.14f), c + V(0, 0.71f, -0.155f), 0.022f, 12);
                var gg = c + V(0, 0.985f, 0); for (int k = 0; k < 130; k++) { float u = MR(-1f, 0.30f), a = MR(0, 6.28f), rr = Mathf.Sqrt(1 - u * u) * 0.135f; Ball(gb, gg + V(Mathf.Cos(a) * rr, u * 0.135f, Mathf.Sin(a) * rr), 0.0145f, gc[mrng.Next(6)]); } gb.Disc(gc[2], gg + V(0, 0.035f, 0), 0.13f, 16, true);
                Lathe(gm, stRust, c + V(0, 1.12f, 0), new[] { (0.09f, 0f), (0.095f, 0.02f), (0.06f, 0.05f), (0.02f, 0.06f), (0.02f, 0.075f), (0.001f, 0.08f) }, 20);
            }
            var gs = new MB(K); for (int i = 0; i < 2; i++) Ball(gs, V(1.44f + i * 0.36f, FL + 0.985f, 22.98f), 0.152f, clearAcr, 24, 14); K.Put("Gumball globes", gs, V(1.6f, 1.1f, 22.98f), t, MapKit.Col.None, 1f, shadows: false, baked: false);
            Tone(gb, p => 1f); K.Put("Gumballs stands", gm, V(1.6f, 0.7f, 22.98f), t, MapKit.Col.Mesh, 1.6f); K.Put("Gumballs", gb, V(1.6f, 1.1f, 22.98f), t, MapKit.Col.Solid, 1f, shadows: true, baked: false, ambient: Amb);
            // magazines on the right wall, leaning in three rows
            var mg = new MB(K); const float mz0 = 21.0f, mz1 = 22.35f; var mm = new MB(K);
            mg.Box(V(IX1 - 0.34f, FL, mz0), V(IX1, FL + 0.10f, mz1), stTeal); foreach (var z in new[] { mz0, mz1 - 0.025f }) mg.Box(V(IX1 - 0.32f, FL + 0.10f, z), V(IX1, 1.12f, z + 0.025f), stTeal);
            for (int k = 0; k < 3; k++) { float y = FL + 0.12f + k * 0.29f, x = IX1 - 0.31f + k * 0.09f; mg.Box(V(x, y, mz0 + 0.025f), V(x + 0.10f, y + 0.012f, mz1 - 0.025f), brushed); mg.Box(V(x - 0.006f, y, mz0 + 0.025f), V(x, y + 0.07f, mz1 - 0.025f), brushed); for (int i = 0; i < 6; i++) { int c = (i + k * 3) % 8; float z = mz0 + 0.14f + i * 0.215f; int o = mm.V.Count; mm.Box(V(0.001f, 0, -0.095f), V(0.014f, 0.27f, 0.095f), paperC); Pc(mm, mags, V(0f, 0.135f, 0), Vector3.left, 0.19f, 0.27f, c % 4 * 0.25f, c < 4 ? 0.5f : 0f, c % 4 * 0.25f + 0.25f, c < 4 ? 1f : 0.5f); var q = Quaternion.Euler(0, 0, -15f); for (int j = o; j < mm.V.Count; j++) { mm.V[j] = q * mm.V[j] + V(x + 0.012f, y + 0.013f, z); mm.N[j] = q * mm.N[j]; } } }
            Tone(mm, p => 1f); K.Put("Magazine rack", mg, V(6.1f, 0.6f, 21.7f), t, MapKit.Col.Mesh, 1.4f); K.Put("Magazines", mm, V(6.1f, 0.7f, 21.7f), t, MapKit.Col.Mesh, 1f, shadows: true, baked: false, ambient: Amb);
            // by the left window: cases of drinks stacked, blue washer fluid, baskets
            var cs = new MB(K); for (int i = 0; i < 3; i++) for (int k = 0; k < 4 - i; k++) { int cell = 8 + (i + k) % 3; Pack(cs, V(-4.9f + i * 0.42f, FL + k * 0.145f, 15.36f), V(-4.9f + i * 0.42f + 0.40f, FL + k * 0.145f + 0.14f, 15.63f), cell); }
            for (int i = 0; i < 9; i++) { var b = V(-3.4f + (i % 5) * 0.19f, FL + (i / 5) * 0.29f, 15.48f); cs.Box(b + V(-0.075f, 0, -0.06f), b + V(0.075f, 0.21f, 0.06f), slushB2()); cs.Box(b + V(-0.05f, 0.21f, -0.04f), b + V(0.05f, 0.25f, 0.04f), slushB2()); cs.Cyl(boardW, b + V(0.02f, 0.25f, 0), 0.02f, 0.03f, 10, true); Pc(cs, products, b + V(0, 0.11f, 0.0605f), Vector3.forward, 0.12f, 0.12f, 0.25f, 0.375f, 0.375f, 0.5f); }
            for (int i = 0; i < 5; i++) { float y = FL + i * 0.035f; foreach (var (a, b) in new[] { (V(-1.95f, y, 15.36f), V(-1.93f, y + 0.22f, 15.64f)), (V(-1.52f, y, 15.36f), V(-1.50f, y + 0.22f, 15.64f)), (V(-1.93f, y, 15.36f), V(-1.52f, y + 0.22f, 15.38f)), (V(-1.93f, y, 15.62f), V(-1.52f, y + 0.22f, 15.64f)) }) if (i == 0) cs.Box(a, b, capR); else cs.Box(V(a.x, b.y - 0.035f, a.z), b, capR); } cs.Box(V(-1.93f, FL + 0.01f, 15.38f), V(-1.52f, FL + 0.02f, 15.62f), capR);
            Tone(cs, p => Mathf.Lerp(0.7f, 1f, Mathf.Clamp01((p.y - FL) / 0.4f))); K.Put("Window stacks", cs, V(-3.4f, 0.4f, 15.5f), t, MapKit.Col.Mesh, 1f, shadows: true, baked: false, ambient: Amb * 0.85f);
            K.Model("WetFloorSign_01", V(1.35f, FL, 17.6f), 30f, 0.62f, t, MapKit.Col.Box, 2f, baked: false, ambient: Amb);
            K.Model("metal_trash_can", V(IX0 + 0.33f, FL, 20.85f), 0f, 0.72f, t, MapKit.Col.Box, 1.5f, keep: "metal_trash_can_rust");
        }
        static Material slushB2() => K.Plain("gs_washer", new Color(0.05f, 0.28f, 0.72f), 0.7f);
        static void Ball(MB m, Vector3 c, float r, Material mat, int A = 7, int B = 4)
        {
            var tr = m.Sub(mat); int o = m.V.Count;
            for (int j = 0; j <= B; j++) for (int i = 0; i <= A; i++) { float a = i * 6.2831853f / A, b = (j / (float)B - 0.5f) * Mathf.PI; var n = V(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)); m.V.Add(c + n * r); m.N.Add(n); m.U.Add(Vector2.zero); }
            for (int j = 0; j < B; j++) for (int i = 0; i < A; i++) { int p = o + j * (A + 1) + i, q = p + A + 1; tr.Add(p); tr.Add(q); tr.Add(p + 1); tr.Add(p + 1); tr.Add(q); tr.Add(q + 1); }
        }
    }
}
