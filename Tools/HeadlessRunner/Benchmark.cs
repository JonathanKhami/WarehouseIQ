using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tools
{
    /// <summary>
    /// Headless strategy comparison. Runs the exact same seeded shifts (same layout, robot count,
    /// starting batteries and order stream) under both scheduling strategies with no player input,
    /// then writes one CSV row per run plus a summary table.
    ///
    /// Usage: dotnet HeadlessRunner.dll benchmark [trialsPerCell] [outputDir]
    /// </summary>
    public static class Benchmark
    {
        public static void Run(int trials, string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            var rows = new List<ShiftResult>();
            var csv = new List<string> { CsvReportBuilder.ComparisonHeader };
            foreach (Difficulty difficulty in Enum.GetValues(typeof(Difficulty)))
                foreach (SchedulingStrategy strategy in Enum.GetValues(typeof(SchedulingStrategy)))
                    for (int seed = 1; seed <= trials; seed++)
                    {
                        var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(difficulty, seed), strategy);
                        var result = sim.RunToEnd();
                        rows.Add(result);
                        csv.Add(CsvReportBuilder.ComparisonRow(result));
                    }
            File.WriteAllLines(Path.Combine(outputDir, "strategy_comparison_runs.csv"), csv);

            var summary = new List<string>
            {
                "difficulty,strategy,trials,mean_orders_completed,sd_orders_completed,mean_on_time_rate_pct,mean_avg_delivery_s,mean_cells_travelled,mean_utilization_pct,mean_overdue_or_late,mean_throughput_per_min,mean_score,win_rate_pct"
            };
            Console.WriteLine($"{"Difficulty",-8} {"Strategy",-17} {"Done",6} {"OnTime%",8} {"AvgDel",7} {"Cells",7} {"Util%",6} {"Late+Miss",9} {"Thru/m",7} {"Score",7} {"Win%",5}");
            foreach (var g in rows.GroupBy(r => (r.Difficulty, r.Strategy)))
            {
                var list = g.ToList();
                double Mean(Func<ShiftResult, double> f) => list.Average(f);
                double sd = Math.Sqrt(list.Average(r => Math.Pow(r.OrdersCompleted - Mean(x => x.OrdersCompleted), 2)));
                double win = 100.0 * list.Count(r => r.Won) / list.Count;
                string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
                summary.Add(string.Join(",", g.Key.Difficulty, g.Key.Strategy, list.Count, F(Mean(r => r.OrdersCompleted)), F(sd),
                    F(Mean(r => r.OnTimeRate)), F(Mean(r => r.AverageDeliveryTime)), F(Mean(r => r.TotalCellsTravelled)),
                    F(Mean(r => r.Utilization)), F(Mean(r => r.LateDeliveries + r.OrdersMissed)), F(Mean(r => r.ThroughputPerMinute)),
                    F(Mean(r => r.FinalScore)), F(win)));
                Console.WriteLine($"{g.Key.Difficulty,-8} {g.Key.Strategy,-17} {Mean(r => r.OrdersCompleted),6:0.0} {Mean(r => r.OnTimeRate),8:0.0} {Mean(r => r.AverageDeliveryTime),7:0.0} {Mean(r => r.TotalCellsTravelled),7:0} {Mean(r => r.Utilization),6:0.0} {Mean(r => r.LateDeliveries + r.OrdersMissed),9:0.0} {Mean(r => r.ThroughputPerMinute),7:0.00} {Mean(r => r.FinalScore),7:0} {win,5:0}");
            }
            File.WriteAllLines(Path.Combine(outputDir, "strategy_comparison_summary.csv"), summary);
        }
    }
}
