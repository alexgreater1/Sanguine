using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (182, owner: "i took a picture of that building because it doesnt have any interior, and the roof is kind of bugged") the white chapel at the lane's end, to walk into: a porch in the foot of
    // its tower, a nave with pews under an open roof, a stained window over the altar. Drawn with its front at x = 0 facing +x (the tower stands before it to x = 2.6), put there by Town2Places.
    // The spire was a turned shape with four sides, shaded as if it were round, and a heap of snow stuck out of it; the tower's stone band ran across the door.
    public static partial class Snow
    {
        const float CX0 = -10.6f, CXi = -10.3f, CW = 3.4f, CWi = 3.1f, CE = 4.2f, CR = 8.6f, CT = 1.35f, CTi = 1.1f, CF = 2.6f, CH2 = 8.8f;      // back wall (out, in), half the width (out, in), eaves, ridge, half the tower (out, in), its front, its height
        static Transform gChO;
        static void ChapelOpenings()
        {
            Floor(10); Op(false, -0.3f, 0f, -0.78f, 0.78f, 0f, 2.35f, oakDark, floorDark); Op(false, CF - 0.25f, CF, -0.72f, 0.72f, 0f, 2.35f, oakDark, stone);
            foreach (var s in new[] { -1f, 1f }) for (int i = 0; i < 3; i++) { float x = -9.3f + i * 3.1f; Op(true, s > 0 ? CWi : -CW, s > 0 ? CW : -CWi, x, x + 0.9f, 1.4f, 3.1f, oakDark, oakDark); }
        }
        static void ChapelGlass() => GlassOf(gCh, () => { foreach (var s in new[] { -1f, 1f }) for (int i = 0; i < 3; i++) { float x = -9.3f + i * 3.1f; Panes(true, s * (CW + CWi) / 2, x, x + 0.9f, 1.4f, 3.1f, 1, oakDark, across: 3); } });

        static void Chapel() { cur = gChO; Ops = Fl[10]; ChapelOut(); Floor(10); ChapelIn(); }
        static void ChapelOut()
        {
            var g = Group("Chapel walls"); var m = new MB(K); const float X0 = CX0, W = CW, E = CE, T = CT, H = CH2, f = CF; var d = new Dress { Low = stone, High = boardWhite, Split = 0.7f, Rail = boardWhite };
            Side(m, false, 0f, 1f, -W, W, E, d, -0.7f); Side(m, false, X0, -1f, -W, W, E, d, -0.7f); Side(m, true, -W, -1f, X0, 0f, E, d, -0.7f); Side(m, true, W, 1f, X0, 0f, E, d, -0.7f); Gable(m, true, 0f, 1f, -W, W, E, CR, boardWhite, boardWhite, false); Gable(m, true, X0, -1f, -W, W, E, CR, boardWhite, boardWhite, false); Roof(m, true, X0, 0f, -W, W, E, CR, 0.35f, timber, oakDark, 0.32f, 0.4f, 0.3f);
            // the tower: four walls, bands of stone round it (not across the door)
            var dt = new Dress { Low = boardWhite }; Side(m, false, f, 1f, -T, T, H, dt, -0.7f); Side(m, true, -T, -1f, -0.1f, f, H, dt, -0.7f); Side(m, true, T, 1f, -0.1f, f, H, dt, -0.7f); SideX(m, boardWhite, -0.1f, -1f, -T, T, E, H); foreach (var a in new[] { -T, T }) foreach (var x in new[] { f }) Bx(m, boardWhite, x - 0.06f, -0.7f, a - Mathf.Sign(a) * 0.06f, x + 0.045f, H, a + Mathf.Sign(a) * 0.045f);
            foreach (var y in new[] { 0.62f, 5.0f, H - 0.14f }) { const float o = 0.07f, h = 0.14f; foreach (var s in new[] { -1f, 1f }) Bx(m, stone, -0.1f, y, s * T, f + o, y + h, s * (T + o)); if (y < 1f) foreach (var s in new[] { -1f, 1f }) Bx(m, stone, f, y, s * 0.82f, f + o, y + h, s * (T + o)); else Bx(m, stone, f, y, -T - o, f + o, y + h, T + o); if (y > E) Bx(m, stone, -0.1f - o, y, -T - o, -0.1f, y + h, T + o); if (y > 4f && y < 6f) foreach (var s in new[] { -1f, 1f }) SnowOn(m, V(0.4f, y + h, s * T), V(0.4f, y + h, s * (T + o)), V(f + o, y + h, s * (T + o)), V(f + o, y + h, s * T), 0.05f, 0.3f, 0.01f); }
            Bx(m, stone, f, -0.7f, -1.1f, f + 0.7f, -0.02f, 1.1f);
            CapDisc(m, winWarm, V(f + 0.012f, 3.75f, 0), Rt, 0.62f, 32); Hoop(m, oakDark, V(f + 0.02f, 3.75f, 0), Rt, 0.65f, 0.06f, 32, 7); for (int i = 0; i < 4; i++) { float a = i * Mathf.PI / 4; BoxQ(m, V(f + 0.02f, 3.75f, 0), V(0.03f, 1.24f, 0.03f), Quaternion.Euler(a * 57.3f, 0, 0), oakDark); }
            var c = V(f - T, 0, 0); foreach (var (nx, nz) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }) { var q = c + V(nx * (T + 0.012f), 7.15f, nz * (T + 0.012f)); BoxQ(m, q, V(nx != 0 ? 0.02f : 1.1f, 1.5f, nx != 0 ? 1.1f : 0.02f), Quaternion.identity, winWarm); for (int i = 0; i < 6; i++) BoxQ(m, q + V(nx * 0.03f, -0.65f + i * 0.26f, nz * 0.03f), V(nx != 0 ? 0.05f : 1.14f, 0.07f, nx != 0 ? 1.14f : 0.05f), Quaternion.Euler(nz * -22f, 0, nx * 22f), boardWhite); foreach (var s in new[] { -1f, 1f }) BoxQ(m, q + V(nz * s * 0.62f + nx * 0.02f, 0, nx * s * 0.62f + nz * 0.02f), V(nx != 0 ? 0.07f : 0.12f, 1.74f, nx != 0 ? 0.12f : 0.07f), Quaternion.identity, boardWhite); foreach (var s in new[] { -1f, 1f }) BoxQ(m, q + V(nx * 0.02f, s * 0.81f, nz * 0.02f), V(nx != 0 ? 0.07f : 1.36f, 0.12f, nx != 0 ? 1.36f : 0.07f), Quaternion.identity, boardWhite); }
            Spire(m, c + V(0, H, 0));
            Star(m, gold, c + V(0, H + 6.55f, 0), 0.34f); Star(m, gold, c + V(0, H + 6.55f, 0), 0.34f, 90f); m.Tube(iron, new[] { c + V(0, H + 5.9f, 0), c + V(0, H + 6.5f, 0) }, 0.02f, 6); Glow(g, c + V(0, H + 6.55f, 0), 0.9f); Pic(m, Sg("sign_church", 0.1f), V(f + 0.0015f, 1.65f, 1.07f), Rt, 0.30f, 0.38f); Put("Chapel", m, V(-3f, 3f, 0), g, lm: 0.5f);
            La(g, V(f + 1.0f, 3.2f, 0), Warm, 1.2f, 6f); La(g, V(f - T, 7.3f, 1.9f), Warm, 0.8f, 5f); foreach (var s in new[] { -1f, 1f }) La(g, V(-5f, 2.2f, s * (W + 0.7f)), Warm, 0.8f, 5f);
        }
        // a spire on a square tower (its top's middle at `at`): eaves standing out, a flat skirt, then steep, in courses of shingles; four flat sides, snow on the skirt and in streaks up the weather side
        static void Spire(MB m, Vector3 at)
        {
            void Ring(Material q, float r0, float y0, float r1, float y1, float shift = 0f)
            {
                float t = K.TileOf(q), L = Mathf.Sqrt((r0 - r1) * (r0 - r1) + (y1 - y0) * (y1 - y0)); for (int k = 0; k < 4; k++) { var u = Yaw(k * 90f) * Fwd; var s = Yaw(k * 90f) * Rt; var n = (u * (y1 - y0) + Up * (r0 - r1)).normalized; float w = shift + k * 0.37f; Face(m, q, n, at + (u - s) * r0 + Up * y0, at + (u - s) * r1 + Up * y1, at + (u + s) * r1 + Up * y1, at + (u + s) * r0 + Up * y0, V2(w - r0 / t, 0), V2(w - r1 / t, L / t), V2(w + r1 / t, L / t), V2(w + r0 / t, 0)); }
            }
            const float E = 1.70f; Face(m, timber, Vector3.down, at + V(-E, 0, -E), at + V(-E, 0, E), at + V(E, 0, E), at + V(E, 0, -E), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); Ring(oakDark, E, 0f, E, 0.10f);
            // courses: (half width, height) from the eaves up; each a little wider at its foot than the one under it is at its top
            var pr = new List<(float r, float y)> { (E, 0.10f) }; for (int i = 1; i <= 3; i++) pr.Add((Mathf.Lerp(E, 1.12f, i / 3f), 0.10f + 0.62f * Mathf.Pow(i / 3f, 1.15f))); for (int i = 1; i <= 16; i++) pr.Add((Mathf.Lerp(1.12f, 0.035f, i / 16f), 0.72f + 5.4f * i / 16f));
            for (int i = 0; i + 1 < pr.Count; i++) { var (r0, y0) = pr[i]; var (r1, y1) = pr[i + 1]; float lip = i == 0 ? 0f : 0.022f * Mathf.Clamp01(r0 * 2f); if (lip > 0f) Ring(shingle(), r0, y0, r0 + lip, y0 - 0.004f); Ring(i % 2 == 0 ? shingle() : shingle2(), r0 + lip, y0 - 0.004f, r1, y1, i * 0.31f); }
            for (int k = 0; k < 4; k++)
            {
                var u = Yaw(k * 90f) * Fwd; var s = Yaw(k * 90f) * Rt; Vector3 P(float side, float r, float y, float o) => at + u * (r + o) + s * side + Up * (y + o); float R0(float y) { for (int i = 0; i + 1 < pr.Count; i++) if (y <= pr[i + 1].y) return Mathf.Lerp(pr[i].r, pr[i + 1].r, (y - pr[i].y) / (pr[i + 1].y - pr[i].y)); return 0.03f; }
                SnowOn(m, P(-E + 0.03f, E, 0.10f, 0.012f), P(-R0(0.70f) + 0.02f, R0(0.70f), 0.70f, 0.012f), P(R0(0.70f) - 0.02f, R0(0.70f), 0.70f, 0.012f), P(E - 0.03f, E, 0.10f, 0.012f), 0.15f, 0.30f, 0.03f);
                if (k == 1 || k == 2) SnowOn(m, P(-0.95f, R0(0.8f), 0.8f, 0.02f), P(-0.30f, R0(2.9f), 2.9f, 0.02f), P(0.42f, R0(2.4f), 2.4f, 0.02f), P(1.0f, R0(0.8f), 0.8f, 0.02f), 0.055f, 0.22f, 0.01f);
            }
        }
        static Material _sh1, _sh2;
        static Material shingle() => _sh1 != null ? _sh1 : _sh1 = K.Surface("Planks", 0.9f, new Color(0.30f, 0.20f, 0.17f), key: "SpireA");
        static Material shingle2() => _sh2 != null ? _sh2 : _sh2 = K.Surface("Planks", 0.9f, new Color(0.25f, 0.165f, 0.14f), key: "SpireB");

        static void Pew(MB m, float x, float z0, float z1, int k)
        {
            Bx(m, oak, x - 0.20f, 0.41f, z0, x + 0.24f, 0.45f, z1); BoxQ(m, V(x + 0.27f, 0.70f, (z0 + z1) / 2), V(0.035f, 0.56f, z1 - z0), Quaternion.Euler(0, 0, -7f), oak); Bx(m, oak, x + 0.31f, 0.78f, z0, x + 0.44f, 0.80f, z1); Bx(m, oak, x + 0.43f, 0.80f, z0, x + 0.445f, 0.83f, z1); foreach (var z in new[] { z0, z1 - 0.05f }) { Bx(m, oakDark, x - 0.24f, 0f, z, x + 0.34f, 0.62f, z + 0.05f); BoxQ(m, V(x + 0.29f, 0.80f, z + 0.025f), V(0.12f, 0.44f, 0.05f), Quaternion.Euler(0, 0, -7f), oakDark); } Bx(m, oakDark, x + 0.05f, 0.10f, z0, x + 0.08f, 0.41f, z1);
            for (float z = z0 + 0.3f; z < z1 - 0.2f; z += 0.55f) if (R() < 0.6f) m.BoxTurned(V(x + 0.375f, 0.815f, z), V(0.10f, 0.028f, 0.15f), R(-14f, 14f), new[] { redP, leatherG, blueP }[(k + (int)(z * 7f + 40f)) % 3]);
        }
        static void ChapelIn()
        {
            var g = Group("House"); const float h = 3.0f; float ir = CE + (CR - CE) * CWi / CW; cells.Add(("Chapel", WB(new Bounds(V((CXi - 0.3f) / 2, ir / 2, 0), V(-0.3f - CXi, ir, 2 * CWi))))); cells.Add(("Chapel porch", WB(new Bounds(V(1.175f, h / 2, 0), V(2.35f, h, 2 * CTi)))));
            // walls, a ceiling of boards under the rafters, floors
            var w = new MB(K); var d = new Dress { Low = boards, High = plaster, Split = 1.05f, Skirt = oakDark, Rail = oakDark }; Side(w, true, -CWi, 1f, CXi, -0.3f, CE, d); Side(w, true, CWi, -1f, CXi, -0.3f, CE, d); Side(w, false, CXi, 1f, -CWi, CWi, CE, d); Side(w, false, -0.3f, -1f, -CWi, CWi, CE, d); Gable(w, true, CXi, 1f, -CWi, CWi, CE, ir, plaster, oakDark, false); Gable(w, true, -0.3f, -1f, -CWi, CWi, CE, ir, plaster, oakDark, false);
            float t = K.TileOf(boards), L = -0.3f - CXi, sw = Mathf.Sqrt(CWi * CWi + (ir - CE) * (ir - CE)); foreach (var s in new[] { -1f, 1f }) Face(w, boards, V(0, -CWi, -s * (ir - CE)).normalized, V(CXi, CE, s * CWi), V(CXi, ir, 0), V(-0.3f, ir, 0), V(-0.3f, CE, s * CWi), V2(0, 0), V2(sw / t, 0), V2(sw / t, L / t), V2(0, L / t));
            foreach (var x in new[] { -9.95f, -7.30f, -4.20f, -1.15f }) { Strut(w, timber, V(x, CE + 0.06f, -CWi), V(x, CE + 0.06f, CWi), 0.17f); Strut(w, timber, V(x, CE + 0.06f, 0), V(x, ir - 0.05f, 0), 0.14f); foreach (var s in new[] { -1f, 1f }) { Strut(w, timber, V(x, CE - 0.02f, s * (CWi - 0.05f)), V(x, ir - 0.10f, s * 0.02f), 0.15f); Strut(w, timber, V(x, CE + 0.10f, s * 0.12f), V(x, CE + (ir - CE) * 0.52f, s * CWi * 0.44f), 0.10f); Strut(w, timber, V(x, CE - 0.85f, s * (CWi - 0.05f)), V(x, CE + 0.02f, s * (CWi - 0.75f)), 0.11f); Bx(w, timber, x - 0.08f, 1.05f, s * CWi, x + 0.08f, CE, s * (CWi - 0.09f)); } }
            foreach (var y in new[] { 0.36f, 0.72f }) foreach (var s in new[] { -1f, 1f }) Strut(w, timber, V(CXi, Mathf.Lerp(CE, ir, y) - 0.05f, s * CWi * (1f - y)), V(-0.3f, Mathf.Lerp(CE, ir, y) - 0.05f, s * CWi * (1f - y)), 0.10f); Put("Chapel", w, V(-5.3f, 3f, 0), g, lm: 0.8f);
            var p = new MB(K); var dp = new Dress { Low = boards, High = plaster, Split = 1.05f, Skirt = oakDark, Rail = oakDark }; Side(p, true, -CTi, 1f, 0f, 2.35f, h, dp); Side(p, true, CTi, -1f, 0f, 2.35f, h, dp); Side(p, false, 2.35f, -1f, -CTi, CTi, h, dp); Side(p, false, 0.004f - 0.004f, 1f, -CTi, CTi, h, dp); Top(p, boards, 0f, 2.35f, -CTi, CTi, h, false); Bx(p, timber, 0f, h - 0.14f, -0.07f, 2.35f, h - 0.001f, 0.07f);
            // the bell's rope, notices, a bench, a shovel, umbrellas left behind
            p.Tube(ropeM, new[] { V(1.72f, h - 0.001f, 0.72f), V(1.70f, 1.9f, 0.73f), V(1.72f, 0.95f, 0.72f) }, 0.014f, 7); p.Ball(redP, V(1.72f, 1.45f, 0.72f), 0.034f, 10, 8, 4.2f, -1f); p.Ball(ropeM, V(1.72f, 0.93f, 0.72f), 0.032f, 10, 7); Bx(p, oakDark, 0.55f, 1.25f, -CTi, 1.75f, 2.05f, -CTi + 0.03f); int nn = 0; foreach (var (s, x, y, w1, h1) in new[] { ("missing", 0.78f, 1.62f, 0.30f, 0.40f), ("carol", 1.16f, 1.70f, 0.34f, 0.24f), ("frostbite", 1.52f, 1.64f, 0.28f, 0.37f) }) { Pic(p, Sg(s, 0f), V(x, y, -CTi + 0.0335f + nn++ * 0.0005f), Fwd, w1, h1); }
            Bx(p, oak, 0.45f, 0.42f, -CTi, 1.85f, 0.46f, -CTi + 0.32f); foreach (var x in new[] { 0.55f, 1.70f }) Bx(p, oakDark, x, 0f, -CTi + 0.02f, x + 0.05f, 0.42f, -CTi + 0.30f); Bx(p, carpetR, 0.15f, 0f, -0.55f, 2.2f, 0.014f, 0.55f); { p.Tube(oak, new[] { V(0.24f, 0.36f, 0.92f), V(0.14f, 1.35f, 1.04f) }, 0.016f, 8); BoxQ(p, V(0.265f, 0.20f, 0.90f), V(0.05f, 0.40f, 0.34f), Quaternion.Euler(0, 0, 6f), steelDark); } Put("Porch", p, V(1.2f, 1.4f, 0), g, lm: 0.8f);
            var f = new MB(K); Top(f, floorDark, CXi, -0.3f, -CWi, CWi, 0f); Put("Chapel floor", f, V(-5.3f, 0, 0), g, lm: 1.0f, sh: false); f = new MB(K); Top(f, stone, 0f, 2.35f, -CTi, CTi, 0f); Put("Porch floor", f, V(1.2f, 0, 0), g, lm: 1.0f, sh: false);
            Frames(g); foreach (var s in new[] { -1f, 1f }) Leaf(g, V(CF - 0.125f, 0, s * 0.70f), s < 0 ? 0f : 180f, s < 0 ? -86f : 266f, 0.697f, 2.33f, boardRed, false, true);

            var m = new MB(K); const string A = "chapel";
            // the aisle, pews to both sides, every other one with a bow and a lantern at its end
            Bx(m, carpetR, -8.5f, 0f, -0.55f, -0.45f, 0.014f, 0.55f); for (int i = 0; i < 5; i++) { float x = -1.75f - i * 1.12f; foreach (var s in new[] { -1f, 1f }) { Pew(m, x, s > 0 ? 0.72f : -2.62f, s > 0 ? 2.62f : -0.72f, i); if (i % 2 == 0) { Bow(m, wreathBow, V(x + 0.29f, 0.92f, s * 0.70f), V(0, 0, -s), 0.13f); Lantern(m, V(x + 0.05f, 0f, s * 0.60f), 0.30f, A); } } }
            // the platform: a table with a cloth and candles, a lectern with its book open, the advent ring, a small tree, the harmonium beside it
            Bx(m, oak, CXi, 0f, -CWi, -8.5f, 0.18f, CWi); Bx(m, oakDark, -8.5f, 0f, -CWi, -8.47f, 0.19f, CWi); Bx(m, oak, -8.5f, 0f, -0.8f, -8.2f, 0.09f, 0.8f); const float py = 0.18f; Bx(m, linen, -9.95f, py, -0.95f, -9.35f, py + 0.94f, 0.95f); Bx(m, linen, -9.98f, py + 0.94f, -0.98f, -9.32f, py + 0.965f, 0.98f); Bx(m, hatRed, -9.985f, py + 0.3f, -0.24f, -9.315f, py + 0.972f, 0.24f); Garland(m, V(-9.31f, py + 0.92f, -0.93f), V(-9.31f, py + 0.92f, 0.93f), 0.14f, 0.045f, A);
            foreach (var z in new[] { -0.78f, -0.58f, -0.40f, 0.40f, 0.58f, 0.78f }) { float q = Mathf.Abs(z) > 0.7f ? 0.30f : Mathf.Abs(z) > 0.5f ? 0.22f : 0.15f; m.Cyl(brass, V(-9.72f, py + 0.965f, z), 0.04f, 0.02f, 14); Candle(m, V(-9.72f, py + 0.985f, z), q, A, 0.019f); } Star(m, gold, V(-9.72f, py + 1.22f, 0), 0.17f, 90f); m.Cyl(gold, V(-9.72f, py + 0.965f, 0), 0.05f, 0.09f, 12);
            Strut(m, oakDark, V(-8.95f, py, -1.45f), V(-8.95f, py + 1.02f, -1.45f), 0.10f); Bx(m, oakDark, -9.15f, py, -1.65f, -8.75f, py + 0.05f, -1.25f); BoxQ(m, V(-8.95f, py + 1.10f, -1.45f), V(0.42f, 0.035f, 0.52f), Quaternion.Euler(0, 0, 24f), oakDark); foreach (var s in new[] { -1f, 1f }) BoxQ(m, V(-8.955f, py + 1.135f, -1.45f + s * 0.105f), V(0.27f, 0.025f, 0.20f), Quaternion.Euler(s * -5f, 0, 24f), paper);
            { var c = V(-8.95f, py, 1.35f); m.Tube(iron, new[] { c, c + V(0, 0.86f, 0) }, 0.02f, 8); for (int i = 0; i < 3; i++) { var q = Yaw(i * 120f); m.Tube(iron, new[] { c + V(0, 0.16f, 0), c + q * V(0, 0.01f, 0.2f) }, 0.013f, 6); } Hoop(m, needles, c + V(0, 0.90f, 0), Up, 0.23f, 0.055f, 26, 8); for (int i = 0; i < 4; i++) { var q = c + V(0, 0.93f, 0) + Yaw(i * 90f + 45f) * V(0, 0, 0.23f); Candle(m, q, 0.18f - i * 0.028f, A, 0.022f); m.Ball(bauble[i % 2], c + V(0, 0.95f, 0) + Yaw(i * 90f) * V(0, 0, 0.24f), 0.03f, 10, 6, 1f, -1f); } }
            { var tp = V(-9.75f, py, -2.5f); var tr = new MB(K); Pine(tr, tr, tp + V(0, 0.25f, 0), 2.1f, 0.26f, 9, 0.06f); Put2("Chapel tree", tr, tp + V(0, 1.2f, 0), g, Amb * 0.75f); m.Cyl(redP, tp, 0.2f, 0.28f, 18); Trim(m, A, 30, 0.036f, 0.024f, 40, 0.07f); Star(m, gold, tp + V(0, 2.42f, 0), 0.11f, 90f); for (int i = 0; i < 3; i++) Gift(m, tp + V(0.42f, 0, -0.25f + i * 0.33f), V(0.24f, 0.16f + i * 0.04f, 0.22f), i * 40f, i); }
            Upright(m, V(-7.35f, 0f, 2.52f), 180f); Stool(m, V(-7.35f, 0f, 1.95f), 0.48f, oakDark, leatherG);
            // before it all, on two trestles: the box nobody has come for (yet)
            { int o = m.V.Count; foreach (var x in new[] { -0.55f, 0.55f }) { foreach (var z in new[] { -0.22f, 0.22f }) { Strut(m, oakDark, V(x - 0.12f, 0, z), V(x, 0.46f, z * 0.8f), 0.045f); Strut(m, oakDark, V(x + 0.12f, 0, z), V(x, 0.46f, z * 0.8f), 0.045f); } Bx(m, oakDark, x - 0.04f, 0.45f, -0.30f, x + 0.04f, 0.50f, 0.30f); }
              var pr = new[] { (-0.98f, 0.17f), (-0.42f, 0.31f), (0.98f, 0.19f) }; for (int i = 0; i + 1 < pr.Length; i++) foreach (var s in new[] { -1f, 1f }) { var a = V(pr[i].Item1, 0.70f, s * pr[i].Item2); var b = V(pr[i + 1].Item1, 0.70f, s * pr[i + 1].Item2); var dr = b - a; BoxQ(m, (a + b) / 2, V(0.022f, 0.38f, dr.magnitude + 0.01f), Quaternion.LookRotation(dr), oak); BoxQ(m, (a + b) / 2 - V(0, 0, s * 0.016f), V(0.010f, 0.36f, dr.magnitude), Quaternion.LookRotation(dr), linen); }
              foreach (var (x, w2) in new[] { (-0.98f, 0.17f), (0.98f, 0.19f) }) Bx(m, oak, x - 0.011f, 0.51f, -w2, x + 0.011f, 0.89f, w2); m.Tri(linen, V(-0.97f, 0.53f, -0.16f), V(-0.97f, 0.53f, 0.16f), V(-0.42f, 0.53f, 0.30f), V2(0, 0), V2(0, 1), V2(1, 1)); m.Tri(linen, V(-0.97f, 0.53f, -0.16f), V(-0.42f, 0.53f, 0.30f), V(-0.42f, 0.53f, -0.30f), V2(0, 0), V2(1, 1), V2(1, 0)); m.Tri(linen, V(-0.42f, 0.53f, -0.30f), V(-0.42f, 0.53f, 0.30f), V(0.97f, 0.53f, 0.18f), V2(0, 0), V2(0, 1), V2(1, 1)); m.Tri(linen, V(-0.42f, 0.53f, -0.30f), V(0.97f, 0.53f, 0.18f), V(0.97f, 0.53f, -0.18f), V2(0, 0), V2(1, 1), V2(1, 0)); m.Cushion(linen, V(-0.70f, 0.58f, 0), V(0.34f, 0.10f, 0.36f), Quaternion.identity, 0.5f); foreach (var s in new[] { -1f, 1f }) foreach (var x in new[] { -0.45f, 0.45f }) m.Tube(brass, new[] { V(x - 0.09f, 0.72f, s * (0.315f - (x > 0 ? 0.055f : 0f))), V(x - 0.09f, 0.70f, s * (0.355f - (x > 0 ? 0.055f : 0f))), V(x + 0.09f, 0.70f, s * (0.355f - (x > 0 ? 0.055f : 0f))), V(x + 0.09f, 0.72f, s * (0.315f - (x > 0 ? 0.055f : 0f))) }, 0.010f, 6);
              Garland(m, V(-0.9f, 0.90f, 0.24f), V(0.9f, 0.90f, 0.24f), 0.06f, 0.04f, A); m.Turn(o, V(-7.72f, 0f, 0f), 90f); BoxQ(m, V(-7.86f, 0.955f, -2.93f), V(0.56f, 1.92f, 0.03f), Quaternion.Euler(-7f, 0, 0), oak); }
            // garlands along the walls, wreaths between the windows, a wheel of candles over the pews, the numbers of the hymns, the box for the roof
            foreach (var s in new[] { -1f, 1f }) { for (int i = 0; i < 3; i++) { float a = new[] { -9.8f, -7.2f, -4.1f }[i], b = new[] { -7.4f, -4.3f, -1.25f }[i]; Garland(m, V(a, 3.62f, s * (CWi - 0.07f)), V(b, 3.62f, s * (CWi - 0.07f)), 0.24f, 0.055f, A); } foreach (var x in new[] { -7.30f, -4.20f }) Wreath(m, V(x, 2.35f, s * (CWi - 0.12f)), V(0, 0, -s), 0.20f, A); }
            { var c = V(-4.2f, 3.42f, 0); m.Tube(iron, new[] { V(-4.2f, CE - 0.02f, 0), c + V(0, 0.04f, 0) }, 0.012f, 6); Hoop(m, timber, c, Up, 0.62f, 0.035f, 30, 8); for (int i = 0; i < 3; i++) Strut(m, timber, c - Yaw(i * 60f) * V(0, 0, 0.60f), c + Yaw(i * 60f) * V(0, 0, 0.60f), 0.045f); for (int i = 0; i < 8; i++) { var q = c + Yaw(i * 45f + 20f) * V(0, 0.035f, 0.62f); m.Cyl(iron, q, 0.035f, 0.012f, 12); Candle(m, q + V(0, 0.012f, 0), 0.11f, A, 0.017f); } Glow(g, c + V(0, 0.18f, 0), 0.7f); }
            Framed(m, Sg("carol", 0f), V(CXi, 2.35f, 2.1f), Rt, 0.62f, 0.44f, oakDark); Bx(m, oakDark, -0.62f, 0.92f, 1.35f, -0.32f, 1.18f, 1.75f); Bx(m, black, -0.52f, 1.18f, 1.50f, -0.42f, 1.183f, 1.60f); Strut(m, oakDark, V(-0.47f, 0, 1.55f), V(-0.47f, 0.92f, 1.55f), 0.09f); Pic(m, Sg("sign_church", 0f), V(-0.625f, 1.05f, 1.55f), Lt, 0.20f, 0.20f);
            // the window over the altar
            { const float ww = 1.30f, wh = 1.95f; var c = V(CXi, 3.15f, 0); BoxQ(m, c + V(0.02f, 0, 0), V(0.05f, wh + 0.24f, ww + 0.24f), Quaternion.identity, oakDark); PanelN(m, Sg("stained", 1.1f), c + V(0.047f, 0, 0), Rt, ww, wh); foreach (var s in new[] { -1f, 1f }) { Bx(m, oakDark, CXi, c.y - wh / 2 - 0.12f, s * (ww / 2), CXi + 0.11f, c.y + wh / 2 + 0.12f, s * (ww / 2 + 0.12f)); } foreach (var y in new[] { c.y - wh / 2 - 0.12f, c.y + wh / 2 }) Bx(m, oakDark, CXi, y, -ww / 2 - 0.12f, CXi + 0.11f, y + 0.12f, ww / 2 + 0.12f); }
            Put("Chapel things", m, V(-5.3f, 1.2f, 0), g, lm: 0.6f); Hat(g, V(-7.72f, 0.64f, 0.62f), 30f, 20f);
            // light: one lamp that burns, the rest baked
            La(g, V(-4.2f, 3.15f, 0), Warm, 1.35f, 8f, 'S'); La(g, V(-8.6f, 3.4f, 0f), Warm, 0.55f, 5.5f); La(g, V(-1.4f, 3.3f, 0), Warm, 0.45f, 5f); La(g, V(CXi + 0.75f, 3.15f, 0.25f), new Color(1f, 0.38f, 0.30f), 0.55f, 5f); La(g, V(CXi + 0.75f, 2.8f, -0.35f), new Color(0.42f, 0.55f, 1f), 0.5f, 5f); La(g, V(-9.4f, 1.75f, 0f), Candle0, 0.5f, 2.6f); La(g, V(1.2f, 2.5f, 0), Warm, 0.6f, 3.6f); foreach (var i in new[] { 0, 2, 4 }) La(g, V(-1.7f - i * 1.12f, 0.45f, 0f), Candle0, 0.28f, 2.2f);
        }
    }
}
