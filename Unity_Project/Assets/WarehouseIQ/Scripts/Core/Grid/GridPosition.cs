using System;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Integer cell coordinate on the warehouse grid. X grows to the east (columns),
    /// Y grows to the south (rows), matching the order of lines in the layout map.
    /// Immutable value type so it can be used safely as a dictionary key.
    /// </summary>
    [Serializable]
    public readonly struct GridPosition : IEquatable<GridPosition>
    {
        public readonly int X;
        public readonly int Y;

        public GridPosition(int x, int y)
        {
            X = x;
            Y = y;
        }

        /// <summary>The four orthogonal neighbor offsets (robots move in four directions only).</summary>
        public static readonly GridPosition[] CardinalOffsets =
        {
            new GridPosition(0, -1), new GridPosition(1, 0), new GridPosition(0, 1), new GridPosition(-1, 0)
        };

        /// <summary>Manhattan (taxicab) distance: |dx| + |dy|. Admissible for 4-way movement with unit step cost.</summary>
        public static int Manhattan(GridPosition a, GridPosition b)
        {
            return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        }

        public GridPosition Offset(GridPosition delta)
        {
            return new GridPosition(X + delta.X, Y + delta.Y);
        }

        public bool Equals(GridPosition other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridPosition other && Equals(other);
        public override int GetHashCode() => (X * 73856093) ^ (Y * 19349663);
        public static bool operator ==(GridPosition a, GridPosition b) => a.Equals(b);
        public static bool operator !=(GridPosition a, GridPosition b) => !a.Equals(b);
        public override string ToString() => "(" + X + "," + Y + ")";
    }
}
