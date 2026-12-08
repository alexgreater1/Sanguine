using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace CarlFlow;

[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "carlflow.bloodfluid";
    public const string Name = "Sanguine";
    public const string Version = "0.6.3";

    internal static ManualLogSource L;
    internal static string Folder;

    public override void Load()
    {
        L = Log;
        Folder = System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        Settings.Bind(Config);
        if (!Settings.Enabled.Value)
        {
            L.LogInfo("Sanguine disabled in config; game blood unchanged.");
            return;
        }
        var harmony = new Harmony(Guid);
        try
        {
            harmony.PatchAll(typeof(Patches));
            Droplets.Install(harmony);          // optional: flying splash droplets; failure only turns those off
            GameHooks.Install(harmony);         // optional: wall hits the game handles itself
            SanguineMenu.Install(harmony);      // optional: Sanguine's settings in the game's Settings > Gore
            L.LogInfo($"Sanguine {Version} loaded from {Folder}");
        }
        catch (System.Exception e)
        {
            // Most likely a game update renamed the blood code. Leave the game exactly as it was.
            try { harmony.UnpatchSelf(); } catch { }
            L.LogError($"Sanguine could not hook this version of the game and is turned off; game blood unchanged. {e}");
        }
    }
}

internal static class Settings
{
    public static ConfigEntry<bool> Enabled, HideGamePools, DebugLog, Splashes, FlyingDroplets, CavityPooling, WallBlood, FollowColorMod, CeilingBlood, AllBloodFluid,
        FluidDroplets, VomitBlood;
    public static ConfigEntry<string> BloodColor, Footprints, MopKey, MopWringKey, LuminolKey, CaptureKey;
    public static ConfigEntry<int> AtlasSize, TileRes, BakeRaysPerFrame, MaxStepsPerFrame, StainPatches, SettledPatches;
    public static ConfigEntry<float> TileSize, StepRate, Gravity, Thickness, FlowDamping, SpreadDepth, YieldDepth, FrontDepth, MobilityPower,
        ClotSeconds, Evaporation, DryRate, StainPerWetting, OxidiseSeconds, VolumeScale, SplatRadius, SplatRadiusPerSqrtMl,
        DepthExaggeration, SpawnEdgeDepth, Brightness, Shine, Variation, Relief, SplatterVariation, Reflections,
        PoolThickness, PoolRoundness, DragPush, Ripples, EdgeDetail, SmearCarry, LungFroth, CavitySize, WallStick, ClotSkin, PoolTendrils,
        DryingSpeed, SpatterAmount, DropletSize, MouthBlood, BloodOxygen, LuminolGlow, SerumSeparation, FallSplatter, SmearStains,
        RoomLight, RoomLightLevel;

    // Project C.A.R.L. renders in gamma colour space, where shader colours are on-screen colours
    // as they are; only a linear-space game needs the sRGB -> linear conversion. Set at start-up.
    public static bool LinearColorSpace;

    private static ConfigFile file;
    private static System.DateTime lastWrite;
    private static float checkTimer;

    // ---- DryingSpeed: one multiplier on how fast blood clots, skins over, darkens and dries ----
    private const float Forever = 1e7f;                 // seconds: "never" for the sim
    private static float Drying => System.Math.Max(0f, DryingSpeed.Value);
    public static float ClotTime() => Drying < 0.001f ? Forever : System.Math.Max(1f, ClotSeconds.Value) / Drying;
    public static float OxidiseTime() => Drying < 0.001f ? Forever : System.Math.Max(1f, OxidiseSeconds.Value) / Drying;
    public static float DryRateNow() => DryRate.Value * Drying;
    public static float EvaporationNow() => Evaporation.Value * Drying;

