using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestFramework;

/// <summary>
/// Advanced memory leak detection and analysis for testing
/// </summary>
public class MemoryLeakDetector : IDisposable
{
    private readonly ILogger<MemoryLeakDetector> _logger;
    private readonly List<MemorySnapshot> _snapshots = new();
    private readonly Timer _snapshotTimer;
    private readonly object _lock = new();
    private bool _disposed;
    private bool _isCollecting;

    public MemoryLeakDetector(ILogger<MemoryLeakDetector>? logger = null)
    {
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<MemoryLeakDetector>.Instance;
        _snapshotTimer = new Timer(TakeSnapshotCallback, null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>
    /// Start monitoring memory usage
    /// </summary>
    public void StartMonitoring(TimeSpan interval)
    {
        if (_isCollecting)
        {
            _logger.LogWarning("Memory monitoring already started");
            return;
        }

        _isCollecting = true;
        _snapshotTimer.Change(TimeSpan.Zero, interval);
        _logger.LogInformation("Started memory monitoring with interval {Interval}ms", interval.TotalMilliseconds);
    }

    /// <summary>
    /// Stop monitoring memory usage
    /// </summary>
    public void StopMonitoring()
    {
        if (!_isCollecting)
        {
            _logger.LogWarning("Memory monitoring not started");
            return;
        }

        _isCollecting = false;
        _snapshotTimer.Change(Timeout.Infinite, Timeout.Infinite);
        _logger.LogInformation("Stopped memory monitoring");
    }

    /// <summary>
    /// Take a manual memory snapshot
    /// </summary>
    public MemorySnapshot TakeSnapshot(string? label = null)
    {
        var snapshot = CaptureMemorySnapshot(label);
        lock (_lock)
        {
            _snapshots.Add(snapshot);
        }
        return snapshot;
    }

    /// <summary>
    /// Run a memory leak test on the specified action
    /// </summary>
    public async Task<MemoryLeakTestResult> TestForLeaksAsync(
        Func<Task> action,
        int iterations = 10,
        TimeSpan? iterationDelay = null,
        string? testName = null)
    {
        var testResult = new MemoryLeakTestResult
        {
            TestName = testName ?? "Memory Leak Test",
            Iterations = iterations,
            StartTime = DateTime.UtcNow
        };

        _logger.LogInformation("Starting memory leak test '{TestName}' with {Iterations} iterations",
            testResult.TestName, iterations);

        var delay = iterationDelay ?? TimeSpan.FromMilliseconds(100);

        // Take initial snapshot
        var initialSnapshot = TakeSnapshot("Initial");

        try
        {
            for (int i = 0; i < iterations; i++)
            {
                // Take snapshot before iteration
                var beforeSnapshot = TakeSnapshot($"Iteration {i + 1} - Before");

                // Force garbage collection
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                // Run the action
                await action();

                // Take snapshot after iteration
                var afterSnapshot = TakeSnapshot($"Iteration {i + 1} - After");

                // Force garbage collection again
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                // Take final snapshot for this iteration
                var finalSnapshot = TakeSnapshot($"Iteration {i + 1} - Final");

                testResult.IterationResults.Add(new MemoryLeakIterationResult
                {
                    Iteration = i + 1,
                    BeforeSnapshot = beforeSnapshot,
                    AfterSnapshot = afterSnapshot,
                    FinalSnapshot = finalSnapshot,
                    MemoryDelta = finalSnapshot.TotalMemory - beforeSnapshot.TotalMemory
                });

                // Delay between iterations
                if (i < iterations - 1)
                {
                    await Task.Delay(delay);
                }
            }

            // Take final snapshot after all iterations
            var endSnapshot = TakeSnapshot("Final");

            testResult.EndTime = DateTime.UtcNow;
            testResult.InitialSnapshot = initialSnapshot;
            testResult.FinalSnapshot = endSnapshot;
            testResult.TotalMemoryDelta = endSnapshot.TotalMemory - initialSnapshot.TotalMemory;
            testResult.HasLeaks = DetectLeaks(testResult);

            _logger.LogInformation("Memory leak test '{TestName}' completed. Memory delta: {DeltaMB}MB, Leaks detected: {HasLeaks}",
                testResult.TestName, testResult.TotalMemoryDelta / 1024 / 1024, testResult.HasLeaks);
        }
        catch (Exception ex)
        {
            testResult.Exception = ex;
            _logger.LogError(ex, "Memory leak test '{TestName}' failed", testResult.TestName);
        }

        return testResult;
    }

    /// <summary>
    /// Analyze memory usage patterns and potential leaks
    /// </summary>
    public MemoryAnalysisResult AnalyzeMemoryUsage()
    {
        lock (_lock)
        {
            if (_snapshots.Count < 2)
            {
                return new MemoryAnalysisResult
                {
                    HasEnoughData = false,
                    Message = "Need at least 2 memory snapshots for analysis"
                };
            }

            var analysis = new MemoryAnalysisResult
            {
                StartTime = _snapshots.First().Timestamp,
                EndTime = _snapshots.Last().Timestamp,
                SnapshotCount = _snapshots.Count,
                HasEnoughData = true
            };

            var managedMemory = _snapshots.Select(s => s.ManagedMemory).ToList();
            var unmanagedMemory = _snapshots.Select(s => s.UnmanagedMemory).ToList();
            var totalMemory = _snapshots.Select(s => s.TotalMemory).ToList();

            analysis.InitialManagedMemory = managedMemory.First();
            analysis.FinalManagedMemory = managedMemory.Last();
            analysis.ManagedMemoryDelta = analysis.FinalManagedMemory - analysis.InitialManagedMemory;

            analysis.InitialUnmanagedMemory = unmanagedMemory.First();
            analysis.FinalUnmanagedMemory = unmanagedMemory.Last();
            analysis.UnmanagedMemoryDelta = analysis.FinalUnmanagedMemory - analysis.InitialUnmanagedMemory;

            analysis.InitialTotalMemory = totalMemory.First();
            analysis.FinalTotalMemory = totalMemory.Last();
            analysis.TotalMemoryDelta = analysis.FinalTotalMemory - analysis.InitialTotalMemory;

            // Calculate memory growth rate
            var duration = analysis.EndTime - analysis.StartTime;
            if (duration.TotalSeconds > 0)
            {
                analysis.MemoryGrowthRatePerSecond = analysis.TotalMemoryDelta / duration.TotalSeconds;
            }

            // Detect memory growth patterns
            analysis.HasMemoryGrowth = analysis.TotalMemoryDelta > 0;
            analysis.HasSignificantGrowth = analysis.TotalMemoryDelta > 10 * 1024 * 1024; // 10MB threshold

            // Check for memory leaks
            analysis.HasMemoryLeaks = DetectMemoryLeaks(managedMemory, unmanagedMemory);

            // Find peak memory usage
            analysis.PeakTotalMemory = totalMemory.Max();
            analysis.PeakManagedMemory = managedMemory.Max();
            analysis.PeakUnmanagedMemory = unmanagedMemory.Max();

            // Calculate average memory usage
            analysis.AverageTotalMemory = (long)totalMemory.Average();
            analysis.AverageManagedMemory = (long)managedMemory.Average();
            analysis.AverageUnmanagedMemory = (long)unmanagedMemory.Average();

            return analysis;
        }
    }

    /// <summary>
    /// Get all memory snapshots
    /// </summary>
    public IReadOnlyList<MemorySnapshot> GetSnapshots()
    {
        lock (_lock)
        {
            return _snapshots.ToList().AsReadOnly();
        }
    }

    /// <summary>
    /// Clear all memory snapshots
    /// </summary>
    public void ClearSnapshots()
    {
        lock (_lock)
        {
            _snapshots.Clear();
        }
        _logger.LogDebug("Cleared all memory snapshots");
    }

    /// <summary>
    /// Generate memory usage report
    /// </summary>
    public MemoryLeakReport GenerateReport()
    {
        var analysis = AnalyzeMemoryUsage();
        var report = new MemoryLeakReport
        {
            GeneratedAt = DateTime.UtcNow,
            Analysis = analysis,
            Snapshots = GetSnapshots().ToList()
        };

        return report;
    }

    private void TakeSnapshotCallback(object? state)
    {
        if (!_isCollecting) return;

        try
        {
            TakeSnapshot("Auto");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to take automatic memory snapshot");
        }
    }

    private MemorySnapshot CaptureMemorySnapshot(string? label)
    {
        var process = Process.GetCurrentProcess();
        process.Refresh();

        var gcInfo = GC.GetGCMemoryInfo();

        var snapshot = new MemorySnapshot
        {
            Timestamp = DateTime.UtcNow,
            Label = label ?? "Snapshot",
            ProcessId = process.Id,
            ProcessName = process.ProcessName,

            // Managed memory
            ManagedMemory = gcInfo.TotalAvailableMemoryBytes - (gcInfo.GenerationInfo[0].SizeAfterBytes + gcInfo.GenerationInfo[1].SizeAfterBytes + gcInfo.GenerationInfo[2].SizeAfterBytes + gcInfo.GenerationInfo[3].SizeAfterBytes),
            Gen0Memory = gcInfo.GenerationInfo[0].SizeAfterBytes,
            Gen1Memory = gcInfo.GenerationInfo[1].SizeAfterBytes,
            Gen2Memory = gcInfo.GenerationInfo[2].SizeAfterBytes,
            LohMemory = gcInfo.GenerationInfo[3].SizeAfterBytes,

            // Unmanaged memory
            WorkingSetMemory = process.WorkingSet64,
            PrivateMemory = process.PrivateMemorySize64,
            VirtualMemory = process.VirtualMemorySize64,
            UnmanagedMemory = process.WorkingSet64 - (gcInfo.GenerationInfo[0].SizeAfterBytes + gcInfo.GenerationInfo[1].SizeAfterBytes + gcInfo.GenerationInfo[2].SizeAfterBytes + gcInfo.GenerationInfo[3].SizeAfterBytes),

            // Other metrics - these properties don't exist in GCMemoryInfo, using defaults
            GCHandleCount = 0,
            PinnedObjectCount = 0,
            ThreadCount = process.Threads.Count,
            HandleCount = process.HandleCount
        };

        snapshot.TotalMemory = snapshot.ManagedMemory + snapshot.WorkingSetMemory;

        return snapshot;
    }

    private bool DetectLeaks(MemoryLeakTestResult testResult)
    {
        if (testResult.IterationResults.Count < 3)
            return false;

        // Check for consistent memory growth across iterations
        var memoryDeltas = testResult.IterationResults.Select(r => r.MemoryDelta).ToList();
        var positiveDeltas = memoryDeltas.Count(d => d > 0);
        var significantDeltas = memoryDeltas.Count(d => d > 1024 * 1024); // 1MB threshold

        // If more than 70% of iterations show memory growth, consider it a leak
        var growthRatio = (double)positiveDeltas / memoryDeltas.Count;
        var significantGrowthRatio = (double)significantDeltas / memoryDeltas.Count;

        return growthRatio > 0.7 || significantGrowthRatio > 0.3;
    }

    private bool DetectMemoryLeaks(List<long> managedMemory, List<long> unmanagedMemory)
    {
        if (managedMemory.Count < 5) return false;

        // Simple leak detection: check if memory consistently grows
        var managedGrowth = CalculateGrowthTrend(managedMemory);
        var unmanagedGrowth = CalculateGrowthTrend(unmanagedMemory);

        return managedGrowth > 0.5 || unmanagedGrowth > 0.5;
    }

    private double CalculateGrowthTrend(List<long> values)
    {
        if (values.Count < 2) return 0;

        // Simple linear regression to detect growth trend
        var n = values.Count;
        var sumX = 0.0;
        var sumY = 0.0;
        var sumXY = 0.0;
        var sumX2 = 0.0;

        for (int i = 0; i < n; i++)
        {
            sumX += i;
            sumY += values[i];
            sumXY += i * values[i];
            sumX2 += i * i;
        }

        var slope = (n * sumXY - sumX * sumY) / (n * sumX2 - sumX * sumX);
        var average = sumY / n;

        // Return slope relative to average value
        return average > 0 ? slope / average : 0;
    }

    public void Dispose()
    {
        if (_disposed) return;

        StopMonitoring();
        _snapshotTimer?.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// Memory snapshot containing various memory metrics
/// </summary>
public class MemorySnapshot
{
    public DateTime Timestamp { get; set; }
    public string Label { get; set; } = string.Empty;
    public int ProcessId { get; set; }
    public string ProcessName { get; set; } = string.Empty;

    // Managed memory
    public long ManagedMemory { get; set; }
    public long Gen0Memory { get; set; }
    public long Gen1Memory { get; set; }
    public long Gen2Memory { get; set; }
    public long LohMemory { get; set; }

    // Unmanaged memory
    public long WorkingSetMemory { get; set; }
    public long PrivateMemory { get; set; }
    public long VirtualMemory { get; set; }
    public long UnmanagedMemory { get; set; }

    // Total
    public long TotalMemory { get; set; }

    // Other metrics
    public int GCHandleCount { get; set; }
    public int PinnedObjectCount { get; set; }
    public int ThreadCount { get; set; }
    public int HandleCount { get; set; }
}

/// <summary>
/// Result of a memory leak test
/// </summary>
public class MemoryLeakTestResult
{
    public string TestName { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration => EndTime - StartTime;
    public int Iterations { get; set; }
    public List<MemoryLeakIterationResult> IterationResults { get; set; } = new();
    public MemorySnapshot InitialSnapshot { get; set; } = null!;
    public MemorySnapshot FinalSnapshot { get; set; } = null!;
    public long TotalMemoryDelta { get; set; }
    public bool HasLeaks { get; set; }
    public Exception? Exception { get; set; }
}

/// <summary>
/// Result of a single iteration in a memory leak test
/// </summary>
public class MemoryLeakIterationResult
{
    public int Iteration { get; set; }
    public MemorySnapshot BeforeSnapshot { get; set; } = null!;
    public MemorySnapshot AfterSnapshot { get; set; } = null!;
    public MemorySnapshot FinalSnapshot { get; set; } = null!;
    public long MemoryDelta { get; set; }
}

/// <summary>
/// Analysis of memory usage patterns
/// </summary>
public class MemoryAnalysisResult
{
    public bool HasEnoughData { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public int SnapshotCount { get; set; }

    // Managed memory
    public long InitialManagedMemory { get; set; }
    public long FinalManagedMemory { get; set; }
    public long ManagedMemoryDelta { get; set; }

    // Unmanaged memory
    public long InitialUnmanagedMemory { get; set; }
    public long FinalUnmanagedMemory { get; set; }
    public long UnmanagedMemoryDelta { get; set; }

    // Total memory
    public long InitialTotalMemory { get; set; }
    public long FinalTotalMemory { get; set; }
    public long TotalMemoryDelta { get; set; }
    public double MemoryGrowthRatePerSecond { get; set; }

    // Peaks and averages
    public long PeakTotalMemory { get; set; }
    public long PeakManagedMemory { get; set; }
    public long PeakUnmanagedMemory { get; set; }
    public long AverageTotalMemory { get; set; }
    public long AverageManagedMemory { get; set; }
    public long AverageUnmanagedMemory { get; set; }

    // Analysis flags
    public bool HasMemoryGrowth { get; set; }
    public bool HasSignificantGrowth { get; set; }
    public bool HasMemoryLeaks { get; set; }
}

/// <summary>
/// Complete memory leak detection report
/// </summary>
public class MemoryLeakReport
{
    public DateTime GeneratedAt { get; set; }
    public MemoryAnalysisResult Analysis { get; set; } = null!;
    public List<MemorySnapshot> Snapshots { get; set; } = new();

    public override string ToString()
    {
        return $"Memory Leak Report - Generated: {GeneratedAt:yyyy-MM-dd HH:mm:ss}, " +
               $"Snapshots: {Snapshots.Count}, " +
               $"Memory Delta: {Analysis.TotalMemoryDelta / 1024 / 1024:F1}MB, " +
               $"Leaks Detected: {Analysis.HasMemoryLeaks}";
    }
}