using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    public enum SchedulingStrategy
    {
        /// <summary>Oldest order first, given to the first available robot (lowest ID).</summary>
        FirstInFirstOut = 0,
        /// <summary>Scores every robot/order pair by priority, urgency, distance and battery margin.</summary>
        PriorityDistance = 1
    }

    /// <summary>Common interface so the simulation can swap strategies at runtime (Strategy pattern).</summary>
    public interface ITaskScheduler
    {
        SchedulingStrategy Strategy { get; }
        string DisplayName { get; }
        /// <summary>Assigns as many pending orders to available robots as the strategy allows. Returns assignments made.</summary>
        int AssignPendingOrders(ShiftSimulation sim);
    }

    /// <summary>
    /// Shared math used by both strategies: battery feasibility and travel estimates.
    ///
    /// Required battery for a robot r to complete order o and still reach a charger:
    ///   R = drainPerCell * ( d(r, pickup) + carry * d(pickup, dock) + d(dock, nearest charger) )
    ///       + workDrain * (pickTime + dropTime) + safetyReserve
    /// where d(a, b) is the true walkable step distance (BFS distance field) and
    /// drainPerCell = moveDrainPerSecond / robotSpeed.
    /// A robot is eligible only if Battery > lowThreshold AND Battery >= R.
    /// </summary>
    public static class SchedulingMath
    {
        public static int DistanceToPickup(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            var from = robot.IsMoving ? robot.NextCell : robot.Cell;
            return sim.Distances.Distance(from, order.PackageLocation.AccessCell);
        }

        public static float RequiredBattery(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            var c = sim.Config;
            int toPickup = DistanceToPickup(sim, robot, order);
            int toDock = sim.Distances.Distance(order.PackageLocation.AccessCell, order.Destination);
            int toCharger = sim.DistanceToNearestCharger(order.Destination);
            if (toPickup == DistanceField.Unreachable || toDock == DistanceField.Unreachable || toCharger == DistanceField.Unreachable)
                return float.MaxValue;
            float travel = c.DrainPerCell * (toPickup + c.CarryDrainMultiplier * toDock + toCharger);
            float handling = c.WorkDrainPerSecond * (c.PickDuration + c.DropDuration);
            return travel + handling + c.SafetyReserve;
        }

        /// <summary>Estimated seconds until delivery if this robot takes the order now.</summary>
        public static float EstimatedDeliverySeconds(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            var c = sim.Config;
            int toPickup = DistanceToPickup(sim, robot, order);
            int toDock = sim.Distances.Distance(order.PackageLocation.AccessCell, order.Destination);
            if (toPickup == DistanceField.Unreachable || toDock == DistanceField.Unreachable) return float.MaxValue;
            return (toPickup + toDock) / c.RobotSpeed + c.PickDuration + c.DropDuration;
        }

        public static bool IsEligible(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            if (!RobotStateMachine.CanAcceptTask(robot.LogicalState) || robot.CurrentOrder != null || robot.ChargeRequested)
                return false;
            if (robot.Battery <= sim.Config.LowBatteryThreshold) return false;
            return robot.Battery >= RequiredBattery(sim, robot, order);
        }

        public static List<RobotAgent> AvailableRobots(ShiftSimulation sim)
        {
            var list = new List<RobotAgent>();
            foreach (var r in sim.Robots)
                if (RobotStateMachine.CanAcceptTask(r.LogicalState) && r.CurrentOrder == null && !r.ChargeRequested)
                    list.Add(r);
            return list;
        }
    }

    /// <summary>
    /// Baseline strategy. Orders are served strictly in arrival order, and each one goes to the
    /// available robot with the lowest ID that has enough battery. It ignores priority and distance,
    /// which is exactly what makes it a useful baseline to compare against.
    /// </summary>
    public sealed class FifoScheduler : ITaskScheduler
    {
        public SchedulingStrategy Strategy => SchedulingStrategy.FirstInFirstOut;
        public string DisplayName => "FIFO";

        public int AssignPendingOrders(ShiftSimulation sim)
        {
            var robots = SchedulingMath.AvailableRobots(sim);
            if (robots.Count == 0) return 0;
            robots.Sort((a, b) => a.Id.CompareTo(b.Id));
            int assigned = 0;
            // Copy because assignment removes orders from the pending list.
            var queue = new List<WarehouseOrder>(sim.Orders.PendingOrders);
            foreach (var order in queue)
            {
                if (robots.Count == 0) break;
                RobotAgent chosen = null;
                foreach (var r in robots)
                {
                    if (SchedulingMath.IsEligible(sim, r, order)) { chosen = r; break; }
                }
                // Strict FIFO: if the oldest order cannot be served, later orders do not jump ahead.
                if (chosen == null) break;
                if (sim.AssignOrderToRobot(order, chosen))
                {
                    robots.Remove(chosen);
                    assigned++;
                }
            }
            return assigned;
        }
    }

    /// <summary>
    /// Priority- and distance-based strategy. For every eligible (robot, order) pair it computes
    ///
    ///   score = 100 * H + 40 * U - 2 * d + 0.2 * (B - R)
    ///
    ///   H = 1 if the order is high priority (or expedited by the player), else 0
    ///   U = urgency in [0, 1.5] = clamp(1 - slack / window, 0, 1.5)
    ///       slack  = deadline - (now + estimated delivery time)
    ///       window = deadline - creation time
    ///   d = walkable distance in cells from the robot to the package
    ///   B = robot battery %, R = battery % required for the task (see SchedulingMath)
    ///
    /// It then greedily takes the highest-scoring pair, assigns it, removes that robot and order,
    /// and repeats. Greedy matching is not globally optimal (that would need the Hungarian algorithm),
    /// but it is fast and easy to reason about for a small fleet.
    /// </summary>
    public sealed class PriorityDistanceScheduler : ITaskScheduler
    {
        public const float PriorityWeight = 100f;
        public const float UrgencyWeight = 40f;
        public const float DistanceWeight = 2f;
        public const float BatteryWeight = 0.2f;

        public SchedulingStrategy Strategy => SchedulingStrategy.PriorityDistance;
        public string DisplayName => "Priority + Distance";

        public static float Urgency(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            float window = Math.Max(1f, order.DeadlineWindow);
            float eta = SchedulingMath.EstimatedDeliverySeconds(sim, robot, order);
            float slack = order.Deadline - (sim.Time + eta);
            float u = 1f - slack / window;
            return u < 0f ? 0f : (u > 1.5f ? 1.5f : u);
        }

        public static float Score(ShiftSimulation sim, RobotAgent robot, WarehouseOrder order)
        {
            float h = order.Priority == OrderPriority.High ? 1f : 0f;
            float u = Urgency(sim, robot, order);
            int d = SchedulingMath.DistanceToPickup(sim, robot, order);
            float margin = robot.Battery - SchedulingMath.RequiredBattery(sim, robot, order);
            return PriorityWeight * h + UrgencyWeight * u - DistanceWeight * d + BatteryWeight * margin;
        }

        public int AssignPendingOrders(ShiftSimulation sim)
        {
            var robots = SchedulingMath.AvailableRobots(sim);
            var orders = new List<WarehouseOrder>(sim.Orders.PendingOrders);
            int assigned = 0;
            while (robots.Count > 0 && orders.Count > 0)
            {
                float best = float.MinValue;
                RobotAgent bestRobot = null;
                WarehouseOrder bestOrder = null;
                foreach (var order in orders)
                {
                    foreach (var robot in robots)
                    {
                        if (!SchedulingMath.IsEligible(sim, robot, order)) continue;
                        float s = Score(sim, robot, order);
                        if (s > best) { best = s; bestRobot = robot; bestOrder = order; }
                    }
                }
                if (bestRobot == null) break; // nobody can safely take any remaining order
                if (sim.AssignOrderToRobot(bestOrder, bestRobot)) assigned++;
                robots.Remove(bestRobot);
                orders.Remove(bestOrder);
            }
            return assigned;
        }
    }

    public static class SchedulerFactory
    {
        public static ITaskScheduler Create(SchedulingStrategy strategy)
        {
            switch (strategy)
            {
                case SchedulingStrategy.FirstInFirstOut: return new FifoScheduler();
                default: return new PriorityDistanceScheduler();
            }
        }
    }
}
