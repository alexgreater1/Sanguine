using System;
using System.Collections.Generic;

namespace CarlFlow
{

/// <summary>
/// The torn end of an arm or a leg (no Unity types but V3, so it can be tested alone), made like a torn head
/// (TornHead): the game cuts it flat, this stands on that flat cut. Skin carried on past it in curling flaps, lumpy
/// meat in bundles over the whole face, the broken bone (or two) standing out of it, shreds. One is made for each side.
/// The same kinds of surface as TornHead.Part, for the same shader.
/// </summary>
internal sealed partial class TornLimb
{
    private const int Az = 120, Rows = 31;
    private const float Lo = -0.055f, Step = 0.005f;
    private readonly V3 o, n, e1, e2;
    private readonly float[] far = new float[Rows * Az], edge = new float[Az];
    private readonly V3[] nor = new V3[Rows * Az], map = new V3[Rows * Az];
    private readonly bool[] sure = new bool[Rows * Az];
    // (87) his skin really meets the cut there (not where the next part's own face goes on: his trunk split front from back)
    private readonly bool[] real = new bool[Az];
    public float Real = 1f;                                  // how much of its outline is his skin
    public bool Ok;
    private bool trunk0;
    public float R, Seen;                                   // its mean radius; how much of its skin was read (0..1)
    public float Stretch = 1f;                               // its longest way out of the middle over its shortest: cut lengthwise > ~2.4
    public V3 Mid => o;
    public V3 Out => n;

    // face: the flat cut's triangles; n: out of it (towards what is missing); tris, norms, uvs: his skin, three points a triangle;
    // trunk: his trunk cut through (87): a face up to ~50 cm out of its middle
    public TornLimb(List<V3> tris, List<V3> norms, List<V2> uvs, List<V3> face, V3 up, bool trunk = false)
    {
        float most0 = trunk ? 0.50f : 0.35f;
        n = Unit(up);
        V3 sum = default;
        float area = 0f;
        for (int t = 0; t + 2 < face.Count; t += 3)
        {
            float a = Cross(face[t + 1] - face[t], face[t + 2] - face[t]).magnitude;
            sum += (face[t] + face[t + 1] + face[t + 2]) * (a / 3f);
            area += a;
        }
        if (area < 1e-5f) return;
        o = sum * (1f / area);
        e1 = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, new V3(0f, 1f, 0f)) : Cross(n, new V3(1f, 0f, 0f)));
        e2 = Cross(n, e1);
        // its outline
        for (int t = 0; t + 2 < face.Count; t += 3)
            for (int e = 0; e < 3; e++)
            {
                V3 a = face[t + e] - o, b = face[t + (e + 1) % 3] - o;
                Across(Dot(a, e1), Dot(a, e2), Dot(b, e1), Dot(b, e2), (i, r, u) => { if (r > edge[i]) edge[i] = r; });
            }
        int known = 0;
        float most = 0f, least = 9f;
        // (cut lengthwise a face may be 30 cm long: up to 35 cm out)
        for (int i = 0; i < Az; i++) if (edge[i] > 0.008f && edge[i] < most0) { R += edge[i]; known++; most = Math.Max(most, edge[i]); least = Math.Min(least, edge[i]); } else edge[i] = 0f;
        if (known < Az / 3) return;
        R /= known;
        Stretch = most / Math.Max(least, 0.004f);
        for (int i = 0; i < Az; i++)
        {
            if (edge[i] > 0f) continue;
            // (between the nearest that are known)
            int a = 1, b = 1;
            while (edge[(i + Az - a) % Az] <= 0f && a < Az) a++;
            while (edge[(i + b) % Az] <= 0f && b < Az) b++;
            edge[i] = -(edge[(i + Az - a) % Az] * b + edge[(i + b) % Az] * a) / (a + b);
        }
        for (int i = 0; i < Az; i++) edge[i] = MathF.Abs(edge[i]);
        trunk0 = trunk;

