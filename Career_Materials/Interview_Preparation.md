# WarehouseIQ: Interview Preparation

Use this to get ready to talk about the project. Read the code alongside it: every answer
points to the file where the idea lives. Practice saying the answers in your own words. An
interviewer will ask follow-ups, so understanding beats memorizing.

---

## 1. The 30-second pitch

"WarehouseIQ is a Unity and C# simulation game about running a robot warehouse. Orders come in
faster and faster during a six-minute shift, and a fleet of autonomous robots has to pick
packages from shelves and deliver them to shipping docks before their deadlines. Each robot is
a finite state machine that plans its route with A*. A reservation system keeps robots from
colliding, and a scheduler decides which robot takes which order. The interesting part is that
the simulation core is plain C#, separate from Unity and fully deterministic. That made it easy
to unit test, and it let me benchmark two scheduling algorithms on 180 identical seeded shifts.
Under heavy load, the smarter scheduler cut average delivery time by about 31%."

## 2. The 2-minute walkthrough (follow the architecture diagram)

1. **Layers.** `WarehouseIQ.Core` has no Unity references (the assembly definition enforces it).
   `WarehouseIQ.Runtime` draws the simulation and handles input. The UI calls `GameManager`,
   `GameManager` calls `ShiftSimulation`, and the simulation reports back through C# events.
2. **One simulation step** (`ShiftSimulation.Step`, 0.1 s): generate orders, run the scheduler
   every 0.5 s, tick each robot's state machine in ID order, check deadlines, sample analytics,
   check whether the shift is over.
3. **A robot's life** (`RobotAgent`): Idle → TravelingToInventory (A* path) → CollectingPackage →
   DeliveringPackage → Idle, or → ReturningToCharger → Charging when the battery is low.
   Waiting happens whenever the next cell is reserved.
4. **Decisions** (`TaskScheduler.cs`): FIFO, or a score combining priority, urgency, distance and
   battery, with a shared rule that a robot must have enough battery for the whole trip plus the
   drive to a charger.
5. **Evidence**: 62 Edit Mode tests and 5 Play Mode tests pass in Unity; a stress test checked
   864,000 simulation steps for collisions; the benchmark produced the comparison chart.

---

## 3. Likely questions and strong answers

### Why A*? Why not Dijkstra, BFS, or Unity's NavMesh?
- BFS finds the shortest path when every step costs the same, but it explores evenly in all
  directions. Dijkstra handles different costs but also explores blindly. A* adds a heuristic
  that pushes the search toward the goal, so it usually expands far fewer cells, and it still
  guarantees the shortest path if the heuristic never overestimates.
- I needed weighted costs: when re-routing, cells held by other robots cost +40 extra. BFS
  can't do that.
- NavMesh is built for free movement in continuous space. My robots move on a grid, have to
  reserve cells, and must follow one-way aisle rules. Writing A* myself gave me control over all
  of that, and it can be unit tested without running the engine.
- *File:* `Scripts/Core/Pathfinding/AStarPathfinder.cs`

### How does the heuristic work? What makes it "admissible"?
- `h(n) = 10 × (|dx| + |dy|)`, the Manhattan distance times the step cost of 10.
- Robots move only up, down, left and right, so on an empty grid Manhattan distance is the exact
  number of steps. Walls and one-way aisles can only make the real route longer. So `h` never
  overestimates; that is what admissible means, and it's why A* returns an optimal path.
- `f = g + h`: `g` is the cost so far, `h` is the estimate of what is left, `f` is the estimated
  total. The open set is a min-heap ordered by `f`, with ties broken by the smaller `h`.
- **Example:** from (13,1) to (15,6) the heuristic says 70 (7 steps), but the real path costs
  110 (11 steps), because the goal sits in an eastbound one-way aisle and must be entered from
  the west.
- **How I know it's optimal:** a test compares A* against BFS on 1,500 random pairs. When the
  heuristic was deliberately broken (×3), that test failed. That was a mutation check I ran to make
  sure the tests can catch real bugs.

### What data structures did you use, and why?
- **Binary min-heap** (`MinHeap<T>`) for the A* open set: O(log n) push and pop. Unity's .NET
  profile doesn't include `PriorityQueue`, so I wrote one.
- **Lazy decrease-key:** when a better path to a cell is found, push a new heap entry and skip
  stale entries when they're popped. That's simpler than updating entries inside the heap.
- **Arrays reused with a "search stamp"** instead of clearing them for every search.
- **Dictionary<GridPosition, robotId>** for cell reservations (O(1) checks).
- **BFS distance fields**, cached per target cell, so the scheduler gets exact distances in O(1)
  instead of running A* for every robot/order pair.

### How are robots assigned tasks?
- Every 0.5 simulated seconds the active scheduler runs.
- **FIFO:** oldest order first, given to the lowest-ID free robot that passes the battery check.
  It's strict, so a stuck oldest order blocks the others.
- **Priority + Distance:** for every eligible pair, `score = 100·H + 40·U − 2·d + 0.2·(B − R)`.
  It then greedily takes the best pair, removes that robot and order, and repeats.
- **Battery rule (both):** required `R = 0.25 × (toPickup + 1.3 × toDock + dockToCharger) + 0.75 + 8`
  percent, so the robot can always finish and reach a charger.
- **Why greedy?** It's fast and easy to explain. It isn't globally optimal; the Hungarian algorithm
  would be the next step.
