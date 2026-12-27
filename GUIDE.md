# Sanguine: a guide to what it does

**English** | [Русский](GUIDE.ru.md)

Sanguine adds fluid blood, new wounds and ten maps to Project C.A.R.L.
This page shows what there is to try. Every setting is explained in the [README](README.md).

## Start here

1. Set up BepInEx 6 (IL2CPP) for the game.
2. Put the `Sanguine` folder in `BepInEx\plugins\`.
3. For the maps, also unzip `Sanguine-Maps.zip` into the game folder. They show up in the game's own map list.
4. In the game, open **Settings > Gore** and scroll down to **Sanguine**.

**Only want part of it?** The first row there, *Sanguine does*, has four choices. They apply right away; the blood and gore already there is cleared:

| Choice | What you get |
|---|---|
| Blood and gore | Everything |
| Blood only | Fluid blood; the wounds are the game's own |
| Gore only | Sanguine's wounds; the blood is the game's own |
| Maps only | Just the maps and their machines, with the game's own blood and wounds |

The maps need Sanguine installed, whichever you choose. With the gore off, the machines still work, but things only Sanguine's gore can do (peeling skin, pulling out intestines) are left out.

**Game slow?** Keep *Drop extras when slow*, *Still blood sleeps* and *Skip blood out of sight* on, set *Map detail* to *Less* or *Least*, and lower *Flesh chunks kept* and *Organs kept*.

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
- Heads lose the part you hit. Teeth get knocked out, and jaws can be torn loose. A jaw breaks where you hit it.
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
- Torn-off arms and legs look like what took them off: a bullet, a shotgun, a blast, a fall or a machine.
- Animals in the newest game version bite pieces out of him, the bigger the animal the bigger the piece. The pieces come off in their jaws on strings of meat, and they eat him down to the bone.
- Ropes and winches pull parts off in stages, and a head can bring its spine along.
- Falls get worse with height, up to bursting apart.
- Burns blister, peel and char. Explosions, the hydraulic press and hanging have their own effects too.

## The maps

Every map has a hidden **Token**. Look at it from close by to find it. Each one also hides something stranger. Those are harder to find, and some only show up now and then.

Windows break into real shards of glass, whether you shoot them or throw a CARL through.
The machines can hurt you too, but only while the game's own *player injuries* are on. *Map hazards hurt you* turns that off.

### Pit Stop: a gas station on a rainy night
![Pit Stop](docs/guide/map_gasstation.png)
- Shoot the pumps, propane tanks and fuel cans: they leak, catch fire and blow up. Spilt fuel burns too.
- Throw a CARL through the windows.
- Cars drive past on the road. Put a CARL in their way, shoot a driver, or call a bad one at the post by the road.
- Anyone sliding down the road loses skin and leaves a red trail.
- Shoot the transformer on the power pole: the wire comes down, still live. The lever on the pole switches it off.
- The vending machines take your money. Keep pressing and one falls over.
- It rains, with lightning now and then. You can switch the rain off or turn its sound down in the menu.
- The rain slowly washes blood off the ground, much faster in the puddles, which turn red. Blood under the roofs stays. (Menu: "Rain washes blood away".)

### Plant 4: a slaughterhouse in the middle of nowhere
![Plant 4](docs/guide/map_slaughterhouse.png)
- Hang a CARL on one of the moving hooks.
- Push him into the band saw, the scald tank or the grinder.
- Walk into the dead cornfield beside it. Somebody is standing in there.
- The cicadas, flies and the windmill can be turned down in the menu (the flies have a setting of their own).

### Night Shift: a steel works
![Night Shift](docs/guide/map_factory.png)
- Start the conveyor into the press, the crusher, the shredder and the big fan at their own controls.
- The casting pit, the furnace and the ladle are full of molten metal, and the furnace is pouring. Hold him in the stream.
- Go out to the rail across the yard for the view over the canal. He fits over the railing.

### Hard Hat Area: a building site over the city, at golden hour
![Hard Hat Area](docs/guide/map_construction.png)
- Bare steel bars, a lift shaft, a table saw, a concrete mixer and wet concrete.
- The crane's remote: the red button drops the load, the left stick lets you drive the crane.
- Go up to the top floor and look west: the sun sets over a river and its bridge, with hot-air balloons and a big flock of starlings.

### Mind the Gap: a subway station
![Mind the Gap](docs/guide/map_subway.png)
- Go up to the ticket hall: a stained glass roof throws its colours on the floor, and the ceilings beside it show the stars.
- Walk the tunnels: sunlight falls through the street gratings into still, dripping water. Somebody lives in the passage between them.
- At the north end of the platform the roof has fallen in under an old skylight, and a wisteria has grown in with the morning sun: blossom overhead, ferns, a pool and butterflies. The plants bend under your feet and turn red where someone bleeds on them.
- An express train comes through. Send it early with the key on the platform, or stop it with the red handle.
- The third rails are live, and the escalator has teeth.

### Toe Tag: a hospital at sundown
![Toe Tag](docs/guide/map_morgue.png)
- Upstairs, the operating robot straps a CARL down. Pick operations on its touch screen, or choose **DO IT YOURSELF** to work it by hand. **TURN TABLE** turns the whole table with him on it: onto his side, his front, head up, head down, or round and round. **HANG HIM** hangs him up by his feet or his hands.
- It has 13 tools: saw, scalpel, gripper, drill, two injections, claw, cauterizer, acid, liquid nitrogen, stapler, hammer and defibrillator. The acid spreads by itself and dissolves him down to his bones, until nothing is left.
- Also try the lift, the cremator, the laundry's ironer and the MRI magnet.
- Across the road there is a field of flowers, with a pond and a swing under a willow. Press the swing to sit a CARL on it, then press again to push him.

### Slay Bells: a ski town at Christmas
![Slay Bells](docs/guide/map_snow.png)
- Its day goes round while you play, from the first sun to a night of northern lights. *Island, ski town: time of day* sets what it begins with.
- The snow is soft: you sink in, leave tracks and push it along in front of you.
- Ride the ski lift to the lodge, then come down by sled. There is also a giant snowball and an avalanche siren.
- Drive the snow groomer, or use the wood chipper and the snow blower.
- The ice on the pond breaks, icicles fall, and some of the presents explode.
- Santa hats can be put on CARLs.

### Last Resort: a tropical island resort
![Last Resort](docs/guide/map_resort.png)
- Its day goes round too, and something happens on the far beach after sunset.
- Sharks in the sea, piranhas in the river, a hippo in its pool; in the jungle poison frogs, a temple full of traps, a rope bridge and a man-eating plant.
- Drive the speedboat, the jet ski, the golf buggy and the seaplane yourself, and surf the big waves that break all round the island.
- The hotel has a spa, a sauna, a kitchen and a pool drain. None of them is safe.
- The volcano erupts, and the siren on the beach calls a tidal wave.

### Pier Pressure: a carnival on a pier
![Pier Pressure](docs/guide/map_pier.png)
- The big switch in the square turns the whole place into a nightmare.
- A roller coaster, a big wheel, a drop tower, a human cannon, a merry-go-round, bumper cars, a swinging ship and a spinning drum.
- Games: knife throwing, the high striker, a dunk tank (water, piranhas, acid or oil), whack-a-CARL and a giant claw machine.
- A magician, a ghost train, a big top with a lion, and a mirror maze that really shows you.
- In the nightmare, something swims under the pier.

### Event Horizon: an outpost on a planet falling into a black hole
![Event Horizon](docs/guide/map_planet.png)
- Things weigh little, and blood gathers into balls. The gravity machine in the main hall can switch gravity off, or turn it up far too high.
- Sharp crystals, acid pools, geysers and a rift full of lava.
- Every machine has a stand with buttons beside it. In the station: an airlock that can be pumped empty, a plug in the hangar wall, a centrifuge, lasers, a rail gun, cloning tubes, a teleporter, a pressure chamber, and a small black hole.
- Outside: a rocket (he can ride on its nose), a robot arm you drive yourself, meteors, and visitors in a saucer. There is a jetpack for you and one for him: hold jump in the air to fly.
- Stay away from the eggs in the den. What comes out of them grows, and it uses the vents.
- Something lives under the dust, and something else behind the stone gate.
- It is best not to touch anything in the greenhouse.

## Driving machines yourself

The surgeon, the crane, the groomer and everything that drives, floats or flies on the island can be driven by hand. **X** hands them back.

| | Keys |
|---|---|
| Surgeon | Mouse: move. Left button: work. Right button: closer. Wheel or number keys: tool. Q / E: turn the blade. T: turn him over. Arrow keys: turn and tilt the table. L: lights |
| Crane | W A S D: move. E / Q or wheel: up and down. Shift: faster. Left button: let go. R: next load. V: view |
| Groomer | W A S D: drive. Shift: faster. Left button: horn. V: view |
| Robot arm | A / D: turn. W / S: out and in. Q / E: up and down. Shift: faster. Left button: claw. Right button: squeeze |
| Speedboat, jet ski, golf buggy | W A S D: drive. Shift: faster. Left button: tie the nearest CARL on. Space: horn. V: view |

In VR, the sticks, triggers and grips do the same, and a board in front of you shows which is which. VR driving is new.

## Works well with

- **CARL Blood Colors**: the blood takes the colour you pick there.
- **CARL Strength, Stomp, Torment and Liquids**: what they do to a body uses Sanguine's wounds.
- **CARL Silly Cat and CARL Player Models**: paw prints instead of shoe prints.

## Something wrong?

Look in `BepInEx\LogOutput.log` for lines with `Sanguine`. If a part of it fails, the reason is there.
