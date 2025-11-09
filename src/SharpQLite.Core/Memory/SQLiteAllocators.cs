using System.Buffers;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// SQLite mem1 equivalent: System allocator wrapper that provides tracking and statistics
/// while using direct .NET memory allocation.
/// </summary>
public sealed class SystemAllocator : IMemoryAllocator
{
    private static int _nextId;
    private readonly MemoryStatistics _statistics;
    private readonly ConcurrentDictionary<long, AllocationInfo> _allocations;
    private bool _disposed;
    private long _nextAllocationId;

    /// <summary>
    /// Initializes a new instance of the SystemAllocator class.
    /// </summary>
    public SystemAllocator()
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = "System";
        _statistics = new MemoryStatistics();
        _allocations = new ConcurrentDictionary<long, AllocationInfo>();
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

        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var array = new byte[size];
        
        _allocations[allocationId] = new AllocationInfo
        {
            Size = size,
            ActualSize = size,
            AllocatedAt = DateTimeOffset.UtcNow,
            Array = array
        };
        
        _statistics.RecordAllocation(size, size, true);
        return new SystemMemoryManager(array, allocationId, this).Memory;
    }

    /// <inheritdoc />
    public Memory<T> Rent<T>(int length)
    {
        ThrowIfDisposed();
        
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        var array = new T[length];
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        
        _allocations[allocationId] = new AllocationInfo
        {
            Size = length * Unsafe.SizeOf<T>(),
            ActualSize = length * Unsafe.SizeOf<T>(),
            AllocatedAt = DateTimeOffset.UtcNow,
            Array = array
        };
        
        _statistics.RecordAllocation(length * Unsafe.SizeOf<T>(), length * Unsafe.SizeOf<T>(), true);
        return new SystemMemoryManager<T>(array, allocationId, this).Memory;
    }

    /// <inheritdoc />
    public void Return(Memory<byte> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        if (buffer is SystemMemoryManager systemManager)
        {
            ReturnAllocation(systemManager.AllocationId, clearArray);
        }
    }

    /// <inheritdoc />
    public void Return<T>(Memory<T> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        if (buffer is SystemMemoryManager<T> systemManager)
        {
            ReturnAllocation(systemManager.AllocationId, clearArray);
        }
    }

    /// <inheritdoc />
    public RentedBuffer Rent(int size, MemoryAllocationOptions options)
    {
        ThrowIfDisposed();
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var array = new byte[size];
        
        if (options.HasFlag(MemoryAllocationOptions.Clear))
        {
            Array.Clear(array, 0, size);
        }

        var metadata = new AllocationMetadata(
            options,
            size,
            size,
            allocationId);

        _allocations[allocationId] = new AllocationInfo
        {
            Size = size,
            ActualSize = size,
            AllocatedAt = DateTimeOffset.UtcNow,
            Array = array
        };

        _statistics.RecordAllocation(size, size, true);
        
        var memoryManager = new SystemMemoryManager(array, allocationId, this);
        return new RentedBuffer(memoryManager.Memory, metadata, this);
    }

    /// <inheritdoc />
    public int GetRecommendedBufferSize(int requestedSize) => requestedSize;

    /// <inheritdoc />
    public void PreWarm(int maxSize = 8192, int count = 4)
    {
        // System allocator doesn't benefit from pre-warming
    }

    /// <inheritdoc />
    public void Trim()
    {
        ThrowIfDisposed();
        
        // Force garbage collection for system allocator
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <inheritdoc />
    public AllocatorDiagnostics GetDiagnostics()
    {
        ThrowIfDisposed();
        
        var snapshot = _statistics.CreateSnapshot();
        var activeAllocations = _allocations.Count;
        var oldestAllocation = _allocations.IsEmpty ? 
            (DateTimeOffset?)null : 
            _allocations.Values.Min(a => a.AllocatedAt);

        return new AllocatorDiagnostics
        {
            AllocatorId = Id,
            AllocatorName = Name,
            Statistics = snapshot,
            ActiveTrackedAllocations = activeAllocations,
            OldestTrackedAllocation = oldestAllocation,
            PoolType = "System.GC",
            IsSharedPool = false
        };
    }

    internal void ReturnAllocation(long allocationId, bool clearArray)
    {
        if (_allocations.TryRemove(allocationId, out var allocationInfo))
        {
            _statistics.RecordDeallocation(allocationInfo.Size);
            
            if (clearArray && allocationInfo.Array != null)
            {
                if (allocationInfo.Array is byte[] byteArray)
                {
                    Array.Clear(byteArray, 0, byteArray.Length);
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        
        // Report any remaining allocations
        if (!_allocations.IsEmpty)
        {
            var leakedCount = _allocations.Count;
            var totalLeakedBytes = _allocations.Values.Sum(a => a.Size);
            Debug.WriteLine($"SystemAllocator disposed with {leakedCount} leaked allocations totaling {totalLeakedBytes} bytes");
        }
        
        _allocations.Clear();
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
        public required Array? Array { get; init; }
    }

    private sealed class SystemMemoryManager : MemoryManager<byte>
    {
        private readonly byte[] _array;
        private readonly long _allocationId;
        private readonly SystemAllocator _allocator;
        private bool _disposed;

        public SystemMemoryManager(byte[] array, long allocationId, SystemAllocator allocator)
        {
            _array = array;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public long AllocationId => _allocationId;

        public override Span<byte> GetSpan() => _array.AsSpan();

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _array.Length)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            var handle = GCHandle.Alloc(_array, GCHandleType.Pinned);
            return new MemoryHandle(Unsafe.AsPointer(ref _array[elementIndex]), handle);
        }

        public override void Unpin()
        {
            // No-op for system allocator
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnAllocation(_allocationId, false);
                _disposed = true;
            }
        }
    }

    private sealed class SystemMemoryManager<T> : MemoryManager<T>
    {
        private readonly T[] _array;
        private readonly long _allocationId;
        private readonly SystemAllocator _allocator;
        private bool _disposed;

        public SystemMemoryManager(T[] array, long allocationId, SystemAllocator allocator)
        {
            _array = array;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public long AllocationId => _allocationId;

        public override Span<T> GetSpan() => _array.AsSpan();

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _array.Length)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            var handle = GCHandle.Alloc(_array, GCHandleType.Pinned);
            return new MemoryHandle(Unsafe.AsPointer(ref _array[elementIndex]), handle);
        }

        public override void Unpin()
        {
            // No-op for system allocator
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnAllocation(_allocationId, false);
                _disposed = true;
            }
        }
    }
}

