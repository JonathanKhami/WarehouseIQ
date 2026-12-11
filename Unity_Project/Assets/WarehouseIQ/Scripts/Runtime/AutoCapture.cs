using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Automated screenshot tour, used to document the project. Active only when the built game is
    /// launched with "-autocapture -captureDir &lt;folder&gt;". It plays a real seeded shift through the
    /// same public GameManager commands the dashboard buttons use, and saves PNG screenshots of
    /// the actual running game (menu, warehouse, A* routes, charging, orders, lane blocking, results)
    /// plus a short sequence of frames for a gameplay GIF. Then it quits.
    /// </summary>
    public sealed class AutoCapture : MonoBehaviour
    {
        public GameManager game;
        public DashboardUI dashboard;

        private string outputDir;
        private readonly List<string> log = new List<string>();

        private void Start()
        {
            var args = Environment.GetCommandLineArgs();
            bool enabled = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-autocapture") enabled = true;
                if (args[i] == "-captureDir" && i + 1 < args.Length) outputDir = args[i + 1];
            }
            if (!enabled) return;
            if (string.IsNullOrEmpty(outputDir)) outputDir = Path.Combine(Application.persistentDataPath, "Captures");
            Directory.CreateDirectory(outputDir);
            StartCoroutine(Run());
        }

        private void Note(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            log.Add(line);
            Debug.Log("[AutoCapture] " + message);
            File.WriteAllLines(Path.Combine(outputDir, "capture_log.txt"), log);
        }

        private IEnumerator Shot(string fileName)
        {
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(outputDir, fileName);
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
            Note("Captured " + fileName + " at sim time " + (game.Simulation != null ? game.Simulation.Time.ToString("0.0") : "-") + " s");
        }

        private IEnumerator WaitForSimTime(float time, float realTimeout = 120f)
        {
            float start = Time.realtimeSinceStartup;
            while (game.Simulation != null && game.Simulation.Time < time && !game.Simulation.IsFinished &&
                   Time.realtimeSinceStartup - start < realTimeout)
                yield return null;
        }

        private IEnumerator Run()
        {
            Note("Auto capture started. Screen " + Screen.width + "x" + Screen.height);
            yield return new WaitForSecondsRealtime(4f);

            // 1. Main menu (with the live demo shift behind it).
            game.SelectedDifficulty = Difficulty.Normal;
            game.SelectedStrategy = SchedulingStrategy.PriorityDistance;
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot("01_main_menu.png");

            // Start a real, seeded Normal shift.
            game.SeedOverride = 7;
            game.StartShift();
            game.SetSpeedIndex(3); // 4x
            game.ShowPaths = false;
            yield return WaitForSimTime(55f);

            // 2. Whole warehouse with the interface hidden (photo mode, key U).
            game.HideInterface = true;
            game.SetSpeedIndex(1);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("02_warehouse_environment.png");
            game.HideInterface = false;

            // 3. Robots completing orders, full dashboard.
            game.SetSpeedIndex(3);
            yield return WaitForSimTime(110f);
            game.SetSpeedIndex(1);
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("03_robots_completing_orders.png");

            // 4. Analytics dashboard later in the shift (more history in the chart).
            game.SetSpeedIndex(3);
            yield return WaitForSimTime(165f);
            game.SetSpeedIndex(1);
            dashboard.ActiveTab = OrdersTab.Active;
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("04_realtime_analytics_dashboard.png");

            // 5. A* route visualization with a delivering robot selected.
            game.ShowPaths = true;
            game.SelectRobot(FindRobotWithLongestPath());
            game.TogglePause();
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("05_astar_path_visualization.png");
            game.TogglePause();

            // 6. Battery management: send the lowest-battery robot to charge and show it charging.
            var lowest = FindLowestBatteryRobot();
            if (lowest != null)
            {
                game.SelectRobot(lowest.Id);
                game.SendSelectedRobotToCharge();
                game.SetSpeedIndex(3);
                float start = game.Simulation.Time;
                while (lowest.State != RobotState.Charging && game.Simulation.Time - start < 60f && !game.Simulation.IsFinished)
                    yield return null;
                game.SetSpeedIndex(1);
                yield return new WaitForSecondsRealtime(1.5f);
            }
            game.ShowPaths = false;
            yield return Shot("06_battery_management_charging.png");

            // 7. Order management at peak load.
            game.SelectRobot(-1);
            game.SetSpeedIndex(3);
            yield return WaitForSimTime(255f);
            game.SetSpeedIndex(1);
            dashboard.ActiveTab = game.Simulation.Orders.CountOverdue(game.Simulation.Time) > 0 ? OrdersTab.Overdue : OrdersTab.Pending;
            game.TogglePause();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("07_order_management.png");
            dashboard.ActiveTab = OrdersTab.Pending;
            yield return Shot("07b_order_queue_pending.png");
            game.TogglePause();

            // 8. Lane blocking and dynamic re-routing.
            game.ShowPaths = true;
            game.LaneBlockMode = true;
            var blocked = new[] { new GridPosition(14, 12), new GridPosition(14, 13) };
            foreach (var cell in blocked) game.ToggleLaneBlock(cell);
            game.SetSpeedIndex(1);
            yield return new WaitForSecondsRealtime(5f);
            yield return Shot("08_lane_block_dynamic_rerouting.png");
            foreach (var cell in blocked) game.ToggleLaneBlock(cell);
            game.LaneBlockMode = false;
            game.ShowPaths = false;

            // 9. Help overlay (controls).
            dashboard.ShowHelp = true;
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("10_controls_help.png");
            dashboard.ShowHelp = false;

            // 10. Run the rest of the shift at 8x and capture the results screen.
            game.SetSpeedIndex(4);
            float wait = Time.realtimeSinceStartup;
            while (game.Phase != GamePhase.Results && Time.realtimeSinceStartup - wait < 90f) yield return null;
            if (game.Phase != GamePhase.Results) game.FastForwardToEnd();
            yield return new WaitForSecondsRealtime(1.5f);
            game.ExportReport();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("09_final_shift_results.png");
            if (!string.IsNullOrEmpty(game.LastExportPath))
            {
                File.Copy(game.LastExportPath, Path.Combine(outputDir, "sample_shift_report.csv"), true);
                Note("Exported report " + game.LastExportPath);
            }

            // 11. Frames for a short gameplay GIF (fresh shift, 2x speed, mid-shift action).
            game.ReturnToMenu();
            game.SeedOverride = 11;
            game.StartShift();
            game.ShowPaths = true;
            game.SetSpeedIndex(3);
            yield return WaitForSimTime(70f);
            game.SetSpeedIndex(2);
            string frameDir = Path.Combine(outputDir, "gif_frames");
            Directory.CreateDirectory(frameDir);
            for (int i = 0; i < 72; i++)
            {
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                var small = Downscale(tex, 960);
                File.WriteAllBytes(Path.Combine(frameDir, "frame_" + i.ToString("000") + ".jpg"), small.EncodeToJPG(88));
                Destroy(tex);
                Destroy(small);
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Note("Captured 72 GIF frames");

            File.WriteAllText(Path.Combine(outputDir, "capture_done.txt"), "done " + DateTime.Now.ToString("o"));
            Note("Auto capture finished.");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        private int FindRobotWithLongestPath()
        {
            int best = -1, bestLength = -1;
            foreach (var r in game.Simulation.Robots)
            {
                int length = r.RemainingPathLength + (r.IsCarryingPackage ? 5 : 0);
                if (length > bestLength) { bestLength = length; best = r.Id; }
            }
            return best;
        }

        private RobotAgent FindLowestBatteryRobot()
        {
            RobotAgent best = null;
            foreach (var r in game.Simulation.Robots)
            {
                if (r.State == RobotState.Charging || r.LogicalState == RobotState.ReturningToCharger) continue;
                if (best == null || r.Battery < best.Battery) best = r;
            }
            return best;
        }

        private static Texture2D Downscale(Texture2D source, int width)
        {
            int height = Mathf.RoundToInt(source.height * (width / (float)source.width));
            var rt = RenderTexture.GetTemporary(width, height, 0);
            Graphics.Blit(source, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var result = new Texture2D(width, height, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            result.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            return result;
        }
    }
}
