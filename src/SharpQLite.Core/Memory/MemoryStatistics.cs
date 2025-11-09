namespace SharpQLite.Memory;

/// <summary>
/// Provides memory usage statistics for allocators, enabling monitoring and optimization of memory patterns.
/// </summary>
public sealed class MemoryStatistics
{
    private long _totalAllocations;
    private long _totalDeallocations;
    private long _currentAllocatedBytes;
    private long _peakAllocatedBytes;
    private long _totalAllocationRequests;
    private long _failedAllocations;
    private long _activeBuffers;

    /// <summary>
    /// Gets the total number of allocation operations performed.
    /// </summary>
    public long TotalAllocations => Volatile.Read(ref _totalAllocations);

    /// <summary>
    /// Gets the total number of deallocation operations performed.
    /// </summary>
    public long TotalDeallocations => Volatile.Read(ref _totalDeallocations);

    /// <summary>
    /// Gets the current number of allocated bytes in use.
    /// </summary>
    public long CurrentAllocatedBytes => Volatile.Read(ref _currentAllocatedBytes);

    /// <summary>
    /// Gets the peak number of allocated bytes ever used.
    /// </summary>
    public long PeakAllocatedBytes => Volatile.Read(ref _peakAllocatedBytes);

    /// <summary>
    /// Gets the total number of allocation requests received.
    /// </summary>
    public long TotalAllocationRequests => Volatile.Read(ref _totalAllocationRequests);

    /// <summary>
    /// Gets the number of failed allocation attempts.
    /// </summary>
    public long FailedAllocations => Volatile.Read(ref _failedAllocations);

    /// <summary>
    /// Gets the current number of active buffers.
    /// </summary>
    public long ActiveBuffers => Volatile.Read(ref _activeBuffers);

    /// <summary>
    /// Gets the average buffer size in bytes.
    /// </summary>
    public double AverageBufferSize => TotalAllocations > 0 ? (double)CurrentAllocatedBytes / ActiveBuffers : 0;

    /// <summary>
    /// Gets the allocation success rate as a percentage.
    /// </summary>
    public double SuccessRate => TotalAllocationRequests > 0 ? 
        (double)(TotalAllocationRequests - FailedAllocations) / TotalAllocationRequests * 100 : 100;

    /// <summary>
    /// Gets the buffer turnover rate (allocations per second over the lifetime).
    /// </summary>
    public double TurnoverRate
    {
        get
        {
            var elapsed = DateTimeOffset.UtcNow - CreatedAt;
            return elapsed.TotalSeconds > 0 ? TotalAllocations / elapsed.TotalSeconds : 0;
        }
    }

    /// <summary>
    /// Gets the timestamp when these statistics were created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Gets buffer size distribution statistics.
    /// </summary>
    public BufferSizeDistribution SizeDistribution { get; }

    /// <summary>
    /// Initializes a new instance of the MemoryStatistics class.
    /// </summary>
    public MemoryStatistics()
    {
        CreatedAt = DateTimeOffset.UtcNow;
        SizeDistribution = new BufferSizeDistribution();
    }

    /// <summary>
    /// Records a new allocation request.
    /// </summary>
    /// <param name="requestedSize">The requested allocation size.</param>
    /// <param name="actualSize">The actual allocated size.</param>
    /// <param name="success">Whether the allocation succeeded.</param>
    public void RecordAllocation(int requestedSize, int actualSize, bool success)
    {
        Interlocked.Increment(ref _totalAllocationRequests);
        
        if (success)
        {
            Interlocked.Increment(ref _totalAllocations);
            Interlocked.Add(ref _currentAllocatedBytes, actualSize);
            Interlocked.Increment(ref _activeBuffers);

            // Update peak usage
            var current = CurrentAllocatedBytes;
            var peak = _peakAllocatedBytes;
            while (current > peak && Interlocked.CompareExchange(ref _peakAllocatedBytes, current, peak) != peak)
            {
                peak = _peakAllocatedBytes;
            }

            SizeDistribution.RecordAllocation(requestedSize, actualSize);
        }
        else
        {
            Interlocked.Increment(ref _failedAllocations);
        }
    }

