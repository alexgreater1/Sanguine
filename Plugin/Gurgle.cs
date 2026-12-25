using System;

namespace CarlFlow;

/// <summary>
/// The sounds of breath forced through a throat full of blood, made here (0.6.4; the game has none, and its blood
/// spurt slowed down was a hiss under pressure: owner). The first one was bubbles ringing like drips, each climbing
/// in pitch: water. Blood is thick and a throat is soft: what is heard is the breath itself, and a low strained
/// voice under it, chopped up by slack, sticky bubbles that flap open and shut, every one another size and a dull
/// wet smack instead of a note. No Unity types, so it can be tested alone.
/// </summary>
internal static class Gurgle
{
    public const int Rate = 24000, Breaths = 6, Coughs = 3;

    // two-pole resonance (a room of the throat or mouth), level at its peak about 1
    private struct Room
    {
        private float c, q, g, a, b;
        public void Set(float hz, float wide)
        {
            q = MathF.Exp(-MathF.PI * wide / Rate);
            c = 2f * q * MathF.Cos(2f * MathF.PI * hz / Rate);
            g = (1f - q) * MathF.Sqrt(1f + q * q - 2f * q * MathF.Cos(4f * MathF.PI * hz / Rate));
        }
        public float Run(float x) { float y = g * x + c * a - q * q * b; b = a; a = y; return y; }
    }

