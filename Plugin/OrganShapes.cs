using System;
using System.Collections.Generic;

// (0.6.4) The organs' shapes, made in code. Each is a distance field (how far a point is from the
// organ's skin, in cm: smoothly joined ellipsoids and tubes), turned into a mesh (surface nets, then
// relaxed back onto the skin). The brain's folds are grown on its own surface. Nothing here touches
// Unity or the game, so it runs on a background thread (Make) and in a test project as it is.
// Planned with x = his left, y = up, z = his front; the mesh comes out with x = his RIGHT (Unity's way round).
namespace CarlFlow
{
    internal enum OrganKind : byte { Brain, Heart, Liver, Stomach, LungL, LungR, KidneyL, KidneyR, Spleen }

    internal sealed class OrganShape
    {
        public OrganKind Kind;
        public V3[] V, N;                  // metres, about the middle of Points
        public V2[] Uv, Uv2;               // Uv: height of the folds (0 deep .. 1 top), second tissue (see Paint); Uv2: torn end, open sky (0 in a crease .. 1)
        public int[] T;
        public V3[] Points;                // the soft body's points, inside the skin
        public float[] PointR;             // how deep each lies (m)
        public V3 Middle;                  // where (0,0,0) lies in the organ's own plan (m)
        public float Radius;               // its farthest point (m)
        public double Ms;                  // how long it took to make
        public SkinField Skin;             // how far from its skin, for touching other organs
        public int Torn;                   // 0 whole, 1 torn (a hole through it, a piece off), 2 shredded (half of it gone)

        public void Scale(float k)
        {
            for (int i = 0; i < V.Length; i++) V[i] = V[i] * k;
            for (int i = 0; i < Points.Length; i++) { Points[i] = Points[i] * k; PointR[i] *= k; }
            Middle = Middle * k;
            Radius *= k;
            Skin.Scale(k);
        }
    }

    internal static class OrganShapes
    {
        internal const int Kinds = 9;

        internal static string Name(OrganKind k)
        {
            switch (k)
            {
                case OrganKind.Brain: return "brain";
                case OrganKind.Heart: return "heart";
                case OrganKind.Liver: return "liver";
                case OrganKind.Stomach: return "stomach";
                case OrganKind.LungL: return "left lung";
                case OrganKind.LungR: return "right lung";
                case OrganKind.KidneyL: return "left kidney";
                case OrganKind.KidneyR: return "right kidney";
                default: return "spleen";
            }
        }

        internal static OrganShape Make(OrganKind kind, int wreck = 0)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Func<V3, float> f;
            V3 lo, hi;
            float cell;
            int points;
            switch (kind)
            {
                case OrganKind.Brain: f = Brain; lo = new V3(-8f, -9.4f, -10f); hi = new V3(8f, 6.8f, 9.6f); cell = 0.21f; points = 18; break;
                case OrganKind.Heart: f = Heart; lo = new V3(-6.4f, -7.6f, -5f); hi = new V3(6f, 8.2f, 5.6f); cell = 0.24f; points = 13; break;
                case OrganKind.Liver: f = Liver; lo = new V3(-13.4f, -8f, -8f); hi = new V3(13.6f, 8.4f, 8f); cell = 0.36f; points = 20; break;
                case OrganKind.Stomach: f = Stomach; lo = new V3(-9f, -9f, -5f); hi = new V3(10f, 11f, 5f); cell = 0.3f; points = 20; break;
                case OrganKind.LungL: f = LungL; lo = new V3(-8f, -11f, -8f); hi = new V3(7f, 11f, 8f); cell = 0.34f; points = 18; break;
                case OrganKind.LungR: f = LungR; lo = new V3(-7f, -11f, -8f); hi = new V3(8f, 11f, 8f); cell = 0.34f; points = 18; break;
                case OrganKind.KidneyL: f = KidneyL; lo = new V3(-6f, -7.6f, -3.6f); hi = new V3(5f, 7.2f, 3.6f); cell = 0.22f; points = 11; break;
                case OrganKind.KidneyR: f = KidneyR; lo = new V3(-5f, -7.6f, -3.6f); hi = new V3(6f, 7.2f, 3.6f); cell = 0.22f; points = 11; break;
                default: f = Spleen; lo = new V3(-5.5f, -7.4f, -4f); hi = new V3(5f, 7.4f, 4f); cell = 0.25f; points = 12; break;
            }
            var whole = f;
            var plan = f;
            if (wreck > 0)
            {
                // shot through: what the bullets took is cut out of it, with ragged edges
                Func<V3, float> hole = Wreck(kind, wreck, lo, hi);
                plan = p => Cut(whole(p), hole(p), 0.35f);
                points = Math.Max(11, points - 2 * wreck);
            }
            f = p => plan(new V3(-p.x, p.y, p.z));
            float was = lo.x;
            lo.x = -hi.x;
            hi.x = -was;
            var verts = new List<V3>(16384);
            var tris = new List<int>(98304);
            Net(f, lo, hi, cell, verts, tris);
            if (wreck > 0) OnePiece(verts, tris);
            var v = verts.ToArray();
            var t = tris.ToArray();
            Neighbours(v.Length, t, out int[] first, out int[] near);
            Relax(f, v, first, near, cell);

            int n = v.Length;
            var up = new float[n];
            for (int i = 0; i < n; i++) up[i] = 1f;
            // raw where it lies well inside of where the skin was
            var bare = new float[n];
            if (wreck > 0) for (int i = 0; i < n; i++) bare[i] = Step01(0.04f, 0.30f, -whole(new V3(-v[i].x, v[i].y, v[i].z)));
            if (kind == OrganKind.Brain)
            {
                // gyri and sulci over the cerebrum; none on the cerebellum (its fine leaves are the
                // shader's) and the stem
                var folds = Folds(first, near, n, 4177, 4, 6, 80, 0.12f, 0.36f);
                var nor = Normals(v, t);
                for (int i = 0; i < n; i++)
                {
                    float cortex = Step01(0.25f, 0.9f, Math.Min(Cerebellum(v[i]), Stem(v[i])));
                    float h = Step01(-0.96f, -0.18f, folds[i]);
                    up[i] = 1f - (1f - h) * cortex * (1f - bare[i]);
                    v[i] = v[i] - nor[i] * (0.36f * (1f - up[i]));
                }
            }
            var normals = Normals(v, t);
            var s = new OrganShape { Kind = kind, T = t, Uv = new V2[n], Uv2 = new V2[n] };
            for (int i = 0; i < n; i++)
            {
                // how open it lies: the field a little way off, against how far off that is
                float a = f(v[i] + normals[i] * 0.45f) / 0.45f, b = f(v[i] + normals[i] * 1.5f) / 1.5f;
                float sky = Math.Clamp(0.5f * a + 0.5f * b, 0f, 1f);
                Paint(kind, new V3(-v[i].x, v[i].y, v[i].z), out float second, out float torn);
                torn = Math.Max(torn, bare[i]);
                second *= 1f - bare[i];
                s.Uv[i] = new V2(up[i], second);
                s.Uv2[i] = new V2(torn, sky);
            }
            PickPoints(f, v, normals, points, kind, s);

            // about the points' middle, in metres
            var mid = new V3(0f, 0f, 0f);
            foreach (var p in s.Points) mid = mid + p;
            mid = mid * (1f / s.Points.Length);
            float far = 0f;
            for (int i = 0; i < n; i++)
            {
                v[i] = (v[i] - mid) * 0.01f;
                far = Math.Max(far, v[i].sqrMagnitude);
            }
            for (int i = 0; i < s.Points.Length; i++) { s.Points[i] = (s.Points[i] - mid) * 0.01f; s.PointR[i] *= 0.01f; }
            s.Torn = wreck;
            s.Skin = FieldOf(f, lo, hi, mid);
            s.V = v;
            s.N = normals;
            s.Middle = mid * 0.01f;
            s.Radius = MathF.Sqrt(far);
            s.Ms = watch.Elapsed.TotalMilliseconds;
            return s;
        }

