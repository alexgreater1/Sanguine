using UnityEngine;
using System.Linq;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    // (168) the theatre's second arm (owner: "It could have a claw that you can grab him with and tear parts of him off"; asked, they picked "a second arm": heavier than the
    // surgeon's, to hold or pull at a part of him while the other one cuts). It stands at his head, so its elbow swings out over the free floor (-z) and never comes
    // between the view from above (Plugin/FlowCore.Surgeon.Hand.cs HandView) and him. Moved by Plugin/FlowCore.Claw.cs: the same lengths and the same sums (PoseClaw) there.
    public static partial class Morgue
    {
        internal static readonly Vector3 ClawAt = new(-15.62f, 0f, 20.18f);
        const float ClawU = 1.42f, ClawF = 1.36f, ClawShoulder = 1.16f;
        static void ClawArm(Transform g)
        {
            var S = Group("Claw", g); var A = ClawAt; Vector3 O = Vector3.zero; const int N = 40;
            GameObject Part(string n, MB m, Vector3 pivot, bool col = true) { var go = K.Put(n, m, O, S, MapKit.Col.Mesh, 1f, true, false, Amb * 1.15f); go.transform.position = pivot; if (!col) DestroyCol(go); return go; }
            void Knuckle(MB m, Vector3 c, float r, float w) { Drum(m, enamel, c - V(w, 0, 0), c + V(w, 0, 0), r, 34, black); foreach (var s in new[] { -1f, 1f }) { Drum(m, steelDark, c + V(s * w, 0, 0), c + V(s * (w + 0.016f), 0, 0), r * 0.70f, 28, black); Drum(m, steel, c + V(s * (w + 0.016f), 0, 0), c + V(s * (w + 0.024f), 0, 0), r * 0.26f, 6); for (int i = 0; i < 8; i++) { float a = i * 0.7854f; var p = c + V(s * (w + 0.016f), Mathf.Cos(a) * r * 0.52f, Mathf.Sin(a) * r * 0.52f); Drum(m, steel, p, p + V(s * 0.006f, 0, 0), 0.009f, 6); } } }
            // a ram along the arm: its barrel, the bright rod coming out of it, an eye at each end
            void Ram(MB m, Vector3 a, Vector3 b, float r) { var d = (b - a).normalized; float L = (b - a).magnitude; Drum(m, black, a + d * 0.03f, a + d * (L * 0.60f), r, 18, steelDark); Drum(m, steelDark, a + d * (L * 0.57f), a + d * (L * 0.615f), r * 1.16f, 18); Drum(m, chrome, a + d * (L * 0.60f), b - d * 0.02f, r * 0.52f, 14); foreach (var q in new[] { a, b }) Drum(m, steel, q - V(r * 0.9f, 0, 0), q + V(r * 0.9f, 0, 0), r * 0.95f, 16, steelDark); }
            // the foot: a heavy plate bolted down, a wide column, black and yellow round it
            var b0 = new MB(K); Lathe(b0, steelDark, A, new[] { (0.44f, 0f), (0.44f, 0.030f), (0.001f, 0.031f) }, N); for (int i = 0; i < 10; i++) { float a = i * 0.62832f; b0.Cyl(steel, A + V(Mathf.Cos(a) * 0.395f, 0.030f, Mathf.Sin(a) * 0.395f), 0.018f, 0.020f, 6, true); }
            Lathe(b0, enamel, A, new[] { (0.345f, 0.030f), (0.340f, 0.075f), (0.285f, 0.15f), (0.265f, 0.26f), (0.262f, 0.62f) }, N);
            for (int i = 0; i < 24; i++) { float a0 = i * 0.261799f, a1 = a0 + 0.261799f; Vector3 Q(float a, float y) => A + V(Mathf.Cos(a) * 0.2675f, y, Mathf.Sin(a) * 0.2675f); var mid = V(Mathf.Cos((a0 + a1) / 2), 0, Mathf.Sin((a0 + a1) / 2)); Face(b0, i % 2 == 0 ? yellow : black, mid, Q(a0, 0.50f), Q(a0 + 0.13f, 0.57f), Q(a1 + 0.13f, 0.57f), Q(a1, 0.50f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); }
            b0.Tube(black, new[] { A + V(-0.24f, 0.20f, 0.10f), A + V(-0.44f, 0.035f, 0.22f), A + V(-0.60f, 0.026f, 0.80f), A + V(-0.62f, 0.026f, 1.02f) }, 0.026f, 10); Put("Claw base", b0, A + V(0, 0.4f, 0), S);
            // turned about upright: a ring, two cheeks holding the shoulder
            var tu = new MB(K); float ty = ClawShoulder - 0.62f; Lathe(tu, black, O, new[] { (0.255f, 0f), (0.255f, 0.035f) }, N); Lathe(tu, enamel, V(0, 0.035f, 0), new[] { (0.262f, 0f), (0.258f, 0.10f), (0.20f, 0.19f), (0.001f, 0.20f) }, N); foreach (var s in new[] { -1f, 1f }) { Cushion(tu, enamel, V(s * 0.215f, ty * 0.60f, 0f), V(0.095f, ty * 1.12f, 0.36f), Quaternion.identity, 0.35f); Drum(tu, steelDark, V(s * 0.262f, ty, 0), V(s * 0.275f, ty, 0), 0.10f, 26, black); }
            Drum(tu, black, V(-0.10f, 0.20f, -0.17f), V(0.10f, 0.20f, -0.17f), 0.055f, 18, yellow); Part("Claw turret", tu, A + V(0, 0.62f, 0));
            var up = new MB(K); Knuckle(up, O, 0.165f, 0.150f); Cushion(up, enamel, V(0, ClawU * 0.49f, 0), V(0.215f, ClawU * 0.84f, 0.235f), Quaternion.identity, 0.42f, 28, 20); Knuckle(up, V(0, ClawU, 0), 0.140f, 0.130f); foreach (var s in new[] { -1f, 1f }) { up.Box(V(s * 0.109f - 0.003f, 0.46f, -0.045f), V(s * 0.109f + 0.003f, 0.94f, 0.045f), yellow); up.Box(V(s * 0.1125f - 0.002f, 0.48f, -0.030f), V(s * 0.1125f + 0.002f, 0.92f, 0.030f), black); }
            Ram(up, V(0, 0.24f, -0.175f), V(0, 1.18f, -0.165f), 0.040f); foreach (var x in new[] { -0.052f, 0.052f }) up.Tube(rubber, new[] { V(x, 0.10f, -0.13f), V(x * 1.5f, 0.32f, -0.215f), V(x * 1.4f, 0.86f, -0.205f), V(x, 1.26f, -0.12f) }, 0.013f, 8); Part("Claw upper", up, A + V(0, ClawShoulder, 0));
            var fo = new MB(K); Lathe(fo, black, V(0, 0.085f, 0), new[] { (0.120f, 0f), (0.120f, 0.055f) }, 30); Lathe(fo, enamel, V(0, 0.14f, 0), new[] { (0.128f, 0f), (0.132f, 0.06f), (0.108f, 0.52f), (0.088f, 0.98f), (0.084f, 1.06f) }, 32); Lathe(fo, yellow, V(0, 0.98f, 0), new[] { (0.0935f, 0f), (0.0945f, 0.006f), (0.0925f, 0.05f), (0.0915f, 0.056f) }, 30); Ram(fo, V(0, 0.22f, -0.150f), V(0, 1.08f, -0.112f), 0.030f); Drum(fo, steelDark, V(0, 1.18f, 0), V(0, 1.30f, 0), 0.070f, 26, black); Lathe(fo, chrome, V(0, ClawF, 0), Enumerable.Range(0, 13).Select(i => { float a = Mathf.PI * i / 12f; return (Mathf.Max(0.001f, Mathf.Sin(a) * 0.072f), -Mathf.Cos(a) * 0.072f); }).ToArray(), 26);
            foreach (var x in new[] { -0.05f, 0.05f }) fo.Tube(rubber, new[] { V(x, 0.15f, 0.12f), V(x * 1.4f, 0.55f, 0.135f), V(x * 1.2f, 1.02f, 0.115f), V(x, 1.26f, 0.075f) }, 0.011f, 8); Part("Claw fore", fo, A + V(0, 2f, 0));
            // the hand, hanging on that ball (+y: the way it reaches): a turning drum, a thick palm, three hinges. x lies along what it takes hold of
            var hd = new MB(K); Lathe(hd, enamel, O, new[] { (0.080f, 0.030f), (0.088f, 0.045f), (0.088f, 0.085f), (0.078f, 0.092f) }, 30); Drum(hd, black, V(0, 0.030f, 0), V(0, 0.022f, 0), 0.080f, 28); hd.Box(V(-0.078f, 0.090f, -0.058f), V(0.078f, 0.142f, 0.058f), steelDark); hd.Box(V(-0.070f, 0.142f, -0.044f), V(0.070f, 0.150f, 0.044f), black); for (int i = 0; i < 5; i++) hd.Box(V(-0.058f + i * 0.026f, 0.150f, -0.036f), V(-0.046f + i * 0.026f, 0.155f, 0.036f), rubber);
            foreach (var (x, s) in ClawHinge) { foreach (var q in new[] { -1f, 1f }) hd.Box(V(x + q * 0.023f - 0.005f, 0.112f, Mathf.Min(s * 0.050f, s * 0.082f)), V(x + q * 0.023f + 0.005f, 0.156f, Mathf.Max(s * 0.050f, s * 0.082f)), steel); Drum(hd, chrome, V(x - 0.030f, 0.140f, s * 0.066f), V(x + 0.030f, 0.140f, s * 0.066f), 0.0085f, 12); Drum(hd, black, V(x, 0.060f, s * 0.082f), V(x, 0.112f, s * 0.092f), 0.0125f, 12, steelDark); Drum(hd, chrome, V(x, 0.112f, s * 0.092f), V(x, 0.150f, s * 0.096f), 0.0065f, 10); }
            var hand = Part("Claw hand", hd, A + V(0, 2.4f, 0), false);
            // each finger from its hinge: a heavy bowed plate of steel, thick at its knuckle, down to a hooked point; ridges on its inside
            for (int f = 0; f < 3; f++)
            {
                var (x, s) = ClawHinge[f]; var m = new MB(K); float w = f == 2 ? 0.021f : 0.0165f; const int R = 15; var pr = new Vector3[R]; var th = new float[R];
                for (int i = 0; i < R; i++) { float t = i / (R - 1f); pr[i] = V(0, 0.222f * t - 0.012f * t * t, s * (0.040f * Mathf.Sin(3.1416f * Mathf.Pow(t, 0.80f) * 0.98f) - 0.030f * t * t * t)); th[i] = Mathf.Lerp(0.0165f, 0.0022f, Mathf.Pow(t, 1.35f)); }
                for (int i = 0; i + 1 < R; i++)
                {
                    float t0 = i / (R - 1f), t1 = (i + 1) / (R - 1f), w0 = w * (1f - 0.80f * t0 * t0), w1 = w * (1f - 0.80f * t1 * t1); Vector3 D(int k) { var a = pr[Mathf.Min(k + 1, R - 1)] - pr[Mathf.Max(k - 1, 0)]; return Vector3.Cross(Vector3.right, a).normalized * s; }
                    Vector3 o0 = pr[i] + D(i) * th[i], o1 = pr[i + 1] + D(i + 1) * th[i + 1], i0 = pr[i] - D(i) * th[i], i1 = pr[i + 1] - D(i + 1) * th[i + 1]; var steelF = i > R - 6 ? chrome : i < 3 ? yellow : steel;
                    void Q(Vector3 want, Vector3 a, Vector3 b1, Vector3 c, Vector3 d) => Face(m, steelF, want, a, b1, c, d, V2(0, t0), V2(0, t1), V2(1, t1), V2(1, t0));
                    Q(D(i), o0 + V(-w0 * 0.72f, 0, 0), o1 + V(-w1 * 0.72f, 0, 0), o1 + V(w1 * 0.72f, 0, 0), o0 + V(w0 * 0.72f, 0, 0)); Q(-D(i), i0 + V(-w0, 0, 0), i1 + V(-w1, 0, 0), i1 + V(w1, 0, 0), i0 + V(w0, 0, 0));
                    foreach (var q in new[] { -1f, 1f }) Q(V(q, 0, 0), o0 + V(q * w0 * 0.72f, 0, 0), o1 + V(q * w1 * 0.72f, 0, 0), i1 + V(q * w1, 0, 0), i0 + V(q * w0, 0, 0));
                    if (i > 2 && i < R - 2) { var c = (i0 + i1) * 0.5f; m.Box(c - V(w0 * 0.82f, 0.0028f, 0.0032f), c + V(w0 * 0.82f, 0.0028f, 0.0032f), steelDark); }
                }
                Drum(m, steelDark, V(-0.0175f, 0, 0), V(0.0175f, 0, 0), 0.0185f, 18, black);
                var go = Part($"Claw finger {f}", m, O, false); go.transform.SetParent(hand.transform, false); go.transform.localPosition = V(x, 0.140f, s * 0.066f); go.transform.localRotation = Quaternion.Euler(s * 14f, 0, 0);
            }
            PoseClaw(S, TableAt + V(-1.02f, 1.98f, -1.02f), Vector3.down, Vector3.right);
        }
        // two fingers on one side, the thumb between them on the other (along what it holds, which side)
        internal static readonly (float X, float S)[] ClawHinge = { (-0.046f, 1f), (0.046f, 1f), (0f, -1f) };
        // its wrist at w, its hand reaching along `down`, turned to lie along `along`: the same sums as the game side's
        internal static void PoseClaw(Transform S, Vector3 w, Vector3 down, Vector3 along)
        {
            var sh = ClawAt + V(0, ClawShoulder, 0); var d = w - sh; float L = Mathf.Clamp(d.magnitude, 0.30f, ClawU + ClawF - 0.012f); var dn = d.normalized;
            float a = (ClawU * ClawU + L * L - ClawF * ClawF) / (2f * L), h = Mathf.Sqrt(Mathf.Max(0f, ClawU * ClawU - a * a));
            var side = V(dn.z, 0, -dn.x).normalized; var above = (Vector3.up - dn * dn.y).normalized; var pole = (side * 0.985f + above * 0.17f).normalized;
            var el = sh + dn * a + pole * h; var ud = (el - sh).normalized; var fd = (w - el).normalized; var rt = Vector3.Cross(ud, fd).normalized; var fw = V(ud.x, 0, ud.z).normalized;
            S.Find("Claw turret").SetPositionAndRotation(ClawAt + V(0, 0.62f, 0), Quaternion.LookRotation(fw)); S.Find("Claw upper").SetPositionAndRotation(sh, Quaternion.LookRotation(Vector3.Cross(rt, ud), ud)); S.Find("Claw fore").SetPositionAndRotation(el, Quaternion.LookRotation(Vector3.Cross(rt, fd), fd));
            var x = (along - down * Vector3.Dot(along, down)).normalized; S.Find("Claw hand").SetPositionAndRotation(w, Quaternion.LookRotation(Vector3.Cross(x, down), down));
        }
    }
}