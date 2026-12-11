using System;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Performance score rules.
    ///
    /// Each delivery earns points:
    ///   base     = 100 (normal) or 150 (high priority)
    ///   on time  : points = base + round(25 * slackFraction), slackFraction = (deadline - deliveredAt) / window
    ///   late     : points = base / 2
    /// Every order that is past its deadline and still not delivered costs 40 points.
    ///   Score = sum(delivery points) - 40 * (overdue, undelivered orders)
    /// The live dashboard applies the penalty to orders that are overdue right now, so the
    /// player sees the score drop as soon as an order slips.
    /// </summary>
    public sealed class ScoreCalculator
    {
        public const int NormalBasePoints = 100;
        public const int HighPriorityBasePoints = 150;
        public const int MaxSpeedBonus = 25;
        public const int OverduePenalty = 40;

        private readonly OrderManager orders;
        public int DeliveryPoints { get; private set; }

        public ScoreCalculator(OrderManager orders) { this.orders = orders; }

        public static int PointsForDelivery(WarehouseOrder order)
        {
            int basePoints = order.Priority == OrderPriority.High ? HighPriorityBasePoints : NormalBasePoints;
            if (order.WasDeliveredLate) return basePoints / 2;
            float window = Math.Max(1f, order.DeadlineWindow);
            float slackFraction = Math.Max(0f, Math.Min(1f, (order.Deadline - order.CompletedAt) / window));
            return basePoints + (int)Math.Round(MaxSpeedBonus * slackFraction);
        }

        public int RecordDelivery(WarehouseOrder order)
        {
            int points = PointsForDelivery(order);
            DeliveryPoints += points;
            return points;
        }

        public int CurrentScore(float now) => DeliveryPoints - OverduePenalty * orders.CountOverdue(now);
    }
}
