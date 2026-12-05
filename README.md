# Sanguine – fluid blood for Project C.A.R.L.

A BepInEx 6 (IL2CPP) mod that replaces the game's flat floor blood pools with a real-time GPU fluid,
modelled on Hemoflow for Grey Meat. Blood that lands on the floor becomes a thin simulated liquid
layer. It spreads, runs down ramps and steps, drains off ledges, clots, oxidises from scarlet to garnet,
and dries to a brown stain.

## Installing (players)

Needs BepInEx 6 (IL2CPP) already set up for Project C.A.R.L.
Drag the `Sanguine` folder (or just `Sanguine.dll`) into `<Project Carl>\BepInEx\plugins\`. That's it:
the shaders are built into the DLL.

## Settings in the game

Open the game's **Settings → Gore** tab and scroll down. Sanguine adds two sections there,
drawn like the game's own settings:

* **Sanguine: fluid blood**: *All blood is fluid* (on by default; off brings back the game's own
  stains beside the fluid), *Blood style* (Realistic, Runny, Syrupy, Jelly, Never dries, Blood bath,
  Low gravity), *Thickness* (water to jelly), *Amount*, *Pool height*, *Drying speed*, *Gravity*,
  *Splatter*, *Spatter* (how big and splashy drop splats and mist are), blood on walls and ceilings,
  *Splashes*, *Footprints*, *Smears*, *Coughing / vomiting blood*, *Vomiting blood*, *Hard landings splatter*, *Mop key*, *Wring out the mop*, *Luminol spray (hold)*, *Luminol glow*, *Tubs and sinks fill (test)*, *Pools in wounds (test)*.
* **Sanguine: look**: *Shine*, *Brightness*, *Serum round old pools*, *Clot skin*, *Tendrils*, *Arterial / venous colour*, *Lung froth*, *Fluid droplets*
  (blood in the air drawn as the same fluid), *Droplet size*, *Reflections*,
  and a button that resets every Sanguine setting.

Changes apply at once and are saved to the config file (below).

## What the build produces

```
dist\Sanguine\
    Sanguine.dll       <- built by dotnet, with the Unity shader bundle embedded
