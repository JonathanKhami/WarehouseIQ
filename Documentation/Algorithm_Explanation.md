# WarehouseIQ: Algorithm Explanation

This document explains the algorithms in plain language, with formulas and worked examples
that use the real numbers from the code. Every example below was computed by running the
simulation core (seed 7, Normal difficulty), not estimated by hand.

---

## 1. The warehouse grid

The floor is a 30 × 16 grid built from a text map (`WarehouseLayout.DistributionCenter7`).
Each character becomes a `GridNode`:

| Char | Meaning | Walkable? |
|---|---|---|
| `#` | wall | no |
| `S` | shelf (108 shelf cells hold stock) | no |
| `O` | pillar | no |
| `.` | floor / travel lane | yes (unless the player blocks it) |
| `C` | charging pad (4) | yes |
| `D` | shipping dock (4) | yes |
| `P` | parking bay (8) | yes |

282 cells are walkable. Robots move in **four directions** (up, down, left, right), one cell
per step. Each shelf cell has one **access cell**: the walkable cell right above or below it,
where a robot stops to pick.

### One-way aisles

Some aisles are only one cell wide, with shelves directly above and below. Two robots
meeting head-on there could never pass each other. Real automated warehouses solve this with
one-way aisles, and WarehouseIQ does the same:

- `WarehouseGrid.OneWayDirection(cell)` returns +1 (eastbound), −1 (westbound) or 0 (two-way).
- Direction alternates by aisle row: row 6 is eastbound, row 9 is westbound.
- `IsMoveAllowed(from, to)` rejects a horizontal move that goes against the arrow.
- A*, the distance fields and the connectivity check all use this rule, so the grid is really
  a **directed graph**.

---

## 2. A* pathfinding (`AStarPathfinder`)

### Why A*?
Breadth-first search (BFS) finds the shortest path too, but it explores in every direction
equally. A* uses a **heuristic** (an educated guess of the remaining distance) to explore
toward the goal first, so it usually checks far fewer cells. Dijkstra's algorithm is A* with
the heuristic set to zero. A* also supports **weighted costs**, which BFS does not, and
WarehouseIQ uses that to make cells occupied by other robots "expensive" when re-routing.

### The three numbers
For every cell `n` the algorithm tracks:

- **g(n)**: the actual cost of the best known path from the start to `n`.
- **h(n)**: the estimated remaining cost from `n` to the goal (the heuristic).
- **f(n) = g(n) + h(n)**: the estimated cost of the whole path if it goes through `n`.

The open set is a **binary min-heap** (`MinHeap<T>`) ordered by `f`. Each loop pops the cell
with the lowest `f`, marks it closed, and checks its neighbors. A neighbor gets a new
`g = g(current) + stepCost` if that is better than what it had, and it is pushed into the heap.
The search stops when the goal is popped. The path is rebuilt by following `cameFrom` links
backward.

### Costs and heuristic
- Each step costs **10** (`StepCost`). Using integers ×10 lets an extra "soft" cost (+40 for a
  cell another robot is holding) be added without floating-point math.
- Heuristic: **h(n) = 10 × Manhattan(n, goal) = 10 × (|dx| + |dy|)**.

Manhattan distance is the exact distance on an empty 4-way grid. Walls and one-way aisles can
only make the real route **longer**, never shorter. So the heuristic never overestimates; it
is *admissible*, and A* is guaranteed to return a shortest path.

The test `AStarIsOptimalForRandomCellPairs` checks this on 1,500 random start/goal pairs
against BFS. During development, a deliberately broken heuristic (×3) made that test fail,
which confirms the test can catch an inadmissible heuristic.

**Tie-breaking.** When two cells have the same `f`, the one with the smaller `h` (closer to the
goal) is expanded first, then insertion order. This keeps results deterministic and reduces
wasted expansions on open floor.

### Worked example
AMR-01 starts in parking bay **(13,1)** and must reach the access cell **(15,6)** of storage
location **B3-04**.

- At the start: g = 0, h = 10 × (|15−13| + |6−1|) = 10 × 7 = **70**, so f = **70**.
- The straight-line guess is 7 steps. But (15,6) is in the **eastbound** aisle on row 6, so a
  robot cannot drive in from the east. It has to enter from the west end at x = 11.
- A* returns an **11-step** path with cost **110**, after expanding **26** cells:
  `(13,1) (13,2) (13,3) (12,3) (11,3) (11,4) (11,5) (11,6) (12,6) (13,6) (14,6) (15,6)`.
