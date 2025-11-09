using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace SharpQLite.Memory;

/// <summary>
/// Provides comprehensive memory tracking and leak detection for SharpQLite allocators.
/// Tracks allocation patterns, detects memory leaks, and provides detailed diagnostics.
/// </summary>
public sealed class MemoryTracker : IDisposable
{
    private static readonly Lazy<MemoryTracker> Instance = new(() => new MemoryTracker());
    
    private readonly ConcurrentDictionary<long, AllocationRecord> _allocations;
    private readonly ConcurrentDictionary<int, AllocatorInfo> _allocators;
    private readonly ReaderWriterLockSlim _trackingLock;
    private readonly Timer _leakDetectionTimer;
    private readonly object _disposalLock = new();
    private bool _disposed;
    private long _nextAllocationId;
    private long _totalBytesAllocated;
    private long _totalBytesDeallocated;
    private long _peakMemoryUsage;

    /// <summary>
    /// Gets the global MemoryTracker instance.
    /// </summary>
    public static MemoryTracker Global => Instance.Value;

    /// <summary>
    /// Gets the current number of tracked allocations.
    /// </summary>
    public int ActiveAllocations => _allocations.Count;

    /// <summary>
    /// Gets the total bytes allocated since tracking started.
    /// </summary>
    public long TotalBytesAllocated => Volatile.Read(ref _totalBytesAllocated);

    /// <summary>
    /// Gets the total bytes deallocated since tracking started.
    /// </summary>
    public long TotalBytesDeallocated => Volatile.Read(ref _totalBytesDeallocated);

    /// <summary>
    /// Gets the current memory usage in bytes.
    /// </summary>
    public long CurrentMemoryUsage => TotalBytesAllocated - TotalBytesDeallocated;

    /// <summary>
    /// Gets the peak memory usage in bytes.
    /// </summary>
    public long PeakMemoryUsage => Volatile.Read(ref _peakMemoryUsage);

    /// <summary>
    /// Gets or sets whether leak detection is enabled.
    /// </summary>
    public bool LeakDetectionEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the leak detection interval.
    /// </summary>
    public TimeSpan LeakDetectionInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the allocation stack trace capture mode.
    /// </summary>
    public StackTraceCaptureMode StackTraceMode { get; set; } = StackTraceCaptureMode.OnDemand;

    /// <summary>
    /// Initializes a new instance of the MemoryTracker class.
    /// </summary>
    private MemoryTracker()
    {
        _allocations = new ConcurrentDictionary<long, AllocationRecord>();
        _allocators = new ConcurrentDictionary<int, AllocatorInfo>();
        _trackingLock = new ReaderWriterLockSlim();
        
        _leakDetectionTimer = new Timer(
            PerformLeakDetection,
            null,
            LeakDetectionInterval,
            LeakDetectionInterval);
    }

