using System;

namespace CarlFlow;

/// <summary>
/// (127) Blood boiling in a fire, made here (the game has no such sound): a hiss with a dense crackle of tiny bursts over it
/// (thousands of little steam pockets) and now and then a bigger wet pop (a bubble bursting). Every clip ~1.5-1.9 s, faded at
/// both ends. No Unity types, so it can be tested alone.
/// </summary>
internal static class Sizzle
{
    public const int Rate = 24000, Count = 4;

    public static float[] Make(int which)
    {
        var rnd = new Random(9013 + which * 211);
        float R() => (float)rnd.NextDouble();
        float len = 1.5f + 0.4f * R();
        int n = (int)(len * Rate);
        var o = new float[n];

        // the hiss: noise with its lows taken off, swelling and dipping unevenly
        float prev = 0f, slow = 0.5f, slowTo = 0.5f;
        for (int i = 0; i < n; i++)
        {
            if (i % 600 == 0) slowTo = 0.35f + 0.65f * R();
            slow += (slowTo - slow) * 0.002f;
            float x = R() * 2f - 1f;
            o[i] += (x - prev) * 0.5f * 0.10f * slow;
            prev = x;
        }

        // the crackle: tiny bursts, a few hundred a second, high and short
        void Ring(float at, float hz, float decay, float amp)
        {
            int from = (int)(at * Rate), most = (int)(decay * 6f * Rate);
            float w = 2f * MathF.PI * hz / Rate, ph = R() * 6.283f;
            for (int k = 0; k < most && from + k < n; k++)
                o[from + k] += amp * MathF.Exp(-k / (decay * Rate)) * MathF.Sin(ph + w * k);
        }
        float t = 0f;
        while (t < len)
        {
            t += -MathF.Log(1f - R() * 0.999f) / 380f;
            float big = R();
            Ring(t, 2500f + 4500f * R(), 0.0004f + 0.0011f * R(), (0.05f + 0.25f * big * big) * (R() < 0.5f ? 1f : -1f));
        }
        // a bubble bursting now and then: lower, wetter
        t = 0.05f;
        while (t < len)
        {
            t += -MathF.Log(1f - R() * 0.999f) / 11f;
            Ring(t, 900f + 1300f * R(), 0.004f + 0.005f * R(), 0.16f + 0.18f * R());
        }

        float most2 = 1e-4f;
        for (int i = 0; i < n; i++) most2 = MathF.Max(most2, MathF.Abs(o[i]));
        int fade = (int)(0.12f * Rate);
        for (int i = 0; i < n; i++)
        {
            float e = MathF.Min(1f, MathF.Min(i, n - 1 - i) / (float)fade);
            o[i] = o[i] / most2 * 0.8f * e;
        }
        return o;
    }
}
