using System.Collections.Generic;
using UnityEngine;

namespace SanguineMaps
{
    // (176, owner: "adding a back room to the gas station") Behind the store, z 23.5..29.5: a stock room with the way out at the back, the manager's nook,
    // the restroom, and the walk-in cooler behind the drinks.
    public static partial class GasStation
    {
        const float BZ = 29.5f, BRH = 3.5f, BH = 3.0f, BFL = 0.15f;      // its back outside, its walls' and its ceiling's height
        const float WX = -1.66f;                                        // the cooler's wall
        static Material backPaint, backLow, backFloor, coolPanel, steelDoor, porcelain, mirror;
        static Material[] cards;
        static System.Random brng;
        static float BR(float a, float b) => a + (b - a) * (float)brng.NextDouble();

        static void BackMaterials()
        {
            brng = new System.Random(929);
            backPaint = K.Surface("Plaster004", 2.0f, new Color(0.62f, 0.62f, 0.56f), key: "backpaint");
            backLow = K.Plain("backlow", new Color(0.20f, 0.27f, 0.27f), 0.35f);
            backFloor = K.Surface("Concrete034", 2.4f, new Color(0.50f, 0.49f, 0.47f), 0.35f, 0.9f, key: "backfloor");
            coolPanel = K.Plain("coolpanel", new Color(0.66f, 0.70f, 0.72f), 0.55f, 0.15f);
            steelDoor = K.Plain("steeldoor", new Color(0.32f, 0.34f, 0.36f), 0.4f, 0.3f);
            porcelain = K.Plain("porcelain", new Color(0.78f, 0.78f, 0.75f), 0.8f);
            mirror = K.Plain("mirror", new Color(0.82f, 0.85f, 0.86f), 0.93f, 0.95f);
            cards = new[] { K.Plain("card1", new Color(0.44f, 0.31f, 0.19f), 0.12f), K.Plain("card2", new Color(0.52f, 0.39f, 0.25f), 0.12f), K.Plain("card3", new Color(0.36f, 0.25f, 0.15f), 0.12f), K.Plain("card4", new Color(0.60f, 0.58f, 0.53f), 0.2f) };
        }

        static void SetIn(MB m, int from, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = from; i < m.V.Count; i++) { m.V[i] = q * m.V[i] + at; m.N[i] = q * m.N[i]; }
        }

        // a cardboard box standing at `at`, turned a little, its tape and sometimes a print on it
        static void Carton(MB m, Vector3 at, float w, float h, float d, float yaw)
        {
            int o = m.V.Count; var c = cards[brng.Next(cards.Length)];
            m.Box(V(-w / 2, 0, -d / 2), V(w / 2, h, d / 2), c);
            m.Box(V(-w / 2 - 0.001f, h * 0.72f, -0.025f), V(w / 2 + 0.001f, h + 0.001f, 0.025f), cards[1]);
            if (brng.NextDouble() < 0.4) m.Box(V(-w * 0.25f, h * 0.3f, -d / 2 - 0.0015f), V(w * 0.25f, h * 0.62f, -d / 2), brng.NextDouble() < 0.5 ? red : backLow);
            SetIn(m, o, at, yaw);
        }

        // steel shelves from x0 to x1 (against +z: goods towards -z), four boards
        static void Rack(MB m, MB goods, float x0, float x1, float z0, float z1, float top, int boards)
        {
            foreach (var x in new[] { x0, x1 - 0.035f }) foreach (var z in new[] { z0, z1 - 0.035f }) m.Box(V(x, BFL, z), V(x + 0.035f, BFL + top, z + 0.035f), galv);
            for (int b = 0; b < boards; b++)
            {
                float y = BFL + 0.12f + b * (top - 0.16f) / (boards - 1);
                m.Box(V(x0, y, z0), V(x1, y + 0.03f, z1), galv);
                if (b == boards - 1 && brng.NextDouble() < 0.4) continue;
                float room = (top - 0.16f) / (boards - 1) - 0.05f;
                for (float x = x0 + 0.05f; x < x1 - 0.2f;)
                {
                    float w = BR(0.22f, 0.44f), h = Mathf.Min(room, BR(0.16f, 0.42f)), d = Mathf.Min(z1 - z0 - 0.05f, BR(0.28f, 0.42f));
                    if (x + w > x1 - 0.04f) break;
                    if (brng.NextDouble() < 0.85) Carton(goods, V(x + w / 2, y + 0.03f, (z0 + z1) / 2 + BR(-0.04f, 0.04f)), w, h, d, BR(-7f, 7f));
                    x += w + BR(0.02f, 0.12f);
                }
            }
        }

