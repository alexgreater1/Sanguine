using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// (98) What lies in a hole by where on him it is. Owner: "depending on where you shoot him, the gore should be different.
/// Currently, its just a pasted gore effect all throughout his body (other than the ribcage and organ locations). He should
/// have things like bones and other stuff." So near a joint the bones end there in rounded knobs with the joint between them
/// (a kneecap in front of a knee, the point of an elbow behind it, the ball of a shoulder or a hip), at a wrist or an ankle
/// small bones in a cluster and the pale tendons over them, at the top of his chest a collarbone (two and his windpipe at
/// the bottom of his neck), at his hips the rim of his hip bone, and his belly has more fat and, from behind, his lower
/// backbone. The joint is found by FlowCore (BeginOpen: Joint, JointAt in the bone's space).
/// </summary>
internal sealed partial class FleshOpen
{
    // 0 none, 1 shoulder, 2 elbow, 3 wrist, 4 hip, 5 knee, 6 ankle, 7 the bottom of his neck, 8 his waist
    public int Joint;
    public V3 JointAt;
    public string Has = "";                                   // (made) what was put in it for where it is, for the log

    public static string JointName(int j) => j switch { 1 => "shoulder", 2 => "elbow", 3 => "wrist", 4 => "hip", 5 => "knee", 6 => "ankle", 7 => "neck", 8 => "waist", _ => "" };

    private void Said(string what) => Has = Has.Length == 0 ? what : Has + ", " + what;

    // where the joint is on the lattice (v up him, u round him); false: not near enough this hole to show
    private bool JointHere(out float ju, out float jv)
    {
        ju = jv = 0f;
        if (Joint == 0) return false;
        Round0(JointAt, out ju, out jv, out _, out _);
        return MathF.Abs(jv - cv) < Mean + 0.035f;
    }

    // a knob of bone: a short rounded bar across the way the limb runs (a joint's end: two lobes as one), lying `deep` in at (u, v)
    private bool Knob(TornHead.Part pit, float u, float v, float deep, float r, float len, V3 across, Random rnd, float seed)
    {
        V3 mid = Under(u, v, deep);
        if (Bare(mid, -r * 0.6f) < 0f) return false;
        Cell(u, v, out int q, out float fx, out float fy);
        V3 o = Unit(Mix(In, q, fx, fy)) * -1f;
        across = Unit(across - o * Dot(across, o));
        const int n = 6;
        var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
        V4 w = Mix(W, q, fx, fy);
        for (int k = 0; k <= n; k++) { path[k] = mid + across * (len * (k / (float)n - 0.5f)); outs[k] = o; ws[k] = w; }
        int start = pit.P.Count;
        Bar(pit, path, outs, r, r * 1.08f, false, false, rnd, seed, ws, 0.02f, 0.25f, true);
        Tag(pit, start, -1f, across, deep);
        return true;
    }

    // a bar of bone along the lattice from (u0, v0) to (u1, v1), `deep` in, broken at either end
    private void BoneAlong(TornHead.Part pit, float u0, float v0, float u1, float v1, float deep, float r1, float r2, bool brokenA, bool brokenB, Random rnd, float seed, float sag = 0f)
    {
        float len = MathF.Sqrt(Sq(u1 - u0) + Sq(v1 - v0));
        if (len < 0.006f) return;
        int n = Math.Max(5, (int)(len / 0.0035f)), start = pit.P.Count;
        var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
        for (int k = 0; k <= n; k++)
        {
            float f = k / (float)n, u = Math.Clamp(u0 + (u1 - u0) * f, -Hu * 0.98f, Hu * 0.98f), v = Math.Clamp(v0 + (v1 - v0) * f, -Hv * 0.98f, Hv * 0.98f);
            path[k] = Under(u, v, deep + sag * 4f * f * (1f - f));
            Cell(u, v, out int q, out float fx, out float fy);
            outs[k] = Unit(Mix(In, q, fx, fy)) * -1f;
            ws[k] = Mix(W, q, fx, fy);
        }
        Bar(pit, path, outs, r1, r2, brokenA, brokenB, rnd, seed, ws, 0.10f, 0.15f);
        Tag(pit, start, -1f, Unit(path[n] - path[0]), deep);
    }

