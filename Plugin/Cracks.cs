using System;

namespace CarlFlow;

/// <summary>
/// Sounds made here (0.6.4; pure managed, as Gurgle.cs): a skull giving way (a dull, wet burst with a muffled crunch in it)
/// and teeth on a hard floor (a tiny bright tick).
/// </summary>
internal static class Cracks
{
    internal const int Rate = 44100, Skulls = 3, Count = 7;

    internal static float[] Make(int index)
    {
        var r = new Random(977 + index * 131);
        float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
        if (index >= Skulls)
        {
            var t = new float[(int)(0.07f * Rate)];
            float f1 = F(3100f, 4300f), f2 = f1 * F(1.55f, 1.8f), f3 = f1 * F(0.42f, 0.5f);
            for (int i = 0; i < t.Length; i++)
            {
                float s = i / (float)Rate, w = 6.2832f * s;
                t[i] = (0.6f * MathF.Sin(w * f1) * MathF.Exp(-s * 130f) + 0.3f * MathF.Sin(w * f2) * MathF.Exp(-s * 210f) + 0.35f * MathF.Sin(w * f3) * MathF.Exp(-s * 150f)
                        + 0.5f * F(-1f, 1f) * MathF.Exp(-s * 1500f)) * Math.Min(1f, i / 12f);
            }
            return Level(t, 0.5f);
        }
        // A skull giving way under skin and meat: a dull burst, bone crunching muffled inside it, and the wet of it:
        // a slap, a squelch, drops pattering down after. All of it noise; nothing in it rings (three hard resonances
        // a crack, as it was first, sounded like lego or glass to the owner).
        var d = new float[(int)(0.75f * Rate)];
        // the thud: a falling low note, gone in a tenth of a second, with the air it pushes
        float low = F(78f, 96f), turn = 0f, n1 = 0f, n2 = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float s = i / (float)Rate;
            turn += 6.2832f * (low * (0.5f + 0.75f * MathF.Exp(-s * 26f))) / Rate;
            n1 += (F(-1f, 1f) - n1) * 0.055f;
            n2 += (n1 - n2) * 0.055f;
            d[i] = (1.0f * MathF.Sin(turn) * MathF.Exp(-s * 21f) + 5.5f * n2 * MathF.Exp(-s * 30f)) * Math.Min(1f, s * 500f);
        }
        // the crunch: many small dull breaks, close together, fewer and weaker as it goes
        int many = 9 + r.Next(5);
        float at = 0.001f;
        for (int c = 0; c < many; c++)
        {
            Grain(d, at, F(260f, 820f), F(0.9f, 1.5f), F(0.006f, 0.017f), (c == 0 ? 1.5f : F(0.35f, 1f)) * MathF.Exp(-at * 9f) * 1.5f, r);
            at += F(0.003f, 0.019f);
        }
        // the slap of wet meat coming apart
        Grain(d, F(0.004f, 0.012f), F(900f, 1250f), 0.7f, 0.022f, 1.1f, r);
        // the squelch: a narrow band of noise whose pitch wanders, flapping open and shut
        {
            float from = F(0.05f, 0.08f), len = F(0.24f, 0.34f), p0 = F(0f, 6f), rate = F(20f, 32f), y1 = 0f, y2 = 0f, flap = 0f;
            for (int i = (int)(from * Rate); i < d.Length; i++)
            {
                float s = Math.Max(0f, i / (float)Rate - from), u = s / len;
                if (u > 1f) break;
                float f = 430f + 420f * MathF.Sin(3.1416f * MathF.Pow(u, 0.6f)) + 130f * MathF.Sin(s * 61f + p0);
                float g = MathF.Tan(3.1416f * f / Rate), q = 1f / 2.6f, h = 1f / (1f + g * (g + q)), x = F(-1f, 1f);
                float v1 = h * (y1 + g * (x - y2)), v2 = y2 + g * v1;
                y1 = 2f * v1 - y1; y2 = 2f * v2 - y2;
                flap += 6.2832f * rate * (1f + 0.5f * MathF.Sin(s * 23f + p0)) / Rate;
                float open = MathF.Pow(Math.Max(0f, 0.5f + 0.5f * MathF.Sin(flap)), 2.2f);
                d[i] += v1 * 2.3f * (0.15f + 0.85f * open) * MathF.Sin(3.1416f * MathF.Sqrt(u)) * (1f - 0.5f * u);
            }
        }
        // bits and drops falling after
        int bits = 12 + r.Next(8);
        for (int c = 0; c < bits; c++) Grain(d, 0.12f + 0.5f * MathF.Pow(F(0f, 1f), 1.4f), F(500f, 1500f), F(0.8f, 1.8f), F(0.004f, 0.011f), F(0.06f, 0.26f), r);
        // nothing sharp comes through skin and meat
        float a1 = 0f, a2 = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            a1 += (d[i] - a1) * 0.33f;
            a2 += (a1 - a2) * 0.33f;
            d[i] = MathF.Tanh(a2 * 1.3f) * Math.Min(1f, (d.Length - i) / 2500f);
        }
        return Level(d, 0.85f);
    }

    // a short burst of noise round f (a broad band: wide 1/q), over in about `len` seconds
    private static void Grain(float[] d, float at, float f, float q, float len, float gain, Random r)
    {
        float g = MathF.Tan(3.1416f * f / Rate), k = 1f / q, h = 1f / (1f + g * (g + k)), y1 = 0f, y2 = 0f;
        int from = (int)(at * Rate), n = (int)(len * 5f * Rate);
        for (int j = 0; j < n && from + j < d.Length; j++)
        {
            float s = j / (float)Rate, x = (float)r.NextDouble() * 2f - 1f;
            float v1 = h * (y1 + g * (x - y2)), v2 = y2 + g * v1;
            y1 = 2f * v1 - y1; y2 = 2f * v2 - y2;
            d[from + j] += v1 * k * 2.2f * gain * MathF.Exp(-s / len) * Math.Min(1f, j / 40f);
        }
    }
    private static float[] Level(float[] d, float peak)
    {
        float m = 1e-6f;
        foreach (float v in d) m = Math.Max(m, Math.Abs(v));
        for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        return d;
    }
}
