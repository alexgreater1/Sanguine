using System;
using System.Collections.Generic;

namespace CarlFlow;

/// <summary>
/// The sounds of heads caving in and breaking, brains and teeth (0.6.4; owner: "more wet/visceral, a bit gross").
/// Mixed here out of the game's own recordings, read from its loaded clips: its wet ones (organs, stabs, pooling blood)
/// are nearly all hiss above 4 kHz; run at a third to a half of their speed they become thick, sticky squelches. Bone
/// breaks are slowed and muffled, as heard through skin and meat. Nothing of the game's is stored in the mod.
/// Pure managed code, mixed once on another thread; no Unity types, so it can be rendered and measured alone.
/// </summary>
internal sealed class GoreMix
{
    internal const int Rate = 48000;
    internal enum Src { Wet, Stab, Pool, Drop, Bone, Meat, Head, Slice, Count }
    // Crunch: a blow the skull holds. Cave: crushed in. Burst: broken open. Squish: brain slapping on something or pressed out.
    // Pull: something dragged out of meat. Tooth: one tap on a hard floor. Settle: a tooth rattling to rest.
    // Blast: flesh torn away by a shotgun or a grenade, heavy and wet, hardly any bone in it (owner: guns were too "crunchy"). Hit: a bullet into meat.
    internal enum Kind { Crunch, Cave, Burst, Squish, Pull, Tooth, Settle, Blast, Hit, Count }
    internal static readonly int[] Takes = { 4, 4, 4, 5, 3, 8, 4, 6, 5 };

    public readonly List<float[]>[] From = new List<float[]>[(int)Src.Count];
    private Random rnd = new(1);
    private float[] d;

    public GoreMix() { for (int i = 0; i < From.Length; i++) From[i] = new(); }

    // a recording (mono): its loudest 30 ms brought to one level, silence before it cut off
    public void Add(Src s, float[] x, int hz)
    {
        if (x == null || x.Length < 200) return;
        if (hz != Rate)
        {
            var y = new float[(int)((long)x.Length * Rate / hz)];
            for (int i = 0; i < y.Length; i++) y[i] = At(x, i * (double)hz / Rate);
            x = y;
        }
        int w = Rate * 30 / 1000;
        float peak = 0f, best = 1e-9f, sum = 0f;
        foreach (float v in x) peak = Math.Max(peak, Math.Abs(v));
        if (peak < 1e-4f) return;
        for (int i = 0; i < x.Length; i++)
        {
            sum += x[i] * x[i];
            if (i >= w) sum -= x[i - w] * x[i - w];
            best = Math.Max(best, sum);
        }
        int from = 0;
        while (from < x.Length && Math.Abs(x[from]) < peak * 0.02f) from++;
        from = Math.Max(0, from - 40);
        float k = 0.25f / MathF.Sqrt(best / w);
        var o = new float[x.Length - from];
        for (int i = 0; i < o.Length; i++) o[i] = Math.Clamp(x[from + i] * k, -3f, 3f);
        From[(int)s].Add(o);
    }

    public bool Enough => From[(int)Src.Wet].Count + From[(int)Src.Stab].Count > 1 && From[(int)Src.Bone].Count > 0 && From[(int)Src.Meat].Count > 0;

    private float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();

    private static float At(float[] x, double p)
    {
        int i = (int)p;
        if (i < 0 || i + 1 >= x.Length) return 0f;
        float f = (float)(p - i);
        return x[i] * (1f - f) + x[i + 1] * f;
    }

    private float[] Pick(Src s)
    {
        var l = From[(int)s];
        if (l.Count == 0) l = From[(int)(s is Src.Wet or Src.Pool or Src.Drop or Src.Slice ? Src.Stab : s == Src.Head ? Src.Meat : Src.Wet)];
        if (l.Count == 0) l = From[(int)Src.Wet];
        return l[rnd.Next(l.Count)];
    }

