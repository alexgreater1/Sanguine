using System;

// (0.6.4) A soft body for one organ: a dozen or two points that keep to a shape (Mueller's shape matching
// with bends and twists). Each step the pose closest to where the points are is found (turn, stretch,
// bend, twist: nine vectors), eased back towards the plain turned shape, and the points spring to it.
// Every point finds the floor, walls and bodies for itself with rays, so an organ slumps over an edge.
// No Unity objects and no Rigidbody (nothing for the ragdolls to trip over). Needs only V3 and a ray,
// so it also runs in a test project.
namespace CarlFlow
{
    internal delegate bool SoftRay(V3 from, V3 dir, float len, out V3 at, out V3 n);

    // How far a point is from an organ's skin (m, < 0 = inside), on a lattice in the organ's own space: made
    // once with its shape, so two organs can tell exactly where they touch.
    internal sealed class SkinField
    {
        internal V3 Lo;
        internal float Cell;
        internal int Nx, Ny, Nz;
        internal float[] D;

        internal bool At(V3 q, out float d, out V3 up)
        {
            d = 1f;
            up = default;
            float x = (q.x - Lo.x) / Cell, y = (q.y - Lo.y) / Cell, z = (q.z - Lo.z) / Cell;
            if (!(x >= 0f && y >= 0f && z >= 0f && x < Nx - 1 && y < Ny - 1 && z < Nz - 1)) return false;
            int i = (int)x, j = (int)y, k = (int)z, o = (k * Ny + j) * Nx + i, sy = Nx, sz = Nx * Ny;
            x -= i; y -= j; z -= k;
            float a = D[o], b = D[o + 1], c = D[o + sy], e = D[o + sy + 1], f = D[o + sz], g = D[o + sz + 1], h = D[o + sz + sy], m = D[o + sz + sy + 1];
            float ab = a + (b - a) * x, ce = c + (e - c) * x, fg = f + (g - f) * x, hm = h + (m - h) * x;
            float lo = ab + (ce - ab) * y, hi = fg + (hm - fg) * y;
            d = lo + (hi - lo) * z;
            up = new V3(((b - a) * (1f - y) + (e - c) * y) * (1f - z) + ((g - f) * (1f - y) + (m - h) * y) * z,
                        (ce - ab) * (1f - z) + (hm - fg) * z, hi - lo);
            return true;
        }
        internal void Scale(float k) { Lo = Lo * k; Cell *= k; for (int i = 0; i < D.Length; i++) D[i] *= k; }
    }

    internal sealed class SoftBody
    {
        internal readonly int N;
        internal SkinField Skin;                 // for touching other organs (null: none)
        internal SoftBody LeansOn;               // another organ it rests on
        internal bool Held;                      // in someone's hand (Grasp)
        internal float HoldTime;                 // what is left of this frame for the hand to get where it is (s)
        internal readonly V3[] X, V;             // the points and their speeds
        internal readonly float[] R;             // how far the skin is from each (m)
        internal readonly V3[] M = new V3[9];    // the pose as drawn: x, y, z, x2, y2, z2, xy, yz, zx
        internal V3 At;                          // where the mesh's (0,0,0) is drawn
        internal V3 C, Speed;                    // the middle and its speed
        internal int Touching;                   // points resting on something last step
        internal float StillFor;                 // s
        internal bool Asleep;

        // what it's like (set once)
        internal float Spring = 9f;              // how fast it springs back (Hz)
        internal float Damp = 14f;               // how fast the wobble dies (1/s)
        internal float Give = 0.45f;             // how much of a bend it lets be (0 stiff .. 0.7 a bag)
        internal float Reach = 0.03f;            // a point strays no farther than this from its own shape (m)
        internal float Sink = 0.55f;             // the skin sinks in to this share of R where it lies on something
        internal float Grip = 0.55f;             // friction
        internal float Stick = 2.5f;             // wet drag along what it touches (1/s)
        internal float Cling;                    // sticky: drawn to what it touches (m/s2): over ~18 it hangs on a wall
        internal bool Restless;                  // doesn't go to sleep (it hangs somewhere, and will come down)
        internal float Most = 0.5f;              // never drawn stretched or bent by more than this share

        // coming out of a wound (RingR > 0): inside it is held and pushed along RingN, squeezed by the rim.
        // It goes along with the part the wound is in (Carry), and its points' speeds are relative to that.
        internal V3 RingP, RingN, RingV;
        internal float RingR, RingPush, RingC;   // RingC: how round he is there (m): inside, it keeps within that ball
        // still hanging from him by a vessel (TieL > 0): point TieI no farther than TieL from TieP
        internal V3 TieP, TieV;
        internal float TieL;
        internal int TieI;
        // the skin round that wound, for a while after: it can't fall back into him (LapR > 0)
        internal V3 LapP, LapN, LapV;
        internal float LapR;

