using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (110) Crushed by the game's machines: the hydraulic press, anything slow and heavy (owner: "crushed by the hydraulic press or other
/// slow force he still gets the game's own gore. Ours wanted"; setting MachineCrushing).
/// The game works a machine's crushing out in HumanoidInjuries.MachineCrush (each physics step a part is held under it; read from its
/// machine code: it books HumanoidTissue.Impact cuts, bleeding, bone and organ harm), and a part that bursts in CrushOpen (Impact again,
/// squeezed out). Its flattening (HumanoidTissue.Compress: a dent and a bruise) is its shape and stays; the cuts it books are its gore:
/// while he is under a machine those are made small (QuietWounds / QuietHead, as for hammer blows), and where a part bursts it is torn
/// open our way at its sides, where the skin splits as it is squeezed flat (OpenWound Kind 10, FleshOpen Why 10: torn on into his skin in
/// many places, pulp and fat squeezed up, bone broken in pieces). His head caves in as it is pressed (CaveIn) and bursts (BreakHead) when
/// the game says his skull is crushed or it bursts.
/// </summary>
internal sealed partial class FlowCore
{
    private struct PressHit { public IntPtr Inj, Zone; public float C, Force, Speed; public Vector3 P, N; public bool Edge, Neck, Burst, HasP, Own; }
    private static readonly List<PressHit> pressHits = new();
    internal static int PressHooks;
    internal static bool InMachine;
    private static float inMachineAt = -1f;
    // (impacts the game books inside its machine's crushing: not a fall, not a blow)
    internal static bool InMachineNow => InMachine && Time.fixedTime == inMachineAt;
    private static readonly Dictionary<IntPtr, float> pressedAt = new();      // whose injuries were under a machine, when last (Time.time)
    private static int machineCallsSinceLog, machineImpactsSinceLog, crushOpensSinceLog, gameSplitsSinceLog, gameSplitLogs;
    private static float machineCMost, machineForceMost;
    private static IntPtr lastSplitZone;

    private static float PressK => Math.Clamp(Settings.Gore(Settings.MachineCrushing), 0f, 3f);

