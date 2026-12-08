# Sanguine â€“ notes for working on the code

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
   `LabEffects.SmearEnd`, `BloodShapes.Smear`/`Splat`, `LabEffects.Wipe`/`Print`, `BloodContact.Record` (postfix, param `enter`; body slams), `BodyBlood.Put` (wound pools and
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
1. Smears on walls (bodies sliding against / slumping down walls) â€“ added in 0.2.0 (FlowCore.Smears.cs), works
2. Ceiling blood (sticks, gathers into hanging drops, drips) â€“ added in 0.3.0 (FlowCore.Ceilings.cs: ceilings are downward-facing wall tiles; beads drawn by Bead() in the surface shader), works
3. Clot skin on old pools (tears when walked/dragged through) â€“ 0.4.0/0.4.1 (sim pass 10 SKIN into skCur/skNext, must be RFloat: half floats stall the growth; drawn in the surface shader: dull, wrinkled, torn edges; setting ClotSkin), works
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
Next (owner's order, when they're back):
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
