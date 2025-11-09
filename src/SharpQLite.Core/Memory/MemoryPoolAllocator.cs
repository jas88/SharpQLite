using System.Buffers;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// SQLite mem5 equivalent: Memory pool allocator using MemoryPool&lt;T&gt; for efficient buffer management.
/// Provides advanced memory pooling with custom pool configurations and zero-copy operations.
/// </summary>
public sealed class MemoryPoolAllocator : IMemoryAllocator
{
    private static int _nextId;
    private readonly MemoryPool<byte> _pool;
    private readonly MemoryStatistics _statistics;
    private readonly Dictionary<long, PooledBuffer> _pooledBuffers;
    private readonly object _lockObject = new();
    private bool _disposed;
    private long _nextAllocationId;
    private readonly int _maxPoolSize;
    private readonly int _maxBufferSize;

    /// <summary>
    /// Initializes a new instance of the MemoryPoolAllocator class.
    /// </summary>
    /// <param name="pool">The MemoryPool to use. If null, uses MemoryPool.Shared.</param>
    /// <param name="maxPoolSize">Maximum number of buffers to keep in the pool.</param>
    /// <param name="maxBufferSize">Maximum buffer size to pool.</param>
    public MemoryPoolAllocator(MemoryPool<byte>? pool = null, int maxPoolSize = 100, int maxBufferSize = 65536)
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = "MemoryPool";
        _pool = pool ?? MemoryPool<byte>.Shared;
        _statistics = new MemoryStatistics();
        _pooledBuffers = new Dictionary<long, PooledBuffer>();
        _maxPoolSize = maxPoolSize;
        _maxBufferSize = maxBufferSize;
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

        // Try to reuse from our internal pool first
        var pooledBuffer = TryGetFromPool(size);
        if (pooledBuffer != null)
        {
            _statistics.RecordAllocation(size, pooledBuffer.Size, true);
            return pooledBuffer.Memory.Slice(0, size);
        }

        // Rent from the MemoryPool
        var success = false;
        var owner = _pool.Rent(size);
        
