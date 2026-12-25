using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (179) the ski town's own controls (owner, of the wood chipper: "its a yellow box that controls it, it should have its own thing"). Names as in Controls.cs.
    internal static partial class Controls
    {
        /// <summary>A wood chipper's feed bar: a red hoop over the mouth of its hopper, hinged at both sides; pushed in it runs, pulled out it stops. `hinge` = the middle between
        /// its hinges, `n` = out of the mouth.</summary>
        internal static void FeedBar(Transform g, string name, Vector3 hinge, Vector3 n, float half, float up)
        {
            var q = Quaternion.LookRotation(n); var red = K.Plain("ct_feedbar", new Color(0.62f, 0.035f, 0.03f), 0.55f, 0.1f); var yel = K.Plain("ct_feedyel", new Color(0.86f, 0.62f, 0.08f), 0.5f);
            var b = new MB(K); foreach (var s in new[] { -1f, 1f }) { Drum(b, dark, V(s * (half - 0.05f), 0, 0), V(s * (half + 0.045f), 0, 0), 0.055f, 20, dark); Drum(b, chromeM, V(s * (half + 0.045f), 0, 0), V(s * (half + 0.058f), 0, 0), 0.026f, 8, chromeM); } Still($"{name}'s bar hinges", b, g, hinge, q, MapKit.Col.None, 0.5f);
            var t = Sw(g, name + " flip", hinge, q * Quaternion.Euler(24f, 0, 0), V(0, up, 0), V(half * 2f + 0.10f, 0.17f, 0.17f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Over", Quaternion.Euler(-46f, 0, 0));
            var m = new MB(K); float r = 0.021f, k = 0.16f; m.Tube(red, Bent(V(-half, 0, 0), V(-half, up * 0.5f, 0), V(-half, up - k, 0), V(-half + k * 0.32f, up - k * 0.32f, 0), V(-half + k, up, 0), V(0, up, 0), V(half - k, up, 0), V(half - k * 0.32f, up - k * 0.32f, 0), V(half, up - k, 0), V(half, up * 0.5f, 0), V(half, 0, 0)), r, 12);
            for (int i = 0; i < 7; i++) { float x = -0.30f + i * 0.10f; Drum(m, i % 2 == 0 ? yel : blackP, V(x - 0.05f, up, 0), V(x + 0.05f, up, 0), r + 0.004f, 14, i % 2 == 0 ? yel : blackP); }
            foreach (var s in new[] { -1f, 1f }) Drum(m, chromeM, V(s * half - 0.03f, 0, 0), V(s * half + 0.03f, 0, 0), 0.036f, 16, chromeM);
            Bit("Feed bar", m, t, t.position, t.rotation, true);
        }

        /// <summary>The engine's own panel beside it: a key, a dial for the drum's speed, a red stop. `at` = the middle of its face. Picture 512 x 384: key (118, 236), dial (262, 214), stop (408, 240), lamp (118, 128).</summary>
        internal static void EnginePanel(Transform g, string name, string pic, Vector3 at, Vector3 n, Material body)
        {
            const float W = 512f, H = 384f, s = 0.36f / W; var q = Quaternion.LookRotation(n); float w = W * s, h = H * s; var m = new MB(K);
            m.Box(V(-w / 2 - 0.012f, -h / 2 - 0.012f, -0.075f), V(w / 2 + 0.012f, h / 2 + 0.012f, -0.0015f), body); m.Box(V(-w / 2 - 0.018f, h / 2 + 0.010f, -0.080f), V(w / 2 + 0.018f, h / 2 + 0.018f, 0.030f), body); PanelN(m, Pic(pic, 0.05f), V(0, 0, 0), Out, w, h);
            foreach (var x in new[] { -1f, 1f }) foreach (var y in new[] { -1f, 1f }) Bolt(m, V(x * (w / 2 - 0.012f), y * (h / 2 - 0.012f), 0), 0.005f);
            m.Tube(rubberM, Bent(V(0.04f, -h / 2 - 0.01f, -0.04f), V(0.045f, -h / 2 - 0.10f, -0.045f), V(0.03f, -h / 2 - 0.20f, -0.09f)), 0.010f, 8); Drum(m, blackP, Px(262, 214, W, H, s), Px(262, 214, W, H, s, 0.010f), 0.060f, 32, blackP, 0.053f); Still($"{name}'s panel", m, g, at, q, MapKit.Col.Mesh, 1f);
            Key(g, name + " on", at + q * Px(118, 236, W, H, s), q); Push(g, name + " off", at + q * Px(408, 240, W, H, s), q, 0.040f, redCap, true); LampAt(g, name, at + q * Px(118, 128, W, H, s), q, 0.010f);
            Dial(g, name, at + q * Px(262, 224, W, H, s, 0.002f), q, 0.042f, 50f);
        }
        static void Dial(Transform g, string name, Vector3 at, Quaternion q, float len, float each)
        {
            var nd = new GameObject("Needle " + name).transform; nd.SetParent(g, false); nd.SetPositionAndRotation(at, q * Quaternion.Euler(0, 0, -each)); Empty(nd, "Over", Quaternion.Euler(0, 0, 2f * each));
            var m = new MB(K); m.Box(V(-0.0011f, -len * 0.2f, 0.001f), V(0.0011f, len, 0.0024f), redGrip); Drum(m, blackP, V(0, 0, 0), V(0, 0, 0.005f), 0.0065f, 12, blackP); Bit("Hand", m, nd, at, nd.rotation);
        }

        /// <summary>A walk-behind machine's own: a red bail along its handlebar, squeezed to it by whoever drives; here wired down for good. `mid` = the middle of the bar between its
        /// grips, `n` = towards who walks behind it. Everything hangs on `g` (it moves).</summary>
        internal static void Bail(Transform g, string name, Vector3 mid, Vector3 n, float half)
        {
            var q = Quaternion.LookRotation(n); var red = K.Plain("ct_feedbar", new Color(0.62f, 0.035f, 0.03f), 0.55f, 0.1f); var t = Sw(g, name + " flip", mid, q * Quaternion.Euler(-38f, 0, 0), V(0, 0.115f, 0), V(half * 1.1f, 0.13f, 0.09f)); Empty(t, "Cap", Quaternion.identity); Empty(t, "Over", Quaternion.Euler(52f, 0, 0));
            var m = new MB(K); m.Tube(red, Bent(V(-half, 0, 0), V(-half, 0.08f, 0.004f), V(-half + 0.04f, 0.135f, 0.006f), V(0, 0.145f, 0.006f), V(half - 0.04f, 0.135f, 0.006f), V(half, 0.08f, 0.004f), V(half, 0, 0)), 0.0085f, 9); m.Box(V(-0.055f, 0.125f, -0.004f), V(0.055f, 0.165f, 0.004f), redGrip); foreach (var s in new[] { -1f, 1f }) Drum(m, chromeM, V(s * half - 0.012f, 0, 0), V(s * half + 0.012f, 0, 0), 0.016f, 12, chromeM); Bit("Bail", m, t, t.position, t.rotation);
            // on the dash beside it: a red stop on its stem, the lamp
            Push(g, name + " off", mid + q * V(-half + 0.05f, 0.035f, -0.10f), Quaternion.LookRotation(Quaternion.AngleAxis(-55f, q * Vector3.right) * n, Vector3.up), 0.022f, redCap, true); LampAt(g, name, mid + q * V(half - 0.06f, 0.032f, -0.10f), Quaternion.LookRotation(Quaternion.AngleAxis(-55f, q * Vector3.right) * n, Vector3.up), 0.010f);
        }

        /// <summary>A storm siren on its post, set off by the lever of the box under it. Picture 320 x 480, lamp (160, 96).</summary>
        internal static void Siren(Transform g, string name, Vector3 foot, Vector3 n, Material post, Material body, Material horn)
        {
            var q = Quaternion.LookRotation(n); var m = new MB(K); m.Cyl(post, V(0, -0.4f, -0.16f), 0.060f, 4.3f, 14, true); m.Box(V(-0.16f, -0.02f, -0.32f), V(0.16f, 0.03f, 0f), dark);
            for (int i = 0; i < 4; i++) { var d = Quaternion.Euler(0, 45f + i * 90f, 0); int o = m.V.Count; Lathe(m, horn, Vector3.zero, new[] { (0.055f, 0f), (0.075f, 0.10f), (0.13f, 0.26f), (0.23f, 0.40f), (0.235f, 0.42f) }, 22, true, blackP); m.Turn(o, V(0, 3.62f, -0.16f), d * Quaternion.Euler(84f, 0, 0)); } m.Cyl(horn, V(0, 3.44f, -0.16f), 0.13f, 0.36f, 20, true, true); m.Cyl(dark, V(0, 3.80f, -0.16f), 0.17f, 0.03f, 20, true, true); m.Tube(blackP, new[] { V(0.055f, 1.62f, -0.12f), V(0.066f, 2.4f, -0.12f), V(0.055f, 3.44f, -0.13f) }, 0.010f, 7);
            Still($"{name}'s siren", m, g, foot, q, MapKit.Col.Mesh, 0.5f);
            SideSwitch(g, name, "snow_siren", 320f, 480f, foot + q * V(0, 1.38f, 0.045f), n, 0.42f, 0.13f, body, new Vector2(160f, 96f), true, 0f); Marker("Siren", foot + q * V(0, 3.7f, -0.16f), g);
        }
    }
}
