using System.Collections.Generic;
using UnityEngine;

namespace SanguineMaps
{
    // (176, owner: "some of the rooms on Night Shift ... could be redone") The side bay's four rooms, which stood almost empty: the locker room is a break room
    // and a changing room with showers now, the shop has a lathe, a hoist and a tool crib, the electrical room two rows of switchgear round a fenced transformer,
    // the control room its wall of lamps, relay racks and the shift leader's office behind glass.
    public static partial class Factory
    {
        static Material dado, dadoCap, tileW, seatRed, cork, paper, paperY, cardA, cardB, mirrorM, clothA, clothB, hat, carpet, camA, camB, camC, vendA, vendB, mimic, pipeY;
        static System.Random rr;
        static float Q(float a, float b) => a + (b - a) * (float)rr.NextDouble();

        static void RoomMaterials()
        {
            rr = new System.Random(311);
            dado = K.Plain("fl_dado", new Color(0.16f, 0.24f, 0.23f), 0.4f); dadoCap = K.Plain("fl_dadocap", new Color(0.09f, 0.10f, 0.10f), 0.4f);
            tileW = K.Surface("Tiles107", 0.9f, new Color(0.72f, 0.74f, 0.72f), 0.35f, 0.8f, key: "fl_showertile");
            seatRed = K.Plain("fl_seat", new Color(0.26f, 0.07f, 0.05f), 0.4f); cork = K.Plain("fl_cork", new Color(0.42f, 0.29f, 0.17f), 0.1f);
            paper = K.Plain("fl_paper", new Color(0.70f, 0.68f, 0.60f), 0.15f); paperY = K.Plain("fl_papery", new Color(0.70f, 0.57f, 0.22f), 0.15f);
            cardA = K.Plain("fl_card1", new Color(0.42f, 0.30f, 0.18f), 0.12f); cardB = K.Plain("fl_card2", new Color(0.33f, 0.23f, 0.14f), 0.12f);
            mirrorM = K.Plain("fl_mirror", new Color(0.80f, 0.83f, 0.84f), 0.93f, 0.95f);
            clothA = K.Plain("fl_cloth1", new Color(0.72f, 0.36f, 0.06f), 0.1f); clothB = K.Plain("fl_cloth2", new Color(0.12f, 0.16f, 0.26f), 0.1f);
            hat = K.Plain("fl_hat", new Color(0.82f, 0.62f, 0.08f), 0.6f); carpet = K.Plain("fl_carpet", new Color(0.10f, 0.13f, 0.14f), 0.05f);
            camA = K.Glow("fl_cam1", new Color(0.2f, 0.24f, 0.22f), new Color(0.24f, 0.33f, 0.27f), bakes: false); camB = K.Glow("fl_cam2", new Color(0.1f, 0.12f, 0.11f), new Color(0.10f, 0.13f, 0.11f), bakes: false); camC = K.Glow("fl_cam3", new Color(0.3f, 0.34f, 0.3f), new Color(0.40f, 0.50f, 0.42f), bakes: false);
            vendA = K.Sign("fl_vend1", "vend_pop.png", 1.0f, smooth: 0.75f); vendB = K.Sign("fl_vend2", "vend_zing.png", 1.0f, smooth: 0.75f);
            mimic = K.Plain("fl_mimic", new Color(0.10f, 0.13f, 0.13f), 0.35f); pipeY = K.Plain("fl_pipey", new Color(0.70f, 0.52f, 0.08f), 0.45f);
        }

        static void SetAt(MB m, int from, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = from; i < m.V.Count; i++) { m.V[i] = q * m.V[i] + at; m.N[i] = q * m.N[i]; }
        }
        // painted lower walls with a dark line over them (thin boxes on the wall), but for the gaps
        static void Dado(MB m, bool alongX, float at, float face, float a, float b, float y0, float y1, Material mat, params (float a, float b)[] gaps)
        {
            void P(float s, float e)
            {
                if (e - s < 0.02f) return; float p = Mathf.Min(at, at + face * 0.006f), q = Mathf.Max(at, at + face * 0.006f), p2 = Mathf.Min(at, at + face * 0.011f), q2 = Mathf.Max(at, at + face * 0.011f);
                if (alongX) { m.Box(V(s, y0, p), V(e, y1, q), mat); m.Box(V(s, y1, p2), V(e, y1 + 0.045f, q2), dadoCap); m.Box(V(s, y0, p2), V(e, y0 + 0.09f, q2), dadoCap); }
                else { m.Box(V(p, y0, s), V(q, y1, e), mat); m.Box(V(p2, y1, s), V(q2, y1 + 0.045f, e), dadoCap); m.Box(V(p2, y0, s), V(q2, y0 + 0.09f, e), dadoCap); }
            }
            float c = a; foreach (var g in gaps) { P(c, g.a); c = g.b; } P(c, b);
        }
        // lockers in a row along +x, their backs at z 0; `open`: that one's door hangs open
        static void LockerRow(MB m, Vector3 at, float yaw, int n, int open = -1, bool things = true)
        {
            int o = m.V.Count; const float w = 0.38f, d = 0.45f, h = 1.85f;
            for (int i = 0; i < n; i++)
            {
                float a = i * w, b = a + w - 0.012f; m.Box(V(a, 0, 0), V(b, h, d), lockerPaint);
                if (i == open) { m.Box(V(a + 0.03f, 0.05f, d), V(b - 0.03f, h - 0.04f, d + 0.002f), black); m.Box(V(a + 0.05f, 0.9f, d + 0.002f), V(b - 0.12f, 1.55f, d + 0.02f), clothB); int k = m.V.Count; m.Box(V(0, 0.04f, 0), V(0.34f, h - 0.03f, 0.018f), lockerPaint); SetAt(m, k, V(a + 0.01f, 0, d + 0.01f), -104f); }
                else { for (int k = 0; k < 4; k++) m.Box(V(a + 0.08f, 1.52f + k * 0.045f, d), V(b - 0.08f, 1.538f + k * 0.045f, d + 0.004f), black); m.Box(V(b - 0.07f, 0.95f, d), V(b - 0.045f, 1.09f, d + 0.022f), brushed); m.Box(V(a + 0.13f, 1.40f, d), V(b - 0.13f, 1.46f, d + 0.004f), white); }
                if (things && rr.NextDouble() < 0.35) Hat(m, V(a + 0.19f, h, 0.22f), Q(0, 360));
                else if (things && rr.NextDouble() < 0.25) m.Box(V(a + 0.04f, h, 0.08f), V(b - 0.04f, h + Q(0.14f, 0.26f), 0.36f), cardA);
            }
            SetAt(m, o, at, yaw);
        }
        static void Hat(MB m, Vector3 at, float yaw) { int o = m.V.Count; Lathe(m, hat, V(0, 0, 0), new[] { (0.150f, 0.004f), (0.150f, 0.012f), (0.128f, 0.02f), (0.122f, 0.07f), (0.098f, 0.115f), (0.05f, 0.14f), (0f, 0.145f) }, 18); m.Box(V(-0.075f, 0.004f, 0.11f), V(0.075f, 0.012f, 0.185f), hat); m.Box(V(-0.014f, 0.02f, -0.115f), V(0.014f, 0.150f, 0.115f), hat); SetAt(m, o, at, yaw); }
        static void Swivel(MB m, Vector3 at, float yaw, Material s)
        {
            int o = m.V.Count; m.Box(V(-0.23f, 0.44f, -0.22f), V(0.23f, 0.51f, 0.24f), s); m.Box(V(-0.20f, 0.64f, -0.27f), V(0.20f, 1.05f, -0.21f), s); m.Tube(black, new[] { V(0, 0.45f, -0.08f), V(0, 0.47f, -0.29f), V(0, 0.80f, -0.285f) }, 0.016f, 6); m.Cyl(brushed, V(0, 0.09f, 0), 0.024f, 0.35f, 10, false);
            for (int i = 0; i < 5; i++) { float a = i * 1.2566f; var e = V(Mathf.Cos(a) * 0.28f, 0.055f, Mathf.Sin(a) * 0.28f); m.Tube(black, new[] { V(0, 0.10f, 0), e }, 0.016f, 6); m.Cyl(rubber, V(e.x, 0f, e.z), 0.025f, 0.05f, 8, true); }
            SetAt(m, o, at, yaw);
        }
        static void Chair4(MB m, Vector3 at, float yaw) { int o = m.V.Count; m.Box(V(-0.21f, 0.43f, -0.20f), V(0.21f, 0.455f, 0.21f), seatRed); m.Box(V(-0.20f, 0.62f, -0.235f), V(0.20f, 0.88f, -0.205f), seatRed); foreach (var s in new[] { -0.19f, 0.19f }) { m.Tube(brushed, new[] { V(s, 0, 0.20f), V(s, 0.43f, 0.17f) }, 0.011f, 6); m.Tube(brushed, new[] { V(s, 0, -0.23f), V(s, 0.43f, -0.19f), V(s, 0.86f, -0.225f) }, 0.011f, 6); } SetAt(m, o, at, yaw); }
        static void Carton(MB m, Vector3 at, float w, float h, float d, float yaw) { int o = m.V.Count; m.Box(V(-w / 2, 0, -d / 2), V(w / 2, h, d / 2), rr.NextDouble() < 0.5 ? cardA : cardB); m.Box(V(-w / 2 - 0.001f, h * 0.75f, -0.025f), V(w / 2 + 0.001f, h + 0.001f, 0.025f), paper); SetAt(m, o, at, yaw); }
        // steel shelves along +x from (0, 0, 0), d deep towards +z, with boxes, bins and cans
        static void Shelves(MB m, Vector3 at, float yaw, float w, float d, float top, int boards)
        {
            int o = m.V.Count; foreach (var x in new[] { 0f, w - 0.035f }) foreach (var z in new[] { 0f, d - 0.035f }) m.Box(V(x, 0, z), V(x + 0.035f, top, z + 0.035f), steelDark);
            float gap = (top - 0.16f) / (boards - 1);
            for (int b = 0; b < boards; b++)
            {
                float y = 0.1f + b * gap; m.Box(V(0, y, 0), V(w, y + 0.03f, d), steelDark);
                for (float x = 0.06f; x < w - 0.2f;)
                {
                    float r = Q(0, 1), bw;
                    if (r < 0.45f) { bw = Q(0.2f, 0.4f); if (x + bw > w - 0.04f) break; Carton(m, V(x + bw / 2, y + 0.03f, d / 2), bw, Mathf.Min(gap - 0.06f, Q(0.14f, 0.34f)), Mathf.Min(d - 0.06f, Q(0.24f, 0.4f)), Q(-7f, 7f)); }
                    else if (r < 0.7f) { bw = 0.16f; m.Box(V(x, y + 0.03f, 0.05f), V(x + 0.15f, y + 0.15f, d - 0.05f), rr.NextDouble() < 0.5 ? machineBlue : redPaint); }
                    else { bw = 0.2f; m.Cyl(rr.NextDouble() < 0.5 ? brushed : machineGreen, V(x + 0.09f, y + 0.03f, d / 2), 0.08f, Mathf.Min(gap - 0.06f, Q(0.16f, 0.24f)), 14, true); }
                    x += bw + Q(0.02f, 0.14f);
                }
            }
            SetAt(m, o, at, yaw);
        }
        // a fence of welded wire between two posts' places, y0 up to y1
        static void WireFence(MB m, Vector3 a, Vector3 b, float y0, float y1, Material mat, float step = 0.075f)
        {
            var d = b - a; float L = d.magnitude; d /= L; const float r = 0.0022f; bool x = Mathf.Abs(d.x) > 0.5f;
            void Bar(Vector3 p, Vector3 q, float t) { var e = V(t, t, t); m.Box(Vector3.Min(p, q) - e, Vector3.Max(p, q) + e, mat); }
            for (float s = 0; s <= L + 1e-3f; s += L / Mathf.Max(1, Mathf.Round(L / 1.2f))) Bar(a + d * s + V(0, y0 - 0.02f, 0), a + d * s + V(0, y1, 0), 0.02f);
            foreach (var y in new[] { y0 + 0.02f, (y0 + y1) / 2, y1 - 0.02f }) Bar(a + V(0, y, 0), b + V(0, y, 0), 0.013f);
            for (float s = step; s < L; s += step) Bar(a + d * s + V(0, y0, 0), a + d * s + V(0, y1, 0), r); for (float y = y0 + step; y < y1; y += step) Bar(a + V(0, y, 0), b + V(0, y, 0), r);
        }
        static void Monitor(MB m, Vector3 c, float yaw, float w, float h, Material scr) { int o = m.V.Count; m.Box(V(-w / 2 - 0.02f, -h / 2 - 0.02f, -0.05f), V(w / 2 + 0.02f, h / 2 + 0.02f, 0f), black); PanelN(m, scr, V(0, 0, 0.0015f), Vector3.forward, w, h); SetAt(m, o, c, yaw); }
        static void Board(MB m, Vector3 c, float yaw, float w, float h, int sheets)
        {
            int o = m.V.Count; m.Box(V(-w / 2, -h / 2, 0), V(w / 2, h / 2, 0.02f), wood); m.Box(V(-w / 2 + 0.03f, -h / 2 + 0.03f, 0.02f), V(w / 2 - 0.03f, h / 2 - 0.03f, 0.024f), cork);
            for (int i = 0; i < sheets; i++) { float a = Q(-w / 2 + 0.06f, w / 2 - 0.27f), y = Q(-h / 2 + 0.06f, h / 2 - 0.32f); m.Box(V(a, y, 0.024f), V(a + Q(0.14f, 0.21f), y + Q(0.18f, 0.28f), 0.0255f + i * 0.0006f), i % 4 == 1 ? paperY : paper); }
            SetAt(m, o, c, yaw);
        }

