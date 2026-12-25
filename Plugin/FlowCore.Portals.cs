using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// The game's portals (portal gun: Portals1006.All, each a Portal1006 linked to its Other).
/// Blood never lies on an open portal (0.6.3): whatever would be laid on one (landing, splashed,
/// smeared, a footprint) goes through instead, and liquid that runs onto one (a pool spreading
/// over a floor portal, a run down a wall) is drained off it every frame; both pour out of the
/// other portal as drops. The surface shader doesn't draw blood on them either (_CFPort*).
/// The game's own droplets already go through portals by themselves (DropThrough1007), so
/// droplets Sanguine follows for wall hits stop at a portal and leave it to the game.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class PortalHole
    {
        public Vector3 P, N, R, U;          // middle, out of its face, right, up (along it)
        public float HW, HH;                // half width / height of the opening
        public Matrix4x4 ToOther;           // a point here -> the same point at the other portal
        public Quaternion Turn;             // a direction here -> there
        public Vector3 ON;                  // the other portal's face normal
        public float PourMl;                // blood gone in, still to come out of the other side
        public Vector3 PourAt;              // where it went in (last)
        public float DropIn;                // till the next drop comes out
        public int SunkRead;                // the wetness map reading last drained against (coverageReads)
        public float WetUntil;              // keep draining till then (liquid seen on it lately)
        public int Seen;                    // frame it was last listed
    }

    private const int MaxPortalHoles = 4;
    private readonly List<PortalHole> portalHoles = new();
    private readonly Dictionary<IntPtr, PortalHole> portalByPtr = new();
    private readonly List<IntPtr> portalGone = new();
    private bool portalsBroken, portalsShown;
    private int portalsLogged, portalPassedSinceLog, portalDropsOutSinceLog, portalFlightsStoppedSinceLog, portalPrintsSkipped;
    private float portalPassedMlSinceLog, portalDrainedMlSinceLog;
    private int coverageReads;                                       // wetness map readings so far
    private const float PortalMargin = 0.03f;                        // blood this close round the opening counts as on it

    private void UpdatePortals(float dt, float now)
    {
        portalHoles.Clear();
        if (portalsBroken) { HidePortalHoles(); return; }
        try
        {
            var all = Portals1006.All;
            int frame = Time.frameCount;
            int n = all != null ? all.Count : 0;
            for (int i = 0; i < n && portalHoles.Count < MaxPortalHoles; i++)
            {
                var p = all[i];
                if (p == null || !p.Linked) continue;
                var o = p.Other;
                if (o == null) continue;
                if (!portalByPtr.TryGetValue(p.Pointer, out var h)) { h = new PortalHole(); portalByPtr[p.Pointer] = h; }
                h.P = p.Pos; h.N = Unit(p.Normal); h.R = Unit(p.Right); h.U = Unit(p.Up);
                h.HW = Math.Max(0.05f, p.HalfW); h.HH = Math.Max(0.05f, p.HalfH);
                h.ToOther = p.ToOther; h.Turn = p.TurnToOther; h.ON = Unit(o.Normal);
                h.Seen = frame;
                portalHoles.Add(h);
                if (Settings.DebugLog.Value && portalsLogged < 4)
                {
                    portalsLogged++;
                    Plugin.L.LogInfo($"Sanguine: portal at ({h.P.x:0.##}, {h.P.y:0.##}, {h.P.z:0.##}) facing ({h.N.x:0.##}, {h.N.y:0.##}, {h.N.z:0.##}), " +
                                     $"half size {p.HalfW:0.###} x {p.HalfH:0.###} (pass {p.PassW:0.###} x {p.PassH:0.###}), on floor {p.OnFloor}, " +
                                     $"other at ({o.Pos.x:0.##}, {o.Pos.y:0.##}, {o.Pos.z:0.##}), {PortalCollidersText(p)}");
                }
            }
            // closed ones: whatever was still pouring is lost with them
            portalGone.Clear();
            foreach (var kv in portalByPtr) if (kv.Value.Seen != frame) portalGone.Add(kv.Key);
            foreach (var k in portalGone) portalByPtr.Remove(k);

            ShowPortalHoles();
            foreach (var h in portalHoles)
            {
                DrainPortal(h, now);
                PourPortal(h, dt);
            }
        }
        catch (Exception e)
        {
            portalsBroken = true;
            portalHoles.Clear();
            HidePortalHoles();
            Plugin.L.LogWarning($"Sanguine: blood going through portals is off in this game build: {e.Message}");
        }
    }

    // its rim's colliders (in case blood is ever laid on them: they stand off the wall)
    private static string PortalCollidersText(Portal1006 p)
    {
        try
        {
            var rc = p.rimCols;
            int n = rc != null ? rc.Length : 0;
            var sb = new System.Text.StringBuilder($"rim colliders {n}");
            for (int i = 0; i < n && i < 4; i++)
            {
                var c = rc[i];
                if (c == null) continue;
                var b = c.bounds;
                sb.Append($"; '{c.gameObject.name}' layer {c.gameObject.layer} trigger {c.isTrigger} enabled {c.enabled} size ({b.size.x:0.##}, {b.size.y:0.##}, {b.size.z:0.##}) at ({b.center.x:0.##}, {b.center.y:0.##}, {b.center.z:0.##})");
            }
            return sb.ToString();
        }
        catch (Exception e) { return "rim colliders unreadable: " + e.Message; }
    }

    private void ShowPortalHoles()
    {
        if (portalHoles.Count == 0) { HidePortalHoles(); return; }
        for (int i = 0; i < portalHoles.Count; i++)
        {
            var h = portalHoles[i];
            Shader.SetGlobalVector(Id("_CFPortP" + i), new Vector4(h.P.x, h.P.y, h.P.z, h.HW));
            Shader.SetGlobalVector(Id("_CFPortR" + i), new Vector4(h.R.x, h.R.y, h.R.z, h.HH));
            Shader.SetGlobalVector(Id("_CFPortU" + i), new Vector4(h.U.x, h.U.y, h.U.z, PortalCorner(h)));
        }
        Shader.SetGlobalVector(Id("_CFPortals"), new Vector4(portalHoles.Count, 0, 0, 0));
        portalsShown = true;
    }

    private void HidePortalHoles()
    {
        if (!portalsShown) return;
        Shader.SetGlobalVector(Id("_CFPortals"), Vector4.zero);
        portalsShown = false;
    }

    // The open portal p lies on (within a few cm of its face, inside its rounded oval), if any.
    private PortalHole PortalAt(Vector3 p)
    {
        for (int i = 0; i < portalHoles.Count; i++)
        {
            var h = portalHoles[i];
            float dx = p.x - h.P.x, dy = p.y - h.P.y, dz = p.z - h.P.z;
            float r = Math.Max(h.HW, h.HH) + 0.1f;
            if (dx * dx + dy * dy + dz * dz > r * r) continue;
            var d = new Vector3(dx, dy, dz);
            if (MathF.Abs(Dot(d, h.N)) > 0.08f) continue;
            if (OpeningDistance(h, Dot(d, h.R), Dot(d, h.U)) < PortalMargin) return h;
        }
        return null;
    }

    // The opening is a rounded rectangle (0.6.3 test: an oval left blood showing in its corners):
    // how far (u, v) lies outside it (< 0 inside). Same test in the surface shader (InPortal).
    private static float PortalCorner(PortalHole h) => Math.Min(h.HW, h.HH) * 0.5f;
    private static float OpeningDistance(PortalHole h, float u, float v)
    {
        float rc = PortalCorner(h);
        float qx = MathF.Abs(u) - h.HW + rc, qy = MathF.Abs(v) - h.HH + rc;
        float ox = Math.Max(qx, 0f), oy = Math.Max(qy, 0f);
        return MathF.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - rc;
    }

    // Blood about to be laid at p: on a portal it goes through instead (true = taken).
    private bool PortalTake(Vector3 p, float ml)
    {
        if (portalHoles.Count == 0) return false;
        var h = PortalAt(p);
        if (h == null) return false;
        if (ml > 0f)
        {
            h.PourMl = Math.Min(h.PourMl + ml, 2000f);
            h.PourAt = p;
            portalPassedSinceLog++;
            portalPassedMlSinceLog += ml;
        }
        h.WetUntil = Time.time + 2f;
        return true;
    }

    // Liquid on the portal's face is taken off every frame (a negative splat over the opening on
    // each tile under it); how much, from the wetness map each time a new reading of it comes in.
    private void DrainPortal(PortalHole h, float now)
    {
        bool reading = coverageReads != h.SunkRead;
        if (!reading && now > h.WetUntil) return;
        float vs = Math.Max(0.05f, Settings.VolumeScale.Value);
        bool longW = h.HW >= h.HH;
        float hl = longW ? h.HW : h.HH, hs = longW ? h.HH : h.HW;
        var ax = longW ? h.R : h.U;
        float reachL = Math.Max(0f, hl - hs * 0.6f);
        var a = new Vector3(h.P.x - ax.x * reachL, h.P.y - ax.y * reachL, h.P.z - ax.z * reachL);
        var b = new Vector3(h.P.x + ax.x * reachL, h.P.y + ax.y * reachL, h.P.z + ax.z * reachL);
        float sigma = Math.Max(cell, hs * 0.45f);
        float wet = 0f;
        // the tiles under it: its middle and 8 points just inside its rim (liquid runs in there)
        Span<int> done = stackalloc int[9];
        int nd = 0;
        for (int k = 0; k < 9; k++)
        {
            float fu = k == 0 ? 0f : MathF.Cos((k - 1) * MathF.PI / 4f) * 0.9f;
            float fv = k == 0 ? 0f : MathF.Sin((k - 1) * MathF.PI / 4f) * 0.9f;
            var q = new Vector3(h.P.x + h.R.x * fu * h.HW + h.U.x * fv * h.HH,
                                h.P.y + h.R.y * fu * h.HW + h.U.y * fv * h.HH,
                                h.P.z + h.R.z * fu * h.HW + h.U.z * fv * h.HH);
            var t = SurfaceTileAt(q, h.N);
            if (t == null || !t.Ready) continue;
            bool seen = false;
            for (int j = 0; j < nd; j++) if (done[j] == t.Index) { seen = true; break; }
            if (seen) continue;
            done[nd++] = t.Index;
            wet = Math.Max(wet, WetAtLocal(t, q));
            int tx = t.Index % T, tz = t.Index / T;
            splatA.Add(new Vector4(tx * R + t.LocalU(a) / cell, tz * R + t.LocalV(a) / cell, sigma / cell, -0.01f));
            splatB.Add(new Vector4(t.Index, 2500f, tx * R + t.LocalU(b) / cell, tz * R + t.LocalV(b) / cell));
        }
        if (!reading) return;
        h.SunkRead = coverageReads;
        if (wet > 2e-6f)
        {
            h.WetUntil = now + 2f;
            // what lay on it (and just round it, drawn in) since the last reading
            float area = 4f * (h.HW + sigma * 0.5f) * (h.HH + sigma * 0.5f);
            float ml = Math.Min(wet * area * 0.5f / vs * 1e6f, 400f);
            h.PourMl = Math.Min(h.PourMl + ml, 2000f);
            h.PourAt = h.P;
            portalDrainedMlSinceLog += ml;
        }
    }

    // a ready-made tile on the surface at q facing n (never makes one)
    private Tile SurfaceTileAt(Vector3 q, Vector3 n)
    {
        if (n.y > 0.5f) return FindTile(q);
        foreach (var pl in planes)
        {
            if (Dot(pl.N, n) < 0.985f || MathF.Abs(Dot(q, pl.N) - pl.C) > 0.06f) continue;
            if (wallTiles.TryGetValue((pl.Id, PU(pl, q), PV(pl, q)), out var t)) return t;
        }
        return null;
    }

    // WetAt for any tile (walls too): deepest liquid in the blocks round q
    private float WetAtLocal(Tile t, Vector3 q)
    {
        if (coverage == null) return t.MaxDepth;
        int size = T * CoverBlocks;
        int bx = (int)MathF.Floor(t.LocalU(q) / S * CoverBlocks);
        int bz = (int)MathF.Floor(t.LocalV(q) / S * CoverBlocks);
        int tx = t.Index % T, tz = t.Index / T;
        float mx = 0f;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = Math.Clamp(bx + dx, 0, CoverBlocks - 1), z = Math.Clamp(bz + dz, 0, CoverBlocks - 1);
                int i = (tz * CoverBlocks + z) * size + tx * CoverBlocks + x;
                if (i >= 0 && i < coverage.Length) mx = Math.Max(mx, coverage[i]);
            }
        return mx;
    }

    // What went in comes out of the other portal as drops, a few dozen a second at most.
    private void PourPortal(PortalHole h, float dt)
    {
        if (h.PourMl < 0.01f) { h.PourMl = 0f; return; }
        h.DropIn -= dt;
        int budget = 4;
        while (h.DropIn <= 0f && h.PourMl >= 0.01f && budget-- > 0)
        {
            float ml = Math.Min(h.PourMl, h.PourMl > 20f ? 3f : 1.5f);
            h.PourMl -= ml;
            h.DropIn += h.PourMl > 20f ? 1f / 40f : 1f / 25f;
            // where it went in (kept inside the opening), a little scattered
            var d = new Vector3(h.PourAt.x - h.P.x, h.PourAt.y - h.P.y, h.PourAt.z - h.P.z);
            float u = Math.Clamp(Dot(d, h.R) / h.HW + Rnd() * 0.25f, -0.7f, 0.7f) * h.HW;
            float v = Math.Clamp(Dot(d, h.U) / h.HH + Rnd() * 0.25f, -0.7f, 0.7f) * h.HH;
            var inAt = new Vector3(h.P.x + h.R.x * u + h.U.x * v, h.P.y + h.R.y * u + h.U.y * v, h.P.z + h.R.z * u + h.U.z * v);
            var outAt = h.ToOther.MultiplyPoint3x4(inAt);
            // going in: falling / running into the face; coming out: turned the way the portals are
            var vIn = new Vector3(-h.N.x * 0.7f + Rnd() * 0.15f, -h.N.y * 0.7f + Rnd() * 0.15f, -h.N.z * 0.7f + Rnd() * 0.15f);
            var vOut = h.Turn * vIn;
            float outward = Dot(vOut, h.ON);
            if (outward < 0.5f) vOut += h.ON * (0.5f - outward);
            var from = outAt + h.ON * 0.04f;
            if (!float.IsFinite(from.x) || !float.IsFinite(vOut.x)) continue;
            bool flew = FlyBudget() && Droplets.Launch(from, vOut, DropDiameter(ml), BloodDroplets.Kind.Spurt, ml);
            if (flew) { TrackDrop(from, vOut, ml); portalDropsOutSinceLog++; }
            else DropToFloor(from, ml);
        }
        if (h.DropIn < -0.5f) h.DropIn = 0f;
    }

    private void ClearPortals()
    {
        foreach (var h in portalByPtr.Values) { h.PourMl = 0f; h.WetUntil = 0f; }
    }

    private string PortalStatus()
    {
        string s = $"portals open {portalHoles.Count}{(portalsBroken ? " (broken)" : "")}: blood sent through {portalPassedSinceLog}x ({portalPassedMlSinceLog:0.#} ml), " +
                   $"drained off them {portalDrainedMlSinceLog:0.#} ml, drops out the other side {portalDropsOutSinceLog}, followed drops left to the game {portalFlightsStoppedSinceLog}, prints skipped {portalPrintsSkipped}";
        portalPassedSinceLog = portalDropsOutSinceLog = portalFlightsStoppedSinceLog = portalPrintsSkipped = 0;
        portalPassedMlSinceLog = portalDrainedMlSinceLog = 0f;
        return s;
    }
}
