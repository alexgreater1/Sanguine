using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// (170) What lies bare where his skin was pulled off him, by where on him that is. Owner: "For ripped off skin, depending on where it is, it
/// should look a little different. The face would have a visible shape to it (rather than just the default gore it has at the moment)".
/// Before, all of him was the same yellow fat. Now fat is only what is left lying in patches (thick on his belly, hardly any on
/// his head), and under it: his face (he has none on his skin: eyes, the bone and gristle of a nose, teeth, the muscles that
/// ring them), his scalp's pale sheet and the muscle over his temple, the fan of his chest with the breastbone and ribs under it, the
/// straps down his belly, his back with its spine, long muscles with pale sinew between them on his limbs, running into tendons.
///
/// Each point of the floor carries (CarlFlowFlesh.cginc): uv.x = 0.998 - 0.9 t, t = 0 fat .. 0.5 muscle .. 1 sinew / pale sheets; tangent = where
/// it lies among the fibres there: cm across them, cm along them, which muscle.
/// </summary>
internal sealed partial class FleshOpen
{
    public bool HasFace, HasNeck;
    public V3 Eye0, Eye1, MouthAt, NeckAt;                   // in the wound's bone's space
    public float EyeR = 0.012f;
    // (171) the bar on his face, all he has there: where, its ways, half as long and half as tall as it is; how much of the one under it shows (0..1)
    public bool HasBar; public V3 BarAt, BarX, BarY; public float BarHalf = 0.05f, BarTall = 0.009f, FaceBar;

    private struct UnderSkin { public float T, Rise, W, L, Id, Fat, Dark, Pit, T0, Rise0; }

    // one muscle: how round it stands (1 its middle, 0 the groove beside it), wide: cm
    private static float Belly(float w, float wide, out float groove)
    {
        float f = w / wide, k = f - MathF.Floor(f) - 0.5f, a = 1f - 4f * k * k;
        groove = Step01(0.40f, 0.49f, MathF.Abs(k));
        return a;
    }