        try
        {
            var memory = owner.Memory.Slice(0, size);
            _statistics.RecordAllocation(size, owner.Memory.Length, true);
            success = true;
            
            // Wrap in a custom memory manager to handle disposal
            return new PooledMemoryManager(owner, size).Memory;
        }
        finally
        {
            if (!success)
            {
                owner.Dispose();
                _statistics.RecordAllocation(size, size, false);
            }
        }
    }

    /// <inheritdoc />
    public Memory<T> Rent<T>(int length)
    {
        ThrowIfDisposed();
        
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));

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

        // Check if this is our custom memory manager
        if (buffer is IMemoryOwner<byte> owner)
        {
            var actualSize = owner.Memory.Length;
            _statistics.RecordDeallocation(actualSize);

            if (clearArray)
            {
                owner.Memory.Span.Clear();
            }

            // Try to return to our internal pool
            if (actualSize <= _maxBufferSize)
            {
                TryReturnToPool(owner, actualSize);
            }
            else
            {
                owner.Dispose();
            }
        }
        else
        {
            // Handle standard memory - we can't pool it effectively
            _statistics.RecordDeallocation(buffer.Length);
        }
    }

    /// <inheritdoc />
    public void Return<T>(Memory<T> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        // Cast back to byte memory to return to the pool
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

            // Handle zero-copy optimization
            if (options.HasFlag(MemoryAllocationOptions.ZeroCopy))
            {
                // Ensure we're using a pinned buffer for zero-copy operations
                if (!TryEnsurePinned(buffer))
                {
                    // Fall back to regular allocation if pinning fails
                    options &= ~MemoryAllocationOptions.ZeroCopy;
                }
            }

            var metadata = new AllocationMetadata(
                options,
                size,
                buffer.Length,
                allocationId);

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
        if (requestedSize <= 0)
            return 0;

        // MemoryPool has its own internal optimization, but we can add our own logic
        if (requestedSize <= 1024)
            return 1024;
        if (requestedSize <= 4096)
            return 4096;
        if (requestedSize <= 16384)
            return 16384;
        if (requestedSize <= 65536)
            return 65536;
        
        // For very large allocations, use the requested size directly
        return requestedSize;
    }

    /// <inheritdoc />
    public void PreWarm(int maxSize = 8192, int count = 4)
    {
        ThrowIfDisposed();
        
        var sizes = new[] { 256, 512, 1024, 2048, 4096, 8192 };
        
        foreach (var size in sizes)
        {
            if (size > maxSize) continue;
            
            for (var i = 0; i < count; i++)
            {
                var buffer = Rent(size);
                Return(buffer);
            }
        }
    }

    /// <inheritdoc />
    public void Trim()
    {
        ThrowIfDisposed();
        
        lock (_lockObject)
        {
            // Dispose all pooled buffers
            foreach (var pooledBuffer in _pooledBuffers.Values)
            {
                pooledBuffer.Owner.Dispose();
            }
            _pooledBuffers.Clear();
        }

        // Force garbage collection
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <inheritdoc />
    public AllocatorDiagnostics GetDiagnostics()
    {
        ThrowIfDisposed();
        
        var snapshot = _statistics.CreateSnapshot();
        var pooledBufferCount = _pooledBuffers.Count;
        var pooledBufferBytes = _pooledBuffers.Values.Sum(b => b.Size);

        return new AllocatorDiagnostics
        {
            AllocatorId = Id,
            AllocatorName = Name,
            Statistics = snapshot,
            ActiveTrackedAllocations = 0, // MemoryPool doesn't track individual allocations
            OldestTrackedAllocation = null,
            PoolType = _pool.GetType().Name,
            IsSharedPool = ReferenceEquals(_pool, MemoryPool<byte>.Shared)
        };
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_lockObject)
        {
            if (_disposed)
                return;

            // Dispose all pooled buffers
            foreach (var pooledBuffer in _pooledBuffers.Values)
            {
                pooledBuffer.Owner.Dispose();
            }
            _pooledBuffers.Clear();

            _disposed = true;
        }
    }

    private PooledBuffer? TryGetFromPool(int size)
    {
        lock (_lockObject)
        {
            var key = _pooledBuffers.Keys.FirstOrDefault(k => k >= size);
            if (key != 0 && _pooledBuffers.TryGetValue(key, out var pooledBuffer))
            {
                _pooledBuffers.Remove(key);
                return pooledBuffer;
            }
        }
        return null;
    }

    private void TryReturnToPool(IMemoryOwner<byte> owner, int size)
    {
        lock (_lockObject)
        {
            if (_pooledBuffers.Count >= _maxPoolSize)
            {
                // Pool is full, dispose the oldest buffer
                var oldestKey = _pooledBuffers.Keys.First();
                var oldestBuffer = _pooledBuffers[oldestKey];
                oldestBuffer.Owner.Dispose();
                _pooledBuffers.Remove(oldestKey);
            }

            // Add to pool
            _pooledBuffers[size] = new PooledBuffer
            {
                Owner = owner,
                Size = size,
                PooledAt = DateTimeOffset.UtcNow
            };
        }
    }

    private bool TryEnsurePinned(Memory<byte> buffer)
    {
        // Check if the memory is already pinned
        if (MemoryMarshal.TryGetArray<byte>(buffer, out var arraySegment))
        {
            return true; // Array-based memory is inherently pinnable
        }

        // For MemoryPool-based memory, check if it's pinnable
        if (buffer is PooledMemoryManager pooledManager)
        {
            return pooledManager.IsPinnable;
        }

        return false;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed class PooledMemoryManager : MemoryManager<byte>
    {
        private readonly IMemoryOwner<byte> _owner;
        private readonly int _length;
        private int _referenceCount;
        private bool _disposed;

        public PooledMemoryManager(IMemoryOwner<byte> owner, int length)
        {
            _owner = owner;
            _length = length;
            _referenceCount = 1;
        }

        public override Span<byte> GetSpan() => _owner.Memory.Span.Slice(0, _length);

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _length)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            // Try to pin the underlying memory
            if (_owner.Memory is IMemoryPinAware pinAware)
            {
                var handle = pinAware.Pin(elementIndex);
                Interlocked.Increment(ref _referenceCount);
                return handle;
            }

            // Fallback to array-based pinning
            if (MemoryMarshal.TryGetArray(_owner.Memory, out var arraySegment) && arraySegment.Array != null)
            {
                var handle = GCHandle.Alloc(arraySegment.Array, GCHandleType.Pinned);
                Interlocked.Increment(ref _referenceCount);
                return new MemoryHandle(Unsafe.AsPointer(ref arraySegment.Array[elementIndex]), handle);
            }

            throw new InvalidOperationException("Memory cannot be pinned");
        }

        public override void Unpin()
        {
            if (Interlocked.Decrement(ref _referenceCount) == 0)
            {
                Dispose();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _owner.Dispose();
                _disposed = true;
            }
        }

        public bool IsPinnable => _owner.Memory is IMemoryPinAware || 
                                 MemoryMarshal.TryGetArray(_owner.Memory, out _);
    }

    private readonly struct PooledBuffer
    {
        public required IMemoryOwner<byte> Owner { get; init; }
        public required int Size { get; init; }
        public required DateTimeOffset PooledAt { get; init; }
    }
}

/// <summary>
/// Interface for memory owners that support pinning operations.
/// </summary>
internal interface IMemoryPinAware
{
    /// <summary>
    /// Pins the memory at the specified element index.
    /// </summary>
    /// <param name="elementIndex">The index of the element to pin.</param>
    /// <returns>A memory handle to the pinned memory.</returns>
    MemoryHandle Pin(int elementIndex = 0);
}