        // ---------------------------------------------------------------- bits of flesh (FlowCore.Chunks.cs)
        // About 1 across the radius. 0-5 muscle (its strands run along x; 1, 3 and 4 with fat on one side), 6-7
        // brain, 8-9 bits of skull, 10-12 teeth (their length along x, the crown at +x). Uv.x: fat (the brain: cut white matter), Uv2.y: open sky, as the organs.
        internal const int Lumps = 13;
        internal static int LumpFor(int kind, Random r) => kind == 3 ? 10 + r.Next(3) : kind == 1 ? 6 + r.Next(2) : kind == 2 ? 8 + r.Next(2) : r.Next(6);
        internal static OrganShape Lump(int index)
        {
            var r = new Random(5113 + index * 193);
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            V3 Dir() { while (true) { var d = new V3(F(-1f, 1f), F(-1f, 1f), F(-1f, 1f)); float m = d.magnitude; if (m > 0.2f && m < 1f) return d * (1f / m); } }
            float s = index * 19.7f + 3.1f;
            float Nz(V3 p, float k, float o) => Noise(p.x * k + s + o, p.y * k + o * 1.7f, p.z * k + s) - 0.5f;
            V3 Warp(V3 p, float k, float by) => p + new V3(Nz(p, k, 0f), Nz(p, k, 11f), Nz(p, k, 23f)) * by;
            Func<V3, float> f, other = null;
            if (index < 6)
            {
                float a = F(0.95f, 1.3f), b = F(0.42f, 0.62f), c = F(0.55f, 0.85f);
                if (index == 2) { a = 1.45f; b = 0.34f; c = 0.42f; }             // a strip
                if (index == 5) { b = 0.28f; c = 0.95f; }                        // a flap
                var cuts = new (V3 N, float D)[index == 2 ? 1 : 3];
                for (int i = 0; i < cuts.Length; i++) { var n = Dir(); cuts[i] = (n, F(0.55f, 0.8f) * MathF.Sqrt(n.x * n.x * a * a + n.y * n.y * b * b + n.z * n.z * c * c)); }
                var ends = new (V3 A, V3 B, float R)[5];
                for (int i = 0; i < ends.Length; i++)
                {
                    float side = i % 2 == 0 ? 1f : -1f;
                    var from = new V3(side * a * 0.5f, F(-0.5f, 0.5f) * b, F(-0.6f, 0.6f) * c);
                    ends[i] = (from, from + new V3(side * a * F(0.45f, 0.85f), F(-0.35f, 0.25f), F(-0.35f, 0.35f)), F(0.07f, 0.13f));
                }
                bool fatty = index == 1 || index == 3 || index == 4;
                float fx = F(-0.2f, 0.2f), fz = F(-0.15f, 0.15f);
                if (fatty) other = p => Ell(Warp(p, 1.7f, 0.35f), fx, b * 0.82f, fz, a * 0.5f, 0.16f, c * 0.6f) - 0.11f * (Noise(p.x * 3.4f + s, p.y * 3.4f, p.z * 3.4f) - 0.3f);
                f = p =>
                {
                    var q = Warp(p, 1.1f, 0.55f);
                    float d = Ell(q, 0f, 0f, 0f, a, b, c);
                    float strand = Noise(q.x * 0.9f + s, q.y * 5.5f, q.z * 5.5f) - 0.5f, fine = Noise(q.x * 1.6f, q.y * 11f + s, q.z * 11f) - 0.5f;
                    foreach (var (n, off) in cuts) d = And(d, V3.Dot(p, n) - off + 0.30f * Nz(p, 2.2f, 40f) + 0.16f * Nz(p, 5f, 60f), 0.10f);
                    float end = Step01(0.35f, 1f, Math.Abs(p.x) / a);             // torn across, the strands end raggedly
                    d += strand * (0.16f + 0.42f * end) + fine * (0.06f + 0.16f * end);
                    foreach (var (u, v, w) in ends) d = U(d, Tube(Warp(p, 2.1f, 0.25f), u.x, u.y, u.z, v.x, v.y, v.z, w, w * 0.3f), 0.12f);
                    if (other != null) d = U(d, other(p), 0.07f);
                    return d * 0.8f;
                };
            }
            else if (index < 8)
            {
                float a = F(0.85f, 1.05f), b = F(0.6f, 0.75f), c = F(0.7f, 0.95f);
                var n = Dir();
                if (n.y > 0f) n = n * -1f;
                float off = 0.3f * b;
                other = p => off - 0.06f - V3.Dot(p, n) - 0.25f * Nz(p, 2f, 5f);
                f = p =>
                {
                    float d = Ell(Warp(p, 1.2f, 0.5f), 0f, 0f, 0f, a, b, c);
                    var q = Warp(p, 1.6f, 0.5f);
                    d += 0.26f * (1f - Step01(0f, 0.13f, Math.Abs(Noise(q.x * 2.1f + s, q.y * 2.1f, q.z * 2.1f) - 0.5f)));      // its folds
                    return And(d, V3.Dot(p, n) - off + 0.25f * Nz(p, 2f, 5f) + 0.12f * Nz(p, 5f, 9f), 0.08f) * 0.8f;
                };
            }
            else if (index >= 10)
            {
                // a front tooth (a blade of a crown on one long root), an eye tooth, a back one (four cusps, two roots)
                bool back = index == 12;
                float wz = index == 10 ? 0.40f : index == 11 ? 0.33f : 0.46f, wy = index == 10 ? 0.30f : index == 11 ? 0.33f : 0.44f, bend = F(0.06f, 0.16f);
                other = p => 0.02f - p.x - 0.10f * MathF.Cos(MathF.Atan2(p.z, p.y) * 2f);      // (Uv.x: the enamel)
                f = p =>
                {
                    float t = Step01(-0.15f, 0.95f, p.x);
                    float flat = index == 10 ? 1f - 0.62f * t : index == 11 ? 1f - 0.55f * t : 1f - 0.1f * t, wide = index == 10 ? 1f + 0.22f * t : index == 11 ? 1f - 0.5f * t : 1f;
                    float d = Ell(p, 0.38f, 0f, 0f, 0.62f, wy * 1.08f, wz * 1.08f);
                    d = Math.Max(d, Math.Max(Math.Abs(p.y) - wy * flat, Math.Abs(p.z) - wz * wide) * 0.9f);
                    if (back)
                    {
                        float top = 0.80f + 0.11f * MathF.Cos(p.y * 7.2f) * MathF.Cos(p.z * 6.8f) - 0.16f * MathF.Exp(-(p.y * p.y + p.z * p.z) * 14f);
                        d = And(Ell(p, 0.35f, 0f, 0f, 0.95f, wy * 1.12f, wz * 1.12f), p.x - top, 0.08f);
                        d = U(d, Tube(p, 0.1f, 0f, 0.17f, -0.85f, bend, 0.27f, 0.25f, 0.10f), 0.14f);
                        d = U(d, Tube(p, 0.1f, 0f, -0.17f, -0.75f, bend, -0.29f, 0.25f, 0.10f), 0.14f);
                    }
                    else d = U(d, Tube(p, 0.15f, 0f, 0f, -1.05f, bend, 0f, wy * 0.92f, 0.09f), 0.16f);
                    return d + 0.02f * Nz(p, 5f, 3f);
                };
            }
            else
            {
                // a piece of the bowl of the skull, broken off along straight cracks
                int sides = 4 + r.Next(2);
                var cuts = new (float X, float Z, float D)[sides];
                float turn = F(0f, 6f);
                for (int i = 0; i < sides; i++) { float an = turn + (i + F(-0.25f, 0.25f)) * 6.2832f / sides; cuts[i] = (MathF.Cos(an), MathF.Sin(an), F(0.5f, 1f)); }
                f = p =>
                {
                    float y = p.y + 3.4f, d = Math.Abs(MathF.Sqrt(p.x * p.x + y * y + p.z * p.z) - 3.4f) - 0.15f;
                    foreach (var (x, z, off) in cuts) d = And(d, p.x * x + p.z * z - off + 0.14f * Nz(p, 3.5f, x * 9f) + 0.10f * Nz(p, 9f, z * 5f), 0.04f);
                    return d + 0.03f * Nz(p, 6f, 2f);
                };
            }
            var verts = new List<V3>(4096);
            var tris = new List<int>(24576);
            const float cell = 0.095f;
            Net(f, new V3(-2.5f, -1.5f, -1.9f), new V3(2.5f, 1.5f, 1.9f), cell, verts, tris);
            OnePiece(verts, tris);
            var vs = verts.ToArray();
            var t = tris.ToArray();
            Neighbours(vs.Length, t, out int[] first, out int[] near);
            Relax(f, vs, first, near, cell);
            var nor = Normals(vs, t);
            var o = new OrganShape { T = t, V = vs, N = nor, Uv = new V2[vs.Length], Uv2 = new V2[vs.Length] };
            for (int i = 0; i < vs.Length; i++)
            {
                float a = f(vs[i] + nor[i] * 0.10f) / 0.08f, b = f(vs[i] + nor[i] * 0.35f) / 0.28f;
                o.Uv[i] = new V2(other != null ? 1f - Step01(0.02f, 0.10f, other(vs[i])) : 0f, 0f);
                o.Uv2[i] = new V2(0f, Math.Clamp(0.5f * a + 0.5f * b, 0f, 1f));
                o.Radius = Math.Max(o.Radius, vs[i].magnitude);
            }
            return o;
        }

