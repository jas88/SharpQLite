using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// Handles memory pressure detection and response for SharpQLite allocators.
/// Integrates with .NET garbage collection to optimize memory usage under pressure.
/// </summary>
public sealed class MemoryPressureHandler : IDisposable
{
    private static readonly Lazy<MemoryPressureHandler> Instance = new(() => new MemoryPressureHandler());
    
    private readonly ConcurrentDictionary<IMemoryAllocator, AllocatorRegistration> _registeredAllocators;
    private readonly Timer _monitoringTimer;
    private readonly object _disposalLock = new();
    private readonly object _gcLock = new();
    
    private long _totalAllocatedBytes;
    private long _peakMemoryUsage;
    private long _gcCount;
    private long _lastGcMemory;
    
    private MemoryPressureLevel _currentPressureLevel;
    private TimeSpan _monitoringInterval;
    private long _highMemoryThreshold;
    private long _criticalMemoryThreshold;
    private bool _disposed;
    private bool _gcRegistered;

    /// <summary>
    /// Gets the global MemoryPressureHandler instance.
    /// </summary>
    public static MemoryPressureHandler Global => Instance.Value;

    /// <summary>
    /// Gets the current memory pressure level.
    /// </summary>
    public MemoryPressureLevel CurrentPressureLevel => Volatile.Read(ref _currentPressureLevel);

    /// <summary>
    /// Gets the total allocated bytes across all registered allocators.
    /// </summary>
    public long TotalAllocatedBytes => Volatile.Read(ref _totalAllocatedBytes);

    /// <summary>
    /// Gets the peak memory usage recorded.
    /// </summary>
    public long PeakMemoryUsage => Volatile.Read(ref _peakMemoryUsage);

    /// <summary>
    /// Gets or sets the memory monitoring interval.
    /// </summary>
    public TimeSpan MonitoringInterval
    {
        get => _monitoringInterval;
        set
        {
            if (value <= TimeSpan.Zero)
                throw new ArgumentException("Monitoring interval must be positive", nameof(value));
            
            _monitoringInterval = value;
            RestartMonitoringTimer();
        }
    }

    /// <summary>
    /// Gets or sets the high memory threshold in bytes.
    /// </summary>
    public long HighMemoryThreshold
    {
        get => Volatile.Read(ref _highMemoryThreshold);
        set => Volatile.Write(ref _highMemoryThreshold, Math.Max(0, value));
    }

    /// <summary>
    /// Gets or sets the critical memory threshold in bytes.
    /// </summary>
    public long CriticalMemoryThreshold
    {
        get => Volatile.Read(ref _criticalMemoryThreshold);
        set => Volatile.Write(ref _criticalMemoryThreshold, Math.Max(0, value));
    }

    /// <summary>
    /// Gets the number of memory pressure events handled.
    /// </summary>
    public long PressureEventsHandled { get; private set; }

    /// <summary>
    /// Gets the number of garbage collections triggered.
    /// </summary>
    public long GcTriggeredCount { get; private set; }

    /// <summary>
    /// Initializes a new instance of the MemoryPressureHandler class.
    /// </summary>
    private MemoryPressureHandler()
    {
        _registeredAllocators = new ConcurrentDictionary<IMemoryAllocator, AllocatorRegistration>();
        _monitoringInterval = TimeSpan.FromSeconds(5);
        
        // Initialize thresholds based on available memory
        InitializeThresholds();
        
        // Start monitoring
        _monitoringTimer = new Timer(
            MonitorMemoryPressure,
            null,
            _monitoringInterval,
            _monitoringInterval);
        
        // Register for GC notifications
        RegisterForGcNotifications();
    }

    /// <summary>
    /// Registers an allocator for memory pressure monitoring.
    /// </summary>
    /// <param name="allocator">The allocator to register.</param>
    /// <param name="priority">The priority of this allocator for cleanup.</param>
    public void RegisterAllocator(IMemoryAllocator allocator, AllocatorPriority priority = AllocatorPriority.Normal)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        ThrowIfDisposed();

