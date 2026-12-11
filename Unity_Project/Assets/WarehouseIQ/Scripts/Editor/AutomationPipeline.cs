using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace WarehouseIQ.EditorTools
{
    /// <summary>
    /// One-click verification pipeline, used to produce the evidence in Documentation/Testing_Report.md.
    /// Start it from the menu (WarehouseIQ > Run Full Pipeline) or by creating the file
    /// Unity_Project/Automation/RUN_PIPELINE before opening the project.
    ///
    /// Steps (progress is stored in Automation/pipeline_state.txt so it survives domain reloads):
    ///   1. Generate scene and assets          4. Build the macOS app
    ///   2. Run Edit Mode tests                5. Launch the app in -autocapture mode (real screenshots)
    ///   3. Run Play Mode tests                6. Build WebGL
    /// Every step appends to Automation/pipeline_log.txt; test results go to Automation/*.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class AutomationPipeline
    {
        private static readonly string[] Steps = { "scene", "editmode", "playmode", "mac", "capture", "webgl", "done" };

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static string AutomationDir => Path.Combine(ProjectRoot, "Automation");
        private static string TriggerPath => Path.Combine(AutomationDir, "RUN_PIPELINE");
        private static string StatePath => Path.Combine(AutomationDir, "pipeline_state.txt");
        private static string LogPath => Path.Combine(AutomationDir, "pipeline_log.txt");
        private static string CaptureDir => Path.Combine(BuildScript.RepositoryRoot, "Screenshots", "raw_capture");

        private static double captureStartedAt;
        private static bool stepInFlight;

        static AutomationPipeline()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new ResultWriter());
            EditorApplication.update += Poll;
        }

        [MenuItem("WarehouseIQ/Run Full Pipeline (tests, builds, screenshots)", priority = 20)]
        public static void StartFromMenu()
        {
            Directory.CreateDirectory(AutomationDir);
            File.WriteAllText(TriggerPath, "requested " + DateTime.Now.ToString("o"));
            WriteState("scene", "pending");
            Log("Pipeline requested from menu.");
        }

        [MenuItem("WarehouseIQ/Run Edit Mode Tests", priority = 21)]
        public static void RunEditModeTestsOnly()
        {
            Directory.CreateDirectory(AutomationDir);
            RunTests(TestMode.EditMode);
        }

        // ---------------------------------------------------------------------

        private static void Poll()
        {
            if (!File.Exists(TriggerPath)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ReadState(out string step, out string status);
            if (status == "running")
            {
                if (step == "capture") PollCapture();
                return; // waiting for a callback (tests) or the external player
            }
            if (stepInFlight) return;
            stepInFlight = true;
            try { RunStep(step); }
            catch (Exception ex)
            {
                Log("Step " + step + " threw: " + ex);
                Advance(step);
            }
            finally { stepInFlight = false; }
        }

        private static void RunStep(string step)
        {
            switch (step)
            {
                case "scene":
                    Log("Generating scene, materials and robot prefab...");
                    SceneBuilder.BuildAll();
                    Log("Scene generated.");
                    Advance(step);
                    break;
                case "editmode":
                    WriteState(step, "running");
                    Log("Running Edit Mode tests...");
                    RunTests(TestMode.EditMode);
                    break;
                case "playmode":
                    WriteState(step, "running");
                    Log("Running Play Mode tests...");
                    RunTests(TestMode.PlayMode);
                    break;
                case "mac":
                    Log("Building macOS app...");
                    var mac = BuildScript.BuildMacReport();
                    LogBuild(mac);
                    Advance(step);
                    break;
                case "capture":
                    StartCapture();
                    break;
                case "webgl":
                    Log("Building WebGL...");
                    var web = BuildScript.BuildWebGLReport();
                    LogBuild(web);
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX);
                    Advance(step);
                    break;
                case "done":
                    Log("PIPELINE COMPLETE");
                    File.Delete(TriggerPath);
                    break;
                default:
                    WriteState("scene", "pending");
                    break;
            }
        }

        private static void RunTests(TestMode mode)
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var settings = new ExecutionSettings(new Filter { testMode = mode });
            api.Execute(settings);
        }

        private static void StartCapture()
        {
            if (!Directory.Exists(BuildScript.MacAppPath))
            {
                Log("macOS app not found; skipping screenshot capture.");
                Advance("capture");
                return;
            }
            Directory.CreateDirectory(CaptureDir);
            string done = Path.Combine(CaptureDir, "capture_done.txt");
            if (File.Exists(done)) File.Delete(done);
            string args = "-n \"" + BuildScript.MacAppPath + "\" --args -autocapture -captureDir \"" + CaptureDir +
                          "\" -screen-width 1600 -screen-height 900 -screen-fullscreen 0";
            Log("Launching player for screenshots: open " + args);
            Process.Start(new ProcessStartInfo("/usr/bin/open", args) { UseShellExecute = false });
            captureStartedAt = EditorApplication.timeSinceStartup;
            WriteState("capture", "running");
        }

        private static void PollCapture()
        {
            string done = Path.Combine(CaptureDir, "capture_done.txt");
            if (captureStartedAt <= 0) captureStartedAt = EditorApplication.timeSinceStartup; // after a domain reload
            bool finished = File.Exists(done);
            bool timedOut = EditorApplication.timeSinceStartup - captureStartedAt > 900;
            if (!finished && !timedOut) return;
            Log(finished ? "Screenshot capture finished: " + CaptureDir : "Screenshot capture timed out after 15 minutes.");
            captureStartedAt = 0;
            Advance("capture");
        }

        // ---------------------------------------------------------------------

        private static void Advance(string current)
        {
            int index = Array.IndexOf(Steps, current);
            string next = index >= 0 && index + 1 < Steps.Length ? Steps[index + 1] : "done";
            WriteState(next, "pending");
        }

        private static void ReadState(out string step, out string status)
        {
            step = "scene";
            status = "pending";
            if (!File.Exists(StatePath)) return;
            var parts = File.ReadAllText(StatePath).Trim().Split(':');
            if (parts.Length == 2) { step = parts[0]; status = parts[1]; }
        }

        private static void WriteState(string step, string status)
        {
            Directory.CreateDirectory(AutomationDir);
            File.WriteAllText(StatePath, step + ":" + status);
        }

        internal static void Log(string message)
        {
            Directory.CreateDirectory(AutomationDir);
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message;
            File.AppendAllText(LogPath, line + Environment.NewLine);
            Debug.Log("[Pipeline] " + message);
        }

        private static void LogBuild(BuildReport report)
        {
            if (report == null) { Log("Build skipped (target not installed)."); return; }
            var s = report.summary;
            Log("Build " + s.platform + ": " + s.result + ", errors " + s.totalErrors + ", warnings " + s.totalWarnings +
                ", size " + (s.totalSize / (1024f * 1024f)).ToString("0.0") + " MB, time " + s.totalTime.TotalSeconds.ToString("0") + " s, output " + s.outputPath);
        }

        /// <summary>Writes a readable summary of each test run and advances the pipeline when tests finish.</summary>
        private sealed class ResultWriter : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                string mode = result.Test != null && result.Test.TestMode == TestMode.PlayMode ? "playmode" : "editmode";
                var sb = new StringBuilder();
                sb.AppendLine(mode.ToUpperInvariant() + " TEST RESULTS  (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", Unity " + Application.unityVersion + ")");
                sb.AppendLine("Passed: " + result.PassCount + "  Failed: " + result.FailCount + "  Skipped: " + result.SkipCount +
                              "  Inconclusive: " + result.InconclusiveCount + "  Duration: " + result.Duration.ToString("0.00") + " s");
                sb.AppendLine();
                var leaves = new List<ITestResultAdaptor>();
                Collect(result, leaves);
                foreach (var leaf in leaves)
                {
                    sb.AppendLine((leaf.TestStatus == TestStatus.Passed ? "PASS  " : leaf.TestStatus == TestStatus.Failed ? "FAIL  " : "SKIP  ") +
                                  leaf.Test.FullName + "  (" + (leaf.Duration * 1000).ToString("0") + " ms)");
                    if (leaf.TestStatus == TestStatus.Failed) sb.AppendLine("      " + leaf.Message?.Replace("\n", "\n      "));
                }
                Directory.CreateDirectory(AutomationDir);
                File.WriteAllText(Path.Combine(AutomationDir, mode + "_results.txt"), sb.ToString());
                Log(mode + " tests finished: " + result.PassCount + " passed, " + result.FailCount + " failed, " + result.SkipCount + " skipped.");

                ReadState(out string step, out string status);
                if (step == mode && status == "running") Advance(step);
            }

            private static void Collect(ITestResultAdaptor node, List<ITestResultAdaptor> leaves)
            {
                if (!node.HasChildren) { leaves.Add(node); return; }
                foreach (var child in node.Children) Collect(child, leaves);
            }
        }
    }
}
