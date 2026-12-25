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
    /// The slaughterhouse map ("Meridian Packing", plant 4), night, grimy: a meat plant at the edge of town. Owner's picks: grimy, flickering,
    /// medium. The building x -15..15, z 0..28 (floor 0.1 up); the yard before it (z -14..0) with the loading dock's open roller door (x -11..-7)
    /// and a door (x -1.6..-0.6). Inside:
    ///   kill floor  x -15..4,  z 0..20, 5 m high: dark tiles sloping to a grated gutter along z 10; an overhead rail (a loop at 3.5 m) with
    ///               hooks and hanging pig halves; a scald tank (x -14.4..-10.6, z 15.8..19.2), a band saw, steel tables, a stun pen, hoses;
    ///   cold room   x 4..15,   z 0..13, 3.6 m: two rails of hanging beef quarters and pig halves, white panels, cold light, a strip curtain;
    ///   office      x 4..15,   z 13..20, 3 m: desk, lockers (Token on them), a window onto the kill floor;
    ///   back hall   x -15..15, z 20..28, 3.4 m: shelves, drums, carts.
    /// Fluorescent tubes: "Flicker N" fittings (their light and tube switched by the game side: GasStationMap's OurMap flicker) and one dead.
    /// Player starts in the yard at (-3, 0, -7) facing the building (+z).
    /// bench: -executeMethod SanguineMaps.Slaughterhouse.Run (BENCH_OUT for pictures; BENCH_NOBAKE=1 skips the bake and the bundle).
    /// </summary>
    public static class Slaughterhouse
    {
        static MapKit K;
        static System.Random rng;
        static Material tileWall, killFloor, paint, paintDark, brick, corr, stainless, brushed, rusty, rust, grate, coldFloor, yard, asphalt, gravel,
            panel, ceilTile, diamond, pigSkin, beefFat, pigFace, beefFace, hookSteel, chain, water, rubber, dumpster, yellow, black, tube, tubeDead,
            housing, coldTube, sodium, warm, glass, curtain, company, coldSign, wash, danger, killSign, oldBlood, oldBloodWall, grime, needles, bark,
            wood, lockerPaint, deskTop, sawPaint;
        static readonly Color Amb = new(0.26f, 0.29f, 0.3f);           // light round unbaked things inside
        static readonly Color Fluor = new(0.84f, 0.97f, 0.9f);         // old fluorescent tubes: a little green
        static readonly Color Cold = new(0.72f, 0.86f, 1f);
        static readonly Color Sodium = new(1f, 0.6f, 0.17f);
        const float FL = 0.1f;                                         // the building's floor (the kill floor slopes 0.12 -> 0.06 at the gutter)
        const float HH = 5.0f, CH = 3.6f, OH = 3.0f, BH = 3.4f, ROOF = 5.6f;

        // where the CARLs stand (as the game side's Spots)
        static readonly Vector3[] Spots = { new(-6f, 0.1f, 7.5f), new(-8.5f, 0.1f, 13.2f), new(9.5f, 0.1f, 6.4f), new(9.6f, 0.1f, 16.9f), new(-3f, 0.1f, 24f), new(-5f, 0f, -4f) };

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BENCH_OUT");
            bool bake = Environment.GetEnvironmentVariable("BENCH_NOBAKE") != "1";
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                K = new MapKit("Slaughterhouse") { SoftBakes = true };
                rng = new System.Random(4141);
                var root = new GameObject("Slaughterhouse");
                K.Root = root.transform;
                Materials();
                Yard();
                Shell();
                KillFloor();
                ColdRoom();
                Office();
                BackHall();
                Grime();
                MapToken.Make(K, V(14.48f, 1.9f, 15.0f), -90f);
                Surroundings();
                Lights();
                var sky = K.SkyMat();
                sky.SetColor("_Zenith", new Color(0.006f, 0.007f, 0.01f));
                sky.SetColor("_Horizon", new Color(0.035f, 0.03f, 0.028f));
                sky.SetColor("_Ground", new Color(0.006f, 0.006f, 0.006f));
                sky.SetFloat("_Moon", 0f);
                sky.SetFloat("_Stars", 0.25f);
                sky.SetFloat("_Clouds", 0.9f);
                Atmosphere(sky);
                Dome(sky, 250f);
                var inside = new Bounds(V(0, 2.8f, 14f), V(29.6f, 5.6f, 27.6f));
                MapBake.LightProbeGrid(K, new[]
                {
                    (V(-14.5f, 0.35f, 0.5f), V(14.5f, 2.35f, 27.5f), V(1f, 1f, 1f)),
                    (V(-14.5f, 0.25f, 0.5f), V(14.5f, 0.25f, 27.5f), V(1f, 1f, 1f)),          // (at the floor: CARLs lying down)
                    (V(-22f, 0.35f, -14f), V(22f, 2.35f, -0.6f), V(2f, 1f, 2f)),
                    (V(-22f, 0.15f, -14f), V(22f, 0.15f, -0.6f), V(2f, 1f, 2f)),
                    // (138) up where bodies hang on the hooks (above 2.35 m there were none: lit from below the lattice, black)
                    (V(-14.5f, 3.25f, 0.5f), V(3.5f, 4.55f, 19.5f), V(1f, 1.3f, 1f)),
                    (V(4.5f, 3.1f, 0.5f), V(14.5f, 3.1f, 12.5f), V(1f, 1f, 1f)),
                    (V(-14.5f, 3.0f, 20.5f), V(14.5f, 3.0f, 27.5f), V(1f, 1f, 1f)),
                    (V(-22f, 3.8f, -14f), V(22f, 3.8f, -0.6f), V(2f, 1f, 2f)),
                    // (144) round the edges, coarse: outside the probes' hull Unity lights a body with the night's ambient alone (black)
                    (V(-22f, 0.15f, 29.5f), V(22f, 2.35f, 35.5f), V(2f, 1.1f, 2f)),
                    (V(-22f, 0.15f, -20f), V(22f, 2.35f, -16f), V(2f, 1.1f, 2f)),
                    (V(-30f, 0.15f, -20f), V(-24f, 2.35f, 35.5f), V(2f, 1.1f, 2f)),
                    (V(24f, 0.15f, -20f), V(30f, 2.35f, 35.5f), V(2f, 1.1f, 2f)),
                }, new Bounds(V(0, -50, 0), V(0.01f, 0.01f, 0.01f)));
                Debug.Log("MAP: colliders fitted (" + K.Fitted.Count + "):\n" + string.Join("\n", K.Fitted));
                EditorSceneManager.SaveScene(scene, $"{K.Built}/Slaughterhouse.unity");
                Debug.Log($"MAP: slaughterhouse laid out in {sw.Elapsed.TotalSeconds:F0} s");
                if (bake)
                {
                    MapBake.Bake(K, 13f, 2048, 512, 4);
                    // (142) flat light added to every probe 0.012 -> 0.035: away from the two tubes the bake left ~0.002, and CARLs lying there
                    // and gore on the floor read as black (owner)
                    var probes = MapBake.SaveLightProbes(K, inside, 0.6f, 0.10f, new Color(0.0006f, 0.0006f, 0.0007f), LightCurve, LightScale);      // (174: 0.8 / 0.35 / 0.004 before: five times as bright as the walls in the dark corners)   // (173: he and the walls through the same curve, as in the hospital)
                    if (probes != null) LightmapSettings.lightProbes = AssetDatabase.LoadAssetAtPath<LightProbes>(probes);     // (the bench's stand-ins lit as in the game)
                    MapBake.Convert(K, 1f, LightCurve, LightScale);
                    MapBake.Probes(K);
                    var prefab = MapBake.SavePrefab(K);
                    MapBake.Bundle(K, "sanguine_slaughterhouse.bundle", prefab, sky, probes);
                    MapBake.BenchQuality();
                    MapBake.Thumb("sanguine_slaughterhouse.thumb", new Vector3(-6f, 1.8f, 1.2f), new Vector3(-6f, 1.9f, 14f));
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
            men.AddRange(MapBake.Mannequins(new[] { new Vector3(3.2f, 0.1f, 18.6f), new Vector3(-14f, 0.1f, 1.4f), new Vector3(13.8f, 0.1f, 26.6f), new Vector3(11.7f, 0.1f, 11.8f) }));
            MapBake.Shot(dir, "dark1", new Vector3(0.6f, 1.7f, 16.4f), new Vector3(3.4f, 1.0f, 18.9f));
            MapBake.Shot(dir, "dark2", new Vector3(-11.4f, 1.7f, 3.6f), new Vector3(-14.2f, 1.0f, 1.2f));
            MapBake.Shot(dir, "dark3", new Vector3(11.4f, 1.7f, 24.4f), new Vector3(14f, 1.0f, 26.9f));
            MapBake.Shot(dir, "dark4", new Vector3(9.4f, 1.7f, 9.2f), new Vector3(12.0f, 1.0f, 12.0f));
            MapBake.Shot(dir, "coldroom2", new Vector3(11.6f, 1.7f, 9.5f), new Vector3(6.5f, 1.3f, 1.5f));
            MapBake.Shot(dir, "leak", new Vector3(12.0f, 1.795f, 22.88f), new Vector3(14.69f, 0.91f, 20.25f));
            MapBake.Shot(dir, "yard", new Vector3(-3, 1.7f, -9f), new Vector3(-4, 2.5f, 2));
            MapBake.Shot(dir, "dock", new Vector3(-12, 1.7f, -5f), new Vector3(-8.5f, 1.6f, 3));
            MapBake.Shot(dir, "killfloor", new Vector3(-9, 1.7f, 1.2f), new Vector3(-4, 1.5f, 14));
            MapBake.Shot(dir, "killfloor2", new Vector3(2.8f, 1.7f, 18.8f), new Vector3(-8, 1.4f, 6));
            MapBake.Shot(dir, "tank", new Vector3(-7.5f, 1.9f, 13.5f), new Vector3(-12.5f, 0.9f, 17.5f));
            MapBake.Shot(dir, "saw", new Vector3(-0.8f, 1.6f, 5.2f), new Vector3(1.8f, 1.3f, 3.2f));
            MapBake.Shot(dir, "coldroom", new Vector3(4.8f, 1.7f, 9.6f), new Vector3(13, 1.5f, 5));
            MapBake.Shot(dir, "office", new Vector3(5f, 1.7f, 14f), new Vector3(12, 1.3f, 18.5f));
            MapBake.Shot(dir, "office2", new Vector3(8.0f, 1.7f, 16.4f), new Vector3(5.2f, 1.0f, 19f));
            MapBake.Shot(dir, "office3", new Vector3(8.7f, 1.7f, 18.9f), new Vector3(13f, 1.0f, 14.8f));
            MapBake.Shot(dir, "office4", new Vector3(9.4f, 1.7f, 14.2f), new Vector3(13f, 1.0f, 19.4f));
            MapBake.Shot(dir, "backhall", new Vector3(13.5f, 1.7f, 24f), new Vector3(-10, 1.3f, 24.5f));
            MapBake.Shot(dir, "grinder", new Vector3(-2.3f, 1.75f, 21.2f), new Vector3(-4.2f, 0.8f, 23.4f));
            MapBake.Shot(dir, "corner", new Vector3(-19f, 1.7f, -6f), new Vector3(-15f, 2.5f, 0f));
            MapBake.Shot(dir, "token", new Vector3(13.4f, 2.1f, 15.0f), new Vector3(14.48f, 2.05f, 15.0f));
            MapBake.Shot(dir, "carls", new Vector3(-3, 1.7f, 2.5f), new Vector3(-7, 1.1f, 10));
            MapBake.Shot(dir, "wide", new Vector3(16, 9, -16), new Vector3(-2, 1, 8));
            foreach (var m in men) UnityEngine.Object.DestroyImmediate(m);
        }

        // ------------------------------------------------------------------ materials
        static void Materials()
        {
            tileWall = K.Surface("Tiles133B", 1.0f, new Color(0.78f, 0.77f, 0.72f), 0.25f, 0.8f);
            killFloor = K.Surface("Tiles140", 1.3f, new Color(0.62f, 0.58f, 0.56f), 0.2f, 0.85f);
            paint = K.Surface("Concrete036", 2.5f, new Color(0.66f, 0.66f, 0.62f), 0.6f, 1f);
            paintDark = K.Surface("Concrete036", 2.5f, new Color(0.34f, 0.34f, 0.33f), 0.6f, 1f, key: "paintdark");
            brick = K.Surface("Bricks105", 1.6f, new Color(0.42f, 0.36f, 0.33f));
            corr = K.Surface("CorrugatedSteel005", 2.0f, new Color(0.5f, 0.52f, 0.5f));
            stainless = K.Surface("Metal049B", 1.0f, new Color(0.85f, 0.86f, 0.87f), 0.25f, 0.6f, 0.35f);
            brushed = K.Surface("Metal009", 0.8f, new Color(0.8f, 0.8f, 0.8f), 0.25f, 0.55f, 0.4f);
            rusty = K.Surface("Rust004", 1.2f, new Color(0.45f, 0.42f, 0.4f), 0.5f, 1f, 0.3f, key: "rustdark");
            rust = K.Surface("Rust004", 1.5f, new Color(0.7f, 0.66f, 0.62f));
            grate = K.Surface("Grate002", 0.6f, null, 0.3f, 0.8f, cutout: 0.5f);
            coldFloor = K.Surface("Concrete036", 2.0f, new Color(0.62f, 0.61f, 0.58f), 0.45f, 0.95f, key: "concfloor");
            yard = K.Surface("Concrete046", 2.5f, new Color(0.55f, 0.55f, 0.54f), big: true);
            asphalt = K.Surface("Asphalt031", 3.0f, new Color(0.6f, 0.6f, 0.6f), 0.45f, 1f, big: true);
            gravel = K.Surface("Gravel043", 2.0f, new Color(0.5f, 0.5f, 0.5f));
            panel = K.Plain("coldpanel", new Color(0.66f, 0.69f, 0.69f), 0.45f, 0.1f);
            ceilTile = K.Surface("OfficeCeiling001", 1.2f, new Color(0.62f, 0.6f, 0.56f));
            diamond = K.Surface("DiamondPlate008A", 1.0f);
            pigSkin = K.Plain("pigskin", new Color(0.7f, 0.48f, 0.42f), 0.5f);
            beefFat = K.Plain("beeffat", new Color(0.72f, 0.58f, 0.42f), 0.45f);
            pigFace = K.Sign("pigface", "pig_face.png", 0f, smooth: 0.62f);
            beefFace = K.Sign("beefface", "beef_face.png", 0f, smooth: 0.62f);
            hookSteel = K.Plain("hooksteel", new Color(0.5f, 0.5f, 0.52f), 0.55f, 0.85f);
            chain = K.Plain("chain", new Color(0.22f, 0.2f, 0.19f), 0.35f, 0.7f);
            water = K.Plain("scaldwater", new Color(0.08f, 0.04f, 0.03f), 0.78f);
            rubber = K.Plain("rubber", new Color(0.05f, 0.05f, 0.05f), 0.35f);
            dumpster = K.Plain("dumpster", new Color(0.12f, 0.22f, 0.15f), 0.35f, 0.3f);
            yellow = K.Plain("yellow", new Color(0.8f, 0.6f, 0.08f), 0.4f);
            black = K.Plain("black", new Color(0.04f, 0.04f, 0.045f), 0.3f);
            wood = K.Plain("palletwood", new Color(0.42f, 0.33f, 0.22f), 0.15f);
            lockerPaint = K.Plain("locker", new Color(0.24f, 0.3f, 0.34f), 0.45f, 0.4f);
            deskTop = K.Plain("desktop", new Color(0.3f, 0.28f, 0.26f), 0.35f);
            var machine = K.Plain("machine", new Color(0.3f, 0.36f, 0.32f), 0.4f, 0.2f); sawPaint = machine;
            housing = K.Plain("housing", new Color(0.7f, 0.7f, 0.66f), 0.45f, 0.3f);
            tube = K.Glow("fluortube", new Color(0.95f, 1f, 0.97f), new Color(1.7f, 1.95f, 1.8f), bakes: false);
            tubeDead = K.Plain("fluordead", new Color(0.42f, 0.42f, 0.4f), 0.6f);
            coldTube = K.Glow("coldtube", new Color(0.9f, 0.95f, 1f), new Color(1.4f, 1.7f, 2.0f), bakes: false);
            sodium = K.Glow("sodium", new Color(1f, 0.8f, 0.5f), new Color(3.4f, 1.8f, 0.42f), bakes: false);
            warm = K.Glow("warmbulb", new Color(1f, 0.9f, 0.7f), new Color(2.2f, 1.6f, 0.9f), bakes: false);
            glass = K.GlassMat("glass", new Color(0.6f, 0.66f, 0.64f, 0.1f), 0.45f);
            curtain = K.GlassMat("stripcurtain", new Color(0.7f, 0.78f, 0.82f, 0.22f), 0.6f);
            company = K.Sign("company", "company.png", 0.06f, smooth: 0.3f);
            coldSign = K.Sign("coldsign", "coldroom.png", 0f, smooth: 0.4f);
            wash = K.Sign("wash", "wash.png", 0f, smooth: 0.4f);
            danger = K.Sign("danger", "danger.png", 0f, smooth: 0.4f);
            killSign = K.Sign("killsign", "killfloor.png", 0f, smooth: 0.4f);
            oldBlood = K.DecalMat("oldblood", new Color(0.075f, 0.014f, 0.01f), 0.72f, 0.35f);
            oldBloodWall = K.DecalMat("oldbloodwall", new Color(0.08f, 0.016f, 0.012f), 0.55f, 1f);
            grime = K.DecalMat("grime", new Color(0.09f, 0.08f, 0.06f), 0.6f, 0.8f);
            needles = K.Surface("Grass004", 1.2f, new Color(0.13f, 0.18f, 0.12f), 0.8f, 1f, key: "needles", big: true);
            bark = K.Surface("Ground037", 1.0f, new Color(0.3f, 0.25f, 0.22f), key: "bark");
        }

        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static Vector2 V2(float x, float y) => new(x, y);
        static float R() => (float)rng.NextDouble();

        /// <summary>A picture panel centred at c, facing whoever has `right` to their right.</summary>
        static void Panel(MB mb, Material m, Vector3 c, Vector3 right, float w, float h)
        {
            var r = right.normalized * (w * 0.5f); var u = Vector3.up * (h * 0.5f);
            mb.Picture(m, c - r - u, c - r + u, c + r + u, c + r - u);
        }
        // a decal lying on a floor (up) at c, w x d metres, turned
        static void FloorMark(MB mb, Material m, Vector3 c, float w, float d, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            Vector3 a = q * V(-w / 2, 0, -d / 2), b = q * V(-w / 2, 0, d / 2), cc = q * V(w / 2, 0, d / 2), e = q * V(w / 2, 0, -d / 2);
            mb.Picture(m, c + a, c + b, c + cc, c + e);
        }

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

        /// <summary>
        /// A wall along x (thickness t0..t1 in z) or along z (thickness in x), from s0 to s1, from y0 up to h, with holes (a..b along it, bottom..top).
        /// Below `split` its faces are lowNeg / lowPos (the side towards -z / -x, towards +z / +x), above it upNeg / upPos; jambs and tops `edge`.
        /// </summary>
        static void Wall(MB mb, bool alongX, float t0, float t1, float s0, float s1, float y0, float h, float split,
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

        // ------------------------------------------------------------------ the yard
        static void Yard()
        {
            var y = new GameObject("Yard").transform; y.SetParent(K.Root, false);
            // concrete before the building, asphalt beyond, gravel at the sides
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
            Slab("Gravel W", -60, -14, -22, 40, -0.01f, gravel, 19f);
            Slab("Gravel E", 22, -14, 60, 40, -0.01f, gravel, 19f);
            Slab("Gravel N", -22, 28, 22, 40, -0.01f, gravel, 22f);
            Slab("Side W", -22, 0, -15, 28, -0.005f, gravel, 7f);
            Slab("Side E", 15, 0, 22, 28, -0.005f, gravel, 7f);
            // the dock: a steel edge plate, rubber bumpers, yellow bollards
            var d = new MB(K);
            d.Box(V(-11.2f, 0f, -0.6f), V(-6.8f, 0.012f, 0f), null, null, diamond, null, null, null);
            foreach (var x in new[] { -11.5f, -6.5f })
            {
                d.Box(V(x - 0.15f, 0.2f, -0.18f), V(x + 0.15f, 0.65f, 0f), rubber);
                d.Cyl(yellow, V(x + (x < -9 ? -0.55f : 0.55f), 0, -0.9f), 0.11f, 1.05f, 12, true);
            }
            d.Cyl(yellow, V(-2.2f, 0, -0.7f), 0.11f, 1.05f, 12, true);
            K.Put("Dock", d, V(-9, 0.3f, -0.5f), y, MapKit.Col.Mesh, 2f);
            // a dumpster, pallets, drums, bags, a tyre, the plant's boxes on its wall
            var dm = new MB(K);
            dm.Box(V(5.2f, 0.12f, -2.8f), V(7.2f, 1.35f, -1.2f), dumpster);
            dm.Box(V(5.15f, 1.35f, -2.85f), V(7.25f, 1.42f, -1.15f), black);
            foreach (var x in new[] { 5.35f, 7.05f }) foreach (var z in new[] { -2.65f, -1.35f }) dm.Cyl(rubber, V(x, 0, z), 0.07f, 0.12f, 8, true);
            K.Put("Dumpster", dm, V(6.2f, 0.7f, -2f), y, MapKit.Col.Box, 2f);
            for (int i = 0; i < 3; i++) Pallet(y, V(-14.2f, 0.14f * i, -2.8f + (i % 2) * 0.05f), 7f * i);
            Pallet(y, V(-13.9f, 0f, -4.4f), 80f);
            K.Model("Barrel_01", V(-16.0f, 0, -1.2f), 0, 0.9f, y, MapKit.Col.Box);
            K.Model("Barrel_01", V(-16.7f, 0, -1.5f), 50, 0.9f, y, MapKit.Col.Box);
            K.Model("Barrel_01", V(-16.3f, 0, -2.2f), 120, 0.9f, y, MapKit.Col.Box);
            K.Model("trashbag", V(7.9f, 0, -1.1f), 30, 0.5f, y, MapKit.Col.Box);
            K.Model("trashbag", V(8.3f, 0, -1.8f), 140, 0.45f, y, MapKit.Col.Box);
            K.Model("old_tyre", V(-12.6f, 0, -6.5f), 20, 0.22f, y, MapKit.Col.Box);
            K.Model("metal_trash_can", V(1.0f, 0, -0.7f), 0, 0.9f, y, MapKit.Col.Box);
            K.Model("utility_box_01", V(11.5f, 0, -0.35f), 180, 1.4f, y, MapKit.Col.Box);
            K.Model("exterior_aircon_unit", V(15.5f, 0, 8f), 90, 1.1f, y, MapKit.Col.Box);
            // a low fence of posts and rails along the road
            var f = new MB(K);
            for (float x = -21.5f; x <= 21.6f; x += 2.5f)
            {
                if (x > -3.5f && x < 4.5f) continue;                     // (the gate)
                f.Cyl(rust, V(x, 0, -13.6f), 0.04f, 1.9f, 8, true);
            }
            foreach (var hy in new[] { 0.3f, 1.85f })
            {
                f.Tube(rust, new[] { V(-21.5f, hy, -13.6f), V(-4f, hy, -13.6f) }, 0.025f, 6);
                f.Tube(rust, new[] { V(5f, hy, -13.6f), V(21.6f, hy, -13.6f) }, 0.025f, 6);
            }
            K.Put("Fence", f, V(0, 1, -13.6f), y, MapKit.Col.Mesh, 0.3f);
            // oil and old stains on the yard
            var st = new MB(K);
            for (int i = 0; i < 10; i++) FloorMark(st, grime, V(-15 + 30 * R(), 0.004f, -12 + 11 * R()), 0.8f + 1.6f * R(), 0.6f + 1.2f * R(), 360 * R());
            FloorMark(st, oldBlood, V(-9f, 0.004f, -1.9f), 2.4f, 1.6f, 10);     // (139: was 1.6 cm up, floating)
            FloorMark(st, oldBlood, V(-8.4f, 0.004f, -3.4f), 1.2f, 2.8f, 70);
            K.Put("Yard stains", st, V(0, 0, -5), y, MapKit.Col.None, 0.2f, shadows: false, baked: false);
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

        // ------------------------------------------------------------------ the building's shell: outside walls, roof, inside walls, ceilings
        static void Shell()
        {
            var s = new GameObject("Building").transform; s.SetParent(K.Root, false);
            // floor slab under all (the kill floor lays its own sloped tiles over its part)
            var fl = new MB(K);
            fl.Box(V(-15, 0, 0), V(15, FL, 28), null, null, null, null, null, null);
            // (139: its front only in the two doorways: along the wall it lay in the wall's own face and flickered)
            fl.Box(V(-11, 0, 0), V(-7, FL, 0.25f), null, null, null, null, null, paint);
            fl.Box(V(-1.6f, 0, 0), V(-0.6f, FL, 0.25f), null, null, null, null, null, paint);
            fl.Box(V(4, 0, 0), V(15, FL, 13), null, null, coldFloor, null, null, null);
            fl.Box(V(4, 0, 13), V(15, FL, 20), null, null, coldFloor, null, null, null);
            fl.Box(V(-15, 0, 20), V(15, FL, 28), null, null, coldFloor, null, null, null);
            K.Put("Floor", fl, V(0, 0, 14), s, MapKit.Col.Mesh, 1.4f, shadows: false);
            // outside walls: brick to 3 m, corrugated steel above,
            // (139: front and back walls run between the side walls, whose ends are brick: overlapping at the corners, two faces in one place flickered)
            // inside tiles to 2.2 m (kill floor) or panels / paint
            var w = new MB(K);
            // front (z 0..0.25): roller door x -11..-7, door x -1.6..-0.6
            Wall(w, true, 0f, 0.25f, -14.75f, -0.6f, 0f, ROOF, 2.2f, brick, tileWall, corr, paint, paint, (-11f, -7f, 0f, 3.6f), (-1.6f, -0.6f, 0f, 2.25f));
            Wall(w, true, 0f, 0.25f, -0.6f, 4f, 0f, ROOF, 2.2f, brick, tileWall, corr, paint, paint);
            Wall(w, true, 0f, 0.25f, 4f, 14.75f, 0f, ROOF, CH, brick, panel, corr, paint, paint);
            // west (x -15..-14.75)
            Wall(w, false, -15f, -14.75f, 0f, 20f, 0f, ROOF, 2.2f, brick, tileWall, corr, paint, brick);
            Wall(w, false, -15f, -14.75f, 20f, 28f, 0f, ROOF, 2.2f, brick, paint, corr, paintDark, brick);
            // east (x 14.75..15)
            Wall(w, false, 14.75f, 15f, 0f, 13f, 0f, ROOF, CH, panel, brick, paint, corr, brick);
            Wall(w, false, 14.75f, 15f, 13f, 28f, 0f, ROOF, 2.2f, paint, brick, paint, corr, brick);
            // back (z 27.75..28): a door out (shut)
            Wall(w, true, 27.75f, 28f, -14.75f, 14.75f, 0f, ROOF, 2.2f, paint, brick, paintDark, corr, paint);
            K.Put("Outer walls", w, V(0, 2.5f, 14), s, MapKit.Col.Mesh, 1.1f);
            // the brick to 3 m outside: a band over the corrugated (the walls above made corrugated from 2.2: a brick strip 2.2..3 in front of it)
            var band = new MB(K);
            band.Box(V(-15.02f, 2.2f, -0.02f), V(15.02f, 3.0f, 0f), null, null, paint, null, null, brick);
            band.Box(V(-15.02f, 2.2f, 0f), V(-15f, 3.0f, 28f), null, brick, null, null, null, null);
            band.Box(V(15f, 2.2f, 0f), V(15.02f, 3.0f, 28f), brick, null, null, null, null, null);
            band.Box(V(-15.02f, 2.2f, 28f), V(15.02f, 3.0f, 28.02f), null, null, paint, null, brick, null);
            K.Put("Brick band", band, V(0, 2.6f, 14), s, MapKit.Col.None, 0.8f);
            // inside walls ((174) run into the outer ones: at their very corners single texels of baked light came through from outside, "a small patch of white lighting")
            var iw = new MB(K);
            // x = 4 (4..4.25): the kill floor's east wall: the cold room's door z 8.6..10.6, the office door z 14.5..15.5, the office window z 16.6..19.2
            Wall(iw, false, 4f, 4.25f, 0.13f, 13f, 0f, HH, 2.2f, tileWall, panel, paint, paint, paint, (8.6f, 10.6f, 0f, 2.7f));
            Wall(iw, false, 4f, 4.25f, 13f, 20f, 0f, HH, 2.2f, tileWall, paint, paint, paint, paint, (14.5f, 15.5f, 0f, 2.2f), (16.6f, 19.2f, 1.05f, 2.1f));
            // z = 13 (13..13.25): cold room / office
            Wall(iw, true, 13f, 13.25f, 4.13f, 14.87f, 0f, CH, 2.2f, panel, paint, panel, paint, paint);
            // z = 20 (20..20.25): the kill floor / office and the back hall: an opening x -9..-6, the office's back door x 9..10
            Wall(iw, true, 20f, 20.25f, -14.87f, 4f, 0f, HH, 2.2f, tileWall, paint, paint, paintDark, paint, (-9f, -6f, 0f, 3.0f));
            Wall(iw, true, 20f, 20.25f, 4f, 14.87f, 0f, BH, 2.2f, paint, paint, paint, paintDark, paint, (9f, 10f, 0f, 2.2f));
            K.Put("Inner walls", iw, V(0, 2.5f, 12), s, MapKit.Col.Mesh, 1.1f);
            // ceilings: kill floor 5 m with steel beams, the cold room panels at 3.6, office tiles at 3, back hall 3.4; the roof over all
            var c = new MB(K);
            c.Box(V(-14.75f, HH, 0.25f), V(4f, HH + 0.1f, 20f), null, null, null, paintDark, null, null);
            c.Box(V(4.25f, CH, 0.25f), V(14.75f, CH + 0.1f, 13f), null, null, null, panel, null, null);
            c.Box(V(4.25f, OH, 13.25f), V(14.75f, OH + 0.1f, 20f), null, null, null, ceilTile, null, null);
            c.Box(V(-14.75f, BH, 20.25f), V(14.75f, BH + 0.1f, 27.75f), null, null, null, paintDark, null, null);
            // (walls above the lower ceilings up to the roof are hidden: filled)
            c.Box(V(-15.1f, ROOF, -0.1f), V(15.1f, ROOF + 0.25f, 28.1f), paint, paint, black, paintDark, paint, paint);
            K.Put("Ceilings and roof", c, V(0, 4.5f, 14), s, MapKit.Col.Mesh, 0.9f);
            var beams = new MB(K);
            for (float z = 2f; z < 20f; z += 3.5f)
            {
                beams.Box(V(-14.75f, HH - 0.35f, z - 0.08f), V(4f, HH, z + 0.08f), rusty);
            }
            K.Put("Beams", beams, V(-5, HH - 0.2f, 10), s, MapKit.Col.None, 0.5f);
            // above the space between the lower ceilings and the kill floor's (over x 4.25..14.75 at 3.6 / 3.0 the wall x=4 goes on up to 5: done)
            // the roller door rolled up outside, the door out, a door frame, the company's sign, the shut back door
            var o = new MB(K);
            o.Box(V(-11.3f, 3.6f, -0.55f), V(-6.7f, 4.15f, 0f), rust);
            o.Box(V(-11.15f, FL, -0.1f), V(-11f, 3.6f, 0f), rust);
            o.Box(V(-7f, FL, -0.1f), V(-6.85f, 3.6f, 0f), rust);
            Panel(o, company, V(-6.2f, 4.65f, -0.03f), Vector3.right, 6.4f, 1.6f);
            // the door, open outwards against the wall
            o.Box(V(-1.6f, FL, -0.92f), V(-1.55f, 2.2f, -0.02f), paint);
            o.Box(V(-1.68f, FL, -0.06f), V(-1.6f, 2.25f, 0.0f), rust);
            o.Box(V(-0.6f, FL, -0.06f), V(-0.52f, 2.25f, 0.0f), rust);
            o.Box(V(-1.68f, 2.25f, -0.06f), V(-0.52f, 2.33f, 0.0f), rust);
            o.Box(V(-1.0f, FL, 27.95f), V(0.0f, 2.2f, 28.03f), rust);
            K.Put("Front fittings", o, V(-6, 2.5f, -0.2f), s, MapKit.Col.Mesh, 1.5f);
            // a security lamp over the dock and one over the door
            K.Model("security_light", V(-9f, 4.25f, -0.35f), 180, 0.35f, s, MapKit.Col.None);
            K.Model("industrial_wall_lamp", V(-1.1f, 2.55f, -0.2f), 180, 0.3f, s, MapKit.Col.None);
            // the office window: frame, glass (the game's glass later), a blocker behind it
            var wf = new MB(K);
            wf.Box(V(3.97f, 1.02f, 16.55f), V(4.28f, 1.08f, 19.25f), rust);
            wf.Box(V(3.97f, 2.07f, 16.55f), V(4.28f, 2.13f, 19.25f), rust);
            wf.Box(V(3.97f, 1.08f, 17.87f), V(4.28f, 2.07f, 17.93f), rust);
            K.Put("Office window frame", wf, V(4.1f, 1.6f, 17.9f), s, MapKit.Col.Mesh, 1f);
            var g = new MB(K);
            foreach (var (a, b) in new[] { (16.6f, 17.87f), (17.93f, 19.2f) })
                g.Quad(glass, V(4.12f, 1.08f, a), V(4.12f, 2.07f, a), V(4.12f, 2.07f, b), V(4.12f, 1.08f, b), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Window glass", g, V(4.12f, 1.6f, 17.9f), s, MapKit.Col.None, 1f, shadows: false, baked: false);
            Blocker("Glass blocker 0", V(4.08f, 1.08f, 16.6f), V(4.16f, 2.07f, 19.2f), s);
            // the cold room's strip curtain: soft see-through strips (bodies go through)
            var cu = new MB(K);
            for (float z = 8.62f; z < 10.6f; z += 0.2f)
                cu.Quad(curtain, V(4.13f, FL + 0.02f, z), V(4.13f, 2.68f, z), V(4.13f, 2.68f, z + 0.19f), V(4.13f, FL + 0.02f, z + 0.19f), V2(0, 0), V2(0, 1), V2(1, 1), V2(1, 0));
            K.Put("Strip curtain", cu, V(4.13f, 1.4f, 9.6f), s, MapKit.Col.None, 1f, shadows: false, baked: false);
            // signs inside
            var sg = new MB(K);
            Panel(sg, killSign, V(-4.0f, 2.6f, 0.27f), Vector3.left, 1.5f, 0.5f);
            Panel(sg, coldSign, V(3.98f, 2.2f, 7.9f), Vector3.back, 0.6f, 0.38f);
            Panel(sg, wash, V(3.98f, 1.6f, 13.6f), Vector3.back, 0.5f, 0.38f);
            Panel(sg, wash, V(-14.73f, 1.6f, 23.0f), Vector3.forward, 0.5f, 0.38f);
            K.Put("Signs", sg, V(0, 2, 8), s, MapKit.Col.None, 1f, shadows: false);
        }

        // ------------------------------------------------------------------ the kill floor
        static float KillY(float z) => z < 10f ? Mathf.Lerp(0.12f, 0.06f, Mathf.InverseLerp(0.25f, 9.85f, z)) : Mathf.Lerp(0.06f, 0.12f, Mathf.InverseLerp(10.15f, 19.75f, z));

        static void KillFloor()
        {
            var k = new GameObject("Kill floor").transform; k.SetParent(K.Root, false);
            // the tiles: two slopes down to the gutter (chunks of ~4.75 m), the gutter's sides and bottom, a grate over it
            float x0 = -14.75f, x1 = 4f;
            float t = K.TileOf(killFloor);
            for (int i = 0; i < 4; i++)
                foreach (var (za, zb) in new[] { (0.25f, 5.05f), (5.05f, 9.85f), (10.15f, 14.95f), (14.95f, 19.75f) })
                {
                    float a = Mathf.Lerp(x0, x1, i / 4f), b = Mathf.Lerp(x0, x1, (i + 1) / 4f);
                    var mb = new MB(K);
                    mb.Quad(killFloor, V(a, KillY(za), za), V(a, KillY(zb), zb), V(b, KillY(zb), zb), V(b, KillY(za), za), V2(a / t, za / t), V2(a / t, zb / t), V2(b / t, zb / t), V2(b / t, za / t));
                    K.Put($"Kill floor {i},{za:0}", mb, V((a + b) / 2, 0.1f, (za + zb) / 2), k, MapKit.Col.Mesh, 1.6f, shadows: false);
                }
            var gu = new MB(K);
            gu.Quad(killFloor, V(x1, 0.01f, 9.85f), V(x1, KillY(9.85f), 9.85f), V(x0, KillY(9.85f), 9.85f), V(x0, 0.01f, 9.85f), V2(0, 0), V2(0, 0.05f), V2(18.75f / t, 0.05f), V2(18.75f / t, 0));
            gu.Quad(killFloor, V(x0, 0.01f, 10.15f), V(x0, KillY(10.15f), 10.15f), V(x1, KillY(10.15f), 10.15f), V(x1, 0.01f, 10.15f), V2(0, 0), V2(0, 0.05f), V2(18.75f / t, 0.05f), V2(18.75f / t, 0));
            gu.Box(V(x0, -0.05f, 9.85f), V(x1, 0.01f, 10.15f), null, null, rust, null, null, null);
            K.Put("Gutter", gu, V(-5, 0.03f, 10), k, MapKit.Col.Mesh, 1f, shadows: false);
            var gr = new MB(K);
            gr.Box(V(x0, 0.055f, 9.85f), V(x1, 0.058f, 10.15f), null, null, grate, null, null, null);
            K.Put("Gutter grate", gr, V(-5, 0.056f, 10), k, MapKit.Col.None, 0.5f, shadows: false);
            Marker("Gutter A", V(x0 + 0.1f, 0.01f, 10f), k); Marker("Gutter B", V(x1 - 0.1f, 0.01f, 10f), k);
            // the overhead rail: a loop at 3.5 m (z 5 and z 15, x -12..1), hung from the beams; hooks on trolleys, pig halves on some
            var rail = new MB(K);
            const float RY = 3.5f;
            void Bar(Vector3 a, Vector3 b) { rail.Box(Vector3.Min(a, b) - V(0.04f, 0.06f, 0.04f), Vector3.Max(a, b) + V(0.04f, 0.06f, 0.04f), rusty); }
            Bar(V(-12, RY, 5), V(1, RY, 5)); Bar(V(-12, RY, 15), V(1, RY, 15)); Bar(V(-12, RY, 5), V(-12, RY, 15)); Bar(V(1, RY, 5), V(1, RY, 15));
            for (float x = -12f; x <= 1.01f; x += 3.25f) foreach (var z in new[] { 5f, 15f }) rail.Box(V(x - 0.02f, RY, z - 0.02f), V(x + 0.02f, HH - 0.35f, z + 0.02f), rusty);
            K.Put("Rail", rail, V(-5.5f, RY, 10), k, MapKit.Col.None, 0.4f);
            // the loop the hooks go round (in order)
            Marker("Rail 0", V(-12, RY, 5), k); Marker("Rail 1", V(1, RY, 5), k); Marker("Rail 2", V(1, RY, 15), k); Marker("Rail 3", V(-12, RY, 15), k);
            int n = 0;
            for (float x = -11.2f; x <= 0.5f; x += 1.3f)
            {
                bool pig = n % 3 != 1;
                Hook(k, V(x, RY, 15f), pig ? 1 : 0, 90f + (R() - 0.5f) * 30f, n++);
            }
            for (float x = -10.5f; x <= 0.5f; x += 1.6f)
                Hook(k, V(x, RY, 5f), n % 4 == 0 ? 1 : 0, 90f + (R() - 0.5f) * 30f, n++);
            // the scald tank: steel, murky water, on legs
            var tk = new MB(K);
            float tx0 = -14.4f, tx1 = -10.6f, tz0 = 15.8f, tz1 = 19.2f, ty0 = 0.2f, ty1 = 1.2f, th = 0.05f;
            tk.Box(V(tx0, ty0, tz0), V(tx1, ty0 + th, tz1), brushed);
            tk.Box(V(tx0, ty0, tz0), V(tx0 + th, ty1, tz1), brushed);
            tk.Box(V(tx1 - th, ty0, tz0), V(tx1, ty1, tz1), brushed);
            tk.Box(V(tx0, ty0, tz0), V(tx1, ty1, tz0 + th), brushed);
            tk.Box(V(tx0, ty0, tz1 - th), V(tx1, ty1, tz1), brushed);
            tk.Box(V(tx0 - 0.04f, ty1, tz0 - 0.04f), V(tx1 + 0.04f, ty1 + 0.04f, tz0 + 0.06f), brushed);
            tk.Box(V(tx0 - 0.04f, ty1, tz1 - 0.06f), V(tx1 + 0.04f, ty1 + 0.04f, tz1 + 0.04f), brushed);
            tk.Box(V(tx1 - 0.06f, ty1, tz0), V(tx1 + 0.04f, ty1 + 0.04f, tz1), brushed);
            foreach (var x in new[] { tx0 + 0.15f, tx1 - 0.15f }) foreach (var z in new[] { tz0 + 0.15f, tz1 - 0.15f }) tk.Box(V(x - 0.04f, FL, z - 0.04f), V(x + 0.04f, ty0, z + 0.04f), brushed);
            tk.Cyl(rusty, V(tx1 + 0.1f, FL, tz0 + 0.4f), 0.05f, 1.1f, 8, true);
            tk.Tube(rusty, new[] { V(tx1 + 0.1f, 1.2f, tz0 + 0.4f), V(tx1 + 0.1f, 1.35f, tz0 + 0.4f), V(tx1 - 0.2f, 1.35f, tz0 + 0.4f) }, 0.05f, 8);
            K.Put("Scald tank", tk, V(-12.5f, 0.7f, 17.5f), k, MapKit.Col.Mesh, 1.5f);
            var wt = new MB(K);
            wt.Box(V(tx0 + th, 0.95f, tz0 + th), V(tx1 - th, 0.96f, tz1 - th), null, null, water, null, null, null);
            K.Put("Scald water", wt, V(-12.5f, 0.95f, 17.5f), k, MapKit.Col.None, 1f, shadows: false, baked: false, ambient: new Color(0.03f, 0.03f, 0.03f));
            Marker("Scald min", V(tx0 + th, ty0 + th, tz0 + th), k); Marker("Scald max", V(tx1 - th, 0.955f, tz1 - th), k);
            // the band saw (by the door): base, table, column, wheel housings, the blade between
            var sw = new MB(K);
            Vector3 sb = V(1.8f, FL, 3.2f);
            sw.Box(sb + V(-0.35f, 0, -0.3f), sb + V(0.35f, 0.88f, 0.3f), sawPaint);
            sw.Box(sb + V(-0.48f, 0.88f, -0.48f), sb + V(0.48f, 0.93f, 0.48f), stainless);
            sw.Box(sb + V(-0.12f, 0.93f, 0.18f), sb + V(0.12f, 2.05f, 0.42f), sawPaint);
            sw.Box(sb + V(-0.36f, 1.65f, -0.2f), sb + V(0.36f, 2.3f, 0.45f), sawPaint);
            sw.Box(sb + V(-0.003f, 0.93f, -0.05f), sb + V(0.003f, 1.65f, 0.02f), brushed);
            sw.Box(sb + V(-0.08f, 1.45f, -0.08f), sb + V(0.08f, 1.65f, 0.05f), rusty);
            Panel(sw, danger, sb + V(0, 1.95f, -0.205f), Vector3.right, 0.48f, 0.36f);
            // (138: its own boxes, the blade between table (0.93) and guide (1.65) left open: one box round it all kept everything off the blade)
            var sawGo = K.Put("Band saw", sw, sb, k, MapKit.Col.None, 2f);
            foreach (var (mn, mx) in new[] { (V(-0.48f, 0, -0.48f), V(0.48f, 0.93f, 0.48f)), (V(-0.12f, 0.93f, 0.18f), V(0.12f, 1.65f, 0.42f)), (V(-0.36f, 1.65f, -0.2f), V(0.36f, 2.3f, 0.45f)) })
            {
                var bc = sawGo.AddComponent<BoxCollider>();
                bc.center = (mn + mx) * 0.5f;
                bc.size = mx - mn;
            }
            // its blade: right = the cut's plane's normal, forward = the way things are pushed into it, from the table (0.93) up to the guide (1.65)
            Marker("Saw blade", sb + V(0, 1.29f, -0.015f), k);
            // steel tables
            Table(k, V(-4.2f, FL, 17.2f), 2.0f, 0.8f, 0f);
            Table(k, V(-1.3f, FL, 17.2f), 2.0f, 0.8f, 0f);
            Table(k, V(2.7f, FL, 7.4f), 1.6f, 0.8f, 90f);     // (138: out from under the rail: the carcasses hang lower)
            // the stun pen by the door: pipe railings with a gap to walk in
            var pen = new MB(K);
            float px0 = -14.5f, px1 = -11.4f, pz0 = 0.6f, pz1 = 3.6f;
            foreach (var (x, z) in new[] { (px0, pz1), (px1, pz1), (px1, pz0), (px1, 2.2f), (-12.9f, pz1) }) pen.Cyl(rust, V(x, FL, z), 0.04f, 1.2f, 8, true);
            foreach (var hy in new[] { 0.45f, 0.85f, 1.18f })
            {
                pen.Tube(rust, new[] { V(px0, hy, pz1), V(px1, hy, pz1), V(px1, hy, 2.2f) }, 0.025f, 6);
            }
            K.Put("Stun pen", pen, V(-13, 0.7f, 2.2f), k, MapKit.Col.Mesh, 0.6f);
            // knives on a board, hoses, a wet floor sign, drums, crates of off-cuts
            var kn = new MB(K);
            kn.Box(V(-14.75f, 1.35f, 11.0f), V(-14.7f, 1.75f, 12.4f), wood);
            for (int i = 0; i < 6; i++)
            {
                float z = 11.15f + i * 0.21f;
                kn.Box(V(-14.7f, 1.48f, z - 0.015f), V(-14.66f, 1.6f, z + 0.015f), black);
                kn.Box(V(-14.69f, 1.6f, z - 0.02f), V(-14.685f, 1.6f + 0.18f + 0.06f * (i % 3), z + 0.02f), brushed);
            }
            K.Put("Knife board", kn, V(-14.7f, 1.55f, 11.7f), k, MapKit.Col.Box, 1f);
            K.Model("garden_hose_wall_mounted_01", V(-14.55f, 0.9f, 7.5f), 90, 0.6f, k, MapKit.Col.Box);
            K.Model("garden_hose_wall_mounted_01", V(3.8f, 0.9f, 3.5f), -90, 0.6f, k, MapKit.Col.Box);
            K.Model("WetFloorSign_01", V(-6.5f, 0.08f, 11.2f), 40, 0.62f, k, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(-2.4f, FL, 19.3f), 10, 0.32f, k, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(-2.3f, FL + 0.32f, 19.32f), -5, 0.32f, k, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(-3.1f, FL, 19.3f), 3, 0.32f, k, MapKit.Col.Box);
            K.Model("Barrel_01", V(3.3f, FL, 19.2f), 0, 0.9f, k, MapKit.Col.Box);
        }

        static void Table(Transform parent, Vector3 at, float len, float wd, float yaw)
        {
            var mb = new MB(K);
            mb.Box(V(-len / 2, 0.86f, -wd / 2), V(len / 2, 0.9f, wd / 2), stainless);
            mb.Box(V(-len / 2, 0.9f, -wd / 2), V(len / 2, 0.96f, -wd / 2 + 0.02f), stainless);
            mb.Box(V(-len / 2 + 0.05f, 0.25f, -wd / 2 + 0.05f), V(len / 2 - 0.05f, 0.27f, wd / 2 - 0.05f), stainless);
            foreach (var x in new[] { -len / 2 + 0.06f, len / 2 - 0.06f }) foreach (var z in new[] { -wd / 2 + 0.06f, wd / 2 - 0.06f }) mb.Box(V(x - 0.02f, 0, z - 0.02f), V(x + 0.02f, 0.86f, z + 0.02f), stainless);
            var q = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < mb.V.Count; i++) { mb.V[i] = q * mb.V[i] + at; mb.N[i] = q * mb.N[i]; }
            K.Put("Steel table", mb, at + V(0, 0.5f, 0), parent, MapKit.Col.Box, 1.6f);
        }

        // a trolley on the rail at `top`, a chain and an S-hook; what hangs on it: 0 nothing, 1 a pig half, 2 a beef quarter.
        // "Hook N" (on the kill floor's loop: the game moves it) / "Cold hook N", at the trolley; under it "Trolley" (trolley, chain, hook),
        // "Tip" (where things are hung: an empty) and "Carcass" (pivot at the hook, a box collider: the game swings it). None baked (they move).
        static readonly Color HookAmb = new(0.13f, 0.11f, 0.1f);
        static void Hook(Transform parent, Vector3 top, int what, float yaw, int no, bool cold = false, float hang = 2.17f)
        {
            var go = new GameObject(cold ? $"Cold hook {no}" : $"Hook {no}");
            go.transform.SetParent(parent, false);
            go.transform.position = top;
            var mb = new MB(K);
            mb.Box(top + V(-0.07f, -0.02f, -0.05f), top + V(0.07f, 0.1f, 0.05f), rusty);
            mb.Cyl(rusty, top + V(0, 0.07f, -0.07f), 0.035f, 0.02f, 8, true);
            // (138: big hooks hanging low on long chains, the hook's bowl ~1.95 m up, in reach)
            float cl = top.y - hang + (what == 0 ? 0.03f : 0.08f) * (R() - 0.5f);
            mb.Tube(chain, new[] { top + V(0, -0.02f, 0), top + V(0, -cl, 0) }, 0.012f, 6);
            for (float y = 0.08f; y < cl - 0.05f; y += 0.07f) mb.Box(top + V(-0.016f, -y - 0.025f, -0.004f), top + V(0.016f, -y + 0.025f, 0.004f), chain);
            var h = top + V(0, -cl, 0);
            mb.Tube(hookSteel, new[] { h, h + V(0, -0.12f, 0.07f), h + V(0, -0.22f, 0.02f), h + V(0, -0.21f, -0.08f), h + V(0, -0.12f, -0.12f), h + V(0, -0.06f, -0.11f) }, 0.018f, 8);
            mb.Cyl(hookSteel, h + V(0, -0.08f, -0.11f), 0.012f, 0.06f, 6, true);
            K.Put("Trolley", mb, top, go.transform, MapKit.Col.None, 0.3f, baked: false, ambient: HookAmb);
            var hook = h + V(0, -0.22f, 0);
            var tip = new GameObject("Tip");
            tip.transform.SetParent(go.transform, false);
            tip.transform.position = hook + V(0, 0.04f, -0.06f);
            if (what == 0) return;
            var c = new MB(K);
            float len = what == 1 ? 1.25f : 1.6f, r = what == 1 ? 0.17f : 0.22f;
            if (what == 1) Carcass(c, hook, yaw, len, r, pigSkin, pigFace);
            else Carcass(c, hook, yaw, len, r, beefFat, beefFace);
            var cg = K.Put("Carcass", c, hook, go.transform, MapKit.Col.Hull, 1f, baked: false, ambient: HookAmb);     // (155: a box before)
        }

        // an empty that tells the game where something is
        static Transform Marker(string name, Vector3 at, Transform parent, Quaternion? rot = null)
        {
            var m = new GameObject(name);
            m.transform.SetParent(parent, false);
            m.transform.position = at;
            m.transform.rotation = rot ?? Quaternion.identity;
            return m.transform;
        }

        /// <summary>
        /// A carcass split along its back, hanging by its hind legs from `hook`, turned `yaw`: a lathe of half ellipses round its length, the outer
        /// side skin / fat, the flat cut face (z = 0 before turning) the face picture (u across back -> belly, v along it). Smooth normals.
        /// </summary>
        static void Carcass(MB mb, Vector3 hook, float yaw, float len, float r, Material skin, Material face)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            // profile: half depth (back to belly) and how far it stands out of the face, along t (0 the hocks, 1 the neck)
            float[] tt = { 0f, 0.06f, 0.14f, 0.24f, 0.36f, 0.5f, 0.64f, 0.76f, 0.88f, 1f };
            float[] dd = { 0.18f, 0.28f, 0.62f, 1.0f, 0.86f, 0.78f, 0.8f, 0.95f, 0.82f, 0.55f };
            float Prof(float x) { for (int i = 1; i < tt.Length; i++) if (x <= tt[i]) return Mathf.Lerp(dd[i - 1], dd[i], Mathf.SmoothStep(0, 1, (x - tt[i - 1]) / (tt[i] - tt[i - 1]))); return dd[^1]; }
            const int RINGS = 22, SEG = 12;
            var P = new Vector3[RINGS + 1, SEG + 1];
            for (int i = 0; i <= RINGS; i++)
            {
                float u = i / (float)RINGS, pr = Prof(u) * r;
                float y = -len * u;
                float lean = Mathf.Sin(u * Mathf.PI) * 0.04f;                 // (the belly side hangs out a little)
                for (int j = 0; j <= SEG; j++)
                {
                    float a = Mathf.PI * j / SEG;                                // 0 = back, pi = belly
                    float across = -Mathf.Cos(a) * pr + lean;
                    float outz = Mathf.Sin(a) * pr * 0.82f * (1f + 0.06f * Mathf.Sin(u * 17f + j));
                    P[i, j] = V(across, y, outz);
                }
            }
            Vector3 W(Vector3 p) => hook + q * p;
            // outside
            int o = mb.V.Count;
            for (int i = 0; i <= RINGS; i++)
                for (int j = 0; j <= SEG; j++)
                {
                    var dv = P[Mathf.Min(i + 1, RINGS), j] - P[Mathf.Max(i - 1, 0), j];
                    var du = P[i, Mathf.Min(j + 1, SEG)] - P[i, Mathf.Max(j - 1, 0)];
                    var n = Vector3.Cross(du, dv).normalized;
                    if (n.z < -0.2f) n = -n;
                    mb.V.Add(W(P[i, j])); mb.N.Add(q * n); mb.U.Add(V2(j / (float)SEG, i / (float)RINGS * 3f));
                }
            var tr = mb.Sub(skin);
            for (int i = 0; i < RINGS; i++)
                for (int j = 0; j < SEG; j++)
                {
                    int a = o + i * (SEG + 1) + j, b = a + SEG + 1;
                    tr.Add(a); tr.Add(b); tr.Add(a + 1); tr.Add(a + 1); tr.Add(b); tr.Add(b + 1);
                }
            // the cut face: rings' ends (j = 0 back, j = SEG belly) joined across at z = 0
            int f = mb.V.Count;
            var fn = q * Vector3.back;
            for (int i = 0; i <= RINGS; i++)
            {
                var a = P[i, 0]; var b = P[i, SEG];
                mb.V.Add(W(V(a.x, a.y, 0))); mb.N.Add(fn); mb.U.Add(V2(0, 1f - i / (float)RINGS));
                mb.V.Add(W(V(b.x, b.y, 0))); mb.N.Add(fn); mb.U.Add(V2(1, 1f - i / (float)RINGS));
            }
            var tf = mb.Sub(face);
            for (int i = 0; i < RINGS; i++)
            {
                int a = f + i * 2, b = a + 2;
                tf.Add(a); tf.Add(a + 1); tf.Add(b); tf.Add(a + 1); tf.Add(b + 1); tf.Add(b);
            }
            // ends: the neck closed with face, the hocks round the hook
            var c = mb.Sub(face);
            int cN = mb.V.Count;
            var nb = P[RINGS, SEG / 2];
            mb.V.Add(W(V(0, nb.y - 0.02f, nb.z * 0.3f))); mb.N.Add(q * Vector3.down); mb.U.Add(V2(0.5f, 0.02f));
            for (int j = 0; j <= SEG; j++) { mb.V.Add(W(P[RINGS, j])); mb.N.Add(q * Vector3.down); mb.U.Add(V2(j / (float)SEG, 0.03f)); }
            for (int j = 0; j < SEG; j++) { c.Add(cN); c.Add(cN + 2 + j); c.Add(cN + 1 + j); }
        }

        // ------------------------------------------------------------------ the cold room
        static void ColdRoom()
        {
            var c = new GameObject("Cold room").transform; c.SetParent(K.Root, false);
            var rail = new MB(K);
            // (174, owner: "the currently layout of that one certain room to the right side ... is kind of weird. Maybe it could be changed?": two rails across
            // it left no room to get anybody onto a hook) the carcasses in two rows along the east wall, and before them room to work: one rail of
            // empty hooks, low and well apart, in the lamp's light; a table, shelves and the cooler round the walls
            const float RY = 3.05f;
            foreach (var x in new[] { 12.75f, 13.95f })
            {
                rail.Box(V(x - 0.04f, RY - 0.06f, 0.6f), V(x + 0.04f, RY + 0.06f, 12.6f), rusty);
                for (float z = 1.2f; z < 12.6f; z += 2.4f) rail.Box(V(x - 0.02f, RY, z - 0.02f), V(x + 0.02f, CH, z + 0.02f), rusty);
            }
            const float BZ = 4.4f;
            rail.Box(V(5.3f, RY - 0.06f, BZ - 0.04f), V(11.4f, RY + 0.06f, BZ + 0.04f), rusty);
            for (float x = 5.6f; x < 11.4f; x += 1.85f) rail.Box(V(x - 0.02f, RY, BZ - 0.02f), V(x + 0.02f, CH, BZ + 0.02f), rusty);
            K.Put("Cold rails", rail, V(9.5f, RY, 6.4f), c, MapKit.Col.None, 0.4f);
            int n = 100;
            foreach (var x in new[] { 12.75f, 13.95f })
                for (float z = 1.15f; z < 12.3f; z += 0.86f)
                    Hook(c, V(x, RY, z + (R() - 0.5f) * 0.08f), n % 3 == 0 ? 1 : 2, (R() - 0.5f) * 36f, n++, true);
            for (int i = 0; i < 5; i++) Hook(c, V(5.9f + i * 1.25f, RY, BZ), 0, 0f, n++, true, 1.92f);
            // sealed light fittings: the one over the work place burns, the one by the carcasses is dead
            var fx = new MB(K);
            foreach (var x in new[] { 8.4f, 11.6f })
            {
                fx.Box(V(x - 0.65f, CH - 0.1f, 6.25f), V(x + 0.65f, CH, 6.55f), housing);
                fx.Box(V(x - 0.6f, CH - 0.12f, 6.3f), V(x + 0.6f, CH - 0.1f, 6.5f), x > 10f ? tubeDead : coldTube);
            }
            K.Put("Cold room lights", fx, V(9.5f, CH, 6.4f), c, MapKit.Col.None, 0.5f, shadows: false);
            // the cooler under the ceiling: a steel case, two fans behind their guards, its pipes
            var ev = new MB(K);
            ev.Box(V(7.2f, 2.78f, 12.35f), V(10.2f, 3.35f, 12.95f), stainless);
            foreach (var x in new[] { 7.95f, 9.45f })
            {
                ev.Cyl(black, V(x, 3.065f, 12.345f), 0.23f, 0.02f, 24, true, true);
                for (int q = 0; q < 4; q++)
                {
                    var ring = new List<Vector3>();
                    for (int j = 0; j <= 20; j++) { float an = j / 20f * Mathf.PI * 2; ring.Add(V(x + Mathf.Cos(an) * (0.06f + q * 0.055f), 3.065f + Mathf.Sin(an) * (0.06f + q * 0.055f), 12.32f)); }
                    ev.Tube(chain, ring.ToArray(), 0.004f, 5);
                }
                ev.Box(V(x - 0.23f, 3.055f, 12.325f), V(x + 0.23f, 3.075f, 12.335f), chain);
                ev.Box(V(x - 0.01f, 2.84f, 12.325f), V(x + 0.01f, 3.29f, 12.335f), chain);
            }
            ev.Tube(rusty, new[] { V(10.2f, 3.0f, 12.75f), V(10.7f, 3.0f, 12.75f), V(10.7f, CH, 12.75f) }, 0.025f, 8);
            ev.Tube(rusty, new[] { V(10.2f, 3.15f, 12.65f), V(10.55f, 3.15f, 12.65f), V(10.55f, CH, 12.65f) }, 0.018f, 8);
            K.Put("Cooler", ev, V(8.7f, 3.0f, 12.6f), c, MapKit.Col.None, 0.8f);
            Table(c, V(8.4f, FL, 12.3f), 2.4f, 0.8f, 0);
            K.Model("Shelf_01", V(6.4f, FL, 0.62f), 0, 1.9f, c, MapKit.Col.Box);
            K.Model("Shelf_01", V(9.0f, FL, 0.62f), 0, 1.9f, c, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(5.0f, FL, 12.45f), 4, 0.32f, c, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(5.0f, FL + 0.32f, 12.45f), -6, 0.32f, c, MapKit.Col.Box);
            K.Model("plastic_crate_02", V(5.75f, FL, 12.42f), -4, 0.32f, c, MapKit.Col.Box);
            K.Model("Barrel_01", V(11.3f, FL, 0.8f), 40, 0.9f, c, MapKit.Col.Box);
            // drain in the middle
            var dr = new MB(K);
            dr.Box(V(9.2f, FL + 0.002f, 6.1f), V(9.8f, FL + 0.004f, 6.7f), null, null, grate, null, null, null);
            K.Put("Cold room drain", dr, V(9.5f, FL, 6.4f), c, MapKit.Col.None, 0.3f, shadows: false);
            Marker("Drain 0", V(9.5f, FL, 6.4f), c);
        }

        // ------------------------------------------------------------------ the office
        // (174, owner: "i meant the office room should be changed": 10 x 7 m with one desk against the wall between nothing) Two rooms now: the foreman's
        // office by the window onto the kill floor, and past a partition the men's break room: lockers with their bench, a table, a kitchen counter,
        // aprons on their pegs.
        static void Office()
        {
            var o = new GameObject("Office").transform; o.SetParent(K.Root, false);
            var board = K.Plain("lino", new Color(0.30f, 0.32f, 0.27f), 0.35f); var veneer = K.Plain("veneer", new Color(0.36f, 0.25f, 0.16f), 0.4f);
            var cork = K.Plain("cork", new Color(0.42f, 0.29f, 0.17f), 0.1f); var paper = K.Plain("paper", new Color(0.72f, 0.70f, 0.62f), 0.15f);
            var paperY = K.Plain("papery", new Color(0.70f, 0.58f, 0.25f), 0.15f); var seat = K.Plain("seat", new Color(0.28f, 0.08f, 0.06f), 0.45f);
            var enamel = K.Plain("enamel", new Color(0.70f, 0.69f, 0.62f), 0.6f); var apron = K.Plain("apron", new Color(0.60f, 0.58f, 0.53f), 0.5f);
            var cabinet = K.Plain("cabinet", new Color(0.33f, 0.36f, 0.30f), 0.4f, 0.3f); var mug = K.Plain("mug", new Color(0.20f, 0.28f, 0.42f), 0.6f);
            void Set(MB m, int from, Vector3 at, float yaw)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                for (int i = from; i < m.V.Count; i++) { m.V[i] = q * m.V[i] + at; m.N[i] = q * m.N[i]; }
            }
            void Stands(string name, MB m, Vector3 at, float yaw, float px = 1.2f) { Set(m, 0, at, yaw); K.Put(name, m, at + V(0, 0.4f, 0), o, MapKit.Col.Hull, px); }
            // the partition: from the back wall, open at the front end
            var pw = new MB(K);
            pw.Box(V(8.24f, FL, 16.2f), V(8.36f, 1.15f, 20f), veneer, veneer, null, null, null, veneer);
            pw.Box(V(8.24f, 1.15f, 16.2f), V(8.36f, OH, 20f), paint, paint, null, null, null, paint);
            pw.Box(V(8.22f, 1.13f, 16.18f), V(8.38f, 1.18f, 20f), black);
            K.Put("Partition", pw, V(8.3f, 1.5f, 18.1f), o, MapKit.Col.Mesh, 1.2f);
            // ---- the foreman's
            K.Model("metal_office_desk", V(4.85f, FL, 17.9f), 90, 0.76f, o, MapKit.Col.Box);
            MB Chair(bool arms)
            {
                var m = new MB(K);
                m.Box(V(-0.22f, 0.43f, -0.22f), V(0.22f, 0.49f, 0.22f), seat);
                m.Box(V(-0.21f, 0.60f, -0.25f), V(0.21f, 0.92f, -0.20f), seat);
                foreach (var s in new[] { -0.20f, 0.20f })
                {
                    m.Tube(chain, new[] { V(s, 0f, 0.21f), V(s, 0.43f, 0.18f) }, 0.012f, 6);
                    m.Tube(chain, new[] { V(s, 0f, -0.24f), V(s, 0.43f, -0.20f), V(s, 0.88f, -0.235f) }, 0.012f, 6);
                    if (arms) m.Tube(chain, new[] { V(s * 1.2f, 0.45f, 0.17f), V(s * 1.2f, 0.66f, 0.15f), V(s * 1.2f, 0.66f, -0.22f) }, 0.012f, 6);
                }
                return m;
            }
            Stands("Chair", Chair(true), V(5.95f, FL, 17.75f), -78f);
            var fc = new MB(K);
            for (int i = 0; i < 3; i++)
            {
                float z0 = 17.6f + i * 0.5f, z1 = z0 + 0.46f;
                fc.Box(V(7.62f, FL, z0), V(8.2f, FL + 1.28f, z1), cabinet);
                for (int k = 0; k < 4; k++)
                {
                    float y = FL + 0.04f + k * 0.31f, pull = i == 1 && k == 2 ? 0.22f : 0f;      // (one drawer left open)
                    fc.Box(V(7.605f - pull, y, z0 + 0.02f), V(7.62f, y + 0.28f, z1 - 0.02f), cabinet);
                    fc.Box(V(7.58f - pull, y + 0.17f, z0 + 0.16f), V(7.605f - pull, y + 0.19f, z1 - 0.16f), brushed);
                }
            }
            K.Put("Filing cabinets", fc, V(7.9f, 0.8f, 18.3f), o, MapKit.Col.Box, 1.3f);
            K.Model("cardboard_box_01", V(7.9f, FL + 1.28f, 17.85f), 12, 0.3f, o, MapKit.Col.Box);
            K.Model("Shelf_01", V(5.8f, FL, 19.68f), 180, 1.9f, o, MapKit.Col.Box);
            K.Model("metal_trash_can", V(4.6f, FL, 19.3f), 0, 0.5f, o, MapKit.Col.Box);
            var fd = new MB(K);
            for (int i = 0; i < 5; i++) FloorMark(fd, i == 2 ? paperY : paper, V(4.72f + 0.3f * R(), FL + 0.762f + i * 0.001f, 17.55f + 0.7f * R()), 0.21f, 0.29f, 360 * R());
            int lampAt = fd.V.Count;
            fd.Cyl(black, V(0, 0, 0), 0.075f, 0.02f, 16, true);
            fd.Tube(black, new[] { V(0, 0.02f, 0), V(0, 0.26f, -0.06f), V(0, 0.36f, 0.08f) }, 0.008f, 6);
            fd.Cyl(cabinet, V(0, 0.31f, 0.11f), 0.065f, 0.07f, 16, true, false);
            fd.Cyl(warm, V(0, 0.305f, 0.11f), 0.045f, 0.012f, 14, false, true);
            Set(fd, lampAt, V(4.62f, FL + 0.762f, 18.42f), 130f);
            fd.Cyl(mug, V(5.0f, FL + 0.762f, 17.4f), 0.038f, 0.09f, 14, false);
            K.Put("Desk things", fd, V(4.8f, 0.9f, 17.9f), o, MapKit.Col.None, 0.6f, shadows: false);
            // ---- the notice board and the pegs with aprons on the south wall, the clock, the extinguisher
            var nb = new MB(K);
            nb.Box(V(5.5f, 1.25f, 13.25f), V(7.3f, 2.15f, 13.275f), veneer);
            nb.Box(V(5.54f, 1.29f, 13.275f), V(7.26f, 2.11f, 13.28f), cork);
            for (int i = 0; i < 11; i++)
            {
                float w = 0.15f + 0.09f * R(), h = 0.2f + 0.1f * R(), x = 5.6f + (i % 6) * 0.27f + 0.03f * R(), y = i < 6 ? 1.75f : 1.36f;
                nb.Box(V(x, y, 13.28f), V(x + w, y + h, 13.282f + 0.0006f * i), i % 4 == 1 ? paperY : paper);
            }
            Panel(nb, wash, V(8.3f, 1.75f, 13.262f), Vector3.left, 0.5f, 0.38f);
            nb.Box(V(9.7f, 1.72f, 13.25f), V(12.3f, 1.80f, 13.275f), veneer);
            for (int i = 0; i < 7; i++)
            {
                float x = 9.9f + i * 0.37f;
                nb.Tube(brushed, new[] { V(x, 1.75f, 13.27f), V(x, 1.74f, 13.34f), V(x, 1.78f, 13.36f) }, 0.006f, 6);
                if (i == 2 || i == 5) continue;
                // (an apron: folds hanging from its peg)
                const int F = 9; var row = new[] { 1.76f, 1.5f, 1.1f, 0.72f };
                for (int k = 0; k + 1 < row.Length; k++)
                    for (int q = 0; q + 1 < F; q++)
                    {
                        Vector3 Pt(int kk, int qq) { float s = qq / (F - 1f) - 0.5f, wd = kk == 0 ? 0.05f : 0.20f + 0.05f * kk; return V(x + s * wd, row[kk] + 0.02f * Mathf.Sin(qq * 2f + i), 13.33f + (kk == 0 ? 0.02f : 0.022f * Mathf.Sin(qq * 1.9f + i * 1.3f + kk * 0.5f))); }
                        Vector3 p0 = Pt(k, q), p1 = Pt(k, q + 1), p2 = Pt(k + 1, q + 1), p3 = Pt(k + 1, q);
                        nb.Quad(i == 4 ? rubber : apron, p0, p1, p2, p3, V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
                        nb.Quad(i == 4 ? rubber : apron, p3, p2, p1, p0, V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
                    }
            }
            K.Put("Office walls", nb, V(9f, 1.6f, 13.3f), o, MapKit.Col.None, 0.9f);
            K.Model("korean_fire_extinguisher_01", V(4.5f, FL, 13.6f), 0, 0.55f, o, MapKit.Col.Box);
            // ---- the break room: a table and chairs
            var tb = new MB(K);
            tb.Box(V(-0.85f, 0.71f, -0.42f), V(0.85f, 0.75f, 0.42f), board);
            tb.Box(V(-0.86f, 0.705f, -0.43f), V(0.86f, 0.712f, 0.43f), brushed);
            foreach (var x in new[] { -0.76f, 0.76f }) foreach (var z in new[] { -0.34f, 0.34f }) tb.Box(V(x - 0.02f, 0, z - 0.02f), V(x + 0.02f, 0.705f, z + 0.02f), chain);
            Set(tb, 0, V(11.4f, FL, 17.2f), 8f);
            K.Put("Break table", tb, V(11.4f, 0.5f, 17.2f), o, MapKit.Col.Box, 1.4f);
            Stands("Chair", Chair(false), V(10.95f, FL, 16.35f), 14f);
            Stands("Chair", Chair(false), V(11.95f, FL, 16.42f), -8f);
            Stands("Chair", Chair(false), V(11.1f, FL, 18.05f), 172f);
            Stands("Chair", Chair(false), V(12.75f, FL, 17.55f), -110f);
            var tt = new MB(K);
            float ty = FL + 0.752f;
            tt.Cyl(mug, V(11.0f, ty, 17.05f), 0.038f, 0.09f, 14, false); tt.Cyl(enamel, V(11.75f, ty, 17.42f), 0.038f, 0.09f, 14, false);
            tt.Cyl(brushed, V(11.38f, ty, 17.2f), 0.06f, 0.018f, 16, true);
            for (int i = 0; i < 9; i++) FloorMark(tt, i % 3 == 0 ? paperY : paper, V(11.5f + 0.35f * R(), ty + 0.001f + i * 0.0006f, 17.0f + 0.28f * R()), 0.063f, 0.088f, 360 * R());
            FloorMark(tt, paper, V(10.85f, ty + 0.001f, 17.4f), 0.3f, 0.4f, 24f);
            K.Put("Table things", tt, V(11.4f, 0.9f, 17.2f), o, MapKit.Col.None, 0.5f, shadows: false);
            // the counter along the back wall: cupboards, a sink, a kettle, a microwave; the fridge beside it
            var kc = new MB(K);
            kc.Box(V(10.7f, FL + 0.08f, 19.45f), V(13.6f, 0.92f, 20f), cabinet);
            kc.Box(V(10.72f, FL, 19.52f), V(13.58f, FL + 0.08f, 20f), black);
            kc.Box(V(10.66f, 0.92f, 19.40f), V(13.64f, 0.96f, 20f), board);
            for (int i = 0; i < 5; i++) { float x = 10.72f + i * 0.576f; kc.Box(V(x + 0.01f, FL + 0.1f, 19.435f), V(x + 0.566f, 0.90f, 19.45f), cabinet); kc.Box(V(x + 0.47f, 0.66f, 19.415f), V(x + 0.49f, 0.80f, 19.435f), brushed); }
            K.Put("Kitchen counter", kc, V(12.1f, 0.6f, 19.7f), o, MapKit.Col.Box, 1.3f);
            var kt = new MB(K);
            kt.Box(V(12.45f, 0.96f, 19.5f), V(13.15f, 0.968f, 19.93f), stainless); kt.Box(V(12.5f, 0.968f, 19.54f), V(12.95f, 0.9695f, 19.86f), black);
            kt.Tube(brushed, new[] { V(12.72f, 0.965f, 19.9f), V(12.72f, 1.2f, 19.9f), V(12.72f, 1.24f, 19.82f), V(12.72f, 1.19f, 19.74f) }, 0.011f, 8);
            kt.Box(V(10.85f, 0.96f, 19.58f), V(11.35f, 1.24f, 19.95f), enamel); kt.Box(V(10.88f, 0.99f, 19.572f), V(11.22f, 1.21f, 19.58f), black);
            kt.Cyl(brushed, V(11.7f, 0.96f, 19.72f), 0.075f, 0.17f, 18, true); kt.Tube(black, new[] { V(11.63f, 1.09f, 19.72f), V(11.56f, 1.08f, 19.72f), V(11.56f, 1.0f, 19.72f), V(11.63f, 0.98f, 19.72f) }, 0.01f, 6);
            for (int i = 0; i < 3; i++) kt.Cyl(i == 1 ? mug : enamel, V(12.0f + i * 0.11f, 0.96f, 19.78f - 0.05f * (i % 2)), 0.036f, 0.09f, 12, true);
            kt.Box(V(10.7f, 1.5f, 19.68f), V(12.4f, 2.1f, 20f), cabinet);
            for (int i = 0; i < 3; i++) kt.Box(V(10.71f + i * 0.566f, 1.51f, 19.668f), V(11.265f + i * 0.566f, 2.09f, 19.68f), cabinet);
            K.Put("Kitchen things", kt, V(12f, 1.3f, 19.7f), o, MapKit.Col.None, 1f);
            var fr = new MB(K);
            fr.Box(V(13.95f, FL + 0.03f, 19.32f), V(14.62f, 1.62f, 19.95f), enamel);
            fr.Box(V(13.95f, 1.18f, 19.312f), V(14.62f, 1.19f, 19.32f), black); fr.Box(V(13.99f, 0.75f, 19.28f), V(14.01f, 1.1f, 19.32f), brushed); fr.Box(V(13.99f, 1.26f, 19.28f), V(14.01f, 1.5f, 19.32f), brushed);
            K.Put("Fridge", fr, V(14.3f, 0.9f, 19.6f), o, MapKit.Col.Box, 1.2f);
            // lockers along the east wall (Token sits on them), one open, a bench before them
            var lk = new MB(K);
            for (int i = 0; i < 6; i++)
            {
                float z0 = 13.9f + i * 0.45f, z1 = z0 + 0.43f;
                lk.Box(V(14.3f, FL, z0), V(14.75f, 1.9f, z1), lockerPaint);
                for (int k = 0; k < 4; k++) lk.Box(V(14.295f, 1.55f + k * 0.04f, z0 + 0.08f), V(14.3f, 1.565f + k * 0.04f, z1 - 0.08f), black);
                lk.Box(V(14.29f, 1.0f, z1 - 0.07f), V(14.3f, 1.12f, z1 - 0.05f), brushed);
            }
            K.Put("Lockers", lk, V(14.5f, 1, 15.2f), o, MapKit.Col.Box, 1.5f);
            var bn = new MB(K);
            for (int i = 0; i < 3; i++) bn.Box(V(13.36f + i * 0.115f, 0.52f, 14.0f), V(13.46f + i * 0.115f, 0.55f, 16.4f), wood);
            foreach (var z in new[] { 14.3f, 16.1f }) { bn.Box(V(13.38f, 0.47f, z - 0.03f), V(13.68f, 0.52f, z + 0.03f), chain); bn.Box(V(13.42f, FL, z - 0.03f), V(13.46f, 0.47f, z + 0.03f), chain); bn.Box(V(13.60f, FL, z - 0.03f), V(13.64f, 0.47f, z + 0.03f), chain); }
            K.Put("Bench", bn, V(13.5f, 0.4f, 15.2f), o, MapKit.Col.Box, 1f);
            // a bare bulb over the table
            var bl = new MB(K);
            bl.Tube(chain, new[] { V(11.4f, OH, 17.2f), V(11.4f, 2.35f, 17.2f) }, 0.006f, 4);
            bl.Cyl(warm, V(11.4f, 2.24f, 17.2f), 0.04f, 0.11f, 10, true, true);
            K.Put("Bulb", bl, V(11.4f, 2.5f, 17.2f), o, MapKit.Col.None, 0.3f, shadows: false);
        }
        // ------------------------------------------------------------------ the back hall
        static void BackHall()
        {
            var b = new GameObject("Back hall").transform; b.SetParent(K.Root, false);
            foreach (var x in new[] { -12.5f, -10.0f, -7.5f })
            {
                K.Model("Shelf_01", V(x, FL, 27.35f), 180, 1.9f, b, MapKit.Col.Box);
            }
            K.Model("plastic_crate_02", V(-12.5f, FL, 26.0f), 15, 0.32f, b, MapKit.Col.Box);
            K.Model("cardboard_box_01", V(-10.3f, FL, 26.3f), 30, 0.42f, b, MapKit.Col.Box);
            K.Model("Barrel_01", V(12.4f, FL, 27.1f), 0, 0.9f, b, MapKit.Col.Box);
            K.Model("Barrel_01", V(13.3f, FL, 26.9f), 70, 0.9f, b, MapKit.Col.Box);
            K.Model("Barrel_01", V(12.9f, FL, 26.1f), 140, 0.9f, b, MapKit.Col.Box);
            K.Model("industrial_storage_cart", V(1.8f, FL, 25.6f), 80, 1.0f, b, MapKit.Col.Box);
            K.Model("tool_cart", V(6.5f, FL, 27.1f), 180, 0.95f, b, MapKit.Col.Box);
            K.Model("metal_tool_chest", V(-2.4f, FL, 27.3f), 180, 1.0f, b, MapKit.Col.Box);
            K.Model("plastic_broom", V(-14.5f, FL, 21.0f), 0, 1.35f, b, MapKit.Col.Box);
            var ex = new MB(K);
            ex.Box(V(-0.85f, 2.35f, 27.68f), V(-0.15f, 2.6f, 27.75f), K.Glow("exitsign", new Color(0.9f, 0.1f, 0.08f), new Color(2.2f, 0.12f, 0.08f), bakes: true));
            K.Put("Exit sign", ex, V(-0.5f, 2.47f, 27.7f), b, MapKit.Col.None, 0.3f, shadows: false);
            K.Model("rusted_hacksaw", V(-2.4f, FL + 1.0f, 27.3f), 30, 0.12f, b, MapKit.Col.None);
            // pipes along the ceiling
            var p = new MB(K);
            p.Tube(rusty, new[] { V(-14.6f, BH - 0.25f, 27.4f), V(14.6f, BH - 0.25f, 27.4f) }, 0.06f, 10);
            p.Tube(paintDark, new[] { V(-14.6f, BH - 0.45f, 27.5f), V(14.6f, BH - 0.45f, 27.5f) }, 0.04f, 8);
            p.Tube(rusty, new[] { V(-14.6f, HH - 0.6f, 19.6f), V(3.8f, HH - 0.6f, 19.6f) }, 0.07f, 10);
            K.Put("Pipes", p, V(0, BH, 27.4f), b, MapKit.Col.None, 0.4f);
            Grinder(b);
        }

        // (139) the meat grinder (owner's idea): a hopper big enough for a CARL, its throat, the auger's barrel out to a die plate, a tray under
        // it. The game side (FlowCore.Grinder.cs) finds "Grinder min/max" (the space in the hopper), "Grinder throat" and "Grinder nozzle" (forward = out).
        static void Grinder(Transform b)
        {
            Vector3 G = V(-4.2f, FL, 23.6f);
            const float rimY = 1.3f, thY = 0.85f, rimH = 0.65f, thH = 0.2f, barY = 0.5f;
            var gm = new MB(K);
            // the housing (the auger runs in it), the motor on its side
            gm.Box(G + V(-0.45f, 0, -0.45f), G + V(0.45f, thY, 0.45f), sawPaint);
            gm.Box(G + V(0.45f, 0.3f, -0.25f), G + V(0.92f, 0.8f, 0.25f), sawPaint);
            gm.Box(G + V(0.92f, 0.38f, -0.18f), G + V(0.96f, 0.72f, 0.18f), grate);
            gm.Box(G + V(-0.5f, 0, -0.5f), G + V(0.5f, 0.06f, 0.5f), rusty);
            // the hopper: four sloping sides, steel inside and out, a rolled rim (its own object: the only part of it solid as its shape)
            var hp = new MB(K);
            Vector3[] top = { G + V(-rimH, rimY, -rimH), G + V(rimH, rimY, -rimH), G + V(rimH, rimY, rimH), G + V(-rimH, rimY, rimH) };
            Vector3[] low = { G + V(-thH, thY, -thH), G + V(thH, thY, -thH), G + V(thH, thY, thH), G + V(-thH, thY, thH) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                hp.Quad(sawPaint, top[i], top[j], low[j], low[i], V2(0, 1), V2(1, 1), V2(1, 0), V2(0, 0));
                hp.Quad(brushed, low[i], low[j], top[j], top[i], V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1));
            }
            var rim = new List<Vector3>(top) { top[0] };
            hp.Tube(stainless, rim, 0.025f, 8);
            K.Put("Grinder hopper", hp, G + V(0, 1.05f, 0), b, MapKit.Col.Mesh, 2f);
            // the throat: the auger's flights showing in it, dark
            gm.Box(G + V(-thH, thY - 0.01f, -thH), G + V(thH, thY + 0.002f, thH), null, null, black, null, null, null);
            for (int k = 0; k < 3; k++)
                gm.Tube(rusty, new[] { G + V(-thH + 0.03f, thY + 0.01f, -0.12f + k * 0.12f), G + V(thH - 0.03f, thY + 0.03f, -0.06f + k * 0.12f) }, 0.018f, 6);
            // the barrel out to the front, a ring nut, the die plate (holes) where the mince comes out
            gm.Tube(brushed, new[] { G + V(0, barY, -0.44f), G + V(0, barY, -0.92f) }, 0.16f, 16);
            gm.Tube(rusty, new[] { G + V(0, barY, -0.9f), G + V(0, barY, -0.98f) }, 0.19f, 16);
            for (int s = 0; s < 16; s++)
            {
                float a0 = s * Mathf.PI * 2f / 16f, a1 = (s + 1) * Mathf.PI * 2f / 16f;
                Vector3 c = G + V(0, barY, -0.981f), p0 = c + V(Mathf.Cos(a0), Mathf.Sin(a0), 0) * 0.17f, p1 = c + V(Mathf.Cos(a1), Mathf.Sin(a1), 0) * 0.17f;
                gm.Tri(grate, c, p0, p1, V2(0.5f, 0.5f), V2(0.5f + 0.5f * Mathf.Cos(a0), 0.5f + 0.5f * Mathf.Sin(a0)), V2(0.5f + 0.5f * Mathf.Cos(a1), 0.5f + 0.5f * Mathf.Sin(a1)));
                gm.Tri(grate, c, p1, p0, V2(0.5f, 0.5f), V2(0.5f + 0.5f * Mathf.Cos(a1), 0.5f + 0.5f * Mathf.Sin(a1)), V2(0.5f + 0.5f * Mathf.Cos(a0), 0.5f + 0.5f * Mathf.Sin(a0)));
            }
            Panel(gm, danger, G + V(-0.455f, 0.5f, 0f), Vector3.back, 0.48f, 0.36f);
            // (140: own boxes, the throat left open 16 cm down: what goes in sinks out of sight into the black there, a bite at a time;
            // the whole machine's mesh as its collider held everything on the throat's face)
            var grGo = K.Put("Grinder", gm, G + V(0, 0.6f, 0), b, MapKit.Col.None, 2f);
            Vector3 gp = G + V(0, 0.6f, 0);
            foreach (var (mn, mx) in new[]
            {
                (V(-0.5f, 0, -0.5f), V(0.5f, 0.06f, 0.5f)),                          // base
                (V(-0.45f, 0, -0.45f), V(-thH, thY, 0.45f)), (V(thH, 0, -0.45f), V(0.45f, thY, 0.45f)),      // the housing round the throat
                (V(-thH, 0, -0.45f), V(thH, thY, -thH)), (V(-thH, 0, thH), V(thH, thY, 0.45f)),
                (V(-thH, 0, -thH), V(thH, thY - 0.16f, thH)),                          // the throat's floor (the auger), 16 cm down
                (V(0.45f, 0.3f, -0.25f), V(0.96f, 0.8f, 0.25f)),                       // motor
                (V(-0.17f, barY - 0.17f, -0.98f), V(0.17f, barY + 0.17f, -0.44f)),     // barrel and die
            })
            {
                var bc = grGo.AddComponent<BoxCollider>();
                bc.center = G + (mn + mx) * 0.5f - gp;
                bc.size = mx - mn;
            }
            // the tray under the die: a steel tub on the floor
            var tr = new MB(K);
            Vector3 t0 = G + V(-0.36f, 0, -1.62f), t1 = G + V(0.36f, 0.2f, -1.02f);
            tr.Box(V(t0.x, t0.y, t0.z), V(t1.x, t0.y + 0.02f, t1.z), stainless);
            tr.Box(V(t0.x, t0.y, t0.z), V(t0.x + 0.02f, t1.y, t1.z), stainless);
            tr.Box(V(t1.x - 0.02f, t0.y, t0.z), V(t1.x, t1.y, t1.z), stainless);
            tr.Box(V(t0.x, t0.y, t0.z), V(t1.x, t1.y, t0.z + 0.02f), stainless);
            tr.Box(V(t0.x, t0.y, t1.z - 0.02f), V(t1.x, t1.y, t1.z), stainless);
            K.Put("Grinder tray", tr, (t0 + t1) * 0.5f, b, MapKit.Col.Mesh, 2f);
            // old blood round it, a lamp over it
            var st = new MB(K);
            FloorMark(st, oldBlood, G + V(0, 0.004f, -1.3f), 1.5f, 1.1f, 12);
            FloorMark(st, oldBlood, G + V(-0.6f, 0.004f, -0.2f), 0.9f, 0.7f, 70);
            K.Put("Grinder stains", st, G + V(0, 0, -1f), b, MapKit.Col.None, 0.2f, shadows: false, baked: false);
            var lm = new MB(K);
            lm.Cyl(black, G + V(0, BH - 0.7f, 0), 0.01f, 0.7f, 6, false);
            lm.Cyl(paintDark, G + V(0, BH - 0.86f, 0), 0.16f, 0.16f, 12, true);
            K.Put("Grinder lamp shade", lm, G + V(0, BH - 0.6f, 0), b, MapKit.Col.None, 0.3f, shadows: false);
            K.Lamp("Grinder lamp", LightType.Point, G + V(0, BH - 0.95f, 0), Quaternion.identity, new Color(1f, 0.70f, 0.38f), 1.7f, 5f, 60f, false, realtime: false, parent: b);
            Marker("Grinder min", G + V(-rimH, thY, -rimH), b);
            Marker("Grinder max", G + V(rimH, rimY, rimH), b);
            Marker("Grinder throat", G + V(0, thY + 0.01f, 0), b);
            Marker("Grinder nozzle", G + V(0, barY - 0.06f, -1.0f), b, Quaternion.Euler(0, 180, 0));
        }

        // ------------------------------------------------------------------ old blood and dirt
        static void Grime()
        {
            var g = new GameObject("Grime").transform; g.SetParent(K.Root, false);
            var mb = new MB(K);
            // on the kill floor: under the rail, round the gutter, by the tank and the saw
            for (int i = 0; i < 18; i++)
            {
                float x = -12f + 13f * R(), z = R() < 0.5f ? 15f + (R() - 0.5f) * 2f : 5f + (R() - 0.5f) * 2f;
                FloorMark(mb, oldBlood, V(x, KillY(z) + 0.004f, z), 0.5f + 1.3f * R(), 0.4f + 1.0f * R(), 360 * R());
            }
            for (int i = 0; i < 10; i++) { float x = -14f + 17.5f * R(), z = 9.0f + 2f * R(); FloorMark(mb, oldBlood, V(x, KillY(z) + 0.004f, z), 0.8f + 1.2f * R(), 0.5f + 0.6f * R(), 360 * R()); }
            FloorMark(mb, oldBlood, V(-10.1f, KillY(17.5f) + 0.004f, 17.5f), 1.4f, 2.6f, 5);
            FloorMark(mb, oldBlood, V(1.8f, KillY(3.2f) + 0.004f, 2.4f), 1.6f, 1.1f, 20);
            FloorMark(mb, grime, V(-12.9f, KillY(2f) + 0.004f, 2f), 2.6f, 2.6f, 0);
            // the cold room floor under the meat
            for (int i = 0; i < 10; i++) FloorMark(mb, oldBlood, V(5.6f + 5.6f * R(), FL + 0.004f, R() < 0.7f ? 4.4f + 0.8f * (R() - 0.5f) : 6.4f), 0.4f + 0.7f * R(), 0.3f + 0.5f * R(), 360 * R());
            // runs and splashes on the kill floor's tiles
            for (int i = 0; i < 12; i++)
            {
                float z = 1f + 18f * R();
                Panel(mb, oldBloodWall, V(-14.744f, 0.4f + 1.2f * R(), z), Vector3.forward, 0.5f + 0.9f * R(), 0.6f + 0.9f * R());
            }
            for (int i = 0; i < 8; i++)
            {
                // (185, owner: "patches of floating blood ... at the door": some lay across the opening to the back hall, x -9..-6)
                float x = -12f + 15f * R(), y = 0.4f + 1.2f * R(), w = 0.5f + 0.9f * R(), h = 0.6f + 0.9f * R();
                if (x + w * 0.5f > -9.06f && x - w * 0.5f < -5.94f) x = x < -7.5f ? -9.1f - w * 0.5f : -5.9f + w * 0.5f;
                Panel(mb, oldBloodWall, V(x, y, 19.995f), Vector3.right, w, h);
            }
            K.Put("Old blood", mb, V(-5, 0.5f, 10), g, MapKit.Col.None, 0.2f, shadows: false, baked: false);
            // (174: with the rest's flat light the dirt on the back hall's wall stood out of the dark as a pale smudge)
            var bw = new MB(K);
            for (int i = 0; i < 6; i++) Panel(bw, grime, V(-14f + 28f * R(), 0.3f + 1.4f * R(), 27.745f), Vector3.right, 1f + 1.6f * R(), 0.8f + 1f * R());
            K.Put("Back wall dirt", bw, V(0, 1f, 27.7f), g, MapKit.Col.None, 0.2f, shadows: false, baked: false, ambient: new Color(0.008f, 0.0065f, 0.0055f));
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
            Scatter(-60, -26, -12, 60, 40);
            Scatter(26, 60, -12, 60, 40);
            Scatter(-26, 26, 34, 60, 26);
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
            Wall(V(-25, -1, -17), V(-24, 8, 32));
            Wall(V(24, -1, -17), V(25, 8, 32));
            Wall(V(-25, -1, -18), V(25, 8, -17));
            Wall(V(-25, -1, 32), V(25, 8, 33));
        }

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
        // A fluorescent fitting: housing on two chains, two tubes. `state` 0 lit, 1 flickering ("Flicker N": its tubes "Tube on" and its light are
        // switched by the game side), 2 dead (grey tubes, no light).
        static int flickers;
        // (173) the baked light as drawn, walls and CARLs alike (MapBake.Convert): nearly as it falls, so pools of light and the dark between them stay
        static float LightCurve => MapKit.Env("BENCH_CURVE", 0.74f);
        static float LightScale => MapKit.Env("BENCH_SCALE", 1.0f);
        static void Fitting(Transform parent, Vector3 c, float ceil, bool alongX, int state, float intensity, float range, bool shadows)
        {
            Vector3 ax = alongX ? Vector3.right : Vector3.forward, sd = alongX ? Vector3.forward : Vector3.right;
            var go = new GameObject(state == 1 ? $"Flicker {flickers++}" : state == 2 ? "Dead fitting" : "Fitting");
            go.transform.SetParent(parent, false);
            go.transform.position = c;
            var mb = new MB(K);
            mb.BoxTurned(c + V(0, 0.05f, 0), alongX ? V(1.3f, 0.09f, 0.24f) : V(0.24f, 0.09f, 1.3f), 0f, housing);
            foreach (var e in new[] { -0.5f, 0.5f }) mb.Tube(chain, new[] { c + ax * e + V(0, 0.09f, 0), V(c.x, ceil, c.z) + ax * e }, 0.005f, 4);
            foreach (var e in new[] { -0.06f, 0.06f }) mb.Tube(tubeDead, new[] { c - ax * 0.6f + sd * e, c + ax * 0.6f + sd * e }, 0.0135f, 8);
            K.Put("Housing", mb, c, go.transform, MapKit.Col.Mesh, 0.3f, shadows: false);
            if (state == 2) return;
            var on = new MB(K);
            on.Halo(K.Air("fluor", Fluor * 0.12f), c - V(0, 0.05f, 0), 1.05f);      // (173)
            foreach (var e in new[] { -0.06f, 0.06f }) on.Tube(tube, new[] { c - ax * 0.6f + sd * e, c + ax * 0.6f + sd * e }, 0.0145f, 8);
            K.Put("Tube on", on, c, go.transform, MapKit.Col.None, 0.3f, shadows: false, baked: false);
            // (173) downwards from under its housing: the ceiling gets what comes back off the floor
            var l = K.Lamp("Light", LightType.Spot, c + V(0, -0.06f, 0), Quaternion.LookRotation(Vector3.down, Vector3.forward), Fluor, intensity, range, 156f, shadows, parent: go.transform, bounce: state == 1 ? 0.15f : 1.3f);
            Pixel(l);
        }

        static void Lights()
        {
            var l = new GameObject("Lights").transform; l.SetParent(K.Root, false);
            // the kill floor: two rows of three; the middle one of the north row flickers, the west one of the south row is dead
            foreach (var (x, z, st, sh) in new[] { (-10.5f, 4.0f, 2, false), (-4.8f, 4.0f, 2, false), (0.6f, 4.0f, 0, true), (-10.5f, 13.0f, 1, true), (-4.8f, 13.0f, 2, false), (0.6f, 13.0f, 2, false) })
                Fitting(l, V(x, 4.1f, z), HH, true, st, st == 1 ? 1.9f : 2.3f, st == 1 ? 10f : 10.5f, sh);
            // the back hall: two, one of them flickering badly
            Fitting(l, V(-8f, BH - 0.45f, 24f), BH, true, 2, 0.6f, 8f, false);
            Fitting(l, V(4f, BH - 0.45f, 24f), BH, true, 1, 1.4f, 9f, true);
            Fitting(l, V(11.5f, BH - 0.45f, 24f), BH, true, 2, 0.6f, 8f, false);
            // the cold room: cold white, sealed fittings
            Pixel(K.Lamp("Cold light", LightType.Spot, V(8.4f, CH - 0.2f, 6.4f), Quaternion.LookRotation(Vector3.down, Vector3.forward), Cold, 1.5f, 8f, 156f, true, parent: l, bounce: 1.3f));
            // the office: a bare warm bulb
            Pixel(K.Lamp("Office bulb", LightType.Point, V(11.4f, 2.15f, 17.2f), Quaternion.identity, new Color(1f, 0.70f, 0.38f), 0.95f, 6f, 60f, true, parent: l, bounce: 1.1f));
            K.Lamp("Desk lamp", LightType.Spot, V(4.72f, 1.16f, 18.34f), Quaternion.LookRotation(V(0.12f, -1f, -0.25f)), new Color(1f, 0.72f, 0.42f), 2.4f, 3.5f, 125f, false, realtime: false, parent: l);
            K.Lamp("Desk glow", LightType.Point, V(5.3f, 1.35f, 18.0f), Quaternion.identity, new Color(1f, 0.70f, 0.40f), 0.85f, 6f, 60f, false, realtime: false, parent: l);
            // outside: sodium over the dock (shadows), a lamp over the door
            Pixel(K.Lamp("Dock lamp", LightType.Spot, V(-9f, 4.3f, -0.6f), Quaternion.LookRotation(V(0, -1, -0.55f)), Sodium, 2.0f, 13f, 110f, true, parent: l, bounce: 1.1f));
            // only baked: light through the roller door onto the dock, a far yard light, the sky
            K.Lamp("Exit glow", LightType.Point, V(-0.5f, 2.5f, 27.5f), Quaternion.identity, new Color(1f, 0.08f, 0.05f), 1.1f, 5f, 60f, false, realtime: false, parent: l);
            Pixel(K.Lamp("Emergency light", LightType.Point, V(-13.8f, 3.6f, 19.2f), Quaternion.identity, new Color(1f, 0.12f, 0.06f), 1.0f, 8f, 60f, false, parent: l, bounce: 1.2f));
            { // (173) their light in the air
                var ah = new MB(K); ah.Halo(K.Air("dock", Sodium * 0.28f), V(-9f, 4.25f, -0.75f), 1.2f); ah.Halo(K.Air("emerg", new Color(1f, 0.12f, 0.06f) * 0.26f), V(-13.9f, 3.6f, 19.3f), 1.1f); ah.Halo(K.Air("office", new Color(1f, 0.70f, 0.38f) * 0.16f), V(11.4f, 2.15f, 17.2f), 0.6f); ah.Halo(K.Air("cold", Cold * 0.10f), V(12.5f, CH - 0.2f, 6.4f), 1.0f);
                K.Put("Lamp haze", ah, V(0, 3f, 10f), l, MapKit.Col.None, 0.3f, false, false);
            }
            K.Lamp("Far yard light", LightType.Spot, V(18f, 6f, -10f), Quaternion.LookRotation(V(-0.5f, -1, 0.3f)), Sodium, 1.5f, 18f, 100f, false, realtime: false, parent: l);
            K.Lamp("Sky", LightType.Directional, V(0, 30, 0), Quaternion.LookRotation(-new Vector3(-0.3f, 0.8f, 0.5f)), new Color(0.38f, 0.50f, 0.85f), 0.20f, 0f, 0f, false, realtime: false, parent: l);
            // reflection probes
            Probe(l, "Probe kill floor", V(-5.4f, 2.5f, 10f), V(18.8f, 5f, 19.6f), 256, 2);
            Probe(l, "Probe cold room", V(9.5f, 1.8f, 6.6f), V(10.5f, 3.5f, 12.7f), 128, 2);
            Probe(l, "Probe office", V(9.5f, 1.5f, 16.6f), V(10.5f, 2.9f, 6.7f), 128, 2);
            Probe(l, "Probe back hall", V(0, 1.7f, 24f), V(29.5f, 3.3f, 7.5f), 128, 2);
            Probe(l, "Probe outside", V(0, 8, 10), V(420, 90, 420), 128, 0);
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
            mr.enabled = false;
        }

        // (also what the game side sets for this map: keep them the same)
        static void Atmosphere(Material sky)
        {
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.02f, 0.02f, 0.024f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.03f;
            RenderSettings.fogColor = new Color(0.018f, 0.018f, 0.02f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            var sun = K.Root.Find("Lights/Sky");
            if (sun != null) RenderSettings.sun = sun.GetComponent<Light>();
        }
    }
}
