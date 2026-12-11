using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Grid representation of the warehouse floor. Built from an ASCII layout map so the
    /// same layout drives the simulation, the 3D view and the unit tests.
    ///
    /// Legend:
    ///   #  wall            S  shelf (blocked; storage locations face its open sides)
    ///   O  pillar          .  floor / travel lane
    ///   C  charging pad    D  shipping dock
    ///   P  parking spot (idle robots wait here)
    /// </summary>
    public sealed class WarehouseGrid
    {
        private readonly GridNode[,] nodes;

        public int Width { get; }
        public int Height { get; }

        /// <summary>Raised whenever a temporary lane block is added or removed.</summary>
        public event Action<GridPosition, bool> LaneBlockChanged;

        /// <summary>Incremented whenever walkability changes, so cached paths can detect stale data.</summary>
        public int Version { get; private set; }

        public WarehouseGrid(int width, int height, Func<int, int, CellType> cellFactory)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Grid dimensions must be positive.");
            Width = width;
            Height = height;
            nodes = new GridNode[width, height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    nodes[x, y] = new GridNode(new GridPosition(x, y), cellFactory(x, y));
        }

        /// <summary>Parses a layout map. Every row must have the same length.</summary>
        public static WarehouseGrid FromMap(string[] rows)
        {
            if (rows == null || rows.Length == 0) throw new ArgumentException("Layout map is empty.");
            int width = rows[0].Length;
            foreach (string row in rows)
                if (row.Length != width) throw new ArgumentException("All layout rows must have equal length.");

            return new WarehouseGrid(width, rows.Length, (x, y) => ParseCell(rows[y][x]));
        }

        private static CellType ParseCell(char c)
        {
            switch (c)
            {
                case '#': return CellType.Wall;
                case 'S': return CellType.Shelf;
                case 'O': return CellType.Pillar;
                case 'C': return CellType.ChargingStation;
                case 'D': return CellType.ShippingDock;
                case 'P': return CellType.Parking;
                case '.': return CellType.Floor;
                default: throw new ArgumentException("Unknown layout character '" + c + "'.");
            }
        }

        public bool InBounds(GridPosition p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;

        public GridNode GetNode(GridPosition p)
        {
            if (!InBounds(p)) throw new ArgumentOutOfRangeException(nameof(p), "Position " + p + " is outside the grid.");
            return nodes[p.X, p.Y];
        }

        public bool IsWalkable(GridPosition p) => InBounds(p) && nodes[p.X, p.Y].IsWalkable;

        public IEnumerable<GridPosition> AllPositions()
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    yield return new GridPosition(x, y);
        }

        public List<GridPosition> FindCells(CellType type)
        {
            var result = new List<GridPosition>();
            foreach (var p in AllPositions())
                if (nodes[p.X, p.Y].Type == type) result.Add(p);
            return result;
        }

        /// <summary>Fills the buffer with walkable 4-way neighbors that may legally be entered from p
        /// (respects one-way aisles). No allocation per call.</summary>
        public void GetWalkableNeighbors(GridPosition p, List<GridPosition> buffer)
        {
            buffer.Clear();
            foreach (var offset in GridPosition.CardinalOffsets)
            {
                var n = p.Offset(offset);
                if (IsWalkable(n) && IsMoveAllowed(p, n)) buffer.Add(n);
            }
        }

        // ---------------------------------------------------------------
        //  One-way aisles
        // ---------------------------------------------------------------

        /// <summary>
        /// A narrow aisle cell is a floor cell with a shelf directly above AND below it: only one
        /// robot fits across, so two robots meeting head-on there could never pass. Like real
        /// AMR deployments, those aisles are one-way. Direction alternates by aisle row:
        /// returns +1 for eastbound, -1 for westbound, 0 when the cell is two-way.
        /// </summary>
        public int OneWayDirection(GridPosition p)
        {
            if (!InBounds(p) || nodes[p.X, p.Y].Type != CellType.Floor) return 0;
            var above = new GridPosition(p.X, p.Y - 1);
            var below = new GridPosition(p.X, p.Y + 1);
            bool narrow = InBounds(above) && InBounds(below) &&
                          nodes[above.X, above.Y].Type == CellType.Shelf &&
                          nodes[below.X, below.Y].Type == CellType.Shelf;
            if (!narrow) return 0;
            return (p.Y / 3) % 2 == 0 ? 1 : -1;
        }

        /// <summary>True if a robot may drive from 'from' into the adjacent cell 'to' under the one-way rules.</summary>
        public bool IsMoveAllowed(GridPosition from, GridPosition to)
        {
            int dx = to.X - from.X;
            if (dx == 0) return true; // vertical moves are never restricted
            int dirFrom = OneWayDirection(from);
            int dirTo = OneWayDirection(to);
            if (dirFrom != 0 && dx != dirFrom) return false;
            if (dirTo != 0 && dx != dirTo) return false;
            return true;
        }

        /// <summary>
        /// Player lane blocking. Only plain floor lanes can be blocked, so stations, docks and
        /// shelves always stay reachable by design. Returns false if the cell cannot be toggled.
        /// </summary>
        public bool SetTemporaryBlock(GridPosition p, bool blocked)
        {
            if (!InBounds(p)) return false;
            var node = nodes[p.X, p.Y];
            if (node.Type != CellType.Floor) return false;
            if (node.IsTemporarilyBlocked == blocked) return true;
            node.IsTemporarilyBlocked = blocked;
            Version++;
            LaneBlockChanged?.Invoke(p, blocked);
            return true;
        }
    }
}