        // ---------------------------------------------------------------- vertebrae (FlowCore.Spine.cs)
        // (96) One vertebra of his spine pulled out with his head, in cm: x his right, y up (to his head), z his front, (0,0,0)
        // the middle of the hole his cord runs through. 0: one from the middle of his neck (a small body raised at its sides, the
        // holes for the arteries in its transverse processes, a forked spine), 1: the bottom of his neck (a long spine), 2: the top
        // of his back (a bigger body, thick transverse processes out and back to the ribs, a long spine pointing down). Torn discs on
        // its body (gristle), torn muscle stuck to it. Uv.x: the muscle, Uv.y: the gristle, Uv2.y: open sky, as the chunks.
        internal const int Vertebrae = 3;
        internal static OrganShape Vertebra(int index)
        {
            var r = new Random(7411 + index * 131);
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            float s = index * 23.1f + 5.3f;
            float Nz(V3 p, float k, float o) => Noise(p.x * k + s + o, p.y * k + o * 1.7f, p.z * k + s) - 0.5f;
            bool c7 = index == 1, th = index == 2;
            float bw = th ? 1.12f : c7 ? 0.98f : 0.86f, bd = th ? 0.84f : c7 ? 0.76f : 0.70f, bh = th ? 0.76f : c7 ? 0.68f : 0.62f, bz = th ? 1.52f : c7 ? 1.40f : 1.30f;
            float cw = th ? 0.78f : 1.02f, cd = th ? 0.70f : 0.60f;
            // (an ellipse's distance, near enough)
            static float E2(float x, float z, float a, float b)
            {
                float u = x / a, v = z / b, k0 = MathF.Sqrt(u * u + v * v);
                if (k0 < 1e-4f) return -Math.Min(a, b);
                return k0 * (k0 - 1f) / MathF.Sqrt(u * u / (a * a) + v * v / (b * b));
            }
            float TopY(float x) => bh + (th ? 0f : 0.20f * Math.Min(1f, x * x / (bw * bw)));      // (a neck's is raised at its sides)
            // (its body waisted, wider at its ends: a plain cylinder drew it like a tin can, bench 96)
            float Body(V3 p)
            {
                float t = Math.Clamp(p.y / bh, -1f, 1f), waist = 0.90f + 0.10f * t * t;
                return And(E2(p.x, p.z - bz, bw * waist, bd * waist), p.y > 0f ? p.y - TopY(p.x) : -p.y - bh, 0.16f);
            }
            float Disc(V3 p)
            {
                // what is left of the discs on it, top and bottom: torn, ragged, a little wider than the body
                float e = E2(p.x, p.z - bz, bw + 0.06f, bd + 0.06f) + 0.05f * Nz(p, 3f, 2f);
                float ragT = 0.06f + 0.22f * Noise(p.x * 2.3f + s, p.z * 2.3f, 3f), ragB = 0.05f + 0.18f * Noise(p.x * 2.1f, p.z * 2.1f + s, 9f), ty = TopY(p.x);
                float top = Math.Max(ty - 0.06f - p.y, p.y - (ty + ragT)), under = Math.Max(p.y - (-bh + 0.06f), -bh - ragB - p.y);
                return Math.Max(e, Math.Min(top, under));
            }
            float Arch(V3 p)
            {
                var q = new V3(MathF.Abs(p.x), p.y, p.z);          // (alike on both sides)
                float d;
                if (!th)
                {
                    d = Tube(q, 0.58f, 0.02f, 0.82f, 1.02f, 0f, 0.18f, 0.27f, 0.25f);                      // pedicle
                    // the pillar of its joints, faces slanting up and back, down and front
                    V3 c = new(q.x - 1.12f, q.y, q.z + 0.05f);
                    float yy = c.y * 0.70f + c.z * 0.71f, zz = -c.y * 0.71f + c.z * 0.70f;
                    d = U(d, And(Ell(new V3(c.x, yy, zz), 0f, 0f, 0f, 0.40f, 0.74f, 0.46f), MathF.Abs(yy) - 0.60f, 0.08f), 0.14f);
                    // the lamina back to the middle (a plate: two bars on top of each other)
                    d = U(d, Math.Min(Tube(q, 1.00f, 0.14f, -0.30f, 0.16f, 0.02f, -1.10f, 0.22f, 0.20f), Tube(q, 1.00f, -0.20f, -0.38f, 0.16f, -0.26f, -1.12f, 0.22f, 0.20f)), 0.12f);
                    // the transverse process: a bar in front of the artery's hole, one behind it, two knobs where they meet
                    float bars = Math.Min(Tube(q, 0.74f, 0.02f, 1.02f, 1.92f, -0.08f, 0.88f, 0.22f, 0.18f), Tube(q, 1.18f, -0.04f, 0.10f, 1.98f, -0.12f, 0.36f, 0.22f, 0.18f));
                    float knobs = Math.Min(Ell(q, 2.00f, -0.08f, 0.92f, 0.24f, 0.22f, 0.24f), Ell(q, 2.04f, -0.12f, 0.30f, 0.22f, 0.21f, 0.22f));
                    d = U(d, U(bars, knobs, 0.10f), 0.12f);
                    float hole = c7 ? 0.15f : 0.25f;
                    d = Cut(d, Tube(q, 1.42f, -1.5f, 0.62f, 1.42f, 1.5f, 0.62f, hole, hole), 0.06f);
                }
                else
                {
                    d = Tube(q, 0.56f, 0.18f, 0.86f, 0.80f, 0.10f, -0.05f, 0.32f, 0.30f);                    // a taller pedicle
                    d = U(d, Ell(q, 0.78f, 0.78f, -0.30f, 0.30f, 0.36f, 0.30f), 0.12f);                     // its joints' small faces, up
                    d = U(d, Ell(q, 0.62f, -0.70f, -0.62f, 0.28f, 0.36f, 0.30f), 0.12f);                    // .. and down
                    d = U(d, Math.Min(Tube(q, 0.82f, 0.24f, -0.42f, 0.14f, 0.0f, -1.05f, 0.24f, 0.22f), Tube(q, 0.80f, -0.30f, -0.52f, 0.14f, -0.34f, -1.08f, 0.24f, 0.22f)), 0.12f);
                    // a thick transverse process out and back, its end where the rib was
                    d = U(d, U(Tube(q, 0.80f, 0.12f, -0.25f, 2.00f, 0.26f, -0.80f, 0.36f, 0.30f), Ell(q, 2.08f, 0.26f, -0.82f, 0.34f, 0.36f, 0.32f), 0.12f), 0.14f);
                }
                return d;
            }
            float Spinous(V3 p)
            {
                if (th) return U(Tube(p, 0f, -0.1f, -1.05f, 0f, -1.55f, -2.70f, 0.30f, 0.22f), Ell(p, 0f, -1.62f, -2.78f, 0.24f, 0.30f, 0.26f), 0.1f);
                if (c7) return U(Tube(p, 0f, -0.15f, -1.08f, 0f, -0.90f, -2.95f, 0.32f, 0.24f), Ell(p, 0f, -0.95f, -3.0f, 0.30f, 0.30f, 0.30f), 0.1f);
                var q = new V3(MathF.Abs(p.x), p.y, p.z);
                return U(Tube(p, 0f, -0.15f, -1.08f, 0f, -0.55f, -2.10f, 0.30f, 0.21f), Tube(q, 0.04f, -0.55f, -2.10f, 0.26f, -0.70f, -2.32f, 0.19f, 0.17f), 0.1f);      // (forked)
            }
            float Bone(V3 p)
            {
                float d = U(U(Body(p), Arch(p), 0.16f), Spinous(p), 0.14f);
                d = Cut(d, E2(p.x, p.z + 0.02f, cw, cd), 0.08f);                                            // the hole for his cord
                return d + 0.025f * Nz(p, 4.5f, 0f) + 0.012f * Nz(p, 11f, 7f);
            }
            // the muscle torn off with it: strips of it in the gutters beside its spine and on its transverse processes, running
            // along him (each about as tall as the bone, so they go on from one to the next), flat on the bone; short torn fibres
            // (bench 96: round lumps hung off it like beans)
            int many = 3 + r.Next(3);
            var lumps = new (V3 C, V3 R)[many];
            for (int i = 0; i < many; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                lumps[i] = i < 2 || r.NextDouble() < 0.45
                    ? (new V3(side * F(0.50f, 0.78f), F(-0.45f, 0.15f), F(-1.55f, -1.05f)), new V3(F(0.30f, 0.42f), F(0.85f, 1.25f), F(0.28f, 0.42f)))
                    : (new V3(side * F(1.25f, 1.65f), F(-0.3f, 0.2f), th ? F(-0.8f, -0.35f) : F(0.25f, 0.8f)), new V3(F(0.28f, 0.40f), F(0.55f, 0.85f), F(0.26f, 0.38f)));
            }
            var fibres = new (V3 A, V3 B, float R)[2 + r.Next(3)];
            for (int i = 0; i < fibres.Length; i++)
            {
                var c = lumps[r.Next(many)].C;
                fibres[i] = (c, c + new V3(F(-0.3f, 0.3f), -F(0.4f, 0.9f), F(-0.3f, 0.2f)), F(0.05f, 0.10f));
            }
            float Meat(V3 p)
            {
                var w = p + new V3(Nz(p, 1.3f, 31f), Nz(p, 1.3f, 37f), Nz(p, 1.3f, 41f)) * 0.30f;
                float d = 9f;
                foreach (var (c, rr) in lumps) d = Math.Min(d, Ell(w, c.x, c.y, c.z, rr.x, rr.y, rr.z));
                foreach (var (a, b, fr) in fibres) d = U(d, Tube(w, a.x, a.y, a.z, b.x, b.y, b.z, fr, fr * 0.4f), 0.08f);
                // (its strands run along him)
                return d + 0.12f * (Noise(p.x * 5f + s, p.y * 1.4f, p.z * 5f) - 0.5f) + 0.05f * Nz(p, 7f, 50f);
            }
            float f(V3 p) => U(U(Bone(p), Disc(p), 0.05f), Meat(p), 0.10f) * 0.9f;
            var verts = new List<V3>(16384);
            var tris = new List<int>(98304);
            const float cell = 0.07f;
            Net(f, new V3(-2.7f, -2.4f, -3.5f), new V3(2.7f, 1.7f, 2.6f), cell, verts, tris);
            OnePiece(verts, tris);
            var vs = verts.ToArray();
            var t = tris.ToArray();
            Neighbours(vs.Length, t, out int[] first, out int[] near);
            Relax(f, vs, first, near, cell);
            var nor = Normals(vs, t);
            var o = new OrganShape { T = t, V = vs, N = nor, Uv = new V2[vs.Length], Uv2 = new V2[vs.Length] };
            for (int i = 0; i < vs.Length; i++)
            {
                float a = f(vs[i] + nor[i] * 0.30f) / 0.27f, b = f(vs[i] + nor[i] * 1.0f) / 0.9f;      // (cm: in the hole for his cord, between its processes)
                o.Uv[i] = new V2(1f - Step01(-0.02f, 0.10f, Meat(vs[i])), 1f - Step01(-0.02f, 0.08f, Disc(vs[i])));
                o.Uv2[i] = new V2(0f, Math.Clamp(0.5f * a + 0.5f * b, 0f, 1f));
                o.Radius = Math.Max(o.Radius, vs[i].magnitude);
            }
            return o;
        }

        // ---------------------------------------------------------------- jelly (FlowCore.Jelly.cs)
        // Brain turned to jelly: soft lumps run together, a patch of folds left on some of them. Uv.x: height of the
        // folds (1 = none), Uv.y: how much of it is clear jelly (0 still brain), Uv2.y: open sky. Biggest first.
        internal const int Jellies = 6;
        internal static OrganShape Jelly(int index)
        {
            var r = new Random(2203 + index * 71);
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            float R = index switch { 0 => 2.7f, 1 => 2.4f, 2 => 2.1f, 3 => 1.8f, 4 => 1.55f, _ => 1.3f }, s = index * 13.3f + 4.7f;
            float Nz(V3 p, float k, float o) => Noise(p.x * k + s + o, p.y * k + o * 1.7f, p.z * k + s) - 0.5f;
            V3 Warp(V3 p, float k, float by) => p + new V3(Nz(p, k, 0f), Nz(p, k, 11f), Nz(p, k, 23f)) * by;
            float a = R * F(0.95f, 1.15f), b = R * F(0.62f, 0.75f), c = R * F(0.75f, 0.95f);
            var lobes = new (V3 C, float R)[2 + r.Next(2)];
            for (int i = 0; i < lobes.Length; i++)
            {
                float an = (i + F(-0.3f, 0.3f)) * 6.2832f / lobes.Length;
                lobes[i] = (new V3(MathF.Cos(an) * a * 0.72f, F(-0.2f, 0.35f) * b, MathF.Sin(an) * c * 0.72f), R * F(0.38f, 0.6f));
            }
            float foldy = index % 2 == 0 ? F(0.50f, 0.56f) : F(0.66f, 0.74f);       // how little of it still has folds
            float Brainy(V3 p) => Step01(foldy - 0.10f, foldy + 0.12f, Noise(p.x * 0.55f + s, p.y * 0.55f + 3f, p.z * 0.55f + s * 0.3f) + 0.10f * p.y / b);
            float Crease(V3 p) { var q = Warp(p, 1.1f, 0.6f); return 1f - Step01(0f, 0.15f, Math.Abs(Noise(q.x * 1.05f + s, q.y * 1.05f, q.z * 1.05f) - 0.5f)); }
            float Body(V3 p)
            {
                var q = Warp(p, 0.75f / R, 0.55f * R);
                float d = Ell(q, 0f, 0f, 0f, a, b, c);
                foreach (var (m, l) in lobes) d = U(d, Ell(q, m.x, m.y, m.z, l, l * 0.85f, l), 0.45f * R);
                return d + 0.07f * R * Nz(p, 1.1f, 31f);
            }
            float f(V3 p) => (Body(p) + 0.13f * Crease(p) * Brainy(p)) * 0.85f;
            var verts = new List<V3>(8192);
            var tris = new List<int>(49152);
            float w = R * 1.9f, cell = R * 0.062f;
            V3 lo = new(-w, -w * 0.8f, -w), hi = new(w, w * 0.8f, w);
            Net(f, lo, hi, cell, verts, tris);
            OnePiece(verts, tris);
            var v = verts.ToArray();
            var t = tris.ToArray();
            Neighbours(v.Length, t, out int[] first, out int[] near);
            Relax(f, v, first, near, cell);
            var nor = Normals(v, t);
            var o = new OrganShape { Kind = OrganKind.Brain, T = t, N = nor, Uv = new V2[v.Length], Uv2 = new V2[v.Length] };
            for (int i = 0; i < v.Length; i++)
            {
                float y = Brainy(v[i]), e = f(v[i] + nor[i] * 0.2f) / 0.17f, g = f(v[i] + nor[i] * 0.7f) / 0.6f;
                o.Uv[i] = new V2(1f - Crease(v[i]) * y, 1f - y);
                o.Uv2[i] = new V2(0f, Math.Clamp(0.5f * e + 0.5f * g, 0f, 1f));
            }
            PickPoints(f, v, nor, 12, OrganKind.Spleen, o, 0.26f * R);
            var mid = new V3(0f, 0f, 0f);
            foreach (var p in o.Points) mid = mid + p;
            mid = mid * (1f / o.Points.Length);
            float far = 0f;
            for (int i = 0; i < v.Length; i++) { v[i] = (v[i] - mid) * 0.01f; far = Math.Max(far, v[i].sqrMagnitude); }
            for (int i = 0; i < o.Points.Length; i++) { o.Points[i] = (o.Points[i] - mid) * 0.01f; o.PointR[i] *= 0.01f; }
            o.Skin = FieldOf(f, lo, hi, mid);
            o.V = v;
            o.Middle = mid * 0.01f;
            o.Radius = MathF.Sqrt(far);
            return o;
        }

