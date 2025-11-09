using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Buffers;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using SharpQLite.Memory;

namespace SharpQLite.BTree
{
    /// <summary>
    /// High-performance memory manager optimized for B-tree operations
    /// Uses pooled memory, zero-copy operations, and SIMD optimizations where applicable
    /// </summary>
    public sealed class BTreeMemoryManager : IMemoryManager, IDisposable
    {
        private readonly ArrayPool<byte> _arrayPool;
        private readonly MemoryPool<byte> _memoryPool;
        private readonly ConcurrentDictionary<int, ConcurrentQueue<Memory<byte>>> _pooledMemories;
        private readonly ConcurrentDictionary<int, int> _poolStatistics;
        private readonly int _maxPoolSize;
        private volatile bool _disposed;

        /// <summary>
        /// Gets the total number of bytes allocated
        /// </summary>
        public long TotalAllocatedBytes { get; private set; }

        /// <summary>
        /// Gets the total number of bytes in pools
        /// </summary>
        public long PooledBytes { get; private set; }

        /// <summary>
        /// Gets the cache hit ratio
        /// </summary>
        public double CacheHitRatio { get; private set; }

        /// <summary>
        /// Gets the current memory usage statistics
        /// </summary>
        public MemoryStatistics CurrentStatistics => CreateMemoryStatistics();

        /// <summary>
        /// Gets the memory allocator instance
        /// </summary>
        public IMemoryAllocator Allocator { get; }

        /// <summary>
        /// Gets whether memory pressure handling is enabled
        /// </summary>
        public bool IsPressureHandlingEnabled { get; private set; } = true;

        /// <summary>
        /// Initializes a new B-Tree memory manager
        /// </summary>
        /// <param name="maxPoolSize">Maximum size for each memory pool</param>
        public BTreeMemoryManager(int maxPoolSize = 100)
        {
            _arrayPool = ArrayPool<byte>.Shared;
            _memoryPool = MemoryPool<byte>.Shared;
            _pooledMemories = new ConcurrentDictionary<int, ConcurrentQueue<Memory<byte>>>();
            _poolStatistics = new ConcurrentDictionary<int, int>();
            _maxPoolSize = maxPoolSize;
            Allocator = new SimpleMemoryAllocator();
        }

