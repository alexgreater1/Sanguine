using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (104) What comes off charred skin (owner: "there could be effects coming off of him at that point"). Each burn sheet keeps up to 40
/// places on it burnt black (FleshOpen.BurnHotP). Off those: smoke curling up (dark and thick while it burns, thinning over a minute or
/// two after the fire is out), sparks rising while it is still hot (the game's OnFire / flameNow, or the burn still growing; cooling over
/// ~20 s), and flakes of ash lifting off, drifting and settling on the floor. One mesh of camera-facing quads, shader Hidden/CarlFlow/Smoke
/// (CarlFlowSmoke.shader, queue 3001): uv = corner (-1..1), uv2.x = kind (0 smoke, 1 spark, 2 ash) + 0.9 x its seed, uv2.y = how much
/// of it shows. Setting [Interaction] BurnSmoke (menu "Smoke off burns").
/// </summary>
internal sealed partial class FlowCore
{
    private struct BurnBit { public Vector3 P, V; public float Born, Life, Size, Seed, FloorY; public byte Kind; public bool Cold; }
    private BurnBit[] bits = new BurnBit[256];
    private int bitN;
    private const int BitsMost = 1200;
    private Material smokeMat;
    private GameObject fxGo; private MeshRenderer fxMr; private Mesh fxMesh;
    private bool fxShown;
    private int fxCap, fxInMesh;
    private Il2CppStructArray<UnityEngine.Vector3> fxPosIl, fxNorIl;
    private Il2CppStructArray<UnityEngine.Vector2> fxUvIl, fxUv2Il;
    private Vector3[] fPos, fNor; private Vector2[] fUv, fUv2;
    private float[] fxKey; private int[] fxOrder;
    private int smokeMadeSinceLog, sparksMadeSinceLog, ashMadeSinceLog, bitsMostSinceLog, fxSmokingSinceLog;
    private bool fxBroken;
    private static float BurnFxK => Math.Clamp(Settings.Gore(Settings.BurnSmoke), 0f, 3f);

    private void UpdateBurnFx(float dt, float now)
    {
        if (fxBroken) return;
        try
        {
            if (smokeMat == null) { if (bitN > 0 || fxShown) ClearBurnFx(); return; }
            // (127: steam off boiling blood goes through here too, so it runs while there is any of it, burns or not)
            bool burnsOn = BurnFxK > 0f && BurnK > 0f;
            if (!burnsOn && bitN == 0) { if (fxShown) ClearBurnFx(); return; }
            dt = Math.Clamp(dt, 0f, 0.05f);
            if (dt > 0f) { if (burnsOn) EmitBurnFx(dt, now); StepBits(dt, now); }
            DrawBurnFx(now);
        }
        catch (Exception e)
        {
            fxBroken = true;
            Plugin.L.LogWarning($"Sanguine: smoke off burns switched off: {e}");
            ClearBurnFx();
        }
    }

    private void ClearBurnFx()
    {
        bitN = 0;
        if (fxShown && fxGo != null) fxGo.SetActive(false);
        fxShown = false;
    }