    // u, v: where; s, n, way: his skin there, its way out, the way in; x: how far in from the edge
    private UnderSkin Flay(float u, float v, float x, V3 s, V3 n, V3 way, int bones, bool ribs)
    {
        var b = new UnderSkin { T = 0.5f, Fat = 0.0030f };
        float p = u + U0, q = v + V0;
        float big = Noise(new V3(p * 21f, q * 21f, s1 + 3f)), mid = Noise(new V3(p * 55f, q * 55f, s1 + 13f)), warp = (Noise(new V3(p * 11f, q * 11f, s1 + 27f)) - 0.5f) * 1.4f, g;
        float patch = 0.68f * big + 0.32f * mid, fatK;       // (over fatK: fat still lies there)
        if (bones == 4 && HasFace && Dot(Fwd, Fwd) > 0.5f) { Head(ref b, s, way, out fatK, warp); }
        else if (bones == 0 && HasNeck && Dot(Fwd, Fwd) > 0.5f)
        {
            V3 d = s - NeckAt;
            float y = Dot(d, Up), lx = Dot(d, Right), ax = MathF.Abs(lx), front = -Dot(way, Fwd);
            b.Id = lx < 0f ? 1f : 2f;
            if (front > -0.05f)
            {
                float pecLow = -0.215f - 0.10f * Math.Max(0f, 0.10f - ax) + 0.25f * Math.Max(0f, ax - 0.10f), nav = y + 0.36f;
                if (y > pecLow)
                {
                    // his chest: a fan of it from the breastbone out to under his arm
                    fatK = 0.66f; b.Fat = 0.0042f;
                    float cx = 0.185f - ax, cy = y + 0.105f, r = MathF.Sqrt(cx * cx + cy * cy), a = MathF.Atan2(cy, Math.Max(cx, 0.005f));
                    b.W = a * 11f + warp * 0.35f; b.L = r * 100f;
                    b.Rise = 0.0016f * Belly(b.W, 1.55f, out g) * Step01(0.03f, 0.08f, r);
                    b.T = 0.5f + 0.18f * g;
                    // the breastbone down the middle, its sheet over it
                    float st = 1f - Step01(0.010f, 0.021f, ax + 0.004f * warp);
                    b.T = Mix1(b.T, 0.92f, st); b.Rise = Mix1(b.Rise, -0.0006f + 0.0012f * MathF.Cos(y * 150f), st);
                }
                else if (ax > 0.058f + 0.011f * warp || y > -0.238f - 0.55f * ax)
                {
                    // his ribs under a thin sheet, the muscle between them
                    fatK = 0.64f; b.Fat = 0.0050f;
                    float ry = y + 0.42f * ax + 0.006f * warp;
                    float c = MathF.Cos(ry * 6.2831853f / 0.034f), low = Step01(-0.42f, -0.36f, y);
                    b.W = ry * 100f; b.L = lx * 100f;
                    b.Rise = 0.0026f * c * low; b.T = 0.5f + 0.40f * Step01(-0.15f, 1.0f, c) * low;
                }
                else
                {
                    // the straps down his belly, the pale line between them, sinew across them; most of it under fat
                    fatK = nav > 0f ? 0.47f : 0.42f; b.Fat = 0.0085f;
                    b.W = lx * 100f + warp * 0.3f; b.L = y * 100f;
                    float yb = (y + 0.35f * ax * (lx < 0f ? 1f : 0.6f) + 0.007f * warp) / 0.071f, bar = 1f - Step01(0.0015f, 0.0065f, MathF.Abs((yb - MathF.Floor(yb) - 0.5f) * 0.071f)), mline = 1f - Step01(0.002f, 0.009f, ax + 0.002f * warp);
                    b.Rise = 0.0030f * (1f - Sq(Math.Min(1f, MathF.Abs(ax - 0.028f) / 0.030f))) * (1f - bar);
                    b.T = Math.Max(0.5f + 0.29f * bar * (0.55f + 0.75f * mid), 0.5f + 0.36f * mline);
                }
            }
            else
            {
                fatK = y < -0.38f ? 0.52f : 0.66f; b.Fat = y < -0.38f ? 0.0075f : 0.0040f;
                float spine = 1f - Step01(0.008f, 0.017f, ax), long2 = 1f - Step01(0.040f, 0.050f, ax), dia = 1f - Step01(0.75f, 1.05f, ax / 0.075f + MathF.Abs(y + 0.44f) / 0.13f);
                float seam = y + 0.20f + 0.55f * ax + 0.012f * warp;
                if (seam > 0f) { float cx = 0.20f - ax, cy = y + 0.05f, r = MathF.Sqrt(cx * cx + cy * cy); b.W = MathF.Atan2(cy, Math.Max(cx, 0.005f)) * 13f + warp * 0.3f; b.L = r * 100f; }
                else { b.W = (y - 0.75f * ax) * 80f + warp * 0.4f; b.L = (ax + 0.6f * y) * 100f; }
                b.Rise = 0.0015f * Belly(b.W, 1.9f, out g) - 0.0010f * (1f - Step01(0.002f, 0.008f, MathF.Abs(seam))); b.T = 0.5f + 0.16f * g;
                if (long2 > 0f && y < -0.12f) { b.Rise = Mix1(b.Rise, 0.0032f * (1f - Sq((ax - 0.028f) / 0.024f)), long2); if (long2 > 0.5f) { b.W = lx * 100f; b.L = y * 100f; b.Id += 2f; } }
                b.T = Mix1(b.T, 0.97f, Math.Max(dia, spine));
                b.Rise = Mix1(b.Rise, 0.0036f * Step01(-0.3f, 0.8f, MathF.Cos(y * 6.2831853f / 0.031f)), spine);
            }
        }
        else if (bones > 0 && bones != 4)
        {
            // a limb: long muscles side by side, pale sinew in the grooves, tendons towards its joints
            float round = 6.2831853f * R0, many = bones == 1 ? 5f : 6f, per = round / many;
            float lean = 0.010f * MathF.Sin(q * 13f + s1), at = p + lean + 0.004f * warp;
            float f = at / per, k = f - MathF.Floor(f) - 0.5f;
            fatK = bones == 1 ? 0.58f : 0.68f; b.Fat = bones == 1 ? 0.0060f : 0.0032f;
            b.Id = ((int)MathF.Floor(f) % 7 + 7) % 7;
            b.W = k * per * 100f; b.L = q * 100f;
            float sep = Step01(0.40f, 0.485f, MathF.Abs(k));
            b.Rise = 0.0040f * (1f - 4f * k * k) - 0.0012f;
            b.T = 0.5f + 0.45f * sep;
            if (Joint > 0)
            {
                // (the tendons: narrow pale cords, the muscle ending in them)
                float jd = MathF.Abs(Dot(s - JointAt, Up)), near = 1f - Step01(0.030f, 0.075f, jd + 0.010f * warp);
                float cord = 1f - Step01(0.10f, 0.20f, MathF.Abs(k) - 0.02f);
                b.T = Mix1(b.T, 0.62f + 0.38f * cord, near); b.Rise = Mix1(b.Rise, -0.0014f + 0.0030f * cord, near); fatK += 0.05f * near;
            }
        }
        else
        {
            // (not known where: muscle across, fat in patches)
            fatK = ribs ? 0.56f : 0.48f; b.Fat = 0.0050f;
            b.W = p * 100f + warp * 0.4f; b.L = q * 100f;
            b.Rise = 0.0015f * Belly(b.W, 1.7f, out g); b.T = 0.5f + 0.2f * g;
        }
        // fat still on it in patches, more of it along the edge; nothing of it left in his eyes or over his teeth
        float edge = 0.10f * (1f - Step01(0.004f, 0.022f, x)), fat = Step01(fatK - 0.03f, fatK + 0.05f, patch + edge) * (1f - b.Dark);
        b.T0 = b.T; b.Rise0 = b.Rise;                        // (172: with none of his fat left on it, FleshOpen.Melt.cs)
        b.T *= 1f - fat;
        b.Rise = b.Rise * (1f - fat) + fat * (b.Fat * (0.55f + 0.7f * mid));
        // (thin towards the edge: it comes out from under his skin there)
        b.Rise = b.Rise * Step01(0.001f, 0.010f, x) - b.Pit * Step01(0.002f, 0.009f, x);
        return b;
    }

