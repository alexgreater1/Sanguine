using System;
using System.Collections.Generic;

namespace CarlFlow
{
    internal delegate bool BodyNear(V3 p, float within, out V3 at, out V3 n);

    /// <summary>
    /// (175) The outside of somebody as a few columns, one a bone: how far his skin is from the column's line, by height and way round. For his
    /// intestines to lie on. (His colliders stick out past his skin, so that a wound's mouth lies inside them: a ray from in there
    /// meets nothing and they sank into him.) No Unity types: the benches run a copy.
    /// </summary>
    internal sealed class BodyShape
    {
        internal const int Ways = 16;
        internal sealed class Column
        {
            public int Bone;
            public V3 O, X, Y, Z;                            // a point of its line, two ways across it and the way along it (in the bone's space)
            public float Y0, Dy; public int Rows;
            public float[] R;                                // Rows x Ways (0: no skin there)
        }
        internal readonly List<Column> Columns = new();

        // a column out of a function of height and angle (the benches)
        internal static Column Round(V3 o, V3 along, V3 x, float y0, float y1, int rows, Func<float, float, float> r)
        {
            var c = new Column { O = o, Y = along.normalized, Y0 = y0, Rows = rows, Dy = (y1 - y0) / (rows - 1), R = new float[rows * Ways] };
            c.X = (x - c.Y * V3.Dot(x, c.Y)).normalized; c.Z = V3.Cross(c.X, c.Y);
            for (int j = 0; j < rows; j++) for (int i = 0; i < Ways; i++) c.R[j * Ways + i] = r(y0 + j * c.Dy, i * 2f * MathF.PI / Ways);
            return c;
        }

        // one bone's: tris = his skin (three points a triangle), hold = how much of each point is this bone's; along: its line's way, if known
        internal void Fit(int bone, List<V3> tris, float[] hold, V3? along = null)
        {
            V3 mid = default; float all = 0f; int held = 0;
            for (int i = 0; i < tris.Count; i++) if (hold[i] > 0.35f) { mid += tris[i] * hold[i]; all += hold[i]; held++; }
            if (held < 36) return;
            mid *= 1f / all;
            var y = along ?? Longest(tris, hold, mid);
            var c = new Column { Bone = bone, Y = y.normalized };
            c.X = V3.Cross(MathF.Abs(c.Y.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(0f, 0f, 1f), c.Y).normalized; c.Z = V3.Cross(c.X, c.Y);
            float lo = 9f, hi = -9f;
            var mine = new List<V3>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                if (Math.Max(hold[i], Math.Max(hold[i + 1], hold[i + 2])) < 0.08f) continue;
                for (int e = 0; e < 3; e++)
                {
                    mine.Add(tris[i + e] - mid);
                    if (hold[i + e] > 0.35f) { float h = V3.Dot(tris[i + e] - mid, c.Y); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
                }
            }
            if (hi - lo < 0.03f) return;
            // (its line in the middle of him, not of his skin's points: more of those lie where he is finer)
            V3 off = default; int n = 0;
            for (int i = 0; i < Ways; i++)
            {
                var w = Way(c, i);
                float r = Meet(mine, c.Y * ((lo + hi) * 0.5f), w);
                if (r > 0f) { off += w * r; n++; }
            }
            if (n >= Ways - 2) off *= 2f / n; else off = default;
            c.O = mid + off;
            for (int i = 0; i < mine.Count; i++) mine[i] -= off;
            c.Rows = Math.Clamp((int)((hi - lo) / 0.02f) + 1, 3, 48); c.Y0 = lo; c.Dy = (hi - lo) / (c.Rows - 1);
            c.R = new float[c.Rows * Ways];
            for (int j = 0; j < c.Rows; j++)
            {
                float h = Math.Clamp(lo + j * c.Dy, lo + 0.004f, hi - 0.004f);
                for (int i = 0; i < Ways; i++) c.R[j * Ways + i] = Meet(mine, c.Y * h, Way(c, i));
                // (where no skin was met, as beside it)
                for (int i = 0; i < Ways; i++)
                {
                    if (c.R[j * Ways + i] > 0f) continue;
                    float a = c.R[j * Ways + (i + 1) % Ways], b = c.R[j * Ways + (i + Ways - 1) % Ways];
                    c.R[j * Ways + i] = -Math.Max(MathF.Abs(a), MathF.Abs(b));
                }
                for (int i = 0; i < Ways; i++) c.R[j * Ways + i] = MathF.Abs(c.R[j * Ways + i]);
            }
            Columns.Add(c);
        }
        private static V3 Way(Column c, int i) { float a = i * 2f * MathF.PI / Ways; return c.X * MathF.Cos(a) + c.Z * MathF.Sin(a); }

        private static V3 Longest(List<V3> p, float[] hold, V3 mid)
        {
            float xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
            for (int i = 0; i < p.Count; i++)
            {
                if (hold[i] <= 0.35f) continue;
                var d = p[i] - mid; xx += d.x * d.x; yy += d.y * d.y; zz += d.z * d.z; xy += d.x * d.y; xz += d.x * d.z; yz += d.y * d.z;
            }
            var v = new V3(0.21f, 0.93f, 0.17f);
            for (int k = 0; k < 40; k++) v = new V3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z).normalized;
            return v;
        }

