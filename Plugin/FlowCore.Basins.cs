using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// Basins (0.6.1): bathtubs, sinks, troughs and other low hollows in the scenery fill up with the
/// blood that lands in them, as a level pool that rises and, once full, pours over the rim.
///
/// The floor fluid is a thin film; it can't show a tub filling. So, like the wound pools
/// (FlowCore.Cavities.cs), a basin is its own container: the first time blood lands somewhere
/// new, a few rays look round it. Low sides close all round (8 directions within 1.15 m, at least
/// two of them low enough to see over below 1 m) make a basin; then a grid of rays down from over
/// the rim measures its inside (the floor under each point, flood-filled from where the blood
/// landed and closed in by the rim). Blood landing inside from then on goes into it, counted
/// BasinFill times over (real amounts would barely wet a tub's bottom), and it is drawn as a level
/// surface on that grid with the wound pools' shader (CarlFlowBlob: ripples where blood falls in,
/// a sharp edge where the bottom comes up through it). Places that aren't a basin are remembered
/// (0.3 m cells), so each spot is looked at once.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Basin
    {
        public float X0, Z0, Step;                       // grid: first point, spacing
        public int Nx, Nz, Inside;
        public float[] Floor;                            // inside: the bottom's height; outside: NaN
        public float Bottom, Rim, Cap;                   // lowest point, spill level, ml it holds to the rim
        public float MinX, MaxX, MinZ, MaxZ;             // the inside's extent
        public Vector3 SpillTo;                          // just outside the lowest side, over the floor
        public float Ml, ShownMl, Level, Spill, DrawnMl = -1f, Seed;
        public GameObject View;
        public MeshRenderer Rend;
        public Mesh Mesh;
        public Vector3[] Verts;
        public Vector2[] Wet;
        public readonly Vector4[] Rip = new Vector4[4];
        public int RipNext;
    }

    private readonly List<Basin> basins = new();
    private readonly HashSet<long> basinMiss = new();
    private bool basinsBroken;
    private int basinProbeFrame, basinProbesThisFrame, basinProbesSinceLog, basinTakesSinceLog, basinNotesLogged;
    private float basinMlSinceLog, basinSeenAt = -99f;
    private MaterialPropertyBlock basinBlock;
    private const int MaxBasins = 8;

    private static readonly Vector3[] BasinDirs = MakeBasinDirs();
    private static Vector3[] MakeBasinDirs()
    {
        var d = new Vector3[8];
        for (int k = 0; k < 8; k++) d[k] = new Vector3(MathF.Cos(k * MathF.PI / 4f), 0f, MathF.Sin(k * MathF.PI / 4f));
        return d;
    }

    private static float BasinScale() => Math.Max(0f, Settings.BasinFill.Value) * Math.Max(0.05f, Settings.VolumeScale.Value);

    private static long BasinKey(Vector3 p)
    {
        long ix = (long)MathF.Floor(p.x / 0.3f) & 0x1FFFFF, iy = (long)MathF.Floor(p.y / 0.3f) & 0x1FFFFF, iz = (long)MathF.Floor(p.z / 0.3f) & 0x1FFFFF;
        return (ix << 42) | (iy << 21) | iz;
    }

    // Blood landing on a floor at p: true if a basin took it.
    private bool BasinTake(Vector3 p, float ml)
    {
        if (basinsBroken || ml <= 0f || Settings.BasinFill.Value <= 0f) return false;
        try
        {
            for (int i = 0; i < basins.Count; i++)
            {
                var b = basins[i];
                if (!InBasin(b, p)) continue;
                FillBasin(b, p, ml);
                return true;
            }
            long key = BasinKey(p);
            if (basinMiss.Contains(key)) return false;
            int frame = Time.frameCount;
            if (frame != basinProbeFrame) { basinProbeFrame = frame; basinProbesThisFrame = 0; }
            if (basinProbesThisFrame >= 3) return false;     // a big spray: the rest are looked at next time
            basinProbesThisFrame++;
            basinProbesSinceLog++;
            var nb = basins.Count < MaxBasins ? FindBasin(p) : null;
            if (nb == null)
            {
                if (basinMiss.Count > 50000) basinMiss.Clear();
                basinMiss.Add(key);
                return false;
            }
            basins.Add(nb);
            FillBasin(nb, p, ml);
            return true;
        }
        catch (Exception e)
        {
            basinsBroken = true;
            Plugin.L.LogWarning($"Sanguine: tubs and sinks filling is off in this game build: {e.Message}");
            ClearBasins();
            return false;
        }
    }

    private static bool InBasin(Basin b, Vector3 p)
    {
        if (p.x < b.MinX - 0.03f || p.x > b.MaxX + 0.03f || p.z < b.MinZ - 0.03f || p.z > b.MaxZ + 0.03f) return false;
        if (p.y < b.Bottom - 0.06f || p.y > b.Rim + 0.02f) return false;
        int i = (int)MathF.Round((p.x - b.X0) / b.Step), j = (int)MathF.Round((p.z - b.Z0) / b.Step);
        for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                int x = i + di, z = j + dj;
                if (x < 0 || z < 0 || x >= b.Nx || z >= b.Nz) continue;
                if (!float.IsNaN(b.Floor[z * b.Nx + x])) return true;
            }
        return false;
    }

    private void FillBasin(Basin b, Vector3 p, float ml)
    {
        float add = ml * BasinScale();
        b.Ml += add;
        if (b.Ml > b.Cap) { b.Spill += b.Ml - b.Cap; b.Ml = b.Cap; }
        basinTakesSinceLog++;
        basinMlSinceLog += ml;
        // a ring where it falls in (at most one new one every 0.25 s, so none cuts off)
        float now = Time.timeSinceLevelLoad;
        int slot = b.RipNext & 3;
        var last = b.Rip[(slot + 3) & 3];
        if (last.w > 0f && now - last.z < 0.25f) return;
        b.Rip[slot] = new Vector4(p.x, p.z, now, Math.Clamp(0.0003f + ml * 0.0006f, 0.0003f, 0.0012f));
        b.RipNext = (slot + 1) & 3;
    }

    // ---------------------------------------------------------------- finding one

    private void BasinNote(Vector3 p, string why)
    {
        if (!Settings.DebugLog.Value || basinNotesLogged >= 10) return;
        basinNotesLogged++;
        Plugin.L.LogInfo($"Sanguine: not a basin at ({p.x:0.##}, {p.y:0.##}, {p.z:0.##}): {why}");
    }

    private Basin FindBasin(Vector3 p)
    {
        int mask = bakeMask;
        var dist = new float[8];
        var hitAt = new Vector3[8];
        var side = new Collider[8];
        var q = new Vector3(p.x, p.y + 0.04f, p.z);
        int hits = 0, open = -1;
        for (int k = 0; k < 8; k++)
        {
            if (Physics.Raycast(q, BasinDirs[k], out RaycastHit hit, 1.8f, mask, QueryTriggerInteraction.Ignore))
            {
                dist[k] = hit.distance;
                hitAt[k] = hit.point;
                side[k] = hit.collider;
                hits++;
            }
            else if (open < 0) open = k;
        }
        if (hits < 8)
        {
            if (hits >= 6) BasinNote(p, $"open to the side ({8 - hits} of 8 directions, first {open * 45} deg)");
            return null;
        }
        for (int k = 0; k < 4; k++)
            if (dist[k] + dist[k + 4] > 2.3f) { BasinNote(p, $"too wide ({dist[k] + dist[k + 4]:0.##} m across)"); return null; }

        // How high each side is: up from the bottom until the ray passes over it, or jumps to
        // something further back (the room's wall behind a tub). Sloped ends lean out a little
        // with every step, so a small jump doesn't count.
        float rim = float.MaxValue;
        int low = 0, spillK = -1;
        for (int k = 0; k < 8; k++)
        {
            float prev = dist[k], top = -1f;
            for (float h = 0.08f; h <= 1.0f; h += 0.06f)
            {
                var o = new Vector3(p.x, p.y + h, p.z);
                if (!Physics.Raycast(o, BasinDirs[k], out RaycastHit hit, 2.0f, mask, QueryTriggerInteraction.Ignore)
                    || hit.distance > prev + 0.11f)
                {
                    top = p.y + h - 0.03f;
                    break;
                }
                prev = hit.distance;
            }
            if (top < 0f && side[k] != null)
            {
                // never passed over it: still low if what it hit is a small thing under 1 m tall
                // (the tub itself, its side seen against the room's wall right behind it)
                var bb = side[k].bounds;
                if (bb.max.y - p.y < 1.0f && bb.size.x < 3f && bb.size.z < 3f) top = bb.max.y;
            }
            if (top < 0f) continue;                                  // a tall wall that way
            low++;
            if (top < rim) { rim = top; spillK = k; }
        }
        // most sides low: a tub or sink. (A small room with a toilet and a cabinet has two or three.)
        if (low < 5 || spillK < 0) { BasinNote(p, $"walls round it ({low} of 8 sides low enough to see over)"); return null; }
        if (rim - p.y < 0.06f) { BasinNote(p, $"too shallow ({(rim - p.y) * 100f:0.#} cm)"); return null; }

        // the inside: a grid of rays down from over the rim, a little wider than the sides found
        const float margin = 0.12f;
        float minX = p.x, maxX = p.x, minZ = p.z, maxZ = p.z;
        foreach (var h in hitAt)
        {
            minX = Math.Min(minX, h.x); maxX = Math.Max(maxX, h.x);
            minZ = Math.Min(minZ, h.z); maxZ = Math.Max(maxZ, h.z);
        }
        minX -= margin; maxX += margin; minZ -= margin; maxZ += margin;
        float step = Math.Clamp(Math.Max(maxX - minX, maxZ - minZ) / 40f, 0.015f, 0.05f);
        int nx = (int)MathF.Ceiling((maxX - minX) / step) + 1, nz = (int)MathF.Ceiling((maxZ - minZ) / step) + 1;
        var floor = new float[nx * nz];
        float top0 = rim + 0.15f, reach = top0 - (p.y - 0.25f);
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                var o = new Vector3(minX + x * step, top0, minZ + z * step);
                floor[z * nx + x] = Physics.Raycast(o, Vector3.down, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)
                    ? hit.point.y : float.NaN;
            }

        // flood out from where the blood landed, through points under the spill level; reaching
        // the grid's edge means it isn't closed in (a gap in the rim, or one too thin to see)
        float under = rim - 0.005f;
        var inside = new bool[nx * nz];
        var stack = new Stack<int>();
        int si = Math.Clamp((int)MathF.Round((p.x - minX) / step), 0, nx - 1), sz = Math.Clamp((int)MathF.Round((p.z - minZ) / step), 0, nz - 1);
        int start = sz * nx + si;
        if (!(floor[start] < under))
        {
            // the point itself is on something (the rim's foot, a drain): the lowest one next to it
            float best = under;
            start = -1;
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int x = si + dx, z = sz + dz;
                    if (x < 0 || z < 0 || x >= nx || z >= nz) continue;
                    float f = floor[z * nx + x];
                    if (f < best) { best = f; start = z * nx + x; }
                }
            if (start < 0) { BasinNote(p, "no bottom found under the rim"); return null; }
        }
        inside[start] = true;
        stack.Push(start);
        int count = 0;
        float bottom = float.MaxValue;
        double cap = 0;
        bool leaks = false;
        while (stack.Count > 0)
        {
            int c = stack.Pop();
            int x = c % nx, z = c / nx;
            count++;
            float f = floor[c];
            bottom = Math.Min(bottom, f);
            cap += (rim - f) * step * step;
            if (x == 0 || z == 0 || x == nx - 1 || z == nz - 1) { leaks = true; break; }
            for (int d = 0; d < 4; d++)
            {
                int n = d == 0 ? c - 1 : d == 1 ? c + 1 : d == 2 ? c - nx : c + nx;
                if (inside[n] || !(floor[n] < under)) continue;
                inside[n] = true;
                stack.Push(n);
            }
        }
        if (leaks) { BasinNote(p, $"its rim isn't closed (rim {(rim - p.y) * 100f:0} cm up)"); return null; }
        if (count < 6 || cap < 3e-4) { BasinNote(p, $"too small ({cap * 1000:0.##} l)"); return null; }
        if (count * step * step > 2.5f || cap > 0.6) { BasinNote(p, $"too big ({count * step * step:0.#} m2, {cap * 1000:0} l)"); return null; }

        var b = new Basin
        {
            X0 = minX, Z0 = minZ, Step = step, Nx = nx, Nz = nz, Inside = count,
            Floor = new float[nx * nz], Bottom = bottom, Rim = rim, Cap = (float)(cap * 1e6),
            MinX = float.MaxValue, MaxX = float.MinValue, MinZ = float.MaxValue, MaxZ = float.MinValue,
            Seed = (float)rng.NextDouble() * 100f
        };
        for (int c = 0; c < floor.Length; c++)
        {
            if (!inside[c]) { b.Floor[c] = float.NaN; continue; }
            b.Floor[c] = floor[c];
            float wx = minX + (c % nx) * step, wz = minZ + (c / nx) * step;
            b.MinX = Math.Min(b.MinX, wx); b.MaxX = Math.Max(b.MaxX, wx);
            b.MinZ = Math.Min(b.MinZ, wz); b.MaxZ = Math.Max(b.MaxZ, wz);
        }
        // where it overflows: over the lowest side, onto whatever is below just outside it (out past
        // the inside and the rim; none found: what runs over is lost)
        var sd = BasinDirs[spillK];
        b.SpillTo = new Vector3(float.NaN, 0f, 0f);
        for (float s = dist[spillK] + 0.06f; s < dist[spillK] + 0.9f; s += 0.05f)
        {
            var o = new Vector3(p.x + sd.x * s, rim + 0.3f, p.z + sd.z * s);
            int gx = (int)MathF.Round((o.x - minX) / step), gz = (int)MathF.Round((o.z - minZ) / step);
            if (gx >= 0 && gz >= 0 && gx < nx && gz < nz && inside[gz * nx + gx]) continue;
            if (!Physics.Raycast(o, Vector3.down, out RaycastHit fall, 3f, mask, QueryTriggerInteraction.Ignore)) continue;
            if (fall.point.y > rim - 0.03f) continue;               // still on the rim
            b.SpillTo = fall.point;
            break;
        }
        if (Settings.DebugLog.Value)
            Plugin.L.LogInfo($"Sanguine: basin found at ({p.x:0.##}, {p.y:0.##}, {p.z:0.##}): {b.MaxX - b.MinX:0.##} x {b.MaxZ - b.MinZ:0.##} m, " +
                             $"rim {(rim - bottom) * 100f:0} cm over its bottom, holds {b.Cap / 1000f:0.#} l (counting blood {Settings.BasinFill.Value:0}x), " +
                             $"{count} points {step * 100f:0.#} cm apart, {low} of 8 sides low");
        return b;
    }

    // ---------------------------------------------------------------- each frame

    private void UpdateBasins(float dt)
    {
        if (basins.Count == 0) return;
        if (basinsBroken || Settings.BasinFill.Value <= 0f) { ClearBasins(); return; }
        try
        {
            float k = Math.Clamp(dt / 0.5f, 0f, 1f);
            for (int i = 0; i < basins.Count; i++)
            {
                var b = basins[i];
                b.ShownMl += (b.Ml - b.ShownMl) * k;
                // over the rim: pours out onto the floor (as real blood, 4x for the look of it)
                if (b.Spill > 0.5f)
                {
                    float real = b.Spill / Math.Max(1f, BasinScale()) * 4f;
                    b.Spill = 0f;
                    if (real > 0.01f && !float.IsNaN(b.SpillTo.x)) Route(b.SpillTo, real, basinOk: false);
                }
                ShowBasin(b);
            }
        }
        catch (Exception e)
        {
            basinsBroken = true;
            Plugin.L.LogWarning($"Sanguine: tubs and sinks filling is off in this game build: {e.Message}");
            ClearBasins();
        }
    }

    // the level a basin's blood stands at: where the room under it holds that much
    private static float BasinLevel(Basin b, float ml)
    {
        double want = ml * 1e-6;
        float lo = b.Bottom, hi = b.Rim, a = b.Step * b.Step;
        for (int it = 0; it < 22; it++)
        {
            float mid = (lo + hi) * 0.5f;
            double v = 0;
            foreach (float f in b.Floor) if (f < mid) v += (mid - f) * a;
            if (v < want) lo = mid; else hi = mid;
        }
        return (lo + hi) * 0.5f;
    }

    private void ShowBasin(Basin b)
    {
        if (blobMat == null) return;
        if (b.ShownMl < 1f) { if (b.View != null && b.View.activeSelf) b.View.SetActive(false); return; }
        if (b.View == null) MakeBasinView(b);
        var origin = new Vector3((b.MinX + b.MaxX) * 0.5f, 0f, (b.MinZ + b.MaxZ) * 0.5f);
        // the mesh only when the amount changed enough to see
        if (MathF.Abs(b.ShownMl - b.DrawnMl) > Math.Max(0.5f, b.DrawnMl * 0.004f))
        {
            b.DrawnMl = b.ShownMl;
            b.Level = BasinLevel(b, b.ShownMl);
            origin.y = b.Level;
            for (int c = 0; c < b.Floor.Length; c++)
            {
                float f = b.Floor[c];
                float wx = b.X0 + (c % b.Nx) * b.Step, wz = b.Z0 + (c / b.Nx) * b.Step;
                b.Verts[c] = new Vector3(wx - origin.x, 0f, wz - origin.z);
                // how deep the blood stands here (below 0 outside: the edge is drawn where it crosses 0)
                b.Wet[c] = new Vector2(float.IsNaN(f) ? -0.004f : b.Level - f, 0f);
            }
            b.Mesh.vertices = b.Verts;
            b.Mesh.uv = b.Wet;
            b.Mesh.bounds = new Bounds(Vector3.zero, new Vector3(b.Nx * b.Step + 0.1f, 0.1f, b.Nz * b.Step + 0.1f));
            var tr = b.View.transform;
            tr.position = origin;
            tr.rotation = Quaternion.identity;
            tr.localScale = Vector3.one;
        }
        origin.y = b.Level;
        float depth = Math.Max(0f, b.Level - b.Bottom);
        float r = 0.5f * MathF.Sqrt((b.MaxX - b.MinX) * (b.MaxZ - b.MinZ));
        var blk = basinBlock ??= new MaterialPropertyBlock();
        blk.Clear();
        blk.SetVector(Id("_CFPoolC"), new Vector4(origin.x, b.Level, origin.z, Math.Max(0.05f, r)));
        // x: hidden where nothing is this close under it: a little more than it is deep
        blk.SetVector(Id("_CFPool"), new Vector4(Math.Clamp(depth + 0.05f, 0.05f, 1.2f), Math.Clamp(b.ShownMl / Math.Max(1f, b.Cap), 0f, 1f), b.Seed, depth));
        blk.SetVector(Id("_CFSlosh"), Vector4.zero);
        blk.SetVector(Id("_CFRip0"), b.Rip[0]);
        blk.SetVector(Id("_CFRip1"), b.Rip[1]);
        blk.SetVector(Id("_CFRip2"), b.Rip[2]);
        blk.SetVector(Id("_CFRip3"), b.Rip[3]);
        b.Rend.SetPropertyBlock(blk);
        if (!b.View.activeSelf) b.View.SetActive(true);
    }

    private void MakeBasinView(Basin b)
    {
        int nx = b.Nx, nz = b.Nz, n = nx * nz;
        b.Verts = new Vector3[n];
        b.Wet = new Vector2[n];
        var nrm = new Vector3[n];
        var tan = new Vector4[n];
        for (int i = 0; i < n; i++) { nrm[i] = Vector3.up; tan[i] = new Vector4(1, 0, 0, 1); }
        var tri = new int[(nx - 1) * (nz - 1) * 6];
        int q = 0;
        for (int z = 0; z < nz - 1; z++)
            for (int x = 0; x < nx - 1; x++)
            {
                int a = z * nx + x, c1 = a + 1, c2 = a + nx, d = c2 + 1;
                tri[q++] = a; tri[q++] = c2; tri[q++] = c1;
                tri[q++] = c1; tri[q++] = c2; tri[q++] = d;
            }
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = b.Verts;
        m.uv = b.Wet;
        m.normals = nrm;
        m.tangents = tan;
        m.triangles = tri;
        m.bounds = new Bounds(Vector3.zero, Vector3.one);
        b.Mesh = m;

        var go = new GameObject("CarlFlowBasin");
        go.transform.SetParent(root.transform, false);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        mf.sharedMesh = m;
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = blobMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        b.View = go;
        b.Rend = mr;
        go.SetActive(false);
        b.DrawnMl = -1f;
    }

    // the surface's soft edges use the camera's depth texture: wanted while one is in view
    private bool BasinInView()
    {
        if (basins.Count == 0) return false;
        if (Time.unscaledTime - basinSeenAt < 3f) return true;
        foreach (var b in basins)
        {
            if (b.Rend == null || b.View == null || !b.View.activeSelf) continue;
            bool seen;
            try { seen = b.Rend.isVisible; }
            catch { seen = true; }
            if (!seen) continue;
            basinSeenAt = Time.unscaledTime;
            return true;
        }
        return false;
    }

    private void ClearBasins()
    {
        foreach (var b in basins)
        {
            if (b.View != null) Object.Destroy(b.View);
            if (b.Mesh != null) Object.Destroy(b.Mesh);
        }
        basins.Clear();
        basinMiss.Clear();
    }

    private string BasinStatus()
    {
        string s;
        if (Settings.BasinFill.Value <= 0f) s = "basins off";
        else
        {
            Basin full = null;
            foreach (var b in basins) if (full == null || b.Ml / b.Cap > full.Ml / full.Cap) full = b;
            s = $"basins {basins.Count}" +
                (full != null ? $" (fullest {full.Ml / 1000f:0.#} of {full.Cap / 1000f:0.#} l, level {(full.Level - full.Bottom) * 100f:0.#} of {(full.Rim - full.Bottom) * 100f:0} cm)" : "") +
                $", places looked at {basinProbesSinceLog} (not basins {basinMiss.Count}), blood into basins {basinTakesSinceLog}x {basinMlSinceLog:0.#} ml";
        }
        basinProbesSinceLog = basinTakesSinceLog = 0;
        basinMlSinceLog = 0f;
        return s;
    }
}
