using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (161) the hospital from outside: its front, the forecourt, the road and what the fog leaves of the rest
    public static partial class Morgue
    {
        // a shape drawn in (z, y), pulled along x from x0 to x1: sides flat, the edge round it in `edge` (corners listed clockwise seen from +x)
        static void Extrude(MB m, Material side, Material edge, (float z, float y)[] p, float x0, float x1)
        {
            float cz = p.Average(q => q.z), cy = p.Average(q => q.y);
            for (int i = 0; i < p.Length; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Length]; var n = V(0, -(b.z - a.z), b.y - a.y); if (n.z * ((a.z + b.z) / 2 - cz) + n.y * ((a.y + b.y) / 2 - cy) < 0) n = -n;
                Face(m, edge, n.normalized, V(x0, a.y, a.z), V(x0, b.y, b.z), V(x1, b.y, b.z), V(x1, a.y, a.z), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                foreach (var (x, s) in new[] { (x0, -1f), (x1, 1f) }) { var c = V(x, cy, cz); Face(m, side, V(s, 0, 0), c, V(x, a.y, a.z), V(x, b.y, b.z), c, V2(0.5f, 0.5f), V2(0, 0), V2(1, 0), V2(0.5f, 0.5f)); }
            }
        }
        // an ambulance, its back at `at` on the road, facing -z
        static void Ambulance(Transform g, Vector3 at)
        {
            var m = new MB(K); const float W = 1.02f;
            Extrude(m, white, white, new[] { (0f, 0.42f), (0f, 2.62f), (-0.1f, 2.70f), (-3.7f, 2.70f), (-3.95f, 2.55f), (-3.95f, 0.42f) }, -W, W);
            Extrude(m, white, white, new[] { (-3.9f, 0.42f), (-3.9f, 2.14f), (-4.35f, 2.10f), (-5.02f, 1.34f), (-5.72f, 1.16f), (-5.86f, 0.98f), (-5.88f, 0.42f) }, -W * 0.97f, W * 0.97f);
            Extrude(m, steelDark, steelDark, new[] { (-5.80f, 0.32f), (-5.80f, 0.62f), (-5.96f, 0.60f), (-5.96f, 0.36f) }, -W, W); Bx(m, steelDark, -W, 0.32f, -0.04f, W, 0.50f, 0.10f);
            // glass: the windscreen, the cab's sides
            Face(m, screenOff, V(0, 0.66f, -0.75f), V(-W * 0.86f, 1.40f, -4.985f), V(-W * 0.80f, 2.03f, -4.425f), V(W * 0.80f, 2.03f, -4.425f), V(W * 0.86f, 1.40f, -4.985f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            foreach (var s in new[] { -1f, 1f })
            {
                float x = s * (W * 0.97f + 0.004f); Face(m, screenOff, V(s, 0, 0), V(x, 1.36f, -4.86f), V(x, 1.98f, -4.36f), V(x, 1.98f, -4.02f), V(x, 1.36f, -4.02f), V2(0, 0), V2(0.4f, 1), V2(1, 1), V2(1, 0)); PanelN(m, amb, V(s * (W + 0.004f), 1.55f, -1.98f), V(s, 0, 0), 2.9f, 1.45f); Bx(m, redP, s * (W + 0.002f), 0.78f, -3.93f, s * W, 0.90f, -0.02f); Bx(m, redP, s * (W * 0.97f + 0.002f), 0.78f, -5.6f, s * W * 0.97f, 0.90f, -3.96f);
                foreach (var z in new[] { -1.15f, -4.75f }) { Drum(m, rubber, V(s * (W - 0.20f), 0.36f, z), V(s * (W + 0.012f), 0.36f, z), 0.36f, 26, steelDark); CapDisc(m, steel, V(s * (W + 0.016f), 0.36f, z), V(s, 0, 0), 0.21f, 20); CapDisc(m, black, V(s * (W + 0.003f), 0.40f, z), V(s, 0, 0), 0.44f, 26, 0.36f); }
                m.Box(V(s * (W * 0.97f + 0.12f) - 0.08f, 1.36f, -4.76f), V(s * (W * 0.97f + 0.12f) + 0.08f, 1.66f, -4.68f), black); CapDisc(m, ledSoft, V(s * 0.74f, 0.86f, -5.885f), Back, 0.12f, 18); Bx(m, redGlow, s * (W - 0.06f) - 0.05f, 1.0f, 0f, s * (W - 0.06f) + 0.05f, 1.35f, 0.012f); PanelN(m, screenOff, V(s * 0.46f, 2.0f, 0.006f), Fwd, 0.62f, 0.62f); m.Tube(chrome, new[] { V(s * 0.12f, 1.2f, 0.0f), V(s * 0.12f, 1.2f, 0.05f), V(s * 0.12f, 1.55f, 0.05f), V(s * 0.12f, 1.55f, 0f) }, 0.012f, 7);
            }
            Bx(m, steelDark, -0.006f, 0.52f, 0f, 0.006f, 2.55f, 0.006f); Bx(m, black, -0.62f, 0.60f, -5.90f, 0.62f, 0.82f, -5.88f);
            // the bar of lamps
            Bx(m, steelDark, -0.78f, 2.70f, -3.72f, 0.78f, 2.74f, -3.36f); for (int i = 0; i < 6; i++) Bx(m, i < 3 ? redGlow : blueGlow, -0.76f + i * 0.255f, 2.74f, -3.70f, -0.52f + i * 0.255f, 2.86f, -3.38f); foreach (var x in new[] { -0.7f, 0.7f }) Bx(m, redGlow, x - 0.12f, 2.44f, 0.0f, x + 0.12f, 2.54f, 0.02f);
            Place(m, 0, at, 0f); Put("Ambulance", m, at + V(0, 1.3f, -3f), g);
        }
        // a tree without leaves: every limb forks into two or three thinner ones
        static void BareTree(MB m, Vector3 p, Vector3 d, float len, float r, int left)
        {
            var q = p + d * len * 0.5f + V(R(-0.06f, 0.06f), 0, R(-0.06f, 0.06f)) * len; var e = p + d * len; m.Tube(bark, new[] { p, q, e }, r, left > 2 ? 7 : 4); if (left == 0) return;
            int n = left > 3 ? 2 : rng.Next(2, 4); for (int i = 0; i < n; i++) { var w = Quaternion.AngleAxis(R(0, 360f), d) * Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized; var nd = (d + w * R(0.45f, 0.85f) + Vector3.up * 0.18f).normalized; BareTree(m, e, nd, len * R(0.62f, 0.84f), r * 0.66f, left - 1); }
        }
        static void HedgeRow(MB m, Vector3 a, Vector3 b, float h, float w)
        {
            float len = (b - a).magnitude; int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.1f)); var q = Quaternion.LookRotation((b - a).normalized); for (int i = 0; i < n; i++) { var c = Vector3.Lerp(a, b, (i + 0.5f) / n); Cushion(m, hedge, c + V(0, h * 0.48f, 0), V(w * R(0.92f, 1.08f), h * R(0.98f, 1.06f), len / n * 1.16f), q * Quaternion.Euler(R(-1.5f, 1.5f), R(-3f, 3f), 0), 0.24f, 20, 8); }
        }
        static void LampPost(Transform g, Vector3 at, float yaw, bool live)
        {
            var m = new MB(K); Lathe(m, frameM, Vector3.zero, new[] { (0.11f, 0f), (0.11f, 0.03f), (0.07f, 0.05f), (0.06f, 0.6f), (0.045f, 4.6f) }, 16); m.Tube(frameM, new[] { V(0, 4.55f, 0), V(0, 4.72f, 0.05f), V(0, 4.78f, 0.9f) }, 0.035f, 10); m.Box(V(-0.13f, 4.75f, 0.55f), V(0.13f, 4.82f, 1.15f), frameM); Place(m, 0, at, yaw); K.Put("Lamp post", m, at + V(0, 2.4f, 0), g, MapKit.Col.Box, 0.4f);
            var q = Quaternion.Euler(0, yaw, 0); var l = at + q * V(0, 4.74f, 0.85f); var gl = new MB(K); gl.Box(V(-0.10f, 4.735f, 0.58f), V(0.10f, 4.75f, 1.12f), lens); Place(gl, 0, at, yaw); K.Put("Lamp lens", gl, l, g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            var la = K.Lamp("Street lamp", LightType.Spot, l, Quaternion.LookRotation(Vector3.down, q * Fwd), Day, live ? 1.5f : 1.3f, 9f, 138f, false, realtime: live, parent: g, bounce: 0.9f); if (live) Pixel(la); FogGlow(l - V(0, 0.15f, 0), 0.8f, Day, 0.10f);
        }

        static void Outside()
        {
            var g = Group("Outside"); const float CY = 3.3f, EY = 3.42f;
            // ---- the building's shell: every opening of both storeys left out
            Ops = Fl[0].Concat(Fl[1].Where(o => !o.NoLine).Select(o => { o.Y0 += UP; o.Y1 += UP; return o; })).ToList();
            var w = new MB(K); Side(w, true, 0f, -1f, -20f, 20f, ROOF, 0.34f, frameM, render, null, null, false); Side(w, false, -20f, -1f, 0f, 27f, ROOF, 0.34f, frameM, render, null, null, false); Side(w, false, 20f, 1f, 0f, 27f, ROOF, 0.34f, frameM, render, null, null, false); Side(w, true, 27f, 1f, -20f, 20f, ROOF, 0.34f, frameM, render, null, null, false); Top(w, asphalt, -20f, 20f, 0f, 27f, ROOF - 0.02f); Put("Shell", w, V(0, 4f, 13.5f), g, lm: 0.7f);
            // dark panels between the upper windows, a teal line under the roof and between the storeys, joints
            var f = new MB(K); void Gap(float a, float b) => Bx(f, frameM, a, UP + 0.72f, -0.03f, b, UP + 2.53f, 0f); Gap(-19.3f, -19.02f); Gap(-16.48f, -15.77f); Gap(-13.23f, -12.52f); Gap(-9.98f, -9.27f); Gap(-6.73f, -6.35f); Gap(6.35f, 6.88f); Gap(9.52f, 9.88f); Gap(12.52f, 13.88f); Gap(16.42f, 16.78f); Gap(19.32f, 19.6f);
            foreach (var (a, b) in new[] { (-19.3f, -6.35f), (6.35f, 19.6f) }) foreach (var y in new[] { UP + 0.68f, UP + 2.53f }) Bx(f, steel, a, y, -0.05f, b, y + 0.04f, 0f);
            Bx(f, renderBand, -20.02f, ROOF - 0.46f, -0.04f, 20.02f, ROOF - 0.28f, 0f); Bx(f, white, -20.05f, ROOF - 0.06f, -0.08f, 20.05f, ROOF + 0.02f, 0.3f); foreach (var (a, b) in new[] { (-20.02f, -5.95f), (5.95f, 20.02f) }) Bx(f, renderBand, a, 3.98f, -0.03f, b, 4.10f, 0f); for (int i = 0; i < 5; i++) Bx(f, frameM, 8.2f + i * 2.4f, 0.34f, -0.004f, 8.215f + i * 2.4f, 3.98f, 0f);
            // the name over the glass, the two canopies
            Bx(f, black, -4.95f, 7.32f, -0.10f, 4.95f, 7.32f + 0.02f, 0f); PanelN(f, front, V(0, 7.80f - 0.12f, -0.115f), Back, 5.9f, 0.645f); Bx(f, frameM, -3.0f, 7.33f, -0.11f, 3.0f, 8.02f, 0f);
            foreach (var (x0, x1, y, sgn) in new[] { (-4.3f, 4.3f, CY, false), (-19.0f, -12.8f, EY, true) }) { Bx(f, white, x0, y, -5.1f, x1, y + 0.30f, 0f); Bx(f, sgn ? redP : renderBand, x0 - 0.02f, y + 0.06f, -5.13f, x1 + 0.02f, y + 0.24f, -5.09f); foreach (var x in new[] { x0, x1 }) Bx(f, sgn ? redP : renderBand, x - 0.03f, y + 0.06f, -5.1f, x + 0.03f, y + 0.24f, 0f); foreach (var x in new[] { x0 + 0.35f, x1 - 0.35f }) { f.Tube(brushed, new[] { V(x, 0.0f, -4.75f), V(x, y, -4.75f) }, 0.085f, 20); f.Cyl(steelDark, V(x, 0f, -4.75f), 0.13f, 0.03f, 20, true); } }
            Bx(f, white, -18.7f, EY + 0.30f, -5.0f, -13.1f, EY + 1.26f, -4.88f); PanelN(f, emergency, V(-15.9f, EY + 0.78f, -5.006f), Back, 5.4f, 0.90f); Put("Front", f, V(0, 4f, -2.5f), g, lm: 0.8f);
            var ld = new MB(K); foreach (var (x, y) in new[] { (-2.8f, CY), (0f, CY), (2.8f, CY), (-17.6f, EY), (-15.9f, EY), (-14.2f, EY) }) foreach (var z in new[] { -3.7f, -1.5f }) CapDisc(ld, lens, V(x, y - 0.004f, z), Vector3.down, 0.09f, 18); K.Put("Canopy lamps", ld, V(-6f, CY, -2.6f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);

            // ---- the ground: road, pavement, what the fog takes
            var r = new MB(K); Top(r, asphalt, -24f, 24f, -19.6f, -5.5f, RD); Put("Road", r, V(0, RD, -12f), g, lm: 0.8f, sh: false); r = new MB(K); foreach (var (a, b) in new[] { (-24f, -20f), (20f, 24f) }) Top(r, paving, a, b, -5.38f, 2f, 0f); Top(r, paving, -20f, 20f, -5.38f, 0f, 0f); foreach (var (a, b) in new[] { (-24f, 24f) }) { Bx(r, kerb, a, RD - 0.1f, -5.5f, b, 0.004f, -5.38f); } Put("Pavement", r, V(0, 0, -2.7f), g, lm: 0.8f, sh: false);
            r = new MB(K); Top(r, asphalt, -60f, -24f, -19.6f, -5.5f, RD); Top(r, asphalt, 24f, 60f, -19.6f, -5.5f, RD); Top(r, grass, -60f, 60f, -60f, -19.6f, RD - 0.02f); Top(r, grass, -60f, -24f, -5.5f, 60f, RD - 0.02f); Top(r, grass, 24f, 60f, -5.5f, 60f, RD - 0.02f); Top(r, grass, -24f, 24f, 2f, 60f, RD - 0.02f); Put("Ground", r, V(0, RD, 0), g, lm: 0.06f, sh: false);
            var p = new MB(K); for (int i = 0; i < 7; i++) FloorMark(p, roadPaint, V(-1.95f + i * 0.65f, RD + 0.003f, -12.4f), 0.36f, 3.4f, 0f); for (float x = -22.8f; x < 23f; x += 3f) if (Mathf.Abs(x) > 3f && (x < -19f || x > -13f)) FloorMark(p, roadPaint, V(x, RD + 0.003f, -12.4f), 1.6f, 0.12f, 0f); foreach (var z in new[] { -5.8f, -11.9f }) FloorMark(p, K.Painted(yellow), V(-15.9f, RD + 0.003f, z), 3.6f, 0.12f, 0f); foreach (var x in new[] { -17.7f, -14.1f }) FloorMark(p, K.Painted(yellow), V(x, RD + 0.003f, -8.85f), 0.12f, 6.2f, 0f); for (int i = 0; i < 5; i++) FloorMark(p, roadPaint, V(8.4f + i * 2.7f, RD + 0.003f, -8.1f), 0.12f, 4.9f, 0f); K.Put("Road paint", p, V(0, RD, -12f), g, MapKit.Col.None, 0.5f, shadows: false);

            // ---- what stands there
            Ambulance(g, V(-15.9f, RD, -6.15f)); K.Model("covered_car", V(9.75f, RD, -8.2f), 0f, 1.42f, g, MapKit.Col.Mesh, 0.7f); K.Model("covered_car", V(17.85f, RD, -8.3f), 180f, 1.46f, g, MapKit.Col.Mesh, 0.5f);
            var o = new MB(K); foreach (var (x0, x1) in new[] { (-12.4f, -6.3f), (6.3f, 19.4f) }) { Bx(o, white, x0, 0f, -1.35f, x1, 0.46f, -0.45f); Bx(o, soil, x0 + 0.06f, 0.44f, -1.29f, x1 - 0.06f, 0.465f, -0.51f); HedgeRow(o, V(x0 + 0.1f, 0.42f, -0.9f), V(x1 - 0.1f, 0.42f, -0.9f), 0.52f, 0.62f); }
            foreach (var x in new[] { -18.35f, -13.45f, -5.2f, 5.2f }) { o.Cyl(x < -10f ? yellow : steel, V(x, 0f, -5.1f), 0.06f, 0.95f, 16, true); o.Cyl(white, V(x, 0.72f, -5.1f), 0.0615f, 0.1f, 16, false); }
            // a bench of oak slats, a bin for the smokers
            foreach (var x in new[] { -8.6f, 8.4f }) { for (int i = 0; i < 4; i++) o.Box(V(x - 0.95f, 0.42f, -2.35f + i * 0.115f), V(x + 0.95f, 0.455f, -2.26f + i * 0.115f), oak); for (int i = 0; i < 3; i++) BoxQ(o, V(x, 0.60f + i * 0.125f, -1.86f + i * 0.02f), V(1.9f, 0.10f, 0.03f), Quaternion.Euler(9f, 0, 0), oak); foreach (var s in new[] { -0.8f, 0.8f }) { o.Box(V(x + s - 0.02f, 0f, -2.33f), V(x + s + 0.02f, 0.42f, -2.27f), frameM); o.Box(V(x + s - 0.02f, 0f, -1.92f), V(x + s + 0.02f, 0.92f, -1.87f), frameM); o.Box(V(x + s - 0.02f, 0.38f, -2.33f), V(x + s + 0.02f, 0.42f, -1.88f), frameM); } } Bin(o, V(5.0f, 0, -1.9f), steelDark, 0.8f); Bin(o, V(-5.0f, 0, -1.9f), steelDark, 0.8f); Bx(o, black, -2.3f, 0.001f, -2.0f, 2.3f, 0.012f, -0.2f);
            // the edges: hedges, a low wall
            HedgeRow(o, V(-23.4f, RD, -5.2f), V(-23.4f, RD, 1.6f), 1.5f, 0.9f); HedgeRow(o, V(23.4f, RD, -5.2f), V(23.4f, RD, 1.6f), 1.5f, 0.9f); HedgeRow(o, V(-23f, 0f, 1.7f), V(-20.2f, 0f, 1.7f), 1.5f, 0.9f); HedgeRow(o, V(20.2f, 0f, 1.7f), V(23f, 0f, 1.7f), 1.5f, 0.9f); HedgeRow(o, V(-24f, RD, -20.1f), V(24f, RD, -20.1f), 1.3f, 0.9f); Bx(o, kerb, -24f, RD - 0.1f, -19.6f, 24f, 0f, -19.45f);
            Put("Forecourt things", o, V(0, 0.5f, -5f), g, lm: 0.6f); WheelChair(g, V(-12.0f, 0, -2.6f), 40f); Gurney(g, V(-17.6f, 0, -3.0f), 12f, 1);
            // barriers across the road, right and left
            var br = new MB(K); foreach (var x in new[] { -22.75f, 22.75f }) { br.Box(V(x - 0.16f, RD, -5.95f), V(x + 0.16f, RD + 1.05f, -5.6f), white); br.Box(V(x - 0.17f, RD + 0.8f, -5.96f), V(x + 0.17f, RD + 0.9f, -5.59f), teal); for (int i = 0; i < 14; i++) br.Box(V(x - 0.03f, RD + 0.88f, -5.95f - (i + 1) * 0.94f), V(x + 0.03f, RD + 0.99f, -5.95f - i * 0.94f), i % 2 == 0 ? redP : white); } Put("Barriers", br, V(0, 0.6f, -12f), g, lm: 0.4f);
            foreach (var (x, z, yaw, live) in new[] { (-9.6f, -5.05f, 180f, false), (6.9f, -5.05f, 180f, false), (18.6f, -5.05f, 180f, false), (-5.6f, -19.25f, 0f, false) }) LampPost(g, V(x, z > -10f ? 0f : RD, z), yaw, live);
            var t = new MB(K); foreach (var (x, z, h) in new[] { (-13f, -23f, 1f), (-3.2f, -24.5f, 1.15f), (4.5f, -22.6f, 0.95f), (14f, -23.8f, 1.1f), (22f, -22.4f, 0.9f), (-22f, -24f, 1.05f), (-26.5f, -3f, 1f), (26.5f, -2f, 1.1f), (-27f, 7f, 1.1f), (27f, 9f, 1f), (-26f, -14f, 0.95f), (27f, -12f, 1.05f) }) BareTree(t, V(x, RD, z), Vector3.up, 1.9f * h, 0.13f * h, 6); { var tg = K.Put("Trees", t, V(0, 4f, -20f), g, MapKit.Col.None, 0.03f, shadows: true, baked: false, ambient: Far); var tr = tg.GetComponent<MeshRenderer>(); UnityEditor.GameObjectUtility.SetStaticEditorFlags(tg, UnityEditor.StaticEditorFlags.ContributeGI); tr.receiveGI = ReceiveGI.LightProbes; }      // (their shadows are baked)
            Horizon(g);
            foreach (var (n, a, b) in new[] { ("Edge blocker W", V(-23.3f, -1f, -20f), V(-22.6f, 9f, 2.4f)), ("Edge blocker E", V(22.6f, -1f, -20f), V(23.3f, 9f, 2.4f)), ("Edge blocker S", V(-24f, -1f, -20.4f), V(24f, 9f, -19.55f)), ("Edge blocker NW", V(-23f, -1f, 1.2f), V(-20f, 9f, 1.9f)), ("Edge blocker NE", V(20f, -1f, 1.2f), V(23f, 9f, 1.9f)) }) Blocker(n, a, b, g);
        }

        // (162) what stands against the sky beyond the hedges: two rows of trees and roofs, poles and their wires along the road
        static void Horizon(Transform g)
        {
            var far = K.Plain("mo_far", new Color(0.10f, 0.095f, 0.10f), 0.1f); var m = new MB(K);
            foreach (var (r, h0, h1, seed) in new[] { (92f, 3.2f, 7.5f, 3), (150f, 7f, 17f, 11) })
            {
                const int N = 720; float Hgt(int i) { i = ((i % N) + N) % N; float a = i / (float)N; float woods = Mathf.PerlinNoise(a * 26f + seed, seed * 1.7f), tops = Mathf.PerlinNoise(a * 190f + seed * 3f, 5.1f), twigs = Mathf.PerlinNoise(a * 900f, seed * 2.3f); float h = Mathf.Lerp(h0, h1, woods) * (0.72f + 0.38f * tops) + 0.9f * twigs; return h; }
                for (int i = 0; i < N; i++) { float a = i * 2f * Mathf.PI / N, b = (i + 1) * 2f * Mathf.PI / N; var p = V(Mathf.Sin(a) * r, RD - 0.4f, Mathf.Cos(a) * r); var q = V(Mathf.Sin(b) * r, RD - 0.4f, Mathf.Cos(b) * r); Face(m, far, -(p + q).normalized, p, p + V(0, Hgt(i), 0), q + V(0, Hgt(i + 1), 0), q, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); }
            }
            // the fields to there
            foreach (var (x0, x1, z0, z1) in new[] { (-200f, 200f, -200f, -60f), (-200f, 200f, 60f, 200f), (-200f, -60f, -60f, 60f), (60f, 200f, -60f, 60f) }) Top(m, far, x0, x1, z0, z1, RD - 0.03f);
            for (int i = -4; i <= 4; i++) { float x = i * 19f + 6f; m.Cyl(far, V(x, RD, -21.6f), 0.11f, 7.4f, 9, true); m.Box(V(x - 0.05f, RD + 6.7f, -22.5f), V(x + 0.05f, RD + 6.82f, -20.7f), far); foreach (var z in new[] { -22.35f, -21.6f, -20.85f }) { m.Cyl(far, V(x, RD + 6.82f, z), 0.04f, 0.14f, 6, true); if (i == 4) continue; var a = V(x, RD + 6.95f, z); var b = a + V(19f, 0, 0); m.Tube(far, Enumerable.Range(0, 9).Select(k => { float t = k / 8f; return Vector3.Lerp(a, b, t) - V(0, 1.7f * t * (1f - t) * 1.6f, 0); }).ToArray(), 0.016f, 4); } }
            // a water tower, far off on the left
            { var c = V(-88f, RD, -62f); m.Cyl(far, c + V(0, 15f, 0), 4.2f, 5.4f, 20, true); Lathe(m, far, c + V(0, 20.4f, 0), new[] { (4.4f, 0f), (0.2f, 2.2f) }, 20); foreach (var s in new[] { V(-3f, 0, -3f), V(3f, 0, -3f), V(-3f, 0, 3f), V(3f, 0, 3f) }) m.Tube(far, new[] { c + s * 1.25f, c + s * 0.9f + V(0, 15f, 0) }, 0.28f, 6); }
            K.Put("Horizon", m, V(0, 3f, 0), g, MapKit.Col.None, 0.03f, shadows: false, baked: false, ambient: Far);
        }
        // the sky with the sun going down (SkyPaint.shader): painted once, again when the sun or the painter changes
        const int SkyVersion = 1;
        static Texture2D DuskSky()
        {
            var root = $"{K.Src}/Textures"; var stamp = $"{root}/sky.txt"; var want = $"{SkyVersion} {ToSun.x:F3} {ToSun.y:F3} {ToSun.z:F3}";
            if (!System.IO.File.Exists(stamp) || System.IO.File.ReadAllText(stamp) != want) { MapTex.PaintSky(root, ToSun, 1f); System.IO.File.WriteAllText(stamp, want); UnityEditor.AssetDatabase.Refresh(); Debug.Log("MAP: the evening sky painted"); }
            return MapTex.SkyTexture(K);
        }

        static void Lights()
        {
            var l = Group("Lights");
            Pixel(K.Lamp("Entrance lamp", LightType.Spot, V(0f, 3.26f, -2.6f), Quaternion.LookRotation(Vector3.down, Fwd), Day, 1.7f, 6.5f, 140f, true, parent: l, bounce: 0.9f)); K.Lamp("Emergency lamp", LightType.Spot, V(-15.9f, 3.38f, -2.6f), Quaternion.LookRotation(Vector3.down, Fwd), Day, 1.7f, 6.5f, 140f, true, realtime: false, parent: l, bounce: 0.9f);
            var sun = K.Lamp("Sun", LightType.Directional, V(0, 30f, 0), Quaternion.LookRotation(-ToSun), SunCol, SunK, 0f, 0f, true, realtime: false, parent: l, bounce: 1f); sun.shadowAngle = 1.6f;      // (162) going down, front left: all of it baked
            K.Lamp("Sign red", LightType.Point, V(-15.9f, 4.2f, -5.9f), Quaternion.identity, Red, 1.4f, 7f, realtime: false, parent: l); K.Lamp("Sign white", LightType.Point, V(0f, 7.6f, -0.9f), Quaternion.identity, Day, 0.8f, 5f, realtime: false, parent: l);
            FogGlow(V(-15.9f, 4.2f, -5.2f), 1.7f, Red, 0.16f); FogGlow(V(-15.9f, 3.0f, -2.6f), 1.4f, Day, 0.08f); FogGlow(V(0f, 3.0f, -2.4f), 1.8f, Day, 0.10f); FogGlow(V(0f, 7.6f, -0.4f), 1.6f, Day, 0.07f);
            // reflections: one a room
            void P(string n, float f, float x0, float x1, float z0, float z1, float h) => Probe(l, "Probe " + n, V((x0 + x1) / 2, f + 1.6f, (z0 + z1) / 2), V(x1 - x0, h, z1 - z0), 128, 2);
            Probe(l, "Probe outside", V(0f, 1.8f, -9f), V(500f, 120f, 500f), 128, 0); Probe(l, "Probe lobby", V(0.6f, 2.4f, 4.6f), V(12f, HT, 11.6f), 256, 2);
            P("emergency", 0, X0, -6.2f, Z0, 11.9f, H); P("wc", 0, 6.2f, 10f, Z0, 6f, H); P("pharmacy", 0, 6.2f, 10f, 6.2f, 11.9f, H); P("mri", 0, 10.2f, X1, Z0, 7.4f, H); P("control", 0, 10.2f, 15f, 7.6f, 11.9f, H); P("supplies", 0, 15.2f, X1, 7.6f, 11.9f, H); P("corridor w", 0, X0, -4f, C0, C1, HC); P("corridor m", 0, -4f, 4f, C0, C1, HC); P("corridor e", 0, 4f, X1, C0, C1, HC);
            { var pc = gG.Find("Lift things/Lift car"); Probe(pc, "Probe lift", V(5.5f, 1.35f, 16.28f), V(2.4f, 2.6f, 2.4f), 128, 4); }      // (goes with it)
            P("mortuary", 0, X0, -7.2f, 15.1f, Z1, H); P("crematory", 0, -7f, 0.3f, 15.1f, Z1, H); P("stair", 0, 0.5f, 3.9f, 15.1f, 22.5f, H); P("laundry", 0, 7.1f, X1, 15.1f, Z1, H); P("ward", UP, X0, -6.2f, Z0, 11.9f, H); P("laboratory", UP, 6.2f, 13.2f, Z0, 11.9f, H); P("director", UP, 13.4f, X1, Z0, 8f, H);
            P("corridor uw", UP, X0, -6f, C0, C1, HC); P("corridor ue", UP, 6f, X1, C0, C1, HC); P("theatre", UP, X0, -8.2f, 15.1f, Z1, H); P("icu", UP, -8f, 0.3f, 15.1f, Z1, H); P("canteen", UP, 7.1f, X1, 15.1f, Z1, H);
        }

        // (not for the bake: also what the game side sets for this map outside; inside it nearly takes the fog away)
        static void Atmosphere(Material sky, bool forBake)
        {
            RenderSettings.skybox = sky; RenderSettings.ambientMode = forBake ? AmbientMode.Skybox : AmbientMode.Flat; RenderSettings.ambientIntensity = 1f; if (!forBake) RenderSettings.ambientLight = FlatAmbient;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = FogUnity; RenderSettings.fogColor = Haze; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; RenderSettings.reflectionIntensity = 1f; RenderSettings.sun = null; if (forBake) DynamicGI.UpdateEnvironment();
        }
    }
}