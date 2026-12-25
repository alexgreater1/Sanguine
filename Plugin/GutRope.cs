using System;
using System.Collections.Generic;

// (175) His intestines as a rope of points (owner: "our own intestines that can be pulled out"; "both, by the wound": a tangled bundle
// spilling out of a big opening, a long slippery rope when pulled). No Unity objects, no Rigidbodies: only V3 and rays, so the same file
// runs in the bench (TempGut.cs works on a copy).
//
// Both ends go back into him through the wound (or through the two halves of him, if he was cut in two) and pay out more of it from there:
// pushed out at first (Want: how much of it may lie outside), then as it is pulled. Loops are gathered by the membrane along their inner side
// (Web: a point held near one 18 cm farther along): that is what makes it come out in coils; pulled hard the membrane rips and the coils
// come undone into a rope. Once there is no more, the end itself tears off.
namespace CarlFlow
{
    internal sealed class GutRope
    {
        internal const float Seg = 0.020f, Thick = 0.0125f, Wide = 0.021f;      // between two points; the small one's radius, the large one's
        internal const int Cap = 300;
        internal const float Step = 1f / 120f;

        internal struct End
        {
            public bool Tied;                                // goes back into him here
            public V3 P, N, T;                               // the wound's middle, its way out, a way along it (world)
            public float R;                                  // how wide it is there (m)
            public float Side;                               // how far beside its middle this end lies (m, along T)
            public float Store;                              // how much of it is still in him at this end (m)
            public float Len;                                // rest length of its last bit, growing as it is paid out
            public float Pull, Over;                         // how hard it is pulled (stretch), for how long with nothing left (s)
        }
        internal struct Web { public int A, B; public float L; }         // (their numbers: X's index + First)

        internal int N, First;                               // points; the number of the first one (goes down as more is paid out before it)
        internal V3[] X = new V3[Cap], O = new V3[Cap], S = new V3[Cap];          // where, where a step ago, which way its membrane is
        internal float[] U = new float[Cap];                 // how far along his whole gut each point is (m)
        internal V3[] Pn = new V3[Cap], Qn = new V3[Cap];    // what each lies on: the floor (or him) under it, a wall beside it
        internal float[] Pd = new float[Cap], Qd = new float[Cap];
        internal byte[] Pt = new byte[Cap], Qt = new byte[Cap];
        internal V3[] Near = new V3[Cap];                    // where other coils lie against it (for the dark between them)
        internal byte[] Touch = new byte[Cap];               // lies on something now
        internal bool[] Gr = new bool[Cap];                  // .. on the floor, not on him (184: there it holds)
        internal float[] Lg = new float[Cap];                // (185) how much longer each bit (i to i + 1) has been drawn for good, by a hand (1 = as it was)
        internal float Drawn;                                // .. and all of it on average (0.75 = three quarters longer)
        private bool wasHeld; private float loose;           // (184) just let go: it goes slack where it is, for this long (s)
        internal readonly List<Web> Webs = new(), Roots = new();      // (Roots: A = the point, B = the end whose wound it hangs from)
        internal float RootLen = 0.16f; private int rootIn = 5;
        internal End A, B;
        internal float LargeFrom = 1e9f;                     // from here on it is the large one (U, m)
        internal float Want, PushFast = 0.6f;                // how much of it may push itself out of him; how fast (m/s)
        internal bool Yield;                                 // the ends give as they are pulled (a hand has it, or he is in two)
        internal float GiveFast = 3.4f;
        internal int Hand = -1; internal V3 HandAt; internal float HandOff;      // the point held (a number), where; how far it is from there
        internal bool Asleep; internal float Still, Awake, Fastest; internal int FastAt;
        internal float PaidSL; internal int WebsRipped, TornA, TornB;            // (what happened in the last Run: ends torn off)
        internal V3 RippedAt;
        internal float Fell; internal V3 FellAt;             // the hardest landing of a point since it was last asked (m/s)
        internal int Tear = -1;                              // pulled apart here (an index), the caller splits it

        private readonly int[] head = new int[1024], next = new int[Cap];
        private int[] pa = new int[2048], pb = new int[2048]; private int pairs;
        private float left, torn; private int frame;
        private readonly Random rng;

        internal GutRope(int seed) { rng = new Random(seed); }
        private float R01() => (float)rng.NextDouble();

        internal bool Large(int i) => U[i] > LargeFrom;
        internal float Radius(int i) => U[i] > LargeFrom ? Wide : U[i] > LargeFrom - 0.05f ? Wide + (Thick - Wide) * (LargeFrom - U[i]) / 0.05f : Thick;
        internal float Out => Math.Max(0f, (N - 1) * Seg - (A.Tied ? 0.06f : 0f) - (B.Tied ? 0.06f : 0f));
        internal V3 Vel(int i) => (X[i] - O[i]) * (1f / Step);

        // a short loop just inside the wound, its middle already in the opening; at u along him
        internal void Begin(in End a, in End b, float u)
        {
            A = a; B = b;
            A.Tied = B.Tied = true; A.Len = B.Len = Seg;
            V3 p0 = Root(A), p1 = Root(B);
            float gap = (p1 - p0).magnitude;
            N = Math.Clamp((int)(gap / Seg) + 5, 6, 40);
            First = 1000;
            for (int i = 0; i < Cap; i++) Lg[i] = 1f;
            for (int i = 0; i < N; i++)
            {
                float t = i / (N - 1f);
                var n = V3.Lerp(A.N, B.N, t);
                if (n.sqrMagnitude < 0.05f) n = A.N;
                X[i] = V3.Lerp(p0, p1, t) + n.normalized * (0.030f * MathF.Sin(t * MathF.PI)) + new V3(R01() - 0.5f, R01() - 0.5f, R01() - 0.5f) * 0.004f;
                O[i] = X[i];
                U[i] = u + (i - (N - 1) * 0.5f) * Seg;
                S[i] = (A.T + B.T * 0.3f).normalized;
                Pt[i] = Qt[i] = 0;
            }
        }