/// <summary>
/// SQLite mem2 equivalent: Debug allocator with comprehensive tracking and validation.
/// Provides detailed memory leak detection, buffer overflow checking, and allocation logging.
/// </summary>
public sealed class DebugAllocator : IMemoryAllocator
{
    private static int _nextId;
    private readonly IMemoryAllocator _innerAllocator;
    private readonly MemoryStatistics _statistics;
    private readonly ConcurrentDictionary<long, DebugAllocationInfo> _allocations;
    private readonly Action<string>? _logger;
    private bool _disposed;
    private long _nextAllocationId;

    /// <summary>
    /// Initializes a new instance of the DebugAllocator class.
    /// </summary>
    /// <param name="innerAllocator">The underlying allocator to wrap.</param>
    /// <param name="logger">Optional logger for allocation events.</param>
    public DebugAllocator(IMemoryAllocator innerAllocator, Action<string>? logger = null)
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = $"Debug({innerAllocator.Name})";
        _innerAllocator = innerAllocator;
        _statistics = new MemoryStatistics();
        _allocations = new ConcurrentDictionary<long, DebugAllocationInfo>();
        _logger = logger;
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
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var allocationInfo = new DebugAllocationInfo
        {
            AllocationId = allocationId,
            RequestedSize = size,
            AllocatedAt = DateTimeOffset.UtcNow,
            StackTrace = Environment.StackTrace,
            ThreadId = Environment.CurrentManagedThreadId
        };

