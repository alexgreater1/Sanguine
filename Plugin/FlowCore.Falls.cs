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
/// Blood going over an edge: stairs, ledges, a table (0.6.4; owner: pushed down a step it "sort of magically
/// appears on the next one"). The sim takes blood off at an edge and adds it up (DRAIN); the plugin reads that
/// back and carries it on. Before, all of a reading went on as one small droplet or one streak.
///  * Shoved over (a foot, a limb, a prop sweeping through it): whatever pushes blood towards an edge sweeps what
///    lies between it and the edge along (SweepOver), and that goes over as a body of liquid: a swarm of Globs, each
///    on its own way, drawn as one wet skin (BlobSkin.cs). It lands on the step below with a splash, part stays,
///    the rest slides on, spreads, and goes over the next edge too. A share of it clings to the face of the step.
///    (Owner, after the first build: "more of it should splash down instead of just droplets".)
///  * Running over by itself: down the face as before, and where there is no face it pours off as a string of
///    drops for as long as it lasts.
/// </summary>
internal sealed partial class FlowCore
{
    // what pushed blood about in the last moments: where, how wide, how fast
    private struct Shove { public float X, Y, Z, R, Vx, Vz, T; }
    private readonly List<Shove> shoves = new();
    private float shovesAt = -9f, shovedWetAt = -9f;

    // a bit of a body of blood on the move
    private sealed class Glob
    {
        public Vector3 P, V, Laid;                              // V.y only while it falls
        public float Ml, Held, Since, Born, Flat;               // Held: to be laid with the next bit of streak; Since: in the air since
        public bool Air;
        public int Falls;
    }
    private readonly List<Glob> globs = new();
    private Vector3[] globPull = new Vector3[MaxGlobs];
    private const int MaxGlobs = 224;                           // (BlobSkin takes 256)
    private const float GlobDrawn = 5.2f;                       // how much bigger than its blood it is drawn, as pools are

    // blood on its way to an edge, let go of in globs
    private sealed class EdgeLoad { public Vector3 Lip, Dir, V; public float Ml, FedAt; }
    private readonly List<EdgeLoad> loads = new();
    private readonly Dictionary<int, float> sweptFrom = new();  // ml taken per block since the wetness map was read
    private int sweptRead, sweepsThisFrame, sweepFrame;

    private BlobSkin skinShown = new(), skinNext = new();
    private Task skinWork;
    private bool skinBroken;
    private float landMl, landSoundAt;
    private Vector3 landAt;

    private sealed class Pour { public Vector3 P, Away; public float Ml, Rate, Next; public int Source; }
    private readonly List<Pour> pours = new();
    private int fallSource;
    private float edgeTokens = 80f, edgeRefillAt;
    private int globsSinceLog, globFallsSinceLog, globMostFalls, globsMost, poursSinceLog, fallDropsSinceLog, sweepsSinceLog;
    private float globMlSinceLog, sweptMlSinceLog;
    private const float FallGravity = 9.81f;

    private bool EdgeBudget()
    {
        float now = Time.time;
        if (now > edgeRefillAt) { edgeTokens = Math.Min(80f, edgeTokens + (now - edgeRefillAt) * 110f); edgeRefillAt = now; }
        if (!Droplets.Available || edgeTokens < 1f) return false;
        edgeTokens -= 1f;
        fallDropsSinceLog++;
        return true;
    }

    // blood is being pushed about: edges are read more often then, so it goes over without a wait
    private float CoverInterval(float now) => now - shovedWetAt < 0.6f || globs.Count > 0 ? 0.08f : 0.25f;

    private void NoteShoves(float now)
    {
        if (now - shovesAt < 0.03f) return;
        shovesAt = now;
        for (int i = shoves.Count - 1; i >= 0; i--) if (now - shoves[i].T > 0.6f || shoves[i].T > now) { shoves[i] = shoves[^1]; shoves.RemoveAt(shoves.Count - 1); }
        for (int i = 0; i < pushers.Count && shoves.Count < 384; i++)
        {
            var p = pushers[i];
            if (p.Vx * p.Vx + p.Vz * p.Vz < 0.06f) continue;
            shoves.Add(new Shove { X = p.X, Y = p.FloorY, Z = p.Z, R = p.Radius, Vx = p.Vx, Vz = p.Vz, T = now });
        }
    }

