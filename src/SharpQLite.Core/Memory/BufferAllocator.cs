using System.Buffers;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// SQLite mem3 equivalent: Buffer allocator optimized for small allocations with efficient reuse.
/// Maintains separate pools for different buffer sizes to minimize fragmentation and improve cache locality.
/// </summary>
public sealed class BufferAllocator : IMemoryAllocator
{
    private static int _nextId;
    private readonly MemoryStatistics _statistics;
    private readonly ConcurrentDictionary<int, BufferPool> _sizePools;
    private readonly int _maxBufferSize;
    private readonly int _maxPoolSize;
    private bool _disposed;
    private long _nextAllocationId;

    /// <summary>
    /// Initializes a new instance of the BufferAllocator class.
    /// </summary>
    /// <param name="maxBufferSize">Maximum buffer size to pool.</param>
    /// <param name="maxPoolSize">Maximum buffers per size category.</param>
    public BufferAllocator(int maxBufferSize = 4096, int maxPoolSize = 50)
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = "Buffer";
        _statistics = new MemoryStatistics();
        _sizePools = new ConcurrentDictionary<int, BufferPool>();
        _maxBufferSize = maxBufferSize;
        _maxPoolSize = maxPoolSize;

        // Initialize common size pools
        InitializeSizePools();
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

        if (size > _maxBufferSize)
        {
            // Fall back to ArrayPool for large allocations
            return RentFromFallback(size);
        }

        var poolSize = GetOptimalPoolSize(size);
        var pool = _sizePools.GetOrAdd(poolSize, _ => new BufferPool(poolSize, _maxPoolSize));
        
        var buffer = pool.Rent();
        if (buffer != null)
        {
            var allocationId = Interlocked.Increment(ref _nextAllocationId);
            _statistics.RecordAllocation(size, poolSize, true);
            
            return new BufferMemoryManager(buffer, size, poolSize, allocationId, this).Memory;
        }

        // Pool exhausted, fall back to ArrayPool
        return RentFromFallback(size);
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

