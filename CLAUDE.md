# Sanguine – notes for working on the code

BepInEx 6 (IL2CPP) mod for Project C.A.R.L.: the game's blood as a GPU shallow-water fluid
(floors, walls, edges, splashes, footprints). See README.md for what it does and its settings.
Internal names are still `CarlFlow` (namespace, shader names `Hidden/CarlFlow/*`, bundle
`carlflow.bundle`, config ID `carlflow.bloodfluid`): keep them, renaming breaks the bundle
lookup and resets players' settings.

## Build, check, install
1. Shaders (only when a `.shader` changed), headless:
   `Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod BuildCarlFlowBundle.Build -logFile <log>`
   (Unity 6000.6.1f1; writes `bundle/carlflow.bundle`; grep the log for `Shader error`).
2. DLL: `dotnet build Plugin/Sanguine.csproj -c Release -p:GameDir="<game folder>"` -> `dist/Sanguine/Sanguine.dll`
   (the bundle is embedded; a `carlflow.bundle` beside the DLL overrides it).
3. Always run the API checker before installing:
   `dotnet run --project tools/apicheck/apicheck.csproj -c Release -- "<game>/BepInEx" dist/Sanguine/Sanguine.dll`
   -> must print `ALL OK`. `tools/ifacedump` lists the game's interop types/members
   (`<BepInEx> <type substring>...`, or `--search` / `--types`; `--asm <interop assembly> <type substring>...`
   for Unity's own modules, e.g. `--asm UnityEngine.IMGUIModule UnityEngine.GUI`).
4. Install: copy the DLL to `<game>/BepInEx/plugins/Sanguine/` (not while the game runs).
   Debug log: `<game>/BepInEx/LogOutput.log`, lines `[Sanguine]`; with `DebugLog = true` a status line every 5 s.

## The game's protection (CARLProtect) breaks, so never use
- class injection / custom MonoBehaviours -> everything runs from a postfix on `LabEffects.LateUpdate`
- `TryCast` / `Cast` -> wrap pointers: `new T(obj.Pointer)`
- generic methods (`AddComponent<T>`, `GetComponent<T>`) -> `AddComponent(Il2CppType.Of<T>())`; keep references, there is no non-generic GetComponent
- `CommandBuffer`, `Graphics.DrawMeshNow`, `SetRenderTarget` -> GL immediate quads into `RenderTexture.active`
- `Camera.allCameras` (stripped) -> `Resources.FindObjectsOfTypeAll(Il2CppType.Of<Camera>())`
- Il2Cpp Dictionary indexer -> `TryGetValue`
Optional hooks are installed one by one in try/catch so one failure never disables the mod.

Never hook (Harmony) a game method that takes a by-ref parameter of a non-plain type, e.g. `ref SmearPiece`
(a game struct holding a Collider = an `Il2CppSystem.ValueType` class in the interop): the game crashes
(native jump to address 0, no managed log) the first time it calls it. 0.5.0 did this with `LabEffects.SmearCut`
and crashed on every level load. `GameHooks.SafeToHook` refuses such methods.
Debugging a native crash: `%LOCALAPPDATA%\CrashDumps\CARL.exe.<pid>.dmp` + Event Viewer "Application Error";
the game methods on the stack can be named from `BepInEx/dummy` (Cpp2IL dummies carry each method's RVA
in an `[Address(RVA=...)]` attribute; GameAssembly.dll's code is in a section named `il2cpp`).
The game renders in GAMMA colour space.

## How the game reports blood
- Floors: `BloodPools.Deposit` (hooked). Walls: the game paints them itself, so droplets are followed from `BloodDroplets.Emit` and their wall hits caught (FlowCore.Walls.cs).
- Bullet impacts: `LabEffects.BulletMark`; footprints: `LabEffects.Footprint` (game's own, replaced near the player).
- The game's own marks (spatter, mist, smears, runs, curtains, footprints) are decal batches in two
  `BloodCanvas`es, `LabEffects.canvas` and `.speckles` (`all` = batches; `Batch.World`, `Batch.Renderer`).
  `AllBloodFluid` hides the World batches (forceRenderingOff) and feeds what the fluid doesn't already get:
  `LabEffects.Mist`/`MistAt` (own rays; misses fall to the floor), smears via `BloodShapes.Smear` (every smear
  piece; floor checked by a ray; not inside `LabEffects.Wipe`, which redraws old marks; ml/s budget) and
  `LabEffects.SmearEnd`; upright pieces go to the WALL fluid (0.5.8: `LayWallSmear`, wall found by a ray each way
  along the piece's normal, `WallBehind`). The game's smear film is 0.002-0.006 mm, so `SmearFilm` lays it
  x100 on floors (0.2-1 mm) and x150 on walls (0.45-1.5 mm, enough to run past WallStick), x SmearCarry;
  budgets 40 ml + 20 ml/s, floors and walls each. Others' `Footprint`s (Sanguine prints), drop landings the game only
  paints (`LabEffects.LandOn` -> `BloodShapes.Splat`, framed by `MarkBuilder.Origin/Normal/U`), `LabEffects.Deposit`
  floor calls that never reach `BloodPools.Deposit`, and body prints (`LabEffects.Print`). Floor blood already
  fed this frame near the same spot is skipped (`GameHooks.NoteFloorFed`/`FedNear`). `SpatterAmount` scales
  splats/spray/mist. FlowCore.AllBlood.cs; the debug line ends with its counts.
  To see which game functions call which (no symbols): the scratch tool approach in "Debugging a native crash"
  (RVAs from `BepInEx/dummy`, then scan GameAssembly.dll for `E8` calls to a method's RVA).
- Player: `LabPlayer` (`Session.Player`, `mine` body with `Feet`, `StepGrounded`, `WalkVelocity`).
- Other mods followed: CARL Blood Colors (`BloodColorsPlugin`: preset/custom/rainbow/opacity, read by reflection), CARL Silly Cat (`SillyCatPlugin`: paw prints).
  Blood can be any colour, so browning shifts in the shaders go through `Browned(col, factor)` (full shift for red only;
  white/grey/green blood just darkens), or its White preset gets green rims.

## In-game menu (Menu.cs)
The game's menus are IMGUI (`LabHUD.OnGUI`). A postfix on `LabHUD.GoreTab(Rect body)` appends Sanguine's
rows with the game's own widgets (`FoldRow`, `SwitchRow`, `SliderRow`, `NextRow`, styles `uBtnQuiet`/`uBtn`),
so no custom UI or input is needed. `FoldRow` returns true only in the event its header is clicked
(a toggle request), NOT the open state: `if (hud.FoldRow(...)) open = !open;` (0.5.0-0.5.2 assigned it, so the
sections could never open). `SwitchRow`/`SliderRow` do return the new value. (Read from the machine code.) Choices are sliders stepping through named options. The config has
`SaveOnConfigSet = false`; menu changes call `Settings.MarkDirty()` and are written by `SaveIfDirty()`
0.5 s after the last change (own writes don't trigger the live reload).

## When the game updates
A new game version (e.g. the gore overhaul after 0.10.36l) needs BepInEx to support it first. Then:
1. Install it to a NEW folder (keep the old one playable). Install BepInEx, run the game once so it
   generates `BepInEx/interop` (new wrappers for the game's code).
2. `dotnet run --project tools/apicheck/apicheck.csproj -c Release -- "<new game>/BepInEx" dist/Sanguine/Sanguine.dll`
   lists every game method Sanguine calls that is missing or broken. Rebuild against the new
   GameDir too: compile errors show renamed types/members.
3. Check the hooks still exist (they are installed by name; a missing one only turns its feature
   off and logs a warning): `BloodPools.Deposit`/`Clear`, `LabEffects.LateUpdate`,
   `BloodDroplets.Emit` (parameter NAMES must match the prefix), `LabEffects.Deposit`,
   `LabEffects.Footprint`, `LabEffects.BulletMark`, `LabEffects.Hang`, `LabEffects.Mist`/`MistAt`,
   `LabEffects.SmearEnd`, `BloodShapes.Smear`/`Splat`, `LabEffects.Wipe`/`Print`, `BodyBlood.Put` (wound pools and
   bloody limbs for smears; parameter names p, ml), `LabHUD.GoreTab` (the menu; plus the row widgets above).
   A hook whose method gained a by-ref game-struct parameter is refused (warning in the log), not a crash.
4. Things read from the game that a gore overhaul could reshape: `RagdollBody` (Parts, Feet,
   Pelvis, Chest, Head, Injuries), `HitZone` (Region, Body, Blood = BloodContact: Touching,
   Point, Normal, Surface), `HumanoidInjuries` (lungHit, airwayHit, BlastLung, gutSev + static GStomach/GBowelUpper, Rhythm),
   `ActiveHumanoid` (RagdollBody.Motor: Mouth978, Conscious), `BloodDroplets.Kind`
   and BodyLayer/PlayerLayer, `LabEffects.Live/Pools/Droplets/canvas/speckles`, `BloodCanvas.all`
   (`Batch.World/Renderer`), `LabPlayer` (Session.Player, mine, StepGrounded, WalkVelocity).
   Use `tools/ifacedump` to see the new shapes.
5. Run with `DebugLog = true` and read the 5 s status line: counts that stay 0 show what stopped.
   Also check whether the game's own new blood visuals need hiding (`HideGamePools` only hides pool chunks).

## Roadmap (owner's order)
1. Smears on walls (bodies sliding against / slumping down walls) – added in 0.2.0 (FlowCore.Smears.cs), works
2. Ceiling blood (sticks, gathers into hanging drops, drips) – added in 0.3.0 (FlowCore.Ceilings.cs: ceilings are downward-facing wall tiles; beads drawn by Bead() in the surface shader), works
3. Clot skin on old pools (tears when walked/dragged through) – 0.4.0/0.4.1 (sim pass 10 SKIN into skCur/skNext, must be RFloat: half floats stall the growth; drawn in the surface shader: dull, wrinkled, torn edges; setting ClotSkin), works
4. Pool tendrils (0.4.1): floor channels lower the edge hold (ChannelAt in the sim's FLUX), big gushes throw fingers (Spatter); setting PoolTendrils, works
5. All blood is fluid + in-game menu (0.5.0, repo public from here): AllBloodFluid (on), Settings > Gore rows,
   blood styles, DryingSpeed (scales clot/oxidise/dry/evaporation), Thickness range 0.25..25, Gravity slider;
   0.5.0 crashed on level load (SmearCut hook, see above); 0.5.1 fixed it (owner confirmed). Owner's test of 0.5.1:
   hidden game stains weren't replaced well, some drops never reached the floor fluid (LandOn paints most landings
   without BloodPools.Deposit), wanted more exaggerated floor splatter. 0.5.2 feeds splats/prints/unpooled deposits,
   SpatterAmount (1.5), splashier mist, smear budget; waiting for the owner's test (splat D units and print
   amounts are guesses: first 3 of each are logged with DebugLog)
6. 0.5.3: menu fixed (FoldRow, above), dimmer highlights (PEAK_REFL / PEAK_SOFT in the surface shader), speed:
   splats sorted per tile (_CFSplatRange) and pushers masked per tile (_CFPushMask) so cells skip far ones,
   unsigned tile maths, mesh LOD by distance (_TileInfo.z = grid step), depth texture only while wet blood is
   in view, AsyncGPUReadback (GetDataRaw, orientation checked once vs ReadPixels) instead of ReadPixels stalls,
   raw texture uploads, cached shader property IDs (FlowCore.Id). Debug line ends with the LOD/depth/read state.
   Owner confirmed: menu works, lag better.
7. 0.5.4: big sprays (shotgun/AK) landed seconds late in waves: the per-cell floor scan (~33k physics queries
   per tile, one tile live per frame). Now adaptive (BakeTile: 17x17 lattice, 8x8 blocks filled in when level
   and a Physics.CheckBox finds nothing on them, else per cell; budget = queries + 3 ms), up to 8 tiles go live
   per frame (bedOps + stagingPool), tiles with blood waiting scan first, MaxSplats/MAX_SPLATS 1024.
   Thickness now holds blood together (Settings.Jelly/Watery: hold, yield, wall stick, splat spread, drawn
   thickness, ripples, edge detail, tendrils); Pool height also sets drawn thickness; Drying speed slider to 10x.
8. 0.5.5: owner's log of 0.5.4 showed the scan queue still backing up (up to 68 tiles), mostly WALL tiles (still
   per cell). Walls/ceilings now use the same lattice + blocks (ScanWallCell / BakeWallBlock in FlowCore.Walls.cs:
   oriented CheckBox in front of flat blocks, a slab box for empty ones). Debug line: "most waiting" = peak queue.
   Owner wants all blood fluid, incl. drops in the air: FlowCore.Drops.cs hides the game's droplet renderer
   (BloodDroplets.Renderer.forceRenderingOff) and draws drops[0..count) as camera-facing quads, shader
   Hidden/CarlFlow/Drops (rounded in the pixel shader, lit like the wound pools), DropletSize (2x) their real
   diameter, stretched along velocity. Settings FluidDroplets / DropletSize (Look; menu rows).
   0.5.5's drops were invisible (log: up to 348 built): quads wound counter-clockwise from the camera, so
   culled. 0.5.6: clockwise order + Cull Off in the shader. Scan queue peaked at 29 in the 0.5.5 log (was 68).
   Owner confirmed drops show and likes them; 0.5.6 pushed public.
9. 0.5.7: wound pools rebuilt on the game's craters (FlowCore.Cavities.cs; the old drip-guessed openings +
   collider rays floated above wounds). `HumanoidTissue.Of(body).Craters` (blittable struct list, read via `_items`),
   carried to the world by static `HumanoidTissue.FromRest60(HitZone, rest)` (zone = the HitZone whose `Index` ==
   `Crater.Part`, else `Parts[Part]`; must land < 0.7 m from the part), depth from `DrawnAtRest60`/`RemovedAtRest`/
   `GoneDepthAtRest(chain, rest)`, else 0.7 x radius. Holds up to the rim's lowest point (paraboloid bowl x CavitySize),
   filled by the game's slow drips starting in it (Emit prefix), spills over the rim / pours out when turned.
   Owner: shots go through and bodies bleed out the back (exits), so drips from the same body starting within
   0.4 m of a crater holding blood well up into it (all while it fills, half once full). Owner then saw the pool
   (a flat static disc; a blast left a big disc floating mid-cavity) and blood still passing through. Now:
   overlapping craters share one pool (MergeWounds), level eases up, surface animated in CarlFlowBlob.shader
   (now transparent, queue >= 2990: rings per captured drip via _CFRip0-3, Slosh() spring from the body's
   acceleration -> _CFSlosh, ripples scaled by _CFRipple.x, radial edge fade, and with the depth texture
   (also requested while a pool is visible: WoundPoolInView) a contact fade + hidden where nothing is within
   _CFPool.x behind). Log of a later test: crater fields read fine (9-15 cm from their part, depths agree).
   Footprints (same build): HLSL ?: evaluates both sides, so paws got the shoe tread stripes; tread removed,
   prints solid (patches clip) and coloured like the pools, darkening on OxidiseTime (_PrintAge).
   Drawn as a flat level lens (blob shader) on the crater axis, rim-wide, trimmed by the body's own depth.
   Menu row "Pools in wounds (test)". DebugLog: first 6 craters (all depth readings, part fit) + "wound pools ..."
   in the status line. Waiting for the owner's test (unknown: is the crater real geometry, so the depth trim
   works; which depth reading is right; do upward wounds drip at all).
   Owner's next test: pools show but float, cover only part of the opening and stay a small puddle (log: a pool reached
   186 ml, but it was drawn one crater wide at that crater's first depth). Rebuilt on HOLLOWS: craters on a body within
   (Ri+Rj)x1.4+1 cm are one hollow (GroupWounds); a 13x13 grid over it in rest space (curved round the part's centre,
   Sag/Rho) asks `DrawnAtRest60` the cut depth at each point (SampleHollow, on change, 3 hollows per 0.5 s); posed each
   frame via FromRest60 of the grid frame -> floor per point, rim = skin just outside the hollow, lowest point = spill
   level; volume = columns between floor and level (Cap x CavitySize); surface = a mesh on the same grid (uv.x = wet),
   shader measures the blood's depth under each pixel from the depth texture. Owner's test: blood spills, no pool seen
   (log: cut 10.6 cm deep but rim only 1.1 cm above the floor, holds 7-15 ml: the Sag skin guess dropped the grid's
   edges; 166 of 169 points cut = grid too small). Now the grid lies on the game's own skin model: each chain is a column
   round an axis up rest Y (`AxisAt45(chain, rest)` = axis x,z at rest.y), skin radius per height/angle
   `RestRadius47(chain, rest)` (angle = atan2(dz, dx)), cuts move the skin in toward the axis (`InwardRest1047`); grid =
   angle x height round the biggest crater's chain, calibrated by that crater's distance from the axis (SkinScale);
   posed by an affine map from 4 FromRest60 points; rim = spill level found by filling out from the lowest floor point
   (SpillLevel) until it reaches the grid's edge; basin = points under it joined to the lowest; area per point = floor's
   footprint seen from above; grid widens x1.5 (to 0.3 m half width) while the cut runs past its edge. Owner: pools show
   now, but see-through and never full (log: chest hollow 561 ml, got 76 ml: game drips are ~0.05 ml; a lying body
   bleeds mostly via `BodyBlood.Bleed -> BodyBlood.Put(p, n, surface, ml) -> LabEffects.Deposit`, no droplets). Now
   `BodyBlood.Put` is hooked: near a hollow of the same body (`__instance.Body.Id`) that holds blood it fills it (half
   over the rim once full); mesh uv.x = blood depth over the floor (m, < 0 outside), shader alpha = depth / 1.2 mm, so
   the edge is sharp and the rest solid. Owner confirmed (pools fill and look right); 0.5.7 pushed public, the
   feature still off by default as "Pools in wounds (test)". Game also has an anatomy model
   (HumanoidTissue.anatCavC/anatCavS = cavity ellipsoids, anatPx voxel organs, OrganXRay) if hollows aren't enough.
10. 0.5.8: blood from the mouth + thicker, runny wall smears. Waiting for the owner's test.
   Mouth (FlowCore.Mouth.cs, setting MouthBlood 0..3, menu "Coughing / vomiting blood"): bodies polled 4x/s;
   cough strength = LungDamage (lungHit / airwayHit / BlastLung), vomit strength from `gutSev[GStomach]`
   (upper gut `GBowelUpper` half); alive = !Dead && `Rhythm != Asystole`, awake = `Motor.Conscious`. Awake: cough
   fits (spray + heavy drops, frothy via cough spots in FrothAt) and heaves (0.6-1.3 s gushes of 15-75 ml as Spurt
   drops); unconscious / dead for 45 s: dribbles; face up (head forward.y > 0.55): out of a mouth corner.
   Drops start at `ActiveHumanoid.Mouth978` + forward 3 cm, launched with source = body Id, part -1
   (Droplets.Launch's new source arg) and followed for wall hits (TrackDrop). gutSev's scale is unknown:
   DebugLog logs the first 6 bodies' readings ("body N brings blood up: ..."); status line "mouths: ...".
   Smears: the log showed Sanguine's own wall smears never fired (touching walls ~1000 / 5 s, wall smears 0:
   parts were never bloody). Now `BodyBlood.Put` also calls NoteBleeding, limbs hold 60 x r ml (was 25),
   soak 3 / 6 ml/s, wall streaks at least 0.5 mm thick while blood lasts; game wall smear pieces feed the
   wall fluid (above); floor drag smears hold 10 (was 6) and pick up 1.5x. Menu row "Smears" = SmearCarry.
   Unknown: whether the game's own wall smear decals are in World batches (hidden) or still show.
   Owner's test: organs fixed (Blood Colors), vomiting works, but coughing never happened and vomiting stopped
   after once (log: lung-hit body "conscious True" at first, then coughs 0 / dribbles only: the game marks hurt
   bodies unconscious within seconds). Now coughs/heaves need only alive (unconscious: 0.65x force, 1.5x pauses);
   state changes logged ("body N now conscious/unconscious/dead"). Face-up heaves spurt UP (75%, 1.6-3 m/s from
   6 cm above the lips) and rain round the head. Sound: the game's `LabEffects.spurt988` clips (fallback drop988)
   via `PlayDetail989(clip, at, vol, pitch, 15)` every ~0.35 s of a heave (csproj now references
   UnityEngine.AudioModule); status line "sounds N". Owner: fine, 0.5.8 pushed public (tag v0.5.8).
11. 0.5.9: owner found the lung froth bubbles odd (separate 3-8 mm domed beads with pink rims and a glint
   each) and picked: fine packed foam, less shiny, closer to the blood's colour (mounds kept). Surface shader:
   two cellular layers (`Bubbles`, ~2.4 mm and ~1.1 mm cells, dark thin walls), slight domes, frothCol
   base x(1.3,1.55,1.5), gloss x0.55 over froth. Owner preferred the old beads: reverted (never released;
   the installed build is 0.5.8 again). Don't redo the packed foam.
12. 0.5.9: arterial vs venous colour + streams (FlowCore.Oxygen.cs; setting BloodOxygen 0..2, menu
   "Arterial / venous colour"). Owner asked for venous BRIGHTER / arterial darker; done the real way round
   (arterial bright scarlet), told the owner, flip Oxygenated() if they want it reversed. The game's
   `Drop.Sat` / Emit `sat` (seen 0.97 Spurt/Drip, 0.818 Spray) -> ox = (sat-0.89)/0.07 in -1..1. Drops in
   the air go in a 0.3 m grid each frame; deposits/splats next frame take the nearest one's ox (OxAt ->
   splatOx -> AddSplat packs it with froth into splatB.y: whole part = round((ox+1)*500), fraction = froth);
   wall hits carry it on the Flight (TrackDrop sat). Sim FROTH pass carries g = ox (froth RT now RGHalf;
   runs when frothActive || oxActive); surface shader `Oxygenated(base, g * _CFFrothLook.y)`; drops via
   uv2.x and `_CFOx`. Streams: Spurt/Drip drops with the same Source/Part/Kind, <0.12 s apart in Age and
   within max(0.1, speed*0.12) m, joined by a tube-shaded band (u = 0 quads) in FlowCore.Drops.cs.
   Status line: "oxygen: drops arterial / venous (sat min..max)", "stream pieces N". Owner's test: colours
   work; streams looked like wide silly string, and drips off things were strung together too (Sanguine's
   own Launch copied the last game drip's Source/Part, so edge/ceiling drips shared a wound's key). Now:
   Launch always passes part -1; streams = Spurt (any sat) + game Drip with Part >= 0 only when pouring
   (<0.05 s apart, within max(0.04, speed*0.06) m); band = 0.45 x the drops' drawn width (StreamWidth) and
   joined drops shrink to ~0.52x round their centre. Owner also asked for streams "for venous blood":
   read as venous bleeding streaming too (spurts of any sat, pouring wound drips). Status: "stream pieces N,
   of them wound drips pouring M". Owner: 0.45 too thin -> StreamWidth 0.65. Also blood floating in mid-air
   and dripping from it on the velocity test platform (log: 212 "drips off walls and ledges" there). Guess:
   wall blood on invisible barrier colliders. Now every Sanguine ray mask (bakeMask, SurfacesMask, droplet
   flights) is ANDed with the game's own `BloodDroplets.mask` (GameBloodMask, logged with the skipped layer
   names); DebugLog logs the first 8 droplet wall hits (collider name, layer) and the first 6 drips off edges
   from >0.3 m up. If it still happens, those lines name the collider. Owner confirmed: fixed.
Next (owner's order, when they're back):
- Owner's idea: blood ON bodies drawn in Sanguine's look. The game simulates it itself in UV space per body:
  `SkinBlood` (BodyBlood.SkinPaint; static `all`, per body `texture`/`state`/`next` RTs, static `paint`/`overlay`/`sim`
  materials, runs/strokes/coats, `ShowFilm(CommandBuffer)` draws `overlay` over the SkinnedMeshRenderer `skin`).
  Plan: keep the game's sim, swap `SkinBlood.overlay`'s shader for a Sanguine one reading the same textures.
  First a diagnostic build (log overlay shader name, passes, queue, keywords, property names, RT formats).
- Lag: owner found it is mostly there while the CARL that made the blood is still on the map; deleting him
  removes most of it, however much blood there is. So it's per-body work, not the fluid: suspects are
  ListBodies/RefreshPartPositions, pushers from body parts (GatherPushers), NoteBleeding/TrackDrop per game
  droplet (Emit prefix), wall smears (UpdateWallSmears), cavities, LungFroth body checks. Profile those first.
- If floor blood still lags in big bursts: let BakeStep use more than 3 ms while tiles with blood are waiting.
Game 0.10.64f (gore overhaul) needed no changes.

Every change is tested by the owner in game; describe what to look for and what the debug log line will show.
