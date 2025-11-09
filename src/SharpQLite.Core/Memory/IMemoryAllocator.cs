using System.Buffers;

namespace SharpQLite.Memory;

/// <summary>
/// Defines the contract for memory allocators in SharpQLite, mirroring SQLite's memory allocation strategies.
/// Provides a unified interface for different allocation strategies while maintaining high performance
/// through Memory&lt;T&gt; and Span&lt;T&gt; usage patterns.
/// </summary>
public interface IMemoryAllocator : IDisposable
{
    /// <summary>
    /// Gets the unique identifier for this allocator instance.
    /// </summary>
    int Id { get; }

    /// <summary>
    /// Gets the name of this allocator strategy.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the current memory usage statistics for this allocator.
    /// </summary>
    MemoryStatistics Statistics { get; }

    /// <summary>
    /// Allocates a memory buffer of the specified size.
    /// </summary>
    /// <param name="size">The size of the buffer to allocate in bytes.</param>
    /// <returns>A rented memory buffer that should be returned using Return.</returns>
    Memory<byte> Rent(int size);

    /// <summary>
    /// Allocates a typed memory buffer of the specified length.
    /// </summary>
    /// <typeparam name="T">The type of elements to allocate.</typeparam>
    /// <param name="length">The number of elements to allocate.</param>
    /// <returns>A rented memory buffer that should be returned using Return.</returns>
    Memory<T> Rent<T>(int length);

    /// <summary>
    /// Returns a previously rented memory buffer to the pool.
    /// </summary>
    /// <param name="buffer">The buffer to return.</param>
    /// <param name="clearArray">Whether to clear the buffer contents.</param>
    void Return(Memory<byte> buffer, bool clearArray = false);

    /// <summary>
    /// Returns a previously rented typed memory buffer to the pool.
    /// </summary>
    /// <typeparam name="T">The type of elements in the buffer.</typeparam>
    /// <param name="buffer">The buffer to return.</param>
    /// <param name="clearArray">Whether to clear the buffer contents.</param>
    void Return<T>(Memory<T> buffer, bool clearArray = false);

    /// <summary>
    /// Allocates a memory buffer with advanced options.
    /// </summary>
    /// <param name="size">The size of the buffer to allocate in bytes.</param>
    /// <param name="options">Allocation options controlling behavior.</param>
    /// <returns>A rented memory buffer with allocation information.</returns>
    RentedBuffer Rent(int size, MemoryAllocationOptions options);

    /// <summary>
    /// Gets the recommended buffer size for the given request, optimizing for pool efficiency.
    /// </summary>
    /// <param name="requestedSize">The requested buffer size.</param>
    /// <returns>The recommended buffer size that aligns with pool segmentation.</returns>
    int GetRecommendedBufferSize(int requestedSize);

    /// <summary>
    /// Attempts to pre-warm the allocator with buffers of various sizes.
    /// </summary>
    /// <param name="maxSize">The maximum buffer size to pre-allocate.</param>
    /// <param name="count">The number of buffers to pre-allocate for each size category.</param>
    void PreWarm(int maxSize = 8192, int count = 4);

    /// <summary>
    /// Forces garbage collection and cleanup of unused buffers.
    /// </summary>
    void Trim();

    /// <summary>
    /// Gets diagnostic information about the allocator's internal state.
    /// </summary>
    /// <returns>Detailed diagnostic information.</returns>
    AllocatorDiagnostics GetDiagnostics();
}

/// <summary>
/// Defines allocation options for memory buffers, providing fine-grained control over allocation behavior.
/// </summary>
[Flags]
public enum MemoryAllocationOptions
{
    /// <summary>
    /// Default allocation behavior.
    /// </summary>
    None = 0,

    /// <summary>
    /// Clear the allocated memory before returning.
    /// </summary>
    Clear = 1 << 0,

    /// <summary>
    /// Prefer zero-copy operations where possible.
    /// </summary>
    ZeroCopy = 1 << 1,

    /// <summary>
    /// Pin the memory in place to prevent GC movement.
    /// </summary>
    Pinned = 1 << 2,

    /// <summary>
    /// Allocate from a pre-warmed pool if available.
    /// </summary>
    PreferPooled = 1 << 3,

    /// <summary>
    /// Allow allocation to fail under memory pressure.
    /// </summary>
    AllowFailure = 1 << 4,

    /// <summary>
    /// Track this allocation for leak detection.
    /// </summary>
    Tracked = 1 << 5,

    /// <summary>
    /// Use large object heap allocation for big buffers.
    /// </summary>
    LargeObjectHeap = 1 << 6
}

/// <summary>
/// Represents a rented memory buffer with associated metadata.
/// </summary>
public readonly struct RentedBuffer : IDisposable
{
    /// <summary>
    /// Gets the rented memory buffer.
    /// </summary>
    public Memory<byte> Memory { get; }

    /// <summary>
    /// Gets the allocation metadata for this buffer.
    /// </summary>
    public AllocationMetadata Metadata { get; }

    /// <summary>
    /// Gets the allocator that owns this buffer.
    /// </summary>
    public IMemoryAllocator? Allocator { get; }

    /// <summary>
    /// Initializes a new instance of the RentedBuffer struct.
    /// </summary>
    /// <param name="memory">The rented memory buffer.</param>
    /// <param name="metadata">The allocation metadata.</param>
    /// <param name="allocator">The allocator that owns the buffer.</param>
    public RentedBuffer(Memory<byte> memory, AllocationMetadata metadata, IMemoryAllocator? allocator = null)
    {
        Memory = memory;
        Metadata = metadata;
        Allocator = allocator;
    }

    /// <summary>
    /// Gets a span over the rented memory buffer.
    /// </summary>
    /// <returns>A span over the buffer contents.</returns>
    public Span<byte> Span => Memory.Span;

    /// <summary>
    /// Gets the length of the rented buffer in bytes.
    /// </summary>
    public int Length => Memory.Length;

    /// <summary>
    /// Returns the buffer to its owning allocator.
    /// </summary>
    public void Dispose()
    {
        if (Allocator != null && !Memory.IsEmpty)
        {
            Allocator.Return(Memory, Metadata.Options.HasFlag(MemoryAllocationOptions.Clear));
        }
    }
}

/// <summary>
/// Contains metadata about a memory allocation.
/// </summary>
public readonly struct AllocationMetadata
{
    /// <summary>
    /// Gets the allocation options used for this buffer.
    /// </summary>
    public MemoryAllocationOptions Options { get; }

    /// <summary>
    /// Gets the timestamp when this buffer was allocated.
    /// </summary>
    public DateTimeOffset AllocatedAt { get; }

    /// <summary>
    /// Gets the unique allocation identifier for tracking.
    /// </summary>
    public long AllocationId { get; }

    /// <summary>
    /// Gets the requested size of the allocation.
    /// </summary>
    public int RequestedSize { get; }

    /// <summary>
    /// Gets the actual allocated size (may be larger than requested).
    /// </summary>
    public int ActualSize { get; }

    /// <summary>
    /// Initializes a new instance of the AllocationMetadata struct.
    /// </summary>
    /// <param name="options">The allocation options.</param>
    /// <param name="requestedSize">The requested size.</param>
    /// <param name="actualSize">The actual allocated size.</param>
    /// <param name="allocationId">The allocation identifier.</param>
    public AllocationMetadata(
        MemoryAllocationOptions options,
        int requestedSize,
        int actualSize,
        long allocationId)
    {
        Options = options;
        AllocatedAt = DateTimeOffset.UtcNow;
        AllocationId = allocationId;
        RequestedSize = requestedSize;
        ActualSize = actualSize;
    }
}