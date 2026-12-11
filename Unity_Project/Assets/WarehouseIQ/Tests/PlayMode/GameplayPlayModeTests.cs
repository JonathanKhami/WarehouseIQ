using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WarehouseIQ.Core;
using WarehouseIQ.Runtime;

namespace WarehouseIQ.Tests.PlayMode
{
    /// <summary>
    /// Play Mode tests that load the real Warehouse scene and drive it through the same
    /// GameManager commands the dashboard buttons call.
    /// </summary>
    public class GameplayPlayModeTests
    {
        private GameManager game;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            GameManager.UseTemporaryProfile = true; // never touch the real save file
            SceneManager.LoadScene("Warehouse");
            yield return null;
            yield return null;
            game = GameManager.Instance;
            Assert.IsNotNull(game, "GameManager missing from scene");
            Assert.AreEqual(GamePhase.MainMenu, game.Phase);
        }

        private IEnumerator StartSeededShift(int speedIndex = 4)
        {
            game.SeedOverride = 21;
            game.SelectedDifficulty = Difficulty.Normal;
            game.SelectedStrategy = SchedulingStrategy.PriorityDistance;
            game.StartShift();
            game.SetSpeedIndex(speedIndex);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RobotsMoveAndDeliverPackagesInTheScene()
        {
            yield return StartSeededShift();
            Assert.AreEqual(GamePhase.Playing, game.Phase);
            float realStart = Time.realtimeSinceStartup;
            while (game.Simulation.Analytics.Completed < 2 && Time.realtimeSinceStartup - realStart < 40f) yield return null;
            Assert.GreaterOrEqual(game.Simulation.Analytics.Completed, 2, "No deliveries after 40 s of 8x play");

            var views = game.warehouseView.RobotViews;
            Assert.AreEqual(game.Simulation.Robots.Count, views.Count, "One RobotView per robot");
            foreach (var view in views)
            {
                var expected = WarehouseView.CellToWorld(view.Agent.Cell);
                Assert.Less(Vector3.Distance(view.transform.position, expected), 1.6f, view.Agent.Name + " view drifted from its cell");
            }
        }

        [UnityTest]
        public IEnumerator PauseStopsTimeAndResumeContinues()
        {
            yield return StartSeededShift(2);
            yield return new WaitForSeconds(0.5f);
            game.TogglePause();
            Assert.AreEqual(GamePhase.Paused, game.Phase);
            float pausedAt = game.Simulation.Time;
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(pausedAt, game.Simulation.Time, 1e-4f, "Time advanced while paused");
            game.TogglePause();
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(game.Simulation.Time, pausedAt);
        }

        [UnityTest]
        public IEnumerator RestartCreatesAFreshShift()
        {
            yield return StartSeededShift();
            yield return new WaitForSeconds(1f);
            var first = game.Simulation;
            Assert.Greater(first.Time, 1f);
            game.RestartShift();
            yield return null;
            Assert.AreNotSame(first, game.Simulation);
            Assert.Less(game.Simulation.Time, 1f);
            Assert.AreEqual(GamePhase.Playing, game.Phase);
        }

        [UnityTest]
        public IEnumerator PlayerControlsAffectTheSimulation()
        {
            yield return StartSeededShift(1);
            game.SelectRobot(2);
            Assert.IsNotNull(game.SelectedRobot);
            Assert.AreEqual(2, game.SelectedRobot.Id);

            game.ChangeStrategy(SchedulingStrategy.FirstInFirstOut);
            Assert.AreEqual(SchedulingStrategy.FirstInFirstOut, game.Simulation.Scheduler.Strategy);

            game.SendSelectedRobotToCharge();
            Assert.IsTrue(game.SelectedRobot.ChargeRequested || game.SelectedRobot.State == RobotState.Charging);

            game.ToggleLaneBlock(new GridPosition(10, 2));
            Assert.IsTrue(game.Simulation.Grid.GetNode(new GridPosition(10, 2)).IsTemporarilyBlocked);
            game.ToggleLaneBlock(new GridPosition(10, 2));
            Assert.IsFalse(game.Simulation.Grid.GetNode(new GridPosition(10, 2)).IsTemporarilyBlocked);

            var order = game.Simulation.Orders.CreateOrder(game.Simulation.Time, OrderPriority.Normal);
            game.ExpediteOrder(order.Id);
            Assert.AreEqual(OrderPriority.High, order.Priority);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShiftEndShowsResultsAndSavesProfile()
        {
            yield return StartSeededShift();
            int playedBefore = game.Profile.ShiftsPlayed;
            game.FastForwardToEnd();
            yield return null;
            Assert.AreEqual(GamePhase.Results, game.Phase);
            Assert.IsNotNull(game.LastResult);
            Assert.AreEqual(playedBefore + 1, game.Profile.ShiftsPlayed);
            Assert.AreEqual(game.LastResult.OrdersReceived - game.LastResult.OrdersCompleted, game.LastResult.OrdersMissed);

            game.ReturnToMenu();
            yield return null;
            Assert.AreEqual(GamePhase.MainMenu, game.Phase);
        }
    }
}
