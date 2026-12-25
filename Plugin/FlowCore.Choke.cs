using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Choking on blood (0.6.4). Blood from a wounded lung or windpipe (or brought up from the stomach) gathers in the
/// throat of someone who still breathes. Lying on their back it can't run out: it stands in the mouth, each breath
/// out bubbles up through it (bubbles swell at the lips and burst, throwing specks), breaths in gurgle, every few
/// breaths they splutter a spray into the air, and what is too much runs down the cheek. On their side or front it
/// mostly runs out, with some froth at the lips. Breaths get slower and weaker out cold; with the last one the
/// bubbling dies away. Only looks and sounds: the game's own breathing decides who lives.
/// Bubbles are drawn in the drop mesh (uv2.x 5..6), on the face in front of the game's own mouth point
/// (that is only a rough point some 5 cm inside the head: drawn there, nobody ever saw them).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Throat
    {
        public float Ml, Phase, Period = 2f, Deep = 1f, RunAcc, Seen;
        public bool Out, Choking, Logged;
        public int Breaths, Splutter = 2;
        public float BubbleAcc, Last = 1f;
        public Vector3 M, F, U, R;                 // the mouth now: place, forward, up, right
        public readonly List<Bubble> Bubbles = new();
    }
    private struct Bubble { public float X, Y, Z, Size, Born, Life, Seed; public bool Froth; }
    private readonly Dictionary<int, Throat> throats = new();
    private readonly List<int> throatGone = new();
    private int bubblesSinceLog, spluttersSinceLog, chokeLogged, bubbleQuads;
    private bool chokeReadBroken;

    private static float ChokeK => Math.Clamp(Settings.Blood(Settings.Choking), 0f, 3f);

    private void UpdateChoke(float dt, float now)
    {
        bubbleQuads = 0;
        float k = ChokeK;
        if (k <= 0f || mouthBroken || dt <= 1e-5f) { if (k <= 0f && throats.Count > 0) throats.Clear(); foreach (var t in throats.Values) bubbleQuads += t.Bubbles.Count + MouthBlood.Length; return; }
        foreach (var ms in mouths.Values)
        {
            throats.TryGetValue(ms.Id, out var t);
            if (t == null)
            {
                if (!ms.Alive || (ms.Cough <= 0f && now >= ms.HeaveUntil)) continue;
                throats[ms.Id] = t = new Throat { Phase = Rand() };
            }
            t.Seen = now;
            StepThroat(ms, t, Math.Min(dt, 0.1f), now, k);
            bubbleQuads += t.Bubbles.Count + MouthBlood.Length;
        }
        throatGone.Clear();
        foreach (var kv in throats) if (now - kv.Value.Seen > 1f || now < kv.Value.Seen - 1f) throatGone.Add(kv.Key);
        foreach (int id in throatGone) throats.Remove(id);
    }

    private void StepThroat(MouthState ms, Throat t, float dt, float now, float k)
    {
        var b = ms.Body;
        if (b == null || b.WasCollected || !MouthFrame(b, out t.M, out t.F, out t.U, out t.R)) { t.Bubbles.Clear(); return; }
        t.M += t.F * LipsOut(b, t.M, t.F, now);
        // face up it stays in, upright or face down it runs out
        float keeps = Math.Clamp((t.F.y + 0.15f) / 0.6f, 0f, 1f), holds = 2.5f + 8f * keeps;
        if (ms.Alive) t.Ml += (0.5f + 0.9f * ms.Cough) * (ms.Cough > 0f ? 1f : 0f) * dt;
        if (now < ms.HeaveUntil) t.Ml = Math.Max(t.Ml, holds * 0.9f);
        // too much: down the cheek (or the chin), in drops close behind each other
        if (t.Ml > holds)
        {
            float run = Math.Min(t.Ml - holds, (0.6f + 2.5f * (1f - keeps)) * dt * 2f);
            t.Ml -= run;
            t.RunAcc += run * k;
            if (t.RunAcc > 0.22f)
            {
                float ml = t.RunAcc;
                t.RunAcc = 0f;
                if (Rand() < 0.04f) ms.Side = -ms.Side;
                Dribble(b, t.M, t.F, t.R, keeps > 0.5f, ms.Side, ml, true);
                NoteBleeding(t.M);
            }
        }
        // out cold slower and weaker; with death the last breath runs out and nothing follows
        t.Last = ms.Alive ? 1f : Math.Max(0f, t.Last - dt / 3.5f);
        bool breathes = ms.Alive || t.Last > 0f && t.Out;
        t.Choking = breathes && t.Ml > 1.5f;
        if (breathes)
        {
            float was = t.Phase;
            t.Phase += dt / t.Period;
            if (was < 0.42f && t.Phase >= 0.42f)                // breath out: it comes up through the blood
            {
                t.Out = true;
                if (t.Choking) GurgleSound(t.M, false, (0.35f + 0.3f * t.Deep) * Math.Clamp(k, 0.5f, 1.4f), ms.Awake ? 1.05f : 0.88f);
            }
            if (t.Phase >= 1f)                                   // and the next one in
            {
                t.Phase -= 1f;
                t.Out = false;
                t.Breaths++;
                t.Period = (ms.Awake ? 1.15f + 0.8f * Rand() : 2.3f + 1.6f * Rand());
                t.Deep = (ms.Awake ? 0.7f + 0.3f * Rand() : 0.35f + 0.3f * Rand());
                if (t.Choking && keeps > 0.3f && --t.Splutter <= 0) Splutter(ms, t, k);
            }
        }
        if (Settings.DebugLog.Value && t.Choking && !t.Logged && chokeLogged < 8) { t.Logged = true; chokeLogged++; LogChoke(ms, t, keeps); }

        // the bubbles: through the whole breath out, most in the middle of it
        if (breathes && t.Out && t.Ml > 0.8f)
        {
            float o = Math.Clamp((t.Phase - 0.42f) / 0.58f, 0f, 1f);
            t.BubbleAcc += dt * (16f + 50f * MathF.Sin(MathF.PI * o)) * t.Deep * t.Last * k * (0.45f + 0.55f * keeps);
            while (t.BubbleAcc >= 1f)
            {
                t.BubbleAcc -= 1f;
                if (t.Bubbles.Count >= 130) continue;
                bool froth = Rand() < 0.75f;                     // fine froth that stays a while; big ones that burst
                float r = froth ? 0.0012f + 0.0024f * Rand() : 0.004f + 0.0065f * Rand() * t.Deep;
                float x = (Rand() + Rand() - 1f) * (froth ? 0.042f : 0.022f);      // (over the lips and chin, not only between the lips)
                t.Bubbles.Add(new Bubble
                {
                    X = x, Y = (Rand() - 0.5f) * (froth ? 0.040f : 0.018f) * (1f - 0.8f * MathF.Abs(x) / 0.042f), Z = froth ? 0.003f * Rand() : 0.001f,
                    Size = r, Born = now, Life = froth ? 0.7f + 2f * Rand() : 0.22f + 0.5f * Rand(), Seed = Rand(), Froth = froth
                });
                bubblesSinceLog++;
            }
        }
        for (int i = t.Bubbles.Count - 1; i >= 0; i--)
        {
            var q = t.Bubbles[i];
            if (now - q.Born < q.Life && now >= q.Born) continue;
            t.Bubbles.RemoveAt(i);
            if (q.Froth || Rand() < 0.35f) continue;
            // burst: a few specks off its skin
            var at = t.M + t.R * q.X + t.U * q.Y + t.F * (q.Z + q.Size);
            int n = 1 + rng.Next(3);
            for (int j = 0; j < n; j++)
                MouthDrop(b, at, (t.F + Cone(0.8f)).normalized * (0.5f + 1.1f * Rand()), 0.0009f + 0.0009f * Rand(), BloodDroplets.Kind.Spray, 0.004f + 0.008f * Rand());
        }
    }

    // a choking cough: a spray up out of the full mouth that rains back on the face
    private void Splutter(MouthState ms, Throat t, float k)
    {
        t.Splutter = (ms.Awake ? 2 : 4) + rng.Next(4);
        float hard = (ms.Awake ? 1f : 0.55f) * (0.7f + 0.5f * Rand()), ml = Math.Min(t.Ml * 0.3f, 2.2f) * k;
        t.Ml = Math.Max(0f, t.Ml - ml);
        int n = (int)((12f + 12f * Rand()) * Math.Min(k, 1.6f));
        for (int i = 0; i < n; i++)
        {
            bool big = Rand() < 0.2f;
            var v = (t.F + Cone(big ? 0.35f : 0.55f)).normalized * ((big ? 0.8f + 0.9f * Rand() : 1.1f + 1.9f * Rand()) * hard);
            MouthDrop(ms.Body, t.M + t.F * 0.015f + t.R * ((Rand() - 0.5f) * 0.02f), v, big ? 0.003f + 0.002f * Rand() : 0.001f + 0.0013f * Rand(),
                      big ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Spray, ml * (big ? 2.2f : 0.7f) / n);
        }
        for (int i = t.Bubbles.Count - 1; i >= 0; i--) if (!t.Bubbles[i].Froth) t.Bubbles.RemoveAt(i);
        GurgleSound(t.M, true, 0.75f * hard * Math.Clamp(k, 0.5f, 1.4f), 1f);
        NoteBleeding(t.M);
        coughs[coughNext] = new Vector4(t.M.x, t.M.y, t.M.z, Time.time);
        coughFroth[coughNext] = Math.Max(0.5f, ms.Cough);
        coughNext = (coughNext + 1) % coughs.Length;
        spluttersSinceLog++;
    }

    // what the game itself says about the airway (its scales aren't known yet), and how well the mouth point fits
    private void LogChoke(MouthState ms, Throat t, float keeps)
    {
        string game = "not read";
        if (!chokeReadBroken)
            try
            {
                var inj = ms.Body.Injuries;
                game = $"aspirated {inj.aspirated:0.###} of {inj.aspirationCap:0.###}, airway open {inj.airwayOpen:0.##}, patency {inj.airwayPatency:0.##}, breath pace {inj.BreathPace:0.##}, style {inj.BreathStyle:0.##}";
            }
            catch (Exception e) { chokeReadBroken = true; game = "not readable: " + e.Message; }
        string skin = lips.TryGetValue(ms.Id, out var l) ? $"lips {l.Off * 1000f:0} mm in front of the mouth point ({l.How})" : "lips not looked for";
        Plugin.L.LogInfo($"Sanguine: body {ms.Id} chokes on blood: lungs/airway {ms.Cough:0.##}, {t.Ml:0.#} ml in the throat, face up {keeps:0.##}, awake {ms.Awake}; game: {game}; {skin}");
    }

    // How far the face is in front of the game's mouth point: the game's own skin there, else the head's
    // collider, else a usual face. Looked at every second.
    private readonly Dictionary<int, (float At, float Off, string How)> lips = new();
    private bool lipsBroken;
    private float LipsOut(RagdollBody b, Vector3 m, Vector3 f, float now)
    {
        int id = b.Id;
        if (lips.TryGetValue(id, out var l) && now - l.At < 1f && now >= l.At) return l.Off;
        if (lips.Count > 100) lips.Clear();
        float off = 0.05f;
        string how = "a guess", skin = "";
        if (!lipsBroken)
            try
            {
                var head = b.Head;
                var tissue = HumanoidTissue.Of(b);
                if (head != null && tissue != null)
                {
                    var from = m + f * 0.14f;
                    if (tissue.RestHit(head, from, f * -1f, true, out var rest, out _, out _, out _, out _, out _))
                    {
                        Vector3 at = HumanoidTissue.FromRest60(head, rest), d = at - m;
                        float o = Dot(d, f), side = (d - f * o).magnitude;
                        skin = $"skin {o * 1000f:0} mm out, {side * 1000f:0} beside, ";
                        if (IsFiniteV(at) && o > 0.005f && o < 0.11f && side < 0.035f) { off = o; how = "the game's skin"; }
                    }
                    else skin = "no skin met, ";
                }
            }
            catch (Exception e) { lipsBroken = true; Plugin.L.LogWarning($"Sanguine: can't ask for the skin at the lips (the collider has to do): {e.Message}"); }
        int layer = BloodDroplets.BodyLayer;
        if (layer > 0 && Physics.Raycast(m + f * 0.12f, f * -1f, out RaycastHit hit, 0.2f, 1 << layer, QueryTriggerInteraction.Ignore))
        {
            float o = 0.12f - hit.distance;
            skin += $"collider {o * 1000f:0} mm out";
            if (how == "a guess" && o > 0.02f && o < 0.09f) { off = o; how = "the head's collider"; }
        }
        else skin += "no collider";
        lips[id] = (now, off, $"{how}; {skin}");
        return off;
    }

    // in the drop mesh: the blood standing between the lips, and the bubbles on it
    private int AddBubbles(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        float now = Time.time;
        foreach (var t in throats.Values)
        {
            if (t.Ml < 0.5f && t.Bubbles.Count == 0) continue;
            var to = cam - t.M;
            float dist = to.magnitude;
            if (dist < 0.08f || dist > 15f) continue;
            var nrm = to / dist;
            if (drawn < dropCap && t.Ml > 1.5f)
            {
                // it heaves a little with the breath
                float full = Math.Clamp((t.Ml - 1.5f) / 5f, 0f, 1f), lift = t.Out ? 0.0012f * t.Deep : 0f;
                var a = t.R - nrm * Dot(t.R, nrm);
                float la = a.magnitude;
                for (int i = 0; la > 0.15f && i < MouthBlood.Length && drawn < dropCap; i++)
                {
                    var q = MouthBlood[i];
                    float s = i == 0 ? 0.65f + 0.35f * full : Math.Clamp(full * 2.2f - 0.25f * i, 0f, 1f);      // (it spreads as more comes up)
                    if (s < 0.2f) continue;
                    float w = q.W * s;
                    drawn = Bead(drawn, t.M + t.R * q.X + t.U * q.Y + t.F * (lift - 0.55f * w - Round(q.X, q.Y)), a / la, nrm, w + (q.L * s - w) * la, w, 0f);
                }
            }
            for (int i = 0; bubbleMat == null && i < t.Bubbles.Count && drawn < dropCap; i++)
            {
                var q = t.Bubbles[i];
                float s = Math.Clamp((now - q.Born) / q.Life, 0f, 1f);
                float r = q.Size * (q.Froth ? Math.Min(1f, s * 6f) * (s > 0.8f ? 1f - (s - 0.8f) * 3f : 1f) : 0.15f + 0.85f * MathF.Pow(s, 0.6f));
                if (r < dist * 0.0003f) continue;
                var p = t.M + t.R * q.X + t.U * q.Y + t.F * (q.Z * 0.6f + r * 0.2f - Round(q.X, q.Y));
                var a = Unit(Vector3.Cross(nrm, Vector3.up) + new Vector3(1e-4f, 0f, 0f));
                // (97: a big one swells and wobbles before it pops, as the sucking wound's)
                float wob = q.Froth ? 0f : 0.10f * MathF.Sin((now - q.Born) * (38f + 20f * q.Seed) + q.Seed * 6.3f) * (0.4f + 0.6f * s);
                drawn = Bead(drawn, p, a, nrm, r * (1f + wob), r * (1f - wob), 5.02f + 0.9f * q.Seed);
            }
            lx = Math.Min(lx, t.M.x - 0.04f); ly = Math.Min(ly, t.M.y - 0.04f); lz = Math.Min(lz, t.M.z - 0.04f);
            hx = Math.Max(hx, t.M.x + 0.04f); hy = Math.Max(hy, t.M.y + 0.04f); hz = Math.Max(hz, t.M.z + 0.04f);
        }
        return drawn;
    }
    // (98) the bubbles at choking mouths, as see-through films in the bubble mesh (FlowCore.Sucking.cs): big ones domes on the
    // blood between his lips, the froth's small ones packed and sitting on it
    private int ChokeBubbles(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        float now = Time.time;
        foreach (var t in throats.Values)
        {
            if (t.Bubbles.Count == 0) continue;
            var to = cam - t.M;
            float dist = to.magnitude;
            if (dist < 0.08f || dist > 15f || !float.IsFinite(dist)) continue;
            var nrm = to / dist;
            var a = Unit(Cross(nrm, Vector3.up) + new Vector3(1e-4f, 0f, 0f));
            for (int i = 0; i < t.Bubbles.Count && drawn < suckCap; i++)
            {
                var q = t.Bubbles[i];
                float s = Math.Clamp((now - q.Born) / q.Life, 0f, 1f);
                float r = q.Size * (q.Froth ? Math.Min(1f, s * 6f) * (s > 0.8f ? 1f - (s - 0.8f) * 3f : 1f) : 0.15f + 0.85f * MathF.Pow(s, 0.6f));
                if (r < dist * 0.0003f) continue;
                var p = t.M + t.R * q.X + t.U * q.Y + t.F * (q.Z * 0.6f + r * (q.Froth ? 0.4f : 0.05f) - Round(q.X, q.Y));
                float wob = q.Froth ? 0f : 0.10f * MathF.Sin((now - q.Born) * (38f + 20f * q.Seed) + q.Seed * 6.3f) * (0.4f + 0.6f * s);
                drawn = SuckBead(drawn, p, a, nrm, r * (1f + wob), r * (1f - wob), 5.02f + 0.9f * q.Seed);
            }
            lx = Math.Min(lx, t.M.x - 0.04f); ly = Math.Min(ly, t.M.y - 0.04f); lz = Math.Min(lz, t.M.z - 0.04f);
            hx = Math.Max(hx, t.M.x + 0.04f); hy = Math.Max(hy, t.M.y + 0.04f); hz = Math.Max(hz, t.M.z + 0.04f);
        }
        return drawn;
    }

    // how far the face falls back beside the mouth
    private static float Round(float x, float y) => x * x / 0.15f + y * y / 0.22f;
    // the blood round the mouth: the middle one between the lips, the others over them, the chin and the corners
    private static readonly (float X, float Y, float L, float W)[] MouthBlood = { (0f, 0f, 0.020f, 0.0095f), (-0.019f, -0.006f, 0.012f, 0.0080f), (0.021f, -0.004f, 0.011f, 0.0075f), (0.005f, -0.016f, 0.015f, 0.0085f), (-0.006f, 0.011f, 0.012f, 0.0065f), (0.012f, -0.025f, 0.008f, 0.0060f) };

    private readonly AudioClip[] gurgles = new AudioClip[Gurgle.Breaths + Gurgle.Coughs];
    private bool gurgleBroken;
    private int gurglesSinceLog;
    private void GurgleSound(Vector3 p, bool cough, float vol, float pitch)
    {
        float loud = Math.Clamp(Settings.ChokingSounds.Value, 0f, 2f);
        if (gurgleBroken || loud <= 0f) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx == null) return;
            int i = cough ? Gurgle.Breaths + rng.Next(Gurgle.Coughs) : rng.Next(Gurgle.Breaths);
            if (gurgles[i] == null)
            {
                var d = Gurgle.Make(i);
                var clip = AudioClip.Create("Sanguine gurgle " + i, d.Length, 1, Gurgle.Rate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(d), 0);
                gurgles[i] = clip;
            }
            // (105: ~60 % as loud and heard to 11 m, owner: "a bit too loud, they should be a little quieter")
            // (106: ~35 % of the first, heard to 8 m: owner, "gurgles seem just as loud" after 0.6)
            // (157: a third of that, heard to 6 m, and a setting of its own: owner, "the choking on blood is very loud")
            PlayHeard(fx, gurgles[i], p, Math.Clamp(vol * 0.12f, 0.01f, 0.13f) * loud, pitch * (0.92f + 0.16f * Rand()), 6f);
            gurglesSinceLog++;
        }
        catch (Exception e)
        {
            gurgleBroken = true;
            Plugin.L.LogWarning($"Sanguine: choking is silent in this game build: {e.Message}");
        }
    }

    private int Bead(int drawn, Vector3 p, Vector3 a, Vector3 nrm, float halfL, float halfW, float kind)
    {
        var b = Cross(nrm, a);
        float mL = halfL * DropMargin, mW = halfW * DropMargin;
        int o = drawn * 4;
        SetDropVertex(o,     p, a, b, -mL, -mW, nrm, -halfL, -halfW, kind);
        SetDropVertex(o + 1, p, a, b,  mL, -mW, nrm,  halfL, -halfW, kind);
        SetDropVertex(o + 2, p, a, b,  mL,  mW, nrm,  halfL,  halfW, kind);
        SetDropVertex(o + 3, p, a, b, -mL,  mW, nrm, -halfL,  halfW, kind);
        return drawn + 1;
    }

    private void ClearChoke() { throats.Clear(); lips.Clear(); }

    private string ChokeStatus()
    {
        int n = 0;
        foreach (var t in throats.Values) if (t.Choking) n++;
        string s = $"choking {n} (bubbles {bubblesSinceLog}, splutters {spluttersSinceLog}, gurgles heard {gurglesSinceLog})";
        gurglesSinceLog = 0;
        bubblesSinceLog = spluttersSinceLog = 0;
        return s;
    }
}