    /// <summary>
    /// Records a buffer deallocation.
    /// </summary>
    /// <param name="size">The size of the deallocated buffer.</param>
    public void RecordDeallocation(int size)
    {
        Interlocked.Increment(ref _totalDeallocations);
        Interlocked.Add(ref _currentAllocatedBytes, -size);
        Interlocked.Decrement(ref _activeBuffers);
    }

    /// <summary>
    /// Resets all statistics to their initial values.
    /// </summary>
    public void Reset()
    {
        Interlocked.Exchange(ref _totalAllocations, 0);
        Interlocked.Exchange(ref _totalDeallocations, 0);
        Interlocked.Exchange(ref _currentAllocatedBytes, 0);
        Interlocked.Exchange(ref _peakAllocatedBytes, 0);
        Interlocked.Exchange(ref _totalAllocationRequests, 0);
        Interlocked.Exchange(ref _failedAllocations, 0);
        Interlocked.Exchange(ref _activeBuffers, 0);
        SizeDistribution.Reset();
    }

    /// <summary>
    /// Creates a snapshot of the current statistics.
    /// </summary>
    /// <returns>A new MemoryStatisticsSnapshot containing current values.</returns>
    public MemoryStatisticsSnapshot CreateSnapshot()
    {
        return new MemoryStatisticsSnapshot
        {
            TotalAllocations = TotalAllocations,
            TotalDeallocations = TotalDeallocations,
            CurrentAllocatedBytes = CurrentAllocatedBytes,
            PeakAllocatedBytes = PeakAllocatedBytes,
            TotalAllocationRequests = TotalAllocationRequests,
            FailedAllocations = FailedAllocations,
            ActiveBuffers = ActiveBuffers,
            AverageBufferSize = AverageBufferSize,
            SuccessRate = SuccessRate,
            TurnoverRate = TurnoverRate,
            CreatedAt = CreatedAt,
            SizeDistribution = SizeDistribution.CreateSnapshot()
        };
    }
}

/// <summary>
/// Represents an immutable snapshot of memory statistics at a point in time.
/// </summary>
public sealed class MemoryStatisticsSnapshot
{
    /// <summary>
    /// Gets the total number of allocation operations performed.
    /// </summary>
    public long TotalAllocations { get; init; }

    /// <summary>
    /// Gets the total number of deallocation operations performed.
    /// </summary>
    public long TotalDeallocations { get; init; }

    /// <summary>
    /// Gets the current number of allocated bytes in use.
    /// </summary>
    public long CurrentAllocatedBytes { get; init; }

    /// <summary>
    /// Gets the peak number of allocated bytes ever used.
    /// </summary>
    public long PeakAllocatedBytes { get; init; }

    /// <summary>
    /// Gets the total number of allocation requests received.
    /// </summary>
    public long TotalAllocationRequests { get; init; }

    /// <summary>
    /// Gets the number of failed allocation attempts.
    /// </summary>
    public long FailedAllocations { get; init; }

    /// <summary>
    /// Gets the current number of active buffers.
    /// </summary>
    public long ActiveBuffers { get; init; }

    /// <summary>
    /// Gets the average buffer size in bytes.
    /// </summary>
    public double AverageBufferSize { get; init; }

    /// <summary>
    /// Gets the allocation success rate as a percentage.
    /// </summary>
    public double SuccessRate { get; init; }

    /// <summary>
    /// Gets the buffer turnover rate.
    /// </summary>
    public double TurnoverRate { get; init; }

    /// <summary>
    /// Gets the timestamp when the source statistics were created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the buffer size distribution snapshot.
    /// </summary>
    public BufferSizeDistributionSnapshot SizeDistribution { get; init; } = null!;
}

/// <summary>
/// Tracks buffer size distribution for analysis of allocation patterns.
/// </summary>
public sealed class BufferSizeDistribution
{
    private readonly long[] _sizeBuckets;
    private readonly int[] _bucketBoundaries;
    private long _totalAllocations;
    private long _totalBytes;

