using System;

namespace WarehouseIQ.Core
{
    public enum Difficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2
    }

    /// <summary>
    /// Every tunable number in the simulation lives here, so balance changes happen in one place
    /// and the Game Design Document formulas can quote these exact values.
    /// </summary>
    [Serializable]
    public sealed class ShiftConfig
    {
        // ---- Shift and win/lose rules ----
        public Difficulty Difficulty = Difficulty.Normal;
        /// <summary>Length of the shift in simulated seconds.</summary>
        public float ShiftDuration = 360f;
        public int RobotCount = 6;
        /// <summary>Win condition part 1: deliver at least this percent of all orders received.</summary>
        public float TargetCompletionRate = 72f;
        /// <summary>Win condition part 2: at least this percent of delivered orders arrived on time.</summary>
        public float TargetOnTimeRate = 85f;
        public int RandomSeed = 7;

        // ---- Order arrival: lambda(t) = BaseArrivalRate * (1 + ArrivalGrowth * t / ShiftDuration) ----
        public float BaseArrivalRate = 1f / 7.5f;   // orders per second at the start of the shift
        public float ArrivalGrowth = 1.2f;          // rate at the end = base * (1 + growth)
        public float FirstOrderDelay = 2f;

        // ---- Priority mix: P(high, t) = HighPriorityStart + (HighPriorityEnd - HighPriorityStart) * t / T ----
        public float HighPriorityStart = 0.05f;
        public float HighPriorityEnd = 0.35f;

        // ---- Deadlines (seconds after creation) ----
        public float NormalDeadline = 90f;
        public float HighPriorityDeadline = 55f;

        // ---- Robot movement and handling ----
        public float RobotSpeed = 2.0f;             // grid cells per second
        public float PickDuration = 1.5f;           // seconds to collect a package at the shelf
        public float DropDuration = 1.0f;           // seconds to hand the package to the dock

        // ---- Battery model (all values in battery percent) ----
        public float MoveDrainPerSecond = 0.5f;     // while driving empty
        public float CarryDrainMultiplier = 1.3f;   // driving with a package uses 30% more
        public float WorkDrainPerSecond = 0.3f;     // lifting at a shelf or dock
        public float IdleDrainPerSecond = 0.04f;    // sensors and standby
        public float ChargeRatePerSecond = 3.0f;    // charging pad output
        public float LowBatteryThreshold = 25f;     // go charge at or below this
        public float ResumeThreshold = 90f;         // leave the charger at or above this
        public float SafetyReserve = 8f;            // extra margin required by the scheduler

        // ---- Inventory ----
        public int MinStockPerLocation = 2;
        public int MaxStockPerLocation = 5;

        // ---- Collision / deadlock handling (seconds) ----
        public float RerouteAfterWaiting = 1.2f;
        public float SidestepAfterWaiting = 3.5f;
        public float AbandonUnreachableAfter = 12f;

        // ---- Scheduler cadence ----
        public float SchedulerInterval = 0.5f;

        /// <summary>Battery percent used per grid cell travelled: drain per second / cells per second.</summary>
        public float DrainPerCell => MoveDrainPerSecond / RobotSpeed;

        public static ShiftConfig ForDifficulty(Difficulty difficulty, int seed = 7)
        {
            var c = new ShiftConfig { Difficulty = difficulty, RandomSeed = seed };
            switch (difficulty)
            {
                case Difficulty.Easy:
                    c.RobotCount = 6;
                    c.BaseArrivalRate = 1f / 10f;
                    c.ArrivalGrowth = 0.8f;
                    c.HighPriorityEnd = 0.25f;
                    c.NormalDeadline = 110f;
                    c.HighPriorityDeadline = 70f;
                    c.TargetCompletionRate = 80f;
                    c.TargetOnTimeRate = 90f;
                    break;
                case Difficulty.Normal:
                    break; // defaults above
                case Difficulty.Hard:
                    c.RobotCount = 5;
                    c.BaseArrivalRate = 1f / 6.5f;
                    c.ArrivalGrowth = 1.5f;
                    c.HighPriorityEnd = 0.45f;
                    c.NormalDeadline = 80f;
                    c.HighPriorityDeadline = 45f;
                    c.TargetCompletionRate = 55f;
                    c.TargetOnTimeRate = 75f;
                    c.MoveDrainPerSecond = 0.6f;
                    break;
            }
            return c;
        }

        /// <summary>Instantaneous order arrival rate lambda(t) in orders per second.</summary>
        public float ArrivalRateAt(float time)
        {
            float progress = ShiftDuration > 0 ? Math.Min(1f, Math.Max(0f, time / ShiftDuration)) : 0f;
            return BaseArrivalRate * (1f + ArrivalGrowth * progress);
        }

        /// <summary>Probability that a new order is high priority at time t.</summary>
        public float HighPriorityChanceAt(float time)
        {
            float progress = ShiftDuration > 0 ? Math.Min(1f, Math.Max(0f, time / ShiftDuration)) : 0f;
            return HighPriorityStart + (HighPriorityEnd - HighPriorityStart) * progress;
        }

        /// <summary>
        /// Expected number of orders over the whole shift, the integral of lambda(t) from 0 to T:
        ///   E[N] = BaseArrivalRate * T * (1 + ArrivalGrowth / 2)
        /// </summary>
        public float ExpectedOrderCount => BaseArrivalRate * ShiftDuration * (1f + ArrivalGrowth / 2f);
    }
}
