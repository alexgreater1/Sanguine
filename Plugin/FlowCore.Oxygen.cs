using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Arterial and venous blood (0.5.9). Every droplet the game launches carries how oxygenated its
/// blood is (BloodDroplets.Drop.Sat: ~0.97 from arteries, lower from veins). Arterial blood is
/// drawn a brighter scarlet, venous a darker red, in flight and in the fluid: each frame the
/// droplets in the air are put in a coarse grid, and blood that lands next frame near one takes
/// its oxygen (blood the game puts down with no droplet, like a lying body's bleeding, stays as
/// before). The sim carries it with the flow (g of the froth texture: -1 venous .. +1 arterial).
/// Setting BloodOxygen: how strong the difference is (0 = off).
/// </summary>
internal sealed partial class FlowCore
{
    private readonly Dictionary<long, int> oxHead = new();
    private readonly int[] oxNext = new int[MaxOxPoints];
    private readonly Vector4[] oxPts = new Vector4[MaxOxPoints];
    private int oxCount;
    private const int MaxOxPoints = 2048;
    private const float OxCell = 0.3f;
    private bool oxActive;                                  // any oxygen-tagged blood laid (runs the froth pass)
    private float splatOx;                                  // oxygen of the blood being laid right now (AddSplat)
    private int arterialDropsSinceLog, venousDropsSinceLog, oxSplatsSinceLog;
    private float satMin = 9f, satMax = -9f;

    private static float OxStrength => Math.Clamp(Settings.BloodOxygen.Value, 0f, 2f);

    // the game's saturation (0..1) as -1 venous .. +1 arterial
    private static float OxOfSat(float sat) =>
        float.IsNaN(sat) || sat <= 0f ? 0f : Math.Clamp((sat - 0.89f) / 0.07f, -1f, 1f);

    private void OxBegin()
    {
        oxHead.Clear();
        oxCount = 0;
    }

    private static long OxKey(int x, int y, int z) => ((long)x * 73856093L) ^ ((long)y * 19349663L) ^ ((long)z * 83492791L);

    private void OxAdd(Vector3 p, float sat)
    {
        if (sat < satMin) satMin = sat;
        if (sat > satMax) satMax = sat;
        float ox = OxOfSat(sat);
        if (ox > 0.3f) arterialDropsSinceLog++; else if (ox < -0.3f) venousDropsSinceLog++;
        if (MathF.Abs(ox) < 0.1f || oxCount >= MaxOxPoints) return;
        long k = OxKey((int)MathF.Floor(p.x / OxCell), (int)MathF.Floor(p.y / OxCell), (int)MathF.Floor(p.z / OxCell));
        oxPts[oxCount] = new Vector4(p.x, p.y, p.z, ox);
        oxNext[oxCount] = oxHead.TryGetValue(k, out int h) ? h : -1;
        oxHead[k] = oxCount;
        oxCount++;
    }

    // oxygen of blood landing at p: the nearest droplet in the air last frame (within ~35 cm)
    private float OxAt(Vector3 p)
    {
        if (oxCount == 0 || OxStrength <= 0f) return 0f;
        int cx = (int)MathF.Floor(p.x / OxCell), cy = (int)MathF.Floor(p.y / OxCell), cz = (int)MathF.Floor(p.z / OxCell);
        float best = 0.35f * 0.35f, ox = 0f;
        for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!oxHead.TryGetValue(OxKey(cx + dx, cy + dy, cz + dz), out int i)) continue;
                    for (; i >= 0; i = oxNext[i])
                    {
                        var q = oxPts[i];
                        float ex = q.x - p.x, ey = q.y - p.y, ez = q.z - p.z;
                        float d2 = ex * ex + ey * ey + ez * ez;
                        if (d2 < best) { best = d2; ox = q.w; }
                    }
                }
        return ox;
    }

    // only when the flying drops aren't drawn by Sanguine (then the drawing loop fills the grid)
    private void CollectOx(BloodDroplets bd)
    {
        OxBegin();
        if (OxStrength <= 0f) return;
        var arr = bd.drops;
        if (arr == null) return;
        int n = Math.Min(Math.Min(bd.count, arr.Length), MaxDrawnDrops);
        for (int i = 0; i < n; i++)
        {
            var d = arr[i];
            OxAdd(d.P, d.Sat);
        }
    }

    // packs froth (0..1) and oxygen (-1..1) into one float for the sim (see SplatAmount)
    private float PackFrothOx(float froth)
    {
        float ox = Math.Clamp(splatOx, -1f, 1f);
        if (MathF.Abs(ox) > 0.05f) { oxActive = true; oxSplatsSinceLog++; }
        return MathF.Round((ox + 1f) * 500f) + Math.Clamp(froth, 0f, 1f) * 0.999f;
    }

    private string OxStatus()
    {
        string s = $"oxygen: drops arterial {arterialDropsSinceLog} / venous {venousDropsSinceLog} (sat {(satMax < satMin ? "-" : $"{satMin:0.###}..{satMax:0.###}")}), tinted splats {oxSplatsSinceLog}";
        arterialDropsSinceLog = venousDropsSinceLog = oxSplatsSinceLog = 0;
        satMin = 9f; satMax = -9f;
        return s;
    }
}