- At the goal: g = 110, h = 0, f = 110. The heuristic (70) was below the true cost (110), as an
  admissible heuristic must be.

### Unreachable goals
If the goal is a wall, out of bounds, or cut off by player lane blocks, `FindPath` returns
`PathResult.Found == false` instead of throwing. The robot shows "No route, retrying", tries
again every second, and gives an unreachable pickup back to the queue after 12 seconds. The
lane-block tool also refuses any block that would disconnect a dock, charger, parking bay,
shelf access cell or robot, so the player cannot soft-lock the warehouse.

### Performance notes
- Search arrays are reused between searches. A "stamp" number marks cells as visited, so the
  arrays never need clearing. This avoids allocating new arrays for every path.
- Decrease-key is lazy: a better path pushes a new heap entry, and outdated entries are skipped
  when popped.
- The scheduler does **not** run A* for every robot/order pair it scores. It uses
  **DistanceField** maps instead: one reverse BFS per target cell, computed once and cached,
  that give the exact step distance from any cell in O(1).

---

## 3. Task scheduling (`ITaskScheduler`)

The scheduler runs every 0.5 simulated seconds. Both strategies share one safety rule.

### Battery feasibility (both strategies)

A robot may take an order only if:

```
Battery > LowBatteryThreshold (25 %)    AND    Battery >= R

R = drainPerCell × ( d(robot→pickup) + 1.3 × d(pickup→dock) + d(dock→nearest charger) )
    + workDrain × (pickTime + dropTime) + safetyReserve

drainPerCell = moveDrainPerSecond / speed = 0.5 / 2.0 = 0.25 % per cell
```

The 1.3 factor is the extra drain while carrying a package. `d(a,b)` is the real walkable
distance from the distance fields. This guarantees that a robot can finish the delivery
**and** still reach a charger with an 8 % reserve.

### Strategy 1: First In, First Out (`FifoScheduler`)
Orders are served strictly in arrival order. The oldest order goes to the available robot
with the **lowest ID** that passes the battery check. If the oldest order cannot be served,
later orders do not jump ahead. It is simple and fair, but it ignores urgency and distance.

### Strategy 2: Priority + Distance (`PriorityDistanceScheduler`)
Every eligible (robot, order) pair gets a score:

```
score = 100·H + 40·U − 2·d + 0.2·(B − R)

H = 1 if the order is high priority (or expedited by the player), else 0
U = clamp(1 − slack / window, 0, 1.5)        urgency
    slack  = deadline − (now + ETA)
    ETA    = (d(robot→pickup) + d(pickup→dock)) / speed + pickTime + dropTime
    window = deadline − creation time
d = walkable distance from the robot to the package (cells)
B = robot battery (%),   R = required battery (%) from above
```

Then it picks the **highest-scoring pair**, assigns it, removes that robot and that order,
and repeats until no eligible pair is left. This is a greedy matching: fast and easy to
explain, but not guaranteed to be globally optimal. The Hungarian algorithm would be optimal
for one round of assignments.

What each term does:
- **100·H**: urgent orders almost always go first.
- **40·U**: orders that are close to missing their deadline rise in priority. This term also
  prevents *starvation*, because old normal orders eventually become urgent.
- **−2·d**: prefer the robot that is closer to the package (less travel, faster delivery).
- **0.2·(B − R)**: a small tie-breaker that prefers robots with more spare battery.

### Worked example (seed 7, t = 0)
High-priority order ORD-0001: package at B3-04, dock 4, deadline 55 s.

| | AMR-01 | AMR-04 |
|---|---|---|
| Position / battery | (13,1), 100 % | (16,1), 70 % |
| d(robot→pickup) | 11 | 14 |
| d(pickup→dock), d(dock→charger) | 15, 28 | 15, 28 |
| Required battery R | 0.25×(11 + 1.3×15 + 28) + 0.3×2.5 + 8 = **23.38 %** | **24.13 %** |
| ETA | (11+15)/2 + 2.5 = **15.5 s** | **17.0 s** |
| Urgency U | 1 − (55 − 15.5)/55 = **0.282** | **0.309** |
| Score | 100 + 11.27 − 22 + 15.33 = **104.60** | 100 + 12.36 − 28 + 9.18 = **93.54** |

AMR-01 wins: it is three cells closer and has more battery margin. (AMR-04 is slightly
*more* urgent, because its longer trip leaves less slack, but that does not outweigh the
distance.)

---

