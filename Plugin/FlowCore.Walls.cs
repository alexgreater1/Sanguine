using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>One flat wall that blood has landed on. Its tiles are laid out on it in a grid.</summary>
internal sealed class WallPlane
{
    public int Id, Tiles;
    public Vector3 N, U, V;     // out of the wall, along it (level), up it
    public bool Ceiling;        // faces down (a ceiling or the underside of something): blood hangs and drips
    public float C;             // the plane: every point p on it has dot(p, N) = C
    public Transform Holder;    // (118) the face of a press's plate: the plane, its tiles and their views go up and down with it (FlowCore.PlateBlood.cs)
    public Carrier Carry;       // (162) it lies on something that moves (the lift's car, a door): FlowCore.Carried.cs; how far that has gone along U and V
    public float Su, Sv;
    public float HolderY, Dy;   // .. its height when last moved; how far it has moved since the plane was made (beds are kept as it was then)
}

/// <summary>
/// Blood on walls. A wall is simulated like a floor stood on end: tiles laid out in the wall's
/// plane, where each cell's "floor height" is the world height of the wall there, so the same
/// shallow-water sim makes blood run down it. What makes it behave like a wall:
///  * Blood clings. It only runs on (onto dry wall, or off an edge) once it has gathered
///    WallStick deep, so fine spatter stays where it lands, and only bigger splashes run: as
///    streaks with a bead at the tip, leaving a trail that thins them out until they stop.
///  * Where the wall ends below (the floor, a shelf, a ledge) its cells are drop-offs. Those, and
///    the drop-offs at floor ledges, keep a running total of what drains into them; the plugin
///    reads that back with the wetness map and drips it down onto whatever is below: straight
///    into the floor fluid where a wall meets the floor, as one of the game's falling droplets
///    from anywhere higher.
/// </summary>
internal sealed partial class FlowCore
{
    private const float WallProbe = 0.06f;          // a wall cell's surface may stand up to this far off its plane
    private const float WallSplatScale = 0.6f;      // drops landing on a wall stay more compact than on a floor
    private const int MaxPlanes = 800;                       // (171: was 96: in the hospital's theatre the furniture used them all up and its walls took no blood)
    private const float MinDripMl = 0.015f;         // blood goes over an edge in pours of at least this much

    // The game's own (hidden) pools still overflow at edges and throw drips there. Sanguine's
    // fluid carries that same blood over the edge and down the face, so those drips are dropped:
    // slow game droplets well away from every body, where CarlFlow has blood right there.
    private readonly List<Transform> bodyParts = new();
    private readonly List<Vector3> partAt = new();
    private float partsReadAt = -99f;
    private static int overflowDropsStopped;

    private void RefreshPartPositions(float now)
    {
        if (now - partsReadAt < 0.2f) return;
        partsReadAt = now;
        partAt.Clear();
        try
        {
            foreach (var tf in bodyParts)
                if (tf != null && !tf.WasCollected) partAt.Add(tf.position);
        }
        catch { partAt.Clear(); }
    }

    internal static bool IsPoolOverflowDrop(Vector3 p, Vector3 v, BloodDroplets.Kind kind)
    {
        var s = self;
        if (s == null || !s.ready || failed || !Settings.Blood(Settings.HideGamePools)) return false;
        if (kind == BloodDroplets.Kind.Spray || kind == BloodDroplets.Kind.Puff) return false;
        if (v.x * v.x + v.y * v.y + v.z * v.z > 2.25f) return false;          // thrown, not dripping
        if (s.bodies.Count > 0 && s.partAt.Count == 0) return false;          // can't tell where bodies are
        foreach (var q in s.partAt)
        {
            float dx = q.x - p.x, dy = q.y - p.y, dz = q.z - p.z;
            if (dx * dx + dy * dy + dz * dz < 0.25f) return false;            // from a wound
        }
        var t = s.FindNear(s.Cell(p.x), s.Cell(p.z), p.y, 0.6f, CarrierAt(p));
        if (t == null || !t.Ready || t.IsWall || s.WetAt(t, p) < 0.0002f) return false;
        overflowDropsStopped++;
        return true;
    }

    private static readonly List<Vector3> depositNormals = new();   // in step with `deposits`
    private static int wallDepositsSeen;

    private readonly List<WallPlane> planes = new();
    private readonly Dictionary<(int, int, int), Tile> wallTiles = new();   // (plane, u, v)
    private readonly HashSet<(int, int, int)> bareWall = new();             // scanned: no wall surface there
    private int nextPlaneId;

    // Blood draining off edges, per wetness-map block (16 x 16 per tile): the total drained so far
    // as last read back, the cell most of it went into, how much of that total has been handled,
    // and blood waiting until there is a drop's worth.
    private float[] drainNow, drainCell, drainSeen, drainPending;
    private struct Drain { public int Tile, Block, Cell; public float Ml; }
    private readonly List<Drain> drains = new();
    private int dripsSinceLog, spillsSinceLog, faceSpillsSinceLog;
    private int edgeDripsLogged, wallHitsLogged;                  // DebugLog: the first few of each
    private float drippedMlSinceLog;
    private const float LedgeDrop = 0.04f;          // as LEDGE in the sim shader: a sheer drop between two cells

    // The game paints droplets that hit walls itself and (almost) never reports them as deposits,
    // so CarlFlow follows each sizeable droplet the game throws (it sees every launch through the
    // Emit hook) and catches where it hits a wall. Floors still come from the game's deposits.
    private struct Flight { public Vector3 P, V; public float Ml, Age, Froth, Ox; }
    private static readonly List<Flight> launched = new();   // from the Emit hook, picked up next update
    private readonly List<Flight> flights = new();
    private const float TrackMinMl = 0.002f;                  // finer mist would not show as fluid anyway
    private const int MaxFlights = 384;
    private int wallHitsSinceLog, flightsSinceLog;
    private static int dripsNotFollowed;

    internal static void TrackDrop(Vector3 pos, Vector3 vel, float ml, float sat = -1f)
    {
        if (failed || ml < TrackMinMl || float.IsNaN(ml) || launched.Count >= 512) return;
        if (!Settings.Blood(Settings.WallBlood)) return;
        // a slow drip falling straight down (a body's steady bleeding) can't reach a wall or a
        // ceiling: not followed (0.6.0: it was a ray every frame for every one of them)
        if (vel.x * vel.x + vel.z * vel.z < 0.09f && vel.y < 0.4f) { dripsNotFollowed++; return; }
        launched.Add(new Flight { P = pos, V = vel, Ml = ml, Ox = OxOfSat(sat) });
    }

