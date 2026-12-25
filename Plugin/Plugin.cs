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
    public const string Version = "1.0.0";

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
        Fast.Start();                           // (182) the calls into the game made direct
        Early.Start();                          // .. and our own code made ready beforehand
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
    public static ConfigEntry<bool> DirectCalls, MapGasStation, MapSlaughterhouse, MapFactory, MapConstruction, MapSubway, MapMorgue, MapSnow, SnowHazards, SnowTracks, DeepSnow, SlaughterMachines, FactoryMachines, SiteHazards, SubwayHazards, HospitalHazards, HazardsHurtYou, GlassBreaksFast, MapLightProbes, MapHazards, UpsideDownKills, Enabled, HideGamePools, DebugLog, Splashes, FlyingDroplets, CavityPooling, SkipUnseen, SleepStillBlood, KeepFrameRate, WallBlood, FollowColorMod, CeilingBlood, AllBloodFluid,
        FluidDroplets, VomitBlood, ImpactSounds, HeadFlower, HeadsSplitInTwo, BladeGashes, SkinPeeling, HeadBulletHoles, BodyBulletHoles, CrushedSkin, CompoundFractures, WarmShaders;
    public static ConfigEntry<string> BloodColor, Footprints, MopKey, MopWringKey, LuminolKey, RinseKey, CaptureKey;
    public static ConfigEntry<int> AtlasSize, TileRes, BakeRaysPerFrame, MaxStepsPerFrame, StainPatches, SettledPatches, FleshChunksKept, OrgansKept;
    public static ConfigEntry<float> DriveMouse, SnowSounds, TileSize, StepRate, Gravity, Thickness, FlowDamping, SpreadDepth, YieldDepth, FrontDepth, MobilityPower,
        ClotSeconds, Evaporation, DryRate, StainPerWetting, OxidiseSeconds, VolumeScale, SplatRadius, SplatRadiusPerSqrtMl,
        DepthExaggeration, SpawnEdgeDepth, Brightness, Shine, Variation, Relief, SplatterVariation, Reflections,
        PoolThickness, PoolRoundness, DragPush, Ripples, EdgeDetail, SmearCarry, LungFroth, CavitySize, WallStick, ClotSkin, PoolTendrils,
        DryingSpeed, SpatterAmount, DropletSize, MouthBlood, BloodOxygen, LuminolGlow, SerumSeparation, FallSplatter, FallGore, BlastGore, ArteryStrength, SmearStains,
        RoomLight, RoomLightLevel, ThicknessColour, FleshChunks, FleshChunkThrow, RinseStrength, OrgansFallOut, Intestines, BlastSpray, Choking, HeadBreaking, TeethKnockedOut, JawBreaking, SinewStrands, ChokingSounds, JellyBrain, WeaponsStick, HeadCaving, LimbTearing, RippingGore, BodyCrushing, MachineCrushing, FleshTearing, ShotThrough, NeckToughness, SuckingChest, SpinePulledOut, BurnWounds, BurnSmoke,
        DryingRings, PoolClots, SpatterMarks, WallSpray, CastOff, BloodInFire, BloodSettling, BloodToHead, SoakIn;

    // ---- (183) which parts of Sanguine run (owner: "some people may only want the gore and no blood, or vice versa"): read when the game starts and at each level load, when all of it is
    // cleared anyway. Every setting of ours that belongs to one side is asked through Gore() / Blood()
    public static ConfigEntry<string> Mode;
    public static readonly string[] Modes = { "Blood and gore", "Blood only", "Gore only", "Maps only" };
    public static bool BloodOn = true, GoreOn = true;
    public static void TakeMode()
    {
        string m = (Mode.Value ?? "").Trim().ToLowerInvariant();
        bool blood = m != "gore only" && m != "maps only", gore = m != "blood only" && m != "maps only";
        if (blood == BloodOn && gore == GoreOn) return;
        BloodOn = blood; GoreOn = gore;
        Plugin.L.LogInfo($"Sanguine: {(blood && gore ? "blood and gore" : blood ? "blood only (the wounds are the game's own)" : gore ? "gore only (the blood is the game's own)" : "maps only (blood and wounds are the game's own)")}");
    }
    public static float Gore(ConfigEntry<float> e) => GoreOn ? e.Value : 0f;
    public static bool Gore(ConfigEntry<bool> e) => GoreOn && e.Value;
    public static float Blood(ConfigEntry<float> e) => BloodOn ? e.Value : 0f;
    public static bool Blood(ConfigEntry<bool> e) => BloodOn && e.Value;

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
            v = 0x500A0A;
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
        Mode = c.Bind("General", "Mode", "Blood and gore", new ConfigDescription("What Sanguine does: Blood and gore; Blood only (fluid blood, the game's own wounds); Gore only (Sanguine's wounds, the game's own blood); Maps only (just the Sanguine Maps and their machines, with the game's own blood and wounds; what only Sanguine's gore can do, like peeling skin, is left out). Changes apply when the next level loads.", new AcceptableValueList<string>(Modes)));
        TakeMode();
        HideGamePools = c.Bind("General", "HideGamePools", true, "Hide the game's own flat blood pools (the fluid replaces them).");
        AllBloodFluid = c.Bind("General", "AllBloodFluid", true, "All blood on floors, walls and ceilings is fluid: the stains, mist, smears and footprints the game paints itself are hidden, and the blood behind them goes into the fluid instead (other characters' footprints become Sanguine's prints). Off = the game's own stains show beside the fluid, as in earlier versions. Needs WallBlood and CeilingBlood on (otherwise walls and ceilings would be left with no blood). Also in the game's Settings > Gore. Changes apply while the game is running.");
        DebugLog = c.Bind("General", "DebugLog", false, "Log tile, deposit and timing information every few seconds.");

        AtlasSize = c.Bind("Quality", "AtlasSize", 2048, "Size of the simulation atlas in pixels (1024, 2048 or 4096). Max tiles = (AtlasSize/TileRes)^2: how many 1 m patches of live (flowing) blood there can be at once. 2048 uses about 280 MB of video memory, 4096 about 1.1 GB and more GPU time. Also in the game's Settings > Gore. Applies after restarting the game.");
        DirectCalls = c.Bind("Quality", "DirectCalls", true, "Sanguine's many calls into the game go straight there instead of the long way round: much less lag from gore and blood. Switches itself off if the game ends soon after a level starts twice in a row. Changes apply the next time the game starts.");
        WarmShaders = c.Bind("Quality", "WarmShaders", true, "Gets the gore's shaders (Sanguine's and the game's own) ready when a level starts, so the first head shot or torn wound doesn't freeze the game for a second or two. Changes apply while the game is running.");
        KeepFrameRate = c.Bind("Quality", "KeepFrameRate", true, "When the frame rate drops, reflections in pools and the shadows of torn flesh are tried off for a moment, and stay off for as long as that really helps. Changes apply while the game is running.");
        SleepStillBlood = c.Bind("Quality", "SleepStillBlood", true, "Blood that has come to rest is left out of the flow simulation until something happens to it (it still dries and darkens). Much faster with a lot of blood about. Changes apply while the game is running.");
        SkipUnseen = c.Bind("Quality", "SkipUnseenBlood", true, "Blood hidden behind walls isn't drawn, and the level isn't drawn a second time for its reflections, so looking towards it costs nothing. Turns itself off if the game closed while it was starting. Also in the game's Settings > Gore. Changes apply while the game is running.");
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
        Footprints = c.Bind("Interaction", "Footprints", "Auto", "Bloody footprints after the player steps in blood, fading over a dozen or so steps. Auto = cat paw prints when CARL Silly Cat is installed or CARL Player Models wears a model with a tail or paws, shoe prints otherwise; the prints in the snow of the ski town go by it as well. Paws / Shoes = always that. Off = none. Changes apply while the game is running.");
        MopKey = c.Bind("Mop", "MopKey", "Z", "Key that takes out the mop and puts it away (a letter A-Z, ` (backtick), Mouse4, Mouse5, or Off). Its head rests on the floor where you look; hold the left mouse button to scrub (your weapon is put out of sight and doesn't fire while the mop is out). It soaks up pools and scrubs dried blood; once soaked it smears blood around instead, drips when lifted (look up) and flings drops when swung hard. Changes apply while the game is running.");
        MopWringKey = c.Bind("Mop", "MopWringKey", "`", "Key that wrings the mop out: everything it soaked up pours out under it. Changes apply while the game is running.");
        LuminolKey = c.Bind("Mop", "LuminolKey", "J", "Hold this key to spray luminol where you look (a letter A-Z, ` (backtick), Mouse4, Mouse5, or Off). Where blood has ever been, the sprayed patch glows blue for about 30 seconds, even after the mop has cleaned it up. Changes apply while the game is running.");
        RinseKey = c.Bind("Mop", "RinseKey", "U", "Hold this key to spray water where you look (a letter A-Z, ` (backtick), Mouse4, Mouse5, or Off). Water takes up the blood it runs over, wet and dried, then dries without a mark (none of the blood settings change it); footprints and bits of flesh are washed away too. Luminol still finds the blood. Changes apply while the game is running.");
        RinseStrength = c.Bind("Mop", "RinseStrength", 1.0f, "How much water the rinse sprays (0.1..4). Changes apply while the game is running.");
        CaptureKey = c.Bind("Debug", "CaptureKey", "F9", "Press to save a capture for tuning the blood's look: a picture of the view, the fluid's numbers under the crosshair, the last status line and a copy of this config, into BepInEx/Sanguine captures (a key name such as F9, a letter, Mouse4, Mouse5, or Off).");
        LuminolGlow = c.Bind("Mop", "LuminolGlow", 1.0f, "How brightly luminol glows (0 = no glow, 3 = very bright). Changes apply while the game is running.");
        CavitySize = c.Bind("Interaction", "CavitySize", 1.0f, "How much blood a wound can hold before it spills over (multiplier). Changes apply while the game is running.");
        SmearCarry = c.Bind("Interaction", "SmearCarry", 1.0f, "How much blood things pick up from pools and smear along behind them in streaks (0 = none). Changes apply while the game is running.");
        SmearStains = c.Bind("Interaction", "SmearStains", 1.0f, "With AllBloodFluid on, the game's own smear marks are hidden with its other stains; this lays them again in the fluid as dried, streaky drag marks (dark, uneven lines along the drag) under the wet smear. 0 = off, 2 = darker and wider. Changes apply while the game is running.");
        ArteryStrength = c.Bind("Interaction", "ArteryStrength", 1.0f, "Big arteries bleed harder than small ones: spurts from the neck, chest and belly (carotid, aorta, subclavian, iliac) come out faster, in bigger drops and more of them; the thigh (femoral) a little more; the forearm, shin, hands and feet (radial, ulnar, popliteal) slower, in smaller drops and fewer. Only the blood you see: when he dies of it is the game's. 0 = every wound as the game has it, 2 = twice the difference. Changes apply while the game is running.");
        BloodInFire = c.Bind("Interaction", "BloodInFire", 1.0f, "Blood in or by a fire (the game's fires and burning bodies) boils: bubbles, steam and a sizzle; it boils away, cooks dark brown and chars black once dry. 0 = off, 2 = hotter. Changes apply while the game is running.");
        BloodSettling = c.Bind("Interaction", "BloodSettling", 1.0f, "Once a body's heart has stopped, its blood settles: over a few minutes the side it lies on goes purple-red (blotchy at first), pale where it presses on the floor; turned over, it moves to the new low side. 0 = off, 2 = stronger. Changes apply while the game is running.");
        BloodToHead = c.Bind("Interaction", "BloodToHead", 1.0f, "A body hanged or strangled by a rope round its neck: its face goes dusky purple-red and then blue above the rope, with pinpoint bleeds later; held upside down, the blood runs into its head. Ropes leave their marks where they held him (a furrow and bruises). 0 = off, 2 = twice as fast.");         UpsideDownKills = c.Bind("Interaction", "UpsideDownKills", true, "A body held or hung upside down for about four and a half minutes (with BloodToHead 1) dies of it.");
        CastOff = c.Bind("Interaction", "CastOff", 1.0f, "A melee weapon that hit flesh is bloody: swung hard, it flings a line of drops off its blade (cast-off), and it drips while held still. The blood on it runs out after a few swings. 0 = off, 2 = twice as much. Changes apply while the game is running.");
        FallSplatter = c.Bind("Interaction", "FallSplatter", 1.0f, "Bodies that hit the ground (or a wall) hard burst blood: a smeared pool, streaks flung across the floor and drops thrown out, more the harder they land (a little from about a 5 m fall, a lot from about 45 m: the game's metres look short). 0 = off, 3 = very messy. The player's own body is left out. Changes apply while the game is running.");
        FleshChunks = c.Bind("Interaction", "FleshChunks", 1.0f, "Big wounds (headshots, shotguns, explosions) and very hard falls throw out wet bits of flesh, and brain and bone out of heads. They stick to walls and ceilings, slide down leaving bloody trails and drop off, skid over floors and lie there. 0 = off, 3 = a lot. Changes apply while the game is running.");
        FleshChunkThrow = c.Bind("Interaction", "FleshChunkThrow", 1.0f, "How hard bits of flesh are thrown out: 1 = most drop within a metre of the wound, 0 = they just fall out, up to 4 = across the room. Changes apply while the game is running.");
        FleshChunksKept = c.Bind("Interaction", "FleshChunksKept", 120, "How many bits of flesh lie around at once (10..600); past that the oldest go. Changes apply while the game is running.");
        Intestines = c.Bind("Interaction", "Intestines", 1.0f, "Intestines of Sanguine's own instead of the game's: big openings in his belly let a tangled heap of them out, and they can be pulled out by hand as a long rope (0 = the game's own, 1 = normal, up to 3 = more of them, out of smaller wounds).");
        OrgansFallOut = c.Bind("Interaction", "OrgansFallOut", 1.0f, "Organs come out of gaping wounds: the brain out of a skull opened wide (one huge hole, or a smaller one after two hits or more), the liver, stomach, spleen, kidneys, lungs or heart out of a trunk torn open in front of them, and what lies at the cut when a body is cut right through. They squeeze out, drop, slide and bleed, and can be shot apart, kicked, mopped and rinsed. 0 = off, higher = smaller wounds let them out, 3 = much smaller. With CARL Strength installed, organs that fall out are these; the ones torn out by hand stay its own. Changes apply while the game is running.");
        OrgansKept = c.Bind("Interaction", "OrgansKept", 24, "How many organs lie around at once (2..120); past that the oldest go. Changes apply while the game is running.");
        MouthBlood = c.Bind("Interaction", "MouthBlood", 1.0f, "Wounded bodies bring blood up out of the mouth: lung and airway wounds make them cough it up, a wounded stomach or upper gut makes them vomit it; unconscious and freshly dead bodies let it run out of the mouth (0 = off, 1 = normal, up to 3 = much more). Changes apply while the game is running.");
        Choking = c.Bind("Interaction", "Choking", 1.0f, "Choking on blood: someone with a wounded lung or windpipe who still breathes gets it in the throat; it bubbles at the lips with each breath, they splutter it up, gurgle, and it runs down the cheek, most of all lying on their back (0 = off, 1 = normal, up to 3). Needs MouthBlood above 0. Changes apply while the game is running.");
        HeadBreaking = c.Bind("Interaction", "HeadBreaking", 1.0f, "Heads break open and burst when the weapon is strong enough: hard blows add up (a sledgehammer needs two or three) until it gives, bullets add up too, an axe's cuts take a side off in the end, and a shotgun close by or an explosion bursts it at once. It breaks open on the side that was hit, or splits and folds open in petals like a flower; going on with an open head breaks more of it off. 0 = off (only what the game does), 1 = normal, higher = weaker hits do it (up to 3). Changes apply while the game is running.");
        HeadCaving = c.Bind("Interaction", "HeadCaving", 1.0f, "Heads and faces cave in where they are hit, without breaking open: hard blows dent the skull in, more with every one, bullets a little, and now and then one that would have broken it crushes it in deep instead (0 = off, 1 = normal, up to 3 = deeper and more often). Changes apply while the game is running.");
        FallGore = c.Bind("Interaction", "FallGore", 1.0f, "Our own gore for hard landings (falls from about 4 m on, and being thrown against things) instead of the game's: the part that hits is what breaks. His head is dented, caved in, split, smashed open or splattered flat, his chest and belly are crushed and burst at the side, arms and legs go flat, tear open or come off; the harder he lands the worse. 0 = off (the game's own wounds), up to 3 = breaks more easily. Changes apply while the game is running.");
        BodyCrushing = c.Bind("Interaction", "BodyCrushing", 1.0f, "Blunt weapons crush more than heads: a chest caves in where it is struck, deeper with every blow, and an arm or a leg goes flat. A chest crushed deep enough takes the lung with it: coughing and choking on blood. 0 = off, 1 = normal, up to 3 = deeper. Changes apply while the game is running.");
        ShotThrough = c.Bind("Interaction", "ShotThrough", 1.0f, "When a torn-open wound is shot through and the shot comes out of his other side, a real hole is left right through him that you can see through (made by the game's own laser-hole system). 0 = off, 1 = normal, higher = wider holes.");
        FleshTearing = c.Bind("Interaction", "FleshTearing", 1.0f, "Big wounds in the trunk, arms and legs tear open: the flesh round them caves in and the hole is full of torn fat, muscle and broken-off ribs or bone, now and then one of his organs, with skin hanging off deep ones; wider and deeper with every hit. At once by a shotgun close by or an explosion, after a chop or two with an axe, or after a few rifle bullets in one place. 0 = off, 1 = normal, higher = weaker hits do it (up to 3). Changes apply while the game is running.");
        BlastGore = c.Bind("Interaction", "BlastGore", 1.0f, "Our own gore for explosions instead of the game's: right at him he is blown apart; a little farther off the arms and legs nearest to it are torn off, a big hole is torn in the side towards it and shrapnel peppers him; what is near is flash-burnt, torn ends are blackened and smoke for a while. 0 = off (the game's wounds, torn open as a shotgun's), 1 = normal, higher = from farther away and worse (up to 3). Changes apply while the game is running.");
        LimbTearing = c.Bind("Interaction", "LimbTearing", 1.0f, "Arms and legs are torn off, leaving a shredded stump: at once by a shotgun close by or an explosion, after a few hits by rifles and pistols. Now and then one hangs on by a strip of skin until it is pulled or shot off. 0 = off (only what the game does), 1 = normal, higher = weaker hits do it (up to 3). Changes apply while the game is running.");
        TeethKnockedOut = c.Bind("Interaction", "TeethKnockedOut", 1.0f, "Hard hits and shots to the mouth knock teeth out; they skip over the floor, and he spits blood and more teeth after (0 = off, 1 = normal, up to 3 = many more). Changes apply while the game is running.");
        JawBreaking = c.Bind("Interaction", "JawBreaking", 1.0f, "Hard blows and shots to the lower face break his jaw loose: it hangs off his face by strips of skin and swings, his upper teeth and throat showing (0 = off, 1 = normal, up to 3 = weaker hits do it). Changes apply while the game is running.");
        BurnWounds = c.Bind("Interaction", "BurnWounds", 1.0f, "Burnt skin: where the game burns him partway through, blisters swell up (some burst, raw under them); deeper, the dead skin comes off in patches, raw and wet under it with its loose edge curled; burnt through, the charred skin splits open down to cooked fat and muscle. The game's own burn colours show round them. 0 = off, more = more of everything.");
        BurnSmoke = c.Bind("Interaction", "BurnSmoke", 1.0f, "Burnt black skin smokes: smoke curls up off it, sparks rise from it while it is still hot and flakes of ash drift off and settle; it dies down over a minute or two after the fire is out. 0 = off, up to 3 = more.");
        SuckingChest = c.Bind("Interaction", "SuckingChest", 1.0f, "Holes in his chest over a lung suck air while he still breathes: each breath in draws it in with a wet hiss and whistle, each breath out pushes it back through the blood in the hole, which froths pink, bubbles, rises and spills over. The lung on that side collapses (he coughs up blood and chokes). A single bullet hole does it too. 0 = off, 1 = normal, up to 3 = more froth and louder. Changes apply while the game is running.");
        RippingGore = c.Bind("Interaction", "RippingGore", 1.0f, "A part pulled off him (a rope and a winch, a rack, CARL Strength's hands, the claw at the hospital's operating table) comes off in stages: his skin splits round the joint, sinew stretches and snaps, the bone pops out, and it comes away with a sleeve of his skin; a head brings his spine along; he can be pulled in two at the waist. 0 = off (the game's own), 1 = normal, 2 = wider tears. Changes apply while the game is running.");
        SpinePulledOut = c.Bind("Interaction", "SpinePulledOut", 1.0f, "A head blown off (not cut off by a blade) tears the top of his spine out with it: a string of vertebrae and spinal cord hanging from the base of the skull, swinging, dripping and lying on the floor; what is left of his neck shows the torn-off end. 0 = off, 1 = normal, up to 3 = longer and more often. Changes apply while the game is running.");
        JellyBrain = c.Bind("Interaction", "JellyBrain", 1.0f, "Strong or repeated shots to the head turn his brain to jelly: wobbling blobs fly and ooze out of the wounds and slide out of an open skull; they stick to walls, slide down and drop off (0 = off, 1 = normal, up to 3 = many more). Changes apply while the game is running.");
        SinewStrands = c.Bind("Interaction", "SinewStrands", 1.0f, "Strings of flesh between the two sides where a limb, the head or a piece of it comes off: they stretch, thin out, snap and dangle (0 = off, 1 = normal, up to 3 = many more). Changes apply while the game is running.");
        BlastSpray = c.Bind("Feed", "BlastSpray", 1.0f, "How much blood a shotgun or a blast sprays out of a body: droplets flying back out of the entries and on out of the exits, a cloud of mist, specks on everything near (0 = only what the game sprays, 1 = normal, up to 4). Changes apply while the game is running.");
        WeaponsStick = c.Bind("Interaction", "WeaponsStick", 1.0f, "Weapons can get stuck in bodies: a hammer in the skull, an axe, machete or longsword chopped deep into any part. Pull back or click to yank them out (0 = never, 1 = now and then, up to 3 = nearly every good hit). Changes apply while the game is running.");
        NeckToughness = c.Bind("Interaction", "NeckToughness", 3.0f, "How hard his neck is to cut through with a blade: the game's own cost of cutting through the bone of his neck times this (1 = the game's own, 3 = about three times the swings, up to 10). Changes apply while the game is running.");
        BladeGashes = c.Bind("Interaction", "BladeGashes", true, "Axes, swords and knives cut gashes along the line of the blow (skin, fat and muscle, an axe down to rib or bone), deeper with each blow along it. Off = they tear round holes as guns do. Needs FleshTearing above 0. Changes apply while the game is running.");
        SkinPeeling = c.Bind("Interaction", "SkinPeeling", true, "Shotgun pellets that hit along his skin (shooting along an arm, a leg or his side) tear a flap of it loose: it folds back or hangs off, the fat and muscle under it showing. Off = they tear a hole as other shots do. Needs FleshTearing above 0. Changes apply while the game is running.");
        ImpactSounds = c.Bind("Interaction", "ImpactSounds", false, "Extra sounds of ours when he is hit, broken or torn: crunches, bursts, wet squelches, teeth. Off = only the game's own. Changes apply while the game is running.");
        ChokingSounds = c.Bind("Interaction", "ChokingSounds", 1.0f, "How loud the wet gurgling of somebody choking on his own blood is (0 = silent, 1 = normal, up to 2). Changes apply while the game is running.");
        HeadFlower = c.Bind("Interaction", "HeadFlower", true, "Some heads that break open split like a flower, skin and skull folding out in petals. Off = those break open on one side instead. Changes apply while the game is running.");
        HeadBulletHoles = c.Bind("Interaction", "HeadBulletHoles", true, "Bullets, pellets and blasts tear holes in his head where they hit: scalp torn back, the skull broken through, his brain in it; each shot its own hole, growing with more hits, until the head breaks. Off = shots dent his head in (the caved-in look). Needs FleshTearing above 0. Changes apply while the game is running.");
        BodyBulletHoles = c.Bind("Interaction", "BodyBulletHoles", true, "Bullets tear a hole of their own where each one hits his body, arms and legs: his skin rolled in, then its layers (skin, fat, muscle) cut through, the shot's track going on deep; more hits in one place make it wider and deeper. Shotgun blasts and explosions tear him open as before. Off = bullets add up to a torn-open wound. Needs FleshTearing above 0. Changes apply while the game is running.");
        MachineCrushing = c.Bind("Interaction", "MachineCrushing", 1.0f, "Crushed by the game's machines (the hydraulic press, anything slow and heavy): the game's own wounds there are replaced by ours. A part that bursts splits open at its sides, pulp, fat and broken bone in it, blood squeezed out; his head caves in and bursts. 0 = off (the game's own gore), 1 = normal, up to 3 = bursts bigger and sooner. Changes apply while the game is running.");
        CompoundFractures = c.Bind("Interaction", "CompoundFractures", true, "Broken bones that come out through his skin are ours instead of the game's: a snapped, splintered bone with marrow in it and torn meat round it, standing out of a small torn hole. Off = the game's own. Changes apply while the game is running.");
        CrushedSkin = c.Bind("Interaction", "CrushedSkin", true, "Parts a machine pressed flat: the game's own flattened look (flat facets like clay) is covered by ours: smooth, bruised purple, burst vessels, the skin split and burst open where squeezed hardest, mashed flesh and fat squeezed out. Off = the game's own look. Needs Crushed by machines on. Changes apply while the game is running.");
        HeadsSplitInTwo = c.Bind("Interaction", "HeadsSplitInTwo", true, "A head caved in deep may split in two under the next blow or shot: half of it hangs on by the skin at the bottom of the split and flops about. Off = it only caves in. Changes apply while the game is running.");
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
        BloodColor = c.Bind("Look", "BloodColor", "#500A0A", "Colour of fresh blood as #RRGGBB (like a colour picker shows it), close to how it looks on screen. Thin films, deep spots and drying blood are shaded from it. Changes apply while the game is running.");
        ClotSkin = c.Bind("Look", "ClotSkin", 1.0f, "Pools that have sat for a minute or two form a dull, wrinkled skin; anything moving through tears it, showing the wetter blood underneath, and it slowly skins over again (0 = off, 2 = strong). How soon it forms follows ClotSeconds. Changes apply while the game is running.");
        ThicknessColour = c.Bind("Look", "ThicknessColour", 1.0f, "Floor blood coloured by how deep it is: blood soaks up light on its way down to the floor and back up, green and blue far more than red, so a thin film shows the floor through it tinted (a clear scarlet on a light floor, near black on a dark one) and deeper blood only its own dark red (0 = off: the old look, every film the same red whatever the floor; 1 = full). Changes apply while the game is running.");
        SoakIn = c.Bind("Look", "SoakIn", 1.0f, "Floors that soak blood up (carpet, wood, rough concrete, grout, soil, snow: only on Sanguine's own maps, the game's own floors are all smooth): how fast and how much. 0 = nothing soaks.");
        MapGasStation = c.Bind("Interaction", "MapGasStation", true, "Adds the map 'Last Stop' (a gas station at night) to the game's maps, if maps/sanguine_gasstation.bundle is installed beside the DLL.");
        MapSlaughterhouse = c.Bind("Interaction", "MapSlaughterhouse", true, "Adds the map 'Plant 4' (a slaughterhouse at night) to the game's maps, if maps/sanguine_slaughterhouse.bundle is installed beside the DLL.");
        MapMorgue = c.Bind("Interaction", "MapMorgue", true, "Adds the map 'Toe Tag' (a large two-storey hospital in fog) to the game's maps, if the Sanguine Maps download (plugins/SanguineMaps/sanguine_morgue.bundle) is installed.");
        MapSubway = c.Bind("Interaction", "MapSubway", true, "Adds the map 'Mind the Gap' (a subway station at night) to the game's maps, if the Sanguine Maps download (plugins/SanguineMaps/sanguine_subway.bundle) is installed.");
        MapSnow = c.Bind("Interaction", "MapSnow", true, "Adds the map 'Slay Bells' (a little ski town on Christmas morning under a mountain with a big lodge on its top; the largest of the maps) to the game's maps, if the Sanguine Maps download (plugins/SanguineMaps/sanguine_snow.bundle) is installed.");
        SnowHazards = c.Bind("Interaction", "SnowHazards", true, "On the ski town map: the wood chipper and the snow blower take in whoever gets into them and throw him out over the snow, the ski lift carries CARLs up the hill (and its big wheels crush), the pond's ice cracks and gives way, the groomer goes round the town with nobody in it, whoever falls down the mountain slides to its foot, toboggans go down their run and over a jump, a giant snowball takes along who is in its way, a siren brings the avalanche down; icicles fall, some presents explode, Santa hats can be picked up and put on a CARL's head, the fires burn.");
        DeepSnow = c.Bind("Interaction", "DeepSnow", true, "On the ski town map: the snow is soft. You and the CARLs sink into it (a few cm where it is trodden, up to about 30 cm off the paths), it slows you down, holds bodies that fall into it, and keeps the shape of whatever lay in it; blasts blow craters. Needs SnowTracks. Off: solid ground with marks on it.");
        SnowSounds = c.Bind("Interaction", "SnowSounds", 1f, new ConfigDescription("On the ski town map: how loud the snow crunches under your feet and is shoved aside as you wade through it. 0 = the game's own steps, as on a hard floor", new AcceptableValueRange<float>(0f, 2f)));
        SnowTracks = c.Bind("Interaction", "SnowTracks", true, "On the ski town map: feet (a print for each step you hear; paws as the bloody footprints), bodies, machines and warm blood press into the snow and leave their marks; the falling snow slowly fills them in again.");
        MapConstruction = c.Bind("Interaction", "MapConstruction", true, "Adds the map 'Hard Hat Area' (a building site by day) to the game's maps, if the Sanguine Maps download (plugins/SanguineMaps/sanguine_construction.bundle) is installed.");
        MapFactory = c.Bind("Interaction", "MapFactory", true, "Adds the map 'Night Shift' (a steel works at night) to the game's maps, if the Sanguine Maps download (plugins/SanguineMaps/sanguine_factory.bundle) is installed.");
        SlaughterMachines = c.Bind("Interaction", "SlaughterMachines", true, "On the slaughterhouse map: the rail's hooks go round and CARLs can be hung on them, the band saw cuts, bodies float in the scald tank, blood drains down the gutter.");
        HazardsHurtYou = c.Bind("Interaction", "HazardsHurtYou", true, "The machines and hazards of our maps hurt you as well (saws, grinder, shredder, crusher, fan, molten metal, scald tank, train, third rail, steel bars, the crane's load, the lift, the retort ...), with the game's own injuries. Only while the game's player injuries are switched on. Changes apply while the game is running.");
        FactoryMachines = c.Bind("Interaction", "FactoryMachines", true, "On the steel works map: its machines work, each started and stopped at its own controls (the line's desk, the crusher's lever, the shredder's cabinet, the fan's wall switch; pressed as you press the game's machine buttons): the conveyor carries what lies on it into the hydraulic press (the game's own, cycling while the line runs), the crusher's rollers and the shredder take in what falls into them, the big exhaust fan sucks CARLs in and its blades cut them up, and the molten metal and the furnace burn and swallow them.");
        DriveMouse = c.Bind("Interaction", "DriveMouse", 1f, new ConfigDescription("Machines driven by hand (the hospital's surgeon: DO IT YOURSELF on its screen; the building site's crane and the ski town's groomer: the left stick of their remotes): how fast the mouse moves them", new AcceptableValueRange<float>(0.2f, 4f)));
        HospitalHazards = c.Bind("Interaction", "HospitalHazards", true, "On the hospital map: the operating table straps a CARL down and its robot operates on him (the touch screen in the theatre upstairs), the lift runs (its doors and its cable aren't safe), the crematory burns, the laundry's ironer turns, the MRI's magnet pulls in whatever is steel and loose, and the oxygen bottles take off when shot.");
        SubwayHazards = c.Bind("Interaction", "SubwayHazards", true, "On the subway map: an express comes through on the empty track (by a timetable, or sent with the dispatcher's key and braked with the emergency stop on the platform), the third rails are live (the lever on the platform cuts the current), the escalator runs (the panels at both its ends: key = run and faster, stop, turn round) and has teeth where its steps go under the floor.");
        SiteHazards = c.Bind("Interaction", "SiteHazards", true, "On the building site map: CARLs falling on the bare steel bars are run through (the game's own impaling, with Sanguine's wounds), the open lift shaft has bars and water at its bottom, the crane's load can be let go with its remote (the red button; the right stick brings the next) or by shooting its slings, the table saw and the concrete mixer work (their own switches), the wet concrete swallows who falls in and sets.");
        GlassBreaksFast = c.Bind("Interaction", "GlassBreaksFast", true, "A pane of glass cracks at the first round and comes apart at the second (about half of them at the first; a shotgun's pellets count one by one). Off: as many as the game wants.");
        MapHazards = c.Bind("Interaction", "MapHazards", true, "On the gas station: shot pumps leak fuel, catch fire and blow up (the game's own blast), propane tanks hiss, burn and burst (some take off), fuel cans burn, spilt fuel burns; the store's windows and cooler doors break (the game's own glass).");
        MapLightProbes = c.Bind("Interaction", "MapLightProbes", true, "On Sanguine's maps, CARLs are lit by the light round where they stand (the map's baked light probes, given to the game through the engine). Turns itself off if the game closed while they were first set.");
        DryingRings = c.Bind("Look", "DryingRings", 1.0f, "Dried blood darker and thicker along the edge of each stain and paler in its middle, the way real blood dries (the solids are carried out to the edge as it dries). 0 = off, 2 = strong. Floors only. Changes apply while the game is running.");
        PoolClots = c.Bind("Look", "PoolClots", 1.0f, "Big fresh pools (over ~1 mm deep) gather dark, glossy lumps of clotted blood, more as the pool ages; they stay as dark spots in the stain it dries to. 0 = off, 2 = many. Changes apply while the game is running.");
        WallSpray = c.Bind("Look", "WallSpray", 1.0f, "The fine spray of blood on walls and ceilings: small drops, and what bigger ones throw on from where they hit, are fine marks of their own (1-8 mm), drawn out the way they were going, with tails (how many a hit throws on, 0..3; 0 = off: every drop goes into the fluid, as round blobs a cm across). Changes apply while the game is running.");
        SpatterMarks = c.Bind("Look", "SpatterMarks", 1.0f, "Every drop that lands fast and at a slant leaves a drop-shaped mark drawn out the way it was going, with a tail and, if it hit hard, spines off its front, as in real spatter (0 = only spurts from wounds, as before; 1 = all such drops). Changes apply while the game is running.");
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
        // (the old default, a bluish red that came out like raspberry jelly, isn't kept)
        if ((BloodColor.Value ?? "").Trim().TrimStart('#').ToUpperInvariant() == "570C12") BloodColor.Value = "#500A0A";
        try { c.Save(); }                                // adds settings new in this version to the file
        catch (System.Exception e) { Plugin.L.LogWarning($"Sanguine: could not write {c.ConfigFilePath}: {e.Message}"); }
        lastWrite = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.GetLastWriteTimeUtc(c.ConfigFilePath) : default;
    }
}
