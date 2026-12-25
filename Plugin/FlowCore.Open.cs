using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Flesh torn open (0.6.4, owner's pick; setting FleshTearing): where a shotgun close by, an explosion, an axe or a
/// few bullets in one place have made a big hole in a trunk or a limb, there is a real hole, deeper with every hit: his
/// skin has sunk in round it (SinkRound) and is dragged in over its edge, and it is full of what was in him: fat, muscle in
/// strands and lumps, stumps of broken ribs, clots (the shape: FleshOpen.cs and FleshOpen.Make.cs, made on threads of its
/// own; the hole: CarlFlowPit.shader, its flesh: CarlFlowFlesh.cginc).
/// The game only dents his skin there. The first build laid the new flesh over that dent: no depth, and it hung in the
/// air as soon as the next hit changed the dent (owner's capture). Now the dent is cut away where our hole is, and how
/// far it goes is asked for again (HumanoidTissue.DrawnAtRest60 on a lattice over his skin) whenever the game's dent
/// is another one: with every new wound, and by looking now and then. Over a joint it bends with both bones.
/// Shown, bled on and moved by the same code as torn heads (TornRim, its Wound set).
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class OpenWound
    {
        public RagdollBody B; public IntPtr Body; public int Id, Part, Chain;
        public HitZone Zone;
        public Vector3 Rest;                                 // its middle (rest space), weighed by what was taken out
        public float Cc, Wide, Score, Total, Seed, Hard = 1f, DueAt = float.MaxValue, LastAt;      // Score: towards opening; Total: all of it, for how deep
        public int Hits;
        public string Why = "";
        public bool Alive;
        public float JointCm;                                // (98) how far the joint nearest it is (cm)
        public bool Surgical;                                // (162) his belly or chest opened by the surgeon: not sunk in round it, more of what is behind it to be seen
        public bool HeadHole;                                // (99) a shot's hole in his head (scalp, skull, brain), not a gash or a cave
        public bool MadeBlown;                               // (106) it has grown into a blown-out side of his head (> 7 cm across)
        public float BreakSeenAt = -1f;                      // (130) when his head was first seen broken while it was there
        public float OffFixedAt = -9f; public int OffFixed, Tries;
        public float SetWide, SetDeep, Share; public bool Eaten, Flayed;      // (169) as wide and deep as another mod says (acid); how much of a hole it counts as (TooManyOpens); eaten by acid; skinned
        public float SteelMost;                              // (148) a steel bar's hole: as wide as it may get (it is booked again and again as he slides)
        public float FireAt = -999f, Heat, LastCc, FxSmoke, FxSpark, FxAsh, FloorY = float.NegativeInfinity, FloorAt = -9f, BurnAll;                    // (104) burnt skin: when its part was last on fire; how hot it still is (0..1: embers, smoke)
        public float BurnHv, BurnSaid = -1f;                 // (BurnSaid: the stage last logged)                                 // (102) burnt skin: its lattice widened, the burn reached its edge                       // (102) made anew last because its edge stood off his skin
        public bool Bullet;                                  // (100) a bullet's own hole in his body or a limb (skin, fat, muscle, its track), until pellets or a blast tear it wider
        // being looked at
        public FleshOpen Shape; public int Looks;
        public FleshOpen Made; public float MadeTh, MadeY, MadeRc;      // the one that shows, and where its lattice lay
        public int Kind = -1;                                // what opened it first (FleshOpen.Why): it keeps that look
        public OpenWound Into;                               // grown into this one: goes as soon as that is made anew
        public readonly List<(Vector3 At, float R)> Also = new();      // .. and what this one took in
        public readonly List<(Vector3 At, float Cc)> Places = new();   // where he was hit (rest space)
        public Vector3 TunA, TunB; public float TunR; public int Tunnels;      // shot right through: the game's tunnel (our rest space, FlowCore.Open.Through.cs)
        public float Want; public bool Hold;                 // how wide it should be (FlowCore.Open.Dent.cs); the game's dent has to be held to that again
        public readonly List<SeenOrgan> Organs = new(); public float OrgansAt; public int OrganSig, SeenOrgans; public string OrgansSaid = "";      // (FlowCore.Open.Inside.cs)
        public Cave Sink; public float Sunk;                 // how his skin was sunk in round it (SinkRound); what the game draws of that halfway out
        public Cave Caved; public bool Blunt;                // Kind 6: a head caved in, our own gore over that dent (FlowCore.Heads.Cave.cs, FleshOpen.Cave.cs)
        public float CavA, CavB, CavDeep;                    // .. round the deepest one, as far as all his head's dents reach
        public bool Gash; public string Weapon = "";         // a blade's: cut open along the lines it took (FlowCore.Open.Gash.cs, FleshOpen.Gash.cs)
        public readonly List<(Vector3 A, Vector3 B, float Deep, int Hits)> Cuts = new();      // .. those lines (rest space), how deep the game cut, how many blows along each
        public float ChopAt = -9f; public int ChopCut = -1;  // .. the last blow: when, and the line it made (one swing's craters come over a few frames: the same line)
        public readonly List<Stroke> Strokes = new();        // (168) .. and those that bend, as a hand went (FlowCore.Open.Strokes.cs)
        public readonly List<PeelStrip> Peels = new();       // (169; 8 and Surgical) the strips of his skin pulled loose by hand, each with its flap (FlowCore.Surgeon.Peel.cs)
        public Vector3? PeelJawsAt; public PeelStrip PeelHeld; public float WideU, PeelSaid;      // .. where the jaws were when it was last looked at, if they hold one; how far its lattice reaches round him
        public Vector3 PeelRest; public float Graze, GrazeCc; // (8) pellets along his skin: the way they went along it (rest space, by how much they grazed), how much of what hit grazed
        public float Th0, ThFirst, Y0, Rc, Hu, Hv, MidU, MidV, LookU, LookV, Mean, Deep;
        public bool Edge;
        public HisGrip Grip; public Pose3 ToBone; public Matrix4x4 Bind; public Transform Bone; public int Own;
        public Task<OpenMade> Work;
        public TornRim Rim;
        public float Began, MadeAt, ProbeAt; public double AskMs;
        public Task<TornHead.Part> Turn; public TornRim TurnOf; public Vector3 TurnDown; public float TurnAt; public bool MadeRibs; public int MadeBones; public float MadeSeed, MadeHard; public int[] OthersIx; public Vector3[] PoseAt; public float PoseNext;      // (158) what hangs off it, as he lies now (FlowCore.Hanging.cs)
        public float[] PressedAs; public readonly Vector3[] ProbeP = new Vector3[10]; public readonly float[] ProbeD = new float[10], ProbePp = new float[10]; public int Probes;      // some places, and how deep the game drew them when this was made (ProbePp: 114, how far a machine had pressed his skin in there)
        public bool Ripped;                                  // (168) his skin splitting round a joint he is pulled apart at (FlowCore.Rip.cs): goes when that part is off
        public bool WaitNext;                                // (91) the next one is waited for in its frame (his jaw torn loose)
        public readonly List<Melt> Melts = new(); public float MeltShown, AcidAt = -99f, AcidStab, EatenAt, EatenK; public bool EatenThrough; public int SlitSeen = -1;      // (172) where acid has eaten into him (FlowCore.Acid.cs; 8 and Surgical)
        public List<Brand> Brands; public float BrandAll, BrandSaid;      // (172) a burn of the cauterizer's (or of acid) rather than a fire's: its own places (FlowCore.Surgeon.Iron.cs)
        public float SearedAt = -99f;                        // (172) when it was cauterized or stapled shut
        public readonly List<Vector3> Pins = new();          // (172) staples across it (rest space): it doesn't gape there (FlowCore.Staples.cs)
        public bool Pulled => Kind == 8 && Surgical;
        public bool IsJaw => Kind == 6 && Caved != null && Caved.Jaw;
    }
    private sealed class OpenMade { public TornHead.Part Part, Pit, Guard, Piece; public FleshOpen Shape; public double Ms; public int[] Others; public Vector3[] Seams; public bool[] Joined; }
    private Material guardMat, guardBackMat;                                       // (87: over his skin sunk in round a hole: CarlFlowPitGuard)
    private int guardsMadeSinceLog, exitsOpenedSinceLog; private float guardDeepest;

    private Material pitMat, woundMat, pitEndMat, insideMat;                       // (woundMat: tornMat, after the hole: its edge hangs into it)
    private Material burnMat;                                                      // (103: burnt skin, the seam shader at 2460 with no depth written)
    private Material seamMat;                                                      // (86: woundMat with the game's picture in a sheet's outer band: CarlFlowTornSeam)
    private readonly List<OpenWound> opens = new();
    private bool opensBroken;
    private int openErrors, openLogs, opensSinceLog, opensNotSinceLog;
    private float openMost;

    private static float OpenK => Math.Clamp(Settings.Gore(Settings.FleshTearing), 0f, 3f);

    private void OpensFail(Exception e)
    {
        foreach (var o in opens) { o.Shape = null; o.Work = null; o.DueAt = float.MaxValue; }
        if (++openErrors < 4) { Plugin.L.LogWarning($"Sanguine: flesh torn open: {(openErrors == 1 ? e.ToString() : e.Message)}"); return; }
        opensBroken = true;
        Plugin.L.LogWarning("Sanguine: flesh doesn't tear open (it failed)");
    }

    private static bool Trunkish(BodyRegion r) => r == BodyRegion.Chest || r == BodyRegion.Pelvis;
    private static bool PeelOn => Settings.Gore(Settings.SkinPeeling);

    // (8) A wound of the game's under skin peeled off is only that deep: no opening his organs could come out of
    private bool UnderPeel(int id, Vector3 rest)
    {
        foreach (var o in opens)
            if (o.Id == id && o.Kind == 8 && (o.Rim != null ? Covers(o, rest, 0.02f) : (o.Rest - rest).magnitude < Math.Max(o.Want, 0.04f))) return true;
        return false;
    }

    // (8) the way the pellets went along his skin, in the (u, v) of its lattice as it lies now
    private static bool PeelUV(OpenWound o, out float pu, out float pv)
    {
        pu = pv = 0f;
        if (!(o.PeelRest.sqrMagnitude > 1e-12f) || !(o.Rc > 0.01f)) return false;
        Where(o, o.Rest, o.Th0, o.Y0, o.Rc, out float u0, out float v0);
        Where(o, o.Rest + Unit(o.PeelRest) * 0.02f, o.Th0, o.Y0, o.Rc, out float u1, out float v1);
        float x = u1 - u0, y = v1 - v0, l = MathF.Sqrt(x * x + y * y);
        if (!(l > 1e-4f)) return false;
        pu = x / l; pv = y / l;
        return true;
    }

    // one look's new wounds of one body (burstBuf)
    private void OpenShot(RagdollBody b, int id, float now)
    {
        float k = OpenK;
        if (k <= 0f || opensBroken || pitMat == null || tornMat == null || tornBroken || b.Pointer == OwnBody()) return;
        bool blast = now - ExplodedAt < 0.8f && now >= ExplodedAt, shotNow = roundAt.TryGetValue(b.Pointer, out float hitAt) && now - hitAt < 0.35f && now >= hitAt;
        bool pellets = shotNow && now - PelletsHitAt < 0.5f && now >= PelletsHitAt, axe = false, bare = false;
        // (110) under one of the game's machines: its cuts for that made small; where a part bursts, ours (FlowCore.Press.cs)
        // (148) on one of the building site's steel bars: the wounds it made as a bullet's own are (in, and out the other side); others made small
        // (164) the surgeon's cuts, told to the game with its own stabs: small under ours
        if (!shotNow && !blast && SurgeonCuts(b, id, now)) return;
        if (!shotNow && !blast && Wrecked(id, now)) { wreckQuietSL++; QuietWounds(b, id); return; }      // (186: ours are laid where he is torn, not one more for each of the game's)
        bool steel = !shotNow && !blast && SteelWounds(b, id);
        if (steel) shotNow = true;
        if (!shotNow && !blast && PressedNow(b, now) && !BladeCutNow(now)) { PressQuiet(b, id, false); return; }
        string weapon = "";
        if (!shotNow && !blast)
        {
            try { var p = MeleeInHand(); axe = p != null && p.Model == WeaponModel.Axe; bare = p == null && !MachineBladeNow(b, now); if (p != null) weapon = p.Model.ToString(); else if (!bare) weapon = "a machine's blade"; }      // (169: another mod's machine cuts him: gashes of ours)
            catch { }
        }
        // (a hammer dents him, FlowCore.Crush.cs: what the game takes for a cut there was a small hole hanging over the dent)
        bool blunt = !shotNow && !blast && !axe && !bare && BluntNow(b, id, now);
        if (blunt) { QuietWounds(b, id); return; }
        // (94) no blade went in, no shot, no blast: he fell, was pushed over, bumped into something, or a blow too light to dent him.
        // Before, with a weapon in hand, that was taken for "a blade" (cc / 35: the game's 400-1000 cc for a fall tore him open at once),
        // and held bare-handed it grew the holes he had. Owner: "slight falls cause large wounds ..., even pushing him over can open him up"
        bool stab = now - LastStabAt < 0.5f && now >= LastStabAt;
        if (!shotNow && !blast)
        {
            bool cutNow = stab;
            for (int i = 0; i < bladeBuf.Count && !cutNow; i++) cutNow = bladeBuf[i].Cut;
            bool fellNow = FellLately(b, now);
            if (!cutNow && (fellNow || !bare))
            {
                float fell = 0f;
                foreach (var w in burstBuf) if (!w.Head) fell += w.Cc;
                bool hurt = (fellNow && FallsOn) || HurtBefore(b, id, now);
                if (hurt) QuietWounds(b, id);
                if (fellNow) fallsQuietSinceLog++; else bumpsNotOpenedSinceLog++;
                if (Settings.DebugLog.Value && openLogs < 160 && fell > 20f) { openLogs++; Plugin.L.LogInfo($"Sanguine: body {id} {(fellNow ? "fell or was pushed over" : "was knocked (no blade, no shot)")}: the game's {fell:0} cc of wounds for that {(hurt ? "made small" : "left to it")}, nothing torn open"); }
                return;
            }
        }
        float loud = 0f;
        Vector3 loudAt = default;
        bool melee = !shotNow && !blast && !bare;
        // (8) where the shot came from: pellets that hit him along his skin peel a flap of it off
        Vector3 eye = default;
        bool peelOk = false;
        if (pellets && PeelOn) try { if (viewCam != null) { eye = viewCam.transform.position; peelOk = true; } } catch { }
        for (int wi = 0; wi < burstBuf.Count; wi++)
        {
            var w = burstBuf[wi];
            // (a blade on his head or neck: a gash there too, while his head is whole; owner, "head wounds seem unchanged", "the base
            // game gore shows on all neck melee injuries")
            bool headGash = w.Head && melee && wi < bladeBuf.Count && bladeBuf[wi].Cut && GashesOn && (!headStates.TryGetValue(id, out var hsG) || (hsG.Done == 0 && !hsG.Off) || (!hsG.Off && !hsG.Hinged && OnWhatStands(b, id, w.RestP)));      // (177: and on what still stands of a broken one)
            // (99) a shot in his head: a hole of its own where it went in (or out), while his head is whole and nothing of ours is
            // there already (owner: "the head wounds are preset gore ... dynamic gore, which would put it where you actually injure him")
            bool headHole = w.Head && !headGash && (shotNow || blast) && w.Zone != null && w.Zone.Region == BodyRegion.Head && HeadHolesOn && HeadHoleMay(b, id, w.RestP, w.Zone, pellets || blast, now);
            if ((w.Head && !headGash && !headHole) || w.Zone == null) continue;
            if (w.Cc > loud) { loud = w.Cc; loudAt = HumanoidTissue.FromRest60(w.Zone, w.RestP); }
            var r = w.Zone.Region;
            if (!headGash && !headHole && !Trunkish(r) && r != BodyRegion.UpperArm && r != BodyRegion.Forearm && r != BodyRegion.Thigh && r != BodyRegion.Shin) continue;
            if (tornStates.TryGetValue((id, w.Zone.Index), out var ts) && ts.Done > 0) continue;
            if (headGash) gashHeadsSinceLog++;
            int chain = HumanoidTissue.ChainOf(w.Zone);
            // (100) a bullet in his body, an arm or a leg: a hole of its own where it went in, as in his head (owner: "these new types of
            // bullet holes should work everywhere, not just the head"). Pellets and blasts tear him open as before
            bool bodyHole = !w.Head && !headHole && !headGash && shotNow && !pellets && !blast && BodyHolesOn;
            // (a shotgun's pellets and a grenade's bits are one wound, if they hit him not too far apart)
            float size = MathF.Pow(w.Cc * 1e-6f / 2.09f, 1f / 3f), reach = headHole ? pellets || blast ? 0.06f : 0.022f : Trunkish(r) ? pellets || blast ? 0.14f : 0.12f : 0.085f;
            OpenWound o = null;
            // (a blade's cut: a gash along it, not a hole. Along one it already has, or crossing it: that one; inside a hole: the hole)
            var bl = wi < bladeBuf.Count ? bladeBuf[wi] : default;
            bool gash = melee && bl.Cut && GashesOn;
            // (94: a melee wound that isn't a blade's cut is his fall or a knock, not a hole)
            if (melee && !bl.Cut && !stab) { meleeNotCutSinceLog++; continue; }
            // (87) where a round went out of him: a wound of our own at once (owner: "exit wounds ... they're just the base gore that would
            // be on the front but placed on the back"): one already there for that, or a hole of ours it came out of
            bool exitW = w.Exit && shotNow && !blast && !headGash && !gash;
            if (exitW)
            {
                foreach (var q in opens)
                {
                    if (q.Id != id || q.Body != b.Pointer || q.Chain != chain || q.Gash || q.Kind == 6 || q.Into != null || q.HeadHole != headHole) continue;
                    bool near = headHole ? (q.Rim != null && Covers(q, w.RestP, 0.006f)) || (q.Rest - w.RestP).magnitude < (pellets ? 0.05f : 0.018f)
                                         : q.Kind == 7 ? (q.Rim != null ? Covers(q, w.RestP, 0.015f) || (q.Rest - w.RestP).magnitude < 0.03f : (q.Rest - w.RestP).magnitude < (pellets ? 0.08f : 0.045f))
                                            : q.Kind == 8 ? (q.Rim != null && Covers(q, w.RestP, 0.02f)) || (q.Rest - w.RestP).magnitude < 0.09f      // (pellets along his skin come out of it again beside where they went in: the same flap)
                                            : q.Rim != null && Covers(q, w.RestP, 0.01f);
                    if (near && (o == null || (q.Rim != null && o.Rim == null))) o = q;
                }
                if (o != null && o.Kind == 8) exitW = false;
            }
            else if (bodyHole)
            {
                // (100) into a torn hole of ours it lands in: that one grows. Else the nearest bullet hole within 1.8 cm, else its own
                foreach (var q in opens)
                {
                    if (q.Id != id || q.Body != b.Pointer || q.Chain != chain || q.Kind == 6 || q.Gash || q.Into != null || q.HeadHole) continue;
                    if (!q.Bullet) { if (q.Rim != null && (q.Kind != 7 ? Covers(q, w.RestP, 0.006f) : Covers(q, w.RestP, 0.003f))) { o = q; break; } continue; }
                    if (q.Kind == 7 && !(q.Rim != null && Covers(q, w.RestP, 0.003f))) continue;
                    float dq = (q.Rest - w.RestP).magnitude;
                    if (((q.Rim != null && Covers(q, w.RestP, 0.006f)) || dq < 0.018f) && (o == null || dq < (o.Rest - w.RestP).magnitude)) o = q;
                }
            }
            else if (gash && headGash && CleftAt(b, id, w.RestP) is { } cleft) o = cleft;      // (177: into the cleft an axe has opened in his head already)
            else if (gash)
            {
                foreach (var q in opens)
                {
                    if (q.Id != id || q.Body != b.Pointer || q.Chain != chain || q.Kind == 6 || q.Into != null) continue;
                    // (the same swing, a frame or two on: on along its line. Or this look's own, not folded into a line yet)
                    bool swing = q.Gash && ((now - q.ChopAt < 0.45f && q.ChopCut >= 0 && q.ChopCut < q.Cuts.Count && ToSegment(w.RestP, q.Cuts[q.ChopCut].A, q.Cuts[q.ChopCut].B) < 0.09f)
                                            || (q.LastAt == now && NearPlaces(q, w.RestP, 0.09f)));
                    if (swing || (q.Gash ? NearCuts(q, w.RestP, bl.A, bl.B, 0.03f) || NearPlaces(q, w.RestP, 0.015f) || (q.Rim != null && Covers(q, w.RestP, 0.006f)) : q.Rim != null && Covers(q, w.RestP, 0f))) { o = q; if (q.Gash) break; }
                }
            }
            else
                foreach (var q in opens)
                    if (q.Id == id && q.Body == b.Pointer && q.Chain == chain && q.Kind != 6 && !q.Gash && q.Into == null && q.HeadHole == headHole && (q.Kind != 7 || (q.Rim != null && Covers(q, w.RestP, 0.005f)))
                        && (q.Rim != null ? (headHole ? Covers(q, w.RestP, 0.006f) || (q.Rest - w.RestP).magnitude < (pellets || blast ? 0.045f : 0.016f) : Covers(q, w.RestP, 0.030f) || (q.Rest - w.RestP).magnitude < 0.055f) : (q.Rest - w.RestP).magnitude < reach)
                        && (o == null || (q.Rim != null && o.Rim == null) || (q.Rim != null == (o.Rim != null) && q.Cc > o.Cc))) o = q;
            // (torn by hand, CARL Strength's: that shows his insides its own way)
            if (bare && (o == null || o.Rim == null)) continue;
            if (o == null)
            {
                if (opens.Count > 160) opens.RemoveAll(q => q.Rim == null && q.Shape == null && q.Work == null);
                opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = w.Zone.Index, Chain = chain, Zone = w.Zone, Rest = w.RestP, Seed = 0.05f + 0.9f * Rand(), Gash = gash, Kind = exitW ? 7 : 0, HeadHole = headHole, Bullet = bodyHole });
            }
            else if (o.Rim == null && !o.Gash) o.Rest = (o.Rest * o.Cc + w.RestP * w.Cc) / Math.Max(o.Cc + w.Cc, 1e-3f);
            // (100: a bullet's hole hit by pellets, a blast or a blade: torn open like any other now)
            if (o.Bullet && !bodyHole) o.Bullet = false;
            // (shot into an exit wound with a shotgun, or blown open there: a hole like any other now)
            if (o.Kind == 7 && !exitW && (pellets || blast)) o.Kind = pellets ? 0 : 1;
            if (o.Gash)
            {
                if (gash) NoteChop(o, bl.A, bl.B, bl.Deep);
                o.Weapon = weapon;
                o.Score = Math.Max(o.Score, 1f);             // (a cut shows at once)
            }
            o.Wide = Math.Max(o.Wide, (w.RestP - o.Rest).magnitude + size);
            o.Places.Add((w.RestP, w.Cc));
            if (o.Places.Count > 16) { int least = 0; for (int i = 1; i < o.Places.Count; i++) if (o.Places[i].Cc < o.Places[least].Cc) least = i; o.Places.RemoveAt(least); }
            o.Hold = true;
            o.Cc += w.Cc;
            // (8) how far off straight in the pellets came (0 head on .. 1 along his skin), and which way along it (rest space)
            float graze = 0f;
            if (peelOk && !headGash && !headHole && !gash && (!w.Exit || o.Kind == 8))
            {
                Vector3 way = w.P - eye;
                if (way.sqrMagnitude > 1e-4f && IsFiniteV(w.N))
                {
                    way = Unit(way);
                    graze = w.Exit ? 0.8f : Math.Clamp((0.62f - (-Dot(way, w.N))) / 0.40f, 0f, 1f);      // (52 degrees off straight in: none; 77: all)
                    Vector3 t = way - w.N * Dot(way, w.N);
                    if (graze > 0f && t.sqrMagnitude > 1e-6f)
                    {
                        Vector3 p0 = HumanoidTissue.FromRest60(w.Zone, w.RestP);
                        Vector3 rx = (Vector3)HumanoidTissue.FromRest60(w.Zone, w.RestP + new Vector3(0.05f, 0f, 0f)) - p0, ry = (Vector3)HumanoidTissue.FromRest60(w.Zone, w.RestP + new Vector3(0f, 0.05f, 0f)) - p0, rz = (Vector3)HumanoidTissue.FromRest60(w.Zone, w.RestP + new Vector3(0f, 0f, 0.05f)) - p0;
                        var along = new Vector3(Dot(t, rx), Dot(t, ry), Dot(t, rz));
                        if (IsFiniteV(along) && along.sqrMagnitude > 1e-10f) o.PeelRest += Unit(along) * (w.Cc * graze);
                    }
                }
                o.GrazeCc += w.Cc;
                o.Graze += w.Cc * graze;
                // (a flap shot at again head on: a hole now)
                if (o.Kind == 8 && o.Rim != null && graze < 0.3f && w.Cc > 6f && !w.Exit) o.Kind = 0;
            }
            // a shotgun close by or a grenade at once, an axe in one or two chops, a rifle in 2-3 hits on one place, a pistol in ~5-8
            // (owner: "very hard to make the gore appear with weapons other than the shotgun or hammer")
            float add = (pellets ? w.Cc / 55f * (1f + 0.6f * graze) : blast ? w.Cc / 80f : axe ? 0.40f + w.Cc / 28f : shotNow ? Math.Min(0.06f + w.Cc / 75f, 0.48f) + Math.Max(0f, w.Cc - 45f) / 90f : w.Cc / 35f) * k;
            o.Score += add;
            o.Total += add;
            o.Hits++;
            o.LastAt = now;
            if (headHole) { o.Score = Math.Max(o.Score, 1f); headHolesHitSinceLog++; }      // (99: a hole in his head shows at once, however small)
            if (o.Bullet) { o.Score = Math.Max(o.Score, 1f); bulletHolesHitSinceLog++; }      // (100: a bullet's own hole too)
            if (o.Kind == 7)
            {
                // (an exit wound shows at once, as wide as what went out)
                o.Score = Math.Max(o.Score, 1f);
                o.Why = pellets ? "pellets going out" : "a bullet going out";
                o.Hard = Math.Max(o.Hard == 1f ? 0f : o.Hard, 0.9f);
                continue;
            }
            if (o.Rim == null) o.Kind = pellets ? (peelOk && o.GrazeCc > 0f && o.Graze > 0.5f * o.GrazeCc ? 8 : 0) : blast ? 1 : axe ? 2 : shotNow ? 3 : 4;
            o.Why = pellets ? o.Kind == 8 ? "a shotgun along his skin" : "a shotgun" : blast ? "an explosion" : axe ? "an axe" : shotNow ? "bullets" : "a blade";
            o.Hard = Math.Max(o.Hard == 1f ? 0f : o.Hard, pellets || blast ? 1.05f : 0.9f);
        }
        if (steel) SteelHoles(id, b.Pointer, now);
        // (108) pellets into his head come out of its other side (the game makes no exit craters for them)
        if (pellets && HeadHolesOn) try { PelletsOut(b, id, now, k); } catch (Exception e) { if (pelletExitErrors++ < 2) Plugin.L.LogWarning($"Sanguine: pellets out of a head: {e.Message}"); }
        // (this look's cuts on each gash as one blow; a gash not opened yet lies round all of them)
        FoldChops(now);
        foreach (var o in opens)
        {
            if (!o.Gash || o.Id != id || o.LastAt != now || o.Rim != null || o.Cuts.Count == 0) continue;
            Vector3 sum = default;
            foreach (var c in o.Cuts) sum += c.A + c.B;
            o.Rest = sum / (2f * o.Cuts.Count);
        }
        if ((shotNow && !steel) || blast) try { ThroughCheck(b, id, now); } catch (Exception e) { if (boreErrors++ < 2) Plugin.L.LogWarning($"Sanguine: shot through: {e}"); }
        if (shotNow && !steel && loud > 4f && IsFiniteV(loudAt)) GoreSound(GoreMix.Kind.Hit, loudAt, Math.Clamp(0.35f + loud / 120f, 0.4f, 0.9f), 1.08f);
        foreach (var o in opens)
        {
            if (o.Id != id || o.LastAt != now) continue;
            // (the game already draws a deep wound there, its own gore: owner saw that on the first shot. Then ours at once)
            if (o.Rim == null && o.Score < 1f && (o.Kind <= 1 || o.Cc >= 90f))
            {
                float game = 0f;
                try { var t = HumanoidTissue.Of(b); if (t != null) game = t.DrawnAtRest60(o.Chain, o.Rest) - CrushedIn(o.Id, o.Chain, o.Rest, RestR(o.Chain, o.Rest)); } catch { }
                if (float.IsFinite(game) && game >= (o.Kind <= 1 ? 0.035f : 0.05f))
                {
                    if (Settings.DebugLog.Value && openLogs < 160) { openLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {o.Zone.name}: the game draws its wound {game * 100f:0.0} cm deep at {o.Score * 100f:0}% of tearing open: torn open now"); }
                    o.Score = 1f;
                    opensEarlySinceLog++;
                }
            }
            if (o.Rim == null && o.Score < 1f) { if (Settings.DebugLog.Value && openLogs < 160 && o.Score > 0.15f) { openLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s {o.Zone.name} wounded by {o.Why}: {o.Cc:0} cc at one place, at {o.Score * 100f:0}% of tearing open"); } continue; }
            // at once, and deeper with every hit after that
            o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
            o.Looks = 0;
        }
    }

    // (108) a shotgun's pellets in his head: some of them go on through and out of its other side, along the shot (owner: "with shotgun
    // wounds, there still aren't any exit wounds on his head from it": the game books only entries for pellets). Where the line from the eye
    // through the middle of this look's hits meets his skin again from behind, an exit hole of ours (Kind 7), or the one there grows
    private int pelletExitErrors, pelletExitsSinceLog, pelletExitsNoneSinceLog;
    private void PelletsOut(RagdollBody b, int id, float now, float k)
    {
        float cc = 0f;
        Vector3 at = default;
        HitZone zone = null;
        foreach (var w in burstBuf)
        {
            if (!w.Head || w.Zone == null || w.Zone.Region != BodyRegion.Head) continue;
            if (w.Exit) return;                                   // (the game made one itself)
            if (!IsFiniteV(w.P)) continue;
            cc += w.Cc; at += w.P * w.Cc; zone = w.Zone;
        }
        if (zone == null || cc < 25f) return;
        at /= cc;
        // (only through a head that took them as a hole of ours: broken the old way this time, nothing comes out the back)
        bool entry = false;
        foreach (var q in opens) if (q.Id == id && q.Body == b.Pointer && q.HeadHole && q.Kind != 7 && q.LastAt == now) { entry = true; break; }
        if (!entry) return;
        Vector3 eye;
        try { if (viewCam == null) return; eye = viewCam.transform.position; } catch { return; }
        Vector3 way = at - eye;
        if (way.sqrMagnitude < 1e-4f) return;
        way = Unit(way);
        var tissue = HumanoidTissue.Of(b);
        if (tissue == null) return;
        if (!SkinHit(tissue, zone, at, way * -1f, 0.40f, -0.07f, out Vector3 rest, out _)) { pelletExitsNoneSinceLog++; return; }
        Vector3 outW = HumanoidTissue.FromRest60(zone, rest);
        // (not through his head: a graze along it)
        if (!IsFiniteV(outW) || Dot(outW - at, way) < 0.07f) { pelletExitsNoneSinceLog++; return; }
        if (!HeadHoleMay(b, id, rest)) { pelletExitsNoneSinceLog++; return; }
        int chain = HumanoidTissue.ChainOf(zone);
        OpenWound o = null;
        foreach (var q in opens)
            if (q.Id == id && q.Body == b.Pointer && q.HeadHole && q.Kind == 7 && q.Into == null && ((q.Rim != null && Covers(q, rest, 0.01f)) || (q.Rest - rest).magnitude < 0.05f)) { o = q; break; }
        bool fresh = o == null;
        if (fresh) opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = zone.Index, Chain = chain, Zone = zone, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Kind = 7, HeadHole = true });
        float outCc = cc * 0.35f, size = MathF.Pow(outCc * 1e-6f / 2.09f, 1f / 3f), add = cc / 55f * k * 0.40f;
        o.Wide = Math.Max(o.Wide, (rest - o.Rest).magnitude + size);
        o.Places.Add((rest, outCc));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Hold = true;
        o.Cc += outCc;
        o.Score = Math.Max(o.Score + add, 1f);
        o.Total += add;
        o.Hits++;
        o.LastAt = now;
        o.Why = "pellets going out";
        o.Hard = Math.Max(o.Hard == 1f ? 0f : o.Hard, 0.9f);
        pelletExitsSinceLog++;
        if (Settings.DebugLog.Value && openLogs < 160) { openLogs++; Plugin.L.LogInfo($"Sanguine: body {id}'s head: pellets ({cc:0} cc in) come out of its other side {(outW - at).magnitude * 100f:0} cm on along the shot{(fresh ? "" : " (the exit there grows)")}"); }
    }

    // (99) may a shot make a hole of its own in his head there: not once it is broken open or hangs split, nor where it is caved in
    // (its gore is there: our hole stood in its sheet)
    private int headHolesHitSinceLog, headHolesMadeSinceLog, headHolesGoneSinceLog, headHolesUnderCaveSinceLog;
    private float headHoleWidest;
    private int bulletHolesHitSinceLog, bulletHolesMadeSinceLog;
    private float bulletHoleWidest;
    private string BulletHoleStatus()
    {
        int now = 0;
        foreach (var o in opens) if (o.Bullet && o.Rim != null) now++;
        string s = $"bullet holes in body and limbs {bulletHolesMadeSinceLog} (shots into them {bulletHolesHitSinceLog}, open now {now}, widest {bulletHoleWidest * 100f:0.0} cm), holes standing off his skin made anew {offRemadeSinceLog} (taken away {offDroppedSinceLog}), holes let go of a piece torn or cut off him at once {holesLetGoSinceLog}";
        bulletHolesMadeSinceLog = bulletHolesHitSinceLog = offRemadeSinceLog = offDroppedSinceLog = holesLetGoSinceLog = 0;
        bulletHoleWidest = 0f;
        return s;
    }
    // (106) a hole in his head blown out: what was in it flies out of it, along its way out (brain, bits of skull, meat), some on
    // strings to his head, some just slopped out over its edge
    private void BlowOutBits(OpenWound o, Vector3 p, Vector3 n, float mean, float now)
    {
        if (chunkMat == null || chunksBroken || !IsFiniteV(p) || !IsFiniteV(n)) return;
        float k = Math.Min(1.8f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)), far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f), big = Math.Clamp(mean / 0.05f, 0.7f, 1.5f);
        int lumps = (int)(14f * k * big * (0.8f + 0.4f * Rand())), tied = 0;
        Transform stump = null;
        try { stump = o.Bone; } catch { }
        for (int i = 0; i < lumps; i++)
        {
            var side = RandomDir();
            float f = Rand(), size = f < 0.15f ? 0.014f + 0.012f * Rand() : 0.004f + 0.008f * Rand();
            byte kind = f < 0.62f ? (byte)1 : f < 0.85f ? (byte)2 : (byte)0;      // (brain, skull, meat)
            var v = (n * (0.5f + 1.5f * Rand()) + side * 0.6f * Rand() + Vector3.up * (0.1f + 0.3f * Rand())) * far * (f < 0.15f ? 0.6f : 1f);
            var c = Throw(p + n * 0.01f + side * mean * 0.5f, v, size, kind, o.Body, o.Id, now);
            if (c != null) { brainLumpsSinceLog++; if (stump != null && tied < 3 && kind != 2 && Rand() < 0.25f) { TetherChunk(stump, p - n * 0.01f + side * mean * 0.4f, c, now); tied++; } }
        }
        int slop = (int)(5f * k * big);
        for (int i = 0; i < slop; i++)
        {
            var side = RandomDir();
            if (Throw(p + side * mean * 0.6f, n * (0.1f + 0.25f * Rand()) + new Vector3(side.x, 0f, side.z) * 0.2f, 0.006f + 0.009f * Rand(), 1, o.Body, o.Id, now) != null) brainLumpsSinceLog++;
        }
        HeadBlood(p, n, 0.6f, (int)(26f * big), now);
    }

    private string HeadHoleStatus()
    {
        int now = 0;
        foreach (var o in opens) if (o.HeadHole && o.Rim != null) now++;
        string s = $"holes in heads {headHolesMadeSinceLog} (shots into them {headHolesHitSinceLog}, shots that would have dented it {headShotsHoledSinceLog}, shots where he was caved in already {headHolesUnderCaveSinceLog}, gone as the head broke or caved in {headHolesGoneSinceLog}, open now {now}, widest {headHoleWidest * 100f:0.0} cm; heads that would have broken held up by their holes {headsHeldByHolesSinceLog}, blown out {headHolesBlownSinceLog}, the game's wounds beside them taken down {headBesideFlatSinceLog}; pellets out of the other side {pelletExitsSinceLog}, not through {pelletExitsNoneSinceLog}; {ShotHoleStatus()})";
        headHolesMadeSinceLog = headHolesHitSinceLog = headShotsHoledSinceLog = headHolesUnderCaveSinceLog = headHolesGoneSinceLog = headsHeldByHolesSinceLog = headHolesBlownSinceLog = headBesideFlatSinceLog = pelletExitsSinceLog = pelletExitsNoneSinceLog = 0;
        headHoleWidest = 0f;
        return s;
    }
    private bool HeadHoleMay(RagdollBody b, int id, Vector3 rest, HitZone shotZone = null, bool pellets = false, float now = 0f)
    {
        foreach (var j in headJobs) if (j.Id == id) return false;      // (it breaks this moment)
        foreach (var j in spineJobs) if (j.Id == id) return false;      // (107: or comes off at the neck)
        if (!headStates.TryGetValue(id, out var h)) return true;
        if (h.Off || h.Hinged || (h.Done > 0 && !OnWhatStands(b, id, rest))) return false;      // (177: on what still stands of a broken one too)
        if (UnderCave(h, rest)) { headHolesUnderCaveSinceLog++; if (shotZone != null) CaveShot(id, shotZone, rest, pellets, now); return false; }      // (130: a hole on our sheet over the dent instead)
        return true;
    }
    private static bool UnderCave(HeadState h, Vector3 rest)
    {
        foreach (var c in h.Caves) if (c != null && (c.Rest - rest).magnitude < Math.Max(c.Wide, c.High) + 0.012f) return true;
        var j = h.JawCave;
        return h.Jaw && j != null && (j.Rest - rest).magnitude < Math.Max(j.Wide, j.High) * 1.3f + 0.012f;
    }

    private bool openWarm;
    private void UpdateOpens(float now)
    {
        if (opensBroken || pitMat == null) return;
        TrackSwing(Time.deltaTime);
        KeepGunOverGore(now);
        if (!openWarm && OpenK > 0f)
        {
            // (the first time a method runs it takes ten times as long: done beforehand, not with the first wound)
            openWarm = true;
            Task.Run(WarmOpen);
        }
        UpdateInsides(now);
        if (opens.Count == 0) return;
        HangSkins(now, Time.deltaTime);
        try
        {
            bool asked = false;
            int firsts = 0;
            for (int i = opens.Count - 1; i >= 0; i--)
            {
                var o = opens[i];
                if (o.B == null || o.B.WasCollected || o.B.Id != o.Id || o.Zone == null || o.Zone.WasCollected || o.Zone.Body == null) { DropSeen(o); opens.RemoveAt(i); continue; }
                if (o.Rim != null && !rims.Contains(o.Rim)) { DropSeen(o); opens.RemoveAt(i); continue; }      // (it went: cut through, or too many)
                // (a gash on his head: gone once his head breaks open. 99: a shot's hole in it too, and when he is caved in over it)
                // (130: a shot's hole stays where it can: cut along a split, or wholly below the game's cut: HeadHoleFate)
                if ((o.Gash || o.HeadHole) && o.Zone.Region == BodyRegion.Head && headStates.TryGetValue(o.Id, out var hbG) && (hbG.Done > 0 || hbG.Off || (o.HeadHole && UnderCave(hbG, o.Rest))) && o.Work == null)
                {
                    int fate = HeadHoleFate(o, hbG, now);
                    if (fate == 0) continue;
                    if (fate < 0) { if (o.HeadHole && o.Rim != null) headHolesGoneSinceLog++; if (o.Rim != null) { rims.Remove(o.Rim); DropRim(o.Rim); } DropSeen(o); opens.RemoveAt(i); continue; }
                }
                if (o.Kind == 6 && !CaveStands(o)) { if (o.Work == null) { if (o.Rim != null) { rims.Remove(o.Rim); DropRim(o.Rim); } DropSeen(o); opens.RemoveAt(i); } continue; }      // (his head broke open, or he is whole again)
                if (o.Work != null)
                {
                    if (!o.Work.IsCompleted) continue;
                    var w = o.Work;
                    o.Work = null;
                    if (w.IsFaulted) throw w.Exception?.InnerException ?? w.Exception;
                    if (o.Rim != null && o.Rim.Split) continue;      // (88: his head split meanwhile: the gore it has is cut along that, kept)
                    OpenUp(o, w.Result, now);
                    // (88: made for a head that split while it was being made: cut along the split now)
                    HeadTrimNow(o, now);
                    if ((o.Kind == 6 || o.HeadHole || (o.Gash && o.Zone.Region == BodyRegion.Head)) && o.Rim != null && headStates.TryGetValue(o.Id, out var hs6) && hs6.Hinged && hs6.SplitT != null) { CutCave(o.Rim, hs6); if (o.HeadHole) holesSplitSinceLog++; }
                    break;                                   // (it may have taken others with it: the rest next frame)
                }
                if ((o.Kind == 6 || o.HeadHole || o.Gash) && o.Rim != null && (o.Rim.Split || (o.Rim.Kept && o.LastAt <= o.MadeAt))) continue;      // (never made anew: it would reach over the split again; 130: nor a hole kept below a broken head's cut)
                MeasureEdge(o, now);
                // (a bone of his broke under it: it has to bend with the two halves)
                if (o.Rim != null && o.Rim.Remake) { o.Rim.Remake = false; o.DueAt = Math.Min(o.DueAt, Math.Max(now, o.MadeAt + 0.05f)); }
                if (o.Into != null) { if (o.Into.Rim != null && opens.Contains(o.Into)) continue; o.Into = null; }
                // (hit again: the game's dent is held at once, also while the hole itself waits to be made anew)
                if (o.Hold && o.Rim != null && now < o.DueAt) { o.Hold = false; if (o.Kind != 6) HoldDent(o); }
                // one a frame: ~300 questions to the game
                // (88: but a new one, up to 3 a frame: a shotgun's entry and exit wounds came a frame apart, and for that frame
                // the game's own wound showed, owner: "the base game gore appears for a split second before disappearing")
                bool firstNow = o.Rim == null && o.Work == null && now >= o.DueAt && firsts < (Slow ? 1 : 3);
                if (asked && !firstNow) continue;
                // (186: under the groomer or the train the same holes were made anew every 0.1 s, 2-6 ms a frame)
                if (o.Rim != null && now >= o.DueAt && !o.Surgical && !o.Pulled && o.Strokes.Count == 0 && now < o.MadeAt + (Wrecked(o.Id, now) ? 1.0f : Slow ? 0.5f : 0f))
                {
                    openWaitsSL++;
                    if (o.Hold) { o.Hold = false; if (o.Kind != 6) HoldDent(o); }
                    continue;
                }
                if (now >= o.DueAt)
                {
                    asked = true;
                    bool first = o.Rim == null;
                    if (first) firsts++;
                    BeginOpen(o, now);
                    // (88: his insides left out at once, not at the next look (up to 0.12 s): they showed in the frames before ours)
                    if (o.Work != null && o.Kind != 6 && HoledBodies.Add(o.Body)) { try { HideTissue(o); LookWhetherOut(o); ForceInsides(); insidesEarlySinceLog++; } catch { } }
                    // (a head caved in: shown in the frame of the blow itself, ~10 ms. Made beside the game, the game's own dent
                    // was seen first, "before quickly switching to ours")
                    // (a blade's gash the same: owner, "the game's shows and then ours". 87: only its first; every blow after
                    // that and the same swing going on waited up to 45 ms too, a stall with every swing, owner: "very laggy with
                    // large melee wounds". The game's cut is held flat at once all the same (HoldDent above), and the old gash
                    // shows until the new one is ready)
                    bool waits = o.WaitNext;
                    o.WaitNext = false;
                    if (((o.Kind == 6 && (first || o.Blunt || waits)) || (o.Gash && first)) && o.Work != null)
                    {
                        cavesWaitedSinceLog++;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        bool done = o.Work.Wait(o.Gash ? 30 : 45);
                        waitedMost = Math.Max(waitedMost, (float)sw.Elapsed.TotalMilliseconds);
                        if (done) { var w = o.Work; o.Work = null; OpenUp(o, w.Result, now); HeadTrimNow(o, now); break; }
                        cavesLateSinceLog++;
                    }
                    else if (o.Gash) gashNotWaitedSinceLog++;
                    continue;
                }
                if (o.Rim != null && now >= o.ProbeAt)
                {
                    o.ProbeAt = now + (0.22f + 0.06f * Rand()) * (Slow ? 2.5f : 1f);
                    asked = true;
                    if (!StillAsDeep(o)) { o.DueAt = Math.Max(now, o.MadeAt + 0.7f); o.Hold = true; opensStaleSinceLog++; }      // (the game's dent held at once: it showed until the hole was made anew)
                }
            }
        }
        catch (Exception e) { OpensFail(e); }
    }
    private int opensStaleSinceLog, opensEarlySinceLog, cavesWaitedSinceLog, cavesLateSinceLog, gashNotWaitedSinceLog, insidesEarlySinceLog;
    private float waitedMost;                                // (87) the longest the frame of a blow waited for its shape (ms)
    private static float RestR(int chain, Vector3 rest) { Vector2 ax = HumanoidTissue.AxisXZ(chain, rest.y); float x = rest.x - ax.x, z = rest.z - ax.y; return MathF.Sqrt(x * x + z * z); }

    // is the game's dent still the one this was made over?
    private bool StillAsDeep(OpenWound o)
    {
        var t = HumanoidTissue.Of(o.B);
        if (t == null) return true;
        // (a few millimetres here and there don't show under our hole: made anew for those it flickered)
        int off = 0;
        // (114: a machine pressed him flatter since: it lies in that dent, so made anew in the new one. Made while he was still being pressed, a
        // hole stood off him by as much as he was pressed in after it, owner: "some pieces of the gore float now", capture 20261219-113840)
        bool flat = Flattened(o.Id) && PressedLately(o.Id, Time.time, 2.5f);      // (117: only while it may still change)
        for (int i = 0; i < o.Probes; i++)
        {
            // (177: it goes on with the press by itself now, FlowCore.Pressed.cs; made anew only for a much deeper one, or a deeper wound)
            float more = Flattened(o.Id) ? PressIn(o.Id, o.Chain, o.ProbeP[i]) - o.ProbePp[i] : 0f;
            if (flat && MathF.Abs(more) > 0.035f) { pressRemadeSinceLog++; return false; }
            float d = MathF.Abs(DrawnFor(o, t, o.ProbeP[i]) - o.ProbeD[i] - more);
            if (d > 0.018f) return false;
            if (d > 0.007f) off++;
        }
        return off < 3;
    }

    // is that place of his (rest space) in this hole, or within `more` of its edge?
    private static bool Covers(OpenWound o, Vector3 rest, float more)
    {
        if (o.Made == null) return false;
        Where(o, rest, o.MadeTh, o.MadeY, o.MadeRc, out float u, out float v);
        return o.Made.Holds(u, v, more);
    }
    private static void Where(OpenWound o, Vector3 rest, float th0, float y0, float rc, out float u, out float v)
    {
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, rest.y);
        float th = MathF.Atan2(rest.z - ax.y, rest.x - ax.x) - th0;
        th -= 6.2831853f * MathF.Round(th / 6.2831853f);
        u = -th * rc; v = rest.y - y0;
    }

    private void BeginOpen(OpenWound o, float now)
    {
        o.DueAt = float.MaxValue;
        o.Began = now;
        var t = HumanoidTissue.Of(o.B);
        if (t == null) return;
        if (tornStates.TryGetValue((o.Id, o.Part), out var ts) && ts.Done > 0) return;
        if (o.Kind == 6) { BeginCave(o, t, now); return; }
        // (164: skin peeled back by the surgeon goes on the way it is pulled: the lattice round all of it each time)
        bool pulled = o.Pulled || o.Strokes.Count > 0;
        if (pulled) CentreOnLines(o);
        if (o.Rim == null || pulled)
        {
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, o.Rest.y);
            o.Th0 = MathF.Atan2(o.Rest.z - ax.y, o.Rest.x - ax.x);
            if (o.Rim == null) o.ThFirst = o.Th0;
            else { o.LookU = o.LookV = 0f; o.Edge = false; }
            o.Y0 = o.Rest.y;
            // (169: strips pulled off him: always measured the same way, so what is bared already stays as it is when the middle moves)
            if (!(o.Pulled && o.Rim != null)) o.Rc = SkinRadius(t, o.Chain, new Vector3(ax.x + MathF.Cos(o.Th0) * 0.1f, o.Y0, ax.y + MathF.Sin(o.Th0) * 0.1f));
            if (!(o.Rc > 0.015f && o.Rc < 0.4f)) return;
            try { o.Alive = !o.B.Dead; } catch { o.Alive = false; }
        }
        else
        {
            // (grown to one side: the lattice goes after it)
            o.LookU = o.MidU; o.LookV = o.MidV;
            if (o.Edge) { o.Th0 -= o.MidU / o.Rc; o.Y0 += o.MidV; o.LookU = o.LookV = 0f; o.Edge = false; }
        }
        // his skin sunk in round it, the game's dent no bigger than what is to be torn open there
        if (!o.Gash && !o.HeadHole && !o.Bullet && !o.Surgical && o.Kind != 7 && o.Kind != 8) SinkRound(o, t);         // (a cut isn't pressed in round it, nor where a bullet went out: pushed out, if anything; nor skin peeled off; 99: nor his head, the skull holds it up)
        o.Hold = false;
        HoldDent(o);
        float reach = 0.03f;
        foreach (var (u, v, r) in discs) reach = Math.Max(reach, Math.Max(MathF.Abs(u), MathF.Abs(v)) + r);
        // (8: the flap folds back past its end as far again as it is long: the lattice has to reach that far)
        o.Hv = Math.Clamp(o.Kind == 8 && o.Surgical ? reach + 0.055f : o.Kind == 8 ? reach * 2.6f + 0.02f : reach + (o.Gash ? 0.046f : 0.032f), 0.065f, 0.30f);
        if (o.Pulled)
        {
            float ru = 0.03f, rv = 0.03f;
            foreach (var (u, v, r) in discs) { ru = Math.Max(ru, MathF.Abs(u) + r); rv = Math.Max(rv, MathF.Abs(v) + r); }
            o.Hv = Math.Clamp(rv + 0.055f, 0.065f, 0.36f); o.WideU = Math.Max(ru + 0.055f, 0.065f);
        }
        if (o.HeadHole || o.Bullet) o.Hv = Math.Clamp(reach + 0.026f, 0.048f, 0.16f);      // (99: a small hole: a finer lattice. 100: a bullet's anywhere)
        if (Lattice(o)) LookInto(o, now);
    }

    // a lattice on his skin round it, and how that lies in the space of the part's own bone
    private bool Lattice(OpenWound o)
    {
        o.Hu = Math.Min(o.WideU > 0f ? o.WideU : o.Hv, o.Rc * 2.75f);                 // (never all the way round)
        // (103: a burn all the way round, its two ends overlapping a little: it covers all of its part's skin, the game's own burn hidden)
        if (o.Kind == 9 || o.Kind == 11) o.Hu = Math.Min(MathF.PI * o.Rc * 1.04f, 0.62f);      // (113: crushed skin too)
        var z = o.Zone;
        o.Bone = z.Body.transform;
        var to = o.Bone.worldToLocalMatrix;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, o.Y0);
        var c = new Vector3(ax.x + MathF.Cos(o.Th0) * o.Rc, o.Y0, ax.y + MathF.Sin(o.Th0) * o.Rc);
        Vector3 L(Vector3 rest) => to.MultiplyPoint3x4(HumanoidTissue.FromRest60(z, rest));
        Vector3 p = L(c), x = (L(c + new Vector3(0.05f, 0f, 0f)) - p) * 20f, y = (L(c + new Vector3(0f, 0.05f, 0f)) - p) * 20f, w = (L(c + new Vector3(0f, 0f, 0.05f)) - p) * 20f;
        if (!IsFiniteV(p) || MathF.Abs(x.magnitude - 1f) > 0.25f || MathF.Abs(y.magnitude - 1f) > 0.25f || MathF.Abs(w.magnitude - 1f) > 0.25f)
        {
            if (Settings.DebugLog.Value && openLogs++ < 120) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {z.name} can't be torn open: it is in pieces there ({x.magnitude:0.00}, {y.magnitude:0.00}, {w.magnitude:0.00})");
            return false;
        }
        Vector3 at = p - x * c.x - y * c.y - w * c.z;
        // (his bone broken there: the half that holds his skin in the middle of it. Both were in the same place when it broke)
        ReadBodySkin(o.B, Time.time);
        o.Grip = bodySkin != null ? GripOf(o.B) : null;
        if (z.Piece != null && o.Grip?.Grip != null)
        {
            int main = BoneAmong(o.B.Skin, o.Bone), k = 0;
            float best = HeldBy(o.Grip, main, c, 0.09f);
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++)
            {
                if (q.Body == null || q.Severed) continue;
                float by = HeldBy(o.Grip, BoneAmong(o.B.Skin, q.Body.transform), c, 0.09f);
                if (by > best) { best = by; o.Bone = q.Body.transform; }
            }
        }
        var m = Matrix4x4.identity;
        m.m00 = x.x; m.m10 = x.y; m.m20 = x.z;
        m.m01 = y.x; m.m11 = y.y; m.m21 = y.z;
        m.m02 = w.x; m.m12 = w.y; m.m22 = w.z;
        m.m03 = at.x; m.m13 = at.y; m.m23 = at.z;
        o.Bind = m;
        o.ToBone = new Pose3(m);
        o.Shape = new FleshOpen { Hu = o.Hu, Hv = o.Hv, R0 = o.Rc, U0 = -(o.Th0 - o.ThFirst) * o.Rc, V0 = o.Y0, Why = Math.Max(0, o.Kind), LookU = o.LookU, LookV = o.LookV, E1 = Unit(o.ToBone.Way(new Vector3(MathF.Cos(o.Th0), 0f, MathF.Sin(o.Th0)))), E2 = Unit(o.ToBone.Way(new Vector3(-MathF.Sin(o.Th0), 0f, MathF.Cos(o.Th0)))), Up = Unit(o.ToBone.Way(Vector3.up)) };
        o.Shape.Down = Unit(o.Bone.InverseTransformDirection(new Vector3(0f, -1f, 0f)));
        o.Shape.Space = o.Bone.Pointer.ToInt64();
        o.Shape.Strips = o.Made?.Strips;                     // (158: the same strips of skin, as it grows)
        o.Shape.Skull = o.HeadHole;
        o.Shape.Small = o.HeadHole || o.Bullet;
        if (o.TunR > 0f) { o.Shape.ThroughA = o.ToBone.Point(o.TunA); o.Shape.ThroughD = Unit(o.ToBone.Way(o.TunB - o.TunA)); o.Shape.ThroughR = o.TunR * 0.9f; o.Shape.ThroughF = 0.045f; o.Shape.ThroughB = Math.Max(0.06f, (o.TunB - o.TunA).magnitude - 0.045f); }
        if (o.Kind == 6 && o.Caved != null) { o.Shape.CaveA = Math.Max(o.CavA, o.Caved.Wide); o.Shape.CaveB = Math.Max(o.CavB, o.Caved.High); o.Shape.CaveDeep = Math.Max(o.CavDeep, o.Caved.Deep); o.Shape.CaveBlunt = o.Blunt; o.Shape.MayWiden = !o.IsJaw && o.Looks < 3 && o.Hv < 0.299f && o.Hu < o.Rc * 2.7f; }      // (96: never the jaw's: on a shattered head it went to 60 cm, its gap only 2.5 cm deep then, owner: "the deepness of the jaw injuries has kind of been removed")
        else { DiscsOf(o); o.Shape.Also.AddRange(discs); if (o.Gash) GashShape(o); }
        // (91) his jaw torn loose: the gap where it was (its own size, not the reach of his dents), and what came off, only the first time
        if (o.IsJaw)
        {
            o.Shape.Jaw = true;
            o.Shape.JawUw = o.Caved.Wide;
            o.Shape.JawHh = o.Caved.High;
            o.Shape.CaveDeep = Math.Max(o.CavDeep, o.Caved.Deep);
            o.Shape.JawMissing = headStates.TryGetValue(o.Id, out var hj) ? Math.Clamp(hj.TeethGone / 40f, 0f, 0.7f) : 0f;
            o.Shape.JawPieceToo = hj == null || !hj.JawHung;
        }
        // (93) his jaw's gap and his caves' gore: two wounds, each drawn only on its own side of his face (FleshOpen.Theirs)
        if (o.Kind == 6 && o.Caved != null)
        {
            Region(o, out o.Shape.MineA, out o.Shape.MineBu, out o.Shape.MineBd);
            Where(o, o.Caved.Rest, o.Th0, o.Y0, o.Rc, out o.Shape.MineU, out o.Shape.MineV);
            o.Shape.MineWins = o.IsJaw;
            foreach (var q in opens)
            {
                if (q == o || q.Kind != 6 || q.Id != o.Id || q.Body != o.Body || q.Caved == null || q.IsJaw == o.IsJaw || q.Into != null) continue;
                Where(o, q.Caved.Rest, o.Th0, o.Y0, o.Rc, out float qu, out float qv);
                Region(q, out float a, out float bu, out float bd);
                o.Shape.Others.Add((qu, qv, a, bu, bd, q.IsJaw));
            }
            static void Region(OpenWound w, out float a, out float bu, out float bd)
            {
                // (96: round all of the gap, its upper corners too: they lay outside, and there the caves' sheet stayed over the gap)
                if (w.IsJaw) { a = w.Caved.Wide * 1.25f + 0.01f; bu = w.Caved.High * 1.3f + 0.008f; bd = w.Caved.High * 1.6f + 0.01f; }
                else { a = Math.Max(w.CavA, w.Caved.Wide); bu = bd = Math.Max(w.CavB, w.Caved.High); }
            }
        }
        if (o.Kind == 8 && PeelUV(o, out float pu, out float pv)) { o.Shape.PeelU = pu; o.Shape.PeelV = pv; }
        if (o.Pulled) PeelShape(o);
        // (98: limbs too, for a kneecap in front and the point of an elbow behind: his front is about the way his knees face)
        if (z.Region != BodyRegion.Head && Trunk(o.B, out var tf)) { o.Shape.Fwd = Unit(o.Bone.InverseTransformDirection(tf.Fwd)); o.Shape.Right = Unit(o.Bone.InverseTransformDirection(tf.Right)); }
        JointNear(o, c);
        if (o.Kind == 8) PlacesOn(o);                        // (170: what lies bare under his skin goes by where on him that is)
        return true;
    }

    // (98) The joint nearest the hole (within 22 cm), in its bone's space: what lies in it goes by that (FleshOpen.ByPlace):
    // a knee's or an elbow's knobs, a wrist's small bones, a collarbone or a shoulder blade near a shoulder, a hip bone.
    // Each part's Joint is to the part above it, its anchor the joint itself.
    private void JointNear(OpenWound o, Vector3 c)
    {
        try
        {
            var z = o.Zone;
            Vector3 hole = HumanoidTissue.FromRest60(z, c);
            if (!IsFiniteV(hole)) return;
            var region = z.Region;
            int chain = HumanoidTissue.ChainOf(z), best = 0;
            Vector3 at = default;
            float most = 0.22f;
            void Try(int j, Vector3 p) { float d = (p - hole).magnitude; if (d < most) { most = d; best = j; at = p; } }
            int own = region == BodyRegion.UpperArm ? 1 : region == BodyRegion.Forearm ? 2 : region == BodyRegion.Hand ? 3 : region == BodyRegion.Thigh ? 4 : region == BodyRegion.Shin ? 5 : region == BodyRegion.Foot ? 6 : 0;
            if (own > 0 && HingeOf(z, out Vector3 h)) Try(own, h);
            var parts = o.B.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var q = parts[i];
                if (q == null || q.Pointer == z.Pointer) continue;
                var r = q.Region;
                int j = 0;
                if (region == BodyRegion.Chest && r == BodyRegion.UpperArm) j = 1;
                else if (region == BodyRegion.Pelvis && r == BodyRegion.Thigh) j = 4;
                else if (HumanoidTissue.ChainOf(q) == chain)
                    j = region == BodyRegion.UpperArm && r == BodyRegion.Forearm ? 2 : region == BodyRegion.Forearm && r == BodyRegion.Hand ? 3 : region == BodyRegion.Thigh && r == BodyRegion.Shin ? 5 : region == BodyRegion.Shin && r == BodyRegion.Foot ? 6 : 0;
                if (j > 0 && HingeOf(q, out Vector3 p)) Try(j, p);
            }
            if (best == 0) return;
            o.Shape.Joint = best;
            o.Shape.JointAt = o.Bone.InverseTransformPoint(at);
            o.JointCm = most * 100f;
        }
        catch { }
    }

    // how much of his skin within r of that place (rest space) a bone holds
    private static float HeldBy(HisGrip g, int bone, Vector3 rest, float r)
    {
        float sum = 0f;
        if (bone < 0 || g.Grip.Count != bodySkin.Count) return 0f;
        for (int i = 0; i < bodySkin.Count; i++) { float d = (bodySkin[i] - rest).magnitude; if (d < r) sum += g.Grip[i].Of(bone) * (1f - d / r); }
        return sum;
    }

    private readonly Vector3[] openRest = new Vector3[FleshOpen.G * FleshOpen.G];
    // what the game draws there, all in this frame (his skin's radius only at every other point of the lattice: where his
    // skin really is comes from its own triangles)
    private void LookInto(OpenWound o, float now)
    {
        const int G = FleshOpen.G;
        var t = HumanoidTissue.Of(o.B);
        if (t == null) { o.Shape = null; return; }
        double from0 = Time.realtimeSinceStartupAsDouble;
        var f = o.Shape;
        for (int j = 0; j < G; j += 2)
        {
            float y = o.Y0 + (j * 2f / (G - 1) - 1f) * o.Hv;
            Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, y);
            f.Ax[j] = o.ToBone.Point(new Vector3(ax.x, y, ax.y));
            for (int i = 0; i < G; i += 2)
            {
                int k = j * G + i;
                float u = (i * 2f / (G - 1) - 1f) * o.Hu, th = o.Th0 - u / o.Rc;
                var dir = new Vector3(MathF.Cos(th), 0f, MathF.Sin(th));
                float r = SkinRadius(t, o.Chain, new Vector3(ax.x + dir.x * 0.1f, y, ax.y + dir.z * 0.1f));
                if (!(r > 0.010f && r < 0.5f)) r = o.Rc;
                var p = new Vector3(ax.x + dir.x * r, y, ax.y + dir.z * r);
                float d = DrawnFor(o, t, p);
                openRest[k] = p;
                f.S[k] = o.ToBone.Point(p);
                f.In[k] = Unit(o.ToBone.Way(dir * -1f));
                f.D[k] = float.IsFinite(d) ? Math.Clamp(d, 0f, r * 0.95f) : 0f;
                f.P[k] = o.Kind == 6 ? 0f : CrushedIn(o.Id, o.Chain, p, r);
                f.Pp[k] = o.Kind == 6 ? 0f : PressIn(o.Id, o.Chain, p);
            }
        }
        for (int j = 1; j < G; j += 2) f.Ax[j] = (f.Ax[j - 1] + f.Ax[j + 1]) * 0.5f;
        for (int j = 0; j < G; j += 2) for (int i = 1; i < G; i += 2) Between(j * G + i, j * G + i - 1, j * G + i + 1);
        for (int j = 1; j < G; j += 2) for (int i = 0; i < G; i++) Between(j * G + i, (j - 1) * G + i, (j + 1) * G + i);
        void Between(int k, int a, int b)
        {
            f.S[k] = (f.S[a] + f.S[b]) * 0.5f; f.In[k] = Unit(f.In[a] + f.In[b]); f.P[k] = (f.P[a] + f.P[b]) * 0.5f; f.Pp[k] = (f.Pp[a] + f.Pp[b]) * 0.5f;
            openRest[k] = (openRest[a] + openRest[b]) * 0.5f;
            float d = DrawnFor(o, t, openRest[k]);
            f.D[k] = float.IsFinite(d) ? Math.Clamp(d, 0f, o.Rc * 1.4f) : 0f;
        }
        o.PressedAs = PressMadeOver(o, now);                 // (177: the press it is made over; it goes on with it from there, FlowCore.Pressed.cs)
        if (f.Burn) BurnStages(o, f, t);                     // (101: how badly each place of it is burnt, FlowCore.Burns.cs)
        else if (f.Crush) CrushStages(o, f);                 // (113: how far each place of it is pressed in, FlowCore.Crushed.cs)
        // places to look at again later
        o.Probes = 0;
        for (int a = 0; a < 10; a++)
        {
            float s = a < 4 ? 0.22f : 0.85f, w = a < 4 ? a * 1.5708f : a * 1.0472f;
            int i = (int)((MathF.Cos(w) * s + 1f) * 0.25f * (G - 1)) * 2, j = (int)((MathF.Sin(w) * s + 1f) * 0.25f * (G - 1)) * 2, k = j * G + i;
            o.ProbeP[o.Probes] = openRest[k];
            o.ProbePp[o.Probes] = Flattened(o.Id) ? PressIn(o.Id, o.Chain, openRest[k]) : 0f;
            o.ProbeD[o.Probes++] = DrawnFor(o, t, openRest[k]);
        }
        o.AskMs = (Time.realtimeSinceStartupAsDouble - from0) * 1000.0;
        openAskMost = Math.Max(openAskMost, o.AskMs);

        // the rest beside the game
        int own = bodySkin != null && o.Grip != null ? BoneAmong(o.B.Skin, o.Bone) : -1;
        o.Own = own;
        bool[] burntBones = own < 0 ? null : f.Burn ? BurnBind(o, f, own) : f.Crush ? CrushBind(o, f, own) : null;      // (104: one burn over all of him, FlowCore.Burns.cs)
        bool read = own >= 0 && own < o.Grip.Binds.Length;
        Pose3 from = read ? new Pose3(o.Grip.Binds[own]) : default;
        List<Vector3> allP = bodySkin, allN = bodySkinN;
        var uv = bodySkinUv;
        var grip = o.Grip?.Grip;
        var chains = o.Grip?.Chains;
        int boneCount = o.Grip?.Binds?.Length ?? 0, chain = o.Chain;
        var region = o.Zone.Region;
        // (102) the part's own bone and the pieces it broke into: a hole by the break holds to both, however little of the one
        // there is. Left out, the edge on the other side of the break stood 2-3 cm off his bent arm, capture 20261218-152516)
        var kin = new List<int>();
        try
        {
            if (own >= 0 && o.Zone.Piece != null)
            {
                int mz = BoneAmong(o.B.Skin, o.Zone.Body.transform), kk = 0;
                if (mz >= 0 && mz != own) kin.Add(mz);
                for (var q = o.Zone.Piece; q != null && kk < 12; q = q.Next, kk++)
                {
                    if (q.Body == null || q.Severed) continue;
                    int bi = BoneAmong(o.B.Skin, q.Body.transform);
                    if (bi >= 0 && bi != own && !kin.Contains(bi)) kin.Add(bi);
                }
            }
        }
        catch { }
        // (a hole in his chest or belly ends at his neck. His head is of the same chain as his trunk, and a hole that went with it
        // stood off him in a loop of skin as far as his head went: owner, bludgeoning his head, "the skin thing happens")
        try
        {
            var hz = o.B.Head;
            int hb = chains != null && Trunkish(region) && hz != null && hz.Body != null ? BoneAmong(o.B.Skin, hz.Body.transform) : -1;
            // (103: a burn on his chest keeps his head's bone while his head is on him: else the skin of his neck, half his head's, was
            // nobody's and stayed bare between the two burns)
            bool keepHead = (f.Burn || f.Crush) && hz != null && hz.Body != null && !(goneParts.Count > 0 && IsAway(hz.Body.transform));
            if (hb >= 0 && hb < chains.Length && hb != own && !keepHead) { chains = (int[])chains.Clone(); chains[hb] = 99; }
            // (and the pieces his head broke into: the game gives each a bone of its own, 'Head past the cut', that kept the
            // head's chain; a chest hole went with one put away, and its edge stood 14 cm off him: owner, "skin will float")
            var hT = hz != null && hz.Body != null ? hz.Body.transform : null;
            var bs = hT != null && chains != null && Trunkish(region) ? o.B.Skin.bones : null;
            if (bs != null)
            {
                string hn = hT.name;
                for (int i = 0; i < bs.Length && i < chains.Length; i++)
                {
                    var bt = bs[i];
                    if (bt == null || i == own || chains[i] == 99 || (keepHead && bt.Pointer == hT.Pointer)) continue;
                    if (bt.Pointer == hT.Pointer || bt.IsChildOf(hT) || bt.name.StartsWith(hn, StringComparison.Ordinal) || (goneParts.Count > 0 && IsAway(bt)))
                    {
                        if (ReferenceEquals(chains, o.Grip?.Chains)) chains = (int[])chains.Clone();
                        chains[i] = 99;
                    }
                }
            }
        }
        catch { }
        // (120) nor what is cut or torn off him: a hole by his wrist bent with the end of his hand that flew off (log: "bends with Left hand,
        // Left hand past the cut")
        try
        {
            var bs = chains != null ? o.B.Skin.bones : null;
            for (int i = 0; bs != null && i < bs.Length && i < chains.Length; i++)
            {
                if (i == own || chains[i] == 99 || bs[i] == null || !ApartFrom(o.B, bs[i], o.Bone)) continue;
                if (ReferenceEquals(chains, o.Grip?.Chains)) chains = (int[])chains.Clone();
                chains[i] = 99;
                kin.Remove(i);
            }
        }
        catch { }
        bool ribs = region == BodyRegion.Chest, last = o.Looks >= 3 || o.Hv >= 0.30f;
        int bones = Trunkish(region) ? 0 : region == BodyRegion.Head ? 4 : region == BodyRegion.Forearm ? 2 : region == BodyRegion.Shin ? 3 : 1;
        float seed = o.Seed, hard = o.Hard;
        o.MadeRibs = ribs; o.MadeBones = bones; o.MadeSeed = seed; o.MadeHard = hard;
        f.Hits = o.HeadHole ? FleshOpen.HeadDeep(o.Total) : o.Bullet ? FleshOpen.BulletDeep(o.Total) : FleshOpen.DeepFor(o.Total, bones == 0);
        if (o.SetDeep > 0f) f.Hits = o.SetDeep;
        f.WantR = o.Want;
        f.Grown = 1f - MathF.Exp(-o.Total / 16f);
        int[] bent = null;
        if (o.Kind == 8) { f.Now = PoseNow(o, () => bent); LimbsMoved(o, true); }      // (170: his loose skin lies over him as he is now)
        o.Work = Task.Run(() =>
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            var made = new OpenMade { Shape = f };
            if (read)
            {
                var tri = new List<Vector3>();
                var nor = new List<Vector3>();
                var map = uv != null ? new List<Vector2>() : null;
                var which = new List<int>();
                Vector3 mid = f.S[G * G / 2];
                float far = MathF.Max(MathF.Max(f.Hu, f.Hv) * 1.5f + 0.08f + f.R0 * 0.5f, f.R0 * 2.8f), close = MathF.Max(f.Hu, f.Hv) * 1.1f;
                var held = new float[boneCount];
                for (int i = 0; i + 2 < allP.Count; i += 3)
                {
                    Vector3 a = from.Point(allP[i]);
                    if ((a - mid).magnitude > far) continue;
                    tri.Add(a); tri.Add(from.Point(allP[i + 1])); tri.Add(from.Point(allP[i + 2]));
                    for (int e = 0; e < 3; e++) { nor.Add(Unit(from.Way(allN[i + e]))); map?.Add(uv[i + e]); which.Add(i + e); }
                    if (grip == null || (a - mid).magnitude > close) continue;
                    for (int e = 0; e < 3; e++)
                    {
                        var g = grip[i + e];
                        // (skin that is mostly another chain's, an arm lying by his belly: not his skin there)
                        if (OtherChain(g.A, g.Wa) + OtherChain(g.B, g.Wb) + OtherChain(g.C, g.Wc) + OtherChain(g.D, g.Wd) > 0.5f) continue;
                        Hold(g.A, g.Wa); Hold(g.B, g.Wb); Hold(g.C, g.Wc); Hold(g.D, g.Wd);
                    }
                }
                float OtherChain(int bone, float by) => bone >= 0 && chains != null && bone < chains.Length && chains[bone] >= 0 && chains[bone] != chain ? by : 0f;
                void Hold(int bone, float by) { if (bone >= 0 && bone < boneCount && bone != own && !(chains != null && bone < chains.Length && chains[bone] == 99)) held[bone] += by; }   // (never his head, nor a piece of it)
                // the other bones that hold his skin there (a chest: neck, arms, belly), and how much of it is an arm's or a leg's
                List<Vector4> other = null;
                List<float> foreign = null, claim = null, cover = null, rivalOut = null;
                if (grip != null)
                {
                    var best = new List<int>();
                    while (best.Count < 4)
                    {
                        int top = -1;
                        for (int q = 0; q < boneCount; q++) if (held[q] > (top < 0 ? 0.8f : held[top]) && !best.Contains(q)) top = q;
                        if (top < 0) break;
                        best.Add(top);
                    }
                    foreach (int kb in kin)
                    {
                        if (kb >= boneCount || held[kb] < 0.05f || best.Contains(kb)) continue;
                        if (best.Count < 4) { best.Add(kb); continue; }
                        int weak = -1;
                        for (int q = 0; q < best.Count; q++) if (!kin.Contains(best[q]) && (weak < 0 || held[best[q]] < held[best[weak]])) weak = q;
                        if (weak >= 0 && held[best[weak]] < held[kb] * 4f) best[weak] = kb;
                    }
                    // (and a bone that shares none of his skin with this one, a forearm lying on his belly, isn't one of its bones:
                    // going with it, the edge of the hole stood up in the air as a ring of flesh)
                    // (a piece his chest bone broke into does hold it, though the two share none: left out, the edge stood 13 cm off him)
                    // (and the other way round: the hole on such a piece keeps his chest and belly. Left out, a hole 40 cm wide went
                    // with the piece alone, turned against the rest of him, and its side stood up as a fin of skin, capture 214453)
                    int whole = bodyBoneChain?.Length ?? boneCount;
                    for (int q = best.Count - 1; q >= 0; q--)
                    {
                        if ((best[q] >= whole || own >= whole) && chains != null && best[q] < chains.Length && chains[best[q]] == chain) continue;
                        if (kin.Contains(best[q])) continue;
                        int many = 0;
                        for (int i = 0; i < allP.Count && many < 6; i++) if (grip[i].Of(own) > 0.2f && grip[i].Of(best[q]) > 0.2f) many++;
                        if (many < 6) best.RemoveAt(q);
                    }
                    made.Others = bent = best.ToArray();
                    made.Seams = new Vector3[best.Count];
                    made.Joined = new bool[best.Count];
                    for (int q = 0; q < best.Count; q++)
                    {
                        // (the middle of where the two of them join: the joint)
                        Vector3 sum = default;
                        int many = 0;
                        for (int i = 0; i < allP.Count; i++) if (grip[i].Of(own) > 0.2f && grip[i].Of(best[q]) > 0.2f) { sum += from.Point(allP[i]); many++; }
                        made.Joined[q] = many >= 6;
                        made.Seams[q] = many >= 6 ? sum / many : mid;
                    }
                    other = new List<Vector4>(which.Count);
                    foreign = new List<float>(which.Count);
                    // (103, burns: how much more of his skin there is this part's than any other one's, and how much the bones it bends with hold)
                    List<float> rivalB = null;
                    if (f.Burn || f.Crush) { claim = new List<float>(which.Count); cover = new List<float>(which.Count); rivalB = new List<float>(which.Count); }
                    float Hand(BoneHold g, int q) => q < best.Count ? g.Of(best[q]) : 0f;
                    float Else(int bone, float by) => bone >= 0 && chains != null && bone < chains.Length && chains[bone] >= 0 && chains[bone] != chain ? by : 0f;
                    float Rival(int bone, float by) => bone >= 0 && bone != own && !kin.Contains(bone) ? by : 0f;
                    rivalOut = rivalB;
                    foreach (int i in which)
                    {
                        var g = grip[i];
                        var w4 = new Vector4(Hand(g, 0), Hand(g, 1), Hand(g, 2), Hand(g, 3));
                        float all = g.Of(own) + w4.x + w4.y + w4.z + w4.w;
                        other.Add(all > 0.02f ? w4 * (1f / all) : default);
                        foreign.Add(Else(g.A, g.Wa) + Else(g.B, g.Wb) + Else(g.C, g.Wc) + Else(g.D, g.Wd));
                        if (claim != null)
                        {
                            float mine = g.Of(own);
                            foreach (int kb in kin) mine += g.Of(kb);
                            float ra = Rival(g.A, g.Wa), rb = Rival(g.B, g.Wb), rc = Rival(g.C, g.Wc), rd = Rival(g.D, g.Wd);
                            claim.Add(mine - Math.Max(Math.Max(ra, rb), Math.Max(rc, rd)));
                            cover.Add(Math.Min(all, 1f));
                            // (104: the bone that holds most of the rest of his skin there: is its part burnt too, so has a sheet of its own?)
                            int rv = ra >= rb && ra >= rc && ra >= rd ? g.A : rb >= rc && rb >= rd ? g.B : rc >= rd ? g.C : g.D;
                            float rw = Math.Max(Math.Max(ra, rb), Math.Max(rc, rd));
                            rivalB.Add(burntBones == null || rw < 0.05f || (rv >= 0 && rv < burntBones.Length && burntBones[rv]) ? 1f : 0f);
                        }
                    }
                }
                f.Read(tri, nor, map, other, foreign, claim, cover, rivalOut);
            }
            if (f.Burn || f.Crush) (made.Part, made.Pit) = f.MakeBurn(ribs, bones, seed);
            else if (f.Why == 6 && f.Jaw) (made.Part, made.Pit, made.Piece) = f.MakeJaw(seed);
            else if (f.Why == 6) (made.Part, made.Pit) = f.MakeCave(seed);
            else if (f.Gash) (made.Part, made.Pit) = f.MakeGash(ribs, bones, seed);
            else if (f.Pulled)
            {
                (made.Part, made.Pit) = f.MakePulled(ribs, bones, seed);
                if (made.Part != null) made.Guard = f.MakeGuard();
            }
            else if (f.Outline() && (last || !f.Edge))
            {
                (made.Part, made.Pit) = f.Make(ribs, bones, seed, hard);
                // (his skin sunk in round it, deeper than his ribs: the game's insides mustn't come in front of it)
                made.Guard = f.MakeGuard();
            }
            made.Ms = w.Elapsed.TotalMilliseconds;
            return made;
        });
    }
    private double openAskMost;

    // all of it a few times, over a made-up wound (the runtime makes what was used a lot fast in between)
    private static void WarmOpen()
    {
        try
        {
            const int G = FleshOpen.G;
            for (int n = 0; n < 12; n++)
            {
                if (n > 0 && n % 4 == 0) System.Threading.Thread.Sleep(250);
                var f = new FleshOpen { Hu = 0.1f, Hv = 0.1f, R0 = 0.12f, Hits = 0.05f, Grown = 0.5f, Why = n % 4 };
                for (int j = 0; j < G; j++)
                    for (int i = 0; i < G; i++)
                    {
                        float u = (i * 2f / (G - 1) - 1f) * 0.1f, v = (j * 2f / (G - 1) - 1f) * 0.1f, th = -u / 0.12f;
                        int k = j * G + i;
                        f.S[k] = new Vector3(MathF.Cos(th) * 0.12f, v, MathF.Sin(th) * 0.12f);
                        f.In[k] = new Vector3(-MathF.Cos(th), 0f, -MathF.Sin(th));
                        f.D[k] = Math.Max(0f, 0.05f - 12f * (u * u + v * v));
                        f.Ax[j] = new Vector3(0f, v, 0f);
                    }
                f.E1 = new Vector3(1f, 0f, 0f); f.E2 = new Vector3(0f, 0f, 1f); f.Up = Vector3.up;
                var tri = new List<Vector3> { new(0.12f, -0.1f, -0.1f), new(0.12f, 0.1f, 0f), new(0.12f, -0.1f, 0.1f) };
                f.Read(tri, new List<Vector3> { new(1f, 0f, 0f), new(1f, 0f, 0f), new(1f, 0f, 0f) }, null);
                if (n == 10) { f.Why = 6; f.Jaw = true; f.JawUw = 0.042f; f.JawHh = 0.030f; f.CaveDeep = 0.045f; f.CaveBlunt = true; try { f.MakeJaw(0.07f * n + 0.05f); } catch { } }
                else if (n % 3 == 1) { f.Why = 6; f.CaveA = f.CaveB = 0.055f; f.CaveDeep = 0.055f; f.CaveBlunt = true; f.MakeCave(0.07f * n + 0.05f); }
                else if (n % 4 == 3) { f.Gash = true; f.GashAxe = n % 8 == 3; f.Cuts.Add((-0.045f, -0.012f, 0.05f, 0.02f, 0.04f, 0.0075f)); f.MakeGash(n % 8 == 3, 0, 0.07f * n + 0.05f); }
                else if (n == 6) { f.Why = 8; var st = new FleshOpen.PullStrip { Half = 0.03f, Seed = 0.3f, Pv = -1f }; for (int k = 0; k < 9; k++) st.Way.Add((0f, 0.03f - 0.0075f * k)); f.Pulls.Add(st); FleshOpen.PulledWay(st.Way, st.Half, st.Seed, f.Also); f.Down = new Vector3(0f, -1f, 0f); f.MakePulled(true, 0, 0.47f); }
                else if (f.Outline()) f.Make(n % 3 == 0, n % 3 == 2 ? 1 : 0, 0.07f * n + 0.05f, 1f);
            }
        }
        catch { }
        // (176: and the ends of what a blade cuts off: the first ones took 40 ms, five times as long as the next)
        try
        {
            List<Vector3> tri = new(), nor = new(), face = new();
            const int N = 24;
            Vector3 On(int i, float y) { float a = 6.2831853f * i / N; return new(MathF.Cos(a) * 0.05f, y, MathF.Sin(a) * 0.045f); }
            for (int j = 0; j < 14; j++)
                for (int i = 0; i < N; i++)
                {
                    float y0 = -0.14f + 0.02f * j, y1 = y0 + 0.02f;
                    foreach (var p in new[] { On(i, y0), On(i, y1), On(i + 1, y0), On(i + 1, y0), On(i, y1), On(i + 1, y1) }) { tri.Add(p); nor.Add(Unit(new Vector3(p.x, 0f, p.z))); }
                }
            for (int i = 0; i < N; i++) { face.Add(default); face.Add(On(i + 1, 0f)); face.Add(On(i, 0f)); }
            for (int n = 0; n < 10; n++)
            {
                var s = new TornLimb(tri, nor, null, face, Vector3.up, false);
                if (s.Ok) s.Rim(0.05f, 0.04f, 1 + n % 3, 0.1f * n, 0.1f * n, null, -99f, 0f, n % 3 != 0);
                if (n == 4) System.Threading.Thread.Sleep(200);
            }
        }
        catch { }
    }

    private void OpenUp(OpenWound o, OpenMade m, float now)
    {
        var f = m.Shape;
        o.Shape = null;
        o.Edge = f.Edge;
        o.MidU = f.MidU; o.MidV = f.MidV;
        if (f.Edge && m.Part == null && o.Looks < 3)
        {
            // (it goes on past what was looked at)
            o.Looks++;
            o.Hv = Math.Min(0.30f, o.Hv * 1.4f);
            if (Lattice(o)) LookInto(o, now);
            return;
        }
        bool gone = tornStates.TryGetValue((o.Id, o.Part), out var ts) && ts.Done > 0;
        if (m.Part == null || gone || o.Bone == null)
        {
            opensNotSinceLog++;
            o.Score = o.Rim == null ? 0.6f : 0f;
            o.MadeAt = now;
            foreach (var q in opens) if (q.Into == o) q.Into = null;
            if (Settings.DebugLog.Value && openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} doesn't tear open by {o.Why}: {(gone ? "it came off" : $"the game draws only {f.Deepest * 1000f:0} mm of hole there, {f.Mean * 200f:0.0} cm wide")} ({o.Cc:0} cc shot out)");
            return;
        }
        var was = o.Rim;
        o.OthersIx = m.Others;
        NoteDraped(f);
        var r = new TornRim
        {
            PressedAs = o.PressedAs, Wound = true, Dim = o.Ripped || (o.Gash && o.Strokes.Exists(s => s.Look == 3)) ? 0.42f : 0f, Caved = o.Kind == 6 || o.Gash, JawGap = o.IsJaw, Clean = o.Gash && !Sawn(o) && (o.Kind != 2 || o.Strokes.Count == 0), Sawn = o.Gash && Sawn(o), Gash = o.Gash, HeldAt = o.Pulled ? o.PeelJawsAt : null, HeldBy = o.Pulled ? o.PeelHeld : null, Exit = o.Kind == 7, Zone = o.Zone, Of = o.B, Bone = o.Bone, Bind = o.Bind, Body = o.Body, Id = o.Id, At = f.At, Out = f.Out, Way = f.Out, Seed = o.Seed, Born = now, Skin = SkinColor(o.B),
            Down = o.Bone.InverseTransformDirection(Vector3.down), Soak = 0.45f, Pulses = !o.Alive ? 0 : o.Gash && o.LastAt >= o.MadeAt && f.Floor > 0.010f ? 9 : was == null ? 5 : 0,      // (174: a cut goes on bleeding, and every blow opens it again)
            PulseAt = now + 0.1f, DripAt = now + 0.1f, Opening = was == null,
            EdgeAt = f.EdgeAt, EdgeW = f.EdgeW, FloorAt = f.FloorAt, Deep = f.Floor, Wide = o.Pulled ? f.Mean * 2.5f : f.Mean,      // (169: skin pulled off all over him isn't a bowl to be lit as one)
            Thru0 = f.ThroughR > 0f ? new Vector4(f.ThroughA.x, f.ThroughA.y, f.ThroughA.z, f.ThroughR * 0.88f) : default,
            Thru1 = f.ThroughR > 0f ? new Vector4(f.ThroughD.x, f.ThroughD.y, f.ThroughD.z, f.ThroughB) : default,
            Thru2 = f.ThroughR > 0f ? new Vector4(f.ThroughF, Dot(f.At - (f.ThroughA + f.ThroughD * f.ThroughB), f.Out), 0f, 1f) : default
        };
        if (was != null)
        {
            // (the same wound, grown: what got on it stays)
            r.Soak = Math.Max(r.Soak, was.Soak);
            r.SpotCount = was.SpotCount;
            Array.Copy(was.Spots, r.Spots, was.Spots.Length);
            r.Down = was.Down; r.Blood = was.Blood; r.BloodAt = was.BloodAt; r.PitSoak = was.PitSoak;
            r.Film = was.Film; r.FilmAsked = was.FilmAsked; r.Cuts = was.Cuts; r.Pieces = was.Pieces;
            r.S = was.S; r.Sv = was.Sv; r.V = was.V;
            r.Known = false;
            r.Born = o.LastAt > now - 1f ? now : was.Born;
            r.Char = was.Char; r.ShownChar = was.ShownChar; r.CharTo = was.CharTo; r.Acid = r.ShownAcid = was.Acid;
            // (172: cauterized or stapled shut it stays so, until it is cut again)
            if (o.LastAt < o.SearedAt + 0.05f) { r.Seared = was.Seared; r.SearK = was.SearK; }
            // (98: its light as it was, and its sun probes: made anew it flashed lit or dark for a moment)
            r.Sun = was.Sun; r.SunWant = was.SunWant; r.SunAt = was.SunAt; r.SunShown = was.SunShown;
            TakeProbeSlot(was, r);
            rims.Remove(was);
        }
        else TooManyOpens(o);
        if (o.Eaten || o.Melts.Count > 0) r.Char = r.ShownChar = Math.Max(r.Char, 0.28f);      // (169: acid: its edges burnt dark)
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
        if (m.Pit != null) MakePit(r, m.Pit);                // (91: his jaw's gap has none: his mouth is in the sheet)
        if (m.Guard != null) MakeGuard(r, m.Guard, f.GuardDeep);
        // (bent with his joints it reaches farther than it was made)
        foreach (var mesh in new[] { r.Mesh, r.PitMesh, r.GuardMesh }) { if (mesh == null) continue; var bx = mesh.bounds; mesh.bounds = new Bounds(bx.center, (Vector3)bx.size + new Vector3(0.7f, 0.7f, 0.7f)); }
        BendWound(r);
        r.Mid = f.At;
        if (was == null) for (int i = 0; i < 4 && m.Part.Tips.Count > 0; i++) AddSpot(r, m.Part.Tips[rng.Next(m.Part.Tips.Count)] - f.Out * (0.01f * Rand()), 0.008f + 0.014f * Rand());
        FindWhatItLiesOn(r, now);
        RimLook(r, r.Opening ? 0.45f : 0f);
        if (was == null) HangOffRim(r, o.HeadHole || o.Bullet ? (f.Mean > 0.02f ? 2 : 0) : o.Gash ? r.Sawn || f.GashRough ? 3 : o.Kind == 2 ? 2 : 0 : r.Caved ? 4 : o.Kind == 7 ? 1 + rng.Next(2) : o.Kind == 8 ? 1 : 3, now);       // (shreds of flesh hanging out over its edge; a clean cut has none)
        if (was != null) { CarryHanging(r, was); DropRim(was); }
        float deeper = f.Floor - o.Deep, wider = f.Mean - o.Mean;
        bool hit = o.LastAt >= o.MadeAt || was == null;
        o.Rim = r;
        o.Score = 0f;
        o.Made = f; o.MadeTh = o.Th0; o.MadeY = o.Y0; o.MadeRc = o.Rc;
        o.Mean = f.Mean;
        o.Deep = f.Floor;
        o.MadeAt = now;
        o.ProbeAt = now + 0.3f;
        o.OrgansAt = 0f;
        opensSinceLog++;
        if (f.Has.Length > 0) jointHolesSinceLog++;
        openMost = Math.Max(openMost, f.Mean * 2f);
        openDeepest = Math.Max(openDeepest, f.Floor);
        Vector3 p = o.Bone.TransformPoint(f.At), n = Unit(o.Bone.TransformDirection(f.Out));
        float size = Math.Clamp(f.Mean / 0.045f, 0.5f, 1.5f);
        if (hit)
        {
            bool gun = o.Why is "a shotgun" or "a shotgun along his skin" or "an explosion", bullets = o.Why == "bullets";
            if (gun || (bullets && was == null)) GoreSound(GoreMix.Kind.Blast, p, (was == null ? 1.05f : 0.85f) * (bullets ? 0.75f : 1f) * Math.Clamp(MathF.Sqrt(size), 0.75f, 1.1f), bullets ? 1.15f : 1f);
            else if (bullets) GoreSound(GoreMix.Kind.Hit, p, 0.8f);
            else if (o.Why == "shrapnel" || o.Strokes.Count > 0 || (o.Surgical && o.Kind == 8)) { }                // (158: the blast itself is heard; 168: the surgeon's tools make their own sounds)
            else if (o.Kind != 5 && o.Kind != 6 && o.Kind != 7) GoreSound(was != null ? GoreMix.Kind.Squish : GoreMix.Kind.Pull, p, was != null ? 0.45f : 0.75f * MathF.Sqrt(size), 0.95f + 0.1f * Rand());      // (an exit wound: the shot's own sound is heard)
            if (was == null || (o.Strokes.Count == 0 && !(o.Surgical && o.Kind == 8))) HeadBlood(p, n, 0.75f, (int)((was != null ? 6f : 20f) * size), now);
            // (174, owner: "Too little blood": spray along the swing)
            if (o.Gash && o.Why is "an axe" or "a blade" && swingDir.sqrMagnitude > 0.5f)
                HeadBlood(p + n * 0.01f, Unit(swingDir * 0.9f + n * 0.45f), 0.32f, (int)(12f + 700f * Math.Min(f.Floor, 0.05f)), now);
            NoteBleeding(p);
        }
        if (o.Kind == 7 && was == null) exitsOpenedSinceLog++;
        int taken = TakeIn(o);
        if (o.Kind == 6) { if (o.IsJaw) JawMade(o, f, m, was != null, with, now); else CaveGoreMade(o, f, m, was != null, with, now); return; }
        if (o.Gash)
        {
            gashesSinceLog++;
            gashLongest = Math.Max(gashLongest, f.GashLong);
            if (Settings.DebugLog.Value && openLogs++ < 160)
                Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? hit ? "cut deeper" : "gash made anew (the game's dent changed)" : "cut open")} by {o.Why} ({o.Weapon}): {f.Cuts.Count + f.Paths.Count} gash{(f.Cuts.Count + f.Paths.Count == 1 ? "" : "es")}{(f.Paths.Count > 0 ? $" ({f.Paths.Count} as the hand went{(f.GashBits > 0 ? $", torn by the saw: {f.GashBits} shreds, lumps and chips" : "")})" : "")}, the longest {f.GashLong * 100f:0.0} cm, gaping {f.GashOpen * 100f:0.0} cm, {f.Floor * 100f:0.0} cm deep of the {f.Thick * 100f:0.0} he is thick there ({string.Join(", ", o.Cuts.ConvertAll(c => $"{(c.B - c.A).magnitude * 100f:0.0} cm x{c.Hits}, the game's {c.Deep * 100f:0.0} deep"))}){(f.GashRibs > 0 ? ", through his ribs" : "")}, {m.Part.P.Count + m.Pit.P.Count} points, {(with.Length > 0 ? "bends with " + with : "on one bone")}{(taken > 0 ? $", took in {taken} others" : "")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after the blow");
            return;
        }
        if (o.HeadHole)
        {
            if (was == null) headHolesMadeSinceLog++;
            // (107: by the size it should be, not as made: a rifle round's hole once followed the game's dent standing 13 mm beside it to 10 cm
            // and was taken for blown out, its bits thrown)
            bool blown = o.Want > 0.035f && f.Mean > 0.030f && !o.MadeBlown;
            if (blown) { headHolesBlownSinceLog++; o.MadeBlown = true; BlowOutBits(o, p, n, Math.Min(f.Mean, o.Want * 1.15f), now); }
            headHoleWidest = Math.Max(headHoleWidest, f.Mean * 2f);
            if (Settings.DebugLog.Value && openLogs++ < 160)
                Plugin.L.LogInfo($"Sanguine: body {o.Id}'s head {(blown ? "BLOWN OUT WHERE IT WAS HIT (" + (o.Kind == 7 ? "where it went out" : "where it went in") + ")" : was != null ? hit ? "holed deeper" : "hole made anew (the game's dent changed)" : o.Kind == 7 ? "HOLED WHERE A SHOT CAME OUT" : "HOLED WHERE IT WAS HIT")} by {o.Why}: {f.Mean * 200f:0.0} cm wide ({o.Want * 200f:0.0} wanted), {f.Floor * 100f:0.0} cm deep into him of the {f.Thick * 100f:0.0} his head is thick there (scalp, the skull broken through, his brain; the game's dent {f.Deepest * 100f:0.0} cm), {o.Cc:0} cc in {o.Hits} wounds, {m.Part.P.Count + m.Pit.P.Count} points, {(with.Length > 0 ? "bends with " + with : "on one bone")}{(taken > 0 ? $", took in {taken} others" : "")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after the shot");
            return;
        }
        if (o.Bullet)
        {
            if (was == null) bulletHolesMadeSinceLog++;
            bulletHoleWidest = Math.Max(bulletHoleWidest, f.Mean * 2f);
            if (Settings.DebugLog.Value && openLogs++ < 160)
                Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? hit ? "holed deeper" : "hole made anew (the game's dent changed)" : o.Kind == 7 ? "HOLED WHERE A BULLET CAME OUT" : "HOLED WHERE A BULLET WENT IN")}: {f.Mean * 200f:0.0} cm wide ({o.Want * 200f:0.0} wanted), {f.Floor * 100f:0.0} cm deep of the {f.Thick * 100f:0.0} he is thick there (skin, fat, muscle, the bullet's track; the game's dent {f.Deepest * 100f:0.0} cm), {o.Cc:0} cc in {o.Hits} wounds, {m.Part.P.Count + m.Pit.P.Count} points, {(with.Length > 0 ? "bends with " + with : "on one bone")}{(taken > 0 ? $", took in {taken} others" : "")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after the shot");
            return;
        }
        if (o.Kind == 8)
        {
            peelsSinceLog++;
            peelLongest = Math.Max(peelLongest, f.PeelLong);
            if (f.PeelHangs) peelsHangingSinceLog++;
            if (o.Pulled)
            {
                peelsMostSL = Math.Max(peelsMostSL, o.Peels.Count);
                if (Settings.DebugLog.Value && now >= o.PeelSaid && openLogs++ < 160)
                {
                    o.PeelSaid = now + 1f;
                    Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name}: his skin pulled off in {o.Peels.Count} strip{(o.Peels.Count == 1 ? "" : "s")} ({string.Join(", ", o.Peels.ConvertAll(s => $"{s.Free * 100f:0} cm{(s.Held ? " (held)" : "")}"))}): {f.PulledArea * 1e4f:0} cm2 of him bared in {f.PulledLoops} outline{(f.PulledLoops == 1 ? "" : "s")}, {f.PulledFlaps} flaps on him{(f.PeelRolled ? ", rolled up" : f.PeelHangs ? $", hanging off ({f.PeelTurn * 57.3f:0} degrees from lying back)" : "")}, {f.Spare.Count} holes beside it left as they are, {m.Part.P.Count + m.Pit.P.Count} points, {(with.Length > 0 ? "bends with " + with : "on one bone")}{(taken > 0 ? $", took in {taken} others" : "")}; asked in {o.AskMs:0.0} ms, worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after");
                }
                return;
            }
            if (Settings.DebugLog.Value && openLogs++ < 160)
                Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? hit ? "peeled farther" : "flap made anew (" + (o.Made != null && o.Made.Hangs ? "he was turned" : "the game's dent changed") + ")" : "SKIN PEELED OFF")} by {o.Why} ({o.Graze / Math.Max(o.GrazeCc, 1e-3f) * 100f:0}% of {o.Cc:0} cc hit along his skin): a strip {f.Mean * 200f:0.0} cm across, {f.Floor * 100f:0.0} cm deep, the flap {f.PeelLong * 100f:0.0} cm long {(f.PeelHangs ? $"hanging off ({f.PeelTurn * 57.3f:0} degrees from lying back)" : "folded back over his skin")}, {m.Part.P.Count + m.Pit.P.Count} points, {(with.Length > 0 ? "bends with " + with : "on one bone")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after");
            return;
        }
        if (Settings.DebugLog.Value && openLogs++ < 160)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {o.Zone.name} {(was != null ? hit ? "torn open deeper" : "wound made anew (the game's dent changed)" : "torn open")} by {o.Why}: a hole {f.Mean * 200f:0.0} cm wide ({o.Want * 200f:0.0} wanted) and {f.Floor * 100f:0.0} cm deep of the {f.Thick * 100f:0.0} he is thick there (the game's dent {f.Deepest * 100f:0.0}; {(was != null ? $"{deeper * 100f:+0.0;-0.0} deeper, {wider * 200f:+0.0;-0.0} wider; " : "")}{o.Cc:0} cc shot out in {o.Hits} wounds), his skin sunk in {(o.Sink != null ? o.Sink.Deep * 100f : 0f):0.0} cm round it (halfway out the game draws {o.Sunk * 100f:0.0}), {m.Part.P.Count + m.Pit.P.Count} points, his skin known {f.Seen * 100f:0}%, {(with.Length > 0 ? "bends with " + with : "on one bone")}{(taken > 0 ? $", took in {taken} others" : "")}{(f.Joint > 0 ? $"; {FleshOpen.JointName(f.Joint)} {o.JointCm:0} cm off" + (f.Has.Length > 0 ? ": " + f.Has : ", nothing of it open") : "")}; asked in {o.AskMs:0.0} ms, worked out in {m.Ms:0} ms beside the game, shown {(now - o.Began) * 1000f:0} ms after{(f.Edge ? "; it goes on past what was looked at" : "")}");
    }
    private float openDeepest, peelLongest;
    private int jointHolesSinceLog;
    private int peelsSinceLog, peelsHangingSinceLog, peelsMostSL, peelsJoinedSL;

    // Others that have grown into this one are part of it from now on: two holes over each other took turns in covering
    // one another, and that flickered. Both stay until one that takes in all of it is made (a few frames).
    private int TakeIn(OpenWound o)
    {
        int n = 0;
        if (o.Kind == 6) return 0;
        for (int i = opens.Count - 1; i >= 0; i--)
        {
            var q = opens[i];
            if (q == o || q.Id != o.Id || q.Body != o.Body || q.Chain != o.Chain || q.Kind == 6) continue;
            if ((o.Ripped || q.Ripped) && q.Into != o) continue;      // (168: each tear round a joint as it is)
            if (o.Flayed && q.Flayed && q.Into != o) continue;        // (169: skinned part by part: all of him as one was too much for one shape)
            if (q.Into == o)
            {
                if (q.Rim != null) { rims.Remove(q.Rim); DropRim(q.Rim); }
                DropSeen(q);
                opens.RemoveAt(i);
                n++;
                continue;
            }
            if (q.Into != null || q.Work != null) continue;
            // (168: a hole and a long line a hand cut: as they are. As one, the hole took in a round place as wide as the line is long)
            if (q.Gash != o.Gash && (q.Strokes.Count > 0 || o.Strokes.Count > 0)) { if (o.Gash) TrimStrokes(o, q, Time.time); else TrimStrokes(q, o, Time.time); continue; }
            // (169: skin pulled off him: a hole there stays as it is, what is bared ends round it)
            if (o.Pulled != q.Pulled && !o.Gash && !q.Gash)
            {
                var (peel, hole) = o.Pulled ? (o, q) : (q, o);
                if (hole.Rim != null && hole.Made != null && peel.Made != null && !peel.Made.Spare.Exists(s => s.F == hole.Made) && Meet(peel, hole))
                {
                    peel.Hold = true; peel.Looks = 0;
                    peel.DueAt = Math.Min(peel.DueAt, Math.Max(Time.time, peel.MadeAt + 0.07f));
                }
                continue;
            }
            if (q.Rim == null)
            {
                if (!Covers(o, q.Rest, 0.01f)) continue;
                if (o.Pulled && q.Pulled) { foreach (var s in q.Peels) if (!o.Peels.Contains(s)) o.Peels.Add(s); o.Melts.AddRange(q.Melts); }
                TakeInGash(o, q);
                o.Cc += q.Cc;
                o.Total += q.Total * 0.5f;
                opens.RemoveAt(i);
                continue;
            }
            if (!Meet(o, q) && !Meet(q, o)) continue;
            // (the bigger one keeps its looks)
            var (keep, go) = q.Mean > o.Mean ? (q, o) : (o, q);
            // (a gash and a hole: the hole keeps its looks; two gashes: one with the lines of both)
            if (keep.Gash != go.Gash && keep.Gash) (keep, go) = (go, keep);
            // (169: two places his skin was pulled off: one with all the strips of both. Owner: "if you take it off on one side and then rip it off
            // on the other, the gore resets": only one way it went was kept)
            if (keep.Pulled && go.Pulled) { foreach (var s in go.Peels) if (!keep.Peels.Contains(s)) keep.Peels.Add(s); keep.Melts.AddRange(go.Melts); go.Melts.Clear(); keep.AcidAt = Math.Max(keep.AcidAt, go.AcidAt); peelsJoinedSL++; }
            else if (!TakeInGash(keep, go)) keep.Also.Add((MiddleOf(go), Math.Max(0.012f, go.Mean * 0.92f)));
            keep.Also.AddRange(go.Also);
            if (keep.Also.Count > 12) keep.Also.RemoveRange(0, keep.Also.Count - 12);
            keep.Cc += go.Cc;
            keep.Total += go.Total * 0.5f;
            if (!go.Bullet) keep.Bullet = false;              // (100: met a torn-open wound: torn open too)
            keep.Looks = 0;
            keep.DueAt = Math.Min(keep.DueAt, Time.time);
            go.Into = keep;
            go.DueAt = float.MaxValue;
            opensMetSinceLog++;
            if (go == o) break;
        }
        return n;
    }
    private int opensMetSinceLog;
    private static Vector3 MiddleOf(OpenWound o) => PlaceOf(o, o.Made.MidU, o.Made.MidV);
    private static Vector3 PlaceOf(OpenWound o, float u, float v)
    {
        float y = o.MadeY + v, th = o.MadeTh - u / o.MadeRc;
        Vector2 ax = HumanoidTissue.AxisXZ(o.Chain, y);
        return new Vector3(ax.x + MathF.Cos(th) * o.MadeRc, y, ax.y + MathF.Sin(th) * o.MadeRc);
    }
    private static bool Meet(OpenWound a, OpenWound b)
    {
        if (a.Made == null || b.Made == null) return false;
        if (Covers(a, MiddleOf(b), 0.01f)) return true;
        for (int i = 0; i < FleshOpen.Around; i += 6) { b.Made.EdgePlace(i, out float u, out float v); if (Covers(a, PlaceOf(b, u, v), 0.014f)) return true; }
        return false;
    }
    // ================================================================ the hole on him

    private void MakePit(TornRim r, TornHead.Part m)
    {
        r.PitMesh = PartMesh(m);
        r.PitPart = m;
        r.PitGo = new GameObject("CarlFlowPit");
        r.PitGo.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(r.PitGo.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshFilter>()).Pointer);
        r.PitMr = new MeshRenderer(r.PitGo.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = r.PitMesh;
        if (pitEndMat == null) r.PitMr.sharedMaterial = pitMat;
        else { var two = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(2); two[0] = pitMat; two[1] = pitEndMat; r.PitMr.sharedMaterials = two; }
        r.PitMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.PitMr.receiveShadows = false;
        r.PitMr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        r.PitGo.layer = r.Bone.gameObject.layer;
        r.PitGo.transform.localScale = r.Bone.lossyScale;
        r.PitGo.transform.SetPositionAndRotation(r.Bone.position, r.Bone.rotation);
        LightNow(r);
    }

    // (87) over his skin sunk in round it: the game's ribs, under his skin as it was, mustn't show in front of it (CarlFlowPitGuard)
    private void MakeGuard(TornRim r, TornHead.Part m, float deep)
    {
        if (guardMat == null || guardBackMat == null) return;
        r.GuardMesh = PartMesh(m);
        r.GuardPart = m;
        r.GuardGo = new GameObject("CarlFlowPitGuard");
        r.GuardGo.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(r.GuardGo.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshFilter>()).Pointer);
        r.GuardMr = new MeshRenderer(r.GuardGo.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = r.GuardMesh;
        var two = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(2);
        two[0] = guardMat; two[1] = guardBackMat;
        r.GuardMr.sharedMaterials = two;
        r.GuardMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.GuardMr.receiveShadows = false;
        r.GuardMr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.GuardGo.layer = r.Bone.gameObject.layer;
        r.GuardGo.transform.localScale = r.Bone.lossyScale;
        r.GuardGo.transform.SetPositionAndRotation(r.Bone.position, r.Bone.rotation);
        guardsMadeSinceLog++;
        guardDeepest = Math.Max(guardDeepest, deep);
    }

    // (tornBlock holds what its flaps were just given)
    private void PitLook(TornRim r)
    {
        bool film = r.Mapped && r.Film != null && !r.Film.WasCollected;
        tornBlock.SetVector(Id("_TornWet"), new Vector4(r.Soak + r.PitSoak, film ? 1f : 0f, 0f, r.SpotCount));
        float level = PoolIn(r);
        r.ShownBlood = r.Blood;
        r.ShownHeave = r.Heave;
        tornBlock.SetVector(Id("_TornPool"), new Vector4(float.IsFinite(level) ? 1f : 0f, float.IsFinite(level) ? level : 0f, Frac(r.Seed * 37.7f), Frac(r.Seed * 91.3f)));
        tornBlock.SetVector(Id("_TornOut"), new Vector4(r.Out.x, r.Out.y, r.Out.z, r.Deep));      // (the light falls in that way; from afar it is lit as one bowl)
        tornBlock.SetVector(Id("_TornMid"), new Vector4(r.At.x, r.At.y, r.At.z, r.Wide));
        tornBlock.SetVector(Id("_TornThru0"), r.Thru0); tornBlock.SetVector(Id("_TornThru1"), r.Thru1); tornBlock.SetVector(Id("_TornThru2"), r.Thru2);
        tornBlock.SetFloat(Id("_TornAcid"), r.Acid);         // (172: every pit's: the block is shared)
        LampBlock(tornBlock, r.Lit);                         // (176: the lamps; its flaps get theirs in passes of their own)
        r.PitMr.SetPropertyBlock(tornBlock);
        if (r.GuardMr != null) r.GuardMr.SetPropertyBlock(tornBlock);      // (it bends as the hole does)
    }
    private static float Frac(float x) => x - MathF.Floor(x);
    // how high blood stands in it (world): between its lowest place and the lowest of its edge. NaN: none
    private static float PoolIn(TornRim r)
    {
        float fill = Math.Min(r.Blood + r.Heave, 1f);       // (96: a sucking chest wound's breath lifts and draws it in)
        if (fill < 0.03f || r.FloorAt == null || r.Bone == null) return float.NaN;
        var to = new Pose3(r.Bone.localToWorldMatrix);
        float lo = float.MaxValue, hi = float.MaxValue;
        foreach (var p in r.FloorAt) lo = Math.Min(lo, to.Point(p).y);
        foreach (var p in r.EdgeAt) hi = Math.Min(hi, to.Point(p).y);
        return hi > lo + 0.004f ? lo + (hi - lo) * MathF.Pow(fill, 0.6f) : float.NaN;
    }

    // his skin there goes with two bones: so does this. (Each frame; the same for how high blood stands in it.)
    private void BendWound(TornRim r)
    {
        if (r.Blood > 0f && Time.time > r.BloodAt + 0.6f) r.Blood = Math.Max(0f, r.Blood - Time.deltaTime * 0.5f);
        if (MathF.Abs(r.Blood - r.ShownBlood) > 0.015f || MathF.Abs(r.Heave - r.ShownHeave) > 0.012f || (r.Blood > 0.03f && (Time.frameCount + r.Id) % 6 == 0 && r.V.sqrMagnitude > 1e-4f)) r.Redo = true;
        if (BendBones(r, r.Others, ref r.Bends)) r.Redo = true;
    }
    // (177: also for his skin behind a cut end, FlowCore.Limbs.Back.cs) how each of the other bones lies against its own now. true = changed
    private bool BendBones(TornRim r, OtherBone[] others, ref bool bends)
    {
        if (others == null || others.Length == 0) { bends = false; return false; }
        var to = r.Bone.worldToLocalMatrix;
        bool changed = !bends;
        foreach (var q in others)
        {
            Vector4 a = new(1f, 0f, 0f, 0f), b = new(0f, 1f, 0f, 0f), c = new(0f, 0f, 1f, 0f);
            bool held = false;
            if (q.T != null && !q.T.WasCollected && q.T.gameObject.activeInHierarchy && (goneParts.Count == 0 || !IsAway(q.T)))
            {
                var m = to * q.T.localToWorldMatrix * q.Bind;
                // (it came off, or was cut away: what went with it stays where it is)
                float off = (new Pose3(m).Point(q.Seam) - q.Seam).magnitude;
                held = off < (q.Piece != null ? 0.25f : q.Joined ? q.Held ? 0.14f : 0.10f : 0.8f);
                // (120) and at once once it hangs on nothing that holds this one's bone: torn or cut off him. It went on 14-25 cm first, and the
                // hole's skin stretched across the gap after the piece (owner: "limbs that come off stretch weirdly for a moment")
                if (held && off > 0.008f && r.Of != null && !r.Of.WasCollected && ApartFrom(r.Of, q.T, r.Bone)) { held = false; if (q.Held) holesLetGoSinceLog++; }
                if (held) { a = new(m.m00, m.m01, m.m02, m.m03); b = new(m.m10, m.m11, m.m12, m.m13); c = new(m.m20, m.m21, m.m22, m.m23); }
            }
            q.Held = held;
            if (Off(a, q.A) + Off(b, q.B) + Off(c, q.C) < 0.003f) continue;
            q.A = a; q.B = b; q.C = c;
            changed = true;
        }
        bends = true;
        return changed;
        static float Off(Vector4 x, Vector4 y) => MathF.Abs(x.x - y.x) + MathF.Abs(x.y - y.y) + MathF.Abs(x.z - y.z) + MathF.Abs(x.w - y.w) * 8f;
    }
    // (120) which of his parts and pieces hang together: the body each joint leads up to (once a frame a body; transform -> its root's)
    private readonly Dictionary<IntPtr, IntPtr> rootOf = new(), upOf = new();
    private readonly Dictionary<IntPtr, int> rootsAt = new();
    private int holesLetGoSinceLog;
    private IntPtr RootOf(RagdollBody b, Transform t)
    {
        if (t == null) return IntPtr.Zero;
        if (!rootsAt.TryGetValue(b.Pointer, out int at) || at != Time.frameCount)
        {
            if (rootsAt.Count > 64) { rootsAt.Clear(); rootOf.Clear(); }
            rootsAt[b.Pointer] = Time.frameCount;
            upOf.Clear();
            var all = new List<IntPtr>();
            void Link(Rigidbody rb, Joint j)
            {
                if (rb == null) return;
                IntPtr me = rb.transform.Pointer, to = IntPtr.Zero;
                try
                {
                    var c = j != null && !j.WasCollected ? j.connectedBody : null;
                    if (c != null) to = c.transform.Pointer;
                    // (152: a joint we let go of holds nothing any more)
                    if (c != null && jointsLetGo.Count > 0 && jointsLetGo.Contains(j.Pointer)) { var cj = new ConfigurableJoint(j.Pointer); if (IsLetGo(cj)) to = IntPtr.Zero; else jointsLetGo.Remove(j.Pointer); }
                    // (157) and one whose two ends lie apart holds nothing either, whatever the game says: his chest and belly, torn in two by the
                    // train, still counted as one with 20 m between them, and his skin was drawn all the way (owner: "gore stretches oddly")
                    if (c != null && to != IntPtr.Zero)
                    {
                        var cj = new ConfigurableJoint(j.Pointer);
                        Vector3 pa = j.transform.TransformPoint(cj.anchor), pb = c.transform.TransformPoint(cj.connectedAnchor);
                        if ((pa - pb).sqrMagnitude > 0.13f * 0.13f) to = IntPtr.Zero;
                    }
                }
                catch { }
                upOf[me] = to;
                all.Add(me);
            }
            try
            {
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z == null) continue;
                    Link(z.Body, z.Joint);
                    int k = 0;
                    for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Link(q.Body, q.Joint);
                }
            }
            catch { }
            foreach (var me in all)
            {
                IntPtr r = me;
                for (int s = 0; s < 24 && upOf.TryGetValue(r, out var up) && up != IntPtr.Zero; s++) r = up;
                rootOf[me] = r;
            }
        }
        return rootOf.TryGetValue(t.Pointer, out var root) ? root : IntPtr.Zero;       // (not one of his parts or pieces: not known)
    }
    private bool ApartFrom(RagdollBody b, Transform a, Transform c)
    {
        IntPtr ra = RootOf(b, a), rc = RootOf(b, c);
        return ra != IntPtr.Zero && rc != IntPtr.Zero && ra != rc;
    }

    // where a place of it (in its own bone's space) is now, going with the other bones as w says
    private static Vector3 OnHim(TornRim r, Vector3 p, Vector4 w)
    {
        if (!r.Bends || r.Others == null) return r.Bone.TransformPoint(p);
        Vector3 s = p * (1f - w.x - w.y - w.z - w.w);
        for (int i = 0; i < r.Others.Length; i++)
        {
            var q = r.Others[i];
            float k = i == 0 ? w.x : i == 1 ? w.y : i == 2 ? w.z : w.w;
            s += new Vector3(q.A.x * p.x + q.A.y * p.y + q.A.z * p.z + q.A.w, q.B.x * p.x + q.B.y * p.y + q.B.z * p.z + q.B.w, q.C.x * p.x + q.C.y * p.y + q.C.z * p.z + q.C.w) * k;
        }
        return r.Bone.TransformPoint(s);
    }
    private static Vector3 EdgeOnHim(TornRim r, int i) => OnHim(r, r.EdgeAt[i], r.EdgeW != null && i < r.EdgeW.Count ? r.EdgeW[i] : default);

    // How far its edge is off his skin now (m; the most, and on average): his skin worked out as the game's mesh of him
    // moves it, with all its bones. For the log and captures: a floating edge shows here.
    private float OffHisSkin(TornRim r, out float mean, bool quick = false)
    {
        mean = 0f;
        var bones = r.Of != null && !r.Of.WasCollected ? r.Of.Skin?.bones : null;
        if (bones == null || bodySkin == null || bodySkinGrip == null || r.EdgeAt == null || r.EdgeAt.Count == 0) return -1f;
        var his = GripOf(r.Of);
        var to = new Pose3[his.Binds.Length];
        for (int i = 0; i < to.Length; i++) to[i] = i < bones.Length && bones[i] != null ? new Pose3(bones[i].localToWorldMatrix * his.Binds[i]) : default;
        int n = bodySkin.Count;
        var at = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var g = his.Grip[i];
            Vector3 p = bodySkin[i], s = default;
            if (g.Wa > 0f) s += to[g.A].Point(p) * g.Wa;
            if (g.Wb > 0f) s += to[g.B].Point(p) * g.Wb;
            if (g.Wc > 0f) s += to[g.C].Point(p) * g.Wc;
            if (g.Wd > 0f) s += to[g.D].Point(p) * g.Wd;
            at[i] = s;
        }
        float most = 0f;
        // (quick, 102: every 3rd place on its edge, against his skin within 30 cm of it only: ~10x fewer tests)
        int step = quick ? 3 : 1, counted = 0;
        List<int> near = null;
        if (quick)
        {
            near = new List<int>();
            Vector3 c0 = EdgeOnHim(r, 0);
            for (int i = 0; i + 2 < n; i += 3) if ((at[i] - c0).sqrMagnitude < 0.09f) near.Add(i);
        }
        for (int e = 0; e < r.EdgeAt.Count; e += step)
        {
            Vector3 p = EdgeOnHim(r, e);
            float best = 9f;
            if (near != null) foreach (int i in near) best = Math.Min(best, ToTriangle(p, at[i], at[i + 1], at[i + 2]));
            else for (int i = 0; i + 2 < n; i += 3) best = Math.Min(best, ToTriangle(p, at[i], at[i + 1], at[i + 2]));
            best = MathF.Sqrt(best);
            most = Math.Max(most, best);
            mean += best;
            counted++;
        }
        mean /= Math.Max(counted, 1);
        return most;
    }
    private static float ToTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Dot(ab, ap), d2 = Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return ap.sqrMagnitude;
        Vector3 bp = p - b;
        float d3 = Dot(ab, bp), d4 = Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return bp.sqrMagnitude;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return (ap - ab * (d1 / Math.Max(d1 - d3, 1e-12f))).sqrMagnitude;
        Vector3 cp = p - c;
        float d5 = Dot(ab, cp), d6 = Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return cp.sqrMagnitude;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return (ap - ac * (d2 / Math.Max(d2 - d6, 1e-12f))).sqrMagnitude;
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return (bp - (c - b) * ((d4 - d3) / Math.Max(d4 - d3 + d5 - d6, 1e-12f))).sqrMagnitude;
        float k = 1f / Math.Max(va + vb + vc, 1e-18f);
        return (ap - ab * (vb * k) - ac * (vc * k)).sqrMagnitude;
    }
    private int offLogs;
    private float offMost;
    // (102) Its edge off his skin (owner: "occasionally, the skin floats in the air next to it"): one hole looked at every 0.2 s;
    // standing > 1.5 cm off (and 0.6 on average) it is made anew as he lies now; if that didn't help (off again within 1.5 s), it goes
    // and the game's wound is left.
    private float offWatchAt;
    private int offWatchI, offRemadeSinceLog, offDroppedSinceLog;
    private void WatchHolesOff(float now)
    {
        if (now < offWatchAt || opens.Count == 0 || bodySkin == null) return;
        offWatchAt = now + 0.2f;
        var o = opens[offWatchI++ % opens.Count];
        if (o.Rim == null || o.Work != null || o.Kind == 6 || o.Ripped || o.Rim.Split || o.Made == null || now < o.MadeAt + 0.8f) return;
        if (o.Made.Lowest > 0.008f || (o.Sink != null && o.Sink.Deep > 0.004f)) return;      // (in a dent pressed into his skin: not known there)
        if (OnTable && o.Id == tbId && o.Body == tbMan.Pointer) return;      // (166: strapped down he lies as he is held; the surgeon's cuts were taken away and the game's stab came back)
        if ((o.Kind == 10 && o.Why != "the fall" && o.Why != "the train") || PressedThere(o)) return;          // (111: a machine pressed him flat there: his skin isn't where his bones say. Moved about, his holes went)          // (111: a machine pressed him flat: his skin isn't where his bones say. Moved about, his holes went)
        float most = OffHisSkin(o.Rim, out float mean, true);
        if (most < 0.015f || mean < 0.006f) return;
        if (now - o.OffFixedAt < 1.5f)
        {
            offDroppedSinceLog++;
            if (Settings.DebugLog.Value && offLogs++ < 40) Plugin.L.LogInfo($"Sanguine: the hole in body {o.Id}'s {o.Zone.name} still stands {most * 100f:0.0} cm off his skin after it was made anew: taken away (the game's wound left)");
            rims.Remove(o.Rim); DropRim(o.Rim); DropSeen(o); opens.Remove(o);
            return;
        }
        // (183: again and again on somebody being thrown about: each time a few ms. Longer and longer in between)
        if (now - o.OffFixedAt < 2f + 2.5f * o.OffFixed) return;
        if (now - o.OffFixedAt > 30f) o.OffFixed = 0;
        o.OffFixed++; o.OffFixedAt = now;
        o.DueAt = Math.Min(o.DueAt, now);
        offRemadeSinceLog++;
        if (Settings.DebugLog.Value && offLogs++ < 40) Plugin.L.LogInfo($"Sanguine: the hole in body {o.Id}'s {o.Zone.name} stands {most * 100f:0.0} cm off his skin ({mean * 100f:0.0} on average, goes with '{o.Bone?.name}'): made anew as he lies now");
    }
    private void MeasureEdge(OpenWound o, float now)
    {
        var r = o.Rim;
        if (r == null || r.Measured || now < o.MadeAt + 0.8f || !Settings.DebugLog.Value) return;
        r.Measured = true;
        float most = OffHisSkin(r, out float mean);
        if (most < 0f || o.Made.Lowest > 0.008f || PressedThere(o)) return;    // (it lies in a dent pressed into his skin: that isn't known there)
        offMost = Math.Max(offMost, most);
        if (most > 0.02f && offLogs++ < 40) Plugin.L.LogInfo($"Sanguine: the edge of the hole in body {o.Id}'s {o.Zone.name} stands {most * 100f:0.0} cm off his skin at the worst place, {mean * 100f:0.0} on average");
    }
    // for a capture: every hole in that body
    private void WriteOpenInfo(System.Text.StringBuilder sb, RagdollBody b)
    {
        foreach (var o in opens)
        {
            if (o.Rim == null || o.Id != b.Id || o.Body != b.Pointer || o.Made == null) continue;
            float most = OffHisSkin(o.Rim, out float mean);
            string with = "";
            if (o.Rim.Others != null) foreach (var q in o.Rim.Others) with += $" '{(q.T != null ? q.T.name : "gone")}'{(q.Held ? "" : " (let go)")}";
            string what = o.Gash ? $"{(o.Kind == 2 ? "an axe's" : "a blade's")} gash ({o.Cuts.Count + o.Strokes.Count} lines, {(o.Rim.Mr != null && o.Rim.Mr.sharedMaterial == seamMat && seamMat != null ? "going on into his skin" : "ending in a line")})" : o.Kind == 6 ? (o.IsJaw ? "his jaw torn loose (the gap in his face)" : "a caved-in head") : "a hole";
            sb.AppendLine($"  {what} in its {o.Zone.name}: {o.Mean * 200f:0.0} cm wide, {o.Deep * 100f:0.0} deep of {o.Made.Thick * 100f:0.0}, the game's dent {o.Made.Deepest * 100f:0.0}, his skin sunk in {(o.Sink != null ? o.Sink.Deep * 100f : 0f):0.0} round it; made {Time.time - o.MadeAt:0.0} s ago after {o.Hits} wounds; its edge is at most {most * 100f:0.0} cm off his skin, {mean * 100f:0.0} on average; goes with '{o.Bone?.name}' and{with}; {(o.Into != null ? "being taken in by another" : o.Edge ? "goes on past what was looked at" : "whole")}");
        }
        // (88) the torn and cut ends on him too: which bone each goes with, and where it is
        foreach (var r in rims)
        {
            if (r.Id != b.Id || r.Body != b.Pointer || r.Wound && !r.Split) continue;
            sb.AppendLine("  " + RimSay(r));
        }
    }
    private string RimSay(TornRim r)
    {
        string what = r.BoneOut ? "a broken bone of ours out through his skin" : r.JawPiece ? (r.Bone != null && r.Bone.name == "CarlFlowPelt" ? "a piece of skin torn off him" : "his jaw torn loose (on a body of its own)") : r.Split ? "caved-in gore cut along his head's split" : r.Trunk > 0 ? $"his trunk's cut end ({(r.Trunk == 1 ? "chest" : "belly")})" : r.CutEnd ? "a blade's cut end" : r.Zone != null ? "a limb's torn end" : "his head's torn rim";
        try
        {
            if (r.Bone == null || r.Bone.WasCollected) return $"{what}: its bone is gone";
            Vector3 at = r.Bone.TransformPoint(r.At);
            string piece = "", near = "";
            if (r.Zone != null && !r.Zone.WasCollected)
            {
                float least = 9f; Rigidbody on = null;
                int k = 0;
                for (var q = r.Zone.Piece; q != null && k < 12; q = q.Next, k++) { var rb = q.Body; if (rb == null) continue; float d = ((Vector3)rb.worldCenterOfMass - at).magnitude; if (d < least) { least = d; on = rb; } }
                if (r.Zone.Body != null) { float d = ((Vector3)r.Zone.Body.worldCenterOfMass - at).magnitude; if (d < least) { least = d; on = r.Zone.Body; } }
                if (on != null) near = $", nearest piece '{on.name}' {least * 100f:0.0} cm away";
                piece = $" on {r.Zone.name}";
            }
            return $"{what}{piece}: goes with '{r.Bone.name}' ({(r.Bone.gameObject.activeInHierarchy ? "active" : "INACTIVE")}{(goneParts.Count > 0 && IsAway(r.Bone) ? ", PUT AWAY" : "")}), drawn {(r.Go != null && r.Go.activeSelf ? "yes" : "NO")}, {r.Triangles / 3} triangles, at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}){near}, made {Time.time - r.Born:0.0} s ago";
        }
        catch (Exception e) { return $"{what}: {e.Message}"; }
    }

    // the blood the game's wound there has gathered (FlowCore.Cavities.cs) stands in our hole, not in its dent
    private bool FillsWound(Hollow h)
    {
        foreach (var o in opens)
        {
            if (o.Rim == null || o.Id != h.BodyId || o.Rim.Bone == null) continue;
            if (((Vector3)o.Rim.Bone.TransformPoint(o.Rim.At) - h.Mouth).magnitude > o.Mean + 0.03f) continue;
            o.Rim.Blood = Math.Clamp(h.ShownFill / Math.Max(h.Cap, 1f), 0f, 1f);
            o.Rim.BloodAt = Time.time;
            return true;
        }
        return false;
    }

    // at most 8 on one body and 24 in all: the oldest closes (the game's hole stays)
    // (100: a bullet's small hole counts a third: an AK's magazine leaves ~20 of them)
    private void TooManyOpens(OpenWound but)
    {
        for (int go = 0; go < 3; go++)
        {
            float own = 0, all = 0;
            OpenWound old = null, oldOwn = null;
            foreach (var q in opens)
            {
                if (q.Rim == null || q == but || q.Ripped) continue;
                float c = q.Share > 0f ? q.Share : q.Bullet || q.HeadHole ? 0.34f : 1f;
                all += c;
                if (old == null || q.Rim.Born < old.Rim.Born) old = q;
                if (q.Id != but.Id) continue;
                own += c;
                if (oldOwn == null || q.Rim.Born < oldOwn.Rim.Born) oldOwn = q;
            }
            var drop = own >= 8 ? oldOwn : all >= 24 ? old : null;
            if (drop == null) return;
            rims.Remove(drop.Rim);
            DropRim(drop.Rim);
            DropSeen(drop);
            opens.Remove(drop);
        }
    }

    // the broken-off piece of that part that this bone is
    private static Rigidbody PieceWith(HitZone z, Transform t)
    {
        int k = 0;
        if (t != null) for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null && q.Body.transform.Pointer == t.Pointer) return q.Body;
        return null;
    }

    // That part was cut or broke in two since. Cut: it stays if it is all on the near piece (on the other it can't be
    // kept, its bone is new). Broken: the game splits a chest after two shotgun blasts, but he is still in one piece: it is
    // made anew and bends with both halves (it was dropped here: "the gore disappears after a moment", and the dent made
    // smaller for it was all one saw). Only where the halves really come apart it goes, or stays on the one that has most of it.
    private bool StaysOpen(TornRim r)
    {
        if (r.Of == null || r.Of.WasCollected || r.Zone.WasCollected || r.Zone.Body == null) return false;
        // (88: cut along his head's split already: stays while his head only hangs open)
        if (r.Copy) return r.Of.Id == r.Id && headStates.TryGetValue(r.Id, out var hs) && HingedOnly(hs);
        // (177: a broken head's: HeadHoleFate and CaveStands say what becomes of it. This look came first, found that the cut had put some of
        // its edge onto another piece and threw it away whole: "the head holes still go when the head breaks", "the previous cuts gore disappears")
        if (r.Zone.Region == BodyRegion.Head && headStates.TryGetValue(r.Id, out var hb) && (hb.Done > 0 || hb.Off)) return r.Of.Id == r.Id;
        var slices = HumanoidCut.Of(r.Of)?.Slices;
        int cuts = slices != null ? slices.Count : 0, pieces = 0, k = 0;
        for (var q = r.Zone.Piece; q != null && k < 12; q = q.Next, k++) pieces += q.Severed ? 100 : 1;
        if (r.Cuts < 0) { r.Cuts = cuts; r.Pieces = pieces; }
        if (cuts == r.Cuts && pieces == r.Pieces) return true;
        bool cut = cuts != r.Cuts;
        r.Cuts = cuts;
        r.Pieces = pieces;
        int off = 0, all = r.EdgeAt?.Count ?? 0;
        for (int i = 0; i < all; i++)
        {
            var w = r.EdgeW[i];
            Rigidbody on = null;
            if (w.x + w.y + w.z + w.w > 0.5f)
            {
                int most = w.x >= w.y && w.x >= w.z && w.x >= w.w ? 0 : w.y >= w.z && w.y >= w.w ? 1 : w.z >= w.w ? 2 : 3;
                if (r.Others != null && most < r.Others.Length) on = r.Others[most].Piece;
                if (on == null) continue;                    // (an arm, his neck: BendWound lets go of it)
            }
            else on = r.Zone.SegmentBodyAt(r.Bone.TransformPoint(r.EdgeAt[i] - r.Out * 0.01f));
            if (on != null && on.transform.Pointer != r.Bone.Pointer && (cut || HitZone.PieceOff(on) != OwnOff(r))) off++;
        }
        if (off < 3 || (!cut && off < 6))
        {
            if (!cut) r.Remake = true;
            return true;
        }
        if (Settings.DebugLog.Value && openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: the hole in body {r.Id}'s {r.Zone.name} is gone: he {(cut ? "was cut" : "came")} apart there ({off} of {all} places on its edge went with another piece)");
        return false;
    }
    private static bool OwnOff(TornRim r)
    {
        int k = 0;
        for (var q = r.Zone.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null && q.Body.transform.Pointer == r.Bone.Pointer) return q.Severed;
        return false;
    }

    // that arm or leg was torn off there: its torn ends stand where this was
    private void DropOpens(int id, int part)
    {
        for (int i = opens.Count - 1; i >= 0; i--)
        {
            var o = opens[i];
            if (o.Id != id || o.Part != part || o.Ripped) continue;      // (168: the tears round the joint until the torn ends show)
            if (o.Rim != null) { rims.Remove(o.Rim); DropRim(o.Rim); }
            DropSeen(o);
            opens.RemoveAt(i);
        }
    }

    private string OpenStatus()
    {
        int n = 0;
        foreach (var o in opens) if (o.Rim != null) n++;
        string s = opensBroken || pitMat == null ? "flesh can't tear open" : $"flesh torn open {opensSinceLog} (not, for want of a hole {opensNotSinceLog}; open now {n}, places wounded {opens.Count}, widest {openMost * 100f:0.0} cm, deepest {openDeepest * 100f:0.0} cm, with bones of a joint or a collarbone / hip bone in them {jointHolesSinceLog}, edges at most {offMost * 100f:0.0} cm off his skin, made anew for a changed dent {opensStaleSinceLog}, opened early as the game drew them deep {opensEarlySinceLog}, the game's insides left out in the frame of the hit {insidesEarlySinceLog},falls and pushes that tore nothing open {fallsQuietSinceLog}x (knocks with no blade {bumpsNotOpenedSinceLog}x), exit wounds under them flattened {exitsFlattenedSinceLog}, exit wounds of our own {exitsOpenedSinceLog}, guards over his sunk-in skin against the game's ribs {guardsMadeSinceLog} (sunk in at most {guardDeepest * 100f:0.0} cm), the game's dent held to them {dentsHeldSinceLog}x (drawn anew {dentUploadsSinceLog}x; not quite {dentsNotHeldSinceLog}x, at most {dentBesideMost * 1000f:0} mm beside one; wounds taken for put back and left alone {dentsLeftSinceLog}x, wounds put back by the game {dentsPutBackSinceLog}x, made small again {requietSinceLog}x), grown into each other {opensMetSinceLog}, {HeadHoleStatus()}, {BulletHoleStatus()}, {InsideStatus()}, {ThroughStatus()}, {GashStatus()}, skin peeled off in flaps {peelsSinceLog} (hanging off {peelsHangingSinceLog}, the longest flap {peelLongest * 100f:0.0} cm), {HangStatus()}, asking the game took at most {openAskMost:0.0} ms, {SunStatus()})";
        opensSinceLog = opensNotSinceLog = peelsSinceLog = peelsHangingSinceLog = jointHolesSinceLog = 0;
        peelLongest = 0f;
        dentsHeldSinceLog = dentsNotHeldSinceLog = dentsPutBackSinceLog = dentUploadsSinceLog = requietSinceLog = 0;
        dentBesideMost = 0f;
        openMost = openDeepest = offMost = 0f;
        opensStaleSinceLog = opensMetSinceLog = opensEarlySinceLog = insidesEarlySinceLog = exitsFlattenedSinceLog = fallsQuietSinceLog = bumpsNotOpenedSinceLog = exitsOpenedSinceLog = guardsMadeSinceLog = 0;
        guardDeepest = 0f;
        openAskMost = 0;
        return s;
    }
}
