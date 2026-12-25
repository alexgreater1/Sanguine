using System;
using System.Collections.Generic;

// (184, owner: "it just shatters into nothing, we could add glass physics too") How a pane comes apart: cracks running out from where it was hit, others across them, so
// long splinters and slanting pieces, small ones close to the hit; what is left standing in the frame as teeth. All convex by the way they are cut. No Unity
// types but V2 / V3, so the same file runs in the bench (a copy, TempGlassCracks.cs).
namespace CarlFlow
{
    internal static class GlassCracks
    {
        private static float Len(V2 a) => MathF.Sqrt(a.x * a.x + a.y * a.y);
        internal sealed class Bit { public V2[] P; public V2 C; public float Area; public bool Frame; }

        /// <summary>The pane is -hu..hu by -hv..hv (m); hit: where; want: about how many pieces.</summary>
        internal static List<Bit> Break(float hu, float hv, V2 hit, int want, Random r)
        {
            float R() => (float)r.NextDouble();
            hit = new V2(Math.Clamp(hit.x, -hu * 0.9f, hu * 0.9f), Math.Clamp(hit.y, -hv * 0.9f, hv * 0.9f));
            var pane = new List<V2> { new(-hu, -hv), new(hu, -hv), new(hu, hv), new(-hu, hv) };
            float far = MathF.Sqrt(hu * hu + hv * hv) * 1.2f;
            var bits = new List<List<V2>>();
            int ways = Math.Clamp(want / 4, 5, 13);
            var an = new float[ways];
            float a0 = R() * 6.2832f;
            for (int i = 0; i < ways; i++) an[i] = a0 + (i + (R() - 0.5f) * 0.72f) * 6.2832f / ways;
            for (int i = 0; i < ways; i++)
            {
                float a = an[i], b = i + 1 < ways ? an[i + 1] : an[0] + 6.2832f, mid = (a + b) * 0.5f;
                var w = Cut(pane, hit, new V2(-MathF.Sin(a), MathF.Cos(a)));
                w = Cut(w, hit, new V2(MathF.Sin(b), -MathF.Cos(b)));
                // across it, farther and farther out
                float at = (0.035f + 0.05f * R()) * (0.7f + far * 0.4f);
                var d = new V2(MathF.Cos(mid), MathF.Sin(mid));
                for (int k = 0; k < 7 && at < far && w.Count > 2; k++)
                {
                    float tilt = mid + (R() - 0.5f) * 1.1f;
                    var n = new V2(MathF.Cos(tilt), MathF.Sin(tilt));
                    var p = hit + d * at;
                    var inner = Cut(w, p, n * -1f);
                    if (inner.Count > 2) bits.Add(inner);
                    w = Cut(w, p, n);
                    at *= 1.75f + 0.8f * R();
                }
                if (w.Count > 2) bits.Add(w);
            }
            // the big ones break again
            for (int guard = 0; guard < 80 && bits.Count < want; guard++)
            {
                int big = 0; float most = 0f;
                for (int i = 0; i < bits.Count; i++) { float ar = AreaOf(bits[i], out _); if (ar > most) { most = ar; big = i; } }
                if (most < 0.006f) break;
                var q = bits[big]; AreaOf(q, out V2 c);
                // mostly across its length
                V2 lo = q[0], hi = q[0]; float longest = 0f;
                foreach (var u in q) foreach (var v in q) { float l = Len(u - v); if (l > longest) { longest = l; lo = u; hi = v; } }
                float ang = MathF.Atan2(hi.y - lo.y, hi.x - lo.x) + (R() - 0.5f) * 1.5f;
                var nn = new V2(MathF.Cos(ang), MathF.Sin(ang)); var pp = c + (hi - lo) * ((R() - 0.5f) * 0.3f);
                var x = Cut(q, pp, nn); var y = Cut(q, pp, nn * -1f);
                if (x.Count < 3 || y.Count < 3) continue;
                bits[big] = x; bits.Add(y);
            }
            var made = new List<Bit>();
            foreach (var q in bits)
            {
                var rest = q;
                // held in the frame: a tooth stays
                for (int side = 0; side < 4; side++)
                {
                    var o = side == 0 ? new V2(1, 0) : side == 1 ? new V2(-1, 0) : side == 2 ? new V2(0, 1) : new V2(0, -1);
                    float edge = side < 2 ? hu : hv, along = 0f; V2 m = default; int cnt = 0;
                    foreach (var u in rest) if (u.x * o.x + u.y * o.y > edge - 0.002f) { m += u; cnt++; }
                    if (cnt < 2 || R() > (side == 3 ? 0.75f : side == 2 ? 0.5f : 0.6f)) continue;
                    m *= 1f / cnt; along = (side == 3 ? 0.025f + 0.10f * R() * R() : 0.015f + 0.07f * R() * R()) * Math.Min(1f, Math.Min(hu, hv) * 3f);
                    float tilt = MathF.Atan2(o.y, o.x) + (R() - 0.5f) * 1.3f;
                    var n = new V2(MathF.Cos(tilt), MathF.Sin(tilt)); var p = m - o * along;
                    var stay = Cut(rest, p, n); var go = Cut(rest, p, n * -1f);
                    if (stay.Count < 3) continue;
                    float sa = AreaOf(stay, out V2 sc);
                    if (sa > 0.02f || sa < 2e-5f) continue;
                    made.Add(new Bit { P = stay.ToArray(), C = sc, Area = sa, Frame = true });
                    rest = go;
                    if (rest.Count < 3) break;
                }
                if (rest.Count < 3) continue;
                float a = AreaOf(rest, out V2 c);
                if (a > 6e-5f) made.Add(new Bit { P = rest.ToArray(), C = c, Area = a });
            }
            return made;
        }