    // how fast something lately pushed blood over this edge (0 = it ran over by itself)
    private Vector3 ShoveAt(Vector3 lip, Vector3 dir)
    {
        float best = 0.22f;
        Vector3 v = default;
        foreach (var s in shoves)
        {
            float dx = lip.x - s.X, dz = lip.z - s.Z, reach = s.R + 0.14f;
            if (dx * dx + dz * dz > reach * reach || MathF.Abs(lip.y - s.Y) > 0.25f) continue;
            float along = s.Vx * dir.x + s.Vz * dir.z;
            if (along <= best) continue;
            best = along;
            v = new Vector3(s.Vx, 0f, s.Vz);
        }
        float m = v.magnitude;
        return m > 3.2f ? v * (3.2f / m) : v;
    }

    // Blood (ml) that went over the edge of floor tile t in the 8 x 8 cells round (sx, sz), on side d.
    private void OverEdge(Tile t, int sx, int sz, int d, Vector3 lip, Vector3 dir, float ml)
    {
        var push = ShoveAt(lip, dir);
        if (push.sqrMagnitude < 0.01f) { SpillOver(lip, dir, ml); return; }

        // where along the edge: any of this block's cells with the same drop beside them
        Span<int> at = stackalloc int[64];
        int n = 0, bs = R / CoverBlocks, x0 = sx / bs * bs, z0 = sz / bs * bs;
        for (int z = z0; z < z0 + bs && z < R; z++)
            for (int x = x0; x < x0 + bs && x < R; x++)
            {
                float b = t.Bed[z * R + x];
                if (b > Wall - 1f || MathF.Abs(b - lip.y) > 0.03f || !NeighbourBed(t, x, z, d, out float bn) || bn > Wall - 1f) continue;
                if ((bn < Void + 1f || b - bn > LedgeDrop) && n < 64) at[n++] = z * R + x;
            }
        int many = Math.Clamp((int)(ml / 1.2f + 0.5f), 1, 4);
        for (int i = 0; i < many; i++)
        {
            var p = lip;
            if (n > 0)
            {
                int c = at[rng.Next(n)];
                p = new Vector3(t.X0 + (c % R + 0.5f) * cell + dir.x * cell * 0.5f, lip.y, t.Z0 + (c / R + 0.5f) * cell + dir.z * cell * 0.5f);
            }
            FeedEdge(p, dir, push, ml / many);
        }
    }

    // Something sweeping through wet blood towards an edge: what lies between the two goes over it. (The sim can move
    // blood at most a cell a step, about half a walk's speed, so a foot simply outran it and next to nothing went over.)
    private void SweepOver(Tile t, Vector3 at, Vector3 vel, float speed, float radius, float wet, float fy, float dt)
    {
        int frame = Time.frameCount;
        if (sweepFrame != frame) { sweepFrame = frame; sweepsThisFrame = 0; }
        if (sweepsThisFrame >= 24 || loads.Count >= 64) return;
        sweepsThisFrame++;
        if (sweptRead != coverageReads) { sweptFrom.Clear(); sweptRead = coverageReads; }
        var dir = new Vector3(vel.x / speed, 0f, vel.z / speed);
        var side = new Vector3(-dir.z, 0f, dir.x);
        float reach = Math.Min(0.45f, radius + 0.06f + 0.14f * speed), vs = Math.Max(0.05f, Settings.VolumeScale.Value);
        int lanes = Math.Clamp((int)(1.8f * radius / 0.045f + 0.5f), 1, 8);
        float w = Math.Max(0.03f, 1.8f * radius / lanes), step = Math.Max(cell, 0.012f);
        float blockMl = 0.5f * 9f * (S / CoverBlocks) * (S / CoverBlocks) * 1e6f / vs;
        bool any = false;
        for (int l = 0; l < lanes; l++)
        {
            var a = at + side * ((l - (lanes - 1) * 0.5f) * w);
            // along its way to where the floor drops off
            var p = a;
            bool edge = false;
            for (float s = step; s <= reach; s += step)
            {
                var q = new Vector3(a.x + dir.x * s, fy, a.z + dir.z * s);
                float b = BedAt(TileOver(q, t), q);
                if (b > Wall - 1f || b > fy + 0.03f) break;                 // something stands there
                if (b < Void + 1f || fy - b > LedgeDrop) { edge = true; break; }
                p = q;
            }
            if (!edge) continue;
            var mid = Vector3.Lerp(a, p, 0.5f);
            var mt = TileOver(mid, t);
            if (MathF.Abs(BedAt(mt, mid) - fy) > 0.03f) { mid = p; mt = TileOver(mid, t); }
            float here = Math.Min(WetAt(mt, mid), 0.006f);
            if (here < 0.0002f) continue;
            int block = CoverBlockOf(mt, mid);
            float taken = sweptFrom.TryGetValue(block, out float tk) ? tk : 0f;
            float ml = Math.Min(here / vs * 0.6f * w * speed * 1.6f * dt * 1e6f, here * blockMl - taken) * Math.Min(1f, Settings.DragPush.Value);
            if (ml < 0.002f) continue;
            sweptFrom[block] = taken + ml;
            float len = (p - a).magnitude, sigma = Math.Max(cell, w * 0.55f);
            float amp = -ml * 1e-6f * vs / (2f * MathF.PI * sigma * sigma + len * 2.5066f * sigma);
            AddSplat(mt, a, sigma / cell, Math.Max(amp, -here * 0.8f), 0f, p);
            sweptMlSinceLog += ml;
            any = true;
            FeedEdge(p + dir * (step * 0.5f), dir, vel, ml);
        }
        if (any) { sweepsSinceLog++; shovedWetAt = Time.time; }
    }