        /// <summary>
        /// Allocates memory for B-tree operations
        /// </summary>
        /// <param name="size">Size in bytes to allocate</param>
        /// <returns>Allocated memory</returns>
        public Memory<byte>? Allocate(int size)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BTreeMemoryManager));

            if (size <= 0)
                return Memory<byte>.Empty;

            // Try to get from pool first
            if (_pooledMemories.TryGetValue(size, out var queue) && queue.TryDequeue(out var pooledMemory))
            {
                Interlocked.Decrement(ref _poolStatistics[size]);
                UpdateCacheHitRatio(true);
                return pooledMemory;
            }

            UpdateCacheHitRatio(false);

            // Allocate new memory
            if (size <= 4096) // Use ArrayPool for smaller allocations
            {
                var array = _arrayPool.Rent(size);
                TotalAllocatedBytes += size;
                return array.AsMemory(0, size);
            }
            else // Use MemoryPool for larger allocations
            {
                var memory = _memoryPool.Rent(size);
                TotalAllocatedBytes += size;
                return memory;
            }
        }

        /// <summary>
        /// Deallocates memory back to the pool
        /// </summary>
        /// <param name="memory">Memory to deallocate</param>
        public void Deallocate(Memory<byte> memory)
        {
            if (_disposed || memory.IsEmpty)
                return;

            var size = memory.Length;

            // Return to pool if under size limit
            if (size <= 65536 && _poolStatistics.TryGetValue(size, out var count) && count < _maxPoolSize)
            {
                var queue = _pooledMemories.GetOrAdd(size, _ => new ConcurrentQueue<Memory<byte>>());
                queue.Enqueue(memory);
                Interlocked.Increment(ref _poolStatistics[size]);
                PooledBytes += size;
                return;
            }

            // Return to underlying pool
            if (size <= 4096)
            {
                if (memory is Memory<byte> arrayMemory &&
                    MemoryMarshal.TryGetArray(arrayMemory, out var arraySegment))
                {
                    _arrayPool.Return(arraySegment.Array);
                    TotalAllocatedBytes -= size;
                }
            }
            else
            {
                if (memory is IMemoryOwner<byte> owner)
                {
                    owner.Dispose();
                    TotalAllocatedBytes -= size;
                }
            }
        }

        /// <summary>
        /// Creates a memory owner for B-tree operations
        /// </summary>
        /// <param name="size">Size in bytes</param>
        /// <returns>Memory owner</returns>
        public IMemoryOwner<byte> CreateOwner(int size)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BTreeMemoryManager));

            return new BTreeMemoryOwner(this, size);
        }

        /// <summary>
        /// Optimizes memory pools by removing unused entries
        /// </summary>
        public void OptimizePools()
        {
            if (_disposed) return;

            foreach (var kvp in _pooledMemories)
            {
                var size = kvp.Key;
                var queue = kvp.Value;

                // Keep only half of the entries in the pool
                var targetCount = Math.Max(1, _maxPoolSize / 2);
                while (queue.Count > targetCount && queue.TryDequeue(out var memory))
                {
                    Deallocate(memory);
                    Interlocked.Decrement(ref _poolStatistics[size]);
                }
            }
        }

        /// <summary>
        /// Gets memory usage statistics
        /// </summary>
        /// <returns>Memory usage information</returns>
        public BTreeMemoryStatistics GetStatistics()
        {
            var pooledCount = 0;
            foreach (var count in _poolStatistics.Values)
            {
                pooledCount += count;
            }

            return new BTreeMemoryStatistics
            {
                TotalAllocatedBytes = TotalAllocatedBytes,
                PooledBytes = PooledBytes,
                PooledItemCount = pooledCount,
                CacheHitRatio = CacheHitRatio,
                PoolCount = _pooledMemories.Count
            };
        }

        private void UpdateCacheHitRatio(bool hit)
        {
            // Simple exponential moving average for cache hit ratio
            const double alpha = 0.1;
            CacheHitRatio = CacheHitRatio * (1 - alpha) + (hit ? 1.0 : 0.0) * alpha;
        }

        /// <summary>
        /// Allocates memory asynchronously
        /// </summary>
        /// <param name="size">Size in bytes to allocate</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Memory block if allocation succeeded</returns>
        public Task<Memory<byte>?> AllocateAsync(int size, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Allocate(size));
        }

        /// <summary>
        /// Releases memory back to the pool
        /// </summary>
        /// <param name="memory">Memory block to release</param>
        public void Release(Memory<byte> memory)
        {
            Deallocate(memory);
        }

        /// <summary>
        /// Forces garbage collection and memory cleanup
        /// </summary>
        /// <param name="generation">GC generation to collect (-1 for all)</param>
        /// <param name="blocking">Whether to block until collection completes</param>
        /// <param name="compacting">Whether to compact the heap</param>
        public void ForceCleanup(int generation = -1, bool blocking = false, bool compacting = false)
        {
            OptimizePools();
            if (blocking)
            {
                GC.Collect(generation, GCCollectionMode.Forced, compacting, blocking);
                GC.WaitForPendingFinalizers();
            }
        }

        /// <summary>
        /// Handles memory pressure events
        /// </summary>
        /// <param name="pressureLevel">Memory pressure level (0-100)</param>
        /// <returns>True if pressure was handled successfully</returns>
        public Task<bool> HandleMemoryPressureAsync(int pressureLevel)
        {
            if (pressureLevel > 80)
            {
                OptimizePools();
            }
            return Task.FromResult(true);
        }

        /// <summary>
        /// Configures memory management settings
        /// </summary>
        /// <param name="configuration">Configuration settings</param>
        public void Configure(MemoryManagerConfiguration configuration)
        {
            IsPressureHandlingEnabled = configuration.EnablePressureMonitoring;
        }

        /// <summary>
        /// Resets the memory manager to initial state
        /// </summary>
        /// <param name="force">Force immediate reset</param>
        /// <param name="cancellationToken">Cancellation token</param>
        public Task ResetAsync(bool force = false, CancellationToken cancellationToken = default)
        {
            OptimizePools();
            return Task.CompletedTask;
        }

        private MemoryStatistics CreateMemoryStatistics()
        {
            return new MemoryStatistics
            {
                CurrentAllocatedBytes = TotalAllocatedBytes,
                TotalAllocations = 0, // Would need to track this
                TotalDeallocations = 0 // Would need to track this
            };
        }

        /// <summary>
        /// Disposes the memory manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            // Clear all pools
            foreach (var queue in _pooledMemories.Values)
            {
                while (queue.TryDequeue(out var memory))
                {
                    Deallocate(memory);
                }
            }

            _pooledMemories.Clear();
            _poolStatistics.Clear();
            _disposed = true;
        }

        /// <summary>
        /// Memory owner implementation for B-tree operations
        /// </summary>
        private sealed class BTreeMemoryOwner : IMemoryOwner<byte>
        {
            private readonly BTreeMemoryManager _manager;
            private readonly Memory<byte> _memory;
            private bool _disposed;

            public BTreeMemoryOwner(BTreeMemoryManager manager, int size)
            {
                _manager = manager;
                _memory = manager.Allocate(size);
            }

            public Memory<byte> Memory
            {
                get
                {
                    if (_disposed)
                        throw new ObjectDisposedException(nameof(BTreeMemoryOwner));
                    return _memory;
                }
            }

            public void Dispose()
            {
                if (_disposed) return;

                _manager.Deallocate(_memory);
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// High-performance page allocator with free-list management and fragmentation reduction
    /// </summary>
    public sealed class BTreePageAllocator : IPageAllocator, IDisposable
    {
        private readonly ConcurrentQueue<Pgno> _freePages;
        private readonly ConcurrentDictionary<Pgno, DateTime> _pageTimestamps;
        private readonly ReaderWriterLockSlim _allocationLock;
        private Pgno _nextPageNumber;
        private volatile bool _disposed;

        /// <summary>
        /// Gets the total number of allocated pages
        /// </summary>
        public int TotalAllocatedPages { get; private set; }

        /// <summary>
        /// Gets the number of free pages available
        /// </summary>
        public int FreePageCount => _freePages.Count;

        /// <summary>
        /// Gets the allocation statistics
        /// </summary>
        public PageAllocationStatistics Statistics => new PageAllocationStatistics
        {
            TotalAllocatedPages = TotalAllocatedPages,
            FreePageCount = FreePageCount,
            AllocationCount => _allocationCount,
            FreeCount => _freeCount
        };

        private long _allocationCount;
        private long _freeCount;

        /// <summary>
        /// Initializes a new B-Tree page allocator
        /// </summary>
        /// <param name="startPageNumber">Starting page number for allocations</param>
        public BTreePageAllocator(Pgno startPageNumber = default)
        {
            _freePages = new ConcurrentQueue<Pgno>();
            _pageTimestamps = new ConcurrentDictionary<Pgno, DateTime>();
            _allocationLock = new ReaderWriterLockSlim();
            _nextPageNumber = startPageNumber.IsValid ? startPageNumber : new Pgno(2); // Start after root page
        }

        /// <summary>
        /// Allocates a new page
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The allocated page number</returns>
        public async Task<Pgno> AllocatePageAsync(CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BTreePageAllocator));

            await Task.Yield(); // Ensure async behavior

            _allocationLock.EnterWriteLock();
            try
            {
                // Try to reuse a free page first
                if (_freePages.TryDequeue(out var freePage))
                {
                    _pageTimestamps[freePage] = DateTime.UtcNow;
                    Interlocked.Increment(ref _allocationCount);
                    return freePage;
                }

                // Allocate new page
                var newPage = _nextPageNumber;
                _nextPageNumber = new Pgno(_nextPageNumber.Value + 1);
                _pageTimestamps[newPage] = DateTime.UtcNow;

                TotalAllocatedPages++;
                Interlocked.Increment(ref _allocationCount);

                return newPage;
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Tries to free a page
        /// </summary>
        /// <param name="pageNum">The page number to free</param>
        /// <returns>True if the page was freed</returns>
        public bool TryFreePage(Pgno pageNum)
        {
            if (_disposed || !pageNum.IsValid)
                return false;

            _allocationLock.EnterWriteLock();
            try
            {
                if (_pageTimestamps.TryRemove(pageNum, out _))
                {
                    _freePages.Enqueue(pageNum);
                    Interlocked.Increment(ref _freeCount);
                    return true;
                }
                return false;
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Allocates a specific page number (for root pages, etc.)
        /// </summary>
        /// <param name="pageNum">The specific page number to allocate</param>
        /// <returns>True if the page was allocated</returns>
        public bool TryAllocateSpecificPage(Pgno pageNum)
        {
            if (_disposed || !pageNum.IsValid)
                return false;

            _allocationLock.EnterWriteLock();
            try
            {
                if (!_pageTimestamps.ContainsKey(pageNum))
                {
                    _pageTimestamps[pageNum] = DateTime.UtcNow;

                    // Update next page number if needed
                    if (pageNum.Value >= _nextPageNumber.Value)
                    {
                        _nextPageNumber = new Pgno(pageNum.Value + 1);
                    }

                    TotalAllocatedPages++;
                    Interlocked.Increment(ref _allocationCount);
                    return true;
                }
                return false;
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets the age of a page (time since allocation)
        /// </summary>
        /// <param name="pageNum">The page number</param>
        /// <returns>Age of the page, or null if page not found</returns>
        public TimeSpan? GetPageAge(Pgno pageNum)
        {
            if (_pageTimestamps.TryGetValue(pageNum, out var timestamp))
            {
                return DateTime.UtcNow - timestamp;
            }
            return null;
        }

        /// <summary>
        /// Frees pages that are older than the specified age
        /// </summary>
        /// <param name="maxAge">Maximum age before pages are considered for freeing</param>
        /// <returns>Number of pages freed</returns>
        public int FreeOldPages(TimeSpan maxAge)
        {
            if (_disposed) return 0;

            var cutoffTime = DateTime.UtcNow - maxAge;
            var freedCount = 0;

            _allocationLock.EnterWriteLock();
            try
            {
                var pagesToFree = new List<Pgno>();

                foreach (var kvp in _pageTimestamps)
                {
                    if (kvp.Value < cutoffTime)
                    {
                        pagesToFree.Add(kvp.Key);
                    }
                }

                foreach (var page in pagesToFree)
                {
                    if (_pageTimestamps.TryRemove(page, out _))
                    {
                        _freePages.Enqueue(page);
                        freedCount++;
                    }
                }

                return freedCount;
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Defragments the free page list
        /// </summary>
        /// <returns>Number of pages reordered</returns>
        public int DefragmentFreeList()
        {
            if (_disposed) return 0;

            _allocationLock.EnterWriteLock();
            try
            {
                var freePages = new List<Pgno>();
                while (_freePages.TryDequeue(out var page))
                {
                    freePages.Add(page);
                }

                freePages.Sort();

                foreach (var page in freePages)
                {
                    _freePages.Enqueue(page);
                }

                return freePages.Count;
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Resets the allocator (for testing purposes)
        /// </summary>
        public void Reset()
        {
            if (_disposed) return;

            _allocationLock.EnterWriteLock();
            try
            {
                while (_freePages.TryDequeue(out _)) { }
                _pageTimestamps.Clear();
                _nextPageNumber = new Pgno(2);
                TotalAllocatedPages = 0;
                Interlocked.Exchange(ref _allocationCount, 0);
                Interlocked.Exchange(ref _freeCount, 0);
            }
            finally
            {
                _allocationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Disposes the page allocator
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _allocationLock?.Dispose();
            _freePages.Clear();
            _pageTimestamps.Clear();
            _disposed = true;
        }
    }

    /// <summary>
    /// Memory usage statistics for B-tree operations
    /// </summary>
    public sealed class BTreeMemoryStatistics
    {
        /// <summary>
        /// Gets the total allocated bytes
        /// </summary>
        public long TotalAllocatedBytes { get; init; }

        /// <summary>
        /// Gets the total pooled bytes
        /// </summary>
        public long PooledBytes { get; init; }

        /// <summary>
        /// Gets the number of pooled items
        /// </summary>
        public int PooledItemCount { get; init; }

        /// <summary>
        /// Gets the cache hit ratio (0.0 to 1.0)
        /// </summary>
        public double CacheHitRatio { get; init; }

        /// <summary>
        /// Gets the number of memory pools
        /// </summary>
        public int PoolCount { get; init; }

        /// <summary>
        /// Gets the memory efficiency percentage
        /// </summary>
        public double MemoryEfficiency => TotalAllocatedBytes > 0
            ? (PooledBytes * 100.0 / TotalAllocatedBytes)
            : 0.0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Memory: {TotalAllocatedBytes:N0} allocated, {PooledBytes:N0} pooled, {CacheHitRatio:P1} hit ratio";
        }
    }

    /// <summary>
    /// Page allocation statistics
    /// </summary>
    public sealed class PageAllocationStatistics
    {
        /// <summary>
        /// Gets the total allocated pages
        /// </summary>
        public int TotalAllocatedPages { get; init; }

        /// <summary>
        /// Gets the number of free pages
        /// </summary>
        public int FreePageCount { get; init; }

        /// <summary>
        /// Gets the total allocation count
        /// </summary>
        public long AllocationCount { get; init; }

        /// <summary>
        /// Gets the total free count
        /// </summary>
        public long FreeCount { get; init; }

        /// <summary>
        /// Gets the page utilization percentage
        /// </summary>
        public double PageUtilization => TotalAllocatedPages > 0
            ? ((TotalAllocatedPages - FreePageCount) * 100.0 / TotalAllocatedPages)
            : 0.0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Pages: {TotalAllocatedPages} total, {FreePageCount} free, {PageUtilization:P1} utilized";
        }
    }

    /// <summary>
    /// SIMD-optimized utilities for B-tree operations
    /// </summary>
    public static class BTreeSimdHelpers
    {
        /// <summary>
        /// Optimized key comparison using SIMD where available
        /// </summary>
        /// <param name="key1">First key</param>
        /// <param name="key2">Second key</param>
        /// <returns>Comparison result (-1, 0, 1)</returns>
        public static int CompareKeysSimd(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            // Fallback to regular comparison for now
            // In a full implementation, this would use System.Numerics.Vector<T>
            // for SIMD-accelerated comparison
            return CompareKeysScalar(key1, key2);
        }

        /// <summary>
        /// Scalar key comparison (fallback)
        /// </summary>
        private static int CompareKeysScalar(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            var minLength = Math.Min(key1.Length, key2.Length);
            for (int i = 0; i < minLength; i++)
            {
                var cmp = key1[i].CompareTo(key2[i]);
                if (cmp != 0) return cmp;
            }
            return key1.Length.CompareTo(key2.Length);
        }

        /// <summary>
        /// Optimized memory copy for B-tree operations
        /// </summary>
        /// <param name="source">Source memory</param>
        /// <param name="destination">Destination memory</param>
        public static void FastCopy(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            source.CopyTo(destination);
        }
    }

    /// <summary>
    /// Simple memory allocator implementation for BTreeMemoryManager
    /// </summary>
    internal sealed class SimpleMemoryAllocator : IMemoryAllocator
    {
        private static int _nextId = 1;
        private bool _disposed;
        private long _allocationIdCounter = 0;

        public int Id { get; } = Interlocked.Increment(ref _nextId);
        public string Name { get; } = "SimpleArrayPool";
        public MemoryStatistics Statistics { get; } = new MemoryStatistics();

        public Memory<byte> Allocate(int size)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SimpleMemoryAllocator));
            return ArrayPool<byte>.Shared.Rent(size).AsMemory(0, size);
        }

        public void Deallocate(Memory<byte> memory)
        {
            if (_disposed || memory.IsEmpty) return;

            if (MemoryMarshal.TryGetArray(memory, out var arraySegment))
            {
                ArrayPool<byte>.Shared.Return(arraySegment.Array);
            }
        }

        public Memory<byte> Rent(int size)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SimpleMemoryAllocator));
            return ArrayPool<byte>.Shared.Rent(size).AsMemory(0, size);
        }

        public Memory<T> Rent<T>(int length)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SimpleMemoryAllocator));
            if (typeof(T) == typeof(byte))
            {
                var byteArray = ArrayPool<byte>.Shared.Rent(length);
                return MemoryMarshal.Cast<byte, T>(byteArray.AsMemory(0, length));
            }
            throw new NotSupportedException("Only byte arrays are supported by SimpleMemoryAllocator");
        }

        public void Return(Memory<byte> buffer, bool clearArray = false)
        {
            if (_disposed || buffer.IsEmpty) return;

            if (MemoryMarshal.TryGetArray(buffer, out var arraySegment))
            {
                ArrayPool<byte>.Shared.Return(arraySegment.Array, clearArray);
            }
        }

        public void Return<T>(Memory<T> buffer, bool clearArray = false)
        {
            if (_disposed || buffer.IsEmpty) return;

            if (typeof(T) == typeof(byte))
            {
                var byteMemory = MemoryMarshal.Cast<T, byte>(buffer);
                Return(byteMemory, clearArray);
            }
        }

        public RentedBuffer Rent(int size, MemoryAllocationOptions options)
        {
            var memory = Rent(size);
            if (options.HasFlag(MemoryAllocationOptions.Clear))
            {
                memory.Span.Clear();
            }

            var metadata = new AllocationMetadata(
                options,
                size,
                memory.Length,
                Interlocked.Increment(ref _allocationIdCounter));

            return new RentedBuffer(memory, metadata, this);
        }

        public int GetRecommendedBufferSize(int requestedSize)
        {
            // Align to common pool sizes
            if (requestedSize <= 16) return 16;
            if (requestedSize <= 32) return 32;
            if (requestedSize <= 64) return 64;
            if (requestedSize <= 128) return 128;
            if (requestedSize <= 256) return 256;
            if (requestedSize <= 512) return 512;
            if (requestedSize <= 1024) return 1024;
            if (requestedSize <= 2048) return 2048;
            if (requestedSize <= 4096) return 4096;

            // For larger sizes, round up to nearest 4KB
            return ((requestedSize + 4095) / 4096) * 4096;
        }

        public void PreWarm(int maxSize = 8192, int count = 4)
        {
            // Simple pre-warm strategy - allocate and immediately return common sizes
            var commonSizes = new[] { 64, 128, 256, 512, 1024, 2048, 4096 };
            foreach (var size in commonSizes)
            {
                if (size > maxSize) continue;

                for (int i = 0; i < count; i++)
                {
                    var buffer = Rent(size);
                    Return(buffer);
                }
            }
        }

        public void Trim()
        {
            // Force garbage collection to help clean up pools
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        public AllocatorDiagnostics GetDiagnostics()
        {
            return new AllocatorDiagnostics
            {
                AllocatorId = Id,
                AllocatorName = Name,
                TotalRented = 0,
                TotalReturned = 0,
                CurrentOutstanding = 0,
                PoolHitRatio = 0.0,
                AverageRentalTime = TimeSpan.Zero
            };
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Trim();
        }
    }
}