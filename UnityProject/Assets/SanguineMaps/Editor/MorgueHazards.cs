using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (161) what the game side runs in the hospital (Plugin/FlowCore.Hospital*.cs, FlowCore.Surgeon.cs): what is pressed: MorguePanels.cs) - the magnet's loose steel, what is left in the retort
    public static partial class Morgue
    {
        // what is steel in the MRI's room and not bolted down: things of their own, they will fly
        static void LooseSteel()
        {
            var g = gG.Find("MRI things"); int n = 0;
            void Thing(MB m, Vector3 at, float yaw, float mid) { Place(m, 0, V(0, -mid, 0), 0f); var go = K.Put($"Magnet thing {n++}", m, Vector3.zero, g, MapKit.Col.Hull, 1f, true, false, Amb); go.transform.SetPositionAndRotation(at + V(0, mid, 0), Quaternion.Euler(0, yaw, 0)); }
            var b = new MB(K); Lathe(b, teal, V(0, 0, 0), new[] { (0.10f, 0f), (0.115f, 0.02f), (0.115f, 1.10f), (0.095f, 1.20f), (0.04f, 1.27f), (0.035f, 1.31f) }, 20); Lathe(b, white, V(0, 1.10f, 0), new[] { (0.117f, 0f), (0.097f, 0.10f), (0.042f, 0.17f) }, 20); b.Cyl(brass, V(0, 1.31f, 0), 0.02f, 0.07f, 10, true); BoxQ(b, V(0, 1.39f, 0), V(0.09f, 0.02f, 0.02f), Quaternion.Euler(0, 35f, 0), chrome); Thing(b, V(10.55f, 0, 6.95f), 0f, 0.66f);
            var s = new MB(K); Cushion(s, black, V(0, 0.60f, 0), V(0.36f, 0.06f, 0.36f), Quaternion.identity, 0.5f); s.Tube(chrome, new[] { V(0, 0.08f, 0), V(0, 0.58f, 0) }, 0.022f, 12); for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0, i * 72f, 0); s.Tube(chrome, new[] { V(0, 0.10f, 0), q * V(0, 0.055f, 0.24f) }, 0.013f, 8); s.Cyl(rubber, q * V(0, 0f, 0.24f), 0.022f, 0.05f, 10, true); } Thing(s, V(11.6f, 0, 6.75f), 20f, 0.42f);
            var t = new MB(K); foreach (var y in new[] { 0.30f, 0.84f }) { t.Box(V(-0.30f, y, -0.21f), V(0.30f, y + 0.012f, 0.21f), stain); foreach (var z in new[] { -0.21f, 0.20f }) t.Box(V(-0.30f, y, z), V(0.30f, y + 0.035f, z + 0.01f), stain); } foreach (var x in new[] { -0.29f, 0.29f }) foreach (var z in new[] { -0.2f, 0.2f }) { t.Tube(chrome, new[] { V(x, 0.07f, z), V(x, 0.86f, z) }, 0.010f, 8); Drum(t, rubber, V(x - 0.01f, 0.035f, z), V(x + 0.01f, 0.035f, z), 0.035f, 12); } Thing(t, V(10.75f, 0, 5.6f), 88f, 0.5f);
            var d = new MB(K); for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0, i * 72f, 0); d.Tube(chrome, new[] { V(0, 0.09f, 0), q * V(0, 0.05f, 0.27f) }, 0.012f, 7); } d.Tube(chrome, new[] { V(0, 0.08f, 0), V(0, 1.86f, 0) }, 0.013f, 10); foreach (var x in new[] { -1f, 1f }) d.Tube(chrome, new[] { V(0, 1.86f, 0), V(x * 0.12f, 1.88f, 0), V(x * 0.15f, 1.84f, 0) }, 0.006f, 6); Thing(d, V(18.95f, 0, 5.9f), 10f, 0.75f);
            var e = new MB(K); Extinguisher(e, V(0, 0, 0)); Thing(e, V(19.35f, 0, 3.1f), -90f, 0.25f);
            // the knives, scissors and chisels on the trolley's top, points along +z
            var top = V(10.75f, 0.857f, 5.6f);
            for (int i = 0; i < 10; i++)
            {
                var k = new MB(K); int kind = i % 4;
                if (kind == 0) { k.Box(V(-0.004f, -0.002f, -0.09f), V(0.004f, 0.002f, 0.03f), chrome); Face(k, chrome, Vector3.up, V(-0.004f, 0.0005f, 0.03f), V(-0.002f, 0.0005f, 0.072f), V(0.004f, 0.0005f, 0.055f), V(0.004f, 0.0005f, 0.03f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); Face(k, chrome, Vector3.down, V(0.004f, 0.0004f, 0.03f), V(0.004f, 0.0004f, 0.055f), V(-0.002f, 0.0004f, 0.072f), V(-0.004f, 0.0004f, 0.03f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); }
                else if (kind == 1) foreach (var x in new[] { -1f, 1f }) { k.Tube(chrome, new[] { V(x * 0.012f, 0, -0.045f), V(0, 0, 0.02f), V(-x * 0.003f, 0, 0.09f) }, 0.0028f, 6); k.Tube(chrome, Enumerable.Range(0, 11).Select(j => V(x * 0.018f + Mathf.Cos(j * 0.6283f) * 0.012f, 0, -0.06f + Mathf.Sin(j * 0.6283f) * 0.017f)).ToArray(), 0.0024f, 5); }
                else if (kind == 2) { k.Box(V(-0.007f, -0.004f, -0.10f), V(0.007f, 0.004f, 0.01f), black); k.Box(V(-0.009f, -0.0012f, 0.01f), V(0.009f, 0.0012f, 0.12f), chrome); }
                else { k.Tube(chrome, new[] { V(0, 0, -0.09f), V(0, 0, 0.06f), V(0, 0.004f, 0.10f) }, 0.0035f, 7); }
                var go = K.Put($"Magnet blade {i}", k, Vector3.zero, g, MapKit.Col.None, 1f, false, false, Amb * 1.2f); go.transform.SetPositionAndRotation(top + V((i % 2 - 0.5f) * 0.17f, 0.003f, -0.20f + (i / 2) * 0.10f), Quaternion.Euler(0, 90f + R(-9f, 9f), 0));
            }
        }

        // what the fire leaves of somebody: ash along the chamber's floor, burnt bones in it (hidden until then)
        static void Remains()
        {
            var g = gG.Find("Crematory things"); var m = new MB(K); const float X = -3.35f, Z0r = 24.45f, Z1r = 26.35f, Y = 0.853f; const int NU = 44, NV = 14; int o = m.V.Count; var at = new Vector3[NU + 1, NV + 1]; var idx = new int[NU + 1, NV + 1];
            for (int i = 0; i <= NU; i++) for (int j = 0; j <= NV; j++) { float u = i / (float)NU, v = j / (float)NV * 2f - 1f, z = Mathf.Lerp(Z0r, Z1r, u), w = 0.24f + 0.06f * Mathf.PerlinNoise(u * 7f, 3.1f); float h = 0.075f * Mathf.Pow(Mathf.Clamp01(1f - v * v), 0.8f) * Mathf.Clamp01(Mathf.Min(u, 1f - u) * 9f) * (0.45f + 0.9f * Mathf.PerlinNoise(u * 13f, v * 2.2f + 9f)) + 0.006f * Mathf.PerlinNoise(u * 60f, v * 9f); at[i, j] = V(X + v * w, Y + Mathf.Max(h, 0f) * (Mathf.Abs(v) > 0.999f ? 0f : 1f), z); }
            for (int i = 0; i < NU; i++) for (int j = 0; j < NV; j++) { var a = at[i, j]; var b = at[i + 1, j]; var c = at[i + 1, j + 1]; var d = at[i, j + 1]; var n = Vector3.Cross(b - a, d - a); if (n.y < 0) n = -n; Face(m, ash, n.normalized, a, d, c, b, V2(a.x * 2f, a.z * 2f), V2(d.x * 2f, d.z * 2f), V2(c.x * 2f, c.z * 2f), V2(b.x * 2f, b.z * 2f)); }
            for (int i = 0; i < 16; i++) { var p = V(X + R(-0.16f, 0.16f), Y + 0.045f + R(0f, 0.02f), R(Z0r + 0.2f, Z1r - 0.2f)); var q = Quaternion.Euler(R(-14f, 14f), R(0f, 180f), 0); float len = R(0.05f, 0.17f), r = R(0.008f, 0.015f); m.Tube(cream, new[] { p - q * V(0, 0, len), p + q * V(0, R(-0.01f, 0.01f), 0), p + q * V(0, 0, len) }, r, 9); foreach (var s in new[] { -1f, 1f }) if (R() < 0.6f) Cushion(m, cream, p + q * V(0, 0, s * len), V(r * 3.2f, r * 2.4f, r * 3f), q, 0.8f, 12, 6); }
            // his skull, on its side, its dark eyes
            { int k = m.V.Count; Cushion(m, cream, V(0, 0, 0), V(0.145f, 0.16f, 0.185f), Quaternion.identity, 0.75f, 26, 14); Cushion(m, cream, V(0, -0.075f, 0.055f), V(0.10f, 0.055f, 0.08f), Quaternion.identity, 0.5f, 16, 8); foreach (var s in new[] { -1f, 1f }) Cushion(m, black, V(s * 0.031f, -0.015f, 0.081f), V(0.036f, 0.034f, 0.022f), Quaternion.identity, 0.8f, 12, 6); Cushion(m, black, V(0, -0.045f, 0.088f), V(0.018f, 0.024f, 0.016f), Quaternion.identity, 0.8f, 10, 6); Place(m, k, V(X + 0.06f, Y + 0.095f, Z0r + 0.18f), Quaternion.Euler(12f, 205f, 38f)); }
            var go = K.Put("Retort remains", m, V(X, Y, (Z0r + Z1r) / 2), g, MapKit.Col.None, 1f, true, false, new Color(0.55f, 0.36f, 0.24f)); go.SetActive(false);
        }
    }
}