    // as QueueDeposit: no wall blood on bodies, the player, or anything that moves
    private static bool WallSurfaceOk(Collider c)
    {
        if (c == null) return true;
        int layer = c.gameObject.layer;
        int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
        if ((body > 0 && layer == body) || (player > 0 && layer == player)) return false;
        if (CarrierOf(c) != null) return true;                  // (162) the lift's car and doors: its blood goes along with it
        if (IsSiteLoose(c)) return false;                       // (148) nor the building site's
        if (IsFactoryLoose(c)) return false;                    // (146) the steel works' moving machines: never a wall for blood
        return c.attachedRigidbody == null;
    }

    // Moves every followed droplet along its fall (gravity only) and checks the stretch it
    // covered this frame for a hit. A wall hit becomes a wall deposit; anything else (floor,
    // body, prop, ceiling) just ends it.
    private void StepFlights(float dt)
    {
        if (launched.Count > 0)
        {
            foreach (var l in launched)
            {
                if (flights.Count >= MaxFlights) break;
                var f = l;
                f.Froth = FrothFor(f.P);                       // foamy if it left a lung or airway wound
                flights.Add(f);
                flightsSinceLog++;
            }
            launched.Clear();
        }
        if (flights.Count == 0 || dt <= 1e-5f) return;
        dt = Math.Min(dt, 0.05f);
        int mask = ~(1 << 2) & GameBloodMask;
        int player = BloodDroplets.PlayerLayer, body = BloodDroplets.BodyLayer;
        if (player > 0) mask &= ~(1 << player);
        // just after launch a droplet is still leaving the body it came from (the game lets it
        // pass through that body's own limbs), so bodies only stop it after that
        int leaving = body > 0 ? mask & ~(1 << body) : mask;
        for (int i = flights.Count - 1; i >= 0; i--)
        {
            var f = flights[i];
            float vy = f.V.y - 9.81f * dt;
            float dx = f.V.x * dt, dy = (f.V.y + vy) * 0.5f * dt, dz = f.V.z * dt;
            float len = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            int m = f.Age < 0.12f ? leaving : mask;
            f.Age += dt;
            bool done = f.Age > 4f;
            if (!done && len > 1e-5f &&
                Physics.Raycast(f.P, new Vector3(dx / len, dy / len, dz / len), out RaycastHit hit, len, m, QueryTriggerInteraction.Ignore))
            {
                done = true;
                var n = hit.normal;
                // into an open portal: the game takes its droplet through itself
                if (PortalAt(hit.point) != null) { portalFlightsStoppedSinceLog++; n = new Vector3(0f, 1f, 0f); }
                bool ceilingHit = n.y <= -0.4f;
                // (118) the face of a press's plate: onto its own moving ceiling
                WallPlane plate = ceilingHit && Settings.Blood(Settings.CeilingBlood) ? PlateHit(hit) : null;
                if (plate != null)
                {
                    depositsSeen++;
                    splatOx = f.Ox;
                    SpatterWall(hit.point, n, f.Ml, new Vector3(f.V.x, vy, f.V.z), f.Froth, plate);
                    splatOx = 0f;
                    plateHitsSinceLog++;
                }
                else if (IsCarcass(hit.collider))
                {
                    depositsSeen++;
                    CarcassSplat(hit.collider, hit.point, n, f.Ml, new Vector3(f.V.x, vy, f.V.z), Time.time);   // (140) stuck on it, going with it
                }
                else if (SiteDeposit(hit.point, n, hit.collider, f.Ml)) depositsSeen++;      // (149) the building site's blocks, bars, drum: going with them
                else if (n.y < 0.5f && (!ceilingHit || Settings.Blood(Settings.CeilingBlood)) && WallSurfaceOk(hit.collider))
                {
                    depositsSeen++;
                    wallDepositsSeen++;
                    wallHitsSinceLog++;
                    if (Settings.DebugLog.Value && wallHitsLogged < 8)
                    {
                        wallHitsLogged++;
                        string cn = "?"; int cl = -1;
                        try { var go = hit.collider.gameObject; cn = go.name; cl = go.layer; } catch { }
                        Plugin.L.LogInfo($"Sanguine: droplet hit a wall at ({hit.point.x:0.##}, {hit.point.y:0.##}, {hit.point.z:0.##}), " +
                                         $"facing ({n.x:0.##}, {n.y:0.##}, {n.z:0.##}): '{cn}', layer {cl} {LayerMask.LayerToName(cl)}");
                    }
                    splatOx = f.Ox;
                    SpatterWall(hit.point, n, f.Ml, new Vector3(f.V.x, vy, f.V.z), f.Froth);   // knows how it hit
                    splatOx = 0f;
                }
            }
            if (done)
            {
                int last = flights.Count - 1;
                flights[i] = flights[last];
                flights.RemoveAt(last);
                continue;
            }
            f.P = new Vector3(f.P.x + dx, f.P.y + dy, f.P.z + dz);
            f.V = new Vector3(f.V.x, vy, f.V.z);
            flights[i] = f;
        }
    }

    // =====================================================================
    //  Small vector helpers (plain float math: cheap, and nothing the game's build may strip)
    // =====================================================================

    private static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

    private static Vector3 Cross(Vector3 a, Vector3 b) =>
        new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

    private static Vector3 Unit(Vector3 a)
    {
        float l = MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
        return l > 1e-6f ? new Vector3(a.x / l, a.y / l, a.z / l) : a;
    }

    // a point on a wall tile: (cu, cv) cells across and up it, `outward` metres out of its plane
    private Vector3 WallPoint(Tile t, float cu, float cv, float outward)
    {
        float a = cu * cell, b = cv * cell;
        return new Vector3(
            t.Origin.x + t.U.x * a + t.V.x * b + t.N.x * outward,
            t.Origin.y + t.U.y * a + t.V.y * b + t.N.y * outward,
            t.Origin.z + t.U.z * a + t.V.z * b + t.N.z * outward);
    }

    private static Quaternion NoRotation()
    {
        var q = new Quaternion();
        q.w = 1f;
        return q;
    }

