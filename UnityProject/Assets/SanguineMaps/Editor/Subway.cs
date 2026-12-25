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
    /// (153) The subway map ("Mind the Gap", station Marrow St, Calder City Transit: all made up), late at night. Stage 1: the place and its light; what
    /// will hurt people there is already an object of its own, named for the game side (third rails, escalator steps, the parked train's glass and doors).
    /// Everything runs along z; +z = north. Platform top y 0, track beds y -1.15, rails' tops -0.98.
    ///   the platform  x -4.2..4.2, z -26..26, a track on either side (their middles at x +-5.63), steel columns at x +-3.35 every 5.2 m, jack arches
    ///                 over it; steps down to the track at its north-west and south-east corners; the stair (x -1.73..-0.1) and escalator (x 0..1.73) up
    ///                 to the ticket hall climb south from z -6.5 to z -14;
    ///   the east track holds a parked train, two cars (z -6.2..9.3 and 9.7..25.2), its doors open, one can walk through it; the west one is clear;
    ///   the ticket hall  y 4.5, x -7.9..7.9, z -26..-4.4, over the platform's south end: turnstiles (z -18), booth, machines, a gated stair to the street;
    ///   the tunnels   z +-26..+-62 on both tracks; a crew room between the northern two (z 26.3..35.7) and a cross passage (z 45..47.5).
    /// Player starts on the platform at (0, 0, -3.6) facing +z.
    /// bench: -executeMethod SanguineMaps.Subway.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static partial class Subway
    {
        static MapKit K;
        static System.Random rng;
        const float E = 4.2f, WX = 7.9f, IN = 3.9f, TB = -1.15f, TOP = -0.98f, BEAM = 3.5f, SPR = 3.82f, CE = 4.1f, MF = 4.5f, MC = 7.3f, TX = 5.63f, TC = 3.2f;
        const float Z0 = -26f, Z1 = 26f, TE = 62f, MN = -4.4f;
        const float SX = 1.85f, SZ0 = -14f, SZ1 = -6.5f, HZ = -5.7f;             // the stairs' block, their top and foot, the hole's north end
        const float XP0 = 45f, XP1 = 47.5f;                                      // the cross passage
        static float LightCurve => MapKit.Env("BENCH_CURVE", 0.76f); static float LightScale => MapKit.Env("BENCH_SCALE", 1.0f);                      // the baked light as drawn (walls and CARLs alike; see MapBake.Convert)
        static readonly Color Amb = new(0.075f, 0.08f, 0.078f), Fluor = new(0.88f, 1f, 0.95f), Amber = new(1f, 0.58f, 0.22f), Warm = new(1f, 0.86f, 0.66f), Cold = new(0.88f, 0.95f, 1f);

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots =
        {
            new(-2.4f, 0f, 1.6f), new(2.5f, 0f, 5.4f), new(-3.75f, 0f, 9.2f), new(-5.63f, TB, -2.0f), new(5.6f, 0f, 1.6f), new(5.6f, 0f, 14.6f),
            new(0.6f, 0f, 20.2f), new(0.9f, MF, -20.6f), new(-1.2f, 0f, 30.5f), new(-2.6f, 0f, -20f),
        };

        static Material beamGreen, conc, concDark, concWet, plat, tact, tile, tileMezz, mosGreen, mosRust, mosCream, terr, terrDark, vault, plaster, plasterGreen, girder, column, steel, steelDark, rust, rustDark, railTop,
            wood, tie, cable, cableRed, pipe, ribs, brushed, stain, panel, panelTan, seatO, seatY, rubber, black, white, yellow, redP, green, treads, comb, tube, tubeDead, housing, bulb, bulbCage, lensRed, lensGreen, lensBlue,
            lensWhite, glass, trainGlass, name, initial, hangD, hangU, hangE, colSign, exit, third, tracks, noclear, escal, gap, ledNext, ledFront, ledCar, bullet, number, map, adstrip, ticket, ticketScreen, booth, notice,
            grafA, grafB, grafC, tagR, tagB, tagW, vendA, vendB, voltage, screen, hazard, grime, soot, oldBlood, shutter, mattress, newsRed, darkness, night, ledArrive, ledExpress, headlamp;
        static Material[] ads;

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();
        static float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        static Transform Group(string n, Transform parent = null) { var g = new GameObject(n).transform; g.SetParent(parent != null ? parent : K.Root, false); return g; }

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Subway", "Slaughterhouse", "GasStation") { SoftBakes = true };
                Factory.K = K;                                             // (the shape helpers shared with the factory ask it for the textures' scale)
                rng = new System.Random(315);
                flickers = 0;
                MapTexSubway.Make(K);
                K.Root = new GameObject("Subway").transform;
                Materials();
                RoomMaterials();
                Platform();
                TrackBeds();
                StationWalls();
                Ceiling();
                Columns();
                Stairs();
                Mezzanine();
                TicketHall();
                Tunnels();
                CrewRoom();
                CrossPassage();
                Train();
                Hazards();
                PlatformThings();
                Grime();
                Lights();
                var sky = K.SkyMat();
                foreach (var n in new[] { "_Zenith", "_Horizon", "_Ground" }) sky.SetColor(n, new Color(0.004f, 0.004f, 0.005f));
                sky.SetFloat("_Moon", 0f); sky.SetFloat("_Stars", 0f); sky.SetFloat("_Clouds", 0f);
                Atmosphere(sky);
                Dome(sky, 250f);
                MapBake.LightProbeGrid(K, ProbeBoxes(), new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f)));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Subway.unity");
                Debug.Log($"MAP: subway laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 11f, 2048, 512, 4);
                    var probes = MapBake.SaveLightProbes(K, new Bounds(V(0, 5.9f, -15f), V(15.8f, 2.8f, 21.6f)), 0.8f, 0.35f, new Color(0.006f, 0.006f, 0.006f), LightCurve, LightScale);
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K, 0.5f);
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_subway.bundle", prefab, sky, probes);
                    Atmosphere(sky);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_subway.thumb", V(-2.2f, 1.9f, -4.6f), V(2.2f, 1.35f, 10f));
                }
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

        static (Vector3, Vector3, Vector3)[] ProbeBoxes()
        {
            var l = new List<(Vector3, Vector3, Vector3)>
            {
                (V(-3.95f, 0.25f, -25.7f), V(3.95f, 2.75f, 25.7f), V(1.128f, 1.25f, 1.07f)),
                (V(4.5f, 0.2f, -6f), V(6.75f, 1.7f, 25f), V(0.5625f, 0.75f, 0.8f)),                              // in the train
                (V(-7.76f, MF + 0.25f, -25.85f), V(7.76f, MF + 2.45f, -4.55f), V(1.1085f, 1.1f, 1.065f)),              // the ticket hall
                (V(-3.3f, 0.25f, 26.7f), V(3.3f, 2.45f, 35.4f), V(1.1f, 1.1f, 1.087f)),                          // the crew room
                (V(-3.6f, TB + 0.25f, XP0 + 0.3f), V(3.6f, TB + 2.25f, XP1 - 0.3f), V(0.9f, 1f, 0.95f)),         // the cross passage
            };
            foreach (var s in new[] { -1f, 1f })
            {
                float x0 = s < 0 ? -7.76f : 4.4f, x1 = s < 0 ? -4.4f : 7.76f;
                l.Add((V(x0, TB + 0.25f, -25.7f), V(x1, TB + 3.55f, 25.7f), V(0.84f, 1.1f, 1.3f)));
                l.Add((V(x0, TB + 0.25f, 27f), V(x1, TB + 3.55f, 61.85f), V(1.12f, 1.1f, 1.7425f)));
                l.Add((V(x0, TB + 0.25f, -61.85f), V(x1, TB + 3.55f, -27f), V(1.12f, 1.1f, 1.7425f)));
            }
            for (float z = SZ0 + 0.3f; z < SZ1; z += 0.9f) { float y = StairY(z) + 0.45f; l.Add((V(-1.5f, y, z), V(1.5f, y + 2.2f, z), V(0.75f, 1.1f, 1f))); }
            return l.ToArray();
        }
        static float StairY(float z) => Mathf.Clamp((SZ1 - z) * 0.6f, 0f, MF);

        static void Shots(string dir)
        {
            if (Environment.GetEnvironmentVariable("BENCH_POSE") == "1") Controls.PoseOver(); MapBake.BenchQuality();
            var men = MapBake.Mannequins(Spots);
            string only = Environment.GetEnvironmentVariable("BENCH_ONLY");
            void S(string n, Vector3 a, Vector3 b, float fov = 65f) { if (string.IsNullOrEmpty(only) || only.Split(',').Contains(n)) MapBake.Shot(dir, n, a, b, fov); }
            S("start", V(0, 1.7f, -3.6f), V(0, 1.5f, 12f), 75f);
            S("startback", V(0.4f, 1.7f, -1f), V(-0.4f, 2.4f, -12f), 70f);
            S("track", V(-3.4f, 1.7f, -2f), V(-6.2f, 0.4f, 12f), 70f);
            S("trackwall", V(-2.6f, 1.7f, 4f), V(-7.9f, 1.4f, 2f), 75f);
            S("train", V(1.2f, 1.7f, 1f), V(5.5f, 1.2f, 6f), 70f);
            S("trainfront", V(2.6f, 1.6f, -11.2f), V(5.6f, 0.9f, -6f), 65f);
            S("intrain", V(5.6f, 1.6f, -4.6f), V(5.6f, 1.2f, 8f), 75f);
            S("intrain2", V(5.6f, 1.6f, 10.6f), V(5.7f, 1.2f, 24f), 75f);
            S("cab", V(5.2f, 1.6f, 22.4f), V(5.75f, 1.1f, 25f), 70f);
            S("north", V(-1.6f, 1.7f, 16.5f), V(-0.5f, 1.4f, 26f), 70f);
            S("steps", V(-2.2f, 1.7f, 21.5f), V(-4.2f, -0.6f, 26f), 70f);
            S("stairsup", V(-0.9f, 1.7f, -5.2f), V(-0.4f, 4.2f, -14f), 70f);
            S("hall", V(0f, MF + 1.7f, -14.6f), V(-1.5f, MF + 1.2f, -26f), 75f);
            S("hall2", V(-5.5f, MF + 1.7f, -25f), V(3.5f, MF + 1.0f, -14f), 75f);
            S("booth", V(-1.8f, MF + 1.7f, -22.6f), V(-6.3f, MF + 1.3f, -18.4f), 65f);
            S("halldown", V(-0.6f, MF + 1.7f, -14.4f), V(0.2f, 0.6f, -5f), 70f);
            S("tunnel", V(-5.6f, 0.55f, 27f), V(-5.9f, 0.1f, 48f), 70f);
            S("tunnelsouth", V(5.6f, 0.55f, -24f), V(5.9f, 0f, -45f), 70f);
            S("tunnelback", V(-5.6f, 0.55f, 40f), V(-5.6f, 0.4f, 20f), 60f);
            S("cross", V(-3.6f, 0.45f, 45.6f), V(1.5f, -0.6f, 46.8f), 75f);
            S("crew", V(-0.2f, 1.7f, 26.8f), V(0.5f, 1.1f, 33f), 80f); S("crew2", V(-0.6f, 1.6f, 31.2f), V(-1.4f, 1.1f, 27f), 80f); S("kitchen", V(0.1f, 1.6f, 30.9f), V(3.2f, 1.1f, 28.4f), 70f); S("signal", V(-1.0f, 1.65f, 31.9f), V(0.6f, 1.2f, 35.6f), 80f); S("levers", V(-1.6f, 1.6f, 34.2f), V(3.4f, 0.9f, 33.0f), 70f); S("relays", V(1.8f, 1.6f, 34.0f), V(-3.4f, 1.2f, 33.2f), 70f);
            S("boothin", V(-5.7f, MF + 1.65f, -17.6f), V(-6.9f, MF + 1.0f, -20.2f), 80f); S("boothin2", V(-7.0f, MF + 1.6f, -19.9f), V(-5.2f, MF + 1.0f, -18.2f), 80f); S("news", V(3.4f, MF + 1.6f, -8.6f), V(6.8f, MF + 1.25f, -11.2f), 70f); S("news2", V(5.0f, MF + 1.6f, -11.4f), V(7.6f, MF + 1.1f, -10.7f), 75f); S("phones", V(-4.6f, MF + 1.6f, -8.2f), V(-7.7f, MF + 1.2f, -11.0f), 75f); S("shine", V(-3.4f, MF + 1.6f, -22.6f), V(-4.9f, MF + 0.8f, -25.6f), 70f); S("board", V(3.6f, MF + 1.6f, -13.6f), V(0.4f, MF + 1.4f, -4.6f), 75f); S("hallwide", V(6.8f, MF + 1.8f, -24.6f), V(-2.5f, MF + 1.0f, -14f), 85f); S("gates", V(0.4f, MF + 1.65f, -22.8f), V(0.2f, MF + 1.3f, -16f), 75f);
            S("southend", V(1.5f, 1.7f, -15.5f), V(-1f, 1.3f, -26f), 75f);
            S("st_train", V(-1.7f, 1.6f, 0.5f), V(-3.2f, 1.25f, 0f), 50f); S("st_rail", V(-1.9f, 1.6f, 4.5f), V(-3.1f, 1.25f, 5.2f), 50f); S("st_escal", V(1.2f, 1.7f, -4.0f), V(1.45f, 0.95f, -5.6f), 60f); S("st_escaltop", V(1.2f, MF + 1.7f, -16.6f), V(1.5f, MF + 0.9f, -15f), 60f); S("token", V(6.05f, 1.35f, 24.0f), V(6.3f, 1.05f, 24.85f), 45f);
            S("top", V(-7f, 2.9f, 24f), V(3f, 0f, 2f), 75f);
            // (154) the train coming in, its boards; the boxes; the arcs
            S("boxes", V(-1.2f, 1.6f, 1.0f), V(-3.4f, 1.15f, 0.4f), 55f); S("escbox", V(2.9f, 1.6f, -3.6f), V(1.6f, 0.9f, -6.2f), 60f); S("escsteps", V(0.8f, 1.7f, -4.9f), V(0.8f, 1.2f, -8f), 65f); S("esctop", V(0.8f, MF + 1.7f, -16.4f), V(0.8f, MF - 0.4f, -13.4f), 65f);
            var run = K.Root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Running train"); var brd = K.Root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Boards arriving"); var arcs = K.Root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Hazard parts");
            run.gameObject.SetActive(true); brd.gameObject.SetActive(true); arcs.gameObject.SetActive(true); arcs.position = V(-6.9f, TB + 0.35f, -1.5f);
            run.position = V(0, 0, 14f); S("runner", V(-2.6f, 1.7f, 0f), V(-5.2f, 0.9f, 14f), 65f); run.position = V(0, 0, 3.2f); S("runnerfront", V(-3.4f, 1.6f, -0.6f), V(-5.6f, 0.8f, 3.2f), 70f); run.position = V(0, 0, -8f); S("runnerside", V(-2.0f, 1.6f, 2.5f), V(-4.4f, 1.2f, -1f), 70f); run.position = V(0, 0, 44f); S("runnerfar", V(-3.6f, 1.6f, 2f), V(-5.4f, 0.8f, 30f), 50f);
            run.gameObject.SetActive(false); brd.gameObject.SetActive(false); arcs.gameObject.SetActive(false);
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            conc = K.Surface("Concrete034", 2.4f, new Color(0.50f, 0.485f, 0.45f), 0.55f, 1f, key: "sw_conc");
            concDark = K.Surface("Concrete036", 2.5f, new Color(0.40f, 0.385f, 0.36f), 0.5f, 1f, key: "sw_concdark");
            concWet = K.Surface("Concrete036", 1.8f, new Color(0.17f, 0.165f, 0.15f), 0.05f, 0.45f, key: "sw_concwet");
            plat = K.Surface("Concrete036", 2.6f, new Color(0.66f, 0.64f, 0.60f), 0.35f, 0.95f, key: "sw_platform");
            tact = K.Surface("Tactile", 0.6f, new Color(0.95f, 0.95f, 0.95f), key: "sw_tactile");
            tile = K.Surface("MetroTile", 1.216f, new Color(0.90f, 0.90f, 0.87f), key: "sw_tile", big: true);
            tileMezz = K.Surface("MetroTile", 1.216f, new Color(0.96f, 0.93f, 0.85f), key: "sw_tilehall", big: true);
            mosGreen = K.Surface("Mosaic", 0.48f, new Color(0.10f, 0.33f, 0.27f), key: "sw_mosgreen");
            mosRust = K.Surface("Mosaic", 0.48f, new Color(0.62f, 0.25f, 0.14f), key: "sw_mosrust");
            mosCream = K.Surface("Mosaic", 0.48f, new Color(0.92f, 0.86f, 0.70f), key: "sw_moscream");
            terr = K.Surface("Terrazzo", 1.2f, new Color(0.86f, 0.84f, 0.80f), key: "sw_terrazzo", big: true);
            terrDark = K.Surface("Terrazzo", 1.2f, new Color(0.24f, 0.24f, 0.25f), key: "sw_trainfloor", big: true);
            vault = K.Surface("Concrete046", 2.6f, new Color(0.62f, 0.61f, 0.56f), 0.6f, 1f, key: "sw_vault");
            plaster = K.Surface("PaintedPlaster017", 2.2f, new Color(0.70f, 0.67f, 0.58f), 0.5f, 1f, key: "sw_plaster");
            plasterGreen = K.Surface("PaintedPlaster017", 2.2f, new Color(0.24f, 0.36f, 0.30f), 0.35f, 0.8f, key: "sw_plastergreen");
            girder = K.Surface("PaintedMetal012", 1.3f, new Color(0.20f, 0.31f, 0.28f), 0.35f, 0.8f, 0.1f, key: "sw_girder");
            beamGreen = K.Surface("Metal049B", 1.8f, new Color(0.10f, 0.20f, 0.17f), 0.35f, 0.7f, 0.1f, key: "sw_beamgreen");
            column = K.Surface("PaintedMetal012", 1.1f, new Color(0.20f, 0.36f, 0.31f), 0.25f, 0.7f, 0.1f, key: "sw_column");
            steel = K.Surface("PaintedMetal012", 1.0f, new Color(0.46f, 0.48f, 0.49f), 0.35f, 0.75f, 0.1f, key: "sw_steel");
            steelDark = K.Surface("Metal049B", 1.4f, new Color(0.20f, 0.205f, 0.21f), 0.4f, 0.8f, 0.2f, key: "sw_steeldark");
            rust = K.Surface("Rust004", 1.4f, new Color(0.62f, 0.55f, 0.50f), 0.5f, 1f, 0.2f, key: "sw_rust");
            rustDark = K.Surface("Rust004", 1.1f, new Color(0.34f, 0.30f, 0.28f), 0.5f, 1f, 0.2f, key: "sw_rustdark");
            railTop = K.Surface("Metal009", 0.5f, new Color(0.66f, 0.66f, 0.68f), 0.15f, 0.35f, 0.6f, key: "sw_railtop");
            wood = K.Surface("Concrete034", 0.7f, new Color(0.42f, 0.27f, 0.15f), 0.35f, 0.7f, key: "sw_wood");
            tie = K.Surface("Concrete034", 0.9f, new Color(0.16f, 0.125f, 0.095f), 0.6f, 1f, key: "sw_tie");
            cable = K.Plain("sw_cable", new Color(0.05f, 0.05f, 0.055f), 0.35f);
            cableRed = K.Plain("sw_cablered", new Color(0.28f, 0.06f, 0.05f), 0.35f);
            pipe = K.Surface("Metal049B", 1.4f, new Color(0.40f, 0.39f, 0.34f), 0.4f, 0.8f, 0.1f, key: "sw_pipe");
            ribs = K.Surface("Ribs", 0.4f, new Color(0.88f, 0.89f, 0.90f), 0.1f, 0.9f, 0.35f, key: "sw_ribs");
            brushed = K.Surface("Metal009", 0.9f, new Color(0.88f, 0.89f, 0.90f), 0.2f, 0.5f, 0.28f, key: "sw_brushed");
            stain = K.Surface("Metal053B", 1.2f, new Color(0.56f, 0.57f, 0.57f), 0.3f, 0.7f, 0.3f, key: "sw_stainless");
            panel = K.Surface("Metal049B", 1.6f, new Color(0.62f, 0.60f, 0.52f), 0.3f, 0.6f, 0f, key: "sw_panel");
            panelTan = K.Surface("Metal049B", 1.6f, new Color(0.44f, 0.37f, 0.27f), 0.35f, 0.7f, 0f, key: "sw_paneltan");
            seatO = K.Plain("sw_seatorange", new Color(0.70f, 0.24f, 0.05f), 0.6f); seatY = K.Plain("sw_seatyellow", new Color(0.76f, 0.50f, 0.10f), 0.6f);
            rubber = K.Plain("sw_rubber", new Color(0.03f, 0.03f, 0.032f), 0.45f);
            black = K.Plain("sw_black", new Color(0.03f, 0.03f, 0.034f), 0.4f);
            white = K.Plain("sw_white", new Color(0.72f, 0.71f, 0.67f), 0.4f);
            yellow = K.Surface("PaintedMetal012", 0.9f, new Color(0.84f, 0.60f, 0.09f), 0.3f, 0.75f, 0.1f, key: "sw_yellow");
            redP = K.Surface("PaintedMetal004", 0.8f, new Color(0.55f, 0.55f, 0.55f), 0.3f, 0.7f, 0.1f, key: "sw_red");
            green = K.Plain("sw_green", new Color(0.07f, 0.20f, 0.15f), 0.45f);
            treads = K.Surface("Treads", 0.4f, new Color(0.85f, 0.85f, 0.86f), 0f, 1f, 0.35f, key: "sw_treads");
            comb = K.Surface("DiamondPlate008A", 0.5f, new Color(0.60f, 0.60f, 0.58f), 0.3f, 0.8f, 0.5f, key: "sw_comb");
            tube = K.Glow("sw_tube", new Color(0.95f, 1f, 0.97f), new Color(1.75f, 2.0f, 1.85f), bakes: false);
            tubeDead = K.Plain("sw_tubedead", new Color(0.36f, 0.36f, 0.34f), 0.6f);
            housing = K.Plain("sw_housing", new Color(0.52f, 0.52f, 0.49f), 0.4f, 0.1f);
            bulb = K.Glow("sw_bulb", new Color(1f, 0.8f, 0.5f), new Color(2.6f, 1.5f, 0.6f), bakes: false);
            bulbCage = steelDark;
            lensRed = K.Glow("sw_lensred", new Color(0.8f, 0.05f, 0.04f), new Color(2.8f, 0.12f, 0.08f)); lensGreen = K.Glow("sw_lensgreen", new Color(0.05f, 0.7f, 0.2f), new Color(0.10f, 1.5f, 0.28f));
            lensBlue = K.Glow("sw_lensblue", new Color(0.05f, 0.15f, 0.8f), new Color(0.12f, 0.5f, 3.0f)); lensWhite = K.Glow("sw_lenswhite", new Color(1f, 0.96f, 0.86f), new Color(2.4f, 2.2f, 1.8f), bakes: false);
            glass = K.GlassMat("sw_glass", new Color(0.55f, 0.62f, 0.60f, 0.10f), 0.55f); trainGlass = K.GlassMat("sw_trainglass", new Color(0.30f, 0.35f, 0.35f, 0.20f), 0.7f);
            Material Sg(string key, string png, float glow = 0f, float cut = 0f, float smooth = 0.4f) => K.Sign("sw_" + key, png + ".png", glow, cutout: cut, smooth: smooth);
            name = Sg("name", "name", smooth: 0.6f); initial = Sg("initial", "initial", smooth: 0.6f);
            hangD = Sg("hangd", "hang_down", 0.12f); hangU = Sg("hangu", "hang_up", 0.12f); hangE = Sg("hange", "hang_exit", 0.12f); colSign = Sg("colsign", "column", 0.05f); exit = Sg("exit", "exit", 1.5f);
            third = Sg("third", "third"); tracks = Sg("tracks", "tracks"); noclear = Sg("noclear", "noclear"); escal = Sg("escal", "escal"); gap = K.Painted(Sg("gap", "gap"));
            ledArrive = Sg("ledarrive", "led_arrive", 2.0f); ledExpress = Sg("ledexpress", "led_express", 2.0f);
            headlamp = K.Glow("sw_headlamp", new Color(1f, 0.98f, 0.9f), new Color(6f, 5.6f, 4.8f), bakes: false);
            ledNext = Sg("lednext", "led_next", 2.0f); ledFront = Sg("ledfront", "led_front", 2.0f); ledCar = Sg("ledcar", "led_car", 1.8f);
            bullet = K.Glow("sw_bullet", Color.white, new Color(0.7f, 0.7f, 0.7f), true, $"{K.Src}/Signs/bullet.png", $"{K.Src}/Signs/bullet.png", 0.12f); number = Sg("number", "number", 0f, 0.06f);
            map = Sg("map", "map", 0.25f); adstrip = Sg("adstrip", "adstrip", 0.15f); ticket = Sg("ticket", "ticket"); ticketScreen = Sg("ticketscreen", "ticket_screen", 1.5f); booth = Sg("booth", "booth"); notice = Sg("notice", "notice");
            Material Cut(string key, string png) { var m = Sg(key, png, 0f, 0f, 0.35f); m.SetTexture("_OpacityMap", AlphaTex(png)); m.SetFloat("_Cutoff", 0.5f); return m; }
            grafA = Cut("grafa", "graf_gore"); grafB = Cut("grafb", "graf_ribz"); grafC = Cut("grafc", "graf_carl"); tagR = Cut("tagr", "tag_red"); tagB = Cut("tagb", "tag_black"); tagW = Cut("tagw", "tag_white");
            vendA = Sg("venda", "vend_pop", 0.9f, smooth: 0.8f); vendB = Sg("vendb", "vend_zing", 0.9f, smooth: 0.8f); voltage = Sg("voltage", "voltage"); screen = Sg("screen", "screen1", 1.5f, smooth: 0.8f); hazard = Sg("hazard", "hazard");
            ads = new[] { "ad_law", "ad_meat", "ad_flats", "ad_see", "ad_film" }.Select(n => Sg(n, n, 0.03f, smooth: 0.55f)).ToArray();
            grime = K.DecalMat("sw_grime", new Color(0.05f, 0.042f, 0.032f), 0.62f, 0.85f); soot = K.DecalMat("sw_soot", new Color(0.02f, 0.019f, 0.018f), 0.6f, 0.5f); oldBlood = K.DecalMat("sw_oldblood", new Color(0.075f, 0.014f, 0.010f), 0.62f, 0.3f);
            shutter = K.Surface("CorrugatedSteel005", 1.4f, new Color(0.40f, 0.42f, 0.42f), 0.45f, 0.85f, 0.3f, key: "sw_shutter");
            mattress = K.Surface("Plaster004", 0.8f, new Color(0.50f, 0.44f, 0.36f), 0.8f, 1f, key: "sw_mattress");
            newsRed = K.Plain("sw_newsred", new Color(0.36f, 0.05f, 0.05f), 0.4f);
            darkness = K.Plain("sw_darkness", new Color(0.004f, 0.004f, 0.004f), 0.02f);
            night = K.Glow("sw_night", new Color(0.01f, 0.012f, 0.02f), new Color(0.05f, 0.07f, 0.13f));
        }

        // a picture's alpha as an opacity map of its own (R), for the paint on the walls
        static Texture2D AlphaTex(string png)
        {
            string src = $"{K.Src}/Signs/{png}.png", dst = $"{K.Src}/Signs/{png}_cut.png";
            if (!System.IO.File.Exists(dst) || System.IO.File.GetLastWriteTimeUtc(dst) < System.IO.File.GetLastWriteTimeUtc(src))
            {
                var t = new Texture2D(2, 2); t.LoadImage(System.IO.File.ReadAllBytes(src));
                var px = t.GetPixels(); for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].a, px[i].a, px[i].a, 1f);
                t.SetPixels(px); t.Apply(); System.IO.File.WriteAllBytes(dst, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); AssetDatabase.ImportAsset(dst);
            }
            return K.Tex(dst, MapKit.TexKind.Linear);
        }

        // ------------------------------------------------------------------ shapes of this map
        // a flat top (or underside) x0..x1, z0..z1 at y, world uv
        static void Top(MB mb, Material m, float x0, float x1, float z0, float z1, float y, bool up = true)
        {
            float t = K.TileOf(m);
            Face(mb, m, up ? Vector3.up : Vector3.down, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), V2(x0 / t, z0 / t), V2(x0 / t, z1 / t), V2(x1 / t, z1 / t), V2(x1 / t, z0 / t));
        }
        // an upright face at x (facing `sx` along x), z0..z1, y0..y1
        static void SideX(MB mb, Material m, float x, float sx, float z0, float z1, float y0, float y1)
        {
            float t = K.TileOf(m);
            Face(mb, m, V(sx, 0, 0), V(x, y0, z0), V(x, y1, z0), V(x, y1, z1), V(x, y0, z1), V2(z0 / t, y0 / t), V2(z0 / t, y1 / t), V2(z1 / t, y1 / t), V2(z1 / t, y0 / t));
        }
        static void SideZ(MB mb, Material m, float z, float sz, float x0, float x1, float y0, float y1)
        {
            float t = K.TileOf(m);
            Face(mb, m, V(0, 0, sz), V(x0, y0, z), V(x0, y1, z), V(x1, y1, z), V(x1, y0, z), V2(x0 / t, y0 / t), V2(x0 / t, y1 / t), V2(x1 / t, y1 / t), V2(x1 / t, y0 / t));
        }
        // four corners in a plane of constant x (z, y pairs), facing sx
        static void SlopeX(MB mb, Material m, float x, float sx, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float t = K.TileOf(m);
            Face(mb, m, V(sx, 0, 0), V(x, a.y, a.x), V(x, b.y, b.x), V(x, c.y, c.x), V(x, d.y, d.x), a / t, b / t, c / t, d / t);
        }
        // a shallow vault from z0 to z1 (its axis along x), seen from under it
        static void Vault(MB mb, Material m, float x0, float x1, float z0, float z1, float spring, float rise)
        {
            const int seg = 10; float t = K.TileOf(m);
            var tr = mb.Sub(m); int o = mb.V.Count;
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg, z = Mathf.Lerp(z0, z1, u), k = 2f * u - 1f, y = spring + rise * (1f - k * k), dy = -4f * rise * k / (z1 - z0);
                var n = V(0, -1f, dy).normalized;
                mb.V.Add(V(x0, y, z)); mb.V.Add(V(x1, y, z)); mb.N.Add(n); mb.N.Add(n); mb.U.Add(V2(x0 / t, z / t)); mb.U.Add(V2(x1 / t, z / t));
            }
            for (int i = 0; i < seg; i++) { int a = o + i * 2; tr.Add(a); tr.Add(a + 1); tr.Add(a + 3); tr.Add(a); tr.Add(a + 3); tr.Add(a + 2); }
        }
        // an I beam from a to b (upright web), h high, w wide
        static void IBeam(MB mb, Material m, Vector3 a, Vector3 b, float w, float h, float th = 0.025f)
        {
            var d = b - a; var q = Quaternion.LookRotation(d); var c = (a + b) * 0.5f; float len = d.magnitude; var up = q * Vector3.up;
            BoxQ(mb, c - up * (h * 0.5f - th * 0.5f), V(w, th, len), q, m); BoxQ(mb, c + up * (h * 0.5f - th * 0.5f), V(w, th, len), q, m); BoxQ(mb, c, V(th, h - 2 * th, len), q, m);
        }
        static readonly (float a, float b)[] Bays4 = { (-26f, -13f), (-13f, 0f), (0f, 13f), (13f, 26f) };

        // ------------------------------------------------------------------ the platform
        static void Platform()
        {
            var g = Group("Platform");
            int no = 0;
            foreach (var (a, b) in Bays4)
            {
                var mb = new MB(K);
                Top(mb, plat, -3f, 3f, a, b, 0f);
                foreach (var s in new[] { -1f, 1f })
                {
                    float za = a, zb = b;
                    if (s < 0 && b > 25f) zb = 23.2f; if (s > 0 && a < -25f) za = -23.2f;
                    void X(Material m, float p, float q, float y) => Top(mb, m, Mathf.Min(s * p, s * q), Mathf.Max(s * p, s * q), za, zb, y);
                    X(plat, 3f, 3.6f, 0f); X(tact, 3.6f, E, 0f);
                    SideX(mb, conc, s * E, s, za, zb, -0.24f, 0f);
                    Top(mb, conc, Mathf.Min(s * IN, s * E), Mathf.Max(s * IN, s * E), za, zb, -0.24f, false);
                    SideX(mb, concDark, s * IN, s, za, zb, TB, -0.24f);
                }
                K.Put($"Platform {no++}", mb, V(0, -0.1f, (a + b) / 2), g, MapKit.Col.Mesh, 1.15f);
            }
            // the steps down to the track at two corners, a rail beside them and a little gate over them
            foreach (var s in new[] { -1f, 1f })
            {
                float d = -s, zt = d * 23.2f, ze = d * 26f;               // (west: the north end; east: the south end)
                var mb = new MB(K);
                for (int k = 0; k < 6; k++)
                {
                    float y = -(k + 1) * 1.15f / 7f, z0 = zt + d * 0.3f * k, z1 = z0 + d * 0.3f;
                    mb.Box(V(Mathf.Min(s * 3f, s * E), TB, Mathf.Min(z0, z1)), V(Mathf.Max(s * 3f, s * E), y, Mathf.Max(z0, z1)), conc);
                    float zn = z0 + d * 0.02f, zm = z0 + d * 0.07f; Top(mb, yellow, Mathf.Min(s * 3.02f, s * 4.18f), Mathf.Max(s * 3.02f, s * 4.18f), Mathf.Min(zn, zm), Mathf.Max(zn, zm), y + 0.002f);
                }
                SideX(mb, conc, s * 3f, s, Mathf.Min(zt, ze), Mathf.Max(zt, ze), TB, 0f);
                SideZ(mb, conc, zt, d, Mathf.Min(s * 3f, s * E), Mathf.Max(s * 3f, s * E), TB, 0f);
                Top(mb, concDark, Mathf.Min(s * 3f, s * IN), Mathf.Max(s * 3f, s * IN), Mathf.Min(zt, ze), Mathf.Max(zt, ze), TB);
                K.Put("Track steps", mb, V(s * 3.6f, -0.6f, d * 24.6f), g, MapKit.Col.Mesh, 1f);
                var r = new MB(K); float rx = s * 2.95f;
                foreach (var z in new[] { 23.25f, 24.55f, 25.85f }) r.Cyl(yellow, V(rx, 0, d * z), 0.022f, 1.05f, 8);
                foreach (var y in new[] { 0.55f, 1.05f }) r.Tube(yellow, new[] { V(rx, y, d * 23.25f), V(rx, y, d * 25.98f) }, 0.02f, 8);
                K.Put("Track steps rail", r, V(rx, 0.5f, d * 24.6f), g, MapKit.Col.Mesh, 0.6f);
                var gt = new MB(K);                                         // the gate, swung open against the column's side
                gt.Tube(yellow, new[] { V(rx, 0.2f, zt), V(rx, 1.0f, zt) }, 0.02f, 8); BoxQ(gt, V(rx - s * 0.02f, 0.62f, zt - d * 0.48f), V(0.02f, 0.72f, 0.9f), Quaternion.identity, yellow);
                PanelN(gt, tracks, V(rx - s * 0.035f, 0.64f, zt - d * 0.48f), V(-s, 0, 0), 0.6f, 0.45f);
                K.Put("Track gate", gt, V(rx, 0.6f, zt), g, MapKit.Col.Mesh, 0.6f);
            }
        }

        // ------------------------------------------------------------------ the two track beds, from tunnel end to tunnel end
        static void TrackBeds()
        {
            var g = Group("Tracks");
            foreach (var s in new[] { -1f, 1f })
            {
                string side = s < 0 ? "W" : "E"; int no = 0;
                for (float a = -TE; a < TE - 0.1f; a += 12.4f)
                {
                    float b = a + 12.4f, cx = s * TX, m = (a + b) / 2f;
                    var mb = new MB(K);
                    void Fl(Material mt, float p, float q, float y) => Top(mb, mt, Mathf.Min(s * p, s * q), Mathf.Max(s * p, s * q), a, b, y);
                    // the bed, its wet drain down the middle
                    Fl(concDark, IN, TX - 0.25f, TB); Fl(concDark, TX + 0.25f, WX, TB); Fl(concWet, TX - 0.25f, TX + 0.25f, TB - 0.16f);
                    SideX(mb, concWet, cx - 0.25f, 1f, a, b, TB - 0.16f, TB); SideX(mb, concWet, cx + 0.25f, -1f, a, b, TB - 0.16f, TB);
                    for (float z = Mathf.Ceil(a / 0.62f) * 0.62f; z < b - 0.01f; z += 0.62f)
                        foreach (var e in new[] { -0.76f, 0.76f }) { float j = R(-0.02f, 0.02f); mb.Box(V(cx + e - 0.42f, TB, z - 0.11f + j), V(cx + e + 0.42f, TB + 0.05f, z + 0.11f + j), tie, tie, tie, null, tie, tie); }
                    foreach (var e in new[] { -0.7525f, 0.7525f })
                    {
                        float x = cx + e;
                        mb.Box(V(x - 0.07f, TB + 0.05f, a), V(x + 0.07f, TB + 0.07f, b), rustDark, rustDark, rustDark, null, null, null);
                        mb.Box(V(x - 0.011f, TB + 0.07f, a), V(x + 0.011f, TOP - 0.035f, b), rustDark, rustDark, null, null, null, null);
                        mb.Box(V(x - 0.036f, TOP - 0.035f, a), V(x + 0.036f, TOP, b), rustDark, rustDark, railTop, rustDark, null, null);
                    }
                    K.Put($"Track {side} {no}", mb, V(cx, TB, m), g, MapKit.Col.Mesh, 0.75f);
                    // the third rail on the wall's side: on porcelain, a board over it on brackets
                    var tr = new MB(K); float tx = s * 7.08f;
                    tr.Box(V(tx - 0.045f, TB + 0.20f, a), V(tx + 0.045f, TB + 0.31f, b), rustDark, rustDark, railTop, rustDark, null, null);
                    for (float z = a + 1.55f; z < b; z += 3.1f)
                    {
                        tr.Cyl(white, V(tx, TB, z), 0.055f, 0.2f, 10, false); tr.Cyl(white, V(tx, TB + 0.06f, z), 0.08f, 0.03f, 10);
                        tr.Box(V(Mathf.Min(tx + s * 0.13f, tx + s * 0.16f), TB, z - 0.03f), V(Mathf.Max(tx + s * 0.13f, tx + s * 0.16f), TB + 0.46f, z + 0.03f), steelDark);
                    }
                    K.Put($"Third rail {side} {no}", tr, V(tx, TB + 0.25f, m), g, MapKit.Col.Mesh, 0.6f);
                    var bd = new MB(K); bd.Box(V(tx - 0.16f, TB + 0.42f, a + 0.01f), V(tx + 0.16f, TB + 0.45f, b - 0.01f), tie); K.Put($"Third rail board {side} {no}", bd, V(tx, TB + 0.43f, m), g, MapKit.Col.Mesh, 0.5f);
                    no++;
                }
                Marker($"Third rail {side} from", V(s * 7.08f, TB + 0.31f, -TE), g); Marker($"Third rail {side} to", V(s * 7.08f, TB + 0.31f, TE), g);
                Marker($"Track {side} from", V(s * TX, TOP, -TE), g); Marker($"Track {side} to", V(s * TX, TOP, TE), g);
            }
        }

        // the tiled part of a wall at x (facing sx) from y0: tile, a mosaic band with borders at 2.1..2.7 over it, tile again
        static void TiledX(MB mb, Material tl, float x, float sx, float z0, float z1, float y0, float y1)
        {
            float b = y0 + 2.1f;
            SideX(mb, tl, x, sx, z0, z1, y0 + 0.16f, b); SideX(mb, mosRust, x, sx, z0, z1, b, b + 0.06f); SideX(mb, mosGreen, x, sx, z0, z1, b + 0.06f, b + 0.12f); SideX(mb, mosCream, x, sx, z0, z1, b + 0.12f, b + 0.48f);
            SideX(mb, mosGreen, x, sx, z0, z1, b + 0.48f, b + 0.54f); SideX(mb, mosRust, x, sx, z0, z1, b + 0.54f, b + 0.6f); SideX(mb, tl, x, sx, z0, z1, b + 0.6f, y1);
            SideX(mb, mosGreen, x, sx, z0, z1, y0, y0 + 0.16f);
        }
        static void TiledZ(MB mb, Material tl, float z, float sz, float x0, float x1, float y0, float y1)
        {
            float b = y0 + 2.1f;
            if (y0 + 0.16f < y1) SideZ(mb, mosGreen, z, sz, x0, x1, y0, y0 + 0.16f);
            SideZ(mb, tl, z, sz, x0, x1, y0 + 0.16f, b); SideZ(mb, mosRust, z, sz, x0, x1, b, b + 0.06f); SideZ(mb, mosGreen, z, sz, x0, x1, b + 0.06f, b + 0.12f); SideZ(mb, mosCream, z, sz, x0, x1, b + 0.12f, b + 0.48f);
            SideZ(mb, mosGreen, z, sz, x0, x1, b + 0.48f, b + 0.54f); SideZ(mb, mosRust, z, sz, x0, x1, b + 0.54f, b + 0.6f); SideZ(mb, tl, z, sz, x0, x1, b + 0.6f, y1);
        }
        static void PosterX(MB mb, Material pic, float x, float sx, float z, float y, float w = 1.15f, float h = 1.63f)
        {
            mb.Box(V(Mathf.Min(x, x + sx * 0.03f), y - h / 2 - 0.05f, z - w / 2 - 0.05f), V(Mathf.Max(x, x + sx * 0.03f), y + h / 2 + 0.05f, z + w / 2 + 0.05f), steelDark);
            PanelN(mb, pic, V(x + sx * 0.034f, y, z), V(sx, 0, 0), w, h);
        }
        static void PosterZ(MB mb, Material pic, float z, float sz, float x, float y, float w = 1.15f, float h = 1.63f)
        {
            mb.Box(V(x - w / 2 - 0.05f, y - h / 2 - 0.05f, Mathf.Min(z, z + sz * 0.03f)), V(x + w / 2 + 0.05f, y + h / 2 + 0.05f, Mathf.Max(z, z + sz * 0.03f)), steelDark);
            PanelN(mb, pic, V(x, y, z + sz * 0.034f), V(0, 0, sz), w, h);
        }

        // ------------------------------------------------------------------ the station's walls across the tracks, and its two ends
        static void StationWalls()
        {
            var g = Group("Station walls");
            int ad = 0, no = 0;
            foreach (var s in new[] { -1f, 1f })
                foreach (var (a, b) in Bays4)
                {
                    var mb = new MB(K); float x = s * WX, n = -s;
                    SideX(mb, concDark, x, n, a, b, TB, -0.12f); SideX(mb, conc, x, n, a, b, -0.12f, 0f);
                    TiledX(mb, tile, x, n, a, b, 0f, CE + 0.1f);
                    K.Put($"Side wall {no++}", mb, V(x, 1.5f, (a + b) / 2), g, MapKit.Col.Mesh, 1f);
                }
            var th = new MB(K);
            foreach (var s in new[] { -1f, 1f })
            {
                float x = s * WX, n = -s;
                foreach (var z in new[] { -18.2f, -7.8f, 2.6f, 13f, 23.4f }) if (Mathf.Abs(z) < 25f) PanelN(th, name, V(x + n * 0.008f, 2.4f, z), V(n, 0, 0), 2.08f, 0.52f);
                foreach (var z in new[] { -23.4f, -13f, -2.6f, 7.8f, 18.2f }) PanelN(th, initial, V(x + n * 0.008f, 2.4f, z), V(n, 0, 0), 0.5f, 0.5f);
                foreach (var z in new[] { -21f, -15.4f, -10.6f, -5f, -0.2f, 5.2f, 10.4f, 15.6f, 20.8f }) { ad++; if (R() < 0.22f) continue; PosterX(th, ads[(ad * 3 + (s > 0 ? 1 : 0)) % ads.Length], x, n, z + R(-0.3f, 0.3f), 1.12f); }
                foreach (var z in new[] { -12f, 12f }) PanelN(th, third, V(x + n * 0.012f, -0.55f, z), V(n, 0, 0), 0.6f, 0.45f);
                // pipes and cables along the top
                th.Tube(pipe, new[] { V(x + n * 0.14f, 3.22f, Z0), V(x + n * 0.14f, 3.22f, Z1) }, 0.06f, 8); th.Tube(pipe, new[] { V(x + n * 0.12f, 3.05f, Z0), V(x + n * 0.12f, 3.05f, Z1) }, 0.032f, 6);
                foreach (var y in new[] { 2.92f, 2.88f, 2.84f }) th.Tube(cable, new[] { V(x + n * 0.05f, y, Z0), V(x + n * 0.05f, y, Z1) }, 0.014f, 4);
                for (float z = -24.7f; z < 26f; z += 2.6f) th.Box(V(Mathf.Min(x, x + n * 0.2f), 2.8f, z - 0.02f), V(Mathf.Max(x, x + n * 0.2f), 3.3f, z + 0.02f), steelDark);
            }
            PanelN(th, grafA, V(-WX + 0.02f, 0.95f, 7.6f), Vector3.right, 2.9f, 1.27f);
            PanelN(th, grafC, V(WX - 0.02f, 0.95f, -16.9f), Vector3.left, 2.6f, 1.14f);
            PanelN(th, tagW, V(-WX + 0.02f, 1.1f, -7.8f), Vector3.right, 1.5f, 0.75f);
            K.Put("Station wall things", th, V(0, 2f, 0), g, MapKit.Col.None, 1.3f, shadows: false);

            // the ends: across the platform a tiled wall (in the north one the crew room's door), over the tracks the tunnels' mouths
            foreach (var d in new[] { -1f, 1f })
            {
                var mb = new MB(K); float z = d * 26f, n = -d;
                if (d < 0) TiledZ(mb, tile, z, n, -IN, IN, 0f, CE + 0.1f);
                else { TiledZ(mb, tile, z, n, -IN, -0.55f, 0f, CE + 0.1f); TiledZ(mb, tile, z, n, 0.55f, IN, 0f, CE + 0.1f); SideZ(mb, tile, z, n, -0.55f, 0.55f, 2.12f, CE + 0.1f); }
                float cs = d < 0 ? 1f : -1f; SideZ(mb, concDark, z, n, Mathf.Min(cs * 3f, cs * IN), Mathf.Max(cs * 3f, cs * IN), TB, 0f);          // (at the foot of the track steps)
                foreach (var s in new[] { -1f, 1f })
                {
                    float p = Mathf.Min(s * IN, s * WX), q = Mathf.Max(s * IN, s * WX);
                    SideZ(mb, concDark, z, n, p, q, TC, CE + 0.1f);
                    TiledN(mb, hazard, V((p + q) / 2, TC + 0.1f, z + n * 0.006f), V(0, 0, n), q - p, 0.2f, 0.8f);
                    PanelN(mb, noclear, V(s * 3.62f - s * 0.12f, 1.55f, z + n * 0.012f), V(0, 0, n), 0.56f, 0.42f);
                }
                K.Put(d < 0 ? "South end" : "North end", mb, V(0, 1.5f, z), g, MapKit.Col.Mesh, 1f);
            }
            var pp = new MB(K);
            PosterZ(pp, map, -26f, 1f, -1.4f, 1.45f, 1.36f, 1.7f); PosterZ(pp, ads[3], -26f, 1f, 1.5f, 1.35f); PanelN(pp, tagR, V(-0.02f, 1.4f, -25.985f), Vector3.forward, 1.3f, 0.65f);
            PosterZ(pp, ads[0], 26f, -1f, 1.75f, 1.35f); PanelN(pp, notice, V(-1.2f, 1.5f, 25.985f), Vector3.back, 0.36f, 0.48f); PanelN(pp, voltage, V(-1.75f, 1.6f, 25.985f), Vector3.back, 0.42f, 0.32f);
            K.Put("End wall things", pp, V(0, 1.4f, 0), g, MapKit.Col.None, 1.3f, shadows: false);
        }

        // ------------------------------------------------------------------ girders every 5.2 m, shallow vaults between, the hole over the stairs left open
        static void Ceiling()
        {
            var g = Group("Ceiling");
            float HA = SZ0 - 0.2f, HB = HZ + 0.2f;
            int no = 0;
            foreach (var (a, b) in Bays4)
            {
                var mb = new MB(K);
                for (float z = -26f; z < 25.9f; z += 2.6f)
                {
                    float m = z + 1.3f; if (m < a || m > b) continue;
                    float z0 = z, z1 = z + 2.6f; bool hole = z1 > HA + 0.05f && z0 < HB - 0.05f;
                    if (!hole) { Vault(mb, vault, -WX, WX, z0, z1, SPR, 0.24f); continue; }
                    Vault(mb, vault, -WX, -SX - 0.1f, z0, z1, SPR, 0.24f); Vault(mb, vault, SX + 0.1f, WX, z0, z1, SPR, 0.24f);
                    if (z0 < HA) Top(mb, vault, -SX - 0.1f, SX + 0.1f, z0, HA, SPR + 0.1f, false);
                    if (z1 > HB) Top(mb, vault, -SX - 0.1f, SX + 0.1f, HB, z1, SPR + 0.1f, false);
                }
                K.Put($"Vaults {no++}", mb, V(0, 3.9f, (a + b) / 2), g, MapKit.Col.Mesh, 0.8f);
            }
            var gm = new MB(K); var gm2 = new MB(K);
            for (int i = 0; i <= 10; i++)
            {
                float z = -26f + 5.2f * i; if (i == 0) z += 0.14f; if (i == 10) z -= 0.14f; var mb = i < 5 ? gm : gm2; float y = (BEAM + 3.9f) / 2;
                if (z > HA && z < HB) { IBeam(mb, girder, V(-WX, y, z), V(-SX - 0.1f, y, z), 0.24f, 0.4f); IBeam(mb, girder, V(SX + 0.1f, y, z), V(WX, y, z), 0.24f, 0.4f); }
                else IBeam(mb, girder, V(-WX, y, z), V(WX, y, z), 0.24f, 0.4f);
            }
            for (int i = 0; i < 10; i++) { float z = -26f + 5.2f * i + 2.6f; var mb = i < 5 ? gm : gm2; if (z > HA && z < HB) { mb.Box(V(-WX, 3.72f, z - 0.05f), V(-SX - 0.1f, 3.86f, z + 0.05f), girder); mb.Box(V(SX + 0.1f, 3.72f, z - 0.05f), V(WX, 3.86f, z + 0.05f), girder); } else mb.Box(V(-WX, 3.72f, z - 0.05f), V(WX, 3.86f, z + 0.05f), girder); }
            // round the hole: beams up to the ticket hall's floor
            foreach (var s in new[] { -1f, 1f }) gm.Box(V(Mathf.Min(s * SX, s * (SX + 0.2f)), BEAM, HA), V(Mathf.Max(s * SX, s * (SX + 0.2f)), MF - 0.01f, HB), beamGreen);
            gm.Box(V(-SX, BEAM, HZ), V(SX, MF - 0.01f, HB), beamGreen);
            K.Put("Girders S", gm, V(0, 3.7f, -13f), g, MapKit.Col.Mesh, 0.7f); K.Put("Girders N", gm2, V(0, 3.7f, 13f), g, MapKit.Col.Mesh, 0.7f);
        }

        // steel columns along both edges: H sections, a base, the station's name on some
        static void Columns()
        {
            var g = Group("Columns"); int no = 0;
            for (int i = 1; i < 10; i++)
                foreach (var s in new[] { -1f, 1f })
                {
                    float z = -26f + 5.2f * i, x = s * 3.35f; var mb = new MB(K);
                    foreach (var e in new[] { -0.14f, 0.14f }) mb.Box(V(x + e - 0.0125f, 0f, z - 0.15f), V(x + e + 0.0125f, BEAM, z + 0.15f), column);
                    mb.Box(V(x - 0.13f, 0f, z - 0.0125f), V(x + 0.13f, BEAM, z + 0.0125f), column);
                    mb.Box(V(x - 0.2f, 0f, z - 0.2f), V(x + 0.2f, 0.025f, z + 0.2f), steelDark);
                    mb.Box(V(x - 0.17f, BEAM - 0.03f, z - 0.17f), V(x + 0.17f, BEAM, z + 0.17f), column);
                    foreach (var e in new[] { -1f, 1f }) for (float y = 0.2f; y < 3.4f; y += 0.4f) foreach (var q in new[] { -0.11f, 0.11f }) BoxQ(mb, V(x + e * 0.155f, y, z + q), V(0.012f, 0.028f, 0.028f), Quaternion.Euler(45f, 0, 0), column);
                    if (i % 2 == 0) foreach (var e in new[] { -1f, 1f }) PanelN(mb, colSign, V(x + e * 0.164f, 1.95f, z), V(e, 0, 0), 0.19f, 0.76f);
                    K.Put($"Column {no++}", mb, V(x, 1.75f, z), g, MapKit.Col.Box, 0.9f);
                }
        }
    }
}