        // his skin, row by row up and down from the cut
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            V3 a = tris[t] - o, b = tris[t + 1] - o, c = tris[t + 2] - o;
            float ha = Dot(a, n), hb = Dot(b, n), hc = Dot(c, n), lo = Math.Min(ha, Math.Min(hb, hc)), hi = Math.Max(ha, Math.Max(hb, hc));
            if (hi < Lo || lo > Lo + Step * Rows || hi - lo < 1e-6f) continue;
            for (int j = Math.Max(0, (int)MathF.Ceiling((lo - Lo) / Step)); j < Rows; j++)
            {
                float h = Lo + Step * j;
                if (h > hi) break;
                // where this triangle goes through that height: from one of its sides to another
                V3 p = default, q = default, np = default, nq = default;
                V2 up0 = default, uq = default;
                int got = 0;
                for (int e = 0; e < 3 && got < 2; e++)
                {
                    int f = (e + 1) % 3;
                    float x = e == 0 ? ha : e == 1 ? hb : hc, y = f == 0 ? ha : f == 1 ? hb : hc;
                    if ((x < h) == (y < h)) continue;
                    float k = (h - x) / (y - x);
                    V3 w = (tris[t + e] + (tris[t + f] - tris[t + e]) * k) - o, nn = norms[t + e] + (norms[t + f] - norms[t + e]) * k;
                    V2 m = uvs != null ? uvs[t + e] + (uvs[t + f] - uvs[t + e]) * k : default;
                    if (got++ == 0) { p = w; np = nn; up0 = m; } else { q = w; nq = nn; uq = m; }
                }
                if (got < 2) continue;
                int row = j * Az;
                Across(Dot(p, e1), Dot(p, e2), Dot(q, e1), Dot(q, e2), (i, r, u) =>
                {
                    // (the arm beside him, the trunk behind it: not)
                    if (r < edge[i] * 0.55f || r > edge[i] * 1.7f) return;
                    int at = row + i;
                    if (sure[at] && MathF.Abs(far[at] - edge[i]) <= MathF.Abs(r - edge[i])) return;
                    sure[at] = true;
                    far[at] = r;
                    nor[at] = Unit(np + (nq - np) * u);
                    map[at] = uvs != null ? new V3(up0.x + (uq.x - up0.x) * u, up0.y + (uq.y - up0.y) * u, 1f) : default;
                });
            }
        }
        int zero = (int)MathF.Round(-Lo / Step), seen = 0;
        foreach (bool s in sure) if (s) seen++;
        Seen = seen / (float)sure.Length;
        int reals = 0;
        for (int i = 0; i < Az; i++)
        {
            for (int j = Math.Max(0, zero - 1); j <= Math.Min(Rows - 1, zero + 1) && !real[i]; j++)
                real[i] = sure[j * Az + i] && MathF.Abs(far[j * Az + i] - edge[i]) < 0.15f * edge[i] + 0.004f;
            if (real[i]) reals++;
        }
        Real = reals / (float)Az;
        // (92: his trunk: the game's face may stop short of his skin; our face went only as far, and between them one looked into him,
        // owner: "you can see inside him". Out to his skin where it was read at the cut, up to a third more)
        if (trunk0)
            for (int i = 0; i < Az; i++)
            {
                int k = zero * Az + i;
                if (sure[k] && far[k] > edge[i] && far[k] < edge[i] * 1.35f) { edge[i] = far[k]; if (!real[i]) { real[i] = true; reals++; } }
            }
        Real = reals / (float)Az;
        // what wasn't there to read goes on as the nearest that was; and at the cut it is exactly as wide as that
        for (int i = 0; i < Az; i++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float was = 0f;
                V3 wasN = Dir(6.2831853f * i / Az);
                if (sure[zero * Az + i]) { was = far[zero * Az + i]; wasN = nor[zero * Az + i]; }
                else for (int j = zero; j >= 0 && j < Rows; j += side) if (sure[j * Az + i]) { was = far[j * Az + i]; wasN = nor[j * Az + i]; break; }
                if (was <= 0f) was = edge[i];
                for (int j = zero; j >= 0 && j < Rows; j += side)
                {
                    int k = j * Az + i;
                    if (sure[k]) { was = far[k]; wasN = nor[k]; }
                    else { far[k] = was; nor[k] = wasN; }
                }
            }
            float by = Math.Clamp(edge[i] / Math.Max(far[zero * Az + i], 1e-4f), 0.6f, 1.6f) - 1f;
            for (int j = 0; j < Rows; j++) far[j * Az + i] *= 1f + by * (1f - Step01(0.004f, 0.045f, MathF.Abs(Lo + Step * j)));
        }
        Ok = true;
    }

    private delegate void Hit(int i, float r, float u);
    // which directions a side (a to b, in the face's own two axes) crosses, and how far out
    private static void Across(float ax, float ay, float bx, float by, Hit hit)
    {
        // (87: a side running through the middle itself crosses no direction but its own, but the sums below made a far hit out of it
        // on the opposite one: a bench torso's face reached 31 cm out at its front)
        if (ax * ax + ay * ay < 1e-8f || bx * bx + by * by < 1e-8f) return;
        float dx = bx - ax, dy = by - ay, aa = MathF.Atan2(ay, ax), turn = MathF.Atan2(ax * by - ay * bx, ax * bx + ay * by);
        if (turn < 0f) { aa += turn; turn = -turn; }
        if (turn < 1e-6f || turn > 3.0f) return;
        int from = (int)MathF.Ceiling(aa / 6.2831853f * Az - 0.001f), to = (int)MathF.Floor((aa + turn) / 6.2831853f * Az + 0.001f);
        for (int k = from; k <= to; k++)
        {
            float an = 6.2831853f * k / Az, cx = MathF.Cos(an), cy = MathF.Sin(an), det = cx * dy - cy * dx;
            if (MathF.Abs(det) < 1e-9f) continue;
            float r = (ax * dy - ay * dx) / det, u = (ax * cy - ay * cx) / det;
            if (u < -0.01f || u > 1.01f) continue;           // (not on the side itself)
            if (r > 0f) hit(((k % Az) + Az) % Az, r, Math.Clamp(u, 0f, 1f));
        }
    }

    private V3 Dir(float az) => e1 * MathF.Cos(az) + e2 * MathF.Sin(az);
    public float Around(V3 d) => MathF.Atan2(Dot(d, e2), Dot(d, e1));
    // a place on the skin at the cut (that way out of the middle)
    public V3 OnEdge(float az, out V3 radial) { radial = Dir(az); return o + radial * Skin(az, 0f, out _); }

    private float Skin(float az, float h, out V3 nn)
    {
        float x = az / 6.2831853f * Az, y = Math.Clamp((h - Lo) / Step, 0f, Rows - 1.001f);
        x -= MathF.Floor(x / Az) * Az;
        int i = (int)x % Az, j = (int)y, i1 = (i + 1) % Az;
        float u = x - (int)x, v = y - j;
        int a = j * Az + i, b = j * Az + i1, c = a + Az, d = b + Az;
        nn = Unit((nor[a] * (1f - u) + nor[b] * u) * (1f - v) + (nor[c] * (1f - u) + nor[d] * u) * v);
        return (far[a] * (1f - u) + far[b] * u) * (1f - v) + (far[c] * (1f - u) + far[d] * u) * v;
    }
    private V3 Map(float az, float h)
    {
        float x = az / 6.2831853f * Az, y = Math.Clamp((h - Lo) / Step, 0f, Rows - 1.001f);
        x -= MathF.Floor(x / Az) * Az;
        int i = (int)x % Az, j = (int)y, i1 = (i + 1) % Az;
        float u = x - (int)x, v = y - j;
        V3 a = map[j * Az + i], b = map[j * Az + i1], c = map[(j + 1) * Az + i], d = map[(j + 1) * Az + i1];
        if (a.z + b.z + c.z + d.z < 3.5f) return default;
        if (Math.Max(Math.Max(MathF.Abs(a.x - d.x), MathF.Abs(b.x - c.x)), Math.Max(MathF.Abs(a.y - d.y), MathF.Abs(b.y - c.y))) > 0.06f) return default;
        return (a * (1f - u) + b * u) * (1f - v) + (c * (1f - u) + d * u) * v;
    }

    // (156) His neck's stump with every cut that bounds it. The last cut (planes[0], faces[0]) had meat over it, trimmed where an earlier
    // burst's cut runs across the same stump; that cut's own face had nothing: the older rims go with the neck and so do the game's flat
    // faces, and one looked through a hole with straight edges at the inside of his skin (capture 20261222-200442, a big dark flat plate).
    // Torn meat over each of them, each trimmed by the others. null: the last cut's outline wasn't found
    public static TornHead.Part OverAll(List<V3> tris, List<V3> norms, List<V2> uvs, List<SkullHollow.Plane> planes, List<List<V3>> faces, float seed, out float seen, out int covered)
    {
        TornHead.Part all = null;
        seen = 0f; covered = 0;
        for (int i = 0; i < planes.Count; i++)
        {
            var l = new TornLimb(tris, norms, uvs, faces[i], planes[i].N);
            if (i == 0) seen = l.Seen;
            if (!l.Ok) { if (i == 0) return null; continue; }
            var rest = new List<SkullHollow.Plane>();
            for (int k = 0; k < planes.Count; k++) if (k != i) rest.Add(planes[k]);
            float s = (seed + 0.37f * i) % 1f;
            // (the backbone's stub in the last cut only; lower flaps on the others)
            var m = l.Rim(Math.Clamp(l.R * 0.5f, 0.018f, 0.034f) * (i == 0 ? 1f : 0.75f), Math.Clamp(l.R * 0.3f, 0.012f, 0.024f), i == 0 ? 1 : 0, s, seed, rest.Count > 0 ? rest : null);
            if (i == 0) { all = m; continue; }
            if (m.T.Count < 30) continue;
            m.Tips.RemoveAll(p => TornHead.Outside(p, rest));
            all.Append(m);
            covered++;
        }
        // where two of them meet: a lumpy ridge of meat along it (each ends a few mm short of the other: thin slits one saw into him through)
        for (int i = 0; i < planes.Count; i++)
            for (int k = i + 1; k < planes.Count; k++)
            {
                V3 a = planes[i].N, b = planes[k].N, line = Cross(a, b);
                if (line.magnitude < 0.2f || faces[i] == null) continue;
                line = Unit(line);
                float lo = 9f, hi = -9f;
                V3 some = default;
                void Meets(V3 p) { float t = Dot(p, line); if (t < lo) { lo = t; some = p - line * t; } if (t > hi) hi = t; }
                var f = faces[i];
                for (int t = 0; t + 2 < f.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        V3 p = f[t + e], q = f[t + (e + 1) % 3];
                        float dp = Dot(p - planes[k].P, b), dq = Dot(q - planes[k].P, b);
                        if (MathF.Abs(dp) < 0.0015f) Meets(p);
                        else if ((dp < 0f) != (dq < 0f) && MathF.Abs(dq) >= 0.0015f) Meets(p + (q - p) * (dp / (dp - dq)));
                    }
                if (hi - lo < 0.012f) continue;
                V3 inward = Unit((a + b) * -1f), e1 = inward * -1f, e2 = Cross(line, e1);
                const int Sides = 12;
                int steps = Math.Clamp((int)((hi - lo) / 0.0025f), 6, 140);
                var ridge = new TornHead.Part();
                var id = new int[Sides * (steps + 1)];
                var rest = new List<SkullHollow.Plane>();
                for (int z = 0; z < planes.Count; z++) if (z != i && z != k) rest.Add(planes[z]);
                for (int s = 0; s <= steps; s++)
                {
                    float t = lo + (hi - lo) * s / steps, end = Math.Min(t - lo, hi - t), fat = 0.35f + 0.65f * MathF.Sqrt(Math.Clamp(end / 0.012f, 0f, 1f));
                    V3 c = some + line * t + inward * (0.0035f + 0.0025f * Noise(new V3(t * 70f, seed * 31f, i)));
                    for (int d = 0; d < Sides; d++)
                    {
                        float ang = 6.2831853f * d / Sides, r = 0.0085f * fat * (0.72f + 0.62f * Noise(new V3(t * 150f + 5f, MathF.Cos(ang) * 1.5f + seed * 17f, MathF.Sin(ang) * 1.5f + k)));
                        id[d * (steps + 1) + s] = ridge.Add(c + (e1 * MathF.Cos(ang) + e2 * MathF.Sin(ang)) * r, 1f, 0.012f, 0f, 0.85f);
                    }
                }
                TornHead.Sheet(ridge, id, Sides, steps + 1, rest.Count > 0 ? rest : null, true);
                TornHead.Finish(ridge);
                all.Append(ridge);
            }
        return all;
    }

    // bones: 1 one (upper arm, thigh), 2 two alike (forearm), 3 a thick and a thin one (shin). high: how far its flaps
    // stand at most (m); bone: how far the bone does. both: the same for the two sides of one cut (the bones lie
    // alike). strap: > -9: the way round where it still hangs on by its skin, strapWide to either side: no flaps there
    // clean: cut by a blade, not torn (owner: "amputated limbs have the same gore as the base game, they should use ours"): a low lip of
    // skin, a thick ring of fat, the meat cut flat with its bundles in low relief, the bone cut flat (marrow showing), no shreds
    // bones 0: none (cut lengthwise, along the bone). spine: through his neck, the way to his back (the backbone lies there, his
    // windpipe in front: a pale ring round a dark hole)
    // trunk (87): his trunk cut in two: the face flat and finer (30 rings in), each point's distance in from his skin as its edge (m),
    // so the shader lays fat, muscle, ribs, backbone and his insides on it by where they are (CarlFlowTorn _TornSec0-3)
    // spineOut (96, his head torn off with his spine pulled out of him): 1 his neck: a torn hole where his backbone was, no bone in it;
    // 2 the head's end: no bone standing out of it (the string of vertebrae hangs from there, FlowCore.Spine.cs)
    public TornHead.Part Rim(float high, float bone, int bones, float seed, float both, List<SkullHollow.Plane> gone = null, float strap = -99f, float strapWide = 0f, bool clean = false, V3 spine = default, bool trunk = false, int spineOut = 0)
    {
        var m = new TornHead.Part();
        var rnd = new Random((int)(seed * 99991f) + 29);
        float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        float s1 = seed * 37f + 3f, size = Math.Clamp(R / 0.05f, 0.6f, 1.5f);
        float Loop(float a, float f, float s) => Noise(new V3(MathF.Cos(a) * f + s, MathF.Sin(a) * f + s * 1.7f, s * 0.37f));
        float Apart(float a, float b) { float d = MathF.Abs(a - b) % 6.2831853f; return Math.Min(d, 6.2831853f - d); }
        V3 At(float a, float h, out V3 nn) => Dir(a) * Skin(a, h, out nn) + n * h;

        bool tube = Sleeve > 0f, bare = Bare > 0f;
        int flaps = tube ? 2 + rnd.Next(2) : 4 + rnd.Next(4);
        if (tube) high = Sleeve;
        var tear = new float[flaps];
        var fold = new float[flaps];
        var tallOf = new float[flaps];
        for (int i = 0; i < flaps; i++)
        {
            tear[i] = (i + F(-0.34f, 0.34f)) / flaps * 6.2831853f;
            fold[i] = rnd.NextDouble() < 0.7 ? F(0.5f, 1.5f) : F(-0.55f, 0.15f);
            tallOf[i] = rnd.NextDouble() < 0.4 ? F(0.75f, 1.05f) : F(0.35f, 0.7f);
            if (tube) { fold[i] = F(-0.25f, 0.35f); tallOf[i] = i == 0 ? F(1.0f, 1.15f) : F(0.75f, 1.05f); }
        }

        // ---- where the bones are: the same spots for both ends
        var core = new Random((int)(both * 88883f) + 7);
        float C(float a, float b) => a + (b - a) * (float)core.NextDouble();
        V3 bx = Unit(new V3(1f, 0f, 0f) - n * n.x), bz = Unit(new V3(0f, 0f, 1f) - n * n.z);
        V3 back = spine - n * Dot(spine, n);
        bool neck = !trunk && Dot(back, back) > 1e-4f;
        back = neck ? Unit(back) : default;
        // bones 4 (119, a hand: his "fingers" torn off the paddle of his hand): a row of small finger bones across its wide way
        int fingers = bones == 4 ? 3 + core.Next(2) : 0;
        int many = neck ? 1 : bones <= 0 ? 0 : bones == 1 ? 1 : bones == 4 ? fingers : 2;
        var boneAt = new V3[many];
        var boneR = new float[many];
        if (neck)
        {
            // (his backbone: well behind the middle, as thick as a finger and more)
            float rb = Skin(Around(back), 0f, out _);
            boneAt[0] = back * (rb * 0.42f);
            boneR[0] = Math.Clamp(R * 0.26f, 0.010f, 0.0175f);
        }
        else if (many > 0)
        {
            float a = C(0f, 6.2831853f);
            var w = bx * MathF.Cos(a) + bz * MathF.Sin(a);
            if (bones == 1) { boneAt[0] = w * (R * 0.10f); boneR[0] = Math.Clamp(R * 0.25f, 0.0085f, 0.0165f); }
            else if (bones == 2) { boneAt[0] = w * (R * 0.36f); boneAt[1] = w * (R * -0.36f); boneR[0] = Math.Clamp(R * 0.18f, 0.0055f, 0.009f); boneR[1] = boneR[0] * 0.9f; }
            else if (bones == 4)
            {
                // (along the way the paddle is widest, in from its edges, each a little off the line)
                float best = 0f, bestA = 0f;
                for (int k = 0; k < 24; k++) { float ak = 6.2831853f * k / 24f, sk = Skin(ak, 0f, out _); if (sk > best) { best = sk; bestA = ak; } }
                var wide = Dir(bestA);
                var thin = Unit(Cross(n, wide));
                float thinR = Skin(Around(thin), 0f, out _);
                for (int q = 0; q < many; q++)
                {
                    float f = many > 1 ? -1f + 2f * q / (many - 1f) : 0f;
                    boneAt[q] = wide * (best * (0.62f * f + C(-0.05f, 0.05f))) + thin * (thinR * C(-0.18f, 0.18f));
                    boneR[q] = Math.Clamp(R * C(0.13f, 0.17f), 0.0032f, 0.0052f);
                }
            }
            else { boneAt[0] = w * (R * 0.30f); boneAt[1] = w * (R * -0.42f); boneR[0] = Math.Clamp(R * 0.27f, 0.008f, 0.0155f); boneR[1] = boneR[0] * 0.48f; }
        }
        float NearBone(V3 p) { float d = 9f; for (int q = 0; q < many; q++) d = Math.Min(d, (p - boneAt[q] - n * Dot(p - boneAt[q], n)).magnitude - boneR[q]); return d; }
        bool hole = neck && spineOut == 1, pulled = neck && spineOut == 2, joint = Joint > 0 && !neck && !trunk && many > 0;
        if (joint) PlaceJoint(boneAt[0]);
        // (the hole his backbone was pulled out of: a torn funnel, dark down in it)
        float InHole(V3 u)
        {
            if (!hole && !pulled) return 0f;
            var d = u - boneAt[0];
            d = d - n * Dot(d, n);
            float hr = boneR[0] * (1.30f + 0.25f * (Loop(MathF.Atan2(Dot(d, e2), Dot(d, e1)), 2.4f, s1 + 120f) - 0.5f));
            return 1f - Step01(hr * 0.55f, hr * 1.2f, d.magnitude);
        }

        // the meat over the flat cut: bundles of muscle drawn back unevenly, some standing well out
        float Lumps(V3 p)
        {
            if (clean)
            {
                // (cut flat: the bundles' ends in low relief, the fat ring round the edge swelling a little out of it)
                var dd = p - o;
                dd = dd - n * Dot(dd, n);
                float out1 = Math.Clamp(MathF.Sqrt(Dot(dd, dd)) / Math.Max(R, 0.01f), 0f, 1f);
                float bund = Noise(p * 120f + new V3(s1, 2f, 0f)), grain = Noise(p * 260f + new V3(0f, s1, 4f));
                return 0.0010f + 0.0016f * Step01(0.35f, 0.75f, bund) + 0.0005f * grain + 0.0020f * Step01(0.74f, 0.90f, out1);
            }
            float wide = Step01(0.40f, 0.72f, Noise(p * (46f / size) + new V3(s1, 0f, 3f))), fine = Noise(p * 190f + new V3(0f, s1, 5f)), mid = Noise(p * 95f + new V3(s1, 9f, 0f));
            return size * (0.0022f + 0.0165f * wide * wide + 0.0070f * mid + 0.0026f * fine);
        }

        const int Round = 200, Skirt = 7;
        int M = tube ? 22 : 12;
        float skinKind = bare ? 1f : 0f;
        int Fl = trunk ? 30 : 13, Me = M + 1 + Fl;
        // (his trunk: no lip of skin where the cut's outline isn't his skin; what lies how far in from where it is)
        bool someReal = trunk && Real >= 0.2f;
        float RealAt(float a)
        {
            if (!someReal) return 1f;
            float x = a / 6.2831853f * Az;
            x -= MathF.Floor(x / Az) * Az;
            int i = (int)x % Az;
            float u = x - (int)x;
            return (real[i] ? 1f - u : 0f) + (real[(i + 1) % Az] ? u : 0f);
        }
        var outX = new List<float>();
        var outY = new List<float>();
        if (someReal)
            for (int j = 0; j < Az; j++)
                if (real[j]) { float a = 6.2831853f * j / Az; outX.Add(MathF.Cos(a) * edge[j]); outY.Add(MathF.Sin(a) * edge[j]); }
        float InFrom(V3 u, float radial)
        {
            if (outX.Count == 0) return radial;
            float ux = Dot(u, e1), uy = Dot(u, e2), best = 9f;
            for (int j = 0; j < outX.Count; j++) { float dx = ux - outX[j], dy = uy - outY[j], d = dx * dx + dy * dy; if (d < best) best = d; }
            return MathF.Sqrt(best);
        }
        const float Under = -0.0009f;
        var skirt = new int[Round * Skirt];
        var skin = new int[Round * (M + 1)];
        var meat = new int[Round * Me];
        var line = new V3[M + 1];
        var dirs = new V3[M + 1];
        var ends = new List<(V3 P, V3 T, V3 N)>();
        for (int i = 0; i < Round; i++)
        {
            float az = 6.2831853f * i / Round;
            float x = 0.62f * Loop(az, 1.9f, s1) + 0.38f * Loop(az, 5.2f, s1 + 9f), near = 9f, bend = 0f, lenOf = 0f, sum = 0f;
            x = Math.Clamp((x - 0.28f) / 0.46f, 0f, 1f);
            for (int q = 0; q < flaps; q++)
            {
                near = Math.Min(near, Apart(az, tear[q]));
                float mid = (tear[q] + (q + 1 < flaps ? tear[q + 1] : tear[0] + 6.2831853f)) * 0.5f, w = 1f / (0.02f + MathF.Pow(Apart(az, mid), 4f));
                bend += fold[q] * w; lenOf += tallOf[q] * w; sum += w;
            }
            bend /= sum; lenOf /= sum;
            float tall = high * lenOf * (0.12f + 0.88f * MathF.Pow(x, 1.1f)) * (0.10f + 0.90f * Step01(0f, 0.24f, near)) + 0.0045f * size * (Loop(az, 15f, s1 + 21f) - 0.30f);
            if (strap > -9f) tall *= Step01(strapWide * 0.75f, strapWide * 1.25f, Apart(az, strap));
            if (clean) { tall = 0.0024f + 0.0014f * Loop(az, 7f, s1 + 21f); bend = -0.15f; }      // (a low lip of skin, drawn back a little)
            // (168: pulled off like a sleeve: long all round, split down to near the end at its tears; what stays: no skin there, StrippedBack)
            if (tube) tall = high * lenOf * (0.80f + 0.20f * x) * (0.30f + 0.70f * Step01(0f, 0.16f, near)) + 0.006f * (Loop(az, 13f, s1 + 21f) - 0.4f) + 0.003f * (Loop(az, 41f, s1 + 23f) - 0.5f);
            if (bare) { tall = 0.0030f + 0.0050f * Loop(az, 11f, s1 + 21f); bend = 0.3f; }
            tall = Math.Max(tall, 0.0016f);
            float rf = trunk ? RealAt(az) : 1f;
            if (rf < 1f) tall = Math.Max(tall * rf, 0.0002f);
            float soft = Math.Clamp(tall / 0.045f, 0f, 1f);

            // ---- down past the cut, just under his own skin
            {
                var q = At(az, -0.004f * rf, out V3 qn);
                for (int k = Skirt - 1; k >= 0; k--)
                {
                    float f = 1f - k / (Skirt - 1f), h = (-0.004f - 0.022f * f) * rf;
                    q = At(az, h, out qn) + qn * ((Under - 0.0025f * f) * rf);
                    int v = skirt[i * Skirt + k] = m.Add(o + q, skinKind, bare ? 0.012f : 0.05f, 0f, 1f);
                    m.N[v] = qn; m.H[v] = 0f; m.Sk[v] = Map(az, h);
                }
            }
            // ---- up into a flap that curls over
            V3 was = At(az, -0.004f * rf, out V3 wn), p = was + wn * (Under * rf), t0 = n;
            for (int k = 0; k <= M; k++)
            {
                float s = k == 0 ? -0.004f * rf : tall * (k - 1) / (M - 1f);
                var here = At(az, s, out V3 nn);
                // (a sleeve no wider than where it tore: up at his shoulder his skin goes off to his chest)
                if (tube && s > 0f) { var out0 = here - n * Dot(here, n); float om = out0.magnitude, most = Skin(az, 0f, out _) * 1.12f; if (om > most && om > 1e-4f) here -= out0 * (1f - most / om); }
                var step = here - was;
                was = here;
                float past = Math.Max(s, 0f) / tall, turn = bend * Step01(0.0005f, Math.Min(0.030f, high * 0.8f), Math.Max(s, 0f));
                var t = step.magnitude > 1e-6f ? Unit(step) : t0;
                var axis = Unit(Cross(t, nn));
                if (k > 0) p += Turn(step, axis, turn);
                if (k == 1) p += nn * ((0.0003f - Under) * rf);
                t0 = t;
                line[k] = p;
                dirs[k] = Turn(nn, axis, turn);
                // (a sleeve of skin with nothing in it falls in on itself towards its end)
                if (tube && s > 0f) { float inTo = 0.26f * Step01(0.2f, 1f, past) + 0.16f * (Noise(new V3(MathF.Cos(az) * 2.2f + s1, MathF.Sin(az) * 2.2f, s * 30f)) - 0.5f) * past; var flat0 = p - n * Dot(p, n); line[k] = p - flat0 * inTo; }
                int v = skin[i * (M + 1) + k] = m.Add(o + line[k], skinKind, bare ? 0.012f : Math.Max(0f, tall - Math.Max(s, 0f)), soft * past * past, 1f);
                m.N[v] = dirs[k]; m.Sk[v] = Map(az, s); m.H[v] = Math.Max(s, 0f);
            }
            // ---- its edge, back down its underside, and in over the meat to the middle
            var tip = Unit(line[M] - line[M - 1]);
            V3 foot = default;
            float thickAt = Math.Clamp(R * 0.12f, 0.0035f, 0.007f) * (trunk ? Math.Max(rf, 0.05f) : 1f);
            for (int k = 0; k < Me; k++)
            {
                if (k > M)
                {
                    float g = (k - M) / (float)Fl;
                    var flat = foot - n * Dot(foot, n);
                    var u = flat * (1f - g);
                    float bone1 = NearBone(u), h = Math.Max(clean ? 0.0008f : 0.0022f, Lumps(o + u) * Step01(-0.2f, 0.16f, g) * (0.45f + 0.55f * Step01(0.001f, 0.013f, bone1)));
                    float inFrom = trunk ? InFrom(u, g * MathF.Sqrt(Dot(flat, flat))) : 0f;      // (how far in from his skin)
                    // (his trunk: flat, a little relief; never under the game's face, or its own gore shows through)
                    // (92: owner, "sort of a sheet of gore": his insides now sag out of the cut in soft lumps up to ~2 cm, creased dark
                    // between them; the muscle wall a little lower, the fat ring swelling out of it; the game's face is taken out under ours)
                    if (trunk)
                    {
                        V3 wp = o + u;
                        float lumps = Step01(0.38f, 0.80f, 0.65f * Noise(wp * 22f + new V3(s1, 3f, 0f)) + 0.35f * Noise(wp * 60f + new V3(0f, s1, 7f)));
                        float crease = 1f - Step01(0.04f, 0.16f, MathF.Abs(Noise(wp * 20f + new V3(5f, 0f, s1)) - 0.5f));
                        float inside = Step01(0.026f, 0.055f, inFrom);
                        h = 0.0009f + 0.0008f * Noise(wp * 140f + new V3(s1, 3f, 0f))
                            + 0.0016f * Step01(0.002f, 0.008f, inFrom) * (1f - Step01(0.010f, 0.016f, inFrom))
                            + inside * (0.004f + 0.024f * lumps * lumps - 0.006f * crease);
                        h = Math.Max(h, 0.0007f);
                    }
                    h += (Dot(foot, n) - h) * (1f - Step01(0f, 0.12f, g));
                    float ih = InHole(u), kindHere = 1f, lightHere = 0.55f + 0.45f * Step01(0.002f, 0.014f, h);
                    float cup = joint ? InSocket(u) : 0f;
                    if (cup > 0f) { h = 0.001f - cup - 0.0015f; lightHere *= 0.4f; }
                    if (ih > 0f)
                    {
                        // (96: where his backbone was pulled out: a torn funnel 2-3 cm down into his neck, a ragged lip round it, dark
                        // below (the shader darkens meat whose sky is this low); on the head's end only a shallow torn socket the
                        // vertebrae hang out of. A pale rim of bone colour round it drew as a grey ring with saw teeth, bench 96)
                        float rag = Noise((o + u) * 210f + new V3(s1, 11f, 0f));
                        float rimBand = Step01(0.08f, 0.28f, ih) * (1f - Step01(0.40f, 0.62f, ih));
                        float down = (hole ? 0.027f : 0.006f) * size * MathF.Pow(ih, 1.4f);
                        h = h * (1f - Step01(0f, 0.5f, ih)) + 0.0015f * rimBand * (0.4f + 1.2f * rag) - down;
                        lightHere *= 1f - (hole ? 0.94f : 0.5f) * Step01(0.25f, 0.95f, ih);
                    }
                    // (bundles lean over a little, so they don't stand like pins)
                    var lean = clean ? default : e1 * (Noise((o + u) * 60f + new V3(7f, s1, 0f)) - 0.5f) + e2 * (Noise((o + u) * 60f + new V3(0f, s1, 8f)) - 0.5f);
                    // (cut clean: the outer quarter of it his fat, edge < ~0.9 cm in the shader with _TornDown.w 1.2; his trunk: the real distance in)
                    meat[i * Me + k] = m.Add(o + u + n * h + lean * (h * 0.8f * Step01(0f, 0.3f, 1f - g) * (1f - ih)), kindHere, trunk ? Math.Max(0.0004f, inFrom) : clean ? 0.0004f + 0.030f * g : 0.005f + 0.010f * g + 0.02f * ih, 0f, lightHere);
                    continue;
                }
                int q = Math.Clamp(M + 2 - k, 2, M);
                float s = q / (float)M, lump = Noise((line[q] + o) * 230f + new V3(s1, k * 0.7f, 0f)) - 0.5f, th = thickAt * (1f - 0.66f * MathF.Pow(s, 0.65f)) * (1f + 0.55f * lump);
                V3 w;
                float deep;
                if (k == 0) { w = line[M] - dirs[M] * 0.0002f; deep = 0f; }
                else if (k == 1) { w = line[M] - dirs[M] * (th * 0.35f) + tip * (0.0012f + 0.0030f * (lump + 0.5f)); deep = 0.0016f; }
                else { w = line[q] - dirs[q] * th; deep = th; }
                if (k >= 3) w += Cross(dirs[q], tip) * (0.0016f * lump);
                if (k >= 2) w += n * Math.Max(0f, 0.0022f - Dot(w, n));
                foot = w;
                // (a sleeve's inside: the raw side of his skin, as a flap's: CarlFlowTorn kind 6)
                meat[i * Me + k] = m.Add(o + w, tube && k >= 2 && q > 2 ? 6f : 1f, deep, soft * s * s, k < 3 ? 1f : 0.65f + 0.35f * s);
            }
            if (i % 5 == 0) m.Tips.Add(o + line[M]);
            ends.Add((o + line[M] - dirs[M] * 0.0015f, tip, dirs[M]));
        }
        TornHead.Sheet(m, skirt, Round, Skirt, gone, false);
        TornHead.Sheet(m, skin, Round, M + 1, gone, false);
        TornHead.Sheet(m, meat, Round, Me, gone, true);

        // ---- the bones: broken off aslant, with a jagged, splintered edge (none where his backbone was pulled out: FlowCore.Spine.cs)
        if (joint) JointEnds(m, both, rnd, gone);
        if (bare) StrippedBack(m, s1, gone);
        for (int q = 0; q < (hole || pulled || joint ? 0 : many); q++)
        {
            const int Sides = 36, Up = 7, Down = 5, Plug = 4;
            float r = boneR[q], stand = bone * (q == 0 && fingers == 0 ? 1f : F(0.35f, 1.1f)) * F(0.75f, 1.15f), slant = F(0f, 6.2831853f), steep = F(0.45f, 0.85f);
            if (fingers > 0) { stand = bone * F(0.75f, 1.25f); steep = F(0.15f, 0.45f); }      // (a hand's finger bones: snapped, standing out of the meat)
            if (clean) { stand = F(0.0012f, 0.0022f); steep = 0f; }      // (cut flat, standing a little out of the meat)
            int cracks = 5 + rnd.Next(4);
            var ca = new float[cracks + 1];
            var ch = new float[cracks + 1];
            for (int k = 0; k < cracks; k++) { ca[k] = (k + F(-0.35f, 0.35f)) / cracks * 6.2831853f; ch[k] = clean ? 0f : F(-1f, 1f); }
            ca[cracks] = ca[0] + 6.2831853f; ch[cracks] = ch[0];
            var outer = new int[Sides * (Up + 1)];
            var inner = new int[Sides * (Down + 2)];
            var plug = new int[Sides * Plug];
            for (int i = 0; i < Sides; i++)
            {
                float a = 6.2831853f * i / Sides, z = a < ca[0] ? a + 6.2831853f : a, jag = 0f;
                for (int k = 0; k < cracks; k++) if (z >= ca[k] && z <= ca[k + 1]) { jag = ch[k] + (ch[k + 1] - ch[k]) * (z - ca[k]) / Math.Max(ca[k + 1] - ca[k], 1e-4f); break; }
                float top = stand * (1f - steep * (0.5f - 0.5f * MathF.Cos(a - slant))) + r * 0.55f * jag + 0.0012f * (Loop(a, 9f, s1 + 60f + q) - 0.5f);
                top = Math.Max(top, 0.002f);
                // (a little out of round)
                var d = Dir(a) * (r * (0.92f + 0.16f * Loop(a, 1.3f, s1 + 70f + q)));
                for (int k = 0; k <= Up; k++)
                {
                    float f = k / (float)Up, h = -0.003f + (top + 0.003f) * f;
                    outer[i * (Up + 1) + k] = m.Add(o + boneAt[q] + d + n * h, 2f, top - h, 0f, 0.55f + 0.45f * f);
                }
                float floor = Math.Min(top - 0.0015f, stand * (1f - steep) * 0.55f);
                for (int k = 0; k < Down + 2; k++)
                {
                    float f = Math.Max(0, k - 1) / (float)Down, wall = k == 0 ? 1f : 0.80f - 0.16f * f, h = k == 0 ? top : top - 0.0008f + r * 0.18f * (Loop(a, 12f, s1 + 80f) - 0.5f) * (1f - f) + (floor - top) * f;
                    // (cut clean: a flat white ring of hard bone, the marrow in it a little lower)
                    if (clean) { wall = k == 0 ? 1f : k == 1 ? 0.72f : 0.70f - 0.10f * f; h = k <= 1 ? top : top - 0.0005f - 0.0004f * f; }
                    inner[i * (Down + 2) + k] = m.Add(o + boneAt[q] + d * wall + n * h, clean && k <= 1 ? 2f : 3f, clean && k <= 1 ? 0.004f : 0f, 0f, 1f - 0.5f * f);
                }
                for (int k = 0; k < Plug; k++)
                {
                    float f = k / (Plug - 1f);
                    plug[i * Plug + k] = m.Add(o + boneAt[q] + d * (0.66f * (1f - f)) + n * (floor + r * (0.10f + 0.5f * f * Noise(new V3(a, f * 3f, s1)))), 1f, 0.012f, 0f, 0.55f);
                }
                if (i % 9 == 0) m.Tips.Add(o + boneAt[q] + d + n * top);
            }
            TornHead.Sheet(m, outer, Sides, Up + 1, gone, true);
            TornHead.Sheet(m, inner, Sides, Down + 2, gone, true);
            TornHead.Sheet(m, plug, Sides, Plug, gone, true);
        }

        // ---- his windpipe (a neck): a pale ring of gristle standing a little out of the meat, dark inside
        if (neck)
        {
            const int Sides = 28, Wall = 4, In = 4;
            float fr = Skin(Around(back * -1f), 0f, out _) * 0.50f, rt = Math.Clamp(R * 0.17f, 0.0075f, 0.0105f), top = 0.0040f;
            V3 c = back * -fr;
            var wall = new int[Sides * Wall];
            var inside = new int[Sides * In];
            for (int i = 0; i < Sides; i++)
            {
                float a = 6.2831853f * i / Sides;
                // (flattened at the back, where it lies on his gullet)
                var d = Dir(a) * (rt * (0.94f + 0.10f * Loop(a, 1.6f, s1 + 90f)));
                d = d - back * (Math.Max(0f, Dot(d, back)) * 0.35f);
                float tp = top + 0.0006f * (Loop(a, 8f, s1 + 95f) - 0.5f);
                for (int k = 0; k < Wall; k++)
                {
                    float f = k / (Wall - 1f), h = -0.002f + (tp + 0.002f) * f;
                    wall[i * Wall + k] = m.Add(o + c + d * (1f + 0.04f * f) + n * h, 2f, 0.004f, 0f, 0.6f + 0.4f * f);
                }
                for (int k = 0; k < In; k++)
                {
                    float f = k / (In - 1f);
                    // (over its rim and down into the dark: as low as the meat round it allows)
                    float wv = 1f - 0.22f * Math.Min(1f, f * 2f), h = f < 0.5f ? tp : tp - 0.0007f * (f - 0.5f) * 2f;
                    inside[i * In + k] = m.Add(o + c + d * wv + n * h, f < 0.34f ? 2f : 1f, 0.02f, 0f, f < 0.34f ? 0.8f : 0.06f);
                }
            }
            TornHead.Sheet(m, wall, Sides, Wall, gone, true);
            TornHead.Sheet(m, inside, Sides, In, gone, true);
            // (its hole: dark)
            int mid0 = m.Add(o + c + n * (top - 0.0009f), 1f, 0.02f, 0f, 0.02f);
            for (int i = 0; i < Sides; i++) { int x = inside[i * In + In - 1], y = inside[((i + 1) % Sides) * In + In - 1]; m.T.Add(mid0); m.T.Add(x); m.T.Add(y); }
        }

        // ---- shreds: off the edge, and sinews out of the meat
        int shreds = clean ? 0 : fingers > 0 ? 3 + (int)(3f * size) : (int)(9f + 9f * size);      // (a hand: few and short, its finger bones show)
        float shredK = fingers > 0 ? 0.45f : 1f;
        for (int q = 0; q < shreds; q++)
        {
            V3 at, way;
            float len, r0;
            if (q % 5 < 3)
            {
                int e = rnd.Next(ends.Count);
                if (strap > -9f && Apart(6.2831853f * e / Round, strap) < strapWide) continue;
                var (p, t, nn) = ends[e];
                at = p;
                way = Unit(t * F(0.5f, 1f) + nn * F(-0.5f, 0.3f) + Any(F) * 0.35f);
                len = (0.008f + 0.030f * F(0f, 1f) * F(0.3f, 1f)) * shredK;
                r0 = (0.0016f + 0.0034f * F(0f, 1f) * F(0f, 1f)) * (0.5f + 0.5f * shredK);
            }
            else
            {
                float a = F(0f, 6.2831853f), out1 = MathF.Sqrt(F(0.02f, 0.75f));
                var u = Dir(a) * (Skin(a, 0f, out _) * out1);
                if (NearBone(u) < 0.002f || InHole(u) > 0.05f) continue;
                at = o + u + n * (Lumps(o + u) * 0.7f);
                way = Unit(n * F(0.5f, 1f) + Dir(a) * F(-0.2f, 0.7f) + Any(F) * 0.4f);
                len = (0.012f + 0.036f * F(0f, 1f) * F(0.2f, 1f)) * size * shredK;
                r0 = (0.0018f + 0.0030f * F(0f, 1f)) * (0.5f + 0.5f * shredK);
            }
            if (TornHead.Outside(at, gone)) continue;
            var curlTo = Any(F);
            const int Rings = 7, Sides = 5;
            var ring = new int[Rings * Sides];
            at = at - way * 0.003f;
            for (int k = 0; k < Rings; k++)
            {
                float s = k / (Rings - 1f), r = r0 * (1.5f - 1.25f * s + 0.55f * MathF.Exp(-((s - 0.9f) / 0.08f) * ((s - 0.9f) / 0.08f)));
                var a = Unit(Cross(way, MathF.Abs(way.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f)));
                var b = Cross(way, a);
                for (int c = 0; c < Sides; c++)
                {
                    float g = 6.2831853f * c / Sides;
                    ring[c * Rings + k] = m.Add(at + a * (MathF.Cos(g) * r) + b * (MathF.Sin(g) * r * 0.6f), 5f, s * len, 0.3f + 0.7f * s, 1f);
                }
                at += way * (len / (Rings - 1f));
                way = Unit(way + curlTo * 0.22f + Any(F) * 0.18f);
            }
            TornHead.Sheet(m, ring, Sides, Rings, null, true);
            if (q % 3 == 0) m.Tips.Add(at);
        }
        TornHead.Finish(m);
        return m;
    }
    private static V3 Any(Func<float, float, float> f) => new(f(-1f, 1f), f(-1f, 1f), f(-1f, 1f));

    // ================================================================ small things

    private static V3 Turn(V3 v, V3 axis, float by)
    {
        float c = MathF.Cos(by), s = MathF.Sin(by);
        return v * c + Cross(axis, v) * s + axis * (Dot(axis, v) * (1f - c));
    }
    private static float Step01(float a, float b, float x) { float t = Math.Clamp((x - a) / Math.Max(b - a, 1e-6f), 0f, 1f); return t * t * (3f - 2f * t); }
    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(Dot(a, a)); return l > 1e-12f ? a * (1f / l) : new V3(0f, 1f, 0f); }
    private static float Noise(V3 p) => SkullHollow.Noise(p);
}

