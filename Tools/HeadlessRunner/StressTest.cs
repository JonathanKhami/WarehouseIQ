using System;
using System.Collections.Generic;
using WarehouseIQ.Core;

namespace WarehouseIQ.Tools
{
    /// <summary>
    /// Multi-robot safety check. Runs many seeded shifts while randomly blocking lanes and
    /// sending robots to charge, and verifies on EVERY simulation step that:
    ///   - no two robots occupy or enter the same cell,
    ///   - no robot is ever inside a wall, shelf or pillar,
    ///   - no robot stays in the Waiting state continuously for longer than a limit (deadlock check).
    /// </summary>
    public static class StressTest
    {
        public const float MaxAllowedContinuousWait = 60f;

        public static bool Run(int seedsPerCombination)
        {
            int collisions = 0, wallViolations = 0, runs = 0; long steps = 0;
            float worstWait = 0f; string worstInfo = "none";
            foreach (Difficulty d in Enum.GetValues(typeof(Difficulty)))
            foreach (SchedulingStrategy s in Enum.GetValues(typeof(SchedulingStrategy)))
            for (int seed = 1; seed <= seedsPerCombination; seed++)
            {
                var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(d, seed), s);
                var rnd = new Random(seed * 31 + (int)d);
                var waiting = new Dictionary<int, float>();
                runs++;
                while (!sim.IsFinished)
                {
                    sim.Step(ShiftSimulation.FixedStep);
                    steps++;
                    if (seed % 3 == 0 && rnd.NextDouble() < 0.01)
                        sim.ToggleLaneBlock(new GridPosition(rnd.Next(sim.Grid.Width), rnd.Next(sim.Grid.Height)));
                    if (seed % 5 == 0 && rnd.NextDouble() < 0.005)
                        sim.SendRobotToCharge(rnd.Next(1, sim.Robots.Count + 1));

                    var occupied = new HashSet<GridPosition>();
                    foreach (var r in sim.Robots)
                    {
                        if (!occupied.Add(r.Cell)) collisions++;
                        if (r.IsMoving && !occupied.Add(r.NextCell)) collisions++;
                        if (!sim.Grid.GetNode(r.Cell).IsStaticallyWalkable) wallViolations++;
                        waiting.TryGetValue(r.Id, out float w);
                        w = r.State == RobotState.Waiting ? w + ShiftSimulation.FixedStep : 0f;
                        waiting[r.Id] = w;
                        if (w > worstWait)
                        {
                            worstWait = w;
                            worstInfo = d + "/" + s + "/seed " + seed + " " + r.Name + " at t=" + sim.Time.ToString("0") + "s (" + r.StatusDetail + ")";
                        }
                    }
                }
            }
            Console.WriteLine("Shifts simulated:            " + runs);
            Console.WriteLine("Simulation steps checked:    " + steps);
            Console.WriteLine("Same-cell collisions:        " + collisions);
            Console.WriteLine("Robots inside obstacles:     " + wallViolations);
            Console.WriteLine("Longest continuous wait:     " + worstWait.ToString("0.0") + " s  [" + worstInfo + "]");
            bool pass = collisions == 0 && wallViolations == 0 && worstWait <= MaxAllowedContinuousWait;
            Console.WriteLine(pass ? "STRESS TEST: PASS" : "STRESS TEST: FAIL");
            return pass;
        }
    }
}