- **Strategy pattern:** both implement `ITaskScheduler`, so the player can switch at runtime.

### How are collisions prevented?
- A `ReservationTable` maps each cell to at most one robot. A robot holds its current cell, must
  reserve the next cell before moving, and holds both while moving. So two robots can never share
  a cell or swap places.
- **Deadlocks:** if a robot is blocked, after 1.2 s it searches for a detour (other robots treated
  as walls, then as expensive cells). After 3.5 s it side-steps into a free neighbor and re-plans,
  repeating every 3.5 s. In a head-on standoff only the larger-ID robot yields first, so the two
  don't mirror each other.
- **One-way aisles** remove most head-on situations in the narrow aisles.
- **A real bug I can describe:** the first version only side-stepped once. A seeded stress test
  found three robots locked in a narrow aisle for about 230 seconds. Making the side-step repeat,
  and adding one-way aisles, fixed it. Now 240 shifts with random lane blocks show 0 collisions,
  and the longest single wait is about 15 seconds.

### How is the software organized? What design principles did you use?
- **Separation of concerns:** simulation vs. presentation, in separate assemblies.
- **Encapsulation:** state like `Battery`, `State` and order status has private or internal
  setters; only the owning class changes it, and illegal state transitions throw.
- **Event-driven communication:** the core raises events; the UI and audio subscribe.
- **Strategy pattern:** the schedulers.
- **Determinism:** fixed time step and seeded randomness, which gives repeatable tests and fair
  benchmarks.
- **Data-driven level:** the warehouse is an ASCII map, so the 3D view, the grid and the tests
  all use the same data.
- **Config in one place:** `ShiftConfig` holds every balance number.

### How is data saved?
- A `PlayerProfile` object with records and the last 20 `ShiftResult`s, serialized to JSON with
  Unity's `JsonUtility` and stored in `Application.persistentDataPath`.
- Missing file → defaults. Corrupt file → backed up as `.corrupt`, then defaults. Out-of-range
  values are repaired by `Sanitize()`. Writes go to a temporary file first, then replace the old
  one, so a crash mid-save can't corrupt the profile.
- CSV export of every order and robot for analysis outside the game.
- Automated runs (tests and screenshot capture) use a temporary profile so they never change the
  player's records.

### How did you test it?
- **Edit Mode (NUnit, 62 tests):** pathfinding (valid paths, obstacles, unreachable goals,
  optimality vs. BFS, one-way rules), orders, inventory, scheduling, battery, charging, analytics
  formulas, scoring, save and load, CSV.
- **Play Mode (5 tests):** load the real scene, check that robots deliver, that pause stops time,
  that restart makes a fresh shift, that player commands work, and that the results screen and
  saving work.
- **Stress test:** 240 seeded shifts, every step checked for shared cells and for robots inside
  obstacles, with the longest continuous wait tracked as a deadlock signal.
- **Mutation check:** broke three things on purpose (the A* heuristic, the reservation rule, the score weights);
  the tests caught all of them.
- **CI:** a GitHub Actions workflow runs the core tests and the stress test on plain .NET, since
  the core doesn't need Unity.

### What were the results of the algorithm comparison?
- 30 seeds × 3 difficulties × 2 strategies, same order stream for both strategies.
- On Hard: average delivery 66.7 s → 46.0 s (−31%), on-time rate 58.7% → 77.7%.
- On Easy: almost no difference (FIFO scored higher on 16 of 30 seeds). When robots are idle
  half the time, assignment order barely matters.
- Throughput barely changed: the fleet's physical capacity is the real limit; scheduling changes
  *who waits*, not how many orders the robots can physically move.

### What were the hardest technical challenges?
1. **Deadlocks in narrow aisles**: found by the stress test, solved with repeated side-steps and
   one-way aisles.
2. **Keeping the simulation and the visuals in sync**: solved by making the core the single
   source of truth, rendering by reading it, and smoothing positions between fixed steps.
3. **A fair benchmark**: needed determinism (fixed steps, seeded random numbers, fixed update order).
4. **Balancing**: an early win condition based on raw order counts was unfair to seeds with
   fewer orders; switched to rates.

### What would you improve?
- Space-time A* / cooperative pathfinding so robots plan around each other's future moves.
- Optimal assignment (Hungarian algorithm) and re-assigning orders when a better robot frees up.
- Batch picking (several orders per trip).
- Charging planned ahead of busy periods.
- More levels and a level editor using the same map format.
- Replays from the seed plus a log of player commands.

---

## 4. Quick numbers to remember

| Fact | Value |
|---|---|
| Grid | 30 × 16, 282 walkable cells, 108 storage slots, 4 docks, 4 chargers, 8 parking bays |
| Robot speed | 2 cells/s |
| Battery | −0.25 %/cell empty, ×1.3 carrying, +3 %/s charging, charge at 25 %, leave at 90 % |
| Normal shift | 360 s, ~77 orders, deadlines 90 s / 55 s, targets 72 % delivered and 85 % on time |
| Tests | 62 Edit Mode + 5 Play Mode passing in Unity 6; 57 core tests also run on plain .NET |
| Stress test | 240 shifts, 864,000 steps, 0 collisions |
| Benchmark | 180 shifts; Hard: −31 % delivery time, +19 points on-time rate |

## 5. Be honest about your role
Interviewers often ask, "What part did you build?" and "What would you do differently?"
Answer accurately. Describe the parts you understand and can extend, and explain the reasoning
behind the design choices in this document.