        private static V3 Root(in End e) => e.P - e.N * 0.045f + e.T * e.Side;

        private void Insert(bool atA)
        {
            if (N >= Cap) return;
            if (atA)
            {
                for (int i = N; i > 0; i--) { X[i] = X[i - 1]; O[i] = O[i - 1]; Lg[i] = Lg[i - 1]; S[i] = S[i - 1]; U[i] = U[i - 1]; Pn[i] = Pn[i - 1]; Pd[i] = Pd[i - 1]; Pt[i] = Pt[i - 1]; Qn[i] = Qn[i - 1]; Qd[i] = Qd[i - 1]; Qt[i] = Qt[i - 1]; Near[i] = Near[i - 1]; Touch[i] = Touch[i - 1]; Gr[i] = Gr[i - 1]; }
                First--;
                Lg[0] = 1f; U[0] = U[1] - Seg; Pt[0] = Qt[0] = 0; S[0] = S[1]; Near[0] = default; Touch[0] = 0;
            }
            else { Lg[N] = Lg[N - 1] = 1f; U[N] = U[N - 1] + Seg; Pt[N] = Qt[N] = 0; S[N] = S[N - 1]; X[N] = X[N - 1]; O[N] = O[N - 1]; Near[N] = default; Touch[N] = 0; Gr[N] = false; }
            N++;
            // (184, owner: "they kind of slingshot back at him": what was drawn out by a hand got new ties to the wound as it came, and those pulled
            // it back as soon as it was let go. Pulled out it is a rope; only what falls out by itself hangs in coils)
            if (Hand >= 0 || Yield || loose > 0f) return;
            // the membrane: near a point one bend farther out
            int me = atA ? First : First + N - 1, bend = 8 + (int)(R01() * 4f), to = atA ? me + bend : me - bend;
            // .. and the root of it all: the membrane comes out of the wound with it, so the heap hangs at the wound, not down to his feet
            if (--rootIn <= 0 && N > 12) { rootIn = 7 + (int)(R01() * 7f); Roots.Add(new Web { A = me, B = atA ? 0 : 1, L = RootLen * (0.45f + 0.75f * R01()) }); }
            if (to < First || to >= First + N || R01() < 0.22f) return;
            Webs.Add(new Web { A = Math.Min(me, to), B = Math.Max(me, to), L = (Large(atA ? 0 : N - 1) ? 0.085f : 0.042f) + 0.030f * R01() });
        }

        // torn or cut through at point i: what lies past it is a rope of its own
        internal GutRope Split(int i, int seed)
        {
            i = Math.Clamp(i, 2, N - 3);
            if (N < 7) return null;
            var q = new GutRope(seed) { N = N - i, First = First + i, B = B, LargeFrom = LargeFrom, GiveFast = GiveFast, Yield = Yield };
            for (int k = i; k < N; k++) { int j = k - i; q.X[j] = X[k]; q.O[j] = O[k]; q.Lg[j] = Lg[k]; q.S[j] = S[k]; q.U[j] = U[k]; q.Pn[j] = Pn[k]; q.Pd[j] = Pd[k]; q.Pt[j] = Pt[k]; q.Gr[j] = Gr[k]; q.Qn[j] = Qn[k]; q.Qd[j] = Qd[k]; q.Qt[j] = Qt[k]; }
            q.A = default; q.A.Len = Seg;
            N = i;
            B = default; B.Len = Seg;
            for (int k = Webs.Count - 1; k >= 0; k--)
            {
                var w = Webs[k];
                if (w.B < First + N) continue;
                Webs.RemoveAt(k);
                if (w.A >= q.First) q.Webs.Add(w);
            }
            for (int k = Roots.Count - 1; k >= 0; k--) if (Roots[k].A >= q.First) { if (Roots[k].B == 1) q.Roots.Add(Roots[k]); Roots.RemoveAt(k); }
            if (Hand >= q.First) { q.Hand = Hand; q.HandAt = HandAt; Hand = -1; }
            Want = 0f;
            Wake(); q.Wake();
            // (it springs back a little from the tear)
            for (int k = 0; k < 4 && k < N; k++) { int e = N - 1 - k; O[e] += (X[e] - X[Math.Max(0, e - 3)]).normalized * 0.004f; }
            for (int k = 0; k < 4 && k < q.N; k++) q.O[k] += (q.X[k] - q.X[Math.Min(q.N - 1, k + 3)]).normalized * 0.004f;
            return q;
        }

        internal void Wake() { if (Asleep) Awake = 0f; Asleep = false; Still = 0f; }
        private readonly V3[] was = new V3[Cap]; private int wasN, wasFirst; private float wasFor; internal float Moved;
        private void Sleep() { Asleep = true; for (int i = 0; i < N; i++) O[i] = X[i]; }
        internal void Stir() { Awake = 0f; Asleep = false; Still = 0f; }

