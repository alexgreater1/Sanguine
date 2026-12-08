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
    private int dropsInMesh;                               // quads in use last time it was built (the rest are collapsed)
    private int dropNeedPeak;
    private float dropShrinkTimer;
    private Il2CppStructArray<Vector3> dropPos, dropNor;
    private Il2CppStructArray<Vector4> dropTan;
    private Il2CppStructArray<Vector2> dropUv, dropUv2;     // uv2.x = oxygen (-1 venous .. +1 arterial)
    // 0.6.3: the mesh is built in these managed arrays and copied into the il2cpp ones above in one
    // go (CopyIn); each il2cpp array index costs a few native calls (object, length), and a drop
    // wrote 20 of them, so heavy bleeding (streams) spent ~1-2 ms a frame on that alone
    private Vector3[] mPos, mNor;
    private Vector4[] mTan;
    private Vector2[] mUv, mUv2;
    private static int rawArrays;                          // 0 unchecked, 1 straight memory copies work, -1 use the indexers
    private static int rawDrops;                           // the same for reading the game's drops
    private Renderer gameDropRenderer;                     // the game's droplet particles, hidden while ours draw
    private bool dropsBroken, dropsShown;
    private int dropsDrawnMax, bigDropsLogged;
    private const int MaxDrawnDrops = 4096;
    private const float MaxDrawnDrop = 0.025f;             // m: the widest a drop is drawn

    private bool FluidDropsWanted => dropMat != null && !dropsBroken && AllBloodActive && Settings.FluidDroplets.Value;

    private unsafe void UpdateDrops(LabEffects fx)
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
            // room for the drops and the stream pieces between them; after a big spray the mesh
            // shrinks back once 3 s go by needing under a quarter of it (0.6.1: every frame sends
            // the whole mesh, however few drops are in it)
            int need = n * 2;
            if (need > dropNeedPeak) dropNeedPeak = need;
            if ((dropShrinkTimer += Time.unscaledDeltaTime) > 3f)
            {
                dropShrinkTimer = 0f;
                if (dropCap > 256 && dropCap >= 4 * Math.Max(64, dropNeedPeak)) dropCap = 0;   // rebuilt smaller just below
                dropNeedPeak = need;
            }
            EnsureDropMesh(need);
            bool oxOn = OxStrength > 0f;
            streamPts.Clear();

            float size = Math.Clamp(Settings.DropletSize.Value, 0.25f, 6f);
            Vector3 camRight;
            try { camRight = viewCam.transform.right; } catch { camRight = Vector3.right; }
            float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue;
            float hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
            int drawn = 0;
            // the game's drops read straight from the array's memory (checked once against the indexer)
            if (rawDrops == 0)
            {
                var r0 = ((BloodDroplets.Drop*)((byte*)arr.Pointer + IntPtr.Size * 4))[0];
                var i0 = arr[0];
                rawDrops = r0.P == i0.P && r0.V == i0.V && r0.Age == i0.Age && r0.Diameter == i0.Diameter ? 1 : -1;
                Plugin.L.LogInfo($"Sanguine: game droplets read {(rawDrops > 0 ? "straight from memory" : "through the indexer (memory layout differs)")}");
            }
            BloodDroplets.Drop* raw = rawDrops > 0 ? (BloodDroplets.Drop*)((byte*)arr.Pointer + IntPtr.Size * 4) : null;
            for (int i = 0; i < n; i++)
            {
                var d = raw != null ? raw[i] : arr[i];
                float dia = d.Diameter;
                var kind = d.Kind;
                if (Settings.DebugLog.Value && bigDropsLogged < 6 && d.Age < 0.05f && (kind == BloodDroplets.Kind.Puff || dia > 0.012f))
                {
                    bigDropsLogged++;
                    var vv = d.V;
                    Plugin.L.LogInfo($"Sanguine: big game droplet {kind}: diameter {dia * 1000f:0.#} mm, volume {d.Volume:0.###}, " +
                                     $"speed {MathF.Sqrt(vv.x * vv.x + vv.y * vv.y + vv.z * vv.z):0.##} m/s, life {d.Life:0.##}, source {d.Source}, part {d.Part}" +
                                     (kind == BloodDroplets.Kind.Puff ? " (a mist puff: not drawn)" : $" (drawn {Math.Min(dia * Math.Clamp(Settings.DropletSize.Value, 0.25f, 6f), MaxDrawnDrop) * 1000f:0} mm)"));
                }
                // no size, or a soft mist puff (the game draws those as a fading cloud, not a drop;
                // as a glossy bead it was a big blob hanging a second where a head was shot)
                if (!(dia > 0f) || dia > 0.05f || kind == BloodDroplets.Kind.Puff) continue;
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
                // at most MaxDrawnDrop across (the game's biggest gush drops read as blobs past that).
                // Far away a drop is kept about a pixel wide so it doesn't flicker, but (0.6.4) drawn
                // only in part (screen-door, uv2.y = share of its pixels left out), as much as it is
                // smaller than that pixel, and not stretched past its real length: a 2 mm drop 20 m
                // off was a solid 4 x 13 cm streak, so shots from afar threw huge blobs
                float realW = Math.Min(dia * size, MaxDrawnDrop) * 0.5f;
                float halfW = Math.Max(realW, dist * 0.0008f);
                float thin = 1f - realW / halfW;
                float halfL = Math.Max(realW * (1f + Math.Min(speed * 0.15f, 2.5f)), halfW);
                if (thin > 0.05f) dropsThinned++;
                OxAdd(p, d.Sat, speed);
                float ox = oxOn ? OxOfSat(d.Sat) : 0f;
                // drops from one wound, close in time and space, are a stream (fast bleeding):
                // pieces are drawn between them below. Spurts (pumped out, arterial or venous) and a
                // wound's own drips (the game's, part >= 0) when they pour out fast; never drips off
                // edges, ceilings or limbs hanging still (those come slower, or are Sanguine's, part -1)
                if (kind == BloodDroplets.Kind.Spurt || (kind == BloodDroplets.Kind.Drip && d.Part >= 0))
                    streamPts.Add(new StreamPt
                    {
                        Key = ((long)d.Source << 16) ^ ((long)(byte)d.Part << 8) ^ (long)(byte)kind,
                        Age = d.Age, P = p, V = v, HalfW = halfW, Ox = ox, Speed = speed, Q = drawn,
                        Spurt = kind == BloodDroplets.Kind.Spurt, Thin = thin
                    });
                int o = drawn * 4;
                // (0.6.4) uv = corner x the bead's half size, the quad DropMargin bigger: the shader
                // ray-traces the bead from each eye inside it (CarlFlowDrops, DROP_MARGIN)
                float mL = halfL * DropMargin, mW = halfW * DropMargin;
                SetDropVertex(o,     p, a, b, -mL, -mW, nrm, -halfL, -halfW, ox, thin);
                SetDropVertex(o + 1, p, a, b,  mL, -mW, nrm,  halfL, -halfW, ox, thin);
                SetDropVertex(o + 2, p, a, b,  mL,  mW, nrm,  halfL,  halfW, ox, thin);
                SetDropVertex(o + 3, p, a, b, -mL,  mW, nrm, -halfL,  halfW, ox, thin);
                lx = Math.Min(lx, p.x); ly = Math.Min(ly, p.y); lz = Math.Min(lz, p.z);
                hx = Math.Max(hx, p.x); hy = Math.Max(hy, p.y); hz = Math.Max(hz, p.z);
                drawn++;
            }
            drawn = AddStreams(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            if (drawn == 0) { HideOwnDrops(); return; }
            // quads used last frame and not now: collapsed to nothing (the rest still are)
            var corner = new Vector3(lx, ly, lz);
            int used = Math.Max(drawn, Math.Min(dropsInMesh, dropCap));
            for (int q = drawn * 4; q < used * 4; q++)
            {
                mPos[q] = corner;
                mUv[q] = default;
            }
            CopyIn(mPos, dropPos, used * 4);
            CopyIn(mNor, dropNor, used * 4);
            CopyIn(mTan, dropTan, used * 4);
            CopyIn(mUv, dropUv, used * 4);
            CopyIn(mUv2, dropUv2, used * 4);
            dropsInMesh = drawn;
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

    private void SetDropVertex(int i, Vector3 p, Vector3 a, Vector3 b, float along, float across, Vector3 nrm, float u, float v, float ox, float thin = 0f)
    {
        mPos[i] = new Vector3(p.x + a.x * along + b.x * across, p.y + a.y * along + b.y * across, p.z + a.z * along + b.z * across);
        mNor[i] = nrm;
        mTan[i] = new Vector4(a.x, a.y, a.z, 1f);                  // with the normal: bitangent = b
        mUv[i] = new Vector2(u, v);
        mUv2[i] = new Vector2(ox, thin);
    }

    // the first n elements of a managed array into an il2cpp one: one memory copy (header: klass,
    // monitor, bounds, length = 4 pointers on 64-bit; checked once by RawArraysOk), else element by element
    private static unsafe void CopyIn<T>(T[] src, Il2CppStructArray<T> dst, int n) where T : unmanaged
    {
        if (n <= 0) return;
        if (rawArrays > 0)
        {
            long bytes = (long)n * sizeof(T);
            fixed (T* s = src) Buffer.MemoryCopy(s, (byte*)dst.Pointer + IntPtr.Size * 4, bytes, bytes);
        }
        else for (int i = 0; i < n; i++) dst[i] = src[i];
    }

    private static unsafe void RawArraysOk(Il2CppStructArray<Vector3> a)
    {
        if (rawArrays != 0 || a.Length < 2) return;
        var probe = new Vector3(1.25f, -2.5f, 3.75f);
        *(Vector3*)((byte*)a.Pointer + IntPtr.Size * 4 + sizeof(Vector3)) = probe;
        rawArrays = a[1] == probe ? 1 : -1;
        a[1] = default;
        Plugin.L.LogInfo($"Sanguine: droplet mesh {(rawArrays > 0 ? "copied in one go" : "copied element by element (memory layout differs)")}");
    }

    // ---- streams (0.5.9): fast bleeding drawn as a continuous jet, not a string of beads ----
    private struct StreamPt { public long Key; public float Age, HalfW, Ox, Speed, Thin; public Vector3 P, V; public int Q; public bool Spurt, Joined, HasUp; }
    private readonly System.Collections.Generic.List<StreamPt> streamPts = new();
    private int streamPiecesMax, streamFlowMax, dropsThinned;
    private const float DropMargin = 1.15f;                    // = DROP_MARGIN in CarlFlowDrops.shader
    private const float StreamWidth = 0.65f;   // 0.85 looked like wide silly string, 0.45 too thin   // a stream's width, as a share of its drops' drawn width

    // Drops from the same wound (source body, body part, kind) that left close behind each other
    // and are still close together are joined by a thin band (rounded across, like a tube), and
    // the drops in it shrink to about the band's width, so it reads as one jet of liquid, not
    // beads on a string. Spurts: within 0.12 s; a wound's drips only when they pour (within
    // 0.05 s, 20+ a second), so slow bleeding stays separate drops, and each heartbeat's pulse is
    // its own jet. Returns the new count of quads.
    //
    // Each drop is joined to the drop AHEAD of it on its own path: an older one from the same wound
    // that lies along the two drops' direction of travel (a ballistic pair's chord runs along their
    // mean velocity), closest first. A long cut (a melee slit across the neck) spurts from several
    // points at once; joining simply the next drop by age hopped between those jets (zigzag).
    private int AddStreams(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        int pieces = 0, flow = 0;
        if (streamPts.Count < 2) return drawn;
        // same age (a splash's finger, launched in one go): the one further along its motion last,
        // as an older drop would be, so it is found as the one ahead
        streamPts.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key)
                               : x.Age != y.Age ? x.Age.CompareTo(y.Age)
                               : Vector3.Dot(x.P, x.V).CompareTo(Vector3.Dot(y.P, y.V)));
        int count = streamPts.Count;
        for (int i = 0; i < count - 1 && drawn < dropCap; i++)
        {
            var s0 = streamPts[i];
            bool spurt = s0.Spurt;
            float gap = spurt ? 0.12f : 0.05f;
            int best = -1;
            float bestCost = float.MaxValue, ex = 0f, ey = 0f, ez = 0f;
            for (int j = i + 1; j < count && j <= i + 24; j++)
            {
                var c = streamPts[j];
                if (c.Key != s0.Key || c.Age - s0.Age > gap) break;
                if (c.HasUp) continue;                               // already continues another drop
                float dx = c.P.x - s0.P.x, dy = c.P.y - s0.P.y, dz = c.P.z - s0.P.z;
                float l = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                float sp = Math.Max(s0.Speed, c.Speed);
                // (0.6.4) a jet holds together only a few cm before it breaks into drops: 0.6.3 let a
                // spurt bridge speed x 0.12 s (36 cm at 3 m/s), so arcs became long straight rods
                // bent at each drop (player report). Farther drops stay drops.
                float reach = spurt ? Math.Clamp(sp * 0.04f, 0.03f, 0.07f) : Math.Clamp(sp * 0.04f, 0.02f, 0.05f);
                if (l < 1e-4f || l > reach || float.IsNaN(l)) continue;
                // along their mean velocity, and how far off to the side of it
                float ux = s0.V.x + c.V.x, uy = s0.V.y + c.V.y, uz = s0.V.z + c.V.z;
                float lu = MathF.Sqrt(ux * ux + uy * uy + uz * uz);
                if (lu < 1e-3f) continue;
                float along = (dx * ux + dy * uy + dz * uz) / lu;
                if (along <= 0f) continue;                           // the older drop must be downstream
                float side = MathF.Sqrt(Math.Max(0f, l * l - along * along));
                if (side > 0.003f + 0.2f * along) continue;          // a neighbouring jet, not this one (0.35: sharp bends)
                float cost = side + 0.25f * along;
                if (cost < bestCost) { bestCost = cost; best = j; ex = dx; ey = dy; ez = dz; }
            }
            if (best < 0) continue;
            var s1 = streamPts[best];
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
            s0.Joined = true; streamPts[i] = s0;
            s1.Joined = true; s1.HasUp = true; streamPts[best] = s1;
            if (!spurt) flow++;
            float halfL = la * 0.5f;
            float ox = (s0.Ox + s1.Ox) * 0.5f;
            float thin = (s0.Thin + s1.Thin) * 0.5f;
            int o = drawn * 4;
            // u = 0 everywhere: the shader only rounds it across (a tube), not at the ends
            SetDropVertex(o,     mid, a, b, -halfL, -halfW, nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 1, mid, a, b,  halfL, -halfW, nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 2, mid, a, b,  halfL,  halfW, nrm, 0f,  1f, ox, thin);
            SetDropVertex(o + 3, mid, a, b, -halfL,  halfW, nrm, 0f,  1f, ox, thin);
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
                var v = mPos[q];
                mPos[q] = new Vector3(s.P.x + (v.x - s.P.x) * f, s.P.y + (v.y - s.P.y) * f, s.P.z + (v.z - s.P.z) * f);
                mUv[q] *= f;                                   // (its size, for the shader's bead)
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
            if (drawLayer >= 0) dropGo.layer = drawLayer;     // (0.6.4) where the level's lights reach
            dropGo.transform.position = Vector3.zero;
            dropGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(dropGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            dropRenderer = new MeshRenderer(dropGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            dropRenderer.sharedMaterial = dropMat;
            dropRenderer.shadowCastingMode = ShadowCastingMode.Off;
            dropRenderer.receiveShadows = true;                   // (0.6.4) the sun's shadow darkens them (AirLight)
            dropRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;   // the level's probes: dark rooms, dark drops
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
        dropsInMesh = 0;                                   // new arrays: all zero, every quad collapsed
        dropPos = new Il2CppStructArray<Vector3>(cap * 4);
        dropNor = new Il2CppStructArray<Vector3>(cap * 4);
        dropTan = new Il2CppStructArray<Vector4>(cap * 4);
        dropUv = new Il2CppStructArray<Vector2>(cap * 4);
        dropUv2 = new Il2CppStructArray<Vector2>(cap * 4);
        mPos = new Vector3[cap * 4];
        mNor = new Vector3[cap * 4];
        mTan = new Vector4[cap * 4];
        mUv = new Vector2[cap * 4];
        mUv2 = new Vector2[cap * 4];
        RawArraysOk(dropPos);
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
                 : FluidDropsWanted ? $"flying droplets drawn as fluid, most at once {dropsDrawnMax} (stream pieces {streamPiecesMax}, of them wound drips pouring {streamFlowMax}; far drops drawn in part {dropsThinned})"
                 : "flying droplets: game's look";
        dropsDrawnMax = streamPiecesMax = streamFlowMax = dropsThinned = 0;
        return s;
    }
}
