# Sanguine – notes for working on the code

BepInEx 6 (IL2CPP) mod for Project C.A.R.L.: the game's blood as a GPU shallow-water fluid
(floors, walls, edges, splashes, footprints). See README.md for what it does and its settings.
Internal names are still `CarlFlow` (namespace, shader names `Hidden/CarlFlow/*`, bundle
`carlflow.bundle`, config ID `carlflow.bloodfluid`): keep them, renaming breaks the bundle
lookup and resets players' settings.

## Build, check, install
1. Shaders (only when a `.shader` changed), headless:
   `Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod BuildCarlFlowBundle.Build -logFile <log>`
   (Unity 6000.6.1f1; writes `bundle/carlflow.bundle`; grep the log for `Shader error`). From PowerShell end it with `| Out-Null`
   (or `Start-Process -Wait`; a bare `&` returns at once and the next step bakes in the old bundle); the wound shaders take ~10-15 min to compile.
2. DLL: `dotnet build Plugin/Sanguine.csproj -c Release -p:GameDir="<game folder>"` -> `dist/Sanguine/Sanguine.dll`
   (the bundle is embedded; a `carlflow.bundle` beside the DLL overrides it).
3. Always run the API checker before installing:
   `dotnet run --project tools/apicheck/apicheck.csproj -c Release -- "<game>/BepInEx" dist/Sanguine/Sanguine.dll`
   -> must print `ALL OK` (since 168 `GONE from this game` = a call this version no longer has counts as broken; `UNRESOLVED ... ArgumentException` is fine). `tools/ifacedump` lists the game's interop types/members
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
- Old blood (for CARL Fester, rotting bodies): drop sat <= -2 (a mark no bleeding has; Fester sends -3; a plain sat < 0.8
  was tried first, but a Carl bleeding out has that too and bled brown) = ox -2 (OxOfSat; packed as round((ox + 2) x 500),
  sim clamps -2..1); `Oxygenated(col, ox, k)` in the surface and drops shaders turns ox < -1 dark brown (red:
  c.r x (0.46, 0.27, 0.11); not scaled by BloodOxygen, but needs it on). Status "oxygen: drops arterial / venous / old".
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
   `LabEffects.Footprint`, `LabEffects.BulletMark`, `LabEffects.Explosion` (param `at`), `LabEffects.Hang`, `LabEffects.Mist`/`MistAt`,
   `LabEffects.SmearEnd`, `BloodShapes.Smear`/`Splat`, `LabEffects.Wipe`/`Print`, `BloodContact.Record` (postfix, param `enter`; body slams), `HumanoidInjuries.Stab` (a blade going in: not a bullet), `HumanoidInjuries.SkullBlow960` (postfix; names lostJ, site, broughtJ; heads), `BodyBlood.Put` (wound pools and
   bloody limbs for smears; parameter names p, ml), `LabHUD.GoreTab` (the menu; plus the row widgets above), the mop's `LabPlayer` input methods (item 22 below) and
   `LabPlayer.FpArmsPose`/`FpHandWant` (param names h, c, r).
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
   from >0.3 m up. If it still happens, those lines name the collider. Owner confirmed: fixed (log: game blood
   mask 0x00006101 skips TransparentFX, Ignore Raycast, Water, UI). 0.5.9 pushed (tag v0.5.9).
13. After 0.5.9 (unreleased): drops falling from high up burst (FallSplash in FlowCore.cs: spines, satellites,
   fine droplets thrown back up; k = (speed-2)/3, 0..1.5). Landing speed = ImpactAt(p): the droplet grid in
   FlowCore.Oxygen.cs now holds every airborne drop with its speed (oxSpeed), last frame's nearest drop within
   0.03 + speed x 0.05 m and not below the landing. Used by Spatter (deposits) and LayGameSplat (painted
   landings). Status "drops landing hard N". Head shots showed a big drop for a second: Kind.Puff (mist puffs)
   are no longer drawn as beads, beads capped at 25 mm (MaxDrawnDrop); DebugLog logs the first 6 big/puff
   drops ("big game droplet ..."). Waiting for the owner's test.
14. 0.6.0 (unreleased, version bumped): performance for lower-end PCs. FlowCore.Perf.cs times each part of Tick
   (Lap(Sec.X)) and the droplet / deposit hooks; status line ends "cpu: Sanguine A ms a frame (worst B), game frames
   C ms (worst D); most: <top 6 parts>; droplet hook ..., deposit hook ...". GPU time isn't in it. Fixes made before
   any numbers: GatherPushers re-checks tiles with nothing movable over them every 3-5 frames (Tile.PushQuietUntil),
   caches what each collider is (colKind, cleared every 10 s), OverlapBoxNonAlloc into a 256 buffer (falls back to
   OverlapBox), ClosestPoint only for moving things; ListBodies uses FindObjectsByType(Type, Exclude, None) (the
   2-arg overload is stripped) instead of FindObjectsOfTypeAll; TrackDrop skips slow straight-down drips (status
   "slow drips not followed N"); wall smears look at clean parts off walls every 4th frame. Next: read the owner's
   cpu line and go after the biggest part; if Sanguine's ms are small next to the frame time, the lag is the GPU or
   the game's own per-body work (its skin-blood sim and tessellated wounds, see above).
   Owner: lag better, but bad on the modded pc_construction map. Its log: Sanguine 4-8 ms of 15-38 ms frames, 256
   tiles (atlas full); "objects pushing blood" 2.2-3.2 ms, floor scans 0.6-2.9 ms (half the blocks cell by cell:
   cluttered floors), flying drops drawn 0.5-1 ms even with few drops. On normal maps Sanguine is 0.1-1.3 ms.
15. 0.6.1 (unreleased): pushers: overlap results read as raw pointers (RawElement, checked once against the indexer),
   so scenery never gets a wrapper; movable colliders remembered across frames (seenAt: position, contact, time), so a
   tile whose movables all lie still goes quiet 3-5 frames like an empty one; status "pusher checks a frame: N tiles,
   M colliders (K movable)". Drops mesh: only quads used last frame are collapsed (dropsInMesh), and it shrinks back
   3 s after a big spray. Floor scans: 1 ms a frame when no blood waits on any queued tile (3 ms when it does).
   Streams: a melee neck slit spurts from several points, and joining the next drop by age zigzagged between them;
   now each drop joins the older drop ahead of it along their mean velocity (sideways off it < 4 mm + 0.35 x along,
   cheapest side + 0.25 x along, each drop continued by at most one: HasUp).
   Basins (FlowCore.Basins.cs, setting BasinFill 30x, menu "Tubs and sinks fill"; owner asked for the map's bathtub to
   fill): Route() offers floor blood to BasinTake first. Probe (max 3 a frame; misses remembered per 0.3 m cell): 8
   rays at +4 cm all hit within 1.8 m, < 2.3 m across, >= 5 of 8 sides low (horizontal rays stepping up 6 cm until
   they pass over or jump > 11 cm further, else the hit collider's bounds < 1 m tall), rim >= 6 cm up; then a grid
   (<= 5 cm) of down rays from rim + 15 cm, flood from the landing point under the rim; reaching the grid edge = not
   closed. Holds ml x VolumeScale x BasinFill; level by bisection; drawn with the wound pools' blob shader
   (ripples, depth-texture edges); full: pours real ml x4 onto the floor past the lowest side. DebugLog: "basin found
   ..." and the first 10 "not a basin at ...: why" (only for places with >= 6 sides closed); status "basins ...".
   Owner: tubs didn't really work, parked (only one map has a tub). Now a test option, off by default: config key
   BasinFillTest (renamed so the 30x already in owners' configs is dropped), menu "Tubs and sinks fill (test)".
16. 0.6.1: the mop (FlowCore.Mop.cs, shader Hidden/CarlFlow/Mop = CarlFlowMop.shader in the bundle; owner's idea, owner
   picked: a visible mop, soaks up then smears when full). Keys through the game's own controls
   (`LabControls.KeyDown(KeyCode)`, ignored while `Typing975`/`Capturing` or `session.InMenu`/`Paused`); settings MopKey
   (M) / MopWringKey (N), menu choice rows (letters, Mouse4/5, Off). Head on the floor where the camera looks within
   1.15 m of a hand point (cam + right .22 - up .30 + fwd .30); looking ahead: floor as far out as it reaches; looking
   up: held up. Soaking = negative splats along the head's path (MopSplat, sigma 7 cm), marked in splatB.y as 2500 +
   scrub; CarlFlowSim's SplatAmount returns that scrub x gaussian and the SIM pass multiplies the stain by 1 - scrub.
   Gain estimated from the coarse wetness map (WetAt) less a per-block tally (mopTaken, cleared once a map asked
   for after it arrives: coverageAskedFrame). Capacity 150 ml; > 55 % soaked: smears 3 streaks (SmearLine), x
   SmearCarry; lifted: drips (Droplets.Launch Drip); swung > 2.2 m/s: flings Spray drops; wring: lifts 30 cm,
   twists, pours as Spurt drops over 1.4 s. Also a pusher (first in the list). Drawn as camera-facing ribbons: handle,
   clamp, 24 strands x 4 segments with lagging tips; strands go red from the tips (_MopBlood), keep a stain
   (_MopStain). Status "mop ...: holds, soaked up, smeared, dripped/flung, wrung out, scrub splats"; perf section
   "mop". Owner's test: works; M opens the game's medical menu (defaults now Z and ` (backtick); the owner's own config
   has Z / O), flung too much mess while moving about, too short (had to crouch), too small, held too little, the
   weapon still showed. Now: reach 2.1 m, handle runs 0.2 m past the hand, head ~1.5x (28 strands 26-34 cm, spread
   13-24 cm, sigma 11 cm), holds 600 ml; drips only past 30 % soaked; flings only when lifted and swung > 3.5 m/s
   relative to the hand (mopHandVel), so walking doesn't fling. Weapon: its renderers (`LabPlayer.weaponRenderers`)
   forceRenderingOff while the mop is out (restored after), and a prefix on `LabPlayer.WeaponInput` skips it
   (GameHooks.WeaponInputPrefix, MopHoldsHands): no firing / switching. Owner picked "scrub strokes": left mouse
   (LabControls.KeyHeld(Mouse0)) held on a floor pushes/pulls the head 0.32 m at 1.4 Hz along the view and sweeps
   0.26 m at 0.7 Hz sideways round the aim point. Status adds "weapon held off while out / NOT held off (hook
   missing), weapon parts hidden N". Owner's test: weapon AND player body still drawn although the log said hook in and
   10 weapon parts hidden). Cause (owner): CARL Silly Cat (plugins/CARLSillyCat, source there) sets forceRenderingOff /
   enabled on its cat model, first-person body, glasses, root-level "Silly Cat weapon arms" and the stock weapon hands
   in Camera.FireOnPreCull/PreRender postfixes, every camera; it sets their layers only when it builds them. A first
   try culled the player's own layers (shared layers were kept, so it missed them). Now MopCullPlayer/MopMoveRenderers:
   every renderer of weaponRenderers / under Weapon (weapon), named "Silly Cat..." itself or its parent (cat), or under
   player / mine (player) is moved (its GameObject, unless it has a collider) to the highest layer >= 8 nothing else
   is drawn on (unnamed first), rescanned every 1.5 s, and that layer is taken out of every enabled camera's
   cullingMask; all restored when put away. DebugLog: "mop hides the player on layer N: player a, weapon b, Silly Cat
   c renderers moved, d kept (they have a collider)"; status "renderers moved out of view: ...". Owner: worked, but wants
   the arms and player model (cat) kept in view: now only weapon renderers (not Silly Cat's) are moved.
   Owner then called the mod done and picked two more of my ideas (also 0.6.1):
17. Luminol (FlowCore.Luminol.cs; LuminolKey J held, LuminolGlow 1, menu "Luminol spray (hold)" / "Luminol glow"):
   sim pass 11 TRACE max-blends (BlendOp Max) (h + stain) x 1000 = mm into traceRT (RHalf, one target, cleared only when
   a tile is reused), once per frame with sim steps, so the mop's scrub doesn't erase it. Spray: 2 rays a 0.05 s in a
   ~9 degree cone (SurfacesMask, 5 m), spots (xyz, time) >= 0.15 m apart, max 128, in a 128x1 texture _CFLumiSpots;
   _CFLumi = (count, now, glow, 30 s); box _CFLumiMin/Max. Surface shader: LuminolAt (gaussian sigma 16 cm, fades in
   0.5 s, out over 10 s after 30) x trace/0.03 mm, only where the trace is non-zero; grainy blue Emission; with no
   blood showing it draws glow alone (albedo 0, alpha = glow). Status "luminol: sprayed N spots, M glowing".
   Owner's idea: luminol still finds blood after the game's clear-blood key. BloodPools.Clear now runs ClearBlood
   (fluid RTs, splats, drains, prints, basins etc. cleared; tiles, beds, views and traceRT kept), unless the player
   object differs from the one the tiles were made under (tilesPlayer; then ClearAll as before). A new LabEffects
   (level load) still runs ClearAll. SceneManager's GetActiveScene().handle/name/buildIndex are stripped: don't use.
   Status "(blood cleared keeping tiles Nx)".
   Owner: 256 patches hold too little. A 4096 atlas would be ~2 GB of fluid RTs, so instead GHOST patches
   (FlowCore.Ghosts.cs, shader Hidden/CarlFlow/Ghost = CarlFlowGhost.shader): Release() (a full atlas recycling its
   oldest-dry tile) first copies the tile's trace (sim pass 12 COPYRECT, _CFSrc/_CFSrcRect) into ghostTraceRT
   (RHalf, 4096 px = 1024 slots at TileRes 128, ~32 MB) and keeps a 17x17 mesh of its surface (Off heights;
   uv2.x = 0 over gaps / beside > 6 cm steps -> clipped), placed like the tile's view. Ghosts draw only the glow and
   are SetActive only while luminol spots exist and their box meets the spots' box (ShowGhosts). Full: the oldest
   ghost is reused. CreateTile/CreateWallTile -> GhostRevive: a ghost at the same place (floors same Ix/Iz, |dy| < 0.9;
   walls origin < 0.25 m, same facing) is copied back into traceRT after the new tile's clear (restoreOps,
   RunGhostRestores; its slot freed only then). ClearAll clears ghosts; ClearBlood keeps them.
   Status "ghost patches N/1024 (made, taken back, shown)".
18. Serum separation (SerumSeparation 1, menu "Serum round old pools"; _CFSerum = (strength, clot, 1.5 clot)): surface
   shader SerumAt: floors only, pixels outside or at the rim of a pool (c < 4 x edge) look 1.5 and 3 cells out
   (x 0.6 + 0.4 strength) for pool (show depth) whose age passed a clot; straw-yellow (pinker near the clot), glossy,
   alpha 0.5 outside the pool, mixed into the rim inside. Bare floor leaves after 5 looks. Visual only (no fluid).
   Owner: serum works. (0.6.1 pushed, tag v0.6.1: commit 765f0c3.)
19. 0.6.2: body slams (FlowCore.Slams.cs; FallSplatter 1, menu "Hard landings splatter"; owner: fall damage barely
   splattered, only a pool). Postfix on `BloodContact.Record(Collision c, bool enter)` (GameHooks.ContactRecordPostfix;
   Hook() now takes a null prefix): on enter with `Impact` and `ImpactSpeed` > 4.5 m/s queues (impactPoint,
   impactNormal, speed, body Rigidbody). UpdateSlams once a frame: hits within 0.7 m are one slam (max speed, part
   count), none again within 0.6 m for 0.4 s, the player's own (Rigidbody under player.mine) skipped. k = (speed -
   4.5) / 7 (0..1.3); ml = (8 + 70 k^1.5) x FallSplatter x (1 + 0.35 per extra part, <= 2x), <= 250. Floors: 35 % pool
   (sigma 7-15 cm), 30 % in 5-12 SmearLine streaks out to ~0.9 m; walls/ceilings: 55 % as Spurt drops slapped into the
   wall (TrackDrop); then 10-46 drops (Spray/Spurt) thrown out low and fast (80/s budget). Untested: ImpactSpeed's
   scale (DebugLog logs the first 8 "body slam at ..."; status "body slams N (hits over 4.5 m/s, fastest X m/s,
   drops thrown)"). If slams never fire, check "fastest": the threshold may need lowering.
   Owner's test: much better, but spines too straight (long even lines) and thrown drops flew far but left no blood.
   Now spines are 4 pieces whose heading drifts (bend + jitter), tapering in width (12 -> 5 mm) and blood (40/30/20/10 %),
   0.07-0.47 m long, with a drop at the tip and sometimes one past it. Thrown drops: PredictLanding steps each arc
   (40 ms, SurfacesMask rays, <= 1.6 s); a floor landing is queued (slamLandings) and laid by LandSlamDrops when it
   is due (Route + FallSplash if > 2.5 m/s), the drop itself launched with ~no blood; wall landings still go by
   TrackDrop. Status adds "landed on floors N". Owner: far too much from small falls: now from 5.5 m/s,
   k = (speed - 5.5) / 8, ml = (2 + 80 k^2) x FallSplatter x (1 + 0.25 per extra part, <= 1.6x), 1-10 spines,
   3-43 drops, 2-10 wall slaps. Owner: the game's metres look short (its 15 m drop is modest): now from 9.5 m/s
   (~5 m), k = (speed - 9.5) / 20 (0.4 at 15 m, 1 at ~45 m), ml = (1.5 + 70 k^2.2) x ..., spines 1 + 9 k^1.5,
   drops 2 + 38 k^1.5. Owner: perfect.
20. 0.6.2: VomitBlood toggle (a player wanted coughing only; menu switch "Vomiting blood", default on): off = no
   heaves in StepMouth, and gut-only bodies (Cough 0) don't dribble from the mouth.
   Owner: "it can't go up, only side to side": strokes now centre 0.36 m closer near full reach (the push forward was
   rejected there) and an off-reach stroke halves instead of being dropped; right mouse held lifts the head 0.4 m.
   After wringing it hovers 0.25 m for 1.5 s (mopHover) so it doesn't soak the wrung blood straight back up.
21. After 0.6.2: owner saw uncoloured game splatters with AllBloodFluid on (Blood Colors didn't tint them).
   Cause guessed: the game merges/reuses/rebuilds batch slots mid-list (not only appends), and those were hidden only by
   the 1 s sweep; non-World batches were all kept. Now each canvas's slots are compared as raw pointers every frame
   (RawSlot, checked once vs the indexer) and changed slots hidden at once; non-World batches are kept only under a body
   root (bodies' transform.root), others hidden. DebugLog: first 8 "hiding a game stain batch that isn't marked as on
   the level: ..."; status "game stain batches hidden N (+M off the level grid, kept on bodies K, slots rebuilt S)".
   If splatters still show, the game draws them some other way (WallPaint983B, Stain with a parent, MarkRenderers).
   Owner confirmed: fixed (pushed, untagged).
22. After 0.6.2: mop, a player's report: the gun still fired with the mop out, and the arms held nothing (only the
   weapon hidden). Call graph (scanner in the session scratchpad: dummy RVAs + E8 calls): `WeaponInput` is only the
   melee path (MeleeUpdate924); guns go `PlayInput -> GunInput / HandleTrigger -> Fire`. Now prefixes skip WeaponInput,
   FistInput, GunInput, WheelInput, BowInput993, StunInput1026, LaserInput1015, RopeInput, HandleTrigger, Fire,
   ChainsawInput1010, PortalFire1006 while the mop is out, for the local player only (`MopPlayerPtr`). Arms: the game's
   first-person arms (`LabPlayer.FirstPersonSkin`, which Silly Cat's cat arms reuse the bones of) are IK-posed in
   `FpArmsPose` from per-hand targets `FpHandWant(h, ref c, ref r, ref support)`; a postfix (only inside FpArmsPose,
   flag set by its prefix/postfix) carries the weapon's grip onto the handle (MopHand: the line from the hand nearer
   the eye to the other laid along the handle, nearer hand at the mop's hand point; one-handed: view forward). By-ref
   Vector3/Quaternion/bool are plain structs (SafeToHook allows them). FirstPersonSkin is never hidden with the weapon.
   DebugLog: first 4 "mop in hand h: weapon grip at ..."; status "weapon input held off by N of 12 hooks (trigger pulls
   blocked, shots), arms hold it (hand targets moved N)". Owner: works.
   Owner: the mop didn't clean footprints / paw prints (Sanguine's own CarlFlowPrint decals, not fluid). Now each print's
   place and _PrintInfo are kept (printAt/printInfo/printAgeOf/printOn); MopOnFloor calls MopWipePrints: prints within
   1.6 sigma + 10 cm of the head's path lose amount (_PrintInfo.z) at ~1.1/s still, up to ~5/s scrubbed, hidden below
   0.05; the mop takes 1.5 ml per unit. Status "prints wiped away N". Owner: works (pushed, untagged).
23. After 0.6.2: smears on ceilings (player report: couldn't smear blood on them). Every smear path dropped normals below -0.4. Now, with CeilingBlood on: limbs touching a ceiling (or found by an extra upward ray) smear into ceiling tiles (UpdateWallSmears); the game's QueueSmear / upright pieces on ceilings go to LayWallSmear; flat BloodShapes.Smear pieces with no floor under them look 6 cm up for a ceiling (LayGameSmear). Status: "of them ceilings N" (contacts), "on ceilings N" (game smears laid). Owner: works, but wall/ceiling smears were square and flat, not liquid. Causes: RouteWallStreak splatted only into its start tile (+ the one below), so streaks were cut square at tile edges (now into every side neighbour within 3 sigma); even bands never reached WallStick. Now LaySmearBand (FlowCore.Walls.cs; game smear pieces): 3-7 unevenly loaded streaks (heavy = narrow ridges), random start/end, 3 wandering pieces each fading 45/33/22 %, 40 % of the blood in beads (one at the stroke's end); limb smears: per-line weights (LineWeight) and a bead every ~8 cm. Waiting for the owner's test.
24. After 0.6.3 smears: portals (owner: pools didn't go through the game's portals, blood drew and smeared on them). FlowCore.Portals.cs: linked portals from Portals1006.All (Portal1006: Pos, Normal, Right, Up, HalfW/HalfH, Other, Linked, ToOther matrix, TurnToOther), up to 4. Opening = rounded oval (|u/HW|^4 + |v/HH|^4 < 1, within 8 cm of the face; shape is a guess, DebugLog logs the first 4 portals' sizes). PortalTake at the top of Route / RouteWall / RouteWallStreak / SmearLine: blood that would be laid on one goes through instead (PourMl); PlacePrint skips; followed droplets (TrackDrop) hitting one stop (the game moves its own droplets through: DropThrough1007). DrainPortal: a negative splat (-1 cm, mop packing 2500, no scrub) over the opening on every tile under it while wet, ml from the wetness map per reading; PourPortal: out of the other portal as Spurt drops (25-40/s, ToOther / TurnToOther, pushed out along its normal). Surface shader clips on portals (_CFPortals, _CFPortP/R/U0-3). Status "portals open N: blood sent through, drained off them, drops out the other side, followed drops left to the game, prints skipped". Owner's test: everything but draining worked, and blood floated at a portal's edge. Draining never ran: ReadCoverageNow passes askedFrame int.MaxValue, so "coverageAskedFrame > SunkFrame" stuck; now a counter (coverageReads). Opening is a rounded rectangle (corner radius = half the smaller half-size, + 3 cm margin; the oval left corners drawn over the portal picture), same test in the shader (_CFPortP.w = HW, R.w = HH, U.w = corner). DebugLog's portal line now lists its rim colliders (rimCols: name, layer, trigger, bounds) in case blood floats on them. Owner: works (pushed, untagged).
25. Old blood for CARL Fester (rotting bodies): drops with sat <= -2 are drawn dark brown in the air and the fluid (see
   'How the game reports blood' > Old blood). Owner: browner wanted (now c.r x (0.46, 0.27, 0.11)); a first try keyed it on
   sat < 0.8 and normal bleeding went brown (bleeding-out Carls reach that). Pushed with the portals, untagged.
   Then thinning pools went brown in patches: the FROTH pass divided the carried oxygen by the depth AFTER drying/draining,
   so a drying film's ox ran to the end of the range (unseen at -1, brown at -2). Now ox = carried / mixed liquid
   (old + in - out + added splats; removals keep the mix). Froth itself still divides by the new depth. Owner: fixed (pushed, untagged).
26. Blood limit (owner: a Carl bleeding all over the map, drops stopped leaving stains in places). Log: atlas full (256/256 tiles), 3343 recycled: a recycled tile's blood vanished, and AllocIndex refused (blood lost) while every tile had been wet within 5 s. Now ghosts keep showing a recycled tile's blood as a dried stain: ghost atlas RGHalf (r = luminol trace, g = show depth + residue in mm, sim pass 13 STAINOUT from showRT), shader Hidden/CarlFlow/Stain (CarlFlowStain.shader, Lambert alpha:fade, Geometry+19, dried colour as the surface shader's), ghosts always active with sharedMaterials stain / stain + glow / glow (ApplyGhostLook; Ghost.Stained off after the clear-blood key, ClearGhostStains); a tile made again there gets the stain back into sCur/sNext.y (pass 14 STAININ). Settings StainPatches (256 / 1024 / 4096, ghost atlas re-made at ClearAll) and the existing AtlasSize (64 / 256 / 1024 live tiles, restart), menu rows "Live blood patches" / "Old stains kept" (IntChoice). AllocIndex waits 1 s (was 5). SystemInfo.maxTextureSize is stripped: don't use. Status "ghost patches (old blood kept as stains) N/cap". Owner: better, but blood still cut off in a straight line at a tile edge: tiles count as wet (LastWet) while they hold ANY liquid (stats read), so with blood everywhere none was ever recycled and new tiles were refused. Now Tile.LastFed (AddSplat with amp > 0); AllocIndex takes the longest-dry tile (>= 1 s), else the one unfed >= 2 s with the best min(unfed, 60) + 2 x distance from viewCam, its liquid frozen into its ghost stain. Status "full atlas: wet tiles frozen into stains N, new tiles refused M". Owner: fixed.
27. Lag from bleeding streams: the log's "flying drops drawn" was 0.5-2.3 ms a frame. Every il2cpp array index (Il2CppStructArray
   indexer) costs native calls (object pointer, length), and each drop did ~21 (read + 4 vertices x 5 arrays). Now the drop mesh is
   built in managed arrays and copied in with one memcpy each (CopyIn; header = 4 pointers, checked once: RawArraysOk), and the
   game's drops are read straight from memory (rawDrops, checked once vs the indexer). DebugLog: "droplet mesh copied in one go",
   "game droplets read straight from memory" (else the old way). Use the same trick for any other hot loop over il2cpp arrays.
   Next suspects in the owner's log: "wound pools" 0.4-1.5 ms (test feature), "floor scans" spikes. Owner: solved the lag, steady 144 fps (the game's cap).
28. Orange squares/specks where streams hit a pool: ripple slopes (_CFWaveTex) were unclamped, a drop's one-cell hit made a
   near-vertical kink whose screen-space reflection mirrored the far orange floor marking. Surface shader: ripple slope held to
   0.45 (length of the wave gradient), and floor SSR rays must go up (R.y >= 0.03, was -0.2). Owner: fixed, but fast splatter (decapitation) still made
   WHITE squares: a fast splat's one-cell depth spike, its sides up to slope 2 (63 degrees) from SurfaceY, so grazing Fresnel
   reflection / glints flared. Now the whole surface slope (before froth / skin wrinkles) is held to 0.6 (~31 degrees).
   Owner's screenshot showed the real cause: the white patches were the streams' MIRROR IMAGE in the pool. The SSR found the
   drops in the camera's depth texture but the pools' GrabPass was taken before the drops drew (they were Geometry+22, pools
   +20), so it showed the floor behind the stream (white; orange where the floor stripe was). Now drops and mop draw just
   before the pools (renderQueue = pools' queue - 1 in DrawAfterGameBlood; shader Geometry+18) and have RenderType
   "CarlFlowDrop" so replacement depth(-normals) passes skip them. Owner: fixed (pushed).
29. Harder hits splash pools more (owner: by weapon and by fall height, and more than fine droplets). Splash() -> SplashK(at, k,
   drift, radius, wet, tile): k = -vel.y / 3.5 up to 4 (was 2) for things falling in; bullets k = 1.7 x sqrt(MuzzleEnergy /
   Pellets / 500 J) (player's `CurrentWeapon`, RangedWeaponDefinition; 0.8..4; DebugLog "gun X: muzzle energy ..."), explosions
   (new prefix on `LabEffects.Explosion(at, normal, grounded)`, GameHooks.Blasts): 13 spots within 1.1 m, k 5 / 4 / 2.8. Ring drops
   up to 4.5 + 2.5k mm (Spurt past 6 mm), up to 90; fingers from k 0.9: 3-5 Spurt beads in a line with their own Launch source
   (0x3C000000+), so AddStreams draws them as one jet (its sort now breaks same-age ties by position along velocity); streaks
   (SmearLine, 3 pieces + tip drop) from k 1.4. Everything capped by what the pool round it holds (60 %). FlyBudget 150, 90/s
   (was 60). Status "explosion splashes N, splash fingers N, hardest splash k". Owner: works (pushed).
30. Smear stains (owner: with AllBloodFluid the game's dry smear marks are gone and smears look worse). The game's marks
   share batch meshes (BloodCanvas.Batch per area, all kinds mixed), so smears can't be un-hidden alone. Now every floor
   game smear piece (LayGameSmear) also lays dried drag lines straight into the fluid's stain (LayDragMarks -> StainLine:
   splat kind 2000 in splatB.y, sim SplatAmount's `dried` out -> stain, capped at 0.6 mm; no liquid). Lines sit on a
   world lattice across the drag (spacing max(1.7 cells, 11 mm), weight/width hashed from the lattice number) so
   consecutive pieces continue the same lines; trimmed 1.2 sigma at each end so joins don't double up. Peak 0.28 mm x
   SmearStains x weight x game film (mm/0.004, 0.5..1.6), fainter at the band's edges. Not on a live tile yet: retried
   for 1.5 s (pendingMarks). Laid even when the smear ml budget is spent. Setting SmearStains (1, menu "Smear stains").
   Status "dried drag marks N, waited for the floor M, lost K". Owner: too dark and solid: peak cut to 0.07 mm.
   Owner: still not see-through (dried stain drew at ~0.92 alpha however thin). Surface shader: floor stain alpha x
   lerp(0.3, 1, (show stain - STAIN_EDGE) / 0.04 mm): faint marks ~30 %, built-up stain solid (also softens the edges
   of ordinary residue trails). Owner: looked watery (pale pink + see-through): thin floor stain now keeps the dark
   end's colour (sk >= 0.75 x thinness), min alpha 0.35. Owner: still not red enough (the dark end is brown: mauve
   over a light floor): thin floor stain now goes to base x 0.8 (a clean red, any blood colour), min alpha 0.45.
   Waiting for the owner's test.
31. Wall blood look (someone called it terrible; owner's screenshot: runs ~3 cm wide lumpy noodles with polka-dot beads).
   Cause: walls drew from the 3x3-blurred depth cut at 0.01 mm, so anything over a few tenths of a mm showed the blur's
   whole ~4-cell width. Surface shader WallShape (walls only): raw state depth/residue rebuilt with a 4x4 Catmull-Rom,
   cut at min(0.7 x the deepest of the 4 nearest cells, 0.2 mm) (residue 0.55 x, 0.04 mm) with a little noise: thin
   runs ~6 mm, heads 1-2 cm, residue trails ~1 cell. wet x 0 outside the liquid outline; rounded edge from the margin's
   screen-space gradient (k = WALL_THICK x depth / 0.06 mm). Owner: better, but blocky in places and bright red
   jelly-bean dots. The cut's reference (max of the 4 nearest cells) jumped cell to cell (steps, crescent slivers):
   now a 4x4 B-spline blur of the same fetches, x 1.0 (residue x 0.8). The interior-darkening rings fetch whole
   cells; at 0.4 mm on thin wall films that drew shaded rectangles: walls now saturate at 0.06 mm. Deep beads on
   walls darken like a film's middle (interior >= c / 0.4 mm). Owner: rectangles gone, but cubey / pixelated, worst
   from afar: one-cell runs drawn from RAW cells show the 8 mm grid. Now WallShape reads the blurred show texture
   (same Catmull-Rom vs B-spline cut, x 1.1, cap 0.1 mm; residue x 0.9, cap 0.02 mm): runs ~1-1.5 cm, smooth; and
   it eases back to the old soft outline where a cell is <= 2 px on screen (cellPx from fwidth). Owner: a lot better.
   Then (owner picked) body + patch-edge cut-offs. Body: walls brighten where the surface faces up (bead/run tops,
   rims; -dz x 2.5, +22 %) and darken where it faces down (-30 %), thin wall film (< 0.15 mm) half as glossy.
   Cut-offs: a splat's part over a tile edge onto a neighbour still being scanned was dropped (square cut): now kept
   in Tile.Parts (SplatOnto; Splat's neighbour parts and RouteWallStreak's) and laid when that tile is ready; wall
   tiles spawn a neighbour from 0.3 x SpawnEdgeDepth (0.06 mm) at the edge (films there never reached 0.2 mm).
   Status (perf part) "splat parts over a tile edge waited for its scan N, laid M". Owner: confirmed (0.6.3, tag v0.6.3).
32. After 0.6.3 (owner, in VR): (a) shooting from afar threw huge drops: each drop's quad was at least dist x 0.0009
   half wide (~1.5 px) and then stretched x3.5 by speed, so a 2 mm drop 20 m off drew 4 x 13 cm. Now at least dist x 0.0008,
   stretched only by its real size, and drawn in part (screen-door in CarlFlowDrops, uv2.y = 1 - real / drawn width;
   stream bands take the mean of their two drops). Status "far drops drawn in part N". (b) Old stains pitch black with
   lots of blood: the ghost stain shader (CarlFlowStain) used Lambert = ambient only (the game's rooms have ~no direct
   light); now lit like the surface shader (albedo x (0.75 + 0.25 ambient)). Owner: both fixed.
33. My list of what to improve (owner: do them all in this order): 1 lighting (blood is near self-lit: albedo x (0.75 +
   0.25 ambient), tiles use global ambient only, probes off, noforwardadd = point/spot lights ignored); 2 tile/atlas
   design (workarounds: ghosts, edge parts); 3 drops are camera-facing cards (check how they look in VR stereo);
   4 hand-tuned look numbers (a capture tool: fluid state + screenshot); 5 wound pools / tubs (finish or slim down);
   6 body blood seam (the game's BloodSkinDeform, see Next). Step 1 first: FlowCore.LightProbe.cs (DebugLog,
   temporary) logs "Sanguine light probe ..." once a minute, 5 times: ambient mode/colour, pixel lights, camera path,
   enabled lights by type (nearest 10: colour, intensity, range, shadows) and the renderers within 6 m (shader,
   material, probe use). Stripped here (don't use): Light.renderMode/cullingMask, Renderer.lightmapIndex,
   Camera.actualRenderingPath, RenderSettings.ambientSky/Equator/GroundColor/ambientIntensity.
   Probe results: the game uses Standard-shader scenery (light probes on), real pixel lights (lab: a shadowed
   directional key + point fills/desk lamp, pixel lights 4; GM_construct: sun + 116 spots, 70 shadowed, pixel lights
   64), flat ambient (0.32 lab, 0.66 GM_construct), forward path, HDR. No flashlight, no lamps the player carries.
   Probe removed. Lighting now (CarlFlowRoom.cginc, settings RoomLight 1 / RoomLightLevel 0.4, menu "Room lighting"):
   blood on a surface (surface, stain, print shaders) is scaled by RoomLight(wpos): the floor's on-screen brightness
   under it from the shared GrabPass _CFGrab (5 taps 4 cm apart along the surface, half way from mean to max) /
   RoomLightLevel, clamped 0.06..1.6 (_CFRoom); diffuse, the probe reflection and the stand-in glint scale by it, SSR
   (already from the grab) and the real sun's glint don't. Stain and print shaders declare the same GrabPass (the stain
   at Geometry+19 now takes the grab first, so pools no longer see ghost stains in it). Drops and wound pools / tubs
   (no surface under them) use AirLight: (probe SH lum + 0.5 sun lum (drops only, now receiveShadows)) / (0.9 x level),
   their renderers now BlendProbes. Same build: jelly ripples (owner: too watery at Thickness 25): drop ripples x(1 -
   0.95 jelly), the broad undulation x(1 - 0.85 jelly), ripple slope cap 0.45 -> 0.12 at full jelly (_CFRipple.z).
   Owner: lighting works; pools looked see-through and still too ripply. See-through = the 4 cm taps carried the
   floor's texture into the blood's brightness: now 13 taps (centre + rings of 6 at 9 and 22 cm), a third of the way
   from mean to max. Wet floor film alpha 0.8 -> 0.95 at its thinnest (smears / dried stain still see-through).
   Ripples lower at every thickness: drop ripples x0.7, undulation 0.025 -> 0.017, slope cap 0.45 -> 0.35.
   Owner: striped pools (copies of the floor's white grout lines / orange stripe, one per tap offset, made worse by
   leaning to the max tap). Now no max: mean of the 13 taps, then a second mean weighting each tap by closeness to the
   first (band 0.3 x mean + 0.02, weight squared), so thin lines and cracks drop out. Owner: fixed, but the lines came
   back under the player's shadow and the shadow looked smeared (any mean of offset taps copies every edge). Now the
   MEDIAN of the 13 taps (rings at 3.5 and 7 cm; rank by counting): thin lines / cracks ignored, shadow edges kept
   sharp. Owner: lines fixed, but the player's shadow lost its thin parts (cat ears) and had rough edges (the median
   drops thin shadow features like grout lines). Now the sun's screen-space shadow (_ShadowMapTexture, surface shader
   only: CARLFLOW_ROOM_SHADOWS + SHADOWS_SCREEN) is read at the pixel and each tap (ShadowAt); taps on the other side of
   a shadow edge are pushed to +-1e4 alternately, so the median is taken among taps in the same shadow state.
   Owner: no change. Guess: tiles were on layer 0 (Default) and the game's sun's culling mask skips it, so the tile
   pass never had the sun (Lc ~0, the old "no direct light reaches the pools" note) nor SHADOWS_SCREEN. Now tile views
   and the drops go on the layer blood lands on most (floorLayerSeen from QueueDeposit surfaces; UpdateDrawLayer once a
   second). DebugLog: "blood drawn on layer N 'name' ...". If the sun now reaches the blood, its 0.3 x Lc x N.L term
   brightens sunlit blood a little. Owner: still wrong; log: "blood drawn on layer 0 'Default'" = floors are on
   Default too, so the layer guess was wrong and ShadowAt apparently never sees the shadow (cause unknown; kept,
   harmless). Last try (owner: then move on, come back later): l = lerp(median, centre tap, sh), sh = 0 when the centre
   is within 15 % of the median, 1 at 30 % darker: shadows (only ever darker) come through exactly, bright thin lines
   still drop out; dark cracks may show faintly. Owner: fixed. Mop now AirLight too (probes, BlendProbes).
   Step 1 (lighting) done; next: step 2, the tile/atlas design.
34. Step 2, stage 1: settled patches (FlowCore.Settled.cs; setting SettledPatches 256 (0 / 256 / 1024, next level),
   menu "Settled blood kept"). A tile Release'd by a full atlas is copied whole (sim pass 12 COPYRECT from sCur, bedRT,
   showRT, frCur, skCur, traceRT) into a settled store (ARGBHalf state, RGFloat bed, RGHalf show/froth, RHalf skin/
   trace; ~28 B a cell, 256 = ~115 MB) instead of MakeGhost; its TileView stays, drawn by the same surface shader with
   a property block pointing _CFStateTex/_CFBedTex/_CFShowTex/_CFFrothTex/_CFSkinTex/_CFTraceTex at the store,
   _CFWaveTex at a zero texture and _CFAtlas at the store's size (TileView.SettledSlot; SetLod adds them). CreateTile /
   CreateWallTile -> SettledRevive (floors same Ix/Iz, |dy| < 0.9; walls same plane + Ix/Iz) take its Bed/Off (no
   rescan: FinishBake at once) and RunSettledRestores copies everything back after the clears (pass 15 SETTLEIN: age +=
   seconds settled where liquid, oxidation caught up via _CFWake). Settled tiles don't change (no drying) while settled.
   Liquid settled tiles within 4 m of the camera wake (UpdateSettledWake, 1 per 0.25 s, only if a live tile is free or
   dry). Store full: oldest -> ghost stain (MakeGhost now takes trace/show sources). Clear-blood key: settled -> unstained
   ghosts. ClearAll: ClearSettled. Status "settled patches (...) N/cap (settled, woken by blood, woken nearby, made
   stains)". Owner: works.
   Stage 2: settled blood dries (DrySettled in RunPasses, 8 tiles a frame, each when >= 1 s since its last update):
   pass 16 SETTLEDRY (evaporation + clotted drying from the moment it clots within dt, age, oxidation; one tile from the
   store into an R x R temp) and pass 17 SETTLESHOW (old show + the same 5x5 / wall 3x3 blur of the state's change,
   clamped to the tile: keeps the neighbours' share, no seam), both copied back. Waking catches up only the time since
   DriedAt. Liquid off once clot + MaxDepth / (dry + evaporation) + 5 s has passed (no more updates or near wakes).
   Skin and froth don't change while settled. Status adds "drying updates N". Owner: works.
35. Step 3: drops as real beads (VR stereo). Each drop quad's uv = corner x (half length, half width), the quad
   DropMargin (1.15) bigger; CarlFlowDrops' vert recovers the centre (pos - (a uv.x + (n x a) uv.y) x DROP_MARGIN) and
   size; surf ray-traces the eye's ray (_WorldSpaceCameraPos, per eye in VR) against the ellipsoid (half length along
   the motion, half width across and in depth): clip on a miss, normal from the hit. Stream pieces (uv.x = 0) keep the
   tube shading. Joined drops shrunk round their centre scale uv too. Owner: works (drops are 3D in VR).
36. Step 4: capture key (FlowCore.Capture.cs; CaptureKey F9, config only, [Debug]). One press writes
   BepInEx/Sanguine captures/<yyyyMMdd-HHmmss>/: info.txt (camera, crosshair ray hit: point, normal, collider, layer;
   the live or settled patch there: kind, MaxDepth, wet/fed ages; the last DebugLog status line = lastStatusLine),
   cells.csv (64 x 64 cells round the crosshair cell: depth, stain mm, age s, oxidation, show depth/residue mm, floor
   height over BaseY / wall offset mm, blocked/dropoff; read via COPYRECT into an ARGBFloat R x R RT + ReadNow, from
   the settled store if settled), view.png (viewCam rendered into an RT, AsyncGPUReadback polled in Tick, own PNG
   encoder: ZLibStream + CRC32; ScreenCapture / ImageConversion not used) and a copy of the config. Log line
   "Sanguine: capture saved to ...". Use: owner sends a capture with a look complaint; tune from the numbers.
   Owner: works. On-screen note added: SanguineMenu.Note(text, s), drawn by a postfix on LabHUD.OnGUI
   (GUI.Label with the game's uBtn style, top centre, 3 s); "capture saved (...)" / "capture failed".
37. Step 5 (owner picked): tubs REMOVED (FlowCore.Basins.cs, BasinFillTest, menu row, Route's basinOk; item 15 is
   history), wound pools finished: on by default as config [Interaction] WoundPools (renamed from
   CavityPoolingUnfinished so old "off" values are dropped), menu "Pools in wounds". Cheaper: surface mesh rebuilt only
   when level (0.2 mm) or pose (1 mm) changed, copied in by CopyIn into kept il2cpp arrays (VertsIl/WetIl); filled
   hollows re-posed (4 FromRest60) only when their HitZone's transform moved, else every 0.1 s; one hollow's shape
   sampled a frame (was up to 3 in one frame every 0.5 s). Status adds "shapes sampled N, posed N, surfaces rebuilt N";
   cpu part "wound pools". Owner: fine, but clothed CARLs' wounds pooled only after 10-15 s (log: no drips or Puts at all
   for ~20 s, then Puts: the game's clothes soak the bleeding first, BodyBlood.ClothTake987/988 etc.). Now a postfix
   on ClothTake987 + 988 (GameHooks.ClothTakePostfix, __result = ml taken): 60 % of it also fills a not-full hollow
   of the same body within reach (OnClothTake; the clothes keep theirs). Status "soaked into clothes and welled up N
   (ml)". Owner: fixed. Step 5 done.
38. Step 6 (body blood seam): done in CARL Blood Colors, not here (1.6.0, setting [Look] WetSheen, on by default): its
   patched copy of the game's BloodSkinDeform / BloodSkin shaders changes four of the game's shading numbers (thick
   film darker, glint ~6x head-on, wet sheen x2 on fresh blood, old blood duller). Owner: works. The list is finished.
39. Player report: on the lab's dark spawn pads, thin blood vanished when walked up to (captures: fine from 3 m at a
   grazing angle, smears gone from 1.7 m looking down; only thick pool showed). The pads aren't in the bake (floor reads
   flat at 0: no collider in the blood mask), so blood lay 0.8 mm (_Lift) over the floor, under the pad's top; Offset
   -2,-2 only helps at grazing angles. Now floor vertices are pulled FLOOR_PULL (8 mm, <= dist/4) towards the eye along
   the line of sight (depth only, same place on screen) in CarlFlowSurface's vert. Capture info.txt also names the first
   hit of an all-layers ray ("first hit on any layer ..."). Owner: fixed. If blood shows over thin things it shouldn't
   (limb edges lying in pools), lower FLOOR_PULL.
40. Player report (screenshot): streams were long straight rods (~20-30 cm) bent at each drop. A spurt could bridge
   speed x 0.12 s (36 cm at 3 m/s). Now a stream piece spans at most clamp(speed x 0.04, 3, 7) cm (spurts) /
   clamp(speed x 0.04, 2, 5) cm (pouring drips), side tolerance 3 mm + 0.2 x along (was 4 mm + 0.35). Farther drops
   stay separate beads. Owner: fixed.
41. Owner (capture): drops looked flat, evenly bright red, brighter than the blood around them: the bead's normal only
   reached the glint. CarlFlowDrops' LightingBlood: diffuse x shape x 0.85, shape = lerp(0.3, 1, wrap^2) x lerp(0.55,
   1, n.v), wrap = n.L half-wrapped towards the sun (else a light from above). Owner: better.
42. Owner: 3D drops laggy (decapitation), more optimisation wanted. Log: Sanguine's CPU <= 1.4 ms (drops drawn 0.1-0.2 ms)
   while game frames went 7 -> 10.5-12 ms (worst 33): GPU. GPU-side changes: surface shader takes the room light's
   derivatives up front but runs RoomLightD (13 grab reads + median) only after the bloodShows clip, with a real
   early return (clip alone doesn't stop the code; most of every tile is bare floor); ShadowAt per tap removed from
   CarlFlowRoom (never had an effect, doubled the reads). Drops: screen-door test before the ray-trace, early return
   on a miss, own GI (SH + one unity_SpecCube0 lookup, no 2-probe box-projected blend). Not measured (no GPU timer).
   Next lever if still slow: the camera depth texture (DepthTextureFor: SSR / wound pools) re-renders the whole
   scene, tessellated gore included; test with Reflections 0. Owner: much less laggy.
43. Owner (captures): wall smears too thin (flat near-black band: cells held 10-30 um, all soaked up as residue, no liquid),
   specks from repeated shots excessive ("just appear": SprayMist lays them at once by rays, two mists a shot), floor
   smears see-through / watery (0.045 mm residue drew at ~0.77 alpha and pale). Now: SmearFilm walls x220, 0.8-2 mm, width
   x1.5 + 1.5 cm, budget 90 ml + 45/s, 78 % in the streaks (evener, fewer gaps), limb smears wider (sigma 0.11 r) and
   0.8 mm, WALL_THICK 0.6; floors x130, 0.3-1.2 mm; mist rays x0.35 (was 0.6) / (1 + half the sprays of the last ~3 s);
   the game's Spray droplets thinned under repeated shots (ThinSpray in the Emit prefix: free up to ~25, then down to a
   third). Surface shader floors: dried stain base x 0.8 -> dark, alpha 0.72 at its faintest edge, 0.98 from 0.015 mm
   on; wet film 0.98+. Status "game spray droplets N (left out M)". Owner: works.
44. Owner: looking towards blood lags even with a wall in front of it. Unity only skips what is outside the view, and
   WetPoolInView (`isVisible`) turned the depth texture on (whole level drawn twice) for blood behind walls. Now
   FlowCore.Seen.cs (setting SkipUnseenBlood, menu "Skip blood out of sight"): every patch (live, settled, ghost) and
   wound pool has an invisible box 0.5 m bigger in one mesh (shader Hidden/CarlFlow/Vis, queue 2499, ColorMask 0,
   [earlydepthstencil], ids: live 0+, settled 1024+, wounds 2048+, ghosts 4096+, canary 10239); visible pixels write
   the frame number to the id's texel of a 128x80 RFloat random-write texture, read back async. In view but unseen for 32
   frames -> forceRenderingOff; seen again / out of view / near -> shown. Depth texture only for pools SeenLately.
   No fresh canary = everything shown. Random-write calls are stripped from the managed side: called as engine icalls
   (Icall(), GetCachedPtr()); `seen-check.tmp` beside the DLL guards the first try (left behind = game closed
   during it -> setting off next start). Checked in the Unity editor (wall hides, glass doesn't, picture unchanged).
   Status "out of sight: N of M patches ... not drawn" or "out of sight check <why not>".
   Same build: with a full atlas two tiles kept swapping places (~16 swaps a second in the owner's log, even paused):
   old blood at an edge asked for its neighbour, which evicted a tile another edge needed. Now Tile.EdgeWet: such tiles
   are given up last, and never for old (> 5 s unfed) blood's edges; no edge spawns while paused. Status "old edges
   waiting N". Owner: works, but blood visibly popped back in, and smears still lag (next item).
45. Smear lag, pop-in, ceilings. Log while smearing: Sanguine 5-9 ms of 25-35 ms frames (wound pools 2.4-3.1, floor scans
   1-2.8, sim 1-1.7), ~85 settled swaps a second, 250 patches at full mesh detail (4 million vertices).
   - Unity's vector types: nearly every member (
ew Vector3(..), +, .magnitude) is a native call in the interop.
     FastVectors.cs has V2 / V3 / V4 with managed maths, aliased as Vector2 / 3 / 4 in every FlowCore file (using Vector3 =
     CarlFlow.V3;; do the same in new ones). il2cpp arrays and Harmony hook parameters need UnityEngine.Vector3
     (.Il() turns an array into Unity's; CopyIn takes ours). ar p = hit.point is still Unity's: write Vector3 p.
   - Swaps: AllocIndex gave up tiles just revived, or only asked for by splats beside them, first. Tile.LastUsed / LastFed
     now count; no 15 cm look-ahead tiles in a full atlas; a revived tile's bed is copied on the GPU (FinishBake keptBed).
   - Sim passes draw merged blocks of the atlas (RebuildSimMesh), not a quad a tile; neighbour tables uploaded raw.
   - Mesh detail: Tile.Flat (level, nothing on it) gets coarser meshes sooner (LodFromFlat), Flat and Tile.Thin (blood
     standing < ~1 mm as drawn: smears, dried stain) always the coarsest.
   - Pop-in: patches out of sight are drawn with the coarsest mesh, and off only while the camera stands still
     (WatchCamera, 3 cm); reflections fade in over 0.5 s.
   - Ceilings: flat game smear pieces (QueueShapeSmear) were sized as floor smears; WallSmearMl now sizes them.
   Status: "sim drawn as N blocks", "hidden (camera still: not drawn / camera moving: drawn coarse)", "on ceilings N".
   Next lever: dry patches are still simulated (every pass covers all live patches). Owner's log after it: smearing ~1 ms a
   frame (was 5-9), swaps ~17/s (was 85). Waiting for the owner's word.
46. Rinsing (FlowCore.Rinse.cs; RinseKey U held, RinseStrength 1, menu "Rinse with water (hold)"): 150 water drops/s on their own
   arcs (rays; bodies stop them, then they run down), drawn in the drop mesh (uv2.x = 2 = water). First build kept water as a share
   of the blood's own depth: owner: it dried INTO blood and followed the blood settings. Now water is its own liquid over the blood:
   textures waCur/waFlux/waShow (made at the first spray, dropped a minute after it has dried), sim passes 18 WATER FLUX / 19 WATER
   HEIGHT only on patches with water on or beside them (Tile.WaterAt, _TileInfo.w), _CFWater (on, speed, edge hold, momentum) and
   _CFWaterDry (m/s, 1/s, tint fading). Washed() takes blood under it up, wet and dried (more where the jet lands); that only tints
   the water and never goes back, so it dries clean. Splats: splatB.y whole part >= 3000. Surface: LookOfWater over the blood. The jet
   is a pusher, wipes prints, pushes chunks and organs. Ceilings are only scrubbed. Status "rinse: ... water on N patches". Owner: happy
   with it.
47. Flesh chunks (FlowCore.Chunks.cs, shader Hidden/CarlFlow/Chunk; FleshChunks 1, FleshChunkThrow 1, FleshChunksKept 120, menu rows):
   postfixes on HumanoidTissue.AddRound / AddBlast / AddSpots set WoundsTouched (else a look every 0.25 s); craters new or grown since
   the last look -> gained cc -> pow(cc / 14, 0.8) pieces (heads x1.7, with brain and bone), thrown out along the wound's normal (exits
   faster); slams from k 0.3 (SlamChunks). States Fly / Wall (hangs, slides in fits leaving RouteWallStreak, 65 % drop off) /
   Ceiling / Skid (SmearLine) / Rest (oozes). Pushed by the player walking, the mop, the rinse. They pass through bodies and don't
   follow moving props. Owner's test: they stayed when their CARL was deleted and flew too far. Now each knows its body (pointer + Id:
   the game reuses the objects) and goes with it (ChunksOfGoneBodies, status "gone with their body N"), and speeds are ~1/4 (most
   within a metre). Waiting for the owner's test. Log of wounds: 9 mm 3.6-14 cc, AK 33-44 cc, shotgun 400-500 cc.
48. Organs fall out (owner: "better to have the blood and gore in the same thing", CARL Strength's are "pretty weird").
   OrganShapes.cs: 9 shapes as distance fields -> meshes (brain 29k, others 4-8k vertices), made once on a background thread (~4 s).
   SoftBody.cs (pure managed, no Unity types but V3): 11-20 points, shape matching with 9 modes (stretch + bend), contact by rays,
   drawn pose = 9 vectors M (_OrgM0-8) applied in CarlFlowOrgan.shader's vert, which also flattens it on what it lies on (_OrgPl/_OrgPc)
   and squeezes it through the wound (_OrgRing; the same funnel as SoftBody.Room). Tuning per organ: FlowCore.Organs.Tune.
   FlowCore.Organs.cs: what opens: the skull (skull holes that touch count as one: >= 13 cm, or >= 9 cm after 2 hits, or SkullLost
   0.35) -> brain; the trunk (craters on Chest/Pelvis that touch, root of their areas added) -> the organ behind it if the opening is
   as wide as organNeeds (stomach 9.6 cm, spleen 8.4, kidneys 9.2, liver 11.2, lungs 14, heart 15.6; all / sqrt(OrgansFallOut));
   cuts right through (HumanoidCut slices, sever sites) -> liver, stomach, spleen, sometimes a kidney; heart and lungs stay (owner).
   Places from the game's atlas (AtlasPosed), told to the game (GoneHole, BluntOrgan, LungCollapse, DestroyHeart, InjureBrain;
   BrainCan55 postfix hides the skull's own brain). In the wound it moves with the part (Carry), then falls or hangs by a vessel
   (TieL), trailing slime (goo, drawn in the drop mesh). Blood: drips from the wound, FallSplash / Route / SmearLine / wall streaks,
   oozes; the heart beats ~14 s. Shot (all bullet marks, camera -> mark), blown, kicked, mopped, rinsed; bursts into chunks past
   organTough. Goes with its body; OrgansKept 24. StrengthLink.cs: with CARL Strength, its had / brainsOut sets are shared and its
   BrainOut / CutThrough prefixed, so falling organs are Sanguine's and hand-torn ones stay Strength's. Not pickable by hand.
   Log: "skull open ... cm", "Chest open ... behind it ...", "the liver comes out (...)"; status "organs ...". Shapes, soft body and
   shader tested in Unity (drop, step edge, out of a still / tilted / falling wound); the game side is NOT tested yet.
   Local test scenes: UnityProject/Assets/CarlFlow/Editor/Temp*.cs (git-excluded; TempSoftBody / TempOrganShapes are copies).
   Lesson: in a surface shader never write a world normal to o.Normal (it is read as tangent space; meshes without tangents get lit
   from the wrong side): keep it in a field of your own. Chunks had that too.
   Owner's test: looks really nice, but organs couldn't be picked up, overlapped each other, always came out whole, and a few shotgun /
   AK hits anywhere let every abdominal organ out. Now:
   - Touching: SkinField (distance to the skin on a 7 mm lattice, made with the shape); SoftBody.Meet(a, b) both ways every frame gives
     a's points planes on b's skin (Alone() clears them), Move keeps them out. LeansOn / Unsettled: sleeping on another organ.
   - Shapes: 3 of each (organShapes[kind + 9 x wreck]: whole, torn, shredded; OrganShapes.Wreck). Their Middle differs: _OrgMid.
   - FlowCore.Organs.Shot.cs: every new crater is followed inwards (Crater.Axis, OrgansStruck, from LookForNewWounds) and wrecks the organs
     on its line (Insides.Wear; 9 mm ~4 %, AK ~13 %, shotgun ~80 % each): >= 28 % comes out torn, >= 60 % shredded, >= 100 % only bits
     (PulpOut). LookBehindOpenings: at most one organ a hit, only with its near side <= 7.5 cm in, within 0.75 x the opening's radius,
     nothing in front of it, a wide enough hole, and then 50-92 % of the time; 3 a body (6 with the slider up). Lying organs shot: torn at
     33 %, shredded at 66 %, burst at 100 % of organTough (TearGut, SoftBody.Into).
   - FlowCore.Organs.Hold.cs: picking up with the game's own grab: prefixes on LabPlayer.StartGrab(), GunGrab() and VrDragStart put a small
     loose ball (Rigidbody + SphereCollider, layer 0) where the organ is aimed at / touched, the postfix keeps it if the game took
     it (player.grabbed / VrHands[i].Drag), collider off; SoftBody.Fist / Grasp carry the points round it. Let go = thrown.
   Log: "body N hit through: the liver +13% (40% wrecked)", "body N open: [Chest, 13 cm: the liver 3 cm in, 5 off: can come out; ...] -> ...",
   "... is shot to pieces", "the liver of body N picked up with the grab", "the grab reached for ... but took ..."; status "organs ... in hand".
   Contact and holding tested in Unity (TempPile.cs). Owner: picking up works; a head cut in two still dropped Strength's brain, the side needed
   2+ shotgun blasts (log: one blast wrecked 4 organs over 100 %), Strength's odd lungs at a cut, organ wall smears a solid wide band. Now:
   - FlowCore.Organs.Halves.cs: Strength's BrainCut prefix / head Slices -> HeadCut -> OrganShapes.Halve (own mesh per half, cut face uv2.x = 2,
     grey and white matter in the shader); each half sits in its piece of the head (SitIn; pieces = the HitZone.Piece chain) and slides out once
     they are apart. Strength's CutThrough: every organ model is put in its `had` while it runs, so it shows none of its own.
   - Shotgun: wear / (1 + 0.15 x (wounds - 1)), OrganDeepest 11 cm, wider side limit, 72-97 % chance. Single bullets as before.
   - DragGut: three thin wandering, broken streaks, fading over ~30 cm; walls mostly dry marks (WallStainLine), landing on a wall <= 2.5 ml.
   - Chunks: OrganShapes.Lump (10 meshes: torn muscle along x, some with fat, brain, skull bits), pressed flat in the shader (_ChunkN), blood drawn
     up round the foot, pulled 8 mm to the eye like the floor blood. Log lines "... the brain is cut in two, X% across it". Waiting for the test.
49. Blood looked like jello (players and owner). Causes: (a) RoomLight's "own reading where darker" copied dark floor lines and meat lying UNDER a
   pool into its brightness = see-through. Now lines < 2 cm (brighter on both sides) and anything redder than the floor are ignored; 15 taps.
   (b) light up to 1.6x on white floors = raspberry: RoomScale gives only +0.3 of what is over 1. (c) 10 cm soft fade to a dark middle, thin film
   brighter: now `dense` by depth (0.28 mm), red only in a narrow rim. (d) 5-9 mm rounded pools: FLOOR_FLAT 0.5. (e) wide pow-20 glint haze: now
   pow 300 / 60. (f) default BloodColor #570C12 (bluish) -> #500A0A, the old default in configs is replaced on load. Tested in Unity (TempGore.cs:
   Look / Chunk / Drag). Too dark or too bright: the `fresh = base * lerp(...)` line in CarlFlowSurface. Owner: way better.
50. Owner's next list (captures 20261213-025439 wall, -025628 chunks); all waiting for the owner's test:
   - Wall blood "looks like water again" (the see-through thin film + bright run beads): walls are opaque now; a dried film under WALL_BROKEN
     (34 um) is broken into ragged flecks by noise instead (WallShape; single specks, raw >> blur, stay whole); lighter red thin, dark thick;
     runs darker than the film, flatter, smoothed up and down (a knuckle per cell). RoomLightD(..., wall): taps 6-15 cm out, no own
     reading (a sign's letters showed through 3 times). Test: TempGore.WallCap loads a capture's cells.csv into the bench.
   - Organs smear longer (DragGut: 4 broken streaks, fading over ~0.8 m, never below 35 %, goes on while it has a coat).
   - Small brain pieces: OrganShapes.Halve now clips the triangles and caps the hole (Cap: 2.5 mm grid trimmed to the outline) instead of
     pulling everything past the cut into the face (folded = black rims); crumbs dropped; up to 20 points put inside small pieces and they are
     firmer (they shook); Press darkens only faces turned towards what it lies on. ~10 ms a cut. Test: TempOrgans.Small.
   - Chunks: BleedChunk = a few small uneven drops beside it + a lick along its way (was round pools under its middle), ~1/4 of the blood.
   - FlowCore.Spray.cs (BlastSpray): a look's new wounds >= 90 cc over >= 3 craters = a blast: ~75-225 drops (own budget 420, 170/s, own
     source each), mist puffs (drop mesh, uv2.x 3..4, procedural specks in CarlFlowDrops), late mist rays (MistShot.Blast). With a gun of
     >= 4 pellets ThinSpray / mistLoad count the pellets as one shot. Log "blast spray out of body ...", status "blast sprays ...".
   - FlowCore.Choke.cs (Choking): throat fills from lung / airway wounds while alive; bubbles with each breath out (uv2.x 5..6), splutters,
     gurgles (spurt988 pitched down), runs down the cheek; only looks, doesn't touch the game's breathing. Log "body N chokes on blood ..."
     gives the game's `aspirated`, `airwayOpen`, `airwayPatency`, `BreathPace` (scales unknown) and how far the mouth point is from the face.
51. Owner's test of 50: mist far too much, on any head damage, and nothing got bloody from it; wall smears ragged and only thinning right
   in front of the eye; a katana left the game's own brain in the cut head; no choking seen. Now (waiting for the owner's test):
   - BlastSpray only within 0.5 s of an AddRound wound from a gun of >= 4 pellets (NoteRound) or 0.8 s of an explosion (ExplodedAt). About a
     quarter of the puffs, shorter and fainter; each puff leaves 5-10 specks (SettleHaze) on the wall it runs into, else the floor
     below. Status "specks they left N".
   - Wall smears (WallShape): the gaps' noise is wide and weak (WALL_BROKEN 22 um, brush 0.7..1), so outlines are smooth; `near` eases off
     only under ~1 px a cell (was 6: from 2 m a smear kept its full outline as it drained); residue lighter than the runs.
   - The brain in a cut head is painted on the cut face by the game's ImpactLab/CutFace from fixed ellipsoids (BrainCan55 only hides the
     brain mesh; _CutBrain56 only its folds): no switch for it. FlowCore.Organs.Hollows.cs + CarlFlowHollow.shader: a sheet on
     each face that ray-traces the empty skull (brainAt54/brainSemi54, bellumAt55/bellumSemi55, HeadModels1045.Brain), shown once
     his brain is out, going with its piece of the head, clipped by later cuts. Log "the skull's inside will show ..." / "no brain of
     the game's on that cut"; status "empty skulls on cut faces N of M". Test: TempOrgans.Hollow.
   - Choking was drawn inside the head: Mouth978 is only centre of mass + offsets (34-57 mm behind the face). LipsOut finds the skin in
     front of it (HumanoidTissue.RestHit -> FromRest60, else the head's collider, else 5 cm), for coughs and dribbles too; bubbles bigger.
     Log "body N chokes on blood ... lips X mm in front of the mouth point (how; skin ..., collider ...)".
52. Owner's test of 51: mist good. The rest again (waiting for the owner's test):
   - The flat sheet hung beside the cut (the piece had flown on by the time it was placed) and was no real hole. Now the hole is cut into the
     game's own cut mesh: `HumanoidCut.Of(b)` (a CutBody) `.CutSmr` = one skinned mesh in the rest space brainAt54 is in; its CutFace
     parts in the head are grouped by bone and plane (each piece has its own bone: `BoneOf(rb)`), SkullHollow.cs makes hole + skull
     inside + torn lip, CarlFlowHollow.shader marks the hole with the stencil (bit 128), sets its depth to far and draws the inside.
     So things go in and out of it. Made again when the cut mesh changes. PieceShift puts a brain half where the cut is on a piece that
     has already moved. Log "body N's skull emptied on N cut faces (...)"; status "empty skulls on cut faces". Test: TempOrgans.Hollow.
   - Walls: liked better as they were before item 50: that look is back in the surface shader (red rounded runs over a dark dried
     trail); kept from 51: thinning seen from afar, smooth outline of the dried film. Don't make walls flat or broken up again.
   - Choking: blood and bubbles over the lips, corners and chin (MouthBlood, Round); own sounds (Gurgle.cs: synthesized bubbles, made as
     AudioClips the first time) instead of the spurt sound. Status "gurgles heard N".
53. Owner's test of 52: skull hole works but only partly, wall blood still different + a thin white outline from afar + beads, gurgle
   "sounds like water". Now (waiting for the owner's test):
   - Skull: the hole followed the brain's ellipsoid; the skull round it is bigger (near the brain's end next to nothing opened). The
     game paints cut faces from CutSkin.ell / ellS (middle, half sizes, w = thickness if a shell; filled per body part): the shell round
     the brain = the skull, read once by ReadSkull (postfix on CutSkin.FaceMaterial), its inside is the room. Log "skull inside A x B x C
     cm" or "skull's own shape not found" in the "skull emptied on" line. (Shader uniforms were named from the serialized program:
     offsets are 4 vectors lower in the keyword variant used.)
   - White outline: wall edges were made a pixel soft (alpha), so single pixels of wall showed through, also inside. Walls are cut
     hard and solid now. Don't soften them.
   - Walls drawn as at HEAD 12138a8 + WALL_THICK 0.6 (what the owner liked; rendered side by side with TempGore.WallCap, BENCH_CAP =
     capture name) incl. the softer glint, with: thinning from afar, light over 1 x0.6, film red while fresh (darkens with age), runs
     rounded across more than up and down. Pools keep item 49's look (OnWall() splits them).
   - Beads: LaySmearBand / limb smears laid round drops on the film; now GatherAt: the first 2-5 cm of a run (walls), drops on ceilings.
   - Gurgle.cs: no more notes climbing in pitch; noise + low voice through three resonances, chopped by uneven flaps with dull knocks.
   Owner: skull hole works, outline gone, wall look good (different from before, but fine: leave it). Choking better, wanted a little more
   bubbly: short round bubbles (210-640 Hz, 2-3 swings, +22 % pitch) added in Gurgle.cs. Waiting for the owner's ears.
54. Heads split and burst, sinew strands, teeth (owner's idea + two of mine). Owner's test: teeth work (leave them); the rest see 55.
   - FlowCore.Heads.cs (HeadBreaking 1): the head is really cut with the game's blade (`CutEdge.Sweep1008`, as CARL Strength does; ChopHead: first
     `OnlyBody1018` = the head, then anything in the box; `CutsOwnPieces1017` for the later cuts; own colliders off meanwhile). Split: a melee slice
     (`Slice.Melee934`) stuck >= 30 % through by a heavy weapon (65 % by a light one; `CutShare` has only ever read 0 in the log), or a blunt blow >= 180 J
     (postfix on `HumanoidInjuries.SkullBlow960(lostJ, site, broughtJ)`, only blunt melee calls it). Blown (exit side off): hurt adds up to 1. Burst (above the
     jaw): >= 170 cc by pellets, >= 90 cc by a blast, >= 420 J. Hurt in HeadState: cc / 75, pellets / 260, J / 450. All x the setting. Brain: halves for a split,
     bits (Wear 1 + TakeBrain pulp) else. Log: "body N's head hit: X cc ...-> it holds / Blown", "'s skull struck: X J", "'s head cut X% through by ...",
     "'s head burst by ...: N cuts made, it is in N pieces, the blown-off part put away"; status "heads split, blown open, burst, not cut by the game, ...".
   - FlowCore.Strands.cs (SinewStrands 1): WatchParts sees new slices right through and `SeverSite.Separated`; strings stuck to both sides, drawn in the
     drop mesh; snapped ones leave dangling ends (Tail). Log "... strands of sinew hold on between"; status "sinew strands N and N loose ends".
   - Teeth (TeethKnockedOut 1): chunk kind 3, meshes OrganShapes.Lump 10-12, ToothLands (bounce + tick); head wounds / blows near the mouth, breaking heads;
     32 a body; SpitTeeth after. Cracks.cs = synthesized skull break and tooth tick.
55. Owner's test of 54: heads looked like lego (flat cuts, not fleshy), broke when he was beheaded, one AK shot was enough, the sound was lego / glass, and
   the emptied skull looked too empty. Now (waiting for the owner's test):
   - Triggers: only rounds (`roundAt`, set by the AddRound postfix), explosions and blunt blows count. A blade's wounds don't: beheading makes 30-40 cc craters
     in the head, and the game books stabs through the same AddRound (`HumanoidInjuries.Stab` hooked to tell them apart). One bullet adds at most ~33 %
     (AK 3-4 shots, 9 mm ~7), more only over 60 cc. PartCut leaves cuts through the neck alone. Log "... head wounded by no bullet (X cc): not counted".
   - FlowCore.Torn.cs + TornHead.cs + CarlFlowTorn.shader: the game can only cut flat, so one flat cut is made, then the part past it is put away (bone
     scaled to 0.001, no collisions, carried along inside the stump so what still bleeds from it does so there) and the stump gets a torn rim: the head's skin
     read off the game's cut mesh as distances from the cut's middle, carried on past the cut in curling flaps, meat, broken skull edge, shreds
     (uv.x = kind); made on a Task. Loose ends swing (_TornSwing), it drips, and spurts ~6 beats if he was alive. The part put away flies off as 8-14
     pieces of scalp and skull (chunk kind 4, own meshes). A blunt split gets low rims on both sides; a blade's split stays clean. Later cuts trim
     the rims (ClipRims). Skin colour = `_Color` of `RagdollBody.Skin`'s material / property block. Log "head torn open N ms after the cut: stays on ...,
     put away ...", "torn rim of N points, N pieces of skull and scalp"; or "stays cut flat: ..."; status "torn rims N (made, not made, waiting; ...)".
   - Brain left in every emptied skull (SkullHollow.Remains, kind 3 in CarlFlowHollow.shader), the same shape each time it is made again (seeded by body
     and face); skulls are only made again when their cut faces changed.
   - Cracks.cs: skulls are a thud, muffled crunch, slap and squelch, all noise (the ringing resonances were the lego). The game's own HeadshotFragments993
     is no longer called for a breaking head.
   Tests: TempTorn.Heads (blown-open heads and pieces), TempOrgans.Hollow (cut skulls).
56. Owner's test of 55: "very brutal" when it works, but mostly the back of the head just went; a blunt blow slit him down to the crotch; a head cut by
   the katana showed no skull hole. Now (waiting for the owner's test):
   - The game's cut mesh holds only part of the skin (450-930 of 1044 vertices), so TornHead often found too little and no rim was made, though the part was
     already put away. Now the whole head's skin is read once off an uncut body (ReadHeadSkin), what is still unknown is worked out from the skull (TornHead.Fill,
     fitted to the cut face by Meet), and the part is only put away in the frame its rim shows (Tear.Done / Away). Log "a whole head's skin read off body N",
     "torn rim of N points, the skin known in X% of directions".
   - The game carries a cut's plane on through the whole chain (head + chest + pelvis are one): every plane now goes through OffHisTrunk, tipped until neck,
     shoulders and trunk lie on the staying side. No more split in two: a blow (>= 180 J) bursts the struck side open (HeadBreak.Blown with its own plane),
     >= 420 J or going on with an open head = Burst. Log "tipped N degrees to miss his trunk".
   - Blades are the game's own cut again (only an axe breaks a side off): the second cut made beside a katana's spoilt the hole. Skull holes are made again
     when their bone is gone or changed (the game gives a cut-off piece a new bone).
   - Jelly brain (FlowCore.Jelly.cs, JellyBrain 1, menu "Jelly brain"; owner's idea): blobs = Guts with Jelly set, 6 own shapes (OrganShapes.Jelly), look =
     kind 9 in CarlFlowOrgan.shader (pale, deep, wobble _Organ2.x), SoftBody.Cling sticks them to walls for some seconds, then they slide and drop. From a
     head wound >= 26 cc, or the third one with >= 28 cc together: thrown out of the exit, one squeezed out of the hole; breaking heads spill 5-7 and 2-3 slide out
     of the open skull (JellyFromStump). Own cap 28 (not OrgansKept). Small soft bodies need points near the skin (PickPoints' `most`) and a Spring that rises as
     they get smaller, else they lie flat. Log "shot N to the head (X cc): M blobs of jelly brain out of the exit"; status "jelly brain N (thrown, oozed,
     stuck to walls)". Test: TempJelly.All.
   Owner: "awesome, super brutal". Wanted blunt weapons to need more than one hit, whole brains and splitting back (57).
57. Owner's test: axes stuck only in him standing, the hammer never, it shook, no "stuck" text wanted; heads always burst at the same height, splitting should
   open like a flower, and the game's own big wound crater showed on the stump: see 58 (Split, SplitPlane, OtherBone and the sticking rules below are history).
   - Blunt blows add min(J / 450, 0.34 + J / 1900) x HeadBreaking to Hurt and never break a head alone (below 2x): a sledgehammer (180-351 J in the log)
     needs 2-3, lighter things more. Then 45 % Split, else Blown; Burst only by going on with an open head.
   - HeadBreak.Split (1; Blown is now 2, Burst 3): a plane along the hit (SplitPlane, tipped by OffHisTrunk, so it runs diagonally), both pieces stay, low
     torn rims on both faces (Tear.OtherBone, TornMade.Other), the brain left to WatchCuts = half in each. Blunt 45 %, rifle rounds 25 %, an axe
     always (its part cuts add up: CutCount / Count, as CutShare reads 0).
   - Blown: 65 % (35 % if the brain was already shot to pieces) the brain comes out whole (HeadJob.Whole -> BrainFlops, out of the stump), else in bits.
     Skull holes let it out from 8 cm after two hits (was 9).
   - FlowCore.Stuck.cs (WeaponsStick 1, 0 = off, menu "Weapons get stuck"; owner's idea): the held weapon is a Rigidbody the game pulls to the hand
     (`MeleeRig.Hands[i]`: Body, Goal, Handle, W = MeleeWeapon924); stuck = a locked ConfigurableJoint from it to the part. Hammer: a blow >= 170 J
     that the skull held (LodgeBlunt). Axe, machete, longsword: WatchChop (HitAt / W.EdgeCutAt958 changed at > 3.5 m/s, then stopped >= 2.2 cm in). Out
     again: ~0.5 m of the hand's own movement outwards or towards the player, or 3-4 clicks; also when dropped, switched, his head breaks or he is deleted.
     Log "<weapon> into body N's X at .. m/s, stopped .. cm in -> stuck / free", "the Hammer is stuck in ...", "yanked out of ..."; status "weapons
     stuck N (went in, yanked out, slipped out; chops watched)". Untested: how the game's hand takes the joint, VR.
58. Owner's test: mostly works; wedge on the stump, no blood on the new gore, gore through the floor, floating pieces, petals too big, see 59:
   - Break where hit: the game's flat cut has to miss his trunk, so BestCut (Heads.cs) searches the one that takes off most of what is to go (and of the
     wounds there = the crater). Where it is to look broken is a plane of its own (HeadJob.P / N, Tear.BreakP / BreakN): TornHead.Rim(breaks) carries skin, meat and
     skull on from the cut up to it; Fit turns it if the top would hang on nothing. A later burst of a head with our own rim breaks that farther
     (Retear: no new cut, up to 4 breaks). Log "facing front - top; the game's cut N degrees off that ..., N cm from the middle", "broken on another side than the
     game's cut", "what stood of it broken off farther".
   - Split = 5-6 petals of skin, meat and skull folding out (Rim(petals), bent by Bent(); way = Opens: up and the hit side, his face if hit from behind).
     Opening animation 0.55 s: Part.Shut (mesh tangents) x _TornS.w. Blunt 45 %, axe always, shotgun / blast 30 %, rifle 35 %, other bullets 15 %. The game's eyes go
     with the part put away. Tests: TempTorn.Heads, TempTorn.Bloom.
   - Sticking: settled when the weapon meets him (WatchChop), then stopped 3.5-9 cm in along the swing, however he lies. Hammer: head from 110 J, 30-75 %, only while
     the skull holds; trunk from 8 m/s. Log "Axe into body N's ... chance to stick N% -> to stick / free", "the Axe is N cm in after ...", "a blow of N J on body
     N's head (chance to stick N%): <why not>". Shaking: no collisions between it and all of him while in (Apart), hand's turning force cut to 1/5, more solver iterations,
     no jerks but on clicks.
59. Owner's test: floor contact only partial, crater still there, a line between new gore and his skin; hammers good (but only in the head, please): see 60. (New file FlowCore.Torn.Touch.cs):
   - The "crater" on the stump: most likely the part put away. It was shrunk to a speck, but the game's shader pushes wound dents in world size after the bones,
     so a wedge stood out of it. StripGone takes its triangles out of CutBody.CutSmr's mesh (again when the game rebuilds it); SmoothWounds shrinks the game's
     craters (Radius 2 mm, then HumanoidTissue.Upload + Show) that reach over the break. Log "taken out of the game's cut mesh (N of M triangles, K stretched)", "smoothed away".
   - Floating pieces: the game's LabEffects.LateUpdate threw IndexOutOfRange every frame (SkullOpenAt49 <- MarkDents, after shots at a severed head: marks laid on
     triangles without size = NaN), so our postfix never ran and everything froze. Now a Harmony FINALIZER (Patches.cs): runs and swallows the error either way; GameFailed
     mends NaN marks (BodyMarks.At), else ForgetBodyMarks. The speck is scale 0.02 (was 0.001), layer 2. Log "the game's own effects update failed".
   - Blood on torn rims: the game's own (BodyBlood.SkinPaint.texture by the body mesh's uv, read in ReadHeadSkin; kept in the mesh's TANGENTS once petals are open:
     Mesh.uv3 / uv4 are stripped), Soak (bleeding, lying in a pool) and 12 spots (wounds and blows near it, its own dripping). Rims lie on up to 3 planes found by
     rays (LieOn in CarlFlowTorn.shader). Status in the "torn rims" part: "against a floor or wall N, with the game's blood on them N, the bloodiest N%".
   - Petals ~20 % shorter, folded out about half as far. An axe never makes the flower: HeadBreak.Blown along its own cut.
   - Sticking: the owner's sledgehammer is the mod Sledgehammer.dll, WeaponModel 101 (IsHammer). A chop is put back to where it met him (MeleeHand.HitPt937), however far it got.
60. Owner: "looks great" (wanted deeper caves, and some head gore still went into the ground: 61):
   - The crater, read from the game's machine code (tools/dis: `<game> <field type,...> <Type.Method>...`, names calls, fields and constants): a head's skin may only be dented 8 mm
     (`floors[4].y`, SkullFloor49) except where the skull has a hole (`skullHoles49` xyz + radius, `skullHoleN49`, max 8), but once the skull was beaten to pieces
     (`skullShatter`, `HeadLeft` < 0.35, HeadGone: "shell dropped") that limit is 0 and every dent goes to the middle of the head. Dents also come from `mapGone` / `pressShare`
     (2 x 16 ways x 100 rows of 2 cm x 5 chains: share of flesh gone, outer 3 cm / the rest; `pulpDirty = true; UploadSink()`). SmoothWounds now undoes all of these near a break, sets
     `packed = false` (else Upload keeps the old wounds), and runs again when anything changed (DentSig). Log "body N's broken head: his skin dented X cm at the break, now Y cm (...)";
     status "his skin dented at most". What looked like a brown dome in it was the skull hole's OUTSIDE: CarlFlowHollow clips that now.
   - Line: TornHead carries his skin on ~2 cm down under his own (skirt, 1-3.5 mm inside it), ours starts inside and comes out at the cut; mesh tangent.w = height above the cut
     (`_TornDown.w = 1`), so our own blood fades out towards it and only the game's blood crosses; same red, less shine.
   - Floor: rays start inside the head (they started under the floor when he lay on the break), also towards 9 of the torn ends; AddBump = a ball collider on the stump (layer 2,
     no mass, ignores his own parts and the player). Log "the torn rim on body N is solid"; status "made solid N".
   - Hammers only lodge in the head (WatchChop skips them).
   - FlowCore.Heads.Cave.cs (HeadCaving 1, menu "Heads cave in"; owner's idea): a blow or shot the skull holds presses a bowl into his skin there (pressShare + a skull hole, whose size
     OpenFor hides from the brain-falls-out check); 100 J = 1.5 cm, 300 J = 4.5 cm, 9 mm ~1 cm, AK ~2, deeper with each one at the same spot; 40 % of blows (25 % of bullets) that would break it open crush
     it 6-7 cm in instead, once. Only sideways (the crown can't go down). Untested: looks in the game (16 ways round = coarse). Log "body N's head caves in by ...: X cm deep ...; the game draws it
     Y cm in"; status "heads caved in".
61. Owner: works (but the stairs: 62):
   - Deeper caves: blows to 6.8 cm (were 4.5), crushed 8-9.5 cm, repeated ones add up (`max + 0.7 min`, <= 90 % of the head's radius there); a wide dent takes three skull holes. What
     would break a head crushes it in first: 92 % of blows (50 % of bullets), a second time 35 % (HeadState.Crushed counts). CARL Strength took a dent's hole for an open skull and
     dropped its brain: its BrainOut is refused while `OnlyCavedIn(b)`. Log "head caves in ... the game draws it Y cm in" is now read with SkullDepth51b.
   - Torn rims: planes also looked for under ~10 torn tips, each over its own part only (`_TornPlM0-2`), bump told to hit floors (`includeLayers`).
   - Blood over edges (FlowCore.Falls.cs): what a pusher sweeps over an edge becomes `Gout`s that keep its speed: fall as 2-9 drops, land, part stays, the rest slides on
     (SmearLine) and over the next edge. By itself: down the face, or with no face `Pour` = a string of drops. Splats carry their height (splatB.x's fraction, `LevelOf`) and only
     lie on cells within 6 cm of it, the SHOW blur stops at a LEDGE: that was the "magically appears on the next step". Status "blood shoved over edges: ...".
   - Speed (measured in Unity, RTX 3080, 1440p, 256 patches; TempPerf.cs): the sim 1.7 ms a frame + ~0.8 a step even with all still; drawing 8.6 ms with the old mesh
     distances, 1.9 with the new ones (LodFrom uneven ground 2 / 4.5 / 10 m, LodFromFlat 0.8 / 1.8 / 4), pictures the same. Now:
     FlowCore.Doze.cs (SleepStillBlood): only patches with something going on and those beside them are simulated; the rest sleep (both ping-pong halves the same), drying caught up
     by pass 16 + 20. The stats pass has 3 texels a tile (third: net ml/s changing place, highest ripple). Pools creep for minutes, so "still" = under 0.12 ml/s (0.6 later).
     A sleeping neighbour is marked by +0.25 in _CFNbr: FLUX sends nothing there. Anything new that changes a tile's blood must come as a splat or call Stir(t).
     `StepCap`: 3 steps a frame under 38 fps, 2 under 25. Patches are instanced (surfMat / settledMat.enableInstancing; only _TileRect and _TileInfo may be in the property block;
     the project's GraphicsSettings keeps instancing variants, the other shaders skip them, Torn can't): 1.8 -> 0.5 ms of processor per camera. Ghost stains are merged by 32
     (GhostGroup): 1.9 -> 0.3 ms with 768. Bare floor leaves the surface / stain shaders before the room light. The depth texture (a second drawing of the level) only for floor
     pools > 0.25 mm deep or wound pools within 8 m (MirrorNear); SSR fades out there.
     Status "patches simulated N (N with something going on), fell asleep, woke, dried asleep". If blood ever freezes where it shouldn't: switch "Still blood sleeps" off to compare.
     Not done: a preset row for slow machines; GPU time in the log.
62. Owner's test of 61: caves, head gore and speed all work; over stairs "just small droplets go down, more of it should splash down" (the log: 0.1-0.9 ml
   a gout, ~58 ml in 5 s). Owner: works perfectly:
   - Why so little: the sim moves blood at most a cell a step (~0.5 m/s), a foot outran it. Now SweepOver (from GatherPushers: > 0.3 m/s in > 0.2 mm): lanes across the
     pusher look ahead over the scanned floor for an edge; what lies between is taken out (negative splats, tally `sweptFrom` per reading of the wetness map) and put on
     the edge (FeedEdge / StepLoad).
   - Gouts are gone: `Glob`s (<= 224, 0.45-1.5 ml each) slide, fall, splash (Lands: part stays, crown of drops, the rest thrown on), slide and go over the next edge. Near ones drag one another
     along (DragAlong). Pours faster than 4 ml/s off a ledge are globs too.
   - Drawn as one skin: BlobSkin.cs (pure managed, own thread, one frame ahead): soft ellipsoids summed on a 7 mm grid, surface nets; pancakes at the edge, ropes
     and lumps as they fall. In the drop mesh, uv2.x 7..8 (`Body` in CarlFlowDrops). Drawn GlobDrawn (5.2) x their blood. Test: TempTongue.Run (looks only; the sweep and the
     landing on the fluid are only tested in the game).
   Status "blood shoved over edges: N ml in N globs (at once N; swept along N ml, N times), N falls (one over N edges), skin N quads".
63. Sounds (owner: heads "more wet/visceral, a bit gross", teeth on the floor). GoreMix.cs (pure managed, own thread) mixes 32 clips out of the game's own loaded recordings (found by
   asset name with FindObjectsOfTypeAll, read with AudioClip.GetData; nothing of the game's is in the mod): its wet ones are > 75 % hiss above 4 kHz, so they are run at 0.25-0.5 speed, flapped and sent
   through a wandering resonance. Kinds: Crunch (a dent), Cave (crushed in), Burst (broken open), Squish (brain, flesh, organs landing), Pull (a weapon out; petals opening), Tooth, Settle.
   FlowCore.Sounds.cs: GoreSound(kind, p, vol, pitch), one head sound at a time (the biggest); Cracks.cs only until the mix is ready or if it fails. Stripped: AudioClip.loadState / loadType.
   Log "mixing gore sounds from N of the game's recordings (...)", "32 gore sounds ready"; status "gore sounds mixed: crunches, ...". Not heard by me, only measured (spectra). Owner: "great", but too long after a shotgun blast: see 64.
64. Owner picked torn-off limbs (their ideas 1 and 3; next once these are good: 2 "crushed chest and limbs", 4 "flesh torn open"; later: chest / body gore as good-looking as the head's,
   nothing new, just the look). All waiting for the owner's test:
   - Sounds: Finish(..., hold, over) fades every clip after its hit (Burst 1.0 s, most of it in the first 0.3 s); landing squishes get quieter the more there are at once (status "squishes left out").
   - Paleness: CARL Blood Colors changes his skin's colour as he bleeds out; torn rims, scalp pieces and strips now re-read it every 0.2 s (FollowSkin; status "skin colour followed Nx").
   - FlowCore.Limbs.cs (LimbTearing 1, menu "Arms and legs tear off"): LimbShot adds up wounds per limb part (pellets cc / 170, blast cc / 110, a bullet at most ~45 %); blades keep the game's cut.
     CutLimb = one flat cut by the game's blade across the limb (Chop, shared with heads; else HumanoidSever.WeakenBand + Separate), between its joints; both flat faces get a torn end (TornLimb.cs, on a
     Task; whole skin read once off an uncut body, ReadBodySkin). They are TornRims with Zone set: same blood, floor contact and swing as heads; head-only code skips them. SmoothLimb = SmoothWounds for limbs.
     StaysOnLimb moves one to the new bone when the limb is cut again above it. 40 rims at once.
   - Hanging by a strip (~half the time): for the game the limb is off; Pull = our own one-way spring (no joint), tested in Unity (TempPull.cs: calm at 50-150 steps/s, 1 cm stretched). Comes off
     past 8.5 cm or when shot there (Snap). FleshStrap = the skin strip; its shape sits in the tangents like petals, so noise stays put.
   Log "body N's X hit: C cc, pellets; at P% of coming off -> it holds / it is torn off / but for a strip", "... torn off by a shotgun: ... cut by the game: ...", "torn ends of A and B points ...",
   "keeps the game's own end: <why>", "pulled off / shot off after hanging ..."; status "limbs torn off N, left hanging N, come off the strip N, not cut by the game N". Tests: TempLimb.Run, TempPull.Run.
65. Owner's test of 64: works; but a lump of flesh ("organ thing") on severed limbs shot again, limbs floating after grenades, lag. Now (waiting for the owner's test):
   - The lump: SmoothLimb kept the skin whole right at the tear while the game drew the rest in on the bone all round = a ball on a stick. KeepOnBone: within 18 cm of a tear the mean depth round the limb
     (DrawnAtRest60 / RestRadius47) is held to 16-36 % (craters and mapGone scaled). Log "was shot down to N% of the way to the bone all round"; status "flesh put back round the bone Nx".
   - Floating (cause not proven; the capture showed a leg drawn where he has no collider; 8 cuts within a second, most "no face of that cut in its mesh", one cut lengthwise because the limb was already in two and
     FromRest60 gave two pieces' frames): a blast tears off at most 2 limbs (3 above 1.5x), one cut at a time on a body, none on a limb cut < 1.5 s ago, no cut where 5 cm of rest isn't ~5 cm in the world.
     FlowCore.Limbs.Loose.cs watches a cut body for 60 s: joints to nothing or > 15 cm apart are let go, lots of parts lying still on nothing are woken (then all their joints freed), skin drawn by a bone no part
     moves is given back or taken out. Log "pinned to the air", "stays in the air at ...: asleep .. kinematic ..", "points of skin are drawn by"; status "left in the air: ...". F9's info.txt lists every part of the
     nearest body with its bone, collider and points.
   - Lag: the log had Sanguine at 0.4 ms of 22.7 ms frames standing beside a shot-up body (7 ms without him) = drawing, not code. FlowCore.Lag.cs: KeepFrameRate (on; menu "Drop extras when slow") times frames
     with and without reflections / gore shadows when over 13.5 ms and leaves out what helps (log "slow frames: A ms, B ms without ..."); F9 with DebugLog then leaves out each kind of thing in turn for ~6 s and logs
     "what the frames cost here: ..." (also in info.txt): read that before optimising drawing any further. Floor scans take half as long a frame while frames are over 14 ms.
   Stripped too: ConfigurableJoint.get_yMotion. tools: a "who calls X" scan = tools/dis with E8/E9 targets matched (was in the scratchpad: who).
66. Owner's test of 65: less laggy, nothing floats, but the lump is still there, and 3-4 AK shots tear a limb off (far too easy). Owner: fixed. What was done:
   - The lump is the game's OWN torn end: its HumanoidSever.Step -> SeverBody.Finish -> Separate parts a limb where flesh and bone are shot away (or its weight is too much) and closes his skin there in a smooth
     round cap (capture: 'Right forearm past the break'). FlowCore.Limbs.Ask.cs: Separate is refused inside that step for arms and legs (not for cuts, nor calls from outside such as CARL Strength's); if the spot is
     really gone (Soft and Bone < 5 %), pulled hard (Load > 400), or Hurt >= 0.75, our own CutLimb does it there (3 cm beside a break), one at a time; else it holds (Torn held to 0.3). If our cut fails, that site is
     left to the game. CutLimb no longer falls back on WeakenBand + Separate (same cap). Log "torn off by the game (Round at its Segment: flesh 0%, ...)"; status "tears of the game's own: taken over N, held
     together N steps, left to it N (hooks 2 of 2)".
   - Bullets: cc / 340 a hit, at most 10-14 % (+ over 60 cc): AK ~12 in the same part, 9 mm 25+. Pellets cc / 300 (one blast close by still does it), blasts cc / 160.
   - F9's timing (10.9 ms a frame): the game's own bodies 3.6 ms, the fluid's sums 1.5, chunks 0.6, the rest ~0 (within its noise of ~1 ms).
67. Owner's picks 2 and 4 (waiting for the owner's test):
   - FlowCore.Crush.cs (BodyCrushing 1, menu "Chest and limbs cave in"): postfix on `MeleeInjury924.PartMass(z)` marks the part a melee blow is worked out for; prefix on `HumanoidTissue.Impact(zone, point, into, energy, ...)`
     in the same physics step = a blunt blow (falls don't ask PartMass). From 45 J: LayCave with `Cave.Skin` (no skull holes) presses a bowl into chest / belly (4.4 cm at 250 J, adds up to 62 % of the radius) or flattens a limb from both sides.
     Chest dent > 3.4 cm: TellLung (LungCollapse + lungHit on the nearest side) = coughing and choking. KeepCrushes re-lays them, DropCrushes when the limb is torn off. Unknown: the scale of `energy`, and whether the game's limits
     (`floors`) let a chest sink. Log "body N's Chest struck: J ... -> caved in X cm of R, the game draws it Y cm in (its limits there ...)"; status "chests and limbs crushed N (blows on bodies, hardest J, hooks 2 of 2 ...)".
   - FleshOpen.cs + FlowCore.Open.cs (FleshTearing 1, menu "Flesh torn open"): wounds add up per place (OpenShot: pellets cc / 80, blast cc / 110, axe 0.25 + cc / 30, a bullet <= 20 %); at 1 the drawn depth is read on a 33 x 33 lattice
     over his skin (DrawnAtRest60, ~1 ms a frame), minus what is only crushed in (CrushedIn); the shape is made on a Task: flaps folded back, a meat lining over the crater's floor, ribs (chest), strings, bone (limb, deep), shreds. Shown as a TornRim
     with Wound = true (no SmoothLimb / StaysOnLimb / bump; StaysOpen drops it when its side is cut off). Made anew when it grows (score 0.45). 5 a body, 16 in all. Log "... torn open by a shotgun: a hole X cm wide, Y cm deep ...",
     "... wounded by ...: at N% of tearing open", "doesn't tear open ...: the game draws only N mm of hole"; status "flesh torn open N". Test: TempOpen.Run.
68. Owner's test of 67: looks good, but the torn-open flesh lay over the game's dent: no real depth, floating (capture), not deeper with more hits, and it came up a moment after the hit. Now (waiting for the owner's test):
   - A real hole: CarlFlowPit.shader (queue 2499, after the game's blood on skin at 2498; organs and chunks moved to 2500). FleshOpen.Make gives two meshes: Stands (flaps, shreds: CarlFlowTorn) and Pit: a lid over the opening (kind 9: marks
     stencil bit 128, depth put back to far where the hole's own mesh is, drawn in, mark cleared) and its walls, floor, ribs, strings, bone. Shared shader code: CarlFlowTorn.cginc (CARLFLOW_PIT: darker the deeper, blood standing in it = `_TornPool`).
     The lid must stay just inside the flaps' hinge (R - 0.56 lead): farther out it shows as dashes on his skin, farther in the game's dent shows as slivers.
   - Depth: Want = 0.30 x its radius + up to 7.8 cm by `Total` (all that hit it), never under the game's dent x 1.25 nor over 72 % (limbs 80 %) of his radius; more of the ribs gone (Grown). The same Seed / U0 / V0 / Flaps keep it the same wound.
   - Follows the game's dent: made anew with every hit (>= 0.09 s apart) and when 10 places looked at every ~0.25 s differ by > 4 mm. Holes that meet become one (TakeIn).
   - At once: 17 x 17 questions to the game in the same frame, then a Task (WarmOpen runs it once beforehand), no waiting, flaps open in 0.16 s.
   - Bends over joints: a second bone (the one that holds most of his skin there, `bodySkinGrip`) in the shader (CarlFlowBend.cginc: uv.x = kind + 0.4 x share, `_TornSkin.w` = 2, `_TornO0-2`).
   - Opens sooner: pellets cc / 55, blast cc / 80, axe 0.40 + cc / 28, a bullet <= 28 %. Not by bare hands (CARL Strength shows his insides its own way).
   - The wound pool of a hollow under it isn't drawn; its fill stands in our hole (FillsWound).
   Log "torn open deeper by ...: a hole X cm wide and Y cm deep (the game's dent Z; +D deeper ...), bends with '...' ...; asked in A ms, worked out in B ms beside the game, shown C ms after"; status "flesh torn open N (... deepest, made anew for a changed dent N, asking the game took at most N ms)".
   Tests: TempOpen.Run, TempOpen.Grow (stages, bent, one behind another; green = the game's dent, must not show).
69. Owner's test of 68: good, but it flickered, the old gore showed through, chest wounds all looked alike, and from an angle it still lay over him. Now (waiting for the owner's test):
   - The old gore: `OrganXRay.FillInside` draws his insides (ribs, organs) with a CommandBuffer at AfterForwardOpaque, so after every queue <= 2500, our hole included. FlowCore.Open.Inside.cs: postfix on `OrganXRay.InsideRead` (the 4-argument one)
     sets its record's `Any`, `Open` and `OrgOn` to false on bodies in `HoledBodies` (FillInside skips a body only when both `Any` and `Open` are false) (the brain's step is another one and stays); `TornTissue1050.smr` is forceRenderingOff there; the game's gut goes to queue 2500.
   - Flicker: two of our holes over one connected dent took turns on top. `Covers` / `Meet` / `TakeIn`: they become one (the bigger keeps its looks, `Also` = what it must take in, `Into` = goes once that is made). Made anew without a hit only
     when 3 of 10 places are off > 7 mm or one > 18 mm, at most every 0.7 s.
   - Replaces his skin: the edge (`woundMat` = Torn at 2500, after the hole) lies level, ragged, turned into the hole, 0-5 loose flaps; blotchy blood thinning out instead of a red band (`_TornDown.w` = 2 = a wound); lid pulled 3 mm (PIT_PULL).
   - Variety by seed and weapon (`FleshOpen.Why`): flaps, how it leans, lumps, 1-4 deeper tunnels, fat and dark meat (`_TornPool.zw`), ribs snapped / smashed / driven in / sprung out / hardly touched, breastbone in front, backbone behind
     (`Fwd`, `Right`), splinters. The same seed must keep giving the same wound (a Random of its own for each thing).
   - His own organs show in trunk holes (PlaceOrgans: our meshes at their places, as wrecked as they are, pushed in so they bulge out of the floor; a heart beats while he lives; gone once they fell out). `insideMat` = the organ shader with
     `_SeenRef` 64 / `_SeenComp` Equal: the pit leaves stencil bit 64 over the hole, CarlFlowPitEnd.shader (second material on the pit, queue 2501) takes it away. (All of this gone in 73: no organs in holes.)
   Log "in the hole in body N's X one sees: ..."; status "grown into each other N, his organs seen in them N, the game's insides left out on N bodies (Nx, hook in), its torn skin hidden on N". Test: TempOpen.Many (12 wounds, front and flat).
70. Owner's test of 69: the torn skin still floated and flickered (captures 20261214-100840, -101007), and holes weren't deep enough. Owner: fixed. What was done:
   - Floating: a wide hole's edge ran onto skin held by his thighs, arms or head, but our mesh went with one other bone at most. Now with its own bone and up to four others, as much with each as his skin there:
     weights in the meshes' COLORS (`TornHead.Part.W`), the bones' ways in `_TornO0-11` (CarlFlowBend.cginc, `TornRim.Others`, BendWound; a bone that came off is let go). Weights and places are read off his triangle itself
     (FleshOpen.Skin), not between the places of the lattice. Skin held by another chain's bones (`bodyBoneChain`) isn't part of the hole: it ends at hip, shoulder and neck.
   - Depth: was measured towards his axis (a shell round him); now a bowl straight in from his skin (FleshOpen.Wall: bottom B = At - Out x Floor): 0.8 x how far the edge curves away + 0.25 x its radius + up to 13 cm by `Total` (limbs 6.5),
     up to 84 % of how thick he is there (`Thick`). His backbone shows at the bottom of deep ones from the front. SkyAt darker: lit all over it looked flat.
   - The game's dent showing from the side: the lid is drawn once more as meat half a metre behind itself (pitvert), so whatever it marks is covered even where no wall of the hole is behind it. The outline goes on to where the dent really ends.
   - Flicker: PIT_PULL 9 mm (was 3); a wound's skirt is pushed 7 mm away from the eye; organs seen before are kept when it is made anew.
   - A hole goes when he is cut apart through it (StaysOpen looks at all of its edge, also at the game's own pieces).
   Log: "bends with <bones>", "deep of the N he is thick there", "the edge of the hole in body N's X stands Y cm off his skin" (only when > 2 cm: worked out from his skin with all his bones, OffHisSkin), "the hole in ... is gone: he came apart there"; status "edges at
   most N cm off his skin"; F9's info.txt lists every hole of the nearest body with the same numbers. Test: TempOpen.Wide (a belly torn right across on somebody sitting / bent, a wide chest; green = the game's dent, must not show).
71. Owner's test of 70: floating, flicker and depth are right now; his organs were far too visible, and two shots took his whole chest. Owner: a little too small now, and see 72:
   - Size: the hole followed the game's dent, which is 25-33 cm wide after ONE shotgun blast. Now `FleshOpen.WideFor / DeepFor(Total)`: a blast close by ~10 cm wide and ~6 deep, three ~15 / 12, many at most ~22; limbs 5-11 cm. Its shape: `Discs` round
     the places he was hit (`OpenWound.Places`), drawn in to that size; the lattice's `Also` = those + holes it took in (torn whatever the game draws there); a dent < 7 mm beside it is left alone.
   - FlowCore.Open.Dent.cs: `HoldDent` makes the game's dent fit (at every hit, the same frame): craters under the hole smaller (three stay), those beside it small holes or gone, `mapGone` round it zero, then 36 places beside it are looked at and what is still dented is taken down, up to 4 times.
     `RealSize` = a wound's size before that (organs falling out still go by it), `PutBack` = the game put one back (not a new wound).
   - His organs (gone in 73): at most one, in about half the holes, only from 6.5 cm deep, ~1 cm of it out of the floor, all bloody and dark; never a shredded one. The game's gut isn't drawn while fewer than 2 of its links hang out (`HideGuts`).
   Log "the game's dent held to a hole X cm wide: ... at most N mm beside it", "a hole X cm wide (Y wanted)", "gut: N of M links hang out"; status "the game's dent held to them Nx (not quite Nx, at most N mm beside one; wounds put back by the game Nx)". If holes are still wide:
   "wanted" against the real width, and the mm beside. Tests: TempOpen.Grow / Many / Run / Wide (all sized by `Sized` now).
72. Owner's test of 71: holes a little too small, gore vanished after a moment, gun sounds too "crunchy" (the sledgehammer's are great: leave them), a sledgehammer should dent the chest first and then it gives way, organs pushed themselves out of
   somebody lying on his back. Owner: sounds good (leave them); the body gore still hollow, see 73. What was done:
   - Vanishing: after ~2 blasts the game breaks the chest bone (`HitZone.Piece` -> FracturePiece: same place, still joined, but `SkinSplit` moves skin weights to a new bone `SkinBone`), and StaysOpen took that for being cut apart. Now only what is `Severed` / cut
     ends a hole; broken = made anew (`TornRim.Remake`) on the body's own new weights (`GripOf`, HisGrip). 8 holes a body, 24 in all.
   - Size: ~13 cm after one shotgun blast close by, 18-20 after three, at most ~25 (WideFor, DeepFor).
   - Organs: only through an opening that faces less than 0.22 up (`FallsBelow`); one that faces up is remembered (Insides.WaitPart) and tried again when he turned; in the wound they are pushed by `Falls(n)`, not at all facing up. Shot to pulp they still come out anyhow.
   - Chest: ChestWorn adds up `hard` per blow; from 1.35 and the second blow on it gives way: dent up to 72 % of r, and an OpenWound of Kind 5 (ChestOpens; FleshOpen.Why 5: ribs driven in) IN the dent (`L` / `Lowest`: his skin there lies that much lower). A blunt blow opens no
     hole of its own any more (BluntNow, QuietWounds: the game books it as a 60-300 cc cut; those craters are kept at 1 cm, IsQuiet keeps organs from using them).
   - Sounds: GoreMix kinds Blast (shot or blown apart: low punch, ripping, blood slapping down, 1-2 muffled bones) and Hit (a bullet into meat), used when ShotNow; blunt ones unchanged.
   Log "broken-off pieces of bone under his skin (...); his skin read again", "would fall out, but he lies with that side up", "nothing comes out as he lies now", "... struck: N J ..., HIS CHEST GIVES WAY", "driven in farther"; status "chests given way N, the game's cuts from them made small N",
   "shot apart N, bullets into meat N". Test: TempOpen.Caved (dented, given way, farther, aside, bent; green = the game's own hole, must not show), TempOpen.Grow / Many; sounds: scratchpad mix project.
73. Owner: body gore "doesnt cave in enough, just the top layer of skin comes off and you can see in him, it looks very hollow", not good-looking; free hand ("we can simply roll back").
   The state before, to go back to: dist\rollback-20261214-1703 (git-ignored: Plugin, UnityProject/Assets/CarlFlow, bundle, Sanguine.dll). Now (waiting for the owner's test):
   - Shape (FleshOpen.Make.cs, rebuilt): flesh shot away, no window into a room. His skin rolls in over the edge and ends raggedly (goesIn, ragged, flaps, shreds, a few short notches torn on into
     it); under it his layers cut through (Layers: fat as beads, muscle in steps) down to a torn-up floor (FloorHere, 1-3 deeper tunnels `shaft`); torn gobs and clots (Gobs), strands (Strands), ribs
     broken off short or driven in (Ribs, Splinters), breastbone / backbone (Backbone), limb bones (LimbBones). One height map over the plane across the way out says what lies open and how much light
     gets to each bit (uv2.y). Pit points: uv.x 1 flesh, 2 bone, 3 broken bone, 9 lid; uv.y layer (1 fat, 2 muscle, 3 torn up, 4 clot, 5 pale) or how far from the break; tangent = fibres, depth (m).
   - Look: CarlFlowFlesh.cginc (CarlFlowPit's surface; CarlFlowTorn.cginc's CARLFLOW_PIT parts are no longer used). From afar (a pixel is 1-2 mm of him at 1.5 m) it was red static: detail finer than
     ~3 pixels goes to its mean (px from ddx/ddy of IN.cm), glints broaden (`Far`), and the hole is lit as one bowl (`_TornMid` = middle + Mean, `_TornOut.w` = depth: the wall under the upper edge
     in shadow, darker going down). TempOpen.Far (2560 x 1440, 65 degrees, 0.35 / 0.8 / 1.5 / 2.5 m; "shimmer" = change when the eye turns half a pixel): 11 / 20 / 30 / 39 -> 10 / 14 / 17 / 24.
   - Caving in: SinkRound (FlowCore.Crush.cs) presses his skin in round a hole with BodyCrushing's dent (Cave.Skin): FleshOpen.SinkFor(Total): trunk up to 8.2 cm (<= 0.56 r; ~4 cm after one blast close
     by, ~6.5 after three), limbs up to 2.6 cm (<= 0.28 r); SinkWide 1.75 x the hole. The game has no limit there on chests (log: caved in 10 cm, drawn 10.2); on limbs the bone, 1.2-2 cm. HoldDent
     takes CrushedIn off, so it doesn't undo it. LayCave skips region 4 only on chain 0 (the head; region 4 on limb chains is hands and feet).
   - No organs in holes (PlaceOrgans / insideMat gone; CarlFlowPitEnd.shader left on disk, not in the bundle). The game's insides are left out already while a hole is being made (o.Work).
   - The edge (only CarlFlowTorn.cginc's wound branches): bruised skin, blood in blotches thinning out, raw pale edge, specks fading from afar. Heads and limb ends unchanged (TempTorn.Heads,
     TempLimb.Run pixel-identical).
   - CarlFlowPit: a depth-only pass before the flesh (NearVert, Offset 1, 1): only what is seen is shaded. TempOpen.Cost (2560 x 1440, 4x MSAA, 3 wounds): +0.71 ms filling the screen, +0.30 from
     0.9 m, +0.18 from 2 m. Made in 45-200 ms in the editor, 7-15 ms in the game once warm (on a Task).
   Log "... torn open by ...: a hole X cm wide ... his skin sunk in Y cm round it (halfway out the game draws Z)"; status (crush part) "his skin sunk in round wounds by at most X cm". Tests:
   TempOpen.Grow / Many / Run / Wide / Caved / Far / Cost. (TempOpen's `Him.Holes` are (u, v, radius) now: they lay mirrored before and showed green the game wouldn't.)
74. Owner's test of 73: "looks very good", less laggy. Issues and changes (waiting for the owner's test):
   - Black flecks: CarlFlowPit's far pass put the depth at the very far end, so wherever nothing of the hole got drawn the sky was drawn in. Now just
     behind the lid-as-meat (0.62 m back along the eye ray). Flesh shading guarded against NaN (never a black / white speck).
   - The game's gore for a moment: a changed dent (StillAsDeep) is held at once (o.Hold), not only when the hole is made anew 0.7 s later;
     TornTissue1050's renderer is looked up again every 12 frames (the game makes it anew).
   - Floating ring (capture 204838: a 28 cm Pelvis hole going with 'Right forearm'): skin mostly of another chain isn't counted for a hole's bones,
     and a bone that shares < 6 skin points with the hole's own bone isn't one of them.
   - Stops changing: crush dent cap grows after the chest gave way (0.72 r -> 0.90 r, 10 -> 16 cm, wider), pelvis 0.62 -> 0.82 r; WideFor / DeepFor
     have a slow tail; floor cap DeepShare 0.80 -> 0.92 of his thickness with Hits.
   - Other weapons: bullets add min(0.06 + cc / 75, 0.48) + (cc - 45) / 90 (AK ~2-3 hits, 9 mm ~5-8), reach 12 cm; blades cc / 35.
   - His organs back in deep holes (item 69's PlaceOrgans / insideMat / CarlFlowPitEnd, in the bundle again; pit leaves stencil bit 64): from 5 cm
     deep, 80 % of holes, 2 cm out of the floor.
   - Skin hanging off deep ones (> 3.8 cm, not facing up): 1-2 strips 3-11 cm off the lower edge (FleshOpen.Down = world down in its bone's space,
     Hangs), draped over his sunk-in skin; made anew when he is turned (down off by > 45 degrees, at most every 1.2 s).
   Log lines as in 73, plus "in the hole in body N's X one sees: ...". Tests: TempOpen.Many / Wide / Caved (strips; 0 green).
75. Owner's test of 74: black flicker still there ("a dark wound placed over"), the game's gore on the first shot, deep holes too dark and flat. Now (waiting for the owner's test):
   - Flicker (guess, not reproduced): two holes side by side, the later one's lid marked over the other's inside and drew its backstop meat there; their order
     changes frame to frame. The pit's last pass leaves stencil bit 32 (a hole drawn here), lids don't mark there, CarlFlowPitEnd clears 32 and 64.
     Backstop meat lit 0.40 (was 0.25), just past the hole's floor (LidBack: depth x 1.3 + 3 cm along the eye ray), not 0.5-0.62 m back.
   - First shot: our hole shows 40-100 ms after the hit; meanwhile the 3 craters kept under it showed the game's wound. The first HoldDent (Rim == null)
     now shrinks every crater under the hole to 3 mm and clears mapGone in its middle. A place the game draws >= 3.5 cm deep (shotgun / blast; others
     >= 90 cc and 5 cm) tears open at once whatever its score. Log "the game draws its wound X cm deep at N% of tearing open: torn open now"; status
     "opened early as the game drew them deep N".
   - Deep holes: the bowl shading darkens less (down 0.68/0.50/0.50, bowl floor 0.60, ao floor 0.52, sky/bowl light).
76. Owner's test of 75: black patches still there (owner: they sit where the game's EXIT wound deformation is), skin stood up off a shot-through body
   (capture 224728), wants shots through him to leave a real hole, and heads to cave in deeply instead of breaking. Now (waiting for the owner's test):
   - Black patches: an exit crater (Crater.Exit) bulges his skin OUT, in front of our lid, so the lid failed its depth test there and the game's exit
     wound showed. HoldDent shrinks every exit crater under or within max(3.5 cm, 1.5 r) of a hole to 3 mm. Status "exit wounds under them flattened N".
   - Standing skin: the hanging strip's push over his sunk skin was unbounded past the lattice's edge; now only inside it, at most 2 cm. No strips on
     holes facing down (he lies on them).
   - Shot right through (FlowCore.Open.Through.cs, setting ShotThrough 1, menu "Shot right through"): a shot in at one of our trunk holes and out of his
     other side (an exit in line behind it), or in at his back and out in the hole, lays the game's own LASER tunnel (Bore1017.For(b).Step(key, 0,
     zone.Index, OwnChains(part), a, b, r, true, key, BoneOf(frame)); a / b in its rest space via ToRest(zone.FrameOf(zone.Shape)), same call as
     LaserCutter1015.Local1033Step), r = 0.3 x the hole's radius (1.8-4.5 cm), up to 3 a hole, wider ones only. Our hole is made anew with no lid and
     no pit triangles within 0.9 r of the line (FleshOpen.ThroughA/D/R; TempOpen.Through). Untested in the game: whether the laser's tunnel looks
     right for a gun (its walls), and whether the game's insides being left out (OrganXRay) hides its walls. Log "body N shot right through the hole in
     its X (...): a tunnel N cm wide ... (the game's rest space N mm from ours ...)" or "... but no tunnel: why"; status "tunnels right through N".
   - Heads: crushed in instead of breaking up to 4 times by blows (97 % the first three), twice by bullets / shotgun bursts (85 / 75 %, then 55 %);
     after each, Hurt = 0.35 + 0.13 x crushes; crushed dents wider (up to 10 cm half width) and deeper (0.93 r). Log "... -> it caves in".
77. Owner's test of 76: black things still there, tunnel skin stuck up, caved heads showed the game's own gore (owner: his face should split), shotguns caved heads too often.
   Later (owner): our own exit wounds, then bullet wounds and cuts ("a gore overhaul"). Now (waiting for the owner's test):
   - Black patches: the game's insides (OrganXRay.FillInside, a CommandBuffer at AfterForwardOpaque) drew AFTER our holes (queue <= 2500) wherever we left them out
     only partly. Now they are no longer left out (`LeaveOutGameInsides = false`, InsideReadPostfix returns early) and our pit draws after them: pit 2502, inside/wound
     2503, pitEnd 2504. Status "the game's insides drawn under them".
   - Tunnels: no gap cut into the lid any more; a 20-sided flesh tube (FleshOpen.Make `Through`) and the pit triangles inside its cylinder taken out; the lid only clips
     where the eye looks down the tunnel (CarlFlowPit `SeenThrough`, `_TornThru0-2`). Test: TempOpen.Through.
   - Shotguns: CavesInstead(..., pellets): a burst of pellets crushes a head in instead of breaking it 28 % the first time, 12 % after (bullets 85 / 55 %, blows unchanged).
   - Our own gore on caved-in heads (FleshOpen.Cave.cs MakeCave, an OpenWound of Kind 6 with `Caved`, made from CaveIn -> CaveGore): his skin as ours over the game's dent
     (132 x 38 sheet, depth from SkullDepth51b via DrawnFor), split by 3-5 ragged cracks out of the struck spot (+ branches, a ring arc when deep), each a hole like a torn-open
     wound's (lid, walls: scalp fat / muscle, broken skull band, clot, torn floor; strands across; now and then a skull piece pushed in). Look `_TornDown.w = 3` (TornRim.Caved):
     bruised purple-red over the dent, blood round the splits. Skin triangles pulled onto a crack's edge that flip or turn to slivers are dropped (they were spikes). Made anew when it
     goes in farther; gone when the head breaks open (CaveStands). Log "body N's caved-in head split (by blows / bullets): ... in N cracks ..."; status in the caves part
     "split with our own gore N now, made N". Test: TempOpen.Cave (4 depths; green = the game's gore).
   - `Material.SetShaderPassEnabled` is stripped (apicheck): don't use. ship.ps1 now refuses to install unless apicheck says ALL OK.
78. Owner's test of 77: caving "kind of ehh"; the game's gore still showed (caving heads, the first shot to his chest), the game's ribs over our holes, a blood cutoff line
   at head wounds, a skin loop on heads bludgeoned with the sledgehammer; "the face could split vertically and sort of flop around". Now (waiting for the owner's test):
   - First shot: a body shot before ListBodies (once a second) listed it kept the game's wound. GameHooks.CraterPostfix -> NoteBodyWounded relists within 0.2 s;
     LookForNewWounds counts a body first seen > 3 s after it began watching as known (its wounds are new).
   - The game's ribs (OrganXRay, normal depth test) showed where our lid lies deeper than they: CarlFlowPit's Cap pass draws each lid point at its tangent
     (FleshOpen.LidAt: 6 mm outside his undented skin) and marks stencil 64 where it is in front of them; LidAlways then marks 128 there with ZTest Always; CapClear clears 64.
   - Skin loop: a trunk hole never bends with the head's bone. Blows within 17 cm of the head's middle booked on the trunk: "by his head: the head takes that".
   - The game's blunt wounds on a caving head: QuietHead shrinks them to 3 mm (Crushed.QuietR). Log "... the game's cut for that blow made small (his head caves in our
     way)"; caves status "the game's own head wounds for those blows made small N". One Kind 6 a head (CavA/CavB/CavDeep: all his caves within 12 cm).
   - Cutoff line (head and limb rims): our blood thins out in blots towards the cut (no solid band ending in a line); the game's film read bicubic (FilmAt,
     _TornFilmSize), only where known on its map and not stretched across a seam.
   - Caved heads (MakeCave rebuilt, no bowl): one split up his face through the struck spot (MainSplit: bone gaping up to 2 x 1.2 cm, skin peeled 0.6-2 cm farther; walls
     MainRow: skin edge, fat, muscle, bone bared with torn tissue in patches, broken edge, down to 1.8-4 cm), 1-3 cracks off its sides, forks at its ends, a ring arc only
     when very deep. Gap(u, v, only) = one split alone (an open edge searched over all of them ran 13 cm out: spikes). The peeled skin as tongues (Flap, 1.2-3.2 cm, gaps
     between): lying back over a rounded lip 45 %, lifted 35 %, standing out 20 %, twisted, tip curled; they flop (StepRim for Caved: spring 110, damping 5, sag 1.0,
     clamp 3.4 cm), lie on floors (LieOn moves only uv2.x > 0 there), open with the petal animation x0.6. Crack edges noise <= 2.5 mm (saw teeth stood up as spikes);
     cave meat x0.72 gloss. Log "... split up his face X cm long, the bone gaping Y cm, his skin peeled back Z cm each side (N rows of flaps), M more cracks".
     Test: TempOpen.Cave (the bone band beside the split looked glossy there: the bench's sky).
79. Owner's test of 78: caving better, but an outline round our gore and stretched skin; the game's gore still before ours (sledge) and on upper-chest shots; tunnels ugly; ribs
   now and then; blood cutoff still there. Now (waiting for the owner's test):
   - Tunnels (item 76) off: `TunnelsOn = false` in FlowCore.Open.Through.cs, menu row gone (owner: a straight cylinder, sticks out).
   - Upper chest = not the chest: the clear-blood key restarted the 3 s in which a new body's wounds count as ones he came with, so clear, spawn, shoot skipped the first blast.
     `ClearChunks(level: false)` keeps cratersSeen / bodiesWatched; a body with `roundAt` < 1.5 s ago counts as known. And ~2 s later, falling, the game booked 400-500 cc wounds
     in his back and head: FellNow (shot < 12 s, Impact without a melee blow < 0.6 s ago) -> QuietWounds / QuietHead. Log "fell after he was shot: the game's X cc ... made small".
   - Edges 13 cm off a broken chest: a piece of broken bone shares no skin points with the rest and was dropped from the hole's bones; kept now (index >= bodyBoneChain.Length, same chain).
   - Ribs: his insides aren't drawn on a body with our hole (InsidesOut, InsideReadPostfix) unless another game wound of his trunk faces the eye. Status "left out on N of M bodies".
   - Caved heads (FleshOpen.Cave.cs): Drape() = the dent as our skin lies over it (less the deeper: at most ~0.72 of his radius; slope <= 1.25; never deeper than the game's, so always in
     front); Reaches() = the sheet goes 2 cm past where the game's dent really ends (it was 1.18 x the asked size: the outline); Hv up to 0.20. kind 0..0.4 on the sheet = how far his skin is
     stretched: there it tears bloody (cginc `taut`). Test: TempOpen.CaveDeep (11 cm, uneven, 20 % wider than asked; green must not show).
   - No delay: a blow on a head waits for its gore in the same frame (o.Work.Wait(45), ~10 ms warm; WarmOpen now runs MakeCave too), QuietUnder makes every game wound under our sheet 3 mm, and wounds are looked for
     every frame for 0.5 s after a blow (blowWatchTo; a blow's cut isn't booked by AddRound and was found up to 0.25 s later). Status "N of M in the frame of the blow".
   - Cutoff line: the game's film formula read from ImpactLab/BloodSkin (disassembled: UnityPy -> lz4 -> D3DDisassemble): film = min(1.5, max(r, b) + g) of SkinPaint.texture, cover = smoothstep of
     ((film - _SkinCoverFrom) / _SkinCoverSpan - 0.55 fray) x 3.33 (guess 0.005 / 0.05), skin x exp(-film / (0.5, 0.038, 0.04)) + (0.13, 0.006, 0.008)(1 - e^-4f) + (0.21, 0.006, 0.006)(1 - e^-f), old
     (0.22, 0.05, 0.045) / (0.055, 0.018, 0.013). GameBlood / FilmTexel in CarlFlowTorn.cginc do the same on our rims (TornOut.Film = lit without the skin's own shine). Test: TempOpen.Film
     (thick 90 3 4, thin 145 5 5; in the capture the game's 92 5 5 and 128 4 3).
80. Owner's test of 79 (captures 20261215-184858 caved head, -185147 grey scalp, -185347 petals + floating skin, -185556 chest, no organs). Now (waiting for the owner's test):
   - Caved-head outline: our sheet's skin was 1.45x as bright as the game's skin beside it (223 vs 152 in the capture) and ended in a clean line. CarlFlowTorn.cginc
     (cave): skin x0.70, the outer 0.55-1.9 cm clipped raggedly (`rag`, only > 2.2 cm from a split; the game's dent is < 1.2 mm there), blotchy bruise right inside it.
   - Deeper split (owner: "most of the way in two"): MainSplit gape up to 2.4 cm (0.17 x CaveDeep), peel up to 2.6 cm, longer; floor fMain up to 9.5 cm (0.80 x CaveDeep),
     a wedge (shallow at its tips: deep tips had no end wall and the game's gore showed), never past 0.66 x Thick - Deep (out of the other side). Gape tapers as s^1.3.
     Test: TempOpen.CaveDeep (green only a few pixels at the tips, as before).
   - Grey / black loose skin (scalp pieces, flaps, strips): SkinColor now rejects a read that is dark (lum < 0.30), not skin-like (blue/green over red) or < 85 % of the last
     good one, keeping the last good one (per body, skinKnown). Guess, not proven. DebugLog: "body N's skin read as r g b: not his skin, kept ...".
   - Flower: petals ~25 % shorter (size 0.46-0.64), fold 0.20-0.50, droop / flat less. Toggle: [Interaction] HeadFlower (on), menu "Heads open like a flower"; off = Blown instead of Split.
   - Floating skin after shooting the head: a chest hole took 'Head past the cut' (a head piece; same chain as the trunk, kept by item 79's broken-bone rule) as a bone, then the piece was
     put away. Trunk holes now leave out every bone that is the head, under it, named like it or put away (chains[i] = 99; Hold skips them).
   - Ribs: pellet wounds (< 3 cm) within 7 cm of our hole count as ours in LookWhetherOut, so they no longer turn the game's insides back on (they sit in our sunk-in skin).
   - Floor: caved heads' skin now also lies on floors (LieOn with a 1.5 mm thickness; flaps 16 mm as before); torn rims look for floors under ~18 torn tips (was 10).
   - Organs in holes: lifted min(5.5 cm, 0.45 x floor) out of the floor (the torn floor and gobs buried them at 2 cm), shadow `_Organ2.w` 0.05 (0.5 = near black). Test: TempOpen.Inside
     (BENCH_LIFT / BENCH_SH). Log as before "in the hole in body N's X one sees: ...".
81. Owner's test of 80: organs, flower and floor clipping fixed; still the outline round caved heads, grey/black loose skin, floating skin on heads shot again
   and again, ribs; deep caving should split his head in two and flop about; a little laggy. Now (waiting for the owner's test):
   - Outline: 80's skin x0.70 was wrong (capture 194139: without it the sheet is as bright as his skin); the bruise tinted all of the sheet. Now no dim, bruise only
     near splits / stretch and in inner blotches, none in its outer 2.5 cm. Reaches() looks all the way out; CaveCut = share of ways the dent runs past the lattice:
     > 6 % (MayWiden) -> MakeCave gives nothing, OpenUp widens Hv x1.4 and looks again. Log "(on a lattice A x B cm, looked at Nx, the dent still past its edge in N% of ways)".
   - Grey / black loose skin: TornHead.Shards' top sheet is wound inside out, so a scalp piece's outside was lit from inside. CarlFlowTorn.cginc tells the sides apart by
     cross(ddx, ddy) of worldPos (not VFACE); the back side is drawn raw (meat, blood). 80's SkinColor filter stays (not the cause).
   - Floating skin (capture 194351: dented 12.6 cm at the break before and after smoothing, HEAD GONE): what is left of it goes down to his jaw (HeadState.Off, HeadJob.Neck:
     a cut 4 cm under the middle, tipped 0.18 along the shot) when a burst comes to a head whose rim was broken off farther twice (HeadRimBreaks), or SmoothWounds still
     finds > 6 cm (neckAsks -> HeadsGoingOff). Log "what was left of it shot off down to his jaw"; status "shot off down to the jaw N".
   - Ribs: InsideReadPostfix acts only when the game works his insides out again (when something of him has gone); our hole came later (status "left out on 1 of 1
     bodies (0x)"). ForceInsides switches OrganXRay.live.insideOf's record off at once, and back. Status "(Nx by the hook, Mx at once)".
   - Split in two (FlowCore.Heads.Hinge.cs; [Interaction] HeadsSplitInTwo, menu "Caved heads split in two"): a head giving way after crushes (HingeSplits: blows 20 %
     on the first crush, 55 / 75 % on the second / third, always the fourth; shots 45 % from the second). Upright plane along the hit (SplitInTwo), the game's cut
     as near the middle and as upright as his trunk lets it (BestCut want 0), nothing put away: the half beyond hangs on a ConfigurableJoint at the bottom of the split
     (HangHalf: 0.8 of the head's reach down the cut face, axis cross(cn, down in the plane); a right-hand turn about a joint's axis is a NEGATIVE X angle (TempHinge),
     so lowAngularXLimit -125 = open, high +2, Y/Z 7; damper 0.006 x mass; kicked open 5-7 rad/s about the hinge, else it stayed shut standing). Both faces get
     a low torn rim (0.019; Tear.Hinge, TornMade.Other on the other bone), the brain is halved by WatchCuts. The loose-part watcher counts it as joined. Let go when a
     side is put away, > 12 cm apart, or he is gone. Bench (boxes): standing it falls open to the limit, on his back ~105, on his side ~110 degrees.
     Log "IT SPLITS IN TWO (crushed in Nx before)", "split in two: 'X' (N kg) hangs on 'Y' at the bottom of the split ...", "the half beyond torn too (N points)",
     "half let go: why"; status "split in two and hanging N (now N, let go N, fallen open at most N degrees)". Untested in the game: the real pieces' shapes and masses.
   - Lag (F9 timings: GPU, mostly blood patches): RoomLightD's median is a 59-comparator sorting network (was 225 compares), tap places from one VP multiply.
82. Owner's test of 81: lag better, grey skin fixed. Split heads too clean, glitching, only diagonal, the game's brain / gore on the split; a destroyed head showed the
   game's flat neck cut and a floating bit of skin; head gore clipped into him. Now (waiting for the owner's test):
   - Hinge (TempHinge: half-head hulls on a jointed chest on a floor): 81's projection + 7-degree side limits held it nearly shut and snapped it back once it
     lay against anything. Now no projection, side play 14 degrees, a weak spring (1.5 x mass) towards 70-95 degrees open (targetRotation Euler(-open): negative
     = the opening side, as the limits), damper 0.03 x mass (swings 3-4 times), kick 2.5-4 rad/s. TouchHim: the half touches every part of him (IgnoreCollision
     false) but those it lay in when cut (ComputePenetration), those once it is out of them (re-checked every 0.3 s). Log "... sprung to N degrees; of N parts of
     him the game kept N from touching it; now it touches all but the N it lay in"; status "touching parts of him it lay in once out of them N".
   - Directions (SplitInTwo): 40 % along the blow, 35 % across it (the struck side, face or back of the head, comes off), 25 % the top of the skull (a lid tipped
     up to the far side, 2.2-3.8 cm above the middle; BestCut's offsets now reach +4.8 cm for hinges and want = Dot(P - hc, N)); plane jittered 0.12. HangHalf
     turns cn round if the game kept the other side as his head. Status "along the blow N, the struck side off N, the top off N".
   - Ragged: both hinge rims 3.6 cm high (were 1.9), sinew strands across the split (Between, 10 x SinewStrands).
   - The game's brain on split faces: BrainRoom read the brain's place through the half that had swung away (9 cm off -> its shapes unused, holes small).
     Now the first good reading of a body is kept (brainMids), and with a half hanging on the game's shapes are trusted. Log "the brain where it was first read" /
     "the game's shapes trusted (half his head hangs open)" in the "skull emptied" line.
   - Neck (down to his jaw): Tear.Neck -> TornLimb over the whole flat cut (meat, low flaps 1.8-3.4 cm, a bone stub) instead of a skull rim (that stood as a collar
     of skin round the game's flat cut), and every other head rim of his (not wounds, not limbs) is taken off when it shows. Log "body N: torn neck of N points";
     status "torn necks N (ours up there taken off N)".
   - Touching him: torn rims also look for his own body / other bodies along the rays to their tips (BloodDroplets.BodyLayer, his head's own parts skipped) and lie
     on them within 6 cm of where met; flesh chunks glance off bodies from 0.12 s after they are thrown (3 times, then they fall through). Status "(and his own body or
     another's: met Nx)", "glanced off bodies N".
83. Owner's test of 82: "way better". Wanted more sinew / flesh bits (splits, crushes, smashes; "anything to make it more brutal"), a sledgehammer that doesn't always
   end in a split, and organs that don't "clip out the back". Now (waiting for the owner's test):
   - Organs: the log showed a body shot in the front lying on his back, the lungs and liver let out of the EXIT openings in his back (facing down) into the floor under him.
     `Pressed` (FlowCore.Organs.cs): 5 rays from 4 cm inside him at the opening, out along it; 3 meeting the floor, a wall or another body within 6.5 cm of his skin = pressed shut
     (his own parts skipped, what lies behind them counts). LookBehindOpenings ("would fall out, but that side lies against 'X'", waits like a wound facing up), ComeOut (even shot
     to pieces), and an organ still in a wound he rolls onto is pushed back in (`Gut.Pressed`, every 0.25 s; `Gut.Of` = whose). Status "kept in as the wound lay against something N".
   - Blows (BlowGivesWay, FlowCore.Heads.Hinge.cs; replaces CavesInstead + HingeSplits for blows): each time the skull gives way it caves in 85 / 45 / 25 / 10 % (by crushes so far,
     x CaveK), else split in two 45 % (only after a crush), else smashed open (Blown / flower / Burst as before). Was: 4 crushes, then always a split. Log "-> SMASHED OPEN: Blown
     (crushed in Nx before)" / "it caves in (Nx now)"; status "blows the skull gave way to: caved in N, split in two N, smashed open N".
   - More gore (FlowCore.Strands.cs): strands carry clots (`Lump`, drawn as a bead), `Between(..., ropes, life)` adds thick ropes of meat (2.6-4.8 mm, stretch 20-48 cm, 20-60 s);
     `HangFlesh` / `HangOffRim` / `HangTag` = shreds hanging off (tails 1.5-7 cm, clot at the end 65 %, 18-48 s, kept above the floor by a ray every ~0.4 s); `TetherChunk` = a thrown
     piece on 1-2 strings that stretch and snap. Split in two: 26 strands over the whole face + 4 ropes, shreds off both faces, 3-5 meat / brain bits out of it; crushed in: shreds
     out of the dent, 3-6 bits (skull, meat, brain); smashed: 4-11 shreds off the rim, ~45 % of skull pieces on strings, 3-7 meat bits; torn limbs 6, flesh torn open 3 (caved 4).
     Throw / ThrowShard return the piece. Status (sinew part) "shreds of flesh hung N, pieces flying off on strings N"; log "... N strands of sinew and N ropes of meat hold on".
84. Owner's test of 83 (captures 214228 strands, 214453 skin standing up, axe): strands didn't look good, skin stood up after many shots, melee reused the guns' round holes. Now (waiting for the owner's test):
   - Strands (FlowCore.Strands.cs rewritten): Strand / Tail are classes with point chains (9 / 6 points, verlet, one-sided length constraints, so they sag and swing; plastic stretch
     `Lm`; snap at L). Pulled out they thin (`ThinNow`) and go pale (sinew 9 + stretch in uv2.x); clots hang; they drip for 25 s; tails fall to the floor. Drawn as Catmull-Rom ribbons
     flaring at their ends; CarlFlowDrops `Sinew()` (uv2.x > 8.5): tube shading, fibres, blood patches, meat (10..11) dark and light muscle with fat. Limbs' strands go through AddStrand.
     Status "sinew strands ... pulled out to at most X.Xx, drips off them N". Test: TempStrand.cs.
   - Standing skin (capture 214453: a 42.6 cm chest hole on a broken-off piece of his chest bone): FlowCore.Open.cs keeps same-chain bones as the hole's bones also when the hole's OWN bone
     is such a piece (`own >= whole`), so it bends with his chest and belly.
   - Gashes (FleshOpen.Gash.cs, FlowCore.Open.Gash.cs; [Interaction] BladeGashes, menu "Blades cut gashes"): the game books a blade's hit as craters with Look.x = 3 (IsBlade56); LookForNewWounds
     keeps each one's line (bladeBuf: Rest + Axis x Wave2.x / .y, else +-2 R x Stretch; depth Cap x CoreC x 0.85). Melee (not bare hands, not blunt) with such craters: FoldChops = one line a
     blow, AddCut: within 2 cm and < 37 degrees of a line it has = that one deeper (Hits) and longer, else a new line (<= 8). OpenWound.Gash opens at once; DiscsOf = capsules along the
     lines (HoldDent), no SinkRound, blade craters under / beside it Cap x 0.05. Depth GashDeep: axe 3.2 cm + 1.4 a blow (<= 9.5 trunk, 0.85 r limb), blade 1.4 + 0.7 (<= 5.5);
     half gape axe 3.5 mm + 0.1 x deep, blade 1.6 mm + 0.065 x deep. MakeGash: his skin as ours (a grid along the longest cut; the polar sheet drew slivers along thin cuts), lips swollen,
     walls GashRows (cut edge, fat, fascia, muscle, a rib where an axe crosses them, bone of a limb, clot floor), wedge-shaped (shallow at its ends; a blade's deepest a third in), a few strands
     across (axe), lids per cut (narrow at the ends). Look = the caved head's (Caved), Clean (blade) = _TornDown.w 3.5: blood close along it, bruise x0.3. No organs in gashes; a gash
     meeting a round hole: the hole keeps its looks; two gashes: one with both's lines. Log "a blade's cut in body N's X: radius, stretch, cap, core, look, axis, wave1/2 -> a line .. cm
     from its run / its size" (first 12: check that the lines run along the cuts), "body N's X cut open by an axe (Axe): N gashes, the longest .. cm, gaping .., .. cm deep ...";
     status (flesh part) "gashes cut N (blows, longest, the game's cuts under them held flat Nx, blade cuts with no line N, melee wounds that weren't cuts N)". Test: TempOpen.Gash
     (axe across / up the chest, katana slash, stab + slash, axe on a limb, an X; green = the game's cut, must not show). Unknown: Wave2's meaning, how the game's sword / knife look.
85. Owner's test of 84: gashes decent, but the skin round them looked bad, no head gashes, sawing his neck showed the game's gore and threw bits, an arm cut gave 4-5 extra
   cuts, blade-severed limbs kept the game's ends, too little fat, neck chops stuck in his chest, the game's wound showed first. Now (waiting for the owner's test):
   - Extra cuts: the game's blade cut (HumanoidTissue.CutDepthAt63 / BladeF60, read from the machine code) is full depth to 0.5 r x Stretch along Axis and ends at r x Stretch;
     Wave2 only trims it. BladeLine took Wave2 alone (30-50 cm lines). Now +-r x max(Stretch, 1) (<= 12 cm), cut to Wave2 where they overlap > 3 mm. And the game books a swing
     as new craters over several frames: FoldChops refits the same line (Refit) within 0.45 s of the blow (OpenWound.ChopAt / ChopCut), else AddCut; matching a wound to a gash
     also by its places (NearPlaces). TakeInGash merges lines through AddCut.
   - At once: postfixes on HumanoidTissue.BladeSet56 and AddTear (GameHooks.BladeSetPostfix: WoundsTouched, BladeWoundAt, NoteBodyWounded); wounds looked for every frame for
     0.35 s after; the first gash or the same swing waits for its shape in that frame (Work.Wait(45)).
   - No bits from blades: blade craters (bladeBuf Cut) are left out of Burst / OrgansStruck / blast sprays (LookForNewWounds). Status "blade cuts thrown no bits (X cc)".
   - Head gashes: OpenShot lets a melee blade's wound on his head through while the head isn't broken (bones 4: scalp rows fat, galea, outer table, diploe, inner table);
     removed when the head breaks; HoldDent accepts head craters for them. Status "on heads N".
   - Look: gape axe 4.5 mm + 0.13 x deep, blade 2 mm + 0.075; fat thicker and fresh yellow (CarlFlowFlesh layer 0.7-0.75 = cut fat); lattice margin 4.2 cm; axe strands 65 %.
     CarlFlowTorn.cginc gash branch (_TornDown.w 3.3 axe / 3.6 blade, TornRim.Gash): blood along the lips and fine drops only, no bruise patches or runs out on the sheet.
   - Blade-severed limbs and neck (FlowCore.Limbs.Clean.cs): WatchParts (FlowCore.Strands.cs) sees a new slice right through with BladeInHand() and no Chop of ours on him
     in the last second (ownChopAt) -> CleanCut: arms / legs, or Head / Chest within his neck (5.5-17 cm under the head's middle), get a LimbTear with Clean = true and
     Parted: TornLimb.Rim(clean): low skin lip, meat cut flat, a fat ring (edge < ~0.9 cm, _TornDown.w 1.2 = TornRim.CutEnd: fat x0.95, little blood), bone cut flat (white ring,
     marrow), no shreds, no hanging flesh; strands x0.3. Log "body N's X cut through by a blade: cut ends of ours on it to come" / "...: the game's own ends (why)"; status
     (limbs part) "cut off by blades N (cut ends made N, left to the game N)". Test: TempLimb.Clean.
   - Sticking: a chop whose meeting point the game didn't give is placed where its blade is now (not the far side of the part: neck hits went into the chest), at the neck
     (NeckAt: 4.5-20 cm under the head's middle, within 8.5 cm of the line down) it doesn't stick, nor if it would have to move > 14 cm (was 75). Log "the Axe doesn't stick: it
     met him at the neck ..."; status (stuck part) "not stuck after all N".
   Status of the gash part: "gashes cut N (blade hooks N of 2, blows N, the same swing going on N, on heads N, longest ...)". Tests: TempOpen.Gash (cases 6-7 on a head).
86. Owner's test of 85 (captures 165210 arm split lengthwise, 165359 neck gash band, 165814 severed head): skin round gashes looked odd, too little fat, wanted
   skin layers that a harder swing cuts through, an outline round our gore (worst on heads; owner: "from now on, check for it"), axes cracked heads open, the neck
   too easy to cut, the game's gore on beheadings and on some arm wounds, gore seen through the held gun. Now (waiting for the owner's test):
   - Outline (rule: every gore change is benched for it, TempOpen.Outline): our sheets (gashes, caved heads) drew his skin and the game's blood on it themselves, a
     little darker, cut off straight where the sheet stopped. New shader Hidden/CarlFlow/TornSeam (CarlFlowTornSeam.shader = Torn + GrabPass `_CFGoreGrab`,
     CARLFLOW_SEAM; seamMat, queue 2503, only on Caved / Gash rims): the sheet's outer band shows the picture under it (the game's own skin and blood) and turns
     into ours raggedly (gash: 1-2.6 cm in from its edge, and everything farther than ~2 cm from the cut; caved head 0.5-1.45 cm: its sheet reaches only 2 cm past
     the dent). TornHead.Part.FromOuterEdge: a sheet edge cut straight (other part's skin, lattice end) counts as its outer edge. Bench, his skin red and glossy:
     step where ours begins 110 -> mean 8-15 (p95 10-20; 58 side-on at a caved head, where the bench's sheet has no game film: white band, a bench thing).
   - Skin layers (FleshOpen.Gash.cs GashRow, 13 rows): epidermis 0.4 mm, dermis to 2.4 mm, fat (thicker: belly 2.2 cm, ribs 1.4, limbs 1.0, scalp 0.3),
     fascia, muscle, bone; the floor is the layer the cut stopped in. CarlFlowFlesh layers derm 5.5-6.5 / epi > 6.5. Depth by how hard it was swung
     (TrackSwing: the blade's speed, kept 0.15 s; strength (v - 4) / 16): axe 0.8 cm + 5.2 x s^1.2, blade 0.35 + 2.9 x s^1.3, at least 30 % of the game's cut.
     Bench TempOpen.Layers (1.3 mm: dermis only; 8 mm: fat; 6 cm axe: fat and muscle).
   - Axes on heads: a blade's skull blow makes no dent (teeth only; log "struck by a blade: J -> it cuts, no dent"); an axe's part cuts add (0.14 + 0.36 x share)
     to Hurt (was more).
   - Neck: postfix on `CutBody.BoneCost937` x NeckToughness (3, menu "Neck toughness", 1-10) at the neck.
   - Beheading / arms: WatchParts finds the two pieces by which side of the cut they lie (CutSides: at the neck the other side is his chest; cut lengthwise both
     halves came back as the same piece and the cut was skipped for good); our wounds the cut runs through are taken away (DropOpensAcross); neck ends have a
     backbone and windpipe; cut lengthwise (Stretch > 2.4) no round bone end.
   - Gun: weapon materials (not the arms', not skin / blood shaders) are put at queue 2505, after the gore (FlowCore.GunOver.cs, every 1.5 s); Pit and Hollow clear
     their stencil bits first. F9's info.txt lists the weapon's renderers and the cameras. Cause not proven.
   Log "the weapon's 'X' drawn with 'M' (shader, queue, layer): now at 2505", "body N's neck cut through by a blade: cut ends of ours on it to come", "body N's gash in
   its X was cut through: taken away"; status (gash part) "swings measured N (hardest N% of a full chop), sheets of skin going on into his without a line N, weapon
   materials drawn after the gore N", (limbs) "neck harder to cut: bone there cost x3.0 Nx (hook 1; ...)".
87. Owner's test of 86 (gun fix works; captures 181413 / 181820 chest holes, 181530 caved head, 182356 / 182825 gashes). Now (waiting for the owner's test):
   - White outlines (caved heads, every melee wound): 86's GrabPass came back plain white in the game (capture 181530: (255, 255, 255) where the band is, a hard
     edge outside it). CarlFlowTornSeam.shader now blends (Blend SrcAlpha OneMinusSrcAlpha, alpha = 1 - Seam) over what the game drew. Don't go back to a GrabPass.
     TempOpen.Outline: gashes 0; the caved head's "bloody" case still shows a pale band in the bench only (the bench paints his body red, but our sheet has no film map
     there; in the game it draws the game's film, GameBlood).
   - The "rash" round gashes: a gash's sheet is see-through but for one wet rim of blood along its lips (sheetA, _TornDown.w > 3.15): no specks, blots or bruise.
     HoldDent shrinks the game's cut under a gash to 3 mm, no sink round it.
   - The game's ribs in deep holes: OrganXRay draws his insides after everything solid whenever another game wound faces the eye, and they stood in front of his
     sunk-in skin. CarlFlowPitGuard.shader (FleshOpen.MakeGuard, guardMat 2500 / guardBackMat 2501): a sheet 3 mm outside his skin as it was before it was dented,
     depth only + stencil bit 16, so the ribs fail the depth test; at 2501 the depth is put back to his skin as drawn and the mark cleared. The game's gut at 2499.
     Status "guards over his sunk-in skin against the game's ribs N (sunk in at most X cm)"; log (first 16) "body N's insides drawn again for the game's (exit) wound in his X".
   - Arm shot off cut into his hip: the game's blade (Chop) was 32 cm wide from the side the shot came; now as wide as the limb (1.2 x its thickness + 8 mm, 3.5-11 cm),
     coming in from the side away from the rest of him (BladeWayIn). Log "... torn off by ...: ... (blade N cm wide for a limb N cm round, coming in <from>)".
   - A broken head broken again grew more gore (its rim made anew at the old height, petals stood up as a wall): Retear never makes more than stood: each break lower
     (0.82 x the old height, <= 3.6 cm), petals that were folded out are blown off (2 cm rim), fewer shards (6 - 2 per break).
   - Beheadings and him cut in half kept the game's ends: the game's cut mesh holds only the parts cut, and at his neck it made the stump's face in another frame than the
     head's (log "no face of that cut in its mesh"). LimbTear keeps the cut in each piece's own space (Rel: SP/SN, OP/ON, OffToStump); each side is looked for in its own
     piece's frame; a face the game didn't make is copied from the other side. His trunk cut through (Chest > 17 cm under the head, or belly): TornLimb.Rim trunk face
     (30 rings, up to ~50 cm), CarlFlowTorn TrunkInside (_TornSec0-3, _TornOrg0-4): fat, muscle wall, ribs (bone ovals with marrow), breastbone, backbone with cord,
     arches and back muscles, lungs, heart with its chambers, mediastinum; belly: kidneys, aorta, cava, cavity. TornLimb.Across: a side through the middle made a far
     hit (a 31 cm spike down the stump). Log "body N's Chest (his trunk: cut in two there) cut through by a blade: cut ends of ours on it to come", "keeps the game's own
     end: ...; (the stump on bone N, ...)"; status (limbs) "cut off by blades N (of them through his trunk N; cut ends made N, of them faces the game didn't make copied
     from the other side N, ...)". Tests: TempLimb.Trunk, TempLimb.Clean.
   - Exit wounds of our own (FleshOpen.Why 7, OpenWound Kind 7, TornRim.Exit, _TornDown.w 2.2): made at once where a round went out (not blasts, gashes, head gashes),
     ExitWide (rifle round ~3 cm, three ~5); split open in a star (4-7 tears), edge turned out, dark channel in; only a wet rim of blood along the turned-out lips is ours,
     the rest see-through (his skin, the game's blood). The game's exit crater under it 3 mm. Status "exit wounds of our own N". Test: TempOpen.Exit.
   - Lag with big melee wounds (log: Sanguine's worst frame 49-55 ms with every swing; "3 of 6 in the frame of the blow" = the 45 ms wait ran out): only a gash's FIRST
     shape is waited for in the frame (<= 30 ms; caves unchanged); later blows and the same swing keep the old gash until the new one is ready (the game's cut is held
     flat at once anyway). MakeGash 119-262 -> 48-93 ms in the editor, pictures pixel-identical: TornHead.Part.FromOuterEdge in arrays with its own heap (was
     Dictionary + SortedSet, 30-110 ms), the outline steps on where far from every cut, sheet triangles / wall rows / outline on all cores (Parallel.For, added in the
     same order). HoldDent: the game's readings pack its wounds themselves (SurfaceDepth -> Pack when not `packed`) but read the sink from sinkShare (only
     UploadSink makes it), so between readings only UploadSink (Mark); Upload + Show once at the end (was up to 6x). Status (caves part) "... in the frame of the blow
     (that frame waited at most N ms; gashes made anew without waiting N)", (holes part) "the game's dent held to them Nx (drawn anew Nx; ...)".
88. Owner's test of 87: ribs and outlines fixed ("awesome": leave them). Now (waiting for the owner's test):
   - Shape on big chest holes (capture 20261216-205401: black stair-stepped lines along the lattice below the hole): CarlFlowPitGuard's put-back pass 1 set the
     depth far over the GUARD's outline, pass 2 put it back only where the dented skin drew; in the slivers between, the pit's walls showed. Pass 1 of the put-back
     material now draws at the dented positions (Clip(v, _GuardBack < 0.5, ...)). A pink oval glow on the belly in the same capture: cause unknown.
   - Faint red tint round melee wounds: the seam sheet's see-through part still drew (alpha ~0, add pass, shadow). CarlFlowTorn.cginc (CARLFLOW_SEAM) clips where
     Seam > 0.995; gash sheets cast no shadow (MakeRim).
   - Floating strings (capture 205811): strings and shreds on a part put away (shrunk inside him) hung where that part was. UpdateStrands lets go of them
     (awayNow: goneParts' transforms; a string keeps only its end on him). Shreds (HangTag) go out and down, never up (way.y <= 0.1), and are held outwards only
     their first 0.35-0.65 s (Tail.HoldUntil): they stood up off heads like hooks. Status (sinew part) "let go of parts put away N".
   - Melee not deeper with more hits: AddCut takes a blow as the same line within 3 cm and 50 degrees (was 2 cm, 37); a blow across a line (< 1.5 cm) cuts that one
     deeper too and starts as deep; each hit after adds 1.7 cm (axe) / 0.9 cm (blade), was 1.2 / 0.5.
   - The game's gore for a split second: up to 3 new holes a frame begin (was 1: a shotgun's entry and exit came a frame apart), and his insides are left out in the
     frame BeginOpen starts it (HideTissue, LookWhetherOut, ForceInsides; was the next 0.12 s look). Status "the game's insides left out in the frame of the hit N".
   - Caved in, then split in two: CaveStands dropped the cave gore once h.Done > 0. Now HeadState.Hinged (set in BreakHead for a hinge) keeps it while the head only
     hangs open (HingedOnly: Done == Blown, not Off); HangHalf -> SplitCaves -> CutCave: the rim, its pit and guard keep only triangles on the staying side (KeepTris;
     TornRim.PitPart / GuardPart kept for that), a copy of the rest goes onto the hanging half's transform (CaveHalf, MovedPart, Pose3 of that moment), both
     TornRim.Split = never made anew, StaysOpen keeps them while HingedOnly. Log "caved-in head split in two: its gore cut along the split (N triangles left ...)".
   - Deeper caving (owner: "completely crush his face in after enough hits"): BlowGivesWay up to 7 crushes, 90 / 75 / 65 / 55 / 45 / 35 / 25 %; CavesInstead blows 7,
     shots 3; each crush 1.2 cm deeper and 1 cm wider than the last (blow path in Heads.cs), merged into one dent from 4.5 cm + 1 cm a crush (to 8.5), grows to 13 cm half
     width, 0.97 r deep (LayCave 0.98 r - floor); BeginCave CavA/B to 14 / 14.5 cm, Hv to 24 cm; FleshOpen.Drape follows to ~0.88 r (was 0.72). Bench TempOpen.CaveDeep:
     green as before (a few pixels).
   - Him cut in half, the lower half the game's: cause NOT found (log: both ends made, 12600 points each). Trunk ends never move bone (StaysOnLimb returns at once:
     the same swing cuts his arms a frame later). DebugLog 1.2 s after: "body N's trunk ends a second on: the side that stays ('piece'): <bone, active, drawn, at,
     nearest piece>; the other ...". F9's info.txt lists every torn / cut end of the nearest body the same way (RimSay).
89. Owner's test of 88: him cut in half: the lower half still the game's, and the top half "layered over it, you can see the game's gore through it"
   (capture 20261216-223344: the game's flat face, bone and vessel rings on the lower half). Log: "trunk ends a second on" showed ends with 0 triangles (both, body 23)
   and 3464 of 24000 (body 28's lower one); the other piece of a cut near his neck is 'Head' (the game gives that slice to the head). Now (waiting for the owner's test):
   - Trimming: TornLimb.Rim drops what lies > 1 cm past any other face of the same bone (Others); a face with this one's own middle past it no longer counts
     (it cut whole ends away), his trunk's ends are never trimmed, and ClipRims (heads cut again) skips trunk ends and planes past a cut end's own middle.
     The "torn ends of" log line now gives each end's triangles, how many other faces trimmed it and whether the game made each face.
   - FlowCore.Limbs.Hide.cs: under every cut / torn end of ours (EndCover, from the faces FindLimbEnds found) the game's own gore is taken away: the CutFace
     triangles of its cut mesh on that face (again when it builds the mesh anew, MeshSig), its skin flaps there (points on 'Flap hang' bones), its bone and
     vessel stubs (BoneEnds1040.drawn / drawnV GameObjects within the face, SetActive false, every 0.2 s), and with his trunk cut in two his insides and torn
     skin as for a hole (cutOpen -> UpdateInsides / ForceInsides / HideTissue). When the end of ours goes: cb.SkinStale = true (the game builds its mesh anew)
     and the stubs come back. Log "body N: under N cut ends of ours the game's own face taken out (N triangles) and its flaps of skin there (N)"; status (limbs part)
     "the game's own gore under our cut ends taken out: faces N triangles, flaps N, bone and vessel stubs at most N, given back Nx; trunks cut in two with ours N".
90. Owner's test of 89: the lower half is ours now, but the game's gore still showed through both halves and through beheadings; partial cuts kept the
   game's walls. Owner then picked from my ideas: the jaw broken loose and skin peeled off first (later: fingers, slit throat, sucking chest wounds,
   spine pulled out, stripped to the bone, blood settling in the dead). Now (waiting for the owner's test):
   - Showing through: the game has a SECOND copy of its cut faces: CutSkin.Lips938 builds `CutBody.LipsMesh938` (two, swapped in turn), drawn by
     `CutBody.ExtrasSmr938` with the faces' materials, its film (FilmOver938) and his inside (InsideOf970); and it builds its cut mesh anew many times
     a second while a cut settles (each new one showed for a frame). A postfix on static `CutSkin.Draw(CutBody cb, SkinnedMeshRenderer smr, Mesh skin)`
     (GameHooks.CutDrawPostfix -> OnCutDrawn) strips both as they are built (StripUnder / StripMesh, wider face test); the drawn meshes are still
     checked every frame. Log "under N cut ends of ours taken out of the game's second copy of its cut faces '...' (its film and the inside), as it
     was built"; status "... of its second copy (film, inside) N ... (right as it was built Nx, hook ...; found in the frame Nx)".
   - Beheadings: where the game's cut mesh holds no face on what came off (the head's piece not among its bones), the face that stays is turned over
     and carried by that piece's own transform (FindLimbEnds, LimbTear.OffHow). Log "torn ends of ... ; the end on what came off: made on 'X' itself
     (...)" or "none (why)".
   - Partial cuts (FlowCore.Limbs.Part.cs, SlotCut): a Slice with HasCut and neither Split nor Detached: the game's slot walls (CutFace triangles near
     its plane, taken by a cover that keeps them, EndCover.Cut) are drawn by us: the same triangles made finer, in the clean-cut look (fat along his
     skin, meat, bone where the cut reached it; trunk: his insides by where they are); made anew when the walls change, gone when it goes through.
     Log "body N's X cut part way through by a blade (...): its walls drawn by us (...)" or "...: the game's own walls (why)"; status "cuts part way
     through with walls of ours N (made, made anew, went right through; the game's wall triangles taken N)".
   - Skin peeled off (OpenWound Kind 8 = FleshOpen Why 8; [Interaction] SkinPeeling, menu "Skin peels off in flaps"): pellets that hit along his skin
     (graze = (0.62 - cos of the eye -> hit way against his skin's normal) / 0.40; pellets going out 0.8) make the wound a peel when graze-weighted
     cc > half of its cc; PeelRest = the way they went (rest space; PeelUV turns it into the lattice). Outline a long strip along that way (PeelDiscs,
     PeelWide: trunk 2.4-5.8 cm, limbs 1.8-4.2), no SinkRound, lattice 2.6x its reach; shallow (Floor 0.6-1.5 cm: Layers' Why 8 branch = his fat,
     beaded and bloody, muscle in patches); no ribs, backbone, limb bones, strands, organs (UnderPeel keeps LookIntoTrunk's openings there at 4 mm).
     The flap (FleshOpen.PeelFlap, 17 x 15 grid, not the spokes: theirs crossed over the hole): what lay uprange of a hinge line across the far end
     (0.45 of the half width in from the end, curved a little with it), folded back over his skin past it, or as he lies turned up and hanging
     (PeelTurn = atan2(n.Down, h.Down) about the hinge, <= 2.6 rad; stiff below a pull of 0.25), sagging, narrower to its torn end, ragged sides,
     cupped; skin side kind 0, raw side kind 6 (new in CarlFlowTorn.cginc: fat in yellow lobules, thin red between, pale dermis patches, red meat at
     the torn edge, blood blots: as dark and bloody as the fat in the hole), torn edge band kind 1; opening, it peels back from where it lay (Shut).
     Hangs: made anew when he is turned. A later straight-on hit (> 6 cc) on it makes it an ordinary hole. Log "body N's X SKIN PEELED OFF by a shotgun
     along his skin (N% of C cc hit along his skin): a strip A cm across, B cm deep, the flap L cm long hanging off (D degrees from lying back) /
     folded back over his skin"; status (flesh part) "skin peeled off in flaps N (hanging off N, the longest flap X cm)". Bench TempOpen.Peel (standing
     shot down / sideways / up, on his back, a limb, face down: no green) and TempOpen.PeelEdge (no flap: nothing of ours shows past the wound's edge).
     Unknown: how often real pellets count as along his skin (the eye -> hit way stands for the shot's way).
91. The jaw broken loose (owner's pick, with the peel; FlowCore.Jaw.cs + FleshOpen.Jaw.cs; [Interaction] JawBreaking 1, menu "Jaws torn loose"). Waiting for the owner's test:
   - Hits to his lower face add up in HeadState.JawHurt (JawShare: under his lips (MouthAt), across his mouth, in front of his head's middle): pellets cc / 120, a blast cc / 90,
     a bullet min(0.08 + cc / 60, 0.34) + more over 60 cc (AK ~3, 9 mm ~4-5), blows min(J / 420, 0.6) x the share on his jaw (sledgehammer ~2; from 25 J). Tears at 1 when that hit was
     mostly his jaw (pellets / blasts >= 50 % of their cc, bullets 35 %), else his head goes on as before. JawShot in HeadShot, JawBlow in HeadBlows; not on broken / hinged heads.
   - The game has no jaw bone in his skin and one flat cut can't take it alone, so TearJaw: a Cave with Jaw set (LayJaw: deep from just under his upper lip to the bottom of his
     head, his mouth's width; full to 0.8 of High, else no room for his upper teeth under our sheet), the skull opened there. Later dents leave that gap alone (InJawGap). The
     head's one Kind-6 OpenWound becomes the jaw's (JawGore; IsJaw, WaitNext = shown in the frame of the hit); caves' crack gore made on that head before is replaced by it.
   - FleshOpen.MakeJaw: his skin as ours over the dent (the caved head's polar sheet, seam band, TornSeam) with a notch where the jaw was: torn meat round its edge, the lining of
     his mouth inside (point kind 8, mucosa), his upper teeth out from under his lip (kind 7, up to 12; JawMissing = knocked out before). Drape(true) for the jaw: the 3x3 least of
     the game's depth first (its press goes 4-6 cm in over one 2 cm row: our sheet between lattice points cut that corner and lay behind his skin, a grey ledge along the top
     of the gap); Reaches is measured on the game's own depth (on ours, the see-through edge lay on the game's dent: green specks).
   - What came off (Piece, its outline the notch's own): chin and lower lip, torn meat, lower teeth, tongue. HangJaw: a GameObject of its own (layer 2, Rigidbody 0.35 kg, an
     oriented BoxCollider round it (JawBox*), told to hit floors) on two ConfigurableJoints at its top corners (linear limit 3.5 cm, turning free), pushed down and out; drawn as
     a TornRim with JawPiece (no FindWhatItLiesOn / LieOn / swing: it lies on things as a body; soaks at most 0.16, skin H 6 mm so its blood thins off the torn edge). Touches his
     body once out of what it lay in (JawTouch), never his head or the player. Strings of sinew (9 x SinewStrands) and 1-2 ropes of meat across the gap, 3 shreds, 2-4 bits
     (one bone) thrown, some on strings. Falls off when his head breaks / is gone, pulled > 7.5 cm, or after 40-90 s; lies 90 s more. 8 at most.
   Log "body N's jaw hit: X cc of the Y (pellets); at N% of tearing loose -> IT TEARS LOOSE", "jaw struck: J, N% of it on his jaw ...", "JAW TORN LOOSE by ...: his lower face
   pushed in ...", "jaw gone from his face: a gap A cm across, B high, ... N upper teeth showing ...", "jaw hangs off his face: ... a box ... on two joints to '...'; N strings ...",
   "jaw fell off: why (it hung N s)"; status "jaws torn loose N (by shots, by blows; hits on jaws; hung on, fell off, strings across; now hanging, lying loose)". F9's info.txt:
   "his jaw torn loose (the gap in his face)" / "(on a body of its own)". Bench TempOpen.Jaw (3 sizes, the game's press as LayJaw lays it): 0 green px in 12 views, step where
   ours starts mean 8-13 (caved heads 8-15), upper teeth 12 / 5 / 10. Untested in the game: the joints and box on a real head, how often shots count as on his jaw.
92. Game 0.10.148b (owner moved everything to "...\Project C.A.R.L. 0.10.148b Rogue Researcher Windows\Project C.A.R.L. 0.10.148b Classified Researcher Windows";
   ship.ps1's $g points there) + owner's test of 90/91. Waiting for the owner's test:
   - The update: no hooked method changed; HumanoidTissue+Crater gained `Nullable<AnimalWound> Animal` and is no longer blittable: its wrapper is now a boxed
     class (Il2CppReferenceArray reads copy it, writes copy it back), so `var q = items[i]; q.X = ..; items[i] = q;` still works, only slower. Drop gained
     `Byte Held` inside padding (size 64, offsets the same). If crater loops ever show up in the cpu line: read them raw.
   - Jaw (owner: "not deep enough, hangs on to his face"): Deep clamp(0.8 r, 5.5-8.5 cm), Drape(true) slope 3.2 and soft cap 0.78 r / 0.16 r (caved heads unchanged);
     the piece hangs 8.5 cm (JawDrop, joint limit), comes off past 13.5 cm, thrown down 1.2-1.8 m/s, two thick meat straps at the hinge corners. The game logged "0 upper
     teeth showing" (Teeth skips a tooth with no room under his lip: the shallow dent there); maybe fixed by the deeper dent. Bench TempOpen.Jaw (deep 6.8 / 6.0 / 8.0, drop 8.5 cm):
     green 0, upper teeth 10 / 4 / 8.
   - Stabs (owner: "very small"): GameHooks.StabPrefix sets LastStabAt; FoldChops within 0.5 s: at least 3.5-6 cm deep, the line at least 4.5-6.5 cm. Status (gash part) "stabs cut deep N".
   - Sawing flash (the game's walls for a frame): part cuts are scanned every frame and when the game builds its cut mesh (PartCutsOnBuilt from OnCutDrawn), and a cut
     that went through keeps its cover 0.8 s (InThroughGrace) until our cut end shows.
   - Him cut in half (owner: "a sheet of gore, you can see inside him"): TornLimb trunk faces reach out to his skin read at the cut (up to 1.35x the game's face: between
     them one looked into him), and his insides sag out of the cut in soft lumps up to ~2.5 cm, creased between, fat ring proud. Bench TempLimb.Trunk.
   - Gunshot holes' "rash": the wound rim (_TornDown.w 2) is a wet ragged rim ~0.5 cm along the torn edge, a few spots, a little bruise at the edge, his skin beyond; few dark dots.
   - Caving outline (captures 134926 / 134949: a 25 cm sheet over a 1.5 cm dent, paler than his skin and pink-blotched, a ring round his head): the sheet carries the game's
     dent depth (FleshOpen.Cave GameD -> "soft" = m x 0.01 + 1e-6, < 0.001 so it stays a sheet); CarlFlowTorn (seam): where the game draws < ~2 mm only our blood, tears and
     bruise by the splits show (caveShow), the rest is see-through. TempOpen.Outline caved head: green 0, bloody step p95 13-20 (was 13-52).
93. Owner's test of 92: the jaw "just a flap of flesh", no collision with his face, an outline round it; the game's gore still flashed when sawing; cracked-open heads
   glitched; caved-in gore went when the jaw came off; caving not realistic enough. Outlines and gunshot hole edges fixed (leave them). DebugLog switched on in the owner's
   config. Now (waiting for the owner's test):
   - Jaw (FleshOpen.Jaw.cs JawPiece rebuilt): a real lower jaw: bone arch and rami (distance fields, surface nets), meat torn off it, gums and the lining of his mouth,
     lower lip, tongue (kind 8.3, papillae), floor of the mouth, lower teeth. Collides as 3 boxes (JawBoxes: chin, two rami) that hit floors, his body and, once out
     of it, his head (JawTouch). Status (jaw part) "came out of his head and lie against it N". Bench TempOpen.Jaw: green <= 9 px, step where ours starts mean 13.5.
   - Caves kept with the jaw: the jaw is its own Kind-6 wound (IsJaw) beside the head's cave wound (CaveGore never takes it; each one made anew nudges the other).
     Each sheet leaves the other's region out (FleshOpen Others / Mine*, LeaveTheirs: elliptic regions, the jaw's wins; the cave lies 0.9 mm behind in the overlap; a
     skirt of skin 14 mm down along the cut so no gap shows); cracks and the main split stop there; Reaches goes to the lattice's end where the jaw's region begins.
     Seam (CarlFlowTorn): where the game's dent is 3.5-6 mm or more our sheet is solid (deepHere). Status "caved-in gore kept beside the gap N". Bench TempOpen.JawCave
     (jaw + a cave 7.5 / 5 cm above it): green 380-560 px (crack tips), 1.2-4.2k in the extreme case (a 7 cm cave right above the jaw: the split's lower tip).
   - Sawing: the game's cut meshes are looked at once more right before a camera culls (postfix on Camera.FireOnPreCull -> OnPreCull, once a frame, only while ends
     or part cuts of ours exist). Status (limbs) "only right before a camera drew it Nx, hook N": > 0 = what flashed was built after our LateUpdate.
   - Cracked-open heads (hinge): a half is never made to touch a part of him it still lies in (after 8 s it was: the two pushed apart against the joint every step); a
     part it touches that it gets > 12 mm into is left alone again till it is out (Hinge.Touch). Torn rims' swing reads the bone's velocity smoothed over 60 ms (his
     parts move in physics steps, frames at 144 fps saw still, jump, still). Status "left alone again as it got deep into one N, frames it spun against his head over 25 rad/s N".
   - Caving look (FleshOpen.Cave.cs): from 3.2 cm deep his brain is pushed up into the split (Pulp lumps + its floor rows: pit layer 8 / 8.3 in CarlFlowFlesh.cginc,
     grey-pink folds, blood in the grooves, mashed in places); the skull's edge breaks in steps, each piece sunk its own way; up to 8 wider plates of skull driven in;
     scalp tongues 5 mm thick, at most 2.7 cm, none standing out, at ~60 % of the places, their underside kind 6 (caves: bloodier). Benches TempOpen.Cave / CaveDeep
     (green a few px at the tip, as before), Outline (caved head bloody seam p95 13 / 20 / 14, as before).
94. Owner's test of 93: new caving "looks really good", jaw "does look good now" (leave both); the jaw still went through him, the gap's look didn't match the
   jaw, outlines back in dark rooms, chest gore late with the sledgehammer (fine after a few hits), a "rash" (sentence cut off), a weird shape at split heads'
   ends, caves partly rectangular, small falls / pushes opened big wounds, cave brain unlike the one that falls out. Now (waiting for the owner's test):
   - Falls: no wound of ours opens without a blade crater or a stab when nothing was shot or blown (OpenShot); a fall (FellLately) of any hurt body (HurtBefore:
     shot < 120 s ago, crushed, head state, a hole of ours) makes the game's fall wounds small (QuietWounds). Log "body N fell or was pushed over / was knocked
     (no blade, no shot): the game's X cc of wounds for that made small / left to it, nothing torn open"; status "falls and pushes that tore nothing open Nx
     (knocks with no blade Nx)".
   - Chest delay: a blunt blow on a body (NoteImpact's struck path, BodyBlowAt) makes UpdateChunks look for wounds every frame for 0.5 s (blowWatchTo), as head
     blows did.
   - Jaw collision: the two joints had enableCollision false, which stops ALL contact between the jaw and his head. Now true, and the game's oversized head shape is
     never touched by it; JawFace puts colliders of ours on his head (layer 2, on `stay`, its mass / inertia kept): skull ball (0.9 x the nearest skin of 6 rays via
     RestHit), a face ball if his face stands out past it, a neck capsule. Hang log "...; his face made solid for it: skull a ball of X cm ..."; status "his face made
     solid for them N".
   - Jaw gap (FleshOpen.MakeJaw zones 1-2 = kind 8.6, H = 0.10 + the lining's signed distance in m, TornRim.JawGap -> _TornDown.w 3.05, _TornGap = its middle):
     CarlFlowTorn's 8.6 branch: torn muscle as the jaw's own (bundles down, pale sinew, fat specks, clots, little coat) going over per pixel into the lining of his mouth
     (pink, ridges across the roof, dark down his throat). The sheet round the gap: no dots or blots, one wet coat close to the gap with runs DOWN from it only, raw tears
     only where stretched most, a narrow bruise. Bench TempOpen.Jaw: green <= 6 px, step where ours starts mean 9-14.
   - Outlines in the dark: CarlFlowTorn LightingTorn holds the reflection probe on our skin to 1.4 x the room's ambient (a probe made in a lit place made our rolled-in
     skin ~1.6x his in a dark room); rims take his skin's lightProbeUsage / reflectionProbeUsage (MatchHisLight; Renderer.probeAnchor is stripped: not used). Log
     "torn rims lit as his skin: ...". Bench Outline unchanged (it's lit brightly, so it can't show this).
   - Caves (FleshOpen.Cave.cs): skull edge pieces ramp over their last 3-4 mm and their breaks run slanting down the wall (Broken(r): bilinear, was Floor steps with
     square corners); scalp layer depths / borders wander per row, deep rows wobble, never folding (lastD); skull plates bent along 5 points, uneven width, rounder edges
     (Bar flat 0.12, uneven 0.75; were straight box bars). Brain (CarlFlowFlesh layer 8): as the organ shader's brain: pink-beige folds ~1 cm, red-brown grooves,
     vessels, blood in patches.
   - Split heads' ends: CutCave / CaveHalf drop the cave pit's lids within 2.5 cm of the split (KeepTris / MovedPart lidGone): cut open there, the lid's flat backstop
     meat stood in the open split as big pink and grey shapes.
   - Stripcheck caught Renderer.probeAnchor and Collider.get_includeLayers (stripped): never read includeLayers (HungJaw.Touch keeps what was set).
95. Owner's test of 94: new caving and the jaw look good (leave them), most fixed; still outlines, a "rash" round caved heads, a hole on sledgehammer hits to his
   chest, smears that add blood, a jaw too hard to tear off. After these the new gore counts as done; then the other ideas (fingers, slit throat, sucking chest
   wounds, spine pulled out, stripped to the bone, blood settling in the dead). Now (waiting for the owner's test):
   - Outline / pale band round holes (capture 20261217-200746: 185 where our skin turns over the edge against 135 on his skin): the probe's grazing (Fresnel)
     reflection. LightingTorn: on every wound's skin (_TornDown.w > 1.5) the probe reflection goes down to x0.12 where it is seen edge-on (1 - n.v 0.45..0.85);
     face-on it stays (cut everywhere, our sheets drew darker than his skin). TempOpen.Outline can't judge this: its stand-in skin is Standard, with the same sheen.
   - "Just a sort of red line around the wounds" (holes, w 2): the wet rim's width now wanders along the edge (a slow noise: down to the torn edge alone, up to
     ~1.3 cm) with a sharp edge (a soft one mixed dark red and his pale skin into a grey haze), and runs go down from the lower side (`_TornGap` = the hole's middle, now set for every rim: the block is shared; w 1 for holes, caves and the jaw).
   - Caved heads' "rash" (capture 200441: blotches with holes and dark dots over all the stretched skin): the cave branch (3.0) now as the jaw's gap: a wet rim along
     each split (sharp-edged), runs down from it tapering out before the sheet's see-through band (cut off there they were a line), one smooth patch of blood
     only where the skin is stretched most (taut > 0.8), a light bruise right at the splits (wider, it drew as grey smudges); no inner blotches, few dots.
     Bench TempOpen.Outline: no line where ours starts, green 0; Many: a hole's turned edge 140 against his 162 (darker, not paler).
   - Sledgehammer on the chest: the game's blunt cut under our dent was kept at 1 cm: a 2 cm red hole in the middle of a clean dent. QuietWounds now 3 mm (falls too).
     A first blow >= 300 J x CrushK-factor gives way at once. Status (crush part) "chests given way N (at the first blow N)".
   - Jaw: it hangs at its joint limit (8.5 cm), and needed 13.5 cm to come off, so only its 40-90 s timer dropped it. Now pulled 11 cm, jerked (> 3 m/s against his
     head at the end of its strips, after its first 0.6 s), or its strips wear through (Wear: 0.03/s hanging, + 0.6 x (relative speed - 0.5 m/s) x how taut), or
     20-45 s. Log "jaw fell off: jerked off (N m/s ...)" / "the strips it hung by worn through (swung at most N m/s on them)"; status "fell off N (jerked off N,
     worn through N)".
   - Smears moved blood twice: things dragged through a pool picked blood up (carry) without taking it out of the pool, and the game's floor smear pieces added
     x130 its film on top. TakeUp (FlowCore.Falls.cs): a negative splat where it is picked up, at most what the wetness map shows less what was taken since it was
     read (the sweep's tally, sweptFrom). The carry and the game's floor pieces over wet floor (they move that pool's blood; on a dry floor they are still the blood on
     his skin). Status (falls part) "smears took N ml out of pools to lay it (the game's smear pieces moved N ml instead of adding it)".
   - Bundle build: Unity.exe returns at once when started from PowerShell with a bare `&`: wait for it (`| Out-Null` as bench.ps1 does) before building the DLL, or the
     old bundle is baked in. BuildCarlFlowBundle now force-imports every .shader / .cginc first and clears its temp folder (a .cginc change alone came out the same).
96. Owner's test of 95: those fixes good (leave them). Still: outlines (worst in dark rooms, capture 20261217-211936), the new look round caved heads (-211958:
   one bumpy coat of blood over his crown, a red sponge), odd shapes at split heads, the jaw's gap shallow again with "a staticky texture on the side of it".
   Then the owner's picks from my list: sucking chest wounds and his spine pulled out. Now (waiting for the owner's test):
   - Outlines (FlowCore.Sun.cs): what draws after queue 2500 (holes' skin and pit, the sheets of caved heads, gashes and the jaw's gap, organs in holes) gets no
     sun shadow from Unity, and the shadow map can't be read there (TempOpen.LipLight: 0.29 in sun and shade alike): indoors our skin round a hole was sunlit
     while his own wasn't. Now the sun = the brightest directional light; 5 rays from each wound of ours towards it ~4x a second, the share that gets through
     eased over 0.15 s -> `_CFSunVis` (CarlFlowRoom.cginc SunShadow(): CarlFlowTorn / Flesh / Organ / Drops). Heads' rims and limb ends (< 2500) keep Unity's.
     Light.get_shadowStrength is stripped (taken as 1). Bench Outline: worst seam p95 65 (was 132); LipLight 1.04. Log "the sun for our wounds' shade is '...'",
     "body N's X (hole): the sun ('...') reaches N% of it"; status "sun on our wounds: '...' casting shadows / not used (why), ..., least of it reaching one N%".
   - Caved heads (CarlFlowTorn.cginc, w 3.0): blood welling out of each split, sharp-edged and wider in places, runs down from it, smooth and wet (bumps x0.15);
     the rest his own skin, bruised (mottled) at the splits and where most stretched, none in the outer band; no tears of its own (torn1 = 0: lines along a
     noise's middle drew loops like letters).
   - Split heads (FlowCore.Torn.cs TearLater): no break planes beside the game's cut on a head split in two (its other half still hangs there; what was carried on
     from the game's cut to the blow's plane stood as big flat plates of skull).
   - Jaw: MayWiden never for the jaw's wound (on a shattered head its lattice went to 60 cm, the gap 2.5 cm deep); its region reaches round its upper corners
     (a = Wide x1.25 + 1 cm, up High x1.3 + 8 mm, down x1.6 + 1 cm); away from the gap its sheet lies over the dent as a cave's (Drape(false, true), blended to
     the gap's Drape(true) over JawGap -1.4..-0.3 cm); InFront(g) = (g - 1.5 mm) x 0.8, at most 3.5 mm (was 1.5 mm from 6 mm deep, none shallower: the game's
     skin came through ours as static where it dents 3-6 mm); LeaveTheirs cuts both sheets along the line between them (whole triangles left out by their
     middles made saw teeth, his dent showing between), its skirt has points of its own facing out. Benches Jaw / JawCave (extreme case green 0.6-2.0k, was 1.2-2.8k).
   - Sucking chest wounds (FlowCore.Sucking.cs, Suck.cs; [Interaction] SuckingChest 1, menu "Sucking chest wounds"): a chest hole over a lung (<= 16.5 cm from the
     game's lung places) while he breathes: ours >= 2.5 cm deep (gashes 3.5, exits always), or the game's own bullet hole (4.5 mm-6 cm, not a blade's, not a blow's
     made small) where none of ours is; <= 4 a body, 10 in all. Breath in: a wet hiss and thin whistle (Suck.cs, made like Gurgle), the blood in it drawn down;
     breath out: pink froth and bubbles (drop-shader beads, uv2.x 5..6, own mesh at queue 2504, after the pit) come up and burst (specks), the blood heaves
     (TornRim.Heave) and spills over its lower edge; awake he sputters a spray out of it now and then; shut while it lies against something (Pressed). The game
     is told that lung collapsed (TellLung, once a side: he coughs and chokes). Breaths: his choking's when he chokes, else its own. Log "body N's X hole of ours
     (...) / chest: the game's own bullet hole (...) SUCKS AIR: over his lungs (N cm from the nearer one), he breathes, awake; his left lung collapsed in the
     game"; status "sucking chest wounds N (of ours N, the game's bullet holes N; new, breaths out, bubbles, specks, sputters, spilled ml, sucks heard, lungs
     collapsed, pressed shut)".
   - Spine pulled out (FlowCore.Spine.cs; [Interaction] SpinePulledOut 1, menu "Spine pulled out"): a blast or shotgun burst that would Burst his head (not split,
     hinged or already broken) tears it off whole at the neck instead: blast 50 %, pellets 22 % (x1.6 hit low on his head, x the setting, <= 90 %). FindNeck: the
     narrowest place under his head (LimbThickness in rest space) and its axis; the game's blade (Chop) across it: head, chest, anything, then 2 cm higher, else it
     bursts as before. Our own chop skips NeckToughness (OwnChopping). Both ends ours (LimbTear Neck + SpineOut): his neck a torn hole 2.7 cm down where his
     backbone was (TornLimb.Rim spineOut 1; CarlFlowTorn darkens meat whose sky is below 0.3: the hole, and the hollow of a limb's bone end), the head's end a
     shallow torn socket (2), no bone stubs. Out of it hang 5-11 vertebrae (OrganShapes.Vertebra: mid-neck, C7, upper back; surface nets, 11-14k points each, made
     on a thread at the first one; the chunk shader's kind 5: bone, torn discs, muscle strips) on a verlet chain (held in the neck's channel 0.45 s, bend limits,
     floor rays every 0.25 s), his cord (a Tail, 5-14 cm, pale) off the last one, 2-3 shreds, 3 strands back to the hole, 2 ropes across the neck; spurts as it
     whips out, drips 35 s. The head is thrown, he dies (Kill), its caves stay (HeadState.SpineOff), the game's head wounds 3 mm (QuietHead), WatchParts leaves
     the strings to it (SpineTornLately, 3 s). 6 at most. Log "body N's head TORN OFF at the neck by ... (chance N%): N vertebrae and X cm of spinal cord dragged
     out with it ...; the game's cut through his X: ... (neck X cm thick, cut X cm under the head's middle, how); thrown at X m/s", "... but <why>: it bursts
     instead", "... head bursts, not torn off at the neck (chance N%)"; status "spines pulled out N (heads to be torn off at the neck that burst instead N;
     showing N, N of them on the floor, came to lie there N, drips off them N; shapes ...)". Bench TempLimb.Spine (vertebrae, hole, socket, hanging, floor, far).
97. Owner's test of 96: sucking chest wounds and the spine work; the jaw fixed. Now (waiting for the owner's test):
   - Spine: rarer (pellets 0.12, blast 0.32, x1.3 hit low, <= 75 %); the head pops off (~0.8-1.4 m/s off his neck, a little up; the shot's own push kept 30 %,
     at most 2 m/s its first 0.35 s; was 2-4 m/s, "sends the head flying"). The vertebrae fought the floor (bend limits after the floor, every frame): now the floor is
     inside the bending steps and last, joints give where they lie, damped as they lie, and at rest (12 frames under 6 cm/s) they stay as they are till his skull moves
     4 mm. Status adds "(N lying still)".
   - Black ring round chest holes (capture 20261218-010041): item 96's sun rays from a hole hit his own colliders (chest box 44 x 60 x 59 cm), so the hole's skin had
     no sun while his was lit. Bodies count for it only from 35 cm along the ray; the player never.
   - Odd shapes on the neck (capture 005941: a flat 16-24-sided pink-grey ring round the stump) and on split heads (010323, 010402), and probably the line where the head
     came off (005957: a flat band round the cut): the game's SECOND copy of its cut faces ('Cut surface lips', ExtrasSmr938, item 90). Under a pair of ends of ours
     only one side's was taken (a flat lip ring standing > 1 cm off the face, turned the other way); heads' torn rims never had it taken. Now: in the copy, ends of ours
     take what lies -5..+8 cm off the face and 4 cm past it, either way when both ends are ours (EndCover.Paired); and everything of the copy on the bones of his head's
     torn rims of ours (HeadRimBones, UpdateHeadCopies; given back with SkinStale once they go). Log "the game's second copy of its cut faces '...' taken off his head
     under our torn rims there (N triangles on N bones)", and (DebugLog) "a triangle of the game's second copy of its cut faces left near an end of ours: up .. cm,
     .. cm from its middle ..." if one is still left: send that line. Status "(of them under heads' torn rims N)".
   - Sucking: about 40 % as loud (vol 0.10-0.22, clip softer, heard to 9 m); Suck.cs: no whistle, a lower softer hiss (620 / 1900 Hz going in), the edges flapping
     unevenly, twice the wet clicks (650-2350 Hz) and 2-5 low gulps going in; out: lower, shorter bubbles (150-480 Hz). Not heard, only made.
   - Bubbles (sucking and his mouth's, CarlFlowDrops 5..6): shaded as a film, not a solid bead (Specular 0.9 = film in LightingBlood): the blood under it through its
     middle, a thin pale pink ring edge-on, swirls, a sharp window glint and the room mirrored round its edge; big ones swell (t^0.6) and wobble (+-10 %) before they pop.
   - Owner, later: CARL Strength's gore conflicts with Sanguine's; take the gore features out of Strength (they are in Sanguine now). Not done yet: ask first.
98. Owner's test of 97: sucking sounds and the spine's chance good (leave them). Still: the spine floppy, outlines, bubbles ("entirely different"), the flat shapes on
   every part the MOD separates (a shot-off arm, a cracked-open head), a neck shot showing the game's gore with flesh floating, wall beads standing out; and gore
   that differs by where he is hit ("He should have things like bones and other stuff"). Now (waiting for the owner's test):
   - Spine: bend limits 0.40 / 0.17 rad, a spring straightening it, damped harder lying (3.5 + 14 x lying); after 8 still frames (30 hanging) it is frozen to
     his skull's transform (Spine.Frozen, Loc), woken by the skull moving 3 cm / turning or a point under the floor. Status "... N held still with his skull
     (came to rest N, moved again N)".
   - Outlines (FlowCore.SunProbe.cs + CarlFlowSunProbe.shader, Hidden/CarlFlow/SunProbe): Unity's screen-space sun shadow works at queue 2450, not after 2500,
     so 8 probe quads round each wound at 2450 read it into the out-of-sight texture (ids 8192 + slot x 8 + k) and that (r.ProbeSun) is what StepSun eases to;
     item 96's rays only when there is no fresh answer. Log "body N's X: Unity's shadow on his skin round it reads N% sun (...; the rays towards '...' say N%)"; status "sun probes ...".
   - Flat shapes on mod-separated parts (FlowCore.Limbs.Hide.cs): in the game's second copy of its cut faces, ends of ours take a cylinder (|up| <= 15 cm, side <= R + 6 cm);
     a triangle with ANY corner on a head-rim / put-away bone is dropped. The "left near an end of ours" diagnostic skips covers younger than 1 s.
   - Neck shot (capture 012547: the game tore chain 0 itself, HumanoidSever.Step -> Separate): AskTear sends chain 0 (no Slice) to AskNeckTear: refused, and a
     SpineJob with Plain = true (no vertebrae) chops it our way with torn neck ends (TearSpine: Plain -> LetLooseOf, QuietHead, mild push, strings, Kill); our chop failing
     = that site left to the game (letGameTear). Log "body N's head TORN OFF at the neck by the game's own tear (...): taken over, torn neck ends of ours ..."; status
     (limbs) "tears of the game's own: taken over N (necks N)".
   - Bubbles (CarlFlowBubble.shader, Hidden/CarlFlow/Bubble, bubbleMat, queue 3000): ray-traced film: pass 1 multiplies what is behind by the blood's colour (more
     edge-on), pass 2 adds a Fresnel reflection of the room off the front and back film, a sharp window glint, a pink sheen swirling. Big ones domes sitting IN the
     blood, small ones froth packed against each other (FrothBeside); the mouth's go in the same mesh (ChokeBubbles). Bench TempBubble.Run. Status (sucking) "bubbles
     drawn as films: N bubble-frames" ("beads (no film shader)" = the shader didn't load).
   - Wall beads (capture 20261218-013015, pale rings round each bead): the bright thin wet edge round a spot sat on a dark dried film. Surface shader walls: thin
     liquid over a dried film takes the film's colour (onFilm). Bench TempGore.WallCap with BENCH_CAPDIR (views capnear0/1).
   - Gore by where he is hit (FleshOpen.Region.cs, ByPlace; JointNear in FlowCore.Open.cs finds the nearest joint within 22 cm from the parts' Joint anchors, in the bone's
     space: Joint 1 shoulder, 2 elbow, 3 wrist, 4 hip, 5 knee, 6 ankle; Fwd now set for limbs too):
     chest by a shoulder: front = collarbones (both over his middle, snapped when hit hard) and his windpipe; back = the shoulder blade (ridge + broken flat); the ball of
     his upper arm. Belly / hips: more fat (x1.45), the rim of his hip bone (an arch, broken where it lies open, its wing under it), his sacrum, the ball of his hip,
     his lower backbone from behind. Limbs: knee / elbow = two rounded lobes of each bone's end, pieces of his kneecap / the point of his elbow, bands across; wrist /
     ankle = small bones and tendons; shin = the shin bone right under the front skin, shattered (a stretch shot away, splintered ends). Next to a joint the shaft
     stops 2 cm short (JointCut) and there is half the fat. Log "torn open ...: ...; knee N cm off: pieces of his kneecap, ..." (or ", nothing of it open"); status
     (holes) "with bones of a joint or a collarbone / hip bone in them N". Bench TempOpen.Region (knee, elbow, wrist, shoulder, blade, hip, plain shin, wrist0).
     The bench's thin wrist shows green with or without the joint (a cylinder 2.2 cm deep; not from this).
99. Owner's test of 98: gore by place works (leave it), bubbles better but too see-through and bright, flat shapes gone on arms but still on some head versions;
   the owner's big idea: "dynamic gore" on heads, put where he is actually hit, not preset head gore. Later maybe fire damage. Now (waiting for the owner's test):
   - Bubbles (CarlFlowBubble.shader): film takes more of what is behind (0.17 + 0.07 seed), darker through the middle, reflections x0.45 / back x0.12, glints about half.
   - Flat shapes on heads: the log shows the game's second copy of its cut faces fully taken off heads (all triangles, never "left near an end of ours"): cause not
     found; ask for an F9 capture naming which head version (burst, flower, split in two, caved) shows it.
   - Bullet holes in heads ([Interaction] HeadBulletHoles, on; menu "Bullet holes in heads"; FlowCore.Open.cs OpenWound.HeadHole, FleshOpen.Skull): a shot
     (bullet, pellets, blast; not blades or blows) into a head that isn't broken, hinged or caved in there (HeadHoleMay / UnderCave: within a cave's size + 1.2 cm, the
     jaw's gap x1.3) makes a hole of our own where it hit (entry, or Kind 7 where it went out), opened at once (Score 1). Its own shots: within 1.8 cm (pellets 4.5-5 cm)
     of it = the same hole, growing (FleshOpen.HeadWide: a pistol ~1.8 cm across, a rifle ~2.1, three ~3, a shotgun close by ~6; HeadExitWide; HeadDeep: deeper into his
     brain with more). Lattice Hv 4.8-16 cm. HoldDent holds the game's head craters only (mapGone rows of region 4 only), no SinkRound. Head shots no longer dent
     (ShotCaves returns: counted as "shots that would have dented it"), a bullet's Hurt x0.55 (AK ~6-7 to break it, pistol ~12), pellets and blasts as
     before; the head still breaks (burst / blown / flower / split) at Hurt 1, and then its holes go (UpdateOpens; also when a cave lies over one).
     Make for bones 4 (Skull): SkullRows lays the wall's rows where his head's layers change, the same row on every spoke, two rows on each other at each change
     (skDup; the layer changing between the points of one row drew zigzag stripes): rolled skin and scalp fat (0-5), its tough sheet (pale, 6-7), the skull's bared
     face (kind 2, uv.y = 1 + how far from the break: ivory and duller in CarlFlowFlesh, `skull`), jagged broken edge (HeadShelf: 5-9 straight runs, pellets / blasts
     wider; kind 3 down through 5.5-7 mm of bone), a thin white inner face, then his brain (layer 8 / 8.3) down to the floor (~2 cm for a rifle round; a bullet's own
     deep narrow track, pellets several shallow ones). Bits of skull driven in (Splinters, small), brain and clot lumps (Gobs), no ribs / backbone / strands /
     ByPlace, hanging skin only on holes over 4.8 cm. Outline: holes in heads from 5.5 mm mean radius. Bench TempOpen.Head (pistol, rifle, three rifle, shotgun,
     rifle exit, many rifle): green 0; "where ours starts" 70-100 is the wet rim itself (as on chest holes).
     Log "body N's head HOLED WHERE IT WAS HIT / HOLED WHERE A SHOT CAME OUT / holed deeper by ...: X cm wide (Y wanted), Z cm deep ..."; status (holes part)
     "holes in heads N (shots into them, shots that would have dented it, shots where he was caved in already, gone as the head broke or caved in, open now, widest)".
100. Owner's test of 99: head bullet holes liked ("i really like the way the new bullet holes look": leave them), bubbles fine, the black outline still faintly there
   (less than before), the flat shapes mostly on heads split in two by the sledgehammer. Now (waiting for the owner's test):
   - Bullet holes everywhere ([Interaction] BodyBulletHoles, on; menu "Bullet holes in body and limbs"; OpenWound.Bullet): a bullet (not pellets, blasts or blades)
     in his trunk, an arm or a leg makes its own hole where it went in (or out: Kind 7), opened at once; within 1.8 cm of one = that one, growing (FleshOpen.BulletWide:
     a pistol ~1.9 cm across, a rifle ~2.2, three ~3.2, many ~5; BulletDeep); landing in a torn-open hole of ours = that one grows. Pellets / a blast on it, or meeting
     a torn hole (TakeIn): torn open as before. No SinkRound, lattice as head holes, HoldDent far 7 cm. Make: `Small` (= Skull or Bullet) uses BodyRows (rows as
     SkullRows: rolled skin, dermis edge 6.0-6.4, fat 0.72-1.15 as thick as he has there (`fatty` now set before the floor), the sheet over the muscle 5, muscle, torn
     towards the middle, the track), floor >= fat + 1 cm; no ribs / backbone / limb bones / ByPlace / strands / organs (narrow), a rib chip sometimes over his ribs.
     Counted a third in TooManyOpens (so ~24 a body). Log "body N's X HOLED WHERE A BULLET WENT IN / CAME OUT / holed deeper: X cm wide (Y wanted), Z cm deep ...";
     status (holes part) "bullet holes in body and limbs N (shots into them, open now, widest)". Bench TempOpen.Bullet (chest pistol / belly / three / thigh / exit /
     many): green 0, where ours starts 75-95 (the wet rim, as heads' 67-100).
   - Flat shapes on split heads: the game's skin flaps at its cut ('Flap ...' bones in CutSmr, low strips with the cut face along them) were never taken on heads
     (StripUnder ran the main mesh only with limb covers). Now also with head rims: flaps under a head-rim bone (6 parents up) or within 16 cm of one go (2 corners in
     the mesh, 1 in the copy). Log "body N: the game's flaps of skin at his head's cut taken out of its cut mesh under our torn rims (N triangles)"; status (limbs)
     "flaps N (at heads' cuts N)". Not proven to be the cause: if they still show, an F9 capture of a split head.
101. Fire, first part: burnt skin (owner: "burnt skin first"; FlowCore.Burns.cs, FleshOpen.Burn.cs; [Interaction] BurnWounds 1, 0 = off, up to 3; menu "Burnt skin"). Waiting for the owner's test:
   - Where: every 0.25 s, bodies whose `HumanoidInjuries.BurnDepth` reaches 0.02: the game's burn zones (`BurnZones990(a, b)`, arrays >= 17 long: a = rest-space middle + radius,
     b.x = strength, b.y = chain or < 0 for any) over each part (zone i = `Parts[i]`; strength >= 0.24). How burnt each lattice point is = the game's own `BurnStageAt(rp, chain,
     Nullable<Vector3>)` (0 none .. 5 charred; even points asked, odd ones between, 3x3 blur); if it can't be asked (no Nullable class) or says < 0.5 where our sum of its zones
     says >= 2 (OwnBurnStage: the same smoothstep and thresholds 0.05 / 0.28 / 0.535 / 0.7 / 0.83), ours. Assumed: its rest space is HumanoidTissue's (not checked in the game:
     the DebugLog line gives both). Burns are OpenWounds of Kind 9 in their own list `burns` (not `opens`: no insides, dents, organs, sucking); rims in `rims` (swing, sun
     probes, floors). Made anew when the zone grew (strength + 4 x reach + 2 x middle >= 0.06), >= 1.2 s apart; 6 a body, 14 in all; broken / caved / spined heads skipped.
   - Shape (FleshOpen.MakeBurn, made on a Task like every wound): his skin as ours, a gash's see-through sheet (seamMat, `_TornDown.w` 3.9, TornRim.Burn), so the game's own
     burn colours (red, pale, leathery, black) show through and nothing ends in a line. Ours: blisters at stage ~2-3.5 (pale domes of fluid, glossy; some burst: wrinkled roof
     torn off a raw pink base), at ~3-4.3 patches of dead skin come off (raw wet pink-red under it, its loose edge curled up and pale), at 4.2-5 the charred skin splits in
     spindles (mostly along a limb) with walls of black crust, skin cooked to leather, fat rendered yellow, cooked grey-brown muscle, raw red at the bottom unless cooked
     through (CarlFlowFlesh layers 9.0 / 9.3 / 9.6 / 9.85-9.9). Each place its own random (CellRnd), so it stays put as the burn grows. Encodings in FleshOpen.Burn.cs's doc.
   - Shader (CarlFlowTorn.cginc burn branch, w > 3.75): blister / patch / lip / crust edges cut per pixel (fwidth) from LINEAR fields on the sheet (nonlinear ones stood as
     spikes and checkers between its points); features from Cloud (rotated), never thresholded Noise (grids); layers composited with BurnOver (over-blending: a lerp chain drew
     a pale ring round splits and a dark fringe round blisters). Sheet points 1.4-2.8 mm apart. Rules learnt: H (tangent.w) never < 0.004 on a wound sheet (pushed 7 mm away:
     the blisters vanished); a split's lid only 1.2 mm past its walls (the lid's backstop meat drew a red halo); the distance to a split held to 6 cm (Gap jumps to ~12 m past a
     split's box and drew dots along its straight sides; gash sheets had the same, fixed too, pictures unchanged).
   - Bench TempOpen.Burn (chest blistered / skin coming off / burnt through, arm, leg, head; stepped stage colours on a cylinder for the game's): no line round any sheet
     (worst p95 where ours starts 119 = blisters' and patches' own edges), far view reads as blistered / peeling / split. Made in 50-230 ms (editor).
   - Log (DebugLog) "body N's X burnt (zone strength, reach): stages over its GxG lattice h0/../h5 (0..5), the most A by the game's own sum, B by ours[: ours used]",
     "body N's X BURNT SKIN / burnt further: burnt up to stage S of 5 over W cm; N blisters (N burst), N patches of skin come off, N splits in charred skin ...", "...: burnt, but
     not enough for blisters yet"; warning "the game's burn stages can't be asked ...: worked out from its burn zones instead"; status "burnt skin on N parts (made, grown,
     not burnt enough; most on one: blisters, burst, skin come off, splits; deepest stage, strongest burn zone; the game's stages read / NOT readable ...)".
   Not done (owner's fire list): our other gore cooked on burnt parts, blood boiling / steaming / charring, fat rendering out.
102. Owner's test of 100/101: bullet holes good, but now and then the skin floated beside one; burns: only a few blisters on one part, nothing else. Now (waiting for the owner's test):
   - Burns: BeginBurn set DueAt = MaxValue and nothing set it back, so every part was looked at once only (most were "not burnt enough yet" then: the game's
     stage 1 at zone strength 0.25) and never again, though the zones reached 0.97. Now DueAt = now + 3 when begun, now + 1 after (made or not enough): looked at
     again as it burns. 12 parts a body, 24 in all (were 6 / 14). The game's stages are whole steps: s = max(s, min(ours, s + 0.95)) where it says > 0.5. Burnt out to
     the lattice's edge (>= 1.5 on 30 % of it): next time 1.5x wider (OpenWound.BurnHv, to 0.30). Stage lines logged only when a part gets a stage further.
     Status adds "widened N".
   - Floating skin (capture 20261218-152516: holes on a broken upper arm 2-3 cm off his skin, going with 'Left upper arm past the break' and the forearm, not the
     upper arm itself): a hole now always bends with its part's own bone and the pieces it broke into where they hold any of its skin (`kin`, held >= 0.05).
     WatchHolesOff: one hole every 0.2 s measured (OffHisSkin quick: every 3rd edge place, skin within 30 cm); > 1.5 cm off (0.6 on average) = made anew as he
     lies; still off within 1.5 s after = taken away (the game's wound left). Log "the hole in body N's X stands N cm off his skin (...): made anew as he lies now" /
     "... still stands ... taken away"; status (bullet holes part) "holes standing off his skin made anew N (taken away N)".
103. Owner's test of 102: burns show, but floated above his skin, far too many blisters ("completely spotted all over"), too many splits overlapping each other, blisters
   and patches; and our burns should replace the game's entirely. Now (waiting for the owner's test):
   - Floating (log: 54-59 cm sheets over a whole part bending with 1-2 other bones): a part's sheet lies only on its own skin. LookInto works out per skin point of his
     (burns only) `claim` = what its own bone (and its broken-off pieces) holds less the most any other bone holds, and `cover` = what the sheet's bones hold; FleshOpen.Read
     carries both onto the lattice (Cl / Cv) and Skin(.., out cl, out cv) onto each sheet point. Points with claim < -0.15 or cover < 0.8 are left out (status "N of them left
     to the parts beside it"); its alpha (uv2.y -> claimA in the shader) fades over claim -0.15..0, where the next part's sheet is whole, so the two cover it together.
   - All of the part: the lattice goes all the way round (Hu = min(pi Rc 1.04, 0.62)); when the burn reaches > 60 % round, the sheet is closed (its last column = its first,
     "all the way round it" in the log). Hv from the start per part (head 0.15, hand / foot 0.13, forearm / shin 0.19, upper arm / thigh 0.23, trunk 0.30), widened 1.3x (to 0.34)
     when its two ends are burnt (>= 0.5). Every part with a burn zone >= 0.02 gets one (was 0.24); 16 a body, 48 in all, counted apart from other rims (MakeRim: burns
     60, the rest 40). The sheet fades out over the lattice's last 8 % (no straight end).
   - Our own burn colour (CarlFlowTorn.cginc burn branch, before the blisters): stage + a slow and a fine mottle -> his skin reddened, wet deep red (1-2), mottled red and pale
     (2-3), waxy pale tan, yellowish leather (3.3-4.1), brown, char black (4.4-4.9) with grey ash patches and fine crazing in places (3D cells ~1.3 cm, only where pixels
     are small). Opaque from stage ~0.8 (fades in over 0.1-0.8), so the game's burn under it doesn't show. Lit as his skin (Flesh 0, Standard), gloss by stage.
   - burnMat (FlowCore.cs): the seam shader at queue 2460 with `_ZWr` 0 (new property, `ZWrite [_ZWr]` in CarlFlowTornSeam.shader): before 2500 Unity's own sun shadow
     falls on it (burn rims skip our sun rays and probes), it writes no depth so the game's blood on his skin (2498) and our holes (2502+) still draw over it. What faces
     clearly away is clipped (n.v < -0.15: drawn later, a blister's far side painted over its near side).
   - Fewer and apart (FleshOpen.Burn.cs): blisters 2.8 cm grid, stage 1.6-4.0, chance (0.12 + 0.40 ramp) x a slow noise (groups), flatter (<= 4.5 mm), 40 at most;
     burst roofs yellowish and dull (they were tin foil); peels 6.5 cm grid, in patches, 14 at most, 1.3x their size apart; splits 8 cm grid, chance 0.25-0.65, 10 at most,
     never within their widths + 1.6 cm of another along any of their length (TooNear), and blisters / peels keep clear of splits and of each other. Each only where the
     part's own skin is all round it (Fits / MineAt). Bench TempOpen.Burn: 2-8 blisters a sheet, where ours starts p95 13-49 (the leg's 116 is the bench's stand-in burn
     reaching past the lattice).
   - Lesson: the C# Step01 is 0 when its edges are given high to low (Math.Max(b - a, 1e-6)): write 1 - Step01(lo, hi, x).
   Log "body N's X BURNT SKIN ...: ... N points all the way round it, N of them left to the parts beside it, bends with ..."; "burnt, but hardly (the most S of 5 on its own skin)".
104. Owner's test of 103: burns no longer float, "looks good"; but the char could look better (white ash, things coming off him), no depth at the black stage
   ("4th degree ... some bone could be visible and burnt"), and the parts' burns segmented (capture 20261218-170420: chest black right up to a tan belly). Now (waiting for the owner's test):
   - Seams: each sheet's stage came from its own part's zone in its own chain's rest space, and the shader's slow mottle was seeded per sheet. Now one field over all of him in his
     skin's BIND space (FlowCore.Burns.cs BurnBind: every zone's middle FromRest60 -> its part's bone -> Binds[bi].inverse; FleshOpen BindZ / BindS / ToBindM, BindStage: max over zones
     of strength x (1 - smoothstep 0.70..1.25 R), StageOfSum), recomputed per lattice point in MakeBurn; the slow mottle is baked into the vertex stage from the bind position (Mottle,
     BodySeed per body); the shader keeps only a fine one (0.16). Where the part beside it isn't burnt (no sheet there: `Rb`, from the rival bone's part having a zone >= 0.02), the
     sheet fades over claim -0.15..0.6 instead of ending at 0. A sheet is made again when his whole burn (sum of zones) changed by 0.25. The game's BurnStageAt is still asked (log) but
     no longer sets the stage.
   - Burnt through (stage >= 4.8): 2-3 uneven holes a part (crater = a split of cutKind 1 / 2 in crk, laid before the splits, so splits, patches and blisters keep clear), 2.4-4.6 cm
     long, ~1.3-2.4 cm wide; walls crust, cooked skin, the little fat left, cooked then blackened muscle (CarlFlowFlesh layer 9.93); floor charred bone (9.97: black-brown, grey-white
     calcined patches, cracks) on limbs (0.55 R0 deep), ribs (fat + 1.2 cm) and skull (6.5 mm), blackened muscle on his belly. FleshOpen.BurnCraters.
   - Char (CarlFlowTorn.cginc burn branch): white-grey ash flakes in drifts, more on what faces up, paler ash dust; embers glowing in the crazing cracks while hot (`_TornHeat.x`,
     o.Emission = burnGlow, flickering). Heat per burn: the game's `OnFire[i] > 0` / `flameNow[i] > 0.02` or BurnDepth still growing -> FireAt; Heat = exp(-(now - FireAt) / 20 s)
     (BurnHeat, every 0.25 s, TornRim.Heat -> RimBlock).
   - FlowCore.BurnFx.cs + CarlFlowSmoke.shader (Hidden/CarlFlow/Smoke, queue 3001, premultiplied; [Interaction] BurnSmoke 1, menu "Smoke off burns"): off up to 40 charred places per
     sheet (FleshOpen.BurnHotP / N / S, stage >= 4.1): smoke puffs (9/s x exp(-since / 45 s)), sparks (16/s x heat^2, streaks), ash flakes (3.5/s x exp(-since / 30 s), settle on the
     floor found by a ray each second); 1200 at most, within 30 m, sorted back to front.
   Status (burn part) adds "on fire seen Nx, hottest X; off charred skin: smoke puffs N, sparks N, ash flakes N (most in the air N, parts smoking N)". Bench TempOpen.Burn (ToBindM identity).
   Owner: 104 looks good.
105. Owner's test of 104 (captures 20261218-175601 popped-off head, -180250 head shot down to his jaw, -180727 Blood Colors purple). Waiting for the owner's test:
   - Choking gurgles ~60 % as loud, heard to 11 m (GurgleSound).
   - Brain stays in a head popped off at the neck: BrainKeptIn(id) = HeadState.SpineOff; LookIntoHead skips it, a brain already asked for (the skull-open
     check ran in the same moment) is dropped before ComeOut, CARL Strength's BrainOut refused. Status (spine part) "brains kept in the head N".
   - Popped-off heads: the head end's cover missed its face (log "under 1 cut ends of ours"; part 1 'CutFace' left = a flat 16-24-sided ring round the
     socket). Covers of a pair of ends ours (EndCover.Paired) take, in the main mesh, every face within 3.5 cm of the plane and R + 3 cm out, either way it
     faces. Snapped strings left ends as long as they were pulled (half a metre: straight dark rods with clots): ends now 4-11 cm (meat), <= 8 cm (sinew).
   - Shot off down to his jaw: the game's faces of earlier bursts lay below the neck's cut (pale plates with skull holes through them). Rims of a torn neck
     (TornRim.NeckEnd) take every CutFace triangle on their bone out of the main mesh (onNeck in StripMesh), and no skull hollow is made on such a head
     (HeadState.Off && !SpineOff). Status (limbs) "faces under torn necks N triangles".
   - Blood Colors: bone and its broken edge (TornHead kinds 2-3.6) kept their red streaks / soaked marrow: what is red on them goes to the blood's colour
     (only when the blood isn't red). Default pictures unchanged.
   - Outlines: no wound rim of ours casts a shadow (its skin stands a few mm off his: a thin dark line round holes in sunlight). Guess; no capture of it.
106. Owner's test of 105 (captures 20261218-184804 petals at a wall, -185352 / -185619 flat pink-grey shapes round head stumps). Waiting for the owner's test:
   - Jaw against his head (log: "came out of his head and lie against it 0": the skull ball, 9.6 cm, held the jaw's boxes from the start): JawFace moves the
     skull ball up 7 mm and x0.95 (up to 4x) and the neck capsule back 8 mm and thinner (up to 8x) until no jaw box is in them; his head counts as "out of
     it" once a box is no more than 1.2 cm in. Status "his face made solid for them N (moved clear of the jaw N steps)". Deeper: Deep 0.92 r (6-10 cm), Drape(true) cap 0.86 r / 0.13 r.
   - Brain kept in with the jaw torn loose (body 5's came out through CARL Strength's BrainOut): BrainKeptIn = SpineOff, or a Jaw cave on a head not broken.
     Status (spine part) "brains kept in the head (popped off, or his jaw torn loose) N".
   - Gurgles x0.35 (were x0.6), at most 0.4, heard to 8 m.
   - Flat shapes on arms, legs, heads (captures: coarse pink BloodSkinDeform / grey SkinDeformInside fans, while the log said the second copy was all taken):
     StripUnder also strips the game's other cut meshes: CutBody.CutMeshB983K (its twin), LipsMeshB983K, InsideSmr936's mesh. Status (limbs) "its twin meshes and
     the inside looked at Nx (taken from them N triangles)". F9's info.txt lists every cut mesh of the nearest body (points, triangles per submesh and shader,
     renderer, taken from yes / never looked at): send that if the shapes are still there.
   - Head gore in the floor: CarlFlowTorn's LieOn also marks pieces within 3.5 cm of a floor (`near`); those are pulled 11 mm towards the eye like the floor
     blood (it is drawn 8 mm towards the eye: gore lying just over it drew under it).
   - Outlines in the dark: the probe on our rims held to 0.9 x the room's ambient (was 1.4), the edge-on cut on every rim (heads and limb ends too, x0.3).
   - More brain: a head broken with its brain in bits throws 16 (26 burst) brain lumps 4-30 mm, up to 4 on strings to his stump, 6-9 slopped round him
     (BrainMatter); jelly brain cap 40, burst 9-12 blobs. Log "body N's brain destroyed with his head: N lumps ..."; status (heads) "brains destroyed with them N (N lumps thrown)".
   - Heads damaged where hit (owner: "preset models ... you should be able to blow the side of his head off"): with HeadBulletHoles on, a head isn't broken in the game's
     shapes at 100 % any more: its holes of ours (item 99) grow where it is hit (FleshOpen.HeadWide / HeadExitWide + BlowWide(total): from Total 3.5 up to +5 cm
     radius, a close shotgun blast ~12 cm across, two ~14-15, <= 0.85 of his head's radius; HeadDeep + 0.6 x that). Past 7 cm across a hole is BLOWN OUT: the
     skull broken back much farther in big uneven plates (blowK: more shelf corners, shelf up to +1.6 cm), more skull splinters and brain lumps in it, and its
     contents thrown out along it (BlowOutBits: brain, skull, meat, some on strings, blood). The whole head goes (Burst etc., as before) only at 1800 cc of pellets, 700 of
     a blast, or Hurt 4.5 (pellets / blasts; bullets 2.6, ~13 AK rounds); a blast that would have burst it may still pop it off at the neck (SpineTears). Log "body N's
     head BLOWN OUT WHERE IT WAS HIT (where it went in / out) by ...: X cm wide ..."; status (holes) "heads that would have broken held up by their holes N, blown out N".
     Bench TempOpen.HeadBlown (6 cases, 10-14 cm): green 0, "where ours starts" 35-120 (the wet rim, as head holes').
107. Owner's test of 106: head damage "pretty good", outlines and head gore on floors fixed. Waiting for the owner's test:
   - Shotgun / blast hits that would have broken a head (HeadShot, own holes on): 45 % go the old way (oldWay: Burst, with the crush / flower / hinge / spine chances as before
     item 106), else holes as 106. A bullet of >= 2500 J per pellet (GunPerShot = player.CurrentWeapon.MuzzleEnergy / Pellets; the .308 Bolt Rifle 3500 J, the Sako M23 is 1640)
     breaks a whole head 70 % of shots (Burst 65 %, else Blown). Log "..., a heavy rifle round" / "(broken the old way this time)"; status (heads) "shotgun / blast hits that broke it
     the old way N, burst by a heavy rifle round N". HeadHoleMay also refuses while a spine job runs.
   - Shotgun sizes (FlowCore.Open.Dent.cs DiscsOf, shot = o.Why a shotgun / pellets going out / an explosion): torn holes WideFor(Total x 1.5) x 1.15 (radius <= 14 cm on his trunk, 1.1 r limbs; ~19 cm across after one close blast, was ~14),
     head entries HeadWide(Total x 1.7, cap 0.95 r), head exits HeadExitWide(Total x 4), body exits ExitWide(Total x 3).
   - Brain (BrainKeptIn): a whole head with holes of ours and no cave stays shut unless one hole of ours is blown out (MadeBlown) with a mean radius >= 4.5 cm. The game's skull holes
     under ours were 13 cm after one rifle round (CARL Strength and our LookIntoHead let the brain out through them).
   - "Blown out" by the size wanted (o.Want > 3.5 cm), not the size made: a Sako round's hole followed the game's dent 13 mm beside it to 10 cm and threw its bits. Make's blowK uses
     min(Mean, WantR x 1.15) (FleshOpen.WantR = o.Want). HoldDent on head holes: when > 7 mm of the game's dent is still beside it, every game wound on his head outside our holes
     goes to 2 mm (status (holes) "the game's wounds beside them taken down N").
   - Flat shapes: the faceted collar round neck stumps (captures 20261218-194622 / -195858: faces all taken, 96 'SkinDeform' triangles left in the cut mesh) = the game's own skin
     strip at the cut, standing past our end. StripMesh: in its non-face parts, a triangle 3 mm-12 cm past a cover's plane, within R + 6 cm, with 2 corners weighted >= 0.5 to that end's own
     bone goes. Log "body N: the game's own skin at the cut beside our ends: T triangles, A to B cm off the cut; taken ... K"; status (limbs) "its skin standing on past them N triangles".
     A burst's chop can make two cuts: the piece out of the face's reach stayed with the game's gore on it (capture -194750). Tear.Before = the head's pieces before the chop; every
     piece made by it goes (Away).
   - Torn heads soaked in blood (capture -195112): the coat ended in one straight line at his skin. CarlFlowTorn.cginc (not cave / wound): it stops in runs (a noise kept along _TornDown),
     0.3-3 cm short of the cut, thinner just before. Bench TempTorn.Heads.
108. Owner's test of 107 (other fixes work): shapes still there, our blood not in the new thermal scope, the cutoff still there, gore's skin paler / not his tone
   (CARL Blood Colors' pallor), the head on the floor after full destruction with the game's gore and shapes, no exits on heads from shotguns. Waiting for the owner's test:
   - Shapes (capture 20261218-205125: a pink faceted see-through dome over a head stump): the game's insides (OrganXRay: skull shell, bones) and its torn skin
     (TornTissue1050) were only left out for bodies with holes of ours. Now also for every body with a torn head rim or limb end of ours (RimHidesInsides in
     FlowCore.Open.Inside.cs: HideTissue, LookWhetherOut, ForceInsides), and the game's bone / vessel stubs (BoneEnds1040) within 15 cm of a head's torn rim are hidden
     (HeadRimStubs). Status (holes) "... (of them for torn heads and limb ends of ours at most N ...)", (limbs) "bone and vessel stubs at most N (under heads' torn rims N)".
   - The head on the floor: OpenSkull (FlowCore.Organs.Hollows.cs) returned before TearOpen for a head shot off down to his jaw (105's early return for HeadState.Off), so
     the neck's cut was never found ("head stays cut flat"), nothing was put away and FlingPieces threw his head whole. Now TearOpen runs first; and if the cut still isn't
     found, a torn neck's pieces made by the chop are put away all the same (log "... (N pieces it made put away all the same)").
   - Cutoff (capture 20261218-205215): the straight line was the GAME's blood ending where its cut mesh begins: the second copy of its cut faces ('Cut surface lips',
     ExtrasSmr938) is the cut parts' skin drawn twice, part 0 BloodSkinDeform = the game's blood on it, part 1 SkinDeformInside; 97/98 took all of it on head-rim bones,
     so his skin there was bare (a strip) up to our rim. Now its film triangles that lie on skin the cut mesh still draws (every corner within ~1.7 mm of a cut-mesh
     SkinDeform corner, FilmSkinReady / OnFilmSkin; none on a bone put away) stay. Log "the game's blood on his cut skin kept in its copy ... (N triangles ...)"; status
     "(... its blood over skin still drawn kept N)". If shapes come back as pink film, that's the place.
   - Pallor (FlowCore.Pallor.cs): Blood Colors makes only `body.Skin` (slot 0's block `_Color`) pale; the game's cut mesh ('Cut surface', SkinDeform slots) kept his
     colour, so our gore (SkinColor follows the pale one) stood out against it. On bodies with rims of ours, the same `_Color` is put on the cut mesh's SkinDeform slots
     every 0.2 s (the renderer's own block copied in each time; left alone if the game has a slot block there), cleared when he isn't pale. Log "body N is pale (...): the
     game's cut mesh ... made as pale"; status (limbs) "his cut skin made as pale as he is (CARL Blood Colors) Nx on at most N bodies ...".
   - Shotgun exits on heads (PelletsOut, FlowCore.Open.cs): the game books no exit craters for pellets. When pellets (>= 25 cc this look) went into a head as a hole of
     ours and the game made no exit, the line from the eye through their middle is followed to his skin on the other side (HumanoidTissue.RestHit from 40 cm past, back
     along the line; at least 7 cm on): an exit hole of ours (Kind 7, Why "pellets going out", Total = 0.40 x the entry's), or the one within 5 cm there grows. Log
     "body N's head: pellets (X cc in) come out of its other side N cm on along the shot"; status (holes) "pellets out of the other side N, not through N".
   - Thermal scope (game 0.10.148b, ImpactLab.Thermal1086; FlowCore.Thermal.cs, CarlFlowHeat.shader = Hidden/CarlFlow/Heat in the bundle): the scope draws heat into
     the ALPHA of its camera's picture (its own CommandBuffer at BeforeImageEffects, first pass resets alpha), from the game's own pools / canvas batches (Mark87 ignores
     forceRenderingOff, so the game's hidden pools are what showed), then its composite (Composite86, from Post86.OnRenderImage and DroneFeed1066) reads alpha > 0.01 as
     warm. A prefix on Composite86 (GameHooks.ThermalPrefix; params v, src, dst) draws, per live / settled patch fed within 5 x BloodTau, one GL quad over its box's
     place on the picture; each pixel takes the camera's depth, back to the world, into the patch, and writes heat (BlendOp Max, ColorMask A) where it lies on the
     patch's own floor / wall with blood (liquid or stain): Thermal1086.BloodHeat x exp(-age / BloodTau), as the game cools its pools (PoolHeat). No flip needed
     (bench TempHeat.Run, D3D11, MSAA 1 and 4: heat on the marks, not on a box standing in the pool). Not in VR (texture array), drops in the air and our gore not
     warmed yet. Log "blood's heat drawn for the thermal scope ('cam', picture W x H, msaa N): N patches, fresh blood X cooling over Y s"; status (limbs) "thermal
     scope: blood's heat drawn in N frames (patches at most N, ...)" / "not in use (hook N)".
109. Owner's test of 108: the rest works; the head on the floor went only after a delay, the scope showed the game's blood, shapes on limbs shot off, burns flickered and
   still looked segmented. Now (waiting for the owner's test):
   - Thermal: a prefix on `Thermal1086.Mark87(c, r, bb, eye, least, now, pass)` returns false for renderers with forceRenderingOff (the game's pools and stain batches we hide).
     Status (thermal part) "the game's hidden blood left cold Nx, hook N".
   - Limbs shot off (captures 20261218-232017 / -231929: the game's skin collar with spikes past our ends; log "taken ... on the end's own bone 0"): the skin near the cut
     was on a broken-off piece of bone ('Right thigh past the break'), not the end's own. StripMesh now finds each end's side bones from the mesh (main bone of points 3-15 cm
     on its side vs past it) and the collar test counts weight on any of them. Film kept only where its triangle's middle lies on a skin triangle the cut mesh still draws
     (filmTri), not by corners alone (its corners on the ring are shared with skin that stays). Log "... on the end's own side K (bones on its side besides its own: up to B)".
   - Head shot down to his jaw: while its face is looked for, the chop's pieces are put away 0.1 s after the cut (Tear.AwayEarly), not at the end of the 1.5 s wait.
   - Burns: sheets pulled 3 mm + 1.5 mm/m (<= 8 mm) to the eye along the line of sight (lay on his tessellated skin: depth fight); their fine pattern (o.cm) in his skin's bind
     space (_TornBX/BY/BZ = TornRim.BindRows = FleshOpen.ToBindM; seed = his body's, TornRim.BodySeed), so mottle, ash and crazing run on across parts. Bench TempOpen.Burn: no line.
110. Owner's test of 109: thermal, arms and burns work; the head piece still showed after full destruction (with the game's gore), the skin collar was still on legs and
   the neck, shapes on some headshots. Then crushing gore. Now (waiting for the owner's test):
   - Head destroyed down to his jaw (captures 20261219-003441 / -003459): on the neck job the game keeps his skull on 'Head' (jointed to his chest) and makes the jaw-level
     slice the loose piece 'Head past the cut', with our torn neck rim on it, on the floor. TearOpen (FlowCore.Torn.cs): HoldSlice locks that slice to what his head hung on
     (ConfigurableJoint, all motions locked) and puts the skull away; the early (face not found) path does the same for a new piece nearer the neck joint. The loose-part watcher
     counts it as joined. Log "... 'Head' (his skull: the game kept it on his neck; the slice by his jaw, '...', held there instead)" / "(his skull stays: ... couldn't be held there:
     why)"; status (torn) "slices by his jaw held on his neck as the game kept his skull there N, now N".
   - Collar on legs / neck: the rest-space bone test never matched there (the off end's bone isn't a mesh bone; skin on side bones). EndCover keeps its end's bind (StumpBind /
     OffBind) and its partner; WatchApart (FlowCore.Limbs.Hide.cs) sees the two ends > 3 cm apart (8 s, every 0.15 s) and strips again. StripMesh then skins each triangle near
     an end as drawn (bones x bindposes, 4 weights): stretched across the gap (drawn edge > 2.5 cm and 1.8x rest) -> taken; corners going with our end and past its drawn plane
     (3 mm - 15 cm, within R + 6 cm) -> taken; the other piece's own kept. Log "the game's skin at our cut ends as it is drawn now ('bone' apart from the other end ...): going with
     our end but standing past it taken A, stretched across the gap taken B, the other piece's own left C"; status (limbs) "(as drawn now: going with our end past it N, stretched
     across the gap N; pieces seen apart N)".
   - Shapes on headshots (capture 20261219-004033: flat mauve / grey plates round a torn head rim, "broken on another side than the game's cut"): the game's head skin on the
     rim's bone standing past our rim's break planes. StripMesh drops non-face triangles with 2 corners on that bone past any of TornRim.Breaks (> 2 mm); re-stripped when a rim
     breaks again (StripUnder's signature). Log "the game's own skin and faces past where our torn rim on his head is broken taken out of its cut mesh (N triangles, M rims)";
     status "its skin past where our torn rims on heads are broken N triangles".
   - Crushed by machines (FlowCore.Press.cs; [Interaction] MachineCrushing 1, menu "Crushed by machines"): the game works a machine's crushing out in
     `HumanoidInjuries.MachineCrush(part, neck, c, at, n, edge, speed, force, loadOver)` (callers CrushHeld, Pinch, AxialLoad, SuiteNeckCrush974; c = share crushed 0..1, its own
     steps at 0.3 / 0.45 / 0.5) and a burst in `CrushOpen(part, neck, c, n)`; both book HumanoidTissue.Impact cuts = its gore. Its flattening (CrushShapeIn -> HumanoidTissue.Compress:
     a dent + bruise) is shape and stays. Hooks: MachineCrush prefix / postfix (InMachine: Impacts inside it aren't falls), CrushOpen prefix, OpenSplit1040 prefix (counted only).
     While he is under a machine (0.6 s) his wounds are looked at every frame (BodyBlowAt) and the game's cuts made small (PressQuiet -> QuietWounds / QuietHead; Quiet list 160,
     was 40). A part the game bursts (trunk, limbs) is torn open our way at the side towards the eye, both sides from the second burst or c >= 0.85 (OpenWound Kind 10, places in a row
     along the part, Total 4.5 + 3 x hard; FleshOpen Why 10: 3-6 tears on into his skin, more flaps, ribs smashed / driven in, limb bones always broken apart and bent, +6 splinters,
     pulp x1.7, fat x1.4; no SinkRound), blood squeezed out sideways, 3-6 bits, Burst sound. His head caves in under the plate at c 0.20 / 0.38 / 0.56 (CaveIn from the plate's side,
     3-9 cm) and bursts (BreakHead Burst, sideways between the plates) when the game bursts it, says its skull is crushed (HumanoidTissue.CrushedSkull54) or c >= 0.92.
     Skipped while a blade cuts him (lying under another body may count as a machine). Bench TempOpen.Many with BENCH_WHY=10.
     Log (DebugLog) "body N's X under a machine: crush c, force F, speed S m/s[, on its edge][, his neck][ -> THE GAME BURSTS IT]", "body N's X CRUSHED OPEN by a machine (crush c,
     burst Nx): the side towards the eye bursts ...", "body N's head under a machine (crush c): caves in X cm (Nx)" / "IT BURSTS (why)", "body N is under a machine: the game's X cc
     of wounds for it made small", "the game opened N split(s) on flattened parts"; status (crush part, end) "crushed by machines: crushing worked out Nx (most crush c, force F;
     impacts N, bursts N, the game's splits on flattened parts N; hooks N of 3), the game's wounds for it made small Nx, burst open our way N (wider N, widest X cm, bits N), heads
     caved in N, burst N". Untested in the game: which parts the press bursts, whether its split (OpenSplit1040) is a crater of its own (quieted) or something else.
111. Owner's test of 110 (capture 20261219-011709): works mostly, but moved about the gore went, his head was only partly crushed, parts of the gore looked
   see-through; wanted squished organs and brain coming out from under it. Now (waiting for the owner's test):
   - Gore going: the log showed WatchHolesOff remaking his press holes every 2 s ("stands 4 cm off his skin") and then taking them away: his skin was
     flattened, his bones don't say so. Holes on bodies a machine pressed (Flattened) and Kind 10 are never measured.
   - See-through / 60 cm holes: the hole took the press's flattening (in DrawnAtRest60) for wound depth, grew over his whole chest, and its guard covered all
     of it (pit walls showing through his skin where the guard's put-back depth lay behind it). HumanoidTissue.PressDent51(chain, y, way) = the press's own
     dent there (SinkAt without press - with; 16 ways, way s at (s + 0.5) pi/8 - pi; read from its machine code): PressIn (cached per frame) is added to
     CrushedIn, so it is "only pressed in" (P; the hole lies in it, HoldDent leaves it), and FleshOpen.Pp keeps it apart so MakeGuard ignores it (the game
     squashes his insides with it itself). Status "bodies pressed flat N (their flattening asked Nx, deepest X cm: not taken for wounds)".
   - Bursts: CrushOpen runs EVERY step from c ~0.04 (it opens a part a little at a time), so it was no burst. Now it only marks the part as opened by the game
     (PressPart.Opens); our bursts come in steps at c 0.25 / 0.45 / 0.65 / 0.85 (/ the setting's factor). Log "... under a machine: crush c ... (the game opening it)".
   - Head: caves in at c 0.20 / 0.38 / 0.56 as before, then CRUSHED FLAT (c >= 0.72, the game's skull crushed and c >= 0.5, three caves and +0.14, or broken
     already and c >= 0.35): BreakHead(flat) = neck job with HeadJob.Flat, cut level 8.5 cm under the head's middle (jaw too), torn neck; SqueezeHead instead
     of the usual spray: 30 brain lumps, 14 skull / scalp bits, ~8 jelly blobs squeezed out flat all round (perpendicular to the plate), blood squirting out
     flat and a pool under it (Route 70 ml + 3 x 15), the game told his brain is gone. Log "body N's head under a machine (...): CRUSHED FLAT (why)",
     "body N's head CRUSHED FLAT by a machine: N lumps of his brain, N bits of skull and scalp, N blobs of jelly brain squeezed out all round".
   - Organs: a trunk part bursting on the side towards the eye squeezes out the organ nearest that side (two from c 0.6, 4 a body), shredded (wear 0.62-0.92):
     OrganAsk.Squeeze = out at once (ComeOut skips the "facing up / pressed shut" waits, places it 3/4 out moving 0.5-1.4 m/s outward, LetGut: slime, maybe on
     a vessel). Log "... CRUSHED OPEN by a machine ...; squeezed out of it: the liver", "the liver comes out shredded (squeezed out by a machine; ...)".
   Status (crush part, end) "... heads caved in N, crushed flat N; squeezed out: heads N (lumps, bits and blobs N), organs N; bodies pressed flat ...".
112. Owner's test of 111: works; the brain should fly out more; "the base game crushing applies to him now" (capture 20261219-021155: dark angular slits
   with the game's wound inside, on his flattened chest and arms). Now (waiting for the owner's test):
   - The slits (a guess from their look: the game's wound texture inside): the game opens "splits" on parts it flattened (HumanoidTissue.OpenSplit1040 ->
     AddImpact(sev 0.3, footprint 0.011, edge 0.75, lacer 0.85) = a laceration crater) when the press lets go and whenever he is moved or falls later
     (callers of OpenEnd1041: OpenPressStep51, FallOpen1042, FallWait45Step, HingeStep, OpenWait1041), long after the 0.6 s "under a machine" in which
     PressQuiet made its cuts small. The OpenSplit prefix now keeps the zone and time (splitAt) and sets BodyBlowAt; PressedNow is also true for 0.6 s
     after a split on any of his parts (SplitNow), so those craters go to 3 mm too. A crater we made small that the game puts back (PutBack) is made small
     again (Requiet with his Crushed.Quiet list). Log "body N had a split opened by the game on a part a machine flattened: the game's X cc of wounds for it
     made small"; status (press) "the game's splits on flattened parts N (made small Nx, any time after)", (holes) "wounds put back by the game Nx, made small
     again Nx". If the slits stay: they are the flattening itself (his skin pressed through itself), not craters.
   - Brain out of a head crushed flat: lumps 1.0-3.2 m/s (big ones 0.6-1.4; were 0.2-0.65 / mostly < 0.8) and 0.2-0.9 m/s towards the plate (was towards
     the floor: `from` points at the plate); 3-5 jets of 4-6 small bits at 2.4-4.2 m/s (falling off along each jet); jelly blobs 0.8-2.4 m/s. x FleshChunkThrow.
113. Owner's test of 112: slits gone; the game's flattening ("it literally squishes him flat") looks bad and should be replaced, blood floated in the air where he was
   crushed, the brain flew out but the press's plate stopped it. Now (waiting for the owner's test):
   - Crushed skin (FlowCore.Crushed.cs; [Interaction] CrushedSkin, on; menu "Flattened skin looks crushed"): every 0.2 s one pressed body (pressFlat) is looked at, part by
     part (not the head: it caves / is crushed flat), 3 rows x 16 ways of PressIn; >= 8 mm pressed in -> an OpenWound Kind 11 in `crushSheets` (16 a body, 32 in all), made by
     FleshOpen.MakeBurn with `Crush` (the burn sheet's machinery: his skin as ours, claim / cover per skin point, bind-space field, burnMat = TornSeam at 2460 with _ZWr 0;
     TornRim.Burn + Crush -> _TornDown.w 4.4). Stage 0..5 = 5 x pow(Pp / R0 x (0.6 + 0.4 PressK) / 0.45, 0.7) (CrushStages). SmoothPress: the press's 16-way x 2 cm facets
     smoothed over (the sheet only ever goes out from them), and where its flat face meets his side (a sharp edge the lattice cut across) pushed out past it.
     The sheet reaches 3 cm past the dent (its see-through outer band showed the game's edge), solid from ~1 mm pressed in. Made anew when the dent changed by 15 %.
     Look (CarlFlowTorn.cginc, w > 4.2): reddened -> mottled purple bruise with blotches of near-black blood under the skin and pinpoint bleeds, scraped streaks (raw
     pink-red, wet), blood seeping where hardest; from stage ~3.4 skin split open (cutKind 1, 3 mm wider lids), burst places (muscle, never to the bone), patches torn off
     (CrushRow: epidermis, dermis, fat bulging, torn fat, muscle). No blisters, no smoke. Bench TempOpen.Crush (FlatDent = a faceted press dent; 6 cases, green = the game's
     flattening): 0-60 px on most views, 2-7k in the extreme 6 cm flat chest (thin slivers at its sides and split tips; was 39k).
     Log "body N's X CRUSHED SKIN / crushed further: pressed in up to A cm by a machine (stage S of 5, ...), the game's creases smoothed over by up to B mm; N splits ..."
     / "... too little for crushed skin"; status "crushed skin over flattened parts N (made, made anew, too little; pressed in at most X cm, ...)".
   - Floating blood: a press's plate (`HydraulicPress.All[i].Platen`, a Rigidbody, found every 2 s) was taken as a floor / ceiling by the scans while it was down, so blood
     stayed there when it went up. IsLoose counts it as loose (floor rays pass through, wall / ceiling cells on it are no wall), a floor cell's sphere test that only finds the
     plate (OnlyPlaten) scans through it, and blood landing on it (QueueDeposit) is left out.
   - Brain past the plate: SqueezeHead's lumps, jets and skull bits under a plate (PlateOver: the press's Face bounds over his head) fly flat along the gap (no fall, no rays)
     until out from under its footprint or 0.9 s, then get their throw towards the plate back (FleshBit.SqTo / SqMin / SqMax / Kick); jelly blobs go flat and 1.5x.
   Status (press part) "press plates N (never floor or ceiling for blood: looked through by scans Nx, blood landing on them left out N; bits squeezed out flat under one N,
   out from under it N)". Only HydraulicPress plates are known; other machines' plates (if any) still count as floors.
114. Owner's test of 113: no crushed skin seen (the game's flattening as before), pieces of our gore floating, the brain still stopped by the plate. Now (waiting for the owner's test):
   - Crushed skin: the log said "pressed in at most 0.0 cm": LookForCrushes never reached a sheet (it took each part's middle from its HitZone's transform, 3 rows round it; which early
     exit it was isn't known). Now only parts the machine pressed (pressParts), from the part's centre of mass, rows every 3 cm over its length, 8 ways; DebugLog (first 24) "body N looked at
     for crushed skin (pressed in at most): <part> X cm; ... -> <part> to be made / none to make now" and why one isn't made ("his skin's radius there reads", "can't be laid over his skin",
     "nothing asked of the game"). If none is still made, those lines say where it stops.
   - Floating (capture 20261219-113840: his head's torn rim ~5 cm above his flattened head, chest holes 1.5-4.5 cm off): the game presses a part by moving every point toward its
     chain's axis (rest space) by a share per 2 cm row and 16 ways (HumanoidTissue.PressedLocal54, read from its machine code; PressDent51 = what that moved his skin in). FlowCore.Pressed.cs
     WarpRim: torn ends (heads, necks, limbs; not holes or sheets) on a pressed body moved the same way, from the shape they were made with (TornRim.PressP / PressN / PressTips), again when
     the press changed (PressSig); share = 1 - PressDent51 / RestRadius47 per row and way. Holes remember PressIn at their probe places (ProbePp) and are made anew when it changed > 6 mm (StillAsDeep).
     Log "body N's <torn end> pressed flat with him (N points, down to X% of its radius from his middle)"; status "our gore pressed flat with him: torn ends Nx (most X% in), holes made anew in a deeper dent Nx".
   - Brain: of 66 bits squeezed out flat only 35 got out from under the plate (0.9 s, plate ~2 m): now each flies flat as long as it takes to leave the footprint (sped up to be out in ~0.6 s,
     <= 5 m/s), no kick up while still under it, and the plate never stops a flying bit (StepFlying passes through platen hits). Status (press part) adds "still under it when its time ran out N,
     passed through the plate N". Jelly blobs (soft bodies) unchanged.
   Owner's test: floating fixed, bits and jelly get out; jelly blobs should be bigger (now only the 3 biggest shapes under a plate, 2.1-2.7 cm); crushed skin still not made:
   the log said "Chest 1.2 cm -> none to make now": a new OpenWound's DueAt starts at float.MaxValue, so LookForCrushes waited for ever. Now DueAt = 0 when made (owner: works).
115. Owner: crushed skin "looks a bit weird, ... could be more gruesome" (capture 20261219-121200: a pale pink sheet, grey-purple blotches; log: chest 4.2 cm in = stage 1.8, 0 splits);
   strings of gore from where he was crushed up to the plate, stretching as it goes back up. Now (waiting for the owner's test):
   - Stage (CrushStages): by share of his radius OR how far pressed in, whichever is more: 5 x pow(max(pp / r0 x k / 0.45, pp x k / 0.055), 0.6) (1 cm ~1.8, 3 cm ~3.6, 4 cm ~4.3).
     FleshOpen.Burn.cs (Crush): mashed places from stage 4.2 (more, 7 cm grid), splits from 2.9 (6.2 cm grid, up to 16, 1.45x gape, ragged: wandering line + jagged width),
     torn-off patches from 2.5 (up to 22, all over); splits cut down from his flattened skin, not our sheet (LiftAt / MaxLiftAlong: SmoothPress's lift per place); lids capped past both tips
     (the game's flattening showed as wedges there). Shader (crush branch): bruise darker from stage ~0.8, near-black blotches from 2.1, blood in the creases and seeping from 2.0,
     scrapes raw red from 1.9 (pale pink read as chipped paint). Bench TempOpen.Crush: front views 0-35 green px, but the 6 cm chest's sheet sides (as in 113).
   - FlowCore.PressStrings.cs: PressOnPart -> NotePressTouch (the press whose Face is over the contact point); once its Platen is 6 mm above its lowest, StringToPlate: (5 + 13 c) x
     (trunk 1.4, head 1.2, limbs 0.8) x SinewStrands strands from his top (where the face was at its lowest, within 3.5-10 cm) to the face (platen's transform): 28-40 % ropes of meat
     (snap 14-69 cm further), the rest sinew (4-56 cm); clots; snapped ends hang off him and the plate; blood drips off the plate's face 4-9 s. Log "body N's part P (...): the press's
     plate goes back up (crush c, X cm up already): N strings of sinew and N ropes of meat stretch up to it"; status "strings up to the press's plate: N places (sinew, ropes, drips off the plate; touches watched)".
116. Owner's test of 115: looks good; strings gone too soon (log: 167 of 170 snapped within 5 s, pulled to 45x), wants gore stuck under the plate, very laggy (log: Sanguine 3-5.6 ms,
   "organs" 1.3-2.9 ms with no organ moving; frames 17-20 ms against 7). Now (waiting for the owner's test):
   - Strings to the plate snap 0.18-1 m (sinew) / 0.45-1.3 m (ropes) further. StickToPlate: as it goes up, gore lies pressed on the plate's face where it held him (FleshBit
     ChunkState.Plate: Holder = platen transform, Lp / Lr): his head 6-12 pieces (70 % brain, bone, meat), trunk 3-7, limbs 1-3 (x FleshChunks); they drip (3-7 drips) and drop off,
     30 % within 0.4-2.9 s, the rest 6-46 s. Status adds "gore stuck to it N (fell off N)".
   - Lag: the cpu part "organs" was everything from UpdateOrgans to UpdateStrands; now split: "organs", "heads, torn ends, jaws, limbs, spines", "crushing and holes", "burnt and
     crushed skin", "strings and stuck weapons" (read those next). Fixed without numbers: WarpPressedRims only while he is pressed (pressLastAt, PressedLately 1.5 s) and once for a new rim (it
     warped a rim every 0.05 s for ever); LookForCrushes every 1.5 s once no one is pressed (0.2 s while pressing; ~2000 game calls a look); crushed sheets ~11k points (step
     sqrt(area / 11000), 2.2-4.5 mm; a flat chest's was 76k). Bench TempOpen.Crush: same look, green as 115. The GPU part (frames) not measured.
117. Owner's test of 116: plate gore too little, his skin flickers (also on the dead after a minute or two), crushed skin's many small splits should be one or two big ones. Now (waiting for the owner's test):
   - Flicker (from the log, not seen): the sun probes round our wounds often saw 1-3 of 8 on a body lying still and read 45 % then 100 %; a reading now counts by how many
     it saw and only creeps (0.08-0.35 of the way), StepSun eases over 0.6 s (was 0.15). And crushed sheets were made anew long after the press (right thigh 22x:
     rows measured round his part's moving middle) and press-dented holes likewise: both only while PressedLately (2.5 s).
   - Plate gore ~2.5x (head 16-30, trunk 8-18, limbs 3-8, in clumps of 3, pieces 8-28 mm).
   - Crushed skin (FleshOpen.Burn.cs, Crush): no small mashed places; 1 split from stage 2.9, 2 from 4.2: at the best place towards the sheet's middle (stage - 2.5 x
     (u/uMost)^2 + (v/Hv)^2, within 0.6 of its size), 8-18 cm long, 1.6-3.6 cm gaping, ragged, down into mashed muscle (cutKind 1); the second 6.5-9.5 cm beside the
     first, roughly along it. Torn-off patches at most 8 (were 22). Bench TempOpen.Crush: green as before.
   Owner: flicker gone, splits better.
118. Owner: our blood doesn't show on the press's plate (blood landing on it is left out since 113). Now (waiting for the owner's test): where the plate held him, as it goes back up,
   StainPlate (FlowCore.PressStrings.cs) puts a big blot (head 18-26 cm, trunk 22-32, limbs 10-16, x 0.6 + 0.6 crush) and 3-6 small ones on its face: quads with the footprint
   shader (printMat), _PrintInfo.x = 2 = Blot in CarlFlowPrint.shader (uneven round smear, fingers, drops round it; ages like prints), following the platen's transform
   each frame (PlateStain Holder / Lp / Lr), 48 at most (oldest reused), gone with the clear-blood key (ClearPrints). Status (press strings) adds "blots of blood on it N (now N)".
   Owner: "just preplaced blood stains, not our fluid blood". Now (same item, waiting for the owner's test) the plate's face is FLUID: FlowCore.PlateBlood.cs. WallPlane.Holder = the platen's
   transform: a ceiling plane of its own (PlatePlane; PlaneFor never matches it), and every frame MovePlates moves its C, its tiles' Origin / BaseY and their views by as much as the
   plate moved. Beds are kept as the plate stood when the plane was made (bed = hp.y - PlateDy), so tiles scanned at different heights fit. Scans accept the platen for its own
   tiles (OnItsPlate; else IsLoose refuses it, 113); its tiles are never settled, ghosted or revived. Drops hitting its face go there (StepFlights: PlateHit -> SpatterWall onto it);
   StainPlate lays his blood as fluid (head 12-30 ml, trunk 15-40, limbs 5-13: 55 % in the middle, the rest in 4-8 splats round it); it hangs, gathers and drips like any
   ceiling. The blot decals are no longer laid (code and shader Blot kept). Status (press strings) "blood on presses' plates: N plates, N patches (drops landed on them, laid
   where one held him ml, moved Nx)"; DebugLog "blood on the face of a press's plate ('X', face at Y m): its own ceiling, going up and down with it".
119. Owner: the plate's fluid blood works. Next on the gore list: fingers. CARL's hands are smooth paddles (no finger bones, BoneId HandL / HandR only, nothing at
   finger level in his skin); owner picked "a mangled paddle". Now (waiting for the owner's test; FlowCore.Hands.cs): a wound on a hand (LimbShot -> HandTakes) is placed
   on it in rest space (MeasureHand: wrist = its joint's anchor, length from RestRadius47 along the arm's column, widest way and half width at its middle). Under 40 % of
   its length out = his wrist: counted for his forearm as before (LimbPart). Farther out: the end (tip) or one side (|side| > 0.38), adding up per piece (HandState):
   pellets cc / 45, a blast cc / 60, a bullet min(0.38 + cc / 35, 1.15) (pistol 2 hits, rifle 1), x LimbTearing. At 1 a LimbJob with Hand set -> CutHand: the game's blade
   (Chop, only that hand, its own pieces from the second cut) straight across at 56-66 % of its length, or slanting off that side; each later cut 9-15 % nearer his wrist,
   down to 36 % (then his forearm's). The piece is the game's own loose piece of him. Both faces: TornLimb.Rim bones 4 = a row of 3-4 finger bones (3.2-5.2 mm) across its
   wide way, snapped and standing out; low flaps (high 0.55 R), 3-6 short thin shreds, 2 hanging shreds; small bits and a little blood. Blade cuts through a hand get clean
   ends of ours (CleanCut now allows Hand). Bench TempLimb.Hand (paddle 9 x 3 cm; straight, both slants, a second cut): no line where ours meets his skin.
   Log "body N's Left hand hit (its end / a side of it): tip N%, sides N% / N% of tearing off -> it holds / ITS END TORN OFF (N% of it stays) / A PIECE TORN OFF ITS ONE SIDE",
   "body N's Left hand TORN by bullets: its end / aslant off a side, N% of its X cm left on (it is W cm wide, T thick); cut by the game: ..."; status (limbs part) "hands
   torn: pieces off N (ends, aslant off a side; hits on the outer part of hands, not cut by the game)". Unknown: how the game's hand lies in rest space (its length and widest
   way are measured, not known); if "not cut by the game" counts up, those log lines say where.
120. Owner's test of 119: hands seldom tore ("our previous shooting limbs off feature takes his hand off before it can"), shapes still on legs that came off, and
   "limbs that come off stretch weirdly for a moment". Now (waiting for the owner's test):
   - Hands: the log had every hand 28 cm long (as long as his forearm: the skin model's radius along his arm never ends past his fingertips), so hits on most of
     a hand counted as his wrist (< 40 %: for his forearm, which then tore off at the wrist), and cuts at 56-66 % of 28 cm passed his fingertips ("+0"). MeasureHand
     now reads his hand off his skin (HandFromSkin: the points his hand's bone holds >= 0.5, through its bind and transform into the game's rest space): length = 97th
     percentile along the arm, its middle across it at 8 steps (HandMid), widest way by the spread of its middle part. Only < 12 % of it counts as his wrist. Measured
     once (a guess, < 19 cm, is tried again after 20 s while no piece is off). Log "... TORN by ...: ... (it is W cm wide, T thick, measured off his skin / a guess)";
     status "hands torn: ... by the wrist (his forearm's) N".
   - Stretch: a hole of ours near a joint bends with the bone across it (BendWound), and let go of it only once that was 14 cm (25 cm for a piece) off its seam: a shin
     hole by his knee followed the thigh's stump, a forearm hole by his wrist the end of his hand that flew off (log: "bends with Left hand, Left hand past the cut"), its
     skin stretched across the gap. Now RootOf (FlowCore.Open.cs): which body each of his parts' and pieces' joints lead up to (once a frame); a bone on a piece apart from
     the hole's own lets go at once (from 8 mm), and LookInto never takes such a bone. Status (bullet holes part) "holes let go of a piece torn or cut off him at once N".
     In case the game's own skin stretches too (FlowCore.Limbs.Stretch.cs, DebugLog): for 1.2 s after each limb / hand torn off by us, every frame, the game's meshes of
     him (his whole skin, cut mesh, its copy, inside) skinned as drawn; log "body N's X came off: the most stretched of the game's drawn skin within 30 cm of the cut ...:
     Rx (a triangle .. cm across drawn .. cm) in its <mesh> part N ('shader'), on bones ..., T ms after the cut" or "nothing ... stretched".
   - Shapes on legs: not found in the log (the game's skin near those cuts reads as each piece's own). F9's info.txt now lists, near each cut end of ours on the nearest
     body, what of the game's is drawn within 15 cm as it is now: mesh, drawn or not, part and shader, bone, triangles, how far off / past our end, stretched. Asked the
     owner for a capture of it.
121. Owner's test of 120: stretch fixed, hands seem to work. Shapes on legs (captures 20261220-132543 / -132606 / -132623): a pink faceted hollow sleeve
   (dark grey inside) standing 8-15 cm past our torn leg end. The new readout found nothing of the cut meshes that far past it, and every capture said "its torn
   skin hidden on 0": HideTissue never once found the game's torn skin (TornTissue1050: lips and flaps along cuts, CutLips61 / BladeLips1060). Now TornTissueOf
   looks it up by its dictionary, else by walking it (key or its `body`), renderer `smr` else `Renderer`; DebugLog "body N's torn skin of the game's not hidden:
   why". F9's readout adds that torn skin and every renderer of any kind whose box comes within the face's reach + 8 cm of each end of ours (path, drawn, layer,
   shaders and queues, box, how far off our end). Waiting for the owner's test (the sleeve gone, or a capture naming it).
122. Colour by thickness on floors (owner passed on a friend's write-up: a thickness map, Beer-Lambert absorption over the floor, neutral wet reflection, drying by
   roughness; Sanguine had all but the absorption; owner: "try it on floors"). Setting [Look] ThicknessColour 1 (0 = the old look), menu "Colour by thickness";
   global _CFAbsorb = (on, 1.0 per mm, 0.012 mm, 0.85) from FlowCore (AbsorbPerMm / AbsorbTintMm / AbsorbMost). CarlFlowSurface, floors only: the light going down
   to the floor and back up is soaked up per channel, T = exp(-2 (d + 0.01 mm) k), k = 1/mm + ln(1 / hue) / 0.012 mm (hue = the blood colour / its brightest
   channel: the colours it lacks go within hundredths of a mm), x 0.85, x how saturated the colour is (white / grey blood: milky, nothing through), x (1 - clot skin),
   x 0.6..1 as it clots. Emission += the grab (the screen before the pools, at this pixel: the floor lit and shadowed as it is) x T x (1 - what it mirrors);
   albedo = the deep body colour x (1 - T); wet blood's alpha 1 (drawn, not blended: the half-cell strip two patches both draw comes out the same). Without the
   +0.01 mm every spot had a soft pale-pink halo (the "watery" look the owner rejected before). Walls unchanged. Bench TempGore.Absorb (BENCH_FLOOR light / dark,
   BENCH_ABSORB 0 / 1, BENCH_ABSORB_K): light tile = clear scarlet thin spots and a red rim on pools (grout shows faintly through the rim), dark concrete = near
   black-red thin blood, deep pools as before; pictures dist\handoff\tools\absorb2\compare_*.png. Waiting for the owner's test.
123. Owner's test of 122: lag, neon blood on ramps, bright outline round dried blood, distant blood "pulsing", the sleeve still on cut legs, wanted the game's small sprays where he is
   shot and droplet-shaped blood out of a cut neck (capture 135840). Now (waiting for the owner's test):
   - Lag: blood landing > 8 cm above a scanned floor (but within BakeDown) made a NEW patch at that height every time: 200+ patches stacked at one spot, each drawn at full
     detail (F9: blood patches 3.3-5.4 ms a frame). FindOrMakeTile: FindTile, else FloorBelow (the highest scanned floor under it within BakeDown: laid there), else
     CreateTile; splats waiting for a scan go onto the floor found (OntoBed). Route, AllBlood, Rinse use it. Status (tiles) "blood over a floor laid on it N (waiting for
     its scan N), most patches at one place N".
   - Neon / bright rims (item 122's look through thin blood): AbsorbPerMm 2.5 (was 1.0), AbsorbMost 0.7 (0.85), less of it as it ages (x0.2..1 by freshness) and none on
     a drying rim (rimDry), the light let through capped softly over 0.3. Bench TempGore.Absorb (absorb3): crimson thin spots, no bright pool rim.
   - Pulse: the broad undulation's drift was time x freshness, so the pattern slid forward and back as blood aged (and jumped where new blood came). Now a steady drift,
     x0.35..1 by freshness, gone where a cell is under ~2 px (nearK); drop ripples x0.3 where cells are small on screen.
   - The sleeve on cut legs (F9: 'Humanoid 06/Left thigh/Cut lining', a MeshRenderer, Standard): the game's "Cut lining" objects under our cut ends' bones and heads' torn
     rims are hidden like the bone stubs (looked for 4x a second). Log "the game's 'Cut lining' on 'bone' not drawn under our end there"; status (limbs) "... its cut linings N".
   - Droplets: drops within ~1 m are drawn 1.3x (DropletSize's 2x from 3 m on), fast drops get a tapering tail behind them (AddTails), stream pieces are pinched in the middle
     (two quads, narrower the farther apart their drops): a jet breaking into drops, not rods between balls. The game's Puff drops (its small spray where a shot goes in,
     not drawn since item 13) are drawn as a puff of fine specks (the blast mist's look, uv2.x 3..4), growing and thinning over their life. Status (drops) "droplets with
     tails N; the game's puffs where shots go in drawn as specks N".
   - Gun over gore (item 86) put SHARED materials at 2505: the AK's sleeve is drawn with the lab's 'Floor' (also 'Graphite', 'Joint rubber'), so the level's floors and
     target pads were drawn after the blood (its room light and see-through read the picture before the floor). Now each weapon renderer gets copies of its own.
124. Owner's test of 123 (captures 20261220-185340 head, -185502 leg, -185834 / -185950 floor): lag better, shapes on limbs fixed; next: blood, not gore. Now (waiting for the owner's test):
   - Rectangles at the edges of dried blood / patches stacked at one spot (status "most patches at one place 47", "blood over a floor laid on it 0"): floor cells were
     scanned as Wall where the scan's sphere met the player's capsule or a body; blood landing there fitted no patch, so a new one was made each time, and the stain was cut
     out in squares (the surface shader clips blocked cells). Scans see through the player (RefreshPlayerRoots: player / mine roots) and loose things (OnlyPlaten, IsLoose);
     blood landing on a blocked cell rescans the Wall cells round it (BlockedAt / RescanAround: +-4 cells, once per 0.5 s a patch); no new patch at the same height (FindNear
     0.2 m). Status "most patches at one place N (another refused there N; blocked cells scanned again N, free now N; scans through the player or loose things N)".
   - Black line round drying floor blood: 123's light through thin blood left the albedo near black on a drying rim. CarlFlowSurface: thruA = thru x (1 - 0.9 rimDry), the
     wet colour goes to the dried one there.
   - Blood moving close up: the WAVE pass (CarlFlowSim 6) was kicked by every creep / drying change: changes under 3 um a step make no ripples; the broad undulation is static.
   - Drop marks (owner: a cut neck's blood on the GROUND drop-shaped): the droplet grid keeps each drop's velocity and whether it is a Spurt (oxVel / oxSpurt, ImpactVelAt);
     a spurt's drop landing at a slant (> 0.5 m/s across) leaves DropMark (FlowCore.cs): a compact stain drawn out along its way (1 / sin of its angle, <= 3.5x: two blots),
     a thin tail (SmearLine) and now and then a fleck ahead; from Spatter and LayGameSplat. Status "spurt drops leaving drop marks N".
   - Arteries (owner: neck / aorta faster, bigger drops; lesser ones slower, smaller; [Interaction] ArteryStrength 1, menu "Big arteries bleed harder"): the Emit prefix (now
     by ref) scales the game's Spurt drops by the part they come from (FlowCore.Vessels.cs VesselClass: chest / pelvis / head = carotid, subclavian, aorta, iliac x1.22 size,
     x1.15 speed, x1.35 drops (EmitBeside: a second drop of the same spurt); thigh x1.09 / 1.05 / 1.12; upper arm as is; forearm / shin x0.82 / 0.86 / 0.72 (some left out);
     hands / feet x0.72 / 0.8 / 0.58). The game's own blood loss (when he dies) is unchanged. LabEffects.Artery989 is only the gush SOUND (read from its code).
     Status "spurts from big arteries N (one more beside them N), from small ones N (left out N), part not known N".
   - Head gore's blood (capture 185340: our coat 115 against the game's film 160 beside it, both drawn at once): heads' torn rims and limb ends (CarlFlowTorn, not wounds) lay
     our blood INTO the game's film (t.r += ours, its age from the rim's) and draw it with GameBlood (the game's colour model, edge and light via Film); no coat of our own over
     it. Bench TempTorn.Heads: crisp bright runs, no line.
   - The plate off a leg shot off (capture 185502: 27 triangles of his WHOLE skin 'Connected humanoid surface' on 'Left thigh past the cut', up to 8 cm past our end):
     StripUnder also strips b.Skin's mesh (StripMesh whole: only the collar and as-drawn rules) if no other body shares it (WholeIsHis); its triangles are kept (SaveWhole)
     and put back when our ends go (GiveBackWholes) unless the game made the mesh anew. Status (limbs) "his whole skin past them N triangles (given back Nx)".
125. Owner's test of 124: arterial blood and neck spurts liked (leave them), most fixed. Now (waiting for the owner's test):
   - Shot-off leg "two disconnected parts" (captures 20261220-201044 / -201054: a window cut out of the off piece's skin right behind our rim, a sleeve of the game's skin
     standing past it): the readout had the shin's skin 7.8-14.7 cm "past" the end on 'Left thigh past the cut': that cover's plane faced INTO its own piece (the game's
     cut face, oriented by vertex normals), so the strips took the piece's own skin and kept the sleeve. OrientCover (FlowCore.Limbs.Hide.cs, AddCover): each cover's N is turned
     away from the centre of mass of all parts and pieces under the same joint root (RootOf). His whole skin (b.Skin) is now stripped only by its drawn shape (WholeSides: bones
     whose drawn points lie mostly on our side are ours; stretched across the gap / going with our end past it), not by the cut mesh's rest-space plane (its rest space may differ).
     Log "body N: our end on 'bone' faced into its own piece (its mass X cm past it, M kg): turned round"; status (limbs) "ends of ours turned to face out of their piece N
     (of his whole skin's still facing in as drawn N)".
   - Head gore colour / line (capture 20261220-201140: our rim's skin 183 161 142 against his 191 171 156; our blood 158 against the game's 119-134): CarlFlowTorn.cginc, heads'
     torn rims and limb ends only (_TornDown.w 0.5-1.5): the probe reflection isn't held down face-on (his skin shader is Unity's Standard with the probe whole; the edge-on cut
     stays), and the game's film colour (`under` in LightingTorn) has diffuse x0.78. Bench TempTorn.Heads: runs 118 -> 92, our skin +7 %; wounds unchanged.
   - Shooting the top of head gore (owner: "the top parts of it have no collision with bullets ... unless you shoot lower where his base model is"): the game's bullets
     (FireThrough) cast on every layer but 2 and 9 and skip triggers; its head ends at its cut; our rim has only the layer-2 ball. FlowCore.Heads.Shot.cs: postfixes on
     LabPlayer.FireRound(origin, direction) and FireShell (LastShellOrigin, LastPelletDirs / Ends) note each shot's line (FireThrough itself returns RoundResult, a game struct
     holding references: not hooked). Each frame the lines are tested against every torn head rim's mesh (bone space, box first); a hit > 1 cm above the cut with nothing on the
     game's bullet layers in front of it (0xFFFFFDFB; the player's own colliders ignored) is ours: blood out both ways (HeadBlood), a bit of skull / meat / brain (Throw), a
     blood spot on the rim, the Hit sound; HeadState.Hurt += (round 0.12 + J / 2200, 0.15-1; pellet 0.06 + J / 1600, 0.10-0.40; J = GunPerShot) x HeadBreaking, past 1 BreakHead
     Burst towards the hit (Retear: broken off farther on that side; after two, down to his jaw). Log (first 16) "body N's torn head shot above his skin (N rounds, the highest
     X cm over the cut): what stands at N% of breaking farther[ -> BROKEN OFF FARTHER]"; status (heads) "torn heads shot above his skin N (shots followed N, stopped in front
     of it N; bits knocked off N, broken off farther N; hooks N of 2)". Untested in the game: whether LastPelletDirs is filled when FireShell returns (pellets may fly).
126. Blood realism, first part (owner's picks from my list; next build: blood in fire, blood settling in the dead; surface soaking parked: the game's floors
   are all smooth, the owner's idea of a map with carpet / wood as a side project maybe later). Waiting for the owner's test:
   - Drying rings ([Look] DryingRings 1, 0..2, menu "Drying rings"; _CFReal.x): CarlFlowSurface, floors only: the residue here against the most within ~5 cm
     (stainMax, from the interior ring fetches) = how far in from a stain's outline; a band to a quarter of that is darker than even a thick stain (the thin
     edge used to be the lightest red), the middle of a thin stain (drops, thin pools; not over ~2 mm of residue) lighter and browner, a little sheen, solid.
   - Clots in big pools ([Look] PoolClots 1, 0..2, menu "Clots in pools"; _CFReal.y): where blood stands over ~1 mm, a warped noise fixed on the floor
     (2-5 cm lumps), more of them as the pool ages (threshold by 1 - fresh01): raised ~1.6 mm (slope into the normal before the 0.6 cap), darker in the
     blood's own hue, glossier, nothing of the floor through them; dried, darker spots where the stain is thick.
   - Spatter marks for all fast drops ([Look] SpatterMarks 1, 0..1 = share of them, 0 = spurts only, menu "Spatter marks"): MarksDrop: any drop landing
     with > 0.8 m/s across (and at least 0.6 x its fall) leaves item 124's DropMark (drawn out along its way, tail), and over 3 m/s 1-3 thin spines ahead
     of it. Status "drops leaving drop marks N (of them spurts N, with spines ahead N)".
   - Cast-off (FlowCore.CastOff.cs; [Interaction] CastOff 1, 0..3, menu "Blood flung off weapons"): a melee weapon (not fists) that hits a body part
     (MeleeHand.HitAt with a HitZone, or W.EdgeCutAt958 into a body part; swing peak > 2.5 m/s) carries 0.8 + 0.25 x speed ml (x1.3 cutting), up to
     5 (blades) / 6 / 7 (axe) / 9 ml (hammers); dries off it over ~70 s. Its outer part (45-100 % of grip -> tip, MainGrip to Foremost) flings drops
     at (tip speed - 3)^1.4 x (4 + 10 x load) a second, each with that point's own velocity (Spray / Spurt 30 %, 0.9-4 mm, own source 0x39000000+),
     followed for walls (TrackDrop), FlyBudget; held still (< 0.8 m/s) it drips off its lowest end. Log (DebugLog) "the Axe bloodied by a hit on ...",
     "cast-off: N drops flung off the Axe at X m/s (Y ml left on it)"; status "cast-off: weapons bloodied Nx (most on one X ml, now Y), drops flung N
     (ml, fastest swing X m/s), drips off it N". The weapon itself isn't drawn bloody (the game doesn't).
   Bench TempGore.Real (BENCH_REAL "rings clots"; fresh, clotting, dried; off / on).
   Owner: cast-off works but too much (a small stab dripped a lot, never stopped). Now one add a blow (0.4 s apart: the game reports a cut every frame a blade
   stays in him), 0.3 + 0.12 x speed ml, weapons hold 2.5-4.5 ml, dries off over ~25 s; only a share (Coat.Drippy: 35 % of each add, <= 1 ml, gone in ~10 s)
   drips (0.07 ml drops, quick at first); flinging (speed - 3)^1.2 x (2 + 5 x load) a second, <= 4 a frame. Waiting for the owner's test. Owner: wants a test map with
   other surfaces (for soaking) and then a real custom map for the game (people on the modding server ask for one).
127. Blood realism, second part (owner's picks). Waiting for the owner's test:
   - Blood in fire (FlowCore.FireBlood.cs, CarlFlowFire.cginc, Sizzle.cs; [Interaction] BloodInFire 1, 0..2, menu "Blood boils in fire"): every 0.25 s the
     game's fires (FireSource.All: Lit, not Cold919; radius = Radius, a chamber's Half; Level < 1.5 scales it) and burning parts of bodies (OnFire / flameNow,
     0.3 m round the part) are heat, the 8 nearest within 40 m -> _CFHeatK (count, setting), _CFHeat0-7 (xyz, radius), _CFHeatS0/1 (strength). Sim pass 1 (floors):
     boils off 0.3 mm/s x heat (half left as crust), ages it, and oxidation goes past 1: 1..1.3 cooked (while wet), 1.3..2 charred (only once dry); the oxidation
     clamps keep values over 1 (SIM, SETTLEDRY, SETTLEIN). Surface: heat per VERTEX (Input.heat; called in the fragment it crashed the surface preprocessor),
     bubbles swelling and bursting (Boil, 12 / 7.5 mm cells) while wet, cooked dark brown, char = black crust cracked into plates (Craze, warped, uneven, not
     round every plate; the floor shows a little through the cracks), lighter curled plate edges, grey ash patches when fully burnt, glassy in patches.
     Steam (BurnFx kind 3, white wisps, 12/s at full) off wet blood in the heat, sizzle (synthesized hiss + crackle + wet pops, 4 clips) once per ~1.3 s per fire
     within 18 m. Heated patches are kept awake (Doze Stir). Log (DebugLog, first 12 fires) "fire 'X' at ...: radius, height, intensity, level, life, age,
     spots -> heat for blood R m round it at K"; status "blood in fire: heat on it now N (most fires N, burning parts of bodies N, hottest K), patches kept
     awake under it Nx, steam puffs N, sizzles heard N". Bench TempGore.Fire (boiling, cooked, charred). FXC lessons: no early return / if-chains in a
     function called inside a [branch] (HeatAt is branchless now); an #include line's trailing comment was suspected but wasn't it.
   - Blood settling in the dead (FlowCore.Livor.cs, CarlFlowLivor.shader = Hidden/CarlFlow/Livor; [Interaction] BloodSettling 1, 0..2, menu "Blood settles
     in the dead"): a body whose heart stopped (Dead or Rhythm Asystole; not the player's) gets one more material on his skin renderer (b.Skin: its mesh has
     one part and already two materials, skin + the game's blood; a third draws the same skin again), queue 2499, Blend DstColor Zero (multiplies what the
     game drew), pulled 2 mm to the eye. Lying (floor <= 45 cm under his pelvis or chest, rays SurfacesMask): it reaches 16 cm up from that floor, on skin
     facing down / sideways; hanging or upright: 50 cm up from his lowest part (legs, hands). Purple-red (x0.68 0.45 0.62), blotchy at first, running
     together; pale where he touches the floor (< 6-20 mm); dark pinpoint spots late (from ~150 s). Starts ~20 s after death, set by ~4 min; turned over
     (pelvis > 40 degrees): half of it goes and builds up on the new low side. Blotches in his pelvis's space. Re-added if the game sets his materials anew;
     taken off when he lives again, is gone, or the setting is 0. 24 bodies at most. Not on the game's cut mesh nor on our gore's skin (a line may show where
     a torn rim or cut end meets tinted skin on his low side). Log (DebugLog, first 12) "body N dead X s: his blood settles (lying, on 'floor' N cm under
     his middle / hanging or upright ...); his skin 'X' with N materials"; status "blood settling in the dead: on N bodies (new, furthest set N%, shifted as
     they were turned, put back on his skin after the game changed it)". Bench TempGore.Livor (capsule man on his back).
128. Owner's test of 127 + requests (the game's skull bits, faces of the hanged, burnt blood under feet, a test map with surfaces). Waiting for the owner's test:
   - The game's own skull and brain bits (owner: "visible"): a prefix on TissueChunks.Spawn(body, at, velocity, spin, volume, exit, rng, part, restFrom, skull) returns false for
     head parts (part's Region Head, or skull) while FleshChunks > 0 (ours are thrown instead). Status (chunks) "the game's own skull and brain bits left out N, hook N".
   - Fire: the sizzle x0.22 (was 0.5), heard to 8 m; boiling in 4 layers of bubbles (21 / 12 / 7.5 / 4.2 mm cells; Boil branchless). Burnt blood under feet (owner: "walking
     through burnt blood puts marks through it", read as a wish): sim pass 1, dry charred stain (oxidation > 1.02, liquid < 0.05 mm) under a pusher is scraped (25-45 %) and
     goes to oxidation 2..2.5 = trodden into soot (CarlFlowSurface crushK: greyer soot, scuffed patches the floor shows through, no cracks or curled edges). Tile.Heated keeps
     pushers on tiles long dry (GatherPushers, Doze). Bench TempGore.Fire (d_trodden).
   - Blood to the head (FlowCore.Congest.cs; [Interaction] BloodToHead 1, UpsideDownKills on; menu "Hanged / upside down: blood to the head", "Upside down too long kills"):
     a rope round his neck (Rope.All, RopeEnd.Neck, tension) or the game's NeckSqueeze: his face above the rope goes dusky purple-red (~30 s), then blue as his blood
     desaturates (ArterialSaturation), pinpoint bleeds late; held / hung upside down (trunk well below level, no floor under his pelvis): blood into his head over ~150 s, dies
     after ~2 min at full (b.Kill). Rope marks: a furrow with bruising where a rope held him (up to 4), deeper with tension, fading over 15 min. All drawn by the livor material
     (CarlFlowLivor.shader: _TintH/_TintL/_TintN/_TintI, _Lig0-3 / _LigA0-3 / _LigK0-3), now also on the living. Log (DebugLog) "body N held by the neck (...)",
     "body N upside down (...): blood to his head N%", "a rope on body N's X ...", "body N died hanging upside down"; status "blood to the head: held by the neck N (...),
     upside down N (...), rope marks N". Bench TempGore.Hang.
   - Floors that soak blood (FlowCore.Soak.cs, CarlFlowSoak.cginc, sim pass 21 SOAK; [Look] SoakIn 1, menu "Floors soak blood up"): up to 8 zones (box + kind: 1 carpet,
     2 varnished planks (seams every 1/7 m of z), 3 raw plywood (grain along z), 4 rough concrete, 5 tiles (grout every 2/7 m), 6 soil, 7 metal); seams and grout lie on world
     multiples, so only the kind is per zone. Liquid soaks into the stain (rate and cap per kind), and while fresh it wicks on (carpet every way, plank seams, plywood grain, grout
     lines; conserved). Pass 21 runs last in each step and writes sCur itself (no swap). In pass 1 FXC crashed even with the soak-in alone; SoakAt in the surface's fragment
     crashed the preprocessor (as HeatAt did): the kind comes per vertex (Input.soak, rounded). Drawn: the floor (grab) darkened by what it holds (carpet fibres fray the edge,
     plywood streaks, concrete pores), matte; seams / grout dark (no pale line through a dried pool); no drying rings there. Zone patches kept awake while wet or fed < 90 s.
     Bench TempGore.Soak (8 kinds, fresh / soaking / dried).
   - Test map (SurfaceMap.cs; [Interaction] TestMap on): "Sanguine surfaces" added to LabMaps.All (prefixes on LabSession.OpenMenu / BootMenu, and from the tick every second;
     MapDefinition as GmConstruct makes one, Modes Sandbox). A 16 x 18 m room 4 m high: the near half the lab's floor (start at 0, 0, -4 facing +z), the far half 8 squares
     of 4 m (carpet, varnished planks, raw plywood, soil; rough concrete, tiles, metal plate, lab floor), a CARL on each, names over them (LabGeometry.Sign), a step and a
     table, 5 point lights (one shadowed), ceiling without shadow. Textures made in code (512, mips, uploaded raw; uv = world / period). Zones set on build, cleared on any
     other map. Log "test map 'Sanguine surfaces' added to the game's maps (N now)", "test map built: ...", (DebugLog) "floors that soak blood up (...): ..."; status
     "floors that soak blood: N (...); test map in the game's list (built Nx, menu hooks N of 2)".
129. Owner's test of 128: the surfaces work, but soak too much and too fast (soil most); tiles only got a texture (blood should run through the grout);
   "walking through burnt blood" meant feet / drags smeared lines through it (they shouldn't: it's burnt); upside down took too long; and with his blood
   in his head his lower wounds should bleed less, his head / neck ones more. Now (waiting for the owner's test):
   - Soaking (CarlFlowSoak.cginc SoakP): rates ~1/3 (soil 0.12 mm/s, was 3), what each holds 2/5 (soil 3 mm, was 20), wicking half.
   - Grout and seams are channels: FlowCore.SoakGroove puts the test map's tile grout 2 mm and plank seams 1 mm below the scanned floor, a cell wide
     (bed; drawn half as deep), and sim pass 21 draws LIQUID along them (capillary: no edge hold or yield, 60x the stain's wicking, only between line cells
     of the same height), so a pool runs out along the grid, soaks into the lines and dries as dark lines. Bench TempGore.Soak (grooves in its bed too).
   - Burnt blood: the trodden-soot pass (128) is gone (sim, surface, Tile.Heated); the wetness map (sim pass 8 COVER) reads cooked / charred blood
     (oxidation > 1.02) as no liquid, so nothing picks it up, smears it, treads it or splashes it.
   - Upside down: his head fills in ~1 min (was 2.5), he dies ~45 s after it is full (was 2 min).
   - Bleeding by where the blood is (FlowCore.Congest.cs PoolBleed / PoolBleedPut, by body id, with his head / pelvis kept each look): along his trunk
     from his head (0) to his pelvis (1) and on down his legs, wound drops (Spurt, Drip with a part) and BodyBlood.Put (now 
ef float ml) x(1 + 1.3 I)
     by his head and neck, x(1 - 0.7 I) at his pelvis and legs (I = how full his head is): more / bigger / faster drops (EmitBeside), fewer / smaller ones lower.
     Status (blood to the head) "his wounds bleeding by it: by his head harder N drops (one more beside them N), lower down less N (left out N), let out
     down him A ml -> B ml".
130. Owner's test of 129 (capture 20261221-010158: red streaks smeared through the charred blood): the soot was fine (back as in 128); what was wrong is that
   feet and drags laid fresh red lines over the char. Also: head bullet holes (99) vanished when his head caved in, split or broke, and shots into head gore left
   no holes. Then the map (ideas asked first). Now (waiting for the owner's test):
   - Char: the trodden soot of 128 is back (sim pass 1, surface crushK, Tile.Heated); the wetness map's 4th channel carries the share of charred cells per
     block (deepAt + 0.9 x share, read as charCell; CharAt(t, p)). Blood carried on feet / dragged parts over char (> 30 %) is rubbed off on it (lost, no
     SmearLine), and no red footprint is laid there (half the foot's load goes). Status (fire part) "blood on feet / smears rubbed off on charred crust instead
     of laid red Nx (ml)".
   - Our holes in his head as it breaks (FlowCore.Heads.Holes.cs HeadHoleFate): split in two = cut along the split like the caves' gore (SplitCaves / CutCave,
     CaveHalf now copies the rim's own look flags), kept while it only hangs open; broken open (burst, blown, flower) = kept if it lies wholly below the game's
     cut and our rim's breaks (Breaks via the rim's Bind), cut to what is below them (TornRim.Kept, never made anew); popped off at the neck = kept; shot off
     down to his jaw = gone. One a cave comes over, or past the cut, goes, but its place stays as a shot hole on what is there now.
   - Shot holes in our head gore (shotHoles per body: transform, place, radius; 24 a body): ShootRims' hits above the cut (RimHitLooks), shots into a caved-in head
     (HeadHoleMay refusing under a cave -> CaveShot), and holes that went (HoleToCave). Every torn head rim (not a neck, not the jaw piece) and every cave / jaw-gap
     sheet gets the nearest 8 as _TornH0-7 / _TornHN (RimShotHoles in RimBlock); CarlFlowTorn.cginc ShotHoleD: a dark ragged hole (not clipped: through it one saw
     the far side's skin as a pale dot), a ring of torn meat and blood round it, ours even in a sheet's see-through band (o.Seam x (1 - holeShow)).
     Bench: TempTorn.Heads / TempOpen.Cave with BENCH_SHOTHOLES=1.
   Log (DebugLog) "body N's head broke open, but the hole of ours X cm below the game's cut stays (N of M triangles left below it)", "body N's head with a shot's
   hole of ours split in two: its gore cut along the split"; status (holes part, end) "shot holes in our head gore N (widened N, now N; of them shots into a caved-in
   head N); our holes in his head kept as it broke below the cut N (cut to it N), cut along a split N, left as shot holes on what came over them N".
   Owner (later): the head holes still go when the head breaks; parked ("lets work on the map first").
131. Map "Last Stop", a gas station at night (owner's idea; owner picked night and CC0 photo textures). Stage 1 = the place itself, lit; hazards come next.
   Waiting for the owner's test:
   - Built in the Unity editor from code: UnityProject/Assets/SanguineMaps (Editor/GasStation.cs = the layout, MapKit.cs = materials / meshes / models / lights,
     MapBake.cs = bake, convert, probes, prefab, bundle, bench shots; Shaders/MapLit (lit surface + baked light), MapGlass, MapSky). Source art (git-ignored,
     Source/ and Built/) comes from tools/maps/fetch-gasstation.ps1 (ambientCG + Poly Haven, CC0, credits in GasStation/CREDITS.txt) and gasstation-signs.ps1
     (signs, price board, pump faces, product labels drawn with System.Drawing; the brand "LAST STOP" is made up). Bench: bench.ps1 SanguineMaps.GasStation.Run <out>
     (BENCH_NOBAKE=1: layout only). The whole run (layout, GPU bake, bundle, 8 pictures, the list picture) takes ~1-2 min.
   - Light: Renderer.lightmapIndex is stripped in the game, so Unity's lightmaps can't be used. The editor bakes (Progressive GPU, Mixed lights IndirectOnly,
     9 texels/m), then each baked mesh gets a copy whose uv2 points straight into the atlas, its materials a copy with the atlas (converted to gamma, BC6H) as
     MapLit's _MapLight. Lights kept in the game (real time direct, their bounce baked): 7 canopy spots (4 with shadows), 6 store lights (3 shadowed), the middle street lamp,
     the moon; baked only: awning downlights, wall lamps, floods, the other street lamps, glowing signs. Reflection probes baked to cubemaps (Custom mode).
     Things not baked (goods on shelves, drinks, glass, wires, chairs, wet floor sign) are lit by a set ambient (_Ambient).
   - Layout (metres, +z towards the store, player starts at 0, 0, -5 facing it): road z -16..-8, lot x -24..24 z -8..43, canopy x -12..12 z 0..12 (5.2 m up) over two
     pump islands at x +-5.5 (pumps at z 3.9 / 8.2), store x -14..14 z 23..37 (floor 0.15 up, open glass doors at x -1.2..1.2), propane cage x -16.7..-14.6 z 21..21.8,
     ice chest x 14.6..16.4, price sign at (19.5, -5), grass all round (soak zones, kind 6 soil), invisible walls at x / z +-61 (z -30..92), trees and poles in the fog.
   - Game side: GasStationMap.cs ([Interaction] MapGasStation, on): added to LabMaps.All like the test map (also from GameHooks.MenuPrefix); Build instantiates
     the prefab "Map" from BepInEx/plugins/Sanguine/maps/sanguine_gasstation.bundle (NativeLoad.LoadObject; LoadFromFile / LoadFromFileAsync are stripped:
     LoadFromMemoryAsync) under the game's root; the list picture is sanguine_gasstation.thumb (raw RGBA32). Night each second while it's the current map:
     fog (exp2 0.011 through the engine's own RenderSettings::set_fogDensity, else linear 12-170 m), flat ambient, pixel lights 14 (QualitySettings::set_pixelLightCount
     as an engine call: both setters are stripped managed-side). The sky is a 300 m dome in the map (RenderSettings.skybox is stripped). Pixel lights put back elsewhere;
     the game restores its own fog and ambient when it builds a map (LabMaps.BeginBuild keeps the lab's). SetSoakZones(zones, map key): zones belong to a map.
     6 CARLs: two by the pumps, one in the outer lane, one in an aisle, one behind the counter, one by the propane cage. ship.ps1 copies dist/maps (.bundle, .thumb).
     Log "Sanguine: map 'Last Stop' (gas station) added to the game's maps (N now)", "the gas station loaded in N ms", "gas station built in N ms: ...; fog ..., pixel
     lights ..."; status (soak part) "gas station map in the game's list (built Nx, night on now: fog ..., pixel lights ...)".
   - Stripped (found by stripcheck, don't use): RenderSettings.skybox (get / set), RenderSettings.set_fogDensity, QualitySettings.set_pixelLightCount,
     GameObject.GetComponentsInChildren(Type, bool), AssetBundle.LoadFromFile / LoadFromFileAsync, Object.Instantiate(Object, Transform) (Instantiate(Object, Transform,
     bool) is kept: used). ship.ps1 now refuses to install when stripcheck lists anything but LoadRawTextureData and GUI::Button.
132. Owner's test of 131: "looks great", but wanted it much smaller, much darker outside the station, yellow sodium lighting, the store vibrant with neon, and
   CARLs looked near black everywhere. Rebuilt (waiting for the owner's test):
   - Black CARLs: the map's surfaces carry baked light, but a body only got the flat night ambient (0.05) and the real-time lamps pointing straight down.
     Now light probes: MapBake.LightProbeGrid (2 m lattice over the lot at 0.35 / 1.5 / 2.6 m, 1 m in the store, none in solids; 1802) baked with the map,
     SaveLightProbes keeps them as an asset, in the bundle as "Probes". GasStationMap.ProbesOn sets them as the scene's through the engine's own
     LightmapSettings::set_lightProbes_Injected(native pointer) (managed setter stripped), reading the game's first with get_lightProbes_Injected (a GC
     handle, as LoadAsset) and putting it back on any other map (ProbesOff). probes-check.tmp beside the DLL guards the first try (left behind = the game
     closed then -> [Interaction] MapLightProbes off). Bodies' skins ('... humanoid skin') with light probes Off are made BlendProbes there. Without probes
     the flat ambient is 0.1 (with them 0.03). Bench: pale capsules at the CARL spots (MapBake.Mannequins), lit orange under the canopy, pink by the neon.
   - Layout (GasStation.cs): road z -12.5..-5, lot x -16..16 z -5..26, canopy x -7..7 z 0..9 (4.6 m) over islands at x +-3.2 (pumps z 2.9 / 6.1), store
     x -6.5..6.5 z 15..23.5 (door x +-1.05, walk z 13..15), propane cage x -9..-6.9, two vending machines and the ice chest right of the door, price sign in the
     right planter, invisible walls at x +-24, z -17..34. Inside: coolers on the back wall, two aisles, the counter on the right, coffee on the left.
   - Light: sodium (1, 0.6, 0.17) under the canopy (4 lamps, 2 shadowed, 3 fills) and one street lamp (real time; a second far one baked); the store cool
     white (3 points, 1 shadowed); neon: pink tube along the front's top and corners, cyan under the name, purple on the awning's lip, a pink strip round
     the ceiling inside, cyan / purple strips on the coolers and aisles, a pink canopy band; window signs OPEN, COLD BEER, 24 HRS, LOTTO, ATM
     (gasstation-signs.ps1 Neon()), vending fronts; baked pink / cyan / sign-coloured points colour the walk, two real-time neon points (pink, cyan) light
     CARLs before the store. No moon; a faint baked sky light. Fog exp2 0.024 colour (0.016, 0.015, 0.018), sky darker, stars dim, clouds.
   Log "the gas station's light probes set: CARLs lit by the light round them; the game's kept to put back" (or "... couldn't be set: ..."), (DebugLog)
   "a CARL's skin '...' on the gas station: light probes X, ...", "gas station built in N ms: ...; ..., light probes <how>"; status (soak part) "..., light
   probes <how>; CARLs' skins seen N (made to take probes N)".
133. Gas station, stage 2: hazards (owner: "gas tanks exploding if you shoot them"; FlowCore.Hazards.cs, HazardSound.cs; [Interaction] MapHazards, on). Waiting for the owner's test:
   - Found once per build of the map (GasStationMap.Live / Ours) by name: "Pump x,z", "Propane tank N", "Jerrycan plastic / metal", "Window glass", "Cooler glass",
     "Glass blocker N", "Cage blocker", and the templates under the inactive "Hazard parts" (Pump wreck, Pump debris: Cap / Panel / Block / Sheet / Hose, Tank shards:
     Tank shard / small / valve, Scorch, Scorch small; MapDecal.shader = soot, Geometry+6, before the blood).
   - Hits: the player's shots (NoteShot -> hazShots, a ray with the game's bullet mask) and every bullet mark (BulletMarkPrefix -> NoteHazardMark: NPCs' too; a mark within
     ~10 cm of a line hit of the last 0.6 s is the same shot). Hurt a round: pump 0.14 + J / 8000 (0.16-0.5), tank 0.3 + J / 6000, can 0.4; a pellet 0.05 / 0.12 / 0.15. Metal
     throws the game's LabEffects.FragmentSpark and pings. A hit on a pump's housing (not its plinth), a tank or a can makes a hole (3 at most; a hit by one = bigger).
   - Leaks: pumps spray fuel (32-54 ml/s a hole, 9 l in it) as rinse-water drops marked Fuel (WaterDrop.Fuel; they land as the water layer = a real puddle), cans pour;
     every landing goes into a FuelSpot (merged within ~0.45 m, radius from its ml, evaporating). Tanks hiss white jets (FxBit kind 3, 40/s, gas for 22-32 s).
   - Catching fire: a spark off a later round on what leaks (pump round 22 %, pellet 7 %; tank 30 / 10 %), Hurt >= 1, a blast (pumps / cans within 4 m, or hurt past 1), a fire
     reaching it (FireSource.All, burning parts of bodies from FlowCore.FireBlood's heats; pumps 0.9 m, tanks 0.6) = what leaks catches at once, else it cooks until hurt 1.
     Then every hole burns as a jet (FireSource.Box on a holder turned along the hole) and it blows after a fuse (pump 3-9 s, tank 2.5-5, can 5-10; 0.4-1.2 s past hurt 1.6).
     A shot tank lit with its hole sideways takes off 30 % (Rigidbody 14 kg, pushed away from the hole 1.4-2.4 s, bursts where it hits).
   - Blowing up: the game's own grenade blast FragBlast.Detonate(fx, middle, up, charge, cbrt(charge)) (pump 3x a grenade, tank 1.4, metal can 0.5; glass, damage, shrapnel,
     its explosion, LabEffects.Explosion -> our blood splashes), Grenades1065.Ignite (CARLs within 3.2 / 2 / 1.3 m set alight), black smoke (Grenades1065.Smoke), a fireball
     (FireSource.Box 1.1 s), a pool fire on the floor (FireSource.Pool, pumps 1.8-2.6 m 40 s, cans 1.2 m), spilt fuel near it lit; pump: wreck (burning 60-90 s), soot, 8 pieces
     thrown (2 may burn), clanks as they land; tank: 4-5 shards, soot. Its own blast reaches the others (NoteHazardBlast): the pump beside it on the island goes 3-5 s later,
     tanks in the cage go off one after another.
   - Spilt fuel burns where a fire or a blast reaches it, or a round hits the ground in it (12 %), as FireSource.Pool (radius x1.1, ml / 45 s, 5-50 s), and so along the trail.
   - Glass: Glass1081.FitMesh(owner of ours, mf) on "Window glass" (5 bays + the transom, a pane each) and "Cooler glass" (9 doors): the game's own glass, so any round's line
     (Glass1081.Line from its tracer) or blast cracks and breaks them. Blockers behind the window panes and round the propane cage: layer 2 if it stops the player's layer
     (Physics.GetIgnoreLayerCollision), else 9 (the game's rounds and our blood skip both); a broken pane's blocker goes (every 0.5 s, by the pane's middle). The cage has no
     collider of its own now (rounds reach the tanks). The open doors' glass isn't breakable (their frames' box collider is in front of it).
   - Sounds (HazardSound.cs, made here): ping, fuel gushing, gas hissing, whoosh, flame roar, clank; LabEffects.PlayDetail989.
   Log "the gas station's hazards ready: N pumps, N propane tanks, N fuel cans; parts to put in N; glass windows N panes, cooler doors N panes (the game's own glass); blockers ... on layer N (...)",
   "Pump x,z BLEW UP (why; burnt N s): ..."; DebugLog "X hit by a round (N J a shot): hurt N%, N holes ...", "X CAUGHT FIRE (why; hurt N%): N holes burning[, IT TAKES OFF], blows in N s",
   "spilt fuel caught fire (why): N ml over R m, burning N s"; status "gas station hazards: hit Nx (holes made N), leaking now N, burning now N, caught fire N (cooked in a fire N), blew up N (in all:
   pumps N, propane tanks N (N took off), cans N; pieces thrown N); fuel spilt N ml, puddles N (burning N, caught fire N); fires of ours N; glass broken N of N panes (window blockers opened N; ...)".
   Unknowns: how FireSource.Box looks turned along a hole and how long it lives (ours are put out by us), whether layer 2 / 9 stops the player, the blast's size (charge).
   Bench (layout only, BENCH_NOBAKE=1): pictures "aftermath" (a pump blown) and "aftermath2" (three tanks burst).134. Owner's test of 133: glass and pumps work, map "looks awesome". Now (waiting for the owner's test):
   - Gasoline: fuel drops are drawn amber (uv2.x 2.25 in the drop mesh; CarlFlowDrops: water past 2.15 = fuel), and the rinse-water layer
     where a puddle of fuel lies (the 8 nearest FuelSpots -> _CFFuelK / _CFFuel0-7, CarlFlowFire.cginc FuelAt per vertex, Input.fuel) is
     tinted: blues soaked up (through x (0.98, 0.78, 0.34)), a little amber of its own, an oily sheen of colours drifting over it. A burnt
     puddle keeps its tint 20 s more (its water dries after).
   - Thrown through the glass (owner: "should be able to break and cut him"): every pane's plane and size (PaneShapes); a part of a CARL
     coming at an unbroken pane at > 2.2 m/s within 32 cm (or across it since the last frame) breaks it (Glass1081.Break) before it reaches
     the blocker (opened at once); that part and his others close to the pane get glass cuts: gashes of ours (OpenWound Gash, Kind 4,
     Why "glass", lines across the part where it met the glass, 4-14 cm, 0.4-1.8 cm deep by speed; FlowCore.Open.Gash's AddCut along one
     it has), and blood thrown on. Through a pane broken in the last 1.5 s: 60 %, lighter. Needs BladeGashes on. Log "body N thrown through
     a window / a cooler door at X m/s (part first): the pane broken, N cuts of glass on him"; status (hazards) "glass broken N of N panes
     (by CARLs thrown through N, cuts of glass on them N; ...)".
   - CARLs too dark in corners and lying down: probe layers at the floor (0.15 m lot, 0.3 m store), and MapBake.SaveLightProbes lifts each
     baked probe to at least 0.85 of the one over it and 0.5 of the brightest within 2.2 m on its own side of the store's walls (scaled,
     direction kept, <= 3x), + flat (0.02, 0.018, 0.017). Bench log "light probes lifted: 575 of 2338 (at most 3.00x), mean light 0.022 -> 0.041".
     If lying CARLs are still dark, the cause is something else (not the probes): ask for an F9 capture.
   - Easter egg (owner's idea, one on every map): Token (Femtanyl's character), the burger-cover design the owner sent (pale blue-grey, big
     head, two tall pointed ears, eyes shut, mouth open, a drop of sweat, holding up a burger on a plate), ~37 cm, made of shapes in GasStation.cs
     Token(), standing on the cardboard boxes behind the store (5.3, 0.84, 24.08) facing out; bench picture "token". GasStationMap.LookForToken:
     within 1.8 m and looked at -> note "You found Token!" (once a build), log "Token found on the gas station"; status (map part) "Token found Nx".135. Owner: Token "looks great"; glass cuts too small ("only puts very small things on him"); the surfaces test map not needed any more. Now:
   - Glass cuts: the axe's gaping look (Kind 2), 2-3 cuts a part (the first 10-22 cm on his trunk, 7-15 limbs, 5-9 head; the others 55-85 % of
     that, beside it and slanting), 0.8-3 cm deep by speed, 6-14 drops of blood.
   - The test map is gone: SurfaceMap.cs deleted, [Interaction] TestMap dropped (left in old configs, unused); the soak zones stay (the gas
     station's grass uses them). Status (soak part) "map menu hooks N of 2; gas station ...".
136. Map "Plant 4", a slaughterhouse at night (owner's picks: grimy and flickering, medium size; CC0 art from tools/maps/fetch-slaughterhouse.ps1, signs and carcass
   cut faces drawn by slaughterhouse-signs.ps1, company "Meridian Packing Co." made up). Stage 1 = the place, lit. Waiting for the owner's test:
   - UnityProject/Assets/SanguineMaps/Editor/Slaughterhouse.cs (bench: SanguineMaps.Slaughterhouse.Run); MapToken.cs = Token (shared with the gas station). Building x -15..15,
     z 0..28 (floor 0.1): kill floor x -15..4 z 0..20 (5 m, tiles sloping to a grated gutter along z 10, a rail loop at 3.5 m with hooks and pig halves = Carcass lathe + face
     picture, scald tank, band saw by the door, steel tables, stun pen, knife board), cold room x 4..15 z 0..13 (beef quarters and pigs on two rails, strip curtain door),
     office x 4..15 z 13..20 (window onto the kill floor = "Window glass" + "Glass blocker 0", lockers with Token on them at (14.48, 1.9, 15)), back hall z 20..28;
     the yard before it (roller door x -11..-7, door x -1.6..-0.6), start (-3, 0, -7) facing +z. Hooked carcasses have a box collider (stage 2 may swing them).
   - Light: 6 fluorescent fittings on the kill floor (one flickering "Flicker 0", one dead), back hall (one lit, one flickering, one dead), cold room cold white, office bulb,
     sodium over the dock. "Flicker N" = Housing + "Tube on" + "Light"; the game side stutters them in bursts, the last one found dying (OurMaps.FlickerFrame, every frame).
   - Game side (GasStationMap.cs rewritten): OurMap (one per map: key, spots, fog, ambient, zones) and OurMaps (Register all, Tick: night / probes / Token for whichever is
     current, the game's light probes kept while any of ours is set); GasStationMap is only a facade now. [Interaction] MapSlaughterhouse (on). Gravel outside soaks (kind 4).
   Log "map 'Plant 4' (slaughterhouse) added to the game's maps", "the slaughterhouse's light probes set ...", "the slaughterhouse's flickering tubes found: N (N with their
   tubes)", "Token found on the slaughterhouse"; status (soak part) "...; slaughterhouse map in the game's list (built Nx, night on: ...; tubes flickering N (switched Nx);
   Token found Nx)". Stage 2 (next): the rail moving, band saw, scald tank, maybe a grinder, drains.
137. Owner's test of 136: scarier and a lot darker wanted, outside white from an angle, and the maps maybe as a mod of their own (Sanguine "over 4 GB": that is
   the working folder, dist\handoff bench pictures 2.1 GB + UnityProject 1.6 GB; installed Sanguine is ~195 MB: DLL 21, maps 174). Now (waiting for the owner's test):
   - White outside: the outdoor reflection probe covered only the yard; ground past it (seen grazing) mirrored the game's own daytime sky. Both maps: "Probe outside" /
     "Probe lot" 140 x 40 x 130 m.
   - Darker: kill floor 1 steady tube + 1 flickering (rest dead), back hall only the flickering one, cold room one sealed light, office bulb dimmer, no door lamp,
     dock sodium 1.2, a red emergency light by the tank's corner and a red EXIT sign (baked); probe lift 0.8 / 0.35 + 0.012, game ambient 0.02 (0.06 without probes).
   - Machines (FlowCore.Slaughter.cs; [Interaction] SlaughterMachines, on). Hooks are now "Hook N" / "Cold hook N" with "Trolley", "Tip", "Carcass" (unbaked, HookAmb);
     markers "Rail 0..3", "Saw blade", "Scald min/max", "Gutter A/B", "Drain N". The loop's hooks go round at 0.16 m/s; carcasses swing (pendulum, the player pushes them,
     rounds hit them: NoteSlaughterMark from BulletMarkPrefix). A part coming at an empty hook's tip > 1 m/s (or in the player's grab) is hung on it: a ConfigurableJoint
     to a kinematic Rigidbody on the tip (6 kN breaks it), HumanoidInjuries.Stab (the game's own wound), blood, drips; he rides the rail. Band saw: a part's collider within
     3 cm of the blade -> Chop (plane = the saw's right), then ownChopAt reset and SawNow, so WatchParts / StartPartCut give cut ends of ours; blood thrown at the pusher, bits,
     HazardSound.Saw hum (every 1.95 s within 18 m) and SawCut. Scald tank: parts under the surface float (VelocityChange 1.16 g x depth, drag), splash going in (water drops,
     steam, HazardSound.Splash), steam always, water reddens ("_Color" of its material) as bodies lie in it. Gutter / drains: negative splats (2500, liquid only) where wet.
     The hazards' glass now also runs on this map (the office window is the game's glass, its blocker opens).
   Log "the slaughterhouse's machines ready: ...", "body N HUNG ON A HOOK by his X (...): the game's stab wound (...)", "body N off the hook after N s", "body N's X INTO
   THE BAND SAW: cut by the game: ..."; status "slaughterhouse: ...; hung on hooks N (...), band saw cuts N of N touches, carcasses hit N, splashes N, parts floating in
   the scald tank N (most, water N% red), drained off the floor ~N ml". Untested in the game: all of it (joint to a moved kinematic body, Stab's args, the saw's Chop box).Next (owner's order, when they're back):
138. Owner's test of 137 + split the maps off. Waiting for the owner's test:
   - Maps are a download of their own: BepInEx\plugins\SanguineMaps (bundles + .thumb; OurMaps.FolderOf looks there first, then the old plugins\Sanguine\maps).
     ship.ps1 installs them there, takes the old copies away and packs dist\Sanguine-Maps.zip (BepInEx\plugins\SanguineMaps + README.txt from
     dist\handoff\tools\SanguineMaps-README.txt) when a map changed. README.md says so. Not installed: the map isn't added (log "... isn't installed ...").
   - White outside (still, 137's probe wasn't it): the slaughterhouse's FarClip was 300 = its sky dome's radius, so straight ahead the dome was cut off and the
     game's own sky showed; FarClip 400, dome 250.
   - CARLs dark / black (worst up by the hooks): the lightmaps are converted to gamma (MapBake.Convert) but the light probes never were, so in dim places CARLs were ~10x
     darker than the walls. SaveLightProbes now takes each probe to gamma (per colour channel by its mean over 6 ways, direction kept, <= 60x) before lifting; both maps.
     Probe layers added up where bodies hang (kill floor 3.25 / 4.55 m, cold room 3.1, back hall 3.0, yard 3.8). Bench stand-ins now use the saved probes.
   - Hooks: big S-hooks (18 mm steel) on long chains, the bowl ~1.95 m up (chain = rail height - 2.17); catch a part within 13 cm (20 cm in the player's grab), > 0.8 m/s.
     The steel table under the rail moved to x 2.7 (the carcasses hang lower).
   - Band saw: one box collider round the whole machine kept everything off the blade: now three boxes (base + table to 0.93, column behind, housing from 1.65), the blade
     open; a part within 5 cm of it is cut. Its hum only while a CARL is within 45 cm of the blade, at 0.1.
   - Scald tank burns: every part under the water gets the game's own HumanoidInjuries.Heat(part, 0.4, dt, gas false, none, none) until its BurnDepth is 0.5 (blisters,
     peeling; never char). Intensity scale is a guess (the game's code compares it with 0.5 and 0.8). DebugLog "body N's X in the scald tank: the game's heat on it (burn depth ..)";
     status "scalded N part-frames" / "(the game's heat NOT usable)".
   - Sounds of ours carried everywhere: LabEffects.PlayDetail989's sources have a flat custom rolloff (the game scales its own calls). Every sound of ours now goes through
     FlowCore.PlayHeard: full within 2 m, fading to nothing at its range (squared), a quarter as loud behind a wall (a ray from the camera meets the level, bodies and the
     player skipped), silent behind one past half its range. Status (gore sounds part) "sounds of ours faded with distance N, muffled by walls N, too far to hear N".
139. Owner's test of 138 (map good). Waiting for the owner's test:
   - Chainsaw wounds (FlowCore.Chainsaw.cs): the chainsaw books no blade craters (it cuts with the game's slices), so no gash of ours was ever made. Where a slice's
     walls of ours (FlowCore.Limbs.Part.cs, BuildPartWalls) meet his skin (their lips), with the chainsaw in hand (MeleeRigNow.P.Model == Chainsaw), up to 12 lip points
     are taken into his rest space (RestHit from outside) and laid as one gash line (axe look, Kind 2, Why "a chainsaw"), refitted as the slice grows, deeper with the
     share of it cut (1.2 cm + share x 11 cm trunk / 5 cm limbs). Log (DebugLog, 16) "body N's X cut by the chainsaw (slice N, N% through): a gash of ours along its lips ...";
     status (limbs part) "chainsaw gashes along its cuts N (fitted again N, lips not found on his skin N)".
   - Shooting head gore (log: "shots followed 0-1": the pump shotgun's pellet lines aren't there when FireShell returns): every torn head rim now has a MeshCollider of its
     own mesh on layer 1 (TransparentFX: the game's rounds hit it, our blood mask skips it), on its bone each frame, ignoring him and the player (UpdateRimCols). A round
     stopping on it asks for LabEffects.BulletMark: the BulletMark prefix now returns false for those (no decal of the game's) and ShootRimMarks does what a followed
     shot did (blood, bits, a shot hole of ours, Hurt -> broken off farther). Status (heads) "torn heads shot above his skin N (rounds into their colliders N, colliders now N, made N; ...)".
   - Gore too bright on our maps: 138's probes are gamma already (for the game's skin shader), and Unity's ShadeSH9 / ShadeSHPerPixel convert them again in a gamma
     project. Global _CFProbeGamma (1 on our maps while their probes are set, OurMaps night tick) -> ProbeFix (CarlFlowRoom.cginc: undoes one LinearToGammaSpace) on
     indirect diffuse in Torn, Flesh (Pit), Chunk, Drops, Blob, Mop, Hollow, Organ, Bubble, Smoke. Floor blood (probes off) unchanged.
   - Slaughterhouse: flicker = the outer walls overlapping at the corners (two faces in one place) and the floor's front face lying in the front wall's: front / back walls
     run between the side walls (side walls' ends brick), the floor's front only in the doorways. The floating stain: a yard stain 1.6 cm up (now 4 mm, moved off the dock).
   - Grinder (FlowCore.Grinder.cs; editor Slaughterhouse.Grinder: back hall at (-4.2, 23.6), hopper rim 1.3 m, throat 0.85 m, barrel and die plate to the front, a tray,
     a lamp): parts in the hopper (Grinder min/max) are pulled down and in; every 0.3 s the part nearest the throat (within 16 cm) is bitten: an end of him (a piece, or a
     part with nothing more jointed to it, < 34 cm) is taken in whole (PutPieceAway into the machine), else cut across at the throat by the game's blade (Chop, ownChopAt
     reset: our cut ends) and the pieces below taken in. Blood up out of the hopper, crunches, bits; mince and blood out of the nozzle while it runs, the motor's drone
     (the saw's hum at half pitch). Log (DebugLog, 30) "body N's X INTO THE GRINDER (...): taken in whole / cut across at the throat (...), N piece(s) below it taken in";
     status (slaughterhouse) "grinder bites N (cut across N, pieces taken in N, ...; bodies pulled in N frames, mince out N)". Untested: whether the game cuts a trunk
     across horizontally there, how bodies sit in the hopper.
140. Owner's test of 139: organs / brains black on our maps, the black outlines back, a CARL lying down brighter than he should be, a freeze the first time head gore
   (or any wound) shows, the grinder erased limbs whole with little mince and couldn't take his torso and had no sound of its own, blood on hanging carcasses floated
   when they moved, his skin flickering black / off-tone in places. Now (waiting for the owner's test):
   - Light on our maps: the game's skin shader (CarlGore/SkinDeform, disassembled: ShadeSHPerPixel then log x0.416667 exp x1.055 -0.055 = LinearToGammaSpace) and Unity's
     ShadeSH9 in ours both take the probes to gamma themselves (this is a gamma project). 138's conversion of the baked probes to gamma lit CARLs twice over (bright lying
     in the dark), and 139's ProbeFix (_CFProbeGamma 1) then made our gore darker than his skin = the dark outline round wounds and black organs. MapBake.SaveLightProbes
     keeps them LINEAR again (138's extra probe layers and the lift stay); _CFProbeGamma is always 0 (ProbeFix stays in the shaders, a no-op). Don't convert probes again.
     Both maps rebaked (slaughterhouse mean probe light 0.006 -> 0.018 linear after the lift, gas station 0.022 -> 0.041 as in 134).
   - Flicker (a guess): the game's other renderers on him (cut mesh, its copy, inside, torn skin, clothes, bone ends, cut linings) that take no probes drew in the night's
     flat ambient (near black) beside his probe-lit skin. OurMaps.RenderersFrame: on our maps every renderer not under the map and not ours with probes Off gets BlendProbes
     (skinned ones every 0.25 s, the rest every 2 s). DebugLog (16) "'parent/name' (shader) took no light probes on the slaughterhouse: made to"; status (soak part) "other
     renderers of the game's made to take probes N". F9's info.txt lists every renderer within 3.5 m that isn't the map's: shader, queue, drawn, light / reflection probes, layer.
   - Freeze: the log had game frames of 1.8-2.4 s at the first gore while Sanguine's tick was < 0.1 s: shaders made by the driver on first use. FlowCore.Warm.cs ([Quality]
     WarmShaders, on): 1.2 s after a level starts (and when the view moved > 8 m, at most every 20 s) every loaded material of Hidden/CarlFlow/* (not Sim / Vis / SunProbe /
     Heat), CarlGore/* and ImpactLab/* (one per shader + keywords; a material of our own for such shaders nothing uses yet) is drawn once on a one-triangle mesh of no size
     1.3 m in front of the eye (probes, shadows on), so they are made then. Log "the gore's shaders made ready (the level started / moved N m): N materials (ours, the game's,
     made for shaders nothing uses yet *) ...: names; that frame took N ms"; status (lag part) "gore shaders made ready Nx". Untested: whether the game's materials made per
     body use other keywords than the loaded ones (then a freeze is still there, shorter).
   - Grinder (FlowCore.Grinder.cs rewritten; editor: "Grinder" now Col.None + its own boxes, the throat open 16 cm down to a floor box, "Grinder hopper" its own mesh
     collider): parts are pulled down and in, the one nearest the throat pulled at its end (end first); a bite (0.45 s, trunk 0.6) once its end is >= 4.5 cm into the
     throat (or stuck 1.2 s at the mouth): Chop with one = that rigidbody and its own pieces too (own: true; was z.Body without own = "+0 shoved about"), across its axis
     (end -> its centre of mass) 1.2 cm under the mouth (4-10 cm, trunk 13), and only what lies on the end's side of the cut goes in; a stub left goes in whole; no cut ends
     of ours (the face is in the black). Swallowed kg x7 = lumps of mince to come (<= 160): strings out of the die (Tails on the nozzle, 5-16 cm, breaking off into lumps
     after 1-2.7 s), 1-3 lumps every ~0.13 s (9-23 mm, Quiet: no gore squish), blood; the oldest of 90 mince lumps go first. Sounds HazardSound.Grind (motor and auger, loop)
     and GrindBite (motor labouring, wet churn, bones cracking, gurgle). DebugLog (40) "body N's X INTO THE GRINDER (size, N cm into the throat): cut across N cm from its end
     (...), N piece(s) below it taken in; X kg of him to come out as mince"; status "grinder bites N (cut across N, pieces taken in N (X kg), of them in whole N, ...; mince out
     N lumps and N strings, still to come N)". Untested: whether a ragdoll sinks into the throat as hoped, the game cutting his trunk 5-13 cm at a time.
   - Carcasses: their box colliders are never a surface for the fluid (IsLoose); a followed drop hitting one leaves a Blot stain on it (PutStuckStain, the plate stains'
     list, now 96) that goes with it, and drips off its bottom for 14-34 s. Status (slaughterhouse) "carcasses hit N (blood stuck on them N, drips off them N, scans that
     looked through one N)".
141. Owner's test of 140: outlines gone, freezing "fixed, kind of"; still black organs / pieces / head gore on the floor of our maps, the lying CARL brighter than a standing one, flicker
   when a dead CARL is moved, a popped-off head (capture 20261221-183825: his brain in a shell of grey spikes), and the grinder showing the game's cuts and shapes. Now (waiting for the owner's test):
   - Black gore on our maps: organs (CarlFlowOrgan) and chunks (CarlFlowChunk) were `noforwardadd` and torn meat took 0.3 of a lamp in the add pass; our maps are lit by
     point / spot lights (their probes hold only the bounce), so that gore got almost nothing while his skin got the lamps. Global `_CFLampK` (CarlFlowRoom.cginc; 1 while one
     of our maps' night is on, 0 elsewhere): organ / chunk add pass = albedo x lamp x (0.8 n.l + 0.15 wrap) + glint, x _CFLampK (fullforwardshadows); Torn's add pass on flesh
     x (1 - 0.75 (1 - 0.85 _CFLampK)). The lab's look is unchanged (0).
   - Popped-off head: the head's cut end was made while head and trunk still hung together (the game lets go a moment later), so OrientCover counted all of him (74 kg)
     as its piece, turned the head's end round, and his head's own skin was stripped under it. When stump and off piece share a joint root, only the end's own bone's
     body counts now.
   - Lying vs standing: the standing one in the capture was unhurt (Unity Standard), the lying one bled out: CARL Blood Colors' pallor lerps his `_Color` 42 % towards
     light grey (BloodPallor.cs), so he is paler and brighter. That is Blood Colors' (not changed).
   - Flicker: the game's wound decals on his skin ('Irregular wound', 'Wound marks (on the skin)', ImpactLab/BloodMark MeshRenderers) are made with probes off and drew
     near black till RenderersFrame's next look (2 s for MeshRenderers). Now skinned every 0.1 s, others every 0.2 s, read as raw pointers, known ones skipped (rendOk,
     cleared every 5 s). A guess.
   - Grinder: its cuts get cut ends of ours again (ownChopAt reset, sawCutBody / sawCutAt as the band saw: WatchParts' clean cut ends, covers strip the game's faces,
     collars and insides). Status (slaughterhouse) "cuts given ends of ours N".
142. Owner's test of 141: gore under lamps fine (outside), but black inside where it's dark; a CARL lying flat black; grinding still showed the game's gore. Now (waiting for the owner's test):
   - Dark: the slaughterhouse's baked probes away from its two tubes held ~0.002 of bounce + the 0.012 flat lift (linear; scratchpad probes.py reads Probes.asset:
     floor layer median 0.0148). Lift now 0.035 (SaveLightProbes' flat colour; map rebaked). AirLight (CarlFlowRoom.cginc: organs, chunks, torn meat, flesh, drops, pools)
     never under 0.5 while _CFLampK is on (our maps): dark red meat at ~0.4 read as black. The lab is unchanged (_CFLampK 0).
   - Grinder: the log had "cut through by a blade: the game's own ends (a Foot)" (the grinder starts at the feet) and "(through his head ...)". CleanCut takes feet now
     (TornLimb bones 4: a row of foot bones, low lip, as a hand); a bite on his head goes through BreakHead (GrindHead in FlowCore.Grinder.cs: Blown at the throat first,
     then Burst = broken off farther, then down to his jaw; waits while a head job runs). Log "... INTO THE GRINDER ...: his head broken open where it is in the throat /
     what stood of his head broken off farther / ... down to his jaw"; status (slaughterhouse) "bites on his head broken our way N". Foot ends not benched.
143. Owner's test of 142: organs fine; grinding showed no game gore but a "clean cut ... hollow"; CARLs lying flat (mostly outside) flicker / go black; a head's top coming
   off and staying, a "fleshy bulb above the head gore"; heads never split open any more, only explode. Now (waiting for the owner's test):
   - Hollow grinder cuts: after the grinder's first bite the game never built that body's cut mesh again (161 points, every part 0 triangles, "to be made again
     False"), so every later end logged "keeps the game's own end: no face of that cut in its mesh; 0 cut faces within 25 cm" and nothing drew there. Limb tears and
     head tears with no face 0.25 s after the cut now set `cb.SkinStale = true` once (NudgeCutMesh); and 0.6 s before a limb tear gives up, with no cut face of the game's
     within reach at all, its end is made from his whole skin cut across at our own plane (FindLimbEnds(synth): Section = first skin met going out 32 ways, a fan of
     triangles = the face; no end on what came off). Status (limbs) "made from his skin where the game drew no face N, the game asked to build its cut mesh anew as no face
     showed N"; log "the end on what came off: none (the game drew no face of this cut: ours made from his skin ...)". Not benched.
   - Head top staying: the same body's burst ("head stays cut flat: no face of that cut in the game's mesh", "the blown-off part still there"): the nudge above.
   - Black lying CARLs (capture 20261222-000017: probes there read 0.045, fine): guess = Unity reads a skinned renderer's probe light at its box's middle, kept in its
     root bone's space as set up standing; turned flat that middle may lie under the floor / outside the probes (black, changing as he moves). OurMaps.ScanRenderers:
     every skinned renderer of the game's on our maps gets updateWhenOffscreen (box from his bones each frame). DebugLog (12) "'X' on the slaughterhouse: its box's middle
     (where its light is read) was at ..., N cm from its root bone; worked out from its bones now: ..."; status (map part) "skinned meshes boxed by their bones N"; F9's
     renderer list adds "box middle ..., root bone ..., boxed by its bones".
   - Splitting: with holes of ours no head is crushed in first, and split in two needed crushes, so shots only burst it. HeadShot: a shot that breaks it splits it in two
     35 % (pellets 25 %; not blasts) by itself; the flower for bullet bursts 45 % (was 30). Status (heads) "shots that split it in two N".
   - Bulb (a guess): 'Head past the cut/Cut lining' was drawn in capture 000259; the game's cut linings under every put-away piece are hidden too.
144. Owner's test of 143: CARLs still black outside in places (moved = normal, a slight touch = black again), dark in places inside; head gore much too dark anywhere on the
   slaughterhouse; a head or limb pulled off (a rope) had the game's own ends. Then the maps (owner). Now (waiting for the owner's test):
   - Black / dark: Unity doesn't use the light probes at all below their hull: it gives the scene's ambient probe (checked in the editor, TempProbe.Run2), and on our maps
     that is the night's flat 0.02 = 0.0015 linear (capture 20261222-002209: 3/255 against the floor's 40). The lowest layer was 0.15 m, a lying CARL's box middle 0.08-0.17 m:
     black under it, lit when lifted. A head's torn rim on the floor (middle ~0.1-0.2 m) the same, and just above 0.15 it was mixed with the yard's darker floor layer (the hull
     is convex: the yard's 0.15 m layer runs under the building). MapBake.LightProbeGrid puts a layer 0.6 m under the lowest probe of every column (in the ground, not
     CheckSphere'd); SaveLightProbes gives each the light of the probe above it. Past the grids' sides it was the same (behind the slaughterhouse z > 27.5, behind the
     store z > 32): coarse probes (2 m) out to the walls / edges on both maps. Both maps rebaked (slaughterhouse 7418 probes, gas station 3480). Don't let anything a body
     can lie on stand outside the probes' hull.
     143's box from his bones stays (harmless) but wasn't the cause. Check: TempProbe.Run (Unity's own interpolation at given places, with a renderer's cached
     tetrahedron too, and a lattice of where it goes black).
   - Rope: the game's other tears end in SeverBody.Finish -> Separate outside HumanoidSever.Step (dis --who: HumanoidInjuries.RopeEndStep, LimbArrest, DecelCatchStep,
     Overstretched, TensileStep, TrunkTear), so they were never asked (status: "taken over 0, held 0, left 0" all session). Prefix / postfix on those six count PullDepth /
     RopeDepth (GameHooks; reset each frame in NewFrame), TakeGameTear takes them as it takes HumanoidSever.Step's; a rope pulling counts as pulled however shot (AskTear).
     CARL Strength's own pulls (it calls DrawApart / Separate itself) are left to it as before. Status (limbs) "tears of the game's own: taken over N (necks N; pulled off
     by a rope N, other pulls N), ... (hooks N of 2, pulls N of 6)"; the cut's log line ends "..., by a rope)" / "..., pulled off)".
145. Map "Night Shift", a steel works at night (the factory floor from my list; owner: "start while i test"). Stage 1 = the place, lit; the machines come in
   stage 2. Waiting for the owner's test:
   - UnityProject/Assets/SanguineMaps/Editor/Factory.cs (bench: SanguineMaps.Factory.Run, BENCH_NOBAKE=1 = layout only). No downloads of its own: MapKit("Factory",
     "Slaughterhouse", "GasStation") takes textures and models from the other maps' Source (alsoFrom; In(sub) looks in its own first). Its signs, control screens,
     floor stencils and the molten metal are drawn by tools/maps/factory-signs.ps1 (company "Draymoor Steel Works", made up; molten = warped noise with crust
     plates and glowing cracks, one copy across the 3 x 3 m pit); tools/maps/fetch-factory.ps1 runs both fetch scripts and the signs, writes Factory/CREDITS.txt.
   - Layout (metres, +z into the hall): yard z -14..0, start (-9.5, 0.05, -6) facing the open roller door (x -12..-7); hall x -15.75..5.75, z 0.25..29.75 (floor 0.1,
     9 m high, trusses at z 4 / 12 / 20 / 28, a crane): a conveyor line into a hydraulic press, crusher rollers CR-1 (hopper x -14..-11 z 14..17, feed platform 2.2 m),
     a shredder pit SH-1 (x -5..-2, z 20.5..23.5), a big exhaust fan in the north wall, furnace F-1 on a platform (deck 1.1, x -15.4..-11.2 z 24.6..29.75) over a
     casting pit of molten metal (x -14.5..-11.5, z 20.5..23.5), catwalks at 4.5 m round the hall and one across it (z 19.5..20.85, its edge 0.35 m over both pits).
     East wing (x 6..16): the control room at 4.5 m looking onto the hall through 5 panes, the shop, lockers, the electrical room (Token on the switchgear).
     Stairs are real steps (0.18 m; the game's player is a CharacterController with stepOffset 0.35, slopeLimit 45: LabPlayer.Create / Stand / CapsuleStep968), each
     step a block with its own mesh collider.
   - Light: metal-halide high bays (7.25 m), two flickering ("Flicker 0" over the crossing, "Flicker 1" in the locker room: OurMaps.FlickerFrame as on the
     slaughterhouse), the furnace's, pit's and ladle's glow baked, fluorescent fittings in the wing, a flood over the roller door, the moon. Cladding and roof are
     only 0.3 metallic: with their texture's metal map they mirrored the dark room and went black. Light probes 9889 (144's layer under the floor and edge boxes);
     TempProbe.Run (BENCH_PROBEY = heights to check): 0 black of 46592 points at 0.03-1.2 m and at 4.53-5.4 m (catwalks, control room). Bundle 110 MB.
   - Game side: OurMaps.Factory (key sanguine_factory, [Interaction] MapFactory, on); 8 CARLs (two by the conveyor, by the press, the furnace platform, the shop,
     the control room, the crossing catwalk, the yard); fog exp2 0.024, ambient 0.02 (0.06 without probes); gravel round it soaks (kind 4). The hazards' glass runs
     here too (the control room's windows): a broken pane now opens the nearest "Glass blocker" within 0.9 m of its middle (was: every blocker with the same x =
     all five at once here, and panes over 2.45 m never: that rule is the gas station's transom only now).
   - For stage 2, named in the map: "Conveyor belt" / "Conveyor start" / "Conveyor end", "Press platen" / "Press bed", "Crusher roller A/B" / "Crusher nip/min/max",
     "Shredder shaft A/B" / "Shredder min/max/nip", "Fan blades" (trigger) / "Fan hub", "Furnace mouth", "Molten pit" (box collider) / "Molten min/max", "Crane hook".
   Log "map 'Night Shift' (factory) added to the game's maps (N now)", "the factory loaded in N ms", "factory built in N ms: 5 patches of ground that soak blood, 8
   CARLs; night on ...", "the factory's light probes set ...", "the factory's flickering tubes found: 2 (2 with their tubes)", "the factory's hazards ready: ...; glass
   windows 5 panes ...", "Token found on the factory"; status (soak part) "...; factory map in the game's list (built Nx, ...; Token found Nx)".
146. "Night Shift", stage 2: its machines (FlowCore.Factory.cs; [Interaction] FactoryMachines, on; the fan is the owner's idea: "it could suck them in
   and cut them up"). Waiting for the owner's test:
   - Started and stopped at yellow boxes (editor Station(): "Switch X on" / "Switch X off" = box colliders, each with a "Cap" that glows a little, "Lamp X"; X = Line,
     Crusher, Shredder, Fan). The game's own MachineButton is added to the switches (Local = true; Presses counted), so the game's grab presses them; if that component
     can't be made, GrabPrefix's own ray does (PressFactorySwitch).
   - The line: conveyor 0.42 m/s (a slick belt; what lies on it is pushed to that speed, on to the middle of the press's bed; its texture runs; blood on it = a Blot stain
     going along, dripping off its end) into the game's OWN press (HydraulicPress.Build at "Press spot" / "Press panel", in the map's paint), repeating while the line runs
     (RepeatStart1013 / Repeat1013): all of 110-118 works there.
   - Crusher (Mill, Rollers) and shredder: a part over the nip is gripped (no collisions with the rollers, by its COLLIDER: a cut makes a new one) and drawn down at
     0.34 / 0.28 m/s; the first bite crushes / tears it (NoteMachineCrush + NoteCrushOpen, 0.3 + 0.2 a bite: the press's gore; his head caves in, then is crushed flat);
     then it is cut at the nip by the game's blade with cut ends of ours, or taken in whole once its middle is through and nothing that isn't through hangs on it
     (StillOnIt; held up to 1.6 s, then cut off at the nip). On the shafts' outer side he is carried over their top (Carried). Mince drops into the bin / is thrown up out of
     the pit; strips of him go round on the cutters. The shredder breaks heads through GrindHead.
   - Fan: up to speed in ~3 s, sucks bodies in from 8 m, cuts what comes within 7 cm of its blades' plane 5 cm in (the game's blade); pieces past it shredded or flung back
     out; hit 5x / not cut 3x = shredded; blood flung off its blades. No light behind the blades: their shadows would strobe at 13 Hz.
   - Molten pit / furnace pot: the game's Heat + Ignite; he floats ~5 s, sinks, is gone; both are heat for blood (FactoryHeats). None of the machines is a surface for the
     fluid (IsFactoryLoose / FactoryDeposit).
   - PHYSICS: the game steps 90 times a second. A force given every FRAME adds up between steps (1.6x too strong at 144 fps): give pushes as VelocityChange x dt (Drive).
     The grinder's pushes changed to that too, at the strength the owner tested at 144 fps.
   - Bench TempMachines.Run (BENCH_ONLY=crusher,shredder,fan,belt,molten): the baked map, a ragdoll with the game's sizes / masses / joints (RagdollBody.Create85, 74.6 kg),
     144 frames against 90 steps, the machine code copied: change both together. Crusher 5-8 s a body, shredder 4-5, fan 7-11, belt to the bed 24 s, molten 6-8. The game's
     own cut, buttons, press and the sounds aren't in it.
   Log "the steel works' machines ready: stations 4 (the game's own buttons on them (8)), line: belt ..., press the game's own built at ...; crusher ...; shredder ...; fan ...;
   molten pit ...; furnace pot found", (DebugLog) "the steel works' crusher switched ON (its green button)", "body N's X INTO THE CRUSHER'S ROLLERS / THE SHREDDER (.. cm,
   .. cm past the nip): ...", "... INTO THE FAN'S BLADES (...)"; status "steel works: ...; line on (...); crusher on, bites N (crushed N, cut N, taken in N (kg) ...);
   shredder ...; fan on at N% (sucked in ..., blade hits ...); molten metal: ...".
147. Map "Hard Hat Area", a building site: the first map by DAY (owner: "every one of them has been night"). Stage 1 = the place, lit; hazards come in stage 2.
   Waiting for the owner's test:
   - UnityProject/Assets/SanguineMaps/Editor/Construction.cs (bench: SanguineMaps.Construction.Run, BENCH_NOBAKE=1 = layout only). No downloads: MapKit("Construction",
     "Slaughterhouse", "GasStation") shares the others' CC0 art; MapTex.cs makes the rest in code into Construction/Source/Textures (dirt out of Ground037, plywood, boards,
     leaves, orange barrier mesh, green netting, the painted day sky; made again when its Version or the sun changes; made.txt = the stamp); signs and the neighbours' fronts by
     tools/maps/construction-signs.ps1 (company "Tunstall Meade", made up; takes its drawing functions out of factory-signs.ps1), all of it by tools/maps/fetch-construction.ps1.
     Factory.cs's shape helpers are `internal static` now and used through `using static`; Factory.K must be set to the map's kit first.
   - Shaders: MapSkyDay (the painted sky on the dome + the sun's disc, hidden where the picture's alpha says cloud), SkyPaint (Editor only: cumulus ray-marched once into a
     4096 x 1024 picture), MapGround (dirt / gravel / grass by vertex colour r / b, wet and puddles by g, uv = metres; MapBake.Convert takes it as MapLit).
   - Layout (metres, +z into the site): plot x -23.4..23.4, z -12.4..35.4 inside a 2.4 m hoarding, start (0, 0.08, -9) facing +z at the shut gate. The ground is one height
     function (Hgt: bumps, ruts, puddle dips, heaps, the pit, its ramp) as 16 meshes with colliders of their own. Frame x -4.4..16.4, z 5.6..26.4: slabs at 0.15 / 3.45 / 6.75
     (top: west half poured, plywood on props to z 16, bare joists north-east), stair x -3.6..-1.2 z 22.1..25.9, open lift shaft x 1.4..3.6 z 23..25.6 down to -1.5 with bare
     starter bars; scaffolds south and west with a steel stair; foundation pit x -22..-7.6 z 10..27, 2 m deep, ramp at its south-east; crane at (-14, 31.2), its load over
     (-6.4, 6.2, 0.2); site office x 14..20 z -10.6..-8.1 (the game's glass in 2 windows, 4 panes); Token on the lid in the open toilet (22.18, 0.62, 4.55).
   - Light: one real-time shadowed sun (Mixed, high in the south-west behind the player's left shoulder), its bounce and the sky baked (ambientMode Skybox for the bake only).
     Lightmaps and probes are drawn through the same curve (Construction.LightCurve 0.54, LightScale 0.80: gamma light g as scale x g ^ curve; the parameters of
     MapBake.Convert / SaveLightProbes), so a CARL in the shade matches the walls round him. MEASURED (TempSite): importing an .exr into this gamma project already takes
     it to gamma, so the old Convert (curve 0, the three night maps, left alone as their looks were tuned that way) does it three times over: their walls are brighter and flatter
     than the light their probes give CARLs. If CARLs look too dark beside the walls on a night map, that is why: give it a curve and rebake.
     TempSite.Run (bench site_walk, git-excluded): 10 places free and on a floor, 9 routes walked by a player-sized CharacterController (it found a scaffold ledger at 1.71 m
     that shut the player out of the building, and the gangway too low to stand under: both fixed), 68439 lying places, none outside the probes' light.
   - Installed 2026-12-22 04:41 (bundle 97.5 MB).
   - Game side: OurMaps.Site (key sanguine_construction, [Interaction] MapConstruction, on), OurMap.Day (only the log's wording: "daylight on"; what the night sets is then its
     haze and sky light), OurMap.Deep (soak zones for bumpy ground; 8 zones = the most there can be, and none may overlap: the shader adds the kinds up), OurMaps.Now (the current
     map of ours; the hazards' glass uses it).
   - For stage 2, named in the map: "Rebar cage N" / "Rebar wall" / "Rebar shaft" / "Rebar column N", "Shaft min/max", "Wet concrete" + "Wet min/max", "Crane load" / "Crane hook" /
     "Crane rope", "Table saw blade" (stands along its own z), "Mixer drum" (turns about its own up) / "Mixer mouth".
   Log "map 'Hard Hat Area' (building site) added to the game's maps (N now)", "building site built in N ms: 8 patches of ground that soak blood, 9 CARLs; daylight on ...", "the building
   site's light probes set ...", "Token found on the building site"; status (soak part) "...; building site map in the game's list (built Nx, daylight on: ...; Token found Nx)".
   Owner's log of 146 (2026-12-22 04:07): the shredder (59 bites), crusher (16) and fan ran on real bodies, buttons and cuts included; the line and the molten metal weren't tried.
   (Since 155 the game's 0.10.152j is the main version, with 0.10.148b kept as a fallback: both have to go on working.)
148. "Hard Hat Area", stage 2: its hazards (FlowCore.Site.cs = setup, boxes, shots, thrown gobs, blood on what moves; .Bars, .Crane, .Saw (saw + mixer), .Wet; [Interaction] SiteHazards, on).
   Waiting for the owner's test:
   - Steel bars: "Bars N" groups in the map, per bar a marker "Bar" (position = tip, up = its way, localScale = radius, length, radius) and an inactive twin "Bar over" (queue 2504). The game's own
     `ImpactLab.Impaler.Build` (what its spikes are) is put on a group's bars while a CARL is near (6 bars a frame, the group's mesh collider off meanwhile), lying just inside the bar seen. Embeds
     polled each frame: Wounded / PastSkin -> blood, sound, drips down the bar; ExitMade -> blood and bits out of the other side, shreds. The twin is switched on (reddened by a property block,
     `_SunK` = the sun reaching it): our holes draw after the level, so the bar in one would be painted over. His wounds: SteelWounds at the top of OpenShot (wounds within 4.5 cm of a bar he is on =
     as a bullet's, Exit by his skin's way against the bar's; the others made small), SteelHoles after it (Why "a steel bar", held to SteelMost: the game books its shaft anew as he slides).
   - Lift shaft: 13 bars and water at its bottom (blood landing there reddens the water), a work lamp let down it (it was black), "Shaft board 0..2" snap in two where somebody is thrown at them
     (> 1.8 m/s) or they are shot (whole they jammed across the doorway: wider than it).
   - Crane: box "Crane": red = let go, green = the next load comes down; a shot through a sling or the rope also lets go. Falls as one, pushes who is under it down, then NoteMachineCrush / NoteCrushOpen at 0.95
     for 1.15 s (the machine-crushing gore: trunk bursts, head crushed flat), 58 blocks + pallet made ready beforehand (one every other frame) take the stack's place; two sets take turns.
   - Table saw (box "Saw"): what lies across the 10 cm of blade standing out (inside its collider on both sides): limbs 0.14 s, neck 0.35 s, trunk a gash of ours at once (SiteGash) and through after 1.6 s.
   - Mixer (box "Mixer"): a limb's end or his head at its mouth is drawn in, held by a joint to a kinematic body turning with the drum, wrenched off after 2-4 s (LimbJob on the part above, his head by
     SpineJob), tumbles, comes out as red slop and bits.
   - Wet concrete: his parts pass its collider (the player walks on it), drag + slow sinking (his weight off while deep: gravity given back per frame let him sink by the frame rate), drowned after 9 s with
     his head under, set after 55 s (joints to the world, break at 4200 N), the surface dents and closes (15 x 15 points), lumps stick to what comes out.
   - Checked in Unity with a ragdoll: TempSiteMachines.Run (BENCH_ONLY=crane,wet,mixer,saw,boards). NOT in it: the game's impaler, its blade, all gore, sounds (made here, not heard: HazardSound 16-23).
   Log "the building site's hazards ready: boxes 3 (...), steel bars 270 in 34 groups; lift shaft ...; crane load ...; table saw found; concrete mixer found; wet concrete ...; parts to put in N", (DebugLog)
   "body N's X RUN THROUGH ON A STEEL BAR at ...", "the steel bar came out of body N's X on its other side", "the crane's load LET GO (why)", "the crane's load came down at N m/s (why): CRUSHED UNDER IT body N ...",
   "body N's X ONTO THE TABLE SAW / THROUGH THE TABLE SAW", "body N's X CAUGHT IN THE CONCRETE MIXER / WRENCHED OFF by ...", "body N INTO THE WET CONCRETE", "DROWNED in the wet concrete", "the concrete has SET round body N";
   status "building site: ...; steel bars: ready to run through N ..., run through N, came out the other side N ...; lift shaft: ...; crane load ...; table saw ...; concrete mixer ...; wet concrete ...".
   Owner of 146: they did use the molten metal though the log didn't count it; Night Shift has "a couple bugs" they will name after this: ask.
149. Owner's test of 148 (the bars, blocks, saw, concrete; and the "couple bugs" of Night Shift). Waiting for the owner's test:
   - Head gore that sometimes didn't show (rifles, shotgun), the game's gore on that body from then on: `RagdollBody.Id` starts again at 10 when a map is loaded anew, and all we keep per body (HeadState.Done, Insides ..)
     was still there under those numbers: a new CARL counted as one whose head was already broken. FlowCore.Numbers.cs: a number seen again on another body (pointer + GetCachedPtr) = everything kept under it forgotten
     (ForgetBody / ForgetBodies: a NEW per-body dictionary goes in there); a map built (hooks on LabMaps.BeginBuild / FinishBuild) = ClearAll (the old map's patches had stayed too). Status "bodies with a number used before N ...;
     maps built N (all cleared Nx, hooks N of 2)".
   - Night Shift gore far too bright: Unity defines UNITY_LIGHT_FUNCTION_APPLY_INDIRECT ALWAYS, so the base part of our lighting functions runs in every lamp's add pass as well, and 142's minimum (AirLight >= 0.5 on our maps) was
     added once per lamp, also for lamps that don't reach the piece (spot lamps are culled roughly; Night Shift has 5-6 big ones). AirLight in CarlFlowRoom.cginc has a part of its own under UNITY_PASS_FORWARDADD: only what that
     lamp gives there. Bench TempBright.Run (BENCH_MAP=Factory, BENCH_LEAK=1): chunks 0.228 -> 0.053, torn meat 0.302 -> 0.101, lamps out of reach add nothing. Don't put a minimum into anything an add pass can run.
   - Bars: the game's spikes hold 8 MPa on a blunt tip: EasierIn (FlowCore.Site.Bars.cs): SkinPressure x0.22, PressForce / SkinEnergy x0.4, CavityStress x0.6, TearStress x2.2 (he tears free less).
   - Crane: its top, jib and hook are solid (they had no collider), a "Crane blocker" (layer 2) fills the mast's lattice. The load: his parts under it are pressed flat with the game's own press (HumanoidTissue.Compress(body, zone, key < 34,
     its two ends in the world, the way it is pressed from, width, depth, bruise, none, null collider, way)), HumanoidInjuries.MachineCrush does its harm (bones, bleeding), and the parts' own colliders are made flat (ThinUnder), so the blocks
     lie right down on him. Blood on the blocks: in their own surface (MapLit _SplatN / _SplatAt / _Splat0-7, xyz + radius in the block's space; FlowCore.Site.Blood.cs SplatOn, a property block a block): decals never showed there.
     Our own drops (StepFlights) land on them, the bars and the drum too (SiteDeposit).
   - Table saw: his head across it breaks our way (GrindHead), not cut flat by the game with its gore. Neck, limbs, trunk as before. The slaughterhouse's band saw the same (status "heads broken open on it N"). Mixer: heads get 9 tries, not 3 (the vertebrae are made on a thread the first time).
   - Wet concrete: two seconds after he is in, his chest and head are drawn down till they are well under (PullUnder; he folds over away from the edge); drowning counts from its level, not from the dent he makes himself (his
     head was never "under" that).
   - Molten metal: a part waits just under the surface till all that hangs on it is in as well (OutsideMelt), what is outside is drawn in after it; after 5 s it is burnt through at the joint (CutBetween: the game's blade, cut ends of ours). Parts put
     away while the rest was outside drew his skin out to where they had gone.
   - Fan: he is drawn to the blades' ring (0.55 m out), not the hub's middle; what lies within 32 cm of the blades for half a second is hit all the same; pieces wedged beside the blades or gone through them are shredded; a part is cut off
     what it hangs on before it goes; what circles the blades for 6 s without meeting them is shredded too. Bench: all of him gone in 4-8 s in all 8 cases.
   - The player's model glitching on Night Shift: cause NOT found. 143's boxes from the bones are no longer put on the player's own renderers, and with DebugLog his body is watched (FlowCore.OwnBody.cs).
   Log (DebugLog): "N CARL(s) with numbers used before (..): what was kept of the earlier ones forgotten", "the steel bars go in easier: ...", "the crane's blocks can take blood: 58 of 58", "under the crane's load: N parts of him, pressed flat N ...,
   colliders made flat N", "body N's head INTO THE TABLE SAW ...", "body N's X in the molten metal, his Y still outside it for 5 s: burnt through ...", "the player's own body is out of shape for N s: <part, how far out of its joint, what it is in>"; status "the
   player's own body out of shape N looks", "blocks made N (N can take blood, patches laid on them N)", (wet) "drawn under N frames", (fan) "caught lying against its hub N, wedged in it or gone through it N", (molten) "held back while more of
   him was outside N, burnt through between N". Benches: TempSiteMachines.Run (BENCH_ONLY=mast,blood,wet,crane), TempMachines.Run (fan, molten).
   Next (owner): "fall damage from the base game has the same gore. We should add our own pretty soon" = our own fall damage gore. Falls now: FellNow / QuietWounds / QuietHead only make the game's cuts small when he was hurt before; an unhurt body keeps
   the game's ("left to it"), heads "wounded by no bullet (up to 980 cc): not counted".
   Installed 2026-12-22 16:14. (A change in CarlFlowRoom.cginc makes nearly every shader compile anew: the bundle took 55 min, not 10-15.)
150. Our own fall damage gore (owner: "fall damage from the base game has the same gore. We should add our own"), and two things the owner's log of 149 named. Waiting for the owner's test:
   - FlowCore.Landing.cs ([Interaction] FallGore 1, 0 = the game's own wounds, up to 3; menu "Hard landings break him"). `BloodContact.Record(c, enter)`'s own Collision: |relativeVelocity . contact normal| (the game's ImpactSpeed counts sliding
     and keeps old values), and no more than his chest was moving that way in the last 0.25 s x 1.15 + 0.5 (what hits HIM, or a limb flailing, is no fall). s = (v - 9) / 12.5: flat from 4.5 m ~0.1, 10 m 0.43, 15 m 0.66, 25 m 1.03 (bench TempFall.Run,
     change both together). Each part by itself, once per 0.6 s a landing: head = dent < 0.30, mostly caved in < 0.60, split in two / smashed open < 0.90, splattered flat (BreakHead flat) from 0.90 on more and more; teeth, jaw; chest / belly =
     BodyStruck with BodyBlow.Fall, burst at the side by PressBursts (why "the fall", organs squeezed out from 0.85); arms and legs (hands, feet: the part they hang on) = flattened, torn open from 0.4 (at most 3 a landing), torn off from 0.85 (at most 2,
     half of them hanging). Dents go two a frame (fallBlows). The splatter (item 19) is as it was.
   - The game's cuts for falls are made small on anybody now, not only on hurt ones (FellNow, OpenShot; FallsOn): small falls stay clean.
   - `BloodContact.impactPoint / impactNormal` (fields) are in the space of what he hit if that has a Rigidbody: slams on the crane's blocks splashed at the map's middle. Use the getters ImpactPoint / ImpactNormal.
   - Crane: only 1 of 14 parts was pressed flat (parts standing on their end were skipped without a word: now squashed from the side; a refused one is tried two other ways). Log "... pressed flat N ...; the game wouldn't press <part> (chain, way, r)".
   - The player's model glitching: the log had a forearm 276 cm out of its joint at the scaffold's boards and a foot 84 cm at the concrete's form: caught on the level while the player walks on. FlowCore.OwnBody.cs: a part > 12 cm out of its joint, and
     what hangs on it, touches nothing (Rigidbody.detectCollisions) till it has been back in it for 0.3 s. Works without DebugLog. Not proven to be Night Shift's glitch.
   Log (DebugLog) "body N LANDED on his X at V m/s (as from H m; a floor / a wall; hardness N%): ..."; status "hard landings N (parts that struck at over 9 m/s N, fastest; not his own speed N; heads dented, caved in, split, smashed, flat; chest or belly,
   burst; arms and legs, torn open, off)", "...; parts of it caught on something let through it N". No new shapes or shaders (no outline bench). Bench TempFall is a ragdoll only: the gore on a real landing is not tested.
151. Owner's test of 150 ("It works, but ..."): massive falls should make him explode, limbs that come off in a fall showed the shapes and the game's gore, and our own compound fractures. Waiting for the owner's test:
   - Limbs / heads cut flat in falls (the log: "keeps the game's own end: no face of that cut in its mesh; nearest 14.4 cm off", "head stays cut flat", the game's 'Cut surface lips' drawn): a guess well supported by it: at 30-39 m/s the game's
     blade was worked against where the part was a physics step ago. Now a fall's jobs wait till he is under 4.5 m/s (StillFast, at most 0.35 s; LimbJob / HeadJob.Since), and any cut of ours takes its plane from the game's own new slice (SlicesNow before Chop,
     NewCutPlane after). Faces still not found = two that lie on one another and face apart (PairedFaces; TearOpen has the same). Quick limb jobs of one body follow each other after 0.05 s. A head cut flat by a blade and emptied by us now has the
     game's lips taken off too (EmptiedCut, HeadRimBones), and the table saw only bleeds on pieces of a head / one that is off, and breaks a head whose skull its plane goes through. Status (limbs) "cuts that landed elsewhere N, faces found by one another N".
   - Massive falls (FlowCore.Landing.Burst.cs; part of FallGore): from hardness 1.3 = ~25 m/s (~31 m) BurstApart, once a body, instead of the part-by-part work: at once a splatter over three frames (FallSplat: ~150-250 ml in pools, ~20-30 crooked streaks up to
     ~2.5 m that stop at walls, ~120 drops, mist, ~45 bits), head flat, limb jobs for all four (upper 62 %, else at elbow / knee, in the hardest both; thrown 2-5 m/s: LimbJob.Fling); once he lies still chest and belly FallBurst (both sides, organs), 0.14 s
     later his waist (TearInTwo: Chop on pelvis, else chest; CutSides; CleanCut(ragged: true) = LimbTear with Trunk, not Clean, flaps 3-5 cm, Soak 0.85), halves thrown apart. b.Pelvis is a Rigidbody, b.Chest a HitZone. Rims at once 64 (was 40).
     Log "body N BURSTS APART: landed at V m/s ...", "body N TORN IN TWO at the waist by the fall (...)" / "... the game wouldn't cut his trunk", "torn through: torn ends of ours on it to come"; status "hard landings N (burst apart by a massive fall N: arms and legs off N, torn in two N; ...".
   - Compound fractures (OpenBone.cs = the shape, no Unity types; FlowCore.Bones.cs; [Interaction] CompoundFractures, on; menu "Our own broken bones"): the game lists what sticks out of him in HumanoidInjuries.BoneEnds (BoneEndsVersion counts changes; Why 1 + Kind 2 = out through his
     skin) and hangs a jagged tube there (BoneEnds1040.drawn, same order, z = the way out). That is kept inactive (looked at again right before each camera, OnPreCull) and ours drawn: a slanting, splintered break, marrow, meat drawn up round it, strips, chips; a TornRim (Wound + JawPiece +
     BoneOut: FlowCore.Bones.cs says how long it stays) on the same transform, 2-6 cm out, never flatter than 60 degrees off straight out, through a hole of ours (OpenWound Kind 7, "a bone breaking out") unless he is torn open there. Where it can't be done the game's stays. 6 a body, 24 in all.
     Log "body N's X: BROKEN BONE OUT THROUGH HIS SKIN, ours instead of the game's: ...", "a broken bone out of him (part N): the game's own left (why)"; status (after the landings) "broken bones out of him, ours N now (made N, left to the game N, gone N; the game's hidden again Nx)".
   Benches: TempOpen.Exit with BENCH_BONE=1 (bone in it: no line and no green more than without; case 2's 1266 green px are there without it too), TempLimb.Trunk with BENCH_RAGGED=1. NOT tested: any of it in the game. No shaders changed. Installed 2026-12-22 16:52.
152. Owner's test of 151 (the player's model is fixed: 150's OwnBody.cs; falls bursting apart seen working in the log): lava still stretched his skin, he bled a lot after limbs melted, "the tub of lava makes Carl glitch out and
   teleport away", the game froze for a moment now and then, arm and torso sometimes stretched in falls. Waiting for the owner's test:
   - Stretching (FlowCore.Apart.cs): skin between two pieces was only taken out beside cut ends of ours, and parts put away only out of the cut mesh; somebody only melted has neither (his WHOLE skin is drawn). Now a body that was cut, torn or had a part
     put away is looked at as drawn (his whole skin, cut mesh, its copy, inside; every frame for 2.5 s and once more right before the camera, then ~2x a second while it moves): a triangle with a corner on a part put away goes, one spanning two pieces (RootOf) and
     drawn > 1.7x and > 2 cm goes. Meshes are only read again when the game built them anew (MeshRest: reading them every frame would fill the game's heap).
   - Teleporting: the game's joints have PositionAndRotation projection (1.8 cm): a part put away while still jointed drew what hung on it along to there, however light it was. PutPieceAway lets go of all joints to it first (LetGoOf; jointsLetGo, which
     RootOf knows). Bench TempMelt.Run (BENCH_OLD=1 = the old way: parts moved 40-126 cm in one frame; now at most 7).
   - Molten metal rewritten (StepMolten, Vat): he goes from his ends inwards, one part at a time, trunk last; pulls on what is outside once a frame (they added up); the furnace pot has something to float on and its shell (a skin without a
     bottom) doesn't touch what is in it; the LADLE beside the pit works as well (it did nothing before). Bench: pit ~10 s, pot 3-4, ladle ~11; what burnt off outside is left lying.
   - Cauterized (FlowCore.Sear.cs): in the melt and 12 s after no drop or wetting of the game's comes from that part, its wounds are closed (`Injuries.regions[zone].Holes[i].Open = 0`: LiveRate returns 0 on that; Cauter = 1), and where it burns through also on what stays outside
     (only wounds as new as that). Ends of ours there: no drips, spurts, strings or shreds; black crust (`_CFColor` / `_CFTint` in their property block: no shader change; bench TempLimb.Clean with BENCH_CHAR=1).
   - Freezes: three of the log's (3.9, 2.4, 0.5 s) were our shader warm-up after a walk of 8 m or more: 64 materials in one frame. Now all at once only as a level starts; after a walk only if the lights there are of kinds not met before, one material every third frame.
     Others were a map being built, the first fire and the first wound. FlowCore.Freeze.cs (DebugLog) names what had just happened in any frame over 250 ms.
   Log: "the game stood still for N ms (this mod's own work in that frame N ms): <what had just happened>; ...", "body N: the game's skin drawn out between his pieces taken out (...)", "body N's X seared by the molten metal: N of its N wounds closed",
   "lights of another kind here (...)", "... steel works' machines ready: ...; furnace pot ...; ladle ..."; status "freezes N", "skin drawn out between his pieces taken out: ...", "seared by molten metal: ...", "molten metal: ... waiting their turn N, in the pot or ladle N, slowed down N".
   NOT tested in the game: all of it (the bench is a ragdoll only). No shaders changed. Installed 2026-12-22 17:32. Next: the next map (owner: "I think we could work on the next map after those bugs"): morgue or subway tunnel are left on my list.
153. Map "Mind the Gap", a subway station at night (owner: "Subway tunnel"). Stage 1 = the place, lit; hazards come in stage 2. Waiting for the owner's test (152 too):
   - UnityProject/Assets/SanguineMaps/Editor/Subway.cs (structure, materials, probes, pictures) + SubwayParts.cs (stairs, ticket hall, tunnels, rooms, train, props, lights); bench SanguineMaps.Subway.Run (BENCH_NOBAKE=1 = layout only,
     BENCH_ONLY=start,hall = those pictures; the whole run ~1 min). No downloads: MapKit("Subway", "Slaughterhouse", "GasStation"); MapTexSubway.cs makes metro tile, mosaic, edge plates, ribbed steel, terrazzo, treads; signs, posters,
     graffiti by tools/maps/subway-signs.ps1; all of it by tools/maps/fetch-subway.ps1. "Calder City Transit", station Marrow St: made up. Graffiti's cutout = its alpha (AlphaTex), K.Sign alone takes the picture's red.
   - Layout (metres, +z north): platform x -4.2..4.2, z -26..26 (top 0), a track each side (middles x +-5.63, bed -1.15, rails' tops -0.98), third rails x +-7.08; track steps at the NW and SE corners; stair and escalator (z -6.5..-14) up to the
     ticket hall (y 4.5, x +-7.9, z -26..-4.4: turnstiles, booth with the game's glass, machines, barred stair to the street); tunnels to z +-62 on both tracks, crew room z 26.3..35.7, cross passage z 45..47.5; a parked train on the east track
     (2 cars, z -6.2..25.2, doors open, one lit, one flickering), Token on the desk of its north cab (6.32, 0.925, 24.86). Start (0, 0.05, -3.6) facing +z.
   - Light: 18 real-time lamps (5 shadowed), the rest baked; curve 0.67 / scale 0.94 (as 147: walls and CARLs match). LightProbeGrid drops probes within 12 cm of a wall: outermost ones at 14 cm.
   - Checked with TempSubway.Run (git-excluded): 10 CARL places free, 16 routes walked (stairs, escalator, turnstile, booth, train, both cabs, tunnels, passage, track steps), no lying place outside the probes but the top of a vending machine.
   - Game side: OurMaps.Subway (key sanguine_subway, [Interaction] MapSubway, on); track beds and passage soak (kind 4), the platform doesn't.
   - For stage 2, named in the map: "Third rail W/E N" + markers "... from / to", "Track W/E from / to", "Escalator step 0..18" (objects of their own) + "Escalator foot / top"; Car() builds a car anywhere (for the train that comes through on the west track).
   Log "map 'Mind the Gap' (subway station) added to the game's maps (N now)", "subway station built in N ms: ...", "Token found on the subway station"; status (soak part) "...; subway station map in the game's list (built Nx, ...; Token found Nx)".
154. "Mind the Gap", stage 2: its hazards (FlowCore.Subway.cs = setup, boxes, blood on what moves; .Train, .Rail, .Escalator; [Interaction] SubwayHazards, on), and the calls that differ on game 0.10.152j. Waiting for the owner's test:
   - Map side: UnityProject/Assets/SanguineMaps/Editor/SubwayHazards.cs. "Running train" (off; its front at z 0 of the group, facing -z; 31.4 m), "Train hull" (its boxes, on a kinematic Rigidbody of ours, MovePosition), "Boards arriving", three yellow boxes ("Train", "Rail", "Escalator"),
     "Hazard parts" (Arc 0..3, Arc light). The escalator now has 20 steps "Escalator step 0..19", one always under the floor; height by StepY(u), the same function in the editor, the plugin and the bench.
   - Train: every 80-160 s (first 50-80 s after the map starts) down the west track (x -5.63) at 13.5 m/s; green = send it, red = brake (goes on by itself after 40 s), red with none about = no timetable. What its front will meet within 0.15 s is worked out while he still stands: his
     trunk in its way = 72 % BurstApart, else PartLands part by part, with `fallWhy` = "the train" (fall gore; StillFast waits up to 1.8 s for it). Wheels (8 axles) cut what lies on a rail (Chop with our cut ends, heads by GrindHead); what lies between the rails is dragged and torn at by the bogies.
     Blood on its front: FrontSplat (the map shader's 8 patches). The player is put back on the platform, not hurt.
   - Third rails (x +-7.08): touching one holds him 2.6-4.4 s + 2.5 once dead, jerks, arcs, sparks, smoke, the game's Heat there (our burnt skin), Kill at 1.4 s, Ignite at 3.2 s, then thrown off; OurMaps.SurgeUntil makes the station's failing tubes gutter. The player isn't hurt.
   - Escalator: green = run, then faster (0.5 / 1.5 / 3.8 m/s), red = stop, red when stopped = turned round. The comb at its exit end catches hands, feet, limbs, his head (pulled at from 16 cm, held once caught), chews them off ~7.5 cm at a time; his trunk is only ripped open (SiteGash) and shoved over. The player rides
     (by the game's own RideBody1025, else CharacterController.Move).
   - 0.10.152j: BloodContact.Record has two overloads there (every one with (Collision, bool, ..) is hooked, counted once by recordDepth) and HumanoidTissue.Compress one parameter more (called by reflection). apicheck is ALL OK against both; not run there by me.
   Log "the subway's hazards ready: boxes 3 (...), train found (9 boxes); third rails live (4 arcs and their light); escalator runs (20 steps); parts to put in 5", (DebugLog) "the subway's Train box, its green button: ...", "body N BURSTS APART ...", "body N HIT BY THE EXPRESS at V m/s, part by part (...)",
   "body N's X UNDER THE EXPRESS'S WHEELS on the near / far rail: ...", "body N ON THE THIRD RAIL by his X: ...", "body N's X CAUGHT IN / IN THE ESCALATOR'S TEETH ...: ..."; status "subway: ...; express in N s (runs, hit, burst apart, against its side, torn at by what hangs under it, cut by its wheels, dragged, you Nx);
   third rails live (...); escalator up at V m/s (... you carried N frames by the game / by us); blood on what moves N".
   Bench TempSubwayMachines.Run (ragdoll, BENCH_ONLY=train,rail,esc), TempSubway.Run (walks). NOT in them: the game's blade and heat, all gore, the sounds (made here, HazardSound 24-31, not heard). Installed 2026-12-22 18:40.
155. Switched to game 0.10.152j (owner: "lets switch to the new one") and a playtester's first nine bugs. MAIN GAME FOLDER now: Downloads\Project CARL 0.10.152j Classified Researcher\Project CARL 0.10.152j Classified
   Researcher; 0.10.148b stays as the fallback. ship.ps1 builds and installs into the new one, checks the API against both (`-toOld` installs into the old one). tools/dis only works on the old one. Waiting for the owner's test:
   - Collision of the maps' models: Poly Haven's meshes are ~3 mm big and scaled 100x, which PhysX cooks into broken shapes. MapKit.Col: Box = a box only where it fits (< 8 % air), else a hull or the exact mesh; Solid = the box all the
     same; Hull; Soft = exact, layer 2 (stops bodies, not rounds or blood). A model's collider is on a child "Shape" in real metres. `SanguineMaps.MapAudit.Layout` (all five maps, ~60 s) lists colliders with air in them, solid
     things without one, and faces lying in one another. Run it after any change to a map, then the walks (TempSite.Run, TempSubway.Run: the building site's scaffold sign had got a collider in the stair's way).
   - Z-fighting: every material of the maps has a depth offset of its own (_OffF / _OffU), painted lines and signs more; the gas station's grass no longer lies in the road.
   - Shiny CARL in the gas station: its reflection probes at 0.4 for bodies, the map's own materials making up for it (MapBake.Probes(kit, dim), _ProbeGain); the subway's at 0.5.
   - Black on top of the propane cage: no light probes above 2.6 m = the flat night ambient. LightProbeGrid puts coarse ones over every column up to 13 m. Bench TempProbe.OnTop (BENCH_MAPS): light on top of all a body can lie on.
   - Glass (and pumps, tanks, bars, the crane's load) back after a reset: prefix on `LabSession.ResetLab85` -> OurMaps.Reset puts the map up anew under the same root. Log "the game was reset: the gas station put up anew"; status "put up anew by a
     reset Nx".
   - Limbs off by a pull or a bump (his log: a head off by "Tear: flesh 100%, bone 100% left, pulled with 0"): OnlyBumped (FlowCore.Limbs.Ask.cs): the game's DecelCatchStep / LimbArrest, and any pull on somebody in the player's hands (or let go
     < 1.5 s ago), take nothing off that is still mostly there; ropes, racks, machines, shots as before. Held, a hard landing counts as at most 15.5 m/s (HeldMost). FlowCore.Held.cs: who is held.
   - Heads fully destroyed: (a) strips standing in the air = shreds and strings hung on the head's bone where his brain had been: DropLooseEnds when a head breaks farther; (b) the game's flat face with our older rims round it = that
     cut's face never found: a waiting head is looked at whatever became of his brain, and every waiting one each time; after 0.6 s (1 s above the jaw) the end is made from his own skin (Section, now 128 ways), torn meat over all of it. Bench
     TempNeck.Run (green = the game's face: 2 px). Status "over cuts the game drew no face of N in all".
   - He moves by himself / lags when dragged, dead: a guess: the bullet collider on torn heads (FlowCore.Heads.Shot.cs) and the ball in torn ends only passed the parts he had when they were made; bones broken later were shoved. Now they touch no body
     at all (Collider.excludeLayers). DebugLog: "dead body N picked up: ... tied to what isn't him ...; other colliders on him ...".
   - [Interaction] ImpactSounds, OFF by default (owner: "off by default possibly"), menu "Impact sounds": GoreSound and PlayCrack (crunches, bursts, squelches, teeth). Machines, gurgles, chest wounds, spurts go on.
   Status (limbs part) "CARLs picked up N (tears and breaks spared as he was held or only bumped N), loose ends dropped where his head was N". More of the playtester's bugs are to come, in batches.
156. Owner's first session on 0.10.152j: "The game crashed while i was doing it", and a console full of errors. Waiting for the owner's test:
   - The errors: another mod, PlayerOutfit 0.3.2 (`CarlPreview962.Render(Int32, Single)` has a third parameter, `Boolean knight`, in 0.10.152j), ~15000 in 3 minutes out of LabHUD.LateUpdate. Not ours, not touched: it needs an update or taking out.
   - The crash (20:04:51): the graphics card stopped answering (Player.log: "d3d12: Device removed reason (887a0006)" = DEVICE_HUNG; System log nvlddmkm 153 at 20:04:46 and :51; the dump's submission thread in UnityPlayer's own abort). No cause found:
     no memory shortage (1.7 of 9.7 GB), ~4 s and 320 frames after an F9 capture, subway map, no game session of the last weeks ended so (both game versions run D3D12). If it comes again: Player.log (AppData\LocalLow\Independent Prototype\<version>), the System log's
     nvlddmkm entries, the last status line; then try without PlayerOutfit, then SkipUnseenBlood off (our only random-write texture). DebugLog switched on in the owner's 0.10.152j config. An earlier start (20:01:24) crashed in CARLProtect.dll, the game's
     own protection, before any map: not ours, left alone.
   - Head fully destroyed, still a big dark flat plate (capture 20261222-200442): the neck's meat was trimmed where an EARLIER burst's cut runs across the same stump, and that cut had no meat of its own (its rim goes with the neck, the game's face is taken out): one looked in at the
     inside of his skin. TornLimb.OverAll: torn meat over every cut that bounds the stump (from the game's faces, else our older rims' planes with Section), each trimmed by the others, and a lumpy ridge where two meet. ClipRims leaves those cuts alone (TornRim.Gone), SmoothWounds
     smooths dents at them too. Log "torn neck of N points ..., older cuts across it covered too N"; status (torn) "older cuts across a torn neck covered too N in all". Bench TempNeck.Older (before 22634 / 16287 px open, now 553 / 93, dips only). Needs the head broken 2-3 times to show.
157. Owner's test of 156 (train, third rail, choking, lag, dark corners) and PlayerOutfit. Waiting for the owner's test:
   - PlayerOutfit is the OWNER'S OWN mod (an earlier Claude chat made it; no source found anywhere). Its DLL is patched: `Menu.PreviewOurs` calls `CarlPreview962.Render` by reflection with 2 or 3 arguments (0.10.152j added `knight`). The original lies beside it as
     `PlayerOutfit.dll.0.3.2-original`; the patched one works on both game versions.
   - Blood running out at the train hit was the floor SCANS, not the patch limit (log: "new tiles refused 19740, baking 240" 5 s after it): FlowCore.Rays.cs asks the engine's own ray / sphere / box functions directly (first 200 of each compared with the usual calls, off with a warning if they differ), what a
     collider is is asked once a step (LooseHit), uneven blocks get one slab test, and with > 6 / > 24 patches waiting they are scanned every 2nd / 4th cell first (Tile.Rough) and in full later, nearest first (RefineStep). Drops < 0.35 ml that would need a new patch are left out while > 30 wait. Status
     (scans) "scanned roughly at first N, then in full N (to do N); rays straight from the engine; far specks left out N".
   - Stretched skin / floating parts: the game's joint still linked his chest and pelvis 20 m apart, so they counted as one piece. RootOf: a joint whose anchors lie > 13 cm apart holds nothing; trunk joints > 40 cm apart are let go; StripApart drops triangles drawn > 15 cm and > 3x their size also on one piece.
     The wheels' crushing no longer marks him as pressed flat (OwnCrush): that switched off the check for holes standing off his skin.
   - Under the train (FlowCore.Subway.Train.cs CatchUnder / GoesUnder / TearsUnder): somebody touching its side is caught (85 %), from the front 70 % of those not burst apart, on the track 60 % per look: through the gap (nothing of him meets the platform or the train meanwhile; OutOfPlatform puts back what
     sinks into the platform or the track bed), then rolled along under it at ~3.4 m/s and torn at every 0.13-0.26 s: trunk ripped open (organs), limbs off, head crushed, torn in two. Log "body N CAUGHT BY THE EXPRESS and drawn under it (...)", "body N under the express (n): ..."; status "caught and drawn under it N, torn
     at there Nx". Bench TempSubwayMachines.Run (change both together).
   - Third rail: held rigid by the game's own stun (`ActiveHumanoid.StunAsk1027(1, 2)` every frame, `stunAskAt1026` pushed on so it lasts to the next frame; it does nothing on the dead), a fine tremor with a heavy spasm every 1-2.5 s, smoke from 1.2 s, his heart stops after 8-13 s, held on 3.5-7.5 s more, then let go. Log
     "... his heart stops after N s of it, clenched by the game's own stun" (or "the game's stun NOT usable").
   - Choking gurgle x0.34, heard to 6 m; [Interaction] ChokingSounds 1 (0 = off), menu "Choking sounds".
   - Dark corners on the night maps: the walls' baked light is far flatter there than the light their probes gave him (147). SaveLightProbes takes a curve / scale for the room and one for outside on the gas station, slaughterhouse and factory too; all three rebaked; bench pictures "corner", "dark1-4" with stand-ins.
     If he looks too bright on one of them, lower the two scales in that map's SaveLightProbes line.
   - Lag: only the 5 nearest torn ends / organs within 4.5 m throw shadows (each shadowed lamp drew every one again: 33.6 -> 18.8 ms in the log); the scans above. Status (lag part) "torn pieces throwing shadows N", (cpu) "longest at once <part> N ms".
158. Owner's test of 157: big damage (train, crushing, grenades) took it from 144 to 35-40 fps, gore too bright on the subway map, hanging skin snapped from hanging to lying, grenades buggy + "add custom gore there". Waiting for the owner's test:
   - Lag, measured in Unity (TempCost.Run / Floor, 2560 x 1440, MSAA 4): blood patches' meshes are most of it (64 patches at full detail 17 ms, 1/16 detail 3.4). FlowCore.Detail.cs: 5 mesh levels and a budget
     (DetailBudget 2.4 ms, 1.2 when frames are slow): the more patches in view, the coarser the far ones. Ghost stains' meshes are a quadtree. Chunks and organs are drawn ONCE (CarlFlowChunkStill / CarlFlowOrganStill,
     no lamp passes): FlowCore.Lamps.cs works out on the processor what the lamps give each (`_LampRgb`, `_LampDir`; walls by Rays.Cast); shared code in CarlFlowGoreLight.cginc / ...Body.cginc.
     Status (lag part) "tile meshes by detail full/half/quarter/eighth/sixteenth (about N ms ...)", "bits of flesh drawn once, organs drawn once, light of N lamps ...".
   - Brightness: `_CFGoreAir` (OurMap.GoreAir; subway 0.20, 0.72 = least light, and how much of the lamps' light) in GoreAir(): 142's minimum of 0.5 was brighter than his skin there. Bench TempBright. Zero = as before.
   - Hanging skin (FlowCore.Hanging.cs): turned over, the strips' new pose is worked out on a Task (FleshOpen.Turned: same points) and the points swing there on springs; the same strips are kept as a wound grows
     (FleshOpen.Strips). Status "skin hanging off them swung over Nx (farthest N cm ...)". Bench TempOpen.Turn.
   - Explosions (FlowCore.Grenade.cs; [Interaction] BlastGore 1, 0..3, menu "Explosions tear him up"): LabEffects.Explosion opens a BlastCase per body within 6 m; for 1.1 s every wound the game books on him goes there and is
     made small (TakeBlast, in LookForNewWounds before HeadShot / LimbShot / OpenShot; the player's own shot since is left alone). 0.03 s after the first, Settle does it once: blown apart (BurstApart, why "an explosion": trunk
     < 0.6 m away and > 700 cc; slowed to 3.5 m/s first, else cuts land beside him), or limbs (one a chain, 2-3), his head as one hit of <= 240-420 cc, 1-2 big holes, up to ~9 shrapnel holes (OpenWound.Bullet, why "shrapnel"),
     flash burns (the game's Heat for 0.7 s on the 2-3 nearest parts: its scale is a guess), torn ends blackened (r.Char 0.16-0.4) and smoking 5-12 s. Before: each look counted as a new hit (3139 %, holes of 46 cm).
     Log "body N IN AN EXPLOSION X m from it ...: the game booked C cc in W wounds so far ..., all made small -> ...", "body N flash-burnt: <part> <burn depth>"; status (after the landings) "explosions near CARLs N (...)".
   - His whole skin stretched between a leg the train took and the rest (capture 20261222-210249): nothing had marked him as in pieces. UpdateApart also looks for parts under more than one joint root (ApartNow, every 45 frames), and again when
     his skin is given back (ApartAgain). Limb ends cut several at once are made from his skin after 0.55 s when the game draws no face (was ~1 s).
   - ship.ps1 runs its three checks side by side.
   NOT tested in the game: all of it.
159. Map "Toe Tag", a county morgue by day under a grey sky (owner: "Start on the morgue while i test."). Stage 1 = the place, lit; hazards come in stage 2. Waiting for the owner's test (158 too):
   - UnityProject/Assets/SanguineMaps/Editor/Morgue.cs (run, materials, openings, rooms, doors, yard) + MorgueParts.cs (what stands in the rooms, dirt, lights); bench SanguineMaps.Morgue.Run (BENCH_NOBAKE=1 = layout only, BENCH_ONLY=start,autopsy =
     those pictures; the whole run ~55 s). No downloads: MapKit("Morgue", "Slaughterhouse", "GasStation"); MapTexMorgue.cs makes square tile, floor hexagons, glass blocks, veneer, wood, carpet, linen, lino; signs, charts, X-rays, stained glass by
     tools/maps/morgue-signs.ps1; all of it by tools/maps/fetch-morgue.ps1. Harrow County and everybody named there: made up.
   - Layout (metres, one storey, floor 0, +z in): yard x +-13, z -11..0, start (-3, 0.05, -7) facing the open roller door (x -4.6..-1.4); south rooms z 0.3..6.8: office x -12.7..-6.6, receiving -6.4..0.6, preparation 0.8..6.4, crematorium 6.6..12.7;
     corridor z 7..9.4; north rooms z 9.6..19.7: cold store x -12.7..-5.8 (36 drawers), autopsy suite -5.6..5.4 (skylight), chapel 5.6..12.7. Rooms are shells facing inwards (Room / Side); every opening is one line in Openings(), which cuts both rooms' walls and
     makes its frame. Token stands in the open bottom drawer (no. 30, z 17.2).
   - Light: glass blocks, skylight and stained glass glow in the bake; 18 real-time lamps; curve 0.60 / scale 0.95; a weak shadowed sun. GoreAir not set: gore measured in line with his skin there (TempBright, BENCH_MAP=Morgue).
   - Poly Haven's wall_clock draws only its shadow (seen here from both sides; not looked into): WallClock() in MorgueParts.cs is made of shapes instead. The other maps that use the model may have an empty shadow on the wall as well.
   - Checked: TempMorgue.Run (git-excluded): 10 CARL places free, 11 routes walked, no dark lying place of 42648; TempProbe.OnTop 0 dark of 3967; MapAudit (now with Morgue in its list). TempAll takes names with a namespace.
   - Game side: OurMaps.Morgue (key sanguine_morgue, [Interaction] MapMorgue, on); chapel carpet, crematorium floor and yard soak. Glass: office 4 panes, its hatch 2, the window into the autopsy suite 2 (the game's glass).
   - For stage 2, named in the map: "Drawer tray N" / "Drawer door N" (open ones), "Retort chamber" / "Retort door" / "Charging table", "Bone saw", "Surgical lamp 0..2", "Scale 0..2", "Autopsy table 0..2", "Embalming pump", "Formalin drum 0..2", "Gurney N".
   Log "map 'Toe Tag' (morgue) added to the game's maps (N now)", "morgue built in N ms: 3 patches of ground that soak blood, 10 CARLs; daylight on ...", "the morgue's light probes set ...", "Token found on the morgue"; status (soak part) "...; morgue map in the game's list
   (built Nx, daylight on: ...; Token found Nx)".
160. Owner's test of 158: a grenade "blows him into 10 or more pieces", the game's lungs / heart show, one looks into him (hollow). Now (waiting for the owner's test):
   - Only a huge blast bursts him apart (BurstApart): HugeBlastAt, set by ExplodeHazard for charge >= 2 (a petrol pump). A grenade right at him (trunk < 0.6 m, > 700 cc) = "RIGHT AT HIM": 2-3 limbs off, his head about half the time, his trunk
     whole with 1-2 big holes, shrapnel and burns, dead. Else <= 2 limbs within 1.2 m, 1 farther off.
   - Hollow: ends of his trunk with no face in the game's mesh are made from his own skin (Section, wider reach) after 0.55 s; the game's insides are never drawn on a body whose trunk is cut (cutOpen, FlowCore.Open.Inside.cs); his neck is not cut again once his
     head is off (HeadIsOff / NearNeck, FlowCore.Limbs.Clean.cs).
   Status "explosions near CARLs N (...; right at him N, ...)", log "body N IN AN EXPLOSION ... -> RIGHT AT HIM, ...". Known: on 0.10.152j "torn skin of the game's not hidden: its list can't be read".
161. "Toe Tag" made anew as a hospital (owner: not run down, white, the first LARGE map, two storeys, fog outside; "strap him to the operating table ... a robotic arm"; then its hazards). The first morgue: dist\handoff\old-morgue-159. Waiting for the owner's test:
   - Editor: Morgue.cs (run, materials, walls, storeys, cells), MorgueRooms.cs, MorgueOutside.cs, MorgueHazards.cs (yellow boxes, loose steel, remains), MapCells.cs, MapClip.cs (things standing in one another: SanguineMaps.MapClip.Run), MorgueParts.cs (pictures
     hang where nothing runs through them: CheckPictures). Textures MapTexMorgue.cs, signs tools/maps/morgue-signs.ps1. Two storeys (upper floor y 4.4) of x +-20, z 3.2..27: lobby (8.25 m high) with stairs, ER, MRI + control room, pharmacy, supplies, laundry, lift,
     crematory, cold store; upstairs theatre, ICU, wards, isolation, laboratory, canteen, director. Token in the open washing machine. Start (0, -.07, -14) in the road, facing it.
   - Fog: OurMap.FogDensity .055 outside, FogInside .004 (InsideMin / InsideMax), eased over 5 m (OurMaps.FogFrame, each frame).
   - Rooms drawn only where they can be seen from (the map is large): "Cells" in the map ("name|box|cells seen", worked out in the editor by rays), OurMaps.CellsFrame (renderers forceRenderingOff, lamps out). What moves or flies is left out of it (FindCells). If something is
     missing from a room: that list. Status "; rooms drawn N of M (switched Nx; ...; lamps out N of M)".
   - Hazards ([Interaction] HospitalHazards, on; FlowCore.Hospital.cs = setup, boxes, blood on what moves). Yellow boxes:
     STRAPS (theatre; FlowCore.Surgeon.cs): green = the CARL nearest the table (3.2 m) is laid on it on his back (each part of him drawn by a spring joint to a kinematic body of ours; let through everything on the way), red = let go. Straps tear out when a part is 34 cm off for 0.7 s.
     SURGEON: each green press = the next operation (up to 3 waiting): knee drilled, belly opened + an organ out (carried to the trolley: SoftBody.Fist / Grasp), leg off, arm off (the near one), other leg, injection (Clench 5 s, then his heart stops), chest opened + heart, head drilled, head
     off. Red = stop. Operations are iterators (OpOff, OpOpen, OpDrill, OpNeedle, OpHead); the arm = PoseArm in MorgueRooms.cs (change both). Saw = Chop with cut ends of ours + SiteGash; drill = the game's Stab, shown as a bullet hole of ours (Drilled in SteelWounds).
     LIFT (.Hospital.Lift.cs; boxes on both floors and in the car): green = call / go, red = its cable snaps (he lands with it: PartLands, fallWhy). Doors wait only for the player; what sticks out as it leaves is sheared off (Shear); who is under it is squashed (SquashPart: FlattenUnder + the
     machine-crushing gore; also the ironer's). Its floor's blood = patches on its mesh.
     CREMATOR (.Hospital.Fire.cs): green = rollers draw him in, the door comes down (cuts what sticks out), burns 23 s (the game's Heat / Ignite, seared, parts to ash from 8 s on, trunk from 17), "Retort remains"; red = opens, brings him out. IRONER: what lies on its shelf is drawn
     between the hot rollers, squashed flat, out behind.
     MAGNET (.Hospital.Magnet.cs; control room): loose steel things ("Magnet thing N") get bodies and fly to the bore (SteelStrikes: head CaveIn, else a fall-type BodyBlow), knives ("Magnet blade N") stick in him.
     "Oxygen bottle N" (supplies; FlowCore.Hazards.cs, Hazard.Oxy): a shot hole sends it flying till it is empty.
   - Lesson: easing a body's speed towards a belt's loses against friction (it is taken off every physics step): set it. excludeLayers = ~0 lets a part through everything (never read includeLayers).
   - Bench TempHospital.Run (ragdoll in the laid-out map; BENCH_ONLY=table,retort,ironer,lift,magnet; the plugin's code copied, change both). NOT in it: the game's blade, stab, heat, gore, sounds (HazardSound 32-37, not heard).
   Log "the hospital's hazards ready: boxes 8 (...), operating table found (7 straps); the surgeon found (...); lift found (...); retort found; ironer found; magnet found (5 loose steel things, 10 blades)", (DebugLog) "the hospital's X box, its green button: ...", "body N laid on the operating table: ...",
   "the surgeon and body N: ...", "body N's X sawn at .. cm thick: ...", "body N's X through the lift's doors ...", "the lift fell and struck the bottom at V m/s ...", "body N's X squashed flat by ...", "the retort ...", "<thing> flew into body N's X at V m/s: ...", "a knife stuck in body N's X";
   status "hospital: ...; operating table: ...; surgeon: ...; lift ...; retort ...; ironer ...; magnet ...".
   Checked on the bake that is installed: 27 routes walked, 0 stopped; 131,175 lying places and 12,890 places up on things, 0 dark; 0 things in one another (MapClip); gore in line with his skin (TempBright). Bundle 64 MB. Installed 2026-12-23 01:03.
162. Owner's test of 161: darker / a sunset instead of the fog, laggy, strapping tore limbs off, nothing of the surgery's cuts showed, a screen to press instead of a set order, the lift: "most of the elevator cant get blood on it", cuts only when
   it hits and not clean, crushing under it, "an actual elevator caller" (yellow boxes on the other maps "soon"; wall blood look after the maps). Waiting for the owner's test:
   - Lag, measured (TempView.Run: 16 views, rooms left out as in the game): it was the live lamps. Each one has all it reaches drawn once more (35 lamps: the view from the road 56 ms in the editor, 4.6 without them). Now one shadowed lamp a room is
     live, the rest is baked (Led 'R' = baked): 8.5 ms; lobby 49 -> 21, corridor 24 -> 12. Cells: outside is six cells + "all Outside" (holds its things; nobody is "in" it); GasStationMap.cs FadeLamps: a lamp fades out for who is range + 4..8 m
     from its room. RULE for maps: at most one live shadowed lamp a room, everything else baked (the probes light him by it).
   - Freezes: FlowCore.Warm.cs makes the gore's shaders ready under every kind of lamp the level has anywhere (weak lamps of ours, 3 frames) as it starts, not after a walk.
   - Sundown: SkyPaint.shader `_Dusk`, MapTex.PaintSky, Morgue.DuskSky (Source/Textures/sky.txt = its stamp), MapSkyDay `_GroundSun`, MapFog `_FogSun` / `_FogSunC` (haze golden towards the sun), a baked low sun (ToSun, SunK; no live one, so no shadow of
     his outside but the entrance lamp's), Horizon() = tree rows, poles and wires, a water tower. Darker: LightCurve .80, LightScale 1.02. Unity's fog on the game side is set to match (FogColor, FogDensity .013).
   - Pressed things (MorguePanels.cs; pictures morgue-signs.ps1; plugin FlowCore.Hospital.cs `Touch`): "Touch <name>" = a collider with "Cap" (pushed in), "Lit", "Gone" (both saved off), the game's MachineButton on it. The surgeon's screen: "Op KneeR/KneeL/LegR/
     LegL/ArmR/ArmL/Belly/Chest/Needle/Drill/Head/Strap/Release/Stop"; touched ones light up and are done in the order touched, touched again = taken off the list, "DONE" over what can't be done any more. Lift: "Lift call 0/1" beside its doors, "Lift go 0/1"
     in the car, "Lift doors 0/1/car" (held open with the key), "Lift brake 0/1/car" (its cable), "Lift shows N" / "Lift car shows N" (floor indicators). "Ironer / Cremator / Magnet on / off" on panels at the machines, "Lamp X". No yellow boxes on this map.
   - Strapping (FlowCore.Surgeon.cs): his parts are carried by kinematic bodies on soft springs, the arm boards lie within his shoulders' reach, the game's own tears are refused while he is strapped. Bench: joints pulled at by <= 140 N (405 thrown on standing).
   - Surgery's cuts: a new OpenWound's DueAt starts at float.MaxValue and SiteGash never set it: no cut of the saw, the band saw's gashes or the glass was ever made. Belly and chest are pulled open (Surgical = no sink round it, up to 3 organs seen).
   - Blood on what moves (FlowCore.Carried.cs: Carrier, `_TileMove` in CarlFlowSurface): the lift's car and doors get real fluid patches (floor, walls, ceiling) that go along with them; patches on them are never settled or made ghosts, and meet
     only patches of the same thing. Bench TempCarry.Run: the same picture carried or not. For other movers: AddCarrier(name, transform, collider, box, floor box).
   - Lift (FlowCore.Hospital.Lift.cs): `Pinch` = caught only where an edge of the car closes on the doorway's and there is less room than he is thick; held, crushed in three steps (the car grinds on at 0.16 m/s), then `TearAtEdge`: a limb's ragged end
     (LimbJob), his head by GrindHead, his trunk torn through (FallApart, Gently); lying along it = squashed only. Under it: a pit 13 cm deep, squashed flat at the bottom.
   Log (DebugLog) "the hospital's 'Op Belly' pressed: ...", "body N's X caught between the lift and its doorway (.. cm thick there, the car going up at .. m/s)", "body N's X crushed through between the lift and its doorway .. s after it was caught: ...",
   "... also for the level's lamps of other kinds (...)"; status (hospital part) "lift ... (caught in its doorways N, torn through there N, under it N ...)", "blood on what moves (fluid): N things, patches on their floors N, on their walls and ceilings N ...",
   (map part) "rooms drawn N of M (...; lamps out N of M)". Benches: TempHospital.Run (table; lift with 6 ways of lying through its doorway), TempView.Run, TempCarry.Run. NOT in them: the game's blade, gore, sounds.
163. Real controls instead of the yellow boxes (owner: "we could change most of them to be more immersive soon"; the hospital got its own in 162). Waiting for the owner's test:
   - Map side: UnityProject/Assets/SanguineMaps/Editor/Controls.cs (shapes; its doc comment = the names the game side reads), faces by tools/maps/control-signs.ps1 (called by the three fetch scripts).
     Night Shift: an operator's desk for the line (start, stop, an ammeter that moves; a red stop at each end of the belt), a floor lever for the crusher, a cabinet with a turned handle, stop and flashing
     beacon for the shredder, a wall switch with a throw lever for the fan. Hard Hat Area: a crane remote on a cable reel (red button = let go, right stick = next load), a paddle switch hanging off the
     front of the table saw, a turned handle on the mixer's engine box. Mind the Gap: a dispatcher's key and an emergency train stop on a column, a lever for the third rails' current, a post at BOTH
     ends of the escalator (stop, key = run / faster, blue button = the other way round).
   - Names: "Switch X on / off / flip / turn" (box collider; several may share a name), children "Cap" (pushed in by the game), "Over" (how it stands while it runs), "Spring" (how far it goes when pressed);
     "Lamp X" (lit = its own glow x 64; child "Flash" = flashes), "Needle X" (child "Over" = full).
   - Game side: FlowCore.Controls.cs (ControlBoard: ReadControls, StepControls, PressBoard), used by the factory, the site and the subway; the old yellow boxes of an older maps download still work.
     ButtonOn / ButtonsThere (the hospital too): the game's MachineButton is put on a thing once only; machines switched off and on again in the menu used to get a second one that was never pressed.
   Log: "the steel works' machines ready: controls 8 for 4 machines (levers, handles, keys 3, dials 1; the game's own buttons on them), line: ...", "the building site's hazards ready: controls 5 for 3 machines
   (...)", "the subway's hazards ready: controls 9 for 3 machines (...)", "the steel works' crusher switched ON (its lever)", "the subway's Escalator, its key, stick or paddle: ..."; status "switched Nx (by a ray of ours Nx)" in each map's part.
   Bench TempControls.Run (git-excluded): every control on the baked maps can be hit by a ray from a standing player's eye, at rest and switched over (it found the saw's button under the table's
   overhang); BENCH_POSE=1 with a map's Run = pictures with everything switched over. NOT tested in the game: the presses, the levers' movement, the sounds. Installed 2026-12-23 02:36.
164. Owner on 163: "The buttons work", but the mixer's box "floats there and is just a grey square shape"; wanted to work the surgeon by hand from above, an injection that keeps him alive, his skin cut
   and pulled back, the crane moveable. Waiting for the owner's test:
   - Mixer (editor Construction.cs Mixer()): a real drive: plate bolted to the yoke, belt guard, ribbed motor under a bent tin cowl, the switch box on it, a lead with a plug.
   - Driving a machine (FlowCore.Drive.cs; DriveMouse 1 = mouse speed, menu "Mouse speed at machines"): the game's own camera is moved for our tick and for drawing only (our postfix on Camera.FireOnPreCull, run last,
     put back on FireOnPostRender), LabPlayer.PlayInput and Move are skipped, weapons held off, the player and what he holds not drawn, two lines of help along the bottom (SanguineMenu.Hud). X or the menu hands
     back; not in VR; needs all 4 hooks.
   - Surgeon by hand (FlowCore.Surgeon.Hand.cs): DO IT YOURSELF on its screen (straps the nearest CARL down first). Mouse = move, left button = work, right = closer, wheel or 1-6 = tool, Q / E = turn the blade.
     Saw (deeper the longer it is held; limb, neck, trunk through; skull by GrindHead), scalpel (skin deep, drawn freely), gripper (organ lying there: carried; in an opening: takes out what is behind it; at a deep cut on
     the trunk: pulls it open; at a shallow cut: peels his skin back the way it is dragged), drill, two injections. Cuts are told to the game with its own Stab (CutStab), its wounds for them made
     small (SurgeonCuts, in OpenShot).
   - Peeled skin = OpenWound Kind 8 with Surgical (PeelFrom, PeelHalf; FleshOpen.PulledDiscs: as wide as the cut, as long as pulled, <= 21 cm; BeginOpen centres its lattice anew each time). On the screen: PEEL HIS SKIN BACK
     (4 places: chest, chest, thighs). Bench TempOpen.PeelHand: green 0.
   - Keep-alive (StepDoses): 90 s a dose, 270 at most: blood topped up to 70 % at <= 0.7 % of his capacity a second, oxygen debt, shock and fainting eased. Still kills him: bleeding faster than that, no heart, head
     or brain gone, both lungs hit. No revival. With it in him an opened chest no longer kills by itself. Its scale is a guess: DebugLog logs his vitals every 15 s.
   - The screen: Op Alive, Op Peel, Op Drive (OpTiles in MorguePanels.cs = morgue-signs.ps1's touch.png: change both). Hub: one of 4 small tools at a time in its third place (MorgueRooms.cs).
   - Crane (FlowCore.Site.Crane.Drive.cs): the LEFT stick of its remote (DRIVE IT) takes it over. W A S D, E / Q or wheel up / down, Shift faster, left button lets go, R next load, V view (round the load / from the trolley / from where
     you stand). The load swings, stops at the level (LoadHits; cones, signs and cables don't stop it), turns after the crane (crLoadYaw), knocks CARLs over, crushes who it is let down on (LowerOnto). "Crane trolley" is an object
     of its own now. Switched off in the menu: put back as built (CraneAsBuilt).
   Log (DebugLog) "the surgeon / crane taken over by hand", "... handed back after N s (why)", "body N's X sawn through by hand (.. cm): ...", "body N's skin taken hold of on his X, .. cm wide", "body N given something to keep
   him alive (N s): <vitals>", "body N kept alive (N s left, N ml given): ...", "the crane's load let down on body N's X (...)"; status (hospital and building site parts) "driven by hand: ... (taken over in all N ...; views drawn N, camera
   put back N, input held off N; hooks 4 of 4)", "worked by hand: <tool> (sawn through N, skin peeled back N, ...); injections in all ...", "crane load ...: driven Nx, turned N degrees, ...".
   Benches: TempHospital.Run (BENCH_ONLY=hand = the view from above), TempSiteMachines.Run (BENCH_ONLY=drive), TempOpen.PeelHand; when FleshOpen*.cs changes, copy it over TempFleshOpen*.cs first. NOT tested in the game: all of it.
   Installed 2026-12-23 03:22.
165. Wall blood made anew (owner, after 164: "kind of meh"; picked: thin runs with heavy tips, fine directional spray, dark with bright thin edges, dried brown-red with dark outlines). Waiting for the owner's test. Before it: dist\handoff\old-wall-164
   (both shaders, FlowCore.Walls.cs, bundle). What was wrong (TempWall.Run, his captures): the wall's grip was a random number per 3 x 3 cells (saw-toothed sides, square side bars, a woven pattern in smears); one flat colour: `onFilm` (98) dulled every thin edge, as every run
   wets the wall under itself; drops of hundredths of a ml drawn as cm-wide blobs (cells are 8 mm).
   - Sim (CarlFlowSim FLUX): WallGrip = smooth lanes, long up and down, that wander; onto dry wall sideways needs 3.2x the depth on upright walls (Upright() tells them from ceilings by the bed). HEIGHT: bare wall doesn't age (a run onto it was old at once). SHOW / SETTLESHOW: 5 cells up and
     down on upright walls (3 across, as before).
   - Surface, walls only (floors pixel-identical: TempWall.Cost): WallShape gives the outline's own slope (gL / gR), draws runs wandering ~1 cell; the outline is smoothed over ONE pixel OUTSIDE it, the blood solid to its edge (no white line from afar: don't smooth it inwards); colour by depth (0.07 / 0.3 mm);
     WALL_ROUND(_M), a line of light down runs (WALL_GLINT; a lamp up and out from the wall); dried: WallAge (age of the cells round it that hold blood), a dark rim by the residue's margin, streaky brown-red film. All of it solid: see-through film gave a hairline where two patches meet.
   - Fine spray: FlowCore.Specks.cs + CarlFlowSpeck.shader ([Look] WallSpray 1, 0..3, menu "Fine spray on walls"): drops < 0.1 ml on walls and ceilings, and what bigger ones throw on, are quads of their own (24 meshes of 256, the oldest go first), ellipse + tail + a fleck by how it hit; drawn just before the pools
     (drops and mop now at the pools' queue - 2). Not on what moves, glass panes or portals. Washed off by the rinse, gone with the clear-blood key. No liquid: luminol and thermal don't see them.
   Status "fine spray on walls: N marks made, N of 6144 there (in N meshes, washed off N)". Not changed: old wall blood turned into ghost stains (CarlFlowStain: flat, no rims). Costs up to +1.2 ms (a wall full of blood filling 2560x1440, 4x MSAA). NOT tested in the game. Installed 2026-12-23 04:06.
166. Owner's test of 165 / 164 (captures 20261223-120845 a ring at the ends of wall runs, -121127 spray too bright). Waiting for the owner's test:
   - LESSON, skin lookups: `HumanoidTissue.RestHit(zone, world, dir, ...)` finds only skin within 8 cm of the point it is given, and where it finds none still returns TRUE with that very point (its triangle, `onTri`, is -1). Asked from 45 cm away, every
     place was half a metre off his axis (a 28 cm cut drawn 5 cm long). Use FlowCore.SkinHit.cs: SkinNear (a place that ought to be on his skin) / SkinHit (the first skin along a way). Fixed for: the surgeon's cuts, saws and escalator (SiteGash), glass, chainsaw
     gashes, shrapnel, pellets coming out of heads, broken bones out of him (item 151's were nearly always "left to the game"), concrete sticking to him. Jaw.cs and Choke.cs still ask the old way (they fall back on something; liked as they are).
   - The first saw cut switched off all chunks and wound watching for the session ("flesh chunks turned off": Burst with nothing left in burstBuf after SurgeonCuts took the wounds out), so the game's stab wounds stayed. Each body's wounds are now looked at in a
     try of their own (LookForWoundsOn). WatchHolesOff leaves somebody on the operating table alone.
   - Surgeon's cuts fill with blood (TornRim.PitSoak, only the inside; BloodyCuts): scalpel 3, saw 2. Bench TempOpen.Layers with BENCH_PITWET=1 (chest row).
   - Straps: his legs were held, but straps 3 and 4 were made lower than his legs are and lay inside them. FitStrap sets each one's height (and 3 / 4 / 7 along the table) to him as it closes; new "Strap 7" over his ankles, feet held; legs firmer and kept straight.
   - Displays (FlowCore.Surgeon.Screen.cs): "Surgeon screen" beside its wrist (picture of the tool, depth, his heart and blood, what happened) and "Surgeon message" in the head of the touch screen; letters laid on as a mesh out of mk2.png (morgue-signs.ps1). SgNote
     instead of SanguineMenu.Note for the surgeon; by hand only the keys are shown along the bottom, for 9 s. An older maps download: as before.
   - Blood on what moves in the hospital (FlowCore.Marks.cs): the fine spray's marks (CarlFlowSpeck, now with the object's matrix) in the thing's own space, where rays meet its collider; the arm, rollers, retort door, what the magnet throws. The clear-blood key clears
     them, and the patches (blockBlood) on the crane's blocks and the train's front as well.
   - Wall runs: the ring = pixels just past a run where the show texture's thinnest tail lies level with the least that is drawn: counted as "a pixel from the outline". WallShape gives no soft pixel there any more. Runs slant and stop: sim WallLean (a lean of the wall
     from place to place, along / height in m, the same on both sides of a patch's edge) and WallStall (x up to 3.4 in patches, all ways alike: only downwards it made right-angled runs). Specks as dark as the runs. Bench TempWall.Run with BENCH_QUICK=0 (15 s old, 1.7 and 3.2 m).
   Status: "fine spray on walls: ...; on things that move N on N of them (nothing of it there Nx)"; hospital "displays N of 2 (said Nx), places on his skin looked up N (not found N)"; log "the strap over his thighs: he is N cm high under it, made N% as high as it was".
167. Owner's test of 166 (the drill hides the scalpel, the saw the drill, the straps lie over what is to be cut open). Waiting for the owner's test:
   - The surgeon's three hands are on mounts of their own ("Surgeon mount 0..2" under "Surgeon head", MorgueRooms.cs; the saw, drill and small tools are their children). While somebody is on the table, an operation runs or it is worked by hand,
     DrawInTools (FlowCore.Surgeon.cs) draws the two not in use into the hub (0.3 s, to a fifth of their size, then off) behind black port covers; else all three are out. An older maps download without mounts: as before.
   - Straps 0-2 (brow, chest, hips) are never shown; he is held there exactly as before. Shown: thighs, shins, ankles, wrists.
   - The 0.10.148b game folder was gone from Downloads for a day (back since 168): ship.ps1 then says "NOT CHECKED" for it and goes by 0.10.152j alone; tools/dis needs that folder.
   Status (hospital) "tools drawn into its hub Nx (mounts 3 of 3)". Bench TempHospital.Run (BENCH_ONLY=hand).
168. Owner's test of 167: scalpel cuts still wrong, the game's purple punctures, saw cuts not gruesome enough, peeled skin lost its earlier strip when turned and clipped into his legs; the owner's idea: a claw that grabs him and
   tears parts off, and our own gore for everything pulled off (asked: a second, heavier arm, by hand and by itself; skin stretches and splits, muscle and tendons snap, the bone pops out of its socket, skin comes off like a sleeve;
   for ropes and winches, CARL Strength's yanks, him pulled in two, every head pulled off with its spine). Waiting for the owner's test:
   - Cuts by hand (FlowCore.Open.Strokes.cs, FleshOpen.Gash.cs Paths): a Stroke = a line of places on his skin that bends as the hand went (was: straight pieces, each written over by the next look: of 13 cm 2.5 were left). The game's purple rings
     = `LabEffects.SkinStain` for the stabs it is told of: a prefix leaves them out where a cut of ours is (StainIsOurs). Sawn strokes (TornRim.Sawn, _TornDown.w 3.4): torn, bitten edges, layers hanging over one another, bits of meat and skin along them, blood wide round.
   - Peeling (FlowCore.Surgeon.Peel.cs, FleshOpen.Pull.cs): what is bared is a ribbon along the way it came loose (OpenWound.PeelWay), only ever longer; the flap goes with the jaws each frame (HeldAt), let go it lies folded back and rolls up where that part's skin ends;
     where no more can come loose the hand is held back.
   - Ripping (FlowCore.Rip.cs; [Interaction] RippingGore 1, 0 = off, menu "Parts pulled off rip in stages"): Ripping.X 0..1 by how hard he is pulled; the game loosens the joint itself (`SeverBody.DrawApart`), tears of ours (Stroke.Look 3) open round it at 6 stages, at 0.8 the
     bone pops, at 1 CutLimb with ends of ours: TornLimb.Rip.cs (a sleeve of skin past the ball of the bone on what came off; on what stays bare muscle, the empty socket; elbow / knee two rounded heads, wrist / ankle small bones). RipHold = the last strings
     hold both for a moment. His neck: always with the spine (SpineJob.Ripped). His waist: TearInTwo. Who pulls: AskTear -> RipTake (ropes, racks, winches; only where hardly shot, Hurt < 0.6), the DrawApart postfix, StrengthLink (prefixes on five of CARL
     Strength's tears; Strength itself is not changed), the claw (RipPull).
   - The claw (FlowCore.Claw.cs; editor MorgueClaw.cs, same sums in PoseClaw / ClHand: change both): stands at his head. By hand = tool 7 (left button takes hold; held and dragged = pull, harder = faster; Q / E twist; a tap lets go; 1-6 = the other arm works while it holds on; what
     came off is dropped with a click); the view then leans over from the far side (HandView `at`: from the near side its arm covered what it holds). Touch screen: TEAR OFF row ("Op TearHead / TearArmR / TearArmL / TearLegR / TearLegL / TearTwo", OpTiles in MorguePanels.cs = touch.png).
     It takes his straps off that part and those beyond it, and closes them again if it lets go of a part still on him.
   - Straps: his arm slipped out over his thighs (log: "Left forearm torn out of its strap (62 cm)", straps stretched to 240 %): arms held with 420 N (was 130-160), head and ankles 260, and FitStrap leaves out arms that lie over his legs. A guess.
   Log (DebugLog) "the claw has hold of body N's X: n straps undone", "body N's X coming off, pulled by the claw / a rope / CARL Strength: P% apart (stage n of 6 ...)", "body N's X RIPPED OFF by ...", "body N's X came away in the claw after ...", "the claw let go of ...: why", "the claw
   gave up on ...", "the game's mark on X left out: a cut of ours is there"; status (limbs part) "parts pulled off him in stages N (ripped off N: heads, in two, by CARL Strength; by the claw; ... hooks 1 of 1, CARL Strength's N of 5)", (hospital) "claw: ...", "peeled skin: ...".
   Benches: TempOpen.Cuts / PeelHand / Tears, TempLimb.Rip, TempHospital.Run with BENCH_ONLY=claw (TempClaw.cs: each of the six, ~12 s each; part joints pulled at by <= 770 N, nothing flies about, what stays strapped moves <= 3 cm). NOT in them: the game's own
   joints loosening (DrawApart), its blade, sounds (HazardSound 38-41, not heard). The 0.10.148b folder is back (both versions are checked again). CARL Strength updated for 0.10.152j and installed there (its own CLAUDE.md, last entry). The bundle took 44 min (Torn and TornSeam ~15 each). Installed 2026-12-23 15:08.
169. Owner's test of 168, and CARL Stomp, Torment and Liquids made to work on 0.10.152j with Sanguine's gore. Waiting for the owner's test (C# only: no shader or map changed):
   - TEAR OFF tiles always DONE = the claw was never found in the game (FlowCore.Hospital.cs only kept names it knew; "Claw..." wasn't one of them). So nothing of 168's claw had run before this build.
   - Peeled skin: a wound holds any number of strips (OpenWound.Peels, FleshOpen.Pull.cs rewritten), joined where they meet; the edge of what is bared can be gripped and pulled on. Bench TempOpen.PeelHand (BENCH_RACK=1 = the skinning rack's lanes), TempOpen.Turn.
   - Purple wounds: the game's own stab wound is left out for the surgeon's cuts (GameHooks.StabWoundPrefix), not only its stain. Scalpel: gapes, yellow fat lobules, clean edges, no red ring.
   - SanguineApi (Version 2) = what other mods ask for by reflection: Blow, Flat, Jaw, Hole, Tear, Cut, Eaten, Flay, Blade, Tearing / TearingDone, Off, InTwo, Gone; each returns true when Sanguine shows it (then the mod leaves the game's wound out). FlowCore.Others.cs.
     Their side is Plugin\Sang.cs in each of the three mods (the same file but for the namespace): change all three together.
   Log "the claw found (at ...)" (not "no claw (an older maps download?)"), (DebugLog), "the claw has hold of body N's X", "the game's own (purple) wound for a cut of ours left out", "another mod's <what> (<why>) on body N's X: ours / left to it"; status (limbs part) "for other mods: ..., left to them N (last: ...)".
   NOT tested in the game: all of it.
170. Owner's test of 169 (nine things). Waiting for the owner's test:
   - Hard yanks (hung and pulled down, CARL Strength): any tear the game does with `SeverCause.Tear` is taken, whoever calls it; stages follow how far the joint is really drawn out (RipGap: > 1.2 cm tears, > 4.5 cm = off at once);
     necks cut even when bent (BentNeck). Three more hooks on Strength (Wound, SkinRips, WaistRips). Its third pull (chest split in two with the game's blade) still has no ends of ours.
   - Stretching: skin the game hands to new bones is found through postfixes on FracturePiece.SkinSplit / SkinSplitCut (FlowCore.Apart.cs).
   - Loose skin is a cloth: FleshOpen.Drape.cs lays a let-go flap over him as he lies now (all parts posed: FlowCore.Open.Pose.cs) and over floors, laid again when a limb moves. Rolling up is off. Bench TempOpen.Flay: 3.9 cm in his legs before, 0 now.
   - Skinned places by where they are: FleshOpen.Flay.cs (face: eyeballs, nose, teeth, muscle rings; scalp; chest fan, breastbone, ribs; belly; back and spine; limbs with sinew).
   - Ripped wounds and ends darker: `_TornDim` (TornRim.Dim: 0.42 wounds, 0.36 limb ends; in the shared block, so it is set for every rim).
   - Pale line round wall blood in bright light: two patches on one wall (a sign on it gives it a second plane): the first one's soft edge pixel wrote depth and kept the blood behind from being drawn. Wall patches are drawn twice now: solid with
     depth, then only the soft pixel, one queue later, no depth (`_SoftPass`, `_ZWr`, `_Off`; SoftOf in FlowCore.cs, TileView.Twice, only at mesh detail 0-2; +1.4 ms for a wall full of blood filling 2560x1440). Bench TempGore.WallTwo (BENCH_NOSOFT=2 = the old order: shows the lines). Don't fill gaps in WallShape for this: it bridges runs.
   - Machines by hand: the game's own keys are held off (prefixes on LabControls.Down / Held / Up / Axis; Back still opens the menu; ours are read as KeyCodes), which also stops Q / E / R opening its menu; CARL Player Models' body and arms
     ("CARL player model...", at the top of the scene) and the game's worldRends / eyeRends are hidden too.
   - Crane: let go, the load keeps its swing (crFallV = crSwingV; FallAlong, GroundUnderLoad), glances off what it meets. Bench TempSiteMachines.Run BENCH_ONLY=drop.
   - Leg straps lie taut over his legs (StrapBand.cs, no Unity types, copied to Editor\TempStrapBand.cs; laid again when they moved > 1 cm). Made beds: blanket and frame ended in one plane.
   Log (DebugLog) "the strap over his thighs pulled tight: ...", "the crane's load LET GO (...): ... going along at N m/s", "body N's X RIPPED OFF by ..."; status (hospital) "leg straps pulled tight Nx", "the game's own keys held off Nx, hooks 4 of 4; parts of
   the player out of the picture at most N", "loose skin laid over him Nx (...)", (building site) "swung farthest N m along as it fell", (limbs) "CARL Strength's N of 8", "his skin given to a new bone N of 2". NOT tested in the game: all of it.
171. Owner's test of 170 (skinned faces too much, wants something comical and a bar like his own; skin clips into him and sticks up; strips as wide as the cut is long; loose skin to
   be torn off by hand; the theatre's walls take no blood). Waiting for the owner's test (C# only: no shader or map changed):
   - Loose skin (FleshOpen.Drape.cs): begins outside him (as it lay last, else out from the fold along whatever is in the way), one field of his skin a wound (SkinDistance: inside = by how
     often six lines go in and out of him), heights of the floor or table under him (GroundNow). It comes up out of the wound over its edge (it came up THROUGH his skin past the edge: a
     strip of him showed along every fold). Bench TempOpen.Flay / PeelHand with BENCH_BLUE=1: his body blue: no blue on a flap = nothing of him pokes through.
   - As wide as the cut is long (FlowCore.Surgeon.Peel.cs PeelWide): Peel.Edge = the whole cut and those that go on from its ends (or the edge of what is bared, on the side pulled); once the
     gripper has gone 1.2 cm its extent across the pull = the width (1-40 cm); comes loose up to 42 cm.
   - Torn off: pulled at in vain for a while the gripper tears it off and keeps it (mhMode 5); FlowCore.Skin.cs = the player's own hands: loose skin is taken hold of with the game's grab
     (GrabPrefix / VrGrabPrefix offer a small ball, as for organs), more comes loose the way it is pulled, past that or with a jerk it tears off. What came off = a Pelt: SkinCloth.cs (a
     cloth, no Unity types; bench TempOpen.Pelt runs a copy, TempSkinCloth.cs), a TornRim with JawPiece on "CarlFlowPelt"; folds over the floor and over bodies, can be picked up and thrown,
     goes with its body and with the clear-blood key; 12 at most. PeelStrip.Off = only what it bared is left.
   - Face (FleshOpen.Flay.cs FaceParts): no eyes, nose, teeth: his face's muscles and a bar of bone in a groove where the game's own bar is (its "Brow marker", read by FlowCore.FaceBar.cs); his own
     dark bar loses its hold as the skin under it goes, slips and hangs crooked, back when that wound goes.
   - Walls: MaxPlanes 96 -> 800 (the theatre's furniture had used all of them up: status "wall tiles 111 on 96 walls").
   Log (DebugLog) "the strip is N cm wide: the cut is M cm across the way it is pulled", "body N's skin TORN OFF his X by the player / the gripper: ...", "loose skin ... taken hold of with
   the grab", "the grab reached for loose skin but took ...", "the bar on body N's face: ..." / "no bar found"; status (holes part) "loose skin: torn off N (by hand N), pieces of it N (moving
   N), taken hold of N (missed N), in hand N, to be had N; bars slipped off faces N".
   NOT tested in the game: all of it; the grab and the bar only exist there.
172. Four new tools for the surgeon (owner's picks, by hand AND as tiles on the screen; "gruesome results with silly touches"; no cutting laser). Waiting for the owner's test (171 too).
   By hand: tools 8 (cauterizer), 9 (acid), 0 (nitrogen), - (stapler), or the wheel. Tiles: Op Sear / Acid / Frost / Staple / Sew (Op 13-17). Objects "Surgeon iron / acid / frost / stapler" (sgSubs 4-7; MorgueRooms.cs, MorguePanels.cs,
   morgue-signs.ps1). An older maps download: as before (HasTool).
   - Cauterizer (FlowCore.Surgeon.Iron.cs): shuts what bleeds there (CloseRim = our wound or cut end, ramping black; CloseGame = the game's own holes on that part: they have no place, so it goes by part, SearPlace.Iron). Held on it burns him: Brand = place, radius,
     how long; an OpenWound of Kind 9 with Brands through FleshOpen.MakeBurn: red after half a second, pale at 2 s, black and through at 5 s. FleshOpen.FineStage (brands only): the stage asked exactly at each point, 0.9 mm steps, no peeling patches, tapered holes
     (off the 3 mm lattice they were square). By itself it goes round all open wounds; with nothing to close it burns a smiley into him.
   - Acid (FlowCore.Acid.cs, FleshOpen.Melt.cs): drops of the rinse's kind (WaterDrop.Acid, green), each leaves a Melt (rest place, radius, depth) in an OpenWound Kind 8 with Acid: eats on by itself through skin, fat, muscle to bone, slower the deeper, runs down him
     (AcidRuns), fumes; `_TornAcid` = the slime at work; a burnt, blistered edge round it (Brands). The bone is left.
   - Nitrogen (FlowCore.Frost.cs, CarlFlowFrost.shader): Cold per part, K 0..1 (~3 s of spray), rime over his skin (a second renderer for the cut mesh), held stiff; solid = it doesn't bleed, and a hard hit (tools, claw, blows, shots, a fall) shatters it: the game's
     blade above and below, the piece between put away, IceShards.cs = chunks kind 6 (worked out on a thread when it froze), our ends with r.Ice; thaws after ~40 s. Tile: freezes, then taps it.
   - Stapler (FlowCore.Staples.cs): one press, one staple (a mesh on the bone's transform, no collider, 260 at most), snapped onto a cut of ours within 2.6 cm and laid across it: OpenWound.Pins -> FleshOpen.Pins -> Pinch() narrows the gape there; a staple each
     2.6 cm along it = shut (CloseRim, CloseGame). Drawn with a copy of the stapler's own materials, queue 2504, _OffU -40000: the sheet along a cut stands 1-3 mm off him and hid them.
     Sewing: a press on a cut end still on him (EndNear) takes the nearest loose piece within 7 m (PieceFor: his own right one counts 1 m nearer; anybody's fits), moves its whole jointed group there in 0.8 s, cut face to cut face, and holds it with a locked joint
     (breaks at 1700 N / 330 Nm = "It has come off again"), stitches and staples round the seam (Outline off both ends). His own piece goes into heldSlices (the loose-part watcher counts it as joined). Tile SEW: a wrong piece 35 % of the time if there is one.
   Log (DebugLog): "the cauterizer went over body N: ...", "body N's X rinsed with acid", "body N's X frozen solid (...)", "body N's X, frozen solid, SHATTERED by <what>: cut above (...), N pieces of it gone", "body N stapled: N staples", "sewn onto body N: his own left
   forearm on his left thigh (not where it came from) (...)", "what was sewn on body N came off again: ..."; warnings "the stapler: ...", "sewing: ...". Status (hospital part) "cauterizer: ...; acid: ...; frozen parts ...; stapler: ...".
   Benches: TempOpen.Brands, TempOpen.Stapled, TempOpen.Acid (BENCH_ACID=0.9: at work), TempIce.Run; Outline as before. NOT tested in the game: all of it; in no bench: the sprays, the shattering's cuts, the sewn joint, the sounds (HazardSound 42-45).
173. Owner's test of 172 (171's things work): the tool screen's text broken; Toe Tag's light "WAY better than the other maps"; the operating room's lights off; a hammer for what is frozen; something electric that brings him back for a moment. Waiting for the owner's test:
   - Broken text: mk2.png had become 1024 x 2048 and Unity took it in at 512 x 1024: the letters' places were worked out for another height. Now from the picture's own (dpTall); signs over 1024 px: K.Sign(..., size: 2048). Its lines hold 12 letters ("TOOL 12/13", "HR110 BL 52%"). Installed 2026-12-24 01:47.
   - Light on the other five maps, made as Toe Tag's. What was different there: the three oldest drew their baked light through a curve that flattened everything (Convert's curve 0 = light ^ (1 / 10.6)), baked lamps threw hard or no shadows, few weak lamps.
     Now `K.SoftBakes = true` (soft baked shadows), curve / scale 0.74 / 1.0 (gas station, slaughterhouse, factory), 0.76 / 1.0 (subway), 0.63 / 0.85 (building site), lamps with their own colours and pools of light, the site's strings of lamps really light its floors.
     Try others with BENCH_CURVE / BENCH_SCALE (MapKit.Env). Before: dist\handoff\old-light-172 (editor files and bundles).
   - Glows round lamps: MapAir.shader, K.Air(key, colour, cone), MB.Halo / MB.Shaft (in a tube's own "on" mesh, so a failing tube's glow goes with it). A falloff steeper than about g^2 lies inside the lamp itself: unseen.
   - Room lights (FlowCore.Hospital.Lights.cs): a switch by the door ("Touch Theatre lights"), LIGHTS on the touch screen, L while the surgeon is driven. Off = copies of the room's materials with `_MapBoost`, `_ProbeGain`, `_Ambient` turned down (light that is baked in can't be switched),
     its light probes from a second set in the bundle ("ProbesDark": MapBake.DarkProbes), "Theatre dark" (4 small live lamps: the screen's glow, the X-ray boxes', the table's, the door's); the surgical lamp stays on. ReflectionProbe.intensity is stripped: the engine's own function (ProbeLight). The room is "Theatre up" in "Cells". Bench: Morgue.Run's pictures dark_*.
   - Hammer (tool `=`; FlowCore.Surgeon.Shock.cs): "Surgeon hammer" with a hinged child "Surgeon hammer head"; shatters what is frozen solid; FREEZE + SMASH uses it.
   - Defibrillator (tool `[`, RESTART HEART): 0.95 s to charge. A dead one: works at 60 % / 85 % / surely on the 1st / 2nd / 3rd try, brings him back for 26 s (WakeUp: clears `Dead` and what he died of; `Motor.SetState(Downed)`), then his heart stops again unless he gets KEEP HIM ALIVE. Not without heart, brain or head. Three shocks in a row stop a living heart. The monitor beeps, one long tone as he dies.
   Log (DebugLog) "body N BROUGHT BACK by the defibrillator for 26 s: before ...; now ...", "body N shocked, nothing (yet) ...", "body N's heart stopped again: why", "the operating room's lights OFF: N things of it, N materials; light probes ..."; warnings "the defibrillator can't bring him back", "the operating room's lights: ...";
   status (hospital) "hammer: blows N; defibrillator: shocks N, brought back N, lost again N, hearts stopped N", "operating room's lights off / on (switched Nx, ...)". NOT tested in the game: all of it but the shapes and the light.
174. Owner's test of 173 (lighting "excellent"). Waiting for the owner's test:
   - Slaughterhouse: the OFFICE is the room they meant: two rooms now (foreman's desk by the window; past a partition a break room: lockers and bench, table, kitchen counter, aprons). The cold room was redone first by mistake and
     KEPT (owner: "does look good"): carcasses in two rows along the east wall, one rail of 5 empty hooks, low (tip ~1.74 m) and 1.25 m apart, under the lamp. CARL in the office stands at (9.6, 16.9).
   - Hooks: the joint broke in the very step he was caught (6000 N; the log: "off the hook after 0 s"). It never breaks now; his speed is taken out as he is caught; he comes off when grabbed and pulled > 2.5 m from the hook
     for 0.45 s (TornOffHook: torn open there).
   - Dark corners: that map's light probes were lifted too much (SaveLightProbes 0.8 / 0.35 / 0.004 -> 0.6 / 0.10 / 0.0006), GoreAir (0.10, 0.80) there. White patch: light leaking at the inner walls' ends (they run into the outer walls
     now); pale smudge = the dirt decals' flat light. Lesson: inner walls must run INTO outer ones.
   - Night Shift: FlowCore.Remains.cs = what machines leave of him: lumps to 5 cm (Throw's `most`), bone, organs (SqueezeOrgans, 3 a body). Shredder: a part is drawn all the way down before it is gone (Chew), half its torn limbs are
     thrown back out (SpitOut, left alone 40 s); crusher: parts fall through into the bin, flattened, instead of being put away (MillThrough, 26 at most). Fan: its blades turn back what they haven't cut (parts flew through between
     two hits and were erased), ~45 hits a body (bench TempMachines; was 1-3 in the log), torn open at each. Flicker there slower (OurMaps.FlickerFrame `slow`).
   - The maps' machines hurt the PLAYER (FlowCore.PlayerHarm.cs; [Interaction] HazardsHurtYou, on; menu "Map hazards hurt you"): only while the game's own player injuries are on (LabPlayer.PlayerHarm923), not as a network client; with the
     game's own Stab / Heat / Ignite / MachineCrush / Kill on the player's body, none of our gore. PlParts, not PartsNow: PartsNow hands out ONE shared list (a call inside a loop over it breaks the loop), and leaves out parts with collisions
     off; a switched-off collider's ClosestPoint gives back the place asked for.
   - Melee: cuts each their own shape (own Random per cut: bow, width, bites), longer and deeper by the swing (FoldChops, SwingDeep, GashGape). "Neon red outline" = the same even band of blood round every cut: now uv.y of the sheet is worked
     out per place (FleshOpen.Gash.cs: wells here and there, runs downwards; slopes near 1, else saw teeth); axes use shader 3.6 too. An axe's 2nd / blade's 4th blow on a line = hacked (look 2: tags, strings); 3rd / 5th on = HackLoose:
     a piece comes out, a torn hole that grows. Spray along the swing (swingDir), 9 pulses.
   - Blunt (FlowCore.Bruises.cs): bruises (8 a body; livor material, _Bru0-7 / _BruKA / _BruKB; not on the game's cut mesh), skin splitting (SiteGash "a blunt blow"), a limb beaten on bursts with its bone out (PressBursts).
   Log (DebugLog): "body N HUNG ON A HOOK ...", "a piece HACKED OUT of him", "his skin SPLIT OPEN by a blunt blow", "beaten OPEN, its bone broken out", "the player hurt: ..."; status "machines hurt the player: yes / not now (why), N
   times", "what machines leave of him: ...", (gash part) "pieces hacked out N, split by blunt blows N, bones broken through by them N, bruises N".
   Benches: TempOpen.Gash (hits in it), TempGore.Hang (bruises), TempMachines (fan, shredder). NOT tested in the game: all of it. NEXT: the "more issues" the owner still has to list.
175. Intestines of our own (owner: "have our own intestines that can be pulled out"; out "by the wound": a heap out of big openings, a long rope when pulled). [Interaction] Intestines 1 (0 = the game's own, up to 3), menu "Our own
   intestines". Waiting for the owner's test:
   - GutRope.cs (no Unity types; bench copy Editor\TempGutRope.cs): a rope of points 2 cm apart, both ends going back into the wound, paid out of a store (5.2 m in all, the last metre is the large one); a membrane gathers it into a heap (Webs) and hangs it at the
     wound (Roots); 120 steps a second, sleeps at rest. Pulled (Yield) it gives; its store used up, the end tears off (the upper one brings his stomach). Skin() = its mesh. Look = CarlFlowGut.shader (CARLFLOW_ROPE in CarlFlowOrganBody.cginc; uv2, no uv of four parts).
   - BodyShape.cs: his skin as columns, one a bone (fitted once from the whole body's skin, FlowCore.Limbs.cs ReadBodySkin), posed by his bones; Near() = the skin nearest to a point, also from inside. LESSON: his colliders stick out past his skin, a wound's mouth lies INSIDE them and rays
     from in there meet nothing: the heap sank into him. Use BodyNow3 for soft things that lie on him.
   - FlowCore.Bowels.cs: LookForBellies (our holes and deep cuts in his belly: from ~7 cm across they fall out by themselves, smaller ones only when reached into; on his back a mound, lying on the wound nothing); BowelsAtCut (cut in two: hung between the halves); taken hold of by the grab, a VR hand (as
     loose skin) or the surgeon's gripper (mhMode 6); shot through, blown, kicked, mopped, rinsed; drips, streaks, slaps; gone with its body and with the clear-blood key; 8 at once.
   - The game's own never begin: prefixes on HumanoidGut1040.Offer / Expose (return null; ours come out at the place it named if no hole of ours is there within 0.9 s) and TakeAlong / TakeNear (nothing to grab). CARL Strength's own Expose call gets ours the same way.
   Log (DebugLog) "body N: HIS INTESTINES COME OUT (...)", "... taken hold of with the grab / the gripper / a VR hand, N m out", "the grab reached for his intestines but took ...", "the upper / lower end torn off in him", "intestines shot through / pulled apart / blown apart", "his skin as his intestines lie on it, by
   bone: ..."; status (after the organs) "intestines N (N m lying or hanging out, ...; the game's own refused N, hooks 4 of 4)".
   Benches: TempGut.Run (BENCH_ONLY=spill,close,small,pull,torn,lying,two; BENCH_SHOTS=0 = no pictures), TempOpen.Gutted (out of our holes). NOT tested in the game: all of it; in no bench: the grab, the gripper, the blood, the game's own being refused.
176. Owner's test of 175 + a rush for release (Christmas): intestines, player damage, acid, dark wounds with red outlines in the theatre, axes on heads, lag and delay when cutting, the game's gore now and then, doors, rooms. Waiting for the owner's test:
   - Dark wounds: what draws after queue 2500 gets no lamp passes of Unity's worth having (pits, hollows): CARLFLOW_STILL in CarlFlowPit / CarlFlowHollow: the lamps' light comes from FlowCore.Lamps.cs (LightHoles, TornRim.Lit). Red outlines = the seam sheets' lamp pass
     adding light where the sheet is see-through (UNITY_PASS_FORWARDADD in CarlFlowTorn.cginc: UNITY_LIGHT_FUNCTION_APPLY_INDIRECT is ALWAYS defined, never branch on it alone). Bench: BENCH_LAMP=1.5 on any TempOpen method = the theatre's lamp.
   - Player damage (FlowCore.PlayerHarm.cs): it only works while the game's own "Player injuries" are on (`PlayerInjuries926.On || LabPlayer.PlayerHarm923`; only the second was read before); with them off a note says so (once per 90 s).
   - Cutting: il2cpp array indexers were the lag (ReadV3 / ReadV2 / ReadBoneW / ReadTris in FlowCore.Limbs.Hide.cs read whole arrays at once); cuts are seen as the game builds its cut mesh (EndsOnBuilt, from OnCutDrawn), a blade's cut ends are waited for in that frame (<= 30 ms, EndsWaitMs);
     every fluid pass is drawn once at level start (WarmSim: the first blood cost 1.3 s). Status "gore work: <what> N ms in Nx (longest N)".
   - The game's gore: the flat face of a head cut by a blade is ours (FlowCore.Organs.HeadFace.cs, SlotCut Kind 4: scalp, skull ring, meat); its torn skin (TornTissue1050) is hidden as it is drawn anew (postfix on its LateUpdate).
   - Intestines: darker (their colours in CARLFLOW_ROPE, CarlFlowOrganBody.cginc: they were salmon pink; compare with TempGut.Run BENCH_ONLY=close), tougher (GutRope: ends tear only once the store is used up), and they leave blood where they go (BowelTrail in FlowCore.Bowels.cs: stains, streaks, prints).
   - Acid: bone dissolves too, slower (BoneHolds, PastBone in FleshOpen.Melt.cs); eaten through (EatenThrough in FlowCore.Acid.cs): limbs off, head off at the neck, his trunk in two; the screen's ACID goes over each place twice.
   - Axes on heads (FlowCore.Heads.Axe.cs): SkullChops (axe 1, longsword .6, machete .55, katana .35, knife .1): the 2nd blow hacks the skull open there, about the 4th cleaves it (60 % split in two along the blade, else that side comes off), then it is hacked down farther.
   - Throat slit (FlowCore.Throat.cs): a blade's gash across the front or side of his neck while he lives: jets with every heartbeat from both ends of it, a red mist and gurgle as he breathes through it; his windpipe counts as open for our choking. Ends when he is dead, or it is burnt / stapled shut.
   - Hospital doors (FlowCore.Hospital.Doors.cs; editor Morgue.cs Doors): 24 leaves, "Door leaf N" (its origin its hinge) + "Door open N"; the map is baked with them shut; they swing open for the player and for anybody moving at them, stay open while somebody lies in them. The operating room's own door and window frames are "Frames theatre" (go dark with its lights). New: doors
     between theatre and ICU, mortuary and crematory. Never a wall for the fluid; the player passes through them.
   - Gas station: back rooms (editor GasStationBack.cs, z 23.5..29.5): stock room, manager's nook, restroom, walk-in cooler; the lot goes on to z 32, its 7th CARL stands in the stock room (2.9, .2, 27.7), Token moved behind the new part (1.3, 0.84, 30.08).
   - Night Shift: the side bay's rooms made anew (editor FactoryRooms.cs, Factory is partial): break room + changing room with showers, shop with lathe, hoist and tool crib, electrical room with two rows of switchgear and a fenced transformer, control room with a wall of lamps, relays, cameras and an office. Clocks: Poly Haven's wall_clock draws only its shadow (a dark blot): use Factory.Clock (also in the subway now).
     Checks: TempRooms.Run (gas station, Night Shift), TempMorgue.Run (walks with the door leaves let through; what each leaf would swing into: nothing).
   Log (DebugLog) "body N's THROAT SLIT with ...", "body N's head chopped at with X (J, blow N ...): N% of coming apart -> ...", "body N: ACID ATE THROUGH HIM: ...", "body N's head cut by a blade: the flat face on 'X' drawn by us", "the hospital's doors: N doorways, N leaves"; status "throats slit N",
   "axes and heavy blades on heads: blows N, skulls hacked open N, heads cleft N", "blood left where they went N m", "doors: N doorways, N open". Before the map changes: dist\handoff\old-maps-175. Installed 2026-12-24 05:24. NOT tested in the game: all of it.
177. Owner's test of 176 (all of it works but axes on heads): cut limbs and halves hollow, crushing janky, map bugs, brain bits unshaded, gore flickering in the hospital, the train station's and the gas station's rooms redone. Waiting for the owner's test:
   - Hollow (SkinBack.cs, FlowCore.Limbs.Back.cs): behind a cut end the game's skin has gaps one saw in through (its corner points posed, drawn flat between them). A layer of his own skin is laid just inside it behind every end of ours. Cut in two: both ends are always made from his own
     skin cut across at that plane, never from the game's faces (they differed from side to side). Bench TempBack.Run.
   - Earlier wounds stay when his head breaks (FlowCore.Heads.Holes.cs: OnWhatStands, HeadTrimNow): they are trimmed to what is left. Axes on heads (FlowCore.Heads.Axe.cs): either one cleft that opens wider with each blow till the head falls in two (CleftAt, CleftFold; bench TempOpen.Gash with
     BENCH_CLEFT=1), or smashed open, more off with every blow. Blood beside cuts is measured from the cut's segments, not its corner points (saw teeth).
   - Crushing (FlowCore.Pressed.cs rewritten): what of ours lies on a pressed part goes on being pressed with it every ~45 ms (table of the share of his radius left, 100 rows x 16 ways: PressTable, WarpPart), instead of being made anew every 0.8 s; holes are only made anew when their dent is > 3.5 cm deeper.
     Rollers, the crane's load and the lift flatten little by little (Flat, FlattenUnder's share). The lift's hold no longer overshoots. Skin drawn > 15 cm and > 3x its size is taken out while he is crushed. Bench TempMachines (joints open < 2 cm in the rollers: they weren't the cause).
   - Hospital flicker (FlowCore.Lamps.cs): the surgeon's moving arm counted as a wall before its lamp, and a wound made anew (acid, growing cuts) began dark. Only big still things block a lamp; Lit / LitTo eased and carried over (TakeProbeSlot).
   - Brain blobs shaded (jelly in CarlFlowOrganBody.cginc).
   - Maps: models drew only where their picture's alpha was set: extinguishers, till, clocks (MapKit: cut out only by a model's own mask). White squares outside at the gas station = the reflection probe's box ended there. Gas station's main room = GasStationMart.cs; station rooms = SubwayRooms.cs.
     `SanguineMaps.MapHoles.Run` finds places one sees out through; run it after map changes.
   Log (DebugLog) "his own skin laid under the game's behind our end on '...'", "body N's ... goes on with the press", "head chopped at with ...: split / smashed, N%"; status (limbs) "his own skin laid behind cut ends N", "of them through his trunk N (both ends from his own skin N)", (press) "our gore going on
   with the press: Nx", (heads) "axes and heavy blades on heads: ... heads cleft N, smashed open N (and farther Nx)", (lamps) "past small or moving things Nx". NOT tested in the game: all of it.
178. Map "Slay Bells", a small ski town on a snowy night (owner's last map idea; picked: a town AND a lodge, night with soft snowfall, large, half indoors, cosy; wood chipper + snow blower, ski lift, frozen pond,
   groomer; Santa hats to find, exploding presents, fireplaces, falling icicles, snow that takes marks). The place and its hazards in one go. Waiting for the owner's test:
   - Editor: Snow.cs (run, materials, ground Hgt(), doors, lamps, cells), SnowTown.cs (street, four shops, square), SnowLodge.cs, SnowWild.cs (pond, lift, yard, cabin, woods), MapTexSnow.cs (16 textures made in code), shaders MapSnow (ground, tracks),
     MapSnowfall, MapFairy (strings of lights); signs tools/maps/snow-signs.ps1, all of it fetch-snow.ps1. Bench SanguineMaps.Snow.Run (~2 min with the bake; BENCH_NOBAKE=1 / BENCH_ONLY). Start (0, .08, -13.4) facing +z; street z -20..2, square to z 17, lodge
     z 17.4..38.3 on two floors, pond (-25, 11.5), cabin (-27, -12), yard x 16..37 z -22..0, hill and lift behind it (x 28, z 3..35). Token rides chair 8 of the lift.
   - Doors with a pane have a real opening (Leaf): a face behind the pane bakes black and that runs out beside it. Snow on a ledge needs the ledge.
   - Lamps (GasStationMap.cs; OurMap.LampNear, LampsBySight, only this map): the rooms look into one another through their windows, so nearly all its lamps burned everywhere (30 ms in the bench). Now a lamp is out while none of 96 places it lights can be seen from the
     eye (SeeLamps; glass, doors and bodies are seen through), rooms' lamps past their reach - 1 m, fading both ways: 14 at the start, 12 in the lodge. What wanders (hats, groomer, blower, chairs) belongs to no room (Wanders).
   - Snow is a kind of floor (CarlFlowSoak kind 8, OurMap.SoakElse: everywhere outside the houses): blood soaks in, bright red with pink edges. Tracks (FlowCore.Snow.Tracks.cs, CarlFlowSnowStamp.shader): one 4096 R8 texture over the map (_CFSnowTex / _CFSnowRect / _CFSnowOn), stamps =
     round, sole, cleats, lane; feet, bodies, machines, warm blood (MeltIn); the snowfall fills them in.
   - Game side (FlowCore.Snow.cs = setup, boxes, fires; [Interaction] MapSnow, SnowHazards, SnowTracks): .Eater.cs (chipper; the blower goes after whoever is within 6.5 m), .Lift.cs (runs from the start, three speeds; seats whoever is in a chair's way, else hangs him by a part; the wheel
     crushes and tears), .Pond.cs (49 plates: weight, falls, shots, blasts, hammers and axes; under the ice he chills through, drowns after 11 s; freezes over after 50 s; the player is put back on the shore), .Groomer.cs (its way round the town, two speeds; blade,
     tracks, tiller), .Festive.cs (hats: picked up with the grab and let go over a head, taken off the same way; presents: opened with the grab, shot, blown or fallen on: 36 % bomb, else hat, jelly brains, snow, leftovers, nothing; icicles: shot, shaken by blasts or by
     themselves every 28-73 s, stab CARLs and the player, grow back).
   Log "map 'Slay Bells' (ski town) added ...", "the ski town's hazards ready: ...", (DebugLog) "body N's X INTO THE WOOD CHIPPER / SNOW BLOWER (...)", "body N TAKEN UP BY THE SKI LIFT, sitting" / "CAUGHT BY THE SKI LIFT by his X" / "'s X goes BETWEEN THE CABLE AND THE WHEEL",
   "the pond's ice BROKE at ... (why; N kg on it)", "body N DROWNED in the frozen pond", "body N goes UNDER THE GROOMER", "Present N opened (by): what", "body N wears a Santa hat now", "an icicle came down into body N's X"; status "ski town: ..." and (map part) "rooms drawn N of
   M (... lamps out N of M, N of them as nothing they light is in sight)".
   Benches: TempSnow.Run (21 walks; the two stops are my way running into a pole and a chair), TempSnowMachines.Run (ragdoll; machine code copied: change both), TempSnowTracks.Run (tracks and blood in the snow; _CFSoakK.x must be >= 1 or the snow kind is off), TempView with
   BENCH_MAP=Snow, TempBright (gore against skin as in the hospital). NOT in them: the game's blade, gore, grab, sounds, fires, presents, hats, icicles.
179. "Slay Bells" made much larger (owner: "an actual mountain on the map, with the cabin on top", "more like a small town with a mountain", a cold blueish morning, a fuller hall, a real control for the chipper and more gore out of it, ice that
   breaks more than once; picked: the big lodge on the summit, a long steep slope, blue morning with golden sun on top, avalanche + sled run + giant snowball). Before: dist\handoff\old-snow-178. Waiting for the owner's test:
   - Place (Snow.cs doc comment = the layout): the town at the foot (street, square, lane with cottages and a chapel, town hall, general store: SnowTown2.cs), the piste z 30..113.5 up to 44 m (SnowMountain.cs: ProfY / PisteX / PisteW / MountH; it lies in a trough, its
     ground is slippery "Slope i,k" meshes, the town's are "Ground i,k"), the lodge drawn at its old place and put 104 m on and 44 m up (`place`), its hall filled (SnowHall.cs), sled run west of the piste, the lift 267 m of cable, 22 chairs. LightCurve .78; the sun is baked only.
   - Speed: rooms of houses > 55 m off aren't drawn, a glow in their windows is ("Far windows <house>", OurMap.CellFar, FindFar / FarOff); pines within 40 m are real, the others pictures ("Pines N" / "Far pines N", OurMap.PineNear). In TempView (editor, 2560x1440, 4x
     MSAA): start 6.6 ms (was 14.2 before the lamps were baked), square 4.7, half way up 5, summit looking down 5.6, the hall 5.2, the hall looking out 12.4 (the dearest). Outdoor lamps are baked but for the yard's, the lift's, the pond's and the trees' for sale: each live one draws all it reaches again.
   - MapBake.MendBlack: faces the GPU lightmapper left (nearly) black get the mean of the lit ones round them that face the same way (log "faces the baker left black mended").
   - Falling (FlowCore.Snow.Slope.cs): whoever lies on the slope (pelvis < 0.55 m over it) goes down it, <= 14.5 m/s, tumbling, with a furrow, snow thrown up, a red streak if he was hurt; trees and rocks = our fall gore. `SlopeAt` = the snow's height (rays, only Ground / Slope).
   - Sleds (.Snow.Sled.cs): lever = the nearest CARL within 5.5 m sits down on the waiting toboggan and is let go; nobody near: stand on it, it leaves after 3 s with you. Kinematic along "Sled way N", up its banks, over the jump onto the pond (13 m/s); runs over who lies in the way.
   - Giant snowball (.Snow.Ball.cs): lever; kinematic, r 0.64 -> 2.25 m, steers a little to who is before it; parts it rolls over stick to it (velocity-driven, no collisions) and are pressed each time they come under; bursts on the town's tree; a new one after 26 s.
   - Avalanche (.Snow.Avalanche.cs): the siren's lever, or an explosion above y 20 / z 78. A front down the piste (<= 17 m/s, 25 m long) with 46 rolling lumps; carries CARLs and the player; heaps at the foot, some CARLs under them (suffocate after 16 s); gone after ~55 s.
   - The player is hurt by ball and avalanche only while the game's own player injuries are on (SnowOnPlayer); he is knocked aside / carried in any case.
   - Chipper: engine panel + feed bar instead of the yellow box (ControlsSnow.cs), far more blood, chunks and strings out of its chute (StepEaterOut). Ice: "Collection was modified" (PartsNow is one shared list) had switched the pond off after the first hole:
     PartsOwn hands out a list of one's own; each hazard of this map now runs in a try of its own (SnTry), so an error in one stops only that one for a moment.
   - Snow shape (MapSnow `_Relief`): the baked light knew nothing of what is pressed in later, so by day tracks and grain didn't show at all: what leans towards the bright half of the sky now gets more of it, the bottom of a track less. Bench TempSnowTracks.Run.
   - `foreach .. in PartsNow(` is gone from all machine files (claw, frost, hospital, crane, slaughterhouse, staples, subway, surgeon): PartsOwn there too. Use PartsOwn in any loop that calls something else.
   Log "the ski town's hazards ready: ...; giant snowball found, sled run found (N m, 4 sleds), slope 44 m high, avalanche ready (4 kinds of lumps, 3 heaps)", (DebugLog) "body N goes DOWN THE MOUNTAIN", "body N put on sled N", "body N OVER THE JUMP at V m/s", "body N PICKED UP BY THE GIANT
   SNOWBALL", "the giant snowball BURST at ...", "the AVALANCHE set off by ...", "body N SWEPT AWAY / BURIED BY THE AVALANCHE", "the pond's ice BROKE at ..."; status "ski town: ...; down the slope N (...); sleds ...; snowball ...; avalanche ...", (map part) "houses too far off for their rooms N of M; pines near N of M".
   Benches: TempSnowHill.Run (ragdoll: slope, sled, ball, avalanche; machine code copied: change both), TempSnow.Run (walks, places, the hall from above), TempSnowMachines.Run (lift), TempView with BENCH_MAP=Snow. NOT in them: the game's gore, grab, sounds (HazardSound 51-54, not heard).
180. Owner's test of 179 (two pictures as the look wanted: a yellow street lamp on royal blue snow, a snowy street in blue dusk): the town brighter with light getting through in places, bluer shade and sky, the sun to light the town
   from where it is seen; footprints in the player's rhythm, paws with the cat mods; black flicker on the sled. Before: dist\handoff\old-snow-179. Waiting for the owner's test:
   - Why the town was all blue: a hidden ridge (bake only) kept the sun off it. Gone: real houses and trees throw the shade now, the sun (`ToSun`, low over the end of the street, as painted) comes in between them; `Beam(x, z)` = a valley clear of most pines towards it.
     The sky as it is BAKED is a blue of its own (BlueSky: with the glow round the sun in it the shade came out mauve), the painted one is bluer, gold only near the sun.
   - (Gone again in 181:) Colours: `MapKit.Grade` (Snow.Twilight) = what baked light becomes on surfaces and in the light probes: where blue leads a clear blue, where sun or lamp leads gold, in between neutral; bright light eased down so that it keeps its colour. The snow's own tint was
     dark blue-grey (gold on it read as sand): 1.26, 1.24, 1.26 now. Try others WITHOUT baking: TempGrade.Run (git-excluded; grades the last bake's raw light, ~40 s). Rooms: lamplight x1.14. The yard's, lift's and pond's live lamps are yellow and weaker now.
   - Things that aren't baked get the low sun too (SunOnThings: rays to it, material copies "_sunN", `_AmbSun` / `_AmbToSun` in MapLitBody.cginc; 0 on the other maps). Quick look without a bake: BENCH_NOBAKE=1 BENCH_LIVE=1; another sun: BENCH_SUN="x y z".
   - Sled: 31 places along its run had nearly black light probes (inside the banks). Probes every other metre of the run and along the jump, and SaveLightProbes(openLeast: 0.5) = a probe darker than half its neighbours' middle one gets theirs. Check: TempSledLight.Run
     (the whole piste, summit and town too: 0 dark; a place outside the probes, as the pond's bottom, gets the map's flat ambient light, so a bench has to set that first or it reads as black).
   - Footprints (FlowCore.Snow.Tracks.cs PlayersFeet): one for each step the GAME counts (`LabPlayer.StepsTaken`, what one hears: 1.45-2.8 a second by speed; `StepLandings` = both feet). Was one each 0.38 m.
   - Paws (UsePaws, FlowCore.Prints.cs; blood prints too): Silly Cat, or CARL Player Models wearing a model with a tail or paws in its skeleton (names in the .glb / .vrm: ModelHasPaws; Chester yes, Token and the test figure no). In the snow = 7 round stamps (PressPaw; as TempSnowTracks draws).
   Log "the player model worn, 'X', has a tail or paws: its footprints are paws" / "has neither tail nor paws"; status "ski town: ... pressed into the snow N (in all M; your steps S, P of them paws)". NOT tested in the game: all of it.
181. Owner's test of 180: the light of an earlier try ("tw3", dist\handoff\tools\tw3) was best, the summit a little golder; soft snow as an experiment; floating ornaments, fires that do nothing, black pond water, snow
   too absorbent, bad blood on benches and torn blood round them. Before: dist\handoff\old-snow-180. Waiting for the owner's test:
   - Light: 180's grading is gone again (Twilight, BlueSky, the whiter snow, yellower lamps): curve .95, SunCol (1, .55, .17), SunK 2, the painted sky as it is baked. Only new: MapSnow `_HighTint` / `_HighY` (20..40 m up, sunlit snow a little golder).
     `MapKit.Grade` and SaveLightProbes(openLeast) are still there.
   - Soft snow (FlowCore.Snow.Deep.cs, CarlFlowSnowDeep.cginc; [Interaction] DeepSnow, menu "Soft snow (ski town)"): two layers. The surface ("Ground i,k" / "Slope i,k") is what rays, blood and loose things meet;
     its `excludeLayers` lets the body and player layers through to "Hard snow ..." under it (4.5 cm down where trodden, 15-31 cm off the paths; none by houses, pond, sled run: Snow.Deep). dist/maps/sanguine_snow.deep = height
     and depth every 25 cm (goes with the maps download; without it the snow stays solid). Parts in it are braked and carried (SinkBodies), pressed in as deep as they really are; the player wades slower and leaves a furrow;
     blasts make craters, bullets holes. MapSnow is tessellated within 24 m and goes down where _CFSnowTex is pressed, x its depth (vertex alpha); blood and old stains go down with it (CarlFlowSurface / Stain vert).
     SnowFloor(p) = where something lying there really lies (chunks, organs); OntoSnow = blood given down in it goes on the surface.
   - Blood: only the ground itself soaks as snow (OnTheSnow by height), at 0.4 the strength (FlowCore.Soak.cs). A later patch leaves floors an earlier one has (LeaveFloors: two patches over one floor fought: torn blood by benches
     and in the hospital's office); blood on something over a scanned floor stays on it (FloorBelow, keptUp).
   - Fires: the game's `FireSource.Box` shows nothing in a hearth, and it had our flames switched off. Now MapFlame.shader (Snow.Flames), always burning; StepSnowFires burns who is in it (Heat, Ignite after 0.6 s), SnowHeats boils blood.
   - Ornaments and lights hang on the branches the pine really has (Pine -> Tips, Trim); every string of lights has a wire, its ends led on to what is near (NailWires, after the houses are put in their places). Water = MapGlass, tinted.
   - Doors (ski town, hospital; owner: they opened towards whoever came and he got stuck): SwingFrom / OtherWay (FlowCore.Hospital.Doors.cs): away from whoever comes where there is room (>= 65 degrees) on that side, else the map's own way;
     leaves also leave out the player's layers (ignored pairs are forgotten when a collider is switched off and on). Log "... N of them have room to swing either way", status "swung to the other side ... N leaves". Bench TempDoors.Run.
   - MRI (owner: hard to get it to do any damage; the log had one blow, 81 J into a foot; FlowCore.Hospital.Magnet.cs): it hauls whoever is in its room to the bore too (HaulIn), its steel goes for a part of him on its way (Steel.Aim), every ~4 s it
     surges (all thrown back out through him, then drawn in again), blows are fall gore (PartLands, 1700 J = as from 20 m; also a shot oxygen bottle's), knives are torn out of him and fly again, also dropped ones. Log "an oxygen bottle flew into body N's X
     at V m/s: J, hardness N%", "the magnet tore a knife out of body N's X"; status "magnet ...: in its room N, hauled N, surges N, blows ...". Bench TempHospital.Run BENCH_ONLY=magnet.
   - Pond's bed: an even light by depth in MapSnow (baked under the ice it was black, mended in squares). TempPond.Pack = the map packed again from what is built and baked, ~35 s (only a shader changed).
   Log "the ski town's snow gives way (N pieces, up to N cm deep, lets layers 0x.. through)" / "stays solid: why", (DebugLog) "body N's X caught fire in a hearth"; status (ski town) "snow gives way ...: parts in it N (deepest N cm),
   plunged into N, craters N, bullet holes N, you waded N m, blood lifted onto it N", "fires N (parts burnt in them N, caught fire N)", (tiles) "floors left to the patch that had them first N cells, blood kept on what stands above a floor N".
   Benches: TempSnowDeep.Run (ragdoll and player in it: SinkBodies copied, change both), TempSnowTracks (BENCH_DEEP=1: blood on deep snow). NOT tested in the game: all of it; a CARL's own balance finds the floor by rays (= the surface).
182. Lag from gore and blood (owner: "Shooting his head makes the game get quite laggy, ... spend as much time as you need"), and his list after 181. Before: dist\handoff\old-fast-181. Waiting for the owner's test:
   - Why: every call into the game or Unity goes through il2cpp_runtime_invoke with boxed results. Plugin\Fast.cs holds direct replacements ([For("Namespace.Type::member")]: raw fields, method pointers, engine icalls); tools\fastcalls (Mono.Cecil,
     the FastCalls target after the build; `-p:FastCalls=false` leaves it out) rewrites every call in the DLL that has one. New code needs nothing special; a hot call that is slow gets a [For] of its own. Checked once at start (Fast.SelfTest); what differs stays off. [Quality] DirectCalls (restart) switches them off; fast-check.tmp beside the DLL (gone after 90 s of a level) does so by itself once the game ended early twice in a row.
     GameWounds.cs reads his wounds raw; Early.cs makes our own methods ready on a thread as the game loads; HoldDent no longer runs for wounds that only looked "put back" (it was 362 ms of every 5 s).
   - Drawing: StepLean (FlowCore.Lag.cs) times each extra twice before leaving it out; at most 2 torn pieces within 3 m throw shadows. The hospital has LampsBySight as the ski town (TempView: lobby 20 -> 13.5 ms, mostly a third to a half off elsewhere). Frustum culling: Unity does it
     already, and rooms / houses that can't be seen aren't drawn (161, 179).
   - Blood dripping from mid air: the game puts landings off when very many drops land at once (`Drop.Held` != 0): one that had hit him waited there for ever once he had fallen. FreeHeldDrops (FlowCore.Drops.cs).
   - Ski town: lights go with the mesh they hang on (MB.Turned, `inTo`, TurnBulbs); the last heaps of old snow (lane ends, tree, cars, yard, moguls) are the ground itself (Lumps, LumpAt in Hgt): soft like the rest. Chapel with an interior (SnowChapel.cs; a CARL at its
     lectern, a coffin, stained glass) and a new roof and spire. TempLights.Run lists lights with nothing near them and old snow: run it after changes there.
   - Groomer by hand (FlowCore.Snow.Groomer.Drive.cs): the left stick of its remote (DRIVE IT); W S A D, Shift, V (behind, cab, above), left button horn, X. Goes anywhere on the snow, up the piste too; stops at houses and trees; the pond's ice breaks before it. Its right stick (ROUNDS)
     sends it back the way it came and on its round, again = faster.
   - Snow sounds (HazardSound 55-59; SnowSounds 1, menu "Snow sounds"): a crunch for each step the game counts, wading, CARLs dropping in it. The game's own hard-floor steps are 60 dB down there (prefix on LabPlayer.StepPlay, extraDb; LabEffects.PlayLand988 skipped).
   - Burnt, crushed and caved skin showed his ~1000 flat triangles: normals came from finite differences over them. The game draws the same flat triangles but shades across them (read from its domain shader), so ours is his smooth normal + only what the dent / blister tilts it (Dented in
     FleshOpen.Cave.cs, Nf in FleshOpen.Burn.cs). Never take a normal from differences of Drawn / Skin alone. Bench TempOpen.Burn with BENCH_COARSE=1.
   Log "direct calls into the game: N kinds checked ...", "the ski town's hazards ready: ... groomer found", (DebugLog) "the groomer taken over by hand"; status "direct calls save ...", "by function ...", "frames with over 8 ms of ours", "own code made ready beforehand", "slow frames: ... each timed twice",
   "the game's drops waiting to land at most N, left hanging and let go N", (ski town) "groomer ... (driven Nx, N m by hand in all ...)", "heard: steps N, wading N, the game's own steps kept silent on it N (hooks 2 of 2)", (hospital) "lamps out N of M, N of them as nothing they light is in sight".
   Benches: TempFast.Run, TempLights.Run, TempGroomer.Run (drives it about the baked town, maps where it gets to: street, square, lane, yard, piste; the plugin's code copied, change both), TempView.Run (also with only lamps whose light can be seen). Installed 2026-12-24 19:29.
   NOT tested in the game: all of it; the sounds only measured, not heard.
183. Owner's test of 182 (better; "the sounds are good, just a little too wet", wading too loud, snow should move, not all snow is soft, still a bit laggy, machines by hand in VR, chainsaw gore "has those shapes from earlier and is quite buggy"). Before: dist\handoff\old-snow-182. New shader bundle. Installed 2026-12-24 20:21. Waiting for the owner's test:
   - Blades in VR: everything asked `player.MeleeRigNow`, which is empty there (the weapon is with the hand), so every cut in VR kept the game's gore. `MeleeInHand()` / `GunInHand()` (FlowCore.Crush.cs) look at `VrHands[i].Item` too: use them, never MeleeRigNow / CurrentWeapon.
   - Chainsaw (FlowCore.Chainsaw.cs): its gash was one straight line fitted anew at every look (7, 20, 14, 26 cm: it jumped). Now SawLine = all lip points of that slot laid flat round him, a path that bends as the slot does and only grows; drawn as a sawn Stroke (Look 2), as wide as the slot (so its blocky
     edges are covered). Cut right through: torn ends (CleanCut `saw`), not flat ones. The game still does the slicing itself.
   - Machines by hand in VR (FlowCore.Drive.Vr.cs): hook on LabPlayer.VrPlayInput holds walking and hands off; the machine gives the place and the way ahead (level, never tilted, no gliding), the headset does the rest. Controllers stand in for keys (PadKey; asked by KeyIsHeld / KeyPressed / MouseMove). Groomer from its seat or behind,
     crane from where one stands or round the load, surgeon from beside the table. Help and all our notes on a board (TextMesh) before one: IMGUI can't be seen in a headset.
   - Snow (Snow.cs Loose / Deep): all that stands over the level ground is loose, up to the walls (was the top 25 cm); vertex alpha 1 = 1 m now (was 0.5: map and shader go together). Piste ramps half, the yard's pile two thirds. CARLs lying in it sink some way in, not to the ground. SnowDown (CarlFlowSnowDeep.cginc, shared with the blood: both bundles go together) smooths what is pressed
     into deep banks (narrow prints were shafts with spikes between them).
   - It moves (FlowCore.Snow.Deep.cs ShoveSnow / StepSnowHeaps / Slump; MapSnow `_CFHeap0-5`): heaps shoved up before legs and bodies, slumping once one stops; clods and powder; the furrow's sides give way a moment later. Drawn only, nothing collides with a heap.
   - Sounds (HazardSound SnowStep / SnowWade): the wet was grains ringing at 1-2.5 kHz; now dry clicks without ringing and a short dull push; wading half as loud and rarer.
   - Lag: 7-8 sheets of ours for a grenade's hardly pink flash burns, made anew every second: none under strength 0.10 unless he is really burnt; holes standing off his skin made anew ever more rarely; fewer shrapnel holes (7, 4 while slow); blood patches fall asleep sooner while frames are slow.
   - [General] Mode (menu "Sanguine does": Blood and gore / Blood only / Gore only / Maps only; owner: some want only one of them, or only the maps): Settings.TakeMode at start and at each level load (TakeModeNow). EVERY setting belonging to one side is read through Settings.Gore(..) / Settings.Blood(..), never .Value
     directly: new ones too. Blood off: Route, RouteWall, SmearLine, QueueDeposit.. return, the game's pools and stains show. Gore off: QuietWounds / QuietHead, BreakHead, SanguineApi do nothing, machines cut with the game's blade and its own ends. Log "Sanguine: maps only (...)". Not tested in the game.
   - Big things far outside our maps aren't drawn (FarOutside in GasStationMap.cs; a grey slab on the horizon seen from the summit).
   Log (DebugLog) "the groomer taken over by hand in VR", "the help board for VR is ready", "'X' lies far outside Slay Bells ...: not drawn", "body N's X cut by the chainsaw ...: a gash of ours along its lips"; status (ski town) "you waded N m (shoved up before you Nx, slid back in N), heaps before what moves at most N",
   "views drawn N, in VR N (hook 1 of 1)", (map part) "far outside the map not drawn N". NOT tested in the game: all of it; VR only written, never seen; sounds measured, not heard.
184. Gas station fixes, glass that comes apart, intestines that stay out, one more easter egg a map (owner's list, 2026-12-24). Before: dist\handoff\old-183. No gore shader changed. Installed 2026-12-24 20:58. Waiting for the owner's test:
   - Gore too bright on the gas station (brain "unshaded"): that map had no `GoreAir` (GasStationMap.cs), so AirLight never went under 0.5. Now (0.10, 0.80) as the slaughterhouse: brain and chunks about half as bright under the canopy (TempBright, BENCH_MAP=GasStation, BENCH_SHORT=1). Any NEW night map needs a GoreAir.
   - Gas station: the way into the clerk's booth 1.5 m wide (GasStationMart.cs `xe`), the "open 24 hrs" sign on the open door's pane, AC units on a base. Window signs are objects of their own ("Glass sign N[ neon]", unbaked, pivot = their middle).
   - Glass (GlassCracks.cs = the cracks, no Unity types; FlowCore.Shards.cs): a postfix on `Glass1081.Break` (GlassBreakPostfix): the pane comes apart into 40-70 rigid shards (layer 2; meet the level and bodies, not the player's own collider: his feet kick them), teeth stay in the frame, they tinkle;
     190 loose at most, older ones become one still mesh. The sign on it falls too, neon goes out. All maps with the game's glass. Bench TempGlass.Run (copy TempGlassCracks.cs).
   - Intestines (GutRope.cs): grip on floors (kicked at 2 m/s: 20 cm, was 103), and let go they stay out (`LetGo`: what was stretched over his wound is dropped, its new length kept). Bench TempGut.Run ("slide", reach after letting go).
   - Easter eggs (FlowCore.Eggs.cs; editor MapEggs.cs, picture tools/maps/egg-signs.ps1): a bundle of their own, sanguine_eggs.bundle (2 MB, in the maps download), so no map is baked for them; one group a map, put in when it is built. Gas station: a saucer takes a cow off the dark road (you out front; every
     2-4 min; shot = she drops, it flees). Slaughterhouse: a cow in a butcher's apron that only moves while you don't look. Night Shift: a thumb up out of the casting pit after a CARL went in. Building site: five at lunch on a girder off the top floor's north edge, heads turn when you're within 4.6 m. Subway: a rat with a
     slice of pizza between the west rails. Hospital: the board game "Cut-Up Carl" on the director's sofa (press it: BZZT, the nearest CARL twitches). Ski town: the yeti, 19-42 m off, walks away when looked at. HazardSound 60-65. Bench SanguineMaps.MapEggs.Run (makes the bundle), TempEggs.Run (in their maps).
   Log "something is hidden on the <map>", "easter egg found on the <map>: <what>", (DebugLog) "a pane W x H cm came apart: N pieces, N teeth in its frame ..."; status (hazards part) "broken glass: panes in pieces N (...), signs down with their panes N of M (hook 1 of 1)", "easter egg: ready (shown Nx, found), found in all N".
   NOT tested in the game: all of it; the sounds only measured, not heard.
185. Owner's test of 184 (eggs on Last Stop, Toe Tag, Mind the Gap, Night Shift and Slay Bells "perfect": leave them). C#, the slaughterhouse, Night Shift and the eggs' bundle; no shader. Before: dist\handoff\old-184. Waiting for the owner's test:
   - Intestines still slung back: one length for the whole rope, at most 1.5x. Now every bit has its own (GutRope.Lg), goes long like dough while a hand draws it and keeps exactly the length it had as it is let go; an end tears off once all of it is 1.75x (Drawn). Bench TempGut.Run "taut30/36/42", "far".
   - Pulled-off heads (capture 211359): drawn out 5-9 cm before the cut, the game's face on the head lies that much nearer to it than the cut plane: ours hung in the air, the game's stood bare. DrawnFace (FlowCore.Limbs.cs) finds it (necks and ripped limbs only), else ours is moved by the joint's gap (LimbTear.Gap);
     EndMoved (FlowCore.Spine.cs) takes his spine and the strings along.
   - Clothes (FlowCore.Clothes.cs): "Garment ..." skinned meshes. Stretched between his pieces: taken out as his skin is (StripApartNow). Burnt / crushed skin (queue 2460, pulled to the eye) showed through them: their materials are drawn at 2465 now, so the game's own singeing, charring and holes show, our burnt skin in the holes.
   - GoreAir on Night Shift (0.10, 0.80). Lunch crew: heads turn at most 72 degrees, up / down 28. Plant 4's cow is gone: a rubber chicken by its feet in the back row of the cold room (13.95, 3.03 on the rail, 8.46), squawks when pressed or shot (HazardSound.Squawk 66).
   - Painted marks hanging in the air: splashes across the slaughterhouse's opening to the back hall, dirt over Night Shift's two pits. TempDecals.Run looks through all maps for marks with nothing behind them: run it after changes to a map's dirt.
   Log "torn ends of ... ; the end on what came off: the game's, N cm from where he was cut, as he was drawn out"; status (burn part) "clothes: N worn, ... stretched between his pieces taken out N triangles; body N: singed .., charred .., burnt through ..". NOT tested in the game: all of it.
186. Owner's test of 185 (after the first clips). C# only: no shader, shape or map changed. Before: dist\handoff\old-185. Waiting for the owner's test:
   - Giant glass on the ski town: the game's `Glass1081.FitMesh` makes at most 32 panes of a mesh, the last of them all that is left over (one "pane" of 196 x 65 m). SplitGlass (FlowCore.Hazards.cs): at most 28 panes a mesh, an owner each (winOwners / coolOwners); a pane over 12 m is never
     taken for one. Check: TempCheck186.Run (ski town 128 panes in 5 meshes, hospital 45 in 2).
   - Hollow, twice: (a) torn in two, the halves were looked for one frame after the chop, before the game had split him, so his pelvis was taken for the chest's other half: CutSides(ownOnly) waits for the part's own two pieces (0.35-0.45 s) and goes by where their COLLIDERS are (LiesAt), the cut goes along with him
     (CutLP / CutLN). (b) after ~12 cuts the game stops building his cut mesh (18 bones), pieces made later are on no bone of it: "its mesh was never looked at", no end at all. FindLimbEnds' Known(): such a bone is taken from his whole skin (b.Skin), its bind carried over by any part both have; LimbTear.Lost = made from his own skin after 0.15 s.
   - Train: what wheels, rollers, the chipper and the fan cut is TORN (TornCut -> CleanCut saw: true), not cut flat. A piece already off him is ground to pulp on the rail (WheelPulps: put away, lumps, RailSmear); insides out of a trunk it goes through; broader streaks and more meat under it.
   - Falls (BurstApart): 1-2 limbs off (3 only from the very top), a third of them left hanging, the others crushed and one burst; in two only by chance (10-40 %). Blasts (gas pumps) 2-3 limbs, never in two (FallApart.Whole).
   - Fan: only the first of its two materials (the hub's) was tinted. Now patches (SplatOn) and flung drops (LayLocal) on blades and hub (BloodyFan), a light tint on all of it.
   - Lag while somebody goes to pieces (log: 10-18 ms a frame of ours): `Slow` = KeepFrameRate and leanFrame > 12.5 ms; `Wreck(id)` = going to pieces right now (train, wheels, bursting apart): the game's new wounds on him only made small, no crushed sheets, holes made anew at most once a second. While Slow: holes anew every 0.5 s, one new one
     a frame, torn ends stop after 3 ms a frame, pressed rims / crushed sheets / floor scans / wounds' swing / bowels take less. NOT found: old stains cost 8.8 ms in ONE F9 timing at the track (0.3 in the next; TempCost.Floor says ~0.3 a layer).
   - GUIDE.md "See it": the owner's 7 clips, made smaller with Windows' own MediaTranscoder (docs\guide\clips, each under 9 MB) and a still each. More clips are to come.
   Log "glass windows N panes (in N meshes)", (DebugLog) "body N's X (a piece of it) GROUND TO PULP under the express's wheels", "body N BURSTS APART ... N arms and legs to be torn off"; status "while he goes to pieces: wounds made small N, holes waiting to be made anew N frames, torn ends put off a frame N, pieces without a bone in the
   game's cut mesh N, blood on the fan N", (subway) "pieces ground to pulp N". NOT tested in the game: all of it.
187. Owner's test of 186 (still hollow, trains cut him clean, some base gore with them; burns flicker and lag; lag with several hurt CARLs and much moving blood; glass; the worn model's chest in his view in deep snow; seen through a head). Before: dist\handoff\old-186. Waiting for the owner's test:
   - Hollow, two causes (his log and a capture): (a) he came apart at a JOINT, no cut anywhere (chest and pelvis a metre apart): the skin between was taken out (FlowCore.Apart.cs) and nothing closed him. FlowCore.Limbs.Joints.cs: every joint is remembered as he stood whole (NoteJoints, in his skin's own space); one that
     comes apart with no end of ours near gets torn ends on both sides (LimbTear AtJoint). (b) the two sides of a cut were told apart by where they lay: flung apart by the train "the two halves aren't found", or his other arm was taken. BodyRest = his skin's own space -> world for any part or piece: OwnHalves / RestPlane /
     TrunkSection work there, wherever the pieces have flown. RULE: never tell pieces of him apart by their place in the world. And an end is made from his own skin whenever the game's face isn't found, whatever else lies near (it gave up if any face was within 25 cm: the base gore left with train wounds).
   - Burnt and crushed skin: each sheet (up to 43,000 points, 15 a body) was drawn again for every lamp (9 -> 27-37 ms a frame), and as they write no depth and overlap, a lamp's light came once or twice by the draw order = the flicker. Now drawn once: CarlFlowTornSeamStill / CarlFlowTornStill + CarlFlowTornLamps.cginc
     (four lamps, `_LmP0-3` / `_LmC0-3`), FlowCore.Lamps.Rims.cs (LampsOf); also torn ends and gash / cave sheets > 4.5 m off (2 m while slow). Sheets have at most ~13,000 points and are made anew less often.
   - Blood: detail budget 1.9 / 0.8 ms, fewer sim steps a frame while slow and much of it moves (StepCap).
   - Glass (GlassBreaksFast, on; menu "Glass breaks in 1-2 shots"): postfix on `Glass1081.Hit`: Break past one dose, else `Tough` = 1.8 doses.
   - Deep snow (FlowCore.Snow.Model.cs): the player goes down to the hard ground, his body's floor rays meet the snow's surface: it stands up to 30 cm too high for his eyes (a guess from the code). CARL Player Models' model is set back for his own eyes, in our Camera pre-cull (last of all).
   - Head seen through (capture 20261224-223319): CarlFlowHollow put the depth to far over the opening and nothing of the skull's inside lay behind it there: a dark backstop of meat is drawn 0.35 m behind it now.
   - Bench: TempOpen's lattice now starts at the stand-in's own radius, as the game's (off R0 alone the sheet lost a wide chest's sides: a dark line that was the bench's only). BENCH_LAMP is for Burn: it leaves Crush / Outline too dark to judge. BENCH_STILL=1 = the Still shaders.
     Installed 2026-12-24 23:38 (new shader bundle).
   Log "body N: chest and pelvis came apart at the joint with no cut (...): torn ends of ours on both to come", "N cm deep in the snow the player's body stands N cm too high for his eyes"; status (limbs) "come apart at a joint and closed by ends of ours N, sides of a cut told apart in his skin's own space N", (lamps)
   "torn flesh drawn once N of M", (glass) "rounds on panes N (made to give way sooner N, hook 1 of 1)", (snow) "the worn model set back in it Nx (at most N cm)". NOT tested in the game: all of it.
   Owner's test of 187: "The new stuff works" (release build; copy of source, shaders, bundle and DLL: dist\handoff\release-187).
188. Dynamic gore (owner's last big feature, PLANNED, nothing built; comes AFTER the release as its first update: don't start in this folder before the release is committed). Owner's answers: all four parts below;
   "hits decide"; damage builds up realistically (by the weapon's power). The looks they like (flower, one side off, split in two, caved in, burst) stay, but only where the hits cause them, never by chance.
   - Heads (first; now `HeadBreak` Split / Blown / Burst + hinge families picked with Rand() in FlowCore.Heads*.cs): one record per head of where the skull was hit and how hard (plates bounded by cracks); a plate comes off once
     its own damage is up; what a head looks like follows from the plates: struck from above by a blade = cleft, blunt = pushed in, pellets = that side gone, all round = flower / nothing left. Keep the game-side limits (one flat cut that misses his
     trunk; TornHead.Rim(breaks)).
   - Organs (now 9 organs x 3 fixed states, OrganShapes.Make(kind, wreck)): each organ its own list of holes, cuts and missing pieces, put into its distance field where he was hit; OrganShapes.Halve already cuts any shape by a plane.
   - Bits (now 13 lumps, 6 jelly blobs, 3 vertebrae made once): made on a thread from the wound they come out of (size, layers, colour); keep a pool, a cap and the drawn-once shader.
   - Limb ends, jaw (TornLimb.Rim is random by seed; one jaw shape, always whole): how the bone snaps and the skin rips from the hits' direction, force and weapon; the jaw can break.
   Rules: worked out off the main thread, nothing slower with several hurt CARLs, outlines benched for each part, one part a build so that the owner can test it alone.
- Maps (owner, after 130): one at a time, looking good with decent lighting (owner: fine if it takes a while). First the owner's: a convenience store / gas
  station (item 131: stage 1 the place, 132 the rework, 133 stage 2 hazards: pumps, propane, cans, spilt fuel, glass;
  maybe grill, car wash rollers; stage 3 polish). Then my list (owner: "all sound awesome"): slaughterhouse (hooks on a moving rail, grinder,
  band saw, scald tank, gutters to drains), factory floor (items 145, 146), construction site by day (item 147, hazards 148), subway tunnel (item 153, hazards 154), morgue = now a hospital (items 159, 161, with its hazards). All of my list is built.
  Owner (while testing 145): a map or two by DAY soon, every one so far has been at night (147 is the first).
  The seventh is the ski town (items 178-181, the owner's last idea for now).
  Each map the same way as 131.
- Crushing gore: done in 110 / 111; the game's flattening covered by our crushed skin in 113.
- Burns of our own: done in 103 (the game's own burn still shows where no sheet covers: crown, soles, between his legs, and past a sheet's 8 % fade).
- Fire damage (owner: after item 100; burnt skin done in 101). What the game has already (ifacedump, 0.10.148b): parts catch fire (`HumanoidInjuries.Ignite(part, secs, at)`, `OnFire` / `flameNow` /
  `nearFlame` per part, `FireLit921` / `FireOut921`, flames drawn by `FireFx.PartFlames*` / `SmallFlames923`), char per part (`Char(i)`, `CharShare`, `BurnChar`, `grpChar`,
  `HumanoidTissue.ScorchId`), cooked per part (`cooked`, `Cook922`, `CookStiff`), burnt clothes (`Garment990.BurnStep`, `GarmentDamage990.Charred`), burn pain, writhing, daze and
  panic (ActiveHumanoid.Fire*), airway burns (`BurnAirway`), fire pools / molotov / flamethrower / incinerator (`FireSource`), extinguisher, burning sounds, thermal view
  (Thermal1086). Not in the game: blisters, burnt skin sloughing or splitting, blood boiling / steaming / charring in fire, fat rendering out, our gore cooked on burnt parts.
- Take CARL Strength's gore out (owner, item 97: it conflicts with Sanguine's). A change to Strength itself (Downloads\CARLStrength): ask which features stay.
- Tearing limbs off more gruesome: done in 168 (ropes, winches, CARL Strength's yanks, the claw).
- Owner's idea: blood ON bodies drawn in Sanguine's look. The game simulates it itself in UV space per body:
  `SkinBlood` (BodyBlood.SkinPaint; static `all`, per body `texture`/`state`/`next` RTs, static `paint`/`overlay`/`sim`
  materials, runs/strokes/coats, `ShowFilm(CommandBuffer)` draws `overlay` over the SkinnedMeshRenderer `skin`).
  Plan: keep the game's sim, swap `SkinBlood.overlay`'s shader for a Sanguine one reading the same textures.
  Read offline from CARL_Data/resources.assets (printable strings of the serialized shader; programs are LZ4):
  shader `ImpactLab/BloodSkin`, property _SkinBlood ("Blood on the skin"), passes LightMode Always + ForwardBase,
  Queue AlphaTest+48, RenderType Transparent, inputs POSITION/NORMAL/TEXCOORD, uniforms _SkinAtlasMetres,
  _SkinChainRect, _SkinClock, _SkinCoverFrom/_SkinCoverSpan, _SkinO2, _SkinWrap, _BloodCalmFray, _BloodO2,
  _BloodEnv832, _BloodMatte (+ _LightColor0, SH). Also Hidden/ImpactLab/BloodSkinPaint, BloodSkinSim,
  ImpactLab/BloodSkinDeform, SkinDeform. Stripped in the game (don't call): Shader.GetPropertyCount/Name/Type,
  Material.passCount/GetPassName, MaterialPropertyBlock.GetTexture(string), Mesh.vertexAttributeCount/GetVertexAttribute,
  Camera.GetCommandBuffers/commandBufferCount, CommandBuffer.name, RenderTexture.useMipMap, Shader.GetGlobalVector.
  Probe build (FlowCore.SkinProbe.cs, DebugLog only, lines "Sanguine skin probe: ..."): materials + those values,
  one bloody body's RTs/meshes/renderer materials, texture channel stats at 3/20/60 s. Remove it once read.
  Probe results (owner's run): runtime shader names are `CarlGore/...` (SkinBlood.overlay = 'Blood on skin',
  CarlGore/BloodSkin, queue 2498, apparently unused). What actually draws body blood: the body's
  SkinnedMeshRenderer 'Continuous humanoid skin' (mesh 'Connected humanoid surface', 1044 verts, 1 submesh) has
  2 materials: 'Skin (its wounds' shape)' CarlGore/SkinDeform (2000) and 'Blood on skin (its wounds' shape)'
  CarlGore/BloodSkinDeform (2498); _SkinBlood comes from the renderer's property block. Textures per body:
  'Skin blood' 512x512 ARGBHalf trilinear (r = film up to ~2, = state.r; g 0.03-0.11; b 0-0.1; a rises with
  time, many texels share a value like 2.6016 = probably the clock when laid), 'Skin film' state/next 512x512
  RGFloat point (r = film, g = up to 26, accumulates), sink ARGBHalf. SkinBlood also has its own 'Skin blood
  paint' mesh (2048-4096 verts) for painting. A replacement shader must reproduce BloodSkinDeform's wound
  deformation (strings _BoreSdfSkin*, _DFilmBare51m, _DNoBlood). Decompiled (UnityPy 1.25.4 installed with the
  owner's OK; its export() can't read Unity 6 program types, so: read_typetree -> compressedBlob/offsets/lengths ->
  lz4 -> scan for DXBC -> d3dcompiler_47 D3DDisassemble via ctypes; scripts were in the session scratchpad).
  ImpactLab/BloodSkinDeform (path id 279 in resources.assets; the runtime CarlGore/* names are CARL Blood Colors'
  patched copies in its carlgore.assets) = tessellated: vs + hull + domain (~3600-4000 instructions, the wound
  shapes, a 1718-vector global constant buffer of wound data) + ps (~1100 instructions, loops up to 192 wounds per
  pixel). Its only named inputs: _SkinBlood, _DStore, _Bore*, _DNear/_DSegment/_DTessMax, shadows, camera; no
  look knobs. Owner's idea parked: replacing it means rewriting all that; the only realistic route is DXBC-patching
  its pixel shader's final shading (as Blood Colors' tools/goreshaders already does for its colours), better done
  in Blood Colors, which already replaces this exact shader. Probe removed.
- Lag: owner found it is mostly there while the CARL that made the blood is still on the map; deleting him
  removes most of it, however much blood there is. So it's per-body work, not the fluid: suspects are
  ListBodies/RefreshPartPositions, pushers from body parts (GatherPushers), NoteBleeding/TrackDrop per game
  droplet (Emit prefix), wall smears (UpdateWallSmears), cavities, LungFroth body checks. Being profiled (item 14).
- If floor blood still lags in big bursts: let BakeStep use more than 3 ms while tiles with blood are waiting.
Game 0.10.64f (gore overhaul) needed no changes.

Every change is tested by the owner in game; describe what to look for and what the debug log line will show.
