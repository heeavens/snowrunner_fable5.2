# БЕЗДОРОЖЬЕ: Великие Озёра — Кедровый Ручей

An original off-road trucking game for Unity 6.6 (URP). It covers one complete region, Кедровый Ручей (Cedar Creek, Michigan), and all in-game text is Russian.

## Running it

1. Open `snowrunner/` in Unity 6000.6.6f1.
2. Open `Assets/Game/Scenes/CedarCreek.unity` and press Play. The game starts at the title menu.

The world is generated, not hand-edited. To rebuild everything from source, run the `Offroad` menu items in order:

| Menu item | What it does |
|---|---|
| 1. Setup Assets | Texture import settings, mud, snow and water materials, terrain layers, sky, generated foliage and water textures |
| 2. Build Vehicle Prefabs | Trucks, trailers and cargo from the Blender FBX files |
| Generate Vegetation | Procedural spruce, pine, maple, birch, dead trees, bushes and grass |
| 3. Build World | Terrain, roads, river, swamp, soft mud and snow layer, forests, buildings, zones, map texture, game systems (about 90 s) |
| 4. Setup UI | Fonts, panel settings, icons |
| 5. Prepare Audio | Cuts the Freesound recordings into seamless loops and one-shots |

`Offroad/Build Physics Test Track` builds a small test scene for vehicle tuning.

## Building

`Offroad/Build macOS` writes `Build/Bezdorozhye.app` (Apple Silicon). Close the editor and the same build runs in batch mode:

```bash
/Applications/Unity/Hub/Editor/6000.6.6f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath snowrunner -executeMethod Offroad.EditorTools.BuildScript.BuildMac
```

Resolution and window mode are under Настройки → Графика: «Как у экрана» or a fixed size (HD, Full HD, QHD, 4K and 16:10 sizes that fit the display). In the editor the Game view sets the size, so the option only takes effect in a build.

Launching the built game with `-benchmark` plays a scripted session in a 1920×1080 window and doesn't write the save or settings files. It records frame times, screenshots and logged errors, writes `bench_report.txt` (to `-benchOut <dir>`, or the save folder by default), then quits.

The Blender source files are in `BlenderSource/` (trucks, trailers and cargo, structures).

## Controls (keyboard / gamepad)

| Action | Key | Gamepad |
|---|---|---|
| Throttle / brake (hold brake at a stop to reverse) | W / S | RT / LT |
| Steer | A / D | Left stick |
| Handbrake | Space | RB |
| AWD | Q | LB |
| Diff lock | X | L3 |
| Low gear / high gear | Z / V | D-pad ← / → |
| Winch (aim, then LMB or E to hook) | F | Y |
| Winch reel in / pay out | L.Shift / L.Ctrl | X |
| Couple trailer | T | R3 |
| Zone action (garage, load, unload, fuel, repair) | E | A |
| Map and contracts | M / Tab | View |
| Camera mode / horn / lights | C / H / L | |
| Recover to garage ($400) | Backspace | |
| Pause | Esc | Menu |

## Game loop

Explore, climb the 4 watchtowers to reveal the map and contracts, then accept contracts on the map. Load cargo at the warehouse, sawmill, logging site or quarry, deliver it, and earn money and XP. Rank up to unlock upgrades and trucks, and find the hidden upgrades and the abandoned heavy truck. Finishing all 13 contracts and tasks shows the region-complete screen.

Contracts change the world:

- Completing «Старый мост» rebuilds the bridge.
- Completing «Свет для Кедрового Ручья» restores the power line.
- Completing «Топливо для карьера» opens the quarry fuel station.

## Trucks (original models in Blender, inspired by real vehicle classes)

| Truck | Class | Drive | Notes |
|---|---|---|---|
| Бизон К15 | Lifted 90s 4x4 pickup (scout) | Selectable AWD, low range; diff lock is a hidden upgrade | 1 cargo slot, winch, highway / AT / off-road / mud tyres |
| Атлант 2070 | 70s medium conventional 4x4 | Selectable AWD and diff lock, low range | Flatbed (4) or fuel tank |
| Магнум МХ95 | 80s heavy 6x4 tractor | No AWD, diff lock; low range via gearbox upgrade | Flatbed (6), fifth wheel, log carrier; found abandoned at the quarry |

The in-game names are data in `TruckCatalog.cs` and can be changed there.

## Key systems

- **Deformable soft ground** (`World/SoftGround.cs`): the terrain is the hard bottom, and a mud or snow thickness field sits on top in 15 cm cells. Tyres compact it when load exceeds its bearing capacity, spinning tyres dig it out, and displaced soil forms berms. Ruts persist for the session.
- **Vehicle physics** (`Vehicles/VehicleBody.cs`, `Truck.cs`):
  - Multi-ray tyre contact against the tyre's circular profile.
  - An implicit stick/slip traction solver, so locked diffs, AWD and wheelspin all come from the same maths.
  - A per-surface and per-tyre grip table.
  - Mud drag, rut resistance and belly drag when the chassis is grounded in mud.
  - Buoyancy and water drag, and an engine that floods when the air intake goes under water.
  - A torque converter, automatic, low and high gear modes, fuel burn and component damage.
  - Anti-roll bars.
- **Winch** (`Vehicles/Winch.cs`): anchors on trees, poles, rocks and other vehicles; a force-limited drum with slip.
- **Rendering**: custom URP shaders for mud and snow (churn, wetness, puddles), murky river water with refraction and foam, vehicle paint with procedural mud build-up, wind-blown foliage, and full-screen height fog.

## Assets and licences

- **Textures and sky:** Poly Haven, CC0.
- **Font:** PT Sans and PT Sans Narrow by ParaType, under the SIL OFL.
- **Sounds:** Freesound field recordings. Most are CC0; four need attribution, which appears in the in-game Credits screen:
  - sketchy.dog (CC BY 4.0)
  - byjoshberry (CC BY 4.0)
  - YleArkisto (CC BY 4.0)
  - jessepash (CC BY 3.0)
