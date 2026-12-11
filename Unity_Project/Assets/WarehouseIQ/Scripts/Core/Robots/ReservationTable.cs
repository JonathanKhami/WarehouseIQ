using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Collision manager based on grid-cell reservations.
    ///
    /// Rule 1: every robot always holds a reservation on the cell it is standing on.
    /// Rule 2: before moving, a robot must reserve the next cell on its path. If another robot
    ///         holds it, the move is refused and the robot waits (or re-plans).
    /// Rule 3: while moving between two cells a robot holds BOTH cells; it releases the cell
    ///         behind it only after it has fully arrived.
    ///
    /// Because a cell can have only one holder, two robots can never be in the same cell, and
    /// two robots can never swap places through each other (each one holds the cell the other
    /// wants). Those head-on cases are resolved by the deadlock rules in RobotAgent.
    /// </summary>
    public sealed class ReservationTable
    {
        private readonly Dictionary<GridPosition, int> holderByCell = new Dictionary<GridPosition, int>();

        public int RefusedRequests { get; private set; }

        /// <summary>Attempts to reserve a cell for a robot. Re-reserving your own cell succeeds.</summary>
        public bool TryReserve(GridPosition cell, int robotId)
        {
            if (holderByCell.TryGetValue(cell, out int holder))
            {
                if (holder == robotId) return true;
                RefusedRequests++;
                return false;
            }
            holderByCell[cell] = robotId;
            return true;
        }

        /// <summary>Releases a cell only if this robot holds it (protects against double-release bugs).</summary>
        public void Release(GridPosition cell, int robotId)
        {
            if (holderByCell.TryGetValue(cell, out int holder) && holder == robotId)
                holderByCell.Remove(cell);
        }

        public bool IsReserved(GridPosition cell) => holderByCell.ContainsKey(cell);

        public bool IsReservedByOther(GridPosition cell, int robotId) =>
            holderByCell.TryGetValue(cell, out int holder) && holder != robotId;

        public int HolderOf(GridPosition cell) => holderByCell.TryGetValue(cell, out int holder) ? holder : -1;

        /// <summary>All cells held by robots other than the given one (used as soft obstacles when re-routing).</summary>
        public HashSet<GridPosition> CellsHeldByOthers(int robotId)
        {
            var set = new HashSet<GridPosition>();
            foreach (var pair in holderByCell)
                if (pair.Value != robotId) set.Add(pair.Key);
            return set;
        }

        public int Count => holderByCell.Count;
    }
}
