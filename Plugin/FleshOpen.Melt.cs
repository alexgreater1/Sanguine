using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// (172) Acid eating down through him (FlowCore.Acid.cs; owner: "melts in layers ... down to clean bone, slower the deeper it gets"). The same shape as skin
/// pulled off him (MakePulled: any outline, his own skin rolled in along it, what lies there by where on him it is), only that here the floor
/// goes down: each place the acid lies on (Melts) by how far it has eaten there, first his fat, then the muscle, and where it reaches his
/// bones they stop it: ribs, breastbone and spine on his trunk, the skull, one or two shafts in his limbs. Between his ribs the lung shows, in his
/// belly his guts.
/// </summary>
internal sealed partial class FleshOpen
{
    // (172) staples across a cut: it hardly gapes at one, little between two close to one another, and as before some 2 cm past the last
    public readonly List<(float U, float V)> Pins = new();
    private float Pinch(float u, float v)
    {
        if (Pins.Count == 0) return 1f;
        float a = 9f, b = 9f;
        foreach (var (pu, pv) in Pins) { float x = u - pu, y = v - pv, d = MathF.Sqrt(x * x + y * y); if (d < a) { b = a; a = d; } else if (d < b) b = d; }
        float k = Math.Clamp((a - 0.002f) / 0.018f, 0f, 1f); k = k * k * (3f - 2f * k);
        float open = 0.07f + 0.93f * k;
        return a + b < 0.034f ? Math.Min(open, 0.07f + 14f * a) : open;
    }

    public bool Acid;
    public readonly List<(float U, float V, float R, float Deep)> Melts = new();
    public float MeltDeepest, MeltBone;                      // (the log) how deep it went (m), how much of its floor is bare bone (0..1)

    // how far down it has eaten there (m from his skin)
    private float Melted(float u, float v)
    {
        float sum = 0f;
        foreach (var (mu, mv, r, deep) in Melts)
        {
            float x = u - mu, y = v - mv, d2 = x * x + y * y;
            if (d2 >= r * r) continue;
            float h = deep * Step01(0f, 0.62f, 1f - MathF.Sqrt(d2) / r);
            h *= h; sum += h * h;
        }
        if (sum <= 0f) return 0f;
        float p = u + U0, q = v + V0;
        return MathF.Sqrt(MathF.Sqrt(sum)) * (0.80f + 0.28f * Noise(new V3(p * 62f, q * 62f, s1 + 71f)) + 0.12f * Noise(new V3(p * 190f, q * 190f, s1 + 77f)));
    }

    // (176) his bones hold it up only so long (m of eating), then they go as well, and it goes on past them (owner: "Acid cant fully melt through him yet")
    private const float BoneHolds = 0.011f;
    private float PastBone(float m, float was) => m <= was ? m : Math.Min(was + Math.Max(0f, m - was - BoneHolds), Math.Max(was, (Thick > 0.02f ? Thick : 0.16f) * 0.84f));

