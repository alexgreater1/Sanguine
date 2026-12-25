using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// (168) An arm or a leg pulled off him, not shot off (owner: "if you use ropes and a winch to rip them off, the gore is still the base
/// games there, so we need our own"; the look: his skin comes off with it like a sleeve, the bone pops out of its joint). What came off
/// keeps a long tube of skin past its end and the bare ball of its bone; what stays is stripped down to the muscle a few cm back, a torn lip
/// of skin round where that begins, and the empty socket in the middle. At an elbow or a knee: the two rounded ends of the upper bone, the
/// hollowed top of the lower one; at a wrist or an ankle its small bones. FlowCore.Rip.cs says when.
/// </summary>
internal sealed partial class TornLimb
{
    public float Sleeve;                                     // his skin goes on past the end that far as a tube (m)
    public float Bare;                                       // .. and is gone that far back from the end: muscle (m)
    public int Joint;                                        // 0 the bone broken, 1 a ball, 2 its socket, 3 two rounded ends, 4 the hollows they sat in, 5 small bones

    private V3 jointAt; private float jointR;                // (the middle of the joint in the face, how wide its ball is)
    private void PlaceJoint(V3 bone0)
    {
        jointAt = bone0 - n * Dot(bone0, n);
        jointR = Joint == 5 ? Math.Clamp(R * 0.20f, 0.005f, 0.0085f) : Joint == 1 || Joint == 2 ? Math.Clamp(R * 0.42f, 0.015f, 0.027f) : Math.Clamp(R * 0.36f, 0.011f, 0.023f);
    }
    // how deep the socket goes there, under the meat round it (m)
    private float InSocket(V3 u)
    {
        if (Joint != 2) return 0f;
        var d = u - jointAt;
        d = d - n * Dot(d, n);
        float r = d.magnitude / (jointR * 1.10f);
        return r >= 1f ? 0f : jointR * 0.80f * (1f - r * r) + 0.0025f * Step01(1f, 0.8f, r);
    }

    // a rounded lump of bone: its middle, its three half sizes along a, b, up; the lowest part of it left out
    private void Knob(TornHead.Part m, V3 at, V3 a, V3 b, V3 up, float ra, float rb, float ru, float seed, float light = 1f, float from = 0.02f)
    {
        const int Sides = 30, Rings = 13;
        var id = new int[Sides * Rings];
        for (int i = 0; i < Sides; i++)
        {
            float g = 6.2831853f * i / Sides;
            for (int k = 0; k < Rings; k++)
            {
                float t = 3.1415927f * (0.02f + 0.72f * k / (Rings - 1f)), sn = MathF.Sin(t), cs = MathF.Cos(t);
                var dir = a * (MathF.Cos(g) * sn) + b * (MathF.Sin(g) * sn) + up * cs;
                float un = 1f + 0.05f * (Noise(dir * 1.7f + new V3(seed, 3f, 0f)) - 0.5f);
                var p = at + (a * (MathF.Cos(g) * sn * ra) + b * (MathF.Sin(g) * sn * rb) + up * (cs * ru)) * un;
                id[i * Rings + k] = m.Add(o + p, 9.5f, from + 0.01f * cs, 0f, light * (0.62f + 0.38f * (0.5f + 0.5f * cs)));
            }
        }
        TornHead.Sheet(m, id, Sides, Rings, null, true);
    }

