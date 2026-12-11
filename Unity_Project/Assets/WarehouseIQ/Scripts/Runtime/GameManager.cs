using System;
using System.Collections.Generic;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    public enum GamePhase
    {
        MainMenu,
        Playing,
        Paused,
        Results
    }

    /// <summary>
    /// Top-level controller. Owns the current ShiftSimulation, the game phase (menu, playing,
    /// paused, results), the simulation speed and the player's settings. Every player command
    /// from the dashboard goes through a public method here, so the UI never touches the
    /// simulation directly.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        /// <summary>Set by automated tests before loading the scene: use a temporary save file.</summary>
        public static bool UseTemporaryProfile { get; set; }

        [Header("Scene references (assigned by the scene builder)")]
        public WarehouseView warehouseView;
        public CameraRig cameraRig;
        public AudioManager audioManager;

        public static readonly float[] SpeedOptions = { 0.5f, 1f, 2f, 4f, 8f };

        public GamePhase Phase { get; private set; } = GamePhase.MainMenu;
        public ShiftSimulation Simulation { get; private set; }
        public ShiftResult LastResult { get; private set; }
        public bool LastResultWasHighScore { get; private set; }
        public string LastExportPath { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public SaveManager Saves { get; private set; }

        public Difficulty SelectedDifficulty { get; set; } = Difficulty.Normal;
        public SchedulingStrategy SelectedStrategy { get; set; } = SchedulingStrategy.PriorityDistance;
        public int SpeedIndex { get; private set; } = 1;
        public float Speed => SpeedOptions[SpeedIndex];
        public bool ShowPaths { get; set; } = true;
        public bool LaneBlockMode { get; set; }
        public bool HideInterface { get; set; }
        public int SelectedRobotId { get; private set; } = -1;
        public int CurrentSeed { get; private set; }

        /// <summary>Fixed seed override (used by automated screenshot capture and play-mode tests).</summary>
        public int? SeedOverride { get; set; }

        private readonly List<string> eventLog = new List<string>();
        public IReadOnlyList<string> EventLog => eventLog;

        public event Action<ShiftSimulation> ShiftStarted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Application.targetFrameRate = 60;
            // Automated runs (Play Mode tests, screenshot capture) use a throwaway profile so they never
            // change the player's real records.
            bool automated = UseTemporaryProfile || Array.IndexOf(Environment.GetCommandLineArgs(), "-autocapture") >= 0;
            if (automated)
            {
                string temp = System.IO.Path.Combine(Application.temporaryCachePath, "automated_profile.json");
                if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp);
                Saves = new SaveManager(temp);
            }
            else Saves = new SaveManager();
            Profile = Saves.Load();
            SelectedDifficulty = (Difficulty)Profile.SelectedDifficulty;
            SelectedStrategy = (SchedulingStrategy)Profile.SelectedStrategy;
        }

        private void Start()
        {
            // The main menu shows a live, non-scored demo shift running behind it.
            if (Phase == GamePhase.MainMenu && Simulation == null) StartPreview();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Phase == GamePhase.MainMenu && Simulation != null)
            {
                Simulation.Advance(Mathf.Min(Time.unscaledDeltaTime, 0.1f) * 2f);
                if (Simulation.IsFinished) StartPreview();
            }
            else if (Phase == GamePhase.Playing && Simulation != null)
            {
                // Clamp the frame delta so a hitch never jumps the simulation forward by seconds.
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f) * Speed;
                Simulation.Advance(dt);
            }
        }

        // =====================================================================
        //  Shift lifecycle
        // =====================================================================

        public void StartShift()
        {
            CleanupSimulation();
            CurrentSeed = SeedOverride ?? Environment.TickCount & 0x7fffffff;
            var config = ShiftConfig.ForDifficulty(SelectedDifficulty, CurrentSeed);
            Simulation = new ShiftSimulation(config, SelectedStrategy);
            HookEvents(Simulation);
            SelectedRobotId = -1;
            LaneBlockMode = false;
            LastExportPath = null;
            eventLog.Clear();
            Log("Shift started: " + SelectedDifficulty + " difficulty, " + Simulation.Scheduler.DisplayName + " scheduling.");

            Profile.SelectedDifficulty = (int)SelectedDifficulty;
            Profile.SelectedStrategy = (int)SelectedStrategy;
            Saves.Save(Profile);

            if (warehouseView != null) warehouseView.Build(Simulation);
            if (cameraRig != null) cameraRig.FrameWarehouse(Simulation.Grid.Width, Simulation.Grid.Height);
            Phase = GamePhase.Playing;
            ShiftStarted?.Invoke(Simulation);
            audioManager?.PlayUiClick();
        }

        public void RestartShift() => StartShift();

        public void TogglePause()
        {
            if (Phase == GamePhase.Playing) Phase = GamePhase.Paused;
            else if (Phase == GamePhase.Paused) Phase = GamePhase.Playing;
            audioManager?.PlayUiClick();
        }

        public void ReturnToMenu()
        {
            CleanupSimulation();
            Phase = GamePhase.MainMenu;
            StartPreview();
        }

        /// <summary>Attract mode: an unscored Easy shift that plays behind the main menu.</summary>
        private void StartPreview()
        {
            CleanupSimulation();
            Simulation = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Easy, 3), SchedulingStrategy.PriorityDistance);
            if (warehouseView != null) warehouseView.Build(Simulation);
            if (cameraRig != null) cameraRig.FrameWarehouse(Simulation.Grid.Width, Simulation.Grid.Height);
            SelectedRobotId = -1;
        }

        /// <summary>Ends the shift immediately by simulating the remaining time (used by tests and the "Finish now" debug key).</summary>
        public void FastForwardToEnd()
        {
            if (Simulation == null || Simulation.IsFinished) return;
            Simulation.RunToEnd();
        }

        private void CleanupSimulation()
        {
            if (Simulation != null) UnhookEvents(Simulation);
            Simulation = null;
        }

        private void OnShiftEnded(ShiftResult result)
        {
            LastResult = result;
            LastResultWasHighScore = Profile.RecordShift(result);
            Saves.Save(Profile);
            Phase = GamePhase.Results;
            LaneBlockMode = false;
            Log(result.Won ? "Shift complete: targets met." : "Shift complete: targets missed.");
            audioManager?.PlayShiftEnd(result.Won);
        }

        // =====================================================================
        //  Player commands
        // =====================================================================

        public void SetSpeedIndex(int index)
        {
            SpeedIndex = Mathf.Clamp(index, 0, SpeedOptions.Length - 1);
        }

        public void ChangeStrategy(SchedulingStrategy strategy)
        {
            SelectedStrategy = strategy;
            if (Simulation != null && Simulation.Scheduler.Strategy != strategy)
            {
                Simulation.SetStrategy(strategy);
                Log("Scheduling switched to " + Simulation.Scheduler.DisplayName + ".");
            }
            audioManager?.PlayUiClick();
        }

        public void SelectRobot(int robotId)
        {
            SelectedRobotId = robotId;
            if (robotId > 0) audioManager?.PlayUiClick();
        }

        public RobotAgent SelectedRobot => Simulation?.GetRobot(SelectedRobotId);

        public void SendSelectedRobotToCharge()
        {
            var robot = SelectedRobot;
            if (robot == null) return;
            if (Simulation.SendRobotToCharge(robot.Id))
                Log(robot.Name + " ordered to a charging station" + (robot.IsCarryingPackage ? " after its delivery." : "."));
            else
                Log(robot.Name + " is already charging.");
        }

        public void ExpediteOrder(int orderId)
        {
            if (Simulation != null && Simulation.ExpediteOrder(orderId))
            {
                Log(Simulation.Orders.Find(orderId).Code + " expedited to high priority.");
                audioManager?.PlayUiClick();
            }
        }

        public void ToggleLaneBlock(GridPosition cell)
        {
            if (Simulation == null) return;
            bool wasBlocked = Simulation.Grid.InBounds(cell) && Simulation.Grid.GetNode(cell).IsTemporarilyBlocked;
            if (Simulation.ToggleLaneBlock(cell))
            {
                Log(wasBlocked ? "Lane reopened at " + cell + "." : "Lane closed at " + cell + ": robots will re-route.");
                audioManager?.PlayUiClick();
            }
            else
            {
                Log("Cannot close " + cell + ": robots, stations or a narrow aisle would be cut off.");
                audioManager?.PlayAlert();
            }
        }

        public string ExportReport()
        {
            if (Simulation == null || LastResult == null) return null;
            LastExportPath = ReportExporter.Export(Simulation, LastResult);
            Log(LastExportPath != null ? "Report exported to " + LastExportPath : "Report export failed.");
            return LastExportPath;
        }

        // =====================================================================
        //  Event handling
        // =====================================================================

        private void HookEvents(ShiftSimulation sim)
        {
            sim.OrderCompleted += OnOrderCompleted;
            sim.OrderBecameOverdue += OnOrderOverdue;
            sim.RobotStateChanged += OnRobotStateChanged;
            sim.RobotChargeComplete += OnChargeComplete;
            sim.ShiftEnded += OnShiftEnded;
            sim.OrderCreated += OnOrderCreated;
        }

        private void UnhookEvents(ShiftSimulation sim)
        {
            sim.OrderCompleted -= OnOrderCompleted;
            sim.OrderBecameOverdue -= OnOrderOverdue;
            sim.RobotStateChanged -= OnRobotStateChanged;
            sim.RobotChargeComplete -= OnChargeComplete;
            sim.ShiftEnded -= OnShiftEnded;
            sim.OrderCreated -= OnOrderCreated;
        }

        private void OnOrderCreated(WarehouseOrder order)
        {
            if (order.Priority == OrderPriority.High)
            {
                Log("Priority order " + order.Code + " received for Dock " + (order.DestinationDockIndex + 1) + ".");
                audioManager?.PlayPriorityOrder();
            }
        }

        private void OnOrderCompleted(WarehouseOrder order, RobotAgent robot, int points)
        {
            Log(robot.Name + " delivered " + order.Code + (order.WasDeliveredLate ? " (late)" : "") + "  +" + points);
            audioManager?.PlayDelivery();
        }

        private void OnOrderOverdue(WarehouseOrder order)
        {
            Log(order.Code + " is OVERDUE.");
            audioManager?.PlayAlert();
        }

        private void OnRobotStateChanged(RobotAgent robot, RobotState from, RobotState to)
        {
            if (to == RobotState.ReturningToCharger && robot.Battery <= Simulation.Config.LowBatteryThreshold && !robot.ChargeRequested)
                Log(robot.Name + " low battery (" + Mathf.RoundToInt(robot.Battery) + "%) - heading to charger.");
        }

        private void OnChargeComplete(RobotAgent robot)
        {
            Log(robot.Name + " fully charged and back in service.");
            audioManager?.PlayChargeComplete();
        }

        public void Log(string message)
        {
            string stamp = Simulation != null ? FormatClock(Simulation.Time) + "  " : "";
            eventLog.Insert(0, stamp + message);
            if (eventLog.Count > 40) eventLog.RemoveAt(eventLog.Count - 1);
        }

        public static string FormatClock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
    }
}
