using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;

namespace SharpQLite.BTree
{
    /// <summary>
    /// Represents shared B-tree state that is common to all cursors on the same B-tree.
    /// This is the managed equivalent of SQLite's BtShared structure, providing thread-safe
    /// access to B-tree metadata and configuration using modern C# patterns.
    /// </summary>
    public sealed class BtShared : IEquatable<BtShared>, IDisposable
    {
        private readonly ConcurrentDictionary<Pgno, BTreePage> _pageCache;
        private readonly ReaderWriterLockSlim _cacheLock;
        private bool _disposed;

        /// <summary>
        /// Gets the root page number of this B-tree
        /// </summary>
        public Pgno RootPage { get; }

        /// <summary>
        /// Gets the page size for this B-tree
        /// </summary>
        public int PageSize { get; }

        /// <summary>
        /// Gets the B-tree flags
        /// </summary>
        public BtreeFlags Flags { get; }

        /// <summary>
        /// Gets the auto-vacuum mode for this B-tree
        /// </summary>
        public AutoVacuumMode AutoVacuumMode { get; }

        /// <summary>
        /// Gets the user version stored in the database header
        /// </summary>
        public int UserVersion { get; }

        /// <summary>
        /// Gets the schema cookie for change detection
        /// </summary>
        public uint SchemaCookie { get; }

        /// <summary>
        /// Gets whether this B-tree is read-only
        /// </summary>
        public bool IsReadOnly { get; }

        /// <summary>
        /// Gets the number of pages currently cached
        /// </summary>
        public int CachedPageCount => _pageCache.Count;

        /// <summary>
        /// Gets the maximum number of pages to cache
        /// </summary>
        public int MaxCacheSize { get; }

        /// <summary>
        /// Gets the number of active cursors on this B-tree
        /// </summary>
        public int ActiveCursorCount { get; private set; }

        /// <summary>
        /// Gets the change counter for transaction management
        /// </summary>
        public ulong ChangeCounter { get; private set; }

        /// <summary>
        /// Gets whether this B-tree supports write-ahead logging
        /// </summary>
        public bool SupportsWal { get; }

        /// <summary>
        /// Gets whether this B-tree is in memory only
        /// </summary>
        public bool IsMemoryDatabase => (Flags & BtreeFlags.Memory) != 0;

        /// <summary>
        /// Gets the file format version
        /// </summary>
        public int FileFormatVersion { get; }

        /// <summary>
        /// Gets the text encoding for this database
        /// </summary>
        public TextEncoding TextEncoding { get; }

