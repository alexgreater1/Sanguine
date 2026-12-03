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
  `LabEffects.SmearEnd` (floors only), others' `Footprint`s (Sanguine prints), drop landings the game only
  paints (`LabEffects.LandOn` -> `BloodShapes.Splat`, framed by `MarkBuilder.Origin/Normal/U`), `LabEffects.Deposit`
  floor calls that never reach `BloodPools.Deposit`, and body prints (`LabEffects.Print`). Floor blood already
  fed this frame near the same spot is skipped (`GameHooks.NoteFloorFed`/`FedNear`). `SpatterAmount` scales
  splats/spray/mist. FlowCore.AllBlood.cs; the debug line ends with its counts.
  To see which game functions call which (no symbols): the scratch tool approach in "Debugging a native crash"
  (RVAs from `BepInEx/dummy`, then scan GameAssembly.dll for `E8` calls to a method's RVA).
- Player: `LabPlayer` (`Session.Player`, `mine` body with `Feet`, `StepGrounded`, `WalkVelocity`).
- Other mods followed: CARL Blood Colors (`BloodColorsPlugin`: preset/custom/rainbow/opacity, read by reflection), CARL Silly Cat (`SillyCatPlugin`: paw prints).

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
   `LabEffects.SmearEnd`, `BloodShapes.Smear`/`Splat`, `LabEffects.Wipe`/`Print`, `LabHUD.GoreTab` (the menu; plus the row widgets above).
   A hook whose method gained a by-ref game-struct parameter is refused (warning in the log), not a crash.
4. Things read from the game that a gore overhaul could reshape: `RagdollBody` (Parts, Feet,
   Pelvis, Chest, Head, Injuries), `HitZone` (Region, Body, Blood = BloodContact: Touching,
   Point, Normal, Surface), `HumanoidInjuries` (lungHit, airwayHit, BlastLung), `BloodDroplets.Kind`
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
Next (owner's order, when they're back):
- Cavity pooling (`CavityPoolingUnfinished`, FlowCore.Cavities.cs): owner wants it working now that the game's
  wound deformation was overhauled (the old pool floated above wounds / showed in the wrong place).
- Lag: owner found it is mostly there while the CARL that made the blood is still on the map; deleting him
  removes most of it, however much blood there is. So it's per-body work, not the fluid: suspects are
  ListBodies/RefreshPartPositions, pushers from body parts (GatherPushers), NoteBleeding/TrackDrop per game
  droplet (Emit prefix), wall smears (UpdateWallSmears), cavities, LungFroth body checks. Profile those first.
- If floor blood still lags in big bursts: let BakeStep use more than 3 ms while tiles with blood are waiting.
Game 0.10.64f (gore overhaul) needed no changes.
Later: cavity pooling (setting `Experimental/CavityPoolingUnfinished`, off: pool floats above wounds).

Every change is tested by the owner in game; describe what to look for and what the debug log line will show.