        // its middle, and how far it reaches from there
        internal void Bounds(out V3 lo, out V3 hi)
        {
            lo = hi = X[0];
            for (int i = 1; i < N; i++)
            {
                var q = X[i];
                if (q.x < lo.x) lo.x = q.x; if (q.x > hi.x) hi.x = q.x;
                if (q.y < lo.y) lo.y = q.y; if (q.y > hi.y) hi.y = q.y;
                if (q.z < lo.z) lo.z = q.z; if (q.z > hi.z) hi.z = q.z;
            }
        }
        internal bool Sound()
        {
            for (int i = 0; i < N; i++) { var q = X[i]; if (!(q.x * q.x + q.y * q.y + q.z * q.z < 1e10f)) return false; }
            return true;
        }

        internal void Shove(V3 at, float r, V3 v)
        {
            bool any = false;
            for (int i = 0; i < N; i++)
            {
                float d = (X[i] - at).magnitude;
                if (d > r) continue;
                O[i] -= v * (Step * (1f - 0.7f * d / r));
                any = true;
            }
            if (any) Stir();
        }

        // is it within r of the line from a, going d (unit), at most far? which point, how far along
        internal int OnLine(V3 a, V3 d, float far, float r, out float along)
        {
            int best = -1; along = far;
            for (int i = 0; i < N; i++)
            {
                var to = X[i] - a;
                float t = V3.Dot(to, d), rr = r + Radius(i);
                if (t < 0.02f || t > along || (to - d * t).sqrMagnitude > rr * rr || Inside(i)) continue;
                best = i; along = t;
            }
            return best;
        }
        internal int Closest(V3 p, float within, out float d)
        {
            int best = -1; d = within;
            for (int i = 0; i < N; i++) { float l = (X[i] - p).magnitude - Radius(i); if (l < d && !Inside(i)) { d = l; best = i; } }
            return best;
        }
        // still in him
        internal bool Inside(int i) => (A.Tied && i < 6 && V3.Dot(X[i] - A.P, A.N) < -0.002f) || (B.Tied && i >= N - 6 && V3.Dot(X[i] - B.P, B.N) < -0.002f);

        // ---------------------------------------------------------------- one frame

        // floor: rays that meet the level; body: the skin of whoever it hangs out of or lies on (null = nobody near)
        internal void Run(float dt, SoftRay floor, BodyNear body)
        {
            PaidSL = 0f; WebsRipped = TornA = TornB = 0; Tear = -1;
            if (N < 2) return;
            left = Math.Min(left + dt, Step * 4f);
            if (left < Step) return;
            frame++;
            if (Hand >= 0) { wasHeld = true; loose = 0f; }
            else if (wasHeld) { wasHeld = false; LetGo(); }
            else if (loose > 0f) loose -= dt;
            Look(floor, body);
            while (left >= Step) { left -= Step; One(); }
            // at rest?
            float most = 0f;
            for (int i = 0; i < N; i++) { float m = (X[i] - O[i]).sqrMagnitude; if (m > most) { most = m; FastAt = i; } }
            Awake += dt; float calm = Awake > 5f ? 2.2e-4f : 1.0e-4f; Fastest = MathF.Sqrt(most);
            if (most < calm * calm && Hand < 0 && !(Out < Want - 0.02f && (A.Tied && A.Store > 0f || B.Tied && B.Store > 0f))) { Still += dt; if (Still > 0.6f) Sleep(); } else Still = 0f;
            // .. or it only trembles where it is: hardly anywhere else than half a second ago
            if (Hand >= 0 || Awake < 1.5f || Out < Want - 0.02f && (A.Tied && A.Store > 0f || B.Tied && B.Store > 0f)) wasN = 0;
            else if ((wasFor += dt) > 0.5f || wasN != N || wasFirst != First)
            {
                float far = 0f;
                if (wasN == N && wasFirst == First) for (int i = 0; i < N; i++) far = Math.Max(far, (X[i] - was[i]).sqrMagnitude);
                else far = 1f;
                if (far < 0.0055f * 0.0055f) Sleep();
                Array.Copy(X, was, N); wasN = N; wasFirst = First; wasFor = 0f; Moved = MathF.Sqrt(far);
            }
        }

        // (184) let go: what still ties it to the wound gives, and it drops where it is
        private void LetGo()
        {
            loose = 1.5f;
            // (185, owner: "intestines still slingshot back at him": one length for all of it, at most half as much again: pulled out over 5 m each bit is
            // drawn differently, some twice as long, and that sprang back. Now each bit stays exactly as long as it was drawn, and nearly stands still)
            for (int i = 1; i < N - 2; i++) Lg[i] = Math.Clamp((X[i + 1] - X[i]).magnitude / Seg, Lg[i], 6f);
            for (int k = Roots.Count - 1; k >= 0; k--)
            {
                int i = Roots[k].A - First;
                if (i < 0 || i >= N || (X[i] - (Roots[k].B == 0 ? A.P : B.P)).magnitude > Roots[k].L * 0.95f) Roots.RemoveAt(k);
            }
            for (int k = Webs.Count - 1; k >= 0; k--)
            {
                int i = Webs[k].A - First, j = Webs[k].B - First;
                if (i < 0 || j >= N || (X[j] - X[i]).magnitude > Webs[k].L * 1.02f) Webs.RemoveAt(k);
            }
            for (int i = 0; i < N; i++) O[i] = X[i] - (X[i] - O[i]) * 0.08f;
        }

