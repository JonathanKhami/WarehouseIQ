using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>A point-in-time copy of the dashboard numbers (also used for charts).</summary>
    [Serializable]
    public struct MetricsSnapshot
    {
        public float Time;
        public int OrdersReceived;
        public int OrdersCompleted;
        public int OrdersPending;
        public int OrdersActive;
        public int OrdersOverdue;
        public int OnTimeDeliveries;
        public int ActiveRobots;
        public float AverageBattery;
        public float AverageFulfillmentTime;
        public float CompletionRate;
        public float OnTimeRate;
        public float ThroughputPerMinute;
        public float Utilization;
        public int TotalCellsTravelled;
        public int Score;
    }

    /// <summary>
    /// Computes every dashboard metric from live simulation data. All formulas guard against
    /// division by zero by returning 0 when the denominator is 0.
    ///
    ///   Completion rate (%)   = completed / received * 100
    ///   On-time rate (%)      = completed on time / completed * 100
    ///   Avg fulfillment (s)   = sum(completedAt - createdAt) / completed
    ///   Throughput (orders/min) = completed / (elapsed seconds / 60)
    ///   Utilization (%)       = sum(robot busy seconds) / (robot count * elapsed seconds) * 100
    ///   Average battery (%)   = sum(battery) / robot count
    /// </summary>
    public sealed class AnalyticsTracker
    {
        private readonly ShiftSimulation sim;
        private readonly List<MetricsSnapshot> history = new List<MetricsSnapshot>();
        private float fulfillmentTimeSum;
        private float nextSampleTime;

        public const float SampleInterval = 5f;

        public int Completed { get; private set; }
        public int CompletedOnTime { get; private set; }
        public int CompletedHighPriority { get; private set; }
        public int Reroutes { get; private set; }
        public int Sidesteps { get; private set; }
        public int UnreachableEvents { get; private set; }
        public IReadOnlyList<MetricsSnapshot> History => history;

        public AnalyticsTracker(ShiftSimulation sim) { this.sim = sim; }

        public void RecordCompletion(WarehouseOrder order)
        {
            Completed++;
            fulfillmentTimeSum += order.FulfillmentTime;
            if (!order.WasDeliveredLate) CompletedOnTime++;
            if (order.Priority == OrderPriority.High) CompletedHighPriority++;
        }

        public void RecordReroute() => Reroutes++;
        public void RecordSidestep() => Sidesteps++;
        public void RecordUnreachable() => UnreachableEvents++;

        public static float SafeRatio(float numerator, float denominator) =>
            denominator <= 0f ? 0f : numerator / denominator;

        public float CompletionRate => SafeRatio(Completed, sim.Orders.AllOrders.Count) * 100f;
        public float OnTimeRate => SafeRatio(CompletedOnTime, Completed) * 100f;
        public float AverageFulfillmentTime => SafeRatio(fulfillmentTimeSum, Completed);
        public float ThroughputPerMinute => SafeRatio(Completed, sim.Time / 60f);

        public float Utilization
        {
            get
            {
                float busy = 0f;
                foreach (var r in sim.Robots) busy += r.BusyTime;
                return SafeRatio(busy, sim.Robots.Count * sim.Time) * 100f;
            }
        }

        public float AverageBattery
        {
            get
            {
                float sum = 0f;
                foreach (var r in sim.Robots) sum += r.Battery;
                return SafeRatio(sum, sim.Robots.Count);
            }
        }

        public int ActiveRobots
        {
            get
            {
                int n = 0;
                foreach (var r in sim.Robots) if (RobotStateMachine.IsProductive(r.LogicalState)) n++;
                return n;
            }
        }

        public int TotalCellsTravelled
        {
            get { int n = 0; foreach (var r in sim.Robots) n += r.CellsTravelled; return n; }
        }

        public MetricsSnapshot Snapshot()
        {
            return new MetricsSnapshot
            {
                Time = sim.Time,
                OrdersReceived = sim.Orders.AllOrders.Count,
                OrdersCompleted = Completed,
                OrdersPending = sim.Orders.PendingOrders.Count,
                OrdersActive = sim.Orders.CountWithStatus(OrderStatus.Assigned) + sim.Orders.CountWithStatus(OrderStatus.InTransit),
                OrdersOverdue = sim.Orders.CountOverdue(sim.Time),
                OnTimeDeliveries = CompletedOnTime,
                ActiveRobots = ActiveRobots,
                AverageBattery = AverageBattery,
                AverageFulfillmentTime = AverageFulfillmentTime,
                CompletionRate = CompletionRate,
                OnTimeRate = OnTimeRate,
                ThroughputPerMinute = ThroughputPerMinute,
                Utilization = Utilization,
                TotalCellsTravelled = TotalCellsTravelled,
                Score = sim.Scoring.CurrentScore(sim.Time)
            };
        }

        /// <summary>Stores a snapshot every SampleInterval seconds for the trend charts.</summary>
        public void Update()
        {
            if (sim.Time + 1e-4f < nextSampleTime) return;
            history.Add(Snapshot());
            nextSampleTime += SampleInterval;
        }
    }
}