    // (95) Blood picked up out of a pool is taken out of it there (a negative splat round p, at most what the wetness map says lies
    // there less what was taken since it was read), so a smear moves blood and never adds it. Owner: "smeared blood seems excessive,
    // smearing it basically doubles the original amount but spreads it out around the floor". Returns the ml taken.
    private float TakeUp(Tile t, Vector3 p, float want, float radius)
    {
        if (!(want >= 0.002f) || t == null || !t.Ready || t.IsWall) return 0f;
        if (sweptRead != coverageReads) { sweptFrom.Clear(); sweptRead = coverageReads; }
        float here = Math.Min(WetAt(t, p), 0.006f);
        if (here < 0.0002f) return 0f;
        float vs = Math.Max(0.05f, Settings.VolumeScale.Value);
        float blockMl = 0.5f * 9f * (S / CoverBlocks) * (S / CoverBlocks) * 1e6f / vs;
        int block = CoverBlockOf(t, p);
        float taken = sweptFrom.TryGetValue(block, out float tk) ? tk : 0f;
        float ml = Math.Min(want, here * blockMl - taken);
        if (ml < 0.002f) return 0f;
        float sigma = Math.Clamp(radius * 0.6f, cell, 0.08f);
        float amp0 = -ml * 1e-6f * vs / (2f * MathF.PI * sigma * sigma), amp = Math.Max(amp0, -here * 0.8f);
        ml *= amp / amp0;
        if (ml < 0.002f) return 0f;
        sweptFrom[block] = taken + ml;
        AddSplat(t, p, sigma / cell, amp, 0f);
        takenUpMlSinceLog += ml;
        return ml;
    }
    private float takenUpMlSinceLog, gameSmearMovedMlSinceLog;

    private void FeedEdge(Vector3 lip, Vector3 dir, Vector3 vel, float ml)
    {
        EdgeLoad into = null;
        foreach (var q in loads) if ((q.Lip - lip).sqrMagnitude < 0.0012f) { into = q; break; }
        if (into == null)
        {
            if (loads.Count >= 64) { Drip(lip + dir * 0.01f, dir, ml); return; }
            into = new EdgeLoad { Lip = lip, Dir = dir, V = vel };
            loads.Add(into);
        }
        float k = ml / (into.Ml + ml);
        into.V = into.V + (vel - into.V) * k;
        into.Lip = into.Lip + (lip - into.Lip) * k;
        into.Dir = dir;
        into.Ml += ml;
        into.FedAt = Time.time;
    }