        // One side of it, cut flat: what lies past dot(q, n) = d (its own space, m) is gone. The triangles are
        // clipped at the cut and the hole closed with a flat face of its own (Uv2.x = 2 there, Uv.x = how deep under
        // the skin: 0 at the rim .. 1). (A first version drew everything past the cut into the face: of a small
        // piece the rim was then a tangle of folded, black triangles.) Null if hardly anything is left.
        internal static OrganShape Halve(OrganShape s, V3 n, float d)
        {
            int count = s.V.Length;
            var to = new int[count];
            var vs = new List<V3>(count);
            var ns = new List<V3>(count);
            var uv = new List<V2>(count);
            var uv2 = new List<V2>(count);
            var tris = new List<int>(s.T.Length);
            for (int i = 0; i < count; i++)
            {
                to[i] = -1;
                if (V3.Dot(s.V[i], n) > d) continue;
                to[i] = vs.Count;
                vs.Add(s.V[i]); ns.Add(s.N[i]); uv.Add(s.Uv[i]); uv2.Add(s.Uv2[i]);
            }
            if (vs.Count < count / 40) return null;
            V3 e1 = Math.Abs(n.y) < 0.9f ? V3.Cross(n, new V3(0f, 1f, 0f)) : V3.Cross(n, new V3(1f, 0f, 0f));
            e1 = e1 * (1f / e1.magnitude);
            V3 e2 = V3.Cross(n, e1);
            var cutAt = new Dictionary<long, int>();
            int Cut(int a, int b)                                // the new corner on the side from a to b
            {
                if (a > b) (a, b) = (b, a);
                long key = (long)a * count + b;
                if (cutAt.TryGetValue(key, out int have)) return have;
                float da = V3.Dot(s.V[a], n) - d, db = V3.Dot(s.V[b], n) - d, k = da / (da - db);
                var m = s.N[a] + (s.N[b] - s.N[a]) * k;
                vs.Add(s.V[a] + (s.V[b] - s.V[a]) * k);
                ns.Add(m * (1f / Math.Max(m.magnitude, 1e-5f)));
                uv.Add(new V2(s.Uv[a].x + (s.Uv[b].x - s.Uv[a].x) * k, s.Uv[a].y + (s.Uv[b].y - s.Uv[a].y) * k));
                uv2.Add(new V2(s.Uv2[a].x + (s.Uv2[b].x - s.Uv2[a].x) * k, s.Uv2[a].y + (s.Uv2[b].y - s.Uv2[a].y) * k));
                return cutAt[key] = vs.Count - 1;
            }
            var sides = new List<(float X0, float Y0, float X1, float Y1)>();      // the outline of the face
            var sideOf = new List<int>();
            float wind = 0f;
            for (int i = 0; i < s.T.Length; i += 3)
            {
                int a = s.T[i], b = s.T[i + 1], c = s.T[i + 2];
                int inside = (to[a] >= 0 ? 1 : 0) + (to[b] >= 0 ? 1 : 0) + (to[c] >= 0 ? 1 : 0);
                if (inside == 0) continue;
                if (inside == 3)
                {
                    tris.Add(to[a]); tris.Add(to[b]); tris.Add(to[c]);
                    if ((i & 63) == 0) wind += V3.Dot(V3.Cross(s.V[b] - s.V[a], s.V[c] - s.V[a]), s.N[a]);
                    continue;
                }
                // turned so that a is the odd one out
                while ((to[a] >= 0) == (to[b] >= 0) || (to[a] >= 0) == (to[c] >= 0)) { int x = a; a = b; b = c; c = x; }
                int p = Cut(a, b), q = Cut(a, c);
                if (inside == 1) { tris.Add(to[a]); tris.Add(p); tris.Add(q); }
                else { tris.Add(p); tris.Add(to[b]); tris.Add(to[c]); tris.Add(p); tris.Add(to[c]); tris.Add(q); }
                sideOf.Add(p);
                sides.Add((V3.Dot(vs[p], e1), V3.Dot(vs[p], e2), V3.Dot(vs[q], e1), V3.Dot(vs[q], e2)));
            }
            // only the lumps worth having: a cut across the folds leaves crumbs beside the piece
            var up = new int[vs.Count];
            for (int i = 0; i < up.Length; i++) up[i] = i;
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            for (int i = 0; i < tris.Count; i += 3) { int a = Root(tris[i]); up[Root(tris[i + 1])] = a; up[Root(tris[i + 2])] = a; }
            var size = new int[up.Length];
            int most = 0;
            for (int i = 0; i < up.Length; i++) most = Math.Max(most, ++size[Root(i)]);
            bool Keeps(int i) => size[Root(i)] * 4 >= most;
            int kept = 0;
            for (int i = 0; i < tris.Count; i += 3)
            {
                if (!Keeps(tris[i])) continue;
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                tris[kept++] = a; tris[kept++] = b; tris[kept++] = c;
            }
            tris.RemoveRange(kept, tris.Count - kept);
            var outline = new List<(float X0, float Y0, float X1, float Y1)>(sides.Count);
            for (int i = 0; i < sides.Count; i++) if (Keeps(sideOf[i])) outline.Add(sides[i]);
            int skinned = vs.Count;
            Cap(n, d, e1, e2, outline, wind >= 0f, vs, ns, uv, uv2, tris);
            for (int i = 0; i < skinned; i++) if (!Keeps(i)) vs[i] = vs[skinned < vs.Count ? skinned : tris[0]];      // (unused corners: out of the way)

            // its points: the organ's own, then as many more inside it as it takes to hold a small piece's shape
            var pts = new List<V3>();
            var rad = new List<float>();
            void Take(V3 q, float r, float apart)
            {
                foreach (var w in pts) if ((w - q).sqrMagnitude < apart * apart) return;
                pts.Add(q);
                rad.Add(r);
            }
            for (int i = 0; i < s.Points.Length; i++)
            {
                float off = d - V3.Dot(s.Points[i], n);
                if (off >= 0.008f) Take(s.Points[i], Math.Min(s.PointR[i], off), 0.012f);
            }
            V3 lo = new V3(1f, 1f, 1f), hi = new V3(-1f, -1f, -1f);
            foreach (var q in vs)
            {
                lo = new V3(Math.Min(lo.x, q.x), Math.Min(lo.y, q.y), Math.Min(lo.z, q.z));
                hi = new V3(Math.Max(hi.x, q.x), Math.Max(hi.y, q.y), Math.Max(hi.z, q.z));
            }
            for (int pass = 0; pass < 3 && pts.Count < 16; pass++)
            {
                float apart = pass == 0 ? 0.022f : pass == 1 ? 0.016f : 0.011f, deep = pass == 2 ? 0.0035f : 0.006f;
                for (float z = lo.z + 0.004f; z < hi.z; z += 0.006f) for (float y = lo.y + 0.004f; y < hi.y; y += 0.006f) for (float x = lo.x + 0.004f; x < hi.x; x += 0.006f)
                {
                    var q = new V3(x, y, z);
                    float off = d - V3.Dot(q, n);
                    if (pts.Count >= 20 || off < deep || !s.Skin.At(q, out float f, out _) || -f < deep) continue;
                    // near the skin or the face, so they reach to its edges
                    if (Math.Min(-f, off) < deep + 0.006f) Take(q, Math.Clamp(Math.Min(-f, off), 0.004f, 0.012f), apart);
                }
            }
            if (pts.Count < 6) return null;
            var mid = new V3(0f, 0f, 0f);
            foreach (var q in pts) mid = mid + q;
            mid = mid * (1f / pts.Count);
            var o = new OrganShape { Kind = s.Kind, Torn = s.Torn, T = tris.ToArray(), V = vs.ToArray(), N = ns.ToArray(), Uv = uv.ToArray(), Uv2 = uv2.ToArray(), Points = new V3[pts.Count], PointR = rad.ToArray() };
            for (int i = 0; i < pts.Count; i++) o.Points[i] = pts[i] - mid;
            for (int i = 0; i < o.V.Length; i++) { o.V[i] = o.V[i] - mid; o.Radius = Math.Max(o.Radius, o.V[i].magnitude); }
            o.Middle = s.Middle + mid;
            var g = s.Skin;
            var h = new SkinField { Lo = g.Lo - mid, Cell = g.Cell, Nx = g.Nx, Ny = g.Ny, Nz = g.Nz, D = new float[g.D.Length] };
            int at2 = 0;
            for (int k = 0; k < g.Nz; k++) for (int j = 0; j < g.Ny; j++) for (int i = 0; i < g.Nx; i++, at2++)
                h.D[at2] = Math.Max(g.D[at2], V3.Dot(g.Lo + new V3(i * g.Cell, j * g.Cell, k * g.Cell), n) - d);
            o.Skin = h;
            return o;
        }

