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
  `LabEffects.Mist`/`MistAt` (own rays), smears via `BloodShapes.Smear` (every smear piece; floor checked by a
  ray) and `LabEffects.SmearEnd` (floors only), others'
  `Footprint`s (Sanguine prints). FlowCore.AllBlood.cs; the debug line ends with its counts.
- Player: `LabPlayer` (`Session.Player`, `mine` body with `Feet`, `StepGrounded`, `WalkVelocity`).
- Other mods followed: CARL Blood Colors (`BloodColorsPlugin`: preset/custom/rainbow/opacity, read by reflection), CARL Silly Cat (`SillyCatPlugin`: paw prints).

## In-game menu (Menu.cs)
The game's menus are IMGUI (`LabHUD.OnGUI`). A postfix on `LabHUD.GoreTab(Rect body)` appends Sanguine's
rows with the game's own widgets (`FoldRow`, `SwitchRow`, `SliderRow`, `NextRow`, styles `uBtnQuiet`/`uBtn`),
so no custom UI or input is needed. Choices are sliders stepping through named options. The config has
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
   `LabEffects.SmearEnd`, `BloodShapes.Smear`, `LabHUD.GoreTab` (the menu; plus the row widgets above).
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
   0.5.0 crashed on level load (SmearCut hook, see above); 0.5.1 fixes it, waiting for the owner's test
   (mist/smear amounts are first guesses: their first 3 calls are logged with DebugLog)
Game 0.10.64f (gore overhaul) needed no changes.
Later: cavity pooling (setting `Experimental/CavityPoolingUnfinished`, off: pool floats above wounds).

Every change is tested by the owner in game; describe what to look for and what the debug log line will show.
