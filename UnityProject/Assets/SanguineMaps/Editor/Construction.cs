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
    /// (147) The building site map ("Hard Hat Area", Tunstall Meade): the first of ours by DAY. Stage 1: the place and its light; what will hurt people
    /// there is already an object of its own, named for the game side (rebar cages, the lift shaft, wet concrete, the crane's load, the table saw, the mixer).
    /// A walled plot between houses, x -23.4..23.4, z -12.4..35.4, the gate in the south; +z = into the site. Ground at 0 (a bumpy mesh, Hgt).
    ///   the frame     x -4.4..16.4, z 5.6..26.4: concrete columns every 5 m, slabs at 0.15 / 3.45 / 6.75 (the top one half poured: its east half is
    ///                 plywood on props with rebar laid on it, the north-east corner only joists), a stair (x -3.6..-1.2, z 22.1..25.9), an open lift
    ///                 shaft (x 1.4..3.6, z 23..25.6) down to starter bars at -1.5; scaffolds along the south and west sides, a steel stair up the west one;
    ///   the pit       x -22..-7.6, z 10..27, 2 m deep, a ramp down its south-east corner: foundation pads with bare rebar cages, a gangway over them;
    ///   the yard      z -12..5: the crane's load hanging over (-6.5, 0), mixer (west), table saw, skip and rubble chute, site office (south-east), toilets;
    ///   the crane     at (-14, 31.2), its jib out over the yard.
    /// Sun: high in the south-west, behind the player's left shoulder as they come in at (0, 0, -9) facing +z.
    /// bench: -executeMethod SanguineMaps.Construction.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static class Construction
    {
        static MapKit K;
        static System.Random rng;
        static readonly Vector3 ToSun = new Vector3(-0.52f, 0.76f, -0.50f).normalized;
        static readonly Color Amb = new(0.55f, 0.58f, 0.63f);              // daylight round things that aren't baked
        static readonly Color FlatAmbient = new(0.42f, 0.46f, 0.52f), Haze = new(0.70f, 0.77f, 0.83f);
        const float HazeK = 0.0052f;
        // the baked light as drawn (walls and CARLs alike): shade opened up as an eye used to it sees it, daylight held under white
        static float LightCurve => MapKit.Env("BENCH_CURVE", 0.63f); static float LightScale => MapKit.Env("BENCH_SCALE", 0.85f);

        const float F0 = 0.15f, F1 = 3.45f, F2 = 6.75f, TH = 0.25f;
        const float BX0 = -4.4f, BX1 = 16.4f, BZ0 = 5.6f, BZ1 = 26.4f;
        static readonly float[] CX = { -4f, 1f, 6f, 11f, 16f }, CZ = { 6f, 11f, 16f, 21f, 26f };
        const float SX0 = -3.6f, SX1 = -1.2f, SZ0 = 22.1f, SZ1 = 25.9f;     // the stair's hole
        const float LX0 = 1.4f, LX1 = 3.6f, LZ0 = 23f, LZ1 = 25.6f;         // the lift shaft
        const float EDX = 23.4f, EZ0 = -12.4f, EZ1 = 35.4f;                 // the hoarding
        const float PX0 = -20f, PX1 = -9.6f, PZ0 = 12f, PZ1 = 25f, PD = -2f; // the pit's floor (its sides slope 2 m out)

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots =
        {
            new(3.2f, 0.03f, -2.6f), new(-6.4f, 0.03f, 0.2f), new(-9.4f, 0.03f, -3.4f), new(7.3f, 0.03f, -1.6f), new(-14.8f, -1.95f, 16.4f),
            new(4f, F0, 12f), new(3.4f, F1, 7.4f), new(-1.5f, F2, 13.5f), new(15.6f, 0.32f, -9.3f),
        };

        static Material ground, conc, concForm, concFloor, kerb, asphalt, skipYel, rebar, rebarOver, rebarCap, rust, galv, steelDark, boards, ply, plyForm, timberYel, yellow, orange, orangeMesh,
            blue, navy, white, black, rubber, chrome, glass, cabGlass, net, brick, block, sand, blueTarp, storeRed, looBlue, looGreen, plastWhite, roofSheet, lino, lining,
            leaves, bark, lineWhite, wetConc, water, cementBag, plasterb, copper, chute, saw, warm, company, flats, safety, days, office, loo, plan, sExc, sOver, sEdge, sShaft, sSaw,
            sWet, sScaff, hazard, grime, mud, oldBlood, facBrick, facYellow, facOffice, facFlats, roofFelt;
        static HashSet<Material> woods;

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();
        static float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        static Transform Group(string n) { var g = new GameObject(n).transform; g.SetParent(K.Root, false); return g; }

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Construction", "Slaughterhouse", "GasStation") { SoftBakes = true };
                Factory.K = K;                                             // (the shape helpers shared with the factory ask it for the textures' scale)
                rng = new System.Random(1974);
                MapTex.Make(K, ToSun);
                K.Root = new GameObject("Construction").transform;
                Materials();
                Ground();
                Frame();
                Core();
                TopDeck();
                Scaffolds();
                Pit();
                Crane();
                Yard();
                Excavator(V(-17.2f, 0f, 6.3f), 4f);
                Office();
                Store();
                Toilets();
                Stacks();
                HazardParts();
                InsideFrame();
                Hoarding();
                Street();
                Neighbours();
                Lights();
                var sky = K.SkyDayMat(MapTex.SkyTexture(K), ToSun);
                sky.SetColor("_Ground", new Color(0.52f, 0.53f, 0.52f));
                Atmosphere(sky, true);
                Dome(sky, 250f);
                MapBake.LightProbeGrid(K, ProbeBoxes(), new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f)));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Construction.unity");
                Debug.Log($"MAP: building site laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 16f, 2048, 512, 4);
                    var probes = MapBake.SaveLightProbes(K, new Bounds(V(17f, 1.5f, -9.4f), V(6.2f, 2.8f, 2.5f)), 0.75f, 0.3f, new Color(0.004f, 0.004f, 0.004f), LightCurve, LightScale);
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K);
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_construction.bundle", prefab, sky, probes);
                    Atmosphere(sky, false);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_construction.thumb", V(4.5f, 3.4f, -10.5f), V(-3.5f, 5.2f, 12f));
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

        static (Vector3, Vector3, Vector3)[] ProbeBoxes() => new[]
        {
            // the open ground, at it and up to head height; high over all of it (thrown, falling, hung from the crane)
            (V(-23f, 0.2f, -12f), V(23f, 0.2f, 4.2f), V(2f, 1f, 2f)), (V(-23f, 0.8f, -12f), V(23f, 2.8f, 4.2f), V(2f, 1f, 2f)),
            (V(-23f, 0.25f, 27f), V(23f, 2.25f, 35f), V(2f, 1f, 2f)), (V(17f, 0.25f, 5.4f), V(23f, 2.25f, 26.4f), V(2f, 1f, 2f)),
            (V(-23f, 0.35f, 5.4f), V(-5f, 2.35f, 26.4f), V(2f, 1f, 2f)),
            (V(-24f, 5f, -13f), V(24f, 20f, 36f), V(4f, 5f, 4f)),
            // the pit (its floor 2 m down) and its ramp
            (V(-19.8f, -1.75f, 12.2f), V(-9.8f, -0.55f, 24.8f), V(1.25f, 0.6f, 1.26f)), (V(-12.4f, -1.2f, 6f), V(-9.8f, -0.2f, 11.5f), V(1.3f, 1f, 1.1f)),
            // the frame's three floors, the shaft, the scaffolds
            (V(-4.2f, F0 + 0.25f, 5.8f), V(16.2f, F0 + 2.65f, 26.2f), V(1.7f, 1.2f, 1.7f)), (V(-4.2f, F1 + 0.25f, 5.8f), V(16.2f, F1 + 2.65f, 26.2f), V(1.7f, 1.2f, 1.7f)),
            (V(-4.2f, F2 + 0.25f, 5.8f), V(16.2f, F2 + 2.25f, 26.2f), V(1.7f, 1f, 1.7f)), (V(1.8f, -1.2f, 23.4f), V(3.2f, 6.6f, 25.2f), V(0.7f, 1.3f, 0.9f)),
            (V(-4.2f, F1 + 0.2f, 4.3f), V(10.2f, F1 + 5.2f, 5.1f), V(2.05f, 1.25f, 0.8f)), (V(-5.9f, F1 + 0.2f, 6.2f), V(-5f, F1 + 5.2f, 18.4f), V(0.9f, 1.25f, 2.03f)),
            // the office
            (V(14.3f, 0.55f, -10.3f), V(19.8f, 2.15f, -8.4f), V(0.9f, 0.8f, 0.63f)),
        };

        static void Shots(string dir)
        {
            if (Environment.GetEnvironmentVariable("BENCH_POSE") == "1") Controls.PoseOver(); MapBake.BenchQuality();
            Debug.Log("MAP: ground under the CARLs: " + string.Join(", ", Spots.Select(s => $"({s.x}, {s.z}) {Hgt(s.x, s.z):0.000}")) + $"; the start {Hgt(0f, -9f):0.000}");
            var men = MapBake.Mannequins(Spots);
            string only = Environment.GetEnvironmentVariable("BENCH_ONLY"); void S(string n, Vector3 a, Vector3 b, float fov = 65f) { if (string.IsNullOrEmpty(only) || only.Split(',').Contains(n)) MapBake.Shot(dir, n, a, b, fov); }
            S("start", V(0, 1.7f, -9f), V(0, 3.6f, 8f), 75f);
            S("startleft", V(0, 1.7f, -8f), V(-13f, 3f, 8f), 70f);
            S("startright", V(1, 1.7f, -7f), V(15f, 1.6f, -3f), 70f);
            S("back", V(0, 1.7f, 2f), V(0f, 3.2f, -14f), 75f);
            S("mixer", V(-5.5f, 1.7f, -6f), V(-10f, 0.8f, -2f));
            S("saw", V(4.2f, 1.7f, -2.4f), V(7f, 0.8f, 0.4f));
            S("office", V(14.5f, 1.7f, -4.5f), V(17f, 1.4f, -8.5f));
            S("inoffice", V(14.6f, 1.95f, -8.6f), V(19.5f, 1.2f, -9.8f), 75f);
            S("excavator", V(-10.5f, 1.8f, 4.5f), V(-17f, 1.4f, 8f));
            S("pit", V(-7.6f, 1.7f, 9.5f), V(-16f, -1.4f, 19f), 70f);
            S("rebar", V(-14.6f, -0.3f, 20.6f), V(-17.6f, -1.1f, 18.4f));
            S("st_crane", V(-1.9f, 1.75f, 1.3f), V(-3.6f, 0.9f, 0.9f), 55f); S("st_cranenear", V(-2.75f, 1.62f, 0.95f), V(-3.45f, 1.0f, 0.95f), 50f); S("st_saw", V(4.7f, 1.6f, 1.0f), V(6.7f, 0.75f, 0.1f), 50f); S("st_mixer", V(-11.4f, 1.5f, 0.6f), V(-10.1f, 0.9f, -1.0f), 55f); S("st_mixernear", V(-10.95f, 1.45f, -1.35f), V(-10.1f, 0.92f, -1.15f), 45f); S("st_mixerside", V(-10.9f, 1.25f, -0.35f), V(-10.05f, 0.85f, -1.15f), 50f);
            S("boards", V(2.5f, 1.7f, 20.2f), V(2.5f, 1.1f, 23f), 55f);
            {
                // the templates, laid out on the ground by the gate
                var all = K.Root.GetComponentsInChildren<Transform>(true).First(x => x.name == "Hazard parts"); var made = new List<GameObject>(); int i = 0;
                foreach (Transform t in all)
                {
                    var go = UnityEngine.Object.Instantiate(t.gameObject, K.Root); bool small = t.name.StartsWith("Gob") || t.name.StartsWith("Slop") || t.name.StartsWith("Splat") || t.name.StartsWith("Dust");
                    var p = small ? V(-0.5f + (i % 8) * 0.17f, 0, -7.0f + (i / 8 % 3) * 0.2f) : V(-1.6f + (i % 5) * 0.7f, 0, -5.6f); if (t.name == "Load pallet") p = V(-2.0f, 0, -4.6f); if (t.name == "Slings empty") p = V(1.4f, 0, -4.8f);
                    p.y = Hgt(p.x, p.z) + (t.name == "Slings empty" ? 1.9f : t.name.StartsWith("Block") ? 0.12f : t.name == "Load pallet" ? 0.12f : t.name.Contains("plat") ? 0.03f : 0.05f);
                    go.transform.position = p; go.SetActive(true); made.Add(go); i++;
                }
                S("parts", V(0.1f, 1.5f, -8.4f), V(-0.2f, 0.1f, -5.4f), 60f); S("parts_near", V(0.1f, 0.45f, -7.7f), V(0.1f, 0.03f, -6.85f), 60f); foreach (var go in made) if (go.name.StartsWith("Dust")) { var q = go.transform.position; S("dust_near", q + V(0.05f, 0.12f, -0.16f), q, 40f); break; }
                foreach (var go in made) UnityEngine.Object.DestroyImmediate(go);
            }
            S("gangway", V(-8.2f, 1.8f, 18.6f), V(-18f, -0.6f, 18.6f));
            S("ground", V(-2f, 1.8f, 8f), V(8f, 1.5f, 20f), 75f);
            S("core", V(6.2f, 1.8f, 18.5f), V(0f, 1.6f, 24.5f), 70f);
            S("shaft", V(2.5f, F1 + 1.6f, 22.6f), V(2.5f, -1.5f, 24.4f), 70f);
            S("first", V(-3f, F1 + 1.7f, 9.5f), V(11f, F1 + 1.2f, 15f), 75f);
            S("props", V(5f, F1 + 1.5f, 17.5f), V(12f, F1 + 1.6f, 9f), 70f);
            S("top", V(-3.4f, F2 + 1.7f, 18f), V(9f, F2 + 0.6f, 9f), 75f);
            S("topeast", V(8.5f, F2 + 1.7f, 7f), V(13f, F2 - 0.4f, 20f), 75f);
            S("scaffold", V(-4f, F1 + 1.6f, 4.7f), V(8f, F1 + 1.2f, 4.7f), 70f);
            S("overyard", V(-1.4f, F2 + 1.7f, 6.3f), V(-4f, 0f, -8f), 80f);
            S("overpit", V(-5.3f, F1 + 1.6f, 9f), V(-15f, -1f, 19f), 75f);
            S("crane", V(-9f, 1.7f, 27.5f), V(-14f, 13f, 31f), 75f);
            S("east", V(20f, 1.7f, 3f), V(19.5f, 1.2f, 20f), 70f);
            S("toilets", V(18.2f, 1.6f, 2.4f), V(22f, 1.2f, 3.4f));
            S("token", V(20.85f, 1.35f, 4.55f), V(21.95f, 0.95f, 4.55f));
            S("wide", V(24f, 22f, -24f), V(-2f, 0f, 10f), 60f);
            S("wideback", V(-30f, 24f, 42f), V(-2f, 0f, 8f), 60f);
            S("sky", V(0, 1.7f, 0f), V(-3f, 6f, 9f), 90f);
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            ground = K.GroundMat("cs_ground", "Dirt", new Color(1f, 0.97f, 0.93f), "Gravel043", new Color(1.12f, 1.05f, 0.95f), "Grass004", new Color(0.82f, 0.86f, 0.72f), new Vector4(0.36f, 0.55f, 0.8f, 0));
            conc = K.Surface("Concrete034", 3.0f, new Color(0.80f, 0.785f, 0.75f), 0.6f, 1f, key: "cs_conc");
            concForm = K.Surface("Concrete046", 2.4f, new Color(0.70f, 0.70f, 0.70f), 0.6f, 1f, key: "cs_concform");
            concFloor = K.Surface("Concrete036", 3.4f, new Color(0.98f, 0.97f, 0.95f), 0.55f, 1f, key: "cs_concfloor");
            kerb = K.Surface("Concrete034", 1.6f, new Color(0.66f, 0.65f, 0.62f), 0.7f, 1f, key: "cs_kerb");
            asphalt = K.Surface("Asphalt031", 3.0f, new Color(0.78f, 0.78f, 0.78f), 0.6f, 1f, big: true, key: "cs_asphalt");
            rebar = K.Surface("Rust004", 0.35f, new Color(1.55f, 1.4f, 1.25f), 0.6f, 1f, 0.1f, 1.6f, key: "cs_rebar");
            rebarOver = K.Surface("Rust004", 0.35f, new Color(1.55f, 1.4f, 1.25f), 0.6f, 1f, 0.1f, 1.6f, key: "cs_rebar_over"); rebarOver.renderQueue = 2504;
            rebarCap = K.Plain("cs_rebarcap", new Color(0.95f, 0.36f, 0.05f), 0.5f);
            rust = K.Surface("Rust004", 1.2f, new Color(1.2f, 1.1f, 1.0f), 0.5f, 1f, 0.15f, key: "cs_rust");
            galv = K.Surface("Metal009", 0.5f, new Color(0.86f, 0.87f, 0.88f), 0.35f, 0.7f, 0.45f, key: "cs_galv");
            steelDark = K.Surface("Metal049B", 1.4f, new Color(0.24f, 0.25f, 0.27f), 0.4f, 0.8f, 0.25f, key: "cs_steeldark");
            boards = K.Surface("Boards", 1.2f, Color.white, 0f, 1f, 0f, key: "cs_boards");
            ply = K.Surface("Plywood", 2.44f, Color.white, 0f, 1f, 0f, key: "cs_ply", big: true);
            plyForm = K.Surface("Plywood", 2.44f, new Color(0.66f, 0.47f, 0.33f), 0f, 0.8f, 0f, key: "cs_plyform", big: true);
            timberYel = K.Surface("Boards", 1.2f, new Color(1.25f, 1.0f, 0.42f), 0f, 0.9f, 0f, key: "cs_h20");
            yellow = K.Surface("Metal049B", 1.8f, new Color(0.90f, 0.60f, 0.07f), 0.35f, 0.8f, 0f, key: "cs_yellow");
            skipYel = K.Surface("PaintedMetal012", 0.9f, new Color(0.92f, 0.68f, 0.14f), 0.4f, 0.9f, 0.05f, key: "cs_skipyel");
            orange = K.Plain("cs_orange", new Color(0.94f, 0.33f, 0.06f), 0.45f);
            orangeMesh = K.Surface("BarrierMesh", 0.4f, Color.white, 0f, 1f, 0f, key: "cs_barrier", cutout: 0.5f);
            blue = K.Surface("Metal049B", 2.4f, new Color(0.14f, 0.30f, 0.52f), 0.45f, 0.9f, 0f, key: "cs_blue");
            navy = K.Surface("Metal049B", 2.4f, new Color(0.10f, 0.19f, 0.36f), 0.5f, 0.9f, 0.0f, key: "cs_navy");
            storeRed = K.Surface("PaintedMetal004", 2.0f, new Color(0.60f, 0.50f, 0.47f), 0.45f, 0.9f, 0.05f, key: "cs_storered"); storeRed.SetFloat("_OffF", -0.55f);
            white = K.Surface("Metal049B", 1.8f, new Color(0.86f, 0.86f, 0.84f), 0.4f, 0.85f, 0.0f, key: "cs_white");
            black = K.Plain("cs_black", new Color(0.045f, 0.045f, 0.05f), 0.35f);
            rubber = K.Plain("cs_rubber", new Color(0.06f, 0.058f, 0.055f), 0.2f);
            chrome = K.Plain("cs_chrome", new Color(0.72f, 0.73f, 0.74f), 0.85f, 0.7f);
            glass = K.GlassMat("cs_glass", new Color(0.6f, 0.66f, 0.64f, 0.1f), 0.35f);
            cabGlass = K.GlassMat("cs_cabglass", new Color(0.16f, 0.21f, 0.22f, 0.42f), 0.3f);
            net = K.Surface("Netting", 0.24f, Color.white, 0.2f, 1f, 0f, key: "cs_net", cutout: 0.5f);
            brick = K.Surface("Bricks105", 1.7f, new Color(0.86f, 0.62f, 0.52f), key: "cs_brick");
            block = K.Surface("Concrete034", 0.9f, new Color(0.72f, 0.71f, 0.68f), 0.8f, 1f, key: "cs_block");
            sand = K.Surface("Dirt", 1.6f, new Color(1.55f, 1.35f, 0.98f), 0.8f, 1f, 0f, 0.6f, key: "cs_sand");
            blueTarp = K.Plain("cs_tarp", new Color(0.08f, 0.24f, 0.60f), 0.45f);
            looBlue = K.Plain("cs_looblue", new Color(0.09f, 0.29f, 0.60f), 0.4f);
            looGreen = K.Plain("cs_loogreen", new Color(0.10f, 0.42f, 0.27f), 0.4f);
            plastWhite = K.Plain("cs_plastwhite", new Color(0.80f, 0.80f, 0.78f), 0.5f);
            roofSheet = K.Surface("CorrugatedSteel005", 1.4f, new Color(0.7f, 0.72f, 0.74f), 0.5f, 0.9f, 0.2f, key: "cs_roofsheet");
            lino = K.Surface("Concrete034", 2.0f, new Color(0.42f, 0.44f, 0.46f), 0.4f, 0.8f, key: "cs_lino");
            lining = K.Surface("Metal049B", 1.8f, new Color(0.76f, 0.75f, 0.70f), 0.5f, 0.9f, 0f, key: "cs_lining");
            leaves = K.Ambient(K.Surface("Leaves", 1f, new Color(1.1f, 1.1f, 1.0f), 0.2f, 1f, 0f, 0.6f, key: "cs_leaves", cutout: 0.42f), new Color(0.46f, 0.53f, 0.50f));
            bark = K.Surface("Dirt", 0.8f, new Color(0.62f, 0.60f, 0.56f), key: "cs_bark");
            lineWhite = K.Painted(K.Plain("cs_linewhite", new Color(0.72f, 0.72f, 0.69f), 0.3f));
            wetConc = K.Surface("Concrete034", 2.2f, new Color(0.40f, 0.40f, 0.385f), 0.08f, 0.35f, 0f, 1.5f, key: "cs_wetconc");
            water = K.Plain("cs_water", new Color(0.075f, 0.07f, 0.055f), 0.96f);
            cementBag = K.Plain("cs_cementbag", new Color(0.63f, 0.57f, 0.47f), 0.15f);
            plasterb = K.Plain("cs_plasterboard", new Color(0.66f, 0.63f, 0.57f), 0.15f);
            copper = K.Plain("cs_copper", new Color(0.62f, 0.34f, 0.2f), 0.6f, 0.5f);
            chute = K.Plain("cs_chute", new Color(0.88f, 0.66f, 0.10f), 0.35f);
            saw = K.Surface("Metal009", 0.4f, new Color(0.8f, 0.8f, 0.8f), 0.2f, 0.45f, 0.5f, key: "cs_saw");
            warm = K.Glow("cs_warm", new Color(1f, 0.92f, 0.76f), new Color(1.6f, 1.25f, 0.75f), bakes: false);
            company = K.Sign("cs_company", "company.png", 0f, smooth: 0.35f);
            flats = K.Sign("cs_flats", "flats.png", 0f, smooth: 0.35f);
            safety = K.Sign("cs_safety", "safety.png", 0f, smooth: 0.35f);
            days = K.Sign("cs_days", "days.png", 0f, smooth: 0.35f);
            office = K.Sign("cs_office", "office.png", 0f, smooth: 0.35f);
            loo = K.Sign("cs_loo", "loo.png", 0f, smooth: 0.35f);
            plan = K.Sign("cs_plan", "plan.png", 0f, smooth: 0.1f);
            sExc = K.Sign("cs_sexc", "excavation.png", 0f, smooth: 0.35f);
            sOver = K.Sign("cs_sover", "overhead.png", 0f, smooth: 0.35f);
            sEdge = K.Sign("cs_sedge", "edge.png", 0f, smooth: 0.35f);
            sShaft = K.Sign("cs_sshaft", "shaft.png", 0f, smooth: 0.35f);
            sSaw = K.Sign("cs_ssaw", "saw.png", 0f, smooth: 0.35f);
            sWet = K.Sign("cs_swet", "wet.png", 0f, smooth: 0.35f);
            sScaff = K.Sign("cs_sscaff", "scaffold.png", 0f, smooth: 0.35f);
            hazard = K.Sign("cs_hazard", "hazard.png", 0f, smooth: 0.3f);
            facBrick = K.Sign("cs_facbrick", "facade_brick.png", 0f, smooth: 0.2f);
            facYellow = K.Sign("cs_facyellow", "facade_yellow.png", 0f, smooth: 0.2f);
            facOffice = K.Sign("cs_facoffice", "facade_office.png", 0f, smooth: 0.35f);
            facFlats = K.Sign("cs_facflats", "facade_flats.png", 0f, smooth: 0.2f);
            roofFelt = K.Surface("Asphalt033", 3.0f, new Color(0.9f, 0.9f, 0.9f), key: "cs_rooffelt");
            grime = K.DecalMat("cs_grime", new Color(0.13f, 0.11f, 0.085f), 0.5f, 0.7f);
            mud = K.DecalMat("cs_mud", new Color(0.21f, 0.175f, 0.14f), 0.55f, 0.8f);
            oldBlood = K.DecalMat("cs_oldblood", new Color(0.10f, 0.018f, 0.012f), 0.6f, 0.4f);
            woods = new HashSet<Material> { boards, timberYel };
            Controls.Look(Amb);
        }

        // ------------------------------------------------------------------ mesh helpers
        /// <summary>A bar from a to b, `w` wide and `h` high (along `up`), its texture running along it. Boards take one board of the Boards texture each.</summary>
        static void Beam(MB mb, Material m, Vector3 a, Vector3 b, float w, float h, Vector3? up = null)
        {
            var d = b - a; float L = d.magnitude;
            if (L < 1e-4f) return;
            d /= L;
            var u = up ?? (Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up);
            var r = Vector3.Cross(u, d).normalized; u = Vector3.Cross(d, r);
            float t = K.TileOf(m), v0 = R(), v1 = v0 + L / t;
            bool wd = woods.Contains(m);
            void Side(Vector3 n, Vector3 s, float off, float wide)
            {
                float s0 = wd ? rng.Next(8) * 0.125f + 0.008f : R();
                float s1 = s0 + (wd ? Mathf.Min(wide / t, 0.108f) : wide / t);
                Vector3 o = n * off, hs = s * (wide * 0.5f);
                Face(mb, m, n, a + o - hs, b + o - hs, b + o + hs, a + o + hs, V2(s0, v0), V2(s0, v1), V2(s1, v1), V2(s1, v0));
            }
            Side(u, r, h * 0.5f, w); Side(-u, r, h * 0.5f, w); Side(r, u, w * 0.5f, h); Side(-r, u, w * 0.5f, h);
            Vector3 x = r * (w * 0.5f), y = u * (h * 0.5f);
            float e0 = R(), eu = Mathf.Min(w / t, 0.1f), ev = h / t;
            foreach (var (p, n) in new[] { (a, -d), (b, d) })
                Face(mb, m, n, p - x - y, p - x + y, p + x + y, p + x - y, V2(e0, e0), V2(e0, e0 + ev), V2(e0 + eu, e0 + ev), V2(e0 + eu, e0));
        }

        static void TriF(MB mb, Material m, Vector3 want, Vector3 a, Vector3 b, Vector3 c)
        {
            float t = K.TileOf(m);
            Vector2 U(Vector3 p) => Mathf.Abs(want.x) > 0.7f ? V2(p.z / t, p.y / t) : Mathf.Abs(want.y) > 0.7f ? V2(p.x / t, p.z / t) : V2(p.x / t, p.y / t);
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), want) >= 0f) mb.Tri(m, a, b, c, U(a), U(b), U(c)); else mb.Tri(m, a, c, b, U(a), U(c), U(b));
        }

        /// <summary>A side view (points: forward, up) made x0..x1 wide.</summary>
        static void Extrude(MB mb, Material m, IList<Vector2> poly, float x0, float x1, Material cap = null)
        {
            var p = poly.ToList();
            float area = 0f;
            for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; area += a.x * b.y - b.x * a.y; }
            if (area < 0f) p.Reverse();
            float t = K.TileOf(m), along = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count];
                float l = (b - a).magnitude;
                if (l < 1e-5f) continue;
                Face(mb, m, V(0, -(b.x - a.x), b.y - a.y), V(x0, a.y, a.x), V(x0, b.y, b.x), V(x1, b.y, b.x), V(x1, a.y, a.x), V2(x0 / t, along / t), V2(x0 / t, (along + l) / t), V2(x1 / t, (along + l) / t), V2(x1 / t, along / t));
                along += l;
            }
            var idx = Enumerable.Range(0, p.Count).ToList();
            float Cr(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            int guard = 0;
            while (idx.Count > 2 && guard++ < 500)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    Vector2 a = p[idx[(i + idx.Count - 1) % idx.Count]], b = p[idx[i]], c = p[idx[(i + 1) % idx.Count]];
                    if (idx.Count > 3)
                    {
                        if (Cr(a, b, c) <= 1e-9f) continue;
                        bool holds = false;
                        foreach (int j in idx) { var q = p[j]; if (q == a || q == b || q == c) continue; if (Cr(a, b, q) >= 0 && Cr(b, c, q) >= 0 && Cr(c, a, q) >= 0) { holds = true; break; } }
                        if (holds) continue;
                    }
                    foreach (var (x, n) in new[] { (x0, Vector3.left), (x1, Vector3.right) }) TriF(mb, cap ?? m, n, V(x, a.y, a.x), V(x, b.y, b.x), V(x, c.y, c.x));
                    idx.RemoveAt(i); cut = true; break;
                }
                if (!cut) break;
            }
        }

        /// <summary>Everything put into `mb` from vertex `from` on, turned and moved.</summary>
        static void Place(MB mb, int from, Vector3 at, Quaternion q) { for (int i = from; i < mb.V.Count; i++) { mb.V[i] = q * mb.V[i] + at; mb.N[i] = q * mb.N[i]; } }

        static void Pipe(MB mb, Material m, Vector3 a, Vector3 b, float r, int seg = 8, bool caps = true)
        {
            mb.Tube(m, new[] { a, b }, r, seg);
            if (caps) { var d = (b - a).normalized; CapDisc(mb, m, a, -d, r, seg); CapDisc(mb, m, b, d, r, seg); }
        }
        static void Ram(MB mb, Vector3 a, Vector3 b, float r) { var m = Vector3.Lerp(a, b, 0.56f); Pipe(mb, black, a, m, r, 10); Pipe(mb, chrome, m, b, r * 0.55f, 10); }

        /// <summary>A slab with square holes: top, soffit, and the edges all round it and its holes.</summary>
        static void Slab(MB mb, float x0, float z0, float x1, float z1, float y0, float y1, Material top, Material bottom, Material edge, params (float x0, float z0, float x1, float z1)[] holes)
        {
            var xs = new SortedSet<float> { x0, x1 }; var zs = new SortedSet<float> { z0, z1 };
            foreach (var h in holes) { foreach (var x in new[] { h.x0, h.x1 }) if (x > x0 && x < x1) xs.Add(x); foreach (var z in new[] { h.z0, h.z1 }) if (z > z0 && z < z1) zs.Add(z); }
            var X = xs.ToArray(); var Z = zs.ToArray();
            bool Solid(int i, int k)
            {
                if (i < 0 || k < 0 || i >= X.Length - 1 || k >= Z.Length - 1) return false;
                float cx = (X[i] + X[i + 1]) * 0.5f, cz = (Z[k] + Z[k + 1]) * 0.5f;
                foreach (var h in holes) if (cx > h.x0 && cx < h.x1 && cz > h.z0 && cz < h.z1) return false;
                return true;
            }
            for (int i = 0; i < X.Length - 1; i++)
                for (int k = 0; k < Z.Length - 1; k++)
                    if (Solid(i, k)) mb.Box(V(X[i], y0, Z[k]), V(X[i + 1], y1, Z[k + 1]), Solid(i + 1, k) ? null : edge, Solid(i - 1, k) ? null : edge, top, bottom, Solid(i, k + 1) ? null : edge, Solid(i, k - 1) ? null : edge);
        }

        /// <summary>One reinforcing bar standing at `foot`, `h` high (a little out of true), an orange cap on it or not.</summary>
        // (148) while `bare` is a list, bars nobody capped go into it instead of the mesh: PutBars makes them objects of their own, a few together,
        // a marker "Bar" at each tip (its up = the bar's way, its scale = radius, length, radius). The game side puts the game's own impaler on
        // them as somebody comes near (its colliders in place of the mesh one), so people can be run through on them.
        static List<(Vector3 a, Vector3 b, float r)> bare;
        static int barNo;
        static void PutBars(Transform parent, int most = 12)
        {
            var all = bare; bare = null;
            if (all == null || all.Count == 0) return;
            // (a row, a ring: neighbours together. Along whichever way they stretch most)
            float dx = all.Max(q => q.a.x) - all.Min(q => q.a.x), dz = all.Max(q => q.a.z) - all.Min(q => q.a.z);
            if (all.Count > most) all = all.OrderBy(q => dx > dz ? Mathf.Round(q.a.x * 4f) * 100f + q.a.z : Mathf.Round(q.a.z * 4f) * 100f + q.a.x).ToList();
            int parts = Mathf.CeilToInt(all.Count / (float)most);
            for (int k = 0; k < parts; k++)
            {
                var some = all.Skip(k * all.Count / parts).Take((k + 1) * all.Count / parts - k * all.Count / parts).ToList();
                var mb = new MB(K); var mid = Vector3.zero;
                foreach (var (a, b, r) in some) { mb.Tube(rebar, new[] { a, b }, r, 6); CapDisc(mb, rebar, b, Vector3.up, r, 6); mid += (a + b) * 0.5f; }
                mid /= some.Count;
                var go = K.Put($"Bars {barNo++}", mb, mid, parent, MapKit.Col.Mesh, 0.35f);
                foreach (var (a, b, r) in some)
                {
                    var m = Marker("Bar", b, go.transform, Quaternion.FromToRotation(Vector3.up, (b - a).normalized));
                    m.localScale = V(r, (b - a).magnitude, r);
                    // (one with somebody on it is drawn once more, after our holes in him (2502): the bar shows down in the hole it goes through; lit by the
                    // light probes, and the sun by _SunK, as Unity's shadows don't reach what is drawn that late)
                    var ov = new MB(K); ov.Tube(rebar, new[] { a, b }, r + 0.0004f, 6); CapDisc(ov, rebar, b + V(0, 0.0004f, 0), Vector3.up, r + 0.0004f, 6);
                    var og = K.Put("Bar over", ov, (a + b) * 0.5f, go.transform, MapKit.Col.None, shadows: false, baked: false);
                    var or = og.GetComponent<MeshRenderer>(); or.sharedMaterial = rebarOver; or.lightProbeUsage = LightProbeUsage.BlendProbes; og.SetActive(false);
                }
            }
        }

        static void Bar(MB mb, Vector3 foot, float h, float r = 0.011f, bool cap = false, float lean = 0.012f)
        {
            var top = foot + V(R(-lean, lean) * h, h, R(-lean, lean) * h);
            if (!cap && bare != null) { bare.Add((foot, top, r)); return; }
            mb.Tube(rebar, new[] { foot, top }, r, 6);
            CapDisc(mb, rebar, top, Vector3.up, r, 6);
            if (cap) { mb.Cyl(rebarCap, top - V(0, 0.05f, 0), r * 1.7f, 0.05f, 8, false); mb.Cyl(rebarCap, top, r * 3.2f, 0.018f, 10, true, true); }
        }
        /// <summary>A square cage of `n` x `n` (its outer ring) upright bars, ties round it.</summary>
        static void Cage(MB mb, Vector3 foot, float half, float h, int n, bool caps)
        {
            for (int i = 0; i < n; i++) for (int k = 0; k < n; k++)
                if (i == 0 || k == 0 || i == n - 1 || k == n - 1) Bar(mb, foot + V(Mathf.Lerp(-half, half, i / (n - 1f)), 0, Mathf.Lerp(-half, half, k / (n - 1f))), h + R(-0.05f, 0.05f), 0.011f, caps && R() < 0.85f);
            for (float y = 0.12f; y < h * 0.72f; y += 0.2f)
            {
                float e = half + 0.016f; var c = foot + V(0, y + R(-0.015f, 0.015f), 0);
                mb.Tube(rebar, new[] { c + V(-e, 0, -e), c + V(e, 0, -e) }, 0.005f, 5); mb.Tube(rebar, new[] { c + V(e, 0, -e), c + V(e, 0, e) }, 0.005f, 5);
                mb.Tube(rebar, new[] { c + V(e, 0, e), c + V(-e, 0, e) }, 0.005f, 5); mb.Tube(rebar, new[] { c + V(-e, 0, e), c + V(-e, 0, -e) }, 0.005f, 5);
            }
        }

        /// <summary>Guard rails along `pts`: steel posts, two timber rails, a toe board, orange mesh on them if wanted; `gaps` metres along it left open.</summary>
        static void Guard(Transform parent, string name, IList<Vector3> pts, bool mesh, params (float a, float b)[] gaps)
        {
            var mb = new MB(K); var ms = new MB(K);
            float at = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1]; float len = (b - a).magnitude; var d = (b - a) / len; var s = Vector3.Cross(Vector3.up, d);
                var cuts = new List<float> { 0, len };
                foreach (var g in gaps) foreach (var c in new[] { g.a - at, g.b - at }) if (c > 0 && c < len) cuts.Add(c);
                cuts.Sort();
                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    float u0 = cuts[k], u1 = cuts[k + 1], mid = at + (u0 + u1) * 0.5f;
                    if (u1 - u0 < 0.05f || gaps.Any(g => mid > g.a && mid < g.b)) continue;
                    int n = Mathf.Max(1, Mathf.CeilToInt((u1 - u0) / 2.1f));
                    for (int q = 0; q <= n; q++)
                    {
                        var p = a + d * Mathf.Lerp(u0 + 0.03f, u1 - 0.03f, q / (float)n);
                        Pipe(mb, galv, p, p + Vector3.up * 1.15f, 0.021f, 8);
                        mb.Box(p + V(-0.06f, 0, -0.06f), p + V(0.06f, 0.012f, 0.06f), galv);
                    }
                    Vector3 p0 = a + d * u0, p1 = a + d * u1;
                    foreach (var y in new[] { 0.55f, 1.05f }) Beam(mb, boards, p0 + s * 0.035f + V(0, y + R(-0.02f, 0.02f), 0), p1 + s * 0.035f + V(0, y + R(-0.02f, 0.02f), 0), 0.035f, 0.1f);
                    Beam(mb, boards, p0 + s * 0.035f + V(0, 0.09f, 0), p1 + s * 0.035f + V(0, 0.09f, 0), 0.03f, 0.17f);
                    if (mesh) Sheet(ms, orangeMesh, p0 - s * 0.03f + V(0, 0.08f, 0), p1 - s * 0.03f + V(0, 0.08f, 0), 0.98f);
                }
                at += len;
            }
            K.Put(name, mb, pts[0], parent, MapKit.Col.Mesh, 0.4f);
            if (!ms.Empty) K.Put(name + " mesh", ms, pts[0], parent, MapKit.Col.Soft, 0.3f, baked: false, ambient: Amb);
        }

        /// <summary>An upright sheet (seen from both sides) from a to b, `h` high, sagging a little between.</summary>
        static void Sheet(MB mb, Material m, Vector3 a, Vector3 b, float h, float sag = 0.035f, bool loose = true)
        {
            float len = (b - a).magnitude, t = K.TileOf(m); int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.7f));
            var s = Vector3.Cross(Vector3.up, (b - a) / len);
            float prevD = 0f, prevO = 0f;
            for (int i = 0; i < n; i++)
            {
                float u0 = i / (float)n, u1 = (i + 1) / (float)n;
                float dip = i == n - 1 ? 0f : R(0f, sag), o = i == n - 1 || !loose ? 0f : R(-0.03f, 0.03f);
                Vector3 p0 = Vector3.Lerp(a, b, u0), p1 = Vector3.Lerp(a, b, u1);
                Vector3 t0 = p0 + V(0, h - prevD, 0), t1 = p1 + V(0, h - dip, 0);
                p0 += s * prevO; p1 += s * o;
                foreach (var w in new[] { s, -s }) Face(mb, m, w, p0, t0, t1, p1, V2(u0 * len / t, 0), V2(u0 * len / t, h / t), V2(u1 * len / t, h / t), V2(u1 * len / t, 0));
                prevD = dip; prevO = o;
            }
        }

        /// <summary>A steel stair (steps of ~0.18 m, open treads look closed underneath), its top edge's middle at `top`, climbing along `dir`.</summary>
        static void Steps(Transform parent, string name, Vector3 top, Vector3 dir, float width, float height)
        {
            dir.y = 0; dir.Normalize();
            int n = Mathf.CeilToInt(height / 0.185f); float rise = height / n; const float go = 0.29f;
            var foot = top - dir * (go * n) - Vector3.up * height; var side = Vector3.Cross(Vector3.up, dir) * (width * 0.5f);
            var q = Quaternion.LookRotation(dir); var mb = new MB(K);
            for (int i = 0; i < n; i++)
            {
                var c = foot + dir * (go * (i + 0.5f)) + Vector3.up * (rise * (i + 1));
                BoxQ(mb, c - V(0, 0.02f, 0), V(width, 0.04f, go + 0.02f), q, galv);
                BoxQ(mb, c - dir * (go * 0.5f) - V(0, rise * 0.5f, 0), V(width, rise, 0.012f), q, galv);
            }
            foreach (var s in new[] { -1f, 1f })
            {
                var o = side * (s * 1.02f);
                Beam(mb, yellow, foot + o - V(0, 0.02f, 0), top + o - V(0, 0.02f, 0), 0.04f, 0.26f);
                Pipe(mb, yellow, foot + o + V(0, 1f, 0), top + o + V(0, 1f, 0), 0.022f, 8); Pipe(mb, yellow, foot + o + V(0, 0.55f, 0), top + o + V(0, 0.55f, 0), 0.018f, 6);
                for (int k = 0; k <= 4; k++) { var p = Vector3.Lerp(foot, top, k / 4f) + o; Pipe(mb, yellow, p, p + V(0, 1f, 0), 0.02f, 6); }
            }
            K.Put(name, mb, (foot + top) * 0.5f, parent, MapKit.Col.Mesh, 0.6f);
        }

        static void Pallet(MB mb, Vector3 at, float yaw)
        {
            int o = mb.V.Count;
            for (int i = 0; i < 7; i++) Beam(mb, boards, V(-0.6f, 0.133f, -0.45f + i * 0.15f), V(0.6f, 0.133f, -0.45f + i * 0.15f), 0.1f, 0.022f);
            foreach (var z in new[] { -0.44f, 0f, 0.44f }) { foreach (var x in new[] { -0.52f, 0f, 0.52f }) mb.Box(V(x - 0.07f, 0.022f, z - 0.05f), V(x + 0.07f, 0.1f, z + 0.05f), ply); Beam(mb, boards, V(-0.6f, 0.111f, z), V(0.6f, 0.111f, z), 0.1f, 0.022f); Beam(mb, boards, V(-0.6f, 0.011f, z), V(0.6f, 0.011f, z), 0.1f, 0.022f); }
            Place(mb, o, at, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>A pallet's worth of bricks or blocks in banded courses (each its own box, a little uneven).</summary>
        static void BlockStack(MB mb, Vector3 at, float yaw, int nx, int ny, int nz, Vector3 size, Material m, bool pallet = true, float missing = 0f)
        {
            int o = mb.V.Count; float y0 = 0f;
            if (pallet) { Pallet(mb, Vector3.zero, 0f); y0 = 0.146f; }
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++)
            {
                if (j == ny - 1 && R() < missing) continue;
                bool shell = i == 0 || k == 0 || j == ny - 1 || i == nx - 1 || k == nz - 1;
                if (!shell && missing <= 0f) continue;
                var c = V((i - (nx - 1) * 0.5f) * size.x, y0 + (j + 0.5f) * size.y, (k - (nz - 1) * 0.5f) * size.z) + V(R(-0.004f, 0.004f), 0, R(-0.004f, 0.004f));
                var h = size * 0.5f - V(0.003f, 0.002f, 0.003f);
                mb.Box(c - h, c + h, m);
            }
            Place(mb, o, at, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>A sign on a stake (or two) stuck in the ground.</summary>
        static void StakeSign(MB mb, Material m, Vector3 at, float yaw, float w, float h, float up)
        {
            int o = mb.V.Count;
            foreach (var x in w > 0.8f ? new[] { -w * 0.36f, w * 0.36f } : new[] { 0f }) Beam(mb, boards, V(x, -0.25f, 0.025f), V(x, up + h * 0.5f, 0.025f), 0.05f, 0.04f);
            mb.Box(V(-w / 2, up - h / 2, -0.012f), V(w / 2, up + h / 2, 0.004f), plastWhite, plastWhite, plastWhite, plastWhite, plastWhite, null);
            PanelN(mb, m, V(0, up, -0.012f), Vector3.back, w, h);
            Place(mb, o, at, Quaternion.Euler(R(-3, 3), yaw, R(-3, 3)));
        }

        static void Cone(MB mb, Vector3 at, bool fallen = false)
        {
            int o = mb.V.Count;
            mb.Box(V(-0.18f, 0, -0.18f), V(0.18f, 0.03f, 0.18f), rubber);
            Lathe(mb, orange, V(0, 0.03f, 0), new[] { (0.14f, 0f), (0.105f, 0.22f) }, 14); Lathe(mb, plastWhite, V(0, 0.03f, 0), new[] { (0.105f, 0.22f), (0.074f, 0.42f) }, 14);
            Lathe(mb, orange, V(0, 0.03f, 0), new[] { (0.074f, 0.42f), (0.03f, 0.68f) }, 14); mb.Disc(orange, V(0, 0.71f, 0), 0.03f, 14, true);
            Place(mb, o, at + (fallen ? V(0, 0.16f, 0) : Vector3.zero), fallen ? Quaternion.Euler(84f, R(0, 360), 0) : Quaternion.Euler(0, R(0, 90), 0));
        }

        // ------------------------------------------------------------------ the ground
        static float N(float x, float z, int s) => MapTex.Noise(x, z, 0, 0, s);
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static readonly Vector2[] Road = { new(0, -13), new(-0.6f, -6.5f), new(-5.2f, -1.6f), new(-9.8f, 1.2f), new(-11.1f, 4f), new(-11.1f, 11.5f) };
        static readonly (float x, float z, float r)[] Puddles = { (3.4f, -6.6f, 1.25f), (-2.6f, 2.6f, 1.4f), (-12.6f, -7.2f, 1.7f), (19.2f, 0.6f, 1.3f), (12.2f, 3.9f, 1.0f), (-15.2f, 20.9f, 1.7f), (-18.9f, 16.2f, 1.1f), (19.8f, 15f, 1.2f), (5f, 30.5f, 1.8f) };

        static float RoadD(float x, float z, out float side)
        {
            float best = 99f; side = 0f; var p = new Vector2(x, z);
            for (int i = 0; i + 1 < Road.Length; i++)
            {
                var a = Road[i]; var d = Road[i + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                var q = p - (a + d * t); float l = q.magnitude;
                if (l < best) { best = l; side = Mathf.Sign(d.x * q.y - d.y * q.x) * l; }
            }
            return best;
        }

        /// <summary>The ground's height: bumps, the haul road's ruts, puddle dips, heaps of spoil, the pit and its ramp, a hole under the lift shaft.</summary>
        static float Hgt(float x, float z)
        {
            float y = 0.075f * (N(x * 0.33f, z * 0.33f, 1) - 0.5f) + 0.045f * (N(x * 1.1f, z * 1.1f, 2) - 0.5f) + 0.02f * (N(x * 2.9f, z * 2.9f, 3) - 0.5f);
            // level where something stands on it
            foreach (var (x0, z0, x1, z1) in new[] { (13.4f, -11.6f, 20.8f, -6.9f), (19.6f, -6.4f, 23.4f, 0.4f), (20.4f, 1.6f, 23.4f, 5.6f), (BX0 - 2f, BZ0 - 2f, BX1, BZ1) })
            {
                float o = Mathf.Max(Mathf.Max(x0 - x, x - x1), Mathf.Max(z0 - z, z - z1));
                y = Mathf.Lerp(0f, y, Smooth(0f, 1f, o));
            }
            float rd = RoadD(x, z, out float sd);
            float rut = Mathf.Exp(-Mathf.Pow((Mathf.Abs(sd) - 0.92f) / 0.17f, 2f)), berm = Mathf.Exp(-Mathf.Pow((Mathf.Abs(sd) - 1.32f) / 0.2f, 2f));
            y += (-0.075f * rut + 0.03f * berm) * (0.55f + 0.9f * N(x * 0.7f, z * 0.7f, 5)) * (rd < 2.5f ? 1f : 0f);
            foreach (var p in Puddles) { float d = Mathf.Sqrt((x - p.x) * (x - p.x) + (z - p.z) * (z - p.z)) / p.r; y -= 0.06f * Mathf.Exp(-d * d * 1.6f); }
            foreach (var (hx, hz, hr, hh) in new[] { (-20.3f, 32f, 3.1f, 1.7f), (19.2f, 31.6f, 4.0f, 2.1f), (16.4f, 32.6f, 2.8f, 1.3f) })
            {
                float d = Mathf.Sqrt((x - hx) * (x - hx) + (z - hz) * (z - hz)) / hr + 0.35f * (N(x * 0.9f, z * 0.9f, 7) - 0.5f);
                float k = Mathf.Clamp01(1f - d); y += hh * k * (1.6f - 0.6f * k) * (0.85f + 0.3f * N(x * 2.1f, z * 2.1f, 8));
            }
            // the pit: its floor, sides 1 : 1 with slumps, the ramp cut into its south side
            float outX = Mathf.Max(PX0 - x, x - PX1), outZ = Mathf.Max(PZ0 - z, z - PZ1), ou = outX > 0 && outZ > 0 ? Mathf.Sqrt(outX * outX + outZ * outZ) : Mathf.Max(outX, outZ);
            ou += 0.55f * (N(x * 0.6f, z * 0.6f, 11) - 0.5f) * Mathf.Clamp01(ou);
            float pit = Mathf.Lerp(PD, 0.05f, Mathf.Clamp01(ou / 2f)) + 0.05f * (N(x * 1.6f, z * 1.6f, 12) - 0.5f);
            if (ou < 2f) y = Mathf.Min(y, pit);
            if (z > 3.4f && z < PZ0 + 0.5f)
            {
                float depth = PD * Mathf.Clamp01((z - 3.4f) / (PZ0 - 3.4f)), lat = Mathf.Max(-12.6f - x, x + 9.6f);
                float r = depth + Mathf.Max(0f, lat) * 1.35f;
                if (r < y) y = r + (0.02f * (N(x * 2f, z * 2f, 14) - 0.5f) - 0.04f * rut);
            }
            // under the building's slab nothing pokes through; under the shaft it is dug out
            if (x > BX0 + 0.1f && x < BX1 - 0.1f && z > BZ0 + 0.1f && z < BZ1 - 0.1f) y = Mathf.Min(y, -0.02f);
            if (x > LX0 - 0.5f && x < LX1 + 0.5f && z > LZ0 - 0.5f && z < LZ1 + 0.5f) y = -1.9f;
            return y;
        }

        static Color GroundLook(float x, float z, float y)
        {
            float rd = RoadD(x, z, out float sd);
            float gravel = 1f - Smooth(1.5f, 3.0f, rd + 1.2f * (N(x * 0.8f, z * 0.8f, 21) - 0.5f));
            gravel = Mathf.Max(gravel * 0.8f, 0.95f * (1f - Smooth(0f, 2.2f, Mathf.Max(11.5f - x, z + 3.0f) + 1.4f * (N(x * 0.7f, z * 0.7f, 22) - 0.5f))));
            float od = Mathf.Max(Mathf.Max(BX0 - x, x - BX1), Mathf.Max(BZ0 - z, z - BZ1)); gravel = Mathf.Max(gravel, 0.75f * (1f - Smooth(0.6f, 1.8f, od)));
            if (y < -0.3f) gravel *= 0.35f;
            float rut = Mathf.Exp(-Mathf.Pow((Mathf.Abs(sd) - 0.92f) / 0.2f, 2f));
            float wet = 0.62f * rut * (rd < 2f ? 1f : 0f) * Smooth(0.35f, 0.7f, N(x * 0.45f, z * 0.45f, 23));
            foreach (var p in Puddles) { float d = Mathf.Sqrt((x - p.x) * (x - p.x) + (z - p.z) * (z - p.z)) / p.r + 0.5f * (N(x * 1.3f, z * 1.3f, 24) - 0.5f); wet = Mathf.Max(wet, 1f - Smooth(0.45f, 1.35f, d)); }
            if (y < PD + 0.35f) wet = Mathf.Max(wet, 0.42f * N(x * 0.5f, z * 0.5f, 25) + 0.12f);
            float e = Mathf.Min(Mathf.Min(EDX - Mathf.Abs(x), z - EZ0), EZ1 - z);
            float grass = 0.95f * (1f - Smooth(0.3f, 2.1f, e + 2.4f * (N(x * 0.6f, z * 0.6f, 26) - 0.5f))) * (Mathf.Abs(x) < 4.5f && z < -8f ? 0f : 1f) * (x > 11f && z < 6f ? 0.35f : 1f);
            return new Color(Mathf.Clamp01(gravel), Mathf.Clamp01(wet), Mathf.Clamp01(grass), 1f);
        }

        static void Ground()
        {
            var g = Group("Ground");
            const float x0 = -EDX - 0.2f, z0 = EZ0 - 0.2f, w = 2 * EDX + 0.4f, d = EZ1 - EZ0 + 0.4f;
            const int cx = 4, cz = 4, n = 36;                                // 0.325 m a step
            for (int i = 0; i < cx; i++) for (int k = 0; k < cz; k++)
            {
                float ox = x0 + w * i / cx, oz = z0 + d * k / cz, sx = w / cx / n, sz = d / cz / n;
                var c = V(ox + w / cx / 2, 0, oz + d / cz / 2);
                var vs = new List<Vector3>(); var ns = new List<Vector3>(); var u0 = new List<Vector2>(); var u1 = new List<Vector2>(); var cs = new List<Color>(); var ts = new List<int>();
                for (int a = 0; a <= n; a++) for (int b = 0; b <= n; b++)
                {
                    float x = ox + a * sx, z = oz + b * sz, y = Hgt(x, z);
                    const float e = 0.12f;
                    vs.Add(V(x, y, z) - c);
                    ns.Add(V(Hgt(x - e, z) - Hgt(x + e, z), 2 * e, Hgt(x, z - e) - Hgt(x, z + e)).normalized);
                    u0.Add(V2(x, z)); u1.Add(V2(0.004f + 0.992f * a / n, 0.004f + 0.992f * b / n)); cs.Add(GroundLook(x, z, y));
                    if (a < n && b < n) { int p = a * (n + 1) + b; ts.AddRange(new[] { p, p + 1, p + n + 2, p, p + n + 2, p + n + 1 }); }
                }
                var m = new Mesh { name = $"Ground {i},{k}" };
                m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetColors(cs); m.SetTriangles(ts, 0); m.RecalculateBounds(); m.RecalculateTangents();
                K.Save(m);
                var go = new GameObject($"Ground {i},{k}"); go.transform.SetParent(g, false); go.transform.position = c;
                go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshCollider>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = ground; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
                mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = 0.6f;
            }
        }

        // ------------------------------------------------------------------ the concrete frame: slabs, columns
        static void Frame()
        {
            var g = Group("Frame");
            var hs = (SX0, SZ0, SX1, SZ1); var hl = (LX0, LZ0, LX1, LZ1);
            // the slabs in quarters (each its own piece of the baked light)
            float mx = 6f, mz = 16f;
            void Quarters(string name, float y0, float y1, Material soffit, bool low, params int[] which)
            {
                foreach (int q in which)
                {
                    float x0 = q % 2 == 0 ? BX0 : mx, x1 = q % 2 == 0 ? mx : BX1, z0 = q < 2 ? BZ0 : mz, z1 = q < 2 ? mz : BZ1;
                    var mb = new MB(K);
                    var holes = q == 2 ? (low ? new[] { hl } : new[] { hs, hl }) : Array.Empty<(float, float, float, float)>();
                    Slab(mb, x0, z0, x1, z1, y0, y1, concFloor, soffit, concForm, holes);
                    K.Put($"{name} {q}", mb, V((x0 + x1) / 2, y1, (z0 + z1) / 2), g, MapKit.Col.Mesh, 1f);
                }
            }
            Quarters("Ground slab", -0.25f, F0, null, true, 0, 1, 2, 3);
            Quarters("First floor", F1 - TH, F1, concForm, false, 0, 1, 2, 3);
            Quarters("Second floor", F2 - TH, F2, concForm, false, 0, 2);
            var co = new MB(K);
            foreach (var x in CX) foreach (var z in CZ)
            {
                co.Box(V(x - 0.2f, F0, z - 0.2f), V(x + 0.2f, F1 - TH, z + 0.2f), concForm, concForm, null, null, concForm, concForm);
                co.Box(V(x - 0.2f, F1, z - 0.2f), V(x + 0.2f, x < 6.1f ? F2 - TH : F2 + 0.1f, z + 0.2f), concForm, concForm, x < 6.1f ? null : conc, null, concForm, concForm);
            }
            K.Put("Columns", co, V(6, 3, 16), g, MapKit.Col.Mesh, 1f);
            // chalked column numbers, mud walked in, cement spilt
            var st = new MB(K);
            for (int i = 0; i < 26; i++) FloorMark(st, i % 3 == 0 ? grime : mud, V(R(-3.5f, 15.5f), F0 + 0.004f, R(6.2f, 25.5f)), R(0.7f, 2.4f), R(0.5f, 1.6f), R(0, 360));
            for (int i = 0; i < 9; i++) FloorMark(st, mud, V(R(-4f, 1.5f), F0 + 0.005f, R(5.9f, 9f)), R(1.2f, 2.6f), R(0.8f, 1.6f), R(0, 360));
            for (int i = 0; i < 22; i++) FloorMark(st, grime, V(R(-3.5f, 15.5f), F1 + 0.004f, R(6.2f, 21.5f)), R(0.7f, 2.4f), R(0.5f, 1.6f), R(0, 360));
            for (int i = 0; i < 12; i++) FloorMark(st, grime, V(R(-3.5f, 5.2f), F2 + 0.004f, R(6.2f, 21.5f)), R(0.7f, 2.2f), R(0.5f, 1.6f), R(0, 360));
            FloorMark(st, oldBlood, V(2.2f, F0 + 0.006f, 22.2f), 1.1f, 0.8f, 30f);
            K.Put("Floor stains", st, V(6, 2, 16), g, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the stair and the lift shaft
        static void Core()
        {
            var g = Group("Core");
            var mb = new MB(K);
            const int n = 9; float rise = (F1 - F0) / (2 * n); const float go = 0.27f;
            foreach (var y0 in new[] { F0, F1 })
            {
                void Flight(float x0, float x1, float z, float dz, float y)
                {
                    float pitch = Mathf.Atan2(rise, go);
                    for (int i = 0; i < n; i++)
                    {
                        float za = z + dz * go * i, zb = za + dz * go, top = y + rise * (i + 1);
                        mb.Box(V(x0, top - rise - 0.05f, Mathf.Min(za, zb)), V(x1, top, Mathf.Max(za, zb)), concForm, concForm, conc, null, conc, conc);
                    }
                    var a = V((x0 + x1) / 2, y, z); var b = a + V(0, rise * n, dz * go * n);
                    Beam(mb, concForm, a - V(0, 0.09f, 0), b - V(0, 0.09f, 0), x1 - x0, 0.17f);
                }
                Flight(SX0 + 0.03f, SX0 + 1.13f, SZ0, 1f, y0);
                float zl = SZ0 + go * n, yl = y0 + rise * n;
                mb.Box(V(SX0, yl - 0.18f, zl), V(SX1, yl, SZ1), concForm, concForm, conc, concForm, concForm, concForm);
                Flight(SX1 - 1.13f, SX1 - 0.03f, zl, -1f, yl);
                // a tube handrail in the well
                float xm = (SX0 + SX1) / 2;
                foreach (var (a, b) in new[] { (V(xm - 0.02f, y0, SZ0 + 0.1f), V(xm - 0.02f, yl, zl)), (V(xm + 0.02f, yl, zl), V(xm + 0.02f, y0 + F1 - F0, SZ0 + 0.1f)) })
                {
                    Pipe(mb, galv, a + V(0, 0.95f, 0), b + V(0, 0.95f, 0), 0.02f, 8);
                    for (int i = 0; i <= 2; i++) { var p = Vector3.Lerp(a, b, i / 2f); Pipe(mb, galv, p, p + V(0, 0.95f, 0), 0.018f, 6); }
                }
            }
            K.Put("Stair", mb, V(-2.4f, 3.4f, 24f), g, MapKit.Col.Mesh, 1f);
            // walls round the stair's north and west, bare block
            var sw = new MB(K);
            foreach (var (y0, y1) in new[] { (F0, F1 - TH), (F1, F2 - TH) }) sw.Box(V(-3.8f, y0, 26.02f), V(0.8f, y1, 26.2f), block);
            K.Put("Stair wall", sw, V(-1.5f, 3.4f, 26.1f), g, MapKit.Col.Mesh, 1f);
            // the shaft: a pit under it, walls with a doorway on each floor, a kicker with starter bars at the top
            var sh = new MB(K);
            const float bot = -1.5f, t = 0.2f;
            sh.Box(V(LX0, bot - 0.1f, LZ0), V(LX1, bot, LZ1), null, null, conc, null, null, null);
            PitWalls(sh, concForm, LX0, LZ0, LX1, LZ1, bot, F0);
            foreach (var (y0, y1) in new[] { (F0, F1 - TH), (F1, F2 - TH) })
            {
                Wall(sh, true, LZ0 - t, LZ0, LX0 - t, LX1 + t, y0, y1, y1, concForm, concForm, concForm, concForm, concForm, (LX0 + 0.45f, LX1 - 0.45f, y0, y0 + 2.2f));
                Wall(sh, true, LZ1, LZ1 + t, LX0 - t, LX1 + t, y0, y1, y1, concForm, concForm, concForm, concForm, concForm);
                Wall(sh, false, LX0 - t, LX0, LZ0, LZ1, y0, y1, y1, concForm, concForm, concForm, concForm, concForm);
                Wall(sh, false, LX1, LX1 + t, LZ0, LZ1, y0, y1, y1, concForm, concForm, concForm, concForm, concForm);
            }
            // between the floors: the slab's thickness is its hole's edges; on the top deck a 15 cm kicker (open at the front)
            sh.Box(V(LX0 - t, F2, LZ1), V(LX1 + t, F2 + 0.15f, LZ1 + t), concForm);
            foreach (var x in new[] { LX0 - t, LX1 }) sh.Box(V(x, F2, LZ0 - t), V(x + t, F2 + 0.15f, LZ1), concForm);
            K.Put("Lift shaft", sh, V(2.5f, 3f, 24.3f), g, MapKit.Col.Mesh, 1.2f);
            var kb = new MB(K);
            bare = new(); for (float x = LX0 - 0.1f; x < LX1 + 0.15f; x += 0.24f) Bar(kb, V(x, F2 + 0.1f, LZ1 + 0.1f), 0.75f); PutBars(g);
            foreach (var x in new[] { LX0 - 0.1f, LX1 + 0.1f }) { bare = new(); for (float z = LZ0; z < LZ1; z += 0.26f) Bar(kb, V(x, F2 + 0.1f, z), 0.75f); PutBars(g); }
            // at its bottom: starter bars nobody capped, standing water
            var rb = new MB(K); bare = new();
            for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) if ((i * 3 + k) % 5 != 4) Bar(rb, V(1.8f + i * 0.46f + R(-0.04f, 0.04f), bot, 23.45f + k * 0.55f + R(-0.04f, 0.04f)), R(0.75f, 1.05f), 0.013f, false, 0.05f);
            PutBars(g, 16);
            var wa = new MB(K);
            wa.Quad(water, V(LX0, bot + 0.09f, LZ0), V(LX0, bot + 0.09f, LZ1), V(LX1, bot + 0.09f, LZ1), V(LX1, bot + 0.09f, LZ0), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Shaft water", wa, V(2.5f, bot, 24.3f), g, MapKit.Col.None, 0.5f, shadows: false);
            // (148) a work lamp somebody let down on its cable: without it the bottom was black, the bars and whoever lies on them not to be seen
            var wl = new MB(K); var wb2 = new MB(K); float lx = LX1 - 0.09f, lz = 24.55f, ly = -0.02f;
            wl.Tube(black, new[] { V(LX1 - 0.02f, F2 + 0.16f, lz + 0.1f), V(LX1 - 0.03f, 4.2f, lz + 0.05f), V(lx + 0.02f, 1.6f, lz + 0.02f), V(lx, ly + 0.2f, lz) }, 0.006f, 5);
            wl.Cyl(black, V(lx, ly + 0.1f, lz), 0.024f, 0.12f, 8, true); wl.Cyl(yellow, V(lx, ly + 0.085f, lz), 0.05f, 0.014f, 12, true);
            for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f; var o = V(Mathf.Cos(a), 0, Mathf.Sin(a)); wl.Tube(yellow, new[] { V(lx, ly + 0.09f, lz) + o * 0.045f, V(lx, ly - 0.01f, lz) + o * 0.05f, V(lx, ly - 0.075f, lz) + o * 0.02f }, 0.0025f, 4); }
            wb2.Cyl(warm, V(lx, ly - 0.02f, lz), 0.026f, 0.1f, 10, true, true);
            K.Put("Shaft lamp", wl, V(lx, ly, lz), g, MapKit.Col.None, 0.5f, shadows: false); K.Put("Shaft bulb", wb2, V(lx, ly, lz), g, MapKit.Col.None, 0.5f, shadows: false);
            Factory.Pixel(K.Lamp("Shaft light", LightType.Spot, V(lx - 0.05f, ly - 0.08f, lz), Quaternion.LookRotation(V(-0.55f, -1f, -0.12f)), new Color(1f, 0.82f, 0.56f), 1.35f, 3.6f, 140f, false, parent: g, bounce: 1.2f));
            // what keeps people out of it: a board across each doorway, a sign
            // (148: each board an object of its own, "Shaft board N": the game side lets go of it when somebody is thrown at it or it is shot)
            var br = new MB(K); int bn = 0;
            void Board(float y0, float y1)
            {
                Vector3 a = V(LX0 + 0.2f, y0, LZ0 - t - 0.02f), b = V(LX1 - 0.2f, y1, LZ0 - t - 0.02f), m = (a + b) * 0.5f;
                var q = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg); float hl = (b - a).magnitude * 0.5f;
                var bm = new MB(K); Beam(bm, boards, m - V(hl, 0, 0), m + V(hl, 0, 0), 0.035f, 0.14f);
                var go = K.Put($"Shaft board {bn++}", bm, m, g, MapKit.Col.Solid, 0.5f, baked: false, ambient: new Color(0.36f, 0.38f, 0.41f));
                go.transform.rotation = q;
            }
            foreach (var (y, tilt) in new[] { (F0, 0.02f), (F1, 0.28f) })
            {
                Board(y + 1.0f, y + 1.0f - tilt);
                if (y < 1f) Board(y + 0.5f, y + 0.52f);
                PanelN(br, sShaft, V(LX0 + 0.1f, y + 1.62f, LZ0 - t - 0.012f), Vector3.back, 0.52f, 0.39f);
            }
            K.Put("Shaft signs", br, V(2.5f, 2, LZ0 - t), g, MapKit.Col.None, 0.5f);
            Marker("Shaft min", V(LX0, bot, LZ0), g); Marker("Shaft max", V(LX1, F2, LZ1), g);
            // guard rails round the holes: the stair's on both floors, the shaft's front on the top deck (one side only)
            foreach (var y in new[] { F1, F2 }) Guard(g, "Stair guard", new[] { V(SX1 + 0.08f, y, SZ0 - 0.1f), V(SX1 + 0.08f, y, SZ1 + 0.1f) }, false);
            Guard(g, "Stair guard west", new[] { V(SX0 - 0.1f, F2, SZ0), V(SX0 - 0.1f, F2, SZ1 + 0.1f), V(SX1 + 0.08f, F2, SZ1 + 0.1f) }, false);
        }

        // ------------------------------------------------------------------ the top deck: formwork on props, rebar laid on it, column boxes
        static void TopDeck()
        {
            var g = Group("Top deck");
            const float jt = F2 - 0.018f;                                   // the joists' top
            var pl = new MB(K);
            Slab(pl, 6f, BZ0, BX1, 16f, jt, F2, ply, ply, ply);
            K.Put("Plywood deck", pl, V(11f, F2, 11f), g, MapKit.Col.Mesh, 1f);
            // joists every 0.6 m along z over bearers along x on props; past the ply's edge the joists run on, bare
            var jo = new MB(K);
            void H20(Vector3 a, Vector3 b) { foreach (var y in new[] { -0.02f, -0.18f }) Beam(jo, timberYel, a + V(0, y, 0), b + V(0, y, 0), 0.08f, 0.04f); Beam(jo, timberYel, a + V(0, -0.1f, 0), b + V(0, -0.1f, 0), 0.028f, 0.13f); }
            for (float x = 6.35f; x < BX1; x += 0.6f) { H20(V(x, jt, BZ0 + R(0f, 0.1f)), V(x, jt, 16.1f + R(0f, 0.4f))); if (x > 6.8f && (int)(x / 0.6f) % 3 != 1) H20(V(x, jt, 16.2f), V(x, jt, BZ1 - R(0.1f, 0.9f))); }
            var rows = new[] { 6.5f, 8.7f, 10.9f, 13.1f, 15.3f, 18.2f, 21.4f, 24.8f };
            foreach (var z in rows) H20(V(6.1f, jt - 0.2f, z), V(BX1 - 0.1f, jt - 0.2f, z));
            K.Put("Formwork joists", jo, V(11f, F2, 16f), g, MapKit.Col.Mesh, 0.35f);
            var pr = new MB(K);
            foreach (var z in rows)
                for (float x = 6.9f; x < BX1; x += 1.72f)
                {
                    float zz = z + R(-0.04f, 0.04f), xx = x + R(-0.06f, 0.06f), top = jt - 0.4f;
                    if (CX.Any(c => Mathf.Abs(c - xx) < 0.32f) && CZ.Any(c => Mathf.Abs(c - zz) < 0.32f)) continue;
                    var b = V(xx, F1, zz);
                    pr.Box(b + V(-0.075f, 0, -0.075f), b + V(0.075f, 0.008f, 0.075f), galv);
                    Pipe(pr, rust, b, b + V(0, 1.75f, 0), 0.03f, 10, false); pr.Cyl(yellow, b + V(0, 1.68f, 0), 0.042f, 0.13f, 10, true, true);
                    Pipe(pr, galv, b + V(0, 1.75f, 0), V(xx, top, zz), 0.024f, 10, false); pr.Box(V(xx - 0.075f, top - 0.008f, zz - 0.075f), V(xx + 0.075f, top, zz + 0.075f), galv);
                    Beam(pr, galv, b + V(-0.1f, 1.78f, 0), b + V(0.1f, 1.78f, 0), 0.012f, 0.012f);
                }
            K.Put("Props", pr, V(11f, F1, 16f), g, MapKit.Col.Mesh, 0.3f);
            // the mat of rebar laid over part of the ply (blood runs under it), bundles waiting beside it
            var mt = new MB(K);
            for (float x = 10.2f; x < 16.2f; x += 0.2f) { float o = R(-0.1f, 0.1f); mt.Tube(rebar, new[] { V(x, F2 + 0.035f, BZ0 + 0.15f + o), V(x, F2 + 0.035f, 11.4f + o) }, 0.007f, 6); }
            for (float z = BZ0 + 0.3f; z < 11.3f; z += 0.2f) { float o = R(-0.1f, 0.1f); mt.Tube(rebar, new[] { V(10f + o, F2 + 0.049f, z), V(16.25f + o * 0.4f, F2 + 0.049f, z) }, 0.007f, 6); }
            K.Put("Rebar mat", mt, V(13f, F2, 8.5f), g, MapKit.Col.None, 0.2f);
            var bd = new MB(K);
            Bundle(bd, V(7.3f, F2, 9.6f), 3f, 4.2f, 22, 0.008f); Bundle(bd, V(8.5f, F2, 9.9f), -4f, 5f, 26, 0.008f);
            K.Put("Rebar bundles top", bd, V(8.2f, F2, 13f), g, MapKit.Col.Mesh, 0.3f);
            // starter bars out of every column; four columns already boxed in for pouring
            int no = 0;
            foreach (var x in CX) foreach (var z in CZ)
            {
                if (x < 1.5f && z < 11.5f)
                {
                    var bx = new MB(K); const float h = 2.75f, w = 0.27f;
                    foreach (var (mn, mx2) in new[] { (V(x - w, F2, z - w), V(x + w, F2 + h, z - w + 0.02f)), (V(x - w, F2, z + w - 0.02f), V(x + w, F2 + h, z + w)), (V(x - w, F2, z - w), V(x - w + 0.02f, F2 + h, z + w)), (V(x + w - 0.02f, F2, z - w), V(x + w, F2 + h, z + w)) }) bx.Box(mn, mx2, plyForm);
                    for (float y = 0.25f; y < h; y += 0.5f)
                    {
                        foreach (var s in new[] { -1f, 1f }) { Beam(bx, boards, V(x - 0.42f, F2 + y, z + s * (w + 0.035f)), V(x + 0.42f, F2 + y, z + s * (w + 0.035f)), 0.07f, 0.09f); Beam(bx, boards, V(x + s * (w + 0.035f), F2 + y + 0.09f, z - 0.42f), V(x + s * (w + 0.035f), F2 + y + 0.09f, z + 0.42f), 0.07f, 0.09f); }
                    }
                    Cage(bx, V(x, F2 + 0.05f, z), 0.15f, h + 0.75f, 3, false);
                    if (x < 0) Pipe(bx, rust, V(x + 0.3f, F2 + 2f, z), V(x + 1.7f, F2 + 0.02f, z + 0.1f), 0.024f, 8); else Pipe(bx, rust, V(x, F2 + 2f, z + 0.3f), V(x + 0.1f, F2 + 0.02f, z + 1.7f), 0.024f, 8);
                    K.Put("Column box", bx, V(x, F2, z), g, MapKit.Col.Mesh, 0.7f);
                }
                else
                {
                    var c = new MB(K); bare = new();
                    Cage(c, V(x, x < 6.1f ? F2 : F2 + 0.1f, z), 0.15f, 0.95f, 3, x < 6.1f && z < 17f);
                    PutBars(g);
                    K.Put($"Rebar column {no++}", c, V(x, F2, z), g, MapKit.Col.Mesh, 0.3f);
                }
            }
            // edges: guard rails with gaps where they were taken out (the chute, the crane's landing), a warning
            Guard(g, "Top guard south", new[] { V(-4.3f, F2, BZ0 + 0.06f), V(BX1 - 0.05f, F2, BZ0 + 0.06f) }, true, (13.2f, 15.9f));
            Guard(g, "Top guard east", new[] { V(BX1 - 0.06f, F2, BZ0 + 0.1f), V(BX1 - 0.06f, F2, 15.9f) }, true, (5.2f, 7.4f));
            Guard(g, "Top guard west", new[] { V(BX0 + 0.06f, F2, 18.8f), V(BX0 + 0.06f, F2, BZ1 - 0.1f), V(5.9f, F2, BZ1 - 0.06f) }, true);
            Guard(g, "Top guard joists", new[] { V(5.94f, F2, 16.2f), V(5.94f, F2, BZ1 - 0.2f) }, false, (2.8f, 4.4f));
            Guard(g, "First guard east", new[] { V(BX1 - 0.06f, F1, BZ0 + 0.1f), V(BX1 - 0.06f, F1, BZ1 - 0.1f) }, true, (6.0f, 8.2f));
            Guard(g, "First guard north", new[] { V(1.2f, F1, BZ1 - 0.06f), V(BX1 - 0.1f, F1, BZ1 - 0.06f) }, true);
            Guard(g, "First guard west", new[] { V(BX0 + 0.06f, F1, 18.9f), V(BX0 + 0.06f, F1, BZ1 - 0.1f) }, true);
            Guard(g, "First guard south", new[] { V(10.5f, F1, BZ0 + 0.06f), V(BX1 - 0.1f, F1, BZ0 + 0.06f) }, true, (0.0f, 0.9f));
            var sg = new MB(K);
            PanelN(sg, sEdge, V(BX1 - 0.13f, F1 + 0.8f, 11.2f), Vector3.left, 0.6f, 0.45f); PanelN(sg, sEdge, V(8.1f, F2 + 0.78f, BZ0 + 0.14f), Vector3.forward, 0.6f, 0.45f);
            PanelN(sg, plastWhite, V(BX1 - 0.126f, F1 + 0.8f, 11.2f), Vector3.right, 0.6f, 0.45f); PanelN(sg, plastWhite, V(8.1f, F2 + 0.78f, BZ0 + 0.136f), Vector3.back, 0.6f, 0.45f);
            K.Put("Edge signs", sg, V(12f, F1, 8f), g, MapKit.Col.None, 0.5f, shadows: false);
        }

        /// <summary>A bundle of bars lying at `at` along `yaw`, tied, on two timbers.</summary>
        static void Bundle(MB mb, Vector3 at, float yaw, float len, int n, float r, Material m = null)
        {
            int o = mb.V.Count; m ??= rebar;
            foreach (var z in new[] { -len * 0.3f, len * 0.3f }) Beam(mb, boards, V(-0.35f, 0.04f, z), V(0.35f, 0.04f, z), 0.08f, 0.08f);
            int wide = Mathf.CeilToInt(Mathf.Sqrt(n) * 1.5f), i = 0;
            for (int row = 0; i < n; row++)
                for (int c = 0; c < wide - row && i < n; c++, i++)
                {
                    float x = (c - (wide - row - 1) * 0.5f) * r * 2.25f + R(-r, r) * 0.4f, y = 0.08f + r + row * r * 1.8f, e = R(-0.12f, 0.12f), sag = 0.03f + 0.02f * R();
                    mb.Tube(m, new[] { V(x + R(-0.02f, 0.02f), y - sag, -len / 2 + e), V(x, y, -len * 0.3f), V(x, y - sag * 0.3f, 0), V(x, y, len * 0.3f), V(x + R(-0.02f, 0.02f), y - sag, len / 2 + e) }, r, r > 0.02f ? 12 : 6);
                    CapDisc(mb, m, V(x, y - sag, len / 2 + e), Vector3.forward, r, 8); CapDisc(mb, m, V(x, y - sag, -len / 2 + e), Vector3.back, r, 8);
                }
            Place(mb, o, at, Quaternion.Euler(0, yaw, 0));
        }

        // ------------------------------------------------------------------ tube and board scaffolds
        static void Scaffold(Transform parent, string name, Vector3 o, Vector3 along, Vector3 inward, int bays, float[] decks, float top, params (int deck, int bay)[] noRail)
        {
            const float bl = 2.1f, dp = 1.3f, r = 0.024f;
            var mb = new MB(K); var bo = new MB(K);
            var dn = V(0, 1, 0);
            var lifts = new List<float> { 2.08f };                 // (over head height: at half the deck's height, 1.71 m, it kept the player out of the building) lifts.AddRange(decks.Select(d => d - 0.075f)); lifts.Add(decks[^1] + 1.05f);
            for (int i = 0; i <= bays; i++)
            {
                foreach (var s in new[] { 0f, dp })
                {
                    var p = o + along * (i * bl) + inward * s; float gy = Hgt(p.x, p.z);
                    p.y = gy;
                    Beam(bo, boards, p - along * 0.32f + dn * 0.02f, p + along * 0.32f + dn * 0.02f, 0.225f, 0.04f);
                    mb.Box(p + V(-0.075f, 0.04f, -0.075f), p + V(0.075f, 0.048f, 0.075f), galv);
                    Pipe(mb, galv, p + dn * 0.045f, V(p.x, top + (s > 0 ? -0.35f : 0f) + R(0f, 0.3f), p.z), r, 8);
                    foreach (var y in lifts) if (y < top) { BoxQ(mb, V(p.x, y, p.z) + (s > 0 ? -inward : inward) * 0.03f, V(0.075f, 0.075f, 0.075f), Quaternion.LookRotation(inward), steelDark); }
                }
                foreach (var y in lifts) { if (y >= top) continue; var a = o + along * (i * bl + 0.05f); a.y = y - 0.05f; Pipe(mb, galv, a - inward * 0.12f, a + inward * (dp + 0.16f), r, 8); }
            }
            float L = bays * bl;
            foreach (var y in lifts) foreach (var s in new[] { 0.05f, dp - 0.05f }) { if (y >= top) continue; var a = o + inward * s; a.y = y; Pipe(mb, galv, a - along * 0.18f, a + along * (L + 0.22f), r, 8); }
            for (int d = 0; d < decks.Length; d++)
                for (int b = 0; b < bays; b++)
                {
                    float y = decks[d];
                    for (int k = 0; k < 6; k++)
                    {
                        var a = o + along * (b * bl - 0.06f + R(-0.05f, 0.05f)) + inward * (0.13f + k * 0.235f); a.y = y - 0.021f + (b % 2) * 0.004f;
                        Beam(bo, boards, a, a + along * (bl + 0.12f + R(-0.03f, 0.05f)), 0.225f, 0.038f);
                    }
                    if (noRail.Any(q => q.deck == d && q.bay == b)) continue;
                    foreach (var h in new[] { 0.5f, 1.0f }) { var a = o + along * (b * bl) + inward * 0.05f; a.y = y + h; Pipe(mb, galv, a, a + along * bl, r, 8); }
                    var tb = o + along * (b * bl) + inward * 0.07f; tb.y = y + 0.11f; Beam(bo, boards, tb, tb + along * bl, 0.035f, 0.2f);
                }
            // rails across both ends, diagonals on the outside
            foreach (var e in new[] { 0f, L }) foreach (var y in decks) foreach (var h in new[] { 0.5f, 1.0f }) { if (e > 0f && name.Contains("west") && y < 4f) continue; var a = o + along * e; a.y = y + h; Pipe(mb, galv, a, a + inward * dp, r, 8); }
            for (int b = 0; b < bays; b += 2)
            {
                var a = o + along * (b * bl) - inward * 0.05f; a.y = 0.3f; var c = o + along * ((b + 1) * bl) - inward * 0.05f; c.y = decks[0] - 0.1f;
                Pipe(mb, galv, a, c, r, 8); a.y = decks[0] + 0.1f; c.y = decks[^1] - 0.1f; Pipe(mb, galv, c - V(0, decks[^1] - 0.2f - decks[0], 0), a + V(0, decks[^1] - 0.2f - decks[0], 0), r, 8);
            }
            var mid = o + along * (L / 2);
            K.Put(name, mb, mid, parent, MapKit.Col.Mesh, 0.3f);
            K.Put(name + " boards", bo, mid, parent, MapKit.Col.Mesh, 0.7f);
        }

        static void Scaffolds()
        {
            var g = Group("Scaffolds");
            Scaffold(g, "Scaffold south", V(-4.4f, 0, 4.02f), Vector3.right, Vector3.forward, 7, new[] { 3.42f, 6.72f }, 8.3f, (1, 5), (0, 2));
            Scaffold(g, "Scaffold west", V(-6.03f, 0, 6.0f), Vector3.forward, Vector3.right, 6, new[] { 3.42f, 6.72f }, 8.3f, (0, 3), (1, 1));
            Steps(g, "Scaffold stair", V(-5.35f, 3.42f, 18.62f), Vector3.back, 0.95f, 3.42f);
            // debris netting on part of the front, the company's banner on the rest
            var nt = new MB(K);
            Sheet(nt, net, V(1.95f, 3.5f, 3.95f), V(10.4f, 3.5f, 3.95f), 4.7f, 0.12f);
            K.Put("Scaffold netting", nt, V(6f, 5f, 3.95f), g, MapKit.Col.Soft, 0.3f, baked: false, ambient: Amb);
            var bn = new MB(K);
            bn.Box(V(-4.35f, 4.75f, 3.93f), V(1.65f, 6.25f, 3.955f), plastWhite, plastWhite, plastWhite, plastWhite, plastWhite, null);
            PanelN(bn, company, V(-1.35f, 5.5f, 3.93f), Vector3.back, 6f, 1.5f);
            PanelN(bn, sScaff, V(-6.55f, 1.55f, 24.33f), Vector3.forward, 0.55f, 0.41f); PanelN(bn, plastWhite, V(-6.55f, 1.55f, 24.326f), Vector3.back, 0.55f, 0.41f);
            foreach (var x in new[] { -6.77f, -6.33f }) Pipe(bn, galv, V(x, 0, 24.3f), V(x, 1.78f, 24.3f), 0.015f, 6);
            // (155: beside the stair's foot, solid; it stood in the way in, without a collider)
            K.Put("Scaffold signs", bn, V(-1.4f, 5.5f, 3.94f), g, MapKit.Col.Mesh, 0.5f);
            // the rubble chute from the top deck into the skip
            var ch = new MB(K);
            var p = V(10.0f, F2 + 0.95f, 3.55f);
            ch.Box(V(9.55f, F2 + 0.75f, 3.45f), V(10.45f, F2 + 0.8f, 4.35f), galv);
            Lathe(ch, chute, p - V(0, 0.55f, 0), new[] { (0.27f, 0f), (0.29f, 0.3f), (0.46f, 0.62f) }, 18, true);
            for (int i = 0; i < 6; i++)
            {
                float y = p.y - 1.25f - i * 0.86f; float dz = -0.05f * i, dx = 0.07f * i * i * 0.3f;
                Lathe(ch, chute, V(p.x + dx, y, p.z + dz), new[] { (0.235f, 0f), (0.24f, 0.05f), (0.31f, 0.98f), (0.33f, 1.02f) }, 18, true, black);
                foreach (var s in new[] { -0.33f, 0.33f }) Pipe(ch, steelDark, V(p.x + dx + s, y + 0.95f, p.z + dz), V(p.x + dx + s * 0.95f, y + 0.1f, p.z + dz), 0.006f, 4, false);
            }
            K.Put("Rubble chute", ch, V(10f, 4.5f, 3.5f), g, MapKit.Col.Mesh, 0.4f);
        }

        // ------------------------------------------------------------------ the pit: pads with rebar cages, a wall's starter bars, one pad being poured, a gangway
        static void Pit()
        {
            var g = Group("Pit");
            int i = 0;
            foreach (var x in new[] { -17.6f, -12.2f }) foreach (var z in new[] { 14.4f, 18.6f, 22.9f })
            {
                if (x > -13f && z > 22f) continue;
                var p = new MB(K);
                p.Box(V(x - 0.95f, PD - 0.2f, z - 0.95f), V(x + 0.95f, PD + 0.42f, z + 0.95f), concForm, concForm, conc, null, concForm, concForm);
                K.Put($"Pad {i}", p, V(x, PD, z), g, MapKit.Col.Box, 1f);
                var c = new MB(K); bare = new();
                Cage(c, V(x, PD + 0.4f, z), 0.3f, i == 1 || i == 4 ? 1.35f : 1.1f, 4, i == 0 || i == 3);
                PutBars(g);
                K.Put($"Rebar cage {i}", c, V(x, PD + 0.4f, z), g, MapKit.Col.Mesh, 0.4f);
                i++;
            }
            // the footing of a wall along the pit's west side, a row of starter bars out of it
            var w = new MB(K);
            w.Box(V(-19.7f, PD - 0.2f, 13f), V(-19.0f, PD + 0.3f, 24.2f), concForm, concForm, conc, null, concForm, concForm);
            K.Put("Wall footing", w, V(-19.4f, PD, 18.6f), g, MapKit.Col.Box, 1f);
            var wb = new MB(K); bare = new();
            for (float z = 13.2f; z < 24.1f; z += 0.3f) foreach (var x in new[] { -19.5f, -19.2f }) Bar(wb, V(x, PD + 0.28f, z), R(0.95f, 1.1f), 0.011f, z < 16f);
            K.Put("Rebar wall", wb, V(-19.35f, PD, 18.6f), g, MapKit.Col.Mesh, 0.3f); PutBars(g, 10);
            // the pad being poured: a box of ply full of wet concrete
            const float wx = -12.2f, wz = 22.9f, hw = 1.35f, wt = PD + 0.72f;
            var f = new MB(K);
            foreach (var s in new[] { -1f, 1f })
            {
                f.Box(V(wx - hw, PD - 0.1f, wz + s * hw - 0.012f), V(wx + hw, wt + 0.1f, wz + s * hw + 0.012f), plyForm); f.Box(V(wx + s * hw - 0.012f, PD - 0.1f, wz - hw), V(wx + s * hw + 0.012f, wt + 0.1f, wz + hw), plyForm);
                for (int k = 0; k < 4; k++) { float t = -hw + 0.3f + k * 0.7f; Beam(f, boards, V(wx + t, PD - 0.1f, wz + s * (hw + 0.05f)), V(wx + t, wt + 0.15f, wz + s * (hw + 0.05f)), 0.09f, 0.045f); Beam(f, boards, V(wx + s * (hw + 0.05f), PD - 0.1f, wz + t), V(wx + s * (hw + 0.05f), wt + 0.15f, wz + t), 0.045f, 0.09f); }
            }
            K.Put("Pour form", f, V(wx, PD, wz), g, MapKit.Col.Mesh, 0.7f);
            var wc = new MB(K);
            const int n = 14; float H(int a, int b) => wt + 0.025f * (N(a * 0.9f, b * 0.9f, 61) - 0.5f) + 0.012f * (N(a * 2.3f, b * 2.3f, 62) - 0.5f);
            for (int a = 0; a < n; a++) for (int b = 0; b < n; b++)
            {
                Vector3 P(int u, int v) => V(wx - hw + 2 * hw * u / n, H(u, v), wz - hw + 2 * hw * v / n);
                wc.Quad(wetConc, P(a, b), P(a, b + 1), P(a + 1, b + 1), P(a + 1, b), V2(a / 9f, b / 9f), V2(a / 9f, (b + 1) / 9f), V2((a + 1) / 9f, (b + 1) / 9f), V2((a + 1) / 9f, b / 9f));
            }
            var wgo = K.Put("Wet concrete", wc, V(wx, wt, wz), g, MapKit.Col.None, 1f, shadows: false);
            var bc = wgo.AddComponent<BoxCollider>(); bc.center = V(0, -0.06f, 0); bc.size = V(2 * hw, 0.1f, 2 * hw);
            Marker("Wet min", V(wx - hw, PD, wz - hw), g); Marker("Wet max", V(wx + hw, wt, wz + hw), g);
            // the gangway over the pads: two steel beams, boards across, a rail on one side only
            var gw = new MB(K); const float gz = 18.6f;
            foreach (var s in new[] { -0.42f, 0.42f }) { Beam(gw, rust, V(-22.6f, 0.03f, gz + s), V(-7.0f, 0.03f, gz + s), 0.11f, 0.016f); Beam(gw, rust, V(-22.6f, -0.13f, gz + s), V(-7.0f, -0.13f, gz + s), 0.11f, 0.016f); Beam(gw, rust, V(-22.6f, -0.05f, gz + s), V(-7.0f, -0.05f, gz + s), 0.012f, 0.15f); }
            for (float x = -22.5f; x < -7f; x += 0.235f) if (R() > 0.03f) Beam(gw, boards, V(x + 0.11f, 0.058f, gz - 0.52f + R(-0.03f, 0.03f)), V(x + 0.11f, 0.058f, gz + 0.52f + R(-0.03f, 0.03f)), 0.225f, 0.038f);
            foreach (var s in new[] { -0.42f, 0.42f }) { Beam(gw, boards, V(-14.9f, PD - 0.3f, gz + s * 1.3f), V(-14.9f, -0.14f, gz + s), 0.14f, 0.14f); }
            Beam(gw, boards, V(-14.9f, -0.18f, gz - 0.6f), V(-14.9f, -0.18f, gz + 0.6f), 0.14f, 0.1f); Beam(gw, boards, V(-14.9f, -1.9f, gz - 0.5f), V(-14.9f, -0.4f, gz + 0.42f), 0.04f, 0.12f);
            for (float x = -22.4f; x < -7f; x += 2.2f) Pipe(gw, galv, V(x, -0.1f, gz - 0.55f), V(x, 1.1f, gz - 0.55f), 0.021f, 8);
            foreach (var y in new[] { 0.6f, 1.08f }) Pipe(gw, galv, V(-22.5f, y, gz - 0.55f), V(-7.1f, y, gz - 0.55f), 0.021f, 8);
            Place(gw, 0, V(0, 0.16f, 0), Quaternion.identity);               // up on sills: room to stand under it
            foreach (var x in new[] { -22.45f, -7.15f }) Beam(gw, boards, V(x, -0.08f, gz - 0.75f), V(x, -0.08f, gz + 0.75f), 0.24f, 0.2f);
            K.Put("Gangway", gw, V(-14.8f, 0, gz), g, MapKit.Col.Mesh, 0.6f);
            // orange mesh round the rim (down in places), signs
            var rm = new MB(K); var rp = new MB(K);
            var rim = new[] { V(-7.0f, 0, 11.6f), V(-7.0f, 0, 17.8f) }; var rim2 = new[] { V(-7.0f, 0, 19.4f), V(-7.0f, 0, 27.6f), V(-15f, 0, 27.7f), V(-22.4f, 0, 27.6f) }; var rim3 = new[] { V(-22.4f, 0, 9.4f), V(-19.4f, 0, 9.3f) };
            foreach (var line in new[] { rim, rim2, rim3 })
                for (int a = 0; a + 1 < line.Length; a++)
                {
                    float len = (line[a + 1] - line[a]).magnitude; int m = Mathf.CeilToInt(len / 2f);
                    for (int b = 0; b <= m; b++) { var p = Vector3.Lerp(line[a], line[a + 1], b / (float)m); p.y = Hgt(p.x, p.z); Bar(rp, p - V(0, 0.2f, 0), 1.4f, 0.01f, true, 0.06f); }
                    for (int b = 0; b < m; b++) { if (R() < 0.12f) continue; var p = Vector3.Lerp(line[a], line[a + 1], b / (float)m); var q = Vector3.Lerp(line[a], line[a + 1], (b + 1) / (float)m); p.y = Hgt(p.x, p.z) + 0.1f; q.y = Hgt(q.x, q.z) + 0.1f; Sheet(rm, orangeMesh, p, q, 0.95f, 0.14f); }
                }
            K.Put("Pit fence", rm, V(-10f, 0.5f, 22f), g, MapKit.Col.Soft, 0.3f, baked: false, ambient: Amb);
            K.Put("Pit fence pins", rp, V(-10f, 0.5f, 22f), g, MapKit.Col.Mesh, 0.2f);
            var sg = new MB(K);
            StakeSign(sg, sExc, V(-13.6f, 0, 8.9f), 8f, 0.9f, 0.68f, 1.25f); StakeSign(sg, sExc, V(-6.75f, 0, 20.6f), 90f, 0.7f, 0.52f, 1.15f); StakeSign(sg, sWet, V(-10.55f, PD, 22.2f), 70f, 0.6f, 0.45f, 1.05f);
            K.Put("Pit signs", sg, V(-10f, 0, 15f), g, MapKit.Col.Mesh, 0.4f);
            // a submersible pump by the deep puddle with its hose out over the side, a ladder, a spade
            var mi = new MB(K);
            mi.Cyl(yellow, V(-15.6f, PD - 0.05f, 21.2f), 0.14f, 0.42f, 14, true); mi.Cyl(black, V(-15.6f, PD + 0.37f, 21.2f), 0.1f, 0.06f, 12, true);
            var hose = new List<Vector3>(); for (int k = 0; k <= 16; k++) { float t = k / 16f; float x = Mathf.Lerp(-15.5f, -15.0f, t), z = Mathf.Lerp(21.3f, 29f, t); hose.Add(V(x + 0.25f * Mathf.Sin(t * 9f), Hgt(x + 0.25f * Mathf.Sin(t * 9f), z) + 0.05f, z)); }
            mi.Tube(blueTarp, hose, 0.045f, 8);
            foreach (var s in new[] { -0.2f, 0.2f }) Pipe(mi, galv, V(-9.75f, PD, 20.9f + s), V(-7.75f, 0.95f, 20.9f + s), 0.025f, 8);
            for (int k = 1; k < 11; k++) { var a = Vector3.Lerp(V(-9.75f, PD, 20.9f), V(-7.75f, 0.95f, 20.9f), k / 11f); Pipe(mi, galv, a + V(0, 0, -0.2f), a + V(0, 0, 0.2f), 0.014f, 6); }
            K.Put("Pit things", mi, V(-13f, PD, 22f), g, MapKit.Col.Mesh, 0.4f);
        }

        // ------------------------------------------------------------------ the tower crane, its load hanging over the yard
        static readonly Vector3 CraneAt = new(-14f, 0f, 31.2f), LoadAt = new(-6.4f, 6.2f, 0.2f);
        static void Crane()
        {
            var g = Group("Crane");
            const float H = 27f, w = 0.75f;
            var ba = new MB(K);
            ba.Box(CraneAt + V(-2f, -0.3f, -2f), CraneAt + V(2f, 0.42f, 2f), concForm, concForm, conc, null, concForm, concForm);
            K.Put("Crane base", ba, CraneAt, g, MapKit.Col.Box, 1f);
            var ms = new MB(K);
            var c = new[] { V(-w, 0, -w), V(w, 0, -w), V(w, 0, w), V(-w, 0, w) };
            for (int i = 0; i < 4; i++) { ms.Box(CraneAt + c[i] + V(-0.22f, 0.42f, -0.22f), CraneAt + c[i] + V(0.22f, 0.47f, 0.22f), steelDark); Beam(ms, yellow, CraneAt + c[i] + V(0, 0.42f, 0), CraneAt + c[i] + V(0, H, 0), 0.15f, 0.15f); }
            int lv = 0;
            for (float y = 0.55f; y < H - 1f; y += 1.5f, lv++)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = CraneAt + c[i], b = CraneAt + c[(i + 1) % 4];
                    Beam(ms, yellow, a + V(0, y, 0), b + V(0, y, 0), 0.07f, 0.07f);
                    if (lv % 2 == 0) Beam(ms, yellow, a + V(0, y, 0), b + V(0, y + 1.5f, 0), 0.06f, 0.06f); else Beam(ms, yellow, b + V(0, y, 0), a + V(0, y + 1.5f, 0), 0.06f, 0.06f);
                }
            // the ladder inside it
            foreach (var s in new[] { -0.2f, 0.2f }) Pipe(ms, galv, CraneAt + V(s, 0.42f, 0.45f), CraneAt + V(s, H, 0.45f), 0.018f, 5);
            for (float y = 0.7f; y < H; y += 0.3f) Pipe(ms, galv, CraneAt + V(-0.2f, y, 0.45f), CraneAt + V(0.2f, y, 0.45f), 0.012f, 4, false);
            K.Put("Crane mast", ms, CraneAt + V(0, H / 2, 0), g, MapKit.Col.Mesh, 0.15f);
            // (149: nobody walks or is thrown through between its bars; rounds and blood pass)
            Blocker("Crane blocker", CraneAt + V(-w - 0.07f, 0.40f, -w - 0.07f), CraneAt + V(w + 0.07f, H, w + 0.07f), g);
            // the top: slewing ring, cab, the jib out to the load, the counter-jib with its weights, the tower head and ties
            var to = LoadAt - CraneAt; to.y = 0; float reach = to.magnitude; to /= reach;
            var q = Quaternion.LookRotation(to); int o0;
            var j = new MB(K); o0 = 0;
            j.Cyl(steelDark, V(0, H, 0), 0.95f, 0.45f, 20, true, true);
            j.Box(V(-0.8f, H + 0.45f, -0.9f), V(0.8f, H + 1.2f, 0.9f), yellow);
            const float jy = H + 1.35f, jl = 37f;
            for (int i = 0; i < 4; i++) { float sx = i % 2 == 0 ? -0.7f : 0.7f, sz = i < 2 ? -0.7f : 0.7f; Beam(j, yellow, V(sx, H + 1.2f, sz), V(sx * 0.15f, H + 7f, sz * 0.15f), 0.12f, 0.12f); }
            for (float y = 2.6f; y < 6.5f; y += 1.3f) { float k = Mathf.Lerp(0.7f, 0.1f, (y - 1.2f) / 5.8f); for (int i = 0; i < 4; i++) { var a = new[] { V(-k, 0, -k), V(k, 0, -k), V(k, 0, k), V(-k, 0, k) }; Beam(j, yellow, a[i] + V(0, H + y, 0), a[(i + 1) % 4] + V(0, H + y, 0), 0.06f, 0.06f); } }
            // the jib: two lower chords, one upper, laced
            foreach (var s in new[] { -0.6f, 0.6f }) Beam(j, yellow, V(s, jy, 0.6f), V(s, jy, jl), 0.11f, 0.11f);
            Beam(j, yellow, V(0, jy + 1.15f, 0.6f), V(0, jy + 1.05f, jl - 0.8f), 0.11f, 0.11f);
            for (float z = 0.6f; z < jl - 1.2f; z += 1.5f) foreach (var s in new[] { -0.6f, 0.6f })
            {
                Beam(j, yellow, V(s, jy, z), V(0, jy + 1.12f, z + 0.75f), 0.05f, 0.05f); Beam(j, yellow, V(0, jy + 1.12f, z + 0.75f), V(s, jy, z + 1.5f), 0.05f, 0.05f);
                if (s < 0) { Beam(j, yellow, V(-0.6f, jy, z), V(0.6f, jy, z), 0.05f, 0.05f); }
            }
            Beam(j, yellow, V(-0.6f, jy, jl), V(0.6f, jy, jl), 0.09f, 0.09f);
            // the counter-jib, concrete weights hung in it, a winch, a company board
            foreach (var s in new[] { -0.6f, 0.6f }) { Beam(j, yellow, V(s, jy, -0.6f), V(s, jy, -11.5f), 0.14f, 0.2f); Pipe(j, galv, V(s, jy + 1.1f, -0.8f), V(s, jy + 1.1f, -11.4f), 0.02f, 5); for (float z = -1f; z > -11.5f; z -= 1.5f) Pipe(j, galv, V(s, jy, z), V(s, jy + 1.1f, z), 0.018f, 5, false); }
            for (float z = -1f; z > -8.5f; z -= 0.75f) Beam(j, yellow, V(-0.6f, jy, z), V(0.6f, jy, z), 0.06f, 0.06f);
            for (int k = 0; k < 4; k++) j.Box(V(-0.5f, jy - 1.9f, -11.3f + k * 0.55f), V(0.5f, jy + 0.35f, -10.85f + k * 0.55f), conc);
            j.Box(V(-0.5f, jy + 0.1f, -7.2f), V(0.5f, jy + 0.9f, -5.6f), blue);
            // ties, the cab
            foreach (var s in new[] { -0.08f, 0.08f }) { Pipe(j, steelDark, V(s, H + 6.95f, 0), V(s * 3, jy + 1.15f, 22f), 0.025f, 5, false); Pipe(j, steelDark, V(s, H + 6.95f, 0), V(s * 6, jy + 0.1f, -10.6f), 0.03f, 5, false); }
            j.Box(V(0.85f, H + 0.1f, 0.1f), V(1.95f, H + 0.95f, 1.8f), yellow); j.Box(V(0.85f, H + 2.05f, 0.1f), V(1.95f, H + 2.13f, 1.8f), yellow); j.Box(V(0.88f, H + 0.95f, 0.13f), V(1.92f, H + 2.05f, 1.75f), cabGlass);
            foreach (var x in new[] { 0.88f, 1.92f }) foreach (var z in new[] { 0.13f, 1.75f }) Beam(j, black, V(x, H + 0.95f, z), V(x, H + 2.05f, z), 0.05f, 0.05f);
            Place(j, o0, CraneAt, q);
            foreach (var s in new[] { -1f, 1f }) PanelN(j, company, CraneAt + q * V(s * 0.72f, jy + 0.62f, -3.4f), q * V(s, 0, 0), 4f, 1f);
            var tr = new MB(K); var tp = CraneAt + to * reach; tp.y = jy;
            // (164: a thing of its own: the crane can be driven. Its frame, wheels on the lower chords, the two sheaves the rope runs over)
            var ty = new MB(K); BoxQ(ty, V(0, -0.14f, 0), V(1.3f, 0.12f, 1.1f), Quaternion.identity, steelDark); foreach (var x in new[] { -0.62f, 0.62f }) { BoxQ(ty, V(x * 1.08f, 0f, 0), V(0.05f, 0.30f, 1.0f), Quaternion.identity, steelDark); foreach (var z in new[] { -0.38f, 0.38f }) Drum(ty, galv, V(x * 1.04f, 0.09f, z), V(x * 0.92f, 0.09f, z), 0.075f, 14, galv); } foreach (var x in new[] { -0.16f, 0.16f }) Drum(ty, yellow, V(x - 0.03f, -0.10f, 0), V(x + 0.03f, -0.10f, 0), 0.19f, 18, yellow);
            Place(ty, 0, tp, q); K.Put("Crane trolley", ty, tp, g, MapKit.Col.None, 0.2f, baked: false, ambient: Amb);
            K.Put("Crane top", j, CraneAt + V(0, H, 0), g, MapKit.Col.Mesh, 0.12f);
            // the ropes (their pivot at the trolley); what hangs on them is its own object (the game side drops it, and brings the next one)
            var hook = V(LoadAt.x, LoadAt.y + 3.1f, LoadAt.z);
            foreach (var s in new[] { V(-0.16f, 0, -0.16f), V(0.16f, 0, -0.16f), V(0.16f, 0, 0.16f), V(-0.16f, 0, 0.16f) }) tr.Tube(black, new[] { tp - V(0, 0.2f, 0) + q * s, hook + V(0, 0.42f, 0) + q * s }, 0.011f, 5);
            K.Put("Crane rope", tr, tp - V(0, 0.2f, 0), g, MapKit.Col.None, 0.2f, baked: false, ambient: Amb);
            var hk = new MB(K);
            hk.Box(hook + V(-0.2f, 0.05f, -0.2f), hook + V(0.2f, 0.45f, 0.2f), yellow); TiledN(hk, hazard, hook + V(0, 0.25f, -0.202f), Vector3.back, 0.4f, 0.4f, 0.4f);
            hk.Tube(steelDark, new[] { hook + V(0, 0.05f, 0), hook + V(0, -0.1f, 0), hook + V(0.1f, -0.2f, 0), hook + V(0.08f, -0.33f, 0), hook + V(-0.04f, -0.36f, 0), hook + V(-0.11f, -0.26f, 0) }, 0.032f, 8);
            K.Put("Crane hook", hk, hook, g, MapKit.Col.Hull, 0.2f, baked: false, ambient: Amb);
            var ld = new MB(K);
            BlockStack(ld, LoadAt - V(0, 0.55f, 0), 12f, 3, 6, 5, V(0.4f, 0.19f, 0.2f), block);
            var lq = Quaternion.Euler(0, 12f, 0); var sl = new MB(K);
            foreach (var z in new[] { -0.36f, 0.36f })
            {
                Vector3 P(float x, float y) => LoadAt + lq * V(x, y, z); var top = hook - V(0, 0.33f, 0);
                sl.Tube(orange, new[] { top, P(-0.62f, 0.76f), P(-0.63f, -0.56f), P(0.63f, -0.56f), P(0.62f, 0.76f), top }, 0.016f, 6);
            }
            var lg = K.Put("Crane load", ld, LoadAt, g, MapKit.Col.None, 0.5f, baked: false, ambient: Amb);
            var lc = lg.AddComponent<BoxCollider>(); lc.center = V(0, 0.08f, 0); lc.size = V(1.35f, 1.32f, 1.25f);
            K.Put("Crane slings", sl, LoadAt, g, MapKit.Col.None, 0.5f, baked: false, ambient: Amb);
            // its box, where one stands well clear and sees it: green lowers the next load, red lets go of this one
            var cs = V(-3.45f, 0, 0.95f); cs.y = Hgt(cs.x, cs.z);
            Controls.CraneRemote(g, "Crane", cs, Vector3.right, ply, orange);
        }

        // ------------------------------------------------------------------ the yard: mixer, table saw, skip, cones, barriers
        static void Yard()
        {
            var g = Group("Yard");
            // ---- the mixer: heaps of sand and gravel, cement on a pallet, water, a barrow
            var hp = new MB(K);
            void Heap(Material m, Vector3 c, float r, float h, int seed)
            {
                const int rings = 9, seg = 30; float t = K.TileOf(m);
                Vector3 P(int i, int j)
                {
                    float a = (j % seg) * 2 * Mathf.PI / seg, k = i / (float)rings, rr = r * k * (0.85f + 0.32f * N(Mathf.Cos(a) * 1.6f + 9f, Mathf.Sin(a) * 1.6f + 9f, seed));
                    float x = c.x + Mathf.Cos(a) * rr, z = c.z + Mathf.Sin(a) * rr;
                    float y = h * (1f - k) * (1.12f - 0.12f * (1f - k)) * (0.94f + 0.14f * N(x * 3.2f, z * 3.2f, seed + 1)) - (i == rings ? 0.12f : 0f);
                    return V(x, Hgt(x, z) + y, z);
                }
                for (int i = 0; i < rings; i++) for (int j = 0; j < seg; j++)
                {
                    Vector3 a = P(i, j), b = P(i, j + 1), d = P(i + 1, j + 1), e = P(i + 1, j);
                    int o = hp.V.Count;
                    Vector2 U(Vector3 p) => V2(p.x / t, p.z / t);
                    if (i == 0) TriF(hp, m, Vector3.up, a, d, e); else Face(hp, m, Vector3.up, a, b, d, e, U(a), U(b), U(d), U(e));
                    for (int v = o; v < hp.V.Count; v++) hp.N[v] = Vector3.Slerp(hp.N[v], (hp.V[v] - V(c.x, c.y - r * 0.9f, c.z)).normalized, 0.5f);
                }
            }
            Heap(sand, V(-12.0f, 0, -2.2f), 1.55f, 0.95f, 71); Heap(K.Surface("Gravel043", 1.4f, new Color(1.25f, 1.2f, 1.1f), key: "cs_gravel"), V(-12.4f, 0, -5.1f), 1.3f, 0.75f, 75);
            K.Put("Sand and gravel", hp, V(-12.2f, 0.4f, -3.6f), g, MapKit.Col.Mesh, 1f);
            Mixer(g, V(-9.6f, 0, -1.6f), 40f);
            var ce = new MB(K);
            Pallet(ce, V(-8.2f, Hgt(-8.2f, -4.9f), -4.9f), 10f);
            for (int y = 0; y < 5; y++) for (int i = 0; i < 6; i++)
            {
                if (y == 4 && i > 1) continue;
                var c = V(-0.38f + (i % 3) * 0.38f, 0.146f + 0.06f + y * 0.115f, i < 3 ? -0.24f : 0.24f); int o = ce.V.Count;
                Lump(ce, cementBag, c, V(0.18f, 0.058f, 0.235f)); Place(ce, o, V(-8.2f, Hgt(-8.2f, -4.9f), -4.9f), Quaternion.Euler(0, 10f + R(-2, 2), 0));
            }
            { int o = ce.V.Count; Lump(ce, cementBag, V(0, 0.055f, 0), V(0.24f, 0.055f, 0.18f)); Place(ce, o, V(-9.15f, Hgt(-9.15f, -3.4f), -3.4f), Quaternion.Euler(4, 65, 0)); }
            K.Put("Cement", ce, V(-8.2f, 0.3f, -4.9f), g, MapKit.Col.Mesh, 0.7f);
            K.Model("Barrel_01", V(-10.9f, 0, -0.2f), 20f, 0.9f, g, MapKit.Col.Box);
            Barrow(g, V(-7.4f, 0, -2.0f), 205f);
            // ---- the carpenter's corner: the table saw, plywood, timber, trestles
            TableSaw(g, V(7f, 0, 0.1f), -20f);
            var cp = new MB(K);
            for (int i = 0; i < 14; i++) { int o = cp.V.Count; cp.Box(V(-0.61f, 0.1f + i * 0.0185f, -1.22f), V(0.61f, 0.1f + i * 0.0185f + 0.018f, 1.22f), i % 5 == 3 ? plyForm : ply); Place(cp, o, V(9.9f, Hgt(9.9f, -0.4f), -0.4f), Quaternion.Euler(0, 12f + R(-1.2f, 1.2f), 0)); }
            foreach (var z in new[] { -0.8f, 0.8f }) { int o = cp.V.Count; Beam(cp, boards, V(-0.65f, 0.05f, z), V(0.65f, 0.05f, z), 0.1f, 0.1f); Place(cp, o, V(9.9f, Hgt(9.9f, -0.4f), -0.4f), Quaternion.Euler(0, 12f, 0)); }
            for (int i = 0; i < 34; i++) { int r = i / 9; float x = 4.3f + (i % 9) * 0.105f; Beam(cp, boards, V(x, 0.16f + r * 0.052f, -1.0f + R(-0.08f, 0.08f)), V(x + R(-0.01f, 0.01f), 0.16f + r * 0.052f, 2.9f + R(-0.15f, 0.15f)), 0.098f, 0.047f); }
            foreach (var z in new[] { -0.3f, 1f, 2.3f }) Beam(cp, boards, V(4.15f, 0.08f, z), V(5.3f, 0.08f, z), 0.09f, 0.1f);
            for (int i = 0; i < 12; i++) { var p = V(R(5.8f, 8.6f), 0.03f, R(-1.6f, 1.8f)); p.y += Hgt(p.x, p.z); BoxQ(cp, p, V(R(0.05f, 0.12f), 0.045f, R(0.12f, 0.5f)), Quaternion.Euler(R(-4, 4), R(0, 360), 0), i % 3 == 0 ? ply : boards); }
            foreach (var x in new[] { 5.9f, 7.9f }) Trestle(cp, V(x, Hgt(x, -3.1f), -3.1f), 90f);
            Beam(cp, boards, V(5.4f, 0.80f, -3.2f), V(8.6f, 0.81f, -3.15f), 0.225f, 0.038f); Beam(cp, boards, V(5.5f, 0.80f, -2.95f), V(8.4f, 0.80f, -2.92f), 0.225f, 0.038f);
            K.Put("Carpenter's things", cp, V(7f, 0.4f, 0f), g, MapKit.Col.Mesh, 0.7f);
            // ---- the skip under the chute
            Skip(g, V(10.4f, 0, 1.9f), 90f);
            // ---- what marks the crane's landing, and stands about
            var cn = new MB(K);
            for (int i = 0; i < 7; i++) { float a = i * 6.283f / 7f + 0.4f; var p = V(LoadAt.x + Mathf.Cos(a) * 2.1f, 0, LoadAt.z + Mathf.Sin(a) * 2.1f); p.y = Hgt(p.x, p.z); Cone(cn, p, i == 3); }
            foreach (var p in new[] { V(3.9f, 0, -9.8f), V(3.3f, 0, -8.0f), V(11.6f, 0, -5.6f), V(-3.9f, 0, -10.2f) }) Cone(cn, V(p.x, Hgt(p.x, p.z), p.z), p.x > 11f);
            K.Put("Cones", cn, V(-3, 0.3f, -3), g, MapKit.Col.Mesh, 0.3f);
            var sg = new MB(K);
            StakeSign(sg, sOver, V(-3.6f, 0, -1.1f), 12f, 0.9f, 0.68f, 1.25f); StakeSign(sg, sSaw, V(5.0f, 0, -1.4f), 18f, 0.7f, 0.52f, 1.1f);
            K.Put("Yard signs", sg, V(0, 1, -1), g, MapKit.Col.Mesh, 0.4f);
            foreach (var (x, z, yaw) in new[] { (5.2f, -10.6f, 90f), (5.2f, -8.4f, 86f), (-5.3f, -10.8f, 90f) }) K.Model("concrete_road_barrier", V(x, 0, z), yaw, 0.8f, g, MapKit.Col.Box);
            K.Model("old_tyre", V(-14.6f, 0, -9.9f), 20f, 0.62f, g, MapKit.Col.Box); K.Model("old_tyre", V(-15.3f, 0, -9.4f), 80f, 0.62f, g, MapKit.Col.Box);
            K.Model("metal_trash_can", V(12.6f, 0, -8.3f), 0f, 0.85f, g, MapKit.Col.Box, keep: "metal_trash_can_rust");
            K.Model("Barrel_01", V(-15.9f, 0, -7.7f), 70f, 0.9f, g, MapKit.Col.Box); K.Model("Barrel_01", V(-16.5f, 0, -8.3f), 10f, 0.9f, g, MapKit.Col.Box);
            Generator(g, V(12.9f, 0, -1.6f), 200f);
            // concrete pipes stacked in the corner (one can crawl in)
            var pp = new MB(K);
            foreach (var (x, y) in new[] { (-19.6f, 0.55f), (-18.45f, 0.55f), (-19.03f, 1.55f) }) Drum(pp, conc, V(x, y, -9.9f), V(x, y, -7.5f), 0.56f, 26, conc, 0.44f);
            foreach (var x in new[] { -20.3f, -17.75f }) foreach (var z in new[] { -9.4f, -8f }) mbWedge(pp, V(x, 0, z), x < -19f ? 1f : -1f);
            K.Put("Concrete pipes", pp, V(-19f, 0.8f, -8.7f), g, MapKit.Col.Mesh, 1f);
        }
        static void mbWedge(MB mb, Vector3 at, float s) => BoxQ(mb, at + V(0, 0.08f, 0), V(0.25f, 0.16f, 0.12f), Quaternion.Euler(0, 0, 18f * s), boards);

        /// <summary>A soft bag: a box with bulging faces.</summary>
        static void Lump(MB mb, Material m, Vector3 c, Vector3 r)
        {
            const int n = 7;
            Vector3 P(float a, float b, float sy)
            {
                float e = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(a), 4f)) * Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(b), 4f)), 0.35f);
                return c + V(a * r.x * (1f - 0.06f * b * b), sy * r.y * e, b * r.z * (1f - 0.06f * a * a));
            }
            foreach (var s in new[] { 1f, -1f }) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                float a0 = -1f + 2f * i / n, a1 = -1f + 2f * (i + 1) / n, b0 = -1f + 2f * j / n, b1 = -1f + 2f * (j + 1) / n;
                int o = mb.V.Count;
                Face(mb, m, V((a0 + a1) * 0.4f, s, (b0 + b1) * 0.4f), P(a0, b0, s), P(a0, b1, s), P(a1, b1, s), P(a1, b0, s), V2(a0, b0), V2(a0, b1), V2(a1, b1), V2(a1, b0));
                for (int v = o; v < mb.V.Count; v++) { var d = mb.V[v] - c; mb.N[v] = V(d.x / (r.x * r.x), d.y / (r.y * r.y), d.z / (r.z * r.z)).normalized; }
            }
        }

        static void Mixer(Transform parent, Vector3 at, float yaw)
        {
            at.y = Hgt(at.x, at.z);
            var q = Quaternion.Euler(0, yaw, 0);
            var mb = new MB(K);
            // a stand on two wheels and two feet, the yoke that holds the drum, the engine's box, the tipping wheel
            foreach (var x in new[] { -0.42f, 0.42f })
            {
                Drum(mb, rubber, V(x + Mathf.Sign(x) * 0.02f, 0.2f, -0.45f), V(x + Mathf.Sign(x) * 0.11f, 0.2f, -0.45f), 0.2f, 18, rubber); Drum(mb, orange, V(x + Mathf.Sign(x) * 0.10f, 0.2f, -0.45f), V(x + Mathf.Sign(x) * 0.12f, 0.2f, -0.45f), 0.11f, 14, orange);
                Beam(mb, orange, V(x, 0.2f, -0.45f), V(x * 0.95f, 0.95f, 0f), 0.05f, 0.05f); Beam(mb, orange, V(x * 1.15f, 0.0f, 0.5f), V(x * 0.95f, 0.95f, 0f), 0.05f, 0.05f);
                mb.Box(V(x * 1.15f - 0.07f, 0, 0.43f), V(x * 1.15f + 0.07f, 0.02f, 0.57f), orange);
                Beam(mb, orange, V(x * 1.2f, 0.95f, 0f), V(x * 0.8f, 0.95f, 0f), 0.09f, 0.09f);
            }
            Beam(mb, orange, V(-0.45f, 0.2f, -0.45f), V(0.45f, 0.2f, -0.45f), 0.05f, 0.05f);
            foreach (var x in new[] { -0.48f, 0.48f }) Beam(mb, orange, V(x, 0.95f, 0f), V(x, 0.62f, -0.36f), 0.06f, 0.08f); Beam(mb, orange, V(-0.48f, 0.62f, -0.36f), V(0.48f, 0.62f, -0.36f), 0.08f, 0.08f);
            // (164: owner, "the box floats there and is just a grey square shape": a real mixer's drive now: an electric motor lying along the yoke in a tin cowl, on a plate
            // bolted to the yoke's end, a guard over its belt, its switch on the terminal box, its lead down to the ground)
            {
                // the plate, stiffened to the leg, four bolts
                BoxQ(mb, V(-0.585f, 0.93f, -0.02f), V(0.012f, 0.40f, 0.36f), Quaternion.identity, orange);
                foreach (var z in new[] { -0.17f, 0.13f }) { BoxQ(mb, V(-0.575f, 0.93f, z), V(0.03f, 0.40f, 0.012f), Quaternion.identity, orange); foreach (var y in new[] { 0.775f, 1.085f }) Drum(mb, galv, V(-0.592f, y, z * 0.72f), V(-0.602f, y, z * 0.72f), 0.011f, 6, galv); }
                Beam(mb, orange, V(-0.458f, 0.42f, 0.28f), V(-0.578f, 0.775f, 0.09f), 0.035f, 0.035f); Beam(mb, orange, V(-0.41f, 0.50f, -0.27f), V(-0.578f, 0.775f, -0.13f), 0.035f, 0.035f);
                // the belt's guard: from the motor's shaft up over the drum's, a pressed tin box with rounded ends
                int o = mb.V.Count; var prof = new List<Vector3>(); for (int i = 0; i <= 10; i++) { float a = Mathf.PI * i / 10f; prof.Add(V(0, 0.085f + Mathf.Sin(a) * 0.075f, -Mathf.Cos(a) * 0.075f)); } for (int i = 0; i <= 10; i++) { float a = Mathf.PI * i / 10f; prof.Add(V(0, -0.115f - Mathf.Sin(a) * 0.055f, Mathf.Cos(a) * 0.055f)); }
                for (int i = 0; i < prof.Count; i++) { Vector3 a = prof[i], b = prof[(i + 1) % prof.Count], n = Vector3.Cross(Vector3.right, b - a).normalized; if (Vector3.Dot(n, (a + b) * 0.5f - V(0, -0.015f, 0)) < 0f) n = -n; Face(mb, orange, n, a, b, b + V(-0.045f, 0, 0), a + V(-0.045f, 0, 0), V2(0, 0), V2(0, 0.1f), V2(0.1f, 0.1f), V2(0.1f, 0)); var mid = V(-0.045f, -0.015f, 0); Face(mb, orange, Vector3.left, mid, a + V(-0.045f, 0, 0), b + V(-0.045f, 0, 0), mid, V2(0, 0), V2(a.z, a.y), V2(b.z, b.y), V2(0, 0)); }
                for (int i = 0; i < 4; i++) BoxQ(mb, V(-0.0455f, 0.035f - i * 0.028f, 0), V(0.002f, 0.010f, 0.07f), Quaternion.identity, black);
                Drum(mb, galv, V(-0.045f, 0.085f, 0), V(-0.053f, 0.085f, 0), 0.016f, 6, galv); Place(mb, o, V(-0.588f, 0.945f, -0.135f), Quaternion.identity);
                // the motor: ribbed all round, a bearing cover in front, the fan's cover with its slots behind; two feet
                o = mb.V.Count; Lathe(mb, steelDark, Vector3.zero, new[] { (0.001f, -0.125f), (0.045f, -0.125f), (0.05f, -0.118f), (0.082f, -0.112f), (0.086f, -0.098f) }, 26);
                { var rib = new List<(float, float)>(); for (int i = 0; i < 11; i++) { float y = -0.098f + i * 0.0165f; rib.Add((0.076f, y)); rib.Add((0.076f, y + 0.0105f)); rib.Add((0.092f, y + 0.0110f)); rib.Add((0.092f, y + 0.0160f)); } Lathe(mb, steelDark, Vector3.zero, rib.ToArray(), 26); }
                Lathe(mb, black, Vector3.zero, new[] { (0.096f, 0.082f), (0.096f, 0.135f), (0.088f, 0.146f), (0.001f, 0.148f) }, 26); for (int i = 0; i < 10; i++) { float a = i * 0.6283f; BoxQ(mb, V(Mathf.Cos(a) * 0.052f, 0.1485f, Mathf.Sin(a) * 0.052f), V(0.050f, 0.0015f, 0.007f), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0), galv); }
                Drum(mb, galv, V(0, -0.14f, 0), V(0, -0.124f, 0), 0.012f, 10, galv); Place(mb, o, V(-0.735f, 0.93f, -0.005f), Quaternion.Euler(90f, 0, 0));
                foreach (var z in new[] { -0.075f, 0.055f }) { mb.Box(V(-0.665f, 0.865f, z - 0.018f), V(-0.590f, 0.885f, z + 0.018f), steelDark); mb.Box(V(-0.665f, 0.975f, z - 0.018f), V(-0.590f, 0.995f, z + 0.018f), steelDark); }
                // the cowl over it: bent tin on two straps, open below and at the side, a drip edge
                const float R0 = 0.128f; const int N = 14; for (int i = 0; i < N; i++) { float a0 = Mathf.Lerp(-0.10f, 2.55f, i / (float)N), a1 = Mathf.Lerp(-0.10f, 2.55f, (i + 1f) / N); Vector3 Q(float a, float z, float r) => V(-0.735f + Mathf.Cos(a) * r, 0.93f + Mathf.Sin(a) * r, z); var n = V(Mathf.Cos((a0 + a1) / 2), Mathf.Sin((a0 + a1) / 2), 0);
                    foreach (var (r, s) in new[] { (R0, 1f), (R0 - 0.003f, -1f) }) Face(mb, orange, n * s, Q(a0, -0.165f, r), Q(a1, -0.165f, r), Q(a1, 0.165f, r), Q(a0, 0.165f, r), V2(i * 0.1f, 0), V2(i * 0.1f + 0.1f, 0), V2(i * 0.1f + 0.1f, 1), V2(i * 0.1f, 1));
                    foreach (var z in new[] { -0.165f, 0.165f }) Face(mb, orange, V(0, 0, Mathf.Sign(z)), Q(a0, z, R0 - 0.010f), Q(a1, z, R0 - 0.010f), Q(a1, z, R0 + 0.002f), Q(a0, z, R0 + 0.002f), V2(0, 0), V2(0.1f, 0), V2(0.1f, 0.1f), V2(0, 0.1f)); }
                { var e = V(-0.735f + Mathf.Cos(2.55f) * R0, 0.93f + Mathf.Sin(2.55f) * R0, 0); mb.Tube(orange, new[] { e + V(0, 0, -0.165f), e + V(0, 0, 0.165f) }, 0.006f, 8); }
                foreach (var z in new[] { -0.12f, 0.12f }) BoxQ(mb, V(-0.735f, 1.045f, z), V(0.022f, 0.034f, 0.014f), Quaternion.identity, galv);
                // the terminal box on its side, that the switch sits on; the lead down the leg to the ground
                mb.Box(V(-0.852f, 0.862f, -0.085f), V(-0.812f, 0.985f, 0.012f), black); mb.Tube(black, Controls.Bent(V(-0.83f, 0.866f, 0.0f), V(-0.835f, 0.80f, 0.02f), V(-0.80f, 0.70f, 0.09f), V(-0.68f, 0.56f, 0.19f), V(-0.545f, 0.40f, 0.29f), V(-0.52f, 0.20f, 0.41f), V(-0.55f, 0.03f, 0.50f), V(-0.66f, 0.012f, 0.62f), V(-0.90f, 0.012f, 0.66f), V(-1.05f, 0.012f, 0.50f), V(-0.98f, 0.012f, 0.32f), V(-0.78f, 0.012f, 0.40f), V(-0.72f, 0.014f, 0.72f), V(-0.95f, 0.014f, 0.98f), V(-1.25f, 0.014f, 1.02f)), 0.0075f, 7);
                Drum(mb, blue, V(-1.25f, 0.026f, 1.02f), V(-1.33f, 0.026f, 1.025f), 0.024f, 14, blue); Drum(mb, blue, V(-1.33f, 0.026f, 1.025f), V(-1.345f, 0.026f, 1.026f), 0.031f, 14, black);
            }
            var ring = Enumerable.Range(0, 21).Select(i => { float a = i * 2 * Mathf.PI / 20; return V(0.68f, 0.95f + Mathf.Cos(a) * 0.24f, Mathf.Sin(a) * 0.24f); }).ToList(); mb.Tube(steelDark, ring, 0.013f, 6);
            foreach (var a in new[] { 0f, 1.57f }) Pipe(mb, steelDark, V(0.68f, 0.95f + Mathf.Cos(a) * 0.24f, Mathf.Sin(a) * 0.24f), V(0.68f, 0.95f - Mathf.Cos(a) * 0.24f, -Mathf.Sin(a) * 0.24f), 0.01f, 6); Pipe(mb, steelDark, V(0.5f, 0.95f, 0), V(0.7f, 0.95f, 0), 0.02f, 8);
            Place(mb, 0, at, q);
            K.Put("Mixer stand", mb, at + V(0, 0.6f, 0), parent, MapKit.Col.Mesh, 0.6f);
            Controls.CamSwitch(parent, "Mixer", at + q * V(-0.902f, 0.925f, -0.036f), q * Vector3.left);
            // the drum: its own, its axis its local up (the game side turns it)
            var dr = new MB(K);
            Lathe(dr, orange, Vector3.zero, new[] { (0.0f, -0.42f), (0.22f, -0.41f), (0.41f, -0.16f), (0.43f, -0.02f), (0.41f, 0.12f), (0.235f, 0.46f), (0.25f, 0.49f) }, 26, true, K.Surface("Concrete034", 0.8f, new Color(0.5f, 0.49f, 0.46f), key: "cs_drumin"));
            foreach (var y in new[] { -0.06f, 0.03f }) dr.Tube(steelDark, Enumerable.Range(0, 27).Select(i => { float a = i * 2 * Mathf.PI / 26; return V(Mathf.Cos(a) * 0.435f, y, Mathf.Sin(a) * 0.435f); }).ToList(), 0.014f, 6);
            foreach (var a in new[] { 0f, 120f, 240f }) BoxQ(dr, Quaternion.Euler(0, a, 0) * V(0.3f, 0.05f, 0), V(0.16f, 0.42f, 0.02f), Quaternion.Euler(0, a, 0) * Quaternion.Euler(0, 25f, 20f), steelDark);
            dr.Disc(wetConc, V(0, -0.2f, 0), 0.36f, 22, true);
            var go = K.Put("Mixer drum", dr, Vector3.zero, parent, MapKit.Col.Mesh, 0.5f, baked: false, ambient: Amb);
            go.transform.SetPositionAndRotation(at + V(0, 0.98f, 0), q * Quaternion.Euler(52f, 0, 0));
            Marker("Mixer mouth", at + V(0, 0.98f, 0) + q * Quaternion.Euler(52f, 0, 0) * V(0, 0.45f, 0), parent, q * Quaternion.Euler(52f, 0, 0));
        }

        static void Barrow(Transform parent, Vector3 at, float yaw)
        {
            at.y = Hgt(at.x, at.z);
            var mb = new MB(K);
            Drum(mb, rubber, V(-0.05f, 0.19f, 0.62f), V(0.05f, 0.19f, 0.62f), 0.19f, 18, orange);
            foreach (var x in new[] { -1f, 1f })
            {
                mb.Tube(steelDark, new[] { V(x * 0.08f, 0.19f, 0.62f), V(x * 0.2f, 0.36f, 0.25f), V(x * 0.27f, 0.42f, -0.35f), V(x * 0.3f, 0.6f, -0.85f) }, 0.016f, 8); Pipe(mb, black, V(x * 0.3f, 0.585f, -0.8f), V(x * 0.302f, 0.64f, -0.95f), 0.02f, 8);
                mb.Tube(steelDark, new[] { V(x * 0.24f, 0.38f, 0.05f), V(x * 0.25f, 0.02f, -0.28f), V(x * 0.27f, 0.41f, -0.42f) }, 0.014f, 6);
            }
            // the tray: a tapered box seen from inside and out, half full of mortar
            Vector3[] t = { V(-0.33f, 0.66f, -0.42f), V(0.33f, 0.66f, -0.42f), V(0.3f, 0.7f, 0.58f), V(-0.3f, 0.7f, 0.58f) }, b = { V(-0.2f, 0.41f, -0.3f), V(0.2f, 0.41f, -0.3f), V(0.16f, 0.38f, 0.28f), V(-0.16f, 0.38f, 0.28f) };
            var m = V(0, 0.55f, 0.05f);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4; var w = (t[i] + t[j] + b[i] + b[j]) * 0.25f - m;
                Face(mb, looGreen, w, t[i], t[j], b[j], b[i], V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0)); Face(mb, looGreen, -w, t[i] - w.normalized * 0.004f, t[j] - w.normalized * 0.004f, b[j], b[i], V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
            }
            Face(mb, looGreen, Vector3.down, b[0], b[1], b[2], b[3], V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            Face(mb, wetConc, Vector3.up, Vector3.Lerp(b[0], t[0], 0.55f), Vector3.Lerp(b[1], t[1], 0.55f), Vector3.Lerp(b[2], t[2], 0.45f), Vector3.Lerp(b[3], t[3], 0.45f), V2(0, 0), V2(0.3f, 0), V2(0.3f, 0.4f), V2(0, 0.4f));
            mb.Tube(looGreen, new List<Vector3>(t) { t[0] }, 0.012f, 6);
            Place(mb, 0, at, Quaternion.Euler(0, yaw, 0));
            K.Put("Wheelbarrow", mb, at + V(0, 0.4f, 0), parent, MapKit.Col.Mesh, 0.5f);
        }

        static void Trestle(MB mb, Vector3 at, float yaw)
        {
            int o = mb.V.Count;
            Beam(mb, boards, V(-0.5f, 0.74f, 0), V(0.5f, 0.74f, 0), 0.05f, 0.1f);
            foreach (var x in new[] { -0.42f, 0.42f }) { foreach (var z in new[] { -0.27f, 0.27f }) Beam(mb, boards, V(x * 1.08f, 0, z), V(x, 0.74f, 0), 0.08f, 0.04f); Beam(mb, boards, V(x * 1.04f, 0.3f, -0.17f), V(x * 1.04f, 0.3f, 0.17f), 0.03f, 0.08f); }
            Place(mb, o, at, Quaternion.Euler(0, yaw, 0));
        }

        static void TableSaw(Transform parent, Vector3 at, float yaw)
        {
            at.y = Hgt(at.x, at.z);
            var q = Quaternion.Euler(0, yaw, 0); const float ty = 0.88f;
            var mb = new MB(K);
            // (the blade stands along z in the table's slot, x -0.004..0.004)
            foreach (var (mn, mx) in new[] { (V(-0.62f, ty - 0.04f, -0.5f), V(-0.012f, ty, 0.5f)), (V(0.012f, ty - 0.04f, -0.5f), V(0.95f, ty, 0.5f)), (V(-0.012f, ty - 0.04f, -0.5f), V(0.012f, ty, -0.17f)), (V(-0.012f, ty - 0.04f, 0.17f), V(0.012f, ty, 0.5f)) }) mb.Box(mn, mx, galv);
            mb.Box(V(-0.36f, 0.42f, -0.36f), V(0.36f, ty - 0.04f, 0.36f), blue);
            foreach (var x in new[] { -0.52f, 0.52f }) foreach (var z in new[] { -0.42f, 0.42f }) Beam(mb, steelDark, V(x * 1.12f, 0, z * 1.1f), V(x, ty - 0.04f, z), 0.04f, 0.04f);
            foreach (var z in new[] { -0.44f, 0.44f }) Beam(mb, steelDark, V(-0.55f, 0.3f, z), V(0.55f, 0.3f, z), 0.03f, 0.03f);
            mb.Box(V(0.30f, ty, -0.52f), V(0.34f, ty + 0.07f, 0.52f), chrome); mb.Box(V(0.27f, ty - 0.03f, -0.58f), V(0.40f, ty + 0.05f, -0.52f), black);
            // a sheet half cut, dust under it
            mb.Box(V(-0.55f, ty + 0.001f, 0.05f), V(-0.004f, ty + 0.019f, 1.1f), ply); mb.Box(V(0.006f, ty + 0.001f, 0.0f), V(0.295f, ty + 0.019f, 1.1f), ply);
            // (its switch hangs off the front edge of the top: under the overhang nobody standing there could reach it; its cable goes back to the motor)
            mb.Box(V(-0.622f, 0.60f, -0.115f), V(-0.614f, ty - 0.02f, 0.015f), steelDark); mb.Box(V(-0.622f, ty - 0.048f, -0.115f), V(-0.540f, ty - 0.040f, 0.015f), steelDark);
            mb.Tube(black, new[] { V(-0.575f, 0.435f, -0.03f), V(-0.53f, 0.405f, -0.03f), V(-0.46f, 0.41f, -0.03f), V(-0.39f, 0.45f, -0.03f), V(-0.35f, 0.49f, -0.03f) }, 0.009f, 8);
            Place(mb, 0, at, q);
            K.Put("Table saw", mb, at + V(0, 0.6f, 0), parent, MapKit.Col.Mesh, 0.8f);
            Controls.PaddleSwitch(parent, "Saw", at + q * V(-0.667f, 0.715f, -0.05f), q * Vector3.left);
            var bl = new MB(K); const float r = 0.155f; const int teeth = 28;
            foreach (var (x, n) in new[] { (-0.0015f, Vector3.left), (0.0015f, Vector3.right) })
                for (int i = 0; i < teeth; i++)
                {
                    float a0 = i * 2 * Mathf.PI / teeth, a1 = (i + 1) * 2 * Mathf.PI / teeth; Vector3 P(float a, float rr) => V(x, Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
                    TriF(bl, saw, n, V(x, 0, 0), P(a0, r * 0.93f), P(a1, r * 0.93f)); TriF(bl, saw, n, P(a0, r * 0.93f), P(a0 + 0.02f, r), P(a1 - 0.07f, r * 0.93f));
                }
            var bg = K.Put("Table saw blade", bl, Vector3.zero, parent, MapKit.Col.None, 0.5f, baked: false, ambient: Amb);
            bg.transform.SetPositionAndRotation(at + q * V(0, ty - 0.055f, 0), q);
            var du = new MB(K);
            for (int i = 0; i < 5; i++) { var p = at + q * V(R(-0.4f, 0.5f), 0, R(-0.4f, 0.8f)); FloorMark(du, K.DecalMat("cs_sawdust", new Color(0.72f, 0.56f, 0.36f), 0.85f, 0.4f), V(p.x, Hgt(p.x, p.z) + 0.03f, p.z), R(0.6f, 1.3f), R(0.5f, 1.1f), R(0, 360)); }
            K.Put("Sawdust", du, at, parent, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        /// <summary>A plate under a station's box saying what its two buttons do.</summary>
        // ------------------------------------------------------------------ (148) what the game side puts in: templates under an inactive "Hazard parts", each round
        // its own origin: blocks of the crane's load (whole, halves, corners), its pallet broken with the bottom row still on it, the slings hanging empty off
        // the hook (origin: the hook), gobs and splats of wet concrete, the red slop the mixer makes of somebody, sawdust
        static void HazardParts()
        {
            var hp = new GameObject("Hazard parts").transform; hp.SetParent(K.Root, false);
            var rr = new System.Random(148); float Q() => (float)rr.NextDouble(); float Q2(float a, float b) => a + (b - a) * Q();
            GameObject T(string n, MB mb, MapKit.Col col = MapKit.Col.None, bool shadows = true) => K.Put(n, mb, Vector3.zero, hp, col, 0.5f, shadows: shadows, baked: false, ambient: Amb);
            var a0 = new MB(K); a0.Box(V(-0.195f, -0.09f, -0.095f), V(0.195f, 0.09f, 0.095f), block); T("Block whole", a0, MapKit.Col.Box);
            // a broken one: its end torn off in steps of a jagged face
            void Broken(string name, float x0, float x1, float rough)
            {
                var mb = new MB(K); const float hy = 0.09f, hz = 0.095f; const int ny = 3, nz = 3; float t = K.TileOf(block);
                float E(int i, int k) => x1 + rough * (N(i * 1.7f + 3f, k * 1.9f + 5f, 90 + name.Length) - 0.5f) * 2f;
                Vector3 P(int i, int k) => V(E(i, k), -hy + 2 * hy * i / ny, -hz + 2 * hz * k / nz);
                for (int i = 0; i < ny; i++) for (int k = 0; k < nz; k++) Face(mb, block, Vector3.right, P(i, k), P(i + 1, k), P(i + 1, k + 1), P(i, k + 1), V2(k * 0.07f, i * 0.07f), V2(k * 0.07f, (i + 1) * 0.07f), V2((k + 1) * 0.07f, (i + 1) * 0.07f), V2((k + 1) * 0.07f, i * 0.07f));
                Face(mb, block, Vector3.left, V(x0, -hy, -hz), V(x0, hy, -hz), V(x0, hy, hz), V(x0, -hy, hz), V2(0, 0), V2(0, 0.2f), V2(0.2f, 0.2f), V2(0.2f, 0));
                for (int k = 0; k < nz; k++) foreach (var i in new[] { 0, ny }) { Vector3 u = P(i, k), v = P(i, k + 1); Face(mb, block, i == 0 ? Vector3.down : Vector3.up, V(x0, u.y, u.z), u, v, V(x0, v.y, v.z), V2(x0 / t, u.z / t), V2(u.x / t, u.z / t), V2(v.x / t, v.z / t), V2(x0 / t, v.z / t)); }
                for (int i = 0; i < ny; i++) foreach (var k in new[] { 0, nz }) { Vector3 u = P(i, k), v = P(i + 1, k); Face(mb, block, k == 0 ? Vector3.back : Vector3.forward, V(x0, u.y, u.z), u, v, V(x0, v.y, v.z), V2(x0 / t, u.y / t), V2(u.x / t, u.y / t), V2(v.x / t, v.y / t), V2(x0 / t, v.y / t)); }
                T(name, mb, MapKit.Col.Box);
            }
            Broken("Block half", -0.10f, 0.09f, 0.045f); Broken("Block bit", -0.05f, 0.03f, 0.03f);
            var pa = new MB(K); Pallet(pa, V(0, -0.07f, 0), 0f);
            for (int x = 0; x < 3; x++) for (int z = 0; z < 5; z++) if ((x * 5 + z) % 4 != 2) pa.BoxTurned(V(-0.4f + x * 0.4f + Q2(-0.02f, 0.02f), 0.165f, -0.4f + z * 0.2f), V(0.39f, 0.18f, 0.19f), Q2(-7f, 7f), block);
            T("Load pallet", pa, MapKit.Col.Box);
            var so = new MB(K);
            foreach (var s in new[] { -1f, 1f }) { so.Tube(orange, new[] { V(s * 0.02f, 0, 0), V(s * 0.07f, -0.7f, s * 0.03f), V(s * 0.05f, -1.75f, s * 0.05f) }, 0.016f, 6); so.Tube(orange, new[] { V(0, 0, s * 0.02f), V(s * 0.03f, -0.6f, s * 0.08f), V(s * 0.04f, -1.35f, s * 0.05f) }, 0.016f, 6); }
            T("Slings empty", so);
            // gobs and splats: grey for the pour and the mixer, red for what the mixer makes of him
            var slop = K.Plain("cs_slop", new Color(0.22f, 0.035f, 0.03f), 0.55f); var gobM = K.Plain("cs_gob", new Color(0.36f, 0.355f, 0.335f), 0.38f); var dustM = K.Plain("cs_dust", new Color(0.78f, 0.6f, 0.38f), 0.1f);
            void Gob(string name, Material m, float r, int seed)
            {
                var mb = new MB(K); const int seg = 9, rings = 6; int o = 0;
                Vector3 P(int i, int k)
                {
                    float th = i * Mathf.PI / rings, ph = (k % seg) * 2 * Mathf.PI / seg; var d = V(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    return d * (r * (0.78f + 0.44f * N(d.x * 1.5f + 7f, d.z * 1.5f + d.y * 1.9f + 11f, seed)));
                }
                for (int i = 0; i < rings; i++) for (int k = 0; k < seg; k++)
                {
                    Vector3 a = P(i, k), b = P(i, k + 1), c = P(i + 1, k + 1), d = P(i + 1, k);
                    if (i == 0) TriF(mb, m, a, a, c, d); else if (i == rings - 1) TriF(mb, m, a, a, b, c); else Face(mb, m, (a + c) * 0.5f, a, b, c, d, V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                }
                for (int v = o; v < mb.V.Count; v++) mb.N[v] = mb.V[v].normalized;
                T(name, mb, MapKit.Col.None, r > 0.015f);
            }
            // (flat on y = 0, a millimetre or two thick, an uneven round edge with fingers)
            void Splat(string name, Material m, float r, int seed)
            {
                var mb = new MB(K); const int seg = 96; int l0 = 5 + seed % 3, l1 = 9 + seed % 4; float E(int k) { float a = k % seg * 2 * Mathf.PI / seg; return r * (0.72f + 0.10f * Mathf.Sin(a * 2f + seed) + 0.13f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * l0 + seed * 1.7f), 2f) + 0.16f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * l1 + seed * 0.9f), 4f)); }
                Vector3 P(int k, float f, float y) { float a = k * 2 * Mathf.PI / seg; return V(Mathf.Cos(a) * E(k) * f, y, Mathf.Sin(a) * E(k) * f); }
                for (int k = 0; k < seg; k++)
                {
                    TriF(mb, m, Vector3.up, V(0, 0.006f, 0), P(k, 0.5f, 0.0055f), P(k + 1, 0.5f, 0.0055f)); Face(mb, m, Vector3.up, P(k, 0.5f, 0.0055f), P(k + 1, 0.5f, 0.0055f), P(k + 1, 0.85f, 0.004f), P(k, 0.85f, 0.004f), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                    Face(mb, m, Vector3.up, P(k, 0.85f, 0.004f), P(k + 1, 0.85f, 0.004f), P(k + 1, 1f, 0.0006f), P(k, 1f, 0.0006f), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                }
                for (int v = 0; v < mb.V.Count; v++) { var d = mb.V[v]; float q = V(d.x, 0, d.z).magnitude; mb.N[v] = q < 1e-5f ? Vector3.up : V(d.x / q * Mathf.Clamp01((0.0057f - d.y) * 200f), 1f, d.z / q * Mathf.Clamp01((0.0057f - d.y) * 200f)).normalized; }
                T(name, mb, MapKit.Col.None, false);
            }
            for (int i = 0; i < 3; i++) { Gob($"Gob {i}", gobM, 0.018f + 0.007f * i, 201 + i); Gob($"Slop {i}", slop, 0.015f + 0.007f * i, 211 + i); Splat($"Splat {i}", gobM, 0.05f + 0.025f * i, 221 + i); Splat($"Slop splat {i}", slop, 0.05f + 0.025f * i, 231 + i); }
            for (int i = 0; i < 2; i++) { var mb = new MB(K);
                // (its sides by hand: MB works a face's way out from its edges, and faces this small came out with none, black)
                void Bx(Vector3 a, Vector3 b) { for (int ax = 0; ax < 3; ax++) foreach (var s in new[] { -1f, 1f }) { var n = Vector3.zero; n[ax] = s; Vector3 P(int q) { var p = Vector3.zero; int u = (ax + 1) % 3, w = (ax + 2) % 3; p[ax] = s < 0 ? a[ax] : b[ax]; p[u] = q == 0 || q == 3 ? a[u] : b[u]; p[w] = q < 2 ? a[w] : b[w]; return p; } int from = mb.V.Count; Face(mb, dustM, n, P(0), P(1), P(2), P(3), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1)); for (int v = from; v < mb.V.Count; v++) mb.N[v] = n; } }
                Bx(V(-0.0035f, -0.0012f, -0.002f), V(0.0035f, 0.0012f, 0.002f)); Bx(V(0.006f, 0.004f, -0.004f), V(0.010f, 0.006f, 0.001f)); Bx(V(-0.008f, -0.006f, 0.005f), V(-0.004f, -0.004f, 0.011f)); T($"Dust {i}", mb, MapKit.Col.None, false); }
            hp.gameObject.SetActive(false);
        }

        static void Skip(Transform parent, Vector3 at, float yaw)
        {
            at.y = Hgt(at.x, at.z);
            var mb = new MB(K);
            // sloped ends, straight sides 1.7 m apart, open on top: made of plates
            const float w = 0.86f, h = 1.22f, l0 = 1.05f, l1 = 1.85f, t = 0.03f, y0 = 0.08f;
            var side = new[] { V2(-l0, y0), V2(l0, y0), V2(l1, h * 0.72f), V2(l1, h), V2(-l1, h), V2(-l1, h * 0.72f) };
            Extrude(mb, skipYel, side, -w - t, -w); Extrude(mb, skipYel, side, w, w + t);
            void Plate(Vector2 a, Vector2 b) { var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * t; Extrude(mb, skipYel, new[] { a, b, b + n, a + n }, -w, w); }
            Plate(side[0], side[1]); Plate(side[1], side[2]); Plate(side[2], side[3]); Plate(side[4], side[5]); Plate(side[5], side[0]);
            foreach (var x in new[] { -w - 0.03f, w + 0.03f }) { Beam(mb, steelDark, V(x, h, -l1), V(x, h, l1), 0.08f, 0.06f); foreach (var z in new[] { -0.9f, 0.9f }) { Beam(mb, steelDark, V(x + Mathf.Sign(x) * 0.03f, y0, z * 0.8f), V(x + Mathf.Sign(x) * 0.03f, h, z), 0.08f, 0.06f); Drum(mb, steelDark, V(x, h * 0.62f, z), V(x + Mathf.Sign(x) * 0.12f, h * 0.62f, z), 0.05f, 10, steelDark); } }
            foreach (var z in new[] { -l1, l1 }) Beam(mb, steelDark, V(-w, h, z), V(w, h, z), 0.06f, 0.06f);
            // what's in it: broken block and board, rubble to two thirds
            for (int i = 0; i < 46; i++)
            {
                float z = R(-1.25f, 1.25f), x = R(-0.72f, 0.72f), y = R(0.45f, 0.86f) + 0.1f * (1f - Mathf.Abs(z)); int k = rng.Next(6);
                var size = k < 3 ? V(R(0.12f, 0.4f), R(0.1f, 0.2f), R(0.12f, 0.3f)) : k == 3 ? V(R(0.2f, 0.6f), 0.013f, R(0.3f, 0.7f)) : V(0.1f, 0.04f, R(0.5f, 1.5f));
                BoxQ(mb, V(x * (k > 3 ? 0.6f : 1f), y, z * 0.9f), size, Quaternion.Euler(R(-35, 35), R(0, 360), R(-35, 35)), k == 0 ? brick : k < 3 ? block : k == 3 ? plasterb : boards);
            }
            mb.Box(V(-w, y0 + t, -l0 - 0.1f), V(w, 0.55f, l0 + 0.1f), null, null, block, null, null, null);
            Place(mb, 0, at, Quaternion.Euler(0, yaw, 0));
            K.Put("Skip", mb, at + V(0, 0.6f, 0), parent, MapKit.Col.Mesh, 0.8f);
        }

        static void Generator(Transform parent, Vector3 at, float yaw)
        {
            at.y = Hgt(at.x, at.z);
            var mb = new MB(K);
            mb.Box(V(-0.95f, 0.22f, -0.5f), V(0.95f, 1.2f, 0.5f), yellow); mb.Box(V(-0.99f, 0.14f, -0.54f), V(0.99f, 0.22f, 0.54f), steelDark); mb.Box(V(-0.97f, 1.2f, -0.52f), V(0.97f, 1.25f, 0.52f), steelDark);
            for (int i = 0; i < 9; i++) mb.Box(V(-0.85f, 0.4f + i * 0.07f, -0.515f), V(-0.2f, 0.43f + i * 0.07f, -0.5f), black);
            mb.Box(V(0.1f, 0.6f, -0.51f), V(0.8f, 1.05f, -0.5f), black); foreach (var x in new[] { 0.25f, 0.45f, 0.65f }) Drum(mb, blue, V(x, 0.42f, -0.5f), V(x, 0.42f, -0.55f), 0.05f, 12, blue);
            Pipe(mb, rust, V(-0.7f, 1.25f, 0.2f), V(-0.7f, 1.5f, 0.2f), 0.035f, 10); foreach (var x in new[] { -0.8f, 0.8f }) mb.Box(V(x - 0.08f, 0, -0.5f), V(x + 0.08f, 0.14f, 0.5f), boards);
            Place(mb, 0, at, Quaternion.Euler(0, yaw, 0));
            K.Put("Generator", mb, at + V(0, 0.6f, 0), parent, MapKit.Col.Mesh, 0.7f);
            K.Model("metal_jerrycan", at + V(1.35f, 0, 0.5f), 40f, 0.45f, parent, MapKit.Col.Box); K.Model("plastic_jerrycan", at + V(1.45f, 0, 0.0f), 200f, 0.42f, parent, MapKit.Col.Box);
            // its cable to the saw
            var cb = new MB(K); var pts = new List<Vector3>(); var a = at + V(-0.4f, 0, -0.2f); var b = V(7.5f, 0, 0.3f);
            for (int i = 0; i <= 24; i++) { float t = i / 24f; var p = Vector3.Lerp(a, b, t) + V(0, 0, 0.35f * Mathf.Sin(t * 11f) * Mathf.Sin(t * 3.14f)); p.y = Hgt(p.x, p.z) + 0.012f; pts.Add(p); }
            cb.Tube(orange, pts, 0.009f, 6); K.Put("Cable", cb, a, parent, MapKit.Col.None, 0.2f, shadows: false);
        }

        // ------------------------------------------------------------------ the excavator (at `at`, facing yaw), its arm down in the pit
        static void Excavator(Vector3 at, float yaw)
        {
            var g = Group("Excavator");
            var mb = new MB(K);
            List<Vector2> Stadium(float len, float h, int seg)
            {
                var p = new List<Vector2>(); float r = h / 2, c = len / 2 - r;
                for (int i = 0; i <= seg; i++) { float a = -Mathf.PI / 2 + Mathf.PI * i / seg; p.Add(V2(c + Mathf.Cos(a) * r, r + Mathf.Sin(a) * r)); }
                for (int i = 0; i <= seg; i++) { float a = Mathf.PI / 2 + Mathf.PI * i / seg; p.Add(V2(-c + Mathf.Cos(a) * r, r + Mathf.Sin(a) * r)); }
                return p;
            }
            foreach (var s in new[] { -1f, 1f })
            {
                float x0 = s * 1.12f - 0.25f, x1 = s * 1.12f + 0.25f;
                Extrude(mb, steelDark, Stadium(3.5f, 0.78f, 8), x0, x1, black);
                Extrude(mb, yellow, new[] { V2(-1.15f, 0.22f), V2(1.15f, 0.22f), V2(1.05f, 0.55f), V2(-1.05f, 0.55f) }, x0 - 0.02f, x1 + 0.02f);
                foreach (var z in new[] { -1.36f, 1.36f }) Drum(mb, yellow, V(x0 - 0.015f, 0.39f, z), V(x1 + 0.015f, 0.39f, z), 0.26f, 18, yellow);
                for (float z = -0.95f; z < 1f; z += 0.38f) Drum(mb, steelDark, V(x0 - 0.01f, 0.15f, z), V(x1 + 0.01f, 0.15f, z), 0.11f, 12, steelDark);
                // the track's shoes
                var st = Stadium(3.56f, 0.84f, 10); float acc = 0f;
                for (int i = 0; i < st.Count; i++) { var a = st[i]; var b = st[(i + 1) % st.Count]; float l = (b - a).magnitude; var d = (b - a) / Mathf.Max(l, 1e-4f); for (; acc < l; acc += 0.19f) { var p = a + d * acc; BoxQ(mb, V(s * 1.12f, p.y - 0.03f, p.x), V(0.54f, 0.05f, 0.06f), Quaternion.Euler(-Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, 0, 0), steelDark); } acc -= l; }
            }
            mb.Box(V(-0.95f, 0.38f, -0.75f), V(0.95f, 0.78f, 0.75f), steelDark); mb.Cyl(steelDark, V(0, 0.78f, 0), 0.62f, 0.2f, 22, true);
            // the house: engine cover and counterweight, the cab on the left
            Extrude(mb, yellow, new[] { V2(-1.25f, 0.98f), V2(0.95f, 0.98f), V2(0.95f, 1.35f), V2(0.35f, 1.62f), V2(0.25f, 1.98f), V2(-1.25f, 1.98f) }, -1.22f, 1.22f);
            Extrude(mb, steelDark, new[] { V2(-1.25f, 0.92f), V2(-1.25f, 1.9f), V2(-1.62f, 1.86f), V2(-1.86f, 1.62f), V2(-1.92f, 1.3f), V2(-1.8f, 0.98f) }, -1.2f, 1.2f);
            PanelN(mb, company, V(0, 1.45f, -1.925f), Vector3.back, 1.3f, 0.325f);
            for (int i = 0; i < 7; i++) mb.Box(V(1.215f, 1.2f + i * 0.09f, -1.1f), V(1.232f, 1.25f + i * 0.09f, -0.3f), black);
            Pipe(mb, rust, V(0.7f, 1.98f, -0.85f), V(0.7f, 2.35f, -0.85f), 0.05f, 12); mb.Tube(steelDark, new[] { V(1.1f, 1.98f, -1.1f), V(1.1f, 2.3f, -1.1f), V(1.1f, 2.3f, 0.1f), V(1.1f, 1.98f, 0.1f) }, 0.018f, 6);
            const float cx0 = -1.22f, cx1 = -0.28f;
            mb.Box(V(cx0, 0.98f, -0.35f), V(cx1, 1.62f, 1.18f), yellow); mb.Box(V(cx0 - 0.02f, 2.78f, -0.4f), V(cx1 + 0.02f, 2.86f, 1.05f), yellow);
            foreach (var x in new[] { cx0 + 0.03f, cx1 - 0.03f }) { Beam(mb, black, V(x, 1.62f, -0.32f), V(x, 2.78f, -0.32f), 0.06f, 0.06f); Beam(mb, black, V(x, 1.62f, 1.14f), V(x, 2.78f, 0.98f), 0.05f, 0.05f); Beam(mb, black, V(x, 1.62f, 0.4f), V(x, 2.78f, 0.36f), 0.04f, 0.04f); Beam(mb, black, V(x, 2.74f, -0.32f), V(x, 2.74f, 1.0f), 0.05f, 0.08f); }
            mb.Box(V(-0.98f, 1.62f, 0.05f), V(-0.52f, 1.72f, 0.5f), black); mb.Box(V(-0.98f, 1.72f, 0.0f), V(-0.52f, 2.35f, 0.12f), black); foreach (var x in new[] { -1.05f, -0.45f }) Pipe(mb, black, V(x, 1.62f, 0.7f), V(x, 1.98f, 0.66f), 0.015f, 6);
            // boom, stick: tapered boxes in side view (forward, up)
            const float bw = 0.17f;
            Extrude(mb, yellow, new[] { V2(0.72f, 1.12f), V2(1.0f, 1.12f), V2(2.55f, 2.95f), V2(3.35f, 3.35f), V2(5.0f, 3.02f), V2(5.1f, 3.28f), V2(3.2f, 3.92f), V2(2.2f, 3.42f), V2(0.72f, 1.5f) }, -bw, bw);
            Extrude(mb, yellow, new[] { V2(4.55f, 3.75f), V2(4.78f, 3.72f), V2(5.3f, 3.0f), V2(5.72f, -0.1f), V2(5.5f, -0.18f), V2(4.85f, 2.75f) }, -0.14f, 0.14f);
            Drum(mb, steelDark, V(-0.21f, 3.12f, 5.02f), V(0.21f, 3.12f, 5.02f), 0.1f, 14, steelDark); Drum(mb, steelDark, V(-0.26f, 1.3f, 0.86f), V(0.26f, 1.3f, 0.86f), 0.12f, 14, steelDark);
            foreach (var x in new[] { -0.29f, 0.29f }) Ram(mb, V(x, 1.12f, 1.25f), V(x * 0.85f, 2.85f, 2.35f), 0.07f); Ram(mb, V(0, 3.98f, 2.75f), V(0, 3.72f, 4.62f), 0.065f); Ram(mb, V(0, 2.95f, 5.55f), V(0, 0.55f, 5.92f), 0.05f);
            Pipe(mb, black, V(0.12f, 1.4f, 0.8f), V(0.12f, 3.5f, 2.3f), 0.018f, 6, false); mb.Tube(black, new[] { V(0.12f, 3.5f, 2.3f), V(0.12f, 4.0f, 3.1f), V(0.12f, 3.7f, 4.4f) }, 0.018f, 6);
            // the bucket: a curved shell between two cheeks, teeth
            var bo = V2(5.62f, -0.15f); const float hw = 0.48f;
            var sh = new[] { V2(0.12f, 0.08f), V2(0.42f, -0.12f), V2(0.56f, -0.48f), V2(0.46f, -0.88f), V2(0.12f, -1.12f), V2(-0.36f, -1.12f), V2(-0.72f, -0.92f) };
            for (int i = 0; i + 1 < sh.Length; i++) { Vector2 a = bo + sh[i], b = bo + sh[i + 1], d = (b - a).normalized, n = new Vector2(d.y, -d.x) * -0.03f; Extrude(mb, steelDark, new[] { a, b, b + n, a + n }, -hw, hw); }
            foreach (var x in new[] { -hw - 0.025f, hw }) Extrude(mb, steelDark, sh.Select(p => bo + p).Concat(new[] { bo + V2(-0.55f, -0.55f), bo + V2(-0.12f, 0.05f) }).ToArray(), x, x + 0.025f);
            for (int i = 0; i < 5; i++) { float x = Mathf.Lerp(-hw + 0.08f, hw - 0.08f, i / 4f); Extrude(mb, rust, new[] { bo + V2(-0.62f, -1.02f), bo + V2(-0.66f, -0.92f), bo + V2(-0.95f, -0.80f) }, x - 0.04f, x + 0.04f); }
            Beam(mb, steelDark, V(0, 0.5f, 5.92f), V(0, -0.12f, 5.98f), 0.12f, 0.08f); Beam(mb, steelDark, V(0, 0.5f, 5.92f), V(0, 0.35f, 5.62f), 0.12f, 0.06f);
            var q = Quaternion.Euler(0, yaw, 0); at.y = Hgt(at.x, at.z) - 0.02f;
            Place(mb, 0, at, q);
            K.Put("Excavator", mb, at + V(0, 1.4f, 0), g, MapKit.Col.Mesh, 0.45f);
            var gl = new MB(K);
            foreach (var x in new[] { cx0 + 0.01f, cx1 - 0.01f }) gl.Quad(cabGlass, V(x, 1.62f, -0.3f), V(x, 2.76f, -0.3f), V(x, 2.76f, 0.98f), V(x, 1.62f, 1.14f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            gl.Quad(cabGlass, V(cx0, 1.62f, 1.15f), V(cx0, 2.76f, 0.99f), V(cx1, 2.76f, 0.99f), V(cx1, 1.62f, 1.15f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0)); gl.Quad(cabGlass, V(cx1, 1.62f, -0.33f), V(cx1, 2.76f, -0.33f), V(cx0, 2.76f, -0.33f), V(cx0, 1.62f, -0.33f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            Place(gl, 0, at, q);
            K.Put("Excavator glass", gl, at + V(0, 2, 0), g, MapKit.Col.None, 0.2f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ containers
        /// <summary>A corrugated steel wall from a to b (its outside to the right of a -> b seen from above is `n`), y0..y1, with holes (from, to, bottom, top).</summary>
        static void Corrugated(MB mb, Material m, Vector3 a, Vector3 b, float y0, float y1, Vector3 n, params (float a, float b, float bot, float top)[] holes)
        {
            float len = (b - a).magnitude, t = K.TileOf(m); var d = (b - a) / len; const float per = 0.28f, dep = 0.036f;
            float Off(float s) { float u = s / per - Mathf.Floor(s / per); return u < 0.32f ? 0f : u < 0.5f ? dep * (u - 0.32f) / 0.18f : u < 0.82f ? dep : dep * (1f - (u - 0.82f) / 0.18f); }
            var cuts = new SortedSet<float> { 0f, len };
            for (float s = 0; s < len; s += per) foreach (var u in new[] { 0f, 0.32f, 0.5f, 0.82f }) if (s + u * per < len) cuts.Add(s + u * per);
            foreach (var h in holes) { cuts.Add(h.a); cuts.Add(h.b); }
            var c = cuts.ToArray();
            for (int i = 0; i + 1 < c.Length; i++)
            {
                if (c[i + 1] - c[i] < 1e-4f) continue;
                float mid = (c[i] + c[i + 1]) / 2; var spans = new List<(float, float)> { (y0, y1) };
                foreach (var h in holes) if (mid > h.a && mid < h.b) spans = new List<(float, float)> { (y0, h.bot), (h.top, y1) };
                Vector3 p = a + d * c[i] - n * Off(c[i] + 1e-4f), q = a + d * c[i + 1] - n * Off(c[i + 1] - 1e-4f);
                foreach (var (lo, hi) in spans) if (hi - lo > 1e-3f) Face(mb, m, n, V(p.x, lo, p.z), V(p.x, hi, p.z), V(q.x, hi, q.z), V(q.x, lo, q.z), V2(c[i] / t, lo / t), V2(c[i] / t, hi / t), V2(c[i + 1] / t, hi / t), V2(c[i + 1] / t, lo / t));
            }
        }

        /// <summary>A shipping container's frame: rails and corner posts (x0..x1, z0..z1, y0..y1).</summary>
        static void ContainerFrame(MB mb, Material m, float x0, float z0, float x1, float z1, float y0, float y1)
        {
            foreach (var y in new[] { y0 + 0.06f, y1 - 0.05f }) { foreach (var z in new[] { z0 + 0.05f, z1 - 0.05f }) Beam(mb, m, V(x0, y, z), V(x1, y, z), 0.1f, 0.12f); foreach (var x in new[] { x0 + 0.05f, x1 - 0.05f }) Beam(mb, m, V(x, y, z0), V(x, y, z1), 0.1f, 0.12f); }
            foreach (var x in new[] { x0 + 0.06f, x1 - 0.06f }) foreach (var z in new[] { z0 + 0.06f, z1 - 0.06f }) { Beam(mb, m, V(x, y0, z), V(x, y1, z), 0.13f, 0.13f); foreach (var y in new[] { y0, y1 - 0.12f }) mb.Box(V(x - 0.08f, y, z - 0.08f), V(x + 0.08f, y + 0.12f, z + 0.08f), steelDark); }
        }

        // the site office: a blue container x 14..20, z -10.6..-8.1, its floor 0.3 up; door and window in its north side
        static void Office()
        {
            var g = Group("Site office");
            const float x0 = 14f, x1 = 20f, z0 = -10.6f, z1 = -8.1f, fl = 0.3f, y0 = 0.1f, top = 2.85f;
            var door = (0.5f, 1.4f, y0, 2.4f); var win = (2.6f, 5.0f, 1.2f, 2.2f); var win2 = (2.2f, 3.8f, 1.3f, 2.15f);
            var mb = new MB(K);
            ContainerFrame(mb, blue, x0, z0, x1, z1, y0, top);
            Corrugated(mb, blue, V(x0 + 0.1f, 0, z1), V(x1 - 0.1f, 0, z1), y0 + 0.1f, top - 0.1f, Vector3.forward, (door.Item1 - 0.1f, door.Item2 - 0.1f, y0, door.Item4), (win.Item1 - 0.1f, win.Item2 - 0.1f, win.Item3, win.Item4));
            Corrugated(mb, blue, V(x0 + 0.1f, 0, z0), V(x1 - 0.1f, 0, z0), y0 + 0.1f, top - 0.1f, Vector3.back, (win2.Item1 - 0.1f, win2.Item2 - 0.1f, win2.Item3, win2.Item4));
            Corrugated(mb, blue, V(x0, 0, z0 + 0.1f), V(x0, 0, z1 - 0.1f), y0 + 0.1f, top - 0.1f, Vector3.left); Corrugated(mb, blue, V(x1, 0, z0 + 0.1f), V(x1, 0, z1 - 0.1f), y0 + 0.1f, top - 0.1f, Vector3.right);
            mb.Box(V(x0 + 0.05f, top - 0.03f, z0 + 0.05f), V(x1 - 0.05f, top + 0.02f, z1 - 0.05f), null, null, roofSheet, null, null, null);
            // the lining: walls, floor, ceiling
            Wall(mb, true, z1 - 0.12f, z1 - 0.045f, x0 + 0.05f, x1 - 0.05f, fl, top - 0.12f, top, lining, lining, lining, lining, white, (x0 + door.Item1, x0 + door.Item2, fl, door.Item4), (x0 + win.Item1, x0 + win.Item2, win.Item3, win.Item4));
            Wall(mb, true, z0 + 0.045f, z0 + 0.12f, x0 + 0.05f, x1 - 0.05f, fl, top - 0.12f, top, lining, lining, lining, lining, white, (x0 + win2.Item1, x0 + win2.Item2, win2.Item3, win2.Item4));
            foreach (var x in new[] { x0 + 0.045f, x1 - 0.12f }) mb.Box(V(x, fl, z0 + 0.12f), V(x + 0.075f, top - 0.12f, z1 - 0.12f), lining);
            mb.Box(V(x0 + 0.05f, y0, z0 + 0.05f), V(x1 - 0.05f, fl, z1 - 0.02f), null, null, lino, null, null, null); mb.Box(V(x0 + 0.05f, top - 0.13f, z0 + 0.05f), V(x1 - 0.05f, top - 0.1f, z1 - 0.05f), null, null, null, white, null, null);
            // window and door frames, the door open against the wall, a step, feet
            foreach (var (a, b, z) in new[] { (x0 + win.Item1, x0 + win.Item2, z1 - 0.02f), (x0 + win2.Item1, x0 + win2.Item2, z0 + 0.02f) })
            {
                float lo = z > -9f ? win.Item3 : win2.Item3, hi = z > -9f ? win.Item4 : win2.Item4;
                foreach (var y in new[] { lo, hi }) Beam(mb, white, V(a - 0.03f, y, z), V(b + 0.03f, y, z), 0.09f, 0.05f); foreach (var x in new[] { a, (a + b) / 2, b }) Beam(mb, white, V(x, lo, z), V(x, hi, z), 0.05f, 0.09f);
            }
            float dx0 = x0 + door.Item1, dx1 = x0 + door.Item2;
            foreach (var x in new[] { dx0, dx1 }) Beam(mb, white, V(x, fl, z1 - 0.03f), V(x, door.Item4, z1 - 0.03f), 0.05f, 0.12f); Beam(mb, white, V(dx0, door.Item4, z1 - 0.03f), V(dx1, door.Item4, z1 - 0.03f), 0.12f, 0.05f);
            { int o = mb.V.Count; mb.Box(V(0, 0, -0.02f), V(0.86f, 2.05f, 0.025f), blue); mb.Box(V(0.74f, 0.95f, 0.025f), V(0.8f, 1.1f, 0.07f), chrome); Place(mb, o, V(dx0 - 0.02f, fl + 0.02f, z1 + 0.02f), Quaternion.Euler(0, -112f, 0)); }
            mb.Box(V(dx0 - 0.1f, 0, z1 + 0.02f), V(dx1 + 0.1f, 0.17f, z1 + 0.55f), boards);
            foreach (var x in new[] { x0 + 0.3f, x1 - 0.6f }) foreach (var z in new[] { z0 + 0.1f, z1 - 0.4f }) mb.Box(V(x, -0.1f, z), V(x + 0.4f, y0, z + 0.3f), block);
            PanelN(mb, office, V(x0 + 2.05f, 2.45f, z1 + 0.012f), Vector3.forward, 1.0f, 0.29f);
            mb.Box(V(x0 + 1.55f, 2.3f, z1 - 0.03f), V(x0 + 2.55f, 2.6f, z1 + 0.01f), plastWhite, plastWhite, plastWhite, plastWhite, null, null);
            K.Put("Office", mb, V(17f, 1.5f, -9.4f), g, MapKit.Col.Mesh, 1.1f);
            // its windows are the game's glass (as the factory's control room: "Window glass", a blocker behind each pane)
            var gl = new MB(K); int nb = 0;
            foreach (var (a, b, lo, hi, z) in new[] { (x0 + win.Item1, x0 + win.Item2, win.Item3, win.Item4, z1 - 0.02f), (x0 + win2.Item1, x0 + win2.Item2, win2.Item3, win2.Item4, z0 + 0.02f) })
                foreach (var (p, q) in new[] { (a + 0.025f, (a + b) / 2 - 0.025f), ((a + b) / 2 + 0.025f, b - 0.025f) })
                {
                    gl.Quad(glass, V(p, lo + 0.025f, z), V(p, hi - 0.025f, z), V(q, hi - 0.025f, z), V(q, lo + 0.025f, z), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                    Blocker($"Glass blocker {nb++}", V(p, lo, z - 0.03f), V(q, hi, z + 0.03f), g);
                }
            K.Put("Window glass", gl, V(17f, 1.7f, z1), g, MapKit.Col.None, 1f, shadows: false, baked: false);
            // inside: a desk along the back with the drawings on it, a kettle, hard hats on pegs, a heater, a board
            var i0 = new MB(K);
            i0.Box(V(x0 + 1.9f, fl + 0.7f, z0 + 0.13f), V(x0 + 4.3f, fl + 0.74f, z0 + 0.88f), boards); foreach (var x in new[] { x0 + 1.95f, x0 + 4.2f }) foreach (var z in new[] { z0 + 0.17f, z0 + 0.8f }) Beam(i0, steelDark, V(x, fl, z), V(x, fl + 0.7f, z), 0.04f, 0.04f);
            FloorMark(i0, plan, V(x0 + 3.3f, fl + 0.744f, z0 + 0.5f), 0.92f, 0.65f, 4f);
            i0.Box(V(x0 + 4.7f, fl, z0 + 0.13f), V(x0 + 5.85f, fl + 0.9f, z0 + 0.7f), white); i0.Cyl(chrome, V(x0 + 5.0f, fl + 0.9f, z0 + 0.4f), 0.08f, 0.2f, 14, true); i0.Cyl(plastWhite, V(x0 + 5.3f, fl + 0.9f, z0 + 0.45f), 0.04f, 0.09f, 10, true); i0.Cyl(orange, V(x0 + 5.45f, fl + 0.9f, z0 + 0.35f), 0.04f, 0.09f, 10, true);
            PanelN(i0, days, V(x1 - 0.125f, fl + 1.6f, -9.3f), Vector3.left, 1.2f, 0.8f); PanelN(i0, plan, V(x0 + 5.0f, fl + 1.65f, z0 + 0.125f), Vector3.forward, 1.0f, 0.7f);
            for (int k = 0; k < 4; k++)
            {
                var c = V(x0 + 0.125f, fl + 1.7f, z0 + 0.55f + k * 0.42f); Pipe(i0, steelDark, c, c + V(0.09f, 0.02f, 0), 0.008f, 5); if (k == 2) continue;
                int o = i0.V.Count; var hm = k == 0 ? plastWhite : k == 1 ? chute : orange; Lathe(i0, hm, Vector3.zero, new[] { (0.17f, 0f), (0.135f, 0.012f), (0.125f, 0.06f), (0.09f, 0.115f), (0f, 0.135f) }, 18); Place(i0, o, c + V(0.05f, -0.12f, 0), Quaternion.Euler(0, 0, -78f));
            }
            i0.Box(V(x0 + 5.0f, fl, z1 - 0.35f), V(x0 + 5.7f, fl + 0.5f, z1 - 0.18f), plastWhite); for (int k = 0; k < 9; k++) i0.Box(V(x0 + 5.05f + k * 0.07f, fl + 0.06f, z1 - 0.37f), V(x0 + 5.08f + k * 0.07f, fl + 0.44f, z1 - 0.35f), white);
            // a strip light
            i0.Box(V(x0 + 2.4f, top - 0.2f, -9.4f), V(x0 + 3.6f, top - 0.13f, -9.25f), white); i0.Box(V(x0 + 2.45f, top - 0.21f, -9.38f), V(x0 + 3.55f, top - 0.2f, -9.27f), warm);
            K.Put("Office things", i0, V(17f, 1.2f, -9.5f), g, MapKit.Col.Mesh, 0.9f);
            K.Model("plastic_monobloc_chair_01", V(x0 + 3.1f, fl, z0 + 1.35f), 165f, 0.8f, g, MapKit.Col.Box); K.Model("metal_stool_01", V(x0 + 4.6f, fl, z0 + 1.3f), 30f, 0.62f, g, MapKit.Col.Box);
            K.Model("korean_fire_extinguisher_01", V(x0 + 1.65f, fl, z1 - 0.3f), 0f, 0.55f, g, MapKit.Col.Box); K.Model("exterior_aircon_unit", V(x1 + 0.35f, 0, -9.4f), 90f, 0.7f, g, MapKit.Col.Box);
            var l = K.Lamp("Office light", LightType.Point, V(x0 + 3f, top - 0.4f, -9.33f), Quaternion.identity, new Color(1f, 0.96f, 0.88f), 0.42f, 4.6f, 60f, false, parent: g, bounce: 1f);
            Pixel(l);
        }

        // the tool store: a red container, x 20.6..23, z -6.2..0.2, its doors at the north end open
        static void Store()
        {
            var g = Group("Tool store");
            const float x0 = 20.55f, x1 = 22.95f, z0 = -6.2f, z1 = -0.2f, y0 = 0.05f, top = 2.65f;
            var mb = new MB(K);
            ContainerFrame(mb, storeRed, x0, z0, x1, z1, y0, top);
            foreach (var (a, b, n) in new[] { (V(x0, 0, z0 + 0.1f), V(x0, 0, z1 - 0.1f), Vector3.left), (V(x1, 0, z0 + 0.1f), V(x1, 0, z1 - 0.1f), Vector3.right), (V(x0 + 0.1f, 0, z0), V(x1 - 0.1f, 0, z0), Vector3.back) }) { Corrugated(mb, storeRed, a, b, y0 + 0.1f, top - 0.1f, n); Corrugated(mb, storeRed, a - n * 0.082f, b - n * 0.082f, y0 + 0.1f, top - 0.1f, -n); }
            mb.Box(V(x0 + 0.05f, top - 0.06f, z0 + 0.05f), V(x1 - 0.05f, top, z1 - 0.05f), null, null, roofSheet, storeRed, null, null); mb.Box(V(x0 + 0.05f, 0f, z0 + 0.05f), V(x1 - 0.05f, y0 + 0.12f, z1), null, null, ply, null, storeRed, null);
            foreach (var s in new[] { -1f, 1f })
            {
                int o = mb.V.Count; mb.Box(V(0, 0, -0.03f), V(1.14f, top - y0 - 0.24f, 0.03f), storeRed); foreach (var x in new[] { 0.35f, 0.8f }) Pipe(mb, galv, V(x, 0, 0.05f), V(x, top - y0 - 0.24f, 0.05f), 0.016f, 6);
                Place(mb, o, V(s < 0 ? x0 + 0.04f : x1 - 0.04f, y0 + 0.12f, z1 + 0.03f), Quaternion.Euler(0, s < 0 ? -108f : -62f, 0));
            }
            // shelves down one side: tins, tools; shovels against the other
            foreach (var y in new[] { 0.55f, 1.15f, 1.75f }) mb.Box(V(x1 - 0.55f, y, z0 + 0.15f), V(x1 - 0.1f, y + 0.02f, z1 - 0.8f), ply); foreach (var z in new[] { z0 + 0.2f, -3.5f, -1.05f }) Beam(mb, boards, V(x1 - 0.53f, y0 + 0.1f, z), V(x1 - 0.53f, 2.2f, z), 0.05f, 0.05f);
            for (int i = 0; i < 30; i++) { float y = new[] { 0.57f, 1.17f, 1.77f }[i % 3], z = z0 + 0.35f + (i / 3) * 0.47f + R(-0.08f, 0.08f); var c = V(x1 - R(0.24f, 0.4f), y, z); if (R() < 0.6f) mb.Cyl(new[] { white, blue, orange, chute, looGreen }[rng.Next(5)], c, R(0.06f, 0.1f), R(0.12f, 0.24f), 14, true); else mb.Box(c - V(0.1f, 0, 0.12f), c + V(0.1f, R(0.1f, 0.28f), 0.12f), rng.Next(2) == 0 ? cementBag : steelDark); }
            for (int i = 0; i < 5; i++) { float z = -5.4f + i * 0.5f; Pipe(mb, boards, V(x0 + 0.35f, y0 + 0.14f, z), V(x0 + 0.13f, 1.55f, z + 0.05f), 0.016f, 8); BoxQ(mb, V(x0 + 0.37f, y0 + 0.3f, z), V(0.02f, 0.3f, 0.22f), Quaternion.Euler(0, 0, 9f), i % 2 == 0 ? steelDark : rust); }
            K.Put("Tool store", mb, V(21.8f, 1.3f, -3.2f), g, MapKit.Col.Mesh, 0.9f);
            K.Model("metal_tool_chest", V(21.4f, y0 + 0.12f, -5.6f), 0f, 0.95f, g, MapKit.Col.Box); K.Model("tool_cart", V(19.4f, 0, 0.6f), 30f, 0.9f, g, MapKit.Col.Box);
        }

        // two portable toilets by the east hoarding; the second's door stands open: Token is on the lid
        static void Toilets()
        {
            var g = Group("Toilets");
            void Loo(string name, float zc, Material body, bool open)
            {
                const float x0 = 21.35f, x1 = 22.5f, h = 2.05f; float z0 = zc - 0.56f, z1 = zc + 0.56f;
                var mb = new MB(K);
                mb.Box(V(x0 - 0.02f, 0, z0 - 0.02f), V(x1 + 0.02f, 0.12f, z1 + 0.02f), K.Plain("cs_looskid", new Color(0.16f, 0.17f, 0.18f), 0.3f));
                void Ribbed(Vector3 a, Vector3 b, Vector3 n)
                {
                    mb.Box(Vector3.Min(a, b) - V(Mathf.Abs(n.x), 0, Mathf.Abs(n.z)) * 0.02f + V(0, 0.12f, 0), Vector3.Max(a, b) + V(Mathf.Abs(n.x), 0, Mathf.Abs(n.z)) * 0.02f + V(0, h, 0), body);
                    for (int i = 1; i < 6; i++) { var p = Vector3.Lerp(a, b, i / 6f) + n * 0.025f; Beam(mb, body, p + V(0, 0.3f, 0), p + V(0, h - 0.35f, 0), 0.07f, 0.02f, Mathf.Abs(n.x) > 0.5f ? Vector3.right : Vector3.forward); }
                }
                Ribbed(V(x1, 0, z0), V(x1, 0, z1), Vector3.right); Ribbed(V(x0, 0, z0), V(x1, 0, z0), Vector3.back); Ribbed(V(x0, 0, z1), V(x1, 0, z1), Vector3.forward);
                foreach (var z in new[] { z0, z1 }) mb.Box(V(x0 - 0.03f, 0.12f, z - 0.05f), V(x0 + 0.05f, h, z + 0.05f), body); mb.Box(V(x0 - 0.03f, h - 0.12f, z0), V(x0 + 0.05f, h, z1), body);
                // the roof: a shallow vault, pale; a vent pipe
                var vault = new List<Vector2>(); for (int i = 0; i <= 10; i++) { float a = Mathf.PI * i / 10f; vault.Add(V2(zc - Mathf.Cos(a) * 0.62f, h + Mathf.Sin(a) * 0.2f)); }
                Extrude(mb, plastWhite, vault, x0 - 0.05f, x1 + 0.05f); Pipe(mb, black, V(x1 - 0.15f, 0.5f, z1 - 0.12f), V(x1 - 0.15f, h + 0.4f, z1 - 0.12f), 0.045f, 10);
                // the door on the west side
                { int o = mb.V.Count; mb.Box(V(-0.02f, 0, 0), V(0.02f, h - 0.27f, 0.98f), body); mb.Box(V(-0.032f, 0.3f, 0.12f), V(-0.02f, h - 0.55f, 0.86f), body); mb.Box(V(-0.05f, 0.95f, 0.86f), V(-0.02f, 1.05f, 0.94f), black); PanelN(mb, loo, V(-0.034f, 1.35f, 0.49f), Vector3.left, 0.56f, 0.28f); Place(mb, o, V(x0, 0.13f, z0 + 0.07f), Quaternion.Euler(0, open ? -118f : 0f, 0)); }
                // inside: the bench with its lid, paper
                mb.Box(V(x1 - 0.55f, 0.12f, z0 + 0.03f), V(x1 - 0.03f, 0.58f, z1 - 0.03f), plastWhite); int lo = mb.V.Count; mb.Cyl(black, V(0, 0, 0), 0.2f, 0.035f, 22, true); Place(mb, lo, V(x1 - 0.32f, 0.58f, zc), Quaternion.identity);
                Drum(mb, plastWhite, V(x1 - 0.5f, 0.95f, z1 - 0.12f), V(x1 - 0.38f, 0.95f, z1 - 0.12f), 0.055f, 14, plastWhite);
                K.Put(name, mb, V(x0 + 0.5f, 1f, zc), g, MapKit.Col.Mesh, 0.9f);
            }
            Loo("Toilet 0", 2.95f, looBlue, false); Loo("Toilet 1", 4.55f, looGreen, true);
            MapToken.Make(K, V(22.18f, 0.617f, 4.55f), -90f);
        }

        // ------------------------------------------------------------------ stacks of material along the east side and behind the frame
        static void Stacks()
        {
            var g = Group("Materials");
            float G(float x, float z) => Hgt(x, z);
            var mb = new MB(K);
            BlockStack(mb, V(19.3f, G(19.3f, 7.4f), 7.4f), 4f, 5, 11, 9, V(0.22f, 0.073f, 0.108f), brick); BlockStack(mb, V(19.4f, G(19.4f, 8.9f), 8.9f), -3f, 5, 11, 9, V(0.22f, 0.073f, 0.108f), brick); BlockStack(mb, V(20.9f, G(20.9f, 7.6f), 7.6f), 88f, 5, 7, 9, V(0.22f, 0.073f, 0.108f), brick, true, 0.45f);
            BlockStack(mb, V(19.5f, G(19.5f, 10.8f), 10.8f), 2f, 3, 6, 5, V(0.4f, 0.19f, 0.2f), block); BlockStack(mb, V(21.2f, G(21.2f, 10.6f), 10.6f), -5f, 3, 4, 5, V(0.4f, 0.19f, 0.2f), block, true, 0.4f);
            for (int i = 0; i < 9; i++) { var p = V(20.2f + R(-0.6f, 0.6f), 0, 9.0f + R(-0.5f, 0.5f)); BoxQ(mb, V(p.x, G(p.x, p.z) + 0.035f, p.z), V(0.215f, 0.066f, 0.103f), Quaternion.Euler(0, R(0, 360), 0), brick); }
            K.Put("Bricks and blocks", mb, V(20f, 0.5f, 9f), g, MapKit.Col.Mesh, 0.7f);
            var rb = new MB(K);
            Bundle(rb, V(19.0f, G(19f, 15.5f), 15.5f), 2f, 6f, 44, 0.0085f); Bundle(rb, V(19.9f, G(19.9f, 15.6f), 15.6f), -1f, 6f, 36, 0.011f); Bundle(rb, V(20.9f, G(20.9f, 15.4f), 15.4f), 3f, 5.5f, 22, 0.014f);
            K.Put("Rebar bundles", rb, V(19.9f, 0.1f, 15.5f), g, MapKit.Col.Mesh, 0.3f);
            var pi = new MB(K);
            Bundle(pi, V(19.4f, G(19.4f, 21.6f), 21.6f), 0f, 5.2f, 15, 0.055f, K.Plain("cs_pvc", new Color(0.72f, 0.36f, 0.16f), 0.45f)); Bundle(pi, V(21.0f, G(21f, 21.4f), 21.4f), 1f, 5.8f, 20, 0.024f, galv);
            K.Put("Pipes", pi, V(20.2f, 0.2f, 21.5f), g, MapKit.Col.Mesh, 0.5f);
            // plasterboard and insulation under a blue sheet, behind the frame
            var tp = new MB(K);
            const float tx0 = 6.5f, tx1 = 9.6f, tz0 = 28.4f, tz1 = 29.9f; Pallet(tp, V(7.3f, G(7.3f, 29.1f), 29.1f), 0f); Pallet(tp, V(8.8f, G(8.8f, 29.1f), 29.1f), 0f); tp.Box(V(tx0 + 0.2f, 0.15f, tz0 + 0.15f), V(tx1 - 0.2f, 0.95f, tz1 - 0.15f), plasterb);
            const int nx = 16, nz = 10;
            Vector3 T(int i, int k)
            {
                float u = Mathf.Lerp(-0.22f, 1.22f, i / (float)nx), v = Mathf.Lerp(-0.4f, 1.4f, k / (float)nz), x = Mathf.Lerp(tx0, tx1, u), z = Mathf.Lerp(tz0, tz1, v);
                float o = Mathf.Max(Mathf.Max(tx0 + 0.15f - x, x - tx1 + 0.15f), Mathf.Max(tz0 + 0.1f - z, z - tz1 + 0.1f)); float y = o <= 0 ? 0.98f + 0.03f * N(x * 3f, z * 3f, 81) : Mathf.Lerp(0.97f, 0.04f, Mathf.Clamp01(o * 2.6f)) + 0.05f * N(x * 4f, z * 4f, 82);
                float pull = Mathf.Clamp01(o * 2.6f); x = Mathf.Lerp(x, Mathf.Clamp(x, tx0 - 0.12f, tx1 + 0.12f), pull * 0.8f) + 0.05f * (N(x * 2.7f, z * 2.7f, 83) - 0.5f); z = Mathf.Lerp(z, Mathf.Clamp(z, tz0 - 0.12f, tz1 + 0.12f), pull * 0.8f);
                return V(x, Mathf.Max(y, G(x, z) + 0.015f), z);
            }
            for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) { Vector3 a = T(i, k), b = T(i, k + 1), c = T(i + 1, k + 1), d = T(i + 1, k); tp.Tri(blueTarp, a, b, c, V2(0, 0), V2(0, 1), V2(1, 1)); tp.Tri(blueTarp, a, c, d, V2(0, 0), V2(1, 1), V2(1, 0)); }
            foreach (var (x, z) in new[] { (7f, 28.9f), (8.4f, 29.3f), (9.1f, 28.8f) }) BoxQ(tp, V(x, 1.05f, z), V(0.215f, 0.066f, 0.103f), Quaternion.Euler(0, R(0, 90), 0), brick);
            K.Put("Covered stack", tp, V(8f, 0.5f, 29.1f), g, MapKit.Col.Mesh, 0.7f);
            // scaffold boards and tubes stacked, a cable drum
            var sc = new MB(K);
            for (int i = 0; i < 24; i++) Beam(sc, boards, V(-3.4f + R(-0.1f, 0.1f), 0.14f + (i / 4) * 0.04f, 28.6f + (i % 4) * 0.235f), V(0.5f + R(-0.1f, 0.1f), 0.14f + (i / 4) * 0.04f, 28.6f + (i % 4) * 0.235f), 0.225f, 0.038f);
            foreach (var x in new[] { -2.8f, -0.2f }) Beam(sc, boards, V(x, 0.06f, 28.5f), V(x, 0.06f, 29.5f), 0.09f, 0.1f);
            Drum(sc, boards, V(2.2f, 0.62f, 29f), V(2.27f, 0.62f, 29f), 0.6f, 26, boards); Drum(sc, boards, V(2.85f, 0.62f, 29f), V(2.92f, 0.62f, 29f), 0.6f, 26, boards); Drum(sc, black, V(2.27f, 0.62f, 29f), V(2.85f, 0.62f, 29f), 0.42f, 24, black);
            K.Put("Scaffold boards", sc, V(-1f, 0.4f, 29f), g, MapKit.Col.Mesh, 0.7f);
            K.Model("industrial_storage_cart", V(12.8f, 0, 28.3f), 100f, 1.0f, g, MapKit.Col.Box);
        }

        // ------------------------------------------------------------------ what lies about in the frame
        static void InsideFrame()
        {
            var g = Group("Inside");
            var mb = new MB(K);
            // ground floor: a block wall going up (stepped where it was left), its mortar board, blocks to hand
            for (int r = 0; r < 11; r++) for (int i = 0; i < 11; i++)
            {
                if (r > 5 && i > 13 - r) continue; if (i > 3 && i < 6 && r < 10) continue;
                float x = 6.2f + i * 0.45f + (r % 2) * 0.225f; if (x > 10.7f) continue;
                mb.Box(V(x + 0.005f, F0 + r * 0.225f + 0.008f, 20.93f), V(Mathf.Min(x + 0.445f, 10.8f), F0 + (r + 1) * 0.225f, 21.07f), block);
            }
            mb.Box(V(7.9f, F0 + 2.27f, 20.92f), V(9.1f, F0 + 2.41f, 21.08f), conc);
            BlockStack(mb, V(8.2f, F0, 19.2f), 6f, 3, 3, 5, V(0.4f, 0.19f, 0.2f), block, true, 0.3f);
            // first floor: plasterboard sheets, bags, a stud partition half up
            for (int i = 0; i < 12; i++) { int o = mb.V.Count; mb.Box(V(-0.6f, 0.09f + i * 0.0135f, -1.2f), V(0.6f, 0.09f + i * 0.0135f + 0.0125f, 1.2f), plasterb); Place(mb, o, V(-2.4f, F1, 14.4f), Quaternion.Euler(0, 3f + R(-1, 1), 0)); }
            foreach (var z in new[] { 13.6f, 15.2f }) Beam(mb, boards, V(-3.05f, F1 + 0.045f, z), V(-1.75f, F1 + 0.045f, z), 0.09f, 0.09f);
            Beam(mb, boards, V(1.4f, F1 + 0.02f, 16f), V(5.8f, F1 + 0.02f, 16f), 0.09f, 0.04f); Beam(mb, boards, V(1.4f, F2 - TH - 0.02f, 16f), V(5.8f, F2 - TH - 0.02f, 16f), 0.09f, 0.04f);
            for (float x = 1.45f; x < 5.8f; x += 0.6f) Beam(mb, boards, V(x, F1 + 0.04f, 16f), V(x, F2 - TH - 0.04f, 16f), 0.045f, 0.09f); mb.Box(V(1.42f, F1 + 0.02f, 15.94f), V(2.64f, F1 + 2.42f, 15.953f), plasterb);
            foreach (var (x, z, y) in new[] { (12f, 24f, F0), (12.5f, 23.7f, F0), (-1.2f, 9.2f, F2) }) { int o = mb.V.Count; Lump(mb, cementBag, V(0, 0.057f, 0), V(0.18f, 0.057f, 0.235f)); Place(mb, o, V(x, y, z), Quaternion.Euler(0, R(0, 180), 0)); }
            for (int i = 0; i < 26; i++) { int f = i % 3; float x = f == 2 ? R(-3.5f, 5.5f) : R(-3.5f, 15.5f), z = R(6.5f, 21f), y = f == 0 ? F0 : f == 1 ? F1 : F2; BoxQ(mb, V(x, y + 0.03f, z), i % 4 == 0 ? V(0.09f, 0.045f, R(0.2f, 0.9f)) : V(R(0.05f, 0.15f), 0.05f, R(0.05f, 0.2f)), Quaternion.Euler(0, R(0, 360), 0), i % 4 == 0 ? boards : block); }
            K.Put("Inside things", mb, V(6f, 3f, 16f), g, MapKit.Col.Mesh, 0.7f);
            var tr = new MB(K); Trestle(tr, V(12.6f, F0, 12.2f), 0f); Trestle(tr, V(12.6f, F0, 13.8f), 0f); for (int i = 0; i < 3; i++) Beam(tr, boards, V(12.35f + i * 0.24f, F0 + 0.81f, 11.8f), V(12.35f + i * 0.24f, F0 + 0.81f, 14.3f), 0.225f, 0.038f); K.Put("Work bench", tr, V(12.6f, 0.6f, 13f), g, MapKit.Col.Mesh, 0.7f);
            K.Model("plastic_crate_02", V(12.4f, F0 + 0.83f, 12.5f), 10f, 0.3f, g, MapKit.Col.Box); K.Model("Shelf_01", V(15.4f, F0, 23.6f), -90f, 1.8f, g, MapKit.Col.Box); K.Model("cardboard_box_01", V(4.7f, F1, 20.3f), 25f, 0.45f, g, MapKit.Col.Box); K.Model("cardboard_box_01", V(5.2f, F1, 19.8f), -20f, 0.4f, g, MapKit.Col.Box);
            K.Model("plastic_broom", V(-3.72f, F0, 21.4f), 90f, 1.3f, g, MapKit.Col.Box); K.Model("metal_trash_can", V(4.6f, F0, 21.9f), 0f, 0.8f, g, MapKit.Col.Box, keep: "metal_trash_can_rust");
            // festoon lights strung under the soffits (their glow baked: it is dim in the middle even by day)
            var fs = new MB(K); var bl = new MB(K);
            foreach (var (y, z) in new[] { (F1 - TH, 13.5f), (F1 - TH, 19f), (F2 - TH, 18.5f) })
                for (int s = 0; s < 4; s++)
                {
                    float xa = -4f + s * 5f, xb = xa + 5f; if (y > 4f && s > 1) break;
                    var pts = new List<Vector3>(); for (int i = 0; i <= 10; i++) { float t = i / 10f; pts.Add(V(Mathf.Lerp(xa, xb, t), y - 0.06f - 0.28f * Mathf.Sin(t * Mathf.PI), z)); }
                    fs.Tube(yellow, pts, 0.008f, 5); foreach (var i in new[] { 2, 5, 8 }) { var p = pts[i]; fs.Cyl(black, p - V(0, 0.06f, 0), 0.018f, 0.06f, 8, true); bl.Cyl(warm, p - V(0, 0.13f, 0), 0.028f, 0.07f, 10, true, true); K.Lamp("Festoon", LightType.Point, p - V(0, 0.2f, 0), Quaternion.identity, new Color(1f, 0.74f, 0.42f), 0.85f, 5.5f, 60f, false, realtime: false, parent: g, bounce: 1.3f); bl.Halo(K.Air("festoon", new Color(1f, 0.74f, 0.42f) * 0.20f), p - V(0, 0.10f, 0), 0.45f); }
                }
            K.Put("Festoon cable", fs, V(5f, 3f, 16f), g, MapKit.Col.None, 0.1f, shadows: false); K.Put("Festoon bulbs", bl, V(5f, 3f, 16f), g, MapKit.Col.None, 0.1f, shadows: false, baked: false);
        }

        // ------------------------------------------------------------------ the hoarding round the site, the gate
        static void Hoarding()
        {
            var g = Group("Hoarding");
            const float h = 2.44f, gx = 3.3f;
            void Run(Vector3 a, Vector3 b, Vector3 inn)
            {
                var mb = new MB(K); float len = (b - a).magnitude; var d = (b - a) / len; bool alongX = Mathf.Abs(d.x) > 0.5f;
                Vector3 mn = Vector3.Min(a, b), mx = Vector3.Max(a, b); var t = V(Mathf.Abs(inn.x), 0, Mathf.Abs(inn.z)) * 0.012f;
                if (alongX) mb.Box(mn - t + V(0, -0.1f, 0), mx + t + V(0, h, 0), ply, ply, ply, null, inn.z > 0 ? ply : navy, inn.z > 0 ? navy : ply);
                else mb.Box(mn - t + V(0, -0.1f, 0), mx + t + V(0, h, 0), inn.x > 0 ? ply : navy, inn.x > 0 ? navy : ply, ply, null, ply, ply);
                int n = Mathf.RoundToInt(len / 2.44f);
                for (int i = 0; i <= n; i++) { var p = Vector3.Lerp(a, b, i / (float)n) + inn * 0.06f; Beam(mb, boards, p - V(0, 0.2f, 0), p + V(0, h + 0.03f, 0), 0.095f, 0.095f); if (i % 2 == 1) { var q = p + inn * 1.25f; q.y = Hgt(q.x, q.z); Beam(mb, boards, p + V(0, 1.75f, 0) + inn * 0.04f, q + V(0, 0.02f, 0), 0.045f, 0.095f); BoxQ(mb, q, V(0.4f, 0.12f, 0.12f), Quaternion.LookRotation(d), block); } }
                foreach (var y in new[] { 0.35f, 1.25f, 2.2f }) Beam(mb, boards, a + inn * 0.035f + V(0, y, 0), b + inn * 0.035f + V(0, y, 0), 0.045f, 0.095f);
                Beam(mb, navy, a + V(0, h + 0.03f, 0), b + V(0, h + 0.03f, 0), 0.12f, 0.06f);
                K.Put("Hoarding", mb, (a + b) / 2, g, MapKit.Col.Mesh, 0.5f);
            }
            Run(V(-EDX, 0, EZ0), V(-gx, 0, EZ0), Vector3.forward); Run(V(gx, 0, EZ0), V(EDX, 0, EZ0), Vector3.forward);
            Run(V(-EDX, 0, EZ1), V(EDX, 0, EZ1), Vector3.back); Run(V(-EDX, 0, EZ0), V(-EDX, 0, EZ1), Vector3.right); Run(V(EDX, 0, EZ0), V(EDX, 0, EZ1), Vector3.left);
            // the gate: two leaves of welded mesh, shut, chained; posts; the site's boards either side
            var ga = new MB(K);
            foreach (var x in new[] { -gx, gx }) { Beam(ga, yellow, V(x, -0.2f, EZ0), V(x, 2.7f, EZ0), 0.16f, 0.16f); ga.Box(V(x - 0.1f, 2.7f, EZ0 - 0.1f), V(x + 0.1f, 2.74f, EZ0 + 0.1f), steelDark); }
            foreach (var (a, b) in new[] { (-gx + 0.12f, -0.04f), (0.04f, gx - 0.12f) })
            {
                foreach (var y in new[] { 0.12f, 1.2f, 2.3f }) Pipe(ga, galv, V(a, y, EZ0), V(b, y, EZ0), 0.022f, 8); foreach (var x in new[] { a, b }) Pipe(ga, galv, V(x, 0.1f, EZ0), V(x, 2.32f, EZ0), 0.024f, 8);
                for (float x = a + 0.05f; x < b; x += 0.052f) ga.Tube(galv, new[] { V(x, 0.12f, EZ0 + 0.012f), V(x, 2.3f, EZ0 + 0.012f) }, 0.0022f, 3); for (float y = 0.3f; y < 2.3f; y += 0.2f) ga.Tube(galv, new[] { V(a, y, EZ0 + 0.012f), V(b, y, EZ0 + 0.012f) }, 0.0022f, 3);
            }
            var ch = new List<Vector3>(); for (int i = 0; i <= 14; i++) { float a = i * 2 * Mathf.PI / 14; ch.Add(V(Mathf.Cos(a) * 0.11f, 1.2f + Mathf.Sin(a) * 0.05f - 0.03f, EZ0 + Mathf.Sin(a) * 0.05f)); } ga.Tube(steelDark, ch, 0.011f, 5); ga.Box(V(-0.03f, 1.02f, EZ0 + 0.03f), V(0.03f, 1.1f, EZ0 + 0.06f), yellow);
            K.Put("Gate", ga, V(0, 1.2f, EZ0), g, MapKit.Col.None, 0.2f);
            var gb = new GameObject("Gate blocker"); gb.transform.SetParent(g, false); gb.transform.position = V(0, 1.15f, EZ0); var gc = gb.AddComponent<BoxCollider>(); gc.size = V(2 * gx, 2.7f, 0.06f);
            var bd = new MB(K);
            void Board(Material m, Vector3 c, Vector3 n, float w, float hh) { bd.Box(c - V(Mathf.Abs(n.z) * w / 2 + Mathf.Abs(n.x) * 0.02f, hh / 2, Mathf.Abs(n.x) * w / 2 + Mathf.Abs(n.z) * 0.02f), c + V(Mathf.Abs(n.z) * w / 2 + Mathf.Abs(n.x) * 0.02f, hh / 2, Mathf.Abs(n.x) * w / 2 + Mathf.Abs(n.z) * 0.02f), plastWhite); PanelN(bd, m, c + n * 0.022f, n, w, hh); }
            float zi = EZ0 + 0.15f;
            Board(safety, V(4.6f, 1.35f, zi), Vector3.forward, 1.35f, 2.02f); Board(days, V(-4.7f, 1.55f, zi), Vector3.forward, 1.8f, 1.2f); Board(flats, V(-8.6f, 1.6f, zi), Vector3.forward, 3.6f, 2.4f * 0.92f); Board(company, V(9.4f, 1.6f, zi), Vector3.forward, 5.2f, 1.3f);
            foreach (var (m, x, w, hh) in new[] { (flats, -8.6f, 4.2f, 2.3f), (company, 9f, 6f, 1.5f), (company, -17f, 6f, 1.5f), (safety, 4.7f, 1.35f, 2.0f) }) Board(m, V(x, 1.35f, EZ0 - 0.05f), Vector3.back, w, hh);
            K.Put("Boards", bd, V(0, 1.5f, EZ0), g, MapKit.Col.None, 0.7f);
            // nobody leaves (the ray layer: rounds and blood pass, as the windows' blockers)
            var ed = new GameObject("Edge").transform; ed.SetParent(g, false);
            Blocker("Edge wall", V(-EDX - 1f, -4, EZ0 - 1f), V(-EDX, 40, EZ1 + 1f), ed); Blocker("Edge wall", V(EDX, -4, EZ0 - 1f), V(EDX + 1f, 40, EZ1 + 1f), ed); Blocker("Edge wall", V(-EDX, -4, EZ0 - 1f), V(EDX, 40, EZ0), ed); Blocker("Edge wall", V(-EDX, -4, EZ1), V(EDX, 40, EZ1 + 1f), ed);
        }

        // ------------------------------------------------------------------ the street outside, trees
        static void Street()
        {
            var g = Group("Street");
            void Flat(string n, float x0, float z0, float x1, float z1, float y, Material m, float lm = 0.25f)
            {
                var mb = new MB(K); mb.Box(V(x0, y - 0.25f, z0), V(x1, y, z1), m, m, m, null, m, m); K.Put(n, mb, V((x0 + x1) / 2, y, (z0 + z1) / 2), g, MapKit.Col.Box, lm, shadows: false);
            }
            float s0 = EZ0 - 0.2f;
            Flat("Pavement N", -90, s0 - 3f, 90, s0, 0.02f, kerb); Flat("Road", -90, s0 - 11f, 90, s0 - 3f, -0.11f, asphalt); Flat("Pavement S", -90, s0 - 14f, 90, s0 - 11f, 0.02f, kerb);
            Flat("Land", -120, -110, 120, s0 - 14f, 0f, kerb, 0.05f); Flat("Land W", -120, s0, -EDX - 0.2f, 130, 0f, kerb, 0.05f); Flat("Land E", EDX + 0.2f, s0, 120, 130, 0f, kerb, 0.05f); Flat("Land N", -EDX - 0.2f, EZ1 + 0.2f, EDX + 0.2f, 130, 0f, kerb, 0.05f);
            var ln = new MB(K); for (float x = -80; x < 80; x += 5f) Strip(ln, lineWhite, V(x, -0.105f, s0 - 7f), V(x + 2.6f, -0.105f, s0 - 7f), 0.12f, 1f);
            foreach (var z in new[] { s0 - 3.5f, s0 - 10.5f }) Strip(ln, K.Painted(K.Plain("cs_lineyellow", new Color(0.78f, 0.6f, 0.12f), 0.3f)), V(-88, -0.105f, z), V(88, -0.105f, z), 0.1f, 1f);
            K.Put("Road lines", ln, V(0, -0.1f, s0 - 7f), g, MapKit.Col.None, 0.1f, shadows: false);
            K.Model("covered_car", V(-9f, -0.11f, s0 - 9.4f), 90f, 1.45f, g, MapKit.Col.None); K.Model("covered_car", V(15f, -0.11f, s0 - 9.4f), 270f, 1.45f, g, MapKit.Col.None);
            foreach (var x in new[] { -27f, -1f, 25f }) K.Model("street_lamp_02", V(x, 0.02f, s0 - 11.8f), 0f, 6.5f, g, MapKit.Col.None, 0.3f);
            K.Model("fire_hydrant", V(7.2f, 0.02f, s0 - 2.4f), 0f, 0.75f, g, MapKit.Col.None, keep: "fire_hydrant");
            int t = 0;
            foreach (var (x, z, h) in new[] { (-19f, s0 - 12.4f, 8.5f), (-6.5f, s0 - 12.5f, 9.6f), (5.5f, s0 - 12.4f, 8.8f), (18f, s0 - 12.5f, 10f), (31f, s0 - 12.4f, 9f), (-33f, s0 - 12.4f, 9.4f), (-26.5f, 38.5f, 10.5f), (-3f, 39.5f, 11.5f), (9.5f, 39f, 9.5f), (27f, 22f, 10.5f) }) Tree(g, $"Tree {t++}", V(x, 0, z), h);
        }

        // a broad-leaved tree: a trunk, a few limbs, a crown of leaf cards whose normals point out of the crown (soft shading)
        static void Tree(Transform parent, string name, Vector3 at, float h)
        {
            var tr = new MB(K); float r = h * 0.02f; var top = at + V(R(-0.2f, 0.2f), h * 0.42f, R(-0.2f, 0.2f));
            tr.Tube(bark, new[] { at - V(0, 0.2f, 0), at + V(0.05f, h * 0.2f, 0), top }, r, 9);
            var c = at + V(0, h * 0.68f, 0); var rr = V(h * 0.27f, h * 0.33f, h * 0.27f);
            var blobs = new List<(Vector3 c, float r)>();
            for (int i = 0; i < 9; i++) { float a = i * 2.4f, y = Mathf.Lerp(-0.6f, 0.75f, i / 8f); float w = Mathf.Sqrt(1f - y * y) * 0.62f; var b = c + V(Mathf.Cos(a) * rr.x * w, y * rr.y, Mathf.Sin(a) * rr.z * w); blobs.Add((b, h * R(0.12f, 0.165f))); if (i < 7) tr.Tube(bark, new[] { Vector3.Lerp(at + V(0, h * 0.24f, 0), top, i / 7f), Vector3.Lerp(top, b, 0.5f) + V(0, 0.1f, 0), b }, r * 0.42f, 6); }
            K.Put(name + " trunk", tr, at + V(0, h * 0.3f, 0), parent, MapKit.Col.None, 0.1f);
            var mb = new MB(K);
            foreach (var (bc, br) in blobs)
                for (int i = 0; i < 26; i++)
                {
                    var d = UnitDir(); var p = bc + d * br * R(0.55f, 1.05f); var n = (d + (p - c).normalized * 0.9f + Vector3.up * 0.35f).normalized;
                    var face = (d + UnitDir() * 0.8f).normalized; var u = Vector3.Cross(face, Mathf.Abs(face.y) > 0.8f ? Vector3.right : Vector3.up).normalized; var v = Vector3.Cross(u, face); float s = R(0.55f, 0.85f) * (h / 9f), ang = R(0, 6.28f);
                    (u, v) = (u * Mathf.Cos(ang) + v * Mathf.Sin(ang), v * Mathf.Cos(ang) - u * Mathf.Sin(ang)); u *= s; v *= s;
                    int o = mb.V.Count;
                    mb.Picture(leaves, p - u - v, p - u + v, p + u + v, p + u - v); mb.Picture(leaves, p + u - v, p + u + v, p - u + v, p - u - v);
                    for (int k = o; k < mb.V.Count; k++) mb.N[k] = Vector3.Slerp(n, (mb.V[k] - bc).normalized, 0.35f);
                }
            K.Put(name + " crown", mb, c, parent, MapKit.Col.None, 0.1f, baked: false);
        }
        static Vector3 UnitDir() { float z = R(-1, 1), a = R(0, 6.2832f), s = Mathf.Sqrt(1 - z * z); return V(s * Mathf.Cos(a), z, s * Mathf.Sin(a)); }

        // ------------------------------------------------------------------ the buildings round it
        static void Neighbours()
        {
            var g = Group("Neighbours");
            void House(float x0, float z0, float x1, float z1, float h, Material front, Material roof, float lm = 0.12f, bool blankW = false, bool blankE = false, Material blank = null)
            {
                var mb = new MB(K); const float t = 12f; blank ??= brick;
                void Side(Vector3 a, Vector3 b, Vector3 n, bool bl)
                {
                    float len = (b - a).magnitude, bt = K.TileOf(blank); var m = bl ? blank : front;
                    // whole bays of 3 m and floors of 3 m, counted from the ground
                    float u = bl ? len / bt : Mathf.Max(1, Mathf.Round(len / 3f)) * 0.25f, v = bl ? h / bt : h / t;
                    Face(mb, m, n, a, a + V(0, h, 0), b + V(0, h, 0), b, V2(0, 0), V2(0, v), V2(u, v), V2(u, 0));
                }
                Side(V(x1, 0, z1), V(x0, 0, z1), Vector3.forward, false); Side(V(x0, 0, z0), V(x1, 0, z0), Vector3.back, false); Side(V(x0, 0, z1), V(x0, 0, z0), Vector3.left, blankW); Side(V(x1, 0, z0), V(x1, 0, z1), Vector3.right, blankE);
                mb.Box(V(x0 - 0.12f, h, z0 - 0.12f), V(x1 + 0.12f, h + 0.5f, z1 + 0.12f), conc); mb.Box(V(x0 + 0.2f, h + 0.3f, z0 + 0.2f), V(x1 - 0.2f, h + 0.51f, z1 - 0.2f), null, null, roof, null, null, null);
                for (int i = 0; i < 3; i++) { var c = V(R(x0 + 1.5f, x1 - 1.5f), h + 0.5f, R(z0 + 1.5f, z1 - 1.5f)); if (R() < 0.6f) mb.Box(c - V(0.5f, 0, 0.35f), c + V(0.5f, R(0.9f, 1.7f), 0.35f), brick); else mb.Box(c - V(1f, 0, 0.8f), c + V(1f, 1.2f, 0.8f), galv); }
                K.Put("House", mb, V((x0 + x1) / 2, h / 2, (z0 + z1) / 2), g, MapKit.Col.None, lm);
            }
            // across the street
            float zs = EZ0 - 14.3f;
            House(-52, zs - 11, -31, zs, 12f, facYellow, roofFelt); House(-31, zs - 11, -13, zs, 12f, facBrick, roofFelt); House(-13, zs - 11, 5, zs, 9f, facYellow, roofFelt); House(5, zs - 11, 26, zs, 12f, facBrick, roofFelt); House(26, zs - 12, 50, zs, 15f, facOffice, roofFelt);
            // either side: blank party walls where something was pulled down, low on the sun's side
            House(-41, -12, -24.2f, 6, 9f, facBrick, roofFelt, blankE: true); House(-41, 6, -24.2f, 21, 6f, facYellow, roofFelt, blankE: true); House(-42, 21, -25.2f, 38, 9f, facBrick, roofFelt, blankE: true);
            House(24.4f, -12, 42, 9, 15f, facYellow, roofFelt, blankW: true); House(29f, 9, 47, 30, 18f, facOffice, roofFelt); House(24.4f, 30, 44, 44, 12f, facBrick, roofFelt, blankW: true);
            // behind, and the town beyond
            House(-24, 44, 2, 58, 15f, facFlats, roofFelt); House(2, 46, 24, 60, 21f, facFlats, roofFelt);
            House(-74, 10, -50, 34, 24f, facOffice, roofFelt, 0.04f); House(-66, 52, -40, 76, 33f, facFlats, roofFelt, 0.04f); House(-30, 88, -8, 108, 48f, facOffice, roofFelt, 0.03f); House(16, 80, 40, 100, 39f, facFlats, roofFelt, 0.03f); House(56, 52, 82, 76, 45f, facOffice, roofFelt, 0.03f);
            House(58, -20, 80, 12, 27f, facFlats, roofFelt, 0.04f); House(-88, -46, -62, -24, 21f, facFlats, roofFelt, 0.04f); House(-20, -76, 8, -54, 30f, facOffice, roofFelt, 0.04f); House(40, -80, 68, -56, 39f, facFlats, roofFelt, 0.03f);
        }

        // ------------------------------------------------------------------ light
        static void Lights()
        {
            var l = Group("Lights");
            var sun = K.Lamp("Sun", LightType.Directional, V(0, 40, 0), Quaternion.LookRotation(-ToSun), new Color(1f, 0.915f, 0.77f), 0.90f, 0f, 0f, true, parent: l, bounce: 1.15f);
            sun.shadowBias = 0.045f; sun.shadowNormalBias = 0.35f; sun.shadowStrength = 0.96f;
            Pixel(sun);
            Probe(l, "Probe site", V(-1f, 5.5f, -2f), V(500, 160, 500), 256, 0);
            Probe(l, "Probe ground floor", V(6f, 1.75f, 15f), V(21f, 3.2f, 21f), 128, 2);
            Probe(l, "Probe first floor", V(4f, F1 + 1.6f, 15f), V(21f, 3.2f, 21f), 128, 2);
            Probe(l, "Probe shaft", V(2.5f, 1.6f, 24.3f), V(2.2f, 10.4f, 2.6f), 64, 4);
            Probe(l, "Probe office", V(17f, 1.7f, -9.4f), V(6f, 2.6f, 2.5f), 128, 3);
        }

        // (not for the bake: also what the game side sets for this map: keep them the same)
        static void Atmosphere(Material sky, bool forBake)
        {
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = forBake ? AmbientMode.Skybox : AmbientMode.Flat;
            RenderSettings.ambientIntensity = 1f;
            if (!forBake) RenderSettings.ambientLight = FlatAmbient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = HazeK;
            RenderSettings.fogColor = Haze;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            var sun = K.Root.Find("Lights/Sun");
            if (sun != null) RenderSettings.sun = sun.GetComponent<Light>();
            if (forBake) DynamicGI.UpdateEnvironment();
        }
    }
}