## 4. Collision avoidance (`ReservationTable` + `RobotAgent.Drive`)

**Reservation rules**
1. A robot always holds the cell it is standing on.
2. Before moving, it must reserve the next cell on its path. If another robot holds that cell,
   the move is refused and the robot enters the **Waiting** state.
3. While moving between two cells it holds **both**, and it releases the cell behind only after
   arriving.

Because each cell has one holder, two robots can never share a cell or pass through each
other. The stress test checks this on every one of 864,000 simulation steps (240 shifts with
random lane blocks and charge requests) and found **0** violations.

**Deadlock handling** (a robot stuck in Waiting)

| Time waiting | Action |
|---|---|
| 1.2 s | Re-plan a detour that treats other robots' cells as **walls**. If none exists, try again treating them as **expensive** cells (+40). |
| 3.5 s | **Side-step** into any free neighboring cell, then re-plan from there. Repeats every 3.5 s while still stuck. |
| 7.0 s | The other robot in a head-on standoff is also allowed to side-step. |

In a head-on meeting (robot A wants B's cell and B wants A's), only the robot with the
**larger ID** reacts at first, so the two do not both turn around and mirror each other
forever. One-way aisles remove most head-on cases in the first place.

During development, an earlier version only side-stepped **once**, and a seeded stress run
found a real three-robot deadlock in a narrow aisle that lasted 230 seconds. Making the
side-step repeat, and adding one-way aisles, fixed it. The longest continuous wait in the
final stress test is 14.7 s, and there are no permanent deadlocks.

---

## 5. Battery management

| Activity | Battery change |
|---|---|
| Driving empty | −0.5 % per second (−0.25 % per cell at 2 cells/s) |
| Driving with a package | −0.65 % per second (×1.3) |
| Picking / unloading | −0.3 % per second |
| Idle / waiting | −0.04 % per second |
| Charging | +3.0 % per second |
| Battery at 0 % | robot drives at half speed on reserve power |

- At or below **25 %**, a robot finishes any package it is carrying, then drives to the nearest
  **free** charging pad. If all four pads are taken, it waits in its parking bay and asks again
  every second.
- It leaves the charger at **90 %**. Charging from 25 % to 90 % takes 65 / 3 ≈ **21.7 s**.
- Starting batteries are staggered (100, 90, 80, 70, 100, 90 %) so the fleet does not all need
  to charge at the same moment.
- The player can press **Send to Charger**. An order the robot has not picked up yet goes back
  to the queue. A package already on board is delivered first.

---

## 6. Performance metrics (`AnalyticsTracker`)

All metrics come from live simulation data. Any division by zero returns 0
(`SafeRatio`).

| Metric | Formula |
|---|---|
| Completion rate (%) | completed ÷ received × 100 |
| On-time rate (%) | completed on time ÷ completed × 100 |
| Average fulfillment time (s) | Σ(completedAt − createdAt) ÷ completed |
| Throughput (orders/min) | completed ÷ (elapsed seconds ÷ 60) |
| Robot utilization (%) | Σ robot busy seconds ÷ (robot count × elapsed seconds) × 100 |
| Average battery (%) | Σ battery ÷ robot count |

"Busy" means TravelingToInventory, CollectingPackage or DeliveringPackage, including time
spent Waiting while on one of those tasks.

**Score** (`ScoreCalculator`):
```
on-time delivery: base + round(25 × slackFraction)   base = 100 (normal) / 150 (high)
late delivery:    base / 2
live score = Σ delivery points − 40 × (orders that are overdue and not delivered)
```
Example: a normal order delivered with 30 s left on a 90 s window earns
100 + round(25 × 30/90) = 100 + 8 = **108** points.

---

## 7. Order arrivals (`OrderManager`)

Orders follow a Poisson process whose rate rises linearly during the shift:

```
λ(t) = λ0 × (1 + g × t / T)                 orders per second
gap to next order = −ln(1 − u) / λ(t),      u ~ Uniform[0, 1)
expected orders E[N] = λ0 × T × (1 + g / 2)
```

Normal difficulty: λ0 = 1/7.5 s⁻¹ (8 per minute), g = 1.2, T = 360 s.
At the start that is 8 orders/min, at the midpoint 12.8/min, and at the end 17.6/min.
E[N] = (1/7.5) × 360 × 1.6 = **76.8 orders**. Easy expects 50.4, Hard 96.9.

The random generator is seeded, so the same seed always produces the same orders. That is what
makes the FIFO vs. Priority + Distance comparison fair.
