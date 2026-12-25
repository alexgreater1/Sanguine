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
/// Heads torn open instead of cut (0.6.4; owner: the pieces looked like lego, too solid a cut, not fleshy). The game
/// can only cut flat. So the flat cut stays, but
///  - the part past it is put away (its bone shrunk to nothing, so all the game hangs on it goes too) and flies off
///    as pieces of scalp and skull of our own (a kind of flesh chunk);
///  - what stays gets a torn rim over its flat face: skin in flaps, meat, the broken edge of the skull (TornHead,
///    shader Hidden/CarlFlow/Torn), made from the game's own skin there on a thread of its own.
/// Found through the game's cut mesh, as the empty skull is (FlowCore.Organs.Hollows.cs: OpenSkull calls TearOpen).
/// </summary>
internal sealed partial class FlowCore
{
    // one break of a head
    private sealed class Tear
    {
        public RagdollBody B; public HitZone Head; public int Id;
        public HeadBreak Kind;
        public Vector3 P, N, Way;                            // the cut in the space of the head's own bone (N towards what goes); the hit's way in the world
        public float Hard, Seed, Until, Born;
        public bool Found, Vanished, Alive, Done;            // Found: in the game's mesh; Vanished: the part past it was put away; Done: all that will come of it has
        public Task<TornMade> Work;
        public readonly List<Rigidbody> Away = new();        // what goes once its rim is ready to take its place (never before: without one the head's back was just missing)
        public Vector3 AwayAt;                               // (where to: in the stump's bone)
        public Transform StumpBone;
        public Matrix4x4 ToWorld, Bind;                      // (of the bone that keeps the stump)
        public Vector3 RestMid;                              // the skull's middle in the cut mesh
        public Vector3 StumpP, StumpN;                       // the face it stands on, in its bone's space
        public Vector3 BreakP, BreakN;                       // where it is to look broken (the game's cut had to miss his trunk): in the head's bone's space
        public Vector3 OutP, OutN;                           // the middle of the opening and the way out of it, in the stump's bone's space
        public TornRim Old;                                  // a rim already there, broken off farther: this one takes its place
        public Color Skin;
        public bool Hinge;                                   // split in two: the half beyond stays (hanging on, FlowCore.Heads.Hinge.cs) and gets a rim of its own
        public bool Neck;                                    // all of it off down to his jaw: a torn neck (TornLimb) over the whole cut, not a skull's rim
        public bool Nudged;                                  // (143) the game asked to build its cut mesh anew: no face of the cut in it yet
        public int AwayEarly; public float AwayEarlyAt = -1f;  // (109) pieces of it put away while its face was still being looked for, and when
        public Transform GoBone; public Matrix4x4 GoBind; public Vector3 GoP, GoN;      // .. its bone, and its face in that bone's space
        public HashSet<IntPtr> Before;                       // (107) the pieces of his head before its cut: every one made by it goes (one cut can make two)
    }
    private sealed class TornMade { public TornHead Src, OtherSrc; public List<SkullHollow.Plane> Breaks, Gone, OtherGone; public TornHead.Part Rim, Other; public List<TornHead.Part> Shards; public double Ms; public float Seen, High; public int Covered; }
    private sealed class TornRim
    {
        public bool NoShade;          // (157: throws no shadow now, see GoreShadows)
        public Transform Bone; public GameObject Go; public Mesh Mesh; public MeshRenderer Mr;
        public IntPtr Body; public int Id;
        public TornHead.Part Part; public int Triangles;     // its shape (in the bone's space), and how much of it is left
        public List<Vector3> Tips; public Vector3 At, Out, Mid;  // (in the bone's space; At, Out: the cut it stands on)
        public Vector3 Was, V, S, Sv, Shown, Way;            // (Way: what spurts out of it goes there)
        public TornHead Src; public List<SkullHollow.Plane> Breaks, Gone;    // to break it farther (Retear)
        public bool Petals, Opening;
        public float Dim;                                    // (170) how much darker its flesh is (owner: "The ripping wounds appear too bright")
        public float High;                                   // how far it stands off the cut (Retear: never farther again)
        public bool Dropped;                                 // (DropRim: what hangs off it goes too)
        public float Soak, ShownSoak = -1f, LaidAt, SpotAt;  // how bloody it has become (0..1); (FlowCore.Torn.Touch.cs)
        public readonly Vector4[] Spots = new Vector4[12]; public int SpotCount;      // blood on it: where (in the bone's space), how big (m)
        public Vector3 Down;                                 // the way it runs
        public readonly Vector4[] Planes = new Vector4[3]; public int PlaneCount;     // what it lies on: normal, distance (world)
        public readonly Vector4[] Around = new Vector4[3];   // .. round where, how far (0 = everywhere)
        public long SmoothSig; public float SmoothAt;        // (SmoothWounds: his wounds when they were last looked at)
        public Vector3 LaidP; public bool Lies, Redo; public GameObject Bump;
        public RagdollBody Of; public Texture Film; public bool FilmAsked, MapSet, Mapped;
        public Vector3 RestMid; public Matrix4x4 Bind;
        public float Seed, Born, DripAt, PulseAt; public int Pulses;
        public float CharTo = 1f, SearK, Acid, ShownAcid, Ice;    // (172) how black it gets (the cauterizer: not all), how far the iron has got; acid at work in it (0..1); frozen
        public bool Seared; public float Char, ShownChar;    // (152) burnt by molten metal: no blood from it, black crust (FlowCore.Sear.cs)
        public bool Known;
        public Color Skin; public float ColorAt;
        public SphereCollider Ball; public int Cuts = -1; public float CutsAt; public bool Wound;      // (Wound: flesh torn open, FlowCore.Open.cs; Zone is then the part it is on)
        public GameObject PitGo; public Mesh PitMesh; public MeshRenderer PitMr;      // the hole itself (Wound)
        public GameObject GuardGo; public Mesh GuardMesh; public MeshRenderer GuardMr;      // .. over his skin sunk in round it (87: CarlFlowPitGuard)
        public TornHead.Part PitPart, GuardPart;             // (88) their shapes, to cut them
        public bool Split;                                   // (88) a caved-in head's gore cut along the split of his head (FlowCore.Heads.Cave.cs): kept, never made anew
        public bool Copy;                                    // (177) .. the other half's copy of it (CaveHalf)
        public TornRim KeptBy; public int KeptBreaks;        // (177) .. by which rim, broken off how often
        public bool Kept;                                    // (130) a shot's hole in his head kept below the game's cut as his head broke open (FlowCore.Heads.Holes.cs): never made anew
        public Vector4 Thru0, Thru1, Thru2;                  // .. shot right through it: the game's tunnel (CarlFlowPit's _TornThru0-2)
        public OtherBone[] Others; public bool Bends;        // .. bends with these bones too, up to four (BendWound)
        public SkinSleeve Back;                              // (177) his own skin under the game's behind a cut end (FlowCore.Limbs.Back.cs)
        public bool NeckEnd;                                 // (105) his head shot off down to his jaw: a torn neck over the whole cut; the game's faces on its bone go (NeckBones)
        public bool Caved;                                   // a caved-in head's (FlowCore.Heads.Cave.cs): its skin bruised, bloody round the splits (CarlFlowTorn: _TornDown.w = 3)
        public bool Clean;                                   // .. a blade's gash (FleshOpen.Gash.cs; Caved too): hardly bruised, blood close round it (_TornDown.w = 3.6)
        public bool Sawn;                                    // (168) .. a saw's among them: scraped raw, blood wide round it (_TornDown.w = 3.4)
        public Vector3? HeldAt; public PeelStrip HeldBy;     // (168) a flap of skin held by the surgeon's jaws or the player's hand: where that was when it was made (171: its bone's space, he moves too); it goes with them
        public bool Gash;                                    // .. any gash (an axe's: 3.3): blood only along the lips, nothing out at the sheet's edge
        public bool CutEnd;                                  // a limb's end cut off by a blade (FlowCore.Limbs.Clean.cs; _TornDown.w = 1.2): fat ring, little blood
        public bool Exit;                                    // where a round went out of him (87, FleshOpen.Why 7; _TornDown.w = 2.2): blood only along its turned-out lips, his own skin round it
        public int Trunk; public Vector4 Sec0, Sec1, Sec2, Sec3;      // (87) his trunk cut in two (1 chest, 2 belly): his insides on the cut face (CarlFlowTorn _TornSec0-3)
        public Vector4[] Org;                                // .. heart, liver, stomach, kidneys in that frame (_TornOrg0-4; w 0 = not known)
        public List<Vector3> EdgeAt, FloorAt; public List<Vector4> EdgeW; public int Pieces = -1; public bool Measured, Remake; public float Blood, BloodAt, ShownBlood, Deep, Wide;      // .. how full of blood it is (0..1); how deep and how wide the hole is (m; wide: from its middle)
        public HitZone Zone;                                 // a limb's torn end, not a head's (FlowCore.Limbs.cs)
        public bool BoneOut;                                 // (151) a broken bone standing out of him (FlowCore.Bones.cs): it says itself how long it stays
        public bool JawPiece;                                // (91) his jaw torn loose, on a body of its own (FlowCore.Jaw.cs): none of his head's own work
        public bool JawGap;                                  // (94) the sheet over the gap in his face where his jaw was (_TornDown.w 3.05)
        public float Heat;                                   // (104) burnt skin still hot (0..1): embers in its char (_TornHeat)
        public bool Burn;                                    // (101) burnt skin over a burnt part (FlowCore.Burns.cs, FleshOpen.Burn.cs; Caved, Gash and Clean too): blisters, skin come off, splits (_TornDown.w 3.9)
        public bool Crush;                                   // (113) .. crushed skin over a part a machine pressed flat (FlowCore.Crushed.cs; Burn too): _TornDown.w 4.4
        public float[] BindRows; public float BodySeed;      // (109) burnt skin: its bone's space -> his skin's bind space (3 rows of 4), and his own seed (_TornBX/BY/BZ, _TornS.x)
        public float Sun = 1f, SunWant = 1f, SunShown = -1f, SunAt;     // (96) how much of the sun reaches it (Wound: FlowCore.Sun.cs, _CFSunVis)
        public RimLamps Lamps;                               // (187) drawn once, with these lamps (FlowCore.Lamps.Rims.cs); null: once more for each lamp
        public LampLit Lit, LitTo; public float LitAt;       // (176) the lamps' light in its hole (its inside is drawn without a pass a lamp)
        public float PitSoak;                                // (166) how far blood has welled up in a surgeon's cut (only its inside)
    public float Heave, ShownHeave;                      // (96) the blood in it pushed up (+) or drawn in (-) by his breath (a sucking chest wound, FlowCore.Sucking.cs)
        public int ProbeSlot = -1, ProbeSince, ProbeN; public float ProbeSun = 1f, ProbeAt;     // (98) Unity's own shadow on his skin round it (FlowCore.SunProbe.cs)
        public Vector3[] PressTips; public float PressAt, PressSig = -1f; public PressWarp Warp; public float[] PressedAs;    // (114) a machine pressed him flat: its shape before that, and how it was last pressed (FlowCore.Pressed.cs)
        public HangSwing Hang;                                 // (158) skin hanging off it on its way to how it lies now (FlowCore.Hanging.cs)
        public TornHead.Part ShotOf; public int ShotN; public Vector3 ShotLo, ShotHi;      // (125) its box for shots at it (FlowCore.Heads.Shot.cs)
    }
    // a bone a wound goes with besides its own: how its way is worked out, what it was when last given to the shader
    private sealed class OtherBone { public Transform T; public Matrix4x4 Bind; public Vector3 Seam; public bool Joined, Held; public Rigidbody Piece; public Vector4 A = new(1f, 0f, 0f, 0f), B = new(0f, 1f, 0f, 0f), C = new(0f, 0f, 1f, 0f); }
    private sealed class Gone { public Rigidbody Rb; public Transform To; public Vector3 At; public RagdollBody B; public long Sig; public int Looks; }

