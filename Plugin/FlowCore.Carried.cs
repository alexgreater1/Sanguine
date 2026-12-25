using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (162) A thing of the map that moves and holds blood: the hospital's lift car, its doors. The fluid's patches stand still in the world, so before
/// this such things only took blood as spots in their own surface ("preplaced textures that don't match our blood"). Now blood on one lies in patches of
/// its own (Tile.Carry, WallPlane.Carry), which are scanned from its colliders only and moved with it every frame. All of them are worked out in the
/// place where the thing stood when it was first known (`Moved` = how far it has gone since), so patches made at different heights still fit together;
/// the shader is told that way too (_TileMove).
/// </summary>
internal sealed class Carrier
{
    public string Name = "";
    public Transform T;
    public Vector3 At, Moved;                                   // where it is now; how far it has gone since it was made
    public Vector3 Lo, Hi;                                      // the box round it whose blood is its own, from where it is
    public Vector3 FloorLo, FloorHi;                            // .. and how far its floors go
    public bool Floors;                                         // it has any (a door hasn't)
    public bool Has(Vector3 p, float more = 0f)
    {
        float x = p.x - At.x, y = p.y - At.y, z = p.z - At.z;
        return x >= Lo.x - more && x <= Hi.x + more && y >= Lo.y - more && y <= Hi.y + more && z >= Lo.z - more && z <= Hi.z + more;
    }
    // does the patch at (ix, iz), `s` wide, have any of its floor?
    public bool Over(int ix, int iz, float s) =>
        (ix + 1) * s > At.x + FloorLo.x && ix * s < At.x + FloorHi.x && (iz + 1) * s > At.z + FloorLo.z && iz * s < At.z + FloorHi.z;
}

internal sealed partial class FlowCore
{
    private static readonly List<Carrier> carriers = new();
    private static readonly Dictionary<IntPtr, Carrier> carrierOf = new();       // by collider
    private int carriedMovesSL, carriedThingsSL;

    /// <summary>the moving thing blood at p lies on (null: the level itself)</summary>
    private static Carrier CarrierAt(Vector3 p, bool wall = false)
    {
        for (int i = 0; i < carriers.Count; i++) if ((wall || carriers[i].Floors) && carriers[i].Has(p)) return carriers[i];
        return null;
    }
    private static Carrier CarrierOf(Collider c)
    {
        if (carrierOf.Count == 0 || c == null) return null;
        try { return carrierOf.TryGetValue(c.Pointer, out var r) ? r : null; } catch { return null; }
    }

    private static Carrier AddCarrier(string name, Transform t, Collider c, Vector3 lo, Vector3 hi, Vector3 floorLo, Vector3 floorHi, bool floors = true)
    {
        if (t == null || c == null) return null;
        var r = new Carrier { Name = name, T = t, At = t.position, Lo = lo, Hi = hi, FloorLo = floorLo, FloorHi = floorHi, Floors = floors };
        carriers.Add(r);
        carrierOf[c.Pointer] = r;
        return r;
    }

    // the things are gone (another map): so is their blood
    private void DropCarriers()
    {
        if (carriers.Count == 0) return;
        carriers.Clear();
        carrierOf.Clear();
        for (int i = 0; i < slots.Length; i++)
        {
            var t = slots[i];
            if (t?.Carry == null) continue;
            Release(t);
            free.Push(t.Index);
        }
        planes.RemoveAll(p => p.Carry != null);
    }

    // where p was when what t lies on stood where it was made
    private static Vector3 RefOf(Tile t, Vector3 p) => t.Carry == null ? p : p - t.Carry.Moved;

    // which cell across / up a wall's plane p is in
    private int PU(WallPlane pl, Vector3 p) => Cell(Dot(p, pl.U) - pl.Su);
    private int PV(WallPlane pl, Vector3 p) => Cell(Dot(p, pl.V) - pl.Sv);

    // everything that lies on them goes along, once a frame (and once more right after we moved one)
    private void MoveCarriers()
    {
        for (int k = 0; k < carriers.Count; k++)
        {
            var c = carriers[k];
            if (c.T == null || c.T.WasCollected) continue;
            Vector3 at = c.T.position, d = at - c.At;
            if (d.x * d.x + d.y * d.y + d.z * d.z < 1e-12f) continue;
            CarryThings(c, d);
            c.At = at;
            c.Moved = c.Moved + d;
            carriedMovesSL++;
            foreach (var pl in planes)
            {
                if (pl.Carry != c) continue;
                pl.C += Dot(d, pl.N);
                pl.Su = Dot(c.Moved, pl.U);
                pl.Sv = Dot(c.Moved, pl.V);
            }
            foreach (var t in slots)
            {
                if (t == null || t.Carry != c) continue;
                t.Origin = t.Origin + d;
                t.BaseY += d.y;
                if (!t.IsWall && t.Bed != null && d.y != 0f)
                    for (int i = 0; i < t.Bed.Length; i++)
                    {
                        if (MathF.Abs(t.Bed[i]) < 500f) t.Bed[i] += d.y;
                        if (MathF.Abs(t.Off[i]) < 500f) t.Off[i] += d.y;
                    }
                for (int i = 0; i < t.Pending.Count; i++) { var q = t.Pending[i]; q.P = q.P + d; t.Pending[i] = q; }
                for (int i = 0; i < t.Parts.Count; i++) { var q = t.Parts[i]; q.P = q.P + d; q.End = q.End + d; t.Parts[i] = q; }
                if (t.View?.Go == null) continue;
                t.View.Go.transform.position = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
                t.View.Move = c.Moved;
                TileBlock(t.View);
                visDirty = true;
            }
        }
    }

    // what of ours lies on it: flesh, organs, footprints
    private void CarryThings(Carrier c, Vector3 d)
    {
        foreach (var q in chunks)
        {
            if (q.State is ChunkState.Fly or ChunkState.Plate || !c.Has(q.P, 0.03f)) continue;
            q.P = q.P + d; q.LastLaid = q.LastLaid + d; q.LastLook = q.LastLook + d;
            if (q.Go != null) Place(q);
            carriedThingsSL++;
        }
        for (int i = 0; i < prints.Count && i < printOn.Length; i++)
        {
            if (!printOn[i] || !c.Has(printAt[i], 0.01f)) continue;
            printAt[i] = printAt[i] + d;
            var go = prints[i].Go;
            if (go != null) go.transform.position = (Vector3)go.transform.position + d;
        }
        foreach (var g in guts)
        {
            if (g.InWound || g.B == null || g.B.Held || !c.Has(g.B.C, 0.05f)) continue;
            var b = g.B;
            for (int i = 0; i < b.N; i++) b.X[i] = b.X[i] + d;
            b.C = b.C + d; b.At = b.At + d;
            g.P = g.P + d; g.Q = g.Q + d; g.Last = g.Last + d;
            b.Wake();
            g.Dirty = true;
            if (g.Go != null) g.Go.transform.position = b.At;
            carriedThingsSL++;
        }
    }

    private string CarriedStatus()
    {
        int floors = 0, walls = 0;
        foreach (var t in slots) if (t?.Carry != null) { if (t.IsWall) walls++; else floors++; }
        string s = $"blood on what moves (fluid): {carriers.Count} things, patches on their floors {floors}, on their walls and ceilings {walls} (moved {carriedMovesSL}x, flesh and organs taken along {carriedThingsSL}x)";
        carriedMovesSL = carriedThingsSL = 0;
        return s;
    }
}