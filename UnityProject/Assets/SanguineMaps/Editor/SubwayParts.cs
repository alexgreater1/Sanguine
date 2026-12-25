using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    /// <summary>(153) The subway map, its second half: the stairs, the ticket hall, the tunnels and rooms off them, the parked train, what stands about, the lights.</summary>
    public static partial class Subway
    {
        // a bar along a path in the z / y plane, x0..x1 wide, from `lo` to `hi` over the path
        static void Ramp(MB mb, Material m, float x0, float x1, Vector2[] p, float lo, float hi, bool under = false)
        {
            float t = K.TileOf(m), run = 0f;
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector2 a = p[i], b = p[i + 1]; float len = (b - a).magnitude, u0 = run / t, u1 = (run + len) / t; run += len;
                Vector3 A(float x, float h) => V(x, a.y + h, a.x); Vector3 B(float x, float h) => V(x, b.y + h, b.x);
                Face(mb, m, Vector3.up, A(x0, hi), B(x0, hi), B(x1, hi), A(x1, hi), V2(0, u0), V2(0, u1), V2((x1 - x0) / t, u1), V2((x1 - x0) / t, u0));
                if (under) Face(mb, m, Vector3.down, A(x0, lo), B(x0, lo), B(x1, lo), A(x1, lo), V2(0, u0), V2(0, u1), V2((x1 - x0) / t, u1), V2((x1 - x0) / t, u0));
                foreach (var (x, s) in new[] { (x0, -1f), (x1, 1f) }) Face(mb, m, V(s, 0, 0), A(x, lo), A(x, hi), B(x, hi), B(x, lo), V2(u0, lo / t), V2(u0, hi / t), V2(u1, hi / t), V2(u1, lo / t));
            }
            foreach (var (e, n) in new[] { (p[0], p[0] - p[1]), (p[^1], p[^1] - p[^2]) })
                Face(mb, m, V(0, 0, Mathf.Sign(n.x)), V(x0, e.y + lo, e.x), V(x0, e.y + hi, e.x), V(x1, e.y + hi, e.x), V(x1, e.y + lo, e.x), V2(0, 0), V2(0, (hi - lo) / t), V2((x1 - x0) / t, (hi - lo) / t), V2((x1 - x0) / t, 0));
        }

        // ------------------------------------------------------------------ up to the ticket hall: a stair and an escalator side by side in one tiled block
        static void Stairs()
        {
            var g = Group("Stairs");
            const float XM = -0.12f; const int N = 25;
            var st = new MB(K);
            for (int k = 0; k < N; k++)
            {
                float z1 = SZ1 - 0.3f * k, z0 = z1 - 0.3f, y1 = 0.18f * (k + 1), y0 = y1 - 0.18f;
                Top(st, terr, -SX + 0.12f, XM, z0, z1, y1); SideZ(st, conc, z1, 1f, -SX + 0.12f, XM, y0, y1);
                st.Box(V(-SX + 0.14f, y1, z1 - 0.055f), V(XM - 0.02f, y1 + 0.004f, z1 - 0.01f), yellow, yellow, yellow, null, yellow, yellow);
            }
            K.Put("Stair", st, V(-0.9f, 2.2f, -10f), g, MapKit.Col.Mesh, 1f);
            // the block's sides: tiled outside, a parapet over the steps
            Vector2[] line = { V2(-5.9f, 0f), V2(SZ1, 0f), V2(SZ0, MF) };
            var sd = new MB(K);
            foreach (var s in new[] { -1f, 1f })
            {
                float xo = s * SX, xi = s * (SX - 0.12f);
                SlopeX(sd, tile, xo, s, V2(-5.9f, 0), V2(-5.9f, 0.9f), V2(SZ1, 0.9f), V2(SZ1, 0)); SlopeX(sd, tile, xo, s, V2(SZ1, 0), V2(SZ1, 0.9f), V2(SZ0, MF + 0.9f), V2(SZ0, 0)); SideX(sd, tile, xo, s, SZ0 - 0.2f, SZ0, 0, MF);
                SlopeX(sd, tile, xi, -s, V2(-5.9f, 0), V2(-5.9f, 0.9f), V2(SZ1, 0.9f), V2(SZ1, 0)); SlopeX(sd, tile, xi, -s, V2(SZ1, 0), V2(SZ1, 0.9f), V2(SZ0, MF + 0.9f), V2(SZ0, MF));
                SideZ(sd, tile, -5.9f, 1f, Mathf.Min(xo, xi), Mathf.Max(xo, xi), 0f, 0.9f);
                Ramp(sd, green, Mathf.Min(xo, xi) - 0.015f, Mathf.Max(xo, xi) + 0.015f, line, 0.9f, 0.95f, true);
            }
            TiledZ(sd, tile, SZ0 - 0.2f, -1f, -SX, SX, 0f, BEAM + 0.4f);
            K.Put("Stair sides", sd, V(0, 2.2f, -10f), g, MapKit.Col.Mesh, 1f);
            var hr = new MB(K);
            foreach (var x in new[] { -SX + 0.19f, XM - 0.07f }) { hr.Tube(brushed, new[] { V(x, 0.92f, -6.2f), V(x, 0.92f, SZ1), V(x, MF + 0.92f, SZ0), V(x, MF + 0.92f, SZ0 - 0.4f) }, 0.021f, 8); if (x > -1f) for (int k = 0; k < 6; k++) { float z = Mathf.Lerp(SZ1, SZ0, k / 5f); hr.Cyl(brushed, V(x, StairY(z), z), 0.016f, 0.9f, 6); } }
            // a cupboard's door and a pay phone on the block's south end
            hr.Box(V(-0.95f, 0.02f, SZ0 - 0.225f), V(-0.05f, 2.05f, SZ0 - 0.2f), green); hr.Box(V(-0.17f, 1.0f, SZ0 - 0.27f), V(-0.12f, 1.05f, SZ0 - 0.22f), brushed);
            hr.Box(V(0.6f, 1.0f, SZ0 - 0.42f), V(1.0f, 1.75f, SZ0 - 0.2f), stain); hr.Box(V(0.66f, 1.1f, SZ0 - 0.44f), V(0.94f, 1.68f, SZ0 - 0.42f), black); hr.Tube(black, new[] { V(0.7f, 1.62f, SZ0 - 0.47f), V(0.7f, 1.36f, SZ0 - 0.47f) }, 0.026f, 8); hr.Tube(steelDark, new[] { V(0.7f, 1.36f, SZ0 - 0.47f), V(0.74f, 1.0f, SZ0 - 0.46f), V(0.82f, 0.86f, SZ0 - 0.43f), V(0.9f, 1.05f, SZ0 - 0.4f) }, 0.008f, 5);
            PanelN(hr, voltage, V(-0.5f, 1.6f, SZ0 - 0.232f), Vector3.back, 0.3f, 0.23f);
            K.Put("Stair rails", hr, V(-0.9f, 2.4f, -10f), g, MapKit.Col.Mesh, 0.7f);

            // the escalator: skirts, panels, handrails; its steps each an object of their own (the game side can run them)
            var es = new MB(K); Vector2[] ep = { V2(-5.5f, 0f), V2(SZ1, 0f), V2(SZ0, MF), V2(-15f, MF) };
            foreach (var (x0, x1) in new[] { (XM, 0.20f), (1.41f, SX - 0.12f) })
            {
                Ramp(es, stain, x0, x1, ep, -0.34f, 0.34f); Ramp(es, brushed, (x0 + x1) / 2 - 0.03f, (x0 + x1) / 2 + 0.03f, ep, 0.34f, 0.88f); Ramp(es, rubber, (x0 + x1) / 2 - 0.055f, (x0 + x1) / 2 + 0.055f, ep, 0.88f, 0.95f, true);
            }
            foreach (var (za, zb, y) in new[] { (SZ1, -5.62f, 0f), (-14.88f, SZ0, MF) })
            { es.Box(V(0.2f, y, za), V(1.41f, y + 0.008f, zb), null, null, comb, null, comb, comb); float ze = y > 1f ? zb - 0.05f : za + 0.05f; es.Box(V(0.2f, y + 0.008f, Mathf.Min(ze, y > 1f ? zb : za)), V(1.41f, y + 0.012f, Mathf.Max(ze, y > 1f ? zb : za)), null, null, yellow, null, yellow, yellow); }
            K.Put("Escalator", es, V(0.8f, 2.3f, -10f), g, MapKit.Col.Mesh, 0.9f);
            // (154) one step more than slots: they run (the game side moves them), one always on its way back under the floor; see StepY
            const int M = 19; float d = (SZ1 - SZ0) / M; const float rz = 0.31f;
            var steps = Group("Escalator steps", g);
            for (int k = 0; k <= M; k++)
            {
                float z1 = SZ1 - d * (k - 1), z0 = z1 - d, y = StepY(k - 1); var mb = new MB(K);
                mb.Box(V(0.21f, y - rz, z0), V(1.40f, y, z1), steelDark, steelDark, treads, steelDark, treads, steelDark);
                foreach (var x in new[] { 0.21f, 1.37f }) mb.Box(V(x, y, z0), V(x + 0.03f, y + 0.003f, z1), null, null, yellow, null, null, null); mb.Box(V(0.21f, y, z1 - 0.03f), V(1.40f, y + 0.003f, z1), null, null, yellow, null, yellow, null);
                K.Put($"Escalator step {k}", mb, V(0.805f, y, (z0 + z1) / 2), steps, MapKit.Col.Solid, 0.8f, shadows: false, baked: false, ambient: Amb * 1.5f);
            }
            Marker("Escalator foot", V(0.805f, 0f, SZ1), g); Marker("Escalator top", V(0.805f, MF, SZ0), g);
            // over the foot of the stairs: what is up there, the way out
            var sg = new MB(K); Board(sg, hangE, hangE, V(0, 2.95f, -5.25f), 2.3f, 0.43f, 3.7f);
            sg.Box(V(-1.72f, 1.2f, -5.89f), V(-1.7f, 1.25f, -5.88f), black);
            PanelN(sg, escal, V(SX + 0.008f, 1.25f, -7.6f), Vector3.right, 0.6f, 0.45f);
            K.Put("Stair signs", sg, V(0, 2.9f, -5.25f), g, MapKit.Col.None, 1.6f, shadows: false);
        }

        // a sign hung on two rods, read from both sides (along z)
        static void Board(MB mb, Material front, Material back, Vector3 c, float w, float h, float ceil)
        {
            mb.Box(c + V(-w / 2 - 0.02f, -h / 2 - 0.02f, -0.035f), c + V(w / 2 + 0.02f, h / 2 + 0.02f, 0.035f), black);
            PanelN(mb, front, c + V(0, 0, -0.038f), Vector3.back, w, h); PanelN(mb, back, c + V(0, 0, 0.038f), Vector3.forward, w, h);
            foreach (var x in new[] { -w * 0.36f, w * 0.36f }) mb.Tube(steelDark, new[] { c + V(x, h / 2, 0), V(c.x + x, ceil, c.z) }, 0.012f, 6);
        }

        // ------------------------------------------------------------------ the ticket hall's shell
        static void Mezzanine()
        {
            var g = Group("Ticket hall");
            var fl = new MB(K);
            Top(fl, terr, -WX, WX, Z0, -20f, MF); Top(fl, terr, -WX, WX, -20f, SZ0, MF); Top(fl, terr, -WX, -SX, SZ0, MN, MF); Top(fl, terr, SX, WX, SZ0, MN, MF); Top(fl, terr, -SX, SX, HZ, MN, MF);
            Top(fl, terr, -2f, 2f, -26.3f, Z0, MF);
            K.Put("Hall floor", fl, V(0, MF, -15f), g, MapKit.Col.Mesh, 1.1f);
            var w = new MB(K);
            foreach (var s in new[] { -1f, 1f }) { TiledX(w, tileMezz, s * WX, -s, Z0, -15f, MF, MC); TiledX(w, tileMezz, s * WX, -s, -15f, MN, MF, MC); }
            TiledZ(w, tileMezz, MN, -1f, -WX, WX, MF, MC);
            TiledZ(w, tileMezz, Z0, 1f, -WX, -2f, MF, MC); TiledZ(w, tileMezz, Z0, 1f, 2f, WX, MF, MC); SideZ(w, tileMezz, Z0, 1f, -2f, 2f, MF + 2.4f, MC);
            K.Put("Hall walls", w, V(0, 6f, -15f), g, MapKit.Col.Mesh, 1f);
            var c = new MB(K);
            Top(c, plaster, -WX, WX, Z0, MN, MC, false);
            for (float z = -23.4f; z < -5f; z += 3.6f) c.Box(V(-WX, MC - 0.28f, z - 0.16f), V(WX, MC, z + 0.16f), plaster, plaster, null, plaster, plaster, plaster);

            K.Put("Hall ceiling", c, V(0, MC, -15f), g, MapKit.Col.Mesh, 0.7f);
            // round the stairs' hole: a low tiled wall
            var p = new MB(K);
            foreach (var s in new[] { -1f, 1f })
            {
                float a = s * SX, b = s * (SX + 0.18f); SideX(p, tileMezz, b, s, SZ0, HZ + 0.18f, MF, MF + 0.95f); SideX(p, tileMezz, a, -s, SZ0, HZ, MF - 0.01f, MF + 0.95f);
                p.Box(V(Mathf.Min(a, b) - 0.02f, MF + 0.95f, SZ0 - 0.02f), V(Mathf.Max(a, b) + 0.02f, MF + 1.0f, HZ + 0.2f), green); SideZ(p, tileMezz, SZ0, -1f, Mathf.Min(a, b), Mathf.Max(a, b), MF, MF + 0.95f);
            }
            SideZ(p, tileMezz, HZ + 0.18f, 1f, -SX - 0.18f, SX + 0.18f, MF, MF + 0.95f); SideZ(p, tileMezz, HZ, -1f, -SX, SX, MF - 0.01f, MF + 0.95f); p.Box(V(-SX, MF + 0.95f, HZ - 0.02f), V(SX, MF + 1.0f, HZ + 0.2f), green);
            K.Put("Stairwell wall", p, V(0, 5f, -9.8f), g, MapKit.Col.Mesh, 1f);
            // the stair to the street behind its gate: goes up into the dark
            var s2 = new MB(K);
            for (int k = 0; k < 14; k++) { float z1 = -26.3f - 0.3f * k, z0 = z1 - 0.3f, y1 = MF + 0.18f * (k + 1); Top(s2, conc, -2f, 2f, z0, z1, y1); SideZ(s2, conc, z1, 1f, -2f, 2f, y1 - 0.18f, y1); }
            foreach (var s in new[] { -1f, 1f }) { SlopeX(s2, tileMezz, s * 2f, -s, V2(Z0, MF), V2(Z0, MF + 2.4f), V2(-30.5f, MF + 4.92f), V2(-30.5f, MF + 2.5f)); }
            float tt = K.TileOf(plaster); Face(s2, plaster, Vector3.down, V(-2, MF + 2.4f, Z0), V(-2, MF + 4.92f, -30.5f), V(2, MF + 4.92f, -30.5f), V(2, MF + 2.4f, Z0), V2(0, 0), V2(0, 5f / tt), V2(4f / tt, 5f / tt), V2(4f / tt, 0));
            SideZ(s2, night, -30.45f, 1f, -2f, 2f, MF + 2.4f, MF + 4.95f);
            K.Put("Street stair", s2, V(0, 6f, -28f), g, MapKit.Col.Mesh, 0.6f);
            var gt = new MB(K);
            for (int i = 0; i <= 28; i++) { float x = -1.96f + i * 0.14f; gt.Box(V(x - 0.011f, MF, -26.06f), V(x + 0.011f, MF + 2.4f, -26.04f), steelDark); }
            for (int i = 0; i < 14; i++) for (int j = 0; j < 4; j++) foreach (var e in new[] { 0f, 1f }) { float x = -1.96f + i * 0.28f, y = MF + 0.15f + j * 0.56f; Strut(gt, steelDark, V(x + e * 0.28f, y, -26.03f), V(x + (1 - e) * 0.28f, y + 0.5f, -26.03f), 0.012f); }
            gt.Box(V(-2f, MF + 2.34f, -26.1f), V(2f, MF + 2.42f, -26f), steelDark); gt.Box(V(-0.06f, MF + 1.0f, -26.02f), V(0.06f, MF + 1.14f, -25.97f), brushed);
            K.Put("Street gate", gt, V(0, MF + 1.2f, -26.04f), g, MapKit.Col.Box, 0.5f);
            var sg = new MB(K); sg.Box(V(-0.62f, MF + 2.45f, -25.98f), V(0.62f, MF + 2.72f, -25.9f), black); PanelN(sg, exit, V(0, MF + 2.585f, -25.895f), Vector3.forward, 0.66f, 0.25f);
            Board(sg, hangU, hangD, V(0f, MF + 2.26f, -14.9f), 1.9f, 0.475f, MC);
            K.Put("Hall signs", sg, V(0, 7f, -20f), g, MapKit.Col.None, 1.5f, shadows: false);
        }

        // a slatted bench with iron arms, its long side along x before turning
        static void Bench(Transform g, Vector3 at, float yaw)
        {
            var mb = new MB(K); var q = Quaternion.Euler(0, yaw, 0);
            void B(Vector3 c, Vector3 s, Material m, float tilt = 0f) => BoxQ(mb, at + q * c, s, q * Quaternion.Euler(tilt, 0, 0), m);
            for (int i = 0; i < 4; i++) B(V(0, 0.44f, -0.17f + i * 0.115f), V(1.9f, 0.03f, 0.1f), wood);
            for (int i = 0; i < 3; i++) B(V(0, 0.60f + i * 0.13f, -0.25f - i * 0.02f), V(1.9f, 0.1f, 0.028f), wood, -8f);
            foreach (var x in new[] { -0.93f, -0.31f, 0.31f, 0.93f }) { B(V(x, 0.21f, 0f), V(0.05f, 0.42f, 0.42f), steelDark); B(V(x, 0.66f, 0f), V(0.05f, 0.04f, 0.46f), steelDark); B(V(x, 0.64f, -0.23f), V(0.05f, 0.46f, 0.05f), steelDark); }
            K.Put("Bench", mb, at + Vector3.up * 0.45f, g, MapKit.Col.Mesh, 1.1f);
        }

        // ------------------------------------------------------------------ the tunnels
        static void Tunnels()
        {
            var g = Group("Tunnels"); int no = 0;
            foreach (var d in new[] { -1f, 1f }) foreach (var s in new[] { -1f, 1f })
            {
                foreach (var (p, q) in new[] { (26f, 38f), (38f, 50f), (50f, TE) })
                {
                    float a = Mathf.Min(d * p, d * q), b = Mathf.Max(d * p, d * q); var mb = new MB(K);
                    SideX(mb, concDark, s * WX, -s, a, b, TB, TC); Top(mb, concDark, Mathf.Min(s * IN, s * WX), Mathf.Max(s * IN, s * WX), a, b, TC, false);
                    if (d > 0 && p < XP0 && q > XP1) { SideX(mb, concDark, s * IN, s, a, XP0, TB, TC); SideX(mb, concDark, s * IN, s, XP1, b, TB, TC); SideX(mb, concDark, s * IN, s, XP0, XP1, TB + 2.3f, TC); }
                    else SideX(mb, concDark, s * IN, s, a, b, TB, TC);
                    // ribs
                    for (float z = Mathf.Ceil((a + 0.1f) / 2.6f) * 2.6f; z < b; z += 2.6f)
                    {
                        if (d > 0 && z > XP0 - 0.15f && z < XP1 + 0.15f) { mb.Box(V(Mathf.Min(s * (WX - 0.12f), s * WX), TB, z - 0.09f), V(Mathf.Max(s * (WX - 0.12f), s * WX), TC, z + 0.09f), rust); continue; }
                        mb.Box(V(Mathf.Min(s * (WX - 0.12f), s * WX), TB, z - 0.09f), V(Mathf.Max(s * (WX - 0.12f), s * WX), TC, z + 0.09f), rust); mb.Box(V(Mathf.Min(s * IN, s * (IN + 0.12f)), TB, z - 0.09f), V(Mathf.Max(s * IN, s * (IN + 0.12f)), TC, z + 0.09f), rust);
                        mb.Box(V(Mathf.Min(s * IN, s * WX), TC - 0.18f, z - 0.09f), V(Mathf.Max(s * IN, s * WX), TC, z + 0.09f), rust);
                    }
                    K.Put($"Tunnel {no++}", mb, V(s * TX, 1f, (a + b) / 2), g, MapKit.Col.Mesh, 0.6f);
                }
                // cables sagging from bracket to bracket, a pipe, lamps, a cabinet or two
                var t = new MB(K); float x = s * WX, n = -s;
                for (int k = 0; k < 5; k++)
                {
                    var pts = new List<Vector3>(); float y = 1.0f + k * 0.13f;
                    for (float z = 26f; z <= TE + 0.01f; z += 1.3f) { bool sag = Mathf.RoundToInt((z - 26f) / 1.3f) % 2 == 1; pts.Add(V(x + n * (0.17f + 0.01f * (k % 2)), y - (sag ? R(0.02f, 0.07f) : 0f), d * z)); }
                    t.Tube(k == 3 ? cableRed : cable, pts, k == 0 ? 0.03f : 0.02f, 6);
                }
                for (float z = 26f; z < TE; z += 2.6f) t.Box(V(Mathf.Min(x, x + n * 0.2f), 0.92f, d * z - 0.015f), V(Mathf.Max(x, x + n * 0.2f), 1.62f, d * z + 0.015f), steelDark);
                t.Tube(pipe, new[] { V(x + n * 0.2f, 2.55f, d * 26f), V(x + n * 0.2f, 2.55f, d * TE) }, 0.075f, 8);
                foreach (var z in new[] { 33.8f, 54.6f }) { t.Box(V(Mathf.Min(x, x + n * 0.3f), -0.35f, d * z - 0.35f), V(Mathf.Max(x, x + n * 0.3f), 0.75f, d * z + 0.35f), steel); PanelN(t, voltage, V(x + n * 0.306f, 0.35f, d * z), V(n, 0, 0), 0.3f, 0.23f); }
                K.Put($"Tunnel lines {(d < 0 ? "S" : "N")}{(s < 0 ? "W" : "E")}", t, V(x, 1.2f, d * 44f), g, MapKit.Col.None, 0.5f, shadows: false);
                var e = new MB(K); SideZ(e, darkness, d * (TE - 0.02f), -d, Mathf.Min(s * IN, s * WX), Mathf.Max(s * IN, s * WX), TB - 0.2f, TC); K.Put($"Tunnel end {(d < 0 ? "S" : "N")}{(s < 0 ? "W" : "E")}", e, V(s * TX, 1f, d * TE), g, MapKit.Col.Mesh, 0.1f, shadows: false);
                // signals: green where nothing is in the way, red before the parked train
                bool redOn = s > 0; float sz = d * 29.4f; var sg = new MB(K);
                sg.Box(V(Mathf.Min(x + n * 0.1f, x + n * 0.34f), 1.75f, sz - 0.16f), V(Mathf.Max(x + n * 0.1f, x + n * 0.34f), 2.4f, sz + 0.16f), black); sg.Box(V(Mathf.Min(x, x + n * 0.1f), 1.95f, sz - 0.05f), V(Mathf.Max(x, x + n * 0.1f), 2.1f, sz + 0.05f), steelDark);
                foreach (var (y, mt) in new[] { (2.24f, redOn ? lensRed : tubeDead), (1.92f, redOn ? tubeDead : lensGreen) }) { Drum(sg, black, V(x + n * 0.22f, y, sz - d * 0.16f), V(x + n * 0.22f, y, sz - d * 0.3f), 0.1f, 14, black, 0.085f); CapDisc(sg, mt, V(x + n * 0.22f, y, sz - d * 0.168f), V(0, 0, -d), 0.085f, 14); }
                K.Put("Signal", sg, V(x + n * 0.2f, 2.1f, sz), g, MapKit.Col.Mesh, 0.5f);
            }
            var tg = new MB(K); PanelN(tg, tagR, V(-WX + 0.02f, 0.05f, 37.7f), Vector3.right, 1.9f, 0.95f); PanelN(tg, grafC, V(IN + 0.02f, 0.4f, 40.3f), Vector3.right, 2.1f, 0.92f); PanelN(tg, grafA, V(WX - 0.02f, 0.1f, -35.1f), Vector3.left, 2.2f, 0.96f); PanelN(tg, tagW, V(-IN - 0.02f, 0.5f, -31.2f), Vector3.left, 1.7f, 0.85f); PanelN(tg, tagB, V(-WX + 0.02f, 0.2f, -40.3f), Vector3.right, 1.7f, 0.85f);
            K.Put("Tunnel paint", tg, V(0, 0, 0), g, MapKit.Col.None, 1f, shadows: false);
        }

        // ------------------------------------------------------------------ the cross passage between the tunnels: somebody has been living here
        static void CrossPassage()
        {
            var g = Group("Cross passage"); float y1 = TB + 2.3f; var w = new MB(K);
            SideZ(w, concDark, XP0, 1f, -IN, IN, TB, y1); SideZ(w, concDark, XP1, -1f, -IN, IN, TB, y1); Top(w, concDark, -IN, IN, XP0, XP1, y1, false); Top(w, concDark, -IN, IN, XP0, XP1, TB);
            K.Put("Cross passage", w, V(0, 0, 46.2f), g, MapKit.Col.Mesh, 1f);
            var m = new MB(K);
            m.Box(V(-0.6f, TB, XP1 - 0.86f), V(1.3f, TB + 0.15f, XP1 - 0.04f), mattress); BoxQ(m, V(1.0f, TB + 0.2f, XP1 - 0.42f), V(0.4f, 0.1f, 0.55f), Quaternion.Euler(0, 12f, 4f), plasterGreen); BoxQ(m, V(0.0f, TB + 0.17f, XP1 - 0.46f), V(1.0f, 0.05f, 0.72f), Quaternion.Euler(2f, 7f, 0f), newsRed);
            for (int i = 0; i < 5; i++) m.Cyl(white, V(-1.1f + R(-0.16f, 0.16f), TB, XP1 - 0.3f + R(-0.14f, 0.14f)), 0.022f, R(0.04f, 0.12f), 8);
            PanelN(m, tagR, V(-0.1f, TB + 1.35f, XP0 + 0.012f), Vector3.forward, 1.7f, 0.85f); PanelN(m, tagB, V(1.9f, TB + 1.3f, XP1 - 0.012f), Vector3.back, 1.3f, 0.65f);
            K.Put("Camp", m, V(0, TB + 0.4f, 46.4f), g, MapKit.Col.Mesh, 1.2f);
            K.Model("cardboard_box_01", V(2.2f, TB, XP1 - 0.4f), 24, 0.45f, g, MapKit.Col.Box); K.Model("plastic_crate_01", V(-1.8f, TB, XP1 - 0.38f), -12, 0.34f, g, MapKit.Col.Box); K.Model("trashbag", V(-2.6f, TB, XP1 - 0.45f), 70, 0.5f, g, MapKit.Col.Box); K.Model("Barrel_01", V(2.9f, TB, XP0 + 0.45f), 0, 0.9f, g, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ the parked train: two cars, doors open on the platform's side
        static void Train()
        {
            var g = Group("Parked train");
            Car(g, "Car 1", TX, -6.2f, true, false, false);
            Car(g, "Car 2", TX, 9.7f, false, true, true);
            var b = new MB(K);                                            // from car to car: a plate, chains
            b.Box(V(TX - 0.45f, -0.05f, 9.25f), V(TX + 0.45f, 0.004f, 9.75f), comb);
            foreach (var s in new[] { -1f, 1f }) foreach (var y in new[] { 0.5f, 0.95f }) b.Tube(steelDark, new[] { V(TX + s * 0.5f, y, 9.3f), V(TX + s * 0.5f, y - 0.05f, 9.5f), V(TX + s * 0.5f, y, 9.7f) }, 0.012f, 6);
            b.Box(V(TX - 0.12f, -0.55f, 9.0f), V(TX + 0.12f, -0.3f, 10.0f), rustDark);
            K.Put("Gangway", b, V(TX, 0.2f, 9.5f), g, MapKit.Col.Mesh, 0.7f);
            MapToken.Make(K, V(6.32f, 0.925f, 24.86f), 180f);
        }

        const float CL = 15.5f, CW = 1.33f;
        static void Car(Transform parent, string nm, float cx, float z0, bool cabS, bool cabN, bool failing, bool runner = false)
        {
            var g = Group(nm, parent);
            // (154) runner: a car of the train that comes through (SubwayHazards.cs). Its doors shut, nothing of it baked, its fronts meshes of their own (blood stays on them)
            GameObject P(string n2, MB mb, Vector3 pv, MapKit.Col col, float lm, bool shadows = true, bool baked = true) => runner ? RunnerPut(n2, mb, pv, g, shadows) : K.Put(n2, mb, pv, g, col, lm, shadows: shadows, baked: baked);
            float x0 = cx - CW, x1 = cx + CW, z1 = z0 + CL, zm = (z0 + z1) / 2; const float T = 0.07f;
            float[] dc = { 2.75f, 7.75f, 12.75f };
            var win = new List<(float a, float b)> { (3.75f, 5.15f), (5.35f, 6.75f), (8.75f, 10.15f), (10.35f, 11.75f), (0.55f, 1.65f), (13.85f, 14.95f) };
            var holes = dc.Select(c => (z0 + c - 0.65f, z0 + c + 0.65f, 0f, 1.95f)).Concat(win.Select(w => (z0 + w.a, z0 + w.b, 0.95f, 1.72f))).ToArray();
            var sh = new MB(K); var gl = new MB(K);
            Wall(sh, false, x0, x0 + T, z0, z1, -0.2f, 2.26f, 0.9f, ribs, panel, brushed, panel, brushed, holes);
            Wall(sh, false, x1 - T, x1, z0, z1, -0.2f, 2.26f, 0.9f, panel, ribs, panel, brushed, brushed, holes);
            void Pane(float x, float a, float b, float y0, float y1) => gl.Quad(trainGlass, V(x, y0, a), V(x, y1, a), V(x, y1, b), V(x, y0, b), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            foreach (var w in win) { Pane(x0 + T * 0.5f, z0 + w.a, z0 + w.b, 0.95f, 1.72f); Pane(x1 - T * 0.5f, z0 + w.a, z0 + w.b, 0.95f, 1.72f); }
            foreach (var c in dc)
            {
                foreach (var e in new[] { -0.325f, 0.325f }) { float m = z0 + c + e; Wall(sh, false, x1 - T + 0.015f, x1 - 0.015f, m - 0.322f, m + 0.322f, 0f, 1.95f, 0.9f, panel, brushed, panel, brushed, rubber, (m - 0.19f, m + 0.19f, 0.9f, 1.7f)); Pane(x1 - T * 0.5f, m - 0.19f, m + 0.19f, 0.9f, 1.7f); }
                if (runner) foreach (var e in new[] { -0.325f, 0.325f }) { float m = z0 + c + e; Wall(sh, false, x0 + 0.015f, x0 + T - 0.015f, m - 0.322f, m + 0.322f, 0f, 1.95f, 0.9f, brushed, panel, brushed, panel, rubber, (m - 0.19f, m + 0.19f, 0.9f, 1.7f)); Pane(x0 + T * 0.5f, m - 0.19f, m + 0.19f, 0.9f, 1.7f); }
                else foreach (var e in new[] { -1f, 1f }) sh.Box(V(x0 + 0.015f, 0f, z0 + c + e * 0.65f - (e > 0 ? 0.07f : 0f)), V(x0 + T - 0.015f, 1.95f, z0 + c + e * 0.65f + (e > 0 ? 0f : 0.07f)), brushed, brushed, null, null, rubber, rubber);      // (the leaves' edges, slid back)
                sh.Box(V(x0 - 0.05f, -0.03f, z0 + c - 0.66f), V(x0 + 0.12f, 0.003f, z0 + c + 0.66f), comb);
            }
            // ends
            void End(float z, float d, bool cab)
            {
                var whole = sh; if (runner && cab) sh = new MB(K);
                EndOf(z, d, cab);
                if (sh != whole) { P(d < 0 ? "Car front" : "Car back", sh, V(cx, 1f, z), MapKit.Col.None, 1f); sh = whole; }
            }
            void EndOf(float z, float d, bool cab)
            {
                float a = d < 0 ? z : z - T, b = d < 0 ? z + T : z; var o = cab ? black : brushed;
                (float, float, float, float)[] h = cab ? new[] { (cx - 1.13f, cx - 0.48f, 1.0f, 1.86f), (cx - 0.25f, cx + 0.25f, 1.0f, 1.86f), (cx + 0.48f, cx + 1.13f, 1.0f, 1.86f) } : new[] { (cx - 0.38f, cx + 0.38f, 0f, 1.95f) };
                if (d < 0) Wall(sh, true, a, b, x0 + 0.001f, x1 - 0.001f, -0.2f, 2.26f, 0.9f, ribs, panel, o, panel, brushed, h); else Wall(sh, true, a, b, x0 + 0.001f, x1 - 0.001f, -0.2f, 2.26f, 0.9f, panel, ribs, panel, o, brushed, h);
                if (!cab) return;
                foreach (var w in h) gl.Quad(trainGlass, V(w.Item1, w.Item3, (a + b) / 2), V(w.Item1, w.Item4, (a + b) / 2), V(w.Item2, w.Item4, (a + b) / 2), V(w.Item2, w.Item3, (a + b) / 2), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                float zf = d < 0 ? a : b; var n = V(0, 0, d);
                PanelN(sh, runner ? ledExpress : ledFront, V(cx + 0.1f, 2.08f, zf + d * 0.006f), n, 1.1f, 0.2f); PanelN(sh, bullet, V(cx - d * 0.82f, 2.06f, zf + d * 0.006f), n, 0.32f, 0.32f); PanelN(sh, number, V(cx + d * 0.72f, 0.72f, zf + d * 0.012f), n, 0.56f, 0.14f);
                foreach (var s in new[] { -1f, 1f }) { foreach (var (u, mt) in new[] { (0.98f, runner && d < 0 ? tubeDead : lensRed), (0.72f, runner && d < 0 ? headlamp : tubeDead) }) { var c = V(cx + s * u, 0.34f, zf); Drum(sh, black, c, c + n * 0.04f, 0.1f, 16, black, 0.08f); CapDisc(sh, mt, c + n * 0.015f, n, 0.082f, 16); } sh.Tube(brushed, new[] { V(cx + s * 0.34f, 0.2f, zf + d * 0.05f), V(cx + s * 0.34f, 1.7f, zf + d * 0.05f) }, 0.014f, 6); }
                sh.Box(V(x0 + 0.1f, -0.3f, Mathf.Min(zf, zf + d * 0.14f)), V(x1 - 0.1f, -0.14f, Mathf.Max(zf, zf + d * 0.14f)), steelDark); sh.Box(V(cx - 0.13f, -0.62f, Mathf.Min(zf, zf + d * 0.34f)), V(cx + 0.13f, -0.36f, Mathf.Max(zf, zf + d * 0.34f)), rustDark);
                // the driver's cab: a partition with its door open, the desk, a seat
                float zp = z - d * 1.42f; Wall(sh, true, zp - 0.025f, zp + 0.025f, x0 + T, x1 - T, 0f, 2.2f, 0.9f, panel, panel, panel, panel, brushed, (cx - 0.72f, cx - 0.02f, 0f, 1.98f));
                BoxQ(sh, V(cx - 0.98f, 1.0f, zp + d * 0.3f), V(0.035f, 1.95f, 0.66f), Quaternion.Euler(0, d * 14f, 0), panel);
                float zi = z - d * T; sh.Box(V(cx + 0.05f, 0f, Mathf.Min(zi, zi - d * 0.42f)), V(x1 - T, 0.92f, Mathf.Max(zi, zi - d * 0.42f)), steelDark, steelDark, black, null, steelDark, steelDark); sh.Box(V(x0 + T, 0f, Mathf.Min(zi, zi - d * 0.3f)), V(cx - 0.42f, 0.85f, Mathf.Max(zi, zi - d * 0.3f)), steelDark);
                foreach (var (x, mt) in new[] { (0.2f, lensRed), (0.27f, lensGreen), (0.34f, tubeDead) }) sh.Cyl(mt, V(cx + x, 0.92f, zi - d * 0.34f), 0.016f, 0.012f, 8); sh.Cyl(black, V(cx + 0.42f, 0.92f, zi - d * 0.3f), 0.012f, 0.13f, 8); sh.Cyl(redP, V(cx + 0.42f, 1.03f, zi - d * 0.3f), 0.03f, 0.03f, 10);
                sh.Cyl(steelDark, V(cx + 0.66f, 0f, zi - d * 0.86f), 0.035f, 0.44f, 8); sh.Box(V(cx + 0.45f, 0.44f, zi - d * 0.86f - 0.2f), V(cx + 0.87f, 0.5f, zi - d * 0.86f + 0.2f), rubber); float bz = zi - d * 1.07f; sh.Box(V(cx + 0.45f, 0.5f, bz - 0.03f), V(cx + 0.87f, 0.95f, bz + 0.03f), rubber);
            }
            End(z0, -1f, cabS); End(z1, 1f, cabN);
            // floor, ceiling, roof
            Top(sh, terrDark, x0 + T, x1 - T, z0 + T, z1 - T, 0f); Top(sh, panel, x0 + T, x1 - T, z0 + T, z1 - T, 2.2f, false); Top(sh, black, x0, x1, z0, z1, -0.2f, false);
            sh.Box(V(cx - 0.14f, 2.17f, z0 + 1.5f), V(cx + 0.14f, 2.2f, z1 - 1.5f), steelDark, steelDark, null, steelDark, steelDark, steelDark);
            const int seg = 8; float tr = K.TileOf(brushed); Vector2 A(int i) { float u = i / (float)seg * 2f - 1f; return V2(cx + CW * u, 2.26f + 0.46f * Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(u), 2.6f), 0.62f)); }
            for (int i = 0; i < seg; i++)
            {
                Vector2 p = A(i), q = A(i + 1); Face(sh, stain, V(-(q.y - p.y), q.x - p.x, 0), V(p.x, p.y, z0), V(p.x, p.y, z1), V(q.x, q.y, z1), V(q.x, q.y, z0), V2(p.x / tr, z0 / tr), V2(p.x / tr, z1 / tr), V2(q.x / tr, z1 / tr), V2(q.x / tr, z0 / tr));
                foreach (var (z, d) in new[] { (z0, -1f), (z1, 1f) }) Face(sh, (d < 0 ? cabS : cabN) ? black : stain, V(0, 0, d), V(p.x, 2.26f, z), V(p.x, p.y, z), V(q.x, q.y, z), V(q.x, 2.26f, z), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            }
            foreach (var z in new[] { zm - 3.6f, zm + 3.6f }) sh.Box(V(cx - 0.6f, 2.66f, z - 0.9f), V(cx + 0.6f, 2.84f, z + 0.9f), steelDark);
            P("Car body", sh, V(cx, 1f, zm), MapKit.Col.Mesh, 1f);
            P("Train glass", gl, V(cx, 1.3f, zm), MapKit.Col.Mesh, 1f, shadows: false, baked: false);

            // inside: seats along both sides, poles, straps, adverts over the windows
            var ins = new MB(K); int sn = 0;
            float c0 = cabS ? 1.5f : 0.15f, c1 = cabN ? CL - 1.5f : CL - 0.15f;
            foreach (var s in new[] { -1f, 1f })
            {
                float w = s < 0 ? x0 + T : x1 - T, n = -s;
                foreach (var (p, q) in new[] { (c0, 2.0f), (3.5f, 7.0f), (8.5f, 12.0f), (13.5f, c1) })
                {
                    if (q - p < 0.44f) continue; int k = Mathf.FloorToInt((q - p) / 0.45f); float st = (q - p) / k;
                    ins.Box(V(Mathf.Min(w, w + n * 0.36f), 0.08f, z0 + p), V(Mathf.Max(w, w + n * 0.36f), 0.40f, z0 + q), steelDark);
                    for (int i = 0; i < k; i++)
                    {
                        float a = z0 + p + st * i + 0.012f, b = z0 + p + st * (i + 1) - 0.012f; var m = sn++ % 3 == 1 ? seatY : seatO;
                        ins.Box(V(Mathf.Min(w, w + n * 0.45f), 0.40f, a), V(Mathf.Max(w, w + n * 0.45f), 0.445f, b), m); BoxQ(ins, V(w + n * 0.055f, 0.66f, (a + b) / 2), V(0.04f, 0.44f, b - a), Quaternion.Euler(0, 0, -n * -7f), m); ins.Box(V(Mathf.Min(w + n * 0.41f, w + n * 0.45f), 0.36f, a), V(Mathf.Max(w + n * 0.41f, w + n * 0.45f), 0.40f, b), m);
                    }
                    foreach (var e in new[] { p, q }) ins.Tube(brushed, new[] { V(w + n * 0.47f, 0.02f, z0 + e), V(w + n * 0.47f, 2.19f, z0 + e) }, 0.017f, 8);
                    if (q - p > 3f)
                    {
                        PanelN(ins, adstrip, V(w + n * 0.006f, 1.96f, z0 + (p + q) / 2), V(n, 0, 0), 3.4f, 0.32f);
                        ins.Tube(brushed, new[] { V(w + n * 0.5f, 1.88f, z0 + p), V(w + n * 0.5f, 1.88f, z0 + q) }, 0.016f, 8);
                        for (float z = p + 0.3f; z < q; z += 0.42f) { ins.Box(V(w + n * 0.5f - 0.006f, 1.70f, z0 + z - 0.012f), V(w + n * 0.5f + 0.006f, 1.87f, z0 + z + 0.012f), rubber); BoxQ(ins, V(w + n * 0.5f, 1.66f, z0 + z), V(0.014f, 0.09f, 0.09f), Quaternion.Euler(45f, 0, 0), rubber); }
                    }
                }
            }
            foreach (var z in new[] { 5.25f, 10.25f }) ins.Tube(brushed, new[] { V(cx, 0.01f, z0 + z), V(cx, 2.18f, z0 + z) }, 0.02f, 10);
            foreach (var (z, d) in new[] { (cabS ? z0 + 1.45f : z0 + T, 1f), (cabN ? z1 - 1.45f : z1 - T, -1f) }) PanelN(ins, ledCar, V(cx, 2.08f, z + d * 0.012f), V(0, 0, d), 1.3f, 0.12f);
            P("Car inside", ins, V(cx, 1f, zm), MapKit.Col.Mesh, 1f);
            // under it: frames, wheels, boxes
            var un = new MB(K);
            foreach (var zb in new[] { z0 + 2.5f, z1 - 2.5f })
            {
                foreach (var e in new[] { -0.95f, 0.95f }) un.Box(V(cx + e - 0.05f, -0.72f, zb - 1.35f), V(cx + e + 0.05f, -0.44f, zb + 1.35f), steelDark);
                un.Box(V(cx - 0.95f, -0.6f, zb - 0.18f), V(cx + 0.95f, -0.3f, zb + 0.18f), steelDark);
                foreach (var w in new[] { -0.95f, 0.95f }) { un.Tube(rustDark, new[] { V(cx - 0.8f, TOP + 0.42f, zb + w), V(cx + 0.8f, TOP + 0.42f, zb + w) }, 0.07f, 10); foreach (var e in new[] { -0.7525f, 0.7525f }) Drum(un, rustDark, V(cx + e - 0.06f, TOP + 0.42f, zb + w), V(cx + e + 0.06f, TOP + 0.42f, zb + w), 0.42f, 22, railTop); }
            }
            foreach (var (a, b, h) in new[] { (4.6f, 6.4f, 0.55f), (6.8f, 8.4f, 0.42f), (8.8f, 10.8f, 0.5f) }) un.Box(V(cx - 1.1f, -0.2f - h, z0 + a), V(cx + 1.1f, -0.2f, z0 + b), steelDark);
            P("Car frame", un, V(cx, -0.6f, zm), MapKit.Col.Mesh, 0.35f);
            // outside: the line's sign and number by the doors, paint
            var pt = new MB(K); var left = V(-1, 0, 0); float xs = x0 - 0.006f;
            foreach (var c in new[] { 1.1f, 9.45f }) PanelN(pt, bullet, V(xs, 1.98f, z0 + c), left, 0.24f, 0.24f); PanelN(pt, number, V(xs, 1.98f, z0 + 5.25f), left, 0.5f, 0.125f);
            if (failing) PanelN(pt, grafB, V(xs - 0.008f, 0.52f, z0 + 5.2f), left, 2.0f, 0.875f); else { PanelN(pt, tagW, V(xs - 0.008f, 0.5f, z0 + 10.2f), left, 1.4f, 0.7f); PanelN(pt, grafA, V(xs - 0.008f, 0.52f, z0 + 5.3f), left, 2.0f, 0.875f); }
            P("Car signs", pt, V(cx, 1f, zm), MapKit.Col.None, 1.2f, shadows: false);

            // its light strips: the first car's burn; the second one's are failing (half of them flicker, the rest are dead)
            void Strip2(string n2, Transform par, Material m, float a, float b, bool bk) { var l = new MB(K); foreach (var e in new[] { -0.45f, 0.45f }) l.Box(V(cx + e - 0.075f, 2.172f, z0 + a), V(cx + e + 0.075f, 2.199f, z0 + b), m, m, null, m, m, m); K.Put(n2, l, V(cx, 2.18f, z0 + (a + b) / 2), par, MapKit.Col.None, 0.3f, shadows: false, baked: bk); }
            float la = cabS ? 1.6f : 0.4f, lb = cabN ? CL - 1.6f : CL - 0.4f;
            if (runner) Strip2("Car lights", g, tube, la, lb, false);
            else if (!failing)
            {
                Strip2("Car lights", g, tube, la, lb, false);
                Pixel(K.Lamp("Car light", LightType.Point, V(cx, 1.95f, z0 + 5.2f), Quaternion.identity, Cold, 0.62f, 6.5f, parent: g, bounce: 0.9f)); Pixel(K.Lamp("Car light 2", LightType.Point, V(cx, 1.95f, z0 + 11.2f), Quaternion.identity, Cold, 0.62f, 6.5f, parent: g, bounce: 0.9f));
            }
            else
            {
                var f = Group($"Flicker {flickers++}", g); f.position = V(cx, 2.18f, z0 + 4f);
                Strip2("Housing", f, tubeDead, la, 7.6f, true); Strip2("Tube on", f, tube, la - 0.004f, 7.604f, false); Strip2("Dead lights", g, tubeDead, 7.8f, lb, true);
                Pixel(K.Lamp("Light", LightType.Point, V(cx, 1.95f, z0 + 4.2f), Quaternion.identity, Cold, 0.6f, 7f, parent: f, bounce: 0.2f));
            }
        }

        // ------------------------------------------------------------------ what stands on the platform
        static void PlatformThings()
        {
            var g = Group("Platform things");
            Bench(g, V(0.32f, 0, 3.6f), 90f); Bench(g, V(-0.32f, 0, 3.6f), -90f); Bench(g, V(0.32f, 0, 17.6f), 90f); Bench(g, V(0f, 0, -17.4f), 0f);
            var m = new MB(K);
            Board(m, hangU, hangD, V(-1.9f, 2.72f, 0.0f), 1.9f, 0.475f, 3.9f); Board(m, hangU, hangD, V(1.9f, 2.72f, 9.1f), 1.9f, 0.475f, 3.9f); Board(m, hangU, hangD, V(0f, 2.72f, 19.5f), 1.9f, 0.475f, 3.9f); Board(m, hangU, hangD, V(0f, 2.72f, -19.5f), 1.9f, 0.475f, 3.9f);
            Board(m, ledNext, ledNext, V(-1.9f, 2.7f, 6.5f), 1.6f, 0.4f, 3.9f); Board(m, ledNext, ledNext, V(1.9f, 2.7f, -2.6f), 1.6f, 0.4f, 3.9f);
            foreach (var s in new[] { -1f, 1f }) foreach (var z in new[] { -18f, -8f, 2f, 11f, 20f }) { float yaw = s < 0 ? 90f : -90f; FloorMark(m, gap, V(s * 3.42f, 0.003f, z), 1.9f, 0.3f, yaw); }
            K.Put("Hanging signs", m, V(0, 2.7f, 0), g, MapKit.Col.Mesh, 1.6f, shadows: false);
            // the news stand, shut
            var n = new MB(K);
            n.Box(V(-1.2f, 0f, 11.4f), V(1.2f, 0.95f, 14.2f), green); n.Box(V(-1.15f, 0.95f, 11.45f), V(1.15f, 2.2f, 14.15f), shutter); n.Box(V(-1.3f, 2.2f, 11.3f), V(1.3f, 2.34f, 14.3f), green); n.Box(V(-1.3f, 0.92f, 11.3f), V(1.3f, 0.97f, 14.3f), brushed);
            foreach (var x in new[] { -1.19f, 1.15f }) foreach (var z in new[] { 11.41f, 14.15f }) n.Box(V(x, 0.97f, z), V(x + 0.04f, 2.2f, z + 0.04f), green);
            PanelN(n, ads[4], V(0f, 1.58f, 11.44f), Vector3.back, 0.78f, 1.1f); PanelN(n, tagB, V(1.158f, 1.55f, 12.8f), Vector3.right, 1.6f, 0.8f); PanelN(n, tagW, V(-1.158f, 1.55f, 12.7f), Vector3.left, 1.5f, 0.75f);
            foreach (var (x, z, k) in new[] { (-0.8f, 11.1f, 6), (-0.35f, 11.12f, 3), (0.6f, 11.08f, 9) }) for (int i = 0; i < k; i++) n.BoxTurned(V(x + R(-0.01f, 0.01f), 0.02f + i * 0.035f, z), V(0.3f, 0.032f, 0.4f), R(-4f, 4f), i % 2 == 0 ? white : panel);
            K.Put("News stand", n, V(0, 1.1f, 12.8f), g, MapKit.Col.Mesh, 1.1f);
            // the blue lamp and its phone (under it the power can be cut), a hose box
            var bl = new MB(K);
            foreach (var (x, z, s) in new[] { (-WX, 24.9f, 1f), (WX, -24.9f, -1f) }) { bl.Box(V(Mathf.Min(x, x + s * 0.16f), 0.4f, z - 0.16f), V(Mathf.Max(x, x + s * 0.16f), 0.95f, z + 0.16f), yellow); Lathe(bl, lensBlue, V(x + s * 0.12f, 1.18f, z), new[] { (0.02f, 0f), (0.075f, 0.03f), (0.085f, 0.1f), (0.06f, 0.17f), (0.01f, 0.2f) }, 14); bl.Box(V(Mathf.Min(x, x + s * 0.16f), 1.12f, z - 0.05f), V(Mathf.Max(x, x + s * 0.16f), 1.18f, z + 0.05f), steelDark); }
            K.Put("Blue lamps", bl, V(0, 0.9f, 0), g, MapKit.Col.Mesh, 0.6f);
            K.Model("metal_trash_can", V(-0.15f, 0, 5.3f), 0, 0.85f, g, MapKit.Col.Box, keep: "metal_trash_can_rust"); K.Model("metal_trash_can", V(1.5f, 0, 21.4f), 60, 0.85f, g, MapKit.Col.Box, keep: "metal_trash_can_rust"); K.Model("trashbag", V(0.5f, 0, 5.4f), 20, 0.5f, g, MapKit.Col.Box);
            K.Model("korean_fire_extinguisher_01", V(-2.75f, 0, 25.75f), 180, 0.55f, g, MapKit.Col.Box); K.Model("cardboard_box_01", V(1.5f, 0, -25.4f), 8, 0.45f, g, MapKit.Col.Box); K.Model("cardboard_box_01", V(2.1f, 0, -25.5f), -20, 0.36f, g, MapKit.Col.Box); K.Model("industrial_storage_cart", V(-2.3f, 0, -24.7f), 80, 1.0f, g, MapKit.Col.Box);
            // newspapers, wrappers, cups, on the platform and down on the track
            var t = new MB(K);
            for (int i = 0; i < 46; i++) { bool down = i % 3 == 0; float x = down ? (i % 2 == 0 ? -1f : 1f) * R(4.4f, 7.4f) : R(-3.4f, 3.4f), z = R(-25f, 25f), y = down ? TB + 0.055f : 0.004f; if (!down && Mathf.Abs(x) < 2f && z > -14.4f && z < -5.5f) continue; float w = R(0.08f, 0.3f); var q = Quaternion.Euler(R(-3f, 3f), R(0, 360f), R(-3f, 3f)); BoxQ(t, V(x, y + 0.004f, z), V(w, 0.003f, w * R(0.7f, 1.4f)), q, R() < 0.6f ? white : R() < 0.5f ? newsRed : panelTan); }
            for (int i = 0; i < 14; i++) { float x = (i % 2 == 0 ? -1f : 1f) * R(4.3f, 7.3f), z = R(-25f, 25f); var a = V(x, TB + 0.09f, z); var dir = Quaternion.Euler(0, R(0, 360f), 0) * Vector3.forward; Drum(t, i % 3 == 0 ? redP : white, a, a + dir * 0.12f, 0.033f, 10); }
            K.Put("Litter", t, V(0, 0, 0), g, MapKit.Col.None, 0.7f, shadows: false);
        }

        // ------------------------------------------------------------------ dirt, soot over the tracks, what was here before you
        static void Grime()
        {
            var g = Group("Grime"); var mb = new MB(K);
            for (int i = 0; i < 34; i++) { float x = R(-3.3f, 3.3f), z = R(-25f, 25f); if (Mathf.Abs(x) < 2.3f && z > -15f && z < -5f) continue; float s = R(0.7f, 2.2f); FloorMark(mb, grime, V(x, 0.0035f + i * 0.00004f, z), Mathf.Min(s, (3.55f - Mathf.Abs(x)) * 2f + 0.4f), s * R(0.7f, 1.3f), R(0, 4) < 2f ? 0f : 90f); }
            for (int i = 0; i < 12; i++) { float x = R(-6.4f, 6.4f), z = R(-25f, -5f); if (Mathf.Abs(x) < 3.2f && z > -15.5f) continue; FloorMark(mb, grime, V(x, MF + 0.0035f + i * 0.00004f, z), R(0.9f, 2f), R(0.9f, 2f), 0f); }
            foreach (var s in new[] { -1f, 1f }) for (int i = 0; i < 15; i++) { float z = -24f + i * 3.4f + R(-0.6f, 0.6f), h = R(1.2f, 2.4f); PanelN(mb, i % 3 == 0 ? soot : grime, V(s * (WX - 0.016f), 3.4f - h * 0.5f, z), V(-s, 0, 0), R(0.6f, 1.6f), h); }
            FloorMark(mb, oldBlood, V(-3.0f, 0.005f, 8.7f), 1.1f, 1.5f, 0f); FloorMark(mb, oldBlood, V(TX + 0.1f, 0.004f, 20.4f), 1.0f, 1.6f, 0f); FloorMark(mb, oldBlood, V(-0.9f, 0.005f, 33.6f), 1.0f, 1.3f, 0f); FloorMark(mb, oldBlood, V(-1.6f, TB + 0.004f, 46.0f), 1.3f, 1.1f, 0f);
            PanelN(mb, oldBlood, V(TX + CW - 0.078f, 1.25f, 9.7f + 12.75f), Vector3.left, 0.9f, 1.3f);
            K.Put("Grime", mb, V(0, 0, 0), g, MapKit.Col.None, 0.3f, shadows: false);
        }

        // ------------------------------------------------------------------ light
        static int flickers;

        // two tubes under a housing, hung along z. S lit, with shadows; R lit; F flickering; B lit, only baked; D dead
        static void Tubes(Transform parent, Vector3 c, float ceil, char st, float k, float range, Color col)
        {
            var go = Group(st == 'F' ? $"Flicker {flickers++}" : st == 'D' ? "Dead tubes" : "Tubes", parent); go.position = c;
            var mb = new MB(K); mb.Box(c + V(-0.13f, 0.02f, -0.68f), c + V(0.13f, 0.10f, 0.68f), housing);
            foreach (var e in new[] { -0.5f, 0.5f }) mb.Tube(steelDark, new[] { c + V(0, 0.1f, e), V(c.x, ceil, c.z + e) }, 0.008f, 5);
            foreach (var e in new[] { -0.065f, 0.065f }) mb.Tube(tubeDead, new[] { c + V(e, 0, -0.61f), c + V(e, 0, 0.61f) }, 0.0135f, 8);
            K.Put("Housing", mb, c, go, MapKit.Col.Mesh, 0.3f, shadows: false);
            if (st == 'D') return;
            var on = new MB(K); on.Halo(K.Air(col == Warm ? "warm" : "fluor", col * 0.09f), c - V(0, 0.05f, 0), 0.95f); foreach (var e in new[] { -0.065f, 0.065f }) on.Tube(tube, new[] { c + V(e, 0, -0.61f), c + V(e, 0, 0.61f) }, 0.0145f, 8);
            K.Put("Tube on", on, c, go, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            var l = K.Lamp("Light", LightType.Spot, c + V(0, -0.06f, 0), Quaternion.LookRotation(Vector3.down, Vector3.forward), col, k * 1.6f, range, 156f, st == 'S', realtime: st != 'B', parent: go, bounce: st == 'F' ? 0.15f : 1.3f);      // (173) downwards from under its housing
            if (st != 'B') Pixel(l);
        }

        static void Lights()
        {
            var g = Group("Lights");
            const string W = "DRDBSDRDFB", EA = "BDDRDRDSBD";
            for (int i = 0; i < 10; i++) { float z = -23.4f + 5.2f * i; Tubes(g, V(-2.45f, 3.28f, z), 3.75f, W[i], W[i] == 'B' ? 0.8f : 1.2f, 10f, Fluor); Tubes(g, V(2.45f, 3.28f, z), 3.75f, EA[i], EA[i] == 'B' ? 0.8f : 1.2f, 10f, Fluor); }
            RoomLights(g);
            // the tunnels' bulbs in their cages on the outer wall
            var bm = new MB(K); var bo = new MB(K);
            foreach (var (s, z, on, real) in new[] { (-1f, 31.2f, true, true), (-1f, 41.6f, true, false), (-1f, 52f, true, true), (1f, 31.2f, true, false), (1f, 41.6f, false, false), (1f, 52f, true, false), (-1f, -31.2f, true, false), (-1f, -41.6f, false, false), (-1f, -52f, true, false), (1f, -31.2f, true, true), (1f, -41.6f, false, false), (1f, -52f, true, false) })
            {
                var c = V(s * (WX - 0.17f), 2.05f, z + 1.3f); bm.Box(V(Mathf.Min(s * WX, s * (WX - 0.08f)), 1.95f, c.z - 0.09f), V(Mathf.Max(s * WX, s * (WX - 0.08f)), 2.2f, c.z + 0.09f), steelDark);
                for (int k = 0; k < 6; k++) { float a = k * Mathf.PI / 3f; bm.Tube(steelDark, new[] { c + V(Mathf.Cos(a) * 0.05f, 0.09f, Mathf.Sin(a) * 0.05f), c + V(Mathf.Cos(a) * 0.075f, 0, Mathf.Sin(a) * 0.075f), c + V(0, -0.13f, 0) }, 0.004f, 3); }
                (on ? bo : bm).Cyl(on ? bulb : tubeDead, c + V(0, -0.08f, 0), 0.035f, 0.14f, 10, true, true);
                if (on) bo.Halo(K.Air("tunnel", Amber * 0.26f), c + V(-s * 0.06f, -0.05f, 0), 0.95f);
                if (!on) continue; var l = K.Lamp("Tunnel lamp", LightType.Point, c + V(-s * 0.14f, -0.05f, 0), Quaternion.identity, Amber, real ? 1.9f : 1.7f, 10f, realtime: real, parent: g, bounce: 1.1f); if (real) Pixel(l);
            }
            K.Put("Tunnel lamp cages", bm, V(0, 2f, 0), g, MapKit.Col.None, 0.3f, shadows: false); K.Put("Tunnel bulbs", bo, V(0, 2f, 0), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            // a candle in the passage
            var cu = new MB(K); foreach (var i in new[] { 0, 1, 2 }) cu.Cyl(bulb, V(-1.1f + (i - 1) * 0.1f, TB + 0.12f, XP1 - 0.3f + (i % 2) * 0.08f), 0.006f, 0.03f, 6); K.Put("Candle flames", cu, V(-1.1f, TB + 0.13f, XP1 - 0.3f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            Pixel(K.Lamp("Candles", LightType.Point, V(-1.1f, TB + 0.42f, XP1 - 0.6f), Quaternion.identity, new Color(1f, 0.56f, 0.2f), 1.2f, 6.5f, parent: g, bounce: 1f));
            K.Lamp("Machines glow", LightType.Point, V(WX - 1.1f, MF + 1.4f, -23.6f), Quaternion.identity, new Color(0.5f, 0.65f, 1f), 0.35f, 3f, realtime: false, parent: g); K.Lamp("Vending glow", LightType.Point, V(-WX + 1.3f, MF + 1.3f, -24.2f), Quaternion.identity, new Color(1f, 0.55f, 0.45f), 0.45f, 3.5f, realtime: false, parent: g);
            foreach (var (x, z) in new[] { (-WX + 0.4f, 24.9f), (WX - 0.4f, -24.9f) }) K.Lamp("Blue glow", LightType.Point, V(x, 1.3f, z), Quaternion.identity, new Color(0.15f, 0.35f, 1f), 0.9f, 4.5f, realtime: false, parent: g);
            foreach (var d in new[] { -1f, 1f }) { K.Lamp("Red glow", LightType.Point, V(WX - 0.5f, 2.2f, d * 28.9f), Quaternion.identity, new Color(1f, 0.08f, 0.05f), 0.6f, 5f, realtime: false, parent: g); K.Lamp("Green glow", LightType.Point, V(-WX + 0.5f, 1.9f, d * 28.9f), Quaternion.identity, new Color(0.1f, 1f, 0.5f), 0.4f, 4.5f, realtime: false, parent: g); }
            K.Lamp("Cab lamp", LightType.Point, V(TX + 0.2f, 1.9f, 24.3f), Quaternion.identity, new Color(1f, 0.82f, 0.6f), 0.55f, 3f, realtime: false, parent: g); K.Lamp("Tail glow", LightType.Point, V(TX, 0.2f, -7.0f), Quaternion.identity, new Color(1f, 0.1f, 0.06f), 0.6f, 4.5f, realtime: false, parent: g); K.Lamp("Exit glow", LightType.Point, V(0, MF + 2.3f, -25.4f), Quaternion.identity, new Color(1f, 0.15f, 0.1f), 0.4f, 3.5f, realtime: false, parent: g);
            K.Lamp("Street night", LightType.Point, V(0, MF + 4.0f, -29.4f), Quaternion.identity, new Color(0.35f, 0.5f, 1f), 0.5f, 5f, realtime: false, parent: g);
            // reflections
            Probe(g, "Probe platform S", V(0.0f, 2.2f, -18.5f), V(15.8f, 5.4f, 15f), 128, 2); Probe(g, "Probe platform", V(-1.2f, 1.6f, -1f), V(15.8f, 5.4f, 22f), 256, 2); Probe(g, "Probe platform N", V(-1.6f, 1.6f, 18f), V(15.8f, 5.4f, 16f), 128, 2);
            Probe(g, "Probe train 1", V(TX, 1.2f, 1.6f), V(2.6f, 2.3f, 15.4f), 128, 4); Probe(g, "Probe train 2", V(TX, 1.2f, 17.5f), V(2.6f, 2.3f, 15.4f), 128, 4);
            Probe(g, "Probe hall", V(0f, MF + 1.6f, -16.8f), V(15.8f, 2.8f, 21.6f), 256, 3); Probe(g, "Probe crew", V(-0.3f, 1.5f, 28.4f), V(7.3f, 3.0f, 5.35f), 128, 3); Probe(g, "Probe signals", V(0.3f, 1.4f, 33.6f), V(7.3f, 3.0f, 4.2f), 128, 3);
            foreach (var d in new[] { -1f, 1f }) foreach (var s in new[] { -1f, 1f }) Probe(g, "Probe tunnel", V(s * TX, 0.7f, d * 42f), V(4f, 4.5f, 36f), 128, 1);
            Probe(g, "Probe outside", V(0, 3f, 0), V(420, 90, 420), 64, 0);
        }

        // (also what the game side sets for this map: keep them the same)
        static void Atmosphere(Material sky)
        {
            RenderSettings.skybox = sky; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.02f, 0.02f, 0.021f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.022f; RenderSettings.fogColor = new Color(0.013f, 0.014f, 0.013f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; RenderSettings.reflectionIntensity = 1f;
        }
    }
}