        static void TubeLamp(MB m, Vector3 c, bool alongX, float len)
        {
            var a = alongX ? V(len / 2, 0, 0.09f) : V(0.09f, 0, len / 2);
            m.Box(c - a + V(0, 0, 0), c + a + V(0, 0.07f, 0), white);
            var e = alongX ? V(len / 2 - 0.05f, 0, 0.05f) : V(0.05f, 0, len / 2 - 0.05f);
            m.Quad(troffer, c + V(-e.x, -0.002f, -e.z), c + V(e.x, -0.002f, -e.z), c + V(e.x, -0.002f, e.z), c + V(-e.x, -0.002f, e.z), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
        }

        static void BackRooms(Transform store)
        {
            var b = new GameObject("Back rooms").transform; b.SetParent(store, false);
            const float fl = BFL, x0 = -SX + 0.25f, x1 = SX - 0.25f, z0 = SZ1, z1 = BZ - 0.25f;
            // ---- the shell
            var f = new MB(K);
            f.Box(V(-SX, 0, SZ1), V(SX, fl, BZ), sidewalk, sidewalk, backFloor, null, sidewalk, null);
            K.Put("Back floor", f, V(0, 0, 26.5f), b, MapKit.Col.Mesh, 2f, shadows: false);
            var w = new MB(K);
            Factory.Wall(w, true, BZ - 0.25f, BZ, -SX, SX, fl, BRH, 1.2f, backLow, brick, backPaint, brick, brick);
            Factory.Wall(w, false, -SX, x0, SZ1, BZ - 0.25f, fl, BRH, 1.2f, brick, backLow, brick, backPaint, brick);
            Factory.Wall(w, false, x1, SX, SZ1, BZ - 0.25f, fl, BRH, 1.2f, backLow, brick, backPaint, brick, brick);
            w.Box(V(-SX - 0.04f, BRH, SZ1), V(SX + 0.04f, BRH + 0.06f, BZ + 0.04f), bronze, bronze, roof, bronze, bronze, null);
            K.Put("Back walls", w, V(0, 1.8f, 26.5f), b, MapKit.Col.Mesh, 1.6f);
            var c = new MB(K);
            c.Box(V(x0, BH, z0), V(x1, BH + 0.05f, z1), null, null, null, backPaint, null, null);
            K.Put("Back ceiling", c, V(0, BH, 26.4f), b, MapKit.Col.Mesh, 1.4f);
            var p = new MB(K);
            // the walk-in's insulated wall with its doorway; the restroom's three walls; the nook's half wall
            Factory.Wall(p, false, WX - 0.06f, WX + 0.06f, z0, z1, fl, BH, 1.2f, coolPanel, backLow, coolPanel, backPaint, galv, (26.1f, 27.2f, fl, 2.2f));
            Factory.Wall(p, false, 1.43f, 1.55f, z0, 25.62f, fl, BH, 1.7f, backPaint, tiles, backPaint, backPaint, backPaint);
            Factory.Wall(p, false, 3.25f, 3.37f, z0, 25.62f, fl, BH, 1.7f, tiles, backPaint, backPaint, backPaint, backPaint);
            Factory.Wall(p, true, 25.5f, 25.62f, 1.55f, 3.25f, fl, BH, 1.7f, tiles, backPaint, backPaint, backPaint, backPaint);
            Factory.Wall(p, true, 25.5f, 25.62f, WX + 0.06f, -0.35f, fl, BH, 1.2f, backLow, backLow, backPaint, backPaint, backPaint);
            K.Put("Partitions", p, V(0.8f, 1.5f, 25.5f), b, MapKit.Col.Mesh, 1.8f);

            // ---- its doors: the restroom's, the stock room's (open flat on the wall), the steel one at the back (shut)
            var d = new MB(K);
            var doorPaint = K.Plain("door", new Color(0.55f, 0.5f, 0.42f), 0.35f);
            void Frame(float a, float e) { foreach (var x in new[] { a - 0.05f, e }) d.Box(V(x, fl, SZ1 - 0.27f), V(x + 0.05f, 2.30f, SZ1 + 0.02f), bronze); d.Box(V(a - 0.05f, 2.25f, SZ1 - 0.27f), V(e + 0.05f, 2.30f, SZ1 + 0.02f), bronze); }
            Frame(2.05f, 2.95f); Frame(4.3f, 5.3f);
            { int o = d.V.Count; d.Box(V(-0.02f, fl + 0.01f, 0), V(0.02f, 2.22f, 0.88f), doorPaint); d.Box(V(0.02f, 1.0f, 0.76f), V(0.07f, 1.03f, 0.84f), galv); SetIn(d, o, V(2.92f, 0, SZ1 + 0.03f), 4f); }
            { int o = d.V.Count; d.Box(V(-0.02f, fl + 0.01f, 0), V(0.02f, 2.22f, 0.9f), doorPaint); d.Box(V(-0.075f, 1.0f, 0.76f), V(-0.02f, 1.03f, 0.84f), galv); SetIn(d, o, V(5.33f, 0, SZ1 + 0.06f), 86f); }
            foreach (var (za, zb) in new[] { (z1 - 0.05f, z1), (BZ, BZ + 0.05f) }) d.Box(V(4.3f, fl, za), V(5.35f, 2.25f, zb), steelDoor);
            foreach (var x in new[] { 4.24f, 5.35f }) d.Box(V(x, fl, z1 - 0.03f), V(x + 0.06f, 2.31f, z1), bronze); d.Box(V(4.24f, 2.25f, z1 - 0.03f), V(5.41f, 2.31f, z1), bronze);
            d.Box(V(4.42f, 1.03f, z1 - 0.13f), V(5.22f, 1.08f, z1 - 0.09f), red); foreach (var x in new[] { 4.46f, 5.14f }) d.Box(V(x, 1.0f, z1 - 0.1f), V(x + 0.05f, 1.11f, z1 - 0.05f), galv);
            Panel(d, exit, V(4.82f, 2.56f, z1 - 0.012f), Vector3.right, 0.5f, 0.19f);
            d.Box(V(4.0f, 0f, BZ + 0.02f), V(5.7f, fl, BZ + 1.0f), sidewalk);
            K.Put("Back room doors", d, V(3.8f, 1.2f, 26.5f), b, MapKit.Col.Mesh, 2f);

            // ---- the stock room
            var m = new MB(K); var g = new MB(K);
            Rack(m, g, -1.45f, 0.85f, z1 - 0.52f, z1 - 0.02f, 2.15f, 5); Rack(m, g, 0.95f, 3.35f, z1 - 0.52f, z1 - 0.02f, 2.15f, 5);
            // a pallet of drinks in film, boxes stacked beside it
            for (int i = 0; i < 6; i++) m.Box(V(1.62f + i * 0.2f, fl + 0.10f, 25.72f), V(1.76f + i * 0.2f, fl + 0.125f, 26.72f), cards[1]);
            foreach (var x in new[] { 1.62f, 2.15f, 2.66f }) m.Box(V(x, fl, 25.72f), V(x + 0.1f, fl + 0.10f, 26.72f), cards[2]);
            for (int y = 0; y < 4; y++) for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++)
            {
                if (y == 3 && (i + k) % 2 == 0) continue;
                float ax = 1.63f + i * 0.385f, az = 25.75f + k * 0.48f, ay = fl + 0.125f + y * 0.25f; int cell = (y * 5 + i * 2) % 8;
                m.Box(V(ax, ay, az), V(ax + 0.375f, ay + 0.24f, az + 0.465f), cards[(i + y) % 3]);
                float u0 = cell / 8f, pz = k == 1 ? az + 0.467f : az - 0.002f, pa = ax + (k == 1 ? 0.355f : 0.02f), pb = ax + (k == 1 ? 0.02f : 0.355f); m.Picture(products, V(pa, ay + 0.03f, pz), V(pa, ay + 0.21f, pz), V(pb, ay + 0.21f, pz), V(pb, ay + 0.03f, pz), u0, 0.5f, u0 + 0.125f, 0.625f);
            }
            Carton(g, V(3.72f, fl, 26.0f), 0.5f, 0.42f, 0.4f, 8f); Carton(g, V(3.70f, fl + 0.42f, 26.02f), 0.42f, 0.34f, 0.36f, -14f); Carton(g, V(3.75f, fl, 28.8f), 0.46f, 0.36f, 0.5f, 22f);
            // staff lockers, the breakers, the time clock and the cards, a notice
            for (int i = 0; i < 4; i++)
            {
                float a = 24.75f + i * 0.33f; m.Box(V(5.80f, fl, a), V(x1, fl + 1.8f, a + 0.32f), steelDoor);
                for (int k = 0; k < 3; k++) m.Box(V(5.794f, fl + 1.5f + k * 0.05f, a + 0.07f), V(5.80f, fl + 1.52f + k * 0.05f, a + 0.25f), rubber); m.Box(V(5.785f, fl + 0.95f, a + 0.26f), V(5.80f, fl + 1.07f, a + 0.28f), galv);
            }
            m.Box(V(x1 - 0.09f, 1.15f, 26.5f), V(x1, 1.95f, 27.0f), grey); m.Box(V(x1 - 0.10f, 1.2f, 26.54f), V(x1 - 0.09f, 1.9f, 26.96f), steelDoor); m.Tube(galv, new[] { V(x1 - 0.04f, 1.95f, 26.75f), V(x1 - 0.04f, BH, 26.75f) }, 0.018f, 6);
            m.Box(V(3.37f, 1.2f, 24.2f), V(3.50f, 1.5f, 24.42f), white); m.Box(V(3.37f, 1.0f, 24.55f), V(3.41f, 1.7f, 24.95f), steelDoor);
            for (int i = 0; i < 8; i++) m.Box(V(3.41f, 1.06f + (i % 4) * 0.15f, 24.58f + (i / 4) * 0.18f), V(3.418f, 1.18f + (i % 4) * 0.15f, 24.73f + (i / 4) * 0.18f), cards[3]);
            Panel(m, noSmoke, V(x1 - 0.004f, 1.65f, 27.6f), Vector3.back, 0.36f, 0.36f);
            // the mop sink in the corner, its tap and hose; a bucket with a mop in it
            m.Box(V(5.65f, fl, 28.55f), V(x1, fl + 0.32f, 28.61f), porcelain); m.Box(V(5.65f, fl, 28.61f), V(5.71f, fl + 0.32f, z1), porcelain); m.Box(V(5.71f, fl, 28.61f), V(x1, fl + 0.06f, z1), porcelain);
            m.Tube(galv, new[] { V(x1, 1.05f, 28.92f), V(x1 - 0.12f, 1.05f, 28.92f), V(x1 - 0.2f, 0.98f, 28.92f) }, 0.014f, 7); m.Tube(rubber, new[] { V(x1 - 0.2f, 0.98f, 28.92f), V(x1 - 0.2f, 0.6f, 28.95f), V(x1 - 0.3f, 0.3f, 29.02f), V(x1 - 0.42f, 0.24f, 28.95f) }, 0.012f, 6);
            Factory.Lathe(m, yellow, V(5.95f, fl + 0.05f, 28.1f), new[] { (0.13f, 0f), (0.17f, 0.30f), (0.18f, 0.31f), (0.16f, 0.30f), (0.12f, 0.03f), (0f, 0.03f) }, 18, true, rubber);
            m.Tube(cards[1], new[] { V(5.95f, fl + 0.12f, 28.1f), V(6.17f, 1.52f, 27.98f) }, 0.012f, 7);
            // a hand truck on the wall
            { int o = m.V.Count; foreach (var s in new[] { -0.17f, 0.17f }) m.Tube(red, new[] { V(s, 0.12f, 0), V(s, 1.12f, 0), V(s * 0.6f, 1.24f, 0.05f) }, 0.014f, 7); foreach (var y in new[] { 0.35f, 0.65f, 0.95f }) m.Tube(red, new[] { V(-0.17f, y, 0), V(0.17f, y, 0) }, 0.010f, 6); m.Box(V(-0.2f, 0.02f, -0.24f), V(0.2f, 0.03f, 0.02f), galv);
              Factory.Drum(m, rubber, V(-0.24f, 0.11f, 0.05f), V(-0.19f, 0.11f, 0.05f), 0.11f, 16); Factory.Drum(m, rubber, V(0.19f, 0.11f, 0.05f), V(0.24f, 0.11f, 0.05f), 0.11f, 16); SetIn(m, o, V(6.08f, fl, 27.45f), 90f); }

            // ---- the manager's nook: a desk under the cameras' screens, the safe, a board of keys
            m.Box(V(-1.45f, 0.86f, 23.52f), V(0.95f, 0.90f, 24.18f), laminate); foreach (var x in new[] { -1.42f, 0.88f }) m.Box(V(x, fl, 23.54f), V(x + 0.05f, 0.86f, 24.14f), bronze);
            m.Box(V(-0.35f, fl, 23.56f), V(0.08f, 0.84f, 24.12f), steelDoor); for (int i = 0; i < 3; i++) m.Box(V(-0.22f, fl + 0.12f + i * 0.23f, 24.12f), V(-0.06f, fl + 0.14f + i * 0.23f, 24.135f), galv);
            m.Box(V(1.02f, fl, 23.55f), V(1.40f, fl + 0.62f, 24.05f), grey); m.Box(V(1.05f, fl + 0.05f, 24.05f), V(1.37f, fl + 0.57f, 24.07f), steelDoor); Factory.Drum(m, galv, V(1.21f, fl + 0.36f, 24.07f), V(1.21f, fl + 0.36f, 24.11f), 0.045f, 16); m.Box(V(1.28f, fl + 0.2f, 24.07f), V(1.31f, fl + 0.32f, 24.10f), galv);
            var cam = new[] { K.Glow("cam1", new Color(0.2f, 0.24f, 0.22f), new Color(0.20f, 0.27f, 0.23f), bakes: false), K.Glow("cam2", new Color(0.1f, 0.12f, 0.11f), new Color(0.09f, 0.12f, 0.10f), bakes: false), K.Glow("cam3", new Color(0.3f, 0.34f, 0.3f), new Color(0.34f, 0.44f, 0.36f), bakes: false) };
            foreach (var cx in new[] { -0.95f, -0.35f })
            {
                m.Box(V(cx - 0.27f, 1.36f, 23.52f), V(cx + 0.27f, 1.78f, 23.60f), black);
                for (int i = 0; i < 4; i++) { float qx = cx + (i % 2 == 0 ? -0.125f : 0.125f), qy = i < 2 ? 1.67f : 1.475f; m.Quad(cam[(i + (cx < -0.5f ? 0 : 1)) % 3], V(qx + 0.118f, qy - 0.09f, 23.602f), V(qx + 0.118f, qy + 0.09f, 23.602f), V(qx - 0.118f, qy + 0.09f, 23.602f), V(qx - 0.118f, qy - 0.09f, 23.602f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                    m.Box(V(qx - 0.05f, qy - 0.09f, 23.603f), V(qx - 0.01f, qy - 0.01f + 0.02f * i, 23.604f), black); }
            }
            m.Box(V(0.35f, 1.35f, 23.50f), V(1.15f, 1.95f, 23.52f), cards[1]); for (int i = 0; i < 9; i++) { float a = 0.42f + (i % 5) * 0.145f, y = i < 5 ? 1.68f : 1.41f; m.Box(V(a, y, 23.52f), V(a + BR(0.08f, 0.12f), y + BR(0.12f, 0.2f), 23.523f + i * 0.0004f), i % 3 == 0 ? yellow : cards[3]); }
            m.Cyl(porcelain, V(0.42f, 0.90f, 23.9f), 0.04f, 0.09f, 14, false); for (int i = 0; i < 5; i++) { int o = m.V.Count; m.Box(V(-0.1f, 0, -0.14f), V(0.1f, 0.0015f, 0.14f), cards[3]); SetIn(m, o, V(BR(-0.9f, 0.7f), 0.901f + i * 0.0016f, 23.92f), BR(-40f, 40f)); }
            { int o = m.V.Count; m.Cyl(black, V(0, 0, 0), 0.07f, 0.02f, 16, true); m.Tube(black, new[] { V(0, 0.02f, 0), V(0, 0.27f, -0.05f), V(0, 0.37f, 0.09f) }, 0.008f, 6); m.Cyl(red, V(0, 0.32f, 0.12f), 0.06f, 0.07f, 16, true, false); m.Cyl(downlight, V(0, 0.315f, 0.12f), 0.042f, 0.012f, 14, false, true); SetIn(m, o, V(-1.22f, 0.90f, 23.72f), 40f); }
            K.Put("Back room things", m, V(2.2f, 1.0f, 26.8f), b, MapKit.Col.Mesh, 1.8f);
            K.Put("Back room boxes", g, V(1.5f, 1.0f, 28.8f), b, MapKit.Col.Mesh, 1.2f);
            K.Model("plastic_monobloc_chair_01", V(-0.6f, fl, 24.75f), 172f, 0.8f, b, MapKit.Col.Box, 2f);
            K.Model("metal_trash_can", V(1.12f, fl, 24.55f), 0f, 0.55f, b, MapKit.Col.Box, 1.5f, keep: "metal_trash_can_rust");
            K.Model("trashbag", V(5.0f, fl, 26.9f), 40f, 0.42f, b, MapKit.Col.Box, 2f);

            // ---- the restroom
            var r = new MB(K);
            r.Box(V(1.55f, fl, z0), V(3.25f, fl + 0.008f, 25.5f), null, null, tiles, null, null, null);
            { int o = r.V.Count; Factory.Lathe(r, porcelain, V(0, 0, 0.42f), new[] { (0.11f, 0f), (0.10f, 0.14f), (0.17f, 0.33f), (0.20f, 0.40f), (0.205f, 0.42f), (0.15f, 0.42f), (0.12f, 0.30f), (0.03f, 0.22f) }, 22, true, porcelain); r.Box(V(-0.11f, 0f, 0.12f), V(0.11f, 0.36f, 0.42f), porcelain); r.Box(V(-0.22f, 0.36f, 0.01f), V(0.22f, 0.78f, 0.19f), porcelain); r.Box(V(-0.235f, 0.78f, 0f), V(0.235f, 0.81f, 0.20f), porcelain); r.Box(V(-0.17f, 0.66f, 0.19f), V(-0.11f, 0.68f, 0.21f), galv); r.Box(V(-0.19f, 0.43f, 0.20f), V(0.19f, 0.84f, 0.225f), porcelain); SetIn(r, o, V(1.98f, fl, 25.5f), 180f); }
            r.Box(V(1.55f, 0.92f, 24.05f), V(1.98f, 1.0f, 24.6f), porcelain); r.Box(V(1.60f, 1.0f, 24.10f), V(1.93f, 1.003f, 24.55f), grey); r.Tube(galv, new[] { V(1.60f, 1.0f, 24.32f), V(1.60f, 1.15f, 24.32f), V(1.72f, 1.15f, 24.32f), V(1.73f, 1.11f, 24.32f) }, 0.011f, 7); r.Tube(galv, new[] { V(1.72f, 0.92f, 24.32f), V(1.72f, 0.6f, 24.32f), V(1.55f, 0.55f, 24.32f) }, 0.02f, 8);
            r.Box(V(1.55f, 1.32f, 24.07f), V(1.565f, 1.98f, 24.57f), mirror); r.Box(V(1.55f, 1.1f, 23.72f), V(1.66f, 1.38f, 23.95f), white); r.Box(V(3.15f, 1.0f, 25.0f), V(3.25f, 1.12f, 25.14f), galv);
            K.Put("Restroom things", r, V(2.4f, 0.8f, 24.6f), b, MapKit.Col.Mesh, 2.2f);

            // ---- the walk-in cooler: panels, racks, kegs and crates, its fans, strips of plastic in the doorway
            var q = new MB(K); var qg = new MB(K);
            q.Box(V(x0, fl, z0), V(WX - 0.06f, fl + 0.012f, z1), null, null, diamond, null, null, null);
            q.Box(V(x0, fl, z0), V(x0 + 0.03f, BH, z1), coolPanel, null, null, null, null, null); q.Box(V(x0, fl, z1 - 0.03f), V(WX - 0.06f, BH, z1), null, null, null, null, null, coolPanel); q.Box(V(x0, fl, z0), V(WX - 0.06f, BH, z0 + 0.03f), null, null, null, null, coolPanel, null);
            q.Box(V(x0, BH - 0.02f, z0), V(WX - 0.06f, BH - 0.01f, z1), null, null, null, coolPanel, null, null);
            for (float z = z0 + 1.15f; z < z1; z += 1.15f) q.Box(V(x0 + 0.03f, fl, z - 0.006f), V(x0 + 0.034f, BH, z + 0.006f), grey);
            for (float x = x0 + 1.1f; x < WX - 0.2f; x += 1.15f) { q.Box(V(x - 0.006f, fl, z1 - 0.034f), V(x + 0.006f, BH, z1 - 0.03f), grey); q.Box(V(x - 0.006f, fl, z0 + 0.03f), V(x + 0.006f, BH, z0 + 0.034f), grey); }
            Rack(q, qg, x0 + 0.08f, -3.95f, z1 - 0.60f, z1 - 0.06f, 1.95f, 4); Rack(q, qg, -3.85f, -1.9f, z1 - 0.60f, z1 - 0.06f, 1.95f, 4); Rack(q, qg, x0 + 0.10f, -4.1f, z0 + 0.06f, z0 + 0.56f, 1.95f, 4);
            foreach (var (kx, kz, ky) in new[] { (-5.85f, 25.1f, 0f), (-5.86f, 25.58f, 0f), (-5.38f, 25.35f, 0f), (-5.86f, 25.1f, 0.62f), (-5.84f, 26.1f, 0f) })
            { Factory.Lathe(q, galv, V(kx, fl + 0.012f + ky, kz), new[] { (0.18f, 0f), (0.205f, 0.03f), (0.205f, 0.20f), (0.215f, 0.21f), (0.205f, 0.22f), (0.205f, 0.40f), (0.215f, 0.41f), (0.205f, 0.42f), (0.205f, 0.56f), (0.17f, 0.60f), (0.03f, 0.605f), (0f, 0.605f) }, 22); }
            q.Box(V(-5.0f, BH - 0.42f, z0 + 0.05f), V(-2.9f, BH - 0.03f, z0 + 0.50f), coolPanel);
            foreach (var fx in new[] { -4.45f, -3.45f }) { Factory.Drum(q, black, V(fx, BH - 0.225f, z0 + 0.50f), V(fx, BH - 0.225f, z0 + 0.515f), 0.16f, 20); for (int i = 0; i < 4; i++) { float a = i * 1.571f + 0.3f; q.Tube(galv, new[] { V(fx + Mathf.Cos(a) * 0.03f, BH - 0.225f + Mathf.Sin(a) * 0.03f, z0 + 0.52f), V(fx + Mathf.Cos(a) * 0.15f, BH - 0.225f + Mathf.Sin(a) * 0.15f, z0 + 0.52f) }, 0.014f, 5); } }
            foreach (var z in new[] { 26.04f, 27.194f }) q.Box(V(WX - 0.09f, fl, z), V(WX + 0.09f, 2.26f, z + 0.066f), galv); q.Box(V(WX - 0.09f, 2.194f, 26.04f), V(WX + 0.09f, 2.26f, 27.26f), galv);
            { int o = q.V.Count; q.Box(V(-0.045f, fl + 0.02f, 0), V(0.045f, 2.18f, 1.06f), coolPanel); q.Box(V(-0.05f, fl + 0.02f, 0.03f), V(0.05f, 0.5f, 1.03f), diamond); q.Tube(galv, new[] { V(0.05f, 1.0f, 0.95f), V(0.12f, 1.0f, 0.95f), V(0.12f, 1.28f, 0.95f), V(0.05f, 1.28f, 0.95f) }, 0.012f, 6); SetIn(q, o, V(WX + 0.12f, 0, 27.28f), 5f); }
            K.Put("Walk-in things", q, V(-4f, 1.2f, 26.4f), b, MapKit.Col.Mesh, 1.6f);
            K.Put("Walk-in boxes", qg, V(-4f, 1.0f, 27.5f), b, MapKit.Col.Mesh, 1.2f);
            for (int i = 0; i < 3; i++) K.Model("plastic_crate_01", V(-2.35f, fl + 0.012f + i * 0.3f, 24.2f), i * 6f, 0.3f, b, MapKit.Col.Box, 2f);
            for (int i = 0; i < 2; i++) K.Model("plastic_crate_01", V(-2.95f, fl + 0.012f + i * 0.3f, 24.15f), 90f + i * 5f, 0.3f, b, MapKit.Col.Box, 2f);
            var st = new MB(K); var strip = K.GlassMat("coldstrip", new Color(0.62f, 0.72f, 0.72f, 0.20f), 0.5f);
            for (int i = 0; i < 6; i++) { float a = 26.12f + i * 0.18f, x = WX + (i % 2) * 0.012f, y = fl + 0.05f + (i % 3) * 0.02f; st.Quad(strip, V(x, y, a), V(x, 2.19f, a), V(x, 2.19f, a + 0.2f), V(x, y, a + 0.2f), V2(0, 0), V2(0, 1), V2(0.2f, 1), V2(0.2f, 0)); }
            K.Put("Cold strips", st, V(WX, 1.2f, 26.65f), b, MapKit.Col.None, 1f, shadows: false, baked: false);

            // ---- lamps' housings
            var lh = new MB(K);
            TubeLamp(lh, V(2.4f, BH - 0.07f, 27.55f), true, 1.3f); TubeLamp(lh, V(4.9f, BH - 0.07f, 24.7f), false, 1.3f); TubeLamp(lh, V(-4.0f, BH - 0.09f, 26.6f), true, 1.3f); TubeLamp(lh, V(2.4f, BH - 0.07f, 24.5f), true, 0.6f);
            K.Put("Back lamps", lh, V(1f, BH - 0.05f, 26f), b, MapKit.Col.None, 0.5f, shadows: false);
        }

        static void BackLights(Transform l)
        {
            var warmW = new Color(1f, 0.93f, 0.80f); var cold = new Color(0.72f, 0.88f, 1f);
            var s = K.Lamp("Stock room light", LightType.Spot, V(2.4f, BH - 0.12f, 27.55f), Quaternion.LookRotation(Vector3.down, Vector3.forward), warmW, 1.15f, 5.2f, 154f, true, parent: l, bounce: 1.2f);
            Pixel(s);
            void Baked(string n, Vector3 p, Color c, float k, float r, float a = 152f) => K.Lamp(n, LightType.Spot, p, Quaternion.LookRotation(Vector3.down, Vector3.forward), c, k, r, a, true, realtime: false, parent: l, bounce: 1.1f);
            Baked("Passage light", V(4.9f, BH - 0.12f, 24.7f), warmW, 0.85f, 5f);
            Baked("Walk-in light", V(-4.0f, BH - 0.14f, 26.6f), cold, 1.05f, 6f);
            Baked("Restroom light", V(2.4f, BH - 0.12f, 24.5f), new Color(0.86f, 1f, 0.78f), 0.7f, 4f);
            K.Lamp("Nook lamp", LightType.Point, V(-1.12f, 1.20f, 23.88f), Quaternion.identity, new Color(1f, 0.72f, 0.42f), 0.8f, 2.6f, 60f, true, realtime: false, parent: l);
            K.Lamp("Cameras glow", LightType.Point, V(-0.65f, 1.55f, 24.0f), Quaternion.identity, new Color(0.55f, 0.9f, 0.7f), 0.45f, 2.6f, 60f, false, realtime: false, parent: l);
            K.Lamp("Back exit glow", LightType.Point, V(4.82f, 2.45f, 28.9f), Quaternion.identity, new Color(0.25f, 1f, 0.45f), 0.45f, 2.6f, 60f, false, realtime: false, parent: l);
            Probe(l, "Probe stock", V(2.3f, 1.55f, 26.4f), V(7.9f, 2.9f, 5.7f), 128, 2);
            Probe(l, "Probe walk-in", V(-4.0f, 1.55f, 26.4f), V(4.5f, 2.9f, 5.7f), 128, 2);
        }
    }
}