        // what of it lies on n's side of the line through p
        private static List<V2> Cut(List<V2> q, V2 p, V2 n)
        {
            var o = new List<V2>(q.Count + 1);
            for (int i = 0; i < q.Count; i++)
            {
                var a = q[i]; var b = q[(i + 1) % q.Count];
                float da = (a.x - p.x) * n.x + (a.y - p.y) * n.y, db = (b.x - p.x) * n.x + (b.y - p.y) * n.y;
                if (da >= 0f) o.Add(a);
                if (da >= 0f != db >= 0f) o.Add(a + (b - a) * (da / (da - db)));
            }
            for (int i = o.Count - 1; i >= 0 && o.Count > 2; i--) if (Len(o[i] - o[(i + 1) % o.Count]) < 3e-4f) o.RemoveAt(i);
            return o;
        }
        private static float AreaOf(List<V2> q, out V2 c)
        {
            float a = 0f, cx = 0f, cy = 0f; c = default;
            if (q.Count < 3) return 0f;
            var o = q[0];
            for (int i = 1; i + 1 < q.Count; i++)
            {
                var u = q[i] - o; var v = q[i + 1] - o;
                float t = (u.x * v.y - u.y * v.x) * 0.5f;
                a += t; cx += t * (u.x + v.x) / 3f; cy += t * (u.y + v.y) / 3f;
            }
            if (MathF.Abs(a) > 1e-9f) c = o + new V2(cx / a, cy / a);
            return MathF.Abs(a);
        }

        /// <summary>One piece as a slab t thick about its middle, turned by `an` so that its length lies along x: its points, normals, uv (as it lay in the pane), the triangles of its faces and of its edges; half: its half sizes.</summary>
        internal static void Slab(Bit b, float t, float an, List<V3> v, List<V3> n, List<V2> uv, List<int> face, List<int> edge, out V3 half)
        {
            float ca = MathF.Cos(an), sa = MathF.Sin(an); int k = b.P.Length, o = v.Count;
            V3 At(int i, float z) { var d = b.P[i] - b.C; return new V3(d.x * ca + d.y * sa, -d.x * sa + d.y * ca, z); }
            half = new V3(0f, 0f, t * 0.5f);
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < k; i++) { var q = At(i, s == 0 ? -t * 0.5f : t * 0.5f); v.Add(q); n.Add(new V3(0f, 0f, s == 0 ? -1f : 1f)); uv.Add(b.P[i] * 0.5f); half.x = Math.Max(half.x, Math.Abs(q.x)); half.y = Math.Max(half.y, Math.Abs(q.y)); }
            for (int i = 1; i + 1 < k; i++) { face.Add(o); face.Add(o + i + 1); face.Add(o + i); face.Add(o + k); face.Add(o + k + i); face.Add(o + k + i + 1); }
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k, e = v.Count; V3 p = At(i, 0f), q = At(j, 0f), nn = new V3(q.y - p.y, p.x - q.x, 0f); float l = MathF.Sqrt(nn.x * nn.x + nn.y * nn.y); nn = l > 1e-6f ? nn * (1f / l) : new V3(1f, 0f, 0f);
                foreach (var (x, z) in new[] { (i, -1f), (j, -1f), (j, 1f), (i, 1f) }) { v.Add(At(x, z * t * 0.5f)); n.Add(nn); uv.Add(b.P[x] * 0.5f); }
                edge.Add(e); edge.Add(e + 1); edge.Add(e + 2); edge.Add(e); edge.Add(e + 2); edge.Add(e + 3);
            }
        }
        /// <summary>Which way its length lies in the pane.</summary>
        internal static float Along(Bit b)
        {
            float best = 0f, an = 0f;
            foreach (var u in b.P) foreach (var w in b.P) { float l = Len(u - w); if (l > best) { best = l; an = MathF.Atan2(w.y - u.y, w.x - u.x); } }
            return an;
        }
    }
}