    // false: all of it has gone
    private bool StepLoad(EdgeLoad q, float now)
    {
        bool last = now - q.FedAt > 0.05f;
        while (q.Ml > 0.55f || (last && q.Ml > 0.01f))
        {
            float ml = Math.Min(q.Ml, 0.45f + 1.1f * Rand());
            if (q.Ml - ml < 0.1f) ml = q.Ml;
            if (globs.Count >= MaxGlobs) { if (!last) return true; Drip(q.Lip + q.Dir * 0.01f, q.Dir, q.Ml); return false; }
            q.Ml -= ml;
            float sp = q.V.magnitude, go = Math.Clamp(sp * 0.85f + 0.1f, 0.35f, 1.5f) * (0.85f + 0.3f * Rand());
            var dir = sp > 0.05f ? q.V / sp : q.Dir;
            var side = new Vector3(-dir.z, 0f, dir.x);
            AddGlob(q.Lip - q.Dir * (0.004f + 0.035f * Rand()) + side * ((Rand() - 0.5f) * 0.045f) + new Vector3(0f, 0.002f, 0f),
                    dir * go + side * ((Rand() - 0.5f) * 0.28f * go), ml, false);
            // some of it clings to the face under the edge and runs down that
            if (Rand() < 0.22f) { float cling = Math.Min(ml * 0.5f, 0.8f); if (ClingToFace(q.Lip, MainWay(q.Dir), cling)) globs[^1].Ml -= cling; }
        }
        return !last || q.Ml > 0.01f;
    }

    private void AddGlob(Vector3 p, Vector3 v, float ml, bool air)
    {
        float now = Time.time;
        globs.Add(new Glob { P = p, Laid = p, V = v, Ml = ml, Born = now, Since = now, Air = air, Flat = air ? 0f : 1f });
        globsSinceLog++;
        globMlSinceLog += ml;
        globsMost = Math.Max(globsMost, globs.Count);
        if (air) Leaps(globs[^1]);
    }

    // over an edge: from here it falls, with a few drops torn off beside it
    private void Leaps(Glob g)
    {
        g.Air = true;
        g.V.y = 0f;
        g.Since = Time.time;
        g.Falls++;
        globFallsSinceLog++;
        globMostFalls = Math.Max(globMostFalls, g.Falls);
        bool seen = FluidDropsWanted && !skinBroken;
        int n = seen ? (Rand() < 0.3f ? 1 : 0) : Math.Clamp((int)(1.5f + g.Ml * 1.5f), 1, 4);      // (its skin isn't drawn: drops instead)
        for (int i = 0; i < n && EdgeBudget(); i++)
        {
            var v = new Vector3(g.V.x * (0.8f + 0.5f * Rand()) + (Rand() - 0.5f) * 0.2f, 0.05f + 0.25f * Rand(), g.V.z * (0.8f + 0.5f * Rand()) + (Rand() - 0.5f) * 0.2f);
            Droplets.Launch(g.P + new Vector3(0f, 0.004f, 0f), v, 0.0025f + 0.003f * Rand(), BloodDroplets.Kind.Spurt, 0.004f, 0x3D000000 + (++fallSource & 0xFFFF));
        }
    }

    // what is under an edge takes ml of blood as a streak; false: nothing there
    private bool ClingToFace(Vector3 lip, Vector3 dir, float ml)
    {
        if (!Settings.Blood(Settings.WallBlood) || ml <= 0.01f) return false;
        // look back at it from just beyond the edge, just below it
        var from = new Vector3(lip.x + dir.x * 0.04f, lip.y - 0.008f, lip.z + dir.z * 0.04f);
        if (!Physics.Raycast(from, new Vector3(-dir.x, 0f, -dir.z), out RaycastHit hit, 0.08f, bakeMask, QueryTriggerInteraction.Ignore)) return false;
        Vector3 n = hit.normal, h = hit.point;
        if (n.y > 0.5f || n.y < -0.4f || n.x * dir.x + n.z * dir.z < 0.5f || IsLoose(hit)) return false;
        var pl = PlaneFor(hit.point, n);
        if (pl == null) return false;
        faceSpillsSinceLog++;
        // blood coming over an edge clings to the face and slides down it: a streak from the lip downwards
        // (longer the more there is), so the run is continuous from the pool above and builds as it pours
        float len = Math.Clamp(0.03f + 0.08f * ml, 0.03f, 0.15f);
        var a = new Vector3(h.x + pl.V.x * 0.006f, h.y + pl.V.y * 0.006f, h.z + pl.V.z * 0.006f);
        RouteWallStreak(pl, a, new Vector3(a.x - pl.V.x * len, a.y - pl.V.y * len, a.z - pl.V.z * len), ml);
        return true;
    }

