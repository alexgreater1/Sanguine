using System;
using ImpactLab;
using UnityEngine;
using Vector3 = CarlFlow.V3;

namespace CarlFlow;

/// <summary>
/// (118) Blood on the face of a press's plate, as fluid. Owner: blood on the plate's underside was "just preplaced blood
/// stains, not our fluid blood". The fluid's tiles stand still in the world, so since 113 the plate was no surface for
/// blood at all (blood stayed in the air when it went up). Now its face is a ceiling plane of its own (WallPlane.Holder =
/// the platen's transform): drops thrown up onto it and the blood it held him with (StainPlate) land there, and every
/// frame the plane, its tiles and their views are moved by as much as the plate moved (MovePlates). Their beds are kept
/// as the plate stood when the plane was made (PlateDy), so tiles scanned at different heights still fit together. Its
/// blood hangs, gathers into drops and drips off like any ceiling's; its tiles are never settled or kept as ghosts.
/// </summary>
internal sealed partial class FlowCore
{
    private int plateHitsSinceLog, plateMovesSinceLog, platePlanesMade;
    private float plateMlSinceLog;

    private static float PlateDy(Tile t) => t.Plane?.Holder != null ? t.Plane.Dy : t.Carry != null ? t.Carry.Moved.y : 0f;

    // scanning a plate's own tile: its plate is the surface (else a press's plate is never one: IsLoose)
    private static bool OnItsPlate(Tile t, RaycastHit hit)
    {
        if (t.Plane?.Holder == null) return false;
        try { return IsPlaten(hit.collider?.attachedRigidbody); } catch { return false; }
    }

    // a drop hit something's underside: a press's plate's own plane if it was one
    private WallPlane PlateHit(RaycastHit hit)
    {
        Rigidbody rb;
        try { rb = hit.collider?.attachedRigidbody; } catch { return null; }
        if (rb == null || !IsPlaten(rb)) return null;
        return PlatePlane(rb.transform, hit.point.y);
    }

    private WallPlane PlatePlane(Transform plate, float faceY)
    {
        if (plate == null) return null;
        var ptr = plate.Pointer;
        foreach (var pl in planes) if (pl.Holder != null && pl.Holder.Pointer == ptr) return pl;
        if (planes.Count >= MaxPlanes)
        {
            int unused = planes.FindIndex(x => x.Tiles <= 0 && x.Holder == null);
            if (unused < 0) return null;
            int id = planes[unused].Id;
            bareWall.RemoveWhere(k => k.Item1 == id);
            planes.RemoveAt(unused);
        }
        var n = new Vector3(0f, -1f, 0f);
        var v = new Vector3(0f, 0f, 1f);
        var plane = new WallPlane { Id = nextPlaneId++, N = n, U = Cross(n, v), V = v, C = -faceY, Ceiling = true, Holder = plate, HolderY = plate.position.y, Dy = 0f };
        planes.Add(plane);
        platePlanesMade++;
        if (Settings.DebugLog.Value && platePlanesMade <= 4)
            Plugin.L.LogInfo($"Sanguine: blood on the face of a press's plate ('{plate.name}', face at {faceY:0.###} m): its own ceiling, going up and down with it");
        return plane;
    }

    private void MovePlates()
    {
        if (planes.Count == 0) return;
        try
        {
            foreach (var pl in planes)
            {
                if (pl.Holder == null) continue;
                if (pl.Holder.WasCollected) { pl.Holder = null; continue; }      // (the press is gone: its blood stays where it was)
                float y = pl.Holder.position.y, dy = y - pl.HolderY;
                if (MathF.Abs(dy) < 1e-6f) continue;
                pl.HolderY = y;
                pl.Dy += dy;
                pl.C -= dy;                                                       // (N = down: dot(p, N) = -p.y)
                foreach (var t in slots)
                {
                    if (t == null || t.Plane != pl) continue;
                    t.Origin = new Vector3(t.Origin.x, t.Origin.y + dy, t.Origin.z);
                    t.BaseY += dy;
                    if (t.View?.Go != null) t.View.Go.transform.position = t.Origin;
                }
                plateMovesSinceLog++;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: blood on presses' plates stays put: {e.Message}"); foreach (var pl in planes) pl.Holder = null; }
    }

    private string PlateBloodStatus()
    {
        int tiles = 0, on = 0;
        foreach (var pl in planes) if (pl.Holder != null) { on++; tiles += pl.Tiles; }
        string s = $"blood on presses' plates: {on} plates, {tiles} patches (drops landed on them {plateHitsSinceLog}, laid where one held him {plateMlSinceLog:0.#} ml, moved {plateMovesSinceLog}x)";
        plateHitsSinceLog = plateMovesSinceLog = 0;
        plateMlSinceLog = 0f;
        return s;
    }
}