    /// <summary>
    /// Registers an allocator with the tracker.
    /// </summary>
    /// <param name="allocator">The allocator to register.</param>
    public void RegisterAllocator(IMemoryAllocator allocator)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        
        _allocators[allocator.Id] = new AllocatorInfo
        {
            Id = allocator.Id,
            Name = allocator.Name,
            RegisteredAt = DateTimeOffset.UtcNow,
            Allocator = WeakReference<IMemoryAllocator>.Create(allocator)
        };
    }

    /// <summary>
    /// Unregisters an allocator from the tracker.
    /// </summary>
    /// <param name="allocatorId">The ID of the allocator to unregister.</param>
    public void UnregisterAllocator(int allocatorId)
    {
        _allocators.TryRemove(allocatorId, out _);
    }

    /// <summary>
    /// Records a new allocation.
    /// </summary>
    /// <param name="allocatorId">The ID of the allocator that made the allocation.</param>
    /// <param name="size">The size of the allocation in bytes.</param>
    /// <param name="actualSize">The actual size allocated.</param>
    /// <param name="options">The allocation options used.</param>
    /// <param name="captureStackTrace">Whether to capture stack trace for this allocation.</param>
    /// <returns>The allocation ID for tracking.</returns>
    public long RecordAllocation(
        int allocatorId,
        int size,
        int actualSize,
        MemoryAllocationOptions options = MemoryAllocationOptions.None,
        bool captureStackTrace = false)
    {
        if (_disposed)
            return 0;

        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var now = DateTimeOffset.UtcNow;
        
        var record = new AllocationRecord
        {
            AllocationId = allocationId,
            AllocatorId = allocatorId,
            RequestedSize = size,
            ActualSize = actualSize,
            AllocatedAt = now,
            Options = options,
            ThreadId = Environment.CurrentManagedThreadId
        };

        // Capture stack trace if requested or if tracking mode requires it
        if (captureStackTrace || StackTraceMode == StackTraceCaptureMode.Always)
        {
            record.StackTrace = EnhancedStackTrace.Current();
        }

        _allocations[allocationId] = record;
        
        // Update statistics
        Interlocked.Add(ref _totalBytesAllocated, actualSize);
        UpdatePeakMemoryUsage();

        return allocationId;
    }

    /// <summary>
    /// Records the deallocation of a previously tracked allocation.
    /// </summary>
    /// <param name="allocationId">The ID of the allocation to record as deallocated.</param>
    /// <returns>True if the allocation was found and recorded as deallocated, false if not found.</returns>
    public bool RecordDeallocation(long allocationId)
    {
        if (_disposed || allocationId <= 0)
            return false;

        if (_allocations.TryRemove(allocationId, out var record))
        {
            record.DeallocatedAt = DateTimeOffset.UtcNow;
            
            // Update statistics
            Interlocked.Add(ref _totalBytesDeallocated, record.ActualSize);
            
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets detailed information about active allocations.
    /// </summary>
    /// <param name="allocatorId">Optional allocator ID to filter by.</param>
    /// <param name="minAge">Minimum age of allocations to include.</param>
    /// <param name="maxCount">Maximum number of allocations to return.</param>
    /// <returns>Array of active allocation records.</returns>
    public AllocationRecord[] GetActiveAllocations(
        int? allocatorId = null,
        TimeSpan? minAge = null,
        int maxCount = 1000)
    {
        if (_disposed)
            return Array.Empty<AllocationRecord>();

        var cutoff = minAge.HasValue ? DateTimeOffset.UtcNow - minAge.Value : DateTimeOffset.MinValue;
        
        _trackingLock.EnterReadLock();
        try
        {
            return _allocations.Values
                .Where(r => r.AllocatedAt >= cutoff && (!allocatorId.HasValue || r.AllocatorId == allocatorId.Value))
                .OrderByDescending(r => r.AllocatedAt)
                .Take(maxCount)
                .ToArray();
        }
        finally
        {
            _trackingLock.ExitReadLock();
        }
    }

    /// <summary>
    /// Gets allocation statistics for a specific allocator.
    /// </summary>
    /// <param name="allocatorId">The allocator ID to get statistics for.</param>
    /// <returns>Allocation statistics for the specified allocator.</returns>
    public AllocatorStatistics GetAllocatorStatistics(int allocatorId)
    {
        if (_disposed)
            return new AllocatorStatistics { AllocatorId = allocatorId };

        _trackingLock.EnterReadLock();
        try
        {
            var allocations = _allocations.Values.Where(r => r.AllocatorId == allocatorId).ToArray();
            
            return new AllocatorStatistics
            {
                AllocatorId = allocatorId,
                ActiveAllocations = allocations.Length,
                TotalAllocatedBytes = allocations.Sum(r => r.ActualSize),
                AverageAllocationSize = allocations.Length > 0 ? allocations.Average(r => r.ActualSize) : 0,
                OldestAllocation = allocations.Any() ? allocations.Min(r => r.AllocatedAt) : null,
                LargestAllocation = allocations.Any() ? allocations.OrderByDescending(r => r.ActualSize).First() : null
            };
        }
        finally
        {
            _trackingLock.ExitReadLock();
        }
    }

    /// <summary>
    /// Detects potential memory leaks by analyzing long-lived allocations.
    /// </summary>
    /// <param name="maxAge">Maximum age before considering an allocation a potential leak.</param>
    /// <returns>Array of potential leak records.</returns>
    public LeakRecord[] DetectPotentialLeaks(TimeSpan maxAge)
    {
        if (_disposed)
            return Array.Empty<LeakRecord>();

        var cutoff = DateTimeOffset.UtcNow - maxAge;
        
        _trackingLock.EnterReadLock();
        try
        {
            return _allocations.Values
                .Where(r => r.AllocatedAt < cutoff)
                .Select(r => new LeakRecord
                {
                    AllocationId = r.AllocationId,
                    AllocatorId = r.AllocatorId,
                    Size = r.ActualSize,
                    Age = DateTimeOffset.UtcNow - r.AllocatedAt,
                    StackTrace = r.StackTrace?.ToString(),
                    ThreadId = r.ThreadId
                })
                .OrderByDescending(r => r.Age)
                .ThenByDescending(r => r.Size)
                .ToArray();
        }
        finally
        {
            _trackingLock.ExitReadLock();
        }
    }

    /// <summary>
    /// Forces immediate leak detection and reporting.
    /// </summary>
    /// <param name="maxAge">Maximum age before considering an allocation a leak.</param>
    /// <param name="reportToDebug">Whether to output results to debug.</param>
    /// <returns>The detected leak records.</returns>
    public LeakRecord[] ForceLeakDetection(TimeSpan? maxAge = null, bool reportToDebug = true)
    {
        var leaks = DetectPotentialLeaks(maxAge ?? TimeSpan.FromMinutes(10));
        
        if (reportToDebug && leaks.Length > 0)
        {
            Debug.WriteLine($"Memory leak detection found {leaks.Length} potential leaks:");
            
            foreach (var leak in leaks.Take(10)) // Limit output to first 10
            {
                Debug.WriteLine($"  Leak ID: {leak.AllocationId}, Size: {leak.Size}, Age: {leak.Age.TotalMinutes:F1}min, Thread: {leak.ThreadId}");
                if (!string.IsNullOrEmpty(leak.StackTrace))
                {
                    Debug.WriteLine($"    Stack Trace: {leak.StackTrace}");
                }
            }
            
            if (leaks.Length > 10)
            {
                Debug.WriteLine($"  ... and {leaks.Length - 10} more leaks");
            }
        }
        
        return leaks;
    }

    /// <summary>
    /// Generates a comprehensive memory report.
    /// </summary>
    /// <returns>Detailed memory usage report.</returns>
    public MemoryReport GenerateReport()
    {
        if (_disposed)
            return new MemoryReport();

        _trackingLock.EnterReadLock();
        try
        {
            var allocations = _allocations.Values.ToArray();
            var allocatorStats = _allocators.Keys
                .Select(GetAllocatorStatistics)
                .ToDictionary(s => s.AllocatorId, s => s);

            return new MemoryReport
            {
                GeneratedAt = DateTimeOffset.UtcNow,
                TotalActiveAllocations = allocations.Length,
                TotalAllocatedBytes = allocations.Sum(r => r.ActualSize),
                PeakMemoryUsage = PeakMemoryUsage,
                CurrentMemoryUsage = CurrentMemoryUsage,
                AllocatorStatistics = allocatorStats,
                AllocationSizeDistribution = GetSizeDistribution(allocations),
                AgeDistribution = GetAgeDistribution(allocations)
            };
        }
        finally
        {
            _trackingLock.ExitReadLock();
        }
    }

    /// <summary>
    /// Clears all tracking data and resets statistics.
    /// </summary>
    public void Reset()
    {
        _trackingLock.EnterWriteLock();
        try
        {
            _allocations.Clear();
            Interlocked.Exchange(ref _totalBytesAllocated, 0);
            Interlocked.Exchange(ref _totalBytesDeallocated, 0);
            Interlocked.Exchange(ref _peakMemoryUsage, 0);
            Interlocked.Exchange(ref _nextAllocationId, 0);
        }
        finally
        {
            _trackingLock.ExitWriteLock();
        }
    }

    private void UpdatePeakMemoryUsage()
    {
        var current = CurrentMemoryUsage;
        var peak = _peakMemoryUsage;
        while (current > peak && Interlocked.CompareExchange(ref _peakMemoryUsage, current, peak) != peak)
        {
            peak = _peakMemoryUsage;
        }
    }

    private void PerformLeakDetection(object? state)
    {
        if (!LeakDetectionEnabled || _disposed)
            return;

        try
        {
            ForceLeakDetection(LeakDetectionInterval.Multiply(2));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Memory tracker leak detection failed: {ex.Message}");
        }
    }

    private Dictionary<SizeCategory, int> GetSizeDistribution(AllocationRecord[] allocations)
    {
        return allocations
            .GroupBy(r => GetSizeCategory(r.ActualSize))
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private Dictionary<AgeCategory, int> GetAgeDistribution(AllocationRecord[] allocations)
    {
        var now = DateTimeOffset.UtcNow;
        return allocations
            .GroupBy(r => GetAgeCategory(now - r.AllocatedAt))
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private static SizeCategory GetSizeCategory(int size)
    {
        return size switch
        {
            < 64 => SizeCategory.Tiny,
            < 256 => SizeCategory.Small,
            < 1024 => SizeCategory.Medium,
            < 4096 => SizeCategory.Large,
            < 16384 => SizeCategory.VeryLarge,
            _ => SizeCategory.Huge
        };
    }

    private static AgeCategory GetAgeCategory(TimeSpan age)
    {
        return age.TotalSeconds switch
        {
            < 1 => AgeCategory.VeryNew,
            < 10 => AgeCategory.New,
            < 60 => AgeCategory.Recent,
            < 300 => AgeCategory.Old,
            < 3600 => AgeCategory.VeryOld,
            _ => AgeCategory.Ancient
        };
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_disposalLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            
            _leakDetectionTimer?.Dispose();
            _trackingLock?.Dispose();
            
            // Report any remaining allocations as potential leaks
            if (_allocations.Count > 0)
            {
                ForceLeakDetection(TimeSpan.Zero, true);
            }
            
            _allocations.Clear();
            _allocators.Clear();
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/// <summary>
/// Represents a tracked allocation record.
/// </summary>
public sealed class AllocationRecord
{
    /// <summary>
    /// Gets the unique allocation identifier.
    /// </summary>
    public long AllocationId { get; init; }

    /// <summary>
    /// Gets the ID of the allocator that made this allocation.
    /// </summary>
    public int AllocatorId { get; init; }

    /// <summary>
    /// Gets the requested allocation size.
    /// </summary>
    public int RequestedSize { get; init; }

    /// <summary>
    /// Gets the actual allocated size.
    /// </summary>
    public int ActualSize { get; init; }

    /// <summary>
    /// Gets when the allocation was made.
    /// </summary>
    public DateTimeOffset AllocatedAt { get; init; }

    /// <summary>
    /// Gets when the allocation was deallocated (if applicable).
    /// </summary>
    public DateTimeOffset? DeallocatedAt { get; set; }

    /// <summary>
    /// Gets the allocation options used.
    /// </summary>
    public MemoryAllocationOptions Options { get; init; }

    /// <summary>
    /// Gets the thread ID that made the allocation.
    /// </summary>
    public int ThreadId { get; init; }

    /// <summary>
    /// Gets the captured stack trace (if available).
    /// </summary>
    public EnhancedStackTrace? StackTrace { get; init; }

    /// <summary>
    /// Gets the age of this allocation.
    /// </summary>
    public TimeSpan Age => DeallocatedAt.HasValue ? DeallocatedAt.Value - AllocatedAt : DateTimeOffset.UtcNow - AllocatedAt;
}

/// <summary>
/// Provides enhanced stack trace capturing with better performance.
/// </summary>
public sealed class EnhancedStackTrace
{
    private readonly StackTrace _stackTrace;
    private readonly string? _cachedString;

    private EnhancedStackTrace(StackTrace stackTrace)
    {
        _stackTrace = stackTrace;
        _cachedString = FormatStackTrace(stackTrace);
    }

    /// <summary>
    /// Gets the current enhanced stack trace.
    /// </summary>
    public static EnhancedStackTrace? Current()
    {
        try
        {
            return new EnhancedStackTrace(new StackTrace(2, true)); // Skip 2 frames to get caller
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the string representation of the stack trace.
    /// </summary>
    public override string ToString() => _cachedString ?? string.Empty;

    private static string? FormatStackTrace(StackTrace stackTrace)
    {
        if (stackTrace.FrameCount == 0)
            return null;

        var sb = new StringBuilder();
        for (var i = 0; i < Math.Min(stackTrace.FrameCount, 10); i++) // Limit to 10 frames
        {
            var frame = stackTrace.GetFrame(i);
            if (frame?.GetMethod() == null) continue;

            var method = frame.GetMethod();
            var className = method?.DeclaringType?.Name ?? "Unknown";
            var methodName = method?.Name ?? "Unknown";
            
            sb.AppendLine($"  at {className}.{methodName}");
        }

        return sb.ToString();
    }
}

/// <summary>
/// Stack trace capture modes.
/// </summary>
public enum StackTraceCaptureMode
{
    /// <summary>
    /// Never capture stack traces.
    /// </summary>
    Never,
    
    /// <summary>
    /// Capture stack traces only when explicitly requested.
    /// </summary>
    OnDemand,
    
    /// <summary>
    /// Always capture stack traces for all allocations.
    /// </summary>
    Always
}

/// <summary>
/// Allocation size categories.
/// </summary>
public enum SizeCategory
{
    Tiny,
    Small,
    Medium,
    Large,
    VeryLarge,
    Huge
}

/// <summary>
/// Allocation age categories.
/// </summary>
public enum AgeCategory
{
    VeryNew,
    New,
    Recent,
    Old,
    VeryOld,
    Ancient
}

/// <summary>
/// Represents a potential memory leak.
/// </summary>
public sealed class LeakRecord
{
    /// <summary>
    /// Gets the allocation ID.
    /// </summary>
    public long AllocationId { get; init; }

    /// <summary>
    /// Gets the allocator ID.
    /// </summary>
    public int AllocatorId { get; init; }

    /// <summary>
    /// Gets the size of the leaked allocation.
    /// </summary>
    public int Size { get; init; }

    /// <summary>
    /// Gets the age of the leaked allocation.
    /// </summary>
    public TimeSpan Age { get; init; }

    /// <summary>
    /// Gets the stack trace at allocation time.
    /// </summary>
    public string? StackTrace { get; init; }

    /// <summary>
    /// Gets the thread ID that made the allocation.
    /// </summary>
    public int ThreadId { get; init; }
}

/// <summary>
/// Allocator information for tracking.
/// </summary>
internal sealed class AllocatorInfo
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required DateTimeOffset RegisteredAt { get; init; }
    public required WeakReference<IMemoryAllocator> Allocator { get; init; }
}

/// <summary>
/// Statistics for a specific allocator.
/// </summary>
public sealed class AllocatorStatistics
{
    /// <summary>
    /// Gets the allocator ID.
    /// </summary>
    public int AllocatorId { get; init; }

    /// <summary>
    /// Gets the number of active allocations.
    /// </summary>
    public int ActiveAllocations { get; init; }

    /// <summary>
    /// Gets the total allocated bytes.
    /// </summary>
    public long TotalAllocatedBytes { get; init; }

    /// <summary>
    /// Gets the average allocation size.
    /// </summary>
    public double AverageAllocationSize { get; init; }

    /// <summary>
    /// Gets the oldest allocation timestamp.
    /// </summary>
    public DateTimeOffset? OldestAllocation { get; init; }

    /// <summary>
    /// Gets the largest allocation record.
    /// </summary>
    public AllocationRecord? LargestAllocation { get; init; }
}

/// <summary>
/// Comprehensive memory usage report.
/// </summary>
public sealed class MemoryReport
{
    /// <summary>
    /// Gets when the report was generated.
    /// </summary>
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>
    /// Gets the total number of active allocations.
    /// </summary>
    public int TotalActiveAllocations { get; init; }

    /// <summary>
    /// Gets the total allocated bytes.
    /// </summary>
    public long TotalAllocatedBytes { get; init; }

    /// <summary>
    /// Gets the peak memory usage.
    /// </summary>
    public long PeakMemoryUsage { get; init; }

    /// <summary>
    /// Gets the current memory usage.
    /// </summary>
    public long CurrentMemoryUsage { get; init; }

    /// <summary>
    /// Gets per-allocator statistics.
    /// </summary>
    public Dictionary<int, AllocatorStatistics> AllocatorStatistics { get; init; } = new();

    /// <summary>
    /// Gets the allocation size distribution.
    /// </summary>
    public Dictionary<SizeCategory, int> AllocationSizeDistribution { get; init; } = new();

    /// <summary>
    /// Gets the allocation age distribution.
    /// </summary>
    public Dictionary<AgeCategory, int> AgeDistribution { get; init; } = new();
}