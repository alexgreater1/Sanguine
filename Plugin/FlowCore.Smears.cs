using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Smears on walls. A bloody limb (or torso) sliding along a wall paints its path there as a
/// band of streaks; a body slumping down a wall leaves the classic downward smear; a bloody limb
/// slapping into a wall leaves a blotch.
///
/// Where each body part touches something, the game already tracks (HitZone.Blood, a
/// BloodContact: Touching, Point, Normal, Surface). How bloody each part is, Sanguine keeps
/// itself: a part soaks blood up lying or dragging in a pool, and gets bloody near a wound that
/// is actually bleeding (every wound drip passes the droplet hook). Smearing uses it up, so a
/// smear fades out along its length; it also dries off over a minute or two.
/// </summary>
internal sealed partial class FlowCore
{
    private struct SmearPart { public HitZone Zone; public IntPtr Key; public float Radius; }

    private sealed class LimbState
    {
        public float Ml;                 // blood on it
        public bool OnWall;              // touching a wall last update
        public Vector3 At;               // where on the wall
        public int Plane;                // which wall
        public float O0, O1, O2, O3, O4; // its streak lines, across its width (-1..1)
    }

    private readonly List<SmearPart> smearParts = new();         // every body part (refreshed with the bodies)
    private readonly Dictionary<IntPtr, LimbState> limbs = new();
    private bool smearsBroken;
    private int wallSmearsSinceLog, wallContactsSinceLog, ceilingContactsSinceLog;

    // recent wound drips (xyz, time): parts close to one are bloody
    private static readonly Vector4[] bleeds = new Vector4[96];
    private static int bleedNext;

    internal static void NoteBleeding(Vector3 p)
    {
        bleeds[bleedNext] = new Vector4(p.x, p.y, p.z, Time.time);
        bleedNext = (bleedNext + 1) % bleeds.Length;
    }

    private static float LimbRadius(BodyRegion r)
    {
        if (r == BodyRegion.Chest) return 0.15f;
        if (r == BodyRegion.Pelvis) return 0.14f;
        if (r == BodyRegion.Head) return 0.1f;
        if (r == BodyRegion.UpperArm || r == BodyRegion.Thigh) return 0.07f;
        if (r == BodyRegion.Forearm || r == BodyRegion.Shin) return 0.055f;
        return 0.05f;                                                // hands, feet
    }

