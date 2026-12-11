using WarehouseIQ.Core;

namespace WarehouseIQ.Tests
{
    /// <summary>Small hand-made layouts and helpers shared by the edit-mode tests.</summary>
    internal static class TestWorlds
    {
        /// <summary>7x5 room with a wall segment in the middle that forces a detour.</summary>
        public static readonly string[] WallInMiddle =
        {
            "#######",
            "#.....#",
            "#.###.#",
            "#.....#",
            "#######",
        };

        /// <summary>The right side is sealed off completely: (5,2) cannot be reached from (1,2).</summary>
        public static readonly string[] SealedRoom =
        {
            "#######",
            "#..#..#",
            "#..#..#",
            "#..#..#",
            "#######",
        };

        /// <summary>A compact warehouse with every station type, used for full simulation tests.</summary>
        public static readonly string[] MiniWarehouse =
        {
            "############",
            "#C.C..PPPP.#",
            "#..........#",
            "#..SSSS....#",
            "#..........#",
            "#..SSSS....#",
            "#..........#",
            "#..D....D..#",
            "############",
        };

        public static ShiftConfig QuietConfig(int robots = 2, int seed = 1)
        {
            var c = ShiftConfig.ForDifficulty(Difficulty.Normal, seed);
            c.RobotCount = robots;
            // No automatic orders: tests inject the orders they need.
            c.FirstOrderDelay = 100000f;
            c.ShiftDuration = 300f;
            return c;
        }

        public static ShiftSimulation MiniSim(int robots = 2, SchedulingStrategy strategy = SchedulingStrategy.PriorityDistance, int seed = 1)
        {
            return new ShiftSimulation(QuietConfig(robots, seed), strategy, MiniWarehouse);
        }

        /// <summary>Advances the simulation until the condition holds or the time limit passes.</summary>
        public static bool RunUntil(ShiftSimulation sim, System.Func<bool> condition, float maxSeconds)
        {
            float end = sim.Time + maxSeconds;
            while (sim.Time < end && !sim.IsFinished)
            {
                if (condition()) return true;
                sim.Step(ShiftSimulation.FixedStep);
            }
            return condition();
        }
    }
}
