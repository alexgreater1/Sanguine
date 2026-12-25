using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// The lamps' light on bits of flesh and organs (158). Every lamp that reaches one draws it again, whole: with 120 bits after a
/// train or a grenade that was 1.1-1.5 of the 1.8-2.5 ms they cost (bench TempCost.Run), and in the lab, where our maps' lamp light is
/// switched off, those passes were drawn only to be multiplied by nothing. Now they are drawn once (shaders ChunkStill / OrganStill)
/// and what the lamps give is worked out here, piece by piece: falling off as Unity's do, a spot's cone, a ray for the walls between.
/// </summary>
internal sealed partial class FlowCore
{
    private struct LampLit { public Vector4 Rgb, Dir; public bool Known; }
    private sealed class Lamp { public Light L; public bool On, Spot; public Vector3 At, Way, Rgb; public float Range, CosIn, CosOut; }

    private bool chunksStill, organsStill;                   // (their shaders are the ones without lamp passes)
    private readonly List<Lamp> lamps = new();
    private float lampsListedAt = -99f, lampsReadAt = -99f;
    private int lampRound, lampsAskedSinceLog, lampsChangedSinceLog;
    private bool lampsWere, lampsBroken;
    private readonly List<(float Lum, Vector3 Rgb, Vector3 To, float Far)> lampBuf = new();

    private void UpdateLamps(float now)
    {
        if (lampsBroken) return;
        try
        {
            if (rims.Count > 0) LightRims(now);              // (187: on every map)
            if (!(chunksStill || organsStill)) return;
            bool on = OurMaps.LampsLight;
            if (on != lampsWere) { lampsWere = on; lampsListedAt = -99f; lamps.Clear(); if (!on) { LampsOff(); return; } }
            if (!on || (chunks.Count == 0 && guts.Count == 0 && opens.Count == 0 && spines.Count == 0 && rims.Count == 0 && cutHeads.Count == 0)) return;
            ReadLamps(now);
            // (what flies is looked at some 10 times a second, what lies every second or so: a tube may flicker, the train come by)
            int n = chunks.Count, each = Math.Max(6, n / 40);
            for (int k = 0; k < each && n > 0; k++)
            {
                var c = chunks[lampRound++ % n];
                if (c.Kind == 4 || !Relight(c.P, c.N, ref c.Lit)) continue;
                ChunkLook(c, c.Lies);
            }
            int flying = 0;
            for (int i = n - 1; i >= 0 && flying < 12; i--)
            {
                var c = chunks[i];
                if (c.State != ChunkState.Fly || c.Kind == 4 || (i + (int)(now * 60f)) % 6 != 0) continue;
                flying++;
                if (Relight(c.P, c.N, ref c.Lit)) ChunkLook(c, false);
            }
            foreach (var s in spines)
            {
                if (now < s.LitAt || s.Go == null || s.Mrs.Count == 0 || s.Go[s.N / 2] == null) continue;
                s.LitAt = now + 0.3f;
                if (!Relight(s.Go[s.N / 2].transform.position, default, ref s.Lit)) continue;
                chunkBlock ??= new MaterialPropertyBlock();
                for (int i = 0; i < s.Mrs.Count; i++)
                {
                    chunkBlock.SetVector(Id("_Chunk"), new Vector4(5f, s.Seed + i * 1.37f, s.Born, 0.02f * s.S));
                    chunkBlock.SetVector(Id("_ChunkN"), new Vector4(0f, 0f, 0f, 0f));
                    LampBlock(chunkBlock, s.Lit);
                    if (s.Mrs[i] != null) s.Mrs[i].SetPropertyBlock(chunkBlock);
                }
            }
            foreach (var g in guts)
            {
                if (now < g.LitAt) continue;
                g.LitAt = now + (g.Dirty ? 0.1f : 0.35f);
                if (Relight(g.B.At, new Vector3(0f, 1f, 0f), ref g.Lit)) DrawGut(g);
            }
            LightHoles(now);
        }
        catch (Exception e) { lampsBroken = true; LampsOff(); Plugin.L.LogWarning($"Sanguine: the lamps' light on bits of flesh turned off: {e}"); }
    }

    private void LampsOff()
    {
        foreach (var c in chunks) if (c.Kind != 4 && c.Lit.Known) { c.Lit = default; ChunkLook(c, c.Lies); }
        foreach (var g in guts) if (g.Lit.Known) { g.Lit = default; DrawGut(g); }
        foreach (var r in rims) if (r.Lit.Known) { r.Lit = r.LitTo = default; r.Redo = true; }
        foreach (var h in cutHeads.Values) foreach (var q in h.Holes) if (q.Lit.Known) { q.Lit = default; HollowLook(q); }
    }

