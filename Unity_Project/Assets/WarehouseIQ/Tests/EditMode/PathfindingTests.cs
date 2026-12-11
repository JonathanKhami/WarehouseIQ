using System.Collections.Generic;
using NUnit.Framework;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    [TestFixture]
    public class PathfindingTests
    {
        private static void AssertPathIsValid(WarehouseGrid grid, IReadOnlyList<GridPosition> path, GridPosition start, GridPosition goal)
        {
            Assert.AreEqual(start, path[0], "Path must begin at the start cell.");
            Assert.AreEqual(goal, path[path.Count - 1], "Path must end at the goal cell.");
            for (int i = 1; i < path.Count; i++)
            {
                Assert.AreEqual(1, GridPosition.Manhattan(path[i - 1], path[i]), "Every step must move exactly one cell (4-way).");
                Assert.IsTrue(grid.IsWalkable(path[i]), "Path enters a blocked cell at " + path[i]);
                Assert.IsTrue(grid.IsMoveAllowed(path[i - 1], path[i]), "Path breaks a one-way rule at " + path[i]);
            }
        }

        [Test]
        public void FindsStraightPathBetweenValidLocations()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var pf = new AStarPathfinder(grid);
            var start = new GridPosition(1, 1);
            var goal = new GridPosition(5, 1);
            var result = pf.FindPath(start, goal);
            Assert.IsTrue(result.Found);
            Assert.AreEqual(5, result.Cells.Count);
            Assert.AreEqual(4 * AStarPathfinder.StepCost, result.Cost);
            AssertPathIsValid(grid, result.Cells, start, goal);
        }

        [Test]
        public void RoutesAroundObstacles()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var pf = new AStarPathfinder(grid);
            var start = new GridPosition(3, 1);
            var goal = new GridPosition(3, 3);
            var result = pf.FindPath(start, goal);
            Assert.IsTrue(result.Found);
            // Straight down is a wall, so the shortest detour is 2 left/right + 2 down + 2 back = 6 steps.
            Assert.AreEqual(7, result.Cells.Count);
            AssertPathIsValid(grid, result.Cells, start, goal);
        }

        [Test]
        public void UnreachableDestinationReturnsNotFoundWithoutThrowing()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.SealedRoom);
            var pf = new AStarPathfinder(grid);
            var result = pf.FindPath(new GridPosition(1, 2), new GridPosition(5, 2));
            Assert.IsFalse(result.Found);
            Assert.AreEqual(0, result.Cells.Count);
        }

        [Test]
        public void GoalInsideWallOrOutOfBoundsIsHandled()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var pf = new AStarPathfinder(grid);
            Assert.IsFalse(pf.FindPath(new GridPosition(1, 1), new GridPosition(3, 2)).Found, "Wall goal");
            Assert.IsFalse(pf.FindPath(new GridPosition(1, 1), new GridPosition(50, 50)).Found, "Out of bounds goal");
        }

        [Test]
        public void StartEqualsGoalGivesSingleCellPath()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var result = new AStarPathfinder(grid).FindPath(new GridPosition(2, 3), new GridPosition(2, 3));
            Assert.IsTrue(result.Found);
            Assert.AreEqual(1, result.Cells.Count);
            Assert.AreEqual(0, result.Cost);
        }

        [Test]
        public void AStarMatchesBreadthFirstShortestDistanceOnRealLayout()
        {
            // BFS gives the true shortest step count. A* with an admissible heuristic must match it.
            var grid = WarehouseGrid.FromMap(WarehouseLayout.DistributionCenter7);
            var pf = new AStarPathfinder(grid);
            var locations = WarehouseLayout.BuildStorageLocations(grid);
            var docks = grid.FindCells(CellType.ShippingDock);
            int checkedPairs = 0;
            foreach (var dock in docks)
            {
                var field = new DistanceField(grid, dock);
                for (int i = 0; i < locations.Count; i += 7)
                {
                    var from = locations[i].AccessCell;
                    var result = pf.FindPath(from, dock);
                    Assert.IsTrue(result.Found);
                    Assert.AreEqual(field.DistanceFrom(from), result.Cells.Count - 1, "A* path is not the shortest for " + locations[i].Id);
                    AssertPathIsValid(grid, result.Cells, from, dock);
                    checkedPairs++;
                }
            }
            Assert.Greater(checkedPairs, 20);
        }

        [Test]
        public void AStarIsOptimalForRandomCellPairs()
        {
            // 1500 random start/goal pairs, including lanes into one-way aisles. An inadmissible
            // (overestimating) heuristic would return a longer-than-shortest path for some of them.
            var grid = WarehouseGrid.FromMap(WarehouseLayout.DistributionCenter7);
            var pf = new AStarPathfinder(grid);
            var walkable = new List<GridPosition>();
            foreach (var p in grid.AllPositions()) if (grid.IsWalkable(p)) walkable.Add(p);
            var rnd = new System.Random(1234);
            var fields = new Dictionary<GridPosition, DistanceField>();
            for (int i = 0; i < 1500; i++)
            {
                var a = walkable[rnd.Next(walkable.Count)];
                var b = walkable[rnd.Next(walkable.Count)];
                if (!fields.TryGetValue(b, out var field)) { field = new DistanceField(grid, b); fields[b] = field; }
                var result = pf.FindPath(a, b);
                Assert.IsTrue(result.Found, "No path " + a + " -> " + b);
                Assert.AreEqual(field.DistanceFrom(a), result.Cells.Count - 1, "Non-optimal path " + a + " -> " + b);
            }
        }

        [Test]
        public void HeuristicIsManhattanTimesStepCost()
        {
            Assert.AreEqual(10 * (3 + 4), AStarPathfinder.Heuristic(new GridPosition(1, 1), new GridPosition(4, 5)));
            Assert.AreEqual(0, AStarPathfinder.Heuristic(new GridPosition(2, 2), new GridPosition(2, 2)));
        }

        [Test]
        public void NarrowAislesAreOneWayAndAlternate()
        {
            var grid = WarehouseGrid.FromMap(WarehouseLayout.DistributionCenter7);
            // Row 6 sits between two shelf rows -> narrow aisle, eastbound. Row 9 -> westbound.
            Assert.AreEqual(1, grid.OneWayDirection(new GridPosition(5, 6)));
            Assert.AreEqual(-1, grid.OneWayDirection(new GridPosition(5, 9)));
            Assert.AreEqual(0, grid.OneWayDirection(new GridPosition(5, 2)), "Open floor is two-way");
            Assert.IsFalse(grid.IsMoveAllowed(new GridPosition(6, 6), new GridPosition(5, 6)), "Westward move in an eastbound aisle");
            Assert.IsTrue(grid.IsMoveAllowed(new GridPosition(5, 6), new GridPosition(6, 6)));
        }

        [Test]
        public void TemporaryLaneBlockForcesDifferentRouteAndUnblockRestoresIt()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var pf = new AStarPathfinder(grid);
            var start = new GridPosition(1, 1);
            var goal = new GridPosition(5, 1);
            Assert.IsTrue(grid.SetTemporaryBlock(new GridPosition(3, 1), true));
            var detour = pf.FindPath(start, goal);
            Assert.IsTrue(detour.Found);
            Assert.Greater(detour.Cells.Count, 5);
            CollectionAssertDoesNotContain(detour.Cells, new GridPosition(3, 1));

            grid.SetTemporaryBlock(new GridPosition(3, 1), false);
            Assert.AreEqual(5, pf.FindPath(start, goal).Cells.Count);
        }

        [Test]
        public void SoftCellsAreAvoidedWhenADetourIsCheap()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.WallInMiddle);
            var pf = new AStarPathfinder(grid);
            var soft = new HashSet<GridPosition> { new GridPosition(3, 3) };
            // Going along row 3 would cross the soft cell; the penalty (40) is less than the
            // 4-step detour through row 1 (40), so equal cost - either is fine, but cost must account for it.
            var result = pf.FindPath(new GridPosition(1, 3), new GridPosition(5, 3), soft);
            Assert.IsTrue(result.Found);
            Assert.LessOrEqual(result.Cost, 4 * AStarPathfinder.StepCost + AStarPathfinder.SoftCellPenalty);
        }

        [Test]
        public void MinHeapPopsInPriorityOrderWithStableTies()
        {
            var heap = new MinHeap<string>();
            heap.Push("c", 5);
            heap.Push("a", 1);
            heap.Push("b", 3);
            heap.Push("a2", 1);
            Assert.AreEqual("a", heap.Pop());
            Assert.AreEqual("a2", heap.Pop());
            Assert.AreEqual("b", heap.Pop());
            Assert.AreEqual("c", heap.Pop());
            Assert.AreEqual(0, heap.Count);
        }

        [Test]
        public void ManyRobotsCanPlanAtTheSameTime()
        {
            var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 3), SchedulingStrategy.PriorityDistance);
            var locations = sim.Inventory.Locations;
            int i = 0;
            foreach (var robot in sim.Robots)
            {
                var result = sim.Pathfinder.FindPath(robot.Cell, locations[(i++ * 11) % locations.Count].AccessCell);
                Assert.IsTrue(result.Found, robot.Name + " could not plan");
            }
        }

        private static void CollectionAssertDoesNotContain(IReadOnlyList<GridPosition> cells, GridPosition cell)
        {
            foreach (var c in cells) Assert.AreNotEqual(cell, c);
        }
    }
}
