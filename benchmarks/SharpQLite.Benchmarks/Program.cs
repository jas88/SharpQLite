using BenchmarkDotNet.Running;
using SharpQLite.Benchmarks.Benchmarks;

namespace SharpQLite.Benchmarks;

/// <summary>
/// Entry point for SharpQLite benchmark suite.
/// </summary>
public class Program
{
    /// <summary>
    /// Main method - runs all benchmarks.
    /// </summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("SharpQLite Benchmark Suite");
            Console.WriteLine("===========================");
            Console.WriteLine();

            // Run all benchmarks by default
            if (args.Length == 0)
            {
                Console.WriteLine("Running all benchmarks...");
                return RunAllBenchmarks();
            }

            // Parse command line arguments to run specific benchmarks
            return RunSpecificBenchmarks(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Fatal error: {ex.Message}");
            Console.Error.WriteLine($"Stack trace: {ex.StackTrace}");
            return 1;
        }
    }

    /// <summary>
    /// Runs all benchmark classes.
    /// </summary>
    /// <returns>Exit code.</returns>
    private static int RunAllBenchmarks()
    {
        var switcher = new BenchmarkSwitcher(new[]
        {
            typeof(DatabaseBenchmarks),
            typeof(QueryBenchmarks),
            typeof(MemoryBenchmarks),
            typeof(InteropBenchmarks),
            typeof(TransactionBenchmarks)
        });

        return switcher.RunAll();
    }

    /// <summary>
    /// Runs specific benchmarks based on command line arguments.
    /// </summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>Exit code.</returns>
    private static int RunSpecificBenchmarks(string[] args)
    {
        var switcher = new BenchmarkSwitcher(new[]
        {
            typeof(DatabaseBenchmarks),
            typeof(QueryBenchmarks),
            typeof(MemoryBenchmarks),
            typeof(InteropBenchmarks),
            typeof(TransactionBenchmarks)
        });

        return switcher.Run(args);
    }
}