    // the rotation whose local x, y and z axes point along the given directions
    // (orthonormal and right-handed, x = y cross z)
    private static Quaternion BasisRotation(Vector3 x, Vector3 y, Vector3 z)
    {
        float m00 = x.x, m10 = x.y, m20 = x.z;
        float m01 = y.x, m11 = y.y, m21 = y.z;
        float m02 = z.x, m12 = z.y, m22 = z.z;
        var q = new Quaternion();
        float tr = m00 + m11 + m22;
        if (tr > 0f)
        {
            float s = MathF.Sqrt(tr + 1f) * 2f;
            q.w = 0.25f * s; q.x = (m21 - m12) / s; q.y = (m02 - m20) / s; q.z = (m10 - m01) / s;
        }
        else if (m00 > m11 && m00 > m22)
        {
            float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
            q.w = (m21 - m12) / s; q.x = 0.25f * s; q.y = (m01 + m10) / s; q.z = (m02 + m20) / s;
        }
        else if (m11 > m22)
        {
            float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
            q.w = (m02 - m20) / s; q.x = (m01 + m10) / s; q.y = 0.25f * s; q.z = (m12 + m21) / s;
        }
        else
        {
            float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
            q.w = (m10 - m01) / s; q.x = (m02 + m20) / s; q.y = (m12 + m21) / s; q.z = 0.25f * s;
        }
        return q;
    }

    // =====================================================================
    //  Deposits on walls
    // =====================================================================

    // the wall a point lies on (deposits on the same flat wall share one plane, so their tiles
    // line up); a new one if none matches
    private WallPlane PlaneFor(Vector3 p, Vector3 normal)
    {
        var n = Unit(normal);
        float c = Dot(p, n);
        WallPlane best = null;
        float bestD = 0.03f;
        var on = CarrierAt(p, true);
        foreach (var pl in planes)
        {
            if (pl.Holder != null || pl.Carry != on || Dot(pl.N, n) < 0.985f) continue;      // (118: not a press's plate)
            float d = MathF.Abs(c - pl.C);
            if (d < bestD) { bestD = d; best = pl; }
        }
        if (best != null) return best;

        float upAlong = 1f - n.y * n.y;
        bool ceiling = n.y < -0.4f;
        if (upAlong < 1e-3f && !ceiling) return null;         // level floor: not a wall
        if (planes.Count >= MaxPlanes)
        {
            int unused = planes.FindIndex(x => x.Tiles <= 0);
            if (unused < 0) return null;
            int id = planes[unused].Id;
            bareWall.RemoveWhere(k => k.Item1 == id);
            planes.RemoveAt(unused);
        }
        // V: straight up the wall (world up with the wall's normal taken out); U: level, along it.
        // A flat ceiling has no "up" along it: any level direction will do.
        var v = upAlong > 0.01f
            ? Unit(new Vector3(-n.x * n.y, upAlong, -n.z * n.y))
            : Unit(new Vector3(-n.x * n.z, -n.y * n.z, 1f - n.z * n.z));
        var plane = new WallPlane { Id = nextPlaneId++, N = n, U = Cross(n, v), V = v, C = c, Ceiling = ceiling, Carry = on };
        if (on != null) { plane.Su = Dot(on.Moved, plane.U); plane.Sv = Dot(on.Moved, plane.V); }
        planes.Add(plane);
        return plane;
    }

    // Like Spatter on floors (a random size, plus small satellite drops thrown around it), laid
    // out in the wall's plane. No crown of flying droplets: those fly up off floors.
    // `vel`: how the drop was moving when it hit, if known. A drop hitting a wall at an angle
    // carries on along it a little: its splat is stretched along its path (longer the faster
    // and more glancing the hit), with its satellite specks thrown on ahead, like real spatter.
    // `froth`: how foamy it is (lung and airway wounds), 0..1.
    private void SpatterWall(Vector3 p, Vector3 n, float ml, Vector3 vel = default, float froth = 0f, WallPlane onto = null)
    {
        if (!Settings.BloodOn) return;
        var pl = onto ?? PlaneFor(p, n);
        if (pl == null) return;
        float vary = Math.Clamp(Settings.SplatterVariation.Value, 0f, 2f);
        // (165) a fine drop is a mark of its own, smaller than the fluid's cells and drawn out the way it was going (FlowCore.Specks.cs)
        bool fine = SpecksOn(pl, p);
        if (fine && ml < SpeckMl && ml > 0f) { LaySpeck(pl, p, ml, Dot(vel, pl.U), Dot(vel, pl.V), Dot(vel, pl.N)); return; }
        if (vary <= 0f || ml < 0.01f) { RouteWall(pl, p, ml, froth); return; }     // fine mist: no satellites

        float s = 0.9f * vary;
        float total = ml * Math.Clamp(MathF.Exp(Gauss() * s - 0.5f * s * s), 0.06f, 3.5f);
        float mainShare = Math.Clamp(1f - vary * (0.15f + 0.4f * (float)rng.NextDouble()), 0.3f, 1f);
        int specks = fine ? Math.Clamp((int)((2f + rng.NextDouble() * (3f + 9f * MathF.Sqrt(total)) * vary) * WallSpray), 1, 24) : 0;
        float mainMl = fine ? total - Math.Min(total * (1f - mainShare), 0.06f * specks) : total * mainShare;
        float mainSigma = (Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(mainMl)) * WallSplatScale;

        // the hit's motion along the wall
        float vu = Dot(vel, pl.U), vv = Dot(vel, pl.V);
        float along = MathF.Sqrt(vu * vu + vv * vv);
        float throwDir, spread;
        if (along > 0.6f)
        {
            float du = vu / along, dv = vv / along;
            float into = MathF.Max(0.3f, MathF.Abs(Dot(vel, pl.N)));
            float len = Math.Clamp(mainSigma * 1.5f * (along / into) * (0.6f + 0.8f * (float)rng.NextDouble()), 0.004f, 0.07f);
            var end = new Vector3(p.x + (pl.U.x * du + pl.V.x * dv) * len,
                                  p.y + (pl.U.y * du + pl.V.y * dv) * len,
                                  p.z + (pl.U.z * du + pl.V.z * dv) * len);
            RouteWallStreak(pl, p, end, mainMl, Math.Max(mainSigma * 0.8f, cell * 0.6f), froth);
            throwDir = MathF.Atan2(dv, du);
            spread = 0.45f;
        }
        else
        {
            RouteWall(pl, p, mainMl, froth);
            throwDir = (float)(rng.NextDouble() * Math.PI * 2);
            spread = 1.1f;
        }

        float rest = total - mainMl;
        if (rest <= 0f) return;
        if (fine) { ThrowSpecks(pl, p, rest, specks, throwDir, spread < 1f, mainSigma); return; }
        int k = Math.Clamp(1 + (int)(rng.NextDouble() * (3.0 + 4.0 * Math.Sqrt(total)) * vary), 1, 10);
        Span<float> w = stackalloc float[10];
        float wsum = 0f;
        for (int i = 0; i < k; i++) { float r = (float)rng.NextDouble(); w[i] = 0.05f + r * r; wsum += w[i]; }
        for (int i = 0; i < k; i++)
        {
            float a = throwDir + Gauss() * spread;
            float dist = mainSigma * (1.8f + (spread < 1f ? 9f : 6f) * (float)rng.NextDouble());
            float cu = MathF.Cos(a) * dist, cv = MathF.Sin(a) * dist;
            var q = new Vector3(p.x + pl.U.x * cu + pl.V.x * cv, p.y + pl.U.y * cu + pl.V.y * cv, p.z + pl.U.z * cu + pl.V.z * cv);
            RouteWall(pl, q, rest * w[i] / wsum, froth);
        }
    }