    private void UpdateWallSmears(float dt, float now)
    {
        float carryK = Math.Max(0f, Settings.Blood(Settings.SmearCarry));
        if (smearsBroken || !Settings.Blood(Settings.WallBlood) || carryK <= 0f || dt <= 1e-5f || smearParts.Count == 0) return;
        try
        {
            int frame = Time.frameCount;
            float dtAll = dt;
            for (int pi = 0; pi < smearParts.Count; pi++)
            {
                var sp = smearParts[pi];
                var z = sp.Zone;
                if (z == null || z.WasCollected) continue;
                if (!limbs.TryGetValue(sp.Key, out var st))
                {
                    st = new LimbState
                    {
                        O0 = Rnd(), O1 = Rnd(), O2 = Rnd(), O3 = Rnd(), O4 = Rnd()
                    };
                    limbs[sp.Key] = st;
                }
                // a clean part that isn't on a wall: every 4th frame (parts take turns), with 4
                // frames' worth of time (0.6.0; each look is several calls into the game)
                dt = dtAll;
                if (st.Ml <= 0.05f && !st.OnWall)
                {
                    if (((frame + pi) & 3) != 0) continue;
                    dt = dtAll * 4f;
                }
                float r = sp.Radius;
                float cap = 90f * r;                                     // ml it can hold: torso ~13, hand ~4 (0.6.4: was 60 x r)
                var rb = z.Body;
                Vector3 c = rb != null ? rb.position : z.transform.position;

                // near a bleeding wound: it gets bloody
                float reach = 0.2f + r;
                for (int k = 0; k < bleeds.Length; k++)
                {
                    var b = bleeds[k];
                    if (now - b.w > 2f || b.w <= 0f) continue;
                    float dx = b.x - c.x, dy = b.y - c.y, dz = b.z - c.z;
                    if (dx * dx + dy * dy + dz * dz < reach * reach) { st.Ml = Math.Min(cap, st.Ml + 3f * carryK * dt); break; }
                }

                // what it is touching (the game tracks this per body part)
                bool touching = false;
                Vector3 cp = default, cn = default;
                Collider surf = null;
                var bc = z.Blood;
                if (bc != null && bc.Touching)
                {
                    touching = true;
                    cp = bc.Point;
                    cn = bc.Normal;
                    surf = bc.Surface;
                }

                // lying or dragging in a pool: soaks blood up
                if (touching && cn.y >= 0.5f)
                {
                    var t = FindNear(Cell(cp.x), Cell(cp.z), cp.y, 0.3f, CarrierAt(cp));
                    if (t != null && t.Ready && !t.IsWall && WetAt(t, cp) > 0.0003f)
                        st.Ml = Math.Min(cap, st.Ml + 6f * carryK * dt);
                }

                // a bloody part against a wall the game hasn't reported: look for one beside it
                // (ceilings count too: a body pressed up against one, or thrown along it)
                bool ceilings = Settings.Blood(Settings.CeilingBlood);
                bool wall = touching && cn.y < 0.5f && (cn.y > -0.4f || ceilings);
                if (!wall && st.Ml > 0.05f)
                {
                    for (int k = 0; k < (ceilings ? 5 : 4) && !wall; k++)
                    {
                        var dir = k == 0 ? new Vector3(1, 0, 0) : k == 1 ? new Vector3(-1, 0, 0) : k == 2 ? new Vector3(0, 0, 1)
                                : k == 3 ? new Vector3(0, 0, -1) : new Vector3(0, 1, 0);
                        if (Physics.Raycast(c, dir, out RaycastHit hit, r + 0.03f, bakeMask, QueryTriggerInteraction.Ignore)
                            && hit.normal.y < 0.5f && (hit.normal.y > -0.4f || ceilings))
                        {
                            wall = true;
                            cp = hit.point;
                            cn = hit.normal;
                            surf = hit.collider;
                        }
                    }
                }
                if (wall && !WallSurfaceOk(surf)) wall = false;          // not on moving things or bodies

                if (!wall)
                {
                    st.OnWall = false;
                    st.Ml *= MathF.Exp(-dt / 90f);                       // dries / wipes off
                    continue;
                }
                wallContactsSinceLog++;
                var pl = PlaneFor(cp, cn);
                if (pl == null) { st.OnWall = false; continue; }
                if (pl.Ceiling) ceilingContactsSinceLog++;

                if (st.OnWall && st.Plane == pl.Id)
                {
                    // sliding along the wall: a band of streaks from where it was to where it is
                    float mx = cp.x - st.At.x, my = cp.y - st.At.y, mz = cp.z - st.At.z;
                    float along = Dot(new Vector3(mx, my, mz), pl.U), up = Dot(new Vector3(mx, my, mz), pl.V);
                    float moved = MathF.Sqrt(along * along + up * up);
                    if (moved > 0.004f && moved < 0.5f && st.Ml > 0.02f)
                    {
                        float du = along / moved, dv = up / moved;
                        // across the direction of motion, in the wall's plane
                        float au = -dv, av = du;
                        int lines = Math.Clamp(3 + (int)(r / 0.04f), 3, 5);
                        float sigma = Math.Clamp(r * 0.11f, cell * 0.55f, 0.014f);   // (0.6.4: 0.07, <= 8 mm)
                        // runs out over half a metre or so, but each streak is laid at least ~0.8 mm
                        // thick while there is blood for it (the heavier ones run down in drips)
                        float give = st.Ml * (1f - MathF.Exp(-moved / 0.35f));
                        float film = 0.0008f * Math.Min(carryK, 2f);
                        float need = lines * film * (2f * MathF.PI * sigma * sigma + moved * 2.5066f * sigma) * 1e6f
                                     / Math.Max(0.1f, Settings.VolumeScale.Value);
                        give = Math.Min(st.Ml, Math.Max(give, need));
                        // (0.6.3) unevenly loaded lines, the same ones heavy all along a stroke, and now
                        // and then a bead where blood gathers: deep enough to run (walls) or hang (ceilings)
                        float bead = rng.NextDouble() < moved / 0.08f ? give * 0.35f : 0f;
                        float lineMl = give - bead, wsum = 0f;
                        for (int j = 0; j < lines; j++) wsum += LineWeight(j, st);
                        for (int j = 0; j < lines; j++)
                        {
                            float o = (j == 0 ? st.O0 : j == 1 ? st.O1 : j == 2 ? st.O2 : j == 3 ? st.O3 : st.O4) * r;
                            var off = new Vector3(pl.U.x * au * o + pl.V.x * av * o, pl.U.y * au * o + pl.V.y * av * o, pl.U.z * au * o + pl.V.z * av * o);
                            float lw = LineWeight(j, st);
                            RouteWallStreak(pl, st.At + off, cp + off, lineMl * lw / wsum, lw > 1f ? sigma * 0.7f : sigma);
                        }
                        if (bead > 0f) GatherAt(pl, cp, bead);
                        st.Ml -= give;
                        wallSmearsSinceLog++;
                    }
                }
                else if (st.Ml > 0.05f)
                {
                    // just hit the wall: a blotch where it pressed against it
                    float blot = st.Ml * 0.3f;
                    RouteWall(pl, cp, blot);
                    st.Ml -= blot;
                    wallSmearsSinceLog++;
                }
                st.OnWall = true;
                st.At = cp;
                st.Plane = pl.Id;
                st.Ml *= MathF.Exp(-dt / 90f);
            }
            if (limbs.Count > 2048) limbs.Clear();
        }
        catch (Exception e)
        {
            smearsBroken = true;
            Plugin.L.LogWarning($"Sanguine: smears on walls are off in this game build: {e.Message}");
        }
    }

    private static float Rnd() => (float)rng.NextDouble() * 2f - 1f;

    // how heavily a limb's streak line is loaded (from its fixed random offset, so it stays the same)
    private static float LineWeight(int j, LimbState st)
    {
        float o = j == 0 ? st.O0 : j == 1 ? st.O1 : j == 2 ? st.O2 : j == 3 ? st.O3 : st.O4;
        float h = MathF.Abs(o * 7.31f) % 1f;
        return 0.2f + 1.8f * h * h;
    }

    private int BloodyLimbs()
    {
        int n = 0;
        foreach (var st in limbs.Values) if (st.Ml > 0.05f) n++;
        return n;
    }
}
