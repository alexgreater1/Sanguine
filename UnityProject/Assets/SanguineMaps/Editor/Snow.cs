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
    /// (178, 179) "Slay Bells": Hollowpine, a small ski town at the foot of a mountain, early on Christmas morning: blue shade over the town, the first gold on the summit, a little snow
    /// falling. One street of shops up to a square with a big tree; over it the piste, 44 m up to a log lodge on the top. (178 had the lodge at the square, at night: dist/handoff/old-snow-178.)
    /// Metres, y up, +z up the street towards the mountain:
    ///   lane         z -31..-23, x -33..33: two cottages to walk into, two shut ones, a chapel (SnowTown2.cs); the groomer's way crosses it;
    ///   street       x -5..5, z -22..3 (packed snow, y 0); shops to walk into (floor y 0.15): toys x -16..-6 z -20..-11, bakery x -16..-6 z -9..1, ski hire x 6..16 z -20..-11, tavern x 6..16 z -9..1;
    ///   square       x -14..14, z 3..17, the tree at (0, 10), four market stalls; the groomer's way goes round the tree and back down the street;
    ///   run-out      z 17..40 between the town hall (x -21.6..-9.6) and the general store (x 9.6..21.6), z 21.4..32.4;
    ///   mountain     the piste z 30..113.5, y 0..44 (ProfY; about 13 m to each side), the sled run west of it down to the pond, woods and rocks beside (SnowMountain.cs); the lift x 28 up to z 119;
    ///   lodge        built as if it stood at the square (x -16..16, z 20..38.3, floor y 0.6), then put 104 m on and 44 m up (`place`): the hall x -8.9..8.9 (6.8 m high), dining and kitchen west, boot room and games room east; upstairs (y 4.1) a gallery round the hall,
    ///                two bedrooms west, a library and the wrapping room east; a porch along its front;
    ///   west         the pond (its middle (-25, 11.5), 7.5 x 6.5 m), woods with a cabin (x -30..-24, z -15..-9.4) and a lot of Christmas trees for sale;
    ///   east         the work yard (x 17..33, z -20..-2: the chipper, the snow blower, logs) and the foot of the lift (x 26.2 / 29.8).
    /// Files: Snow.cs (run, helpers, ground, materials, light), SnowTown.cs (street, shops, square), SnowTown2.cs (lane, town hall, store), SnowLodge.cs, SnowHall.cs (what fills its hall),
    /// SnowMountain.cs (the mountain, the summit, the sled run, far mountains, the sky, pines), SnowWild.cs (pond, lift, yard, woods, what the hazards need), ControlsSnow.cs.
    /// bench: -executeMethod SanguineMaps.Snow.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle; BENCH_ONLY=a,b: those pictures).
    /// </summary>
    public static partial class Snow
    {
        static MapKit K; static System.Random rng;
        internal const float FT = 0.15f, FL = 0.6f, UP = 3.5f, FU = FL + UP;                  // floors: the shops', the lodge's, upstairs over the lodge's; upstairs in the world
        const float HX = 8.9f, HT = 6.8f, HR = 3.1f, HU = 2.9f, LX = 15.7f, LZ0 = 20.3f, LZ1 = 38f; // the lodge: half the hall, heights, inner walls
        static readonly float LightCurve = MapKit.Env("BENCH_CURVE", 0.95f), LightScale = MapKit.Env("BENCH_SCALE", 1.0f);
        internal const float WX0 = -33f, WX1 = 37f, WZ0 = -44f, WZ1 = 146f;                 // how far one can go
        static readonly Color Haze = new(0.29f, 0.44f, 0.84f), FlatAmbient = new(0.25f, 0.36f, 0.66f), SunCol = new(1f, 0.55f, 0.17f);      // (180) a blue twilight, the low sun golden
        static readonly Color Warm = new(1f, 0.77f, 0.49f), Fire = new(1f, 0.50f, 0.18f), Soft = new(1f, 0.87f, 0.69f), Cool = new(0.78f, 0.88f, 1f);
        // (180) low over the end of the street, a little to its east: it shines up the street, over the square and onto the mountain, past real houses and trees (no hidden ridge any more)
        internal static readonly Vector3 ToSun = SunWay(); const float FogK = 0.0040f, SunK = 2.0f; static bool live;
        static Vector3 SunWay() { var t = Environment.GetEnvironmentVariable("BENCH_SUN"); if (string.IsNullOrEmpty(t)) return new Vector3(0.215f, 0.215f, -0.955f).normalized; var p = t.Split(' ').Select(q => float.Parse(q, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new Vector3(p[0], p[1], p[2]).normalized; }

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots =
        {
            new(-2.2f, 0.02f, -7.2f), new(6.9f, 0.02f, 6.6f), new(-8.4f, FT, -3.0f), new(10.4f, FT, -3.4f), new(10.6f, FT, -14.0f), new(-8.9f, FT, -16.4f),
            new(-2.6f, TOP + FL, 31.2f + TZ), new(12.2f, TOP + FL, 32.4f + TZ), new(-11.0f, TOP + FL, 35.8f + TZ), new(-24.4f, -0.12f, 12.6f), new(24.6f, 0.02f, 0.4f), new(29.25f, FT + 0.18f, -41.28f),
            new(-15.0f, FT, 28.4f), new(14.6f, FT, 27.4f), new(-13.75f, FT, -35.85f), new(3.6f, TOP + 0.03f, 116.6f), new(-17.6f, TOP + 0.03f, 116.2f),
        };

        static Material snowG, snowM, snowDirty, log, logDark, timber, floorB, floorDark, boards, boardRed, boardBlue, boardGreen, boardCream, boardWhite, stone, plaster, plasterWarm, ice, water, knit, plaid, rug, rugG, carpetR, linen, oak, oakDark, brick, tileW, tileF, concrete, asphaltG,
            iron, steel, steelDark, chrome, brass, copper, rubber, black, white, cream, redP, greenP, yellowP, blueP, orangeP, leather, leatherG, wax, glass, glassFix, frost, fir, firDark, bark, needles, leafG, wreathBow, gold, silver, baubleR, baubleG, baubleB, candleM, flameM, emberM, ashM, winWarm, winWarm2, winCold, lanternG, bulbM,
            fairy, flameS, air, airWarm, farM, farSnow, breadM, crust, icing, choc, gingerM, pumpkinM, ham, wine, beer, ropeM, hayM, paper, books, skinP, tagM, soot, hatRed, hatWhite, wash, snowDecal, treadM;
        static readonly Material[] wrap = new Material[4], ribbons = new Material[4], bauble = new Material[5];
        static readonly Dictionary<string, Material> signs = new();
        static Material Sg(string png, float glow = 0f, float cut = 0f, float smooth = 0.4f, int size = 1024) { var key = $"sn_{png}_{glow:0.00}"; if (!signs.TryGetValue(key, out var m)) signs[key] = m = K.Sign(key, png + ".png", glow, cutout: cut, smooth: smooth, size: size); return m; }

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();
        static float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        static readonly Vector3 Up = Vector3.up, Fwd = Vector3.forward, Bk = Vector3.back, Rt = Vector3.right, Lt = Vector3.left;
        static Quaternion Yaw(float d) => Quaternion.Euler(0, d, 0);
        static Transform gT, gL, gU, gO, cur; static readonly List<(string name, Bounds b)> cells = new();
        // (179) where each house (its group) goes once all is built: drawn at the origin, facing +x or as the lodge once stood, then moved and turned
        static readonly Dictionary<Transform, (Vector3 at, float yaw)> place = new(); static readonly HashSet<Transform> rooms = new();
        static Transform House0(string n, Vector3 at, float yaw = 0f, bool room = true) { var g = Group(n, K.Root); place[g] = (at, yaw); if (room) rooms.Add(g); return g; }
        static (Vector3 at, float yaw) Pl { get { for (var t = cur; t != null; t = t.parent) if (place.TryGetValue(t, out var p)) return p; return (Vector3.zero, 0f); } }
        static Vector3 W0(Vector3 p) { var (a, y) = Pl; return Yaw(y) * p + a; }
        static Vector3 D0(Vector3 d) => Yaw(Pl.yaw) * d;
        static Bounds WB(Bounds b) { var e = D0(b.extents); return new Bounds(W0(b.center), V(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z)) * 2f); }
        // what isn't baked, in the open: k was how bright it had to look at night
        static Color Ao(float k) => AmbOut * (0.86f + 0.14f * k);
        static Transform Group(string n, Transform parent = null) { var g = new GameObject(n).transform; g.SetParent(parent != null ? parent : cur != null ? cur : K.Root, false); return g; }

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT"); bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Snow", "Morgue", "Slaughterhouse", "GasStation") { SoftBakes = true }; Factory.K = K; rng = new System.Random(1224);
                signs.Clear(); cells.Clear(); pics.Clear(); foreach (var fl in Fl) fl.Clear(); groom = null; ici = null; _gl = _soot = _sh1 = _sh2 = null; skinP = hayM = null; lacquer = rockM = null; slippery = null; liftUp = null; LogW.Low = null; Controls.Look(Ao(1.8f)); blockers = leaves = icicles = hats = gifts = 0; cur = null; bulbs.Clear(); tied.Clear(); inTo = null; MB.Turned = TurnBulbs;
                MapTexSnow.Make(K);
                K.Root = new GameObject("Snow").transform; place.Clear(); rooms.Clear(); looseWire.Clear(); wireEnds.Clear(); lodCasters.Clear(); pineTiles.Clear(); profY = null; runP = null; gT = House0("Town houses", V(0, FT, 0)); gL = House0("Lodge ground", V(0, TOP + FL, TZ)); gU = House0("Lodge upstairs", V(0, TOP + FU, TZ)); gC = House0("Cabin inside", V(0, FC, 0)); gO = House0("Lodge outside", V(0, TOP, TZ), 0f, false); Town2Places();
                Materials();
                panes = new MB(K); mullions = new MB(K); fixedPanes = new MB(K);
                Openings();
                var tm = new System.Text.StringBuilder(); double t0 = sw.Elapsed.TotalSeconds; void Did(string n) { double t1 = sw.Elapsed.TotalSeconds; tm.Append($" {n} {t1 - t0:0.0}"); t0 = t1; } Did("start"); Floor(0); Shops(); Did("shops"); Floor(1); LodgeGround(); Did("lodge"); Floor(2); LodgeUp(); Did("upstairs");
                cur = gO; LodgeOutside(); cur = K.Root; Did("outside"); Town2(); Did("town 2"); cur = K.Root; Street(); Did("street"); Square(); Did("square"); Pond(); Did("pond"); Hill(); Did("lift"); Summit(); Did("summit"); Yard(); Did("yard"); Woods(); Did("woods"); cur = K.Root; Ground(); Did("ground"); Horizon(); Glass(); Edges(); Lights(); Did("rest");
                Fairies();
                foreach (var (t, p) in place) t.SetPositionAndRotation(p.at, Yaw(p.yaw));
                NailWires();                                         // (everything is where it belongs now)
                var sky = K.SkyDayMat(DawnSky(), ToSun); sky.SetColor("_SunCol", new Color(1f, 0.74f, 0.40f)); sky.SetFloat("_Sun", 2.6f); sky.SetColor("_Ground", Haze); sky.SetColor("_GroundSun", new Color(0.96f, 0.64f, 0.38f, 1f));
                Atmosphere(sky, true); Dome(sky, 800f); Snowfall();
                Did("sky"); MapBake.LightProbeGrid(K, ProbeBoxes(), new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f))); Did("probes"); Debug.Log("MAP: seconds:" + tm);
                WriteDeep(); CheckPictures(); BakeCasters(); SunOnThings(); foreach (var c in lodCasters) c.SetActive(false); OutsideCells();
                MapCells.Make(K, cells, n => n.ToLower().Contains("glass") || n.StartsWith("Door leaf") || n.StartsWith("Ice plate") || n.StartsWith("Groomer") || n.StartsWith("Chair") || n.StartsWith("Lift wheel") || n.StartsWith("Present") || n.StartsWith("Santa hat") || n.StartsWith("Icicle") || n.StartsWith("Far ") || n.StartsWith("Pines") || n.StartsWith("Snowball") || n.StartsWith("Sled ") || n.StartsWith("Avalanche") || n.StartsWith("Bake only"));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Snow.unity");
                Debug.Log($"MAP: ski town laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    foreach (var c in lodCasters) c.SetActive(true); MapBake.Bake(K, 13f, 2048, 512, 4); foreach (var c in lodCasters) if (c != null) UnityEngine.Object.DestroyImmediate(c);
                    var probes = MapBake.SaveLightProbes(K, new Bounds(V(0, TOP + 4f, 9f + TZ), V(32.5f, 9f, 59f)), 0.7f, 0.3f, new Color(0.006f, 0.006f, 0.007f), LightCurve, LightScale, openLeast: 0.5f);
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);
                    MapBake.Convert(K, 1f, LightCurve, LightScale); Did("convert");
                    MapBake.Probes(K, 0.5f);
                    foreach (var r in K.Root.GetComponentsInChildren<MeshRenderer>()) if (r.name.StartsWith("Ground ") || r.name.StartsWith("Slope ")) r.shadowCastingMode = ShadowCastingMode.Off;      // (181: its fine mesh isn't drawn again for each lamp)
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_snow.bundle", prefab, sky, probes);
                    Atmosphere(sky, false); MapBake.BenchQuality();
                    PinesFor(V(2.4f, 2.3f, -12f)); MapBake.Thumb("sanguine_snow.thumb", V(2.4f, 2.3f, -12f), V(-0.6f, 8.5f, 20f));
                }
                Atmosphere(sky, false);
                // (180) BENCH_LIVE=1 (with BENCH_NOBAKE=1): a quick look with the sun in real time, its shadows, and the sky's own light
                live = !bake && Environment.GetEnvironmentVariable("BENCH_LIVE") == "1"; if (live) { foreach (var c in lodCasters) { c.SetActive(true); c.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly; } Atmosphere(sky, true); foreach (var l in K.BakedOnly) if (l != null && l.type == LightType.Directional) { l.lightmapBakeType = LightmapBakeType.Realtime; l.shadows = LightShadows.Soft; l.shadowStrength = 1f; l.intensity = 1.1f; } } else foreach (var c in lodCasters) if (c != null) UnityEngine.Object.DestroyImmediate(c);
                if (!string.IsNullOrEmpty(outDir)) Shots(outDir);
                Debug.Log($"MAP: all done in {sw.Elapsed.TotalSeconds:F0} s");
            }
            catch (Exception e) { Debug.LogError("BENCH FAILED: " + e); if (Application.isBatchMode) EditorApplication.Exit(1); throw; }
        }

        static void Shots(string dir)
        {
            MapBake.BenchQuality(); if (live) { QualitySettings.shadowDistance = 260f; QualitySettings.shadowCascades = 4; } var men = MapBake.Mannequins(Spots); string only = Environment.GetEnvironmentVariable("BENCH_ONLY");
            void S(string n, Vector3 a, Vector3 b, float fov = 75f) { if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(n)) return; bool inside = cells.Any(c => !c.name.StartsWith("Out") && !c.name.StartsWith("all") && c.b.Contains(a)); RenderSettings.fogDensity = inside ? 0.002f : FogK; PinesFor(a); MapBake.Shot(dir, n, a, b, fov); }
            const float E = 1.7f, T = FT + 1.7f, L = FL + 1.7f, U = FU + 1.7f;
            S("start", V(0, E, -13.4f), V(0, 3.4f, 8f)); S("street", V(-3.6f, E, -8.6f), V(3f, 2.6f, 9f), 80f); S("back", V(1.2f, E, 1.5f), V(-0.6f, 2.0f, -18f)); S("square", V(-6.6f, E, 2.2f), V(4f, 2.6f, 14f), 85f); S("square2", V(9.6f, E, 9.2f), V(-6f, 2.6f, 12f), 85f); S("front", V(0.4f, E, 4.2f), V(0f, 5.2f, 20f), 80f);
            S("doors", V(-3.6f, 1.6f, -2.4f), V(-6f, 1.5f, -1.0f), 60f); S("doors2", V(1.2f, 1.7f, 1.5f), V(-5.6f, 1.6f, -1.6f), 40f); S("doors3", V(3.4f, 1.6f, -2.0f), V(6f, 1.5f, -3.0f), 60f); S("eave", V(5.15f, 1.63f, -4.15f), V(5.86f, 3.70f, -4.33f), 50f); S("eave2", V(-5.2f, 1.62f, -6.4f), V(-5.96f, 3.71f, -5.09f), 50f); S("liftroof", V(26.3f, 1.63f, -0.1f), V(28.06f, 4.63f, -0.7f), 80f); S("liftroof2", V(29.4f, 1.62f, 4.6f), V(28f, 4.4f, 1f), 80f); S("shedback", V(18.2f, 1.9f, -20.8f), V(21f, 2.4f, -20.5f), 80f); S("cabineave", V(-23.65f, 2.07f, -12.25f), V(-23.88f, 3.27f, -12.01f), 60f);
            S("toys", V(-6.9f, T, -15.5f), V(-14f, 1.1f, -14.6f), 85f); S("toys2", V(-15f, T, -19f), V(-8f, 1.1f, -12f), 80f); S("bakery", V(-6.9f, T, -4f), V(-14f, 1.2f, -3.6f), 85f); S("bakery2", V(-14.6f, T, 0.1f), V(-8f, 1.1f, -8f), 80f);
            S("skihire", V(6.9f, T, -15.5f), V(14f, 1.2f, -15f), 85f); S("skihire2", V(14.2f, T, -11.8f), V(7.6f, 1.1f, -18f), 80f); S("tavern", V(6.9f, T, -4f), V(14.6f, 1.2f, -3.8f), 85f); S("tavern2", V(15f, T, 0f), V(8f, 1.1f, -8f), 80f);
            // (the lodge's: as it is drawn, then moved up to the summit)
            Vector3 G0(float dx, float z, float up = 1.7f) { float x = PisteX(z) + dx; return V(x, Hgt(x, z) + up, z); }
            void H(string n, Vector3 a, Vector3 b, float fov = 75f) => S(n, a + V(0, TOP, TZ), b + V(0, TOP, TZ), fov);
            H("porch", V(-9f, L, 18.4f), V(6f, 1.8f, 19.4f)); H("hall", V(0.6f, L, 21f), V(0f, 2.6f, 37f), 85f); H("hall2", V(-7.6f, L, 36f), V(4f, 2.6f, 22f), 85f); H("hall3", V(8.2f, L, 26.6f), V(-7f, 1.6f, 31f), 85f); H("hall4", V(-3.2f, L, 30.4f), V(8f, 1.4f, 24f), 85f); H("hearth", V(-1.6f, L, 31.6f), V(1.4f, 1.6f, 37.6f), 70f); H("gallery", V(-7.8f, U, 21.4f), V(3f, 2.2f, 34f), 85f); H("gallery2", V(7.9f, U, 33f), V(-6f, 3f, 23f), 80f);
            H("dining", V(-9.6f, L, 21f), V(-14.6f, 1.4f, 28f), 85f); H("kitchen", V(-9.7f, L, 30.2f), V(-14.6f, 1.5f, 36f), 85f); H("boots", V(9.8f, L, 24.6f), V(15f, 1.4f, 22.6f), 85f); H("games", V(9.7f, L, 28.2f), V(14.4f, 1.4f, 36f), 85f);
            H("beda", V(-9.7f, U, 23.2f), V(-14.6f, 4.8f, 26f), 85f); H("bedb", V(-9.7f, U, 30f), V(-14.6f, 4.8f, 36f), 85f); H("library", V(9.7f, U, 21f), V(14.4f, 5f, 27f), 85f); H("wrapping", V(9.7f, U, 29.2f), V(14.4f, 4.9f, 36.6f), 85f);
            S("pond", V(-16.9f, E, 10.4f), V(-26f, 0.2f, 11.6f), 80f); S("pond2", V(-24f, E, 13f), V(-10f, 3f, 8f), 80f); S("lift", V(22.4f, E, -2.6f), V(28.6f, 4f, 14f), 80f); S("yard", V(17.6f, E, -10f), V(27f, 0.8f, -12f), 85f); S("chipper", V(21.4f, E, -12.4f), V(24.6f, 0.9f, -15.6f), 65f); S("chipper2", V(25.8f, E, -13.0f), V(24.5f, 1.1f, -14.8f), 65f);
            S("woods", V(-17.4f, E, -10f), V(-27f, 1.2f, -11f), 80f); S("cabin", V(-24.7f, E + 0.4f, -14.4f), V(-28.6f, 1.2f, -10.6f), 85f); S("treelot", V(-17.9f, E, -6.3f), V(-26f, 1f, 0f), 80f); S("chapel7", V(13f, E, -26.6f), V(26.4f, 6.4f, -33f), 64f); S("groomer", V(-2.6f, E, -14.4f), V(1.9f, 1.1f, -19.6f), 65f); S("blower", V(28.4f, 1.6f, -13.2f), V(29.9f, 0.7f, -11.6f), 60f); S("token", tokenAt + tokenSee, tokenAt + V(0f, 0.15f, 0f), 45f);
            // (179) the mountain and the bigger town
            S("mountain", V(-1.5f, E, 14.5f), V(0.5f, 24f, 90f), 75f); S("runout", V(5.4f, E, 23f), V(-1f, 14f, 70f), 80f); Vector3 G(float x, float z, float up = 1.7f) => V(x, Hgt(x, z) + up, z); S("slope", G(-3f, 62f), G(2f, 112f, 4f), 75f); S("slopedown", G(3f, 84f), G(0f, 20f, 2f), 75f); S("rocks", G(PisteX(74f) - 1f, 74f), G(-8f, 88f), 75f);
            S("summit", G(6.6f, 119.4f), V(-0.5f, TOP - 14f, 40f), 80f); S("summit2", G(-14f, 115.2f), V(4f, TOP + 4.5f, 125f), 80f); S("lodgefront", G(1.5f, 114.6f), V(0f, TOP + 6f, 124f), 85f); S("edge", G(2.2f, 114.8f), V(1f, 0f, 14f), 75f); S("levers", G(8.8f, 117.6f), V(5.6f, TOP + 0.6f, 113f), 70f); S("siren", G(-6.2f, 117.4f), V(-9.4f, TOP + 1.4f, 115.2f), 60f); S("sledtop", G(-17.2f, 118.6f), V(-21f, TOP + 0.6f, 114.6f), 75f); S("sledrun", runP[34] + V(1.2f, 2.2f, 1.0f), runP[52] + V(0, 0.4f, 0), 75f); S("jump", V(-20.6f, 1.9f, 19.4f), V(-25f, 1.8f, 30f), 75f); S("lifttop", G(24.8f, 116f), V(28f, TOP + 2.6f, 119f), 80f); S("lifthalf", V(LiftX + 1.8f, LiftAt(70f).at.y - 1.4f, LiftAt(70f).at.z), V(6f, 30f, 112f), 80f);
            S("lane", V(-8.4f, E, -27.2f), V(14f, 1.8f, -33f), 80f); S("lane2", V(19.4f, E, -26.0f), V(-14f, 2.4f, -34f), 80f); S("chapel", V(24.2f, E, -25.6f), V(28f, 4.6f, -33f), 85f); S("chapel2", V(27.8f, T, -32.4f), V(27.7f, 1.9f, -41f), 85f); S("chapel3", V(30.2f, T + 0.2f, -41.2f), V(26.6f, 1.4f, -33f), 85f); S("chapel4", V(25.4f, 8.9f, -24.9f), V(27.6f, 5.6f, -31.6f), 90f); S("chapel5", V(27.8f, 2.2f, -27.2f), V(27.8f, 1.6f, -34f), 60f); S("chapel6", V(33.4f, 3.2f, -28.4f), V(28f, 5.4f, -35f), 85f); S("lights", V(-1.18f, 2.23f, 1.66f), V(-0.75f, 1.755f, 0.89f), 90f); S("laneend", V(24.0f, 2.4f, -27.0f), V(34f, 0.4f, -28.4f), 75f); S("yardheap", V(26.4f, E, -19.4f), V(31f, 0.6f, -18.4f), 75f); S("treefoot", V(3.4f, 2.4f, 4.6f), V(0f, 0.3f, 9f), 75f); S("cars", V(9.6f, 2.2f, -27.6f), V(7.2f, 0.5f, -31.4f), 75f); S("mogul", G0(1.6f, 45f), G0(2.4f, 51f, 0.2f), 70f); S("halls", V(0.4f, E, 13.6f), V(0f, 5f, 40f), 95f); S("hallfront", V(-9.2f, E, 15.6f), V(-15.6f, 3.4f, 21.6f), 80f); S("storefront", V(9.4f, E, 15.8f), V(15.6f, 3.2f, 21.6f), 80f);
            S("council", V(-15.0f, T, 22.6f), V(-16f, 1.6f, 32f), 85f); S("council2", V(-20.4f, T, 31.4f), V(-12f, 1.2f, 23f), 85f); S("store", V(14.8f, T, 22.6f), V(15.6f, 1.3f, 32f), 85f); S("store2", V(20.6f, T, 31.6f), V(11f, 1.2f, 23f), 85f); S("cota", V(-14.0f, T, -33.9f), V(-15f, 1.1f, -40f), 85f); S("cota2", V(-11.0f, T, -40.0f), V(-17f, 1.0f, -35f), 85f); S("cotb", V(14.0f, T, -33.9f), V(13f, 1.1f, -40f), 85f); S("cotb2", V(17.0f, T, -40.2f), V(11f, 1.0f, -35f), 85f);
            S("above", V(-52f, 46f, -62f), V(4f, 16f, 50f), 60f); S("above2", V(78f, 62f, 20f), V(0f, 18f, 62f), 60f); S("plan", V(2f, 190f, 40f), V(2f, 0f, 41f), 62f);            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }
        static Vector3 tokenAt = V(0, 1, 0), tokenSee = V(0.2f, 0.4f, -1.4f);

        // ------------------------------------------------------------------ shapes
        static void Top(MB mb, Material m, float x0, float x1, float z0, float z1, float y, bool up = true) { float t = K.TileOf(m); if (x1 - x0 < 1e-3f || z1 - z0 < 1e-3f) return; Face(mb, m, up ? Up : Vector3.down, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), V2(x0 / t, z0 / t), V2(x0 / t, z1 / t), V2(x1 / t, z1 / t), V2(x1 / t, z0 / t)); }
        static void SideX(MB mb, Material m, float x, float sx, float z0, float z1, float y0, float y1) { if (z1 - z0 < 1e-3f || y1 - y0 < 1e-3f) return; float t = K.TileOf(m); Face(mb, m, V(sx, 0, 0), V(x, y0, z0), V(x, y1, z0), V(x, y1, z1), V(x, y0, z1), V2(z0 / t, y0 / t), V2(z0 / t, y1 / t), V2(z1 / t, y1 / t), V2(z1 / t, y0 / t)); }
        static void SideZ(MB mb, Material m, float z, float sz, float x0, float x1, float y0, float y1) { if (x1 - x0 < 1e-3f || y1 - y0 < 1e-3f) return; float t = K.TileOf(m); Face(mb, m, V(0, 0, sz), V(x0, y0, z), V(x0, y1, z), V(x1, y1, z), V(x1, y0, z), V2(x0 / t, y0 / t), V2(x0 / t, y1 / t), V2(x1 / t, y1 / t), V2(x1 / t, y0 / t)); }
        static void Bx(MB mb, Material m, float x0, float y0, float z0, float x1, float y1, float z1) => mb.Box(V(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Min(z0, z1)), V(Mathf.Max(x0, x1), Mathf.Max(y0, y1), Mathf.Max(z0, z1)), m);
        static GameObject Put(string n, MB m, Vector3 at, Transform g, MapKit.Col c = MapKit.Col.Mesh, float lm = 1f, bool sh = true) => K.Put(n, m, at, g, c, lm, sh);
        static readonly Color Amb = new(0.30f, 0.29f, 0.30f), AmbOut = new(0.26f, 0.38f, 0.70f);
        static GameObject Mover(string n, MB m, Vector3 pivot, Transform g, MapKit.Col c = MapKit.Col.Mesh, Color? a = null, bool sh = true) => K.Put(n, m, pivot, g, c, 1f, sh, false, a ?? Amb);

        // a picture on a wall: remembered, and looked at once all stands (is anything in front of it, or through it?)
        static readonly List<(string n, Vector3 c, Vector3 d, float w, float h)> pics = new();
        static void Pic(MB mb, Material m, Vector3 c, Vector3 n, float w, float h) { PanelN(mb, m, c, n, w, h); pics.Add((m.name, W0(c), D0(n).normalized, w, h)); }
        static void Framed(MB mb, Material m, Vector3 c, Vector3 n, float w, float h, Material fr, float b = 0.04f, float d = 0.028f) { BoxQ(mb, c + n * (d * 0.5f), V(w + 2 * b, h + 2 * b, d), Quaternion.LookRotation(n), fr); Pic(mb, m, c + n * (d + 0.0015f), n, w, h); }
        static void CheckPictures()
        {
            Physics.SyncTransforms(); int bad = 0; var sb = new System.Text.StringBuilder();
            foreach (var (n, c, d, w, h) in pics)
            {
                var r = Vector3.Cross(Up, d); int hid = 0; string by = "";
                for (int i = 0; i < 7; i++) for (int j = 0; j < 7; j++) { var p = c + r * ((i / 6f - 0.5f) * w * 0.96f) + Up * ((j / 6f - 0.5f) * h * 0.96f); if (Physics.Raycast(p + d * 0.16f, -d, out var hit, 0.156f, ~0, QueryTriggerInteraction.Ignore)) { hid++; by = hit.collider.name; } }
                if (hid > 0) { bad++; sb.Append($"\n   {n} at {c}: {hid} of 49 spots covered by '{by}'"); }
            }
            Debug.Log($"MAP: {pics.Count} pictures on walls looked at, {bad} with something in front of them{sb}");
        }

        // round logs laid one on another along a wall (0.24 m high each), standing out of the plane `at` towards `face`: a..b along it, y0..y1
        static void Logs(MB mb, Material m, bool alongX, float at, float face, float a, float b, float y0, float y1, float d = 0.24f, float bulge = 0.055f)
        {
            if (b - a < 1e-3f || y1 - y0 < 1e-3f) return; float t = K.TileOf(m); const int N = 6; var tr = mb.Sub(m);
            for (int k = Mathf.FloorToInt(y0 / d + 1e-4f); k * d < y1 - 1e-4f; k++)
            {
                float lo = Mathf.Max(y0, k * d), hi = Mathf.Min(y1, (k + 1) * d), mid = (k + 0.5f) * d; if (hi - lo < 1e-3f) continue; float du = Frac(k * 0.37f + at * 0.71f) * t, dv = Frac(k * 0.61f + at * 0.33f); int o = mb.V.Count;
                for (int i = 0; i <= N; i++)
                {
                    float y = Mathf.Lerp(lo, hi, i / (float)N), s = Mathf.Clamp((y - mid) / (d * 0.5f), -1f, 1f), out1 = bulge * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s * 0.985f)), ny = s * 0.8f, nn = Mathf.Sqrt(Mathf.Max(0.05f, 1f - ny * ny));
                    foreach (var q in new[] { a, b }) { mb.V.Add(alongX ? V(q, y, at + face * out1) : V(at + face * out1, y, q)); mb.N.Add((alongX ? V(0, ny, face * nn) : V(face * nn, ny, 0)).normalized); mb.U.Add(V2((q + du) / t, dv + s * 0.12f)); }
                }
                bool flip = (alongX ? 1f : -1f) * face > 0f;
                for (int i = 0; i < N; i++) { int p = o + i * 2; if (flip) { tr.Add(p); tr.Add(p + 1); tr.Add(p + 3); tr.Add(p); tr.Add(p + 3); tr.Add(p + 2); } else { tr.Add(p); tr.Add(p + 3); tr.Add(p + 1); tr.Add(p); tr.Add(p + 2); tr.Add(p + 3); } }
            }
        }
        static float Frac(float x) => x - Mathf.Floor(x);

        // snow lying on the patch a b c d (clockwise seen from above), `t` thick, rounded off to its edges, uneven; bulging `over` m past them
        static void SnowOn(MB mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t, float step = 0.45f, float over = 0.03f, Material m = null)
        {
            m ??= snowM; float L = ((d - a).magnitude + (c - b).magnitude) / 2, W = ((b - a).magnitude + (c - d).magnitude) / 2; if (L < 0.02f || W < 0.02f) return; t = Mathf.Min(t, Mathf.Min(L, W) * 0.45f); float r = Mathf.Min(t * 1.25f, Mathf.Min(L, W) * 0.5f);
            float[] Sm(float len) { var l = new List<float> { 0f, r * 0.05f, r * 0.2f, r * 0.5f }; float i0 = r, i1 = len - r; if (i1 > i0) { int n = Mathf.Max(1, Mathf.RoundToInt((i1 - i0) / step)); for (int i = 0; i <= n; i++) l.Add(Mathf.Lerp(i0, i1, i / (float)n)); } else l.Add(len / 2); l.Add(len - r * 0.5f); l.Add(len - r * 0.2f); l.Add(len - r * 0.05f); l.Add(len); return l.Distinct().OrderBy(x => x).ToArray(); }
            if (Vector3.Cross(b - a, d - a).y < 0f) { (b, d) = (d, b); (L, W) = (W, L); } var us = Sm(L); var vs = Sm(W); var n0 = Vector3.Cross(b - a, d - a).normalized; if (n0.y < 0) n0 = -n0; var nn = (n0 + Up * 0.6f).normalized; int nu = us.Length, nv = vs.Length, o = mb.V.Count; float tile = K.TileOf(m);
            Vector3 P(float u, float v)
            {
                float x = u / L, y = v / W; var p = Vector3.Lerp(Vector3.Lerp(a, d, x), Vector3.Lerp(b, c, x), y); float e = Mathf.Min(Mathf.Min(u, L - u), Mathf.Min(v, W - v)), k = Mathf.Clamp01(e / r), h = Mathf.Sqrt(1f - (1f - k) * (1f - k));
                float big = MapTex.Noise(p.x * 1.3f + p.y, p.z * 1.3f, 0, 0, 501), sm = MapTex.Noise(p.x * 5f, p.z * 5f + p.y * 3f, 0, 0, 503); var q = p + nn * (t * h * (0.72f + 0.45f * big + 0.12f * sm));
                float ou = Mathf.Sin(Mathf.Clamp01(h) * Mathf.PI) * over; var du = (d - a).normalized; var dv = (b - a).normalized; if (u < r) q -= du * ou; if (L - u < r) q += du * ou; if (v < r) q -= dv * ou; if (W - v < r) q += dv * ou; return q;
            }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { var p = P(us[i], vs[j]); mb.V.Add(p); mb.N.Add(Vector3.zero); mb.U.Add(V2(p.x / tile, (p.z + p.y * 0.7f) / tile)); }
            var tr = mb.Sub(m); void T3(int p, int q, int s) { var nrm = Vector3.Cross(mb.V[q] - mb.V[p], mb.V[s] - mb.V[p]); mb.N[p] += nrm; mb.N[q] += nrm; mb.N[s] += nrm; tr.Add(p); tr.Add(q); tr.Add(s); }
            for (int j = 0; j < nv - 1; j++) for (int i = 0; i < nu - 1; i++) { int p = o + j * nu + i, q = p + nu; T3(p, q, p + 1); T3(p + 1, q, q + 1); }
            for (int i = o; i < mb.V.Count; i++) mb.N[i] = mb.N[i].sqrMagnitude > 1e-14f ? mb.N[i].normalized : nn;
        }
        static void SnowTop(MB mb, float x0, float x1, float z0, float z1, float y, float t, float step = 0.45f, float over = 0.03f) => SnowOn(mb, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), t, step, over);
        // a heap of snow: a flat dome, lumpy
        static void Heap(MB mb, Vector3 c, float rx, float rz, float h, int seg = 22, int rows = 7, Material m = null)
        {
            m ??= snowM; float t = K.TileOf(m); int o = mb.V.Count; var tr = mb.Sub(m);
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= seg; i++) { float a = (i % seg) * 6.2831853f / seg, k = 1f - j / (float)rows, lump = 0.8f + 0.4f * MapTex.Noise(c.x * 3f + Mathf.Cos(a) * k * 2.4f, c.z * 3f + Mathf.Sin(a) * k * 2.4f, 0, 0, 507); var p = c + V(Mathf.Cos(a) * rx * k * Mathf.Lerp(1f, lump, 0.6f), h * (1f - k * k) * lump - 0.03f, Mathf.Sin(a) * rz * k * Mathf.Lerp(1f, lump, 0.6f)); mb.V.Add(p); mb.N.Add(Vector3.zero); mb.U.Add(V2(p.x / t, p.z / t)); }
            void T3(int p, int q, int s) { var n = Vector3.Cross(mb.V[q] - mb.V[p], mb.V[s] - mb.V[p]); mb.N[p] += n; mb.N[q] += n; mb.N[s] += n; tr.Add(p); tr.Add(q); tr.Add(s); }
            for (int j = 0; j < rows; j++) for (int i = 0; i < seg; i++) { int p = o + j * (seg + 1) + i, q = p + seg + 1; T3(p, q, p + 1); T3(p + 1, q, q + 1); }
            for (int j = 0; j <= rows; j++) { int p = o + j * (seg + 1); var n = mb.N[p] + mb.N[p + seg]; mb.N[p] = mb.N[p + seg] = n; } for (int i = o; i < mb.V.Count; i++) { if (mb.N[i].y < 0) mb.N[i] = -mb.N[i]; mb.N[i] = mb.N[i].sqrMagnitude > 1e-14f ? mb.N[i].normalized : Up; }
        }

        // a fir: rings of drooping branches (cards both sides), narrower upwards. dens: branches a ring at the foot
        /// <summary>the branches of the pine made last: from the trunk to the tip</summary>
        static readonly List<(Vector3 a, Vector3 b)> Tips = new();
        // (181) baubles hung from the branches of the pine just made and small lights along them (they were laid on a cone of their own: many hung in the air between the branches)
        static void Trim(MB balls, string area, int nb, float r0, float r1, int nl, float size, float reach = 0.90f)
        {
            if (Tips.Count == 0) return; float lo = Tips.Min(q => q.b.y), hi = Tips.Max(q => q.b.y);
            for (int i = 0; i < nb; i++) { var (a, b) = Tips[(int)((i + R(0.1f, 0.9f)) / nb * Tips.Count) % Tips.Count]; float k = (b.y - lo) / Mathf.Max(0.01f, hi - lo), r = Mathf.Lerp(r0, r1, k) * R(0.85f, 1.12f); var p = Vector3.Lerp(a, b, R(0.70f, reach)); balls.Ball(bauble[i % 5], p - V(0, r * 0.94f, 0), r, 14, 9, 1f, -1f); }
            for (int i = 0; i < nl; i++) { var (a, b) = Tips[(int)((i + R(0.1f, 0.9f)) / nl * Tips.Count) % Tips.Count]; Bulb(area, Vector3.Lerp(a, b, R(0.80f, 1.01f)) + V(0, 0.014f + 0.02f * (b - a).magnitude, 0), i % 3 == 0 ? Soft : Party[i % 5], size); }
        }
        static void Pine(MB tr, MB mb, Vector3 at, float h, float w = 0.27f, int dens = 9, float bare = 0.09f, Material br = null)
        {
            br ??= fir; Tips.Clear(); Lathe(tr, bark, at, new[] { (h * 0.015f, -0.2f), (h * 0.008f, h * 0.4f), (h * 0.001f, h * 0.96f) }, 7); float y = h * bare; int k = 0; float R0 = h * w;
            while (y < h * 0.985f)
            {
                float f = 1f - y / h, len = Mathf.Max(0.16f, R0 * Mathf.Pow(f, 0.82f)) * R(0.92f, 1.08f); int n = Mathf.Max(4, Mathf.RoundToInt(dens * (0.45f + 0.55f * f))); float turn = R(0, 360f), droop = Mathf.Lerp(46f, 27f, Mathf.Sqrt(f)) + R(-4f, 4f);
                for (int i = 0; i < n; i++)
                {
                    var q = Yaw(turn + i * 360f / n + R(-9f, 9f)) * Quaternion.Euler(droop + R(-6f, 6f), 0, R(-16f, 16f)); float l = len * R(0.84f, 1.12f), hw = l * 0.46f; var p = at + V(0, y + R(-0.05f, 0.05f) * h * 0.12f, 0); int o = mb.V.Count; Vector3 A = p + q * V(-hw, 0, 0), B = p + q * V(-hw * 0.9f, -l * 0.10f, l), C = p + q * V(hw * 0.9f, -l * 0.10f, l), D = p + q * V(hw, 0, 0); Tips.Add((p, p + q * V(0, -l * 0.10f, l)));
                    mb.Picture(br, A, B, C, D); mb.Picture(br, D, C, B, A, 1, 0, 0, 1); var outw = (q * Fwd); outw.y = 0; for (int v = o; v < mb.V.Count; v++) mb.N[v] = (Up * 0.85f + outw.normalized * 0.75f + (mb.V[v] - p).normalized * 0.3f).normalized;
                }
                // close round the trunk: small ones hanging down (or it stood bare between the whorls)
                float dy = Mathf.Lerp(0.13f, 0.055f, Mathf.Sqrt(y / h)) * h * 0.62f; { float hang = dy * 1.7f, tw = h * 0.030f * (0.35f + 0.65f * f), t0 = R(0, 90f); for (int i = 0; i < 4; i++) { var o0 = Yaw(t0 + i * 90f); var r = o0 * Rt * tw * 1.25f; var u = o0 * Fwd; int o = mb.V.Count; Vector3 a = at + V(0, y + dy * 1.05f, 0) + u * tw * 0.55f, b = at + V(0, y + dy * 1.05f - hang, 0) + u * tw * 1.35f; mb.Picture(br, a - r, b - r, b + r, a + r); for (int v = o; v < mb.V.Count; v++) mb.N[v] = (Up * 0.7f + u).normalized; } }
                y += dy; k++;
            }
            // its tip: two small branches standing up
            { float a = R(0f, 90f), w1 = h * 0.028f; foreach (var t in new[] { a, a + 90f }) { var r = Yaw(t) * Rt * w1; int o = mb.V.Count; Vector3 A = at + V(0, h * 0.90f, 0) - r, B = at + V(0, h * 1.01f, 0) - r * 0.8f, C = at + V(0, h * 1.01f, 0) + r * 0.8f, D = at + V(0, h * 0.90f, 0) + r; mb.Picture(br, A, B, C, D); mb.Picture(br, D, C, B, A, 1, 0, 0, 1); for (int v = o; v < mb.V.Count; v++) mb.N[v] = (Up + (mb.V[v] - at - V(0, h * 0.9f, 0)).normalized * 0.5f).normalized; } }
        }

        // ------------------------------------------------------------------ openings and rooms (as the hospital's)
        struct Opn { public bool X, NoLine; public float T0, T1, A, B, Y0, Y1; public Material Fr, Sill; public float Trim; }
        static readonly List<Opn>[] Fl = { new(), new(), new(), new(), new(), new(), new(), new(), new(), new(), new() }; static List<Opn> Ops = Fl[0];
        static readonly Transform[] gH = new Transform[11];
        static void Floor(int n) { cur = n == 0 ? gT : n == 1 ? gL : n == 2 ? gU : n == 3 ? gC : gH[n]; Ops = Fl[n]; }
        static void Op(bool x, float t0, float t1, float a, float b, float y0, float y1, Material fr, Material sill, float trim = 0.09f, bool noLine = false) => Ops.Add(new Opn { X = x, T0 = t0, T1 = t1, A = a, B = b, Y0 = y0, Y1 = y1, Fr = fr, Sill = sill, Trim = trim, NoLine = noLine });

        /// <summary>How a wall is dressed: `Low` up to Split (m), `High` above; logs instead of flat; a skirting and a rail along the split.</summary>
        class Dress { public Material Low, High, Skirt, Rail; public float Split = 99f; public bool LowLogs, HighLogs; }
        static void Side(MB mb, bool alongX, float at, float face, float s0, float s1, float h, Dress w, float y00 = 0f)
        {
            var hs = Ops.Where(o => o.X == alongX && Mathf.Abs((face > 0 ? o.T1 : o.T0) - at) < 0.02f && o.A > s0 - 0.01f && o.B < s1 + 0.01f && o.Y0 < h).ToArray();
            void F(Material m, bool lg, float a, float b, float y0, float y1) { if (y1 - y0 < 1e-3f) return; if (lg) Logs(mb, m, alongX, at, face, a, b, y0, y1); else if (alongX) SideZ(mb, m, at, face, a, b, y0, y1); else SideX(mb, m, at, face, a, b, y0, y1); }
            void P(float a, float b, float y0, float y1) { if (y1 <= y0) return; F(w.Low, w.LowLogs, a, b, y0, Mathf.Min(w.Split, y1)); F(w.High ?? w.Low, w.High != null ? w.HighLogs : w.LowLogs, a, b, Mathf.Max(w.Split, y0), y1); }
            var ss = new List<float> { s0, s1 }; foreach (var o in hs) { ss.Add(o.A); ss.Add(o.B); } ss.Sort();
            for (int i = 0; i + 1 < ss.Count; i++) { float a = ss[i], b = ss[i + 1], mid = (a + b) / 2, y = y00; if (b - a < 1e-3f) continue; foreach (var o in hs.Where(o => o.A < mid && o.B > mid).OrderBy(o => o.Y0)) { P(a, b, y, Mathf.Min(o.Y0, h)); y = Mathf.Max(y, o.Y1); } P(a, b, y, h); }
            void Bar(Material m, float y0, float y1, float d1)
            {
                if (m == null) return; float s = s0; void B1(float a, float b) { if (b - a < 0.03f) return; float p = at, q = at + face * d1; if (alongX) mb.Box(V(a, y0, Mathf.Min(p, q)), V(b, y1, Mathf.Max(p, q)), m); else mb.Box(V(Mathf.Min(p, q), y0, a), V(Mathf.Max(p, q), y1, b), m); }
                foreach (var o in hs.Where(o => o.Y0 < y1 && o.Y1 > y0).OrderBy(o => o.A)) { B1(s, o.A - o.Trim); s = Mathf.Max(s, o.B + o.Trim); } B1(s, s1);
            }
            Bar(w.Skirt, 0f, 0.13f, w.LowLogs ? 0.07f : 0.022f); if (w.Split < 90f) Bar(w.Rail, w.Split - 0.03f, w.Split + 0.05f, w.LowLogs || w.HighLogs ? 0.075f : 0.035f);
        }
        static void Room(Transform g, string name, float x0, float x1, float z0, float z1, float h, Dress w, Material floor, Material top, float beams = 0f, bool beamsX = true, float lm = 1f, string leaveOut = "", float y0 = 0f)
        {
            cells.Add((name, WB(new Bounds(V((x0 + x1) / 2, h / 2, (z0 + z1) / 2), V(x1 - x0, h, z1 - z0))))); var m = new MB(K);
            if (!leaveOut.Contains('S')) Side(m, true, z0, 1f, x0, x1, h, w, y0); if (!leaveOut.Contains('N')) Side(m, true, z1, -1f, x0, x1, h, w, y0); if (!leaveOut.Contains('W')) Side(m, false, x0, 1f, z0, z1, h, w, y0); if (!leaveOut.Contains('E')) Side(m, false, x1, -1f, z0, z1, h, w, y0);
            if (top != null) Top(m, top, x0, x1, z0, z1, h, false);
            if (beams > 0f) { float a = beamsX ? z0 : x0, b = beamsX ? z1 : x1; int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 1.7f)); for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(a + 0.07f, b - 0.07f, i / (float)n); if (beamsX) Bx(m, timber, x0, h - beams, s - 0.07f, x1, h - 0.001f, s + 0.07f); else Bx(m, timber, s - 0.07f, h - beams, z0, s + 0.07f, h - 0.001f, z1); } }
            Put(name, m, V((x0 + x1) / 2, h / 2, (z0 + z1) / 2), g, lm: lm); if (floor == null) return; var f = new MB(K); Top(f, floor, x0, x1, z0, z1, 0f); Put(name + " floor", f, V((x0 + x1) / 2, 0, (z0 + z1) / 2), g, lm: lm * 1.15f, sh: false);
        }
        static void Frames(Transform g)
        {
            var j = new MB(K);
            foreach (var o in Ops)
            {
                if (o.NoLine) continue; void B2(float t0, float t1, float s0, float s1, float y0, float y1, Material m) { if (o.X) j.Box(V(s0, y0, t0), V(s1, y1, t1), m); else j.Box(V(t0, y0, s0), V(t1, y1, s1), m); }
                if (o.X) { SideX(j, o.Fr, o.A, 1f, o.T0, o.T1, o.Y0, o.Y1); SideX(j, o.Fr, o.B, -1f, o.T0, o.T1, o.Y0, o.Y1); Top(j, o.Fr, o.A, o.B, o.T0, o.T1, o.Y1, false); Top(j, o.Sill, o.A, o.B, o.T0, o.T1, o.Y0); }
                else { SideZ(j, o.Fr, o.A, 1f, o.T0, o.T1, o.Y0, o.Y1); SideZ(j, o.Fr, o.B, -1f, o.T0, o.T1, o.Y0, o.Y1); Top(j, o.Fr, o.T0, o.T1, o.A, o.B, o.Y1, false); Top(j, o.Sill, o.T0, o.T1, o.A, o.B, o.Y0); }
                bool door = o.Y0 < 0.01f; float yb = door ? o.Y0 : o.Y0 - o.Trim;
                foreach (var (t0, t1) in new[] { (o.T0 - 0.085f, o.T0), (o.T1, o.T1 + 0.085f) })
                {
                    B2(t0, t1, o.A - o.Trim, o.A, yb, o.Y1 + o.Trim, o.Fr); B2(t0, t1, o.B, o.B + o.Trim, yb, o.Y1 + o.Trim, o.Fr); B2(t0, t1, o.A, o.B, o.Y1, o.Y1 + o.Trim, o.Fr); if (!door) B2(t0, t1, o.A, o.B, o.Y0 - o.Trim, o.Y0, o.Fr);
                }
            }
            Put("Frames", j, V(0, 1.2f, 0f), g, lm: 0.7f);
        }

        static int blockers, leaves; static Transform paneRoot; static MB panes, mullions, fixedPanes;
        // windows: the game's own glass ("Window glass", a blocker behind each pane), wooden bars; y in the world. muntins: bars across each pane
        static void Panes(bool x, float t, float s0, float s1, float y0, float y1, int n, Material bar, bool breaks = true, int across = 0)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Lerp(s0, s1, i / (float)n) + 0.03f, b0 = Mathf.Lerp(s0, s1, (i + 1) / (float)n) - 0.03f; Vector3 Q(float s, float y) => x ? V(s, y, t) : V(t, y, s); var mb = breaks ? panes : fixedPanes; var gm = breaks ? glass : glassFix; mb.Quad(gm, Q(a0, y0 + 0.03f), Q(a0, y1 - 0.03f), Q(b0, y1 - 0.03f), Q(b0, y0 + 0.03f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                if (breaks) Blocker($"Glass blocker {blockers++}", x ? V(a0, y0, t - 0.04f) : V(t - 0.04f, y0, a0), x ? V(b0, y1, t + 0.04f) : V(t + 0.04f, y1, b0), paneRoot != null ? paneRoot : K.Root); else mb.Quad(gm, Q(b0, y0 + 0.03f), Q(b0, y1 - 0.03f), Q(a0, y1 - 0.03f), Q(a0, y0 + 0.03f), V2(1, 0), V2(1, 1), V2(0, 1), V2(0, 0));
                for (int k = 1; k <= across; k++) { float y = Mathf.Lerp(y0, y1, k / (across + 1f)); if (x) mullions.Box(V(a0, y - 0.012f, t - 0.022f), V(b0, y + 0.012f, t + 0.022f), bar); else mullions.Box(V(t - 0.022f, y - 0.012f, a0), V(t + 0.022f, y + 0.012f, b0), bar); }
            }
            for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, i / (float)n), e0 = Mathf.Max(s0, s - 0.03f), e1 = Mathf.Min(s1, s + 0.03f); if (x) mullions.Box(V(e0, y0, t - 0.035f), V(e1, y1, t + 0.035f), bar); else mullions.Box(V(t - 0.035f, y0, e0), V(t + 0.035f, y1, e1), bar); }
            foreach (var (p, q) in new[] { (y0, y0 + 0.03f), (y1 - 0.03f, y1) }) if (x) mullions.Box(V(s0, p, t - 0.035f), V(s1, q, t + 0.035f), bar); else mullions.Box(V(t - 0.035f, p, s0), V(t + 0.035f, q, s1), bar);
        }
        // a door leaf of its own (hinge at h; `shut` / `open` = which way it lies from it: 0 along +z, 90 along +x): planks, iron straps, a small pane if `pane`
        static void Leaf(Transform g, Vector3 h, float shut, float open, float w, float y, Material m, bool pane, bool wreath = false)
        {
            var d = new MB(K); if (!pane) d.Box(V(-0.026f, 0.012f, 0f), V(0.026f, y, w), m);
            else foreach (var (y0, y1, z0, z1) in new[] { (0.012f, 1.225f, 0f, w), (1.875f, y, 0f, w), (1.225f, 1.875f, 0f, w * 0.26f - 0.035f), (1.225f, 1.875f, w * 0.74f + 0.035f, w) }) d.Box(V(-0.026f, y0, z0), V(0.026f, y1, z1), m);      // (nothing behind the pane: its baked light was black and ran out beside it)
            foreach (var s in new[] { -1f, 1f })
            {
                float x0 = s * 0.026f, x1 = s * 0.036f; foreach (var yy in new[] { 0.10f, y - 0.26f }) Bx(d, oakDark, x0, yy, 0.04f, x1, yy + 0.15f, w - 0.04f); foreach (var zz in new[] { 0.04f, w - 0.16f }) Bx(d, oakDark, x0, 0.25f, zz, x1, y - 0.26f, zz + 0.12f);
                if (pane) { float a = w * 0.26f, b = w * 0.74f; float x2 = s * 0.050f; Bx(d, oakDark, 0f, 1.22f, a - 0.04f, x2, 1.88f, b + 0.04f); Bx(d, winWarm2, x2, 1.26f, a, s * 0.052f, 1.84f, b); Bx(d, oakDark, x2, 1.54f, a, s * 0.058f, 1.56f, b); Bx(d, oakDark, x2, 1.26f, w * 0.5f - 0.01f, s * 0.058f, 1.84f, w * 0.5f + 0.01f); }
                d.Tube(iron, new[] { V(x1, 1.05f, w - 0.09f), V(s * 0.085f, 1.05f, w - 0.09f), V(s * 0.085f, 1.05f, w - 0.21f) }, 0.010f, 7); foreach (var yy in new[] { 0.17f, y - 0.19f }) Bx(d, iron, x1, yy - 0.018f, 0f, s * 0.041f, yy + 0.018f, w * 0.55f);
                if (wreath && !pane) Wreath(d, V(s * 0.05f, 1.55f, w * 0.5f), V(s, 0, 0), 0.22f);
            }
            d.Turn(0, h, shut); var go = Put($"Door leaf {leaves}", d, h, g, MapKit.Col.None, 0.8f); var dir = Yaw(shut) * Fwd; var bc = go.AddComponent<BoxCollider>(); bc.center = dir * (w / 2) + V(0, y / 2 + 0.006f, 0); bc.size = V(Mathf.Abs(dir.x) > 0.5f ? w : 0.052f, y - 0.012f, Mathf.Abs(dir.z) > 0.5f ? w : 0.052f);
            var o = new GameObject($"Door open {leaves}").transform; o.SetParent(g, false); o.localPosition = h; o.localRotation = Yaw(Mathf.DeltaAngle(shut, open)); leaves++;
        }

        // ------------------------------------------------------------------ strings of lights (all of an area in one mesh: MapFairy.shader)
        static readonly Dictionary<string, MB> bulbs = new();
        static readonly Color[] Party = { new(1f, 0.12f, 0.08f), new(1f, 0.62f, 0.12f), new(0.10f, 0.85f, 0.22f), new(0.16f, 0.36f, 1f), new(1f, 0.20f, 0.62f) };
        // (182, owner: "Some lights still float"): what was drawn at the origin and then turned to its place (a hearth's garland and candles, the sleigh, a stall's lantern) left its lights
        // at the origin: 120 of them hung over the street and before the lodge. They are tied to the mesh they belong to now (inTo) and go with its Turn. Check: TempLights.Run
        static MB inTo; static readonly List<(MB m, int v, string area, int b)> tied = new();
        static void TurnBulbs(MB m, int from, Vector3 at, Quaternion q, float scale) { if (tied.Count == 0) return; var (a, y) = Pl; foreach (var t in tied) if (t.m == m && t.v > from) { var bv = bulbs[t.area].V; for (int i = 0; i < 4; i++) bv[t.b + i] = W0(q * (Yaw(-y) * (bv[t.b + i] - a) * scale) + at); } }
        static void Bulb(string area, Vector3 p, Color c, float size) { if (!bulbs.TryGetValue(area, out var mb)) bulbs[area] = mb = new MB(K); if (inTo != null) tied.Add((inTo, inTo.V.Count, area, mb.V.Count)); p = W0(p); float n = R(); var tr = mb.Sub(fairy); int o = mb.V.Count; foreach (var (x, y) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) }) { mb.V.Add(p); mb.N.Add(V(size, n, 0)); mb.U.Add(V2(x, y)); mb.C.Add(c); } foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) tr.Add(o + i); }
        /// <summary>A string of lights from a to b, hanging `sag` m in its middle, a bulb every `every` m: party colours or all `one`.</summary>
        // (181, owner: "Ornaments/lights around the map float"): a string given no wire gets one of its own (unless it lies in a garland: bare), and each end is led on to what it hangs from (Fairies)
        static readonly Dictionary<string, MB> looseWire = new(); static readonly List<(string area, Vector3 at, Vector3 outw)> wireEnds = new();
        static MB Loose(string area) { if (!looseWire.TryGetValue(area, out var m)) looseWire[area] = m = new MB(K); return m; }
        static void Lights1(string area, MB wire, Vector3 a, Vector3 b, float sag, float every = 0.28f, Color? one = null, float size = 0.085f, bool bare = false)
        {
            if (!bare) { wireEnds.Add((area, W0(a), (W0(a) - W0(b)).normalized)); wireEnds.Add((area, W0(b), (W0(b) - W0(a)).normalized)); if (wire == null) { var lw = Loose(area); var q9 = new Vector3[sag > 0.05f ? 9 : 3]; for (int i = 0; i < q9.Length; i++) { float t = i / (q9.Length - 1f); q9[i] = W0(Vector3.Lerp(a, b, t) - V(0, sag * 4f * t * (1f - t), 0)); } lw.Tube(black, q9, 0.004f, 4); } }
            float len = (b - a).magnitude; int n = Mathf.Max(2, Mathf.RoundToInt(len / every)); var pts = new Vector3[Mathf.Max(3, sag > 0.05f ? 9 : 3)]; Vector3 P(float t) => Vector3.Lerp(a, b, t) - V(0, sag * 4f * t * (1f - t), 0); for (int i = 0; i < pts.Length; i++) pts[i] = P(i / (pts.Length - 1f)); wire?.Tube(black, pts, 0.004f, 4); int c0 = rng.Next(5); for (int i = 0; i < n; i++) Bulb(area, P((i + 0.5f) / n) - V(0, 0.022f, 0), one ?? Party[(i + c0) % 5], size);
        }
        // an end that hangs in the air: the nearest thing out, up or beside it, and the wire led there
        static void NailWires()
        {
            Physics.SyncTransforms(); int free = 0, led = 0; var sb = new System.Text.StringBuilder();
            foreach (var (area, at, outw) in wireEnds)
            {
                if (Physics.CheckSphere(at, 0.07f)) continue; Vector3 flat = V(outw.x, 0, outw.z).normalized, side = Vector3.Cross(Up, flat); float best = 2.2f; Vector3 to = at; bool got = false;
                foreach (var d in new[] { flat, outw, Up, (flat + Up).normalized, (flat - Up * 0.6f).normalized, side, -side, (Up + side).normalized, (Up - side).normalized, -Up }) if (Physics.Raycast(at, d, out var h, best)) { best = h.distance; to = h.point; got = true; }
                if (got) { Loose(area).Tube(black, new[] { at, to }, 0.004f, 4); led++; } else { free++; sb.Append($" {area} {at};"); }
            }
            foreach (var (area, m) in looseWire) { var c = Vector3.zero; foreach (var v in m.V) c += v; c /= Mathf.Max(1, m.V.Count); K.Put("Light wires " + area, m, c, K.Root, MapKit.Col.None, 0.1f, shadows: false, baked: false, ambient: Amb); }
            Debug.Log($"MAP: {wireEnds.Count} ends of strings of lights: {led} led on to what is near, {free} still free:{sb}");
        }
        // flames: each a quad that turns to the eye (MapFlame.shader), all of a fire in one mesh. "Hearth flames"
        static void Flames(Transform g, IEnumerable<(Vector3 p, float w, float h)> fl)
        {
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var us = new List<Vector2>(); var ts = new List<int>(); var mid = Vector3.zero; int n = 0;
            foreach (var (p, w, h) in fl) { mid += p; n++; float s = R(); int o = vs.Count; foreach (var (x, y) in new[] { (-1f, 0f), (-1f, 1f), (1f, 1f), (1f, 0f) }) { vs.Add(p); ns.Add(V(w, h, s)); us.Add(V2(x, y)); } ts.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 }); }
            mid /= Mathf.Max(1, n); var m = new Mesh { name = "Flames" }; m.SetVertices(vs.Select(v => v - mid).ToList()); m.SetNormals(ns); m.SetUVs(0, us); m.SetTriangles(ts, 0); m.bounds = new Bounds(V(0, 0.5f, 0), V(2.2f, 2f, 2.2f)); K.Save(m);
            var go = new GameObject("Hearth flames"); go.transform.SetParent(g, false); go.transform.localPosition = mid; go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = flameS; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        static void Fairies()
        {
            foreach (var (area, mb) in bulbs)
            {
                var c = Vector3.zero; foreach (var v in mb.V) c += v; c /= mb.V.Count; var m = new Mesh { name = "Lights " + area }; if (mb.V.Count > 60000) m.indexFormat = IndexFormat.UInt32; m.SetVertices(mb.V.Select(v => v - c).ToList()); m.SetNormals(mb.N); m.SetUVs(0, mb.U); m.SetColors(mb.C); m.SetTriangles(mb.TrisOf(0), 0); m.RecalculateBounds(); K.Save(m);
                var go = new GameObject("Fairy lights " + area); go.transform.SetParent(K.Root, false); go.transform.position = c; go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = fairy; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            Debug.Log($"MAP: {bulbs.Values.Sum(b => b.V.Count) / 4} small lights in {bulbs.Count} strings' meshes");
        }

        // ------------------------------------------------------------------ the ground
        static float N(float x, float z, int s) => MapTex.Noise(x, z, 0, 0, s);
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        // trodden and driven: rectangles, and ways as lines with a width
        static readonly (float x0, float z0, float x1, float z1)[] Flat = { (-5.4f, -33f, 5.4f, 4f), (-30.5f, -32.4f, 34.5f, -23.8f), (-14.2f, 2.4f, 14.2f, 20.8f), (18f, -19f, 32f, -3.4f), (22.8f, -1.6f, 33.2f, 7.2f), (-25.5f, 113.9f, 33.5f, 121.2f), (-17f, 7.4f, -13f, 11.4f), (-29f, -6.6f, -18.4f, 3.4f), (4.8f, -11.2f, 17f, -8.8f), (-17f, -11.2f, -4.8f, -8.8f) };
        static readonly (Vector2 a, Vector2 b, float w)[] Ways = { (new(13f, 8f), new(19f, 4.4f), 1.9f), (new(19f, 4.4f), new(25f, 2f), 1.9f), (new(16f, -10f), new(19f, -10f), 1.7f), (new(25f, -4f), new(26f, 0f), 1.8f), (new(-16f, -10f), new(-23.6f, -12f), 1.2f), (new(-23f, -11.4f), new(-23f, -5f), 1.2f), (new(-23f, 2f), new(-23.4f, 5.6f), 1.1f), (new(24.6f, -20f), new(24.6f, -24f), 2.2f), (new(-23.4f, -15f), new(-22.6f, -24f), 1.1f),
            (new(-15.6f, 20f), new(-8f, 18f), 1.7f), (new(15.6f, 20f), new(8f, 18f), 1.7f), (new(-6.8f, 20f), new(-6.8f, 33.5f), 1.2f), (new(6.8f, 20f), new(6.8f, 33.5f), 1.2f), (new(-17.8f, 121f), new(-17.8f, 143f), 1.1f), (new(17.8f, 121f), new(17.8f, 143f), 1.1f), (new(-17f, 143.6f), new(17f, 143.6f), 1.2f) };
        internal static readonly Vector2 PondC = new(-25f, 11.5f), PondR = new(7.5f, 6.5f); internal const float IceY = -0.12f;
        internal static float PondE(float x, float z) { float a = (x - PondC.x) / PondR.x, b = (z - PondC.y) / PondR.y, an = Mathf.Atan2(b, a); return Mathf.Sqrt(a * a + b * b) / (1f + 0.055f * Mathf.Sin(an * 3f + 0.6f) + 0.035f * Mathf.Sin(an * 5f + 2f)); }

        static float ClearAt(float x, float z)
        {
            float best = 9f; foreach (var (x0, z0, x1, z1) in Flat) { float ox = Mathf.Max(x0 - x, x - x1), oz = Mathf.Max(z0 - z, z - z1); if (ox > 9f || oz > 9f) continue; best = Mathf.Min(best, ox > 0 && oz > 0 ? Mathf.Sqrt(ox * ox + oz * oz) : Mathf.Max(ox, oz)); }
            var p = new Vector2(x, z); foreach (var (a, b, w) in Ways) { var d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude); best = Mathf.Min(best, (p - (a + d * t)).magnitude - w); }
            if (z > 17f && z < 118f) best = Mathf.Min(best, Mathf.Max(Mathf.Abs(x - PisteX(z)) - PisteW(z), 19f - z));      // (the piste: groomed)
            return best + 0.45f * (N(x * 0.9f, z * 0.9f, 611) - 0.5f);                  // < 0: trodden; else how far from it (m)
        }
        internal static readonly (float x0, float z0, float x1, float z1)[] Houses0 = { (-16f, -20f, -6f, -11f), (-16f, -9f, -6f, 1f), (6f, -20f, 16f, -11f), (6f, -9f, 16f, 1f), (-16f, 17.4f + TZ, 16f, 38.3f + TZ), (-30.2f, -15.2f, -23.8f, -9.2f), (-21.6f, 21.4f, -9.6f, 32.4f), (9.6f, 21.4f, 21.6f, 32.4f), (-19f, -41f, -10f, -33f), (-4.5f, -41f, 4.5f, -33f), (9f, -41f, 18f, -33f), (-31.6f, -41f, -22.6f, -33f), (24.2f, -42.4f, 31.4f, -31.5f), (26.3f, -31.6f, 29.3f, -28.95f) };
        static float InHouse(float x, float z) { float best = 9f; foreach (var (x0, z0, x1, z1) in Houses0) best = Mathf.Min(best, Mathf.Max(Mathf.Max(x0 - x, x - x1), Mathf.Max(z0 - z, z - z1))); return best; }
        // (182, owner: "some parts where it originally was modeled arent our new snow, just a layer of our new snow is over it"): heaps, drifts and moguls are part of the ground now,
        // soft like it (they were solid lumps standing in it). k: how much of its height is loose (183)
        static (float x, float z, float rx, float rz, float yaw, float h, float k)[] lumps;
        static (float x, float z, float rx, float rz, float yaw, float h, float k)[] Lumps()
        {
            if (lumps != null) return lumps; var l = new List<(float, float, float, float, float, float, float)>();
            foreach (var ex in new[] { WX0 + 1.7f, WX1 - 1.7f }) foreach (var z in new[] { -31f, -28f, -25f }) l.Add((ex, z, 1.5f, 2.5f, 0f, z == -28f ? 0.75f : 0.60f, 0.93f));       // the lane's ends
            l.Add((TreeAt.x, TreeAt.z, 2.95f, 2.95f, 0f, 0.40f, 0.85f));                                                                                    // round the big tree, under the presents
            foreach (var (cx, cz, yaw) in Cars) { var q = V(cx, 0, cz) + Yaw(yaw) * V(-1.15f, 0, 0.4f); l.Add((q.x, q.z, 0.75f, 2.2f, yaw, 0.44f, 0.93f)); }     // beside the snowed-in cars
            foreach (var (dx, z) in new[] { (2.8f, 93f), (-3.6f, 83f), (3.4f, 73f), (-2.6f, 62f), (1.6f, 50f) }) l.Add((PisteX(z) + dx, z, 2.2f, 1.5f, 0f, 0.58f, 0.50f));         // ramps on the piste the falling skip on
            l.Add((31f, -18.4f, 2.5f, 2.0f, 0f, 1.35f, 0.68f));                                                                                              // ploughed up in the yard
            return lumps = l.ToArray();
        }
        internal static readonly (float x, float z, float yaw)[] Cars = { (-20.4f, -31.0f, 84f), (7.2f, -31.2f, 93f) };
        static float LumpAt(float x, float z, out float soft)
        {
            float y = 0f; soft = 0f; foreach (var l in Lumps()) { float dx = x - l.x, dz = z - l.z, far = Mathf.Max(l.rx, l.rz); if (Mathf.Abs(dx) > far || Mathf.Abs(dz) > far) continue; float a = l.yaw * Mathf.Deg2Rad, u = (dx * Mathf.Cos(a) - dz * Mathf.Sin(a)) / l.rx, v = (dx * Mathf.Sin(a) + dz * Mathf.Cos(a)) / l.rz, r2 = u * u + v * v; if (r2 >= 1f) continue; float s = 1f - r2; s = l.rx > 2.8f ? s : s * (0.35f + 0.65f * Smooth(0f, 0.75f, s)); float hl = l.h * s * (l.rx > 2.8f ? 1f : 0.88f + 0.24f * N(x * 1.7f, z * 1.7f, 641)); y = Mathf.Max(y, hl); soft = Mathf.Max(soft, l.k * hl); }
            return y;
        }
        internal static float Hgt(float x, float z) => Hgt0(x, z) + LumpAt(x, z, out _);
        static float Hgt0(float x, float z)
        {
            float cl = ClearAt(x, z), y = Loose(x, z, cl, out _), ih = InHouse(x, z);
            float e = PondE(x, z); if (e < 1.35f) y = Mathf.Lerp(-0.06f, y, Smooth(1.0f, 1.35f, e)); if (e < 1f) y = Mathf.Lerp(-2.3f, -0.10f, Smooth(0.72f, 1f, e));
            float hill = MountH(x, z); if (hill > 0f) { float k = Mathf.Clamp01(hill); y = y + hill + (0.55f * (N(x * 0.30f, z * 0.30f, 615) - 0.5f) + 0.22f * (N(x * 0.9f, z * 0.9f, 616) - 0.5f)) * k * Smooth(-0.6f, 2.5f, cl) * Smooth(-0.2f, 1.5f, ih); }
            if (x < -9f && z > 20f && z < 121f) { float rd = RunD(x, z, out float ry); if (rd < 3.4f) y = Mathf.Lerp(Mathf.Min(y, ry - 0.60f), y, Smooth(2.05f, 3.4f, rd)); }      // (under the sled run)
            float off = Mathf.Max(Mathf.Max(WX0 - x, x - WX1), Mathf.Max(WZ0 - z, z - WZ1)); if (off > -1.5f) { float k = Smooth(-1.5f, 26f, off); float up = Smooth(26f, 80f, z); y += k * Mathf.Lerp(4.2f + 5f * N(x * 0.03f + 7f, z * 0.03f, 617), 5f * (N(x * 0.05f + 7f, z * 0.05f, 618) - 0.5f), up) * (z < WZ0 && Mathf.Abs(x) < 9f ? Smooth(4f, 9f, Mathf.Abs(x)) : 1f); }
            return y;
        }
        // (183) the snow as it fell and was ploughed over the level ground (flat): what of it stands higher is all loose
        static float Loose(float x, float z, float cl, out float flat)
        {
            float open = 0.34f + 0.26f * (N(x * 0.22f, z * 0.22f, 601) - 0.5f) + 0.07f * (N(x * 1.1f, z * 1.1f, 603) - 0.5f); flat = 0.035f * (N(x * 0.6f, z * 0.6f, 605) - 0.5f) + 0.018f * (N(x * 2.6f, z * 2.6f, 607) - 0.5f);
            float bank = 0.30f * Mathf.Exp(-Mathf.Pow((cl - 0.85f) / 0.42f, 2f)) * (0.5f + N(x * 0.8f, z * 0.8f, 609)), y = Mathf.Lerp(flat, open, Smooth(-0.05f, 0.75f, cl)) + bank;
            float ih = InHouse(x, z); if (ih < 1.2f) y = Mathf.Lerp(Mathf.Min(y, cl < 0.2f ? flat : 0.30f + 0.1f * N(x * 1.3f, z * 1.3f, 613)), y, Smooth(0f, 1.2f, ih)); if (ih < -0.05f) y = -0.06f;
            return y;
        }
        // (181) real snow: how deep it lies on the hard ground under it (m). Trodden places a hand's breadth of a few cm, else up to ~30 cm; none by the houses, in the pond, under the sled run.
        // What moves goes through the snow's own surface down to the hard one ("Hard snow", below), rays and blood meet the surface (FlowCore.Snow.Deep.cs)
        internal static float Deep(float x, float z)
        {
            // (183, owner: "the snow where the map previously had it raised up is still its own model": only its top 25 cm gave way, and nothing beside the houses) all that stands over the level
            // ground is loose now, right up to the walls
            float ih = InHouse(x, z); if (ih < 0f) return 0f;
            float cl = ClearAt(x, z), y = Loose(x, z, cl, out float flat), d = Mathf.Lerp(0.045f, 0.075f, Smooth(-0.10f, 0.85f, cl)) * Smooth(0.02f, 0.55f, ih) + 0.94f * Mathf.Max(0f, y - flat); d *= Smooth(1.02f, 1.33f, PondE(x, z));
            if (x < -9f && z > 20f && z < 121f) { float rd = RunD(x, z, out _); if (rd < 3.6f) d *= Smooth(2.2f, 3.6f, rd); } if (z > 119f && z < 124.5f && Mathf.Abs(x) < 17.5f) d = Mathf.Min(d, 0.045f * Smooth(0.02f, 0.4f, ih));
            LumpAt(x, z, out float soft); d += soft;
            return Mathf.Clamp(d, 0f, 1f);
        }
        const float DeepX0 = -33.5f, DeepZ0 = -45f, DeepStep = 0.25f; const int DeepNx = 288, DeepNz = 772;
        /// <summary>dist/maps/sanguine_snow.deep: the surface's height and the depth under it, every 25 cm (int nx, nz, float x0, z0, step, then two floats a place, x first)</summary>
        static void WriteDeep()
        {
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../dist/maps/sanguine_snow.deep")); using var w = new System.IO.BinaryWriter(System.IO.File.Create(path)); w.Write(DeepNx); w.Write(DeepNz); w.Write(DeepX0); w.Write(DeepZ0); w.Write(DeepStep); float most = 0, sum = 0;
            for (int j = 0; j < DeepNz; j++) for (int i = 0; i < DeepNx; i++) { float x = DeepX0 + i * DeepStep, z = DeepZ0 + j * DeepStep, d = Deep(x, z); w.Write(Hgt(x, z)); w.Write(d); most = Mathf.Max(most, d); sum += d; }
            Debug.Log($"MAP: the snow's depth written: {DeepNx} x {DeepNz} places, at most {most:0.00} m, {sum / (DeepNx * DeepNz):0.00} on average");
        }
        static Color GroundLook(float x, float z)
        {
            float cl = ClearAt(x, z), pack = 1f - Smooth(-0.25f, 0.35f, cl); if (InHouse(x, z) < 0.5f) pack = Mathf.Max(pack, 0.3f);
            // the groomer's way: its two tracks up the street, round the tree and down again
            float gw = GroomD(x, z, out float side), tr = Mathf.Exp(-Mathf.Pow((Mathf.Abs(side) - 1.0f) / 0.42f, 2f)) * (gw < 2.2f ? 1f : 0f), feet = Smooth(0.52f, 0.72f, N(x * 0.7f, z * 0.7f, 621));
            if (PondE(x, z) < 0.99f) return new Color(1f, 0f, 1f, 1f);      // (181: the pond's bed: gravel, seen through the water)
            float grit = pack * (0.40f * feet + 0.30f * tr) * Smooth(0.25f, 0.6f, N(x * 0.33f, z * 0.33f, 623)); if (Mathf.Abs(x) > 6f || z > 4f) grit *= 0.55f; if (x > 17f) grit = Mathf.Max(grit, 0.42f * pack * feet);
            float glaze = pack * Smooth(0.62f, 0.80f, N(x * 0.27f, z * 0.27f, 625)) * 0.8f * (1f - Smooth(20f, 34f, z)); float e = PondE(x, z); if (e < 1.12f) { glaze = Mathf.Max(glaze, 0.8f * (1f - Smooth(0.98f, 1.12f, e))); } return new Color(Mathf.Clamp01(pack), Mathf.Clamp01(glaze), Mathf.Clamp01(grit), 1f);
        }
        static void Ground()
        {
            // the town and its square finely (0.36 m a step), the mountain coarser: that part is slippery (what falls on it slides on down)
            var g = Group("Ground"); const int n = 28; float w = WX1 - WX0 + 1f, x0 = WX0 - 0.5f, z0 = WZ0 - 0.5f, zm = 34f, d1 = zm - z0, d2 = WZ1 + 0.5f - zm; const int cx = 7, c1 = 8, c2 = 9, cx2 = 6;
            for (int i = 0; i < cx; i++) for (int k = 0; k < c1; k++) Patch(g, $"Ground {i},{k}", x0 + w * i / cx, z0 + d1 * k / c1, w / cx, d1 / c1, n, n, true, 0.42f);
            for (int i = 0; i < cx2; i++) for (int k = 0; k < c2; k++) Patch(g, $"Slope {i},{k}", x0 + w * i / cx2, zm + d2 * k / c2, w / cx2, d2 / c2, 24, 26, true, 0.24f, Slippery());
            // the land beyond, coarse: a ring of patches
            float X0 = x0, X1 = x0 + w, Z0 = z0, Z1 = WZ1 + 0.5f; const float F = 95f;
            for (int i = 0; i < 4; i++) { float a = Mathf.Lerp(X0 - F, X1 + F, i / 4f), b = (X1 - X0 + 2 * F) / 4f; Patch(g, "Land S", a, Z0 - F, b, F, 24, 28, false, 0.12f); Patch(g, "Land N", a, Z1, b, F, 30, 34, false, 0.12f); } for (int i = 0; i < 3; i++) { float a = Mathf.Lerp(Z0, Z1, i / 3f), b = (Z1 - Z0) / 3f; Patch(g, "Land W", X0 - F, a, F, b, 28, 22, false, 0.20f); Patch(g, "Land E", X1, a, F, b, 28, 22, false, 0.20f); }
        }
        static void Patch(Transform g, string name, float ox, float oz, float w, float d, int nx, int nz, bool solid, float lm, PhysicsMaterial slip = null)
        {
            var c = V(ox + w / 2, 0, oz + d / 2); float sx = w / nx, sz = d / nz; var vs = new List<Vector3>(); var ns = new List<Vector3>(); var u0 = new List<Vector2>(); var u1 = new List<Vector2>(); var cs = new List<Color>(); var ts = new List<int>();
            for (int a = 0; a <= nx; a++) for (int b = 0; b <= nz; b++)
            {
                float x = ox + a * sx, z = oz + b * sz, y = Hgt(x, z), e = solid ? 0.15f : 1.2f; vs.Add(V(x, y, z) - c); ns.Add(V(Hgt(x - e, z) - Hgt(x + e, z), 2 * e, Hgt(x, z - e) - Hgt(x, z + e)).normalized); u0.Add(V2(x, z)); u1.Add(V2(0.004f + 0.992f * a / nx, 0.004f + 0.992f * b / nz)); { var gl = solid ? GroundLook(x, z) : new Color(0, 0, 0, 0); gl.a = solid ? Mathf.Clamp01(Deep(x, z)) : 0f; cs.Add(gl); }
                if (a < nx && b < nz) { int p = a * (nz + 1) + b; ts.AddRange(new[] { p, p + 1, p + nz + 2, p, p + nz + 2, p + nz + 1 }); }
            }
            var m = new Mesh { name = name }; m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetColors(cs); m.SetTriangles(ts, 0); m.RecalculateBounds(); m.RecalculateTangents(); K.Save(m);
            var go = new GameObject(name); go.transform.SetParent(g, false); go.transform.position = c; go.AddComponent<MeshFilter>().sharedMesh = m; if (solid) { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m; if (slip != null) mc.sharedMaterial = slip;
                // the hard ground under it: what he and the player really stand on
                var hm = new Mesh { name = "Hard " + name }; var hv = new List<Vector3>(vs); for (int i = 0; i < hv.Count; i++) hv[i] -= V(0, Deep(hv[i].x + c.x, hv[i].z + c.z), 0); hm.SetVertices(hv); hm.SetTriangles(ts, 0); hm.RecalculateNormals(); hm.RecalculateBounds(); K.Save(hm);
                var hg = new GameObject("Hard snow " + name); hg.transform.SetParent(g, false); hg.transform.position = c; var hc = hg.AddComponent<MeshCollider>(); hc.sharedMesh = hm; if (slip != null) hc.sharedMaterial = slip; }
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = snowG; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true; GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic); mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = lm; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // ------------------------------------------------------------------ the groomer's way (a closed line; the game side gets it as "Groom N")
        static Vector2[] groom;
        static Vector2[] Groom()
        {
            if (groom != null) return groom;
            // up the street, round the tree's east side, on up the piste, round, down past its west side and back down the street to the crossing (179)
            var k = new Vector2[] { new(1.75f, -20f), new(1.75f, -11f), new(1.75f, -2f), new(2.7f, 4.2f), new(5.3f, 8.4f), new(5.3f, 12.6f), new(4.4f, 18f), new(4.2f, 28f), new(5.0f, 40f), new(5.4f, 52f), new(3.9f, 60.5f), new(0f, 63.5f), new(-3.9f, 60.5f), new(-5.4f, 52f), new(-5.0f, 40f), new(-4.2f, 28f), new(-4.4f, 18f), new(-5.3f, 12.6f), new(-5.3f, 8.4f), new(-2.7f, 4.2f), new(-1.75f, -2f), new(-1.75f, -11f), new(-1.75f, -20f), new(-2.9f, -25.6f), new(0f, -28.9f), new(2.9f, -25.6f) };
            var f = new List<Vector2>(); for (int i = 0; i < k.Length; i++) { var a = k[(i + k.Length - 1) % k.Length]; var b = k[i]; var c = k[(i + 1) % k.Length]; var d = k[(i + 2) % k.Length]; for (int j = 0; j < 24; j++) { float t = j / 24f; f.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t)); } }
            var l = new List<Vector2> { f[0] }; foreach (var p in f) if ((p - l[^1]).magnitude > 1.35f && (p - l[0]).magnitude > (l.Count > 5 ? 0.9f : 0f)) l.Add(p); return groom = l.ToArray();
        }
        static float GroomD(float x, float z, out float side)
        {
            if (Mathf.Abs(x) > 9f || z > 68f || z < -33f) { side = 99f; return 99f; }
            float best = 99f; side = 99f; var g = Groom(); var p = new Vector2(x, z);
            for (int i = 0; i < g.Length; i++) { var a = g[i]; var d = g[(i + 1) % g.Length] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude); var q = p - (a + d * t); float l = q.magnitude; if (l < best) { best = l; side = Mathf.Sign(d.x * q.y - d.y * q.x) * l; } }
            return best;
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            snowG = K.New("SnowGround", Shader.Find("Hidden/CarlFlow/MapSnow")); K.SetTex(snowG, "_MainTex", "Snow", "_Color"); K.SetTex(snowG, "_BumpMap", "Snow", "_NormalGL"); K.SetTex(snowG, "_Main2", "Gravel043", "_Color"); snowG.SetColor("_Color", new Color(0.86f, 0.90f, 0.97f)); snowG.SetColor("_HighTint", new Color(1.12f, 1.085f, 0.88f, 1f)); snowG.SetVector("_HighY", new Vector4(20f, 40f, 0f, 0f)); snowG.SetColor("_Color2", new Color(0.62f, 0.60f, 0.60f)); snowG.SetColor("_SkyRefl", new Color(0.035f, 0.065f, 0.165f)); { var rl = V2(ToSun.x, ToSun.z).normalized; snowG.SetVector("_Relief", new Vector4(rl.x, rl.y, 0.8f, 0f)); } snowG.SetVector("_Scales", new Vector4(0.62f, 0.55f, 1f, 0));
            snowM = K.Surface("Snow", 1.6f, new Color(0.86f, 0.90f, 0.97f), 0.4f, 1f, bump: 0.9f); snowDirty = K.Surface("Snow", 1.6f, new Color(0.62f, 0.63f, 0.66f), 0.4f, 1f, key: "SnowDirty");
            log = K.Surface("Log", 1.2f, bump: 1.0f); logDark = K.Surface("Log", 1.2f, new Color(0.52f, 0.46f, 0.42f), key: "LogDark"); timber = K.Surface("Log", 1.2f, new Color(0.44f, 0.36f, 0.31f), 0.1f, 1f, key: "Timber");
            floorB = K.Surface("Floor", 10f / 7f, big: true); floorDark = K.Surface("Floor", 10f / 7f, new Color(0.62f, 0.55f, 0.50f), key: "FloorDark", big: true);
            boards = K.Surface("BoardsV", 1.12f, new Color(0.62f, 0.44f, 0.29f)); Material Bd(string k, float r, float g, float b) => K.Surface("BoardsV", 1.12f, new Color(r, g, b), key: "Boards" + k); boardRed = Bd("Red", 0.52f, 0.075f, 0.06f); boardBlue = Bd("Blue", 0.13f, 0.25f, 0.36f); boardGreen = Bd("Green", 0.10f, 0.25f, 0.17f); boardCream = Bd("Cream", 0.86f, 0.77f, 0.60f); boardWhite = Bd("White", 0.92f, 0.90f, 0.86f);
            stone = K.Surface("Stone", 2f, bump: 1f, big: true); plaster = K.Surface("Roller", 1f, new Color(0.88f, 0.84f, 0.76f)); plasterWarm = K.Surface("Roller", 1f, new Color(0.80f, 0.62f, 0.42f), key: "PlasterWarm"); ice = K.Surface("Ice", 4f, r1: 0.9f, big: true); knit = K.Surface("Knit", 0.6f); plaid = K.Surface("Plaid", 0.4f); rug = K.Surface("Rug", 2f); rugG = K.Surface("Rug", 2.6f, new Color(0.55f, 0.78f, 0.62f), key: "RugG"); carpetR = K.Surface("Carpet", 0.6f, new Color(0.34f, 0.07f, 0.07f)); linen = K.Surface("Linen", 1f);
            oak = K.Surface("Oak", 1.2f, new Color(0.86f, 0.70f, 0.52f)); oakDark = K.Surface("Oak", 1.2f, new Color(0.42f, 0.27f, 0.18f), key: "OakDark"); brick = K.Surface("Bricks105", 1.6f); tileW = K.Surface("WallTile", 1.2f); tileF = K.Surface("Tiles140", 1.6f, new Color(0.7f, 0.66f, 0.6f)); concrete = K.Surface("Concrete046", 2f, new Color(0.72f, 0.72f, 0.74f)); asphaltG = K.Surface("Asphalt031", 3f);
            for (int i = 0; i < 4; i++) wrap[i] = K.Surface("Wrap" + i, 0.5f);
            iron = K.Plain("sn_iron", new Color(0.055f, 0.055f, 0.06f), 0.42f, 0.55f); steel = K.Surface("Metal009", 1f, new Color(0.72f, 0.73f, 0.75f)); steelDark = K.Plain("sn_steeld", new Color(0.16f, 0.165f, 0.175f), 0.5f, 0.7f); chrome = K.Plain("sn_chrome", new Color(0.72f, 0.73f, 0.75f), 0.86f, 1f); brass = K.Plain("sn_brass", new Color(0.78f, 0.56f, 0.24f), 0.74f, 1f); copper = K.Plain("sn_copper", new Color(0.80f, 0.42f, 0.25f), 0.70f, 1f); rubber = K.Plain("sn_rubber", new Color(0.03f, 0.03f, 0.032f), 0.25f);
            Material P(string k, float r, float g, float b, float s = 0.35f, float mt = 0f) => K.Plain("sn_" + k, new Color(r, g, b), s, mt);
            black = P("black", 0.03f, 0.03f, 0.032f); white = P("white", 0.88f, 0.87f, 0.84f); cream = P("cream", 0.86f, 0.78f, 0.62f); redP = P("red", 0.60f, 0.045f, 0.04f, 0.6f); greenP = P("green", 0.05f, 0.26f, 0.12f, 0.5f); yellowP = P("yellow", 0.86f, 0.62f, 0.10f, 0.5f); blueP = P("blue", 0.08f, 0.20f, 0.46f, 0.55f); orangeP = P("orange", 0.86f, 0.30f, 0.04f, 0.5f); leather = P("leather", 0.24f, 0.10f, 0.05f, 0.45f); leatherG = P("leatherg", 0.07f, 0.13f, 0.09f, 0.45f); wax = P("wax", 0.90f, 0.86f, 0.74f, 0.5f);
            glass = K.GlassMat("SnGlass", new Color(0.75f, 0.85f, 0.95f, 0.10f)); glassFix = K.GlassMat("SnGlassFix", new Color(0.75f, 0.85f, 0.95f, 0.10f), 0.35f); frost = Sg("frost", 0f, 0f, 0.2f);
            fir = K.Surface("Fir", 1f, cutout: 0.4f, bump: 0.7f); firDark = K.Surface("Fir", 1f, new Color(0.55f, 0.62f, 0.60f), cutout: 0.4f, key: "FirDark"); bark = P("bark", 0.085f, 0.06f, 0.045f, 0.1f); needles = P("needles", 0.045f, 0.12f, 0.055f, 0.15f); leafG = P("leaf", 0.03f, 0.18f, 0.07f, 0.5f); wreathBow = P("bow", 0.62f, 0.03f, 0.04f, 0.55f);
            gold = P("gold", 0.86f, 0.62f, 0.22f, 0.78f, 1f); silver = P("silver", 0.80f, 0.82f, 0.86f, 0.82f, 1f); bauble[0] = P("bbr", 0.72f, 0.02f, 0.03f, 0.88f, 0.55f); bauble[1] = gold; bauble[2] = P("bbg", 0.03f, 0.36f, 0.12f, 0.88f, 0.5f); bauble[3] = P("bbb", 0.05f, 0.16f, 0.62f, 0.88f, 0.55f); bauble[4] = silver; ribbons[0] = gold; ribbons[1] = wreathBow; ribbons[2] = silver; ribbons[3] = greenP;
            Material G(string k, float r, float g, float b, float e, bool bk = true) => K.Glow("sn_g" + k, new Color(Mathf.Min(1, r), Mathf.Min(1, g), Mathf.Min(1, b)) * 0.6f, new Color(r * e, g * e, b * e), bk); flameM = G("flame", 1f, 0.52f, 0.14f, 2.6f, false); emberM = G("ember", 1f, 0.24f, 0.05f, 1.7f); winWarm = G("winw", 1f, 0.66f, 0.30f, 0.95f, false); winWarm2 = G("winw2", 1f, 0.72f, 0.40f, 0.55f, false); winCold = P("winc", 0.05f, 0.07f, 0.11f, 0.85f); lanternG = G("lantern", 1f, 0.72f, 0.36f, 1.7f, false); bulbM = G("bulb", 1f, 0.80f, 0.52f, 2.0f, false);
            ashM = P("ash", 0.16f, 0.15f, 0.15f, 0.05f); water = K.New("PondWater", Shader.Find("Hidden/CarlFlow/MapGlass")); water.SetColor("_Color", new Color(0.035f, 0.17f, 0.23f, 0.50f)); water.SetFloat("_Smooth", 0.94f); water.SetFloat("_SmudgeK", 0f); water.renderQueue = 2990; flameS = K.New("Flames", Shader.Find("Hidden/CarlFlow/MapFlame")); fairy = K.New("Fairy", Shader.Find("Hidden/CarlFlow/MapFairy")); airWarm = K.Air("sn_warm", new Color(0.20f, 0.13f, 0.065f)); air = K.Air("sn_cool", new Color(0.08f, 0.10f, 0.14f));
            farM = P("far", 0.028f, 0.042f, 0.060f, 0f); farSnow = P("farsnow", 0.095f, 0.125f, 0.190f, 0f); breadM = P("bread", 0.62f, 0.34f, 0.13f, 0.3f); crust = P("crust", 0.42f, 0.20f, 0.07f, 0.35f); icing = P("icing", 0.93f, 0.90f, 0.88f, 0.55f); choc = P("choc", 0.12f, 0.05f, 0.03f, 0.5f); gingerM = P("ginger", 0.48f, 0.24f, 0.09f, 0.2f); ham = P("ham", 0.60f, 0.22f, 0.16f, 0.5f); wine = P("wine", 0.05f, 0.09f, 0.05f, 0.85f); beer = P("beer", 0.66f, 0.34f, 0.06f, 0.8f); ropeM = P("rope", 0.46f, 0.36f, 0.22f, 0.1f); paper = P("paper", 0.84f, 0.80f, 0.70f, 0.2f);
            hatRed = K.Surface("Carpet", 0.3f, new Color(0.62f, 0.03f, 0.035f), key: "HatRed"); hatWhite = K.Surface("Carpet", 0.2f, new Color(0.95f, 0.94f, 0.92f), key: "HatWhite"); soot = K.DecalMat("sn_soot", new Color(0.02f, 0.018f, 0.016f), 0.8f);
            foreach (var m in new[] { snowM, snowDirty }) m.SetFloat("_OffU", -9f);
        }

        // ------------------------------------------------------------------ light, sky, air
        static void Atmosphere(Material sky, bool forBake)
        {
            RenderSettings.skybox = sky; RenderSettings.ambientMode = forBake ? AmbientMode.Skybox : AmbientMode.Flat; RenderSettings.ambientIntensity = 1f; if (!forBake) RenderSettings.ambientLight = FlatAmbient;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = FogK; RenderSettings.fogColor = Haze; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; RenderSettings.reflectionIntensity = 1f; RenderSettings.sun = null; if (forBake) DynamicGI.UpdateEnvironment();
        }
        static void Snowfall()
        {
            var m = K.New("Snowfall", Shader.Find("Hidden/CarlFlow/MapSnowfall")); (float x0, float z0, float x1, float z1, float y)[] h = { (-16.4f, -20.4f, -5.8f, 1.4f, 6.4f), (24.3f, -42.3f, 31.3f, -31.5f, 8.9f), (5.8f, -20.4f, 16.4f, 1.4f, 6.4f), (26.4f, -31.6f, 29.2f, -29.0f, 9f), (-16.6f, 17.2f + TZ, 16.6f, 38.8f + TZ, TOP + 9.6f), (-30.4f, -15.4f, -23.6f, -9.0f, 3.4f), (-22f, 21f, 22f, 33f, 6.6f), (-19.4f, -41.6f, 18.4f, -32.8f, 6.0f) };
            for (int i = 0; i < 8; i++) m.SetVector("_In" + i, new Vector4(h[i].x0, h[i].z0, h[i].x1, h[i].z1)); m.SetVector("_InY0", new Vector4(h[0].y, h[1].y, h[2].y, h[3].y)); m.SetVector("_InY1", new Vector4(h[4].y, h[5].y, h[6].y, h[7].y));
            const int n = 13000; var vs = new List<Vector3>(); var u = new List<Vector2>(); var a = new List<Vector2>(); var b = new List<Vector2>(); var t = new List<int>(); for (int i = 0; i < n; i++) { var at = V2(R(), R()); var mo = V2(R(), R()); int o = vs.Count; foreach (var (x, y) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) }) { vs.Add(V(x, y, 0)); u.Add(V2(x, y)); a.Add(at); b.Add(mo); } foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) t.Add(o + k); }
            var mesh = new Mesh { name = "Snowfall" }; mesh.SetVertices(vs); mesh.SetUVs(0, u); mesh.SetUVs(1, a); mesh.SetUVs(2, b); mesh.SetTriangles(t, 0); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 400f); K.Save(mesh);
            var go = new GameObject("Snowfall"); go.transform.SetParent(K.Root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        static (Vector3, Vector3, Vector3)[] ProbeBoxes()
        {
            var l = new List<(Vector3, Vector3, Vector3)>();
            void Bx3(float x0, float x1, float z0, float z1, float y0, float y1, float d, float dy) { float nx = Mathf.Max(1, Mathf.Round((x1 - x0) / d)), nz = Mathf.Max(1, Mathf.Round((z1 - z0) / d)), ny = Mathf.Max(1, Mathf.Round((y1 - y0) / dy)); l.Add((V(x0, y0, z0), V(x1, y1, z1), V((x1 - x0) / nx - 1e-4f, Mathf.Max(0.1f, (y1 - y0) / ny - 1e-4f), (z1 - z0) / nz - 1e-4f))); }
            void Rm(float f, float x0, float x1, float z0, float z1, float h, float d = 1.5f) => Bx3(x0 + 0.2f, x1 - 0.2f, z0 + 0.2f, z1 - 0.2f, f + 0.2f, f + h - 0.3f, d, 1.3f);
            foreach (var (x0, x1) in new[] { (-15.7f, -6.3f), (6.3f, 15.7f) }) foreach (var (z0, z1) in new[] { (-19.7f, -11.3f), (-8.7f, 0.7f) }) Rm(FT, x0, x1, z0, z1, 3.1f); Rm(0.45f, -29.8f, -24.2f, -14.8f, -9.6f, 2.3f, 1.4f);
            void Lr(float f, float x0, float x1, float z0, float z1, float h, float d = 1.5f) => Rm(TOP + f, x0, x1, z0 + TZ, z1 + TZ, h, d); Lr(FL, -HX, HX, LZ0, LZ1, HT, 1.8f); Lr(FL, -LX, -9.1f, LZ0, 29.2f, HR); Lr(FL, -LX, -9.1f, 29.4f, LZ1, HR); Lr(FL, 9.1f, LX, LZ0, 27.2f, HR); Lr(FL, 9.1f, LX, 27.4f, LZ1, HR); Lr(FU, -LX, -9.1f, LZ0, 29.2f, HU); Lr(FU, -LX, -9.1f, 29.4f, LZ1, HU); Lr(FU, 9.1f, LX, LZ0, 28.2f, HU); Lr(FU, 9.1f, LX, 28.4f, LZ1, HU);
            // (179) the town's new houses: town hall, store, the two cottages one can walk into
            foreach (var x in new[] { -15.6f, 15.6f }) Rm(FT, x - 5.7f, x + 5.7f, 21.9f, 32.3f, BH, 1.7f); foreach (var x in new[] { -14.5f, 13.5f }) Rm(FT, x - 4.2f, x + 4.2f, -40.9f, -33.5f, CH, 1.6f); Rm(FT, 24.7f, 30.9f, -41.9f, -31.9f, 5.2f, 1.7f); Rm(FT, 26.7f, 28.9f, -31.6f, -29.3f, 2.8f, 1.2f);
            // in the open: where it is trodden closely, elsewhere coarser; always from the ground up
            bool Porch(float x, float z) => z > 17.4f + TZ && z < 20f + TZ && Mathf.Abs(x) < 16f;
            void Open(float x0, float x1, float z0, float z1, float d) { int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / d)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / d)); for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++) { float x = Mathf.Lerp(x0, x1, i / (float)nx), z = Mathf.Lerp(z0, z1, j / (float)nz); if (InHouse(x, z) < 0.15f && !Porch(x, z)) continue; float y = PondE(x, z) < 1f ? IceY : Porch(x, z) ? TOP + FL : Hgt(x, z); if (x < -9f && z > 20f && z < 121f && RunD(x, z, out float ry) < 1.3f) y = Mathf.Max(y, ry); foreach (var up in new[] { 0.2f, 1.1f, 2.3f }) l.Add((V(x, y + up, z), V(x, y + up, z), Vector3.one)); } }
            Open(-5.8f, 5.8f, -22.2f, 2.2f, 1.9f); Open(-15.6f, 15.6f, 2.6f, 20.8f, 2.0f); Open(WX0 + 0.2f, WX1 - 0.2f, -32.6f, -22.6f, 2.4f); Open(WX0 + 0.2f, WX1 - 0.2f, WZ0 + 0.2f, -33.4f, 3.6f); Open(WX0 + 0.2f, -16.6f, -21f, 20.8f, 2.8f); Open(16.6f, WX1 - 0.2f, -21f, 20.8f, 2.8f); Open(-15.8f, 15.8f, -10f, -10f, 2f);
            Open(-8.6f, 8.6f, 22.6f, 34f, 2.8f); Open(WX0 + 0.2f, -9f, 23f, 34f, 3.4f); Open(9f, WX1 - 0.2f, 23f, 34f, 3.4f);
            // the slope: every 4 m, the summit closer
            Open(WX0 + 0.2f, WX1 - 0.2f, 37.6f, 110f, 4.0f); Open(WX0 + 0.2f, WX1 - 0.2f, 113f, 124f, 2.6f); Open(WX0 + 0.2f, -16.4f, 126.4f, WZ1 - 0.2f, 3.6f); Open(16.4f, WX1 - 0.2f, 126.4f, WZ1 - 0.2f, 3.6f); Open(-16f, 16f, 142.8f, WZ1 - 0.2f, 3.1f);
            // (180) along the sled run, close over the ice, and where one flies off the jump
            for (int i = 0; i < runP.Length; i += 2) foreach (var up in new[] { 0.35f, 1.15f, 2.3f }) l.Add((runP[i] + Up * up, runP[i] + Up * up, Vector3.one)); { var a = runP[runP.Length - 1]; var d = (a - runP[runP.Length - 3]).normalized * 13f; for (float t = 0.12f; t < 1.4f; t += 0.13f) { var q = a + d * t - Up * (4.9f * t * t - 0.8f); if (q.y > 0.5f) l.Add((q, q, Vector3.one)); } }
            // high over all of it, following the ground
            for (float x = WX0; x <= WX1 + 0.1f; x += 10f) for (float z = WZ0; z <= WZ1 + 0.1f; z += 10f) { float y = Mathf.Max(0f, Hgt(x, z)) + (InHouse(x, z) < 1f ? 17f : 9f); l.Add((V(x, y, z), V(x, y, z), Vector3.one)); if (z < 60f) l.Add((V(x, 26f, z), V(x, 26f, z), Vector3.one)); } return l.ToArray();
        }
        static void OutsideCells()
        {
            void Ob(string n, float x0, float x1, float z0, float z1, float y0 = -2.6f, float y1 = 14f) { var ob = new Bounds(); ob.SetMinMax(V(x0, y0, z0), V(x1, y1, z1)); cells.Add((n, ob)); }
            Ob("all Outside", -140f, 140f, -150f, 240f, -8f, 150f); Ob("Out street", -6f, 6f, -22.4f, 2f); Ob("Out square", -16f, 16f, 2f, 21f); Ob("Out runout", -9.4f, 9.4f, 21f, 40f, -2.6f, 18f); Ob("Out lane", WX0, WX1, WZ0, -22.4f); Ob("Out pond", WX0, -16f, 2f, 40f, -2.6f, 18f); Ob("Out woods", WX0, -16f, -22.4f, 2f); Ob("Out yard", 16f, WX1, -22.4f, 0f); Ob("Out lift", 16f, WX1, 0f, 40f, -2.6f, 18f);
            Ob("Out slope low", WX0, WX1, 40f, 72f, 1f, 34f); Ob("Out slope high", WX0, WX1, 72f, 112.5f, 14f, 56f); Ob("Out summit", WX0, WX1, 112.5f, 121.4f, TOP - 4f, TOP + 16f); Ob("Out summit back", WX0, WX1, 121.4f, WZ1, TOP - 4f, TOP + 16f);
        }        static void Edges()
        {
            var g = Group("Edges"); const float y0 = -3f, y1 = 78f; Blocker("Edge W", V(WX0 - 1f, y0, WZ0 - 1f), V(WX0, y1, WZ1 + 1f), g); Blocker("Edge E", V(WX1, y0, WZ0 - 1f), V(WX1 + 1f, y1, WZ1 + 1f), g); Blocker("Edge S", V(WX0, y0, WZ0 - 1f), V(WX1, y1, WZ0), g); Blocker("Edge N", V(WX0, y0, WZ1), V(WX1, y1, WZ1 + 1f), g);
        }
        static void Lights()
        {
            var l = Group("Lights"); var sun = K.Lamp("Sun", LightType.Directional, V(0, 90f, 0), Quaternion.LookRotation(-ToSun), SunCol, SunK, 0f, 0f, true, realtime: false, parent: l, bounce: 1f); sun.shadowAngle = 1.2f;
            Probe(l, "Probe outside", V(0f, 4f, -3f), V(900f, 500f, 900f), 128, 0); Probe(l, "Probe square", V(0f, 3f, 5f), V(34f, 26f, 18f), 128, 1); Probe(l, "Probe summit", V(0f, TOP + 3f, 116f), V(260f, 90f, 150f), 128, 1); Probe(l, "Probe slope", V(2f, 24f, 74f), V(240f, 60f, 66f), 128, 1);
            void P(string n, float f, float x0, float x1, float z0, float z1, float h) => Probe(l, "Probe " + n, V((x0 + x1) / 2, f + 1.6f, (z0 + z1) / 2), V(x1 - x0, h + 0.2f, z1 - z0), 128, 2);
            P("toys", FT, -15.7f, -6.3f, -19.7f, -11.3f, 3.1f); P("bakery", FT, -15.7f, -6.3f, -8.7f, 0.7f, 3.1f); P("ski hire", FT, 6.3f, 15.7f, -19.7f, -11.3f, 3.1f); P("tavern", FT, 6.3f, 15.7f, -8.7f, 0.7f, 3.1f); P("cabin", 0.45f, -29.8f, -24.2f, -14.8f, -9.6f, 2.4f);
            foreach (var x in new[] { -15.6f, 15.6f }) P(x < 0 ? "town hall" : "store", FT, x - 5.7f, x + 5.7f, 21.9f, 32.3f, BH); foreach (var x in new[] { -14.5f, 13.5f }) P(x < 0 ? "cottage a" : "cottage b", FT, x - 4.2f, x + 4.2f, -40.9f, -33.5f, CH); Probe(l, "Probe chapel", V(27.8f, FT + 2.2f, -36.9f), V(6.2f, 9f, 10f), 128, 2);
            var P0 = (Action<string, float, float, float, float, float, float>)((n, f, x0, x1, z0, z1, h) => P(n, TOP + f, x0, x1, z0 + TZ, z1 + TZ, h)); Probe(l, "Probe hall", V(0f, TOP + FL + 2.2f, 28.6f + TZ), V(HX * 2, HT + 0.4f, LZ1 - LZ0), 256, 2); P0("dining", FL, -LX, -9.1f, LZ0, 29.2f, HR); P0("kitchen", FL, -LX, -9.1f, 29.4f, LZ1, HR); P0("boots", FL, 9.1f, LX, LZ0, 27.2f, HR); P0("games", FL, 9.1f, LX, 27.4f, LZ1, HR); P0("bed a", FU, -LX, -9.1f, LZ0, 29.2f, HU); P0("bed b", FU, -LX, -9.1f, 29.4f, LZ1, HU); P0("library", FU, 9.1f, LX, LZ0, 28.2f, HU); P0("wrapping", FU, 9.1f, LX, 28.4f, LZ1, HU);
        }
        /// <summary>A lamp in the current group: 'S' live with shadows, 'R' live without, 'B' only baked. Spots look down.</summary>
        static Light La(Transform g, Vector3 at, Color c, float k, float range, char st = 'B', float spot = 0f, Vector3? dir = null)
        {
            bool inside = cur != null && rooms.Contains(cur); if (inside) k *= c == Fire ? 1.0f : cur == gT ? 1.55f : 1.85f;      // (rooms: cosy, but one sees everything in them)
            var l = K.Lamp("Light", spot > 0f ? LightType.Spot : LightType.Point, at, spot > 0f ? Quaternion.LookRotation(dir ?? Vector3.down, Mathf.Abs((dir ?? Vector3.down).y) > 0.9f ? Fwd : Up) : Quaternion.identity, c, k, range, spot > 0f ? spot : 60f, st == 'S', realtime: st != 'B', parent: g, bounce: 1.1f); if (st != 'B') Pixel(l); return l;
        }
        static void Glow(Transform g, Vector3 at, float size, bool cool = false) { var m = new MB(K); m.Halo(cool ? air : airWarm, at, size); K.Put("Glow", m, at, g, MapKit.Col.None, 1f, shadows: false, baked: false); }
    }
}
