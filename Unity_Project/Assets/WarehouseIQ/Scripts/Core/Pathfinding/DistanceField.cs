using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Breadth-first-search distance map from one target cell to every walkable cell,
    /// ignoring temporary lane blocks but respecting one-way aisles. The scheduler uses these maps to estimate real
    /// travel distances around shelves in O(1) per lookup, instead of running a full A*
    /// search for every robot/order pair it scores. Robots still use A* for actual driving.
    /// </summary>
    public sealed class DistanceField
    {
        public const int Unreachable = int.MaxValue;
        private readonly int[] distances;
        private readonly int width;

        public GridPosition Target { get; }

        public DistanceField(WarehouseGrid grid, GridPosition target)
        {
            Target = target;
            width = grid.Width;
            distances = new int[grid.Width * grid.Height];
            for (int i = 0; i < distances.Length; i++) distances[i] = Unreachable;

            var queue = new Queue<GridPosition>();
            distances[target.Y * width + target.X] = 0;
            queue.Enqueue(target);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                int d = distances[p.Y * width + p.X];
                foreach (var offset in GridPosition.CardinalOffsets)
                {
                    var n = p.Offset(offset);
                    if (!grid.InBounds(n) || !grid.GetNode(n).IsStaticallyWalkable) continue;
                    // Searching backward from the target, so the real move is n -> p.
                    if (!grid.IsMoveAllowed(n, p)) continue;
                    int ni = n.Y * width + n.X;
                    if (distances[ni] != Unreachable) continue;
                    distances[ni] = d + 1;
                    queue.Enqueue(n);
                }
            }
        }

        public int DistanceFrom(GridPosition p)
        {
            int i = p.Y * width + p.X;
            return i >= 0 && i < distances.Length ? distances[i] : Unreachable;
        }
    }

    /// <summary>Lazily builds and caches one DistanceField per target cell.</summary>
    public sealed class DistanceCache
    {
        private readonly WarehouseGrid grid;
        private readonly Dictionary<GridPosition, DistanceField> fields = new Dictionary<GridPosition, DistanceField>();

        public DistanceCache(WarehouseGrid grid) { this.grid = grid; }

        /// <summary>Shortest walkable step count between two cells (static obstacles only).</summary>
        public int Distance(GridPosition from, GridPosition to)
        {
            if (!fields.TryGetValue(to, out var field))
            {
                field = new DistanceField(grid, to);
                fields[to] = field;
            }
            return field.DistanceFrom(from);
        }
    }
}