/// <summary>
/// The strip of skin and meat a nearly torn-off limb still hangs on: made once lying straight, then bent every frame
/// between the two ends (or from one end to wherever its loose tip hangs). Flat is how it lies straight (the shader's
/// pattern sticks to that), Off how far each point is from there now.
/// </summary>
internal sealed class FleshStrap
{
    private const int Ns = 20, Nu = 13, Layers = 2;
    public readonly V3[] Flat = new V3[Ns * Nu * Layers + (Ns + Nu) * 4], N, Off;
    public readonly V2[] Uv, Uv2;
    public readonly int[] T;
    private readonly V3[] now;
    private readonly int[] twin;                             // a point on the seam between skin and meat: the skin's own
    private readonly float half, curve, seed;
    private readonly float[] wide = new float[Ns * 2], thick = new float[Ns * Nu];

    // half: half as wide as it starts (m); curve: the limb's radius there; tip: > 0: a torn-off end, thinner towards it
    public FleshStrap(float half, float curve, float length, float seed, bool tip)
    {
        this.half = half; this.curve = Math.Max(curve, 0.01f); this.seed = seed;
        int count = Flat.Length;
        N = new V3[count]; Off = new V3[count]; now = new V3[count]; Uv = new V2[count]; Uv2 = new V2[count]; twin = new int[count];
        var tri = new List<int>();
        for (int i = 0; i < Ns; i++)
        {
            float s = i / (Ns - 1f);
            for (int e = 0; e < 2; e++)
            {
                float a = SkullHollow.Noise(new V3(s * 5f + seed * 31f, e * 9f, 1f)), b = SkullHollow.Noise(new V3(s * 15f + seed * 13f, e * 5f, 7f));
                float w = tip ? 1f - 0.90f * MathF.Pow(s, 1.6f) : 1f - 0.42f * (1f - MathF.Pow(MathF.Abs(2f * s - 1f), 2f));
                // (its ends come out from under his skin, narrower there: no corner of it stands off the limb)
                w *= 0.45f + 0.55f * Math.Min(1f, 7f * s) * (tip ? 1f : Math.Min(1f, 7f * (1f - s)));
                wide[i * 2 + e] = Math.Max(0.04f, w * (1f + (tip ? 0.5f : 0.42f) * (a - 0.5f) * Math.Min(1f, 6f * s) + 0.22f * (b - 0.5f)));
            }
            for (int j = 0; j < Nu; j++)
                thick[i * Nu + j] = (0.0030f + 0.0035f * SkullHollow.Noise(new V3(s * 7f, j * 0.6f, seed * 17f)) + (tip ? 0f : 0.002f * MathF.Pow(MathF.Abs(2f * s - 1f), 2f))) * (0.35f + 0.65f * MathF.Sqrt(Math.Max(0f, 1f - MathF.Pow(MathF.Abs(2f * j / (Nu - 1f) - 1f), 3f))));
        }
        for (int l = 0; l < Layers; l++)
            for (int i = 0; i < Ns; i++)
                for (int j = 0; j < Nu; j++)
                {
                    int v = (l * Ns + i) * Nu + j;
                    float s = i / (Ns - 1f), u = 2f * j / (Nu - 1f) - 1f, w = half * wide[i * 2 + (u < 0f ? 0 : 1)];
                    Flat[v] = new V3(u * w, l * 0.004f, s * length);
                    float rim = (1f - MathF.Abs(u)) * w;
                    if (tip) rim = Math.Min(rim, (1f - s) * length);
                    Uv[v] = l == 0 ? new V2(0f, rim) : new V2(1f, 0.0015f + thick[i * Nu + j]);
                    Uv2[v] = new V2(0f, l == 0 ? 1f : 0.8f);
                    twin[v] = -1;
                    if (i + 1 < Ns && j + 1 < Nu)
                    {
                        int a = v, b = v + 1, c = v + Nu, d = c + 1;
                        if (l == 0) { tri.Add(a); tri.Add(c); tri.Add(b); tri.Add(b); tri.Add(c); tri.Add(d); }
                        else { tri.Add(a); tri.Add(b); tri.Add(c); tri.Add(b); tri.Add(d); tri.Add(c); }
                    }
                }
        // its torn sides: raw meat between the two
        int at = Ns * Nu * Layers;
        void Seam(int top0, int step, int n)
        {
            for (int i = 0; i < n; i++)
            {
                int top = top0 + i * step, low = top + Ns * Nu;
                foreach (int of in new[] { top, low }) { Flat[at] = Flat[of]; Uv[at] = new V2(1f, of == top ? 0f : 0.003f); Uv2[at] = new V2(0f, 1f); twin[at++] = of; }
                if (i == 0) continue;
                tri.Add(at - 4); tri.Add(at - 3); tri.Add(at - 2); tri.Add(at - 3); tri.Add(at - 1); tri.Add(at - 2);
            }
        }
        Seam(0, Nu, Ns); Seam(Nu - 1, Nu, Ns);
        Seam(0, 1, Nu); Seam((Ns - 1) * Nu, 1, Nu);
        T = tri.ToArray();
    }

