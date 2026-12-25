using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (181) Snow one sinks into (owner: "maybe have actual snow physics on the map? ... Snow currently is just solid"; [Interaction] DeepSnow). The ski town's snow is two layers: its
/// surface ("Ground i,k" / "Slope i,k", which rays, blood and loose things meet) and hard ground under it ("Hard snow ..."), a few cm down where it is trodden, up to ~30 cm off the paths
/// (sanguine_snow.deep, written by the editor's Snow.WriteDeep: height and depth every 25 cm). The surface doesn't touch CARLs or the player (excludeLayers), so they go down in it: held back,
/// carried by it when they lie, and it is pressed in as deep as they really are (FlowCore.Snow.Tracks.cs; drawn by CarlFlowSnowDeep.cginc). Blasts blow craters into it, bullets pock it.
/// </summary>
internal sealed partial class FlowCore
{
    private float dpX0, dpZ0, dpStep;
    private int dpNx, dpNz;
    private static float[] dpTop, dpDeep;                        // (static: Press is)
    private static float dpX0s, dpZ0s, dpInv; private static int dpNxs, dpNzs;
    private static bool dpOn;                                    // bodies sink in it now
    private Texture2D dpTex;
    private IntPtr dpOf;                                         // the map it is set up for
    private string dpHow = "";
    private bool dpFailed;
    private readonly List<Collider> dpTops = new();
    private int dpTopsSL;

    // how far it is pressed in, kept here as well (12.5 cm a cell; the texture is on the graphics card): for what comes to lie in it
    private const float PrStep = 0.125f;
    private const int PrNx = (int)(SnW / PrStep), PrNz = (int)(SnD / PrStep);
    private static byte[] prGrid;
    private static void NotePress(in Stamp s)
    {
        if (prGrid == null) return;
        byte v = (byte)(Math.Clamp(s.Deep, 0f, 1f) * 255f);
        float r = Math.Max(Math.Min(s.W, s.L), PrStep * 0.5f);
        int x0 = Math.Max(0, (int)((s.P.x - r - SnX0) / PrStep)), x1 = Math.Min(PrNx - 1, (int)((s.P.x + r - SnX0) / PrStep)), z0 = Math.Max(0, (int)((s.P.z - r - SnZ0) / PrStep)), z1 = Math.Min(PrNz - 1, (int)((s.P.z + r - SnZ0) / PrStep));
        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { int i = z * PrNx + x; if (prGrid[i] < v) prGrid[i] = v; }
    }
    private static float PressedAt(float x, float z)
    {
        if (prGrid == null) return 0f;
        int i = (int)((x - SnX0) / PrStep), k = (int)((z - SnZ0) / PrStep);
        return i < 0 || k < 0 || i >= PrNx || k >= PrNz ? 0f : prGrid[k * PrNx + i] / 255f;
    }
    private static void FillPressed(int strip, int strips)
    {
        if (prGrid == null) return;
        int a = PrNz * strip / strips * PrNx, b = PrNz * (strip + 1) / strips * PrNx;
        for (int i = a; i < b; i++) if (prGrid[i] > 0) prGrid[i]--;
    }

    /// <summary>the snow's surface and its depth there (m); false off the map or where there is none</summary>
    private static bool SnowDepth(float x, float z, out float top, out float deep)
    {
        top = deep = 0f;
        if (!dpOn || dpTop == null) return false;
        float u = (x - dpX0s) * dpInv, v = (z - dpZ0s) * dpInv;
        if (!(u >= 0f) || !(v >= 0f) || u >= dpNxs - 1 || v >= dpNzs - 1) return false;
        int i = (int)u, k = (int)v; u -= i; v -= k;
        int a = k * dpNxs + i, c = a + dpNxs;
        deep = (dpDeep[a] * (1f - u) + dpDeep[a + 1] * u) * (1f - v) + (dpDeep[c] * (1f - u) + dpDeep[c + 1] * u) * v;
        if (deep < 0.004f) return false;
        top = (dpTop[a] * (1f - u) + dpTop[a + 1] * u) * (1f - v) + (dpTop[c] * (1f - u) + dpTop[c + 1] * u) * v;
        return true;
    }
    /// <summary>blood given down in the snow (off a wound pressed into it, off the hard ground's own contacts) belongs on its surface, which is drawn as deep as it is pressed</summary>
    private static void OntoSnow(ref Vector3 p)
    {
        if (dpOn && SnowDepth(p.x, p.z, out float top, out float deep) && p.y < top && p.y > top - deep - 0.08f) { p.y = top; dpRaised++; }
    }
    private static int dpRaised;
    /// <summary>how far under the snow's surface what comes to lie at p goes (it lies on the bottom of what is pressed in there)</summary>
    private static Vector3 SnowFloor(Vector3 p)
    {
        // (a ray meets the surface, or from down in a track the hard ground: what is drawn lies between them)
        if (dpOn && SnowDepth(p.x, p.z, out float top, out float deep) && p.y < top + 0.05f && p.y > top - deep - 0.05f) p.y = top - deep * PressedAt(p.x, p.z);
        return p;
    }

