using System;

namespace CarlFlow
{

/// <summary>
/// (171) A piece of skin torn off him, as a cloth: points in rows, held together by how long the skin between them is; it falls, folds over
/// what it lies on (rays; whoever lies under it: SkinDistance), hardly slides, comes to rest. No Unity types but V3: the bench runs the same
/// (TempPelt.cs). Who holds it, whom it may lie on and drawing it: FlowCore.Skin.cs.
/// </summary>
internal sealed class SkinCloth
{
    public delegate bool Ray(V3 from, V3 dir, float len, out V3 at, out V3 n);
    public int C, N;                                         // strips across, points along each
    public V3[] X, Was, Pn, Pp; public byte[] For;           // its points (the world); what each lies on (a plane), for how many steps more
    public float[] Down, Side, Diag, Gag;
    public int DC, DN; public V3[] Dx, Dn, Mp, Mn; public float[] Dt;      // as it is drawn: twice as fine; its mesh's points
    private V3[] sk; private float[] hh, fr;
    public V3? Hold; public float[] Firm; public V3[] Off;   // held: where the hand is, how firmly it has each point, where they are from it
    public bool Asleep, Fell; public float Still, Fastest; public int Lies;
    private int turn; private float[] far;

    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    public V3 Mid => X[C / 2 * N + N / 2];
    public V3 End => X[C / 2 * N + N - 1];                   // (the end he was peeled from)