    internal static void NoteMachineCrush(IntPtr inj, IntPtr zone, bool neck, float c, Vector3 at, Vector3 n, bool edge, float speed, float force)
    {
        InMachine = true;
        inMachineAt = Time.fixedTime;
        machineCallsSinceLog++;
        if (float.IsFinite(c)) machineCMost = Math.Max(machineCMost, c);
        if (float.IsFinite(force)) machineForceMost = Math.Max(machineForceMost, force);
        if (PressK <= 0f) return;
        float now = Time.time;
        if (pressedAt.Count > 200) pressedAt.Clear();
        pressedAt[inj] = now;
        BodyBlowAt = now;                                   // (his wounds looked at every frame meanwhile: the game's cuts made small at once)
        if (pressHits.Count < 96) pressHits.Add(new PressHit { Inj = inj, Zone = zone, C = c, Force = force, Speed = speed, P = at, N = n, Edge = edge, Neck = neck, HasP = true, Own = OwnCrush });
    }
    internal static void NoteCrushOpen(IntPtr inj, IntPtr zone, bool neck, float c, Vector3 n)
    {
        crushOpensSinceLog++;
        if (PressK <= 0f) return;
        float now = Time.time;
        pressedAt[inj] = now;
        BodyBlowAt = now;
        if (pressHits.Count < 128) pressHits.Add(new PressHit { Inj = inj, Zone = zone, C = c, N = n, Neck = neck, Burst = true, Own = OwnCrush });
    }
    internal static void NoteMachineImpact(IntPtr zone, float j) { machineImpactsSinceLog++; }
    // (112) The game opens "splits" on a part it flattened (OpenSplit1040 -> AddImpact: a laceration crater, its gore) when the press lets
    // go and whenever he is moved or falls afterwards (OpenPressStep51, FallOpen1042, FallWait45Step, HingeStep -> OpenEnd1041), long
    // after the 0.6 s under the machine: owner, "the base game crushing applies to him now" (capture 20261219-021155: dark angular slits).
    private static readonly Dictionary<IntPtr, float> splitAt = new();      // zone -> when the game last opened a split on it (Time.time)
    internal static void NoteOpenSplit(IntPtr zone, Vector3 at)
    {
        gameSplitsSinceLog++; lastSplitZone = zone;
        if (PressK <= 0f || zone == IntPtr.Zero) return;
        if (splitAt.Count > 256) splitAt.Clear();
        splitAt[zone] = Time.time;
        BodyBlowAt = Time.time;                             // (his wounds looked at every frame: the split made small at once)
    }
    private static bool SplitNow(RagdollBody b, float now)
    {
        if (splitAt.Count == 0) return false;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z != null && splitAt.TryGetValue(z.Pointer, out float at) && now - at < 0.6f && now >= at) return true;
        }
        return false;
    }

    // is he under a machine (within 0.6 s), or has the game just opened a split on what it flattened?
    private static bool PressedNow(RagdollBody b, float now)
    {
        if (PressK <= 0f || b == null) return false;
        try
        {
            if (SplitNow(b, now)) { splitNowSeen = true; return true; }
            if (pressedAt.Count == 0) return false;
            var inj = b.Injuries; return inj != null && pressedAt.TryGetValue(inj.Pointer, out float at) && now - at < 0.6f && now >= at;
        }
        catch { return false; }
    }
    private static bool splitNowSeen;

    // (a blade cutting him meanwhile: its gashes are his, not the machine's; lying under another body may count as "under a machine")
    private bool BladeCutNow(float now)
    {
        if (now - LastStabAt < 0.5f && now >= LastStabAt) return true;
        for (int i = 0; i < bladeBuf.Count; i++) if (bladeBuf[i].Cut) return true;
        return false;
    }

    // Opens: the game opens it (CrushOpen; it does so a little every step from c ~0.2, so that alone is no burst: 110 burst at
    // the first touch, his head at c 0.04, and took off only a side of it)
    private sealed class PressPart { public float CMost, SaidC = -1f, SaidAt = -9f, CaveC, BurstAt = -9f, LastAt; public int Bursts, Caves; public bool Opens, Watched; }
    private static readonly float[] burstSteps = { 0.25f, 0.45f, 0.65f, 0.85f };

    // ---------------------------------------------------------------- (111) his flattened shape
    // Bodies a machine has pressed: the game's flattening (HumanoidTissue.Compress -> PressDent51) isn't a wound, and his skin isn't
    // where his bones say (moved about, the "hole stands off his skin" watcher took his holes away: owner, "if you move him around,
    // the gore seems to disappear"; and a hole there grew to 60 cm, following the flattening: "see through, they look weird")
    private readonly Dictionary<int, HumanoidTissue> pressFlat = new();
    private readonly Dictionary<long, float> pressDentCache = new();
    private int pressDentFrame = -1, pressDentAsks;
    private float pressDentMost;
    private bool Flattened(int id) => pressFlat.ContainsKey(id);
    // (116) when a machine last pressed him: what follows his flattening is only looked at often while it may still change
    private readonly Dictionary<int, float> pressLastAt = new();
    private bool PressedLately(int id, float now, float within) => pressLastAt.TryGetValue(id, out float t) && now - t < within && now >= t;
    // how far the machine pressed his skin in there (rest space; m)
    private float PressIn(int id, int chain, Vector3 p)
    {
        if (chain < 0 || chain > 4 || pressFlat.Count == 0 || !pressFlat.TryGetValue(id, out var t)) return 0f;
        if (t == null || t.WasCollected) { pressFlat.Remove(id); return 0f; }
        if (Time.frameCount != pressDentFrame) { pressDentFrame = Time.frameCount; pressDentCache.Clear(); }
        Vector2 ax = HumanoidTissue.AxisXZ(chain, p.y);
        float th = MathF.Atan2(p.z - ax.y, p.x - ax.x);
        // (its 16 ways round: way s is at (s + 0.5) pi/8 - pi; read from its machine code)
        float s = (th + MathF.PI) / (MathF.PI / 8f) - 0.5f;
        int s0 = (int)MathF.Floor(s);
        float f = s - s0;
        int yk = (int)MathF.Round(p.y * 500f);
        float One(int way)
        {
            way &= 15;
            long key = ((long)id << 32) ^ ((long)chain << 28) ^ ((long)way << 22) ^ (uint)(yk & 0x3FFFFF);
            if (pressDentCache.TryGetValue(key, out float v)) return v;
            v = 0f;
            try { pressDentAsks++; v = t.PressDent51(chain, p.y, way); } catch { }
            if (!float.IsFinite(v) || v < 0f) v = 0f;
            pressDentCache[key] = v;
            return v;
        }
        float d = One(s0) * (1f - f) + One(s0 + 1) * f;
        pressDentMost = Math.Max(pressDentMost, d);
        return d;
    }
    private readonly Dictionary<(int, int), PressPart> pressParts = new();
    private bool pressBroken;
    private int pressErrors, pressLogs, pressQuietSinceLog, pressQuietLogs, pressOpensSinceLog, pressGrownSinceLog, pressHeadCavesSinceLog, pressHeadsBurstSinceLog, pressBitsSinceLog;
    private float pressBurstWidest;

    private struct PressAgg { public IntPtr Inj, Zone; public float C, Force, Speed; public Vector3 P, N; public bool Edge, Neck, Burst, HasP, Own; }
    // (157) set round a crushing of ours that flattens nothing (the train's wheels): his skin is still where his bones say, so his wounds are
    // still held to it (WatchHolesOff). Marked as pressed flat, their edges hung up to 20 cm off him once he was torn in two.
    internal static bool OwnCrush;
    private readonly List<PressAgg> pressAgg = new();
    private readonly Dictionary<IntPtr, RagdollBody> pressWho = new();

    private void UpdatePress(float now)
    {
        FindPlatens(now);
        StepPressStrings(now);
        if (pressHits.Count == 0) return;
        if (pressBroken || PressK <= 0f) { pressHits.Clear(); return; }
        try
        {
            // one for each part: the hardest of this frame's crushing, where it was last, whether it burst
            pressAgg.Clear();
            foreach (var q in pressHits)
            {
                if (q.Zone == IntPtr.Zero || q.Inj == IntPtr.Zero) continue;
                int at = -1;
                for (int i = 0; i < pressAgg.Count && at < 0; i++) if (pressAgg[i].Inj == q.Inj && pressAgg[i].Zone == q.Zone) at = i;
                if (at < 0) { pressAgg.Add(new PressAgg { Inj = q.Inj, Zone = q.Zone, C = q.C, Force = q.Force, Speed = q.Speed, P = q.P, N = q.N, Edge = q.Edge, Neck = q.Neck, Burst = q.Burst, HasP = q.HasP, Own = q.Own }); continue; }
                var a = pressAgg[at];
                if (float.IsFinite(q.C) && q.C > a.C) a.C = q.C;
                if (float.IsFinite(q.Force) && q.Force > a.Force) a.Force = q.Force;
                if (q.HasP) { a.P = q.P; a.N = q.N; a.HasP = true; a.Speed = q.Speed; }
                else if (!a.HasP && IsFiniteV(q.N)) a.N = q.N;
                a.Edge |= q.Edge; a.Neck |= q.Neck; a.Burst |= q.Burst;
                pressAgg[at] = a;
            }
            pressHits.Clear();
            pressWho.Clear();
            var own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                try { var inj = b.Injuries; if (inj != null) pressWho[inj.Pointer] = b; } catch { }
            }
            foreach (var a in pressAgg)
            {
                if (!pressWho.TryGetValue(a.Inj, out var b)) continue;
                HitZone z = null;
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count && z == null; i++) { var p = parts[i]; if (p != null && p.Pointer == a.Zone) z = p; }
                if (z == null) continue;
                PressOnPart(b, b.Id, z, a, now);
            }
            if (pressParts.Count > 300) pressParts.Clear();
        }
        catch (Exception e)
        {
            pressHits.Clear();
            if (pressErrors++ < 3) { Plugin.L.LogWarning($"Sanguine: crushed by machines: {(pressErrors == 1 ? e.ToString() : e.Message)}"); return; }
            pressBroken = true;
            Plugin.L.LogWarning("Sanguine: crushing by machines left to the game (it failed)");
        }
    }

    private int pressWatched;
    private void PressOnPart(RagdollBody b, int id, HitZone z, PressAgg a, float now)
    {
        var key = (id, z.Index);
        if (!pressParts.TryGetValue(key, out var pp) || now - pp.LastAt > 20f) pressParts[key] = pp = new PressPart();
        pp.LastAt = now;
        try { if (!a.Own && !pressFlat.ContainsKey(id)) { var tt = HumanoidTissue.Of(b); if (tt != null) pressFlat[id] = tt; } } catch { }
        if (pressFlat.Count > 64) pressFlat.Clear();
        float c = float.IsFinite(a.C) ? a.C : 0f;
        pp.CMost = Math.Max(pp.CMost, c);
        Vector3 p = a.HasP && IsFiniteV(a.P) ? a.P : (Vector3)z.transform.position;
        Vector3 n = IsFiniteV(a.N) && a.N.sqrMagnitude > 1e-6f ? Unit(a.N) : Vector3.up;
        if (!a.Own) pressLastAt[id] = now;
        if (!a.Own) NotePressTouch(b, id, z, p, c, now);                 // (115) strings up to the plate as it goes back up (FlowCore.PressStrings.cs)
        bool opensNow = a.Burst && !pp.Opens;
        if (a.Burst) pp.Opens = true;
        // (once a part, then when it is crushed harder, and when the game begins to open it)
        if (Settings.DebugLog.Value && pressLogs < 70 && (opensNow || pp.SaidC < 0f || (c > pp.SaidC + 0.2f && now - pp.SaidAt > 0.5f)))
        {
            pressLogs++;
            pp.SaidC = c; pp.SaidAt = now;
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} under a machine: crush {c:0.###}, force {a.Force:0.#}, speed {a.Speed:0.###} m/s{(a.Edge ? ", on its edge" : "")}{(a.Neck ? ", his neck" : "")}{(pp.Opens ? " (the game opening it)" : "")} (pressed {n.x:0.00} {n.y:0.00} {n.z:0.00})");
        }
        // (177: how far his skin is drawn out while he is crushed, for the log)
        if (!a.Own && !pp.Watched && c > 0.3f && pressWatched < 5) { pp.Watched = true; pressWatched++; WatchStretch(b, id, z.name, p, now, "being crushed"); }
        var region = z.Region;
        if (region == BodyRegion.Head) { PressHead(b, id, z, pp, c, p, n, now); return; }
        // it bursts at the sides in steps as it is crushed flatter, once the game has begun to open it
        if (pp.Opens && pp.Bursts < burstSteps.Length && c >= burstSteps[pp.Bursts] / Math.Max(0.5f, 0.5f + 0.5f * PressK)) PressBursts(b, id, z, pp, c, p, n, now);
    }

    // ---------------------------------------------------------------- a part bursting
    private void PressBursts(RagdollBody b, int id, HitZone z, PressPart pp, float c, Vector3 p, Vector3 n, float now, string why = null, bool squeeze = true)
    {
        if (OpenK <= 0f || opensBroken || pitMat == null || tornMat == null || tornBroken) return;
        var region = z.Region;
        bool trunk = Trunkish(region), limb = region == BodyRegion.UpperArm || region == BodyRegion.Forearm || region == BodyRegion.Thigh || region == BodyRegion.Shin;
        if (!trunk && !limb) return;
        if (now - pp.BurstAt < 0.35f && now >= pp.BurstAt) return;          // (the game tells it a few steps running)
        if (tornStates.TryGetValue((id, z.Index), out var ts) && ts.Done > 0) return;
        var t = HumanoidTissue.For(b);
        if (t == null) return;
        int chain = HumanoidTissue.ChainOf(z);
        Vector3 rest = t.RestPoint(z, p);
        if (chain < 0 || !IsFiniteV(rest)) return;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, rest.y);
        // the way it is pressed (rest space): its skin splits at the sides, where it bulges out as it goes flat
        Vector3 d = t.RestDirection(z, p, n);
        float press = d.x * d.x + d.z * d.z > 1e-6f ? MathF.Atan2(d.z, d.x) : MathF.Atan2(rest.z - ax.y, rest.x - ax.x);
        // (the side towards the eye first: the other once it bursts again, or crushed hard)
        Vector3 eye = default;
        bool eyeOk = false;
        try { if (viewCam != null) { eye = viewCam.transform.position; eyeOk = true; } } catch { }
        float th1 = press + MathF.PI * 0.5f, th2 = press - MathF.PI * 0.5f;
        Vector3 S(float th) { float r = t.CoreTo(chain, rest.y, th); if (!(r > 0.012f && r < 0.4f)) r = 0.05f; return new Vector3(ax.x + MathF.Cos(th) * r, rest.y, ax.y + MathF.Sin(th) * r); }
        Vector3 s1 = S(th1), s2 = S(th2);
        if (eyeOk)
        {
            Vector3 w1 = HumanoidTissue.FromRest60(z, s1), w2 = HumanoidTissue.FromRest60(z, s2);
            if (IsFiniteV(w1) && IsFiniteV(w2) && (w2 - eye).sqrMagnitude < (w1 - eye).sqrMagnitude) (s1, s2, th1, th2) = (s2, s1, th2, th1);
        }
        pp.BurstAt = now;
        pp.Bursts++;
        float hard = Math.Clamp(0.6f + c, 0.6f, 1.6f) * (0.5f + 0.5f * PressK);
        var made = new List<string>();
        Burst(s1, th1, true);
        if (pp.Bursts >= 2 || c >= 0.85f || PressK >= 2f) Burst(s2, th2, false);
        void Burst(Vector3 side, float th, bool main)
        {
            OpenWound o = null;
            foreach (var q in opens)
            {
                if (q.Id != id || q.Body != b.Pointer || q.Chain != chain || q.Into != null || q.Gash || q.Kind == 6) continue;
                if (q.Kind == 10 ? (q.Rest - side).magnitude < 0.10f : q.Rim != null && Covers(q, side, 0.03f)) { o = q; if (q.Kind == 10) break; }
            }
            bool first = o == null;
            if (first)
            {
                if (opens.Count > 160) opens.RemoveAll(q => q.Rim == null && q.Shape == null && q.Work == null);
                opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = z.Index, Chain = chain, Zone = z, Rest = side, Seed = 0.05f + 0.9f * Rand(), Kind = 10, Wide = 0.04f });
                // (a burst runs along the part: a row of places up and down it)
                float along = trunk ? 0.045f : 0.035f;
                for (int i = -1; i <= 1; i += 2)
                {
                    float y = side.y + i * along * (0.8f + 0.4f * Rand()), th2b = th + (Rand() - 0.5f) * 0.25f;
                    Vector2 a2 = HumanoidTissue.AxisXZ(chain, y);
                    float r = t.CoreTo(chain, y, th2b);
                    if (r > 0.012f && r < 0.4f) o.Places.Add((new Vector3(a2.x + MathF.Cos(th2b) * r, y, a2.y + MathF.Sin(th2b) * r), 35f));
                }
            }
            else pressGrownSinceLog++;
            o.Places.Add((side, 60f));
            if (o.Places.Count > 16) o.Places.RemoveAt(0);
            float add = (first ? 4.5f + 3.0f * hard : 1.6f * hard) * (main ? 1f : 0.8f);
            o.Cc += 150f * hard;
            o.Total += add;
            o.Score = 2f;
            o.Hits++;
            o.LastAt = now;
            o.Why = why ?? "a machine crushing him";
            o.Hard = 1.1f;
            o.Hold = true;
            o.Looks = 0;
            o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
            pressBurstWidest = Math.Max(pressBurstWidest, FleshOpen.WideFor(o.Total, trunk, 0.1f) * 2f);
            if (first) pressOpensSinceLog++;
            // blood squeezed out of it, sideways and up, and bits of what burst
            Vector3 w = HumanoidTissue.FromRest60(z, side), ctr = HumanoidTissue.FromRest60(z, new Vector3(ax.x, rest.y, ax.y));
            if (!IsFiniteV(w)) return;
            Vector3 outward = IsFiniteV(ctr) && (w - ctr).sqrMagnitude > 1e-6f ? Unit(w - ctr) : RandomDir();
            HeadBlood(w + outward * 0.015f, Unit(outward + Vector3.up * 0.25f), 1.2f, (int)((first ? 34f : 18f) * hard), now);
            NoteBleeding(w);
            if (rims.Count > 0) BloodyRims(w, 40f * hard);
            if (Settings.Gore(Settings.FleshChunks) > 0f)
            {
                int bits = (int)((first ? 6f : 3f) * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)));
                float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f) * 0.7f;
                for (int i = 0; i < bits; i++)
                {
                    var v = (outward * (0.4f + 0.9f * Rand()) + RandomDir() * 0.5f + Vector3.up * (0.2f * Rand())) * far;
                    Throw(w + outward * 0.02f + RandomDir() * 0.02f, v, 0.005f + 0.009f * Rand(), i % 3 == 2 ? (byte)2 : (byte)0, b.Pointer, id, now);
                    pressBitsSinceLog++;
                }
            }
            made.Add($"{(main ? "the side towards the eye" : "the other side")} {(first ? "bursts" : "bursts wider")} ({o.Total:0.0} of tearing)");
            if (main) GoreSound(first ? GoreMix.Kind.Burst : GoreMix.Kind.Squish, w, Math.Clamp(0.65f + 0.3f * hard, 0.6f, 1.1f), 0.82f + 0.08f * Rand());
            // (111) what is in him is squeezed out of it, squashed (owner: "crushed/squished organs ... could come out from under the press")
            if (trunk && main && squeeze) { string sq = SqueezeOrgans(b, id, z, w, outward, c, now, why); if (sq != null) made.Add(sq); }
        }
        if (Settings.DebugLog.Value && pressLogs < 90) { pressLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} CRUSHED OPEN by {why ?? "a machine"} (crush {c:0.###}, burst {pp.Bursts}x): {string.Join("; ", made)}"); }
    }

    // ---------------------------------------------------------------- his head under it
    private void PressHead(RagdollBody b, int id, HitZone head, PressPart pp, float c, Vector3 p, Vector3 n, float now)
    {
        if (!HeadsOn || headsBroken || head == null) return;
        var h = HeadOf(id);
        if (h.Off) return;
        HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out _);
        // the plate is on the side it is pressed from (n may point either way: the side nearer the point it touches)
        Vector3 from = Dot(p - hc, n) >= 0f ? n : n * -1f;
        bool skull = false;
        try { var t = HumanoidTissue.Of(b); var inj = b.Injuries; if (t != null && inj != null) skull = t.CrushedSkull54(inj); } catch { }
        // (111) crushed flat, all of it: when it is crushed far enough, or its skull crushed once it is pressed well in; broken already,
        // what is left of it goes the same way (owner: "His head isnt fully crushed by it, only a part of it": 110 burst it sideways at
        // the first touch, as the game's opening was taken for a burst, and only a side came off)
        float flatAt = 0.72f / Math.Max(0.5f, 0.5f + 0.5f * PressK);
        if (c >= flatAt || (skull && c >= 0.5f) || (pp.Caves >= 3 && c >= pp.CaveC + 0.14f) || (h.Done > 0 && c >= 0.35f))
        {
            pressHeadsBurstSinceLog++;
            if (Settings.DebugLog.Value && pressLogs < 90) { pressLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s head under a machine (crush {c:0.###}, caved in {pp.Caves}x): CRUSHED FLAT ({(c >= flatAt ? "crushed right in" : skull ? "the game's skull crushed" : h.Done > 0 ? "broken already" : "caved in to the end")})"); }
            Vector3 side = Cross(from, up);
            if (side.sqrMagnitude < 1e-4f) side = Cross(from, RandomDir());
            BreakHead(b, id, HeadBreak.Burst, hc, from, Unit(side), Math.Clamp(0.8f + c, 0.9f, 1.6f), "a machine crushing it", now, null, true, false, true);
            return;
        }
        if (h.Done > 0) return;
        // it caves in under the plate as it is pressed harder: three times, each deeper
        // (c is the share it is crushed, 0..1: the game's own steps are at 0.3, 0.45, 0.5)
        float step = pp.Caves == 0 ? 0.20f : pp.CaveC + 0.18f;
        if (pp.Caves >= 3 || c < step || CaveK <= 0f) return;
        if (now - pp.BurstAt < 0.3f && now >= pp.BurstAt) return;
        pp.BurstAt = now;
        float deep = (0.030f + 0.022f * pp.Caves + 0.03f * Math.Clamp(c, 0f, 1f)) * (0.5f + 0.5f * PressK), wide = 0.055f + 0.015f * pp.Caves;
        Vector3 at = hc + from * 0.08f;
        if (CaveIn(b, id, head, at, from, deep, wide, "a machine pressing it"))
        {
            pp.Caves++;
            pp.CaveC = c;
            pressHeadCavesSinceLog++;
            GoreSound(pp.Caves >= 2 ? GoreMix.Kind.Cave : GoreMix.Kind.Crunch, at, 0.9f, 0.85f + 0.08f * Rand());
            HeadBlood(at, Unit(from + up * 0.3f), 0.8f, 10 + 8 * pp.Caves, now);
            if (pp.Caves >= 2) CrushLook(b, id, at, from, now);
            if (Settings.DebugLog.Value && pressLogs < 90) { pressLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s head under a machine (crush {c:0.###}): caves in {deep * 100f:0.0} cm ({pp.Caves}x)"); }
        }
    }

    // ---------------------------------------------------------------- (113) the press's plate
    // A press's platen (HydraulicPress.Platen: the plate that comes down, a body of its own) is never a floor for blood: a tile scanned while it
    // was down took its top for the floor, and what bled under him there was drawn up at that height, in the air once it went up again
    // (owner: "some blood floats in the air where hes crushed"). Floor scans pass through it, blood landing on it is left out.
    private static readonly HashSet<IntPtr> platens = new();
    private static float platensAt = -9f;
    private static int platenScansSinceLog, platenDepositsSinceLog, squeezedOutFromUnderSinceLog, squeezedUnderPlateSinceLog, squeezedStuckSinceLog, platenPassedSinceLog;
    private static bool platensKnown => platens.Count > 0;
    private static void FindPlatens(float now)
    {
        if (now - platensAt < 2f && now >= platensAt) return;
        platensAt = now;
        platens.Clear();
        try
        {
            var all = HydraulicPress.All;
            for (int i = 0; all != null && i < all.Count; i++) { var rb = all[i]?.Platen; if (rb != null) platens.Add(rb.Pointer); }
        }
        catch { }
    }
    internal static bool IsPlaten(Rigidbody rb) => rb != null && platens.Count > 0 && platens.Contains(rb.Pointer);
    private Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> platenBuf;
    // a floor cell's sphere test found something there: only a press's plate (then the cell is scanned through it)?
    // (124) or only things that move: loose objects (bodies, props) and the player himself. Before, a cell scanned while the
    // player stood there (or a body lay over it) was "something tall" for good: blood landing there later fitted no patch,
    // and each drop made a new patch at that place (47 stacked in the owner's capture, rectangles cut out of the stain).
    private static IntPtr playerRootPtr, playerBodyRootPtr;
    private float playerRootsAt;
    private int scansThroughMovers;
    // (once a second) what the player is, for the scans
    private void RefreshPlayerRoots()
    {
        float now = Time.time;
        if (now < playerRootsAt && now > playerRootsAt - 2f) return;
        playerRootsAt = now + 1f;
        playerRootPtr = playerBodyRootPtr = IntPtr.Zero;
        try { if (player != null && !player.WasCollected) playerRootPtr = player.transform.root.Pointer; } catch { }
        try { var mb = player?.mine; if (mb != null) playerBodyRootPtr = mb.transform.root.Pointer; } catch { }
    }
    private bool OnlyPlaten(Vector3 o, float r, Carrier on = null)
    {
        try
        {
            platenBuf ??= new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider>(16);
            int n = Physics.OverlapBoxNonAlloc(o, new Vector3(r, r, r), platenBuf, Quaternion.identity, bakeMask, QueryTriggerInteraction.Ignore);
            if (n <= 0 || n >= 16) return false;
            RefreshPlayerRoots();
            bool plate = false;
            for (int i = 0; i < n; i++)
            {
                var c = platenBuf[i];
                if (c == null) return false;
                if (carriers.Count > 0 && CarrierOf(c) is { } cr) { if (cr == on) return false; continue; }      // (162) the lift moves
                if (on != null) continue;                                             // (.. what isn't the lift's is nothing to its patches)
                var rb = c.attachedRigidbody;
                if (IsPlaten(rb)) { plate = true; continue; }
                if (rb != null && !rb.isKinematic) continue;                         // loose: a body, a prop
                IntPtr root = c.transform.root.Pointer;
                if (root != IntPtr.Zero && (root == playerRootPtr || root == playerBodyRootPtr)) continue;   // the player
                return false;
            }
            if (plate) platenScansSinceLog++;
            else scansThroughMovers++;
            return true;
        }
        catch { return false; }
    }
    // the plate over his head (vertical presses: its footprint, 1.5 cm wider)
    private static bool PlateOver(Vector3 hc, out Vector3 min, out Vector3 max)
    {
        min = max = default;
        try
        {
            var all = HydraulicPress.All;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var f = all[i]?.Face;
                if (f == null) continue;
                var bb = f.bounds;
                Vector3 lo = (Vector3)bb.min, hi = (Vector3)bb.max;
                if (hc.x < lo.x - 0.05f || hc.x > hi.x + 0.05f || hc.z < lo.z - 0.05f || hc.z > hi.z + 0.05f) continue;
                min = lo - new Vector3(0.015f, 0f, 0.015f);
                max = hi + new Vector3(0.015f, 0f, 0.015f);
                return true;
            }
        }
        catch { }
        return false;
    }

    // ---------------------------------------------------------------- (111) squeezed out from under it
    private int squeezedHeadsSinceLog, squeezedLumpsSinceLog, squeezedOrgansSinceLog, squeezeLogs;
    private readonly Dictionary<int, int> pressOrgans = new();

    // his head squashed flat: brain, skull and scalp squeezed out all round between the plates, low and flat; blood squirting out
    // and pooling under it. (The game is told his brain is gone; what was his head is cut off low on his neck and put away: BreakHead flat.)
    private void SqueezeHead(RagdollBody b, int id, Vector3 hc, Vector3 from, float hard, float now)
    {
        from = from.sqrMagnitude > 0.5f ? Unit(from) : Vector3.up;
        Vector3 e1 = Cross(from, MathF.Abs(from.y) < 0.9f ? Vector3.up : Vector3.right);
        e1 = Unit(e1);
        Vector3 e2 = Cross(from, e1);
        Vector3 Flat(float a) => e1 * MathF.Cos(a) + e2 * MathF.Sin(a);
        var mid = hc - from * 0.03f;                        // (the plate's other side: what it lies on)
        var s = InsidesOf(id, out _);
        bool had = !s.Has(OrganKind.Brain) && !StrengthLink.HasBrain(id);
        s.Wear[0] = 1f;
        s.Taken |= 1 << (int)OrganKind.Brain;
        StrengthLink.TakeBrain(id);
        if (OrgansOn) { try { TellGame(b, OrganKind.Brain, e1); } catch { } }
        float k = Math.Min(1.8f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)), far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        // (113) under a press's plate: what is squeezed out goes flat along the gap until it is out from under the plate (it hit the plate's
        // underside and fell back: owner, "it gets blocked by the press"), the part of its throw towards the plate only once it is out
        bool plate = PlateOver(hc, out var pMin, out var pMax);
        FleshBit Gap(FleshBit c)
        {
            if (c == null || !plate) return c;
            float up = Dot(c.V, from);
            var flat = c.V - from * up;
            float fl = flat.magnitude;
            if (fl < 1.2f) flat = fl > 1e-4f ? flat * (1.2f / fl) : Flat(Rand() * 6.2832f) * 1.2f;
            // (114: as long as it takes to get out from under it, at least 1.2 m/s and out within ~0.6 s: the plate is ~2 m across, and with
            // 0.9 s at the most half of them ran out of time under it, owner: the brain "still seems to be blocked by the press")
            float tx = flat.x > 1e-4f ? (pMax.x - c.P.x) / flat.x : flat.x < -1e-4f ? (pMin.x - c.P.x) / flat.x : 99f;
            float tz = flat.z > 1e-4f ? (pMax.z - c.P.z) / flat.z : flat.z < -1e-4f ? (pMin.z - c.P.z) / flat.z : 99f;
            float tOut = Math.Max(0f, Math.Min(tx, tz));
            if (tOut > 0.6f) { float more = Math.Min(tOut / 0.6f, 5f / Math.Max(flat.magnitude, 0.1f)); flat *= Math.Max(1f, more); tOut /= Math.Max(1f, more); }
            c.V = flat;
            c.Kick = from * (Math.Max(up, 0f) + 0.3f + 0.5f * Rand());
            c.SqTo = now + Math.Min(tOut + 0.25f, 3f);
            c.SqMin = pMin;
            c.SqMax = pMax;
            squeezedUnderPlateSinceLog++;
            return c;
        }
        int lumps = 0, bits = 0, blobs = 0;
        if (Settings.Gore(Settings.FleshChunks) > 0f)
        {
            // his brain: squeezed out all round where his head was, and up off the floor a little (from = towards the plate) (112, owner: "the brain could sort of fly
            // out a little more": was 0.2-0.65 m/s big, mostly under 0.8 m/s the rest, hardly up)
            int brain = (int)((had ? 30f : 8f) * k * (0.85f + 0.3f * Rand()));
            float push = (0.8f + 0.2f * hard) * far;
            for (int i = 0; i < brain; i++)
            {
                float a = Rand() * 6.2832f, big = Rand();
                float size = big < 0.15f ? 0.016f + 0.014f * Rand() : big < 0.5f ? 0.008f + 0.008f * Rand() : 0.004f + 0.005f * Rand();
                float speed = (big < 0.15f ? 0.6f + 0.8f * Rand() : 1.0f + 2.2f * Rand()) * push;
                var d = Flat(a);
                if (Gap(Throw(mid + d * (0.05f + 0.05f * Rand()), d * speed + from * (0.2f + 0.7f * Rand()) * far, size, 1, b.Pointer, id, now)) != null) lumps++;
            }
            // and squirted out in a few jets, a string of small bits each, the first farthest
            if (had)
                for (int j = 0, jets = 3 + rng.Next(3); j < jets; j++)
                {
                    var d = Flat(Rand() * 6.2832f);
                    float v0 = (2.4f + 1.8f * Rand()) * push, up = (0.3f + 0.7f * Rand()) * far;
                    for (int i = 0, many = 4 + rng.Next(3); i < many; i++)
                    {
                        float f = 1f - 0.13f * i;
                        if (Gap(Throw(mid + d * (0.06f + 0.01f * i), d * (v0 * f) + from * (up * f), 0.004f + 0.006f * Rand(), 1, b.Pointer, id, now)) != null) lumps++;
                    }
                }
            // his skull broken small, and torn scalp
            int skull = (int)(14f * k);
            for (int i = 0; i < skull; i++)
            {
                var d = Flat(Rand() * 6.2832f);
                if (Gap(Throw(mid + d * (0.04f + 0.07f * Rand()), d * (0.15f + 0.9f * Rand()) * far - from * 0.1f, 0.006f + 0.013f * Rand(), i % 3 == 0 ? (byte)0 : (byte)2, b.Pointer, id, now)) != null) bits++;
            }
        }
        // jelly brain squeezed out in blobs
        if (JellyOn && had)
        {
            int many = Math.Min((int)(8f * JellyK * (0.8f + 0.4f * Rand()) + 0.5f), 18);
            var h = HeadOf(id);
            for (int i = 0; i < many; i++)
            {
                var d = Flat(Rand() * 6.2832f);
                JellyAt(b.Pointer, id, plate ? rng.Next(3) : rng.Next(OrganShapes.Jellies), mid + d * 0.06f, d * (0.8f + 1.6f * Rand()) * Math.Min(far, 2f) * (plate ? 1.5f : 1f) + from * (plate ? 0f : 0.2f + 0.4f * Rand()), now);   // (113: flat under a plate; 114: and only the three biggest shapes there, owner: "they should be a little bigger")
                blobs++;
            }
            h.Jelly += many;
        }
        // blood squirting out flat all round, and a pool where it lay
        for (int i = 0; i < 6; i++) HeadBlood(mid, Unit(Flat(i * 1.047f + Rand() * 0.5f) - from * 0.05f), 0.25f, (int)(14f * hard), now);
        try
        {
            if (Physics.Raycast(mid + Vector3.up * 0.05f, Vector3.down, out RaycastHit hit, 0.6f, SurfacesMask(), QueryTriggerInteraction.Ignore))
            {
                Vector3 fl = hit.point;
                Route(fl, 70f * hard, 0f, 0.10f);
                for (int i = 0; i < 3; i++) { var d = Flat(Rand() * 6.2832f); Route(fl + new Vector3(d.x, 0f, d.z) * (0.10f + 0.08f * Rand()), 15f * hard, 0f, 0.06f); }
            }
        }
        catch { }
        NoteBleeding(mid);
        if (rims.Count > 0) BloodyRims(mid, 60f * hard);
        GoreSound(GoreMix.Kind.Cave, hc, 1.1f, 0.8f + 0.05f * Rand());
        GoreSoundLater(0.10f, GoreMix.Kind.Burst, hc, 1.0f, 0.78f);
        GoreSoundLater(0.24f, GoreMix.Kind.Squish, hc, 0.9f, 0.8f);
        squeezedHeadsSinceLog++;
        squeezedLumpsSinceLog += lumps + bits + blobs;
        if (Settings.DebugLog.Value && squeezeLogs < 30) { squeezeLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s head CRUSHED FLAT: {lumps} lumps of his brain{(had ? "" : " (his brain was out already)")}, {bits} bits of skull and scalp, {blobs} blobs of jelly brain squeezed out all round"); }
    }

    // a part of his trunk bursting at its side: the organ nearest that side squeezed out of it, squashed (two once it is crushed hard)
    private string SqueezeOrgans(RagdollBody b, int id, HitZone z, Vector3 w, Vector3 outward, float c, float now, string why = null)
    {
        if (!OrgansOn || organMeshes[0] == null || z == null || !IsFiniteV(w) || !Trunk(b, out var f)) return null;
        var s = InsidesOf(id, out _);
        int done = pressOrgans.TryGetValue(id, out int n0) ? n0 : 0, want = c >= 0.6f ? 2 : 1;
        string said = null;
        var part = z.transform;
        for (int m = 0; m < want && done < 4; m++)
        {
            int best = -1;
            float bestD = 0.26f;
            for (int k = 1; k < OrganShapes.Kinds; k++)
            {
                if (organShapes[k] == null || organMeshes[k] == null || s.Has((OrganKind)k) || ModelTaken(s, id, (OrganKind)k)) continue;
                float d = (OrganAt(b, (OrganKind)k, f) - w).magnitude;
                if (d < bestD) { bestD = d; best = k; }
            }
            if (best < 0) break;
            var kind = (OrganKind)best;
            Take(s, id, kind);
            s.Wear[best] = Math.Max(s.Wear[best], 0.62f + 0.3f * Rand());    // (squashed: in shreds, not in bits)
            Vector3 lp = part.InverseTransformPoint(w);
            organAsks.Add(new OrganAsk
            {
                B = b, Body = b.Pointer, Id = id, Kind = kind, At = now + 0.04f + 0.22f * m, Since = now, Part = part, LocP = lp,
                LocN = (Vector3)part.InverseTransformPoint(w + outward * 0.1f) - lp, Hole = 0.06f, Curve = 0.145f, Push = 0.5f,
                Squeeze = 0.5f + 0.9f * Rand(), Why = "squeezed out by " + (why ?? "a machine")
            });
            done++;
            squeezedOrgansSinceLog++;
            said = (said == null ? "squeezed out of it: the " : said + ", the ") + OrganShapes.Name(kind);
        }
        pressOrgans[id] = done;
        if (pressOrgans.Count > 64) pressOrgans.Clear();
        return said;
    }

    // his wounds of this look while he is under a machine: the game's cuts for it made small (ours are laid by the bursts)
    private void PressQuiet(RagdollBody b, int id, bool head)
    {
        float cc = 0f;
        foreach (var w in burstBuf) if (w.Head == head) cc += w.Cc;
        if (cc <= 0f) return;
        bool split = splitNowSeen;
        splitNowSeen = false;
        if (head) QuietHead(b, id); else QuietWounds(b, id);
        pressQuietSinceLog++;
        if (split) splitsQuietSinceLog++;
        if (Settings.DebugLog.Value && pressQuietLogs < 30) { pressQuietLogs++; Plugin.L.LogInfo($"Sanguine: body {id} {(split ? "had a split opened by the game on a part a machine flattened" : "is under a machine")}: the game's {cc:0} cc of {(head ? "head " : "")}wounds for it made small"); }
    }
    private int splitsQuietSinceLog;

    private void ClearPress() { pressParts.Clear(); pressHits.Clear(); pressedAt.Clear(); pressFlat.Clear(); pressOrgans.Clear(); pressDentCache.Clear(); splitAt.Clear(); }

    private string PressStatus()
    {
        string s = PressK <= 0f ? "crushed by machines: the game's own (off)" : pressBroken ? "crushed by machines: left to the game (it failed)"
            : $"crushed by machines: crushing worked out {machineCallsSinceLog}x (most crush {machineCMost:0.###}, force {machineForceMost:0.#}; impacts {machineImpactsSinceLog}, the game opening parts {crushOpensSinceLog}x, the game's splits on flattened parts {gameSplitsSinceLog} (made small {splitsQuietSinceLog}x, any time after); hooks {PressHooks} of 3), the game's wounds for it made small {pressQuietSinceLog}x, burst open our way {pressOpensSinceLog} (wider {pressGrownSinceLog}, widest {pressBurstWidest * 100f:0} cm, bits {pressBitsSinceLog}), heads caved in {pressHeadCavesSinceLog}, crushed flat {pressHeadsBurstSinceLog}; squeezed out: heads {squeezedHeadsSinceLog} (lumps, bits and blobs {squeezedLumpsSinceLog}), organs {squeezedOrgansSinceLog}; bodies pressed flat {pressFlat.Count} (their flattening asked {pressDentAsks}x, deepest {pressDentMost * 100f:0.0} cm: not taken for wounds); press plates {platens.Count} (never floor or ceiling for blood: looked through by scans {platenScansSinceLog}x, blood landing on them left out {platenDepositsSinceLog}; bits squeezed out flat under one {squeezedUnderPlateSinceLog}, out from under it {squeezedOutFromUnderSinceLog}, still under it when its time ran out {squeezedStuckSinceLog}, passed through the plate {platenPassedSinceLog})";
        if (gameSplitsSinceLog > 0 && Settings.DebugLog.Value && gameSplitLogs < 6) { gameSplitLogs++; Plugin.L.LogInfo($"Sanguine: the game opened {gameSplitsSinceLog} split(s) on flattened parts (last on {lastSplitZone})"); }
        machineCallsSinceLog = machineImpactsSinceLog = crushOpensSinceLog = gameSplitsSinceLog = 0;
        platenScansSinceLog = platenDepositsSinceLog = squeezedUnderPlateSinceLog = squeezedOutFromUnderSinceLog = squeezedStuckSinceLog = platenPassedSinceLog = 0;
        pressQuietSinceLog = pressOpensSinceLog = pressGrownSinceLog = pressHeadCavesSinceLog = pressHeadsBurstSinceLog = pressBitsSinceLog = 0;
        squeezedHeadsSinceLog = squeezedLumpsSinceLog = squeezedOrgansSinceLog = pressDentAsks = splitsQuietSinceLog = 0;
        machineCMost = machineForceMost = pressBurstWidest = pressDentMost = 0f;
        return s;
    }
}