    // a, b: its ends; na: the way out of the one, nb: the way into the other; ra, rb: skin side out there; rest: how
    // long it is when not stretched
    public void Pose(V3 a, V3 na, V3 ra, V3 b, V3 nb, V3 rb, float rest, float bendB = 1f)
    {
        float d = (b - a).magnitude, len = Math.Max(d, rest), slack = Math.Max(0f, rest - d), thin = MathF.Sqrt(Math.Clamp(rest / len, 0.25f, 1f));
        V3 ta = na * (len * 0.95f), tb = nb * (len * 0.95f * bendB), wasR = ra;
        for (int i = 0; i < Ns; i++)
        {
            float s = i / (Ns - 1f), s2 = s * s, s3 = s2 * s;
            var bow = Unit(ra + rb + na * 0.01f);
            var p = a * (2f * s3 - 3f * s2 + 1f) + ta * (s3 - 2f * s2 + s) + b * (3f * s2 - 2f * s3) + tb * (s3 - s2) + bow * (slack * 0.40f * 4f * s * (1f - s));
            var t = a * (6f * s2 - 6f * s) + ta * (3f * s2 - 4f * s + 1f) + b * (6f * s - 6f * s2) + tb * (3f * s2 - 2f * s) + bow * (slack * 0.40f * (4f - 8f * s));
            t = t.sqrMagnitude > 1e-10f ? Unit(t) : na;
            var r = ra * (1f - s) + rb * s;
            if (r.sqrMagnitude < 0.05f) r = wasR;
            r = r - t * Dot(r, t);
            r = r.sqrMagnitude > 1e-4f ? Unit(r) : Unit(wasR - t * Dot(wasR, t));
            wasR = r;
            var side = Cross(r, t);
            float round = 0.25f + 0.75f * (2f * s - 1f) * (2f * s - 1f);
            for (int j = 0; j < Nu; j++)
            {
                float u = 2f * j / (Nu - 1f) - 1f, w = half * wide[i * 2 + (u < 0f ? 0 : 1)] * (0.55f + 0.45f * thin), an = u * w / curve * round;
                // (round the limb at its ends, flatter between them)
                float sn = round > 0.01f ? MathF.Sin(Math.Clamp(an, -1.5f, 1.5f)) * curve / round : u * w, cs = (1f - MathF.Cos(Math.Clamp(an, -1.5f, 1.5f))) * curve / round;
                var q = p + side * sn - r * cs;
                int v = i * Nu + j;
                now[v] = q;
                now[v + Ns * Nu] = q - r * (thick[v] * (0.5f + 0.5f * thin));
            }
        }
        for (int v = Ns * Nu * Layers; v < now.Length; v++) now[v] = now[twin[v]];
        Array.Clear(N, 0, N.Length);
        for (int k = 0; k < T.Length; k += 3)
        {
            int x = T[k], y = T[k + 1], z = T[k + 2];
            var f = Cross(now[y] - now[x], now[z] - now[x]);
            N[x] += f; N[y] += f; N[z] += f;
        }
        for (int v = 0; v < now.Length; v++) { N[v] = Unit(N[v]); Off[v] = now[v] - Flat[v]; }
    }
    public V3 At(int i) => now[i];

    private static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    private static V3 Cross(V3 a, V3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    private static V3 Unit(V3 a) { float l = MathF.Sqrt(Dot(a, a)); return l > 1e-12f ? a * (1f / l) : new V3(0f, 1f, 0f); }
}
}
