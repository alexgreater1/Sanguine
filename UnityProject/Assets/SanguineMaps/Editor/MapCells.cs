using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SanguineMaps
{
    /// <summary>
    /// (161) Which rooms of a map can be seen from which: so the game needn't draw (or light) the others behind their walls. Rooms are boxes; rays between
    /// points in the one and points in the other, half of them from round the first one's doors, stopped by everything but glass and what moves. Kept as empty objects
    /// under "Cells": "name|x0 y0 z0 x1 y1 z1|numbers of the rooms seen from it" (GasStationMap.cs, OurMaps.CellsFrame, reads them).
    /// </summary>
    public static class MapCells
    {
        public static void Make(MapKit K, List<(string name, Bounds b)> cells, Func<string, bool> lets, int rays = 60000)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); Physics.SyncTransforms(); var kept = new List<(GameObject, int)>();
            foreach (var c in K.Root.GetComponentsInChildren<Collider>(true)) if (lets(c.name) && c.gameObject.layer != 2) { kept.Add((c.gameObject, c.gameObject.layer)); c.gameObject.layer = 2; }
            Physics.SyncTransforms(); int n = cells.Count; var see = new bool[n, n];
            const int Batch = 10000; var cmd = new NativeArray<RaycastCommand>(Batch, Allocator.TempJob); var hit = new NativeArray<RaycastHit>(Batch, Allocator.TempJob); var made = new RaycastCommand[Batch]; var qp = new QueryParameters(~(1 << 2), false, QueryTriggerInteraction.Ignore, false);
            for (int i = 0; i < n; i++)
            {
                see[i, i] = true; Bounds a = cells[i].b;
                for (int j = 0; j < n; j++)
                {
                    if (i == j || see[i, j]) continue; Bounds b = cells[j].b;
                    for (int done = 0; done < rays && !see[i, j]; done += Batch)
                    {
                        int s0 = i * 7919 + j * 104729 + done;
                        System.Threading.Tasks.Parallel.For(0, 20, part =>
                        {
                            var rng = new System.Random(s0 + part * 31); float R(float lo, float hi) => lo + (hi - lo) * (float)rng.NextDouble();
                            Vector3 In(Bounds o, bool eye) => new(R(o.min.x + 0.05f, o.max.x - 0.05f), eye ? R(o.min.y + 0.3f, o.max.y - 0.1f) : R(o.min.y + 0.02f, o.max.y - 0.02f), R(o.min.z + 0.05f, o.max.z - 0.05f));
                            Vector3 Near(Bounds o, Vector3 to) => Vector3.Max(o.min, Vector3.Min(o.max, to)); Vector3 Keep(Bounds o, Vector3 q, float e) => Vector3.Max(o.min + Vector3.one * e, Vector3.Min(o.max - Vector3.one * e, q));
                            for (int k = part * (Batch / 20); k < (part + 1) * (Batch / 20); k++)
                            {
                                var p = In(a, true); var q = In(b, false);
                                if ((k & 1) == 1) p = Keep(a, Vector3.Lerp(p, Near(b, p), R(0.5f, 1f)), 0.05f);
                                if ((k & 2) == 2) q = Keep(b, Vector3.Lerp(q, Near(a, q), R(0.5f, 1f)), 0.03f);
                                var d = q - p; made[k] = new RaycastCommand(p, d.normalized, qp, d.magnitude);
                            }
                        });
                        cmd.CopyFrom(made); RaycastCommand.ScheduleBatch(cmd, hit, 128).Complete(); for (int k = 0; k < Batch; k++) if (hit[k].colliderEntityId == default) { see[i, j] = see[j, i] = true; break; }
                    }
                }
            }
            cmd.Dispose(); hit.Dispose(); foreach (var (g, l) in kept) g.layer = l; Physics.SyncTransforms();
            var par = new GameObject("Cells").transform; par.SetParent(K.Root, false); var ci = System.Globalization.CultureInfo.InvariantCulture; int sum = 0; var say = new System.Text.StringBuilder();
            for (int i = 0; i < n; i++) { var b = cells[i].b; var s = Enumerable.Range(0, n).Where(j => see[i, j]).ToArray(); sum += s.Length; string F(float v) => v.ToString("0.00", ci); new GameObject($"{cells[i].name}|{F(b.min.x)} {F(b.min.y)} {F(b.min.z)} {F(b.max.x)} {F(b.max.y)} {F(b.max.z)}|{string.Join(" ", s)}").transform.SetParent(par, false); say.Append($"\n   {i} {cells[i].name}: {string.Join(", ", s.Where(j => j != i).Select(j => cells[j].name))}"); }
            Debug.Log($"MAP: {n} rooms, {sum / (float)n:0.0} of them seen from one on average ({sw.Elapsed.TotalSeconds:0.0} s){say}");
        }
    }
}