        _registeredAllocators[allocator] = new AllocatorRegistration
        {
            Allocator = allocator,
            Priority = priority,
            RegisteredAt = DateTimeOffset.UtcNow,
            LastCleanup = DateTimeOffset.MinValue,
            CleanupCount = 0
        };

        // Update initial memory usage
        UpdateMemoryUsage();
    }

    /// <summary>
    /// Unregisters an allocator from memory pressure monitoring.
    /// </summary>
    /// <param name="allocator">The allocator to unregister.</param>
    public void UnregisterAllocator(IMemoryAllocator allocator)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        ThrowIfDisposed();

        _registeredAllocators.TryRemove(allocator, out _);
    }

    /// <summary>
    /// Forces immediate memory pressure evaluation and response.
    /// </summary>
    /// <param name="aggressive">Whether to perform aggressive cleanup.</param>
    /// <returns>The detected memory pressure level.</returns>
    public MemoryPressureLevel ForceEvaluation(bool aggressive = false)
    {
        ThrowIfDisposed();
        
        var pressureLevel = EvaluateMemoryPressure();
        
        if (pressureLevel != MemoryPressureLevel.Normal || aggressive)
        {
            RespondToMemoryPressure(pressureLevel, aggressive);
        }
        
        return pressureLevel;
    }

    /// <summary>
    /// Gets detailed memory pressure statistics.
    /// </summary>
    /// <returns>Memory pressure statistics.</returns>
    public MemoryPressureStatistics GetStatistics()
    {
        ThrowIfDisposed();
        
        var currentMemory = GC.GetTotalMemory(false);
        var registeredAllocators = _registeredAllocators.Values.ToArray();
        
        return new MemoryPressureStatistics
        {
            CurrentPressureLevel = CurrentPressureLevel,
            TotalAllocatedBytes = TotalAllocatedBytes,
            PeakMemoryUsage = PeakMemoryUsage,
            CurrentManagedMemory = currentMemory,
            HighMemoryThreshold = HighMemoryThreshold,
            CriticalMemoryThreshold = CriticalMemoryThreshold,
            RegisteredAllocators = registeredAllocators.Length,
            PressureEventsHandled = PressureEventsHandled,
            GcTriggeredCount = GcTriggeredCount,
            LastEvaluation = DateTimeOffset.UtcNow,
            MonitoringInterval = MonitoringInterval
        };
    }

    /// <summary>
    /// Configures memory pressure handling parameters.
    /// </summary>
    /// <param name="highThreshold">High memory threshold in bytes.</param>
    /// <param name="criticalThreshold">Critical memory threshold in bytes.</param>
    /// <param name="monitoringInterval">Monitoring interval.</param>
    public void Configure(long? highThreshold = null, long? criticalThreshold = null, TimeSpan? monitoringInterval = null)
    {
        ThrowIfDisposed();
        
        if (highThreshold.HasValue)
            HighMemoryThreshold = highThreshold.Value;
        
        if (criticalThreshold.HasValue)
            CriticalMemoryThreshold = criticalThreshold.Value;
        
        if (monitoringInterval.HasValue)
            MonitoringInterval = monitoringInterval.Value;
    }

    /// <summary>
    /// Records an allocation to update memory usage tracking.
    /// </summary>
    /// <param name="size">The size of the allocation in bytes.</param>
    public void RecordAllocation(long size)
    {
        if (size <= 0 || _disposed)
            return;

        Interlocked.Add(ref _totalAllocatedBytes, size);
        UpdatePeakMemoryUsage();
    }

    /// <summary>
    /// Records a deallocation to update memory usage tracking.
    /// </summary>
    /// <param name="size">The size of the deallocation in bytes.</param>
    public void RecordDeallocation(long size)
    {
        if (size <= 0 || _disposed)
            return;

        Interlocked.Add(ref _totalAllocatedBytes, -size);
    }

    private void InitializeThresholds()
    {
        // Get available physical memory
        var gcMemory = GC.GetTotalMemory(false);
        var workingSet = Environment.WorkingSet;
        var totalMemory = Math.Max(gcMemory, workingSet);
        
        // Set thresholds based on available memory
        _highMemoryThreshold = totalMemory / 2;  // 50% of available memory
        _criticalMemoryThreshold = (totalMemory * 3) / 4; // 75% of available memory
    }

    private void MonitorMemoryPressure(object? state)
    {
        if (_disposed)
            return;

        try
        {
            var pressureLevel = EvaluateMemoryPressure();
            
            if (pressureLevel != MemoryPressureLevel.Normal)
            {
                RespondToMemoryPressure(pressureLevel, false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Memory pressure monitoring failed: {ex.Message}");
        }
    }

    private MemoryPressureLevel EvaluateMemoryPressure()
    {
        var currentManagedMemory = GC.GetTotalMemory(false);
        var totalMemory = TotalAllocatedBytes + currentManagedMemory;
        
        MemoryPressureLevel pressureLevel;
        
        if (totalMemory >= CriticalMemoryThreshold)
        {
            pressureLevel = MemoryPressureLevel.Critical;
        }
        else if (totalMemory >= HighMemoryThreshold)
        {
            pressureLevel = MemoryPressureLevel.High;
        }
        else if (GC.GetTotalMemory(false) > GC.GetTotalMemory(true) * 1.2)
        {
            pressureLevel = MemoryPressureLevel.Medium;
        }
        else
        {
            pressureLevel = MemoryPressureLevel.Normal;
        }

        Volatile.Write(ref _currentPressureLevel, pressureLevel);
        return pressureLevel;
    }

    private void RespondToMemoryPressure(MemoryPressureLevel pressureLevel, bool aggressive)
    {
        Interlocked.Increment(ref PressureEventsHandled);
        
        Debug.WriteLine($"Memory pressure detected: {pressureLevel} (Aggressive: {aggressive})");
        
        // Sort allocators by priority for cleanup
        var allocators = _registeredAllocators.Values
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.RegisteredAt)
            .ToArray();

        // Perform cleanup based on pressure level
        switch (pressureLevel)
        {
            case MemoryPressureLevel.Medium:
                PerformMediumCleanup(allocators, aggressive);
                break;
            
            case MemoryPressureLevel.High:
                PerformHighCleanup(allocators, aggressive);
                TriggerGarbageCollection(GC.MaxGeneration, GCCollectionMode.Optimized);
                break;
            
            case MemoryPressureLevel.Critical:
                PerformCriticalCleanup(allocators, aggressive);
                TriggerGarbageCollection(GC.MaxGeneration, GCCollectionMode.Forced);
                break;
        }

        // Update memory usage after cleanup
        UpdateMemoryUsage();
    }

    private void PerformMediumCleanup(AllocatorRegistration[] allocators, bool aggressive)
    {
        var cleanupPercentage = aggressive ? 0.5 : 0.3;
        
        foreach (var registration in allocators)
        {
            try
            {
                registration.Allocator.Trim();
                registration.CleanupCount++;
                registration.LastCleanup = DateTimeOffset.UtcNow;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to cleanup allocator {registration.Allocator.Name}: {ex.Message}");
            }
        }

        // Trim some managed memory
        if (aggressive)
        {
            TriggerGarbageCollection(0, GCCollectionMode.Optimized);
        }
    }

    private void PerformHighCleanup(AllocatorRegistration[] allocators, bool aggressive)
    {
        var cleanupPercentage = aggressive ? 0.75 : 0.5;
        
        foreach (var registration in allocators)
        {
            try
            {
                // Force aggressive cleanup
                registration.Allocator.Trim();
                
                // Clear caches if available
                if (registration.Allocator is ICacheCapable cacheCapable)
                {
                    cacheCapable.ClearCache(cleanupPercentage);
                }
                
                registration.CleanupCount++;
                registration.LastCleanup = DateTimeOffset.UtcNow;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to cleanup allocator {registration.Allocator.Name}: {ex.Message}");
            }
        }

        // More aggressive GC
        TriggerGarbageCollection(1, GCCollectionMode.Optimized);
    }

    private void PerformCriticalCleanup(AllocatorRegistration[] allocators, bool aggressive)
    {
        // Cleanup all allocators aggressively
        foreach (var registration in allocators)
        {
            try
            {
                // Force full cleanup
                registration.Allocator.Trim();
                
                // Clear all caches if available
                if (registration.Allocator is ICacheCapable cacheCapable)
                {
                    cacheCapable.ClearCache(1.0);
                }
                
                // Force disposal of temporary resources
                if (registration.Allocator is IDisposable disposable)
                {
                    // Note: We don't actually dispose here, just signal that it should clean up
                    // Disposing would break the allocator
                }
                
                registration.CleanupCount++;
                registration.LastCleanup = DateTimeOffset.UtcNow;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Critical cleanup failed for allocator {registration.Allocator.Name}: {ex.Message}");
            }
        }

        // Most aggressive GC
        TriggerGarbageCollection(0, GCCollectionMode.Forced);
        TriggerGarbageCollection(1, GCCollectionMode.Forced);
        TriggerGarbageCollection(GC.MaxGeneration, GCCollectionMode.Forced);
    }

    private void TriggerGarbageCollection(int generation, GCCollectionMode mode)
    {
        try
        {
            lock (_gcLock)
            {
                var beforeMemory = GC.GetTotalMemory(false);
                GC.Collect(generation, mode, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(generation, mode);
                
                var afterMemory = GC.GetTotalMemory(false);
                var freedMemory = beforeMemory - afterMemory;
                
                if (freedMemory > 0)
                {
                    Interlocked.Increment(ref _gcCount);
                    Interlocked.Add(ref _lastGcMemory, freedMemory);
                    Interlocked.Increment(ref GcTriggeredCount);
                    
                    Debug.WriteLine($"GC Collection triggered: Gen {generation}, Mode {mode}, Freed {freedMemory / 1024.0 / 1024.0:F1}MB");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to trigger garbage collection: {ex.Message}");
        }
    }

    private void UpdateMemoryUsage()
    {
        var currentUsage = TotalAllocatedBytes;
        UpdatePeakMemoryUsage();
    }

    private void UpdatePeakMemoryUsage()
    {
        var current = TotalAllocatedBytes;
        var peak = _peakMemoryUsage;
        while (current > peak && Interlocked.CompareExchange(ref _peakMemoryUsage, current, peak) != peak)
        {
            peak = _peakMemoryUsage;
        }
    }

    private void RegisterForGcNotifications()
    {
        try
        {
            // Register for memory pressure notifications
            GC.AddMemoryPressure(0); // This will enable memory pressure callbacks
            _gcRegistered = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to register for GC notifications: {ex.Message}");
        }
    }

    private void RestartMonitoringTimer()
    {
        try
        {
            _monitoringTimer.Change(_monitoringInterval, _monitoringInterval);
        }
        catch (ObjectDisposedException)
        {
            // Timer disposed, ignore
        }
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

            _monitoringTimer?.Dispose();
            _registeredAllocators.Clear();

            // Unregister from GC notifications
            if (_gcRegistered)
            {
                try
                {
                    GC.RemoveMemoryPressure(0);
                }
                catch
                {
                    // Ignore cleanup errors
                }
            }
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed class AllocatorRegistration
    {
        public required IMemoryAllocator Allocator { get; init; }
        public required AllocatorPriority Priority { get; init; }
        public required DateTimeOffset RegisteredAt { get; init; }
        public DateTimeOffset LastCleanup { get; set; }
        public long CleanupCount { get; set; }
    }
}

/// <summary>
/// Memory pressure levels for automated response.
/// </summary>
public enum MemoryPressureLevel
{
    /// <summary>
    /// Normal memory usage, no pressure detected.
    /// </summary>
    Normal,
    
    /// <summary>
    /// Medium memory pressure, consider light cleanup.
    /// </summary>
    Medium,
    
    /// <summary>
    /// High memory pressure, perform aggressive cleanup.
    /// </summary>
    High,
    
    /// <summary>
    /// Critical memory pressure, emergency cleanup required.
    /// </summary>
    Critical
}

/// <summary>
/// Allocator priority for cleanup order during memory pressure.
/// </summary>
public enum AllocatorPriority
{
    /// <summary>
    /// Low priority, cleaned up last.
    /// </summary>
    Low = 0,
    
    /// <summary>
    /// Normal priority, default cleanup order.
    /// </summary>
    Normal = 1,
    
    /// <summary>
    /// High priority, cleaned up early.
    /// </summary>
    High = 2,
    
    /// <summary>
    /// Critical priority, cleaned up first.
    /// </summary>
    Critical = 3
}

/// <summary>
/// Interface for allocators that support cache clearing capabilities.
/// </summary>
public interface ICacheCapable
{
    /// <summary>
    /// Clears the allocator's cache by the specified percentage.
    /// </summary>
    /// <param name="percentage">Percentage of cache to clear (0.0 to 1.0).</param>
    void ClearCache(double percentage);
}

/// <summary>
/// Memory pressure handler statistics.
/// </summary>
public sealed class MemoryPressureStatistics
{
    /// <summary>
    /// Gets the current memory pressure level.
    /// </summary>
    public MemoryPressureLevel CurrentPressureLevel { get; init; }

    /// <summary>
    /// Gets the total allocated bytes across all allocators.
    /// </summary>
    public long TotalAllocatedBytes { get; init; }

    /// <summary>
    /// Gets the peak memory usage recorded.
    /// </summary>
    public long PeakMemoryUsage { get; init; }

    /// <summary>
    /// Gets the current managed memory usage.
    /// </summary>
    public long CurrentManagedMemory { get; init; }

    /// <summary>
    /// Gets the high memory threshold.
    /// </summary>
    public long HighMemoryThreshold { get; init; }

    /// <summary>
    /// Gets the critical memory threshold.
    /// </summary>
    public long CriticalMemoryThreshold { get; init; }

    /// <summary>
    /// Gets the number of registered allocators.
    /// </summary>
    public int RegisteredAllocators { get; init; }

    /// <summary>
    /// Gets the number of pressure events handled.
    /// </summary>
    public long PressureEventsHandled { get; init; }

    /// <summary>
    /// Gets the number of garbage collections triggered.
    /// </summary>
    public long GcTriggeredCount { get; init; }

    /// <summary>
    /// Gets when the last evaluation was performed.
    /// </summary>
    public DateTimeOffset LastEvaluation { get; init; }

    /// <summary>
    /// Gets the monitoring interval.
    /// </summary>
    public TimeSpan MonitoringInterval { get; init; }

    /// <summary>
    /// Returns a string representation of the memory pressure statistics.
    /// </summary>
    public override string ToString()
    {
        return $"Memory Pressure: {CurrentPressureLevel}, " +
               $"Total: {TotalAllocatedBytes / 1024.0 / 1024.0:F1}MB, " +
               $"Managed: {CurrentManagedMemory / 1024.0 / 1024.0:F1}MB, " +
               $"Peak: {PeakMemoryUsage / 1024.0 / 1024.0:F1}MB, " +
               $"Events: {PressureEventsHandled}, GC: {GcTriggeredCount}";
    }
}

/// <summary>
/// Extension methods for MemoryPressureHandler integration with allocators.
/// </summary>
public static class MemoryPressureHandlerExtensions
{
    /// <summary>
    /// Registers an allocator with the global memory pressure handler.
    /// </summary>
    /// <param name="allocator">The allocator to register.</param>
    /// <param name="priority">The cleanup priority.</param>
    public static void RegisterWithPressureHandler(
        this IMemoryAllocator allocator,
        AllocatorPriority priority = AllocatorPriority.Normal)
    {
        MemoryPressureHandler.Global.RegisterAllocator(allocator, priority);
    }

    /// <summary>
    /// Unregisters an allocator from the global memory pressure handler.
    /// </summary>
    /// <param name="allocator">The allocator to unregister.</param>
    public static void UnregisterFromPressureHandler(this IMemoryAllocator allocator)
    {
        MemoryPressureHandler.Global.UnregisterAllocator(allocator);
    }
}