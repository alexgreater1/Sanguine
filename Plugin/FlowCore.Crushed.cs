using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (113) Crushed skin (owner: "the effect that the base game uses where it literally squishes him flat doesnt look good, and its still there,
/// so we should replace it"; setting CrushedSkin). The game presses a part flat on its own coarse grid (HumanoidTissue.Compress -> PressDent51:
/// 16 ways round him, 2 cm rows), so it looks like clay: flat facets, hard creases. His bones and colliders are flattened too, so he has to stay
/// that flat. Over each part a machine pressed flat lies a sheet of his own skin as ours (built as the burn sheets are, FleshOpen.MakeBurn with
/// Crush): smoothed over the creases (never deeper than the game draws him), and drawn crushed by how far each place is pressed in: reddened,
/// bruised purple, dark and taut with burst vessels, then the skin split open where squeezed hardest (fat squeezed up, mashed muscle), burst
/// open and torn off the flesh in places, blood seeping out. The game's own flattened look is covered where it is pressed in.
/// </summary>
internal sealed partial class FlowCore
{
    private readonly List<OpenWound> crushSheets = new();
    private float crushSheetsLookAt;
    private bool crushSheetsBroken;
    private int crushBodyTurn;
    private int crushMadeSinceLog, crushRegrownSinceLog, crushNotSinceLog, crushSkinLogs, crushSplitsSinceLog, crushBurstsSinceLog, crushPeelsSinceLog;
    private float crushTopSinceLog, crushSmoothedSinceLog, crushDentSinceLog;
    private static bool CrushSkinOn => PressK > 0f && Settings.Gore(Settings.CrushedSkin);
    private const int CrushSheetsABody = 16, CrushSheetsAll = 32;

    private void UpdateCrushSheets(float now)
    {
        if (crushSheetsBroken || tornMat == null || seamMat == null) return;
        if (!CrushSkinOn) { if (crushSheets.Count > 0) ClearCrushSheets(); return; }
        try
        {
            for (int i = crushSheets.Count - 1; i >= 0; i--)
            {
                var o = crushSheets[i];
                if (o.B == null || o.B.WasCollected || o.B.Pointer != o.Body || o.B.Id != o.Id || o.Zone == null || o.Zone.WasCollected) { DropCrushSheet(i); continue; }
                // (its sheet went: he was cut apart through it, or too many torn rims. Not again for a while)
                if (o.Rim != null && !rims.Contains(o.Rim)) { o.Rim = null; o.DueAt = now + 8f; }
                if (o.Work != null && o.Work.IsCompleted)
                {
                    var w = o.Work;
                    o.Work = null;
                    if (w.IsFaulted) { CrushSheetFail(w.Exception?.InnerException ?? w.Exception); return; }
                    CrushUp(o, w.Result, now);
                }
            }
            // (177: every pressed part gets its sheet at once, one a frame: one a look, they came up one after the other over a second or two, the
            // game's clay look between them)
            while (crushDue.Count > 0)
            {
                var (o, y) = crushDue[0];
                crushDue.RemoveAt(0);
                if (o.Rim != null || o.Work != null || o.B == null || o.B.WasCollected || o.B.Id != o.Id || o.Zone == null || o.Zone.WasCollected || !crushSheets.Contains(o)) continue;
                var dt = HumanoidTissue.For(o.B);
                if (dt == null) continue;
                BeginCrush(o, dt, y, now);
                break;
            }
            if (now < crushSheetsLookAt || pressFlat.Count == 0) return;
            // (116: every 0.2 s while a machine presses someone, then every 1.5 s: it asked the game ~2000 times a look, for ever)
            bool pressing = false;
            foreach (var kv in pressFlat) if (PressedLately(kv.Key, now, 2.5f)) { pressing = true; break; }
            crushSheetsLookAt = now + (pressing ? 0.12f : 1.5f);
            LookForCrushes(now);
        }
        catch (Exception e) { CrushSheetFail(e); }
    }

    private void CrushSheetFail(Exception e)
    {
        crushSheetsBroken = true;
        Plugin.L.LogWarning($"Sanguine: crushed skin switched off: {e}");
        ClearCrushSheets();
    }

    private void DropCrushSheet(int i)
    {
        var o = crushSheets[i];
        if (o.Rim != null && rims.Remove(o.Rim)) DropRim(o.Rim);
        o.Rim = null;
        crushSheets.RemoveAt(i);
    }

    private void ClearCrushSheets()
    {
        for (int i = crushSheets.Count - 1; i >= 0; i--) DropCrushSheet(i);
        crushSheets.Clear();
    }

    // one body a look (the ones a machine pressed): each part's flattening measured (3 rows x 16 ways); a part pressed in >= 8 mm gets a sheet,
    // made anew when its flattening changed
    private readonly List<int> crushIds = new();
    private void LookForCrushes(float now)
    {
        crushIds.Clear();
        foreach (var kv in pressFlat) crushIds.Add(kv.Key);
        if (crushIds.Count == 0) return;
        crushIds.Sort();
        int id = crushIds[(crushBodyTurn++ & 0x7FFFFFFF) % crushIds.Count];
        RagdollBody b = null;
        foreach (var q in bodies) if (q != null && !q.WasCollected && q.Id == id) { b = q; break; }
        if (b == null || Wrecked(id, now)) return;                   // (186)
        var t = HumanoidTissue.For(b);
        var parts = b.Parts;
        if (t == null || parts == null) return;
        int mine = 0, all = 0;
        foreach (var o in crushSheets) { if (o.Rim == null && o.Work == null) continue; all++; if (o.Id == id && o.Body == b.Pointer) mine++; }
        OpenWound best = null; float bestK = 0f, bestY = 0f;
        // (114: in the owner's test none was ever made, "pressed in at most 0.0 cm": the part's middle was taken from its HitZone's own
        // transform and only three rows round it were looked at. Now from its body's centre of mass, over all of its length, the parts the
        // machine pressed; what each one came to is logged)
        bool say = Settings.DebugLog.Value && crushLookLogs < 24;
        var said = say ? new System.Text.StringBuilder() : null;
        for (int i = 0; i < parts.Count && i < 17; i++)
        {
            var z = parts[i];
            if (z == null || z.Body == null) continue;
            var region = z.Region;
            if (region == BodyRegion.Head) continue;                 // (his head has its own: caved in, crushed flat)
            int chain = HumanoidTissue.ChainOf(z);
            if (chain < 0 || chain > 4) continue;
            OpenWound o = null;
            foreach (var q in crushSheets) if (q.Id == id && q.Body == b.Pointer && q.Part == i) { o = q; break; }
            bool touched = false;
            try { touched = pressParts.TryGetValue((id, z.Index), out var pp0) && pp0.CMost > 0.01f; } catch { }
            if (!touched && o == null) continue;
            Vector3 rest;
            try { rest = t.RestPoint(z, z.Body.worldCenterOfMass); } catch (Exception e) { said?.Append($"{z.name}: no rest point ({e.GetType().Name}); "); continue; }
            if (!IsFiniteV(rest)) { said?.Append($"{z.name}: no rest point; "); continue; }
            float half = Trunkish(region) ? 0.16f : region == BodyRegion.Hand || region == BodyRegion.Foot ? 0.05f : 0.13f;
            float most = 0f, sum = 0f, atY = rest.y;
            for (float y = Math.Max(0.01f, rest.y - half); y <= rest.y + half + 1e-4f; y += 0.03f)
            {
                Vector2 ax = HumanoidTissue.AxisXZ(chain, y);
                for (int s = 0; s < 16; s += 2)
                {
                    float th = (s + 0.5f) * MathF.PI / 8f - MathF.PI;
                    float d = PressIn(id, chain, new Vector3(ax.x + MathF.Cos(th) * 0.05f, y, ax.y + MathF.Sin(th) * 0.05f));
                    sum += d;
                    if (d > most) { most = d; atY = y; }
                }
            }
            said?.Append($"{z.name} {most * 100f:0.0} cm{(o?.Rim != null ? " (has one)" : o?.Work != null ? " (being made)" : "")}; ");
            if (most < 0.005f) continue;
            if (o == null)
            {
                o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = i, Zone = z, Chain = chain, Seed = Rand(), Why = "a machine pressing it flat", Kind = 11, Cc = -1f, Rest = rest, DueAt = 0f };      // (114: DueAt starts at never: none was ever made)
                crushSheets.Add(o);                                  // (all at once: each one's sheet then knows which parts beside it have one)
            }
            float k;
            if (o.Rim == null && o.Work == null)
            {
                if (now < o.DueAt || mine >= (Slow ? 6 : CrushSheetsABody) || all >= CrushSheetsAll) continue;
                o.Cc = sum; o.Want = most; o.DueAt = now + 2f;
                crushDue.Add((o, rest.y));
                mine++; all++;
                continue;
            }
            else
            {
                if (o.Work != null || now - o.MadeAt < (Slow ? 1.8f : 0.8f)) continue;
                // (117: only while the machine still presses him. After it, his rows were measured round wherever his part's middle had
                // moved to and came out different: the owner's crushed thigh was made anew 22 times, popping as he lay or was moved)
                if (!PressedLately(id, now, 2.5f)) continue;
                float grew = MathF.Abs(sum - o.Cc) / Math.Max(o.Cc, 0.05f) + MathF.Abs(most - o.Want) * 40f;
                if (grew < 0.15f) continue;
                k = grew;
            }
            if (k > bestK) { best = o; bestK = k; bestY = rest.y; best.Cc = sum; best.Want = most; }
        }
        if (say && (best != null || said.Length > 0)) { crushLookLogs++; Plugin.L.LogInfo($"Sanguine: body {id} looked at for crushed skin (pressed in at most): {said}-> {(best != null ? best.Zone.name + " to be made" : "none to make now")}"); }
        if (best != null) BeginCrush(best, t, bestY, now);
        if (crushSheets.Count > 120) crushSheets.RemoveAll(q => q.Rim == null && q.Work == null);
    }
    private int crushLookLogs;
    private readonly List<(OpenWound O, float Y)> crushDue = new();

    private void BeginCrush(OpenWound o, HumanoidTissue t, float y, float now)
    {
        o.DueAt = now + 2f;
        o.Began = now;
        o.MadeAt = now;
        if (o.Rim == null || o.Rc <= 0f)
        {
            // (the side the eye is on: it goes all the way round anyway)
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, y);
            float th = 0f;
            if (viewCam != null)
            {
                try
                {
                    var eye = (Vector3)viewCam.transform.position;
                    var m = (Vector3)HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x, y, ax.y));
                    float bestD = -9f;
                    for (int s = 0; s < 8; s++)
                    {
                        float ts = s * 0.785398f;
                        var p = (Vector3)HumanoidTissue.FromRest60(o.Zone, new Vector3(ax.x + MathF.Cos(ts) * 0.08f, y, ax.y + MathF.Sin(ts) * 0.08f));
                        float d = Vector3.Dot((p - m).normalized, (eye - m).normalized);
                        if (d > bestD) { bestD = d; th = ts; }
                    }
                }
                catch { }
            }
            o.ThFirst = o.Th0 = th;
            o.Y0 = y;
            o.Rc = SkinRadius(t, o.Chain, new Vector3(ax.x + MathF.Cos(th) * 0.1f, y, ax.y + MathF.Sin(th) * 0.1f));
            if (!(o.Rc > 0.012f && o.Rc < 0.4f))
            {
                if (Settings.DebugLog.Value && crushSkinLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: no crushed skin, his skin's radius there reads {o.Rc * 100f:0.0} cm");
                o.Rc = 0f; return;
            }
            try { o.Alive = !o.B.Dead; } catch { o.Alive = false; }
        }
        o.LookU = o.LookV = 0f;
        float partHv = o.Zone.Region switch { BodyRegion.Hand or BodyRegion.Foot => 0.13f, BodyRegion.Forearm or BodyRegion.Shin => 0.19f, BodyRegion.UpperArm or BodyRegion.Thigh => 0.23f, _ => 0.30f };
        o.Hv = Math.Max(partHv, Math.Min(o.BurnHv, 0.34f));
        if (!Lattice(o))
        {
            if (Settings.DebugLog.Value && crushSkinLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: no crushed skin, it can't be laid over his skin there (the game's rest space doesn't carry over to it)");
            return;
        }
        o.Shape.Crush = true;
        o.Shape.BurnK = Math.Clamp(PressK, 0.3f, 2f);
        LookInto(o, now);
        if (o.Work == null && Settings.DebugLog.Value && crushSkinLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: no crushed skin, nothing asked of the game there");
    }

    // (LookInto) how far each place of the lattice is pressed in, as a stage 0..5 (5: flat, mashed); share of the part's radius
    private void CrushStages(OpenWound o, FleshOpen f)
    {
        const int G = FleshOpen.G;
        var st = f.Stage;
        float r0 = Math.Max(f.R0, 0.025f), k = 0.6f + 0.4f * Math.Min(PressK, 2f), most = 0f;
        for (int q = 0; q < G * G; q++)
        {
            float pp = f.Pp[q];
            most = Math.Max(most, pp);
            // (115: owner, "it looks a bit weird ... could be more gruesome": pressed in 4 cm his chest only reached stage 1.8, nothing split or
            // tore. Now by the share of his radius or by how far it is pressed in, whichever is more: 1 cm ~1.8, 3 cm ~3.6, 4 cm ~4.3, 5.5 cm 5)
            st[q] = pp > 0.0005f ? 5f * MathF.Pow(Math.Clamp(Math.Max(pp / r0 * k / 0.45f, pp * k / 0.055f), 0f, 1f), 0.6f) : 0f;
        }
        var tmp = (float[])st.Clone();
        for (int j = 0; j < G; j++)
            for (int i = 0; i < G; i++)
            {
                float sum = 0f; int n = 0;
                for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) { int x = i + a, y = j + b; if (x < 0 || y < 0 || x >= G || y >= G) continue; sum += tmp[y * G + x]; n++; }
                st[j * G + i] = sum / n;
            }
        crushDentSinceLog = Math.Max(crushDentSinceLog, most);
    }

    // (LookInto) his skin's bind space (a mottle the same where two parts' sheets meet), and which bones' parts have a crushed sheet of their own
    private bool[] CrushBind(OpenWound o, FleshOpen f, int own)
    {
        var grip = o.Grip;
        if (grip?.Binds == null || own < 0 || own >= grip.Binds.Length) return null;
        SkinnedMeshRenderer smr;
        try { smr = o.B.Skin; } catch { return null; }
        if (smr == null) return null;
        f.ToBindM = new Pose3(grip.Binds[own].inverse).Rows();
        f.BodySeed = (o.Id % 97) * 1.37f + 3f;
        var pressed = new bool[grip.Binds.Length];
        foreach (var q in crushSheets)
        {
            if (q.Id != o.Id || q.Body != o.Body || q.Zone == null || q.Zone.WasCollected || q.Zone.Body == null) continue;
            try
            {
                int bi = BoneAmong(smr, q.Zone.Body.transform);
                if (bi >= 0 && bi < pressed.Length) pressed[bi] = true;
                int kk = 0;
                for (var p = q.Zone.Piece; p != null && kk < 12; p = p.Next, kk++)
                {
                    if (p.Body == null) continue;
                    int pi = BoneAmong(smr, p.Body.transform);
                    if (pi >= 0 && pi < pressed.Length) pressed[pi] = true;
                }
            }
            catch { }
        }
        return pressed;
    }

    private void CrushUp(OpenWound o, OpenMade m, float now)
    {
        var f = m.Shape;
        o.Shape = null;
        BurnWiden(o, f);
        if (m.Part == null || o.Bone == null)
        {
            crushNotSinceLog++;
            o.DueAt = now + 1.5f;
            if (Settings.DebugLog.Value && o.Rim == null && crushSkinLogs++ < 40) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} pressed in {o.Want * 100f:0.0} cm by a machine: too little for crushed skin (stage {f.BurnTop:0.0} of 5 at most)");
            return;
        }
        var was = o.Rim;
        var r = new TornRim
        {
            PressedAs = o.PressedAs, Wound = true, Caved = true, Gash = true, Clean = true, Burn = true, Crush = true, Zone = o.Zone, Of = o.B, Bone = o.Bone, Bind = o.Bind, Body = o.Body, Id = o.Id, At = f.At, Out = f.Out, Way = f.Out,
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
        o.DueAt = now + 1f;
        o.Mean = f.Mean;
        o.Deep = f.Floor;
        if (was == null) crushMadeSinceLog++; else crushRegrownSinceLog++;
        crushSplitsSinceLog = Math.Max(crushSplitsSinceLog, f.BurnSplits);
        crushBurstsSinceLog = Math.Max(crushBurstsSinceLog, f.BurnCraters);
        crushPeelsSinceLog = Math.Max(crushPeelsSinceLog, f.BurnPeels);
        crushTopSinceLog = Math.Max(crushTopSinceLog, f.BurnTop);
        crushSmoothedSinceLog = Math.Max(crushSmoothedSinceLog, f.CrushSmoothed);
        if (Settings.DebugLog.Value && crushSkinLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? "crushed further" : "CRUSHED SKIN")}: pressed in up to {o.Want * 100f:0.0} cm by a machine (stage {f.BurnTop:0.0} of 5, its radius {f.R0 * 100f:0.0} cm), the game's creases smoothed over by up to {f.CrushSmoothed * 1000f:0.0} mm; {f.BurnSplits} splits, {f.BurnCraters} burst open, {f.BurnPeels} patches of skin torn off; {m.Part.P.Count + (m.Pit?.P.Count ?? 0)} points{(f.BurnRound ? " all the way round it" : "")}, {f.BurnTheirs} of them left to the parts beside it, {(with.Length > 0 ? "bends with " + with : "on one bone")}; worked out in {m.Ms:0} ms beside the game");
    }

    private string CrushSkinStatus()
    {
        int shown = 0;
        foreach (var o in crushSheets) if (o.Rim != null) shown++;
        string s = crushSheetsBroken ? "crushed skin OFF (failed)" : !CrushSkinOn ? "crushed skin off (the game's flattened look)" :
            $"crushed skin over flattened parts {shown} (made {crushMadeSinceLog}, made anew {crushRegrownSinceLog}, too little {crushNotSinceLog}; pressed in at most {crushDentSinceLog * 100f:0.0} cm, stage {crushTopSinceLog:0.0}, the game's creases smoothed by up to {crushSmoothedSinceLog * 1000f:0.0} mm; most on one: splits {crushSplitsSinceLog}, burst {crushBurstsSinceLog}, skin torn off {crushPeelsSinceLog})";
        crushMadeSinceLog = crushRegrownSinceLog = crushNotSinceLog = crushSplitsSinceLog = crushBurstsSinceLog = crushPeelsSinceLog = 0;
        crushTopSinceLog = crushSmoothedSinceLog = crushDentSinceLog = 0f;
        return s;
    }
}
