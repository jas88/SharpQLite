using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SharpQLite.Memory;

/// <summary>
/// High-performance page cache management using ReadOnlyMemory&lt;byte&gt; for efficient database page storage.
/// Implements SQLite-style page caching with LRU eviction, pinning, and zero-copy operations.
/// </summary>
public sealed class PageCache : IDisposable
{
    private readonly ConcurrentDictionary<long, CacheEntry> _cache;
    private readonly LinkedList<long> _lruList;
    private readonly ReaderWriterLockSlim _cacheLock;
    private readonly IMemoryAllocator _allocator;
    private readonly int _pageSize;
    private readonly int _maxPages;
    private readonly long _maxMemoryBytes;
    private readonly TimeSpan _pageLifetime;
    private readonly Timer _cleanupTimer;
    private readonly object _disposalLock = new();
    
    private long _currentPages;
    private long _currentMemoryBytes;
    private long _totalHits;
    private long _totalMisses;
    private long _totalEvictions;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the PageCache class.
    /// </summary>
    /// <param name="pageSize">Size of each page in bytes.</param>
    /// <param name="maxPages">Maximum number of pages to cache.</param>
    /// <param name="allocator">Memory allocator for page storage.</param>
    /// <param name="pageLifetime">Default page lifetime before eviction.</param>
    public PageCache(
        int pageSize = 4096,
        int maxPages = 1000,
        IMemoryAllocator? allocator = null,
        TimeSpan? pageLifetime = null)
    {
        if (pageSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        if (maxPages <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxPages));

        _pageSize = pageSize;
        _maxPages = maxPages;
        _maxMemoryBytes = maxPages * pageSize;
        _pageLifetime = pageLifetime ?? TimeSpan.FromMinutes(10);
        _allocator = allocator ?? new ArrayPoolAllocator();
        
        _cache = new ConcurrentDictionary<long, CacheEntry>();
        _lruList = new LinkedList<long>();
        _cacheLock = new ReaderWriterLockSlim();
        
        _cleanupTimer = new Timer(
            PerformCleanup,
            null,
            _pageLifetime,
            _pageLifetime);
    }

    /// <summary>
    /// Gets the page size in bytes.
    /// </summary>
    public int PageSize => _pageSize;

    /// <summary>
    /// Gets the maximum number of pages that can be cached.
    /// </summary>
    public int MaxPages => _maxPages;

    /// <summary>
    /// Gets the current number of cached pages.
    /// </summary>
    public int CurrentPages => (int)Volatile.Read(ref _currentPages);

    /// <summary>
    /// Gets the current memory usage in bytes.
    /// </summary>
    public long CurrentMemoryUsage => Volatile.Read(ref _currentMemoryBytes);

    /// <summary>
    /// Gets the cache hit ratio as a percentage.
    /// </summary>
    public double HitRatio
    {
        get
        {
            var total = _totalHits + _totalMisses;
            return total > 0 ? (double)_totalHits / total * 100 : 0;
        }
    }

    /// <summary>
    /// Gets the total number of cache hits.
    /// </summary>
    public long TotalHits => Volatile.Read(ref _totalHits);

    /// <summary>
    /// Gets the total number of cache misses.
    /// </summary>
    public long TotalMisses => Volatile.Read(ref _totalMisses);

    /// <summary>
    /// Gets the total number of evictions.
    /// </summary>
    public long TotalEvictions => Volatile.Read(ref _totalEvictions);

    /// <summary>
    /// Retrieves a page from the cache.
    /// </summary>
    /// <param name="pageNumber">The page number to retrieve.</param>
    /// <returns>The cached page data, or null if not found.</returns>
    public CachedPage? GetPage(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            _cacheLock.EnterUpgradeableReadLock();
            try
            {
                // Check if page has expired
                if (DateTimeOffset.UtcNow - entry.LastAccessed > _pageLifetime)
                {
                    // Page expired, remove it
                    if (_cache.TryRemove(pageNumber, out _))
                    {
                        RemoveFromLruList(pageNumber);
                        Interlocked.Decrement(ref _currentPages);
                        Interlocked.Add(ref _currentMemoryBytes, -entry.Data.Length);
                    }
                    
                    Interlocked.Increment(ref _totalMisses);
                    return null;
                }

                // Update access time and move to front of LRU list
                _cacheLock.EnterWriteLock();
                try
                {
                    entry.LastAccessed = DateTimeOffset.UtcNow;
                    entry.AccessCount++;
                    MoveToFrontOfLruList(pageNumber);
                }
                finally
                {
                    _cacheLock.ExitWriteLock();
                }

                Interlocked.Increment(ref _totalHits);
                return new CachedPage(pageNumber, entry.Data, entry.IsDirty, entry.AccessCount, entry.LastAccessed);
            }
            finally
            {
                _cacheLock.ExitUpgradeableReadLock();
            }
        }

