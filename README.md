# WarehouseIQ: Autonomous Logistics Simulator

**A Unity + C# strategy and simulation game about running a robot-powered warehouse.**
Direct a fleet of autonomous robots through a six-minute work shift: they plan routes with
**A\***, avoid each other with **cell reservations**, recharge when their batteries run low, and
take orders from a **task scheduler** that you control. Keep the service level high as orders
arrive faster and faster.

![WarehouseIQ dashboard during a shift](Screenshots/03_robots_completing_orders.png)

![Gameplay](Screenshots/gameplay.gif)

> CSI 3380 (Game Design) Project 3. The Game Design Document is in
> [`Game_Design_Document/`](Game_Design_Document/).

---

## Features

- **Autonomous robots** with an explicit finite state machine: Idle, Parking, Traveling to
  Inventory, Collecting, Delivering, Returning to Charger, Charging, Waiting.
- **Custom A\* pathfinding** on a 30×16 grid: binary-heap open set, admissible Manhattan
  heuristic, one-way aisles, graceful handling of unreachable goals, optional route lines.
- **Collision avoidance**: one robot per cell (reservation table), detours, side-steps and a
  head-on yield rule to break deadlocks.
- **Two scheduling strategies**, switchable live: First In, First Out, and a
  priority / urgency / distance / battery scoring scheduler.
- **Battery management**: drain while driving, carrying and lifting; four shared charging pads;
  battery-aware task assignment; manual "Send to Charger".
- **Orders and inventory**: Poisson order arrivals that speed up during the shift, normal and
  urgent orders with deadlines, reserved stock so no package is claimed twice.
- **Real-time analytics dashboard**: 12 live KPIs, shift targets, a deliveries chart, a robot
  fleet panel and an operations log, all computed from simulation data.
- **Player control**: pause, 0.5×–8× speed, restart, select robots, expedite orders, switch
  strategies, close lanes to force re-routing, three difficulties, win/lose results.
- **Persistence**: JSON profile (high score, best rates, history) and CSV shift reports.
- **Procedural everything**: low-poly visuals from primitives and code-synthesized audio, so
  there are no external assets.
- **Tested**: 62 Edit Mode + 5 Play Mode tests in Unity, a 240-shift collision/deadlock stress
  test, and a reproducible 180-shift algorithm benchmark.

## Technology

| Area | Tools |
|---|---|
| Engine | Unity 6 (6000.6.0f1), built-in render pipeline |
| Language | C# 9 |
| UI | Unity IMGUI, generated entirely from code |
| Tests | Unity Test Framework (NUnit), Edit Mode and Play Mode |
| Tooling | .NET 8 headless runner (benchmark and stress test), Python + matplotlib (charts), GitHub Actions |
| Builds | macOS (Apple silicon), WebGL |

## How to play

Pick a difficulty and a scheduling strategy, then press **Start Shift**. Meet both targets
(percent of orders delivered and percent on time) before the clock runs out.

| Action | Control |
|---|---|
| Pause / resume, restart | Space, R (or the top-bar buttons) |
| Simulation speed 0.5×–8× | 1–5 |
| Switch scheduling strategy | Tab |
| Select a robot / cycle robots | Left click, [ and ] |
| Send the selected robot to charge | C |
| Expedite an order | "Expedite" in the order list |
| Show A\* routes | P |
| Close / reopen a lane | B, then click a floor cell |
| Zoom / pan | Mouse wheel / right-drag or WASD |
| Photo mode, mute, help | U, M, H |

## Architecture

![Architecture](Documentation/Architecture_Diagram.svg)

The simulation core (`Assets/WarehouseIQ/Scripts/Core`) is plain C# with **no Unity
dependency** and is **deterministic** (fixed 0.1 s step, seeded random numbers). The Unity layer
(`Scripts/Runtime`) only renders it and forwards player commands; the core reports back through
C# events. Editor scripts (`Scripts/Editor`) generate the scene, materials and robot prefab, and
run the build and test pipeline.

More detail: [Technical_Architecture.md](Documentation/Technical_Architecture.md),
[Robot state machine](Documentation/Robot_State_Machine.svg),
[Order fulfillment flow](Documentation/Order_Fulfillment_Flow.svg).

## A\* pathfinding in one paragraph

Each search keeps `g(n)` (cost so far, 10 per step), `h(n) = 10 × Manhattan(n, goal)` (estimated
cost left) and `f(n) = g + h` (estimated total). Cells come off a binary min-heap in order of `f`,
ties going to the smaller `h`. Manhattan distance never overestimates on a 4-way grid, so the path
is optimal. A test checks this against BFS on 1,500 random cell pairs. Full explanation with a
worked example: [Algorithm_Explanation.md](Documentation/Algorithm_Explanation.md).

