using NUnit.Framework;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    [TestFixture]
    public class SchedulingAndBatteryTests
    {
        [Test]
        public void PendingOrderIsAssignedToAnAvailableRobot()
        {
            var sim = TestWorlds.MiniSim(robots: 2);
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            int assigned = sim.Scheduler.AssignPendingOrders(sim);
            Assert.AreEqual(1, assigned);
            Assert.AreEqual(OrderStatus.Assigned, order.Status);
            var robot = sim.GetRobot(order.AssignedRobotId);
            Assert.AreSame(order, robot.CurrentOrder);
            Assert.AreEqual(RobotState.TravelingToInventory, robot.State);
        }

        [Test]
        public void FifoServesOldestOrderWithLowestIdRobot()
        {
            var sim = TestWorlds.MiniSim(robots: 3, strategy: SchedulingStrategy.FirstInFirstOut);
            var oldest = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            var urgent = sim.Orders.CreateOrder(1f, OrderPriority.High);
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.AreEqual(1, oldest.AssignedRobotId, "FIFO gives the oldest order to robot 1");
            Assert.AreEqual(2, urgent.AssignedRobotId);
        }

        [Test]
        public void PriorityStrategyServesHighPriorityFirstWhenOnlyOneRobotIsFree()
        {
            var sim = TestWorlds.MiniSim(robots: 1, strategy: SchedulingStrategy.PriorityDistance);
            var normal = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            var high = sim.Orders.CreateOrder(1f, OrderPriority.High);
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.AreEqual(OrderStatus.Assigned, high.Status);
            Assert.AreEqual(OrderStatus.Pending, normal.Status);
        }

        [Test]
        public void PriorityStrategyPrefersTheCloserRobot()
        {
            var sim = TestWorlds.MiniSim(robots: 2);
            var near = sim.Robots[0];   // parking bays are at x = 6..9; robot 1 is at x = 6
            var location = sim.Inventory.Locations[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal, location);
            int dNear = SchedulingMath.DistanceToPickup(sim, sim.Robots[0], order);
            int dFar = SchedulingMath.DistanceToPickup(sim, sim.Robots[1], order);
            Assert.Less(dNear, dFar, "Test setup: robot 1 must be closer to the first shelf");
            Assert.Greater(PriorityDistanceScheduler.Score(sim, sim.Robots[0], order),
                           PriorityDistanceScheduler.Score(sim, sim.Robots[1], order));
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.AreEqual(near.Id, order.AssignedRobotId);
        }

        [Test]
        public void ScoreFormulaMatchesDocumentation()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.High, sim.Inventory.Locations[0]);
            float u = PriorityDistanceScheduler.Urgency(sim, robot, order);
            int d = SchedulingMath.DistanceToPickup(sim, robot, order);
            float r = SchedulingMath.RequiredBattery(sim, robot, order);
            float expected = 100f * 1f + 40f * u - 2f * d + 0.2f * (robot.Battery - r);
            Assert.AreEqual(expected, PriorityDistanceScheduler.Score(sim, robot, order), 1e-3f);
            Assert.GreaterOrEqual(u, 0f);
            Assert.LessOrEqual(u, 1.5f);
        }

        [Test]
        public void RobotWithoutEnoughBatteryIsNotAssigned()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.High);
            float required = SchedulingMath.RequiredBattery(sim, robot, order);
            Assert.Greater(required, sim.Config.SafetyReserve);
            robot.SetBatteryForTesting(sim.Config.LowBatteryThreshold + 0.5f);
            if (robot.Battery >= required) robot.SetBatteryForTesting(required - 1f);
            Assert.IsFalse(SchedulingMath.IsEligible(sim, robot, order));
            Assert.AreEqual(0, sim.Scheduler.AssignPendingOrders(sim));
            Assert.AreEqual(OrderStatus.Pending, order.Status);
        }

        [Test]
        public void RequiredBatteryFormulaUsesDistancesAndReserve()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var c = sim.Config;
            var robot = sim.Robots[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal, sim.Inventory.Locations[1]);
            int toPickup = sim.Distances.Distance(robot.Cell, order.PackageLocation.AccessCell);
            int toDock = sim.Distances.Distance(order.PackageLocation.AccessCell, order.Destination);
            int toCharger = sim.DistanceToNearestCharger(order.Destination);
            float expected = c.DrainPerCell * (toPickup + c.CarryDrainMultiplier * toDock + toCharger)
                             + c.WorkDrainPerSecond * (c.PickDuration + c.DropDuration) + c.SafetyReserve;
            Assert.AreEqual(expected, SchedulingMath.RequiredBattery(sim, robot, order), 1e-3f);
        }

        [Test]
        public void BatteryDrainsWhileRobotWorks()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            float start = robot.Battery;
            sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Scheduler.AssignPendingOrders(sim);
            TestWorlds.RunUntil(sim, () => robot.CellsTravelled >= 4, 30f);
            Assert.Less(robot.Battery, start);
            Assert.Greater(robot.EnergyUsed, 0f);
            // At least 4 cells of driving at DrainPerCell each.
            Assert.GreaterOrEqual(start - robot.Battery, 4 * sim.Config.DrainPerCell - 1e-3f);
        }

        [Test]
        public void LowBatteryRobotReturnsToChargerAndCharges()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            robot.SetBatteryForTesting(sim.Config.LowBatteryThreshold - 1f);
            sim.Step(ShiftSimulation.FixedStep);
            Assert.AreEqual(RobotState.ReturningToCharger, robot.LogicalState);
            Assert.IsNotNull(robot.AssignedCharger);
            Assert.IsTrue(TestWorlds.RunUntil(sim, () => robot.State == RobotState.Charging, 30f), "Robot never reached the charger");
            float atStart = robot.Battery;
            sim.Step(1f);
            Assert.AreEqual(atStart + sim.Config.ChargeRatePerSecond * 1f, robot.Battery, 0.05f);
        }

        [Test]
        public void ChargingStopsAtResumeThresholdAndRobotReturnsToWork()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            robot.SetBatteryForTesting(10f);
            Assert.IsTrue(TestWorlds.RunUntil(sim, () => robot.State == RobotState.Charging, 30f));
            Assert.IsTrue(TestWorlds.RunUntil(sim, () => robot.State != RobotState.Charging, 60f));
            Assert.GreaterOrEqual(robot.Battery, sim.Config.ResumeThreshold - 0.01f);
            Assert.IsNull(robot.AssignedCharger);
            Assert.IsTrue(sim.Chargers[0].IsFree && sim.Chargers[1].IsFree, "Charger must be released");
            Assert.AreEqual(1, robot.ChargeVisits);
        }

        [Test]
        public void ManualChargeRequestReturnsUnpickedOrderToQueue()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.AreEqual(OrderStatus.Assigned, order.Status);
            Assert.IsTrue(sim.SendRobotToCharge(robot.Id));
            Assert.AreEqual(OrderStatus.Pending, order.Status);
            Assert.IsNull(robot.CurrentOrder);
            Assert.AreEqual(RobotState.ReturningToCharger, robot.LogicalState);
        }

        [Test]
        public void SwitchingStrategyAtRuntimeChangesScheduler()
        {
            var sim = TestWorlds.MiniSim(strategy: SchedulingStrategy.FirstInFirstOut);
            Assert.AreEqual(SchedulingStrategy.FirstInFirstOut, sim.Scheduler.Strategy);
            sim.SetStrategy(SchedulingStrategy.PriorityDistance);
            Assert.AreEqual(SchedulingStrategy.PriorityDistance, sim.Scheduler.Strategy);
        }
    }
}