    // which: 0..5 a breath out, 6..8 a splutter
    public static float[] Make(int which)
    {
        var rnd = new Random(4211 + which * 173);
        float R() => (float)rnd.NextDouble();
        bool cough = which >= Breaths;
        float len = cough ? 0.5f + 0.2f * R() : 1.0f + 0.55f * R();
        int n = (int)(len * Rate);

        // how hard he pushes: a breath swells, catches now and then, and gives out; a splutter bursts and dies away
        float[] catchAt = { 0.2f + 0.25f * R(), 0.55f + 0.25f * R() };
        float Push(float u)
        {
            if (cough) return MathF.Min(1f, u * 30f) * (MathF.Exp(-u * 4.2f) + 0.35f * MathF.Exp(-MathF.Abs(u - 0.45f) * 14f));
            float p = MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(MathF.Min(u, 1f), 0.7f)), 0.8f);
            foreach (float c in catchAt) p *= 1f - 0.75f * MathF.Exp(-(u - c) * (u - c) / 0.0011f);
            return p;
        }

        // the flaps: the way through shuts and is blown open again 14 to 34 times a second, never evenly
        var open = new float[n];
        var smack = new float[n];
        var blob = new float[n];
        float at = 0.01f;
        while (at < len)
        {
            float push = Push(at / len);
            float gap = (0.029f + 0.042f * R() * R()) / (0.75f + 0.5f * push) * (R() < 0.12f ? 2.1f : 1f);
            if (cough) gap *= 0.62f;
            float hard = 0.35f + 0.65f * R(), rise = 0.0016f + 0.0035f * R(), fall = gap * (0.28f + 0.35f * R());
            int from = (int)(at * Rate), most = (int)(gap * 1.5f * Rate);
            for (int i = 0; i < most && from + i < n; i++)
            {
                float t = i / (float)Rate, e = t < rise ? t / rise : MathF.Exp(-(t - rise) / fall);
                open[from + i] = MathF.Max(open[from + i], hard * e);
            }
            // it comes unstuck: a dull knock, lower for a bigger one, sinking, gone within three or four swings
            float f = 95f + 150f * R(), damp = f * (1.5f + 0.9f * R());
            double ph = 0;
            int long_ = (int)(Rate * 5f / damp);
            for (int i = 0; i < long_ && from + i < n; i++)
            {
                float t = i / (float)Rate;
                ph += 2.0 * Math.PI * f * (1f - 0.25f * MathF.Min(1f, t * damp * 0.3f)) / Rate;
                smack[from + i] += hard * push * MathF.Min(1f, t / 0.0012f) * MathF.Exp(-damp * t) * (float)Math.Sin(ph);
            }
            // thick bubbles swelling and popping in between: short and round, the pitch bending up only a little
            // and dying within a few swings (longer, or climbing further, they are drips in water again)
            int pops = (int)(0.7f + 2.1f * R() * (0.4f + push));
            for (int k = 0; k < pops; k++)
            {
                int s = from + (int)(gap * (0.15f + 0.85f * R()) * Rate);
                float bf = 190f + 330f * R() * R(), bd = bf * (0.62f + 0.4f * R()), bv = (0.35f + 0.5f * R()) * push;
                double bp = 0;
                int bl = (int)(Rate * 5f / bd);
                for (int i = 0; i < bl && s + i < n; i++)
                {
                    float t = i / (float)Rate;
                    bp += 2.0 * Math.PI * bf * (1f + 0.22f * MathF.Min(1f, t * bd * 0.35f)) / Rate;
                    smack[s + i] += bv * MathF.Min(1f, t / 0.0018f) * MathF.Exp(-bd * t) * (float)Math.Sin(bp);
                }
            }
            // round bubbles pushed up through it: short and soft, gone in two or three swings, rising only a little as
            // they thin out (ringing on and climbing, they were drips in water)
            int blobs = 1 + (int)(2.4f * R() * (0.4f + push));
            for (int k = 0; k < blobs; k++)
            {
                float bf = 210f + 430f * R() * R(), bd = bf * (0.5f + 0.35f * R()), bv = (0.45f + 0.5f * R()) * push;
                int s = from + (int)(gap * (k + 0.6f * R()) / blobs * Rate), l = (int)(Rate * 5f / bd);
                double bp = 0;
                for (int i = 0; i < l && s + i < n; i++)
                {
                    float t = i / (float)Rate;
                    bp += 2.0 * Math.PI * bf * (1f + 0.22f * MathF.Min(1f, t * bd * 0.35f)) / Rate;
                    blob[s + i] += bv * MathF.Min(1f, t / 0.0015f) * MathF.Exp(-bd * t) * (float)Math.Sin(bp);
                }
            }
            // and the small sticky strings of it snapping
            int bits = (int)(3.2f * R() * push + 0.4f);
            for (int k = 0; k < bits; k++)
            {
                int s = from + (int)(gap * R() * Rate), l = (int)((0.0012f + 0.0028f * R()) * Rate);
                float v = 0.10f + 0.22f * R() * R();
                for (int i = 0; i < l && s + i < n; i++) open[s + i] += v * (1f - i / (float)l);
            }
            at += gap;
        }

        // the breath (dull noise) and the voice (a low, unsteady buzz), both only where it is open
        var o = new float[n];
        Room low = new(), mid = new(), high = new();
        low.Set(cough ? 520f : 430f, 150f); mid.Set(cough ? 1150f : 980f, 260f); high.Set(2350f, 520f);
        float n1 = 0f, n2 = 0f, drift = 0f, pitch = (cough ? 112f : 82f) + 16f * R(), phase = 0f, buzz = 0f, top = 1e-6f, hp = 0f, hx = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n, push = Push(u), w = 2f * R() - 1f;
            n1 += (w - n1) * 0.42f;
            n2 += (n1 - n2) * 0.42f;
            drift += (w * 3.2f - drift) * 0.004f;
            phase += pitch * (1f + 0.9f * drift + 0.12f * push - 0.18f * u) / Rate;
            if (phase >= 1f) phase -= 1f;
            // (the voice box: opens slowly, shuts fast)
            float v = phase < 0.62f ? MathF.Sin(MathF.PI * phase / 0.62f) : -0.55f * MathF.Exp(-(phase - 0.62f) * 11f);
            buzz += (v - buzz) * 0.3f;
            float gate = 0.05f + open[i];
            float src = (n2 * (cough ? 2.4f : 1.7f) + buzz * (cough ? 0.35f : 0.42f)) * gate * push;
            float s = 1.0f * low.Run(src) + 0.62f * mid.Run(src) + 0.20f * high.Run(src) + 0.10f * src + 0.46f * smack[i] + 0.5f * blob[i];
            // (no rumble under 70 Hz)
            hp = 0.982f * (hp + s - hx); hx = s;
            float edge = MathF.Min(1f, MathF.Min(i / (0.006f * Rate), (n - 1 - i) / (0.05f * Rate)));
            o[i] = hp * edge;
            top = MathF.Max(top, MathF.Abs(o[i]));
        }
        for (int i = 0; i < n; i++) o[i] = MathF.Tanh(o[i] / top * 1.9f) * 0.9f;
        return o;
    }
}