        private readonly V3[] rest;
        private readonly float[] fit;            // N x 9: points to pose
        private readonly float[] t;              // N x 9: the points' own x, y, z, x2 ... about their mean
        private readonly float[] mean = new float[9];
        private readonly V3[] goal = new V3[9];
        private readonly V3[] tn;                // what each point touches: plane n, d, for how much longer (s)
        private readonly float[] td, tt;
        private readonly bool[] past;            // out through the wound already
        private readonly V3[] ln, lv;            // another organ's skin at each point: plane n, its speed ..
        private readonly float[] ld, lk;         // .. d, and the share of the way out this one gives (0 = none there)
        private readonly V3[] hx;                // where a hand has each point ..
        private readonly float[] hw;             // .. and how firmly (0..1)
        private V3 i0, i1, i2;                   // world to its own space (Ready)
        private float qx, qy, qz, qw = 1f;       // its turn
        private int tick;
        private float slowFor;
        private readonly float size;             // its farthest point (m)

        internal SoftBody(V3[] points, float[] r)
        {
            N = points.Length;
            rest = points;
            R = r;
            X = new V3[N];
            V = new V3[N];
            tn = new V3[N];
            td = new float[N];
            tt = new float[N];
            past = new bool[N];
            ln = new V3[N];
            lv = new V3[N];
            ld = new float[N];
            lk = new float[N];
            hx = new V3[N];
            hw = new float[N];
            t = new float[N * 9];
            fit = new float[N * 9];
            for (int i = 0; i < N; i++)
            {
                var q = points[i];
                int o = i * 9;
                t[o] = q.x; t[o + 1] = q.y; t[o + 2] = q.z;
                t[o + 3] = q.x * q.x; t[o + 4] = q.y * q.y; t[o + 5] = q.z * q.z;
                t[o + 6] = q.x * q.y; t[o + 7] = q.y * q.z; t[o + 8] = q.z * q.x;
                for (int j = 0; j < 9; j++) mean[j] += t[o + j] / N;
                size = Math.Max(size, q.magnitude);
            }
            for (int i = 0; i < N; i++) for (int j = 0; j < 9; j++) t[i * 9 + j] -= mean[j];
            // least squares: fit = t (t't)^-1, each column scaled to one size first; the bends are held
            // back a little so a thin organ's points can't make wild ones
            var s = new double[9];
            for (int j = 0; j < 9; j++)
            {
                for (int i = 0; i < N; i++) s[j] += (double)t[i * 9 + j] * t[i * 9 + j];
                s[j] = Math.Sqrt(Math.Max(s[j] / N, 1e-14));
            }
            var a = new double[9, 18];
            for (int j = 0; j < 9; j++)
            {
                for (int k = 0; k < 9; k++)
                    for (int i = 0; i < N; i++) a[j, k] += t[i * 9 + j] / s[j] * (t[i * 9 + k] / s[k]) / N;
                a[j, j] += j < 3 ? 1e-4 : 0.06;
                a[j, 9 + j] = 1.0;
            }
            for (int j = 0; j < 9; j++)
            {
                int p = j;
                for (int k = j + 1; k < 9; k++) if (Math.Abs(a[k, j]) > Math.Abs(a[p, j])) p = k;
                if (p != j) for (int k = 0; k < 18; k++) { double x = a[j, k]; a[j, k] = a[p, k]; a[p, k] = x; }
                double d = a[j, j];
                for (int k = 0; k < 18; k++) a[j, k] /= d;
                for (int q = 0; q < 9; q++)
                {
                    if (q == j) continue;
                    double f = a[q, j];
                    if (f != 0.0) for (int k = 0; k < 18; k++) a[q, k] -= f * a[j, k];
                }
            }
            for (int i = 0; i < N; i++)
                for (int j = 0; j < 9; j++)
                {
                    double w = 0;
                    for (int k = 0; k < 9; k++) w += t[i * 9 + k] / s[k] * a[k, 9 + j];
                    fit[i * 9 + j] = (float)(w / s[j] / N);
                }
        }

        // set down in its own shape: its middle at `at`, turned so its x, y, z point along ax, ay, az
        internal void Place(V3 at, V3 ax, V3 ay, V3 az, V3 speed)
        {
            for (int i = 0; i < N; i++)
            {
                var q = rest[i];
                X[i] = at + ax * q.x + ay * q.y + az * q.z;
                V[i] = speed;
                tt[i] = 0f;
                past[i] = false;
            }
            FromAxes(ax, ay, az);
            C = at;
            Speed = speed;
            Wake();
            Pose();
        }

        internal void Wake() { Asleep = false; StillFor = slowFor = 0f; }
        // what it lies on has gone or moves
        internal bool Unsettled => LeansOn != null && !LeansOn.Asleep && LeansOn.Speed.sqrMagnitude > 0.06f * 0.06f;

