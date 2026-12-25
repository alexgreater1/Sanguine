using System;
using System.Collections.Generic;
using System.Threading.Tasks;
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
/// (96) Sucking chest wounds (owner's pick from my list): a hole through his chest wall over a lung, while he still breathes,
/// draws air in with each breath in and blows it back out through the blood standing in it with each breath out. Breath in:
/// a wet hiss with a thin whistle (Suck.cs), the blood in the hole drawn down, the froth on it sucked in. Breath out: pink
/// froth and bigger bubbles come up out of it and burst (specks), the blood in it heaves up and runs over its lower edge;
/// awake he now and then sputters a spray out of it. Our own holes (FlowCore.Open.cs) and the game's own bullet holes alike
/// (one bullet opens no hole of ours). The game is told that lung collapsed (once a side: he coughs and chokes on it). The
/// same breaths as his choking (FlowCore.Choke.cs) when he chokes, else breaths of the same kind of its own.
/// The bubbles are beads of the drop shader (uv2.x 5..6, as his choking's) in a mesh of their own at queue 2504: in our holes
/// they must come after the pit (2502), which puts the depth back and draws the hole's inside over whatever was there. Past
/// 2500 Unity gives them no sun shadow: _CFSunVis (FlowCore.Sun.cs) as on our wounds.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Sucker
    {
        public RagdollBody B; public IntPtr Body; public int Id;
        public OpenWound Hole;                               // ours; null: the game's own bullet hole
        public HitZone Zone; public Transform T; public int Chain;
        public Vector3 Rest, RestN, LocalP, LocalN; public float R, Drawn, SyncAt;      // the game's: where (rest space), how wide, how deep it draws it; where on its part
        public Vector3 P, N, C, A1, A2, Up, Low;             // now (world): its mouth, the way out, where the bubbles come up (round C in A1, A2; rising along Up), its lowest edge
        public float Disc, Wide, Deep = 0.02f;
        public bool Shown, Gone;
        public float Sun = 1f, SunWant = 1f, SunAt;
        public bool Pressed; public string PressedOn; public float PressAt;
        public float BubbleAcc, SpillAcc;
        public readonly List<SuckBubble> Bubbles = new();
    }
    private struct SuckBubble { public float X, Y, Z, Size, Born, Life, Seed; public bool Big; }
    private sealed class Breather
    {
        public RagdollBody B; public IntPtr Body; public int Id;
        public float Phase, Period = 2f, Deep = 1f, Last = 1f, PollAt;
        public bool Out, WasOut, Alive, Awake;
        public int Edge, Sputter = 3;
        public readonly bool[] Told = new bool[2];
    }
    private readonly List<Sucker> suckers = new();
    private readonly Dictionary<int, Breather> breathers = new();
    private readonly List<(Vector3 At, Vector3 N, float R, int Chain, GameWound C)> suckBuf = new();
    private readonly List<int> breatherGone = new();
    private float suckFindAt, suckSunShown = -1f;
    private bool suckBroken;
    private int suckLogs, suckMadeSinceLog, suckBreathsSinceLog, suckBubblesSinceLog, suckSpecksSinceLog, suckSoundsSinceLog, suckLungsSinceLog, suckPressedSinceLog, suckSputtersSinceLog;
    private float suckSpilledSinceLog;
    private const int MaxSuckers = 10;

    private static float SuckK => Math.Clamp(Settings.Gore(Settings.SuckingChest), 0f, 3f);

    private void UpdateSucking(float dt, float now)
    {
        float k = SuckK;
        if (k <= 0f || suckBroken)
        {
            if (suckers.Count > 0 || breathers.Count > 0) ClearSucking();
            // (98: the choking mouths' bubbles are drawn with the same mesh)
            if (!suckBroken && bubbleMat != null) { try { DrawSucking(); } catch { HideSucking(); } }
            return;
        }
        try
        {
            if (now >= suckFindAt || now < suckFindAt - 1f) { suckFindAt = now + 0.5f; FindSuckers(now); }
            if (suckers.Count == 0) { DrawSucking(); return; }
            if (dt > 1e-5f)
            {
                float h = Math.Min(dt, 0.1f);
                bool theirs = false;
                foreach (var s in suckers) if (s.Hole == null) { theirs = true; break; }
                if (theirs) UpdateSun(now);
                foreach (var br in breathers.Values) StepBreath(br, h, now);
                for (int i = suckers.Count - 1; i >= 0; i--)
                {
                    var s = suckers[i];
                    if (!breathers.TryGetValue(s.Id, out var br) || !StepSucker(s, br, h, now, k)) DropSucker(i);
                }
                BreathEdges(now, k);
            }
            DrawSucking();
        }
        catch (Exception e)
        {
            suckBroken = true;
            ClearSucking();
            Plugin.L.LogWarning($"Sanguine: sucking chest wounds are off (they failed): {e}");
        }
    }

    // ---------------------------------------------------------------- which holes suck

    private void FindSuckers(float now)
    {
        ReadOrganPlaces(now);
        foreach (var s in suckers) s.Gone = true;
        // ours (FlowCore.Open.cs): deep enough to go through his chest wall (a gash deeper), or where a round went out of him
        foreach (var o in opens)
        {
            var r = o.Rim;
            if (r == null || !r.Wound || o.Into != null || o.B == null || o.B.WasCollected || o.Zone == null || o.Zone.Region != BodyRegion.Chest) continue;
            if (o.Kind == 6 || o.Kind == 8 || r.JawGap || r.Bone == null) continue;
            if (!(o.Kind == 7 || r.Deep >= (o.Gash ? 0.035f : 0.025f))) continue;
            var br = BreatherOf(o.B, now);
            if (!(br.Alive || br.Last > 0f)) continue;
            Sucker s = null;
            foreach (var q in suckers) if (q.Hole == o) { s = q; break; }
            if (s == null)
            {
                if (suckers.Count >= MaxSuckers || SuckersOn(o.Id) >= 4) continue;
                var to = new Pose3(r.Bone.localToWorldMatrix);
                Vector3 n = Unit(to.Way(r.Out)), inner = to.Point(r.At) - n * Math.Min(r.Deep, 0.05f);
                if (!OverLung(o.B, inner, out float off)) continue;
                s = new Sucker { B = o.B, Body = o.Body, Id = o.Id, Hole = o, Zone = o.Zone, Sun = r.Sun, SunWant = r.Sun, PressAt = now + 0.1f };
                suckers.Add(s);
                suckMadeSinceLog++;
                NewSucker(s, br, inner, off, $"{o.Zone.name} hole of ours ({r.Wide * 200f:0.0} cm wide, {r.Deep * 100f:0.0} cm deep{(o.Kind == 7 ? ", where a round went out" : o.Gash ? ", a gash" : "")})");
            }
            s.Gone = false;
        }
        // the game's own bullet holes in his chest, where none of ours is
        int playerLayer = BloodDroplets.PlayerLayer;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            int id = b.Id;
            bool alive;
            if (breathers.TryGetValue(id, out var known) && known.Body == b.Pointer) alive = known.Alive || known.Last > 0f;
            else
            {
                try { var inj = b.Injuries; alive = !b.Dead && inj != null && inj.Rhythm != HeartRhythm.Asystole; }
                catch { alive = false; }
            }
            if (!alive) continue;
            try { var go = b.gameObject; if (go == null || (playerLayer > 0 && go.layer == playerLayer)) continue; } catch { continue; }
            var t = HumanoidTissue.Of(b);
            var items = GameWounds.Of(t);
            if (!items.There) continue;
            int n = items.Count;
            suckBuf.Clear();
            for (int i = 0; i < n; i++)
            {
                var c = items[i];
                float rad = c.Radius;
                if (!(rad >= 0.0045f && rad <= 0.06f)) continue;
                if (c.Look.x > 2.5f && c.Look.x < 3.5f) continue;            // a blade's cut: through his skin, not into his chest
                Vector3 rest = c.Rest;
                if (IsQuiet(id, rest)) continue;                              // (a blunt blow's, made small: FlowCore.Crush.cs)
                int near = -1;
                for (int j = 0; j < suckBuf.Count; j++) if (suckBuf[j].Chain == c.Chain && (suckBuf[j].At - rest).sqrMagnitude < 0.03f * 0.03f) { near = j; break; }
                if (near >= 0) { if (suckBuf[near].R < rad) suckBuf[near] = (rest, c.Normal, rad, c.Chain, c); continue; }
                suckBuf.Add((rest, c.Normal, rad, c.Chain, c));
            }
            if (suckBuf.Count == 0) continue;
            suckBuf.Sort((x, y) => y.R.CompareTo(x.R));
            foreach (var h in suckBuf)
            {
                bool ours = false;
                foreach (var q in opens) if (q.Id == id && q.Body == b.Pointer && q.Chain == h.Chain && q.Rim != null && Covers(q, h.At, 0.02f)) { ours = true; break; }
                if (ours) continue;
                Sucker s = null;
                foreach (var q in suckers) if (q.Hole == null && q.Id == id && q.Body == b.Pointer && q.Chain == h.Chain && (q.Rest - h.At).sqrMagnitude < 0.03f * 0.03f) { s = q; break; }
                if (s != null)
                {
                    // (grown, or another beside it now the biggest: the same hole)
                    if (s.R != h.R || (s.Rest - h.At).sqrMagnitude > 1e-6f) { s.Rest = h.At; s.RestN = h.N; s.R = h.R; s.SyncAt = 0f; }
                    s.Gone = false;
                    continue;
                }
                if (suckers.Count >= MaxSuckers || SuckersOn(id) >= 4) break;
                var zone = ZoneFor(b, h.C);
                if (zone == null || zone.Region != BodyRegion.Chest) continue;
                s = new Sucker { B = b, Body = b.Pointer, Id = id, Zone = zone, T = zone.transform, Chain = h.Chain, Rest = h.At, RestN = h.N, R = h.R, PressAt = now + 0.1f };
                if (!SyncCrater(s, now)) continue;
                Vector3 p = s.T.TransformPoint(s.LocalP), nw = Unit(s.T.TransformDirection(s.LocalN));
                Vector3 inner = p - nw * Math.Min(s.Drawn + 0.01f, 0.05f);
                if (!OverLung(b, inner, out float off)) continue;
                suckers.Add(s);
                suckMadeSinceLog++;
                var br = BreatherOf(b, now);
                s.Sun = s.SunWant = SunReaching(p, nw, s.Drawn);
                NewSucker(s, br, inner, off, $"chest: the game's own bullet hole ({h.R * 200f:0.0} cm wide, drawn {s.Drawn * 100f:0.0} cm deep)");
            }
        }
        // gone (his last breath out, the hole closed or taken into another): no more bubbles; dropped once those are gone
        for (int i = suckers.Count - 1; i >= 0; i--) if (suckers[i].Gone && suckers[i].Bubbles.Count == 0) DropSucker(i);
        breatherGone.Clear();
        foreach (var kv in breathers)
        {
            bool used = false;
            foreach (var s in suckers) if (s.Id == kv.Key) { used = true; break; }
            if (!used) breatherGone.Add(kv.Key);
        }
        foreach (int id in breatherGone) breathers.Remove(id);
    }

    private int SuckersOn(int id)
    {
        int n = 0;
        foreach (var s in suckers) if (s.Id == id) n++;
        return n;
    }

    // over one of his lungs (the game's own places of them, else a guess)
    private bool OverLung(RagdollBody b, Vector3 at, out float off)
    {
        off = float.MaxValue;
        if (!Trunk(b, out TrunkFrame f)) return false;
        off = Math.Min((OrganAt(b, OrganKind.LungL, f) - at).magnitude, (OrganAt(b, OrganKind.LungR, f) - at).magnitude);
        return off <= 0.165f;
    }

    private void NewSucker(Sucker s, Breather br, Vector3 inner, float off, string what)
    {
        // the game: that lung collapses (he coughs, chokes on it: FlowCore.Mouth.cs, FlowCore.Choke.cs)
        bool told = TellLung(s.B, br.Told, inner, out int side);
        if (told) suckLungsSinceLog++;
        if (!Settings.DebugLog.Value || suckLogs >= 12) return;
        suckLogs++;
        string lung = side == 0 ? "left" : side == 1 ? "right" : "?";
        Plugin.L.LogInfo($"Sanguine: body {s.Id}'s {what} SUCKS AIR: over his lungs ({off * 100f:0} cm from the nearer one), he {(br.Alive ? br.Awake ? "breathes, awake" : "breathes, out cold" : "is breathing his last")}; " +
                         (side < 0 ? "the game has no lungs to tell" : told ? $"his {lung} lung collapsed in the game" : $"his {lung} lung already hit in the game"));
    }

    // where the game's own bullet hole is now (carried with its part between looks)
    private bool SyncCrater(Sucker s, float now)
    {
        s.SyncAt = now + 0.9f + 0.2f * Rand();
        try
        {
            if (s.Zone == null || s.T == null) return false;
            Vector3 p = HumanoidTissue.FromRest60(s.Zone, s.Rest);
            Vector3 n = (Vector3)HumanoidTissue.FromRest60(s.Zone, s.Rest + s.RestN * 0.05f) - p;
            if (!IsFiniteV(p) || !IsFiniteV(n) || n.sqrMagnitude < 1e-8f) return false;
            s.LocalP = s.T.InverseTransformPoint(p);
            s.LocalN = s.T.InverseTransformDirection(Unit(n));
            var t = HumanoidTissue.Of(s.B);
            if (t != null)
            {
                float d = t.DrawnAtRest60(s.Chain, s.Rest);
                if (float.IsFinite(d)) s.Drawn = Math.Clamp(d, 0f, 0.06f);
            }
            return true;
        }
        catch { return false; }
    }

    // ---------------------------------------------------------------- his breaths

    private Breather BreatherOf(RagdollBody b, float now)
    {
        int id = b.Id;
        if (!breathers.TryGetValue(id, out var br) || br.Body != b.Pointer)
        {
            breathers[id] = br = new Breather { B = b, Body = b.Pointer, Id = id, Phase = Rand(), Sputter = 2 + rng.Next(3) };
            PollBreather(br, now);
        }
        return br;
    }

    private static void PollBreather(Breather br, float now)
    {
        br.PollAt = now + 0.25f;
        bool alive = false, awake = false;
        try
        {
            var b = br.B;
            if (b != null && !b.WasCollected)
            {
                var inj = b.Injuries;
                alive = !b.Dead && inj != null && inj.Rhythm != HeartRhythm.Asystole;
                var motor = b.Motor;
                awake = alive && motor != null && motor.Conscious;
            }
        }
        catch { }
        br.Alive = alive;
        br.Awake = awake;
    }

    private void StepBreath(Breather br, float dt, float now)
    {
        br.Edge = 0;
        if (br.B == null || br.B.WasCollected) return;
        if (now >= br.PollAt || now < br.PollAt - 1f) PollBreather(br, now);
        // (with death the last breath runs out and nothing follows)
        br.Last = br.Alive ? 1f : Math.Max(0f, br.Last - dt / 3.5f);
        if (throats.TryGetValue(br.Id, out var t) && now - t.Seen < 0.5f && now >= t.Seen)
        {
            // he chokes: the same breaths
            br.Phase = t.Phase; br.Out = t.Out; br.Deep = t.Deep; br.Period = t.Period;
        }
        else if (br.Alive || br.Last > 0f && br.Out)
        {
            br.Phase += dt / br.Period;
            if (br.Phase >= 1f)
            {
                br.Phase -= 1f;
                br.Period = br.Awake ? 1.15f + 0.8f * Rand() : 2.3f + 1.6f * Rand();
                br.Deep = br.Awake ? 0.7f + 0.3f * Rand() : 0.35f + 0.3f * Rand();
            }
            br.Out = br.Phase >= 0.42f;
        }
        if (br.Out != br.WasOut)
        {
            br.Edge = br.Out ? 1 : -1;
            br.WasOut = br.Out;
            if (br.Out) suckBreathsSinceLog++;
        }
    }

    // ---------------------------------------------------------------- each hole

    // false: it goes now
    private bool StepSucker(Sucker s, Breather br, float dt, float now, float k)
    {
        var b = s.B;
        if (b == null || b.WasCollected) return false;
        if (s.Hole != null && (s.Hole.Rim == null || !opens.Contains(s.Hole))) return false;
        s.Shown = PoseSucker(s, dt, now);
        if (!s.Shown) { s.Bubbles.Clear(); return !s.Gone; }
        bool breathes = (br.Alive || br.Last > 0f) && !s.Gone;
        float ph = br.Phase, amp = br.Deep * br.Last;
        float swing = !breathes ? 0f : br.Out ? MathF.Sin(MathF.PI * Math.Clamp((ph - 0.42f) / 0.58f, 0f, 1f)) : -MathF.Sin(MathF.PI * Math.Clamp(ph / 0.42f, 0f, 1f));
        // pressed shut (he lies on it, it is against a wall or someone): nothing goes in or out
        if (now >= s.PressAt || now < s.PressAt - 2f)
        {
            s.PressAt = now + 0.45f + 0.1f * Rand();
            bool was = s.Pressed;
            s.Pressed = Pressed(b, s.P, s.N, Math.Max(s.Wide, 0.015f), out s.PressedOn);
            if (s.Pressed && !was) suckPressedSinceLog++;
        }
        float flow = s.Pressed ? 0f : swing * amp;           // + out, - in
        // the blood in our hole: lifted as he breathes out, drawn down as he breathes in
        var r = s.Hole?.Rim;
        if (r != null)
        {
            if (breathes && r.Blood < 0.3f) { r.Blood = 0.3f; r.BloodAt = now; }
            r.Heave = 0.16f * Math.Clamp(k, 0.5f, 1.5f) * flow;
        }
        // breath out: froth and bubbles up out of it
        if (flow > 0.02f)
        {
            float o = Math.Clamp((ph - 0.42f) / 0.58f, 0f, 1f);
            float sc = Math.Clamp(s.Wide / 0.03f, 0.5f, 1.3f);
            s.BubbleAcc += dt * (14f + 45f * MathF.Sin(MathF.PI * o)) * amp * k * Math.Clamp(s.Wide / 0.03f, 0.4f, 2f);
            while (s.BubbleAcc >= 1f)
            {
                s.BubbleAcc -= 1f;
                if (s.Bubbles.Count >= 90) continue;
                bool big = Rand() >= 0.75f;
                float a = Rand() * 6.2831853f, rr = MathF.Sqrt(Rand()) * (big ? 0.6f : 0.95f);
                float size = big ? Math.Min((0.003f + 0.005f * Rand() * br.Deep) * sc, 0.45f * s.Wide) : (0.0008f + 0.0016f * Rand() * Rand()) * sc;
                float bx = MathF.Cos(a) * rr, by = MathF.Sin(a) * rr, bz = big ? 0f : 0.0008f * Rand();
                if (!big) FrothBeside(s, ref bx, ref by, ref bz, size);
                s.Bubbles.Add(new SuckBubble
                {
                    X = bx, Y = by, Z = bz, Size = size, Born = now,
                    Life = big ? 0.25f + 0.5f * Rand() : 0.8f + 2f * Rand(), Seed = Rand(), Big = big
                });
                suckBubblesSinceLog++;
            }
        }
        else s.BubbleAcc = 0f;
        // breath in: the froth drawn back in (towards the middle and down), the big ones gone at once
        float pull = flow < -0.02f ? -flow : 0f;
        for (int i = s.Bubbles.Count - 1; i >= 0; i--)
        {
            var q = s.Bubbles[i];
            if (pull > 0f)
            {
                if (q.Big) { s.Bubbles.RemoveAt(i); continue; }
                float f = MathF.Exp(-dt * 3f * pull);
                q.X *= f; q.Y *= f; q.Z -= dt * 0.012f * pull;
                if (q.Z < -0.006f) { s.Bubbles.RemoveAt(i); continue; }
            }
            else if (!q.Big && flow > 0f) q.Z = Math.Min(q.Z + dt * 0.003f * flow, 0.01f);      // (heaped up a little as more comes)
            s.Bubbles[i] = q;
            if (now - q.Born < q.Life && now >= q.Born) continue;
            s.Bubbles.RemoveAt(i);
            if (!q.Big || Rand() < 0.35f) continue;
            // burst: a few specks off its skin
            var at = BubbleAt(s, q, q.Size);
            int n = 1 + rng.Next(3);
            for (int j = 0; j < n; j++)
            {
                var v = (s.Up * (0.4f + 0.6f * Rand()) + Cone(0.5f)) * (0.5f + 0.8f * Rand());
                SuckDrop(at, v, 0.0012f + 0.0012f * Rand(), BloodDroplets.Kind.Spray, 0.004f + 0.006f * Rand());
                suckSpecksSinceLog++;
            }
        }
        // what it pushes out runs over its lower edge (ours: when full, or it faces sideways; the game's: a little ooze)
        if (flow > 0.1f)
        {
            bool full = r == null || r.Blood + r.Heave > 0.92f || s.N.y < 0.35f;
            if (full)
            {
                s.SpillAcc += dt * (r != null ? 2f + 3f * flow : 0.8f + 1.5f * flow) * k;
                while (s.SpillAcc >= 1f)
                {
                    s.SpillAcc -= 1f;
                    float ml = r != null ? 0.2f + 0.4f * Rand() : 0.08f + 0.12f * Rand();
                    var v = s.N * (0.1f + 0.15f * Rand() * flow) + Cone(0.06f);
                    SuckDrop(s.Low + s.N * 0.003f, v, r != null ? 0.0025f + 0.0015f * Rand() : 0.002f + 0.001f * Rand(), BloodDroplets.Kind.Drip, ml);
                    suckSpilledSinceLog += ml;
                    NoteBleeding(s.Low);
                }
            }
        }
        else s.SpillAcc = Math.Min(s.SpillAcc, 0.5f);
        return !(s.Gone && s.Bubbles.Count == 0);
    }

    // where its mouth is now, the way out of it, where the bubbles come up
    private bool PoseSucker(Sucker s, float dt, float now)
    {
        if (s.Hole != null)
        {
            var r = s.Hole.Rim;
            if (r == null || r.Bone == null || r.Go == null || !r.Go.activeSelf || r.EdgeAt == null || r.EdgeAt.Count == 0) return false;
            var to = new Pose3(r.Bone.localToWorldMatrix);
            Vector3 sum = default, low = default;
            int n = 0;
            for (int i = 0; i < r.EdgeAt.Count; i++)
            {
                var q = EdgeOnHim(r, i);
                if (!IsFiniteV(q)) continue;
                sum += q;
                if (n == 0 || q.y < low.y) low = q;
                n++;
            }
            if (n == 0) return false;
            s.P = sum / n; s.Low = low;
            s.N = Unit(to.Way(r.Out));
            Vector3 floor = to.Point(r.At - r.Out * r.Deep);
            float d = Math.Max(Dot(s.P - floor, s.N), 0.01f);
            s.Deep = d; s.Wide = Math.Max(r.Wide, 0.01f);
            float level = PoolIn(r);
            if (float.IsFinite(level) && s.N.y > 0.2f)
            {
                // on the blood standing in it: a level disc, narrower the deeper down the hole it lies
                float down = Math.Clamp((s.P.y - level) / s.N.y, 0f, 0.85f * d);
                s.C = s.P - s.N * down;
                s.Up = new Vector3(0f, 1f, 0f);
                s.Disc = 0.85f * s.Wide * MathF.Sqrt(Math.Max(0.05f, 1f - down / d));
            }
            else
            {
                s.C = s.P - s.N * 0.004f;
                s.Up = s.N;
                s.Disc = 0.7f * s.Wide;
            }
            s.Sun = r.Sun;
        }
        else
        {
            if (s.Zone == null || s.T == null) return false;
            if ((now >= s.SyncAt || now < s.SyncAt - 2f) && !SyncCrater(s, now)) return false;
            s.P = s.T.TransformPoint(s.LocalP);
            s.N = Unit(s.T.TransformDirection(s.LocalN));
            s.Wide = s.R; s.Deep = Math.Max(s.Drawn, 0.004f);
            // (in the game's dent, part way down it)
            s.C = s.P - s.N * (0.55f * s.Drawn);
            s.Up = s.N;
            s.Disc = 0.65f * s.R;
            Vector3 dn = new Vector3(0f, -1f, 0f) + s.N * s.N.y;      // down along his skin
            s.Low = s.P + (dn.sqrMagnitude > 1e-4f ? Unit(dn) * (0.8f * s.R) : default);
            if (now >= s.SunAt || now < s.SunAt - 1f) { s.SunAt = now + 0.22f + 0.06f * Rand(); s.SunWant = SunReaching(s.P, s.N, s.Drawn); }
            s.Sun += (s.SunWant - s.Sun) * (1f - MathF.Exp(-Math.Max(dt, 0f) / 0.15f));
        }
        if (!IsFiniteV(s.P) || !IsFiniteV(s.C) || !IsFiniteV(s.N) || s.N.sqrMagnitude < 0.5f) return false;
        s.A1 = Unit(Cross(s.Up, MathF.Abs(s.Up.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f)));
        s.A2 = Cross(s.Up, s.A1);
        return true;
    }

    // (98: a big one is a dome on the blood, its middle at the surface, the half under it hidden by the blood; the froth's small
    // ones sit on one another, mostly out of it)
    private static Vector3 BubbleAt(Sucker s, SuckBubble q, float r) => s.C + s.A1 * (q.X * s.Disc) + s.A2 * (q.Y * s.Disc) + s.Up * (q.Z + r * (q.Big ? 0.04f : 0.45f));

    // (98) froth comes up as foam: a new small bubble mostly beside one already there, touching it
    private void FrothBeside(Sucker s, ref float x, ref float y, ref float z, float size)
    {
        if (s.Bubbles.Count == 0 || Rand() < 0.3f || s.Disc < 1e-4f) return;
        var o = s.Bubbles[rng.Next(s.Bubbles.Count)];
        if (o.Big) return;
        float a = Rand() * 6.2831853f, d = (o.Size + size) * (0.85f + 0.2f * Rand()) / s.Disc;
        float nx = o.X + MathF.Cos(a) * d, ny = o.Y + MathF.Sin(a) * d;
        if (nx * nx + ny * ny > 1.1f) return;
        x = nx; y = ny;
        z = Math.Max(z, o.Z + (Rand() < 0.25f ? o.Size * 0.9f : 0f));      // (now and then on top of it)
    }

    // once a breath for each body: its sound (its biggest hole that isn't pressed shut), and awake now and then a sputter
    private void BreathEdges(float now, float k)
    {
        foreach (var br in breathers.Values)
        {
            if (br.Edge == 0) continue;
            Sucker most = null;
            foreach (var s in suckers) if (s.Id == br.Id && s.Shown && !s.Pressed && !s.Gone && (most == null || s.Wide > most.Wide)) most = s;
            if (most == null) continue;
            float last = br.Deep * br.Last;
            if (last < 0.05f) continue;
            // (97: owner, "too loud, it should be toned down a bit": was 0.25-0.55)
            float vol = (0.10f + 0.12f * Math.Clamp(most.Wide / 0.05f, 0f, 1f)) * last * Math.Clamp(k, 0.5f, 1.4f);
            float pitch = (1.15f - Math.Clamp(most.Wide / 0.08f, 0f, 0.35f)) * (br.Awake ? 1f : 0.88f);
            SuckSound(most.C, br.Edge < 0, vol, pitch);
            if (br.Edge > 0 && br.Awake && --br.Sputter <= 0)
            {
                // he coughs it out through the hole: a spray of blood and froth
                br.Sputter = 3 + rng.Next(4);
                suckSputtersSinceLog++;
                int n = 4 + rng.Next(7);
                for (int i = 0; i < n; i++)
                {
                    var v = Unit(most.Up * 1.2f + most.N + Cone(0.7f)) * ((0.8f + 1.2f * Rand()) * Math.Clamp(k, 0.5f, 1.5f));
                    SuckDrop(most.C + most.Up * 0.004f, v, 0.001f + 0.0015f * Rand(), BloodDroplets.Kind.Spray, 0.03f + 0.05f * Rand());
                }
                for (int i = 0; i < 12 && most.Bubbles.Count < 90; i++)
                {
                    float a = Rand() * 6.2831853f, rr = MathF.Sqrt(Rand()) * 0.9f, size = (0.0009f + 0.0018f * Rand() * Rand()) * Math.Clamp(most.Wide / 0.03f, 0.5f, 1.3f);
                    float bx = MathF.Cos(a) * rr, by = MathF.Sin(a) * rr, bz = 0.0005f;
                    FrothBeside(most, ref bx, ref by, ref bz, size);
                    most.Bubbles.Add(new SuckBubble { X = bx, Y = by, Z = bz, Size = size, Born = now, Life = 0.6f + 1.4f * Rand(), Seed = Rand() });
                }
                NoteBleeding(most.C);
            }
        }
    }

    // a drop of what comes out of it; when none can fly, the blood goes straight to the floor below
    private void SuckDrop(Vector3 at, Vector3 v, float d, BloodDroplets.Kind kind, float ml)
    {
        if (ml <= 0f || !IsFiniteV(at)) return;
        if (FlyBudget() && Droplets.Launch(at, v, d, kind, ml)) { TrackDrop(at, v, ml); return; }
        if (ml > 0.05f) DropToFloor(at + v * 0.05f, ml);
    }

    private void DropSucker(int i)
    {
        var s = suckers[i];
        var r = s.Hole?.Rim;
        if (r != null && r.Heave != 0f) { r.Heave = 0f; r.Redo = true; }
        suckers.RemoveAt(i);
    }

    // ---------------------------------------------------------------- the bubbles, drawn

    private Material suckMat;
    private GameObject suckGo;
    private MeshRenderer suckMr;
    private Mesh suckMesh;
    private int suckCap, suckInMesh;
    private bool suckShown;
    private Il2CppStructArray<UnityEngine.Vector3> suckPosIl, suckNorIl;
    private Il2CppStructArray<UnityEngine.Vector4> suckTanIl;
    private Il2CppStructArray<UnityEngine.Vector2> suckUvIl, suckUv2Il;
    private Vector3[] sPos, sNor;
    private Vector4[] sTan;
    private Vector2[] sUv, sUv2;

    // (98) the bubble film shader (CarlFlowBubble): see-through, drawn after everything solid; the choking mouths' bubbles go here too
    private Material bubbleMat;
    private int bubblesDrawnSinceLog;

    private void DrawSucking()
    {
        int need = 0;
        foreach (var s in suckers) if (s.Shown) need += s.Bubbles.Count;
        if (bubbleMat != null) foreach (var t in throats.Values) need += t.Bubbles.Count;
        if (need == 0 || !CameraPos(out Vector3 cam) || !EnsureSuckMesh(need)) { HideSucking(); return; }
        float now = Time.time, sun = 1f, nearest = float.MaxValue;
        float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue, hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
        int drawn = 0;
        foreach (var s in suckers)
        {
            if (!s.Shown || s.Bubbles.Count == 0) continue;
            var toCam = cam - s.C;
            float dist = toCam.magnitude;
            if (dist < 0.05f || dist > 15f || !float.IsFinite(dist)) continue;
            var nrm = toCam / dist;
            if (dist < nearest) { nearest = dist; sun = s.Sun; }
            var a = Unit(Cross(nrm, new Vector3(0f, 1f, 0f)) + new Vector3(1e-4f, 0f, 0f));
            for (int i = 0; i < s.Bubbles.Count && drawn < suckCap; i++)
            {
                var q = s.Bubbles[i];
                float t = Math.Clamp((now - q.Born) / q.Life, 0f, 1f);
                // (97: a big one swells as the air pushes into it, wobbling, and pops at its fullest; the froth's small ones
                // come up quickly and settle a little before they go)
                float r = q.Size * (q.Big ? 0.15f + 0.85f * MathF.Pow(t, 0.6f) : Math.Min(1f, t * 6f) * (t > 0.8f ? 1f - (t - 0.8f) * 3f : 1f));
                if (r < dist * 0.0003f) continue;
                float wob = q.Big ? 0.10f * MathF.Sin((now - q.Born) * (38f + 20f * q.Seed) + q.Seed * 6.3f) * (0.4f + 0.6f * t) : 0f;
                drawn = SuckBead(drawn, BubbleAt(s, q, r), a, nrm, r * (1f + wob), r * (1f - wob), 5.02f + 0.9f * q.Seed);
            }
            lx = Math.Min(lx, s.C.x - 0.08f); ly = Math.Min(ly, s.C.y - 0.08f); lz = Math.Min(lz, s.C.z - 0.08f);
            hx = Math.Max(hx, s.C.x + 0.08f); hy = Math.Max(hy, s.C.y + 0.08f); hz = Math.Max(hz, s.C.z + 0.08f);
        }
        if (bubbleMat != null) drawn = ChokeBubbles(cam, drawn, ref lx, ref ly, ref lz, ref hx, ref hy, ref hz);
        if (drawn == 0) { HideSucking(); return; }
        bubblesDrawnSinceLog += drawn;
        // quads used last time and not now: collapsed to nothing
        var corner = new Vector3(lx, ly, lz);
        int used = Math.Max(drawn, Math.Min(suckInMesh, suckCap));
        for (int q = drawn * 4; q < used * 4; q++) { sPos[q] = corner; sUv[q] = default; }
        CopyIn(sPos, suckPosIl, used * 4);
        CopyIn(sNor, suckNorIl, used * 4);
        CopyIn(sTan, suckTanIl, used * 4);
        CopyIn(sUv, suckUvIl, used * 4);
        CopyIn(sUv2, suckUv2Il, used * 4);
        suckInMesh = drawn;
        suckMesh.vertices = suckPosIl;
        suckMesh.normals = suckNorIl;
        suckMesh.tangents = suckTanIl;
        suckMesh.uv = suckUvIl;
        suckMesh.uv2 = suckUv2Il;
        suckMesh.bounds = new Bounds(new Vector3((lx + hx) * 0.5f, (ly + hy) * 0.5f, (lz + hz) * 0.5f), new Vector3(hx - lx + 0.1f, hy - ly + 0.1f, hz - lz + 0.1f));
        // (past 2500 Unity gives it no sun shadow: the nearest hole's share of the sun, FlowCore.Sun.cs)
        if (MathF.Abs(sun - suckSunShown) > 0.02f) { suckSunShown = sun; suckMat.SetVector(Id("_CFSunVis"), new Vector4(sun, 1f, 0f, 0f)); }
        if (!suckShown) { suckGo.SetActive(true); suckShown = true; }
    }

    private int SuckBead(int drawn, Vector3 p, Vector3 a, Vector3 nrm, float halfL, float halfW, float kind)
    {
        var b = Cross(nrm, a);
        float mL = halfL * DropMargin, mW = halfW * DropMargin;
        int o = drawn * 4;
        SuckVertex(o,     p, a, b, -mL, -mW, nrm, -halfL, -halfW, kind);
        SuckVertex(o + 1, p, a, b,  mL, -mW, nrm,  halfL, -halfW, kind);
        SuckVertex(o + 2, p, a, b,  mL,  mW, nrm,  halfL,  halfW, kind);
        SuckVertex(o + 3, p, a, b, -mL,  mW, nrm, -halfL,  halfW, kind);
        return drawn + 1;
    }

    private void SuckVertex(int i, Vector3 p, Vector3 a, Vector3 b, float along, float across, Vector3 nrm, float u, float v, float kind)
    {
        sPos[i] = new Vector3(p.x + a.x * along + b.x * across, p.y + a.y * along + b.y * across, p.z + a.z * along + b.z * across);
        sNor[i] = nrm;
        sTan[i] = new Vector4(a.x, a.y, a.z, 1f);
        sUv[i] = new Vector2(u, v);
        sUv2[i] = new Vector2(kind, 0f);
    }

    private bool EnsureSuckMesh(int n)
    {
        if ((dropMat == null && bubbleMat == null) || root == null) return false;
        // (98: the bubble film shader; else the drop shader's beads. The blood's colour and the like are global, so a copy has them too)
        if (suckMat == null) suckMat = bubbleMat != null ? new Material(bubbleMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 } : new Material(dropMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2504 };
        if (suckGo == null)
        {
            suckGo = new GameObject("CarlFlowSucking");
            suckGo.transform.SetParent(root.transform, false);
            if (drawLayer >= 0) suckGo.layer = drawLayer;
            suckGo.transform.position = Vector3.zero;
            suckGo.transform.rotation = NoRotation();
            var mf = new MeshFilter(suckGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            suckMr = new MeshRenderer(suckGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            suckMr.sharedMaterial = suckMat;
            suckMr.shadowCastingMode = ShadowCastingMode.Off;
            suckMr.receiveShadows = false;
            suckMr.lightProbeUsage = LightProbeUsage.BlendProbes;
            suckMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            suckMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            suckMesh.MarkDynamic();
            mf.sharedMesh = suckMesh;
            suckGo.SetActive(false);
            suckShown = false;
        }
        if (n <= suckCap || suckCap >= 1024) return true;
        int cap = 64;
        while (cap < n && cap < 1024) cap *= 2;
        suckCap = cap;
        suckInMesh = 0;
        suckPosIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        suckNorIl = new Il2CppStructArray<UnityEngine.Vector3>(cap * 4);
        suckTanIl = new Il2CppStructArray<UnityEngine.Vector4>(cap * 4);
        suckUvIl = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        suckUv2Il = new Il2CppStructArray<UnityEngine.Vector2>(cap * 4);
        sPos = new Vector3[cap * 4]; sNor = new Vector3[cap * 4]; sTan = new Vector4[cap * 4]; sUv = new Vector2[cap * 4]; sUv2 = new Vector2[cap * 4];
        RawArraysOk(suckPosIl);
        var tri = new int[cap * 6];
        for (int q = 0; q < cap; q++)
        {
            int v = q * 4, t = q * 6;
            tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2;
            tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
        }
        suckMesh.Clear();
        suckMesh.vertices = suckPosIl;
        suckMesh.normals = suckNorIl;
        suckMesh.tangents = suckTanIl;
        suckMesh.uv = suckUvIl;
        suckMesh.uv2 = suckUv2Il;
        suckMesh.triangles = tri;
        return true;
    }

    private void HideSucking()
    {
        if (suckShown && suckGo != null) suckGo.SetActive(false);
        suckShown = false;
    }

    // ---------------------------------------------------------------- the sound

    private readonly AudioClip[] suckClips = new AudioClip[Suck.Ins + Suck.Outs];
    private Task<float[][]> suckMaking;
    private bool suckSoundBroken;

    private void SuckSound(Vector3 p, bool inward, float vol, float pitch)
    {
        if (suckSoundBroken) return;
        try
        {
            // (made on another thread the first time: about a second of sound each)
            suckMaking ??= Task.Run(() =>
            {
                var all = new float[Suck.Ins + Suck.Outs][];
                for (int i = 0; i < all.Length; i++) all[i] = Suck.Make(i);
                return all;
            });
            if (!suckMaking.IsCompleted) return;
            if (suckMaking.IsFaulted) throw suckMaking.Exception?.InnerException ?? new Exception("the sounds weren't made");
            var fx = LabEffects.Live;
            if (fx == null) return;
            int k = inward ? rng.Next(Suck.Ins) : Suck.Ins + rng.Next(Suck.Outs);
            if (suckClips[k] == null || suckClips[k].WasCollected)
            {
                var d = suckMaking.Result[k];
                var clip = AudioClip.Create("Sanguine chest wound " + k, d.Length, 1, Suck.Rate, false);
                clip.hideFlags = HideFlags.HideAndDontSave;
                clip.SetData(new Il2CppStructArray<float>(d), 0);
                suckClips[k] = clip;
            }
            PlayHeard(fx, suckClips[k], p, Math.Clamp(vol, 0.03f, 0.6f), pitch * (0.93f + 0.14f * Rand()), 9f);
            suckSoundsSinceLog++;
        }
        catch (Exception e)
        {
            suckSoundBroken = true;
            Plugin.L.LogWarning($"Sanguine: sucking chest wounds are silent in this game build: {e.Message}");
        }
    }

    // ---------------------------------------------------------------- clear, status

    private void ClearSucking()
    {
        for (int i = suckers.Count - 1; i >= 0; i--) DropSucker(i);
        suckers.Clear();
        breathers.Clear();
        HideSucking();
    }

    private string SuckStatus()
    {
        int ours = 0, theirs = 0, pressed = 0;
        foreach (var s in suckers) { if (s.Hole != null) ours++; else theirs++; if (s.Pressed) pressed++; }
        string s0 = suckBroken ? "sucking chest wounds off (failed)" :
            $"sucking chest wounds {suckers.Count} (of ours {ours}, the game's bullet holes {theirs}; new {suckMadeSinceLog}, breaths out {suckBreathsSinceLog}, bubbles {suckBubblesSinceLog}, specks {suckSpecksSinceLog}, " +
            $"sputters {suckSputtersSinceLog}, spilled {suckSpilledSinceLog:0.#} ml, sucks heard {suckSoundsSinceLog}{(suckSoundBroken ? " (silent: failed)" : "")}, lungs collapsed {suckLungsSinceLog}, pressed shut {pressed} now, {suckPressedSinceLog} since)" +
            $"; bubbles drawn as {(bubbleMat != null ? "films" : "beads (no film shader)")}: {bubblesDrawnSinceLog} bubble-frames";
        bubblesDrawnSinceLog = 0;
        suckMadeSinceLog =suckBreathsSinceLog = suckBubblesSinceLog = suckSpecksSinceLog = suckSputtersSinceLog = suckSoundsSinceLog = suckLungsSinceLog = suckPressedSinceLog = 0;
        suckSpilledSinceLog = 0f;
        return s0;
    }
}
