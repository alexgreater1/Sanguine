using System;
using System.Collections.Generic;
using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (177, owner: "you can work on the train station thing") The station's rooms made anew: the ticket hall (oak and brass token booth, a lit header over the turnstiles,
    // opal globes, news stand, telephones, photo booth, shoe shine, departures), and behind the platform a crew room and a signal room where one bare room was.
    public static partial class Subway
    {
        static Material oak, oakDark, brass, enamel, enamelCream, enamelRed, leather, globe, lampWarm, hdTokens, hdTrains, hdNews, hdPhones, hdPhoto, hdSignal, photoStrip, departures, trackBoard, mags, chips, packs,
            curtain, inGreen, inBrass, inCream, inRust, awnR, awnC, lino, wallT, creamWall, paperM, paperY, corkM, hivis, dimGlass, mirror, pilaster, stoneCap, keyM, cushionR, carpetR, screenG, floorDark;
        static System.Random rq;
        static float Q(float a, float b) => a + (b - a) * (float)rq.NextDouble();

        static void RoomMaterials()
        {
            rq = new System.Random(1777);
            oak = K.Surface("Concrete034", 0.7f, new Color(0.50f, 0.29f, 0.14f), 0.12f, 0.45f, key: "sw_oak"); oakDark = K.Surface("Concrete034", 0.7f, new Color(0.27f, 0.14f, 0.07f), 0.12f, 0.45f, key: "sw_oakdark");
            brass = K.Plain("sw_brass", new Color(0.72f, 0.50f, 0.20f), 0.72f, 0.85f); enamel = K.Plain("sw_enamel", new Color(0.05f, 0.20f, 0.16f), 0.62f); enamelCream = K.Plain("sw_enamelcream", new Color(0.84f, 0.78f, 0.64f), 0.55f); enamelRed = K.Plain("sw_enamelred", new Color(0.46f, 0.06f, 0.05f), 0.6f);
            leather = K.Plain("sw_leather", new Color(0.33f, 0.05f, 0.04f), 0.5f); cushionR = K.Plain("sw_cushion", new Color(0.20f, 0.25f, 0.20f), 0.25f); carpetR = K.Plain("sw_mat", new Color(0.035f, 0.04f, 0.038f), 0.12f);
            globe = K.Glow("sw_globe", new Color(1f, 0.95f, 0.85f), new Color(1.75f, 1.45f, 1.0f), bakes: false, smooth: 0.8f); lampWarm = K.Glow("sw_lampwarm", new Color(1f, 0.92f, 0.76f), new Color(1.5f, 1.2f, 0.75f), bakes: false);
            Material Sg(string key, string png, float glow, float smooth = 0.5f, bool bakes = true) => K.Sign("sw_" + key, png + ".png", glow, smooth: smooth, bakes: bakes);
            hdTokens = Sg("hdtokens", "hd_tokens", 0.95f); hdTrains = Sg("hdtrains", "hd_trains", 0.95f); hdNews = Sg("hdnews", "hd_news", 0.95f); hdPhones = Sg("hdphones", "hd_phones", 0.8f); hdPhoto = Sg("hdphoto", "hd_photo", 0.9f); hdSignal = Sg("hdsignal", "hd_signal", 0.12f);
            photoStrip = Sg("photostrip", "photostrip", 0.08f); departures = K.Sign("sw_departures", "departures.png", 0.42f, smooth: 0.6f, size: 2048); trackBoard = K.Sign("sw_trackboard", "trackboard.png", 1.6f, "trackboard_glow.png", smooth: 0.45f, size: 2048);
            mags = Sg("mags", "mags", 0.05f, 0.6f, false); chips = Sg("chips", "chips", 0.05f, 0.7f, false); packs = Sg("packs", "packs", 0.08f, 0.6f, false);
            curtain = K.Plain("sw_curtain", new Color(0.36f, 0.05f, 0.05f), 0.12f); awnR = K.Plain("sw_awnr", new Color(0.55f, 0.06f, 0.05f), 0.15f); awnC = K.Plain("sw_awnc", new Color(0.82f, 0.77f, 0.64f), 0.15f);
            lino = K.Surface("Checker", 0.9f, new Color(0.80f, 0.86f, 0.74f), key: "sw_lino", big: true); wallT = K.Surface("WallTile", 1.2f, new Color(0.52f, 0.70f, 0.60f), key: "sw_dado", big: true); creamWall = K.Surface("PaintedPlaster017", 2.2f, new Color(0.84f, 0.77f, 0.62f), 0.3f, 0.7f, key: "sw_cream");
            paperM = K.Plain("sw_paper", new Color(0.80f, 0.77f, 0.68f), 0.15f); paperY = K.Plain("sw_papery", new Color(0.78f, 0.62f, 0.24f), 0.15f); corkM = K.Plain("sw_cork", new Color(0.44f, 0.29f, 0.16f), 0.1f); hivis = K.Plain("sw_hivis", new Color(0.92f, 0.36f, 0.04f), 0.15f);
            dimGlass = K.Plain("sw_glassdark", new Color(0.03f, 0.04f, 0.045f), 0.9f); mirror = K.Plain("sw_mirror", new Color(0.80f, 0.82f, 0.82f), 0.92f, 0.95f); screenG = K.Glow("sw_screeng", new Color(0.1f, 0.3f, 0.2f), new Color(0.10f, 0.55f, 0.30f), bakes: false);
            inGreen = K.Painted(K.Surface("Terrazzo", 1.2f, new Color(0.13f, 0.30f, 0.24f), key: "sw_inlaygreen", big: true)); inBrass = K.Painted(K.Plain("sw_inlaybrass", new Color(0.62f, 0.44f, 0.18f), 0.6f, 0.6f)); inCream = K.Painted(K.Plain("sw_inlaycream", new Color(0.82f, 0.76f, 0.62f), 0.45f)); inRust = K.Painted(K.Surface("Mosaic", 0.48f, new Color(0.62f, 0.25f, 0.14f), key: "sw_inlayrust"));
            pilaster = K.Plain("sw_pilaster", new Color(0.05f, 0.19f, 0.15f), 0.75f); stoneCap = K.Plain("sw_cap", new Color(0.80f, 0.74f, 0.60f), 0.4f); keyM = brass; floorDark = K.Surface("Terrazzo", 1.2f, new Color(0.10f, 0.22f, 0.18f), key: "sw_terrgreen", big: true);
        }

        // a part of a picture on a face turned to n
        static void Pc(MB m, Material mat, Vector3 c, Vector3 n, float w, float h, float u0 = 0f, float v0 = 0f, float u1 = 1f, float v1 = 1f)
        {
            var up = Mathf.Abs(n.y) > 0.99f ? Vector3.forward : Vector3.up; var r = Vector3.Cross(up, -n).normalized * (w * 0.5f); up = Vector3.Cross(-n, r).normalized * (h * 0.5f);
            m.Picture(mat, c - r - up, c - r + up, c + r + up, c + r - up, u0, v0, u1, v1);
        }
        // a round ring lying on a floor
        static void Ring(MB m, Material mat, Vector3 c, float r, float rIn, int seg = 48) => CapDisc(m, mat, c, Vector3.up, r, seg, rIn);
        // panelled woodwork on a face: raised panels with a bead round them. The face goes from a along `al` (len), h high, out to n
        static void Panels(MB m, Vector3 a, Vector3 al, Vector3 n, float len, float h, int many, Material frame, Material field)
        {
            var q = Quaternion.LookRotation(n, Vector3.up); float w = len / many;
            for (int i = 0; i < many; i++)
            {
                var c = a + al * (w * (i + 0.5f)) + Vector3.up * (h * 0.5f); float pw = w - 0.14f, ph = h - 0.18f;
                BoxQ(m, c + n * 0.008f, V(pw, ph, 0.016f), q, frame); BoxQ(m, c + n * 0.016f, V(pw - 0.06f, ph - 0.06f, 0.016f), q, field);
            }
            BoxQ(m, a + al * (len / 2) + Vector3.up * 0.05f + n * 0.012f, V(len, 0.10f, 0.024f), q, frame); BoxQ(m, a + al * (len / 2) + Vector3.up * (h - 0.025f) + n * 0.014f, V(len, 0.05f, 0.028f), q, frame);
        }
        // a swivel chair, a stool, an armchair's cushions
        static void Swivel(MB m, Vector3 at, float yaw, Material s)
        {
            int o = m.V.Count; m.Cushion(s, V(0, 0.47f, 0.01f), V(0.46f, 0.09f, 0.46f), Quaternion.identity); m.Cushion(s, V(0, 0.86f, -0.24f), V(0.42f, 0.44f, 0.08f), Quaternion.Euler(-8f, 0, 0)); m.Tube(black, new[] { V(0, 0.42f, -0.05f), V(0, 0.45f, -0.28f), V(0, 0.80f, -0.285f) }, 0.016f, 6); m.Cyl(brushed, V(0, 0.09f, 0), 0.024f, 0.34f, 10, false);
            for (int i = 0; i < 5; i++) { float a = i * 1.2566f; var e = V(Mathf.Cos(a) * 0.28f, 0.055f, Mathf.Sin(a) * 0.28f); m.Tube(black, new[] { V(0, 0.10f, 0), e }, 0.016f, 6); m.Cyl(rubber, V(e.x, 0f, e.z), 0.025f, 0.05f, 8, true); }
            m.Turn(o, at, yaw);
        }
        static void Chair(MB m, Vector3 at, float yaw, Material s)
        {
            int o = m.V.Count; m.Cushion(s, V(0, 0.455f, 0), V(0.42f, 0.055f, 0.42f), Quaternion.identity, 0.25f); m.Cushion(s, V(0, 0.76f, -0.215f), V(0.40f, 0.26f, 0.045f), Quaternion.Euler(-7f, 0, 0), 0.25f);
            foreach (var x in new[] { -0.19f, 0.19f }) { m.Tube(brushed, new[] { V(x, 0, 0.20f), V(x, 0.43f, 0.17f) }, 0.011f, 6); m.Tube(brushed, new[] { V(x, 0, -0.23f), V(x, 0.43f, -0.19f), V(x, 0.88f, -0.245f) }, 0.011f, 6); }
            m.Turn(o, at, yaw);
        }
        // a waiting bench with a high panelled back, its sitter looking along +z
        static void Pew(MB m, Vector3 at, float yaw, float w)
        {
            int o = m.V.Count; float h = w / 2;
            m.Box(V(-h, 0.40f, -0.20f), V(h, 0.445f, 0.27f), oak); m.Box(V(-h, 0.36f, 0.24f), V(h, 0.42f, 0.28f), oakDark); BoxQ(m, V(0, 0.77f, -0.235f), V(w, 0.68f, 0.035f), Quaternion.Euler(-7f, 0, 0), oak); BoxQ(m, V(0, 1.12f, -0.28f), V(w + 0.04f, 0.055f, 0.07f), Quaternion.Euler(-7f, 0, 0), oakDark);
            int k = Mathf.Max(2, Mathf.RoundToInt(w / 0.62f)); for (int i = 0; i <= k; i++) { float x = -h + i * w / k; if (i == 0 || i == k) { m.Box(V(x - 0.028f, 0, -0.29f), V(x + 0.028f, 0.68f, 0.27f), oakDark); m.Tube(brass, new[] { V(x, 0.70f, -0.24f), V(x, 0.72f, 0.0f), V(x, 0.70f, 0.24f) }, 0.016f, 8); } else { m.Tube(brass, new[] { V(x, 0.445f, -0.14f), V(x, 0.64f, -0.10f), V(x, 0.66f, 0.08f), V(x, 0.445f, 0.18f) }, 0.012f, 7); m.Box(V(x - 0.02f, 0, -0.18f), V(x + 0.02f, 0.40f, 0.2f), oakDark); } }
            m.Turn(o, at, yaw);
        }
        static void Mug(MB m, Material mat, Vector3 at, float turn = 0f) { m.Cyl(mat, at, 0.038f, 0.09f, 14, false); m.Disc(black, at + V(0, 0.078f, 0), 0.034f, 14, true); var q = Quaternion.Euler(0, turn, 0); m.Tube(mat, new[] { at + q * V(0.036f, 0.075f, 0), at + q * V(0.062f, 0.062f, 0), at + q * V(0.062f, 0.032f, 0), at + q * V(0.036f, 0.018f, 0) }, 0.0055f, 6); }
        static void Phone(MB m, Vector3 at, float yaw, Material mat) { int o = m.V.Count; m.Cushion(mat, V(0, 0.035f, 0), V(0.20f, 0.075f, 0.22f), Quaternion.Euler(-8f, 0, 0), 0.3f); CapDisc(m, white, V(0, 0.078f, 0.03f), V(0, 1f, 0.14f), 0.058f, 18, 0.024f); foreach (var x in new[] { -0.085f, 0.085f }) m.Ball(mat, V(x, 0.098f, -0.06f), 0.03f, 10, 6, 0.7f); m.Tube(mat, new[] { V(-0.09f, 0.108f, -0.06f), V(-0.05f, 0.12f, -0.06f), V(0.05f, 0.12f, -0.06f), V(0.09f, 0.108f, -0.06f) }, 0.016f, 8); m.Turn(o, at, yaw); }
        static void DeskLamp(MB m, MB on, Vector3 at, float yaw, Material shade) { int o = m.V.Count, p = on.V.Count; m.Cyl(brass, V(0, 0, 0), 0.075f, 0.02f, 18, true); m.Tube(brass, new[] { V(0, 0.02f, 0), V(0, 0.32f, -0.02f), V(0, 0.38f, 0.04f) }, 0.009f, 8); int s = m.V.Count; Lathe(m, shade, V(0, 0, 0), new[] { (0.105f, 0f), (0.088f, 0.05f), (0.03f, 0.09f), (0f, 0.095f) }, 18, true, white); m.Turn(s, V(0, 0.335f, 0.10f), Quaternion.Euler(14f, 0, 0)); on.Ball(lampWarm, V(0, 0.35f, 0.10f), 0.034f, 10, 6); m.Turn(o, at, yaw); on.Turn(p, at, yaw); }
        static void Papers(MB m, Vector3 at, int n, float yaw) { for (int i = 0; i < n; i++) m.BoxTurned(at + V(Q(-0.012f, 0.012f), 0.002f + i * 0.0022f, Q(-0.012f, 0.012f)), V(0.21f, 0.002f, 0.29f), yaw + Q(-6f, 6f), i % 5 == 3 ? paperY : paperM); }
        static void Pinned(MB m, Vector3 c, Vector3 n, float w, float h, int sheets)
        {
            var q = Quaternion.LookRotation(n, Vector3.up); BoxQ(m, c + n * 0.010f, V(w, h, 0.02f), q, oakDark); BoxQ(m, c + n * 0.013f, V(w - 0.06f, h - 0.06f, 0.02f), q, corkM);
            for (int i = 0; i < sheets; i++) { var p = c + n * (0.0245f + i * 0.0005f) + q * V(Q(-w / 2 + 0.16f, w / 2 - 0.16f), Q(-h / 2 + 0.18f, h / 2 - 0.18f), 0); BoxQ(m, p, V(Q(0.14f, 0.21f), Q(0.18f, 0.28f), 0.0006f), q * Quaternion.Euler(0, 0, Q(-6f, 6f)), i % 4 == 1 ? paperY : paperM); m.Ball(i % 2 == 0 ? redP : brass, p + n * 0.004f + Vector3.up * 0.08f, 0.007f, 8, 5); }
        }

        // ================================================================== the ticket hall
        static void HallTrim(Transform g)
        {
            var m = new MB(K); const float Y = MF + 0.002f;
            // a green border let into the floor with brass on both sides; the station's M in the middle before the gates
            void Lay(float x0, float x1, float z0, float z1, Material mt, float up) => Top(m, mt, x0, x1, z0, z1, Y + up);
            void Border(float x0, float x1, float z0, float z1) { Lay(x0, x1, z0, z1, inGreen, 0f); bool lx = x1 - x0 > z1 - z0; if (lx) { Lay(x0, x1, z0 - 0.02f, z0, inBrass, 0.0004f); Lay(x0, x1, z1, z1 + 0.02f, inBrass, 0.0004f); } else { Lay(x0 - 0.02f, x0, z0, z1, inBrass, 0.0004f); Lay(x1, x1 + 0.02f, z0, z1, inBrass, 0.0004f); } }
            Border(-WX + 0.9f, -WX + 1.2f, -16.6f, -5.1f); Border(WX - 1.2f, WX - 0.9f, -7.6f, -5.1f); Border(-WX + 1.2f, WX - 1.2f, -5.4f, -5.1f); Border(-4.3f, WX - 1.2f, -25.2f, -24.9f); Border(WX - 1.2f, WX - 0.9f, -25.2f, -18.6f); Border(-4.3f, -4.0f, -24.88f, -17.4f);
            var c = V(1.2f, Y, -21.6f); Ring(m, inGreen, c, 1.45f, 1.22f); Ring(m, inBrass, c + V(0, 0.0004f, 0), 1.22f, 1.19f); Ring(m, inRust, c, 1.19f, 1.02f); Ring(m, inBrass, c + V(0, 0.0004f, 0), 1.02f, 0.99f); Ring(m, inGreen, c, 0.99f, 0.02f);
            for (int i = 0; i < 16; i++) { float a = i * Mathf.PI / 8f, r = i % 2 == 0 ? 0.95f : 0.66f; Vector3 D(float t, float q) => c + V(Mathf.Cos(t) * q, 0.0008f + (i % 2) * -0.0003f, Mathf.Sin(t) * q); var tip = D(a, r); var l = D(a + 0.17f, 0.42f); var rr = D(a - 0.17f, 0.42f); m.Tri(i % 2 == 0 ? inCream : inBrass, D(a, 0.2f), l, tip, V2(0, 0), V2(1, 0), V2(1, 1)); m.Tri(i % 2 == 0 ? inCream : inBrass, D(a, 0.2f), tip, rr, V2(0, 0), V2(1, 1), V2(0, 1)); }
            Ring(m, inBrass, c + V(0, 0.0012f, 0), 0.40f, 0.02f); FloorMark(m, initial, c + V(0, 0.0018f, 0), 0.46f, 0.46f, 180f);
            K.Put("Hall floor inlay", m, V(0, MF, -15f), g, MapKit.Col.None, 1.1f, shadows: false);

            // pilasters under the beams, the beams' ends on brackets, lengthwise beams and a cornice: coffers
            var w = new MB(K);
            for (float z = -23.4f; z < -5f; z += 3.6f) foreach (var s in new[] { -1f, 1f })
            {
                if (s < 0 && z > -20.7f && z < -17f) continue; float x = s * WX, a = Mathf.Min(x, x - s * 0.10f), b = Mathf.Max(x, x - s * 0.10f);
                w.Box(V(a, MF + 0.22f, z - 0.17f), V(b, MC - 0.42f, z + 0.17f), pilaster); w.Box(V(Mathf.Min(x, x - s * 0.13f), MF, z - 0.20f), V(Mathf.Max(x, x - s * 0.13f), MF + 0.22f, z + 0.20f), green); w.Box(V(Mathf.Min(x, x - s * 0.14f), MC - 0.42f, z - 0.21f), V(Mathf.Max(x, x - s * 0.14f), MC - 0.36f, z + 0.21f), brass); w.Box(V(Mathf.Min(x, x - s * 0.20f), MC - 0.36f, z - 0.20f), V(Mathf.Max(x, x - s * 0.20f), MC - 0.28f, z + 0.20f), stoneCap);
            }
            foreach (var x in new[] { -2.75f, 2.75f }) w.Box(V(x - 0.15f, MC - 0.24f, Z0), V(x + 0.15f, MC, MN), plaster, plaster, null, plaster, plaster, plaster);
            foreach (var s in new[] { -1f, 1f }) foreach (var (o, h) in new[] { (0.16f, 0.07f), (0.10f, 0.14f), (0.05f, 0.20f) }) w.Box(V(Mathf.Min(s * WX, s * (WX - o)), MC - h, Z0), V(Mathf.Max(s * WX, s * (WX - o)), MC, MN), stoneCap);
            foreach (var (z, s) in new[] { (Z0, 1f), (MN, -1f) }) foreach (var (o, h) in new[] { (0.16f, 0.07f), (0.10f, 0.14f), (0.05f, 0.20f) }) w.Box(V(-WX, MC - h, Mathf.Min(z, z + s * o)), V(WX, MC, Mathf.Max(z, z + s * o)), stoneCap);
            K.Put("Hall pilasters", w, V(0, 6f, -15f), g, MapKit.Col.Mesh, 0.9f);

            // opal globes on brass stems
            var st = new MB(K); var on = new MB(K); var air = K.Air("globe", new Color(1f, 0.84f, 0.58f) * 0.10f);
            foreach (var x in new[] { -5.3f, 0f, 5.3f }) for (float z = -25.2f + 1.8f * 2f; z < -5f; z += 3.6f)
            {
                if (x < 0 && z > -19.8f && z < -16.2f) continue; if (x == 0f && z > -19f && z < -16.8f) continue;
                var c2 = V(x, MF + 2.14f, z); st.Cyl(brass, V(x, MC - 0.03f, z), 0.08f, 0.03f, 18, false, true); st.Tube(brass, new[] { c2 + V(0, 0.17f, 0), V(x, MC - 0.02f, z) }, 0.011f, 8); Lathe(st, brass, c2 + V(0, 0.105f, 0), new[] { (0.085f, 0f), (0.082f, 0.025f), (0.03f, 0.055f), (0.012f, 0.08f) }, 18);
                on.Ball(globe, c2, 0.15f, 20, 12, 0.92f); on.Halo(air, c2, 0.8f);
            }
            K.Put("Globe stems", st, V(0, 7f, -15f), g, MapKit.Col.None, 0.5f, shadows: false); K.Put("Globes", on, V(0, 7f, -15f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
        }

        static void TicketHall()
        {
            var g = Group("Ticket hall things"); const float TZ = -18f; HallTrim(g);
            // ---- turnstiles: green enamel between rounded steel, a lit header over the row with the station's clock in it
            var ts = new MB(K); var ta = new MB(K);                          // (the arms have no collider: one walks through them)
            for (int i = 0; i < 6; i++)
            {
                float x = -2.35f + i * 0.94f;
                ts.Box(V(x - 0.10f, MF, TZ - 0.50f), V(x + 0.10f, MF + 0.90f, TZ + 0.50f), enamel); foreach (var e in new[] { -1f, 1f }) { ts.Cyl(brushed, V(x, MF, TZ + e * 0.50f), 0.115f, 0.92f, 18, false); ts.Cyl(brass, V(x, MF + 0.86f, TZ + e * 0.50f), 0.119f, 0.02f, 18, true, true); }
                ts.Box(V(x - 0.115f, MF + 0.90f, TZ - 0.50f), V(x + 0.115f, MF + 0.955f, TZ + 0.50f), brushed); foreach (var e in new[] { -1f, 1f }) ts.Cyl(brushed, V(x, MF + 0.90f, TZ + e * 0.50f), 0.115f, 0.055f, 18, true);
                foreach (var e in new[] { -1f, 1f }) { ts.Box(V(x + e * 0.10f - (e < 0 ? 0.006f : 0), MF + 0.14f, TZ - 0.36f), V(x + e * 0.10f + (e > 0 ? 0.006f : 0), MF + 0.62f, TZ + 0.36f), enamelCream); ts.Box(V(x + e * 0.10f - (e < 0 ? 0.009f : 0), MF + 0.36f, TZ - 0.36f), V(x + e * 0.10f + (e > 0 ? 0.009f : 0), MF + 0.40f, TZ + 0.36f), brass); }
                ts.Box(V(x - 0.045f, MF + 0.955f, TZ - 0.46f), V(x + 0.045f, MF + 0.985f, TZ - 0.30f), black); ts.Box(V(x - 0.004f, MF + 0.985f, TZ - 0.42f), V(x + 0.004f, MF + 0.987f, TZ - 0.34f), brass);
                foreach (var e in new[] { -1f, 1f }) { var c = V(x, MF + 0.72f, TZ + e * 0.616f); CapDisc(ts, black, c, V(0, 0, e), 0.045f, 18); CapDisc(ts, (i + (e > 0 ? 1 : 0)) % 3 == 0 ? lensRed : lensGreen, c + V(0, 0, e * 0.002f), V(0, 0, e), 0.034f, 18); }
                if (i == 5) continue;
                Drum(ta, brushed, V(x + 0.10f, MF + 0.8f, TZ), V(x + 0.2f, MF + 0.79f, TZ), 0.055f, 16); foreach (var ang in new[] { 150f, 210f, 268f }) { float r = ang * Mathf.Deg2Rad; ta.Tube(brushed, new[] { V(x + 0.18f, MF + 0.79f, TZ), V(x + 0.24f, MF + 0.79f + Mathf.Sin(r) * 0.36f, TZ + Mathf.Cos(r) * 0.36f) }, 0.016f, 8); }
            }
            K.Put("Turnstiles", ts, V(0, MF + 0.5f, TZ), g, MapKit.Col.Mesh, 1.1f); K.Put("Turnstile arms", ta, V(0, MF + 0.7f, TZ), g, MapKit.Col.None, 1f);
            var hd = new MB(K); const float H0 = MF + 2.08f, H1 = MF + 2.40f;
            hd.Box(V(-2.6f, H0, TZ - 0.10f), V(2.6f, H1, TZ + 0.10f), oakDark); hd.Box(V(-2.66f, H1, TZ - 0.13f), V(2.66f, H1 + 0.05f, TZ + 0.13f), oak); hd.Box(V(-2.66f, H0 - 0.03f, TZ - 0.12f), V(2.66f, H0, TZ + 0.12f), brass);
            foreach (var s in new[] { -1f, 1f }) { PanelN(hd, hdTrains, V(-s * 0f - 1.45f, (H0 + H1) / 2, TZ + s * 0.103f), V(0, 0, s), 2.05f, 0.24f); PanelN(hd, hdTrains, V(1.45f, (H0 + H1) / 2, TZ + s * 0.103f), V(0, 0, s), 2.05f, 0.24f); }
            foreach (var x in new[] { -2.5f, 2.5f }) hd.Box(V(x - 0.06f, MF, TZ - 0.06f), V(x + 0.06f, H0, TZ + 0.06f), oakDark);
            foreach (var x in new[] { -2.5f, 2.5f }) { hd.Box(V(x - 0.08f, MF, TZ - 0.08f), V(x + 0.08f, MF + 0.2f, TZ + 0.08f), brass); }
            hd.Tube(brass, new[] { V(0, H1 + 0.05f, TZ), V(0, MC - 0.02f, TZ) }, 0.02f, 8); Drum(hd, brass, V(0, MF + 2.24f, TZ - 0.12f), V(0, MF + 2.24f, TZ + 0.12f), 0.27f, 32, brass);
            Clock(hd, V(0, MF + 2.24f, TZ + 0.12f), Vector3.forward, 0.235f, black, globe); Clock(hd, V(0, MF + 2.24f, TZ - 0.12f), Vector3.back, 0.235f, black, globe);
            K.Put("Gates header", hd, V(0, MF + 2.2f, TZ), g, MapKit.Col.Mesh, 1f);
            // iron railings with a brass rail on both sides; the service gate stands open
            void Fence(float x0, float x1)
            {
                var f = new MB(K); int n = Mathf.RoundToInt((x1 - x0) / 0.12f);
                for (int i = 0; i <= n; i++) { float x = Mathf.Lerp(x0, x1, i / (float)n); f.Cyl(enamel, V(x, MF + 0.08f, TZ), 0.009f, 1.0f, 8, false); if (i % 2 == 0 && i < n) { f.Tube(enamel, new[] { V(x, MF + 0.86f, TZ), V(x + 0.03f, MF + 0.94f, TZ), V(x + 0.06f, MF + 0.97f, TZ), V(x + 0.09f, MF + 0.94f, TZ), V(x + 0.12f, MF + 0.86f, TZ) }, 0.006f, 6); } }
                foreach (var y in new[] { 0.08f, 0.80f, 1.04f }) f.Box(V(x0, MF + y, TZ - 0.012f), V(x1, MF + y + 0.022f, TZ + 0.012f), enamel);
                f.Tube(brass, new[] { V(x0 - 0.02f, MF + 1.10f, TZ), V(x1 + 0.02f, MF + 1.10f, TZ) }, 0.026f, 12); foreach (var x in new[] { x0, x1 }) { f.Box(V(x - 0.035f, MF, TZ - 0.035f), V(x + 0.035f, MF + 1.12f, TZ + 0.035f), enamel); f.Ball(brass, V(x, MF + 1.17f, TZ), 0.05f, 14, 8); }
                K.Put("Fence", f, V((x0 + x1) / 2, MF + 0.6f, TZ), g, MapKit.Col.Box, 0.6f);
            }
            Fence(-4.86f, -2.62f); Fence(2.62f, 4.2f); Fence(5.5f, WX - 0.04f);
            var gt = new MB(K); for (int i = 0; i < 10; i++) gt.Cyl(enamel, V(5.5f, MF + 0.08f, TZ + 0.10f + i * 0.12f), 0.009f, 1.0f, 8, false); foreach (var y in new[] { 0.08f, 0.80f, 1.04f }) gt.Box(V(5.488f, MF + y, TZ + 0.05f), V(5.512f, MF + y + 0.022f, TZ + 1.22f), enamel); gt.Tube(brass, new[] { V(5.5f, MF + 1.10f, TZ + 0.05f), V(5.5f, MF + 1.10f, TZ + 1.22f) }, 0.022f, 10);
            K.Put("Service gate", gt, V(5.5f, MF + 0.6f, TZ + 0.6f), g, MapKit.Col.Box, 0.5f);

            Booth(g); News(g); Calls(g);

            // ---- machines, maps and posters in lit oak frames, benches, a shoe shine
            var m = new MB(K);
            foreach (var z in new[] { -24.4f, -23.4f, -22.4f })
            {
                m.Box(V(WX - 0.62f, MF, z - 0.42f), V(WX, MF + 1.85f, z + 0.42f), enamel); m.Box(V(WX - 0.64f, MF + 1.85f, z - 0.44f), V(WX, MF + 1.90f, z + 0.44f), brass); PanelN(m, ticket, V(WX - 0.624f, MF + 0.98f, z), Vector3.left, 0.8f, 1.6f); PanelN(m, ticketScreen, V(WX - 0.63f, MF + 1.31f, z + 0.08f), Vector3.left, 0.42f, 0.3f);
            }
            foreach (var (z, v) in new[] { (-24.7f, vendA), (-23.65f, vendB) }) { m.Box(V(-WX, MF + 0.05f, z - 0.47f), V(-WX + 0.8f, MF + 1.9f, z + 0.47f), z < -24f ? redP : steelDark); PanelN(m, v, V(-WX + 0.804f, MF + 0.98f, z), Vector3.right, 0.9f, 1.8f); }
            void Framed(Material pic, Vector3 c, Vector3 n, float w, float h) { var q = Quaternion.LookRotation(n, Vector3.up); BoxQ(m, c + n * 0.02f, V(w + 0.14f, h + 0.14f, 0.04f), q, oakDark); BoxQ(m, c + n * 0.022f, V(w + 0.04f, h + 0.04f, 0.042f), q, brass); PanelN(m, pic, c + n * 0.0445f, n, w, h); BoxQ(m, c + n * 0.10f + Vector3.up * (h / 2 + 0.13f), V(w * 0.55f, 0.035f, 0.05f), q, brass); BoxQ(m, c + n * 0.05f + Vector3.up * (h / 2 + 0.11f), V(0.02f, 0.02f, 0.10f), q, brass); }
            Framed(map, V(3.5f, MF + 1.42f, Z0), Vector3.forward, 1.36f, 1.6f); Framed(ads[1], V(5.35f, MF + 1.38f, Z0), Vector3.forward, 1.05f, 1.5f); Framed(ads[4], V(-3.0f, MF + 1.38f, Z0), Vector3.forward, 1.05f, 1.5f);
            Framed(ads[0], V(WX, MF + 1.38f, -14.4f), Vector3.left, 1.05f, 1.5f); Framed(ads[1], V(-WX, MF + 1.38f, -14.9f), Vector3.right, 1.05f, 1.5f); Framed(ads[3], V(WX, MF + 1.38f, -7.0f), Vector3.left, 1.05f, 1.5f); Framed(map, V(-WX, MF + 1.42f, -6.6f), Vector3.right, 1.2f, 1.42f);
            // the departure board over the way down to the trains
            m.Box(V(-1.35f, MF + 1.10f, MN - 0.14f), V(1.35f, MF + 2.44f, MN), oakDark); m.Box(V(-1.42f, MF + 2.44f, MN - 0.18f), V(1.42f, MF + 2.52f, MN), oak); m.Box(V(-1.42f, MF + 1.04f, MN - 0.17f), V(1.42f, MF + 1.10f, MN), brass); PanelN(m, departures, V(0, MF + 1.77f, MN - 0.143f), Vector3.back, 2.56f, 1.28f);
            foreach (var x in new[] { -4.6f, 4.6f }) PanelN(m, name, V(x, MF + 1.75f, MN - 0.008f), Vector3.back, 2.08f, 0.52f);
            PanelN(m, notice, V(2.35f, MF + 1.5f, Z0 + 0.008f), Vector3.forward, 0.33f, 0.44f);
            K.Put("Machines and posters", m, V(0, MF + 1f, -20f), g, MapKit.Col.Mesh, 1.3f);
            var p = new MB(K); Pew(p, V(2.34f, MF, -9.0f), 90f, 2.4f); Pew(p, V(-2.34f, MF, -11.4f), -90f, 2.4f); Pew(p, V(-6.6f, MF, -4.75f), 180f, 1.9f); K.Put("Hall benches", p, V(0, MF + 0.6f, -10f), g, MapKit.Col.Mesh, 1.1f);
            var s2 = new MB(K);                                             // two chairs up on their step, brass foot rests, the box of brushes
            const float SZ = -25.42f; s2.Box(V(-5.95f, MF, Z0), V(-3.95f, MF + 0.32f, SZ + 0.30f), oakDark); s2.Box(V(-5.99f, MF + 0.32f, Z0), V(-3.91f, MF + 0.36f, SZ + 0.34f), oak); s2.Box(V(-5.95f, MF, SZ + 0.30f), V(-3.95f, MF + 0.16f, SZ + 0.58f), oak);
            foreach (var x in new[] { -5.45f, -4.45f })
            {
                s2.Cushion(leather, V(x, MF + 0.78f, SZ - 0.18f), V(0.56f, 0.14f, 0.54f), Quaternion.identity); s2.Cushion(leather, V(x, MF + 1.20f, SZ - 0.44f), V(0.54f, 0.72f, 0.13f), Quaternion.Euler(-6f, 0, 0)); s2.Box(V(x - 0.30f, MF + 0.36f, SZ - 0.46f), V(x + 0.30f, MF + 0.72f, SZ + 0.06f), oakDark);
                foreach (var e in new[] { -0.31f, 0.31f }) { s2.Cushion(leather, V(x + e, MF + 0.99f, SZ - 0.16f), V(0.08f, 0.06f, 0.44f), Quaternion.identity); s2.Tube(brass, new[] { V(x + e, MF + 0.74f, SZ + 0.02f), V(x + e, MF + 0.97f, SZ + 0.02f) }, 0.013f, 8); }
                foreach (var e in new[] { -0.12f, 0.12f }) { s2.Tube(brass, new[] { V(x + e, MF + 0.36f, SZ + 0.20f), V(x + e, MF + 0.52f, SZ + 0.20f) }, 0.014f, 8); BoxQ(s2, V(x + e, MF + 0.535f, SZ + 0.21f), V(0.085f, 0.018f, 0.24f), Quaternion.Euler(18f, 0, 0), brass); }
            }
            s2.Box(V(-3.75f, MF, SZ + 0.05f), V(-3.45f, MF + 0.22f, SZ + 0.45f), oak); s2.Tube(brass, new[] { V(-3.60f, MF + 0.22f, SZ + 0.12f), V(-3.60f, MF + 0.34f, SZ + 0.18f), V(-3.60f, MF + 0.34f, SZ + 0.32f), V(-3.60f, MF + 0.22f, SZ + 0.38f) }, 0.011f, 7); foreach (var (x, mt) in new[] { (-3.95f, black), (-3.86f, oakDark), (-3.77f, leather) }) s2.Cyl(mt, V(x + 0.05f, MF + 0.36f - 0.36f, SZ + 0.52f), 0.036f, 0.03f, 14, true, false, 0, -1, brass);
            K.Put("Shoe shine", s2, V(-4.9f, MF + 0.6f, -25.5f), g, MapKit.Col.Mesh, 1.1f);
            K.Model("metal_trash_can", V(6.9f, MF, -25.3f), 20, 0.8f, g, MapKit.Col.Box, keep: "metal_trash_can_rust"); K.Model("WetFloorSign_01", V(3.6f, MF, -20.2f), 200, 0.62f, g, MapKit.Col.Box); K.Model("cardboard_box_01", V(-7.35f, MF, -16.3f), 12, 0.42f, g, MapKit.Col.Box); K.Model("plastic_broom", V(-7.75f, MF, -16.9f), 90, 1.35f, g, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ the booth: panelled oak and brass round the same four panes, and somebody's whole working day inside
        static void Booth(Transform g)
        {
            const float BX = -4.9f, B0 = -20.6f, B1 = -17.2f, Y = MF; var b = new MB(K);
            Wall(b, false, BX - 0.1f, BX, B0, B1, Y, Y + 2.45f, Y + 1.0f, creamWall, oak, creamWall, oak, oakDark, (B0 + 0.15f, B0 + 1.65f, Y + 1.0f, Y + 2.1f), (B0 + 1.75f, B1 - 0.15f, Y + 1.0f, Y + 2.1f));
            Wall(b, true, B0, B0 + 0.1f, -WX, BX - 0.1f, Y, Y + 2.45f, Y + 1.0f, oak, creamWall, oak, creamWall, oakDark, (-WX + 0.2f, -6.5f, Y + 1.0f, Y + 2.1f), (-6.4f, BX - 0.25f, Y + 1.0f, Y + 2.1f));
            Wall(b, true, B1 - 0.1f, B1, -WX, BX - 0.1f, Y, Y + 2.45f, Y + 1.0f, creamWall, oak, creamWall, oak, oakDark, (-6.3f, -5.45f, Y, Y + 2.1f));
            Panels(b, V(BX, Y, B0), Vector3.forward, Vector3.right, B1 - B0, 0.95f, 4, oakDark, oak); Panels(b, V(-WX, Y, B0), Vector3.right, Vector3.back, WX + BX, 0.95f, 4, oakDark, oak); Panels(b, V(-WX, Y, B1), Vector3.right, Vector3.forward, WX - 6.36f, 0.95f, 2, oakDark, oak); Panels(b, V(-5.40f, Y, B1), Vector3.right, Vector3.forward, 0.46f, 0.95f, 1, oakDark, oak);
            // brass round the panes, a cornice with a curved top, the header with its light
            void Trim(Vector3 a, Vector3 al, Vector3 n, float w, float h) { var q = Quaternion.LookRotation(n, Vector3.up); foreach (var (c, s) in new[] { (a + al * (w / 2) + V(0, -0.018f, 0), V(w + 0.07f, 0.036f, 0.03f)), (a + al * (w / 2) + V(0, h + 0.018f, 0), V(w + 0.07f, 0.036f, 0.03f)), (a - al * 0.018f + V(0, h / 2, 0), V(0.036f, h, 0.03f)), (a + al * (w + 0.018f) + V(0, h / 2, 0), V(0.036f, h, 0.03f)) }) BoxQ(b, c + n * 0.012f, s, q, brass); }
            foreach (var (p, q) in new[] { (B0 + 0.15f, B0 + 1.65f), (B0 + 1.75f, B1 - 0.15f) }) Trim(V(BX, Y + 1.0f, p), Vector3.forward, Vector3.right, q - p, 1.1f); foreach (var (p, q) in new[] { (-WX + 0.2f, -6.5f), (-6.4f, BX - 0.25f) }) Trim(V(p, Y + 1.0f, B0), Vector3.right, Vector3.back, q - p, 1.1f);
            foreach (var (o, y0, y1, mt) in new[] { (0.05f, 2.45f, 2.51f, oakDark), (0.09f, 2.51f, 2.56f, oak), (0.13f, 2.56f, 2.60f, brass) }) b.Box(V(-WX, Y + y0, B0 - o), V(BX + o, Y + y1, B1 + o), mt);
            b.Box(V(BX, Y + 2.16f, -19.9f), V(BX + 0.05f, Y + 2.42f, -17.9f), oakDark); PanelN(b, hdTokens, V(BX + 0.053f, Y + 2.29f, -18.9f), Vector3.right, 1.5f, 0.235f); PanelN(b, hdTokens, V(-6.4f, Y + 2.28f, B0 - 0.006f), Vector3.back, 1.5f, 0.235f);
            // the counter through the wall, a dished tray and a speaking plate at each window
            b.Box(V(BX - 0.62f, Y + 0.95f, B0 + 0.1f), V(BX + 0.16f, Y + 1.0f, B1 - 0.1f), oakDark); b.Box(V(BX - 0.60f, Y + 1.0f, B0 + 0.1f), V(BX - 0.11f, Y + 1.004f, B1 - 0.1f), cushionR); b.Box(V(-WX + 0.02f, Y + 0.95f, B0 + 0.1f), V(BX - 0.62f, Y + 1.0f, B0 + 0.6f), oakDark); b.Box(V(BX - 0.02f, Y + 0.93f, B0 + 0.06f), V(BX + 0.165f, Y + 0.95f, B1 - 0.06f), brass);
            foreach (var z in new[] { -19.7f, -18.1f }) { b.Box(V(BX - 0.16f, Y + 1.0f, z - 0.16f), V(BX + 0.12f, Y + 1.008f, z + 0.16f), brushed); CapDisc(b, brass, V(BX - 0.036f, Y + 1.52f, z), Vector3.right, 0.10f, 24); for (int i = 0; i < 7; i++) { float a = i * 1.047f; var c = V(BX - 0.034f, Y + 1.52f + (i == 6 ? 0 : Mathf.Sin(a) * 0.055f), z + (i == 6 ? 0 : Mathf.Cos(a) * 0.055f)); CapDisc(b, black, c, Vector3.right, 0.013f, 8); } }
            // door: open, half glazed; its name plate
            { int o = b.V.Count; b.Box(V(0, 0.01f, -0.022f), V(0.84f, 2.08f, 0.022f), oak); foreach (var s in new[] { -1f, 1f }) { b.Box(V(0.10f, 0.15f, s * 0.022f - 0.006f), V(0.74f, 0.92f, s * 0.022f + 0.006f), oakDark); b.Box(V(0.12f, 1.05f, s * 0.022f - 0.005f), V(0.72f, 1.92f, s * 0.022f + 0.005f), dimGlass); b.Ball(brass, V(0.77f, 1.0f, s * 0.065f), 0.032f, 14, 8); b.Tube(brass, new[] { V(0.77f, 1.0f, s * 0.02f), V(0.77f, 1.0f, s * 0.06f) }, 0.012f, 8); } PanelN(b, booth, V(0.42f, 1.48f, 0.0285f), Vector3.forward, 0.5f, 0.25f); b.Turn(o, V(-6.32f, Y, B1 + 0.03f), Quaternion.Euler(0, -118f, 0)); }
            // inside: a safe, pigeonholes of tickets, keys on their board, the till, coins in rolls, the microphone, a fan, the lamp left on
            b.Box(V(-WX + 0.02f, Y, -18.6f), V(-WX + 0.62f, Y + 0.95f, -17.75f), steelDark); b.Box(V(-WX + 0.62f, Y + 0.08f, -18.54f), V(-WX + 0.645f, Y + 0.88f, -17.81f), enamel); Drum(b, brass, V(-WX + 0.645f, Y + 0.56f, -18.2f), V(-WX + 0.68f, Y + 0.56f, -18.2f), 0.06f, 20); for (int i = 0; i < 3; i++) { float a = i * 2.094f; b.Tube(brass, new[] { V(-WX + 0.69f, Y + 0.34f, -18.2f), V(-WX + 0.69f, Y + 0.34f + Mathf.Sin(a) * 0.10f, -18.2f + Mathf.Cos(a) * 0.10f) }, 0.010f, 6); }
            Papers(b, V(-WX + 0.3f, Y + 0.95f, -18.25f), 9, 84f); b.Box(V(-WX + 0.12f, Y + 0.95f, -18.02f), V(-WX + 0.46f, Y + 1.12f, -17.80f), enamelRed);
            for (int r = 0; r < 4; r++) for (int c = 0; c < 7; c++) { float z = -19.9f + c * 0.18f, y = Y + 1.25f + r * 0.18f; b.Box(V(-WX, y - 0.006f, z), V(-WX + 0.2f, y + 0.006f, z + 0.18f), oak); b.Box(V(-WX, y, z - 0.006f), V(-WX + 0.2f, y + 0.18f, z + 0.006f), oak); if (Q(0, 1) < 0.8f) b.Box(V(-WX + 0.02f, y + 0.006f, z + 0.03f), V(-WX + Q(0.12f, 0.19f), y + Q(0.05f, 0.15f), z + 0.15f), (r + c) % 4 == 0 ? enamelRed : (r + c) % 3 == 0 ? paperY : paperM); }
            b.Box(V(-WX, Y + 1.964f, -19.91f), V(-WX + 0.21f, Y + 1.98f, -18.63f), oakDark); b.Box(V(-WX, Y + 1.24f, -18.646f), V(-WX + 0.2f, Y + 1.97f, -18.634f), oak);
            b.Box(V(-WX, Y + 1.30f, -18.45f), V(-WX + 0.02f, Y + 1.90f, -17.55f), oakDark); for (int r = 0; r < 3; r++) for (int c = 0; c < 7; c++) { var h = V(-WX + 0.022f, Y + 1.82f - r * 0.18f, -18.37f + c * 0.12f); b.Tube(brass, new[] { h, h + V(0.03f, 0.004f, 0) }, 0.003f, 5); if (Q(0, 1) < 0.7f) { CapDisc(b, keyM, h + V(0.02f, -0.02f, 0), Vector3.right, 0.014f, 10, 0.007f); b.Box(h + V(0.018f, -0.075f, -0.0025f), h + V(0.021f, -0.03f, 0.0025f), keyM); b.Box(h + V(0.018f, -0.075f, 0f), h + V(0.021f, -0.063f, 0.012f), keyM); } }
            for (int i = 0; i < 6; i++) for (int k = 0; k < 3; k++) if (k < 2 || i % 2 == 0) b.Cyl(k == 1 ? paperY : i % 3 == 0 ? enamelRed : paperM, V(BX - 0.52f + (i % 2) * 0.035f, Y + 1.004f + k * 0.0f, -19.25f + i * 0.036f), 0.0135f, 0.06f + k * 0.001f, 10, true, false, 0, -1, brass);
            for (int i = 0; i < 5; i++) b.Cyl(brass, V(BX - 0.40f + i * 0.03f, Y + 1.004f, -18.75f + (i % 2) * 0.03f), 0.012f, Q(0.01f, 0.05f), 10, true);
            { int o = b.V.Count; b.Cushion(enamelCream, V(0, 0.20f, 0), V(0.46f, 0.40f, 0.42f), Quaternion.identity, 0.22f); b.Box(V(-0.20f, 0.22f, 0.200f), V(0.20f, 0.38f, 0.215f), black); PanelN(b, screen, V(0, 0.30f, 0.2165f), Vector3.forward, 0.36f, 0.13f); b.Box(V(-0.23f, 0f, 0.0f), V(0.23f, 0.07f, 0.30f), enamelCream); for (int i = 0; i < 12; i++) b.Box(V(-0.17f + i % 6 * 0.06f, 0.07f, 0.17f + i / 6 * 0.05f), V(-0.135f + i % 6 * 0.06f, 0.082f, 0.205f + i / 6 * 0.05f), i == 11 ? redP : black); b.Turn(o, V(BX - 0.36f, Y + 1.004f, -17.72f), -90f); }
            b.Cyl(black, V(BX - 0.28f, Y + 1.004f, -19.72f), 0.05f, 0.02f, 16, true); b.Tube(brushed, new[] { V(BX - 0.28f, Y + 1.02f, -19.72f), V(BX - 0.25f, Y + 1.20f, -19.72f), V(BX - 0.17f, Y + 1.27f, -19.72f) }, 0.006f, 7); b.Ball(black, V(BX - 0.155f, Y + 1.275f, -19.72f), 0.024f, 12, 8);
            Mug(b, white, V(BX - 0.45f, Y + 1.004f, -19.95f), 40f); Phone(b, V(-6.9f, Y + 1.0f, B0 + 0.32f), 10f, black); Papers(b, V(-6.35f, Y + 1.0f, B0 + 0.33f), 6, 4f); b.Box(V(-6.05f, Y + 1.0f, B0 + 0.20f), V(-5.75f, Y + 1.10f, B0 + 0.50f), oak); for (int i = 0; i < 4; i++) b.Cyl(brass, V(-6.0f + i * 0.066f, Y + 1.095f, B0 + 0.35f), 0.022f, 0.012f, 10, true);
            { var f = V(-7.55f, Y + 1.0f, B0 + 0.34f); b.Cyl(black, f, 0.08f, 0.02f, 18, true); b.Tube(brushed, new[] { f, f + V(0, 0.18f, 0) }, 0.01f, 8); var c = f + V(0, 0.29f, 0.02f); foreach (var r in new[] { 0.13f, 0.10f, 0.07f, 0.035f }) { var l = new List<Vector3>(); for (int i = 0; i <= 24; i++) l.Add(c + V(Mathf.Cos(i * Mathf.PI / 12f) * r, Mathf.Sin(i * Mathf.PI / 12f) * r, 0.035f)); b.Tube(brushed, l, 0.0022f, 4); } for (int i = 0; i < 4; i++) BoxQ(b, c + Quaternion.Euler(0, 0, i * 90f + 20f) * V(0, 0.06f, 0), V(0.07f, 0.10f, 0.004f), Quaternion.Euler(0, 24f, i * 90f + 20f), brass); }
            Swivel(b, V(-6.02f, Y, -19.15f), 78f, leather); b.Box(V(-6.7f, Y + 0.002f, -19.9f), V(-5.55f, Y + 0.010f, -18.5f), carpetR); b.Cyl(steelDark, V(-7.6f, Y, -19.6f), 0.13f, 0.32f, 18, false); b.Disc(black, V(-7.6f, Y + 0.05f, -19.6f), 0.125f, 18, true);
            K.Put("Booth", b, V(-6.4f, Y + 1.2f, -18.9f), g, MapKit.Col.Mesh, 1.2f);
            var on = new MB(K); var lm = new MB(K); DeskLamp(lm, on, V(-7.2f, Y + 1.0f, B0 + 0.42f), 60f, enamel); on.Box(V(-6.9f, Y + 2.41f, -19.4f), V(-6.0f, Y + 2.449f, -18.4f), lampWarm); K.Put("Booth lamp things", lm, V(-7.2f, Y + 1.2f, B0 + 0.42f), g, MapKit.Col.None, 1f); K.Put("Booth lamps on", on, V(-6.6f, Y + 2f, -19f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);

            // (the game's own glass: "Window glass", a blocker behind each pane; the crew room's window is part of the same)
            var gl = new MB(K); int nb = 0;
            foreach (var (p, q) in new[] { (B0 + 0.15f, B0 + 1.65f), (B0 + 1.75f, B1 - 0.15f) }) { gl.Quad(glass, V(BX - 0.05f, Y + 1.0f, p), V(BX - 0.05f, Y + 2.1f, p), V(BX - 0.05f, Y + 2.1f, q), V(BX - 0.05f, Y + 1.0f, q), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); Blocker($"Glass blocker {nb++}", V(BX - 0.09f, Y + 1.0f, p), V(BX - 0.01f, Y + 2.1f, q), g); }
            foreach (var (p, q) in new[] { (-WX + 0.2f, -6.5f), (-6.4f, BX - 0.25f) }) { gl.Quad(glass, V(p, Y + 1.0f, B0 + 0.05f), V(p, Y + 2.1f, B0 + 0.05f), V(q, Y + 2.1f, B0 + 0.05f), V(q, Y + 1.0f, B0 + 0.05f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); Blocker($"Glass blocker {nb++}", V(p, Y + 1.0f, B0 + 0.01f), V(q, Y + 2.1f, B0 + 0.09f), g); }
            foreach (var (p, q) in new[] { (0.30f, 1.66f), (1.74f, 3.10f) }) { gl.Quad(glass, V(p, 1.0f, PZ), V(p, 2.1f, PZ), V(q, 2.1f, PZ), V(q, 1.0f, PZ), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); Blocker($"Glass blocker {nb++}", V(p, 1.0f, PZ - 0.04f), V(q, 2.1f, PZ + 0.04f), g); }
            K.Put("Window glass", gl, V(-6f, Y + 1.55f, -19f), g, MapKit.Col.None, 1f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the news stand by the east wall, open all night, nobody in it
        static void News(Transform g)
        {
            const float A = -12.9f, B = -8.9f, X0 = 6.0f, Y = MF; var n = new MB(K);
            foreach (var z in new[] { A, B - 0.06f }) { n.Box(V(X0, Y, z), V(WX, Y + 2.3f, z + 0.06f), enamel); }
            n.Box(V(X0 - 0.03f, Y + 2.02f, A - 0.03f), V(X0 + 0.05f, Y + 2.42f, B + 0.03f), oakDark); PanelN(n, hdNews, V(X0 - 0.033f, Y + 2.22f, (A + B) / 2), Vector3.left, 2.1f, 0.33f); n.Box(V(X0 - 0.06f, Y + 2.42f, A - 0.06f), V(WX, Y + 2.48f, B + 0.06f), oak); n.Box(V(X0 + 0.05f, Y + 2.30f, A + 0.06f), V(WX, Y + 2.33f, B - 0.06f), enamelCream);
            // the counter: raised panels, a glass front of sweets, the till
            n.Box(V(X0, Y, A + 0.06f), V(X0 + 0.5f, Y + 0.92f, B - 0.9f), oak); Panels(n, V(X0, Y, A + 0.06f), Vector3.forward, Vector3.left, B - 0.96f - A, 0.9f, 4, oakDark, oak); n.Box(V(X0 - 0.06f, Y + 0.92f, A + 0.06f), V(X0 + 0.54f, Y + 0.965f, B - 0.88f), oakDark); n.Box(V(X0 - 0.065f, Y + 0.93f, A + 0.06f), V(X0 - 0.058f, Y + 0.955f, B - 0.88f), brass);
            // the striped awning in front
            int stripes = 13; float sw = (B - A + 0.12f) / stripes; for (int i = 0; i < stripes; i++) { float a = A - 0.06f + i * sw, c = a + sw; var mt = i % 2 == 0 ? awnR : awnC; Vector3 t0 = V(X0 - 0.04f, Y + 2.02f, a), t1 = V(X0 - 0.04f, Y + 2.02f, c), e0 = V(X0 - 0.62f, Y + 1.86f, a), e1 = V(X0 - 0.62f, Y + 1.86f, c), d0 = e0 - V(0, 0.13f, 0), d1 = e1 - V(0, 0.13f, 0); foreach (var s in new[] { 1f, -1f }) { Face(n, mt, V(-0.3f, 1f, 0) * s, t0, e0, e1, t1, V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1)); Face(n, mt, V(-1f, 0, 0) * s, e0, d0, d1, e1, V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1)); } }
            foreach (var z in new[] { A, B }) n.Tube(brass, new[] { V(X0, Y + 1.72f, z), V(X0 - 0.60f, Y + 1.85f, z) }, 0.01f, 7);
            // shelves up the back wall: magazines face out, a row of cigarettes over them
            float bx = WX - 0.02f; n.Box(V(WX - 0.03f, Y, A + 0.06f), V(WX, Y + 2.3f, B - 0.06f), oak);
            for (int r = 0; r < 4; r++) { float y = Y + 0.45f + r * 0.36f; n.Box(V(bx - 0.16f, y - 0.02f, A + 0.08f), V(bx, y, B - 0.08f), oakDark); n.Box(V(bx - 0.165f, y - 0.02f, A + 0.08f), V(bx - 0.155f, y + 0.05f, B - 0.08f), brass); for (int i = 0; i < 17; i++) { int c = (i * 3 + r * 5) % 8; float z = A + 0.2f + i * 0.222f; if (z > B - 0.18f) break; int o = n.V.Count; for (int k = 0; k < 3; k++) n.Box(V(-0.006f - k * 0.004f, 0, -0.10f), V(-0.003f - k * 0.004f, 0.29f, 0.10f), paperM); Pc(n, mags, V(0.0f, 0.145f, 0), Vector3.right, 0.2f, 0.29f, (c % 4) * 0.25f, c < 4 ? 0.5f : 0f, (c % 4 + 1) * 0.25f, c < 4 ? 1f : 0.5f); n.Turn(o, V(bx - 0.13f, y + 0.002f, z), Quaternion.Euler(0, 180f + Q(-3f, 3f), 0) * Quaternion.Euler(0, 0, 14f)); } }
            for (int i = 0; i < 56; i++) { float z = A + 0.14f + i * 0.066f; if (z > B - 0.14f) break; int c = (i / 4 * 5) % 16; n.Box(V(bx - 0.10f, Y + 1.90f, z), V(bx - 0.02f, Y + 1.99f, z + 0.058f), paperM); Pc(n, packs, V(bx - 0.1015f, Y + 1.945f, z + 0.029f), Vector3.left, 0.056f, 0.088f, (c % 8) / 8f, c < 8 ? 0.5f : 0f, (c % 8 + 1) / 8f, c < 8 ? 1f : 0.5f); } n.Box(V(bx - 0.13f, Y + 1.885f, A + 0.08f), V(bx, Y + 1.90f, B - 0.08f), oakDark);
            // on the counter: papers in piles, sweets, the little rack of cards; bundles of tomorrow's paper on the floor before it
            foreach (var (z, h, c) in new[] { (A + 0.36f, 0.16f, 2), (A + 0.80f, 0.10f, 5), (A + 1.24f, 0.20f, 0), (A + 1.68f, 0.05f, 7) }) { for (int i = 0; i * 0.016f < h; i++) n.BoxTurned(V(X0 + 0.20f, Y + 0.973f + i * 0.016f, z), V(0.28f, 0.0145f, 0.38f), Q(-2.5f, 2.5f), i % 2 == 0 ? paperM : white); int k = Mathf.CeilToInt(h / 0.016f); Pc(n, mags, V(X0 + 0.20f, Y + 0.982f + (k - 1) * 0.016f, z), Vector3.up, 0.27f, 0.37f, (c % 4) * 0.25f, c < 4 ? 0.5f : 0f, (c % 4 + 1) * 0.25f, c < 4 ? 1f : 0.5f); }
            for (int i = 0; i < 6; i++) for (int k = 0; k < 2; k++) { float z = A + 2.05f + i * 0.085f, x = X0 + 0.10f + k * 0.13f; n.Box(V(x, Y + 0.965f, z), V(x + 0.115f, Y + 1.0f + k * 0.03f, z + 0.076f), i % 3 == 0 ? enamelRed : i % 3 == 1 ? hivis : enamel); for (int j = 0; j < 3; j++) n.Box(V(x + 0.012f + j * 0.033f, Y + 1.0f + k * 0.03f, z + 0.01f), V(x + 0.036f + j * 0.033f, Y + 1.012f + k * 0.03f, z + 0.066f), (i + j) % 2 == 0 ? paperY : redP); }
            foreach (var (x, z, k) in new[] { (5.62f, A + 0.4f, 9), (5.66f, A + 0.92f, 5), (5.60f, A + 1.46f, 12) }) { for (int i = 0; i < k; i++) n.BoxTurned(V(x, Y + 0.02f + i * 0.034f, z), V(0.30f, 0.031f, 0.40f), Q(-3f, 3f), i % 2 == 0 ? paperM : white); n.Box(V(x - 0.155f, Y, z - 0.005f), V(x + 0.155f, Y + 0.004f + k * 0.034f, z + 0.005f), oak); }
            { var c = V(5.65f, Y, B - 0.45f); n.Cyl(black, c, 0.16f, 0.02f, 20, true); n.Tube(brushed, new[] { c, c + V(0, 1.62f, 0) }, 0.014f, 8); for (int r = 0; r < 5; r++) for (int i = 0; i < 6; i++) { float a = i * 60f + r * 12f; int cc = (i + r * 2) % 8; Pc(n, mags, c + Quaternion.Euler(0, a, 0) * V(0, 0, 0.115f) + V(0, 0.46f + r * 0.24f, 0), Quaternion.Euler(0, a, 0) * Vector3.forward, 0.105f, 0.16f, (cc % 4) * 0.25f, cc < 4 ? 0.6f : 0.1f, (cc % 4 + 1) * 0.25f, cc < 4 ? 0.95f : 0.45f); } n.Cyl(brushed, c + V(0, 0.36f, 0), 0.112f, 1.22f, 6, true, true); }
            foreach (var (i, z) in new[] { (0, A + 0.5f), (1, A + 0.82f), (2, A + 1.14f), (3, A + 1.46f), (5, A + 1.78f), (6, A + 2.10f) }) for (int k = 0; k < 2; k++) Pc(n, chips, V(X0 + 0.62f, Y + 1.72f - k * 0.02f, z + k * 0.14f), Vector3.left, 0.15f, 0.22f, i % 4 * 0.25f, i < 4 ? 0.5f : 0f, i % 4 * 0.25f + 0.25f, i < 4 ? 1f : 0.5f); n.Tube(brushed, new[] { V(X0 + 0.62f, Y + 1.85f, A + 0.06f), V(X0 + 0.62f, Y + 1.85f, B - 0.06f) }, 0.006f, 6);
            n.Cyl(steelDark, V(6.95f, Y, A + 1.0f), 0.16f, 0.03f, 18, true); n.Tube(steelDark, new[] { V(6.95f, Y, A + 1.0f), V(6.95f, Y + 0.6f, A + 1.0f) }, 0.022f, 8); n.Cushion(leather, V(6.95f, Y + 0.64f, A + 1.0f), V(0.36f, 0.10f, 0.36f), Quaternion.identity, 0.6f);
            K.Put("News kiosk", n, V(6.9f, Y + 1.1f, (A + B) / 2), g, MapKit.Col.Mesh, 1.4f);
            var on = new MB(K); on.Box(V(6.4f, Y + 2.275f, A + 0.4f), V(6.5f, Y + 2.299f, B - 0.4f), lampWarm); K.Put("Kiosk light", on, V(6.45f, Y + 2.28f, (A + B) / 2), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            K.Model("CashRegister_01", V(X0 + 0.25f, Y + 0.965f, B - 1.12f), 90f, 0.34f, g, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ telephones and the photo booth along the west wall
        static void Calls(Transform g)
        {
            const float Y = MF; var m = new MB(K);
            m.Box(V(-WX, Y + 2.02f, -13.55f), V(-WX + 0.10f, Y + 2.28f, -11.15f), oakDark); PanelN(m, hdPhones, V(-WX + 0.103f, Y + 2.15f, -12.35f), Vector3.right, 1.4f, 0.21f);
            for (int i = 0; i < 3; i++)
            {
                float z = -13.15f + i * 0.80f; foreach (var e in new[] { -0.36f, 0.36f }) { m.Box(V(-WX, Y + 0.80f, z + e - 0.02f), V(-WX + 0.46f, Y + 1.98f, z + e + 0.02f), oak); Drum(m, oak, V(-WX + 0.46f, Y + 1.39f, z + e - 0.02f), V(-WX + 0.46f, Y + 1.39f, z + e + 0.02f), 0.05f, 12); }
                m.Box(V(-WX, Y + 1.98f, z - 0.38f), V(-WX + 0.50f, Y + 2.02f, z + 0.38f), oakDark); m.Box(V(-WX, Y + 0.92f, z - 0.34f), V(-WX + 0.36f, Y + 0.95f, z + 0.34f), brushed); m.Box(V(-WX, Y + 0.95f, z - 0.34f), V(-WX + 0.015f, Y + 1.98f, z + 0.34f), enamelCream);
                m.Box(V(-WX + 0.015f, Y + 1.12f, z - 0.13f), V(-WX + 0.17f, Y + 1.66f, z + 0.13f), black); m.Box(V(-WX + 0.17f, Y + 1.40f, z - 0.115f), V(-WX + 0.176f, Y + 1.64f, z + 0.115f), brushed);
                for (int k = 0; k < 12; k++) m.Box(V(-WX + 0.176f, Y + 1.43f + k / 3 * 0.046f, z - 0.03f + k % 3 * 0.042f), V(-WX + 0.186f, Y + 1.462f + k / 3 * 0.046f, z + 0.002f + k % 3 * 0.042f), black); m.Box(V(-WX + 0.17f, Y + 1.20f, z + 0.02f), V(-WX + 0.178f, Y + 1.28f, z + 0.10f), brushed);
                bool off = i == 1; if (off) { m.Tube(black, new[] { V(-WX + 0.14f, Y + 1.14f, z - 0.11f), V(-WX + 0.24f, Y + 0.93f, z - 0.16f), V(-WX + 0.40f, Y + 0.72f, z - 0.12f), V(-WX + 0.40f, Y + 0.42f, z - 0.10f) }, 0.008f, 6); m.Cushion(black, V(-WX + 0.40f, Y + 0.32f, z - 0.10f), V(0.05f, 0.23f, 0.055f), Quaternion.Euler(8f, 0, 4f), 0.4f); }
                else { m.Cushion(black, V(-WX + 0.20f, Y + 1.50f, z - 0.095f), V(0.055f, 0.24f, 0.05f), Quaternion.identity, 0.4f); m.Tube(brushed, new[] { V(-WX + 0.20f, Y + 1.39f, z - 0.095f), V(-WX + 0.25f, Y + 1.16f, z - 0.10f), V(-WX + 0.21f, Y + 1.05f, z - 0.04f), V(-WX + 0.15f, Y + 1.14f, z - 0.02f) }, 0.006f, 6); }
                m.Box(V(-WX + 0.06f, Y + 0.95f, z + 0.18f), V(-WX + 0.30f, Y + 0.99f, z + 0.33f), i == 0 ? paperY : enamelRed);
            }
            K.Put("Telephones", m, V(-WX + 0.3f, Y + 1.4f, -12.35f), g, MapKit.Col.Mesh, 1.3f);

            // the photo booth: cream and red enamel, a curtain half drawn, a stool, the flash behind its glass, the last strip still in the slot
            const float A = -10.5f, B = -8.6f, X1 = -WX + 0.86f; var p = new MB(K);
            p.Box(V(-WX, Y, A), V(X1, Y + 2.0f, A + 0.04f), enamelCream); p.Box(V(-WX, Y, B - 0.62f), V(X1, Y + 2.0f, B), enamelCream); p.Box(V(-WX, Y + 2.0f, A - 0.02f), V(X1 + 0.02f, Y + 2.05f, B + 0.02f), enamelRed); p.Box(V(-WX, Y, A), V(X1, Y + 0.05f, B), enamelRed); p.Box(V(-WX, Y + 0.05f, A), V(-WX + 0.02f, Y + 2.0f, B), curtain);
            p.Box(V(X1 - 0.03f, Y + 1.76f, A), V(X1 + 0.012f, Y + 2.0f, B), enamelRed); PanelN(p, hdPhoto, V(X1 + 0.015f, Y + 1.88f, (A + B) / 2), Vector3.right, 0.86f, 0.215f); p.Box(V(X1, Y + 0.72f, B - 0.62f), V(X1 + 0.006f, Y + 0.80f, B), enamelRed);
            PanelN(p, photoStrip, V(X1 + 0.004f, Y + 1.34f, B - 0.44f), Vector3.right, 0.20f, 0.80f); PanelN(p, photoStrip, V(X1 + 0.004f, Y + 1.34f, B - 0.17f), Vector3.right, 0.20f, 0.80f); p.Box(V(X1, Y + 0.50f, B - 0.40f), V(X1 + 0.02f, Y + 0.66f, B - 0.24f), brushed); PanelN(p, photoStrip, V(X1 + 0.0225f, Y + 0.56f, B - 0.32f), Vector3.right, 0.05f, 0.18f);
            p.Tube(brass, new[] { V(X1 - 0.05f, Y + 1.72f, A + 0.04f), V(X1 - 0.05f, Y + 1.72f, B - 0.62f) }, 0.010f, 8);
            { var tr = p.Sub(curtain); const int S = 40; float z0 = A + 0.05f, z1 = A + 0.72f; foreach (var side in new[] { 1f, -1f }) { int o = p.V.Count; for (int i = 0; i <= S; i++) { float u = i / (float)S, a = u * 34f, x = X1 - 0.05f + Mathf.Sin(a) * 0.028f; var nn = V(1f, 0, -Mathf.Cos(a) * 1.6f).normalized * side; foreach (var y in new[] { 0.72f, 1.72f }) { p.V.Add(V(x, Y + y, Mathf.Lerp(z0, z1, u))); p.N.Add(nn); p.U.Add(V2(u, y)); } } for (int i = 0; i < S; i++) { int a = o + i * 2; if (side < 0) { tr.Add(a); tr.Add(a + 1); tr.Add(a + 2); tr.Add(a + 2); tr.Add(a + 1); tr.Add(a + 3); } else { tr.Add(a); tr.Add(a + 2); tr.Add(a + 1); tr.Add(a + 2); tr.Add(a + 3); tr.Add(a + 1); } } } }
            p.Cyl(steelDark, V(-WX + 0.42f, Y + 0.05f, A + 0.42f), 0.03f, 0.40f, 10, false); p.Cyl(black, V(-WX + 0.42f, Y + 0.45f, A + 0.42f), 0.17f, 0.045f, 22, true, true); p.Box(V(-WX + 0.12f, Y + 1.02f, B - 0.626f), V(X1 - 0.12f, Y + 1.58f, B - 0.62f), dimGlass);
            K.Put("Photo booth", p, V(-WX + 0.43f, Y + 1f, (A + B) / 2), g, MapKit.Col.Mesh, 1.3f);
            var on = new MB(K); foreach (var x in new[] { -WX + 0.05f, X1 - 0.11f }) on.Box(V(x, Y + 1.02f, B - 0.629f), V(x + 0.06f, Y + 1.58f, B - 0.62f), lampWarm); K.Put("Photo booth lights", on, V(-WX + 0.43f, Y + 1.3f, B - 0.62f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
        }

        // ================================================================== behind the platform's north end: the crew room, and past a glazed partition the signal room
        const float PZ = 31.56f;
        static void CrewRoom()
        {
            var g = Group("Crew room"); const float X = 3.6f, A = 26.3f, B = 35.7f, H = 2.9f, D = 1.22f; var w = new MB(K);
            foreach (var s in new[] { -1f, 1f }) { SideX(w, wallT, s * X, -s, A, PZ, 0f, D); SideX(w, creamWall, s * X, -s, A, PZ, D, H); SideX(w, plasterGreen, s * X, -s, PZ, B, 0f, D); SideX(w, plaster, s * X, -s, PZ, B, D, H); SideX(w, plaster, s * 0.55f, -s, 26f, A, 0f, 2.12f); }
            SideZ(w, plasterGreen, B, -1f, -X, X, 0f, D); SideZ(w, plaster, B, -1f, -X, X, D, H); foreach (var (p, q) in new[] { (-X, -0.55f), (0.55f, X) }) { SideZ(w, wallT, A, 1f, p, q, 0f, D); SideZ(w, creamWall, A, 1f, p, q, D, H); }
            SideZ(w, creamWall, A, 1f, -0.55f, 0.55f, 2.12f, H); Top(w, plaster, -0.55f, 0.55f, 26f, A, 2.12f, false); Top(w, plaster, -X, X, A, B, H, false); Top(w, lino, -X, X, A, PZ, 0f); Top(w, plat, -X, X, PZ, B, 0f); Top(w, plat, -0.55f, 0.55f, 26f, A, 0f);
            Wall(w, true, PZ - 0.05f, PZ + 0.05f, -X, X, 0f, H, D, wallT, plasterGreen, creamWall, plaster, oakDark, (-1.45f, -0.50f, 0f, 2.1f), (0.30f, 1.66f, 1.0f, 2.1f), (1.74f, 3.10f, 1.0f, 2.1f));
            K.Put("Crew room", w, V(0, 1.4f, 31f), g, MapKit.Col.Mesh, 1f);
            var m = new MB(K);
            foreach (var x in new[] { -0.6f, 0.55f }) m.Box(V(x, 0f, 25.97f), V(x + 0.05f, 2.17f, 26.32f), green); m.Box(V(-0.6f, 2.12f, 25.97f), V(0.6f, 2.17f, 26.32f), green); BoxQ(m, V(0.98f, 1.05f, 26.62f), V(1.05f, 2.08f, 0.045f), Quaternion.Euler(0, -28f, 0), green);
            // rails along the dado, frames round the partition's openings, its door pushed right back
            foreach (var s in new[] { -1f, 1f }) m.Box(V(Mathf.Min(s * X, s * (X - 0.02f)), D - 0.02f, A), V(Mathf.Max(s * X, s * (X - 0.02f)), D + 0.03f, B), oakDark); foreach (var (p, q) in new[] { (-X, -0.56f), (1.5f, X) }) m.Box(V(p, D - 0.02f, A), V(q, D + 0.03f, A + 0.02f), oakDark);
            foreach (var s in new[] { -1f, 1f }) { float z = PZ + s * 0.05f, a = Mathf.Min(z, z + s * 0.02f), b = Mathf.Max(z, z + s * 0.02f); foreach (var x in new[] { -1.52f, -0.50f }) m.Box(V(x, 0, a), V(x + 0.07f, 2.17f, b), oakDark); m.Box(V(-1.52f, 2.10f, a), V(-0.43f, 2.17f, b), oakDark); m.Box(V(0.22f, 0.95f, a), V(3.18f, 1.0f, b), oakDark); m.Box(V(0.22f, 2.1f, a), V(3.18f, 2.16f, b), oakDark); foreach (var x in new[] { 0.22f, 1.66f, 3.10f }) m.Box(V(x, 1.0f, a), V(x + 0.08f, 2.1f, b), oakDark); }
            { int o = m.V.Count; m.Box(V(0, 0.01f, -0.02f), V(0.93f, 2.08f, 0.02f), oak); foreach (var s in new[] { -1f, 1f }) { m.Box(V(0.1f, 0.14f, s * 0.02f - 0.005f), V(0.83f, 0.92f, s * 0.02f + 0.005f), oakDark); m.Box(V(0.13f, 1.05f, s * 0.02f - 0.004f), V(0.80f, 1.95f, s * 0.02f + 0.004f), dimGlass); m.Ball(brass, V(0.86f, 1.0f, s * 0.06f), 0.03f, 12, 8); } PanelN(m, hdSignal, V(0.465f, 1.5f, -0.0255f), Vector3.back, 0.62f, 0.078f); m.Turn(o, V(-1.45f, 0, PZ + 0.06f), Quaternion.Euler(0, -96f, 0)); }
            PanelN(m, hdSignal, V(-0.975f, 2.30f, PZ - 0.053f), Vector3.back, 0.92f, 0.115f);

            // ---- the crew room: lockers and hooks on the left, the couch, a kitchen on the right, the table under its lamp
            for (int i = 0; i < 6; i++)
            {
                float z = 26.45f + i * 0.40f; m.Box(V(-X, 0.10f, z), V(-X + 0.48f, 1.88f, z + 0.388f), i == 3 ? panelTan : enamel); for (int k = 0; k < 4; k++) m.Box(V(-X + 0.48f, 1.60f + k * 0.045f, z + 0.09f), V(-X + 0.484f, 1.615f + k * 0.045f, z + 0.30f), black); m.Box(V(-X + 0.48f, 0.95f, z + 0.30f), V(-X + 0.50f, 1.08f, z + 0.325f), brushed); m.Box(V(-X + 0.48f, 1.44f, z + 0.12f), V(-X + 0.484f, 1.52f, z + 0.27f), paperM);
                if (i % 2 == 0) { int o = m.V.Count; Lathe(m, i == 2 ? white : hivis, V(0, 0, 0), new[] { (0.150f, 0.004f), (0.150f, 0.012f), (0.128f, 0.02f), (0.122f, 0.07f), (0.098f, 0.115f), (0.05f, 0.14f), (0f, 0.145f) }, 20); m.Box(V(-0.075f, 0.004f, 0.11f), V(0.075f, 0.012f, 0.185f), i == 2 ? white : hivis); m.Turn(o, V(-X + 0.24f, 1.88f, z + 0.19f), Q(40f, 130f)); }
            }
            m.Box(V(-X, 0, 26.45f), V(-X + 0.44f, 0.10f, 28.84f), black);
            { int o = m.V.Count; m.Box(V(-0.95f, 0.08f, -0.42f), V(0.95f, 0.26f, 0.40f), oakDark); foreach (var x in new[] { -0.46f, 0.46f }) m.Cushion(leather, V(x, 0.37f, 0.05f), V(0.92f, 0.22f, 0.76f), Quaternion.identity, 0.24f); foreach (var x in new[] { -0.46f, 0.46f }) m.Cushion(leather, V(x, 0.66f, -0.30f), V(0.92f, 0.50f, 0.22f), Quaternion.Euler(-10f, 0, 0), 0.26f); foreach (var x in new[] { -1.0f, 1.0f }) m.Cushion(leather, V(x, 0.40f, 0f), V(0.20f, 0.62f, 0.84f), Quaternion.identity, 0.24f); m.Cushion(cushionR, V(-0.62f, 0.60f, 0.0f), V(0.42f, 0.15f, 0.40f), Quaternion.Euler(62f, 14f, 0), 0.4f); m.Turn(o, V(-X + 0.46f, 0, 30.15f), 90f); }
            m.Box(V(-2.25f, 0.36f, 29.75f), V(-1.85f, 0.39f, 30.65f), oak); foreach (var x in new[] { -2.22f, -1.91f }) foreach (var z in new[] { 29.78f, 30.59f }) m.Box(V(x, 0, z), V(x + 0.03f, 0.36f, z + 0.03f), steelDark); Pc(m, mags, V(-2.05f, 0.392f, 30.0f), Vector3.up, 0.2f, 0.28f, 0f, 0.5f, 0.25f, 1f); Mug(m, enamelRed, V(-2.0f, 0.39f, 30.4f), 120f);
            Pinned(m, V(-X, 1.72f, 30.15f), Vector3.right, 1.5f, 0.86f, 11); Clock(m, V(-2.2f, 2.35f, PZ - 0.052f), Vector3.back, 0.16f, black, white); PosterZ(m, map, A, 1f, -2.0f, 1.72f, 0.9f, 1.12f);
            for (int i = 0; i < 4; i++) { float x = 1.85f + i * 0.36f; m.Tube(brass, new[] { V(x, 1.72f, A + 0.01f), V(x, 1.70f, A + 0.07f), V(x, 1.74f, A + 0.08f) }, 0.007f, 6); if (i == 2) continue; var c = i == 0 ? hivis : i == 1 ? hivis : cushionR; m.Cushion(c, V(x, 1.36f, A + 0.075f), V(0.32f, 0.70f, 0.10f), Quaternion.identity, 0.4f, 20, 10); if (i < 2) m.Box(V(x - 0.13f, 1.22f, A + 0.116f), V(x + 0.13f, 1.27f, A + 0.128f), white); } m.Box(V(1.68f, 1.68f, A), V(3.12f, 1.76f, A + 0.018f), oakDark);
            // the kitchen: cupboards, a sink, a hob with its pot of coffee, wall cupboards with one door hanging open, the fridge
            const float KX = X - 0.60f; m.Box(V(KX + 0.05f, 0, 27.55f), V(X, 0.09f, 30.0f), black); m.Box(V(KX, 0.09f, 27.55f), V(X, 0.88f, 30.0f), enamelCream); m.Box(V(KX - 0.03f, 0.88f, 27.53f), V(X, 0.92f, 30.02f), steelDark); m.Box(V(X - 0.02f, 0.92f, 27.53f), V(X, 1.5f, 30.02f), wallT);
            for (int i = 0; i < 4; i++) { float z = 27.55f + i * 0.6125f; m.Box(V(KX - 0.012f, 0.13f, z + 0.012f), V(KX, 0.84f, z + 0.60f), enamel); m.Box(V(KX - 0.03f, 0.70f, z + (i % 2 == 0 ? 0.50f : 0.08f)), V(KX - 0.012f, 0.80f, z + (i % 2 == 0 ? 0.52f : 0.10f)), brass); m.Box(V(X - 0.34f, 1.5f, z), V(X, 2.15f, z + 0.605f), enamelCream); if (i != 2) m.Box(V(X - 0.352f, 1.515f, z + 0.012f), V(X - 0.34f, 2.135f, z + 0.595f), enamel); else { m.Box(V(X - 0.342f, 1.54f, z + 0.03f), V(X - 0.338f, 2.11f, z + 0.575f), black); for (int k = 0; k < 4; k++) m.Cyl(k % 2 == 0 ? white : enamelRed, V(X - 0.30f, 1.83f, z + 0.10f + k * 0.115f), 0.036f, 0.085f, 12, false); m.Box(V(X - 0.336f, 1.82f, z + 0.03f), V(X - 0.05f, 1.83f, z + 0.575f), white); BoxQ(m, V(X - 0.62f, 1.825f, z + 0.01f), V(0.56f, 0.62f, 0.014f), Quaternion.Euler(0, 8f, 0), enamel); } }
            m.Box(V(KX + 0.10f, 0.921f, 29.2f), V(X - 0.10f, 0.924f, 29.75f), brushed); m.Box(V(KX + 0.14f, 0.925f, 29.24f), V(X - 0.16f, 0.927f, 29.71f), black); m.Tube(brushed, new[] { V(X - 0.09f, 0.92f, 29.47f), V(X - 0.09f, 1.18f, 29.47f), V(X - 0.17f, 1.24f, 29.47f), V(X - 0.27f, 1.19f, 29.47f) }, 0.011f, 8); for (int i = 0; i < 3; i++) Mug(m, i == 1 ? enamel : white, V(KX + 0.16f + i * 0.10f, 0.92f, 28.98f), i * 70f);
            m.Box(V(KX + 0.06f, 0.92f, 27.95f), V(X - 0.12f, 0.96f, 28.55f), black); foreach (var z in new[] { 28.1f, 28.4f }) CapDisc(m, steelDark, V(KX + 0.26f, 0.962f, z), Vector3.up, 0.09f, 20, 0.055f); Lathe(m, brushed, V(KX + 0.26f, 0.963f, 28.4f), new[] { (0.072f, 0f), (0.074f, 0.02f), (0.055f, 0.13f), (0.042f, 0.17f), (0.014f, 0.19f), (0f, 0.20f) }, 18); m.Tube(black, new[] { V(KX + 0.26f, 1.12f, 28.45f), V(KX + 0.26f, 1.10f, 28.53f), V(KX + 0.26f, 1.02f, 28.51f), V(KX + 0.26f, 0.99f, 28.47f) }, 0.008f, 6);
            m.Box(V(X - 0.42f, 0.92f, 27.60f), V(X - 0.06f, 1.18f, 27.90f), enamelRed); m.Box(V(X - 0.426f, 0.96f, 27.64f), V(X - 0.42f, 1.14f, 27.86f), dimGlass);
            m.Cushion(enamelCream, V(X - 0.33f, 0.88f, 30.45f), V(0.68f, 1.74f, 0.72f), Quaternion.identity, 0.14f, 32, 14); m.Box(V(X - 0.68f, 1.24f, 30.12f), V(X - 0.664f, 1.25f, 30.78f), black); foreach (var y in new[] { 0.92f, 1.32f }) m.Tube(brushed, new[] { V(X - 0.675f, y, 30.18f), V(X - 0.715f, y + 0.02f, 30.18f), V(X - 0.715f, y + 0.22f, 30.18f), V(X - 0.675f, y + 0.24f, 30.18f) }, 0.010f, 7); for (int i = 0; i < 3; i++) Pc(m, i == 1 ? photoStrip : mags, V(X - 0.6785f, 1.50f - i * 0.02f, 30.36f + i * 0.14f), Vector3.left, 0.09f, 0.13f, 0.25f * i, 0.5f, 0.25f * i + 0.25f, 1f);
            // the table
            m.Cushion(cushionR, V(1.35f, 0.745f, 29.0f), V(1.0f, 0.045f, 1.5f), Quaternion.identity, 0.10f, 32, 8); m.Tube(brushed, new[] { V(1.35f, 0.03f, 28.6f), V(1.35f, 0.72f, 28.6f) }, 0.035f, 12); m.Tube(brushed, new[] { V(1.35f, 0.03f, 29.4f), V(1.35f, 0.72f, 29.4f) }, 0.035f, 12); foreach (var z in new[] { 28.6f, 29.4f }) m.Cyl(black, V(1.35f, 0f, z), 0.24f, 0.03f, 24, true);
            Chair(m, V(0.62f, 0, 28.65f), 84f, leather); Chair(m, V(0.55f, 0, 29.35f), 112f, leather); Chair(m, V(2.12f, 0, 28.7f), -92f, leather); Chair(m, V(2.30f, 0, 29.45f), -122f, leather);
            Mug(m, white, V(1.12f, 0.768f, 28.62f), 10f); Mug(m, enamelRed, V(1.62f, 0.768f, 29.2f), 200f); for (int i = 0; i < 19; i++) m.BoxTurned(V(1.32f + Q(-0.20f, 0.20f), 0.7695f + i * 0.0003f, 28.95f + Q(-0.26f, 0.26f)), V(0.063f, 0.0006f, 0.088f), Q(0, 360f), i % 6 == 0 ? enamelRed : white); m.Cyl(paperY, V(1.2f, 0.768f, 29.5f), 0.15f, 0.012f, 24, true); m.Cushion(oak, V(1.17f, 0.80f, 29.50f), V(0.09f, 0.05f, 0.17f), Quaternion.Euler(0, 40f, 0), 0.6f, 14, 8); Papers(m, V(1.58f, 0.768f, 28.6f), 4, 70f);

            // ---- the signal room: the diagram over the desk, levers, the relay racks
            const float DZ = B - 0.02f; m.Box(V(-2.45f, 1.28f, DZ - 0.08f), V(2.45f, 2.52f, DZ), steelDark); PanelN(m, trackBoard, V(0, 1.90f, DZ - 0.083f), Vector3.back, 4.72f, 1.18f); foreach (var y in new[] { 1.28f, 2.49f }) m.Box(V(-2.48f, y, DZ - 0.10f), V(2.48f, y + 0.03f, DZ), brass);
            m.Box(V(-2.3f, 0, DZ - 0.72f), V(-0.55f, 0.72f, DZ), enamel); m.Box(V(0.55f, 0, DZ - 0.72f), V(2.3f, 0.72f, DZ), enamel); m.Box(V(-2.34f, 0.72f, DZ - 0.80f), V(2.34f, 0.76f, DZ), oakDark); { var q = Quaternion.Euler(-28f, 0, 0); var c = V(0, 0.90f, DZ - 0.30f); BoxQ(m, c, V(4.5f, 0.03f, 0.42f), q, steel); m.Box(V(-2.25f, 0.76f, DZ - 0.14f), V(2.25f, 1.0f, DZ), steelDark); for (int i = 0; i < 44; i++) for (int k = 0; k < 4; k++) { if (Q(0, 1) < 0.14f) continue; var p = c + q * V(-2.1f + i * 0.098f, 0.016f, -0.15f + k * 0.095f); float r = Q(0, 1); BoxQ(m, p, V(0.030f, 0.014f, 0.030f), q, r < 0.10f ? lensRed : r < 0.24f ? lensGreen : r < 0.45f ? white : r < 0.6f ? enamelRed : black); } }
            Phone(m, V(-1.95f, 0.76f, DZ - 0.62f), 200f, enamelRed); Phone(m, V(-1.62f, 0.76f, DZ - 0.63f), 176f, black); Papers(m, V(0.35f, 0.76f, DZ - 0.62f), 7, 88f); Mug(m, white, V(0.85f, 0.76f, DZ - 0.66f), 30f); m.Box(V(1.5f, 0.76f, DZ - 0.70f), V(1.9f, 0.80f, DZ - 0.44f), enamel);
            Swivel(m, V(0.15f, 0, B - 1.32f), 12f, leather);
            // levers in their frame along the east wall, each with a coloured handle and its brass plate, four of them thrown
            m.Box(V(X - 0.62f, 0, 32.0f), V(X, 0.34f, 34.7f), steelDark); m.Box(V(X - 0.66f, 0.34f, 31.97f), V(X, 0.38f, 34.73f), brass);
            for (int i = 0; i < 13; i++) { float z = 32.16f + i * 0.198f, t = i == 3 || i == 4 || i == 8 || i == 11 ? 24f : -9f; var q = Quaternion.Euler(0, 0, t); var b0 = V(X - 0.32f, 0.36f, z); var c = i % 5 == 0 ? enamelRed : i % 5 == 1 ? enamelRed : i % 5 == 2 ? black : i % 5 == 3 ? cushionR : paperY; m.Tube(c, new[] { b0, b0 + q * V(0, 0.68f, 0) }, 0.016f, 8); m.Tube(brushed, new[] { b0 + q * V(0, 0.68f, 0), b0 + q * V(0, 0.92f, 0) }, 0.013f, 8); m.Tube(brushed, new[] { b0 + q * V(-0.035f, 0.62f, 0), b0 + q * V(-0.045f, 0.84f, 0) }, 0.006f, 6); m.Box(V(X - 0.665f, 0.20f, z - 0.05f), V(X - 0.62f, 0.27f, z + 0.05f), paperM); m.Box(V(X - 0.42f, 0.381f, z - 0.012f), V(X - 0.16f, 0.383f, z + 0.012f), black); }
            // relays along the west wall and wires out of them
            for (int i = 0; i < 4; i++)
            {
                float z = 32.1f + i * 0.92f; m.Box(V(-X, 0f, z - 0.44f), V(-X + 0.42f, 2.2f, z + 0.44f), steelDark);
                for (int r = 0; r < 7; r++) for (int c = 0; c < 6; c++) { float zz = z - 0.35f + c * 0.14f, y = 0.24f + r * 0.27f; m.Box(V(-X + 0.42f, y, zz - 0.055f), V(-X + 0.50f, y + 0.20f, zz + 0.055f), black); m.Box(V(-X + 0.50f, y + 0.02f, zz - 0.045f), V(-X + 0.503f, y + 0.18f, zz + 0.045f), (r * 5 + c + i) % 7 == 0 ? brass : (r + c + i) % 4 == 0 ? enamelCream : dimGlass); if (Q(0, 1) < 0.30f) m.Box(V(-X + 0.503f, y + 0.15f, zz - 0.010f), V(-X + 0.507f, y + 0.17f, zz + 0.010f), Q(0, 1) < 0.3f ? lensRed : lensGreen); }
                for (int k = 0; k < 6; k++) m.Tube(k % 3 == 0 ? cableRed : cable, new[] { V(-X + 0.08f + k * 0.055f, 2.2f, z - 0.1f), V(-X + 0.08f + k * 0.055f, 2.40f, z), V(-X + 0.08f + k * 0.055f, 2.62f, z + 0.12f) }, 0.014f, 6);
            }
            m.Box(V(-X, 2.62f, PZ + 0.05f), V(-X + 0.46f, 2.65f, B), steelDark);

            m.Box(V(X - 0.16f, 1.38f, 34.9f), V(X, 2.1f, 35.4f), steel); PanelN(m, voltage, V(X - 0.166f, 1.78f, 35.15f), Vector3.left, 0.32f, 0.24f); PanelN(m, third, V(X - 0.008f, 1.75f, 32.5f), Vector3.left, 0.5f, 0.375f); PanelN(m, tracks, V(X - 0.008f, 1.75f, 33.3f), Vector3.left, 0.5f, 0.375f); PanelN(m, notice, V(X - 0.008f, 1.75f, 34.0f), Vector3.left, 0.3f, 0.4f);
            K.Put("Crew room things", m, V(0, 1.1f, 31f), g, MapKit.Col.Mesh, 1.3f);
            K.Model("korean_fire_extinguisher_01", V(3.35f, 0, 27.2f), 270, 0.55f, g, MapKit.Col.Box); K.Model("metal_tool_chest", V(1.05f, 0, 32.0f), 0, 0.72f, g, MapKit.Col.Box); K.Model("trashbag", V(2.85f, 0, 31.15f), 40, 0.42f, g, MapKit.Col.Box);

            // their lamps: an enamel shade over the table, a green one over the desk
            var sh = new MB(K); var on = new MB(K);
            foreach (var (c, mt) in new[] { (V(1.35f, 2.02f, 29.0f), enamelRed), (V(0f, 2.62f, 33.6f), enamel) }) { sh.Tube(cable, new[] { c + V(0, 0.24f, 0), V(c.x, H, c.z) }, 0.007f, 6); Lathe(sh, mt, c, new[] { (0.235f, 0f), (0.225f, 0.03f), (0.12f, 0.12f), (0.05f, 0.17f), (0.045f, 0.24f), (0f, 0.25f) }, 28, true, white); on.Ball(lampWarm, c + V(0, 0.055f, 0), 0.052f, 14, 8); on.Halo(K.Air("crew", new Color(1f, 0.80f, 0.52f) * 0.12f), c + V(0, 0.02f, 0), 0.62f); }
            K.Put("Crew lamp shades", sh, V(1f, 2.4f, 31f), g, MapKit.Col.None, 0.5f, shadows: false); K.Put("Crew lamps on", on, V(1f, 2.4f, 31f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false);
        }

        // the rooms' lamps (out of Lights): the hall's globes, booth, stand, crew and signal room
        static void RoomLights(Transform g)
        {
            var glo = new Color(1f, 0.86f, 0.62f);
            Light Dn(string n, Vector3 p, float k, float range, bool live, bool shadow, Color c, float spot = 164f, float bounce = 1.35f) { var l = K.Lamp(n, LightType.Spot, p, Quaternion.LookRotation(Vector3.down, Vector3.forward), c, k, range, spot, shadow, realtime: live, parent: g, bounce: bounce); if (live) Pixel(l); return l; }
            foreach (var x in new[] { -5.3f, 0f, 5.3f }) for (float z = -21.6f; z < -5f; z += 3.6f)
            {
                if (x < 0 && z > -19.8f && z < -16.2f) continue; if (x == 0f && z > -19f && z < -16.8f) continue; bool sh = x == 0f && z < -21f, live = sh || (Mathf.Abs(z + 10.8f) < 0.1f && x != 0f);
                Dn("Globe", V(x, MF + 2.10f, z), sh ? 1.7f : live ? 1.45f : 1.25f, live ? 9f : 7.5f, live, sh, glo);
                K.Lamp("Globe glow", LightType.Point, V(x, MF + 2.14f, z), Quaternion.identity, glo, 0.50f, 3.6f, realtime: false, parent: g);
            }
            K.Lamp("Booth light", LightType.Point, V(-6.4f, MF + 2.25f, -18.9f), Quaternion.identity, new Color(1f, 0.84f, 0.58f), 1.0f, 5f, realtime: false, parent: g, bounce: 1.2f); K.Lamp("Booth desk lamp", LightType.Spot, V(-7.12f, MF + 1.33f, -20.12f), Quaternion.LookRotation(Vector3.down, Vector3.forward), new Color(1f, 0.8f, 0.5f), 1.3f, 1.8f, 110f, realtime: false, parent: g);
            K.Lamp("Kiosk lamp", LightType.Point, V(6.6f, MF + 2.1f, -11.6f), Quaternion.identity, new Color(1f, 0.88f, 0.66f), 0.95f, 4.2f, realtime: false, parent: g, bounce: 1.2f); K.Lamp("Kiosk lamp 2", LightType.Point, V(6.6f, MF + 2.1f, -10.1f), Quaternion.identity, new Color(1f, 0.88f, 0.66f), 0.95f, 4.2f, realtime: false, parent: g, bounce: 1.2f); K.Lamp("Photo glow", LightType.Point, V(-WX + 0.45f, MF + 1.4f, -9.5f), Quaternion.identity, new Color(1f, 0.92f, 0.76f), 0.8f, 2.2f, realtime: false, parent: g); K.Lamp("Header glow", LightType.Point, V(0, MF + 1.9f, -18f), Quaternion.identity, glo, 0.6f, 3.4f, realtime: false, parent: g);
            foreach (var (p, n) in new[] { (V(3.5f, MF + 2.3f, Z0 + 0.35f), 1), (V(-3.0f, MF + 2.3f, Z0 + 0.35f), 1), (V(5.35f, MF + 2.3f, Z0 + 0.35f), 1), (V(-WX + 0.35f, MF + 2.3f, -14.9f), 1), (V(WX - 0.35f, MF + 2.3f, -14.4f), 1), (V(WX - 0.35f, MF + 2.3f, -7.0f), 1), (V(-WX + 0.35f, MF + 2.3f, -6.6f), 1) }) K.Lamp("Picture lamp", LightType.Point, p, Quaternion.identity, glo, 0.38f, 1.9f, realtime: false, parent: g);
            Dn("Crew room light", V(1.35f, 2.0f, 29.0f), 2.1f, 7f, true, true, new Color(1f, 0.84f, 0.60f), 142f, 1.5f); K.Lamp("Crew glow", LightType.Point, V(1.35f, 2.35f, 29.0f), Quaternion.identity, new Color(1f, 0.84f, 0.62f), 0.6f, 5f, realtime: false, parent: g, bounce: 1.2f); K.Lamp("Couch glow", LightType.Point, V(-2.0f, 2.2f, 29.4f), Quaternion.identity, new Color(1f, 0.84f, 0.62f), 0.55f, 4f, realtime: false, parent: g, bounce: 1.2f);
            Dn("Signal room light", V(0f, 2.58f, 33.6f), 1.5f, 6.5f, true, false, new Color(1f, 0.90f, 0.72f), 140f, 1.3f); K.Lamp("Diagram glow", LightType.Point, V(0f, 1.9f, 35.1f), Quaternion.identity, new Color(0.55f, 1f, 0.68f), 0.4f, 3f, realtime: false, parent: g); K.Lamp("Relay glow", LightType.Point, V(-2.8f, 1.4f, 33.6f), Quaternion.identity, new Color(1f, 0.42f, 0.28f), 0.3f, 2.2f, realtime: false, parent: g);
        }
    }
}
