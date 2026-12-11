using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// The simulation engine for one warehouse shift. It owns every subsystem and advances them
    /// in a fixed order on a fixed time step, so a given seed and set of player actions always
    /// produces the same result (needed for fair algorithm comparisons and repeatable tests).
    ///
    /// Update order each step:
    ///   1. Order generation      (OrderManager)
    ///   2. Task assignment       (ITaskScheduler, every SchedulerInterval seconds)
    ///   3. Robot state machines  (RobotAgent.Tick, in ID order)
    ///   4. Deadline checks, analytics sampling, end-of-shift check
    ///
    /// The Unity layer subscribes to the C# events below to play sounds and update visuals,
    /// which keeps the core free of any engine dependency (event-driven communication).
    /// </summary>
    public sealed class ShiftSimulation
    {
        public const float FixedStep = 0.1f;

        public ShiftConfig Config { get; }
        public WarehouseGrid Grid { get; }
        public AStarPathfinder Pathfinder { get; }
        public DistanceCache Distances { get; }
        public ReservationTable Reservations { get; }
        public InventoryManager Inventory { get; }
        public OrderManager Orders { get; }
        public AnalyticsTracker Analytics { get; }
        public ScoreCalculator Scoring { get; }
        public IReadOnlyList<RobotAgent> Robots => robots;
        public IReadOnlyList<ChargingStation> Chargers => chargers;
        public IReadOnlyList<GridPosition> Docks => docks;
        public ITaskScheduler Scheduler { get; private set; }

        public float Time { get; private set; }
        public float TimeRemaining => Math.Max(0f, Config.ShiftDuration - Time);
        public bool IsFinished { get; private set; }
        public ShiftResult Result { get; private set; }

        /// <summary>Seconds each strategy was active (the player can switch mid-shift).</summary>
        public float FifoActiveSeconds { get; private set; }
        public float PriorityActiveSeconds { get; private set; }

        private readonly List<RobotAgent> robots = new List<RobotAgent>();
        private readonly List<ChargingStation> chargers = new List<ChargingStation>();
        private readonly List<GridPosition> docks;
        private readonly HashSet<int> overdueAnnounced = new HashSet<int>();
        private readonly Random random;
        private float schedulerTimer;
        private float accumulator;

        // ---- Events for the presentation layer ----
        public event Action<WarehouseOrder> OrderCreated;
        public event Action<WarehouseOrder, RobotAgent> OrderAssigned;
        public event Action<WarehouseOrder, RobotAgent> PackagePicked;
        public event Action<WarehouseOrder, RobotAgent, int> OrderCompleted;
        public event Action<WarehouseOrder> OrderBecameOverdue;
        public event Action<RobotAgent, RobotState, RobotState> RobotStateChanged;
        public event Action<RobotAgent> RobotChargeComplete;
        public event Action<ShiftResult> ShiftEnded;

        public ShiftSimulation(ShiftConfig config, SchedulingStrategy strategy, string[] layout = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            random = new Random(config.RandomSeed);
            Grid = WarehouseGrid.FromMap(layout ?? WarehouseLayout.DistributionCenter7);
            Pathfinder = new AStarPathfinder(Grid);
            Distances = new DistanceCache(Grid);
            Reservations = new ReservationTable();

            Inventory = new InventoryManager(WarehouseLayout.BuildStorageLocations(Grid), random,
                config.MinStockPerLocation, config.MaxStockPerLocation);

            docks = Grid.FindCells(CellType.ShippingDock);
            var chargerCells = Grid.FindCells(CellType.ChargingStation);
            for (int i = 0; i < chargerCells.Count; i++) chargers.Add(new ChargingStation(i, chargerCells[i]));

            Orders = new OrderManager(config, Inventory, docks, random);
            Orders.OrderCreated += o => OrderCreated?.Invoke(o);
            Scoring = new ScoreCalculator(Orders);
            Analytics = new AnalyticsTracker(this);
            Scheduler = SchedulerFactory.Create(strategy);

            var parking = Grid.FindCells(CellType.Parking);
            if (parking.Count < config.RobotCount)
                throw new InvalidOperationException("Layout has " + parking.Count + " parking bays but " + config.RobotCount + " robots.");
            for (int i = 0; i < config.RobotCount; i++)
            {
                // Stagger starting charge so the fleet does not all need the chargers at once.
                float startBattery = 100f - 10f * (i % 4);
                var robot = new RobotAgent(i + 1, parking[i], parking[i], startBattery, this);
                robot.StateChanged += (r, from, to) => RobotStateChanged?.Invoke(r, from, to);
                robots.Add(robot);
            }
            Analytics.Update(); // sample at t = 0
        }

        // =====================================================================
        //  Time stepping
        // =====================================================================

        /// <summary>Advances by real elapsed time using a fixed-step accumulator (frame-rate independent).</summary>
        public void Advance(float elapsedSeconds)
        {
            if (IsFinished || elapsedSeconds <= 0f) return;
            accumulator += elapsedSeconds;
            int guard = 0;
            while (accumulator >= FixedStep && !IsFinished && guard++ < 2000)
            {
                Step(FixedStep);
                accumulator -= FixedStep;
            }
        }

        /// <summary>Runs the whole remaining shift instantly (benchmarks and tests).</summary>
        public ShiftResult RunToEnd()
        {
            while (!IsFinished) Step(FixedStep);
            return Result;
        }

        public void Step(float dt)
        {
            if (IsFinished) return;
            Time += dt;
            if (Scheduler.Strategy == SchedulingStrategy.FirstInFirstOut) FifoActiveSeconds += dt;
            else PriorityActiveSeconds += dt;

            Orders.Update(Time);

            schedulerTimer += dt;
            if (schedulerTimer >= Config.SchedulerInterval)
            {
                schedulerTimer = 0f;
                Scheduler.AssignPendingOrders(this);
            }

            foreach (var robot in robots) robot.Tick(dt);
            foreach (var robot in robots) robot.PostTick();

            foreach (var order in Orders.AllOrders)
            {
                if (order.IsOverdueAt(Time) && overdueAnnounced.Add(order.Id))
                    OrderBecameOverdue?.Invoke(order);
            }

            if (Inventory.TotalAvailable < 15) Inventory.RestockEmpty(random, Config.MinStockPerLocation, Config.MaxStockPerLocation);

            Analytics.Update();

            if (Time >= Config.ShiftDuration - 1e-4f) EndShift();
        }

        private void EndShift()
        {
            if (IsFinished) return;
            IsFinished = true;
            Result = ShiftResult.FromSimulation(this);
            ShiftEnded?.Invoke(Result);
        }

        // =====================================================================
        //  Services used by robots and schedulers
        // =====================================================================

        public RobotAgent GetRobot(int id)
        {
            foreach (var r in robots) if (r.Id == id) return r;
            return null;
        }

        public bool AssignOrderToRobot(WarehouseOrder order, RobotAgent robot)
        {
            if (order.Status != OrderStatus.Pending) return false;
            if (!robot.AssignOrder(order)) return false;
            Orders.MarkAssigned(order, robot.Id, Time);
            OrderAssigned?.Invoke(order, robot);
            return true;
        }

        internal void ReleaseOrderFromRobot(WarehouseOrder order)
        {
            if (order == null) return;
            Orders.ReturnToQueue(order);
        }

        internal void NotifyPackagePicked(RobotAgent robot, WarehouseOrder order)
        {
            order.Status = OrderStatus.InTransit;
            order.PickedAt = Time;
            PackagePicked?.Invoke(order, robot);
        }

        internal void CompleteOrder(RobotAgent robot, WarehouseOrder order)
        {
            order.Status = OrderStatus.Completed;
            order.CompletedAt = Time;
            Analytics.RecordCompletion(order);
            int points = Scoring.RecordDelivery(order);
            OrderCompleted?.Invoke(order, robot, points);
        }

        internal void NotifyChargeComplete(RobotAgent robot) => RobotChargeComplete?.Invoke(robot);

        /// <summary>Reserves the closest free charging pad (by walkable distance) for a robot.</summary>
        internal ChargingStation ClaimNearestFreeCharger(RobotAgent robot)
        {
            ChargingStation best = null;
            int bestDistance = int.MaxValue;
            foreach (var c in chargers)
            {
                if (!c.IsFree && c.AssignedRobotId != robot.Id) continue;
                int d = Distances.Distance(robot.Cell, c.Cell);
                if (d < bestDistance) { bestDistance = d; best = c; }
            }
            if (best != null) best.TryAssign(robot.Id);
            return best;
        }

        public int DistanceToNearestCharger(GridPosition from)
        {
            int best = DistanceField.Unreachable;
            foreach (var c in chargers) best = Math.Min(best, Distances.Distance(from, c.Cell));
            return best;
        }

        // =====================================================================
        //  Player actions
        // =====================================================================

        public void SetStrategy(SchedulingStrategy strategy)
        {
            if (Scheduler.Strategy == strategy) return;
            Scheduler = SchedulerFactory.Create(strategy);
        }

        public bool ExpediteOrder(int orderId) => Orders.Expedite(orderId);

        public bool SendRobotToCharge(int robotId)
        {
            var robot = GetRobot(robotId);
            return robot != null && robot.RequestCharge();
        }

        /// <summary>
        /// Toggles a temporary lane block. Refused if a robot stands on or holds that cell, or if
        /// the block would cut a dock, charger, parking bay or shelf access point off from the rest
        /// of the floor (so the player can slow the warehouse down, but never soft-lock it).
        /// </summary>
        public bool ToggleLaneBlock(GridPosition cell)
        {
            if (!Grid.InBounds(cell)) return false;
            var node = Grid.GetNode(cell);
            if (node.Type != CellType.Floor) return false;
            bool block = !node.IsTemporarilyBlocked;
            // Narrow one-way picking aisles cannot be closed: a robot inside could not turn back.
            if (block && Grid.OneWayDirection(cell) != 0) return false;
            if (block)
            {
                if (Reservations.IsReserved(cell)) return false;
                foreach (var loc in Inventory.Locations) if (loc.AccessCell == cell) return false;
                Grid.SetTemporaryBlock(cell, true);
                if (!KeyCellsStillConnected())
                {
                    Grid.SetTemporaryBlock(cell, false);
                    return false;
                }
                return true;
            }
            return Grid.SetTemporaryBlock(cell, false);
        }

        public int LaneBlockCount
        {
            get
            {
                int n = 0;
                foreach (var p in Grid.AllPositions()) if (Grid.GetNode(p).IsTemporarilyBlocked) n++;
                return n;
            }
        }

        /// <summary>
        /// Checks that every dock, charger, parking bay, shelf access point and robot can still reach
        /// the first dock AND be reached from it. Two flood fills are needed because one-way aisles
        /// make the grid a directed graph (reachable "from" is not the same as reachable "to").
        /// </summary>
        private bool KeyCellsStillConnected()
        {
            var forward = Flood(docks[0], reverse: false);
            var backward = Flood(docks[0], reverse: true);
            bool Ok(GridPosition p) => forward.Contains(p) && backward.Contains(p);
            foreach (var d in docks) if (!Ok(d)) return false;
            foreach (var c in chargers) if (!Ok(c.Cell)) return false;
            foreach (var r in robots) if (!Ok(r.HomeCell) || !Ok(r.Cell) || !Ok(r.NextCell)) return false;
            foreach (var loc in Inventory.Locations) if (!Ok(loc.AccessCell)) return false;
            return true;
        }

        private HashSet<GridPosition> Flood(GridPosition start, bool reverse)
        {
            var seen = new HashSet<GridPosition> { start };
            var queue = new Queue<GridPosition>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                foreach (var offset in GridPosition.CardinalOffsets)
                {
                    var n = p.Offset(offset);
                    if (!Grid.IsWalkable(n) || seen.Contains(n)) continue;
                    bool allowed = reverse ? Grid.IsMoveAllowed(n, p) : Grid.IsMoveAllowed(p, n);
                    if (!allowed) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
            return seen;
        }
    }
}