    // the end of an upper arm or a thigh: two rounded heads with a groove between them, one a little smaller, like a worn spool lying across it
    private void Spool(TornHead.Part m, V3 at, V3 a, V3 b, float seed, float small)
    {
        const int Along = 30, Round = 30;
        var id = new int[Along * Round];
        float half = jointR * 1.95f;
        for (int i = 0; i < Along; i++)
        {
            float t = -1f + 2f * i / (Along - 1f), side = t > 0f ? small : 1f;
            // (its groove, a little off the middle; its ends rounded off)
            float end = Math.Clamp((MathF.Abs(t) - 0.58f) / 0.42f, 0f, 1f), g = (t - 0.06f) / 0.24f;
            float r = jointR * (1f + 0.10f * (side - 1f) * 5f * Step01(0f, 0.4f, MathF.Abs(t))) * (1f - 0.30f * MathF.Exp(-g * g)) * MathF.Sqrt(Math.Max(0f, 1f - end * end)) + 0.0002f;
            for (int k = 0; k < Round; k++)
            {
                float u = 6.2831853f * k / Round, cs = MathF.Cos(u), sn = MathF.Sin(u);
                float un = 1f + 0.07f * (Noise(new V3(t * 2.2f + seed, cs * 1.4f, sn * 1.4f)) - 0.5f);
                // (deeper front to back than it is high)
                var p = at + a * (half * t) + (n * (cs * 0.98f) + b * (sn * 1.18f)) * (r * un);
                id[i * Round + k] = m.Add(o + p, 9.5f, 0.012f + 0.010f * cs, 0f, 0.58f + 0.42f * (0.5f + 0.5f * cs) - 0.16f * MathF.Exp(-g * g));
            }
        }
        for (int i = 0; i + 1 < Along; i++)
            for (int k = 0; k < Round; k++)
            {
                int k1 = (k + 1) % Round, p0 = id[i * Round + k], p1 = id[i * Round + k1], q0 = id[(i + 1) * Round + k], q1 = id[(i + 1) * Round + k1];
                // (which way round shows its outside)
                V3 mid = (m.P[p0] + m.P[q1]) * 0.5f, ax0 = o + at + a * Dot(mid - o - at, a);
                bool ok = Dot(Cross(m.P[p1] - m.P[p0], m.P[q0] - m.P[p0]), mid - ax0) > 0f;
                if (ok) { m.T.Add(p0); m.T.Add(p1); m.T.Add(q0); m.T.Add(p1); m.T.Add(q1); m.T.Add(q0); }
                else { m.T.Add(p0); m.T.Add(q0); m.T.Add(p1); m.T.Add(p1); m.T.Add(q0); m.T.Add(q1); }
            }
        for (int i = 0; i < Along; i++) for (int k = 0; k < Round; k++) { int v = id[i * Round + k]; var d = m.P[v] - (o + at); float al = Dot(d, a); m.N[v] = Unit(d - a * (al * (MathF.Abs(al) > half * 0.62f ? 0.30f : 0.92f))); }
    }