        // What each point lies on or runs into: a third of them each frame, those that move fast every frame
        private void Look(SoftRay floor, BodyNear body)
        {
            for (int i = 0; i < N; i++)
            {
                if (Pt[i] > 0) Pt[i]--;
                if (Qt[i] > 0) Qt[i]--;
                var v = X[i] - O[i];
                float go = v.magnitude;                       // (m a step)
                bool fast = go > 0.006f;
                if (!fast && (i + frame) % 3 != 0) continue;
                if (Inside(i)) { Pt[i] = Qt[i] = 0; continue; }
                float r = Radius(i);
                float more = Pt[i] > 0 ? 0f : 0.02f;            // (what lies on him close by the wound doesn't start and stop doing so)
                bool atA = Beside(A, X[i], more), atB = Beside(B, X[i], more);
                // under it
                float up = 0.075f, down = r + 0.03f + go * 6f;
                var from = X[i] + new V3(0f, up, 0f);
                bool f = floor(from, new V3(0f, -1f, 0f), up + down, out V3 at, out V3 n) && n.y > 0.15f;
                Gr[i] = f;
                if (f) { Pn[i] = n; Pd[i] = V3.Dot(n, at); Pt[i] = 5; } else Pt[i] = 0;
                // him: his skin nearest to it, also when it is in him already
                if (body != null && !atA && !atB && body(X[i], r + 0.02f + go * 6f, out at, out n))
                {
                    if (!f) { Pn[i] = n; Pd[i] = V3.Dot(n, at); Pt[i] = 5; } else { Qn[i] = n; Qd[i] = V3.Dot(n, at); Qt[i] = 5; continue; }
                }
                // the way it goes
                if (go > 0.0035f)
                {
                    var d = v * (1f / go);
                    float len = r + go * 6f + 0.02f;
                    if (floor(X[i] - d * 0.02f, d, len, out at, out n))
                    { Qn[i] = n; Qd[i] = V3.Dot(n, at); Qt[i] = 5; }
                }
                else if (Qt[i] == 1 && floor(X[i], Qn[i] * -1f, r + 0.02f, out at, out n)) { Qn[i] = n; Qd[i] = V3.Dot(n, at); Qt[i] = 5; }
            }
        }
        private static bool Beside(in End e, V3 q, float more)
        {
            if (!e.Tied) return false;
            var d = q - e.P; float h = V3.Dot(d, e.N);
            return h < 0.05f + more && h > -0.07f && (d - e.N * h).sqrMagnitude < (e.R + 0.02f + more) * (e.R + 0.02f + more);
        }

        private void Pay(ref End e, bool atA)
        {
            if (!e.Tied) return;
            // how hard it is pulled just outside
            float l = 0f, had = 0f; int m = Math.Min(5, N - 2);
            for (int k = 1; k <= m; k++) { int i = atA ? k : N - 1 - k, j = atA ? k + 1 : N - 2 - k; l += (X[i] - X[j]).magnitude; had += Seg * Lg[Math.Min(i, j)]; }
            float pull = m > 0 ? l / had - 1f : 0f;
            e.Pull += (Math.Clamp(pull, -0.5f, 3f) - e.Pull) * 0.25f;
            float rate = 0f;
            if (Out < Want) rate = PushFast * Math.Clamp((Want - Out) * 6f, 0.15f, 1f) * 0.5f;
            if ((Yield || loose > 0f) && e.Pull > 0.025f) rate += GiveFast * Math.Clamp((e.Pull - 0.025f) * 14f, 0f, 1f);
            rate = Math.Min(rate * Step, 0.97f * Seg);
            if (rate > 0f && e.Store > 0f && N < Cap)
            {
                rate = Math.Min(rate, e.Store);
                e.Store -= rate; e.Len += rate; PaidSL += rate;
                if (e.Len >= Seg * 2f)
                {
                    e.Len -= Seg;
                    Insert(atA);
                    int i = atA ? 0 : N - 1, j = atA ? 1 : N - 2;
                    // (the one that was held becomes free, just outside the new one)
                    X[i] = O[i] = Root(e);
                    var d = X[j] - X[i];
                    if (d.magnitude < 0.3f * Seg) { X[j] = X[i] + e.N * (0.5f * Seg); O[j] = X[j]; }
                }
            }
            // nothing left in him: the end itself gives
            bool dry = e.Store <= 0.0005f || N >= Cap;
            // (176, owner: "they also break too easily": it gave at a third of its length more for 0.2 s. Now only when it is pulled to nearly twice its length)
            if (dry && (e.Pull > 0.85f || Hand >= 0 && Drawn > 0.75f && e.Pull > 0.05f) || e.Pull > 2.4f) e.Over += Step; else e.Over = Math.Max(0f, e.Over - Step * 2f);
            if (e.Over > (dry ? 0.55f : 1.0f)) { e.Tied = false; e.Over = 0f; if (atA) TornA++; else TornB++; }
        }