        // the wound moved (its middle and axes before and now): the organ in it goes along. `jolt` = how much
        // the wound's own speed changed: what hangs out of it lags behind.
        internal void Carry(V3 p0, V3 x0, V3 y0, V3 z0, V3 p1, V3 x1, V3 y1, V3 z1, V3 jolt)
        {
            for (int i = 0; i < N; i++)
            {
                var q = X[i] - p0;
                X[i] = p1 + x1 * V3.Dot(q, x0) + y1 * V3.Dot(q, y0) + z1 * V3.Dot(q, z0);
                q = V[i];
                V[i] = x1 * V3.Dot(q, x0) + y1 * V3.Dot(q, y0) + z1 * V3.Dot(q, z0);
                if (past[i]) V[i] = V[i] - jolt;
            }
        }

        // how far out the point deepest in him is (m, < 0 = still inside), and which that is
        internal float Deepest(out int which)
        {
            which = 0;
            float least = float.MaxValue;
            for (int i = 0; i < N; i++)
            {
                float up = V3.Dot(X[i] - RingP, RingN);
                if (up < least) { least = up; which = i; }
            }
            return least;
        }

        // out: from here on it's on its own
        internal void Release()
        {
            for (int i = 0; i < N; i++) V[i] = V[i] + RingV;
            RingR = 0f;
            Wake();
        }

