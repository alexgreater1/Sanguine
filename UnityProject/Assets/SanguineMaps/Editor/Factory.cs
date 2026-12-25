using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SanguineMaps
{
    /// <summary>
    /// The factory map ("Night Shift", Draymoor Steel Works, plant 2): night, the shift gone home. Stage 1: the place and its light; the
    /// machines' gore comes later (their moving parts are already objects of their own, not baked, named for the game side).
    /// The building x -16..16, z 0..30 (floor 0.1 up):
    ///   the hall      x -15.75..5.75, 9 m high, steel trusses at z 4 / 12 / 20 / 28, high-bay lamps (most dead), a gantry crane, clerestory windows
    ///                 and skylights; conveyor C-1 along z 9 into the hydraulic press P-2 (x 0..3.2); crusher rollers CR-1 (x -14..-11, z 14..17)
    ///                 with a feed platform at 2.2 m; a shredder pit SH-1 (x -5..-2, z 20.5..23.5); a big exhaust fan in the north wall; the furnace
    ///                 F-1 on a platform (north-west) over a casting pit of molten metal (x -14.5..-11.5, z 20.5..23.5); catwalks at 4.5 m along the west,
    ///                 north and east walls and across the hall over both pits (gaps in the railing over them), a stair up the east side;
    ///   the side bay  x 6..15.75, 4.1 m: the shop (z 0..10.5), the locker room (z 10.75..20), the electrical room (z 20.25..29.75, Token);
    ///                 over it at 4.5 m the control room (x 6..13, z 10..20), windows onto the hall (the game's glass), its door off the east catwalk.
    /// The yard before it (z -14..0): the open roller door (x -12..-7), steel coils, a skip, a parked car, a flood light.
    /// Player starts in the yard at (-9.5, 0, -6) facing the building (+z).
    /// bench: -executeMethod SanguineMaps.Factory.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static partial class Factory
    {
        internal static MapKit K;
        static System.Random rng;
        static Material floorC, concreteRough, block, blockSide, corrIn, corrOut, brick, roofIn, roofTop, steel, steelDark, rusty, rust, yellowPaint,
            machineGreen, machineBlue, redPaint, greenPaint, diamond, brushed, stainless, rubber, black, white, wood, lockerPaint, deskTop, cabinet,
            panelGrey, refractory, coil, vinyl, ceilTile, yard, asphalt, gravel, needles, bark, lineYellow, tube, tubeDead, housing, reflector, lens,
            lensDead, warm, beacon, ledGreen, ledRed, glass, skyGlass, weldCurtain, molten, company, exitGlow, screen1, screen2, hazard, stencil,
            lockout, days, ppe, voltage, pressSign, crusherSign, shredderSign, hotSign, fanSign, oldBlood, soot, grime;
        static readonly Color Amb = new(0.07f, 0.07f, 0.075f);          // light round unbaked things in the hall
        static readonly Color Halide = new(0.90f, 0.985f, 1f);         // metal-halide high bays, cool against the furnace
        static readonly Color Fluor = new(0.89f, 1f, 0.96f);
        static readonly Color Sodium = new(1f, 0.6f, 0.17f);
        static readonly Color Fire = new(1f, 0.46f, 0.13f);
        const float FL = 0.1f;                                          // the building's floor
        const float HH = 9.0f, ROOF = 9.4f, SB = 4.1f, UF = 4.5f, CRH = 7.3f, CRT = 7.6f;
        const float HX0 = -15.75f, HX1 = 5.75f, HZ0 = 0.25f, HZ1 = 29.75f;      // the hall inside
        const float PX = 5.75f, PX1 = 6.0f;                                     // the wall between the hall and the side bay
        static readonly float[] Trusses = { 4f, 12f, 20f, 28f };

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots =
        {
            new(-8f, 0.1f, 6.6f), new(-2.3f, 0.1f, 11.2f), new(-3f, 0.1f, 15f), new(-11.8f, 1.1f, 26.6f),
            new(8.3f, 0.1f, 16.4f), new(9.2f, 4.5f, 14.2f), new(-8f, 4.5f, 20.2f), new(-6f, 0f, -4f),
        };

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Factory", "Slaughterhouse", "GasStation") { SoftBakes = true };
                rng = new System.Random(5151);
                flickers = 0;
                var root = new GameObject("Factory");
                K.Root = root.transform;
                Materials(); RoomMaterials();
                Yard();
                Shell();
                Structure();
                Conveyor();
                Press();
                Crusher();
                Shredder();
                Fan();
                Furnace();
                Catwalks();
                ControlRoom();
                Shop();
                Lockers();
                Electrical();
                HallClutter();
                Grime();
                MapToken.Make(K, V(15.38f, FL + 2.2f, 26.0f), -90f);
                Surroundings();
                Lights();
                var sky = K.SkyMat();
                sky.SetColor("_Zenith", new Color(0.006f, 0.007f, 0.011f));
                sky.SetColor("_Horizon", new Color(0.03f, 0.028f, 0.03f));
                sky.SetColor("_Ground", new Color(0.006f, 0.006f, 0.006f));
                sky.SetFloat("_Moon", 0f);
                sky.SetFloat("_Stars", 0.3f);
                sky.SetFloat("_Clouds", 0.8f);
                Atmosphere(sky);
                Dome(sky, 250f);
                var inside = new Bounds(V(0, 4.7f, 15f), V(31.6f, 9.4f, 29.6f));
                MapBake.LightProbeGrid(K, new[]
                {
                    // the hall: the floor (and at it, for CARLs lying down), up to the crane, the catwalks
                    (V(-15.5f, 0.35f, 0.5f), V(5.5f, 2.35f, 29.5f), V(1f, 1f, 1f)),
                    (V(-15.5f, 0.25f, 0.5f), V(5.5f, 0.25f, 29.5f), V(1f, 1f, 1f)),
                    (V(-15.5f, 3.4f, 0.5f), V(5.5f, 8.4f, 29.5f), V(1.5f, 1.25f, 1.5f)),
                    (V(-15.5f, 4.65f, 1f), V(-14.4f, 6.65f, 29.5f), V(0.55f, 1f, 1f)),
                    (V(-14f, 4.65f, 28.75f), V(4f, 6.65f, 29.55f), V(1f, 1f, 0.4f)),
                    (V(4.4f, 4.65f, 9.6f), V(5.55f, 6.65f, 29.5f), V(0.575f, 1f, 1f)),
                    (V(-14f, 4.65f, 19.7f), V(4f, 6.65f, 20.65f), V(1f, 1f, 0.475f)),
                    // down in the shredder pit (its floor is 1.7 m under the hall's)
                    (V(-4.8f, -1.35f, 20.7f), V(-2.2f, -0.35f, 23.3f), V(0.65f, 0.5f, 0.65f)),
                    // the side bay's rooms, the control room
                    (V(6.3f, 0.35f, 0.5f), V(15.5f, 3.35f, 29.5f), V(1f, 1f, 1f)),
                    (V(6.3f, 0.25f, 0.5f), V(15.5f, 0.25f, 29.5f), V(1f, 1f, 1f)),
                    (V(6.3f, 4.65f, 10.3f), V(12.8f, 6.65f, 19.7f), V(1f, 1f, 1f)),
                    // the yard, at the ground and up the front
                    (V(-22f, 0.35f, -14f), V(22f, 2.35f, -0.6f), V(2f, 1f, 2f)),
                    (V(-22f, 0.15f, -14f), V(22f, 0.15f, -0.6f), V(2f, 1f, 2f)),
                    (V(-22f, 4.2f, -14f), V(22f, 4.2f, -0.6f), V(2f, 1f, 2f)),
                    // (144) round the edges, coarse: outside the probes' hull Unity lights a body with the night's ambient alone (black)
                    (V(-22f, 0.15f, 30.6f), V(22f, 2.35f, 36.6f), V(2f, 1.1f, 2f)),
                    (V(-22f, 0.15f, -20f), V(22f, 2.35f, -16f), V(2f, 1.1f, 2f)),
                    (V(-30f, 0.15f, -20f), V(-24f, 2.35f, 36.6f), V(2f, 1.1f, 2f)),
                    (V(24f, 0.15f, -20f), V(30f, 2.35f, 36.6f), V(2f, 1.1f, 2f)),
                }, new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f)));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Factory.unity");
                Debug.Log($"MAP: factory laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 12f, 2048, 512, 4);
                    var probes = MapBake.SaveLightProbes(K, inside, 0.8f, 0.35f, new Color(0.004f, 0.004f, 0.0045f), LightCurve, LightScale);   // (173: he and the walls through the same curve, as in the hospital)
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);     // (the bench's stand-ins lit as in the game)
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K);
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_factory.bundle", prefab, sky, probes);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_factory.thumb", new Vector3(-9.5f, 2.3f, 1.2f), new Vector3(-2.5f, 1.6f, 14f));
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

        static void Shots(string dir)
        {
            string only = Environment.GetEnvironmentVariable("BENCH_ONLY"); void S(string n, Vector3 a, Vector3 b) { if (string.IsNullOrEmpty(only) || only.Split(',').Contains(n)) MapBake.Shot(dir, n, a, b); }
            if (Environment.GetEnvironmentVariable("BENCH_POSE") == "1") Controls.PoseOver(); MapBake.BenchQuality();
            var men = MapBake.Mannequins(Spots);
            men.AddRange(MapBake.Mannequins(new[] { new Vector3(4.9f, 0.1f, 1.2f), new Vector3(-14.9f, 0.1f, 19f), new Vector3(14.8f, 0.1f, 8.8f), new Vector3(4.6f, 0.1f, 27.5f) }));
            S("dark1", new Vector3(2.4f, 1.7f, 3.4f), new Vector3(5.1f, 1.0f, 1.0f));
            S("dark2", new Vector3(-12.4f, 1.7f, 17.8f), new Vector3(-15.1f, 1.0f, 19.2f));
            S("dark3", new Vector3(12.0f, 1.7f, 9.2f), new Vector3(15f, 1.0f, 8.9f));
            S("dark4", new Vector3(2.2f, 1.7f, 25.4f), new Vector3(4.8f, 1.0f, 27.8f));
            S("yard", new Vector3(-9.5f, 1.7f, -9f), new Vector3(-6f, 3.5f, 2));
            S("hall", new Vector3(-9.5f, 1.7f, 1.0f), new Vector3(-4f, 2.2f, 16));
            S("press", new Vector3(-3.2f, 1.7f, 5.2f), new Vector3(0.8f, 1.2f, 9f));
            S("conveyor", new Vector3(-14.3f, 1.8f, 7.2f), new Vector3(-4f, 0.9f, 9.5f));
            S("linestation", new Vector3(-12.3f, 1.65f, 6.9f), new Vector3(-12.55f, 1.0f, 8.0f)); S("linenear", new Vector3(-12.5f, 1.55f, 7.45f), new Vector3(-12.55f, 1.08f, 8.0f)); S("shredderstation", new Vector3(-5.6f, 1.65f, 18.9f), new Vector3(-5.95f, 1.1f, 19.95f)); S("cordstop", new Vector3(-0.2f, 1.7f, 7.6f), new Vector3(-0.45f, 1.1f, 8.4f));
            S("fanstation", new Vector3(4.1f, 1.6f, 28.6f), new Vector3(4.65f, 1.4f, 29.6f));
            S("crusherstation", new Vector3(-9.8f, 3.9f, 15.5f), new Vector3(-10.7f, 2.8f, 16.35f));
            S("crusher", new Vector3(-7.5f, 2.0f, 12.0f), new Vector3(-12.5f, 1.8f, 15.6f));
            S("furnace", new Vector3(-7.0f, 1.8f, 19.0f), new Vector3(-13f, 1.4f, 25f));
            S("shredder", new Vector3(-0.5f, 1.8f, 19.0f), new Vector3(-3.5f, -0.4f, 22f));
            S("fan", new Vector3(-1.5f, 1.7f, 24.5f), new Vector3(1.8f, 2f, 29.7f));
            S("catwalk", new Vector3(-14.8f, 6.2f, 6f), new Vector3(-5f, 2f, 20f));
            S("crosswalk", new Vector3(3.8f, 6.1f, 20.2f), new Vector3(-8f, 3.5f, 20.2f));
            S("down", new Vector3(-3.5f, 6.1f, 20.5f), new Vector3(-3.5f, -1.2f, 22.4f));
            S("pitdown", new Vector3(-13.0f, 6.1f, 20.5f), new Vector3(-13.0f, -0.2f, 22.3f));
            S("stair", new Vector3(2.5f, 1.7f, 0.9f), new Vector3(4.8f, 3f, 8f));
            S("control", new Vector3(11.9f, 6.1f, 19.0f), new Vector3(6.6f, 5.3f, 12f)); S("control2", new Vector3(7.4f, 6.1f, 17.9f), new Vector3(12.0f, 5.4f, 13.0f)); S("cameras", new Vector3(9.2f, 6.05f, 15.8f), new Vector3(9.8f, 5.6f, 19.9f)); S("office", new Vector3(10.6f, 6.15f, 13.3f), new Vector3(12.2f, 5.2f, 10.9f));
            S("controlview", new Vector3(7.6f, 6.0f, 14f), new Vector3(-6f, 2f, 14f));
            S("shop", new Vector3(6.6f, 1.7f, 9.6f), new Vector3(13f, 1.0f, 3.5f)); S("shop2", new Vector3(14.3f, 1.7f, 1.3f), new Vector3(9.5f, 1.1f, 7.5f)); S("bench", new Vector3(12.6f, 1.65f, 1.6f), new Vector3(15.6f, 1.3f, 4.2f)); S("crib", new Vector3(10.6f, 1.7f, 9.3f), new Vector3(15f, 1.1f, 8.9f));
            S("lockers", new Vector3(6.6f, 1.7f, 16.6f), new Vector3(9.8f, 1.0f, 11.4f)); S("break2", new Vector3(10.2f, 1.7f, 15.6f), new Vector3(7.4f, 1.1f, 19.6f)); S("changing", new Vector3(11.5f, 1.7f, 16.3f), new Vector3(14.6f, 1.0f, 11.4f)); S("showers", new Vector3(12.4f, 1.7f, 15.2f), new Vector3(13.8f, 1.2f, 20f)); S("wash", new Vector3(13.2f, 1.65f, 16.4f), new Vector3(11.0f, 1.2f, 18.8f));
            S("electrical", new Vector3(6.7f, 1.7f, 23.6f), new Vector3(10.4f, 1.5f, 28f)); S("aisle", new Vector3(13.3f, 1.7f, 20.9f), new Vector3(13.5f, 1.3f, 28f)); S("batteries", new Vector3(10.0f, 1.7f, 23.4f), new Vector3(7.6f, 0.9f, 20.5f));
            S("token", new Vector3(14.2f, 2.55f, 26.0f), new Vector3(15.38f, 2.5f, 26.0f));
            S("carls", new Vector3(-6f, 1.7f, 2.5f), new Vector3(-4f, 1.1f, 12));
            S("wide", new Vector3(18, 11, -18), new Vector3(-2, 2, 10));
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            floorC = K.Surface("Concrete036", 2.5f, new Color(0.5f, 0.49f, 0.47f), 0.35f, 0.95f, key: "fl_floor");
            concreteRough = K.Surface("Concrete036", 2.5f, new Color(0.62f, 0.61f, 0.58f), 0.5f, 1f, key: "fl_concrete");
            block = K.Surface("Concrete034", 2.2f, new Color(0.5f, 0.56f, 0.52f), 0.55f, 0.95f, key: "fl_block");
            blockSide = K.Surface("Concrete034", 2.2f, new Color(0.66f, 0.66f, 0.62f), 0.55f, 0.95f, key: "fl_blockside");
            // (metal from the maps reflects the dark room and goes black: cladding and paint are mostly not metal here)
            corrIn = K.Surface("CorrugatedSteel005", 2.0f, new Color(0.46f, 0.48f, 0.47f), 0.45f, 0.85f, 0.3f, key: "fl_corrin");
            corrOut = K.Surface("CorrugatedSteel005", 2.0f, new Color(0.42f, 0.46f, 0.5f), 0.45f, 0.85f, 0.3f, key: "fl_corrout");
            brick = K.Surface("Bricks105", 1.6f, new Color(0.4f, 0.34f, 0.31f), key: "fl_brick");
            roofIn = K.Surface("CorrugatedSteel005", 2.0f, new Color(0.3f, 0.3f, 0.3f), 0.5f, 0.9f, 0.3f, key: "fl_roofin");
            roofTop = K.Surface("Asphalt033", 3.0f, new Color(0.35f, 0.35f, 0.35f), key: "fl_rooftop");
            steel = K.Surface("PaintedMetal012", 1.2f, new Color(0.42f, 0.45f, 0.48f), 0.35f, 0.8f, 0.1f, key: "fl_steel");
            steelDark = K.Surface("Metal049B", 1.4f, new Color(0.27f, 0.28f, 0.3f), 0.4f, 0.8f, 0.25f, key: "fl_steeldark");
            rusty = K.Surface("Rust004", 1.2f, new Color(0.45f, 0.42f, 0.4f), 0.5f, 1f, 0.3f, key: "fl_rustdark");
            rust = K.Surface("Rust004", 1.5f, new Color(0.7f, 0.66f, 0.62f), key: "fl_rust");
            yellowPaint = K.Surface("PaintedMetal012", 1.0f, new Color(0.86f, 0.64f, 0.1f), 0.3f, 0.75f, 0.1f, key: "fl_yellow");
            machineGreen = K.Surface("Metal049B", 1.6f, new Color(0.22f, 0.36f, 0.28f), 0.35f, 0.75f, 0.1f, key: "fl_machgreen");
            machineBlue = K.Surface("Metal049B", 1.6f, new Color(0.18f, 0.31f, 0.48f), 0.35f, 0.75f, 0.1f, key: "fl_machblue");
            redPaint = K.Surface("PaintedMetal004", 0.8f, new Color(0.62f, 0.62f, 0.62f), 0.3f, 0.7f, key: "fl_red");
            greenPaint = K.Plain("fl_green", new Color(0.1f, 0.5f, 0.15f), 0.6f);
            diamond = K.Surface("DiamondPlate008A", 0.6f, new Color(0.62f, 0.62f, 0.6f), 0.35f, 0.8f, 0.55f, key: "fl_diamond");
            brushed = K.Surface("Metal009", 0.8f, new Color(0.8f, 0.8f, 0.8f), 0.25f, 0.55f, 0.4f, key: "fl_brushed");
            stainless = K.Surface("Metal053B", 1.0f, new Color(0.7f, 0.7f, 0.7f), 0.25f, 0.6f, 0.35f, key: "fl_sheet");
            rubber = K.Plain("fl_rubber", new Color(0.05f, 0.05f, 0.05f), 0.25f);
            black = K.Plain("fl_black", new Color(0.035f, 0.035f, 0.04f), 0.3f);
            white = K.Plain("fl_white", new Color(0.7f, 0.7f, 0.68f), 0.4f);
            wood = K.Plain("fl_wood", new Color(0.4f, 0.31f, 0.21f), 0.15f);
            lockerPaint = K.Plain("fl_locker", new Color(0.22f, 0.29f, 0.34f), 0.45f, 0.4f);
            deskTop = K.Plain("fl_desk", new Color(0.28f, 0.27f, 0.26f), 0.35f);
            cabinet = K.Surface("PaintedMetal012", 0.8f, new Color(0.56f, 0.58f, 0.56f), 0.35f, 0.7f, 0.1f, key: "fl_cabinet");
            panelGrey = K.Plain("fl_panel", new Color(0.18f, 0.19f, 0.2f), 0.4f, 0.3f);
            refractory = K.Surface("Bricks105", 0.9f, new Color(0.42f, 0.3f, 0.24f), key: "fl_refractory");
            coil = K.Surface("Metal053B", 0.7f, new Color(0.55f, 0.55f, 0.56f), 0.25f, 0.65f, 0.55f, key: "fl_coil");
            vinyl = K.Surface("Tiles107", 1.2f, new Color(0.5f, 0.5f, 0.48f), key: "fl_vinyl");
            ceilTile = K.Surface("OfficeCeiling001", 1.2f, new Color(0.6f, 0.58f, 0.55f), key: "fl_ceiltile");
            yard = K.Surface("Concrete046", 2.5f, new Color(0.52f, 0.52f, 0.51f), big: true, key: "fl_yard");
            asphalt = K.Surface("Asphalt031", 3.0f, new Color(0.6f, 0.6f, 0.6f), 0.45f, 1f, big: true, key: "fl_asphalt");
            gravel = K.Surface("Gravel043", 2.0f, new Color(0.5f, 0.5f, 0.5f), key: "fl_gravel");
            needles = K.Surface("Grass004", 1.2f, new Color(0.13f, 0.18f, 0.12f), 0.8f, 1f, key: "fl_needles", big: true);
            bark = K.Surface("Ground037", 1.0f, new Color(0.3f, 0.25f, 0.22f), key: "fl_bark");
            lineYellow = K.Painted(K.Plain("fl_line", new Color(0.72f, 0.56f, 0.1f), 0.35f));
            tube = K.Glow("fl_tube", new Color(0.95f, 1f, 0.97f), new Color(1.7f, 1.95f, 1.8f), bakes: false);
            tubeDead = K.Plain("fl_tubedead", new Color(0.42f, 0.42f, 0.4f), 0.6f);
            housing = K.Plain("fl_housing", new Color(0.62f, 0.62f, 0.6f), 0.45f, 0.3f);
            reflector = K.Plain("fl_reflector", new Color(0.75f, 0.75f, 0.72f), 0.8f, 0.6f);
            lens = K.Glow("fl_lens", new Color(0.95f, 1f, 0.96f), new Color(2.6f, 3.0f, 2.7f), bakes: false);
            lensDead = K.Plain("fl_lensdead", new Color(0.3f, 0.31f, 0.3f), 0.75f);
            warm = K.Glow("fl_warm", new Color(1f, 0.9f, 0.7f), new Color(2.4f, 1.7f, 0.95f), bakes: false);
            beacon = K.Glow("fl_beacon", new Color(0.8f, 0.1f, 0.06f), new Color(2.4f, 0.14f, 0.08f), bakes: true);
            ledGreen = K.Glow("fl_ledgreen", new Color(0.2f, 0.9f, 0.3f), new Color(0.5f, 2.2f, 0.6f), bakes: false);
            ledRed = K.Glow("fl_ledred", new Color(0.9f, 0.15f, 0.1f), new Color(2.2f, 0.25f, 0.15f), bakes: false);
            glass = K.GlassMat("fl_glass", new Color(0.6f, 0.66f, 0.64f, 0.1f), 0.45f);
            skyGlass = K.GlassMat("fl_skyglass", new Color(0.32f, 0.36f, 0.42f, 0.28f), 0.8f);
            weldCurtain = K.GlassMat("fl_weldcurtain", new Color(0.55f, 0.06f, 0.04f, 0.55f), 0.5f);
            molten = K.Sign("fl_molten", "molten.png", 2.6f, smooth: 0.15f);
            company = K.Sign("fl_company", "company.png", 0.05f, smooth: 0.3f);
            exitGlow = K.Sign("fl_exit", "exit.png", 1.4f, smooth: 0.4f);
            screen1 = K.Sign("fl_screen1", "screen1.png", 1.6f, smooth: 0.85f);
            screen2 = K.Sign("fl_screen2", "screen2.png", 1.6f, smooth: 0.85f);
            hazard = K.Sign("fl_hazard", "hazard.png", 0f, smooth: 0.35f);
            stencil = K.Painted(K.Sign("fl_stencil", "stencil.png", 0f, cutout: 0.35f, smooth: 0.3f));
            lockout = K.Sign("fl_lockout", "lockout.png", 0f, smooth: 0.2f);
            days = K.Sign("fl_days", "days.png", 0f, smooth: 0.4f);
            ppe = K.Sign("fl_ppe", "ppe.png", 0f, smooth: 0.4f);
            voltage = K.Sign("fl_voltage", "voltage.png", 0f, smooth: 0.4f);
            pressSign = K.Sign("fl_presssign", "press.png", 0f, smooth: 0.4f);
            crusherSign = K.Sign("fl_crushersign", "crusher.png", 0f, smooth: 0.4f);
            shredderSign = K.Sign("fl_shreddersign", "shredder.png", 0f, smooth: 0.4f);
            hotSign = K.Sign("fl_hotsign", "hot.png", 0f, smooth: 0.4f);
            fanSign = K.Sign("fl_fansign", "fan.png", 0f, smooth: 0.4f);
            oldBlood = K.DecalMat("fl_oldblood", new Color(0.07f, 0.014f, 0.01f), 0.6f, 0.3f);
            soot = K.DecalMat("fl_soot", new Color(0.03f, 0.028f, 0.026f), 0.55f, 0.5f);
            grime = K.DecalMat("fl_grime", new Color(0.08f, 0.07f, 0.055f), 0.65f, 0.8f);
        }

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();
        static float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        // ------------------------------------------------------------------ mesh helpers
        /// <summary>A quad a b c d facing `want` (turned round if it was given the other way).</summary>
        internal static void Face(MB mb, Material m, Vector3 want, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), want) >= 0f) mb.Quad(m, a, b, c, d, ua, ub, uc, ud);
            else mb.Quad(m, a, d, c, b, ua, ud, uc, ub);
        }

        /// <summary>A picture panel centred at c, facing whoever has `right` to their right.</summary>
        internal static void Panel(MB mb, Material m, Vector3 c, Vector3 right, float w, float h)
        {
            var r = right.normalized * (w * 0.5f); var u = Vector3.up * (h * 0.5f);
            mb.Picture(m, c - r - u, c - r + u, c + r + u, c + r - u);
        }
        /// <summary>A picture panel centred at c facing `n` (horizontal).</summary>
        internal static void PanelN(MB mb, Material m, Vector3 c, Vector3 n, float w, float h) => Panel(mb, m, c, Vector3.Cross(Vector3.up, -n), w, h);
        /// <summary>As PanelN, its picture repeating every `period` metres (hazard stripes).</summary>
        internal static void TiledN(MB mb, Material m, Vector3 c, Vector3 n, float w, float h, float period)
        {
            var r = Vector3.Cross(Vector3.up, -n).normalized * (w * 0.5f); var u = Vector3.up * (h * 0.5f);
            mb.Picture(m, c - r - u, c - r + u, c + r + u, c + r - u, 0, 0, w / period, h / period);
        }

        // a decal lying on a floor (up) at c, w x d metres, turned
        // (185: left out where it would hang over the casting pit or the shredder's)
        static void DirtMark(MB mb, Material m, Vector3 c, float w, float d, float yaw)
        {
            float r = 0.5f * Mathf.Sqrt(w * w + d * d);
            foreach (var (x0, x1, z0, z1) in new[] { (-14.5f, -11.5f, 20.5f, 23.5f), (-5f, -2f, 20.5f, 23.5f) }) if (c.x + r > x0 && c.x - r < x1 && c.z + r > z0 && c.z - r < z1) return;
            FloorMark(mb, m, c, w, d, yaw);
        }
        internal static void FloorMark(MB mb, Material m, Vector3 c, float w, float d, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            Vector3 a = q * V(-w / 2, 0, -d / 2), b = q * V(-w / 2, 0, d / 2), cc = q * V(w / 2, 0, d / 2), e = q * V(w / 2, 0, -d / 2);
            mb.Picture(m, c + a, c + b, c + cc, c + e);
        }
        // a flat strip on a floor from a to b (horizontal), `w` wide, its picture repeating every `period` metres along it
        internal static void Strip(MB mb, Material m, Vector3 a, Vector3 b, float w, float period)
        {
            var along = b - a; float len = along.magnitude;
            var side = Vector3.Cross(Vector3.up, along.normalized) * (w * 0.5f);
            Face(mb, m, Vector3.up, a - side, b - side, b + side, a + side, V2(0, 0), V2(len / period, 0), V2(len / period, w / period), V2(0, w / period));
        }
        // an upright band from a to b (along it), `h` high from their height, facing n; the picture repeats every `period`
        internal static void Band(MB mb, Material m, Vector3 a, Vector3 b, float h, Vector3 n, float period)
        {
            float len = (b - a).magnitude;
            var u = Vector3.up * h;
            Face(mb, m, n, a, a + u, b + u, b, V2(0, 0), V2(0, h / period), V2(len / period, h / period), V2(len / period, 0));
        }
        /// <summary>The four walls of a pit (x0..x1, z0..z1, from y0 up to y1), facing into it.</summary>
        internal static void PitWalls(MB mb, Material m, float x0, float z0, float x1, float z1, float y0, float y1)
        {
            float t = K.TileOf(m);
            Face(mb, m, Vector3.forward, V(x0, y0, z0), V(x0, y1, z0), V(x1, y1, z0), V(x1, y0, z0), V2(x0 / t, y0 / t), V2(x0 / t, y1 / t), V2(x1 / t, y1 / t), V2(x1 / t, y0 / t));
            Face(mb, m, Vector3.back, V(x0, y0, z1), V(x0, y1, z1), V(x1, y1, z1), V(x1, y0, z1), V2(x0 / t, y0 / t), V2(x0 / t, y1 / t), V2(x1 / t, y1 / t), V2(x1 / t, y0 / t));
            Face(mb, m, Vector3.right, V(x0, y0, z0), V(x0, y1, z0), V(x0, y1, z1), V(x0, y0, z1), V2(z0 / t, y0 / t), V2(z0 / t, y1 / t), V2(z1 / t, y1 / t), V2(z1 / t, y0 / t));
            Face(mb, m, Vector3.left, V(x1, y0, z0), V(x1, y1, z0), V(x1, y1, z1), V(x1, y0, z1), V2(z0 / t, y0 / t), V2(z0 / t, y1 / t), V2(z1 / t, y1 / t), V2(z1 / t, y0 / t));
        }

        internal static GameObject Blocker(string name, Vector3 mn, Vector3 mx, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = (mn + mx) * 0.5f;
            go.layer = 2;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(Mathf.Abs(mx.x - mn.x), Mathf.Abs(mx.y - mn.y), Mathf.Abs(mx.z - mn.z));
            return go;
        }

        // an empty that tells the game where something is
        internal static Transform Marker(string name, Vector3 at, Transform parent, Quaternion? rot = null)
        {
            var m = new GameObject(name);
            m.transform.SetParent(parent, false);
            m.transform.position = at;
            m.transform.rotation = rot ?? Quaternion.identity;
            return m.transform;
        }

        /// <summary>A box of `size` centred at `c`, turned by `q` (local uv), one material or one a face (+x -x +y -y +z -z, null = left out).</summary>
        internal static void BoxQ(MB mb, Vector3 c, Vector3 size, Quaternion q, Material m) => BoxQ(mb, c, size, q, m, m, m, m, m, m);
        internal static void BoxQ(MB mb, Vector3 c, Vector3 size, Quaternion q, Material px, Material nx, Material py, Material ny, Material pz, Material nz)
        {
            int o = mb.V.Count;
            mb.Box(-size * 0.5f, size * 0.5f, px, nx, py, ny, pz, nz);
            for (int i = o; i < mb.V.Count; i++) { mb.V[i] = q * mb.V[i] + c; mb.N[i] = q * mb.N[i]; }
        }

        /// <summary>A square bar from a to b, `t` thick.</summary>
        internal static void Strut(MB mb, Material m, Vector3 a, Vector3 b, float t)
        {
            var d = b - a; float len = d.magnitude;
            if (len < 1e-4f) return;
            var up = Mathf.Abs(d.y / len) > 0.95f ? Vector3.right : Vector3.up;
            BoxQ(mb, (a + b) * 0.5f, V(t, t, len), Quaternion.LookRotation(d, up), m);
        }

        /// <summary>A tube facing in (the hole through a coil).</summary>
        internal static void TubeIn(MB mb, Material m, IList<Vector3> pts, float r, int seg)
        {
            var tr = mb.Sub(m);
            int t0 = tr.Count, v0 = mb.V.Count;
            mb.Tube(m, pts, r, seg);
            for (int i = v0; i < mb.V.Count; i++) mb.N[i] = -mb.N[i];
            for (int i = t0; i + 2 < tr.Count; i += 3) (tr[i + 1], tr[i + 2]) = (tr[i + 2], tr[i + 1]);
        }

        /// <summary>A disc (or a ring from rIn out) at c facing n (end caps of lying cylinders).</summary>
        internal static void CapDisc(MB mb, Material m, Vector3 c, Vector3 n, float r, int seg, float rIn = 0f)
        {
            n.Normalize();
            var a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var b = Vector3.Cross(n, a);
            var tr = mb.Sub(m);
            int o = mb.V.Count;
            for (int i = 0; i <= seg; i++)
            {
                float t = i * 2 * Mathf.PI / seg;
                var d = a * Mathf.Cos(t) + b * Mathf.Sin(t);
                mb.V.Add(c + d * r); mb.N.Add(n); mb.U.Add(V2(0.5f + 0.5f * Mathf.Cos(t), 0.5f + 0.5f * Mathf.Sin(t)));
                mb.V.Add(c + d * rIn); mb.N.Add(n); mb.U.Add(V2(0.5f + 0.5f * Mathf.Cos(t) * rIn / r, 0.5f + 0.5f * Mathf.Sin(t) * rIn / r));
            }
            for (int i = 0; i < seg; i++)
            {
                int p0 = o + i * 2, p1 = p0 + 2;
                tr.Add(p0); tr.Add(p1); tr.Add(p1 + 1);
                tr.Add(p0); tr.Add(p1 + 1); tr.Add(p0 + 1);
            }
        }

        /// <summary>A lathe round the up axis at c: profile (radius, height) from its bottom up faces out (and in too if `both`).</summary>
        internal static void Lathe(MB mb, Material m, Vector3 c, (float r, float y)[] prof, int seg, bool both = false, Material inner = null)
        {
            float t = K.TileOf(m);
            for (int pass = 0; pass < (both ? 2 : 1); pass++)
            {
                var mat = pass == 0 ? m : (inner ?? m);
                var tr = mb.Sub(mat);
                int o = mb.V.Count;
                float along = 0f;
                for (int j = 0; j < prof.Length; j++)
                {
                    if (j > 0) along += new Vector2(prof[j].r - prof[j - 1].r, prof[j].y - prof[j - 1].y).magnitude;
                    var dj = j == 0 ? new Vector2(prof[1].r - prof[0].r, prof[1].y - prof[0].y)
                        : j == prof.Length - 1 ? new Vector2(prof[j].r - prof[j - 1].r, prof[j].y - prof[j - 1].y)
                        : new Vector2(prof[j + 1].r - prof[j - 1].r, prof[j + 1].y - prof[j - 1].y);
                    var pn = new Vector2(dj.y, -dj.x).normalized;
                    if (pass == 1) pn = -pn;
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = i * 2 * Mathf.PI / seg;
                        var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        mb.V.Add(c + dir * prof[j].r + Vector3.up * prof[j].y);
                        mb.N.Add((dir * pn.x + Vector3.up * pn.y).normalized);
                        mb.U.Add(V2(i * 2 * Mathf.PI * Mathf.Max(prof[j].r, 0.05f) / seg / t, along / t));
                    }
                }
                for (int j = 0; j < prof.Length - 1; j++)
                    for (int i = 0; i < seg; i++)
                    {
                        int a = o + j * (seg + 1) + i, b = a + seg + 1;
                        if (pass == 0) { tr.Add(a); tr.Add(b); tr.Add(a + 1); tr.Add(a + 1); tr.Add(b); tr.Add(b + 1); }
                        else { tr.Add(a); tr.Add(a + 1); tr.Add(b); tr.Add(a + 1); tr.Add(b + 1); tr.Add(b); }
                    }
            }
        }

        /// <summary>A lying cylinder from a to b (radius r), with end caps (rings round a hole of rIn if that's given).</summary>
        // a round clock on a wall (Poly Haven's wall_clock model draws nothing but its shadow: a dark blot)
        internal static void Clock(MB m, Vector3 at, Vector3 n, float r, Material rim, Material face)
        {
            Drum(m, rim, at, at + n * 0.035f, r, 28, face); CapDisc(m, rim, at + n * 0.038f, n, r, 28, r * 0.9f);
            void Bar(float deg, float from, float to, float w, float h) { var q = Quaternion.LookRotation(n, Vector3.up) * Quaternion.Euler(0, 0, deg); BoxQ(m, at + n * h + q * V(0, (from + to) * 0.5f * r, 0), V(w, (to - from) * r, 0.002f), q, rim); }
            for (int i = 0; i < 12; i++) Bar(i * 30f, 0.72f, 0.86f, i % 3 == 0 ? 0.010f : 0.005f, 0.0365f);
            Bar(-110f, -0.1f, 0.5f, 0.011f, 0.0385f); Bar(120f, -0.12f, 0.74f, 0.008f, 0.0405f);
        }
        internal static void Drum(MB mb, Material m, Vector3 a, Vector3 b, float r, int seg = 16, Material cap = null, float rIn = 0f)
        {
            mb.Tube(m, new[] { a, b }, r, seg);
            var d = (b - a).normalized;
            CapDisc(mb, cap ?? m, a, -d, r, seg, rIn);
            CapDisc(mb, cap ?? m, b, d, r, seg, rIn);
            if (rIn > 0f) TubeIn(mb, m, new[] { a, b }, rIn, seg);
        }

        /// <summary>
        /// A wall along x (thickness t0..t1 in z) or along z (thickness in x), from s0 to s1, from y0 up to h, with holes (a..b along it, bottom..top).
        /// Below `split` its faces are lowNeg / lowPos (the side towards -z / -x, towards +z / +x), above it upNeg / upPos; jambs and tops `edge`.
        /// </summary>
        internal static void Wall(MB mb, bool alongX, float t0, float t1, float s0, float s1, float y0, float h, float split,
            Material lowNeg, Material lowPos, Material upNeg, Material upPos, Material edge, params (float a, float b, float bot, float top)[] holes)
        {
            void Box(float a, float b, float ya, float yb, bool low, bool topShown, bool botShown)
            {
                if (b - a < 1e-3f || yb - ya < 1e-3f) return;
                var neg = low ? lowNeg : upNeg; var pos = low ? lowPos : upPos;
                var tp = topShown ? edge : null; var bt = botShown ? edge : null;
                if (alongX) mb.Box(V(a, ya, t0), V(b, yb, t1), edge, edge, tp, bt, pos, neg);
                else mb.Box(V(t0, ya, a), V(t1, yb, b), pos, neg, tp, bt, edge, edge);
            }
            void Piece(float a, float b, float ya, float yb)
            {
                if (ya < split && yb > split) { Box(a, b, ya, split, true, false, ya > y0 + 1e-3f); Box(a, b, split, yb, false, true, false); }
                else Box(a, b, ya, yb, yb <= split + 1e-3f, true, ya > y0 + 1e-3f);
            }
            float s = s0;
            foreach (var o in holes.OrderBy(o => o.a))
            {
                Piece(s, o.a, y0, h);
                Piece(o.a, o.b, o.top, h);
                if (o.bot > y0 + 1e-3f) Piece(o.a, o.b, y0, o.bot);
                s = o.b;
            }
            Piece(s, s1, y0, h);
        }

        /// <summary>
        /// A railing along `pts` (on its walking surface), `h` high: posts (every ~1.5 m and at each end), top and middle rails, a toe board.
        /// `gaps`: (from, to) metres along the whole run left open. Put the MB with Col.Mesh: what stops bodies is what is drawn.
        /// </summary>
        static void Railing(MB mb, IList<Vector3> pts, float h = 1.1f, params (float a, float b)[] gaps)
        {
            float at = 0f;
            bool Open(float d) { foreach (var g in gaps) if (d > g.a && d < g.b) return true; return false; }
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float len = (b - a).magnitude;
                var dir = (b - a) / len;
                var cuts = new List<float> { 0f, len };
                foreach (var g in gaps) { if (g.a - at > 0f && g.a - at < len) cuts.Add(g.a - at); if (g.b - at > 0f && g.b - at < len) cuts.Add(g.b - at); }
                cuts.Sort();
                var side = Vector3.Cross(Vector3.up, dir);
                var th = V(Mathf.Abs(side.x), 0, Mathf.Abs(side.z)) * 0.005f;
                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    float u0 = cuts[k], u1 = cuts[k + 1];
                    if (u1 - u0 < 0.05f || Open(at + (u0 + u1) * 0.5f)) continue;
                    Vector3 p0 = a + dir * u0, p1 = a + dir * u1;
                    int posts = Mathf.Max(1, Mathf.CeilToInt((u1 - u0) / 1.5f));
                    for (int q = 0; q <= posts; q++)
                    {
                        var p = Vector3.Lerp(p0, p1, q / (float)posts);
                        mb.Box(p + V(-0.025f, 0, -0.025f), p + V(0.025f, h, 0.025f), yellowPaint);
                    }
                    mb.Tube(yellowPaint, new[] { p0 + Vector3.up * h, p1 + Vector3.up * h }, 0.024f, 8);
                    mb.Tube(yellowPaint, new[] { p0 + Vector3.up * (h * 0.52f), p1 + Vector3.up * (h * 0.52f) }, 0.018f, 6);
                    mb.Box(Vector3.Min(p0, p1) - th, Vector3.Max(p0, p1) + th + Vector3.up * 0.1f, yellowPaint);
                }
                at += len;
            }
        }

        /// <summary>
        /// A closed steel stair: the middle of its top edge at `top` (on the deck it reaches), climbing along `dir`, `height` high, `width` wide:
        /// steps of ~0.18 m (the player's CharacterController walks them), diamond plate treads, stringers, handrails. Its own mesh collider.
        /// </summary>
        static void Stair(Transform parent, string name, Vector3 top, Vector3 dir, float width, float height, bool railL = true, bool railR = true)
        {
            dir.y = 0f; dir.Normalize();
            int n = Mathf.Max(2, Mathf.CeilToInt(height / 0.18f));
            float rise = height / n, go = 0.3f, run = go * n;
            var foot = top - dir * run - Vector3.up * height;
            var side = Vector3.Cross(Vector3.up, dir) * (width * 0.5f);
            var mb = new MB(K);
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < n; i++)
            {
                // the step: a block one rise high under its tread (local +z = along dir, so -z is its riser)
                var c = foot + dir * (go * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f));
                BoxQ(mb, c, V(width, rise, go), q, steelDark, steelDark, diamond, steelDark, steelDark, steelDark);
            }
            // stringers: sloping channels along both sides
            float len = Mathf.Sqrt(run * run + height * height);
            float pitch = -Mathf.Atan2(height, run) * Mathf.Rad2Deg;
            foreach (var s in new[] { -1f, 1f })
            {
                var o = side * (s * 1.02f);
                var mid = (foot + top) * 0.5f + o - Vector3.up * 0.06f;
                BoxQ(mb, mid, V(0.05f, 0.3f, len + 0.1f), q * Quaternion.Euler(pitch, 0, 0), steelDark);
                if ((s < 0 && railL) || (s > 0 && railR))
                {
                    var a = foot + o + Vector3.up * 0.95f; var b = top + o + Vector3.up * 0.95f;
                    mb.Tube(yellowPaint, new[] { a, b }, 0.022f, 8);
                    for (int k = 0; k <= 4; k++)
                    {
                        var p = Vector3.Lerp(foot, top, k / 4f) + o;
                        mb.Box(p + V(-0.022f, 0, -0.022f), p + V(0.022f, 0.95f, 0.022f), yellowPaint);
                    }
                }
            }
            K.Put(name, mb, (foot + top) * 0.5f, parent, MapKit.Col.Mesh, 0.8f);
        }

        static void Pallet(Transform parent, Vector3 at, float yaw)
        {
            var p = new MB(K);
            for (int i = 0; i < 5; i++) p.Box(V(-0.6f, 0.11f, -0.5f + i * 0.235f), V(0.6f, 0.14f, -0.5f + i * 0.235f + 0.1f), wood);
            foreach (var x in new[] { -0.55f, 0f, 0.55f }) p.Box(V(x - 0.05f, 0, -0.5f), V(x + 0.05f, 0.11f, 0.5f), wood);
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < p.V.Count; i++) { p.V[i] = q * p.V[i] + at; p.N[i] = q * p.N[i]; }
            K.Put("Pallet", p, at, parent, MapKit.Col.Box, 1f);
        }

        // a steel coil lying on two timbers, its axis along x (else z)
        static void Coil(MB mb, Vector3 at, float r, float w, bool axisX)
        {
            var ax = axisX ? Vector3.right : Vector3.forward;
            var sd = axisX ? Vector3.forward : Vector3.right;
            const float tb = 0.18f;
            var c = at + Vector3.up * (tb + 0.8f * r);
            Drum(mb, coil, c - ax * (w / 2), c + ax * (w / 2), r, 24, coil, r * 0.38f);
            foreach (var s in new[] { -1f, 1f })
            {
                var m0 = at + sd * (s * 0.6f * r);
                var half = ax * (w / 2 + 0.06f) + sd * 0.07f;
                mb.Box(m0 - half, m0 + half + Vector3.up * tb, wood);
            }
            var strap = Enumerable.Range(0, 25).Select(i => { float a = i * 2 * Mathf.PI / 24; return c + (axisX ? V(0, Mathf.Cos(a), Mathf.Sin(a)) : V(Mathf.Cos(a), Mathf.Sin(a), 0)) * (r + 0.004f); }).ToList();
            mb.Tube(black, strap, 0.006f, 4);
        }

        // ------------------------------------------------------------------ the yard
        static void Yard()
        {
            var y = new GameObject("Yard").transform; y.SetParent(K.Root, false);
            void Slab(string name, float x0, float z0, float x1, float z1, float top, Material m, float chunk)
            {
                int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / chunk)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / chunk));
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        float a0 = Mathf.Lerp(x0, x1, i / (float)nx), a1 = Mathf.Lerp(x0, x1, (i + 1) / (float)nx);
                        float b0 = Mathf.Lerp(z0, z1, j / (float)nz), b1 = Mathf.Lerp(z0, z1, (j + 1) / (float)nz);
                        var mb = new MB(K);
                        mb.Box(V(a0, top - 0.3f, b0), V(a1, top, b1), null, null, m, null, null, null);
                        var go = K.Put($"{name} {i},{j}", mb, V((a0 + a1) * 0.5f, top, (b0 + b1) * 0.5f), y, MapKit.Col.None, 1f, shadows: false);
                        var bc = go.AddComponent<BoxCollider>();
                        bc.center = V(0, -0.15f, 0); bc.size = V(a1 - a0, 0.3f, b1 - b0);
                    }
            }
            Slab("Yard", -22, -14, 22, 0, 0f, yard, 7.5f);
            Slab("Road", -60, -30, 60, -14, -0.02f, asphalt, 20f);
            Slab("Gravel W", -60, -14, -22, 42, -0.01f, gravel, 19f);
            Slab("Gravel E", 22, -14, 60, 42, -0.01f, gravel, 19f);
            Slab("Gravel N", -22, 30, 22, 42, -0.01f, gravel, 22f);
            Slab("Side W", -22, 0, -16, 30, -0.005f, gravel, 7.5f);
            Slab("Side E", 16, 0, 22, 30, -0.005f, gravel, 7.5f);
            // steel coils on timbers along the west side, a stack of blanks on pallets, drums
            var cl = new MB(K);
            Coil(cl, V(-19.5f, 0, -3.2f), 0.72f, 1.2f, true);
            Coil(cl, V(-19.5f, 0, -5.4f), 0.68f, 1.1f, true);
            Coil(cl, V(-19.5f, 0, -7.6f), 0.75f, 1.25f, true);
            Coil(cl, V(-17.3f, 0, -4.3f), 0.6f, 1.0f, false);
            K.Put("Coils", cl, V(-19, 0.7f, -5), y, MapKit.Col.Mesh, 1.5f);
            Pallet(y, V(-14.2f, 0f, -2.5f), 5f);
            Pallet(y, V(-14.0f, 0.14f, -2.48f), 9f);
            var bl = new MB(K);
            for (int i = 0; i < 9; i++) bl.Box(V(-14.65f + R() * 0.04f, 0.28f + i * 0.014f, -2.9f + R() * 0.04f), V(-13.45f, 0.29f + i * 0.014f, -2.05f), stainless);
            K.Put("Blanks", bl, V(-14, 0.35f, -2.5f), y, MapKit.Col.Box, 1f);
            K.Model("Barrel_01", V(-16.3f, 0, -0.9f), 0, 0.9f, y, MapKit.Col.Box);
            K.Model("Barrel_01", V(-17.0f, 0, -1.3f), 60, 0.9f, y, MapKit.Col.Box);
            K.Model("Barrel_01", V(-16.6f, 0, -2.0f), 130, 0.9f, y, MapKit.Col.Box);
            // a skip of scrap, a parked car, barriers, a hydrant, a manhole
            var sk = new MB(K);
            sk.Box(V(4.2f, 0.12f, -3.2f), V(7.4f, 1.25f, -1.3f), machineGreen);
            sk.Box(V(4.15f, 1.18f, -3.25f), V(7.45f, 1.28f, -1.25f), steelDark);
            for (int i = 0; i < 9; i++) BoxQ(sk, V(R(4.6f, 7.0f), R(1.3f, 1.5f), R(-2.9f, -1.6f)), V(R(0.3f, 1.1f), 0.02f, R(0.2f, 0.6f)), Quaternion.Euler(R(-25, 25), R(0, 180), R(-25, 25)), i % 2 == 0 ? rusty : stainless);
            foreach (var x in new[] { 4.4f, 7.2f }) foreach (var z in new[] { -3.0f, -1.5f }) sk.Cyl(rubber, V(x, 0, z), 0.07f, 0.12f, 8, true);
            K.Put("Skip", sk, V(5.8f, 0.7f, -2.2f), y, MapKit.Col.Mesh, 2f);
            K.Model("covered_car", V(12.5f, 0, -7.5f), 75, 1.45f, y, MapKit.Col.Box);
            foreach (var x in new[] { -8f, -4.5f, 9f, 12.5f }) K.Model("concrete_road_barrier", V(x, 0, -12.6f), 0, 0.8f, y, MapKit.Col.Box);
            K.Model("fire_hydrant", V(-1.0f, 0, -0.9f), 20, 0.75f, y, MapKit.Col.Box, keep: "fire_hydrant");
            K.Model("water_manhole_cover", V(-3.5f, 0, -7.5f), 0f, 0f, y, MapKit.Col.None, 1f);
            K.Model("trashbag", V(7.9f, 0, -1.1f), 30, 0.5f, y, MapKit.Col.Box);
            K.Model("old_tyre", V(-11.8f, 0, -9.5f), 20, 0.62f, y, MapKit.Col.Box);
            K.Model("utility_box_01", V(14.4f, 0, -0.35f), 180, 1.4f, y, MapKit.Col.Box);
            // the flood light poles at the yard's corners
            var fp = new MB(K);
            foreach (var px in new[] { -16.5f, 17.5f })
            {
                fp.Cyl(steelDark, V(px, 0, -9.5f), 0.1f, 8.2f, 10, true);
                fp.Box(V(px - 0.5f, 8.0f, -9.6f), V(px + 0.5f, 8.08f, -9.4f), steelDark);
                foreach (var dx in new[] { -0.4f, 0.4f }) BoxQ(fp, V(px + dx, 7.9f, -9.35f), V(0.36f, 0.28f, 0.14f), Quaternion.Euler(-35f, px < 0 ? 25f : -25f, 0), housing);
            }
            K.Put("Flood poles", fp, V(0, 4, -9.5f), y, MapKit.Col.Mesh, 0.3f);
            // a low fence along the road, the gate open
            var f = new MB(K);
            for (float x = -21.5f; x <= 21.6f; x += 2.5f)
            {
                if (x > -13.5f && x < -1.5f) continue;
                f.Cyl(rust, V(x, 0, -13.6f), 0.04f, 1.9f, 8, true);
            }
            foreach (var hy in new[] { 0.3f, 1.85f })
            {
                f.Tube(rust, new[] { V(-21.5f, hy, -13.6f), V(-14f, hy, -13.6f) }, 0.025f, 6);
                f.Tube(rust, new[] { V(-1f, hy, -13.6f), V(21.6f, hy, -13.6f) }, 0.025f, 6);
            }
            K.Put("Fence", f, V(0, 1, -13.6f), y, MapKit.Col.Mesh, 0.3f);
            // painted bays by the car
            var pt = new MB(K);
            for (int i = 0; i < 4; i++) Strip(pt, lineYellow, V(8.5f + i * 2.6f, 0.004f, -5.2f), V(8.5f + i * 2.6f, 0.004f, -10.2f), 0.1f, 1f);
            K.Put("Yard paint", pt, V(12f, 0, -7.7f), y, MapKit.Col.None, 0.5f, shadows: false);
            // oil and soot on the yard
            var st = new MB(K);
            for (int i = 0; i < 12; i++) FloorMark(st, grime, V(R(-16, 14), 0.004f, R(-12, -1)), 0.8f + 1.6f * R(), 0.6f + 1.2f * R(), 360 * R());
            K.Put("Yard stains", st, V(0, 0, -6), y, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the shell: floors, walls, roof, the side bay's ceilings and the floor above
        static void Shell()
        {
            var s = new GameObject("Building").transform; s.SetParent(K.Root, false);
            // the hall's floor round the two pits (x -14.5..-11.5 and -5..-2, z 20.5..23.5), the side bay's
            var fl = new MB(K);
            void Slab(float x0, float z0, float x1, float z1, Material top) => fl.Box(V(x0, -0.3f, z0), V(x1, FL, z1), null, null, top, null, null, null);
            Slab(HX0, HZ0, HX1, 20.5f, floorC);
            Slab(HX0, 20.5f, -14.5f, 23.5f, floorC); Slab(-11.5f, 20.5f, -5f, 23.5f, floorC); Slab(-2f, 20.5f, HX1, 23.5f, floorC);
            Slab(HX0, 23.5f, HX1, HZ1, floorC);
            Slab(PX1, HZ0, 15.75f, 10.5f, concreteRough);
            Slab(PX1, 10.5f, 15.75f, 20.25f, vinyl);
            Slab(PX1, 20.25f, 15.75f, HZ1, concreteRough);
            // doorways' sills (the floor through the walls)
            fl.Box(V(-12f, 0, 0), V(-7f, FL, 0.25f), null, null, floorC, null, null, concreteRough);
            fl.Box(V(1.5f, 0, 0), V(2.5f, FL, 0.25f), null, null, floorC, null, null, concreteRough);
            fl.Box(V(PX, 0, 7f), V(PX1, FL, 10f), null, null, floorC, null, null, null);
            fl.Box(V(PX, 0, 14f), V(PX1, FL, 15f), null, null, floorC, null, null, null);
            fl.Box(V(PX, 0, 24f), V(PX1, FL, 25f), null, null, floorC, null, null, null);
            K.Put("Floor", fl, V(0, 0, 15), s, MapKit.Col.Mesh, 1.2f, shadows: false);
            // outside walls: brick to 2.4 m, corrugated steel above; inside painted block to 2.4 m, corrugated above (the side bay painted all the way)
            var w = new MB(K);
            // front (z 0..0.25): the hall's part (roller door x -12..-7, door x 1.5..2.5), the side bay's (its shutter x 9..12, down)
            Wall(w, true, 0f, 0.25f, HX0, PX1, 0f, ROOF, 2.4f, brick, block, corrOut, corrIn, block, (-12f, -7f, 0f, 5.0f), (1.5f, 2.5f, 0f, 2.25f));
            Wall(w, true, 0f, 0.25f, PX1, 15.75f, 0f, UF, 2.4f, brick, blockSide, corrOut, blockSide, blockSide, (9f, 12f, 0f, 3.2f));
            // west (x -16..-15.75): clerestory windows between the columns
            Wall(w, false, -16f, HX0, 0f, 30f, 0f, ROOF, 2.4f, brick, block, corrOut, corrIn, corrIn, (5.5f, 10.5f, 6.2f, 8.2f), (13.5f, 18.5f, 6.2f, 8.2f), (21.5f, 26.5f, 6.2f, 8.2f));
            // east (x 15.75..16)
            Wall(w, false, 15.75f, 16f, 0f, 30f, 0f, UF, 2.4f, blockSide, brick, blockSide, corrOut, blockSide);
            // north (z 29.75..30): the hall's part (the fan's duct x 0.4..3.2, windows), the side bay's
            Wall(w, true, HZ1, 30f, HX0, PX1, 0f, ROOF, 2.4f, block, brick, corrIn, corrOut, block, (-14.5f, -10.5f, 6.2f, 8.2f), (-9f, -5f, 6.2f, 8.2f), (-3.5f, -0.5f, 6.2f, 8.2f), (0.4f, 3.2f, 0.6f, 3.4f));
            Wall(w, true, HZ1, 30f, PX1, 15.75f, 0f, UF, 2.4f, blockSide, brick, blockSide, corrOut, blockSide);
            // the wall between the hall and the side bay (x 5.75..6): below the side bay's roof (the shop's opening, two doors) ...
            Wall(w, false, PX, PX1, HZ0, HZ1, 0f, UF, 2.4f, block, blockSide, corrIn, blockSide, blockSide, (7f, 10f, 0f, 3.2f), (14f, 15f, 0f, 2.2f), (24f, 25f, 0f, 2.2f));
            // ... and above it: outside the side bay's roof but for the control room (its windows z 11..17.5, its door z 18.5..19.5)
            Wall(w, false, PX, PX1, HZ0, 10f, UF, ROOF, UF, corrIn, corrOut, corrIn, corrOut, corrIn);
            Wall(w, false, PX, PX1, 10f, 20f, UF, ROOF, CRT, corrIn, blockSide, corrIn, corrOut, blockSide, (11f, 17.5f, 5.4f, 6.9f), (18.5f, 19.5f, UF, 6.6f));
            Wall(w, false, PX, PX1, 20f, HZ1, UF, ROOF, UF, corrIn, corrOut, corrIn, corrOut, corrIn);
            K.Put("Outer walls", w, V(0, 3f, 15), s, MapKit.Col.Mesh, 1.0f);
            // the side bay's rooms: walls between them, their ceilings (the slab 4.1..4.5: the control room's floor on top of it, the roof elsewhere)
            var iw = new MB(K);
            Wall(iw, true, 10.5f, 10.75f, PX1, 15.75f, 0f, SB, 3f, blockSide, blockSide, blockSide, blockSide, blockSide);
            Wall(iw, true, 20f, 20.25f, PX1, 15.75f, 0f, SB, 3f, blockSide, blockSide, blockSide, blockSide, blockSide);
            iw.Box(V(PX1, SB, HZ0), V(15.75f, UF, 10f), null, null, roofTop, roofIn, null, null);
            iw.Box(V(PX1, SB, 10f), V(13f, UF, 20f), null, null, vinyl, ceilTile, null, null);
            iw.Box(V(13f, SB, 10f), V(15.75f, UF, 20f), null, null, roofTop, ceilTile, null, null);
            iw.Box(V(PX1, SB, 20f), V(15.75f, UF, HZ1), null, null, roofTop, roofIn, null, null);
            // a parapet round the side bay's roof
            iw.Box(V(PX1, UF, -0.05f), V(16.05f, UF + 0.35f, 0.25f), steelDark, null, steelDark, steelDark, steelDark, steelDark);
            iw.Box(V(15.75f, UF, 0.25f), V(16.05f, UF + 0.35f, 29.75f), steelDark, steelDark, steelDark, steelDark, null, null);
            iw.Box(V(PX1, UF, 29.75f), V(16.05f, UF + 0.35f, 30.05f), steelDark, null, steelDark, steelDark, steelDark, steelDark);
            K.Put("Side bay", iw, V(11f, 2.5f, 15), s, MapKit.Col.Mesh, 1.0f);
            // the control room's box on the side bay's roof (x 6..13.25, z 9.75..20.25, up to 7.6)
            var cr = new MB(K);
            Wall(cr, true, 9.75f, 10f, PX1, 13.25f, UF, CRT, CRT, corrOut, blockSide, corrOut, blockSide, corrOut);
            Wall(cr, true, 20f, 20.25f, PX1, 13.25f, UF, CRT, CRT, blockSide, corrOut, blockSide, corrOut, corrOut);
            Wall(cr, false, 13f, 13.25f, 10f, 20f, UF, CRT, CRT, blockSide, corrOut, blockSide, corrOut, corrOut);
            cr.Box(V(PX1, CRH, 9.75f), V(13.25f, CRT, 20.25f), corrOut, null, roofTop, ceilTile, corrOut, corrOut);
            K.Put("Control room shell", cr, V(9.6f, 6f, 15f), s, MapKit.Col.Mesh, 1.2f);
            // the hall's roof (9..9.4) with three skylights (z 7..8.5, 15..16.5, 23..24.5, x -14..4)
            var rf = new MB(K);
            float[] zs = { 0f, 7f, 8.5f, 15f, 16.5f, 23f, 24.5f, 30f };
            for (int i = 0; i + 1 < zs.Length; i++)
            {
                if (i % 2 == 0) rf.Box(V(-16f, HH, zs[i]), V(PX1, ROOF, zs[i + 1]), null, null, roofTop, roofIn, i + 2 < zs.Length ? steelDark : null, i > 0 ? steelDark : null);
                else
                {
                    rf.Box(V(-16f, HH, zs[i]), V(-14f, ROOF, zs[i + 1]), steelDark, null, roofTop, roofIn, null, null);
                    rf.Box(V(4f, HH, zs[i]), V(PX1, ROOF, zs[i + 1]), null, steelDark, roofTop, roofIn, null, null);
                }
            }
            // a parapet along its edges
            rf.Box(V(-16.05f, ROOF, -0.05f), V(PX1, ROOF + 0.4f, 0.25f), null, null, steelDark, null, steelDark, steelDark);
            rf.Box(V(-16.05f, ROOF, -0.05f), V(-15.75f, ROOF + 0.4f, 30.05f), steelDark, steelDark, steelDark, null, null, null);
            rf.Box(V(-16.05f, ROOF, 29.75f), V(PX1, ROOF + 0.4f, 30.05f), null, null, steelDark, null, steelDark, steelDark);
            K.Put("Roof", rf, V(-5f, HH, 15), s, MapKit.Col.Mesh, 0.7f);
            // glass in the skylights and the clerestory windows, bars between the panes
            var sg = new MB(K);
            foreach (var (a, b) in new[] { (7f, 8.5f), (15f, 16.5f), (23f, 24.5f) })
                sg.Quad(skyGlass, V(-14f, HH + 0.02f, a), V(-14f, HH + 0.02f, b), V(4f, HH + 0.02f, b), V(4f, HH + 0.02f, a), V2(0, 0), V2(0, 1), V2(4, 1), V2(4, 0));
            foreach (var (a, b) in new[] { (5.5f, 10.5f), (13.5f, 18.5f), (21.5f, 26.5f) })
                sg.Quad(skyGlass, V(-15.88f, 6.2f, b), V(-15.88f, 8.2f, b), V(-15.88f, 8.2f, a), V(-15.88f, 6.2f, a), V2(0, 0), V2(0, 1), V2(2, 1), V2(2, 0));
            foreach (var (a, b) in new[] { (-14.5f, -10.5f), (-9f, -5f), (-3.5f, -0.5f) })
                sg.Quad(skyGlass, V(a, 6.2f, 29.88f), V(a, 8.2f, 29.88f), V(b, 8.2f, 29.88f), V(b, 6.2f, 29.88f), V2(0, 0), V2(0, 1), V2(2, 1), V2(2, 0));
            K.Put("Skylight glass", sg, V(-5f, 8f, 15), s, MapKit.Col.None, 1f, shadows: false, baked: false);
            var mu = new MB(K);
            foreach (var (a, b) in new[] { (5.5f, 10.5f), (13.5f, 18.5f), (21.5f, 26.5f) })
                for (float z = a + 1.25f; z < b - 0.1f; z += 1.25f) mu.Box(V(-15.95f, 6.2f, z - 0.03f), V(-15.8f, 8.2f, z + 0.03f), steelDark);
            foreach (var (a, b) in new[] { (-14.5f, -10.5f), (-9f, -5f), (-3.5f, -0.5f) })
                for (float x = a + 1f; x < b - 0.1f; x += 1f) mu.Box(V(x - 0.03f, 6.2f, 29.8f), V(x + 0.03f, 8.2f, 29.95f), steelDark);
            for (float x = -12f; x < 4f; x += 3f)
                foreach (var (a, b) in new[] { (7f, 8.5f), (15f, 16.5f), (23f, 24.5f) }) mu.Box(V(x - 0.04f, HH - 0.06f, a), V(x + 0.04f, HH, b), steelDark);
            K.Put("Window bars", mu, V(-5f, 7.2f, 20), s, MapKit.Col.None, 0.4f);
            // the roller door rolled up outside, its guides, the door (open against the wall), the side bay's shutter (down), the back doors (shut)
            var o = new MB(K);
            o.Box(V(-12.3f, 5.0f, -0.6f), V(-6.7f, 5.65f, 0f), rust);
            o.Box(V(-12.15f, 0f, -0.1f), V(-12f, 5.0f, 0f), rust);
            o.Box(V(-7f, 0f, -0.1f), V(-6.85f, 5.0f, 0f), rust);
            o.Box(V(1.5f, 0f, -0.92f), V(1.55f, 2.2f, -0.02f), steel);
            o.Box(V(1.42f, 0f, -0.06f), V(1.5f, 2.25f, 0.0f), steelDark);
            o.Box(V(2.5f, 0f, -0.06f), V(2.58f, 2.25f, 0.0f), steelDark);
            o.Box(V(1.42f, 2.25f, -0.06f), V(2.58f, 2.33f, 0.0f), steelDark);
            o.Box(V(9f, 0f, 0.05f), V(12f, 3.2f, 0.2f), corrOut);
            o.Box(V(8.85f, 3.2f, -0.45f), V(12.15f, 3.7f, 0.0f), rust);
            foreach (var (x0, x1) in new[] { (-1.0f, 0.0f), (12.0f, 13.0f) })
            {
                o.Box(V(x0, 0f, 30f), V(x1, 2.2f, 30.06f), steel);
                o.Box(V(x0, 0f, 29.7f), V(x1, 2.2f, HZ1), steel);
            }
            PanelN(o, company, V(-9.2f, 6.9f, -0.03f), Vector3.back, 7.2f, 1.8f);
            K.Put("Front fittings", o, V(-5, 2.5f, -0.2f), s, MapKit.Col.Mesh, 1.2f);
            // a stack on the roof over the furnace, lamps over the doors
            var ch = new MB(K);
            ch.Cyl(rusty, V(-13.4f, ROOF, 27.4f), 0.55f, 7.5f, 16, false);
            ch.Tube(steelDark, new[] { V(-13.4f, ROOF + 7.5f, 27.4f), V(-13.4f, ROOF + 7.62f, 27.4f) }, 0.6f, 16);
            ch.Cyl(steelDark, V(-13.4f, ROOF, 27.4f), 0.7f, 0.4f, 16, true);
            K.Put("Stack", ch, V(-13.4f, 13f, 27.4f), s, MapKit.Col.None, 0.3f);
            K.Model("security_light", V(-9.5f, 5.65f, -0.3f), 180, 0.35f, s, MapKit.Col.None);
            K.Model("industrial_wall_lamp", V(2.0f, 2.45f, -0.2f), 180, 0.3f, s, MapKit.Col.None);
            // the control room's windows onto the hall (the game's glass: "Window glass", a blocker behind each pane), their frame
            var wf = new MB(K);
            float[] pz = { 11f, 12.3f, 13.6f, 14.9f, 16.2f, 17.5f };
            for (int i = 0; i < pz.Length; i++) wf.Box(V(PX - 0.02f, 5.4f, pz[i] - (i == 0 ? 0f : 0.03f)), V(PX1 + 0.02f, 6.9f, pz[i] + (i == pz.Length - 1 ? 0f : 0.03f)), steelDark);
            wf.Box(V(PX - 0.02f, 5.36f, 11f), V(PX1 + 0.02f, 5.4f, 17.5f), steelDark);
            wf.Box(V(PX - 0.02f, 6.9f, 11f), V(PX1 + 0.02f, 6.94f, 17.5f), steelDark);
            K.Put("Control windows frame", wf, V(PX, 6.1f, 14.2f), s, MapKit.Col.Mesh, 1f);
            var g = new MB(K);
            for (int i = 0; i + 1 < pz.Length; i++)
            {
                float a = pz[i] + (i == 0 ? 0f : 0.03f), b = pz[i + 1] - (i + 1 == pz.Length - 1 ? 0f : 0.03f);
                g.Quad(glass, V(5.875f, 5.4f, a), V(5.875f, 6.9f, a), V(5.875f, 6.9f, b), V(5.875f, 5.4f, b), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                Blocker($"Glass blocker {i}", V(5.83f, 5.4f, a), V(5.92f, 6.9f, b), s);
            }
            K.Put("Window glass", g, V(5.875f, 6.1f, 14.2f), s, MapKit.Col.None, 1f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ columns, trusses, the crane
        static void Structure()
        {
            var t = new GameObject("Structure").transform; t.SetParent(K.Root, false);
            var mb = new MB(K);
            // I-section columns along the west wall and the hall's east wall, under each truss
            foreach (var z in Trusses)
                foreach (var (x0, x1) in new[] { (HX0, HX0 + 0.35f), (HX1 - 0.35f, HX1) })
                {
                    mb.Box(V(x0, 0, z - 0.15f), V(x1, HH, z - 0.13f), steel);
                    mb.Box(V(x0, 0, z + 0.13f), V(x1, HH, z + 0.15f), steel);
                    mb.Box(V((x0 + x1) / 2 - 0.012f, 0, z - 0.13f), V((x0 + x1) / 2 + 0.012f, HH, z + 0.13f), steel);
                    bool west = x0 < 0;
                    mb.Box(V(west ? x1 : x0 - 0.35f, 6.9f, z - 0.12f), V(west ? x1 + 0.35f : x0, 7.2f, z + 0.12f), steel);       // the runway's bracket
                }
            // the crane's runways along both walls (7.2..7.6)
            mb.Box(V(HX0 + 0.35f, 7.2f, HZ0), V(HX0 + 0.7f, 7.6f, HZ1), yellowPaint);
            mb.Box(V(HX1 - 0.7f, 7.2f, HZ0), V(HX1 - 0.35f, 7.6f, HZ1), yellowPaint);
            // trusses: a bottom chord at 8, a top chord under the roof, verticals and diagonals
            foreach (var z in Trusses)
            {
                mb.Box(V(HX0, 7.95f, z - 0.08f), V(HX1, 8.1f, z + 0.08f), steel);
                mb.Box(V(HX0, HH - 0.15f, z - 0.08f), V(HX1, HH, z + 0.08f), steel);
                const int n = 10;
                for (int i = 0; i <= n; i++)
                {
                    float x = Mathf.Lerp(HX0 + 0.4f, HX1 - 0.4f, i / (float)n);
                    mb.Box(V(x - 0.04f, 8.1f, z - 0.05f), V(x + 0.04f, HH - 0.15f, z + 0.05f), steel);
                    if (i < n)
                    {
                        float x2 = Mathf.Lerp(HX0 + 0.4f, HX1 - 0.4f, (i + 1) / (float)n);
                        bool up = i % 2 == 0;
                        Strut(mb, steel, V(x, up ? 8.1f : HH - 0.15f, z), V(x2, up ? HH - 0.15f : 8.1f, z), 0.06f);
                    }
                }
            }
            // purlins along z under the roof
            for (float x = -14f; x < 5f; x += 3f) mb.Box(V(x - 0.05f, HH - 0.3f, HZ0), V(x + 0.05f, HH - 0.15f, HZ1), steel);
            K.Put("Columns and trusses", mb, V(-5, 6, 15), t, MapKit.Col.Mesh, 0.35f);
            // the gantry crane over z 17: a box girder bridge, end trucks, the hoist's trolley, its ropes down to the hook block
            var cr = new MB(K);
            cr.Box(V(HX0 + 0.4f, 7.6f, 16.7f), V(HX1 - 0.4f, 8.35f, 17.3f), yellowPaint);
            foreach (var x in new[] { HX0 + 0.25f, HX1 - 0.8f }) cr.Box(V(x, 7.55f, 16.2f), V(x + 0.55f, 8.0f, 17.8f), yellowPaint);
            cr.Box(V(-6.6f, 8.35f, 16.6f), V(-5.4f, 8.85f, 17.4f), steelDark);
            cr.Box(V(-6.4f, 7.45f, 16.75f), V(-5.6f, 7.6f, 17.25f), steelDark);
            TiledN(cr, hazard, V(-5f, 7.975f, 16.695f), Vector3.back, HX1 - HX0 - 0.8f, 0.15f, 0.5f);
            K.Put("Crane", cr, V(-5, 8f, 17), t, MapKit.Col.Mesh, 0.5f);
            var hk = new MB(K);
            foreach (var dz in new[] { -0.06f, 0.06f }) hk.Tube(black, new[] { V(-6f, 7.45f, 17f + dz), V(-6f, 3.55f, 17f + dz) }, 0.009f, 5);
            hk.Box(V(-6.18f, 3.2f, 16.88f), V(-5.82f, 3.6f, 17.12f), yellowPaint);
            var h = V(-6f, 3.2f, 17f);
            hk.Tube(rusty, new[] { h, h + V(0, -0.16f, 0.06f), h + V(0, -0.3f, 0.02f), h + V(0, -0.29f, -0.1f), h + V(0, -0.17f, -0.15f), h + V(0, -0.08f, -0.14f) }, 0.03f, 8);
            K.Put("Crane hook", hk, V(-6f, 5.3f, 17f), t, MapKit.Col.None, 0.3f, baked: false, ambient: Amb);
        }

        // ------------------------------------------------------------------ conveyor C-1 (along z 9, into the press)
        static void Conveyor()
        {
            Controls.Look(Amb);
            var c = new GameObject("Line").transform; c.SetParent(K.Root, false);
            // (146: its belt 2 cm over the bed of the game's own press, built at its end by the game side: bed top 0.1 + 0.8)
            const float x0 = -13.2f, x1 = -0.25f, z0 = 8.55f, z1 = 9.45f, top = 0.92f;
            var fr = new MB(K);
            // side channels, legs, rollers seen under the belt, the drive at its start
            foreach (var z in new[] { z0 - 0.06f, z1 })
                fr.Box(V(x0, top - 0.17f, z), V(x1, top + 0.03f, z + 0.06f), machineGreen);
            for (float x = x0 + 0.2f; x < x1; x += 1.6f)
            {
                foreach (var z in new[] { z0 - 0.04f, z1 - 0.02f }) fr.Box(V(x - 0.03f, 0, z), V(x + 0.03f, top - 0.17f, z + 0.06f), machineGreen);
                fr.Box(V(x - 0.03f, 0.18f, z0), V(x + 0.03f, 0.22f, z1), machineGreen);
            }
            for (float x = x0 + 0.15f; x < x1; x += 0.5f) fr.Tube(brushed, new[] { V(x, top - 0.08f, z0), V(x, top - 0.08f, z1) }, 0.04f, 10);
            fr.Box(V(x0 - 0.6f, 0.25f, z0 - 0.1f), V(x0, 0.75f, z1 + 0.1f), machineGreen);
            Drum(fr, machineBlue, V(x0 - 0.45f, 0.45f, z1 + 0.1f), V(x0 - 0.45f, 0.45f, z1 + 0.55f), 0.18f, 14, steelDark);
            TiledN(fr, hazard, V(x0 - 0.3f, 0.5f, z0 - 0.105f), Vector3.back, 0.6f, 0.2f, 0.5f);
            // a pull cord for stopping it along its side, a stop box at each end
            fr.Tube(redPaint, new[] { V(x0, 1.05f, z0 - 0.1f), V(x1, 1.05f, z0 - 0.1f) }, 0.004f, 4);
            foreach (var x in new[] { x0 + 0.1f, x1 - 0.2f })
            {
                fr.Box(V(x - 0.02f, top, z0 - 0.12f), V(x + 0.02f, 1.1f, z0 - 0.08f), machineGreen);
                fr.Box(V(x - 0.08f, 1.0f, z0 - 0.2f), V(x + 0.08f, 1.16f, z0 - 0.08f), steelDark);
                Controls.CordStop(c, "Line", V(x, 1.16f, z0 - 0.14f), Vector3.forward);
            }
            K.Put("Conveyor frame", fr, V((x0 + x1) / 2, 0.5f, 9f), c, MapKit.Col.Mesh, 1.0f);
            // the belt: its own (the game side moves it), what lies on it
            var bt = new MB(K);
            bt.Box(V(x0, top - 0.02f, z0), V(x1, top, z1), rubber);
            bt.Box(V(x0, top - 0.2f, z0 + 0.02f), V(x1, top - 0.18f, z1 - 0.02f), rubber);
            var belt = K.Put("Conveyor belt", bt, V((x0 + x1) / 2, top, 9f), c, MapKit.Col.None, 1f, baked: false, ambient: Amb);
            var bbc = belt.AddComponent<BoxCollider>();
            bbc.center = V(0, -0.01f, 0); bbc.size = V(x1 - x0, 0.02f, z1 - z0);
            Marker("Conveyor start", V(x0, top, 9f), c);
            Marker("Conveyor end", V(x1, top, 9f), c);
            // (146) how many metres one repeat of the belt's texture covers: the game side scrolls it as fast as the belt moves
            Marker("Conveyor tile", V(x0, top, 9f), c).localScale = new Vector3(K.TileOf(rubber), 1f, 1f);
            // (146) its start / stop by the drive: running, the belt moves and the press at its end goes up and down by itself
            Controls.Desk(c, "Line", V(-12.55f, FL, 7.84f), Vector3.back, machineGreen, steelDark);
            // the loading pallet at its start, a stack of blanks on it
            Pallet(c, V(-14.6f, FL, 10.9f), 90f);
            var st = new MB(K);
            for (int i = 0; i < 14; i++) st.Box(V(-15.05f + R() * 0.03f, FL + 0.15f + i * 0.022f, 10.5f + R() * 0.03f), V(-14.15f, FL + 0.17f + i * 0.022f, 11.32f), stainless);
            K.Put("Blank stack", st, V(-14.6f, 0.4f, 10.9f), c, MapKit.Col.Box, 1f);
            // walkway lines either side of the line and from the door
            var ln = new MB(K);
            Strip(ln, lineYellow, V(-14.5f, FL + 0.003f, 7.4f), V(-0.8f, FL + 0.003f, 7.4f), 0.1f, 1f);
            Strip(ln, lineYellow, V(-14.5f, FL + 0.003f, 10.6f), V(-0.8f, FL + 0.003f, 10.6f), 0.1f, 1f);
            Strip(ln, lineYellow, V(-6.8f, FL + 0.003f, 0.6f), V(-6.8f, FL + 0.003f, 6.6f), 0.1f, 1f);
            Strip(ln, lineYellow, V(-12.2f, FL + 0.003f, 0.6f), V(-12.2f, FL + 0.003f, 6.6f), 0.1f, 1f);
            K.Put("Floor lines", ln, V(-8f, FL, 7f), c, MapKit.Col.None, 0.5f, shadows: false);
        }

        // ------------------------------------------------------------------ hydraulic press P-2: the game's own (146)
        // The game side builds the game's HydraulicPress here (HydraulicPress.Build: its frame, platen, control stand, sounds and all its
        // crushing, and so everything Sanguine does with a press: crushed skin, his head crushed flat, strings and blood on its plate).
        // Its default frame: a bed 5 m (its x) by 2 m (its z), 0.8 m high; turned 90 degrees here, so its length runs along z and the
        // conveyor feeds its front from the west. "Press spot" = where it stands (its middle, on the floor; rotation = its yaw),
        // "Press panel" = its control stand (forward = towards the press), "Press paint" = the material its frame is painted with.
        static void Press()
        {
            var p = new GameObject("Press").transform; p.SetParent(K.Root, false);
            Marker("Press spot", V(0.8f, FL, 9f), p, Quaternion.Euler(0f, 90f, 0f));
            Marker("Press panel", V(-1.7f, FL, 6.05f), p, Quaternion.LookRotation(V(2.5f, 0f, 2.95f).normalized));
            var pm = new MB(K);
            pm.Box(V(-13.55f, 0.45f, 8.95f), V(-13.45f, 0.55f, 9.05f), machineGreen);          // (inside the conveyor's drive: never seen)
            K.Put("Press paint", pm, V(-13.5f, 0.5f, 9f), p, MapKit.Col.None, 0.1f, shadows: false, baked: false);
            // a work lamp on a stand at its south-west corner, on its bed
            var mb = new MB(K);
            var foot = V(-0.85f, FL, 5.2f);
            var lampAt = V(-0.85f, 3.1f, 5.2f);
            var lampDir = (V(0.8f, 0.95f, 9f) - lampAt).normalized;
            mb.Box(foot + V(-0.2f, 0, -0.2f), foot + V(0.2f, 0.05f, 0.2f), steelDark);
            mb.Tube(steelDark, new[] { foot, lampAt - lampDir * 0.12f }, 0.03f, 8);
            BoxQ(mb, lampAt, V(0.24f, 0.24f, 0.2f), Quaternion.LookRotation(lampDir), housing);
            K.Put("Press lamp stand", mb, foot + V(0, 1.5f, 0), p, MapKit.Col.Mesh, 0.6f);
            var lg = new MB(K);
            BoxQ(lg, lampAt + lampDir * 0.101f, V(0.2f, 0.2f, 0.004f), Quaternion.LookRotation(lampDir), warm);
            K.Put("Press lamp lens", lg, lampAt, p, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            Pixel(K.Lamp("Press lamp", LightType.Spot, lampAt + lampDir * 0.16f, Quaternion.LookRotation(lampDir), new Color(1f, 0.9f, 0.75f), 1.7f, 8f, 70f, true, parent: p, bounce: 0.6f));
            // the floor round it striped, KEEP CLEAR on its far side, the warning sign on a post at its corner
            var fm = new MB(K);
            Strip(fm, hazard, V(-0.65f, FL + 0.004f, 6.05f), V(2.45f, FL + 0.004f, 6.05f), 0.22f, 0.5f);
            Strip(fm, hazard, V(-0.65f, FL + 0.004f, 11.95f), V(2.45f, FL + 0.004f, 11.95f), 0.22f, 0.5f);
            Strip(fm, hazard, V(2.45f, FL + 0.004f, 5.95f), V(2.45f, FL + 0.004f, 12.05f), 0.22f, 0.5f);
            FloorMark(fm, stencil, V(3.5f, FL + 0.004f, 9f), 1.6f, 0.8f, -90f);
            K.Put("Press floor marks", fm, V(1f, FL, 9f), p, MapKit.Col.None, 0.6f, shadows: false);
            var sg = new MB(K);
            sg.Box(V(2.62f, FL, 5.73f), V(2.68f, 2.1f, 5.79f), steelDark);
            PanelN(sg, pressSign, V(2.65f, 1.75f, 5.72f), Vector3.back, 0.66f, 0.5f); sg.Box(V(2.32f, 1.5f, 5.721f), V(2.98f, 2.0f, 5.731f), steelDark);
            K.Put("Press sign", sg, V(2.65f, 1f, 5.75f), p, MapKit.Col.Mesh, 0.4f);
        }

        // ------------------------------------------------------------------ crusher rollers CR-1 (hopper x -14..-11, z 14..17; feed platform east of it at 2.2)
        static void Crusher()
        {
            var c = new GameObject("Crusher").transform; c.SetParent(K.Root, false);
            const float cx = -12.5f, cz = 15.5f, ry = 1.65f, rr = 0.42f, half = 0.9f, rim = 3.0f, deck = 2.2f;
            var mb = new MB(K);
            // the housing's side plates round the rollers' ends (bearings outside), legs
            foreach (var x in new[] { cx - half - 0.22f, cx + half + 0.02f })
            {
                mb.Box(V(x, 1.0f, cz - 1.05f), V(x + 0.2f, 2.3f, cz + 1.05f), machineBlue);
                bool westSide = x < cx;
                foreach (var dz in new[] { -0.43f, 0.43f })
                    Drum(mb, steelDark, V(westSide ? x - 0.12f : x + 0.2f, ry, cz + dz), V(westSide ? x : x + 0.32f, ry, cz + dz), 0.14f, 12);
            }
            foreach (var x in new[] { cx - half - 0.2f, cx + half + 0.05f }) foreach (var z in new[] { cz - 1.0f, cz + 0.85f }) mb.Box(V(x, 0, z), V(x + 0.15f, 1.0f, z + 0.15f), steelDark);
            mb.Box(V(cx - half, 1.0f, cz - 1.05f), V(cx + half, 1.12f, cz - 0.5f), machineBlue);
            mb.Box(V(cx - half, 1.0f, cz + 0.5f), V(cx + half, 1.12f, cz + 1.05f), machineBlue);
            // the hopper: four sloping sides from the housing up to the rim (painted out, worn steel in)
            Vector3[] top = { V(cx - half - 0.3f, rim, cz - 1.5f), V(cx + half + 0.3f, rim, cz - 1.5f), V(cx + half + 0.3f, rim, cz + 1.5f), V(cx - half - 0.3f, rim, cz + 1.5f) };
            Vector3[] low = { V(cx - half, 2.3f, cz - 1.05f), V(cx + half, 2.3f, cz - 1.05f), V(cx + half, 2.3f, cz + 1.05f), V(cx - half, 2.3f, cz + 1.05f) };
            var mid = V(cx, 2.65f, cz);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                var outward = (top[i] + top[j] + low[i] + low[j]) * 0.25f - mid; outward.y = 0f;
                Face(mb, machineBlue, outward - Vector3.up * 0.3f, top[i], top[j], low[j], low[i], V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
                Face(mb, stainless, -outward + Vector3.up * 0.3f, low[i], low[j], top[j], top[i], V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            }
            mb.Tube(steelDark, new List<Vector3>(top) { top[0] }, 0.035f, 8);
            // inside the housing: plates closing in on the nip
            Face(mb, stainless, V(0, 1, 1), V(cx - half, ry + 0.1f, cz - 0.5f), V(cx + half, ry + 0.1f, cz - 0.5f), low[1], low[0], V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            Face(mb, stainless, V(0, 1, -1), low[3], low[2], V(cx + half, ry + 0.1f, cz + 0.5f), V(cx - half, ry + 0.1f, cz + 0.5f), V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
            // (177: and from outside: one looked through them)
            Face(mb, machineBlue, V(0, -1, -1), V(cx - half, ry + 0.1f, cz - 0.5f), V(cx + half, ry + 0.1f, cz - 0.5f), low[1], low[0], V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            Face(mb, machineBlue, V(0, -1, 1), low[3], low[2], V(cx + half, ry + 0.1f, cz + 0.5f), V(cx - half, ry + 0.1f, cz + 0.5f), V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
            // the motor on its stand and the belt guard on its east side
            mb.Box(V(cx + half + 0.35f, 0.9f, cz - 0.4f), V(cx + half + 1.05f, 1.45f, cz + 0.4f), machineGreen);
            mb.Box(V(cx + half + 0.3f, FL, cz - 0.45f), V(cx + half + 1.1f, 0.9f, cz + 0.45f), steelDark);
            mb.Box(V(cx + half + 0.22f, 1.2f, cz - 0.55f), V(cx + half + 0.34f, 1.9f, cz + 0.55f), yellowPaint);
            // the bin under it
            mb.Box(V(cx - 1.1f, 0, cz - 0.95f), V(cx + 1.1f, 0.06f, cz + 0.95f), rusty);
            foreach (var (mn, mx) in new[] { (V(cx - 1.1f, 0, cz - 0.95f), V(cx + 1.1f, 0.75f, cz - 0.89f)), (V(cx - 1.1f, 0, cz + 0.89f), V(cx + 1.1f, 0.75f, cz + 0.95f)), (V(cx - 1.1f, 0, cz - 0.95f), V(cx - 1.04f, 0.75f, cz + 0.95f)), (V(cx + 1.04f, 0, cz - 0.95f), V(cx + 1.1f, 0.75f, cz + 0.95f)) })
                mb.Box(mn, mx, rusty);
            K.Put("Crusher housing", mb, V(cx, 1.5f, cz), c, MapKit.Col.Mesh, 1.6f);
            // the rollers: their own (the game side turns them), fluted, a capsule each
            foreach (var (name, z, ph) in new[] { ("Crusher roller A", cz - 0.43f, 0f), ("Crusher roller B", cz + 0.43f, 0.05f) })
            {
                var r = new MB(K);
                Drum(r, brushed, V(cx - half, ry, z), V(cx + half, ry, z), rr - 0.03f, 20, steelDark);
                for (int k = 0; k < 10; k++)
                {
                    var q = Quaternion.Euler((k / 10f + ph) * 360f, 0, 0);
                    BoxQ(r, V(cx, ry, z) + q * V(0, rr - 0.03f, 0), V(half * 2f, 0.06f, 0.07f), q, rusty);
                }
                var go = K.Put(name, r, V(cx, ry, z), c, MapKit.Col.None, 1f, baked: false, ambient: Amb);
                var cc = go.AddComponent<CapsuleCollider>();
                cc.direction = 0; cc.radius = rr; cc.height = half * 2f + 2f * rr;
            }
            Marker("Crusher nip", V(cx, ry + rr * 0.3f, cz), c);
            Marker("Crusher min", V(cx - half, ry, cz - 1.05f), c);
            Marker("Crusher max", V(cx + half, rim, cz + 1.05f), c);
            // the feed platform east of it (deck 2.2), its railing (open on the hopper's side), a stair down to the floor
            var pl = new MB(K);
            const float px0 = -11.3f, px1 = -9.7f, pz0 = 14.2f, pz1 = 16.8f;
            pl.Box(V(px0, deck - 0.04f, pz0), V(px1, deck, pz1), diamond);
            pl.Box(V(px0, deck - 0.2f, pz0), V(px1, deck - 0.04f, pz0 + 0.06f), steelDark);
            pl.Box(V(px0, deck - 0.2f, pz1 - 0.06f), V(px1, deck - 0.04f, pz1), steelDark);
            foreach (var x in new[] { px0 + 0.05f, px1 - 0.11f }) foreach (var z in new[] { pz0 + 0.05f, pz1 - 0.11f }) pl.Box(V(x, 0, z), V(x + 0.06f, deck - 0.04f, z + 0.06f), yellowPaint);
            Railing(pl, new[] { V(px1, deck, 14.8f), V(px1, deck, pz0), V(px0, deck, pz0) });
            Railing(pl, new[] { V(px1, deck, 15.9f), V(px1, deck, pz1), V(px0, deck, pz1) });
            PanelN(pl, crusherSign, V(px1 - 0.5f, deck + 0.78f, pz0 - 0.03f), Vector3.back, 0.6f, 0.45f); PanelN(pl, steelDark, V(px1 - 0.5f, deck + 0.78f, pz0 - 0.027f), Vector3.forward, 0.6f, 0.45f);
            K.Put("Crusher platform", pl, V(-10.5f, deck, 15.5f), c, MapKit.Col.Mesh, 1f);
            Stair(c, "Crusher stair", V(px1, deck, 15.35f), Vector3.left, 0.9f, deck - FL);
            // (146) its start / stop at the hopper's edge, facing whoever stands on the platform
            Controls.FloorLever(c, "Crusher", V(-10.65f, deck, 16.42f), Vector3.right, machineGreen);
        }

        // ------------------------------------------------------------------ shredder SH-1: a pit in the floor (x -5..-2, z 20.5..23.5), two shafts of hooked cutters at its bottom
        static void Shredder()
        {
            var s = new GameObject("Shredder").transform; s.SetParent(K.Root, false);
            const float x0 = -5f, x1 = -2f, z0 = 20.5f, z1 = 23.5f, bot = -1.6f, shY = -0.95f;
            var mb = new MB(K);
            // the pit: steel-lined walls, a dark floor under the shafts, plates sloping onto them (things slide in)
            mb.Box(V(x0, bot - 0.05f, z0), V(x1, bot, z1), null, null, black, null, null, null);
            PitWalls(mb, stainless, x0, z0, x1, z1, bot, FL);
            Face(mb, steelDark, Vector3.up, V(x0, shY + 0.15f, 21.65f), V(x1, shY + 0.15f, 21.65f), V(x1, -0.35f, z0), V(x0, -0.35f, z0), V2(0, 1), V2(3, 1), V2(3, 0), V2(0, 0));
            Face(mb, steelDark, Vector3.up, V(x0, -0.35f, z1), V(x1, -0.35f, z1), V(x1, shY + 0.15f, 22.35f), V(x0, shY + 0.15f, 22.35f), V2(0, 0), V2(3, 0), V2(3, 1), V2(0, 1));
            // the curb round it, striped
            foreach (var (mn, mx) in new[] { (V(x0 - 0.15f, FL, z0 - 0.15f), V(x1 + 0.15f, FL + 0.15f, z0)), (V(x0 - 0.15f, FL, z1), V(x1 + 0.15f, FL + 0.15f, z1 + 0.15f)), (V(x0 - 0.15f, FL, z0), V(x0, FL + 0.15f, z1)), (V(x1, FL, z0), V(x1 + 0.15f, FL + 0.15f, z1)) })
                mb.Box(mn, mx, yellowPaint);
            Band(mb, hazard, V(x0 - 0.15f, FL, z0 - 0.155f), V(x1 + 0.15f, FL, z0 - 0.155f), 0.15f, Vector3.back, 0.5f);
            Band(mb, hazard, V(x0 - 0.15f, FL, z1 + 0.155f), V(x1 + 0.15f, FL, z1 + 0.155f), 0.15f, Vector3.forward, 0.5f);
            // the gearbox and motor west of it; a guard rail round three sides, a chain across the fourth
            mb.Box(V(x0 - 1.3f, FL, 21.4f), V(x0 - 0.6f, 0.95f, 22.6f), machineBlue);
            mb.Box(V(x0 - 1.25f, 0.95f, 21.6f), V(x0 - 0.65f, 1.35f, 22.4f), machineGreen);
            Railing(mb, new[] { V(x0 - 0.3f, FL, z0 - 0.3f), V(x0 - 0.3f, FL, z1 + 0.3f), V(x1 + 0.3f, FL, z1 + 0.3f), V(x1 + 0.3f, FL, z0 - 0.3f) }, 1.05f);
            var chain = new List<Vector3>();
            for (int i = 0; i <= 12; i++) { float t = i / 12f; chain.Add(V(Mathf.Lerp(x1 + 0.3f, x0 - 0.3f, t), FL + 0.95f - Mathf.Sin(t * Mathf.PI) * 0.22f, z0 - 0.3f)); }
            mb.Tube(yellowPaint, chain, 0.012f, 5);
            PanelN(mb, shredderSign, V(-3.5f, FL + 0.7f, z1 + 0.33f), Vector3.forward, 0.6f, 0.45f); PanelN(mb, steelDark, V(-3.5f, FL + 0.7f, z1 + 0.326f), Vector3.back, 0.6f, 0.45f);
            K.Put("Shredder pit", mb, V(-3.5f, -0.6f, 22f), s, MapKit.Col.Mesh, 1.4f);
            // the shafts: their own (the game side turns them), discs of hooked cutters
            foreach (var (name, z, ph) in new[] { ("Shredder shaft A", 21.65f, 0f), ("Shredder shaft B", 22.35f, 0.5f) })
            {
                var r = new MB(K);
                Drum(r, steelDark, V(x0, shY, z), V(x1, shY, z), 0.12f, 12);
                int d = 0;
                for (float x = x0 + 0.08f; x < x1 - 0.05f; x += 0.14f, d++) Cutter(r, V(x, shY, z), 0.05f, 0.36f, 0.18f, d * 0.37f + ph);
                var go = K.Put(name, r, V(-3.5f, shY, z), s, MapKit.Col.None, 1f, baked: false, ambient: new Color(0.04f, 0.04f, 0.045f));
                var cc = go.AddComponent<CapsuleCollider>();
                cc.direction = 0; cc.radius = 0.3f; cc.height = x1 - x0 + 0.6f;
            }
            Marker("Shredder min", V(x0, shY - 0.3f, z0), s);
            Marker("Shredder max", V(x1, FL, z1), s);
            Marker("Shredder nip", V(-3.5f, shY + 0.2f, 22f), s);
            // (146) its start / stop south-west of the pit
            Controls.Cabinet(s, "Shredder", V(-5.95f, FL, 19.92f), Vector3.back, K.Surface("Metal049B", 1.4f, new Color(0.50f, 0.52f, 0.51f), 0.35f, 0.75f, 0.1f, key: "fl_cabinet"));
        }

        // a cutter disc on a shaft along x: five hooked teeth round it, `w` thick
        static void Cutter(MB mb, Vector3 c, float w, float rOut, float rIn, float phase)
        {
            const int teeth = 5, per = 6, n = teeth * per;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                int k = i % per;
                float rad = k switch { 0 => rIn + 0.03f, 1 => rIn + 0.1f, 2 => rOut * 0.85f, 3 => rOut, 4 => rOut * 0.78f, _ => rIn + 0.05f };
                float a = (i / (float)n + phase) * 2 * Mathf.PI + (k == 3 ? 0.05f : 0f);
                pts[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
            }
            float x0 = c.x - w / 2, x1 = c.x + w / 2;
            Vector3 P(float x, Vector2 p) => V(x, c.y + p.x, c.z + p.y);
            var tr = mb.Sub(rusty);
            foreach (var (x, n0) in new[] { (x0, Vector3.left), (x1, Vector3.right) })
            {
                int o = mb.V.Count;
                mb.V.Add(V(x, c.y, c.z)); mb.N.Add(n0); mb.U.Add(V2(0.5f, 0.5f));
                for (int i = 0; i < n; i++) { mb.V.Add(P(x, pts[i])); mb.N.Add(n0); mb.U.Add(V2(0.5f + pts[i].x, 0.5f + pts[i].y)); }
                for (int i = 0; i < n; i++)
                {
                    int a = o + 1 + i, b = o + 1 + (i + 1) % n;
                    if (n0.x > 0) { tr.Add(o); tr.Add(a); tr.Add(b); } else { tr.Add(o); tr.Add(b); tr.Add(a); }
                }
            }
            for (int i = 0; i < n; i++)
            {
                var p0 = pts[i]; var p1 = pts[(i + 1) % n];
                var e = p1 - p0; var nn = new Vector2(e.y, -e.x).normalized;
                if (Vector2.Dot(nn, (p0 + p1) * 0.5f) < 0f) nn = -nn;
                var nw = V(0, nn.x, nn.y);
                int o = mb.V.Count;
                mb.V.Add(P(x0, p0)); mb.V.Add(P(x1, p0)); mb.V.Add(P(x1, p1)); mb.V.Add(P(x0, p1));
                for (int k = 0; k < 4; k++) mb.N.Add(nw);
                mb.U.Add(V2(0, 0)); mb.U.Add(V2(1, 0)); mb.U.Add(V2(1, 1)); mb.U.Add(V2(0, 1));
                if (Vector3.Dot(Vector3.Cross(mb.V[o + 2] - mb.V[o], mb.V[o + 1] - mb.V[o]), nw) >= 0f) { tr.Add(o); tr.Add(o + 2); tr.Add(o + 1); tr.Add(o); tr.Add(o + 3); tr.Add(o + 2); }
                else { tr.Add(o); tr.Add(o + 1); tr.Add(o + 2); tr.Add(o); tr.Add(o + 2); tr.Add(o + 3); }
            }
        }

        // ------------------------------------------------------------------ the exhaust fan in the north wall (its hub at x 1.8, y 2.0)
        static void Fan()
        {
            var f = new GameObject("Fan").transform; f.SetParent(K.Root, false);
            Vector3 hub = V(1.8f, 2.0f, 29.62f);
            var mb = new MB(K);
            // the duct through the wall, louvres shut behind it, a frame round it
            mb.Box(V(0.4f, 0.6f, 29.75f), V(3.2f, 0.62f, 30.6f), steelDark);
            mb.Box(V(0.4f, 3.38f, 29.75f), V(3.2f, 3.4f, 30.6f), steelDark);
            mb.Box(V(0.4f, 0.6f, 29.75f), V(0.42f, 3.4f, 30.6f), steelDark);
            mb.Box(V(3.18f, 0.6f, 29.75f), V(3.2f, 3.4f, 30.6f), steelDark);
            for (float y = 0.75f; y < 3.35f; y += 0.18f) BoxQ(mb, V(1.8f, y, 30.45f), V(2.76f, 0.16f, 0.012f), Quaternion.Euler(-40f, 0, 0), steelDark);
            mb.Box(V(0.3f, 0.5f, 29.5f), V(3.3f, 0.6f, 29.75f), machineGreen);
            mb.Box(V(0.3f, 3.4f, 29.5f), V(3.3f, 3.5f, 29.75f), machineGreen);
            mb.Box(V(0.3f, 0.6f, 29.5f), V(0.4f, 3.4f, 29.75f), machineGreen);
            mb.Box(V(3.2f, 0.6f, 29.5f), V(3.3f, 3.4f, 29.75f), machineGreen);
            // the motor behind the hub on a cross of struts
            Drum(mb, machineGreen, hub + V(0, 0, 0.12f), hub + V(0, 0, 0.6f), 0.24f, 16, steelDark);
            mb.Tube(steelDark, new[] { V(0.42f, 2.0f, 30.2f), V(3.18f, 2.0f, 30.2f) }, 0.03f, 6);
            mb.Tube(steelDark, new[] { V(1.8f, 0.62f, 30.2f), V(1.8f, 3.38f, 30.2f) }, 0.03f, 6);
            // what is left of its guard: the ring and a few bent bars
            // (nothing collides with it: a CARL sucked in hung on its lower edge, out of the blades' reach)
            var gd = new MB(K);
            var ring = Enumerable.Range(0, 33).Select(i => { float a = i * 2 * Mathf.PI / 32; return hub + V(Mathf.Cos(a) * 1.32f, Mathf.Sin(a) * 1.32f, -0.28f); }).ToList();
            gd.Tube(steelDark, ring, 0.02f, 6);
            gd.Tube(steelDark, new[] { hub + V(-1.3f, 0.2f, -0.28f), hub + V(-0.4f, 0.1f, -0.32f), hub + V(0.2f, -0.6f, -0.55f) }, 0.008f, 4);
            gd.Tube(steelDark, new[] { hub + V(1.25f, -0.4f, -0.28f), hub + V(0.6f, -0.3f, -0.3f), hub + V(0.5f, 0.3f, -0.62f) }, 0.008f, 4);
            gd.Tube(steelDark, new[] { hub + V(-0.5f, -1.2f, -0.28f), hub + V(-0.4f, -0.6f, -0.38f) }, 0.008f, 4);
            K.Put("Fan guard", gd, hub, f, MapKit.Col.None, 0.5f);
            PanelN(mb, fanSign, V(3.8f, 1.8f, 29.74f), Vector3.back, 0.6f, 0.45f);
            K.Put("Fan duct", mb, hub, f, MapKit.Col.Mesh, 1f);
            // the blades: their own (the game side spins them), six, pitched
            var bl = new MB(K);
            Drum(bl, steelDark, hub + V(0, 0, -0.12f), hub + V(0, 0, 0.12f), 0.22f, 16);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                BoxQ(bl, hub + Quaternion.Euler(0, 0, a) * V(0.72f, 0, 0), V(1.0f, 0.34f, 0.018f), Quaternion.Euler(0, 0, a) * Quaternion.Euler(28f, 0, 0), stainless);
            }
            var go = K.Put("Fan blades", bl, hub, f, MapKit.Col.None, 1f, baked: false, ambient: Amb);
            var cc = go.AddComponent<CapsuleCollider>();
            cc.direction = 2; cc.radius = 1.25f; cc.height = 2.56f;
            cc.isTrigger = true;
            Marker("Fan hub", hub, f, Quaternion.LookRotation(Vector3.back));
            // (146) its start / stop on the wall beside it (owner: "if its turned on, it could suck them in and cut them up")
            Controls.SideSwitch(f, "Fan", "fan", 384f, 576f, V(4.65f, 1.42f, HZ1 - 0.165f), Vector3.back, 0.50f, 0.16f, steelDark, new Vector2(192f, 470f), false, 0.95f);
            // a bulkhead lamp on the wall over them: this corner was near black
            var lampC = V(4.25f, 2.62f, HZ1 - 0.135f);
            var bk = new MB(K);
            Drum(bk, housing, lampC, lampC + V(0, 0, -0.05f), 0.15f, 20, housing);
            foreach (var a in new[] { 0f, 60f, 120f })
            {
                var d = Quaternion.Euler(0, 0, a) * Vector3.right * 0.13f;
                bk.Tube(black, new[] { lampC - d + V(0, 0, -0.05f), lampC - d * 0.75f + V(0, 0, -0.11f), lampC + d * 0.75f + V(0, 0, -0.11f), lampC + d + V(0, 0, -0.05f) }, 0.004f, 4);
            }
            bk.Tube(black, new[] { lampC + V(0, 0.14f, -0.02f), lampC + V(0, 1.7f, -0.02f) }, 0.012f, 5);
            K.Put("Fan lamp housing", bk, lampC, f, MapKit.Col.None, 0.3f, shadows: false);
            var bl2 = new MB(K);
            Lathe(bl2, warm, Vector3.zero, new[] { (0.11f, 0f), (0.1f, 0.025f), (0.06f, 0.045f), (0.0f, 0.05f) }, 18);
            for (int i = 0; i < bl2.V.Count; i++) { var q = Quaternion.FromToRotation(Vector3.up, Vector3.back); bl2.V[i] = q * bl2.V[i] + lampC + V(0, 0, -0.05f); bl2.N[i] = q * bl2.N[i]; }
            K.Put("Fan lamp glass", bl2, lampC, f, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            Pixel(K.Lamp("Fan lamp", LightType.Point, lampC + V(-0.15f, 0.02f, -0.55f), Quaternion.identity, new Color(1f, 0.83f, 0.6f), 0.85f, 7f, 60f, false, parent: f, bounce: 0.9f));
        }

        // ------------------------------------------------------------------ the furnace F-1 (on a platform, north-west) and the casting pit before it
        static void Furnace()
        {
            var f = new GameObject("Furnace").transform; f.SetParent(K.Root, false);
            const float deck = 1.1f;
            Vector3 pot = V(-13.4f, deck, 27.4f);
            var mb = new MB(K);
            // the platform: a steel-faced block, diamond plate on top, a rail round its open sides, a stair down east
            mb.Box(V(-15.4f, 0, 24.6f), V(-11.2f, deck, HZ1), steelDark, null, diamond, null, null, steelDark);
            Band(mb, hazard, V(-15.4f, deck - 0.12f, 24.594f), V(-11.2f, deck - 0.12f, 24.594f), 0.12f, Vector3.back, 0.5f);
            Railing(mb, new[] { V(-11.25f, deck, 25.85f), V(-11.25f, deck, 29.6f) });
            Railing(mb, new[] { V(-15.35f, deck, 24.65f), V(-11.25f, deck, 24.65f), V(-11.25f, deck, 24.8f) });
            // the furnace: a refractory-lined steel shell on trunnions, its open top glowing, a spout towards the pit
            Lathe(mb, machineBlue, pot, new[] { (1.0f, 0f), (1.02f, 0.1f), (1.02f, 1.45f), (0.96f, 1.6f) }, 28);
            Lathe(mb, refractory, pot, new[] { (0.96f, 1.6f), (0.82f, 1.62f), (0.78f, 1.45f) }, 28);
            Lathe(mb, refractory, pot, new[] { (0.78f, 1.45f), (0.78f, 0.9f) }, 28);
            for (float y = 0.25f; y < 1.4f; y += 0.36f)
            {
                float yy = y;
                mb.Tube(steelDark, Enumerable.Range(0, 29).Select(i => { float a = i * 2 * Mathf.PI / 28; return pot + V(Mathf.Cos(a) * 1.035f, yy, Mathf.Sin(a) * 1.035f); }).ToList(), 0.03f, 6);
            }
            foreach (var dx in new[] { -1.25f, 1.25f })
            {
                mb.Box(pot + V(dx - 0.15f, 0, -0.2f), pot + V(dx + 0.15f, 0.95f, 0.2f), steelDark);
                Drum(mb, steelDark, pot + V(dx * 0.8f, 0.8f, 0), pot + V(dx, 0.8f, 0), 0.12f, 12);
            }
            mb.Box(pot + V(-0.16f, 1.5f, -1.25f), pot + V(0.16f, 1.58f, -0.8f), refractory);
            mb.Box(pot + V(-0.2f, 1.5f, -1.27f), pot + V(-0.16f, 1.66f, -0.8f), steelDark);
            mb.Box(pot + V(0.16f, 1.5f, -1.27f), pot + V(0.2f, 1.66f, -0.8f), steelDark);
            // the power cabinets against the wall, cables over to the shell
            mb.Box(V(-15.4f, deck, 25.2f), V(-14.75f, deck + 2.0f, 26.8f), cabinet);
            mb.Box(V(-14.76f, deck + 1.1f, 25.4f), V(-14.74f, deck + 1.8f, 26.6f), panelGrey);
            for (int k = 0; k < 3; k++)
                mb.Tube(black, new[] { V(-14.75f, deck + 0.6f + k * 0.12f, 26.3f), V(-14.3f, deck + 0.45f + k * 0.12f, 26.7f), pot + V(-0.98f, 0.5f + k * 0.12f, -0.3f) }, 0.04f, 8);
            PanelN(mb, hotSign, V(-11.24f, deck + 1.55f, 27.0f), Vector3.right, 0.6f, 0.45f); PanelN(mb, steelDark, V(-11.244f, deck + 1.55f, 27.0f), Vector3.left, 0.6f, 0.45f);
            PanelN(mb, ppe, V(-15.74f, 1.7f, 23.6f), Vector3.right, 0.6f, 0.45f);
            // the hood over it, its duct up to the stack
            Lathe(mb, steelDark, pot + V(0, 2.75f, 0), new[] { (1.0f, 0f), (0.45f, 0.6f), (0.38f, 0.8f) }, 20, true, rusty);
            mb.Cyl(rusty, pot + V(0, 3.55f, 0), 0.38f, HH - (pot.y + 3.55f), 16, false);
            K.Put("Furnace", mb, pot + V(0, 1, 0), f, MapKit.Col.Mesh, 1.3f);
            Stair(f, "Furnace stair", V(-11.2f, deck, 25.3f), Vector3.left, 0.9f, deck - FL);
            // the melt in its mouth (glows: in the bake)
            var mt = new MB(K);
            mt.Disc(molten, pot + V(0, 1.42f, 0), 0.78f, 28, true);
            K.Put("Furnace melt", mt, pot + V(0, 1.42f, 0), f, MapKit.Col.None, 1f, shadows: false);
            Marker("Furnace mouth", pot + V(0, 1.42f, 0), f);
            // the casting pit (x -14.5..-11.5, z 20.5..23.5): refractory walls, molten metal 0.18 below the floor, a steel curb, chains on two sides
            var cp = new MB(K);
            const float x0 = -14.5f, x1 = -11.5f, z0 = 20.5f, z1 = 23.5f, my = FL - 0.18f;
            PitWalls(cp, refractory, x0, z0, x1, z1, my - 0.4f, FL);
            foreach (var (mn, mx) in new[] { (V(x0 - 0.12f, FL, z0 - 0.12f), V(x1 + 0.12f, FL + 0.12f, z0)), (V(x0 - 0.12f, FL, z1), V(x1 + 0.12f, FL + 0.12f, z1 + 0.12f)), (V(x0 - 0.12f, FL, z0), V(x0, FL + 0.12f, z1)), (V(x1, FL, z0), V(x1 + 0.12f, FL + 0.12f, z1)) })
                cp.Box(mn, mx, steelDark);
            foreach (var (a, b) in new[] { (V(x1 + 0.45f, FL, z0 - 0.45f), V(x1 + 0.45f, FL, z1 + 0.3f)), (V(x0 - 0.3f, FL, z0 - 0.45f), V(x1 + 0.45f, FL, z0 - 0.45f)) })
            {
                int posts = Mathf.CeilToInt((b - a).magnitude / 1.4f);
                for (int i = 0; i <= posts; i++) { var p = Vector3.Lerp(a, b, i / (float)posts); cp.Cyl(yellowPaint, p, 0.03f, 0.95f, 8, true); cp.Cyl(steelDark, p, 0.12f, 0.05f, 10, true); }
                for (int i = 0; i < posts; i++)
                {
                    var p0 = Vector3.Lerp(a, b, i / (float)posts); var p1 = Vector3.Lerp(a, b, (i + 1) / (float)posts);
                    var ch = new List<Vector3>();
                    for (int k = 0; k <= 8; k++) { float t = k / 8f; ch.Add(Vector3.Lerp(p0, p1, t) + Vector3.up * (0.88f - Mathf.Sin(t * Mathf.PI) * 0.2f)); }
                    cp.Tube(redPaint, ch, 0.012f, 5);
                }
            }
            K.Put("Casting pit", cp, V(-13f, 0f, 22f), f, MapKit.Col.Mesh, 1.2f);
            var mp = new MB(K);
            mp.Picture(molten, V(x0, my, z0), V(x0, my, z1), V(x1, my, z1), V(x1, my, z0), 0f, 0f, 1.4f, 1.4f);
            var mgo = K.Put("Molten pit", mp, V(-13f, my, 22f), f, MapKit.Col.None, 1.2f, shadows: false);
            var mbc = mgo.AddComponent<BoxCollider>();
            mbc.center = V(0, -0.05f, 0); mbc.size = V(x1 - x0, 0.1f, z1 - z0);
            Marker("Molten min", V(x0, my - 0.4f, z0), f);
            Marker("Molten max", V(x1, my + 0.3f, z1), f);
            // a ladle on its stand beside the pit, glowing, its bale up
            var ld = new MB(K);
            Vector3 lc = V(-10.2f, FL, 21.6f);
            ld.Box(lc + V(-0.75f, 0, -0.1f), lc + V(0.75f, 0.35f, 0.1f), steelDark);
            Lathe(ld, steelDark, lc + V(0, 0.35f, 0), new[] { (0.42f, 0f), (0.55f, 0.15f), (0.62f, 0.85f), (0.64f, 0.92f) }, 22);
            Lathe(ld, refractory, lc + V(0, 0.35f, 0), new[] { (0.64f, 0.92f), (0.55f, 0.94f), (0.52f, 0.86f) }, 22);
            ld.Disc(molten, lc + V(0, 1.2f, 0), 0.53f, 22, true);
            ld.Tube(steelDark, new[] { lc + V(-0.66f, 0.95f, 0), lc + V(-0.7f, 1.7f, 0), lc + V(-0.35f, 2.15f, 0), lc + V(0.35f, 2.15f, 0), lc + V(0.7f, 1.7f, 0), lc + V(0.66f, 0.95f, 0) }, 0.04f, 8);
            K.Put("Ladle", ld, lc + V(0, 0.8f, 0), f, MapKit.Col.Mesh, 1.2f);
            // soot round it all
            var so = new MB(K);
            for (int i = 0; i < 9; i++) DirtMark(so, soot, V(R(-15.3f, -9.5f), FL + 0.004f, R(19.6f, 24.4f)), R(0.6f, 1.8f), R(0.5f, 1.4f), 360 * R());
            for (int i = 0; i < 5; i++) PanelN(so, soot, V(-15.745f, R(0.6f, 2.2f), R(19.5f, 24.5f)), Vector3.right, R(0.8f, 1.8f), R(0.8f, 1.6f));
            K.Put("Furnace soot", so, V(-13f, FL, 22f), f, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ catwalks at 4.5 m: west, north, east walls and across the hall at z 22
        static void Catwalks()
        {
            var c = new GameObject("Catwalks").transform; c.SetParent(K.Root, false);
            var mb = new MB(K);
            var rl = new MB(K);
            void Deck(float x0, float z0, float x1, float z1)
            {
                mb.Box(V(x0, UF - 0.03f, z0), V(x1, UF, z1), diamond);
                bool alongZ = (z1 - z0) > (x1 - x0);
                if (alongZ) { mb.Box(V(x0, UF - 0.2f, z0), V(x0 + 0.06f, UF - 0.03f, z1), steelDark); mb.Box(V(x1 - 0.06f, UF - 0.2f, z0), V(x1, UF - 0.03f, z1), steelDark); }
                else { mb.Box(V(x0, UF - 0.2f, z0), V(x1, UF - 0.03f, z0 + 0.06f), steelDark); mb.Box(V(x0, UF - 0.2f, z1 - 0.06f), V(x1, UF - 0.03f, z1), steelDark); }
            }
            // (the crossing runs along the pits' south edge, 0.35 m over them: through a gap in its railing one falls in)
            const float cz0 = 19.5f, cz1 = 20.85f;
            Deck(HX0, 1f, -14.2f, HZ1);
            Deck(-14.2f, 28.55f, 4.2f, HZ1);
            Deck(4.2f, 9.4f, PX, HZ1);
            Deck(-14.2f, cz0, 4.2f, cz1);
            // brackets off the walls (arms under the deck, a brace down to the wall), rods up to the beam over the crossing
            foreach (var z in new[] { 8f, 10f, 14f, 16f, 18f, 22f, 24f, 26f })
            {
                mb.Box(V(HX0, UF - 0.26f, z - 0.03f), V(-14.2f, UF - 0.2f, z + 0.03f), steelDark);
                Strut(mb, steelDark, V(HX0, UF - 1.15f, z), V(-14.3f, UF - 0.26f, z), 0.06f);
            }
            foreach (var z in new[] { 10f, 14f, 16f, 18f, 22f, 24f, 26f })
            {
                mb.Box(V(4.2f, UF - 0.26f, z - 0.03f), V(PX, UF - 0.2f, z + 0.03f), steelDark);
                Strut(mb, steelDark, V(PX, UF - 1.15f, z), V(4.3f, UF - 0.26f, z), 0.06f);
            }
            foreach (var x in new[] { -12f, -8f, -4f, -1.5f })
            {
                mb.Box(V(x - 0.03f, UF - 0.26f, 28.55f), V(x + 0.03f, UF - 0.2f, HZ1), steelDark);
                Strut(mb, steelDark, V(x, UF - 1.0f, HZ1), V(x, UF - 0.26f, 28.65f), 0.06f);
            }
            // the crossing hangs from the truss over it (z 20) on rods
            for (float x = -12.8f; x < 4f; x += 2.5f)
                foreach (var z in new[] { cz0 + 0.05f, cz1 - 0.05f }) mb.Tube(steelDark, new[] { V(x, UF - 0.03f, z), V(x, 7.95f, 20f + (z - 20f) * 0.08f) }, 0.014f, 5);
            K.Put("Catwalks", mb, V(-5, UF, 15), c, MapKit.Col.Mesh, 0.7f);
            // railings on the open sides; on the crossing's north side gaps over the casting pit (x -13.6..-12.4) and the shredder (x -4.1..-2.9)
            Railing(rl, new[] { V(-14.2f, UF, 1f), V(-14.2f, UF, cz0) });
            Railing(rl, new[] { V(-14.2f, UF, cz1), V(-14.2f, UF, 28.55f), V(4.2f, UF, 28.55f), V(4.2f, UF, cz1) });
            Railing(rl, new[] { V(HX0, UF, 1f), V(-14.2f, UF, 1f) });
            Railing(rl, new[] { V(-14.2f, UF, cz0), V(4.2f, UF, cz0) });
            Railing(rl, new[] { V(-14.2f, UF, cz1), V(4.2f, UF, cz1) }, 1.1f, (0.6f, 1.8f), (10.1f, 11.3f));
            Railing(rl, new[] { V(4.2f, UF, cz0), V(4.2f, UF, 9.4f) });
            Railing(rl, new[] { V(5.4f, UF, 9.4f), V(PX, UF, 9.4f) });
            K.Put("Catwalk railings", rl, V(-5, UF + 0.5f, 15), c, MapKit.Col.Mesh, 0.4f);
            // the stair up the east side (from z ~1.9 up to the deck at 9.4)
            Stair(c, "Catwalk stair", V(4.8f, UF, 9.4f), Vector3.forward, 1.1f, UF - FL);
        }

        // ------------------------------------------------------------------ what lies about the hall
        static void HallClutter()
        {
            var h = new GameObject("Hall things").transform; h.SetParent(K.Root, false);
            // pallet racking along the west wall by the door (two bays), boxes and drums on it
            var rk = new MB(K);
            foreach (var z in new[] { 1.0f, 3.6f, 6.2f })
                foreach (var x in new[] { -15.6f, -14.6f })
                    rk.Box(V(x, 0, z), V(x + 0.08f, 4.2f, z + 0.08f), machineBlue);
            foreach (var y in new[] { 1.45f, 2.9f })
                foreach (var x in new[] { -15.6f, -14.6f }) rk.Box(V(x, y, 1.0f), V(x + 0.08f, y + 0.12f, 6.28f), yellowPaint);
            for (int i = 0; i < 2; i++)
                foreach (var y in new[] { 1.57f, 3.02f })
                    rk.Box(V(-15.55f, y, 1.15f + i * 2.6f), V(-14.6f, y + 0.02f, 3.5f + i * 2.6f), wood);
            K.Put("Racking", rk, V(-15.1f, 2.1f, 3.6f), h, MapKit.Col.Mesh, 1f);
            K.Model("cardboard_box_01", V(-15.1f, 1.59f, 2.0f), 10, 0.55f, h, MapKit.Col.Box);
            K.Model("cardboard_box_01", V(-15.1f, 1.59f, 2.7f), -5, 0.5f, h, MapKit.Col.Box);
            K.Model("cardboard_box_01", V(-15.05f, 3.04f, 4.5f), 30, 0.55f, h, MapKit.Col.Box);
            K.Model("Barrel_01", V(-15.1f, 1.59f, 5.0f), 0, 0.9f, h, MapKit.Col.Box);
            K.Model("Barrel_01", V(-15.1f, FL, 4.4f), 40, 0.9f, h, MapKit.Col.Box);
            K.Model("Barrel_01", V(-15.1f, FL, 5.3f), 100, 0.9f, h, MapKit.Col.Box);
            // coils inside by the door, a stack of pallets, a broom, a wet floor sign, bins, a cart, crates
            var cl = new MB(K);
            Coil(cl, V(-5.0f, FL, 2.4f), 0.55f, 0.9f, false);
            Coil(cl, V(-3.6f, FL, 2.5f), 0.6f, 1.0f, false);
            K.Put("Hall coils", cl, V(-4.3f, 0.7f, 2.4f), h, MapKit.Col.Mesh, 1f);
            for (int i = 0; i < 5; i++) Pallet(h, V(-1.2f, FL + i * 0.145f, 1.4f), 90f + R(-4f, 4f));
            K.Model("plastic_broom", V(-15.6f, FL, 12.8f), 0, 1.35f, h, MapKit.Col.Box);
            K.Model("WetFloorSign_01", V(-7.5f, FL, 12.4f), 40, 0.62f, h, MapKit.Col.Box);
            K.Model("metal_trash_can", V(-0.6f, FL, 12.9f), 0, 0.85f, h, MapKit.Col.Box, keep: "metal_trash_can_rust");
            K.Model("industrial_storage_cart", V(-8.5f, FL, 18.0f), 80, 1.0f, h, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(2.6f, FL, 14.2f), 10, 0.32f, h, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(2.65f, FL + 0.32f, 14.25f), -5, 0.32f, h, MapKit.Col.Box);
            K.Model("korean_fire_extinguisher_01", V(-15.4f, FL, 19.2f), 90, 0.55f, h, MapKit.Col.Box);
            K.Model("korean_fire_extinguisher_01", V(5.35f, FL, 13.1f), -90, 0.55f, h, MapKit.Col.Box);
            // a steel work table with a vise near the press, signs on the walls, exit signs over the doors
            var tb = new MB(K);
            tb.Box(V(-3.6f, 0.86f, 12.2f), V(-1.6f, 0.9f, 13.0f), stainless);
            foreach (var x in new[] { -3.55f, -1.7f }) foreach (var z in new[] { 12.25f, 12.9f }) tb.Box(V(x, FL, z), V(x + 0.05f, 0.86f, z + 0.05f), steelDark);
            tb.Box(V(-3.5f, 0.9f, 12.4f), V(-3.2f, 1.05f, 12.7f), machineBlue);
            PanelN(tb, ppe, V(-15.74f, 1.8f, 8.6f), Vector3.right, 0.6f, 0.45f);
            PanelN(tb, lockout, V(PX - 0.01f, 1.6f, 11.0f), Vector3.left, 0.48f, 0.64f);
            PanelN(tb, exitGlow, V(2.0f, 2.6f, 0.26f), Vector3.forward, 0.6f, 0.22f);
            PanelN(tb, exitGlow, V(-0.5f, 2.6f, HZ1 - 0.06f), Vector3.back, 0.6f, 0.22f);
            PanelN(tb, exitGlow, V(12.5f, 2.5f, HZ1 - 0.06f), Vector3.back, 0.6f, 0.22f);
            K.Put("Hall bits", tb, V(-2.6f, 1f, 12.6f), h, MapKit.Col.Mesh, 1f);
            // pipes along the walls high up
            var pp = new MB(K);
            pp.Tube(rusty, new[] { V(HX0 + 0.25f, 6.0f, 0.5f), V(HX0 + 0.25f, 6.0f, HZ1 - 0.3f), V(4f, 6.0f, HZ1 - 0.3f) }, 0.07f, 10);
            pp.Tube(steelDark, new[] { V(HX0 + 0.25f, 5.75f, 0.5f), V(HX0 + 0.25f, 5.75f, HZ1 - 0.45f), V(4f, 5.75f, HZ1 - 0.45f) }, 0.045f, 8);
            pp.Tube(K.Plain("fl_airpipe", new Color(0.12f, 0.3f, 0.6f), 0.5f), new[] { V(HX1 - 0.2f, 3.2f, 0.5f), V(HX1 - 0.2f, 3.2f, HZ1 - 0.2f) }, 0.035f, 8);
            K.Put("Pipes", pp, V(-5, 6, 15), h, MapKit.Col.Mesh, 0.4f);
        }

        // ------------------------------------------------------------------ oil, grime, old stains (one under the press)
        static void Grime()
        {
            var g = new GameObject("Grime").transform; g.SetParent(K.Root, false);
            var mb = new MB(K);
            for (int i = 0; i < 22; i++) DirtMark(mb, grime, V(R(-15f, 5f), FL + 0.004f, R(0.8f, 28.8f)), R(0.6f, 2.2f), R(0.5f, 1.6f), 360 * R());
            for (int i = 0; i < 8; i++) FloorMark(mb, grime, V(R(-12.5f, -1f), FL + 0.004f, R(8.2f, 9.8f)), R(0.5f, 1.2f), R(0.4f, 0.9f), 360 * R());
            FloorMark(mb, oldBlood, V(-0.75f, FL + 0.004f, 10.6f), 1.2f, 0.7f, 15f);
            FloorMark(mb, oldBlood, V(-3.6f, FL + 0.004f, 20.1f), 0.9f, 0.6f, 70f);
            for (int i = 0; i < 6; i++) PanelN(mb, grime, V(HX0 + 0.005f, R(0.4f, 2.2f), R(7f, 28f)), Vector3.right, R(1f, 2.2f), R(0.8f, 1.6f));
            for (int i = 0; i < 5; i++) PanelN(mb, grime, V(R(-14f, -1f), R(0.4f, 2.2f), HZ1 - 0.005f), Vector3.back, R(1f, 2.2f), R(0.8f, 1.6f));
            K.Put("Grime", mb, V(-5, 0.5f, 15), g, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ around it
        static void Surroundings()
        {
            var s = new GameObject("Surroundings").transform; s.SetParent(K.Root, false);
            var spots = new List<Vector3>();
            void Scatter(float xa, float xb, float za, float zb, int n)
            {
                for (int i = 0; i < n; i++) spots.Add(V(Mathf.Lerp(xa, xb, R()), 0, Mathf.Lerp(za, zb, R())));
            }
            Scatter(-60, -26, -12, 62, 40);
            Scatter(26, 60, -12, 62, 40);
            Scatter(-26, 26, 38, 62, 26);
            Scatter(-90, 90, -55, -34, 40);
            spots.Sort((a, b) => (Mathf.FloorToInt(a.x / 30) * 100 + Mathf.FloorToInt(a.z / 30)).CompareTo(Mathf.FloorToInt(b.x / 30) * 100 + Mathf.FloorToInt(b.z / 30)));
            var tb = new MB(K);
            int key = int.MinValue, made = 0;
            Vector3 c0 = Vector3.zero;
            foreach (var p in spots)
            {
                int k = Mathf.FloorToInt(p.x / 30) * 100 + Mathf.FloorToInt(p.z / 30);
                if (k != key && !tb.Empty) { K.Put($"Trees {made++}", tb, c0, s, MapKit.Col.None, 0.04f); tb = new MB(K); }
                if (tb.Empty) c0 = p;
                key = k;
                Tree(tb, p, 8f + R() * 9f);
            }
            if (!tb.Empty) K.Put($"Trees {made}", tb, c0, s, MapKit.Col.None, 0.04f);
            var edge = new GameObject("Edge").transform; edge.SetParent(s, false);
            void Wall(Vector3 mn, Vector3 mx) { var go = new GameObject("Wall"); go.transform.SetParent(edge, false); var bc = go.AddComponent<BoxCollider>(); bc.center = (mn + mx) * 0.5f; bc.size = mx - mn; }
            Wall(V(-25, -1, -17), V(-24, 8, 35));
            Wall(V(24, -1, -17), V(25, 8, 35));
            Wall(V(-25, -1, -18), V(25, 8, -17));
            Wall(V(-25, -1, 35), V(25, 8, 36));
        }

        static void Tree(MB mb, Vector3 p, float h)
        {
            float r0 = h * 0.018f;
            mb.Cyl(bark, p, r0, h * 0.35f, 6, false);
            const int layers = 6;
            for (int i = 0; i < layers; i++)
            {
                float t0 = i / (float)layers, t1 = (i + 1.6f) / layers;
                float y0 = Mathf.Lerp(h * 0.18f, h * 0.92f, t0), y1 = Mathf.Lerp(h * 0.18f, h, Mathf.Min(1, t1));
                float r = h * 0.24f * (1 - t0 * 0.82f);
                const int seg = 9;
                var apex = p + Vector3.up * y1 + V(R() * 0.2f - 0.1f, 0, R() * 0.2f - 0.1f);
                float rot = R() * 6.28f;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = rot + k * 6.283f / seg, a1 = rot + (k + 1) * 6.283f / seg;
                    float ra = r * (0.78f + 0.4f * R()), rb = r * (0.78f + 0.4f * R());
                    var b0 = p + V(Mathf.Cos(a0) * ra, y0 - 0.25f * R(), Mathf.Sin(a0) * ra);
                    var b1 = p + V(Mathf.Cos(a1) * rb, y0 - 0.25f * R(), Mathf.Sin(a1) * rb);
                    mb.Tri(needles, b0, apex, b1, V2(0, 0), V2(0.5f, 1.5f), V2(1, 0));
                    mb.Tri(needles, b0, b1, p + Vector3.up * (y0 + 0.3f), V2(0, 0), V2(1, 0), V2(0.5f, 0.4f));
                }
            }
        }

        // ------------------------------------------------------------------ light
        static int flickers;
        // (173) as the slaughterhouse's
        static float LightCurve => MapKit.Env("BENCH_CURVE", 0.74f);
        static float LightScale => MapKit.Env("BENCH_SCALE", 1.0f);

        // A high-bay lamp hung from a truss, its lens's middle at c: `state` 0 lit with shadows, 1 lit, 2 flickering ("Flicker N": its lens "Tube on"
        // and its light switched by the game side), 3 dead.
        static void HighBay(Transform parent, Vector3 c, int state, float intensity, float range)
        {
            var go = new GameObject(state == 2 ? $"Flicker {flickers++}" : state == 3 ? "Dead high bay" : "High bay");
            go.transform.SetParent(parent, false);
            go.transform.position = c;
            var mb = new MB(K);
            mb.Tube(black, new[] { c + V(0, 0.62f, 0), V(c.x, 7.95f, c.z) }, 0.012f, 5);
            mb.Box(c + V(-0.14f, 0.42f, -0.12f), c + V(0.14f, 0.62f, 0.12f), housing);
            Lathe(mb, housing, c, new[] { (0.36f, 0f), (0.33f, 0.12f), (0.2f, 0.34f), (0.13f, 0.42f) }, 20, true, reflector);
            mb.Disc(lensDead, c + V(0, 0.02f, 0), 0.33f, 20, false);
            K.Put("Housing", mb, c, go.transform, MapKit.Col.Mesh, 0.3f, shadows: false);
            if (state == 3) return;
            var on = new MB(K);
            on.Disc(lens, c + V(0, 0.01f, 0), 0.32f, 20, false);
            on.Halo(K.Air("bay", Halide * 0.20f), c - V(0, 0.06f, 0), 1.25f); on.Shaft(K.Air("bay", Halide * 0.050f, true), c, 0.33f, c - V(0, 5.2f, 0), 3.0f);      // (173)
            K.Put("Tube on", on, c, go.transform, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            var l = K.Lamp("Light", LightType.Spot, c + V(0, -0.1f, 0), Quaternion.Euler(90f, 0f, 0f), Halide, intensity * 2.4f, range + 3f, 108f, state == 0, parent: go.transform, bounce: state == 2 ? 0.15f : 1.3f);
            Pixel(l);
        }

        // A fluorescent fitting: housing on two chains, two tubes. `state` 0 lit, 1 flickering, 2 dead (as the slaughterhouse's).
        static void Fitting(Transform parent, Vector3 c, float ceil, bool alongX, int state, float intensity, float range, bool shadows)
        {
            Vector3 ax = alongX ? Vector3.right : Vector3.forward, sd = alongX ? Vector3.forward : Vector3.right;
            var go = new GameObject(state == 1 ? $"Flicker {flickers++}" : state == 2 ? "Dead fitting" : "Fitting");
            go.transform.SetParent(parent, false);
            go.transform.position = c;
            var mb = new MB(K);
            mb.BoxTurned(c + V(0, 0.05f, 0), alongX ? V(1.3f, 0.09f, 0.24f) : V(0.24f, 0.09f, 1.3f), 0f, housing);
            foreach (var e in new[] { -0.5f, 0.5f }) mb.Tube(black, new[] { c + ax * e + V(0, 0.09f, 0), V(c.x, ceil, c.z) + ax * e }, 0.005f, 4);
            foreach (var e in new[] { -0.06f, 0.06f }) mb.Tube(tubeDead, new[] { c - ax * 0.6f + sd * e, c + ax * 0.6f + sd * e }, 0.0135f, 8);
            K.Put("Housing", mb, c, go.transform, MapKit.Col.Mesh, 0.3f, shadows: false);
            if (state == 2) return;
            var on = new MB(K);
            on.Halo(K.Air("fluor", Fluor * 0.10f), c - V(0, 0.05f, 0), 0.95f);
            foreach (var e in new[] { -0.06f, 0.06f }) on.Tube(tube, new[] { c - ax * 0.6f + sd * e, c + ax * 0.6f + sd * e }, 0.0145f, 8);
            K.Put("Tube on", on, c, go.transform, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            var l = K.Lamp("Light", LightType.Spot, c + V(0, -0.06f, 0), Quaternion.LookRotation(Vector3.down, Vector3.forward), Fluor, intensity * 3.6f, range + 1.5f, 156f, shadows, parent: go.transform, bounce: state == 1 ? 0.15f : 1.3f);
            Pixel(l);
        }

        static void Lights()
        {
            var l = new GameObject("Lights").transform; l.SetParent(K.Root, false);
            // the hall's high bays, three across under each truss: four still work (one casts shadows), one flickers, the rest are dead
            foreach (var z in Trusses)
                foreach (var x in new[] { -11f, -4.5f, 2f })
                {
                    int st = (x, z) switch
                    {
                        (-4.5f, 4f) => 0,
                        (2f, 12f) => 1,
                        (-11f, 12f) => 1,
                        (-4.5f, 20f) => 2,
                        (-11f, 28f) => 1,
                        _ => 3,
                    };
                    float k = (x, z) == (-11f, 12f) ? 0.8f : (x, z) == (-11f, 28f) ? 0.65f : 1.25f;
                    HighBay(l, V(x, 7.25f, z), st, k, 13f);
                }
            // the furnace's glow (and its melt's, the ladle's: baked)
            Pixel(K.Lamp("Furnace glow", LightType.Point, V(-13.2f, 2.6f, 24.2f), Quaternion.identity, Fire, 2.6f, 13f, 60f, true, parent: l, bounce: 1.3f));
            K.Lamp("Melt glow", LightType.Point, V(-13.4f, 3.0f, 27.4f), Quaternion.identity, Fire, 2.4f, 7f, 60f, false, realtime: false, parent: l);
            K.Lamp("Ladle glow", LightType.Point, V(-10.2f, 1.8f, 21.6f), Quaternion.identity, Fire, 1.5f, 5f, 60f, false, realtime: false, parent: l);
            K.Lamp("Beacon glow", LightType.Point, V(1.6f, 5.5f, 9f), Quaternion.identity, new Color(1f, 0.1f, 0.06f), 1.3f, 6f, 60f, false, realtime: false, parent: l);
            K.Lamp("Exit glow", LightType.Point, V(2.0f, 2.4f, 0.6f), Quaternion.identity, new Color(0.2f, 1f, 0.4f), 0.8f, 3.5f, 60f, false, realtime: false, parent: l);
            K.Lamp("Exit glow 2", LightType.Point, V(-0.5f, 2.4f, 29.2f), Quaternion.identity, new Color(0.2f, 1f, 0.4f), 0.8f, 3.5f, 60f, false, realtime: false, parent: l);
            K.Lamp("Exit glow 3", LightType.Point, V(12.5f, 2.3f, 29.2f), Quaternion.identity, new Color(0.2f, 1f, 0.4f), 0.7f, 3.5f, 60f, false, realtime: false, parent: l);
            RoomLights(l);                                        // the side bay's rooms (FactoryRooms.cs)
            // outside: the flood light on the west pole (shadows), one over the roller door; the far pole only baked; the moon through the skylights
            Pixel(K.Lamp("Flood light", LightType.Spot, V(-16.1f, 7.85f, -9.2f), Quaternion.LookRotation(V(0.55f, -0.7f, 1f)), Sodium, 2.4f, 24f, 75f, true, parent: l, bounce: 1.1f));
            Pixel(K.Lamp("Door lamp", LightType.Spot, V(-9.5f, 5.8f, -0.75f), Quaternion.LookRotation(V(0, -1, -0.5f)), Sodium, 1.6f, 11f, 100f, false, parent: l, bounce: 1.1f));
            K.Lamp("Far flood", LightType.Spot, V(17.1f, 7.85f, -9.2f), Quaternion.LookRotation(V(-0.5f, -0.75f, 0.9f)), Sodium, 1.8f, 22f, 75f, false, realtime: false, parent: l);
            K.Lamp("Moon", LightType.Directional, V(0, 30, 0), Quaternion.LookRotation(-new Vector3(-0.35f, 0.82f, 0.45f)), new Color(0.40f, 0.54f, 0.85f), 0.22f, 0f, 0f, false, realtime: false, parent: l);
            { // (173) their light in the air
                var ah = new MB(K); ah.Halo(K.Air("fire", Fire * 0.11f), V(-13f, 0.9f, 22f), 3.0f); ah.Halo(K.Air("fire", Fire * 0.11f), V(-13.4f, 2.6f, 26.6f), 1.8f); K.Put("Furnace haze", ah, V(-13f, 1.5f, 23f), l, MapKit.Col.None, 0.3f, false, false);
                var af = new MB(K); af.Halo(K.Air("flood", Sodium * 0.28f), V(-16.1f, 7.85f, -9.0f), 1.6f); af.Halo(K.Air("flood", Sodium * 0.28f), V(17.1f, 7.85f, -9.0f), 1.6f); af.Halo(K.Air("flood", Sodium * 0.28f), V(-9.5f, 5.7f, -0.95f), 1.0f); K.Put("Flood haze", af, V(0, 7f, -7f), l, MapKit.Col.None, 0.3f, false, false);
            }
            // reflection probes
            Probe(l, "Probe hall", V(-5f, 4.5f, 15f), V(21.6f, 9f, 29.6f), 256, 2);
            Probe(l, "Probe shop", V(10.9f, 2f, 5.4f), V(9.8f, 4f, 10.3f), 128, 2);
            Probe(l, "Probe break room", V(8.4f, 1.55f, 15.4f), V(4.9f, 3f, 9.3f), 128, 2); Probe(l, "Probe changing room", V(13.35f, 1.55f, 15.4f), V(4.9f, 3f, 9.3f), 128, 2);
            Probe(l, "Probe electrical", V(10.9f, 2f, 25f), V(9.8f, 4f, 9.5f), 128, 2);
            Probe(l, "Probe control", V(8.8f, UF + 1.4f, 16.6f), V(7f, 2.8f, 10f), 128, 2);
            Probe(l, "Probe outside", V(0, 8, 10), V(420, 90, 420), 128, 0);
        }

        internal static void Pixel(Light l) { l.renderMode = LightRenderMode.ForcePixel; }

        internal static void Probe(Transform parent, string name, Vector3 c, Vector3 size, int res, int importance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = c;
            var p = go.AddComponent<ReflectionProbe>();
            p.size = size;
            p.boxProjection = importance > 0;
            p.resolution = res;
            p.importance = importance;
            p.blendDistance = 1f;
            p.hdr = true;
            p.mode = ReflectionProbeMode.Baked;
        }

        internal static void Dome(Material sky, float r)
        {
            var mb = new MB(K);
            const int seg = 32, rings = 16;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    Vector3 P(int a, int b)
                    {
                        float th = Mathf.PI * b / rings, ph = 2 * Mathf.PI * a / seg;
                        return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)) * r;
                    }
                    mb.Quad(sky, P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                }
            var go = K.Put("Sky dome", mb, Vector3.zero, null, MapKit.Col.None, 1f, shadows: false, baked: false);
            var mr = go.GetComponent<MeshRenderer>();
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            K.Moving.Remove(mr);
            mr.enabled = false;
        }

        // (also what the game side sets for this map: keep them the same)
        static void Atmosphere(Material sky)
        {
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.02f, 0.02f, 0.022f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.024f;
            RenderSettings.fogColor = new Color(0.02f, 0.019f, 0.018f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            var sun = K.Root.Find("Lights/Moon");
            if (sun != null) RenderSettings.sun = sun.GetComponent<Light>();
        }
    }
}
