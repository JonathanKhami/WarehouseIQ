# WarehouseIQ: Résumé Bullets

**WarehouseIQ — Autonomous Logistics Simulator** | C#, Unity 6, NUnit, .NET 8 | *github link here*

- Developed a Unity/C# warehouse simulation game in which a fleet of autonomous robots, each driven by a finite state machine, navigates a 30×16 grid using a custom A* pathfinder (binary-heap open set, admissible Manhattan heuristic, one-way aisles), with grid-cell reservations and deadlock recovery for collision-free movement.
- Designed a pluggable task-scheduling system (Strategy pattern) comparing FIFO against a priority-, urgency-, distance- and battery-aware scoring algorithm; across 180 seeded, controlled shifts the scored scheduler cut average delivery time by 31% (66.7 s to 46.0 s) and raised on-time delivery from 59% to 78% under the heaviest load.
- Architected an engine-independent, deterministic simulation core (fixed time step, seeded order generation) with an event-driven Unity presentation layer, a real-time analytics dashboard (throughput, utilization, completion and on-time rates) and JSON save / CSV report export.
- Built automated verification: 67 NUnit tests (62 edit-mode, 5 play-mode in Unity), a 240-shift stress test checking 864,000 simulation steps for collisions and deadlocks (0 collisions), and a headless benchmark runner that exports CSV data and charts.

*Use only bullets you can explain confidently in an interview. The numbers above come from
Performance_Data/ and Documentation/test_logs/ in this repository.*
