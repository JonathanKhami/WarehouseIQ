using System;
using System.Collections.Generic;
using NUnit.Framework;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    [TestFixture]
    public class SimulationTests
    {
        [Test]
        public void StateMachineAllowsDocumentedTransitionsOnly()
        {
            Assert.IsTrue(RobotStateMachine.IsValidTransition(RobotState.Idle, RobotState.TravelingToInventory));
            Assert.IsTrue(RobotStateMachine.IsValidTransition(RobotState.TravelingToInventory, RobotState.CollectingPackage));
            Assert.IsTrue(RobotStateMachine.IsValidTransition(RobotState.CollectingPackage, RobotState.DeliveringPackage));
            Assert.IsTrue(RobotStateMachine.IsValidTransition(RobotState.ReturningToCharger, RobotState.Charging));
            Assert.IsTrue(RobotStateMachine.IsValidTransition(RobotState.Waiting, RobotState.DeliveringPackage));
            Assert.IsFalse(RobotStateMachine.IsValidTransition(RobotState.Idle, RobotState.Charging), "Must drive to a charger first");
            Assert.IsFalse(RobotStateMachine.IsValidTransition(RobotState.CollectingPackage, RobotState.Idle), "Picking cannot be abandoned");
            Assert.IsFalse(RobotStateMachine.IsValidTransition(RobotState.Charging, RobotState.DeliveringPackage));
        }

        [Test]
        public void ReservationTablePreventsTwoRobotsInOneCell()
        {
            var table = new ReservationTable();
            var cell = new GridPosition(3, 3);
            Assert.IsTrue(table.TryReserve(cell, 1));
            Assert.IsTrue(table.TryReserve(cell, 1), "Re-reserving your own cell is fine");
            Assert.IsFalse(table.TryReserve(cell, 2));
            table.Release(cell, 2); // not the holder: ignored
            Assert.AreEqual(1, table.HolderOf(cell));
            table.Release(cell, 1);
            Assert.IsTrue(table.TryReserve(cell, 2));
            Assert.AreEqual(1, table.RefusedRequests);
        }

        [Test]
        public void RobotCompletesAFullDeliveryCycle()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            var robot = sim.Robots[0];
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            int stockBefore = order.PackageLocation.Stock;
            var seen = new HashSet<RobotState>();
            robot.StateChanged += (r, from, to) => seen.Add(to);
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.IsTrue(TestWorlds.RunUntil(sim, () => order.IsCompleted, 120f), "Order was never delivered");
            Assert.AreEqual(stockBefore - 1, order.PackageLocation.Stock);
            Assert.IsTrue(seen.Contains(RobotState.CollectingPackage));
            Assert.IsTrue(seen.Contains(RobotState.DeliveringPackage));
            Assert.AreEqual(1, robot.OrdersDelivered);
            Assert.IsFalse(robot.IsCarryingPackage);
            Assert.Greater(order.PickedAt, order.AssignedAt);
            Assert.Greater(order.CompletedAt, order.PickedAt);
            Assert.AreEqual(1, sim.Analytics.Completed);
        }

        [Test]
        public void MultipleRobotsWorkWithoutSharingCells()
        {
            var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Hard, 11), SchedulingStrategy.PriorityDistance);
            for (int step = 0; step < 1500; step++)
            {
                sim.Step(ShiftSimulation.FixedStep);
                var cells = new HashSet<GridPosition>();
                foreach (var r in sim.Robots)
                {
                    Assert.IsTrue(cells.Add(r.Cell), "Two robots share " + r.Cell + " at t=" + sim.Time);
                    if (r.IsMoving) Assert.IsTrue(cells.Add(r.NextCell), "Two robots entering " + r.NextCell);
                }
            }
            Assert.Greater(sim.Analytics.Completed, 5, "Fleet should be delivering orders");
        }

        [Test]
        public void RobotsReplanAroundAPlayerLaneBlock()
        {
            var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 2), SchedulingStrategy.PriorityDistance);
            // Close the wide cross aisle in the middle of the floor.
            Assert.IsTrue(sim.ToggleLaneBlock(new GridPosition(10, 2)));
            Assert.AreEqual(1, sim.LaneBlockCount);
            Assert.IsFalse(sim.ToggleLaneBlock(new GridPosition(5, 6)), "Narrow one-way aisles cannot be blocked");
            Assert.IsFalse(sim.ToggleLaneBlock(new GridPosition(4, 14)), "Docks cannot be blocked");
            TestWorlds.RunUntil(sim, () => false, 90f);
            foreach (var r in sim.Robots) Assert.AreNotEqual(new GridPosition(10, 2), r.Cell);
            Assert.Greater(sim.Analytics.Completed, 3);
            Assert.IsTrue(sim.ToggleLaneBlock(new GridPosition(10, 2)), "Toggling again removes the block");
            Assert.AreEqual(0, sim.LaneBlockCount);
        }

        [Test]
        public void SameSeedAndStrategyGiveIdenticalResults()
        {
            var a = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 9), SchedulingStrategy.PriorityDistance).RunToEnd();
            var b = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Normal, 9), SchedulingStrategy.PriorityDistance).RunToEnd();
            Assert.AreEqual(a.OrdersReceived, b.OrdersReceived);
            Assert.AreEqual(a.OrdersCompleted, b.OrdersCompleted);
            Assert.AreEqual(a.TotalCellsTravelled, b.TotalCellsTravelled);
            Assert.AreEqual(a.FinalScore, b.FinalScore);
        }

        [Test]
        public void ShiftEndsAndRaisesEventWithResult()
        {
            var config = ShiftConfig.ForDifficulty(Difficulty.Easy, 4);
            config.ShiftDuration = 60f;
            var sim = new ShiftSimulation(config, SchedulingStrategy.PriorityDistance);
            ShiftResult raised = null;
            sim.ShiftEnded += r => raised = r;
            sim.Advance(61f);
            Assert.IsTrue(sim.IsFinished);
            Assert.IsNotNull(raised);
            Assert.AreEqual(sim.Orders.AllOrders.Count, raised.OrdersReceived);
            Assert.AreEqual(raised.OrdersReceived - raised.OrdersCompleted, raised.OrdersMissed);
            sim.Advance(10f);
            Assert.AreEqual(60f, sim.Time, 0.11f, "Time does not advance after the shift ends");
        }

        [Test]
        public void DifficultyIncreasesWorkload()
        {
            var easy = ShiftConfig.ForDifficulty(Difficulty.Easy);
            var normal = ShiftConfig.ForDifficulty(Difficulty.Normal);
            var hard = ShiftConfig.ForDifficulty(Difficulty.Hard);
            Assert.Less(easy.ExpectedOrderCount, normal.ExpectedOrderCount);
            Assert.Less(normal.ExpectedOrderCount, hard.ExpectedOrderCount);
            Assert.Greater(easy.NormalDeadline, hard.NormalDeadline);
            Assert.GreaterOrEqual(normal.RobotCount, hard.RobotCount);
        }

        [Test]
        public void ShiftConfigRejectsLayoutsWithTooFewParkingBays()
        {
            var config = TestWorlds.QuietConfig(robots: 5);
            Assert.Throws<InvalidOperationException>(() => new ShiftSimulation(config, SchedulingStrategy.FirstInFirstOut, TestWorlds.MiniWarehouse));
        }
    }
}
