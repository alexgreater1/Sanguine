using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Rinsing blood away (0.6.4). Holding RinseKey sprays water where the player looks: drops on their
/// own arcs (drawn with the blood's, FlowCore.Drops.cs) that land as water.
///
/// Water is a liquid of its own, on top of the blood: its own depth and flow (sim passes 18 and 19,
/// same atlas layout as the blood's), drawn over it by the surface shader. It takes up the blood under
/// it, wet and dried, and what it took up only tints it and is never put back: whatever it covers
/// dries clean. (The first version kept it as a share of the blood's own depth, so it dried INTO blood
/// and followed Thickness, Drying speed, opacity and the rest.) None of the blood's settings touch it.
/// Its textures (~34 bytes a cell) are made at the first spray, dropped a minute after it has all
/// dried, and only the patches with water on or beside them run its passes.
///
/// Where the jet hits a floor it also pushes what lies there along (a pusher), wipes footprints and
/// washes bits of flesh away. Luminol still finds the blood (the trace stays).
/// </summary>
internal sealed partial class FlowCore
{
    private struct WaterDrop { public Vector3 P, V; public float Age, Size, Ml; public bool Slowed, Fuel, Acid; }   // (133: Fuel = a pump's or can's fuel, FlowCore.Hazards.cs)
    // water to be laid later: on a patch still being scanned, or at the foot of a wall it is running down
    private struct WaterLanding { public Vector3 P, N; public float Ml, Red, At, Until; }

    private const int MaxWaterDrops = 256;
    private const float RinseRate = 150f, RinseReach = 9f, RinseSpeed = 11f;
    private const float RinseFloorSigma = 0.028f, RinseWallSigma = 0.026f;
    private const int PassWaterFlux = 18, PassWaterHeight = 19;

    private readonly List<WaterDrop> waterDrops = new();
    private readonly List<WaterLanding> waterLandings = new();
    private float rinseDue;
    private Vector3 jetAt, jetWas, jetDir;                 // where the jet hit a floor this frame and last
    private int jetHits;
    private float jetAtTime = -10f;
    private float rinseMlSinceLog;
    private int rinseFloorSinceLog, rinseWallSinceLog, rinseOnBodySinceLog, rinseWaitedSinceLog, rinseLostSinceLog;

    // ---- the water itself ----
    private RenderTexture waCur, waNext, waFluxCur, waFluxNext, waShow;
    private bool waterOn, waterBroken, waterSetDirty;
    private float waterSetAt = -99f, waterOffAt;
    private int waterPatches;
    private readonly List<Vector4> waterRects = new();     // the patches its passes run on, in atlas uv

    private bool HasWater(Tile t, float now) => t != null && now - t.WaterAt < 1.5f;

