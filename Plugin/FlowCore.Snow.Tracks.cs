using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (178) Snow that takes marks (owner's pick: "Snow you can mark"; [Interaction] SnowTracks): one texture over the whole ski town, r = how deep something pressed in, which the
/// map's snow draws (UnityProject/Assets/SanguineMaps/Shaders/MapSnow.shader: _CFSnowTex, _CFSnowRect). Stamped here, one GL quad each (Hidden/CarlFlow/SnowStamp): the
/// player's and the CARLs' feet, what of them lies or drags in it, the groomer's cleats, the snow blower's lane, and pits where warm blood melts in. Falling snow fills it up again.
/// </summary>
internal sealed partial class FlowCore
{
    // (179: the whole mountain; 1.7 x 2.3 cm a texel, 32 MB)
    private const float SnX0 = -33f, SnZ0 = -44f, SnW = 70f, SnD = 190f;
    private const int SnTexW = 4096, SnTexH = 8192, SnStrips = 24;
    private const float SnFill = 900f;                           // (s) till falling snow has filled in the deepest
    private const int StampRound = 0, StampSole = 1, StampCleats = 2, StampLane = 3;
    private struct Stamp { public Vector3 P; public float Yaw, W, L, Deep, Add, Side; public int Kind; }
    private static readonly List<Stamp> snStamps = new();
    private Material snStampMat;
    private RenderTexture snTex;
    private bool snTracksFailed, snTracksOn;
    private float snFillAt, snLieAt;
    private int snStrip;
    private int snStampsSL, snStampsAll, snLieTurn;
    private Vector3 snStepWas;
    private int snStepFoot = 1;
    private readonly Dictionary<IntPtr, (Vector3 P, float At)> snLay = new();
    private static readonly (float X0, float Z0, float X1, float Z1)[] SnHouses =
        // (as Snow.Houses0 in the editor)
        { (-16f, -20f, -6f, -11f), (-16f, -9f, -6f, 1f), (6f, -20f, 16f, -11f), (6f, -9f, 16f, 1f), (-16f, 121.4f, 16f, 142.3f), (-30.2f, -15.2f, -23.8f, -9.2f), (-21.6f, 21.4f, -9.6f, 32.4f), (9.6f, 21.4f, 21.6f, 32.4f),
          (-19f, -41f, -10f, -33f), (-4.5f, -41f, 4.5f, -33f), (9f, -41f, 18f, -33f), (-31.6f, -41f, -22.6f, -33f), (24.2f, -42.4f, 31.4f, -31.5f), (26.3f, -31.6f, 29.3f, -28.95f) };

    /// <summary>is there snow underfoot at p? (Outside the houses and the pond, on the map; not up on something.)</summary>
    private static bool OnSnow(Vector3 p)
    {
        if (p.x < SnX0 || p.x > SnX0 + SnW || p.z < SnZ0 || p.z > SnZ0 + SnD) return false;
        foreach (var h in SnHouses) if (p.x > h.X0 - 0.05f && p.x < h.X1 + 0.05f && p.z > h.Z0 - 0.05f && p.z < h.Z1 + 0.05f) return false;
        float ex = (p.x + 25f) / 7.6f, ez = (p.z - 11.5f) / 6.6f;
        return ex * ex + ez * ez > 1f;
    }

    private static void Press(Vector3 p, float yaw, float w, float l, float deep, int kind = StampRound, float add = 0f, float side = 1f)
    {
        if (snStamps.Count >= 220 || !OnSnow(p)) return;
        var s = new Stamp { P = p, Yaw = yaw, W = w, L = l, Deep = deep, Kind = kind, Add = add, Side = side };
        snStamps.Add(s);
        NotePress(s);
    }
    /// <summary>warm blood melting into it (Route)</summary>
    private static void MeltIn(Vector3 p, float ml)
    {
        if (ml < 1.2f) return;
        float r = Math.Clamp(0.02f + 0.022f * MathF.Sqrt(ml), 0.03f, 0.22f);
        Press(p, 6.28f * (p.x * 7.3f % 1f), r, r * 1.15f, Math.Clamp(0.12f + ml * 0.012f, 0f, 0.6f));
    }

    private void StepTracks(bool there, float dt, float now)
    {
        bool on = there && Settings.SnowTracks.Value && !snTracksFailed && snStampMat != null;
        if (!on)
        {
            snStamps.Clear(); StepsOnSnow = false;
            if (snTracksOn) { snTracksOn = false; Shader.SetGlobalFloat(Id("_CFSnowOn"), 0f); }
            if (dpOf != IntPtr.Zero) DropDeep();
            if (snTex != null && !there) { try { snTex.Release(); Object.Destroy(snTex); } catch { } snTex = null; snLay.Clear(); if (prGrid != null) Array.Clear(prGrid, 0, prGrid.Length); }
            return;
        }
        try
        {
            if (snTex == null || !snTex.IsCreated())
            {
                snTex = new RenderTexture(SnTexW, SnTexH, 0, RenderTextureFormat.R8) { name = "Sanguine snow tracks", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                snTex.Create();
                var was = RenderTexture.active;
                RenderTexture.active = snTex;
                GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
                RenderTexture.active = was;
                snTracksOn = false;
                snFillAt = now + 3f;
            }
            if (!snTracksOn)
            {
                snTracksOn = true;
                Shader.SetGlobalTexture(Id("_CFSnowTex"), snTex);
                Shader.SetGlobalVector(Id("_CFSnowRect"), new UnityEngine.Vector4(SnX0, SnZ0, 1f / SnW, 1f / SnD));
                Shader.SetGlobalFloat(Id("_CFSnowOn"), 1f);
            }
            PlayersFeet(now);
            // (181) it gives way: what lies in it goes down in it (FlowCore.Snow.Deep.cs)
            var live = OurMaps.Snow.Live;
            bool deepOn = Settings.DeepSnow.Value && !dpFailed && live != null && !live.WasCollected;
            if (!deepOn) { if (dpOf != IntPtr.Zero) DropDeep(); }
            else if (dpOf != live.Pointer) SetupDeep(live);
            if (dpOn) { var ses = player != null && !player.WasCollected ? player.Session : null; if (dt > 0f && (ses == null || !(ses.InMenu || ses.Paused))) StepDeep(Math.Min(dt, 0.05f), now); }
            else if (now >= snLieAt) { snLieAt = now + 0.05f; BodiesInSnow(now); }
            bool fill = now >= snFillAt;
            if (fill) snFillAt = now + SnFill / 255f / SnStrips;           // (a strip at a time)
            if (fill || snStamps.Count > 0) DrawStamps(fill);
        }
        catch (Exception e) { snTracksFailed = true; Shader.SetGlobalFloat(Id("_CFSnowOn"), 0f); Plugin.L.LogWarning($"Sanguine: no tracks in the snow: {e}"); }
        snStamps.Clear();
    }

    private void DrawStamps(bool fill)
    {
        var was = RenderTexture.active;
        RenderTexture.active = snTex;
        try
        {
            snStampMat.SetVector(Id("_SnR"), new UnityEngine.Vector4(SnX0, SnZ0, 1f / SnW, 1f / SnD));
            if (fill) { snStampMat.SetVector(Id("_SnC"), new UnityEngine.Vector4(1.01f / 255f, 0f, 0f, 0f)); snStrip = (snStrip + 1) % SnStrips; FillPressed(snStrip, SnStrips); Quad(1, snStrip / (float)SnStrips, (snStrip + 1) / (float)SnStrips); }
            foreach (var s in snStamps)
            {
                snStampMat.SetVector(Id("_SnA"), new UnityEngine.Vector4(s.P.x, s.P.z, s.W, s.L));
                snStampMat.SetVector(Id("_SnB"), new UnityEngine.Vector4(MathF.Cos(s.Yaw), MathF.Sin(s.Yaw), Math.Clamp(s.Deep, 0f, 1f), s.Kind));
                snStampMat.SetVector(Id("_SnC"), new UnityEngine.Vector4(s.Add, s.Side, 0f, 0f));
                Quad(0);
                snStampsSL++; snStampsAll++;
            }
        }
        finally { RenderTexture.active = was; }
        void Quad(int pass, float y0 = 0f, float y1 = 1f)
        {
            if (!snStampMat.SetPass(pass)) throw new Exception("the stamp shader can't run on this GPU");
            GL.Begin(GLQuads);
            GL.Vertex3(0f, y0, 0f); GL.Vertex3(1f, y0, 0f); GL.Vertex3(1f, y1, 0f); GL.Vertex3(0f, y1, 0f);
            GL.End();
        }
    }

    // (180, owner: "theres too many footsteps when you walk, it should match the players rhythm") one print for each step the game counts itself (LabPlayer.StepsTaken: the steps one hears,
    // 1.45 a second walking slowly up to 2.8 running), left and right in turn; coming down from a jump both feet
    private int snSteps = -1, snLands, snStepPrints, snPawPrints;
    private Vector3 snHead = new(0f, 0f, 1f), snPosWas;
    private void PlayersFeet(float now)
    {
        if (player == null || player.WasCollected) { snSteps = -1; if (now >= playerLookAt) FindPlayer(now); if (player == null) return; }
        Vector3 p = player.transform.position;
        // the way he goes
        var d = new Vector3(p.x - snPosWas.x, 0f, p.z - snPosWas.z);
        float m = d.magnitude;
        if (m > 3f) { snPosWas = p; snStepWas = p; }
        else if (m > 0.10f) { snHead = d * (1f / m); snPosWas = p; }
        int steps, lands; bool own = true;
        try { steps = player.StepsTaken; lands = player.StepLandings; } catch { own = false; steps = snSteps; lands = snLands; }
        if (!own)
        {
            // (a game that doesn't count them: by the way gone, longer steps the faster he goes)
            float v = 0f; try { Vector3 wv = player.WalkVelocity; v = MathF.Sqrt(wv.x * wv.x + wv.z * wv.z); } catch { }
            var g = new Vector3(p.x - snStepWas.x, 0f, p.z - snStepWas.z);
            if (g.magnitude < Math.Clamp(0.55f + 0.17f * v, 0.7f, 1.7f)) return;
            steps = snSteps + 1;
        }
        // (182) is he on snow? (the game's own steps on a hard floor are kept silent there: GameHooks.StepPlayPrefix)
        if (now >= snUnderAt || now < snUnderAt - 1f)
        {
            snUnderAt = now + 0.1f;
            StepsOnSnow = Settings.SnowSounds.Value > 0f && drOn == Drives.None && OnSnow(p) && SnowAt(p.x, p.z, p.y + 0.9f, out float uy) && MathF.Abs(p.y - uy) < 0.45f;
            StepsPlayer = player.Pointer;
        }
        if (snSteps < 0 || steps < snSteps || lands < snLands) { snSteps = steps; snLands = lands; return; }
        bool landed = lands > snLands, stepped = steps > snSteps;
        snSteps = steps; snLands = lands;
        if (!landed && !stepped) return;
        snStepWas = p;
        // (on the snow itself, not on a sled, a chair or a step)
        if (!OnSnow(p) || !SnowAt(p.x, p.z, p.y + 0.9f, out float y) || MathF.Abs(p.y - y) > 0.45f) return;
        float yaw = MathF.Atan2(snHead.x, snHead.z);
        bool paws = UsePaws();
        StepSound(p, landed, paws);
        if (dpOn && SnowDepth(p.x, p.z, out float tp, out float dq))
        {
            float v = 0f; try { Vector3 wv = player.WalkVelocity; v = MathF.Sqrt(wv.x * wv.x + wv.z * wv.z); } catch { }
            float k = Math.Clamp(dq / 0.12f, 0.35f, 1.3f) * (landed ? 2f : Math.Clamp(v / 3f, 0.3f, 1.2f));
            for (int j = 0; j < 4 * k; j++) FxBit(2, new Vector3(p.x, Math.Min(tp, p.y + 0.25f) + 0.01f, p.z) + RandomDir() * 0.07f, snHead * (0.4f * v * Rand()) + new Vector3((Rand() - 0.5f) * 1.1f, 0.5f + 0.7f * Rand() * k, (Rand() - 0.5f) * 1.1f), 0.7f, 0.003f + 0.006f * Rand(), Math.Min(tp, p.y + 0.02f));
            if (Rand() < 0.5f * k) FxBit(3, new Vector3(p.x, Math.Min(tp, p.y + 0.25f) + 0.03f, p.z), snHead * (0.2f * v) + new Vector3((Rand() - 0.5f) * 0.5f, 0.2f + 0.2f * Rand(), (Rand() - 0.5f) * 0.5f), 0.4f + 0.3f * Rand(), 0.04f + 0.05f * Rand());
        }
        for (int k = 0; k < (landed ? 2 : 1); k++)
        {
            snStepFoot = -snStepFoot;
            var at = p + new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw)) * ((paws ? 0.115f : 0.095f) * snStepFoot);
            float turn = yaw + 0.10f * snStepFoot, deep = landed ? 1f : 0.85f;
            snStepPrints++;
            if (paws) { snPawPrints++; PressPaw(at, turn, deep, snStepFoot); }
            else Press(at, turn, 0.062f, 0.155f, deep, StampSole, 0f, snStepFoot);
        }
    }

    // (182, owner: "a sound when you're moving through snow could be added, along with crunching of snow underneath your feet/paws") a crunch for each step: louder the faster, duller in deep
    // snow and heavy on landing, softer and a little higher under paws
    internal static bool StepsOnSnow;
    internal static IntPtr StepsPlayer;
    internal static int SnowStepHooks;                             // of 2: LabPlayer.StepPlay, LabEffects.PlayLand988
    internal static int StepsSilenced;
    private float snUnderAt, snWadeM; private int snStepSounds, snWadeSounds;
    private void StepSound(Vector3 p, bool landed, bool paws)
    {
        float k = Settings.SnowSounds.Value;
        if (k <= 0f) return;
        float v = 0f;
        try { Vector3 w = player.WalkVelocity; v = MathF.Sqrt(w.x * w.x + w.z * w.z); } catch { }
        float deep = dpOn && SnowDepth(p.x, p.z, out _, out float d) ? d * (1f - 0.7f * PressedAt(p.x, p.z)) : 0f, soft = Math.Clamp((deep - 0.05f) / 0.20f, 0f, 1f);
        float vol = landed ? 0.52f : Math.Clamp(0.17f + 0.060f * v, 0.19f, 0.42f);
        if (paws) vol *= 0.75f;
        HazSound(HazardSound.SnowStep + rng.Next(HazardSound.SnowSteps), p + new Vector3(0f, 0.05f, 0f), Math.Min(1f, vol * k * (1f - 0.25f * soft)), 14f, (landed ? 0.80f : 0.94f) * (paws ? 1.18f : 1f) * (1f - 0.16f * soft) * (0.94f + 0.12f * Rand()));
        snStepSounds++;
    }
    // .. and the snow he shoves aside in deep places (m: how far he went in it, much: how much of it lies loose before him, 0..1)
    private void WadeSound(Vector3 p, float m, float much, float v)
    {
        float k = Settings.SnowSounds.Value;
        if (k <= 0f || much < 0.12f) return;
        snWadeM += m;
        if (snWadeM < 0.85f) return;
        snWadeM = 0f; snWadeSounds++;
        HazSound(HazardSound.SnowWade + rng.Next(HazardSound.SnowWades), p + new Vector3(0f, 0.15f, 0f), Math.Min(1f, k * (0.05f + 0.13f * much) * Math.Clamp(0.6f + 0.16f * v, 0.6f, 1.1f)), 9f,      // (183: was twice as loud and more)
            0.86f + 0.10f * Math.Min(v, 3f) / 3f + 0.12f * Rand());
    }

    // a cat's paw, as the blood prints' (CarlFlowPrint.shader Paw): a broad pad of three lobes and four toes in an arc, a little apart as snow spreads them
    private static void PressPaw(Vector3 at, float yaw, float deep, float side)
    {
        const float W = 0.128f, L = 0.138f;                       // (half of it; the print on a floor is 20 x 22 cm)
        float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
        void Dot(float x, float y, float rx, float ry, float k, float turn = 0f)
        {
            x *= W; y *= L;
            Press(at + new Vector3(c * x + s * y, 0f, -s * x + c * y), yaw + turn, rx * W, ry * L, deep * k);
        }
        float lean = 0.05f * side;
        Dot(0f, -0.30f, 0.50f, 0.38f, 1f); Dot(-0.30f, -0.52f, 0.32f, 0.28f, 1f); Dot(0.30f, -0.52f, 0.32f, 0.28f, 1f);
        Dot(-0.72f + lean, 0.20f, 0.21f, 0.27f, 0.95f, -0.35f); Dot(-0.26f + lean, 0.66f, 0.22f, 0.29f, 0.95f, -0.10f);
        Dot(0.26f + lean, 0.68f, 0.22f, 0.29f, 0.95f, 0.10f); Dot(0.72f + lean, 0.24f, 0.21f, 0.27f, 0.95f, 0.35f);
    }
    // CARLs: what of them touches the snow and has moved since it last did
    private void BodiesInSnow(float now)
    {
        if (bodies.Count == 0) return;
        if (snLay.Count > 600) snLay.Clear();
        IntPtr own = OwnBody();
        for (int n = 0; n < Math.Min(3, bodies.Count); n++)
        {
            var b = bodies[snLieTurn++ % bodies.Count];
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || !OnSnow(ch.worldCenterOfMass)) continue;
            var ps = b.Parts;
            for (int i = 0; ps != null && i < ps.Count; i++)
            {
                var z = ps[i];
                var rb = z?.Body;
                var bc = z?.Blood;
                if (rb == null || bc == null || !rb.detectCollisions) continue;
                if (!bc.Touching) continue;
                Vector3 p = bc.Point;
                if (!IsFiniteV(p) || (p - (Vector3)rb.worldCenterOfMass).sqrMagnitude > 0.16f || ((Vector3)bc.Normal).y < 0.5f) continue;
                IntPtr k = rb.Pointer;
                if (snLay.TryGetValue(k, out var had) && (had.P - p).sqrMagnitude < 0.0016f && now - had.At < 20f) continue;
                var v = (Vector3)rb.linearVelocity;
                bool fresh = !snLay.ContainsKey(k) || (had.P - p).sqrMagnitude > 0.25f;
                snLay[k] = (p, now);
                float yaw = v.x * v.x + v.z * v.z > 0.04f ? MathF.Atan2(v.x, v.z) : MathF.Atan2(rb.transform.up.x, rb.transform.up.z);
                switch (RegionOf(z))
                {
                    case BodyRegion.Chest: case BodyRegion.Pelvis: Press(p, yaw, 0.17f, 0.21f, fresh ? 0.75f : 0.6f); break;
                    case BodyRegion.Head: Press(p, yaw, 0.09f, 0.10f, 0.6f); break;
                    case BodyRegion.Foot: Press(p, MathF.Atan2(rb.transform.forward.x, rb.transform.forward.z), 0.060f, 0.14f, 0.8f, StampSole, 0f, i % 2 == 0 ? 1f : -1f); break;
                    case BodyRegion.Hand: Press(p, yaw, 0.05f, 0.075f, 0.5f); break;
                    default: Press(p, yaw, 0.07f, 0.13f, 0.55f); break;
                }
            }
        }
    }

    private string TrackStatus()
    {
        string s = snTracksFailed ? "snow tracks FAILED" : snStampMat == null ? "snow tracks: no shader" : snTracksOn ? $"pressed into the snow {snStampsSL} (in all {snStampsAll}; your steps {snStepPrints}{(snPawPrints > 0 ? $", {snPawPrints} of them paws" : "")}; heard: steps {snStepSounds}, wading {snWadeSounds}, the game's own steps kept silent on it {StepsSilenced} (hooks {SnowStepHooks} of 2))" : "snow tracks off here";
        snStampsSL = 0;
        return s + "; " + DeepStatus();
    }
}
