using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestFramework;

/// <summary>
/// Comprehensive performance measurement utilities for testing
/// </summary>
public class PerformanceMeasurement : IDisposable
{
    private readonly ILogger<PerformanceMeasurement>? _logger;
    private readonly List<PerformanceSnapshot> _snapshots = new();
    private readonly Stopwatch _stopwatch = new();
    private readonly Process _process;
    private bool _disposed;

    public PerformanceMeasurement(ILogger<PerformanceMeasurement>? logger = null)
    {
        _logger = logger;
        _process = Process.GetCurrentProcess();
    }

    /// <summary>
    /// Start measuring performance
    /// </summary>
    public void Start()
    {
        _stopwatch.Restart();
        _process.Refresh();
        TakeSnapshot("Start");
        _logger?.LogDebug("Performance measurement started");
    }

    /// <summary>
    /// Take a performance snapshot
    /// </summary>
    public PerformanceSnapshot TakeSnapshot(string? label = null)
    {
        _process.Refresh();
        var snapshot = new PerformanceSnapshot
        {
            Timestamp = DateTime.UtcNow,
            ElapsedMilliseconds = _stopwatch.ElapsedMilliseconds,
            WorkingSet64 = _process.WorkingSet64,
            PrivateMemorySize64 = _process.PrivateMemorySize64,
            VirtualMemorySize64 = _process.VirtualMemorySize64,
            ThreadCount = _process.Threads.Count,
            HandleCount = _process.HandleCount,
            GCMemory = GetGCMemoryInfo(),
            Label = label ?? $"Snapshot {_snapshots.Count + 1}"
        };

        _snapshots.Add(snapshot);
        _logger?.LogTrace("Performance snapshot taken: {Label} - {ElapsedMs}ms, {MemoryMB}MB",
            snapshot.Label, snapshot.ElapsedMilliseconds, snapshot.WorkingSet64 / 1024 / 1024);

        return snapshot;
    }

    /// <summary>
    /// Measure the execution time of an action
    /// </summary>
    public async Task<PerformanceResult> MeasureAsync(Func<Task> action, string? operationName = null)
    {
        var name = operationName ?? "Operation";
        _logger?.LogDebug("Starting performance measurement for {Operation}", name);

        var startSnapshot = TakeSnapshot($"{name} - Start");
        var startTime = DateTime.UtcNow;
        PerformanceResult result;
        bool success = false;

        try
        {
            await action();
            success = true;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Exception during performance measurement for {Operation}", name);
            throw;
        }
        finally
        {
            var endSnapshot = TakeSnapshot($"{name} - End");
            var endTime = DateTime.UtcNow;

            result = new PerformanceResult
            {
                OperationName = name,
                StartTime = startTime,
                EndTime = endTime,
                Duration = endTime - startTime,
                StartSnapshot = startSnapshot,
                EndSnapshot = endSnapshot,
                MemoryDelta = endSnapshot.WorkingSet64 - startSnapshot.WorkingSet64,
                Success = success
            };

            _logger?.LogInformation("Performance measurement completed for {Operation}: {DurationMs}ms, MemoryDelta: {MemoryDeltaMB}MB",
                name, result.Duration.TotalMilliseconds, result.MemoryDelta / 1024 / 1024);
        }

        return result;
    }

