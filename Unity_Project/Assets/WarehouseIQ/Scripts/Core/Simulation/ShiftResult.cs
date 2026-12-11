using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WarehouseIQ.Core
{
    /// <summary>Per-robot totals at the end of a shift.</summary>
    [Serializable]
    public sealed class RobotShiftStats
    {
        public int RobotId;
        public int OrdersDelivered;
        public int CellsTravelled;
        public float BusySeconds;
        public float WaitingSeconds;
        public float ChargingSeconds;
        public int ChargeVisits;
        public int Reroutes;
        public float FinalBattery;
    }

    /// <summary>
    /// Final outcome of a shift. Plain public fields so Unity's JsonUtility can serialize it
    /// directly into the save file.
    /// </summary>
    [Serializable]
    public sealed class ShiftResult
    {
        public string Difficulty;
        public string Strategy;
        public int Seed;
        public float ShiftSeconds;
        public int RobotCount;
        public int OrdersReceived;
        public int OrdersCompleted;
        public int OrdersMissed;
        public int OnTimeDeliveries;
        public int LateDeliveries;
        public int HighPriorityCompleted;
        public float CompletionRate;
        public float OnTimeRate;
        public float AverageDeliveryTime;
        public float ThroughputPerMinute;
        public float Utilization;
        public int TotalCellsTravelled;
        public int Reroutes;
        public int Sidesteps;
        public int FinalScore;
        public float TargetCompletionRate;
        public float TargetOnTimeRate;
        public bool Won;
        public string Rating;
        public string CompletedAtUtc;
        public List<RobotShiftStats> Robots = new List<RobotShiftStats>();

        public static ShiftResult FromSimulation(ShiftSimulation sim)
        {
            var a = sim.Analytics;
            var c = sim.Config;
            var r = new ShiftResult
            {
                Difficulty = c.Difficulty.ToString(),
                Strategy = sim.FifoActiveSeconds > 0f && sim.PriorityActiveSeconds > 0f
                    ? "Mixed"
                    : sim.Scheduler.Strategy.ToString(),
                Seed = c.RandomSeed,
                ShiftSeconds = sim.Time,
                RobotCount = sim.Robots.Count,
                OrdersReceived = sim.Orders.AllOrders.Count,
                OrdersCompleted = a.Completed,
                OnTimeDeliveries = a.CompletedOnTime,
                LateDeliveries = a.Completed - a.CompletedOnTime,
                HighPriorityCompleted = a.CompletedHighPriority,
                CompletionRate = a.CompletionRate,
                OnTimeRate = a.OnTimeRate,
                AverageDeliveryTime = a.AverageFulfillmentTime,
                ThroughputPerMinute = a.ThroughputPerMinute,
                Utilization = a.Utilization,
                TotalCellsTravelled = a.TotalCellsTravelled,
                Reroutes = a.Reroutes,
                Sidesteps = a.Sidesteps,
                FinalScore = sim.Scoring.CurrentScore(sim.Time),
                TargetCompletionRate = c.TargetCompletionRate,
                TargetOnTimeRate = c.TargetOnTimeRate,
                CompletedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };
            r.OrdersMissed = r.OrdersReceived - r.OrdersCompleted;
            r.Won = EvaluateWin(r.CompletionRate, r.OnTimeRate, c);
            r.Rating = RatingFor(r);
            foreach (var robot in sim.Robots)
            {
                r.Robots.Add(new RobotShiftStats
                {
                    RobotId = robot.Id,
                    OrdersDelivered = robot.OrdersDelivered,
                    CellsTravelled = robot.CellsTravelled,
                    BusySeconds = robot.BusyTime,
                    WaitingSeconds = robot.WaitingTime,
                    ChargingSeconds = robot.ChargingTime,
                    ChargeVisits = robot.ChargeVisits,
                    Reroutes = robot.Reroutes,
                    FinalBattery = robot.Battery
                });
            }
            return r;
        }

        /// <summary>
        /// Win = delivered at least TargetCompletionRate % of all orders received AND at least
        /// TargetOnTimeRate % of those deliveries were on time. Rates (not raw counts) are used so a
        /// quiet shift with fewer customer orders is judged as fairly as a busy one.
        /// </summary>
        public static bool EvaluateWin(float completionRate, float onTimeRate, ShiftConfig config) =>
            completionRate >= config.TargetCompletionRate && onTimeRate >= config.TargetOnTimeRate;

        public static string RatingFor(ShiftResult r)
        {
            if (!r.Won) return r.CompletionRate >= r.TargetCompletionRate ? "Target missed: too many late deliveries" : "Target missed: too few orders delivered";
            if (r.OnTimeRate >= 95f && r.CompletionRate >= r.TargetCompletionRate + 10f) return "Outstanding Shift";
            if (r.OnTimeRate >= 90f) return "Excellent Shift";
            return "Shift Target Met";
        }
    }

    /// <summary>Builds CSV text for the shift report and the algorithm comparison (pure string logic, testable).</summary>
    public static class CsvReportBuilder
    {
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public static string Escape(string value)
        {
            if (value == null) return "";
            bool needsQuotes = value.IndexOf(',') >= 0 || value.IndexOf('"') >= 0 || value.IndexOf('\n') >= 0;
            return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }

        /// <summary>One row per order with all timestamps, plus a summary block and per-robot block.</summary>
        public static string BuildShiftReport(ShiftSimulation sim, ShiftResult result)
        {
            var sb = new StringBuilder();
            sb.AppendLine("section,key,value");
            sb.AppendLine("summary,difficulty," + Escape(result.Difficulty));
            sb.AppendLine("summary,strategy," + Escape(result.Strategy));
            sb.AppendLine("summary,seed," + result.Seed);
            sb.AppendLine("summary,orders_received," + result.OrdersReceived);
            sb.AppendLine("summary,orders_completed," + result.OrdersCompleted);
            sb.AppendLine("summary,orders_missed," + result.OrdersMissed);
            sb.AppendLine("summary,on_time_rate_pct," + F(result.OnTimeRate));
            sb.AppendLine("summary,avg_delivery_seconds," + F(result.AverageDeliveryTime));
            sb.AppendLine("summary,throughput_per_min," + F(result.ThroughputPerMinute));
            sb.AppendLine("summary,utilization_pct," + F(result.Utilization));
            sb.AppendLine("summary,cells_travelled," + result.TotalCellsTravelled);
            sb.AppendLine("summary,final_score," + result.FinalScore);
            sb.AppendLine("summary,won," + (result.Won ? "true" : "false"));
            sb.AppendLine();
            sb.AppendLine("order_id,priority,expedited,package_location,dock,created_s,deadline_s,assigned_s,picked_s,completed_s,fulfillment_s,status,late,robot_id");
            foreach (var o in sim.Orders.AllOrders)
            {
                sb.Append(o.Code).Append(',')
                  .Append(o.Priority).Append(',')
                  .Append(o.ExpeditedByPlayer ? "yes" : "no").Append(',')
                  .Append(o.PackageLocation.Id).Append(',')
                  .Append(o.DestinationDockIndex + 1).Append(',')
                  .Append(F(o.CreatedAt)).Append(',')
                  .Append(F(o.Deadline)).Append(',')
                  .Append(o.AssignedAt >= 0 ? F(o.AssignedAt) : "").Append(',')
                  .Append(o.PickedAt >= 0 ? F(o.PickedAt) : "").Append(',')
                  .Append(o.CompletedAt >= 0 ? F(o.CompletedAt) : "").Append(',')
                  .Append(o.IsCompleted ? F(o.FulfillmentTime) : "").Append(',')
                  .Append(o.Status).Append(',')
                  .Append(o.IsCompleted ? (o.WasDeliveredLate ? "yes" : "no") : (o.IsOverdueAt(sim.Time) ? "overdue" : "")).Append(',')
                  .Append(o.AssignedRobotId >= 0 ? o.AssignedRobotId.ToString() : "")
                  .AppendLine();
            }
            sb.AppendLine();
            sb.AppendLine("robot_id,orders_delivered,cells_travelled,busy_s,waiting_s,charging_s,charge_visits,reroutes,final_battery_pct");
            foreach (var r in result.Robots)
            {
                sb.Append(r.RobotId).Append(',').Append(r.OrdersDelivered).Append(',').Append(r.CellsTravelled).Append(',')
                  .Append(F(r.BusySeconds)).Append(',').Append(F(r.WaitingSeconds)).Append(',').Append(F(r.ChargingSeconds)).Append(',')
                  .Append(r.ChargeVisits).Append(',').Append(r.Reroutes).Append(',').Append(F(r.FinalBattery)).AppendLine();
            }
            return sb.ToString();
        }

        public const string ComparisonHeader =
            "strategy,difficulty,seed,orders_received,orders_completed,on_time_deliveries,overdue_or_late,avg_delivery_s,cells_travelled,utilization_pct,throughput_per_min,final_score,won";

        public static string ComparisonRow(ShiftResult r)
        {
            return string.Join(",", new[]
            {
                r.Strategy, r.Difficulty, r.Seed.ToString(), r.OrdersReceived.ToString(), r.OrdersCompleted.ToString(),
                r.OnTimeDeliveries.ToString(), (r.LateDeliveries + r.OrdersMissed).ToString(), F(r.AverageDeliveryTime),
                r.TotalCellsTravelled.ToString(), F(r.Utilization), F(r.ThroughputPerMinute), r.FinalScore.ToString(),
                r.Won ? "true" : "false"
            });
        }
    }
}
