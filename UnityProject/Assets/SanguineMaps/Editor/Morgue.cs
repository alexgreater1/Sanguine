using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static SanguineMaps.Factory;

namespace SanguineMaps
{
    /// <summary>
    /// (161) "Toe Tag" made anew: Harrow County General (made up), a clean, white hospital of two storeys standing in thick fog; the first large map (39.4 x 26.4 m a storey).
    /// (159, the first one: a run-down, one-storey morgue: kept in dist/handoff/old-morgue-159.) +z into the building, ground floor y 0, upper floor y 4.4:
    ///   outside       road (y -0.12) z -20..-5.5, pavement z -5.5..0, x -24..24; the glass front (x -5.8..5.8), the emergency's doors under their canopy (x -17.2..-14.6);
    ///   ground floor  lobby x -6..6 z 0.3..11.9 (open to the roof, 7.4 m; the main stair up its east side); emergency x -19.7..-6.2; WC x 6.2..10 z 0.3..6; pharmacy x 6.2..10 z 6.2..11.9;
    ///                 MRI x 10.2..19.7 z 0.3..7.4, its control room x 10.2..15 and supplies x 15.2..19.7 z 7.6..11.9; corridor z 12.1..14.9; mortuary x -19.7..-7.2, crematory x -7..0.3,
    ///                 back stair x 0.5..3.9, lift x 4.1..6.9, laundry x 7.1..19.7, all z 15.1..26.7;
    ///   upper floor   ward x -19.7..-6.2, laboratory x 6.2..13.2, director x 13.4..19.7 z 0.3..8, two padded cells z 8.2..11.9; corridor, open to the lobby; theatre x -19.7..-8.2 (the
    ///                 operating table, the robot surgeon), intensive care x -8..0.3, canteen x 7.1..19.7.
    /// Player starts on the road at (0, -0.12, -14) facing +z. The upper storey is built at y 0 under a group that is lifted at the end.
    /// bench: -executeMethod SanguineMaps.Morgue.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static partial class Morgue
    {
        static MapKit K;
        static System.Random rng;
        const float X0 = -19.7f, X1 = 19.7f, Z0 = 0.3f, Z1 = 26.7f, C0 = 12.1f, C1 = 14.9f, UP = 4.4f, H = 3f, HC = 2.8f, HT = 7.4f, ROOF = 8.3f, RD = -0.12f;
        const float LightCurve = 0.80f, LightScale = 1.02f;
        // the fog: colour, thickness for the map's own surfaces (1/m) and near the ground; Unity's own to match (the game side sets the same)
        static readonly Color Haze = new(0.385f, 0.315f, 0.380f), HazeUp = new(0.36f, 0.32f, 0.41f), HazeSun = new(0.78f, 0.52f, 0.27f), FlatAmbient = new(0.085f, 0.08f, 0.085f), Far = new(0.070f, 0.052f, 0.062f);
        // (162) at sundown: the sun low over the left of the road, behind who stands before the front
        internal static readonly Vector3 ToSun = new Vector3(-0.64f, 0.185f, -0.745f).normalized; static readonly Color SunCol = new(1f, 0.52f, 0.22f); const float SunK = 1.45f;
        const float FogK = 0.0060f, FogLow = 0.013f, FogUnity = 0.013f;
        static readonly Color Day = new(0.93f, 0.975f, 1f), Neutral = new(1f, 0.985f, 0.95f), Warm = new(1f, 0.84f, 0.62f), Fire = new(1f, 0.46f, 0.14f), Red = new(1f, 0.10f, 0.08f);

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots =
        {
            new(3.2f, RD, -8.6f), new(-1.4f, 0f, 4.4f), new(-13.6f, 0f, 6.4f), new(-10.9f, 0f, 18.0f), new(-3.2f, 0f, 17.2f), new(12.6f, 0f, 18.8f),
            new(-12.7f, UP, 6.0f), new(-17.3f, UP, 17.8f), new(11.5f, UP, 7.4f), new(12.4f, UP, 20.2f),
        };

        static Material wall, wallTeal, wallWarm, tile, tileTeal, floorT, vinyl, vinylB, hexa, ceil, oak, pad, carpet, stain, brushed, steel, steelDark, galv, chrome, mirror, black, white, enamel, cream, rubber, teal, tealL, redP, yellow, blue, greenP,
            linen, linenTeal, bag, glass, glassFix, glassFrost, led, ledSoft, tube, tubeDead, housing, lens, bulb, fireBrick, ash, urn, brass, fluid, fluidPink, amber, jars, dark, coffinLining, leaf, bark, hedge, soil, grass, asphalt, paving, kerb, render, renderBand,
            frameM, roadPaint, clearBag, bloodBag, pillW, ivTube, foam, screenOff, cabGlass, retortM, numbers, toeTag, board, xChest, xSkull, anatomy, weights, panel, coldLed, form, bio, burn, tagNote, check, voltage, exitS, front, emergency, logo, directory, vitals, flat, desk,
            mriscan, robot, liftInd, washPanel, magnet, oxygen, amb, pills, menu, vendA, vendB, poWash, poPain, poDonor, poQuiet, poRobot, wayGW, wayGE, wayG0, wayUW, wayUE, hazardF, redGlow, blueGlow, liftGlow;
        static readonly Dictionary<string, Material> plates = new();

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();
        static float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        static Transform gG, gU, cur; static readonly List<(string name, Bounds b)> cells = new();
        static Transform Group(string n, Transform parent = null) { var g = new GameObject(n).transform; g.SetParent(parent != null ? parent : cur != null ? cur : K.Root, false); return g; }
        static float curY => cur == gU ? UP : 0f;

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Morgue", "Slaughterhouse", "GasStation");
                Factory.K = K;                                             // (the shape helpers shared with the factory ask it for the textures' scale)
                rng = new System.Random(42);
                flickers = 0; blockers = 0; gurneys = 0; leaves = 0; beds = 0; Fl[0].Clear(); Fl[1].Clear(); plates.Clear(); pics.Clear(); cells.Clear(); glowN = 0; cur = null;
                MapTexMorgue.Make(K);
                K.Root = new GameObject("Morgue").transform;
                gG = Group("Ground floor"); gU = Group("Upper floor");
                Materials();
               
                panes = new MB(K); mullions = new MB(K); fixedPanes = new MB(K);
                Openings();
                Storey(0); GroundRooms(); Lobby(); Emergency(); Restroom(); Pharmacy(); Mri(); Supplies(); CorridorG(); Mortuary(); Crematory(); BackStair(); Lift(); Laundry(); Boxes(); LooseSteel(); Remains();
                Storey(1); UpperRooms(); Ward(); Laboratory(); Director(); Cells(); CorridorU(); Theatre(); IntensiveCare(); Canteen();
                cur = K.Root; Outside(); Glass(); Lights();
                gU.position = V(0, UP, 0);
                Physics.SyncTransforms();
                var sky = K.SkyDayMat(DuskSky(), ToSun); sky.SetColor("_SunCol", new Color(1f, 0.60f, 0.24f)); sky.SetFloat("_Sun", 2.2f); sky.SetColor("_Ground", Haze); sky.SetColor("_GroundSun", new Color(HazeSun.r, HazeSun.g, HazeSun.b, 1f));
                Atmosphere(sky, true);
                Dome(sky, 250f);
                FogOn();
                MapBake.LightProbeGrid(K, ProbeBoxes(), new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f)));
                CheckPictures();
                { int l = cells.FindIndex(c => c.name == "Lobby"); var lb = cells[l].b; lb.SetMinMax(lb.min, V(lb.max.x, 8.25f, lb.max.z)); cells[l] = ("Lobby", lb); foreach (var nm in new[] { "Corridor", "Corridor up" }) { int ci = cells.FindIndex(c => c.name == nm); var cb = cells[ci].b; cells.RemoveAt(ci); foreach (var (t, x0, x1) in new[] { (" west", X0, -6f), (" middle", -6f, 4f), (" east", 4f, X1) }) { var q = cb; q.SetMinMax(V(x0, cb.min.y, cb.min.z), V(x1, cb.max.y, cb.max.z)); cells.Add((nm + t, q)); } } // (162) outside: one that holds what stands there (nobody is "in" it), six that say what is seen from where
                void Ob(string n, float x0, float x1, float z0, float z1) { var ob = new Bounds(); ob.SetMinMax(V(x0, -0.6f, z0), V(x1, 12f, z1)); cells.Add((n, ob)); }
                Ob("all Outside", -24f, 24f, -21f, -0.02f); foreach (var (t, x0, x1) in new[] { ("west", -24f, -8f), ("middle", -8f, 8f), ("east", 8f, 24f) }) { Ob("Forecourt " + t, x0, x1, -5.5f, -0.02f); Ob("Road " + t, x0, x1, -21f, -5.5f); } }
                MapCells.Make(K, cells, n => n.ToLower().Contains("glass") || n.StartsWith("Lift door") || n.StartsWith("Door leaf") || n.StartsWith("Lift car") || n.StartsWith("Surgeon") || n.StartsWith("Washer") || n.StartsWith("Plant") || n.StartsWith("Oxygen"));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Morgue.unity");
                Debug.Log($"MAP: hospital laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 15f, 2048, 512, 4);
                    var probes = MapBake.SaveLightProbes(K, new Bounds(V(0, 3.7f, 13.5f), V(40.2f, 8.2f, 27.2f)), 0.8f, 0.35f, new Color(0.005f, 0.005f, 0.005f), LightCurve, LightScale);
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K, 0.5f);
                    var prefab = MapBake.SavePrefab(K);
                    { var tr = cells.Find(c => c.name == "Theatre up").b; tr.SetMinMax(tr.min - V(0.1f, 0.5f, 0.1f), tr.max + V(0.1f, 0.1f, 0.1f)); probesDark = probes != null ? MapBake.DarkProbes(K, probes, tr, 0.07f) : null; }
                    MapBake.Bundle(K, "sanguine_morgue.bundle", prefab, sky, probes, probesDark);
                    Atmosphere(sky, false);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_morgue.thumb", V(4.6f, 1.6f, -10.8f), V(-3.4f, 3.0f, 0f));
                }
                Atmosphere(sky, false);
                if (!string.IsNullOrEmpty(outDir)) Shots(outDir);
                Debug.Log($"MAP: all done in {sw.Elapsed.TotalSeconds:F0} s");
            }
            catch (Exception e)
            {
                Debug.LogError("BENCH FAILED: " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        // light probes a room at a time (a storey's floor y): the lowest just over the floor
        static (Vector3, Vector3, Vector3)[] ProbeBoxes()
        {
            var l = new List<(Vector3, Vector3, Vector3)>();
            void Bx(float x0, float x1, float z0, float z1, float y0, float y1, float d, float dy) { float nx = Mathf.Max(1, Mathf.Round((x1 - x0) / d)), nz = Mathf.Max(1, Mathf.Round((z1 - z0) / d)), ny = Mathf.Max(1, Mathf.Round((y1 - y0) / dy)); l.Add((V(x0, y0, z0), V(x1, y1, z1), V((x1 - x0) / nx - 1e-5f, (y1 - y0) / ny - 1e-5f, (z1 - z0) / nz - 1e-5f))); }
            void Rm(float f, float x0, float x1, float z0, float z1, float h, float d = 1.3f) => Bx(x0 + 0.15f, x1 - 0.15f, z0 + 0.15f, z1 - 0.15f, f + 0.22f, f + h - 0.25f, d, 1.25f);
            Bx(-23f, 23f, -19.8f, -0.2f, RD + 0.25f, 3.0f, 2.3f, 1.3f); Bx(-23f, 23f, -19.8f, -0.2f, 5.4f, 5.4f, 4.6f, 1f); Bx(-24f, 24f, -20f, 28f, 9.2f, 13f, 6f, 3.8f);
            Rm(0, -6f, 6f, Z0, 11.9f, HT); Rm(0, X0, -6.2f, Z0, 11.9f, H); Rm(0, 6.2f, 10f, Z0, 6f, H); Rm(0, 6.2f, 10f, 6.2f, 11.9f, H); Rm(0, 10.2f, X1, Z0, 7.4f, H); Rm(0, 10.2f, 15f, 7.6f, 11.9f, H); Rm(0, 15.2f, X1, 7.6f, 11.9f, H); Rm(0, X0, X1, C0, C1, HC);
            Rm(0, X0, -7.2f, 15.1f, Z1, H); Rm(0, -7f, 0.3f, 15.1f, Z1, H); Rm(0, 0.5f, 3.9f, 15.1f, 22.5f, HT, 1.1f); Rm(0, 4.1f, 6.9f, 15.1f, 17.7f, HT, 1.2f); Rm(0, 7.1f, X1, 15.1f, Z1, H);
            Rm(UP, X0, -6.2f, Z0, 11.9f, H); Rm(UP, 6.2f, 13.2f, Z0, 11.9f, H); Rm(UP, 13.4f, X1, Z0, 8f, H); Rm(UP, 13.4f, 16.4f, 8.2f, 11.9f, H); Rm(UP, 16.6f, X1, 8.2f, 11.9f, H); Rm(UP, X0, X1, C0, C1, HC);
            Rm(UP, X0, -8.2f, 15.1f, Z1, H); Rm(UP, -8f, 0.3f, 15.1f, Z1, H); Rm(UP, 7.1f, X1, 15.1f, Z1, H);
            // in the doorways
            foreach (int f in new[] { 0, 1 }) foreach (var o in Fl[f]) if (o.Y0 < 0.01f && o.Y1 < 3f && !o.NoLine) { float y = f * UP, t = (o.T0 + o.T1) / 2; if (o.X) l.Add((V(o.A + 0.2f, y + 0.22f, t), V(o.B - 0.2f, y + 1.7f, t), V(Mathf.Max(0.4f, (o.B - o.A - 0.4f) / 2 - 1e-4f), 0.74f, 1f))); else l.Add((V(t, y + 0.22f, o.A + 0.2f), V(t, y + 1.7f, o.B - 0.2f), V(1f, 0.74f, Mathf.Max(0.4f, (o.B - o.A - 0.4f) / 2 - 1e-4f)))); }
            return l.ToArray();
        }

        static void Shots(string dir)
        {
            MapBake.BenchQuality();
            var men = MapBake.Mannequins(Spots);
            string only = Environment.GetEnvironmentVariable("BENCH_ONLY");
            void S(string n, Vector3 a, Vector3 b, float fov = 75f)
            {
                if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(n)) return;
                bool inside = a.z > 0.1f && Mathf.Abs(a.x) < 20f; RenderSettings.fogDensity = inside ? 0.004f : FogUnity;
                MapBake.Shot(dir, n, a, b, fov);
            }
            const float E = 1.7f, U = UP + 1.7f;
            S("start", V(0f, E + RD, -14f), V(0f, 2.6f, 0f)); S("front", V(9f, E + RD, -11f), V(-6f, 2.6f, 0f)); S("bay", V(-9.6f, E, -4.6f), V(-17.5f, 1.8f, -4.5f)); S("road", V(-3f, E, -1.0f), V(6f, 1.2f, -16f)); S("across", V(-20f, E + RD, -17f), V(-8f, 2.2f, 0f));
            S("lobby", V(-3.2f, E, 1.2f), V(1.6f, 2.6f, 11f), 85f); S("lobby2", V(2.6f, E, 10.8f), V(-2.4f, 2.4f, 0f), 85f); S("desk", V(-0.6f, E, 6.0f), V(-4.4f, 1.5f, 11f)); S("gallery", V(-4.4f, U, 12.5f), V(2f, 1.0f, 2.5f), 85f); S("stair", V(4.9f, U - 0.6f, 9.6f), V(2.8f, 0.5f, 1f), 80f);
            S("er", V(-7f, E, 5.2f), V(-17.6f, 1.0f, 8.6f), 80f); S("er2", V(-18.8f, E, 6.4f), V(-9f, 1.1f, 3.2f), 80f); S("wc", V(6.7f, E, 5.2f), V(9.6f, 1.1f, 1.6f), 85f); S("pharmacy", V(7.9f, E, 11.4f), V(8.4f, 1.1f, 6.4f), 80f);
            S("mri", V(11f, E, 6.7f), V(16.4f, 1.1f, 2.6f), 80f); S("control", V(14.5f, E, 11.3f), V(11.4f, 1.2f, 7.4f), 80f); S("supplies", V(16.9f, E, 11.4f), V(17.6f, 1.1f, 7.8f), 85f);
            S("corridor", V(-15f, E, 13.1f), V(4f, 1.5f, 13.6f)); S("corridor2", V(18.6f, E, 13.8f), V(0f, 1.4f, 13.4f)); S("mortuary", V(-13.4f, E, 15.7f), V(-15f, 1.0f, 24f), 85f); S("mortuary2", V(-8f, E, 25.8f), V(-16.5f, 1.0f, 17f), 80f); S("drawers", V(-14.6f, E, 23.6f), V(-18.4f, 1.0f, 19f), 75f);
            S("crem", V(-0.5f, E, 16f), V(-3.8f, 1.1f, 25f), 80f); S("backstair", V(2.1f, E, 15.5f), V(1.4f, 1.8f, 21.5f), 85f); S("lift", V(5.5f, E, 12.4f), V(5.5f, 1.3f, 17f), 75f); S("laundry", V(11.9f, E, 15.8f), V(14.6f, 1.0f, 26f), 85f); S("laundry2", V(8f, E, 25.6f), V(18f, 1.0f, 17f), 80f);
            S("ward", V(-13f, U, 11.4f), V(-13.6f, UP + 0.9f, 1f), 85f); S("ward2", V(-7f, U, 1.4f), V(-18f, UP + 0.8f, 8.6f), 80f); S("lab", V(8.8f, U, 11.3f), V(10.2f, UP + 1f, 2f), 85f); S("director", V(13.9f, U, 3.4f), V(18.6f, UP + 1.0f, 4.2f), 85f); S("cell", V(14.9f, U, 11.5f), V(14.9f, UP + 0.8f, 8.4f), 85f);
            S("ucorridor", V(-17.6f, U, 13.9f), V(4f, UP + 1.5f, 13f)); S("ucorridor2", V(17.6f, U, 13f), V(0f, UP + 1.4f, 13.6f)); S("screen", V(-12.55f, U - 0.05f, 18.75f), V(-11.95f, UP + 1.43f, 19.45f), 62f); S("theatre", V(-10.4f, U, 15.9f), V(-14.8f, UP + 1.1f, 22f), 80f); S("theatre2", V(-18.8f, U, 25.4f), V(-12.6f, UP + 1.0f, 19f), 80f); S("claw", V(-12.9f, U, 18.4f), V(-15.0f, UP + 1.1f, 20.2f), 62f); S("clawhand", V(-14.45f, UP + 1.75f, 18.75f), V(-15.05f, UP + 1.75f, 19.6f), 50f); S("clawfoot", V(-17.3f, U, 18.3f), V(-15.4f, UP + 1.0f, 20.3f), 60f); S("table", V(-12.3f, U, 19.0f), V(-14.4f, UP + 1.0f, 21.2f), 65f); { var hd = GameObject.Find("Surgeon mount 2").transform; for (int k = 0; k < 10; k++) { var ns = new[] { "Surgeon needle", "Surgeon needle 2", "Surgeon scalpel", "Surgeon grip", "Surgeon iron", "Surgeon acid", "Surgeon frost", "Surgeon stapler", "Surgeon hammer", "Surgeon shock" }; for (int i = 0; i < 10; i++) hd.Find(ns[i]).gameObject.SetActive(i == k); var p = hd.Find(ns[k]).position; S($"tool{k}", p + V(0.30f, 0.05f, -0.22f), p, 45f); } for (int i = 0; i < 10; i++) hd.Find(new[] { "Surgeon needle", "Surgeon needle 2", "Surgeon scalpel", "Surgeon grip", "Surgeon iron", "Surgeon acid", "Surgeon frost", "Surgeon stapler", "Surgeon hammer", "Surgeon shock" }[i]).gameObject.SetActive(i == 0); } S("smudge", V(-8.6f, E, 9.4f), V(-10.9f, 1.2f, 11.9f), 60f);
            S("orwindow", V(-16.4f, U, 14.2f), V(-14f, UP + 1.0f, 21f), 70f); S("icu", V(-4.2f, U, 15.6f), V(-4f, UP + 1f, 26f), 85f); S("canteen", V(11.4f, U, 15.7f), V(14.4f, UP + 1f, 26f), 85f); S("canteen2", V(8.2f, U, 25.6f), V(18.4f, UP + 1.1f, 17.6f), 80f);
            S("token", tokenAt + V(-0.1f, 0.35f, -1.5f), tokenAt + V(0f, 0.15f, 0f), 45f); S("above", V(-26f, 21f, -26f), V(2f, 0f, 6f), 60f);
            DarkTheatre();
            S("dark_theatre", V(-10.4f, U, 15.9f), V(-14.8f, UP + 1.1f, 22f), 80f); S("dark_theatre2", V(-18.8f, U, 25.4f), V(-12.6f, UP + 1.0f, 19f), 80f); S("dark_table", V(-12.3f, U, 19.0f), V(-14.4f, UP + 1.0f, 21.2f), 65f); S("switch", V(-12.7f, U, 16.4f), V(-13.2f, UP + 1.28f, 15.1f), 40f);
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }
        // (173) the operating room with its lights off, as FlowCore.Hospital.Lights.cs does it
        static string probesDark;
        static void DarkTheatre()
        {
            const float K0 = 0.10f; var tr = cells.Find(c => c.name == "Theatre up").b; tr.Expand(0.7f); var made = new Dictionary<Material, Material>(); int n = 0;
            foreach (var r in K.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!tr.Contains(r.bounds.min) || !tr.Contains(r.bounds.max) || r.name.StartsWith("Lamp lenses")) continue; n++;
                r.sharedMaterials = r.sharedMaterials.Select(m => { if (m == null || !m.HasProperty("_MapBoost")) return m; if (made.TryGetValue(m, out var d)) return d; d = new Material(m); d.SetFloat("_MapBoost", m.GetFloat("_MapBoost") * K0); d.SetFloat("_ProbeGain", m.GetFloat("_ProbeGain") * 0.12f); d.SetColor("_Ambient", m.GetColor("_Ambient") * K0); if (r.name == "Panel") d.SetColor("_EmissionColor", Color.black); return made[m] = d; }).ToArray();
            }
            foreach (var t in K.Root.GetComponentsInChildren<Transform>(true)) if (t.name == "Theatre dark" || t.name == "Lit" && t.parent != null && t.parent.name == "Touch Theatre lights") t.gameObject.SetActive(true);
            foreach (var p in K.Root.GetComponentsInChildren<ReflectionProbe>()) if (tr.Contains(p.transform.position)) p.intensity *= 0.10f;
            if (probesDark != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probesDark);
            Debug.Log($"MAP: the operating room dark: {n} things");
        }
        static Vector3 tokenAt;

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            Material Sf(string id, float t, float r, float g, float b, string key, float r0 = 0f, float r1 = 1f, float metal = -1f, float bump = 1f, bool big = false) => K.Surface(id, t, new Color(r, g, b), r0, r1, metal, bump, "mo_" + key, big: big);
            Material Pl(string key, float r, float g, float b, float s = 0.45f, float m = 0f) => K.Plain("mo_" + key, new Color(r, g, b), s, m);
            wall = Sf("Roller", 1f, 0.87f, 0.885f, 0.89f, "wall", 0.35f, 0.95f); wallTeal = Sf("Roller", 1f, 0.40f, 0.66f, 0.69f, "wallteal", 0.35f, 0.95f); wallWarm = Sf("Roller", 1f, 0.86f, 0.845f, 0.81f, "wallwarm", 0.35f, 0.95f);
            tile = Sf("WallTile", 1.2f, 0.90f, 0.915f, 0.92f, "walltile", big: true); tileTeal = Sf("WallTile", 1.2f, 0.36f, 0.64f, 0.67f, "walltileteal", big: true);
            floorT = Sf("Porcelain", 1.2f, 0.80f, 0.815f, 0.82f, "porcelain", big: true); vinyl = Sf("Vinyl", 1.2f, 0.76f, 0.80f, 0.815f, "vinyl"); vinylB = Sf("Vinyl", 1.2f, 0.52f, 0.71f, 0.735f, "vinylteal"); hexa = Sf("HexClean", 0.6f, 0.84f, 0.86f, 0.865f, "hexclean");
            ceil = Sf("CeilPanel", 1.2f, 0.90f, 0.905f, 0.905f, "ceil"); oak = Sf("Oak", 1.2f, 0.96f, 0.95f, 0.93f, "oak"); pad = Sf("Padding", 0.8f, 0.88f, 0.88f, 0.85f, "pad"); carpet = Sf("Carpet", 0.6f, 0.17f, 0.36f, 0.39f, "carpetteal");
            stain = Sf("Metal009", 1.1f, 1.10f, 1.12f, 1.13f, "stainless", 0.18f, 0.42f, 0.06f); brushed = Sf("Metal009", 0.7f, 1.22f, 1.235f, 1.25f, "brushed", 0.14f, 0.36f, 0.06f); steel = Pl("steel", 0.74f, 0.765f, 0.78f, 0.6f, 0.1f); steelDark = Pl("steeldark", 0.22f, 0.24f, 0.25f, 0.5f, 0.2f); galv = Pl("galv", 0.62f, 0.64f, 0.65f, 0.5f, 0.2f);
            chrome = Pl("chrome", 0.78f, 0.79f, 0.80f, 0.88f, 0.6f); mirror = Pl("mirror", 0.86f, 0.88f, 0.88f, 0.97f, 1f); black = Pl("black", 0.035f, 0.037f, 0.04f, 0.5f); white = Pl("white", 0.86f, 0.87f, 0.87f, 0.6f); enamel = Pl("enamel", 0.90f, 0.91f, 0.915f, 0.8f); cream = Pl("cream", 0.80f, 0.79f, 0.75f, 0.45f);
            rubber = Pl("rubber", 0.05f, 0.052f, 0.055f, 0.35f); teal = Pl("teal", 0.02f, 0.40f, 0.44f, 0.55f); tealL = Pl("teall", 0.62f, 0.80f, 0.81f, 0.5f); redP = Pl("red", 0.70f, 0.06f, 0.07f, 0.55f); yellow = Pl("yellow", 0.86f, 0.64f, 0.08f, 0.5f); blue = Pl("blue", 0.10f, 0.22f, 0.46f, 0.5f); greenP = Pl("green", 0.12f, 0.42f, 0.24f, 0.5f);
            linen = Sf("Linen", 1f, 0.90f, 0.91f, 0.915f, "linen"); linenTeal = Sf("Linen", 1f, 0.34f, 0.66f, 0.68f, "linenteal"); coffinLining = Sf("Linen", 0.6f, 0.90f, 0.87f, 0.82f, "lining"); bag = Pl("bag", 0.045f, 0.047f, 0.055f, 0.56f);
            glass = K.GlassMat("mo_glass", new Color(0.72f, 0.82f, 0.84f, 0.07f), 0.10f); glassFix = K.GlassMat("mo_glassfix", new Color(0.70f, 0.84f, 0.85f, 0.10f), 0.05f); glassFrost = K.GlassMat("mo_glassfrost", new Color(0.86f, 0.91f, 0.92f, 0.62f), 0f);
            led = K.Glow("mo_led", new Color(0.95f, 0.97f, 1f), new Color(1.35f, 1.4f, 1.42f), bakes: false); ledSoft = K.Glow("mo_ledsoft", new Color(0.9f, 0.95f, 0.96f), new Color(0.85f, 0.95f, 0.98f), bakes: false);
            tube = K.Glow("mo_tube", new Color(0.95f, 1f, 0.97f), new Color(1.8f, 2.0f, 1.9f), bakes: false); tubeDead = Pl("tubedead", 0.5f, 0.5f, 0.49f, 0.6f); housing = Pl("housing", 0.86f, 0.87f, 0.87f, 0.5f); lens = K.Glow("mo_lens", new Color(1f, 1f, 0.98f), new Color(2.6f, 2.6f, 2.5f), bakes: false); bulb = K.Glow("mo_bulb", new Color(1f, 0.85f, 0.6f), new Color(2.4f, 1.7f, 0.95f), bakes: false);
            redGlow = K.Glow("mo_redglow", new Color(0.8f, 0.05f, 0.05f), new Color(2.6f, 0.16f, 0.12f), bakes: false); blueGlow = K.Glow("mo_blueglow", new Color(0.05f, 0.1f, 0.8f), new Color(0.2f, 0.5f, 2.8f), bakes: false);
            fireBrick = K.Surface("Bricks105", 1.1f, new Color(0.55f, 0.32f, 0.20f), 0.7f, 1f, key: "mo_firebrick"); Lit(fireBrick, new Color(2.6f, 0.78f, 0.16f)); ash = K.Surface("Concrete034", 0.5f, new Color(0.70f, 0.69f, 0.67f), 0.9f, 1f, key: "mo_ash"); urn = Pl("urn", 0.03f, 0.30f, 0.33f, 0.85f, 0.2f); brass = Pl("brass", 0.70f, 0.52f, 0.22f, 0.7f, 0.6f); retortM = Pl("retort", 0.82f, 0.835f, 0.84f, 0.62f);
            fluid = Pl("fluid", 0.74f, 0.66f, 0.38f, 0.9f); fluidPink = Pl("fluidpink", 0.80f, 0.34f, 0.36f, 0.9f); amber = Pl("amber", 0.36f, 0.16f, 0.05f, 0.9f); dark = Pl("dark", 0.014f, 0.015f, 0.016f, 0.05f); clearBag = Pl("clearbag", 0.80f, 0.86f, 0.87f, 0.9f); bloodBag = Pl("bloodbag", 0.34f, 0.02f, 0.03f, 0.85f); pillW = Pl("pill", 0.90f, 0.90f, 0.88f, 0.5f); ivTube = Pl("ivtube", 0.84f, 0.88f, 0.89f, 0.8f);
            foam = Pl("foam", 0.07f, 0.09f, 0.10f, 0.42f); screenOff = Pl("screenoff", 0.02f, 0.024f, 0.03f, 0.85f); cabGlass = Pl("cabglass", 0.42f, 0.53f, 0.56f, 0.92f); leaf = Pl("leaf", 0.10f, 0.30f, 0.13f, 0.5f); bark = Pl("bark", 0.055f, 0.055f, 0.06f, 0.15f); hedge = K.Surface("Grass004", 0.9f, new Color(0.20f, 0.30f, 0.20f), 0.7f, 1f, key: "mo_hedge"); soil = K.Surface("Ground037", 1.4f, new Color(0.32f, 0.27f, 0.23f), 0.5f, 1f, key: "mo_soil");
            grass = K.Surface("Grass004", 2.2f, new Color(0.36f, 0.43f, 0.33f), 0.6f, 1f, key: "mo_grass"); asphalt = K.Surface("Asphalt031", 3.2f, new Color(0.42f, 0.44f, 0.46f), 0.05f, 0.62f, key: "mo_asphalt", big: true); paving = Sf("Porcelain", 1.2f, 0.56f, 0.575f, 0.585f, "paving", 0.35f, 1f, big: true); kerb = K.Surface("Concrete034", 1.6f, new Color(0.68f, 0.69f, 0.69f), 0.3f, 0.8f, key: "mo_cap");
            render = Sf("Roller", 1f, 0.76f, 0.785f, 0.80f, "render", 0.5f, 1f); renderBand = Sf("Roller", 1f, 0.10f, 0.40f, 0.43f, "renderband", 0.45f, 0.95f); frameM = Pl("frame", 0.30f, 0.325f, 0.335f, 0.55f, 0.15f); roadPaint = K.Painted(Pl("roadpaint", 0.72f, 0.73f, 0.73f, 0.4f));
            Material Sg(string key, string png, float glow = 0f, float smooth = 0.5f) => K.Sign("mo_" + key, png + ".png", glow, smooth: smooth);
            numbers = Sg("numbers", "numbers"); toeTag = Sg("toetag", "toetag"); board = Sg("board", "board", 0f, 0.8f); xChest = Sg("xchest", "xray_chest", 1.6f); xSkull = Sg("xskull", "xray_skull", 1.6f); anatomy = Sg("anatomy", "anatomy"); weights = Sg("weights", "weights"); panel = Sg("panel", "panel", 0.05f); coldLed = Sg("coldled", "coldled", 1.4f);
            form = Sg("form", "form", 0f, 0.2f); jars = Sg("jars", "jars", 0f, 0.3f); bio = Sg("bio", "bio"); burn = Sg("burn", "burn"); tagNote = Sg("tagnote", "tagnote"); check = Sg("check", "check"); voltage = Sg("voltage", "voltage"); exitS = Sg("exit", "exit", 1.1f); hazardF = K.Painted(Sg("hazardf", "hazard"));
            front = Sg("front", "front", 1.5f); emergency = Sg("emergency", "emergency", 1.7f); logo = Sg("logo", "logo", 0.35f); directory = Sg("directory", "directory", 0.25f); vitals = Sg("vitals", "vitals", 1.3f, 0.8f); flat = Sg("flat", "flat", 1.3f, 0.8f); desk = Sg("desk", "desk", 1.2f, 0.8f); mriscan = Sg("mriscan", "mriscan", 1.2f, 0.8f); robot = Sg("robot", "robot", 1.3f, 0.8f);
            liftInd = Sg("liftind", "liftind", 1.6f, 0.8f); washPanel = Sg("washpanel", "washpanel", 0.3f); magnet = Sg("magnet", "magnet"); oxygen = Sg("oxygen", "oxygen"); amb = K.Sign("mo_amb", "amb.png", 0f, cutout: 0f); amb.SetTexture("_OpacityMap", null); pills = Sg("pills", "pills"); menu = Sg("menu", "menu", 0.7f); vendA = Sg("venda", "vend_pop", 1.0f); vendB = Sg("vendb", "vend_zing", 1.0f);
            poWash = Sg("powash", "po_wash"); poPain = Sg("popain", "po_pain"); poDonor = Sg("podonor", "po_donor"); poQuiet = Sg("poquiet", "po_quiet"); poRobot = Sg("porobot", "po_robot"); wayGW = Sg("waygw", "way_gw", 0.45f); wayGE = Sg("wayge", "way_ge", 0.45f); wayG0 = Sg("wayg0", "way_g0", 0.45f); wayUW = Sg("wayuw", "way_uw", 0.45f); wayUE = Sg("wayue", "way_ue", 0.45f);
            foreach (var p in new[] { "er", "wc", "pharm", "ctrl", "mri", "supply", "morgue", "crem", "stairs", "lift", "laundry", "ward", "lab", "dir", "iso1", "iso2", "or", "icu", "canteen", "stairs2", "lift2" }) plates[p] = Sg("p_" + p, "p_" + p);
        }
        // a surface that also glows by its own picture (and lights the bake)
        static void Lit(Material m, Color e) { m.SetTexture("_EmissionMap", m.GetTexture("_MainTex")); m.SetColor("_EmissionColor", e); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive; }

        // the fog's lamps (world), and the fog given to every material of this map
        static int glowN; static readonly (Vector3 p, float r, Color c)[] glows = new (Vector3, float, Color)[8];
        static void FogGlow(Vector3 p, float size, Color c, float k) { if (glowN < 8) glows[glowN++] = (p, size, c * k); }
        static void FogOn()
        {
            var ms = new HashSet<Material>(); foreach (var r in K.Root.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_FogMin")) ms.Add(m);
            foreach (var m in ms)
            {
                m.SetColor("_FogCol", Haze); m.SetColor("_FogUp", HazeUp); m.SetVector("_FogSun", new Vector4(ToSun.x, 0f, ToSun.z, 0f) / Mathf.Sqrt(ToSun.x * ToSun.x + ToSun.z * ToSun.z) + new Vector4(0, 0, 0, 1f)); m.SetColor("_FogSunC", HazeSun); m.SetVector("_FogMin", new Vector4(-20f, -1f, 0.0f, FogK)); m.SetVector("_FogMax", new Vector4(20f, ROOF - 0.2f, 27f, FogLow));
                for (int i = 0; i < 8; i++) { var g = i < glowN ? glows[i] : (V(0, -99, 0), 1f, Color.black); m.SetVector($"_FogG{i}", new Vector4(g.Item1.x, g.Item1.y, g.Item1.z, g.Item2)); m.SetVector($"_FogC{i}", g.Item3); }
                EditorUtility.SetDirty(m);
            }
            Debug.Log($"MAP: fog on {ms.Count} materials, {glowN} lamps glowing in it");
        }

        // ------------------------------------------------------------------ shapes of this map
        static void Top(MB mb, Material m, float x0, float x1, float z0, float z1, float y, bool up = true)
        {
            float t = K.TileOf(m); if (x1 - x0 < 1e-3f || z1 - z0 < 1e-3f) return;
            Face(mb, m, up ? Vector3.up : Vector3.down, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), V2(x0 / t, z0 / t), V2(x0 / t, z1 / t), V2(x1 / t, z1 / t), V2(x1 / t, z0 / t));
        }
        static void SideX(MB mb, Material m, float x, float sx, float z0, float z1, float y0, float y1)
        {
            if (z1 - z0 < 1e-3f || y1 - y0 < 1e-3f) return; float t = K.TileOf(m);
            Face(mb, m, V(sx, 0, 0), V(x, y0, z0), V(x, y1, z0), V(x, y1, z1), V(x, y0, z1), V2(z0 / t, y0 / t), V2(z0 / t, y1 / t), V2(z1 / t, y1 / t), V2(z1 / t, y0 / t));
        }
        static void SideZ(MB mb, Material m, float z, float sz, float x0, float x1, float y0, float y1)
        {
            if (x1 - x0 < 1e-3f || y1 - y0 < 1e-3f) return; float t = K.TileOf(m);
            Face(mb, m, V(0, 0, sz), V(x0, y0, z), V(x0, y1, z), V(x1, y1, z), V(x1, y0, z), V2(x0 / t, y0 / t), V2(x0 / t, y1 / t), V2(x1 / t, y1 / t), V2(x1 / t, y0 / t));
        }
        static void Bx(MB mb, Material m, float x0, float y0, float z0, float x1, float y1, float z1) => mb.Box(V(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Min(z0, z1)), V(Mathf.Max(x0, x1), Mathf.Max(y0, y1), Mathf.Max(z0, z1)), m);
        // what was added to `mb` since `from`, turned `yaw` about the origin and moved to `at` (things built lying at the origin)
        static void Place(MB mb, int from, Vector3 at, float yaw) => Place(mb, from, at, Quaternion.Euler(0, yaw, 0));
        static void Place(MB mb, int from, Vector3 at, Quaternion q) { for (int i = from; i < mb.V.Count; i++) { mb.V[i] = q * mb.V[i] + at; mb.N[i] = q * mb.N[i]; } }
        static GameObject Put(string n, MB m, Vector3 at, Transform g, MapKit.Col c = MapKit.Col.Mesh, float lm = 1f, bool sh = true) => K.Put(n, m, at, g, c, lm, sh);
        // things that will move: not baked, lit by what stands round them (set here)
        static readonly Color Amb = new(0.62f, 0.64f, 0.65f);
        static GameObject Mover(string n, MB m, Vector3 pivot, Transform g, MapKit.Col c = MapKit.Col.Mesh, float a = 1f) => K.Put(n, m, pivot, g, c, 1f, true, false, Amb * a);

        // a picture on a wall: remembered, and looked at once all stands (is anything in front of it, or through it?)
        static readonly List<(string n, Vector3 c, Vector3 d, float w, float h)> pics = new();
        static void Pic(MB mb, Material m, Vector3 c, Vector3 n, float w, float h) { PanelN(mb, m, c, n, w, h); pics.Add((m.name, c + V(0, curY, 0), n.normalized, w, h)); }
        static void CheckPictures()
        {
            Physics.SyncTransforms(); int bad = 0; var sb = new System.Text.StringBuilder();
            foreach (var (n, c, d, w, h) in pics)
            {
                var r = Vector3.Cross(Vector3.up, d); int hid = 0; string by = "";
                for (int i = 0; i < 9; i++) for (int j = 0; j < 9; j++) { var p = c + r * ((i / 8f - 0.5f) * w * 0.96f) + Vector3.up * ((j / 8f - 0.5f) * h * 0.96f); if (Physics.Raycast(p + d * 0.16f, -d, out var hit, 0.156f, ~0, QueryTriggerInteraction.Ignore)) { hid++; by = hit.collider.name; } }
                if (hid > 0) { bad++; sb.Append($"\n   {n} at {c}: {hid} of 81 spots covered by '{by}'"); }
            }
            Debug.Log($"MAP: {pics.Count} pictures on walls looked at, {bad} with something in front of them{sb}");
        }

        // openings between rooms: along x (or z), through the wall from t0 to t1, a..b along it, y0..y1 high
        struct Opn { public bool X, NoLine; public float T0, T1, A, B, Y0, Y1; public Material Fr, Sill; public float Trim; }
        static readonly List<Opn>[] Fl = { new(), new() };
        static List<Opn> Ops = Fl[0];
        static void Storey(int n) { cur = n == 0 ? gG : gU; Ops = Fl[n]; }
        static void Op(bool x, float t0, float t1, float a, float b, float y0, float y1, Material fr, Material sill, float trim = 0.06f, bool noLine = false) => Ops.Add(new Opn { X = x, T0 = t0, T1 = t1, A = a, B = b, Y0 = y0, Y1 = y1, Fr = fr, Sill = sill, Trim = trim, NoLine = noLine });

        // one side of a room, its openings left out: `low` up to `split`, `high` above; a skirting; `band`: a stripe over the split (thin paint), or a hand rail
        static void Side(MB mb, bool alongX, float at, float face, float s0, float s1, float h, float split, Material low, Material high, Material skirt, Material band, bool rail)
        {
            var hs = Ops.Where(o => o.X == alongX && Mathf.Abs((face > 0 ? o.T1 : o.T0) - at) < 0.02f && o.A > s0 - 0.01f && o.B < s1 + 0.01f && o.Y0 < h).ToArray();
            void F(Material m, float a, float b, float y0, float y1) { if (alongX) SideZ(mb, m, at, face, a, b, y0, y1); else SideX(mb, m, at, face, a, b, y0, y1); }
            void P(float a, float b, float y0, float y1) { if (y1 <= y0) return; F(low, a, b, y0, Mathf.Min(split, y1)); F(high, a, b, Mathf.Max(split, y0), y1); }
            var ss = new List<float> { s0, s1 }; foreach (var o in hs) { ss.Add(o.A); ss.Add(o.B); } ss.Sort();
            for (int i = 0; i + 1 < ss.Count; i++)
            {
                float a = ss[i], b = ss[i + 1], mid = (a + b) / 2, y = 0f; if (b - a < 1e-3f) continue;
                foreach (var o in hs.Where(o => o.A < mid && o.B > mid).OrderBy(o => o.Y0)) { P(a, b, y, Mathf.Min(o.Y0, h)); y = Mathf.Max(y, o.Y1); }
                P(a, b, y, h);
            }
            void Bar(Material m, float y0, float y1, float d0, float d1)
            {
                if (m == null) return; float s = s0;
                void B1(float a, float b) { if (b - a < 0.03f) return; float p = at + face * d0, q = at + face * d1; if (alongX) mb.Box(V(a, y0, Mathf.Min(p, q)), V(b, y1, Mathf.Max(p, q)), m); else mb.Box(V(Mathf.Min(p, q), y0, a), V(Mathf.Max(p, q), y1, b), m); }
                foreach (var o in hs.Where(o => o.Y0 < y1 && o.Y1 > y0).OrderBy(o => o.A)) { B1(s, o.A - o.Trim); s = Mathf.Max(s, o.B + o.Trim); }
                B1(s, s1);
            }
            Bar(skirt, 0f, 0.10f, 0f, 0.012f);
            if (band != null && !rail) Bar(band, split, split + 0.09f, 0f, 0.004f);
            if (band != null && rail) { Bar(band, 0.80f, 0.95f, 0.035f, 0.075f); Bar(white, 0.84f, 0.91f, 0f, 0.035f); }
        }
        static void Room(Transform g, string name, float x0, float x1, float z0, float z1, float h, float split, Material low, Material high, Material floor, Material top, Material skirt, Material band, bool rail = false, float lm = 1f, Material far = null)
        {
            cells.Add((name + (cur == gU ? " up" : ""), new Bounds(V((x0 + x1) / 2, curY + h / 2, (z0 + z1) / 2), V(x1 - x0, h, z1 - z0)))); var w = new MB(K);
            Side(w, true, z0, 1f, x0, x1, h, split, low, high, skirt, band, rail); Side(w, true, z1, -1f, x0, x1, h, split, far ?? low, far ?? high, skirt, band, rail);
            Side(w, false, x0, 1f, z0, z1, h, split, low, high, skirt, band, rail); Side(w, false, x1, -1f, z0, z1, h, split, low, high, skirt, band, rail);
            if (top != null) Top(w, top, x0, x1, z0, z1, h, false);
            Put(name, w, V((x0 + x1) / 2, h / 2, (z0 + z1) / 2), g, lm: lm);
            if (floor == null) return; var f = new MB(K); Top(f, floor, x0, x1, z0, z1, 0f); Put(name + " floor", f, V((x0 + x1) / 2, 0, (z0 + z1) / 2), g, lm: lm * 1.15f, sh: false);
        }

        static void Openings()
        {
            Storey(0);
            Op(true, 0f, 0.3f, -5.8f, 5.8f, 0f, 7.2f, frameM, floorT, 0.1f);                      // the glass front
            Op(true, 0f, 0.3f, -17.2f, -14.6f, 0f, 2.6f, frameM, vinyl, 0.1f);                    // the ambulances' door
            Op(true, 0f, 0.3f, -13.0f, -7.4f, 0.95f, 2.45f, frameM, white);                        // emergency's windows
            Op(false, -6.2f, -6f, 3.4f, 5.6f, 0f, 2.4f, frameM, floorT); Op(false, 6f, 6.2f, 1.3f, 2.3f, 0f, 2.15f, white, floorT);
            Op(true, 11.9f, 12.1f, -0.6f, 3.4f, 0f, 2.7f, white, floorT); Op(true, 11.9f, 12.1f, -5.8f, 5.8f, UP, UP + HC, white, vinyl);
            Op(true, 11.9f, 12.1f, -8.9f, -7.0f, 0f, 2.25f, frameM, vinyl); Op(true, 11.9f, 12.1f, 7.3f, 8.4f, 0f, 2.15f, white, vinyl); Op(true, 11.9f, 12.1f, 11.2f, 12.3f, 0f, 2.15f, white, vinyl); Op(true, 11.9f, 12.1f, 16.4f, 17.5f, 0f, 2.15f, white, vinyl);
            Op(true, 7.4f, 7.6f, 10.6f, 13.2f, 0.95f, 2.1f, frameM, white); Op(true, 7.4f, 7.6f, 13.7f, 14.8f, 0f, 2.15f, frameM, vinyl);
            Op(true, 14.9f, 15.1f, -14.4f, -12.5f, 0f, 2.3f, brushed, stain); Op(true, 14.9f, 15.1f, -4.3f, -2.6f, 0f, 2.3f, brushed, stain); Op(true, 14.9f, 15.1f, 1.3f, 2.9f, 0f, 2.2f, white, vinyl); Op(true, 14.9f, 15.1f, 1.3f, 2.9f, UP, UP + 2.2f, white, vinyl);
            Op(true, 14.9f, 15.1f, 4.5f, 6.5f, 0f, 2.3f, brushed, brushed, 0.12f); Op(true, 14.9f, 15.1f, 4.5f, 6.5f, UP, UP + 2.3f, brushed, brushed, 0.12f); Op(true, 14.9f, 15.1f, 11.4f, 13.4f, 0f, 2.3f, white, vinyl);
            Op(false, -7.2f, -7f, 19.2f, 20.8f, 0f, 2.3f, brushed, stain);
            foreach (var (a, b) in new[] { (-20f, X0), (X1, 20f) }) Op(false, a, b, 12.8f, 14.2f, 0.95f, 2.2f, frameM, white);
            Storey(1);
            Op(true, 11.9f, 12.1f, -5.8f, 5.8f, 0f, HC, white, vinyl, noLine: true); Op(true, 14.9f, 15.1f, 1.3f, 2.9f, 0f, 2.2f, white, vinyl, noLine: true); Op(true, 14.9f, 15.1f, 4.5f, 6.5f, 0f, 2.3f, brushed, brushed, 0.12f, true);
            foreach (var a in new[] { -18.9f, -15.65f, -12.4f, -9.15f }) Op(true, 0f, 0.3f, a, a + 2.3f, 0.75f, 2.5f, frameM, white);
            foreach (var (a, b) in new[] { (7.0f, 9.4f), (10.0f, 12.4f), (14.0f, 16.3f), (16.9f, 19.2f) }) Op(true, 0f, 0.3f, a, b, 0.75f, 2.5f, frameM, white);
            Op(true, 11.9f, 12.1f, -14.0f, -12.0f, 0f, 2.3f, white, vinyl); Op(true, 11.9f, 12.1f, 8.4f, 9.6f, 0f, 2.15f, white, vinyl); Op(true, 11.9f, 12.1f, 14.4f, 15.35f, 0f, 2.1f, frameM, vinyl); Op(true, 11.9f, 12.1f, 17.7f, 18.65f, 0f, 2.1f, frameM, vinyl);
            Op(false, 13.2f, 13.4f, 3.0f, 4.1f, 0f, 2.15f, oak, vinyl);
            Op(true, 14.9f, 15.1f, -11.8f, -9.7f, 0f, 2.3f, brushed, vinyl); Op(true, 14.9f, 15.1f, -18.4f, -14.2f, 0.9f, 2.25f, frameM, white); Op(true, 14.9f, 15.1f, -5.0f, -3.2f, 0f, 2.3f, white, vinyl); Op(true, 14.9f, 15.1f, 10.4f, 13.2f, 0f, 2.4f, white, vinyl);
            Op(false, -8.2f, -8f, 22.4f, 24.0f, 0f, 2.3f, brushed, vinyl);
            Op(true, 26.7f, 27f, 8.2f, 12.6f, 0.75f, 2.5f, frameM, white); Op(true, 26.7f, 27f, 13.6f, 18.0f, 0.75f, 2.5f, frameM, white); Op(true, 26.7f, 27f, -6.6f, -1.0f, 0.95f, 2.45f, frameM, white);
            foreach (var (a, b) in new[] { (-20f, X0), (X1, 20f) }) Op(false, a, b, 12.8f, 14.2f, 0.95f, 2.2f, frameM, white);
        }

        static void GroundRooms()
        {
            var g = Group("Building");
            Room(g, "Lobby", -6f, 6f, Z0, 11.9f, HT, HT, wall, wall, floorT, null, white, null, far: null);
            Room(g, "Emergency", X0, -6.2f, Z0, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, tealL);
            Room(g, "WC", 6.2f, 10f, Z0, 6f, H, 2.1f, tile, wall, hexa, ceil, null, null);
            Room(g, "Pharmacy", 6.2f, 10f, 6.2f, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, null);
            Room(g, "MRI", 10.2f, X1, Z0, 7.4f, H, 1.15f, wall, wall, vinylB, ceil, white, tealL);
            Room(g, "Control", 10.2f, 15f, 7.6f, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, null);
            Room(g, "Supplies", 15.2f, X1, 7.6f, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, null);
            Room(g, "Corridor", X0, X1, C0, C1, HC, 1.15f, wall, wall, floorT, ceil, white, tealL, true);
            Room(g, "Mortuary", X0, -7.2f, 15.1f, Z1, H, 2.1f, tile, wall, hexa, ceil, null, null);
            Room(g, "Crematory", -7f, 0.3f, 15.1f, Z1, H, 2.1f, tile, wall, hexa, wall, null, null);
            Room(g, "Back stair", 0.5f, 3.9f, 15.1f, 22.5f, HT, HT, wall, wall, vinyl, wall, white, null);
            Room(g, "Lift shaft", 4.1f, 6.9f, 15.1f, 17.7f, HT + 0.4f, HT + 0.4f, steel, steel, null, steel, null, null, lm: 0.4f);
            Room(g, "Laundry", 7.1f, X1, 15.1f, Z1, H, 1.5f, tile, wall, vinyl, wall, white, null);
            // the lobby's ceiling round its skylight, the well up to the frosted glass
            var c = new MB(K); const float a = -3.0f, b = 3.0f, p = 2.6f, q = 8.6f, up = 8.15f;
            Top(c, wall, -6f, a, Z0, 11.9f, HT, false); Top(c, wall, b, 6f, Z0, 11.9f, HT, false); Top(c, wall, a, b, Z0, p, HT, false); Top(c, wall, a, b, q, 11.9f, HT, false);
            SideX(c, white, a, 1f, p, q, HT, up); SideX(c, white, b, -1f, p, q, HT, up); SideZ(c, white, p, 1f, a, b, HT, up); SideZ(c, white, q, -1f, a, b, HT, up); Put("Lobby ceiling", c, V(0, HT, 5.6f), g);
            var sk = new MB(K); var sg = K.Glow("mo_skyglass", new Color(0.62f, 0.58f, 0.66f), new Color(0.52f, 0.48f, 0.60f) * 0.75f); Top(sk, sg, a, b, p, q, up, false); Put("Skylight", sk, V(0, up, 5.6f), g, lm: 0.4f, sh: false);
            var sf = new MB(K); for (int i = 1; i < 4; i++) { float u = Mathf.Lerp(a, b, i / 4f), v = Mathf.Lerp(p, q, i / 4f); Bx(sf, white, u - 0.03f, up - 0.12f, p, u + 0.03f, up - 0.002f, q); Bx(sf, white, a, up - 0.09f, v - 0.03f, b, up - 0.002f, v + 0.03f); } Put("Skylight bars", sf, V(0, up, 5.6f), g, lm: 0.5f);
            Frames(g);
        }
        static void UpperRooms()
        {
            var g = Group("Building");
            Room(g, "Ward", X0, -6.2f, Z0, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, tealL);
            Room(g, "Laboratory", 6.2f, 13.2f, Z0, 11.9f, H, 1.15f, wall, wall, vinyl, ceil, white, null);
            Room(g, "Director", 13.4f, X1, Z0, 8f, H, 1.15f, wallWarm, wallWarm, carpet, wall, oak, null);
            Room(g, "Cell A", 13.4f, 16.4f, 8.2f, 11.9f, H, 2.4f, pad, wall, pad, wall, null, null); Room(g, "Cell B", 16.6f, X1, 8.2f, 11.9f, H, 2.4f, pad, wall, pad, wall, null, null);
            Room(g, "Corridor", X0, X1, C0, C1, HC, 1.15f, wall, wall, vinyl, ceil, white, tealL, true);
            Room(g, "Theatre", X0, -8.2f, 15.1f, Z1, H, 2.1f, tile, wall, vinylB, ceil, white, null);
            Room(g, "Intensive care", -8f, 0.3f, 15.1f, Z1, H, 1.15f, wall, wall, vinyl, ceil, white, tealL);
            Room(g, "Canteen", 7.1f, X1, 15.1f, Z1, H, 1.15f, wall, wall, floorT, ceil, white, null);
            Frames(g);
        }

        // the openings' linings, frames and thresholds
        static void Frames(Transform g)
        {
            // (176) the operating room's own are a thing of their own: they go dark with its lights (they stood white in the dark round its shut doors)
            var j1 = new MB(K); var jT = new MB(K);
            foreach (var o in Ops)
            {
                if (o.NoLine) continue; var j2 = cur == gU && (o.X ? o.T0 > 14.8f && o.T0 < 15.2f && o.A > -20f && o.B < -8.1f : o.T0 > -8.3f && o.T1 < -7.9f && o.A > 15f) ? jT : j1;
                void B2(float t0, float t1, float s0, float s1, float y0, float y1, Material m) { if (o.X) j2.Box(V(s0, y0, t0), V(s1, y1, t1), m); else j2.Box(V(t0, y0, s0), V(t1, y1, s1), m); }
                if (o.X) { SideX(j2, o.Fr, o.A, 1f, o.T0, o.T1, o.Y0, o.Y1); SideX(j2, o.Fr, o.B, -1f, o.T0, o.T1, o.Y0, o.Y1); Top(j2, o.Fr, o.A, o.B, o.T0, o.T1, o.Y1, false); Top(j2, o.Sill, o.A, o.B, o.T0, o.T1, o.Y0); }
                else { SideZ(j2, o.Fr, o.A, 1f, o.T0, o.T1, o.Y0, o.Y1); SideZ(j2, o.Fr, o.B, -1f, o.T0, o.T1, o.Y0, o.Y1); Top(j2, o.Fr, o.T0, o.T1, o.A, o.B, o.Y1, false); Top(j2, o.Sill, o.T0, o.T1, o.A, o.B, o.Y0); }
                bool door = o.Y0 < 0.01f || Mathf.Abs(o.Y0 - UP) < 0.01f; float yb = door ? o.Y0 : o.Y0 - o.Trim;
                foreach (var (t0, t1) in new[] { (o.T0 - 0.02f, o.T0), (o.T1, o.T1 + 0.02f) })
                {
                    B2(t0, t1, o.A - o.Trim, o.A, yb, o.Y1 + o.Trim, o.Fr); B2(t0, t1, o.B, o.B + o.Trim, yb, o.Y1 + o.Trim, o.Fr);
                    B2(t0, t1, o.A, o.B, o.Y1, o.Y1 + o.Trim, o.Fr); if (!door) B2(t0, t1, o.A, o.B, o.Y0 - o.Trim, o.Y0, o.Fr);
                }
            }
            Put("Frames", j1, V(0, 1.2f, 12f), g, lm: 0.7f); if (cur == gU) Put("Frames theatre", jT, V(-13f, 1.2f, 18f), g, lm: 0.7f);
            Doors(g);
        }

        static int blockers; static MB panes, mullions, fixedPanes;
        // windows: the game's own glass ("Window glass", a blocker behind each pane), mullions between the panes (world heights)
        static void Panes(bool x, float t, float s0, float s1, float y0, float y1, int n, bool breaks = true, bool ends = true)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Lerp(s0, s1, i / (float)n) + 0.025f, b0 = Mathf.Lerp(s0, s1, (i + 1) / (float)n) - 0.025f; Vector3 Q(float s, float y) => x ? V(s, y, t) : V(t, y, s);
                (breaks ? panes : fixedPanes).Quad(breaks ? glass : glassFix, Q(a0, y0), Q(a0, y1), Q(b0, y1), Q(b0, y0), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                if (breaks) Blocker($"Glass blocker {blockers++}", x ? V(a0, y0, t - 0.04f) : V(t - 0.04f, y0, a0), x ? V(b0, y1, t + 0.04f) : V(t + 0.04f, y1, b0), K.Root);
                else fixedPanes.Quad(glassFix, Q(b0, y0), Q(b0, y1), Q(a0, y1), Q(a0, y0), V2(1, 0), V2(1, 1), V2(0, 1), V2(0, 0));
            }
            for (int i = ends ? 0 : 1; i <= (ends ? n : n - 1); i++) { float s = Mathf.Lerp(s0, s1, i / (float)n), e0 = Mathf.Max(s0, s - 0.025f), e1 = Mathf.Min(s1, s + 0.025f); if (x) mullions.Box(V(e0, y0, t - 0.04f), V(e1, y1, t + 0.04f), frameM); else mullions.Box(V(t - 0.04f, y0, e0), V(t + 0.04f, y1, e1), frameM); }
        }
        static void Glass()
        {
            // the front: eight bays, three rows; the two middle ones below are the doors, standing open
            const float T = 0.15f; float w = 11.6f / 8;
            foreach (var y in new[] { 2.56f, 4.84f }) Bx(mullions, frameM, -5.8f, y, T - 0.07f, 5.8f, y + 0.14f, T + 0.07f); Bx(mullions, frameM, -5.8f, 0f, T - 0.05f, -w, 0.06f, T + 0.05f); Bx(mullions, frameM, w, 0f, T - 0.05f, 5.8f, 0.06f, T + 0.05f);
            Panes(true, T, -5.8f, -w, 0.06f, 2.56f, 3); Panes(true, T, w, 5.8f, 0.06f, 2.56f, 3); Panes(true, T, -5.8f, 5.8f, 2.70f, 4.84f, 8, false); Panes(true, T, -5.8f, 5.8f, 4.98f, 7.2f, 8, false);
            foreach (var s in new[] { -1f, 1f }) { float a = s * (w + 0.02f), b = s * (2 * w - 0.05f); fixedPanes.Quad(glassFix, V(a, 0.05f, T + 0.09f), V(a, 2.5f, T + 0.09f), V(b, 2.5f, T + 0.09f), V(b, 0.05f, T + 0.09f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); foreach (var x in new[] { a, b }) Bx(mullions, frameM, x - 0.02f, 0.01f, T + 0.07f, x + 0.02f, 2.52f, T + 0.11f); }
            Panes(true, T, -13.0f, -7.4f, 0.95f, 2.45f, 4); Panes(true, 7.5f, 10.6f, 13.2f, 0.95f, 2.1f, 2);
            foreach (var y in new[] { 0f, UP }) foreach (var x in new[] { -19.85f, 19.85f }) Panes(false, x, 12.8f, 14.2f, y + 0.95f, y + 2.2f, 1);
            foreach (var a in new[] { -18.9f, -15.65f, -12.4f, -9.15f }) Panes(true, T, a, a + 2.3f, UP + 0.75f, UP + 2.5f, 2); foreach (var (a, b) in new[] { (7.0f, 9.4f), (10.0f, 12.4f), (14.0f, 16.3f), (16.9f, 19.2f) }) Panes(true, T, a, b, UP + 0.75f, UP + 2.5f, 2);
            Panes(true, 15f, -18.4f, -14.2f, UP + 0.9f, UP + 2.25f, 3); foreach (var (a, b, n) in new[] { (8.2f, 12.6f, 3), (13.6f, 18.0f, 3) }) Panes(true, 26.85f, a, b, UP + 0.75f, UP + 2.5f, n); Panes(true, 26.85f, -6.6f, -1.0f, UP + 0.95f, UP + 2.45f, 4);
            K.Put("Window glass", panes, V(0, 2.4f, 6f), K.Root, MapKit.Col.None, 1f, shadows: false, baked: false); K.Put("Fixed glass", fixedPanes, V(0, 4.6f, 0.15f), K.Root, MapKit.Col.Mesh, 1f, shadows: false, baked: false); K.Put("Mullions", mullions, V(0, 2.4f, 6f), K.Root, MapKit.Col.Mesh, 0.5f);
        }

        // (176) door leaves, each a thing of its own ("Door leaf N", its origin its hinge, "Door open N" the way it stands open): the map is baked with them
        // shut, the game side swings them (FlowCore.Hospital.Doors.cs)
        static int leaves;
        static void Doors(Transform g)
        {
            // a leaf hinged at h; `shut` / `open`: which way it lies from its hinge (0 = along +z, 90 = along +x), w wide, y high; kind 0 a plain door with a slot of glass, 1 a swing door with
            // a kick plate and a big pane, 2 a cell's
            void Leaf(Vector3 h, float shut, float open, float w, float y, Material m, int kind)
            {
                var d = new MB(K); d.Box(V(-0.022f, 0.012f, 0f), V(0.022f, y, w), m);
                foreach (var s in new[] { -1f, 1f })
                {
                    float x0 = s * 0.022f, x1 = s * 0.026f, a = kind == 1 ? w * 0.22f : w - 0.30f, b = kind == 1 ? w * 0.78f : w - 0.17f, y0 = kind == 2 ? 1.45f : kind == 1 ? 1.15f : 1.0f, y1 = kind == 2 ? 1.7f : 1.95f;
                    Bx(d, frameM, x0, y0 - 0.02f, a - 0.02f, x1, y1 + 0.02f, b + 0.02f); Bx(d, cabGlass, x1, y0, a, s * 0.028f, y1, b);
                    if (kind != 0) Bx(d, brushed, x0, 0.02f, 0.03f, x1, 0.36f, w - 0.03f); if (kind == 1) Bx(d, brushed, x1, 0.98f, w - 0.14f, s * 0.030f, 1.10f, w - 0.04f);
                    if (kind == 0) d.Tube(chrome, new[] { V(x0, 1.02f, w - 0.07f), V(s * 0.075f, 1.02f, w - 0.07f), V(s * 0.075f, 1.02f, w - 0.19f) }, 0.010f, 7); if (kind == 2) { Bx(d, chrome, x0, 0.98f, w - 0.13f, s * 0.05f, 1.1f, w - 0.05f); Bx(d, brushed, x0, 0.6f, w * 0.25f, s * 0.03f, 0.72f, w * 0.75f); }
                }
                Place(d, 0, h, shut);
                var go = Put($"Door leaf {leaves}", d, h, g, MapKit.Col.None, 0.8f); var dir = Quaternion.Euler(0, shut, 0) * Vector3.forward;
                var bc = go.AddComponent<BoxCollider>(); bc.center = dir * (w / 2) + V(0, y / 2 + 0.006f, 0); bc.size = V(Mathf.Abs(dir.x) > 0.5f ? w : 0.044f, y - 0.012f, Mathf.Abs(dir.z) > 0.5f ? w : 0.044f);
                var o = new GameObject($"Door open {leaves}").transform; o.SetParent(g, false); o.localPosition = h; o.localRotation = Quaternion.Euler(0, Mathf.DeltaAngle(shut, open), 0); leaves++;
                // (what it would swing into)
                Physics.SyncTransforms(); var wh = g.TransformPoint(h); var q = Quaternion.Euler(0, open, 0); var od = q * Vector3.forward;
                foreach (var c in Physics.OverlapBox(wh + od * (w * 0.55f) + V(0, y / 2 + 0.03f, 0), V(0.03f, y / 2 - 0.04f, w * 0.43f), q)) if (cur == gG && !c.name.StartsWith("Door leaf")) Debug.Log($"MAP: door leaf {leaves - 1} at {wh} stands open in {c.name}");
            }
            // two leaves in an opening a..b (along x, the wall z0..z1 thick; or along z), swinging towards `to` (+1 / -1)
            void Two(bool x, float a, float b, float t0, float t1, float to, Material m, float y)
            {
                float w = (b - a - 0.06f) / 2 - 0.005f, t = to > 0 ? t1 - 0.03f : t0 + 0.03f;
                if (x) { float o = to > 0 ? 0f : 180f; Leaf(V(a + 0.03f, 0, t), 90f, o - to * 3f, w, y, m, 1); Leaf(V(b - 0.03f, 0, t), 270f, o + to * 3f, w, y, m, 1); }
                else { float o = to > 0 ? 90f : 270f; Leaf(V(t, 0, a + 0.03f), 0f, o + to * 3f, w, y, m, 1); Leaf(V(t, 0, b - 0.03f), 180f, o - to * 3f, w, y, m, 1); }
            }
            if (cur == gG)
            {
                Two(true, -8.9f, -7.0f, 11.9f, 12.1f, -1f, white, 2.235f); Two(true, -14.4f, -12.5f, 14.9f, 15.1f, 1f, brushed, 2.285f); Two(true, -4.3f, -2.6f, 14.9f, 15.1f, 1f, brushed, 2.285f); Two(true, 11.4f, 13.4f, 14.9f, 15.1f, 1f, white, 2.285f);
                Two(false, 19.2f, 20.8f, -7.2f, -7.0f, 1f, brushed, 2.285f);
                Leaf(V(6.17f, 0, 2.27f), 180f, 97f, 0.955f, 2.135f, oak, 0); Leaf(V(7.33f, 0, 11.93f), 90f, 183f, 1.055f, 2.135f, oak, 0); Leaf(V(11.23f, 0, 11.93f), 90f, 183f, 1.055f, 2.135f, oak, 0); Leaf(V(17.47f, 0, 11.93f), 270f, 177f, 1.055f, 2.135f, oak, 0); Leaf(V(14.77f, 0, 7.43f), 270f, 178f, 1.055f, 2.135f, white, 1);
                // the emergency's sliding leaves, open
                var s = new MB(K); foreach (var (a, b) in new[] { (-18.45f, -17.22f), (-14.58f, -13.35f) }) { foreach (var x in new[] { a, b - 0.06f }) Bx(s, frameM, x, 0.01f, 0.32f, x + 0.06f, 2.55f, 0.37f); foreach (var y in new[] { 0.01f, 2.47f }) Bx(s, frameM, a, y, 0.32f, b, y + 0.08f, 0.37f); s.Quad(glassFix, V(a, 0.05f, 0.345f), V(a, 2.5f, 0.345f), V(b, 2.5f, 0.345f), V(b, 0.05f, 0.345f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); } Bx(s, frameM, -18.5f, 2.62f, 0.3f, -13.3f, 2.8f, 0.42f); Put("Emergency doors", s, V(-15.9f, 1.3f, 0.35f), g, lm: 0.5f);
            }
            else
            {
                Two(true, -14.0f, -12.0f, 11.9f, 12.1f, -1f, white, 2.285f); Two(true, -11.8f, -9.7f, 14.9f, 15.1f, 1f, brushed, 2.285f); Two(true, -5.0f, -3.2f, 14.9f, 15.1f, 1f, white, 2.285f); Two(false, 22.4f, 24.0f, -8.2f, -8.0f, 1f, brushed, 2.285f);
                Leaf(V(8.43f, 0, 11.93f), 90f, 183f, 1.155f, 2.135f, white, 1); Leaf(V(14.43f, 0, 11.93f), 90f, 183f, 0.905f, 2.085f, enamel, 2); Leaf(V(18.62f, 0, 12.07f), 270f, 5f, 0.905f, 2.085f, enamel, 2); Leaf(V(13.37f, 0, 4.07f), 180f, 88f, 1.055f, 2.135f, oak, 0);
            }
        }
        // ------------------------------------------------------------------ stairs, railings
        // a flight along z: its foot at z0 going dz (+1 / -1), n steps up from y0, x0..x1; solid = closed down to the floor, else a slab with a sloping underside
        const float Rise = UP / 25f;
        static void Flight(MB m, float x0, float x1, float z0, float dz, int n, float y0, bool solid, Material side)
        {
            const float go = 0.3f, th = 0.24f;
            for (int i = 0; i < n; i++)
            {
                float a = z0 + dz * go * i, b = a + dz * go, y = y0 + Rise * (i + 1), lo = Mathf.Min(a, b), hi = Mathf.Max(a, b), ya = solid ? 0f : Mathf.Max(y0 > 0.01f ? -9f : 0f, y - Rise - th), yb = solid ? 0f : Mathf.Max(y0 > 0.01f ? -9f : 0f, y - th);
                Top(m, floorT, x0, x1, lo, hi, y); SideZ(m, white, a, -dz, x0, x1, y - Rise, y); Bx(m, frameM, x0 + 0.02f, y - 0.004f, a + dz * 0.012f, x1 - 0.02f, y + 0.0025f, a + dz * 0.052f);
                foreach (var (x, s) in new[] { (x0, -1f), (x1, 1f) }) { float t = K.TileOf(side); Face(m, side, V(s, 0, 0), V(x, ya, a), V(x, y, a), V(x, y, b), V(x, yb, b), V2(a / t, ya / t), V2(a / t, y / t), V2(b / t, y / t), V2(b / t, yb / t)); }
            }
            if (!solid) { float zE = z0 + dz * go * n, yE = y0 + Rise * n; Face(m, side, Vector3.down, V(x0, y0 - th, z0), V(x1, y0 - th, z0), V(x1, yE - th, zE), V(x0, yE - th, zE), V2(0, 0), V2(1, 0), V2(1, 3), V2(0, 3)); }
        }
        // a glass balustrade from a to b (its foot line, may slope): posts, a steel hand rail; the panes stop bodies
        static void Balustrade(MB m, MB gl, Vector3 a, Vector3 b, float h = 1.05f)
        {
            float len = V(b.x - a.x, 0, b.z - a.z).magnitude; int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.25f)); var u = Vector3.up;
            for (int i = 0; i <= n; i++) { var p = Vector3.Lerp(a, b, i / (float)n); m.Box(p + V(-0.02f, -0.02f, -0.02f), p + V(0.02f, h, 0.02f), brushed); }
            m.Tube(brushed, new[] { a + u * h, b + u * h }, 0.026f, 12); m.Tube(brushed, new[] { a + u * 0.08f, b + u * 0.08f }, 0.014f, 8);
            for (int i = 0; i < n; i++) { var p = Vector3.Lerp(a, b, (i + 0.03f) / n); var q = Vector3.Lerp(a, b, (i + 0.97f) / n); gl.Quad(glassFix, p + u * 0.1f, p + u * (h - 0.05f), q + u * (h - 0.05f), q + u * 0.1f, V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); gl.Quad(glassFix, q + u * 0.1f, q + u * (h - 0.05f), p + u * (h - 0.05f), p + u * 0.1f, V2(1, 0), V2(1, 1), V2(0, 1), V2(0, 0)); }
        }
        static void BackStair()
        {
            var g = Group("Back stair things"); var m = new MB(K); var gl = new MB(K); float yM = Rise * 12;
            Flight(m, 0.5f, 2.1f, 17.0f, 1f, 12, 0f, false, wall); Flight(m, 2.3f, 3.9f, 20.6f, -1f, 13, yM, false, wall);
            Bx(m, wall, 2.1f, 0f, 17.0f, 2.3f, UP + 1.05f, 20.6f); Bx(m, oak, 2.07f, UP + 1.05f, 16.97f, 2.33f, UP + 1.1f, 20.63f);
            m.Box(V(0.5f, yM - 0.24f, 20.6f), V(3.9f, yM, 22.5f), wall, wall, floorT, wall, wall, wall); m.Box(V(0.5f, UP - 0.24f, 15.1f), V(3.9f, UP, 16.7f), wall, wall, vinyl, wall, wall, wall);
            Balustrade(m, gl, V(0.55f, UP, 16.67f), V(2.1f, UP, 16.67f));
            foreach (var (x, z0, z1, y0, y1) in new[] { (0.56f, 17.0f, 20.6f, 0f, yM), (3.84f, 20.6f, 16.7f, yM, UP) }) { m.Tube(brushed, new[] { V(x, y0 + 0.95f, z0), V(x, y1 + 0.95f, z1) }, 0.02f, 10); }
            Pic(m, poQuiet, V(1.0f, yM + 1.55f, 22.492f), Vector3.back, 0.6f, 0.85f); Put("Back stair flights", m, V(2.2f, 2.2f, 19f), g); Led(g, 2.2f, 18.8f, HT, 0.6f, 1.2f, 'R', 1.0f, 8f); Led(g, 2.2f, 15.8f, UP - 0.24f, 0.6f, 0.6f, 'B', 0.7f, 5f); Led(g, 2.2f, 21.6f, yM - 0.24f, 0.6f, 0.6f, 'N'); K.Lamp("Light", LightType.Point, V(2.2f, 3.6f, 21.6f), Quaternion.identity, Day, 0.6f, 5f, realtime: false, parent: g); K.Put("Back stair glass", gl, V(1.3f, UP + 0.5f, 16.67f), g, MapKit.Col.Mesh, 1f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the lift: a car of its own (it will move), doors on both floors
        static void Lift()
        {
            var g = Group("Lift things"); const float a = 4.3f, b = 6.7f, p = 15.16f, q = 17.4f, h = 2.45f; var c = new MB(K);
            Top(c, vinylB, a, b, p, q, 0.01f); Top(c, white, a, b, p, q, h, false); Top(c, steelDark, a, b, p, q, h + 0.12f); Top(c, steelDark, a, b, p, q, -0.10f, false);
            SideX(c, brushed, a, 1f, p, q, 0.01f, h); SideX(c, brushed, b, -1f, p, q, 0.01f, h); SideZ(c, tealL, q, -1f, a, b, 0.01f, 0.95f); SideZ(c, mirror, q, -1f, a, b, 0.95f, h); SideX(c, steelDark, a - 0.05f, -1f, p, q, -0.1f, h + 0.12f); SideX(c, steelDark, b + 0.05f, 1f, p, q, -0.1f, h + 0.12f); SideZ(c, steelDark, q + 0.05f, 1f, a - 0.05f, b + 0.05f, -0.1f, h + 0.12f);
            foreach (var x in new[] { a, b }) c.Box(V(x - (x == a ? 0.05f : 0f), -0.1f, p - 0.01f), V(x + (x == a ? 0f : 0.05f), h + 0.12f, p), steelDark);
            c.Tube(chrome, new[] { V(a + 0.06f, 0.92f, q - 0.06f), V(b - 0.06f, 0.92f, q - 0.06f) }, 0.018f, 8);
            for (int i = 0; i < 2; i++) Bx(c, led, a + 0.35f + i * 1.0f, h - 0.012f, p + 0.4f, a + 1.05f + i * 1.0f, h - 0.004f, q - 0.4f);
            Mover("Lift car", c, V(5.5f, 0f, 16.28f), g, MapKit.Col.Mesh, 1.2f);
            foreach (int f in new[] { 0, 1 }) for (int k = 0; k < 2; k++)
            {
                // the ground floor's stand open (slid into the wall), the upper one's shut
                float w = 1.02f, shut = k == 0 ? 4.49f : 5.5f, x = f == 0 ? shut + (k == 0 ? -0.93f : 0.93f) : shut, y = f * UP; var d = new MB(K); d.Box(V(x, y + 0.01f, 15.105f), V(x + w, y + 2.32f, 15.135f), brushed); d.Box(V(k == 0 ? x + w - 0.02f : x, y + 0.01f, 15.10f), V(k == 0 ? x + w : x + 0.02f, y + 2.32f, 15.14f), rubber); Mover($"Lift door {f} {(k == 0 ? "L" : "R")}", d, V(x + w / 2, y, 15.12f), g);
            }
            var m = new MB(K); foreach (var y in new[] { 0f, UP }) { Bx(m, black, 5.2f, y + 2.46f, 14.875f, 5.8f, y + 2.7f, 14.9f); } foreach (var x in new[] { 4.16f, 6.84f }) m.Tube(steelDark, new[] { V(x, 0, 16.3f), V(x, HT + 0.3f, 16.3f) }, 0.03f, 8);
            Top(m, steelDark, 4.1f, 6.9f, 15.1f, 17.7f, -0.132f); SideZ(m, steelDark, 15.1f, 1f, 4.1f, 6.9f, -0.14f, 0f); SideZ(m, steelDark, 17.7f, -1f, 4.1f, 6.9f, -0.14f, 0f); SideX(m, steelDark, 4.1f, 1f, 15.1f, 17.7f, -0.14f, 0f); SideX(m, steelDark, 6.9f, -1f, 15.1f, 17.7f, -0.14f, 0f);      // (its pit)
            Put("Lift fittings", m, V(5.5f, 2f, 15f), g, lm: 0.6f);
        }
    }
}