using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (179) the mountain over the town (owner: "an actual mountain on the map, with the cabin on top"; picked: the big lodge up there, a long steep slope to fall down; a blue morning
    // with a golden sun): its shape, the piste, the sled run with its jump onto the pond, the summit before the lodge, the rocks, the far mountains, the sky, pines near and far.
    // For the game side (Plugin/FlowCore.Snow.*.cs), by name:
    //   "Sled way N" (the run's middle, 1 m apart, y = its bottom; the last one is the edge of the jump), "Sled N" (+z the way it goes, y 0 = its runners; 0 waits at the start, the others beside it)
    //   "Snowball" (a ball of radius 1, scaled: waits on the edge behind its "Snowball chock"), "Siren" (where it howls), "Avalanche top" / "Avalanche foot", in "Hazard parts": "Avalanche lump N", "Avalanche heap N"
    //   "Pines N" and "Far pines N" (the same trees: the plugin shows the one or the other), "Far windows N" (glows in place of rooms too far off to be drawn)
    public static partial class Snow
    {
        internal const float TOP = 44f, TZ = 104f;                                           // the summit over the town; how far up the lodge stands from where it is drawn
        static readonly Vector2[] Steep = { new(30f, 0f), new(42f, 0.25f), new(56f, 0.58f), new(84f, 0.62f), new(96f, 0.80f), new(108f, 0.80f), new(113.5f, 0f) };     // (z, how steep the piste is there)
        const float Z30 = 30f, ZTop = 113.5f, ZStep = 0.25f; static float[] profY;
        static float ProfY(float z)
        {
            if (z <= Z30) return 0f; if (z >= ZTop) return TOP;
            if (profY == null)
            {
                int n = Mathf.RoundToInt((ZTop - Z30) / ZStep) + 1; profY = new float[n]; float y = 0f; float T(float q) { for (int i = 0; i + 1 < Steep.Length; i++) if (q <= Steep[i + 1].x) return Mathf.Lerp(Steep[i].y, Steep[i + 1].y, (q - Steep[i].x) / (Steep[i + 1].x - Steep[i].x)); return 0f; }
                for (int i = 1; i < n; i++) { y += T(Z30 + (i - 0.5f) * ZStep) * ZStep; profY[i] = y; } for (int i = 0; i < n; i++) profY[i] *= TOP / y;
            }
            float k = (z - Z30) / ZStep; int a = Mathf.Min((int)k, profY.Length - 2); return Mathf.Lerp(profY[a], profY[a + 1], k - a);
        }
        internal static float PisteX(float z) => 2.4f * Mathf.Sin((z - 36f) * 0.062f) * Smooth(36f, 52f, z) * (1f - Smooth(98f, 111f, z));
        static float PisteW(float z) => z < 40f ? Mathf.Lerp(7.4f, 8.6f, Mathf.Clamp01((z - 20f) / 20f)) : Mathf.Lerp(8.6f, 13f, Mathf.Clamp01((z - 40f) / 60f));
        internal static float MountH(float x, float z)
        {
            if (z <= 24f) return 0f; float ax = Mathf.Abs(x - PisteX(z)), y = ProfY(z);
            y += Smooth(PisteW(z) - 0.5f, PisteW(z) + 11f, ax) * Smooth(38f, 60f, z) * (1f - Smooth(101f, 112.5f, z)) * (2.6f + 3.4f * (N(x * 0.065f, z * 0.065f, 631) - 0.5f));      // the piste lies in a trough: what falls down it stays in it
            float off = Mathf.Max(WX0 - 3f - x, x - WX1 - 3f); if (off > 0f) y *= Mathf.Lerp(1f, 0.30f, Smooth(0f, 85f, off));
            if (z > 143f) { float k = z - 143f, dx = (x - 9f) / (30f + k * 0.35f); y += Smooth(0f, 88f, k) * (58f * Mathf.Exp(-dx * dx) + 16f * (1f - 2f * Mathf.Abs(N(x * 0.045f, z * 0.045f, 633) - 0.5f)) * Smooth(4f, 40f, k) - 6f); }
            return y;
        }
        static PhysicsMaterial slippery;
        static PhysicsMaterial Slippery()
        {
            if (slippery != null) return slippery; var p = $"{K.Built}/SnowSlope.physicMaterial"; slippery = new PhysicsMaterial("Snow slope") { dynamicFriction = 0.05f, staticFriction = 0.06f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            AssetDatabase.CreateAsset(slippery, p); return slippery;
        }

        // ------------------------------------------------------------------ the sled run: from the summit's west end, winding down the woods beside the piste, over a jump onto the pond
        static Vector3[] runP; static float[] runTilt; const float JumpZ = 26f, JumpY = 2.35f;
        static void Run0()
        {
            var k = new Vector2[] { new(-20.5f, 121f), new(-20.5f, 117.6f), new(-20.5f, 113.2f), new(-20.2f, 106.5f), new(-22.6f, 97.5f), new(-27f, 88.5f), new(-26.2f, 78.5f), new(-21.2f, 69f), new(-20.2f, 59.5f), new(-24.4f, 50f), new(-26.6f, 42f), new(-25.3f, 34f), new(-25f, JumpZ), new(-25f, 20f) };
            var f = new List<Vector2>(); for (int i = 1; i + 2 < k.Length; i++) for (int j = 0; j < 60; j++) { float t = j / 60f; var a = k[i - 1]; var b = k[i]; var c = k[i + 1]; var d = k[i + 2]; f.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t)); } f.Add(k[^2]);
            var l = new List<Vector2> { f[0] }; float run = 0f; for (int i = 1; i < f.Count; i++) { float s = (f[i] - f[i - 1]).magnitude; while (run + s >= 1f) { float u = (1f - run) / s; var p = Vector2.Lerp(f[i - 1], f[i], u); l.Add(p); f[i - 1] = p; s = (f[i] - p).magnitude; run = 0f; } run += s; } if ((l[^1] - k[^2]).magnitude > 0.3f) l.Add(k[^2]);
            var y = l.Select(p => MountH(p.x, p.y) + 0.12f).ToArray(); for (int r = 0; r < 5; r++) { var q = (float[])y.Clone(); for (int i = 1; i + 1 < y.Length; i++) q[i] = (y[i - 1] + 2f * y[i] + y[i + 1]) / 4f; y = q; }
            for (int i = 0; i < l.Count; i++) { float u = Mathf.Clamp01((JumpZ + 12f - l[i].y) / 12f); y[i] = Mathf.Lerp(y[i], Mathf.Max(y[i], 0.36f) + (JumpY - 0.36f) * u * u, Smooth(0f, 0.15f, u)); if (l[i].y > 113.8f) y[i] = TOP + 0.10f; }
            runP = new Vector3[l.Count]; runTilt = new float[l.Count]; for (int i = 0; i < l.Count; i++) runP[i] = V(l[i].x, y[i], l[i].y);
            var tl = new float[l.Count]; for (int i = 2; i + 2 < l.Count; i++) { var a = (l[i] - l[i - 2]).normalized; var b = (l[i + 2] - l[i]).normalized; tl[i] = Mathf.Clamp((a.x * b.y - a.y * b.x) * 170f, -34f, 34f); } for (int r = 0; r < 6; r++) for (int i = 1; i + 1 < tl.Length; i++) runTilt[i] = tl[i] = (tl[i - 1] + 2f * tl[i] + tl[i + 1]) / 4f;
            for (int i = 0; i < runTilt.Length; i++) runTilt[i] *= Mathf.Clamp01((l[i].y - JumpZ - 3f) / 8f);
        }
        static float RunD(float x, float z, out float y)
        {
            if (runP == null) Run0(); float best = 1e9f; y = 0f; for (int i = 0; i < runP.Length; i++) { float dx = runP[i].x - x, dz = runP[i].z - z, d = dx * dx + dz * dz; if (d < best) { best = d; y = runP[i].y; } } return Mathf.Sqrt(best);
        }
        static void SledRun()
        {
            var g = Group("Sled run"); if (runP == null) Run0(); var glaze = K.Surface("Snow", 1.6f, new Color(0.70f, 0.79f, 0.92f), 0.12f, 0.45f, bump: 0.5f, key: "SnowGlazed");
            var us = new[] { -2.3f, -1.85f, -1.45f, -1.28f, -1.12f, -0.90f, -0.62f, -0.30f, 0f, 0.30f, 0.62f, 0.90f, 1.12f, 1.28f, 1.45f, 1.85f, 2.3f }; float H(float u) { u = Mathf.Abs(u); return u < 1.13f ? 0.62f * Mathf.Pow(u / 1.13f, 2.5f) : u < 1.46f ? 0.66f : u < 1.9f ? 0.34f : -0.55f; }
            int n = runP.Length, w = us.Length; const int part = 27;
            for (int s0 = 0; s0 < n - 1; s0 += part - 1)
            {
                int s1 = Mathf.Min(n - 1, s0 + part - 1); var m = new MB(K); var tg = m.Sub(glaze); var ts = m.Sub(snowM); int o = m.V.Count; var c = Vector3.zero;
                for (int i = s0; i <= s1; i++)
                {
                    var p = runP[i]; var d = (runP[Mathf.Min(n - 1, i + 1)] - runP[Mathf.Max(0, i - 1)]); d.y = 0; d.Normalize(); var r = V(d.z, 0, -d.x); c += p / (s1 - s0 + 1); float tilt = runTilt[i] * Mathf.Deg2Rad, jump = Smooth(JumpZ + 11f, JumpZ + 1f, p.z);
                    for (int j = 0; j < w; j++) { float u = us[j], h = H(u) + u * Mathf.Tan(tilt) * 0.55f * (Mathf.Abs(u) < 1.5f ? 1f : 0.3f); if (jump > 0f && Mathf.Abs(u) > 1.5f) h = Mathf.Lerp(h, Mathf.Abs(u) > 2f ? Hgt(p.x + r.x * u, p.z + r.z * u) - 0.25f - p.y : 0.30f - p.y * 0.45f, jump); m.V.Add(p + r * u + V(0, h + 0.035f * (N(p.x * 1.7f + u * 3f, p.z * 1.7f, 641) - 0.5f), 0)); m.N.Add(Vector3.zero); m.U.Add(V2(u / 1.6f, i / 1.6f)); }
                }
                void T3(List<int> tr, int a, int b, int q) { var nn = Vector3.Cross(m.V[b] - m.V[a], m.V[q] - m.V[a]); if (nn.y < 0f) { (b, q) = (q, b); nn = -nn; } m.N[a] += nn; m.N[b] += nn; m.N[q] += nn; tr.Add(a); tr.Add(b); tr.Add(q); }
                for (int i = 0; i < s1 - s0; i++) for (int j = 0; j + 1 < w; j++) { int a = o + i * w + j; var tr = j >= 4 && j <= 11 ? tg : ts; T3(tr, a, a + w, a + 1); T3(tr, a + 1, a + w, a + w + 1); }
                for (int i = o; i < m.V.Count; i++) m.N[i] = m.N[i].normalized; if (s1 == n - 1) { var p = runP[n - 1]; float lo = Hgt(p.x, p.z) - 0.3f; for (int j = 0; j + 1 < w; j++) { var a = m.V[o + (s1 - s0) * w + j]; var b = m.V[o + (s1 - s0) * w + j + 1]; Face(m, snowM, Bk, V(a.x, Mathf.Min(lo, a.y), a.z), a, b, V(b.x, Mathf.Min(lo, b.y), b.z), V2(a.x, lo), V2(a.x, a.y), V2(b.x, b.y), V2(b.x, lo)); } }
                var go = Put($"Sled run {s0 / (part - 1)}", m, c, g, MapKit.Col.Mesh, 0.35f); foreach (var mc in go.GetComponentsInChildren<Collider>()) mc.sharedMaterial = Slippery();
            }
            for (int i = 0; i < n; i++) Marker($"Sled way {i}", runP[i], g);
            // its gate at the top, flags along it, a sign, the board under the jump
            var t = new MB(K); { var p = runP[1]; foreach (var s in new[] { -1f, 1f }) { t.Tube(log, new[] { V(p.x + s * 1.9f, TOP - 0.3f, p.z - 1.2f), V(p.x + s * 1.9f, TOP + 3.1f, p.z - 1.2f) }, 0.10f, 12); } t.Tube(log, new[] { V(p.x - 2.3f, TOP + 3.0f, p.z - 1.2f), V(p.x + 2.3f, TOP + 3.0f, p.z - 1.2f) }, 0.10f, 12); Bx(t, boardBlue, p.x - 1.05f, TOP + 2.05f, p.z - 1.24f, p.x + 1.05f, TOP + 2.84f, p.z - 1.18f); Pic(t, Sg("sign_sled", 0.1f), V(p.x, TOP + 2.445f, p.z - 1.1785f), Fwd, 2.05f, 0.76f); SnowTop(t, p.x - 2.2f, p.x + 2.2f, p.z - 1.28f, p.z - 1.12f, TOP + 3.09f, 0.10f, 0.5f, 0.02f); }
            for (int i = 14; i < n - 14; i += 9) foreach (var s in new[] { -1f, 1f }) { var d = (runP[i + 1] - runP[i - 1]).normalized; var q = runP[i] + V(d.z, 0, -d.x) * (s * 2.15f); q.y = Hgt(q.x, q.z) - 0.2f; t.Tube(oak, new[] { q, q + V(0, 1.5f, 0) }, 0.014f, 6); var c = (i / 9 + (s > 0 ? 1 : 0)) % 2 == 0 ? redP : blueP; var a = q + V(0, 1.12f, 0); foreach (var fc in new[] { 1f, -1f }) Face(t, c, V(0, 0, fc), a, a + V(0, 0.36f, 0), a + V(0.46f, 0.30f, 0.05f), a + V(0.46f, 0.08f, 0.05f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); }
            Put("Sled run things", t, V(-22f, TOP * 0.6f, 80f), g, lm: 0.35f);
            for (int i = 0; i < 4; i++) { var at = i == 0 ? V(runP[1].x, TOP + 0.16f, runP[1].z) : V(-24.4f + (i - 1) * 0.86f, TOP + 0.05f, 119.4f); Toboggan(g, i, at, i == 0 ? 180f : 176f + i * 4f); }
            Controls.FloorLever(g, "Sled", V(-18.1f, TOP - 0.01f, 117.0f), Fwd, boardBlue, "snow_sled");
        }
        // a long wooden toboggan with a curled front, a rope, a cushion; what sits on it goes with it
        static void Toboggan(Transform g, int i, Vector3 at, float yaw)
        {
            var m = new MB(K); var w = i % 2 == 0 ? oak : boardRed; for (int k = 0; k < 6; k++) { float x = -0.25f + k * 0.10f; var p = new[] { V(x, 0.045f, -0.85f), V(x, 0.045f, 0.55f), V(x, 0.075f, 0.76f), V(x, 0.17f, 0.90f), V(x, 0.30f, 0.93f), V(x, 0.40f, 0.86f) }; for (int j = 0; j + 1 < p.Length; j++) { var mid = (p[j] + p[j + 1]) / 2; BoxQ(m, mid, V(0.092f, 0.018f, (p[j + 1] - p[j]).magnitude + 0.015f), Quaternion.LookRotation(p[j + 1] - p[j]), w); } }
            foreach (var z in new[] { -0.70f, -0.25f, 0.20f, 0.60f }) Bx(m, oakDark, -0.30f, 0.054f, z - 0.03f, 0.30f, 0.085f, z + 0.03f); foreach (var s in new[] { -1f, 1f }) { m.Tube(redP, new[] { V(s * 0.31f, 0.13f, -0.80f), V(s * 0.31f, 0.13f, 0.62f), V(s * 0.27f, 0.38f, 0.86f) }, 0.014f, 7); foreach (var z in new[] { -0.70f, -0.25f, 0.20f, 0.60f }) m.Tube(redP, new[] { V(s * 0.30f, 0.07f, z), V(s * 0.31f, 0.13f, z) }, 0.010f, 6); m.Tube(steel, new[] { V(s * 0.20f, 0.012f, -0.84f), V(s * 0.20f, 0.012f, 0.62f), V(s * 0.20f, 0.05f, 0.76f) }, 0.012f, 7); }
            m.Tube(ropeM, new[] { V(-0.2f, 0.39f, 0.86f), V(-0.14f, 0.32f, 0.72f), V(0f, 0.30f, 0.62f), V(0.14f, 0.32f, 0.72f), V(0.2f, 0.39f, 0.86f) }, 0.008f, 6); m.Cushion(plaid, V(0, 0.115f, -0.18f), V(0.50f, 0.07f, 0.98f), Quaternion.identity, 0.22f, 20, 7);
            var go = K.Put($"Sled {i}", m, Vector3.zero, g, MapKit.Col.None, 0.3f, true, false, Gold(1f)); go.transform.SetPositionAndRotation(at, Yaw(yaw)); void B(Vector3 c, Vector3 s) { var b = go.AddComponent<BoxCollider>(); b.center = c; b.size = s; } B(V(0, 0.07f, -0.1f), V(0.62f, 0.13f, 1.52f)); B(V(0, 0.24f, 0.86f), V(0.60f, 0.34f, 0.12f));
        }
        // what isn't baked, up in the sun
        static Color Gold(float k) => AmbOut;                                  // (180: the sun on them is worked out thing by thing: SunOnThings)
        internal static Color AmbAt(float x, float y, float z) => AmbOut;
        const float ShadeLine = 12f;                                              // (the far mountains: under it their feet lie in the blue)

        // ------------------------------------------------------------------ the summit: a terrace before the lodge, its edge over the piste
        static void Summit()
        {
            SledRun(); var g = Group("Summit"); var m = new MB(K); float G(float x, float z) => Hgt(x, z);
            // the edge: a log rail with gaps for the piste, the run and the lift
            void Rail(float a, float b, float z) { int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 2.1f)); for (int i = 0; i <= n; i++) { float x = Mathf.Lerp(a, b, i / (float)n); m.Tube(log, new[] { V(x, TOP - 0.5f, z), V(x, TOP + 1.12f, z) }, 0.075f, 10); Heap(m, V(x, TOP + 1.11f, z), 0.085f, 0.085f, 0.07f, 10, 3); } foreach (var y in new[] { 0.45f, 0.95f }) m.Tube(log, new[] { V(a - 0.12f, TOP + y, z), V(b + 0.12f, TOP + y, z) }, 0.05f, 9); SnowTop(m, a + 0.1f, b - 0.1f, z - 0.04f, z + 0.04f, TOP + 0.995f, 0.05f, 0.5f, 0.01f); Lights1("summit", m, V(a, TOP + 1.16f, z), V(b, TOP + 1.16f, z), 0.06f, 0.26f, Soft, 0.095f); }
            Rail(-17.4f, -10.6f, 113.9f); Rail(10.4f, 24.2f, 113.9f);
            // the ball on its edge, held by a chock; its lever
            Ball0(g, V(4.6f, TOP + 0.66f, 113.1f)); { var c = new MB(K); Extrude(c, oak, oakDark, new[] { (-0.05f, 0f), (0.42f, 0f), (0.42f, 0.10f), (-0.05f, 0.40f) }, -0.34f, 0.34f); c.Tube(ropeM, new[] { V(0.3f, 0.16f, 0.36f), V(0.9f, 0.10f, 0.7f), V(1.9f, 0.12f, 1.2f) }, 0.012f, 6); var go = K.Put("Snowball chock", c, Vector3.zero, g, MapKit.Col.None, 0.3f, true, false, Gold(1f)); go.transform.SetPositionAndRotation(V(4.6f, G(4.6f, 112.4f) - 0.02f, 112.45f), Yaw(0f)); }
            Controls.FloorLever(g, "Snowball", V(7.4f, TOP - 0.01f, 115.0f), Fwd, redP, "snow_ball");
            Controls.Siren(g, "Avalanche", V(-8.9f, TOP - 0.02f, 115.2f), Fwd, steelDark, yellowP, orangeP);
            { var p = V(-10.6f, TOP, 116.6f); foreach (var s in new[] { -0.55f, 0.55f }) Strut(m, timber, p + V(s, -0.2f, 0), p + V(s, 2.0f, 0), 0.09f); Bx(m, yellowP, p.x - 0.72f, TOP + 1.05f, p.z - 0.03f, p.x + 0.72f, TOP + 1.95f, p.z + 0.03f); Pic(m, Sg("sign_danger", 0.05f), V(p.x, TOP + 1.5f, p.z + 0.0315f), Fwd, 1.32f, 0.86f); Pic(m, Sg("sign_danger", 0.05f), V(p.x, TOP + 1.5f, p.z - 0.0315f), Bk, 1.32f, 0.86f); SnowTop(m, p.x - 0.72f, p.x + 0.72f, p.z - 0.05f, p.z + 0.05f, TOP + 1.95f, 0.08f, 0.3f, 0.02f); }
            // the summit's sign with its flag, a telescope, benches, a fire
            { var p = V(-2.9f, TOP, 114.6f); m.Tube(log, new[] { p + V(0, -0.3f, 0), p + V(0, 2.5f, 0) }, 0.09f, 12); foreach (var s in new[] { -1f, 1f }) { Bx(m, oakDark, p.x - 0.95f, TOP + 1.65f, p.z + (s > 0 ? 0.075f : -0.11f), p.x + 0.95f, TOP + 2.25f, p.z + (s > 0 ? 0.11f : -0.075f)); Pic(m, Sg("sign_summit", 0.05f), V(p.x, TOP + 1.95f, p.z + s * 0.1115f), V(0, 0, s), 1.84f, 0.57f); } SnowTop(m, p.x - 0.95f, p.x + 0.95f, p.z - 0.11f, p.z + 0.11f, TOP + 2.25f, 0.08f, 0.3f, 0.02f); }
            { var p = V(9.0f, TOP - 0.3f, 116.8f); m.Tube(steelDark, new[] { p, p + V(0, 7.6f, 0) }, 0.045f, 10); m.Ball(gold, p + V(0, 7.65f, 0), 0.09f, 12, 8, 1f, -1f); var f = new MB(K); for (int i = 0; i < 10; i++) { float a = i / 10f, b = (i + 1) / 10f; Vector3 F(float u, float y) => p + V(0.05f + u * 2.0f, y - u * u * 0.18f, Mathf.Sin(u * 7f) * 0.16f * u); foreach (var s in new[] { 1f, -1f }) foreach (var (y0, y1, c) in new[] { (6.3f, 6.7f, redP), (6.7f, 7.1f, white), (7.1f, 7.5f, redP) }) Face(f, c, V(0, 0, s), F(a, y0), F(a, y1), F(b, y1), F(b, y0), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); } K.Put("Flag", f, p + V(0, 6.8f, 0), g, MapKit.Col.None, 0.2f, true, false, Gold(1f)); }
            { var p = V(12.6f, TOP, 114.8f); Lathe(m, blueP, p, new[] { (0.20f, 0f), (0.09f, 0.10f), (0.055f, 0.95f), (0.08f, 1.10f) }, 16); var q = Quaternion.Euler(16f, 186f, 0); Drum(m, blueP, p + V(0, 1.32f, 0) - q * V(0, 0, 0.26f), p + V(0, 1.32f, 0) + q * V(0, 0, 0.30f), 0.12f, 20, black); foreach (var s in new[] { -0.07f, 0.07f }) Drum(m, chrome, p + V(0, 1.32f, 0) + q * V(s, 0.02f, -0.36f), p + V(0, 1.32f, 0) + q * V(s, 0.02f, -0.24f), 0.035f, 12, black); }
            foreach (var (x, yaw) in new[] { (-14.0f, 180f), (15.6f, 180f), (20.2f, 184f) }) Bench(m, V(x, TOP + 0.02f, 116.4f), yaw); FirePit(g, m, V(-5.6f, TOP + 0.02f, 118.2f)); Sledge(m, V(-23.4f, TOP + 0.05f, 117.4f), 40f, 1.1f); for (int i = 0; i < 6; i++) { float x = 21.4f + i * 0.33f; Ski(m, V(x, TOP - 0.2f, 115.0f), V(R(-0.1f, 0.1f), 1f, 0.05f), Bk, 1.7f, sport[i % 6]()); } Snowman(m, V(17.8f, TOP + 0.02f, 117.6f), 196f, 1f, true);
            Put("Summit things", m, V(0, TOP + 0.6f, 116f), g, lm: 0.5f); LampPost(g, V(-8.0f, 0, 119.4f), 'B'); LampPost(g, V(8.0f, 0, 119.4f), 'B'); LampPost(g, V(21.0f, 0, 118.6f), 'B'); LampPost(g, V(-16.4f, 0, 119.0f), 'B');
            // tall poles with strings of lights over the terrace
            var w = new MB(K); foreach (var x in new[] { -13f, -4.4f, 4.4f, 13f }) { var p = V(x, TOP - 0.4f, 114.5f); w.Tube(log, new[] { p, p + V(0, 4.6f, 0) }, 0.07f, 10); w.Ball(gold, p + V(0, 4.65f, 0), 0.09f, 12, 8, 1f, -1f); Lights1("summit", w, p + V(0, 4.5f, 0), V(x * 1.02f, TOP + 3.9f, 121.0f), 0.55f, 0.32f, null, 0.12f); } for (int i = 0; i < 3; i++) { float a = new[] { -13f, -4.4f, 4.4f }[i], b = new[] { -4.4f, 4.4f, 13f }[i]; Lights1("summit", w, V(a, TOP + 4.1f, 114.5f), V(b, TOP + 4.1f, 114.5f), 0.7f, 0.32f, Soft, 0.12f); } K.Put("Summit poles", w, V(0, TOP + 3f, 117f), g, MapKit.Col.Mesh, 0.2f, baked: false, ambient: Gold(1f));
            Marker("Avalanche top", V(0, TOP, 110f), g); Marker("Avalanche foot", V(0, 0, 27f), g); Rocks(); FarWindows();
        }
        static void Ball0(Transform g, Vector3 at)
        {
            var m = new MB(K); m.Ball(snowM, Vector3.zero, 1f, 40, 24, 1f, -1f); for (int i = 0; i < m.V.Count; i++) { var d = m.V[i].normalized; m.V[i] = d * (1f + 0.11f * (N(d.x * 2.1f + 9f, d.y * 2.1f + d.z * 3.3f + 9f, 651) - 0.5f) + 0.05f * (N(d.x * 6f + 9f, d.z * 6f + d.y * 5f + 9f, 653) - 0.5f)); m.U[i] = V2(m.U[i].x * 5f, m.U[i].y * 2.5f); }
            foreach (var (a, b, c) in new[] { (30f, 20f, 0.35f), (160f, -25f, 0.28f), (250f, 40f, 0.3f) }) { var d = Quaternion.Euler(b, a, 0) * Fwd; m.Tube(bark, new[] { d * 0.96f, d * 1.10f + Up * 0.05f, d * 1.18f + Up * 0.16f }, 0.022f * c * 3f, 6); } var go = K.Put("Snowball", m, Vector3.zero, g, MapKit.Col.None, 0.3f, true, false, Gold(1f)); go.transform.SetPositionAndRotation(at, Quaternion.identity); go.transform.localScale = Vector3.one * 0.64f; var sc = go.AddComponent<SphereCollider>(); sc.radius = 1f;
        }

        // ------------------------------------------------------------------ rocks: beside the piste and a few in it, snow on their heads
        static Material rockM; static readonly List<Vector4> rocks = new();
        static void Rock(MB m, Vector3 at, Vector3 r, float yaw, int seed)
        {
            rockM ??= K.Surface("Concrete046", 1.4f, new Color(0.25f, 0.27f, 0.32f), 0.5f, 1f, bump: 1.4f, key: "RockM"); int o = m.V.Count; var tr = m.Sub(rockM); const int S = 20, Rw = 11; var q = Yaw(yaw);
            Vector3 P(int i, int j) { float a = (i % S) * 6.2831853f / S, b = Mathf.Lerp(-0.6f, 1f, j / (float)Rw) * Mathf.PI / 2f; var d = V(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)); float k = 0.72f + 0.62f * N(d.x * 1.6f + seed, d.y * 1.6f + d.z * 1.9f + seed * 0.7f, 661) ; k = Mathf.Round(k * 7f) / 7f * 0.6f + k * 0.4f; return at + q * Vector3.Scale(d * k, r); }
            // (flat faces: every triangle has its own points)
            void T(Vector3 a, Vector3 b, Vector3 c) { var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-9f) return; if (Vector3.Dot(n, (a + b + c) / 3f - at) < 0f) { (b, c) = (c, b); n = -n; } n.Normalize(); bool sn = n.y > 0.42f + 0.25f * N(a.x * 1.3f + 30f, a.z * 1.3f + 30f, 663); var t = sn ? m.Sub(snowM) : m.Sub(rockM); float tl = K.TileOf(sn ? snowM : rockM); foreach (var p in new[] { a, b, c }) { t.Add(m.V.Count); m.V.Add(p); m.N.Add(sn ? (n * 0.35f + ((p - at).normalized + Up).normalized).normalized : n); m.U.Add(Mathf.Abs(n.y) > 0.6f ? V2(p.x, p.z) / tl : Mathf.Abs(n.x) > 0.6f ? V2(p.z, p.y) / tl : V2(p.x, p.y) / tl); } }
            for (int j = 0; j < Rw; j++) for (int i = 0; i < S; i++) { var a = P(i, j); var b = P(i + 1, j); var c = P(i + 1, j + 1); var d = P(i, j + 1); T(a, b, c); T(a, c, d); }
            // a cap of snow over its head
            { int c0 = m.V.Count; Heap(m, Vector3.zero, r.x * 0.62f, r.z * 0.62f, r.y * 0.42f, 20, 7); m.Turn(c0, at + V(0, r.y * 0.70f, 0), yaw); }
            rocks.Add(new Vector4(at.x, at.z, Mathf.Max(r.x, r.z), 0));
        }
        static void Rocks()
        {
            var g = Group("Rocks"); int k = 0; var by = new Dictionary<int, MB>(); void One(float x, float z, float s) { var c = V(x, Hgt(x, z) + s * 0.12f, z); if (!by.TryGetValue((int)(z / 22f), out var m)) by[(int)(z / 22f)] = m = new MB(K); Rock(m, c, V(s * R(0.9f, 1.3f), s * R(0.7f, 1.1f), s * R(0.9f, 1.2f)), R(0, 360), ++k * 7); }
            // in the piste, where what comes down meets them
            foreach (var (dx, z, s) in new[] { (-4.2f, 97f, 0.85f), (5.4f, 89f, 1.0f), (-1.0f, 78f, 0.7f), (-6.6f, 71f, 1.15f), (6.2f, 66f, 0.8f), (2.0f, 56f, 0.6f) }) One(PisteX(z) + dx, z, s);
            for (int i = 0; i < 16; i++) { float z = R(48f, 108f), s = i % 2 == 0 ? -1f : 1f; One(PisteX(z) + s * (PisteW(z) + R(0.3f, 3.0f)), z, R(0.8f, 1.9f)); }
            for (int i = 0; i < 9; i++) { float z = R(52f, 108f); One(R(18f, 23.5f), z, R(0.9f, 2.2f)); }
            foreach (var (i, m) in by) Put($"Rocks {i}", m, m.V[0], g, MapKit.Col.Mesh, 0.35f);
        }

        // warm light in the windows of rooms too far off to be drawn: the plugin shows them in the rooms' place
        static void FarWindows()
        {
            var g = Group("Far windows"); var at = new List<(string n, Transform grp, List<Opn> ops, float y)> { ("lodge", gL, Fl[1], 0f), ("lodge up", gU, Fl[2], 0f), ("shops", gT, Fl[0], 0f), ("cabin", gC, Fl[3], 0f) }; for (int i = 4; i < gH.Length; i++) if (gH[i] != null && Fl[i].Count > 0) at.Add(($"house {i}", gH[i], Fl[i], 0f)); int k = 0;
            foreach (var (n, grp, ops, _) in at)
            {
                var (p, yaw) = place[grp]; var m = new MB(K); foreach (var o in ops) { bool outer = grp != gL && grp != gU || o.T0 < -15.5f || o.T1 > 15.8f || (o.X && (o.T1 < 20.4f || o.T0 > 37.9f)); if (!outer || o.Y0 < 0.01f && o.B - o.A < 1.5f) continue; float t = (o.T0 + o.T1) / 2; float inw = 0.05f; var mt = k++ % 3 == 0 ? winWarm2 : winWarm; foreach (var s in new[] { -1f, 1f }) { if (o.X) Face(m, mt, V(0, 0, s), V(o.A, o.Y0, t + s * inw), V(o.A, o.Y1, t + s * inw), V(o.B, o.Y1, t + s * inw), V(o.B, o.Y0, t + s * inw), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); else Face(m, mt, V(s, 0, 0), V(t + s * inw, o.Y0, o.A), V(t + s * inw, o.Y1, o.A), V(t + s * inw, o.Y1, o.B), V(t + s * inw, o.Y0, o.B), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); } }
                if (m.Empty) continue; m.Turn(0, p, yaw); var b = new Bounds(m.V[0], Vector3.zero); foreach (var v in m.V) b.Encapsulate(v); var go = K.Put($"Far windows {n}", m, b.center, g, MapKit.Col.None, 0.2f, shadows: false, baked: false); go.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ pines: near ones with their branches, farther ones three pictures each (the plugin shows the one or the other)
        static readonly List<(Vector3 c, GameObject near, GameObject far)> pineTiles = new(); static readonly List<GameObject> lodCasters = new(); static readonly List<(Vector3 p, float h)> pineAt = new(); const float PineNear = 40f;
        internal static void PinesFor(Vector3 eye) { foreach (var (c, near, far) in pineTiles) { bool n = V2(c.x - eye.x, c.z - eye.z).magnitude < PineNear; if (near != null) near.SetActive(n); if (far != null) far.SetActive(!n || near == null); } }
        static Material firFar; const int FarKinds = 4;
        static void FarPicture()
        {
            var file = $"{K.Src}/Signs/fir_far.png"; const int W = 1024, H = 512; var stamp = $"{K.Src}/Signs/fir_far.txt"; const string want = "6";
            if (!System.IO.File.Exists(file) || !System.IO.File.Exists(stamp) || System.IO.File.ReadAllText(stamp) != want)
            {
                var keepR = rng; rng = new System.Random(77); var amb = RenderSettings.ambientLight; var mode = RenderSettings.ambientMode; var fog = RenderSettings.fog; RenderSettings.fog = false; var at = V(0, -600f, 0); var mb = new MB(K); for (int i = 0; i < FarKinds; i++) Pine(mb, mb, at + V(i * 5f, 0.12f, 0), 9.7f, 0.232f, 9, 0.05f + 0.025f * i);
                var go = K.Put("Tmp", mb, at, null, MapKit.Col.None, 0.1f, false, false, new Color(0.92f, 0.92f, 0.92f)); go.layer = 31; var cg = new GameObject("Cam"); var cam = cg.AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = 5f; cam.aspect = 2f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 40f; cam.cullingMask = 1 << 31; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.20f, 0.25f, 0.27f, 0f); cam.allowMSAA = false; cam.allowHDR = false; cg.transform.SetPositionAndRotation(at + V(7.5f, 5f, -15f), Quaternion.identity);
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(W, H, TextureFormat.RGBA32, false, true); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply(); RenderTexture.active = was; System.IO.File.WriteAllBytes(file, t.EncodeToPNG()); System.IO.File.WriteAllText(stamp, want);
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(cg); UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(t); K.Moving.RemoveAll(r => r == null); rng = keepR; RenderSettings.fog = fog; AssetDatabase.ImportAsset(file); Debug.Log("MAP: the far pines' picture made");
            }
            firFar = K.Sign("sn_firfar", "fir_far.png", 0f, cutout: 0.35f, smooth: 0.05f); var imp = (TextureImporter)AssetImporter.GetAtPath(file); if (!imp.mipMapsPreserveCoverage) { imp.mipMapsPreserveCoverage = true; imp.alphaTestReferenceValue = 0.35f; imp.SaveAndReimport(); }
        }
        static void FarPine(MB mb, Vector3 at, float h, float turn, int kind)
        {
            float w = h * 0.5f * 0.5f / 0.97f, H1 = h / 0.97f, u0 = kind / (float)FarKinds, u1 = (kind + 1f) / FarKinds; for (int k = 0; k < 3; k++) { var r = Yaw(turn + k * 60f) * Rt * w; int o = mb.V.Count; mb.Picture(firFar, at - r, at - r + Up * H1, at + r + Up * H1, at + r, u0 + 0.002f, 0f, u1 - 0.002f, 1f); mb.Picture(firFar, at + r, at + r + Up * H1, at - r + Up * H1, at - r, u1 - 0.002f, 0f, u0 + 0.002f, 1f); for (int v = o; v < mb.V.Count; v++) mb.N[v] = (Up * 0.8f + (mb.V[v] - at - Up * h * 0.4f).normalized * 0.5f).normalized; }
        }
        static void PlantPines(Transform g, List<(Vector3 p, float h)> at, int inside)
        {
            FarPicture(); pineAt.AddRange(at); int n = 0;
            foreach (var grp in at.Select((q, i) => (q.p, q.h, i)).GroupBy(q => (Mathf.FloorToInt(q.p.x / 13f), Mathf.FloorToInt(q.p.z / 13f))))
            {
                var c = Vector3.zero; foreach (var q in grp) c += q.p / grp.Count(); var a = AmbAt(c.x, c.y + 3.5f, c.z); bool ever = c.x > WX0 - 26f && c.x < WX1 + 26f && c.z > WZ0 - 26f && c.z < WZ1 + 26f; GameObject near = null; var f = new MB(K); foreach (var q in grp) FarPine(f, q.p, q.h, R(0, 60), rng.Next(FarKinds));
                if (ever) { var mb = new MB(K); foreach (var q in grp) Pine(mb, mb, q.p, q.h, R(0.22f, 0.27f), q.i < inside ? 8 : 6, R(0.04f, 0.13f), fir); near = K.Put($"Pines {n}", mb, c, g, MapKit.Col.None, 0.1f, q0(grp.Key), false, a); }
                var far = K.Put($"{(ever ? "Far pines" : "Distant pines")} {n}", f, c, g, MapKit.Col.None, 0.1f, false, false, a); far.GetComponent<MeshRenderer>().receiveShadows = false; pineTiles.Add((c, near, far)); n++;
            }
            bool q0((int, int) _) => true; Debug.Log($"MAP: {n} patches of pines, {pineTiles.Count(p => p.near != null)} of them near ones too");
        }

        // ------------------------------------------------------------------ only for the bake: the trees' shadows (180: the hidden ridge that kept the whole town in the shade is gone: only what one sees throws any)
        static void BakeCasters()
        {
            var by = new Dictionary<(int, int), MB>(); foreach (var (p, h) in pineAt) { if (p.x < WX0 - 45f || p.x > WX1 + 60f || p.z < WZ0 - 30f || p.z > WZ1 + 30f) continue; var k = (Mathf.FloorToInt(p.x / 40f), Mathf.FloorToInt(p.z / 40f)); if (!by.TryGetValue(k, out var mb)) by[k] = mb = new MB(K); Lathe(mb, farM, p, new[] { (0.02f, 1.3f), (h * 0.19f, h * 0.17f + 0.6f), (h * 0.10f, h * 0.58f), (0.01f, h) }, 7); }
            void Cast(MB mb, string n) { var go = K.Put(n, mb, mb.V[0], null, MapKit.Col.None, 0f, true, true); var r = go.GetComponent<MeshRenderer>(); r.receiveGI = ReceiveGI.LightProbes; lodCasters.Add(go); } foreach (var (k, mb) in by) Cast(mb, $"Bake only {k}");
            
        }

        // ------------------------------------------------------------------ (180) the low sun on what isn't baked (trees, garlands, sleds, chairs ...): how much of it gets there, by rays past everything that stands
        static void SunOnThings()
        {
            var tmp = new List<MeshCollider>(); foreach (var c in lodCasters) { var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = c.GetComponent<MeshFilter>().sharedMesh; tmp.Add(mc); } Physics.SyncTransforms();
            float Lit(Vector3 p) => Physics.Raycast(p, ToSun, 170f) ? 0f : 1f; var trees = pineAt.GroupBy(q => (Mathf.FloorToInt(q.p.x / 13f), Mathf.FloorToInt(q.p.z / 13f))).ToDictionary(q => q.Key, q => q.ToList()); var made = new Dictionary<(Material, int), Material>(); int n = 0, sunny = 0;
            foreach (var r in K.Moving)
            {
                if (r == null) continue; var ms = r.sharedMaterials; if (!ms.Any(m => m != null && m.shader == K.Lit && m.GetColor("_Ambient").a > 0f)) continue; float k = 0.4f;
                if (r.gameObject.activeInHierarchy)
                {
                    var b = r.bounds; float s = 0f; int c = 0; var own = r.GetComponentsInParent<Collider>().Concat(r.GetComponentsInChildren<Collider>()).Where(q => q.enabled && q.bounds.size.magnitude < 12f).ToList(); foreach (var q in own) q.enabled = false;      // (it isn't in its own way)
                    if (r.name.Contains("ines ")) { var key = (Mathf.FloorToInt(b.center.x / 13f), Mathf.FloorToInt(b.center.z / 13f)); if (trees.TryGetValue(key, out var at)) foreach (var (p, h) in at) foreach (float u in new[] { 0.35f, 0.6f, 0.85f }) { var q = p + Up * (h * u) + ToSun * (h * 0.24f * (1f - u) + 0.3f); s += Lit(q); c++; } }
                    else foreach (float x in new[] { -0.8f, 0f, 0.8f }) foreach (float y in new[] { -0.6f, 0.7f }) foreach (float z in new[] { -0.8f, 0.8f }) { var q = b.center + Vector3.Scale(b.extents, V(x, y, z)); if (Physics.CheckSphere(q, 0.02f)) continue; s += Lit(q + ToSun * 0.05f); c++; }
                    k = c > 0 ? s / c : 0f; foreach (var q in own) q.enabled = true;
                }
                int step = Mathf.RoundToInt(k * 5f); n++; if (step == 0) continue; sunny++;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (m == null || m.shader != K.Lit || m.GetColor("_Ambient").a <= 0f) continue;
                    if (!made.TryGetValue((m, step), out var v)) { v = K.New($"{m.name}_sun{step}", m.shader); v.CopyPropertiesFromMaterial(m); v.globalIlluminationFlags = m.globalIlluminationFlags; v.SetColor("_AmbSun", SunCol * (1.05f * step / 5f)); v.SetVector("_AmbToSun", ToSun); made[(m, step)] = v; } ms[i] = v;
                }
                r.sharedMaterials = ms;
            }
            foreach (var mc in tmp) UnityEngine.Object.DestroyImmediate(mc); Physics.SyncTransforms(); Debug.Log($"MAP: the low sun gets to {sunny} of {n} things that aren't baked ({made.Count} materials for it)");
        }
        // ------------------------------------------------------------------ the far mountains: rings of land with their own light painted on (blue shade, gold where the sun reaches)
        static Color SkyLow(float side) => Color.Lerp(new Color(0.29f, 0.45f, 0.88f), new Color(1.0f, 0.68f, 0.34f), Mathf.Pow(Mathf.Clamp01(side), 6f));      // the sky just over the horizon; side 1 = where the sun is
        static float SideOf(Vector3 d) { var s = V2(ToSun.x, ToSun.z).normalized; var h = V2(d.x, d.z).normalized; return 0.5f + 0.5f * Vector2.Dot(s, h); }
        // (one land of ridges round the map, worked out as heights over x, z; lower where the sun comes up; what stands before the sun keeps the rest in the blue shade)
        static float FarH(float x, float z)
        {
            float dx = x - 2f, dz = z - 50f, r = Mathf.Sqrt(dx * dx + dz * dz), a = 0f, k = 0.5f, f = 1f / 310f, w = 1f; for (int i = 0; i < 6; i++) { float n = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * f + 71.3f + i * 13.7f, z * f + 43.9f + i * 7.1f) - 1f); n = Mathf.Pow(Mathf.Clamp01(n), 1.6f) * w; a += n * k; w = Mathf.Clamp01(n * 1.7f); k *= 0.44f; f *= 2.07f; }
            float side = SideOf(V(dx, 0, dz)), open = Mathf.Lerp(1f, 0.30f, Smooth(0.86f, 0.985f, side)), amp = Mathf.Lerp(30f, 215f, Mathf.Pow(Mathf.Clamp01((r - 200f) / 470f), 1.1f)) * open, h = -8f + amp * (a * 1.45f - 0.10f);
            float land = Smooth(175f, 290f, r); return land >= 1f ? h : Mathf.Lerp(Hgt(x, z) - 2.5f, h, land);
        }
        static void Horizon()
        {
            var g = Group("Horizon"); var mat = K.New("SnowFar", Shader.Find("Hidden/CarlFlow/MapFar")); var mid = V(2f, 0, 50f); const int N1 = 640, M = 66, S = 10; if (runP == null) Run0(); if (profY == null) ProfY(40f); Groom();
            var ps = new Vector3[(N1 + 1) * (M + 1)]; var cs = new Color[ps.Length]; Parallel.For(0, N1 + 1, i => { float an = (i % N1) * 6.2831853f / N1; for (int j = 0; j <= M; j++) { float r = 150f + 610f * Mathf.Pow(j / (float)M, 1.45f), x = mid.x + Mathf.Cos(an) * r, z = mid.z + Mathf.Sin(an) * r; ps[i * (M + 1) + j] = V(x, FarH(x, z), z); } });
            Parallel.For(0, ps.Length, q =>
            {
                var p = ps[q]; float dx = p.x - mid.x, dz = p.z - mid.z, r = Mathf.Sqrt(dx * dx + dz * dz), e = 2f + r * 0.004f; var nn = V(FarH(p.x - e, p.z) - FarH(p.x + e, p.z), 2f * e, FarH(p.x, p.z - e) - FarH(p.x, p.z + e)).normalized; float no = Mathf.PerlinNoise(p.x * 0.06f + 50f, p.z * 0.06f + 50f) - 0.5f, no2 = Mathf.PerlinNoise(p.x * 0.23f + 20f, p.z * 0.23f + 20f) - 0.5f;
                float sun = Mathf.Clamp01(Vector3.Dot(nn, ToSun) * 1.9f + 0.06f), sh = 1f; foreach (float s in new[] { 9f, 18f, 32f, 52f, 80f, 120f, 180f, 260f }) sh = Mathf.Min(sh, Mathf.Clamp01((p.y + s * ToSun.y - FarH(p.x + s * ToSun.x, p.z + s * ToSun.z)) / (0.05f * s + 3f) + 0.35f)); sun *= sh * Smooth(ShadeLine - 6f, ShadeLine + 20f, p.y + no * 16f);
                var c = Color.Lerp(new Color(0.88f, 0.92f, 1f), new Color(0.31f, 0.32f, 0.38f), Smooth(0.66f, 0.44f, nn.y + no * 0.22f + no2 * 0.20f)); float wood = Smooth(0.58f, 0.76f, nn.y) * Smooth(92f, 40f, p.y + no * 50f) * Smooth(0.28f, 0.52f, Mathf.PerlinNoise(p.x * 0.017f + 9f, p.z * 0.017f + 9f)) * 0.85f; c = Color.Lerp(c, new Color(0.20f, 0.27f, 0.29f) * (1f + no2 * 0.7f), wood);
                var lit = new Color(c.r * (0.25f + 0.92f * sun), c.g * (0.40f + 0.44f * sun), c.b * (0.87f - 0.34f * sun)); float hz = 1f - Mathf.Exp(-(r - 60f) / 620f); hz *= Mathf.Lerp(1f, 0.62f, Mathf.Clamp01(p.y / 170f)); cs[q] = Color.Lerp(lit, SkyLow(SideOf(p - mid)), hz);
            });
            for (int s = 0; s < S; s++)
            {
                int i0 = N1 * s / S, i1 = N1 * (s + 1) / S; var vs = new List<Vector3>(); var co = new List<Color>(); var ts = new List<int>(); for (int i = i0; i <= i1; i++) for (int j = 0; j <= M; j++) { vs.Add(ps[i * (M + 1) + j]); co.Add(cs[i * (M + 1) + j]); if (i < i1 && j < M) { int q = (i - i0) * (M + 1) + j; ts.AddRange(new[] { q, q + M + 2, q + 1, q, q + M + 1, q + M + 2 }); } } if (Vector3.Cross(vs[ts[1]] - vs[ts[0]], vs[ts[2]] - vs[ts[0]]).y < 0f) for (int i = 0; i < ts.Count; i += 3) (ts[i + 1], ts[i + 2]) = (ts[i + 2], ts[i + 1]);
                var me = new Mesh { name = $"Far mountains {s}", indexFormat = IndexFormat.UInt32 }; me.SetVertices(vs); me.SetColors(co); me.SetTriangles(ts, 0); me.RecalculateBounds(); K.Save(me); var go = new GameObject(me.name); go.transform.SetParent(g, false); go.AddComponent<MeshFilter>().sharedMesh = me; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }
        // ------------------------------------------------------------------ the sky of that morning: blue overhead, gold where the sun comes up, a rosy band opposite, thin high cloud
        static Texture2D DawnSky()
        {
            var root = $"{K.Src}/Textures"; var stamp = $"{root}/sky.txt"; var want = $"twilight 1 {ToSun.x:F3} {ToSun.y:F3} {ToSun.z:F3}"; if (System.IO.File.Exists(stamp) && System.IO.File.ReadAllText(stamp) == want) return MapTex.SkyTexture(K);
            const int W = 4096, H = 1024; var px = new Color[W * H]; var sh = V2(ToSun.x, ToSun.z).normalized;
            Parallel.For(0, H, y =>
            {
                float el = Mathf.Pow((y + 0.5f) / H, 1.6f), ang = el * Mathf.PI * 0.5f, ce = Mathf.Cos(ang), se = Mathf.Sin(ang);
                for (int x = 0; x < W; x++)
                {
                    float az = ((x + 0.5f) / W - 0.5f) * 2f * Mathf.PI, dx = Mathf.Sin(az), dz = Mathf.Cos(az), side = Mathf.Clamp01(0.5f + 0.5f * (dx * sh.x + dz * sh.y)); var low = SkyLow(side); var midC = Color.Lerp(new Color(0.12f, 0.31f, 0.78f), new Color(0.40f, 0.50f, 0.85f), side * side * side); var top = new Color(0.045f, 0.155f, 0.50f);
                    low = Color.Lerp(low, new Color(0.46f, 0.44f, 0.86f), (1f - side) * 0.60f * Mathf.Exp(-Mathf.Pow((el - 0.10f) / 0.055f, 2f))); var c = Color.Lerp(low, midC, MapTex.Step(0.02f, 0.24f, el)); c = Color.Lerp(c, top, MapTex.Step(0.16f, 0.95f, el));
                    // cirrus: on a flat layer overhead, drawn out one way
                    float a = 0f; if (el > 0.015f) { float u = dx * ce / (se + 0.10f), v = dz * ce / (se + 0.10f), p = u * 0.8f + v * 0.6f, q = -u * 0.6f + v * 0.8f; float w1 = MapTex.Fbm(p * 0.7f + 40f, q * 0.7f + 40f, 0, 0, 811, 4), f = MapTex.Fbm(p * 1.1f + 60f + w1 * 1.6f, q * 4.2f + 60f + w1 * 2.2f, 0, 0, 821, 6), big = MapTex.Fbm(p * 0.35f + 20f, q * 0.35f + 20f, 0, 0, 831, 3); a = MapTex.Step(0.46f, 0.80f, f * 0.72f + big * 0.42f) * 0.85f * MapTex.Step(0.015f, 0.08f, el); }
                    a *= 0.72f; var cl = Color.Lerp(new Color(0.33f, 0.49f, 0.90f), new Color(1f, 0.74f, 0.46f), Mathf.Pow(side, 3f) * (1f - 0.6f * el)); c = Color.Lerp(c, cl, a); c.a = 1f - 0.45f * a; px[y * W + x] = c;
                }
            });
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false); t.SetPixels(px); t.Apply(); System.IO.Directory.CreateDirectory($"{root}/SkyDay"); System.IO.File.WriteAllBytes($"{root}/SkyDay/SkyDay_Color.png", t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); System.IO.File.WriteAllText(stamp, want); AssetDatabase.Refresh(); Debug.Log("MAP: the morning sky painted"); return MapTex.SkyTexture(K);
        }
    }
}