        // The flat face over the cut's outline (`sides`: its sides in no order, in the cut's plane along e1, e2): a
        // grid of 2.5 mm, its edge squares trimmed to the outline (how far each corner is from it, and on which side).
        private static void Cap(V3 n, float d, V3 e1, V3 e2, List<(float X0, float Y0, float X1, float Y1)> sides, bool wind, List<V3> vs, List<V3> ns, List<V2> uv, List<V2> uv2, List<int> tris)
        {
            if (sides.Count < 3) return;
            const float c = 0.0025f, over = 0.0003f;             // (a hair over the rim: no gap shows)
            float x0 = 1f, y0 = 1f, x1 = -1f, y1 = -1f;
            foreach (var q in sides) { x0 = Math.Min(x0, Math.Min(q.X0, q.X1)); x1 = Math.Max(x1, Math.Max(q.X0, q.X1)); y0 = Math.Min(y0, Math.Min(q.Y0, q.Y1)); y1 = Math.Max(y1, Math.Max(q.Y0, q.Y1)); }
            x0 -= 1.37f * c; y0 -= 1.41f * c;
            int nx = (int)((x1 - x0) / c) + 3, ny = (int)((y1 - y0) / c) + 3;
            if (nx > 200 || ny > 200) return;
            var f = new float[nx * ny];
            for (int i = 0; i < f.Length; i++) f[i] = 1f;
            // how far from the outline: measured beside it, counted on from there
            foreach (var q in sides)
            {
                int i0 = Math.Max(0, (int)((Math.Min(q.X0, q.X1) - x0) / c) - 1), i1 = Math.Min(nx - 1, (int)((Math.Max(q.X0, q.X1) - x0) / c) + 2);
                int j0 = Math.Max(0, (int)((Math.Min(q.Y0, q.Y1) - y0) / c) - 1), j1 = Math.Min(ny - 1, (int)((Math.Max(q.Y0, q.Y1) - y0) / c) + 2);
                float ex = q.X1 - q.X0, ey = q.Y1 - q.Y0, ee = Math.Max(ex * ex + ey * ey, 1e-12f);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    float px = x0 + i * c - q.X0, py = y0 + j * c - q.Y0, k = Math.Clamp((px * ex + py * ey) / ee, 0f, 1f);
                    px -= ex * k; py -= ey * k;
                    f[j * nx + i] = Math.Min(f[j * nx + i], MathF.Sqrt(px * px + py * py));
                }
            }
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
            {
                int o = j * nx + i;
                if (i > 0) f[o] = Math.Min(f[o], f[o - 1] + c);
                if (j > 0) f[o] = Math.Min(f[o], Math.Min(f[o - nx] + c, i > 0 ? f[o - nx - 1] + 1.414f * c : 1f));
            }
            for (int j = ny - 1; j >= 0; j--) for (int i = nx - 1; i >= 0; i--)
            {
                int o = j * nx + i;
                if (i < nx - 1) f[o] = Math.Min(f[o], f[o + 1] + c);
                if (j < ny - 1) f[o] = Math.Min(f[o], Math.Min(f[o + nx] + c, i < nx - 1 ? f[o + nx + 1] + 1.414f * c : 1f));
            }
            var cross = new List<float>();
            for (int j = 0; j < ny; j++)
            {
                float y = y0 + j * c;
                cross.Clear();
                foreach (var q in sides) if (q.Y0 > y != q.Y1 > y) cross.Add(q.X0 + (y - q.Y0) / (q.Y1 - q.Y0) * (q.X1 - q.X0));
                cross.Sort();
                int at = 0;
                for (int i = 0; i < nx; i++)
                {
                    float x = x0 + i * c;
                    while (at < cross.Count && cross[at] < x) at++;
                    f[j * nx + i] = ((at & 1) == 1 ? -1f : 1f) * f[j * nx + i] - over;
                }
            }
            var made = new Dictionary<int, int>();
            int Corner(int a, int b)                             // a == b: the grid's own; else where the outline crosses between
            {
                if (a > b) (a, b) = (b, a);
                int key = a == b ? a * 3 : b == a + 1 ? a * 3 + 1 : a * 3 + 2;
                if (made.TryGetValue(key, out int have)) return have;
                float k = a == b ? 0f : f[a] / (f[a] - f[b]), ax = a % nx, ay = a / nx, bx = b % nx, by = b / nx;
                float x = x0 + (ax + (bx - ax) * k) * c, y = y0 + (ay + (by - ay) * k) * c;
                vs.Add(n * d + e1 * x + e2 * y);
                ns.Add(n);
                uv.Add(new V2(a == b ? Math.Clamp(-f[a] / 0.03f, 0f, 1f) : 0f, 0.5f));
                uv2.Add(new V2(2f, 1f));
                return made[key] = vs.Count - 1;
            }
            Span<int> ring = stackalloc int[4], poly = stackalloc int[8];
            for (int j = 0; j < ny - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int o = j * nx + i, m = 0;
                ring[0] = o; ring[1] = o + 1; ring[2] = o + nx + 1; ring[3] = o + nx;
                for (int k = 0; k < 4; k++)
                {
                    int a = ring[k], b = ring[(k + 1) & 3];
                    if (f[a] < 0f) poly[m++] = Corner(a, a);
                    if (f[a] < 0f != f[b] < 0f) poly[m++] = Corner(a, b);
                }
                for (int k = 2; k < m; k++)                      // (e1, e2, n are right-handed)
                {
                    tris.Add(poly[0]);
                    tris.Add(wind ? poly[k - 1] : poly[k]);
                    tris.Add(wind ? poly[k] : poly[k - 1]);
                }
            }
        }
        // how far from the skin, every 7 mm, with a margin round it
        private static SkinField FieldOf(Func<V3, float> f, V3 lo, V3 hi, V3 mid)
        {
            const float c = 0.7f;
            lo = lo - new V3(2.2f, 2.2f, 2.2f);
            hi = hi + new V3(2.2f, 2.2f, 2.2f);
            var s = new SkinField { Lo = (lo - mid) * 0.01f, Cell = c * 0.01f, Nx = (int)((hi.x - lo.x) / c) + 2, Ny = (int)((hi.y - lo.y) / c) + 2, Nz = (int)((hi.z - lo.z) / c) + 2 };
            s.D = new float[s.Nx * s.Ny * s.Nz];
            int o = 0;
            for (int k = 0; k < s.Nz; k++) for (int j = 0; j < s.Ny; j++) for (int i = 0; i < s.Nx; i++)
                s.D[o++] = f(new V3(lo.x + i * c, lo.y + j * c, lo.z + k * c)) * 0.01f;
            return s;
        }

        // What the shots took out of it, in the organ's plan (< 0 = gone). 1: a channel right through and a bite
        // off one side. 2: one end gone altogether, and a channel through what is left.
        private static Func<V3, float> Wreck(OrganKind kind, int wreck, V3 lo, V3 hi)
        {
            var r = new Random(911 + (int)kind * 37 + wreck * 101);
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            var c = (lo + hi) * 0.5f;
            var e = (hi - lo) * 0.5f;
            // along its longest side, and two ways across
            bool isX = e.x >= e.y && e.x >= e.z, isZ = !isX && e.z > e.y;
            V3 l = isX ? new V3(1f, 0f, 0f) : isZ ? new V3(0f, 0f, 1f) : new V3(0f, 1f, 0f);
            V3 w = isX ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f), q = isZ ? new V3(0f, 1f, 0f) : new V3(0f, 0f, 1f);
            float len = isX ? e.x : isZ ? e.z : e.y, wide = isX ? e.y : e.x, across = isZ ? e.y : e.z, thick = Math.Min(wide, across);
            float end = r.Next(2) == 0 ? 1f : -1f;
            // (the brain's stem, the heart's point and the like may go: the bigger lump is what is kept)
            float noise = 0.16f * thick + 0.35f;
            float Rag(V3 p) => noise * ((Noise(p.x * 0.75f + 31f, p.y * 0.75f, p.z * 0.75f) - 0.5f) * 1.5f + (Noise(p.x * 1.9f, p.y * 1.9f + 17f, p.z * 1.9f) - 0.5f) * 0.8f);
            if (wreck == 1)
            {
                var a = c + l * (len * F(0.02f, 0.3f) * -end) + w * (wide * F(-0.2f, 0.2f));
                var way = q + w * F(-0.5f, 0.5f) + l * F(-0.4f, 0.4f);
                V3 from = a - way * (across * 1.8f), to = a + way * (across * 1.8f);
                float ra = thick * F(0.16f, 0.2f), rb = thick * F(0.26f, 0.34f);               // wider where it comes out
                var b = c + l * (len * 0.72f * end) + w * (wide * F(0.45f, 0.7f) * (r.Next(2) == 0 ? 1f : -1f)) + q * (across * F(-0.3f, 0.3f));
                float br = thick * F(0.62f, 0.74f);
                return p => Math.Min(Tube(p, from.x, from.y, from.z, to.x, to.y, to.z, ra, rb), Ell(p, b.x, b.y, b.z, br * 1.15f, br, br * 1.2f)) + Rag(p);
            }
            else
            {
                var n = l * end + w * F(-0.55f, 0.55f) + q * F(-0.4f, 0.4f);
                n = n * (1f / n.magnitude);
                float off = len * F(0.04f, 0.16f);
                var a = c - l * (len * 0.42f * end) + w * (wide * F(-0.25f, 0.25f));
                var way = q + w * F(-0.6f, 0.6f);
                V3 from = a - way * (across * 1.8f), to = a + way * (across * 1.8f);
                float ra = thick * F(0.14f, 0.2f), rb = thick * F(0.24f, 0.32f);
                return p => Math.Min(off - V3.Dot(p - c, n) + 1.5f * Rag(p), Tube(p, from.x, from.y, from.z, to.x, to.y, to.z, ra, rb) + Rag(p));
            }
        }

        // only the biggest lump is kept (bits the shots cut loose are gone)
        private static void OnePiece(List<V3> verts, List<int> tris)
        {
            var up = new int[verts.Count];
            for (int i = 0; i < up.Length; i++) up[i] = i;
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = Root(tris[i]);
                up[Root(tris[i + 1])] = a;
                up[Root(tris[i + 2])] = a;
            }
            var count = new int[up.Length];
            int best = 0;
            for (int i = 0; i < up.Length; i++) { int q = Root(i); if (++count[q] > count[best]) best = q; }
            var to = new int[up.Length];
            int n = 0;
            for (int i = 0; i < up.Length; i++)
            {
                if (Root(i) != best) { to[i] = -1; continue; }
                verts[n] = verts[i];
                to[i] = n++;
            }
            verts.RemoveRange(n, verts.Count - n);
            int m = 0;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                if (to[tris[i]] < 0) continue;
                tris[m] = to[tris[i]]; tris[m + 1] = to[tris[i + 1]]; tris[m + 2] = to[tris[i + 2]];
                m += 3;
            }
            tris.RemoveRange(m, tris.Count - m);
        }

        // ---------------------------------------------------------------- the organs (cm)

        private static float Brain(V3 p)
        {
            var q = new V3(Math.Abs(p.x), p.y, p.z);
            // the two halves: wide over the ears, narrower in front, with the temporal lobes tucked under
            float d = Ell(q, 1.5f, 1.0f, -0.3f, 5.1f, 4.7f, 8.4f);
            d = U(d, Ell(q, 3.0f, 1.3f, -2.4f, 3.9f, 4.3f, 5.4f), 1.6f);
            d = U(d, Ell(q, 1.7f, 0.6f, 5.2f, 3.3f, 3.5f, 3.3f), 1.5f);
            float temporal = U(Tube(q, 4.3f, -2.45f, 3.9f, 4.5f, -2.3f, -0.4f, 1.75f, 2.15f), Tube(q, 4.5f, -2.3f, -0.4f, 3.7f, -1.5f, -4.6f, 2.15f, 1.7f), 0.8f);
            d = U(d, temporal, 0.42f);
            // the cleft between them, down to what joins them in the middle
            d = Cut(d, Math.Max(q.x - 0.11f, 0.9f - p.y - 0.045f * p.z * p.z), 0.75f);
            d = U(d, Cerebellum(p), 0.3f);
            d = U(d, Stem(p), 0.7f);
            return d;
        }
        private static float Cerebellum(V3 p)
        {
            var q = new V3(Math.Abs(p.x), p.y, p.z);
            return U(Ell(q, 2.45f, -3.75f, -5.0f, 2.8f, 2.05f, 2.55f), Ell(p, 0f, -3.6f, -5.2f, 1.5f, 1.8f, 2.1f), 0.5f);
        }
        private static float Stem(V3 p)
        {
            float d = U(Ell(p, 0f, -4.0f, -1.5f, 1.65f, 1.6f, 1.45f), Tube(p, 0f, -2.2f, -1.2f, 0f, -8.1f, -3.1f, 1.35f, 0.82f), 0.8f);
            // torn off at its lower end
            return d + 0.28f * Step01(-6.6f, -8.2f, p.y) * (Noise(p.x * 3.1f, p.y * 3.1f, p.z * 3.1f) - 0.4f) * 2f;
        }

        private static float Heart(V3 p)
        {
            // the ventricles: an egg leaning to his left and forward, coming to a blunt point
            float u = p.x * 0.90f + (p.y - 1f) * 0.40f, w = -p.x * 0.40f + (p.y - 1f) * 0.90f, t = p.z - 0.25f - 0.16f * (1.5f - w);
            float slim = 1.06f - 0.40f * Step01(1.5f, -6.2f, w);
            float d = Ell(new V3(u / slim, w, t / slim), 0f, -1.2f, 0f, 3.75f, 5.1f, 3.35f) * 0.85f;
            d = U(d, Ell(p, -1.7f, -0.2f, 1.5f, 2.6f, 3.4f, 2.2f), 0.7f);
            d = U(d, U(Ell(p, -2.5f, 3.0f, -0.7f, 1.9f, 1.8f, 1.7f), Ell(p, 2.1f, 3.3f, -1.3f, 1.9f, 1.5f, 1.6f), 0.5f), 0.45f);               // the atria
            d = Pipe(d, p, -0.2f, 2.8f, -0.1f, -0.5f, 6.9f, -0.2f, 1.4f, 1.25f, 0.34f, 1.9f, 0.4f);       // aorta
            d = Pipe(d, p, 0.9f, 2.6f, 1.5f, 1.9f, 5.9f, 0.5f, 1.35f, 1.15f, 0.32f, 1.7f, 0.4f);         // pulmonary trunk
            d = Pipe(d, p, -2.7f, 3.4f, -0.6f, -2.9f, 6.4f, -0.7f, 0.95f, 0.9f, 0.28f, 1.5f, 0.35f);     // vena cava
            return d;
        }

        private static float Liver(V3 p)
        {
            // the big lobe on his right, thinning out to the left one; flat and hollow underneath
            float d = U(Ell(p, -4.4f, -0.6f, -0.3f, 7.4f, 7.4f, 6.2f), Ell(p, 4.4f, 2.3f, 0.6f, 7.8f, 2.8f, 4.4f), 3.6f);
            float under = 0.16f * p.x - 0.80f * p.y - 0.56f * p.z;
            d = And(d, under - 1.5f, 0.9f);
            d = Cut(d, Ell(p, -1.0f, -6.0f, -4.2f, 5.6f, 4.0f, 4.4f), 1.6f);
            d = Cut(d, Tube(p, 1.4f, -2.4f, 6.2f, 1.5f, 3.2f, 6.4f, 0.75f, 0.35f), 0.9f);                // the notch between the lobes
            d = d + 0.12f * (Noise(p.x * 0.55f, p.y * 0.55f, p.z * 0.55f) - 0.5f);
            d = U(d, Gall(p), 0.25f);
            d = Pipe(d, p, 0.2f, -0.6f, -2.2f, 1.2f, -3.9f, -3.9f, 0.85f, 0.72f, 0.26f, 1.2f, 0.5f);     // its big vein, torn
            return d;
        }
        private static float Gall(V3 p) => U(Ell(p, -2.9f, -4.1f, 3.5f, 1.25f, 1.25f, 1.75f), Tube(p, -2.7f, -3.6f, 2.4f, -1.4f, -2.4f, -0.8f, 0.85f, 0.4f), 0.5f);

        private static float Stomach(V3 p)
        {
            // a soft bag: the dome up on his left, the J of its body, out to the bowel on his right
            var q = new V3(p.x, p.y, p.z / 0.74f);
            float d = Ell(q, 3.5f, 5.4f, 0f, 3.9f, 3.7f, 3.8f);
            d = U(d, Tube(q, 3.8f, 4.2f, 0f, 3.1f, -1.2f, 0.3f, 3.85f, 3.35f), 1.6f);
            d = U(d, Tube(q, 3.1f, -1.2f, 0.3f, 0.3f, -4.3f, 0.5f, 3.35f, 2.6f), 1.4f);
            d = U(d, Tube(q, 0.3f, -4.3f, 0.5f, -3.8f, -3.7f, 0.2f, 2.6f, 1.45f), 1.1f);
            d = d + 0.35f * (Noise(p.x * 0.42f + 7f, p.y * 0.42f, p.z * 0.42f) - 0.5f);
            d = U(d, Omentum(p), 0.35f);
            d = Pipe(d, p, 1.6f, 5.6f, 0f, 0.5f, 9.6f, -0.3f, 1.35f, 1.0f, 0.36f, 1.7f, 0.7f);           // gullet
            d = Pipe(d, p, -3.4f, -3.7f, 0.2f, -7.2f, -5.1f, -0.2f, 1.4f, 1.25f, 0.36f, 1.9f, 0.6f);     // start of the bowel
            return d;
        }
        // the fat hanging off its outer curve
        private static float Omentum(V3 p)
        {
            float a = Tube(p, 7.2f, 3.2f, 0.2f, 6.2f, -2.2f, 0.4f, 0.5f, 0.85f), b = Tube(p, 6.2f, -2.2f, 0.4f, 2.9f, -6.2f, 0.6f, 0.85f, 0.9f), c = Tube(p, 2.9f, -6.2f, 0.6f, -1.2f, -6.6f, 0.5f, 0.9f, 0.55f);
            return Math.Min(a, Math.Min(b, c)) - 0.55f * (Noise(p.x * 1.25f, p.y * 1.25f + 3f, p.z * 1.25f) - 0.25f);
        }

        private static float LungL(V3 p)
        {
            float d = LungBody(p);
            d = Cut(d, Ell(p, -3.9f, -3.0f, 4.6f, 3.6f, 4.4f, 3.6f), 1.2f);                              // where the heart lies
            float oblique = 0.60f * p.y + 0.80f * p.z - 0.6f + 0.35f * MathF.Sin(p.x * 0.6f);
            d = Cut(d, Math.Max(Math.Abs(oblique) - 0.20f, -d - 1.1f), 0.75f);
            return LungRoot(d, p);
        }
        private static float LungR(V3 p)
        {
            var q = new V3(-p.x, p.y, p.z);
            float d = LungBody(q);
            d = Cut(d, Ell(q, -4.4f, -3.0f, 3.6f, 3.0f, 3.8f, 3.2f), 1.2f);
            float oblique = 0.60f * p.y + 0.80f * p.z - 0.2f + 0.35f * MathF.Sin(p.x * 0.6f);
            float level = p.y - 1.6f + 0.25f * MathF.Sin(p.x * 0.8f);
            float groove = Math.Min(Math.Abs(oblique) - 0.20f, Math.Max(Math.Abs(level) - 0.20f, -oblique));
            d = Cut(d, Math.Max(groove, -d - 1.1f), 0.75f);
            return LungRoot(d, q);
        }
        // pointed at the top, hollow below, flat on the inner side; a little fallen in, as out of the chest
        private static float LungBody(V3 p)
        {
            float k = 1.10f - 0.50f * Step01(-4f, 10.5f, p.y);
            float d = Ell(new V3(p.x / k, p.y, p.z / k), 0f, 0f, 0f, 4.7f, 9.9f, 6.2f) * (0.75f * k + 0.2f);
            d = And(d, -p.x - 2.9f, 1.8f);
            d = Cut(d, Ell(p, 0.6f, -12.4f, 0.2f, 6.4f, 5.6f, 7.6f), 0.9f);
            return d + 0.30f * (Noise(p.x * 0.8f, p.y * 0.8f, p.z * 0.8f) - 0.5f) + 0.12f * (Noise(p.x * 2.1f, p.y * 2.1f, p.z * 2.1f) - 0.5f);
        }
        private static float LungRoot(float d, V3 q)
        {
            d = Pipe(d, q, -2.2f, 1.2f, -0.9f, -5.2f, 2.5f, -1.2f, 0.95f, 0.85f, 0.28f, 1.6f, 0.5f);     // its airway
            return Pipe(d, q, -2.2f, -0.3f, -0.2f, -4.4f, -0.5f, -0.1f, 0.75f, 0.65f, 0.24f, 1.2f, 0.5f); // and vein
        }

        private static float KidneyL(V3 p) => Kidney(p);
        private static float KidneyR(V3 p) => Kidney(new V3(-p.x, p.y, p.z));
        private static float Kidney(V3 p)
        {
            // a bean, hollow on the inner side
            var q = new V3(p.x + 0.085f * p.y * p.y, p.y, p.z);
            float d = Ell(q, 1.1f, 0f, 0f, 2.55f, 5.6f, 2.05f) * 0.8f;
            d = Cut(d, Ell(p, -2.3f, 0.1f, 0f, 1.7f, 1.9f, 1.3f), 1.3f);
            d = d + 0.07f * (Noise(p.x * 0.9f, p.y * 0.9f, p.z * 0.9f) - 0.5f);
            d = U(d, KidneyFat(p), 0.3f);
            d = Pipe(d, p, -0.9f, 0.7f, 0f, -4.6f, 1.1f, 0.3f, 0.62f, 0.55f, 0.24f, 1.1f, 0.3f);         // its vessels
            return U(d, Tube(p, -1.1f, -0.6f, 0f, -3.0f, -6.2f, 0.5f, 0.44f, 0.3f), 0.4f);               // the ureter
        }
        private static float KidneyFat(V3 p) => Ell(p, -1.5f, 0.1f, 0f, 1.15f, 1.9f, 1.25f) - 0.4f * (Noise(p.x * 1.9f, p.y * 1.9f, p.z * 1.9f) - 0.35f);

        private static float Spleen(V3 p)
        {
            var q = new V3(p.x + 0.055f * p.y * p.y, p.y, p.z);
            float d = Ell(q, 0.9f, 0f, 0f, 2.9f, 6.1f, 2.4f) * 0.85f;
            d = Cut(d, Ell(p, -4.0f, 0f, -1.0f, 3.5f, 7.0f, 2.8f), 1.0f);
            d = Cut(d, Tube(p, 1.6f, 2.6f, 3.4f, 3.6f, 3.0f, 1.6f, 0.4f, 0.4f), 0.7f);                   // the nicks in its edge
            d = Cut(d, Tube(p, 1.8f, 0.2f, 3.5f, 3.9f, 0.4f, 1.6f, 0.35f, 0.35f), 0.7f);
            return Pipe(d, p, -0.2f, 0.3f, -0.4f, -3.9f, 0.9f, 0.2f, 0.66f, 0.55f, 0.24f, 1.1f, 0.4f);
        }

        // second: the organ's other tissue there (brain: cerebellum; heart, stomach, kidneys: fat; liver:
        // gall bladder; lungs: the airway's gristle). torn: 1 at the raw ends of what held it in him.
        private static void Paint(OrganKind k, V3 p, out float second, out float torn)
        {
            second = 0f;
            torn = 0f;
            switch (k)
            {
                case OrganKind.Brain:
                    second = 1f - Step01(0.05f, 0.35f, Cerebellum(p));
                    torn = Step01(-6.9f, -7.9f, p.y);
                    if (Stem(p) < 0.12f && second < 0.5f) second = 0.5f;            // the stem: paler, no folds
                    break;
                case OrganKind.Heart:
                {
                    // fat in the grooves: round between atria and ventricles, and down the front
                    float ring = Math.Abs(p.y - 2.25f - 0.20f * p.x) - 0.16f - 0.95f * (Noise(p.x * 0.9f, p.y * 0.9f, p.z * 0.9f) - 0.35f);
                    float down = Math.Max(Math.Abs(p.x - 0.75f + 0.30f * p.y - 0.2f * MathF.Sin(p.y * 1.3f)) - 0.10f - 0.75f * (Noise(p.x * 1.2f, p.y * 0.8f, p.z * 1.2f) - 0.35f), -p.z + 0.4f);
                    second = 1f - Step01(0f, 0.4f, Math.Min(ring, Math.Max(down, p.y - 2.4f)));
                    second *= 1f - Step01(3.4f, 4.4f, p.y);
                    torn = Math.Max(Step01(6.2f, 6.7f, p.y - 0.1f * p.x) * (Math.Abs(p.x + 0.5f) < 1.7f ? 1f : 0f), Math.Max(p.x > 1.2f ? Step01(5.2f, 5.7f, p.y) : 0f, p.x < -1.9f ? Step01(5.8f, 6.2f, p.y) : 0f));
                    break;
                }
                case OrganKind.Liver:
                    second = 1f - Step01(0.02f, 0.25f, Gall(p));
                    torn = Near(p, 1.2f, -3.9f, -3.9f, 1.3f);
                    break;
                case OrganKind.Stomach:
                    second = 1f - Step01(0.0f, 0.35f, Omentum(p));
                    torn = Math.Max(Near(p, 0.5f, 9.6f, -0.3f, 1.4f), Near(p, -7.2f, -5.1f, -0.2f, 1.6f));
                    break;
                case OrganKind.LungL:
                case OrganKind.LungR:
                {
                    var q = k == OrganKind.LungL ? p : new V3(-p.x, p.y, p.z);
                    second = 1f - Step01(0.05f, 0.3f, Tube(q, -2.6f, 1.35f, -0.95f, -5.2f, 2.5f, -1.2f, 0.95f, 0.85f));
                    torn = Math.Max(Near(q, -5.2f, 2.5f, -1.2f, 1.1f), Near(q, -4.4f, -0.5f, -0.1f, 0.9f));
                    break;
                }
                case OrganKind.KidneyL:
                case OrganKind.KidneyR:
                {
                    var q = k == OrganKind.KidneyL ? p : new V3(-p.x, p.y, p.z);
                    second = 1f - Step01(0.02f, 0.3f, KidneyFat(q));
                    torn = Math.Max(Near(q, -4.6f, 1.1f, 0.3f, 0.9f), Near(q, -3.0f, -6.2f, 0.5f, 0.6f));
                    break;
                }
                case OrganKind.Spleen:
                    torn = Near(p, -3.9f, 0.9f, 0.2f, 1f);
                    break;
            }
        }

        // ---------------------------------------------------------------- distance field pieces

        private static float Step01(float a, float b, float x)
        {
            float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }
        private static float Near(V3 p, float x, float y, float z, float r)
        {
            float d = MathF.Sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y) + (p.z - z) * (p.z - z));
            return 1f - Step01(r * 0.75f, r * 1.1f, d);
        }
        private static float Ell(V3 p, float cx, float cy, float cz, float rx, float ry, float rz)
        {
            float a = (p.x - cx) / rx, b = (p.y - cy) / ry, c = (p.z - cz) / rz;
            float k0 = MathF.Sqrt(a * a + b * b + c * c);
            if (k0 < 1e-3f) return -Math.Min(rx, Math.Min(ry, rz));
            float u = a / rx, v = b / ry, w = c / rz;
            return k0 * (k0 - 1f) / MathF.Sqrt(u * u + v * v + w * w);
        }
        private static float Tube(V3 p, float ax, float ay, float az, float bx, float by, float bz, float ra, float rb)
        {
            float dx = bx - ax, dy = by - ay, dz = bz - az, px = p.x - ax, py = p.y - ay, pz = p.z - az;
            float h = Math.Clamp((px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz), 0f, 1f);
            px -= dx * h; py -= dy * h; pz -= dz * h;
            return MathF.Sqrt(px * px + py * py + pz * pz) - (ra + (rb - ra) * h);
        }
        // joined, with a fillet k wide
        private static float U(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Min(a, b) - h * h * k * 0.25f;
        }
        private static float And(float a, float b, float k) => -U(-a, -b, k);
        private static float Cut(float a, float b, float k) => -U(-a, b, k);
        // a vessel from a to b, open at b: joined on, then bored out `depth` down from its ragged end
        private static float Pipe(float d, V3 p, float ax, float ay, float az, float bx, float by, float bz, float ra, float rb, float wall, float depth, float k)
        {
            float lx = bx - ax, ly = by - ay, lz = bz - az, l = MathF.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= l; ly /= l; lz /= l;
            float along = (p.x - ax) * lx + (p.y - ay) * ly + (p.z - az) * lz;
            float rag = 0.5f * (Noise(p.x * 1.6f, p.y * 1.6f, p.z * 1.6f) - 0.5f);
            float tube = And(Tube(p, ax, ay, az, bx + lx * 2f, by + ly * 2f, bz + lz * 2f, ra, rb), along - l + rag, 0.18f);
            d = U(d, tube, k);
            if (along < l - depth - 1.5f) return d;
            float bore = Tube(p, bx - lx * depth, by - ly * depth, bz - lz * depth, bx + lx * 3f, by + ly * 3f, bz + lz * 3f, (rb - wall) * 0.8f, rb - wall);
            return Cut(d, bore, 0.2f);
        }

        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
        private static float Noise(float x, float y, float z)
        {
            int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y), k = (int)MathF.Floor(z);
            x -= i; y -= j; z -= k;
            x = x * x * (3f - 2f * x); y = y * y * (3f - 2f * y); z = z * z * (3f - 2f * z);
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(Hash(i, j, k), Hash(i + 1, j, k), x), L(Hash(i, j + 1, k), Hash(i + 1, j + 1, k), x), y),
                     L(L(Hash(i, j, k + 1), Hash(i + 1, j, k + 1), x), L(Hash(i, j + 1, k + 1), Hash(i + 1, j + 1, k + 1), x), y), z);
        }

        // ---------------------------------------------------------------- field to mesh

        // Surface nets: one vertex in every lattice box the skin passes through, joined across every
        // lattice edge that crosses it. Boxes far from the skin are skipped by a coarse look first.
        private static void Net(Func<V3, float> f, V3 lo, V3 hi, float cell, List<V3> verts, List<int> tris)
        {
            const int B = 4;
            int nx = ((int)MathF.Ceiling((hi.x - lo.x) / cell) + B) / B * B + 1, ny = ((int)MathF.Ceiling((hi.y - lo.y) / cell) + B) / B * B + 1, nz = ((int)MathF.Ceiling((hi.z - lo.z) / cell) + B) / B * B + 1;
            var d = new float[nx * ny * nz];
            int At(int i, int j, int k) => (k * ny + j) * nx + i;
            float skip = cell * B * 1.4f;
            var done = new bool[nx * ny * nz];
            for (int k = 0; k < nz; k += B) for (int j = 0; j < ny; j += B) for (int i = 0; i < nx; i += B)
            {
                int c = At(i, j, k);
                d[c] = f(new V3(lo.x + i * cell, lo.y + j * cell, lo.z + k * cell));
                done[c] = true;
            }
            for (int k = 0; k < nz - 1; k += B) for (int j = 0; j < ny - 1; j += B) for (int i = 0; i < nx - 1; i += B)
            {
                // a block whose corners are all far in or all far out holds no skin
                float least = float.MaxValue, sum = 0f;
                for (int q = 0; q < 8; q++)
                {
                    float w = d[At(i + (q & 1) * B, j + ((q >> 1) & 1) * B, k + (q >> 2) * B)];
                    least = Math.Min(least, Math.Abs(w));
                    sum += w > 0f ? 1f : -1f;
                }
                bool empty = least > skip && Math.Abs(sum) > 7.5f;
                for (int kk = k; kk <= k + B; kk++) for (int jj = j; jj <= j + B; jj++) for (int ii = i; ii <= i + B; ii++)
                {
                    int c = At(ii, jj, kk);
                    if (done[c]) continue;
                    if (empty) { if (d[c] == 0f) d[c] = sum > 0f ? skip : -skip; continue; }       // (a fuller look by a neighbour wins)
                    d[c] = f(new V3(lo.x + ii * cell, lo.y + jj * cell, lo.z + kk * cell));
                    done[c] = true;
                }
            }
            var id = new int[nx * ny * nz];
            for (int i = 0; i < id.Length; i++) id[i] = -1;
            for (int k = 0; k < nz - 1; k++) for (int j = 0; j < ny - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int c = At(i, j, k), mask = 0;
                for (int q = 0; q < 8; q++) if (d[c + (q & 1) + ((q >> 1) & 1) * nx + (q >> 2) * nx * ny] < 0f) mask |= 1 << q;
                if (mask == 0 || mask == 255) continue;
                float sx = 0f, sy = 0f, sz = 0f;
                int m = 0;
                for (int a = 0; a < 8; a++) for (int ax = 0; ax < 3; ax++)
                {
                    int b = a | (1 << ax);
                    if (b == a || ((mask >> a) & 1) == ((mask >> b) & 1)) continue;
                    float da = d[c + (a & 1) + ((a >> 1) & 1) * nx + (a >> 2) * nx * ny], db = d[c + (b & 1) + ((b >> 1) & 1) * nx + (b >> 2) * nx * ny];
                    float t = da / (da - db);
                    sx += (a & 1) + (ax == 0 ? t : 0f);
                    sy += ((a >> 1) & 1) + (ax == 1 ? t : 0f);
                    sz += (a >> 2) + (ax == 2 ? t : 0f);
                    m++;
                }
                id[c] = verts.Count;
                verts.Add(new V3(lo.x + (i + sx / m) * cell, lo.y + (j + sy / m) * cell, lo.z + (k + sz / m) * cell));
            }
            void Quad(int a, int b, int c, int e, bool turn)
            {
                if (a < 0 || b < 0 || c < 0 || e < 0) return;
                if (turn) { int x = b; b = e; e = x; }
                // the shorter diagonal
                if ((verts[a] - verts[c]).sqrMagnitude <= (verts[b] - verts[e]).sqrMagnitude) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(e); }
                else { tris.Add(b); tris.Add(c); tris.Add(e); tris.Add(b); tris.Add(e); tris.Add(a); }
            }
            for (int k = 1; k < nz - 1; k++) for (int j = 1; j < ny - 1; j++) for (int i = 1; i < nx - 1; i++)
            {
                int c = At(i, j, k);
                bool inside = d[c] < 0f;
                if (inside != d[c + 1] < 0f) Quad(id[At(i, j - 1, k - 1)], id[At(i, j, k - 1)], id[c], id[At(i, j - 1, k)], !inside);
                if (inside != d[c + nx] < 0f) Quad(id[At(i - 1, j, k - 1)], id[At(i - 1, j, k)], id[c], id[At(i, j, k - 1)], !inside);
                if (inside != d[c + nx * ny] < 0f) Quad(id[At(i - 1, j - 1, k)], id[At(i, j - 1, k)], id[c], id[At(i - 1, j, k)], !inside);
            }
        }

        private static void Neighbours(int n, int[] t, out int[] first, out int[] near)
        {
            var sets = new List<int>[n];
            for (int i = 0; i < n; i++) sets[i] = new List<int>(8);
            void Add(int a, int b) { if (!sets[a].Contains(b)) sets[a].Add(b); }
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Add(t[i], t[i + 1]); Add(t[i + 1], t[i]);
                Add(t[i + 1], t[i + 2]); Add(t[i + 2], t[i + 1]);
                Add(t[i + 2], t[i]); Add(t[i], t[i + 2]);
            }
            first = new int[n + 1];
            for (int i = 0; i < n; i++) first[i + 1] = first[i] + sets[i].Count;
            near = new int[first[n]];
            for (int i = 0; i < n; i++) sets[i].CopyTo(near, first[i]);
        }

        // evens the vertices out and puts them back on the skin, a few times
        private static void Relax(Func<V3, float> f, V3[] v, int[] first, int[] near, float cell)
        {
            var w = new V3[v.Length];
            float e = cell * 0.25f;
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < v.Length; i++)
                {
                    int a = first[i], b = first[i + 1];
                    if (b == a) { w[i] = v[i]; continue; }
                    var s = new V3(0f, 0f, 0f);
                    for (int q = a; q < b; q++) s = s + v[near[q]];
                    w[i] = v[i] * 0.5f + s * (0.5f / (b - a));
                }
                for (int i = 0; i < v.Length; i++)
                {
                    var p = w[i];
                    float d = f(p);
                    var g = new V3(f(new V3(p.x + e, p.y, p.z)) - d, f(new V3(p.x, p.y + e, p.z)) - d, f(new V3(p.x, p.y, p.z + e)) - d);
                    float g2 = g.sqrMagnitude;
                    if (g2 > 1e-12f)
                    {
                        var step = g * (d * e / g2);
                        float l = step.magnitude;
                        if (l > cell * 0.6f) step = step * (cell * 0.6f / l);
                        p = p - step;
                    }
                    v[i] = p;
                }
            }
        }

        private static V3[] Normals(V3[] v, int[] t)
        {
            var n = new V3[v.Length];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var c = V3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                n[t[i]] = n[t[i]] + c; n[t[i + 1]] = n[t[i + 1]] + c; n[t[i + 2]] = n[t[i + 2]] + c;
            }
            for (int i = 0; i < n.Length; i++)
            {
                float m = n[i].magnitude;
                n[i] = m > 1e-12f ? n[i] * (1f / m) : new V3(0f, 1f, 0f);
            }
            return n;
        }

        // Winding folds grown on the surface itself: noise, over and over blurred a little less a blur
        // a little wider, so only ridges of one width survive; they meet into a maze. -1 groove .. 1 ridge.
        // Leaning a little more to ridges as it goes (bias), which thins the grooves; from the start it
        // would end in pits instead of a maze.
        private static float[] Folds(int[] first, int[] near, int n, int seed, int inner, int outer, int rounds, float bias, float biasEnd)
        {
            var r = new Random(seed);
            var s = new float[n];
            var a = new float[n];
            var b = new float[n];
            var t = new float[n];
            for (int i = 0; i < n; i++) s[i] = (float)r.NextDouble() * 2f - 1f;
            void Blur(float[] from, float[] to, int times)
            {
                Array.Copy(from, to, n);
                for (int k = 0; k < times; k++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int p = first[i], q = first[i + 1];
                        float m = 0f;
                        for (int j = p; j < q; j++) m += to[near[j]];
                        t[i] = q > p ? 0.4f * to[i] + 0.6f * m / (q - p) : to[i];
                    }
                    Array.Copy(t, to, n);
                }
            }
            for (int round = 0; round < rounds; round++)
            {
                Blur(s, a, inner);
                Blur(a, b, outer);
                double sum = 0;
                for (int i = 0; i < n; i++) { b[i] = a[i] - b[i]; sum += b[i] * b[i]; }
                float gain = 1.7f / MathF.Max(1e-6f, MathF.Sqrt((float)(sum / n)));
                float lean = bias + (biasEnd - bias) * Math.Clamp((round - rounds * 0.6f) / (rounds * 0.3f), 0f, 1f);
                for (int i = 0; i < n; i++) s[i] = MathF.Tanh(gain * b[i] + lean);
            }
            Blur(s, a, 1);
            return a;
        }

        // Points spread as evenly as they go, each a way in under the skin (never nearer the far side)
        private static void PickPoints(Func<V3, float> f, V3[] v, V3[] nor, int count, OrganKind kind, OrganShape s, float most = 0f)
        {
            float deep = kind == OrganKind.KidneyL || kind == OrganKind.KidneyR || kind == OrganKind.Spleen ? 1.3f : kind == OrganKind.Heart ? 1.6f : 2.0f, step = 0.25f;
            // (small blobs: else they all meet in its middle plane, and nothing holds it up)
            if (most > 0f) { deep = most; step = most * 0.2f; }
            var cand = new List<V3>();
            var rad = new List<float>();
            int stride = Math.Max(1, v.Length / 1500);
            for (int i = 0; i < v.Length; i += stride)
            {
                // in along the normal while it gets deeper
                float best = 0f, at = 0f;
                for (float d = step; d <= deep * 1.001f; d += step)
                {
                    float g = -f(v[i] - nor[i] * d);
                    if (g <= best + step * 0.2f) break;
                    best = g; at = d;
                }
                if (best < (most > 0f ? most * 0.5f : 0.35f)) continue;                         // a vessel, a thin edge
                cand.Add(v[i] - nor[i] * at);
                rad.Add(Math.Min(best, deep));
            }
            var pick = new List<int>();
            var gap = new float[cand.Count];
            for (int i = 0; i < gap.Length; i++) gap[i] = float.MaxValue;
            int next = 0;
            for (int i = 1; i < cand.Count; i++) if (cand[i].y < cand[next].y) next = i;
            while (pick.Count < count && pick.Count < cand.Count)
            {
                pick.Add(next);
                int far = 0;
                for (int i = 0; i < cand.Count; i++)
                {
                    gap[i] = Math.Min(gap[i], (cand[i] - cand[next]).sqrMagnitude);
                    if (gap[i] > gap[far]) far = i;
                }
                next = far;
            }
            s.Points = new V3[pick.Count];
            s.PointR = new float[pick.Count];
            for (int i = 0; i < pick.Count; i++) { s.Points[i] = cand[pick[i]]; s.PointR[i] = rad[pick[i]]; }
        }
    }
}
