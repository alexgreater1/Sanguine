using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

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
    private Il2CppStructArray<UnityEngine.Vector3> dropPos, dropNor;
    private Il2CppStructArray<UnityEngine.Vector4> dropTan;
    private Il2CppStructArray<UnityEngine.Vector2> dropUv, dropUv2;     // uv2.x = oxygen (-1 venous .. +1 arterial)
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

    private bool FluidDropsWanted => dropMat != null && !dropsBroken && AllBloodActive && Settings.Blood(Settings.FluidDroplets);

    private unsafe void UpdateDrops(LabEffects fx)
    {
        BloodDroplets bd = null;
        try { bd = fx.Droplets; } catch { /* no droplets this level */ }
        if (bd == null) { HideOwnDrops(); return; }
        try { FreeHeldDrops(bd); } catch (Exception e) { if (dropHeldErrors++ < 1) Plugin.L.LogInfo($"Sanguine: drops that hang in the air aren't let go: {e.Message}"); }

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
            int n = Math.Min(bd.count, MaxDrawnDrops), bodyQuads = BodyQuads();
            var arr = bd.drops;
            if ((n <= 0 && waterDrops.Count == 0 && goo.Count == 0 && strands.Count == 0 && tails.Count == 0 && haze.Count == 0 && bubbleQuads == 0 && bodyQuads == 0) || arr == null || arr.Length == 0 || !CameraPos(out Vector3 cam)) { HideOwnDrops(); return; }
            n = Math.Max(0, Math.Min(n, arr.Length));
            // room for the drops and the stream pieces between them; after a big spray the mesh
            // shrinks back once 3 s go by needing under a quarter of it (0.6.1: every frame sends
            // the whole mesh, however few drops are in it)
            int need = n * 4 + waterDrops.Count + GooQuads + StrandQuads + haze.Count + bubbleQuads + bodyQuads;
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
            tailPts.Clear();
            puffsNow = 0;

            float size = Math.Clamp(Settings.DropletSize.Value, 0.25f, 6f), now0 = Time.time;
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
                                     (kind == BloodDroplets.Kind.Puff ? " (a mist puff: drawn as specks)" : $" (drawn {Math.Min(dia * Math.Clamp(Settings.DropletSize.Value, 0.25f, 6f), MaxDrawnDrop) * 1000f:0} mm)"));
                }
                // no size, or a soft mist puff (the game draws those as a fading cloud, not a drop;
                // as a glossy bead it was a big blob hanging a second where a head was shot)
                if (kind == BloodDroplets.Kind.Puff)
                {
                    // (123) the game's own little spray where a shot goes in (owner: the base game has it, ours had none: since
                    // item 13 it wasn't drawn at all, as a bead it was a blob hanging a second): a puff of fine specks, as a
                    // blast's mist (uv2.x 3..4), growing and thinning out over its life
                    if (dia > 0f && dia < 0.3f && drawn < dropCap && GamePuff(d, cam, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz, drawn)) drawn++;
                    continue;
                }
                if (!(dia > 0f) || dia > 0.05f) continue;
                if (d.Held != 0 && dropHeld.Count > 0 && dropHeld.TryGetValue(PlaceKey(d.P), out var hd) && now0 - hd.At > 0.08f) continue;      // (182: waiting to land: where it hit)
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
                // (123) right in front of the eye not the full DropletSize: at 2x a gush's drops half a metre away were 1.5-2 cm
                // balls (owner: "more droplet shaped"); 1.3x within ~1 m, the full size from 3 m
                float near = dist < 0.8f ? 0f : dist > 3f ? 1f : (dist - 0.8f) / 2.2f;
                float sizeHere = 1f + (size - 1f) * (0.3f + 0.7f * near * near * (3f - 2f * near));
                float realW = Math.Min(dia * sizeHere, MaxDrawnDrop) * 0.5f;
                float halfW = Math.Max(realW, dist * 0.0008f);
                float thin = 1f - realW / halfW;
                float halfL = Math.Max(realW * (1f + Math.Min(speed * 0.15f, 2.5f)), halfW);
                if (thin > 0.05f) dropsThinned++;
                OxAdd(p, d.Sat, speed, v, kind == BloodDroplets.Kind.Spurt);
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
                // (123) a fast one drawn as a droplet: a tail tapering off behind it (only as much as it moves across the view)
                if (speed > 1.2f && la > 1e-3f && thin < 0.5f)
                {
                    float across = Math.Min(la / speed, 1f);
                    float tl = halfW * 2f * Math.Min((speed - 1.2f) / 2.5f, 1f) * 1.7f * across;
                    if (tl > halfW * 0.4f) tailPts.Add(new TailPt { P = p, A = a, B = b, N = nrm, HalfW = halfW, HalfL = halfL, Len = tl, Ox = ox, Thin = thin, Q = drawn });
                }
                lx = Math.Min(lx, p.x); ly = Math.Min(ly, p.y); lz = Math.Min(lz, p.z);
                hx = Math.Max(hx, p.x); hy = Math.Max(hy, p.y); hz = Math.Max(hz, p.z);
                drawn++;
            }
            drawn = AddStreams(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
            drawn = AddTails(drawn);
            if (puffsNow > puffsDrawnMax) puffsDrawnMax = puffsNow;
            drawn = AddWaterDrops(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);    // the rinse's spray
            drawn = AddGoo(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);           // slime off organs that fell out
            drawn = AddStrands(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);       // sinew between parts coming off
            drawn = AddHaze(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);          // the mist of a blast
            drawn = AddBubbles(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);       // at the lips of someone choking
            drawn = AddBody(drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);               // blood going over an edge in one body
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

    // (182, owner: "when his head crushes/deforms from a shotgun blast, a thing of blood drips from mid air straight downwards where he originally was standing")
    // When very many drops land at once the game puts some off (Drop.Held: they stop where they are, neither falling nor ageing, till it is their turn).
    // One that had hit HIM is looked at again a moment later, and if he has fallen away meanwhile it waited for ever (log: two drops in the air for 90 s
    // with nothing else going on): it hung there, drawn as falling. Such a one is let go after a third of a second: it falls on and lands.
    private readonly Dictionary<(int, int, int), (float At, int Times)> dropHeld = new();
    private readonly List<(int, int, int)> dropHeldOld = new();
    private float dropHeldTidy;
    private int dropHeldErrors, heldFreedSL, heldMostSL;
    private static (int, int, int) PlaceKey(UnityEngine.Vector3 p) => (BitConverter.SingleToInt32Bits(p.x), BitConverter.SingleToInt32Bits(p.y), BitConverter.SingleToInt32Bits(p.z));
    private unsafe void FreeHeldDrops(BloodDroplets bd)
    {
        var arr = bd.drops;
        int n = Math.Min(bd.count, arr != null ? arr.Length : 0), held = 0;
        float now = Time.time;
        if (dropHeld.Count > 0 && (now >= dropHeldTidy || now < dropHeldTidy - 2f))
        {
            dropHeldTidy = now + 1f;
            dropHeldOld.Clear();
            foreach (var kv in dropHeld) if (now - kv.Value.At > 2f || now < kv.Value.At) dropHeldOld.Add(kv.Key);
            foreach (var k in dropHeldOld) dropHeld.Remove(k);
        }
        if (n <= 0) return;
        BloodDroplets.Drop* raw = rawDrops > 0 ? (BloodDroplets.Drop*)((byte*)arr.Pointer + IntPtr.Size * 4) : null;
        for (int i = 0; i < n; i++)
        {
            if (raw != null && raw[i].Held == 0) continue;
            var d = raw != null ? raw[i] : arr[i];
            if (d.Held == 0) continue;
            held++;
            var k = PlaceKey(d.P);
            if (!dropHeld.TryGetValue(k, out var h)) { dropHeld[k] = (now, 0); continue; }
            if (now - h.At < (h.Times == 0 ? 0.35f : 0.12f)) continue;
            d.Held = 0;
            if (h.Times > 0) d.Life = 0f;                            // (put off again right there: it goes)
            if (raw != null) raw[i] = d; else arr[i] = d;
            dropHeld[k] = (now, h.Times + 1);
            heldFreedSL++;
        }
        heldMostSL = Math.Max(heldMostSL, held);
    }

    // the first n elements of a managed array into an il2cpp one: one memory copy (header: klass,
    // monitor, bounds, length = 4 pointers on 64-bit; checked once by RawArraysOk), else element by element
    // (T and U: the same vector, ours and Unity's)
    private static unsafe void CopyIn<T, U>(T[] src, Il2CppStructArray<U> dst, int n) where T : unmanaged where U : unmanaged
    {
        if (n <= 0) return;
        if (rawArrays > 0)
        {
            long bytes = (long)n * sizeof(T);
            fixed (T* s = src) Buffer.MemoryCopy(s, (byte*)dst.Pointer + IntPtr.Size * 4, bytes, bytes);
        }
        else for (int i = 0; i < n; i++) dst[i] = System.Runtime.CompilerServices.Unsafe.As<T, U>(ref src[i]);
    }

    private static unsafe void RawArraysOk(Il2CppStructArray<UnityEngine.Vector3> a)
    {
        if (rawArrays != 0 || a.Length < 2) return;
        var probe = new Vector3(1.25f, -2.5f, 3.75f);
        *(Vector3*)((byte*)a.Pointer + IntPtr.Size * 4 + sizeof(Vector3)) = probe;
        rawArrays = (Vector3)a[1] == probe ? 1 : -1;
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
        joinedQ.Clear();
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
            if (drawn + 1 >= dropCap) break;
            s0.Joined = true; streamPts[i] = s0;
            s1.Joined = true; s1.HasUp = true; streamPts[best] = s1;
            if (!spurt) flow++;
            float halfL = la * 0.5f;
            float ox = (s0.Ox + s1.Ox) * 0.5f;
            float thin = (s0.Thin + s1.Thin) * 0.5f;
            // (123) pinched in the middle, the more the farther apart its drops are: a jet breaking up into drops (owner: a cut
            // neck's spurts were rods between balls, "should be more droplet shaped"). Two pieces, s0's end to the neck, the neck
            // to s1's; u = 0 everywhere: the shader only rounds it across (a tube), not at the ends
            float gapL = MathF.Sqrt(ex * ex + ey * ey + ez * ez);
            float reachHere = spurt ? Math.Clamp(Math.Max(s0.Speed, s1.Speed) * 0.04f, 0.03f, 0.07f) : Math.Clamp(Math.Max(s0.Speed, s1.Speed) * 0.04f, 0.02f, 0.05f);
            float neck = halfW * (0.85f - 0.5f * Math.Clamp(gapL / reachHere, 0f, 1f));
            int o = drawn * 4;
            SetDropVertex(o,     mid, a, b, -halfL, -halfW, nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 1, mid, a, b,  0f,    -neck,  nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 2, mid, a, b,  0f,     neck,  nrm, 0f,  1f, ox, thin);
            SetDropVertex(o + 3, mid, a, b, -halfL,  halfW, nrm, 0f,  1f, ox, thin);
            o += 4;
            SetDropVertex(o,     mid, a, b,  0f,    -neck,  nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 1, mid, a, b,  halfL, -halfW, nrm, 0f, -1f, ox, thin);
            SetDropVertex(o + 2, mid, a, b,  halfL,  halfW, nrm, 0f,  1f, ox, thin);
            SetDropVertex(o + 3, mid, a, b,  0f,     neck,  nrm, 0f,  1f, ox, thin);
            lx = Math.Min(lx, mid.x); ly = Math.Min(ly, mid.y); lz = Math.Min(lz, mid.z);
            hx = Math.Max(hx, mid.x); hy = Math.Max(hy, mid.y); hz = Math.Max(hz, mid.z);
            drawn += 2;
            pieces++;
            joinedQ.Add(s0.Q);
            joinedQ.Add(s1.Q);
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

    private int puffsDrawnMax, puffsNow;

    private bool GamePuff(BloodDroplets.Drop d, Vector3 cam, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz, int drawn)
    {
        Vector3 p = d.P;
        var to = cam - p;
        float dist = to.magnitude;
        if (dist < 0.25f || dist > 30f || float.IsNaN(dist)) return false;
        float t = Math.Clamp(d.Age / Math.Max(d.Life, 0.05f), 0f, 1f);
        float half = Math.Clamp(d.Diameter * 0.55f, 0.012f, 0.05f) * (0.7f + 0.8f * (1f - (1f - t) * (1f - t)));
        float dens = 0.07f * MathF.Pow(1f - t, 1.3f);
        if (dens < 0.004f) return false;
        var nrm = to / dist;
        var a = Unit(Vector3.Cross(nrm, Vector3.up) + new Vector3(1e-4f, 0f, 0f));
        var b = Cross(nrm, a);
        float seed = d.Life * 97.13f + d.Source * 0.618f;
        float ox = 3.02f + 0.9f * (seed - MathF.Floor(seed));         // (its specks keep their places frame to frame)
        int o = drawn * 4;
        SetDropVertex(o,     p, a, b, -half, -half, nrm, -half, -half, ox, dens);
        SetDropVertex(o + 1, p, a, b,  half, -half, nrm,  half, -half, ox, dens);
        SetDropVertex(o + 2, p, a, b,  half,  half, nrm,  half,  half, ox, dens);
        SetDropVertex(o + 3, p, a, b, -half,  half, nrm, -half,  half, ox, dens);
        lx = Math.Min(lx, p.x - half); ly = Math.Min(ly, p.y - half); lz = Math.Min(lz, p.z - half);
        hx = Math.Max(hx, p.x + half); hy = Math.Max(hy, p.y + half); hz = Math.Max(hz, p.z + half);
        puffsNow++;
        return true;
    }

    // ---- (123) droplets: a fast drop not in a stream gets a tail tapering off behind it (a teardrop) ----
    private struct TailPt { public Vector3 P, A, B, N; public float HalfW, HalfL, Len, Ox, Thin; public int Q; }
    private readonly System.Collections.Generic.List<TailPt> tailPts = new();
    private readonly System.Collections.Generic.HashSet<int> joinedQ = new();
    private int tailsMax;

    private int AddTails(int drawn)
    {
        int made = 0;
        foreach (var t in tailPts)
        {
            if (drawn >= dropCap) break;
            if (joinedQ.Contains(t.Q)) continue;                 // in a stream: its pieces join it instead
            // from inside the bead's back (where it is still most of its width) out to a thin end
            float from = -t.HalfL * 0.55f, to = -(t.HalfL + t.Len);
            float w0 = t.HalfW * 0.78f, w1 = t.HalfW * 0.12f;
            // a little behind the bead's middle (the bead is drawn at its middle's depth: the same depth fought where they overlap)
            var pb = t.P - t.N * (t.HalfW * 0.6f);
            int o = drawn * 4;
            SetDropVertex(o,     pb, t.A, t.B, to,   -w1, t.N, 0f, -1f, t.Ox, t.Thin);
            SetDropVertex(o + 1, pb, t.A, t.B, from, -w0, t.N, 0f, -1f, t.Ox, t.Thin);
            SetDropVertex(o + 2, pb, t.A, t.B, from,  w0, t.N, 0f,  1f, t.Ox, t.Thin);
            SetDropVertex(o + 3, pb, t.A, t.B, to,    w1, t.N, 0f,  1f, t.Ox, t.Thin);
            drawn++;
            made++;
        }
        if (made > tailsMax) tailsMax = made;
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
        dropPos = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        dropNor = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        dropTan = new Il2CppStructArray<UnityEngine.Vector4>(cap * 4);
        dropUv = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        dropUv2 = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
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
                 : FluidDropsWanted ? $"flying droplets drawn as fluid, most at once {dropsDrawnMax} (stream pieces {streamPiecesMax}, of them wound drips pouring {streamFlowMax}; far drops drawn in part {dropsThinned}; droplets with tails {tailsMax}; the game's puffs where shots go in drawn as specks {puffsDrawnMax}; the game's drops waiting to land at most {heldMostSL}, left hanging and let go {heldFreedSL})"
                 : "flying droplets: game's look";
        dropsDrawnMax = streamPiecesMax = streamFlowMax = dropsThinned = tailsMax = puffsDrawnMax = heldMostSL = heldFreedSL = 0;
        return s;
    }
}
