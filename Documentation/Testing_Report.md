# WarehouseIQ: Testing Report

All results below come from test runs that actually ran (December 10, 2026). Raw output:
`Documentation/test_logs/`.

## 1. Unity Test Framework (Unity 6000.6.0f1, macOS, Apple silicon)
Run through the automated pipeline (**WarehouseIQ → Run Full Pipeline**), three times in a row
with the same result. The final run:

| Suite | Passed | Failed | Skipped |
|---|---|---|---|
| Edit Mode (NUnit) | 62 | 0 | 0 |
| Play Mode (real Warehouse scene) | 5 | 0 | 0 |

**Edit Mode coverage:** A* paths between valid cells, around obstacles, unreachable and invalid
goals, start = goal, optimality against BFS on the real layout and on 1,500 random pairs,
heuristic formula, one-way aisles, lane-block re-routing, soft costs, the min-heap;
order generation (formula, determinism, required fields, priority growth), queue order,
expediting, assignment rules; inventory reservation, collection, no double pick, stock-outs,
restock, location layout; FIFO and Priority + Distance assignment, score formula, battery
eligibility and the required-battery formula; battery drain, charging rate, resume threshold,
manual charge requests; the FSM transition table, reservation rules, a full delivery cycle,
multi-robot runs with no shared cells, determinism, end of shift, difficulty scaling; metric
formulas and zero-denominator handling, scoring, win rules; the profile (records, history cap,
repairing invalid values), JSON save and load, corrupt files, CSV export.

**Play Mode coverage:** robots deliver packages in the scene and their views follow the
simulation; pause stops time and resume continues it; restart creates a fresh shift; player
controls (select robot, switch strategy, send to charge, lane block, expedite) change the
simulation; the shift ends on the results screen and the profile is updated (using a temporary
save file).

## 2. Core tests on plain .NET 8
`dotnet run --project Tools/TestShim/CoreTests.csproj`: **57 passed, 0 failed** (the same
Edit Mode test files, minus the Unity-only SaveManager tests).

**Mutation check:** three deliberate bugs were introduced one at a time (an overestimating A*
heuristic, a reservation table that allows sharing, a wrong priority weight). The tests failed
for each one, which shows they can catch real mistakes.

## 3. Multi-robot stress test (collisions and deadlocks)
`HeadlessRunner stress 40`: 240 seeded shifts (3 difficulties × 2 strategies × 40 seeds) with
random lane blocks and charge requests; every one of **864,000** simulation steps was checked.

| Check | Result |
|---|---|
| Two robots in or entering the same cell | **0** |
| Robot inside a wall, shelf or pillar | **0** |
| Longest continuous Waiting time | 14.7 s (limit 60 s) |
| Verdict | **PASS** |

During development this test found a real deadlock (three robots stuck for about 230 s in a
narrow aisle). It was fixed with repeating side-steps and one-way aisles; see
Algorithm_Explanation.md.

## 4. Builds
| Target | Result |
|---|---|
| macOS (StandaloneOSX) | Succeeded, 0 errors, 0 warnings, 67.5 MB |
| WebGL | Succeeded, 0 errors, 0 warnings, 6.4 MB |

## 5. Player interface check
The built macOS app was run with `-autocapture`, which plays a real seeded shift through the
same commands as the buttons: main menu, start, speed changes, photo mode, robot selection,
pause and resume, route display, send to charge, order tabs, lane blocking, help, the results
screen and CSV export. All steps completed, and the screenshots in `Screenshots/` come from this
run. Manual play was also used to check the visuals and layout.

## 6. Not covered
- The WebGL build compiled successfully but was not played in a browser as part of these tests.
- No formal performance (FPS) measurements were taken.
- The scheduler comparison has no significance test (see Performance_Analysis.md).
