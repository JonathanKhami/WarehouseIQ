using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace WarehouseIQ.Tools
{
    /// <summary>Finds every [Test] method in this assembly via reflection, runs it, and prints a report.</summary>
    public static class ShimTestRunner
    {
        public static int Main(string[] args)
        {
            int passed = 0, failed = 0;
            var fixtures = Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => t.GetCustomAttribute<TestFixtureAttribute>() != null).OrderBy(t => t.Name);
            foreach (var fixture in fixtures)
            {
                Console.WriteLine(fixture.Name);
                foreach (var method in fixture.GetMethods().Where(m => m.GetCustomAttribute<TestAttribute>() != null).OrderBy(m => m.Name))
                {
                    var instance = Activator.CreateInstance(fixture);
                    foreach (var setup in fixture.GetMethods().Where(m => m.GetCustomAttribute<SetUpAttribute>() != null)) setup.Invoke(instance, null);
                    var start = DateTime.UtcNow;
                    try
                    {
                        method.Invoke(instance, null);
                        passed++;
                        Console.WriteLine($"  PASS  {method.Name} ({(DateTime.UtcNow - start).TotalMilliseconds:0} ms)");
                    }
                    catch (TargetInvocationException ex)
                    {
                        failed++;
                        Console.WriteLine($"  FAIL  {method.Name}: {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
                    }
                }
            }
            Console.WriteLine($"\nTotal: {passed + failed}  Passed: {passed}  Failed: {failed}");
            return failed == 0 ? 0 : 1;
        }
    }
}
