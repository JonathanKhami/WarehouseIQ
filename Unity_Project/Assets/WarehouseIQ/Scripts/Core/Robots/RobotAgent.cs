using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// One autonomous warehouse robot: its data plus the finite-state-machine logic that drives it.
    /// The Unity RobotView only reads from this class to draw the robot; all decisions happen here,
    /// which keeps the behavior deterministic and testable without the engine.
    ///
    /// Movement model: the robot always stands on, or travels between, grid cells. To step into the
    /// next cell it must first reserve it in the ReservationTable (see that class for the rules).
    /// </summary>
    public sealed class RobotAgent
    {
        // ---- Identity and static data ----
        public int Id { get; }
        public string Name => "AMR-" + Id.ToString("00");
        public GridPosition HomeCell { get; }

        // ---- Live state ----
        public RobotState State { get; private set; } = RobotState.Idle;
        /// <summary>While Waiting, the state the robot will resume when the way is clear.</summary>
        public RobotState ResumeState { get; private set; } = RobotState.Idle;
        public RobotState LogicalState => State == RobotState.Waiting ? ResumeState : State;

        public GridPosition Cell { get; private set; }
        /// <summary>The cell being entered. Equals Cell when the robot is standing still.</summary>
        public GridPosition NextCell { get; private set; }
        /// <summary>0..1 progress from Cell to NextCell, used for smooth rendering.</summary>
        public float MoveProgress { get; private set; }
        public bool IsMoving => NextCell != Cell;

        public float Battery { get; private set; }
        public float Speed { get; }
        public WarehouseOrder CurrentOrder { get; private set; }
        public bool IsCarryingPackage { get; private set; }
        public GridPosition? Destination { get; private set; }
        public ChargingStation AssignedCharger { get; private set; }
        /// <summary>Set by the player; the robot charges as soon as it has no package on board.</summary>
        public bool ChargeRequested { get; private set; }
        public string StatusDetail { get; private set; } = "";

        // ---- Path ----
        private readonly List<GridPosition> path = new List<GridPosition>();
        private int pathIndex;
        private int pathGridVersion = -1;
        public IReadOnlyList<GridPosition> Path => path;
        public int PathIndex => pathIndex;

        // ---- Timers ----
        private float stateTimer;
        private float waitTimer;
        private float unreachableTimer;
        private float retryTimer;
        private float nextSidestepAt;

        // ---- Statistics (feed the analytics dashboard) ----
        public int CellsTravelled { get; private set; }
        public float BusyTime { get; private set; }
        public float WaitingTime { get; private set; }
        public float ChargingTime { get; private set; }
        public int OrdersDelivered { get; private set; }
        public int Reroutes { get; private set; }
        public int Sidesteps { get; private set; }
        public int ChargeVisits { get; private set; }
        public float EnergyUsed { get; private set; }

        public event Action<RobotAgent, RobotState, RobotState> StateChanged;

        private readonly ShiftSimulation sim;
        private ShiftConfig Config => sim.Config;

        public RobotAgent(int id, GridPosition startCell, GridPosition homeCell, float startBattery, ShiftSimulation sim)
        {
            Id = id;
            Cell = startCell;
            NextCell = startCell;
            HomeCell = homeCell;
            Battery = Clamp(startBattery, 0f, 100f);
            this.sim = sim ?? throw new ArgumentNullException(nameof(sim));
            Speed = sim.Config.RobotSpeed;
            nextSidestepAt = sim.Config.SidestepAfterWaiting;
            if (!sim.Reservations.TryReserve(startCell, id))
                throw new InvalidOperationException(Name + " cannot start on an occupied cell " + startCell);
        }

        // =====================================================================
        //  State machine
        // =====================================================================

        private void ChangeState(RobotState next)
        {
            if (next == State) return;
            if (!RobotStateMachine.IsValidTransition(State, next))
                throw new InvalidOperationException(Name + ": illegal transition " + State + " -> " + next);
            var previous = State;
            State = next;
            stateTimer = 0f;
            StateChanged?.Invoke(this, previous, next);
        }

        private void EnterWaiting()
        {
            if (State == RobotState.Waiting) return;
            ResumeState = State;
            ChangeState(RobotState.Waiting);
        }

        private void ExitWaiting()
        {
            if (State != RobotState.Waiting) return;
            ChangeState(ResumeState);
        }

        /// <summary>Moves to a new task state. If currently Waiting, the new state becomes the resume target.</summary>
        private void SetTask(RobotState next)
        {
            if (State == RobotState.Waiting)
            {
                // Leave Waiting directly for the new task (legal transitions out of Waiting cover all tasks).
                ResumeState = next;
                ChangeState(next);
            }
            else
            {
                ChangeState(next);
            }
            waitTimer = 0f;
            unreachableTimer = 0f;
            ResetDeadlockTimers();
            rerouteTried = false;
        }

        // =====================================================================
        //  Commands from the scheduler and the player
        // =====================================================================

        /// <summary>Scheduler hands this robot an order. Fails if the robot is not available.</summary>
        public bool AssignOrder(WarehouseOrder order)
        {
            if (order == null || !RobotStateMachine.CanAcceptTask(LogicalState) || CurrentOrder != null || ChargeRequested)
                return false;
            CurrentOrder = order;
            SetTask(RobotState.TravelingToInventory);
            PlanPathTo(order.PackageLocation.AccessCell);
            StatusDetail = "Heading to " + order.PackageLocation.Id;
            return true;
        }

        /// <summary>
        /// Player command: send this robot to charge. An order that has not been picked up yet goes
        /// back to the queue; if a package is on board the robot finishes that delivery first.
        /// </summary>
        public bool RequestCharge()
        {
            if (State == RobotState.Charging || LogicalState == RobotState.ReturningToCharger) return false;
            ChargeRequested = true;
            if (!IsCarryingPackage && LogicalState != RobotState.CollectingPackage)
            {
                if (CurrentOrder != null)
                {
                    sim.ReleaseOrderFromRobot(CurrentOrder);
                    CurrentOrder = null;
                }
                BeginReturnToCharger();
            }
            return true;
        }

        // =====================================================================
        //  Per-tick update
        // =====================================================================

        public void Tick(float dt)
        {
            stateTimer += dt;
            if (RobotStateMachine.IsProductive(LogicalState)) BusyTime += dt;
            if (State == RobotState.Waiting) WaitingTime += dt;

            switch (LogicalState)
            {
                case RobotState.Idle:
                    DrainBattery(Config.IdleDrainPerSecond * dt);
                    TickIdle();
                    break;
                case RobotState.Parking:
                    if (Drive(dt)) { SetTask(RobotState.Idle); StatusDetail = "Parked"; }
                    break;
                case RobotState.TravelingToInventory:
                    if (Drive(dt)) { SetTask(RobotState.CollectingPackage); StatusDetail = "Picking " + CurrentOrder.PackageLocation.Id; }
                    else CheckUnreachablePickup(dt);
                    break;
                case RobotState.CollectingPackage:
                    DrainBattery(Config.WorkDrainPerSecond * dt);
                    if (stateTimer >= Config.PickDuration) FinishCollecting();
                    break;
                case RobotState.DeliveringPackage:
                    TickDelivering(dt);
                    break;
                case RobotState.ReturningToCharger:
                    TickReturningToCharger(dt);
                    break;
                case RobotState.Charging:
                    TickCharging(dt);
                    break;
            }
        }

        private void TickIdle()
        {
            if (ChargeRequested || Battery <= Config.LowBatteryThreshold)
            {
                BeginReturnToCharger();
                return;
            }
            if (Cell != HomeCell)
            {
                SetTask(RobotState.Parking);
                PlanPathTo(HomeCell);
                StatusDetail = "Returning to bay";
            }
            else
            {
                StatusDetail = "Awaiting orders";
            }
        }

        private void FinishCollecting()
        {
            if (!sim.Inventory.CollectReserved(CurrentOrder.PackageLocation))
                throw new InvalidOperationException(Name + " could not collect reserved stock for " + CurrentOrder.Code);
            IsCarryingPackage = true;
            sim.NotifyPackagePicked(this, CurrentOrder);
            SetTask(RobotState.DeliveringPackage);
            PlanPathTo(CurrentOrder.Destination);
            StatusDetail = "Delivering to Dock " + (CurrentOrder.DestinationDockIndex + 1);
        }

        private void TickDelivering(float dt)
        {
            if (!IsMoving && Cell == CurrentOrder.Destination && State != RobotState.Waiting)
            {
                // At the dock: hand over the package.
                DrainBattery(Config.WorkDrainPerSecond * dt);
                StatusDetail = "Unloading at Dock " + (CurrentOrder.DestinationDockIndex + 1);
                if (stateTimer >= Config.DropDuration)
                {
                    var delivered = CurrentOrder;
                    IsCarryingPackage = false;
                    CurrentOrder = null;
                    OrdersDelivered++;
                    sim.CompleteOrder(this, delivered);
                    if (ChargeRequested || Battery <= Config.LowBatteryThreshold) BeginReturnToCharger();
                    else { SetTask(RobotState.Idle); StatusDetail = "Delivered " + delivered.Code; }
                }
                return;
            }
            if (Drive(dt)) stateTimer = 0f; // arrived this tick; unloading timer starts now
        }

        private void BeginReturnToCharger()
        {
            SetTask(RobotState.ReturningToCharger);
            AssignedCharger = sim.ClaimNearestFreeCharger(this);
            if (AssignedCharger != null)
            {
                PlanPathTo(AssignedCharger.Cell);
                StatusDetail = "Heading to Charger " + (AssignedCharger.Index + 1);
            }
            else
            {
                // Every pad is busy: wait in the parking bay and keep asking.
                PlanPathTo(HomeCell);
                StatusDetail = "Queued for charger";
                retryTimer = 0f;
            }
        }

        private void TickReturningToCharger(float dt)
        {
            if (AssignedCharger == null)
            {
                retryTimer += dt;
                if (retryTimer >= 1f && !IsMoving)
                {
                    retryTimer = 0f;
                    AssignedCharger = sim.ClaimNearestFreeCharger(this);
                    if (AssignedCharger != null)
                    {
                        PlanPathTo(AssignedCharger.Cell);
                        StatusDetail = "Heading to Charger " + (AssignedCharger.Index + 1);
                    }
                }
                Drive(dt); // keep moving toward the bay while waiting for a free pad
                return;
            }
            if (Drive(dt) && Cell == AssignedCharger.Cell)
            {
                SetTask(RobotState.Charging);
                ChargeVisits++;
                StatusDetail = "Charging";
            }
        }

        private void TickCharging(float dt)
        {
            ChargingTime += dt;
            float before = Battery;
            Battery = Math.Min(100f, Battery + Config.ChargeRatePerSecond * dt);
            AssignedCharger.EnergyDelivered += Battery - before;
            StatusDetail = "Charging " + (int)Battery + "%";
            if (Battery >= Config.ResumeThreshold)
            {
                AssignedCharger.Release(Id);
                AssignedCharger = null;
                ChargeRequested = false;
                SetTask(RobotState.Idle);
                StatusDetail = "Charged";
                sim.NotifyChargeComplete(this);
            }
        }

        private void CheckUnreachablePickup(float dt)
        {
            if (path.Count > 0) { unreachableTimer = 0f; return; }
            unreachableTimer += dt;
            if (unreachableTimer >= Config.AbandonUnreachableAfter && !IsMoving)
            {
                // Give the order back so another robot (or a later attempt) can take it.
                sim.ReleaseOrderFromRobot(CurrentOrder);
                CurrentOrder = null;
                SetTask(RobotState.Idle);
                StatusDetail = "Pickup unreachable - order returned";
            }
        }

        // =====================================================================
        //  Driving, waiting and deadlock handling
        // =====================================================================

        /// <summary>
        /// Advances the robot along its path. Returns true once it stands still on the final cell.
        /// Handles: reserving the next cell, waiting, re-routing around robots, side-stepping out of
        /// head-on deadlocks, and re-planning when the player blocks a lane.
        /// </summary>
        private bool Drive(float dt)
        {
            if (IsMoving)
            {
                float speed = Battery > 0f ? Speed : Speed * 0.5f; // emergency reserve power
                float drain = Config.MoveDrainPerSecond * (IsCarryingPackage ? Config.CarryDrainMultiplier : 1f) * dt;
                DrainBattery(drain);
                MoveProgress += speed * dt;
                if (MoveProgress >= 1f)
                {
                    sim.Reservations.Release(Cell, Id);
                    Cell = NextCell;
                    MoveProgress = 0f;
                    pathIndex++;
                    CellsTravelled++;
                }
                return false;
            }

            DrainBattery(Config.IdleDrainPerSecond * dt);

            // Standing still on a cell.
            if (Destination == null) return true;
            if (path.Count == 0)
            {
                // No route yet (destination currently unreachable). Retry once a second.
                retryTimer += dt;
                if (retryTimer >= 1f) { retryTimer = 0f; PlanPathTo(Destination.Value); }
                if (path.Count == 0) { EnterWaiting(); StatusDetail = "No route - retrying"; return false; }
            }

            if (pathGridVersion != sim.Grid.Version && !RemainingPathIsWalkable())
                PlanPathTo(Destination.Value); // player changed lane blocks under us

            if (pathIndex >= path.Count - 1)
            {
                ExitWaiting();
                return Cell == Destination.Value;
            }

            GridPosition next = path[pathIndex + 1];
            if (!sim.Grid.IsWalkable(next))
            {
                PlanPathTo(Destination.Value);
                return false;
            }

            if (sim.Reservations.TryReserve(next, Id))
            {
                NextCell = next;
                MoveProgress = 0f;
                waitTimer = 0f;
                ResetDeadlockTimers();
                rerouteTried = false;
                ExitWaiting();
                return false;
            }

            // Next cell is held by another robot.
            waitTimer += dt;
            EnterWaiting();
            int blocker = sim.Reservations.HolderOf(next);
            StatusDetail = "Waiting for AMR-" + blocker.ToString("00");

            // Head-on: the blocker is trying to enter the cell we stand on. Only the robot with the
            // larger ID reacts, so the pair never both turn around at the same moment.
            var blockerAgent = sim.GetRobot(blocker);
            bool headOn = blockerAgent != null && blockerAgent.WantsToEnter(Cell);
            bool shouldYield = !headOn || Id > blocker;

            if (shouldYield && waitTimer >= Config.RerouteAfterWaiting && !rerouteTried)
            {
                rerouteTried = true;
                // 1) Strict detour: treat every cell held by another robot as a wall for this search.
                var held = sim.Reservations.CellsHeldByOthers(Id);
                var result = sim.Pathfinder.FindPath(Cell, Destination.Value, null, held);
                // 2) Otherwise a soft detour: other robots are passable but expensive.
                if (!result.Found) result = sim.Pathfinder.FindPath(Cell, Destination.Value, held);
                if (result.Found && result.Cells.Count >= 2 && result.Cells[1] != next)
                {
                    SetPath(result);
                    Reroutes++;
                    sim.Analytics.RecordReroute();
                    StatusDetail = "Re-routing around AMR-" + blocker.ToString("00");
                }
            }
            else if (waitTimer >= nextSidestepAt &&
                     (shouldYield || waitTimer >= Config.SidestepAfterWaiting * 2f))
            {
                // Still stuck (e.g. boxed in a narrow aisle): step into any free neighbor, then re-plan.
                // The second clause lets the other robot yield too if the first one could not.
                // If no neighbor is free, try again after another SidestepAfterWaiting seconds, so a
                // jam keeps getting chances to unwind instead of freezing permanently.
                nextSidestepAt = waitTimer + Config.SidestepAfterWaiting;
                rerouteTried = false; // also allow a fresh detour search on the next threshold
                TrySidestep(next);
            }
            return false;
        }

        private bool AllReserved(List<GridPosition> cells)
        {
            foreach (var c in cells) if (!sim.Reservations.IsReserved(c)) return false;
            return true;
        }

        private void ResetDeadlockTimers()
        {
            waitTimer = 0f;
            rerouteTried = false;
            nextSidestepAt = Config.SidestepAfterWaiting;
        }

        private void TrySidestep(GridPosition blockedCell)
        {
            var neighbors = new List<GridPosition>(4);
            sim.Grid.GetWalkableNeighbors(Cell, neighbors);
            if (neighbors.Count == 0 || AllReserved(neighbors))
            {
                // Emergency only: allow backing up against a one-way aisle to clear a jam.
                neighbors.Clear();
                foreach (var offset in GridPosition.CardinalOffsets)
                {
                    var n = Cell.Offset(offset);
                    if (sim.Grid.IsWalkable(n)) neighbors.Add(n);
                }
            }
            foreach (var n in neighbors)
            {
                if (n == blockedCell || sim.Reservations.IsReserved(n)) continue;
                if (!sim.Reservations.TryReserve(n, Id)) continue;
                // Step into the free cell, then plan a fresh route from there.
                path.Clear();
                path.Add(Cell);
                path.Add(n);
                pathIndex = 0;
                NextCell = n;
                MoveProgress = 0f;
                Sidesteps++;
                sim.Analytics.RecordSidestep();
                StatusDetail = "Yielding to traffic";
                ExitWaiting();
                needsReplanAfterSidestep = true;
                return;
            }
        }

        private bool needsReplanAfterSidestep;
        private bool rerouteTried;

        /// <summary>True if this robot's next planned step is into the given cell.</summary>
        public bool WantsToEnter(GridPosition cell)
        {
            if (IsMoving) return NextCell == cell;
            return pathIndex + 1 < path.Count && path[pathIndex + 1] == cell;
        }

        /// <summary>Called by the simulation after each tick to finish deferred work.</summary>
        internal void PostTick()
        {
            if (needsReplanAfterSidestep && !IsMoving && Destination != null)
            {
                needsReplanAfterSidestep = false;
                PlanPathTo(Destination.Value);
                ResetDeadlockTimers();
            }
        }

        private bool RemainingPathIsWalkable()
        {
            for (int i = pathIndex + 1; i < path.Count; i++)
                if (!sim.Grid.IsWalkable(path[i])) return false;
            pathGridVersion = sim.Grid.Version;
            return true;
        }

        private void PlanPathTo(GridPosition goal)
        {
            Destination = goal;
            retryTimer = 0f;
            var origin = IsMoving ? NextCell : Cell;
            var result = sim.Pathfinder.FindPath(origin, goal);
            if (result.Found)
            {
                SetPath(result);
                if (IsMoving)
                {
                    // We are mid-step into NextCell; the new path starts there, so prepend the current cell.
                    path.Insert(0, Cell);
                    pathIndex = 0;
                }
            }
            else
            {
                path.Clear();
                pathIndex = 0;
                sim.Analytics.RecordUnreachable();
            }
        }

        private void SetPath(PathResult result)
        {
            path.Clear();
            path.AddRange(result.Cells);
            pathIndex = 0;
            pathGridVersion = sim.Grid.Version;
        }

        private void DrainBattery(float amount)
        {
            if (amount <= 0f) return;
            EnergyUsed += Math.Min(amount, Battery);
            Battery = Math.Max(0f, Battery - amount);
        }

        /// <summary>Remaining path cells after the robot's current position (for visualization).</summary>
        public int RemainingPathLength => Math.Max(0, path.Count - 1 - pathIndex);

        /// <summary>Test hook: set the battery directly.</summary>
        public void SetBatteryForTesting(float value) => Battery = Clamp(value, 0f, 100f);

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