    // ---- Thickness: 4 is real blood. Thicker blood does not only flow slower (which alone barely
    // shows: a pool's final shape is set by how well its edge holds, not by speed), it holds
    // together: towards 25 pools stay small, tall and blobby, drops stay where they land as round
    // beads, and walls hold on to it, like jelly. Thinner than 4 it runs out flat like water. ----
    public static float ThickNow => System.Math.Clamp(Thickness.Value, 0.25f, 25f);
    /// 0 at real blood (4) and below, 1 at the jelly end (25); log scale like the menu's slider
    public static float Jelly => System.Math.Clamp((float)(System.Math.Log(ThickNow / 4f) / System.Math.Log(25.0 / 4.0)), 0f, 1f);
    /// 0 at real blood and above, 1 at the water end (0.25)
    public static float Watery => System.Math.Clamp((float)(System.Math.Log(4f / ThickNow) / System.Math.Log(16.0)), 0f, 1f);
    /// how deep a pool's edge must be before it spreads (on SpreadDepth)
    public static float HoldScale() => (1f + 2.5f * Jelly) * (1f - 0.7f * Watery);
    /// how steep the surface must be before blood moves at all (on YieldDepth)
    public static float YieldScale() => 1f + 20f * Jelly;
    /// how deep blood must gather on a wall before it runs (on WallStick)
    public static float StickScale() => (1f + 3f * Jelly) * (1f - 0.5f * Watery);
    /// how far a landing drop spreads
    public static float SplatSpreadScale() => (1f - 0.4f * Jelly) * (1f + 0.3f * Watery);
    /// how tall pools are drawn: thicker blood and a higher Pool height (SpreadDepth) stand taller
    public static float LookThickScale()
    {
        float pool = System.Math.Clamp(0.45f + 0.55f * System.Math.Max(0f, SpreadDepth.Value) / 0.0012f, 0.45f, 2.3f);
        return (1f + 0.8f * Jelly) * (1f - 0.5f * Watery) * pool;
    }

    // ---- changes made in the in-game menu: kept in memory while a slider is dragged, written
    // to the .cfg half a second after the last change (writing it every frame would be wasteful) ----
    private static bool dirty;
    private static float dirtyAt;

    public static void MarkDirty()
    {
        dirty = true;
        dirtyAt = UnityEngine.Time.unscaledTime;
    }

    public static void SaveIfDirty()
    {
        if (!dirty || file == null || UnityEngine.Time.unscaledTime - dirtyAt < 0.5f) return;
        dirty = false;
        try
        {
            file.Save();
            lastWrite = System.IO.File.GetLastWriteTimeUtc(file.ConfigFilePath);   // our own write: no reload
        }
        catch (System.Exception e) { Plugin.L.LogWarning($"Sanguine: could not save settings: {e.Message}"); }
    }

    // Every setting back to its default, except [Quality] (memory and detail, which need a restart).
    public static void ResetAll()
    {
        if (file == null) return;
        foreach (var kv in file)
        {
            var e = kv.Value;
            if (e == null || e.Definition.Section == "Quality") continue;
            if (!Equals(e.BoxedValue, e.DefaultValue)) e.BoxedValue = e.DefaultValue;
        }
        MarkDirty();
        Plugin.L.LogInfo("Sanguine: settings reset to defaults from the in-game menu.");
    }

    // Re-read the .cfg while the game runs, so look settings can be tuned live.
    public static void ReloadIfChanged(float dt)
    {
        SaveIfDirty();
        if (file == null || (checkTimer += dt) < 1f) return;
        checkTimer = 0;
        if (dirty) return;                               // menu changes not saved yet: they win
        try
        {
            var t = System.IO.File.GetLastWriteTimeUtc(file.ConfigFilePath);
            if (t == lastWrite) return;
            lastWrite = t;
            file.Reload();
            Plugin.L.LogInfo("Sanguine: settings reloaded. " + LookSummary());
        }
        catch (System.IO.IOException) { lastWrite = default; /* file busy while being saved: try again next second */ }
        catch (System.Exception e) { Plugin.L.LogWarning($"Sanguine: could not reload settings: {e.Message}"); }
    }

    public static string LookSummary() =>
        $"Look: BloodColor={BloodColor.Value}, Brightness={Brightness.Value}, Shine={Shine.Value}, Variation={Variation.Value}";