    /// <summary>off a flap as it lay (at, nn: its points and ways out of its skin side now, in the world); null: that flap can't be read</summary>
    public static SkinCloth Of(FleshOpen.LaidFlap lay, V3[] at, V3[] nn, Random rnd)
    {
        int C = Math.Clamp((lay.FC + 1) / 2, 5, 17), N = Math.Clamp((lay.FR + 1) / 2, 6, 20), n = C * N;
        var p = new SkinCloth { C = C, N = N, X = new V3[n], Pn = new V3[n], Pp = new V3[n], For = new byte[n], Down = new float[n], Side = new float[n], Diag = new float[n], Gag = new float[n] };
        void Look(float c, float r, out int a, out float x, out float y)
        {
            c *= lay.FC - 1f; r *= lay.FR - 1f;
            int i = Math.Clamp((int)c, 0, lay.FC - 2), j = Math.Clamp((int)r, 0, lay.FR - 2);
            x = c - i; y = r - j; a = i * lay.FR + j;
        }
        V3 Mix3(V3[] f, float c, float r) { Look(c, r, out int a, out float x, out float y); int d = a + lay.FR; return (f[a] * (1f - y) + f[a + 1] * y) * (1f - x) + (f[d] * (1f - y) + f[d + 1] * y) * x; }
        void Mix2(float c, float r, out float u, out float v)
        {
            Look(c, r, out int a, out float x, out float y); int d = a + lay.FR; var f = lay.Flat;
            u = (f[a].x * (1f - y) + f[a + 1].x * y) * (1f - x) + (f[d].x * (1f - y) + f[d + 1].x * y) * x;
            v = (f[a].y * (1f - y) + f[a + 1].y * y) * (1f - x) + (f[d].y * (1f - y) + f[d + 1].y * y) * x;
        }
        var fu = new float[n]; var fv = new float[n];
        float whole = 0f, wide = 0f;
        for (int c = 0; c < C; c++)
            for (int r = 0; r < N; r++)
            {
                int i = c * N + r;
                p.X[i] = Mix3(at, c / (C - 1f), r / (N - 1f));
                Mix2(c / (C - 1f), r / (N - 1f), out fu[i], out fv[i]);
                if (!float.IsFinite(p.X[i].x + p.X[i].y + p.X[i].z)) return null;
                whole = Math.Max(whole, fv[i]); wide = Math.Max(wide, MathF.Abs(fu[i]));
            }
        // its skin side, as FlapMesh takes it (from how its strips and rows run)
        p.DC = 2 * C - 1; p.DN = 2 * N - 1;
        int dn = p.DC * p.DN;
        p.Dx = new V3[dn]; p.Dn = new V3[dn]; p.Dt = new float[dn];
        p.Smooth();
        float vote = 0f;
        for (int c = 0; c < p.DC; c += 2) for (int r = 0; r < p.DN; r += 2) vote += Dot(p.Dn[c * p.DN + r], Mix3(nn, c / (p.DC - 1f), r / (p.DN - 1f)));
        bool turned = vote < 0f;
        if (turned)
            for (int c = 0; c < C / 2; c++)
                for (int r = 0; r < N; r++)
                {
                    int a = c * N + r, b = (C - 1 - c) * N + r;
                    (p.X[a], p.X[b]) = (p.X[b], p.X[a]); (fu[a], fu[b]) = (fu[b], fu[a]); (fv[a], fv[b]) = (fv[b], fv[a]);
                }
        float Len(int a, int b) { float x = fu[a] - fu[b], y = fv[a] - fv[b]; return MathF.Max(MathF.Sqrt(x * x + y * y), 1e-4f); }
        for (int c = 0; c < C; c++)
            for (int r = 0; r < N; r++)
            {
                int i = c * N + r;
                if (r > 0) p.Down[i] = Len(i, i - 1);
                if (c > 0) { p.Side[i] = Len(i, i - N); if (r > 0) { p.Diag[i] = Len(i, i - N - 1); p.Gag[i] = Len(i - 1, i - N); } }
            }
        p.Was = (V3[])p.X.Clone();
        p.sk = new V3[dn]; p.hh = new float[dn]; p.fr = new float[dn];
        for (int c = 0; c < p.DC; c++)
            for (int r = 0; r < p.DN; r++)
            {
                int i = c * p.DN + r;
                float a = c / (p.DC - 1f), b = r / (p.DN - 1f);
                p.sk[i] = Mix3(lay.Sk, turned ? 1f - a : a, b);
                p.hh[i] = 0.02f + b * whole;
                p.fr[i] = Math.Max(0f, Math.Min(Math.Min(b, 1f - b) * whole, Math.Min(a, 1f - a) * wide * 2f));
                p.Dt[i] = 0.0032f * (0.85f + 0.3f * (float)rnd.NextDouble());
            }
        p.Smooth();
        return p;
    }
    /// <summary>its mesh, round a middle</summary>
    public TornHead.Part Build(V3 mid)
    {
        int dn = DC * DN;
        var local = new V3[dn];
        for (int i = 0; i < dn; i++) local[i] = Dx[i] - mid;
        var m = new TornHead.Part();
        FleshOpen.FlapMesh(m, DC, DN, local, Dn, local, Dn, sk, new float[dn], hh, Dt, fr, new V4[DC], true);
        Mp = new V3[m.P.Count]; Mn = new V3[m.P.Count];
        return m;
    }
    /// <summary>its mesh's points as it lies now, round its middle (Mp, Mn)</summary>
    public void Pose(V3 mid)
    {
        Smooth();
        FleshOpen.FlapPose(DC, DN, Dx, Dn, Dt, Mp, Mn);
        for (int i = 0; i < Mp.Length; i++) Mp[i] -= mid;
    }

    // twice as fine as its cloth, on a curve through its points; and its normals
    private void Smooth()
    {
        static V3 Half(V3 a, V3 b, V3 c, V3 d) => (b + c) * 0.5625f - (a + d) * 0.0625f;
        for (int c = 0; c < C; c++)
        {
            int f = c * N, t = 2 * c * DN;
            for (int r = 0; r < N; r++) Dx[t + 2 * r] = X[f + r];
            for (int r = 0; r + 1 < N; r++) Dx[t + 2 * r + 1] = Half(X[f + Math.Max(r - 1, 0)], X[f + r], X[f + r + 1], X[f + Math.Min(r + 2, N - 1)]);
        }
        for (int c = 0; c + 1 < C; c++)
        {
            int a = 2 * Math.Max(c - 1, 0) * DN, b = 2 * c * DN, d = 2 * (c + 1) * DN, e = 2 * Math.Min(c + 2, C - 1) * DN, t = (2 * c + 1) * DN;
            for (int r = 0; r < DN; r++) Dx[t + r] = Half(Dx[a + r], Dx[b + r], Dx[d + r], Dx[e + r]);
        }
        for (int c = 0; c < DC; c++)
            for (int r = 0; r < DN; r++)
            {
                V3 q = Cross(Dx[Math.Min(c + 1, DC - 1) * DN + r] - Dx[Math.Max(c - 1, 0) * DN + r], Dx[c * DN + Math.Min(r + 1, DN - 1)] - Dx[c * DN + Math.Max(r - 1, 0)]);
                float l = q.magnitude;
                Dn[c * DN + r] = l > 1e-9f ? q * (1f / l) : new V3(0f, 1f, 0f);
            }
    }