        // the first skin met from o along d (0: none within 35 cm)
        private static float Meet(List<V3> t, V3 o, V3 d)
        {
            float best = 0.35f; bool any = false;
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                V3 a = t[i], e1 = t[i + 1] - a, e2 = t[i + 2] - a, q = V3.Cross(d, e2);
                float det = V3.Dot(e1, q);
                if (MathF.Abs(det) < 1e-10f) continue;
                float k = 1f / det; var s = o - a;
                float u = V3.Dot(s, q) * k;
                if (u < -0.001f || u > 1.001f) continue;
                var w = V3.Cross(s, e1);
                float v = V3.Dot(d, w) * k;
                if (v < -0.001f || u + v > 1.001f) continue;
                float r = V3.Dot(e2, w) * k;
                if (r > 0.002f && r < best) { best = r; any = true; }
            }
            return any ? best : 0f;
        }
    }

    /// <summary>Somebody's columns where his bones are now, and where his skin is pressed in round a hole.</summary>
    internal sealed class BodyNow3
    {
        internal struct At { public BodyShape.Column C; public V3 O, X, Y, Z; }       // (in the world)
        internal struct Dent { public V3 P; public float Wide, Deep; }
        internal readonly List<At> Parts = new();
        internal readonly List<Dent> Dents = new();
        internal readonly BodyNear Ask;
        internal BodyNow3() { Ask = Near; }

        // m: the bone's space into the world, 3 rows of 4
        internal void Add(BodyShape.Column c, float[] m)
        {
            V3 W(V3 d) => new V3(m[0] * d.x + m[1] * d.y + m[2] * d.z, m[4] * d.x + m[5] * d.y + m[6] * d.z, m[8] * d.x + m[9] * d.y + m[10] * d.z);
            Parts.Add(new At { C = c, O = W(c.O) + new V3(m[3], m[7], m[11]), X = W(c.X), Y = W(c.Y), Z = W(c.Z) });
        }

        // the skin nearest to p, if p is in him or within so much of him
        internal bool Near(V3 p, float within, out V3 at, out V3 n)
        {
            at = n = default;
            float best = within; bool any = false;
            const int W = BodyShape.Ways;
            for (int k = 0; k < Parts.Count; k++)
            {
                var a = Parts[k]; var c = a.C;
                var d = p - a.O;
                float y = V3.Dot(d, a.Y), f = (y - c.Y0) / c.Dy;
                if (f < -0.2f || f > c.Rows - 0.8f) continue;
                float x = V3.Dot(d, a.X), z = V3.Dot(d, a.Z), l2 = x * x + z * z;
                if (l2 > 0.25f) continue;
                f = Math.Clamp(f, 0f, c.Rows - 1.001f);
                float l = MathF.Sqrt(l2), g = MathF.Atan2(z, x) * (W / (2f * MathF.PI));
                if (g < 0f) g += W;
                int j = (int)f, i = (int)g; f -= j; g -= i; i %= W; int i2 = (i + 1) % W;
                float r00 = c.R[j * W + i], r01 = c.R[j * W + i2], r10 = c.R[(j + 1) * W + i], r11 = c.R[(j + 1) * W + i2];
                float r = (r00 + (r01 - r00) * g) * (1f - f) + (r10 + (r11 - r10) * g) * f;
                if (r < 0.005f) continue;
                // (its slope: a shoulder or a belly's lower side leans)
                float dy = Math.Clamp((r10 - r00 + (r11 - r10 - r01 + r00) * g) / c.Dy, -2f, 2f), da = Math.Clamp(((r01 - r00) * (1f - f) + (r11 - r10) * f) * (W / (2f * MathF.PI)) / Math.Max(r, 0.02f), -1.2f, 1.2f);
                float s = 1f / MathF.Sqrt(1f + dy * dy + da * da), h = (l - r) * s;
                if (h >= best) continue;
                float ix = l > 1e-4f ? x / l : 1f, iz = l > 1e-4f ? z / l : 0f;
                best = h; any = true;
                n = (a.X * (ix + iz * da) + a.Z * (iz - ix * da) - a.Y * dy) * s;
            }
            if (!any) return false;
            float sunk = 0f;
            for (int k = 0; k < Dents.Count; k++)
            {
                float t = 1f - (p - Dents[k].P).magnitude / Dents[k].Wide;
                if (t > 0f) sunk = Math.Max(sunk, Dents[k].Deep * t * t * (3f - 2f * t));
            }
            at = p - n * (best + sunk);
            return best + sunk < within;
        }
    }
}