    // (176) the insides of his wounds and of emptied skulls: drawn once, so what the lamps give them is asked for here, a few a frame
    private int holesLitSinceLog;
    private float holeLitMost;
    private void LightHoles(float now)
    {
        int left = 4;
        // (177: towards what they were last found to get a little each frame, never in a step)
        float ease = 1f - MathF.Exp(-Math.Clamp(Time.deltaTime, 0f, 0.1f) * 5f);
        foreach (var r in rims)
        {
            if (!r.Lit.Known || !r.LitTo.Known) continue;
            Vector4 a = r.Lit.Rgb, b = r.LitTo.Rgb, da = r.Lit.Dir, db = r.LitTo.Dir;
            float off = MathF.Abs(a.x - b.x) + MathF.Abs(a.y - b.y) + MathF.Abs(a.z - b.z), turn = MathF.Abs(da.x - db.x) + MathF.Abs(da.y - db.y) + MathF.Abs(da.z - db.z) + MathF.Abs(da.w - db.w);
            if (off < 0.004f && turn < 0.02f) continue;
            r.Lit.Rgb = new Vector4(a.x + (b.x - a.x) * ease, a.y + (b.y - a.y) * ease, a.z + (b.z - a.z) * ease, 0f);
            Vector3 d = new Vector3(da.x + (db.x - da.x) * ease, da.y + (db.y - da.y) * ease, da.z + (db.z - da.z) * ease);
            d = d.sqrMagnitude > 1e-6f ? Unit(d) : new Vector3(db.x, db.y, db.z);
            r.Lit.Dir = new Vector4(d.x, d.y, d.z, da.w + (db.w - da.w) * ease);
            r.Redo = true;
        }
        foreach (var r in rims)
        {
            if (r.PitMr == null || r.Dropped || r.Bone == null || (now < r.LitAt && now > r.LitAt - 2f)) continue;
            if (left-- <= 0) break;
            r.LitAt = now + 0.35f;
            Vector3 at, way;
            try { if (r.Bone.WasCollected) continue; at = r.Bone.TransformPoint(r.At); way = Unit(r.Bone.TransformDirection(r.Out)); } catch { continue; }
            bool had = r.Lit.Known;
            Relight(at + way * 0.01f, way, ref r.LitTo);
            if (!had && r.LitTo.Known) { r.Lit = r.LitTo; r.Redo = true; }
            holesLitSinceLog++;
            holeLitMost = Math.Max(holeLitMost, r.Lit.Rgb.x * 0.3f + r.Lit.Rgb.y * 0.59f + r.Lit.Rgb.z * 0.11f);
        }
        foreach (var h in cutHeads.Values)
            foreach (var q in h.Holes)
            {
                if (now < q.LitAt || q.Go == null || q.Mr == null || left-- <= 0) continue;
                q.LitAt = now + 0.4f;
                var t = q.Go.transform;
                Vector3 way = Unit(t.TransformDirection(q.N));
                if (Relight((Vector3)t.TransformPoint(q.At) + way * 0.03f, way, ref q.Lit)) HollowLook(q);
            }
    }

    // (177) a new hole is lit in the frame it shows, not dark till its turn comes
    private void LightNow(TornRim r)
    {
        if (r.Lit.Known || lampsBroken || lamps.Count == 0 || !OurMaps.LampsLight || r.Bone == null) return;
        try
        {
            Vector3 way = Unit(r.Bone.TransformDirection(r.Out));
            Relight((Vector3)r.Bone.TransformPoint(r.At) + way * 0.01f, way, ref r.LitTo);
            r.Lit = r.LitTo;
            r.LitAt = Time.time + 0.2f;
        }
        catch { }
    }