        private void One()
        {
            Pay(ref A, true); Pay(ref B, false);
            int n = N;
            const float g = 9.81f * Step * Step;
            // left alone it settles: what is heaped up and held at once by its membrane, its neighbours and him would tremble on
            float keep = 0.996f - (Hand >= 0 || Yield || Out < Want - 0.02f ? 0f : 0.16f * Math.Clamp((Awake - 1.5f) / 4f, 0f, 1f));
            for (int i = 0; i < n; i++)
            {
                var v = (X[i] - O[i]) * keep;
                float m = v.magnitude;
                if (m > 0.075f) v *= 0.075f / m; else if (m < 4e-4f) v *= 0.93f;
                O[i] = X[i];
                X[i] += v; X[i].y -= g;
                Touch[i] = 0;
            }
            int hand = Hand >= 0 ? Hand - First : -1;
            if (hand >= n || hand < 0) { hand = -1; Hand = -1; }
            Pairs();
            const int Its = 9;
            for (int it = 0; it < Its; it++)
            {
                if (A.Tied) X[0] = Root(A);
                if (B.Tied) X[n - 1] = Root(B);
                if (hand >= 0) { var to = HandAt - X[hand]; float tl = to.magnitude; X[hand] += to * (tl > 0.02f ? 0.02f / tl : 0.75f); }
                // as long as it is, one way along it and back
                bool fwd = (it & 1) == 0;
                for (int q = 0; q < n - 1; q++)
                {
                    int i = fwd ? q : n - 2 - q, j = i + 1;
                    float rest = i == 0 && A.Tied ? A.Len : j == n - 1 && B.Tied ? B.Len : Seg * Lg[i];
                    var d = X[j] - X[i];
                    float l = d.magnitude;
                    if (l < 1e-6f) continue;
                    float wi = W(i, hand), wj = W(j, hand), w = wi + wj;
                    if (w <= 0f) continue;
                    float k = (l - rest) / (l * w);
                    if (l < rest) k *= 0.7f;
                    X[i] += d * (k * wi); X[j] -= d * (k * wj);
                }
                // no kinks
                for (int i = 0; i < n - 2; i++)
                {
                    var d = X[i + 2] - X[i];
                    float least = (Large(i) ? 1.72f : 1.45f) * Seg, l2 = d.sqrMagnitude;
                    if (l2 >= least * least || l2 < 1e-10f) continue;
                    float l = MathF.Sqrt(l2), wi = W(i, hand), wj = W(i + 2, hand), w = wi + wj;
                    if (w <= 0f) continue;
                    float k = 0.45f * (l - least) / (l * w);
                    X[i] += d * (k * wi); X[i + 2] -= d * (k * wj);
                }
                if ((it & 1) == 0)
                {
                    // gathered by its membrane
                    for (int k = 0; k < Webs.Count; k++)
                    {
                        var b = Webs[k];
                        int i = b.A - First, j = b.B - First;
                        if (i < 0 || j >= n) continue;
                        if (Inside(i) || Inside(j)) continue;
                        var d = X[j] - X[i];
                        float l = d.magnitude;
                        if (l <= b.L || l < 1e-6f) continue;
                        float s = 0.55f * (l - b.L) / l * 0.5f;
                        X[i] += d * s; X[j] -= d * s;
                    }
                    for (int k = 0; k < Roots.Count; k++)
                    {
                        var b = Roots[k];
                        int i = b.A - First;
                        if (i < 0 || i >= n || !(b.B == 0 ? A.Tied : B.Tied)) continue;
                        var d = (b.B == 0 ? A.P : B.P) - X[i];
                        float l = d.magnitude;
                        if (l > b.L && l > 1e-6f) X[i] += d * (0.30f * (l - b.L) / l);
                    }
                    // against one another
                    for (int k = 0; k < pairs; k++)
                    {
                        int i = pa[k], j = pb[k];
                        var d = X[j] - X[i];
                        float r = (Radius(i) + Radius(j)) * 0.90f, l2 = d.sqrMagnitude;
                        if (l2 >= r * r || l2 < 1e-12f) continue;
                        float l = MathF.Sqrt(l2), wi = W(i, hand), wj = W(j, hand), w = wi + wj;
                        if (w <= 0f) continue;
                        float s = 0.6f * (l - r) / (l * w);
                        X[i] += d * (s * wi); X[j] -= d * (s * wj);
                    }
                }
                // through the wound, onto what it lies on
                bool last = it == Its - 1;
                if (A.Tied) Channel(A, true, n, last);
                if (B.Tied) Channel(B, false, n, last);
                for (int i = 0; i < n; i++)
                {
                    if (Pt[i] > 0) Rest(i, Pn[i], Pd[i], last, Gr[i]);
                    if (Qt[i] > 0) Rest(i, Qn[i], Qd[i], last, false);
                }
            }
            // (in the opening it is held all round: no quick movements)
            for (int k = 1; k < 9 && k < n - 1; k++)
            {
                if (A.Tied && k != hand) O[k] += (X[k] - O[k]) * (0.5f - 0.05f * k);
                if (B.Tied && n - 1 - k != hand) O[n - 1 - k] += (X[n - 1 - k] - O[n - 1 - k]) * (0.5f - 0.05f * k);
            }
            if (hand >= 0)
            {
                HandOff = (HandAt - X[hand]).magnitude;
                // (185) drawn by a hand it goes long like dough and stays so: nothing is left in it to spring back, whether it is let go or an end tears off
                float room = (A.Tied && A.Store > 0.01f || B.Tied && B.Store > 0.01f) && N < Cap ? 1.35f : 1.06f;
                float all = 0f; for (int i = 1; i < n - 2; i++) all += Lg[i];
                float mean = n > 3 ? all / (n - 3) : 1f; Drawn = mean - 1f;
                for (int i = 1; i < n - 2; i++)
                {
                    // (the more one bit has been drawn beyond the rest, the harder it goes: else all of it gathers in one place)
                    float s = (X[i + 1] - X[i]).magnitude / (Seg * (room + 0.8f * Math.Max(0f, Lg[i] - mean)));
                    if (s > Lg[i]) Lg[i] = Math.Min(6f, Lg[i] + (s - Lg[i]) * 0.25f);
                }
            }
            // coils drag one another along
            for (int k = 0; k < pairs; k++)
            {
                int i = pa[k], j = pb[k];
                if ((X[j] - X[i]).sqrMagnitude > 0.0011f) continue;
                var dv = ((X[j] - O[j]) - (X[i] - O[i])) * 0.09f;
                O[i] -= dv; O[j] += dv;
            }
            // the membrane rips where it is pulled too far
            for (int k = Webs.Count - 1; k >= 0; k--)
            {
                var b = Webs[k];
                int i = b.A - First, j = b.B - First;
                if (i < 0 || j >= n) { Webs.RemoveAt(k); continue; }
                float l = (X[j] - X[i]).magnitude, full = (j - i) * Seg;
                if (l < (Hand >= 0 || Yield ? Math.Min(b.L * 1.55f, full * 0.93f) : full * 0.97f)) continue;
                RippedAt = (X[i] + X[j]) * 0.5f;
                Webs.RemoveAt(k); WebsRipped++;
            }
            for (int k = Roots.Count - 1; k >= 0; k--)
            {
                var b = Roots[k];
                int i = b.A - First;
                if (i < 0 || i >= n || !(b.B == 0 ? A.Tied : B.Tied)) { Roots.RemoveAt(k); continue; }
                float l = (X[i] - (b.B == 0 ? A.P : B.P)).magnitude;
                if (l < b.L * (Hand >= 0 || Yield ? 1.35f : 2.6f)) continue;
                RippedAt = X[i]; Roots.RemoveAt(k); WebsRipped++;
            }
            // pulled apart somewhere along it (never while there is more to give)
            float most = 0f; int at = -1;
            for (int i = 2; i < n - 3; i++) { float l = (X[i + 1] - X[i]).magnitude; if (l > most) { most = l; at = i; } }
            // (176: the log had it pulled apart every time with 2 m and more still in him: it can't be now while an end has more to give, nor
            // when it hangs on nothing and only trails behind the hand; and it holds six times its length for half a second)
            bool gives = (A.Tied && A.Store > 0.01f || B.Tied && B.Store > 0.01f) && N < Cap, held = A.Tied || B.Tied;
            if (!gives && held && most > Seg * 6.0f) { torn += Step; if (torn > 0.5f) { Tear = at; torn = 0f; } } else torn = 0f;
            Sides(n);
        }

