using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// Plays the sounds GoreMix makes (0.6.4). The game's loaded recordings are read by name, one a frame, mixed on another
/// thread and made into clips, one a frame; until then (or if they can't be read) the synthesized ones (Cracks.cs) play.
/// </summary>
internal sealed partial class FlowCore
{
    private enum MixState { Waiting, Reading, Mixing, Making, Ready, Off }
    private MixState mixState;
    private GoreMix mix;
    private readonly List<(AudioClip Clip, GoreMix.Src Src)> mixFrom = new();
    private Task<List<(GoreMix.Kind Kind, float[] Data)>> mixWork;
    private int mixAt, mixTries;
    private float mixNext;
    private readonly List<AudioClip>[] goreClips = new List<AudioClip>[(int)GoreMix.Kind.Count];
    private readonly int[] goreLast = new int[(int)GoreMix.Kind.Count], gorePlayed = new int[(int)GoreMix.Kind.Count];
    private readonly List<(float At, GoreMix.Kind Kind, Vector3 P, float Vol, float Pitch)> goreLater = new();
    private float headSoundAt = -9f, squishAt, squishLoad;
    private int squishesLeftOut;
    private GoreMix.Kind headSoundKind;

    private static GoreMix.Src SourceOf(string n)
    {
        if (n.Contains("Carl_Organ")) return GoreMix.Src.Wet;
        if (n.Contains("Gore_Stab")) return GoreMix.Src.Stab;
        if (n.Contains("BloodPooling")) return GoreMix.Src.Pool;
        if (n.Contains("BloodDropLarge")) return GoreMix.Src.Drop;
        if (n.Contains("Bone Break")) return GoreMix.Src.Bone;
        if (n.Contains("HardPhysicsImpact")) return GoreMix.Src.Meat;
        if (n.Contains("BulleHeadshot") || n.Contains("IMPCT_GORE")) return GoreMix.Src.Head;
        if (n.Contains("Gore_Slice")) return GoreMix.Src.Slice;
        return GoreMix.Src.Count;
    }