    // "#RRGGBB" (sRGB, as colour pickers show it) -> the shader's colour space
    public static UnityEngine.Vector4 BloodColorForShader()
    {
        string s = (BloodColor.Value ?? "").Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out int v))
            v = 0x570C12;
        float Conv(int c)
        {
            float f = c / 255f;
            if (!LinearColorSpace) return f;
            return f <= 0.04045f ? f / 12.92f : (float)System.Math.Pow((f + 0.055f) / 1.055f, 2.4);
        }
        return new UnityEngine.Vector4(Conv((v >> 16) & 255), Conv((v >> 8) & 255), Conv(v & 255), 1);
    }

    public static void Bind(ConfigFile c)
    {
        // Saved by SaveIfDirty instead (the in-game menu changes values every frame while a
        // slider is dragged), and once at the end of Bind so new settings appear in the file.
        c.SaveOnConfigSet = false;
        Enabled = c.Bind("General", "Enabled", true, "Turn the fluid blood on or off.");
        HideGamePools = c.Bind("General", "HideGamePools", true, "Hide the game's own flat blood pools (the fluid replaces them).");
        AllBloodFluid = c.Bind("General", "AllBloodFluid", true, "All blood on floors, walls and ceilings is fluid: the stains, mist, smears and footprints the game paints itself are hidden, and the blood behind them goes into the fluid instead (other characters' footprints become Sanguine's prints). Off = the game's own stains show beside the fluid, as in earlier versions. Needs WallBlood and CeilingBlood on (otherwise walls and ceilings would be left with no blood). Also in the game's Settings > Gore. Changes apply while the game is running.");
        DebugLog = c.Bind("General", "DebugLog", false, "Log tile, deposit and timing information every few seconds.");

        AtlasSize = c.Bind("Quality", "AtlasSize", 2048, "Size of the simulation atlas in pixels (1024, 2048 or 4096). Max tiles = (AtlasSize/TileRes)^2: how many 1 m patches of live (flowing) blood there can be at once. 2048 uses about 280 MB of video memory, 4096 about 1.1 GB and more GPU time. Also in the game's Settings > Gore. Applies after restarting the game.");
        SettledPatches = c.Bind("Quality", "SettledPatches", 256, "How many patches (TileSize square) of blood that has stopped moving are kept at full detail, still wet if they were, once the live fluid needs their place; they come back to life when blood lands on them or you come near (0 = off, 256 or 1024; ~115 or 460 MB of video memory). Older ones become dried stains (StainPatches). Also in the game's Settings > Gore. Applies from the next level load.");
        StainPatches = c.Bind("Quality", "StainPatches", 1024, "How many more patches (TileSize square) of old blood are kept on show as dried stains once the live fluid needs their place (256, 1024 or 4096; ~16, 64 or 256 MB of video memory). Also in the game's Settings > Gore. Applies from the next level load.");
        TileRes = c.Bind("Quality", "TileRes", 128, "Cells across one tile (64, 128 or 256). Cell size = TileSize / TileRes.");
        TileSize = c.Bind("Quality", "TileSize", 1.0f, "Width of one simulated floor tile in metres.");
        BakeRaysPerFrame = c.Bind("Quality", "BakeRaysPerFrame", 4096, "Raycasts per frame used to scan the floor shape under new tiles.");
        StepRate = c.Bind("Quality", "StepRate", 180f, "Simulation steps per second.");
        MaxStepsPerFrame = c.Bind("Quality", "MaxStepsPerFrame", 6, "Cap on simulation steps in a single frame.");

        Gravity = c.Bind("Fluid", "Gravity", 9.81f, "m/s^2.");
        Thickness = c.Bind("Fluid", "Thickness", 4.0f, "How viscous (thick) blood is: flow is this many times slower than runny blood (1 = runny like early versions), thin films stick longer, and runs down slopes creep. Above 4 (real blood) it also holds together: pools stay smaller and taller, drops land as round beads and walls hold on to it, until at 25 it sits in blobs like jelly; below 4 it runs out flat like water (0.25). Changes apply while the game is running.");
        DryingSpeed = c.Bind("Fluid", "DryingSpeed", 1.0f, "How fast blood clots, skins over, darkens and dries: a multiplier on ClotSeconds, OxidiseSeconds, DryRate and Evaporation (0 = stays fresh and wet forever, 2 = twice as fast). Changes apply while the game is running.");
        SpreadDepth = c.Bind("Fluid", "SpreadDepth", 0.0012f, "How deep (m) blood must be at a pool's edge before it creeps onto dry floor, like surface tension holding a real pool together. Higher = smaller, thicker pools; 0 = spreads into a thin film. Slopes overcome it, so runs still flow. Changes apply while the game is running.");
        FlowDamping = c.Bind("Advanced", "FlowDamping", 120f, "How quickly flow loses momentum (1/s). High keeps the flow calm (no water-like waves). Flow speed is set by Thickness, not this.");
        DragPush = c.Bind("Interaction", "DragPush", 1.0f, "How strongly bodies, props and the player push blood when they move through it, leaving smears (0 = off, 1 = blood moves with them, higher = exaggerated). Changes apply while the game is running.");
        Splashes = c.Bind("Interaction", "Splashes", true, "Things hitting a pool hard throw droplets out of it. Changes apply while the game is running.");
        FlyingDroplets = c.Bind("Interaction", "FlyingDroplets", true, "Splashes and big drops landing throw real airborne droplets (the game's own), which fly and land. Off = they are placed straight on the floor.");
        // (Renamed from Interaction/CavityPooling, which older versions saved as true: that old
        // entry is now ignored, so the unfinished feature is off for everyone who updates.)
        CavityPooling = c.Bind("Interaction", "WoundPools", true, "Wounds facing up fill with blood from their own bleeding, level inside the wound and up to its rim; it spills over the rim when full and pours out when the body is turned. Changes apply while the game is running.");
        Footprints = c.Bind("Interaction", "Footprints", "Auto", "Bloody footprints after the player steps in blood, fading over a dozen or so steps. Auto = cat paw prints when CARL Silly Cat is installed, shoe prints otherwise. Paws / Shoes = always that. Off = none. Changes apply while the game is running.");
        MopKey = c.Bind("Mop", "MopKey", "Z", "Key that takes out the mop and puts it away (a letter A-Z, ` (backtick), Mouse4, Mouse5, or Off). Its head rests on the floor where you look; hold the left mouse button to scrub (your weapon is put out of sight and doesn't fire while the mop is out). It soaks up pools and scrubs dried blood; once soaked it smears blood around instead, drips when lifted (look up) and flings drops when swung hard. Changes apply while the game is running.");
        MopWringKey = c.Bind("Mop", "MopWringKey", "`", "Key that wrings the mop out: everything it soaked up pours out under it. Changes apply while the game is running.");
        LuminolKey = c.Bind("Mop", "LuminolKey", "J", "Hold this key to spray luminol where you look (a letter A-Z, ` (backtick), Mouse4, Mouse5, or Off). Where blood has ever been, the sprayed patch glows blue for about 30 seconds, even after the mop has cleaned it up. Changes apply while the game is running.");
        CaptureKey = c.Bind("Debug", "CaptureKey", "F9", "Press to save a capture for tuning the blood's look: a picture of the view, the fluid's numbers under the crosshair, the last status line and a copy of this config, into BepInEx/Sanguine captures (a key name such as F9, a letter, Mouse4, Mouse5, or Off).");
        LuminolGlow = c.Bind("Mop", "LuminolGlow", 1.0f, "How brightly luminol glows (0 = no glow, 3 = very bright). Changes apply while the game is running.");
        CavitySize = c.Bind("Interaction", "CavitySize", 1.0f, "How much blood a wound can hold before it spills over (multiplier). Changes apply while the game is running.");
        SmearCarry = c.Bind("Interaction", "SmearCarry", 1.0f, "How much blood things pick up from pools and smear along behind them in streaks (0 = none). Changes apply while the game is running.");
        SmearStains = c.Bind("Interaction", "SmearStains", 1.0f, "With AllBloodFluid on, the game's own smear marks are hidden with its other stains; this lays them again in the fluid as dried, streaky drag marks (dark, uneven lines along the drag) under the wet smear. 0 = off, 2 = darker and wider. Changes apply while the game is running.");
        FallSplatter = c.Bind("Interaction", "FallSplatter", 1.0f, "Bodies that hit the ground (or a wall) hard burst blood: a smeared pool, streaks flung across the floor and drops thrown out, more the harder they land (a little from about a 5 m fall, a lot from about 45 m: the game's metres look short). 0 = off, 3 = very messy. The player's own body is left out. Changes apply while the game is running.");
        MouthBlood = c.Bind("Interaction", "MouthBlood", 1.0f, "Wounded bodies bring blood up out of the mouth: lung and airway wounds make them cough it up, a wounded stomach or upper gut makes them vomit it; unconscious and freshly dead bodies let it run out of the mouth (0 = off, 1 = normal, up to 3 = much more). Changes apply while the game is running.");
        VomitBlood = c.Bind("Interaction", "VomitBlood", true, "Stomach and upper gut wounds make bodies vomit blood (needs MouthBlood above 0). Off = coughing from lung and airway wounds only. Changes apply while the game is running.");
        WallBlood = c.Bind("Walls", "WallBlood", true, "Blood that hits walls stays on them as fluid: small specks cling where they land, bigger splashes run down in streaks that thin out and stop, and blood that reaches the floor or a ledge drips down onto it. Changes apply while the game is running.");
        CeilingBlood = c.Bind("Walls", "CeilingBlood", true, "Blood thrown up onto ceilings and the undersides of things sticks there, gathers into hanging drops and drips down onto the floor. Changes apply while the game is running.");
        WallStick = c.Bind("Walls", "WallStick", 0.0008f, "How deep (m) blood on a wall must gather before it runs down; thinner films and small drops cling. Lower = more and longer runs, higher = blood mostly stays where it lands. Changes apply while the game is running.");
        PoolTendrils = c.Bind("Fluid", "PoolTendrils", 1.0f, "Pools reach out in tendrils in different directions as they spread (along faint channels in the floor), and big gushes throw short fingers out from where they land, instead of pools growing as circles (0 = round pools, 1 = full). Changes apply while the game is running.");
        Relief = c.Bind("Fluid", "Relief", 0.0006f, "Tiny unevenness of floors (m) that blood gathers and runs along, so pools get natural uneven shapes instead of circles. 0 = perfectly flat. Applies to newly wetted floor.");
        YieldDepth = c.Bind("Fluid", "YieldDepth", 0.00004f, "Surface height difference between cells (m) needed before blood moves at all. Higher = pools stop spreading sooner.");
        FrontDepth = c.Bind("Fluid", "FrontDepth", 0.0015f, "Depth (m) at which blood flows freely. Thinner films barely move.");
        MobilityPower = c.Bind("Fluid", "MobilityPower", 1.5f, "How sharply thin films stop moving.");
        ClotSeconds = c.Bind("Fluid", "ClotSeconds", 240f, "Seconds for blood to clot and stop flowing.");
        Evaporation = c.Bind("Fluid", "Evaporation", 2e-7f, "Depth lost to evaporation (m/s).");
        DryRate = c.Bind("Fluid", "DryRate", 1e-5f, "Extra drying (m/s) once clotted.");
        StainPerWetting = c.Bind("Fluid", "StainPerWetting", 0.00004f, "Residue (m) left anywhere blood has flowed.");
        OxidiseSeconds = c.Bind("Fluid", "OxidiseSeconds", 180f, "Seconds for fresh scarlet to darken to garnet.");

        VolumeScale = c.Bind("Feed", "VolumeScale", 0.7f, "Multiplier on the millilitres the game deposits. Lower = smaller pools.");
        SplatRadius = c.Bind("Feed", "SplatRadius", 0.003f, "Base radius (m) of a landing drop. Smaller = finer specks.");
        SplatRadiusPerSqrtMl = c.Bind("Feed", "SplatRadiusPerSqrtMl", 0.007f, "Extra landing radius per sqrt(ml).");
        SplatterVariation = c.Bind("Feed", "SplatterVariation", 1.0f, "How varied drops are: random sizes, and small satellite droplets thrown around each drop (0 = every drop exactly as the game reports it, 2 = very varied).");
        SpatterAmount = c.Bind("Feed", "SpatterAmount", 1.5f, "While all blood is fluid: how much the game's own drop splats, mist and body prints leave on floors (1 = as big as the game draws them; higher = bigger, splashier and more spread out, like the game's exaggerated splatter; 0 = none).");
        SpawnEdgeDepth = c.Bind("Feed", "SpawnEdgeDepth", 0.0002f, "Depth (m) at a tile edge that makes the neighbouring tile appear.");

        DepthExaggeration = c.Bind("Look", "DepthExaggeration", 1.0f, "Multiplier on PoolThickness. Changes apply while the game is running.");
        PoolThickness = c.Bind("Look", "PoolThickness", 0.005f, "How thick a pool looks (m) once it has filled out, with a rounded rim where it meets the floor. Real pools are about 3 mm; a little more reads better from standing height. 0 = flat. Changes apply while the game is running.");
        PoolRoundness = c.Bind("Look", "PoolRoundness", 0.0003f, "How quickly a pool's edge rises to full thickness (m of simulated depth). Lower = steeper, rounder bead-like rims; higher = gentler slopes. Changes apply while the game is running.");
        // Default: the colour picked as "exactly right" in game (on-screen ~100,7,13), a touch richer.
        // The surface shader keeps the colour mostly fixed, so this is close to the on-screen colour.
        BloodColor = c.Bind("Look", "BloodColor", "#570C12", "Colour of fresh blood as #RRGGBB (like a colour picker shows it), close to how it looks on screen. Thin films, deep spots and drying blood are shaded from it. Changes apply while the game is running.");
        ClotSkin = c.Bind("Look", "ClotSkin", 1.0f, "Pools that have sat for a minute or two form a dull, wrinkled skin; anything moving through tears it, showing the wetter blood underneath, and it slowly skins over again (0 = off, 2 = strong). How soon it forms follows ClotSeconds. Changes apply while the game is running.");
        SerumSeparation = c.Bind("Look", "SerumSeparation", 1.0f, "Old pools shrink as the clot pulls together and push out a ring of clear, straw-yellow serum round their edge, like real blood left standing (0 = off, 2 = strong). It starts once a pool has clotted (ClotSeconds) and is fully formed at about 2.5 times that. Changes apply while the game is running.");
        Reflections = c.Bind("Look", "Reflections", 1.0f, "Mirror reflections of bodies, walls and props in wet blood, found on screen (0 = off: only the room's general reflection; saves a little performance). Needs the camera's depth texture, which Sanguine turns on. Changes apply while the game is running.");
        FollowColorMod = c.Bind("Look", "FollowColorMod", true, "When CARL Blood Colors is installed, the fluid takes the blood colour picked there (presets, Rainbow, custom colours), live. Its Original preset keeps BloodColor. Changes apply while the game is running.");
        BloodOxygen = c.Bind("Look", "BloodOxygen", 1.0f, "Arterial blood (spurting from arteries, full of oxygen) is drawn a brighter scarlet, venous blood darker, in the air and in the pools it makes (0 = all the same colour, 2 = a strong difference). Fast arterial bleeding is drawn as a continuous stream. Changes apply while the game is running.");
        LungFroth = c.Bind("Look", "LungFroth", 1.0f, "Frothy, pink oxygenated blood from lung and airway wounds (0 = off, 2 = very foamy). Changes apply while the game is running.");
        Ripples = c.Bind("Look", "Ripples", 1.0f, "Soft ripples across pools when drops land or things move through them (0 = still surface, 2 = strong). Changes apply while the game is running.");
        EdgeDetail = c.Bind("Look", "EdgeDetail", 1.0f, "How splashy and scalloped pool edges are (0 = smooth outlines). Changes apply while the game is running.");
        Brightness = c.Bind("Look", "Brightness", 1.0f, "Multiplier on the blood colour. Lower = darker. Changes apply while the game is running.");
        RoomLight = c.Bind("Look", "RoomLight", 1.0f, "How much the room's lighting reaches the blood: dark corners and shadows darken it, bright spots brighten it, as the floor or wall under it is lit (0 = the old even look, bright everywhere). Changes apply while the game is running.");
        RoomLightLevel = c.Bind("Look", "RoomLightLevel", 0.4f, "How bright the floor under blood must be drawn (0.05-1, on-screen brightness) for the blood to show its full colour: lower = blood brighter overall in the dark, higher = darker. Changes apply while the game is running.");
        Shine = c.Bind("Look", "Shine", 0.6f, "How much wet blood shimmers: reflections of the room and small glints (0 = matte, 1 = very glossy). Changes apply while the game is running.");
        FluidDroplets = c.Bind("Look", "FluidDroplets", true, "While all blood is fluid: blood flying through the air is drawn as Sanguine's fluid too (glossy beads of the same blood as the pools, stretched along their motion) instead of the game's own droplet particles. Where they fly and land is still the game's. Changes apply while the game is running.");
        DropletSize = c.Bind("Look", "DropletSize", 2.0f, "How big flying droplets are drawn, as a multiple of their real size (2 = twice as wide, which matches the splats they leave on the floor better). Only changes the look, not how much blood they carry. Changes apply while the game is running.");
        Variation = c.Bind("Look", "Variation", 1.0f, "Natural variation across a pool: brighter thin films, darker deep spots, mottling, clots and ripples (0 = one flat colour). Changes apply while the game is running.");

        file = c;
        try { c.Save(); }                                // adds settings new in this version to the file
        catch (System.Exception e) { Plugin.L.LogWarning($"Sanguine: could not write {c.ConfigFilePath}: {e.Message}"); }
        lastWrite = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.GetLastWriteTimeUtc(c.ConfigFilePath) : default;
    }
}
