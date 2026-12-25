using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Chests and limbs crushed by blunt weapons (0.6.4, owner's pick; setting BodyCrushing). As with heads that cave in
/// (FlowCore.Heads.Cave.cs, LayCave) it is the game's own skin that is pressed in, by the table its hydraulic press
/// writes: a chest gets a bowl where it was struck, deeper with every blow; an arm or a leg goes flat, pressed in from
/// the struck side and a little from the one behind. A chest crushed deep enough takes the lung under it along
/// (TellLung), and with that the coughing and choking on blood begin (FlowCore.Mouth.cs, FlowCore.Choke.cs).
/// The same dent is what his skin sinks in by round flesh torn open (SinkRound; FlowCore.Open.cs).
/// Where the blows come from: the game's HumanoidTissue.Impact (every hard touch on flesh, falls too), but only those
/// for which its melee code asked how heavy the struck part is (MeleeInjury924.PartMass) within the same step.
/// </summary>
internal sealed partial class FlowCore
{
    private struct BodyBlow { public IntPtr Zone; public Vector3 At, In; public float J, Edge, Wide; public bool Fall, Other; }
    private sealed class Crushed
    {
        public RagdollBody B; public IntPtr Tissue; public int Id;
        public readonly List<(Cave C, int Chain, int Part, bool Back)> Dents = new();
        public readonly bool[] Lung = new bool[2];
        public readonly List<Vector3> Quiet = new();         // the game's own cuts from those blows, made small (rest space)
        public readonly List<float> QuietR = new();          // .. to how small (on a head caved in by ours: nearly nothing)
        public float ChestWorn; public int ChestBlows; public bool GaveWay;
        public int Blows;
        public float LookAt;
    }
    private static readonly List<BodyBlow> bodyBlows = new();
    internal static int CrushHooks;
    // (94) a melee blow landed on his body: the cut the game books for it is looked for every frame for a while (as for heads), else its gore
    // showed up to 0.25 s before it was made small (owner: "gore is delayed with the sledgehammer, only on the chest")
    internal static float BodyBlowAt = -1f;
    private static IntPtr struckZone;
    private static float struckAt = -1f;
    private readonly Dictionary<int, Crushed> crushed = new();
    private bool crushBroken;
    private int crushErrors, crushLogs, crushesSinceLog, blowsSinceLog, lungsCrushedSinceLog;
    private float blowMost, crushDeepest, crushDrawn;

    private static float CrushK => Math.Clamp(Settings.Gore(Settings.BodyCrushing), 0f, 3f);

    // the game's melee code works a blow out on this part of him (GameHooks: MeleeInjury924.PartMass)
    internal static void NoteStruck(IntPtr zone) { struckZone = zone; struckAt = Time.fixedTime; }
    // .. and here it lands in the flesh (HumanoidTissue.Impact)
    internal static void NoteImpact(IntPtr zone, Vector3 at, Vector3 into, float j, float wide, float edge)
    {
        if (zone != struckZone || MathF.Abs(Time.fixedTime - struckAt) > 0.0001f)
        {
            // (he fell on it, or was thrown against something)
            if (fellAt.Count > 300) fellAt.Clear();
            if (j > 5f) fellAt[zone] = Time.time;
            if (j > 40f && FallsOn) BodyBlowAt = Time.time;      // (150: its cut looked for every frame, made small at once)
            return;
        }
        if (bodyBlows.Count < 32 && j > 5f && !float.IsInfinity(j)) { bodyBlows.Add(new BodyBlow { Zone = zone, At = at, In = into, J = j, Edge = edge, Wide = wide }); BodyBlowAt = Time.time; }
    }

    // Shot, he falls, and the game books where he lands as cuts of 400-500 cc in his back and his head: its own gore beside our
    // holes (owner: "if you shoot him in the upper chest, then it shows the base gore"). Made small, if he was shot just before.
    private static readonly Dictionary<IntPtr, float> fellAt = new();
    private int fallsQuietSinceLog, bumpsNotOpenedSinceLog;
    // (94: not only after a shot: hurt in any way before, by us or the game. Owner: "slight falls cause large wounds to where he was hit,
    // even pushing him over can open him up")
    private bool FellNow(RagdollBody b, float now) => !crushBroken && FellLately(b, now) && (FallsOn || HurtBefore(b, b.Id, now));      // (150: with our own gore for landings, anybody's)
    // anything of him hit something (not a melee blow) within 0.6 s
    private static bool FellLately(RagdollBody b, float now)
    {
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z != null && fellAt.TryGetValue(z.Pointer, out float at) && now - at < 0.6f && now >= at) return true;
        }
        return false;
    }
    // shot within 2 minutes, struck, or any gore of ours on him
    private bool HurtBefore(RagdollBody b, int id, float now)
    {
        if (roundAt.TryGetValue(b.Pointer, out float shot) && now - shot < 120f && now >= shot) return true;
        if (crushed.ContainsKey(id) || headStates.ContainsKey(id)) return true;
        foreach (var o in opens) if (o.Id == id && o.Body == b.Pointer) return true;
        return false;
    }

    private void UpdateCrush(float now)
    {
        if (crushBroken || CrushK <= 0f) bodyBlows.Clear();
        if (crushBroken) return;                             // (wounds have such dents too: those are kept with this switched off)
        try
        {
            if (bodyBlows.Count > 0)
            {
                // (one swing lands as several touches: the hardest on each part counts)
                for (int i = 0; i < bodyBlows.Count; i++)
                {
                    bool less = false;
                    for (int k = 0; k < bodyBlows.Count && !less; k++) less = k != i && bodyBlows[k].Zone == bodyBlows[i].Zone && (bodyBlows[k].J > bodyBlows[i].J || (bodyBlows[k].J == bodyBlows[i].J && k < i));
                    if (!less) BodyStruck(bodyBlows[i], now);
                }
                bodyBlows.Clear();
            }
            if (crushed.Count > 0) KeepCrushes(now);
        }
        catch (Exception e)
        {
            bodyBlows.Clear();
            if (crushErrors++ < 3) { Plugin.L.LogWarning($"Sanguine: crushed chests and limbs: {(crushErrors == 1 ? e.ToString() : e.Message)}"); return; }
            crushBroken = true;
            Plugin.L.LogWarning("Sanguine: chests and limbs can't be crushed (it failed)");
        }
    }

    private readonly Dictionary<IntPtr, float> struckLast = new();
    private void BodyStruck(BodyBlow q, float now)
    {
        blowsSinceLog++;
        blowMost = Math.Max(blowMost, q.J);
        var own = OwnBody();
        RagdollBody b = null;
        HitZone z = null;
        foreach (var o in bodies)
        {
            if (o == null || o.WasCollected || o.Pointer == own) continue;
            var parts = o.Parts;
            for (int i = 0; parts != null && i < parts.Count && z == null; i++) { var p = parts[i]; if (p != null && p.Pointer == q.Zone) { b = o; z = p; } }
            if (z != null) break;
        }
        if (z == null) return;
        if (colds.Count > 0 && FrozenBlow(z.Pointer, q.At, q.In.sqrMagnitude > 0.01f ? Unit(q.In) : SgDown, q.J, now)) return;      // (172)
        var region = z.Region;
        bool trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis;
        bool limb = region == BodyRegion.UpperArm || region == BodyRegion.Forearm || region == BodyRegion.Thigh || region == BodyRegion.Shin;
        string say = !trunk && !limb ? "not a part that caves in" : q.J < 45f ? "too light" : null;
        // (a blow at his head that caught his neck too: his head takes it, owner bludgeoning a head got a chest torn open to his chin)
        if (say == null && trunk)
            try { var hz = b.Head; if (hz != null) { HeadFrame(b, hz, out Vector3 hc, out _, out _, out _); if ((q.At - hc).magnitude < 0.17f) say = "by his head: the head takes that"; } }
            catch { }
        if (say == null && struckLast.TryGetValue(z.Pointer, out float was) && now - was < 0.18f && now >= was) return;      // (the same swing)
        int id = b.Id;
        if (say == null && !q.Fall && !q.Other && BladeInHand()) say = "by a blade: that cuts";
        if (say == null && limb && tornStates.TryGetValue((id, z.Index), out var ts) && ts.Done > 0) say = "it is torn off already";
        if (!q.Fall && !q.Other && (say == null || say is "too light" or "not a part that caves in" || say.StartsWith("by his head")) && !BladeInHand()) Bruise(b, z, q.At, q.J, q.Wide, now);
        if (say != null)
        {
            if (Settings.DebugLog.Value && crushLogs < 90 && q.J > 20f) { crushLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} struck: {q.J:0} J: {say}"); }
            return;
        }
        if (struckLast.Count > 200) struckLast.Clear();
        struckLast[z.Pointer] = now;

        var t = HumanoidTissue.For(b);
        if (t == null || t.sinkShare == null) return;
        int chain = HumanoidTissue.ChainOf(z);
        Vector3 rest = t.RestPoint(z, q.At);
        if (chain < 0 || !IsFiniteV(rest)) return;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, rest.y);
        float dx = rest.x - ax.x, dz = rest.z - ax.y;
        if (dx * dx + dz * dz < 0.02f * 0.02f)
        {
            Vector3 d = t.RestDirection(z, q.At, q.In * -1f);
            dx = d.x; dz = d.z;
        }
        if (!(dx * dx + dz * dz > 1e-8f)) { float a = Rand() * 6.2832f; dx = MathF.Cos(a); dz = MathF.Sin(a); }
        float theta = MathF.Atan2(dz, dx), r = t.CoreTo(chain, rest.y, theta);
        if (!(r > 0.015f && r < 0.4f)) return;
        var outward = Unit((Vector3)HumanoidTissue.FromRest60(z, new Vector3(ax.x + MathF.Cos(theta) * (r + 0.05f), rest.y, ax.y + MathF.Sin(theta) * (r + 0.05f))) - (Vector3)HumanoidTissue.FromRest60(z, new Vector3(ax.x + MathF.Cos(theta) * r, rest.y, ax.y + MathF.Sin(theta) * r)));

        var c = CrushedOf(b, id, t);
        c.Blows++;
        float k = 0.5f + 0.5f * CrushK, hard = Math.Clamp((q.J - 25f) / 225f, 0.08f, 1.25f);      // (a sledgehammer's 180-350 J: about 1)
        float deep, most;
        Cave dent;
        // a chest is dented by the first blow or two, then its ribs are gone and it gives way (owner)
        bool gives = false;
        if (region == BodyRegion.Chest)
        {
            c.ChestWorn += hard * k;
            c.ChestBlows++;
            // (95: a very hard first blow, >= 300 J, gives way at once: owner, "a sort of hole appears on hits there, instead of our gore")
            gives = c.GaveWay || ((c.ChestBlows >= 2 || CrushK >= 2f) && c.ChestWorn >= 1.35f) || q.J * k >= 300f;
            if (gives && !c.GaveWay && c.ChestBlows == 1) chestsAtOnceSinceLog++;
        }
        if (trunk)
        {
            deep = (0.006f + 0.038f * hard) * k;
            most = r * Math.Min(0.62f + 0.03f * Math.Max(0, c.Blows - 3), 0.82f);
            if (gives)
            {
                deep = Math.Max(deep, c.GaveWay ? 0.030f + 0.030f * hard : 0.062f + 0.020f * hard);
                // (and every blow after that drives it in farther and wider: it never stops changing)
                int past = Math.Max(0, c.ChestBlows - 3);
                most = Math.Min(r * Math.Min(0.72f + 0.025f * past, 0.90f), Math.Min(0.100f + 0.010f * past, 0.16f));
                deep += 0.004f * Math.Min(past, 8);
            }
            float wider = Math.Min(0.006f * Math.Max(0, c.Blows - 2), 0.045f);
            dent = Press(c, chain, z.Index, rest.y, theta, ax, r, deep, (gives ? 0.078f : 0.048f) + 0.020f * hard + wider, (gives ? 0.074f : 0.052f) + 0.016f * hard + wider * 0.8f, most, false);
        }
        else
        {
            // flat: a third of it from the struck side, some from behind it
            deep = r * (0.12f + 0.30f * hard) * k;
            most = r * 0.58f;
            dent = Press(c, chain, z.Index, rest.y, theta, ax, r, deep, r * 1.25f, 0.045f + 0.020f * hard, most, false);
            float r2 = t.CoreTo(chain, rest.y, theta + MathF.PI);
            if (r2 > 0.015f) Press(c, chain, z.Index, rest.y, theta > 0f ? theta - MathF.PI : theta + MathF.PI, ax, r2, deep * 0.55f, r2 * 1.25f, 0.045f + 0.020f * hard, r2 * 0.34f, true);
        }
        if (dent == null) return;
        ShowCrushes(t, c);
        float drawn = t.DrawnAtRest60(chain, dent.Rest);
        crushesSinceLog++;
        crushDeepest = Math.Max(crushDeepest, dent.Deep);
        if (float.IsFinite(drawn)) crushDrawn = Math.Max(crushDrawn, drawn);

        if (!q.Fall && !q.Other) BluntOpens(b, id, z, q, outward, hard, limb, limb ? dent.Deep / r : 0f, now);
        // ---- sound and blood
        bool bad = trunk ? dent.Deep > 0.042f : dent.Deep > r * 0.40f;
        if (gives) GoreSound(c.GaveWay ? GoreMix.Kind.Cave : GoreMix.Kind.Burst, q.At, 1.15f, 0.80f + 0.06f * Rand());
        else GoreSound(bad && deep > 0.02f ? GoreMix.Kind.Cave : GoreMix.Kind.Crunch, q.At, Math.Clamp(0.40f + hard * 0.5f, 0.4f, 1f), (trunk ? 0.84f : 1.05f) + 0.08f * Rand());
        if (q.J > 110f) HeadBlood((Vector3)q.At + outward * 0.02f, outward, 0.9f, (int)(5f + 14f * hard), now);
        NoteBleeding(q.At);
        if (rims.Count > 0) BloodyRims(q.At, q.J * 0.2f);
        string more = "";
        if (gives)
        {
            ChestOpens(b, t, c, z, id, chain, dent, (Vector3)q.At, outward, hard, now);
            more = c.GaveWay ? ", driven in farther" : ", HIS CHEST GIVES WAY";
            if (!c.GaveWay) chestsSinceLog++;
            c.GaveWay = true;
        }
        if (region == BodyRegion.Chest)
        {
            // what it does to his breathing
            if (gives) for (int i = 0; i < 2; i++) TellLung(b, c.Lung, (Vector3)q.At + RandomDir() * 0.1f, out _);
            if (dent.Deep > 0.034f && TellLung(b, c.Lung, q.At, out _)) { more += ", the lung under it crushed"; lungsCrushedSinceLog++; }
            if (bad && MouthAt(b, out Vector3 mouth, out Vector3 f, now)) HeadBlood(mouth + f * 0.01f, Unit(f + Vector3.up * 0.15f), 0.35f, (int)(8f + 12f * hard), now);
        }
        if (Settings.DebugLog.Value && crushLogs++ < 90)
        {
            int at = chain * 5 + HumanoidTissue.RegionOf(chain, rest.y);
            var fl = t.floors;
            Vector4 hold = fl != null && at < fl.Length ? (Vector4)fl[at] : default;
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name} {(q.Fall ? "landed on" : "struck")}: {q.J:0} J, {q.Wide * 100f:0.0} cm wide, edge {q.Edge * 1000f:0} mm (the game's last armour blow {MeleeInjury924.LastBlowE987:0}) -> {(trunk ? "caved in" : "flattened")} {dent.Deep * 100f:0.0} cm of {r * 100f:0.0}, the game draws it {drawn * 100f:0.0} cm in (its limits there {hold.x * 100f:0.0}, {hold.y * 100f:0.0}, {hold.z * 100f:0.0}, {hold.w * 100f:0.0}); blow {c.Blows}{more}");
        }
    }

    // a blade or a saw in his hands? (those cut; only what is blunt dents)
    private static bool IsBlade(WeaponModel m) => m is WeaponModel.Axe or WeaponModel.Machete or WeaponModel.Longsword or WeaponModel.Knife or WeaponModel.Katana or WeaponModel.Chainsaw;
    private bool BladeInHand() { var p = MeleeInHand(); return p != null && IsBlade(p.Model); }
    // (183) the melee weapon he holds, on a screen or in either hand in VR (there the game keeps it with the hand: MeleeRigNow is empty, so no cut in VR was ever taken for a blade's and
    // the game's own gore stayed; owner: "when i was testing vr, i noticed that the chainsaw gore has those shapes"). Two of them: the blade; two blades: the one swung faster
    private MeleeProfile inHand; private int inHandAt = -1;
    private MeleeProfile MeleeInHand()
    {
        if (inHandAt == Time.frameCount && (inHand == null || !inHand.WasCollected)) return inHand;
        inHandAt = Time.frameCount; inHand = null;
        try
        {
            var p = player;
            if (p == null || p.WasCollected) return null;
            inHand = p.MeleeRigNow?.P;
            if (inHand != null) return inHand;
            var hands = p.VrHands;
            float most = -1f;
            for (int i = 0; hands != null && i < hands.Length; i++)
            {
                var it = hands[i]?.Item;
                if (it == null || it.WasCollected) continue;
                var w = it.Rig?.P;
                if (w == null) continue;
                float v = IsBlade(w.Model) ? 100f : 0f;
                try { if (it.Body != null) v += Math.Min(((Vector3)it.Body.linearVelocity).magnitude, 50f); } catch { }
                if (v > most) { most = v; inHand = w; }
            }
        }
        catch { inHand = null; }
        return inHand;
    }
    /// <summary>the gun he holds, on a screen or in either hand in VR (the one that fired last can't be told: the first with a barrel)</summary>
    private RangedWeaponDefinition GunInHand()
    {
        var p = player;
        if (p == null || p.WasCollected) return null;
        try
        {
            if (p.VrDriving)
            {
                var hands = p.VrHands;
                for (int i = 0; hands != null && i < hands.Length; i++)
                {
                    var it = hands[i]?.Item;
                    if (it != null && !it.WasCollected && it.Rig == null && it.Def is { } d) return d;
                }
            }
        }
        catch { }
        return p.CurrentWeapon;
    }
    // has a blunt blow just landed on him?
    private bool BluntNow(RagdollBody b, int id, float now)
    {
        if (crushBroken || CrushK <= 0f || BladeInHand()) return false;
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            if (struckLast.TryGetValue(z.Pointer, out float at) && now - at < 0.4f && now >= at) return true;
            foreach (var q in bodyBlows) if (q.Zone == z.Pointer && q.J >= 45f) return true;
        }
        return false;
    }
    // The game books a hammer's blow as a cut of 60-300 cc as well: a red hole in his skin, where he should be dented.
    // It stays a small one (his injuries are as they were). (95: 3 mm, was 1 cm: that 2 cm red hole in the middle of a clean dent was
    // "a sort of hole appears on hits there", owner)
    private void QuietWounds(RagdollBody b, int id)
    {
        if (!Settings.GoreOn) return;                          // (183: nothing of ours in their place)
        var t = HumanoidTissue.Of(b);
        if (t == null) return;
        var c = CrushedOf(b, id, t);
        foreach (var w in burstBuf)
        {
            if (w.Head || w.Zone == null || c.Quiet.Count >= 160) continue;      // (110: 160, was 40: a machine's crushing books many)
            c.Quiet.Add(w.RestP); c.QuietR.Add(0.003f);
        }
        Requiet(t, c);
        // (one that gave way: they are in its hole)
        foreach (var o in opens) if (o.Id == id && o.Rim != null) o.Hold = true;
    }
    // The game books a blow on his head as a cut too, of 60-2500 cc: its own gore round our caved-in head (owner: "the base
    // game gore is still visible, mainly when caving heads in"). Made all but nothing while the head holds.
    private void QuietHead(RagdollBody b, int id)
    {
        if (!Settings.GoreOn) return;
        var t = HumanoidTissue.Of(b);
        if (t == null) return;
        var c = CrushedOf(b, id, t);
        foreach (var w in burstBuf)
        {
            if (!w.Head || w.Zone == null || c.Quiet.Count >= 160) continue;
            c.Quiet.Add(w.RestP); c.QuietR.Add(0.003f);
            headQuietSinceLog++;
        }
        Requiet(t, c);
    }
    private int headQuietSinceLog;
    private void Requiet(HumanoidTissue t, Crushed c)
    {
        var items = GameWounds.Of(t);
        if (!items.There) return;
        int n = items.Count, did = 0;
        for (int i = 0; i < n; i++)
        {
            var q = items[i];
            if (!(q.Radius > 0.0035f && q.Radius < 0.4f)) continue;
            Vector3 rest = q.Rest;
            float to = -1f;
            for (int k = 0; k < c.Quiet.Count; k++) if ((c.Quiet[k] - rest).sqrMagnitude < 4e-6f) { to = k < c.QuietR.Count ? c.QuietR[k] : 0.010f; break; }
            if (to <= 0f || q.Radius <= to + 0.0005f) continue;
            float was = q.Radius;
            q.Radius = to;
            q.Save();
            NoteSize(c.Id, q.Part, rest, RealSize(c.Id, rest, was), to);
            did++;
        }
        if (did == 0) return;
        dentChanges[c.Id] = dentChanges.TryGetValue(c.Id, out int dcn) ? dcn + 1 : 1;
        quietedSinceLog += did;
        Redraw(t, false);
    }
    // such a cut isn't an opening anything could fall out of, as long as the chest holds
    private bool IsQuiet(int id, Vector3 rest)
    {
        if (!crushed.TryGetValue(id, out var c) || c.GaveWay) return false;
        foreach (var p in c.Quiet) if ((p - rest).sqrMagnitude < 4e-6f) return true;
        return false;
    }

    // the ribs under it are gone: his skin bursts over them and there is a hole, its broken ribs driven in (FleshOpen, Why 5)
    private void ChestOpens(RagdollBody b, HumanoidTissue t, Crushed c, HitZone z, int id, int chain, Cave dent, Vector3 at, Vector3 outward, float hard, float now)
    {
        if (OpenK <= 0f || opensBroken || pitMat == null || tornMat == null || tornBroken) return;
        OpenWound o = null;
        foreach (var q in opens) if (q.Id == id && q.Body == b.Pointer && q.Chain == chain && q.Into == null && (q.Kind == 5 ? (q.Rest - dent.Rest).magnitude < 0.12f : q.Rim != null && Covers(q, dent.Rest, 0.03f)) && (o == null || q.Kind == 5)) o = q;
        bool first = o == null;
        if (first)
        {
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = z.Index, Chain = chain, Zone = z, Rest = dent.Rest, Seed = 0.05f + 0.9f * Rand(), Kind = 5, Wide = dent.Wide, Total = 4.5f });
            // (not a round one: it bursts along the ribs)
            for (int i = 0; i < 3; i++)
            {
                float a = 6.2831853f * (i + Rand() * 0.7f) / 3f, off = 0.035f + 0.030f * Rand(), y = dent.Rest.y + MathF.Sin(a) * off * 0.7f, th = dent.Theta + MathF.Cos(a) * off / 0.12f;
                Vector2 ax = HumanoidTissue.AxisXZ(chain, y);
                o.Places.Add((new Vector3(ax.x + MathF.Cos(th) * 0.12f, y, ax.y + MathF.Sin(th) * 0.12f), 30f));
            }
        }
        o.Places.Add((dent.Rest, 60f));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Cc += 120f * hard;
        o.Total += 4.5f * hard;
        o.Score = 2f;
        o.Hits++;
        o.LastAt = now;
        o.Why = "a crushing blow";
        o.Hard = 1f;
        o.Hold = true;
        o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
        // blood bursts out of it, bits of meat and rib with it
        HeadBlood(at + outward * 0.02f, outward, 1.1f, (int)(30f + 25f * hard), now);
        if (Settings.Gore(Settings.FleshChunks) <= 0f) return;
        int bits = (int)((first ? 8f : 4f) * Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)));
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        for (int i = 0; i < bits; i++)
        {
            var v = (outward * (0.5f + 1.1f * Rand()) + RandomDir() * 0.7f + Vector3.up * (0.3f * Rand())) * far;
            Throw(at + outward * 0.02f + RandomDir() * 0.03f, v, 0.006f + 0.010f * Rand(), i % 3 == 2 ? (byte)2 : (byte)0, b.Pointer, id, now);
        }
    }
    private int chestsSinceLog, quietedSinceLog, chestsAtOnceSinceLog;

    private Crushed CrushedOf(RagdollBody b, int id, HumanoidTissue t)
    {
        if (crushed.TryGetValue(id, out var c) && c.Tissue == t.Pointer) return c;
        if (crushed.Count > 60) crushed.Clear();
        return crushed[id] = new Crushed { B = b, Id = id, Tissue = t.Pointer };
    }

    // Flesh torn open has nothing under its edge any more to hold his skin up: it sinks in all round, the farther the more
    // of him is gone (owner: "doesnt cave in enough, just the top layer of skin comes off and you can see in him").
    // One dent for each wound, where that was first hit, laid before its hole is looked at.
    private void SinkRound(OpenWound o, HumanoidTissue t)
    {
        if (crushBroken || o.Kind == 5 || o.Kind == 10 || t.sinkShare == null) return;      // (a chest that gave way lies in its dent as it is; 110: crushed by a machine, its press is the dent)
        bool trunk = Trunkish(o.Zone.Region);
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, o.Rest.y);
        float theta = MathF.Atan2(o.Rest.z - ax.y, o.Rest.x - ax.x), r = t.CoreTo(o.Chain, o.Rest.y, theta);
        if (!(r > 0.015f && r < 0.4f)) return;
        float deep = Math.Min(FleshOpen.SinkFor(o.Total, trunk, r), r * 0.6f), wide = FleshOpen.SinkWide(FleshOpen.WideFor(o.Total, trunk, o.Rc), trunk, r);
        if (deep < 0.002f) return;
        var c = CrushedOf(o.B, o.Id, t);
        var d = o.Sink;
        if (d == null || !c.Dents.Exists(q => q.C == d))
        {
            if (c.Dents.Count >= 26) return;
            o.Sink = d = new Cave { Rest = new Vector3(ax.x + MathF.Cos(theta) * r, o.Rest.y, ax.y + MathF.Sin(theta) * r), Theta = theta, In = new Vector3(-MathF.Cos(theta), 0f, -MathF.Sin(theta)), Seed = o.Seed * 50f, Skin = true };
            c.Dents.Add((d, o.Chain, o.Part, false));
        }
        else if (deep < d.Deep + 0.0005f && wide < d.Wide + 0.001f) return;
        d.Deep = Math.Max(d.Deep, deep);
        d.Wide = Math.Max(d.Wide, wide);
        d.High = Math.Max(d.High, wide * (0.92f + 0.16f * Frac(o.Seed * 23.7f)));
        LayCave(t, o.Chain, d);
        ShowSink(t);
        // (halfway out from its middle it should be half as deep)
        o.Sunk = 0f;
        for (int i = 0; i < 4; i++)
        {
            float a = i * 1.5708f, y = d.Rest.y + MathF.Sin(a) * d.High * 0.6f, th = d.Theta + MathF.Cos(a) * d.Wide * 0.6f / r;
            Vector2 ax2 = HumanoidTissue.AxisXZ(o.Chain, y);
            float q = t.DrawnAtRest60(o.Chain, new Vector3(ax2.x + MathF.Cos(th) * r, y, ax2.y + MathF.Sin(th) * r));
            if (float.IsFinite(q)) o.Sunk += q * 0.25f;
        }
        sunkMost = Math.Max(sunkMost, d.Deep);
    }
    private float sunkMost;

    // a new dent, or an older one there driven farther in
    private Cave Press(Crushed c, int chain, int part, float y, float theta, Vector2 ax, float r, float deep, float wide, float high, float most, bool back)
    {
        var at = new Vector3(ax.x + MathF.Cos(theta) * r, y, ax.y + MathF.Sin(theta) * r);
        Cave d = null;
        float near = Math.Max(0.05f, wide * 0.8f);
        foreach (var (o, ch, _, bk) in c.Dents) if (ch == chain && bk == back && (o.Rest - at).magnitude < near && (d == null || o.Deep > d.Deep)) d = o;
        if (d != null)
        {
            d.Deep = Math.Max(d.Deep, deep) + Math.Min(d.Deep, deep) * 0.65f;
            d.Wide = Math.Min(wide * 1.5f, Math.Max(d.Wide, wide) + 0.004f);
            d.High = Math.Min(Math.Max(0.095f, high), Math.Max(d.High, high) + 0.006f);
        }
        else
        {
            if (c.Dents.Count >= 20) return null;
            c.Dents.Add((d = new Cave { Rest = at, Theta = theta, Wide = wide, High = high * (0.9f + 0.25f * Rand()), Deep = deep, Seed = Rand() * 50f, Skin = true }, chain, part, back));
        }
        d.In = new Vector3(-MathF.Cos(theta), 0f, -MathF.Sin(theta));
        d.Deep = Math.Min(d.Deep, most);
        return d;
    }

    private static void ShowCrushes(HumanoidTissue t, Crushed c)
    {
        foreach (var (d, chain, _, _) in c.Dents) LayCave(t, chain, d);
        ShowSink(t);
    }
    private static void ShowSink(HumanoidTissue t)
    {
        t.pulpDirty = true;
        t.pressVer54++;
        t.UploadSink();
        t.Show();
    }

    // how far in they press his skin there (rest space): what FlowCore.Open.cs must not take for a wound
    // (111: and a machine's flattening, PressIn in FlowCore.Press.cs)
    private float CrushedIn(int id, int chain, Vector3 p, float r) => OwnCrushIn(id, chain, p, r) + PressIn(id, chain, p);
    private float OwnCrushIn(int id, int chain, Vector3 p, float r)
    {
        if (!crushed.TryGetValue(id, out var c)) return 0f;
        if (c.Dents.Count == 0) return 0f;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, p.y);
        float most = 0f, theta = MathF.Atan2(p.z - ax.y, p.x - ax.x);
        foreach (var (d, ch, _, _) in c.Dents)
        {
            if (ch != chain) continue;
            float off = theta - d.Theta;
            off -= 6.2831853f * MathF.Round(off / 6.2831853f);
            float u = off * r / d.Wide, v = (p.y - d.Rest.y) / d.High, far = MathF.Sqrt(u * u + v * v), x = Math.Clamp((far - 0.2f) / 0.8f, 0f, 1f);
            if (far < 1.25f) most = Math.Max(most, d.Deep * 1.14f * (1f - x * x * (3f - 2f * x)) + 0.004f);
        }
        return most;
    }

    private static int DentCell(Cave d, int chain)
    {
        int way = (int)((d.Theta + MathF.PI) / 6.2831853f * SinkWays) & (SinkWays - 1);
        return ((chain * SinkRows + Math.Clamp((int)(d.Rest.y / SinkRow), 0, SinkRows - 1)) * SinkWays + way) * 2;
    }

    // the game lays its table anew now and then: they go in again; and a new CARL in the same body has none of them
    private void KeepCrushes(float now)
    {
        List<int> gone = null;
        foreach (var kv in crushed)
        {
            var c = kv.Value;
            if (now < c.LookAt && now > c.LookAt - 2f) continue;
            c.LookAt = now + 0.5f;
            if (c.B == null || c.B.WasCollected) { (gone ??= new()).Add(kv.Key); continue; }
            var t = HumanoidTissue.Of(c.B);
            if (t == null || t.Pointer != c.Tissue) { (gone ??= new()).Add(kv.Key); continue; }
            if (c.B.Id != c.Id)
            {
                (gone ??= new()).Add(kv.Key);
                foreach (var (d, chain, _, _) in c.Dents) Unpress(t, chain, d);
                ShowSink(t);
                continue;
            }
            if (c.Quiet.Count > 0) Requiet(t, c);
            var a = t.pressShare;
            int flat = 0;
            foreach (var (d, chain, _, _) in c.Dents) { int i = DentCell(d, chain); if (a == null || (i < a.Length && a[i] <= 0f)) flat++; }
            if (flat > 0 && c.Dents.Count > 0) ShowCrushes(t, c);
        }
        if (gone != null) foreach (int id in gone) crushed.Remove(id);
    }

    private static void Unpress(HumanoidTissue t, int chain, Cave d)
    {
        var a = t.pressShare;
        int lo = Math.Max(0, (int)((d.Rest.y - d.High) / SinkRow) - 1), hi = Math.Min(SinkRows - 1, (int)((d.Rest.y + d.High) / SinkRow) + 1);
        for (int i = (chain * SinkRows + lo) * SinkWays * 2, end = (chain * SinkRows + hi + 1) * SinkWays * 2; a != null && i < end && i < a.Length; i++) if (a[i] > 0f) a[i] = 0f;
    }

    // that arm or leg was torn off there: flat no longer (its torn ends are round)
    private void DropCrushes(int id, HumanoidTissue t, int part)
    {
        if (!crushed.TryGetValue(id, out var c)) return;
        int n = 0;
        foreach (var (d, chain, p, _) in c.Dents) if (p == part) { if (t != null) Unpress(t, chain, d); n++; }
        if (n == 0) return;
        c.Dents.RemoveAll(q => q.Part == part);
        if (t != null) { if (c.Dents.Count > 0) ShowCrushes(t, c); else ShowSink(t); }
    }

    // the lung nearest to the blow is crushed: the game's own injury, so he breathes, bleeds and dies of it as of any
    // other, and it is what makes him cough blood up here. false = it was already, or it can't be told.
    // told: which sides were told already (a crushed chest's, a sucking wound's: FlowCore.Sucking.cs); side: the one it was
    private bool TellLung(RagdollBody b, bool[] told, Vector3 at, out int side)
    {
        side = -1;
        try
        {
            var inj = b.Injuries;
            var hit = inj?.lungHit;
            var atlas = HumanoidInjuries.Atlas;
            if (hit == null || atlas == null || !Trunk(b, out TrunkFrame f)) return false;
            float least = float.MaxValue;
            for (int k = (int)OrganKind.LungL; k <= (int)OrganKind.LungR; k++)
            {
                var o = organPlaces[k];
                if (o == null || o.Atlas < 0) continue;
                int s = atlas[o.Atlas].Side;
                float off = (OrganAt(b, (OrganKind)k, f) - at).magnitude;
                if (s < 0 || s >= hit.Length || !(off < least)) continue;
                least = off;
                side = s;
            }
            if (side < 0 || side > 1 || told[side]) return false;
            told[side] = true;
            if (hit[side]) return false;
            inj.LungCollapse(side, 0.45f, 0.9f, 25f);
            hit[side] = true;
            return true;
        }
        catch (Exception e)
        {
            if (crushErrors++ < 3) Plugin.L.LogWarning($"Sanguine: the game can't be told of a crushed lung: {e.Message}");
            return false;
        }
    }

    private void ClearCrush() { crushed.Clear(); bodyBlows.Clear(); struckLast.Clear(); ClearPress(); ClearLandings(); }

    private string CrushStatus()
    {
        string s = crushBroken ? "chests and limbs can't be crushed" : $"chests and limbs crushed {crushesSinceLog} (blows on bodies {blowsSinceLog}, hardest {blowMost:0} J, hooks {CrushHooks} of 2; deepest {crushDeepest * 100f:0.0} cm, drawn {crushDrawn * 100f:0.0}; lungs crushed {lungsCrushedSinceLog}; chests given way {chestsSinceLog} (at the first blow {chestsAtOnceSinceLog}), the game's cuts from them made small {quietedSinceLog}; his skin sunk in round wounds by at most {sunkMost * 100f:0.0} cm)";
        chestsSinceLog = chestsAtOnceSinceLog = quietedSinceLog = crushesSinceLog = blowsSinceLog = lungsCrushedSinceLog = 0;
        blowMost = crushDeepest = crushDrawn = sunkMost = 0f;
        return s + "; " + PressStatus();
    }
}