        private float W(int i, int hand) => (i == 0 && A.Tied) || (i == N - 1 && B.Tied) ? 0f : i == hand ? 0.08f : 1f;

        private void Rest(int i, V3 pn, float pd, bool last, bool floor)
        {
            float h = V3.Dot(X[i], pn) - pd - Radius(i) * 0.92f;
            if (h >= 0f) { if (h < 0.002f) Touch[i] = 1; return; }
            Touch[i] = 1;
            if (last)
            {
                float hit = -V3.Dot(X[i] - O[i], pn) / Step;
                if (hit > 0.7f && hit > Fell) { Fell = hit; FellAt = X[i]; }
            }
            X[i] -= pn * Math.Max(h, -0.003f);
            if (!last) return;
            // (pushed out of something it is not thrown off it)
            float off = V3.Dot(X[i] - O[i], pn);
            if (off > 0f) O[i] += pn * off;
            // wet: it slides, but not for ever
            var d = X[i] - O[i]; d -= pn * V3.Dot(d, pn);
            float m = d.magnitude;
            if (m < 1e-7f) return;
            // (184, owner: "little to no friction on the ground": heavy, wet and soft it clings to a floor (over 1 g), and creeps nowhere on it; on
            // his skin it slides as before)
            float stop = floor ? Math.Min(m, 0.00080f + 0.075f * m - Math.Min(0f, h) * 0.6f) : Math.Min(m, 0.00026f + 0.018f * m - Math.Min(0f, h) * 0.05f);
            X[i] -= d * (stop / m);
        }

        // Inside him it stays in the opening; outside it doesn't go back in beside it
        private void Channel(in End e, bool atA, int n, bool last)
        {
            int m = Math.Min(n, 14);
            for (int k = 1; k < m; k++)
            {
                int i = atA ? k : n - 1 - k;
                var d = X[i] - e.P;
                float h = V3.Dot(d, e.N);
                if (h > 0.10f) continue;
                var lat = d - e.N * h;
                float l = lat.magnitude, room = Math.Max(e.R - Radius(i) * 0.9f, 0.006f);
                if (k < 7 && h < 0f && l > room && l < e.R + 0.06f) X[i] -= lat * ((l - room) / l);
            }
            // (any of it, sunk into him round the opening)
            for (int i = 7; i < n - 7; i++)         // (not the ends themselves: pushed out here and held in there they shook)
            {
                var d = X[i] - e.P;
                float h = V3.Dot(d, e.N) - Radius(i) * 0.8f;
                if (h >= 0f || h < -0.13f) continue;
                float l = (d - e.N * V3.Dot(d, e.N)).magnitude;
                if (l < e.R + 0.04f) { X[i] -= e.N * Math.Max(h * 0.6f, -0.003f); Touch[i] = 1; if (last) { float off = V3.Dot(X[i] - O[i], e.N); if (off > 0f) O[i] += e.N * off; } }
            }
        }

