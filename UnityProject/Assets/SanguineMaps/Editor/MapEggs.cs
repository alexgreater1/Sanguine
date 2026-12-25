using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (184, owner: "one last easter egg to each map, a little harder to find, but funny or cool in some way") One each, in a bundle of their own (sanguine_eggs.bundle), so no map has to be baked
    /// for them: the prefab "Eggs" holds a group a map ("Egg gasstation" ..), in that map's own metres; the game side (FlowCore.Eggs.cs) puts the group in and moves what moves by its name.
    ///   gasstation      a saucer taking a cow up off the dark road            Saucer (Rim, Beam), Cow
    ///   slaughterhouse  a rubber chicken among the carcasses                    Chicken (Touch chicken)
    ///   factory         a thumb up out of the molten metal                     Thumb
    ///   construction    five of them at lunch on a girder, legs over the edge  Lunch (Worker head 0..4)
    ///   subway          a rat with a slice of pizza                            Rat (Slice)
    ///   morgue          a certain board game                                   Board (Nose)
    ///   snow            the yeti                                               Yeti
    /// Not baked: `_Ambient` is their light (as other loose things), besides the map's own lamps.
    /// bench: SanguineMaps.MapEggs.Run
    /// </summary>
    public static class MapEggs
    {
        static MapKit K;
        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static readonly Quaternion No = Quaternion.identity;

        // an egg shape, smooth, turned by q
        static void Ell(MB mb, Material m, Vector3 c, Vector3 r, Quaternion q, int seg = 20, int rows = 12)
        {
            int o = mb.V.Count; var tr = mb.Sub(m);
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= seg; i++)
            {
                float a = i * 6.2831853f / seg, b = (j / (float)rows - 0.5f) * Mathf.PI; var n = V(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b));
                mb.V.Add(c + q * Vector3.Scale(n, r)); mb.N.Add((q * V(n.x / r.x, n.y / r.y, n.z / r.z)).normalized); mb.U.Add(V2(i / (float)seg, j / (float)rows));
            }
            for (int j = 0; j < rows; j++) for (int i = 0; i < seg; i++) { int p = o + j * (seg + 1) + i, k = p + seg + 1; tr.Add(p); tr.Add(k); tr.Add(p + 1); tr.Add(p + 1); tr.Add(k); tr.Add(k + 1); }
        }
        static void Tube(MB mb, Material m, float r, params Vector3[] p) => mb.Tube(m, p, r, 10);
        // a limb: a tube with round ends
        static void Limb(MB mb, Material m, float r, params Vector3[] p) { mb.Tube(m, p, r, 12); Ell(mb, m, p[0], Vector3.one * r, No, 12, 8); Ell(mb, m, p[^1], Vector3.one * r, No, 12, 8); for (int i = 1; i + 1 < p.Length; i++) Ell(mb, m, p[i], Vector3.one * (r * 1.01f), No, 12, 8); }
        static GameObject Put(string name, MB mb, Vector3 pivot, Transform parent, Color amb, MapKit.Col col = MapKit.Col.None, bool shadows = true) => K.Put(name, mb, pivot, parent, col, 1f, shadows, false, amb);
        static Transform Group(string name) { var t = new GameObject(name).transform; t.SetParent(K.Root, false); return t; }

        // a cow's head looking along +z, its middle at c
        static void CowHead(MB m, Vector3 c, Material white, Material blackM, Material pink, Material horn, Material eyeW)
        {
            Ell(m, white, c, V(0.135f, 0.15f, 0.17f), No); Ell(m, white, c + V(0, -0.05f, 0.15f), V(0.10f, 0.095f, 0.13f), No); Ell(m, pink, c + V(0, -0.075f, 0.235f), V(0.105f, 0.075f, 0.075f), No);
            Ell(m, blackM, c + V(0.06f, 0.045f, 0.035f), V(0.085f, 0.105f, 0.115f), No);
            foreach (var s in new[] { -1f, 1f })
            {
                Ell(m, eyeW, c + V(s * 0.075f, 0.055f, 0.125f), V(0.034f, 0.040f, 0.026f), No, 14, 9); Ell(m, blackM, c + V(s * 0.077f, 0.052f, 0.146f), V(0.016f, 0.021f, 0.010f), No, 12, 8);
                Ell(m, blackM, c + V(s * 0.035f, -0.065f, 0.300f), V(0.014f, 0.018f, 0.010f), No, 10, 6);
                Ell(m, s > 0 ? blackM : white, c + V(s * 0.20f, 0.045f, -0.01f), V(0.095f, 0.042f, 0.022f), Quaternion.Euler(0, 0, s * -16f), 14, 8);
                m.Tube(horn, new[] { c + V(s * 0.07f, 0.12f, 0f), c + V(s * 0.12f, 0.17f, 0f), c + V(s * 0.125f, 0.225f, 0.01f) }, 0.018f, 8);
            }
        }

        static void Build()
        {
            var white = K.Plain("egg_white", new Color(0.86f, 0.85f, 0.82f), 0.25f); var blackM = K.Plain("egg_black", new Color(0.045f, 0.042f, 0.042f), 0.3f); var pink = K.Plain("egg_pink", new Color(0.86f, 0.52f, 0.50f), 0.4f);
            var horn = K.Plain("egg_horn", new Color(0.72f, 0.64f, 0.48f), 0.4f); var eyeW = K.Plain("egg_eye", new Color(0.93f, 0.92f, 0.88f), 0.8f); var steel = K.Plain("egg_steel", new Color(0.55f, 0.57f, 0.60f), 0.8f, 0.7f);
            var cloth = K.Plain("egg_apron", new Color(0.88f, 0.86f, 0.80f), 0.1f); var blood = K.Plain("egg_blood", new Color(0.30f, 0.012f, 0.010f), 0.75f); var wood = K.Plain("egg_wood", new Color(0.30f, 0.18f, 0.09f), 0.3f);
            var skin = K.Plain("egg_skin", new Color(0.85f, 0.67f, 0.55f), 0.35f);

            // ---- the gas station: the saucer over the road (its own middle; the game side puts it out there), the cow
            {
                var g = Group("Egg gasstation"); var amb = new Color(0.10f, 0.11f, 0.13f);
                var hull = K.Plain("egg_hull", new Color(0.42f, 0.45f, 0.48f), 0.75f, 0.5f); var dome = K.Glow("egg_dome", new Color(0.2f, 0.5f, 0.35f), new Color(0.25f, 0.95f, 0.55f), bakes: false); var under = K.Glow("egg_under", new Color(0.4f, 0.7f, 0.5f), new Color(0.9f, 2.2f, 1.2f), bakes: false);
                var red = K.Glow("egg_red", new Color(0.7f, 0.2f, 0.1f), new Color(2.4f, 0.45f, 0.15f), bakes: false); var amber = K.Glow("egg_amber", new Color(0.7f, 0.6f, 0.2f), new Color(2.2f, 1.5f, 0.3f), bakes: false);
                var s = new GameObject("Saucer").transform; s.SetParent(g, false);
                var m = new MB(K); Ell(m, hull, V(0, 0, 0), V(3.4f, 0.52f, 3.4f), No, 48, 14); Ell(m, hull, V(0, -0.22f, 0), V(1.9f, 0.46f, 1.9f), No, 40, 12); Ell(m, dome, V(0, 0.38f, 0), V(1.25f, 0.85f, 1.25f), No, 32, 14); m.Disc(under, V(0, -0.69f, 0), 0.85f, 32, false); m.Halo(K.Air("egg_dome", new Color(0.10f, 0.42f, 0.24f)), V(0, 0.5f, 0), 3.4f);
                Put("Hull", m, Vector3.zero, s, amb);
                var r = new MB(K); for (int i = 0; i < 14; i++) { float a = i * 6.2831853f / 14; var c = V(Mathf.Cos(a) * 3.12f, -0.16f, Mathf.Sin(a) * 3.12f); Ell(r, i % 2 == 0 ? red : amber, c, V(0.17f, 0.12f, 0.17f), No, 12, 8); } Put("Rim", r, Vector3.zero, s, amb, MapKit.Col.None, false);
                var b = new MB(K); b.Shaft(K.Air("egg_beam", new Color(0.35f, 1.0f, 0.6f), true), V(0, -0.7f, 0), 0.8f, V(0, -9.2f, 0), 2.1f); b.Halo(K.Air("egg_foot", new Color(0.12f, 0.40f, 0.24f)), V(0, -9.0f, 0), 3.0f); Put("Beam", b, Vector3.zero, s, amb, MapKit.Col.None, false);
                var cw = new MB(K); Ell(cw, white, V(0, 1.02f, 0), V(0.34f, 0.38f, 0.78f), No, 28, 16); foreach (var (c, q, e) in new[] { (V(0.17f, 1.16f, 0.20f), V(0.20f, 0.24f, 0.30f), 10f), (V(-0.16f, 1.10f, -0.32f), V(0.205f, 0.25f, 0.28f), -14f), (V(0.12f, 1.02f, -0.52f), V(0.225f, 0.20f, 0.17f), 20f), (V(-0.18f, 1.02f, 0.40f), V(0.16f, 0.17f, 0.17f), 0f) }) Ell(cw, blackM, c, q, Quaternion.Euler(0, e, 0));
                Ell(cw, pink, V(0, 0.68f, -0.32f), V(0.15f, 0.12f, 0.17f), No); foreach (var x in new[] { -0.2f, 0.2f }) foreach (var z in new[] { -0.55f, 0.5f }) { Limb(cw, white, 0.075f, V(x, 0.85f, z), V(x, 0.45f, z + 0.02f), V(x, 0.10f, z)); Ell(cw, blackM, V(x, 0.05f, z + 0.01f), V(0.08f, 0.055f, 0.09f), No, 12, 8); }
                Limb(cw, white, 0.17f, V(0, 1.15f, 0.62f), V(0, 1.38f, 0.86f)); CowHead(cw, V(0, 1.45f, 0.98f), white, blackM, pink, horn, eyeW); Tube(cw, white, 0.02f, V(0, 1.2f, -0.76f), V(0.05f, 1.0f, -0.90f), V(0.02f, 0.7f, -0.88f)); Ell(cw, blackM, V(0.02f, 0.64f, -0.88f), V(0.04f, 0.09f, 0.04f), No, 12, 8);
                Put("Cow", cw, V(0, 0, 0), g, new Color(0.22f, 0.30f, 0.26f));
            }
            // ---- the slaughterhouse: a rubber chicken by its feet among the carcasses (185, owner on the cow in an apron that stood about: "very noticeable"); 0 = where it is hooked
            {
                var g = Group("Egg slaughterhouse"); var amb = new Color(0.115f, 0.11f, 0.105f); var m = new MB(K);
                var rub = K.Plain("egg_rubber", new Color(0.80f, 0.62f, 0.20f), 0.55f); var red = K.Plain("egg_comb", new Color(0.62f, 0.05f, 0.04f), 0.5f); var beak = K.Plain("egg_beak", new Color(0.78f, 0.30f, 0.05f), 0.5f); var str = K.Plain("egg_string", new Color(0.55f, 0.50f, 0.40f), 0.05f);
                Tube(m, str, 0.0035f, V(0, 1.16f, 0), V(0, 0.02f, 0)); m.Tube(str, new[] { V(-0.025f, -0.02f, 0), V(0, 0.02f, 0), V(0.025f, -0.02f, 0) }, 0.004f, 6);
                foreach (var s in new[] { -1f, 1f }) { Limb(m, beak, 0.008f, V(s * 0.012f, -0.02f, 0), V(s * 0.022f, -0.10f, 0.006f)); for (int i = -1; i <= 1; i++) Limb(m, beak, 0.0055f, V(s * 0.012f, -0.015f, 0), V(s * 0.012f + i * 0.022f, 0.022f, 0.016f)); Limb(m, rub, 0.021f, V(s * 0.024f, -0.10f, 0.005f), V(s * 0.034f, -0.17f, 0)); Ell(m, rub, V(s * 0.072f, -0.27f, 0.004f), V(0.016f, 0.066f, 0.036f), Quaternion.Euler(0, 0, s * 12f), 16, 10); }
                Ell(m, rub, V(0, -0.225f, 0), V(0.066f, 0.105f, 0.058f), No, 26, 16); Ell(m, rub, V(0, -0.145f, -0.045f), V(0.030f, 0.032f, 0.030f), No, 14, 9);
                Tube(m, rub, 0.027f, V(0, -0.29f, 0.004f), V(0, -0.36f, 0.012f), V(0.004f, -0.44f, 0.008f)); Ell(m, rub, V(0.004f, -0.475f, 0.012f), V(0.036f, 0.044f, 0.038f), No, 20, 12);
                for (int i = 0; i < 4; i++) Ell(m, red, V(0.004f, -0.512f + 0.010f * i, -0.004f - 0.014f * i), V(0.006f, 0.016f, 0.013f), No, 10, 7); Ell(m, red, V(0.004f, -0.445f, 0.050f), V(0.010f, 0.020f, 0.009f), No, 10, 7);
                // (its beak wide open, seen from the front: upper half, lower half, the dark between)
                Ell(m, beak, V(0.004f, -0.492f, 0.062f), V(0.013f, 0.008f, 0.026f), Quaternion.Euler(24, 0, 0), 14, 9); Ell(m, beak, V(0.004f, -0.463f, 0.058f), V(0.012f, 0.007f, 0.022f), Quaternion.Euler(-24, 0, 0), 14, 9); Ell(m, blackM, V(0.004f, -0.477f, 0.044f), V(0.010f, 0.012f, 0.012f), No, 10, 7);
                foreach (var s in new[] { -1f, 1f }) { Ell(m, eyeW, V(0.004f + s * 0.024f, -0.492f, 0.034f), V(0.012f, 0.013f, 0.010f), No, 12, 8); Ell(m, blackM, V(0.004f + s * 0.028f, -0.492f, 0.0425f), V(0.0045f, 0.005f, 0.003f), No, 8, 6); }
                var ch = Put("Chicken", m, V(0, 1.16f, 0), g, amb, MapKit.Col.None); var tc = new GameObject("Touch chicken"); tc.transform.SetParent(ch.transform, false); var bc = tc.AddComponent<BoxCollider>(); bc.center = V(0, -1.45f, 0); bc.size = V(0.17f, 0.50f, 0.16f);
            }
            // ---- the steel works: the arm (its elbow at 0, up), thumb up
            {
                var g = Group("Egg factory"); var m = new MB(K); var hot = K.Glow("egg_hot", new Color(0.30f, 0.12f, 0.06f), new Color(1.5f, 0.42f, 0.08f), bakes: false);
                Limb(m, skin, 0.047f, V(0, 0, 0), V(0, 0.26f, 0)); Ell(m, hot, V(0, 0.02f, 0), V(0.056f, 0.05f, 0.056f), No); Ell(m, skin, V(0.004f, 0.330f, 0.030f), V(0.034f, 0.058f, 0.060f), No);      // (a fist bent forward at the wrist, its fingers one over another, the thumb straight up off it)
                for (int i = 0; i < 4; i++) { float y = 0.284f + i * 0.0275f; Limb(m, skin, 0.0150f, V(0.022f, y, 0.055f), V(0.020f, y, 0.100f), V(-0.026f, y, 0.104f), V(-0.034f, y, 0.062f)); }
                Limb(m, skin, 0.0205f, V(0f, 0.355f, 0.015f), V(-0.004f, 0.405f, 0.030f), V(-0.002f, 0.462f, 0.018f)); Put("Thumb", m, V(0, 0, 0), g, new Color(0.95f, 0.55f, 0.28f), MapKit.Col.None, false);
            }
            // ---- the building site: lunch on a girder off the top floor's north edge, looking out (+z)
            {
                var g = Group("Egg construction"); var amb = new Color(0.44f, 0.46f, 0.50f); var rust = K.Plain("egg_rust", new Color(0.34f, 0.15f, 0.08f), 0.25f, 0.2f); var jean = K.Plain("egg_jean", new Color(0.13f, 0.18f, 0.30f), 0.1f); var bootM = K.Plain("egg_boot", new Color(0.22f, 0.13f, 0.07f), 0.3f); var bread = K.Plain("egg_bread", new Color(0.80f, 0.62f, 0.36f), 0.2f); var paper = K.Plain("egg_paper", new Color(0.80f, 0.79f, 0.74f), 0.05f); var tin = K.Plain("egg_tin", new Color(0.20f, 0.32f, 0.52f), 0.6f, 0.2f);
                var l = new GameObject("Lunch").transform; l.SetParent(g, false); const float z = 27.02f, y = 7.15f; var bm = new MB(K);
                void IBeam(Vector3 a, Vector3 b, bool alongX) { var w = alongX ? V(0, 0, 0.11f) : V(0.11f, 0, 0); var t = alongX ? V(0, 0, 0.012f) : V(0.012f, 0, 0); bm.Box(V(a.x, a.y, a.z) - w, V(b.x, a.y + 0.018f, b.z) + w, rust); bm.Box(V(a.x, b.y - 0.018f, a.z) - w, V(b.x, b.y, b.z) + w, rust); bm.Box(V(a.x, a.y, a.z) - t, V(b.x, b.y, b.z) + t, rust); }
                IBeam(V(-0.5f, y - 0.22f, z), V(5.7f, y, z), true); foreach (var x in new[] { 0.1f, 5.1f }) IBeam(V(x, 6.75f, 24.9f), V(x, 6.93f, 27.2f), false); Put("Girder", bm, V(2.6f, 7f, 27f), l, amb, MapKit.Col.Mesh);
                var hats = new[] { new Color(0.86f, 0.62f, 0.05f), new Color(0.82f, 0.82f, 0.80f), new Color(0.80f, 0.28f, 0.05f), new Color(0.12f, 0.30f, 0.62f), new Color(0.86f, 0.62f, 0.05f) }; var shirts = new[] { new Color(0.42f, 0.10f, 0.08f), new Color(0.70f, 0.68f, 0.60f), new Color(0.75f, 0.35f, 0.05f), new Color(0.15f, 0.28f, 0.20f), new Color(0.30f, 0.32f, 0.36f) };
                for (int i = 0; i < 5; i++)
                {
                    float x = 0.55f + i * 1.02f; var m = new MB(K); var sh = K.Plain($"egg_shirt{i}", shirts[i], 0.1f); var ht = K.Plain($"egg_hat{i}", hats[i], 0.6f); float lean = i % 2 == 0 ? 0.02f : -0.02f;
                    foreach (var s in new[] { -0.09f, 0.09f }) { float sw = 0.05f * ((i * 7 + (s > 0 ? 3 : 0)) % 5 - 2); Limb(m, jean, 0.068f, V(x + s, y + 0.08f, z - 0.05f), V(x + s * 1.15f, y + 0.07f, z + 0.36f), V(x + s * 1.1f, y - 0.32f, z + 0.38f + sw)); Ell(m, bootM, V(x + s * 1.1f, y - 0.37f, z + 0.43f + sw), V(0.055f, 0.05f, 0.12f), No, 14, 8); }
                    Ell(m, sh, V(x + lean, y + 0.36f, z - 0.06f), V(0.185f, 0.31f, 0.125f), No, 22, 14); Limb(m, skin, 0.05f, V(x + lean, y + 0.60f, z - 0.05f), V(x + lean, y + 0.70f, z - 0.04f));
                    foreach (var s in new[] { -1f, 1f }) { var hand = V(x + s * 0.07f, y + 0.30f + (s > 0 ? 0.10f : 0f), z + 0.25f); Limb(m, sh, 0.05f, V(x + s * 0.18f, y + 0.55f, z - 0.05f), V(x + s * 0.23f, y + 0.30f, z + 0.03f)); Limb(m, skin, 0.036f, V(x + s * 0.23f, y + 0.30f, z + 0.03f), hand); Ell(m, skin, hand, V(0.045f, 0.045f, 0.05f), No, 12, 8); }
                    var h = V(x + 0.03f, y + 0.41f, z + 0.29f); if (i % 3 == 0) { m.Box(h + V(-0.06f, 0, -0.05f), h + V(0.06f, 0.018f, 0.05f), bread); m.Box(h + V(-0.055f, 0.018f, -0.047f), h + V(0.055f, 0.03f, 0.047f), pink); m.Box(h + V(-0.06f, 0.03f, -0.05f), h + V(0.06f, 0.05f, 0.05f), bread); } else if (i % 3 == 1) m.Cyl(steel, h, 0.032f, 0.18f, 14, true, true); else m.Box(h + V(-0.24f, -0.05f, 0.02f), h + V(0.18f, 0.24f, 0.026f), paper);
                    if (i < 4) { m.Box(V(x + 0.40f, y, z - 0.07f), V(x + 0.62f, y + 0.13f, z + 0.07f), tin); Tube(m, steel, 0.006f, V(x + 0.46f, y + 0.13f, z), V(x + 0.47f, y + 0.17f, z), V(x + 0.55f, y + 0.17f, z), V(x + 0.56f, y + 0.13f, z)); }
                    Put($"Worker {i}", m, V(x, y, z), l, amb);
                    // his head, about the top of his neck: it turns
                    var c = V(x + lean, y + 0.72f, z - 0.03f); var hd = new MB(K); Ell(hd, skin, c + V(0, 0.10f, 0.01f), V(0.088f, 0.125f, 0.105f), No, 24, 16); hd.Box(c + V(-0.080f, 0.108f, 0.060f), c + V(0.080f, 0.136f, 0.126f), blackM); Ell(hd, ht, c + V(0, 0.165f, 0.0f), V(0.115f, 0.095f, 0.135f), No, 24, 14); hd.Cyl(ht, c + V(0, 0.150f, 0.015f), 0.140f, 0.010f, 26, true, true); Put($"Worker head {i}", hd, c, l, amb);
                }
            }
            // ---- the subway: the rat, running along +z, its feet at 0; the slice in its teeth, dragged behind its nose
            {
                var g = Group("Egg subway"); var amb = new Color(0.24f, 0.22f, 0.20f); var fur = K.Plain("egg_fur", new Color(0.20f, 0.17f, 0.15f), 0.15f); var tail = K.Plain("egg_tail", new Color(0.55f, 0.36f, 0.34f), 0.3f); var m = new MB(K);
                Ell(m, fur, V(0, 0.052f, -0.02f), V(0.040f, 0.043f, 0.085f), No); Ell(m, fur, V(0, 0.058f, 0.075f), V(0.026f, 0.026f, 0.045f), Quaternion.Euler(12, 0, 0)); Ell(m, pink, V(0, 0.052f, 0.121f), V(0.007f, 0.006f, 0.006f), No, 10, 6);
                foreach (var s in new[] { -1f, 1f }) { Ell(m, tail, V(s * 0.022f, 0.086f, 0.058f), V(0.015f, 0.017f, 0.005f), No, 12, 8); Ell(m, blackM, V(s * 0.019f, 0.066f, 0.095f), V(0.005f, 0.006f, 0.005f), No, 8, 6); foreach (var q in new[] { -0.06f, 0.035f }) Limb(m, fur, 0.010f, V(s * 0.028f, 0.035f, q), V(s * 0.032f, 0.008f, q + 0.012f)); }
                Tube(m, tail, 0.0055f, V(0, 0.045f, -0.10f), V(0.012f, 0.022f, -0.15f), V(-0.012f, 0.010f, -0.21f), V(0.010f, 0.008f, -0.27f)); Put("Rat", m, V(0, 0, 0), g, amb);
                var crust = K.Plain("egg_crust", new Color(0.62f, 0.38f, 0.14f), 0.3f); var cheese = K.Plain("egg_cheese", new Color(0.92f, 0.66f, 0.20f), 0.55f); var pep = K.Plain("egg_pep", new Color(0.55f, 0.08f, 0.04f), 0.5f); var p = new MB(K);
                Vector3 a = V(0, 0.012f, 0), b = V(-0.085f, 0.012f, -0.20f), c = V(0.085f, 0.012f, -0.20f), u = V(0, 0.010f, 0); p.Tri(cheese, a + u, c + u, b + u, V2(0, 0), V2(1, 0), V2(0, 1)); p.Tri(crust, a, b, c, V2(0, 0), V2(1, 0), V2(0, 1)); p.Quad(crust, a, a + u, b + u, b, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); p.Quad(crust, c, c + u, a + u, a, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                Limb(p, crust, 0.017f, b + u * 0.6f, c + u * 0.6f); foreach (var (x, z) in new[] { (0.0f, -0.10f), (-0.035f, -0.16f), (0.036f, -0.155f) }) p.Cyl(pep, V(x, 0.022f, z), 0.021f, 0.004f, 14, true); Put("Slice", p, V(0, 0, 0), g, amb);
            }
            // ---- the hospital: the board game (its top at 0.05, seen from +x: his feet to the right); the nose
            {
                var g = Group("Egg morgue"); var amb = new Color(0.44f, 0.42f, 0.42f); var box = K.Plain("egg_box", new Color(0.62f, 0.10f, 0.08f), 0.5f); var pic = K.Sign("egg_cutup", "cutup.png", 0f, bakes: false); var nose = K.Glow("egg_nose", new Color(0.62f, 0.05f, 0.04f), new Color(0.02f, 0f, 0f), bakes: false);
                var bd = new GameObject("Board").transform; bd.SetParent(g, false); var m = new MB(K); m.Box(V(-0.17f, 0f, -0.27f), V(0.17f, 0.05f, 0.27f), box); m.Picture(pic, V(0.165f, 0.0506f, -0.264f), V(-0.165f, 0.0506f, -0.264f), V(-0.165f, 0.0506f, 0.264f), V(0.165f, 0.0506f, 0.264f));
                Tube(m, blackM, 0.003f, V(0.17f, 0.02f, 0.18f), V(0.22f, 0.004f, 0.20f), V(0.25f, 0.004f, 0.12f), V(0.21f, 0.004f, 0.05f)); foreach (var s in new[] { -0.004f, 0.004f }) Tube(m, steel, 0.0025f, V(0.21f, 0.006f, 0.05f), V(0.205f + s, 0.006f, -0.01f), V(0.20f, 0.006f, -0.06f)); Put("Board box", m, V(0, 0, 0), bd, amb, MapKit.Col.None);
                var n = new MB(K); Ell(n, nose, V(0.058f, 0.056f, -0.187f), V(0.013f, 0.013f, 0.013f), No, 16, 10); Put("Nose", n, V(0, 0, 0), bd, amb, MapKit.Col.None, false);
                var tc = new GameObject("Touch board"); tc.transform.SetParent(bd, false); var bc = tc.AddComponent<BoxCollider>(); bc.center = V(0, 0.03f, 0); bc.size = V(0.36f, 0.08f, 0.56f);
            }
            // ---- the ski town: the yeti, facing +z, feet at 0, 2.35 m
            {
                var g = Group("Egg snow"); var amb = new Color(0.40f, 0.50f, 0.72f); var fur = K.Plain("egg_yfur", new Color(0.80f, 0.84f, 0.90f), 0.08f); var face = K.Plain("egg_yface", new Color(0.24f, 0.30f, 0.40f), 0.35f); var tooth = K.Plain("egg_tooth", new Color(0.90f, 0.88f, 0.78f), 0.6f); var m = new MB(K); var rr = new System.Random(11); float R() => (float)rr.NextDouble();
                void Fur(Vector3 c, Vector3 r, Quaternion q, int tufts, float len) { Ell(m, fur, c, r, q, 24, 14); for (int i = 0; i < tufts; i++) { float a = R() * 6.2831f, sb = R() * 2f - 1f, cb = Mathf.Sqrt(1f - sb * sb); var n = V(Mathf.Cos(a) * cb, sb, Mathf.Sin(a) * cb); var p = c + q * Vector3.Scale(n, r); var nn = (q * V(n.x / r.x, n.y / r.y, n.z / r.z)).normalized; var tip = p + nn * (len * 0.35f) + Vector3.down * len * (0.6f + 0.5f * R()); var sd = Vector3.Cross(nn, Vector3.down); if (sd.sqrMagnitude < 0.01f) sd = Vector3.right; sd = sd.normalized * (0.018f + 0.022f * R()); var b0 = p - nn * 0.01f + Vector3.up * 0.02f; int o = m.V.Count; var tr = m.Sub(fur); foreach (var (w, nv) in new[] { (b0 - sd, nn - sd.normalized * 0.5f), (b0 + sd, nn + sd.normalized * 0.5f), (tip, nn + Vector3.down * 0.4f) }) { m.V.Add(w); m.N.Add(nv.normalized); m.U.Add(Vector2.zero); } tr.Add(o); tr.Add(o + 1); tr.Add(o + 2); tr.Add(o); tr.Add(o + 2); tr.Add(o + 1); } }
                Fur(V(0, 1.30f, 0), V(0.46f, 0.62f, 0.36f), No, 420, 0.16f); Fur(V(0, 1.86f, 0.04f), V(0.27f, 0.30f, 0.26f), No, 190, 0.10f); foreach (var s in new[] { -1f, 1f }) { Fur(V(s * 0.22f, 0.46f, 0f), V(0.17f, 0.46f, 0.18f), No, 150, 0.13f); Fur(V(s * 0.22f, 0.09f, 0.10f), V(0.17f, 0.09f, 0.27f), No, 40, 0.05f); Fur(V(s * 0.52f, 1.38f, 0.03f), V(0.14f, 0.40f, 0.15f), Quaternion.Euler(0, 0, s * 14f), 130, 0.13f); Fur(V(s * 0.58f, 0.92f, 0.12f), V(0.12f, 0.36f, 0.13f), Quaternion.Euler(-14, 0, s * -4f), 120, 0.13f); Ell(m, face, V(s * 0.57f, 0.55f, 0.21f), V(0.10f, 0.12f, 0.09f), No); Ell(m, eyeW, V(s * 0.075f, 1.93f, 0.288f), V(0.036f, 0.040f, 0.026f), No, 14, 9); Ell(m, blackM, V(s * 0.072f, 1.927f, 0.311f), V(0.014f, 0.016f, 0.008f), No, 10, 7); Tube(m, face, 0.022f, V(s * 0.02f, 1.978f, 0.300f), V(s * 0.13f, 2.005f, 0.262f)); m.Tube(tooth, new[] { V(s * 0.05f, 1.755f, 0.292f), V(s * 0.052f, 1.80f, 0.306f) }, 0.011f, 7); }
                { int from = m.V.Count; Ell(m, face, V(0, 1.86f, 0.165f), V(0.185f, 0.195f, 0.150f), No); } Ell(m, face, V(0, 1.86f, 0.318f), V(0.042f, 0.030f, 0.022f), No, 12, 8); Tube(m, blackM, 0.011f, V(-0.085f, 1.765f, 0.276f), V(0, 1.752f, 0.302f), V(0.085f, 1.765f, 0.276f)); Put("Yeti", m, V(0, 0, 0), g, amb);
            }
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("BENCH_OUT");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Eggs", "GasStation"); Factory.K = K; var root = new GameObject("Eggs"); K.Root = root.transform; Build(); var sky = K.SkyMat(); AssetDatabase.SaveAssets();
                var prefab = MapBake.SavePrefab(K); MapBake.Bundle(K, "sanguine_eggs.bundle", prefab, sky);
                if (dir == null) return;
                MapBake.BenchQuality(); RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = Color.gray; var l = new GameObject("sun").AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 0.7f; l.transform.rotation = Quaternion.Euler(40, 160, 0);
                foreach (Transform c in root.transform) c.gameObject.SetActive(false);
                void One(string n, Vector3 from, Vector3 at, float fov = 40f, Action pre = null) { var t = root.transform.Find("Egg " + n); t.gameObject.SetActive(true); pre?.Invoke(); MapBake.Shot(dir, n + (File.Exists(Path.Combine(dir, n + ".png")) ? "2" : ""), from, at, fov, 960, 640); t.gameObject.SetActive(false); }
                foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
                One("gasstation", V(5f, -5f, 12f), V(0, -3.5f, 0), 55f, () => root.transform.Find("Egg gasstation/Cow").localPosition = V(0, -7f, 0)); One("gasstation", V(2.2f, -5.4f, 2.6f), V(0, -6f, 0), 45f);
                One("slaughterhouse", V(0.35f, -0.15f, 0.95f), V(0, -0.25f, 0)); One("slaughterhouse", V(-0.7f, -0.3f, 0.25f), V(0, -0.27f, 0)); One("factory", V(0.4f, 0.5f, 1.1f), V(0, 0.25f, 0), 35f);
                One("construction", V(3.2f, 7.9f, 31f), V(2.6f, 7.2f, 27f), 60f); One("construction", V(2.0f, 8.4f, 25.2f), V(2.6f, 7.5f, 27f), 70f); One("subway", V(0.35f, 0.25f, 0.45f), V(0, 0.04f, 0), 40f, () => root.transform.Find("Egg subway/Slice").SetLocalPositionAndRotation(V(0, 0.028f, 0.115f), Quaternion.Euler(-4, 180, 0))); One("morgue", V(0.62f, 0.55f, 0f), V(0, 0.03f, 0), 45f); One("snow", V(1.0f, 1.7f, 4.6f), V(0, 1.15f, 0)); One("snow", V(0.3f, 1.9f, 1.6f), V(0, 1.75f, 0));
            }
            catch (Exception e) { Debug.LogError("BENCH FAILED: " + e); if (Application.isBatchMode) EditorApplication.Exit(1); throw; }
        }
    }
}
