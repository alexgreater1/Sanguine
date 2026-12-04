using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarlFlow;

/// <summary>
/// The game's airborne blood droplets drawn as Sanguine's fluid (0.5.5): the game still flies them
/// (BloodDroplets: where they go, where they land, how much blood they carry), but its own particle
/// renderer is hidden and each drop is drawn here as a glossy bead of the same blood as the pools
/// (shader Hidden/CarlFlow/Drops), DropletSize times its real diameter so it reads as the blood
/// it leaves on the floor, and stretched along its motion. One mesh of camera-facing quads,
/// rebuilt every frame from BloodDroplets.drops[0..count).
/// </summary>
internal sealed partial class FlowCore
{
    private Material dropMat;
    private GameObject dropGo;
    private MeshRenderer dropRenderer;
    private Mesh dropMesh;
    private int dropCap;                                   // quads the mesh has room for
    private Il2CppStructArray<Vector3> dropPos, dropNor;
    private Il2CppStructArray<Vector4> dropTan;
    private Il2CppStructArray<Vector2> dropUv, dropUv2;     // uv2.x = oxygen (-1 venous .. +1 arterial)
    private Renderer gameDropRenderer;                     // the game's droplet particles, hidden while ours draw
    private bool dropsBroken, dropsShown;
    private int dropsDrawnMax;
    private const int MaxDrawnDrops = 4096;

    private bool FluidDropsWanted => dropMat != null && !dropsBroken && AllBloodActive && Settings.FluidDroplets.Value;

