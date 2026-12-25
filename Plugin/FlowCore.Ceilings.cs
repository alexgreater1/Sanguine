using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood on ceilings and the undersides of things. These are wall tiles facing down (see
/// FlowCore.Walls.cs): blood thrown up sticks, spreads only a little (it clings, like on walls)
/// and creeps into slightly low spots, where it gathers and bulges down into a hanging bead (the
/// surface shader draws deep ceiling blood as a bead). A bead that has hung for a second or two
/// lets go: its blood is taken out of the ceiling and falls as one of the game's droplets onto
/// whatever is below. Blood around flows back in, so a soaked spot keeps dripping until it is spent.
/// </summary>
internal sealed partial class FlowCore
{
    private const float HangDepth = 0.0007f;      // liquid this deep on a ceiling hangs heavy enough to fall
    private const float FilmLeft = 0.00025f;      // what stays behind when a drop falls

    private float[] deepCell, hangFor, hangNeed;  // per wetness-map block: deepest cell, how long a drop has hung, how long it will
    private struct CeilingDrip { public int Tile, Block, Cell; public float Depth; }
    private readonly List<CeilingDrip> ceilingDrips = new();
    private int ceilingDripsSinceLog;

    private void CollectCeilingDrips(float interval)
    {
        if (!Settings.Blood(Settings.CeilingBlood) || coverage == null || deepCell == null) return;
        int size = T * CoverBlocks;
        hangFor ??= new float[size * size];
        hangNeed ??= new float[size * size];
        for (int ti = 0; ti < slots.Length; ti++)
        {
            var t = slots[ti];
            if (t == null || !t.Ready || !t.IsCeiling) continue;
            int tx = ti % T, tz = ti / T;
            for (int bz = 0; bz < CoverBlocks; bz++)
            {
                int row = (tz * CoverBlocks + bz) * size + tx * CoverBlocks;
                for (int bx = 0; bx < CoverBlocks; bx++)
                {
                    int i = row + bx;
                    float d = coverage[i];
                    if (d < HangDepth) { hangFor[i] = 0f; continue; }
                    if (hangFor[i] <= 0f) hangNeed[i] = 0.6f + 1.6f * (float)rng.NextDouble();   // this drop hangs a while first
                    hangFor[i] += interval;
                    if (hangFor[i] < hangNeed[i] || ceilingDrips.Count >= 64) continue;
                    ceilingDrips.Add(new CeilingDrip { Tile = ti, Block = bz * CoverBlocks + bx, Cell = (int)(deepCell[i] + 0.5f), Depth = d });
                    hangFor[i] = 0f;
                }
            }
        }
    }

    private void ProcessCeilingDrips()
    {
        if (ceilingDrips.Count == 0) return;
        int bs = R / CoverBlocks;
        foreach (var cd in ceilingDrips)
        {
            var t = slots[cd.Tile];
            if (t == null || !t.Ready || !t.IsCeiling) continue;
            int bx = cd.Block % CoverBlocks, bz = cd.Block / CoverBlocks;
            int c = Math.Clamp(cd.Cell, 0, bs * bs - 1);
            int cx = bx * bs + c % bs, cz = bz * bs + c / bs;
            float off = t.Off[cz * R + cx];

            // take the hanging drop out of the ceiling (a little film stays behind)
            float take = Math.Max(0f, cd.Depth - FilmLeft);
            if (take <= 0f) continue;
            float sigma = cell * 0.65f;
            var at = WallPoint(t, cx + 0.5f, cz + 0.5f, off + 0.004f);       // just under the bead
            AddSplat(t, at, sigma / cell, -take);
            float ml = take * 2f * MathF.PI * sigma * sigma * 1e6f / Math.Max(0.01f, Settings.VolumeScale.Value);

            // and let it fall
            float d = Math.Clamp(MathF.Cbrt(6f * ml * 1e-6f / MathF.PI), 0.002f, 0.007f);
            var from = new Vector3(at.x + t.N.x * 0.004f, at.y + t.N.y * 0.004f, at.z + t.N.z * 0.004f);
            if (!(FlyBudget() && Droplets.Launch(from, new Vector3(0f, -0.1f, 0f), d, BloodDroplets.Kind.Drip, ml)))
                DropToFloor(from, ml);
            ceilingDripsSinceLog++;
        }
        ceilingDrips.Clear();
    }

    private void ResetHang(int i)
    {
        if (hangFor != null) hangFor[i] = 0f;
    }

    private int CeilingTiles()
    {
        int n = 0;
        foreach (var t in slots) if (t != null && t.IsCeiling) n++;
        return n;
    }
}