    // his bones under his skin there, straight in, against how deep it has been eaten (m): past = how far it is past the nearest of them (< 0: not at one
    // yet, or beside it), at = how deep that one lies, along = the way it runs. No deeper than this there in any case; soft: what lies there then
    private float ToBone(V3 s, V3 way, float v, int bones, bool ribs, float warp, float m, out float to, out float at, out V3 along, out bool soft)
    {
        float past = -9f, dAt = 9f, most = 0.026f, d1 = m;
        V3 run = Up;
        soft = false;
        void Take(float depth, float aside, V3 r) { float p = Math.Min(Math.Min(d1 - depth, -aside), depth + BoneHolds - m); if (p > past) { past = p; dAt = depth; run = r; } }
        if (bones == 4) { most = 0.0085f; d1 = Math.Min(PastBone(m, most), 0.050f); Take(0.0062f + 0.0012f * warp, -1f, E2); }
        else if (bones > 0)
        {
            // a limb: its shafts, as cylinders beside its middle
            V3 off = s - AxisAt(v);
            off -= Up * Dot(off, Up);
            float r = off.magnitude, knob = Joint > 0 ? 1f - Step01(0.018f, 0.055f, MathF.Abs(Dot(s - JointAt, Up))) : 0f;
            most = r * 0.92f; d1 = Math.Min(m, most);
            V3 f = Dot(Fwd, Fwd) > 0.5f ? Fwd : E1, side = Unit(Cross(Up, f));
            void Shaft(V3 c, float rb)
            {
                rb *= 1f + 0.55f * knob;
                float far = Dot(c, way), l2 = Math.Max(0f, Dot(c, c) - far * far);
                Take(Math.Max(0.003f, r + far - MathF.Sqrt(Math.Max(0f, rb * rb - l2))), MathF.Sqrt(l2) - rb, Up);
            }
            if (bones == 2) { Shaft(side * (R0 * 0.36f), R0 * 0.23f); Shaft(side * (R0 * -0.36f), R0 * 0.21f); }
            else if (bones == 3) { Shaft(f * (R0 * 0.34f) + side * (R0 * 0.08f), R0 * 0.30f); Shaft(f * (R0 * -0.18f) - side * (R0 * 0.44f), R0 * 0.14f); }
            else Shaft(f * (R0 * 0.06f), Math.Clamp(R0 * 0.25f, 0.010f, 0.019f));
        }
        else
        {
            // his trunk: ribs, breastbone and spine; his lung between the ribs, his guts under his belly
            const float Pitch = 0.034f, Wide = 0.0092f;
            void Rib(float at1, float depth, V3 r)
            {
                float q = at1 / Pitch, x = MathF.Abs(q - MathF.Round(q)) * Pitch, k = Math.Min(1f, x / Wide);
                Take(depth + 0.0045f * (1f - MathF.Sqrt(1f - k * k)), x - Wide, r);
            }
            soft = true;
            bool known = HasNeck && Dot(Fwd, Fwd) > 0.5f;
            V3 d = s - NeckAt;
            float y = known ? Dot(d, Up) : v + V0, ax = known ? MathF.Abs(Dot(d, Right)) : 0.05f, front = known ? -Dot(way, Fwd) : 1f;
            V3 across = Unit(Cross(Up, way));
            if (!ribs || (known && y < -0.44f))
            {
                most = 0.042f; d1 = PastBone(m, most);
                if (front < -0.1f)
                {
                    Take(0.012f + 0.003f * MathF.Cos(y * 6.2831853f / Pitch), ax - 0.016f, Up);
                    if (y < -0.48f) Take(0.015f, Math.Max(ax - 0.055f, y + 0.50f), across);
                }
            }
            else
            {
                most = 0.0235f; d1 = PastBone(m, most);
                if (front > 0f)
                {
                    float over = known && y > -0.22f ? 0.0055f * Step01(0.02f, 0.05f, ax) : 0f;      // (his chest's own muscle)
                    if (known) Take(0.0075f, Math.Max(ax - 0.017f - 0.002f * warp, -0.25f - y), Up);
                    Rib(y + (known ? 0.42f * ax : 0f), 0.0118f + over, across);
                }
                else
                {
                    Take(0.0100f - 0.0028f * MathF.Cos(y * 6.2831853f / 0.031f), ax - 0.013f, Up);
                    Rib(y + 0.30f * ax, 0.0140f, across);
                }
            }
        }
        to = d1; at = dAt; along = run;
        return past;
    }    private V3 AxisAt(float v)
    {
        float y = Math.Clamp((v / Hv + 1f) * 0.5f * (G - 1), 0f, G - 1.001f);
        int j = (int)y;
        return Ax[j] + (Ax[j + 1] - Ax[j]) * (y - j);
    }

    // the floor where acid went: down from his skin, which layer lies open there (T as Flay's; kind: over 1.5 = bone, along: the way that runs)
    private float MeltFloor(float u, float v, V3 s, V3 way, int bones, bool ribs, ref UnderSkin b, ref float layer, float deep, out float kind, out V3 along)
    {
        kind = 0f; along = Up;
        float m = Melted(u, v);
        if (m < 0.0006f) return deep;
        float p = u + U0, q = v + V0, warp = 2f * Noise(new V3(p * 40f, q * 40f, s1 + 83f)) - 1f;
        float fatD = (bones == 4 ? 0.0022f : bones > 0 ? bones == 1 ? 0.0075f : 0.0045f : ribs ? 0.0070f : 0.0140f) * (0.82f + 0.36f * Noise(new V3(p * 24f, q * 24f, s1 + 91f)));
        float gone = Step01(fatD * 0.78f, fatD * 1.12f, m);
        b.T = 0.04f + (b.T0 - 0.04f) * gone;
        b.Fat = 0f;
        layer = 1.0f;
        // (the grooves between the bundles of his muscle eaten a little deeper)
        float past = ToBone(s, way, v, bones, ribs, warp, Math.Max(m - gone * Math.Clamp(b.Rise0, -0.0020f, 0.0030f) * 0.7f, 0.0004f), out float to, out float bone, out along, out bool soft);
        const float Near = 0.0045f;
        if (past > -Near)
        {
            // (how far past his bone, or short of it: the line between the two lies between the points)
            kind = 1.5f + 0.5f * Math.Clamp(past / Near, -1f, 1f);
            layer = 2.0f;
            if (past > 0f) to = Math.Min(to, bone);
            if (kind < 1.001f) kind = 0f;
        }
        // (176: his skull eaten through: his brain)
        if (kind < 1.001f && bones == 4 && m > 0.0074f + BoneHolds) { kind = 1f; layer = 8f; }
        if (kind < 1.001f && soft && m > (ribs ? 0.0200f : 0.0360f))
        {
            // his lung between his ribs, his guts under his belly
            kind = 1f; layer = 5f; along = Unit(Cross(Up, way));
            if (!ribs)
            {
                float w = MathF.Sin(p * 150f + 5f * Noise(new V3(p * 17f, q * 17f, s1 + 5f)) + 2.2f * MathF.Sin(q * 95f + s1));
                to -= 0.0060f * MathF.Sqrt(Math.Max(0f, 0.5f + 0.5f * w));
            }
        }
        return Math.Max(to, Math.Min(deep, m));
    }
}
}