    // ------------------------------------------------------------------ set up
    private void SetupDeep(GameObject live)
    {
        DropDeep();
        dpOf = live.Pointer;
        try
        {
            var path = Path.Combine(OurMaps.FolderOf(OurMaps.Snow.BundleName), "sanguine_snow.deep");
            if (!File.Exists(path)) { dpHow = "solid (sanguine_snow.deep isn't beside the map: an older maps download)"; Plugin.L.LogInfo("Sanguine: the ski town's snow stays solid: sanguine_snow.deep isn't beside the map"); return; }
            var b = File.ReadAllBytes(path);
            dpNx = BitConverter.ToInt32(b, 0); dpNz = BitConverter.ToInt32(b, 4); dpX0 = BitConverter.ToSingle(b, 8); dpZ0 = BitConverter.ToSingle(b, 12); dpStep = BitConverter.ToSingle(b, 16);
            int n = dpNx * dpNz;
            if (dpNx < 2 || dpNz < 2 || n > 4000000 || b.Length < 20 + n * 8 || !(dpStep > 0.01f)) throw new Exception("sanguine_snow.deep can't be read");
            dpTop = new float[n]; dpDeep = new float[n];
            var px = new float[n * 2];
            Buffer.BlockCopy(b, 20, px, 0, n * 8);
            for (int i = 0; i < n; i++) { dpTop[i] = px[i * 2]; dpDeep[i] = px[i * 2 + 1]; }
            dpX0s = dpX0; dpZ0s = dpZ0; dpInv = 1f / dpStep; dpNxs = dpNx; dpNzs = dpNz;
            dpTex = new Texture2D(dpNx, dpNz, TextureFormat.RGFloat, false) { name = "Sanguine snow depth", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var hd = GCHandle.Alloc(px, GCHandleType.Pinned);
            try { dpTex.LoadRawTextureData(hd.AddrOfPinnedObject(), n * 8); dpTex.Apply(false); }
            finally { hd.Free(); }

            // the surface lets bodies and the player through
            int mask = 0;
            foreach (int l in new[] { BloodDroplets.BodyLayer, BloodDroplets.PlayerLayer }) if (l > 0 && l < 32) mask |= 1 << l;
            try { var cc = player != null && !player.WasCollected ? player.Controller : null; if (cc != null) mask |= 1 << cc.gameObject.layer; } catch { }
            var all = Object.FindObjectsByType(Il2CppType.Of<MeshCollider>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            int hard = 0;
            for (int i = 0; all != null && i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var c = new Collider(all[i].Pointer);
                string nm = c.name ?? "";
                if (nm.StartsWith("Hard snow")) hard++;
                else if ((nm.StartsWith("Ground ") || nm.StartsWith("Slope ")) && c.transform.IsChildOf(live.transform)) dpTops.Add(c);      // (183: a map put up anew: the old one's go this frame, and were counted too)
            }
            if (hard == 0 || dpTops.Count == 0 || mask == 0) { dpHow = $"solid (hard ground {hard}, surfaces {dpTops.Count}, layers 0x{mask:X})"; Plugin.L.LogWarning($"Sanguine: the ski town's snow stays solid: hard ground under it {hard}, surfaces {dpTops.Count}, layers 0x{mask:X}"); dpTops.Clear(); return; }
            foreach (var c in dpTops) c.excludeLayers = mask;
            foreach (var h in dpHeaps) h.Hi = 0f;
            prGrid = new byte[PrNx * PrNz];
            Shader.SetGlobalTexture(Id("_CFSnowDeep"), dpTex);
            // (a texel's middle lies on its place)
            Shader.SetGlobalVector(Id("_CFSnowDeepRect"), new UnityEngine.Vector4(dpX0 - 0.5f * dpStep, dpZ0 - 0.5f * dpStep, 1f / (dpNx * dpStep), 1f / (dpNz * dpStep)));
            Shader.SetGlobalFloat(Id("_CFSnowDeepK"), 1f);
            dpOn = true;
            float most = 0f; foreach (float d in dpDeep) most = Math.Max(most, d);
            dpHow = $"gives way ({dpTops.Count} pieces, up to {most * 100f:0} cm deep, lets layers 0x{mask:X} through)";
            Plugin.L.LogInfo($"Sanguine: the ski town's snow {dpHow}");
        }
        catch (Exception e) { DropDeep(); dpOf = live.Pointer; dpFailed = true; dpHow = "solid (failed)"; Plugin.L.LogWarning($"Sanguine: the ski town's snow stays solid: {e}"); }
    }
    private void DropDeep()
    {
        if (dpOn) try { Shader.SetGlobalFloat(Id("_CFSnowDeepK"), 0f); } catch { }
        dpOn = false; dpOf = IntPtr.Zero; dpHow = "";
        foreach (var c in dpTops) try { if (c != null && !c.WasCollected) c.excludeLayers = 0; } catch { }
        dpTops.Clear();
        try { if (dpTex != null) Object.Destroy(dpTex); } catch { }
        dpTex = null; dpTop = dpDeep = null; prGrid = null;
        try { Shader.SetGlobalFloat(Id("_CFHeapN"), 0f); } catch { }
        dpSlumps.Clear(); dpParts.Clear(); dpStill.Clear(); dpMarks.Clear(); dpPlayerHas = false;
    }

    // ------------------------------------------------------------------ each frame
    private sealed class PartInSnow { public Vector3 P; public float Deep, At, Seen; public bool In; }
    private readonly Dictionary<IntPtr, PartInSnow> dpParts = new();
    private static readonly List<Vector3> dpMarks = new();       // bullets into the ground (BulletMark)
    internal static void NoteSnowMark(UnityEngine.Vector3 at) { if (dpOn && dpMarks.Count < 48) dpMarks.Add(at); }
    private readonly Dictionary<IntPtr, float> dpStill = new(); private int dpAsleepSL;
    private float dpFlopAt;
    private int dpInSL, dpPlungesSL, dpCratersSL, dpPocksSL; private float dpDeepestSL, dpWadeSL;
    private float dpSoundAt;

    private void StepDeep(float dt, float now)
    {
        dpTopsSL = dpTops.Count;
        WadePlayer(dt, now);
        SinkBodies(dt, now);
        StepSnowHeaps(dt, now);
        // blasts: a crater, and what was in it goes up
        foreach (var at in snBlasts)
        {
            if (!SnowDepth(at.x, at.z, out float top, out float deep) || at.y > top + 1.6f || at.y < top - 0.6f) continue;
            float r = Math.Clamp(1.15f - 0.4f * Math.Max(0f, at.y - top), 0.45f, 1.15f), k = Math.Clamp(deep / 0.25f, 0.25f, 1f);
            dpCratersSL++;
            for (int i = 0; i < 5; i++) { float a = 6.28f * Rand(), q = i == 0 ? 0f : r * 0.35f; Press(new Vector3(at.x + MathF.Cos(a) * q, top, at.z + MathF.Sin(a) * q), a, r * (0.75f + 0.35f * Rand()), r * (0.75f + 0.35f * Rand()), i < 2 ? 1f : 0.85f); }
            for (int i = 0; i < 26; i++) { float a = 6.28f * Rand(), d = r * (1.0f + 0.9f * Rand()); Press(new Vector3(at.x + MathF.Cos(a) * d, top, at.z + MathF.Sin(a) * d), a, 0.03f + 0.05f * Rand(), 0.04f + 0.07f * Rand(), 0.35f + 0.4f * Rand()); }
            for (int i = 0; i < 34 * k; i++) { var d = RandomDir(); d.y = MathF.Abs(d.y) + 0.5f; FxBit(3, new Vector3(at.x, top + 0.1f, at.z) + d * (0.4f * r), d * (2.2f + 3.8f * Rand()), 0.9f + 1.1f * Rand(), 0.12f + 0.20f * Rand()); }
            for (int i = 0; i < 46 * k; i++) { var d = RandomDir(); d.y = MathF.Abs(d.y) * 1.4f + 0.6f; FxBit(2, new Vector3(at.x, top + 0.1f, at.z) + d * (0.4f * r), d * (3f + 4f * Rand()), 1.7f, 0.010f + 0.022f * Rand(), top); }
        }
        foreach (var at in dpMarks)
        {
            if (!SnowDepth(at.x, at.z, out float top, out float deep) || MathF.Abs(at.y - top) > 0.10f) continue;
            dpPocksSL++;
            Press(at, 6.28f * Rand(), 0.045f, 0.05f, Math.Clamp(0.08f / deep, 0.5f, 1f));
            for (int i = 0; i < 2; i++) FxBit(3, at + new Vector3(0f, 0.03f, 0f), RandomDir() * 0.7f + Vector3.up * (1.2f + Rand()), 0.4f + 0.3f * Rand(), 0.04f + 0.03f * Rand());
            for (int i = 0; i < 4; i++) FxBit(2, at + new Vector3(0f, 0.03f, 0f), RandomDir() * 0.9f + Vector3.up * (1.6f + 1.4f * Rand()), 0.9f, 0.004f + 0.006f * Rand(), top);
        }
        dpMarks.Clear();
    }

    // the player: down in it to the hard ground (the game's own walking does that); slower the deeper and the fresher it is, and a furrow behind him
    private Vector3 dpWas, dpFurrow; private bool dpPlayerHas; private float dpCrumbAt;
    private void WadePlayer(float dt, float now)
    {
        dsIn = 0f;
        if (player == null || player.WasCollected) { dpPlayerHas = false; return; }
        Vector3 p = player.transform.position;
        if (!SnowDepth(p.x, p.z, out float top, out float deep) || p.y > top - 0.02f || p.y < top - deep - 0.25f) { dpPlayerHas = false; return; }
        float s = Math.Min(top - p.y, deep);
        dsIn = s;
        if (dpPlayerHas && deep > 0.07f)
        {
            var d = new Vector3(p.x - dpWas.x, 0f, p.z - dpWas.z);
            float m = d.magnitude;
            if (m > 1e-4f && m < 0.5f)
            {
                // (where he has already been it is trodden)
                float loose = 1f - 0.75f * PressedAt(p.x + d.x / m * 0.2f, p.z + d.z / m * 0.2f), back = Math.Clamp((deep - 0.07f) / 0.22f, 0f, 1f) * 0.52f * loose;
                WadeSound(p, m, back / 0.52f, m / Math.Max(dt, 1e-3f));
                if (back > 0.01f) { try { var cc = player.Controller; if (cc != null && cc.enabled) { cc.Move(new UnityEngine.Vector3(-d.x * back, 0f, -d.z * back)); dpWadeSL += m; } } catch { } p = player.transform.position; }
                float vp = m / Math.Max(dt, 1e-3f);
                // (183, owner: "it could actually move/have some effects around it when you move through it") a heap of it goes before his legs, clods and powder come off that
                var w = d * (1f / m);
                if (vp > 0.5f) ShoveSnow(IntPtr.Zero, new Vector3(p.x, top, p.z) + w * 0.27f, w, Math.Min(0.15f, 0.34f * Math.Min(s, 0.45f)) * (0.35f + 0.65f * loose) * Math.Clamp(vp / 2f, 0.4f, 1f), 0.15f + 0.10f * Math.Min(s, 0.4f), 1.7f, now);
                if (vp > 0.8f && now > dpCrumbAt)
                {
                    dpCrumbAt = now + 0.045f;
                    float k = Math.Clamp(s / 0.30f, 0.25f, 1.4f) * (0.35f + 0.65f * loose) * Math.Clamp(vp / 3f, 0.4f, 1.6f);
                    var side = new Vector3(w.z, 0f, -w.x);
                    for (int j = 0; j < 1 + (int)(3.2f * k * Rand()); j++)
                    {
                        float q = 2f * Rand() - 1f;
                        FxBit(2, new Vector3(p.x, top + 0.03f + 0.05f * Rand(), p.z) + w * (0.16f + 0.20f * Rand()) + side * (q * 0.26f), w * (vp * (0.35f + 0.45f * Rand())) + side * (q * (0.5f + 0.7f * Rand())) + Vector3.up * (0.5f + 1.1f * k * Rand()), 0.9f, (0.004f + 0.013f * Rand() * Rand()) * (0.7f + 0.5f * k), top);
                    }
                    if (Rand() < 0.55f * k) FxBit(3, new Vector3(p.x, top + 0.04f, p.z) + w * 0.22f + side * ((Rand() - 0.5f) * 0.4f), w * (vp * 0.25f) + new Vector3((Rand() - 0.5f) * 0.5f, 0.25f + 0.35f * Rand(), (Rand() - 0.5f) * 0.5f), 0.45f + 0.45f * Rand(), 0.05f + 0.07f * k * Rand());
                    dpShovedSL++;
                }
            }
            if ((p - dpFurrow).sqrMagnitude > 0.012f) { if (deep > 0.12f && dpSlumps.Count < 160 && PressedAt(p.x, p.z) < 0.5f) Slump(p, dpFurrow, now); float yaw = MathF.Atan2(p.x - dpFurrow.x, p.z - dpFurrow.z); dpFurrow = p; Press(p, yaw, 0.17f, 0.20f, Math.Clamp(s / deep * 0.62f, 0f, 1f)); }
        }
        dpWas = p; dpPlayerHas = true;
    }

    // CARLs: what of them is under the surface is held back, and carried where they lie; the snow is pressed in to where they are
    private void SinkBodies(float dt, float now)
    {
        if (bodies.Count == 0 || !CameraPos(out Vector3 cam)) return;
        IntPtr own = OwnBody();
        if (dpParts.Count > 900) dpParts.Clear();
        const float Beat = 9.81f / 90f;
        for (int n = 0; n < bodies.Count; n++)
        {
            var b = bodies[n];
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var pel = b.Pelvis;
            if (pel == null || pel.WasCollected) continue;
            Vector3 c0 = pel.worldCenterOfMass;
            if ((c0 - cam).sqrMagnitude > 42f * 42f || !SnowDepth(c0.x, c0.z, out float top0, out float deep0) || c0.y > top0 + 2.2f || c0.y < top0 - 1f) continue;
            bool lies = c0.y < top0 + 0.45f, held = IsHeldNow(b);
            var ps = b.Parts;
            // (carried by us he would never come to rest for the physics: a dead one that has hardly moved for a second and a half is put to sleep where he lies, till something meets him)
            bool still = lies && !held && b.Dead; int awake = 0;
            for (int i = 0; ps != null && i < ps.Count; i++)
            {
                var z = ps[i];
                var rb = z?.Body;
                if (rb == null || !rb.detectCollisions || rb.IsSleeping()) continue;
                awake++;
                if (still && ((Vector3)rb.linearVelocity).sqrMagnitude > 0.13f * 0.13f) still = false;
                Vector3 c = rb.worldCenterOfMass;
                if (!SnowDepth(c.x, c.z, out float top, out float deep) || c.y > top + 0.40f) continue;
                var region = RegionOf(z);
                bool trunk = region is BodyRegion.Chest or BodyRegion.Pelvis, foot = region == BodyRegion.Foot, end = foot || region == BodyRegion.Hand, head = region == BodyRegion.Head;
                float r = trunk ? 0.12f : head ? 0.095f : foot ? 0.05f : end ? 0.04f : 0.06f;
                // a limb goes down with whichever of its ends is lower
                Vector3 up = rb.transform.up, low = c;
                if (!trunk && !head && !end) { float half = 0.15f * MathF.Sign(up.y); low = c - up * half; if (!SnowDepth(low.x, low.z, out float tl, out float dl)) low = c; else { top = tl; deep = dl; } }
                float s = Math.Min(top - (low.y - r), deep);
                if (s < 0.008f) { if (dpParts.TryGetValue(rb.Pointer, out var o)) o.In = false; continue; }
                dpInSL++; dpDeepestSL = Math.Max(dpDeepestSL, s);
                Vector3 v = rb.linearVelocity;
                if (!dpParts.TryGetValue(rb.Pointer, out var q)) dpParts[rb.Pointer] = q = new PartInSnow { P = low + new Vector3(9f, 0f, 0f) };
                float had = PressedAt(low.x, low.z) * deep, fresh = Math.Clamp((s - had) / 0.04f, 0f, 1f);        // (snow that is packed already carries more, and there is nothing left to push aside)
                if (deep > 0.06f && !held)
                {
                    var dv = new Vector3(0f, 0f, 0f);
                    float within = Math.Clamp(s / Math.Max(0.10f, deep), 0f, 1f);
                    // pushing through it
                    float drag = (lies ? 3.2f : 0.6f) * within * (0.35f + 0.65f * fresh) * dt;
                    dv.x = -v.x * Math.Min(drag, 0.5f); dv.z = -v.z * Math.Min(drag, 0.5f);
                    // falling into it: it gives, and holds: a man lying comes to rest about two thirds down in it, not on the ground under it
                    if (v.y < 0f && (lies || !foot))
                    {
                        float carry = trunk || head ? 1.35f : 1.0f, hold = 9.81f * carry * Math.Clamp(s / Math.Min(0.62f * deep, 0.27f), 0f, 1.6f) * (lies ? 1f : 0.35f) + 9f * within * MathF.Abs(v.y) * (lies ? 1f : 0.3f);
                        dv.y = Math.Min(hold * dt, -v.y + 0.5f * Beat);
                    }
                    if (dv.x != 0f || dv.y != 0f || dv.z != 0f) rb.AddForce(dv, ForceMode.VelocityChange);
                }
                // coming down into it hard: a burst of powder
                float fast = v.magnitude;
                if (!q.In && now - q.Seen > 0.4f && v.y < -1.6f && deep > 0.03f)
                {
                    float k = Math.Clamp(-v.y / 6f, 0.2f, 1.5f) * (trunk ? 1f : 0.45f) * Math.Clamp(deep / 0.18f, 0.35f, 1f);
                    dpPlungesSL++;
                    if (!trunk && Settings.SnowSounds.Value > 0f && now >= dpFlopAt) { dpFlopAt = now + 0.15f; HazSound(HazardSound.SnowWade + rng.Next(HazardSound.SnowWades), c, Math.Min(1f, Settings.SnowSounds.Value * 0.16f), 12f, 1.02f + 0.12f * Rand()); }
                    for (int j = 0; j < 7 * k; j++) FxBit(3, low + RandomDir() * 0.1f, new Vector3((Rand() - 0.5f) * 3f * k, 0.6f + 1.4f * k * Rand(), (Rand() - 0.5f) * 3f * k), 0.6f + 0.6f * Rand(), 0.07f + 0.08f * k * Rand());
                    for (int j = 0; j < 12 * k; j++) FxBit(2, low + RandomDir() * 0.1f, new Vector3((Rand() - 0.5f) * 3.4f * k, 1.2f + 2.2f * k * Rand(), (Rand() - 0.5f) * 3.4f * k), 1.3f, 0.005f + 0.012f * Rand(), top);
                    if (trunk && now > dpSoundAt) { dpSoundAt = now + 0.35f; HazSound(HazardSound.SnowBurst, low, Math.Clamp(0.10f + 0.16f * k, 0.1f, 0.35f), 16f, 1.1f + 0.2f * Rand()); }
                }
                else if (fast > 1.6f && fresh > 0.3f && deep > 0.08f && Rand() < 14f * dt)
                    FxBit(2, new Vector3(low.x, top, low.z), new Vector3(v.x * 0.4f, 0.7f + 0.9f * Rand(), v.z * 0.4f) + RandomDir() * 0.4f, 0.8f, 0.004f + 0.009f * Rand(), top);
                // (183) .. and what goes along through it shoves it up before it
                float flat2 = v.x * v.x + v.z * v.z;
                if (flat2 > 0.7f && s > 0.05f && deep > 0.08f && fresh > 0.15f)
                {
                    float vp = MathF.Sqrt(flat2); var w0 = new Vector3(v.x / vp, 0f, v.z / vp);
                    ShoveSnow(rb.Pointer, new Vector3(low.x, top, low.z) + w0 * (r + 0.10f), w0, Math.Min(trunk ? 0.17f : 0.09f, 0.42f * s) * Math.Clamp(vp / 2f, 0.4f, 1f), trunk ? 0.22f : 0.12f, trunk ? 1.5f : 1.1f, now);
                }
                q.In = true; q.Seen = now;
                if ((q.P - low).sqrMagnitude < 0.0009f && s - q.Deep < 0.012f) continue;
                q.P = low; q.Deep = s;
                float deepK = Math.Clamp(s / deep, 0f, 1f), w = trunk ? 0.17f : head ? 0.105f : end ? 0.055f : 0.075f, l = trunk ? 0.21f : head ? 0.115f : foot ? 0.14f : end ? 0.08f : 0.13f;
                Vector3 way = foot ? (Vector3)rb.transform.forward : up;
                float yawP = way.x * way.x + way.z * way.z > 0.04f ? MathF.Atan2(way.x, way.z) : 0f;
                if (foot && deep < 0.10f) Press(low, yawP, 0.060f, 0.14f, Math.Max(deepK, 0.75f), StampSole, 0f, i % 2 == 0 ? 1f : -1f);
                else { Press(low, yawP, w * 1.12f, l * 1.1f, deepK); if (!trunk && !head && !end && lies) Press(c, yawP, w * 1.1f, 0.17f, Math.Clamp((top - (c.y - r)) / deep, 0f, 1f)); }
            }
            if (!still || awake == 0) dpStill.Remove(b.Pointer);
            else if (!dpStill.TryGetValue(b.Pointer, out float since) || now < since) dpStill[b.Pointer] = now;
            else if (now - since > 1.5f)
            {
                dpStill.Remove(b.Pointer); dpAsleepSL++;
                for (int i = 0; i < ps.Count; i++) { var rb = ps[i]?.Body; if (rb != null && !rb.isKinematic) rb.Sleep(); }
            }
        }
    }

    // ------------------------------------------------------------------ (183) it moves
    // heaps shoved up before legs and bodies: drawn by the map's own snow (MapSnow.shader _CFHeap0-5), nothing else knows of them. They grow as one goes and slump once one stops
    private sealed class SnowHeap { public IntPtr Of; public Vector3 P, W; public float Hi, To, R, Long, At; }
    private readonly SnowHeap[] dpHeaps = { new(), new(), new(), new(), new(), new() };
    private bool dpHeapsOn; private int dpHeapsSL, dpShovedSL, dpSlumpsSL;
    private static readonly string[] HeapA = { "_CFHeap0", "_CFHeap1", "_CFHeap2", "_CFHeap3", "_CFHeap4", "_CFHeap5" }, HeapB = { "_CFHeapW0", "_CFHeapW1", "_CFHeapW2", "_CFHeapW3", "_CFHeapW4", "_CFHeapW5" };
    private void ShoveSnow(IntPtr of, Vector3 at, Vector3 way, float high, float r, float across, float now)
    {
        SnowHeap h = null;
        foreach (var q in dpHeaps) if (q.Hi > 0f && q.Of == of) { h = q; break; }
        if (h != null && (h.P - at).sqrMagnitude > 0.36f) h.Hi = 0.004f;
        if (h == null)
        {
            // (the player's own is the first; else the lowest one gives way)
            if (of == IntPtr.Zero) h = dpHeaps[0];
            else { for (int i = 1; i < dpHeaps.Length; i++) if (h == null || dpHeaps[i].Hi < h.Hi) h = dpHeaps[i]; if (h.Hi > high) return; }
            h.Of = of; h.Hi = 0.004f; h.W = way;
        }
        h.P = at; h.W = Unit(h.W * 0.8f + way * 0.2f); h.To = high; h.R = r; h.Long = across; h.At = now;
    }
    private void StepSnowHeaps(float dt, float now)
    {
        int n = 0;
        for (int i = 0; i < dpHeaps.Length; i++)
        {
            var h = dpHeaps[i];
            if (h.Hi <= 0f) continue;
            if (now - h.At > 0.12f)
            {
                // left lying: it slumps, wider and lower, and a few crumbs run off it
                h.Hi *= MathF.Exp(-1.6f * dt); h.R += 0.03f * dt;
                if (h.Hi > 0.03f && Rand() < 9f * dt) FxBit(2, h.P + h.W * (0.1f * Rand()) + new Vector3(0f, h.Hi, 0f), h.W * (0.3f + 0.4f * Rand()) + RandomDir() * 0.2f, 0.7f, 0.004f + 0.007f * Rand(), h.P.y);
                if (h.Hi < 0.003f || now < h.At) h.Hi = 0f;
            }
            else h.Hi += (h.To - h.Hi) * Math.Min(1f, 5f * dt);
            Shader.SetGlobalVector(Id(HeapA[i]), new UnityEngine.Vector4(h.P.x, h.P.z, h.Hi, h.R));
            Shader.SetGlobalVector(Id(HeapB[i]), new UnityEngine.Vector4(h.W.x, h.W.z, h.Long, 0f));
            if (h.Hi > 0f) n++;
        }
        dpHeapsSL = Math.Max(dpHeapsSL, n);
        if (n > 0 != dpHeapsOn) { dpHeapsOn = n > 0; Shader.SetGlobalFloat(Id("_CFHeapN"), n); }
        for (int i = dpSlumps.Count - 1; i >= 0; i--)
        {
            var q = dpSlumps[i];
            if (now < q.At && now > q.At - 9f) continue;
            dpSlumps.RemoveAt(i); dpSlumpsSL++;
            Press(q.P, q.Yaw, q.R, q.R * 1.5f, q.K);
            if (!SnowDepth(q.P.x, q.P.z, out float top, out _)) continue;
            for (int k = 0; k < 3; k++) FxBit(2, new Vector3(q.P.x, top + 0.01f, q.P.z) + RandomDir() * 0.04f, q.In * (0.4f + 0.5f * Rand()) + Vector3.up * (0.1f + 0.3f * Rand()), 0.6f, 0.005f + 0.011f * Rand(), top - 0.06f);
        }
    }
    // the sides of the furrow one leaves give way a moment later: bites out of its edge, with crumbs running in
    private readonly List<(Vector3 P, Vector3 In, float Yaw, float R, float K, float At)> dpSlumps = new();
    private void Slump(Vector3 p, Vector3 was, float now)
    {
        if (Rand() > 0.5f) return;
        var w = new Vector3(p.x - was.x, 0f, p.z - was.z); float m = w.magnitude; if (m < 0.01f || m > 1f) return;
        w *= 1f / m; var side = new Vector3(w.z, 0f, -w.x) * (Rand() < 0.5f ? 1f : -1f);
        dpSlumps.Add((p + side * (0.19f + 0.05f * Rand()) + w * (0.1f * (Rand() - 0.5f)), side * -1f, MathF.Atan2(w.x, w.z), 0.045f + 0.045f * Rand(), 0.22f + 0.25f * Rand(), now + 0.35f + 1.8f * Rand() * Rand()));
    }

    private string DeepStatus()
    {
        string s = dpHow == "" ? "snow: not on that map" : !dpOn ? $"snow {dpHow}" : $"snow {dpHow}: parts in it {dpInSL} (deepest {dpDeepestSL * 100f:0} cm), plunged into {dpPlungesSL}, came to rest in it {dpAsleepSL}, craters {dpCratersSL}, bullet holes {dpPocksSL}, you waded {dpWadeSL:0} m (shoved up before you {dpShovedSL}x, slid back in {dpSlumpsSL}), heaps before what moves at most {dpHeapsSL}, blood lifted onto it {dpRaised}, {ModelInSnowStatus()}";
        dpShovedSL = dpSlumpsSL = dpHeapsSL = 0;
        dpInSL = dpAsleepSL = dpPlungesSL = dpCratersSL = dpPocksSL = dpRaised = 0; dpDeepestSL = dpWadeSL = 0f;
        return s;
    }
}