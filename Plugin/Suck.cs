using System;

namespace CarlFlow;

/// <summary>
/// (96) A sucking chest wound's sounds, made here as Gurgle's are (the game has none). A breath in: air drawn in through
/// a hole in his chest, a wet hiss with the torn edges fluttering, a thin whistle that comes and goes where they close
/// in, and the crackle of blood pulled in with it. A breath out: the air pushed back out through the blood standing in
/// the hole: soft round bubbles one after the other, wet sputters, the fizz of froth. No voice (it isn't his throat) and
/// no ringing, climbing notes (in Gurgle's first try those were water). No Unity types, so it can be tested alone.
/// </summary>
internal static class Suck
{
    public const int Rate = 24000, Ins = 4, Outs = 4;

    // two-pole resonance, level at its peak about 1 (as Gurgle's)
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

    // which: 0..3 a breath in, 4..7 a breath out
    public static float[] Make(int which)
    {
        var rnd = new Random(7717 + which * 389);
        float R() => (float)rnd.NextDouble();
        bool draw = which < Ins;
        float len = draw ? 0.55f + 0.35f * R() : 0.65f + 0.45f * R();
        int n = (int)(len * Rate);
        var o = new float[n];

        // how hard the air goes: it swells, catches once or twice, and gives out
        float c1 = 0.22f + 0.3f * R(), c2 = 0.58f + 0.25f * R();
        float Pull(float u)
        {
            u = Math.Clamp(u, 0f, 1f);
            float p = MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(u, draw ? 0.55f : 0.75f)), draw ? 0.6f : 0.85f);
            p *= 1f - 0.45f * MathF.Exp(-(u - c1) * (u - c1) / 0.002f) - 0.3f * MathF.Exp(-(u - c2) * (u - c2) / 0.0015f);
            return MathF.Max(p, 0f);
        }

        var ev = new float[n];
        if (draw)
        {
            // blood drawn in with the air: wet clicks and crackle, most while it pulls hardest (97: more of them and lower: the
            // owner found it should sound wetter; the hiss and whistle over them read as air, not a wound)
            int ticks = (int)(len * (130f + 110f * R()));
            for (int k = 0; k < ticks; k++)
            {
                float u = R();
                if (R() > 0.25f + 0.75f * Pull(u)) continue;
                int s = (int)(u * n);
                float f = 650f + 1700f * R() * R(), d = f * (0.45f + 0.35f * R()), v = 0.12f + 0.32f * R() * R();
                int l = (int)(Rate * 4f / d);
                double ph = R() * 6.283;
                for (int i = 0; i < l && s + i < n; i++)
                {
                    float t = i / (float)Rate;
                    ph += 2.0 * Math.PI * f / Rate;
                    ev[s + i] += v * MathF.Exp(-d * t) * (float)Math.Sin(ph);
                }
            }
            // now and then a bubble of it sucked down: a short low gulp, the pitch falling a little
            int gulps = 2 + (int)(3.6f * R());
            for (int k = 0; k < gulps; k++)
            {
                int s = (int)((0.1f + 0.75f * R()) * n);
                float f = 170f + 230f * R(), d = f * (0.8f + 0.5f * R()), v = 0.35f + 0.35f * R();
                int l = (int)(Rate * 4f / d);
                double ph = 0;
                for (int i = 0; i < l && s + i < n; i++)
                {
                    float t = i / (float)Rate;
                    ph += 2.0 * Math.PI * f * (1f - 0.18f * MathF.Min(1f, t * d * 0.3f)) / Rate;
                    ev[s + i] += v * MathF.Min(1f, t / 0.0015f) * MathF.Exp(-d * t) * (float)Math.Sin(ph);
                }
            }
        }
        else
        {
            // the air pushed out through the blood: round bubbles, short and soft, the pitch bending up only a little and
            // gone in two or three swings; between them wet sputters
            float at = 0.02f;
            while (at < len)
            {
                float push = Pull(at / len);
                float gap = (0.024f + 0.05f * R() * R()) / (0.6f + 0.6f * push);
                int s0 = (int)(at * Rate);
                float bf = 150f + 330f * R() * R(), bd = bf * (0.85f + 0.45f * R()), bv = (0.45f + 0.55f * R()) * (0.25f + push);
                int bl = (int)(Rate * 5f / bd);
                double bp = 0;
                for (int i = 0; i < bl && s0 + i < n; i++)
                {
                    float t = i / (float)Rate;
                    bp += 2.0 * Math.PI * bf * (1f + 0.22f * MathF.Min(1f, t * bd * 0.35f)) / Rate;
                    ev[s0 + i] += bv * MathF.Min(1f, t / 0.0016f) * MathF.Exp(-bd * t) * (float)Math.Sin(bp);
                }
                if (R() < 0.3f + 0.4f * push)
                {
                    int s = s0 + (int)(gap * R() * Rate), l = Math.Max(2, (int)((0.006f + 0.018f * R()) * Rate));
                    float v = (0.25f + 0.4f * R()) * push;
                    for (int i = 0; i < l && s + i < n; i++) ev[s + i] += v * MathF.Sin(MathF.PI * i / l) * (2f * R() - 1f) * 0.6f;
                }
                at += gap;
            }
            // the froth: fine and quiet popping all through it
            int fizz = (int)(len * (120f + 160f * R()));
            for (int k = 0; k < fizz; k++)
            {
                float u = R();
                int s = (int)(u * n), l = Math.Max(2, (int)((0.0003f + 0.0006f * R()) * Rate));
                float v = (0.04f + 0.10f * R()) * (0.3f + Pull(u));
                for (int i = 0; i < l && s + i < n; i++) ev[s + i] += v * (2f * R() - 1f);
            }
        }

        // the air itself: noise through the hole (a wet hiss going in, a softer rush coming out), the edges flapping
        // (97: owner, "the sounds could use a little work": the steady 3.3 kHz hiss and the thin whistle were an air hose. Now the air
        // is lower and softer under the wet sounds, and the torn edges flap unevenly (a wandering beat, not a steady buzz))
        Room lo = new(), hi = new();
        lo.Set(draw ? 620f : 430f, draw ? 520f : 340f);
        hi.Set(draw ? 1900f : 1500f, draw ? 1300f : 900f);
        float flut = 14f + 16f * R();
        float n1 = 0f, flutPh = 0f, top = 1e-6f, hp = 0f, hx = 0f, wander = 0f, wanderT = 0f;
        int wNext = 0;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n, p = Pull(u), w = 2f * R() - 1f;
            n1 += (w - n1) * 0.40f;
            if (i >= wNext) { wNext = i + (int)((0.03f + 0.08f * R()) * Rate); wanderT = R(); }
            wander += (wanderT - wander) * 0.002f;
            flutPh += flut * (0.6f + 0.9f * wander) / Rate;
            if (flutPh >= 1f) flutPh -= 1f;
            float flap = MathF.Sin(6.2831853f * flutPh);
            float flutter = 1f + (draw ? 0.70f : 0.45f) * flap * MathF.Abs(flap) * (0.5f + wander);
            float src = (draw ? 0.35f * w + 0.65f * n1 : n1) * p * MathF.Max(flutter, 0.1f);
            float s = (draw ? 0.55f : 0.40f) * lo.Run(src) + (draw ? 0.22f : 0.10f) * hi.Run(src) + 0.03f * src;
            s += ev[i] * 1.2f;
            // (no rumble under 70 Hz)
            hp = 0.985f * (hp + s - hx); hx = s;
            float edge = MathF.Min(1f, MathF.Min(i / (0.008f * Rate), (n - 1 - i) / (0.06f * Rate)));
            o[i] = hp * edge;
            top = MathF.Max(top, MathF.Abs(o[i]));
        }
        for (int i = 0; i < n; i++) o[i] = MathF.Tanh(o[i] / top * 1.3f) * 0.75f;
        return o;
    }
}
