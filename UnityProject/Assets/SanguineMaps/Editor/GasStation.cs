using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SanguineMaps
{
    /// <summary>
    /// The gas station map ("LAST STOP"), night: a small station alone by a dark road. Road (z -12.5..-5), lot (x -16..16, z -5..26), a canopy
    /// (x -7..7, z 0..9) over two pump islands (x +-3.2) lit by sodium lamps, the store (x -6.5..6.5, z 15..23.5) glowing in neon: pink and cyan
    /// tubes round its front, signs in its windows, vending machines; inside (177: GasStationMart.cs) a small well-kept mart, coolers along its back; back rooms (GasStationBack.cs). Beyond the lot
    /// only grass, a black tree line and one far street lamp in the fog. Player starts at (0, 0, -3.6) looking at it (+z).
    /// bench: -executeMethod SanguineMaps.GasStation.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static partial class GasStation
    {
        static MapKit K;
        static Material asphalt, road, apron, sidewalk, grass, dirt, brick, eifs, plaster, tiles, ceiling, white, grey, redMetal,
            diamond, black, yellow, lineWhite, lineYellow, bronze, rubber, red, roof, galv, pole, needles, bark, glass, coolerGlass,
            band, led, troffer, coolerBack, downlight, sodium, logo, storeSign, priceSign, pump, open, ice, propane, noSmoke, exit, hours,
            products, productsGlow, poster1, poster2, poster3, laminate, kick, neonPink, neonCyan, neonPurple,
            n24, nBeer, nLotto, nAtm, vendPop, vendZing;
        static readonly Color Amb = new(0.36f, 0.4f, 0.42f);          // light round things inside that aren't baked (cool white)
        static readonly Color AmbOut = new(0.07f, 0.06f, 0.05f);      // ... outside
        static readonly Color Sodium = new(1f, 0.6f, 0.17f);          // high-pressure sodium
        static readonly Color Pink = new(1f, 0.16f, 0.62f), Cyan = new(0.15f, 0.85f, 1f), Purple = new(0.62f, 0.3f, 1f);
        static System.Random rng;

        // where the CARLs stand (as GasStationMap.Spots): mannequins there in the bench pictures, to check how bodies are lit
        static readonly Vector3[] Spots = { new(-4.8f, 0, 2.6f), new(1.6f, 0, 6f), new(-2.6f, 0.15f, 18.5f), new(4.4f, 0.15f, 17.8f), new(-5.9f, 0.15f, 13.5f), new(11.5f, 0, 3f), new(2.9f, 0.15f, 27.7f) };

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("GasStation", "Slaughterhouse") { SoftBakes = true }; Factory.K = K;
                rng = new System.Random(77);
                var root = new GameObject("GasStation");
                K.Root = root.transform;
                MapTexMorgue.Gas(K); Materials(); BackMaterials(); MartMaterials();
                Ground();
                Canopy();
                Store();
                Outside();
                HazardParts();
                Token();
                Surroundings();
                Lights();
                var sky = K.SkyMat();
                sky.SetColor("_Zenith", new Color(0.004f, 0.006f, 0.014f));
                sky.SetColor("_Horizon", new Color(0.04f, 0.033f, 0.03f));
                sky.SetColor("_Ground", new Color(0.006f, 0.006f, 0.007f));
                sky.SetFloat("_Moon", 0f);
                sky.SetFloat("_Stars", 0.55f);
                sky.SetFloat("_Clouds", 0.75f);
                Atmosphere(sky);
                Dome(sky, 300f);
                // light probes over the lot and in the store: how bodies (CARLs) are lit where they stand
                MapBake.LightProbeGrid(K, new[]
                {
                    (V(-22, 0.35f, -14), V(22, 2.6f, 32), V(2f, 1.125f, 2f)),
                    (V(-22, 0.15f, -14), V(22, 0.15f, 32), V(2f, 1f, 2f)),          // (a layer at the floor: CARLs lying down)
                    (V(-6f, 0.55f, 15.6f), V(6f, 2.55f, 23f), V(1f, 1f, 1f)),
                    (V(-6f, 0.3f, 15.6f), V(6f, 0.3f, 23f), V(1f, 1f, 1f)),
                    (V(-5.95f, 0.32f, 23.85f), V(5.95f, 2.72f, 28.95f), V(0.85f, 0.8f, 0.85f)),
                    // (144) out to the invisible walls, coarse: outside the probes' hull Unity lights a body with the night's ambient alone (black)
                    (V(-26f, 0.15f, 34f), V(26f, 2.6f, 36f), V(2f, 1.225f, 2f)),
                    (V(-26f, 0.15f, -20f), V(26f, 2.6f, -16f), V(2f, 1.225f, 2f)),
                    (V(-26f, 0.15f, -14f), V(-24f, 2.6f, 32f), V(2f, 1.225f, 2f)),
                    (V(24f, 0.15f, -14f), V(26f, 2.6f, 32f), V(2f, 1.225f, 2f)),
                }, new Bounds(V(0, 2.2f, 22.25f), V(13.3f, 4.6f, 14.9f)));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/GasStation.unity");
                Debug.Log($"MAP: gas station laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 14f, 2048, 512, 4);
                    var probes = MapBake.SaveLightProbes(K, new Bounds(V(0, 2.2f, 22.25f), V(13.3f, 4.6f, 14.9f)), 0.85f, 0.5f, new Color(0.004f, 0.004f, 0.005f), LightCurve, LightScale);
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);     // (the bench's stand-ins lit as in the game)
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K, 0.4f);
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_gasstation.bundle", prefab, sky, probes);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_gasstation.thumb", new Vector3(-10.5f, 4.2f, -9f), new Vector3(1.5f, 1.8f, 10f));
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
            MapBake.BenchQuality();
            var men = MapBake.Mannequins(Spots);
            // (157) the owner's captures of him too dark: the store's back corner, and dark corners outside
            men.AddRange(MapBake.Mannequins(new[] { new Vector3(5.62f, 0.15f, 22.77f), new Vector3(-5.6f, 0.15f, 22.7f), new Vector3(-13f, 0f, 14f), new Vector3(9f, 0f, 20f), new Vector3(-8f, 0f, 24.8f) }));
            MapBake.Shot(dir, "corner", new Vector3(4.19f, 1.6f, 21.79f), new Vector3(6.25f, 1.22f, 23.15f));
            MapBake.Shot(dir, "corner2", new Vector3(-3.6f, 1.7f, 21.4f), new Vector3(-6f, 1.1f, 23.1f));
            MapBake.Shot(dir, "darklot", new Vector3(-9.5f, 1.7f, 9.5f), new Vector3(-13f, 0.9f, 14f));
            MapBake.Shot(dir, "side", new Vector3(12f, 1.7f, 15.5f), new Vector3(9f, 0.9f, 20f));
            MapBake.Shot(dir, "start", new Vector3(0, 1.7f, -3.6f), new Vector3(0, 2f, 12));
            MapBake.Shot(dir, "pumps", new Vector3(-7.5f, 1.7f, -0.5f), new Vector3(-2.5f, 1.2f, 4.5f));
            MapBake.Shot(dir, "storefront", new Vector3(-2.5f, 1.7f, 8.5f), new Vector3(0, 2.1f, 15));
            MapBake.Shot(dir, "interior", new Vector3(-5.6f, 1.7f, 15.8f), new Vector3(1, 1.1f, 21.5f));
            MapBake.Shot(dir, "interior2", new Vector3(5.2f, 1.7f, 22.4f), new Vector3(-3, 1.1f, 17));
            MapBake.Shot(dir, "coffee", new Vector3(-3.0f, 1.65f, 16.2f), new Vector3(-6.2f, 1.25f, 18.6f)); MapBake.Shot(dir, "checkout", new Vector3(0.7f, 1.65f, 20.9f), new Vector3(3.6f, 1.15f, 17.8f)); MapBake.Shot(dir, "clerk", new Vector3(4.0f, 1.7f, 19.3f), new Vector3(6.2f, 1.5f, 16.8f));
            MapBake.Shot(dir, "roofac", new Vector3(-5.2f, 5.0f, 17.6f), new Vector3(-2.2f, 4.2f, 20.2f), 45f); MapBake.Shot(dir, "roofac2", new Vector3(5.2f, 4.9f, 18.6f), new Vector3(2.5f, 4.2f, 21.5f), 45f); MapBake.Shot(dir, "boothway", new Vector3(5.2f, 1.7f, 22.9f), new Vector3(5.3f, 0.9f, 19.0f)); MapBake.Shot(dir, "doorsign", new Vector3(0.6f, 1.6f, 13.0f), new Vector3(-1.15f, 1.5f, 14.5f));
            MapBake.Shot(dir, "chest", new Vector3(1.0f, 1.7f, 17.3f), new Vector3(2.2f, 0.7f, 15.7f)); MapBake.Shot(dir, "shelf", new Vector3(-2.6f, 1.3f, 17.9f), new Vector3(-1.4f, 0.8f, 19.4f)); MapBake.Shot(dir, "coolers", new Vector3(-1.6f, 1.6f, 21.5f), new Vector3(-4.2f, 1.25f, 22.9f)); MapBake.Shot(dir, "endcap", new Vector3(-0.2f, 1.6f, 15.7f), new Vector3(-3.4f, 0.9f, 18f)); MapBake.Shot(dir, "tillside", new Vector3(1.5f, 1.45f, 19.2f), new Vector3(2.8f, 0.95f, 18f)); MapBake.Shot(dir, "odds", new Vector3(3.2f, 1.65f, 20.8f), new Vector3(1.9f, 0.95f, 23f)); MapBake.Shot(dir, "mags", new Vector3(4.4f, 1.65f, 20.9f), new Vector3(6.25f, 1.0f, 21.9f)); MapBake.Shot(dir, "slush", new Vector3(-4.9f, 1.6f, 20.3f), new Vector3(-6.2f, 1.2f, 18.7f)); MapBake.Shot(dir, "farlot", new Vector3(-20f, 1.7f, -8f), new Vector3(-70f, 1f, 6f));
            MapBake.Shot(dir, "wide", new Vector3(15, 7, -14), new Vector3(0, 1, 9));
            MapBake.Shot(dir, "token", new Vector3(1.45f, 1.25f, 31.0f), new Vector3(1.3f, 1.0f, 30.08f));
            MapBake.Shot(dir, "stock", new Vector3(5.7f, 1.7f, 27.9f), new Vector3(-0.6f, 1.0f, 26.6f)); MapBake.Shot(dir, "stock2", new Vector3(-1.1f, 1.7f, 28.2f), new Vector3(5.2f, 1.1f, 25.4f)); MapBake.Shot(dir, "passage", new Vector3(4.3f, 1.7f, 28.3f), new Vector3(4.9f, 1.1f, 23.6f));
            MapBake.Shot(dir, "nook", new Vector3(0.9f, 1.6f, 25.8f), new Vector3(-0.7f, 1.15f, 23.6f)); MapBake.Shot(dir, "walkin", new Vector3(-2.0f, 1.7f, 26.9f), new Vector3(-5.6f, 1.0f, 26.2f)); MapBake.Shot(dir, "walkin2", new Vector3(-5.9f, 1.7f, 27.9f), new Vector3(-2.6f, 1.2f, 24.4f));
            MapBake.Shot(dir, "restroom", new Vector3(2.75f, 1.65f, 23.45f), new Vector3(1.95f, 0.8f, 25.3f)); MapBake.Shot(dir, "todoor", new Vector3(3.7f, 1.7f, 19.4f), new Vector3(4.5f, 1.3f, 25f)); MapBake.Shot(dir, "behind", new Vector3(8.5f, 2f, 33.5f), new Vector3(1.5f, 1.3f, 29.4f));
            MapBake.Shot(dir, "pricesign", new Vector3(4, 1.7f, -9), new Vector3(12.8f, 4, -4.3f));
            MapBake.Shot(dir, "back", new Vector3(15, 2, 33), new Vector3(3, 2, 25));
            MapBake.Shot(dir, "dark", new Vector3(6, 1.7f, 4), new Vector3(-20, 1.2f, 14));
            MapBake.Shot(dir, "carls", new Vector3(-1, 1.7f, -1.2f), new Vector3(-1.5f, 1.1f, 6));
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
            Aftermath(dir);
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            asphalt = K.Surface("Asphalt031", 3.0f, new Color(0.72f, 0.72f, 0.72f), 0.45f, 1f, big: true);
            road = K.Surface("Asphalt033", 4.0f, new Color(0.66f, 0.66f, 0.66f), 0.5f, 1f, big: true);
            apron = K.Surface("Concrete046", 2.5f, new Color(0.64f, 0.64f, 0.63f), big: true);
            sidewalk = K.Surface("Concrete034", 2.0f);
            grass = K.Surface("Grass004", 2.5f, new Color(0.3f, 0.36f, 0.28f), 0.7f, 1f, big: true);
            dirt = K.Surface("Ground037", 3.0f);
            brick = K.Surface("Bricks105", 1.6f, new Color(0.5f, 0.4f, 0.38f));
            eifs = K.Surface("PaintedPlaster017", 2.0f, new Color(0.42f, 0.4f, 0.46f));
            plaster = K.Surface("Plaster004", 2.0f, new Color(0.9f, 0.9f, 0.9f));
            tiles = K.Surface("Tiles107", 1.2f, new Color(0.82f, 0.83f, 0.84f), 0.3f, 0.75f);
            ceiling = K.Surface("OfficeCeiling001", 1.2f, new Color(0.8f, 0.8f, 0.8f));
            white = K.Surface("Plastic010", 1.5f, new Color(0.78f, 0.78f, 0.78f), 0.3f, 0.55f, key: "whitepanel");
            grey = K.Plain("pumpgrey", new Color(0.3f, 0.31f, 0.33f), 0.5f, 0.3f);
            redMetal = K.Surface("PaintedMetal004", 1.5f);
            diamond = K.Surface("DiamondPlate008A", 1.0f);
            black = K.Surface("Plastic006", 1.0f, new Color(0.5f, 0.5f, 0.5f));
            laminate = K.Surface("Plastic006", 1.0f, new Color(0.35f, 0.33f, 0.32f), 0.15f, 0.4f, key: "laminate");
            yellow = K.Plain("yellow", new Color(0.85f, 0.66f, 0.08f), 0.45f);
            lineWhite = K.Painted(K.Plain("linewhite", new Color(0.58f, 0.58f, 0.56f), 0.2f));
            lineYellow = K.Painted(K.Plain("lineyellow", new Color(0.85f, 0.62f, 0.1f), 0.25f));
            bronze = K.Plain("bronze", new Color(0.13f, 0.12f, 0.11f), 0.55f, 0.7f);
            rubber = K.Plain("rubber", new Color(0.05f, 0.05f, 0.05f), 0.35f);
            red = K.Plain("red", new Color(0.72f, 0.06f, 0.07f), 0.45f);
            kick = K.Plain("kick", new Color(0.3f, 0.06f, 0.24f), 0.4f);
            roof = K.Plain("roof", new Color(0.18f, 0.18f, 0.19f), 0.15f);
            galv = K.Plain("galv", new Color(0.55f, 0.56f, 0.57f), 0.45f, 0.8f);
            pole = K.Plain("woodpole", new Color(0.2f, 0.15f, 0.1f), 0.12f);
            needles = K.Surface("Grass004", 1.2f, new Color(0.16f, 0.22f, 0.15f), 0.8f, 1f, key: "needles", big: true);
            bark = K.Surface("Ground037", 1.0f, new Color(0.35f, 0.28f, 0.24f), key: "bark");
            glass = K.GlassMat("glass", new Color(0.55f, 0.65f, 0.64f, 0.08f));
            coolerGlass = K.GlassMat("coolerglass", new Color(0.7f, 0.8f, 0.85f, 0.06f), 0.12f);
            band = K.Glow("canopyband", new Color(0.7f, 0.1f, 0.45f), new Color(2.0f, 0.16f, 0.95f));
            led = K.Glow("sodiumpanel", new Color(1f, 0.8f, 0.5f), new Color(3.2f, 1.75f, 0.42f), bakes: false);
            troffer = K.Glow("troffer", Color.white, new Color(1.2f, 1.3f, 1.4f), bakes: false);
            coolerBack = K.Glow("coolerback", new Color(0.9f, 0.95f, 1f), new Color(0.85f, 0.95f, 1.1f));
            downlight = K.Glow("downlight", Color.white, new Color(1.6f, 1.4f, 2.0f), bakes: false);
            sodium = K.Glow("sodium", new Color(1f, 0.8f, 0.5f), new Color(3.4f, 1.8f, 0.42f), bakes: false);
            neonPink = K.Glow("neonpink", new Color(1f, 0.5f, 0.8f), new Color(3.4f, 0.4f, 1.9f));
            neonCyan = K.Glow("neoncyan", new Color(0.5f, 0.9f, 1f), new Color(0.4f, 2.6f, 3.4f));
            neonPurple = K.Glow("neonpurple", new Color(0.75f, 0.6f, 1f), new Color(1.6f, 0.7f, 3.2f));
            logo = K.Sign("logo", "logo.png", 0.85f);
            storeSign = K.Sign("storesign", "storesign.png", 2.0f, cutout: 0.35f);
            priceSign = K.Sign("pricesign", "pricesign.png", 1.8f, "pricesign_glow.png");
            pump = K.Sign("pump", "pump.png", 1.2f, "pump_glow.png", smooth: 0.6f);
            open = K.Sign("open", "open.png", 2.6f, cutout: 0.25f);
            n24 = K.Sign("neon24", "neon_24hrs.png", 2.6f, cutout: 0.2f);
            nBeer = K.Sign("neonbeer", "neon_beer.png", 2.6f, cutout: 0.2f);
            nLotto = K.Sign("neonlotto", "neon_lotto.png", 2.6f, cutout: 0.2f);
            nAtm = K.Sign("neonatm", "neon_atm.png", 2.6f, cutout: 0.2f);
            vendPop = K.Sign("vendpop", "vend_pop.png", 1.1f, smooth: 0.75f);
            vendZing = K.Sign("vendzing", "vend_zing.png", 1.1f, smooth: 0.75f);
            ice = K.Sign("ice", "ice.png", 0.6f);
            propane = K.Sign("propane", "propane.png", 0f);
            noSmoke = K.Sign("nosmoking", "nosmoking.png", 0f);
            exit = K.Sign("exit", "exit.png", 1.5f);
            hours = K.Sign("hours", "hours.png", 0.1f);
            products = K.Sign("products", "products.png", 0f, smooth: 0.4f, bakes: false); products.SetColor("_Color", new Color(0.78f, 0.78f, 0.78f));
            productsGlow = K.Sign("productsglow", "products.png", 0.18f);
            poster1 = K.Sign("poster1", "poster1.png", 0.12f);
            poster2 = K.Sign("poster2", "poster2.png", 0.12f);
            poster3 = K.Sign("poster3", "poster3.png", 0.12f);
        }

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);

        // a flat area cut into chunks of about `chunk` metres (so each is lit by the lights near it only)
        static void Field(string name, float x0, float z0, float x1, float z1, float y, Material top, float chunk, float lm, Transform parent = null)
        {
            int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / chunk)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / chunk));
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float a0 = Mathf.Lerp(x0, x1, i / (float)nx), a1 = Mathf.Lerp(x0, x1, (i + 1) / (float)nx);
                    float b0 = Mathf.Lerp(z0, z1, j / (float)nz), b1 = Mathf.Lerp(z0, z1, (j + 1) / (float)nz);
                    var mb = new MB(K);
                    mb.Box(V(a0, y - 0.3f, b0), V(a1, y, b1), null, null, top, null, null, null);
                    var go = K.Put($"{name} {i},{j}", mb, V((a0 + a1) * 0.5f, y, (b0 + b1) * 0.5f), parent, MapKit.Col.None, lm, shadows: false);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = V(0, -0.15f, 0); bc.size = V(a1 - a0, 0.3f, b1 - b0);
                }
        }

        /// <summary>A picture panel centred at c, facing whoever has `right` to their right.</summary>
        static void Panel(MB mb, Material m, Vector3 c, Vector3 right, float w, float h)
        {
            var r = right.normalized * (w * 0.5f); var u = Vector3.up * (h * 0.5f);
            mb.Picture(m, c - r - u, c - r + u, c + r + u, c + r - u);
        }

        // a neon tube along the points (glows; bakes its colour onto what is round it)
        static void Neon(MB mb, Material m, params Vector3[] pts) => mb.Tube(m, pts, 0.018f, 6);

        // ------------------------------------------------------------------ ground
        static void Ground()
        {
            var g = new GameObject("Ground").transform; g.SetParent(K.Root, false);
            Field("Lot", -16, -5, 16, 32, 0f, asphalt, 8f, 1f, g);
            Field("Apron", -8.5f, -1, 8.5f, 10, 0.012f, apron, 5.7f, 1.4f, g);
            Field("Road", -32, -12.5f, 32, -5, 0f, road, 8f, 0.6f, g);
            Field("Road far W", -150, -12.5f, -32, -5, 0f, road, 30f, 0.1f, g);
            Field("Road far E", 32, -12.5f, 150, -5, 0f, road, 30f, 0.1f, g);
            Field("Grass W", -60, -5, -16, 70, 0.0f, grass, 15f, 0.15f, g);
            Field("Grass E", 16, -5, 60, 70, 0.0f, grass, 15f, 0.15f, g);
            Field("Grass N", -16, 32, 16, 70, 0.0f, grass, 16f, 0.15f, g);
            // (155: these three and the road lay over one another in one plane: they flickered)
            Field("Grass S", -150, -40, 150, -12.5f, 0.0f, grass, 30f, 0.08f, g);
            Field("Grass far W", -150, -5, -60, 70, 0.0f, grass, 90f, 0.02f, g);
            Field("Grass far E", 60, -5, 150, 70, 0.0f, grass, 90f, 0.02f, g);
            // planters along the road either side of the driveway (x -9.5..9.5)
            foreach (var (a, b) in new[] { (-16f, -9.5f), (9.5f, 16f) })
            {
                var mb = new MB(K);
                mb.Box(V(a, 0, -5f), V(b, 0.15f, -4.85f), sidewalk);
                mb.Box(V(a, 0, -3.75f), V(b, 0.15f, -3.6f), sidewalk);
                mb.Box(V(a, 0, -4.85f), V(a + 0.15f, 0.15f, -3.75f), sidewalk);
                mb.Box(V(b - 0.15f, 0, -4.85f), V(b, 0.15f, -3.75f), sidewalk);
                mb.Box(V(a + 0.15f, 0.0f, -4.85f), V(b - 0.15f, 0.11f, -3.75f), null, null, dirt, null, null, null);
                K.Put($"Planter {a}", mb, V((a + b) * 0.5f, 0, -4.3f), g, MapKit.Col.Mesh, 2f);
            }
            K.Box("Curb W", V(-16.15f, 0, -3.6f), V(-16f, 0.15f, 32.15f), sidewalk, g, lm: 1.5f);
            K.Box("Curb E", V(16f, 0, -3.6f), V(16.15f, 0.15f, 32.15f), sidewalk, g, lm: 1.5f);
            K.Box("Curb N", V(-16f, 0, 32f), V(16f, 0.15f, 32.15f), sidewalk, g, lm: 1.5f);
            // paint: stalls beside the store, hatching before the door, road lines
            var p = new MB(K);
            foreach (var x in new[] { -15.4f, -12.4f, -9.4f })
                p.Box(V(x - 0.06f, 0.0f, 16f), V(x + 0.06f, 0.004f, 21.5f), null, null, lineWhite, null, null, null);
            for (float x = -1.9f; x < 1.9f; x += 0.6f)
                p.Box(V(x, 0, 10.6f), V(x + 0.25f, 0.004f, 12.4f), null, null, lineWhite, null, null, null);
            K.Put("Lot paint", p, V(0, 0, 15), g, MapKit.Col.None, 1f, shadows: false);
            var r = new MB(K);
            for (float x = -148; x < 148; x += 9f)
            {
                r.Box(V(x, 0, -8.87f), V(x + 3f, 0.004f, -8.75f), null, null, lineYellow, null, null, null);
                r.Box(V(x, 0, -8.65f), V(x + 3f, 0.004f, -8.53f), null, null, lineYellow, null, null, null);
            }
            r.Box(V(-150, 0, -12.3f), V(150, 0.004f, -12.18f), null, null, lineWhite, null, null, null);
            r.Box(V(-150, 0, -5.32f), V(-16, 0.004f, -5.2f), null, null, lineWhite, null, null, null);
            r.Box(V(16, 0, -5.32f), V(150, 0.004f, -5.2f), null, null, lineWhite, null, null, null);
            K.Put("Road paint", r, V(0, 0, -8.7f), g, MapKit.Col.None, 0.3f, shadows: false);
        }

        // ------------------------------------------------------------------ canopy and pumps
        static void Canopy()
        {
            var c = new GameObject("Canopy").transform; c.SetParent(K.Root, false);
            const float under = 4.6f, top = 5.4f;
            var d = new MB(K);
            d.Box(V(-7, under, 0), V(7, under + 0.3f, 9), null, null, roof, white, null, null);
            d.Box(V(-7.15f, under - 0.15f, -0.15f), V(7.15f, top, 0), white, white, roof, white, white, white);
            d.Box(V(-7.15f, under - 0.15f, 9f), V(7.15f, top, 9.15f), white, white, roof, white, white, white);
            d.Box(V(-7.15f, under - 0.15f, 0), V(-7f, top, 9), white, white, roof, white, white, white);
            d.Box(V(7f, under - 0.15f, 0), V(7.15f, top, 9), white, white, roof, white, white, white);
            // a neon band glowing along its foot, the logo on each side
            d.Box(V(-7.17f, under - 0.08f, -0.17f), V(7.17f, under + 0.12f, -0.15f), band);
            d.Box(V(-7.17f, under - 0.08f, 9.15f), V(7.17f, under + 0.12f, 9.17f), band);
            d.Box(V(-7.17f, under - 0.08f, -0.15f), V(-7.15f, under + 0.12f, 9.15f), band);
            d.Box(V(7.15f, under - 0.08f, -0.15f), V(7.17f, under + 0.12f, 9.15f), band);
            Panel(d, logo, V(0, 5.0f, -0.175f), Vector3.right, 2.3f, 0.58f);
            Panel(d, logo, V(0, 5.0f, 9.175f), Vector3.left, 2.3f, 0.58f);
            Panel(d, logo, V(-7.175f, 5.0f, 4.5f), Vector3.back, 2.3f, 0.58f);
            Panel(d, logo, V(7.175f, 5.0f, 4.5f), Vector3.forward, 2.3f, 0.58f);
            K.Put("Canopy deck", d, V(0, under, 4.5f), c, MapKit.Col.Mesh, 1.8f);
            // sodium lamp panels (glow only: the real-time lights light the place)
            var f = new MB(K);
            foreach (var x in new[] { -5.2f, -1.6f, 1.6f, 5.2f })
                foreach (var z in new[] { 1.6f, 4.5f, 7.4f })
                {
                    f.Box(V(x - 0.36f, under - 0.06f, z - 0.36f), V(x + 0.36f, under, z + 0.36f), grey, grey, null, grey, grey, grey);
                    f.Quad(led, V(x - 0.3f, under - 0.061f, z - 0.3f), V(x + 0.3f, under - 0.061f, z - 0.3f), V(x + 0.3f, under - 0.061f, z + 0.3f), V(x - 0.3f, under - 0.061f, z + 0.3f),
                        V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                }
            K.Put("Canopy lights", f, V(0, under, 4.5f), c, MapKit.Col.None, 1f, shadows: false);
            foreach (var sx in new[] { -3.2f, 3.2f }) Island(c, sx, 4.5f, under);
        }

        static void Island(Transform parent, float x, float zc, float under)
        {
            var t = new GameObject($"Island {x}").transform; t.SetParent(parent, false);
            const float top = 0.18f;
            var mb = new MB(K);
            mb.Box(V(x - 0.65f, 0, zc - 3.3f), V(x + 0.65f, top, zc + 3.3f), yellow, yellow, apron, null, yellow, yellow);
            // canopy column with a red band and no-smoking signs
            mb.Box(V(x - 0.225f, top, zc - 0.225f), V(x + 0.225f, under, zc + 0.225f), white, white, null, null, white, white);
            mb.Box(V(x - 0.235f, 1.0f, zc - 0.235f), V(x + 0.235f, 1.28f, zc + 0.235f), red, red, red, red, red, red);
            Panel(mb, noSmoke, V(x + 0.236f, 1.75f, zc), Vector3.forward, 0.36f, 0.36f);
            Panel(mb, noSmoke, V(x - 0.236f, 1.75f, zc), Vector3.back, 0.36f, 0.36f);
            foreach (var z in new[] { zc - 3.05f, zc + 3.05f })
            {
                mb.Cyl(yellow, V(x, top, z), 0.085f, 1.0f, 12);
                mb.Cyl(yellow, V(x, top + 1.0f, z), 0.06f, 0.04f, 12);
            }
            K.Put($"Island {x}", mb, V(x, 0, zc), t, MapKit.Col.Mesh, 2.5f);
            foreach (var z in new[] { zc - 1.6f, zc + 1.6f }) Pump(t, x, z, top);
            // trash can and windshield station
            var b = new MB(K);
            b.Cyl(black, V(x, top, zc - 0.62f), 0.24f, 0.9f, 16, true);
            b.Cyl(black, V(x, top + 0.9f, zc - 0.62f), 0.26f, 0.08f, 16, true);
            b.Box(V(x - 0.03f, top, zc + 0.56f), V(x + 0.03f, top + 0.9f, zc + 0.62f), galv);
            b.Cyl(K.Plain("bucket", new Color(0.1f, 0.25f, 0.6f), 0.4f), V(x, top + 0.7f, zc + 0.67f), 0.13f, 0.22f, 14, false, true);
            b.Box(V(x - 0.12f, top + 0.95f, zc + 0.5f), V(x + 0.12f, top + 1.3f, zc + 0.7f), white);
            K.Put($"Island things {x}", b, V(x, 0, zc), t, MapKit.Col.Box, 2f);
        }

        static void Pump(Transform parent, float x, float z, float top)
        {
            var mb = new MB(K);
            float y0 = top + 0.25f, y1 = top + 2.0f;
            mb.Box(V(x - 0.32f, top, z - 0.55f), V(x + 0.32f, y0, z + 0.55f), apron);
            mb.Box(V(x - 0.25f, y0, z - 0.5f), V(x + 0.25f, y1, z + 0.5f), null, null, null, null, grey, grey);
            mb.Quad(pump, V(x + 0.25f, y0, z - 0.5f), V(x + 0.25f, y1, z - 0.5f), V(x + 0.25f, y1, z + 0.5f), V(x + 0.25f, y0, z + 0.5f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            mb.Quad(pump, V(x - 0.25f, y0, z + 0.5f), V(x - 0.25f, y1, z + 0.5f), V(x - 0.25f, y1, z - 0.5f), V(x - 0.25f, y0, z - 0.5f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            mb.Box(V(x - 0.29f, y1, z - 0.54f), V(x + 0.29f, y1 + 0.09f, z + 0.54f), red);
            foreach (var s in new[] { -1f, 1f })
                foreach (var e in new[] { -1f, 1f })
                {
                    float hz = z + e * 0.4f, hx = x + s * 0.25f;
                    mb.Box(V(Mathf.Min(hx, hx + s * 0.07f), top + 1.02f, hz - 0.05f), V(Mathf.Max(hx, hx + s * 0.07f), top + 1.2f, hz + 0.05f), black);
                    mb.Box(V(Mathf.Min(hx + s * 0.03f, hx + s * 0.1f), top + 1.12f, hz - 0.03f), V(Mathf.Max(hx + s * 0.03f, hx + s * 0.1f), top + 1.34f, hz + 0.03f), K.Plain("nozzle" + e, e < 0 ? new Color(0.1f, 0.35f, 0.12f) : new Color(0.08f, 0.08f, 0.09f), 0.5f));
                    var p0 = V(x + s * 0.2f, y1 - 0.02f, z + e * 0.46f);
                    var p1 = V(x + s * 0.75f, top + 0.05f, z + e * 0.5f);
                    var p2 = V(hx + s * 0.08f, top + 1.32f, hz);
                    var pts = new List<Vector3>();
                    for (int i = 0; i <= 16; i++)
                    {
                        float t = i / 16f;
                        pts.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2);
                    }
                    mb.Tube(rubber, pts, 0.014f, 6);
                }
            K.Put($"Pump {x},{z}", mb, V(x, top, z), parent, MapKit.Col.Box, 3f);
        }

        // an invisible wall on layer 2 (Ignore Raycast): stops walking, not the game's bullets nor Sanguine's rays (blood), which skip that layer
        static GameObject Blocker(string name, Vector3 mn, Vector3 mx, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = (mn + mx) * 0.5f;
            go.layer = 2;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(Mathf.Abs(mx.x - mn.x), Mathf.Abs(mx.y - mn.y), Mathf.Abs(mx.z - mn.z));
            return go;
        }

        // ------------------------------------------------------------------ the easter egg (owner's idea, one on every map): Token
        // Femtanyl's character, as on the burger cover (owner's pick of two: pale blue-grey, a big head with two tall pointed ears, eyes
        // shut, mouth open, sweating, holding up a burger on a plate). A little figure ~30 cm tall, sitting on the cardboard boxes behind
        // the store, facing away from the wall. Named "Token": the game side says so when you find it (GasStationMap / FlowCore.Hazards.cs).
        static void Token() => MapToken.Make(K, V(1.3f, 0.84f, 30.08f), 20f);

        // ------------------------------------------------------------------ hazards (stage 2): what the game side puts in when things burn or blow up
        // Templates under an inactive "Hazard parts", each built round its own origin. The game side (GasStationMap, FlowCore.Hazards.cs) copies
        // them in where a pump, a tank or a can went: a pump's wreck (its origin = the pump's foot, the island's top), soot under, round and over
        // it, the pieces a pump throws, a tank's shards, a small soot mark (its origin on the floor).
        static void HazardParts()
        {
            var hp = new GameObject("Hazard parts").transform; hp.SetParent(K.Root, false);
            var charMetal = K.Plain("charmetal", new Color(0.05f, 0.045f, 0.04f), 0.22f, 0.35f);
            var charRust = K.Plain("charrust", new Color(0.17f, 0.075f, 0.04f), 0.12f, 0.15f);
            var burntRed = K.Plain("burntred", new Color(0.24f, 0.045f, 0.035f), 0.2f, 0.1f);
            var charConcrete = K.Surface("Concrete046", 2.5f, new Color(0.17f, 0.16f, 0.15f), key: "charconcrete");
            var charRubber = K.Plain("charrubber", new Color(0.025f, 0.023f, 0.021f), 0.08f);
            var pumpBurnt = K.Glow("pumpburnt", new Color(0.3f, 0.28f, 0.27f), Color.black, bakes: false, albedoTex: $"{K.Src}/Signs/pump.png", smooth: 0.2f);
            var shardWhite = K.Plain("tankshard", new Color(0.34f, 0.32f, 0.3f), 0.25f, 0.3f);   // (its paint mostly burnt off)
            var soot = K.DecalMat("soot", new Color(0.016f, 0.013f, 0.011f), 0.93f);
            var sootFaint = K.DecalMat("sootfaint", new Color(0.02f, 0.017f, 0.014f), 0.72f, 0.3f);
            var amb = new Color(0.22f, 0.16f, 0.1f);           // (not baked: this, the lamps and its own fire light it)
            var rr = new System.Random(5);
            float R() => (float)rr.NextDouble();
            void Both(MB mb, Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0 = 0, float u1 = 1, float v1 = 1)
            {
                mb.Quad(m, a, b, c, d, V2(u0, 0), V2(u0, v1), V2(u1, v1), V2(u1, 0));
                mb.Quad(m, d, c, b, a, V2(u1, 0), V2(u1, v1), V2(u0, v1), V2(u0, 0));
            }

            // the wreck: the plinth scorched; the housing's sheets torn off at uneven heights and bent out; corner posts, pipes, the meter block,
            // the filter, hoses melted down onto the island
            var w = new MB(K);
            w.Box(V(-0.32f, 0, -0.55f), V(0.32f, 0.25f, 0.55f), charConcrete);
            void Sheet(Vector3 a, Vector3 b, Vector3 outN, int strips, float hMin, float hMax)
            {
                var h = new float[strips + 1]; var bend = new float[strips + 1];
                for (int k = 0; k <= strips; k++) { float u = R(); h[k] = Mathf.Lerp(hMin, hMax, u * u); bend[k] = 0.06f + 0.34f * R(); }
                for (int k = 0; k < strips; k++)
                {
                    if (R() < 0.12f) continue;                  // a strip blown away
                    var p0 = Vector3.Lerp(a, b, k / (float)strips); var p1 = Vector3.Lerp(a, b, (k + 1) / (float)strips);
                    var m = R() < 0.3f ? charRust : charMetal;
                    // two rows: straight up to half, then curling out
                    // (curling out and over: the top folded down past the half)
                    Vector3 q0 = p0 + Vector3.up * (h[k] * 0.55f) + outN * (bend[k] * 0.3f), q1 = p1 + Vector3.up * (h[k + 1] * 0.55f) + outN * (bend[k + 1] * 0.3f);
                    Vector3 t0 = p0 + Vector3.up * (h[k] * (0.45f + 0.4f * R())) + outN * (bend[k] * 1.7f), t1 = p1 + Vector3.up * (h[k + 1] * (0.45f + 0.4f * R())) + outN * (bend[k + 1] * 1.7f);
                    Both(w, m, p0, q0, q1, p1, 0, 1, 0.5f);
                    Both(w, m, q0, t0, t1, q1, 0, 1, 0.5f);
                }
            }
            Sheet(V(0.25f, 0.25f, -0.5f), V(0.25f, 0.25f, 0.5f), Vector3.right, 8, 0.08f, 0.8f);
            Sheet(V(-0.25f, 0.25f, 0.5f), V(-0.25f, 0.25f, -0.5f), Vector3.left, 8, 0.08f, 0.8f);
            Sheet(V(-0.25f, 0.25f, -0.5f), V(0.25f, 0.25f, -0.5f), Vector3.back, 3, 0.06f, 0.5f);
            Sheet(V(0.25f, 0.25f, 0.5f), V(-0.25f, 0.25f, 0.5f), Vector3.forward, 3, 0.06f, 0.5f);
            foreach (var (cx, cz) in new[] { (0.24f, 0.49f), (-0.24f, 0.49f), (0.24f, -0.49f), (-0.24f, -0.49f) })
            {
                var p = V(cx, 0.25f, cz); var o = new Vector3(Mathf.Sign(cx), 0, Mathf.Sign(cz)).normalized;
                float hh = 0.5f + 0.75f * R();
                w.Tube(charMetal, new[] { p, p + Vector3.up * (hh * 0.6f), p + Vector3.up * hh + o * (0.05f + 0.12f * R()) }, 0.016f, 6);
            }
            w.Box(V(-0.13f, 0.25f, -0.12f), V(0.13f, 0.6f, 0.12f), charMetal);
            w.Cyl(charRust, V(0.1f, 0.25f, 0.3f), 0.055f, 0.22f, 10);
            for (int k = 0; k < 3; k++)
            {
                var p = V(-0.12f + 0.12f * k, 0.25f, -0.32f + 0.05f * k);
                var side = new Vector3(R() - 0.5f, 0, R() - 0.5f).normalized;
                w.Tube(charMetal, new[] { p, p + Vector3.up * (0.35f + 0.2f * R()), p + Vector3.up * (0.55f + 0.35f * R()) + side * 0.12f }, 0.016f + 0.01f * R(), 8);
            }
            foreach (var s in new[] { -1f, 1f })
                w.Tube(charRubber, new[] { V(s * 0.26f, 0.85f, s * 0.4f), V(s * 0.42f, 0.45f, s * 0.46f), V(s * 0.5f, 0.12f, s * 0.5f), V(s * 0.56f, 0.03f, s * 0.36f) }, 0.016f, 6);
            K.Put("Pump wreck", w, Vector3.zero, hp, MapKit.Col.Mesh, 1f, shadows: true, baked: false, ambient: amb);

            // the pieces a pump throws (copied in, given a Rigidbody, thrown; each its own collider)
            var deb = new GameObject("Pump debris").transform; deb.SetParent(hp, false);
            var cap = new MB(K);
            cap.Box(V(-0.29f, -0.045f, -0.54f), V(0.29f, 0.045f, 0.54f), burntRed, burntRed, burntRed, charMetal, burntRed, burntRed);
            K.Put("Cap", cap, Vector3.zero, deb, MapKit.Col.Box, 1f, true, false, amb);
            var pan = new MB(K);
            pan.Box(V(-0.012f, -0.8f, -0.5f), V(0.012f, 0.8f, 0.5f), charMetal);
            pan.Quad(pumpBurnt, V(0.0125f, -0.8f, -0.5f), V(0.0125f, 0.8f, -0.5f), V(0.0125f, 0.8f, 0.5f), V(0.0125f, -0.8f, 0.5f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Panel", pan, Vector3.zero, deb, MapKit.Col.Box, 1f, true, false, amb);
            var blk = new MB(K);
            blk.Box(V(-0.13f, -0.17f, -0.11f), V(0.13f, 0.17f, 0.11f), charMetal);
            blk.Cyl(charRust, V(0.05f, 0.17f, 0f), 0.04f, 0.08f, 8);
            K.Put("Block", blk, Vector3.zero, deb, MapKit.Col.Box, 1f, true, false, amb);
            var sh = new MB(K);
            {
                var zs = new[] { -0.2f, -0.07f, 0.05f, 0.19f }; var xs = new[] { 0f, 0.07f, -0.04f, 0.05f };
                for (int k = 0; k < 3; k++)
                    Both(sh, k == 1 ? charRust : charMetal, V(xs[k], -0.2f, zs[k]), V(xs[k] + 0.03f, 0.21f, zs[k]), V(xs[k + 1] - 0.02f, 0.18f, zs[k + 1]), V(xs[k + 1], -0.22f, zs[k + 1]));
            }
            K.Put("Sheet", sh, Vector3.zero, deb, MapKit.Col.Box, 1f, true, false, amb);
            var hose = new MB(K);
            hose.Tube(charRubber, new[] { V(-0.35f, 0.02f, -0.05f), V(-0.15f, 0.06f, 0.06f), V(0.05f, 0f, 0.02f), V(0.22f, -0.04f, -0.06f), V(0.33f, 0f, 0f) }, 0.016f, 6);
            hose.Box(V(0.33f, -0.03f, -0.03f), V(0.45f, 0.05f, 0.03f), charMetal);
            K.Put("Hose", hose, Vector3.zero, deb, MapKit.Col.Box, 1f, true, false, amb);

            // a propane tank's shards: curved pieces of its shell (white outside, scorched inside), its valve
            var tsh = new GameObject("Tank shards").transform; tsh.SetParent(hp, false);
            void Shard(string name, float arcDeg, float hgt, int seg)
            {
                var mb = new MB(K);
                float r = 0.15f, a0 = -arcDeg * 0.5f * Mathf.Deg2Rad, da = arcDeg * Mathf.Deg2Rad / seg;
                var mid = V(r, 0, 0);
                var lo = new float[seg + 1]; var hi = new float[seg + 1];
                for (int k = 0; k <= seg; k++) { lo[k] = -hgt * 0.5f + 0.04f * R(); hi[k] = hgt * 0.5f - 0.05f * R(); }
                for (int k = 0; k < seg; k++)
                {
                    float x0 = r * Mathf.Cos(a0 + da * k) - r, z0 = r * Mathf.Sin(a0 + da * k), x1 = r * Mathf.Cos(a0 + da * (k + 1)) - r, z1 = r * Mathf.Sin(a0 + da * (k + 1));
                    mb.Quad(shardWhite, V(x0, lo[k], z0), V(x0, hi[k], z0), V(x1, hi[k + 1], z1), V(x1, lo[k + 1], z1), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                    mb.Quad(charMetal, V(x1, lo[k + 1], z1), V(x1, hi[k + 1], z1), V(x0, hi[k], z0), V(x0, lo[k], z0), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                }
                K.Put(name, mb, Vector3.zero, tsh, MapKit.Col.Box, 1f, true, false, amb);
            }
            Shard("Tank shard", 80f, 0.3f, 6);
            Shard("Tank shard small", 48f, 0.17f, 4);
            var valve = new MB(K);
            valve.Cyl(charMetal, V(0, -0.04f, 0), 0.028f, 0.08f, 10);
            valve.Box(V(-0.06f, 0.04f, -0.012f), V(0.06f, 0.06f, 0.012f), charRust);
            K.Put("Tank valve", valve, Vector3.zero, tsh, MapKit.Col.Box, 1f, true, false, amb);

            // soot: a pump's (round it on the apron, on the island's top, under the canopy over it) and a small one (a tank's, a can's)
            var sc = new MB(K);
            sc.Quad(soot, V(-2.6f, -0.176f, -2.6f), V(-2.6f, -0.176f, 2.6f), V(2.6f, -0.176f, 2.6f), V(2.6f, -0.176f, -2.6f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            sc.Quad(soot, V(-0.64f, 0.004f, -1.15f), V(-0.64f, 0.004f, 1.15f), V(0.64f, 0.004f, 1.15f), V(0.64f, 0.004f, -1.15f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            sc.Quad(sootFaint, V(-1.8f, 4.416f, -1.8f), V(-1.8f, 4.416f, 1.8f), V(1.8f, 4.416f, 1.8f), V(1.8f, 4.416f, -1.8f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Scorch", sc, Vector3.zero, hp, MapKit.Col.None, 1f, shadows: false, baked: false);
            var ss = new MB(K);
            ss.Quad(soot, V(-1.2f, 0.004f, -1.2f), V(-1.2f, 0.004f, 1.2f), V(1.2f, 0.004f, 1.2f), V(1.2f, 0.004f, -1.2f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Scorch small", ss, Vector3.zero, hp, MapKit.Col.None, 1f, shadows: false, baked: false);

            hp.gameObject.SetActive(false);
        }

        // bench only: what is left once a pump and some tanks blew up (the parts the game side puts in), pictures "aftermath" and "aftermath2"
        static void Aftermath(string dir)
        {
            var all = K.Root.GetComponentsInChildren<Transform>(true);
            Transform Named(string n) => all.FirstOrDefault(x => x.name == n);
            var hp = Named("Hazard parts");
            var pump = Named("Pump -3.2,2.9");
            if (hp == null || pump == null) { Debug.LogWarning("MAP: no hazard parts / pump to show"); return; }
            var made = new List<GameObject>();
            var hidden = new List<GameObject>();
            var r = new System.Random(3);
            float R() => (float)r.NextDouble();
            GameObject Copy(string n, Vector3 p, Quaternion q)
            {
                var src = hp.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == n);
                if (src == null) { Debug.LogWarning($"MAP: no hazard part {n}"); return null; }
                var go = UnityEngine.Object.Instantiate(src.gameObject, K.Root);
                go.transform.SetPositionAndRotation(p, q);
                go.SetActive(true);
                made.Add(go);
                return go;
            }
            Vector3 b = pump.position;
            pump.gameObject.SetActive(false); hidden.Add(pump.gameObject);
            Copy("Pump wreck", b, Quaternion.identity);
            Copy("Scorch", b, Quaternion.identity);
            Copy("Cap", V(-5.3f, 0.045f, 1.2f), Quaternion.Euler(0, 35, 0));
            Copy("Panel", V(-4.6f, 0.013f, 4.9f), Quaternion.Euler(0, 70, 90));
            Copy("Panel", V(-6.1f, 0.013f, 2.9f), Quaternion.Euler(0, -20, -90));
            Copy("Block", V(-4.2f, 0.11f, 0.6f), Quaternion.Euler(90, 20, 0));
            for (int k = 0; k < 3; k++) Copy("Sheet", V(-4.4f - 1.6f * R(), 0.05f, 1.6f + 2.5f * R()), Quaternion.Euler(0, 360 * R(), 80 + 20 * R()));
            Copy("Hose", V(-5.0f, 0.02f, 3.8f), Quaternion.Euler(0, 120, 0));
            MapBake.Shot(dir, "aftermath", new Vector3(-7.4f, 1.6f, 0.4f), new Vector3(-3.6f, 0.6f, 3.2f));
            // tanks: three gone, their shards about, soot at the cage
            foreach (var n in new[] { "Propane tank 2", "Propane tank 3", "Propane tank 7" }) { var t = Named(n); if (t != null) { t.gameObject.SetActive(false); hidden.Add(t.gameObject); } }
            Copy("Scorch small", V(-7.9f, 0.15f, 13.6f), Quaternion.identity);
            Copy("Tank shard", V(-6.4f, 0.17f, 12.4f), Quaternion.Euler(0, 40, 90));
            Copy("Tank shard", V(-7.3f, 0.17f, 11.8f), Quaternion.Euler(0, 160, 85));
            Copy("Tank shard small", V(-8.6f, 0.17f, 12.2f), Quaternion.Euler(0, 75, 95));
            Copy("Tank valve", V(-6.9f, 0.17f, 12.9f), Quaternion.Euler(0, 15, 90));
            MapBake.Shot(dir, "aftermath2", new Vector3(-5.6f, 1.6f, 10.4f), new Vector3(-8f, 0.6f, 13.4f));
            foreach (var go in made) UnityEngine.Object.DestroyImmediate(go);
            foreach (var go in hidden) go.SetActive(true);
        }

        // ------------------------------------------------------------------ the store
        const float SX = 6.5f, SZ0 = 15f, SZ1 = 23.5f, SH = 4.2f;   // walls' outside

        static void Store()
        {
            var s = new GameObject("Store").transform; s.SetParent(K.Root, false);
            const float fl = 0.15f;
            var mb = new MB(K);
            mb.Box(V(-SX, 0, SZ0), V(SX, fl, SZ1), sidewalk, sidewalk, checker, null, sidewalk, sidewalk);
            mb.Box(V(-9.2f, 0, 13f), V(9.2f, fl, SZ0), sidewalk, sidewalk, sidewalk, null, null, sidewalk);
            K.Put("Store floor", mb, V(0, 0, 18), s, MapKit.Col.Mesh, 2f);
            var rp = new MB(K);
            rp.Quad(sidewalk, V(-1.2f, 0.005f, 12.2f), V(-1.2f, fl, 13f), V(1.2f, fl, 13f), V(1.2f, 0.005f, 12.2f), V2(-0.6f, 0), V2(-0.6f, 0.4f), V2(0.6f, 0.4f), V2(0.6f, 0));
            rp.Tri(sidewalk, V(-1.2f, 0, 12.2f), V(-1.2f, 0, 13f), V(-1.2f, fl, 13f), V2(0, 0), V2(0.4f, 0), V2(0.4f, 0.07f));
            rp.Tri(sidewalk, V(1.2f, 0, 13f), V(1.2f, 0, 12.2f), V(1.2f, fl, 13f), V2(0, 0), V2(0.4f, 0), V2(0, 0.07f));
            K.Put("Ramp", rp, V(0, 0, 12.6f), s, MapKit.Col.Mesh, 2f);
            // walls: brick outside, shopWall in. The front: left pier, window, door, window, a solid part (vending machines before it), a dark band over all
            float wl0 = -5.7f, wl1 = -1.15f, wr0 = 1.15f, wr1 = 3.4f, sill = 0.7f, head = 2.8f, fz = SZ0 + 0.25f;
            var w = new MB(K);
            Factory.Wall(w, true, SZ1 - 0.25f, SZ1, -SX, SX, fl, SH, BRH, shopWall, backPaint, shopWall, brick, brick, (2.05f, 2.95f, fl, 2.25f), (4.3f, 5.3f, fl, 2.25f));
            w.Box(V(-SX, fl, SZ0), V(-SX + 0.25f, SH, SZ1 - 0.25f), shopWall, brick, roof, null, null, null);
            w.Box(V(SX - 0.25f, fl, SZ0), V(SX, SH, SZ1 - 0.25f), brick, shopWall, roof, null, null, null);
            w.Box(V(-SX, fl, SZ0), V(wl0, head, fz), shopWall, null, null, null, shopWall, brick);
            w.Box(V(wr1, fl, SZ0), V(SX, head, fz), null, shopWall, null, null, shopWall, brick);
            w.Box(V(wl0, fl, SZ0), V(wl1 - 0.1f, sill, fz), null, null, brick, null, shopWall, brick);
            w.Box(V(wr0 + 0.1f, fl, SZ0), V(wr1, sill, fz), null, null, brick, null, shopWall, brick);
            w.Box(V(-SX, head, SZ0), V(SX, SH, fz), null, null, roof, shopWall, shopWall, eifs);
            K.Put("Store walls", w, V(0, 2, 19), s, MapKit.Col.Mesh, 1.6f);
            // window frames (dark bronze), glass
            // (stage 2) each bay its own pane, so the game's glass (Glass1081, given these in the game) breaks them one by one; the glass has no
            // collider (the game's bullets find panes themselves), an invisible blocker behind each keeps you out until it breaks
            var fr = new MB(K);
            var gl = new MB(K);
            int blockers = 0;
            void Run(float a, float b, int panes)
            {
                fr.Box(V(a, sill, SZ0 + 0.06f), V(b, sill + 0.06f, SZ0 + 0.19f), bronze);
                fr.Box(V(a, head - 0.06f, SZ0 + 0.06f), V(b, head, SZ0 + 0.19f), bronze);
                for (int i = 0; i <= panes; i++)
                {
                    float x = Mathf.Lerp(a, b, i / (float)panes);
                    fr.Box(V(x - 0.035f, sill + 0.06f, SZ0 + 0.06f), V(x + 0.035f, head - 0.06f, SZ0 + 0.19f), bronze);
                }
                for (int i = 0; i < panes; i++)
                {
                    float xa = Mathf.Lerp(a, b, i / (float)panes) + 0.03f, xb = Mathf.Lerp(a, b, (i + 1) / (float)panes) - 0.03f;
                    gl.Quad(glass, V(xa, sill + 0.06f, SZ0 + 0.12f), V(xa, head - 0.06f, SZ0 + 0.12f), V(xb, head - 0.06f, SZ0 + 0.12f), V(xb, sill + 0.06f, SZ0 + 0.12f), V2(xa / 2, 0), V2(xa / 2, 1), V2(xb / 2, 1), V2(xb / 2, 0));
                    Blocker($"Glass blocker {blockers++}", V(xa, sill + 0.06f, SZ0 + 0.1f), V(xb, head - 0.06f, SZ0 + 0.14f), s);
                }
            }
            Run(wl0, wl1 - 0.1f, 3);
            Run(wr0 + 0.1f, wr1, 2);
            fr.Box(V(wl1 - 0.1f, fl, SZ0 + 0.04f), V(wl1, head, SZ0 + 0.21f), bronze);
            fr.Box(V(wr0, fl, SZ0 + 0.04f), V(wr0 + 0.1f, head, SZ0 + 0.21f), bronze);
            fr.Box(V(wl1, 2.45f, SZ0 + 0.04f), V(wr0, 2.51f, SZ0 + 0.21f), bronze);
            gl.Quad(glass, V(wl1, 2.51f, SZ0 + 0.12f), V(wl1, head, SZ0 + 0.12f), V(wr0, head, SZ0 + 0.12f), V(wr0, 2.51f, SZ0 + 0.12f), V2(0, 0), V2(0, 0.2f), V2(1, 0.2f), V2(1, 0));
            // the glass doors stand open against the walk
            foreach (var sx in new[] { -1f, 1f })
            {
                var hinge = V(sx * 1.15f, fl, SZ0);
                float tz = hinge.z - 1.1f, xa = Mathf.Min(hinge.x, hinge.x + sx * 0.05f), xb = Mathf.Max(hinge.x, hinge.x + sx * 0.05f);
                var dd = new MB(K);
                dd.Box(V(xa, fl, hinge.z - 0.07f), V(xb, 2.43f, hinge.z), bronze);
                dd.Box(V(xa, fl, tz), V(xb, 2.43f, tz + 0.07f), bronze);
                dd.Box(V(xa, 2.33f, tz), V(xb, 2.43f, hinge.z), bronze);
                dd.Box(V(xa, fl, tz), V(xb, fl + 0.28f, hinge.z), bronze);
                dd.Box(V(xa - 0.04f, 0.95f, tz + 0.1f), V(xb + 0.04f, 1.25f, tz + 0.13f), galv);
                var glassDoor = new MB(K);
                float gx = hinge.x + sx * 0.025f;
                glassDoor.Quad(glass, V(gx, fl + 0.28f, hinge.z - 0.07f), V(gx, 2.33f, hinge.z - 0.07f), V(gx, 2.33f, tz + 0.07f), V(gx, fl + 0.28f, tz + 0.07f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
                var door = K.Put($"Door {sx}", dd, hinge, s, MapKit.Col.Solid, 2f);
                K.Put($"Door glass {sx}", glassDoor, hinge, door.transform, MapKit.Col.None, 1f, shadows: false, baked: false);
            }
            K.Put("Window frames", fr, V(0, 1.6f, SZ0 + 0.1f), s, MapKit.Col.Mesh, 2f);
            K.Put("Window glass", gl, V(0, 1.6f, SZ0 + 0.12f), s, MapKit.Col.None, 1f, shadows: false, baked: false);
            // neon signs in the windows, posters, the store's name over them
            var sg = new MB(K);
            float gz = SZ0 + 0.16f;
            // (184, owner: "if you break the glass, the text there stays": each a thing of its own, which comes down with its pane: "Glass sign N")
            int onGlass = 0;
            foreach (var (m0, c0, w0, h0, neon) in new[] { (open, V(-4.94f, 2.15f, gz), 1.15f, 0.58f, true), (nBeer, V(-1.96f, 1.95f, gz), 1.05f, 0.52f, true), (n24, V(1.79f, 2.15f, gz), 0.95f, 0.48f, true), (nLotto, V(2.86f, 2.15f, gz), 0.9f, 0.45f, true), (poster1, V(-3.42f, 1.25f, SZ0 + 0.135f), 0.6f, 0.9f, false) })
            {
                var one = new MB(K); Panel(one, m0, c0, Vector3.right, w0, h0);
                if (neon) one.Picture(m0, c0 + V(w0 / 2, -h0 / 2, 0.006f), c0 + V(w0 / 2, h0 / 2, 0.006f), c0 + V(-w0 / 2, h0 / 2, 0.006f), c0 + V(-w0 / 2, -h0 / 2, 0.006f), 1f, 0f, 0f, 1f);      // (seen from inside: mirrored)
                else Panel(one, bronze, c0 + V(0, 0, 0.004f), Vector3.left, w0, h0);
                K.Put($"Glass sign {onGlass++}{(neon ? " neon" : "")}", one, c0, s, MapKit.Col.None, 2f, shadows: false, baked: false);
            }
            // (184: "open 24 hours" hung in the air in the open doorway: on the open door's pane now)
            Panel(sg, hours, V(-1.166f, 1.62f, 14.45f), Vector3.forward, 0.34f, 0.34f); Panel(sg, bronze, V(-1.170f, 1.62f, 14.45f), Vector3.back, 0.34f, 0.34f);
            // (177: their backs, from inside the shop: they were seen through)
            Panel(sg, nAtm, V(4.6f, 2.2f, SZ0 - 0.03f), Vector3.right, 0.7f, 0.35f);
            Panel(sg, storeSign, V(0, 3.48f, SZ0 - 0.03f), Vector3.right, 7.2f, 0.9f);
            K.Put("Store signs", sg, V(0, 2.5f, SZ0), s, MapKit.Col.None, 2f, shadows: false);
            // neon round the front: pink along the top and down the corners, cyan under the store's name, purple along the awning's lip
            var ne = new MB(K);
            float nz = SZ0 - 0.05f;
            Neon(ne, neonPink, V(-SX - 0.05f, 0.35f, nz), V(-SX - 0.05f, SH - 0.08f, nz), V(SX + 0.05f, SH - 0.08f, nz), V(SX + 0.05f, 0.35f, nz));
            Neon(ne, neonCyan, V(-SX + 0.3f, 2.98f, nz), V(SX - 0.3f, 2.98f, nz));
            Neon(ne, neonPurple, V(-7.45f, 2.58f, 13.27f), V(7.45f, 2.58f, 13.27f));
            K.Put("Neon", ne, V(0, 3, SZ0), s, MapKit.Col.None, 1f, shadows: false);
            // roof, awning over the walk with downlights
            var rf = new MB(K);
            rf.Box(V(-SX + 0.25f, 3.95f, SZ0 + 0.25f), V(SX - 0.25f, 4.08f, SZ1 - 0.25f), null, null, roof, null, null, null);
            rf.Box(V(-7.5f, 2.6f, 13.25f), V(7.5f, 2.82f, SZ0), bronze, bronze, roof, bronze, bronze, bronze);
            foreach (var x in new[] { -6f, -3f, 0f, 3f, 6f })
                rf.Disc(downlight, V(x, 2.598f, 14.1f), 0.1f, 12, false);
            K.Put("Roof and awning", rf, V(0, 3.5f, 19), s, MapKit.Col.Mesh, 1.4f);
            Interior(s, fl);
            BackRooms(s);
        }

        // (177) what stands in the shop: GasStationMart.cs
        // ------------------------------------------------------------------ outside
        static void Outside()
        {
            var o = new GameObject("Outside").transform; o.SetParent(K.Root, false);
            const float fl = 0.15f;
            // propane exchange cage, left of the store
            var cg = new MB(K);
            var cage = K.Plain("cage", new Color(0.16f, 0.22f, 0.18f), 0.4f, 0.5f);
            float x0 = -9.0f, x1 = -6.9f, z0 = 13.2f, z1 = 14.0f, top = fl + 1.75f;
            foreach (var (x, z) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1) }) cg.Box(V(x - 0.025f, fl, z - 0.025f), V(x + 0.025f, top, z + 0.025f), cage);
            foreach (var y in new[] { fl + 0.05f, fl + 0.9f })
                cg.Box(V(x0, y, z0), V(x1, y + 0.03f, z1), diamond);
            cg.Box(V(x0, top - 0.03f, z0), V(x1, top, z1), diamond);
            for (float x = x0 + 0.1f; x < x1 - 0.05f; x += 0.1f) cg.Box(V(x - 0.006f, fl + 0.05f, z0 - 0.01f), V(x + 0.006f, top, z0), cage);
            for (float z = z0 + 0.1f; z < z1 - 0.05f; z += 0.1f)
            {
                cg.Box(V(x0 - 0.01f, fl + 0.05f, z - 0.006f), V(x0, top, z + 0.006f), cage);
                cg.Box(V(x1, fl + 0.05f, z - 0.006f), V(x1 + 0.01f, top, z + 0.006f), cage);
            }
            foreach (var y in new[] { fl + 0.5f, fl + 1.35f }) cg.Box(V(x0, y, z0 - 0.02f), V(x1, y + 0.03f, z0), cage);
            Panel(cg, propane, V((x0 + x1) * 0.5f, top + 0.22f, z0 - 0.03f), Vector3.right, 1.3f, 0.41f); Panel(cg, cage, V((x0 + x1) * 0.5f, top + 0.22f, z0 - 0.026f), Vector3.left, 1.3f, 0.41f);
            // (its bars, shelves and top themselves: blood and rounds meet those; the blocker keeps bodies and the player out)
            K.Put("Propane cage", cg, V((x0 + x1) * 0.5f, 1, (z0 + z1) * 0.5f), o, MapKit.Col.Mesh, 2.5f);
            Blocker("Cage blocker", V(x0 - 0.03f, fl, z0 - 0.04f), V(x1 + 0.03f, top, z1 + 0.03f), o);
            int tk = 0;
            foreach (var y in new[] { fl + 0.08f, fl + 0.93f })
                for (int i = 0; i < 5; i++)
                {
                    var tank = K.Model("propane_tank", V(x0 + 0.24f + i * 0.4f, y, (z0 + z1) * 0.5f), (float)rng.NextDouble() * 360f, 0.55f, o, MapKit.Col.Hull, 2f);        // (a Rigidbody in the game when it takes off)
                    if (tank != null) tank.name = $"Propane tank {tk++}";
                }
            var can1 = K.Model("plastic_jerrycan", V(-6.5f, fl, 14.3f), 200f, 0.42f, o, MapKit.Col.Box, 2f);
            if (can1 != null) can1.name = "Jerrycan plastic";
            var can2 = K.Model("metal_jerrycan", V(-8.6f, fl, 14.5f), 90f, 0.47f, o, MapKit.Col.Box, 2f);
            if (can2 != null) can2.name = "Jerrycan metal";
            // vending machines before the store's solid front, the ice chest by the corner
            foreach (var (vx, m) in new[] { (3.75f, vendPop), (4.75f, vendZing) })
            {
                var vm = new MB(K);
                vm.Box(V(vx, fl, 14.25f), V(vx + 0.9f, fl + 1.85f, 15f), black, black, black, null, null, black);
                Panel(vm, m, V(vx + 0.45f, fl + 0.925f, 14.245f), Vector3.right, 0.9f, 1.8f);
                K.Put($"Vending {vx}", vm, V(vx + 0.45f, 1, 14.6f), o, MapKit.Col.Box, 3f);
            }
            var ic = new MB(K);
            ic.Box(V(7.2f, fl, 13.15f), V(9.0f, fl + 1.9f, 14.0f), white);
            Panel(ic, ice, V(8.1f, fl + 1.45f, 13.145f), Vector3.right, 1.6f, 0.8f);
            K.Put("Ice chest", ic, V(8.1f, 1, 13.6f), o, MapKit.Col.Box, 2.5f);
            K.Model("plastic_monobloc_chair_01", V(9.6f, 0, 12.4f), 200f, 0.8f, o, MapKit.Col.Box, 2f, baked: false, ambient: AmbOut);
            // a car beside the store, hydrant, the air machine
            K.Model("covered_car", V(-12.9f, 0, 18.6f), 0f, 1.41f, o, MapKit.Col.Mesh, 1.2f);
            K.Model("fire_hydrant", V(-14.9f, 0, -2.8f), 30f, 0.8f, o, MapKit.Col.Box, 2f, keep: "fire_hydrant");
            var air = new MB(K);
            air.Box(V(14.6f, 0, 11.8f), V(15.1f, 1.45f, 12.2f), redMetal);
            air.Tube(rubber, new[] { V(14.6f, 1.1f, 12f), V(14.2f, 0.8f, 12f), V(14.1f, 0.3f, 12.1f), V(14.3f, 0.05f, 12.4f), V(14.6f, 0.3f, 12.3f) }, 0.012f, 6);
            K.Put("Air machine", air, V(14.8f, 0.7f, 12f), o, MapKit.Col.Box, 2f);
            // behind the store: dumpster, bags, crates, boxes, a tyre; the utility box, AC units on the roof, wall lamps
            K.Model("metal_trash_can", V(10.2f, 0, 24.6f), 180f, 0.9f, o, MapKit.Col.Box, 1.5f, keep: "metal_trash_can_rust");
            for (int i = 0; i < 3; i++) K.Model("trashbag", V(8.4f + i * 0.5f, 0, 24.2f + (i % 2) * 0.4f), i * 70f, 0.5f, o, MapKit.Col.Box, 2f);
            for (int i = 0; i < 3; i++) K.Model("plastic_crate_01", V(0.2f, i * 0.3f, 30.0f), i * 8f, 0.3f, o, MapKit.Col.Box, 2f);
            for (int i = 0; i < 4; i++) K.Model("cardboard_box_01", V(1.3f + (i % 2) * 0.55f, (i / 2) * 0.42f, 30.1f), i * 23f, 0.42f, o, MapKit.Col.Box, 2f);
            K.Model("old_tyre", V(12.4f, 0, 24.6f), 0f, 0.65f, o, MapKit.Col.Box, 2f);
            K.Model("utility_box_01", V(6.85f, 0, 21.4f), 90f, 1.2f, o, MapKit.Col.Box, 2f);
            // (184, owner: they float: a thin pipe hangs down under the model, and that stood on the roof. Its body stands on a base now)
            foreach (var (p, yaw, which) in new[] { (V(-3f, 4.08f, 20f), 0f, "exterior_aircon_unit"), (V(2.5f, 4.08f, 21.5f), 90f, "exterior_aircon_unit_rusted_02") })
            {
                var ac = K.Model("exterior_aircon_unit", p, yaw, 0.95f, o, MapKit.Col.Box, 1.5f, keep: which);
                if (ac == null) continue;
                var pts = new List<Vector3>();
                foreach (var mf in ac.GetComponentsInChildren<MeshFilter>()) foreach (var q in mf.sharedMesh.vertices) pts.Add(mf.transform.TransformPoint(q));
                // the body: the widest slice of it, and all that is nearly as wide
                float y0 = 9e9f, y1 = -9e9f; foreach (var q in pts) { y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
                const int S = 40; var lo = new Vector2[S]; var hi = new Vector2[S]; for (int i = 0; i < S; i++) { lo[i] = V2(9e9f, 9e9f); hi[i] = V2(-9e9f, -9e9f); }
                foreach (var q in pts) { int i = Mathf.Clamp((int)((q.y - y0) / (y1 - y0) * S), 0, S - 1); lo[i] = Vector2.Min(lo[i], V2(q.x, q.z)); hi[i] = Vector2.Max(hi[i], V2(q.x, q.z)); }
                float Area(int i) => Mathf.Max(0f, hi[i].x - lo[i].x) * Mathf.Max(0f, hi[i].y - lo[i].y);
                float most = 0f; for (int i = 0; i < S; i++) most = Mathf.Max(most, Area(i));
                int foot = 0; while (foot < S - 1 && Area(foot) < most * 0.45f) foot++;
                float under = foot * (y1 - y0) / S;
                ac.transform.position += Vector3.down * (under - 0.13f);
                var bs = new MB(K); var a = lo[foot]; var b = hi[foot];
                foreach (var z in new[] { a.y + 0.04f, b.y - 0.12f }) bs.Box(V(a.x - 0.05f, 4.08f, z), V(b.x + 0.05f, 4.215f, z + 0.08f), galv);
                K.Put("AC base", bs, V((a.x + b.x) / 2, 4.15f, (a.y + b.y) / 2), o, MapKit.Col.Mesh, 1f);
                Debug.Log($"MAP: AC unit let down {under - 0.13f:0.00} m onto its base ({foot} of {S} slices are only its pipe)");
            }
            K.Model("water_manhole_cover", V(-6f, 0, -9.6f), 0f, 0f, o, MapKit.Col.None, 1f);
            foreach (var (p, yaw) in new[] { (V(SX + 0.05f, 3.3f, 19.5f), 90f), (V(-SX - 0.05f, 3.3f, 19.5f), -90f), (V(3f, 3.05f, BZ + 0.05f), 0f) })
                K.Model("security_light", p, yaw, 0.3f, o, MapKit.Col.None, 2f);
            PriceSign(o);
        }

        static void PriceSign(Transform parent)
        {
            var mb = new MB(K);
            float cx = 12.8f, cz = -4.3f;
            mb.Box(V(cx - 1.15f, 0, cz - 0.45f), V(cx + 1.15f, 0.45f, cz + 0.45f), sidewalk);
            foreach (var lx in new[] { cx - 0.85f, cx + 0.6f }) mb.Box(V(lx - 0.05f, 0.45f, cz - 0.12f), V(lx + 0.25f, 2.8f, cz + 0.12f), grey);
            mb.Box(V(cx - 1.1f, 2.8f, cz - 0.22f), V(cx + 1.1f, 7.2f, cz + 0.22f), grey, grey, roof, grey, null, null);
            Panel(mb, priceSign, V(cx, 5.0f, cz - 0.221f), Vector3.right, 2.2f, 4.4f);
            Panel(mb, priceSign, V(cx, 5.0f, cz + 0.221f), Vector3.left, 2.2f, 4.4f);
            K.Put("Price sign", mb, V(cx, 3.5f, cz), parent, MapKit.Col.Box, 2f);
        }

        // ------------------------------------------------------------------ surroundings
        static void StreetLight(Transform s, float x, bool realtime)
        {
            var mb = new MB(K);
            mb.Cyl(galv, V(x, 0, -4.3f), 0.11f, 7.6f, 10, true);
            mb.Tube(galv, new[] { V(x, 7.2f, -4.3f), V(x, 7.55f, -5.2f), V(x, 7.6f, -6.6f) }, 0.05f, 8);
            mb.Box(V(x - 0.18f, 7.48f, -7.2f), V(x + 0.18f, 7.66f, -6.55f), K.Plain("lamphead", new Color(0.25f, 0.26f, 0.27f), 0.4f, 0.5f));
            mb.Quad(sodium, V(x - 0.14f, 7.475f, -7.15f), V(x + 0.14f, 7.475f, -7.15f), V(x + 0.14f, 7.475f, -6.6f), V(x - 0.14f, 7.475f, -6.6f), V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            K.Put($"Street light {x}", mb, V(x, 4, -5f), s, MapKit.Col.Box, 1f);
            var l = K.Lamp($"Street lamp {x}", LightType.Spot, V(x, 7.4f, -6.9f), Quaternion.Euler(80, 0, 0), Sodium, realtime ? 1.9f : 1.8f, 18f, 125f, false, realtime: realtime, parent: s, bounce: 0.8f);
            if (realtime) Pixel(l);
        }

        static void Surroundings()
        {
            var s = new GameObject("Surroundings").transform; s.SetParent(K.Root, false);
            StreetLight(s, -12.7f, true);
            StreetLight(s, 40f, false);
            // wooden poles with wires across the road
            var wires = new MB(K);
            var poles = new MB(K);
            float[] px = { -100, -60, -20, 20, 60, 100 };
            foreach (var x in px)
            {
                poles.Cyl(pole, V(x, 0, -15.5f), 0.14f, 10.5f, 8, true);
                poles.Box(V(x - 1.1f, 9.6f, -15.6f), V(x + 1.1f, 9.75f, -15.4f), pole);
            }
            for (int i = 0; i < px.Length - 1; i++)
                foreach (var off in new[] { -0.9f, 0f, 0.9f })
                {
                    var pts = new List<Vector3>();
                    for (int k = 0; k <= 16; k++)
                    {
                        float t = k / 16f;
                        pts.Add(V(Mathf.Lerp(px[i], px[i + 1], t), 9.8f - 1.1f * 4 * t * (1 - t), -15.5f + off * 0.1f));
                    }
                    wires.Tube(rubber, pts, 0.012f, 4);
                }
            K.Put("Utility poles", poles, V(0, 5, -15.5f), s, MapKit.Col.Mesh, 0.3f);
            K.Put("Wires", wires, V(0, 9, -15.5f), s, MapKit.Col.None, 0.05f, shadows: false, baked: false, ambient: AmbOut);
            // a black tree line round it all
            var spots = new List<Vector3>();
            void Scatter(float xa, float xb, float za, float zb, int n)
            {
                for (int i = 0; i < n; i++) spots.Add(V(Mathf.Lerp(xa, xb, (float)rng.NextDouble()), 0, Mathf.Lerp(za, zb, (float)rng.NextDouble())));
            }
            Scatter(-62, -27, -2, 70, 45);
            Scatter(27, 62, -2, 70, 45);
            Scatter(-27, 27, 34, 70, 30);
            Scatter(-110, 110, -40, -20, 50);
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
                Tree(tb, p, 8f + (float)rng.NextDouble() * 9f);
            }
            if (!tb.Empty) K.Put($"Trees {made}", tb, c0, s, MapKit.Col.None, 0.04f);
            // the edge of the playable ground: invisible walls
            var edge = new GameObject("Edge").transform; edge.SetParent(s, false);
            void Wall(Vector3 mn, Vector3 mx) { var go = new GameObject("Wall"); go.transform.SetParent(edge, false); var bc = go.AddComponent<BoxCollider>(); bc.center = (mn + mx) * 0.5f; bc.size = mx - mn; }
            Wall(V(-25, -1, -17), V(-24, 8, 34));
            Wall(V(24, -1, -17), V(25, 8, 34));
            Wall(V(-25, -1, -18), V(25, 8, -17));
            Wall(V(-25, -1, 34), V(25, 8, 35));
        }

        // a pine: trunk and stacked, uneven cones of needles
        static void Tree(MB mb, Vector3 p, float h)
        {
            float r0 = h * 0.018f;
            mb.Cyl(bark, p, r0, h * 0.35f, 6, false);
            int layers = 6;
            for (int i = 0; i < layers; i++)
            {
                float t0 = i / (float)layers, t1 = (i + 1.6f) / layers;
                float y0 = Mathf.Lerp(h * 0.18f, h * 0.92f, t0), y1 = Mathf.Lerp(h * 0.18f, h, Mathf.Min(1, t1));
                float r = h * 0.24f * (1 - t0 * 0.82f);
                int seg = 9;
                var apex = p + Vector3.up * y1 + V((float)rng.NextDouble() * 0.2f - 0.1f, 0, (float)rng.NextDouble() * 0.2f - 0.1f);
                float rot = (float)rng.NextDouble() * 6.28f;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = rot + k * 6.283f / seg, a1 = rot + (k + 1) * 6.283f / seg;
                    float ra = r * (0.78f + 0.4f * (float)rng.NextDouble()), rb = r * (0.78f + 0.4f * (float)rng.NextDouble());
                    var b0 = p + V(Mathf.Cos(a0) * ra, y0 - 0.25f * (float)rng.NextDouble(), Mathf.Sin(a0) * ra);
                    var b1 = p + V(Mathf.Cos(a1) * rb, y0 - 0.25f * (float)rng.NextDouble(), Mathf.Sin(a1) * rb);
                    mb.Tri(needles, b0, apex, b1, V2(0, 0), V2(0.5f, 1.5f), V2(1, 0));
                    mb.Tri(needles, b0, b1, p + Vector3.up * (y0 + 0.3f), V2(0, 0), V2(1, 0), V2(0.5f, 0.4f));
                }
            }
        }

        // ------------------------------------------------------------------ lights, sky, fog
        // (173) as the slaughterhouse's
        static float LightCurve => MapKit.Env("BENCH_CURVE", 0.74f);
        static float LightScale => MapKit.Env("BENCH_SCALE", 1.0f);
        static void Lights()
        {
            var l = new GameObject("Lights").transform; l.SetParent(K.Root, false);
            // under the canopy, sodium: over each island's two pumps (one with shadows), the middle lane and the outer lanes
            foreach (var x in new[] { -3.2f, 3.2f })
                foreach (var z in new[] { 2.4f, 6.6f })
                    Pixel(K.Lamp("Canopy lamp", LightType.Spot, V(x, 4.5f, z), Quaternion.Euler(90, 0, 0), Sodium, 1.45f, 9.5f, 132f, z < 4f, parent: l, bounce: 1.2f));
            foreach (var x in new[] { -5.6f, 0f, 5.6f })
                Pixel(K.Lamp("Canopy fill", LightType.Spot, V(x, 4.5f, 4.5f), Quaternion.Euler(90, 0, 0), Sodium, 0.8f, 9f, 150f, false, parent: l, bounce: 1.1f));
            // inside the store: cool white
            // (173) one live, with shadows; the others baked, as in the hospital: soft shadows under every shelf
            // (177) as its lamps hang now: one live over the middle aisle, a baked one at each other panel, warm ones under the checkout's canopy and over the coffee bar
            foreach (var (p, sh) in new[] { (V(-2.6f, 2.90f, 18.9f), true), (V(-5.1f, 2.90f, 17.1f), false), (V(-2.6f, 2.90f, 17.1f), false), (V(0.3f, 2.90f, 17.1f), false), (V(-5.1f, 2.90f, 20.7f), false), (V(-2.6f, 2.90f, 20.7f), false), (V(0.3f, 2.90f, 20.7f), false), (V(3.6f, 2.90f, 21.9f), false) })
            {
                var sl = K.Lamp("Store light", LightType.Spot, p, Quaternion.LookRotation(Vector3.down, Vector3.forward), new Color(1f, 0.96f, 0.88f), sh ? 1.15f : 1.45f, 6.5f, 158f, sh, realtime: sh, parent: l, bounce: 1.15f);
                if (sh) Pixel(sl);
            }
            foreach (var x in new[] { 2.85f, 4.5f, 5.6f }) foreach (var z in new[] { 16.6f, 18.2f, 19.8f }) K.Lamp("Checkout lamp", LightType.Spot, V(x, 2.49f, z), Quaternion.Euler(90, 0, 0), new Color(1f, 0.80f, 0.52f), 1.5f, 3.8f, 98f, false, realtime: false, parent: l);
            foreach (var z in new[] { 16.6f, 17.7f, 18.8f, 19.9f }) K.Lamp("Coffee bar lamp", LightType.Spot, V(IX0 + 0.14f, 1.77f, z), Quaternion.LookRotation(V(0.30f, -1f, 0f), Vector3.forward), new Color(1f, 0.86f, 0.62f), 1.0f, 2.4f, 130f, false, realtime: false, parent: l);
            foreach (var x in new[] { -5.2f, -3.0f, -0.8f }) K.Lamp("Cooler glow", LightType.Spot, V(x, 1.5f, 22.40f), Quaternion.LookRotation(Vector3.back), new Color(0.72f, 0.90f, 1f), 0.7f, 3.6f, 140f, false, realtime: false, parent: l);
            // the neon's light on whoever stands before the store (real time, no shadows)
            Pixel(K.Lamp("Neon pink", LightType.Point, V(-2.5f, 3.7f, 13.9f), Quaternion.identity, Pink, 0.85f, 7.5f, 60f, false, parent: l, bounce: 0.8f));
            Pixel(K.Lamp("Neon cyan", LightType.Point, V(2.5f, 2.7f, 13.8f), Quaternion.identity, Cyan, 0.7f, 6.5f, 60f, false, parent: l, bounce: 0.8f));
            // only baked: the neon's glow along the front, the window signs, under the awning, the wall lamps, the canopy band's spill
            foreach (var x in new[] { -6f, -2f, 2f, 6f })
            {
                K.Lamp("Neon glow pink", LightType.Point, V(x, 3.9f, 14.5f), Quaternion.identity, Pink, 1.1f, 5f, 60f, false, realtime: false, parent: l);
                K.Lamp("Neon glow cyan", LightType.Point, V(x * 0.9f, 2.75f, 14.5f), Quaternion.identity, Cyan, 0.9f, 4.5f, 60f, false, realtime: false, parent: l);
            }
            foreach (var (p, c) in new[] { (V(-4.94f, 2.1f, 14.7f), new Color(1f, 0.25f, 0.25f)), (V(-1.96f, 1.95f, 14.7f), new Color(1f, 0.75f, 0.2f)), (V(1.79f, 2.15f, 14.7f), Cyan), (V(2.86f, 2.15f, 14.7f), Pink), (V(4.6f, 2.2f, 14.6f), new Color(0.3f, 1f, 0.45f)) })
                K.Lamp("Sign glow", LightType.Point, p, Quaternion.identity, c, 0.8f, 2.6f, 60f, false, realtime: false, parent: l);
            foreach (var (vx, c) in new[] { (4.2f, new Color(1f, 0.25f, 0.2f)), (5.2f, new Color(0.3f, 0.5f, 1f)) })
                K.Lamp("Vending glow", LightType.Point, V(vx, 1.2f, 13.8f), Quaternion.identity, c, 0.7f, 2.5f, 60f, false, realtime: false, parent: l);
            foreach (var x in new[] { -6f, -3f, 0f, 3f, 6f })
                K.Lamp("Awning light", LightType.Spot, V(x, 2.55f, 14.1f), Quaternion.Euler(90, 0, 0), new Color(0.82f, 0.72f, 1f), 0.9f, 5f, 120f, false, realtime: false, parent: l);
            foreach (var (p, d) in new[] { (V(SX + 0.4f, 3.2f, 19.5f), V(1, -0.8f, 0)), (V(-SX - 0.4f, 3.2f, 19.5f), V(-1, -0.8f, 0)), (V(3f, 2.95f, BZ + 0.4f), V(0, -0.8f, 1)) })
                K.Lamp("Wall lamp", LightType.Spot, p, Quaternion.LookRotation(d), Sodium, 2.3f, 10f, 128f, false, realtime: false, parent: l);
            foreach (var (p, r) in new[] { (V(0, 4.2f, -0.6f), 6f), (V(0, 4.2f, 9.6f), 6f), (V(-7.6f, 4.2f, 4.5f), 5f), (V(7.6f, 4.2f, 4.5f), 5f) })
                K.Lamp("Band glow", LightType.Point, p, Quaternion.identity, Pink, 0.5f, r, 60f, false, realtime: false, parent: l);
            { // (173) their light in the air
                var ah = new MB(K); foreach (var x in new[] { -5.2f, -1.6f, 1.6f, 5.2f }) foreach (var z in new[] { 1.6f, 4.5f, 7.4f }) { ah.Halo(K.Air("canopy", Sodium * 0.12f), V(x, 4.48f, z), 0.95f); if (z == 4.5f) ah.Shaft(K.Air("canopy", Sodium * 0.030f, true), V(x, 4.5f, z), 0.3f, V(x, 0.6f, z), 1.9f); }      // (on the panels: Canopy())
                K.Put("Canopy haze", ah, V(0, 4f, 4.5f), l, MapKit.Col.None, 0.3f, false, false);
                var an = new MB(K); foreach (var x in new[] { -5f, -1.7f, 1.7f, 5f }) an.Halo(K.Air("pink", Pink * 0.055f), V(x, 3.75f, 14.3f), 2.0f); an.Halo(K.Air("wall", Sodium * 0.22f), V(SX + 0.3f, 3.15f, 19.5f), 0.8f); an.Halo(K.Air("wall", Sodium * 0.22f), V(-SX - 0.3f, 3.15f, 19.5f), 0.8f); an.Halo(K.Air("wall", Sodium * 0.22f), V(3f, 2.9f, BZ + 0.3f), 0.8f);
                K.Put("Neon haze", an, V(0, 3.5f, 16f), l, MapKit.Col.None, 0.3f, false, false);
            }
            BackLights(l);
            // a faint sky light (no moon): only baked
            K.Lamp("Sky", LightType.Directional, V(0, 30, 0), Quaternion.LookRotation(-new Vector3(-0.3f, 0.8f, 0.5f)), new Color(0.40f, 0.50f, 0.85f), 0.22f, 0f, 0f, false, realtime: false, parent: l);
            // reflection probes
            Probe(l, "Probe canopy", V(0, 2.4f, 4.5f), V(16, 5f, 11), 256, 2);
            Probe(l, "Probe store", V(0, 1.6f, 19.25f), V(12.5f, 2.9f, 8f), 256, 2);
            Probe(l, "Probe lot", V(0, 8, 10), V(420, 90, 420), 128, 0);      // (177: 140 x 130 m: the road, grass and trees past it mirrored the game's own bright sky: "everything becomes white in a square")
        }

        static void Pixel(Light l) { l.renderMode = LightRenderMode.ForcePixel; }

        static void Probe(Transform parent, string name, Vector3 c, Vector3 size, int res, int importance)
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

        // the sky on a sphere round the map, seen from inside (the game can't be given a skybox)
        static void Dome(Material sky, float r)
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
            mr.enabled = false;             // (on in the game: MapBake turns it on in the prefab; in the editor the skybox draws it)
        }

        // (also what GasStationMap.Night sets in the game: keep them the same)
        static void Atmosphere(Material sky)
        {
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.03f, 0.03f, 0.04f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.024f;
            RenderSettings.fogColor = new Color(0.016f, 0.015f, 0.018f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            var sun = K.Root.Find("Lights/Sky");
            if (sun != null) RenderSettings.sun = sun.GetComponent<Light>();
        }
    }
}