    public void Wake() { Asleep = false; Still = 0f; for (int i = 0; i < X.Length; i++) { Was[i] = X[i]; For[i] = 0; } }
    /// <summary>a fistful of it, bunched</summary>
    public void Take(V3 at)
    {
        Wake();
        Hold = at;
        Firm = new float[X.Length]; Off = new V3[X.Length];
        int near = 0;
        for (int i = 1; i < X.Length; i++) if ((X[i] - at).sqrMagnitude < (X[near] - at).sqrMagnitude) near = i;
        for (int i = 0; i < X.Length; i++)
        {
            V3 d = X[i] - X[near];
            if (i != near && d.magnitude > 0.022f) continue;
            Firm[i] = i == near ? 1f : 0.7f; Off[i] = d * 0.45f;
        }
        // (how far each point is from the hand through the skin)
        far = new float[X.Length];
        Array.Fill(far, 9f);
        far[near] = 0f;
        for (bool more = true; more;)
        {
            more = false;
            void Try(int a, int b, float l) { if (far[a] > far[b] + l + 1e-5f) { far[a] = far[b] + l; more = true; } if (far[b] > far[a] + l + 1e-5f) { far[b] = far[a] + l; more = true; } }
            for (int c = 0; c < C; c++)
                for (int r = 0; r < N; r++)
                {
                    int i = c * N + r;
                    if (r > 0) Try(i, i - 1, Down[i]);
                    if (c > 0) { Try(i, i - N, Side[i]); if (r > 0) { Try(i, i - N - 1, Diag[i]); Try(i - 1, i - N, Gag[i]); } }
                }
        }
    }
    public void Drop() { Hold = null; Firm = null; Fell = false; }