    // a bar of bone along a path on the lattice (s 0..1 -> u, v, how deep), from s0 to s1
    private void BoneOn(TornHead.Part pit, Func<float, (float U, float V, float D)> at, float s0, float s1, float r1, float r2, bool brokenA, bool brokenB, Random rnd, float seed)
    {
        var (ua, va, _) = at(s0); var (ub, vb, _) = at(s1);
        float len = MathF.Sqrt(Sq(ub - ua) + Sq(vb - va)) + 1e-5f;
        int n = Math.Max(5, (int)(len / 0.0035f)), start = pit.P.Count;
        if (len < 0.006f) return;
        var path = new V3[n + 1]; var outs = new V3[n + 1]; var ws = new V4[n + 1];
        float d0 = 0f;
        for (int k = 0; k <= n; k++)
        {
            var (u, v, d) = at(s0 + (s1 - s0) * k / n);
            u = Math.Clamp(u, -Hu * 0.98f, Hu * 0.98f); v = Math.Clamp(v, -Hv * 0.98f, Hv * 0.98f);
            if (k == 0) d0 = d;
            path[k] = Under(u, v, d);
            Cell(u, v, out int q, out float fx, out float fy);
            outs[k] = Unit(Mix(In, q, fx, fy)) * -1f;
            ws[k] = Mix(W, q, fx, fy);
        }
        Bar(pit, path, outs, r1, r2, brokenA, brokenB, rnd, seed, ws, 0.10f, 0.15f);
        Tag(pit, start, -1f, Unit(path[n] - path[0]), d0);
    }
    // stretches of such a path that lie open
    private List<(float A, float B)> OpenOn(Func<float, (float U, float V, float D)> at, float r)
    {
        var got = new List<(float, float)>();
        var (u0, v0, _) = at(0f); var (u1, v1, _) = at(1f);
        int n = Math.Clamp((int)((MathF.Sqrt(Sq(u1 - u0) + Sq(v1 - v0)) + 0.01f) / 0.0025f), 8, 200);
        float a = -1f, step = 1f / n;
        for (int k = 0; k <= n; k++)
        {
            float f = k * step;
            var (u, v, d) = at(f);
            bool open = MathF.Abs(u) < Hu * 0.95f && MathF.Abs(v) < Hv * 0.95f && Holds(u, v, 0.004f) && Bare(Under(u, v, d), r) > 0f;
            if (open && a < 0f) a = f;
            if ((!open || k == n) && a >= 0f) { if (f - a > 0.05f) got.Add((a, f)); a = -1f; }
        }
        return got;
    }
    // the middle of him at v
    private V3 AxAt(float v)
    {
        float j = Math.Clamp((v / Hv + 1f) * 0.5f * (G - 1), 0f, G - 1.001f);
        return Ax[(int)j] + (Ax[(int)j + 1] - Ax[(int)j]) * (j - (int)j);
    }
    // how deep in the hole is open at (u, v): where what is left of him begins (m)
    private float OpenTo(float u, float v)
    {
        float d = 0.003f;
        for (; d < 0.15f; d += 0.002f) if (Bare(Under(u, v, d), 0f) <= 0f) break;
        return d;
    }

    // stretches of a line on the lattice that lie open (in the hole and with nothing over them that deep)
    private List<(float A, float B)> OpenAlong(float u0, float v0, float u1, float v1, float deep, float r)
    {
        var got = new List<(float, float)>();
        float len = MathF.Sqrt(Sq(u1 - u0) + Sq(v1 - v0));
        if (len < 1e-4f) return got;
        float a = -1f;
        for (float s = 0f; s <= len; s += 0.0025f)
        {
            float f = s / len, u = u0 + (u1 - u0) * f, v = v0 + (v1 - v0) * f;
            bool open = MathF.Abs(u) < Hu * 0.95f && MathF.Abs(v) < Hv * 0.95f && Holds(u, v, 0.004f) && Bare(Under(u, v, deep), r) > 0f;
            if (open && a < 0f) a = f;
            if ((!open || s + 0.0025f > len) && a >= 0f) { if ((f - a) * len > 0.007f) got.Add((a, f)); a = -1f; }
        }
        return got;
    }

    // a tendon: a pale cord along the limb, close under his skin
    private void Tendon(TornHead.Part pit, float u, float v0, float v1, float deep, float r, float seed, int id, bool torn = false)
    {
        var path = new V3[9];
        var ws = new V4[9];
        for (int k = 0; k < 9; k++)
        {
            float f = k / 8f, v = Math.Clamp(v0 + (v1 - v0) * f, -Hv * 0.97f, Hv * 0.97f), uu = u + 0.0015f * (Noise(new V3(f * 3f, seed, id)) - 0.5f);
            path[k] = Under(uu, v, deep);
            ws[k] = WAt(uu, v);
        }
        int start = pit.P.Count;
        Rope(pit, path, r, torn, s1 + id * 2.3f, 1f, ws, 0.95f);
        Tag(pit, start, 5f, Unit(path[8] - path[0]), deep);
    }

