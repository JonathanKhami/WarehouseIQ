using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>A shelf slot that holds identical packages (one SKU per slot for simplicity).</summary>
    public sealed class StorageLocation
    {
        public string Id { get; }
        public GridPosition ShelfCell { get; }
        /// <summary>Walkable cell next to the shelf where a robot stops to pick.</summary>
        public GridPosition AccessCell { get; }
        public int Stock { get; internal set; }
        /// <summary>Units promised to orders that have not been picked yet.</summary>
        public int Reserved { get; internal set; }
        public int Available => Stock - Reserved;

        public StorageLocation(string id, GridPosition shelfCell, GridPosition accessCell)
        {
            Id = id;
            ShelfCell = shelfCell;
            AccessCell = accessCell;
        }
    }

    /// <summary>
    /// Tracks stock at every storage location. An order reserves one unit when it is created,
    /// and the unit is removed from stock only when a robot physically collects it.
    /// The reservation is what stops two orders (and so two robots) from claiming the same package.
    /// </summary>
    public sealed class InventoryManager
    {
        private readonly List<StorageLocation> locations;
        private readonly Dictionary<string, StorageLocation> byId = new Dictionary<string, StorageLocation>();

        public IReadOnlyList<StorageLocation> Locations => locations;
        public int TotalPicked { get; private set; }
        public int TotalRestocked { get; private set; }

        public event Action<StorageLocation> StockChanged;

        public InventoryManager(List<StorageLocation> locations, Random random, int minStock, int maxStock)
        {
            this.locations = locations ?? throw new ArgumentNullException(nameof(locations));
            foreach (var loc in locations)
            {
                loc.Stock = random.Next(minStock, maxStock + 1);
                byId[loc.Id] = loc;
            }
        }

        public StorageLocation Get(string id) => byId.TryGetValue(id, out var loc) ? loc : null;

        public int TotalStock
        {
            get { int sum = 0; foreach (var l in locations) sum += l.Stock; return sum; }
        }

        public int TotalAvailable
        {
            get { int sum = 0; foreach (var l in locations) sum += Math.Max(0, l.Available); return sum; }
        }

        public int EmptyLocations
        {
            get { int n = 0; foreach (var l in locations) if (l.Stock == 0) n++; return n; }
        }

        /// <summary>Reserves one unit at a random location that still has free stock. Returns null when sold out.</summary>
        public StorageLocation ReserveRandomAvailable(Random random)
        {
            int candidates = 0;
            foreach (var l in locations) if (l.Available > 0) candidates++;
            if (candidates == 0) return null;
            int pick = random.Next(candidates);
            foreach (var l in locations)
            {
                if (l.Available <= 0) continue;
                if (pick-- == 0)
                {
                    l.Reserved++;
                    StockChanged?.Invoke(l);
                    return l;
                }
            }
            return null;
        }

        public bool TryReserve(StorageLocation location)
        {
            if (location == null || location.Available <= 0) return false;
            location.Reserved++;
            StockChanged?.Invoke(location);
            return true;
        }

        /// <summary>Called when a robot picks up a reserved unit: stock and reservation both drop by one.</summary>
        public bool CollectReserved(StorageLocation location)
        {
            if (location == null || location.Reserved <= 0 || location.Stock <= 0) return false;
            location.Reserved--;
            location.Stock--;
            TotalPicked++;
            StockChanged?.Invoke(location);
            return true;
        }

        /// <summary>Gives a reservation back (e.g. if an order is cancelled before pickup).</summary>
        public void ReleaseReservation(StorageLocation location)
        {
            if (location == null || location.Reserved <= 0) return;
            location.Reserved--;
            StockChanged?.Invoke(location);
        }

        /// <summary>Simple replenishment: empty slots get refilled by the night crew between waves.</summary>
        public int RestockEmpty(Random random, int minStock, int maxStock)
        {
            int refilled = 0;
            foreach (var l in locations)
            {
                if (l.Stock > 0) continue;
                l.Stock = random.Next(minStock, maxStock + 1);
                TotalRestocked += l.Stock;
                refilled++;
                StockChanged?.Invoke(l);
            }
            return refilled;
        }
    }
}