    private void StepFalls(float dt)
    {
        float now = Time.time;
        NoteShoves(now);
        if (dt <= 1e-5f) return;
        float real = dt;
        dt = Math.Min(dt, 0.05f);
        for (int i = loads.Count - 1; i >= 0; i--)
            if (!StepLoad(loads[i], now)) { loads[i] = loads[^1]; loads.RemoveAt(loads.Count - 1); }
        DragAlong(dt);
        for (int i = globs.Count - 1; i >= 0; i--)
            if (!StepGlob(globs[i], i, dt, now)) { globs[i] = globs[^1]; globs.RemoveAt(globs.Count - 1); }
        for (int i = pours.Count - 1; i >= 0; i--)
            if (!StepPour(pours[i], now)) { pours[i] = pours[^1]; pours.RemoveAt(pours.Count - 1); }
        if (landMl > 1.5f && now > landSoundAt)
        {
            landSoundAt = now + 0.11f;
            SpurtSound(landAt, Math.Clamp(0.12f + landMl * 0.03f, 0.12f, 0.7f), 0.7f + 0.25f * Rand());
            landMl = 0f;
        }
        else landMl *= MathF.Exp(-dt / 0.15f);
        MakeSkin(real, now);
    }

    // Liquid holds together: globs close to one another go much the same way.
    private void DragAlong(float dt)
    {
        int n = Math.Min(globs.Count, MaxGlobs);
        const float near = 0.035f;
        float k0 = Math.Min(1f, 12f * dt);
        for (int i = 0; i < n; i++)
        {
            var g = globs[i];
            float sx = 0f, sy = 0f, sz = 0f, w = 0f;
            for (int j = 0; j < n; j++)
            {
                var h = globs[j];
                float dx = h.P.x - g.P.x, dy = h.P.y - g.P.y, dz = h.P.z - g.P.z, d2 = dx * dx + dy * dy + dz * dz;
                if (j == i || d2 > near * near || h.Air != g.Air) continue;
                float k = 1f - MathF.Sqrt(d2) / near;
                sx += (h.V.x - g.V.x) * k; sy += (h.V.y - g.V.y) * k; sz += (h.V.z - g.V.z) * k;
                w += k;
            }
            float f = w > 0f ? k0 / (w + 0.5f) : 0f;
            globPull[i] = new Vector3(sx * f, sy * f, sz * f);
        }
        for (int i = 0; i < n; i++) globs[i].V += globPull[i];
    }

