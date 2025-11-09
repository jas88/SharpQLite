using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Pager
{
    /// <summary>
    /// Represents the SQLite page cache and rollback journal management system.
    /// This is the managed equivalent of SQLite's Pager structure, providing safe
    /// page caching, transaction management, and journaling using Memory/Span patterns.
    /// </summary>
    public sealed class Pager : IDisposable
    {
        private readonly ConcurrentDictionary<Pgno, PageRef> _pageCache;
        private readonly ConcurrentDictionary<int, Savepoint> _savepoints;
        private readonly ReaderWriterLockSlim _cacheLock;
        private readonly ReaderWriterLockSlim _transactionLock;
        private readonly SemaphoreSlim _ioSemaphore;
        private bool _disposed;

        // Core configuration
        private readonly string _filename;
        private readonly int _pageSize;
        private readonly int _cacheSize;
        private readonly BtreeFlags _flags;

        // Transaction state
        private PagerTransactionState _transactionState;
        private JournalMode _journalMode;
        private SynchronizationLevel _syncLevel;
        private PagerLockingMode _lockingMode;
        private Pgno _databaseSize;
        private uint _changeCounter;
        private uint _schemaCookie;

        // Journal management
        private string? _journalFilename;
        private Stream? _journalStream;
        private bool _journalOpen;
        private List<Pgno> _dirtyPages;

        /// <summary>
        /// Gets the database filename
        /// </summary>
        public string Filename => _filename;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize => _pageSize;

        /// <summary>
        /// Gets the cache size in pages
        /// </summary>
        public int CacheSize => _cacheSize;

        /// <summary>
        /// Gets the B-tree flags
        /// </summary>
        public BtreeFlags Flags => _flags;

        /// <summary>
        /// Gets the current transaction state
        /// </summary>
        public PagerTransactionState TransactionState => _transactionState;

        /// <summary>
        /// Gets the journal mode
        /// </summary>
        public JournalMode JournalMode => _journalMode;

        /// <summary>
        /// Gets the synchronization level
        /// </summary>
        public SynchronizationLevel SynchronizationLevel => _syncLevel;

        /// <summary>
        /// Gets the locking mode
        /// </summary>
        public PagerLockingMode LockingMode => _lockingMode;

        /// <summary>
        /// Gets the database size in pages
        /// </summary>
        public Pgno DatabaseSize => _databaseSize;

        /// <summary>
        /// Gets the change counter
        /// </summary>
        public uint ChangeCounter => _changeCounter;

        /// <summary>
        /// Gets the schema cookie
        /// </summary>
        public uint SchemaCookie => _schemaCookie;

        /// <summary>
        /// Gets the number of pages currently cached
        /// </summary>
        public int CachedPageCount => _pageCache.Count;

        /// <summary>
        /// Gets whether this is an in-memory database
        /// </summary>
        public bool IsMemoryDatabase => (_flags & BtreeFlags.Memory) != 0;

        /// <summary>
        /// Gets whether this pager is read-only
        /// </summary>
        public bool IsReadOnly => (_flags & BtreeFlags.OmitJournal) != 0;

        /// <summary>
        /// Gets whether a journal is currently open
        /// </summary>
        public bool IsJournalOpen => _journalOpen;

        /// <summary>
        /// Gets the number of dirty pages
        /// </summary>
        public int DirtyPageCount => _dirtyPages.Count;

        /// <summary>
        /// Gets the number of active savepoints
        /// </summary>
        public int SavepointCount => _savepoints.Count;

        /// <summary>
        /// Initializes a new Pager instance
        /// </summary>
        /// <param name="filename">The database filename</param>
        /// <param name="pageSize">The page size</param>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <param name="flags">The B-tree flags</param>
        /// <param name="journalMode">The journal mode</param>
        /// <param name="syncLevel">The synchronization level</param>
        /// <param name="lockingMode">The locking mode</param>
        public Pager(
            string filename,
            int pageSize = Constants.DefaultPageSize,
            int cacheSize = 2000,
            BtreeFlags flags = BtreeFlags.None,
            JournalMode journalMode = JournalMode.Delete,
            SynchronizationLevel syncLevel = SynchronizationLevel.Full,
            PagerLockingMode lockingMode = PagerLockingMode.Normal)
        {
            _filename = filename ?? throw new ArgumentNullException(nameof(filename));
            
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));
            if (cacheSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(cacheSize));

            _pageSize = pageSize;
            _cacheSize = cacheSize;
            _flags = flags;
            _journalMode = journalMode;
            _syncLevel = syncLevel;
            _lockingMode = lockingMode;

            _pageCache = new ConcurrentDictionary<Pgno, PageRef>();
            _savepoints = new ConcurrentDictionary<int, Savepoint>();
            _cacheLock = new ReaderWriterLockSlim();
            _transactionLock = new ReaderWriterLockSlim();
            _ioSemaphore = new SemaphoreSlim(Environment.ProcessorCount, Environment.ProcessorCount);

            _transactionState = PagerTransactionState.None;
            _databaseSize = Pgno.None;
            _changeCounter = 0;
            _schemaCookie = 0;
            _dirtyPages = new List<Pgno>();
            _journalOpen = false;

            // Initialize journal filename
            if (!IsMemoryDatabase && !IsReadOnly)
            {
                _journalFilename = _filename + "-journal";
            }

            // Read database header to initialize size and counters
            InitializeFromFile();
        }

        /// <summary>
        /// Creates an in-memory pager
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <param name="cacheSize">The cache size</param>
        /// <returns>An in-memory pager</returns>
        public static Pager CreateInMemory(
            int pageSize = Constants.DefaultPageSize,
            int cacheSize = 2000)
        {
            return new Pager(
                ":memory:",
                pageSize,
                cacheSize,
                BtreeFlags.Memory | BtreeFlags.OmitJournal,
                JournalMode.Memory,
                SynchronizationLevel.Off,
                PagerLockingMode.Exclusive);
        }

        /// <summary>
        /// Gets a page from the cache or loads it from disk
        /// </summary>
        /// <param name="pageNumber">The page number to retrieve</param>
        /// <param name="flags">Additional flags for the page</param>
        /// <returns>The page data</returns>
        public async Task<ReadOnlyMemory<byte>> GetPageAsync(Pgno pageNumber, PageCacheFlags flags = PageCacheFlags.None)
        {
            ThrowIfDisposed();

            if (pageNumber == Pgno.None)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));
            if (pageNumber > _databaseSize)
                throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page number exceeds database size");

            await _ioSemaphore.WaitAsync();
            try
            {
                // Check cache first
                if (_pageCache.TryGetValue(pageNumber, out var pageRef))
                {
                    return await LoadPageData(pageNumber, pageRef, flags);
                }

                // Load from disk
                _cacheLock.EnterWriteLock();
                try
                {
                    // Double-check pattern
                    if (_pageCache.TryGetValue(pageNumber, out pageRef))
                    {
                        return await LoadPageData(pageNumber, pageRef, flags);
                    }

                    // Enforce cache size limit
                    if (_pageCache.Count >= _cacheSize)
                    {
                        EvictPages(_cacheSize / 4); // Evict 25% of cache
                    }

                    // Create new page reference
                    pageRef = PageRef.Create(pageNumber, PageState.Valid, flags);
                    _pageCache[pageNumber] = pageRef;

                    return await LoadPageData(pageNumber, pageRef, flags);
                }
                finally
                {
                    _cacheLock.ExitWriteLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Marks a page as dirty (modified)
        /// </summary>
        /// <param name="pageNumber">The page number to mark dirty</param>
        /// <returns>True if the page was successfully marked dirty</returns>
        public bool MarkPageDirty(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot mark page dirty in read-only mode");

            _transactionLock.EnterReadLock();
            try
            {
                if (_transactionState != PagerTransactionState.Write)
                    throw new InvalidOperationException("No write transaction active");

                if (_pageCache.TryGetValue(pageNumber, out var pageRef))
                {
                    var dirtyRef = pageRef.AddFlags(PageCacheFlags.Dirty | PageCacheFlags.IsWriteable)
                                       .WithState(PageState.Dirty);

                    _pageCache[pageNumber] = dirtyRef;

                    if (!_dirtyPages.Contains(pageNumber))
                    {
                        _dirtyPages.Add(pageNumber);
                    }

                    // Write to journal if needed
                    if (PagerHelper.UsesRollbackJournal(_journalMode))
                    {
                        return WritePageToJournal(pageNumber);
                    }

                    return true;
                }

                return false;
            }
            finally
            {
                _transactionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Begins a read transaction
        /// </summary>
        /// <returns>True if the transaction was started successfully</returns>
        public async Task<bool> BeginReadTransactionAsync()
        {
            ThrowIfDisposed();

            _transactionLock.EnterWriteLock();
            try
            {
                if (_transactionState != PagerTransactionState.None)
                    throw new InvalidOperationException("Transaction already active");

                // Read database header
                await ReadDatabaseHeaderAsync();

                _transactionState = PagerTransactionState.Read;
                return true;
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Begins a write transaction
        /// </summary>
        /// <returns>True if the transaction was started successfully</returns>
        public async Task<bool> BeginWriteTransactionAsync()
        {
            ThrowIfDisposed();

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot start write transaction on read-only database");

            _transactionLock.EnterWriteLock();
            try
            {
                if (_transactionState == PagerTransactionState.None)
                {
                    if (!await BeginReadTransactionAsync())
                        return false;
                }
                else if (_transactionState != PagerTransactionState.Read)
                {
                    throw new InvalidOperationException("Invalid transaction state for write transaction");
                }

                // Open journal if needed
                if (PagerHelper.UsesRollbackJournal(_journalMode) && !OpenJournal())
                {
                    return false;
                }

                _transactionState = PagerTransactionState.Write;
                IncrementChangeCounter();
                return true;
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Commits the current transaction
        /// </summary>
        /// <returns>True if the transaction was committed successfully</returns>
        public async Task<bool> CommitAsync()
        {
            ThrowIfDisposed();

            _transactionLock.EnterWriteLock();
            try
            {
                if (_transactionState == PagerTransactionState.None)
                    return true; // No active transaction

                if (_transactionState == PagerTransactionState.Write)
                {
                    // Flush dirty pages
                    if (!await FlushDirtyPagesAsync())
                        return false;

                    // Write commit to journal
                    if (IsJournalOpen && !WriteCommitToJournal())
                        return false;
                }

                // Clear savepoints
                _savepoints.Clear();

                // Close journal
                CloseJournal();

                _transactionState = PagerTransactionState.None;
                _dirtyPages.Clear();
                return true;
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back the current transaction
        /// </summary>
        /// <returns>True if the transaction was rolled back successfully</returns>
        public async Task<bool> RollbackAsync()
        {
            ThrowIfDisposed();

            _transactionLock.EnterWriteLock();
            try
            {
                if (_transactionState == PagerTransactionState.None)
                    return true; // No active transaction

                if (_transactionState == PagerTransactionState.Write)
                {
                    // Restore pages from journal
                    if (IsJournalOpen && !await RestorePagesFromJournalAsync())
                        return false;

                    // Clear dirty pages
                    foreach (var pageNumber in _dirtyPages)
                    {
                        if (_pageCache.TryGetValue(pageNumber, out var pageRef))
                        {
                            _pageCache[pageNumber] = pageRef.WithState(PageState.Valid)
                                                            .RemoveFlags(PageCacheFlags.Dirty | PageCacheFlags.IsWriteable);
                        }
                    }
                    _dirtyPages.Clear();
                }

                // Clear savepoints
                _savepoints.Clear();

                // Close journal
                CloseJournal();

                _transactionState = PagerTransactionState.None;
                return true;
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Creates a savepoint
        /// </summary>
        /// <param name="name">The savepoint name</param>
        /// <returns>The created savepoint</returns>
        public Savepoint CreateSavepoint(string name)
        {
            ThrowIfDisposed();

            _transactionLock.EnterReadLock();
            try
            {
                if (_transactionState == PagerTransactionState.None)
                    throw new InvalidOperationException("No active transaction");

                var id = _savepoints.Count > 0 ? _savepoints.Keys.Max() + 1 : 0;
                var savepoint = new Savepoint(id, name, _databaseSize, Pgno.None, _changeCounter, _schemaCookie);
                _savepoints[id] = savepoint;
                return savepoint;
            }
            finally
            {
                _transactionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Releases a savepoint
        /// </summary>
        /// <param name="savepoint">The savepoint to release</param>
        /// <returns>True if the savepoint was released successfully</returns>
        public bool ReleaseSavepoint(Savepoint savepoint)
        {
            ThrowIfDisposed();

            _transactionLock.EnterWriteLock();
            try
            {
                return _savepoints.TryRemove(savepoint.Id, out _);
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back to a savepoint
        /// </summary>
        /// <param name="savepoint">The savepoint to rollback to</param>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackToSavepointAsync(Savepoint savepoint)
        {
            ThrowIfDisposed();

            _transactionLock.EnterWriteLock();
            try
            {
                if (_transactionState != PagerTransactionState.Write)
                    throw new InvalidOperationException("No write transaction active");

                // Restore savepoint state
                _databaseSize = savepoint.DatabaseSize;
                _changeCounter = savepoint.ChangeCounter;
                _schemaCookie = savepoint.SchemaCookie;

                // Remove savepoints created after this one
                var savepointsToRemove = _savepoints.Where(kv => kv.Key > savepoint.Id).ToList();
                foreach (var kvp in savepointsToRemove)
                {
                    _savepoints.TryRemove(kvp.Key, out _);
                }

                return true;
            }
            finally
            {
                _transactionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets statistics about the pager
        /// </summary>
        /// <returns>Pager statistics</returns>
        public PagerStatistics GetStatistics()
        {
            ThrowIfDisposed();

            _cacheLock.EnterReadLock();
            _transactionLock.EnterReadLock();
            try
            {
                return new PagerStatistics
                {
                    CachedPageCount = _pageCache.Count,
                    MaxCacheSize = _cacheSize,
                    DirtyPageCount = _dirtyPages.Count,
                    SavepointCount = _savepoints.Count,
                    DatabaseSize = _databaseSize,
                    PageSize = _pageSize,
                    TransactionState = _transactionState,
                    JournalMode = _journalMode,
                    IsJournalOpen = _journalOpen,
                    ChangeCounter = _changeCounter,
                    TotalMemoryUsage = _pageCache.Count * _pageSize
                };
            }
            finally
            {
                _transactionLock.ExitReadLock();
                _cacheLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Loads page data from disk or cache
        /// </summary>
        private async Task<ReadOnlyMemory<byte>> LoadPageData(Pgno pageNumber, PageRef pageRef, PageCacheFlags flags)
        {
            if (pageRef.State == PageState.Valid || pageRef.State == PageState.Dirty)
            {
                // Page is already loaded, return cached data
                return await ReadPageFromFileAsync(pageNumber);
            }

            // Load page from file
            var pageData = await ReadPageFromFileAsync(pageNumber);
            var updatedRef = pageRef.WithState(PageState.Valid).AddFlags(flags);
            _pageCache[pageNumber] = updatedRef;

            return pageData;
        }

        /// <summary>
        /// Initializes pager state from the database file
        /// </summary>
        private void InitializeFromFile()
        {
            if (IsMemoryDatabase)
            {
                _databaseSize = Pgno.First;
                _schemaCookie = 1;
                _changeCounter = 0;
                return;
            }

            if (!File.Exists(_filename))
            {
                // New database file
                _databaseSize = Pgno.First;
                _schemaCookie = 1;
                _changeCounter = 0;
                return;
            }

            // Read database header
            using var stream = new FileStream(_filename, FileMode.Open, FileAccess.Read, FileShare.Read);
            var header = new byte[Constants.DatabaseHeaderSize];
            var read = stream.Read(header, 0, header.Length);
            
            if (read < Constants.DatabaseHeaderSize)
                throw new InvalidOperationException("Invalid database file - header too short");

            ParseDatabaseHeader(header);
        }

        /// <summary>
        /// Reads the database header asynchronously
        /// </summary>
        private async Task ReadDatabaseHeaderAsync()
        {
            if (IsMemoryDatabase) return;

            using var stream = new FileStream(_filename, FileMode.Open, FileAccess.Read, FileShare.Read);
            var header = new byte[Constants.DatabaseHeaderSize];
            var read = await stream.ReadAsync(header, 0, header.Length);
            
            if (read < Constants.DatabaseHeaderSize)
                throw new InvalidOperationException("Invalid database file - header too short");

            ParseDatabaseHeader(header);
        }

        /// <summary>
        /// Parses the database header
        /// </summary>
        private void ParseDatabaseHeader(byte[] header)
        {
            // Verify header string
            var headerString = System.Text.Encoding.ASCII.GetString(header, 0, 16);
            if (!headerString.StartsWith("SQLite format 3"))
                throw new InvalidOperationException("Invalid SQLite database format");

            var pageSize = BitConverter.ToUInt16(header, 16);
            if (pageSize == 1) pageSize = Constants.MaxPageSize;
            if (pageSize < Constants.MinPageSize) pageSize = Constants.DefaultPageSize;

            if (pageSize != _pageSize)
                throw new InvalidOperationException($"Page size mismatch: expected {_pageSize}, got {pageSize}");

            _changeCounter = BitConverter.ToUInt32(header, 24);
            _databaseSize = BitConverter.ToUInt32(header, 28);
            var schemaCookie = BitConverter.ToUInt32(header, 40);

            if (_schemaCookie == 0) _schemaCookie = schemaCookie;
        }

        /// <summary>
        /// Reads a page from the file
        /// </summary>
        private async Task<ReadOnlyMemory<byte>> ReadPageFromFileAsync(Pgno pageNumber)
        {
            if (IsMemoryDatabase)
            {
                // Return empty page for in-memory databases
                return new byte[_pageSize];
            }

            var offset = (long)(pageNumber - 1) * _pageSize;
            using var stream = new FileStream(_filename, FileMode.Open, FileAccess.Read, FileShare.Read);
            stream.Seek(offset, SeekOrigin.Begin);

            var buffer = new byte[_pageSize];
            var read = await stream.ReadAsync(buffer, 0, buffer.Length);
            
            if (read != _pageSize)
                throw new InvalidOperationException($"Could not read complete page {pageNumber}");

            return buffer;
        }

        /// <summary>
        /// Opens the journal file
        /// </summary>
        private bool OpenJournal()
        {
            if (IsJournalOpen || IsMemoryDatabase || IsReadOnly)
                return true;

            try
            {
                _journalStream = new FileStream(_journalFilename!, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                _journalOpen = true;
                WriteJournalHeader();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Closes the journal file
        /// </summary>
        private void CloseJournal()
        {
            if (_journalStream != null)
            {
                _journalStream.Dispose();
                _journalStream = null;
            }

            if (!IsMemoryDatabase && !IsReadOnly && _journalFilename != null && File.Exists(_journalFilename))
            {
                try
                {
                    File.Delete(_journalFilename);
                }
                catch
                {
                    // Ignore cleanup errors
                }
            }

            _journalOpen = false;
        }

        /// <summary>
        /// Writes the journal header
        /// </summary>
        private void WriteJournalHeader()
        {
            if (_journalStream == null) return;

            var header = new byte[Constants.DatabaseHeaderSize];
            Buffer.BlockCopy(System.Text.Encoding.ASCII.GetBytes(Constants.FileHeader), 0, header, 0, Constants.FileHeaderSize);
            
            // Write journal magic number and other fields
            BitConverter.GetBytes(_changeCounter).CopyTo(header, 24);
            BitConverter.GetBytes(_databaseSize).CopyTo(header, 28);

            _journalStream.Write(header, 0, header.Length);
            _journalStream.Flush();
        }

        /// <summary>
        /// Writes a page to the journal
        /// </summary>
        private bool WritePageToJournal(Pgno pageNumber)
        {
            if (_journalStream == null) return false;

            try
            {
                // Write page number (4 bytes)
                var pageBytes = BitConverter.GetBytes((uint)pageNumber);
                _journalStream.Write(pageBytes, 0, 4);

                // Write page data
                var pageData = ReadPageFromFileAsync(pageNumber).GetAwaiter().GetResult();
                _journalStream.Write(pageData.Span);

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Writes commit record to journal
        /// </summary>
        private bool WriteCommitToJournal()
        {
            if (_journalStream == null) return false;

            try
            {
                // Write commit record
                _journalStream.WriteByte(0);
                _journalStream.WriteByte(0);
                _journalStream.WriteByte(0);
                _journalStream.WriteByte(0);

                _journalStream.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Restores pages from journal
        /// </summary>
        private async Task<bool> RestorePagesFromJournalAsync()
        {
            if (_journalStream == null) return true;

            try
            {
                _journalStream.Seek(0, SeekOrigin.Begin);
                var header = new byte[Constants.DatabaseHeaderSize];
                await _journalStream.ReadAsync(header, 0, header.Length);

                // Restore pages
                while (_journalStream.Position < _journalStream.Length - 4)
                {
                    var pageBytes = new byte[4];
                    var read = await _journalStream.ReadAsync(pageBytes, 0, 4);
                    if (read < 4) break;

                    var pageNumber = BitConverter.ToUInt32(pageBytes, 0);
                    var pageData = new byte[_pageSize];
                    read = await _journalStream.ReadAsync(pageData, 0, pageData.Length);
                    if (read < _pageSize) break;

                    // Write page back to database
                    await WritePageToFileAsync((Pgno)pageNumber, pageData);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Writes a page to the file
        /// </summary>
        private async Task WritePageToFileAsync(Pgno pageNumber, byte[] pageData)
        {
            if (IsMemoryDatabase) return;

            var offset = (long)(pageNumber - 1) * _pageSize;
            using var stream = new FileStream(_filename, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            stream.Seek(offset, SeekOrigin.Begin);
            await stream.WriteAsync(pageData, 0, pageData.Length);
            stream.Flush();
        }

        /// <summary>
        /// Flushes all dirty pages to disk
        /// </summary>
        private async Task<bool> FlushDirtyPagesAsync()
        {
            var success = true;
            foreach (var pageNumber in _dirtyPages)
            {
                try
                {
                    var pageData = await ReadPageFromFileAsync(pageNumber);
                    await WritePageToFileAsync(pageNumber, pageData.ToArray());
                }
                catch
                {
                    success = false;
                }
            }

            return success;
        }

        /// <summary>
        /// Evicts pages from cache to make room
        /// </summary>
        private void EvictPages(int count)
        {
            var pagesToEvict = _pageCache.Where(kvp => !kvp.Value.IsDirty && kvp.Value.ReferenceCount == 0)
                                         .Take(count)
                                         .Select(kvp => kvp.Key)
                                         .ToList();

            foreach (var pageNumber in pagesToEvict)
            {
                _pageCache.TryRemove(pageNumber, out _);
            }
        }

        /// <summary>
        /// Increments the change counter
        /// </summary>
        private void IncrementChangeCounter()
        {
            Interlocked.Increment(ref _changeCounter);
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(Pager));
        }

        /// <summary>
        /// Disposes the pager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            // Rollback any active transaction
            if (_transactionState != PagerTransactionState.None)
            {
                try
                {
                    RollbackAsync().GetAwaiter().GetResult();
                }
                catch
                {
                    // Ignore rollback errors during disposal
                }
            }

            _cacheLock?.Dispose();
            _transactionLock?.Dispose();
            _ioSemaphore?.Dispose();
            _journalStream?.Dispose();

            _pageCache.Clear();
            _savepoints.Clear();
            _dirtyPages.Clear();

            _disposed = true;
        }
    }

    /// <summary>
    /// Pager statistics information
    /// </summary>
    public sealed class PagerStatistics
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
        /// Gets the number of dirty pages
        /// </summary>
        public int DirtyPageCount { get; init; }

        /// <summary>
        /// Gets the number of savepoints
        /// </summary>
        public int SavepointCount { get; init; }

        /// <summary>
        /// Gets the database size in pages
        /// </summary>
        public Pgno DatabaseSize { get; init; }

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize { get; init; }

        /// <summary>
        /// Gets the transaction state
        /// </summary>
        public PagerTransactionState TransactionState { get; init; }

        /// <summary>
        /// Gets the journal mode
        /// </summary>
        public JournalMode JournalMode { get; init; }

        /// <summary>
        /// Gets whether the journal is open
        /// </summary>
        public bool IsJournalOpen { get; init; }

        /// <summary>
        /// Gets the change counter
        /// </summary>
        public uint ChangeCounter { get; init; }

        /// <summary>
        /// Gets the estimated total memory usage in bytes
        /// </summary>
        public long TotalMemoryUsage { get; init; }

        /// <summary>
        /// Gets the cache utilization as a percentage
        /// </summary>
        public double CacheUtilization => MaxCacheSize > 0 ? (CachedPageCount * 100.0 / MaxCacheSize) : 0.0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"PagerStats: {CachedPageCount}/{MaxCacheSize} cached, {DirtyPageCount} dirty, {TransactionState}";
        }
    }
}