    /// <summary>one step of h seconds (1/90). skin: whoever may lie under it, in a space of its own (into, back: 3 rows of 4)</summary>
    public void Step(float h, SkinDistance skin, float[] into, float[] back, Ray ray)
    {
        int n = C * N;
        float fall = 9.81f * h * h;
        Fastest = 0f; Lies = 0;
        for (int i = 0; i < n; i++)
        {
            V3 v = (X[i] - Was[i]) * 0.988f;
            // (the air: it is slower broadside on)
            { int q = 2 * (i / N) * DN + 2 * (i % N); V3 nq = Dn[q]; v -= nq * (Dot(v, nq) * 0.03f); }
            float l = v.magnitude;
            Fastest = Math.Max(Fastest, l);
            if (l > 0.13f) v = v * (0.13f / l);              // (12 m/s)
            Was[i] = X[i];
            X[i] += v + new V3(0f, -fall, 0f);
        }
        // ---- what lies under it, in front of it (a third of its points each step)
        turn = (turn + 1) % 3;
        for (int i = 0; i < n; i++)
        {
            if (For[i] > 0) For[i]--;
            V3 v = X[i] - Was[i];
            float l = v.magnitude;
            bool fast = l > 0.012f;
            if (!fast && i % 3 != turn) continue;
            V3 dir = fast ? v * (1f / l) : new V3(0f, -1f, 0f);
            float up = fast ? 0.01f : 0.035f;
            if (ray(Was[i] - dir * up, dir, up + 0.012f + l * 1.2f + (fast ? 0f : 0.02f), out V3 at, out V3 nn)) { Pn[i] = nn; Pp[i] = at; For[i] = 5; }
        }
        for (int k = 0; k < 4; k++)
        {
            for (int c = 0; c < C; c++)
                for (int r = 0; r < N; r++)
                {
                    int i = c * N + r;
                    if (r > 0) Pull(i, i - 1, Down[i], 1f, false);
                    if (c > 0)
                    {
                        Pull(i, i - N, Side[i], 0.9f, false);
                        if (r > 0) { Pull(i, i - N - 1, Diag[i], 0.35f, false); Pull(i - 1, i - N, Gag[i], 0.35f, false); }
                    }
                    // (skin with the fat on it folds round, not sharply)
                    if (r > 1) Pull(i, i - 2, (Down[i] + Down[i - 1]) * 0.90f, 0.5f, true);
                    if (c > 1) Pull(i, i - 2 * N, (Side[i] + Side[i - N]) * 0.90f, 0.5f, true);
                    if (r > 4) Pull(i, i - 5, (Down[i] + Down[i - 1] + Down[i - 2] + Down[i - 3] + Down[i - 4]) * 0.72f, 0.35f, true);
                    if (c > 4) Pull(i, i - 5 * N, (Side[i] + Side[i - N] + Side[i - 2 * N] + Side[i - 3 * N] + Side[i - 4 * N]) * 0.72f, 0.35f, true);
                }
            if (Hold is { } hand && Firm != null) for (int i = 0; i < n; i++) if (Firm[i] > 0f) X[i] += (hand + Off[i] - X[i]) * Firm[i];
            for (int i = 0; i < n; i++)
            {
                if (For[i] > 0)
                {
                    float d = 0.0045f - Dot(X[i] - Pp[i], Pn[i]);
                    if (d > 0f && d < 0.10f) Touch(i, Pn[i], d);
                    if (k == 3 && d > -0.0012f && d < 0.10f) Lies++;
                }
                if (skin != null)
                {
                    float d = 0.0052f - skin.At(To(into, X[i]), out V3 qn);
                    if (d > 0f)
                    {
                        V3 w = new(back[0] * qn.x + back[1] * qn.y + back[2] * qn.z, back[4] * qn.x + back[5] * qn.y + back[6] * qn.z, back[8] * qn.x + back[9] * qn.y + back[10] * qn.z);
                        float l = w.magnitude;
                        if (l > 1e-6f) Touch(i, w * (1f / l), Math.Min(d, 0.015f));
                    }
                    if (k == 3 && d > -0.0012f) Lies++;
                }
            }
        }
        // held: nowhere farther from the hand than the skin between is long
        if (Hold is { } h0 && far != null)
            for (int i = 0; i < n; i++)
            {
                V3 d = X[i] - h0;
                float l = d.magnitude, may = far[i] * 1.06f + 0.004f;
                if (l > may) { d = d * (may / l); X[i] = h0 + d; }
            }
        Still = Fastest < 0.0011f && Hold == null && Lies > 3 ? Still + h : 0f;
        if (Still > 0.5f) Asleep = true;
    }
    private static V3 To(float[] m, V3 p) => new(m[0] * p.x + m[1] * p.y + m[2] * p.z + m[3], m[4] * p.x + m[5] * p.y + m[6] * p.z + m[7], m[8] * p.x + m[9] * p.y + m[10] * p.z + m[11]);
    private void Pull(int a, int b, float want, float k, bool atLeast)
    {
        V3 d = X[b] - X[a];
        float l = d.magnitude;
        if (l < 1e-7f || (atLeast && l >= want)) return;
        d = d * ((l - want) / l * k * 0.5f);
        X[a] += d; X[b] -= d;
    }
    // (wet: it hardly slides, and doesn't bounce)
    private void Touch(int i, V3 nn, float by)
    {
        X[i] += nn * by;
        V3 v = X[i] - Was[i], t = v - nn * Dot(v, nn);
        float l = t.magnitude, hold = by * 1.6f + 0.0006f;
        Was[i] += l <= hold ? t : t * (hold / l);
        float outw = Dot(X[i] - Was[i], nn);
        if (outw > 0f) Was[i] += nn * outw;
    }
}
}