    private bool StepGlob(Glob g, int index, float dt, float now)
    {
        int mask = SurfacesMask();
        if (now - g.Born > 8f) { Rest(g); return false; }
        if (g.Air)
        {
            var next = new Vector3(g.P.x + g.V.x * dt, g.P.y + g.V.y * dt - 0.5f * FallGravity * dt * dt, g.P.z + g.V.z * dt);
            g.V.y -= FallGravity * dt;
            g.Flat = Math.Max(0f, g.Flat - dt * 14f);
            var seg = next - g.P;
            float L = seg.magnitude;
            if (L < 1e-6f || !Physics.Raycast(g.P, seg * (1f / L), out RaycastHit hit, L, mask, QueryTriggerInteraction.Ignore))
            {
                g.P = next;
                return g.P.y > -500f;
            }
            Vector3 p = hit.point, n = hit.normal;
            if (n.y < 0.5f)
            {
                // into a wall: a streak down it, the rest falls from there
                var pl = n.y > -0.4f && Settings.Blood(Settings.WallBlood) && !IsLoose(hit) ? PlaneFor(hit.point, n) : null;
                if (pl == null) { Drip(p + n * 0.01f, n, g.Ml); return false; }
                float len = Math.Clamp(0.04f + 0.05f * g.Ml, 0.04f, 0.15f);
                RouteWallStreak(pl, p, new Vector3(p.x - pl.V.x * len, p.y - pl.V.y * len, p.z - pl.V.z * len), g.Ml);
                return false;
            }
            Lands(g, p, Math.Max(0.3f, -g.V.y));
            return g.Ml > 0.02f;
        }

        // sliding on
        g.Flat = Math.Min(1f, g.Flat + dt * 12f);
        float s = MathF.Sqrt(g.V.x * g.V.x + g.V.z * g.V.z);
        if (g.Ml + g.Held < 0.06f || s < 0.03f && g.Ml < 0.15f) { Rest(g); return false; }
        var dir = s > 1e-4f ? new Vector3(g.V.x / s, 0f, g.V.z / s) : new Vector3(1f, 0f, 0f);
        float ds = s * dt;
        // against something standing there: it stops at its foot (looked at every third frame, three frames ahead)
        if (ds > 1e-5f && (index + Time.frameCount) % 3 == 0 && Physics.Raycast(new Vector3(g.P.x, g.P.y + 0.02f, g.P.z), dir, out _, ds * 3f + 0.012f, mask, QueryTriggerInteraction.Ignore))
        { g.V = default; s = ds = 0f; }
        var to = new Vector3(g.P.x + dir.x * ds, g.P.y, g.P.z + dir.z * ds);
        bool floor = Physics.Raycast(new Vector3(to.x, to.y + 0.03f, to.z), Vector3.down, out RaycastHit under, 0.03f + LedgeDrop, mask, QueryTriggerInteraction.Ignore);
        if (!floor)
        {
            Lay(g, g.P);
            if (g.Falls > 0 && Rand() < 0.2f) { float cling = Math.Min(g.Ml * 0.4f, 0.8f); if (ClingToFace(g.P, MainWay(dir), cling)) g.Ml -= cling; }
            g.P = to + dir * 0.004f;
            Leaps(g);
            return true;
        }
        g.P = new Vector3(to.x, under.point.y + 0.002f, to.z);
        // what it leaves on its way: little before its first edge (it was swept up there), and all of it as it stops
        float gives = g.Ml * (1f - MathF.Exp(-ds / (g.Falls == 0 ? 1.5f : 0.45f)));
        if (s < 0.3f) gives = Math.Max(gives, g.Ml * (1f - MathF.Exp(-dt / 0.08f)));
        g.Ml -= gives;
        g.Held += gives;
        s = Math.Max(0f, s * MathF.Exp(-0.8f * dt) - 0.8f * dt);
        g.V = dir * s;
        if ((g.P - g.Laid).sqrMagnitude > 0.0009f || g.Held > 0.25f) Lay(g, g.P);
        return true;

        // the streak up to here
        void Lay(Glob q, Vector3 p)
        {
            if (q.Held > 0.004f)
            {
                float wide = Math.Clamp(0.009f + 0.006f * MathF.Sqrt(q.Ml + q.Held), 0.009f, 0.02f);
                if ((p - q.Laid).sqrMagnitude > 0.00004f) SmearLine(q.Laid, p, q.Held, wide); else Route(p, q.Held, 0f, wide);
            }
            q.Held = 0f;
            q.Laid = p;
        }
        void Rest(Glob q)
        {
            float ml = q.Ml + q.Held;
            if (ml <= 0.003f) return;
            if (q.Air) Drip(q.P, q.V, ml); else Route(q.P, ml, 0f, 0.012f);
        }
    }

