using System.Collections.Generic;
using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    /// <summary>
    /// (163) Owner: the bright yellow boxes should be "more immersive". What each machine is really worked with: an operator's desk, a floor lever, a cabinet with a turned handle, a wall
    /// switch with a throw lever, a crane's radio remote, a saw's paddle switch, a dispatcher's key, an emergency plunger. For the game side (Plugin/FlowCore.Controls.cs):
    ///   "Switch NAME on / off / flip / turn"  a box collider (what is pressed) and what is seen of it. flip = the one thing that both starts and stops; turn = the other way round.
    ///        its child "Cap"    what is pushed in (along its -z; empty where nothing is)
    ///        its child "Over"   how it stands while the machine runs (turned from how it is built): a lever, a handle
    ///        its child "Spring" how far it goes when pressed, and comes back: a key, a stick, a paddle
    ///   "Lamp NAME"    lit while it runs (its own glow x 64); with a child "Flash" it flashes
    ///   "Needle NAME"  a dial's needle: up towards its "Over" with the machine's load
    /// A panel's own space: x to the viewer's LEFT, y up, z out of it. Pictures: tools/maps/control-signs.ps1 (the same places, in pixels).
    /// </summary>
    internal static partial class Controls
    {
        static Color amb;
        static Material dark, blackP, chromeM, rubberM, brassM, redCap, greenCap, blueCap, redGrip, ivory;

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static readonly Vector3 Out = Vector3.forward;

        /// <summary>Before a map's first control: the light round them (what moves isn't baked).</summary>
        internal static void Look(Color ambient)
        {
            amb = ambient;
            dark = K.Plain("ct_dark", new Color(0.13f, 0.135f, 0.14f), 0.42f, 0.4f); blackP = K.Plain("ct_black", new Color(0.035f, 0.035f, 0.037f), 0.5f); chromeM = K.Plain("ct_chrome", new Color(0.62f, 0.63f, 0.64f), 0.78f, 0.85f);
            rubberM = K.Plain("ct_rubber", new Color(0.05f, 0.05f, 0.052f), 0.22f); brassM = K.Plain("ct_brass", new Color(0.62f, 0.47f, 0.20f), 0.62f, 0.7f); redGrip = K.Plain("ct_redgrip", new Color(0.58f, 0.05f, 0.04f), 0.5f); ivory = K.Plain("ct_ivory", new Color(0.80f, 0.78f, 0.70f), 0.5f);
            // (the caps glow a little of their own, as lit push buttons do: in dark places painted ones were black)
            redCap = K.Glow("ct_red", new Color(0.62f, 0.05f, 0.04f), new Color(0.26f, 0.018f, 0.014f), bakes: false); greenCap = K.Glow("ct_green", new Color(0.08f, 0.50f, 0.16f), new Color(0.03f, 0.24f, 0.07f), bakes: false); blueCap = K.Glow("ct_blue", new Color(0.08f, 0.26f, 0.58f), new Color(0.02f, 0.08f, 0.20f), bakes: false);
        }

        // ------------------------------------------------------------------ shapes
        static Vector3 Px(float px, float py, float W, float H, float s, float z = 0f) => V((W * 0.5f - px) * s, (H * 0.5f - py) * s, z);
        static void Place(MB mb, Vector3 at, Quaternion q) { for (int i = 0; i < mb.V.Count; i++) { mb.V[i] = q * mb.V[i] + at; mb.N[i] = q * mb.N[i]; } }
        // a body that stands still: baked with the map
        static GameObject Still(string name, MB mb, Transform g, Vector3 at, Quaternion q, MapKit.Col col = MapKit.Col.Mesh, float lm = 0.6f, bool shadows = true) { Place(mb, at, q); return K.Put(name, mb, at, g, col, lm, shadows); }
        // a piece that moves (or hangs on one that does)
        static GameObject Bit(string name, MB mb, Transform parent, Vector3 at, Quaternion q, bool shadows = false) { var go = K.Put(name, mb, Vector3.zero, parent, MapKit.Col.None, 0.3f, shadows, false, amb); go.transform.SetPositionAndRotation(at, q); return go; }
        static void Tri(MB mb, Material m, Vector3 want, Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), want) < 0f) (b, c) = (c, b);
            var tr = mb.Sub(m); int o = mb.V.Count; float t = K.TileOf(m); var n = Vector3.Cross(b - a, c - a).normalized; var ax = Mathf.Abs(n.x) > 0.7f;
            foreach (var p in new[] { a, b, c }) { mb.V.Add(p); mb.N.Add(n); mb.U.Add(new Vector2((ax ? p.z : p.x) / t, (Mathf.Abs(n.y) > 0.7f ? p.z : p.y) / t)); }
            tr.Add(o); tr.Add(o + 1); tr.Add(o + 2);
        }
        // a block along x with the outline `p` (z, y), convex, going round
        static void Prism(MB mb, Material m, float x0, float x1, params Vector2[] p)
        {
            var c = Vector2.zero; foreach (var q in p) c += q / p.Length;
            for (int i = 0; i < p.Length; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Length]; var o = (a + b) * 0.5f - c; var want = V(0, o.y, o.x);
                Tri(mb, m, want, V(x0, a.y, a.x), V(x1, a.y, a.x), V(x1, b.y, b.x)); Tri(mb, m, want, V(x0, a.y, a.x), V(x1, b.y, b.x), V(x0, b.y, b.x));
                if (i > 0 && i < p.Length - 1) foreach (var (x, n) in new[] { (x0, Vector3.left), (x1, Vector3.right) }) Tri(mb, m, n, V(x, p[0].y, p[0].x), V(x, a.y, a.x), V(x, b.y, b.x));
            }
        }
        // a cable or a strap: a smooth curve through `p`
        internal static Vector3[] Bent(params Vector3[] p)
        {
            var l = new List<Vector3>(); const int S = 6;
            for (int i = 0; i + 1 < p.Length; i++)
            {
                var a = p[Mathf.Max(i - 1, 0)]; var b = p[i]; var c = p[i + 1]; var d = p[Mathf.Min(i + 2, p.Length - 1)];
                for (int k = 0; k < S; k++) { float t = k / (float)S; l.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t)); }
            }
            l.Add(p[^1]); return l.ToArray();
        }
        /// <summary>For the bench's pictures: every lever, key and handle as it stands when switched over / pressed.</summary>
        internal static void PoseOver()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t != null && t.parent != null && (t.name == "Over" || t.name == "Spring")) { var r = t.localRotation; t.parent.localRotation *= r; }
        }
        static void Bolt(MB mb, Vector3 at, float r = 0.007f) => Drum(mb, chromeM, at, at + Out * 0.004f, r, 6, chromeM);

        // ------------------------------------------------------------------ what is pressed
        static Transform Sw(Transform g, string what, Vector3 at, Quaternion q, Vector3 c, Vector3 size)
        {
            var go = new GameObject("Switch " + what); go.transform.SetParent(g, false); go.transform.SetPositionAndRotation(at, q);
            var bc = go.AddComponent<BoxCollider>(); bc.center = c; bc.size = size; return go.transform;
        }
        static void Empty(Transform t, string name, Quaternion turned) { var o = new GameObject(name).transform; o.SetParent(t, false); o.localRotation = turned; }

        /// <summary>A round push button; `mushroom` = an emergency stop's head on its stem.</summary>
        static void Push(Transform g, string what, Vector3 at, Quaternion q, float r, Material cap, bool mushroom)
        {
            var t = Sw(g, what, at, q, V(0, 0, mushroom ? 0.026f : 0.012f), V(r * 2.3f, r * 2.3f, mushroom ? 0.055f : 0.03f)); var m = new MB(K); float k = r / 0.04f;
            if (mushroom) { Drum(m, dark, V(0, 0, 0), V(0, 0, 0.018f * k), r * 0.45f, 16, dark); Drum(m, cap, V(0, 0, 0.018f * k), V(0, 0, 0.034f * k), r, 28, cap); Drum(m, cap, V(0, 0, 0.034f * k), V(0, 0, 0.043f * k), r * 0.84f, 28, cap); }
            else { Drum(m, cap, V(0, 0, 0), V(0, 0, 0.014f), r, 26, cap); CapDisc(m, chromeM, V(0, 0, 0.0144f), Out, r, 26, r * 0.88f); }
            Bit("Cap", m, t, at, q);
            var rim = new MB(K); Drum(rim, mushroom ? blackP : chromeM, V(0, 0, 0), V(0, 0, 0.005f), r * (mushroom ? 0.72f : 1.22f), 28, mushroom ? blackP : chromeM); Bit("Rim", rim, t, at, q);
        }
        static void LampAt(Transform g, string name, Vector3 at, Quaternion q, float r, bool red = false)
        {
            var l = new MB(K); Drum(l, K.Glow($"ct_lamp_{name}", red ? new Color(0.50f, 0.07f, 0.05f) : new Color(0.55f, 0.36f, 0.08f), red ? new Color(0.045f, 0.004f, 0.003f) : new Color(0.04f, 0.025f, 0.005f), bakes: false), V(0, 0, 0), V(0, 0, r * 0.8f), r, 18); CapDisc(l, chromeM, V(0, 0, 0.0016f), Out, r * 1.35f, 18, r); Bit($"Lamp {name}", l, g, at, q);
        }
        // an amber beacon on a stem, flashing while the machine runs
        static void Beacon(Transform g, string name, Vector3 at, float stem)
        {
            var b = new MB(K); if (stem > 0f) b.Cyl(dark, V(0, 0, 0), 0.011f, stem, 10); b.Cyl(blackP, V(0, stem, 0), 0.052f, 0.035f, 20, true); Still($"{name}'s beacon", b, g, at, Quaternion.identity, MapKit.Col.None, 0.4f);
            var l = new MB(K); Lathe(l, K.Glow($"ct_lamp_{name}", new Color(0.62f, 0.34f, 0.05f), new Color(0.05f, 0.026f, 0.003f), bakes: false, smooth: 0.8f), Vector3.zero, new[] { (0.044f, 0f), (0.045f, 0.05f), (0.036f, 0.078f), (0.015f, 0.09f), (0.001f, 0.0915f) }, 20);
            var go = Bit($"Lamp {name}", l, g, at + V(0, stem + 0.035f, 0), Quaternion.identity); Empty(go.transform, "Flash", Quaternion.identity);
        }
        // a lock with a key in it: turned a little to the right, and back by itself
        static void Key(Transform g, string what, Vector3 at, Quaternion q)
        {
            var lk = new MB(K); Drum(lk, chromeM, V(0, 0, 0), V(0, 0, 0.010f), 0.019f, 22, chromeM); Drum(lk, brassM, V(0, 0, 0.010f), V(0, 0, 0.0125f), 0.0125f, 18, brassM); Bit("Lock", lk, g, at, q);
            var t = Sw(g, what, at, q, V(0, 0, 0.03f), V(0.075f, 0.075f, 0.065f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Spring", Quaternion.Euler(0, 0, 58f));
            var k = new MB(K); k.Box(V(-0.0016f, -0.0045f, 0.012f), V(0.0016f, 0.0045f, 0.024f), chromeM); k.Box(V(-0.0018f, -0.016f, 0.023f), V(0.0018f, 0.016f, 0.050f), chromeM); k.Box(V(-0.0040f, -0.018f, 0.030f), V(0.0040f, 0.018f, 0.053f), blackP);
            var ring = new Vector3[15]; for (int i = 0; i < 15; i++) { float a = i * 2 * Mathf.PI / 14; ring[i] = V(Mathf.Sin(a) * 0.012f, -0.020f - 0.010f * (1f - Mathf.Cos(a)), 0.048f); } k.Tube(chromeM, ring, 0.0011f, 5); k.Box(V(-0.012f, -0.078f, 0.0465f), V(0.012f, -0.041f, 0.0490f), redGrip);
            Bit("Key", k, t, at, q);
        }
        // a pointer handle turned from 0 (left) to I (up)
        static void Handle(Transform g, string what, Vector3 at, Quaternion q, float s, Material grip)
        {
            var b = new MB(K); Drum(b, blackP, V(0, 0, 0), V(0, 0, 0.012f * s), 0.047f * s, 28, blackP); Drum(b, chromeM, V(0, 0, 0.012f * s), V(0, 0, 0.016f * s), 0.030f * s, 24, chromeM); Bit("Handle's seat", b, g, at, q);
            var t = Sw(g, what, at, q * Quaternion.Euler(0, 0, -90f), V(0, 0, 0.030f * s), V(0.10f, 0.12f, 0.06f) * s); Empty(t, "Cap", Quaternion.identity); Empty(t, "Over", Quaternion.Euler(0, 0, 90f));
            var h = new MB(K); Drum(h, grip, V(0, 0, 0.014f * s), V(0, 0, 0.030f * s), 0.031f * s, 24, grip); Prism(h, grip, -0.0125f * s, 0.0125f * s, new Vector2(0.028f, -0.046f) * s, new Vector2(0.050f, -0.040f) * s, new Vector2(0.050f, 0.050f) * s, new Vector2(0.028f, 0.066f) * s); h.Box(V(-0.0025f, 0.020f, 0.0500f) * s, V(0.0025f, 0.050f, 0.0508f) * s, ivory); Bit("Handle", h, t, t.position, t.rotation, true);
        }
        // the picture's plate itself, on whatever it is screwed to
        static void Face0(MB m, Material pic, float w, float h, Material edge) { m.Box(V(-w / 2 - 0.004f, -h / 2 - 0.004f, -0.006f), V(w / 2 + 0.004f, h / 2 + 0.004f, -0.0008f), edge); PanelN(m, pic, V(0, 0, 0), Out, w, h); }
        static Material Pic(string f, float glow = 0.05f) => K.Sign("ct_" + f, "ctl_" + f + ".png", glow);

        /// <summary>(178) A start / stop box: its face a picture (ctl_`pic`.png, 256 x 384: lamp at (128, 78), green at (128, 176), red at (128, 292); with `third` green (72, 176), blue (184, 176)). `moves`: it hangs on something that moves.</summary>
        internal static void StartStop(Transform g, string name, string pic, Vector3 at, Vector3 n, Material body, bool third = false, bool moves = false, float h = 0.36f)
        {
            const float W = 256f, H = 384f; float s = h / H, w = W * s, d = h * 0.32f, k = h / 0.36f; var q = Quaternion.LookRotation(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up); var m = new MB(K); m.Box(V(-w / 2 - 0.008f, -h / 2 - 0.008f, -d), V(w / 2 + 0.008f, h / 2 + 0.008f, -0.0015f), body); m.Box(V(-w / 2 - 0.020f, h / 2 + 0.004f, -d - 0.004f), V(w / 2 + 0.020f, h / 2 + 0.012f, 0.020f), body); PanelN(m, Pic(pic, 0.08f), V(0, 0, 0), Out, w, h); if (!moves) m.Tube(blackP, Bent(V(0, -h / 2, -d * 0.6f), V(0.004f, -h / 2 - 0.12f, -d * 0.6f), V(0.01f, -h / 2 - 0.26f, -d * 0.9f)), 0.010f, 8);
            if (moves) Bit($"{name}'s switch box", m, g, at, q, true); else Still($"{name}'s switch box", m, g, at, q, MapKit.Col.Mesh, 0.8f);
            Push(g, name + " on", at + q * Px(third ? 72 : 128, 176, W, H, s), q, 0.030f * k, greenCap, false); if (third) Push(g, name + " turn", at + q * Px(184, 176, W, H, s), q, 0.030f * k, blueCap, false); Push(g, name + " off", at + q * Px(128, 292, W, H, s), q, 0.036f * k, redCap, true); LampAt(g, name, at + q * Px(128, 78, W, H, s), q, 0.013f * k);
        }

        // ================================================================== Night Shift
        /// <summary>The line's desk: `foot` on the floor in its middle, facing `n`.</summary>
        internal static void Desk(Transform g, string name, Vector3 foot, Vector3 n, Material body, Material trim)
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K);
            m.Box(V(-0.29f, 0f, -0.33f), V(0.29f, 0.07f, -0.06f), blackP); m.Box(V(-0.32f, 0.07f, -0.36f), V(0.32f, 0.84f, -0.03f), body);
            // the sloping top: from a lip in front up to its back
            Prism(m, body, -0.34f, 0.34f, new Vector2(0.02f, 0.84f), new Vector2(0.02f, 0.89f), new Vector2(-0.35f, 1.155f), new Vector2(-0.37f, 1.155f), new Vector2(-0.37f, 0.84f));
            // its door, a louvre, a handle; the conduit out of its back down to the floor
            m.Box(V(-0.28f, 0.11f, -0.032f), V(0.28f, 0.80f, -0.022f), trim); for (int i = 0; i < 5; i++) m.Box(V(-0.17f, 0.17f + i * 0.035f, -0.024f), V(0.17f, 0.182f + i * 0.035f, -0.018f), dark); m.Box(V(-0.235f, 0.47f, -0.024f), V(-0.215f, 0.57f, -0.010f), chromeM);
            m.Tube(dark, Bent(V(0.2f, 0.4f, -0.36f), V(0.2f, 0.32f, -0.42f), V(0.2f, 0.12f, -0.43f), V(0.2f, 0.0f, -0.46f)), 0.022f, 10);
            Still($"{name}'s desk", m, g, foot, q, MapKit.Col.Mesh, 0.7f);
            var slope = V(0, 0.37f, 0.265f).normalized; var pq = q * Quaternion.LookRotation(slope); var at = foot + q * (V(0, 1.0225f, -0.165f) + slope * 0.008f);
            const float W = 864f, H = 576f, s = 0.60f / W; Vector3 P(float x, float y, float z = 0f) => at + pq * Px(x, y, W, H, s, z);
            var f = new MB(K); Face0(f, Pic("line"), W * s, H * s, dark); Drum(f, blackP, Px(196, 214, W, H, s), Px(196, 214, W, H, s, 0.012f), 0.0985f, 36, blackP, 0.088f); Still($"{name}'s panel", f, g, at, pq, MapKit.Col.None, 0.8f, false);
            Push(g, name + " on", P(432, 318), pq, 0.031f, greenCap, false); Push(g, name + " off", P(676, 300), pq, 0.047f, redCap, true); LampAt(g, name, P(430, 118), pq, 0.0165f);
            var np = P(196, 232, 0.003f); var nd = new GameObject("Needle " + name).transform; nd.SetParent(g, false); nd.SetPositionAndRotation(np, pq * Quaternion.Euler(0, 0, -50f)); Empty(nd, "Over", Quaternion.Euler(0, 0, 100f)); var nm = new MB(K); nm.Box(V(-0.0013f, -0.014f, 0.001f), V(0.0013f, 0.070f, 0.0026f), redGrip); Drum(nm, blackP, V(0, 0, 0), V(0, 0, 0.006f), 0.0085f, 14, blackP); Bit("Hand", nm, nd, np, nd.rotation);
        }

        /// <summary>A lever as in an old signal box: pushed away from who stands at it to run, pulled to stop.</summary>
        internal static void FloorLever(Transform g, string name, Vector3 foot, Vector3 n, Material body, string pic = "crusher")
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); const float py = 0.13f, L = 0.92f, lean = 23f;
            m.Box(V(-0.13f, 0f, -0.26f), V(0.13f, 0.018f, 0.26f), dark); foreach (var x in new[] { -0.105f, 0.105f }) foreach (var z in new[] { -0.23f, 0.23f }) m.Cyl(chromeM, V(x, 0.018f, z), 0.011f, 0.009f, 6, true);
            // two cheeks with the quadrant between them, its notches
            foreach (var x in new[] { -0.052f, 0.040f }) Prism(m, body, x, x + 0.012f, new Vector2(-0.21f, 0.018f), new Vector2(0.21f, 0.018f), new Vector2(0.17f, 0.24f), new Vector2(0.09f, 0.335f), new Vector2(-0.09f, 0.335f), new Vector2(-0.17f, 0.24f));
            Drum(m, chromeM, V(-0.062f, py, 0), V(0.062f, py, 0), 0.019f, 16, chromeM);
            for (int i = -6; i <= 6; i++) { float a = i * 6f * Mathf.Deg2Rad; BoxQ(m, V(-0.046f, py + Mathf.Cos(a) * 0.222f, Mathf.Sin(a) * 0.222f), V(0.016f, 0.016f, 0.010f), Quaternion.Euler(-i * 6f, 0, 0), dark); }
            Still($"{name}'s lever stand", m, g, foot, q, MapKit.Col.Mesh, 0.7f);
            var t = Sw(g, name + " flip", foot + q * V(0, py, 0), q * Quaternion.Euler(lean, 0, 0), V(0, L - 0.02f, 0), V(0.10f, 0.32f, 0.10f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Over", Quaternion.Euler(-2f * lean, 0, 0));
            var a0 = new MB(K); Prism(a0, chromeM, -0.009f, 0.009f, new Vector2(-0.027f, -0.03f), new Vector2(0.027f, -0.03f), new Vector2(0.016f, L - 0.13f), new Vector2(-0.016f, L - 0.13f)); Drum(a0, dark, V(-0.036f, 0, 0), V(0.036f, 0, 0), 0.038f, 18, dark);
            a0.Cyl(redGrip, V(0, L - 0.14f, 0), 0.0195f, 0.25f, 16, true, true); a0.Cyl(chromeM, V(0, L + 0.11f, 0), 0.022f, 0.012f, 16, true, true);
            // the catch behind the grip and its rod down to the quadrant
            a0.Tube(chromeM, new[] { V(0, L + 0.07f, 0.024f), V(0, L + 0.03f, 0.046f), V(0, L - 0.12f, 0.040f), V(0, L - 0.20f, 0.030f) }, 0.0055f, 8); a0.Tube(chromeM, new[] { V(-0.020f, L - 0.20f, 0.010f), V(-0.022f, 0.24f, 0.010f) }, 0.0045f, 6); a0.Box(V(-0.030f, L - 0.215f, -0.004f), V(0.0f, L - 0.195f, 0.034f), dark);
            Bit("Lever", a0, t, t.position, t.rotation, true);
            // its plate on a stalk beside it, leaning back
            const float W = 480f, H = 320f, s = 0.255f / W; var pq = q * Quaternion.LookRotation(V(0, 0.62f, 1f)); var at = foot + q * V(0.27f, 0.80f, -0.03f); var f = new MB(K); Face0(f, Pic(pic, 0.09f), W * s, H * s, dark); Still($"{name}'s plate", f, g, at, pq, MapKit.Col.None, 0.8f, false);
            var st = new MB(K); st.Box(V(-0.017f, 0f, -0.017f), V(0.017f, 0.78f, 0.017f), dark); st.Box(V(-0.065f, 0f, -0.065f), V(0.065f, 0.012f, 0.065f), dark); Still($"{name}'s plate stalk", st, g, foot + q * V(0.27f, 0f, -0.055f), q, MapKit.Col.Mesh, 0.4f);
        }

        /// <summary>A free-standing cabinet: its isolator's handle and an emergency stop on the door, a beacon on top.</summary>
        internal static void Cabinet(Transform g, string name, Vector3 foot, Vector3 n, Material body)
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); const float w = 0.50f, y0 = 0.66f, y1 = 1.50f, d = 0.24f;
            foreach (var x in new[] { -w / 2 + 0.03f, w / 2 - 0.07f }) { m.Box(V(x, 0f, -d + 0.02f), V(x + 0.04f, y0, -d + 0.06f), dark); m.Box(V(x - 0.02f, 0f, -d - 0.04f), V(x + 0.06f, 0.012f, -d + 0.14f), dark); } m.Box(V(-w / 2 + 0.05f, 0.30f, -d + 0.025f), V(w / 2 - 0.05f, 0.34f, -d + 0.05f), dark);
            m.Box(V(-w / 2, y0, -d), V(w / 2, y1, -0.014f), body); m.Box(V(-w / 2 - 0.012f, y1, -d - 0.012f), V(w / 2 + 0.012f, y1 + 0.016f, 0.012f), body); foreach (var y in new[] { y0 + 0.11f, y1 - 0.13f }) m.Box(V(w / 2 - 0.012f, y, -0.030f), V(w / 2 + 0.010f, y + 0.055f, 0.002f), dark);
            foreach (var x in new[] { -0.13f, 0.0f, 0.13f }) { m.Cyl(dark, V(x, y0 - 0.03f, -d * 0.55f), 0.024f, 0.03f, 12, false, true); m.Tube(blackP, Bent(V(x, y0 - 0.02f, -d * 0.55f), V(x * 1.05f, y0 - 0.25f, -d * 0.52f), V(x * 1.25f, 0.18f, -d * 0.70f), V(x * 1.4f, 0.0f, -d * 1.0f)), 0.012f, 8); }
            Still($"{name}'s cabinet", m, g, foot, q, MapKit.Col.Mesh, 0.7f);
            const float W = 512f, H = 768f, s = 0.80f / H; var at = foot + q * V(0, (y0 + y1) / 2, 0f); Vector3 P(float x, float y) => at + q * Px(x, y, W, H, s);
            var f = new MB(K); f.Box(V(-w / 2 + 0.008f, -(y1 - y0) / 2 + 0.008f, -0.016f), V(w / 2 - 0.008f, (y1 - y0) / 2 - 0.008f, -0.0012f), body); PanelN(f, Pic("shredder"), V(0, 0, 0), Out, 0.47f, 0.80f); Still($"{name}'s door", f, g, at, q, MapKit.Col.None, 0.8f, false);
            Handle(g, name + " flip", P(256, 318), q, 1.35f, redGrip); Push(g, name + " off", P(256, 604), q, 0.052f, redCap, true); Beacon(g, name, foot + q * V(0, y1 + 0.016f, -d * 0.5f), 0.10f);
        }

        /// <summary>A switch box on a wall with a throw lever on the viewer's right: up = on. `at` = the middle of its face; `lamp` its lamp's place on the picture (r 0 = none).</summary>
        internal static void SideSwitch(Transform g, string name, string pic, float W, float H, Vector3 at, Vector3 n, float h, float d, Material body, Vector2 lamp, bool redLamp, float pipeUp)
        {
            var q = Quaternion.LookRotation(n); float s = (h - 0.02f) / H, w = W * s + 0.02f; var m = new MB(K);
            m.Box(V(-w / 2, -h / 2, -d), V(w / 2, h / 2, -0.002f), body); m.Box(V(-w / 2 - 0.010f, -h / 2 - 0.010f, -d), V(w / 2 + 0.010f, h / 2 + 0.010f, -d + 0.02f), body); PanelN(m, Pic(pic, 0.07f), V(0, 0, 0), Out, W * s, H * s);
            // the hub's boss, a stop each way, the pipes in and out
            float px = -w / 2, pz = -d * 0.52f; Drum(m, dark, V(px, 0, pz), V(px - 0.022f, 0, pz), 0.050f, 24, dark); foreach (var y in new[] { -0.105f, 0.105f }) m.Box(V(px - 0.030f, y - 0.008f, pz - 0.052f), V(px, y + 0.008f, pz - 0.030f), dark);
            if (pipeUp > 0f) { m.Cyl(dark, V(w * 0.22f, h / 2, -d * 0.55f), 0.030f, 0.03f, 14, true); m.Cyl(chromeM, V(w * 0.22f, h / 2 + 0.03f, -d * 0.55f), 0.0185f, pipeUp, 12, true); } m.Cyl(dark, V(-w * 0.22f, -h / 2 - 0.03f, -d * 0.55f), 0.030f, 0.03f, 14, false, true); m.Tube(blackP, Bent(V(-w * 0.22f, -h / 2 - 0.02f, -d * 0.55f), V(-w * 0.22f, -h / 2 - 0.16f, -d * 0.52f), V(-w * 0.15f, -h / 2 - 0.30f, -d * 0.72f), V(-w * 0.10f, -h / 2 - 0.40f, -d * 1.0f)), 0.013f, 8);
            Still($"{name}'s switch box", m, g, at, q, MapKit.Col.Mesh, 0.8f);
            const float up = 30f, down = 150f, L = 0.25f; var pv = at + q * V(px - 0.030f, 0, pz);
            var t = Sw(g, name + " flip", pv, q * Quaternion.Euler(down, 0, 0), V(-0.030f, L * 0.62f, 0), V(0.13f, L * 0.95f, 0.06f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Over", Quaternion.Euler(up - down, 0, 0));
            var a = new MB(K); Drum(a, chromeM, V(0.008f, 0, 0), V(-0.012f, 0, 0), 0.031f, 20, chromeM); a.Box(V(-0.010f, -0.012f, -0.014f), V(0.002f, L + 0.012f, 0.014f), dark); Drum(a, redGrip, V(0.006f, L, 0), V(-0.105f, L, 0), 0.0175f, 18, redGrip); Drum(a, redGrip, V(-0.100f, L, 0), V(-0.112f, L, 0), 0.0205f, 18, redGrip); Bit("Lever", a, t, pv, t.rotation, true);
            LampAt(g, name, at + q * Px(lamp.x, lamp.y, W, H, s), q, 0.013f, redLamp);
        }

        /// <summary>The pull cord's end box on the conveyor: an emergency stop on its top.</summary>
        internal static void CordStop(Transform g, string name, Vector3 top, Vector3 away) => Push(g, name + " off", top, Quaternion.LookRotation(Vector3.up, away), 0.032f, redCap, true);

        // ================================================================== Hard Hat Area
        /// <summary>The crane's radio remote, left lying on a cable drum: `foot` on the ground, facing `n`.</summary>
        internal static void CraneRemote(Transform g, string name, Vector3 foot, Vector3 n, Material wood, Material paint, string pic = "crane")
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); const float top = 0.88f;
            // the drum, stood on its end: two flanges of boards, the core, bolts
            m.Cyl(wood, V(0, 0f, -0.12f), 0.40f, 0.05f, 30, true, true); m.Cyl(wood, V(0, 0.05f, -0.12f), 0.20f, top - 0.10f, 22, false); m.Cyl(wood, V(0, top - 0.05f, -0.12f), 0.40f, 0.05f, 30, true, true); m.Cyl(blackP, V(0, top, -0.12f), 0.045f, 0.002f, 16, true);
            foreach (var a in new[] { 30f, 150f, 270f }) { var p = Quaternion.Euler(0, a, 0) * V(0, 0, 0.13f) + V(0, top, -0.12f); m.Cyl(chromeM, p, 0.014f, 0.010f, 6, true); }
            for (int i = 0; i < 9; i++) { float y = 0.07f + i * 0.042f; var ring = new Vector3[25]; for (int k = 0; k < 25; k++) { float a = k * 2 * Mathf.PI / 24; ring[k] = V(Mathf.Cos(a) * 0.222f, y, Mathf.Sin(a) * 0.222f - 0.12f); } m.Tube(rubberM, ring, 0.0225f, 6); }
            Still("Cable drum", m, g, foot, q, MapKit.Col.Mesh, 0.7f);
            // the remote: a case with rubber bumpers, propped up on its back edge; its strap hangs over the drum's rim
            const float W = 768f, H = 384f, s = 0.42f / W; var pq = q * Quaternion.LookRotation(V(0, 1f, 0.46f), V(0, 0, -1f)); var at = foot + q * V(0, top + 0.155f, 0.02f); var r = new MB(K); float w = W * s, h = H * s;
            r.Box(V(-w / 2 - 0.012f, -h / 2 - 0.012f, -0.105f), V(w / 2 + 0.012f, h / 2 + 0.012f, -0.001f), paint); foreach (var x in new[] { -1f, 1f }) { r.Box(V(x * (w / 2 + 0.030f) - 0.020f, -h / 2 - 0.022f, -0.112f), V(x * (w / 2 + 0.030f) + 0.020f, h / 2 + 0.022f, 0.012f), rubberM); }
            // (a rail round its front keeps the sticks from being knocked)
            foreach (var x in new[] { -1f, 1f }) r.Tube(dark, Bent(V(x * (w / 2 + 0.026f), -h / 2 - 0.018f, 0.005f), V(x * (w / 2 + 0.020f), -h / 2 - 0.040f, 0.030f), V(x * (w / 2 - 0.02f), -h / 2 - 0.048f, 0.036f), V(0, -h / 2 - 0.048f, 0.036f)), 0.007f, 8);
            PanelN(r, Pic(pic, 0.05f), V(0, 0, 0), Out, w, h); Still($"{name}'s remote", r, g, at, pq, MapKit.Col.Mesh, 1f);
            var sp = new MB(K); sp.Tube(rubberM, Bent(V(0.245f, top + 0.10f, 0.02f), V(0.285f, top + 0.045f, 0.03f), V(0.290f, top + 0.010f, 0.08f), V(0.225f, top + 0.010f, 0.17f), V(0.165f, top + 0.004f, 0.247f), V(0.145f, top - 0.06f, 0.288f), V(0.09f, top - 0.22f, 0.300f), V(0.0f, top - 0.29f, 0.302f), V(-0.10f, top - 0.24f, 0.300f), V(-0.150f, top - 0.07f, 0.288f), V(-0.175f, top + 0.004f, 0.242f), V(-0.235f, top + 0.010f, 0.165f), V(-0.290f, top + 0.010f, 0.08f), V(-0.285f, top + 0.045f, 0.03f), V(-0.245f, top + 0.10f, 0.02f)), 0.0075f, 7); Still($"{name}'s strap", sp, g, foot, q, MapKit.Col.None, 0.5f);
            Vector3 P(float x, float y) => at + pq * Px(x, y, W, H, s);
            void Stick(MB b) { for (int i = 0; i < 4; i++) Drum(b, rubberM, V(0, 0, 0.007f * i), V(0, 0, 0.007f * i + 0.006f), 0.030f - 0.005f * i, 20, rubberM); Drum(b, dark, V(0, 0, 0.02f), V(0, 0, 0.062f), 0.0065f, 10, dark); Drum(b, blackP, V(0, 0, 0.060f), V(0, 0, 0.082f), 0.0155f, 18, blackP); CapDisc(b, dark, V(0, 0, 0.0822f), Out, 0.009f, 16); }
            var tl = Sw(g, name + " turn", P(150, 196), pq, V(0, 0, 0.045f), V(0.085f, 0.085f, 0.095f)); Empty(tl, "Cap", Quaternion.identity); Empty(tl, "Spring", Quaternion.Euler(24f, 0, 0)); var l = new MB(K); Stick(l); Bit("Stick", l, tl, tl.position, pq, true);      // (164: takes over the crane)
            var t = Sw(g, name + " on", P(618, 196), pq, V(0, 0, 0.045f), V(0.085f, 0.085f, 0.095f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Spring", Quaternion.Euler(24f, 0, 0)); var k2 = new MB(K); Stick(k2); Bit("Stick", k2, t, t.position, pq, true);
            Push(g, name + " off", P(384, 296), pq, 0.027f, redCap, true); LampAt(g, name, P(384, 176), pq, 0.0075f);
        }

        /// <summary>A table saw's own switch: a green button under the top of a big red paddle.</summary>
        internal static void PaddleSwitch(Transform g, string name, Vector3 at, Vector3 n)
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); m.Box(V(-0.070f, -0.115f, -0.045f), V(0.070f, 0.080f, 0f), blackP); m.Box(V(-0.080f, -0.125f, -0.050f), V(0.080f, 0.090f, -0.042f), dark); foreach (var x in new[] { -0.058f, 0.058f }) foreach (var y in new[] { -0.103f, 0.068f }) Bolt(m, V(x, y, 0), 0.005f); m.Tube(rubberM, Bent(V(0, -0.11f, -0.025f), V(0.004f, -0.17f, -0.022f), V(0.014f, -0.23f, -0.040f), V(0.02f, -0.28f, -0.09f)), 0.009f, 8); Still($"{name}'s switch", m, g, at, q, MapKit.Col.Box, 1f);
            const float s = 0.17f / 384f; var f = new MB(K); Face0(f, Pic("saw", 0.04f), 384 * s, 128 * s, dark); Still($"{name}'s plate", f, g, at + q * V(0, 0.128f, -0.036f), q, MapKit.Col.None, 1f, false);
            Push(g, name + " on", at + q * V(0.022f, 0.043f, 0f), q, 0.0205f, greenCap, false); LampAt(g, name, at + q * V(-0.040f, 0.043f, 0f), q, 0.008f);
            var hinge = at + q * V(0, 0.012f, 0.004f); var t = Sw(g, name + " off", hinge, q * Quaternion.Euler(-15f, 0, 0), V(0, -0.062f, 0.012f), V(0.122f, 0.126f, 0.036f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Spring", Quaternion.Euler(13f, 0, 0));
            var p = new MB(K); p.Box(V(-0.060f, -0.122f, 0.004f), V(0.060f, 0.002f, 0.014f), redCap); foreach (var x in new[] { -0.060f, 0.054f }) p.Box(V(x, -0.122f, -0.006f), V(x + 0.006f, 0.002f, 0.004f), redCap); p.Box(V(-0.060f, -0.122f, 0.014f), V(0.060f, -0.114f, 0.022f), redCap); Drum(p, dark, V(-0.062f, 0, 0.004f), V(0.062f, 0, 0.004f), 0.004f, 8, dark); Drum(p, ivory, V(0, -0.066f, 0.0140f), V(0, -0.066f, 0.0146f), 0.026f, 24, ivory, 0.018f); Bit("Paddle", p, t, hinge, t.rotation, true);
        }

        /// <summary>The mixer's switch: a handle on its engine box.</summary>
        internal static void CamSwitch(Transform g, string name, Vector3 at, Vector3 n)
        {
            const float W = 256f, H = 320f, s = 0.20f / H; var q = Quaternion.LookRotation(n); var m = new MB(K); m.Box(V(-W * s / 2 - 0.006f, -H * s / 2 - 0.006f, -0.050f), V(W * s / 2 + 0.006f, H * s / 2 + 0.006f, -0.001f), dark); PanelN(m, Pic("mixer", 0.05f), V(0, 0, 0), Out, W * s, H * s); m.Tube(rubberM, Bent(V(0, -0.10f, -0.025f), V(0.002f, -0.15f, -0.024f), V(0.012f, -0.20f, -0.040f), V(0.02f, -0.24f, -0.075f)), 0.009f, 8); Still($"{name}'s switch", m, g, at, q, MapKit.Col.Box, 1f);
            Handle(g, name + " flip", at + q * Px(128, 176, W, H, s), q, 0.72f, redGrip); LampAt(g, name, at + q * Px(212, 92, W, H, s), q, 0.007f);
        }

        // ================================================================== Mind the Gap
        /// <summary>The dispatcher's key that sends the express, and the emergency train stop under it. `at` = the middle of the key's plate.</summary>
        internal static void TrainPanel(Transform g, string name, Vector3 at, Vector3 n, Material steel)
        {
            var q = Quaternion.LookRotation(n);
            {
                const float W = 512f, s = 0.27f / W; var m = new MB(K); m.Box(V(-0.140f, -0.140f, -0.050f), V(0.140f, 0.140f, -0.001f), steel); PanelN(m, Pic("train", 0.05f), V(0, 0, 0), Out, 0.27f, 0.27f); m.Cyl(chromeM, V(0.08f, 0.14f, -0.026f), 0.014f, 0.55f, 10, true); Still($"{name}'s panel", m, g, at, q, MapKit.Col.Box, 1f);
                Key(g, name + " on", at + q * Px(256, 292, W, W, s), q); LampAt(g, name, at + q * Px(414, 304, W, W, s), q, 0.0125f);
            }
            {
                const float W = 512f, H = 640f, s = 0.36f / H; var c = at + V(0, -0.365f, 0) + n * 0.02f; float w = W * s; var m = new MB(K); var red = K.Plain("ct_enamel", new Color(0.52f, 0.045f, 0.04f), 0.62f);
                m.Box(V(-w / 2 - 0.008f, -0.188f, -0.070f), V(w / 2 + 0.008f, 0.188f, -0.001f), red); PanelN(m, Pic("tstop", 0.09f), V(0, 0, 0), Out, w, H * s);
                // a hood over the button, open below: not hit by a shoulder
                var bc = Px(256, 366, W, H, s); var arc = new Vector3[13]; for (int i = 0; i < 13; i++) { float a = Mathf.PI * i / 12f; arc[i] = bc + V(Mathf.Cos(a) * 0.080f, Mathf.Sin(a) * 0.080f, 0.030f); } for (int i = 0; i < 12; i++) { var a = arc[i]; var b = arc[i + 1]; var mid = (a + b) * 0.5f; float len = (b - a).magnitude + 0.002f; BoxQ(m, mid - V(0, 0, 0.001f), V(len, 0.004f, 0.060f), Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg), red); }
                Still($"{name}'s emergency stop", m, g, c, q, MapKit.Col.Mesh, 1f); Push(g, name + " off", c + q * bc, q, 0.050f, redCap, true);
            }
        }

        /// <summary>A post at the end of an escalator's balustrade: stop, the key that runs it, the button that turns it round. `foot` on the floor in its middle, facing `n`.</summary>
        internal static void Newel(Transform g, string name, Vector3 foot, Vector3 n, float w, Material steel, bool lamp, string pic = "escal")
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); float h2 = w / 2;
            m.Box(V(-h2 - 0.012f, 0f, -0.122f), V(h2 + 0.012f, 0.05f, 0.012f), dark); m.Box(V(-h2, 0.05f, -0.11f), V(h2, 0.78f, 0f), steel); Prism(m, steel, -h2, h2, new Vector2(0f, 0.78f), new Vector2(0.004f, 0.80f), new Vector2(-0.092f, 1.170f), new Vector2(-0.11f, 1.170f), new Vector2(-0.11f, 0.78f)); Still($"{name}'s post", m, g, foot, q, MapKit.Col.Mesh, 0.8f);
            const float W = 512f, H = 640f; float s = (w - 0.02f) / W; var out0 = V(0, 0.096f, 0.370f).normalized; var pq = q * Quaternion.LookRotation(out0); var at = foot + q * (V(0, 0.985f, -0.044f) + out0 * 0.0045f); Vector3 P(float x, float y) => at + pq * Px(x, y, W, H, s);
            var f = new MB(K); Face0(f, Pic(pic, 0.05f), W * s, H * s, dark); Still($"{name}'s panel", f, g, at, pq, MapKit.Col.None, 1f, false);
            Push(g, name + " off", P(256, 214), pq, 0.042f, redCap, true); Key(g, name + " on", P(140, 470), pq); Push(g, name + " turn", P(372, 470), pq, 0.0215f, blueCap, false); if (lamp) LampAt(g, name, P(256, 548), pq, 0.009f);
        }
    }
}