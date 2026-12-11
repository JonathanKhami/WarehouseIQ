using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>Outcome of a path request.</summary>
    public sealed class PathResult
    {
        public bool Found { get; }
        /// <summary>Cells from start to goal, inclusive of both. Empty when no path exists.</summary>
        public IReadOnlyList<GridPosition> Cells { get; }
        /// <summary>Total movement cost g(goal). Equals step count when every step costs 1.</summary>
        public int Cost { get; }
        /// <summary>How many nodes were expanded. Useful for comparing heuristics.</summary>
        public int NodesExpanded { get; }

        public PathResult(bool found, IReadOnlyList<GridPosition> cells, int cost, int nodesExpanded)
        {
            Found = found;
            Cells = cells;
            Cost = cost;
            NodesExpanded = nodesExpanded;
        }

        public static PathResult NotFound(int expanded) =>
            new PathResult(false, Array.Empty<GridPosition>(), -1, expanded);
    }

    /// <summary>
    /// A* search on the 4-connected warehouse grid.
    ///
    ///   f(n) = g(n) + h(n)
    ///   g(n) = actual movement cost from the start to n (each step costs 10, see below)
    ///   h(n) = estimated remaining cost from n to the goal = 10 * Manhattan(n, goal)
    ///   f(n) = estimated total cost of the cheapest path that goes through n
    ///
    /// Manhattan distance never overestimates the true remaining cost when robots can only
    /// move up/down/left/right, so the heuristic is admissible and A* returns a shortest path.
    ///
    /// Costs are scaled by 10 so an optional "soft obstacle" penalty (cells occupied by other
    /// robots) can be added in whole numbers without floating-point math. A soft cell costs
    /// 10 + SoftCellPenalty to enter: the search prefers to avoid it, but can still go through
    /// it when it is the only way. Note the soft penalty is only used for re-routing around
    /// congestion; with no soft cells the path is optimal.
    ///
    /// Ties in f are broken by the smaller h, which makes the search head toward the goal
    /// and expand fewer nodes on open floors.
    /// </summary>
    public sealed class AStarPathfinder
    {
        public const int StepCost = 10;
        public const int SoftCellPenalty = 40;

        private readonly WarehouseGrid grid;

        // Reused buffers so repeated searches do not allocate large arrays each time.
        private readonly int[] gScore;
        private readonly int[] cameFrom;
        private readonly int[] closedStamp;
        private readonly int[] openStamp;
        private int searchStamp;
        private readonly MinHeap<int> open = new MinHeap<int>();
        private readonly List<GridPosition> neighborBuffer = new List<GridPosition>(4);

        public int TotalSearches { get; private set; }

        public AStarPathfinder(WarehouseGrid grid)
        {
            this.grid = grid ?? throw new ArgumentNullException(nameof(grid));
            int size = grid.Width * grid.Height;
            gScore = new int[size];
            cameFrom = new int[size];
            closedStamp = new int[size];
            openStamp = new int[size];
        }

        private int Index(GridPosition p) => p.Y * grid.Width + p.X;
        private GridPosition FromIndex(int i) => new GridPosition(i % grid.Width, i / grid.Width);

        public static int Heuristic(GridPosition a, GridPosition b) => StepCost * GridPosition.Manhattan(a, b);

        /// <summary>
        /// Finds the cheapest path from start to goal. Never throws for unreachable or invalid
        /// goals; it returns PathResult.Found == false instead so callers can wait or re-plan.
        /// </summary>
        /// <param name="softCells">Optional cells that are passable but expensive (e.g. robots in the way).</param>
        /// <param name="hardBlocked">Optional extra cells to treat as walls for this search only.</param>
        public PathResult FindPath(GridPosition start, GridPosition goal,
            ICollection<GridPosition> softCells = null, ICollection<GridPosition> hardBlocked = null)
        {
            TotalSearches++;
            if (!grid.InBounds(start) || !grid.InBounds(goal)) return PathResult.NotFound(0);
            // The start cell is allowed even if it has just been blocked (the robot is already there).
            if (!grid.IsWalkable(goal)) return PathResult.NotFound(0);
            if (hardBlocked != null && hardBlocked.Contains(goal)) return PathResult.NotFound(0);
            if (start == goal) return new PathResult(true, new[] { start }, 0, 0);

            // A new stamp value marks every array slot as "not yet visited" without clearing it.
            searchStamp++;
            if (searchStamp == int.MaxValue)
            {
                Array.Clear(closedStamp, 0, closedStamp.Length);
                Array.Clear(openStamp, 0, openStamp.Length);
                searchStamp = 1;
            }

            open.Clear();
            int startIndex = Index(start);
            int goalIndex = Index(goal);
            gScore[startIndex] = 0;
            cameFrom[startIndex] = -1;
            openStamp[startIndex] = searchStamp;
            open.Push(startIndex, Heuristic(start, goal), Heuristic(start, goal));

            int expanded = 0;
            while (open.Count > 0)
            {
                int current = open.Pop();
                if (closedStamp[current] == searchStamp) continue; // stale duplicate entry
                closedStamp[current] = searchStamp;
                expanded++;

                if (current == goalIndex)
                    return new PathResult(true, Reconstruct(goalIndex), gScore[goalIndex], expanded);

                GridPosition currentPos = FromIndex(current);
                grid.GetWalkableNeighbors(currentPos, neighborBuffer);
                foreach (var neighbor in neighborBuffer)
                {
                    if (hardBlocked != null && hardBlocked.Contains(neighbor)) continue;
                    int ni = Index(neighbor);
                    if (closedStamp[ni] == searchStamp) continue;

                    int stepCost = StepCost;
                    if (softCells != null && neighbor != goal && softCells.Contains(neighbor)) stepCost += SoftCellPenalty;
                    int tentativeG = gScore[current] + stepCost;

                    if (openStamp[ni] != searchStamp || tentativeG < gScore[ni])
                    {
                        openStamp[ni] = searchStamp;
                        gScore[ni] = tentativeG;
                        cameFrom[ni] = current;
                        int h = Heuristic(neighbor, goal);
                        // Lazy decrease-key: push a new entry; stale ones are skipped when popped.
                        open.Push(ni, tentativeG + h, h);
                    }
                }
            }
            return PathResult.NotFound(expanded);
        }

        private List<GridPosition> Reconstruct(int goalIndex)
        {
            var path = new List<GridPosition>();
            for (int i = goalIndex; i != -1; i = cameFrom[i]) path.Add(FromIndex(i));
            path.Reverse();
            return path;
        }
    }
}
