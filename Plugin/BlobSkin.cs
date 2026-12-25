using System;
using System.Collections.Generic;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// The skin of a body of blood in motion (0.6.4; owner: "more of it should splash down instead of just droplets").
/// Blood swept over an edge moves as a swarm of blobs (FlowCore.Falls.cs); here they are melted into one surface:
/// each adds a soft ellipsoid to a fine grid, and where the sum passes a threshold lies the skin (surface nets: one
/// vertex a cell, its place and normal from the field). So blobs close together are one wet mass, drawn out it
/// necks and ropes, and then it comes apart into lumps and drops, as liquid does. Pure managed code, run on another
/// thread; a few hundred blobs take it 1-2 ms.
/// </summary>
internal sealed class BlobSkin
{
    // semi-axis Along the unit vector A, and Across it
    internal struct Blob { public Vector3 P, A; public float Along, Across; }

    internal const float Cell = 0.007f;
    private const float Iso = 0.5f, Reach = 1.85f;             // a lone blob's skin lies at 1 / Reach x 0.54.. of its reach: see Add
    private const int MaxX = 176, MaxY = 128, MaxZ = 176, Brick = 8;

    public readonly Blob[] In = new Blob[256];
    public int Count;                                          // blobs
    public Vector3[] Pos = new Vector3[4096], Nor = new Vector3[4096];   // 4 a quad
    public Vector4[] Tan = new Vector4[4096];
    public int Quads;
    public Vector3 Lo, Hi;
    public int Groups;

    private float[] field = Array.Empty<float>();
    private int[] vert = Array.Empty<int>();
    private bool[] brick = Array.Empty<bool>();
    private readonly List<int> bricks = new();
    private Vector3[] vp = new Vector3[2048], vn = new Vector3[2048];
    private int nv, nx, ny, nz, bx, by, bz;
    private Vector3 o;
    private readonly int[] group = new int[256];

    public void Make()
    {
        Quads = 0;
        Groups = 0;
        Lo = new Vector3(1e9f, 1e9f, 1e9f);
        Hi = new Vector3(-1e9f, -1e9f, -1e9f);
        for (int i = 0; i < Count; i++) group[i] = -1;
        // blobs far apart (two flights of stairs) each get a grid of their own
        for (int g = 0; g < 6; g++)
        {
            int first = -1;
            for (int i = 0; i < Count && first < 0; i++) if (group[i] < 0) first = i;
            if (first < 0) break;
            Box(In[first], out Vector3 lo, out Vector3 hi);
            group[first] = g;
            bool more = true;
            while (more)
            {
                more = false;
                for (int i = 0; i < Count; i++)
                {
                    if (group[i] >= 0) continue;
                    Box(In[i], out Vector3 a, out Vector3 b);
                    const float gap = 0.15f;
                    if (a.x > hi.x + gap || b.x < lo.x - gap || a.y > hi.y + gap || b.y < lo.y - gap || a.z > hi.z + gap || b.z < lo.z - gap) continue;
                    var l2 = new Vector3(Math.Min(a.x, lo.x), Math.Min(a.y, lo.y), Math.Min(a.z, lo.z));
                    var h2 = new Vector3(Math.Max(b.x, hi.x), Math.Max(b.y, hi.y), Math.Max(b.z, hi.z));
                    if (h2.x - l2.x > (MaxX - 4) * Cell || h2.y - l2.y > (MaxY - 4) * Cell || h2.z - l2.z > (MaxZ - 4) * Cell) continue;
                    lo = l2; hi = h2;
                    group[i] = g;
                    more = true;
                }
            }
            Skin(g, lo, hi);
            Groups++;
        }
    }

    private const float Least = 0.0066f;                       // (thinner than this falls through the grid)