```

A `carlflow.bundle` placed next to the DLL overrides the embedded one (useful while editing shaders).

## One-time setup

1. Install the **.NET SDK** (8.0 or newer): https://dotnet.microsoft.com/download
2. Install **Unity 6000.6.x** through Unity Hub (match the game's 6000.6.1 if you can; any 6000.6 should work).
   You don't need any extra modules.

## Build

Build the shader bundle first (step 1), then the DLL (step 2), which bakes the bundle in.

### 1. The shader bundle
1. Unity Hub → **Add → Add project from disk** → choose the `UnityProject` folder → open it with 6000.6.x.
2. Make sure it is on the **Built-in Render Pipeline**: *Edit → Project Settings → Graphics → Default Render Pipeline* must be **None**.
   The folder ships with no URP package, so this should already be the case.
3. Recommended: *Project Settings → Graphics → Shader Stripping*: set **Fog Modes** to *Custom* and tick all three, so the blood fogs like the rest of the scene.
4. Menu **Sanguine → Build Bundle**. `carlflow.bundle` appears in `bundle\`.
   Headless alternative:
   `Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod BuildCarlFlowBundle.Build -logFile -`

You only need to rebuild the bundle when the `.shader` files change (then rebuild the DLL).

### 2. The DLL
Double-click `build.bat` and paste the game folder (the one that contains `BepInEx`).
Or from a terminal:

```
dotnet build Plugin\Sanguine.csproj -c Release -p:GameDir="D:\Games\Project Carl"
```

`Sanguine.dll` appears in `dist\Sanguine`.

## Settings

After the first launch: `BepInEx\config\carlflow.bloodfluid.cfg`

| Setting | What it does |
|---|---|
| `HideGamePools` | Hide the game's own flat pools (default on) |
| `AllBloodFluid` | All blood on floors, walls and ceilings is fluid: the stains, mist, smears and footprints the game paints itself are hidden and fed into the fluid (default on; needs `WallBlood` and `CeilingBlood`) |
| `SpatterAmount` | While all blood is fluid: how big and splashy the game's own drop splats, mist and body prints are on floors (1 = as the game draws them, default 1.5, 0 = none) |
| `AtlasSize` / `TileRes` / `TileSize` | Memory vs detail. Default 2048 / 128 / 1 m = 256 one-metre tiles at 7.8 mm cells, ~280 MB VRAM |
| `Thickness`, `FrontDepth`, `MobilityPower`, `YieldDepth` | How viscous the blood is (`Thickness` 4 = real blood, flowing 4x slower than runny blood). Thicker also holds together: smaller, taller pools, drops landing as beads, walls holding on, up to jelly-like blobs at 25; thinner runs out flat like water (0.25) |
| `DryingSpeed` | Multiplier on how fast blood clots, skins over, darkens and dries (0 = stays fresh forever; 1 = about 3 minutes, 10 = about 20 seconds) |
| `Gravity` | The fluid's gravity (9.81 = real; lower for slow, creeping runs) |
| `LungFroth` | Frothy pink oxygenated blood from lung and airway wounds |
| `BloodOxygen` | Arterial blood (from arteries, full of oxygen) is a brighter scarlet and venous blood darker, in the air and in the pools it makes; fast arterial bleeding is drawn as a continuous stream (0 = all one colour, up to 2) |
| `MouthBlood` | Wounded bodies bring blood up out of the mouth: lung and airway wounds make them cough it up (frothy), a wounded stomach or upper gut makes them vomit it in gushes; unconscious and freshly dead bodies let it run out of the mouth (0 = off, up to 3) |
| `BasinFillTest` | (Test, off by default) Bathtubs, sinks and other basins fill up with the blood that lands in them, as a level pool that rises and pours over the rim when full; blood landing in one counts this many times over (0 = off) |
| `VomitBlood` | Stomach and upper gut wounds vomit blood (on by default; off = coughing only) |
| `FallSplatter` | Bodies hitting the ground or a wall hard (falls, throws) burst blood: a smeared pool, streaks flung across the floor and drops thrown out, more the harder they land (0 = off, up to 3) |
| `MopKey` | Key that takes out a mop and puts it away (a letter, ` (backtick), Mouse4, Mouse5 or Off; default Z). Its head rests on the floor where you look; hold the left mouse button to scrub back and forth (your weapon is put out of sight and doesn't fire while the mop is out). It soaks up pools and scrubs dried blood off; once soaked it smears blood around instead, drips when you lift it (look up) and flings drops when swung hard |
| `MopWringKey` | Key that wrings the mop out: it lifts and everything it soaked up pours out under it (default ` (backtick)) |
| `LuminolKey` | Hold to spray luminol where you look (default J): wherever blood has ever been, even mopped up or dried away, the sprayed patch glows blue for ~30 s. Remembers about 1,280 square metres of the most recent blood, and survives the game's clear-blood key (a new level forgets it) |
| `LuminolGlow` | How brightly luminol glows (0 = off, up to 3) |
| `SpreadDepth` | How deep a pool's edge must be to creep onto dry floor (higher = smaller, thicker pools, also drawn taller) |
| `BakeRaysPerFrame` | Physics queries per frame for scanning the floor under newly wetted spots (open floor is scanned coarse and filled in, so new spots go live within a frame or two) |
| `CavityPoolingUnfinished`, `CavitySize` | Being tested, off by default: open wounds facing up fill with the body's own bleeding, standing level inside the hollow the game cut, up to its rim; they spill over the rim's lowest point when full and pour out when the body is turned. `CavitySize`: how much they hold (lower = they fill to the rim with less blood) |
| `Footprints` | Bloody prints after the player steps in blood: Auto (cat paws with CARL Silly Cat, shoes otherwise), Paws, Shoes, Off |
| `Reflections` | Mirror reflections of the surroundings in wet blood (screen-space; 0 = off) |
| `FollowColorMod` | With CARL Blood Colors installed, the fluid takes the colour picked there (presets, Rainbow, custom), live |
| `CeilingBlood` | Blood thrown up onto ceilings and undersides sticks, gathers into hanging drops and drips onto the floor |
| `WallBlood`, `WallStick` | Blood on walls: specks cling, bigger splashes run down in streaks and drip onto the floor; how deep blood must gather before it runs |
| `ClotSeconds`, `Evaporation`, `DryRate`, `OxidiseSeconds` | How fast it stops, darkens and dries |
| `SerumSeparation` | Pools left standing well past clotting push out a ring of clear, straw-yellow serum round their edge (0 = off, 2 = strong) |
| `ClotSkin` | Old pools form a dull, wrinkled skin that tears where anything moves through it, showing wet blood underneath |
| `VolumeScale`, `SplatRadius*` | How much fluid each game deposit makes and how wide it lands |
| `BloodColor`, `Brightness` | Blood colour (close to how it shows on screen) and a multiplier on it |
| `Shine`, `Variation` | Wet reflections and glints; natural variation across a pool (0 = flat colour) |
| `PoolThickness`, `PoolRoundness` | How thick pools look (about 3 mm) and how round their rims are |
| `Relief` | Tiny floor unevenness that gives pools uneven, natural outlines |
| `PoolTendrils` | Pools reach out in tendrils as they spread, and big gushes throw short fingers outward (0 = round pools) |
| `SplatterVariation` | Random drop sizes and satellite droplets (0 = drops exactly as the game reports them) |
| `FluidDroplets`, `DropletSize` | While all blood is fluid, blood flying through the air is drawn as the same fluid as the pools (glossy beads stretched along their motion) instead of the game's droplet particles; how big, as a multiple of their real size (default 2) |
| `Ripples`, `EdgeDetail` | Soft ripples across pools; how splashy and scalloped pool edges are |
| `DragPush`, `SmearCarry` | How much moving bodies and props push blood, and how thick the smears are: blood picked up and smeared in streaks on floors, the game's own smears of dragged bodies, and smears on walls when a bloody body slides against or slumps down one (thick enough there to run down in drips) |
| `Splashes`, `FlyingDroplets` | Impacts into pools throw droplets; use the game's own airborne droplets for them |
| `DebugLog` | Logs deposits, tiles and sim steps every 5 s |

The file is re-read while the game runs: save it and changes apply within a second. The in-game
menu writes to the same file.

## How it works

* **Feed:** a Harmony prefix on `ImpactLab.BloodPools.Deposit` copies every floor deposit (point, ml) into the sim.
  The game's pools still exist (sounds, footprints and gameplay keep working) but their chunk renderers are hidden.
  `BloodPools.Clear` also clears the fluid.
* **Tiles:** the floor is split into 1 m tiles, created where blood lands and next to tiles whose edges fill up.
  Each new tile's surface is scanned with raycasts: floor height per cell, walls, and drop-offs.
* **Simulation:** shallow-water "virtual pipes" on a float texture atlas, run as fragment shaders, so it doesn't depend on
  compute-shader support that IL2CPP may have stripped. State per cell: depth, stain, age, oxidation.
* **Rendering:** each tile is a grid mesh lifted onto floor + depth by a custom surface shader:
  wet glints and reflections, depth-based colour, and dark red once dry.
* **Walls:** blood landing on a wall gets tiles laid out in the wall's plane, scanned with raycasts the same way.
  Each cell's "floor height" is the wall's world height there, so the same sim makes blood run down it; on walls
  blood only moves onto dry wall once it is `WallStick` deep, so specks cling and runs advance as a bead.
* **Wall hits:** the game paints droplets that hit walls itself and doesn't report them as deposits, so Sanguine
  follows each sizeable droplet the game launches (through the `BloodDroplets.Emit` hook) and catches its wall hit.
* **Edges:** a DRAIN pass keeps, per cell, a running total of the blood that has gone over an edge (a ledge, a sheer
  drop such as a step or a table's edge, or the bottom of a wall). The plugin reads it back with the wetness map and
  carries it on: down the face below the edge as wall blood, into the floor fluid where a wall meets the floor, or as
  one of the game's falling droplets where there is nothing to run down.
* **All blood is fluid:** the game paints its own marks (spatter, mist, smears, runs, footprints) into batched
  decal meshes. With `AllBloodFluid` on, the batches on the level are hidden (those on bodies and props stay),
  and the blood the fluid doesn't already get is fed into it: drops the game only paints where they land become
  splats with spray thrown around them, mist is sprayed as fine specks (rays that hit nothing fall to the floor),
  bloody bodies pressed or dragged on floors leave prints and smeared bands, bodies sliding along walls leave
  smears in the wall's fluid that run down, and other characters' footprints become Sanguine's prints.
* **Menu:** the rows in Settings → Gore are the game's own widgets, drawn from a hook on its Gore tab.

## Not in this version yet
Blood pooling inside wounds is being tested: *Pools in wounds (test)* in the menu (`CavityPoolingUnfinished`, off by default).

## Troubleshooting
Look in `BepInEx\LogOutput.log` for lines starting with `Sanguine`. If anything fails, Sanguine logs the reason,
turns itself off, and restores the game's normal blood.

Credit: simulation approach and look inspired by **Hemoflow** by ohhellomate.