    // One layer: a recording at `speed` from second `at`, between hp and lp Hz, for at most `len` s, fading over its last
    // third; back: played backwards (swells and stops dead: a suck); flap > 0: opening and shutting that often a second.
    private void Lay(float[] x, float at, float speed, float gain, float hp, float lp, float len = 9f, bool back = false, float flap = 0f, float skip = 0f, float slurp = 0f)
    {
        int from = (int)(at * Rate), n = (int)Math.Min(Math.Min(len, 8f) * Rate, (x.Length - skip * Rate) / speed) - 2;
        n = Math.Min(n, d.Length - from);
        if (n < 32 || from < 0) return;
        float a = 1f - MathF.Exp(-6.2832f * Math.Min(lp, 20000f) / Rate), b = 1f - MathF.Exp(-6.2832f * hp / Rate);
        float l1 = 0f, l2 = 0f, h1 = 0f, h2 = 0f, ph = F(0f, 6f), wob = F(0f, 6f), tail = n * 0.35f, gate = 1f, r1 = 0f, r2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float v = At(x, skip * Rate + (back ? n - 1 - i : i) * (double)speed);
            l1 += (v - l1) * a; l2 += (l1 - l2) * a;
            h1 += (l2 - h1) * b; float y = l2 - h1;
            h2 += (y - h2) * b; y -= h2;
            if (slurp > 0f)
            {
                // a wet hole opening and closing round it: a narrow band that wanders between a moan and a smack
                float hz = 620f * MathF.Pow(2f, 0.85f * MathF.Sin(i * 0.00052f + wob) + 0.55f * MathF.Sin(i * 0.0013f + wob * 2.3f)), t = 3.1416f * hz / Rate;
                float h = 1f / (1f + t * (t + 0.22f)), v1 = h * (r1 + t * (y - r2)), v2 = r2 + t * v1;
                r1 = 2f * v1 - r1; r2 = 2f * v2 - r2;
                y = y * (1f - 0.5f * slurp) + v1 * 0.5f * slurp;
            }
            if (flap > 0f)
            {
                ph += 6.2832f * flap * (1f + 0.6f * MathF.Sin(i * 0.00031f + wob)) / Rate;
                float open = MathF.Max(0f, 0.5f + 0.5f * MathF.Sin(ph));
                gate += (0.18f + 1.15f * open * open - gate) * 0.02f;
            }
            float env = Math.Min(1f, i / 24f) * (back ? Math.Min(1f, (n - i) / 60f) * MathF.Pow((i + 1f) / n, 1.2f) : Math.Min(1f, (n - i) / tail));
            d[from + i] += y * gain * env * gate;
        }
    }

    // a low knock you feel more than hear
    private void Thump(float at, float hz, float gain, float over)
    {
        double turn = 0;
        int from = (int)(at * Rate), n = Math.Min((int)(over * 6f * Rate), d.Length - from);
        for (int i = 0; i < n; i++)
        {
            float s = i / (float)Rate;
            turn += 6.283185 * hz * (0.55f + 0.8f * MathF.Exp(-s * 30f)) / Rate;
            d[from + i] += gain * (float)Math.Sin(turn) * MathF.Exp(-s / over) * Math.Min(1f, s * 450f);
        }
    }

    // a run of bones giving way inside meat: close together, then fewer, smaller and lower
    private float Bones(float at, int many, float gain, float gapFrom, float gapTo)
    {
        for (int i = 0; i < many; i++)
        {
            float u = i / (float)Math.Max(1, many - 1);
            Lay(Pick(Src.Bone), at, F(0.42f, 0.78f) * (1f - 0.15f * u), gain * (1f - 0.55f * u) * F(0.6f, 1.1f), 140f, F(1500f, 2900f), 0.16f);
            at += (gapFrom + (gapTo - gapFrom) * u) * F(0.5f, 1.5f);
        }
        return at;
    }

    // thick wet meat moving: a slow squelch with a lower one under it, lumpy
    private void Squelch(float at, float gain, float len, float slow = 1f)
    {
        Lay(Pick(Src.Wet), at, F(0.36f, 0.50f) * slow, gain, 170f, F(3000f, 4200f), len, false, F(11f, 19f), 0f, 0.7f);
        Lay(Pick(rnd.Next(2) == 0 ? Src.Stab : Src.Wet), at + F(0f, 0.03f), F(0.24f, 0.33f) * slow, gain * 0.9f, 110f, F(1900f, 2800f), len, false, F(8f, 14f), 0f, 1f);
        // sticky strings of it letting go
        for (int i = 2 + rnd.Next(4); i > 0; i--) Lay(Pick(Src.Drop), at + F(0.03f, 0.9f) * len, F(0.40f, 0.75f), gain * F(0.18f, 0.5f), 300f, 3800f, 0.12f);
    }

    public float[] Make(Kind k, int take)
    {
        rnd = new Random(7121 + (int)k * 977 + take * 131);
        switch (k)
        {
            case Kind.Crunch:
                d = new float[(int)(0.6f * Rate)];
                Lay(Pick(Src.Meat), 0f, F(0.72f, 0.9f), 0.9f, 40f, 5000f, 0.3f);
                Thump(0f, F(74f, 92f), 0.35f, 0.045f);
                Bones(0.004f, 3 + rnd.Next(2), 0.85f, 0.016f, 0.04f);
                Lay(Pick(Src.Stab), 0.004f, F(0.5f, 0.65f), 0.7f, 200f, 6000f, 0.25f);
                Squelch(F(0.03f, 0.05f), 0.75f, F(0.35f, 0.5f));
                return Finish(0.85f, 1.6f, 5000f, 0.20f, 0.14f);
            case Kind.Cave:
                d = new float[(int)(0.95f * Rate)];
                Lay(Pick(Src.Meat), 0f, F(0.5f, 0.62f), 1.0f, 35f, 3800f, 0.45f);
                Thump(0f, F(58f, 70f), 0.5f, 0.07f);
                float end = Bones(0.003f, 8 + rnd.Next(4), 1.0f, 0.012f, 0.042f);
                Lay(Pick(Src.Stab), 0.01f, F(0.40f, 0.5f), 0.9f, 150f, 4500f, 0.4f);
                Squelch(0.035f, 1.0f, F(0.55f, 0.75f));
                Squelch(Math.Min(0.4f, end * F(0.6f, 0.9f)), 0.85f, F(0.5f, 0.65f), 0.85f);
                // blood sucked into the hole, and a last bit of skull settling
                Lay(Pick(Src.Wet), F(0.42f, 0.55f), F(0.5f, 0.62f), 0.65f, 250f, 3200f, F(0.24f, 0.34f), true, F(14f, 22f));
                Lay(Pick(Src.Bone), F(0.45f, 0.75f), F(0.45f, 0.6f), 0.35f, 200f, 1800f, 0.12f);
                Lay(Pick(Src.Pool), 0.3f, F(0.3f, 0.4f), 0.55f, 250f, 3500f, 0.95f, false, F(7f, 12f), F(0.2f, 2.2f));
                return Finish(0.95f, 2.0f, 5000f, 0.32f, 0.20f);
            case Kind.Burst:
                d = new float[(int)(1.0f * Rate)];
                Lay(Pick(Src.Head), 0f, F(0.82f, 0.95f), 0.9f, 60f, 12000f, 0.5f);
                Lay(Pick(Src.Head), 0.006f, F(0.48f, 0.58f), 1.0f, 60f, 5000f, 0.7f);
                Lay(Pick(Src.Meat), 0f, F(0.5f, 0.6f), 0.9f, 35f, 3500f, 0.45f);
                Thump(0f, F(54f, 66f), 0.6f, 0.08f);
                Bones(0.002f, 9 + rnd.Next(4), 1.0f, 0.009f, 0.035f);
                // skin tearing, wet
                Lay(Pick(Src.Slice), F(0.02f, 0.05f), F(0.42f, 0.55f), 0.8f, 250f, 5500f, 0.5f, false, F(24f, 36f));
                Squelch(0.04f, 1.0f, F(0.6f, 0.8f));
                Squelch(F(0.2f, 0.3f), 0.9f, F(0.6f, 0.8f), 0.85f);
                // and what was in it coming down round him
                for (int i = 16 + rnd.Next(8); i > 0; i--)
                {
                    float u = F(0f, 1f), t = 0.18f + 0.65f * u * u;
                    Lay(Pick(Src.Drop), t, F(0.45f, 0.95f), F(0.25f, 0.75f) * (1f - 0.5f * u), 200f, 6500f, 0.22f);
                }
                for (int i = 2 + rnd.Next(2); i > 0; i--) { float t = F(0.25f, 0.6f); Lay(Pick(Src.Stab), t, F(0.45f, 0.65f), 0.5f, 200f, 4000f, 0.3f); Lay(Pick(Src.Meat), t, F(1.0f, 1.4f), 0.22f, 90f, 3000f, 0.15f); }
                return Finish(0.97f, 2.1f, 6500f, 0.28f, 0.17f);
            case Kind.Squish:
                d = new float[(int)(0.45f * Rate)];
                Lay(Pick(Src.Meat), 0f, F(1.0f, 1.4f), 0.35f, 80f, 2600f, 0.12f);
                Lay(Pick(Src.Stab), 0f, F(0.55f, 0.75f), 0.8f, 200f, 6000f, 0.25f);
                Squelch(0.004f, 0.95f, F(0.35f, 0.55f), 1.1f);
                return Finish(0.8f, 1.7f, 4500f, 0.12f, 0.11f);
            case Kind.Pull:
                d = new float[(int)(1.0f * Rate)];
                float go = F(0.24f, 0.32f);
                Lay(Pick(Src.Wet), 0f, F(0.6f, 0.75f), 1.0f, 200f, 3800f, go, true, F(18f, 28f));
                Lay(Pick(Src.Stab), 0.02f, F(0.42f, 0.55f), 0.8f, 130f, 2600f, go - 0.02f, true, F(12f, 18f));
                // out: a pop, and what follows it
                Lay(Pick(Src.Meat), go - 0.01f, F(1.1f, 1.4f), 0.5f, 100f, 3000f, 0.1f);
                Lay(Pick(Src.Stab), go, F(0.55f, 0.7f), 0.8f, 180f, 6000f, 0.3f);
                Squelch(go + 0.02f, 0.7f, F(0.35f, 0.5f));
                return Finish(0.85f, 1.7f, 4500f, 0.42f, 0.16f);
            case Kind.Blast:
                d = new float[(int)(1.1f * Rate)];
                // the punch of it, felt in the stomach
                Thump(0f, F(44f, 52f), 1.0f, 0.10f);
                Thump(0.004f, F(82f, 98f), 0.55f, 0.05f);
                Lay(Pick(Src.Meat), 0f, F(0.40f, 0.50f), 1.3f, 30f, 2400f, 0.6f);
                Lay(Pick(Src.Meat), 0.012f, F(0.62f, 0.78f), 0.8f, 60f, 3600f, 0.3f);
                Lay(Pick(Src.Head), 0.003f, F(0.44f, 0.54f), 0.65f, 60f, 3000f, 0.6f);
                // hide and muscle ripping: long, coarse, wet
                Lay(Pick(Src.Slice), F(0.01f, 0.03f), F(0.30f, 0.40f), 1.1f, 180f, 3400f, F(0.45f, 0.6f), false, F(17f, 26f), 0f, 0.5f);
                Lay(Pick(Src.Stab), 0.02f, F(0.28f, 0.36f), 1.0f, 110f, 2600f, 0.6f, false, F(12f, 18f), 0f, 0.8f);
                // one or two bones, deep in the meat
                for (int i = 1 + rnd.Next(2); i > 0; i--) Lay(Pick(Src.Bone), F(0.008f, 0.06f), F(0.30f, 0.42f), 0.42f, 90f, 1100f, 0.2f);
                Squelch(0.05f, 1.15f, F(0.6f, 0.8f), 0.85f);
                Squelch(F(0.16f, 0.26f), 1.0f, F(0.6f, 0.8f), 0.75f);
                // a gush of blood, then all of it slapping down
                Lay(Pick(Src.Pool), 0.05f, F(0.5f, 0.7f), 0.8f, 250f, 5200f, 0.8f, false, F(13f, 21f), F(0.2f, 1.8f), 0.4f);
                for (int i = 18 + rnd.Next(8); i > 0; i--)
                {
                    float u = F(0f, 1f), t = 0.14f + 0.75f * u * u;
                    Lay(Pick(Src.Drop), t, F(0.35f, 0.8f), F(0.3f, 0.85f) * (1f - 0.5f * u), 160f, 5200f, 0.24f);
                }
                for (int i = 3 + rnd.Next(2); i > 0; i--) { float t = F(0.2f, 0.65f); Lay(Pick(Src.Stab), t, F(0.38f, 0.55f), 0.6f, 150f, 3200f, 0.3f); Lay(Pick(Src.Meat), t, F(0.8f, 1.15f), 0.4f, 60f, 2400f, 0.18f); }
                return Finish(0.98f, 2.4f, 4600f, 0.36f, 0.20f);
            case Kind.Hit:
                d = new float[(int)(0.5f * Rate)];
                Thump(0f, F(70f, 88f), 0.6f, 0.05f);
                Lay(Pick(Src.Meat), 0f, F(0.62f, 0.8f), 1.1f, 45f, 3000f, 0.25f);
                Lay(Pick(Src.Stab), 0.002f, F(0.42f, 0.55f), 0.9f, 130f, 4200f, 0.25f);
                Squelch(0.02f, 0.9f, F(0.28f, 0.42f), 0.95f);
                for (int i = 2 + rnd.Next(3); i > 0; i--) Lay(Pick(Src.Drop), F(0.08f, 0.3f), F(0.45f, 0.8f), F(0.25f, 0.6f), 200f, 5000f, 0.18f);
                return Finish(0.9f, 1.9f, 4300f, 0.16f, 0.11f);
            case Kind.Tooth:
                d = new float[(int)(0.11f * Rate)];
                Tap(0.0005f, 1f, F(0.88f, 1.14f));
                return Finish(0.7f, 0f);
            default:
                // smaller and smaller taps, closer and closer, then it rolls a last bit
                d = new float[(int)(0.55f * Rate)];
                float at = 0.0005f, gap = F(0.058f, 0.085f), g = 1f, tone = F(0.9f, 1.12f);
                for (int i = 0; i < 12 && at < 0.45f; i++)
                {
                    Tap(at, g, tone * F(0.9f, 1.12f));
                    at += gap * F(0.8f, 1.2f);
                    gap = Math.Max(0.011f, gap * F(0.66f, 0.8f));
                    g *= F(0.66f, 0.86f);
                }
                return Finish(0.6f, 0f);
        }
    }

    // A tooth on a hard floor: something very small, hard and dry. All of it is over in some hundredths of a second: the
    // contact itself (the first thousandths of a bone break, sped up), enamel (a handful of high tones that don't belong
    // together, each gone in a few thousandths, so it is a click with a colour and not a note), and a dull answer from the floor.
    private void Tap(float at, float gain, float tone)
    {
        Lay(Pick(Src.Bone), at, F(1.7f, 2.3f) * tone, 0.55f * gain, 1400f, 15000f, 0.014f);
        int from = (int)(at * Rate);
        for (int m = 0; m < 9; m++)
        {
            float hz = F(2300f, 9800f) * tone, over = F(0.0011f, 0.0034f) * MathF.Sqrt(4500f / hz), a = F(0.05f, 0.17f) * gain, ph = F(0f, 6.28f);
            int n = Math.Min((int)(over * 8f * Rate), d.Length - from);
            for (int i = 0; i < n; i++) d[from + i] += a * MathF.Sin(ph + 6.2832f * hz * i / Rate) * MathF.Exp(-i / (over * Rate)) * Math.Min(1f, i / 5f);
        }
        float low = F(620f, 1150f) * tone, l0 = F(0.0016f, 0.0026f);
        int nl = Math.Min((int)(l0 * 7f * Rate), d.Length - from);
        for (int i = 0; i < nl; i++) d[from + i] += 0.2f * gain * (MathF.Sin(6.2832f * low * i / Rate) + 0.8f * MathF.Sin(6.2832f * low * 1.43f * i / Rate + 1f) + 0.7f * F(-1f, 1f)) * MathF.Exp(-i / (l0 * Rate)) * Math.Min(1f, i / 20f);
    }

    // press: the quiet wet details brought up against the first knock, then rounded off; 0 = as it is
    // hold: from that second on it dies away, e times quieter every `over` s (the press brought its end up as loud as its start)
    private float[] Finish(float peak, float press, float lp = 0f, float hold = 99f, float over = 1f)
    {
        if (press > 0f)
        {
            float env = 0f, m0 = 1e-6f;
            foreach (float v in d) m0 = Math.Max(m0, Math.Abs(v));
            float up = 1f - MathF.Exp(-1f / (0.002f * Rate)), down = 1f - MathF.Exp(-1f / (0.06f * Rate));
            for (int i = 0; i < d.Length; i++)
            {
                float v = d[i] / m0, a = Math.Abs(v);
                env += (a - env) * (a > env ? up : down);
                v *= MathF.Pow(Math.Max(env, 0.06f), -0.34f) * 0.6f;
                d[i] = MathF.Tanh(v * press);
            }
            // nothing sharp comes through skin and meat
            float k = 1f - MathF.Exp(-6.2832f * lp / Rate), a1 = 0f, a2 = 0f;
            for (int i = 0; i < d.Length; i++) { a1 += (d[i] - a1) * k; a2 += (a1 - a2) * k; d[i] = a2 + 0.12f * (d[i] - a2); }
        }
        for (int i = (int)(Math.Min(hold, 9f) * Rate); i < d.Length; i++) d[i] *= MathF.Exp(-(i / (float)Rate - hold) / over);
        float m = 1e-6f;
        int tail = Math.Min(d.Length / 4, Rate / 12);
        for (int i = 0; i < d.Length; i++) { d[i] *= Math.Min(1f, (d.Length - 1 - i) / (float)tail); m = Math.Max(m, Math.Abs(d[i])); }
        for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        var o = d;
        d = null;
        return o;
    }
}
