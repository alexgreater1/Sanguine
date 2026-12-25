# Sanguine: a guide to what it does

Sanguine adds fluid blood, new wounds and seven maps to Project C.A.R.L.
This page shows what there is to try. Every setting is explained in the [README](README.md).

## Start here

1. Set up BepInEx 6 (IL2CPP) for the game.
2. Put the `Sanguine` folder in `BepInEx\plugins\`.
3. For the maps, also unzip `Sanguine-Maps.zip` into the game folder. They show up in the game's own map list.
4. In the game, open **Settings > Gore** and scroll down to **Sanguine**.

**Only want part of it?** The first row there, *Sanguine does*, has four choices. They apply when the next level loads:

| Choice | What you get |
|---|---|
| Blood and gore | Everything |
| Blood only | Fluid blood; the wounds are the game's own |
| Gore only | Sanguine's wounds; the blood is the game's own |
| Maps only | Just the maps and their machines, with the game's own blood and wounds |

The maps need Sanguine installed, whichever you choose. With the gore off, the machines still work, but things only Sanguine's gore can do (peeling skin, pulling out intestines) are left out.

**Game slow?** Keep *Drop extras when slow*, *Still blood sleeps* and *Skip blood out of sight* on, and lower *Flesh chunks kept* and *Organs kept*.

## See it

Click a picture to play the clip (12 to 33 seconds each, no sound).

| | |
|---|---|
| [![A pool of blood spreading](docs/guide/clips/blood_spreading.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/blood_spreading.mp4)<br>Blood spreading and running down stairs | [![Mop and luminol](docs/guide/clips/mop_water_luminol.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/mop_water_luminol.mp4)<br>Mopping up, then finding it again with luminol |
| [![Axe](docs/guide/clips/axe.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/axe.mp4)<br>An axe | [![Sledgehammer](docs/guide/clips/sledge.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/sledge.mp4)<br>A sledgehammer |
| [![Shotgun, wall blood and intestines](docs/guide/clips/intestines_wall_blood.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/intestines_wall_blood.mp4)<br>Blood on walls, and intestines pulled out | [![Through a window](docs/guide/clips/glass.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/glass.mp4)<br>Through a window |
| [![The surgeon](docs/guide/clips/surgery.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/surgery.mp4)<br>Working the surgeon robot by hand (Toe Tag) | [![The snow groomer](docs/guide/clips/groomer.jpg)](https://alexgreater1.github.io/Sanguine/docs/guide/clips/groomer.mp4)<br>Driving the snow groomer (Slay Bells) |

## Keys

| Key | What it does |
|---|---|
| Z | Mop out / away. Look at the floor to mop, hold the left mouse button to scrub |
| ` (backtick) | Wring the mop out |
| U (hold) | Rinse with water: washes blood away |
| J (hold) | Luminol: glows blue wherever blood has been, even after cleaning |

All of them can be changed in the menu.

## The blood

- It flows, runs down ramps and stairs, drips off ledges, and streaks down walls and off ceilings.
- It clots, grows a skin, darkens and dries. *Drying speed* sets how fast.
- Feet, dragged bodies and dropped things push it about and smear it. Walk through it and you leave footprints, or paw prints with CARL Silly Cat or a player model with a tail.
- Blood from arteries is brighter and comes in spurts; blood from a lung is pink and frothy.
- It soaks into carpet, soil and snow on Sanguine's maps, and boils and chars in fire.
- *Blood style* has ready-made looks: Runny, Syrupy, Jelly, Never dries, Blood bath, Low gravity.

## The gore: things to try

**Guns**
- Every bullet leaves its own hole. Shoot the same spot again and it gets wider and deeper.
- A shotgun close up tears the body open or takes an arm or leg off. Along the skin, it peels the skin back in a flap.
- Heads lose the part you hit. Teeth get knocked out, and jaws can be torn loose.
- A hole in the chest over a lung sucks air with each breath.