    // the game's 4x4 as plain floats (its own maths is a native call each)
    private readonly struct Pose3
    {
        private readonly float a, b, c, d, e, f, g, h, i, j, k, l;
        public Pose3(Matrix4x4 m) { a = m.m00; b = m.m01; c = m.m02; d = m.m03; e = m.m10; f = m.m11; g = m.m12; h = m.m13; i = m.m20; j = m.m21; k = m.m22; l = m.m23; }
        public Vector3 Point(Vector3 p) => new(a * p.x + b * p.y + c * p.z + d, e * p.x + f * p.y + g * p.z + h, i * p.x + j * p.y + k * p.z + l);
        public Vector3 Way(Vector3 p) => new(a * p.x + b * p.y + c * p.z, e * p.x + f * p.y + g * p.z, i * p.x + j * p.y + k * p.z);
        public float[] Rows() => new[] { a, b, c, d, e, f, g, h, i, j, k, l };
    }

    private Material tornMat;
    private readonly List<Tear> tears = new();
    private readonly List<TornRim> rims = new();
    private readonly List<Gone> goneParts = new();
    private MaterialPropertyBlock tornBlock;
    private bool tornBroken;
    private int necksSinceLog, neckDroppedSinceLog;
    private int tornLogs, tornErrors, tornSinceLog, tornLostSinceLog, shardsSinceLog;

    private void TornFail(Exception e)
    {
        if (++tornErrors < 4) { Plugin.L.LogWarning($"Sanguine: torn heads: {(tornErrors == 1 ? e.ToString() : e.Message)}"); return; }
        tornBroken = true;
        Plugin.L.LogWarning("Sanguine: broken heads keep the game's flat cuts (tearing them failed)");
    }