    private void EmitBurnFx(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) return;
        float k = BurnFxK;
        int smoking = 0;
        foreach (var o in burns)
        {
            var r = o.Rim; var f = o.Made;
            if (r == null || r.Go == null || !r.Go.activeSelf || f?.BurnHotP == null || f.BurnHotP.Length == 0) continue;
            float since = now - o.FireAt;
            if (since > 150f) continue;
            var tr = r.Go.transform;
            Vector3 at = (Vector3)tr.position;
            if ((at - cam).sqrMagnitude > 30f * 30f) continue;
            smoking++;
            float many = Math.Min(1f, f.BurnHotP.Length / 8f);
            float smokeK = MathF.Exp(-since / 45f), heat = o.Heat, ashK = MathF.Exp(-since / 30f);
            o.FxSmoke += dt * 9f * k * smokeK * many;
            o.FxSpark += dt * 16f * k * heat * heat * many;
            o.FxAsh += dt * 3.5f * k * ashK * many;
            // (the floor under him, for the ash to settle on: once a second)
            if (now - o.FloorAt > 1f)
            {
                o.FloorAt = now;
                o.FloorY = Physics.Raycast(new UnityEngine.Vector3(at.x, at.y + 0.3f, at.z), UnityEngine.Vector3.down, out RaycastHit hit, 4f, SurfacesMask(), QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f
                    ? ((Vector3)hit.point).y : float.NegativeInfinity;
            }
            while (o.FxSmoke >= 1f) { o.FxSmoke -= 1f; Spawn(o, tr, f, 0, now); }
            while (o.FxSpark >= 1f) { o.FxSpark -= 1f; Spawn(o, tr, f, 1, now); }
            while (o.FxAsh >= 1f) { o.FxAsh -= 1f; Spawn(o, tr, f, 2, now); }
        }
        fxSmokingSinceLog = Math.Max(fxSmokingSinceLog, smoking);
    }

    private void Spawn(OpenWound o, Transform tr, FleshOpen f, byte kind, float now)
    {
        if (bitN >= BitsMost) return;
        int j = Math.Min((int)(Rand() * f.BurnHotP.Length), f.BurnHotP.Length - 1);
        // (sparks off the blackest of it)
        if (kind == 1) { int j2 = Math.Min((int)(Rand() * f.BurnHotP.Length), f.BurnHotP.Length - 1); if (f.BurnHotS[j2] > f.BurnHotS[j]) j = j2; }
        Vector3 p = (Vector3)tr.TransformPoint((UnityEngine.Vector3)f.BurnHotP[j]), n = ((Vector3)tr.TransformDirection((UnityEngine.Vector3)f.BurnHotN[j])).normalized;
        if (!float.IsFinite(p.x) || !float.IsFinite(n.x)) return;
        Vector3 J() => new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * 2f;
        var b = new BurnBit { P = p + n * 0.006f, Born = now, Seed = Rand(), Kind = kind, FloorY = o.FloorY };
        switch (kind)
        {
            case 0:
                b.V = n * 0.12f + new Vector3(0f, 0.22f, 0f) + J() * 0.06f; b.Life = 2.6f + 2.2f * Rand(); b.Size = 0.025f + 0.025f * Rand();
                smokeMadeSinceLog++; break;
            case 1:
                b.V = n * (0.25f + 0.3f * Rand()) + new Vector3(0f, 0.7f + 1.1f * Rand(), 0f) + J() * 0.35f; b.Life = 0.5f + 0.9f * Rand(); b.Size = 0.0022f + 0.0022f * Rand();
                sparksMadeSinceLog++; break;
            default:
                b.V = n * 0.18f + new Vector3(0f, 0.25f + 0.45f * Rand(), 0f) + J() * 0.12f; b.Life = 5f + 5f * Rand(); b.Size = 0.0025f + 0.0045f * Rand();
                ashMadeSinceLog++; break;
        }
        if (bitN >= bits.Length) Array.Resize(ref bits, Math.Min(bits.Length * 2, BitsMost));
        bits[bitN++] = b;
        bitsMostSinceLog = Math.Max(bitsMostSinceLog, bitN);
    }

    // (133) any bit at all (the gas station's hazards: gas jets as steam, sparks off burning things): kind 0 smoke, 1 spark, 2 ash, 3 steam
    private bool FxBit(byte kind, Vector3 p, Vector3 v, float life, float size, float floorY = float.NegativeInfinity)
    {
        if (fxBroken || smokeMat == null || bitN >= BitsMost || !float.IsFinite(p.x) || !float.IsFinite(v.x)) return false;
        var b = new BurnBit { P = p, V = v, Born = Time.time, Seed = Rand(), Kind = kind, FloorY = floorY, Size = size, Life = life };
        if (bitN >= bits.Length) Array.Resize(ref bits, Math.Min(bits.Length * 2, BitsMost));
        bits[bitN++] = b;
        return true;
    }

