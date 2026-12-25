using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// "All blood is fluid" (setting AllBloodFluid, on by default). The game paints its own blood on
/// the level (spatter, mist, smears, runs, curtains, footprints) into two "blood canvases" of
/// batched decal meshes, LabEffects.canvas and LabEffects.speckles. Sanguine already gets the
/// blood behind most of those marks as fluid (drops landing, wall hits, pools spilling over), so
/// with this on, the batches on the level are hidden (those on bodies and props stay: the fluid
/// can't follow things that move) and the rest is fed into the fluid:
///  * mist (LabEffects.Mist / MistAt): sprayed as fine specks along rays, as the game does,
///  * smears of bleeding bodies dragged over floors and slid along walls (BloodShapes.Smear, which
///    draws every smear piece, and LabEffects.SmearEnd). The game's smear film is a few microns,
///    so it is laid much thicker (SmearFilm): wet bands on floors, and on walls thick enough in
///    places to run down in drips. Not LabEffects.SmearCut / SmearSegment / SmearLay: they pass a SmearPiece (a struct holding
///    a Collider) by ref, and a Harmony hook on such a method crashes the game,
///  * other characters' footprints (LabEffects.Footprint): drawn as Sanguine's shoe prints,
///  * drops the game only paints where they land (BloodShapes.Splat in LabEffects.LandOn, and
///    LabEffects.Deposit calls on floors that never reach BloodPools.Deposit) and prints of
///    bloody bodies pressed on floors (LabEffects.Print). Floor blood the fluid already got this
///    frame at the same spot is not fed twice (GameHooks.NoteFloorFed). SpatterAmount makes the
///    splats, spray and mist bigger and splashier, like the game's own exaggerated splatter.
/// Nothing is removed from the game: turned off, every hidden batch shows again. It needs fluid
/// on walls and ceilings (WallBlood, CeilingBlood), or those would be left with no blood at all.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool AllBloodActive =>
        Settings.Blood(Settings.AllBloodFluid) && Settings.Blood(Settings.WallBlood) && Settings.Blood(Settings.CeilingBlood);

    // ---- filled by the hooks (GameHooks), used up in the next update ----
    private struct MistShot { public Vector3 Origin, Axis; public float Spread, Reach; public int Rays, Blast; }      // Blast > 0: that many rays, whatever came before
    private struct GameSmear { public Vector3 A, B, N; public float Width, Ml, Mm; public bool FindFloor, Wall; }
    private struct OtherPrint { public Vector3 P, N, F; public float Length, Width, Side, Amount; }
    private struct GameSplat { public Vector3 P, U; public float D, Mm, Cover; }
    private struct GamePrint { public Vector3 P; public float Radius, Ml; }
    private static readonly List<MistShot> mists = new();
    private static readonly List<GameSmear> gameSmears = new();
    private static readonly List<OtherPrint> otherPrints = new();
    private static readonly List<GameSplat> gameSplats = new();
    private static readonly List<GamePrint> gamePrints = new();
    private static int loggedMists, loggedSmears;
    private static float smearBudget = SmearBudgetMax;              // ml the game's smears may still add
    private const float SmearBudgetMax = 40f, SmearBudgetPerSecond = 20f;
    private static float wallSmearBudget = WallSmearBudgetMax;      // the same on walls
    private const float WallSmearBudgetMax = 90f, WallSmearBudgetPerSecond = 45f;   // (0.6.4: were 40 / 20)
    private static int wallGameSmearsSinceLog, wallSmearMissesSinceLog, ceilingSmearsSinceLog;
    private static float wallGameSmearMlSinceLog;

    private static float SpatterBoost => Math.Clamp(Settings.SpatterAmount.Value, 0f, 4f);

    // ---- the game's own marks ----
    private bool marksHidden, marksBroken;
    private float marksSweepAt;
    private int marksSeenCanvas, marksSeenSpeckles;
    private int marksHiddenCount, marksKeptCount;

    private static int mistsSinceLog, mistSpecksSinceLog, gameSmearsSinceLog, otherPrintsSinceLog, splatsLaidSinceLog, printsLaidSinceLog;
    private static int dragMarksSinceLog, dragMarksWaitedSinceLog, dragMarksLostSinceLog;
    private struct PendingMark { public Vector3 A, B; public float Peak, Sigma, Until; }
    private static readonly List<PendingMark> pendingMarks = new();
    private static float gameSmearMlSinceLog;

    // =====================================================================
    //  From the hooks
    // =====================================================================

    // LabEffects.Mist / MistAt: a cone of fine blood mist (a headshot, an artery).
    internal static void QueueMist(Vector3 origin, Vector3 axis, float spread, int rays, float reach, float median, float density)
    {
        if (failed || !AllBloodActive || mists.Count >= 32) return;
        if (float.IsNaN(origin.x) || float.IsNaN(axis.x)) return;
        if (Settings.DebugLog.Value && loggedMists < 3)
        {
            loggedMists++;
            Plugin.L.LogInfo($"Sanguine: game mist at ({origin.x:0.##}, {origin.y:0.##}, {origin.z:0.##}), axis ({axis.x:0.##}, {axis.y:0.##}, {axis.z:0.##}), " +
                             $"spread {spread:0.###}, rays {rays}, reach {reach:0.##}, median {median:0.####}, density {density:0.###}");
        }
        mists.Add(new MistShot { Origin = origin, Axis = axis, Spread = spread, Rays = rays, Reach = reach });
    }

    // LabEffects.SmearEnd: a bleeding body dragged along the floor leaves a band of blood from
    // a to b, `width` wide, a film `mm` thick, plus `extraMl`.
    internal static void QueueSmear(Vector3 a, Vector3 b, Vector3 normal, Collider surface, float width, float mm, float extraMl)
    {
        if (failed || !AllBloodActive || gameSmears.Count >= 128) return;
        if (!WallSurfaceOk(surface)) return;                       // bodies, the player, things that move
        if (normal.y < 0.5f)
        {
            if (normal.y > -0.4f || Settings.Blood(Settings.CeilingBlood)) AddWallSmear(a, b, normal, width, mm, extraMl);
            return;
        }
        AddGameSmear(a, b, width, mm, extraMl, false);
    }

    // How thick a smear is laid (m): the game's film (a few microns) made a wet film you can see,
    // still thicker where the game's is; on walls thick enough in places to run (WallStick).
    private static float SmearFilm(float mm, bool wall)
    {
        float k = Math.Clamp(Settings.Blood(Settings.SmearCarry), 0f, 3f);
        float game = Math.Clamp(float.IsNaN(mm) ? 0f : mm, 0f, 2f);
        // (0.6.4: walls were x150, 0.45-1.5: spread over the band it was all soaked up as residue, a
        // flat dark stain with no liquid left on it; floors were x100, 0.2-1)
        return wall ? Math.Clamp(game * 220f, 0.8f, 2f) * 0.001f * k
                    : Math.Clamp(game * 130f, 0.3f, 1.2f) * 0.001f * k;
    }

    // BloodShapes.Smear: one piece of a smear, a quad from the edge fromL-fromR to toL-toR with a
    // film fromMm..toMm thick. It doesn't say what it is drawn on: lying flat, it is checked
    // for a floor underneath when it is laid (FindFloor).
    internal static void QueueShapeSmear(Vector3 fromL, Vector3 fromR, Vector3 toL, Vector3 toR, float fromMm, float toMm)
    {
        if (failed || !AllBloodActive || gameSmears.Count >= 128) return;
        var a = Mid(fromL, fromR);
        var b = Mid(toL, toR);
        var along = new Vector3(b.x - a.x, b.y - a.y, b.z - a.z);
        var across = new Vector3((fromR.x - fromL.x + toR.x - toL.x) * 0.5f, (fromR.y - fromL.y + toR.y - toL.y) * 0.5f,
                                 (fromR.z - fromL.z + toR.z - toL.z) * 0.5f);
        float width = MathF.Sqrt(Dot(across, across));
        var n = Cross(along, across);
        float nl = MathF.Sqrt(Dot(n, n));
        if (float.IsNaN(nl) || float.IsNaN(width)) return;
        if (nl > 1e-6f && MathF.Abs(n.y) / nl < 0.5f)
        {
            // upright: on a wall (which side it faces is found when it is laid)
            AddWallSmear(a, b, new Vector3(n.x / nl, n.y / nl, n.z / nl), width, (fromMm + toMm) * 0.5f, 0f);
            return;
        }
        AddGameSmear(a, b, width, (fromMm + toMm) * 0.5f, 0f, true);
    }

    private static void AddWallSmear(Vector3 a, Vector3 b, Vector3 n, float width, float mm, float extraMl)
    {
        if (!Settings.Blood(Settings.WallBlood) || Settings.Blood(Settings.SmearCarry) <= 0f) return;
        float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
        float len = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (float.IsNaN(len) || len > 2f || float.IsNaN(n.x)) return;
        // (0.6.4) wider than the game's thin marks: blood pressed between a body and a wall squeezes out
        float ml = WallSmearMl(len, ref width, mm, extraMl);
        if (ml > 0f) gameSmears.Add(new GameSmear { A = a, B = b, N = n, Width = width, Ml = ml, Wall = true });
    }

    // how wide a wall or ceiling smear is laid and how much blood it gets (0 = none), taken from the budget
    private static float WallSmearMl(float len, ref float width, float mm, float extraMl)
    {
        width = Math.Clamp((float.IsNaN(width) ? 0.05f : width) * 1.5f + 0.015f, 0.03f, 0.4f);
        float ml = Math.Max(len, 0.02f) * width * SmearFilm(mm, true) * 1e6f + Math.Clamp(float.IsNaN(extraMl) ? 0f : extraMl, 0f, 20f);
        ml = Math.Min(ml, 16f);
        if (ml < 0.01f) return 0f;
        if (ml > wallSmearBudget) { if (wallSmearBudget < 0.05f) return 0f; ml = wallSmearBudget; }
        wallSmearBudget -= ml;
        return ml;
    }

    private static void AddGameSmear(Vector3 a, Vector3 b, float width, float mm, float extraMl, bool findFloor)
    {
        if (Settings.Blood(Settings.SmearCarry) <= 0f) return;
        float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
        float len = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (float.IsNaN(len) || len > 2f) return;
        width = Math.Clamp(float.IsNaN(width) ? 0.05f : width, 0.01f, 0.4f);
        float film = SmearFilm(mm, false);
        float ml = len * width * film * 1e6f + Math.Clamp(float.IsNaN(extraMl) ? 0f : extraMl, 0f, 20f);
        ml = Math.Min(ml, findFloor ? 5f : 10f);
        bool marks = Settings.Blood(Settings.SmearStains) > 0f;
        if (ml < 0.002f && !marks) return;
        // the game redraws smears often; what it adds is capped to a steady trickle per body drag
        // (the dried drag marks still go down once it runs out: they cost nothing and cap themselves)
        if (ml > smearBudget) { if (smearBudget < 0.01f) { if (!marks) return; ml = 0f; } else ml = smearBudget; }
        smearBudget -= ml;
        if (Settings.DebugLog.Value && loggedSmears < 3)
        {
            loggedSmears++;
            Plugin.L.LogInfo($"Sanguine: game smear {len * 100f:0.#} cm long, {width * 100f:0.#} cm wide, {mm:0.###} mm film, +{extraMl:0.###} ml -> {ml:0.###} ml of fluid");
        }
        gameSmears.Add(new GameSmear { A = a, B = b, Width = width, Ml = ml, Mm = mm, FindFloor = findFloor });
    }

    // BloodShapes.Splat: a drop the game paints where it lands (diameter D, film mm thick), with
    // `u` the way it was travelling. Laid as a splat of that size, plus spray (SpatterAmount).
    internal static void QueueGameSplat(Vector3 p, Vector3 u, float d, float mm, float cover)
    {
        if (failed || SpatterBoost <= 0f || gameSplats.Count >= 256) return;
        if (float.IsNaN(p.x) || float.IsNaN(d) || float.IsNaN(mm)) return;
        gameSplats.Add(new GameSplat { P = p, U = u, D = d, Mm = mm, Cover = cover });
    }

    // LabEffects.Print: a bloody body part pressed onto the floor (or a drop's print).
    internal static void QueueGamePrint(Vector3 p, Vector3 n, Collider surface, float radius, float mm, float ml)
    {
        if (failed || SpatterBoost <= 0f || gamePrints.Count >= 128) return;
        if (!WallSurfaceOk(surface)) return;
        if (float.IsNaN(p.x) || float.IsNaN(radius)) return;
        float r = Math.Clamp(radius > 0.5f ? radius * 0.001f : radius, 0.004f, 0.15f);
        float m = float.IsNaN(ml) || ml <= 0f ? 0f : ml;
        if (m <= 0f && mm > 0f) m = MathF.PI * r * r * Math.Clamp(mm, 0f, 3f) * 1000f;   // the film it leaves
        m = Math.Clamp(m, 0f, 5f);
        if (m < 0.002f) return;
        gamePrints.Add(new GamePrint { P = p, Radius = r, Ml = m });
    }

    // LabEffects.Footprint for anyone but the player. True = Sanguine draws it (the game's is skipped).
    internal static bool QueueOtherPrint(Vector3 p, Vector3 n, Vector3 forward, float length, float width, float side, float amount)
    {
        var s = self;
        if (failed || s == null || !s.ready || s.printMat == null || s.printsBroken || !AllBloodActive || FootprintsOff()) return false;
        if (float.IsNaN(p.x) || float.IsNaN(forward.x)) return false;
        if (otherPrints.Count < 64)
            otherPrints.Add(new OtherPrint { P = p, N = n, F = forward, Length = length, Width = width, Side = side, Amount = amount });
        return true;
    }

    private static void ClearAllBloodQueues()
    {
        mists.Clear();
        gameSmears.Clear();
        pendingMarks.Clear();
        otherPrints.Clear();
        gameSplats.Clear();
        gamePrints.Clear();
    }

    // =====================================================================
    //  Per update
    // =====================================================================

    private void ProcessAllBlood()
    {
        smearBudget = Math.Min(SmearBudgetMax, smearBudget + SmearBudgetPerSecond * Time.deltaTime);
        wallSmearBudget = Math.Min(WallSmearBudgetMax, wallSmearBudget + WallSmearBudgetPerSecond * Time.deltaTime);
        if (gameSplats.Count > 0)
        {
            foreach (var s in gameSplats) { splatOx = OxAt(s.P); LayGameSplat(s); }
            splatOx = 0f;
            gameSplats.Clear();
        }
        if (gamePrints.Count > 0)
        {
            foreach (var g in gamePrints) LayGamePrint(g);
            gamePrints.Clear();
        }
        if (mists.Count > 0)
        {
            foreach (var m in mists) SprayMist(m);
            mists.Clear();
        }
        if (pendingMarks.Count > 0) RetryDragMarks();
        if (gameSmears.Count > 0)
        {
            foreach (var g in gameSmears) { if (g.Wall) LayWallSmear(g); else LayGameSmear(g); }
            gameSmears.Clear();
        }
        if (otherPrints.Count > 0)
        {
            foreach (var o in otherPrints) PlaceOtherPrint(o);
            otherPrints.Clear();
        }
    }

    // Fine specks along rays through the mist's cone: big and close ones near the wound, fine
    // and sparse further out, on floors, walls and ceilings alike. Rays pass through bodies (the
    // mist comes out of one). A ray that reaches nothing is a speck that flew on and fell: it
    // lands on the floor below, so a headshot sprays the floor around it as the game's did.
    private void SprayMist(MistShot m)
    {
        float amount = SpatterBoost;
        if (amount <= 0f) return;
        var axis = Unit(m.Axis);
        if (Dot(axis, axis) < 0.5f) return;
        // the game's spread is a half-angle, in degrees if it is large
        float half = m.Spread > 3.2f ? m.Spread * (MathF.PI / 180f) : m.Spread;
        half = Math.Clamp(half, 0.05f, 1.3f);
        float reach = Math.Clamp(m.Reach * (1f + 0.4f * amount), 0.4f, 6f);
        // (0.6.4) fewer specks, and fewer still from each spray that follows soon after another (every shot
        // makes two): repeated shots peppered every wall and ceiling with specks out of nowhere
        float since = Time.time - mistLoadAt;
        mistLoad = since < 0f ? 0f : mistLoad * MathF.Exp(-since / 3f);
        mistLoadAt = Time.time;
        int n = Math.Clamp((int)MathF.Round(m.Rays * 0.35f * amount / (1f + 0.5f * mistLoad)), 3, 40);
        mistLoad += gunPellets >= 4 ? 1f / gunPellets : 1f;         // (each pellet makes its own: one shot)
        if (m.Blast > 0) n = Math.Min(m.Blast, 90);
        var side = MathF.Abs(axis.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f);
        var t1 = Unit(Cross(axis, side));
        var t2 = Cross(axis, t1);
        int mask = SurfacesMask();
        float size = 0.6f + 0.4f * amount;
        for (int i = 0; i < n; i++)
        {
            float r = half * MathF.Sqrt((float)rng.NextDouble());
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            float sr = MathF.Sin(r), cr = MathF.Cos(r), ca = MathF.Cos(a) * sr, sa = MathF.Sin(a) * sr;
            var dir = Unit(new Vector3(axis.x * cr + t1.x * ca + t2.x * sa,
                                       axis.y * cr + t1.y * ca + t2.y * sa,
                                       axis.z * cr + t1.z * ca + t2.z * sa));
            float ml = (0.004f + 0.03f * (float)rng.NextDouble() * (float)rng.NextDouble()) * size;
            if (Physics.Raycast(m.Origin, dir, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore))
            {
                if (!WallSurfaceOk(hit.collider)) continue;       // a prop that moves: the game's own
                float near = 1f - hit.distance / reach;
                RouteSpeck(hit.point, hit.normal, ml * (0.6f + 1.4f * near * near));
                mistSpecksSinceLog++;
                continue;
            }
            // flew on, slowed and fell: lands further out, under where it ran out of speed
            float on = reach * (1f + 0.5f * (float)rng.NextDouble());
            var end = new Vector3(m.Origin.x + dir.x * on, m.Origin.y + dir.y * reach, m.Origin.z + dir.z * on);
            if (!Physics.Raycast(end, new Vector3(0f, -1f, 0f), out RaycastHit low, 4f, mask, QueryTriggerInteraction.Ignore)) continue;
            if (low.normal.y < 0.5f || !WallSurfaceOk(low.collider)) continue;
            Route(low.point, ml * 0.6f);
            mistSpecksSinceLog++;
        }
        mistsSinceLog++;
    }

    // The game's own fine spray droplets (an impact throws dozens): the first of a burst all fly, but
    // under repeated shots more and more are left out, down to a third (0.6.4). True = leave it out.
    internal static bool ThinSpray(BloodDroplets.Kind kind)
    {
        if (failed || kind != BloodDroplets.Kind.Spray || !AllBloodActive) return false;
        float now = Time.time, since = now - sprayLoadAt;
        sprayLoad = since < 0f ? 0f : sprayLoad * MathF.Exp(-since / 2f);
        sprayLoadAt = now;
        // (a shotgun's pellets spray one by one, all at once: that is one shot, not ten)
        bool blast = gunPellets >= 4 && BlastSprayK > 0f;
        sprayLoad += blast ? 0.4f : 1f;
        spraySeenSinceLog++;
        float free = (blast ? 90f : 25f) * Math.Clamp(SpatterBoost / 1.5f, 0.5f, 2.7f);
        if (sprayLoad <= free || rng.NextDouble() < Math.Max(0.33f, free / sprayLoad)) return false;
        sprayThinnedSinceLog++;
        return true;
    }
    private static float mistLoad, mistLoadAt, sprayLoad, sprayLoadAt;
    private static int spraySeenSinceLog, sprayThinnedSinceLog;

    // everything but Ignore Raycast, bodies and the player
    private static int SurfacesMask()
    {
        int mask = ~(1 << 2);
        int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
        if (body > 0) mask &= ~(1 << body);
        if (player > 0) mask &= ~(1 << player);
        return mask & GameBloodMask;
    }

    // A drop the game painted where it landed: a splat as wide as the game's (wider with more
    // SpatterAmount), and spray thrown on the way it was going, with now and then a spine.
    private void LayGameSplat(GameSplat s)
    {
        if (!FloorAt(s.P, out var at)) return;
        float amount = SpatterBoost;
        float d = s.D > 0.6f ? s.D * 0.001f : s.D;                 // metres (in case it is mm)
        d = Math.Clamp(d, 0.004f, 0.25f) * MathF.Sqrt(amount);
        float film = Math.Clamp(s.Mm, 0.03f, 2f);
        float cover = Math.Clamp(float.IsNaN(s.Cover) ? 1f : s.Cover, 0.3f, 1f);
        float ml = Math.Clamp(785.4f * d * d * film * cover, 0.004f, 4f);   // pi/4 D^2 x film (mm) -> ml
        // (124) a spurt's drop at a slant: a drop's mark (FlowCore.cs DropMark), not a splash; (126) any drop landing fast at a slant
        float impact = ImpactVelAt(s.P, out Vector3 vIn, out bool spurtIn);
        if (MarksDrop(vIn, spurtIn) && DropMark(at, ml, vIn, 0f, Math.Clamp(Settings.SplatterVariation.Value, 0f, 2f), spurtIn)) return;
        float mainMl = ml * 0.75f;                                 // fell from high up: it bursts (below)
        if (impact > 0f) mainMl -= FallSplash(at, mainMl, impact, d * 0.5f, 0f);
        Route(at, mainMl, 0f, Math.Clamp(d * 0.3f, cell * 0.5f, 0.06f));

        var u = new Vector3(s.U.x, 0f, s.U.z);
        float ul = MathF.Sqrt(u.x * u.x + u.z * u.z);
        bool aimed = ul > 0.2f && !float.IsNaN(ul);
        float baseA = aimed ? MathF.Atan2(u.z, u.x) : (float)(rng.NextDouble() * Math.PI * 2);
        float vary = Math.Clamp(Settings.SplatterVariation.Value, 0f, 2f);
        int k = Math.Clamp((int)MathF.Round((2f + 4f * (float)rng.NextDouble()) * amount * (0.5f + 0.5f * vary)), 0, 14);
        float rest = ml * 0.25f;
        float fine = Math.Clamp(d * 0.08f, cell * 0.45f, 0.01f);
        for (int i = 0; i < k; i++)
        {
            float a = baseA + Gauss() * (aimed ? 0.6f : 2f);
            float far = (float)rng.NextDouble();
            float dist = d * (0.6f + 2.4f * far * far) * (0.7f + 0.3f * amount);
            var q = new Vector3(at.x + MathF.Cos(a) * dist, at.y, at.z + MathF.Sin(a) * dist);
            Route(q, rest / k * (0.3f + 1.4f * (float)rng.NextDouble()), 0f, fine);
        }
        if (aimed && rng.NextDouble() < 0.3 * amount)
        {
            float len = d * (1.2f + 1.5f * (float)rng.NextDouble());
            var dir = new Vector3(u.x / ul, 0f, u.z / ul);
            SmearLine(new Vector3(at.x + dir.x * d * 0.4f, at.y, at.z + dir.z * d * 0.4f),
                      new Vector3(at.x + dir.x * len, at.y, at.z + dir.z * len), ml * 0.1f);
        }
        splatsLaidSinceLog++;
    }

    // A bloody body part pressed onto the floor: a print of about its size.
    private void LayGamePrint(GamePrint g)
    {
        if (!FloorAt(g.P, out var at)) return;
        float ml = g.Ml * Math.Max(0.5f, SpatterBoost * 0.67f);
        Route(at, ml, 0f, Math.Clamp(g.Radius * 0.6f, cell * 0.5f, 0.08f));
        printsLaidSinceLog++;
    }

    // one fine speck, straight in (no satellites: it is already as fine as blood gets)
    private void RouteSpeck(Vector3 p, Vector3 n, float ml)
    {
        if (n.y >= 0.5f) { Route(p, ml); return; }
        if (!Settings.Blood(Settings.WallBlood)) return;
        if (n.y < -0.4f && !Settings.Blood(Settings.CeilingBlood)) return;
        var pl = PlaneFor(p, n);
        if (pl != null) RouteWall(pl, p, ml);
    }

    // A dragged body's smear: a few streaks side by side across its width, unevenly loaded, so it
    // reads as a smeared band with drag lines in it rather than one even stripe.
    private void LayGameSmear(GameSmear g)
    {
        if (g.FindFloor && !FloorAt(Mid(g.A, g.B), out _))
        {
            // no floor under a flat piece: a body pressed up against a ceiling smears it there
            // (it was sized as a floor smear when it was queued: sized anew like one on a wall, its
            // floor blood given back)
            smearBudget += g.Ml;
            if (Settings.Blood(Settings.WallBlood) && Settings.Blood(Settings.CeilingBlood)
                && WallBehind(Mid(g.A, g.B), new Vector3(0f, -1f, 0f), out RaycastHit up) && up.normal.y <= -0.4f)
            {
                float ex = g.B.x - g.A.x, ey = g.B.y - g.A.y, ez = g.B.z - g.A.z;
                g.Ml = WallSmearMl(MathF.Sqrt(ex * ex + ey * ey + ez * ez), ref g.Width, g.Mm, 0f);
                if (g.Ml <= 0f) return;
                g.N = new Vector3(0f, -1f, 0f);
                LayWallSmear(g);
            }
            return;
        }
        float dx = g.B.x - g.A.x, dz = g.B.z - g.A.z;
        float len = MathF.Sqrt(dx * dx + dz * dz);
        var across = len > 1e-4f ? new Vector3(-dz / len, 0f, dx / len) : new Vector3(1f, 0f, 0f);
        int k = g.Width > 0.09f ? 4 : g.Width > 0.04f ? 3 : 2;
        float sigma = Math.Clamp(g.Width / (k * 1.6f), cell * 0.6f, 0.03f);
        Span<float> w = stackalloc float[4];
        float sum = 0f;
        for (int i = 0; i < k; i++) { w[i] = 0.4f + (float)rng.NextDouble(); sum += w[i]; }
        // (95) dragged through a pool: what it smears there is that pool's own blood, taken out where the piece starts (TakeUp); only on a
        // dry floor is it the blood on his skin. Owner: "smearing it basically doubles the original amount but spreads it out"
        if (g.Ml > 0f)
        {
            var ta = FindNear(Cell(g.A.x), Cell(g.A.z), g.A.y, 0.3f, CarrierAt(g.A));
            if (ta != null && ta.Ready && !ta.IsWall && WetAt(ta, g.A) > 0.0003f)
            {
                float got = TakeUp(ta, g.A, g.Ml, Math.Max(g.Width * 0.5f, 0.03f));
                smearBudget = Math.Min(SmearBudgetMax, smearBudget + g.Ml - got);
                gameSmearMovedMlSinceLog += got;
                g.Ml = got;
            }
        }
        if (g.Ml > 0f)
            for (int i = 0; i < k; i++)
            {
                float off = ((i + 0.5f) / k - 0.5f) * g.Width * 0.85f;
                var o = new Vector3(across.x * off, 0f, across.z * off);
                SmearLine(g.A + o, g.B + o, g.Ml * w[i] / sum, sigma);
            }
        LayDragMarks(g, len, across);
        gameSmearsSinceLog++;
        gameSmearMlSinceLog += g.Ml;
    }

    // (0.6.3) The game's own smear stain, hidden with the rest of its marks: dark, streaky drag
    // lines laid straight into the fluid's dried stain (sim: splat kind 2000, no liquid). The lines
    // sit at fixed places across the drag (a lattice in world space, each line's weight and width
    // from its lattice number), so one piece after another continues the same lines instead of
    // scattering new ones; pieces are trimmed by a line's width at each end so their joins don't
    // double up into dots.
    private void LayDragMarks(GameSmear g, float len, Vector3 across)
    {
        float amount = Math.Clamp(Settings.Blood(Settings.SmearStains), 0f, 2f);
        if (amount <= 0f || len < 0.004f) return;
        if (across.x < -1e-3f || (MathF.Abs(across.x) <= 1e-3f && across.z < 0f)) across = -across;   // one way round
        var dir = new Vector3((g.B.x - g.A.x) / len, 0f, (g.B.z - g.A.z) / len);
        float spacing = Math.Max(cell * 1.7f, 0.011f);
        float half = g.Width * (0.4f + 0.1f * Math.Min(amount, 1.5f));
        var mid = Mid(g.A, g.B);
        float c = mid.x * across.x + mid.z * across.z;                 // where the piece lies across its drag
        int i0 = (int)MathF.Floor((c - half) / spacing), i1 = (int)MathF.Ceiling((c + half) / spacing);
        if (i1 - i0 > 40) return;
        float film = Math.Clamp(float.IsNaN(g.Mm) ? 0.004f : g.Mm / 0.004f, 0.5f, 1.6f);
        int laid = 0;
        for (int i = i0; i <= i1; i++)
        {
            float off = i * spacing - c;
            float edgeK = 1f - 0.65f * Sq(Math.Clamp(off / half, -1f, 1f));
            if (MathF.Abs(off) > half) continue;
            float h1 = Hash01(i * 7919 + 17), h2 = Hash01(i * 104729 + 3);
            float weight = Math.Clamp(h1 * 1.35f - 0.25f, 0f, 1f);      // some lines heavy, some faint, a few gaps
            if (weight <= 0.02f) continue;
            float sigma = cell * (0.5f + 0.75f * h2) * (0.8f + 0.2f * amount);
            float peak = 0.00007f * amount * film * weight * edgeK;     // m of dried stain (fully dark at 0.4 mm)
            float trim = Math.Min(sigma * 1.2f, len * 0.3f);
            var o = new Vector3(across.x * off, 0f, across.z * off);
            var a = g.A + o + dir * trim;
            var b = g.B + o - dir * trim;
            if (StainLine(a, b, peak, sigma)) laid++;
            else if (pendingMarks.Count < 512)
            {
                // a floor not scanned yet (the wet smear above has just asked for it): try again shortly
                var p = Mid(a, b);
                FindOrMakeTile(ref p);
                pendingMarks.Add(new PendingMark { A = a, B = b, Peak = peak, Sigma = sigma, Until = Time.time + 1.5f });
                dragMarksWaitedSinceLog++;
            }
        }
        if (laid > 0) dragMarksSinceLog++;
    }

    private void RetryDragMarks()
    {
        float now = Time.time;
        for (int i = pendingMarks.Count - 1; i >= 0; i--)
        {
            var m = pendingMarks[i];
            if (StainLine(m.A, m.B, m.Peak, m.Sigma)) { pendingMarks.RemoveAt(i); dragMarksSinceLog++; }
            else if (now > m.Until) { pendingMarks.RemoveAt(i); dragMarksLostSinceLog++; }
        }
    }

    private static float Sq(float x) => x * x;

    private static float Hash01(int n)
    {
        unchecked
        {
            uint x = (uint)n * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0xFFFFFF) / 16777216f;
        }
    }

    // A line of dried stain from a to b on the floor tiles it crosses (only tiles already live).
    private bool StainLine(Vector3 a, Vector3 b, float peak, float sigma)
    {
        if (!Settings.BloodOn) return true;
        if (peak <= 0f) return false;
        sigma = Math.Clamp(sigma, cell * 0.45f, 0.03f);
        float reach = 3f * sigma;
        int x0 = Cell(Math.Min(a.x, b.x) - reach), x1 = Cell(Math.Max(a.x, b.x) + reach);
        int z0 = Cell(Math.Min(a.z, b.z) - reach), z1 = Cell(Math.Max(a.z, b.z) + reach);
        bool any = false;
        for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
            {
                var t = FindNear(ix, iz, a.y, 0.6f, CarrierAt(a));
                if (t == null || !t.Ready || splatA.Count >= MaxSplats) continue;
                int tx = t.Index % T, tz = t.Index / T;
                splatA.Add(new Vector4(tx * R + t.LocalU(a) / cell, tz * R + t.LocalV(a) / cell, sigma / cell, peak));
                splatB.Add(new Vector4(t.Index + LevelOf(t, a), 2000.5f, tx * R + t.LocalU(b) / cell, tz * R + t.LocalV(b) / cell));
                t.LastFed = Time.time;
                any = true;
            }
        return any;
    }

    // A smear the game draws on a wall (a bloody body sliding along or slumping down it): streaks
    // side by side in the wall's fluid, unevenly loaded, so the heavier ones run down in drips.
    private void LayWallSmear(GameSmear g)
    {
        var mid = Mid(g.A, g.B);
        if (!WallBehind(mid, g.N, out RaycastHit hit) && !WallBehind(mid, -g.N, out hit)) { wallSmearMissesSinceLog++; return; }
        if (hit.normal.y >= 0.5f || (hit.normal.y <= -0.4f && !Settings.Blood(Settings.CeilingBlood)) || !WallSurfaceOk(hit.collider)) { wallSmearMissesSinceLog++; return; }
        var pl = PlaneFor(hit.point, hit.normal);
        if (pl == null) { wallSmearMissesSinceLog++; return; }
        LaySmearBand(pl, g.A, g.B, g.Width, g.Ml);
        wallGameSmearsSinceLog++;
        if (pl.Ceiling) ceilingSmearsSinceLog++;
        wallGameSmearMlSinceLog += g.Ml;
    }

    // a wall just behind p, looking along -n
    private static bool WallBehind(Vector3 p, Vector3 n, out RaycastHit hit) =>
        Physics.Raycast(new Vector3(p.x + n.x * 0.06f, p.y + n.y * 0.06f, p.z + n.z * 0.06f), new Vector3(-n.x, -n.y, -n.z),
                        out hit, 0.12f, SurfacesMask(), QueryTriggerInteraction.Ignore);

    private static Vector3 Mid(Vector3 a, Vector3 b) => new((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);

    // A level floor right at p (not a body, the player or a prop that moves)? `at`: the point on it.
    private static bool FloorAt(Vector3 p, out Vector3 at)
    {
        at = p;
        var from = new Vector3(p.x, p.y + 0.06f, p.z);
        if (!Physics.Raycast(from, new Vector3(0f, -1f, 0f), out RaycastHit hit, 0.14f, SurfacesMask(), QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y < 0.5f || !WallSurfaceOk(hit.collider)) return false;
        at = hit.point;
        return true;
    }

    private void PlaceOtherPrint(OtherPrint o)
    {
        if (root == null || printMat == null || printsBroken) return;
        try
        {
            // the game's side may be -1/+1 or 0/1: left prints mirrored either way
            float side = o.Side > 0f ? 1f : -1f;
            var size = new Vector3(Math.Clamp(float.IsNaN(o.Width) ? 0.11f : o.Width, 0.07f, 0.16f), 1f,
                                   Math.Clamp(float.IsNaN(o.Length) ? 0.28f : o.Length, 0.18f, 0.34f));
            var f = Dot(o.F, o.F) > 1e-4f ? o.F : new Vector3(0f, 0f, 1f);
            PlacePrint(o.P, Dot(o.N, o.N) > 0.25f ? o.N : new Vector3(0f, 1f, 0f), f, side, Math.Clamp(o.Amount, 0.2f, 1f), false, size);
            otherPrintsSinceLog++;
        }
        catch (Exception e)
        {
            printsBroken = true;
            Plugin.L.LogWarning($"Sanguine: footprints are off in this game build: {e.Message}");
        }
    }

    // =====================================================================
    //  The game's own marks on the level: hidden while all blood is fluid
    // =====================================================================

    private void ResetGameMarks()
    {
        marksHidden = false;
        marksSeenCanvas = marksSeenSpeckles = 0;
        marksSweepAt = 0f;
        marksSlots[0] = marksSlots[1] = null;
    }

    // Every frame each canvas's batch slots are compared (as raw pointers, cheap) with last frame's,
    // and any slot that holds a different batch is looked at: the game merges, reuses and rebuilds
    // batches (MarksMerged, SealBatches, RebuildMarks), not only adds them at the end, and those
    // showed for up to a second, in the game's own (uncoloured) look (owner, 0.6.2). Everything is
    // looked over again every second, and at once when the setting changes.
    // Batches not marked World are kept only when they hang under a body (its marks move with
    // it); marks on anything else (props, platforms) are hidden too, as the fluid has that blood.
    private readonly IntPtr[][] marksSlots = new IntPtr[2][];
    private readonly HashSet<IntPtr> bodyRoots = new();
    private bool marksRawChecked, marksRawOk;
    private int marksPropHiddenCount, marksLoggedProps;
    private static int marksSlotRechecks;

    private void UpdateGameMarks(LabEffects fx)
    {
        if (marksBroken) return;
        bool hide = AllBloodActive;
        if (!hide && !marksHidden) return;
        try
        {
            float now = Time.unscaledTime;
            bool full = now >= marksSweepAt || hide != marksHidden;
            if (full)
            {
                marksSweepAt = now + 1f;
                marksHiddenCount = marksKeptCount = marksPropHiddenCount = 0;
                bodyRoots.Clear();
                foreach (var body in bodies)
                    try { if (body != null && !body.WasCollected) bodyRoots.Add(body.transform.root.Pointer); } catch { }
            }
            SetMarksHidden(fx.canvas, 0, hide, full);
            SetMarksHidden(fx.speckles, 1, hide, full);
            if (hide != marksHidden)
                Plugin.L.LogInfo(hide ? "Sanguine: all blood is fluid: the game's own stains on the level are hidden"
                                      : "Sanguine: the game's own stains show again");
            marksHidden = hide;
        }
        catch (Exception e)
        {
            marksBroken = true;
            Plugin.L.LogWarning($"Sanguine: can't hide the game's own stains in this game build (they show beside the fluid): {e.Message}");
            try { ShowGameMarksAgain(fx); } catch { /* best effort */ }
        }
    }

    private void SetMarksHidden(BloodCanvas canvas, int which, bool hide, bool full)
    {
        if (canvas == null) return;
        var all = canvas.all;
        if (all == null) return;
        var items = all._items;
        if (items == null) return;
        int count = Math.Min(all.Count, items.Length);
        var last = marksSlots[which];
        if (last == null || last.Length < items.Length) { Array.Resize(ref last, Math.Max(16, items.Length)); marksSlots[which] = last; full = true; }
        if (!marksRawChecked && count > 0)
        {
            // the raw read of an array slot, checked once against the wrapper (as for overlaps)
            marksRawChecked = true;
            var w = items[count - 1];
            marksRawOk = RawSlot(items.Pointer, count - 1) == (w == null ? IntPtr.Zero : w.Pointer);
            if (!marksRawOk) Plugin.L.LogWarning("Sanguine: game stain slots can't be read raw; new stains are looked at once a second");
        }
        for (int i = 0; i < count; i++)
        {
            IntPtr ptr = marksRawOk ? RawSlot(items.Pointer, i) : IntPtr.Zero;
            if (!full && (!marksRawOk || ptr == last[i])) { if (marksRawOk || i < marksSeenOf(which)) continue; }
            last[i] = ptr;
            if (!full) marksSlotRechecks++;
            var b = items[i];
            if (b == null) continue;
            var r = b.Renderer;
            if (r == null) continue;
            bool off = hide;
            if (!b.World)
            {
                // a body's own marks stay; marks on anything else go with the rest
                bool onBody = false;
                try { onBody = bodyRoots.Contains(r.transform.root.Pointer); } catch { }
                if (onBody) { off = false; if (full) marksKeptCount++; }
                else if (hide)
                {
                    if (full) marksPropHiddenCount++;
                    if (Settings.DebugLog.Value && marksLoggedProps < 8 && !r.forceRenderingOff)
                    {
                        marksLoggedProps++;
                        string mat = "?", root = "?";
                        try { var m = r.sharedMaterial; mat = m != null ? $"{m.name} ({m.shader?.name})" : "none"; } catch { }
                        try { root = r.transform.root.name; } catch { }
                        Plugin.L.LogInfo($"Sanguine: hiding a game stain batch that isn't marked as on the level: '{r.gameObject.name}' under '{root}', material {mat}");
                    }
                }
            }
            else if (hide && full) marksHiddenCount++;
            if (r.forceRenderingOff != off) r.forceRenderingOff = off;
        }
        if (which == 0) marksSeenCanvas = count; else marksSeenSpeckles = count;
    }

    private int marksSeenOf(int which) => which == 0 ? marksSeenCanvas : marksSeenSpeckles;

    private static IntPtr RawSlot(IntPtr array, int i)
        => System.Runtime.InteropServices.Marshal.ReadIntPtr(array, IntPtr.Size * 4 + i * IntPtr.Size);

    private void ShowGameMarksAgain(LabEffects fx)
    {
        if (!marksHidden) return;
        SetMarksHidden(fx.canvas, 0, false, true);
        SetMarksHidden(fx.speckles, 1, false, true);
        marksHidden = false;
    }

    // =====================================================================
    //  Debug log
    // =====================================================================

    private string AllBloodStatus() =>
        $"all blood is fluid {(AllBloodActive ? "on" : "off")}{(marksBroken ? " (can't hide game stains)" : "")}: " +
        $"game stain batches hidden {marksHiddenCount} (+{marksPropHiddenCount} off the level grid, kept on bodies {marksKeptCount}, slots rebuilt {marksSlotRechecks}), " +
        $"mist sprays {mistsSinceLog} ({mistSpecksSinceLog} specks), game spray droplets {spraySeenSinceLog} (left out {sprayThinnedSinceLog}), game smears {gameSmearsSinceLog} ({gameSmearMlSinceLog:0.##} ml; dried drag marks {dragMarksSinceLog}, waited for the floor {dragMarksWaitedSinceLog}, lost {dragMarksLostSinceLog}), on walls {wallGameSmearsSinceLog} ({wallGameSmearMlSinceLog:0.##} ml, no wall found {wallSmearMissesSinceLog}), on ceilings {ceilingSmearsSinceLog}, " +
        $"others' footprints {otherPrintsSinceLog}, painted-only floor drops fed {GameHooks.FxFloorFed}, " +
        $"game splats {GameHooks.SplatsSeen} (laid {splatsLaidSinceLog}), body prints {GameHooks.PrintsSeen} (laid {printsLaidSinceLog})";

    private static void ResetAllBloodCounters()
    {
        mistsSinceLog = mistSpecksSinceLog = gameSmearsSinceLog = otherPrintsSinceLog = splatsLaidSinceLog = printsLaidSinceLog = 0;
        dragMarksSinceLog = dragMarksWaitedSinceLog = dragMarksLostSinceLog = 0;
        GameHooks.FxFloorFed = GameHooks.SplatsSeen = GameHooks.PrintsSeen = 0;
        gameSmearMlSinceLog = wallGameSmearMlSinceLog = 0f;
        wallGameSmearsSinceLog = wallSmearMissesSinceLog = ceilingSmearsSinceLog = 0;
        marksSlotRechecks = 0;
        spraySeenSinceLog = sprayThinnedSinceLog = 0;
    }
}