**Blades and blunt weapons**
- Axes and swords cut gashes along the line of the swing, deeper with each hit. Keep going and a piece comes out.
- Cut someone's throat, or saw through a part with the chainsaw.
- Hammers dent, then crush, heads and chests. Skin bruises and splits, and broken bones can come out through it.
- Weapons can get stuck. Pull back or click to yank them out.

**Your hands**
- Organs that fall out can be picked up and thrown.
- Reach into an open belly to pull the intestines out.
- Loose skin can be grabbed and torn off.

**Everything else**
- Ropes and winches pull parts off in stages, and a head can bring its spine along.
- Falls get worse with height, up to bursting apart.
- Burns blister, peel and char. Explosions, the hydraulic press and hanging have their own effects too.

## The maps

Every map has a hidden **Token**. Look at it from close by to find it. Each one also hides something stranger. Those are harder to find, and some only show up now and then.

Windows break into real shards of glass, whether you shoot them or throw a CARL through.
The machines can hurt you too, but only while the game's own *player injuries* are on. *Map hazards hurt you* turns that off.

### Last Stop: a gas station at night
![Last Stop](docs/guide/map_gasstation.png)
- Shoot the pumps, propane tanks and fuel cans: they leak, catch fire and blow up. Spilt fuel burns too.
- Throw a CARL through the windows.

### Plant 4: a slaughterhouse
![Plant 4](docs/guide/map_slaughterhouse.png)
- Hang a CARL on one of the moving hooks.
- Push him into the band saw, the scald tank or the grinder.

### Night Shift: a steel works
![Night Shift](docs/guide/map_factory.png)
- Start the conveyor into the press, the crusher, the shredder and the big fan at their own controls.
- The casting pit, the furnace and the ladle are full of molten metal.

### Hard Hat Area: a building site by day
![Hard Hat Area](docs/guide/map_construction.png)
- Bare steel bars, a lift shaft, a table saw, a concrete mixer and wet concrete.
- The crane's remote: the red button drops the load, the left stick lets you drive the crane.

### Mind the Gap: a subway station
![Mind the Gap](docs/guide/map_subway.png)
- An express train comes through. Send it early with the key on the platform, or stop it with the red handle.
- The third rails are live, and the escalator has teeth.

### Toe Tag: a hospital at sundown
![Toe Tag](docs/guide/map_morgue.png)
- Upstairs, the operating robot straps a CARL down. Pick operations on its touch screen, or choose **DO IT YOURSELF** to work it by hand.
- It has 13 tools: saw, scalpel, gripper, drill, two injections, claw, cauterizer, acid, liquid nitrogen, stapler, hammer and defibrillator.
- Also try the lift, the cremator, the laundry's ironer and the MRI magnet.

### Slay Bells: a ski town on Christmas morning
![Slay Bells](docs/guide/map_snow.png)
- The snow is soft: you sink in, leave tracks and push it along in front of you.
- Ride the ski lift to the lodge, then come down by sled. There is also a giant snowball and an avalanche siren.
- Drive the snow groomer, or use the wood chipper and the snow blower.
- The ice on the pond breaks, icicles fall, and some of the presents explode.
- Santa hats can be put on CARLs.

## Driving machines yourself

The surgeon, the crane and the groomer can be driven by hand. **X** hands them back.

| | Keys |
|---|---|
| Surgeon | Mouse: move. Left button: work. Right button: closer. Wheel or number keys: tool. Q / E: turn the blade. L: lights |
| Crane | W A S D: move. E / Q or wheel: up and down. Shift: faster. Left button: let go. R: next load. V: view |
| Groomer | W A S D: drive. Shift: faster. Left button: horn. V: view |

In VR, the sticks, triggers and grips do the same, and a board in front of you shows which is which. VR driving is new.

## Works well with

- **CARL Blood Colors**: the blood takes the colour you pick there.
- **CARL Strength, Stomp, Torment and Liquids**: what they do to a body uses Sanguine's wounds.
- **CARL Silly Cat and CARL Player Models**: paw prints instead of shoe prints.

## Something wrong?

Look in `BepInEx\LogOutput.log` for lines with `Sanguine`. If a part of it fails, the reason is there.
