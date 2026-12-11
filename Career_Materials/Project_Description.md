# WarehouseIQ: Project Description

## Short (GitHub "About" / one line)
Unity + C# warehouse automation simulator: A* pathfinding robots, collision-free fleet movement, battery management and a live operations dashboard, with a benchmarked comparison of scheduling algorithms.

## Medium (LinkedIn project / portfolio card)
WarehouseIQ is a 3D strategy and simulation game built in Unity with C#. The player runs a
robotic distribution center for one work shift: orders stream in faster and faster, and the
player has to keep a fleet of autonomous robots delivering on time while managing battery
charging, congestion and blocked lanes.

Under the hood, each robot runs a finite state machine and plans routes with a custom A*
pathfinder on a grid with one-way aisles. A reservation system keeps robots from ever
occupying the same cell, and a deadlock-recovery routine keeps traffic moving. A scheduler
assigns orders using either first-in-first-out or a score that weighs priority, deadline
urgency, distance and battery. The simulation core is deterministic and independent of the
game engine, which made it possible to unit test it and to benchmark both scheduling
algorithms on 180 identical seeded shifts. Under heavy load, the scored scheduler cut average
delivery time by 31%.

**Tech:** C#, Unity 6, IMGUI, NUnit / Unity Test Framework, .NET 8, JSON, CSV, Python (matplotlib) for analysis.

## Long (portfolio website)
Use the medium description, then add three short sections:
1. **The problem**: warehouses with autonomous mobile robots must decide which robot takes
   which order, how robots avoid each other, and when to recharge.
2. **What I built**: the A* pathfinding, robot state machine, reservation-based collision
   avoidance, two schedulers, battery model, analytics dashboard, save system, and the
   automated tests and benchmarks (link to Documentation/Technical_Architecture.md).
3. **Results**: link the comparison chart (Performance_Data/strategy_comparison_chart.png)
   and the key numbers from Documentation/Performance_Analysis.md.
