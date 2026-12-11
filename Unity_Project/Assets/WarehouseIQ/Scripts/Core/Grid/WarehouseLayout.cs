using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// The single implemented level: "Distribution Center 7". Kept as data so the grid,
    /// the 3D scene and the tests all agree on exactly the same floor plan.
    /// </summary>
    public static class WarehouseLayout
    {
        public static readonly string[] DistributionCenter7 =
        {
            "##############################",
            "#C.C.C.C.....PPPPPPPP........#",
            "#.......................O....#",
            "#............................#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#............................#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#............................#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#..SSSSSS...SSSSSS...SSSSSS..#",
            "#............................#",
            "#............O...............#",
            "#...D.....D.....D.....D......#",
            "##############################",
        };

        /// <summary>
        /// Creates one storage location for every shelf cell that faces an open aisle.
        /// The access cell is the walkable cell directly above or below the shelf,
        /// which is where a robot parks while it collects the package.
        /// </summary>
        public static List<StorageLocation> BuildStorageLocations(WarehouseGrid grid)
        {
            var locations = new List<StorageLocation>();
            int shelfRowIndex = 0;
            var slotCounters = new Dictionary<string, int>();
            for (int y = 0; y < grid.Height; y++)
            {
                bool rowHasShelf = false;
                for (int x = 0; x < grid.Width; x++)
                {
                    var shelf = new GridPosition(x, y);
                    if (grid.GetNode(shelf).Type != CellType.Shelf) continue;
                    rowHasShelf = true;

                    var above = new GridPosition(x, y - 1);
                    var below = new GridPosition(x, y + 1);
                    GridPosition? access = null;
                    if (grid.InBounds(above) && grid.GetNode(above).IsStaticallyWalkable) access = above;
                    else if (grid.InBounds(below) && grid.GetNode(below).IsStaticallyWalkable) access = below;
                    if (access == null) continue;

                    char block = (char)('A' + BlockIndexForColumn(x));
                    string rackKey = block + (shelfRowIndex + 1).ToString();
                    slotCounters.TryGetValue(rackKey, out int slot);
                    slotCounters[rackKey] = ++slot;
                    string id = rackKey + "-" + slot.ToString("00");
                    locations.Add(new StorageLocation(id, shelf, access.Value));
                }
                if (rowHasShelf) shelfRowIndex++;
            }
            return locations;
        }

        private static int BlockIndexForColumn(int x)
        {
            if (x < 10) return 0;
            if (x < 19) return 1;
            return 2;
        }
    }
}