    private void UpdateGoreSounds(float now)
    {
        for (int i = goreLater.Count - 1; i >= 0; i--)
        {
            var q = goreLater[i];
            if (now < q.At && q.At - now < 5f) continue;
            goreLater.RemoveAt(i);
            if (now - q.At < 0.5f) GoreSound(q.Kind, q.P, q.Vol, q.Pitch);
        }
        if (mixState >= MixState.Ready) return;
        try
        {
            switch (mixState)
            {
                case MixState.Waiting:
                    if (Time.unscaledTime < mixNext || LabEffects.Live == null) return;
                    mixNext = Time.unscaledTime + 4f;
                    mixFrom.Clear();
                    var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioClip>());
                    var seen = new HashSet<string>();
                    var count = new int[(int)GoreMix.Src.Count];
                    for (int i = 0; all != null && i < all.Length; i++)
                    {
                        var o = all[i];
                        string name = o != null ? o.name : null;
                        if (string.IsNullOrEmpty(name) || name.StartsWith("Sanguine")) continue;
                        var s = SourceOf(name);
                        if (s == GoreMix.Src.Count || !seen.Add(name) || count[(int)s] >= 16) continue;
                        var c = new AudioClip(o.Pointer);
                        if (c.samples < 500) continue;                // (loadType / loadState are stripped: GetData says if it can't be read)
                        count[(int)s]++;
                        mixFrom.Add((c, s));
                    }
                    if (count[(int)GoreMix.Src.Wet] + count[(int)GoreMix.Src.Stab] < 2 || count[(int)GoreMix.Src.Bone] == 0 || count[(int)GoreMix.Src.Meat] == 0)
                    {
                        if (++mixTries >= 15) { mixState = MixState.Off; Plugin.L.LogInfo("Sanguine: the game's gore recordings weren't found: heads and teeth keep the synthesized sounds"); }
                        return;
                    }
                    Plugin.L.LogInfo($"Sanguine: mixing gore sounds from {mixFrom.Count} of the game's recordings (wet {count[0]}, stabs {count[1]}, pooling {count[2]}, drops {count[3]}, bone {count[4]}, body hits {count[5]}, headshots {count[6]}, slices {count[7]})");
                    mix = new GoreMix();
                    mixAt = 0;
                    mixState = MixState.Reading;
                    return;

                case MixState.Reading:
                    if (mixAt < mixFrom.Count)
                    {
                        var (c, s) = mixFrom[mixAt++];
                        if (c == null) return;
                        var d = ReadClip(c);
                        if (d != null) mix.Add(s, d, c.frequency);
                        return;
                    }
                    mixFrom.Clear();
                    if (!mix.Enough && ++mixTries < 15) { mixState = MixState.Waiting; return; }      // (not loaded yet)
                    if (!mix.Enough) { mixState = MixState.Off; Plugin.L.LogInfo("Sanguine: the game's gore recordings can't be read: heads and teeth keep the synthesized sounds"); return; }
                    var m = mix;
                    mixWork = Task.Run(() =>
                    {
                        var made = new List<(GoreMix.Kind, float[])>();
                        for (int k = 0; k < (int)GoreMix.Kind.Count; k++)
                            for (int t = 0; t < GoreMix.Takes[k]; t++) made.Add(((GoreMix.Kind)k, m.Make((GoreMix.Kind)k, t)));
                        return made;
                    });
                    mixState = MixState.Mixing;
                    return;

                case MixState.Mixing:
                    if (!mixWork.IsCompleted) return;
                    _ = mixWork.Result;                           // (throws what went wrong there)
                    mixAt = 0;
                    mixState = MixState.Making;
                    return;

                case MixState.Making:
                    var list = mixWork.Result;
                    if (mixAt < list.Count)
                    {
                        var (k, data) = list[mixAt++];
                        (goreClips[(int)k] ??= new()).Add(MakeClip("Sanguine " + k + " " + mixAt, data, GoreMix.Rate));
                        return;
                    }
                    mix = null;
                    mixWork = null;
                    mixState = MixState.Ready;
                    Plugin.L.LogInfo($"Sanguine: {list.Count} gore sounds ready");
                    return;
            }
        }
        catch (Exception e)
        {
            mixState = MixState.Off;
            mix = null;
            mixWork = null;
            mixFrom.Clear();
            Plugin.L.LogWarning($"Sanguine: no mixed gore sounds (synthesized ones instead): {e}");
        }
    }

    // a clip's sound, as one channel
    private static unsafe float[] ReadClip(AudioClip c)
    {
        int n = c.samples, ch = Math.Max(1, c.channels);
        if (n < 200 || n > 48000 * 12) return null;
        var raw = new Il2CppStructArray<float>(n * ch);
        if (!c.GetData(raw, 0)) return null;
        var d = new float[n];
        // (read straight from memory where that is known to work: FlowCore.Drops.cs, CopyIn)
        float* p = rawArrays > 0 ? (float*)((byte*)raw.Pointer + IntPtr.Size * 4) : null;
        for (int i = 0; i < n; i++)
        {
            float s = 0f;
            for (int k = 0; k < ch; k++) s += p != null ? p[i * ch + k] : raw[i * ch + k];
            d[i] = s / ch;
        }
        return d;
    }

    private static AudioClip MakeClip(string name, float[] d, int rate)
    {
        var clip = AudioClip.Create(name, d.Length, 1, rate, false);
        clip.hideFlags = HideFlags.HideAndDontSave;
        var a = new Il2CppStructArray<float>(d.Length);
        CopyIn(d, a, d.Length);
        clip.SetData(a, 0);
        return clip;
    }

    private static int Rank(GoreMix.Kind k) => k switch { GoreMix.Kind.Hit => 0, GoreMix.Kind.Crunch => 1, GoreMix.Kind.Cave => 2, GoreMix.Kind.Burst => 3, GoreMix.Kind.Blast => 4, _ => -1 };
    // was he shot or blown up just now? (those sound like meat, a hammer like bone)
    private bool ShotNow(RagdollBody b, float now) => (now - ExplodedAt < 0.8f && now >= ExplodedAt) || (b != null && roundAt.TryGetValue(b.Pointer, out float at) && now - at < 0.5f && now >= at);

    private void GoreSound(GoreMix.Kind kind, Vector3 p, float vol, float pitch = 1f)
    {
        if (!Settings.ImpactSounds.Value) return;            // (155: a playtester: some may not like them)
        int k = (int)kind;
        int big = Rank(kind);
        if (big >= 0)
        {
            // one blow makes one sound: the biggest of those that want to be heard at once
            float now = Time.time;
            if (now >= headSoundAt && now - headSoundAt < 0.12f && Rank(headSoundKind) >= big) return;
            headSoundAt = now;
            headSoundKind = kind;
        }
        var l = goreClips[k];
        if (mixState != MixState.Ready || l == null || l.Count == 0)
        {
            if (kind is GoreMix.Kind.Squish or GoreMix.Kind.Pull or GoreMix.Kind.Blast or GoreMix.Kind.Hit) { SpurtSound(p, vol, 0.8f * pitch); return; }
            if (kind == GoreMix.Kind.Settle) return;
            bool tooth = kind == GoreMix.Kind.Tooth;
            PlayCrack(tooth ? Cracks.Skulls + rng.Next(Cracks.Count - Cracks.Skulls) : rng.Next(Cracks.Skulls), p, vol, pitch * (0.9f + 0.2f * Rand()));
            return;
        }
        if (soundBroken) return;
        if (kind == GoreMix.Kind.Squish)
        {
            // what one blast throws lands for a second or more: the first few are heard, the rest fainter, then not at all
            float t = Time.time;
            squishLoad = t >= squishAt ? squishLoad * MathF.Exp(-(t - squishAt) / 0.9f) : 0f;
            squishAt = t;
            vol *= MathF.Exp(-0.55f * squishLoad);
            if (vol < 0.07f) { squishesLeftOut++; return; }
            squishLoad += 1f;
        }
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            int i = rng.Next(l.Count);
            if (i == goreLast[k]) i = (i + 1) % l.Count;          // never the same one twice running
            goreLast[k] = i;
            gorePlayed[k]++;
            PlayHeard(fx, l[i], p, Math.Clamp(vol, 0.03f, 1.2f), pitch * (0.92f + 0.16f * Rand()), 15f);
        }
        catch (Exception e) { soundBroken = true; Plugin.L.LogWarning($"Sanguine: no gore sounds in this game build: {e.Message}"); }
    }

    // (138) Every sound of ours goes through the game's detail sources, which don't fade with distance (LabEffects.MakeDetail989: a flat
    // custom rolloff; the game scales its own calls itself): heard full within 2 m, fading out by `range`; behind a wall (a ray from the ear to
    // it meets the level) a quarter as loud, and not at all past half its range.
    private Vector3 earAt;
    private int earFrame = -1, soundsFaded, soundsWalled, soundsTooFar;
    private float Heard(Vector3 p, float range)
    {
        if (earFrame != Time.frameCount)
        {
            earFrame = Time.frameCount;
            try { var c = Camera.main ?? viewCam; if (c != null) earAt = (Vector3)c.transform.position; } catch { }
        }
        var d = p - earAt;
        float dist = d.magnitude;
        range = Math.Max(range, 3f);
        float near = Math.Clamp(1f - (dist - 2f) / (range - 2f), 0f, 1f), k = near * near;
        if (k <= 0f) { soundsTooFar++; return 0f; }
        if (dist > 1.2f)
        {
            int bl = BloodDroplets.BodyLayer, pl = BloodDroplets.PlayerLayer, mask = SurfacesMask();
            if (bl >= 0) mask &= ~(1 << bl);
            if (pl >= 0) mask &= ~(1 << pl);
            var way = d * (1f / dist);
            if (Physics.Raycast(earAt, way, out RaycastHit _, dist - 0.35f, mask, QueryTriggerInteraction.Ignore))
            {
                soundsWalled++;
                if (dist > range * 0.5f) return 0f;
                k *= 0.25f;
            }
        }
        if (k < 0.995f) soundsFaded++;
        return k;
    }

    private void PlayHeard(LabEffects fx, AudioClip clip, Vector3 p, float vol, float pitch, float range)
    {
        float k = Heard(p, range);
        if (k * vol < 0.004f) return;
        fx.PlayDetail989(clip, p, vol * k, pitch, range);
    }
    private void GoreSoundLater(float wait, GoreMix.Kind kind, Vector3 p, float vol, float pitch = 1f)
    {
        if (goreLater.Count < 16) goreLater.Add((Time.time + wait, kind, p, vol, pitch));
    }

    private string GoreSoundStatus()
    {
        string s = $"sounds of ours faded with distance {soundsFaded}, muffled by walls {soundsWalled}, too far to hear {soundsTooFar}; gore sounds {(mixState == MixState.Ready ? "mixed" : mixState == MixState.Off ? "synthesized" : "being made")}: crunches {gorePlayed[0]}, caved in {gorePlayed[1]}, bursts {gorePlayed[2]}, shot apart {gorePlayed[7]}, bullets into meat {gorePlayed[8]}, squishes {gorePlayed[3]} (too many at once, left out {squishesLeftOut}), pulled out {gorePlayed[4]}, teeth {gorePlayed[5]} + {gorePlayed[6]} settling";
        Array.Clear(gorePlayed);
        squishesLeftOut = 0;
        return s;
    }
}
