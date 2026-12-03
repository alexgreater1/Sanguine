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
    private Il2CppStructArray<Vector2> dropUv;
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
            ShowGameDrops(bd, true);
            HideOwnDrops();
            return;
        }
        try
        {
            ShowGameDrops(bd, false);
            int n = Math.Min(bd.count, MaxDrawnDrops);
            var arr = bd.drops;
            if (n <= 0 || arr == null || !CameraPos(out Vector3 cam)) { HideOwnDrops(); return; }
            n = Math.Min(n, arr.Length);
            EnsureDropMesh(n);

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
                int o = drawn * 4;
                SetDropVertex(o,     p, a, b, -halfL, -halfW, nrm, -1f, -1f);
                SetDropVertex(o + 1, p, a, b,  halfL, -halfW, nrm,  1f, -1f);
                SetDropVertex(o + 2, p, a, b,  halfL,  halfW, nrm,  1f,  1f);
                SetDropVertex(o + 3, p, a, b, -halfL,  halfW, nrm, -1f,  1f);
                lx = Math.Min(lx, p.x); ly = Math.Min(ly, p.y); lz = Math.Min(lz, p.z);
                hx = Math.Max(hx, p.x); hy = Math.Max(hy, p.y); hz = Math.Max(hz, p.z);
                drawn++;
            }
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

    private void SetDropVertex(int i, Vector3 p, Vector3 a, Vector3 b, float along, float across, Vector3 nrm, float u, float v)
    {
        dropPos[i] = new Vector3(p.x + a.x * along + b.x * across, p.y + a.y * along + b.y * across, p.z + a.z * along + b.z * across);
        dropNor[i] = nrm;
        dropTan[i] = new Vector4(a.x, a.y, a.z, 1f);               // with the normal: bitangent = b
        dropUv[i] = new Vector2(u, v);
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
                 : FluidDropsWanted ? $"flying droplets drawn as fluid, most at once {dropsDrawnMax}"
                 : "flying droplets: game's look";
        dropsDrawnMax = 0;
        return s;
    }
}