    // Down on the next step (or the floor): part of it stays there in a wide splash, some bursts up and out as drops, the
    // rest is thrown outwards and slides on.
    private void Lands(Glob g, Vector3 p, float speed)
    {
        landMl += g.Ml;
        landAt = p;
        if (speed > 2.5f) g.Ml -= FallSplash(p, g.Ml * 0.5f, speed, 0.02f, 0f);
        float stays = g.Ml * Math.Clamp(0.16f + 0.09f * speed, 0.2f, 0.8f);
        Route(p, stays, 0f, Math.Clamp(0.013f + 0.005f * speed + 0.004f * g.Ml, 0.013f, 0.04f));
        g.Ml -= stays;
        // the crown: thrown up and outwards, most of it onwards
        float flat = MathF.Sqrt(g.V.x * g.V.x + g.V.z * g.V.z);
        float want = g.Ml * Math.Min(speed / 2f, 2f) * 0.9f * Math.Clamp(Settings.SpatterAmount.Value, 0f, 3f);
        int n = Math.Min(4, (int)(want + Rand()));
        for (int i = 0; i < n && g.Ml > 0.05f && EdgeBudget(); i++)
        {
            float a = Rand() * MathF.PI * 2f, o = speed * (0.12f + 0.28f * Rand());
            var v = new Vector3(MathF.Cos(a) * o + g.V.x * 0.6f * Rand(), speed * (0.15f + 0.35f * Rand()), MathF.Sin(a) * o + g.V.z * 0.6f * Rand());
            float ml = Math.Min(g.Ml * 0.2f, 0.02f + 0.09f * Rand() * Rand());
            if (Droplets.Launch(p + new Vector3(0f, 0.006f, 0f), v, Math.Clamp(MathF.Cbrt(6f * ml * 1e-6f / MathF.PI), 0.002f, 0.006f), BloodDroplets.Kind.Spurt, ml, 0x3D000000 + (++fallSource & 0xFFFF))) g.Ml -= ml;
        }
        float keep = Math.Clamp(0.86f - 0.07f * speed, 0.25f, 0.8f), b = Rand() * MathF.PI * 2f, burst = speed * (0.04f + 0.14f * Rand());
        g.V = new Vector3(g.V.x * keep + MathF.Cos(b) * burst, 0f, g.V.z * keep + MathF.Sin(b) * burst);
        if (flat > 0.2f && g.V.x * g.V.x + g.V.z * g.V.z < 0.01f) g.V = new Vector3(g.V.x * 2f, 0f, g.V.z * 2f);
        g.P = new Vector3(p.x, p.y + 0.002f, p.z);
        g.Laid = g.P;
        g.Air = false;
    }

    // Their common skin, made on another thread for the next frame.
    private void MakeSkin(float dt, float now)
    {
        if (globs.Count == 0 || skinBroken || !FluidDropsWanted || skinWork != null) return;
        float vs = Math.Clamp(Settings.VolumeScale.Value / 0.7f, 0.5f, 1.8f) * GlobDrawn;
        int n = Math.Min(globs.Count, skinNext.In.Length);
        for (int i = 0; i < n; i++)
        {
            var g = globs[i];
            // where it will be when this is seen
            var p = new Vector3(g.P.x + g.V.x * dt, g.Air ? g.P.y + g.V.y * dt : g.P.y, g.P.z + g.V.z * dt);
            skinNext.In[i] = BlobSkin.Shape(p, g.V, g.Ml * vs, g.Flat, g.Air ? now - g.Since : 0f);
        }
        skinNext.Count = n;
        var s = skinNext;
        skinWork = Task.Run(s.Make);
    }

    // the latest skin that is ready (quads)
    private int BodyQuads()
    {
        if (skinWork != null && skinWork.IsCompleted)
        {
            if (skinWork.IsFaulted)
            {
                skinBroken = true;
                Plugin.L.LogWarning($"Sanguine: blood over edges is drawn as drops only: {skinWork.Exception?.InnerException?.Message}");
            }
            else (skinShown, skinNext) = (skinNext, skinShown);
            skinWork = null;
        }
        if (globs.Count == 0 || skinBroken) skinShown.Quads = 0;
        return skinShown.Quads;
    }

    private int AddBody(int drawn, ref float lx, ref float ly, ref float lz, ref float hx, ref float hy, ref float hz)
    {
        var s = skinShown;
        int n = Math.Min(s.Quads, dropCap - drawn);
        if (n <= 0) return drawn;
        Array.Copy(s.Pos, 0, mPos, drawn * 4, n * 4);
        Array.Copy(s.Nor, 0, mNor, drawn * 4, n * 4);
        Array.Copy(s.Tan, 0, mTan, drawn * 4, n * 4);
        Array.Clear(mUv, drawn * 4, n * 4);
        Array.Fill(mUv2, new Vector2(7.65f, 0f), drawn * 4, n * 4);
        lx = Math.Min(lx, s.Lo.x); ly = Math.Min(ly, s.Lo.y); lz = Math.Min(lz, s.Lo.z);
        hx = Math.Max(hx, s.Hi.x); hy = Math.Max(hy, s.Hi.y); hz = Math.Max(hz, s.Hi.z);
        return drawn + n;
    }

