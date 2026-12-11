namespace WarehouseIQ.Core
{
    /// <summary>What occupies a grid cell. Static cell types never change during a shift.</summary>
    public enum CellType
    {
        Floor,
        Wall,
        Shelf,
        Pillar,
        ChargingStation,
        ShippingDock,
        Parking
    }

    /// <summary>
    /// One cell of the warehouse grid. A cell is walkable when its static type allows travel
    /// and the player has not placed a temporary lane block on it.
    /// </summary>
    public sealed class GridNode
    {
        public GridPosition Position { get; }
        public CellType Type { get; }

        /// <summary>Temporary obstacle placed by the player to close a travel lane.</summary>
        public bool IsTemporarilyBlocked { get; internal set; }

        public GridNode(GridPosition position, CellType type)
        {
            Position = position;
            Type = type;
        }

        /// <summary>True when the static cell type can ever be driven over.</summary>
        public bool IsStaticallyWalkable =>
            Type == CellType.Floor || Type == CellType.ChargingStation ||
            Type == CellType.ShippingDock || Type == CellType.Parking;

        public bool IsWalkable => IsStaticallyWalkable && !IsTemporarilyBlocked;
    }
}