    // his head: X to his right, Y up, both in half the distance between his eyes; from the middle between them
    private float FaceUnit => Math.Max(0.02f, (Eye1 - Eye0).magnitude * 0.5f);
    private void FaceFrame(out V3 mid, out V3 rt, out V3 up)
    {
        mid = (Eye0 + Eye1) * 0.5f;
        rt = Unit(Eye1 - Eye0);
        if (Dot(rt, Right) < 0f) rt = rt * -1f;
        up = Unit(Cross(rt, Fwd)); if (Dot(up, Up) < 0f) up = up * -1f;
        up = Unit(up - rt * Dot(up, rt));
    }
    private void Head(ref UnderSkin b, V3 s, V3 way, out float fatK, float warp)
    {
        FaceFrame(out V3 mid, out V3 rt, out V3 up);
        float E = FaceUnit, X = Dot(s - mid, rt) / E, Y = Dot(s - mid, up) / E, ax = MathF.Abs(X), front = -Dot(way, Fwd), my = Dot(MouthAt - mid, up) / E;
        my = Math.Clamp(my, -3.0f, -1.6f);
        fatK = 0.80f; b.Fat = 0.0018f; b.Id = X < 0f ? 1f : 2f;
        float cm = E * 100f;
        // the pale sheet over his skull, bone showing through where it was torn off too
        b.T = 0.93f; b.W = X * cm; b.L = Y * cm; b.Rise = -0.0008f;
        // over his temples: a fan down to the jaw
        float side = Step01(1.45f, 1.85f, ax + (front < 0.2f ? 0.6f : 0f)) * (1f - Step01(1.2f, 2.0f, Y + 0.25f * warp)) * Step01(-0.45f, 0.05f, front);
        if (side > 0.3f && Y < -1.35f)
        {
            // (the big one of his jaw)
            b.W = (ax + 0.25f * Y) * cm + warp * 0.2f; b.L = Y * cm; b.Id += 6f;
            b.T = Mix1(b.T, 0.5f, Step01(0.3f, 0.7f, side)); b.Rise = 0.0018f * Belly(b.W, 1.3f, out _) - 0.0012f * Step01(-1.5f, -1.35f, Y);
        }
        else if (side > 0.3f)
        {
            float cy = Y + 1.6f, cx = ax - 1.9f, r = MathF.Sqrt(cx * cx + cy * cy);
            b.W = MathF.Atan2(cx, Math.Max(cy, 0.05f)) * 2.6f * cm; b.L = r * cm; b.Id += 2f;
            b.T = Mix1(b.T, 0.5f, Step01(0.3f, 0.7f, side)); b.Rise = 0.0016f * Belly(b.W, 1.2f, out _);
        }
        if (front < 0.12f) return;
        float on = Step01(0.12f, 0.30f, front);
        // his forehead: straight up and down
        if (Y > 0.55f && Y < 2.1f && ax < 1.55f) { b.W = X * cm + warp * 0.15f; b.L = Y * cm; b.Rise = 0.0009f * Belly(b.W, 0.95f, out float gg); b.T = Mix1(b.T, Mix1(0.52f + 0.2f * gg, 0.95f, Math.Min(1f, 1f - Step01(0.02f, 0.10f, ax) + Step01(1.5f, 2.05f, Y))), on); }
        // his cheeks and jaw: bands from the cheekbone down to the corner of his mouth, a soft pad between
        if (Y <= 0.55f && ax < 1.75f)
        {
            float ex = ax - 0.85f, ey = Y - my, dx = 0.62f, dy = 0.78f;      // (the way they run)
            b.W = (ex * dy - ey * dx) * cm; b.L = (ex * dx + ey * dy) * cm; b.Id += 4f;
            b.Rise = 0.0021f * Belly(b.W, 0.95f, out float gg);
            b.T = Mix1(b.T, 0.5f + 0.22f * gg, on);
            float pad = 1f - Step01(0.30f, 0.46f, MathF.Sqrt(Sq(ax - 1.32f) + Sq((Y + 1.25f) * 0.9f)));
            b.T *= 1f - pad * on; b.Rise = Mix1(b.Rise, 0.0030f, pad);
            if (Y < my - 0.55f) { b.W = X * cm; b.L = Y * cm; b.Rise = 0.0014f * Belly(b.W, 1.05f, out gg); b.T = 0.5f + 0.2f * gg; }
        }
        // the middle of his face: a pale line where the two sides of it meet
        if (Y < -0.35f) { float mline = (1f - Step01(0.03f, 0.10f, ax + 0.02f * warp)) * on; b.T = Mix1(b.T, 0.90f, mline); b.Rise = Mix1(b.Rise, -0.0006f, mline); }
        // round the bar that is his eyes: one ring of muscle, and a groove it is set into (FaceParts sets it)
        if (HasBar)
        {
            float px = Dot(s - BarAt, BarX), py = Dot(s - BarAt, BarY), d = BarFar(px, py) * 100f;      // (cm outside it)
            if (d < 1.5f)
            {
                float ring = 1f - Step01(1.15f, 1.5f, d);
                if (ring > 0.4f) { b.W = d; b.L = (MathF.Abs(px) > BarHalf - BarTall ? MathF.Atan2(py, MathF.Abs(px) - BarHalf + BarTall) * 0.9f + 9f : px * 100f) + (py < 0f ? 40f : 0f); b.Id = py < 0f ? 10f : 11f; }
                b.T = Mix1(b.T, 0.5f, ring); b.Rise = Mix1(b.Rise, 0.0024f * (1f - Sq(Math.Clamp((d - 0.62f) / 0.55f, -1f, 1f))), ring);
                float set = 1f - Step01(0.05f, 0.28f, d);
                if (set > 0f) { b.Pit = 0.0030f * set; b.Dark = Math.Max(b.Dark, set); b.Rise *= 1f - set; }
            }
        }
    }
    // how far outside the bar a place is (m, < 0: under it): round ends
    private float BarFar(float x, float y)
    {
        float cx = Math.Max(0f, MathF.Abs(x) - (BarHalf - BarTall));
        return cx > 0f ? MathF.Sqrt(cx * cx + y * y) - BarTall : MathF.Abs(y) - BarTall;
    }

