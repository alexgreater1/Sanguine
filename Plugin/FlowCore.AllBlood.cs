using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// "All blood is fluid" (setting AllBloodFluid, on by default). The game paints its own blood on
/// the level (spatter, mist, smears, runs, curtains, footprints) into two "blood canvases" of
/// batched decal meshes, LabEffects.canvas and LabEffects.speckles. Sanguine already gets the
/// blood behind most of those marks as fluid (drops landing, wall hits, pools spilling over), so
/// with this on, the batches on the level are hidden (those on bodies and props stay: the fluid
/// can't follow things that move) and the rest is fed into the fluid:
///  * mist (LabEffects.Mist / MistAt): sprayed as fine specks along rays, as the game does,
///  * smears of bleeding bodies dragged over floors (BloodShapes.Smear, which draws every smear
///    piece, and LabEffects.SmearEnd); on walls Sanguine's own wall smears already do that.
///    Not LabEffects.SmearCut / SmearSegment / SmearLay: they pass a SmearPiece (a struct holding
///    a Collider) by ref, and a Harmony hook on such a method crashes the game,
///  * other characters' footprints (LabEffects.Footprint): drawn as Sanguine's shoe prints.
/// Nothing is removed from the game: turned off, every hidden batch shows again. It needs fluid
/// on walls and ceilings (WallBlood, CeilingBlood), or those would be left with no blood at all.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool AllBloodActive =>
        Settings.AllBloodFluid.Value && Settings.WallBlood.Value && Settings.CeilingBlood.Value;

    // ---- filled by the hooks (GameHooks), used up in the next update ----
    private struct MistShot { public Vector3 Origin, Axis; public float Spread, Reach; public int Rays; }
    private struct GameSmear { public Vector3 A, B; public float Width, Ml; public bool FindFloor; }
    private struct OtherPrint { public Vector3 P, N, F; public float Length, Width, Side, Amount; }
    private static readonly List<MistShot> mists = new();
    private static readonly List<GameSmear> gameSmears = new();
    private static readonly List<OtherPrint> otherPrints = new();
    private static int loggedMists, loggedSmears;

    // ---- the game's own marks ----
    private bool marksHidden, marksBroken;
    private float marksSweepAt;
    private int marksSeenCanvas, marksSeenSpeckles;
    private int marksHiddenCount, marksKeptCount;

    private static int mistsSinceLog, mistSpecksSinceLog, gameSmearsSinceLog, otherPrintsSinceLog;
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
        if (normal.y < 0.5f) return;                               // walls: Sanguine's own wall smears
        if (!WallSurfaceOk(surface)) return;                       // bodies, the player, things that move
        AddGameSmear(a, b, width, mm, extraMl, false);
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
        if (nl > 1e-6f && MathF.Abs(n.y) / nl < 0.5f) return;      // upright: on a wall, Sanguine's own wall smears
        AddGameSmear(a, b, width, (fromMm + toMm) * 0.5f, 0f, true);
    }

    private static void AddGameSmear(Vector3 a, Vector3 b, float width, float mm, float extraMl, bool findFloor)
    {
        float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
        float len = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (float.IsNaN(len) || len > 2f) return;
        width = Math.Clamp(float.IsNaN(width) ? 0.05f : width, 0.01f, 0.4f);
        float film = Math.Clamp(float.IsNaN(mm) ? 0f : mm, 0f, 2f) * 0.001f;          // mm -> m
        float ml = len * width * film * 1e6f + Math.Clamp(float.IsNaN(extraMl) ? 0f : extraMl, 0f, 20f);
        ml = Math.Min(ml, 6f);
        if (ml < 0.002f) return;
        if (Settings.DebugLog.Value && loggedSmears < 3)
        {
            loggedSmears++;
            Plugin.L.LogInfo($"Sanguine: game smear {len * 100f:0.#} cm long, {width * 100f:0.#} cm wide, {mm:0.###} mm film, +{extraMl:0.###} ml -> {ml:0.###} ml of fluid");
        }
        gameSmears.Add(new GameSmear { A = a, B = b, Width = width, Ml = ml, FindFloor = findFloor });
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
        otherPrints.Clear();
    }

    // =====================================================================
    //  Per update
    // =====================================================================

    private void ProcessAllBlood()
    {
        if (mists.Count > 0)
        {
            foreach (var m in mists) SprayMist(m);
            mists.Clear();
        }
        if (gameSmears.Count > 0)
        {
            foreach (var g in gameSmears) LayGameSmear(g);
            gameSmears.Clear();
        }
        if (otherPrints.Count > 0)
        {
            foreach (var o in otherPrints) PlaceOtherPrint(o);
            otherPrints.Clear();
        }
    }

    // Fine specks along rays through the mist's cone: big and close ones near the wound, fine
    // and sparse further out, on floors, walls and ceilings alike.
    private void SprayMist(MistShot m)
    {
        var axis = Unit(m.Axis);
        if (Dot(axis, axis) < 0.5f) return;
        // the game's spread is a half-angle, in degrees if it is large
        float half = m.Spread > 3.2f ? m.Spread * (MathF.PI / 180f) : m.Spread;
        half = Math.Clamp(half, 0.05f, 1.3f);
        float reach = Math.Clamp(m.Reach, 0.3f, 6f);
        int n = Math.Clamp((int)MathF.Round(m.Rays * 0.35f), 6, 36);
        var side = MathF.Abs(axis.y) < 0.9f ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f);
        var t1 = Unit(Cross(axis, side));
        var t2 = Cross(axis, t1);
        const int mask = ~(1 << 2);                               // everything but Ignore Raycast
        for (int i = 0; i < n; i++)
        {
            float r = half * MathF.Sqrt((float)rng.NextDouble());
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            float sr = MathF.Sin(r), cr = MathF.Cos(r), ca = MathF.Cos(a) * sr, sa = MathF.Sin(a) * sr;
            var dir = Unit(new Vector3(axis.x * cr + t1.x * ca + t2.x * sa,
                                       axis.y * cr + t1.y * ca + t2.y * sa,
                                       axis.z * cr + t1.z * ca + t2.z * sa));
            if (!Physics.Raycast(m.Origin, dir, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)) continue;
            if (!WallSurfaceOk(hit.collider)) continue;           // on a body or a prop: the game's own
            float near = 1f - hit.distance / reach;
            float ml = (0.003f + 0.025f * near * near) * (0.4f + 1.2f * (float)rng.NextDouble());
            RouteSpeck(hit.point, hit.normal, ml);
            mistSpecksSinceLog++;
        }
        mistsSinceLog++;
    }

    // one fine speck, straight in (no satellites: it is already as fine as blood gets)
    private void RouteSpeck(Vector3 p, Vector3 n, float ml)
    {
        if (n.y >= 0.5f) { Route(p, ml); return; }
        if (!Settings.WallBlood.Value) return;
        if (n.y < -0.4f && !Settings.CeilingBlood.Value) return;
        var pl = PlaneFor(p, n);
        if (pl != null) RouteWall(pl, p, ml);
    }

    // A dragged body's smear: a few streaks side by side across its width, unevenly loaded, so it
    // reads as a smeared band with drag lines in it rather than one even stripe.
    private void LayGameSmear(GameSmear g)
    {
        if (g.FindFloor && !FloorUnder(Mid(g.A, g.B))) return;
        float dx = g.B.x - g.A.x, dz = g.B.z - g.A.z;
        float len = MathF.Sqrt(dx * dx + dz * dz);
        var across = len > 1e-4f ? new Vector3(-dz / len, 0f, dx / len) : new Vector3(1f, 0f, 0f);
        int k = g.Width > 0.09f ? 4 : g.Width > 0.04f ? 3 : 2;
        float sigma = Math.Clamp(g.Width / (k * 1.6f), cell * 0.6f, 0.03f);
        Span<float> w = stackalloc float[4];
        float sum = 0f;
        for (int i = 0; i < k; i++) { w[i] = 0.4f + (float)rng.NextDouble(); sum += w[i]; }
        for (int i = 0; i < k; i++)
        {
            float off = ((i + 0.5f) / k - 0.5f) * g.Width * 0.85f;
            var o = new Vector3(across.x * off, 0f, across.z * off);
            SmearLine(g.A + o, g.B + o, g.Ml * w[i] / sum, sigma);
        }
        gameSmearsSinceLog++;
        gameSmearMlSinceLog += g.Ml;
    }

    private static Vector3 Mid(Vector3 a, Vector3 b) => new((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);

    // A level floor right at p (not a body, the player or a prop that moves)?
    private static bool FloorUnder(Vector3 p)
    {
        int mask = ~(1 << 2);                                      // everything but Ignore Raycast
        int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
        if (body > 0) mask &= ~(1 << body);
        if (player > 0) mask &= ~(1 << player);
        var from = new Vector3(p.x, p.y + 0.06f, p.z);
        if (!Physics.Raycast(from, new Vector3(0f, -1f, 0f), out RaycastHit hit, 0.14f, mask, QueryTriggerInteraction.Ignore)) return false;
        return hit.normal.y >= 0.5f && WallSurfaceOk(hit.collider);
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
    }

    // New batches are hidden as they appear (the list only grows at its end); everything is
    // looked over again every second, and at once when the setting changes.
    private void UpdateGameMarks(LabEffects fx)
    {
        if (marksBroken) return;
        bool hide = AllBloodActive;
        if (!hide && !marksHidden) return;
        try
        {
            float now = Time.unscaledTime;
            bool full = now >= marksSweepAt || hide != marksHidden;
            if (full) { marksSweepAt = now + 1f; marksHiddenCount = marksKeptCount = 0; }
            SetMarksHidden(fx.canvas, hide, full ? 0 : marksSeenCanvas, out marksSeenCanvas);
            SetMarksHidden(fx.speckles, hide, full ? 0 : marksSeenSpeckles, out marksSeenSpeckles);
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

    private void SetMarksHidden(BloodCanvas canvas, bool hide, int from, out int count)
    {
        count = 0;
        if (canvas == null) return;
        var all = canvas.all;
        if (all == null) return;
        var items = all._items;
        count = Math.Min(all.Count, items?.Length ?? 0);
        if (from > count) from = 0;                                // batches were dropped: look at all
        for (int i = from; i < count; i++)
        {
            var b = items[i];
            if (b == null) continue;
            if (!b.World) { marksKeptCount++; continue; }          // on a body or a prop: keep
            var r = b.Renderer;
            if (r == null) continue;
            if (r.forceRenderingOff != hide) r.forceRenderingOff = hide;
            if (hide) marksHiddenCount++;
        }
    }

    private void ShowGameMarksAgain(LabEffects fx)
    {
        if (!marksHidden) return;
        SetMarksHidden(fx.canvas, false, 0, out _);
        SetMarksHidden(fx.speckles, false, 0, out _);
        marksHidden = false;
    }

    // =====================================================================
    //  Debug log
    // =====================================================================

    private string AllBloodStatus() =>
        $"all blood is fluid {(AllBloodActive ? "on" : "off")}{(marksBroken ? " (can't hide game stains)" : "")}: " +
        $"game stain batches hidden {marksHiddenCount} (on bodies and props, kept {marksKeptCount}), " +
        $"mist sprays {mistsSinceLog} ({mistSpecksSinceLog} specks), game smears {gameSmearsSinceLog} ({gameSmearMlSinceLog:0.##} ml), " +
        $"others' footprints {otherPrintsSinceLog}";

    private static void ResetAllBloodCounters()
    {
        mistsSinceLog = mistSpecksSinceLog = gameSmearsSinceLog = otherPrintsSinceLog = 0;
        gameSmearMlSinceLog = 0f;
    }
}
