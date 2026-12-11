using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Generates customer orders over the shift and keeps them in a queue.
    ///
    /// Arrivals follow a Poisson process whose rate grows linearly with time:
    ///   lambda(t) = lambda0 * (1 + g * t / T)
    /// After each arrival the gap to the next one is drawn from an exponential distribution
    ///   gap = -ln(1 - u) / lambda(t),   u ~ Uniform[0, 1)
    /// so the average gap is 1 / lambda(t). A seeded random generator makes every run with the
    /// same seed produce exactly the same orders, which is what makes the strategy comparison fair.
    /// </summary>
    public sealed class OrderManager
    {
        private readonly ShiftConfig config;
        private readonly InventoryManager inventory;
        private readonly IReadOnlyList<GridPosition> docks;
        private readonly Random random;
        private readonly List<WarehouseOrder> allOrders = new List<WarehouseOrder>();
        private readonly List<WarehouseOrder> pending = new List<WarehouseOrder>();
        private int nextId = 1;

        public float NextArrivalTime { get; private set; }
        public IReadOnlyList<WarehouseOrder> AllOrders => allOrders;
        /// <summary>Unassigned orders in arrival order (FIFO).</summary>
        public IReadOnlyList<WarehouseOrder> PendingOrders => pending;
        public int StockoutsSkipped { get; private set; }

        public event Action<WarehouseOrder> OrderCreated;

        public OrderManager(ShiftConfig config, InventoryManager inventory, IReadOnlyList<GridPosition> docks, Random random)
        {
            this.config = config;
            this.inventory = inventory;
            this.docks = docks;
            this.random = random;
            if (docks == null || docks.Count == 0) throw new ArgumentException("At least one shipping dock is required.");
            NextArrivalTime = config.FirstOrderDelay;
        }

        /// <summary>Creates every order whose arrival time has passed. Returns how many were created.</summary>
        public int Update(float now)
        {
            int created = 0;
            // Stop generating once the shift is over.
            while (now >= NextArrivalTime && NextArrivalTime < config.ShiftDuration)
            {
                if (CreateOrder(NextArrivalTime) != null) created++;
                float rate = Math.Max(0.0001f, config.ArrivalRateAt(NextArrivalTime));
                double u = random.NextDouble();
                NextArrivalTime += (float)(-Math.Log(1.0 - u) / rate);
            }
            return created;
        }

        /// <summary>Creates one order at the given time. Public so tests and tools can inject orders.</summary>
        public WarehouseOrder CreateOrder(float time, OrderPriority? forcedPriority = null, StorageLocation forcedLocation = null)
        {
            StorageLocation location;
            if (forcedLocation != null)
                location = inventory.TryReserve(forcedLocation) ? forcedLocation : null;
            else
                location = inventory.ReserveRandomAvailable(random);

            if (location == null)
            {
                StockoutsSkipped++;
                return null;
            }

            int dockIndex = random.Next(docks.Count);
            OrderPriority priority = forcedPriority ??
                (random.NextDouble() < config.HighPriorityChanceAt(time) ? OrderPriority.High : OrderPriority.Normal);
            float window = priority == OrderPriority.High ? config.HighPriorityDeadline : config.NormalDeadline;

            var order = new WarehouseOrder(nextId++, location, docks[dockIndex], dockIndex, priority, time, time + window);
            allOrders.Add(order);
            pending.Add(order);
            OrderCreated?.Invoke(order);
            return order;
        }

        public void MarkAssigned(WarehouseOrder order, int robotId, float now)
        {
            if (order.Status != OrderStatus.Pending)
                throw new InvalidOperationException(order.Code + " is not pending and cannot be assigned.");
            order.Status = OrderStatus.Assigned;
            order.AssignedRobotId = robotId;
            order.AssignedAt = now;
            pending.Remove(order);
        }

        /// <summary>Puts an order back in the queue (robot sent to charge, or destination unreachable).</summary>
        public void ReturnToQueue(WarehouseOrder order)
        {
            if (order.Status != OrderStatus.Assigned) return;
            order.Status = OrderStatus.Pending;
            order.AssignedRobotId = -1;
            order.TimesReassigned++;
            // Keep the queue sorted by creation time so FIFO stays correct.
            int index = pending.FindIndex(o => o.CreatedAt > order.CreatedAt);
            if (index < 0) pending.Add(order); else pending.Insert(index, order);
        }

        /// <summary>Player action: promote a pending or active order to high priority.</summary>
        public bool Expedite(int orderId)
        {
            var order = allOrders.Find(o => o.Id == orderId);
            if (order == null || order.IsCompleted) return false;
            order.Priority = OrderPriority.High;
            order.ExpeditedByPlayer = true;
            return true;
        }

        public WarehouseOrder Find(int orderId) => allOrders.Find(o => o.Id == orderId);

        public int CountWithStatus(OrderStatus status)
        {
            int n = 0;
            foreach (var o in allOrders) if (o.Status == status) n++;
            return n;
        }

        public int CountOverdue(float now)
        {
            int n = 0;
            foreach (var o in allOrders) if (o.IsOverdueAt(now)) n++;
            return n;
        }
    }
}