    // the grid side it goes over most nearly (faces of steps are found straight back from the edge)
    private static Vector3 MainWay(Vector3 d) =>
        MathF.Abs(d.x) > MathF.Abs(d.z) ? new Vector3(d.x > 0f ? 1f : -1f, 0f, 0f) : new Vector3(0f, 0f, d.z > 0f ? 1f : -1f);

    // ml pouring off an edge with nothing under it to run down; false: do it at once
    private bool PourOff(Vector3 at, Vector3 away, float ml)
    {
        if (!Droplets.Available) return false;
        Pour into = null;
        foreach (var q in pours) if ((q.P - at).sqrMagnitude < 0.0012f) { into = q; break; }
        if (into == null)
        {
            if (ml < 0.12f || pours.Count >= 48) return false;       // (a drop: as it was)
            into = new Pour { P = at, Away = away, Next = Time.time, Source = 0x3D800000 + (++fallSource & 0xFFFF) };
            pours.Add(into);
            poursSinceLog++;
        }
        into.Ml += ml;
        // gone within about half a second: faster the more there is
        into.Rate = Math.Max(0.35f, into.Ml / 0.45f);
        return true;
    }

    private bool StepPour(Pour q, float now)
    {
        if (q.Next < now - 0.2f) q.Next = now - 0.02f;
        while (q.Next <= now && q.Ml > 0f)
        {
            // up to ~35 drops a second, so a strong pour is one string of them
            float ml = Math.Min(q.Ml, Math.Max(0.05f, q.Rate / 35f));
            if (q.Ml - ml < 0.03f) ml = q.Ml;
            q.Next += Math.Max(0.028f, ml / q.Rate);
            q.Ml -= ml;
            // (a strong pour falls as one body, not a string of drops)
            if (q.Rate > 4f && globs.Count < MaxGlobs)
            {
                AddGlob(q.P, new Vector3(q.Away.x * (0.12f + 0.1f * Rand()), 0f, q.Away.z * (0.12f + 0.1f * Rand())), ml, true);
                continue;
            }
            float d = Math.Clamp(MathF.Cbrt(6f * ml * 1e-6f / MathF.PI), 0.0025f, 0.0075f);
            var v = new Vector3(q.Away.x * (0.06f + 0.05f * Rand()), -0.08f, q.Away.z * (0.06f + 0.05f * Rand()));
            if (EdgeBudget() && Droplets.Launch(q.P, v, d, q.Rate > 1f ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Drip, ml, q.Source)) continue;
            if (Physics.Raycast(q.P, Vector3.down, out RaycastHit hit, 4f, SurfacesMask(), QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f) Route(hit.point, ml);
        }
        return q.Ml > 0f;
    }

    private void ClearFalls()
    {
        shoves.Clear();
        globs.Clear();
        loads.Clear();
        sweptFrom.Clear();
        landMl = 0f;
        pours.Clear();
    }

    private string FallStatus()
    {
        string s = $"blood shoved over edges: {globMlSinceLog:0.#} ml in {globsSinceLog} globs (at once {globsMost}; swept along {sweptMlSinceLog:0.#} ml, {sweepsSinceLog} times), {globFallsSinceLog} falls (one over {globMostFalls} edges), skin {(skinBroken ? "broken" : $"{skinShown.Quads} quads")}, pouring off {poursSinceLog}, drops for it {fallDropsSinceLog}";
        globsSinceLog = globFallsSinceLog = globMostFalls = globsMost = poursSinceLog = fallDropsSinceLog = sweepsSinceLog = 0;
        s += $"; smears took {takenUpMlSinceLog:0.#} ml out of pools to lay it (the game's smear pieces moved {gameSmearMovedMlSinceLog:0.#} ml instead of adding it)";
        globMlSinceLog = sweptMlSinceLog = takenUpMlSinceLog = gameSmearMovedMlSinceLog = 0f;
        return s;
    }
}