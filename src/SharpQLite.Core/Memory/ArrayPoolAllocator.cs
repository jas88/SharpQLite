using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// SQLite mem0 equivalent: Default allocator using ArrayPool&lt;byte&gt; for high-performance memory management.
/// Provides efficient buffer pooling and reuse with minimal allocations and GC pressure.
/// </summary>
public sealed class ArrayPoolAllocator : IMemoryAllocator
{
    private static int _nextId;
    private readonly ArrayPool<byte> _pool;
    private readonly MemoryStatistics _statistics;
    private readonly ConcurrentDictionary<long, AllocationInfo> _trackedAllocations;
    private readonly object _lockObject = new();
    private bool _disposed;
    private long _nextAllocationId;

    /// <summary>
    /// Initializes a new instance of the ArrayPoolAllocator class.
    /// </summary>
    /// <param name="pool">The ArrayPool to use. If null, uses ArrayPool.Shared.</param>
    public ArrayPoolAllocator(ArrayPool<byte>? pool = null)
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = "ArrayPool";
        _pool = pool ?? ArrayPool<byte>.Shared;
        _statistics = new MemoryStatistics();
        _trackedAllocations = new ConcurrentDictionary<long, AllocationInfo>();
    }

    /// <inheritdoc />
    public int Id { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public MemoryStatistics Statistics => _statistics;

    /// <inheritdoc />
    public Memory<byte> Rent(int size)
    {
        ThrowIfDisposed();
        
        if (size < 0)
            throw new ArgumentOutOfRangeException(nameof(size));

        var success = false;
        var actualArray = _pool.Rent(size);
        var actualSize = actualArray.Length;
        
        try
        {
            var buffer = new Memory<byte>(actualArray, 0, size);
            _statistics.RecordAllocation(size, actualSize, true);
            success = true;
            return buffer;
        }
        finally
        {
            if (!success)
            {
                _pool.Return(actualArray);
                _statistics.RecordAllocation(size, actualSize, false);
            }
        }
    }

    /// <inheritdoc />
    public Memory<T> Rent<T>(int length)
    {
        ThrowIfDisposed();
        
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        // For non-byte types, we need to calculate the byte size and use byte array pooling
        var byteSize = length * Unsafe.SizeOf<T>();
        var byteBuffer = Rent(byteSize);
        
        // Create a Memory<T> view over the byte buffer
        return MemoryMarshal.Cast<byte, T>(byteBuffer);
    }

    /// <inheritdoc />
    public void Return(Memory<byte> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        // Get the underlying array from the Memory<T>
        if (!MemoryMarshal.TryGetArray<byte>(buffer, out var arraySegment))
        {
            // If we can't get the array, we can't return it to the pool
            // This can happen with custom MemoryManager implementations
            return;
        }

        var actualSize = arraySegment.Array?.Length ?? 0;
        _statistics.RecordDeallocation(actualSize);

        // Clear the array if requested
        if (clearArray && arraySegment.Array != null)
        {
            Array.Clear(arraySegment.Array, 0, arraySegment.Array.Length);
        }

        // Return the array to the pool
        if (arraySegment.Array != null)
        {
            _pool.Return(arraySegment.Array, clearArray);
        }
    }

    /// <inheritdoc />
    public void Return<T>(Memory<T> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        // Cast back to byte memory to return to the byte pool
        var byteBuffer = MemoryMarshal.Cast<T, byte>(buffer);
        Return(byteBuffer, clearArray);
    }

    /// <inheritdoc />
    public RentedBuffer Rent(int size, MemoryAllocationOptions options)
    {
        ThrowIfDisposed();
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var success = false;
        
        try
        {
            var buffer = Rent(size);
            
            // Apply allocation options
            if (options.HasFlag(MemoryAllocationOptions.Clear) && !buffer.IsEmpty)
            {
                buffer.Span.Clear();
            }

            var metadata = new AllocationMetadata(
                options,
                size,
                buffer.Length,
                allocationId);

            // Track allocation if requested
            if (options.HasFlag(MemoryAllocationOptions.Tracked))
            {
                _trackedAllocations[allocationId] = new AllocationInfo
                {
                    Size = size,
                    ActualSize = buffer.Length,
                    AllocatedAt = DateTimeOffset.UtcNow,
                    StackTrace = options.HasFlag(MemoryAllocationOptions.Tracked) ? 
                        Environment.StackTrace : null
                };
            }

            success = true;
            return new RentedBuffer(buffer, metadata, this);
        }
        finally
        {
            if (!success)
            {
                _statistics.RecordAllocation(size, size, false);
            }
        }
    }

    /// <inheritdoc />
    public int GetRecommendedBufferSize(int requestedSize)
    {
        // ArrayPool already provides optimal sizing, but we can add some optimizations
        if (requestedSize <= 0)
            return 0;

        // Align to common power-of-two boundaries for better reuse
        var alignedSize = requestedSize;
        var powerOfTwo = 1;
        
        while (powerOfTwo < requestedSize && powerOfTwo < 65536)
        {
            powerOfTwo <<= 1;
        }

        // Don't over-allocate too much
        if (powerOfTwo <= requestedSize * 1.5)
        {
            alignedSize = powerOfTwo;
        }

        return alignedSize;
    }

    /// <inheritdoc />
    public void PreWarm(int maxSize = 8192, int count = 4)
    {
        ThrowIfDisposed();
        
        var sizes = new[] { 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768 };
        
        foreach (var size in sizes)
        {
            if (size > maxSize) continue;
            
            for (var i = 0; i < count; i++)
            {
                var buffer = Rent(size);
                // Return immediately to populate the pool
                Return(buffer);
            }
        }
    }

    /// <inheritdoc />
    public void Trim()
    {
        ThrowIfDisposed();
        
        // Force garbage collection to clean up unreferenced arrays
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // Clean up old tracked allocations
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
        var toRemove = new List<long>();
        
        foreach (var kvp in _trackedAllocations)
        {
            if (kvp.Value.AllocatedAt < cutoff)
            {
                toRemove.Add(kvp.Key);
            }
        }

        foreach (var key in toRemove)
        {
            _trackedAllocations.TryRemove(key, out _);
        }
    }

    /// <inheritdoc />
    public AllocatorDiagnostics GetDiagnostics()
    {
        ThrowIfDisposed();
        
        var snapshot = _statistics.CreateSnapshot();
        var activeTrackedAllocations = _trackedAllocations.Count;
        var oldestAllocation = _trackedAllocations.IsEmpty ? 
            (DateTimeOffset?)null : 
            _trackedAllocations.Values.Min(a => a.AllocatedAt);

        return new AllocatorDiagnostics
        {
            AllocatorId = Id,
            AllocatorName = Name,
            Statistics = snapshot,
            ActiveTrackedAllocations = activeTrackedAllocations,
            OldestTrackedAllocation = oldestAllocation,
            PoolType = _pool.GetType().Name,
            IsSharedPool = ReferenceEquals(_pool, ArrayPool<byte>.Shared)
        };
    }

    /// <summary>
    /// Gets information about leaked allocations for debugging.
    /// </summary>
    /// <returns>Array of leaked allocation information.</returns>
    public AllocationInfo[] GetLeakedAllocations()
    {
        ThrowIfDisposed();
        
        return _trackedAllocations.Values
            .Where(a => a.StackTrace != null) // Only return tracked allocations
            .OrderByDescending(a => a.AllocatedAt)
            .ToArray();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_lockObject)
        {
            if (_disposed)
                return;

            // Report any remaining tracked allocations as potential leaks
            if (!_trackedAllocations.IsEmpty)
            {
                var leakedCount = _trackedAllocations.Count;
                var totalLeakedBytes = _trackedAllocations.Values.Sum(a => a.Size);
                
                // Log warning about leaked allocations
                Debug.WriteLine($"ArrayPoolAllocator disposed with {leakedCount} leaked allocations totaling {totalLeakedBytes} bytes");
            }

            _trackedAllocations.Clear();
            _disposed = true;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private readonly struct AllocationInfo
    {
        public required int Size { get; init; }
        public required int ActualSize { get; init; }
        public required DateTimeOffset AllocatedAt { get; init; }
        public required string? StackTrace { get; init; }
    }
}

/// <summary>
/// Provides diagnostic information about an allocator's internal state.
/// </summary>
public sealed class AllocatorDiagnostics
{
    /// <summary>
    /// Gets the allocator's unique identifier.
    /// </summary>
    public int AllocatorId { get; init; }

    /// <summary>
    /// Gets the allocator's name.
    /// </summary>
    public string AllocatorName { get; init; } = null!;

    /// <summary>
    /// Gets the current statistics snapshot.
    /// </summary>
    public MemoryStatisticsSnapshot Statistics { get; init; } = null!;

    /// <summary>
    /// Gets the number of actively tracked allocations.
    /// </summary>
    public int ActiveTrackedAllocations { get; init; }

    /// <summary>
    /// Gets the timestamp of the oldest tracked allocation.
    /// </summary>
    public DateTimeOffset? OldestTrackedAllocation { get; init; }

    /// <summary>
    /// Gets the type name of the underlying pool.
    /// </summary>
    public string PoolType { get; init; } = null!;

    /// <summary>
    /// Gets whether the allocator is using the shared pool.
    /// </summary>
    public bool IsSharedPool { get; init; }

    /// <summary>
    /// Returns a string representation of the diagnostics.
    /// </summary>
    public override string ToString()
    {
        return $"{AllocatorName} (ID: {AllocatorId}): " +
               $"Active: {Statistics.ActiveBuffers}, " +
               $"Bytes: {Statistics.CurrentAllocatedBytes:N0}, " +
               $"Peak: {Statistics.PeakAllocatedBytes:N0}, " +
               $"Success: {Statistics.SuccessRate:F1}%";
    }
}