        // coils near one another (a grid, made anew each step)
        private void Pairs()
        {
            const float C = 1f / 0.046f;
            Array.Clear(head, 0, head.Length);
            for (int i = 0; i < N; i++) { int h = Key(X[i], C); next[i] = head[h]; head[h] = i + 1; }
            pairs = 0;
            for (int i = 0; i < N; i++)
            {
                var q = X[i];
                int cx = (int)MathF.Floor(q.x * C), cy = (int)MathF.Floor(q.y * C), cz = (int)MathF.Floor(q.z * C);
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                {
                    int h = Key(cx + x, cy + y, cz + z);
                    for (int j = head[h] - 1; j > i + 2; j = next[j] - 1)      // (newest first: numbers go down along the chain)
                    {
                        float r = Radius(i) + Radius(j) + 0.004f;
                        if ((X[j] - q).sqrMagnitude > r * r) continue;
                        if (pairs >= pa.Length) { if (pa.Length >= 16384) return; Array.Resize(ref pa, pa.Length * 2); Array.Resize(ref pb, pb.Length * 2); }
                        pa[pairs] = i; pb[pairs++] = j;
                    }
                }
            }
        }
        private static int Key(V3 q, float c) => Key((int)MathF.Floor(q.x * c), (int)MathF.Floor(q.y * c), (int)MathF.Floor(q.z * c));
        private static int Key(int x, int y, int z) => (x * 73856093 ^ y * 19349663 ^ z * 83492791) & 1023;

        // which way its membrane lies: towards the point it is gathered to, turning only slowly, along with its neighbours
        private void Sides(int n)
        {
            for (int k = 0; k < Webs.Count; k++)
            {
                var b = Webs[k];
                int i = b.A - First, j = b.B - First;
                if (i < 0 || j >= n) continue;
                var d = (X[j] - X[i]).normalized * 0.05f;
                S[i] += d; S[j] -= d;
            }
            for (int i = 0; i < n; i++)
            {
                var t = (X[Math.Min(n - 1, i + 1)] - X[Math.Max(0, i - 1)]).normalized;
                var s = S[i];
                if (i > 0) s += S[i - 1] * 0.12f;
                if (i < n - 1) s += S[i + 1] * 0.12f;
                s -= t * V3.Dot(s, t);
                float m = s.magnitude;
                if (m < 1e-3f) { s = V3.Cross(t, MathF.Abs(t.y) < 0.9f ? V3.up : V3.right); m = s.magnitude; }
                S[i] = m > 1e-5f ? s * (1f / m) : V3.up;
            }
        }

        // ---------------------------------------------------------------- its skin

        internal const int Around = 12, Along = 3;
        internal const int Rings = (Cap - 1) * Along + 1 + 4;            // (+ 2 at each end: a torn end is closed)
        internal const int Verts = Rings * (Around + 1);
        internal static int[] Triangles()
        {
            var t = new int[(Rings - 1) * Around * 6];
            int o = 0;
            for (int r = 0; r < Rings - 1; r++) for (int a = 0; a < Around; a++)
            {
                int p = r * (Around + 1) + a, q = p + Around + 1;
                t[o++] = p; t[o++] = p + 1; t[o++] = q; t[o++] = p + 1; t[o++] = q + 1; t[o++] = q;
            }
            return t;
        }

        private static float Wob(float x) { float i = MathF.Floor(x), f = x - i; f = f * f * (3f - 2f * f); return Hsh(i) * (1f - f) + Hsh(i + 1f) * f; }
        private static float Hsh(float i) { float s = MathF.Sin(i * 12.9898f) * 43758.547f; return s - MathF.Floor(s); }

