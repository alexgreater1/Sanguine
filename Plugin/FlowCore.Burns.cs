using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (101) Burnt skin (owner: "burnt skin first"). The game burns him part by part: each part's burn is a zone in his rest space
/// (HumanoidInjuries.BurnZones990: middle, reach, strength), and how badly each place of his skin is burnt is a stage 0..5
/// (BurnStageAt, the same sum its skin shader draws: reddened, pale, leathery, black). It has no blisters, no skin coming off,
/// no splits. Here: over each burnt part a sheet of his own skin (FleshOpen.MakeBurn), see-through but for what is ours, so the
/// game's burn colours show through it: blisters where he is burnt partway through, swelling as it burns on, some burst; the dead
/// skin come off in patches deeper, raw and weeping under it, its loose edge curled; charred skin split open in spindles down to
/// cooked fat and muscle. Made anew as the burn grows (each blister, patch and split keeps its place, and only grows).
/// Kept apart from the holes (opens): none of their insides, organs, sucking or dents has anything to do with a burn.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly List<OpenWound> burns = new();
    private float burnsLookAt;
    private bool burnsBroken;
    private Il2CppStructArray<UnityEngine.Vector4> burnZA, burnZB;
    private readonly Vector4[] zoneA = new Vector4[24], zoneB = new Vector4[24];
    private int zoneN;
    private int burnStageGame = -1;                          // BurnStageAt: -1 not tried yet, 0 can't be called (our own sum from the zones), 1 works
    private int burnWidenedSinceLog, burnLogs, burnsMadeSinceLog, burnsRegrownSinceLog, burnsNotSinceLog, burnBlistersSinceLog, burnPoppedSinceLog, burnPeelsSinceLog, burnSplitsSinceLog, burnOwnSumSinceLog, burnLooksSinceLog;
    private float burnTopSinceLog, burnStrongest;
    private static float BurnK => Math.Clamp(Settings.Gore(Settings.BurnWounds), 0f, 3f);
    private const int BurnsABody = 16, BurnsAll = 48;      // (102: 6 / 14 left most of a burning body bare; 103: a sheet on every burnt part, counted apart from the other torn rims)

    private void UpdateBurns(float now)
    {
        if (burnsBroken || tornMat == null || seamMat == null) return;
        if (BurnK <= 0f) { if (burns.Count > 0) ClearBurns(); return; }
        try
        {
            for (int i = burns.Count - 1; i >= 0; i--)
            {
                var o = burns[i];
                if (o.B == null || o.B.WasCollected || o.B.Pointer != o.Body || o.B.Id != o.Id || o.Zone == null || o.Zone.WasCollected) { DropBurn(i); continue; }
                // (its sheet went: he was cut apart through it, or too many torn rims. Not again for a while)
                if (o.Rim != null && !rims.Contains(o.Rim)) { o.Rim = null; o.DueAt = now + 8f; }
                if (o.Work != null && o.Work.IsCompleted)
                {
                    var w = o.Work;
                    o.Work = null;
                    if (w.IsFaulted) { BurnFail(w.Exception?.InnerException ?? w.Exception); return; }
                    BurnUp(o, w.Result, now);
                }
            }
            if (now < burnsLookAt) return;
            burnsLookAt = now + (Slow ? 0.5f : 0.25f);
            LookForBurns(now);
        }
        catch (Exception e) { BurnFail(e); }
    }

    private void BurnFail(Exception e)
    {
        burnsBroken = true;
        Plugin.L.LogWarning($"Sanguine: burnt skin switched off: {e}");
        ClearBurns();
    }

    private void DropBurn(int i)
    {
        var o = burns[i];
        if (o.Rim != null && rims.Remove(o.Rim)) DropRim(o.Rim);
        o.Rim = null;
        burns.RemoveAt(i);
    }

    private void ClearBurns()
    {
        ClearBurnFx();
        for (int i = burns.Count - 1; i >= 0; i--) DropBurn(i);
        burns.Clear();
    }

    // the zones of this body's burns (rest space: middle xyz, reach w; strength x, chain y (< 0 any), noisy edge z)
    private bool ReadBurnZones(HumanoidInjuries inj)
    {
        zoneN = 0;
        burnZA ??= new Il2CppStructArray<UnityEngine.Vector4>(24);
        burnZB ??= new Il2CppStructArray<UnityEngine.Vector4>(24);
        int n = inj.BurnZones990(burnZA, burnZB);
        n = Math.Clamp(n, 0, 24);
        for (int i = 0; i < 24; i++) { zoneA[i] = burnZA[i]; zoneB[i] = burnZB[i]; }
        zoneN = Math.Max(n, 17);
        return true;
    }

    private void LookForBurns(float now)
    {
        burnLooksSinceLog++;
        if (BeginBrands(now)) return;                        // (172: the cauterizer's and acid's own)
        int all = 0;
        foreach (var o in burns) if (o.Rim != null || o.Work != null) all++;
        OpenWound best = null; float bestK = 0f, bestS = 0f; Vector4 bestA = default;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            HumanoidInjuries inj;
            try { inj = b.Injuries; } catch { continue; }
            if (inj == null) continue;
            var depth = inj.BurnDepth;
            if (depth == null) continue;
            var parts = b.Parts;
            if (parts == null) continue;
            int np = Math.Min(Math.Min(depth.Length, parts.Count), 17);
            float most = 0f;
            for (int i = 0; i < np; i++) most = Math.Max(most, depth[i]);
            if (most < 0.02f) continue;
            if (!ReadBurnZones(inj)) continue;
            int id = b.Id, mine = 0;
            foreach (var o in burns) if (o.Id == id && o.Body == b.Pointer && (o.Rim != null || o.Work != null)) mine++;
            bool headBroken = headStates.TryGetValue(id, out var hs) && (hs.Done > 0 || hs.Caves.Count > 0 || hs.Off || hs.SpineOff);
            BurnHeat(b, inj, depth, now);
            // (183: a body only singed (a grenade's flash: 0.03-0.06, hardly pink) had 7-8 sheets of ours over all of him, made anew every second: the game's own pink is left there)
            float worst = 0f;
            for (int i = 0; i < np; i++) worst = Math.Max(worst, zoneB[i].x);
            float least = worst > 0.25f ? 0.02f : 0.10f;
            for (int i = 0; i < np; i++)
            {
                var a = zoneA[i]; var zb = zoneB[i];
                float strength = zb.x;
                burnStrongest = Math.Max(burnStrongest, strength);
                // (103: every burnt part, a little or a lot: its sheet is all of its skin, the game's own burn under it covered)
                if (strength < least || !(a.w > 0.01f)) continue;
                var z = parts[i];
                if (z == null || z.Body == null) continue;
                if (z.Region == BodyRegion.Head && headBroken) continue;      // (a broken or caved head has its own gore)
                OpenWound o = null;
                foreach (var q in burns) if (q.Brands == null && q.Id == id && q.Body == b.Pointer && q.Part == i) { o = q; break; }
                float k;
                if (o == null)
                {
                    if (mine >= BurnsABody || all >= BurnsAll) continue;
                    k = 10f + strength;                       // (new ones first, the most burnt of them)
                }
                else
                {
                    if (o.Work != null || now < o.DueAt || now - o.MadeAt < (o.Rim == null ? 1.2f : Slow ? 4f : 2f)) continue;
                    float grew = MathF.Abs(strength - o.Cc) + MathF.Abs(a.w - o.Want) * 4f + (new Vector3(a.x, a.y, a.z) - o.Rest).magnitude * 2f;
                    // (102: or the burn reached the edge of what was looked at: wider)
                    if (o.BurnHv > o.Hv + 0.005f) grew += 0.06f;
                    // (183: .. and the oftener it was made, the more it takes)
                    if (o.Rim != null && grew < Math.Min(0.09f + 0.02f * o.Tries, 0.24f)) continue;
                    k = grew + (o.Rim == null ? 1f : 0f);
                }
                if (k <= bestK) continue;
                if (o == null) o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = i, Zone = z, Chain = HumanoidTissue.ChainOf(z), Seed = Rand(), Why = "fire", Kind = 9 };
                best = o; bestK = k; bestA = a; bestS = strength;
            }
        }
        if (best == null) return;
        if (!burns.Contains(best)) burns.Add(best);
        ReadBurnZones(best.B.Injuries);                      // (its own body's zones again, for our sum)
        BeginBurn(best, bestA, bestS, now);
    }

    private void BeginBurn(OpenWound o, Vector4 a, float strength, float now)
    {
        // (102: tried again in 3 s if nothing comes of it; BurnUp sets it again. Was MaxValue and never set back: every part was
        // looked at once only, a part not burnt enough yet then never again; owner, "nothing appears other than some blisters")
        o.DueAt = now + 3f;
        o.Began = now;
        o.MadeAt = now;           // (tried: not again for a moment, whatever comes of it)
        var t = HumanoidTissue.Of(o.B);
        if (t == null) return;
        var c = new Vector3(a.x, a.y, a.z);
        o.Cc = strength; o.Want = a.w; o.Rest = c; o.Tries++;
        if (o.Rim == null || o.Rc <= 0f)
        {
            // where his skin is nearest the middle of the burn (it lies toward where the flames touched him); or, from the middle of the
            // part, the side the eye is on
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, c.y);
            float dx = c.x - ax.x, dz = c.z - ax.y, off = MathF.Sqrt(dx * dx + dz * dz);
            float th = MathF.Atan2(dz, dx);
            float rc0 = SkinRadius(t, o.Chain, new Vector3(ax.x + MathF.Cos(th) * 0.1f, c.y, ax.y + MathF.Sin(th) * 0.1f));
            if (!(off > 0.3f * Math.Max(rc0, 0.02f)) && viewCam != null)
            {
                try
                {
                    var eye = (Vector3)viewCam.transform.position;
                    float bestD = -9f;
                    for (int s = 0; s < 8; s++)
                    {
                        float ts = s * 0.785398f;
                        var p = (Vector3)HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x + MathF.Cos(ts) * 0.08f, c.y, ax.y + MathF.Sin(ts) * 0.08f));
                        var m = (Vector3)HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, c.y, ax.y));
                        float d = Vector3.Dot((p - m).normalized, (eye - m).normalized);
                        if (d > bestD) { bestD = d; th = ts; }
                    }
                }
                catch { }
            }
            o.ThFirst = o.Th0 = th;
            o.Y0 = c.y;
            o.Rc = SkinRadius(t, o.Chain, new Vector3(ax.x + MathF.Cos(th) * 0.1f, o.Y0, ax.y + MathF.Sin(th) * 0.1f));
            if (!(o.Rc > 0.012f && o.Rc < 0.4f)) { o.Rc = 0f; return; }
            try { o.Alive = !o.B.Dead; } catch { o.Alive = false; }
        }
        o.LookU = o.LookV = 0f;
        // (103: as long as the part from the start: its sheet covers all of its skin)
        float partHv = o.Zone.Region switch { BodyRegion.Head => 0.15f, BodyRegion.Hand or BodyRegion.Foot => 0.13f, BodyRegion.Forearm or BodyRegion.Shin => 0.19f, BodyRegion.UpperArm or BodyRegion.Thigh => 0.23f, _ => 0.30f };
        o.Hv = Math.Max(Math.Max(Math.Clamp(a.w * 1.1f + 0.02f, 0.06f, 0.30f), partHv), Math.Min(o.BurnHv, 0.34f));
        if (o.Brands != null) o.Hv = Math.Clamp(a.w + 0.022f, 0.045f, 0.15f);
        if (!Lattice(o)) return;
        o.Shape.Burn = true;
        o.Shape.BurnK = BurnK;
        LookInto(o, now);
    }

    // (LookInto, before the shape is worked out beside the game) how badly each place of the lattice is burnt: the game's own stage
    private void BurnStages(OpenWound o, FleshOpen f, HumanoidTissue t)
    {
        const int G = FleshOpen.G;
        var st = f.Stage;
        HumanoidInjuries inj = null;
        try { inj = o.B.Injuries; } catch { }
        Il2CppSystem.Nullable<UnityEngine.Vector3> none = null;
        bool game = burnStageGame != 0 && inj != null;
        if (game)
        {
            try
            {
                if (Il2CppInterop.Runtime.Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr == IntPtr.Zero) game = false;
                else none = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            catch { game = false; }
            if (!game) { burnStageGame = 0; Plugin.L.LogWarning("Sanguine: the game's burn stages can't be asked (no Nullable<Vector3>): worked out from its burn zones instead"); }
        }
        float gameMost = 0f, ownMost = 0f;
        for (int j = 0; j < G; j += 2)
            for (int i = 0; i < G; i += 2)
            {
                int k = j * G + i;
                var p = openRest[k];
                float own = OwnBurnStage(p, o.Chain);
                ownMost = Math.Max(ownMost, own);
                float s = own;
                if (game)
                {
                    try
                    {
                        s = inj.BurnStageAt(new UnityEngine.Vector3(p.x, p.y, p.z), o.Chain, none);
                        // (102: its stages are whole steps (1.0 where ours says 1.7): the part of a step from ours, up to the next one)
                        if (s > 0.5f) s = Math.Max(s, Math.Min(own, s + 0.95f));
                        if (burnStageGame < 0) { burnStageGame = 1; if (Settings.DebugLog.Value) Plugin.L.LogInfo("Sanguine: the game's own burn stages read for burnt skin"); }
                    }
                    catch (Exception e)
                    {
                        game = false; burnStageGame = 0; s = own;
                        Plugin.L.LogWarning($"Sanguine: the game's burn stages can't be asked ({e.GetType().Name}: {e.Message}): worked out from its burn zones instead");
                    }
                }
                gameMost = Math.Max(gameMost, s);
                st[k] = s;
            }
        // (the game says nothing burnt where its zones say there is: its skin's own arrays weren't filled. Ours then)
        bool useOwn = game && gameMost < 0.5f && ownMost >= 2f;
        if (useOwn)
        {
            burnOwnSumSinceLog++;
            for (int j = 0; j < G; j += 2) for (int i = 0; i < G; i += 2) { int k = j * G + i; st[k] = OwnBurnStage(openRest[k], o.Chain); }
        }
        // (102: burnt out to the lattice's ends: wider next time. 104: worked out on the one field over all of him, FleshOpen.MakeBurn -> BurnWiden)
        for (int j = 0; j < G; j += 2) for (int i = 1; i < G; i += 2) st[j * G + i] = (st[j * G + i - 1] + st[j * G + i + 1]) * 0.5f;
        for (int j = 1; j < G; j += 2) for (int i = 0; i < G; i++) st[j * G + i] = (st[(j - 1) * G + i] + st[(j + 1) * G + i]) * 0.5f;
        // (its steps 0..5 a ramp, not stairs)
        var tmp = (float[])st.Clone();
        for (int j = 0; j < G; j++)
            for (int i = 0; i < G; i++)
            {
                float sum = 0f; int n = 0;
                for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) { int x = i + a, y = j + b; if (x < 0 || y < 0 || x >= G || y >= G) continue; sum += tmp[y * G + x]; n++; }
                st[j * G + i] = sum / n;
            }
        // (logged when it got a stage further: it is looked at every second while it burns)
        if (Settings.DebugLog.Value && burnLogs < 60 && MathF.Floor(Math.Max(gameMost, useOwn ? ownMost : 0f)) > o.BurnSaid)
        {
            o.BurnSaid = MathF.Floor(Math.Max(gameMost, useOwn ? ownMost : 0f));
            var hist = new int[6];
            foreach (float s in st) hist[Math.Clamp((int)(s + 0.5f), 0, 5)]++;
            burnLogs++;
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} burnt (zone strength {o.Cc:0.00}, reach {o.Want * 100f:0.0} cm): stages over its {G}x{G} lattice {string.Join("/", hist)} (0..5), the most {gameMost:0.0} by the game's own sum, {ownMost:0.0} by ours{(useOwn ? ": ours used" : burnStageGame == 0 ? " (ours used: the game's can't be asked)" : "")}");
        }
    }

    // the game's older sum, from the zones as read: how badly that place is burnt, 0..5 (not in steps)
    private float OwnBurnStage(Vector3 p, int chain)
    {
        float v = 0f;
        for (int i = 0; i < zoneN && i < 24; i++)
        {
            var a = zoneA[i]; var b = zoneB[i];
            if (!(b.x > 0f) || !(a.w > 1e-4f)) continue;
            if (b.y >= 0f && MathF.Abs(b.y - chain) > 0.5f) continue;
            float d = (p - new Vector3(a.x, a.y, a.z)).magnitude, R = a.w;
            float t = Math.Clamp((d - 0.75f * R) / (0.33f * R), 0f, 1f);
            v = Math.Max(v, (1f - t * t * (3f - 2f * t)) * b.x);
        }
        return FleshOpen.StageOfSum(v);
    }

    // (104) the burn zones of all of him in his skin's bind space (one place for every part, whatever pose he lies in), and its own bone's
    // space -> there: one field of how burnt he is, read the same by every part's sheet (FleshOpen.BindStage). Which bones' parts are burnt
    // (they have a sheet of their own): back
    private bool[] BurnBind(OpenWound o, FleshOpen f, int own)
    {
        var grip = o.Grip;
        if (grip?.Binds == null || own < 0 || own >= grip.Binds.Length) return null;
        SkinnedMeshRenderer smr; RagdollBody b = o.B;
        try { smr = b.Skin; } catch { return null; }
        var bones = smr?.bones;
        var parts = b.Parts;
        if (bones == null || parts == null) return null;
        f.ToBindM = new Pose3(grip.Binds[own].inverse).Rows();
        var burnt = new bool[grip.Binds.Length];
        var zs = new List<Vector4>(); var ss = new List<float>();
        int np = Math.Min(parts.Count, 17);
        // (172) the cauterizer's: only the places it was held at
        if (o.Brands != null)
        {
            var bone = bones[own];
            if (bone == null) return null;
            burnt[own] = true;
            foreach (var q in o.Brands)
            {
                if (!(q.S > 0.01f)) continue;
                Vector3 w = (Vector3)HumanoidTissue.FromRest60(o.Zone, q.Rest);
                if (!IsFiniteV(w)) continue;
                Vector3 bp = new Pose3(grip.Binds[own].inverse).Point((Vector3)bone.InverseTransformPoint(w));
                zs.Add(new Vector4(bp.x, bp.y, bp.z, q.R)); ss.Add(q.S);
            }
            np = 0;
        }
        for (int i = 0; i < np && i < zoneN; i++)
        {
            var a = zoneA[i]; var zb = zoneB[i];
            if (!(zb.x > 0.005f) || !(a.w > 0.01f)) continue;
            var z = parts[i];
            if (z == null || z.Body == null) continue;
            int bi = BoneAmong(smr, z.Body.transform);
            if (bi < 0 || bi >= grip.Binds.Length || bi >= bones.Length || bones[bi] == null) continue;
            Vector3 w = (Vector3)HumanoidTissue.FromRest60(z, new Vector3(a.x, a.y, a.z));
            if (!float.IsFinite(w.x)) continue;
            Vector3 loc = (Vector3)bones[bi].InverseTransformPoint(w);
            Vector3 bp = new Pose3(grip.Binds[bi].inverse).Point(loc);
            zs.Add(new Vector4(bp.x, bp.y, bp.z, a.w)); ss.Add(zb.x);
            if (zb.x < 0.02f) continue;
            burnt[bi] = true;
            try
            {
                int kk = 0;
                for (var q = z.Piece; q != null && kk < 12; q = q.Next, kk++)
                {
                    if (q.Body == null) continue;
                    int pi = BoneAmong(smr, q.Body.transform);
                    if (pi >= 0 && pi < burnt.Length) burnt[pi] = true;
                }
            }
            catch { }
        }
        f.BindZ = zs.ToArray(); f.BindS = ss.ToArray(); f.BindN = zs.Count; f.FineStage = o.Brands != null;
        f.BodySeed = (o.Id % 97) * 1.37f + 3f;
        return burnt;
    }

    private void BurnUp(OpenWound o, OpenMade m, float now)
    {
        var f = m.Shape;
        o.Shape = null;
        BurnWiden(o, f);
        if (m.Part == null || o.Bone == null)
        {
            burnsNotSinceLog++;
            o.DueAt = now + 1f;              // (102: looked at again as the fire goes on)
            if (Settings.DebugLog.Value && o.Rim == null && o.Looks <= 1 && burnLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: burnt, but hardly (the most {f.BurnTop:0.0} of 5 on its own skin)");
            return;
        }
        var was = o.Rim;
        var r = new TornRim
        {
            Wound = true, Caved = true, Gash = true, Clean = true, Burn = true, Zone = o.Zone, Of = o.B, Bone = o.Bone, Bind = o.Bind, Body = o.Body, Id = o.Id, At = f.At, Out = f.Out, Way = f.Out,
            Seed = o.Seed, Born = was != null ? was.Born : now, Skin = SkinColor(o.B), Down = o.Bone.InverseTransformDirection(Vector3.down), Soak = 0f, Pulses = 0, Opening = false,
            EdgeAt = f.EdgeAt, EdgeW = f.EdgeW, FloorAt = f.FloorAt, Deep = f.Floor, Wide = f.Mean,
            BindRows = f.ToBindM, BodySeed = f.ToBindM != null ? 0.05f + (f.BodySeed % 7.3f) * 0.123f : 0f
        };
        if (was != null)
        {
            r.Film = was.Film; r.FilmAsked = was.FilmAsked; r.Cuts = was.Cuts; r.Pieces = was.Pieces;
            r.Sun = was.Sun; r.SunWant = was.SunWant; r.SunAt = was.SunAt; r.SunShown = was.SunShown;
            TakeProbeSlot(was, r);
            rims.Remove(was);
        }
        string with = "";
        if (m.Others != null && m.Others.Length > 0 && o.Own >= 0)
        {
            var bonesNow = o.B.Skin?.bones;
            var binds = o.Grip.Binds;
            var back = binds[o.Own].inverse;
            r.Others = new OtherBone[m.Others.Length];
            for (int i = 0; i < r.Others.Length; i++)
            {
                int q = m.Others[i];
                var to = bonesNow != null && q < bonesNow.Length ? bonesNow[q] : null;
                r.Others[i] = new OtherBone { T = to, Bind = binds[q] * back, Seam = m.Seams[i], Joined = m.Joined[i], Piece = PieceWith(o.Zone, to) };
                if (Settings.DebugLog.Value) with += (i > 0 ? ", " : "") + (to != null ? to.name : "a bone that is gone");
            }
        }
        MakeRim(r, m.Part);
        if (m.Pit != null) MakePit(r, m.Pit);
        foreach (var mesh in new[] { r.Mesh, r.PitMesh }) { if (mesh == null) continue; var bx = mesh.bounds; mesh.bounds = new Bounds(bx.center, (Vector3)bx.size + new Vector3(0.7f, 0.7f, 0.7f)); }
        BendWound(r);
        r.Mid = f.At;
        FindWhatItLiesOn(r, now);
        RimLook(r, 0f);
        if (was != null) DropRim(was);
        o.Rim = r;
        o.Made = f;
        o.MadeAt = now;
        o.DueAt = now + (o.Brands != null ? 0.2f : 1f);      // (102: and made anew as it burns on)
        o.Mean = f.Mean;
        o.Deep = f.Floor;
        if (was == null) burnsMadeSinceLog++; else burnsRegrownSinceLog++;
        burnBlistersSinceLog = Math.Max(burnBlistersSinceLog, f.BurnBlisters);
        burnPoppedSinceLog = Math.Max(burnPoppedSinceLog, f.BurnPopped);
        burnPeelsSinceLog = Math.Max(burnPeelsSinceLog, f.BurnPeels);
        burnSplitsSinceLog = Math.Max(burnSplitsSinceLog, f.BurnSplits);
        burnTopSinceLog = Math.Max(burnTopSinceLog, f.BurnTop);
        if (Settings.DebugLog.Value && burnLogs++ < 90)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? "burnt further" : "BURNT SKIN")}: burnt up to stage {f.BurnTop:0.0} of 5 over {f.BurnWide * 100f:0} cm; {f.BurnBlisters} blisters ({f.BurnPopped} burst), {f.BurnPeels} patches of skin come off, {f.BurnSplits} splits in charred skin{(f.BurnSplits > 0 ? $" down to {f.Floor * 100f:0.0} cm" : "")}, {f.BurnCraters} places burnt right through (to the bone); {f.BindN} burn zones of his in one field{(f.BurnHotP != null ? $", {f.BurnHotP.Length} places smoking" : "")}; {m.Part.P.Count + (m.Pit?.P.Count ?? 0)} points{(f.BurnRound ? " all the way round it" : "")}, {f.BurnTheirs} of them left to the parts beside it, {(with.Length > 0 ? "bends with " + with : "on one bone")}; worked out in {m.Ms:0} ms beside the game");
    }

    // (104) which of his parts are on fire now (the game's OnFire / flameNow; or the burn still growing): their burns are hot, embers
    // glow in the char and sparks fly; it cools over ~20 s after, smokes for a minute or two
    private void BurnHeat(RagdollBody b, HumanoidInjuries inj, Il2CppStructArray<float> depth, float now)
    {
        Il2CppStructArray<float> on = null, flame = null;
        try { on = inj.OnFire; flame = inj.flameNow; } catch { }
        float sum = 0f;
        for (int i = 0; i < zoneN && i < 24; i++) if (zoneB[i].x > 0.005f) sum += zoneB[i].x;
        foreach (var o in burns)
        {
            if (o.Id != b.Id || o.Body != b.Pointer || o.Brands != null) continue;
            int i = o.Part;
            bool fire = false;
            try
            {
                if (on != null && i < on.Length && on[i] > 0f) fire = true;
                if (flame != null && i < flame.Length && flame[i] > 0.02f) fire = true;
            }
            catch { }
            float d = i < depth.Length ? depth[i] : 0f;
            if (d > o.LastCc + 0.003f) fire = true;
            o.LastCc = Math.Max(o.LastCc, d);
            if (fire) { o.FireAt = now; burnsOnFireSinceLog++; }
            o.Heat = MathF.Exp(-(now - o.FireAt) / 20f);
            hottestSinceLog = Math.Max(hottestSinceLog, o.Heat);
            if (o.Rim != null && (MathF.Abs(o.Heat - o.Rim.Heat) > 0.03f || (o.Heat < 0.01f && o.Rim.Heat > 0f)))
            {
                o.Rim.Heat = o.Heat < 0.01f ? 0f : o.Heat;
                o.Rim.Redo = true;
            }
            // (one burn over all of him: a part's sheet is made again when his whole burn changed, not only its own zone)
            if (MathF.Abs(sum - o.BurnAll) > 0.25f && o.Rim != null && o.Work == null && now - o.MadeAt > 2.5f) { o.BurnAll = sum; o.DueAt = Math.Min(o.DueAt, now); o.Cc = -1f; }
        }
    }

    // (102) burnt out to the lattice's two ends: a wider one next time
    private void BurnWiden(OpenWound o, FleshOpen f)
    {
        if (o.Brands == null && f.BurnEdgeHot && o.Hv < 0.339f && o.BurnHv < Math.Min(0.34f, o.Hv * 1.3f) - 0.001f) { o.BurnHv = Math.Min(0.34f, o.Hv * 1.3f); burnWidenedSinceLog++; }
    }

    private int burnsOnFireSinceLog; private float hottestSinceLog;
    private string BurnStatus()
    {
        int shown = 0;
        foreach (var o in burns) if (o.Rim != null) shown++;
        string s = burnsBroken ? "burnt skin OFF (failed)" : BurnK <= 0f ? "burnt skin off" :
            $"burnt skin on {shown} parts (made {burnsMadeSinceLog}, grown {burnsRegrownSinceLog}, not burnt enough {burnsNotSinceLog}, widened {burnWidenedSinceLog}; most on one: blisters {burnBlistersSinceLog}, burst {burnPoppedSinceLog}, skin come off {burnPeelsSinceLog}, splits {burnSplitsSinceLog}; deepest stage {burnTopSinceLog:0.0}, strongest burn zone {burnStrongest:0.00}; the game's stages {(burnStageGame == 1 ? "read" : burnStageGame == 0 ? "NOT readable, ours used" : "not asked yet")}{(burnOwnSumSinceLog > 0 ? $", ours used where it said none {burnOwnSumSinceLog}x" : "")}; on fire seen {burnsOnFireSinceLog}x, hottest {hottestSinceLog:0.00}; {BurnFxStatus()}); {ClothStatus()}";
        burnWidenedSinceLog = burnsMadeSinceLog = burnsRegrownSinceLog = burnsNotSinceLog = burnBlistersSinceLog = burnPoppedSinceLog = burnPeelsSinceLog = burnSplitsSinceLog = burnOwnSumSinceLog = burnLooksSinceLog = 0;
        burnTopSinceLog = burnStrongest = hottestSinceLog = 0f; burnsOnFireSinceLog = 0;
        return s;
    }
}