        if (buffer is BufferMemoryManager bufferManager)
        {
            ReturnToPool(bufferManager, clearArray);
        }
        else
        {
            // Handle fallback allocator buffers
            ReturnToFallback(buffer, clearArray);
        }
    }

    /// <inheritdoc />
    public void Return<T>(Memory<T> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        // Cast back to byte memory to return to the appropriate pool
        var byteBuffer = MemoryMarshal.Cast<T, byte>(buffer);
        Return(byteBuffer, clearArray);
    }

    /// <inheritdoc />
    public RentedBuffer Rent(int size, MemoryAllocationOptions options)
    {
        ThrowIfDisposed();
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        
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

            return new RentedBuffer(buffer, metadata, this);
        }
        catch
        {
            _statistics.RecordAllocation(size, size, false);
            throw;
        }
    }

    /// <inheritdoc />
    public int GetRecommendedBufferSize(int requestedSize)
    {
        if (requestedSize <= 0)
            return 0;

        if (requestedSize > _maxBufferSize)
            return requestedSize;

        return GetOptimalPoolSize(requestedSize);
    }

    /// <inheritdoc />
    public void PreWarm(int maxSize = 8192, int count = 4)
    {
        ThrowIfDisposed();
        
        var sizes = GetCommonPoolSizes().Where(s => s <= maxSize).ToArray();
        
        Parallel.ForEach(sizes, size =>
        {
            var pool = _sizePools.GetOrAdd(size, _ => new BufferPool(size, _maxPoolSize));
            
            for (var i = 0; i < count; i++)
            {
                var buffer = new byte[size];
                pool.Return(buffer);
            }
        });
    }

    /// <inheritdoc />
    public void Trim()
    {
        ThrowIfDisposed();
        
        // Trim all size pools
        foreach (var pool in _sizePools.Values)
        {
            pool.Trim();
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
        var poolDiagnostics = _sizePools.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.GetDiagnostics());

        return new AllocatorDiagnostics
        {
            AllocatorId = Id,
            AllocatorName = Name,
            Statistics = snapshot,
            ActiveTrackedAllocations = 0, // Buffer allocator doesn't track individual allocations
            OldestTrackedAllocation = null,
            PoolType = "SizeSegregated",
            IsSharedPool = false,
            AdditionalInfo = new { PoolCount = _sizePools.Count, MaxBufferSize = _maxBufferSize, MaxPoolSize = _maxPoolSize }
        };
    }

    /// <summary>
    /// Gets diagnostics for all size pools.
    /// </summary>
    /// <returns>Dictionary mapping pool sizes to their diagnostics.</returns>
    public Dictionary<int, BufferPoolDiagnostics> GetPoolDiagnostics()
    {
        ThrowIfDisposed();
        
        return _sizePools.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.GetDiagnostics());
    }

    internal void ReturnToPool(BufferMemoryManager bufferManager, bool clearArray)
    {
        var pool = _sizePools.GetValueOrDefault(bufferManager.PoolSize);
        if (pool != null)
        {
            var buffer = bufferManager.GetUnderlyingBuffer();
            if (buffer != null)
            {
                if (clearArray)
                {
                    Array.Clear(buffer, 0, buffer.Length);
                }
                
                pool.Return(buffer);
                _statistics.RecordDeallocation(bufferManager.RequestedSize);
            }
        }
    }

    private void InitializeSizePools()
    {
        var commonSizes = GetCommonPoolSizes();
        
        foreach (var size in commonSizes)
        {
            _sizePools[size] = new BufferPool(size, _maxPoolSize);
        }
    }

    private static int[] GetCommonPoolSizes()
    {
        return new[]
        {
            32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384
        };
    }

    private int GetOptimalPoolSize(int requestedSize)
    {
        var commonSizes = GetCommonPoolSizes();
        
        foreach (var size in commonSizes)
        {
            if (size >= requestedSize)
                return size;
        }
        
        return requestedSize;
    }

    private Memory<byte> RentFromFallback(int size)
    {
        // Use ArrayPool as fallback for large allocations
        var array = ArrayPool<byte>.Shared.Rent(size);
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        _statistics.RecordAllocation(size, array.Length, true);
        
        return new FallbackMemoryManager(array, size, allocationId, this).Memory;
    }

    private void ReturnToFallback(Memory<byte> buffer, bool clearArray)
    {
        if (buffer is FallbackMemoryManager fallbackManager)
        {
            var array = fallbackManager.GetUnderlyingArray();
            if (array != null)
            {
                _statistics.RecordDeallocation(fallbackManager.RequestedSize);
                ArrayPool<byte>.Shared.Return(array, clearArray);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        
        // Dispose all pools
        foreach (var pool in _sizePools.Values)
        {
            pool.Dispose();
        }
        _sizePools.Clear();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed class BufferPool : IDisposable
    {
        private readonly ConcurrentQueue<byte[]> _buffers;
        private readonly int _bufferSize;
        private readonly int _maxPoolSize;
        private int _currentCount;

        public BufferPool(int bufferSize, int maxPoolSize)
        {
            _bufferSize = bufferSize;
            _maxPoolSize = maxPoolSize;
            _buffers = new ConcurrentQueue<byte[]>();
        }

        public byte[]? Rent()
        {
            if (_buffers.TryDequeue(out var buffer))
            {
                Interlocked.Decrement(ref _currentCount);
                return buffer;
            }
            return null;
        }

        public void Return(byte[] buffer)
        {
            if (buffer.Length != _bufferSize)
                return; // Wrong size buffer, don't pool it

            if (_currentCount < _maxPoolSize)
            {
                _buffers.Enqueue(buffer);
                Interlocked.Increment(ref _currentCount);
            }
            // If pool is full, let GC handle the buffer
        }

        public void Trim()
        {
            // Remove excess buffers from the pool
            while (_currentCount > _maxPoolSize / 2 && _buffers.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _currentCount);
            }
        }

        public BufferPoolDiagnostics GetDiagnostics()
        {
            return new BufferPoolDiagnostics
            {
                BufferSize = _bufferSize,
                MaxPoolSize = _maxPoolSize,
                CurrentCount = _currentCount,
                AvailableBuffers = _buffers.Count
            };
        }

        public void Dispose()
        {
            while (_buffers.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _currentCount);
            }
        }
    }

    private sealed class BufferMemoryManager : MemoryManager<byte>
    {
        private readonly byte[] _buffer;
        private readonly int _requestedSize;
        private readonly int _poolSize;
        private readonly long _allocationId;
        private readonly BufferAllocator _allocator;
        private bool _disposed;

        public BufferMemoryManager(byte[] buffer, int requestedSize, int poolSize, long allocationId, BufferAllocator allocator)
        {
            _buffer = buffer;
            _requestedSize = requestedSize;
            _poolSize = poolSize;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public int RequestedSize => _requestedSize;
        public int PoolSize => _poolSize;

        public override Span<byte> GetSpan() => _buffer.AsSpan(0, _requestedSize);

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _requestedSize)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            var handle = GCHandle.Alloc(_buffer, GCHandleType.Pinned);
            return new MemoryHandle(Unsafe.AsPointer(ref _buffer[elementIndex]), handle);
        }

        public override void Unpin()
        {
            // No-op
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnToPool(this, false);
                _disposed = true;
            }
        }

        public byte[] GetUnderlyingBuffer() => _buffer;
    }

    private sealed class FallbackMemoryManager : MemoryManager<byte>
    {
        private readonly byte[] _array;
        private readonly int _requestedSize;
        private readonly long _allocationId;
        private readonly BufferAllocator _allocator;
        private bool _disposed;

        public FallbackMemoryManager(byte[] array, int requestedSize, long allocationId, BufferAllocator allocator)
        {
            _array = array;
            _requestedSize = requestedSize;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public int RequestedSize => _requestedSize;

        public override Span<byte> GetSpan() => _array.AsSpan(0, _requestedSize);

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _requestedSize)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            var handle = GCHandle.Alloc(_array, GCHandleType.Pinned);
            return new MemoryHandle(Unsafe.AsPointer(ref _array[elementIndex]), handle);
        }

        public override void Unpin()
        {
            // No-op
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnToFallback(Memory, false);
                _disposed = true;
            }
        }

        public byte[] GetUnderlyingArray() => _array;
    }
}

/// <summary>
/// Diagnostics information for a buffer pool.
/// </summary>
public sealed class BufferPoolDiagnostics
{
    /// <summary>
    /// Gets the buffer size for this pool.
    /// </summary>
    public int BufferSize { get; init; }

    /// <summary>
    /// Gets the maximum number of buffers in the pool.
    /// </summary>
    public int MaxPoolSize { get; init; }

    /// <summary>
    /// Gets the current number of buffers in the pool.
    /// </summary>
    public int CurrentCount { get; init; }

    /// <summary>
    /// Gets the number of available buffers in the pool.
    /// </summary>
    public int AvailableBuffers { get; init; }

    /// <summary>
    /// Gets the pool utilization as a percentage.
    /// </summary>
    public double Utilization => MaxPoolSize > 0 ? (double)(MaxPoolSize - AvailableBuffers) / MaxPoolSize * 100 : 0;

    /// <summary>
    /// Returns a string representation of the pool diagnostics.
    /// </summary>
    public override string ToString()
    {
        return $"Pool Size: {BufferSize}, Available: {AvailableBuffers}/{MaxPoolSize}, Utilization: {Utilization:F1}%";
    }
}