        // Points, normals, (angle, u in m), (large 0..1, torn 0..1), its way along + how much light reaches it. About `about`.
        // squirm: how much it still moves by itself (0..1), time for that. Returns how many points are used: the rest lie on the last one.
        private readonly V3[] Xs = new V3[Cap];
        internal int Skin(V3 about, V3[] v, V3[] nn, V2[] uv, V2[] uv2, V4[] ax, float time, float squirm, float seed)
        {
            int n = N, ring = 0, W1 = Around + 1;
            Dark(n);
            // (sharp folds rounded off: where a hand holds it, it is pulled together to nothing)
            for (int i = 0; i < n; i++) Xs[i] = X[i];
            for (int pass = 0; pass < 2; pass++)
            {
                var before = Xs[0];
                for (int i = 1; i < n - 1; i++)
                {
                    V3 me = Xs[i], a = me - before, b = Xs[i + 1] - me;
                    float la = a.magnitude, lb = b.magnitude, bend = la > 1e-5f && lb > 1e-5f ? 1f - V3.Dot(a, b) / (la * lb) : 2f;      // (0 straight .. 2 back on itself)
                    Xs[i] = me + (before + Xs[i + 1] - me * 2f) * (0.06f + 0.24f * Math.Clamp((bend - 0.25f) * 1.2f, 0f, 1f));
                    before = me;
                }
            }
            void Ring(int i, float f, float close, float past)
            {
                int i0 = Math.Max(0, i - 1), i2 = Math.Min(n - 1, i + 1), i3 = Math.Min(n - 1, i + 2);
                V3 a = Xs[i0], b = Xs[i], c = Xs[i2], d = Xs[i3];
                if (i == 0) a = b + (b - c);
                if (i2 == n - 1 && i3 == i2) d = c + (c - b);
                float f2 = f * f, f3 = f2 * f;
                var p = (b * 2f + (c - a) * f + (a * 2f - b * 5f + c * 4f - d) * f2 + (b * 3f - a - c * 3f + d) * f3) * 0.5f;
                var t = ((c - a) + (a * 2f - b * 5f + c * 4f - d) * (2f * f) + (b * 3f - a - c * 3f + d) * (3f * f2)) * 0.5f;
                float tl = t.magnitude, stretch = Math.Clamp(tl / Seg, 0.7f, 2.6f);
                t = tl > 1e-6f ? t * (1f / tl) : V3.up;
                var s = V3.Lerp(S[i], S[i2], f); s -= t * V3.Dot(s, t);
                float sl = s.magnitude;
                s = sl > 1e-4f ? s * (1f / sl) : V3.Cross(t, MathF.Abs(t.y) < 0.9f ? V3.up : V3.right).normalized;
                var e = V3.Cross(t, s);
                float u = U[i] + (U[i2] - U[i]) * f + past, big = Math.Clamp((u - LargeFrom + 0.05f) / 0.05f, 0f, 1f);
                float r = Thick + (Wide - Thick) * big;
                // uneven: fuller here, drawn in there
                float small = 0.86f + 0.36f * Wob(u * 24f + seed) - 0.34f * MathF.Pow(Wob(u * 37f + seed * 3f), 4f);
                float pouch = MathF.Abs(MathF.Sin(u * 95f + 1.5f * Wob(u * 9f)));
                float large = 0.74f + 0.34f * MathF.Sqrt(pouch);
                r *= small + (large - small) * big;
                r *= Math.Clamp(1f / MathF.Sqrt(stretch), 0.62f, 1.10f);
                if (squirm > 0f) { float w = u * 5.5f - time * 0.32f + seed; w -= MathF.Floor(w); w = (w - 0.5f) * 7f; r *= 1f - 0.24f * squirm * MathF.Exp(-w * w); }
                r *= close;
                int k = f < 0.5f ? i : i2;
                var near = V3.Lerp(Near[i], Near[i2], f);
                bool lie = Pt[k] > 0; V3 pn = Pn[k]; float pd = Pd[k];
                if (lie && i != i2 && Pt[i] > 0 && Pt[i2] > 0) { pn = V3.Lerp(Pn[i], Pn[i2], f).normalized; pd = V3.Dot(pn, V3.Lerp(X[i] - Pn[i] * (V3.Dot(X[i], Pn[i]) - Pd[i]), X[i2] - Pn[i2] * (V3.Dot(X[i2], Pn[i2]) - Pd[i2]), f)); }
                float torn = close < 0.999f ? 1f : 0f;
                // where it comes out of him: bloody, and dark in the wound
                float deep = 0f;
                if (A.Tied) deep = 1f - (i + f) / 6f;
                if (B.Tied) deep = Math.Max(deep, 1f - (n - 1 - i - f) / 6f);
                if (deep > 0f) torn = Math.Max(torn, Math.Clamp(deep * 1.7f - 0.9f * Wob(u * 90f + seed * 5f), 0f, 0.95f)); else deep = 0f;
                int o = ring * W1;
                for (int j = 0; j <= Around; j++)
                {
                    float an = j * (2f * MathF.PI / Around);
                    float ca = MathF.Cos(an), sa = MathF.Sin(an), rr = r;
                    // the fat along its membrane
                    if (big < 0.5f) { float edge = Math.Max(0f, ca); rr *= 1f + 0.55f * edge * edge * edge * edge * Wob(u * 60f + seed * 7f); }
                    else rr *= 1f - 0.10f * MathF.Pow(MathF.Abs(MathF.Cos(an * 1.5f)), 6f);      // (three bands draw it in)
                    var out1 = s * ca + e * sa;
                    var q = p + out1 * rr;
                    var no = out1;
                    float sky = 0.72f * (1f - Math.Clamp(V3.Dot(near, out1), 0f, 1f) * 0.68f) * (1f - 0.66f * deep * deep);      // (176: darker as a whole, owner: "a bit too bright")
                    if (lie)
                    {
                        float h = V3.Dot(q, pn) - pd, up = 0.5f * (h + MathF.Sqrt(h * h + 1.2e-5f));
                        if (h < 0.012f) { q += pn * (up - h); float side = Math.Clamp(V3.Dot(out1, pn) + 0.9f, 0f, 1f); sky *= 0.35f + 0.65f * Math.Max(side, Math.Clamp(up / 0.02f, 0f, 1f)); }
                    }
                    v[o + j] = q - about; nn[o + j] = no;
                    uv[o + j] = new V2(an, u); uv2[o + j] = new V2(big, torn);
                    ax[o + j] = new V4(t.x, t.y, t.z, sky);
                }
                ring++;
            }
            if (n < 2) return 0;
            Ring(0, 0f, 0.02f, -0.004f); Ring(0, 0f, A.Tied ? 1f : 0.86f, -0.001f);
            for (int i = 0; i < n - 1; i++) for (int k = 0; k < Along; k++) Ring(i, k / (float)Along, 1f, 0f);
            Ring(n - 1, 0f, 1f, 0f);
            Ring(n - 1, 0f, B.Tied ? 1f : 0.86f, 0.001f); Ring(n - 1, 0f, 0.02f, 0.004f);
            int used = ring * W1;
            if (used < v.Length) { var last = v[used - 1]; for (int i = used; i < v.Length; i++) { v[i] = last; nn[i] = V3.up; uv[i] = uv2[i] = default; ax[i] = new V4(0f, 1f, 0f, 1f); } }
            return used;
        }

        // where its coils lie against one another
        private void Dark(int n)
        {
            for (int i = 0; i < n; i++) Near[i] = default;
            if (!Asleep || pairs == 0) Pairs();
            for (int k = 0; k < pairs; k++)
            {
                int i = pa[k], j = pb[k];
                if (i >= n || j >= n) continue;
                var d = (X[j] - X[i]).normalized * 0.42f;
                Near[i] += d; Near[j] -= d;
            }
        }
    }
}