        // ------------------------------------------------------------------ the break room (x 6..10.8) and the changing room (x 10.95..15.75), z 10.75..20
        const float LC = 2.95f;                                        // their ceiling
        static void Lockers()
        {
            var l = new GameObject("Locker room").transform; l.SetParent(K.Root, false);
            var s = new MB(K);
            s.Box(V(PX1, LC, 10.75f), V(15.75f, LC + 0.04f, 20f), null, null, null, ceilTile, null, null);
            Wall(s, false, 10.80f, 10.95f, 10.75f, 20f, FL, LC, 1.2f, dado, tileW, blockSide, blockSide, blockSide, (15.5f, 16.7f, FL, 2.25f));
            foreach (var z in new[] { 15.44f, 16.7f }) s.Box(V(10.77f, FL, z), V(10.98f, 2.31f, z + 0.06f), dadoCap); s.Box(V(10.77f, 2.25f, 15.44f), V(10.98f, 2.31f, 16.76f), dadoCap);
            Dado(s, true, 10.75f, 1f, PX1, 10.80f, FL, 1.2f, dado); Dado(s, true, 20f, -1f, PX1, 10.80f, FL, 1.2f, dado); Dado(s, false, PX1, 1f, 10.75f, 20f, FL, 1.2f, dado, (13.95f, 15.05f));
            Dado(s, true, 10.75f, 1f, 10.95f, 15.75f, FL, 1.2f, dado); Dado(s, false, 15.75f, -1f, 10.75f, 17.35f, FL, 1.2f, dado);
            K.Put("Break room shell", s, V(10.9f, 1.5f, 15.4f), l, MapKit.Col.Mesh, 1.3f);

            // ---- the break room: a table in the middle, the kitchen along the partition, a couch before the television, the machines
            var m = new MB(K);
            m.Box(V(7.35f, 0.82f, 11.65f), V(9.25f, 0.855f, 12.55f), deskTop); m.Box(V(7.33f, 0.81f, 11.63f), V(9.27f, 0.82f, 12.57f), brushed); foreach (var x in new[] { 7.45f, 9.1f }) foreach (var z in new[] { 11.75f, 12.4f }) m.Box(V(x, FL, z), V(x + 0.05f, 0.82f, z + 0.05f), steelDark);
            Chair4(m, V(7.85f, FL, 11.35f), 4f); Chair4(m, V(8.75f, FL, 11.32f), -10f); Chair4(m, V(7.95f, FL, 12.92f), 172f); Chair4(m, V(8.95f, FL, 13.15f), 208f);
            foreach (var (x, z) in new[] { (7.7f, 11.95f), (8.6f, 12.25f), (8.85f, 11.85f) }) m.Cyl(x > 8.7f ? redPaint : white, V(x, 0.855f, z), 0.038f, 0.09f, 12, false); m.Box(V(8.05f, 0.855f, 11.95f), V(8.38f, 0.862f, 12.2f), paper); Hat(m, V(8.2f, 0.855f, 12.36f), 35f); m.Box(V(7.5f, 0.855f, 12.2f), V(7.72f, 0.95f, 12.42f), machineBlue);
            // cupboards under and over the counter, the sink, what stands on it, the fridge
            m.Box(V(10.22f, FL + 0.08f, 11.0f), V(10.80f, 0.93f, 14.1f), cabinet); m.Box(V(10.18f, 0.93f, 10.98f), V(10.80f, 0.97f, 14.12f), deskTop); m.Box(V(10.28f, FL, 11.0f), V(10.80f, FL + 0.08f, 14.1f), black);
            for (int i = 0; i < 5; i++) { float z = 11.0f + i * 0.62f; m.Box(V(10.215f, FL + 0.12f, z + 0.01f), V(10.22f, 0.90f, z + 0.61f), white); m.Box(V(10.20f, 0.74f, z + 0.48f), V(10.215f, 0.86f, z + 0.50f), brushed); m.Box(V(10.46f, 1.55f, z), V(10.80f, 2.2f, z + 0.615f), white); m.Box(V(10.445f, 1.6f, z + 0.48f), V(10.46f, 1.72f, z + 0.50f), brushed); }
            m.Box(V(10.30f, 0.971f, 12.9f), V(10.68f, 0.974f, 13.4f), brushed); m.Box(V(10.33f, 0.975f, 12.93f), V(10.65f, 0.977f, 13.37f), black); m.Tube(brushed, new[] { V(10.70f, 0.97f, 13.15f), V(10.70f, 1.22f, 13.15f), V(10.60f, 1.27f, 13.15f), V(10.50f, 1.20f, 13.15f) }, 0.011f, 8);
            m.Box(V(10.30f, 0.97f, 11.15f), V(10.72f, 1.24f, 11.65f), white); m.Box(V(10.295f, 1.0f, 11.18f), V(10.30f, 1.21f, 11.52f), black); m.Box(V(10.45f, 0.97f, 12.0f), V(10.72f, 1.32f, 12.24f), black); m.Cyl(steelDark, V(10.50f, 0.985f, 12.12f), 0.055f, 0.13f, 14, true); m.Box(V(10.44f, 1.25f, 12.04f), V(10.45f, 1.28f, 12.09f), ledRed);
            for (int i = 0; i < 4; i++) m.Cyl(i % 2 == 0 ? white : machineBlue, V(10.62f, 0.97f, 12.42f + i * 0.1f), 0.037f, 0.09f, 12, false);
            m.Box(V(10.10f, FL, 14.25f), V(10.80f, 1.88f, 14.92f), white); m.Box(V(10.095f, 1.25f, 14.25f), V(10.10f, 1.265f, 14.92f), black); foreach (var y in new[] { 0.95f, 1.32f }) m.Box(V(10.06f, y, 14.30f), V(10.10f, y + 0.24f, 14.325f), brushed); for (int i = 0; i < 4; i++) m.Box(V(10.093f, 1.35f + Q(0, 0.3f), 14.45f + i * 0.11f), V(10.099f, 1.45f + Q(0, 0.3f), 14.53f + i * 0.11f), i % 2 == 0 ? paperY : paper);
            // two machines by the back wall, the television over the couch
            foreach (var (x, sign) in new[] { (6.25f, vendA), (7.25f, vendB) }) { m.Box(V(x, FL, 19.2f), V(x + 0.92f, FL + 1.86f, 19.98f), black); PanelN(m, sign, V(x + 0.46f, FL + 0.93f, 19.195f), Vector3.back, 0.9f, 1.8f); }
            { int o = m.V.Count; m.Box(V(-0.95f, 0.10f, -0.02f), V(0.95f, 0.42f, 0.80f), seatRed); m.Box(V(-0.95f, 0.42f, -0.02f), V(0.95f, 0.84f, 0.22f), seatRed); foreach (var a in new[] { -1.08f, 0.95f }) m.Box(V(a, 0.08f, -0.02f), V(a + 0.13f, 0.62f, 0.80f), seatRed); for (int i = 0; i < 2; i++) m.Box(V(-0.93f + i * 0.94f, 0.42f, 0.22f), V(-0.01f + i * 0.94f, 0.50f, 0.81f), seatRed); SetAt(m, o, V(9.62f, FL, 19.9f), 180f); }
            Monitor(m, V(6.05f + 0.02f, 2.05f, 18.4f), 90f, 0.92f, 0.52f, camB); m.Tube(steelDark, new[] { V(PX1, 2.05f, 18.4f), V(6.03f, 2.05f, 18.4f) }, 0.03f, 6);
            m.Box(V(8.75f, FL, 18.2f), V(9.75f, 0.48f, 18.7f), wood); m.Box(V(8.95f, 0.48f, 18.3f), V(9.2f, 0.488f, 18.6f), paper); m.Cyl(brushed, V(9.5f, 0.48f, 18.45f), 0.06f, 0.025f, 14, true);
            // the boards, the clock's cards by the door
            PanelN(m, days, V(8.0f, 2.0f, 10.762f), Vector3.forward, 1.35f, 0.9f); Board(m, V(9.8f, 1.95f, 19.995f), 180f, 1.5f, 0.85f, 12); PanelN(m, ppe, V(PX1 + 0.012f, 1.85f, 12.6f), Vector3.right, 0.5f, 0.66f);
            m.Box(V(PX1, 1.25f, 15.35f), V(PX1 + 0.16f, 1.6f, 15.62f), white); m.Box(V(PX1, 1.0f, 15.78f), V(PX1 + 0.05f, 1.75f, 16.38f), steelDark); for (int i = 0; i < 12; i++) m.Box(V(PX1 + 0.05f, 1.06f + (i % 6) * 0.11f, 15.83f + (i / 6) * 0.28f), V(PX1 + 0.058f, 1.15f + (i % 6) * 0.11f, 16.05f + (i / 6) * 0.28f), i % 5 == 3 ? paperY : paper);
            Clock(m, V(9.4f, 2.45f, 10.756f), Vector3.forward, 0.15f, black, white);
            K.Put("Break room things", m, V(8.5f, 1f, 15f), l, MapKit.Col.Mesh, 1.3f);
            K.Model("metal_trash_can", V(9.75f, FL, 15.25f), 0, 0.62f, l, MapKit.Col.Box, keep: "metal_trash_can_rust");

            // ---- the changing room: lockers on two walls, a bench between, the wash trough with its mirrors, three showers
            var c = new MB(K);
            LockerRow(c, V(15.75f, FL, 11.35f), -90f, 14, 6); LockerRow(c, V(11.10f, FL, 10.755f), 0f, 10, 3);
            for (int i = 0; i < 3; i++) c.Box(V(13.12f + i * 0.125f, 0.52f, 12.2f), V(13.23f + i * 0.125f, 0.55f, 15.6f), wood); foreach (var z in new[] { 12.35f, 13.85f, 15.35f }) { c.Box(V(13.15f, FL, z), V(13.19f, 0.52f, z + 0.05f), steelDark); c.Box(V(13.44f, FL, z), V(13.48f, 0.52f, z + 0.05f), steelDark); c.Box(V(13.15f, 0.49f, z), V(13.48f, 0.52f, z + 0.05f), steelDark); }
            c.Box(V(13.12f, 0.55f, 12.6f), V(13.46f, 0.60f, 13.0f), clothA); c.Box(V(13.16f, 0.60f, 12.68f), V(13.42f, 0.63f, 12.95f), clothB); Hat(c, V(13.30f, 0.55f, 14.4f), 100f);
            foreach (var (x, z, y) in new[] { (12.95f, 13.1f, 15f), (12.85f, 13.3f, -20f), (13.75f, 14.7f, 70f) }) { int o = c.V.Count; c.Box(V(-0.05f, 0, -0.14f), V(0.05f, 0.08f, 0.14f), black); c.Box(V(-0.05f, 0.08f, -0.14f), V(0.05f, 0.24f, -0.01f), cardB); SetAt(c, o, V(x, FL, z), y); }
            c.Box(V(10.95f, 0.72f, 17.6f), V(11.42f, 0.95f, 19.7f), white); c.Box(V(11.0f, 0.95f, 17.66f), V(11.37f, 0.953f, 19.64f), brushed); c.Tube(brushed, new[] { V(11.2f, 0.72f, 18.6f), V(11.2f, FL, 18.6f) }, 0.03f, 8); foreach (var z in new[] { 17.7f, 19.5f }) c.Box(V(10.95f, FL, z), V(11.35f, 0.72f, z + 0.06f), white);
            c.Tube(brushed, new[] { V(10.98f, 1.15f, 17.7f), V(10.98f, 1.15f, 19.6f) }, 0.012f, 7); for (int i = 0; i < 3; i++) { float z = 18.0f + i * 0.65f; c.Tube(brushed, new[] { V(10.98f, 1.15f, z), V(11.12f, 1.15f, z), V(11.13f, 1.08f, z) }, 0.011f, 7); c.Box(V(10.95f, 1.35f, z - 0.24f), V(10.962f, 1.95f, z + 0.24f), mirrorM); }
            // the showers: tiled walls, a kerb, walls between, their pipes; a curtain in one
            c.Box(V(12.3f, FL, 17.35f), V(15.75f, FL + 0.09f, 17.45f), tileW); Dado(c, false, 15.75f, -1f, 17.45f, 20f, FL, 2.2f, tileW); Dado(c, true, 20f, -1f, 10.95f, 15.75f, FL, 2.2f, tileW);
            c.Box(V(12.3f, FL, 17.35f), V(12.4f, 2.1f, 20f), tileW); foreach (var x in new[] { 13.48f, 14.58f }) c.Box(V(x, FL, 18.1f), V(x + 0.07f, 2.0f, 20f), tileW);
            c.Tube(brushed, new[] { V(12.4f, 2.28f, 19.96f), V(15.7f, 2.28f, 19.96f) }, 0.016f, 7);
            for (int i = 0; i < 3; i++) { float x = 12.94f + i * 1.12f; c.Tube(brushed, new[] { V(x, 2.28f, 19.96f), V(x, 1.15f, 19.96f) }, 0.012f, 7); c.Tube(brushed, new[] { V(x, 2.12f, 19.96f), V(x, 2.16f, 19.75f), V(x, 2.10f, 19.66f) }, 0.012f, 7); Lathe(c, brushed, V(x, 2.05f, 19.65f), new[] { (0.06f, 0f), (0.05f, 0.03f), (0.015f, 0.06f) }, 14); c.Box(V(x - 0.05f, 1.1f, 19.93f), V(x + 0.05f, 1.2f, 19.97f), brushed); c.Cyl(steelDark, V(x, FL, 18.9f), 0.07f, 0.004f, 14, true); }
            c.Tube(brushed, new[] { V(12.4f, 2.05f, 18.05f), V(15.75f, 2.05f, 18.05f) }, 0.012f, 7);
            for (int i = 0; i < 16; i++) { float x = 14.70f + i * 0.036f; int o = c.V.Count; c.Box(V(-0.022f, FL + 0.14f, -0.004f), V(0.022f, 2.04f, 0.004f), white); SetAt(c, o, V(x, 0, 18.05f), i % 2 == 0 ? 52f : -52f); }
            K.Put("Changing room things", c, V(13.4f, 1f, 15.4f), l, MapKit.Col.Mesh, 1.3f);
            K.Model("WetFloorSign_01", V(12.5f, FL, 16.9f), 25, 0.62f, l, MapKit.Col.Box); K.Model("plastic_broom", V(11.65f, FL, 19.85f), 180, 1.35f, l, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ the shop (x 6..15.75, z 0.25..10.5; its opening onto the hall z 7..10)
        static void Shop()
        {
            var s = new GameObject("Shop").transform; s.SetParent(K.Root, false);
            var mb = new MB(K);
            Dado(mb, true, HZ0, 1f, PX1, 15.75f, FL, 1.35f, dado, (8.85f, 12.15f)); Dado(mb, false, 15.75f, -1f, HZ0, 10.5f, FL, 1.35f, dado); Dado(mb, true, 10.5f, -1f, PX1, 15.75f, FL, 1.35f, dado); Dado(mb, false, PX1, 1f, HZ0, 10.5f, FL, 1.35f, dado, (6.95f, 10.05f));
            // the bench along the east wall: drawers, a vise, a grinder, bins, the board of tools, a lamp on an arm
            mb.Box(V(14.95f, 0.90f, 0.6f), V(15.74f, 0.96f, 6.4f), wood); foreach (var z in new[] { 0.65f, 3.4f, 6.25f }) foreach (var x in new[] { 15.0f, 15.62f }) mb.Box(V(x, FL, z), V(x + 0.07f, 0.90f, z + 0.07f), steelDark); mb.Box(V(15.0f, 0.28f, 0.65f), V(15.7f, 0.31f, 6.3f), steelDark);
            for (int k = 0; k < 2; k++) { float z0 = 0.95f + k * 3.6f; mb.Box(V(15.05f, 0.32f, z0), V(15.70f, 0.89f, z0 + 0.6f), machineBlue); for (int i = 0; i < 3; i++) { mb.Box(V(15.04f, 0.35f + i * 0.18f, z0 + 0.02f), V(15.05f, 0.50f + i * 0.18f, z0 + 0.58f), machineBlue); mb.Box(V(15.01f, 0.44f + i * 0.18f, z0 + 0.18f), V(15.04f, 0.46f + i * 0.18f, z0 + 0.42f), brushed); } }
            mb.Box(V(14.98f, 0.96f, 2.62f), V(15.22f, 1.02f, 2.88f), machineBlue); mb.Box(V(15.06f, 1.02f, 2.66f), V(15.20f, 1.14f, 2.84f), machineBlue); mb.Box(V(14.92f, 1.04f, 2.66f), V(14.99f, 1.16f, 2.84f), machineBlue); mb.Tube(brushed, new[] { V(15.05f, 1.07f, 2.75f), V(14.80f, 1.07f, 2.75f) }, 0.014f, 8); mb.Tube(brushed, new[] { V(14.80f, 0.97f, 2.75f), V(14.80f, 1.17f, 2.75f) }, 0.008f, 6);
            mb.Box(V(15.25f, 0.96f, 4.15f), V(15.45f, 1.0f, 4.45f), machineGreen); Drum(mb, machineGreen, V(15.35f, 1.13f, 4.18f), V(15.35f, 1.13f, 4.42f), 0.075f, 16); foreach (var z in new[] { 4.03f, 4.49f }) Drum(mb, rubber, V(15.35f, 1.13f, z), V(15.35f, 1.13f, z + 0.04f), 0.10f, 20);
            mb.Box(V(15.71f, 1.42f, 0.9f), V(15.745f, 2.45f, 6.1f), K.Plain("fl_pegboard", new Color(0.42f, 0.36f, 0.27f), 0.15f));
            for (int i = 0; i < 12; i++) { float z = 1.15f + i * 0.17f, L = 0.12f + i * 0.012f; mb.Box(V(15.695f, 2.22f - L, z - 0.010f), V(15.71f, 2.22f, z + 0.010f), brushed); mb.Box(V(15.692f, 2.20f, z - 0.021f), V(15.71f, 2.255f, z + 0.021f), brushed); }      // spanners, by their size
            for (int i = 0; i < 6; i++) { float z = 3.45f + i * 0.16f; mb.Tube(i % 2 == 0 ? redPaint : pipeY, new[] { V(15.69f, 2.24f, z), V(15.69f, 2.13f, z) }, 0.015f, 7); mb.Tube(brushed, new[] { V(15.69f, 2.13f, z), V(15.69f, 1.95f, z) }, 0.004f, 5); }
            foreach (var (z, h) in new[] { (4.65f, 0.30f), (4.95f, 0.34f), (5.3f, 0.26f) }) { mb.Tube(wood, new[] { V(15.69f, 2.28f - h, z), V(15.69f, 2.24f, z) }, 0.014f, 7); mb.Box(V(15.655f, 2.22f, z - 0.065f), V(15.71f, 2.275f, z + 0.055f), steelDark); }
            for (int i = 0; i < 10; i++) { float z = 1.2f + i * 0.21f; mb.Box(V(15.58f, 1.46f + (i % 2) * 0.13f, z), V(15.71f, 1.56f + (i % 2) * 0.13f, z + 0.19f), i % 3 == 0 ? redPaint : i % 3 == 1 ? machineBlue : pipeY); }
            { int o = mb.V.Count; mb.Cyl(black, V(0, 0, 0), 0.08f, 0.03f, 14, true); mb.Tube(black, new[] { V(0, 0.03f, 0), V(0, 0.42f, -0.12f), V(0, 0.58f, 0.18f) }, 0.010f, 6); Lathe(mb, machineGreen, V(0, 0.47f, 0.22f), new[] { (0.10f, 0f), (0.06f, 0.11f), (0.03f, 0.15f) }, 16, true, white); SetAt(mb, o, V(15.5f, 0.96f, 3.6f), -110f); }
            // the lathe in the middle: its bed on two feet, the headstock with the chuck, a bar in it, the carriage and its wheels, the tray of chips
            {
                int o = mb.V.Count; foreach (var x in new[] { -1.15f, 0.75f }) mb.Box(V(x, 0, -0.26f), V(x + 0.42f, 0.62f, 0.26f), machineGreen); mb.Box(V(-1.25f, 0.62f, -0.36f), V(1.25f, 0.66f, 0.40f), steelDark); mb.Box(V(-1.2f, 0.72f, -0.17f), V(1.2f, 0.90f, 0.17f), machineGreen); foreach (var z in new[] { -0.13f, 0.09f }) mb.Box(V(-0.55f, 0.90f, z), V(1.2f, 0.925f, z + 0.04f), brushed);
                mb.Box(V(-1.22f, 0.66f, -0.24f), V(-0.55f, 1.30f, 0.25f), machineGreen); for (int i = 0; i < 3; i++) { mb.Cyl(black, V(-1.05f + i * 0.17f, 1.30f, 0.05f), 0.02f, 0.05f, 8, true); Drum(mb, black, V(-1.05f + i * 0.17f, 1.15f, 0.25f), V(-1.05f + i * 0.17f, 1.15f, 0.29f), 0.035f, 12); } mb.Box(V(-0.72f, 0.75f, 0.25f), V(-0.62f, 0.90f, 0.265f), redPaint);
                Drum(mb, brushed, V(-0.55f, 1.09f, 0f), V(-0.43f, 1.09f, 0f), 0.135f, 24); for (int i = 0; i < 3; i++) { float a = i * 2.094f; mb.Box(V(-0.44f, 1.09f + Mathf.Sin(a) * 0.07f - 0.022f, Mathf.Cos(a) * 0.07f - 0.022f), V(-0.385f, 1.09f + Mathf.Sin(a) * 0.07f + 0.022f, Mathf.Cos(a) * 0.07f + 0.022f), steelDark); } mb.Tube(brushed, new[] { V(-0.43f, 1.09f, 0), V(0.42f, 1.09f, 0) }, 0.034f, 14);
                mb.Box(V(-0.05f, 0.92f, -0.24f), V(0.27f, 0.985f, 0.28f), machineGreen); mb.Box(V(0.02f, 0.985f, 0.02f), V(0.18f, 1.05f, 0.24f), steelDark); mb.Box(V(0.05f, 1.05f, -0.02f), V(0.12f, 1.09f, 0.16f), brushed); mb.Box(V(-0.05f, 0.68f, 0.18f), V(0.27f, 0.92f, 0.27f), machineGreen); Drum(mb, brushed, V(0.11f, 0.80f, 0.27f), V(0.11f, 0.80f, 0.30f), 0.085f, 18); mb.Tube(black, new[] { V(0.17f, 0.85f, 0.30f), V(0.17f, 0.85f, 0.36f) }, 0.010f, 7);
                mb.Box(V(0.72f, 0.92f, -0.12f), V(1.05f, 1.19f, 0.12f), machineGreen); Drum(mb, brushed, V(0.42f, 1.09f, 0), V(0.72f, 1.09f, 0), 0.028f, 12); Drum(mb, brushed, V(1.05f, 1.09f, 0), V(1.09f, 1.09f, 0), 0.08f, 18); mb.Box(V(-0.55f, 0.95f, -0.40f), V(1.2f, 1.42f, -0.385f), machineGreen);
                for (int i = 0; i < 40; i++) { var p = V(Q(-0.5f, 0.6f), 0.662f, Q(-0.3f, 0.36f)); mb.Tube(brushed, new[] { p, p + V(Q(-0.03f, 0.03f), Q(0.005f, 0.03f), Q(-0.03f, 0.03f)), p + V(Q(-0.05f, 0.05f), 0.004f, Q(-0.05f, 0.05f)) }, 0.0016f, 3); }
                SetAt(mb, o, V(11.3f, FL, 4.3f), 180f);
                mb.Box(V(10.1f, FL, 3.05f), V(12.4f, FL + 0.016f, 3.80f), rubber); foreach (var (a, b, e, f) in new[] { (9.7f, 2.7f, 12.9f, 2.78f), (9.7f, 5.1f, 12.9f, 5.18f), (9.7f, 2.78f, 9.78f, 5.1f), (12.82f, 2.78f, 12.9f, 5.1f) }) mb.Box(V(a, FL, b), V(e, FL + 0.003f, f), null, null, lineYellow, null, null, null);
            }
            // the welding bay: its table with work on it, the set, two bottles on their cart
            mb.Box(V(7.0f, 0.82f, 1.3f), V(8.7f, 0.86f, 2.4f), steelDark); foreach (var x in new[] { 7.05f, 8.58f }) foreach (var z in new[] { 1.35f, 2.28f }) mb.Box(V(x, FL, z), V(x + 0.07f, 0.82f, z + 0.07f), steelDark); mb.Box(V(7.5f, 0.86f, 1.6f), V(8.2f, 0.88f, 2.1f), rust); mb.Box(V(7.83f, 0.88f, 1.62f), V(7.86f, 1.12f, 2.08f), rust); mb.Box(V(8.35f, 0.86f, 1.45f), V(8.55f, 0.98f, 1.6f), redPaint);
            { int o = mb.V.Count; Lathe(mb, black, V(0, 0, 0), new[] { (0.12f, 0f), (0.13f, 0.10f), (0.10f, 0.20f), (0.03f, 0.25f), (0f, 0.25f) }, 16); mb.Box(V(-0.055f, 0.09f, 0.115f), V(0.055f, 0.15f, 0.135f), greenPaint); SetAt(mb, o, V(7.25f, 0.86f, 2.15f), 200f); }
            mb.Box(V(9.0f, FL + 0.08f, 1.3f), V(9.45f, 0.88f, 2.1f), machineBlue); mb.Box(V(9.05f, 0.88f, 1.4f), V(9.4f, 0.90f, 2.0f), black); PanelN(mb, voltage, V(9.225f, 0.62f, 2.105f), Vector3.forward, 0.2f, 0.15f); mb.Tube(black, new[] { V(9.2f, 0.5f, 1.3f), V(9.1f, FL + 0.03f, 0.9f), V(8.5f, FL + 0.02f, 0.75f), V(7.9f, FL + 0.02f, 0.95f), V(7.7f, FL + 0.3f, 1.25f), V(7.75f, 0.90f, 1.5f) }, 0.013f, 6);
            mb.Tube(steelDark, new[] { V(6.3f, FL, 4.0f), V(6.3f, 2.15f, 4.0f), V(9.2f, 2.15f, 4.0f), V(9.2f, FL, 4.0f) }, 0.02f, 6);
            foreach (var (z, col) in new[] { (0.75f, K.Plain("fl_oxygen", new Color(0.12f, 0.3f, 0.16f), 0.45f)), (1.02f, K.Plain("fl_acet", new Color(0.35f, 0.08f, 0.08f), 0.45f)) }) { mb.Cyl(col, V(6.25f, FL + 0.08f, z), 0.11f, 1.30f, 16, false); Lathe(mb, col, V(6.25f, FL + 1.38f, z), new[] { (0.11f, 0f), (0.08f, 0.08f), (0.04f, 0.13f) }, 16); mb.Cyl(brushed, V(6.25f, FL + 1.51f, z), 0.025f, 0.08f, 8, true); Drum(mb, white, V(6.28f, FL + 1.55f, z), V(6.33f, FL + 1.55f, z), 0.035f, 12); }
            mb.Box(V(6.08f, FL + 0.04f, 0.58f), V(6.45f, FL + 0.08f, 1.2f), redPaint); mb.Tube(black, new[] { V(PX1, 1.0f, 0.55f), V(6.40f, 1.0f, 0.88f), V(PX1, 1.0f, 1.22f) }, 0.006f, 4);
            // bars and pipes in their rack by the shutter, sheets leaning
            foreach (var x in new[] { 12.45f, 14.35f }) { mb.Box(V(x, FL, 0.28f), V(x + 0.07f, 2.1f, 0.36f), pipeY); for (int k = 0; k < 4; k++) mb.Box(V(x, 0.5f + k * 0.45f, 0.36f), V(x + 0.07f, 0.56f + k * 0.45f, 0.86f), pipeY); }
            for (int k = 0; k < 4; k++) for (int i = 0; i < 6; i++) { float z = 0.42f + i * 0.075f, r = Q(0.014f, 0.034f), a = Q(12.0f, 12.35f), b = Q(14.5f, 14.8f); mb.Tube(i % 3 == 0 ? rust : i % 3 == 1 ? brushed : steelDark, new[] { V(a, 0.56f + k * 0.45f + r, z), V(b, 0.56f + k * 0.45f + r, z) }, r, 8); }
            // the hoist: an A-frame with a chain, a motor hanging in it
            foreach (var x in new[] { 9.55f, 11.75f }) { mb.Tube(pipeY, new[] { V(x, FL + 0.05f, 7.0f), V(x, 2.62f, 7.75f), V(x, FL + 0.05f, 8.5f) }, 0.04f, 8); mb.Tube(pipeY, new[] { V(x, 0.95f, 7.27f), V(x, 0.95f, 8.23f) }, 0.025f, 6); foreach (var z in new[] { 7.0f, 8.5f }) Drum(mb, rubber, V(x - 0.03f, FL + 0.05f, z), V(x + 0.03f, FL + 0.05f, z), 0.05f, 12); }
            mb.Box(V(9.45f, 2.60f, 7.69f), V(11.85f, 2.76f, 7.81f), pipeY); mb.Box(V(10.55f, 2.36f, 7.66f), V(10.78f, 2.60f, 7.84f), redPaint); for (int i = 0; i < 26; i++) { int o = mb.V.Count; mb.Tube(steelDark, new[] { V(0, 0, -0.012f), V(0, 0.036f, -0.012f), V(0, 0.036f, 0.012f), V(0, 0, 0.012f), V(0, 0, -0.012f) }, 0.0035f, 4); SetAt(mb, o, V(10.66f, 2.33f - i * 0.036f, 7.75f), i % 2 == 0 ? 0f : 90f); }
            { int o = mb.V.Count; Drum(mb, machineBlue, V(-0.38f, 0, 0), V(0.38f, 0, 0), 0.25f, 22); for (int i = 0; i < 9; i++) Drum(mb, machineBlue, V(-0.30f + i * 0.07f, 0, 0), V(-0.285f + i * 0.07f, 0, 0), 0.275f, 22); Drum(mb, brushed, V(0.38f, 0, 0), V(0.56f, 0, 0), 0.03f, 12); mb.Box(V(-0.15f, 0.2f, -0.1f), V(0.12f, 0.32f, 0.1f), machineBlue); mb.Tube(steelDark, new[] { V(-0.3f, 0.2f, 0), V(0, 0.58f, 0), V(0.3f, 0.2f, 0) }, 0.012f, 6); mb.Box(V(-0.3f, -0.29f, -0.2f), V(0.3f, -0.24f, 0.2f), machineBlue); SetAt(mb, o, V(10.66f, 0.82f, 7.75f), 24f); }
            // the tool crib in the corner: a cage with its gate open, shelves in it, a counter to hand things over
            WireFence(mb, V(12.75f, 0, 7.55f), V(12.75f, 0, 8.75f), FL + 0.02f, 2.35f, steelDark); WireFence(mb, V(12.75f, 0, 9.7f), V(12.75f, 0, 10.45f), FL + 0.02f, 2.35f, steelDark); WireFence(mb, V(12.75f, 0, 7.55f), V(15.7f, 0, 7.55f), FL + 0.02f, 2.35f, steelDark); WireFence(mb, V(11.83f, 0, 9.72f), V(12.73f, 0, 9.72f), FL + 0.05f, 2.1f, steelDark);
            K.Put("Shop things", mb, V(11f, 1f, 5f), s, MapKit.Col.Mesh, 1.2f);
            var sh = new MB(K);
            Shelves(sh, V(15.45f, FL, 10.46f), 180f, 2.45f, 0.5f, 2.05f, 5); Shelves(sh, V(15.72f, FL, 7.75f), -90f, 2.1f, 0.45f, 2.05f, 5); Shelves(sh, V(9.3f, FL, 10.46f), 180f, 2.6f, 0.5f, 2.15f, 5);
            K.Put("Shop shelves", sh, V(12.5f, 1f, 10f), s, MapKit.Col.Mesh, 1.2f);
            var cu = new MB(K);
            for (float x = 6.35f; x < 9.1f; x += 0.42f)
                cu.Quad(weldCurtain, V(x, FL + 0.15f, 4.0f), V(x, 2.1f, 4.0f), V(Mathf.Min(x + 0.4f, 9.15f), 2.1f, 4.0f), V(Mathf.Min(x + 0.4f, 9.15f), FL + 0.15f, 4.0f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Welding curtain", cu, V(8.1f, 1f, 4.0f), s, MapKit.Col.None, 1f, shadows: false, baked: false);
            K.Model("metal_tool_chest", V(13.6f, FL, 6.75f), 0, 1.0f, s, MapKit.Col.Box);
            K.Model("tool_cart", V(13.6f, FL, 3.4f), 80, 0.95f, s, MapKit.Col.Box);
            K.Model("Barrel_01", V(6.5f, FL, 5.0f), 30, 0.9f, s, MapKit.Col.Box); K.Model("Barrel_01", V(6.52f, FL, 5.75f), 140, 0.9f, s, MapKit.Col.Box);
            K.Model("metal_stool_01", V(14.45f, FL, 4.3f), 30, 0.62f, s, MapKit.Col.Box);
            K.Model("metal_jerrycan", V(9.95f, FL, 0.75f), 30, 0.45f, s, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ the electrical room (x 6..15.75, z 20.25..29.75): Token sits on the switchgear
        // one cabinet of the switchgear, its front towards +z, w wide; kind 0 meters, 1 breakers, 2 standing open
        static void Gear(MB m, Vector3 at, float yaw, int kind)
        {
            int o = m.V.Count; const float w = 0.98f, d = 0.7f, h = 2.2f; m.Box(V(0, 0, 0), V(w, h, d), cabinet); m.Box(V(0, 0, d), V(w, 0.09f, d + 0.004f), black);
            if (kind == 2)
            {
                m.Box(V(0.05f, 0.14f, d), V(w - 0.05f, h - 0.08f, d + 0.003f), black);
                for (int r = 0; r < 4; r++) { m.Box(V(0.12f, 0.45f + r * 0.42f, d + 0.003f), V(w - 0.12f, 0.62f + r * 0.42f, d + 0.06f), panelGrey); for (int i = 0; i < 8; i++) m.Box(V(0.15f + i * 0.085f, 0.50f + r * 0.42f, d + 0.06f), V(0.21f + i * 0.085f, 0.57f + r * 0.42f, d + 0.075f), i == 3 && r == 1 ? redPaint : black); }
                for (int i = 0; i < 12; i++) { float a = 0.14f + i * 0.06f, y = 0.62f + (i % 3) * 0.42f; m.Tube(i % 3 == 0 ? redPaint : i % 3 == 1 ? machineBlue : pipeY, new[] { V(a, y, d + 0.02f), V(a + Q(-0.05f, 0.05f), y + 0.1f, d + Q(0.05f, 0.12f)), V(a + Q(-0.08f, 0.08f), y + 0.24f, d + 0.02f) }, 0.006f, 5); }
                int k = m.V.Count; m.Box(V(0, 0.12f, 0), V(0.9f, h - 0.06f, 0.025f), cabinet); m.Box(V(0.78f, 1.0f, 0.025f), V(0.82f, 1.2f, 0.06f), brushed); SetAt(m, k, V(0.02f, 0, d + 0.01f), -118f);
            }
            else
            {
                m.Box(V(0.05f, 0.14f, d), V(w - 0.05f, h - 0.08f, d + 0.012f), panelGrey); m.Box(V(w - 0.16f, 1.0f, d + 0.012f), V(w - 0.11f, 1.2f, d + 0.045f), brushed);
                if (kind == 0) for (int i = 0; i < 3; i++) { Drum(m, black, V(0.2f + i * 0.22f, 1.78f, d + 0.012f), V(0.2f + i * 0.22f, 1.78f, d + 0.03f), 0.085f, 18); Drum(m, white, V(0.2f + i * 0.22f, 1.78f, d + 0.03f), V(0.2f + i * 0.22f, 1.78f, d + 0.033f), 0.072f, 18); int k = m.V.Count; m.Box(V(-0.003f, 0, 0), V(0.003f, 0.06f, 0.002f), redPaint); var q = Quaternion.Euler(0, 0, Q(-60, 60)); for (int j = k; j < m.V.Count; j++) { m.V[j] = q * m.V[j] + V(0.2f + i * 0.22f, 1.755f, d + 0.034f); m.N[j] = q * m.N[j]; } }
                else for (int i = 0; i < 6; i++) { float x = 0.14f + (i % 3) * 0.23f, y = 1.45f + (i / 3) * 0.28f; m.Box(V(x, y, d + 0.012f), V(x + 0.17f, y + 0.2f, d + 0.03f), black); m.Box(V(x + 0.07f, y + 0.05f, d + 0.03f), V(x + 0.10f, y + 0.15f, d + 0.06f), i == 4 ? redPaint : steelDark); }
                for (int i = 0; i < 3; i++) m.Box(V(0.18f + i * 0.1f, 1.30f, d + 0.012f), V(0.21f + i * 0.1f, 1.33f, d + 0.022f), rr.NextDouble() < 0.25 ? ledRed : ledGreen); for (int i = 0; i < 5; i++) m.Box(V(0.2f, 0.32f + i * 0.05f, d + 0.012f), V(w - 0.2f, 0.335f + i * 0.05f, d + 0.016f), black);
            }
            SetAt(m, o, at, yaw);
        }
        static void Electrical()
        {
            var e = new GameObject("Electrical room").transform; e.SetParent(K.Root, false);
            var mb = new MB(K);
            Dado(mb, true, 20.25f, 1f, PX1, 15.75f, FL, 1.35f, dado); Dado(mb, false, PX1, 1f, 20.25f, HZ1, FL, 1.35f, dado, (23.95f, 25.05f));
            // the row along the east wall (Token sits on it), a second one back to back with a third in the middle: two aisles
            int[] kinds = { 0, 1, 0, 1, 0, 2, 1 }; for (int i = 0; i < 7; i++) Gear(mb, V(15.75f, FL, 21.0f + i), -90f, kinds[i]);
            for (int i = 0; i < 5; i++) { Gear(mb, V(11.45f, FL, 22.98f + i), 90f, i == 1 ? 2 : i % 2); Gear(mb, V(11.45f, FL, 22.0f + i), -90f, (i + 1) % 2); }
            foreach (var (x, a, b) in new[] { (14.05f, 21.0f, 28.0f), (12.25f, 21.9f, 27.1f), (9.65f, 21.9f, 27.0f) }) mb.Box(V(x, FL, a), V(x + 0.8f, FL + 0.014f, b), rubber);
            PanelN(mb, voltage, V(15.742f, FL + 1.75f, 20.65f), Vector3.left, 0.42f, 0.32f); PanelN(mb, voltage, V(PX1 + 0.012f, 1.85f, 23.4f), Vector3.right, 0.5f, 0.38f); PanelN(mb, lockout, V(PX1 + 0.012f, 1.75f, 25.6f), Vector3.right, 0.42f, 0.56f); PanelN(mb, voltage, V(11.45f, FL + 1.75f, 21.995f), Vector3.back, 0.5f, 0.38f);
            // ladders of cable under the ceiling, the cables coming down into every cabinet
            void Ladder(Vector3 a, Vector3 b) { var d = (b - a).normalized; var s = Vector3.Cross(Vector3.up, d) * 0.24f; float L = (b - a).magnitude; foreach (var k in new[] { -1f, 1f }) mb.Tube(steelDark, new[] { a + s * k, b + s * k }, 0.016f, 5); for (float t = 0.15f; t < L; t += 0.3f) mb.Tube(steelDark, new[] { a + d * t - s, a + d * t + s }, 0.009f, 4); for (int k = 0; k < 6; k++) { var q = s * (-0.75f + k * 0.3f) + V(0, 0.035f, 0); mb.Tube(k == 2 ? steelDark : black, new[] { a + q, (a + b) / 2 + q + V(0, Q(0, 0.02f), 0), b + q }, 0.021f, 6); } }
            Ladder(V(15.35f, 3.35f, 20.4f), V(15.35f, 3.35f, 29.6f)); Ladder(V(11.45f, 3.35f, 21.0f), V(11.45f, 3.35f, 29.5f)); Ladder(V(6.1f, 3.15f, 21.2f), V(15.6f, 3.15f, 21.2f)); Ladder(V(6.4f, 3.35f, 21.4f), V(6.4f, 3.35f, 29.5f));
            for (int i = 0; i < 7; i++) if (i != 4 && i != 5) for (int k = 0; k < 3; k++) mb.Tube(black, new[] { V(15.42f + k * 0.07f, FL + 2.2f, 21.35f + i + k * 0.09f), V(15.42f + k * 0.07f, 3.0f, 21.4f + i), V(15.35f, 3.36f, 21.5f + i) }, 0.018f, 6);
            for (int i = 0; i < 5; i++) for (int k = 0; k < 4; k++) mb.Tube(black, new[] { V(11.12f + k * 0.2f, FL + 2.2f, 22.4f + i), V(11.2f + k * 0.15f, 2.9f, 22.45f + i), V(11.36f + k * 0.05f, 3.36f, 22.6f + i) }, 0.018f, 6);
            // the transformer behind its fence
            mb.Box(V(7.0f, FL, 27.75f), V(8.9f, FL + 1.75f, 29.45f), machineGreen); for (float x = 7.08f; x < 8.9f; x += 0.10f) mb.Box(V(x, FL + 0.2f, 27.62f), V(x + 0.018f, FL + 1.55f, 27.75f), machineGreen); for (float z = 27.85f; z < 29.4f; z += 0.10f) mb.Box(V(8.9f, FL + 0.2f, z), V(9.03f, FL + 1.55f, z + 0.018f), machineGreen);
            for (int k = 0; k < 3; k++) { float x = 7.4f + k * 0.55f; Lathe(mb, white, V(x, FL + 1.75f, 28.6f), new[] { (0.075f, 0f), (0.05f, 0.04f), (0.075f, 0.08f), (0.045f, 0.12f), (0.07f, 0.16f), (0.04f, 0.20f), (0.06f, 0.24f), (0.03f, 0.30f), (0f, 0.31f) }, 14); mb.Tube(black, new[] { V(x, FL + 2.05f, 28.6f), V(x - 0.1f, 2.9f, 28.62f), V(6.45f, 3.36f, 28.4f + k * 0.2f) }, 0.022f, 7); }
            WireFence(mb, V(PX1 + 0.03f, 0, 27.0f), V(9.6f, 0, 27.0f), FL + 0.02f, 2.1f, pipeY); WireFence(mb, V(9.6f, 0, 27.0f), V(9.6f, 0, 29.72f), FL + 0.02f, 2.1f, pipeY); mb.Box(V(7.5f, 1.25f, 26.965f), V(8.0f, 1.63f, 26.975f), black); PanelN(mb, voltage, V(7.75f, 1.44f, 26.963f), Vector3.back, 0.48f, 0.36f);
            // batteries on their rack by the door, the compressor
            foreach (var x in new[] { 7.0f, 9.95f }) foreach (var z in new[] { 20.32f, 20.78f }) mb.Box(V(x, FL, z), V(x + 0.05f, 1.35f, z + 0.05f), pipeY);
            for (int r = 0; r < 2; r++) { mb.Box(V(6.98f, 0.42f + r * 0.6f, 20.30f), V(10.02f, 0.46f + r * 0.6f, 20.85f), pipeY); for (int i = 0; i < 12; i++) { float x = 7.08f + i * 0.243f; mb.Box(V(x, 0.46f + r * 0.6f, 20.38f), V(x + 0.21f, 0.80f + r * 0.6f, 20.78f), i % 5 == 3 ? panelGrey : black); foreach (var z in new[] { 20.46f, 20.70f }) mb.Cyl(z < 20.5f ? redPaint : brushed, V(x + 0.105f, 0.80f + r * 0.6f, z), 0.018f, 0.03f, 8, true); if (i < 11) mb.Box(V(x + 0.09f, 0.825f + r * 0.6f, i % 2 == 0 ? 20.45f : 20.69f), V(x + 0.36f, 0.835f + r * 0.6f, i % 2 == 0 ? 20.47f : 20.71f), brushed); } }
            Drum(mb, redPaint, V(13.5f, FL + 0.55f, 29.25f), V(15.1f, FL + 0.55f, 29.25f), 0.34f, 20); foreach (var x in new[] { 13.7f, 14.9f }) mb.Box(V(x - 0.05f, FL, 29.0f), V(x + 0.05f, FL + 0.26f, 29.5f), steelDark); mb.Box(V(13.9f, FL + 0.87f, 29.05f), V(14.4f, FL + 1.2f, 29.45f), machineBlue); Drum(mb, black, V(14.46f, FL + 1.06f, 29.25f), V(14.50f, FL + 1.06f, 29.25f), 0.18f, 20);
            K.Put("Switchgear", mb, V(11f, 1.2f, 25f), e, MapKit.Col.Mesh, 1.2f);
            K.Model("korean_fire_extinguisher_01", V(PX1 + 0.3f, FL, 22.4f), 90, 0.55f, e, MapKit.Col.Box); K.Model("cardboard_box_01", V(10.15f, FL, 29.35f), 15, 0.42f, e, MapKit.Col.Box); K.Model("metal_stool_01", V(10.4f, FL, 28.6f), 15, 0.62f, e, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ the control room (x 6..13, z 10..20, upstairs; its door z 18.5..19.5)
        static void ControlRoom()
        {
            var r = new GameObject("Control room").transform; r.SetParent(K.Root, false);
            var s = new MB(K);
            s.Box(V(PX1 + 0.02f, UF, 10.02f), V(12.98f, UF + 0.008f, 19.98f), null, null, carpet, null, null, null);
            Dado(s, true, 10f, 1f, PX1, 13f, UF, UF + 1.1f, dado); Dado(s, true, 20f, -1f, PX1, 13f, UF, UF + 1.1f, dado); Dado(s, false, 13f, -1f, 10f, 20f, UF, UF + 1.1f, dado); Dado(s, false, PX1, 1f, 17.6f, 20f, UF, UF + 1.1f, dado, (18.45f, 19.55f));
            // the shift leader's office in the corner, behind glass: x 10.2..13, z 10..13.7, its doorway at the window's end
            Wall(s, false, 10.12f, 10.22f, 10f, 13.7f, UF, CRH, UF + 1.0f, dado, dado, blockSide, blockSide, dadoCap, (10.35f, 12.55f, UF + 1.0f, UF + 2.15f), (12.7f, 13.62f, UF, UF + 2.15f)); Wall(s, true, 13.7f, 13.8f, 10.12f, 13f, UF, CRH, UF + 1.0f, dado, dado, blockSide, blockSide, dadoCap, (10.4f, 12.8f, UF + 1.0f, UF + 2.15f));
            foreach (var z in new[] { 11.08f, 11.8f }) s.Box(V(10.13f, UF + 1.0f, z), V(10.21f, UF + 2.15f, z + 0.03f), dadoCap); foreach (var x in new[] { 11.2f, 12.0f }) s.Box(V(x, UF + 1.0f, 13.71f), V(x + 0.03f, UF + 2.15f, 13.79f), dadoCap);
            K.Put("Control room walls", s, V(9.5f, UF + 1.2f, 14.5f), r, MapKit.Col.Mesh, 1.2f);
            var og = new MB(K); og.Quad(glass, V(10.17f, UF + 1.0f, 10.35f), V(10.17f, UF + 2.15f, 10.35f), V(10.17f, UF + 2.15f, 12.55f), V(10.17f, UF + 1.0f, 12.55f), V2(0, 0), V2(0, 1), V2(2, 1), V2(2, 0)); og.Quad(glass, V(10.4f, UF + 1.0f, 13.75f), V(10.4f, UF + 2.15f, 13.75f), V(12.8f, UF + 2.15f, 13.75f), V(12.8f, UF + 1.0f, 13.75f), V2(0, 0), V2(0, 1), V2(2, 1), V2(2, 0));
            K.Put("Office glazing", og, V(11f, UF + 1.6f, 12.5f), r, MapKit.Col.None, 1f, shadows: false, baked: false); Blocker("Office blocker 0", V(10.14f, UF + 1.0f, 10.35f), V(10.20f, UF + 2.15f, 12.55f), r); Blocker("Office blocker 1", V(10.4f, UF + 1.0f, 13.72f), V(12.8f, UF + 2.15f, 13.78f), r);
            var mb = new MB(K);
            // the console along the window: a desk, a sloping panel of buttons facing the operator (east), its screens
            mb.Box(V(PX1 + 0.05f, UF, 11.1f), V(PX1 + 0.8f, UF + 0.72f, 17.4f), panelGrey); mb.Box(V(PX1 + 0.02f, UF + 0.72f, 11.05f), V(PX1 + 0.85f, UF + 0.76f, 17.45f), deskTop); for (int i = 0; i < 6; i++) { float z = 11.15f + i * 1.045f; mb.Box(V(PX1 + 0.80f, UF + 0.08f, z), V(PX1 + 0.812f, UF + 0.68f, z + 0.99f), cabinet); mb.Box(V(PX1 + 0.812f, UF + 0.55f, z + 0.44f), V(PX1 + 0.822f, UF + 0.57f, z + 0.56f), black); }
            BoxQ(mb, V(PX1 + 0.25f, UF + 0.86f, 14.25f), V(0.35f, 0.2f, 6.2f), Quaternion.Euler(0, 0, -30f), panelGrey);
            var leds = new[] { ledGreen, ledRed, ledGreen, ledGreen, ledRed, ledGreen }; var pq = Quaternion.Euler(0, 0, -30f);
            Vector3 OnPanel(float t, float h, float z) => V(PX1 + 0.3f + 0.866f * t + 0.5f * h, UF + 0.9466f - 0.5f * t + 0.866f * h, z);
            for (int i = 0; i < 36; i++)
            {
                float z = 11.4f + i * 0.165f; if (i % 9 == 8) { BoxQ(mb, OnPanel(-0.02f, 0.004f, z), V(0.20f, 0.012f, 0.13f), pq, black); BoxQ(mb, OnPanel(-0.02f, 0.012f, z), V(0.16f, 0.004f, 0.10f), pq, white); continue; }
                BoxQ(mb, OnPanel(-0.1f, 0.006f, z), V(0.020f, 0.012f, 0.020f), pq, leds[(i * 5 + i / 7) % leds.Length]); BoxQ(mb, OnPanel(-0.01f, 0.01f, z), V(0.045f, 0.02f, 0.045f), pq, i % 7 == 2 ? redPaint : i % 5 == 1 ? greenPaint : black); if (i % 2 == 0) BoxQ(mb, OnPanel(0.09f, 0.02f, z), V(0.012f, 0.04f, 0.012f), pq, brushed); else BoxQ(mb, OnPanel(0.09f, 0.004f, z), V(0.05f, 0.006f, 0.09f), pq, white);
            }
            foreach (var (z, scr) in new[] { (12.3f, screen1), (13.05f, camA), (15.45f, screen2), (16.2f, screen1) }) { mb.Box(V(PX1 + 0.5f, UF + 0.83f, z - 0.31f), V(PX1 + 0.56f, UF + 1.25f, z + 0.31f), black); PanelN(mb, scr, V(PX1 + 0.565f, UF + 1.04f, z), Vector3.right, 0.56f, 0.36f); mb.Box(V(PX1 + 0.48f, UF + 0.76f, z - 0.08f), V(PX1 + 0.58f, UF + 0.83f, z + 0.08f), black); }
            mb.Cyl(white, V(PX1 + 0.7f, UF + 0.76f, 16.9f), 0.04f, 0.1f, 12, false); mb.Box(V(PX1 + 0.62f, UF + 0.76f, 13.6f), V(PX1 + 0.82f, UF + 0.775f, 13.95f), paper); { int o = mb.V.Count; mb.Box(V(-0.04f, 0, -0.11f), V(0.04f, 0.05f, 0.11f), redPaint); mb.Box(V(-0.03f, 0.05f, -0.12f), V(0.03f, 0.08f, 0.12f), redPaint); SetAt(mb, o, V(PX1 + 0.68f, UF + 0.76f, 14.85f), 12f); }
            Swivel(mb, V(7.55f, UF, 13.3f), -100f, seatRed); Swivel(mb, V(7.7f, UF, 15.7f), -60f, seatRed);
            // the wall of lamps on the south wall: the works drawn in lines, a lamp for every machine, dials over it
            mb.Box(V(6.35f, UF + 0.45f, 10.0f), V(9.95f, UF + 2.45f, 10.12f), panelGrey); mb.Box(V(6.42f, UF + 0.95f, 10.12f), V(9.88f, UF + 2.38f, 10.128f), mimic);
            void Line(float ax, float ay, float bx, float by, Material c) => mb.Box(V(Mathf.Min(ax, bx) - 0.008f, UF + Mathf.Min(ay, by) - 0.008f, 10.128f), V(Mathf.Max(ax, bx) + 0.008f, UF + Mathf.Max(ay, by) + 0.008f, 10.134f), c);
            Line(6.6f, 2.15f, 9.7f, 2.15f, pipeY); Line(6.6f, 1.25f, 9.7f, 1.25f, white); foreach (var (x, c) in new[] { (6.9f, redPaint), (7.5f, white), (8.1f, white), (8.7f, machineBlue), (9.3f, white) }) { Line(x, 2.15f, x, 1.85f, pipeY); mb.Box(V(x - 0.17f, UF + 1.55f, 10.128f), V(x + 0.17f, UF + 1.85f, 10.140f), c); mb.Box(V(x - 0.15f, UF + 1.57f, 10.140f), V(x + 0.15f, UF + 1.83f, 10.142f), mimic); Line(x, 1.55f, x, 1.25f, white); mb.Box(V(x - 0.10f, UF + 1.67f, 10.142f), V(x - 0.05f, UF + 1.72f, 10.152f), leds[(int)(x * 10) % 6]); mb.Box(V(x + 0.05f, UF + 1.67f, 10.142f), V(x + 0.10f, UF + 1.72f, 10.152f), rr.NextDouble() < 0.4 ? ledRed : ledGreen); } Line(7.5f, 1.05f, 8.7f, 1.05f, greenPaint); Line(7.5f, 1.05f, 7.5f, 1.25f, greenPaint); Line(8.7f, 1.05f, 8.7f, 1.25f, greenPaint);
            for (int i = 0; i < 22; i++) { float x = 6.5f + i * 0.155f; mb.Box(V(x, UF + 0.72f, 10.12f), V(x + 0.05f, UF + 0.77f, 10.14f), i % 6 == 4 ? redPaint : black); mb.Box(V(x + 0.012f, UF + 0.82f, 10.12f), V(x + 0.038f, UF + 0.846f, 10.132f), leds[(i * 7) % 6]); }
            // relays in racks along the east wall, a bank of cameras' screens on the north one over a desk
            for (int i = 0; i < 5; i++)
            {
                float z = 14.1f + i * 0.66f; mb.Box(V(12.36f, UF, z), V(12.98f, UF + 2.1f, z + 0.64f), black); mb.Box(V(12.35f, UF + 0.05f, z + 0.03f), V(12.36f, UF + 2.05f, z + 0.61f), panelGrey);
                for (int k = 0; k < 9; k++) { float y = UF + 0.18f + k * 0.205f; if ((k + i) % 4 == 3) { mb.Box(V(12.345f, y, z + 0.07f), V(12.35f, y + 0.17f, z + 0.57f), black); continue; } mb.Box(V(12.335f, y, z + 0.07f), V(12.35f, y + 0.17f, z + 0.57f), k % 2 == 0 ? cabinet : steelDark); for (int j = 0; j < 7; j++) if (rr.NextDouble() < 0.7) mb.Box(V(12.33f, y + 0.12f, z + 0.12f + j * 0.06f), V(12.335f, y + 0.135f, z + 0.135f + j * 0.06f), rr.NextDouble() < 0.2 ? ledRed : ledGreen); }
            }
            mb.Box(V(8.0f, UF + 0.72f, 19.3f), V(11.6f, UF + 0.76f, 19.98f), deskTop); foreach (var x in new[] { 8.05f, 9.8f, 11.5f }) mb.Box(V(x, UF, 19.35f), V(x + 0.05f, UF + 0.72f, 19.95f), steelDark); mb.Box(V(8.0f, UF + 1.15f, 19.86f), V(11.2f, UF + 2.35f, 19.98f), panelGrey);
            for (int y = 0; y < 2; y++) for (int i = 0; i < 4; i++) { var c = V(8.42f + i * 0.79f, UF + 1.46f + y * 0.58f, 19.84f); Monitor(mb, c, 180f, 0.70f, 0.48f, (i + y * 3) % 5 == 4 ? lensDead : i % 3 == 0 ? camA : i % 3 == 1 ? camC : camB); if ((i + y * 3) % 5 != 4) { mb.Box(c + V(-0.35f, -0.24f, -0.004f), c + V(0.35f, -0.02f + 0.05f * i, -0.002f), camB); mb.Box(c + V(-0.12f + 0.1f * y, -0.18f, -0.006f), c + V(0.02f + 0.1f * y, 0.12f, -0.004f), black); } }
            mb.Box(V(9.0f, UF + 0.76f, 19.45f), V(9.45f, UF + 0.785f, 19.62f), black); mb.Box(V(9.6f, UF + 0.76f, 19.42f), V(9.67f, UF + 0.79f, 19.54f), black); for (int i = 0; i < 4; i++) { int o = mb.V.Count; mb.Box(V(-0.105f, 0, -0.148f), V(0.105f, 0.0015f, 0.148f), i == 1 ? paperY : paper); SetAt(mb, o, V(10.6f + Q(-0.25f, 0.4f), UF + 0.761f + i * 0.0016f, 19.6f + Q(-0.1f, 0.1f)), Q(-40, 40)); } Swivel(mb, V(9.3f, UF, 18.75f), 10f, clothB);
            // the office: a desk, its lamp, files, a coat on a hook, the board
            mb.Box(V(11.35f, UF + 0.72f, 10.75f), V(12.05f, UF + 0.76f, 12.35f), wood); mb.Box(V(11.4f, UF, 10.8f), V(12.0f, UF + 0.72f, 11.2f), wood); mb.Box(V(11.4f, UF, 12.25f), V(12.0f, UF + 0.72f, 12.3f), wood); Swivel(mb, V(12.5f, UF, 11.6f), -90f, black);
            mb.Box(V(11.55f, UF + 0.76f, 10.85f), V(11.95f, UF + 0.83f, 11.12f), paper); mb.Cyl(machineGreen, V(11.55f, UF + 0.76f, 12.1f), 0.04f, 0.1f, 12, false); { int o = mb.V.Count; mb.Box(V(-0.15f, 0, -0.11f), V(0.15f, 0.003f, 0.11f), paper); SetAt(mb, o, V(11.75f, UF + 0.76f, 11.6f), 80f); }
            foreach (var x in new[] { 10.4f, 10.9f }) { mb.Box(V(x, UF, 10.02f), V(x + 0.47f, UF + 1.3f, 10.6f), cabinet); for (int k = 0; k < 4; k++) { mb.Box(V(x + 0.02f, UF + 0.04f + k * 0.315f, 10.6f), V(x + 0.45f, UF + 0.33f + k * 0.315f, 10.612f), cabinet); mb.Box(V(x + 0.16f, UF + 0.22f + k * 0.315f, 10.612f), V(x + 0.31f, UF + 0.24f + k * 0.315f, 10.63f), brushed); } } Carton(mb, V(10.66f, UF + 1.3f, 10.3f), 0.34f, 0.26f, 0.3f, 12f); Hat(mb, V(11.15f, UF + 1.3f, 10.32f), 60f);
            Board(mb, V(12.995f, UF + 1.6f, 11.7f), -90f, 1.4f, 0.85f, 10); PanelN(mb, lockout, V(12.3f, UF + 1.6f, 10.012f), Vector3.forward, 0.42f, 0.56f);
            Clock(mb, V(12.3f, UF + 2.35f, 19.996f), Vector3.back, 0.16f, black, white);
            K.Put("Control desks", mb, V(9.5f, UF + 1f, 15f), r, MapKit.Col.Mesh, 1.2f);
            K.Model("korean_fire_extinguisher_01", V(6.35f, UF, 17.9f), 0, 0.55f, r, MapKit.Col.Box); K.Model("metal_trash_can", V(7.75f, UF, 19.65f), 0, 0.5f, r, MapKit.Col.Box, keep: "metal_trash_can_rust");
            // its light: a dead tube in the ceiling, a lamp on the console, one on the office's desk
            var lm = new MB(K);
            lm.Box(V(8.4f, CRH - 0.08f, 15.4f), V(9.7f, CRH, 15.65f), housing); lm.Box(V(8.45f, CRH - 0.1f, 15.45f), V(9.65f, CRH - 0.08f, 15.6f), tubeDead);
            void DeskLamp(Vector3 at, float yaw) { int o = lm.V.Count; lm.Cyl(steelDark, V(0, 0, 0), 0.08f, 0.02f, 14, true); lm.Tube(steelDark, new[] { V(0, 0.02f, 0), V(0.0f, 0.39f, 0.05f), V(0.15f, 0.54f, 0.1f) }, 0.01f, 5); Lathe(lm, steelDark, V(0.18f, 0.36f, 0.1f), new[] { (0.1f, 0f), (0.05f, 0.14f), (0.03f, 0.18f) }, 14, true, white); SetAt(lm, o, at, yaw); }
            DeskLamp(V(PX1 + 0.6f, UF + 0.76f, 14.3f), 0f); DeskLamp(V(11.5f, UF + 0.76f, 11.3f), 0f);
            K.Put("Control lights", lm, V(9f, UF + 1.5f, 14.4f), r, MapKit.Col.None, 0.3f, shadows: false);
            var bulb = new MB(K); bulb.Cyl(warm, V(PX1 + 0.78f, UF + 1.13f, 14.4f), 0.03f, 0.05f, 8, true, true); bulb.Cyl(warm, V(11.68f, UF + 1.13f, 11.4f), 0.03f, 0.05f, 8, true, true);
            K.Put("Desk lamp bulb", bulb, V(PX1 + 0.78f, UF + 1.15f, 14.4f), r, MapKit.Col.None, 0.3f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the side bay's lamps (called by Lights)
        static void RoomLights(Transform l)
        {
            void Baked(string n, Vector3 p, Color c, float k, float r, float a = 150f) => K.Lamp(n, LightType.Spot, p, Quaternion.LookRotation(Vector3.down, Vector3.forward), c, k, r, a, true, realtime: false, parent: l, bounce: 1.2f);
            void Glow(string n, Vector3 p, Color c, float k, float r) => K.Lamp(n, LightType.Point, p, Quaternion.identity, c, k, r, 60f, true, realtime: false, parent: l);
            var warmT = new Color(1f, 0.74f, 0.44f);
            // the shop: one tube still on over the lathe, the bench's lamp, a dead tube by the shutter
            Fitting(l, V(11.2f, SB - 0.75f, 5.2f), SB, true, 0, 0.55f, 7f, false); Fitting(l, V(8f, SB - 0.75f, 2.2f), SB, true, 2, 0.55f, 7f, false); Fitting(l, V(11.2f, SB - 0.75f, 8.9f), SB, true, 2, 0.55f, 7f, false);
            Baked("Bench lamp", V(15.30f, 1.42f, 3.52f), warmT, 1.5f, 3.2f, 120f); Baked("Crib lamp", V(14.2f, 3.2f, 9.0f), warmT, 1.1f, 5f);
            // the break room's failing tube and the machines' glow; the changing room's dim one, the showers dark
            Fitting(l, V(8.3f, LC - 0.10f, 12.1f), LC, true, 1, 0.5f, 6f, false); Fitting(l, V(8.6f, LC - 0.10f, 17.2f), LC, true, 2, 0.5f, 6f, false);
            Glow("Vending glow 1", V(6.7f, 1.2f, 18.7f), new Color(1f, 0.30f, 0.22f), 0.9f, 3.6f); Glow("Vending glow 2", V(7.7f, 1.2f, 18.7f), new Color(0.32f, 0.55f, 1f), 0.9f, 3.6f);
            Fitting(l, V(13.3f, LC - 0.10f, 13.6f), LC, false, 0, 0.32f, 5.5f, false); Baked("Mirror lamp", V(11.25f, 2.3f, 18.6f), Fluor, 0.9f, 3.5f, 140f);
            // the electrical room: a caged bulb in the long aisle, a red one over the fence
            var cb = new MB(K); var c0 = V(13.25f, SB - 0.45f, 24.6f);
            cb.Tube(black, new[] { V(c0.x, SB, c0.z), c0 }, 0.008f, 4); for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f; cb.Tube(black, new[] { c0, c0 + V(Mathf.Cos(a) * 0.08f, -0.11f, Mathf.Sin(a) * 0.08f), c0 + V(Mathf.Cos(a) * 0.07f, -0.25f, Mathf.Sin(a) * 0.07f) }, 0.004f, 3); } cb.Cyl(steelDark, V(7.9f, 2.55f, HZ1 - 0.12f), 0.05f, 0.05f, 12, true);
            K.Put("Bulb cage", cb, c0, l, MapKit.Col.None, 0.3f, shadows: false);
            var bu = new MB(K); bu.Cyl(warm, c0 - V(0, 0.17f, 0), 0.04f, 0.12f, 10, true, true); bu.Cyl(beacon, V(7.9f, 2.60f, HZ1 - 0.12f), 0.045f, 0.09f, 12, true, true);
            K.Put("Bulb", bu, c0, l, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            Pixel(K.Lamp("Electrical bulb", LightType.Point, c0 - V(0, 0.25f, 0), Quaternion.identity, new Color(1f, 0.70f, 0.38f), 1.0f, 7f, 60f, false, parent: l, bounce: 1.2f));
            Glow("Fence beacon", V(7.9f, 2.6f, 29.4f), new Color(1f, 0.13f, 0.08f), 1.5f, 5f); Glow("Aisle bulb", V(9.4f, 3.0f, 24.5f), new Color(1f, 0.70f, 0.38f), 0.9f, 5.5f);
            // the control room: the console's lamp (live, with shadows), the screens', the office's
            Pixel(K.Lamp("Desk lamp", LightType.Point, V(PX1 + 0.78f, UF + 1.05f, 14.4f), Quaternion.identity, new Color(1f, 0.76f, 0.48f), 1.6f, 7f, 60f, true, parent: l, bounce: 1.4f));
            Glow("Screens glow", V(PX1 + 0.9f, UF + 1.1f, 13.2f), new Color(0.4f, 0.9f, 0.6f), 0.9f, 4.5f); Glow("Cameras glow", V(9.6f, UF + 1.7f, 19.2f), new Color(0.55f, 0.85f, 0.70f), 1.0f, 4.5f); Glow("Office lamp", V(11.68f, UF + 1.05f, 11.4f), warmT, 1.3f, 4f); Glow("Relays glow", V(12.0f, UF + 1.3f, 15.7f), new Color(0.35f, 1f, 0.45f), 0.35f, 2.6f);
        }
    }
}