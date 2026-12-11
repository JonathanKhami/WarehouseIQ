using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WarehouseIQ.EditorTools
{
    /// <summary>
    /// Player builds. Usable from the menu or from the command line in batch mode, e.g.
    ///   Unity -batchmode -quit -projectPath Unity_Project -executeMethod WarehouseIQ.EditorTools.BuildScript.BuildMac
    /// Output goes to ../Playable_Build next to the Unity project.
    /// </summary>
    public static class BuildScript
    {
        public static string RepositoryRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        public static string MacAppPath => Path.Combine(RepositoryRoot, "Playable_Build", "macOS", "WarehouseIQ.app");
        public static string WebGLPath => Path.Combine(RepositoryRoot, "Playable_Build", "WebGL");

        [MenuItem("WarehouseIQ/Build/macOS App")]
        public static void BuildMac() => BuildMacReport();

        [MenuItem("WarehouseIQ/Build/WebGL")]
        public static void BuildWebGL() => BuildWebGLReport();

        public static BuildReport BuildMacReport() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, MacAppPath);
        public static BuildReport BuildWebGLReport() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, WebGLPath);

        [MenuItem("WarehouseIQ/Build/Windows (if module installed)")]
        public static void BuildWindows() =>
            Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, Path.Combine(RepositoryRoot, "Playable_Build", "Windows", "WarehouseIQ.exe"));

        public static BuildReport Build(BuildTarget target, BuildTargetGroup group, string outputPath)
        {
            if (!SceneBuilder.SceneExists()) SceneBuilder.BuildAll();
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                Debug.LogError("[WarehouseIQ] Build target " + target + " is not installed in this Unity editor.");
                return null;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.ScenePath },
                locationPathName = outputPath,
                target = target,
                targetGroup = group,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log("[WarehouseIQ] Build " + target + ": " + s.result + ", " + s.totalErrors + " errors, " +
                      (s.totalSize / (1024f * 1024f)).ToString("0.0") + " MB, " + s.totalTime.TotalSeconds.ToString("0") + " s -> " + outputPath);
            return report;
        }
    }
}