    private void RouteWall(WallPlane pl, Vector3 p, float ml, float froth = 0f)
    {
        if (!Settings.BloodOn) return;
        if (PortalTake(p, ml)) return;                         // onto an open portal: it goes through
        // (157) as on floors (Route): no patch of its own for a fine speck while a pile of them waits to be scanned
        if (ml < 0.35f && bakesWaiting > 30 && !wallTiles.ContainsKey((pl.Id, PU(pl, p), PV(pl, p)))) { specksSkipped++; return; }
        var t = WallTileAt(pl, PU(pl, p), PV(pl, p));
        if (t == null)
        {
            // no wall surface here after all (or no room for another tile): it falls to the floor
            DropToFloor(new Vector3(p.x + pl.N.x * 0.02f, p.y, p.z + pl.N.z * 0.02f), ml);
            return;
        }
        t.LastWet = Time.time;
        if (!t.Ready)
        {
            if (t.Pending.Count < 1024) t.Pending.Add(new PendingDrop { P = p, Ml = ml, Froth = froth });
            return;
        }
        Splat(t, p, ml, froth);
        // a big drop will run down: get the wall below ready before it gets there
        if (t.Nb[2] == null && ml > 0.05f && t.LocalV(p) < S * 0.5f) WallNeighbour(t, 2);
    }

