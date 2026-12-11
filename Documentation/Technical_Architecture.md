# WarehouseIQ: Technical Architecture

![Architecture diagram](Architecture_Diagram.svg)

## 1. Big picture

WarehouseIQ is split into two layers, each in its own Unity **assembly definition**:

| Assembly | Folder | Depends on | Purpose |
|---|---|---|---|
| `WarehouseIQ.Core` | `Assets/WarehouseIQ/Scripts/Core` | nothing (`noEngineReferences: true`) | The whole simulation: grid, A*, robots, orders, scheduling, battery, inventory, analytics, scoring, save data |
| `WarehouseIQ.Runtime` | `Assets/WarehouseIQ/Scripts/Runtime` | Core + UnityEngine | Presentation: 3D view, dashboard, input, camera, audio, file I/O |
| `WarehouseIQ.Editor` | `Assets/WarehouseIQ/Scripts/Editor` | Core, Runtime, UnityEditor, Test Runner | Generates the scene/assets, builds players, runs the verification pipeline |
| `WarehouseIQ.Tests.EditMode` | `Assets/WarehouseIQ/Tests/EditMode` | Core, Runtime, NUnit | Unit tests |
| `WarehouseIQ.Tests.PlayMode` | `Assets/WarehouseIQ/Tests/PlayMode` | Core, Runtime, NUnit | Tests that load the real scene |

**Why keep the core free of Unity?**
- It can be unit tested quickly, and it can even run outside Unity. The same core runs in the
  headless benchmark in `Tools/HeadlessRunner`.
- The simulation is **deterministic**: fixed 0.1 s time step, seeded random numbers, and robots
  updated in ID order. The same seed plus the same player actions always gives the same result.
  That is what makes the algorithm comparison fair and the tests repeatable.
- The compiler enforces the rule that rendering code cannot change simulation state, because
  the core cannot even see Unity types.

## 2. Simulation core

| Class | Responsibility |
|---|---|
| `ShiftSimulation` | Owns every subsystem. `Step(dt)` runs order generation, scheduling, robot updates, deadline checks, analytics and the end-of-shift check. `Advance(realDt)` uses a fixed-step accumulator so frame rate does not change results. Raises C# events for the UI. |
| `ShiftConfig` | Every balance number in one place: difficulty presets, arrival rates, deadlines, battery model, thresholds. |
| `WarehouseGrid`, `GridNode`, `GridPosition` | Grid representation, walkability, one-way aisle rules, temporary lane blocks (with a `Version` counter so paths can detect stale data). |
| `WarehouseLayout` | The level as an ASCII map, plus generation of the 108 storage locations. |
| `AStarPathfinder`, `MinHeap<T>` | A* search with a binary-heap open set and reusable buffers. |
| `DistanceField`, `DistanceCache` | Reverse-BFS distance maps for O(1) distance lookups in the scheduler. |
| `RobotAgent` | One robot: data, finite-state-machine logic, driving, waiting and deadlock handling, battery use and statistics. |
| `RobotStateMachine` | The legal transition table, "busy" states and display names. |
| `ReservationTable` | Cell reservations (collision avoidance). |
| `ChargingStation` | One charging pad that one robot at a time can claim. |
| `WarehouseOrder`, `OrderManager` | Order data, Poisson arrival generation, the FIFO queue, assignment, release and expediting. |
| `InventoryManager`, `StorageLocation` | Stock per location, reservations, picks and restocking. |
| `ITaskScheduler`, `FifoScheduler`, `PriorityDistanceScheduler`, `SchedulingMath` | The two strategies (Strategy pattern) plus shared battery and ETA math. |
| `AnalyticsTracker`, `MetricsSnapshot` | Live metrics and a 5-second history for charts. |
| `ScoreCalculator` | Delivery points and penalties. |
| `ShiftResult`, `CsvReportBuilder` | Final results, per-robot stats and CSV text. |
| `PlayerProfile` | Saved records and validation rules. |

## 3. Presentation layer

| Class | Responsibility |
|---|---|
| `GameManager` | Game phases (MainMenu, Playing, Paused, Results), simulation speed (0.5×–8×), player commands, event log, saving. A live, unscored demo shift runs behind the main menu. |
| `WarehouseView` | Builds the 3D warehouse from the grid using primitives and shared materials. Keeps stock boxes, lane barriers and robots in sync through core events. |
| `RobotView` | Smooth movement and rotation, status light, battery bar, carried package, selection ring, A* path line and destination marker. It only **reads** from `RobotAgent`. |
| `DashboardUI`, `UITheme` | The IMGUI operations console: top bar, orders panel, analytics panel, fleet cards, robot details, world labels, menu, results and help. Also handles all input (keyboard, mouse picking, zoom, pan) through IMGUI events, so the project does not depend on a particular input package. |
| `CameraRig` | Isometric orthographic camera that frames the floor inside the free area between the panels. |
| `AudioManager` | Procedurally synthesized ambient loop and sound effects (no audio files). |
| `SaveManager`, `ReportExporter` | JSON profile in `Application.persistentDataPath`, and the CSV shift report. |
| `AutoCapture` | Optional screenshot tour, used only with the `-autocapture` command-line flag. |