    // the bone's end out of its joint, or the joint without it
    private void JointEnds(TornHead.Part m, float seed, Random rnd, List<SkullHollow.Plane> gone)
    {
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        V3 ax = Unit(MathF.Abs(Dot(jointAt, jointAt)) > 1e-8f ? jointAt : e1), bx = Cross(n, ax);
        float s2 = seed * 53f + 11f;
        var rag = new List<(V3 At, V3 Way)>();
        if (Joint == 1)
        {
            // the ball on its neck, a little aslant; what held it round its joint torn off short all round the neck
            var lean = Unit(n + ax * F(-0.45f, 0.45f) + bx * F(-0.45f, 0.45f));
            float neck = jointR * 0.62f, tall = 0.016f + jointR * 0.55f;
            const int Sides = 28, Up = 7;
            var id = new int[Sides * Up];
            V3 l1 = Unit(Cross(lean, MathF.Abs(lean.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f))), l2 = Cross(lean, l1);
            for (int i = 0; i < Sides; i++)
            {
                float g = 6.2831853f * i / Sides;
                for (int k = 0; k < Up; k++)
                {
                    float f = k / (Up - 1f), r = neck * (1.35f - 0.42f * MathF.Sin(3.1415927f * Math.Min(1f, f * 0.95f + 0.05f)) - 0.05f * f) * (1f + 0.08f * (Noise(new V3(MathF.Cos(g) * 2f + s2, MathF.Sin(g) * 2f, f * 2f)) - 0.5f));
                    id[i * Up + k] = m.Add(o + jointAt - n * 0.004f + lean * (tall * f) + (l1 * MathF.Cos(g) + l2 * MathF.Sin(g)) * r, 2f, 0.004f + 0.010f * f, 0f, 0.55f + 0.35f * f);
                }
                if (i % 2 == 0) rag.Add((jointAt + lean * (tall * F(0.15f, 0.5f)) + (l1 * MathF.Cos(g) + l2 * MathF.Sin(g)) * (neck * 1.05f), Unit((l1 * MathF.Cos(g) + l2 * MathF.Sin(g)) * F(0.5f, 1f) + lean * F(-0.2f, 0.9f))));
            }
            TornHead.Sheet(m, id, Sides, Up, gone, true);
            Knob(m, jointAt - n * 0.004f + lean * (tall + jointR * 0.62f), l1, l2, lean, jointR, jointR, jointR * 0.96f, s2);
        }
        else if (Joint == 2)
        {
            // the cup: a pale rim standing a little out of the meat, smooth down into the dark, blood at its bottom
            const int Sides = 40, In = 12;
            var id = new int[Sides * In];
            float deep = jointR * 0.80f, r0 = jointR * 1.10f;
            for (int i = 0; i < Sides; i++)
            {
                float g = 6.2831853f * i / Sides, un = 1f + 0.10f * (Noise(new V3(MathF.Cos(g) * 1.6f + s2, MathF.Sin(g) * 1.6f, 4f)) - 0.5f), lipH = 0.0105f + 0.0035f * (Noise(new V3(MathF.Cos(g) * 3f, MathF.Sin(g) * 3f + s2, 9f)) - 0.5f);
                var d = ax * MathF.Cos(g) + bx * MathF.Sin(g);
                for (int k = 0; k < In; k++)
                {
                    // (its outside up out of the meat, over the rim, down in)
                    float r, h, edge = 0.012f, sky = 1f;
                    if (k == 0) { r = r0 * 1.34f; h = -0.003f; edge = 0.002f; sky = 0.6f; }
                    else if (k == 1) { r = r0 * 1.22f; h = lipH * 0.75f; edge = 0.004f; sky = 0.85f; }
                    else if (k == 2) { r = r0 * 1.06f; h = lipH; }
                    else { float f = (k - 3) / (In - 4f); r = r0 * (0.98f - 0.96f * f); float q = r / r0; h = lipH * 0.55f - deep * MathF.Sqrt(Math.Max(0f, 1f - q * q)); sky = 1f - 0.62f * Step01(0.1f, 0.9f, f); }
                    id[i * In + k] = m.Add(o + jointAt + d * (r * un) + n * h, k == 0 ? 2f : 9.5f, edge, 0f, sky);
                }
                if (i % 3 == 0) rag.Add((jointAt + d * (r0 * 1.24f * un) + n * (lipH * 0.4f), Unit(d * F(-0.3f, 0.8f) + n * F(0.5f, 1f))));
            }
            TornHead.Sheet(m, id, Sides, In, gone, true);
            // (the bit of ligament torn out of its bottom)
            rag.Add((jointAt - n * (deep * 0.8f), Unit(n + ax * 0.3f)));
        }
        else if (Joint == 3 || Joint == 4)
        {
            float half = jointR * 1.02f, stand = 0.008f + jointR * 0.35f;
            for (int q = -1; q <= 1; q += 2)
            {
                float k = q < 0 ? 1f : F(0.82f, 0.95f);
                var c = jointAt * 0.5f + ax * (half * q);
                if (Joint == 3) { if (q < 0) Spool(m, jointAt * 0.5f + n * (stand - jointR * 0.42f), ax, bx, s2, F(0.82f, 0.94f)); }
                else
                {
                    // a flat top with a shallow hollow in it
                    const int Sides = 28, In = 9;
                    var id = new int[Sides * In];
                    for (int i = 0; i < Sides; i++)
                    {
                        float g = 6.2831853f * i / Sides, un = 1f + 0.12f * (Noise(new V3(MathF.Cos(g) * 1.8f + s2, MathF.Sin(g) * 1.8f + q, 2f)) - 0.5f);
                        var d = ax * (MathF.Cos(g) * jointR * 1.04f * k) + bx * (MathF.Sin(g) * jointR * 1.22f * k);
                        for (int z = 0; z < In; z++)
                        {
                            float r, h, edge = 0.012f, sky = 1f;
                            if (z == 0) { r = 0.86f; h = -0.004f; edge = 0.003f; sky = 0.55f; }
                            else if (z == 1) { r = 1.02f; h = stand * 0.75f; edge = 0.006f; sky = 0.85f; }
                            else if (z == 2) { r = 0.97f; h = stand; }
                            else { float f = (z - 3) / (In - 4f); r = 0.86f * (1f - f) + 0.01f; h = stand - jointR * 0.24f * (1f - r * r); sky = 1f - 0.25f * f; }
                            id[i * In + z] = m.Add(o + c + d * (r * un) + n * h, z == 0 ? 2f : 9.5f, edge, 0f, sky);
                        }
                    }
                    TornHead.Sheet(m, id, Sides, In, gone, true);
                }
                for (int i = 0; i < 5; i++) { float g = F(0f, 6.283f); var d = ax * MathF.Cos(g) + bx * MathF.Sin(g); rag.Add((c + d * (jointR * 1.1f) + n * 0.002f, Unit(d * F(0.2f, 1f) + n * F(0.3f, 1f)))); }
            }
        }
        else if (Joint == 5)
        {
            // (its small bones, along the way it is widest)
            float best = 0f, bestA = 0f;
            for (int k = 0; k < 24; k++) { float ak = 6.2831853f * k / 24f, sk = Skin(ak, 0f, out _); if (sk > best) { best = sk; bestA = ak; } }
            V3 wide = Dir(bestA), thin = Cross(n, wide);
            int many = 3 + rnd.Next(2);
            for (int q = 0; q < many; q++)
            {
                float f = -1f + 2f * q / (many - 1f);
                var c = wide * (best * 0.52f * f) + thin * (jointR * F(-0.5f, 0.5f));
                Knob(m, c + n * F(0f, 0.004f), wide, thin, n, jointR * F(0.85f, 1.15f), jointR * F(0.85f, 1.2f), jointR * F(0.8f, 1.1f), s2 + q);
                rag.Add((c + thin * jointR, Unit(thin + n)));
                rag.Add((c - thin * jointR, Unit(thin * -1f + n)));
            }
        }
        // ---- what held the joint together: pale bands torn off short, frayed
        foreach (var (at, way0) in rag)
        {
            const int Rings = 6, Sides = 5;
            float len = F(0.006f, 0.019f), r0 = F(0.0011f, 0.0026f);
            var ring = new int[Rings * Sides];
            V3 p = o + at, way = way0;
            var bend = Any(F);
            for (int k = 0; k < Rings; k++)
            {
                float s = k / (Rings - 1f), r = r0 * (1.25f - 0.95f * s);
                var a = Unit(Cross(way, MathF.Abs(way.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
                var b = Cross(way, a);
                for (int c = 0; c < Sides; c++) { float g = 6.2831853f * c / Sides; ring[c * Rings + k] = m.Add(p + a * (MathF.Cos(g) * r * 1.6f) + b * (MathF.Sin(g) * r * 0.55f), 5f, s * len, 0.25f * s, 1f); }
                p += way * (len / (Rings - 1f));
                way = Unit(way + bend * 0.16f + Any(F) * 0.14f);
            }
            TornHead.Sheet(m, ring, Sides, Rings, null, true);
        }
    }

    // His skin stripped off what stays: muscle in long bundles from the end back to where it still holds, there a torn lip of it curling up.
    private float BareAt(float az, float s1)
    {
        float Loop(float f, float s) => Noise(new V3(MathF.Cos(az) * f + s, MathF.Sin(az) * f + s * 1.7f, s * 0.37f));
        return Bare * (0.42f + 0.75f * Loop(1.6f, s1 + 40f)) + 0.007f * (Loop(7f, s1 + 50f) - 0.5f) + 0.003f * (Loop(21f, s1 + 60f) - 0.5f);
    }
    private void StrippedBack(TornHead.Part m, float s1, List<SkullHollow.Plane> gone)
    {
        const int Round = 200, Rows = 14, Lip = 8, Over = 4;
        var meat = new int[Round * (Rows + Over)]; var lip = new int[Round * Lip]; var under = new int[Round * 4];
        V3 At(float a, float h, out V3 nn) => Dir(a) * Skin(a, h, out nn) + n * h;
        for (int i = 0; i < Round; i++)
        {
            float az = 6.2831853f * i / Round, back = Math.Clamp(BareAt(az, s1), 0.006f, 0.048f), wide = Skin(az, 0f, out _);
            for (int k = 0; k < Rows; k++)
            {
                float f = k / (Rows - 1f), h = -back * (1f - f);
                var p = At(az, h, out V3 nn);
                // (bundles of muscle along the limb, each a little proud of the grooves between them; twisted a little round it)
                // (whole muscles, some ten of them round it, with grooves between; the fibres of each on them)
                float turn = az + h * 7f, big = Noise(new V3(MathF.Cos(turn) * 1.55f + s1, MathF.Sin(turn) * 1.55f + s1 * 0.7f, h * 9f + 3f)), groove = 1f - Step01(0f, 0.10f, MathF.Abs(big - 0.5f));
                float fine = Noise(new V3(MathF.Cos(turn) * 9f + s1, MathF.Sin(turn) * 9f, h * 30f + 17f)), size = Math.Clamp(wide / 0.045f, 0.6f, 1.5f), full = Step01(0f, 0.22f, f);
                float up = 0.0008f + size * full * (0.0042f * Step01(0.25f, 0.75f, big) + 0.0014f * MathF.Sin(3.1416f * f) - 0.0034f * groove) + 0.0011f * fine;
                if (k == 0) up = -0.0012f;
                float sky = (0.60f + 0.40f * Step01(0.2f, 0.6f, fine)) * (1f - 0.50f * groove * full);
                meat[i * (Rows + Over) + k] = m.Add(o + p + nn * up, 9f, az * wide, 0f, sky);
                if (k < Rows - 1) continue;
                // (over the edge of his skin where the game cut it, in to the torn meat: a pale ring of it showed)
                // (each muscle torn off at its own height, rounded over)
                float tall1 = size * (0.0010f + 0.0085f * Step01(0.30f, 0.80f, big) * (0.55f + 0.9f * fine)) * (1f - 0.8f * groove);
                for (int e = 0; e < Over; e++)
                {
                    float t = (e + 1f) / Over, inn = e == Over - 1 ? -0.0075f * size : up * (1f - t) - 0.0045f * size * t * t, ht = e == Over - 1 ? 0.0010f : tall1 * MathF.Sin(1.9f * t) + 0.0012f * t;
                    meat[i * (Rows + Over) + Rows + e] = m.Add(o + p + nn * inn + n * ht, e < 2 ? 9f : 1f, e < 2 ? az * wide : 0.012f, 0f, sky * (1f - 0.12f * e));
                }
            }
            // his skin's torn edge: up off the muscle and rolled back over itself, longer in places
            float curl = Noise(new V3(MathF.Cos(az) * 4f + s1, MathF.Sin(az) * 4f, 21f)), tall = 0.0035f + 0.0075f * curl * curl;
            var axis = Unit(Cross(n, Dir(az)));
            V3 at = default, way = n;
            V3 bn = default;
            for (int k = 0; k < Lip; k++)
            {
                if (k < 3)
                {
                    // (on his skin still: from a cm back, just over it)
                    float h = -back - 0.010f + 0.0045f * k;
                    at = At(az, h, out bn) + bn * (0.0004f + 0.0003f * k);
                    int v = lip[i * Lip + k] = m.Add(o + at, 0f, 0.03f - 0.006f * k, 0f, 1f);
                    m.N[v] = bn; m.H[v] = 0.0005f * k; m.Sk[v] = Map(az, h);
                }
                else
                {
                    float f = (k - 2) / (Lip - 3f);
                    way = Unit(n * MathF.Cos(f * 2.7f) + bn * MathF.Sin(f * 2.7f) * 1f);
                    at += way * (tall / (Lip - 3f));
                    int v = lip[i * Lip + k] = m.Add(o + at, 0f, tall * (1f - f), 0.12f * f, 1f);
                    m.N[v] = Unit(bn * MathF.Cos(f * 2.7f) - n * MathF.Sin(f * 2.7f)); m.H[v] = 0.004f + tall * f; m.Sk[v] = Map(az, -back);
                }
            }
            // (and its raw side, down to the muscle)
            V3 tip = at, root = At(az, -back + 0.0022f, out V3 rn);
            under[i * 4] = m.Add(o + tip, 1f, 0f, 0.12f, 1f);
            under[i * 4 + 1] = m.Add(o + tip + (root - tip) * 0.25f + rn * 0.0006f, 1f, 0.0012f, 0.08f, 0.9f);
            under[i * 4 + 2] = m.Add(o + tip + (root - tip) * 0.65f + rn * 0.0008f, 1f, 0.0022f, 0.03f, 0.7f);
            under[i * 4 + 3] = m.Add(o + root - rn * 0.0006f, 1f, 0.004f, 0f, 0.5f);
            if (i % 9 == 0) m.Tips.Add(o + tip);
        }
        TornHead.Sheet(m, meat, Round, Rows + Over, gone, true);
        TornHead.Sheet(m, lip, Round, Lip, gone, false);
        TornHead.Sheet(m, under, Round, 4, gone, true);
    }
}
}