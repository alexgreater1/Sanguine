using System;
using BepInEx.Configuration;
using HarmonyLib;
using ImpactLab;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Sanguine's settings inside the game's own menu: Settings > Gore, below the game's own rows.
/// They are drawn with the game's row widgets (LabHUD.FoldRow / SwitchRow / SliderRow, the ones
/// its own settings use), from a postfix on LabHUD.GoreTab, so they look and scroll like the rest
/// of the menu. Changes apply at once and are written to the .cfg half a second after the last one.
/// Choices (blood style, footprints) are sliders that step through named options.
/// </summary>
internal static class SanguineMenu
{
    private static bool mainOpen = true, lookOpen, broken, shownLogged;

    internal static void Install(Harmony h)
    {
        try
        {
            var m = AccessTools.Method(typeof(LabHUD), nameof(LabHUD.GoreTab));
            if (m == null) throw new MissingMethodException("LabHUD.GoreTab");
            h.Patch(m, postfix: new HarmonyMethod(typeof(SanguineMenu), nameof(GoreTabPostfix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: no settings in the game's menu ({e.Message}); the .cfg file still works.");
        }
        try
        {
            var g = AccessTools.Method(typeof(LabHUD), "OnGUI");
            if (g == null) throw new MissingMethodException("LabHUD.OnGUI");
            h.Patch(g, postfix: new HarmonyMethod(typeof(SanguineMenu), nameof(OnGUIPostfix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: no on-screen notes ({e.Message})");
        }
    }

    // (0.6.4) a short note at the top of the screen for a few seconds (e.g. "capture saved"),
    // drawn in the game's own HUD pass with its button style
    private static string noteText;
    private static float noteUntil;
    private static bool noteBroken;

    internal static void Note(string text, float seconds = 3f)
    {
        noteText = text;
        noteUntil = Time.unscaledTime + seconds;
    }

    // (164) while a machine is driven by hand: what it is doing, and what the keys do, along the bottom of the screen
    private static string hudTop, hudKeys;
    private static GUIStyle hudStyle;
    internal static void Hud(string top, string keys) { hudTop = top; hudKeys = keys; }
    // (183: for the board one sees in VR, FlowCore.Drive.Vr.cs)
    internal static string HudTop => hudTop ?? "";
    internal static string NoteNow => noteText != null && Time.unscaledTime <= noteUntil ? noteText : null;
    internal static Font TheFont;
    private static void DrawHud(LabHUD hud)
    {
        if (hudStyle == null || hudStyle.WasCollected) { hudStyle = new GUIStyle(hud.uBtn) { richText = true, wordWrap = false, alignment = TextAnchor.MiddleCenter }; }
        float w = Math.Min(Screen.width * 0.86f, 1500f), x = (Screen.width - w) * 0.5f, y = Screen.height - 118f;
        if (hudTop != null) GUI.Label(new Rect(x, y, w, 40f), hudTop, hudStyle);
        if (hudKeys != null) GUI.Label(new Rect(x, y + 46f, w, 40f), hudKeys, hudStyle);
    }

    private static void OnGUIPostfix(LabHUD __instance)
    {
        if (TheFont is null || TheFont.WasCollected) try { var fs = __instance?.uBtn?.font; if (fs != null) TheFont = fs; } catch { }
        if (!noteBroken && (hudTop != null || hudKeys != null) && __instance != null)
            try { DrawHud(__instance); } catch (Exception e) { hudTop = hudKeys = null; Plugin.L.LogWarning($"Sanguine: the help for a driven machine isn't shown: {e.Message}"); }
        if (noteBroken || noteText == null || __instance == null) return;
        if (Time.unscaledTime > noteUntil) { noteText = null; return; }
        try
        {
            float w = Math.Min(Screen.width * 0.6f, 900f), hgt = 44f;
            GUI.Label(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.08f, w, hgt), noteText, __instance.uBtn);
        }
        catch (Exception e)
        {
            noteBroken = true;
            Plugin.L.LogWarning($"Sanguine: on-screen notes turned off after an error: {e.Message}");
        }
    }

    // Name must match LabHUD.GoreTab's parameter.
    private static void GoreTabPostfix(LabHUD __instance, Rect body)
    {
        if (broken || __instance == null) return;
        try
        {
            Draw(__instance, body);
            if (!shownLogged) { shownLogged = true; Plugin.L.LogInfo("Sanguine: settings shown in the game's Settings > Gore"); }
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: settings menu turned off after an error (the .cfg file still works): {e}");
        }
        Settings.SaveIfDirty();
    }

    // =====================================================================
    //  The rows
    // =====================================================================

    private static readonly string[] PrintChoices = { "Auto", "Paws", "Shoes", "Off" };
    private static readonly string[] MopKeys = { "Off", "Z", "`", "M", "N", "B", "G", "H", "J", "K", "L", "U", "Y", "X", "C", "V", "T", "O", "P", "Mouse4", "Mouse5" };

    // LabHUD.FoldRow returns true only in the event its header is clicked (a toggle request), not
    // whether the section is open: the caller keeps the open state. (0.5.0-0.5.2 assigned its
    // result, so both sections snapped shut every frame and could never be opened.)
    private static void Draw(LabHUD hud, Rect body)
    {
        if (hud.FoldRow(body, $"Sanguine {Plugin.Version}: fluid blood", mainOpen)) mainOpen = !mainOpen;
        if (mainOpen)
        {
            Choice(hud, body, "Sanguine does", Settings.Mode, Settings.Modes, (Settings.Mode.Value == "Blood only" ? "Fluid blood; the wounds are the game's own" : Settings.Mode.Value == "Gore only" ? "Sanguine's wounds; the blood is the game's own"
                   : Settings.Mode.Value == "Maps only" ? "Only the Sanguine Maps and their machines" : "Fluid blood and Sanguine's wounds") + " (from the next level on)");
            bool wallsAndCeilings = Settings.WallBlood.Value && Settings.CeilingBlood.Value;
            Switch(hud, body, "All blood is fluid", Settings.AllBloodFluid,
                   wallsAndCeilings ? "The game's own stains, mist and smears become fluid too"
                                    : "Needs blood on walls and on ceilings switched on", !wallsAndCeilings);
            StyleRow(hud, body);
            Thickness(hud, body);
            Number(hud, body, "Amount", Settings.VolumeScale, 0.1f, 3f, 0.05f, v => $"{v:0.00}x", "How much blood each wound leaves");
            Number(hud, body, "Pool height", Settings.SpreadDepth, 0f, 0.004f, 0.0001f, v => $"{v * 1000f:0.0} mm", "Higher: smaller, taller pools. 0: spreads into a thin film");
            Number(hud, body, "Drying speed", Settings.DryingSpeed, 0f, 10f, 0.05f, v => v <= 0.001f ? "Never" : $"{v:0.00}x",
                   "Clots, darkens and dries in ~3 min at 1x, ~20 s at 10x. 0: stays fresh");
            Gravity(hud, body);
            Number(hud, body, "Splatter", Settings.SplatterVariation, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Random drop sizes and satellite droplets");
            Number(hud, body, "Spatter", Settings.SpatterAmount, 0f, 4f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x",
                   FlowCore.AllBloodActive ? "Size and spray of the game's drop splats, mist and prints" : "Works while all blood is fluid");
            Number(hud, body, "Shotgun / blast spray", Settings.BlastSpray, 0f, 4f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Droplets and mist a shotgun or a blast throws out of a body");
            Switch(hud, body, "Blood on walls", Settings.WallBlood, "Clings, runs down in streaks and drips off");
            Switch(hud, body, "Blood on ceilings", Settings.CeilingBlood, "Sticks, gathers into drops and drips down");
            Switch(hud, body, "Splashes", Settings.Splashes, "Hits into pools throw droplets out");
            Choice(hud, body, "Footprints", Settings.Footprints, PrintChoices, "Auto: cat paws with CARL Silly Cat or a player model with a tail, shoes otherwise");
            Number(hud, body, "Smears", Settings.SmearCarry, 0f, 3f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}x",
                   "How much blood bodies drag along and smear on floors and walls");
            Number(hud, body, "Smear stains", Settings.SmearStains, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}x",
                   "Dragged bodies leave dark, streaky dried drag marks on the floor (the game's own smear stains)");
            Number(hud, body, "Coughing / vomiting blood", Settings.MouthBlood, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x",
                   "Lung and airway wounds cough blood up, stomach and upper gut wounds vomit it");
            Number(hud, body, "Choking on blood", Settings.Choking, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Bubbling, gurgling and spluttering with blood in the throat, most of all lying face up");
            Number(hud, body, "Choking sounds", Settings.ChokingSounds, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "How loud somebody choking on his own blood gurgles; off = silent (the blood stays)");
            Switch(hud, body, "Vomiting blood", Settings.VomitBlood, "Off: stomach and gut wounds don't vomit (coughing stays)");
            Number(hud, body, "Burnt skin", Settings.BurnWounds, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Burns blister, the dead skin comes off in patches, and charred skin splits open down to cooked fat");
        Number(hud, body, "Smoke off burns", Settings.BurnSmoke, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Charred skin smokes, sparks rise from it while hot and ash flakes drift off");
        Number(hud, body, "Sucking chest wounds", Settings.SuckingChest, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Holes in his chest suck air in with a wet hiss and froth pink blood out with each breath while he lives");
            Number(hud, body, "Big arteries bleed harder", Settings.ArteryStrength, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Spurts from the neck, chest and belly come out faster and in bigger drops; forearms, shins, hands and feet less");
            Number(hud, body, "Blood flung off weapons", Settings.CastOff, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "A bloody melee weapon flings drops when swung and drips when held still");
            Number(hud, body, "Blood boils in fire", Settings.BloodInFire, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Blood by a fire bubbles, steams and sizzles, then cooks dark and chars black");
            Number(hud, body, "Blood settles in the dead", Settings.BloodSettling, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "A dead body's low side turns purple-red over a few minutes, pale where it presses on the floor");
            Number(hud, body, "Hanged / upside down: blood to the head", Settings.BloodToHead, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Faces go purple and blue above a rope round the neck, or held upside down; ropes leave marks");
            Switch(hud, body, "Glass breaks in 1-2 shots", Settings.GlassBreaksFast, "Off: it takes as many as in the game itself");
        Switch(hud, body, "Upside down too long kills", Settings.UpsideDownKills, "Held or hung upside down for about four and a half minutes, he dies", Settings.BloodToHead.Value <= 0f);
            Number(hud, body, "Hard landings splatter", Settings.FallSplatter, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Bodies hitting the ground or a wall hard burst blood out around them");
            Number(hud, body, "Hard landings break him", Settings.FallGore, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Our own gore for falls (from about 4 m) and for being thrown at things: what hits first caves in, bursts, tears open or comes off, worse the harder he lands. Off = the game's own wounds");
            Number(hud, body, "Flesh chunks", Settings.FleshChunks, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Big wounds and very hard falls throw bits of flesh: they stick to walls, slide down and drop off");
            Number(hud, body, "Flesh chunks fly", Settings.FleshChunkThrow, 0f, 4f, 0.1f, v => v <= 0f ? "Just drop" : $"{v:0.0}x", "How far bits of flesh are thrown out of the wound");
            IntChoice(hud, body, "Flesh chunks kept", Settings.FleshChunksKept, new[] { 40, 120, 300, 600 }, new[] { "40", "120", "300", "600" }, "Bits of flesh lying around at once; the oldest go first");
            Number(hud, body, "Organs fall out", Settings.OrgansFallOut, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "The brain out of a skull opened wide, organs out of a trunk torn open or cut through; higher = smaller wounds do it");
            Number(hud, body, "Our own intestines", Settings.Intestines, 0f, 3f, 0.1f, v => v <= 0f ? "The game's" : $"{v:0.0}x", "They spill out of big openings in his belly and can be pulled out by hand; higher = more of them, out of smaller wounds");
            Number(hud, body, "Heads break and burst", Settings.HeadBreaking, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Strong weapons break a head open where they hit it, or split it open like a flower; higher = weaker hits do it");
            Switch(hud, body, "Impact sounds", Settings.ImpactSounds, "Extra crunches, bursts and squelches when he is hit, broken or torn; off = only the game's own sounds");
            Switch(hud, body, "Heads open like a flower", Settings.HeadFlower, "Some broken heads split open in petals of skin and skull; off = they break open on one side");
            Switch(hud, body, "Bullet holes in heads", Settings.HeadBulletHoles, "Shots tear their own holes in his head where they hit (scalp, broken skull, brain); off = shots dent his head in");
            Switch(hud, body, "Bullet holes in body and limbs", Settings.BodyBulletHoles, "Each bullet tears its own hole where it hits (skin, fat, muscle, its track going deep); off = bullets add up to a torn-open wound");
            Number(hud, body, "Heads cave in", Settings.HeadCaving, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Hard blows and shots dent his head or face in without breaking it open; higher = deeper and more often");
            Switch(hud, body, "Caved heads split in two", Settings.HeadsSplitInTwo, "A head caved in deep may split in two, half of it hanging on and flopping about; off = it only caves in");
            Number(hud, body, "Explosions tear him up", Settings.BlastGore, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Our own gore for grenades and other explosions: blown apart close by, limbs torn off, shrapnel holes, flash burns, smoking wounds. Off = the game's own wounds");
        Number(hud, body, "Arms and legs tear off", Settings.LimbTearing, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Shotguns, explosions and repeated shots tear limbs off or leave them hanging by a strip; higher = weaker hits do it");
            Number(hud, body, "Chest and limbs cave in", Settings.BodyCrushing, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Hammers crush his chest in and flatten arms and legs; a crushed chest makes him cough up blood and choke");
            Number(hud, body, "Crushed by machines", Settings.MachineCrushing, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "The hydraulic press and other slow, heavy things: parts burst open our way (pulp, broken bone, blood squeezed out) and his head caves in and bursts, instead of the game's own wounds");
            Switch(hud, body, "Our own broken bones", Settings.CompoundFractures, "Compound fractures are ours: a snapped, splintered bone out through a torn hole in his skin; off = the game's own");
            Switch(hud, body, "Flattened skin looks crushed", Settings.CrushedSkin, "Parts a machine pressed flat get our own crushed look (bruised, split, burst, mashed) over the game's flat clay-like shape; off = the game's own look");
            Number(hud, body, "Flesh torn open", Settings.FleshTearing, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Shotguns close by, explosions and axes peel skin and meat back in flaps, showing ribs, muscle or bone; higher = weaker hits do it");
            Number(hud, body, "Neck toughness", Settings.NeckToughness, 1f, 10f, 0.5f, v => v <= 1.01f ? "Game's own" : $"{v:0.0}x", "How many swings a blade needs to take his head off: the game's own cost of cutting his neck's bone times this");
            Switch(hud, body, "Blades cut gashes", Settings.BladeGashes, "Axes, swords and knives cut open along the blow, deeper with each blow; off = they tear round holes like guns");
            Switch(hud, body, "Skin peels off in flaps", Settings.SkinPeeling, "A shotgun fired along his arm, leg or side tears a flap of skin loose that hangs or folds back, fat and muscle showing; off = a hole like any shot");
            Number(hud, body, "Weapons get stuck", Settings.WeaponsStick, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "A hammer in the skull, an axe or a big blade deep in any part: pull back or click to yank it out");
            Number(hud, body, "Jelly brain", Settings.JellyBrain, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Strong or repeated shots to the head: blobs of brain fly and ooze out, wobble, stick to walls and slide down");
            Number(hud, body, "Teeth knocked out", Settings.TeethKnockedOut, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Hits to the mouth knock teeth out; he spits blood and more of them after");
            Number(hud, body, "Jaws torn loose", Settings.JawBreaking, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Hard hits to the lower face break the jaw loose: it hangs by skin and swings");
            Number(hud, body, "Parts pulled off rip in stages", Settings.RippingGore, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Ropes and winches, CARL Strength and the surgeon's claw: the skin splits, sinew snaps, the bone pops out of its joint; higher = wider tears");
        Number(hud, body, "Spine pulled out", Settings.SpinePulledOut, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "A head blown off drags the top of his spine out with it: vertebrae and cord hanging from the skull");
            Number(hud, body, "Sinew strands", Settings.SinewStrands, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Strings of flesh stretch and snap where limbs, heads and pieces of them come off");
            IntChoice(hud, body, "Organs kept", Settings.OrgansKept, new[] { 8, 24, 60, 120 }, new[] { "8", "24", "60", "120" }, "Organs lying around at once; the oldest go first");
            Switch(hud, body, "Map hazards hurt you", Settings.HazardsHurtYou, "The machines of our maps hurt you too, with the game's own injuries; only while the game's player injuries are on");
            Switch(hud, body, "Soft snow (ski town)", Settings.DeepSnow, "You and the CARLs sink into the snow, deeper off the paths; off: solid ground with marks on it");
            Number(hud, body, "Snow sounds", Settings.SnowSounds, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Snow crunching under your feet and shoved aside as you wade; off = the game's own steps");
            Number(hud, body, "Mouse speed at machines", Settings.DriveMouse, 0.2f, 4f, 0.1f, v => $"{v:0.0}x", "The surgeon's arm, the crane and the groomer, when you drive them yourself: how fast the mouse moves them");
        Choice(hud, body, "Mop key", Settings.MopKey, MopKeys, "Takes out a mop (hold left mouse to scrub): soaks up blood where you look, smears it once full");
            Choice(hud, body, "Wring out the mop", Settings.MopWringKey, MopKeys, "Squeezes the mop out: what it soaked up pours out under it");
            Choice(hud, body, "Rinse with water (hold)", Settings.RinseKey, MopKeys, "Sprays water where you look: washes blood away, wet and dried, and dries without a mark");
            Choice(hud, body, "Luminol spray (hold)", Settings.LuminolKey, MopKeys, "Sprays luminol where you look: wherever blood has ever been glows blue for ~30 s, even mopped up");
            Number(hud, body, "Luminol glow", Settings.LuminolGlow, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "How brightly sprayed luminol glows");
            IntChoice(hud, body, "Live blood patches", Settings.AtlasSize, new[] { 1024, 2048, 4096 }, new[] { "64", "256", "1024" },
                      "1 m patches of flowing blood at once. 1024 uses ~1.1 GB video memory and more GPU time. After a restart");
            IntChoice(hud, body, "Settled blood kept", Settings.SettledPatches, new[] { 0, 256, 1024 }, new[] { "Off", "256", "1024" },
                      "1 m patches of blood that stopped moving, kept at full detail (still wet) and woken when needed. From the next level");
            IntChoice(hud, body, "Old stains kept", Settings.StainPatches, new[] { 256, 1024, 4096 }, new[] { "256", "1024", "4096" },
                      "More 1 m patches of old blood kept as dried stains once the fluid needs their place. From the next level");
            Switch(hud, body, "Skip blood out of sight", Settings.SkipUnseen, "Blood behind walls isn't drawn: faster when you look its way");
            Switch(hud, body, "Drop extras when slow", Settings.KeepFrameRate, "When the frame rate drops, reflections and gore shadows are left out for as long as that helps");
            Switch(hud, body, "Still blood sleeps", Settings.SleepStillBlood, "Blood that has come to rest isn't simulated until something disturbs it (it still dries): much faster with a lot of it");
            Switch(hud, body, "Pools in wounds", Settings.CavityPooling, "Wounds facing up fill with blood and spill over");
        }

        if (hud.FoldRow(body, "Sanguine: look", lookOpen)) lookOpen = !lookOpen;
        if (lookOpen)
        {
            Number(hud, body, "Shine", Settings.Shine, 0f, 1f, 0.05f, v => $"{v * 100f:0}%", "Wet reflections and glints");
            Number(hud, body, "Room lighting", Settings.RoomLight, 0f, 1f, 0.05f, v => v <= 0f ? "Off" : $"{v * 100f:0}%",
                "Shadows and dark corners darken the blood");
            Number(hud, body, "Brightness", Settings.Brightness, 0.3f, 2f, 0.05f, v => $"{v:0.00}x", "Lower: darker blood");
            Number(hud, body, "Colour by thickness", Settings.ThicknessColour, 0f, 1f, 0.05f, v => v <= 0f ? "Off" : $"{v * 100f:0}%",
                "Thin blood on floors shows the floor through it, tinted red; deep pools dark");
            Number(hud, body, "Floors soak blood up", Settings.SoakIn, 0f, 2f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Carpet, wood, concrete, grout and soil take blood in (the 'Sanguine surfaces' map)");
            Number(hud, body, "Drying rings", Settings.DryingRings, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Dried stains darker along their edges, paler in the middle");
            Number(hud, body, "Clots in pools", Settings.PoolClots, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Big pools gather dark lumps of clotted blood as they age");
            Number(hud, body, "Fine spray on walls", Settings.WallSpray, 0f, 3f, 0.1f, v => v <= 0f ? "Off" : $"{v:0.0}x", "Small drops on walls are fine marks with tails, not blobs");
        Number(hud, body, "Spatter marks", Settings.SpatterMarks, 0f, 1f, 0.05f, v => v <= 0f ? "Spurts only" : $"{v * 100f:0}%", "Drops landing fast at a slant leave drawn-out marks with tails");
            Number(hud, body, "Serum round old pools", Settings.SerumSeparation, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Pools left standing well past clotting push out a ring of clear, yellowish serum");
            Number(hud, body, "Clot skin", Settings.ClotSkin, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Pools sitting ~30-70 s (sooner with faster drying) skin over; it tears when disturbed");
            Number(hud, body, "Tendrils", Settings.PoolTendrils, 0f, 1f, 0.05f, v => v <= 0f ? "Off" : $"{v * 100f:0}%", "Spreading pools reach out in tendrils instead of circles");
            Number(hud, body, "Arterial / venous colour", Settings.BloodOxygen, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}",
                   "Arterial blood brighter scarlet, venous darker");
            Number(hud, body, "Lung froth", Settings.LungFroth, 0f, 2f, 0.05f, v => v <= 0f ? "Off" : $"{v:0.00}", "Pink froth from lung and airway wounds (chest shots)");
            Switch(hud, body, "Fluid droplets", Settings.FluidDroplets,
                   FlowCore.AllBloodActive ? "Blood in the air drawn as the same fluid as the pools" : "Works while all blood is fluid");
            Number(hud, body, "Droplet size", Settings.DropletSize, 0.5f, 4f, 0.05f, v => $"{v:0.00}x", "How big flying drops look (2x matches their splats)");
            Number(hud, body, "Reflections", Settings.Reflections, 0f, 1f, 0.05f, v => v <= 0f ? "Off" : $"{v * 100f:0}%", "Mirror images in wet blood (0: a bit faster)");
            ResetButton(hud, body);
        }
    }

    private static void Switch(LabHUD hud, Rect body, string label, ConfigEntry<bool> e, string note, bool dim = false)
    {
        bool v = e.Value;
        bool nv = hud.SwitchRow(body, label, v, note, dim);
        if (nv != v) Set(e, nv);
    }

    // A slider over [min, max], snapped to `step`. A value outside the range (typed into the
    // .cfg) shows at the nearest end and is only changed when the slider is moved.
    private static void Number(LabHUD hud, Rect body, string label, ConfigEntry<float> e, float min, float max, float step,
                               Func<float, string> show, string note)
    {
        float v = e.Value, at = Math.Clamp(v, min, max);
        float nv = hud.SliderRow(body, label, at, min, max, show(v), note);
        if (float.IsNaN(nv) || MathF.Abs(nv - at) < step * 0.25f) return;
        Set(e, Math.Clamp(MathF.Round(nv / step) * step, min, max));
    }

    // Thickness on a log scale: 0.25 (water) .. 25 (jelly), 4 (real blood) near the middle.
    private const float ThickMin = 0.25f, ThickSpan = 100f;

    private static void Thickness(LabHUD hud, Rect body)
    {
        float v = Math.Clamp(Settings.Thickness.Value, ThickMin, ThickMin * ThickSpan);
        float u = MathF.Log(v / ThickMin) / MathF.Log(ThickSpan);
        string shown = Settings.Thickness.Value < 10f ? $"{Settings.Thickness.Value:0.0}x" : $"{Settings.Thickness.Value:0}x";
        float nu = hud.SliderRow(body, "Thickness", u, 0f, 1f, shown, "Low runs out like water; max holds together in tall blobs, like jelly");
        if (float.IsNaN(nu) || MathF.Abs(nu - u) < 0.002f) return;
        float nv = ThickMin * MathF.Pow(ThickSpan, Math.Clamp(nu, 0f, 1f));
        nv = nv < 10f ? MathF.Round(nv * 10f) / 10f : MathF.Round(nv);
        Set(Settings.Thickness, Math.Clamp(nv, ThickMin, ThickMin * ThickSpan));
    }

    // Gravity as a multiple of real gravity (only the fluid's: walls, slopes, spreading).
    private const float G = 9.81f;

    private static void Gravity(LabHUD hud, Rect body)
    {
        float k = Settings.Gravity.Value / G, at = Math.Clamp(k, 0.1f, 3f);
        float nk = hud.SliderRow(body, "Gravity", at, 0.1f, 3f, $"{k:0.00}x", "Pull down walls and slopes, for fun (1x is real)");
        if (float.IsNaN(nk) || MathF.Abs(nk - at) < 0.0125f) return;
        Set(Settings.Gravity, MathF.Round(Math.Clamp(nk, 0.1f, 3f) * 20f) / 20f * G);
    }

    // A slider that steps through named options (stored as the option's name).
    private static void Choice(LabHUD hud, Rect body, string label, ConfigEntry<string> e, string[] names, string note)
    {
        int at = Array.FindIndex(names, n => n.Equals((e.Value ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        if (at < 0) at = 0;
        float nv = hud.SliderRow(body, label, at, 0f, names.Length - 1, names[at], note);
        if (float.IsNaN(nv)) return;
        int ni = Math.Clamp((int)MathF.Round(nv), 0, names.Length - 1);
        if (ni != at) Set(e, names[ni]);
    }

    // A slider stepping through fixed whole-number options, shown by name.
    private static void IntChoice(LabHUD hud, Rect body, string label, ConfigEntry<int> e, int[] values, string[] names, string note)
    {
        int at = 0;
        for (int i = 1; i < values.Length; i++) if (Math.Abs(values[i] - e.Value) < Math.Abs(values[at] - e.Value)) at = i;
        float nv = hud.SliderRow(body, label, at, 0f, values.Length - 1, names[at], note);
        if (float.IsNaN(nv)) return;
        int ni = Math.Clamp((int)MathF.Round(nv), 0, values.Length - 1);
        if (ni != at) Set(e, values[ni]);
    }

    private static void ResetButton(LabHUD hud, Rect body)
    {
        var r = hud.NextRow(body, false);
        var b = new Rect(r.x, r.y + 3f, Math.Min(r.width * 0.5f, 340f), Math.Max(22f, r.height - 6f));
        GUIStyle style = null;
        try { style = hud.uBtnQuiet ?? hud.uBtn; } catch { /* the game's own button style is optional */ }
        bool clicked = style != null ? GUI.Button(b, "Reset all Sanguine settings", style)
                                     : GUI.Button(b, "Reset all Sanguine settings");
        if (clicked) Settings.ResetAll();
    }

    private static void Set(ConfigEntry<float> e, float v)
    {
        if (e.Value == v) return;
        e.Value = v;
        Settings.MarkDirty();
    }

    private static void Set(ConfigEntry<bool> e, bool v)
    {
        if (e.Value == v) return;
        e.Value = v;
        Settings.MarkDirty();
    }

    private static void Set(ConfigEntry<string> e, string v)
    {
        if (e.Value == v) return;
        e.Value = v;
        Settings.MarkDirty();
    }

    private static void Set(ConfigEntry<int> e, int v)
    {
        if (e.Value == v) return;
        e.Value = v;
        Settings.MarkDirty();
    }

    // =====================================================================
    //  Blood styles: a quick starting point; the sliders fine-tune it ("Custom" then)
    // =====================================================================

    private sealed class Style
    {
        public string Name;
        public float Thickness, Amount, Pool, Drying, Gravity, Splatter, Shine, Tendrils, Skin;
    }

    private static readonly Style[] Styles =
    {
        // Realistic is the defaults: Reset gets it back too
        new() { Name = "Realistic",   Thickness = 4f,  Amount = 0.7f, Pool = 0.0012f, Drying = 1f,   Gravity = G,    Splatter = 1f,   Shine = 0.6f,  Tendrils = 1f,   Skin = 1f },
        new() { Name = "Runny",       Thickness = 1f,  Amount = 0.7f, Pool = 0.0005f, Drying = 1f,   Gravity = G,    Splatter = 1.3f, Shine = 0.75f, Tendrils = 1f,   Skin = 0.6f },
        // (Thickness itself now makes thick blood hold together, so these no longer raise Pool height much)
        new() { Name = "Syrupy",      Thickness = 10f, Amount = 0.8f, Pool = 0.0014f, Drying = 0.8f, Gravity = G,    Splatter = 0.8f, Shine = 0.8f,  Tendrils = 0.6f, Skin = 1.2f },
        new() { Name = "Jelly",       Thickness = 25f, Amount = 0.9f, Pool = 0.0015f, Drying = 0.5f, Gravity = G,    Splatter = 0.5f, Shine = 0.9f,  Tendrils = 0.2f, Skin = 0.4f },
        new() { Name = "Never dries", Thickness = 4f,  Amount = 0.7f, Pool = 0.0012f, Drying = 0f,   Gravity = G,    Splatter = 1f,   Shine = 0.6f,  Tendrils = 1f,   Skin = 1f },
        new() { Name = "Blood bath",  Thickness = 3f,  Amount = 2.5f, Pool = 0.001f,  Drying = 0.7f, Gravity = G,    Splatter = 2f,   Shine = 0.7f,  Tendrils = 1f,   Skin = 1f },
        new() { Name = "Low gravity", Thickness = 4f,  Amount = 0.7f, Pool = 0.0012f, Drying = 1f,   Gravity = 2.45f, Splatter = 1f,  Shine = 0.6f,  Tendrils = 1f,   Skin = 1f },
    };

    private static bool Near(float a, float b) => MathF.Abs(a - b) <= 0.02f * MathF.Max(MathF.Abs(b), 1e-4f) + 1e-6f;

    private static int CurrentStyle()
    {
        for (int i = 0; i < Styles.Length; i++)
        {
            var s = Styles[i];
            if (Near(Settings.Thickness.Value, s.Thickness) && Near(Settings.VolumeScale.Value, s.Amount) &&
                Near(Settings.SpreadDepth.Value, s.Pool) && Near(Settings.DryingSpeed.Value, s.Drying) &&
                Near(Settings.Gravity.Value, s.Gravity) && Near(Settings.SplatterVariation.Value, s.Splatter) &&
                Near(Settings.Shine.Value, s.Shine) && Near(Settings.PoolTendrils.Value, s.Tendrils) &&
                Near(Settings.ClotSkin.Value, s.Skin))
                return i;
        }
        return Styles.Length;                                // Custom
    }

    private static void StyleRow(LabHUD hud, Rect body)
    {
        int at = CurrentStyle();
        string shown = at < Styles.Length ? Styles[at].Name : "Custom";
        float nv = hud.SliderRow(body, "Blood style", at, 0f, Styles.Length, shown, "A starting point; the sliders below fine-tune it");
        if (float.IsNaN(nv)) return;
        int ni = Math.Clamp((int)MathF.Round(nv), 0, Styles.Length);
        if (ni == at || ni == Styles.Length) return;        // "Custom" keeps what is set
        var s = Styles[ni];
        Set(Settings.Thickness, s.Thickness);
        Set(Settings.VolumeScale, s.Amount);
        Set(Settings.SpreadDepth, s.Pool);
        Set(Settings.DryingSpeed, s.Drying);
        Set(Settings.Gravity, s.Gravity);
        Set(Settings.SplatterVariation, s.Splatter);
        Set(Settings.Shine, s.Shine);
        Set(Settings.PoolTendrils, s.Tendrils);
        Set(Settings.ClotSkin, s.Skin);
    }
}