    // A narrow streak of blood on a wall from a down to b (blood poured over an edge).
    private void RouteWallStreak(WallPlane pl, Vector3 a, Vector3 b, float ml, float sigmaWanted = 0f, float froth = 0f)
    {
        if (!Settings.BloodOn) return;
        if (PortalTake(new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f), ml)) return;
        var t = WallTileAt(pl, PU(pl, a), PV(pl, a));
        if (t == null) { RouteWall(pl, a, ml, froth); return; }
        t.LastWet = Time.time;
        if (!t.Ready)
        {
            // first pour onto this face: put it in as drops along the streak once it is scanned
            if (t.Pending.Count < 1020)
                for (int k = 0; k < 3; k++)
                {
                    float f = (k + 0.5f) / 3f;
                    t.Pending.Add(new PendingDrop { P = new Vector3(a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f, a.z + (b.z - a.z) * f), Ml = ml / 3f, Froth = froth });
                }
            return;
        }
        float vol = ml * 1e-6f * Settings.VolumeScale.Value;
        float sigma = sigmaWanted > 0f ? Math.Clamp(sigmaWanted, cell * 0.45f, 0.05f) : Math.Max(cell * 0.6f, 0.004f);
        float len = MathF.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y) + (b.z - a.z) * (b.z - a.z));
        float amp = vol / (2f * MathF.PI * sigma * sigma + len * MathF.Sqrt(2f * MathF.PI) * sigma);
        AddSplat(t, a, sigma / cell, amp, froth, b);
        // the parts of it that reach into the tiles round this one (only the tile below before
        // 0.6.3: a smear running sideways off its tile was cut off square at the tile's edge)
        float reach = 3f * sigma;
        float ua = t.LocalU(a), ub = t.LocalU(b), va = t.LocalV(a), vb = t.LocalV(b);
        Span<float> dist = stackalloc float[4];
        dist[0] = Math.Min(ua, ub); dist[1] = S - Math.Max(ua, ub);
        dist[2] = Math.Min(va, vb); dist[3] = S - Math.Max(va, vb);
        for (int d = 0; d < 4; d++)
        {
            if (dist[d] > reach) continue;
            var nb = d == 2 ? WallNeighbour(t, 2) : SpawnNeighbour(t, d);
            if (nb != null) { nb.LastUsed = t.LastWet; SplatOnto(nb, a, sigma / cell, amp, froth, b); }
        }
    }

    // A dry wipe mark on a wall from a to b (no liquid, so it can't run): `peak` m of dried blood in its middle.
    // Only on tiles already live; the first touch of a wall has made them.
    private void WallStainLine(WallPlane pl, Vector3 a, Vector3 b, float peak, float sigma)
    {
        var t = WallTileAt(pl, PU(pl, a), PV(pl, a));
        if (t == null || !t.Ready || peak <= 0f) return;
        void On(Tile n)
        {
            if (n == null || !n.Ready || splatA.Count >= MaxSplats) return;
            int tx = n.Index % T, tz = n.Index / T;
            splatA.Add(new Vector4(tx * R + n.LocalU(a) / cell, tz * R + n.LocalV(a) / cell, sigma / cell, peak));
            splatB.Add(new Vector4(n.Index, 2000.5f, tx * R + n.LocalU(b) / cell, tz * R + n.LocalV(b) / cell));
            n.LastFed = Time.time;
        }
        On(t);
        float reach = 3f * sigma, ua = t.LocalU(a), ub = t.LocalU(b), va = t.LocalV(a), vb = t.LocalV(b);
        if (Math.Min(ua, ub) < reach) On(SpawnNeighbour(t, 0));
        if (S - Math.Max(ua, ub) < reach) On(SpawnNeighbour(t, 1));
        if (Math.Min(va, vb) < reach) On(WallNeighbour(t, 2));
        if (S - Math.Max(va, vb) < reach) On(SpawnNeighbour(t, 3));
    }

    // A smear on a wall or ceiling from a to b, `width` across (0.6.3). An even band read as
    // paint: square, flat, and never deep enough anywhere to run. Now uneven streaks that start
    // and stop at different places and wander a little, fading along the stroke, plus beads
    // where the blood gathers: on walls those run down, on ceilings they hang and drip. What
    // stays put is a thin film, the stain.
    private void LaySmearBand(WallPlane pl, Vector3 a, Vector3 b, float width, float ml)
    {
        if (ml < 0.005f) return;
        var ab = new Vector3(b.x - a.x, b.y - a.y, b.z - a.z);
        float au = Dot(ab, pl.U), av = Dot(ab, pl.V);
        float len = MathF.Sqrt(au * au + av * av);
        width = Math.Clamp(width, 0.01f, 0.4f);
        if (len < 0.01f)
        {
            // pressed on, hardly moved: a blotch of a few beads
            for (int i = 0; i < 3; i++)
            {
                float ou = Rnd() * width * 0.35f, ov = Rnd() * width * 0.35f;
                RouteWall(pl, new Vector3(a.x + pl.U.x * ou + pl.V.x * ov, a.y + pl.U.y * ou + pl.V.y * ov, a.z + pl.U.z * ou + pl.V.z * ov), ml / 3f);
            }
            return;
        }
        // across the stroke, in the wall's plane
        float cu = -av / len, cv = au / len;
        var across = new Vector3(pl.U.x * cu + pl.V.x * cv, pl.U.y * cu + pl.V.y * cv, pl.U.z * cu + pl.V.z * cv);
        Vector3 At(float f, float o) => new(a.x + ab.x * f + across.x * o, a.y + ab.y * f + across.y * o, a.z + ab.z * f + across.z * o);

        int n = Math.Clamp(2 + (int)(width / 0.025f), 3, 7);
        // (0.6.4) was 0.6, with much lighter light streaks and wide gaps at the ends: thin and broken up
        float streakMl = ml * 0.78f, beadMl = ml - streakMl;
        Span<float> w = stackalloc float[7];
        float sum = 0f;
        for (int i = 0; i < n; i++) { float r = (float)rng.NextDouble(); w[i] = 0.5f + 1.2f * r * r; sum += w[i]; }
        float lane = width * 0.9f / n;
        for (int i = 0; i < n; i++)
        {
            float o = ((i + 0.5f) / n - 0.5f) * width * 0.9f + Rnd() * lane * 0.3f;
            float f0 = (float)rng.NextDouble() * 0.1f, f1 = 1f - (float)rng.NextDouble() * 0.15f;
            if (f1 - f0 < 0.2f) f1 = Math.Min(1f, f0 + 0.2f);
            // heavier streaks are narrower ridges (deep enough to run), light ones a wide thin film
            float sigma = Math.Clamp(lane * (w[i] > 1.1f ? 0.42f : 0.62f), cell * 0.5f, 0.02f);
            float share = streakMl * w[i] / sum;
            // three pieces, each wandering off the last, holding less blood along the stroke
            float oPrev = o, fPrev = f0;
            for (int s = 0; s < 3; s++)
            {
                float fNext = f0 + (f1 - f0) * (s + 1) / 3f;
                float oNext = o + Rnd() * lane * 0.35f;
                RouteWallStreak(pl, At(fPrev, oPrev), At(fNext, oNext), share * (s == 0 ? 0.39f : s == 1 ? 0.33f : 0.28f), sigma);
                oPrev = oNext; fPrev = fNext;
            }
        }
        // where the blood gathers (most at the stroke's end). Walls: one or two places, as the start of a run,
        // enough to go on down (0.6.4: up to five round drops, most too small to: they stayed on the film as
        // beads). Ceilings: drops, to hang.
        int beads = pl.Ceiling ? 2 + (int)Math.Min(3f, len / 0.15f) : beadMl > 0.5f ? 2 : 1;
        for (int i = 0; i < beads; i++)
        {
            float f = i == 0 ? 0.92f + 0.08f * (float)rng.NextDouble() : 0.15f + 0.8f * (float)rng.NextDouble();
            float bit = beads == 1 ? beadMl : beadMl * (i == 0 ? 0.4f : 0.6f / (beads - 1));
            GatherAt(pl, At(f, Rnd() * width * 0.4f), bit);
        }
    }

    // Blood gathering in one place of a smear: on a ceiling a drop, on a wall the first few cm of a run
    private void GatherAt(WallPlane pl, Vector3 p, float ml)
    {
        if (pl.Ceiling) { RouteWall(pl, p, ml); return; }
        float down = 0.02f + 0.03f * (float)rng.NextDouble(), side = Rnd() * 0.003f;
        var q = new Vector3(p.x - pl.V.x * down + pl.U.x * side, p.y - pl.V.y * down + pl.U.y * side, p.z - pl.V.z * down + pl.U.z * side);
        RouteWallStreak(pl, p, q, ml, cell * 0.6f);
    }

    // =====================================================================
    //  Wall tiles
    // =====================================================================

    private Tile WallTileAt(WallPlane pl, int iu, int iv)
    {
        var key = (pl.Id, iu, iv);
        if (wallTiles.TryGetValue(key, out var t)) return t;
        if (bareWall.Contains(key)) return null;
        return CreateWallTile(pl, iu, iv);
    }

    private Tile WallNeighbour(Tile t, int d)
    {
        if (t.Nb[d] != null) return t.Nb[d];
        if (t.Plane == null) return null;
        var nb = WallTileAt(t.Plane, t.Ix + Dx[d], t.Iz + Dz[d]);
        if (nb != null && t.Nb[d] == null && nb.Nb[d ^ 1] == null)
        {
            t.Nb[d] = nb;
            nb.Nb[d ^ 1] = t;
            nbrDirty = true;
        }
        return nb;
    }

    private Tile CreateWallTile(WallPlane pl, int iu, int iv)
    {
        int idx = AllocIndex();
        if (idx < 0) return null;
        float a = iu * S + pl.Su, b = iv * S + pl.Sv;
        var o = new Vector3(pl.U.x * a + pl.V.x * b + pl.N.x * pl.C,
                            pl.U.y * a + pl.V.y * b + pl.N.y * pl.C,
                            pl.U.z * a + pl.V.z * b + pl.N.z * pl.C);
        var t = new Tile
        {
            Index = idx, Ix = iu, Iz = iv, IsWall = true, IsCeiling = pl.Ceiling, Plane = pl, Carry = pl.Carry,
            Origin = o, U = pl.U, V = pl.V, N = pl.N,
            X0 = o.x, Z0 = o.z, BaseY = o.y,
            LastWet = Time.time
        };
        slots[idx] = t;
        wallTiles[(pl.Id, iu, iv)] = t;
        pl.Tiles++;
        bakeQueue.Add(t);
        clearOps.Add(idx);
        bool revived = pl.Holder == null && pl.Carry == null && SettledRevive(t);      // (0.6.4) a settled tile here comes back whole (118: not on a press's plate)
        if (!revived) { t.Bed = new float[R * R]; t.Off = new float[R * R]; if (pl.Holder == null && pl.Carry == null) GhostRevive(t); }
        ResetDrains(idx);
        for (int d = 0; d < 4; d++)
            if (wallTiles.TryGetValue((pl.Id, iu + Dx[d], iv + Dz[d]), out var nb) && nb.Nb[d ^ 1] == null)
            {
                t.Nb[d] = nb;
                nb.Nb[d ^ 1] = t;
            }
        nbrDirty = true;
        if (revived) { bakeQueue.Remove(t); FinishBake(t, true); }  // its scan was kept: ready at once
        return t;
    }

    // Scan one row of a wall tile. A cell holds blood where a ray from just in front of the plane
    // finds the wall's surface facing out (up to WallProbe off the plane; its height is the world
    // height of that surface, its offset how far out it stands), with open air in front of it.
    // Anything else is a drop-off: no wall there (a doorway, past a corner), or something in
    // front of it (the floor, a shelf, a box against the wall).
    // One cell; returns the physics queries it took. Wall tiles are scanned like floors (see
    // FlowCore.BakeTile): a coarse lattice of these, then 8 x 8 blocks filled in (BakeWallBlock)
    // where the wall is flat and clear, else cell by cell. (0.5.4 and before: every cell, ~33k
    // queries per tile, which held up everything else when a spray hit several walls.)
    private int ScanWallCell(Tile t, int x, int z)
    {
        var n = t.N;
        var back = new Vector3(-n.x, -n.y, -n.z);
        var s = WallPoint(t, x + 0.5f, z + 0.5f, 0f);
        var from = new Vector3(s.x + n.x * WallProbe, s.y + n.y * WallProbe, s.z + n.z * WallProbe);
        float bed = Void, off = 0f;
        int queries = 1;
        if (Rays.Cast(from, back, out RaycastHit hit, WallProbe * 2f, bakeMask))
        {
            Vector3 hn = hit.m_Normal;
            if (hn.x * n.x + hn.y * n.y + hn.z * n.z > 0.8f && (!LooseHit(hit, t.Carry) || OnItsPlate(t, hit)))
            {
                Vector3 hp = hit.m_Point;
                var front = new Vector3(hp.x + n.x * 0.012f, hp.y + n.y * 0.012f, hp.z + n.z * 0.012f);
                queries++;
                if (!Rays.Sphere(front, 0.006f, bakeMask) || OnlyPlaten(front, 0.006f, t.Carry))
                {
                    // ceilings: only a tiny unevenness, so blood creeps into slightly low spots
                    // and gathers there into hanging drops (walls: ridges that make runs wander)
                    bed = hp.y - PlateDy(t) + (t.IsCeiling ? CeilingRelief(t, hp) : WallRelief(t, hp));
                    off = (hp.x - s.x) * n.x + (hp.y - s.y) * n.y + (hp.z - s.z) * n.z;
                }
            }
        }
        t.Bed[z * R + x] = bed;
        t.Off[z * R + x] = off;
        return queries;
    }

    private const float FlatWallBlock = 0.004f;    // corners this close to one plane: one flat piece of wall

    // One 8 x 8 block of a wall tile; returns the physics queries it took.
    private int BakeWallBlock(Tile t, int bx, int bz)
    {
        int x0 = bx * BakeBlock, z0 = bz * BakeBlock;
        int x1 = Math.Min(x0 + BakeBlock, R) - 1, z1 = Math.Min(z0 + BakeBlock, R) - 1;
        int cx0 = LatticeCell(bx), cx1 = LatticeCell(bx + 1), cz0 = LatticeCell(bz), cz1 = LatticeCell(bz + 1);
        int i00 = cz0 * R + cx0, i10 = cz0 * R + cx1, i01 = cz1 * R + cx0, i11 = cz1 * R + cx1;
        bool open00 = t.Bed[i00] > Void + 1f, open10 = t.Bed[i10] > Void + 1f, open01 = t.Bed[i01] > Void + 1f, open11 = t.Bed[i11] > Void + 1f;
        float o00 = t.Off[i00], o10 = t.Off[i10], o01 = t.Off[i01], o11 = t.Off[i11];
        float lo = Math.Min(Math.Min(o00, o10), Math.Min(o01, o11));
        float hi = Math.Max(Math.Max(o00, o10), Math.Max(o01, o11));
        float cu = (x0 + x1 + 1) * 0.5f, cv = (z0 + z1 + 1) * 0.5f;            // block centre, in cells
        float hu = (x1 + 1 - x0) * 0.5f * cell, hv = (z1 + 1 - z0) * 0.5f * cell;
        var rot = BasisRotation(t.U, t.N, t.V);                               // box x = U, y = N, z = V
        int queries = 0;

        if (open00 && open10 && open01 && open11 && hi - lo <= FlatWallBlock)
        {
            // flat wall at the corners: is anything in front of the block, out to where the rays start?
            float near = hi + 0.003f, far = WallProbe + 0.002f;
            if (far - near > 0.004f)
            {
                queries++;
                var c = WallPoint(t, cu, cv, (near + far) * 0.5f);
                if (!BoxBlocked(c, new Vector3(hu, (far - near) * 0.5f, hv), rot))
                {
                    float sx = cx1 > cx0 ? 1f / (cx1 - cx0) : 0f, sz = cz1 > cz0 ? 1f / (cz1 - cz0) : 0f;
                    for (int z = z0; z <= z1; z++)
                    {
                        float fz = (z - cz0) * sz;
                        for (int x = x0; x <= x1; x++)
                        {
                            float fx = (x - cx0) * sx;
                            float a = o00 + (o10 - o00) * fx, b = o01 + (o11 - o01) * fx;
                            float off = a + (b - a) * fz;
                            var hp = WallPoint(t, x + 0.5f, z + 0.5f, off);
                            t.Off[z * R + x] = off;
                            t.Bed[z * R + x] = hp.y - PlateDy(t) + (t.IsCeiling ? CeilingRelief(t, hp) : WallRelief(t, hp));   // as ScanWallCell
                        }
                    }
                    bakeBlocksFilled++;
                    return queries;
                }
            }
        }
        else if (!open00 && !open10 && !open01 && !open11)
        {
            // no wall at any corner: if nothing at all is within reach of the plane, none in between
            queries++;
            if (!BoxBlocked(WallPoint(t, cu, cv, 0f), new Vector3(hu, WallProbe, hv), rot))
            {
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) { t.Bed[z * R + x] = Void; t.Off[z * R + x] = 0f; }
                bakeBlocksFilled++;
                return queries;
            }
        }

        // an edge, a corner, a pipe, something against the wall: every cell (the corners are done)
        int st = Math.Max(1, t.Rough);                                         // (157: roughly at first when many wait)
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (IsLatticeCell(x) && IsLatticeCell(z)) continue;
                int rx = (x - x0) % st, rz = (z - z0) % st;
                if (rx == 0 && rz == 0) { queries += ScanWallCell(t, x, z); continue; }
                int from = (z - rz) * R + x - rx, to = z * R + x;
                float off = t.Off[from];
                t.Off[to] = off;
                if (t.Bed[from] <= Void + 1f) { t.Bed[to] = t.Bed[from]; continue; }
                var hp = WallPoint(t, x + 0.5f, z + 0.5f, off);                // (its own height: blood runs down over it)
                t.Bed[to] = hp.y - PlateDy(t) + (t.IsCeiling ? CeilingRelief(t, hp) : WallRelief(t, hp));
            }
        bakeBlocksScanned++;
        return queries;
    }

    // Invisible unevenness of a wall (only the sim sees it; the surface is drawn where the wall
    // really is). Ridges a couple of centimetres apart across the wall that change slowly going
    // down tilt runs to one side then the other, so they wander, bend round, split and merge
    // instead of falling in straight lines. On top of that, broad gentle slopes (~15 cm across)
    // send runs drifting diagonally for a while, one way here and the other way a little further
    // along. Kept so that blood always keeps going down overall: no layer can tilt a run back up.
    private static float WallRelief(Tile t, Vector3 p)
    {
        if (t.Carry != null) p = p - t.Carry.Moved;
        float u = Dot(p, t.U), v = Dot(p, t.V);
        float drift = ValueNoise(u / 0.12f + 5.3f, v / 0.2f + 2.9f);                 // diagonal drift
        float meander = 0.8f * ValueNoise(u / 0.02f + 3.1f, v / 0.09f + 7.7f)
                      + 0.2f * ValueNoise(u / 0.008f + 11.3f, v / 0.03f + 1.9f);   // wiggles
        return 0.03f * (drift - 0.5f) * 2f + 0.006f * (meander - 0.5f) * 2f;
    }

    // Under a ceiling: gentle low spots ~4 cm apart, about a millimetre deep, where blood gathers.
    private static float CeilingRelief(Tile t, Vector3 p)
    {
        if (t.Carry != null) p = p - t.Carry.Moved;
        float u = Dot(p, t.U), v = Dot(p, t.V);
        float n = 0.7f * ValueNoise(u / 0.04f + 7.1f, v / 0.04f + 3.3f) + 0.3f * ValueNoise(u / 0.015f + 1.7f, v / 0.015f + 9.4f);
        return 0.001f * (n - 0.5f) * 2f;
    }

    // Where something stands out below on the wall (the floor, a shelf, a ledge), the wall ends
    // for blood running down: it drips off there. The per-cell check can miss a paper-thin floor,
    // so each column is also looked down along from its highest open cell. Returns false, and
    // drops the tile, when there is no wall surface in it at all.
    private bool FinishWallScan(Tile t, bool again = false)
    {
        int open = 0;
        var down = new Vector3(-t.V.x, -t.V.y, -t.V.z);
        for (int x = 0; x < R; x++)
        {
            int top = -1;
            for (int z = R - 1; z >= 0; z--)
                if (t.Bed[z * R + x] > Void + 1f) { top = z; break; }
            if (top < 0) continue;
            var from = WallPoint(t, x + 0.5f, top + 0.5f, t.Off[top * R + x] + 0.012f);
            float reach = (top + 0.5f) * cell;
            if (!t.IsCeiling && reach > cell && Physics.Raycast(from, down, out RaycastHit hit, reach, bakeMask, QueryTriggerInteraction.Ignore)
                && Dot(hit.normal, t.V) > 0.5f)
            {
                float ledge = t.LocalV(hit.point) / cell;            // in cells up the tile
                for (int z = 0; z <= top && z < ledge; z++) t.Bed[z * R + x] = Void;
            }
            for (int z = 0; z <= top; z++)
                if (t.Bed[z * R + x] > Void + 1f) open++;
        }
        if (open > 0) return true;
        if (again) return false;                               // (157: looked at in full later: left as it was)

        if (t.Plane != null) bareWall.Add((t.Plane.Id, t.Ix, t.Iz));
        foreach (var d in t.Pending)
            DropToFloor(new Vector3(d.P.x + t.N.x * 0.02f, d.P.y, d.P.z + t.N.z * 0.02f), d.Ml);
        t.Pending.Clear();
        Release(t);
        free.Push(t.Index);
        return false;
    }

    // =====================================================================
    //  Drips off edges (walls meeting the floor, shelves, ledges)
    // =====================================================================

    private void ResetDrains(int idx)
    {
        if (drainSeen == null) return;
        int size = T * CoverBlocks, tx = idx % T, tz = idx / T;
        for (int z = 0; z < CoverBlocks; z++)
            for (int x = 0; x < CoverBlocks; x++)
            {
                int i = (tz * CoverBlocks + z) * size + tx * CoverBlocks + x;
                drainSeen[i] = 0f;
                drainPending[i] = 0f;
                ResetHang(i);
            }
    }

    // After each wetness-map read: how much more blood has drained off an edge in each block since
    // last time. Once a drop's worth has gathered, it is queued to drip.
    private void CollectDrains()
    {
        int size = T * CoverBlocks;
        if (drainSeen == null) { drainSeen = new float[size * size]; drainPending = new float[size * size]; }
        float toMl = cell * cell * 1e6f / Math.Max(0.01f, Settings.VolumeScale.Value);   // depth sum -> game ml
        for (int ti = 0; ti < slots.Length; ti++)
        {
            var t = slots[ti];
            if (t == null || !t.Ready) continue;
            int tx = ti % T, tz = ti / T;
            for (int bz = 0; bz < CoverBlocks; bz++)
            {
                int row = (tz * CoverBlocks + bz) * size + tx * CoverBlocks;
                for (int bx = 0; bx < CoverBlocks; bx++)
                {
                    int i = row + bx;
                    float total = drainNow[i];
                    float delta = total - drainSeen[i];
                    if (delta == 0f) continue;
                    drainSeen[i] = total;
                    if (delta < 0f) continue;                      // wiped (tile reused): count on from here
                    drainPending[i] += delta * toMl;
                    if (delta * toMl > 0.002f) t.StirredAt = Time.time;             // (still running over an edge)
                    if (drainPending[i] < MinDripMl) continue;
                    if (drains.Count < 256)
                        drains.Add(new Drain { Tile = ti, Block = bz * CoverBlocks + bx, Cell = (int)(drainCell[i] + 0.5f), Ml = drainPending[i] });
                    drainPending[i] = 0f;
                }
            }
        }
    }

    private void ProcessDrains()
    {
        if (drains.Count == 0) return;
        int bs = R / CoverBlocks;
        foreach (var dr in drains)
        {
            var t = slots[dr.Tile];
            if (t == null || !t.Ready) continue;
            int bx = dr.Block % CoverBlocks, bz = dr.Block / CoverBlocks;
            int c = Math.Clamp(dr.Cell, 0, bs * bs - 1);
            int sx = bx * bs + c % bs, sz = bz * bs + c / bs;     // the cell it went over the edge from
            if (t.IsWall) DripOffWall(t, sx, sz, dr.Ml);
            else SpillOffFloor(t, sx, sz, dr.Ml);
        }
        drains.Clear();
    }

    // scanned height of the cell next to (x, z) in direction d, looking into the neighbouring
    // tile when it is across the edge; false when there is no tile there
    private bool NeighbourBed(Tile t, int x, int z, int d, out float bed)
    {
        int nx = x + Dx[d], nz = z + Dz[d];
        bed = 0f;
        if (nx >= 0 && nz >= 0 && nx < R && nz < R) { bed = t.Bed[nz * R + nx]; return true; }
        var nb = t.Nb[d];
        if (nb == null || !nb.Ready) return false;
        bed = nb.Bed[((nz + R) % R) * R + (nx + R) % R];
        return true;
    }

    // Blood ran off the bottom (or a side) of a wall's surface: onto the floor at its foot, or as
    // drips from a higher ledge.
    private void DripOffWall(Tile t, int sx, int sz, float ml)
    {
        float off = t.Off[sz * R + sx];
        for (int k = 0; k < 3; k++)
        {
            int d = k == 0 ? 2 : k - 1;                           // down, then left and right
            if (!NeighbourBed(t, sx, sz, d, out float bn) || bn > Void + 1f) continue;
            Drip(WallPoint(t, sx + 0.5f + Dx[d] * 0.5f, sz + 0.5f + Dz[d] * 0.5f, off + 0.012f), t.N, ml);
            return;
        }
        Drip(WallPoint(t, sx + 0.5f, sz, off + 0.012f), t.N, ml);
    }

    // Blood went over the edge of a floor: a ledge, a step, a table's edge. It carries on down
    // the face below the edge as wall blood (where there is one), else it drips straight off.
    private void SpillOffFloor(Tile t, int sx, int sz, float ml)
    {
        float b = t.Bed[sz * R + sx];
        if (b < Void + 1f || b > Wall - 1f) return;
        int best = -1;
        float bestDrop = LedgeDrop;
        for (int d = 0; d < 4; d++)
        {
            if (!NeighbourBed(t, sx, sz, d, out float bn) || bn > Wall - 1f) continue;
            float drop = bn < Void + 1f ? 100f : b - bn;
            if (drop > bestDrop) { bestDrop = drop; best = d; }
        }
        var centre = new Vector3(t.X0 + (sx + 0.5f) * cell, b, t.Z0 + (sz + 0.5f) * cell);
        if (best < 0) { Drip(new Vector3(centre.x, b + 0.004f, centre.z), new Vector3(0, 1, 0), ml); return; }
        var dir = new Vector3(Dx[best], 0f, Dz[best]);
        var lip = new Vector3(centre.x + Dx[best] * cell * 0.5f, b, centre.z + Dz[best] * cell * 0.5f);
        OverEdge(t, sx, sz, best, lip, dir, ml);
    }

    private void SpillOver(Vector3 lip, Vector3 dir, float ml)
    {
        spillsSinceLog++;
        // (a lot at once: the face can't hold all of it, the rest pours off)
        float onFace = ml > 4f ? 4f + (ml - 4f) * 0.4f : ml;
        if (ClingToFace(lip, dir, onFace)) ml -= onFace;
        if (ml <= 0.001f) return;
        // nothing under the edge to run down (an overhang, a thin top): it drips off
        Drip(new Vector3(lip.x + dir.x * 0.008f, lip.y - 0.004f, lip.z + dir.z * 0.008f), dir, ml);
    }

    // Blood leaving an edge. Where a wall meets the floor it simply runs onto the floor fluid; from
    // anywhere higher (a shelf, a ledge, a table's edge) it falls as one of the game's droplets
    // and lands like any other drop.
    private void Drip(Vector3 at, Vector3 away, float ml)
    {
        dripsSinceLog++;
        drippedMlSinceLog += ml;
        bool below = Physics.Raycast(at, Vector3.down, out RaycastHit hit, 4f, bakeMask, QueryTriggerInteraction.Ignore)
                     && hit.normal.y > 0.5f;
        if (below && at.y - hit.point.y < 0.05f)
        {
            var p = hit.point;
            float hl = MathF.Sqrt(away.x * away.x + away.z * away.z);
            if (hl > 1e-3f) p = new Vector3(p.x + away.x / hl * 0.01f, p.y, p.z + away.z / hl * 0.01f);
            Route(p, ml);
            return;
        }
        if (PourOff(at, away, ml)) return;
        float d = Math.Clamp(MathF.Cbrt(6f * ml * 1e-6f / MathF.PI), 0.0015f, 0.006f);
        var v = new Vector3(away.x * 0.05f, away.y * 0.05f - 0.05f, away.z * 0.05f);
        if (Settings.DebugLog.Value && edgeDripsLogged < 6 && (!below || at.y - hit.point.y > 0.3f))
        {
            edgeDripsLogged++;
            Plugin.L.LogInfo($"Sanguine: drip off an edge at ({at.x:0.##}, {at.y:0.##}, {at.z:0.##}), " +
                             (below ? $"{at.y - hit.point.y:0.##} m above the floor" : "nothing below"));
        }
        if (FlyBudget() && Droplets.Launch(at, v, d, BloodDroplets.Kind.Drip, ml)) return;
        if (below) Route(hit.point, ml);
    }
}