## 4. Communication between layers

- **Calls downward.** The UI calls `GameManager` methods (for example `ExpediteOrder`,
  `SendSelectedRobotToCharge`, `ToggleLaneBlock`), and `GameManager` calls `ShiftSimulation`.
  The UI never changes simulation state directly.
- **Events upward.** `ShiftSimulation` raises `OrderCreated`, `OrderAssigned`, `PackagePicked`,
  `OrderCompleted`, `OrderBecameOverdue`, `RobotStateChanged`, `RobotChargeComplete` and
  `ShiftEnded`. `GameManager` turns those into log lines, sounds and the results screen.
  `WarehouseView` listens to `InventoryManager.StockChanged` and `WarehouseGrid.LaneBlockChanged`.
- **Polling for display.** Positions and numbers that change every frame (robot positions, KPI
  tiles) are read each frame. That is simpler and cheaper than raising an event for every
  small change.

## 5. Data persistence

- **Profile** (`warehouseiq_profile.json`): selected difficulty and strategy, high score, best
  completion rate, best average delivery time, shifts played and won, and the last 20
  `ShiftResult`s with per-robot stats. It is serialized with Unity's `JsonUtility`, which
  needs `[Serializable]` classes with public fields, so the save classes are kept simple.
- **Location**: `Application.persistentDataPath`. On macOS that is
  `~/Library/Application Support/WarehouseIQ/WarehouseIQ/`.
- **Safety**:
  - a missing file gives a default profile;
  - an empty, corrupt or invalid file is copied to `*.corrupt` and defaults are used;
  - `PlayerProfile.Sanitize()` repairs out-of-range values and rejects unknown save versions;
  - saves are written to a `.tmp` file first and then swapped in, so a crash mid-save cannot
    leave a half-written file.
- **Reports**: "Export Shift Report (CSV)" on the results screen writes
  `Reports/WarehouseIQ_shift_<timestamp>.csv`. It contains a summary block, one row per order
  (all timestamps, robot, late or not) and one row per robot.

## 6. Scene and asset generation

`SceneBuilder` (menu **WarehouseIQ → Rebuild Scene and Assets**) creates:
- every material (Standard shader, GPU instancing on) and the `MaterialLibrary` asset;
- the `Robot` prefab, with all `RobotView` references assigned;
- `Scenes/Warehouse.unity`, containing the lights, the camera with `CameraRig`, the `Warehouse`
  object with `WarehouseView`, and "Game Systems" with `GameManager`, `DashboardUI`,
  `AudioManager` and `AutoCapture`, all wired together;
- the Build Settings scene list and player settings (1600×900 window, linear color, WebGL
  gzip with decompression fallback).

`ProjectBootstrap` regenerates the scene automatically if it is ever missing. The static
warehouse geometry is built at runtime from the same grid data the simulation uses, so the
visuals can never disagree with the pathfinding grid.

## 7. Important design decisions

| Decision | Reason | Trade-off |
|---|---|---|
| Custom A* instead of Unity NavMesh | Grid logic matches the warehouse; full control of costs, one-way rules and reservations; testable without Unity | More code to maintain |
| Grid-cell reservations for collisions | Simple, provably prevents shared cells | Robots wait instead of smoothly avoiding each other; no time-window planning |
| One-way narrow aisles | Removes most head-on deadlocks (found by the stress test) | Some routes are longer (see the A* example: 11 steps instead of 7) |
| Greedy scoring scheduler | Fast, explainable, handles priority, urgency, distance and battery together | Not globally optimal |
| Deterministic fixed step | Fair comparisons, repeatable tests and bugs | Must keep update order fixed |
| IMGUI dashboard built in code | No hand-placed UI assets; identical in editor, macOS and WebGL | Less flexible styling than uGUI or UI Toolkit |
| Primitives and procedural audio | No paid or external assets; small repository | Simple visuals |

## 8. Current limitations

- Reservations only look one cell ahead. Robots do not plan in *time* (no space-time A* or
  cooperative pathfinding), so some waiting is unavoidable at busy junctions.
- The deadlock rules are heuristic. The stress test found no permanent deadlocks in 240
  seeded shifts, but that is evidence, not a mathematical proof.
- The scheduler is greedy and never re-assigns an order once a robot is driving to it, even
  if a better robot frees up.
- One robot carries one package; there is no batching of several orders per trip.
- Only one level (Distribution Center 7) is implemented.
- Inventory is simplified: one SKU per slot, automatic restock when stock runs low.
- WebGL builds can save the profile (browser storage), but the exported CSV is not easy to
  reach from the browser.

## 9. Future improvements

- Cooperative A* / space-time reservations, or conflict-based search, for fewer waits.
- Optimal assignment (Hungarian algorithm) and re-assignment when a closer robot frees up.
- Batch picking (several orders per trip) and zone-based fleets.
- Charging-aware scheduling that plans charges before peaks, plus battery health over time.
- More levels: larger distribution centers, cold storage with battery penalties, multi-floor
  sites with lifts.
- A level editor that writes the same ASCII map format.
- Replay files built from the deterministic simulation (seed + player action log).