        /// <summary>
        /// Initializes a new BtShared instance
        /// </summary>
        /// <param name="rootPage">The root page number</param>
        /// <param name="pageSize">The page size</param>
        /// <param name="flags">The B-tree flags</param>
        /// <param name="autoVacuumMode">The auto-vacuum mode</param>
        /// <param name="userVersion">The user version</param>
        /// <param name="schemaCookie">The schema cookie</param>
        /// <param name="isReadOnly">Whether the B-tree is read-only</param>
        /// <param name="maxCacheSize">Maximum cache size</param>
        /// <param name="supportsWal">Whether WAL is supported</param>
        /// <param name="fileFormatVersion">File format version</param>
        /// <param name="textEncoding">Text encoding</param>
        public BtShared(
            Pgno rootPage,
            int pageSize,
            BtreeFlags flags,
            AutoVacuumMode autoVacuumMode,
            int userVersion,
            uint schemaCookie,
            bool isReadOnly = false,
            int maxCacheSize = 2000,
            bool supportsWal = true,
            int fileFormatVersion = 4,
            TextEncoding textEncoding = TextEncoding.UTF8)
        {
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));
            if (maxCacheSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxCacheSize));

            RootPage = rootPage;
            PageSize = pageSize;
            Flags = flags;
            AutoVacuumMode = autoVacuumMode;
            UserVersion = userVersion;
            SchemaCookie = schemaCookie;
            IsReadOnly = isReadOnly;
            MaxCacheSize = maxCacheSize;
            SupportsWal = supportsWal;
            FileFormatVersion = fileFormatVersion;
            TextEncoding = textEncoding;

            _pageCache = new ConcurrentDictionary<Pgno, BTreePage>();
            _cacheLock = new ReaderWriterLockSlim();
            ChangeCounter = 0;
            ActiveCursorCount = 0;
        }

        /// <summary>
        /// Creates a BtShared instance from database header information
        /// </summary>
        /// <param name="headerData">The database header data (first 100 bytes)</param>
        /// <param name="flags">The B-tree flags</param>
        /// <param name="isReadOnly">Whether the B-tree is read-only</param>
        /// <returns>A new BtShared instance</returns>
        public static BtShared FromDatabaseHeader(ReadOnlySpan<byte> headerData, BtreeFlags flags, bool isReadOnly = false)
        {
            if (headerData.Length < Constants.DatabaseHeaderSize)
                throw new ArgumentException("Header data is too small", nameof(headerData));

            // Parse database header
            var pageSize = ReadUInt16(headerData, 16);
            if (pageSize == 1) pageSize = Constants.MaxPageSize;
            if (pageSize < Constants.MinPageSize) pageSize = Constants.DefaultPageSize;

            var fileFormatVersion = headerData[18];
            var readVersion = headerData[19];
            var reserveSpace = headerData[20];
            var maxEmbeddedPayload = headerData[21];
            var minEmbeddedPayload = headerData[22];
            var minLeafPayload = headerData[23];

            var changeCounter = ReadUInt32(headerData, 24);
            var databaseSize = ReadUInt32(headerData, 28);
            var firstFreelistPage = ReadUInt32(headerData, 32);
            var freelistPages = ReadUInt32(headerData, 36);

            var schemaCookie = ReadUInt32(headerData, 40);
            var schemaFormat = ReadUInt32(headerData, 44);
            var defaultCacheSize = ReadInt32(headerData, 48);
            var largestRootPage = ReadUInt32(headerData, 52);
            var textEncoding = ReadUInt32(headerData, 56);
            var userVersion = ReadUInt32(headerData, 60);
            var autoVacuumMode = (AutoVacuumMode)ReadUInt32(headerData, 64);
            var applicationId = ReadUInt32(headerData, 68);

            return new BtShared(
                Constants.FirstPage,
                pageSize,
                flags,
                autoVacuumMode,
                (int)userVersion,
                schemaCookie,
                isReadOnly,
                Math.Abs(defaultCacheSize),
                true, // Assume WAL support by default
                fileFormatVersion,
                (TextEncoding)textEncoding
            );
        }

        /// <summary>
        /// Gets a page from cache or loads it
        /// </summary>
        /// <param name="pageNumber">The page number to retrieve</param>
        /// <param name="pageLoader">Function to load page data if not in cache</param>
        /// <returns>The requested page</returns>
        public BTreePage GetPage(Pgno pageNumber, Func<Pgno, ReadOnlyMemory<byte>>? pageLoader = null)
        {
            ThrowIfDisposed();

            if (!_pageCache.TryGetValue(pageNumber, out var page))
            {
                _cacheLock.EnterWriteLock();
                try
                {
                    // Double-check pattern
                    if (!_pageCache.TryGetValue(pageNumber, out page))
                    {
                        if (pageLoader == null)
                            throw new InvalidOperationException($"Page {pageNumber} not found in cache and no loader provided");

                        var pageData = pageLoader(pageNumber);
                        if (pageData.Length != PageSize)
                            throw new InvalidOperationException($"Page data length ({pageData.Length}) does not match expected page size ({PageSize})");

                        page = new BTreePage(pageData, PageSize);
                        
                        // Enforce cache size limit
                        if (_pageCache.Count >= MaxCacheSize)
                        {
                            EvictOldestPage();
                        }

                        _pageCache[pageNumber] = page;
                    }
                }
                finally
                {
                    _cacheLock.ExitWriteLock();
                }
            }

            return page;
        }

        /// <summary>
        /// Caches a page
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="page">The page to cache</param>
        public void CachePage(Pgno pageNumber, BTreePage page)
        {
            ThrowIfDisposed();

            if (page.PageSize != PageSize)
                throw new ArgumentException("Page size does not match B-tree page size");

            _cacheLock.EnterWriteLock();
            try
            {
                // Enforce cache size limit
                if (_pageCache.Count >= MaxCacheSize)
                {
                    EvictOldestPage();
                }

                _pageCache[pageNumber] = page;
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Removes a page from cache
        /// </summary>
        /// <param name="pageNumber">The page number to remove</param>
        /// <returns>True if the page was removed</returns>
        public bool RemovePageFromCache(Pgno pageNumber)
        {
            ThrowIfDisposed();

            return _pageCache.TryRemove(pageNumber, out _);
        }

        /// <summary>
        /// Clears the page cache
        /// </summary>
        public void ClearCache()
        {
            ThrowIfDisposed();

            _cacheLock.EnterWriteLock();
            try
            {
                _pageCache.Clear();
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Increments the active cursor count
        /// </summary>
        public void IncrementCursorCount()
        {
            ThrowIfDisposed();
            Interlocked.Increment(ref ActiveCursorCount);
        }

        /// <summary>
        /// Decrements the active cursor count
        /// </summary>
        public void DecrementCursorCount()
        {
            ThrowIfDisposed();
            Interlocked.Decrement(ref ActiveCursorCount);
        }

        /// <summary>
        /// Increments the change counter
        /// </summary>
        public void IncrementChangeCounter()
        {
            ThrowIfDisposed();
            Interlocked.Increment(ref ChangeCounter);
        }

        /// <summary>
        /// Creates a cursor for this B-tree
        /// </summary>
        /// <param name="startPage">The page to start the cursor on</param>
        /// <returns>A new cursor</returns>
        public BtCursor CreateCursor(Pgno startPage = default)
        {
            ThrowIfDisposed();

            var pageNumber = startPage.IsValid ? startPage : RootPage;
            var page = GetPage(pageNumber);
            var cursor = BtCursor.CreateAtBeginning(page, RootPage);
            IncrementCursorCount();

            return cursor;
        }

        /// <summary>
        /// Gets statistics about the B-tree
        /// </summary>
        /// <returns>Statistics information</returns>
        public BTreeStatistics GetStatistics()
        {
            ThrowIfDisposed();

            _cacheLock.EnterReadLock();
            try
            {
                return new BTreeStatistics
                {
                    CachedPageCount = _pageCache.Count,
                    MaxCacheSize = MaxCacheSize,
                    ActiveCursorCount = ActiveCursorCount,
                    PageSize = PageSize,
                    RootPage = RootPage,
                    ChangeCounter = ChangeCounter,
                    TotalMemoryUsage = _pageCache.Count * PageSize,
                    CacheHitRatio = CalculateCacheHitRatio()
                };
            }
            finally
            {
                _cacheLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Evicts the oldest page from cache
        /// </summary>
        private void EvictOldestPage()
        {
            // Simple LRU simulation - in a real implementation, we'd track access times
            var firstKey = _pageCache.Keys.FirstOrDefault();
            if (firstKey != Pgno.None)
            {
                _pageCache.TryRemove(firstKey, out _);
            }
        }

        /// <summary>
        /// Calculates cache hit ratio (placeholder implementation)
        /// </summary>
        private double CalculateCacheHitRatio()
        {
            // In a real implementation, we'd track cache hits and misses
            return 0.95; // Placeholder value
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BtShared));
        }

        /// <summary>
        /// Disposes the BtShared instance
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _cacheLock?.Dispose();
            _pageCache.Clear();
            _disposed = true;
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(BtShared? other)
        {
            if (ReferenceEquals(other, null)) return false;
            if (ReferenceEquals(this, other)) return true;

            return RootPage == other.RootPage &&
                   PageSize == other.PageSize &&
                   Flags == other.Flags &&
                   SchemaCookie == other.SchemaCookie;
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is BtShared other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(RootPage);
            hash.Add(PageSize);
            hash.Add(Flags);
            hash.Add(SchemaCookie);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"BtShared(Root={RootPage}, PageSize={PageSize}, Cached={CachedPageCount})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(BtShared? left, BtShared? right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (ReferenceEquals(left, null) || ReferenceEquals(right, null)) return false;
            return left.Equals(right);
        }

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(BtShared? left, BtShared? right) => !(left == right);

        #region Helper Methods

        private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset)
        {
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset)
        {
            return (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));
        }

        private static int ReadInt32(ReadOnlySpan<byte> data, int offset)
        {
            return (int)ReadUInt32(data, offset);
        }

        #endregion
    }

    /// <summary>
    /// B-tree statistics information
    /// </summary>
    public sealed class BTreeStatistics
    {
        /// <summary>
        /// Gets the number of cached pages
        /// </summary>
        public int CachedPageCount { get; init; }

        /// <summary>
        /// Gets the maximum cache size
        /// </summary>
        public int MaxCacheSize { get; init; }

        /// <summary>
        /// Gets the number of active cursors
        /// </summary>
        public int ActiveCursorCount { get; init; }

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize { get; init; }

        /// <summary>
        /// Gets the root page number
        /// </summary>
        public Pgno RootPage { get; init; }

        /// <summary>
        /// Gets the change counter
        /// </summary>
        public ulong ChangeCounter { get; init; }

        /// <summary>
        /// Gets the estimated total memory usage in bytes
        /// </summary>
        public long TotalMemoryUsage { get; init; }

        /// <summary>
        /// Gets the cache hit ratio (0.0 to 1.0)
        /// </summary>
        public double CacheHitRatio { get; init; }

        /// <summary>
        /// Gets the cache utilization as a percentage
        /// </summary>
        public double CacheUtilization => MaxCacheSize > 0 ? (CachedPageCount * 100.0 / MaxCacheSize) : 0.0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"BTreeStats: {CachedPageCount}/{MaxCacheSize} pages cached, {ActiveCursorCount} cursors, {CacheHitRatio:P1} hit ratio";
        }
    }

    /// <summary>
    /// Text encoding enumeration for SQLite databases
    /// </summary>
    public enum TextEncoding
    {
        /// <summary>
        /// UTF-8 encoding (default)
        /// </summary>
        UTF8 = 1,

        /// <summary>
        /// UTF-16 little endian
        /// </summary>
        UTF16LE = 2,

        /// <summary>
        /// UTF-16 big endian
        /// </summary>
        UTF16BE = 3
    }
}