    /// <summary>
    /// Initializes a new instance of the BufferSizeDistribution class.
    /// </summary>
    public BufferSizeDistribution()
    {
        // Define bucket boundaries: 0-64, 65-128, 129-256, 257-512, 513-1024, 1025-2048, 2049-4096, 4097-8192, 8193-16384, 16385+
        _bucketBoundaries = new[] { 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384 };
        _sizeBuckets = new long[_bucketBoundaries.Length + 1];
    }

    /// <summary>
    /// Records an allocation for size distribution tracking.
    /// </summary>
    /// <param name="requestedSize">The requested allocation size.</param>
    /// <param name="actualSize">The actual allocated size.</param>
    public void RecordAllocation(int requestedSize, int actualSize)
    {
        Interlocked.Increment(ref _totalAllocations);
        Interlocked.Add(ref _totalBytes, actualSize);

        var bucketIndex = GetBucketIndex(requestedSize);
        Interlocked.Increment(ref _sizeBuckets[bucketIndex]);
    }

    /// <summary>
    /// Gets the number of allocations in each size bucket.
    /// </summary>
    /// <returns>An array of allocation counts per bucket.</returns>
    public long[] GetBucketCounts()
    {
        var counts = new long[_sizeBuckets.Length];
        for (var i = 0; i < _sizeBuckets.Length; i++)
        {
            counts[i] = Volatile.Read(ref _sizeBuckets[i]);
        }
        return counts;
    }

    /// <summary>
    /// Gets the bucket boundaries for this distribution.
    /// </summary>
    /// <returns>An array of bucket boundary values.</returns>
    public int[] GetBucketBoundaries() => (int[])_bucketBoundaries.Clone();

    /// <summary>
    /// Gets the total number of tracked allocations.
    /// </summary>
    public long TotalAllocations => Volatile.Read(ref _totalAllocations);

    /// <summary>
    /// Gets the total bytes allocated across all allocations.
    /// </summary>
    public long TotalBytes => Volatile.Read(ref _totalBytes);

    /// <summary>
    /// Creates a snapshot of the current size distribution.
    /// </summary>
    /// <returns>A BufferSizeDistributionSnapshot containing current values.</returns>
    public BufferSizeDistributionSnapshot CreateSnapshot()
    {
        return new BufferSizeDistributionSnapshot
        {
            BucketCounts = GetBucketCounts(),
            BucketBoundaries = GetBucketBoundaries(),
            TotalAllocations = TotalAllocations,
            TotalBytes = TotalBytes
        };
    }

    /// <summary>
    /// Resets all distribution statistics.
    /// </summary>
    public void Reset()
    {
        for (var i = 0; i < _sizeBuckets.Length; i++)
        {
            Interlocked.Exchange(ref _sizeBuckets[i], 0);
        }
        Interlocked.Exchange(ref _totalAllocations, 0);
        Interlocked.Exchange(ref _totalBytes, 0);
    }

    private int GetBucketIndex(int size)
    {
        for (var i = 0; i < _bucketBoundaries.Length; i++)
        {
            if (size <= _bucketBoundaries[i])
                return i;
        }
        return _bucketBoundaries.Length; // Last bucket for sizes > last boundary
    }
}

/// <summary>
/// Represents an immutable snapshot of buffer size distribution.
/// </summary>
public sealed class BufferSizeDistributionSnapshot
{
    /// <summary>
    /// Gets the number of allocations in each size bucket.
    /// </summary>
    public long[] BucketCounts { get; init; } = null!;

    /// <summary>
    /// Gets the bucket boundaries.
    /// </summary>
    public int[] BucketBoundaries { get; init; } = null!;

    /// <summary>
    /// Gets the total number of allocations.
    /// </summary>
    public long TotalAllocations { get; init; }

    /// <summary>
    /// Gets the total bytes allocated.
    /// </summary>
    public long TotalBytes { get; init; }
}