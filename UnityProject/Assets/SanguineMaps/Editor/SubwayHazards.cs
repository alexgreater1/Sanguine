using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    /// <summary>
    /// (154) The subway map, stage 2: what the game side (Plugin/FlowCore.Subway.cs) runs there. "Running train" (switched off): two cars and their
    /// headlamps, the front at z 0, driven south along the west track; "Train hull": its boxes, moved beside it; the boxes TRAIN, THIRD RAIL and ESCALATOR;
    /// "Boards arriving" (switched off): what the platform's boards say while it comes; "Hazard parts": electric arcs, their light.
    /// </summary>
    public static partial class Subway
    {
        internal const float TrainGap = 0.4f;
        static readonly Color RunAmb = new(0.10f, 0.105f, 0.10f), RunIn = new(0.55f, 0.60f, 0.57f);

        /// <summary>How high the top of an escalator step stands whose lower edge has come `u` slots up from the foot (-1: under the floor, 18: at the top, level). FlowCore.Subway.cs has the same.</summary>
        internal static float StepY(float u)
        {
            const float w = 0.6f, all = 18f; u = Mathf.Clamp(u, 0f, all);
            float s = u < w ? u * u / (2f * w) : u > all - w ? all - w - (all - u) * (all - u) / (2f * w) : u - w * 0.5f;
            return MF * s / (all - w);
        }

        static GameObject RunnerPut(string name, MB mb, Vector3 pivot, Transform parent, bool shadows)
        {
            bool gl = name == "Train glass";
            var go = K.Put(name, mb, pivot, parent, MapKit.Col.None, 0.5f, shadows: shadows && name == "Car body", baked: false);
            if (go == null || gl) return go;
            // (inside it is lit by its own strips: brighter)
            var bright = new HashSet<Material> { panel, terrDark, seatO, seatY, adstrip, comb };
            go.GetComponent<MeshRenderer>().sharedMaterials = mb.Mats.Select(m => K.Ambient(m, name == "Car inside" || (name == "Car body" && bright.Contains(m)) ? RunIn : RunAmb)).ToArray();
            return go;
        }

        static void Hazards()
        {
            var g = Group("Running train");
            Car(g, "Run car 1", -TX, 0f, true, false, false, true);
            Car(g, "Run car 2", -TX, CL + TrainGap, false, true, false, true);
            var ga = new MB(K); ga.Box(V(-TX - 0.55f, -0.25f, CL - 0.02f), V(-TX + 0.55f, 2.15f, CL + TrainGap + 0.02f), rubber); K.Put("Run gangway", ga, V(-TX, 1f, CL + 0.2f), g, MapKit.Col.None, 0.3f, shadows: false, baked: false, ambient: RunAmb);
            foreach (var s in new[] { -1f, 1f })
            {
                var l = K.Lamp(s < 0 ? "Headlamp L" : "Headlamp R", LightType.Spot, V(-TX + s * 0.72f, 0.34f, -0.12f), Quaternion.LookRotation(V(-s * 0.03f, -0.045f, -1f)), new Color(1f, 0.95f, 0.84f), 2.6f, 34f, 62f, s > 0, parent: g);
                l.lightmapBakeType = LightmapBakeType.Realtime; Pixel(l);
            }
            var tail = K.Lamp("Tail lamp", LightType.Point, V(-TX, 0.4f, 2 * CL + TrainGap + 0.4f), Quaternion.identity, new Color(1f, 0.12f, 0.06f), 0.9f, 5f, parent: g); tail.lightmapBakeType = LightmapBakeType.Realtime; Pixel(tail);
            g.gameObject.SetActive(false);

            // its boxes: a body for the physics (the pictures go smoothly, these in the game's steps)
            var h = Group("Train hull");
            void Bx(string n, Vector3 a, Vector3 b) { var o = new GameObject(n); o.transform.SetParent(h, false); o.transform.position = (a + b) * 0.5f; o.AddComponent<BoxCollider>().size = b - a; }
            foreach (var z in new[] { 0f, CL + TrainGap }) { Bx("Hull car", V(-TX - CW, -0.24f, z + 0.02f), V(-TX + CW, 2.7f, z + CL - 0.02f)); Bx("Hull boxes", V(-TX - 1.1f, -0.72f, z + 4.6f), V(-TX + 1.1f, -0.2f, z + 10.8f)); foreach (var b in new[] { 2.5f, CL - 2.5f }) Bx("Hull bogie", V(-TX - 0.98f, -0.70f, z + b - 1.35f), V(-TX + 0.98f, -0.25f, z + b + 1.35f)); }
            Bx("Hull gangway", V(-TX - 0.55f, -0.24f, CL), V(-TX + 0.55f, 2.2f, CL + TrainGap));
            h.gameObject.SetActive(false);

            // what the boards say as it comes (over the usual words)
            var bo = Group("Boards arriving"); var mb = new MB(K);
            foreach (var c in new[] { V(-1.9f, 2.7f, 6.5f), V(1.9f, 2.7f, -2.6f) }) { PanelN(mb, ledArrive, c + V(0, 0, -0.041f), Vector3.back, 1.6f, 0.4f); PanelN(mb, ledArrive, c + V(0, 0, 0.041f), Vector3.forward, 1.6f, 0.4f); }
            K.Put("Boards", mb, V(0, 2.7f, 2f), bo, MapKit.Col.None, 0.5f, shadows: false, baked: false); bo.gameObject.SetActive(false);

            // (163) what works them: a dispatcher's key and an emergency train stop on one column by the west track, the rails' switch on the next, a post at each end of the escalator
            Controls.Look(Amb * 1.6f); var st = Group("Stations");
            Controls.TrainPanel(st, "Train", V(-3.145f, 1.46f, 0f), Vector3.right, stain);
            Controls.SideSwitch(st, "Rail", "rail", 512f, 704f, V(-3.045f, 1.27f, 5.2f), Vector3.right, 0.50f, 0.15f, beamGreen, new Vector2(150f, 560f), true, 0f);
            Controls.Newel(st, "Escalator", V(1.57f, 0f, -5.38f), Vector3.forward, 0.30f, stain, true); Controls.Newel(st, "Escalator", V(1.57f, MF, -15.12f), Vector3.back, 0.30f, stain, false);

            // arcs: jagged ribbons from 0 to 1 along x, crossed so that they show from any side
            var hp = Group("Hazard parts"); var rr = new System.Random(154); float Q(float a, float b) => a + (b - a) * (float)rr.NextDouble();
            var hot = K.Glow("sw_arc", new Color(0.8f, 0.9f, 1f), new Color(5f, 6.5f, 9f), bakes: false);
            for (int i = 0; i < 4; i++)
            {
                var a = new MB(K);
                void Bolt(Vector3 p, Vector3 q, float w, float wild, int n)
                {
                    var pts = new Vector3[n + 1]; for (int k = 0; k <= n; k++) { float f = k / (float)n, e = Mathf.Sin(f * Mathf.PI); pts[k] = Vector3.Lerp(p, q, f) + V(Q(-0.3f, 0.3f) / n, Q(-wild, wild) * e, Q(-wild, wild) * e); }
                    for (int k = 0; k < n; k++)
                    {
                        float w0 = w * (1f - 0.6f * k / n), w1 = w * (1f - 0.6f * (k + 1) / n);
                        foreach (var u in new[] { Vector3.up, Vector3.forward }) foreach (var s in new[] { 1f, -1f }) Face(a, hot, Vector3.Cross(Vector3.right, u) * s, pts[k] - u * w0, pts[k] + u * w0, pts[k + 1] + u * w1, pts[k + 1] - u * w1, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                    }
                }
                Bolt(Vector3.zero, Vector3.right, 0.018f, 0.16f, 11); for (int k = 0; k < 3; k++) { float f = Q(0.2f, 0.7f); Bolt(V(f, Q(-0.06f, 0.06f), Q(-0.06f, 0.06f)), V(f + Q(0.15f, 0.4f), Q(-0.4f, 0.4f), Q(-0.4f, 0.4f)), 0.010f, 0.08f, 5); }
                K.Put($"Arc {i}", a, Vector3.zero, hp, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            }
            var al = K.Lamp("Arc light", LightType.Point, Vector3.zero, Quaternion.identity, new Color(0.55f, 0.72f, 1f), 3.2f, 7f, parent: hp); al.lightmapBakeType = LightmapBakeType.Realtime; Pixel(al);
            hp.gameObject.SetActive(false);
        }
    }
}