using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>Writes the end-of-shift CSV report (one row per order + summary + per-robot stats).</summary>
    public static class ReportExporter
    {
        public static string ReportsDirectory => Path.Combine(Application.persistentDataPath, "Reports");

        /// <summary>Returns the written file path, or null if writing failed.</summary>
        public static string Export(ShiftSimulation sim, ShiftResult result, string directory = null)
        {
            try
            {
                string dir = directory ?? ReportsDirectory;
                Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string path = Path.Combine(dir, "WarehouseIQ_shift_" + stamp + ".csv");
                File.WriteAllText(path, CsvReportBuilder.BuildShiftReport(sim, result));
                return path;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WarehouseIQ] Report export failed: " + ex.Message);
                return null;
            }
        }
    }
}
