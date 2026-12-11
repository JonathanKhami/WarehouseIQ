using System;

namespace WarehouseIQ.Tools
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "benchmark";
            if (mode == "benchmark")
            {
                int trials = args.Length > 1 ? int.Parse(args[1]) : 20;
                string outDir = args.Length > 2 ? args[2] : "Performance_Data";
                Benchmark.Run(trials, outDir);
                return 0;
            }
            if (mode == "stress")
            {
                int seeds = args.Length > 1 ? int.Parse(args[1]) : 40;
                return StressTest.Run(seeds) ? 0 : 1;
            }
            Console.WriteLine("Usage: benchmark [trials] [outDir] | stress [seeds]");
            return 2;
        }
    }
}