    // A blob of cc cubic centimetres at p going at v. On a floor (flat 1) it is a low lens. Off an edge it is first a
    // pancake lying along its way, so many of them make a sheet; that draws in (over `air` seconds) and then out into a rope.
    internal static Blob Shape(Vector3 p, Vector3 v, float cc, float flat, float air)
    {
        float r = MathF.Pow(Math.Max(cc, 0.02f) * 0.2387e-6f, 1f / 3f);
        float s = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z), h = MathF.Sqrt(v.x * v.x + v.z * v.z);
        float thin = Math.Max(Least, r * 0.5f), wide = Math.Max(Least, MathF.Sqrt(r * r * r / thin));
        var b = new Blob { P = p };
        float k = Math.Clamp((air - 0.14f) / 0.30f, 0f, 1f);
        if (k < 0.5f && h > 0.02f)
        {
            // (its short way: square to where it goes, in the upright plane)
            b.A = new Vector3(-v.x / h * v.y / s, h / s, -v.z / h * v.y / s);
            b.Along = thin + (r - thin) * k * 2f;
            b.Across = wide + (r - wide) * k * 2f;
        }
        else
        {
            float st = 1f + 0.95f * Math.Clamp(s / 2.5f, 0f, 1f) * (h > 0.02f ? (k - 0.5f) * 2f : 1f);
            b.A = s > 0.05f ? new Vector3(v.x / s, v.y / s, v.z / s) : new Vector3(0f, 1f, 0f);
            b.Along = r * st;
            b.Across = r / MathF.Sqrt(st);
        }
        if (flat > 0f)
        {
            // (its axis turns upright as it is pressed flat)
            var a = new Vector3(b.A.x * (1f - flat), b.A.y * (1f - flat) + flat, b.A.z * (1f - flat));
            float l = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
            b.A = l > 0.1f ? new Vector3(a.x / l, a.y / l, a.z / l) : new Vector3(0f, 1f, 0f);
            b.Along += (thin - b.Along) * flat;
            b.Across += (wide - b.Across) * flat;
        }
        b.Along = Math.Max(b.Along, Least);
        b.Across = Math.Max(b.Across, Least);
        return b;
    }

    private static void Box(in Blob b, out Vector3 lo, out Vector3 hi)
    {
        float r = Math.Max(b.Along, b.Across) * Reach;
        lo = new Vector3(b.P.x - r, b.P.y - r, b.P.z - r);
        hi = new Vector3(b.P.x + r, b.P.y + r, b.P.z + r);
    }

    private void Skin(int g, Vector3 lo, Vector3 hi)
    {
        // (the grid stands still in the world: skins don't crawl as blobs come and go)
        int ox = (int)MathF.Floor(lo.x / Cell) - 1, oy = (int)MathF.Floor(lo.y / Cell) - 1, oz = (int)MathF.Floor(lo.z / Cell) - 1;
        o = new Vector3(ox * Cell, oy * Cell, oz * Cell);
        int up(float a, int b0) => ((int)MathF.Ceiling(a / Cell) + 2 - b0 + Brick - 1) / Brick * Brick;
        nx = up(hi.x, ox); ny = up(hi.y, oy); nz = up(hi.z, oz);
        bx = nx / Brick; by = ny / Brick; bz = nz / Brick;
        int n = nx * ny * nz;
        if (field.Length < n) { field = new float[n]; vert = new int[n]; }
        if (brick.Length < bx * by * bz) brick = new bool[bx * by * bz];
        bricks.Clear();
        for (int i = 0; i < Count; i++) if (group[i] == g) Add(In[i]);

        nv = 0;
        foreach (int b in bricks) Corners(b);
        foreach (int b in bricks) Faces(b);

        // only what was touched is wiped
        foreach (int b in bricks)
        {
            brick[b] = false;
            int x0 = b % bx * Brick, y0 = b / bx % by * Brick, z0 = b / bx / by * Brick;
            for (int z = z0; z < z0 + Brick; z++)
                for (int y = y0; y < y0 + Brick; y++)
                    Array.Clear(field, (z * ny + y) * nx + x0, Brick);
        }
    }

    private void Add(in Blob b)
    {
        float along = 1f / (b.Along * Reach), across = 1f / (b.Across * Reach), r = Math.Max(b.Along, b.Across) * Reach;
        // the box of the ellipsoid, not of its longest side
        float l2 = b.Along * b.Along, w2 = b.Across * b.Across;
        float ex = Half(b.A.x), ey = Half(b.A.y), ez = Half(b.A.z);
        float Half(float a) => Math.Min(r, MathF.Sqrt(a * a * l2 + (1f - a * a) * w2) * Reach);
        float px = (b.P.x - o.x) / Cell, py = (b.P.y - o.y) / Cell, pz = (b.P.z - o.z) / Cell;
        int x0 = Math.Max(0, (int)MathF.Ceiling(px - ex / Cell)), x1 = Math.Min(nx - 1, (int)MathF.Floor(px + ex / Cell));
        int y0 = Math.Max(0, (int)MathF.Ceiling(py - ey / Cell)), y1 = Math.Min(ny - 1, (int)MathF.Floor(py + ey / Cell));
        int z0 = Math.Max(0, (int)MathF.Ceiling(pz - ez / Cell)), z1 = Math.Min(nz - 1, (int)MathF.Floor(pz + ez / Cell));
        // (a brick's faces look one cell back over its border: mark those beside too)
        for (int z = Math.Max(0, z0 - 1) / Brick; z <= Math.Min(nz - 1, z1 + 1) / Brick; z++)
            for (int y = Math.Max(0, y0 - 1) / Brick; y <= Math.Min(ny - 1, y1 + 1) / Brick; y++)
                for (int x = Math.Max(0, x0 - 1) / Brick; x <= Math.Min(nx - 1, x1 + 1) / Brick; x++)
                {
                    int i = (z * by + y) * bx + x;
                    if (brick[i]) continue;
                    brick[i] = true;
                    bricks.Add(i);
                }
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            {
                int row = (z * ny + y) * nx;
                float dy = (y - py) * Cell, dz = (z - pz) * Cell;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x - px) * Cell;
                    float a = dx * b.A.x + dy * b.A.y + dz * b.A.z;
                    float q = Math.Max(0f, dx * dx + dy * dy + dz * dz - a * a);
                    float d = a * a * along * along + q * across * across;
                    if (d >= 1f) continue;
                    d = 1f - d;
                    field[row + x] += d * d;
                }
            }
    }

    private float F(int x, int y, int z) => field[(z * ny + y) * nx + x];

    // a vertex in every cell the skin passes through
    private void Corners(int b)
    {
        int x0 = b % bx * Brick, y0 = b / bx % by * Brick, z0 = b / bx / by * Brick;
        Span<float> f = stackalloc float[8];
        for (int z = z0; z < Math.Min(z0 + Brick, nz - 1); z++)
            for (int y = y0; y < Math.Min(y0 + Brick, ny - 1); y++)
                for (int x = x0; x < Math.Min(x0 + Brick, nx - 1); x++)
                {
                    int i = (z * ny + y) * nx + x;
                    int inside = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        f[k] = field[i + (k & 1) + ((k >> 1) & 1) * nx + (k >> 2) * nx * ny];
                        if (f[k] > Iso) inside |= 1 << k;
                    }
                    if (inside == 0 || inside == 255) { vert[i] = -1; continue; }
                    float sx = 0, sy = 0, sz = 0;
                    int n = 0;
                    for (int k = 0; k < 8; k++)
                        for (int a = 0; a < 3; a++)
                        {
                            int m = k | (1 << a);
                            if (m == k || ((inside >> k) & 1) == ((inside >> m) & 1)) continue;
                            float t = (Iso - f[k]) / (f[m] - f[k]);
                            sx += (k & 1) + (a == 0 ? t : 0f);
                            sy += ((k >> 1) & 1) + (a == 1 ? t : 0f);
                            sz += (k >> 2) + (a == 2 ? t : 0f);
                            n++;
                        }
                    sx /= n; sy /= n; sz /= n;
                    // the field's slope there: out of the blood
                    float gx = Mix(f[1] - f[0], f[3] - f[2], f[5] - f[4], f[7] - f[6], sy, sz);
                    float gy = Mix(f[2] - f[0], f[3] - f[1], f[6] - f[4], f[7] - f[5], sx, sz);
                    float gz = Mix(f[4] - f[0], f[5] - f[1], f[6] - f[2], f[7] - f[3], sx, sy);
                    float l = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
                    if (nv == vp.Length) { Array.Resize(ref vp, nv * 2); Array.Resize(ref vn, nv * 2); }
                    vp[nv] = new Vector3(o.x + (x + sx) * Cell, o.y + (y + sy) * Cell, o.z + (z + sz) * Cell);
                    vn[nv] = l > 1e-6f ? new Vector3(-gx / l, -gy / l, -gz / l) : new Vector3(0f, 1f, 0f);
                    vert[i] = nv++;
                }
        static float Mix(float a, float b, float c, float d, float u, float v) => (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v;
    }

    private void Faces(int b)
    {
        int x0 = b % bx * Brick, y0 = b / bx % by * Brick, z0 = b / bx / by * Brick, sy = nx, sz = nx * ny;
        for (int z = Math.Max(z0, 1); z < Math.Min(z0 + Brick, nz - 1); z++)
            for (int y = Math.Max(y0, 1); y < Math.Min(y0 + Brick, ny - 1); y++)
                for (int x = Math.Max(x0, 1); x < Math.Min(x0 + Brick, nx - 1); x++)
                {
                    int i = (z * ny + y) * nx + x;
                    bool here = field[i] > Iso;
                    if (field[i + 1] > Iso != here) Face(i, i - sy, i - sy - sz, i - sz);
                    if (field[i + sy] > Iso != here) Face(i, i - 1, i - 1 - sz, i - sz);
                    if (field[i + sz] > Iso != here) Face(i, i - 1, i - 1 - sy, i - sy);
                }
    }

    private void Face(int a, int b, int c, int d)
    {
        int va = vert[a], vb = vert[b], vc = vert[c], vd = vert[d];
        if (va < 0 || vb < 0 || vc < 0 || vd < 0) return;
        int at = Quads * 4;
        if (at + 4 > Pos.Length) { Array.Resize(ref Pos, Pos.Length * 2); Array.Resize(ref Nor, Nor.Length * 2); Array.Resize(ref Tan, Tan.Length * 2); }
        Put(at, va); Put(at + 1, vb); Put(at + 2, vc); Put(at + 3, vd);
        Quads++;
    }

    private void Put(int at, int v)
    {
        var p = vp[v];
        Pos[at] = p;
        var n = vn[v];
        Nor[at] = n;
        // (any way along the skin will do: its normals are its own)
        float l;
        if (n.y * n.y < 0.8f) { l = MathF.Sqrt(n.x * n.x + n.z * n.z); Tan[at] = new Vector4(n.z / l, 0f, -n.x / l, 1f); }
        else { l = MathF.Sqrt(n.y * n.y + n.z * n.z); Tan[at] = new Vector4(0f, n.z / l, -n.y / l, 1f); }
        if (p.x < Lo.x) Lo.x = p.x; if (p.y < Lo.y) Lo.y = p.y; if (p.z < Lo.z) Lo.z = p.z;
        if (p.x > Hi.x) Hi.x = p.x; if (p.y > Hi.y) Hi.y = p.y; if (p.z > Hi.z) Hi.z = p.z;
    }
}