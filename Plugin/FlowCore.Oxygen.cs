using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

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
    private readonly float[] oxSpeed = new float[MaxOxPoints];      // each drop's speed (m/s): how hard it lands
    private readonly Vector3[] oxVel = new Vector3[MaxOxPoints];    // (124) and which way: an arterial drop leaves a mark drawn out that way
    private readonly bool[] oxSpurt = new bool[MaxOxPoints];
    private int oxCount;
    private const int MaxOxPoints = 2048;
    private const float OxCell = 0.3f;
    private bool oxActive;                                  // any oxygen-tagged blood laid (runs the froth pass)
    private float splatOx;                                  // oxygen of the blood being laid right now (AddSplat)
    private int arterialDropsSinceLog, venousDropsSinceLog, oldDropsSinceLog, oxSplatsSinceLog;
    private float satMin = 9f, satMax = -9f;

    private static float OxStrength => Math.Clamp(Settings.BloodOxygen.Value, 0f, 2f);

    // the game's saturation (0..1) as -1 venous .. +1 arterial. Old blood (-2, drawn dark brown,
    // Oxygenated in the shaders) is marked by sat <= OldSat, a value no bleeding has: CARL Fester's
    // rotting bodies launch theirs at sat -3 when Sanguine is loaded. (A plain low sat was tried
    // first: a Carl bleeding out has sat under 0.8 too, so its blood went brown.) -1 = unknown.
    private const float OldSat = -2f;
    private static float OxOfSat(float sat)
    {
        if (float.IsNaN(sat)) return 0f;
        if (sat <= OldSat) return -2f;
        if (sat <= 0f) return 0f;
        return Math.Clamp((sat - 0.89f) / 0.07f, -1f, 1f);
    }

    private void OxBegin()
    {
        oxHead.Clear();
        oxCount = 0;
    }

    private static long OxKey(int x, int y, int z) => ((long)x * 73856093L) ^ ((long)y * 19349663L) ^ ((long)z * 83492791L);

    // every drop in the air goes in the grid: its oxygen (for the tint) and its speed (for how
    // hard it lands: drops falling from high up splatter, see Spatter / LayGameSplat)
    private void OxAdd(Vector3 p, float sat, float speed, Vector3 vel = default, bool spurt = false)
    {
        if (sat < satMin) satMin = sat;
        if (sat > satMax) satMax = sat;
        float ox = OxOfSat(sat);
        if (ox > 0.3f) arterialDropsSinceLog++; else if (ox < -1.05f) oldDropsSinceLog++; else if (ox < -0.3f) venousDropsSinceLog++;
        if (oxCount >= MaxOxPoints) return;
        long k = OxKey((int)MathF.Floor(p.x / OxCell), (int)MathF.Floor(p.y / OxCell), (int)MathF.Floor(p.z / OxCell));
        oxPts[oxCount] = new Vector4(p.x, p.y, p.z, ox);
        oxSpeed[oxCount] = float.IsNaN(speed) ? 0f : speed;
        oxVel[oxCount] = vel;
        oxSpurt[oxCount] = spurt;
        oxNext[oxCount] = oxHead.TryGetValue(k, out int h) ? h : -1;
        oxHead[k] = oxCount;
        oxCount++;
    }

    // the drop in the air last frame nearest to p (within ~35 cm), or -1
    private int NearestAirDrop(Vector3 p)
    {
        if (oxCount == 0) return -1;
        int cx = (int)MathF.Floor(p.x / OxCell), cy = (int)MathF.Floor(p.y / OxCell), cz = (int)MathF.Floor(p.z / OxCell);
        float best = 0.35f * 0.35f;
        int found = -1;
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
                        if (d2 < best) { best = d2; found = i; }
                    }
                }
        return found;
    }

    // oxygen of blood landing at p: the nearest droplet in the air last frame
    private float OxAt(Vector3 p)
    {
        if (OxStrength <= 0f) return 0f;
        int i = NearestAirDrop(p);
        return i >= 0 ? oxPts[i].w : 0f;
    }

    // how fast the blood landing at p was going (m/s; 0 = not known, e.g. a body's own bleeding)
    // Only a drop that can have just landed there counts: within the distance it covers in a frame
    // or two, and not below it (so a body's own bleeding next to a spurt doesn't splash).
    private float ImpactAt(Vector3 p)
    {
        int i = NearestAirDrop(p);
        if (i < 0) return 0f;
        var q = oxPts[i];
        float v = oxSpeed[i];
        float ex = q.x - p.x, ey = q.y - p.y, ez = q.z - p.z;
        float reach = Math.Min(0.35f, 0.03f + v * 0.05f);
        if (ey < -0.03f || ex * ex + ey * ey + ez * ez > reach * reach) return 0f;
        return v;
    }

    // (124) the same, with the way it was going and whether it was a spurt (a jet from a wound)
    private float ImpactVelAt(Vector3 p, out Vector3 vel, out bool spurt)
    {
        vel = default;
        spurt = false;
        int i = NearestAirDrop(p);
        if (i < 0) return 0f;
        var q = oxPts[i];
        float v = oxSpeed[i];
        float ex = q.x - p.x, ey = q.y - p.y, ez = q.z - p.z;
        float reach = Math.Min(0.35f, 0.03f + v * 0.05f);
        if (ey < -0.03f || ex * ex + ey * ey + ez * ez > reach * reach) return 0f;
        vel = oxVel[i];
        spurt = oxSpurt[i];
        return v;
    }

    // only when the flying drops aren't drawn by Sanguine (then the drawing loop fills the grid)
    private void CollectOx(BloodDroplets bd)
    {
        OxBegin();
        var arr = bd.drops;
        if (arr == null) return;
        int n = Math.Min(Math.Min(bd.count, arr.Length), MaxDrawnDrops);
        for (int i = 0; i < n; i++)
        {
            var d = arr[i];
            var v = d.V;
            OxAdd(d.P, d.Sat, MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z), v, d.Kind == BloodDroplets.Kind.Spurt);
        }
    }

    // packs froth (0..1) and oxygen (-2 old .. 1) into one float for the sim (see SplatAmount;
    // whole part 0..1500, under the mop's 2500)
    private float PackFrothOx(float froth)
    {
        float ox = Math.Clamp(splatOx, -2f, 1f);
        if (MathF.Abs(ox) > 0.05f) { oxActive = true; oxSplatsSinceLog++; }
        return MathF.Round((ox + 2f) * 500f) + Math.Clamp(froth, 0f, 1f) * 0.999f;
    }

    private string OxStatus()
    {
        string s = $"oxygen: drops arterial {arterialDropsSinceLog} / venous {venousDropsSinceLog} / old {oldDropsSinceLog} (sat {(satMax < satMin ? "-" : $"{satMin:0.###}..{satMax:0.###}")}), tinted splats {oxSplatsSinceLog}";
        arterialDropsSinceLog = venousDropsSinceLog = oldDropsSinceLog = oxSplatsSinceLog = 0;
        satMin = 9f; satMax = -9f;
        return s;
    }
}