    // (171) What is under the bar on his face: another one, of bone. Owner: "the faces look good ... but its a bit much. He doesnt have a mouth,
    // nose, or really even eyes after all ... Maybe there could be a bar for where his eyes were ... Some kind of more comedic element". His eyes,
    // his nose and his teeth are gone; the muscles of his face are as they were.
    private void FaceParts(TornHead.Part pit, Func<float, float, float> SdAt, float lu, float hu, float lv, float hv)
    {
        FaceBar = 0f;
        if (!HasFace || !HasBar) return;
        // where on his skin a place of his face is
        const int GN = 60;
        var near = new List<(float U, float V, float X, float Y)>();
        for (int j = 0; j <= GN; j++)
            for (int i = 0; i <= GN; i++)
            {
                float u = lu + (hu - lu) * i / GN, v = lv + (hv - lv) * j / GN;
                V3 s = Skin(u, v, out _, out _, out V3 way);
                if (-Dot(way, Fwd) < -0.05f) continue;
                near.Add((u, v, Dot(s - BarAt, BarX), Dot(s - BarAt, BarY)));
            }
        bool On(float X, float Y, out float u, out float v)
        {
            u = v = 0f;
            float best = 0.00016f;                           // (within 1.3 cm of a place looked at)
            foreach (var c in near) { float d = Sq(c.X - X) + Sq(c.Y - Y); if (d < best) { best = d; u = c.U; v = c.V; } }
            if (best >= 0.00016f) return false;
            const float e = 0.002f;
            for (int k = 0; k < 4; k++)
            {
                Of(u, v, out float x0, out float y0); Of(u + e, v, out float x1, out float y1); Of(u, v + e, out float x2, out float y2);
                float a = (x1 - x0) / e, b = (x2 - x0) / e, c = (y1 - y0) / e, d = (y2 - y0) / e, det = a * d - b * c;
                if (MathF.Abs(det) < 0.02f) break;
                float rx = X - x0, ry = Y - y0;
                u += Math.Clamp((rx * d - b * ry) / det, -0.008f, 0.008f); v += Math.Clamp((a * ry - rx * c) / det, -0.008f, 0.008f);
            }
            return true;
        }
        void Of(float u, float v, out float X, out float Y) { V3 s = Skin(u, v, out _, out _, out _); X = Dot(s - BarAt, BarX); Y = Dot(s - BarAt, BarY); }
        // along it: where it lies, following his face; sunk under his skin where that is still on
        const int R = 41, A = 22;
        var at = new V3[R]; var nn = new V3[R]; var ws = new V4[R]; var up = new float[R]; var has = new bool[R];
        int seen = 0;
        for (int r = 0; r < R; r++)
        {
            float x = -BarHalf * MathF.Cos(3.1415927f * r / (R - 1f));
            if (!On(x, 0f, out float u, out float v)) continue;
            has[r] = true;
            at[r] = Drawn(u, v, out nn[r]); ws[r] = WAt(u, v);
            float bare = Step01(0.0015f, 0.008f, SdAt(u, v));
            up[r] = Mix1(-0.0085f, 0.0012f, bare);
            if (bare > 0.5f) seen++;
        }
        if (seen < 3) return;
        for (int r = 0; r < R; r++)
        {
            if (has[r]) continue;
            int k = 1;
            while (k < R && !(r - k >= 0 && has[r - k]) && !(r + k < R && has[r + k])) k++;
            int q = r - k >= 0 && has[r - k] ? r - k : r + k;
            float x = -BarHalf * MathF.Cos(3.1415927f * r / (R - 1f)), xq = -BarHalf * MathF.Cos(3.1415927f * q / (R - 1f));
            at[r] = at[q] + BarX * (x - xq) - nn[q] * (MathF.Abs(x - xq) * 0.5f); nn[r] = nn[q]; ws[r] = ws[q]; up[r] = Math.Min(up[q], -0.004f);
        }
        FaceBar = seen / (float)R;
        var ring = new int[A * R];
        V3 mid = default;
        const float Thick = 0.0052f;
        for (int r = 0; r < R; r++)
        {
            float t = 3.1415927f * r / (R - 1f), end = MathF.Pow(MathF.Max(MathF.Sin(t), 0f), 0.42f), x = -BarHalf * MathF.Cos(t);
            // (round ends as wide as it is tall)
            float cap = Math.Max(0f, MathF.Abs(x) - (BarHalf - BarTall)) / BarTall, tall = BarTall * MathF.Sqrt(Math.Max(0f, 1f - cap * cap));
            V3 n = nn[r], al = Unit(at[Math.Min(r + 1, R - 1)] - at[Math.Max(r - 1, 0)]), hi = Unit(Cross(n, al));
            if (Dot(hi, BarY) < 0f) hi = hi * -1f;
            V3 c = at[r] + n * (up[r] - Thick);
            pit.Bend = ws[r];
            for (int a = 0; a < A; a++)
            {
                float f = 6.2831853f * a / A, cs = MathF.Cos(f), sn = MathF.Sin(f);
                float y = MathF.Sign(cs) * MathF.Pow(MathF.Abs(cs), 0.62f) * tall, z = MathF.Sign(sn) * MathF.Pow(MathF.Abs(sn), 0.55f) * Thick * end;
                // (bone, clean; a few hairline cracks and blood in the groove round it come from the shader)
                int q = ring[a * R + r] = pit.Add(c + hi * y + n * z, 2f, 1.035f, 0.5f, 0.72f + 0.28f * Step01(-0.2f, 0.7f, sn));
                pit.Shut[q] = al; pit.H[q] = 0.002f;
            }
            mid += c;
        }
        mid = mid * (1f / R);
        int from = pit.T.Count;
        TornHead.Sheet(pit, ring, A, R, null, false);
        for (int t = from; t + 2 < pit.T.Count; t += 3)
        {
            // (outside outwards: seen from the middle of it there, not of all of it: it is bent round his face)
            V3 a = pit.P[pit.T[t]], b = pit.P[pit.T[t + 1]], e = pit.P[pit.T[t + 2]], f = Cross(b - a, e - a), m = (a + b + e) * (1f / 3f);
            int r = Math.Clamp(Array.IndexOf(ring, pit.T[t]) % R, 0, R - 1);
            if (Dot(f, m - (at[r] + nn[r] * (up[r] - Thick))) < 0f) { (pit.T[t + 1], pit.T[t + 2]) = (pit.T[t + 2], pit.T[t + 1]); f = f * -1f; }
            pit.N[pit.T[t]] += f; pit.N[pit.T[t + 1]] += f; pit.N[pit.T[t + 2]] += f;
        }
    }    // a sheet round a middle, its outside outwards
    private static void Closed(TornHead.Part m, int[] ring, int round, int rows, V3 c)
    {
        int from = m.T.Count;
        TornHead.Sheet(m, ring, round, rows, null, false);
        for (int t = from; t + 2 < m.T.Count; t += 3)
        {
            V3 a = m.P[m.T[t]], b = m.P[m.T[t + 1]], e = m.P[m.T[t + 2]], f = Cross(b - a, e - a);
            if (Dot(f, a + b + e - c * 3f) < 0f) { (m.T[t + 1], m.T[t + 2]) = (m.T[t + 2], m.T[t + 1]); f = f * -1f; }
            m.N[m.T[t]] += f; m.N[m.T[t + 1]] += f; m.N[m.T[t + 2]] += f;
        }
    }
}
}