## Task scheduling in one paragraph

Every 0.5 s the scheduler matches pending orders to free robots. **FIFO** serves the oldest order
with the first free robot. **Priority + Distance** scores every pair with
`100·H + 40·U − 2·d + 0.2·(B − R)` (priority, deadline urgency, distance, battery margin) and
assigns greedily. Both refuse a robot whose battery can't cover the trip, the drive to a charger
and an 8% reserve.

## Performance comparison

![Strategy comparison](Performance_Data/strategy_comparison_chart.png)

180 seeded shifts, with the same order stream for both strategies and no player input:

| Difficulty | Avg delivery time (FIFO → P+D) | On-time rate (FIFO → P+D) | Shifts meeting targets (FIFO → P+D) |
|---|---|---|---|
| Easy | 30.6 s → 27.1 s | 98.3 % → 99.5 % | 90 % → 93 % |
| Normal | 42.5 s → 37.6 s | 90.8 % → 92.5 % | 50 % → 70 % |
| Hard | 66.7 s → 46.0 s | 58.7 % → 77.7 % | 10 % → 30 % |

The scored scheduler helps most under heavy load and barely matters when robots are idle. Raw data,
method and limitations: [Performance_Analysis.md](Documentation/Performance_Analysis.md).

## Getting started

### Play
- **macOS**: build it yourself (below), or download the app from the repository's Releases page
  if one is published.
- **Browser**: the WebGL build in `Playable_Build/WebGL` can be served by any static web server, for
  example `python3 -m http.server` inside that folder, then open `http://localhost:8000`.

### Open the Unity project
1. Install **Unity 6000.6.0f1** (or a newer Unity 6 release) through Unity Hub.
2. Unity Hub → **Add → Add project from disk** → select `Unity_Project/`.
3. Open `Assets/WarehouseIQ/Scenes/Warehouse.unity` and press **Play**.
   If the scene is missing, it is regenerated automatically (or use **WarehouseIQ → Rebuild Scene and Assets**).

### Run the tests
- In Unity: **Window → General → Test Runner**, then run **EditMode** and **PlayMode**.
- One-click pipeline (scene generation, both test suites, macOS build, screenshot capture, WebGL build):
  **WarehouseIQ → Run Full Pipeline**. Results go to `Unity_Project/Automation/`.
- Without Unity (core only, .NET 8 SDK):
  ```bash
  dotnet run --project Tools/TestShim/CoreTests.csproj            # edit-mode tests for the core
  dotnet run --project Tools/HeadlessRunner/HeadlessRunner.csproj -- stress 40
  dotnet run --project Tools/HeadlessRunner/HeadlessRunner.csproj -- benchmark 30 Performance_Data
  python3 Tools/analysis/make_comparison_chart.py
  ```

### Build
**WarehouseIQ → Build → macOS App / WebGL**, or in batch mode:
```bash
<Unity> -batchmode -quit -projectPath Unity_Project -executeMethod WarehouseIQ.EditorTools.BuildScript.BuildMac
```

## Project structure

```
WarehouseIQ/
├── Unity_Project/
│   └── Assets/WarehouseIQ/
│       ├── Scripts/Core/        simulation (grid, A*, robots, orders, scheduling, analytics, save data)
│       ├── Scripts/Runtime/     Unity presentation (GameManager, views, dashboard, audio, saving)
│       ├── Scripts/Editor/      scene/asset generation, builds, automation pipeline
│       ├── Tests/EditMode/      NUnit unit tests
│       ├── Tests/PlayMode/      scene-level tests
│       └── Scenes/ Materials/ Prefabs/   generated by SceneBuilder
├── Game_Design_Document/        GDD (.docx and .pdf)
├── Documentation/               architecture, algorithms, testing report, performance analysis, diagrams
├── Performance_Data/            benchmark CSVs and chart
├── Screenshots/                 screenshots and the gameplay GIF from the running game
├── Tools/                       headless runner, .NET test runner, analysis scripts
├── Career_Materials/            project summaries
└── .github/workflows/           CI for the simulation core
```

## Current limitations

- Robots reserve only their next cell; there is no planning over time, so some waiting at busy
  junctions is normal.
- The scheduler is greedy and doesn't re-assign orders already in progress.
- One level, one package per trip, simplified inventory.
- The deadlock handling is heuristic: no permanent deadlock appeared in 240 stress-test shifts,
  but that is test evidence, not a proof.

## Future improvements

Cooperative / space-time A*, optimal assignment (Hungarian algorithm), batch picking, predictive
charging, more warehouse environments, a level editor, replays, and co-op or competitive modes.
See the GDD and the technical documentation for details.