    // a head was just cut (p, n in the world, n towards the part that goes): it is to look torn
    // (bp, bn: where it is to look broken)
    private Tear TearLater(HeadJob j, Vector3 p, Vector3 n, Vector3 bp, Vector3 bn, float now)
    {
        if (tornMat == null || hollowMat == null || tornBroken || hollowsBroken || j.Head.Body == null) return null;
        var t = j.Head.Body.transform;
        var r = new Tear
        {
            B = j.B, Head = j.Head, Id = j.Id, Kind = j.Kind, Hard = j.Hard, Way = j.Dir, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + 1.5f, Alive = j.Alive,
            P = t.InverseTransformPoint(p), N = Unit(t.InverseTransformDirection(n)), BreakP = t.InverseTransformPoint(bp), BreakN = Unit(t.InverseTransformDirection(bn))
        };
        tears.Add(r);
        return r;
    }
    // His head is open already, and what still stands of it is our own: that breaks off farther, where it was hit now.
    private Tear Retear(HeadJob j, Vector3 bp, Vector3 bn, float now)
    {
        TornRim r = null;
        foreach (var q in rims) if (q.Id == j.Id && q.Body == j.B.Pointer && q.Src != null && (q.Petals || q.Breaks != null) && q.Bone != null && q.Go != null && !IsAway(q.Bone)) r = q;
        if (r == null || tornBroken) return null;
        var world = r.Bone.localToWorldMatrix * r.Bind;
        var back = world.inverse;
        var add = new SkullHollow.Plane { P = back.MultiplyPoint3x4(bp), N = Unit(back.MultiplyVector(bn)) };
        var to = new Pose3(r.Bind);
        var t = new Tear
        {
            B = j.B, Head = j.Head, Id = j.Id, Kind = j.Kind, Hard = j.Hard, Way = j.Dir, Seed = 0.05f + 0.9f * Rand(), Born = now, Until = now + 1.5f, Alive = j.Alive, Found = true, Vanished = true, Old = r,
            StumpBone = r.Bone, Bind = r.Bind, ToWorld = world, RestMid = r.RestMid, StumpP = r.At, StumpN = r.Out, Skin = r.Skin, OutP = to.Point(add.P), OutN = Unit(to.Way(add.N))
        };
        var src = r.Src;
        var gone = r.Gone;
        var breaks = new List<SkullHollow.Plane>();
        if (r.Breaks != null) breaks.AddRange(r.Breaks);
        float seed = t.Seed;
        // (never more of it than stood before: each break lower than the last, and petals folded out are blown off, not stood up
        // again. A rim of the old height made anew, its petals as a wall all round, was more gore than before: owner, 87)
        float high = r.Petals ? 0.020f : Math.Min(0.036f, (r.High > 0.005f ? r.High : 0.048f) * 0.82f);
        int shards = r.Petals ? 5 : Math.Max(2, 6 - 2 * breaks.Count);
        t.Work = Task.Run(() =>
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            breaks.Add(src.Fit(add));
            var made = new TornMade { Src = src, Gone = gone, Breaks = breaks, Seen = src.Seen, High = high, Rim = src.Rim(high, 1.5f, seed, gone, breaks), Shards = src.Shards(shards, seed) };
            Into(made.Rim, to);
            made.Ms = w.Elapsed.TotalMilliseconds;
            return made;
        });
        tears.Add(t);
        return t;
    }

    private bool StillStands(int id) { foreach (var q in rims) if (q.Id == id && q.Src != null && (q.Petals || q.Breaks != null && q.Breaks.Count < 4)) return true; return false; }

    private bool TearWaits(int id) { foreach (var t in tears) if (t.Id == id && !t.Found) return true; return false; }

    // the game's cut mesh was just read (OpenSkull): the faces of breaks waiting for it
    private void TearOpen(RagdollBody b, HitZone head, CutBody cb, SkinnedMeshRenderer smr, Mesh mesh, Vector3[] verts, Vector3[] norms,
                          BoneW[] weights, List<CutFace> faces, Il2CppReferenceArray<Transform> bones, Il2CppStructArray<Matrix4x4> binds, int headBone, List<int> skinParts, SkullHollow.Egg egg)
    {
        int id = b.Id;
        foreach (var t in tears)
        {
            if (t.Id != id || t.Found || t.B.Pointer != b.Pointer) continue;
            var back = binds[headBone].inverse;
            Vector3 P = back.MultiplyPoint3x4(t.P), N = Unit(back.MultiplyVector(t.N));
            CutFace stay = null, go = null;
            float near = 9f;
            foreach (var f in faces)
            {
                if (f.Area * 0.5f < 2e-3f || f.Bone < 0 || f.Bone >= bones.Length || bones[f.Bone] == null) continue;
                float off = MathF.Abs(Dot(f.Sum / f.Area - P, N)), same = Dot(Unit(f.N), N);
                near = Math.Min(near, off);
                if (off > 0.02f) continue;
                if (same > 0.93f && (stay == null || f.Area > stay.Area)) stay = f;
                if (same < -0.93f && (go == null || f.Area > go.Area)) go = f;
            }
            // (151) none where the cut was thought to be: the two faces that lie on one another and face apart, one of them on a piece this cut made
            if (stay == null && t.Before != null)
            {
                float best = 0f;
                int k = 0;
                for (var q = head.Piece; q != null && k < 16; q = q.Next, k++)
                {
                    if (q.Body == null || q.Body.WasCollected || t.Before.Contains(q.Body.Pointer)) continue;
                    int nb = cb.BoneOf(q.Body);
                    if (nb < 0) continue;
                    foreach (var f in faces)
                    {
                        if (f.Bone != nb || f.Area * 0.5f < 2e-3f) continue;
                        Vector3 fm = f.Sum / f.Area, fn = Unit(f.N);
                        if (MathF.Abs(Dot(fn, N)) < 0.5f) continue;
                        foreach (var g in faces)
                        {
                            if (g.Bone == nb || g.Bone < 0 || g.Bone >= bones.Length || bones[g.Bone] == null || g.Area * 0.5f < 2e-3f || Dot(Unit(g.N), fn) > -0.93f) continue;
                            var d = g.Sum / g.Area - fm;
                            float a = Math.Min(f.Area, g.Area);
                            if (a <= best || MathF.Abs(Dot(d, fn)) > 0.02f || d.magnitude > 0.05f) continue;
                            best = a;
                            bool on = Dot(fn, N) > 0f;      // (N: towards what goes)
                            stay = on ? f : g; go = on ? g : f;
                        }
                    }
                }
                if (stay != null) { P = stay.Sum / stay.Area; N = Unit(stay.N); facesPairedSinceLog++; }
            }
            // (155) the game draws no face of that cut at all: ours from his head's own skin, cut across at our plane. Given up before, the game's flat
            // cut stood there with what was left of older rims round it (a playtester's picture of a head "fully destroyed")
            bool ofOurs = false;
            if (stay == null && !t.Hinge && now0() - t.Born > (t.Neck ? 0.6f : 1.0f) && headSkin != null)
            {
                int sb = StumpAmong(t, head, cb, bones, binds, P, N);
                if (sb >= 0)
                {
                    stay = new CutFace { Bone = sb, Area = 1e-3f, N = N * 1e-3f, Sum = P * 1e-3f };
                    ofOurs = true;
                    headFacesOfOurs++;
                    // (no face of the game's: no hole into his skull in it either. Torn meat over all of the cut, as at his neck)
                    t.Neck = true;
                    t.Kind = HeadBreak.Burst;
                }
            }
            if (stay == null) continue;                      // (not in the game's mesh yet)
            t.Found = true;
            t.StumpBone = bones[stay.Bone];
            t.Bind = binds[stay.Bone];
            t.RestMid = egg.C;
            t.ToWorld = bones[stay.Bone].localToWorldMatrix * t.Bind;
            t.Skin = SkinColor(b);

            // the part past it goes, if it is one of its own (never the head's own bone: much else hangs on that)
            string gone = "";
            t.AwayAt = t.StumpBone.InverseTransformPoint(t.ToWorld.MultiplyPoint3x4(P - N * 0.03f));
            Vector3 wp = t.ToWorld.MultiplyPoint3x4(P), wn = Unit(t.ToWorld.MultiplyVector(N));
            {
                int k = 0;
                for (var q = head.Piece; q != null && k < 12 && !t.Hinge; q = q.Next, k++)
                {
                    var rb = q.Body;
                    if (rb == null || IsAway(rb.transform)) continue;
                    int bone = cb.BoneOf(rb);
                    if (bone == stay.Bone || bone == headBone) continue;
                    // (107: every piece its cut made goes, wherever it flew: a burst made two cuts and one piece, out of the face's reach, lay on
                    // the floor with the game's own gore on it, capture 20261218-194750)
                    bool made = t.Before != null && !t.Before.Contains(rb.Pointer);
                    if (made) { }
                    else if (go != null && go.Bone != stay.Bone && go.Bone != headBone) { if (bone != go.Bone) continue; }
                    else
                    {
                        // (its side of the cut isn't in the mesh: by where it is)
                        var from = (Vector3)rb.worldCenterOfMass - wp;
                        if (!IsFiniteV(from) || Dot(from, wn) < 0f || from.magnitude > 0.2f) continue;
                    }
                    t.Away.Add(rb);
                    gone += $"'{rb.name}' ";
                }
            }

            // (110) shot off down to his jaw: the game keeps the bigger piece, his skull, on 'Head' (still on its joint at his neck) and makes
            // the slice by his jaw the loose one. Our torn neck went onto that slice and was thrown off with it, and his skull stayed, the game's
            // gore on it (capture 20261219-003459: 'Head past the cut' on the floor 2 m off; owner, "the head piece shows still, along with base
            // gore"). The slice is held on his neck by a joint of ours and the skull goes instead
            if (t.Neck && stay.Bone != headBone && head.Body != null && !head.Body.WasCollected && !IsAway(head.Body.transform))
            {
                Rigidbody slice = null;
                int k = 0;
                for (var q = head.Piece; q != null && k < 16; q = q.Next, k++)
                    if (q.Body != null && !q.Body.WasCollected && cb.BoneOf(q.Body) == stay.Bone) { slice = q.Body; break; }
                string why = slice == null ? "its piece not found" : HoldSlice(b, head, slice);
                if (why == null) { t.Away.Add(head.Body); gone += $"'{head.Body.name}' (his skull: the game kept it on his neck; the slice by his jaw, '{slice.name}', held there instead) "; }
                else gone += $"(his skull stays: the game kept it on his neck, and the slice by his jaw couldn't be held there: {why}) ";
            }

            // the whole head's skin, as it was: in this mesh all its pieces still lie together
            var mine = new HashSet<int> { headBone, stay.Bone };
            if (go != null) mine.Add(go.Bone);
            {
                int k = 0;
                for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) if (q.Body != null) mine.Add(cb.BoneOf(q.Body));
            }
            var tri = new List<Vector3>();
            var nor = new List<Vector3>();
            var maps = headSkin != null ? headSkinUv : null;
            // (the game's cut mesh holds only the part of it that was cut: the rest from how his head was before)
            int known = 0;
            if (headSkin != null)
            {
                var at = new Pose3(back);
                for (int i = 0; i < headSkin.Count; i++) { tri.Add(at.Point(headSkin[i])); nor.Add(Unit(at.Way(headSkinN[i]))); }
                known = tri.Count / 3;
            }
            foreach (int s in skinParts)
            {
                var ix = ReadTris(mesh, s);
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    int ia = ix[i], ib = ix[i + 1], ic = ix[i + 2];
                    if (!mine.Contains(weights[ia].I0) && !mine.Contains(weights[ib].I0) && !mine.Contains(weights[ic].I0)) continue;
                    Vector3 p0 = verts[ia], p1 = verts[ib], p2 = verts[ic];
                    if (((p0 + p1 + p2) / 3f - egg.C).sqrMagnitude > 0.26f * 0.26f) continue;
                    tri.Add(p0); tri.Add(p1); tri.Add(p2);
                    nor.Add(norms[ia]); nor.Add(norms[ib]); nor.Add(norms[ic]);
                }
            }
            var cutS = new SkullHollow.Plane { P = stay.Sum / stay.Area, N = Unit(stay.N) };
            List<SkullHollow.Plane> Others(CutFace f)
            {
                var l = new List<SkullHollow.Plane>();
                foreach (var q in faces)
                    if (q != f && q.Bone == f.Bone && q.Area * 0.5f >= 4e-4f && MathF.Abs(Dot(Unit(q.N), Unit(f.N))) < 0.9f) l.Add(new SkullHollow.Plane { P = q.Sum / q.Area, N = Unit(q.N) });
                return l;
            }
            var oS = Others(stay);
            // (156) his neck: the other cuts that bound what stays, each with its face; and those only our older rims know of (the game draws no face of them)
            var neckPlanes = new List<SkullHollow.Plane> { cutS };
            var neckFaces = new List<List<Vector3>> { stay.T };
            int neckGuessed = 0;
            if (t.Neck)
            {
                foreach (var q in faces)
                    if (q != stay && q.Bone == stay.Bone && q.Area * 0.5f >= 4e-4f && MathF.Abs(Dot(Unit(q.N), cutS.N)) < 0.9f && neckPlanes.Count < 6) { neckPlanes.Add(new SkullHollow.Plane { P = q.Sum / q.Area, N = Unit(q.N) }); neckFaces.Add(q.T); }
                foreach (var r in rims)
                {
                    if (r.Id != id || r.Body != b.Pointer || r.Zone != null || r.Wound || r.JawPiece || r.NeckEnd || r.Bone == null || r.Bone.WasCollected || r.Bone.Pointer != t.StumpBone.Pointer || neckPlanes.Count >= 6) continue;
                    var inv = r.Bind.inverse;
                    var q = new SkullHollow.Plane { P = inv.MultiplyPoint3x4(r.At), N = Unit(inv.MultiplyVector(r.Out)) };
                    if (!IsFiniteV(q.P) || MathF.Abs(Dot(q.N, cutS.N)) >= 0.9f || neckPlanes.Exists(k => Dot(k.N, q.N) > 0.9f && MathF.Abs(Dot(k.P - q.P, k.N)) < 0.02f)) continue;
                    neckPlanes.Add(q); neckFaces.Add(null);
                    oS.Add(q);
                    neckGuessed++;
                }
            }
            var bindS = new Pose3(binds[stay.Bone]);
            t.StumpP = bindS.Point(cutS.P);
            t.StumpN = Unit(bindS.Way(cutS.N));
            // (split in two: both halves torn, each over its own flat face: 81's 1.9 cm looked cut clean (owner: "it should be a
            // ragged rip"))
            float seed = t.Seed, high = t.Hinge ? 0.036f * Math.Clamp(0.85f + 0.15f * t.Hard, 0.85f, 1.1f) : (t.Kind == HeadBreak.Burst ? 0.058f : 0.048f) * Math.Clamp(0.8f + 0.2f * t.Hard, 0.8f, 1.15f);
            bool other = t.Hinge && go != null && go.Bone != stay.Bone && go.Bone >= 0 && go.Bone < bones.Length && go.Bone < binds.Length && bones[go.Bone] != null && go.Area * 0.5f >= 2e-3f;
            var cutG = other ? new SkullHollow.Plane { P = go.Sum / go.Area, N = Unit(go.N) } : default;
            var oG = other ? Others(go) : null;
            var bindG = other ? new Pose3(binds[go.Bone]) : default;
            var faceG = other ? go.T : null;
            if (other)
            {
                t.GoBone = bones[go.Bone];
                t.GoBind = binds[go.Bone];
                t.GoP = bindG.Point(cutG.P);
                t.GoN = Unit(bindG.Way(cutG.N));
            }
            int many = t.Away.Count > 0 && t.Kind != HeadBreak.Split ? (t.Kind == HeadBreak.Burst ? 14 : 11) : 0;
            var face = stay.T;
            // where it is to look broken: the flat cut itself, if that lies there
            var at2 = new SkullHollow.Plane { P = back.MultiplyPoint3x4(t.BreakP), N = Unit(back.MultiplyVector(t.BreakN)) };
            int petals = t.Kind == HeadBreak.Split ? 5 + (int)(seed * 997f) % 2 : 0;
            bool neck = t.Neck;
            // (96: never on a head split in two: its other half is still there, hanging open, and what was carried on from the game's
            // cut up to the blow's plane stood where that half had been: big flat plates of skull round the half that stays, owner:
            // "splitting heads showing odd shapes". Without breaks a later shot can't break it "farther" either (Retear))
            bool beside = petals == 0 && !neck && !t.Hinge && !(Dot(at2.N, cutS.N) > 0.975f && MathF.Abs(Dot(at2.P - cutS.P, cutS.N)) < 0.012f);
            // (a neck: his head's skin as it was, with its place on the skin map, else what the cut mesh has)
            List<Vector3> neckTri = tri, neckNor = nor;
            List<Vector2> neckUv = null;
            if (neck && known > 0 && maps != null && maps.Count == known * 3)
            {
                neckTri = tri.GetRange(0, known * 3);
                neckNor = nor.GetRange(0, known * 3);
                neckUv = maps;
            }
            t.OutP = t.StumpP;
            t.OutN = t.StumpN;
            if (beside)
            {
                t.OutP = bindS.Point(egg.C - at2.N * Dot(egg.C - at2.P, at2.N));
                t.OutN = Unit(bindS.Way(at2.N));
            }
            t.Work = Task.Run(() =>
            {
                var w = System.Diagnostics.Stopwatch.StartNew();
                var made = new TornMade();
                if (ofOurs && !Section(tri, cutS.P, cutS.N, face)) { made.Ms = w.Elapsed.TotalMilliseconds; return made; }
                if (neck)
                {
                    // (a skull's rim at his jaw stood as a collar of skin round the game's flat cut, owner: "the base game gore
                    // appears and there's still a part of floating skin": torn like an arm's end instead, meat over all of it,
                    // low flaps, the backbone's stub)
                    // (156: and over every other cut that bounds it)
                    for (int k = neckPlanes.Count - 1; k > 0; k--)
                    {
                        if (neckFaces[k] != null) continue;
                        var own = new List<Vector3>();
                        if (Section(tri, neckPlanes[k].P, neckPlanes[k].N, own)) neckFaces[k] = own; else { neckPlanes.RemoveAt(k); neckFaces.RemoveAt(k); }
                    }
                    var rim = TornLimb.OverAll(neckTri, neckNor, neckUv, neckPlanes, neckFaces, seed, out made.Seen, out made.Covered);
                    if (rim != null)
                    {
                        made.Gone = oS;
                        made.Rim = rim;
                        Into(made.Rim, bindS);
                        made.Shards = new TornHead(tri, nor, cutS.P, cutS.N, egg, face, maps) is { Ok: true } hs ? hs.Shards(many, seed) : null;
                    }
                    made.Ms = w.Elapsed.TotalMilliseconds;
                    return made;
                }
                var h = new TornHead(tri, nor, cutS.P, cutS.N, egg, face, maps);
                made.Seen = h.Seen;
                if (h.Ok)
                {
                    made.Src = h;
                    made.Gone = oS;
                    if (beside) made.Breaks = new List<SkullHollow.Plane> { h.Fit(at2) };
                    made.High = beside ? high * 0.8f : high;
                    made.Rim = h.Rim(made.High, 1.5f, seed, oS, made.Breaks, petals);
                    Into(made.Rim, bindS);
                    if (many > 0) made.Shards = h.Shards(many, seed);
                }
                if (other)
                {
                    // (the same skin, from the other side of the cut: what stood on this side is what that half misses)
                    var g = new TornHead(tri, nor, cutG.P, cutG.N, egg, faceG, maps);
                    if (g.Ok)
                    {
                        made.OtherSrc = g;
                        made.OtherGone = oG;
                        made.Other = g.Rim(high, 1.5f, seed * 0.61f + 0.29f, oG, null, 0);
                        Into(made.Other, bindG);
                    }
                }
                made.Ms = w.Elapsed.TotalMilliseconds;
                return made;
            });
            if (Settings.DebugLog.Value && tornLogs++ < 80)
                Plugin.L.LogInfo($"Sanguine: body {id}'s head torn open {(now0() - t.Born) * 1000f:0} ms after the cut: stays on '{t.StumpBone.name}' ({(ofOurs ? "the game drew no face of it: ours, made from his skin" : $"{stay.Area * 5000f:0} cm2")}), {(gone.Length > 0 ? "goes: " + gone : "nothing of it goes ")}({known} triangles of his head's skin known{(headSkin == null ? " (" + headSkinSay + ")" : "")} + {tri.Count / 3 - known} in the cut mesh, {oS.Count} other cuts, skin colour {t.Skin.r:0.00} {t.Skin.g:0.00} {t.Skin.b:0.00}, the cut {near * 100f:0.0} cm from where it was made)");
        }
        static float now0() => Time.time;
    }
    private int headFacesOfOurs, neckCutsCovered;
    // the piece of his head that stays on his neck: the one nearest his neck's joint, else the farthest back behind the cut
    private int StumpAmong(Tear t, HitZone head, CutBody cb, Il2CppReferenceArray<Transform> bones, Il2CppStructArray<Matrix4x4> binds, Vector3 P, Vector3 N)
    {
        Vector3 neckAt = default;
        bool known = false;
        try { var hj = head.Joint; if (hj != null && !hj.WasCollected && hj.connectedBody != null) { neckAt = (Vector3)hj.connectedBody.transform.TransformPoint(hj.connectedAnchor); known = true; } } catch { }
        int best = -1;
        float least = float.MaxValue;
        void Try(Rigidbody rb)
        {
            if (rb == null || rb.WasCollected || IsAway(rb.transform)) return;
            int i = cb.BoneOf(rb);
            if (i < 0 || i >= bones.Length || i >= binds.Length || bones[i] == null) return;
            Vector3 c = rb.worldCenterOfMass;
            float d;
            if (known) d = (c - neckAt).magnitude;
            else { var w = bones[i].localToWorldMatrix * binds[i]; d = Dot(c - (Vector3)w.MultiplyPoint3x4(P), Unit(w.MultiplyVector(N))); }
            if (d < least) { least = d; best = i; }
        }
        Try(head.Body);
        int k = 0;
        for (var q = head.Piece; q != null && k < 16; q = q.Next, k++) Try(q.Body);
        return best;
    }

    private static void Into(TornHead.Part m, Pose3 to)
    {
        for (int i = 0; i < m.P.Count; i++) { m.P[i] = to.Point(m.P[i]); m.N[i] = Unit(to.Way(m.N[i])); m.Shut[i] = to.Way(m.Shut[i]); }
        for (int i = 0; i < m.Tips.Count; i++) m.Tips[i] = to.Point(m.Tips[i]);
    }

    private static MaterialPropertyBlock skinRead;
    // he goes pale as he bleeds out (CARL Blood Colors): our skin with him, else a line showed where his own begins
    private void FollowSkin(TornRim r, float now)
    {
        if (now < r.ColorAt && now > r.ColorAt - 1f) return;
        r.ColorAt = now + 0.2f;
        if (r.Of == null || r.Of.WasCollected) return;
        var c = SkinColor(r.Of);
        if (MathF.Abs(c.r - r.Skin.r) + MathF.Abs(c.g - r.Skin.g) + MathF.Abs(c.b - r.Skin.b) < 0.004f) return;
        r.Skin = c;
        r.Redo = true;
        skinsFollowed++;
        foreach (var q in chunks) if (q.Kind == 4 && q.Body == r.Body && q.Mr != null) { q.Skin = c; ChunkLook(q, false); }
    }
    private int skinsFollowed;

    // the skin's colour, as the game (or CARL Blood Colors' paleness) has it now
    private static Color SkinColor(RagdollBody b)
    {
        var c = new Color(0.84f, 0.74f, 0.64f, 1f);
        try
        {
            var r = b.Skin;
            var m = r != null ? r.sharedMaterial : null;
            int id = Id("_Color");
            if (m != null && m.HasProperty(id)) c = m.GetColor(id);
            if (r != null)
            {
                var q = skinRead ??= new MaterialPropertyBlock();
                r.GetPropertyBlock(q, 0);
                if (q.isEmpty) r.GetPropertyBlock(q);
                if (q.HasColor(id)) c = q.GetColor(id);
            }
        }
        catch (Exception e) { if (self.tornErrors++ == 0) Plugin.L.LogInfo($"Sanguine: the skin's colour can't be read: {e.Message}"); }
        // (pale as he bleeds out is the only change there is: lighter and greyer. Once his head or a limb was cut the game draws
        // him with another mesh, and what was read off that was near black: loose skin then showed as grey metal with blood on it,
        // owner: "skin that comes off of him appears black/grey")
        IntPtr key = IntPtr.Zero;
        try { key = b.Pointer; } catch { }
        float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
        Color was = new Color(0.84f, 0.74f, 0.64f, 1f);
        bool known = key != IntPtr.Zero && skinKnown.TryGetValue(key, out was);
        if (!known) was = new Color(0.84f, 0.74f, 0.64f, 1f);
        float wasLum = was.r * 0.3f + was.g * 0.59f + was.b * 0.11f;
        bool likely = lum >= 0.30f && c.r >= c.b - 0.03f && c.r >= c.g - 0.03f && (!known || lum >= wasLum * 0.85f);
        if (!likely)
        {
            if (Settings.DebugLog.Value && skinRejects++ < 8) Plugin.L.LogInfo($"Sanguine: body {(b != null ? b.Id : -1)}'s skin read as {c.r:0.00} {c.g:0.00} {c.b:0.00}: not his skin, kept {was.r:0.00} {was.g:0.00} {was.b:0.00}");
            return was;
        }
        if (key != IntPtr.Zero) skinKnown[key] = c;
        return c;
    }
    private static readonly Dictionary<IntPtr, Color> skinKnown = new();
    private static int skinRejects;

    // shrunk to a speck and carried along inside what stays: whatever still bleeds or hangs on it does so there
    // (not to nothing: the game measures wounds on its skin, and on triangles without any size that gave it numbers that
    // are none; it then failed in every frame, and all that runs after it, this mod too, stood still: pieces hung in the air)
    private void PutPieceAway(Rigidbody rb, Transform to, Vector3 at, RagdollBody b)
    {
        LetGoOf(b, rb);                                      // (152: what it hung on, or hung on it, isn't drawn along to where it goes)
        rb.detectCollisions = false;
        rb.useGravity = false;                               // (not kinematic: should the game still have it on a joint, it would hold the head fast)
        rb.mass = 0.002f;
        rb.transform.localScale = new UnityEngine.Vector3(0.02f, 0.02f, 0.02f);
        rb.gameObject.layer = 2;                             // (no ray hits it)
        rb.transform.position = to.TransformPoint(at);
        goneParts.Add(new Gone { Rb = rb, To = to, At = at, B = b });
        StripGone(goneParts[^1]);
    }

    // (110) a loose piece held where it is against what his head hung on (his chest): null when done, else why not
    private sealed class HeldSlice { public Rigidbody Slice, To; public ConfigurableJoint Joint; public int Id; public IntPtr Body; }
    private readonly List<HeldSlice> heldSlices = new();
    private int slicesHeldSinceLog;
    private string HoldSlice(RagdollBody b, HitZone head, Rigidbody slice)
    {
        try
        {
            var hj = head.Joint;
            var to = hj != null && !hj.WasCollected ? hj.connectedBody : null;
            if (to == null) return "his head hangs on nothing";
            if (head.Body != null && slice.transform.IsChildOf(head.Body.transform)) return "the slice hangs under his skull's own object";
            slice.linearVelocity = to.GetPointVelocity(slice.worldCenterOfMass);
            slice.angularVelocity = to.angularVelocity;
            var jt = new ConfigurableJoint(slice.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
            jt.enableCollision = false;
            jt.autoConfigureConnectedAnchor = true;
            jt.connectedBody = to;
            jt.xMotion = jt.yMotion = jt.zMotion = ConfigurableJointMotion.Locked;
            jt.angularXMotion = jt.angularYMotion = jt.angularZMotion = ConfigurableJointMotion.Locked;
            slice.solverIterations = Math.Max(slice.solverIterations, 12);
            slice.WakeUp();
            heldSlices.RemoveAll(h => h.Slice == null || h.Slice.WasCollected);
            heldSlices.Add(new HeldSlice { Slice = slice, To = to, Joint = jt, Id = b.Id, Body = b.Pointer });
            slicesHeldSinceLog++;
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    private bool IsAway(Transform t)
    {
        if (t == null) return false;
        foreach (var g in goneParts) if (g.Rb != null && !g.Rb.WasCollected && g.Rb.transform.Pointer == t.Pointer) return true;
        return false;
    }
    // put away, or about to be
    private bool GoesAway(Transform t)
    {
        if (t == null) return false;
        foreach (var q in tears) foreach (var rb in q.Away) if (rb != null && rb.transform.Pointer == t.Pointer) return true;
        return IsAway(t);
    }

    // The skin of a whole head, in the space of the head's own bone: read once, off the first body without a cut. The
    // game's cut mesh holds only some of it (what was cut), and then the torn rim could not be made.
    private static List<Vector3> headSkin, headSkinN;
    private static List<Vector2> headSkinUv;                 // where each is on the game's skin map (its blood on skin is drawn there)
    private static string headSkinSay = "not read yet";
    private static int headSkinTries;
    private static float headSkinAt;
    private float bodySkinEarlyAt;
    private void ReadHeadSkin(float now)
    {
        if (headSkin != null || headSkinTries >= 8 || HeadsK <= 0f || (now < headSkinAt && now > headSkinAt - 3f)) return;
        headSkinAt = now + 1f;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
            var cut = HumanoidCut.Of(b);
            if (cut != null && cut.Slices != null && cut.Slices.Count > 0) continue;
            var head = b.Head;
            var smr = b.Skin;
            if (head == null || head.Body == null || smr == null) continue;
            headSkinTries++;
            try
            {
                var mesh = smr.sharedMesh;
                var bones = smr.bones;
                var binds = mesh.bindposes;
                var ht = head.Body.transform;
                int hb = -1;
                for (int i = 0; i < Math.Min(bones.Length, binds.Length); i++) if (bones[i] != null && bones[i].Pointer == ht.Pointer) hb = i;
                if (hb < 0) { headSkinSay = $"the head is none of the skin's {bones.Length} bones"; return; }
                var verts = ReadV3(mesh.vertices);
                var norms = ReadV3(mesh.normals);
                var weights = ReadBoneW(mesh.boneWeights);
                if (verts.Length == 0 || weights.Length != verts.Length) { headSkinSay = $"{verts.Length} points, {weights.Length} weights"; return; }
                int n = verts.Length;
                var his = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    var w = weights[i];
                    his[i] = (w.I0 == hb ? w.W0 : 0f) + (w.I1 == hb ? w.W1 : 0f) + (w.I2 == hb ? w.W2 : 0f) + (w.I3 == hb ? w.W3 : 0f) > 0.4f;
                }
                var p = new Vector3[n];
                var nn = new Vector3[n];
                var to = new Pose3(binds[hb]);
                for (int i = 0; i < n; i++) p[i] = to.Point(verts[i]);
                bool own = norms.Length == n;
                for (int i = 0; own && i < n; i++) nn[i] = Unit(to.Way(norms[i]));
                var ix = new List<int>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var t = ReadTris(mesh, s);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        int a = t[i], c = t[i + 1], d = t[i + 2];
                        if (!his[a] && !his[c] && !his[d]) continue;
                        ix.Add(a); ix.Add(c); ix.Add(d);
                        if (own) continue;
                        var f = Cross(p[c] - p[a], p[d] - p[a]);
                        nn[a] += f; nn[c] += f; nn[d] += f;
                    }
                }
                if (ix.Count < 60 * 3) { headSkinSay = $"only {ix.Count / 3} triangles of {n} points hang on the head"; return; }
                Vector3 lo = p[ix[0]], hi = lo;
                foreach (int i in ix) { var q = p[i]; lo = new(Math.Min(lo.x, q.x), Math.Min(lo.y, q.y), Math.Min(lo.z, q.z)); hi = new(Math.Max(hi.x, q.x), Math.Max(hi.y, q.y), Math.Max(hi.z, q.z)); }
                var list = new List<Vector3>(ix.Count);
                var listN = new List<Vector3>(ix.Count);
                var maps = ReadV2(mesh.uv);
                if (maps != null && maps.Length == n)
                {
                    headSkinUv = new List<Vector2>(ix.Count);
                    foreach (int i in ix) headSkinUv.Add(maps[i]);
                }
                foreach (int i in ix) { list.Add(p[i]); listN.Add(own ? nn[i] : Unit(nn[i])); }
                headSkinN = listN;
                headSkin = list;
                headSkinSay = "read";
                if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: a whole head's skin read off body {b.Id}: {ix.Count / 3} triangles, {(hi.x - lo.x) * 100f:0} x {(hi.y - lo.y) * 100f:0} x {(hi.z - lo.z) * 100f:0} cm, {(headSkinUv != null ? "with" : "WITHOUT")} its place on the skin map");
            }
            catch (Exception e) { headSkinSay = e.Message; }
            return;
        }
    }

    private void UpdateTorn(float dt, float now)
    {
        if (!tornBroken && tornMat != null) ReadHeadSkin(now);
        // (176: his whole skin as well, before the first wound needs it in the very frame of the hit)
        if (bodySkin == null && bodySkinTries < 4 && (now >= bodySkinEarlyAt || now < bodySkinEarlyAt - 3f))
        {
            bodySkinEarlyAt = now + 1f;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == OwnBody()) continue;
                try { if (HumanoidCut.Of(b)?.Slices is { Count: > 0 }) continue; } catch { continue; }
                ReadBodySkin(b, now);
                break;
            }
        }
        if (tears.Count == 0 && rims.Count == 0 && goneParts.Count == 0) return;
        try
        {
            for (int i = tears.Count - 1; i >= 0; i--)
            {
                var t = tears[i];
                if (!t.Found)
                {
                    bool waits = now < t.Until && t.B != null && !t.B.WasCollected;
                    if (waits && !t.Nudged && now - t.Born > 0.25f) { t.Nudged = true; NudgeCutMesh(t.B); }
                    // (108: shot off down to his jaw, what came off still goes: else it lay on the floor with the game's gore on it, owner)
                    // (109: 0.1 s after the chop, not when the 1.5 s wait for its face runs out: owner, "the part on the floor gets removed
                    // now, but only after a delay". A face found normally is found within 7-21 ms)
                    if (t.Neck && (!waits || now - t.Born > 0.1f) && t.Before != null && t.Head != null && !t.Head.WasCollected && t.Head.Body != null && t.B != null && !t.B.WasCollected)
                    {
                        var stump = t.Head.Body.transform;
                        // (110: the piece it made nearer his neck than his skull is the slice by his jaw: that stays, held, and his skull goes)
                        Vector3 neckAt = default; bool neckKnown = false;
                        try { var hj = t.Head.Joint; if (hj != null && !hj.WasCollected && hj.connectedBody != null) { neckAt = (Vector3)hj.connectedBody.transform.TransformPoint(hj.connectedAnchor); neckKnown = true; } } catch { }
                        int k = 0;
                        for (var q = t.Head.Piece; q != null && k < 16; q = q.Next, k++)
                        {
                            var rb = q.Body;
                            if (rb == null || rb.WasCollected || rb.Pointer == t.Head.Body.Pointer || t.Before.Contains(rb.Pointer) || IsAway(rb.transform)) continue;
                            if (neckKnown && !IsAway(t.Head.Body.transform) && ((Vector3)rb.worldCenterOfMass - neckAt).magnitude < ((Vector3)t.Head.Body.worldCenterOfMass - neckAt).magnitude - 0.02f
                                && HoldSlice(t.B, t.Head, rb) == null)
                            {
                                PutPieceAway(t.Head.Body, rb.transform, rb.transform.InverseTransformPoint(rb.worldCenterOfMass), t.B);
                                stump = rb.transform;
                                t.Vanished = true;
                                t.AwayEarly++;
                                if (t.AwayEarlyAt < 0f) t.AwayEarlyAt = now - t.Born;
                                continue;
                            }
                            PutPieceAway(rb, stump, default, t.B);
                            t.Vanished = true;
                            t.AwayEarly++;
                            if (t.AwayEarlyAt < 0f) t.AwayEarlyAt = now - t.Born;
                        }
                    }
                    if (waits) continue;
                    tears.RemoveAt(i);
                    t.Done = true;
                    tornLostSinceLog++;
                    if (Settings.DebugLog.Value && tornLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {t.Id}'s head stays cut flat: no face of that cut in the game's mesh{(t.AwayEarly > 0 ? $" ({t.AwayEarly} pieces it made put away all the same, {t.AwayEarlyAt * 1000f:0} ms after the cut)" : "")}");
                    continue;
                }
                if (!t.Work.IsCompleted) continue;
                tears.RemoveAt(i);
                t.Done = true;
                if (t.Work.IsFaulted) { TornFail(t.Work.Exception?.InnerException ?? t.Work.Exception); continue; }
                var m = t.Work.Result;
                if (t.B == null || t.B.WasCollected || t.StumpBone == null) continue;
                if (m.Rim != null)
                {
                    foreach (var rb in t.Away)
                    {
                        if (rb == null || rb.WasCollected) continue;
                        if (t.AwayEarly > 0 && IsAway(rb.transform)) continue;       // (109: already put away while its face was looked for)
                        PutPieceAway(rb, t.StumpBone, t.AwayAt, t.B);
                        t.Vanished = true;
                    }
                    if (t.Old != null && rims.Remove(t.Old)) DropRim(t.Old);
                    if (t.Neck)
                        for (int k = rims.Count - 1; k >= 0; k--)
                        {
                            var q = rims[k];
                            if (q.Id != t.Id || q.Body != t.B.Pointer || q.Zone != null || q.Wound || q.JawPiece) continue;
                            rims.RemoveAt(k);
                            DropRim(q);
                            neckDroppedSinceLog++;
                        }
                    ShowRim(m, t.StumpBone, t.StumpP, t.StumpN, t, now, t.Alive ? 6 : 0);
                    if (m.Other != null && t.GoBone != null) ShowRim(m, t.GoBone, t.GoP, t.GoN, t, now, t.Alive ? 3 : 0, true);
                    tornSinceLog++;
                    if (t.Neck) { necksSinceLog++; neckCutsCovered += m.Covered; }
                    if (m.Shards != null) ThrowShards(m.Shards, t, now);
                    if (!t.Hinge) JellyFromStump(t.Id, t.B.Pointer, t.StumpBone, t.OutP, t.OutN, now);
                }
                else tornLostSinceLog++;
                if (Settings.DebugLog.Value && tornLogs++ < 80)
                    Plugin.L.LogInfo($"Sanguine: body {t.Id}: {(t.Neck ? "torn neck" : "torn rim")} {(m.Rim != null ? $"of {m.Rim.P.Count} points" : t.Neck ? "NOT made (the cut's outline wasn't found)" : "NOT made (the cut lies outside his skull)")}, the skin known in {m.Seen * 100f:0}% of directions, {(t.Old != null ? "what stood of it broken off farther" : t.Vanished ? "the blown-off part put away" : t.Hinge ? (m.Other != null ? $"the half beyond torn too ({m.Other.P.Count} points)" : "the half beyond NOT torn (its face isn't in the mesh)") : "no part put away")},{(t.Kind == HeadBreak.Split ? "opened in petals" : m.Breaks != null ? $"broken on another side than the game's cut ({m.Breaks.Count} breaks)" : "broken at the cut")}, {m.Shards?.Count ?? 0} pieces of skull and scalp{(t.Neck ? $", older cuts across it covered too {m.Covered}" : "")}, worked out in {m.Ms:0} ms beside the game");
            }
            for (int i = goneParts.Count - 1; i >= 0; i--)
            {
                var g = goneParts[i];
                if (g.Rb == null || g.Rb.WasCollected || g.To == null) { goneParts.RemoveAt(i); continue; }
                StripGone(g);
                g.Rb.transform.position = g.To.TransformPoint(g.At);
                if (dt > 0f && !g.Rb.isKinematic) g.Rb.linearVelocity = default;
            }
            if (rims.Count > 0) Shader.SetGlobalVector(Id("_CFChunkT"), new Vector4(now, Math.Max(20f, Settings.OxidiseTime()), 0f, 0f));
            if (rims.Count > 0) UpdateSun(now);
            bool halves = Slow && rims.Count > 12;                  // (186: wounds every other frame while it is slow; torn ends each frame)
            for (int i = rims.Count - 1; i >= 0; i--)
            {
                bool half = halves && rims[i].Wound;
                if (half && ((rims[i].GetHashCode() + Time.frameCount) & 1) == 0) continue;
                if (!StepRim(rims[i], half ? Math.Min(dt * 2f, 0.05f) : dt, now)) { DropRim(rims[i]); rims.RemoveAt(i); }
            }
        }
        catch (Exception e) { tears.Clear(); TornFail(e); }
    }

    // other: the rim of the half beyond a split in two (on its own bone)
    private void ShowRim(TornMade made, Transform bone, Vector3 at, Vector3 n, Tear t, float now, int pulses, bool other = false)
    {
        var m = other ? made.Other : made.Rim;
        bool petals = !other && t.Kind == HeadBreak.Split && t.Old == null;      // (broken off farther: Retear makes no petals)
        var r = new TornRim { Of = t.B, Down = bone.InverseTransformDirection(Vector3.down), Soak = t.Old != null ? t.Old.Soak : 0f, Src = other ? made.OtherSrc : made.Src, Breaks = other ? null : made.Breaks, Gone = other ? made.OtherGone : made.Gone, Petals = petals, Opening = petals, NeckEnd = !other && t.Neck, High = other ? 0f : made.High, Way = other ? n : t.OutN, RestMid = t.RestMid, Bind = other ? t.GoBind : t.Bind, Bone = bone, Body = t.B.Pointer, Id = t.Id, At = at, Out = n, Seed = other ? t.Seed * 0.61f + 0.29f : t.Seed, Born = now, Skin = t.Skin, Pulses = pulses, PulseAt = now + 0.25f, DripAt = now + 0.3f };
        MakeRim(r, m);
        AddBump(r);
        SmoothWounds(t.B, t.Id, now);
        FindWhatItLiesOn(r, now);
        RimLook(r, petals ? 1f : 0f);
        // (155: what hung on his head where nothing of it is any more)
        if (!t.Hinge) try { DropLooseEnds(bone, at, n, t.Neck ? 0.034f : petals ? 0.09f : Math.Max(r.High, 0.03f), petals ? null : r.Breaks, r.Bind, null); } catch { }
        // (shreds of flesh left hanging off it: they go with it when it is broken off farther, and fewer come with what is left)
        HangOffRim(r, other || t.Hinge ? 4 : petals ? 7 : t.Neck ? 8 : t.Old != null ? 3 : 11, now, true);
    }

    // its object, on the bone it goes with
    private void MakeRim(TornRim r, TornHead.Part m)
    {
        var bone = r.Bone;
        r.Part = m;
        r.Triangles = m.T.Count;
        r.Tips = new List<Vector3>(m.Tips);
        r.Mesh = PartMesh(m);
        r.Go = new GameObject("CarlFlowTorn");
        if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
        r.Go.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(r.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        r.Mr = new MeshRenderer(r.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = r.Mesh;
        // (103: burnt skin at 2460 (burnMat): still among the solid things, so Unity's own sun shadow falls on it as on his skin, and the
        // game's blood on his skin (2498) draws over it)
        if (r.Burn && burnStill && !lampsBroken) { r.Lamps = new RimLamps { At = Time.time }; try { ReadLamps(Time.time); LampsOf(r, r.Lamps, true); } catch { } }
        r.Mr.sharedMaterial = RimMat(r);
        if (r.Wound && !r.Burn && (r.Caved || r.Exit) && seamMat != null) seamSheetsMade++;
        // (an exit wound's sheet: its see-through root would throw a shadow of itself on his skin, a dark line round it: bench 87)
        // (88: nor a gash's: its sheet is see-through but for the lips, and its shadow lay on his skin round it)
        // (105: no wound's edge of ours throws one: its skin stands a few mm off his and rolls into the hole, and its shadow lay on his skin
        // as a thin dark line round every hole in sunlight, owner: outlines "still kind of there" (the black one))
        r.NoShade = goreShadowsOff || r.Wound;
        r.Mr.shadowCastingMode = r.NoShade ? ShadowCastingMode.Off : ShadowCastingMode.On;
        r.Mr.receiveShadows = true;
        r.Mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        MatchHisLight(r.Mr, r.Of);
        r.Go.layer = bone.gameObject.layer;
        r.Go.transform.localScale = bone.lossyScale;
        r.Go.transform.SetPositionAndRotation(bone.position, bone.rotation);
        Vector3 mid = default;
        foreach (var p in m.Tips) mid += p;
        r.Mid = m.Tips.Count > 0 ? mid / m.Tips.Count : default;
        rims.Add(r);
        // (103: burnt skin counted apart: a burning body has a sheet on every part, and they would have pushed his wounds out)
        for (int kind = 0; kind < 2; kind++)
        {
            bool burnt = kind == 1;
            int n = 0;
            foreach (var q in rims) if (q.Burn == burnt) n++;
            for (int i = 0; i < rims.Count && n > (burnt ? 60 : 64); )      // (151: 64, was 40: one body burst apart by a fall has near 20)
            {
                if (rims[i].Burn != burnt || rims[i] == r) { i++; continue; }
                DropRim(rims[i]); rims.RemoveAt(i); n--;
            }
        }
    }

    // (94) lit from the same light probes, at the same place, and the same reflection probe as his skin: ours sampled them where the rim
    // is, his at his middle, and in a dark room ours came out brighter than his skin beside it (owner: outlines "especially in dark lighting")
    private int lightMatchLogs;
    private void MatchHisLight(Renderer mr, RagdollBody b)
    {
        try
        {
            var s = b != null && !b.WasCollected ? b.Skin : null;
            if (s == null || mr == null) return;
            // (Renderer.probeAnchor is stripped in the game: not used)
            mr.lightProbeUsage = s.lightProbeUsage;
            mr.reflectionProbeUsage = s.reflectionProbeUsage;
            if (Settings.DebugLog.Value && lightMatchLogs++ < 2) Plugin.L.LogInfo($"Sanguine: torn rims lit as his skin: light probes {s.lightProbeUsage}, reflection probes {s.reflectionProbeUsage}");
        }
        catch (Exception e) { if (lightMatchLogs++ < 2) Plugin.L.LogWarning($"Sanguine: torn rims can't be lit as his skin: {e.Message}"); }
    }

    // The head was cut or broken again: what stood past the new cut went with it (OpenSkull, when its faces changed).
    private void ClipRims(int id, List<CutFace> faces, Il2CppReferenceArray<Transform> bones, Il2CppStructArray<Matrix4x4> binds)
    {
        for (int i = rims.Count - 1; i >= 0; i--)
        {
            var r = rims[i];
            if (r.Id != id || r.Bone == null) continue;
            // (88b: his trunk's cut ends aren't the head's: this cut them down to nothing near his neck)
            if (r.Trunk > 0) continue;
            var by = new List<(Vector3 P, Vector3 N)>();
            foreach (var f in faces)
            {
                if (f.Area * 0.5f < 4e-4f || f.Bone < 0 || f.Bone >= bones.Length || f.Bone >= binds.Length || bones[f.Bone] == null || bones[f.Bone].Pointer != r.Bone.Pointer) continue;
                var to = new Pose3(binds[f.Bone]);
                Vector3 p = to.Point(f.Sum / f.Area), n = Unit(to.Way(f.N));
                if (Dot(n, r.Out) > 0.9f && MathF.Abs(Dot(p - r.At, n)) < 0.02f) continue;      // (the one it stands on)
                // (156: a torn neck stands on the older cuts across it as well)
                if (r.NeckEnd && r.Gone != null)
                {
                    var rest = new SkullHollow.Plane { P = f.Sum / f.Area, N = Unit(f.N) };
                    if (r.Gone.Exists(k => Dot(k.N, rest.N) > 0.9f && MathF.Abs(Dot(k.P - rest.P, k.N)) < 0.02f)) continue;
                }
                if (r.Zone != null && Dot(r.At - p, n) > -0.01f) continue;                     // (88b: a cut end's own middle past it: not one that bounds it)
                by.Add((p, n));
            }
            bool Past(Vector3 p) { foreach (var q in by) if (Dot(p - q.P, q.N) > 0.008f) return true; return false; }
            var all = r.Part.T;
            var left = new List<int>(all.Count);
            if (by.Count == 0) left.AddRange(all);
            else
            {
                var past = new bool[r.Part.P.Count];
                for (int k = 0; k < past.Length; k++) past[k] = Past(r.Part.P[k]);
                for (int k = 0; k + 2 < all.Count; k += 3) if (!past[all[k]] && !past[all[k + 1]] && !past[all[k + 2]]) { left.Add(all[k]); left.Add(all[k + 1]); left.Add(all[k + 2]); }
            }
            if (left.Count == r.Triangles) continue;
            if (left.Count < 300) { DropRim(r); rims.RemoveAt(i); continue; }
            r.Triangles = left.Count;
            r.Mesh.triangles = left.ToArray();
            r.Tips.RemoveAll(Past);
        }
    }

    private void TornLook(MeshRenderer mr, float seed, float cm, float born, Color skin, Vector3 swing, float shut = 0f, TornRim of = null)
    {
        tornBlock ??= new MaterialPropertyBlock();
        tornBlock.Clear();
        tornBlock.SetVector(Id("_TornS"), new Vector4(seed, cm, born, shut));
        tornBlock.SetVector(Id("_TornSkin"), new Vector4(skin.r, skin.g, skin.b, of != null && of.Bends ? 2f : 1f));
        tornBlock.SetVector(Id("_TornSwing"), new Vector4(swing.x, swing.y, swing.z, 0f));
        if (of != null) RimBlock(of);
        mr.SetPropertyBlock(tornBlock);
        if (of != null && of.PitMr != null) PitLook(of);
    }

    // it goes with its bone; loose ends swing after; it drips and, for a few beats, spurts. false = gone
    private bool StepRim(TornRim r, float dt, float now)
    {
        if (r.Bone == null || r.Go == null) return false;
        if (r.BoneOut ? false : r.Wound ? !StaysOpen(r) : r.Zone != null && !StaysOnLimb(r, now)) return false;
        bool show = r.Bone.gameObject.activeInHierarchy && (goneParts.Count == 0 || !IsAway(r.Bone));
        if (r.Go.activeSelf != show) r.Go.SetActive(show);
        if (r.PitGo != null && r.PitGo.activeSelf != show) r.PitGo.SetActive(show);
        if (r.GuardGo != null && r.GuardGo.activeSelf != show) r.GuardGo.SetActive(show);
        if (r.Back != null) StepSleeve(r, show, now);
        if (!show) return true;
        Vector3 at = r.Bone.position;
        r.Go.transform.SetPositionAndRotation(at, r.Bone.rotation);
        if (r.PitGo != null) { r.PitGo.transform.SetPositionAndRotation(at, r.Bone.rotation); BendWound(r); }
        if (r.GuardGo != null) r.GuardGo.transform.SetPositionAndRotation(at, r.Bone.rotation);
        if (dt <= 0f) return true;
        Vector3 mid = r.Bone.TransformPoint(r.Mid);
        if (!r.Known) { r.Known = true; r.Was = mid; }
        float h = Math.Min(dt, 0.04f);
        var v = (mid - r.Was) / Math.Max(dt, 1e-4f);
        r.Was = mid;
        if (v.magnitude > 30f) v = r.V;                      // (put somewhere else)
        // (93: smoothed over ~60 ms. His parts move in physics steps, not frames: at 144 frames a second the velocity read here went
        // still, jump, still, and the flaps were shaken by that every step: owner, "cracked open heads glitch around")
        v = r.V + (v - r.V) * (1f - MathF.Exp(-dt / 0.06f));
        var push = (v - r.V) / h;
        r.V = v;
        if (push.magnitude > 90f) push = Unit(push) * 90f;
        // (the flaps of a caved-in head's split hang looser: they flop)
        float stiff = r.Caved ? 110f : 230f, damp = r.Caved ? 5f : 9f, most = r.Caved ? 0.034f : 0.028f, by = r.Caved ? 1.0f : 0.8f, fall = r.Caved ? 1.0f : 1.6f;
        for (int k = 0; k < 2; k++)
        {
            r.Sv += (push * -by + new Vector3(0f, -fall, 0f) - r.S * stiff - r.Sv * damp) * (h * 0.5f);
            r.S += r.Sv * (h * 0.5f);
        }
        if (r.S.magnitude > most) { r.S = Unit(r.S) * most; r.Sv = r.Sv * 0.5f; }
        if (r.HeldAt is { } was0) { if (HeldNow(r) is { } jaws) r.S = jaws - (Vector3)r.Bone.TransformPoint(was0); else r.S = r.Shown; r.Sv = default; if (r.S.magnitude > 0.12f) r.S = Unit(r.S) * 0.12f; }
        float age = now - r.Born;
        FollowSkin(r, now);
        StepSun(r, dt, now);
        bool seared = (r.Seared || sears.Count > 0) && Sears(r, mid, dt);
        GetBloody(r, dt, now);
        if (!r.JawPiece) FindWhatItLiesOn(r, now);           // (91: his jaw on its own lies on things as a body: pressed flat 1.6 cm thick it hovered)
        if (!r.Wound && !r.JawPiece && r.Trunk == 0 && (now >= r.SmoothAt || now < r.SmoothAt - 1f)) { r.SmoothAt = now + 0.35f; if (r.Of != null && !r.Of.WasCollected && (r.Zone != null ? LimbSig(r.Of, r.Id, r.Zone.Index) : DentSig(r.Of)) != r.SmoothSig) { if (r.Zone != null) SmoothLimb(r, now); else SmoothWounds(r.Of, r.Id, now); } }
        if (r.Opening || r.Redo || (r.S - r.Shown).sqrMagnitude > 2.5e-7f)
        {
            // (petals: thrown open, a little too far, and back)
            float a = Math.Clamp(age / 0.55f, 0f, 1f), shut = r.Opening ? MathF.Exp(-7f * a) * MathF.Cos(a * 6.5f) * (1f - a) : 0f;
            if (r.Wound && !r.Caved) { a = Math.Clamp(age / 0.16f, 0f, 1f); shut = r.Opening ? 0.45f * (1f - a) * (1f - a) : 0f; }      // (the hole is there at once: only its flaps fly open)
            else if (r.Caved) shut *= 0.6f;                  // (a caved-in head: its skin pushed in, the flaps of its split thrown open, too far and back)
            if (a >= 1f) { r.Opening = false; shut = 0f; }
            r.Shown = r.S;
            RimLook(r, shut);
        }
        if (!seared && r.Tips.Count > 0 && now >= r.DripAt && age < 40f)
        {
            r.DripAt = now + (0.05f + 0.02f * age) * (0.5f + Rand());
            // off the lowest of a few
            Vector3 low = default;
            for (int k = 0; k < 4; k++) { Vector3 q = r.Wound && r.EdgeAt?.Count > 0 ? EdgeOnHim(r, rng.Next(r.EdgeAt.Count)) : r.Bone.TransformPoint(r.Tips[rng.Next(r.Tips.Count)]); if (k == 0 || q.y < low.y) low = q; }
            if (IsFiniteV(low) && FlyBudget()) Droplets.Launch(low + r.S, v * 0.5f, 0.0028f + 0.0014f * Rand(), BloodDroplets.Kind.Drip, 0.08f + 0.10f * Rand());
        }
        if (!seared && r.Pulses > 0 && now >= r.PulseAt)
        {
            r.Pulses--;
            r.PulseAt = now + 0.7f + 0.15f * Rand() + 0.12f * (6 - r.Pulses);
            float k = (r.Pulses + 1) / 6f;
            Vector3 o = r.Bone.TransformDirection(r.Way);
            var way = Unit(o + RandomDir() * 0.25f);
            for (int i = 0; i < 9; i++)
            {
                var p = mid - o * 0.01f + RandomDir() * 0.012f;
                var u = Unit(way + RandomDir() * 0.16f) * ((0.7f + 1.2f * k) * (0.75f + 0.5f * Rand()));
                blastSource = (blastSource + 1) & 0xFFFFF;
                float ml = 0.12f + 0.2f * Rand();
                if (Droplets.Launch(p, u, 0.003f + 0.0025f * Rand(), BloodDroplets.Kind.Spurt, ml, 0x3E000000 + blastSource)) TrackDrop(p, u, ml);
            }
        }
        return true;
    }

    // what was blown off, as pieces of scalp and skull
    private void ThrowShards(List<TornHead.Part> list, Tear t, float now)
    {
        float k = Math.Clamp(Settings.Gore(Settings.FleshChunks), 0f, 3f), far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        if (k <= 0f) return;
        // (worked out a few frames after the cut: from where the head is now)
        var to = new Pose3(t.StumpBone.localToWorldMatrix * t.Bind);
        var mid = to.Point(t.RestMid);
        bool burst = t.Kind == HeadBreak.Burst;
        foreach (var m in list)
        {
            Vector3 p = to.Point(m.C), y = Unit(to.Way(m.Y)), z = Unit(to.Way(m.Z));
            if (!IsFiniteV(p)) continue;
            var away = Unit(p - mid);
            var v = (away * (burst ? 1.5f + 1.7f * Rand() : 0.6f + 1.0f * Rand()) + t.Way * (burst ? 0.5f + 0.8f * Rand() : 1.1f + 1.6f * Rand()) + RandomDir() * 0.5f + Vector3.up * (0.4f + 1.0f * Rand())) * ((0.65f + 0.4f * t.Hard) * Math.Min(far, 2.5f));
            var c = ThrowShard(m, p, Quaternion.LookRotation(z, y), v, t, now);
            // (some tear away on strings of sinew that stretch and snap)
            if (Rand() < 0.45f) TetherChunk(t.StumpBone, p - away * 0.02f, c, now);
            shardsSinceLog++;
        }
        // and torn meat with them
        int bits = (burst ? 5 : 3) + rng.Next(3);
        for (int i = 0; i < bits; i++)
        {
            var p = mid + RandomDir() * 0.04f;
            var away = Unit(p - mid);
            var v = (away * (0.6f + 1.2f * Rand()) + t.Way * (0.6f + 1.0f * Rand()) + Vector3.up * (0.3f + 0.7f * Rand()) + RandomDir() * 0.4f) * Math.Min(far, 2.5f);
            var c = Throw(p, v, 0.005f + 0.012f * Rand(), i == 0 ? (byte)1 : (byte)0, t.B.Pointer, t.Id, now);
            if (Rand() < 0.4f) TetherChunk(t.StumpBone, p - away * 0.02f, c, now);
        }
    }

    private static Mesh PartMesh(TornHead.Part m)
    {
        int n = m.P.Count;
        var v = new Il2CppStructArray<UnityEngine.Vector3>(n);
        var nor = new Il2CppStructArray<UnityEngine.Vector3>(n);
        var uv = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var uv2 = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var tri = new Il2CppStructArray<int>(m.T.Count);
        RawArraysOk(v);
        CopyIn(m.P.ToArray(), v, n);
        CopyIn(m.N.ToArray(), nor, n);
        CopyIn(m.Uv.ToArray(), uv, n);
        CopyIn(m.Uv2.ToArray(), uv2, n);
        CopyIn(m.T.ToArray(), tri, m.T.Count);
        var mesh = new Mesh { name = "CarlFlowTorn", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        mesh.vertices = v;
        mesh.normals = nor;
        mesh.uv = uv;
        mesh.uv2 = uv2;
        if (m.Bends)
        {
            var col = new Il2CppStructArray<Color>(n);
            CopyIn(m.W.ToArray(), col, n);
            mesh.colors = col;
        }
        InTangents(mesh, m.Shut, m.H);
        mesh.triangles = tri;
        mesh.RecalculateBounds();
        return mesh;
    }

    // The tangents carry where a petal was before it folded out; once it has, where the skin is on the game's skin map
    // (uv3 and up aren't in the game: setting them could take it down). w: how far above the cut. false = only that
    private static bool InTangents(Mesh mesh, List<Vector3> by, List<float> high)
    {
        int n = by.Count;
        bool any = false;
        foreach (var q in by) if (q.x != 0f || q.y != 0f || q.z != 0f) { any = true; break; }
        var tan = new Il2CppStructArray<UnityEngine.Vector4>(n);
        var q4 = new Vector4[n];
        for (int i = 0; i < n; i++) { var q = by[i]; q4[i] = new Vector4(q.x, q.y, q.z, high[i]); }
        CopyIn(q4, tan, n);
        mesh.tangents = tan;
        return any;
    }

    private static void DropRim(TornRim r)
    {
        r.Dropped = true;
        if (r.Go != null) UnityEngine.Object.Destroy(r.Go);
        if (r.Bump != null) UnityEngine.Object.Destroy(r.Bump);
        if (r.Mesh != null) UnityEngine.Object.Destroy(r.Mesh);
        if (r.PitGo != null) UnityEngine.Object.Destroy(r.PitGo);
        if (r.PitMesh != null) UnityEngine.Object.Destroy(r.PitMesh);
        if (r.GuardGo != null) UnityEngine.Object.Destroy(r.GuardGo);
        if (r.GuardMesh != null) UnityEngine.Object.Destroy(r.GuardMesh);
        DropSleeve(r);
    }
    // the rims of bodies no longer on the level (bodiesHere was just listed)
    private void RimsOfGoneBodies()
    {
        for (int i = rims.Count - 1; i >= 0; i--) if (!bodiesHere.Contains((rims[i].Body, rims[i].Id))) { DropRim(rims[i]); rims.RemoveAt(i); }
    }
    private void ClearTorn()
    {
        ClearBones();
        foreach (var r in rims) DropRim(r);
        rims.Clear();
        tears.Clear();
        goneParts.Clear();
    }

    private string TornStatus()
    {
        string s = tornMat == null || tornBroken ? "torn rims can't run" : $"torn rims {rims.Count} (made {tornSinceLog}, over cuts the game drew no face of {headFacesOfOurs} in all, older cuts across a torn neck covered too {neckCutsCovered} in all, not made {tornLostSinceLog}, waiting {tears.Count}; pieces put away {goneParts.Count}, shards of skull thrown {shardsSinceLog}, skin colour followed {skinsFollowed}x, torn necks {necksSinceLog} (ours up there taken off {neckDroppedSinceLog}; slices by his jaw held on his neck as the game kept his skull there {slicesHeldSinceLog}, now {heldSlices.Count}); {TouchStatus()})";
        tornSinceLog = tornLostSinceLog = shardsSinceLog = skinsFollowed = necksSinceLog = neckDroppedSinceLog = slicesHeldSinceLog = 0;
        heldSlices.RemoveAll(h => h.Slice == null || h.Slice.WasCollected || h.To == null || h.To.WasCollected);
        return s;
    }
}
