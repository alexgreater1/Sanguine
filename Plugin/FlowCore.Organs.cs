using System;
using System.Collections.Generic;
using System.Threading;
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
/// Organs and the brain come out of gaping wounds (0.6.4; owner: CARL Strength's "are pretty weird", and
/// blood and gore belong in one mod). An opening is all wounds that touch counted as one: in the skull
/// (the game's skull holes) it lets the brain out, in the trunk (its craters) the organ behind it; a cut
/// right through him spills what lies at the cut.
///
/// An organ is a soft body (SoftBody.cs) drawn with a mesh of its own (OrganShapes.cs, shader
/// Hidden/CarlFlow/Organ). It starts where the game's anatomy has it, is squeezed out through the wound
/// while that moves about with him, may hang by a vessel for a moment, drops, flops and slides. All its
/// blood is the fluid: it drips from the wound, splats, smears where it slides, oozes a pool. Bullets and
/// blasts knock it about and burst it into flesh chunks (FlowCore.Chunks.cs); the player, the mop and the
/// rinse water push it. It goes when the body it came out of is deleted. The game is told it is gone.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Gut
    {
        public LampLit Lit; public float LitAt;      // (158) the lamps' light on it (FlowCore.Lamps.cs)
        public bool NoShade;          // (157: throws no shadow now, see GoreShadows)
        public OrganKind Kind;
        public SoftBody B;
        public GameObject Go;
        public MeshRenderer Mr;
        public MeshFilter Mf;
        public int Slot;                                     // which shape: its kind, + Kinds torn, + 2 Kinds shredded
        public OrganShape Own;                               // .. or one of its own (half a brain), with its mesh
        public Mesh OwnMesh;
        public HitZone Head;                                 // half a brain: the head it is in, how many pieces that was in when last looked at
        public Gut Twin;                                     // the other half
        public int Pieces;
        public bool Sit;                                     // it stays in its half of the head until that tips it out
        public float SitFor, SitMost, PushAt;
        public float Dragged;                                // how far it has slid since it landed (m)
        public IntPtr Body;                                  // whose it is (the game reuses bodies: Id too)
        public int Id;
        public Transform Part;                               // the part of him the wound is in, the wound in its space ..
        public Vector3 LocP, LocN, LocT;
        public Vector3 P, N, T, Vel;                         // .. and in the world now
        public float Radius, Hole, DrawHole, Push, Born, FreeAt, Seed, Coat, Bleed, Hurt, StuckFor, ParkUp;
        public float OozeAt, DripAt, KickAt, LookAt, TouchedAt, BeatAt;
        public bool InWound, Parked, Dirty, Laying, OnFloor;
        public bool Pressed; public float PressAt;           // the wound lies against the floor, a wall or a body: it stays in (FlowCore.Organs.cs Pressed)
        public RagdollBody Of;                               // (whose wound it came out of)
        public bool Jelly;                                  // a blob of jelly brain (FlowCore.Jelly.cs), Own its shape (shared) ..
        public float StuckAt, Cling0, ClingT, Jig;           // .. since when it sticks, how hard, for how long; how much it wobbles (0..1)
        public Vector3 SpeedWas;
        public Vector3 Last, Air;                            // where it last left blood; its speed before it touched anything
        public Vector3 Q, QN;                                // the middle of what it lies on, and its normal
        public float QR;                                     // how far the touch reaches (0 = it lies on nothing)
        public Vector4 Pl0, Pc0, Pl1, Pc1;                   // the same for the shader
    }

    private struct Goo { public Gut G; public int I; public float A, R, L, Until; public bool Tie; }     // a string of slime or a vessel, from the wound to point I

    private struct Opening { public Transform Part; public Vector3 LocP, LocN; public float R; public int Count; public BodyRegion Region; }

    private struct OrganAsk
    {
        public RagdollBody B; public IntPtr Body; public int Id; public OrganKind Kind;
        public float At, Since, Hole, Curve, Push; public Transform Part; public Vector3 LocP, LocN; public string Why;
        public float Squeeze;                                // (111) squeezed out by a machine: out at once, this fast (m/s), however he lies
    }

    private sealed class Insides                              // what is known of one body
    {
        public int Taken, Out;                               // a bit per OrganKind: out of him; how many came out of wounds
        public float NextAt, DueAt, WoundSum, HoleSum, HeadHitAt = -9f, CutAt = -9f;
        public readonly float[] Wear = new float[OrganShapes.Kinds];     // how wrecked each is by the shots that went through it (1 = to pieces)
        public int HeadHits;
        public bool Struck;                                  // wounded since his skull's hits were last counted
        public readonly List<Opening> Openings = new();
        public readonly HashSet<int> Slices = new();
        public bool InTwo, CutsSeen;
        public Transform WaitPart; public Vector3 WaitP, WaitN; public float WaitAt, WaitR;      // something would fall out of there if it didn't face up / he didn't lie on it
        public bool Has(OrganKind k) => (Taken & (1 << (int)k)) != 0;
    }

    private sealed class OrganPlace { public int Atlas = -1, Model = -1; public Vector3 Rest; public float Best = float.MaxValue; public readonly List<int> Entries = new(); }

    internal static bool OrganWoundsTouched;                  // the game just made or grew a wound (GameHooks.CraterPostfix) ..
    private static readonly HashSet<IntPtr> woundedNow = new();               // .. in these tissues
    internal static void NoteWounded(HumanoidTissue t)
    {
        OrganWoundsTouched = true;
        try { if (t != null && woundedNow.Count < 64) woundedNow.Add(t.Pointer); } catch { }
    }
    internal static int OrgansOut;                            // how many lie about (GameHooks only notes bullet marks then)
    internal static readonly Dictionary<IntPtr, int> Brainless = new();       // HumanoidTissue -> body Id: its skull shows no brain any more
    internal static bool OrgansOn => self != null && self.ready && !failed && !self.organsBroken && self.organMat != null && Settings.Gore(Settings.OrgansFallOut) > 0f;

    private Material organMat;
    private MaterialPropertyBlock organBlock;
    private GameObject organRoot;
    private readonly List<Gut> guts = new();
    private readonly List<Goo> goo = new();
    private readonly List<OrganAsk> organAsks = new();
    private readonly List<Vector3> organBlasts = new();
    private readonly Dictionary<int, Insides> insides = new();
    private const int OrganSlots = OrganShapes.Kinds * 3;     // whole, torn, shredded
    private readonly OrganShape[] organShapes = new OrganShape[OrganSlots];
    private readonly Mesh[] organMeshes = new Mesh[OrganSlots];
    private readonly OrganPlace[] organPlaces = new OrganPlace[OrganShapes.Kinds];
    private Thread organThread;
    private volatile string organShapeError;
    private bool organsBroken, organPlacesRead, organCamKnown, tellBroken, cutsBroken;
    private float organsLookedAt, organPlacesAt, gutBodiesAt;
    private Vector3 organCam;
    private static int[] organIds;
    private int organLogs, openingLogs, headLogs, organErrors;
    private int gutsOutSinceLog, gutsBurstSinceLog, gutsShotSinceLog, gutsKickedSinceLog, gutsGoneSinceLog, gutCutsSinceLog, gooSnappedSinceLog, gutsTornSinceLog, gutsMetSinceLog;
    private string organsSeenOut = "";

    // how wide an opening has to be for each, across (m), with "Organs fall out" at 1
    private static readonly float[] organNeeds = { 0.13f, 0.156f, 0.112f, 0.096f, 0.14f, 0.14f, 0.092f, 0.092f, 0.084f };
    private const float BrainTwiceNeed = 0.08f;               // the brain: after two hits an opening this wide is enough
    // blood in each (ml of the game's blood; most oozes out where it lies), and what it stands before it bursts
    private static readonly float[] organBlood = { 18f, 40f, 60f, 22f, 30f, 30f, 20f, 20f, 45f };
    private static readonly float[] organTough = { 1.2f, 2.0f, 2.2f, 1.8f, 2.2f, 2.2f, 1.2f, 1.2f, 1.1f };

    private static void Tune(SoftBody b, OrganKind k)
    {
        switch (k)
        {
            case OrganKind.Brain: b.Spring = 9f; b.Damp = 12f; b.Give = 0.45f; b.Sink = 0.5f; b.Reach = 0.026f; b.Most = 0.38f; break;
            case OrganKind.Heart: b.Spring = 13f; b.Damp = 18f; b.Give = 0.2f; b.Sink = 0.7f; b.Reach = 0.012f; b.Most = 0.25f; break;
            case OrganKind.Liver: b.Spring = 8.5f; b.Damp = 12f; b.Give = 0.55f; b.Sink = 0.45f; b.Reach = 0.045f; b.Most = 0.5f; break;
            case OrganKind.Stomach: b.Spring = 9f; b.Damp = 14f; b.Give = 0.5f; b.Sink = 0.45f; b.Reach = 0.032f; b.Most = 0.5f; break;
            case OrganKind.LungL: case OrganKind.LungR: b.Spring = 7.5f; b.Damp = 14f; b.Give = 0.5f; b.Sink = 0.45f; b.Reach = 0.035f; b.Most = 0.5f; break;
            case OrganKind.KidneyL: case OrganKind.KidneyR: b.Spring = 13f; b.Damp = 18f; b.Give = 0.2f; b.Sink = 0.7f; b.Reach = 0.012f; b.Most = 0.28f; break;
            default: b.Spring = 10f; b.Damp = 14f; b.Give = 0.4f; b.Sink = 0.6f; b.Reach = 0.02f; b.Most = 0.4f; break;
        }
    }

    // ================================================================ one frame

    private void UpdateOrgans(float dt, float now)
    {
        if (organsBroken || organMat == null) { GameHooks.OrganHits.Clear(); organBlasts.Clear(); return; }
        try
        {
            float amount = Math.Clamp(Settings.Gore(Settings.OrgansFallOut), 0f, 3f);
            if (JellyK > 0f) ShapeJelly();
            if (amount > 0f)
            {
                StrengthLink.Look();
                ShapeOrgans();
                ReadOrganPlaces(now);
                if (OrganWoundsTouched || now >= organsLookedAt || now < organsLookedAt - 1f)
                {
                    OrganWoundsTouched = false;
                    organsLookedAt = now + 0.25f;
                    LookIntoWounds(amount, now);
                }
                for (int i = organAsks.Count - 1; i >= 0; i--)
                {
                    var a = organAsks[i];
                    if (now < a.At) continue;
                    organAsks.RemoveAt(i);
                    if (a.Kind == OrganKind.Brain && BrainKeptIn(a.Id)) { brainsKeptInSinceLog++; continue; }    // (105: popped off whole)
                    ComeOut(a, now);
                }
            }
            else if (organAsks.Count > 0) organAsks.Clear();
            if (amount > 0f || HeadsK > 0f) WatchCuts(now);
            UpdateHollows(now);
            OrgansOut = guts.Count;
            if (guts.Count == 0) { GameHooks.OrganHits.Clear(); organBlasts.Clear(); goo.Clear(); organCamKnown = false; if (grips.Count > 0) StepGrips(0f); return; }
            Shader.SetGlobalVector(Id("_CFChunkT"), new Vector4(now, Math.Max(20f, Settings.OxidiseTime()), 0f, 0f));
            GutsOfGoneBodies(now);
            HitGuts(now);
            if (dt <= 0f) return;
            KickGuts(dt, now);
            dt = Math.Min(dt, 0.05f);
            StepGrips(dt);
            // where they touch each other (kept apart there as they move, SoftBody.Move)
            foreach (var g in guts) if (!g.B.Asleep) g.B.Alone();
            for (int i = 0; i < guts.Count; i++)
                for (int j = i + 1; j < guts.Count; j++)
                {
                    Gut a = guts[i], b = guts[j];
                    if ((a.InWound && b.InWound) || (a.B.Asleep && b.B.Asleep)) continue;
                    float r = (a.Radius + b.Radius) * 1.25f;
                    if ((a.B.C - b.B.C).sqrMagnitude > r * r) continue;
                    bool met = !a.InWound && SoftBody.Meet(a.B, b.B);
                    if (!b.InWound) met |= SoftBody.Meet(b.B, a.B);
                    if (met) gutsMetSinceLog++;
                }
            for (int i = guts.Count - 1; i >= 0; i--) StepGut(guts[i], dt, now);
            StepGoo(now);
            KeepJelly();
            int keep = Math.Clamp(Settings.OrgansKept.Value, 2, 120) + JellyNow;
            for (int i = 0; guts.Count > keep && i < guts.Count;) { if (guts[i].Jelly || guts[i].InWound || guts[i].B.Held) i++; else DropGut(i); }
            foreach (var g in guts) if (g.Dirty) DrawGut(g);
        }
        catch (Exception e)
        {
            // (a body deleted at the wrong moment, say: only off if it goes on)
            organErrors++;
            organBlasts.Clear();
            GameHooks.OrganHits.Clear();
            if (organErrors < 5) { Plugin.L.LogWarning($"Sanguine: organs: {(organErrors == 1 ? e.ToString() : e.Message)}"); return; }
            organsBroken = true;
            ClearOrgans(false);
            Plugin.L.LogWarning($"Sanguine: organs falling out turned off: {e}");
        }
    }

    // a CARL deleted from the level takes his organs along (looked at 4x a second)
    private void GutsOfGoneBodies(float now)
    {
        if (now >= gutBodiesAt && now - gutBodiesAt < 0.25f) return;
        gutBodiesAt = now;
        ListBodiesHere();
        for (int i = guts.Count - 1; i >= 0; i--)
        {
            if (bodiesHere.Contains((guts[i].Body, guts[i].Id))) continue;
            DropGut(i);
            gutsGoneSinceLog++;
        }
    }

    private void DropGut(int i)
    {
        var g = guts[i];
        guts.RemoveAt(i);
        goo.RemoveAll(s => s.G == g);
        DropGripsOf(g);
        LetLeaners(g.B);
        if (g.Go != null) UnityEngine.Object.Destroy(g.Go);
        g.Go = null;
        if (g.OwnMesh != null) UnityEngine.Object.Destroy(g.OwnMesh);
        g.OwnMesh = null;
        OrgansOut = guts.Count;
    }

    // ================================================================ their shapes

    // Worked out once, on a thread of its own (a second or so), then one mesh a frame is handed to Unity.
    private void ShapeOrgans()
    {
        if (organThread == null)
        {
            organThread = new Thread(() =>
            {
                try
                {
                    // whole ones first, then the torn and the shredded
                    for (int k = 0; k < OrganSlots; k++)
                    {
                        var s = OrganShapes.Make((OrganKind)(k % OrganShapes.Kinds), k / OrganShapes.Kinds);
                        // (the game's head is large: its own brain is 17 x 18 x 19 cm)
                        if (s.Kind == OrganKind.Brain) s.Scale(1.1f);
                        Volatile.Write(ref organShapes[k], s);
                    }
                }
                catch (Exception e) { organShapeError = e.Message; }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Sanguine organ shapes" };
            organThread.Start();
            return;
        }
        if (organShapeError != null) throw new Exception("the organs' shapes failed: " + organShapeError);
        for (int k = 0; k < OrganSlots; k++)
        {
            if (organMeshes[k] != null) continue;
            var s = Volatile.Read(ref organShapes[k]);
            if (s == null) return;
            organMeshes[k] = OrganMesh(s);
            if (k == OrganSlots - 1 && Settings.DebugLog.Value)
            {
                double ms = 0;
                int verts = 0;
                foreach (var q in organShapes) { ms += q.Ms; verts += q.V.Length; }
                Plugin.L.LogInfo($"Sanguine: organs shaped ({OrganShapes.Kinds} kinds, whole, torn and shredded, {verts} points, {ms:0} ms in the background)");
            }
            return;
        }
    }

    private static Mesh OrganMesh(OrganShape s)
    {
        int n = s.V.Length;
        var v = new Il2CppStructArray<UnityEngine.Vector3>(n);
        var nor = new Il2CppStructArray<UnityEngine.Vector3>(n);
        var uv = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var uv2 = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var tri = new Il2CppStructArray<int>(s.T.Length);
        RawArraysOk(v);
        CopyIn(s.V, v, n);
        CopyIn(s.N, nor, n);
        CopyIn(s.Uv, uv, n);
        CopyIn(s.Uv2, uv2, n);
        CopyIn(s.T, tri, s.T.Length);
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = v;
        m.normals = nor;
        m.uv = uv;
        m.uv2 = uv2;
        m.triangles = tri;
        float r = s.Radius * 3.6f;                            // bent and stretched it reaches a good bit farther
        m.bounds = new Bounds(new UnityEngine.Vector3(0, 0, 0), new UnityEngine.Vector3(r, r, r));
        return m;
    }

    // ================================================================ where they are in him

    // the game's anatomy: the entry in its atlas that places each organ's model best
    private void ReadOrganPlaces(float now)
    {
        if (organPlacesRead || now < organPlacesAt) return;
        organPlacesAt = now + 3f;
        try
        {
            if (!Anatomy1043.Built) return;
            var atlas = HumanoidInjuries.Atlas;
            var models = Anatomy1043.Organs;
            if (atlas == null || models == null || atlas.Length == 0) return;
            organPlacesRead = true;
            var idx = new int[OrganShapes.Kinds];
            Array.Fill(idx, -1);
            idx[(int)OrganKind.Heart] = Anatomy1043.Heart;
            idx[(int)OrganKind.Liver] = Anatomy1043.Liver;
            idx[(int)OrganKind.Stomach] = Anatomy1043.Stomach;
            idx[(int)OrganKind.LungL] = Anatomy1043.LungL;
            idx[(int)OrganKind.LungR] = Anatomy1043.LungR;
            idx[(int)OrganKind.KidneyL] = Anatomy1043.KidneyL;
            idx[(int)OrganKind.KidneyR] = Anatomy1043.KidneyR;
            for (int i = 0; i < atlas.Length; i++)
            {
                var e = atlas[i];
                if (e == null) continue;
                var kind = e.Kind;
                if (kind != WoundStructure.Heart && kind != WoundStructure.Lung && kind != WoundStructure.Liver && kind != WoundStructure.Kidney && kind != WoundStructure.Stomach) continue;
                var m = HumanoidInjuries.ModelOf(ref e);
                if (m == null) continue;
                int mi = -1;
                for (int j = 0; j < models.Length && mi < 0; j++) { var q = models[j]; if (q != null && q.Pointer == m.Pointer) mi = j; }
                for (int k = 0; k < idx.Length && mi >= 0; k++)
                {
                    if (idx[k] != mi) continue;
                    Vector3 c = m.Centre, at = e.Centre;
                    var o = organPlaces[k] ??= new OrganPlace { Model = mi, Rest = c };
                    o.Entries.Add(i);
                    float d = (at - c).sqrMagnitude;
                    if (d < o.Best) { o.Best = d; o.Atlas = i; }
                }
            }
            if (Settings.DebugLog.Value)
            {
                int found = 0;
                foreach (var o in organPlaces) if (o != null) found++;
                Plugin.L.LogInfo($"Sanguine: the game's anatomy places {found} of 7 organs");
            }
        }
        catch (Exception e)
        {
            organPlacesRead = true;
            Array.Clear(organPlaces, 0, organPlaces.Length);
            Plugin.L.LogWarning($"Sanguine: can't read where the game keeps the organs (guessing it): {e.Message}");
        }
    }

    private struct TrunkFrame { public Vector3 Right, Up, Fwd, Chest, Pelvis; public Transform ChestT, PelvisT; }

    private static bool Trunk(RagdollBody b, out TrunkFrame f)
    {
        f = default;
        var chest = b.Chest;
        var pelvis = b.Pelvis;
        if (chest == null || pelvis == null) return false;
        f.ChestT = chest.transform;
        f.PelvisT = pelvis.transform;
        f.Chest = f.ChestT.position;
        f.Pelvis = f.PelvisT.position;
        f.Up = f.Chest - f.Pelvis;
        if (f.Up.sqrMagnitude < 1e-4f) return false;
        f.Up = Unit(f.Up);
        Vector3 side = default;
        try
        {
            var arms = b.UpperArms;                           // side 0 = his left
            if (arms != null && arms.Length > 1 && arms[0] != null && arms[1] != null)
            {
                Vector3 l = arms[0].transform.position, r = arms[1].transform.position;
                if ((l - f.Chest).sqrMagnitude < 0.25f && (r - f.Chest).sqrMagnitude < 0.25f) side = r - l;
            }
        }
        catch { /* an arm gone */ }
        if (side.sqrMagnitude < 1e-3f) side = f.ChestT.right;
        side = side - f.Up * Dot(side, f.Up);
        if (side.sqrMagnitude < 1e-6f) return false;
        f.Right = Unit(side);
        f.Fwd = Cross(f.Right, f.Up);
        return true;
    }

    private Vector3 OrganAt(RagdollBody b, OrganKind k, in TrunkFrame f)
    {
        if (k == OrganKind.Spleen)                            // (the game has none) behind the stomach, to his left
            return OrganAt(b, OrganKind.Stomach, f) - f.Right * 0.055f - f.Fwd * 0.04f + f.Up * 0.015f;
        var o = organPlaces[(int)k];
        if (o != null && o.Atlas >= 0)
        {
            try
            {
                var inj = b.Injuries;
                var e = HumanoidInjuries.Atlas[o.Atlas];
                var host = inj.AtlasPart(ref e);
                if (host != null)
                {
                    Vector3 w = host.ToWorld(inj.AtlasPosed(o.Atlas, o.Rest));
                    if (IsFiniteV(w) && (w - (f.Chest + f.Pelvis) * 0.5f).sqrMagnitude < 0.45f * 0.45f) return w;
                }
            }
            catch { /* guessed below */ }
        }
        float down, right, fwd;
        switch (k)
        {
            case OrganKind.Heart: down = 0.02f; right = -0.015f; fwd = 0.03f; break;
            case OrganKind.Liver: down = 0.45f; right = 0.055f; fwd = 0.02f; break;
            case OrganKind.Stomach: down = 0.5f; right = -0.05f; fwd = 0.03f; break;
            case OrganKind.LungL: down = -0.05f; right = -0.075f; fwd = 0f; break;
            case OrganKind.LungR: down = -0.05f; right = 0.075f; fwd = 0f; break;
            case OrganKind.KidneyL: down = 0.62f; right = -0.055f; fwd = -0.05f; break;
            default: down = 0.65f; right = 0.055f; fwd = -0.05f; break;
        }
        return f.Chest + (f.Pelvis - f.Chest) * down + f.Right * right + f.Fwd * fwd;
    }

    private static bool brainCentreRead;
    private static Vector3 brainCentre;

    // a point of the game's rest space on this part, in the world: whichever of its ways lands it there
    private static bool OnPart(HitZone z, Vector3 rest, float within, out Vector3 w, out int way)
    {
        Vector3 c = z.transform.position;
        for (way = 0; way < 3; way++)
        {
            try
            {
                w = PartPoint(z, rest, way);
                if (IsFiniteV(w) && (w - c).sqrMagnitude < within * within) return true;
            }
            catch { /* the next way */ }
        }
        w = c;
        return false;
    }
    private static Vector3 PartPoint(HitZone z, Vector3 rest, int way)
        => way == 0 ? (Vector3)HumanoidTissue.FromRest60(z, rest) : way == 1 ? (Vector3)z.ToWorld(rest) : (Vector3)z.transform.TransformPoint(rest);

    // where his brain is and how it lies: the middle of the game's own, its axes as the head has turned them
    private static void BrainPose(RagdollBody b, HitZone head, out Vector3 at, out Vector3 ax, out Vector3 ay, out Vector3 az)
    {
        if (!brainCentreRead)
        {
            brainCentreRead = true;
            try
            {
                HeadModels1045.Ensure();
                var m = HeadModels1045.Brain;
                if (m != null) { Vector3 lo = m.Lo, hi = m.Hi; brainCentre = (lo + hi) * 0.5f; }
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: can't read where the game has the brain (guessing it): {e.Message}"); }
        }
        if (brainCentre.sqrMagnitude > 0f && OnPart(head, brainCentre, 0.15f, out at, out int way))
        {
            try
            {
                ax = PartPoint(head, brainCentre + new Vector3(0.05f, 0f, 0f), way) - at;
                ay = PartPoint(head, brainCentre + new Vector3(0f, 0.05f, 0f), way) - at;
                if (IsFiniteV(ax) && IsFiniteV(ay) && ax.sqrMagnitude > 1e-5f && ay.sqrMagnitude > 1e-5f)
                {
                    ax = Unit(ax);
                    ay = Unit(ay - ax * Dot(ay, ax));
                    az = Cross(ax, ay);
                    return;
                }
            }
            catch { /* guessed below */ }
        }
        at = head.transform.position;
        if (Trunk(b, out var f)) { ax = f.Right; ay = f.Up; az = f.Fwd; }
        else { ax = Vector3.right; ay = Vector3.up; az = Vector3.forward; }
        at = at + ay * 0.03f - az * 0.01f;
    }

    // ================================================================ openings wide enough

    private Insides InsidesOf(int id, out bool known)
    {
        known = insides.TryGetValue(id, out var s);
        if (!known) insides[id] = s = new Insides();
        return s;
    }

    private IntPtr OwnBody()
    {
        try { var mb = player != null && !player.WasCollected ? player.mine : null; return mb != null ? mb.Pointer : IntPtr.Zero; }
        catch { return IntPtr.Zero; }
    }

    private void LookIntoWounds(float amount, float now)
    {
        var own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var t = HumanoidTissue.Of(b);
            if (t == null) continue;
            int id = b.Id;
            var s = InsidesOf(id, out bool known);
            if (woundedNow.Contains(t.Pointer)) s.Struck = true;
            LookIntoHead(b, t, s, id, known, amount, now);
            LookIntoTrunk(b, t, s, id, known, amount, now);
        }
        woundedNow.Clear();
        if (insides.Count > 200) insides.Clear();
    }

    private readonly List<Vector4> holeBuf = new();

    // The brain comes out of a skull opened wide: one huge hole, or a smaller one after a second hit
    // (one rifle shot alone must not do it: owner of CARL Strength's first try).
    private void LookIntoHead(RagdollBody b, HumanoidTissue t, Insides s, int id, bool known, float amount, float now)
    {
        if (s.Has(OrganKind.Brain) || organMeshes[0] == null || BrainKeptIn(id)) return;
        int n = Math.Min(t.skullHoleN49, 64);
        holeBuf.Clear();
        float sum = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector4 h = t.SkullHoleAt49(i);
            h.w = OpenFor(id, h);                             // (his skin is whole over a dented-in spot)
            if (!(h.w > 0.002f) || h.w > 0.3f) continue;
            holeBuf.Add(h);
            sum += h.w;
        }
        if (Math.Abs(sum - s.HoleSum) < 0.0005f) return;
        bool grew = sum > s.HoleSum;
        s.HoleSum = sum;
        if (!known || !grew) return;
        // (one hit's holes may grow over a few looks)
        if (s.Struck || now - s.HeadHitAt > 1f) { s.HeadHits++; s.HeadHitAt = now; s.Struck = false; }

        // the widest opening: holes that touch count as one
        Span<int> grp = stackalloc int[64];
        Span<float> sq = stackalloc float[64];
        int c = holeBuf.Count;
        for (int i = 0; i < c; i++) grp[i] = i;
        for (int i = 0; i < c; i++)
            for (int j = i + 1; j < c; j++)
            {
                Vector4 p = holeBuf[i], q = holeBuf[j];
                float dx = p.x - q.x, dy = p.y - q.y, dz = p.z - q.z, r = p.w + q.w + 0.01f;
                if (dx * dx + dy * dy + dz * dz > r * r || grp[i] == grp[j]) continue;
                int from = grp[j], to = grp[i];
                for (int k = 0; k < c; k++) if (grp[k] == from) grp[k] = to;
            }
        int best = 0;
        for (int i = 0; i < c; i++) { float w = holeBuf[i].w; sq[grp[i]] += w * w; }
        for (int i = 1; i < c; i++) if (sq[i] > sq[best]) best = i;
        var mid = Vector3.zero;
        for (int i = 0; i < c; i++) if (grp[i] == best) { var h = holeBuf[i]; mid += new Vector3(h.x, h.y, h.z) * (h.w * h.w / Math.Max(sq[best], 1e-8f)); }
        float wide = 2f * MathF.Sqrt(sq[best]), lost = 0f;
        try { lost = b.Injuries.SkullLost; } catch { }
        float k1 = 1f / MathF.Sqrt(Math.Max(amount, 0.05f));
        bool goes = wide >= organNeeds[0] * k1 || (wide >= BrainTwiceNeed * k1 && s.HeadHits >= 2) || lost >= 0.35f;
        if (Settings.DebugLog.Value && headLogs < 24)
        {
            headLogs++;
            Plugin.L.LogInfo($"Sanguine: body {id}'s skull open {wide * 100f:0.#} cm across ({c} holes, hit {s.HeadHits}x, {lost * 100f:0}% of it lost): " +
                             (goes ? "the brain comes out" : $"the brain stays in (needs {organNeeds[0] * k1 * 100f:0.#} cm, or {BrainTwiceNeed * k1 * 100f:0.#} cm and two hits)"));
        }
        if (!goes) return;
        var head = b.Head;
        if (head == null) return;
        BrainPose(b, head, out Vector3 at, out _, out Vector3 up, out _);
        Vector3 at2 = at + up * 0.085f, dir = up;
        float off = 0.07f;                                    // (the skull lies ~8.5 cm from the brain's middle)
        for (int way = 0; way < 3 && wide > 0.04f; way++)
        {
            try
            {
                var w = PartPoint(head, mid, way);
                float e = MathF.Abs((w - at).magnitude - 0.085f);
                if (!IsFiniteV(w) || !(e < off)) continue;
                off = e;
                at2 = w;
                dir = w - at;
            }
            catch { /* the next way */ }
        }
        if (dir.sqrMagnitude < 1e-5f) dir = up;
        AskBrain(b, s, id, head, at, Unit(dir), (at2 - at).magnitude, wide * 0.5f, 0.15f, now + 0.1f + 0.35f * Rand(), $"his skull was open {wide * 100f:0} cm wide");
    }

    private bool AskBrain(RagdollBody b, Insides s, int id, HitZone head, Vector3 brain, Vector3 dir, float depth, float hole, float push, float at, string why)
    {
        if (StrengthLink.HasBrain(id)) { s.Taken |= 1; return false; }
        s.Taken |= 1 << (int)OrganKind.Brain;
        StrengthLink.TakeBrain(id);
        var part = head.transform;
        var p = brain + dir * Math.Clamp(depth, 0.06f, 0.11f);
        organAsks.Add(new OrganAsk
        {
            B = b, Body = b.Pointer, Id = id, Kind = OrganKind.Brain, At = at, Since = at, Part = part,
            LocP = part.InverseTransformPoint(p), LocN = (Vector3)part.InverseTransformPoint(p + dir * 0.1f) - part.InverseTransformPoint(p),
            Hole = Math.Clamp(hole * 0.95f, 0.04f, 0.075f), Curve = 0.088f, Push = push, Why = why
        });
        return true;
    }

    private readonly List<(Vector3 P, Vector3 N, float R, int Part, int I)> trunkBuf = new();
    private readonly Dictionary<int, HitZone> zoneBuf = new();

    private void LookIntoTrunk(RagdollBody b, HumanoidTissue t, Insides s, int id, bool known, float amount, float now)
    {
        var items = GameWounds.Of(t);
        if (!items.There) return;
        int n = Math.Min(items.Count, 256);
        float sum = 0f;
        trunkBuf.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = items[i];
            float r = c.Radius;
            if (r > 0.0015f && r < 0.4f && !IsQuiet(id, c.Rest)) r = RealSize(id, c.Rest, r);      // (as the game made it: FlowCore.Open.Dent.cs)
            if (r > 0.004f && UnderPeel(id, c.Rest)) r = 0.004f;      // (only his skin peeled off there)
            if (!(r > 0.006f && r < 0.4f)) continue;
            sum += r;
            if (c.Twin) continue;                             // the same wound on the next part over
            trunkBuf.Add((c.Rest, c.Normal, r, c.Part, i));
        }
        if (Math.Abs(sum - s.WoundSum) > 0.0005f)
        {
            bool grew = sum > s.WoundSum;
            s.WoundSum = sum;
            if (known)                                        // (wounds he came with are left alone)
            {
                FindOpenings(b, s, items, amount);
                if (grew && s.DueAt <= 0f) s.DueAt = now + 0.12f;      // (one hit's wounds may grow over a few looks)
            }
        }
        // (turned over since: now it can fall out)
        if (s.WaitPart is not null && s.DueAt <= 0f && now >= s.WaitAt)
        {
            s.WaitAt = now + 0.4f;
            if (s.WaitPart == null || s.WaitPart.WasCollected) s.WaitPart = null;
            else
            {
                Vector3 wp = s.WaitPart.TransformPoint(s.WaitP), wn = (Vector3)s.WaitPart.TransformPoint(s.WaitP + s.WaitN) - wp;
                if (Unit(wn).y < FallsBelow - 0.05f && !Pressed(b, wp, Unit(wn), s.WaitR, out _)) { s.WaitPart = null; s.DueAt = now; }
            }
        }
        if (s.DueAt <= 0f || now < s.DueAt || now < s.NextAt) return;
        if (s.Openings.Count == 0) { s.DueAt = 0f; return; }
        LookBehindOpenings(b, s, id, amount, now);
    }
    // An organ falls out, it doesn't climb out (owner: with him on his back it "pushes itself out"): only through a wound
    // that faces less up than this (the wound's way out, y), and how much his insides press on it there (0..1).
    private const float FallsBelow = 0.22f;
    private static float Falls(Vector3 outward) => Math.Clamp((0.34f - outward.y) / 0.70f, 0f, 1f);

    // Nor through one that lies against something (owner: shot in the front, he fell on his back and the lungs and the
    // liver came out of the exit wounds in his back, into the floor under him: "they clip out the back"). Rays from 4 cm
    // inside him at the wound (from there a ray started under a floor he sinks into a little still finds it), out along
    // it: 3 of 5 meeting the floor, a wall or another body within 6.5 cm of his skin = pressed shut. His own parts don't
    // count (an arm over it is moved aside); what lies behind one does.
    private int organsPressedSinceLog;
    private readonly HashSet<IntPtr> hisParts = new();
    private bool Pressed(RagdollBody b, Vector3 p, Vector3 n, float r, out string on)
    {
        on = null;
        int mask = SurfacesMask(), bl = BloodDroplets.BodyLayer;
        if (bl > 0 && bl < 32) mask |= 1 << bl;
        hisParts.Clear();
        try
        {
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                if (z.Shape != null) hisParts.Add(z.Shape.Pointer);
                int w = 0;
                for (var q = z.Piece; q != null && w < 12; q = q.Next, w++) if (q.Shape != null) hisParts.Add(q.Shape.Pointer);
            }
        }
        catch { }
        var u = Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        var v = Cross(n, u);
        float side = Math.Clamp(r * 0.6f, 0.015f, 0.06f), reach = 0.04f + 0.065f;
        int met = 0;
        for (int i = 0; i < 5; i++)
        {
            var off = i == 0 ? Vector3.zero : (i == 1 ? u : i == 2 ? u * -1f : i == 3 ? v : v * -1f) * side;
            var from = p + off - n * 0.04f;
            float left = reach;
            for (int tries = 0; tries < 3; tries++)
            {
                if (!Physics.Raycast(from, n, out RaycastHit hit, left, mask, QueryTriggerInteraction.Ignore)) break;
                var col = hit.collider;
                if (col != null && hisParts.Contains(col.Pointer))
                {
                    float went = hit.distance + 0.005f;
                    from = from + n * went;
                    left -= went;
                    if (left <= 0.005f) break;
                    continue;
                }
                met++;
                if (on == null) { try { on = col != null ? $"'{col.name}'" : "something"; } catch { on = "something"; } }
                break;
            }
            if (i == 2 && met == 0) return false;           // (neither the middle nor one side: open)
        }
        return met >= 3;
    }

    // Wounds in his trunk that touch, counted as one opening (as the roots of their areas add up).
    private void FindOpenings(RagdollBody b, Insides s, GameWounds items, float amount)
    {
        s.Openings.Clear();
        zoneBuf.Clear();
        float least = 0.084f / MathF.Sqrt(Math.Max(amount, 0.05f));
        trunkBuf.Sort((x, y) => y.R.CompareTo(x.R));
        while (trunkBuf.Count > 0 && s.Openings.Count < 6)
        {
            var big = trunkBuf[0];
            trunkBuf.RemoveAt(0);
            float sq = big.R * big.R, r = big.R;
            var mid = big.P * sq;
            var nor = big.N * sq;
            int count = 1;
            for (bool more = true; more;)
            {
                more = false;
                for (int i = trunkBuf.Count - 1; i >= 0; i--)
                {
                    var q = trunkBuf[i];
                    float reach = (r + q.R) * 0.95f;
                    if ((q.P - mid * (1f / sq)).sqrMagnitude > reach * reach || Dot(q.N, big.N) < 0.2f) continue;
                    trunkBuf.RemoveAt(i);
                    sq += q.R * q.R;
                    mid += q.P * (q.R * q.R);
                    nor += q.N * (q.R * q.R);
                    r = MathF.Sqrt(sq);
                    count++;
                    more = true;
                }
            }
            if (2f * r < least && 2f * r < 0.06f) continue;
            if (!zoneBuf.TryGetValue(big.Part, out var zone)) zoneBuf[big.Part] = zone = ZoneFor(b, items[big.I]);
            if (zone == null) continue;
            var region = zone.Region;
            if (region != BodyRegion.Chest && region != BodyRegion.Pelvis) continue;
            mid = mid * (1f / sq);
            nor = Unit(nor);
            Vector3 p = HumanoidTissue.FromRest60(zone, mid), p2 = HumanoidTissue.FromRest60(zone, mid + nor * 0.05f);
            if (!IsFiniteV(p) || !IsFiniteV(p2) || (p2 - p).sqrMagnitude < 1e-8f) continue;
            var part = zone.transform;
            var lp = (Vector3)part.InverseTransformPoint(p);
            s.Openings.Add(new Opening { Part = part, LocP = lp, LocN = (Vector3)part.InverseTransformPoint(p + Unit(p2 - p) * 0.1f) - lp, R = r, Count = count, Region = region });
        }
    }

    private void Take(Insides s, int id, OrganKind k)
    {
        s.Taken |= 1 << (int)k;
        int m = ModelIndex(k);
        if (m != int.MinValue) StrengthLink.Take(id, m);
    }
    private bool ModelTaken(Insides s, int id, OrganKind k)
    {
        int m = ModelIndex(k);
        if (m == int.MinValue || !StrengthLink.Has(id, m)) return false;
        s.Taken |= 1 << (int)k;                              // CARL Strength has it already (torn out by hand)
        return true;
    }
    internal static IEnumerable<int> OrganModels()
    {
        yield return -1;
        foreach (var o in self.organPlaces) if (o != null && o.Model >= 0) yield return o.Model;
    }
    private int ModelIndex(OrganKind k)                      // as CARL Strength counts them: the game's model, the heart -1
        => k == OrganKind.Heart ? -1 : organPlaces[(int)k] is OrganPlace o && o.Model >= 0 ? o.Model : int.MinValue;

    // ================================================================ cut right through

    private void WatchCuts(float now)
    {
        if (cutsBroken) return;
        try
        {
            var own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                int id = b.Id;
                var s = InsidesOf(id, out _);
                bool first = !s.CutsSeen;                     // cuts he came with are left alone
                s.CutsSeen = true;
                var slices = HumanoidCut.Of(b)?.Slices;
                int n = slices != null ? slices.Count : 0;
                for (int i = 0; i < n; i++)
                {
                    var c = slices[i];
                    if (c == null || s.Slices.Contains(c.Id)) continue;
                    var part = c.Part;
                    if (part == null) continue;
                    var region = part.Region;
                    bool head = region == BodyRegion.Head;
                    if (!head && region != BodyRegion.Chest && region != BodyRegion.Pelvis) { s.Slices.Add(c.Id); continue; }
                    if (!(c.Split || c.Detached || c.CutShare >= 0.9f)) { if (head && !first) PartCut(b, part, id, c, now); continue; }
                    s.Slices.Add(c.Id);
                    if (first) continue;
                    SlicePlane(c, part, out Vector3 cp, out Vector3 cn);
                    if (head) HeadCut(b, part, cp, cn, "his head cut through");
                    else if (OrgansOn || OwnBowels) SpillAtCut(b, s, id, cp, cn, $"cut through his {region}", now);
                }
                if (s.InTwo || organFrame % 7 != 0) continue;
                // in two at the waist
                var sites = HumanoidSever.For(b)?.Sites;
                int m = sites != null ? sites.Count : 0;
                for (int i = 0; i < m && !s.InTwo; i++)
                {
                    var q = sites[i];
                    if (q == null || !q.Separated) continue;
                    HitZone z1 = q.First, z2 = q.Stump;
                    if (z1 == null || z2 == null) continue;
                    BodyRegion r1 = z1.Region, r2 = z2.Region;
                    if (!((r1 == BodyRegion.Chest && r2 == BodyRegion.Pelvis) || (r1 == BodyRegion.Pelvis && r2 == BodyRegion.Chest))) continue;
                    s.InTwo = true;
                    if (first || !(OrgansOn || OwnBowels) || !Trunk(b, out var f)) continue;
                    SpillAtCut(b, s, id, f.Chest + (f.Pelvis - f.Chest) * 0.6f, f.Up, "in two at the waist", now);
                }
            }
            organFrame++;
        }
        catch (Exception e)
        {
            cutsBroken = true;
            Plugin.L.LogWarning($"Sanguine: can't follow the game's cuts (organs only fall out of wounds): {e.Message}");
        }
    }
    private int organFrame;

    // called by CARL Strength's own cut (StrengthLink), before it looks for organs at it
    internal static void CutOpen(RagdollBody b, Vector3 p, Vector3 n, string why)
    {
        if (!(OrgansOn || OwnBowels) || b == null || b.WasCollected || b.Pointer == self.OwnBody()) return;
        int id = b.Id;
        self.SpillAtCut(b, self.InsidesOf(id, out _), id, p, n, why, Time.time);
    }

    // What lies at the cut slides out of it: the liver, stomach and spleen, sometimes a kidney. The heart and
    // lungs are held in the chest (owner, of CARL Strength's).
    private void SpillAtCut(RagdollBody b, Insides s, int id, Vector3 p, Vector3 n, string why, float now)
    {
        if (n.sqrMagnitude < 1e-6f || !Trunk(b, out var f)) return;
        n = Unit(n);
        try { BowelsAtCut(b, id, p, n, why, now); } catch (Exception e) { HpSay($"intestines at a cut: {e.Message}"); }
        if (!OrgansOn) return;
        float along = MathF.Abs(Dot(f.Up, n)) < 0.5f ? 0.45f : 0.3f;        // down through him, or across
        string fell = null;
        int count = 0;
        foreach (var kind in new[] { OrganKind.Stomach, OrganKind.Liver, OrganKind.Spleen, OrganKind.KidneyL, OrganKind.KidneyR })
        {
            int k = (int)kind;
            if (s.Has(kind) || organMeshes[k] == null || ModelTaken(s, id, kind)) continue;
            var at = OrganAt(b, kind, f);
            float d = Dot(at - p, n);
            var on = at - n * d;
            if (MathF.Abs(d) > organShapes[k].Radius * 0.8f + 0.05f || (on - p).sqrMagnitude > along * along) continue;
            if (k >= (int)OrganKind.KidneyL && kind != OrganKind.Spleen && Rand() > 0.3f) continue;
            if (Rand() < 0.15f) continue;                     // now and then one holds
            if (MathF.Abs(d) < organShapes[k].Radius * 0.4f) s.Wear[k] = Math.Min(0.95f, s.Wear[k] + 0.3f + 0.45f * Rand());      // the cut went through it
            // out of the half it lies in
            bool chestSide = Dot(f.Chest - p, n) >= 0f == d >= 0f, pelvisSide = Dot(f.Pelvis - p, n) >= 0f == d >= 0f;
            var part = chestSide != pelvisSide ? (chestSide ? f.ChestT : f.PelvisT) : (at - f.Chest).sqrMagnitude < (at - f.Pelvis).sqrMagnitude ? f.ChestT : f.PelvisT;
            var o = d >= 0f ? n * -1f : n;
            Take(s, id, kind);
            var lp = (Vector3)part.InverseTransformPoint(on);
            organAsks.Add(new OrganAsk
            {
                B = b, Body = b.Pointer, Id = id, Kind = kind, At = now + 0.05f + count * 0.22f + 0.25f * Rand(), Since = now, Part = part,
                LocP = lp, LocN = (Vector3)part.InverseTransformPoint(on + o * 0.1f) - lp, Hole = 0.12f, Curve = 0f, Push = 0.22f, Why = why
            });
            fell += (fell == null ? "" : ", ") + OrganShapes.Name(kind);
            count++;
        }
        if (count == 0 && now - s.CutAt < 1.5f) return;       // the same cut, seen by CARL Strength too
        s.CutAt = now;
        gutCutsSinceLog++;
        if (Settings.DebugLog.Value && organLogs < 60) Plugin.L.LogInfo($"Sanguine: body {id} {why}: {(fell != null ? "out of the cut come " + fell : "no loose organs at the cut")}");
    }

    // CARL Strength would let his brain out (a stomped, crushed or struck head): Sanguine's comes out instead
    internal static bool TakeBrain(RagdollBody b, Vector3 dir, float k, bool pulp, string why)
    {
        if (!OrgansOn || b == null || b.WasCollected || self.organMeshes[0] == null) return false;
        var s = self.InsidesOf(b.Id, out _);
        if (s.Has(OrganKind.Brain)) return true;
        var head = b.Head;
        if (head == null) return false;
        int id = b.Id;
        float now = Time.time;
        BrainPose(b, head, out Vector3 at, out _, out Vector3 up, out _);
        if (!(dir.sqrMagnitude > 1e-5f)) dir = up;
        dir = Unit(dir);
        s.Taken |= 1 << (int)OrganKind.Brain;
        if (pulp)
        {
            StrengthLink.TakeBrain(id);
            // crushed: it comes out in pieces
            for (int i = 0; i < 12; i++)
                self.Throw(at + self.RandomDir() * 0.05f, (self.RandomDir() * 0.9f + dir * 0.6f + up * 0.4f) * (0.5f + 1.5f * self.Rand()) * Math.Clamp(k, 0.7f, 1.6f),
                           0.008f + 0.016f * self.Rand(), 1, b.Pointer, id, now);
            self.JellySpill(b.Pointer, id, at, Unit(dir + up * 0.5f), (int)(2.5f * JellyK + self.Rand()), 1f, Math.Clamp(k, 0.6f, 1.4f), now);
            self.TellGame(b, OrganKind.Brain, dir);
            self.SpurtSound(at, 0.9f);
            return true;
        }
        s.Taken &= ~(1 << (int)OrganKind.Brain);
        return self.AskBrain(b, s, id, head, at, dir, 0.085f, 0.06f, 0.15f * Math.Clamp(k, 0.8f, 1.8f), now + 0.05f, why);
    }

    // ================================================================ out it comes

    private void ComeOut(OrganAsk a, float now)
    {
        int k = (int)a.Kind;
        if (!Settings.GoreOn || organShapes[k] == null || organMeshes[k] == null || a.B == null || a.B.WasCollected || a.Part == null || a.B.Id != a.Id) return;
        Vector3 p = a.Part.TransformPoint(a.LocP), n = (Vector3)a.Part.TransformPoint(a.LocP + a.LocN) - p;
        if (!IsFiniteV(p) || n.sqrMagnitude < 1e-8f) return;
        n = Unit(n);
        // how wrecked the shots left it
        float wear = InsidesOf(a.Id, out _).Wear[k];
        // (he fell on it meanwhile: not even bits get out there)
        if (a.Squeeze <= 0f && a.Kind != OrganKind.Brain && wear >= 1f && n.y <= FallsBelow && Pressed(a.B, p, n, a.Hole, out _))
        {
            if (now - a.Since > 90f) return;
            a.At = now + 0.25f;
            organAsks.Add(a);
            return;
        }
        if (wear >= 1f)
        {
            if (a.Kind == OrganKind.Brain) TellGame(a.B, a.Kind, n);
            PulpOut(a, p, n, now);
            return;
        }
        // (he turned meanwhile, or lies with that cut up or on it: it stays in until it would fall)
        if (a.Squeeze <= 0f && a.Kind != OrganKind.Brain && (n.y > FallsBelow || Pressed(a.B, p, n, a.Hole, out _)))
        {
            if (now - a.Since > 90f) return;
            a.At = now + 0.25f;
            organAsks.Add(a);
            return;
        }
        // one at a time through one hole
        foreach (var o in guts)
        {
            if (a.Squeeze > 0f) break;
            if (o.Id != a.Id || !o.InWound || o.Parked || o.Jelly || (o.P - p).sqrMagnitude > 0.16f * 0.16f || now - a.Since > 5f) continue;
            a.At = now + 0.1f;
            organAsks.Add(a);
            return;
        }
        int slot = SlotFor(a.Kind, wear >= ShreddedAt ? 2 : wear >= TornAt ? 1 : 0);
        var shape = organShapes[slot];
        var mesh = organMeshes[slot];
        Vector3 at, ax, ay, az;
        if (a.Kind == OrganKind.Brain)
        {
            var head = a.B.Head;
            if (head == null) return;
            BrainPose(a.B, head, out at, out ax, out ay, out az);
        }
        else
        {
            if (!Trunk(a.B, out var f)) return;
            at = OrganAt(a.B, a.Kind, f);
            ax = f.Right; ay = f.Up; az = f.Fwd;
        }
        var mid = shape.Middle - organShapes[k].Middle;       // (what is left of it lies to one side)
        at = at + ax * mid.x + ay * mid.y + az * mid.z;
        var g = new Gut
        {
            Kind = a.Kind, Slot = slot, Hurt = Math.Min(wear, 0.9f) * 0.6f * organTough[k], Body = a.Body, Id = a.Id, Part = a.Part, Of = a.B, LocP = a.LocP, LocN = a.LocN, Radius = shape.Radius,
            Hole = a.Hole, DrawHole = a.Hole, Push = a.Push, Born = now, Seed = 20f * Rand(), Coat = 0.75f + 0.25f * Rand(),
            Bleed = organBlood[k], InWound = true, Dirty = true, LookAt = now + 6f
        };
        var t = Unit(MathF.Abs(n.y) < 0.9f ? Cross(n, Vector3.up) : Cross(n, Vector3.right));
        g.LocT = (Vector3)a.Part.InverseTransformPoint(p + t * 0.1f) - a.LocP;
        g.P = p; g.N = n; g.T = t;

        // from where it lies in him, just behind the wound
        var rel = at - p;
        float depth = -Dot(rel, n);
        var lat = rel + n * depth;
        depth = Math.Clamp(depth, shape.Radius * 0.45f, shape.Radius * 1.2f);
        float far = lat.magnitude, room = a.Curve > 0f ? Math.Max(0.015f, a.Curve - shape.Radius * 0.75f) : 0.2f;
        if (far > room) lat = lat * (room / far);
        var body = new SoftBody(shape.Points, shape.PointR) { Skin = shape.Skin };
        Tune(body, a.Kind);
        body.Place(p - n * depth + lat, ax, ay, az, Vector3.zero);
        body.RingP = p; body.RingN = n; body.RingR = a.Hole; body.RingC = a.Curve; body.RingPush = a.Push;
        // (111: squeezed out by a machine: already half out of the side that burst, moving out of it)
        if (a.Squeeze > 0f) body.Place(p + n * (shape.Radius * 0.75f), ax, ay, az, n * a.Squeeze + Vector3.down * 0.15f);
        g.B = body;
        g.PushAt = now;
        ShowGut(g, mesh);
        if (a.Squeeze > 0f) LetGut(g, 0, now, true);

        bool alive = false;
        try { alive = !a.B.Dead; } catch { }
        TellGame(a.B, a.Kind, n);
        if (a.Kind == OrganKind.Heart) g.BeatAt = now;
        ChunkSound(p, 0.45f, now);
        gutsOutSinceLog++;
        if (organsSeenOut.Length < 120) organsSeenOut += (organsSeenOut.Length > 0 ? ", " : "") + OrganShapes.Name(a.Kind);
        if (organLogs < 60)
        {
            organLogs++;
            Plugin.L.LogInfo($"Sanguine: body {a.Id}{(alive ? "" : " (dead)")}: the {OrganShapes.Name(a.Kind)} comes out{(slot >= OrganShapes.Kinds * 2 ? " shredded" : slot >= OrganShapes.Kinds ? " torn" : "")} ({a.Why}; through {a.Hole * 200f:0} cm, from {depth * 100f:0} cm in, facing {(n.y > 0.5f ? "up" : n.y < -0.5f ? "down" : "sideways")})");
        }
    }

    private void ShowGut(Gut g, Mesh mesh)
    {
        if (organRoot == null)
        {
            organRoot = new GameObject("CarlFlowOrgans");
            UnityEngine.Object.DontDestroyOnLoad(organRoot);
        }
        g.Go = new GameObject("CarlFlowOrgan");
        g.Go.transform.SetParent(organRoot.transform, false);
        var mf = new MeshFilter(g.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        g.Mr = new MeshRenderer(g.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mf.sharedMesh = mesh;
        g.Mf = mf;
        // (drawn once more after the holes, only in them: one lying in a hole showed only where it stood out of it)
        if (insideMat != null) { var two = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(2); two[0] = organMat; two[1] = insideMat; g.Mr.sharedMaterials = two; }
        else g.Mr.sharedMaterial = organMat;
        g.NoShade = g.Jelly || goreShadowsOff;
        g.Mr.shadowCastingMode = g.NoShade ? ShadowCastingMode.Off : ShadowCastingMode.On;   // (each shadowed lamp draws it again)
        g.Mr.receiveShadows = true;
        g.Mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        if (drawLayer >= 0) g.Go.layer = drawLayer;
        guts.Add(g);
        DrawGut(g);
    }

    // the game's side: its medical view, his breathing and his life follow
    private void TellGame(RagdollBody b, OrganKind kind, Vector3 outward)
    {
        if (kind == OrganKind.Brain)
        {
            try { var t = HumanoidTissue.Of(b); if (t != null) Brainless[t.Pointer] = b.Id; } catch { }
        }
        if (tellBroken || kind == OrganKind.Spleen) return;
        try
        {
            var inj = b.Injuries;
            if (inj == null) return;
            if (kind == OrganKind.Brain)
            {
                if (inj.BrainLost) return;
                inj.InjureBrain(BrainInjury.Destroyed, 1f);
                if (!inj.BrainLost) inj.BluntLostBrain(BrainInjury.Destroyed, 1f);
                return;
            }
            if (kind == OrganKind.Heart) { if (!inj.HeartGone) inj.DestroyHeart(); return; }
            var o = organPlaces[(int)kind];
            if (o == null) return;
            var atlas = HumanoidInjuries.Atlas;
            int told = -1;
            foreach (int i in o.Entries)
            {
                var e = atlas[i];
                var host = inj.AtlasPart(ref e);
                if (host == null) continue;
                inj.GoneHole(host, ref e, inj.AtlasPosed(i, e.Centre), host.transform.InverseTransformDirection(outward), 1f);
                int organ = HumanoidInjuries.AtlasOrgan(ref e);
                if (organ >= 0 && organ != told) { told = organ; inj.BluntOrgan(organ, 1f, 1f); }
                if (kind == OrganKind.LungL || kind == OrganKind.LungR)
                {
                    int side = e.Side;
                    var hit = inj.lungHit;
                    if (hit != null && side >= 0 && side < hit.Length) { inj.LungCollapse(side, 1f, 1f, 1f); hit[side] = true; }
                }
            }
        }
        catch (Exception e)
        {
            tellBroken = true;
            Plugin.L.LogWarning($"Sanguine: can't tell the game an organ is gone (it only shows): {e.Message}");
        }
    }

    // ================================================================ one organ, one frame

    private static int organMask;
    private static bool organNear;
    private static readonly SoftRay organRay = OrganRay;
    private static bool OrganRay(Vector3 from, Vector3 dir, float len, out Vector3 at, out Vector3 n)
    {
        if (organNear && Physics.Raycast(from, dir, out RaycastHit hit, len, organMask, QueryTriggerInteraction.Ignore))
        {
            at = SnowFloor(hit.point);
            n = hit.normal;
            return true;
        }
        at = n = default;
        return false;
    }

    private static bool WoundNow(Gut g, out Vector3 p, out Vector3 n, out Vector3 t)
    {
        p = n = t = default;
        try
        {
            if (g.Part == null || g.Part.WasCollected) return false;
            var m = g.Part.localToWorldMatrix;
            p = On(m, g.LocP);
            n = On(m, g.LocP + g.LocN) - p;
            t = On(m, g.LocP + g.LocT) - p;
            if (!IsFiniteV(p) || !(n.sqrMagnitude > 1e-10f)) return false;
            n = Unit(n);
            t = Unit(t - n * Dot(t, n));
            return IsFiniteV(n) && IsFiniteV(t);
        }
        catch { return false; }
    }
    private static Vector3 On(in Matrix4x4 m, Vector3 q)
        => new(m.m00 * q.x + m.m01 * q.y + m.m02 * q.z + m.m03, m.m10 * q.x + m.m11 * q.y + m.m12 * q.z + m.m13, m.m20 * q.x + m.m21 * q.y + m.m22 * q.z + m.m23);

    private static Vector3 Limit(Vector3 v, float most)
    {
        float m = v.magnitude;
        return m > most ? v * (most / m) : v;
    }

    private void StepGut(Gut g, float dt, float now)
    {
        var b = g.B;
        // the wound: it goes about with him
        if (g.Part != null)
        {
            if (WoundNow(g, out Vector3 p, out Vector3 n, out Vector3 t))
            {
                var vel = (p - g.P) / dt;
                if (vel.sqrMagnitude > 900f) vel = Vector3.zero;                 // he was put somewhere else
                vel = Vector3.Lerp(g.Vel, vel, 1f - MathF.Exp(-18f * dt));       // (the game moves him in steps)
                bool moved = (p - g.P).sqrMagnitude > 1e-9f || Dot(n, g.N) < 0.99999f || Dot(t, g.T) < 0.99999f;
                if (g.InWound)
                {
                    if (moved)
                    {
                        b.Carry(g.P, Cross(g.N, g.T), g.T, g.N, p, Cross(n, t), t, n, Limit((vel - g.Vel) * 0.7f, 2f));
                        if (g.Parked) b.Pose();
                        g.Dirty = true;
                        if (g.Parked && !g.Sit && (MathF.Abs(n.y - g.ParkUp) > 0.12f || (vel - g.Vel).sqrMagnitude > 0.4f)) g.Parked = false;
                    }
                    b.RingP = p; b.RingN = n; b.RingV = vel;
                }
                else if (b.LapR > 0f)
                {
                    b.LapP = p; b.LapN = n; b.LapV = vel;
                    float away = (b.C - p).sqrMagnitude;
                    if (moved && b.Asleep && vel.sqrMagnitude > 0.0025f && away < 0.35f * 0.35f) b.Wake();
                    if (away > 0.45f * 0.45f) b.LapR = 0f;
                }
                if (b.TieL > 0f) { b.TieP = p; b.TieV = vel; }
                g.P = p; g.N = n; g.T = t; g.Vel = vel;
            }
            else
            {
                if (g.InWound) LetGut(g, 0, now, false);
                b.LapR = b.TieL = g.DrawHole = 0f;
                g.Part = null;
                g.Dirty = true;
            }
        }
        if (g.InWound && g.Sit) SitHalf(g, dt, now);
        if (g.InWound && !g.Sit)
        {
            float age = now - g.PushAt;
            float falls = 1f;
            if (g.Kind != OrganKind.Brain && !g.Jelly)
            {
                // by its own weight: not at all where it faces up (then what isn't out yet sinks back in), nor where he
                // lies on it (then it is pushed back in: there is no room)
                falls = Falls(g.N);
                if (now >= g.PressAt || now < g.PressAt - 1f)
                {
                    g.PressAt = now + 0.25f;
                    bool was = g.Pressed;
                    g.Pressed = falls > 0f && g.Part != null && g.Of != null && !g.Of.WasCollected && Pressed(g.Of, g.P, g.N, g.Hole, out _);
                    if (g.Pressed && !was) organsPressedSinceLog++;
                }
                if (g.Pressed) falls = 0f;
                if (falls < 0.12f) g.PushAt = now;
                age = now - g.PushAt;
            }
            b.RingPush = Math.Min(g.Push * (0.8f + 0.5f * MathF.Sin(age * 8f + g.Seed)) + Math.Max(0f, age - 2.5f) * 0.12f, 0.9f) * falls;
            if (falls < 0.12f) b.RingPush = !g.Pressed && Dot(b.C - g.P, g.N) > 0.01f ? 0.10f : b.Deepest(out _) > -g.Radius * 1.6f ? -0.06f : 0f;
            if (age > 4f) b.RingR = Math.Min(b.RingR * (1f + 0.15f * dt), g.Hole * 1.7f);
            if (g.Parked && now > g.LookAt) { g.Parked = false; g.StuckFor = 2.5f; }
            if (!g.Parked && now >= g.DripAt) DripFromWound(g, now);
        }
        else if (g.DrawHole > 0f)
        {
            g.DrawHole *= 1f + dt * (g.Jelly ? 25f : 9f);          // (out of a bullet's hole: soon, else it is drawn out long as it drops)
            if (g.DrawHole > (g.Jelly ? 0.05f : 0.3f)) g.DrawHole = 0f;
            g.Dirty = true;
        }

        if (b.Asleep)
        {
            // still something under it?
            if (now >= g.LookAt) { g.LookAt = now + 0.35f; if (b.LeansOn != null ? b.Unsettled : !StillThere(b)) b.Wake(); }
        }
        else if (!g.Parked)
        {
            organMask = SurfacesMask();
            if (!g.InWound && now - g.FreeAt > 0.12f) { int bl = BloodDroplets.BodyLayer; if (bl > 0) organMask |= 1 << bl; }
            var speed = g.InWound ? b.Speed + g.Vel : b.Speed;
            organNear = Physics.CheckSphere(b.C, g.Radius * 1.35f + speed.magnitude * dt + 0.04f, organMask, QueryTriggerInteraction.Ignore);
            int steps = Math.Clamp((int)MathF.Ceiling(dt * 110f), 1, 5);
            b.HoldTime = dt;
            if (g.Jelly) StickJelly(g, now);
            for (int i = 0; i < steps; i++) b.Step(dt / steps, organRay);
            if (g.Jelly) WobbleJelly(g, dt);
            g.Dirty = true;
            if (!b.Sound() || b.C.y < -500f) { int at = guts.IndexOf(g); if (at >= 0) DropGut(at); return; }
            if (g.InWound)
            {
                float deep = b.Deepest(out int last);
                if (deep > 0.004f) LetGut(g, last, now, true);
                else if (b.Held) g.StuckFor = 0f;
                else if (b.Speed.sqrMagnitude < 0.025f * 0.025f)
                {
                    g.StuckFor += dt;
                    if (g.StuckFor > 4f) { g.Parked = true; g.ParkUp = g.N.y; g.LookAt = now + 7f; }       // he lies on it
                }
                else g.StuckFor = Math.Max(0f, g.StuckFor - dt);
            }
            TouchOfGut(g);
        }
        if (!g.InWound) GutBlood(g, dt, now);
        if (g.BeatAt > 0f) Beat(g, now);
        if (!g.InWound && g.Part != null && b.LapR <= 0f && b.TieL <= 0f && g.DrawHole <= 0f && !HasGoo(g)) g.Part = null;
    }

    private static bool StillThere(SoftBody b)
    {
        organMask = SurfacesMask();
        int bl = BloodDroplets.BodyLayer;
        if (bl > 0) organMask |= 1 << bl;
        organNear = true;
        int looked = 0;
        for (int i = 0; i < b.N && looked < 3; i++)
        {
            if (!b.TouchOf(i, out Vector3 n)) continue;
            looked++;
            float r = Math.Max(b.R[i] * b.Sink, 0.004f);
            if (!OrganRay(b.X[i], n * -1f, r + 0.012f, out Vector3 at, out _) || (b.X[i] - at).magnitude < r - 0.008f) return false;
        }
        return looked > 0;
    }

    // clear of the wound: it falls, or hangs on by a vessel for a moment, trailing slime
    private void LetGut(Gut g, int last, float now, bool whole)
    {
        var b = g.B;
        b.Release();
        g.InWound = g.Parked = false;
        g.FreeAt = now;
        g.TouchedAt = now - 1f;
        g.LookAt = now + 1f;
        if (!whole) return;
        b.LapP = g.P; b.LapN = g.N; b.LapV = g.Vel;
        b.LapR = g.Kind == OrganKind.Brain ? 0.10f : 0.17f;
        if (Rand() < 0.62f)
        {
            b.TieP = g.P; b.TieV = g.Vel; b.TieI = last;
            b.TieL = 0.05f + 0.15f * Rand();
            goo.Add(new Goo { G = g, I = last, A = 0f, R = 0.0038f + 0.002f * Rand(), L = b.TieL, Until = now + 0.35f + 1.9f * Rand(), Tie = true });
        }
        int strings = 3 + rng.Next(4);
        for (int i = 0; i < strings; i++)
            goo.Add(new Goo { G = g, I = rng.Next(b.N), A = Rand() * 6.283f, R = 0.0008f + 0.0014f * Rand(), L = 0.1f + 0.38f * Rand() * Rand(), Until = now + 0.5f + 2.5f * Rand() });
        // what was held back behind it
        int n = g.Jelly ? 2 + rng.Next(3) : 8 + rng.Next(7);
        for (int i = 0; i < n && FlyBudget(); i++)
            Droplets.Launch(g.P + g.N * 0.015f + InWoundPlane(g) * (g.Hole * 0.6f), g.Vel + g.N * (0.3f + 0.9f * Rand()) + RandomDir() * 0.35f, 0.003f + 0.004f * Rand(), BloodDroplets.Kind.Spurt, 0.2f + 0.6f * Rand());
        ChunkSound(g.P, 0.6f, now);
    }

    private Vector3 InWoundPlane(Gut g)
    {
        var d = RandomDir();
        return d - g.N * Dot(d, g.N);
    }

    // blood running out round it over the wound's lower lip
    private void DripFromWound(Gut g, float now)
    {
        g.DripAt = now + 0.025f + 0.05f * Rand();
        if (now - g.Born > 5f || !FlyBudget()) return;
        var down = new Vector3(0f, -1f, 0f);
        down = down - g.N * Dot(down, g.N);
        float m = down.magnitude;
        var lip = m > 0.2f ? down / m : InWoundPlane(g);
        lip = Unit(lip + InWoundPlane(g) * 0.5f);
        Droplets.Launch(g.P + lip * (g.Hole * 0.95f) + g.N * 0.012f, g.Vel + g.N * (0.15f + 0.35f * Rand()) + lip * 0.15f, 0.0025f + 0.0025f * Rand(),
                        BloodDroplets.Kind.Spurt, 0.12f + 0.25f * Rand(), 0x3A000000 + ((int)(g.Seed * 4000f) & 0xFFFFF));
    }

    // what it lies on now
    private static void TouchOfGut(Gut g)
    {
        var b = g.B;
        b.Planes(out Vector3 n0, out float d0, out Vector3 c0, out float r0, out Vector3 n1, out float d1, out Vector3 c1, out float r1);
        g.Pl0 = new Vector4(n0.x, n0.y, n0.z, d0);
        g.Pc0 = new Vector4(c0.x, c0.y, c0.z, r0);
        g.Pl1 = new Vector4(n1.x, n1.y, n1.z, d1);
        g.Pc1 = new Vector4(c1.x, c1.y, c1.z, r1);
        g.QR = r0;
        if (r0 <= 0f) return;
        g.QN = n0;
        g.Q = b.At + c0 - n0 * (Dot(c0, n0) - d0);
    }

    // the floor or wall really there (an organ may also lie on a body, which keeps its own blood)
    private static bool Solid(Vector3 q, Vector3 n, out Vector3 at, out Vector3 sn)
    {
        if (Physics.Raycast(q + n * 0.04f, n * -1f, out RaycastHit hit, 0.08f, SurfacesMask(), QueryTriggerInteraction.Ignore))
        {
            at = hit.point;
            sn = hit.normal;
            return true;
        }
        at = q;
        sn = n;
        return false;
    }

    private static float FrothOf(OrganKind k) => k == OrganKind.LungL || k == OrganKind.LungR ? 0.5f : 0f;

    // splats where it lands, smears where it slides, a pool where it lies
    private void GutBlood(Gut g, float dt, float now)
    {
        var b = g.B;
        if (g.QR <= 0f)
        {
            if (!b.Asleep) g.Air = b.Speed;
            g.Laying = false;
            // in the air or in a hand: it drips, less and less
            if (!b.Asleep && b.Touching == 0 && g.Bleed > 2f && now >= g.DripAt && now > g.FreeAt + 0.3f && FlyBudget())
            {
                g.DripAt = now + (0.1f + 0.25f * Rand()) * (1f + 14f / g.Bleed);
                float ml = 0.12f + 0.3f * Rand();
                g.Bleed -= ml;
                Droplets.Launch(b.Lowest(Vector3.up) + Vector3.up * 0.004f, b.Speed * 0.8f, 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, ml);
            }
            return;
        }
        float into = -Dot(g.Air, g.QN), since = now - g.TouchedAt;
        if (!b.Asleep) g.TouchedAt = now;
        g.Air = b.Speed;
        float keepOx = splatOx;
        splatOx = g.Kind == OrganKind.Heart ? 0.2f : -0.45f;                     // dark, venous
        try
        {
            if (since > 0.25f && into > 0.5f)
            {
                if (Solid(g.Q, g.QN, out Vector3 at, out Vector3 sn))
                {
                    float k = Math.Clamp(into / 4f, 0.12f, 1f), ml = g.Bleed * 0.3f * k;
                    g.Bleed -= ml;
                    g.OnFloor = sn.y > 0.55f;
                    if (g.OnFloor)
                    {
                        float left = ml;
                        if (into > 1.6f) left -= FallSplash(at, ml, into + 0.8f, Math.Min(g.QR * 0.5f, 0.05f), FrothOf(g.Kind));
                        Route(at, left, FrothOf(g.Kind), Math.Clamp(g.QR * 0.45f, 0.015f, 0.05f));
                    }
                    else if (sn.y > -0.4f && Settings.Blood(Settings.WallBlood))
                    {
                        var pl = PlaneFor(at, sn);
                        ml = Math.Min(ml, 2.5f);                              // (more ran down as one wide band)
                        if (pl != null)
                            for (int i = 0; i < 4; i++)
                                RouteWall(pl, at + pl.U * ((Rand() - 0.5f) * g.QR) + pl.V * ((Rand() - 0.5f) * g.QR), ml * 0.25f, FrothOf(g.Kind));
                    }
                    for (int i = 0; i < 2 + (int)(8f * k) && FlyBudget(); i++)
                    {
                        var side = RandomDir();
                        side = Unit(side - sn * Dot(side, sn));
                        Droplets.Launch(at + sn * 0.012f + side * (g.QR * 0.7f), (side * (0.5f + Rand()) + sn * (0.3f + 0.7f * Rand())) * (0.4f + 0.35f * into), 0.0015f + 0.002f * Rand(), BloodDroplets.Kind.Spray, 0.02f + 0.06f * Rand());
                    }
                    g.Last = at;
                    g.Dragged = 0f;
                    g.Laying = true;
                    g.OozeAt = now + 0.25f;
                }
                ChunkSound(g.Q, Math.Clamp(0.25f + g.Radius * 3f, 0.2f, 0.7f) * Math.Clamp(into / 3f, 0.3f, 1.4f), now);
            }
            else if (!b.Asleep)
            {
                float go = (g.Q - g.Last).magnitude;
                if (!g.Laying || go > 0.25f)
                {
                    if (Solid(g.Q, g.QN, out Vector3 at, out Vector3 sn)) { g.Last = at; g.Laying = true; g.OnFloor = sn.y > 0.55f; }
                }
                else if (go > 0.014f && (g.Bleed > 1f || g.Coat > 0.15f))
                {
                    if (Solid(g.Q, g.QN, out Vector3 at, out Vector3 sn))
                    {
                        g.OnFloor = sn.y > 0.55f;
                        DragGut(g, g.Last, at, sn);
                        g.Last = at;
                    }
                    else g.Laying = false;
                }
            }
            if (g.OnFloor && g.Laying && g.Bleed > 1f && now >= g.OozeAt)
            {
                g.OozeAt = now + 0.3f + 0.5f * Rand();
                float ml = g.Bleed * 0.07f;
                g.Bleed -= ml;
                float a = Rand() * 6.283f, r = g.QR * 0.55f * MathF.Sqrt(Rand());
                Route(new Vector3(g.Last.x + MathF.Cos(a) * r, g.Last.y, g.Last.z + MathF.Sin(a) * r), ml, FrothOf(g.Kind), 0.018f + 0.012f * Rand());
            }
        }
        finally { splatOx = keepOx; }
    }

    // What it wipes off as it slides: up to four thin streaks that wander, break off and start again, narrower
    // than the organ, fewer of them the farther it has slid (one even band as wide as the organ read as
    // a stroke of paint: owner, "too big ... and too solid"; then they ended after 30 cm: "only smear a tiny bit
    // before stopping"). Wet meat never wipes quite clean: a thin, broken trail goes on as long as it has a coat.
    private void DragGut(Gut g, Vector3 from, Vector3 to, Vector3 n)
    {
        var d = to - from;
        float go = d.magnitude;
        if (go < 1e-4f) return;
        bool floor = g.OnFloor;
        var pl = !floor && n.y > -0.4f && Settings.Blood(Settings.WallBlood) ? PlaneFor(to, n) : null;
        if (!floor && pl == null) return;
        var across = Cross(n, d / go);
        float was = g.Dragged;
        g.Dragged += go;
        float load = Math.Clamp(1.4f * g.Bleed / organBlood[(int)g.Kind], 0.45f, 1f) * (0.35f + 0.65f * MathF.Exp(-was / 0.8f));
        float half = Math.Clamp(Math.Min(g.QR * 0.4f, g.Radius * 0.27f), 0.007f, 0.022f), spent = 0f;
        for (int i = 0; i < 4; i++)
        {
            float s = g.Seed * 31f + i * 57.3f;
            float w = Along01(s + g.Dragged * 13f) - 0.42f - 0.14f * (1f - load);       // where it touches, and how hard
            if (w <= 0f) continue;
            float o0 = (i - 1.5f) * half + (Along01(s + 400f + was * 11f) - 0.5f) * half * 1.2f, o1 = (i - 1.5f) * half + (Along01(s + 400f + g.Dragged * 11f) - 0.5f) * half * 1.2f;
            float sigma = 0.0035f + 0.0040f * Along01(s + 800f + g.Dragged * 7f);
            float ml = go * sigma * 2.5f * (0.00022f * load * Math.Min(1f, 0.25f + w * 2.5f)) * 1e6f / Math.Max(0.05f, Settings.VolumeScale.Value);
            Vector3 a = from + across * o0, b = to + across * o1;
            if (floor) { SmearLine(a, b, ml, sigma); StainLine(a, b, 0.00005f * load, sigma * 1.4f); }
            else
            {
                // (mostly dry: the wet runs of streaks side by side joined into one lumpy band)
                WallStainLine(pl, Vector3.Lerp(a, b, 0.15f), Vector3.Lerp(a, b, 0.85f), 0.00004f * load * Math.Min(1f, 0.25f + w * 3f), sigma);
                if (w > 0.40f) RouteWallStreak(pl, a, b, ml * 0.45f, sigma * 0.8f);
            }
            spent += ml;
        }
        if (Rand() < 0.05f)                                  // a drop left behind, big enough to run
        {
            var at = to + across * ((Rand() - 0.5f) * 2f * half);
            if (floor) Route(at, 0.12f * load); else RouteWall(pl, at, 0.2f * load, FrothOf(g.Kind));
            spent += 0.15f * load;
        }
        g.Bleed -= Math.Min(spent, g.Bleed * 0.02f);
    }
    private static float Along01(float x)                    // smooth noise along a line, 0..1
    {
        float i = MathF.Floor(x), f = x - i;
        f = f * f * (3f - 2f * f);
        float a = Hash01((int)i), b = Hash01((int)i + 1);
        return a + (b - a) * f;
    }

    // a heart goes on twitching for a while, squirting what it has left
    private void Beat(Gut g, float now)
    {
        float age = now - g.BeatAt;
        if (age > 14f) { g.BeatAt = 0f; g.Dirty = true; return; }
        float was = Beats(age - Time.deltaTime), ph = Beats(age);
        g.Dirty = true;
        if (MathF.Floor(ph) == MathF.Floor(was) || g.InWound) return;
        g.B.Axes(out _, out Vector3 up, out _);               // its vessels are at the top
        g.B.Shove(g.B.C, g.Radius * 1.5f, (Vector3.up * 0.16f + RandomDir() * 0.08f) * (1f - age / 14f));
        if (g.Bleed < 4f) return;
        var mouth = g.B.At + up * (g.Radius * 0.85f);
        for (int i = 0; i < 4 && FlyBudget(); i++)
            Droplets.Launch(mouth, (up + RandomDir() * 0.25f) * ((0.9f + 0.5f * Rand()) * (1f - age / 18f)) + g.B.Speed, 0.002f + 0.002f * Rand(), BloodDroplets.Kind.Spurt, 0.25f, 0x3B000000 + (int)(g.Seed * 1000f) + (int)ph);
        g.Bleed -= 1f;
    }
    // beats so far: 1.5 a second at first, 0.4 in the end
    private static float Beats(float age) => age * (1.5f - 0.04f * age);
    private static float Squeeze(Gut g, float now)
    {
        float age = now - g.BeatAt;
        if (g.BeatAt <= 0f || age > 14f) return 0f;
        float ph = Beats(age);
        ph -= MathF.Floor(ph);
        float a = ph / 0.12f - 1f, c = (ph - 0.26f) / 0.12f - 1f;            // lub-dub
        return (MathF.Exp(-a * a * 2f) * 0.6f + MathF.Exp(-c * c * 2f)) * (1f - age / 14f);
    }

    // ================================================================ things acting on them

    private void HitGuts(float now)
    {
        var hits = GameHooks.OrganHits;
        if (hits.Count > 0 && CameraPos(out Vector3 cam))
        {
            float e = BulletSplashK() / 1.7f;                 // 1 = a 9 mm round, 2 = a rifle's; a pellet ~0.6
            foreach (var mark in hits)
            {
                Vector3 h = mark;
                var d = h - cam;
                float len = d.magnitude;
                if (len < 0.15f) continue;
                d = d / len;
                Gut best = null;
                float bt = float.MaxValue;
                Vector3 bq = h;
                foreach (var g in guts)
                {
                    if (now - g.Born < 0.3f) continue;        // the shot that opened him
                    float r = g.Radius * 0.72f, t = Math.Clamp(Dot(g.B.C - cam, d), 0f, len);
                    var q = cam + d * t;
                    bool through = (g.B.C - q).sqrMagnitude < r * r;
                    if (!through && (g.B.C - h).sqrMagnitude > r * r * 1.3f) continue;
                    if (t < bt) { bt = t; best = g; bq = through ? q : h; }
                }
                if (best == null) continue;
                gutsShotSinceLog++;
                Unsit(best, now);
                best.Parked = false;
                best.Hurt += 0.5f * MathF.Pow(e, 1.3f);
                best.B.Shove(bq, 0.06f + best.Radius * 0.6f, d * (1.5f * e) + Vector3.up * (0.7f * e));
                best.Coat = Math.Min(1f, best.Coat + 0.2f);
                for (int i = 0; i < 4 + (int)(4f * e) && FlyBudget(); i++)
                    Droplets.Launch(bq, (d * 0.6f + RandomDir()) * (0.8f + 1.8f * Rand()), 0.0015f + 0.0025f * Rand(), BloodDroplets.Kind.Spray, 0.05f + 0.1f * Rand());
                ChunkSound(bq, 0.5f, now);
                HurtGut(best, d, Math.Clamp(e, 0.8f, 1.8f), now);
            }
        }
        hits.Clear();
        foreach (var at in organBlasts)
            for (int i = guts.Count - 1; i >= 0; i--)
            {
                var g = guts[i];
                if (now - g.Born < 0.3f) continue;
                var d = g.B.C - at;
                float m = d.magnitude;
                if (m > 4f) continue;
                d = m > 0.05f ? d / m : Vector3.up;
                float v = Math.Min(7f / (m + 0.4f), 9f);
                Unsit(g, now);
                g.Parked = false;
                g.B.Shove(g.B.C, g.Radius * 3f, d * v + Vector3.up * (v * 0.45f));
                g.Hurt += 2.2f / (m + 0.25f);
                HurtGut(g, Unit(d + Vector3.up * 0.5f), Math.Min(v * 0.3f, 2f), now);
            }
        organBlasts.Clear();
    }

    // shot or blown to pieces
    private void BurstGut(Gut g, Vector3 dir, float k, float now)
    {
        int at = guts.IndexOf(g);
        if (at < 0) return;
        if (g.Jelly) { BreakJelly(g, dir, k, now); return; }
        gutsBurstSinceLog++;
        var b = g.B;
        byte kind = g.Kind == OrganKind.Brain ? (byte)1 : (byte)0;
        var vel = g.InWound ? g.Vel : b.Speed;
        int n = 6 + (int)(g.Radius * 70f);
        for (int i = 0; i < n; i++)
        {
            var p = b.X[rng.Next(b.N)];
            var v = vel * 0.5f + (Unit(p - b.C + RandomDir() * 0.02f) * 0.9f + RandomDir() * 0.5f + dir * (0.4f + Rand()) + Vector3.up * 0.5f) * ((0.5f + 1.3f * Rand()) * k);
            Throw(p, v, 0.008f + 0.017f * Rand(), kind, g.Body, g.Id, now);
        }
        if (g.OnFloor && g.Laying)
        {
            float ml = g.Bleed * 0.5f;
            Route(g.Last, ml - FallSplash(g.Last, ml, 4f + k, 0.05f, 0f), FrothOf(g.Kind), 0.05f);
        }
        for (int i = 0; i < 18 && FlyBudget(); i++)
            Droplets.Launch(b.C + RandomDir() * (g.Radius * 0.5f), (RandomDir() + dir * 0.5f + Vector3.up * 0.3f) * ((0.8f + 2.2f * Rand()) * k), 0.0015f + 0.0035f * Rand(), BloodDroplets.Kind.Spray, 0.1f + 0.25f * Rand());
        SpurtSound(b.C, 0.95f);
        Vector3 mid = b.C;
        IntPtr body = g.Body;
        int id = g.Id;
        DropGut(at);
        if (kind == 1) JellySpill(body, id, mid, Unit(dir + Vector3.up * 0.4f), (int)(3f * JellyK + Rand()), 0.8f, Math.Clamp(k, 0.5f, 1.2f), now);
    }

    // the player walking into them
    private void KickGuts(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) { organCamKnown = false; return; }
        var v = organCamKnown ? (cam - organCam) / dt : Vector3.zero;
        organCam = cam;
        if (!organCamKnown) { organCamKnown = true; return; }
        v.y = 0f;
        float speed = v.magnitude;
        if (speed < 0.5f || speed > 20f) return;
        foreach (var g in guts)
        {
            if (g.InWound || g.B.Held || now < g.KickAt) continue;
            float below = cam.y - g.B.C.y, dx = g.B.C.x - cam.x, dz = g.B.C.z - cam.z, r = 0.1f + g.Radius * 0.75f;
            if (below < 0.5f || below > 2.4f || dx * dx + dz * dz > r * r) continue;
            g.KickAt = now + 0.22f;
            gutsKickedSinceLog++;
            float k = Math.Min(speed, 5f) / speed;
            g.B.Shove(new Vector3(cam.x, g.B.C.y - 0.02f, cam.z), 0.1f + g.Radius, v * (0.75f * k) + Vector3.up * (0.22f * speed * k));
            ChunkSound(g.Q, 0.2f + 0.05f * Math.Min(speed, 5f), now);
        }
    }

    // the mop, or the rinse's jet (wash > 0: blood comes off it)
    private void PushGuts(Vector3 at, float r, Vector3 v, float wash)
    {
        if (bowels.Count > 0) PushBowels(at, r, v, wash);
        foreach (var g in guts)
        {
            if (g.InWound || g.B.Held) continue;
            var d = g.B.C - at;
            float reach = r + g.Radius * 0.6f;
            if (MathF.Abs(d.y) > 0.22f || d.x * d.x + d.z * d.z > reach * reach) continue;
            if (v.sqrMagnitude > 0.01f) g.B.Sweep(at, r + 0.05f, Limit(v, 2.2f), 0.35f);
            if (wash > 0f && g.Coat > 0.06f) { g.Coat = Math.Max(0.06f, g.Coat - wash); g.Bleed *= 1f - 0.5f * wash; g.Dirty = true; }
        }
    }

    // ================================================================ strings of slime, and the last vessel

    private bool HasGoo(Gut g)
    {
        foreach (var s in goo) if (s.G == g) return true;
        return false;
    }

    private static void GooEnds(in Goo s, out Vector3 a, out Vector3 b)
    {
        var g = s.G;
        a = s.Tie ? g.P - g.N * 0.01f : g.P + (g.T * MathF.Cos(s.A) + Cross(g.N, g.T) * MathF.Sin(s.A)) * (g.Hole * 0.85f);
        b = g.B.X[s.I];
        var d = a - b;
        float m = d.magnitude;
        if (m > 1e-4f) b = b + d * (Math.Min(g.B.R[s.I] * 0.8f, m * 0.9f) / m);
    }

    private void StepGoo(float now)
    {
        for (int i = goo.Count - 1; i >= 0; i--)
        {
            var s = goo[i];
            if (s.G.Go == null || s.G.Part == null) { s.G.B.TieL = 0f; goo.RemoveAt(i); continue; }
            GooEnds(s, out Vector3 a, out Vector3 b);
            float len = (a - b).magnitude;
            if (s.Tie && s.G.B.Held && len > s.L * 0.9f) { s.Until = Math.Min(s.Until, now + 0.2f); goo[i] = s; }      // pulled off
            if (now < s.Until && len < (s.Tie ? s.L * 1.6f + 0.05f : s.L)) continue;
            if (s.Tie) { s.G.B.TieL = 0f; ChunkSound(a, 0.35f, now); }
            goo.RemoveAt(i);
            gooSnappedSinceLog++;
            if (len > 1f) continue;
            // it snaps into a few drops
            int n = (s.Tie ? 5 : 1) + (int)(len / 0.07f);
            for (int q = 0; q < n && FlyBudget(); q++)
                Droplets.Launch(Vector3.Lerp(a, b, (q + Rand()) / n), RandomDir() * (s.Tie ? 0.5f : 0.15f), Math.Clamp(s.R * 1.6f, 0.0018f, 0.005f), BloodDroplets.Kind.Drip, s.Tie ? 0.4f : 0.06f);
        }
    }

    private const int GooParts = 6;
    private int GooQuads => goo.Count * GooParts;

    // drawn in the drops' mesh, as the streams are: camera-facing bands shaded round
    private int AddGoo(Vector3 cam, int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        foreach (var s in goo)
        {
            GooEnds(s, out Vector3 a, out Vector3 b);
            float len = (b - a).magnitude;
            if (len < 0.004f || len > 1f) continue;
            float loose = Math.Max(0f, s.L * 0.45f - len);                       // hangs through while it is slack
            float sag = Math.Min(MathF.Sqrt(0.375f * len * loose), 0.05f);
            float r = s.R * MathF.Sqrt(Math.Min(1f, 0.06f / Math.Max(len, 0.01f)) * 0.8f + 0.2f);
            var from = a;
            for (int k = 1; k <= GooParts && drawn < dropCap; k++)
            {
                float t = k / (float)GooParts, mid = t - 0.5f / GooParts;
                var to = Vector3.Lerp(a, b, t);
                to.y -= sag * 4f * t * (1f - t);
                float w = r * (0.65f + 1.1f * (2f * mid - 1f) * (2f * mid - 1f));     // thinnest in the middle
                var c = (from + to) * 0.5f;
                var e = to - from;
                from = to;
                var n = cam - c;
                float dist = n.magnitude;
                if (dist < 0.03f) continue;
                n = n / dist;
                var x = e - n * Dot(e, n);
                float la = x.magnitude;
                if (la < 1e-5f) continue;
                x = x / la;
                var y = Cross(n, x);
                float half = Math.Max(w, dist * 0.0008f), thin = 1f - w / half, l = la * 0.54f;       // (pieces overlap a little)
                int o = drawn * 4;
                SetDropVertex(o,     c, x, y, -l, -half, n, 0f, -1f, -0.35f, thin);
                SetDropVertex(o + 1, c, x, y,  l, -half, n, 0f, -1f, -0.35f, thin);
                SetDropVertex(o + 2, c, x, y,  l,  half, n, 0f,  1f, -0.35f, thin);
                SetDropVertex(o + 3, c, x, y, -l,  half, n, 0f,  1f, -0.35f, thin);
                lx = Math.Min(lx, c.x - 0.1f); ly = Math.Min(ly, c.y - 0.1f); lz = Math.Min(lz, c.z - 0.1f);
                hx = Math.Max(hx, c.x + 0.1f); hy = Math.Max(hy, c.y + 0.1f); hz = Math.Max(hz, c.z + 0.1f);
                drawn++;
            }
        }
        return drawn;
    }

    // ================================================================ drawing

    private void DrawGut(Gut g)
    {
        g.Dirty = false;
        if (organIds == null)
        {
            var ids = new int[18];
            for (int i = 0; i < 9; i++) ids[i] = Id("_OrgM" + i);
            ids[9] = Id("_OrgPl0"); ids[10] = Id("_OrgPc0"); ids[11] = Id("_OrgPl1"); ids[12] = Id("_OrgPc1");
            ids[13] = Id("_OrgRing"); ids[14] = Id("_OrgRingN"); ids[15] = Id("_Organ"); ids[16] = Id("_Organ2"); ids[17] = Id("_OrgMid");
            organIds = ids;
        }
        organBlock ??= new MaterialPropertyBlock();
        var k = organBlock;
        var b = g.B;
        for (int i = 0; i < 9; i++) { var m = b.M[i]; k.SetVector(organIds[i], new Vector4(m.x, m.y, m.z, 0f)); }
        k.SetVector(organIds[9], g.Pl0);
        k.SetVector(organIds[10], g.Pc0);
        k.SetVector(organIds[11], g.Pl1);
        k.SetVector(organIds[12], g.Pc1);
        var p = g.P - b.At;
        k.SetVector(organIds[13], new Vector4(p.x, p.y, p.z, g.InWound ? b.RingR : g.DrawHole));
        k.SetVector(organIds[14], new Vector4(g.N.x, g.N.y, g.N.z, b.RingC));
        float t = Time.time;
        k.SetVector(organIds[15], new Vector4(g.Jelly ? 9f : (int)g.Kind, g.Seed, g.Born, g.Coat));
        k.SetVector(organIds[16], new Vector4(g.Jig * g.Radius * 0.085f, Squeeze(g, t), t % 100f, 0f));
        var mid = (g.Jelly ? g.Own.Middle : (g.Own ?? organShapes[g.Slot]).Middle - organShapes[(int)g.Kind].Middle) * 100f;
        k.SetVector(organIds[17], new Vector4(mid.x, mid.y, mid.z, 0f));
        LampBlock(k, g.Lit);
        g.Mr.SetPropertyBlock(k);
        g.Go.transform.position = b.At;
    }

    // newLevel: the bodies are others too, so what came out of whom is forgotten
    private void ClearOrgans(bool newLevel)
    {
        for (int i = guts.Count - 1; i >= 0; i--) DropGut(i);
        TakeBack();
        if (newLevel) ClearHollows();
        goo.Clear();
        organAsks.Clear();
        organBlasts.Clear();
        GameHooks.OrganHits.Clear();
        organCamKnown = false;
        OrgansOut = 0;
        if (!newLevel) return;
        insides.Clear();
        Brainless.Clear();
    }

    private string OrganStatus()
    {
        int wound = 0, awake = 0;
        foreach (var g in guts) { if (g.InWound && !g.Jelly) wound++; if (!g.B.Asleep && !g.Parked) awake++; }
        int made = 0;
        foreach (var m in organMeshes) if (m != null) made++;
        string s = organsBroken || organMat == null ? "organs can't run" :
            $"{JellyStatus()}, organs {guts.Count - JellyNow} ({wound} still in the wound, {awake} moving; came out {gutsOutSinceLog}{(organsSeenOut.Length > 0 ? ": " + organsSeenOut : "")}; cuts through the trunk {gutCutsSinceLog}, shot {gutsShotSinceLog}, torn {gutsTornSinceLog}, burst {gutsBurstSinceLog}, shot to pieces in him {organsWreckedSinceLog}, could have come out but held {organsHeldBackSinceLog}, kept in as the wound lay against something {organsPressedSinceLog}, touching each other {gutsMetSinceLog}x, {GripStatus()}, {HollowStatus()}, " +
            $"kicked {gutsKickedSinceLog}, strings snapped {gooSnappedSinceLog}, gone with their body {gutsGoneSinceLog}; shapes {made} of {OrganSlots}; CARL Strength {StrengthLink.State})";
        gutsOutSinceLog = gutCutsSinceLog = gutsShotSinceLog = gutsBurstSinceLog = gutsKickedSinceLog = gooSnappedSinceLog = gutsGoneSinceLog = gutsTornSinceLog = gutsMetSinceLog = organsWreckedSinceLog = organsHeldBackSinceLog = organsPressedSinceLog = 0;
        organsSeenOut = "";
        return s;
    }
}