        internal bool Sound()
        {
            for (int i = 0; i < N; i++)
            {
                float s = X[i].x + X[i].y + X[i].z + V[i].x + V[i].y + V[i].z;
                if (float.IsNaN(s) || float.IsInfinity(s)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ one step of h seconds (<= 1/60)

        internal void Step(float h, SoftRay ray)
        {
            tick++;
            Pose();
            Goal();
            float w = 2f * MathF.PI * Spring, pull = Math.Min(w * w * h * h, 0.7f) / h;
            bool ring = RingR > 0f;
            for (int i = 0; i < N; i++)
            {
                float weight = 1f;
                if (ring)
                {
                    // still in him: held, and pushed out
                    float depth = V3.Dot(X[i] - RingP, RingN);
                    weight = Step01(-0.01f, 0.02f, depth);
                    float hold = (1f - Step01(0.0f, 0.03f, depth)) * (1f - MathF.Exp(-16f * h));
                    V[i] = V[i] + (RingN * RingPush - V[i]) * hold;
                }
                V[i].y -= 9.81f * h * weight;
                if (Cling > 0f && tt[i] > 0f) V[i] = V[i] - tn[i] * (Cling * h);
            }
            // pulled back into shape. That comes from inside it, so how it flies and turns as a whole is
            // put back afterwards (else it crawls about by itself); only the wobble dies down.
            Whole(out V3 fly, out V3 spin);
            Axes(out V3 ax, out V3 ay, out V3 az);
            for (int i = 0; i < N; i++)
            {
                int o = i * 9;
                var g = C;
                for (int j = 0; j < 9; j++) g = g + goal[j] * t[o + j];
                V[i] = V[i] + (g - X[i]) * pull;
                // too far out of shape: drawn back at once (a hard landing would flatten it to a pancake)
                var q = rest[i];
                var off = X[i] - (C + ax * q.x + ay * q.y + az * q.z) + (V[i] - fly) * h;
                float far = off.magnitude;
                if (far > Reach) V[i] = V[i] - off * ((1f - Reach / far) * 0.6f / h);
            }
            Whole(out V3 fly2, out V3 spin2);
            float keep = MathF.Exp(-Damp * h), air = MathF.Exp(-0.15f * h);
            if (Held)
            {
                // a fistful of wet meat: what hangs from the hand soon swings along with it
                var hv = new V3(0f, 0f, 0f);
                float hs = 1e-6f;
                for (int i = 0; i < N; i++) { hv = hv + V[i] * hw[i]; hs += hw[i]; }
                hv = hv * (1f / hs);
                fly = hv + (fly - hv) * MathF.Exp(-3f * h);
                spin = spin * MathF.Exp(-7f * h);
            }
            else if (LeansOn != null && Touching > 2 && fly.sqrMagnitude < 0.15f * 0.15f)
            {
                // lying on another, nearly still: it settles there
                float s = MathF.Exp(-9f * h);
                fly = fly * s;
                spin = spin * s;
                keep *= s;
            }
            for (int i = 0; i < N; i++)
            {
                var arm = X[i] - C;
                V[i] = (V[i] - fly2 - V3.Cross(spin2, arm)) * keep + (fly + V3.Cross(spin, arm)) * air;
            }
            Touching = 0;
            float top = 0f;
            var mid = new V3(0f, 0f, 0f);
            var sp = new V3(0f, 0f, 0f);
            for (int i = 0; i < N; i++)
            {
                float v2 = V[i].sqrMagnitude;
                if (v2 > 900f) V[i] = V[i] * (30f / MathF.Sqrt(v2));
                Move(i, h, ray, ring);
                top = Math.Max(top, V[i].sqrMagnitude);
                mid = mid + X[i];
                sp = sp + V[i];
            }
            C = mid * (1f / N);
            Speed = sp * (1f / N);
            // lies still for a while: nothing to do until something moves it
            float quiet = LeansOn != null ? 0.09f : 0.04f;
            StillFor = top < quiet * quiet && Touching >= 2 && !ring && !Held && !Restless ? StillFor + h : 0f;
            HoldTime -= h;
            // (or only shivers where it lies, wedged between others)
            slowFor = Touching >= 2 && !ring && !Held && !Restless && Speed.sqrMagnitude < 0.05f * 0.05f ? slowFor + h : 0f;
            if (StillFor > 0.5f || slowFor > 2f)
            {
                Asleep = true;
                for (int i = 0; i < N; i++) V[i] = new V3(0f, 0f, 0f);
                Speed = new V3(0f, 0f, 0f);
                Pose();
            }
        }

        private static float Step01(float a, float b, float x)
        {
            float k = Math.Clamp((x - a) / (b - a), 0f, 1f);
            return k * k * (3f - 2f * k);
        }

        // how it flies and turns as a whole
        private void Whole(out V3 cv, out V3 s)
        {
            cv = new V3(0f, 0f, 0f);
            for (int i = 0; i < N; i++) cv = cv + V[i];
            cv = cv * (1f / N);
            var l = new V3(0f, 0f, 0f);
            float xx = 1e-9f, yy = 1e-9f, zz = 1e-9f, xy = 0f, yz = 0f, zx = 0f;
            for (int i = 0; i < N; i++)
            {
                var r = X[i] - C;
                l = l + V3.Cross(r, V[i] - cv);
                xx += r.y * r.y + r.z * r.z; yy += r.x * r.x + r.z * r.z; zz += r.x * r.x + r.y * r.y;
                xy -= r.x * r.y; yz -= r.y * r.z; zx -= r.z * r.x;
            }
            // spin = inertia^-1 l
            float c0 = yy * zz - yz * yz, c1 = yz * zx - xy * zz, c2 = xy * yz - yy * zx;
            float det = xx * c0 + xy * c1 + zx * c2;
            s = new V3(0f, 0f, 0f);
            if (Math.Abs(det) > 1e-20f)
            {
                float k = 1f / det;
                s = new V3((c0 * l.x + c1 * l.y + c2 * l.z) * k,
                           (c1 * l.x + (xx * zz - zx * zx) * l.y + (xy * zx - xx * yz) * l.z) * k,
                           (c2 * l.x + (xy * zx - xx * yz) * l.y + (xx * yy - xy * xy) * l.z) * k);
                float m = s.magnitude;
                if (m > 40f) s = s * (40f / m);
            }
        }

        private void Move(int i, float h, SoftRay ray, bool ring)
        {
            var x = X[i];
            if (hw[i] > 0f)
            {
                // held: it goes where the hand goes (walls still stop it)
                var to = (hx[i] - x) * (1f / Math.Max(HoldTime, h));
                float m = to.magnitude;
                if (m > 14f) to = to * (14f / m);
                V[i] = V[i] + (to - V[i]) * hw[i];
            }
            var d = V[i] * h;
            float l = d.magnitude, r = Math.Max(R[i] * Sink, 0.004f);
            float depth = ring ? V3.Dot(x - RingP, RingN) : 1f;
            V3 at, n;
            if (depth > 0.005f && l > 1e-5f && ray(x, d * (1f / l), l + r, out at, out n) && V3.Dot(d, n) < 0f)
            {
                tn[i] = n;
                td[i] = V3.Dot(n, at);
                tt[i] = 0.15f;
            }
            x = x + d;
            if (ring)
            {
                // through the wound: no wider than its rim there
                var q = x - RingP;
                float up = V3.Dot(q, RingN);
                var lat = q - RingN * up;
                float wide = lat.magnitude;
                if (up > r * 0.5f) past[i] = true;
                else if (up < -0.01f && wide < RingR) past[i] = false;
                if (past[i] && wide > RingR * 0.8f)
                {
                    // out, and beside the hole: it lies on his skin there
                    if (up < r)
                    {
                        x = x + RingN * Math.Min(r - up, 0.004f + h * 0.8f);
                        Rub(i, RingN, new V3(0f, 0f, 0f), h);
                    }
                }
                else
                {
                    float room = Math.Max(Room(up) - R[i] * 0.7f, RingR * 0.25f);
                    if (wide > room)
                    {
                        x = x - lat * (1f - room / wide);
                        V[i] = V[i] - lat * (Math.Max(0f, V3.Dot(V[i], lat)) / Math.Max(lat.sqrMagnitude, 1e-8f));
                    }
                }
            }
            else if (LapR > 0f)
            {
                // the skin it came out through, as long as it lies near it
                var q = x - LapP;
                float up = V3.Dot(q, LapN);
                if (up < r && up > -0.12f && (q - LapN * up).sqrMagnitude < LapR * LapR)
                {
                    x = x + LapN * Math.Min(r - up, 0.004f + h * 0.8f);
                    Rub(i, LapN, LapV, h);
                }
            }
            if (lk[i] > 0f)
            {
                // another organ's skin: out of it, along with it
                float s = V3.Dot(x, ln[i]) - ld[i], rest = Math.Max(R[i] * 0.8f, 0.004f);
                if (s < rest)
                {
                    x = x + ln[i] * Math.Min((rest - s) * lk[i], 0.002f + h * 0.7f);
                    Rub(i, ln[i], lv[i], h);
                    Touching++;
                }
            }
            if (tt[i] > 0f)
            {
                float s = V3.Dot(x, tn[i]) - td[i];
                if (s < r)
                {
                    x = x + tn[i] * (r - s);
                    Rub(i, tn[i], new V3(0f, 0f, 0f), h);
                    Touching++;
                }
                // is it still there under it? (each in its turn)
                tt[i] -= h;
                if ((tick + i) % 3 == 0)
                {
                    if (ray(x, tn[i] * -1f, r + 0.02f, out at, out n) && V3.Dot(n, tn[i]) > 0.3f)
                    {
                        tn[i] = n;
                        td[i] = V3.Dot(n, at);
                        tt[i] = 0.15f;
                    }
                    else tt[i] = 0f;
                }
            }
            if (TieL > 0f && i == TieI)
            {
                var q = x - TieP;
                float far = q.magnitude;
                if (far > TieL)
                {
                    q = q * (1f / far);
                    x = TieP + q * TieL;
                    float v = V3.Dot(V[i] - TieV, q);
                    if (v > 0f) V[i] = V[i] - q * v;
                }
            }
            X[i] = x;
        }

        // how wide the way out is `up` from the wound: widening outside, within him inside (as in the shader)
        private float Room(float up)
        {
            if (up >= 0f || RingC <= RingR) return RingR * (1f + up * up * 900f);
            float d = MathF.Sqrt(RingC * RingC - RingR * RingR) + up;
            return MathF.Sqrt(Math.Max(RingC * RingC - d * d, RingR * RingR * 0.2f));
        }

        // stopped by a surface (moving at `by`), rubbing along it
        private void Rub(int i, V3 n, V3 by, float h)
        {
            var v = V[i] - by;
            float vn = V3.Dot(v, n);
            var along = v - n * vn;
            if (vn < 0f)
            {
                float a = along.magnitude;
                if (a > 1e-6f) along = along * Math.Max(0f, 1f - Grip * -vn / a);
                vn = -vn * 0.04f;
            }
            V[i] = by + along * MathF.Exp(-Stick * h) + n * vn;
        }

        // ------------------------------------------------------------ pose

        // the pose nearest to where the points are: what is drawn
        internal void Pose()
        {
            var c = new V3(0f, 0f, 0f);
            for (int i = 0; i < N; i++) c = c + X[i];
            C = c * (1f / N);
            for (int j = 0; j < 9; j++) M[j] = new V3(0f, 0f, 0f);
            for (int i = 0; i < N; i++)
            {
                var p = X[i] - C;
                int o = i * 9;
                for (int j = 0; j < 9; j++) M[j] = M[j] + p * fit[o + j];
            }
            // never drawn more than so far out of its own shape: stretched by half, bent by as much
            Turn(M[0], M[1], M[2]);
            Axes(out V3 ax, out V3 ay, out V3 az);
            M[0] = ax + Bound(M[0] - ax, Most);
            M[1] = ay + Bound(M[1] - ay, Most);
            M[2] = az + Bound(M[2] - az, Most);
            for (int j = 3; j < 9; j++) M[j] = Bound(M[j], Most / size);
            At = C;
            for (int j = 0; j < 9; j++) At = At - M[j] * mean[j];
        }
        private static V3 Bound(V3 v, float most)
        {
            float m = v.magnitude;
            return m > most * 0.5f ? v * (most * (1f - 0.5f * MathF.Exp(1f - 2f * m / most)) / m) : v;     // eases up to it
        }

        // the pose it springs to: the turn of the one it has, with `Give` of its stretch and bends
        private void Goal()
        {
            Axes(out V3 ax, out V3 ay, out V3 az);                  // (Pose has just found the turn)
            float det = V3.Dot(M[0], V3.Cross(M[1], M[2])), give = Give;
            float k = 1f;
            if (det > 0.2f) k = MathF.Pow(det, -1f / 3f);           // it keeps its volume
            else give = 0f;                                         // crushed or inside out: straight back
            goal[0] = ax * (1f - give) + M[0] * (give * k);
            goal[1] = ay * (1f - give) + M[1] * (give * k);
            goal[2] = az * (1f - give) + M[2] * (give * k);
            for (int j = 3; j < 9; j++) goal[j] = M[j] * give;
        }

        // the turn in a stretched pose (Mueller 2016: a few turns from the last one)
        private void Turn(V3 a0, V3 a1, V3 a2)
        {
            for (int it = 0; it < 6; it++)
            {
                Axes(out V3 r0, out V3 r1, out V3 r2);
                var w = V3.Cross(r0, a0) + V3.Cross(r1, a1) + V3.Cross(r2, a2);
                float k = 1f / (Math.Abs(V3.Dot(r0, a0) + V3.Dot(r1, a1) + V3.Dot(r2, a2)) + 1e-6f);
                w = w * k;
                float a = w.magnitude;
                if (a < 1e-5f) break;
                float s = MathF.Sin(a * 0.5f) / a, c = MathF.Cos(a * 0.5f);
                float x = w.x * s, y = w.y * s, z = w.z * s;
                float nx = c * qx + x * qw + y * qz - z * qy, ny = c * qy - x * qz + y * qw + z * qx;
                float nz = c * qz + x * qy - y * qx + z * qw, nw = c * qw - x * qx - y * qy - z * qz;
                float m = 1f / MathF.Sqrt(nx * nx + ny * ny + nz * nz + nw * nw);
                qx = nx * m; qy = ny * m; qz = nz * m; qw = nw * m;
            }
        }
        internal void Axes(out V3 x, out V3 y, out V3 z)
        {
            x = new V3(1f - 2f * (qy * qy + qz * qz), 2f * (qx * qy + qz * qw), 2f * (qx * qz - qy * qw));
            y = new V3(2f * (qx * qy - qz * qw), 1f - 2f * (qx * qx + qz * qz), 2f * (qy * qz + qx * qw));
            z = new V3(2f * (qx * qz + qy * qw), 2f * (qy * qz - qx * qw), 1f - 2f * (qx * qx + qy * qy));
        }
        private void FromAxes(V3 a, V3 b, V3 c)
        {
            float m00 = a.x, m10 = a.y, m20 = a.z, m01 = b.x, m11 = b.y, m21 = b.z, m02 = c.x, m12 = c.y, m22 = c.z, tr = m00 + m11 + m22;
            if (tr > 0f) { float s = MathF.Sqrt(tr + 1f) * 2f; qw = 0.25f * s; qx = (m21 - m12) / s; qy = (m02 - m20) / s; qz = (m10 - m01) / s; }
            else if (m00 > m11 && m00 > m22) { float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f; qw = (m21 - m12) / s; qx = 0.25f * s; qy = (m01 + m10) / s; qz = (m02 + m20) / s; }
            else if (m11 > m22) { float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f; qw = (m02 - m20) / s; qx = (m01 + m10) / s; qy = 0.25f * s; qz = (m12 + m21) / s; }
            else { float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f; qw = (m10 - m01) / s; qx = (m02 + m20) / s; qy = (m12 + m21) / s; qz = 0.25f * s; }
        }

        // ------------------------------------------------------------ things acting on it

        // everything within r of p gets v on top (a kick, a blast), less towards the edge
        internal float Shove(V3 p, float r, V3 v)
        {
            float most = 0f;
            for (int i = 0; i < N; i++)
            {
                float d = (X[i] - p).magnitude / r;
                if (d >= 1f) continue;
                float k = 1f - d * d;
                V[i] = V[i] + v * k;
                most = Math.Max(most, k);
            }
            if (most > 0f) Wake();
            return most;
        }

        // everything within r of p is taken along at v (the mop, a jet of water)
        internal void Sweep(V3 p, float r, V3 v, float share)
        {
            bool any = false;
            for (int i = 0; i < N; i++)
            {
                var q = X[i] - p;
                float d = MathF.Sqrt(q.x * q.x + q.z * q.z) / r;
                if (d >= 1f) continue;
                V[i] = V[i] + (v - V[i]) * (share * (1f - d * d));
                any = true;
            }
            if (any) Wake();
        }

        // ---- other organs. Every frame each finds where its points meet the other's skin (Meet, both ways);
        // Move keeps them out of it, so they lie on each other, slide off and pile up.

        internal void Alone() { Array.Clear(lk, 0, N); LeansOn = null; }

        // ready to be asked where its skin is
        private void Ready()
        {
            V3 a = M[0], b = M[1], c = M[2], bc = V3.Cross(b, c);
            float det = V3.Dot(a, bc);
            if (Math.Abs(det) < 0.05f) { Axes(out i0, out i1, out i2); return; }
            float k = 1f / det;
            i0 = bc * k;
            i1 = V3.Cross(c, a) * k;
            i2 = V3.Cross(a, b) * k;
        }
        private V3 Bend(V3 q) => M[3] * (q.x * q.x) + M[4] * (q.y * q.y) + M[5] * (q.z * q.z) + M[6] * (q.x * q.y) + M[7] * (q.y * q.z) + M[8] * (q.z * q.x);
        internal V3 PoseAt(V3 q) => At + M[0] * q.x + M[1] * q.y + M[2] * q.z + Bend(q);
        private V3 ToOwn(V3 p)
        {
            p = p - At;
            var q = new V3(V3.Dot(p, i0), V3.Dot(p, i1), V3.Dot(p, i2));
            for (int k = 0; k < 2; k++)
            {
                var w = p - Bend(q);
                q = new V3(V3.Dot(w, i0), V3.Dot(w, i1), V3.Dot(w, i2));
            }
            return q;
        }

        // where `a`'s points touch `b`. A knock is passed on. True if they touch.
        internal static bool Meet(SoftBody a, SoftBody b)
        {
            if (b.Skin == null || a.Asleep && b.Asleep) return false;
            b.Ready();
            bool met = false;
            float far = b.size * 1.5f + 0.03f;
            for (int i = 0; i < a.N; i++)
            {
                float r = Math.Max(a.R[i] * 0.8f, 0.004f);
                var p = a.X[i];
                if ((p - b.C).sqrMagnitude > (far + r) * (far + r)) continue;
                // (what is still inside him touches nothing out here)
                if (b.RingR > 0f && V3.Dot(p - b.RingP, b.RingN) < 0.004f) continue;
                if (!b.Skin.At(b.ToOwn(p), out float d, out V3 g) || d > r + 0.012f) continue;
                var n = b.i0 * g.x + b.i1 * g.y + b.i2 * g.z;
                float m = n.magnitude;
                if (m < 1e-9f) continue;
                n = n * (1f / m);
                float at = V3.Dot(p, n) - d;
                if (a.lk[i] > 0f && V3.Dot(p, a.ln[i]) - a.ld[i] <= d) continue;       // deeper in another one
                // how fast the skin there moves
                var by = new V3(0f, 0f, 0f);
                if (!b.Asleep)
                {
                    float w = 0f;
                    for (int j = 0; j < b.N; j++)
                    {
                        float k = 1f / ((b.X[j] - p).sqrMagnitude + 1e-4f);
                        k *= k;
                        by = by + b.V[j] * k;
                        w += k;
                    }
                    by = by * (1f / w);
                    if (b.RingR > 0f) by = by + b.RingV;
                }
                a.ln[i] = n;
                a.ld[i] = at;
                a.lv[i] = by;
                a.lk[i] = b.Asleep || b.RingR > 0f ? 0.8f : 0.5f;
                if (d >= r + 0.002f) continue;
                met = true;
                if (a.LeansOn == null) a.LeansOn = b;
                float into = V3.Dot(a.V[i] - by, n);
                if (into < -0.3f && b.RingR <= 0f) b.Shove(p, 0.04f + a.R[i], n * (into * 0.3f));
            }
            return met;
        }

        // the skin along a ray, from t0 to t1 (`fat` = this near will do)
        internal bool Hit(V3 from, V3 dir, float t0, float t1, float fat, out float t)
        {
            t = t0;
            if (Skin == null) return false;
            Ready();
            for (; t <= t1; t += 0.008f)
            {
                var p = from + dir * t;
                if (RingR > 0f && V3.Dot(p - RingP, RingN) < 0.003f) continue;
                if (Skin.At(ToOwn(p), out float d, out _) && d < fat) return true;
            }
            return false;
        }
        internal float Gap(V3 p)
        {
            if (RingR > 0f && V3.Dot(p - RingP, RingN) < -0.03f) return 9f;
            Ready();
            if (Skin != null && Skin.At(ToOwn(p), out float d, out _)) return d;
            int i = Nearest(p);
            return (X[i] - p).magnitude - R[i];
        }

        // ---- in a hand (two may hold it). Point i is to be at `at`, `firm` 0..1; Loose lets go of all.
        internal void Loose() { Array.Clear(hw, 0, N); Held = false; }
        // taken hold of at `at`: how firmly each point is held, and where it is from there. At least three
        // are, or it would spin about the one.
        internal void Fist(V3 at, V3[] off, float[] firm)
        {
            bool any = false;                        // (the half of a brain in his skull: taken by its cut face)
            for (int i = 0; i < N; i++) any |= Outside(i);
            for (int i = 0; i < N; i++)
            {
                off[i] = X[i] - at;
                firm[i] = Outside(i) || !any ? Math.Clamp(1.15f * (1f - off[i].sqrMagnitude / (0.06f * 0.06f)), 0f, 1f) : 0f;
            }
            for (int n = 0; n < 3; n++)
            {
                int best = -1;
                for (int i = 0; i < N; i++)
                {
                    if (!(Outside(i) || !any) || firm[i] < 0f) continue;
                    if (best < 0 || off[i].sqrMagnitude < off[best].sqrMagnitude) best = i;
                }
                if (best < 0) break;
                firm[best] = -Math.Max(firm[best], n == 0 ? 1f : n == 1 ? 0.5f : 0.3f);      // (minus: counted)
            }
            for (int i = 0; i < N; i++) firm[i] = Math.Abs(firm[i]);
        }
        internal void Grasp(int i, V3 at, float firm)
        {
            if (firm <= hw[i]) return;
            hw[i] = firm;
            hx[i] = at;
            Held = true;
            Asleep = false;
            StillFor = 0f;
        }

        // Torn while it lies about: the same organ with a piece missing, just as it lies now. `shift` = from
        // the old shape's middle to the new one's.
        internal SoftBody Into(V3[] points, float[] r, SkinField skin, V3 shift)
        {
            Pose();
            var b = new SoftBody(points, r)
            {
                Skin = skin, Spring = Spring, Damp = Damp, Give = Give, Reach = Reach, Sink = Sink, Grip = Grip, Stick = Stick, Most = Most,
                RingP = RingP, RingN = RingN, RingV = RingV, RingR = RingR, RingPush = RingPush, RingC = RingC,
                TieP = TieP, TieV = TieV, TieL = TieL, LapP = LapP, LapN = LapN, LapV = LapV, LapR = LapR,
                qx = qx, qy = qy, qz = qz, qw = qw
            };
            for (int i = 0; i < b.N; i++)
            {
                b.X[i] = PoseAt(points[i] + shift);
                int j = Nearest(b.X[i]);
                b.V[i] = V[j];
                b.past[i] = past[j];
            }
            if (TieL > 0f) b.TieI = b.Nearest(X[TieI]);
            b.Pose();
            b.Speed = Speed;
            return b;
        }
        internal int Nearest(V3 p)
        {
            int best = 0;
            for (int i = 1; i < N; i++) if ((X[i] - p).sqrMagnitude < (X[best] - p).sqrMagnitude) best = i;
            return best;
        }
        // out of the wound already (one that is still in him can only be taken hold of there)
        internal bool Outside(int i) => RingR <= 0f || past[i];
        // What it lies on, for drawing: up to two planes, each with the middle of the touch and its reach
        // (about At; reach 0 = none). The first is the one most points lie on.
        internal void Planes(out V3 n0, out float d0, out V3 c0, out float r0, out V3 n1, out float d1, out V3 c1, out float r1)
        {
            n0 = n1 = c0 = c1 = new V3(0f, 0f, 0f);
            d0 = d1 = r0 = r1 = 0f;
            int best = -1;
            float most = 0f;
            for (int i = 0; i < N; i++)
            {
                if (tt[i] <= 0f) continue;
                float m = 0f;
                for (int j = 0; j < N; j++) if (tt[j] > 0f && V3.Dot(tn[i], tn[j]) > 0.85f && Math.Abs(Off(i) - Off(j)) < 0.03f) m += 1f;
                if (m > most) { most = m; best = i; }
            }
            if (best < 0) return;
            Patch(best, out n0, out d0, out c0, out r0);
            int other = -1;
            for (int i = 0; i < N; i++) if (tt[i] > 0f && V3.Dot(tn[i], n0) < 0.7f) { other = i; break; }
            if (other >= 0) Patch(other, out n1, out d1, out c1, out r1);
        }
        private float Off(int i) => td[i] - V3.Dot(tn[i], At);       // the plane's distance from where it is drawn
        private void Patch(int like, out V3 n, out float d, out V3 c, out float r)
        {
            n = tn[like];
            float lv = Off(like);
            c = new V3(0f, 0f, 0f);
            d = 0f;
            r = 0f;
            float w = 0f;
            for (int i = 0; i < N; i++)
            {
                if (tt[i] <= 0f || V3.Dot(tn[i], n) < 0.85f || Math.Abs(Off(i) - lv) > 0.03f) continue;
                c = c + (X[i] - At);
                d += Off(i);
                w += 1f;
            }
            if (w <= 0f) return;
            c = c * (1f / w);
            d /= w;
            for (int i = 0; i < N; i++)
            {
                if (tt[i] <= 0f || V3.Dot(tn[i], n) < 0.85f || Math.Abs(Off(i) - lv) > 0.03f) continue;
                var q = X[i] - At - c;
                q = q - n * V3.Dot(q, n);
                r = Math.Max(r, q.magnitude + R[i] * 1.6f);
            }
            r = Math.Max(r, 0.03f);
        }

        // the point lowest along -n (where it bleeds from, where it drags)
        internal V3 Lowest(V3 n)
        {
            int b = 0;
            float least = float.MaxValue;
            for (int i = 0; i < N; i++) { float s = V3.Dot(X[i], n) - R[i]; if (s < least) { least = s; b = i; } }
            return X[b] - n * R[b];
        }
        internal bool TouchOf(int i, out V3 n) { n = tn[i]; return tt[i] > 0f; }
    }
}
