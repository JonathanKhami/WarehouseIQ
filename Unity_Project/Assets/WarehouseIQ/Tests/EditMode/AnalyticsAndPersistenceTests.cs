using NUnit.Framework;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    [TestFixture]
    public class AnalyticsAndPersistenceTests
    {
        [Test]
        public void MetricsAreZeroWhenNothingHasHappened()
        {
            var sim = TestWorlds.MiniSim();
            var m = sim.Analytics.Snapshot();
            Assert.AreEqual(0f, m.CompletionRate);
            Assert.AreEqual(0f, m.OnTimeRate);
            Assert.AreEqual(0f, m.ThroughputPerMinute);
            Assert.AreEqual(0f, m.Utilization);
            Assert.AreEqual(0f, m.AverageFulfillmentTime);
        }

        [Test]
        public void SafeRatioHandlesZeroDenominator()
        {
            Assert.AreEqual(0f, AnalyticsTracker.SafeRatio(5f, 0f));
            Assert.AreEqual(0.25f, AnalyticsTracker.SafeRatio(1f, 4f), 1e-6f);
        }

        [Test]
        public void MetricsMatchTheirFormulasAfterADelivery()
        {
            var sim = TestWorlds.MiniSim(robots: 2);
            var order = sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Orders.CreateOrder(0f, OrderPriority.Normal);
            sim.Scheduler.AssignPendingOrders(sim);
            Assert.IsTrue(TestWorlds.RunUntil(sim, () => sim.Analytics.Completed >= 1, 120f));

            var a = sim.Analytics;
            Assert.AreEqual(a.Completed / 4f * 100f, a.CompletionRate, 1e-3f);
            Assert.AreEqual(a.Completed / (sim.Time / 60f), a.ThroughputPerMinute, 1e-3f);
            float busy = sim.Robots[0].BusyTime + sim.Robots[1].BusyTime;
            Assert.AreEqual(busy / (2f * sim.Time) * 100f, a.Utilization, 1e-3f);
            Assert.Greater(a.Utilization, 0f);
            Assert.LessOrEqual(a.Utilization, 100f);
            Assert.AreEqual((sim.Robots[0].Battery + sim.Robots[1].Battery) / 2f, a.AverageBattery, 1e-3f);
        }

        [Test]
        public void DeliveryPointsFollowScoringRules()
        {
            var o = new WarehouseOrder(1, null, new GridPosition(0, 0), 0, OrderPriority.Normal, 0f, 100f);
            o.Status = OrderStatus.Completed;
            o.CompletedAt = 50f; // half the window left -> bonus 25 * 0.5 = 12.5 -> 12 (banker's rounding)
            Assert.AreEqual(100 + (int)System.Math.Round(12.5), ScoreCalculator.PointsForDelivery(o));
            o.CompletedAt = 120f; // late -> half of base
            Assert.AreEqual(50, ScoreCalculator.PointsForDelivery(o));

            var high = new WarehouseOrder(2, null, new GridPosition(0, 0), 0, OrderPriority.High, 0f, 60f);
            high.Status = OrderStatus.Completed;
            high.CompletedAt = 0f; // instant -> full bonus
            Assert.AreEqual(175, ScoreCalculator.PointsForDelivery(high));
        }

        [Test]
        public void OverdueOrdersReduceTheLiveScore()
        {
            var sim = TestWorlds.MiniSim(robots: 1);
            sim.Orders.CreateOrder(0f, OrderPriority.High);
            Assert.AreEqual(0, sim.Scoring.CurrentScore(0f));
            Assert.AreEqual(-ScoreCalculator.OverduePenalty, sim.Scoring.CurrentScore(1000f));
        }

        [Test]
        public void WinRequiresBothCompletionAndOnTimeTargets()
        {
            var c = ShiftConfig.ForDifficulty(Difficulty.Normal);
            Assert.IsTrue(ShiftResult.EvaluateWin(c.TargetCompletionRate, c.TargetOnTimeRate, c));
            Assert.IsFalse(ShiftResult.EvaluateWin(c.TargetCompletionRate - 1f, 100f, c));
            Assert.IsFalse(ShiftResult.EvaluateWin(100f, c.TargetOnTimeRate - 1f, c));
        }

        [Test]
        public void ProfileTracksBestResults()
        {
            var profile = PlayerProfile.CreateDefault();
            Assert.IsTrue(profile.RecordShift(new ShiftResult { FinalScore = 500, CompletionRate = 70f, AverageDeliveryTime = 40f, OrdersCompleted = 10, Won = true }));
            Assert.IsFalse(profile.RecordShift(new ShiftResult { FinalScore = 300, CompletionRate = 80f, AverageDeliveryTime = 35f, OrdersCompleted = 12 }));
            Assert.AreEqual(500, profile.HighScore);
            Assert.AreEqual(80f, profile.BestCompletionRate);
            Assert.AreEqual(35f, profile.BestAverageDeliveryTime);
            Assert.AreEqual(2, profile.ShiftsPlayed);
            Assert.AreEqual(1, profile.ShiftsWon);
            Assert.AreEqual(300, profile.History[0].FinalScore, "Newest result first");
        }

        [Test]
        public void ProfileHistoryIsCapped()
        {
            var profile = PlayerProfile.CreateDefault();
            for (int i = 0; i < PlayerProfile.MaxHistory + 5; i++) profile.RecordShift(new ShiftResult { FinalScore = i });
            Assert.AreEqual(PlayerProfile.MaxHistory, profile.History.Count);
        }

        [Test]
        public void SanitizeRepairsInvalidValuesAndRejectsUnknownVersions()
        {
            var p = new PlayerProfile { SelectedDifficulty = 42, SelectedStrategy = -3, HighScore = -10, BestCompletionRate = 400f, ShiftsWon = 9, ShiftsPlayed = 2, History = null };
            Assert.IsTrue(p.Sanitize());
            Assert.AreEqual((int)Difficulty.Normal, p.SelectedDifficulty);
            Assert.AreEqual((int)SchedulingStrategy.PriorityDistance, p.SelectedStrategy);
            Assert.AreEqual(0, p.HighScore);
            Assert.AreEqual(0f, p.BestCompletionRate);
            Assert.AreEqual(2, p.ShiftsWon);
            Assert.IsNotNull(p.History);
            Assert.IsFalse(new PlayerProfile { SaveVersion = 99 }.Sanitize());
        }

        [Test]
        public void CsvReportContainsSummaryOrdersAndRobots()
        {
            var config = ShiftConfig.ForDifficulty(Difficulty.Easy, 3);
            config.ShiftDuration = 120f;
            var sim = new ShiftSimulation(config, SchedulingStrategy.PriorityDistance);
            var result = sim.RunToEnd();
            string csv = CsvReportBuilder.BuildShiftReport(sim, result);
            StringAssertContains("summary,orders_received," + result.OrdersReceived, csv);
            StringAssertContains("order_id,priority", csv);
            StringAssertContains("robot_id,orders_delivered", csv);
            int orderLines = 0;
            foreach (var line in csv.Split('\n')) if (line.StartsWith("ORD-")) orderLines++;
            Assert.AreEqual(result.OrdersReceived, orderLines);
            Assert.AreEqual("\"a,b\"", CsvReportBuilder.Escape("a,b"));
        }

        private static void StringAssertContains(string expected, string actual) =>
            Assert.IsTrue(actual.Contains(expected), "Expected text not found: " + expected);
    }
}