    private bool EnsureWater()
    {
        if (waterBroken) return false;
        if (waCur == null)
        {
            try
            {
                waCur = MakeRT(A, A, RenderTextureFormat.RGFloat, FilterMode.Point, "CarlFlowWaterA");        // x = water, y = blood in it (m)
                waNext = MakeRT(A, A, RenderTextureFormat.RGFloat, FilterMode.Point, "CarlFlowWaterB");
                waFluxCur = MakeRT(A, A, RenderTextureFormat.ARGBHalf, FilterMode.Point, "CarlFlowWaterFluxA");
                waFluxNext = MakeRT(A, A, RenderTextureFormat.ARGBHalf, FilterMode.Point, "CarlFlowWaterFluxB");
                waShow = MakeRT(A, A, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowWaterShow");
                ClearWaterTextures();
                if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: water textures made (~{(long)A * A * 36 / (1024 * 1024)} MB, dropped again a minute after the water has dried)");
            }
            catch (Exception e)
            {
                waterBroken = true;
                FreeWaterTextures();
                Plugin.L.LogWarning($"Sanguine: no rinsing (its textures could not be made): {e.Message}");
                return false;
            }
        }
        waterOn = true;
        return true;
    }

    private RenderTexture[] WaterTextures() => waCur == null ? Array.Empty<RenderTexture>() : new[] { waCur, waNext, waFluxCur, waFluxNext, waShow };

    private void ClearWaterTextures()
    {
        var prev = RenderTexture.active;
        foreach (var rt in WaterTextures())
        {
            if (rt == null) continue;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
        }
        RenderTexture.active = prev;
    }

    private void FreeWaterTextures()
    {
        foreach (var rt in new[] { waCur, waNext, waFluxCur, waFluxNext, waShow })
            if (rt != null) try { rt.Release(); UnityEngine.Object.Destroy(rt); } catch { }
        waCur = waNext = waFluxCur = waFluxNext = waShow = null;
    }

    // RunPasses: which patches have water on them or beside them. Only those run its passes, and only
    // those look for it when they are drawn (_TileInfo.w).
    private void UpdateWaterSet(float now)
    {
        if (!waterOn)
        {
            if (waCur != null && Time.unscaledTime - waterOffAt > 60f) FreeWaterTextures();
            return;
        }
        if (!waterSetDirty && now >= waterSetAt && now - waterSetAt < 0.2f) return;
        waterSetDirty = false;
        waterSetAt = now;
        waterPatches = 0;
        foreach (var t in slots)
        {
            if (t == null) continue;
            bool on = t.Ready && HasWater(t, now), want = on;
            if (on) waterPatches++;
            else if (t.Ready)
            {
                for (int d = 0; d < 4 && !want; d++) want = HasWater(t.Nb[d], now);
                if (!want && t.IsWall) want = t.Nb[3] != null && HasWater(t.Nb[3].Nb[3], now);   // it runs down walls fast
            }
            if (want == t.Wet) continue;
            t.Wet = want;
            if (!want) foreach (var rt in WaterTextures()) DrawPass(rt, 3, t.Index);
            if (t.View != null) ShowWaterOn(t.View, want);
        }
        if (waterPatches == 0 && waterDrops.Count == 0 && waterLandings.Count == 0) StopWater();
        else MergeTiles(waterRects, true);
    }

    private void ShowWaterOn(TileView v, bool on)
    {
        float w = on ? 1f : 0f;
        if (v.Info.w == w) return;
        v.Info.w = w;
        if (v.Lod < 0) return;                             // set with its first mesh
        int lod = v.Lod;
        v.Lod = -1;
        SetLod(v, lod);
    }

    private void StopWater()
    {
        waterOn = waterSetDirty = false;
        waterOffAt = Time.unscaledTime;
        waterRects.Clear();
        waterPatches = 0;
        if (slots != null)
            foreach (var t in slots)
            {
                if (t == null) continue;
                t.WaterAt = -99f;
                if (!t.Wet) continue;
                t.Wet = false;
                if (t.View != null) ShowWaterOn(t.View, false);
            }
        ClearWaterTextures();
    }

    private void ClearWater()
    {
        waterDrops.Clear();
        waterLandings.Clear();
        if (waterOn) StopWater();
    }

    // x = on, y = its speed (m/s per unit of slope, ~1 mm deep), z = how deep it holds at a dry edge, w = momentum kept a step
    private static Vector4 WaterFlow(float step) => new(1f, 8f, 0.0004f, MathF.Exp(-12f * step));
    // x, y = drying (m/s, and a share of its depth a second), z = its blood tint kept a step (half gone in 2.5 s)
    private static Vector4 WaterDrying(float step) => new(4e-5f, 1f / 25f, MathF.Exp(-step / 3.6f), 0f);

    // ---- the spray ----

    private void UpdateRinse(float dt, float now)
    {
        try
        {
            var session = player != null && !player.WasCollected ? player.Session : null;
            bool paused = dt <= 0f || (session != null && (session.InMenu || session.Paused));
            if (!paused && viewCam != null && KeyIsHeld(MopKeyOf(Settings.RinseKey.Value)) && CameraPos(out Vector3 cam)) SprayWater(cam, Math.Min(dt, 0.05f));
            else rinseDue = 0f;
            if (paused) return;
            if (waterDrops.Count > 0) StepWater(Math.Min(dt, 0.05f), now);
            for (int i = waterLandings.Count - 1; i >= 0; i--)
            {
                var w = waterLandings[i];
                if (now < w.At) continue;
                bool laid = LandWater(w.P, w.N, w.Ml, w.Red, now);
                if (!laid && now < w.Until) continue;
                if (!laid) rinseLostSinceLog++;
                waterLandings.RemoveAt(i);
            }
        }
        catch (Exception e)
        {
            waterDrops.Clear();
            waterLandings.Clear();
            if (Settings.DebugLog.Value) Plugin.L.LogWarning($"Sanguine: rinsing failed: {e.Message}");
        }
    }

    private void SprayWater(Vector3 cam, float dt)
    {
        var ct = viewCam.transform;
        Vector3 fwd = ct.forward, right = ct.right, up = ct.up;
        int mask = SurfacesMask();
        var target = cam + fwd * RinseReach;
        if (Physics.Raycast(cam, fwd, out RaycastHit aim, RinseReach, mask, QueryTriggerInteraction.Ignore)) target = aim.point;
        // out of a nozzle by the right hand, unless a wall is in between
        var nozzle = cam + right * 0.2f - up * 0.24f + fwd * 0.42f;
        var off = nozzle - cam;
        float offL = off.magnitude;
        if (Physics.Raycast(cam, off / offL, out RaycastHit _, offL + 0.05f, mask, QueryTriggerInteraction.Ignore)) nozzle = cam;
        var to = target - nozzle;
        float dist = to.magnitude;
        if (dist < 0.05f) return;
        to = to / dist;

        rinseDue = Math.Min(rinseDue + dt * RinseRate, 12f);
        while (rinseDue >= 1f && waterDrops.Count < MaxWaterDrops)
        {
            rinseDue -= 1f;
            float speed = RinseSpeed * (0.9f + 0.2f * Rand());
            var v = (to + right * ((Rand() - 0.5f) * 0.11f) + up * ((Rand() - 0.5f) * 0.11f)) * speed;
            v.y += 0.5f * 9.81f * dist / speed;                    // lifted a little, so the jet lands where you look
            waterDrops.Add(new WaterDrop
            {
                P = nozzle + v * (dt * Rand()), V = v, Size = 0.0025f + 0.0035f * Rand(),
                Ml = 1.1f * Math.Clamp(Settings.RinseStrength.Value, 0.1f, 4f)
            });
        }
    }

    private void StepWater(float dt, float now)
    {
        int surfaces = SurfacesMask(), bodyLayer = BloodDroplets.BodyLayer;
        int withBodies = bodyLayer > 0 ? surfaces | (1 << bodyLayer) : surfaces;
        jetHits = 0;
        Vector3 hitSum = Vector3.zero, dirSum = Vector3.zero;
        for (int i = waterDrops.Count - 1; i >= 0; i--)
        {
            var d = waterDrops[i];
            d.Age += dt;
            d.V.y -= 9.81f * dt;
            var step = d.V * dt;
            float L = step.magnitude;
            bool gone = d.Age > 3f;
            if (!gone && L > 1e-5f)
            {
                if (Physics.Raycast(d.P, step / L, out RaycastHit hit, L, d.Slowed ? surfaces : withBodies, QueryTriggerInteraction.Ignore))
                {
                    Vector3 at = hit.point, n = hit.normal;
                    // (172: the surgeon's acid: what it does to him is worked out under its nozzle, FlowCore.Acid.cs)
                    if (d.Acid)
                    {
                        AcidLanded(at, n);
                        waterDrops[i] = waterDrops[^1];
                        waterDrops.RemoveAt(waterDrops.Count - 1);
                        continue;
                    }
                    if (!d.Slowed && bodyLayer > 0 && hit.collider.gameObject.layer == bodyLayer)
                    {
                        // off a body: it runs down to the floor
                        rinseOnBodySinceLog++;
                        d.Slowed = true;
                        d.P = at + n * 0.015f;
                        d.V = n * (0.3f + 0.5f * Rand()) + d.V * 0.05f;
                        waterDrops[i] = d;
                        continue;
                    }
                    if (d.Fuel) FuelLanded(at, n, d.Ml, now);
                    if (!LandWater(at, n, d.Ml, 0f, now))
                    {
                        // the patch is still being scanned: laid as soon as it is ready
                        rinseWaitedSinceLog++;
                        if (waterLandings.Count < 512) waterLandings.Add(new WaterLanding { P = at, N = n, Ml = d.Ml, At = now, Until = now + 1.5f });
                    }
                    if (n.y > 0.6f && !d.Slowed && !d.Fuel)
                    {
                        hitSum += at;
                        dirSum += d.V;
                        jetHits++;
                    }
                    gone = true;
                }
                else d.P = d.P + step;
            }
            if (gone)
            {
                int last = waterDrops.Count - 1;
                waterDrops[i] = waterDrops[last];
                waterDrops.RemoveAt(last);
            }
            else waterDrops[i] = d;
        }
        if (jetHits == 0) return;

        // the jet shoves the liquid where it lands along the floor and outwards
        jetAt = hitSum / jetHits;
        jetDir = new Vector3(dirSum.x, 0f, dirSum.z) / jetHits;
        float flat = jetDir.magnitude;
        if (now - jetAtTime > 0.15f || (jetAt - jetWas).sqrMagnitude > 1f) jetWas = jetAt;
        jetAtTime = now;
        float along = flat > 0.3f ? 1.3f / flat : 0f;
        pushers.Insert(0, new Pusher
        {
            X = jetAt.x, Z = jetAt.z, Radius = 0.16f, Strength = 0.6f, Vx = jetDir.x * along, Vz = jetDir.z * along,
            FloorY = jetAt.y, Press = 0.5f, Speed = 2f, PX = jetWas.x, PZ = jetWas.z
        });
        jetWas = jetAt;
        MopWipePrints(jetAt, jetAt, dt, 1.5f, 0.2f);
        PushChunks(jetAt, 0.16f, jetDir * along * 1.2f, now);
        PushGuts(jetAt, 0.14f, jetDir * along * 0.8f, dt * 0.4f);
    }

    // Lays water on what it hit (`red` = how bloody it already is, 0..1). False = the patch there is not
    // scanned yet: try again.
    private bool LandWater(Vector3 p, Vector3 n, float ml, float red, float now)
    {
        if (!EnsureWater()) return true;
        float vol = ml * 1e-6f;                                    // (real millilitres: VolumeScale is the blood's)
        if (n.y > 0.5f)
        {
            var t = FindOrMakeTile(ref p);
            if (t == null) return false;
            t.LastUsed = now;
            if (!t.Ready) return false;
            float amp = vol / (2f * MathF.PI * RinseFloorSigma * RinseFloorSigma), reach = 3f * RinseFloorSigma;
            for (int ix = Cell(p.x - reach); ix <= Cell(p.x + reach); ix++)
                for (int iz = Cell(p.z - reach); iz <= Cell(p.z + reach); iz++)
                {
                    var nt = FindNear(ix, iz, p.y, 0.4f, CarrierAt(p));
                    if (nt != null && nt.Ready && !nt.IsWall) AddWater(nt, p, RinseFloorSigma, amp, red, now);
                }
            rinseFloorSinceLog++;
        }
        else
        {
            WipeSpecks(p, 0.045f);                                 // (165) the fine spray there
            var pl = PlaneFor(p, n);
            if (pl == null) return true;
            var t = WallTileAt(pl, PU(pl, p), PV(pl, p));
            if (t == null) return false;
            t.LastUsed = now;
            if (!t.Ready) return false;
            bool ceiling = n.y < -0.4f;
            float amp = vol / (2f * MathF.PI * RinseWallSigma * RinseWallSigma), reach = 3f * RinseWallSigma;
            float lu = t.LocalU(p), lv = t.LocalV(p);
            Span<float> dist = stackalloc float[4];
            dist[0] = lu; dist[1] = S - lu; dist[2] = lv; dist[3] = S - lv;
            LayOnWall(t);
            for (int d = 0; d < 4; d++)
                if (dist[d] < reach && t.Nb[d] != null && t.Nb[d].Ready && t.Nb[d].IsWall) LayOnWall(t.Nb[d]);
            void LayOnWall(Tile w)
            {
                if (ceiling) ScrubAt(w, p, RinseWallSigma * 1.4f, 4e-5f, 0.3f, now);   // water doesn't stay up there: it knocks the blood off and rains back
                else AddWater(w, p, RinseWallSigma, amp, red, now);
            }
            if (ceiling)
            {
                if (waterDrops.Count < MaxWaterDrops && Rand() < 0.4f)
                    waterDrops.Add(new WaterDrop { P = p + n * 0.03f, V = new Vector3(Rand() - 0.5f, -0.4f, Rand() - 0.5f) * 0.8f, Size = 0.004f, Ml = ml, Slowed = true });
            }
            else if (n.y < 0.35f && waterLandings.Count < 512
                     && Physics.Raycast(p + n * 0.03f, new Vector3(0f, -1f, 0f), out RaycastHit foot, 5f, SurfacesMask(), QueryTriggerInteraction.Ignore))
            {
                // it runs down and off the wall: onto the floor at its foot a little later, with some
                // of the blood it washed off
                Vector3 fp = foot.point, fn = foot.normal;
                float bloody = Math.Clamp((t.MaxDepth * 2f + t.MaxStain) / 1e-4f, 0f, 1f) * 0.1f;
                if (fn.y > 0.5f)
                {
                    float due = now + 0.1f + (p.y - fp.y) / 0.7f;
                    waterLandings.Add(new WaterLanding { P = fp + n * (0.02f + 0.03f * Rand()), N = fn, Ml = ml * 0.7f, Red = bloody, At = due, Until = due + 1.5f });
                }
            }
            rinseWallSinceLog++;
        }
        rinseMlSinceLog += ml;
        return true;
    }

    // a splat of water (splatB.y >= 3000: see SplatAmount in the sim)
    private void AddWater(Tile t, Vector3 p, float sigma, float amp, float red, float now)
    {
        AddRinseSplat(t, p, sigma, amp, 3000f + Math.Clamp(red, 0f, 0.999f));
        t.LastUsed = t.LastWet = t.RinsedAt = t.WaterAt = now;
        if (!t.Wet) waterSetDirty = true;
    }

    // knocks blood off without wetting (a splat like the mop's: takes `depth` m of liquid, scrubs a share of the dried)
    private void ScrubAt(Tile t, Vector3 p, float sigma, float depth, float scrub, float now)
    {
        AddRinseSplat(t, p, sigma, -depth, 2500f + Math.Clamp(scrub, 0f, 0.999f));
        t.LastUsed = now;
    }

    private void AddRinseSplat(Tile t, Vector3 p, float sigma, float amp, float kind)
    {
        int tx = t.Index % T, tz = t.Index / T;
        float cx = tx * R + t.LocalU(p) / cell, cz = tz * R + t.LocalV(p) / cell;
        splatA.Add(new Vector4(cx, cz, sigma / cell, amp));
        splatB.Add(new Vector4(t.Index, kind, cx, cz));
    }

    // (called with the blood's drops: the same mesh, marked as water by their oxygen value)
    private int AddWaterDrops(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        for (int i = 0; i < waterDrops.Count && drawn < dropCap; i++)
        {
            var d = waterDrops[i];
            var to = cam - d.P;
            float dist = to.magnitude;
            if (dist < 0.1f) continue;
            var nrm = to / dist;
            var a = d.V - nrm * Dot(d.V, nrm);
            float la = a.magnitude;
            a = la > 1e-3f ? a / la : Unit(Vector3.Cross(nrm, Vector3.up) + new Vector3(1e-4f, 0f, 0f));
            var b = Cross(nrm, a);
            float speed = d.V.magnitude;
            float halfW = Math.Max(d.Size * 0.5f, dist * 0.0008f), halfL = halfW * (1f + Math.Min(speed * 0.7f, 7f));
            float mL = halfL * DropMargin, mW = halfW * DropMargin;
            int o = drawn * 4;
            const float thin = 0.4f;
            float water = d.Acid ? 2.6f : d.Fuel ? 2.25f : 2f;                  // (133: fuel drawn amber)
            SetDropVertex(o,     d.P, a, b, -mL, -mW, nrm, -halfL, -halfW, water, thin);
            SetDropVertex(o + 1, d.P, a, b,  mL, -mW, nrm,  halfL, -halfW, water, thin);
            SetDropVertex(o + 2, d.P, a, b,  mL,  mW, nrm,  halfL,  halfW, water, thin);
            SetDropVertex(o + 3, d.P, a, b, -mL,  mW, nrm, -halfL,  halfW, water, thin);
            lx = Math.Min(lx, d.P.x); ly = Math.Min(ly, d.P.y); lz = Math.Min(lz, d.P.z);
            hx = Math.Max(hx, d.P.x); hy = Math.Max(hy, d.P.y); hz = Math.Max(hz, d.P.z);
            drawn++;
        }
        return drawn;
    }

    private string RinseStatus()
    {
        string s = $"rinse: {rinseMlSinceLog:0} ml of water landed (floors {rinseFloorSinceLog}, walls {rinseWallSinceLog}, off bodies {rinseOnBodySinceLog}, " +
                   $"waited for a patch {rinseWaitedSinceLog}, lost {rinseLostSinceLog}), in the air {waterDrops.Count}, " +
                   (waterOn ? $"water on {waterPatches} patches ({waterRects.Count} blocks)" : waterBroken ? "can't run" : "no water about");
        rinseMlSinceLog = 0f;
        rinseFloorSinceLog = rinseWallSinceLog = rinseOnBodySinceLog = rinseWaitedSinceLog = rinseLostSinceLog = 0;
        return s;
    }
}