    private void ReadLamps(float now)
    {
        if (now - lampsListedAt > 3f || now < lampsListedAt)
        {
            lampsListedAt = now;
            lampsReadAt = -99f;
            lamps.Clear();
            var all = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Light>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length && lamps.Count < 80; i++)
            {
                if (all[i] == null) continue;
                var l = new Light(all[i].Pointer);
                var t = l.type;
                if (t == LightType.Point || t == LightType.Spot) lamps.Add(new Lamp { L = l, Spot = t == LightType.Spot });
            }
        }
        if (now - lampsReadAt < 0.08f && now >= lampsReadAt) return;
        lampsReadAt = now;
        foreach (var p in lamps)
        {
            p.On = p.L != null && !p.L.WasCollected && p.L.isActiveAndEnabled;
            if (!p.On) continue;
            float k = p.L.intensity;
            var c = p.L.color;
            p.Rgb = new Vector3(c.r * k, c.g * k, c.b * k);
            p.Range = Math.Max(0.05f, p.L.range);
            var tr = p.L.transform;
            p.At = tr.position;
            p.On = k > 0.002f;
            if (!p.Spot) continue;
            p.Way = tr.forward;
            float half = p.L.spotAngle * 0.5f * 0.0174533f;
            p.CosOut = MathF.Cos(half);
            p.CosIn = MathF.Cos(half * 0.72f);
        }
    }

    // what all lamps together give at p; true: another light than it was given before
    private bool Relight(Vector3 p, Vector3 n, ref LampLit was)
    {
        if (!OurMaps.LampsLight || !IsFiniteV(p)) return false;
        lampsAskedSinceLog++;
        lampBuf.Clear();
        foreach (var l in lamps)
        {
            if (!l.On) continue;
            Vector3 to = l.At - p;
            float far = to.magnitude, x = far / l.Range;
            if (x >= 1f || far < 1e-3f) continue;
            // (as Unity's own falloff: 1 / (1 + 25 x^2), gone at its range)
            float k = 1f / (1f + 25f * x * x) * Math.Clamp((1f - x) * 5f, 0f, 1f);
            if (l.Spot)
            {
                float c = -Dot(to, l.Way) / far;
                if (c <= l.CosOut) continue;
                k *= Math.Clamp((c - l.CosOut) / Math.Max(1e-4f, l.CosIn - l.CosOut), 0f, 1f);
            }
            var rgb = l.Rgb * k;
            float lum = rgb.x * 0.3f + rgb.y * 0.59f + rgb.z * 0.11f;
            if (lum > 0.003f) lampBuf.Add((lum, rgb, to, far));
        }
        lampBuf.Sort((a, b) => b.Lum.CompareTo(a.Lum));
        Vector3 sum = default, dir = default;
        float all = 0f;
        int mask = SurfacesMask();
        for (int i = 0; i < lampBuf.Count && i < 8; i++)
        {
            var (lum, rgb, to, far) = lampBuf[i];
            // (walls between; the lamp's own fitting isn't one)
            if (i < 4 && far > 0.5f)
            {
                var o = p + (Dot(n, n) > 0.5f ? n * 0.03f : to * (0.03f / far));
                if (WallBetween(o, to * (1f / far), far - 0.40f, mask)) continue;
            }
            sum += rgb; dir += to * (lum / far); all += lum;
        }
        float len = dir.magnitude;
        var r = new Vector4(sum.x, sum.y, sum.z, 0f);
        var d = len > 1e-5f ? new Vector4(dir.x / len, dir.y / len, dir.z / len, Math.Min(1f, len / Math.Max(all, 1e-5f))) : new Vector4(0f, 1f, 0f, 0f);
        float apart = MathF.Abs(r.x - was.Rgb.x) + MathF.Abs(r.y - was.Rgb.y) + MathF.Abs(r.z - was.Rgb.z) + all * (MathF.Abs(d.x - was.Dir.x) + MathF.Abs(d.y - was.Dir.y) + MathF.Abs(d.z - was.Dir.z));
        if (was.Known && apart < 0.02f + 0.05f * all) return false;
        // (into a wall's shadow or out of it: over a few looks, not at once)
        if (was.Known)
        {
            r = new Vector4(was.Rgb.x + (r.x - was.Rgb.x) * 0.6f, was.Rgb.y + (r.y - was.Rgb.y) * 0.6f, was.Rgb.z + (r.z - was.Rgb.z) * 0.6f, 0f);
        }
        was.Rgb = r; was.Dir = d; was.Known = true;
        lampsChangedSinceLog++;
        return true;
    }

    // (177, owner: "the dark gore is fixed, but it flickers between dark and bright" in the hospital: the surgeon's arm, its tools and the lamp's own
    // head passed between a wound and the lamp and counted as a wall). Only what is big and stays put keeps a lamp's light off: walls, floors, tables
    private readonly Dictionary<ulong, bool> lampWalls = new();
    private int lampSmallSL;
    private bool WallBetween(Vector3 o, Vector3 way, float far, int mask)
    {
        for (int i = 0; i < 4 && far > 0.02f; i++)
        {
            if (!Rays.Cast(o, way, out RaycastHit hit, far, mask)) return false;
            ulong k = Rays.Key(hit);
            if (!lampWalls.TryGetValue(k, out bool wall))
            {
                wall = true;
                try
                {
                    var c = hit.collider;
                    var s = c.bounds.size;
                    wall = Math.Max(s.x, Math.Max(s.y, s.z)) > 1.3f && !IsLoose(hit) && c.attachedRigidbody == null;
                }
                catch { }
                if (lampWalls.Count > 400) lampWalls.Clear();
                lampWalls[k] = wall;
            }
            if (wall) return true;
            lampSmallSL++;
            float past = hit.distance + 0.03f;
            o += way * past; far -= past;
        }
        return false;
    }

    private void LampBlock(MaterialPropertyBlock k, in LampLit l)
    {
        k.SetVector(Id("_LampRgb"), l.Rgb);
        k.SetVector(Id("_LampDir"), l.Dir);
    }

    private string LampStatus()
    {
        string s = $"bits of flesh {(chunksStill ? "drawn once" : "drawn once a lamp")}, organs {(organsStill ? "drawn once" : "drawn once a lamp")}{(lampsBroken ? " (lamps FAILED)" : OurMaps.LampsLight ? $", light of {lamps.Count} lamps worked out for them {lampsAskedSinceLog}x (changed {lampsChangedSinceLog}x)" : "")}";
        lampsAskedSinceLog = lampsChangedSinceLog = 0;
        s += "; " + RimLampStatus();
        s += $"; insides of wounds lit by lamps {holesLitSinceLog}x (brightest {holeLitMost:0.00})";
        if (lampSmallSL > 0) s += $", past small or moving things {lampSmallSL}x";
        holesLitSinceLog = lampSmallSL = 0; holeLitMost = 0f;
        return s;
    }
}