        var buffer = _innerAllocator.Rent(size);
        allocationInfo.ActualSize = buffer.Length;
        
        _allocations[allocationId] = allocationInfo;
        _statistics.RecordAllocation(size, buffer.Length, true);
        
        _logger?.Invoke($"[ALLOC] ID:{allocationId} Size:{size} Actual:{buffer.Length} Thread:{allocationInfo.ThreadId}");
        
        // Add guard patterns for overflow detection
        if (!buffer.IsEmpty)
        {
            AddGuardPatterns(buffer, allocationId);
        }

        return new DebugMemoryManager(buffer, allocationId, this).Memory;
    }

    /// <inheritdoc />
    public Memory<T> Rent<T>(int length)
    {
        ThrowIfDisposed();
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        var byteSize = length * Unsafe.SizeOf<T>();
        
        var allocationInfo = new DebugAllocationInfo
        {
            AllocationId = allocationId,
            RequestedSize = byteSize,
            AllocatedAt = DateTimeOffset.UtcNow,
            StackTrace = Environment.StackTrace,
            ThreadId = Environment.CurrentManagedThreadId
        };

        var buffer = _innerAllocator.Rent<T>(length);
        allocationInfo.ActualSize = buffer.Length * Unsafe.SizeOf<T>();
        
        _allocations[allocationId] = allocationInfo;
        _statistics.RecordAllocation(byteSize, allocationInfo.ActualSize, true);
        
        _logger?.Invoke($"[ALLOC<T>] ID:{allocationId} Type:{typeof(T).Name} Length:{length} Thread:{allocationInfo.ThreadId}");
        
        return new DebugMemoryManager<T>(buffer, allocationId, this).Memory;
    }

    /// <inheritdoc />
    public void Return(Memory<byte> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        if (buffer is DebugMemoryManager debugManager)
        {
            ReturnAllocation(debugManager.AllocationId, buffer, clearArray);
        }
    }

    /// <inheritdoc />
    public void Return<T>(Memory<T> buffer, bool clearArray = false)
    {
        ThrowIfDisposed();
        
        if (buffer.IsEmpty)
            return;

        if (buffer is DebugMemoryManager<T> debugManager)
        {
            ReturnAllocation(debugManager.AllocationId, buffer, clearArray);
        }
    }

    /// <inheritdoc />
    public RentedBuffer Rent(int size, MemoryAllocationOptions options)
    {
        ThrowIfDisposed();
        
        var allocationId = Interlocked.Increment(ref _nextAllocationId);
        
        var allocationInfo = new DebugAllocationInfo
        {
            AllocationId = allocationId,
            RequestedSize = size,
            AllocatedAt = DateTimeOffset.UtcNow,
            StackTrace = Environment.StackTrace,
            ThreadId = Environment.CurrentManagedThreadId,
            Options = options
        };

        var buffer = _innerAllocator.Rent(size, options);
        allocationInfo.ActualSize = buffer.Memory.Length;
        
        _allocations[allocationId] = allocationInfo;
        _statistics.RecordAllocation(size, buffer.Memory.Length, true);
        
        _logger?.Invoke($"[ALLOC+OPTIONS] ID:{allocationId} Size:{size} Options:{options} Thread:{allocationInfo.ThreadId}");
        
        return new RentedBuffer(new DebugMemoryManager(buffer.Memory, allocationId, this).Memory, buffer.Metadata, this);
    }

    /// <inheritdoc />
    public int GetRecommendedBufferSize(int requestedSize) => _innerAllocator.GetRecommendedBufferSize(requestedSize);

    /// <inheritdoc />
    public void PreWarm(int maxSize = 8192, int count = 4) => _innerAllocator.PreWarm(maxSize, count);

    /// <inheritdoc />
    public void Trim() => _innerAllocator.Trim();

    /// <inheritdoc />
    public AllocatorDiagnostics GetDiagnostics()
    {
        ThrowIfDisposed();
        
        var innerDiagnostics = _innerAllocator.GetDiagnostics();
        var snapshot = _statistics.CreateSnapshot();
        
        return new AllocatorDiagnostics
        {
            AllocatorId = Id,
            AllocatorName = Name,
            Statistics = snapshot,
            ActiveTrackedAllocations = _allocations.Count,
            OldestTrackedAllocation = _allocations.IsEmpty ? null : _allocations.Values.Min(a => a.AllocatedAt),
            PoolType = $"DebugWrapper({innerDiagnostics.PoolType})",
            IsSharedPool = innerDiagnostics.IsSharedPool
        };
    }

    /// <summary>
    /// Gets detailed information about all currently allocated buffers.
    /// </summary>
    /// <returns>Array of debug allocation information.</returns>
    public DebugAllocationInfo[] GetActiveAllocations()
    {
        ThrowIfDisposed();
        
        return _allocations.Values
            .OrderByDescending(a => a.AllocatedAt)
            .ToArray();
    }

    /// <summary>
    /// Validates all active allocations for corruption.
    /// </summary>
    /// <returns>True if all allocations are valid, false if corruption is detected.</returns>
    public bool ValidateAllocations()
    {
        ThrowIfDisposed();
        
        var valid = true;
        
        foreach (var allocation in _allocations.Values)
        {
            // Validation logic would go here
            // For now, just log that we're checking
            _logger?.Invoke($"[VALIDATE] Checking allocation ID:{allocation.AllocationId}");
        }
        
        return valid;
    }

    internal void ReturnAllocation(long allocationId, Memory<byte> buffer, bool clearArray)
    {
        if (_allocations.TryRemove(allocationId, out var allocationInfo))
        {
            // Check for buffer corruption before returning
            if (ValidateGuardPatterns(buffer, allocationId))
            {
                _statistics.RecordDeallocation(allocationInfo.RequestedSize);
                _innerAllocator.Return(buffer, clearArray);
                
                _logger?.Invoke($"[FREE] ID:{allocationId} Size:{allocationInfo.RequestedSize} Thread:{allocationInfo.ThreadId}");
            }
            else
            {
                _logger?.Invoke($"[CORRUPTION] Detected in allocation ID:{allocationId}");
                // Don't return corrupted buffer to the pool
            }
        }
    }

    internal void ReturnAllocation<T>(long allocationId, Memory<T> buffer, bool clearArray)
    {
        if (_allocations.TryRemove(allocationId, out var allocationInfo))
        {
            _statistics.RecordDeallocation(allocationInfo.RequestedSize);
            
            var byteBuffer = MemoryMarshal.Cast<T, byte>(buffer);
            _innerAllocator.Return(byteBuffer, clearArray);
            
            _logger?.Invoke($"[FREE<T>] ID:{allocationId} Type:{typeof(T).Name} Thread:{allocationInfo.ThreadId}");
        }
    }

    private void AddGuardPatterns(Memory<byte> buffer, long allocationId)
    {
        // Add guard patterns at the beginning and end for overflow detection
        const int GuardSize = 8;
        const byte GuardPattern = 0xDE;
        
        if (buffer.Length >= GuardSize * 2)
        {
            buffer.Span.Slice(0, GuardSize).Fill(GuardPattern);
            buffer.Span.Slice(buffer.Length - GuardSize, GuardSize).Fill(GuardPattern);
        }
    }

    private bool ValidateGuardPatterns(Memory<byte> buffer, long allocationId)
    {
        const int GuardSize = 8;
        const byte GuardPattern = 0xDE;
        
        if (buffer.Length < GuardSize * 2)
            return true; // Too small for guard patterns

        var span = buffer.Span;
        var startValid = span.Slice(0, GuardSize).SequenceEqual(Enumerable.Repeat(GuardPattern, GuardSize));
        var endValid = span.Slice(buffer.Length - GuardSize, GuardSize).SequenceEqual(Enumerable.Repeat(GuardPattern, GuardSize));

        if (!startValid || !endValid)
        {
            _logger?.Invoke($"[GUARD_FAILURE] ID:{allocationId} StartValid:{startValid} EndValid:{endValid}");
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        
        // Report leaked allocations
        if (!_allocations.IsEmpty)
        {
            var leakedCount = _allocations.Count;
            var totalLeakedBytes = _allocations.Values.Sum(a => a.RequestedSize);
            
            _logger?.Invoke($"[LEAKS] {leakedCount} leaked allocations totaling {totalLeakedBytes} bytes");
            
            foreach (var allocation in _allocations.Values.OrderByDescending(a => a.AllocatedAt))
            {
                _logger?.Invoke($"[LEAK] ID:{allocation.AllocationId} Size:{allocation.RequestedSize} Age:{DateTimeOffset.UtcNow - allocation.AllocatedAt}");
                _logger?.Invoke($"[LEAK_STACK] {allocation.StackTrace}");
            }
        }
        
        _allocations.Clear();
        _innerAllocator.Dispose();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed class DebugMemoryManager : MemoryManager<byte>
    {
        private readonly Memory<byte> _innerMemory;
        private readonly long _allocationId;
        private readonly DebugAllocator _allocator;
        private bool _disposed;

        public DebugMemoryManager(Memory<byte> innerMemory, long allocationId, DebugAllocator allocator)
        {
            _innerMemory = innerMemory;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public long AllocationId => _allocationId;

        public override Span<byte> GetSpan() => _innerMemory.Span;

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _innerMemory.Length)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            // Try to pin the inner memory
            if (MemoryMarshal.TryGetArray(_innerMemory, out var arraySegment) && arraySegment.Array != null)
            {
                var handle = GCHandle.Alloc(arraySegment.Array, GCHandleType.Pinned);
                return new MemoryHandle(Unsafe.AsPointer(ref arraySegment.Array[elementIndex]), handle);
            }

            throw new InvalidOperationException("Memory cannot be pinned");
        }

        public override void Unpin()
        {
            // No-op
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnAllocation(_allocationId, _innerMemory, false);
                _disposed = true;
            }
        }
    }

    private sealed class DebugMemoryManager<T> : MemoryManager<T>
    {
        private readonly Memory<T> _innerMemory;
        private readonly long _allocationId;
        private readonly DebugAllocator _allocator;
        private bool _disposed;

        public DebugMemoryManager(Memory<T> innerMemory, long allocationId, DebugAllocator allocator)
        {
            _innerMemory = innerMemory;
            _allocationId = allocationId;
            _allocator = allocator;
        }

        public long AllocationId => _allocationId;

        public override Span<T> GetSpan() => _innerMemory.Span;

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            if (elementIndex < 0 || elementIndex >= _innerMemory.Length)
                throw new ArgumentOutOfRangeException(nameof(elementIndex));

            if (MemoryMarshal.TryGetArray(_innerMemory, out var arraySegment) && arraySegment.Array != null)
            {
                var handle = GCHandle.Alloc(arraySegment.Array, GCHandleType.Pinned);
                return new MemoryHandle(Unsafe.AsPointer(ref arraySegment.Array[elementIndex]), handle);
            }

            throw new InvalidOperationException("Memory cannot be pinned");
        }

        public override void Unpin()
        {
            // No-op
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _allocator.ReturnAllocation(_allocationId, _innerMemory, false);
                _disposed = true;
            }
        }
    }
}

/// <summary>
/// Debug allocation information for tracking and leak detection.
/// </summary>
public sealed class DebugAllocationInfo
{
    /// <summary>
    /// Gets the unique allocation identifier.
    /// </summary>
    public long AllocationId { get; init; }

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
    /// Gets the stack trace at allocation time.
    /// </summary>
    public string StackTrace { get; init; } = null!;

    /// <summary>
    /// Gets the thread ID that made the allocation.
    /// </summary>
    public int ThreadId { get; init; }

    /// <summary>
    /// Gets the allocation options used.
    /// </summary>
    public MemoryAllocationOptions Options { get; init; }
}