        Interlocked.Increment(ref _totalMisses);
        return null;
    }

    /// <summary>
    /// Stores a page in the cache.
    /// </summary>
    /// <param name="pageNumber">The page number.</param>
    /// <param name="data">The page data.</param>
    /// <param name="isDirty">Whether the page is dirty (modified).</param>
    /// <param name="pin">Whether to pin the page to prevent eviction.</param>
    /// <returns>The cached page information.</returns>
    public CachedPage StorePage(long pageNumber, ReadOnlyMemory<byte> data, bool isDirty = false, bool pin = false)
    {
        ThrowIfDisposed();

        if (data.Length != _pageSize)
            throw new ArgumentException($"Page data must be exactly {_pageSize} bytes", nameof(data));

        // Ensure we have space for the new page
        EnsureSpace();

        var entry = new CacheEntry
        {
            PageNumber = pageNumber,
            Data = data,
            IsDirty = isDirty,
            IsPinned = pin,
            CreatedAt = DateTimeOffset.UtcNow,
            LastAccessed = DateTimeOffset.UtcNow,
            AccessCount = 1
        };

        _cache.AddOrUpdate(pageNumber, entry, (_, existing) =>
        {
            // Update existing entry
            existing.Data = data;
            existing.IsDirty = isDirty;
            existing.IsPinned = pin;
            existing.LastAccessed = DateTimeOffset.UtcNow;
            existing.AccessCount++;
            return existing;
        });

        // Update LRU list
        _cacheLock.EnterWriteLock();
        try
        {
            MoveToFrontOfLruList(pageNumber);
        }
        finally
        {
            _cacheLock.ExitWriteLock();
        }

        // Update statistics
        if (!_cache.TryGetValue(pageNumber, out var existingEntry))
        {
            Interlocked.Increment(ref _currentPages);
            Interlocked.Add(ref _currentMemoryBytes, data.Length);
        }

        return new CachedPage(pageNumber, data, isDirty, 1, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Stores a writable page in the cache.
    /// </summary>
    /// <param name="pageNumber">The page number.</param>
    /// <param name="isDirty">Whether the page is initially dirty.</param>
    /// <param name="pin">Whether to pin the page.</param>
    /// <returns>A writable cached page.</returns>
    public WritableCachedPage GetWritablePage(long pageNumber, bool isDirty = false, bool pin = false)
    {
        ThrowIfDisposed();

        // Check if page already exists
        var existingPage = GetPage(pageNumber);
        if (existingPage != null)
        {
            return new WritableCachedPage(existingPage, this);
        }

        // Allocate new page
        var buffer = _allocator.Rent(_pageSize);
        buffer.Span.Clear(); // Initialize with zeros

        // Store the new page
        var page = StorePage(pageNumber, buffer, isDirty, pin);
        
        return new WritableCachedPage(page, this, buffer);
    }

    /// <summary>
    /// Marks a page as dirty (modified).
    /// </summary>
    /// <param name="pageNumber">The page number to mark as dirty.</param>
    /// <returns>True if the page was found and marked as dirty.</returns>
    public bool MarkDirty(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            entry.IsDirty = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Marks a page as clean (unmodified).
    /// </summary>
    /// <param name="pageNumber">The page number to mark as clean.</param>
    /// <returns>True if the page was found and marked as clean.</returns>
    public bool MarkClean(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            entry.IsDirty = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Pins a page to prevent eviction.
    /// </summary>
    /// <param name="pageNumber">The page number to pin.</param>
    /// <returns>True if the page was found and pinned.</returns>
    public bool PinPage(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            entry.IsPinned = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Unpins a page to allow eviction.
    /// </summary>
    /// <param name="pageNumber">The page number to unpin.</param>
    /// <returns>True if the page was found and unpinned.</returns>
    public bool UnpinPage(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            entry.IsPinned = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes a page from the cache.
    /// </summary>
    /// <param name="pageNumber">The page number to remove.</param>
    /// <returns>True if the page was found and removed.</returns>
    public bool RemovePage(long pageNumber)
    {
        ThrowIfDisposed();

        if (_cache.TryRemove(pageNumber, out var entry))
        {
            _cacheLock.EnterWriteLock();
            try
            {
                RemoveFromLruList(pageNumber);
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }

            Interlocked.Decrement(ref _currentPages);
            Interlocked.Add(ref _currentMemoryBytes, -entry.Data.Length);

            // Return memory to allocator if applicable
            if (entry.Data is IMemoryOwner<byte> owner)
            {
                owner.Dispose();
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Flushes all dirty pages to a writer function.
    /// </summary>
    /// <param name="writer">Function to write dirty pages.</param>
    /// <returns>The number of pages flushed.</returns>
    public int FlushDirtyPages(Func<long, ReadOnlyMemory<byte>, Task> writer)
    {
        ThrowIfDisposed();

        var flushedCount = 0;
        var dirtyPages = _cache.Values.Where(entry => entry.IsDirty).ToArray();

        foreach (var entry in dirtyPages)
        {
            try
            {
                writer(entry.PageNumber, entry.Data).GetAwaiter().GetResult();
                entry.IsDirty = false;
                flushedCount++;
            }
            catch (Exception ex)
            {
                // Log error but continue with other pages
                Debug.WriteLine($"Failed to flush page {entry.PageNumber}: {ex.Message}");
            }
        }

        return flushedCount;
    }

    /// <summary>
    /// Clears all pages from the cache.
    /// </summary>
    public void Clear()
    {
        ThrowIfDisposed();

        _cacheLock.EnterWriteLock();
        try
        {
            var pageNumbers = _cache.Keys.ToArray();
            
            foreach (var pageNumber in pageNumbers)
            {
                if (_cache.TryRemove(pageNumber, out var entry))
                {
                    // Return memory to allocator if applicable
                    if (entry.Data is IMemoryOwner<byte> owner)
                    {
                        owner.Dispose();
                    }
                }
            }

            _lruList.Clear();
            Interlocked.Exchange(ref _currentPages, 0);
            Interlocked.Exchange(ref _currentMemoryBytes, 0);
        }
        finally
        {
            _cacheLock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Gets cache statistics.
    /// </summary>
    /// <returns>Cache statistics information.</returns>
    public CacheStatistics GetStatistics()
    {
        ThrowIfDisposed();

        var pageCount = CurrentPages;
        var memoryUsage = CurrentMemoryUsage;
        var dirtyPages = _cache.Values.Count(entry => entry.IsDirty);
        var pinnedPages = _cache.Values.Count(entry => entry.IsPinned);

        return new CacheStatistics
        {
            PageSize = _pageSize,
            MaxPages = _maxPages,
            CurrentPages = pageCount,
            CurrentMemoryUsage = memoryUsage,
            TotalHits = TotalHits,
            TotalMisses = TotalMisses,
            HitRatio = HitRatio,
            TotalEvictions = TotalEvictions,
            DirtyPages = dirtyPages,
            PinnedPages = pinnedPages,
            MemoryUtilization = (double)memoryUsage / _maxMemoryBytes * 100
        };
    }

    /// <summary>
    /// Forces cleanup of expired pages and memory pressure handling.
    /// </summary>
    public void ForceCleanup()
    {
        ThrowIfDisposed();
        PerformCleanup(null);
    }

    internal void UpdatePage(long pageNumber, ReadOnlyMemory<byte> newData, bool isDirty)
    {
        ThrowIfDisposed();

        if (_cache.TryGetValue(pageNumber, out var entry))
        {
            entry.Data = newData;
            entry.IsDirty = isDirty;
            entry.LastAccessed = DateTimeOffset.UtcNow;
            
            // Move to front of LRU list
            _cacheLock.EnterWriteLock();
            try
            {
                MoveToFrontOfLruList(pageNumber);
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }
        }
    }

    private void EnsureSpace()
    {
        var currentPages = CurrentPages;
        
        while (currentPages >= _maxPages)
        {
            _cacheLock.EnterWriteLock();
            try
            {
                // Find the least recently used, unpinned page
                var node = _lruList.Last;
                while (node != null)
                {
                    var pageNumber = node.Value;
                    if (_cache.TryGetValue(pageNumber, out var entry) && !entry.IsPinned)
                    {
                        // Evict this page
                        if (_cache.TryRemove(pageNumber, out _))
                        {
                            _lruList.Remove(node);
                            Interlocked.Decrement(ref _currentPages);
                            Interlocked.Add(ref _currentMemoryBytes, -entry.Data.Length);
                            Interlocked.Increment(ref _totalEvictions);

                            // Return memory to allocator if applicable
                            if (entry.Data is IMemoryOwner<byte> owner)
                            {
                                owner.Dispose();
                            }

                            break;
                        }
                    }
                    
                    node = node.Previous;
                }

                if (node == null)
                {
                    // No evictable pages found, all pages are pinned
                    throw new InvalidOperationException("Cannot create space in page cache: all pages are pinned");
                }
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }

            currentPages = CurrentPages;
        }
    }

    private void MoveToFrontOfLruList(long pageNumber)
    {
        // Remove existing node
        var existingNode = _lruList.Find(pageNumber);
        if (existingNode != null)
        {
            _lruList.Remove(existingNode);
        }

        // Add to front
        _lruList.AddFirst(pageNumber);
    }

    private void RemoveFromLruList(long pageNumber)
    {
        var node = _lruList.Find(pageNumber);
        if (node != null)
        {
            _lruList.Remove(node);
        }
    }

    private void PerformCleanup(object? state)
    {
        if (_disposed)
            return;

        try
        {
            var cutoff = DateTimeOffset.UtcNow - _pageLifetime;
            var expiredPages = new List<long>();

            _cacheLock.EnterReadLock();
            try
            {
                foreach (var kvp in _cache)
                {
                    if (kvp.Value.LastAccessed < cutoff && !kvp.Value.IsPinned)
                    {
                        expiredPages.Add(kvp.Key);
                    }
                }
            }
            finally
            {
                _cacheLock.ExitReadLock();
            }

            // Remove expired pages
            foreach (var pageNumber in expiredPages)
            {
                RemovePage(pageNumber);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Page cache cleanup failed: {ex.Message}");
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

            _cleanupTimer?.Dispose();
            Clear();
            _cacheLock?.Dispose();
            _allocator?.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed class CacheEntry
    {
        public long PageNumber { get; set; }
        public ReadOnlyMemory<byte> Data { get; set; }
        public bool IsDirty { get; set; }
        public bool IsPinned { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset LastAccessed { get; set; }
        public long AccessCount { get; set; }
    }
}

/// <summary>
/// Represents a cached database page.
/// </summary>
public sealed class CachedPage
{
    /// <summary>
    /// Initializes a new instance of the CachedPage class.
    /// </summary>
    /// <param name="pageNumber">The page number.</param>
    /// <param name="data">The page data.</param>
    /// <param name="isDirty">Whether the page is dirty.</param>
    /// <param name="accessCount">Number of times the page has been accessed.</param>
    /// <param name="lastAccessed">When the page was last accessed.</param>
    internal CachedPage(
        long pageNumber,
        ReadOnlyMemory<byte> data,
        bool isDirty,
        long accessCount,
        DateTimeOffset lastAccessed)
    {
        PageNumber = pageNumber;
        Data = data;
        IsDirty = isDirty;
        AccessCount = accessCount;
        LastAccessed = lastAccessed;
    }

    /// <summary>
    /// Gets the page number.
    /// </summary>
    public long PageNumber { get; }

    /// <summary>
    /// Gets the page data.
    /// </summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>
    /// Gets whether the page is dirty (modified).
    /// </summary>
    public bool IsDirty { get; }

    /// <summary>
    /// Gets the number of times the page has been accessed.
    /// </summary>
    public long AccessCount { get; }

    /// <summary>
    /// Gets when the page was last accessed.
    /// </summary>
    public DateTimeOffset LastAccessed { get; }

    /// <summary>
    /// Gets the size of the page in bytes.
    /// </summary>
    public int Size => Data.Length;

    /// <summary>
    /// Gets a span over the page data.
    /// </summary>
    public Span<byte> Span => Data.Span;

    /// <summary>
    /// Implicit conversion to ReadOnlyMemory&lt;byte&gt;.
    /// </summary>
    /// <param name="page">The cached page.</param>
    /// <returns>The page data as read-only memory.</returns>
    public static implicit operator ReadOnlyMemory<byte>(CachedPage page) => page.Data;
}

/// <summary>
/// Represents a writable cached page that can track modifications.
/// </summary>
public sealed class WritableCachedPage : IDisposable
{
    private readonly PageCache _cache;
    private readonly Memory<byte> _writableData;
    private bool _disposed;
    private bool _isDirty;

    /// <summary>
    /// Initializes a new instance of the WritableCachedPage class.
    /// </summary>
    /// <param name="page">The base cached page.</param>
    /// <param name="cache">The page cache that owns this page.</param>
    /// <param name="writableData">Writable memory buffer for modifications.</param>
    internal WritableCachedPage(CachedPage page, PageCache cache, Memory<byte>? writableData = null)
    {
        Page = page;
        _cache = cache;
        _writableData = writableData ?? MemoryMarshal.AsMemory(page.Data);
        _isDirty = page.IsDirty;
    }

    /// <summary>
    /// Gets the base cached page information.
    /// </summary>
    public CachedPage Page { get; }

    /// <summary>
    /// Gets the writable page data.
    /// </summary>
    public Memory<byte> Data
    {
        get
        {
            ThrowIfDisposed();
            return _writableData;
        }
    }

    /// <summary>
    /// Gets a span over the writable page data.
    /// </summary>
    public Span<byte> Span
    {
        get
        {
            ThrowIfDisposed();
            return _writableData.Span;
        }
    }

    /// <summary>
    /// Gets or sets whether the page is dirty (modified).
    /// </summary>
    public bool IsDirty
    {
        get
        {
            ThrowIfDisposed();
            return _isDirty;
        }
        set
        {
            ThrowIfDisposed();
            _isDirty = value;
        }
    }

    /// <summary>
    /// Gets the page number.
    /// </summary>
    public long PageNumber => Page.PageNumber;

    /// <summary>
    /// Gets the size of the page in bytes.
    /// </summary>
    public int Size => _writableData.Length;

    /// <summary>
    /// Commits changes to the page cache.
    /// </summary>
    public void Commit()
    {
        ThrowIfDisposed();
        
        if (_isDirty)
        {
            _cache.UpdatePage(PageNumber, _writableData, true);
            _isDirty = false;
        }
    }

    /// <summary>
    /// Rolls back changes to the page.
    /// </summary>
    public void Rollback()
    {
        ThrowIfDisposed();
        
        // Restore original data from the cached page
        Page.Data.CopyTo(_writableData);
        _isDirty = false;
    }

    /// <summary>
    /// Marks the page as dirty.
    /// </summary>
    public void MarkDirty()
    {
        ThrowIfDisposed();
        _isDirty = true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        
        // Auto-commit if dirty
        if (_isDirty)
        {
            try
            {
                Commit();
            }
            catch
            {
                // Ignore commit errors during disposal
            }
        }

        // Return writable memory if it was rented
        if (_writableData is IMemoryOwner<byte> owner)
        {
            owner.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/// <summary>
/// Page cache statistics information.
/// </summary>
public sealed class CacheStatistics
{
    /// <summary>
    /// Gets the page size in bytes.
    /// </summary>
    public int PageSize { get; init; }

    /// <summary>
    /// Gets the maximum number of pages.
    /// </summary>
    public int MaxPages { get; init; }

    /// <summary>
    /// Gets the current number of cached pages.
    /// </summary>
    public int CurrentPages { get; init; }

    /// <summary>
    /// Gets the current memory usage in bytes.
    /// </summary>
    public long CurrentMemoryUsage { get; init; }

    /// <summary>
    /// Gets the total number of cache hits.
    /// </summary>
    public long TotalHits { get; init; }

    /// <summary>
    /// Gets the total number of cache misses.
    /// </summary>
    public long TotalMisses { get; init; }

    /// <summary>
    /// Gets the cache hit ratio as a percentage.
    /// </summary>
    public double HitRatio { get; init; }

    /// <summary>
    /// Gets the total number of evictions.
    /// </summary>
    public long TotalEvictions { get; init; }

    /// <summary>
    /// Gets the number of dirty pages.
    /// </summary>
    public int DirtyPages { get; init; }

    /// <summary>
    /// Gets the number of pinned pages.
    /// </summary>
    public int PinnedPages { get; init; }

    /// <summary>
    /// Gets the memory utilization as a percentage.
    /// </summary>
    public double MemoryUtilization { get; init; }

    /// <summary>
    /// Returns a string representation of the cache statistics.
    /// </summary>
    public override string ToString()
    {
        return $"Page Cache: {CurrentPages}/{MaxPages} pages, " +
               $"{CurrentMemoryUsage / 1024.0 / 1024.0:F1}MB, " +
               $"Hit Ratio: {HitRatio:F1}%, " +
               $"Dirty: {DirtyPages}, Pinned: {PinnedPages}";
    }
}