    // ================================================================ what is in it, by where it is
    private void ByPlace(TornHead.Part pit, int[] wall, float[] x0, bool ribs, int bones, float seed, bool exit, bool peel)
    {
        if (exit || peel) return;
        var rnd = new Random((int)(seed * 61616f) + 41);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        bool near = JointHere(out float ju, out float jv);
        V3 sideways = side1;
        float front = FrontAt(Fwd), back = FrontAt(Fwd * -1f);

        if (bones == 0)
        {
            // ---- his trunk
            if (ribs && near && Joint == 1)
            {
                bool before = Dot(Fwd, Fwd) < 0.5f || Dot(Out, Fwd) > -0.15f;      // (his front or his side; behind: the shoulder blade)
                float toMid = !float.IsNaN(front) ? (front >= ju ? 1f : -1f) : (cu >= ju ? 1f : -1f);
                if (before)
                {
                    // the collarbones: thick, close under his skin, from his shoulder in to the top of his breastbone, rising a little
                    // outwards; both where the hole runs over the middle of him
                    float lies = 0.0055f + 0.004f * Math.Min(ks, 1f), r1 = F(0.0040f, 0.0050f), r2 = F(0.0058f, 0.0072f);
                    float v = jv + F(0.004f, 0.016f), mu = float.IsNaN(front) ? ju + toMid * 0.15f : front;
                    int made = 0;
                    for (int s = 0; s < 2; s++)
                    {
                        if (s == 1 && float.IsNaN(front)) break;
                        float a0 = s == 0 ? ju : 2f * mu - ju, b0 = mu - (s == 0 ? toMid : -toMid) * 0.011f, va = v, vb = v - 0.014f;
                        foreach (var (fa, fb) in OpenAlong(a0, va, b0, vb, lies, r1))
                        {
                            float A = a0 + (b0 - a0) * fa, B = a0 + (b0 - a0) * fb, VA = va + (vb - va) * fa, VB = va + (vb - va) * fb;
                            float m = 0.5f + F(-0.2f, 0.2f), gap = F(0.004f, 0.012f) / Math.Max(MathF.Abs(B - A), 0.01f);
                            float d = MathF.Abs(B - A), ext = 0.012f / Math.Max(d, 0.012f);
                            float Ua(float f) => A + (B - A) * f;
                            float Va(float f) => VA + (VB - VA) * f;
                            if (Grown > F(0.1f, 0.4f) && d > 0.02f) { BoneAlong(pit, Ua(-ext), Va(-ext), Ua(m - gap), Va(m - gap), lies + F(0f, 0.004f), r1, r2, false, true, rnd, s1 + 31f + s); BoneAlong(pit, Ua(1f + ext), Va(1f + ext), Ua(m + gap), Va(m + gap), lies + F(0f, 0.006f), r1, r2, false, true, rnd, s1 + 37f + s); }
                            else BoneAlong(pit, Ua(-ext), Va(-ext), Ua(1f + ext), Va(1f + ext), lies, r1, r2, false, false, rnd, s1 + 31f + s);
                            made++;
                        }
                    }
                    if (made > 0) Said(made > 1 ? "collarbones" : "a collarbone");
                    if (!float.IsNaN(front) && Holds(front, jv + 0.03f, 0f))
                    {
                        // his windpipe going up into his neck behind the top of his breastbone: a ribbed pale tube
                        foreach (var (fa, fb) in OpenAlong(front, jv - 0.01f, front, jv + 0.09f, 0.019f, 0.006f))
                        {
                            float lo = jv - 0.01f + 0.10f * fa, hi = jv - 0.01f + 0.10f * fb;
                            for (float r = lo; r < hi - 0.003f; r += 0.0055f)
                                BoneAlong(pit, front - 0.0002f, r, front + 0.0002f, Math.Min(r + 0.0038f, hi), 0.019f, 0.0070f, 0.0078f, false, false, rnd, s1 + 47f + r * 300f);
                            Said("his windpipe");
                            break;
                        }
                    }
                }
                else
                {
                    // the shoulder blade: a ridge of bone from his shoulder in towards his backbone, falling a little, and the flat of it under it
                    float lies = 0.009f + 0.005f * Math.Min(ks, 1f), v = jv - F(0.005f, 0.02f), u1 = ju + toMid * 0.12f;
                    int made = 0;
                    foreach (var (fa, fb) in OpenAlong(ju, v, u1, v - 0.03f, lies, 0.004f))
                    {
                        float A = ju + (u1 - ju) * fa, B = ju + (u1 - ju) * fb;
                        BoneAlong(pit, A - toMid * 0.01f, v - 0.03f * fa, B + toMid * 0.01f, v - 0.03f * fb, lies, 0.0045f, 0.0050f, false, Grown > 0.55f, rnd, s1 + 57f);
                        made++;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        float vv = v - 0.025f - 0.022f * k, ua = ju + toMid * (0.025f + 0.012f * k), ub = ju + toMid * (0.105f - 0.004f * k);
                        foreach (var (fa, fb) in OpenAlong(ua, vv, ub, vv - 0.008f, lies + 0.004f, 0.002f))
                        {
                            BoneAlong(pit, ua + (ub - ua) * fa, vv - 0.008f * fa, ua + (ub - ua) * fb, vv - 0.008f * fb, lies + 0.004f, 0.0020f, 0.0110f, Grown > 0.4f, Grown > 0.6f, rnd, s1 + 59f + k);
                            made++;
                        }
                    }
                    if (made > 0) Said("his shoulder blade");
                }
                if (Holds(ju, jv, 0.01f))
                {
                    // the ball of his upper arm in its socket, deep at the side of his chest
                    if (Knob(pit, ju, jv, 0.034f, 0.019f, 0.022f, side2, rnd, s1 + 53f)) Said("the ball of his shoulder");
                }
            }
            if (!ribs)
            {
                // his belly or hips
                if (near && Joint == 4)
                {
                    // the rim of his hip bone: a thick ridge arching over the joint, highest at his side, falling to the front and the
                    // back, close under his skin; shot through, it is broken, its ends splintered and pushed in. Under it the flat of
                    // the bone (the wing) goes down and in.
                    float top = jv + F(0.075f, 0.095f), lies = 0.011f + 0.007f * Math.Min(ks, 1f), ua = cu - 0.13f, ub = cu + 0.13f, wob = F(0f, 9f);
                    (float, float, float) Crest(float s) { float u = ua + (ub - ua) * s; return (u, top - 0.85f * Sq(u - ju) + 0.004f * (Noise(new V3(u * 40f, wob, 1f)) - 0.5f), lies + 0.6f * Sq(u - ju)); }
                    int made = 0;
                    foreach (var (fa, fb) in OpenOn(Crest, 0.005f))
                    {
                        float ext = 0.014f / (ub - ua), wide = (fb - fa) * (ub - ua);
                        if (wide > 0.035f || Grown > F(0.1f, 0.35f))
                        {
                            // broken where it lies open: two ends splintered, pushed in a little
                            float m = fa + (fb - fa) * F(0.3f, 0.7f), gap = F(0.006f, 0.02f) / (ub - ua), p1 = F(0.002f, 0.010f), p2 = F(0.002f, 0.010f);
                            BoneOn(pit, s => { var (u, v, d) = Crest(s); float k = Math.Clamp((s - fa) / Math.Max(m - fa, 1e-3f), 0f, 1f); return (u, v, d + p1 * k * k); }, fa - ext, m - gap, 0.0058f, 0.0100f, false, true, rnd, s1 + 61f);
                            BoneOn(pit, s => { var (u, v, d) = Crest(s); float k = Math.Clamp((fb - s) / Math.Max(fb - m, 1e-3f), 0f, 1f); return (u, v, d + p2 * k * k); }, fb + ext, m + gap, 0.0058f, 0.0100f, false, true, rnd, s1 + 63f);
                        }
                        else BoneOn(pit, Crest, fa - ext, fb + ext, 0.0058f, 0.0100f, false, false, rnd, s1 + 61f);
                        // the wing under it, going down and in: two broad thin pieces, broken off
                        for (int k = 0; k < 2; k++)
                        {
                            float s = fa + (fb - fa) * (0.3f + 0.4f * k) + F(-0.05f, 0.05f), dn = F(0.025f, 0.045f);
                            var (u0, v0, d0) = Crest(s);
                            (float, float, float) Wing(float t) => (u0 + (k == 0 ? -1f : 1f) * 0.006f * t, v0 - 0.006f - dn * t, d0 + 0.004f + 0.028f * t);
                            if (OpenOn(Wing, 0.002f).Count > 0) BoneOn(pit, Wing, 0f, 1f, 0.0022f, 0.0105f, false, true, rnd, s1 + 65f + k);
                        }
                        made++;
                    }
                    if (made > 0) Said("the rim of his hip bone");
                    if (Holds(ju, jv, 0.01f) && Knob(pit, ju, jv, 0.046f, 0.021f, 0.024f, side2, rnd, s1 + 67f)) Said("the ball of his hip");
                    if (!float.IsNaN(back) && Holds(back, jv + 0.02f, 0.01f))
                    {
                        // his sacrum, low at the back between his hips: a broad flat bone
                        foreach (var (fa, fb) in OpenAlong(back, jv - 0.03f, back, jv + 0.09f, 0.016f, 0.004f))
                        {
                            BoneAlong(pit, back, jv - 0.03f + 0.12f * fa, back, jv - 0.03f + 0.12f * fb, 0.016f, 0.0050f, 0.0210f, Grown > 0.5f, Grown > 0.3f, rnd, s1 + 69f);
                            Said("his sacrum");
                            break;
                        }
                    }
                }
                // from behind: his lower backbone, a row of thick stumps down the middle of his back
                if (!float.IsNaN(back) && Floor > 0.018f)
                {
                    int made = 0;
                    for (int q = (int)MathF.Floor((V0 - Hv) / 0.034f); q * 0.034f < V0 + Hv; q++)
                    {
                        var r2 = new Random((int)(seed * 66666f) + 191 + q * 1301);
                        float lo = q * 0.034f - V0, hi = lo + 0.025f;
                        if (lo < -Hv * 0.97f || hi > Hv * 0.97f || !Holds(back, (lo + hi) * 0.5f, 0f) || r2.NextDouble() < 0.1 + 0.3 * Grown) continue;
                        if (Bare(Under(back, (lo + hi) * 0.5f, 0.030f), -0.004f) < 0f) continue;
                        BoneAlong(pit, back + (float)(r2.NextDouble() - 0.5) * 0.004f, lo, back, hi, 0.030f, 0.0095f, 0.0145f, false, r2.NextDouble() < 0.4, r2, s1 + q);
                        made++;
                    }
                    if (made > 0) Said($"{made} of his lower backbone");
                }
            }
            return;
        }

        // ---- an arm or a leg: by the joint it is near
        if (!near) return;
        float boneR = bones == 1 ? Math.Clamp(R0 * 0.23f, 0.0080f, 0.0155f) : Math.Clamp(R0 * 0.22f, 0.0060f, 0.0120f);
        float boneDeep = R0 * 0.88f;
        float up = cv >= jv ? 1f : -1f;                       // which side of the joint the hole lies on
        if (Joint == 2 || Joint == 5)
        {
            // an elbow or a knee: both bones end there in broad rounded knobs, a gap between them
            float gap = F(0.004f, 0.009f) + 0.012f * Grown;
            float kr = boneR * (Joint == 5 ? 1.55f : 1.35f), klen = kr * (Joint == 5 ? 2.3f : 1.9f);
            float jdeep = Math.Max(kr + 0.005f, R0 * 0.70f);
            int made = 0;
            for (int s = -1; s <= 1; s += 2)
            {
                float v = jv + s * (gap * 0.5f + kr * 0.8f);
                if (!Holds(cu, v, 0.008f)) continue;
                // (two rounded lobes side by side with a notch between, as a thigh bone ends at the knee: one wide bar read as a pale block)
                bool any = false;
                for (int l = -1; l <= 1; l += 2)
                {
                    float lu = cu + l * klen * 0.27f + F(-0.002f, 0.002f);
                    if (Knob(pit, lu, v + F(-0.003f, 0.003f), jdeep + F(-0.002f, 0.003f), kr * F(0.78f, 0.9f), klen * 0.40f, sideways, rnd, s1 + 71f + s + l * 0.3f)) any = true;
                }
                if (any) made++;
            }
            if (made > 0) Said(made == 2 ? $"both bones' ends at the {JointName(Joint)}" : $"a bone's end at the {JointName(Joint)}");
            float fu = FrontAt(Fwd * (Joint == 5 ? 1f : -1f));
            if (!float.IsNaN(fu) && Holds(fu, jv, 0.004f))
            {
                // a kneecap in front of a knee; the point of an elbow behind it
                float lies = Joint == 5 ? 0.007f : 0.006f;
                if (Bare(Under(fu, jv, lies), 0.002f) > 0f)
                {
                    bool did = false;
                    if (Joint == 5)
                    {
                        // his kneecap shot apart: 2-4 pieces of it lying where it was, on what is left under them, and the broad band
                        // of tendon under it torn
                        int bits = 2 + rnd.Next(3);
                        for (int q = 0; q < bits; q++)
                        {
                            float pu = fu + F(-0.014f, 0.014f), pv = jv + 0.004f + F(-0.016f, 0.016f), len = F(0.009f, 0.017f), turn = F(0f, 3.1416f);
                            float du = MathF.Cos(turn) * len * 0.5f, dv = MathF.Sin(turn) * len * 0.5f;
                            if (!Holds(pu, pv, -0.003f)) continue;
                            float r1 = F(0.0030f, 0.0046f), at = Math.Clamp(OpenTo(pu, pv) - r1 * 0.5f, 0.006f, 0.032f);
                            BoneAlong(pit, pu - du, pv - dv, pu + du, pv + dv, at, r1, F(0.0055f, 0.0085f), rnd.NextDouble() < 0.7, true, rnd, s1 + 79f + q);
                            did = true;
                        }
                        if (did && Holds(fu, jv - 0.03f, 0f)) Tendon(pit, fu, jv - 0.06f, jv - 0.008f, 0.009f, 0.0042f, seed, 190, true);
                    }
                    else did = Knob(pit, fu, jv - up * 0.006f, lies + 0.004f, 0.0085f, 0.016f, sideways, rnd, s1 + 79f);
                    if (did) Said(Joint == 5 ? "pieces of his kneecap" : "the point of his elbow");
                }
            }
            // and the pale bands that hold it together, across the gap
            for (int t = 0; t < 2 + rnd.Next(3); t++)
            {
                float u = cu + F(-0.6f, 0.6f) * R0;
                if (!Holds(u, jv, 0f)) continue;
                Tendon(pit, u, jv - 0.02f, jv + 0.02f, Math.Min(jdeep - kr * 0.6f, 0.02f), F(0.0012f, 0.0022f), seed, 200 + t);
            }
        }
        else if (Joint == 3 || Joint == 6)
        {
            // a wrist or an ankle: little bones in a cluster, the pale tendons running over them to the hand or foot
            int many = 0;
            for (int q = 0; q < 6 + rnd.Next(5); q++)
            {
                float u = cu + F(-0.55f, 0.55f) * R0, v = jv + F(-0.018f, 0.018f);
                if (!Holds(u, v, 0f)) continue;
                float r = F(0.0035f, 0.0060f) * (Joint == 6 ? 1.3f : 1f);
                if (Knob(pit, u, v, R0 * F(0.40f, 0.72f), r, r * F(1.5f, 2.4f), Unit(sideways * F(-1f, 1f) + Unit(Up) * F(-1f, 1f)), rnd, s1 + 90f + q)) many++;
            }
            if (many > 0) Said($"{many} small bones of his {JointName(Joint)}");
            int cords = 0;
            for (int t = 0; t < 3 + rnd.Next(4); t++)
            {
                float u = cu + (t - 2.5f) * 0.28f * R0 + F(-0.004f, 0.004f);
                if (!Holds(u, cv, 0f)) continue;
                Tendon(pit, u, cv - 0.6f * Hv, cv + 0.6f * Hv, F(0.0035f, 0.0065f), F(0.0011f, 0.0020f), seed, 300 + t);
                cords++;
            }
            if (cords > 0) Said($"{cords} tendons");
        }
        else if (Joint == 1 || Joint == 4)
        {
            // the top of an arm or a leg: the ball of the bone where it goes into its socket
            if (Holds(cu, jv, 0.015f))
            {
                if (Knob(pit, cu, jv, boneDeep * (Joint == 4 ? 1.05f : 0.95f), Joint == 4 ? 0.021f : 0.018f, Joint == 4 ? 0.026f : 0.022f, sideways, rnd, s1 + 97f))
                    Said(Joint == 4 ? "the ball of his hip" : "the ball of his shoulder");
            }
        }
    }

    // (an arm's or a leg's bone near a joint: it stops short of it, the knob there stands for its end)
    private void JointCut(ref float a, ref float b)
    {
        if (Joint != 2 && Joint != 5 && Joint != 3 && Joint != 6) return;
        if (!JointHere(out _, out float jv)) return;
        float keep = Joint == 3 || Joint == 6 ? 0.022f : 0.020f;
        if (cv >= jv) a = Math.Max(a, jv + keep);
        else b = Math.Min(b, jv - keep);
    }
}

}