    // (127) a puff of steam off boiling blood (FlowCore.FireBlood.cs): kind 3, white, quick
    private bool SteamPuff(Vector3 p, float size)
    {
        if (fxBroken || smokeMat == null || bitN >= BitsMost) return false;
        var b = new BurnBit { P = p, Born = Time.time, Seed = Rand(), Kind = 3, FloorY = float.NegativeInfinity, Size = size,
                              V = new Vector3((Rand() - 0.5f) * 0.12f, 0.35f + 0.35f * Rand(), (Rand() - 0.5f) * 0.12f), Life = 1.1f + 1.1f * Rand() };
        if (bitN >= bits.Length) Array.Resize(ref bits, Math.Min(bits.Length * 2, BitsMost));
        bits[bitN++] = b;
        return true;
    }

    private void StepBits(float dt, float now)
    {
        int w = 0;
        for (int i = 0; i < bitN; i++)
        {
            var b = bits[i];
            float age = now - b.Born;
            if (age >= b.Life || !float.IsFinite(b.P.x)) continue;
            Vector3 v = b.V;
            switch (b.Kind)
            {
                case 0:      // smoke: rises, slows, curls
                    v += (new Vector3(0f, 0.45f, 0f) - v * 0.9f) * dt;
                    v += new Vector3(MathF.Sin(now * 1.3f + b.Seed * 20f), 0f, MathF.Cos(now * 1.1f + b.Seed * 31f)) * (0.10f * dt);
                    break;
                case 3:      // (127) steam: rises fast, spreads, gone in a second or two
                    // (172: nitrogen's fog is heavy: it sinks and spreads)
                    v += (new Vector3(0f, b.Cold ? -0.55f : 0.8f, 0f) - v * (b.Cold ? 2.2f : 1.4f)) * dt;
                    v += new Vector3(MathF.Sin(now * 2.3f + b.Seed * 20f), 0f, MathF.Cos(now * 1.9f + b.Seed * 31f)) * (0.25f * dt);
                    break;
                case 1:      // a spark: rises fast, wanders, slows
                    v += (new Vector3(0f, 0.6f, 0f) - v * 1.3f) * dt;
                    v += new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f) * (2.4f * dt);
                    break;
                default:     // ash: lifted at first, then falls slowly, fluttering
                    if (b.P.y <= b.FloorY + 0.002f) { v = default; break; }
                    v += new Vector3(0f, -1.1f, 0f) * dt - v * (2.0f * dt);
                    v += new Vector3(MathF.Sin(now * 3.1f + b.Seed * 40f), 0f, MathF.Cos(now * 2.7f + b.Seed * 17f)) * (0.6f * dt);
                    break;
            }
            b.V = v;
            b.P += v * dt;
            if (b.Kind == 2 && b.P.y < b.FloorY + 0.002f) { b.P.y = b.FloorY + 0.002f; b.V = default; }
            bits[w++] = b;
        }
        bitN = w;
    }

    private void DrawBurnFx(float now)
    {
        if (bitN == 0 || !CameraPos(out Vector3 cam) || !EnsureFxMesh(bitN)) { if (fxShown && fxGo != null) fxGo.SetActive(false); fxShown = false; return; }
        // (back to front: the smoke is see-through)
        int n = Math.Min(bitN, fxCap);
        if (fxKey == null || fxKey.Length < n) { fxKey = new float[fxCap]; fxOrder = new int[fxCap]; }
        for (int i = 0; i < n; i++) { fxKey[i] = -(bits[i].P - cam).sqrMagnitude; fxOrder[i] = i; }
        Array.Sort(fxKey, fxOrder, 0, n);
        float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue, hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
        int drawn = 0;
        for (int s = 0; s < n; s++)
        {
            var b = bits[fxOrder[s]];
            float t = Math.Clamp((now - b.Born) / b.Life, 0f, 1f);
            var toCam = cam - b.P;
            float dist = toCam.magnitude;
            if (dist < 0.08f || !float.IsFinite(dist)) continue;
            var nrm = toCam / dist;
            float half, along = 0f, show;
            Vector3 a;
            switch (b.Kind)
            {
                case 0:
                    half = b.Size * (1f + 5f * MathF.Pow(t, 0.7f));
                    show = Math.Min(1f, t * 8f) * MathF.Pow(1f - t, 1.5f);
                    float turn = b.Seed * 6.283f + t * (b.Seed - 0.5f) * 2f;
                    a = Unit(Cross(nrm, new Vector3(MathF.Cos(turn), MathF.Sin(turn), 0.3f)) + new Vector3(1e-4f, 0f, 0f));
                    break;
                case 3:
                    half = b.Size * (1f + 3.5f * MathF.Pow(t, 0.6f));
                    show = Math.Min(1f, t * 10f) * (1f - t) * (1f - t);
                    float turn3 = b.Seed * 6.283f + t * (b.Seed - 0.5f) * 3f;
                    a = Unit(Cross(nrm, new Vector3(MathF.Cos(turn3), MathF.Sin(turn3), 0.3f)) + new Vector3(1e-4f, 0f, 0f));
                    break;
                case 1:
                    half = Math.Max(b.Size, dist * 0.0006f);
                    // (stretched along its way across the screen: a streak)
                    Vector3 vs = b.V - nrm * Dot(b.V, nrm);
                    float sp = vs.magnitude;
                    a = sp > 1e-3f ? vs / sp : Unit(Cross(nrm, new Vector3(0f, 1f, 0f)) + new Vector3(1e-4f, 0f, 0f));
                    along = Math.Min(sp * 0.018f, 0.03f);
                    show = (1f - t) * (0.6f + 0.4f * MathF.Sin(now * 37f + b.Seed * 50f)) * (b.Size / Math.Max(half, 1e-5f));
                    break;
                default:
                    half = Math.Max(b.Size, dist * 0.0004f);
                    show = Math.Min(1f, (1f - t) * 4f) * Math.Min(1f, t * 10f + 0.2f);
                    float spin = b.Seed * 6.283f + now * (1f + 3f * b.Seed);
                    a = Unit(Cross(nrm, new Vector3(MathF.Cos(spin), MathF.Sin(spin), 0.2f)) + new Vector3(1e-4f, 0f, 0f));
                    break;
            }
            if (show <= 0.004f) continue;
            var bb = Cross(nrm, a);
            float hl = half + along, kind = b.Kind + 0.9f * b.Seed;
            int o = drawn * 4;
            FxVertex(o, b.P, a, bb, -hl, -half, nrm, -1f, -1f, kind, show);
            FxVertex(o + 1, b.P, a, bb, hl, -half, nrm, 1f, -1f, kind, show);
            FxVertex(o + 2, b.P, a, bb, hl, half, nrm, 1f, 1f, kind, show);
            FxVertex(o + 3, b.P, a, bb, -hl, half, nrm, -1f, 1f, kind, show);
            drawn++;
            float m = hl + 0.01f;
            lx = Math.Min(lx, b.P.x - m); ly = Math.Min(ly, b.P.y - m); lz = Math.Min(lz, b.P.z - m);
            hx = Math.Max(hx, b.P.x + m); hy = Math.Max(hy, b.P.y + m); hz = Math.Max(hz, b.P.z + m);
        }
        if (drawn == 0) { if (fxShown) fxGo.SetActive(false); fxShown = false; return; }
        var corner = new Vector3(lx, ly, lz);
        int used = Math.Max(drawn, Math.Min(fxInMesh, fxCap));
        for (int q = drawn * 4; q < used * 4; q++) { fPos[q] = corner; fUv2[q] = default; }
        CopyIn(fPos, fxPosIl, used * 4);
        CopyIn(fNor, fxNorIl, used * 4);
        CopyIn(fUv, fxUvIl, used * 4);
        CopyIn(fUv2, fxUv2Il, used * 4);
        fxInMesh = drawn;
        fxMesh.vertices = fxPosIl;
        fxMesh.normals = fxNorIl;
        fxMesh.uv = fxUvIl;
        fxMesh.uv2 = fxUv2Il;
        fxMesh.bounds = new Bounds(new UnityEngine.Vector3((lx + hx) * 0.5f, (ly + hy) * 0.5f, (lz + hz) * 0.5f), new UnityEngine.Vector3(hx - lx + 0.1f, hy - ly + 0.1f, hz - lz + 0.1f));
        if (!fxShown) { fxGo.SetActive(true); fxShown = true; }
    }

    private void FxVertex(int i, Vector3 p, Vector3 a, Vector3 b, float along, float across, Vector3 nrm, float u, float v, float kind, float show)
    {
        fPos[i] = new Vector3(p.x + a.x * along + b.x * across, p.y + a.y * along + b.y * across, p.z + a.z * along + b.z * across);
        fNor[i] = nrm;
        fUv[i] = new Vector2(u, v);
        fUv2[i] = new Vector2(kind, show);
    }

    private bool EnsureFxMesh(int n)
    {
        if (smokeMat == null || root == null) return false;
        if (fxGo == null)
        {
            fxGo = new GameObject("CarlFlowBurnSmoke");
            fxGo.transform.SetParent(root.transform, false);
            if (drawLayer >= 0) fxGo.layer = drawLayer;
            fxGo.transform.position = UnityEngine.Vector3.zero;
            fxGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(fxGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            fxMr = new MeshRenderer(fxGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            fxMr.sharedMaterial = smokeMat;
            fxMr.shadowCastingMode = ShadowCastingMode.Off;
            fxMr.receiveShadows = false;
            fxMr.lightProbeUsage = LightProbeUsage.BlendProbes;
            fxMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            fxMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            fxMesh.MarkDynamic();
            mf.sharedMesh = fxMesh;
            fxGo.SetActive(false);
            fxShown = false;
        }
        if (n <= fxCap || fxCap >= 2048) return true;
        int cap = 128;
        while (cap < n && cap < 2048) cap *= 2;
        fxCap = cap;
        fxInMesh = 0;
        fxPosIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        fxNorIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        fxUvIl = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        fxUv2Il = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        fPos = new Vector3[cap * 4]; fNor = new Vector3[cap * 4]; fUv = new Vector2[cap * 4]; fUv2 = new Vector2[cap * 4];
        fxKey = new float[cap]; fxOrder = new int[cap];
        RawArraysOk(fxPosIl);
        var tri = new int[cap * 6];
        for (int q = 0; q < cap; q++)
        {
            int v = q * 4, t = q * 6;
            tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2;
            tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
        }
        fxMesh.Clear();
        fxMesh.vertices = fxPosIl;
        fxMesh.normals = fxNorIl;
        fxMesh.uv = fxUvIl;
        fxMesh.uv2 = fxUv2Il;
        fxMesh.triangles = tri;
        return true;
    }

    private string BurnFxStatus()
    {
        string s = fxBroken ? "smoke off burns OFF (failed)" : smokeMat == null ? "smoke off burns: no shader" : BurnFxK <= 0f ? "smoke off burns off" :
            $"off charred skin: smoke puffs {smokeMadeSinceLog}, sparks {sparksMadeSinceLog}, ash flakes {ashMadeSinceLog} (most in the air {bitsMostSinceLog}, parts smoking {fxSmokingSinceLog})";
        smokeMadeSinceLog = sparksMadeSinceLog = ashMadeSinceLog = bitsMostSinceLog = fxSmokingSinceLog = 0;
        return s;
    }
}
