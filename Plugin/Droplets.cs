using System;
using HarmonyLib;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Launches real airborne blood droplets through the game's own droplet system
/// (BloodDroplets.Emit): the game draws them in flight, and when they land they come back
/// into the fluid through BloodPools.Deposit like any other blood.
///
/// Emit takes several parameters whose meaning is not documented (source, life, ahead, sat,
/// tag, part), so rather than guess, a Harmony prefix records the values the game itself last
/// used for each kind of drop, plus its volume-per-diameter^3 (so volumes come out in the
/// game's own units), and CarlFlow reuses them.
/// </summary>
internal static class Droplets
{
    private struct Rec
    {
        public bool Valid;
        public int Source;
        public float Life, Ahead, Sat, VolPerD3;
        public short Tag;
        public sbyte Part;
    }

    private static readonly Rec[] recs = new Rec[8];
    private static readonly bool[] logged = new bool[8];
    private static bool own, broken, installed;
    internal static int Launched;

    internal static void Install(Harmony harmony)
    {
        try
        {
            var m = AccessTools.Method(typeof(BloodDroplets), nameof(BloodDroplets.Emit));
            if (m == null) throw new MissingMethodException("BloodDroplets.Emit");
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(Droplets), nameof(EmitPrefix)));
            installed = true;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: cannot use the game's droplets, so splashes land as spots instead of flying: {e.Message}");
        }
    }

    // Names must match BloodDroplets.Emit's parameters. Returning false skips the game's droplet:
    // used when a wound's cavity is collecting blood and keeps that droplet inside instead.
    private static bool EmitPrefix(Vector3 position, ref Vector3 velocity, ref float diameter, ref float volume,
        BloodDroplets.Kind kind, int source, float life, float ahead, float sat, short tag, sbyte part)
    {
        if (own) return true;
        try { if (FlowCore.SearedDrop(source, part, position)) return false; }      // (152) burnt shut by molten metal
        catch { }
        // (124) a wound's spurt: bigger, faster and more of them from big arteries, fewer and smaller from small ones
        bool more = false;
        if (kind == BloodDroplets.Kind.Spurt && part >= 0)
        {
            try { if (!FlowCore.ScaleSpurt(source, part, ref diameter, ref volume, ref velocity, out more)) return false; }
            catch { more = false; }
        }
        // (129) upside down, his blood pooled in his head: wounds by his head bleed harder, those lower down less
        if ((kind == BloodDroplets.Kind.Spurt || kind == BloodDroplets.Kind.Drip) && part >= 0)
        {
            try { if (!FlowCore.PoolBleed(source, position, ref diameter, ref volume, ref velocity, kind == BloodDroplets.Kind.Spurt, ref more)) return false; }
            catch { }
        }
        bool r;
        if (!Settings.DebugLog.Value) r = EmitPrefixInner(position, velocity, diameter, volume, kind, source, life, ahead, sat, tag, part);
        else
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            r = EmitPrefixInner(position, velocity, diameter, volume, kind, source, life, ahead, sat, tag, part);
            FlowCore.EmitHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            FlowCore.EmitHookCalls++;
        }
        if (r && more) EmitBeside(position, velocity, diameter, volume, kind, source, life, ahead, sat, tag, part);
        return r;
    }

    private static readonly System.Random besideRng = new();

    // one more drop of the same spurt, a little apart in place and way (the game's own call, so it streams with the rest)
    private static void EmitBeside(Vector3 position, Vector3 velocity, float diameter, float volume,
        BloodDroplets.Kind kind, int source, float life, float ahead, float sat, short tag, sbyte part)
    {
        var fx = LabEffects.Live;
        var drops = fx != null ? fx.Droplets : null;
        if (drops == null) return;
        float sp = MathF.Sqrt(velocity.x * velocity.x + velocity.y * velocity.y + velocity.z * velocity.z);
        float j = 0.06f * sp;
        var v = velocity;
        v.x += ((float)besideRng.NextDouble() - 0.5f) * 2f * j;
        v.y += ((float)besideRng.NextDouble() - 0.5f) * 2f * j;
        v.z += ((float)besideRng.NextDouble() - 0.5f) * 2f * j;
        var p = position;
        float back = 0.004f + 0.008f * (float)besideRng.NextDouble();      // a little behind it along the jet
        if (sp > 1e-3f) { p.x -= velocity.x / sp * back; p.y -= velocity.y / sp * back; p.z -= velocity.z / sp * back; }
        own = true;
        try
        {
            FlowCore.TrackDrop(p, v, volume, sat);
            drops.Emit(p, v, diameter, volume, kind, source, life, ahead, sat, tag, part);
        }
        catch { /* never disturb the game's own droplets */ }
        finally { own = false; }
    }

    private static bool EmitPrefixInner(Vector3 position, Vector3 velocity, float diameter, float volume,
        BloodDroplets.Kind kind, int source, float life, float ahead, float sat, short tag, sbyte part)
    {
        try
        {
            if (FlowCore.OnGameDrop(position, velocity, volume, kind, source, part)) return false;
        }
        catch { /* never disturb the game's own droplets */ }
        try
        {
            // the game's hidden pools overflowing: Sanguine's fluid already pours that blood over the edge
            if (FlowCore.IsPoolOverflowDrop(position, velocity, kind)) return false;
        }
        catch { /* never disturb the game's own droplets */ }
        try { if (FlowCore.ThinSpray(kind)) return false; }       // repeated shots: fewer of the fine ones
        catch { /* never disturb the game's own droplets */ }
        try
        {
            FlowCore.TrackDrop(position, velocity, volume, sat);   // to catch it if it hits a wall
            FlowCore.NoteBleeding(position);                  // body parts near a bleeding wound get bloody
        }
        catch { /* never disturb the game's own droplets */ }
        try
        {
            int k = (int)kind;
            if (k < 0 || k >= recs.Length) return true;
            float d3 = diameter * diameter * diameter;
            if (d3 <= 0f || volume <= 0f) return true;
            recs[k] = new Rec
            {
                Valid = true, Source = source, Life = life, Ahead = ahead, Sat = sat,
                Tag = tag, Part = part, VolPerD3 = volume / d3
            };
            if (!logged[k] && Settings.DebugLog.Value)
            {
                logged[k] = true;
                Plugin.L.LogInfo($"Sanguine: game droplet {kind}: diameter {diameter * 1000f:0.##} mm, volume {volume:0.#####}, " +
                                 $"speed {velocity.magnitude:0.##} m/s, source {source}, life {life:0.##}, ahead {ahead:0.###}, sat {sat:0.###}, tag {tag}, part {part}");
            }
        }
        catch { /* never disturb the game's own droplets */ }
        return true;
    }

    internal static bool Available
    {
        get
        {
            if (!installed || broken || !Settings.Blood(Settings.FlyingDroplets)) return false;
            foreach (var r in recs) if (r.Valid) return true;
            return false;
        }
    }

    /// Throws one droplet. Returns false if it could not (then place the blood directly).
    /// volumeMl: how much blood it carries (default: a sphere of that diameter, in the game's units).
    /// source: the body it comes from (its Id), as the game passes for a wound's droplets; then not
    /// tied to any body part (part -1). Default: the values the game last used for that kind.
    internal static bool Launch(Vector3 pos, Vector3 vel, float diameter, BloodDroplets.Kind prefer, float volumeMl = -1f, int source = int.MinValue)
    {
        if (!Available) return false;
        int k = (int)prefer;
        if (k < 0 || k >= recs.Length || !recs[k].Valid)
        {
            k = -1;
            for (int i = 0; i < recs.Length; i++) if (recs[i].Valid) { k = i; break; }
            if (k < 0) return false;
        }
        var fx = LabEffects.Live;
        var drops = fx != null ? fx.Droplets : null;
        if (drops == null) return false;

        var r = recs[k];
        float vol = volumeMl > 0f ? volumeMl : r.VolPerD3 * diameter * diameter * diameter;
        own = true;
        try
        {
            bool own1 = source != int.MinValue;
            // part -1 always (0.5.9): Sanguine's own drops (drips off edges, ceilings, mouths) are
            // never a wound's, so they never join a wound's stream (FlowCore.Drops.cs)
            bool ok = drops.Emit(pos, vel, diameter, vol, (BloodDroplets.Kind)(byte)k, own1 ? source : r.Source, r.Life, r.Ahead, r.Sat, r.Tag,
                                 (sbyte)-1);
            if (ok) Launched++;
            return ok;
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: launching game droplets failed, splashes land as spots instead: {e.Message}");
            return false;
        }
        finally { own = false; }
    }
}
