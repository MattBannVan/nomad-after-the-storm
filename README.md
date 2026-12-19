<h1 align="center">Nomad: After the Storm</h1>

<p align="center"><b>Solar storms took the grid. The city fed us for a while. This is a third-person survival game about learning to live as nomads did: follow the herd, carry your shelter, and feed the youngest and the oldest.</b></p>

<p align="center">
  <a href="https://mattbannvan.github.io/nomad-after-the-storm/">Vision</a> ·
  <a href="https://mattbannvan.github.io/nomad-after-the-storm/reuse.html">What we reuse</a> ·
  <a href="https://mattbannvan.github.io/nomad-after-the-storm/plan.html">Plan</a> ·
  <a href="AGENTS.md">Working on it</a>
</p>

**Status: a fork with the first pieces in place, not yet a playable Nomad.** The simulation, world, items, crafting, colonists and saves come from [AFTERFALL](https://github.com/Ale-Newport/AfterFall) (MIT), whose own README follows below unchanged. On top of it this repository adds a six-chapter story in the simulation, a registry that maps what historical nomads used onto modern game items, an asset pipeline for Meshy and ElevenLabs that has not generated anything yet, and a queue of 23 work packages for Copilot, Claude and Grok, one of which is done. No Unity build of the fork has been made.

The [procedural art inventory and photorealism workflow](docs/PROCEDURAL_ART_WORKFLOW.md) lists the current visual categories and a proposed path for improving them.

```bash
./bootstrap.sh                 # agent harness, Unity build, asset library, tests
./bootstrap.sh --only tests --tests quick
```

| Stage | Script | Does |
|---|---|---|
| Agent harness | `scripts/setup/10-agent-harness.sh` | Checks tools and credentials, validates the work-package queue, lists what each agent can start |
| Unity build | `scripts/setup/20-unity-build.sh` | In-editor tests and a player build; skipped without a licensed Unity 6000.3.28f1 |
| Asset library | `scripts/setup/30-asset-library.sh` | Rebuilds the registry, emits recipes and the asset list, prints the Meshy and ElevenLabs plan; spends nothing |
| Testing | `scripts/setup/40-testing.sh` | Tooling tests, `.meta` check, headless simulation tests (`quick`, `fast` or `full`) |

---

<p align="center"><i>Upstream README (AFTERFALL)</i></p>

<p align="center">
  <img src="docs/media/afterfall-demo.gif" alt="AFTERFALL gameplay: the start camp, placing a foundation, a settlement with a recruited colonist and crops, the strategic view, a pump outpost by the lake, infected attacking, power shedding at night and the base after dark" width="720">
</p>

<h1 align="center">AFTERFALL</h1>

<p align="center"><b>An open-source 3D survival game where you go from scavenging alone in a ruined valley to running a powered, automated settlement with colonists, built in Unity 6 on a deterministic C# simulation.</b></p>

<p align="center">
  <a href="https://github.com/Ale-Newport/AfterFall/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/Ale-Newport/AfterFall/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/Ale-Newport/AfterFall/actions/workflows/codeql.yml"><img alt="CodeQL" src="https://github.com/Ale-Newport/AfterFall/actions/workflows/codeql.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/Ale-Newport/AfterFall/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/Ale-Newport/AfterFall?include_prereleases&sort=semver"></a>
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/github/license/Ale-Newport/AfterFall"></a>
  <img alt="Unity 6000.3 LTS" src="https://img.shields.io/badge/Unity-6000.3%20LTS-222c37?logo=unity">
  <img alt="C# 9 / .NET Standard 2.1" src="https://img.shields.io/badge/C%23-9-512bd4?logo=dotnet">
  <img alt="Platform: macOS | Windows" src="https://img.shields.io/badge/platform-macOS%20%7C%20Windows-lightgrey">
  <a href="https://github.com/Ale-Newport/AfterFall/discussions"><img alt="Discussions" src="https://img.shields.io/github/discussions/Ale-Newport/AfterFall"></a>
</p>

<p align="center">
  <a href="https://github.com/Ale-Newport/AfterFall/releases/latest"><b>Download for Windows and macOS</b></a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#architecture">Architecture</a> ·
  <a href="docs/PROGRESS.md">Progress</a> ·
  <a href="CONTRIBUTING.md">Contributing</a> ·
  <a href="https://github.com/Ale-Newport/AfterFall/discussions">Discussions</a>
</p>

You wake up alone in a quiet, ruined valley. You scavenge, build shelter, smelt metal, bring electricity back and automate production, then recruit survivors who haul, build, farm and defend with you. Everything (inventories, machines, power grids, colonist jobs, infected, saves) runs on one authoritative simulation that works with or without rendering, and 211 tests check it headlessly on Linux, Windows and macOS, including progression checks on generated worlds and two-day soak runs with saves and reloads.

> **Status: early playable prototype, `v0.1.1`, for macOS and Windows.** All 155 EditMode tests and 7 PlayMode tests pass in Unity 6000.3.28f1. The macOS build passes a scripted tour of every system with 0 failed checks and 0 logged errors at about 8.4 ms per frame on an Apple M2 Max, and the Windows build runs the same tour on a GitHub-hosted Windows runner (software rendering, so its frame times say nothing about real PCs). Nobody has played it by hand yet (the tour drives commands, not the mouse and keyboard), and the art is procedural. [docs/PROGRESS.md](docs/PROGRESS.md) lists exactly what is verified. Playtest reports are the most useful contribution right now.

| | |
|---|---|
| ![A small settlement by Dawson Farm: workbench, furnace, generator, crates and planter beds](docs/media/base_built.jpg) | ![Mara, a recruited colonist, tends the crops while the survivor looks on](docs/media/colonist_at_work.jpg) |
| ![Strategic view of the settlement with its machine panel and production orders](docs/media/settlement_strategic.jpg) | ![An electric pump outpost by the lake irrigating a planter bed](docs/media/pump_outpost.jpg) |
| ![A Wanderer and a Runner infected approaching the survivor](docs/media/infected.jpg) | ![The power grid at night: a battery bank runs three workshops while the lamp is shed first](docs/media/power_shedding.jpg) |
| ![Backpack and crafting window](docs/media/inventory_crafting.jpg) | ![The settlement at night](docs/media/night_at_base.jpg) |

_Every image is an unedited frame from the scripted tour of the macOS build (`tools/run-unity-checks.sh tour`). The GIF above is assembled from those frames._

## Quick start

**Play on Windows** (10 or 11, 64-bit): download `AFTERFALL-<version>-windows-x64.zip` from the [latest release](https://github.com/Ale-Newport/AfterFall/releases/latest), extract the whole folder and run `AFTERFALL.exe`. The build is not code-signed, so SmartScreen may warn the first time: choose **More info → Run anyway**.

**Play on macOS** (Apple silicon or Intel): download `AFTERFALL-<version>-macOS-universal.zip` from the same release and unzip it. The build is not notarized, so clear the download quarantine once before opening it:

```bash
xattr -dr com.apple.quarantine ~/Downloads/AFTERFALL.app
```

Then open `AFTERFALL.app`. On either system, choose **New Game** and press **F1** in game for help. Each download has a `.sha256` file to check it against.

**Develop** (needs Git LFS and the .NET 10 SDK; Unity is only needed to run the game): one command clones the project, sets up LFS and the commit hook, and runs the full simulation test suite.

```bash
git clone https://github.com/Ale-Newport/AfterFall.git && cd AfterFall && ./tools/setup-dev.sh && dotnet test tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj
```

To play from source, open the folder in Unity Hub with Unity 6000.3.28f1 and press **Play** (details in [Getting started](#getting-started)).

## Architecture

```mermaid
flowchart LR
    Input[Input System] --> Presentation
    subgraph Unity["Unity layer"]
        Presentation["Presentation<br/>views, player, cameras, UI Toolkit"]
    end
    subgraph Sim["Pure C# simulation (no UnityEngine, netstandard2.1)"]
        Services["GameSession commands<br/>Afterfall.Services"]
        Domain["Domain systems<br/>inventory, crafting, construction,<br/>industry, power, colony, threats"]
        World[("WorldState")]
        Persistence["Persistence<br/>versioned JSON saves"]
    end
    Presentation --> Services --> Domain --> World
    World -- typed events --> Presentation
    Persistence <--> World
```

The simulation is deterministic and engine-independent: a furnace keeps smelting whether or not its GameObject exists, and a save contains the world, not the scene. The same sources compile in Unity and in `tools/dotnet`, which is how CI tests them without a Unity license. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and the [architecture decision records](docs/decisions/).

## Design pillars

1. **Consequential survival.** Scarcity, preparation and danger. Death drops your gear where you fell.
2. **Transformative progression.** Knowledge unlocks new capabilities (furnaces, electricity, pumps), and you unlock it by doing things in the world, not by grinding XP.
3. **Interconnected simulation.** Inventories, machines, power networks, construction, threats and saves all run on one authoritative world state, whether or not anything is rendered.
4. **Accessible strategy.** A strategic camera lets you inspect and direct your settlement. It does not grant omniscience, and it does not teleport materials.

## What is in the prototype

| Area | Implemented |
|---|---|
| World | Three deterministic worlds. **The Kessel Basin** (default, 64 × 64 km, generated in chunks as you travel): mountains with snow, moorland, a lake district, red badlands, farmland, marshes, a coast, twelve towns and villages, rivers with bridges, and the London-sized metropolis of Kesselmouth (towers, terraces, docks, parks). **Greater Millbrook** (2 × 2 km): the start valley, the Kessel river and reservoir with two bridges, the towns of Ashford and Eastgate (about 220 enterable buildings), the mountain village of Pinecrest, two farms, a lodge, a research station, a freight line and ~13,000 harvestable trees, rocks and plants, streamed around the survivor (terrain tiles, node views and a moving NavMesh window). **Millbrook Valley** (512 m): the original compact start with 6 points of interest plus a starting camp |
| Buildings and doors | Single-storey houses, shops, clinics, garages, warehouses, barns and cabins with furnished, lootable interiors; a three-storey apartment block (stairs, flats, a corner shop) in Millbrook, Ashford and Eastgate. Doors open, lock with keys found in the world and break under attack |
| Vehicles | A sedan, a pickup and a quad bike, and parked cars around the world: doors, trunks, gloveboxes and hoods to open, keys, locks, abstract hotwiring, wheel physics, gas station pumps and jerrycans, repairs, saved where you park them; burnt-out wrecks are salvaged for scrap |
| Map | World map (M) drawn from the world data, with fog of war, labels, a waypoint and custom markers; minimap and waypoint marker on the HUD |
| Creative and debug | Creative mode, and developer tools for any game (F6): item browser and spawner over the whole catalogue, vehicle spawner, teleports, time and weather, diagnostics; free flight (F7) |
| Characters | Skinned human models made from MakeHuman's CC0 assets (survivor, colonists and infected), animated procedurally |
| Survivor | Third-person movement: walk, run, stamina-limited sprint, crouch, jump. Health, stamina, hunger, thirst, body warmth, carry weight, death and respawn with recoverable belongings |
| Cameras | Cinemachine 3 shoulder camera with collision and zoom. Tab switches to a strategic view with pan, rotate and zoom |
| Items | 37 items in 8 categories, with stacking, weight limits, durability, filters and a reservation-based transactional inventory |
| Crafting | 21 data-driven recipes: hand crafting, workbench and campfire stations, and machine processing |
| Construction | 19 buildable structures. Ghost preview, snapping (foundations, walls, roofs), rotation, explained placement validation, blueprint → delivery → construction work, repair and demolition |
| Industry | Stone furnace (burns fuel), powered machine workshop, electric water pump. Explicit machine states with reasons. Semi-automatic pull/push from adjacent crates |
| Electricity | Generators (fuel cans or charcoal), power poles, lamps, battery banks and lightning rods. Graph networks, priority load shedding, fuel burned in proportion to load, broken components drop off the grid until repaired |
| Weather | Clear, overcast, rain and thunderstorm fronts with foretold storms and cold snaps. Lightning damages and then breaks exposed poles, lamps and generators; rain waters crops and hides you from the infected; cold snaps are fought with campfires, roofs and hot food. Procedural rain, lightning, thunder and wind |
| Technology | Survival → Agriculture → Metalworking → Electrification → Water Works, unlocked by world activity |
| Threats | Wanderer and Runner infected: vision, hearing and occlusion; investigate, chase, attack and search states; NavMesh movement. They batter walls and barricades that block them, and hunt colonists too. A threat director with fair spawning, night pressure and announced attacks on noisy bases |
| Colony | Two recruitable survivors (each needs a free bedroll). A job board that hauls blueprint materials, builds, stocks machine inputs and fuel, stores products, refuels generators and fires, and gathers wood, stone, fiber and food in gathering areas marked in the strategic view (fetching tools from storage). Assignment by priority, preference, skill and distance. Reservation-backed hauling that never loses items. Colonists eat, sleep, warm up at fires, flee and can die. Strategic colony panel |
| Agriculture | Seed potatoes, planter beds, hand watering or pump irrigation, growth and harvest with seeds returned |
| Audio | Fully procedural soundscape (no third-party audio) with optional captions for important sounds |
| Persistence | Versioned JSON saves with SHA-256 checksums, migrations, validation, atomic writes and automatic backup recovery. Quick save, autosave and save slots |
| UI | UI Toolkit HUD, backpack and crafting, containers, machine and generator panels, construction menu, strategic overview, main and pause menus, settings with key rebinding |

## Industrial progression (the prototype chain)

```
fiber → rope ┐
branches/stone ─┴→ stone axe → logs → workbench → planks → shelter
iron ore (quarry, pickaxe) + workbench ⇒ Metalworking → furnace → iron ingots
generator schematic (Ridge Substation) + 2 ingots ⇒ Electrification
generator (+ fuel cans / charcoal) ⇢ cables ⇢ machine workshop → gears → mechanical parts, pipes, motors
4 gears machined ⇒ Water Works → electric water pump → clean water
```

## Technology stack

- Unity **6000.3.28f1** (6.3 LTS), Universal Render Pipeline 17.3.0
- C# 9: pure .NET Standard 2.1 simulation assemblies plus a Unity presentation assembly
- Input System 1.19.0 (actions defined in code, rebindable), Cinemachine 3.1.7, AI Navigation 2.0.14, UI Toolkit, Newtonsoft JSON 3.2.2
- Unity Test Framework 1.6.0 (EditMode + PlayMode), NUnit
- Git + Git LFS (binary art and audio); GitHub Actions for tests on three operating systems, lint, CodeQL, secret scanning, dependency audits and releases

## Requirements

- Unity Hub with **Unity 6000.3.28f1** (another 6000.3.x patch should also work) and the macOS or Windows build support module
- macOS (Apple silicon or Intel) or Windows 10/11, keyboard and mouse
- Optional, for headless verification: .NET SDK 10, Python 3

## Getting started

```bash
git clone https://github.com/Ale-Newport/AfterFall.git && cd AfterFall && ./tools/setup-dev.sh
```

`setup-dev.sh` enables Git LFS for this repository only and installs the commit-msg hook.

1. Open the folder in Unity Hub (**Add project from disk**) using Unity 6000.3.28f1.
2. On first import, the editor opens `Assets/_Afterfall/Scenes/Main.unity` and validates the content files.
3. Press **Play**, or use **AFTERFALL → Play Main Scene** (⌘⇧P / Ctrl+Shift+P).
4. Choose **New Game**, pick a difficulty and start.

To build a standalone player, use **AFTERFALL → Build → macOS / Windows (64-bit)**, or run:

```bash
"/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity" -batchmode -quit -projectPath . -executeMethod Afterfall.EditorTools.BuildCommands.BuildMacOS -logFile -
```

## Controls

| Action | Default |
|---|---|
| Move / sprint / walk / crouch / jump | WASD / Shift / Alt / C or Ctrl / Space |
| Aim (face the view: strafe and backpedal) | Hold right mouse button |
| Look / zoom | Mouse / wheel |
| Interact (hold to build) / demolish your structure | E / hold X |
| Attack, harvest or throw a held stone | Left mouse button |
| Hotbar / drop held item | 1–8 / Q |
| Backpack and crafting | I |
| Construction menu / rotate blueprint / cancel | B / R or wheel / right mouse button |
| Strategic view | Tab (WASD pan, Q/E rotate, wheel zoom, left-click select) |
| World map / minimap zoom | M / = and - |
| Vehicle part under the crosshair (door, trunk, glovebox, hood, filler) / its second action | E / F |
| Vehicle: get out / engine (hold to hotwire) / handbrake / vehicle window | E / F / Space / R |
| Gas station pump | E at the pump |
| Door: open / lock with its key | E / R |
| Creative and developer panel / free flight | F6 / F7 |
| Quick save / quick load | F5 / F9 |
| Performance overlay / help / menu | F3 / F1 / Esc |

Every binding can be changed in **Settings → Key bindings**. F1 and the creative panel's Controls tab list your current keys; the full tables are in [docs/CONTROLS.md](docs/CONTROLS.md) (Spanish: [docs/CONTROLES.md](docs/CONTROLES.md)).

## Testing

```bash
dotnet test tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj
```

This runs the EditMode test suite (254 tests) headlessly, as CI does on Linux, Windows and macOS: inventory conservation, reservations, crafting, construction, machines, power, AI, threats, weather and warmth, world generation, saves and colonist jobs, farming, full gameplay-loop scenarios, progression reachability on generated worlds and long soak runs with save and reload.

With Unity installed and licensed, `tools/run-unity-checks.sh` runs the same suite inside Unity, the PlayMode smoke tests, a macOS build and the scripted tour (screenshots, frame times and an error count in `Logs/unity-checks/`). See [docs/TESTING.md](docs/TESTING.md).

## Documentation

- [docs/GDD.md](docs/GDD.md): implementation-oriented game design
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): modules, dependency rules, simulation flow
- [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md): phases and acceptance criteria
- [docs/PROGRESS.md](docs/PROGRESS.md): what is done, verified, partial or missing
- [docs/TESTING.md](docs/TESTING.md) and [docs/CONTENT_PIPELINE.md](docs/CONTENT_PIPELINE.md)
- [docs/decisions/](docs/decisions/): architecture decision records
- Kessel Basin reconstruction — [playable changes and map tooling](docs/world/WORLD_MASTER_PLAN.md), [coverage survey](docs/world/COVERAGE.md), [performance comparison](docs/performance/BENCHMARKS.md)
- World expansion: [audit](docs/WORLD_EXPANSION_AUDIT.md), [roadmap](docs/WORLD_EXPANSION_ROADMAP.md), [progress](docs/WORLD_EXPANSION_PROGRESS.md), [world generation](docs/WORLD_GENERATION.md), [vehicles](docs/VEHICLE_SYSTEM.md), [map](docs/MAP_SYSTEM.md), [creative and debug mode](docs/CREATIVE_DEBUG_MODE.md), [character pipeline](docs/CHARACTER_PIPELINE.md), [interiors](docs/INTERIORS.md), [animation](docs/ANIMATION.md), [controls](docs/CONTROLS.md), [realism overhaul playtest](docs/PLAYTEST_REALISM_OVERHAUL.md)
- [docs/ASSET_LICENSES.md](docs/ASSET_LICENSES.md), [docs/ASSET_PROVENANCE.md](docs/ASSET_PROVENANCE.md) and [CHANGELOG.md](CHANGELOG.md)

## Contributing

Contributions are welcome through forks and pull requests; every pull request is reviewed and approved by the maintainer before it merges. Start with [CONTRIBUTING.md](CONTRIBUTING.md), pick a [`good first issue`](https://github.com/Ale-Newport/AfterFall/labels/good%20first%20issue) or [`help wanted`](https://github.com/Ale-Newport/AfterFall/labels/help%20wanted) issue, or share a playtest in [Discussions](https://github.com/Ale-Newport/AfterFall/discussions). Please follow the [Code of Conduct](CODE_OF_CONDUCT.md), and report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## License

AFTERFALL is released under the [MIT License](LICENSE). Files derived from Unity's 3D (URP) template (project settings, URP pipeline assets and the URP-derived base materials) remain under the [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license); see [NOTICE](NOTICE) and [docs/ASSET_LICENSES.md](docs/ASSET_LICENSES.md).
