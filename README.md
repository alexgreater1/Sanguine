# Sanguine – fluid blood for Project C.A.R.L.

A BepInEx 6 (IL2CPP) mod that replaces the game's flat floor blood pools with a real-time GPU fluid,
modelled on Hemoflow for Grey Meat. Blood that lands on the floor becomes a thin simulated liquid
layer. It spreads, runs down ramps and steps, drains off ledges, clots, oxidises from scarlet to garnet,
and dries to a brown stain.

## Installing (players)

Needs BepInEx 6 (IL2CPP) already set up for Project C.A.R.L.
Drag the `Sanguine` folder (or just `Sanguine.dll`) into `<Project Carl>\BepInEx\plugins\`. That's it:
the shaders are built into the DLL.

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
| `AtlasSize` / `TileRes` / `TileSize` | Memory vs detail. Default 2048 / 128 / 1 m = 256 one-metre tiles at 7.8 mm cells, ~280 MB VRAM |
| `Thickness`, `FrontDepth`, `MobilityPower`, `YieldDepth` | How viscous the blood is (`Thickness` 2.5 = flows 2.5x slower than runny blood) |
| `LungFroth` | Frothy pink oxygenated blood from lung and airway wounds |
| `SpreadDepth` | How deep a pool's edge must be to creep onto dry floor (higher = smaller, thicker pools) |
| `CavityPooling`, `CavitySize` | Experimental, off by default: chest/abdominal wounds facing up fill with blood and spill over; how much they hold |
| `Footprints` | Bloody prints after the player steps in blood: Auto (cat paws with CARL Silly Cat, shoes otherwise), Paws, Shoes, Off |
| `Reflections` | Mirror reflections of the surroundings in wet blood (screen-space; 0 = off) |
| `FollowColorMod` | With CARL Blood Colors installed, the fluid takes the colour picked there (presets, Rainbow, custom), live |
| `CeilingBlood` | Blood thrown up onto ceilings and undersides sticks, gathers into hanging drops and drips onto the floor |
| `WallBlood`, `WallStick` | Blood on walls: specks cling, bigger splashes run down in streaks and drip onto the floor; how deep blood must gather before it runs |
| `ClotSeconds`, `Evaporation`, `DryRate`, `OxidiseSeconds` | How fast it stops, darkens and dries |
| `ClotSkin` | Old pools form a dull, wrinkled skin that tears where anything moves through it, showing wet blood underneath |
| `VolumeScale`, `SplatRadius*` | How much fluid each game deposit makes and how wide it lands |
| `BloodColor`, `Brightness` | Blood colour (close to how it shows on screen) and a multiplier on it |
| `Shine`, `Variation` | Wet reflections and glints; natural variation across a pool (0 = flat colour) |
| `PoolThickness`, `PoolRoundness` | How thick pools look (about 3 mm) and how round their rims are |
| `Relief` | Tiny floor unevenness that gives pools uneven, natural outlines |
| `PoolTendrils` | Pools reach out in tendrils as they spread, and big gushes throw short fingers outward (0 = round pools) |
| `SplatterVariation` | Random drop sizes and satellite droplets (0 = drops exactly as the game reports them) |
| `Ripples`, `EdgeDetail` | Soft ripples across pools; how splashy and scalloped pool edges are |
| `DragPush`, `SmearCarry` | How much moving bodies and props push blood, and pick it up and smear it in streaks (on floors, and on walls when a bloody body slides against or slumps down one) |
| `Splashes`, `FlyingDroplets` | Impacts into pools throw droplets; use the game's own airborne droplets for them |
| `DebugLog` | Logs deposits, tiles and sim steps every 5 s |

The file is re-read while the game runs: save it and changes apply within a second.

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

## Not in this version yet
Ceilings, footprints, and the airborne droplets drawn as liquid streams.

## Troubleshooting
Look in `BepInEx\LogOutput.log` for lines starting with `Sanguine`. If anything fails, Sanguine logs the reason,
turns itself off, and restores the game's normal blood.

Credit: simulation approach and look inspired by **Hemoflow** by ohhellomate.
