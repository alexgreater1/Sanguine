using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (162) what is pressed in the hospital: the surgeon's touch screen, the lift's panels, the machines' own panels (no yellow boxes here any more).
    // For the game side (Plugin/FlowCore.Hospital.cs): "Touch <name>" = a collider, its +z out of the panel, "Cap" what is pushed in, "Lit" what shows while it is on or
    // chosen, "Gone" what covers it when it can't be done any more; "Lamp <name>" a machine's lamp. Pictures: tools/maps/morgue-signs.ps1 (the same numbers, in pixels).
    public static partial class Morgue
    {
        // a panel's own space: x to the viewer's LEFT, y up, z out of it; (px, py) = a place on its picture of W x H pixels, `s` metres a pixel
        static Vector3 Px(float px, float py, float W, float H, float s, float z = 0f) => V((W * 0.5f - px) * s, (H * 0.5f - py) * s, z);
        static Material GlowM(string key, float r, float g, float b, float k) => K.Glow("mo_" + key, new Color(r, g, b), new Color(r * k, g * k, b * k), bakes: false);
        static GameObject Bit(string name, MB m, Transform parent, Vector3 at, Quaternion q, bool shadows = false) { var go = K.Put(name, m, Vector3.zero, parent, MapKit.Col.None, 1f, shadows, false, Amb); go.transform.SetPositionAndRotation(at, q); return go; }
        static Transform TouchAt(Transform g, string name, Vector3 at, Quaternion q, float w, float h, float deep = 0.03f)
        {
            var go = new GameObject("Touch " + name); go.transform.SetParent(g, false); go.transform.SetPositionAndRotation(at, q); var bc = go.AddComponent<BoxCollider>(); bc.center = V(0, 0, deep * 0.4f); bc.size = V(w, h, deep); return go.transform;
        }
        // a round push button with a ring of light round it (`cap` its colour; `ring` = none: a mushroom head, as an emergency stop)
        static void PushB(Transform g, string name, Vector3 at, Quaternion q, float r, Material cap, Material ring, bool mushroom = false)
        {
            var t = TouchAt(g, name, at, q, r * 2.3f, r * 2.3f, mushroom ? 0.06f : 0.03f); var m = new MB(K);
            if (mushroom) { Drum(m, steelDark, V(0, 0, 0), V(0, 0, 0.018f), r * 0.45f, 16, steelDark); Drum(m, cap, V(0, 0, 0.018f), V(0, 0, 0.032f), r, 26, cap); Drum(m, cap, V(0, 0, 0.032f), V(0, 0, 0.040f), r * 0.86f, 26, cap); }
            else { Drum(m, cap, V(0, 0, 0), V(0, 0, 0.012f), r, 26, cap); CapDisc(m, chrome, V(0, 0, 0.0124f), Fwd, r, 26, r * 0.86f); }
            Bit("Cap", m, t, at, q);
            var rim = new MB(K); Drum(rim, chrome, V(0, 0, 0), V(0, 0, 0.004f), r * 1.24f, 28, chrome); Bit("Rim", rim, t, at, q);
            if (ring != null) { var l = new MB(K); Drum(l, ring, V(0, 0, 0.003f), V(0, 0, 0.0065f), r * 1.20f, 28, ring, r * 1.02f); Bit("Lit", l, t, at, q).SetActive(false); }
        }
        static readonly Vector3 PanelBack = V(0, 0, -0.012f);
        // the board itself: its picture, a steel case behind it
        static void Board(MB m, Material pic, float w, float h, float deep, Material side) { m.Box(V(-w / 2 - 0.006f, -h / 2 - 0.006f, -deep), V(w / 2 + 0.006f, h / 2 + 0.006f, -0.001f), side); PanelN(m, pic, V(0, 0, 0f), Fwd, w, h); }

        // ---- the surgeon's screen
        internal static readonly string[] OpTiles = { "Drill", "ArmR", "Chest", "KneeR", "LegR", "Head", "ArmL", "Belly", "KneeL", "LegL", "Needle", "Alive", "Peel", "Strap", "Release", "Stop", "Drive", "TearHead", "TearArmR", "TearArmL", "TearLegR", "TearLegL", "TearTwo", "Sear", "Acid", "Frost", "Staple", "Sew", "Shock", "Lights" };
        // (164: where each lies on touch.png, 1536 x 1140 (172: a row more): the same numbers in morgue-signs.ps1)
        static Rect OpTile(int i) => i == 28 ? new Rect(1147f, 744f, 349f, 100f) : i == 29 ? new Rect(1220f, 980f, 276f, 130f) : i >= 23 ? new Rect(40f + (i - 23) * 295f, 860f, 276f, 100f) : i < 10 ? new Rect(i < 5 ? 40f : 1136f, 108f + (i % 5) * 106f, 360f, 94f) : i < 13 ? new Rect(40f + (i - 10) * 369f, 744f, 349f, 100f) : i < 17 ? new Rect(40f + (i - 13) * 295f, 980f, 276f, 130f) : new Rect(262f + (i - 17) * 207f, 642f, 193f, 86f);      // (168: the last six, what the claw tears off)
        static void TouchScreen(Transform g, Vector3 at, float yaw)
        {
            const float W = 1536f, H = 1140f, s = 1.10f / W; var q = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-9f, 0, 0); var m = new MB(K); var scr = K.Sign("mo_touch", "touch.png", 1.15f, smooth: 0.8f);
            m.Box(V(-0.58f, -0.442f, -0.035f), V(0.58f, 0.442f, -0.002f), housing); m.Box(V(-0.562f, -0.424f, -0.003f), V(0.562f, 0.424f, -0.0008f), black); PanelN(m, scr, V(0, 0, 0), Fwd, W * s, H * s); m.Box(V(-0.16f, -0.13f, -0.075f), V(0.16f, 0.13f, -0.035f), steelDark); Place(m, 0, at, q);
            var foot = new Vector3(at.x, 0f, at.z) - Quaternion.Euler(0, yaw, 0) * V(0, 0, 0.09f); m.Cyl(steel, foot, 0.27f, 0.03f, 32, true); m.Tube(brushed, new[] { foot + V(0, 0.03f, 0), foot + V(0, at.y + 0.02f, 0) }, 0.032f, 16); Put("Surgeon's screen", m, new Vector3(at.x, at.y, at.z), g);
            Plate("Surgeon message", g, at + q * Px(1100f, 46f, W, H, s, 0.0014f), q, 0.587f, 0.0458f, (m2, mat) => Mk2Say(m2, mat, "TOUCH WHAT SHOULD BE DONE, OR DO IT YOURSELF", 0.2855f, 0.0204f, 0.0116f, 0.0205f));
            var amber2 = GlowM("touchlit", 1f, 0.62f, 0.10f, 1.9f); var gone = K.Sign("mo_touchgone", "touchgone.png", 0.9f, smooth: 0.8f, bakes: false);
            for (int i = 0; i < OpTiles.Length; i++)
            {
                var tile = OpTile(i); float x = tile.x, y = tile.y, w = tile.width, h = tile.height; var c = at + q * Px(x + w / 2, y + h / 2, W, H, s); var t = TouchAt(g, "Op " + OpTiles[i], c, q, w * s, h * s);
                var cap = new GameObject("Cap"); cap.transform.SetParent(t, false);
                float hw = w * s / 2, hh = h * s / 2; const float T = 0.0075f; var l = new MB(K); foreach (var k in new[] { -1f, 1f }) { l.Box(V(-hw, k * (hh - T / 2) - T / 2, 0.0012f), V(hw, k * (hh - T / 2) + T / 2, 0.003f), amber2); l.Box(V(k * (hw - T / 2) - T / 2, -hh, 0.0012f), V(k * (hw - T / 2) + T / 2, hh, 0.003f), amber2); } Bit("Lit", l, t, c, q).SetActive(false);
                if ((i < 13 || i > 16) && i != 29) { var d = new MB(K); PanelN(d, gone, V(0, 0, 0.0008f), Fwd, w * s, h * s); Bit("Gone", d, t, c, q).SetActive(false); }
            }
        }

        // ---- (166) what it says: a display on its forearm, a message window in the head of the touch screen. The letters on them are the game side's
        // (Plugin/FlowCore.Surgeon.Screen.cs: the same sizes, and the same places on mk2.png); here only their dark plates
        const float DispW = 0.240f, DispH = 0.150f; const float DispK = 0.80f; static readonly Vector3 DispAt = V(0.200f, 0.905f, -0.060f); static readonly Quaternion DispQ = Quaternion.LookRotation(V(0, 0, -1f), V(0, -1f, 0));
        static Material Mk2() => K.Sign("mo_mk2", "mk2.png", 1.35f, smooth: 0.75f, bakes: false, size: 2048);
        static void DisplayCase(MB m)
        {
            int o = m.V.Count; const float DispW = Morgue.DispW * DispK, DispH = Morgue.DispH * DispK; m.Box(V(-DispW / 2 - 0.011f, -DispH / 2 - 0.011f, -0.020f), V(DispW / 2 + 0.011f, DispH / 2 + 0.011f, -0.0012f), enamel); m.Box(V(-DispW / 2 - 0.004f, -DispH / 2 - 0.004f, -0.0014f), V(DispW / 2 + 0.004f, DispH / 2 + 0.004f, -0.0006f), black);
            m.Box(V(-0.030f, -0.028f, -0.030f), V(0.030f, 0.028f, -0.019f), steelDark); Place(m, o, DispAt, DispQ); m.Tube(steelDark, new[] { V(0.055f, 0.985f, -0.010f), V(0.115f, 0.955f, -0.022f), DispAt + V(0, 0, 0.026f) }, 0.011f, 10);
        }
        // a plate w x h of that picture: (px, py, pw, ph) = where on it, in pixels
        static void Mk2Cell(MB m, Material mat, float x, float y, float w, float h, float px, float py, float pw, float ph, float z)
        {
            float u0 = px / 1024f, u1 = (px + pw) / 1024f, v0 = 1f - py / 2048f, v1 = 1f - (py + ph) / 2048f; m.Quad(mat, V(x, y - h, z), V(x, y, z), V(x - w, y, z), V(x - w, y - h, z), V2(u0, v1), V2(u0, v0), V2(u1, v0), V2(u1, v1));
        }
        static void Mk2Say(MB m, Material mat, string t, float x, float y, float adv, float high) { for (int i = 0; i < t.Length; i++) { int c = t[i] - 32; if (c > 0) Mk2Cell(m, mat, x - i * adv, y, adv, high, (c % 16) * 64f + 9f, c / 16 * 80f, 46f, 80f, 0.0006f); } }
        static GameObject Plate(string name, Transform parent, Vector3 at, Quaternion q, float w, float h, System.Action<MB, Material> more)
        {
            var m = new MB(K); var mat = Mk2(); Mk2Cell(m, mat, w / 2, h / 2, w, h, 20f, 20f, 24f, 40f, 0f); more(m, mat); return Bit(name, m, parent, at, q);
        }
        static void Display(Transform fore)
        {
            var go = Plate("Surgeon screen", fore, V(0, 0, 0), Quaternion.identity, DispW, DispH, (m, mat) => { float l = DispW / 2, t = DispH / 2; Mk2Cell(m, mat, l - 0.006f, t - 0.006f, 0.094f, 0.094f, 2 * 256f + 4f, 772f, 248f, 248f, 0.0006f); Mk2Say(m, mat, "READY", l - 0.106f, t - 0.007f, 0.0178f, 0.030f); Mk2Say(m, mat, "NO PATIENT", l - 0.106f, t - 0.060f, 0.0102f, 0.0178f); });
            go.transform.localPosition = DispAt; go.transform.localRotation = DispQ; go.transform.localScale = Vector3.one * DispK;
        }

        // ---- the lift: beside its doors on both floors, and in the car
        static void LiftPanels(Transform g)
        {
            var amberCap = GlowM("btnlift", 0.80f, 0.83f, 0.84f, 0.16f); var ring = GlowM("ringlift", 1f, 0.55f, 0.08f, 2.2f); var red = GlowM("btnred", 0.72f, 0.04f, 0.04f, 0.30f); var key = GlowM("btnkey", 0.10f, 0.34f, 0.50f, 0.25f);
            var hall = K.Sign("mo_lifthall", "lifthall.png", 0.04f); var inCar = K.Sign("mo_liftcar", "liftcar.png", 0.06f); var sG = K.Sign("mo_liftg", "liftg.png", 1.7f, smooth: 0.8f, bakes: false); var s1 = K.Sign("mo_lift1", "lift1.png", 1.7f, smooth: 0.8f, bakes: false);
            void Shows(string name, Transform parent, Vector3 at, Quaternion q, float w) { for (int f = 0; f < 2; f++) { var d = new MB(K); PanelN(d, f == 0 ? sG : s1, V(0, 0, 0), Fwd, w, w * 0.5f); Bit($"{name} {f}", d, parent, at, q).SetActive(f == 0); } }
            var back = Quaternion.LookRotation(Back);
            for (int f = 0; f < 2; f++)
            {
                const float W = 320f, H = 896f, s = 0.22f / W; var at = V(6.795f, f * UP + 1.28f, 14.886f); var m = new MB(K); Board(m, hall, W * s, H * s, 0.013f, brushed); Place(m, 0, at, back); Put($"Lift panel {f}", m, at, g, lm: 0.6f); Vector3 P(float x, float y) => at + back * Px(x, y, W, H, s);
                PushB(g, $"Lift call {f}", P(160, 250), back, 0.032f, amberCap, ring); PushB(g, $"Lift doors {f}", P(160, 472), back, 0.023f, key, ring); PushB(g, $"Lift brake {f}", P(160, 762), back, 0.036f, red, null, true);
            }
            // what floor it is on, over the doors: one picture a floor on both of them (the game side shows the right one)
            for (int f = 0; f < 2; f++) { var d = new MB(K); foreach (var y in new[] { 0f, UP }) PanelN(d, f == 0 ? sG : s1, V(5.5f, y + 2.58f, 14.871f), Back, 0.42f, 0.21f); var go = K.Put($"Lift shows {f}", d, V(5.5f, 2.58f, 14.871f), g, MapKit.Col.None, 1f, false, false, Amb); go.SetActive(f == 0); }
            {
                var car = g.Find("Lift car"); const float W = 384f, H = 1184f, s = 0.25f / W; var q = Quaternion.LookRotation(Left); var at = V(6.684f, 1.30f, 15.45f); var m = new MB(K); Board(m, inCar, W * s, H * s, 0.014f, brushed); Bit("Lift car panel", m, car, at, q, true); Vector3 P(float x, float y, float z = 0f) => at + q * Px(x, y, W, H, s, z);
                Shows("Lift car shows", car, P(192, 110, 0.0012f), q, 0.158f); PushB(car, "Lift go 1", P(262, 356), q, 0.031f, amberCap, ring); PushB(car, "Lift go 0", P(262, 526), q, 0.031f, amberCap, ring); PushB(car, "Lift doors car", P(268, 730), q, 0.024f, key, ring); PushB(car, "Lift brake car", P(192, 1004), q, 0.046f, red, null, true);
            }
        }

        // ---- a machine's own panel: its picture, a green and a red button, a lamp between them
        static void MachinePanel(Transform g, string name, string pic, Vector3 at, Quaternion q, float w, Material side, float deep = 0.05f)
        {
            const float W = 576f, H = 384f; float s = w / W; var m = new MB(K); Board(m, K.Sign("mo_" + pic, pic + ".png", 0.10f), W * s, H * s, deep, side); Place(m, 0, at, q); Put($"{name}'s panel", m, at, g, lm: 0.6f);
            PushB(g, name + " on", at + q * Px(145, 262, W, H, s), q, 44f * s, GlowM("btngo", 0.06f, 0.52f, 0.16f, 0.5f), null); PushB(g, name + " off", at + q * Px(431, 262, W, H, s), q, 44f * s, GlowM("btnstop", 0.66f, 0.05f, 0.04f, 0.45f), null);
            var l = new MB(K); Drum(l, K.Glow($"mo_lamp_{name}", new Color(0.55f, 0.36f, 0.08f), new Color(0.04f, 0.025f, 0.005f), bakes: false), V(0, 0, 0), V(0, 0, 0.012f), 15f * s, 16); Bit($"Lamp {name}", l, g, at + q * Px(288, 262, W, H, s), q);
        }
        static void Boxes()
        {
            LiftPanels(gG.Find("Lift things"));
            // the ironer's on an arm over the end of it, the retort's in its front, the magnet's on the wall under the window
            var a = new MB(K); a.Tube(steel, new[] { V(10.425f, 1.40f, 20.62f), V(10.425f, 1.60f, 20.60f), V(10.425f, 1.63f, 20.50f) }, 0.018f, 10); Put("Ironer's arm", a, V(10.425f, 1.5f, 20.55f), gG.Find("Laundry things")); MachinePanel(gG.Find("Laundry things"), "Ironer", "pan_ironer", V(10.46f, 1.62f, 20.44f), Quaternion.LookRotation(V(0, 0.18f, -1f)), 0.46f, white);
            MachinePanel(gG.Find("Crematory things"), "Cremator", "pan_cremator", V(-4.5f, 1.35f, 24.142f), Quaternion.LookRotation(Back), 0.72f, steelDark, 0.012f);
            MachinePanel(gG.Find("Control things"), "Magnet", "pan_magnet", V(13.45f, 1.24f, 7.645f), Quaternion.LookRotation(Fwd), 0.36f, white, 0.044f);
        }
    }
}