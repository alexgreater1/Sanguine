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
   (`<BepInEx> <type substring>...`, or `--search` / `--types`).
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
The game renders in GAMMA colour space.

## How the game reports blood
- Floors: `BloodPools.Deposit` (hooked). Walls: the game paints them itself, so droplets are followed from `BloodDroplets.Emit` and their wall hits caught (FlowCore.Walls.cs).
- Bullet impacts: `LabEffects.BulletMark`; footprints: `LabEffects.Footprint` (game's own, replaced near the player).
- Player: `LabPlayer` (`Session.Player`, `mine` body with `Feet`, `StepGrounded`, `WalkVelocity`).
- Other mods followed: CARL Blood Colors (`BloodColorsPlugin`: preset/custom/rainbow/opacity, read by reflection), CARL Silly Cat (`SillyCatPlugin`: paw prints).

## Roadmap (owner's order)
1. Smears on walls (bodies sliding against / slumping down walls) – added in 0.2.0 (FlowCore.Smears.cs), being tested
2. Ceiling blood (sticks, gathers into hanging drops, drips)
3. Clot skin on old pools (tears when walked/dragged through)
Later: cavity pooling (setting `Experimental/CavityPoolingUnfinished`, off: pool floats above wounds).

Every change is tested by the owner in game; describe what to look for and what the debug log line will show.