    private void UpdateDrops(LabEffects fx)
    {
        BloodDroplets bd = null;
        try { bd = fx.Droplets; } catch { /* no droplets this level */ }
        if (bd == null) { HideOwnDrops(); return; }

        if (!FluidDropsWanted)
        {
            try { CollectOx(bd); } catch { OxBegin(); }
            ShowGameDrops(bd, true);
            HideOwnDrops();
            return;
        }
        try
        {
            OxBegin();
            ShowGameDrops(bd, false);
            int n = Math.Min(bd.count, MaxDrawnDrops);
            var arr = bd.drops;
            if (n <= 0 || arr == null || !CameraPos(out Vector3 cam)) { HideOwnDrops(); return; }
            n = Math.Min(n, arr.Length);
            EnsureDropMesh(n * 2);                                   // drops, and stream pieces between them
            bool oxOn = OxStrength > 0f;
            streamPts.Clear();

            float size = Math.Clamp(Settings.DropletSize.Value, 0.25f, 6f);
            Vector3 camRight;
            try { camRight = viewCam.transform.right; } catch { camRight = Vector3.right; }
            float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue;
            float hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
            int drawn = 0;
            for (int i = 0; i < n; i++)
            {
                var d = arr[i];
                float dia = d.Diameter;
                if (!(dia > 0f) || dia > 0.05f) continue;               // no size, or a big soft puff
                var p = d.P;
                float tx = cam.x - p.x, ty = cam.y - p.y, tz = cam.z - p.z;
                float dist = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
                if (dist < 0.03f || dist > 60f || float.IsNaN(dist)) continue;
                var nrm = new Vector3(tx / dist, ty / dist, tz / dist);    // towards the camera
                var v = d.V;
                float vn = v.x * nrm.x + v.y * nrm.y + v.z * nrm.z;
                var a = new Vector3(v.x - nrm.x * vn, v.y - nrm.y * vn, v.z - nrm.z * vn);   // motion across the view
                float la = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
                if (la > 1e-3f) a = new Vector3(a.x / la, a.y / la, a.z / la);
                else a = camRight;
                var b = Cross(nrm, a);
                float speed = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
                // at least about a pixel and a half wide, so far drops don't flicker
                float halfW = Math.Max(dia * size * 0.5f, dist * 0.0009f);
                float halfL = halfW * (1f + Math.Min(speed * 0.15f, 2.5f));
                float ox = 0f;
                if (oxOn) { OxAdd(p, d.Sat); ox = OxOfSat(d.Sat); }
                // drops from one wound, close in time and space, are a stream (fast bleeding):
                // pieces are drawn between them below. Spurts (pumped out, arterial or venous) and a
                // wound's own drips (the game's, part >= 0) when they pour out fast; never drips off
                // edges, ceilings or limbs hanging still (those come slower, or are Sanguine's, part -1)
                var kind = d.Kind;
                if (kind == BloodDroplets.Kind.Spurt || (kind == BloodDroplets.Kind.Drip && d.Part >= 0))
                    streamPts.Add(new StreamPt
                    {
                        Key = ((long)d.Source << 16) ^ ((long)(byte)d.Part << 8) ^ (long)(byte)kind,
                        Age = d.Age, P = p, HalfW = halfW, Ox = ox, Speed = speed, Q = drawn,
                        Spurt = kind == BloodDroplets.Kind.Spurt
                    });
                int o = drawn * 4;
                SetDropVertex(o,     p, a, b, -halfL, -halfW, nrm, -1f, -1f, ox);
                SetDropVertex(o + 1, p, a, b,  halfL, -halfW, nrm,  1f, -1f, ox);
                SetDropVertex(o + 2, p, a, b,  halfL,  halfW, nrm,  1f,  1f, ox);
                SetDropVertex(o + 3, p, a, b, -halfL,  halfW, nrm, -1f,  1f, ox);
                lx = Math.Min(lx, p.x); ly = Math.Min(ly, p.y); lz = Math.Min(lz, p.z);
                hx = Math.Max(hx, p.x); hy = Math.Max(hy, p.y); hz = Math.Max(hz, p.z);
                drawn++;
            }
            drawn = AddStreams(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            if (drawn == 0) { HideOwnDrops(); return; }
            // the rest of the mesh: collapsed to nothing
            var corner = new Vector3(lx, ly, lz);
            for (int q = drawn * 4; q < dropCap * 4; q++)
            {
                dropPos[q] = corner;
                dropUv[q] = default;
            }
            dropMesh.vertices = dropPos;
            dropMesh.normals = dropNor;
            dropMesh.tangents = dropTan;
            dropMesh.uv = dropUv;
            dropMesh.uv2 = dropUv2;
            dropMesh.bounds = new Bounds(new Vector3((lx + hx) * 0.5f, (ly + hy) * 0.5f, (lz + hz) * 0.5f),
                                         new Vector3(hx - lx + 0.2f, hy - ly + 0.2f, hz - lz + 0.2f));
            if (!dropsShown) { dropGo.SetActive(true); dropsShown = true; }
            if (drawn > dropsDrawnMax) dropsDrawnMax = drawn;
        }
        catch (Exception e)
        {
            dropsBroken = true;
            Plugin.L.LogWarning($"Sanguine: flying droplets go back to the game's own look: {e.Message}");
            HideOwnDrops();
            ShowGameDrops(bd, true);
        }
    }

    private void SetDropVertex(int i, Vector3 p, Vector3 a, Vector3 b, float along, float across, Vector3 nrm, float u, float v, float ox)
    {
        dropPos[i] = new Vector3(p.x + a.x * along + b.x * across, p.y + a.y * along + b.y * across, p.z + a.z * along + b.z * across);
        dropNor[i] = nrm;
        dropTan[i] = new Vector4(a.x, a.y, a.z, 1f);               // with the normal: bitangent = b
        dropUv[i] = new Vector2(u, v);
        dropUv2[i] = new Vector2(ox, 0f);
    }

    // ---- streams (0.5.9): fast bleeding drawn as a continuous jet, not a string of beads ----
    private struct StreamPt { public long Key; public float Age, HalfW, Ox, Speed; public Vector3 P; public int Q; public bool Spurt, Joined; }
    private readonly System.Collections.Generic.List<StreamPt> streamPts = new();
    private int streamPiecesMax, streamFlowMax;
    private const float StreamWidth = 0.65f;   // 0.85 looked like wide silly string, 0.45 too thin   // a stream's width, as a share of its drops' drawn width

    // Drops from the same wound (source body, body part, kind) that left close behind each other
    // and are still close together are joined by a thin band (rounded across, like a tube), and
    // the drops in it shrink to about the band's width, so it reads as one jet of liquid, not
    // beads on a string. Spurts: within 0.12 s; a wound's drips only when they pour (within
    // 0.05 s, 20+ a second), so slow bleeding stays separate drops, and each heartbeat's pulse is
    // its own jet. Returns the new count of quads.
    private int AddStreams(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        int pieces = 0, flow = 0;
        if (streamPts.Count < 2) return drawn;
        streamPts.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key) : x.Age.CompareTo(y.Age));
        for (int i = 1; i < streamPts.Count && drawn < dropCap; i++)
        {
            var s0 = streamPts[i - 1];
            var s1 = streamPts[i];
            if (s0.Key != s1.Key) continue;
            bool spurt = s0.Spurt;
            if (s1.Age - s0.Age > (spurt ? 0.12f : 0.05f)) continue;
            float ex = s1.P.x - s0.P.x, ey = s1.P.y - s0.P.y, ez = s1.P.z - s0.P.z;
            float len = MathF.Sqrt(ex * ex + ey * ey + ez * ez);
            float sp = Math.Max(s0.Speed, s1.Speed);
            float reach = spurt ? Math.Max(0.1f, sp * 0.12f) : Math.Max(0.04f, sp * 0.06f);
            if (len < 1e-4f || len > reach || float.IsNaN(len)) continue;
            var mid = new Vector3((s0.P.x + s1.P.x) * 0.5f, (s0.P.y + s1.P.y) * 0.5f, (s0.P.z + s1.P.z) * 0.5f);
            float tx = cam.x - mid.x, ty = cam.y - mid.y, tz = cam.z - mid.z;
            float dist = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
            if (dist < 0.03f) continue;
            var nrm = new Vector3(tx / dist, ty / dist, tz / dist);
            float en = ex * nrm.x + ey * nrm.y + ez * nrm.z;
            var a = new Vector3(ex - nrm.x * en, ey - nrm.y * en, ez - nrm.z * en);   // along it, across the view
            float la = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
            if (la < 1e-4f) continue;
            a = new Vector3(a.x / la, a.y / la, a.z / la);
            var b = Cross(nrm, a);
            float halfW = Math.Min(s0.HalfW, s1.HalfW) * StreamWidth;
            s0.Joined = true; streamPts[i - 1] = s0;
            s1.Joined = true; streamPts[i] = s1;
            if (!spurt) flow++;
            float halfL = la * 0.5f;
            float ox = (s0.Ox + s1.Ox) * 0.5f;
            int o = drawn * 4;
            // u = 0 everywhere: the shader only rounds it across (a tube), not at the ends
            SetDropVertex(o,     mid, a, b, -halfL, -halfW, nrm, 0f, -1f, ox);
            SetDropVertex(o + 1, mid, a, b,  halfL, -halfW, nrm, 0f, -1f, ox);
            SetDropVertex(o + 2, mid, a, b,  halfL,  halfW, nrm, 0f,  1f, ox);
            SetDropVertex(o + 3, mid, a, b, -halfL,  halfW, nrm, 0f,  1f, ox);
            lx = Math.Min(lx, mid.x); ly = Math.Min(ly, mid.y); lz = Math.Min(lz, mid.z);
            hx = Math.Max(hx, mid.x); hy = Math.Max(hy, mid.y); hz = Math.Max(hz, mid.z);
            drawn++;
            pieces++;
        }
        // drops in a stream: shrunk round their centre to a little over the band's width
        foreach (var s in streamPts)
        {
            if (!s.Joined) continue;
            const float f = StreamWidth * 1.15f;
            for (int q = s.Q * 4; q < s.Q * 4 + 4; q++)
            {
                var v = dropPos[q];
                dropPos[q] = new Vector3(s.P.x + (v.x - s.P.x) * f, s.P.y + (v.y - s.P.y) * f, s.P.z + (v.z - s.P.z) * f);
            }
        }
        if (pieces > streamPiecesMax) streamPiecesMax = pieces;
        if (flow > streamFlowMax) streamFlowMax = flow;
        return drawn;
    }

    // Room for at least n quads (grows in powers of two; the index list only changes then).
    private void EnsureDropMesh(int n)
    {
        if (dropGo == null)
        {
            dropGo = new GameObject("CarlFlowDrops");
            dropGo.transform.SetParent(root.transform, false);
            dropGo.transform.position = Vector3.zero;
            dropGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(dropGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            dropRenderer = new MeshRenderer(dropGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            dropRenderer.sharedMaterial = dropMat;
            dropRenderer.shadowCastingMode = ShadowCastingMode.Off;
            dropRenderer.receiveShadows = false;
            dropRenderer.lightProbeUsage = LightProbeUsage.Off;
            dropRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            dropMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            dropMesh.MarkDynamic();
            mf.sharedMesh = dropMesh;
            dropGo.SetActive(false);
            dropsShown = false;
        }
        if (n <= dropCap) return;
        int cap = 64;
        while (cap < n) cap *= 2;
        dropCap = cap;
        dropPos = new Il2CppStructArray<Vector3>(cap * 4);
        dropNor = new Il2CppStructArray<Vector3>(cap * 4);
        dropTan = new Il2CppStructArray<Vector4>(cap * 4);
        dropUv = new Il2CppStructArray<Vector2>(cap * 4);
        dropUv2 = new Il2CppStructArray<Vector2>(cap * 4);
        var tri = new int[cap * 6];
        for (int q = 0; q < cap; q++)
        {
            int v = q * 4, k = q * 6;
            // clockwise as seen from the camera (Unity's front faces): with b = nrm x a, corners
            // 0 1 2 3 go round clockwise on screen. (0.5.5 had them the other way: all culled.)
            tri[k] = v; tri[k + 1] = v + 1; tri[k + 2] = v + 2;
            tri[k + 3] = v; tri[k + 4] = v + 2; tri[k + 5] = v + 3;
        }
        dropMesh.Clear();
        dropMesh.vertices = dropPos;
        dropMesh.normals = dropNor;
        dropMesh.tangents = dropTan;
        dropMesh.uv = dropUv;
        dropMesh.uv2 = dropUv2;
        dropMesh.triangles = tri;
    }

    private void HideOwnDrops()
    {
        if (dropsShown && dropGo != null) dropGo.SetActive(false);
        dropsShown = false;
    }

    private void ShowGameDrops(BloodDroplets bd, bool show)
    {
        try
        {
            var r = bd?.Renderer;
            if (r == null) return;
            if (gameDropRenderer == null || gameDropRenderer.Pointer != r.Pointer)
            {
                if (gameDropRenderer != null && !show) { try { gameDropRenderer.forceRenderingOff = false; } catch { /* gone with its level */ } }
                gameDropRenderer = r;
            }
            if (r.forceRenderingOff == show) r.forceRenderingOff = !show;
        }
        catch { /* the game's droplets stay as they are */ }
    }

    private void RestoreGameDrops()
    {
        HideOwnDrops();
        try { if (gameDropRenderer != null) gameDropRenderer.forceRenderingOff = false; } catch { /* gone with its level */ }
    }

    private string DropsStatus()
    {
        string s = dropMat == null ? "flying droplets: game's look (no shader)"
                 : dropsBroken ? "flying droplets: game's look (failed)"
                 : FluidDropsWanted ? $"flying droplets drawn as fluid, most at once {dropsDrawnMax} (stream pieces {streamPiecesMax}, of them wound drips pouring {streamFlowMax})"
                 : "flying droplets: game's look";
        dropsDrawnMax = streamPiecesMax = streamFlowMax = 0;
        return s;
    }
}
