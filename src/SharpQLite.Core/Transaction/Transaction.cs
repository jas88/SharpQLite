using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction
{
    /// <summary>
    /// Core Transaction implementation with full ACID compliance and lifecycle management.
    /// Provides high-performance concurrent transaction processing with isolation levels.
    /// </summary>
    public sealed class Transaction : IDisposable
    {
        private readonly long _transactionId;
        private readonly PagerNs.Pager _pager;
        private readonly TransactionOptions _options;
        private readonly List<TransactionSavepoint> _savepoints;
        private readonly ConcurrentQueue<TransactionConflict> _conflicts;
        private readonly ReaderWriterLockSlim _stateLock;
        private volatile bool _disposed;

        // Transaction state
        private TransactionState _state;
        private DateTime _startTime;
        private DateTime? _endTime;
        private long _readOperations;
        private long _writeOperations;
        private long _pagesRead;
        private long _pagesWritten;

        // WAL components (if available)
        private WalWriter? _walWriter;
        private WalReader? _walReader;
        private int _walReaderId;

        // Transaction management
        private uint _initialDatabaseSize;
        private uint _initialChangeCounter;
        private uint _initialSchemaCookie;
        private readonly HashSet<Pgno> _readPages;
        private readonly HashSet<Pgno> _writtenPages;

        /// <summary>
        /// Gets the transaction ID
        /// </summary>
        public long TransactionId => _transactionId;

        /// <summary>
        /// Gets the transaction state
        /// </summary>
        public TransactionState State => _state;

        /// <summary>
        /// Gets the transaction options
        /// </summary>
        public TransactionOptions Options => _options;

        /// <summary>
        /// Gets the isolation level
        /// </summary>
        public IsolationLevel IsolationLevel => _options.IsolationLevel;

        /// <summary>
        /// Gets the access mode
        /// </summary>
        public TransactionAccessMode AccessMode => _options.AccessMode;

        /// <summary>
        /// Gets whether this is a read-only transaction
        /// </summary>
        public bool IsReadOnly => _options.AccessMode == TransactionAccessMode.ReadOnly;

        /// <summary>
        /// Gets whether this is an active transaction
        /// </summary>
        public bool IsActive => _state == TransactionState.Active;

        /// <summary>
        /// Gets the transaction start time
        /// </summary>
        public DateTime StartTime => _startTime;

        /// <summary>
        /// Gets the transaction duration
        /// </summary>
        public TimeSpan Duration => _endTime.HasValue ? _endTime.Value - _startTime : DateTime.UtcNow - _startTime;

        /// <summary>
        /// Gets the number of savepoints
        /// </summary>
        public int SavepointCount => _savepoints.Count;

        /// <summary>
        /// Gets the number of read operations
        /// </summary>
        public long ReadOperations => _readOperations;

        /// <summary>
        /// Gets the number of write operations
        /// </summary>
        public long WriteOperations => _writeOperations;

        /// <summary>
        /// Gets the number of pages read
        /// </summary>
        public long PagesRead => _pagesRead;

        /// <summary>
        /// Gets the number of pages written
        /// </summary>
        public long PagesWritten => _pagesWritten;

        /// <summary>
        /// Gets whether conflicts have occurred
        /// </summary>
        public bool HasConflicts => !_conflicts.IsEmpty;

        /// <summary>
        /// Gets whether WAL mode is active
        /// </summary>
        public bool IsWalActive => _walWriter != null;

        private static long _nextTransactionId = 1;

        /// <summary>
        /// Initializes a new transaction
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="options">Transaction options</param>
        /// <param name="walWriter">Optional WAL writer</param>
        /// <param name="walReader">Optional WAL reader</param>
        internal Transaction(PagerNs.Pager pager, TransactionOptions options, WalWriter? walWriter = null, WalReader? walReader = null)
        {
            _transactionId = Interlocked.Increment(ref _nextTransactionId);
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _savepoints = new List<TransactionSavepoint>();
            _conflicts = new ConcurrentQueue<TransactionConflict>();
            _stateLock = new ReaderWriterLockSlim();

            _options.Validate();

            _state = TransactionState.Inactive;
            _startTime = DateTime.UtcNow;
            _endTime = null;
            _readOperations = 0;
            _writeOperations = 0;
            _pagesRead = 0;
            _pagesWritten = 0;

            _walWriter = walWriter;
            _walReader = walReader;
            _walReaderId = -1;

            _readPages = new HashSet<Pgno>();
            _writtenPages = new HashSet<Pgno>();

            // Capture initial database state
            _initialDatabaseSize = pager.DatabaseSize;
            _initialChangeCounter = pager.ChangeCounter;
            _initialSchemaCookie = pager.SchemaCookie;
        }

        /// <summary>
        /// Begins the transaction
        /// </summary>
        /// <returns>True if the transaction was started successfully</returns>
        public async Task<bool> BeginAsync()
        {
            ThrowIfDisposed();

            _stateLock.EnterWriteLock();
            try
            {
                if (_state != TransactionState.Inactive)
                    throw new InvalidOperationException($"Transaction is already in state: {_state}");

                _state = TransactionState.Active;

                // Start pager transaction based on access mode
                bool success = IsReadOnly ?
                    await _pager.BeginReadTransactionAsync() :
                    await _pager.BeginWriteTransactionAsync();

                if (!success)
                {
                    _state = TransactionState.Failed;
                    return false;
                }

                // Set up WAL reader if using WAL mode
                if (_options.UseWalIfAvailable && _walReader != null)
                {
                    _walReaderId = _walReader.BeginReadTransaction($"Txn{_transactionId}");
                }

                // Acquire locks based on begin mode
                await AcquireLocksAsync();

                LogTransactionEvent("Transaction started");
                return true;
            }
            catch (Exception ex)
            {
                _state = TransactionState.Failed;
                RecordConflict(ConflictResolution.Rollback, -1, $"Failed to begin transaction: {ex.Message}");
                return false;
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Commits the transaction
        /// </summary>
        /// <returns>Transaction result</returns>
        public async Task<TransactionResult> CommitAsync()
        {
            ThrowIfDisposed();

            _stateLock.EnterWriteLock();
            try
            {
                if (_state != TransactionState.Active)
                {
                    var errorMessage = $"Cannot commit transaction in state: {_state}";
                    return TransactionResult.Failed(_state, errorMessage, GetStatistics());
                }

                _state = TransactionState.Committing;

                try
                {
                    // Validate transaction constraints
                    if (!await ValidateTransactionAsync())
                    {
                        await RollbackAsyncInternal("Transaction validation failed");
                        return TransactionResult.SuccessRolledBack(GetStatistics(), "Validation failed");
                    }

                    // Write to WAL if using WAL mode
                    if (IsWalActive && _walWriter != null)
                    {
                        await WriteToWalAsync();
                    }

                    // Commit pager transaction
                    bool success = await _pager.CommitAsync();

                    if (success)
                    {
                        _state = TransactionState.Committed;
                        _endTime = DateTime.UtcNow;
                        LogTransactionEvent("Transaction committed successfully");
                        return TransactionResult.SuccessCommitted(GetStatistics());
                    }
                    else
                    {
                        await RollbackAsyncInternal("Pager commit failed");
                        return TransactionResult.SuccessRolledBack(GetStatistics(), "Pager commit failed");
                    }
                }
                catch (Exception ex)
                {
                    await RollbackAsyncInternal($"Commit failed: {ex.Message}");
                    return TransactionResult.Failed(TransactionState.Failed, ex.Message, GetStatistics());
                }
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back the transaction
        /// </summary>
        /// <param name="reason">Optional reason for rollback</param>
        /// <returns>Transaction result</returns>
        public async Task<TransactionResult> RollbackAsync(string? reason = null)
        {
            ThrowIfDisposed();

            _stateLock.EnterWriteLock();
            try
            {
                if (_state == TransactionState.Committed || _state == TransactionState.RolledBack)
                {
                    return TransactionResult.SuccessRolledBack(GetStatistics(), reason ?? "Already completed");
                }

                await RollbackAsyncInternal(reason ?? "Explicit rollback");
                return TransactionResult.SuccessRolledBack(GetStatistics(), reason);
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Creates a savepoint
        /// </summary>
        /// <param name="name">Savepoint name</param>
        /// <returns>True if savepoint was created successfully</returns>
        public bool CreateSavepoint(string name)
        {
            ThrowIfDisposed();

            if (_state != TransactionState.Active)
                throw new InvalidOperationException("Cannot create savepoint in inactive transaction");

            if (_savepoints.Count >= _options.MaxSavepoints)
                throw new InvalidOperationException($"Maximum savepoints ({_options.MaxSavepoints}) exceeded");

            _stateLock.EnterWriteLock();
            try
            {
                var savepoint = new TransactionSavepoint(
                    name,
                    _pager.DatabaseSize,
                    _pager.ChangeCounter,
                    _pager.SchemaCookie,
                    _writtenPages.Count,
                    _savepoints.Count);

                _savepoints.Add(savepoint);
                LogTransactionEvent($"Savepoint created: {name}");
                return true;
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Releases a savepoint
        /// </summary>
        /// <param name="name">Savepoint name</param>
        /// <returns>True if savepoint was released successfully</returns>
        public bool ReleaseSavepoint(string name)
        {
            ThrowIfDisposed();

            if (_state != TransactionState.Active)
                throw new InvalidOperationException("Cannot release savepoint in inactive transaction");

            _stateLock.EnterWriteLock();
            try
            {
                for (int i = _savepoints.Count - 1; i >= 0; i--)
                {
                    if (_savepoints[i].Name == name)
                    {
                        _savepoints.RemoveAt(i);
                        LogTransactionEvent($"Savepoint released: {name}");
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back to a savepoint
        /// </summary>
        /// <param name="name">Savepoint name</param>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackToSavepointAsync(string name)
        {
            ThrowIfDisposed();

            if (_state != TransactionState.Active)
                throw new InvalidOperationException("Cannot rollback to savepoint in inactive transaction");

            _stateLock.EnterWriteLock();
            try
            {
                // Find the savepoint
                TransactionSavepoint? targetSavepoint = null;
                int removeIndex = -1;

                for (int i = _savepoints.Count - 1; i >= 0; i--)
                {
                    if (_savepoints[i].Name == name)
                    {
                        targetSavepoint = _savepoints[i];
                        removeIndex = i;
                        break;
                    }
                }

                if (targetSavepoint == null)
                    return false;

                // Restore pager state
                await _pager.RollbackToSavepointAsync(targetSavepoint.PagerSavepoint);

                // Remove savepoints created after this one
                _savepoints.RemoveRange(removeIndex, _savepoints.Count - removeIndex);

                LogTransactionEvent($"Rolled back to savepoint: {name}");
                return true;
            }
            finally
            {
                _stateLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Reads a page from the database
        /// </summary>
        /// <param name="pageNumber">The page number to read</param>
        /// <returns>Page data or null if not found</returns>
        public async Task<ReadOnlyMemory<byte>?> ReadPageAsync(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (_state != TransactionState.Active)
                throw new InvalidOperationException("Cannot read in inactive transaction");

            if (!pageNumber.IsValid)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));

            Interlocked.Increment(ref _readOperations);

            // Check WAL first if using WAL mode
            if (IsWalActive && _walReaderId >= 0 && _walReader != null)
            {
                var walData = await _walReader.ReadPageAsync(_walReaderId, pageNumber);
                if (walData.HasValue)
                {
                    _readPages.Add(pageNumber);
                    Interlocked.Increment(ref _pagesRead);
                    return walData;
                }
            }

            // Read from pager
            var pageData = await _pager.GetPageAsync(pageNumber);
            _readPages.Add(pageNumber);
            Interlocked.Increment(ref _pagesRead);

            return pageData;
        }

        /// <summary>
        /// Writes a page to the database
        /// </summary>
        /// <param name="pageNumber">The page number to write</param>
        /// <param name="pageData">The page data</param>
        /// <returns>True if written successfully</returns>
        public async Task<bool> WritePageAsync(Pgno pageNumber, ReadOnlyMemory<byte> pageData)
        {
            ThrowIfDisposed();

            if (_state != TransactionState.Active)
                throw new InvalidOperationException("Cannot write in inactive transaction");

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot write in read-only transaction");

            if (!pageNumber.IsValid)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));

            Interlocked.Increment(ref _writeOperations);

            // Mark page as dirty in pager
            bool success = _pager.MarkPageDirty(pageNumber);

            if (success)
            {
                _writtenPages.Add(pageNumber);
                Interlocked.Increment(ref _pagesWritten);
            }

            return success;
        }

        /// <summary>
        /// Gets transaction statistics
        /// </summary>
        /// <returns>Transaction statistics</returns>
        public TransactionStatistics GetStatistics()
        {
            return new TransactionStatistics(
                _transactionId,
                _startTime,
                _endTime,
                _state,
                _options.IsolationLevel,
                _options.AccessMode,
                _readOperations,
                _writeOperations,
                _pagesRead,
                _pagesWritten,
                _savepoints.Count
            );
        }

        /// <summary>
        /// Gets all conflicts that occurred during the transaction
        /// </summary>
        /// <returns>List of conflicts</returns>
        public List<TransactionConflict> GetConflicts()
        {
            var conflicts = new List<TransactionConflict>();
            while (_conflicts.TryDequeue(out var conflict))
            {
                conflicts.Add(conflict);
            }
            return conflicts;
        }

        /// <summary>
        /// Internal rollback method
        /// </summary>
        private async Task RollbackAsyncInternal(string reason)
        {
            if (_state == TransactionState.Committed || _state == TransactionState.RolledBack)
                return;

            _state = TransactionState.RollingBack;

            try
            {
                // Rollback pager transaction
                await _pager.RollbackAsync();

                // Clear savepoints
                _savepoints.Clear();

                _state = TransactionState.RolledBack;
                _endTime = DateTime.UtcNow;
                LogTransactionEvent($"Transaction rolled back: {reason}");
            }
            catch
            {
                _state = TransactionState.Failed;
            }
        }

        /// <summary>
        /// Validates transaction before commit
        /// </summary>
        private async Task<bool> ValidateTransactionAsync()
        {
            // Check for conflicts
            if (HasConflicts && _options.ConflictResolution == ConflictResolution.Rollback)
            {
                return false;
            }

            // Validate foreign keys if enabled
            if (_options.EnableForeignKeys)
            {
                // TODO: Implement foreign key validation
            }

            // Check isolation level constraints
            if (_options.IsolationLevel == IsolationLevel.Serializable)
            {
                // TODO: Implement serializable validation (check for phantom reads)
            }

            return true;
        }

        /// <summary>
        /// Writes transaction data to WAL
        /// </summary>
        private async Task WriteToWalAsync()
        {
            if (_walWriter == null || !IsWalActive)
                return;

            // Write all modified pages to WAL
            var frames = new List<(Pgno, ReadOnlyMemory<byte>, uint)>();

            foreach (var pageNumber in _writtenPages)
            {
                var pageData = await _pager.GetPageAsync(pageNumber);
                if (pageData.Length > 0)
                {
                    frames.Add((pageNumber, pageData, _pager.DatabaseSize));
                }
            }

            if (frames.Count > 0)
            {
                await _walWriter.WriteFramesAsync(frames);
            }
        }

        /// <summary>
        /// Acquires locks based on begin mode
        /// </summary>
        private async Task AcquireLocksAsync()
        {
            // TODO: Implement proper locking based on begin mode
            // For now, the pager handles basic locking

            switch (_options.BeginMode)
            {
                case TransactionBeginMode.Deferred:
                    // No immediate locks
                    break;
                case TransactionBeginMode.Immediate:
                    // Reserve write lock
                    break;
                case TransactionBeginMode.Exclusive:
                    // Acquire exclusive lock
                    break;
            }
        }

        /// <summary>
        /// Records a transaction conflict
        /// </summary>
        private void RecordConflict(ConflictResolution conflictType, long conflictingTransactionId, string description)
        {
            var conflict = new TransactionConflict(conflictType, conflictingTransactionId, description);
            _conflicts.Enqueue(conflict);

            if (_options.EnableLogging)
            {
                LogTransactionEvent($"Conflict recorded: {conflict}");
            }
        }

        /// <summary>
        /// Logs transaction events
        /// </summary>
        private void LogTransactionEvent(string message)
        {
            if (_options.EnableLogging)
            {
                // TODO: Implement proper logging
                Console.WriteLine($"[Txn {_transactionId}] {message}");
            }
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(Transaction));
        }

        /// <summary>
        /// Disposes the transaction
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            // Auto-rollback if transaction is active
            if (_state == TransactionState.Active)
            {
                try
                {
                    RollbackAsync("Transaction disposed").GetAwaiter().GetResult();
                }
                catch
                {
                    // Ignore rollback errors during disposal
                }
            }

            // Clean up WAL reader
            if (_walReaderId >= 0 && _walReader != null)
            {
                _walReader.EndReadTransaction(_walReaderId);
            }

            _stateLock?.Dispose();
            _savepoints.Clear();
            _readPages.Clear();
            _writtenPages.Clear();

            _disposed = true;
        }
    }

    /// <summary>
    /// Internal transaction savepoint representation
    /// </summary>
    internal sealed class TransactionSavepoint
    {
        public string Name { get; }
        public uint DatabaseSize { get; }
        public uint ChangeCounter { get; }
        public uint SchemaCookie { get; }
        public int WrittenPagesCount { get; }
        public PagerNs.Savepoint PagerSavepoint { get; }

        public TransactionSavepoint(string name, uint databaseSize, uint changeCounter, uint schemaCookie,
                                   int writtenPagesCount, PagerNs.Savepoint pagerSavepoint)
        {
            Name = name;
            DatabaseSize = databaseSize;
            ChangeCounter = changeCounter;
            SchemaCookie = schemaCookie;
            WrittenPagesCount = writtenPagesCount;
            PagerSavepoint = pagerSavepoint;
        }
    }
}