    /// <summary>
    /// Measure the execution time of a synchronous action
    /// </summary>
    public PerformanceResult Measure(Action action, string? operationName = null)
    {
        return MeasureAsync(() =>
        {
            action();
            return Task.CompletedTask;
        }, operationName).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Measure multiple iterations of an action
    /// </summary>
    public async Task<PerformanceBenchmark> BenchmarkAsync(Func<Task> action, int iterations, string? operationName = null)
    {
        var name = operationName ?? "Benchmark";
        _logger?.LogInformation("Starting benchmark for {Operation} with {Iterations} iterations", name, iterations);

        var benchmark = new PerformanceBenchmark
        {
            OperationName = name,
            Iterations = iterations,
            StartTime = DateTime.UtcNow
        };

        var results = new List<PerformanceResult>();

        // Warm-up
        try
        {
            await action();
            _logger?.LogDebug("Warm-up completed for {Operation}", name);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Warm-up failed for {Operation}", name);
        }

        // Benchmark iterations
        for (int i = 0; i < iterations; i++)
        {
            try
            {
                var result = await MeasureAsync(action, $"{name} - Iteration {i + 1}");
                results.Add(result);

                // Small delay between iterations to allow for stabilization
                await Task.Delay(10);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Benchmark iteration {Iteration} failed for {Operation}", i + 1, name);
                benchmark.FailedIterations++;
            }
        }

        benchmark.EndTime = DateTime.UtcNow;
        benchmark.Results = results;
        benchmark.CalculateStatistics();

        _logger?.LogInformation("Benchmark completed for {Operation}: Avg {AvgMs}ms, Min {MinMs}ms, Max {MaxMs}ms",
            name, benchmark.AverageDuration.TotalMilliseconds, benchmark.MinDuration.TotalMilliseconds, benchmark.MaxDuration.TotalMilliseconds);

        return benchmark;
    }

    /// <summary>
    /// Measure memory usage over time
    /// </summary>
    public async Task<MemoryProfile> ProfileMemoryAsync(Func<Task> action, TimeSpan samplingInterval, string? operationName = null)
    {
        var name = operationName ?? "Memory Profile";
        _logger?.LogInformation("Starting memory profiling for {Operation}", name);

        var profile = new MemoryProfile
        {
            OperationName = name,
            StartTime = DateTime.UtcNow,
            SamplingInterval = samplingInterval
        };

        using var cts = new CancellationTokenSource();
        var profilingTask = Task.Run(async () =>
        {
            while (!cts.Token.IsCancellationRequested)
            {
                var snapshot = TakeSnapshot();
                profile.Snapshots.Add(snapshot);
                await Task.Delay(samplingInterval, cts.Token);
            }
        }, cts.Token);

        try
        {
            await action();
        }
        finally
        {
            cts.Cancel();
            try
            {
                await profilingTask;
            }
            catch (OperationCanceledException)
            {
                // Expected
            }
            profile.EndTime = DateTime.UtcNow;
            profile.CalculateStatistics();
        }

        _logger?.LogInformation("Memory profiling completed for {Operation}: Peak {PeakMB}MB, Average {AvgMB}MB",
            name, profile.PeakMemory / 1024 / 1024, profile.AverageMemory / 1024 / 1024);

        return profile;
    }

    /// <summary>
    /// Get current GC memory information
    /// </summary>
    private GCMemoryInfo GetGCMemoryInfo()
    {
        return GC.GetGCMemoryInfo();
    }

    /// <summary>
    /// Get all performance snapshots
    /// </summary>
    public IReadOnlyList<PerformanceSnapshot> GetSnapshots() => _snapshots.AsReadOnly();

    /// <summary>
    /// Generate performance report
    /// </summary>
    public PerformanceReport GenerateReport()
    {
        return new PerformanceReport
        {
            Snapshots = _snapshots,
            GeneratedAt = DateTime.UtcNow,
            ProcessName = _process.ProcessName,
            ProcessId = _process.Id
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _stopwatch?.Stop();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// A snapshot of performance metrics at a specific point in time
/// </summary>
public class PerformanceSnapshot
{
    public DateTime Timestamp { get; set; }
    public long ElapsedMilliseconds { get; set; }
    public long WorkingSet64 { get; set; }
    public long PrivateMemorySize64 { get; set; }
    public long VirtualMemorySize64 { get; set; }
    public int ThreadCount { get; set; }
    public int HandleCount { get; set; }
    public GCMemoryInfo GCMemory { get; set; }
    public string Label { get; set; } = string.Empty;

    // Computed memory properties for MemoryLeakDetector
    public long ManagedMemory => GCMemory.TotalAvailableMemoryBytes;
    public long UnmanagedMemory => WorkingSet64 - ManagedMemory;
    public long TotalMemory => WorkingSet64;
}

/// <summary>
/// Result of a single performance measurement
/// </summary>
public class PerformanceResult
{
    public string OperationName { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public PerformanceSnapshot StartSnapshot { get; set; } = null!;
    public PerformanceSnapshot EndSnapshot { get; set; } = null!;
    public long MemoryDelta { get; set; }
    public bool Success { get; set; }
}

/// <summary>
/// Result of multiple benchmark iterations
/// </summary>
public class PerformanceBenchmark
{
    public string OperationName { get; set; } = string.Empty;
    public int Iterations { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public List<PerformanceResult> Results { get; set; } = new();
    public int FailedIterations { get; set; }

    // Statistics
    public TimeSpan AverageDuration { get; private set; }
    public TimeSpan MinDuration { get; private set; }
    public TimeSpan MaxDuration { get; set; }
    public TimeSpan StdDeviation { get; private set; }
    public long AverageMemoryDelta { get; private set; }
    public long PeakMemoryDelta { get; private set; }

    public void CalculateStatistics()
    {
        if (Results.Count == 0) return;

        var durations = new List<double>();
        var memoryDeltas = new List<long>();

        foreach (var result in Results)
        {
            durations.Add(result.Duration.TotalMilliseconds);
            memoryDeltas.Add(result.MemoryDelta);
        }

        AverageDuration = TimeSpan.FromMilliseconds(durations.Average());
        MinDuration = TimeSpan.FromMilliseconds(durations.Min());
        MaxDuration = TimeSpan.FromMilliseconds(durations.Max());
        AverageMemoryDelta = (long)memoryDeltas.Average();
        PeakMemoryDelta = memoryDeltas.Max();

        // Calculate standard deviation
        var variance = durations.Sum(d => Math.Pow(d - AverageDuration.TotalMilliseconds, 2)) / durations.Count;
        StdDeviation = TimeSpan.FromMilliseconds(Math.Sqrt(variance));
    }
}

/// <summary>
/// Memory usage profile over time
/// </summary>
public class MemoryProfile
{
    public string OperationName { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan SamplingInterval { get; set; }
    public List<PerformanceSnapshot> Snapshots { get; set; } = new();

    // Statistics
    public long AverageMemory { get; private set; }
    public long PeakMemory { get; private set; }
    public long MemoryGrowth { get; private set; }
    public double MemoryGrowthRate { get; private set; }

    public void CalculateStatistics()
    {
        if (Snapshots.Count == 0) return;

        var memoryValues = Snapshots.Select(s => s.WorkingSet64).ToList();
        AverageMemory = (long)memoryValues.Average();
        PeakMemory = memoryValues.Max();

        if (Snapshots.Count > 1)
        {
            var firstMemory = Snapshots.First().WorkingSet64;
            var lastMemory = Snapshots.Last().WorkingSet64;
            MemoryGrowth = lastMemory - firstMemory;

            var duration = (EndTime - StartTime).TotalSeconds;
            if (duration > 0)
                MemoryGrowthRate = MemoryGrowth / duration;
        }
    }
}

/// <summary>
/// Complete performance report
/// </summary>
public class PerformanceReport
{
    public DateTime GeneratedAt { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public int ProcessId { get; set; }
    public List<PerformanceSnapshot> Snapshots { get; set; } = new();

    public override string ToString()
    {
        return $"Performance Report for {ProcessName} (PID: {ProcessId}) - {Snapshots.Count} snapshots";
    }
}