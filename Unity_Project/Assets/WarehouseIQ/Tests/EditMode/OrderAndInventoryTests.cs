using System;
using System.Collections.Generic;
using NUnit.Framework;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    [TestFixture]
    public class OrderAndInventoryTests
    {
        private static InventoryManager MakeInventory(int stockEach, out List<StorageLocation> locations)
        {
            var grid = WarehouseGrid.FromMap(WarehouseLayout.DistributionCenter7);
            locations = WarehouseLayout.BuildStorageLocations(grid);
            return new InventoryManager(locations, new Random(1), stockEach, stockEach);
        }

        [Test]
        public void ArrivalRateFollowsLinearGrowthFormula()
        {
            var c = new ShiftConfig { BaseArrivalRate = 0.1f, ArrivalGrowth = 1.5f, ShiftDuration = 300f };
            Assert.AreEqual(0.1f, c.ArrivalRateAt(0f), 1e-5f);
            Assert.AreEqual(0.175f, c.ArrivalRateAt(150f), 1e-5f);   // 0.1 * (1 + 1.5 * 0.5)
            Assert.AreEqual(0.25f, c.ArrivalRateAt(300f), 1e-5f);    // 0.1 * (1 + 1.5)
            Assert.AreEqual(0.25f, c.ArrivalRateAt(999f), 1e-5f, "Rate is capped at the end of the shift");
            Assert.AreEqual(52.5f, c.ExpectedOrderCount, 1e-3f);     // 0.1 * 300 * (1 + 0.75)
        }

        [Test]
        public void OrderGenerationIsDeterministicForASeed()
        {
            var a = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 42), SchedulingStrategy.FirstInFirstOut);
            var b = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 42), SchedulingStrategy.PriorityDistance);
            a.Orders.Update(200f);
            b.Orders.Update(200f);
            Assert.AreEqual(a.Orders.AllOrders.Count, b.Orders.AllOrders.Count);
            Assert.Greater(a.Orders.AllOrders.Count, 10);
            for (int i = 0; i < a.Orders.AllOrders.Count; i++)
            {
                Assert.AreEqual(a.Orders.AllOrders[i].PackageLocation.Id, b.Orders.AllOrders[i].PackageLocation.Id);
                Assert.AreEqual(a.Orders.AllOrders[i].CreatedAt, b.Orders.AllOrders[i].CreatedAt, 1e-4f);
                Assert.AreEqual(a.Orders.AllOrders[i].Priority, b.Orders.AllOrders[i].Priority);
            }
        }

        [Test]
        public void GeneratedOrdersHaveAllRequiredFields()
        {
            var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 5), SchedulingStrategy.PriorityDistance);
            sim.Orders.Update(120f);
            Assert.Greater(sim.Orders.AllOrders.Count, 0);
            int lastId = 0;
            foreach (var o in sim.Orders.AllOrders)
            {
                Assert.Greater(o.Id, lastId, "IDs must be unique and increasing");
                lastId = o.Id;
                Assert.IsNotNull(o.PackageLocation);
                Assert.Contains(o.Destination, new List<GridPosition>(sim.Docks));
                Assert.AreEqual(OrderStatus.Pending, o.Status);
                float window = o.Priority == OrderPriority.High ? sim.Config.HighPriorityDeadline : sim.Config.NormalDeadline;
                Assert.AreEqual(o.CreatedAt + window, o.Deadline, 1e-3f);
            }
        }

        [Test]
        public void HighPriorityShareGrowsDuringTheShift()
        {
            var c = ShiftConfig.ForDifficulty(Difficulty.Normal);
            Assert.Less(c.HighPriorityChanceAt(0f), c.HighPriorityChanceAt(c.ShiftDuration));
            Assert.AreEqual(c.HighPriorityStart, c.HighPriorityChanceAt(0f), 1e-5f);
            Assert.AreEqual(c.HighPriorityEnd, c.HighPriorityChanceAt(c.ShiftDuration), 1e-5f);
        }

        [Test]
        public void QueueKeepsArrivalOrderWhenAnOrderIsReturned()
        {
            var sim = TestWorlds.MiniSim();
            var o1 = sim.Orders.CreateOrder(1f, OrderPriority.Normal);
            var o2 = sim.Orders.CreateOrder(2f, OrderPriority.Normal);
            var o3 = sim.Orders.CreateOrder(3f, OrderPriority.Normal);
            sim.Orders.MarkAssigned(o1, 1, 3f);
            CollectionEqual(new[] { o2, o3 }, sim.Orders.PendingOrders);
            sim.Orders.ReturnToQueue(o1);
            CollectionEqual(new[] { o1, o2, o3 }, sim.Orders.PendingOrders);
            Assert.AreEqual(1, o1.TimesReassigned);
        }

        [Test]
        public void ExpediteRaisesPriority()
        {
            var sim = TestWorlds.MiniSim();
            var o = sim.Orders.CreateOrder(1f, OrderPriority.Normal);
            Assert.IsTrue(sim.ExpediteOrder(o.Id));
            Assert.AreEqual(OrderPriority.High, o.Priority);
            Assert.IsTrue(o.ExpeditedByPlayer);
            Assert.IsFalse(sim.ExpediteOrder(99999), "Unknown order IDs are rejected");
        }

        [Test]
        public void AssigningANonPendingOrderThrows()
        {
            var sim = TestWorlds.MiniSim();
            var o = sim.Orders.CreateOrder(1f, OrderPriority.Normal);
            sim.Orders.MarkAssigned(o, 1, 1f);
            Assert.Throws<InvalidOperationException>(() => sim.Orders.MarkAssigned(o, 2, 1f));
        }

        [Test]
        public void ReservationReducesAvailableButNotStock()
        {
            var inv = MakeInventory(3, out var locs);
            var loc = locs[0];
            Assert.IsTrue(inv.TryReserve(loc));
            Assert.AreEqual(3, loc.Stock);
            Assert.AreEqual(2, loc.Available);
        }

        [Test]
        public void CollectingUpdatesStockAndTotals()
        {
            var inv = MakeInventory(2, out var locs);
            int before = inv.TotalStock;
            var loc = locs[4];
            inv.TryReserve(loc);
            Assert.IsTrue(inv.CollectReserved(loc));
            Assert.AreEqual(1, loc.Stock);
            Assert.AreEqual(0, loc.Reserved);
            Assert.AreEqual(before - 1, inv.TotalStock);
            Assert.AreEqual(1, inv.TotalPicked);
        }

        [Test]
        public void ThePackageCannotBeCollectedTwice()
        {
            var inv = MakeInventory(1, out var locs);
            var loc = locs[0];
            Assert.IsTrue(inv.TryReserve(loc));
            Assert.IsFalse(inv.TryReserve(loc), "Only one unit exists, so a second order cannot reserve it");
            Assert.IsTrue(inv.CollectReserved(loc));
            Assert.IsFalse(inv.CollectReserved(loc), "A second robot cannot collect the same package");
            Assert.AreEqual(0, loc.Stock);
        }

        [Test]
        public void SoldOutWarehouseSkipsOrdersInsteadOfCrashing()
        {
            var grid = WarehouseGrid.FromMap(TestWorlds.MiniWarehouse);
            var locs = WarehouseLayout.BuildStorageLocations(grid);
            var inv = new InventoryManager(locs, new Random(1), 0, 0);
            var om = new OrderManager(new ShiftConfig(), inv, grid.FindCells(CellType.ShippingDock), new Random(1));
            Assert.IsNull(om.CreateOrder(1f));
            Assert.AreEqual(1, om.StockoutsSkipped);
        }

        [Test]
        public void RestockRefillsOnlyEmptyLocations()
        {
            var inv = MakeInventory(1, out var locs);
            inv.TryReserve(locs[0]);
            inv.CollectReserved(locs[0]);
            Assert.AreEqual(1, inv.EmptyLocations);
            Assert.AreEqual(1, inv.RestockEmpty(new Random(2), 3, 3));
            Assert.AreEqual(3, locs[0].Stock);
            Assert.AreEqual(1, locs[1].Stock);
        }

        [Test]
        public void StorageLocationsFaceWalkableAisles()
        {
            var grid = WarehouseGrid.FromMap(WarehouseLayout.DistributionCenter7);
            var locs = WarehouseLayout.BuildStorageLocations(grid);
            Assert.AreEqual(108, locs.Count, "6 shelf rows x 18 shelf cells");
            var ids = new HashSet<string>();
            foreach (var l in locs)
            {
                Assert.IsTrue(ids.Add(l.Id), "Duplicate location ID " + l.Id);
                Assert.AreEqual(CellType.Shelf, grid.GetNode(l.ShelfCell).Type);
                Assert.IsTrue(grid.GetNode(l.AccessCell).IsStaticallyWalkable);
                Assert.AreEqual(1, GridPosition.Manhattan(l.ShelfCell, l.AccessCell));
            }
        }

        private static void CollectionEqual(IList<WarehouseOrder> expected, IReadOnlyList<WarehouseOrder> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++) Assert.AreSame(expected[i], actual[i]);
        }
    }
}
