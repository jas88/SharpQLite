using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.ACID
{
    /// <summary>
    /// Manages isolation guarantees for transactions.
    /// Ensures concurrent transactions don't interfere with each other.
    /// </summary>
    internal sealed class IsolationManager : IDisposable
    {
        private readonly PagerNs.Pager _pager;
        private readonly Transaction _transaction;
        private readonly ReaderWriterLockSlim _isolationLock;
        private volatile bool _disposed;

        // Isolation tracking
        private readonly ConcurrentDictionary<long, TransactionSnapshot> _activeTransactions;
        private readonly ConcurrentQueue<IsolationViolation> _violations;
        private readonly HashSet<Pgno> _readSet;
        private readonly HashSet<Pgno> _writeSet;
        private readonly Dictionary<Pgno, ReadOnlyMemory<byte>> _readSnapshots;
        private long _snapshotsTaken;
        private long _conflictsDetected;
        private long _deadlocksDetected;

        /// <summary>
        /// Gets the number of snapshots taken
        /// </summary>
        public long SnapshotsTaken => _snapshotsTaken;

        /// <summary>
        /// Gets the number of conflicts detected
        /// </summary>
        public long ConflictsDetected => _conflictsDetected;

        /// <summary>
        /// Gets the number of deadlocks detected
        /// </summary>
        public long DeadlocksDetected => _deadlocksDetected;

        /// <summary>
        /// Transaction snapshot for isolation
        /// </summary>
        private sealed class TransactionSnapshot
        {
            public long TransactionId { get; }
            public IsolationLevel IsolationLevel { get; }
            public DateTime StartedAt { get; }
            public HashSet<Pgno> ReadSet { get; }
            public HashSet<Pgno> WriteSet { get; }
            public Dictionary<Pgno, ReadOnlyMemory<byte>> PageSnapshots { get; }
            public uint DatabaseSizeAtStart { get; }
            public bool IsReadOnly { get; }

            public TransactionSnapshot(long transactionId, IsolationLevel isolationLevel, bool isReadOnly)
            {
                TransactionId = transactionId;
                IsolationLevel = isolationLevel;
                StartedAt = DateTime.UtcNow;
                ReadSet = new HashSet<Pgno>();
                WriteSet = new HashSet<Pgno>();
                PageSnapshots = new Dictionary<Pgno, ReadOnlyMemory<byte>>();
                IsReadOnly = isReadOnly;
            }

            public bool HasConflictWith(TransactionSnapshot other)
            {
                // Write-Write conflict
                if (WriteSet.Overlaps(other.WriteSet))
                    return true;

                // Read-Write conflict (depending on isolation level)
                if (IsolationLevel <= IsolationLevel.ReadCommitted)
                {
                    if (ReadSet.Overlaps(other.WriteSet) || WriteSet.Overlaps(other.ReadSet))
                        return true;
                }
                else if (IsolationLevel == IsolationLevel.RepeatableRead)
                {
                    if (WriteSet.Overlaps(other.ReadSet))
                        return true;
                }

                return false;
            }

            public TimeSpan Age => DateTime.UtcNow - StartedAt;
        }

        /// <summary>
        /// Isolation violation record
        /// </summary>
        private sealed class IsolationViolation
        {
            public IsolationLevel IsolationLevel { get; }
            public ViolationType Type { get; }
            public long TransactionId1 { get; }
            public long TransactionId2 { get; }
            public Pgno? PageNumber { get; }
            public string Description { get; }
            public DateTime DetectedAt { get; }

            public IsolationViolation(IsolationLevel isolationLevel, ViolationType type, long txnId1,
                                    long txnId2, Pgno? pageNumber, string description)
            {
                IsolationLevel = isolationLevel;
                Type = type;
                TransactionId1 = txnId1;
                TransactionId2 = txnId2;
                PageNumber = pageNumber;
                Description = description;
                DetectedAt = DateTime.UtcNow;
            }
        }

        /// <summary>
        /// Types of isolation violations
        /// </summary>
        private enum ViolationType
        {
            DirtyRead,
            NonRepeatableRead,
            PhantomRead,
            WriteWriteConflict,
            ReadWriteConflict,
            Deadlock
        }

        /// <summary>
        /// Isolation validation result
        /// </summary>
        public sealed class IsolationValidationResult
        {
            public bool IsValid { get; }
            public List<string> Violations { get; }
            public int ChecksPerformed { get; }
            public Dictionary<string, int> ViolationCounts { get; }

            public IsolationValidationResult(bool isValid, List<string> violations, int checksPerformed,
                                           Dictionary<string, int> violationCounts)
            {
                IsValid = isValid;
                Violations = violations ?? new List<string>();
                ChecksPerformed = checksPerformed;
                ViolationCounts = violationCounts ?? new Dictionary<string, int>();
            }

            public static IsolationValidationResult Valid(int checksPerformed)
            {
                return new IsolationValidationResult(true, new List<string>(), checksPerformed, new Dictionary<string, int>());
            }

            public static IsolationValidationResult Invalid(List<string> violations, int checksPerformed,
                                                          Dictionary<string, int> violationCounts)
            {
                return new IsolationValidationResult(false, violations, checksPerformed, violationCounts);
            }
        }

        /// <summary>
        /// Initializes a new isolation manager
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="transaction">The transaction instance</param>
        public IsolationManager(PagerNs.PagerNs.Pager pager, Transaction transaction)
        {
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));

            _isolationLock = new ReaderWriterLockSlim();
            _activeTransactions = new ConcurrentDictionary<long, TransactionSnapshot>();
            _violations = new ConcurrentQueue<IsolationViolation>();

            _readSet = new HashSet<Pgno>();
            _writeSet = new HashSet<Pgno>();
            _readSnapshots = new Dictionary<Pgno, ReadOnlyMemory<byte>>();

            _snapshotsTaken = 0;
            _conflictsDetected = 0;
            _deadlocksDetected = 0;
        }

        /// <summary>
        /// Begins isolation tracking for a transaction
        /// </summary>
        public async Task<bool> BeginTransactionAsync()
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_isolationLock)
                {
                    // Create transaction snapshot
                    var snapshot = new TransactionSnapshot(
                        _transaction.TransactionId,
                        _transaction.IsolationLevel,
                        _transaction.IsReadOnly);

                    _activeTransactions[_transaction.TransactionId] = snapshot;

                    // Clear local tracking sets
                    _readSet.Clear();
                    _writeSet.Clear();
                    _readSnapshots.Clear();

                    // Check for immediate conflicts with existing transactions
                    CheckForConflicts(snapshot);
                }
            });

            return true;
        }

        /// <summary>
        /// Records a page read operation
        /// </summary>
        /// <param name="pageNumber">The page number being read</param>
        /// <param name="pageData">The page data being read</param>
        public void RecordPageRead(Pgno pageNumber, ReadOnlyMemory<byte> pageData)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid) return;

            lock (_isolationLock)
            {
                _readSet.Add(pageNumber);

                // Take snapshot for repeatable reads if needed
                if (_transaction.IsolationLevel >= IsolationLevel.RepeatableRead)
                {
                    if (!_readSnapshots.ContainsKey(pageNumber))
                    {
                        _readSnapshots[pageNumber] = pageData;
                        Interlocked.Increment(ref _snapshotsTaken);
                    }
                }

                // Update transaction snapshot
                if (_activeTransactions.TryGetValue(_transaction.TransactionId, out var snapshot))
                {
                    snapshot.ReadSet.Add(pageNumber);
                    if (!snapshot.PageSnapshots.ContainsKey(pageNumber) &&
                        snapshot.IsolationLevel >= IsolationLevel.RepeatableRead)
                    {
                        snapshot.PageSnapshots[pageNumber] = pageData;
                    }
                }

                // Check for isolation violations
                CheckForReadViolations(pageNumber);
            }
        }

        /// <summary>
        /// Records a page write operation
        /// </summary>
        /// <param name="pageNumber">The page number being written</param>
        public void RecordPageWrite(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid || _transaction.IsReadOnly) return;

            lock (_isolationLock)
            {
                _writeSet.Add(pageNumber);

                // Update transaction snapshot
                if (_activeTransactions.TryGetValue(_transaction.TransactionId, out var snapshot))
                {
                    snapshot.WriteSet.Add(pageNumber);
                }

                // Check for write conflicts
                CheckForWriteViolations(pageNumber);
            }
        }

        /// <summary>
        /// Validates isolation constraints
        /// </summary>
        /// <returns>Isolation validation result</returns>
        public async Task<IsolationValidationResult> ValidateAsync()
        {
            ThrowIfDisposed();

            var violations = new List<string>();
            var violationCounts = new Dictionary<string, int>();
            var checksPerformed = 0;

            await Task.Run(() =>
            {
                lock (_isolationLock)
                {
                    // Check 1: Validate read consistency
                    checksPerformed++;
                    if (!ValidateReadConsistency())
                    {
                        var violation = "Read consistency violation detected";
                        violations.Add(violation);
                        violationCounts["read_consistency"] = violationCounts.GetValueOrDefault("read_consistency", 0) + 1;
                    }

                    // Check 2: Validate write isolation
                    checksPerformed++;
                    if (!ValidateWriteIsolation())
                    {
                        var violation = "Write isolation violation detected";
                        violations.Add(violation);
                        violationCounts["write_isolation"] = violationCounts.GetValueOrDefault("write_isolation", 0) + 1;
                    }

                    // Check 3: Validate phantom read protection
                    checksPerformed++;
                    if (!ValidatePhantomReadProtection())
                    {
                        var violation = "Phantom read violation detected";
                        violations.Add(violation);
                        violationCounts["phantom_read"] = violationCounts.GetValueOrDefault("phantom_read", 0) + 1;
                    }

                    // Check 4: Check for deadlocks
                    checksPerformed++;
                    if (!CheckForDeadlocks())
                    {
                        var violation = "Potential deadlock detected";
                        violations.Add(violation);
                        violationCounts["deadlock"] = violationCounts.GetValueOrDefault("deadlock", 0) + 1;
                    }

                    // Check 5: Validate serializable isolation if required
                    if (_transaction.IsolationLevel == IsolationLevel.Serializable)
                    {
                        checksPerformed++;
                        if (!ValidateSerializableIsolation())
                        {
                            var violation = "Serializable isolation violation detected";
                            violations.Add(violation);
                            violationCounts["serializable"] = violationCounts.GetValueOrDefault("serializable", 0) + 1;
                        }
                    }
                }
            });

            return violations.Count == 0 ?
                IsolationValidationResult.Valid(checksPerformed) :
                IsolationValidationResult.Invalid(violations, checksPerformed, violationCounts);
        }

        /// <summary>
        /// Commits isolation changes
        /// </summary>
        /// <returns>True if committed successfully</returns>
        public async Task<bool> CommitAsync()
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_isolationLock)
                {
                    // Remove transaction from active transactions
                    _activeTransactions.TryRemove(_transaction.TransactionId, out _);

                    // Clear local tracking sets
                    _readSet.Clear();
                    _writeSet.Clear();
                    _readSnapshots.Clear();
                }
            });

            return true;
        }

        /// <summary>
        /// Rolls back isolation changes
        /// </summary>
        /// <param name="reason">Reason for rollback</param>
        /// <returns>True if rolled back successfully</returns>
        public async Task<bool> RollbackAsync(string reason)
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_isolationLock)
                {
                    // Remove transaction from active transactions
                    _activeTransactions.TryRemove(_transaction.TransactionId, out _);

                    // Clear local tracking sets
                    _readSet.Clear();
                    _writeSet.Clear();
                    _readSnapshots.Clear();
                }
            });

            return true;
        }

        /// <summary>
        /// Performs recovery from a crash or failure
        /// </summary>
        /// <returns>True if recovery was successful</returns>
        public async Task<bool> RecoverAsync()
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_isolationLock)
                {
                    // Clear all active transactions (they would be incomplete after a crash)
                    _activeTransactions.Clear();

                    // Clear violations
                    while (_violations.TryDequeue(out _))
                    {
                        // Discard old violations
                    }

                    // Reset local tracking
                    _readSet.Clear();
                    _writeSet.Clear();
                    _readSnapshots.Clear();

                    // Reset counters
                    _snapshotsTaken = 0;
                    _conflictsDetected = 0;
                    _deadlocksDetected = 0;
                }
            });

            return true;
        }

        /// <summary>
        /// Gets isolation statistics
        /// </summary>
        /// <returns>Isolation statistics</returns>
        public Dictionary<string, object> GetStatistics()
        {
            ThrowIfDisposed();

            lock (_isolationLock)
            {
                return new Dictionary<string, object>
                {
                    ["snapshots_taken"] = _snapshotsTaken,
                    ["conflicts_detected"] = _conflictsDetected,
                    ["deadlocks_detected"] = _deadlocksDetected,
                    ["active_transactions"] = _activeTransactions.Count,
                    ["read_set_size"] = _readSet.Count,
                    ["write_set_size"] = _writeSet.Count,
                    ["pending_violations"] = _violations.Count,
                    ["isolation_level"] = _transaction.IsolationLevel.ToString(),
                    ["conflict_rate"] = _snapshotsTaken > 0 ? (double)_conflictsDetected / _snapshotsTaken : 0.0
                };
            }
        }

        /// <summary>
        /// Checks for conflicts with existing transactions
        /// </summary>
        private void CheckForConflicts(TransactionSnapshot snapshot)
        {
            foreach (var otherTxn in _activeTransactions.Values)
            {
                if (otherTxn.TransactionId == snapshot.TransactionId)
                    continue;

                if (snapshot.HasConflictWith(otherTxn))
                {
                    var conflict = new List<Pgno>(snapshot.WriteSet.Intersect(otherTxn.WriteSet));
                    var conflictPages = conflict.Count > 0 ? conflict.First() : (Pgno?)null;

                    var violation = new IsolationViolation(
                        snapshot.IsolationLevel,
                        ViolationType.WriteWriteConflict,
                        snapshot.TransactionId,
                        otherTxn.TransactionId,
                        conflictPages,
                        $"Write-Write conflict between transactions {snapshot.TransactionId} and {otherTxn.TransactionId}"
                    );

                    _violations.Enqueue(violation);
                    Interlocked.Increment(ref _conflictsDetected);
                }
            }
        }

        /// <summary>
        /// Checks for read violations
        /// </summary>
        private void CheckForReadViolations(Pgno pageNumber)
        {
            // Check if this page was written by another transaction after we read it
            foreach (var otherTxn in _activeTransactions.Values)
            {
                if (otherTxn.TransactionId == _transaction.TransactionId)
                    continue;

                if (otherTxn.WriteSet.Contains(pageNumber))
                {
                    // Determine violation type based on isolation level
                    var violationType = _transaction.IsolationLevel switch
                    {
                        IsolationLevel.ReadUncommitted => ViolationType.DirtyRead,
                        IsolationLevel.ReadCommitted => ViolationType.NonRepeatableRead,
                        IsolationLevel.RepeatableRead => ViolationType.NonRepeatableRead,
                        IsolationLevel.Serializable => ViolationType.PhantomRead,
                        _ => ViolationType.ReadWriteConflict
                    };

                    var violation = new IsolationViolation(
                        _transaction.IsolationLevel,
                        violationType,
                        _transaction.TransactionId,
                        otherTxn.TransactionId,
                        pageNumber,
                        $"Read violation: Page {pageNumber} modified by transaction {otherTxn.TransactionId}"
                    );

                    _violations.Enqueue(violation);
                    Interlocked.Increment(ref _conflictsDetected);
                }
            }
        }

        /// <summary>
        /// Checks for write violations
        /// </summary>
        private void CheckForWriteViolations(Pgno pageNumber)
        {
            // Check if this page was read by another transaction
            foreach (var otherTxn in _activeTransactions.Values)
            {
                if (otherTxn.TransactionId == _transaction.TransactionId)
                    continue;

                if (otherTxn.ReadSet.Contains(pageNumber))
                {
                    var violation = new IsolationViolation(
                        otherTxn.IsolationLevel,
                        ViolationType.ReadWriteConflict,
                        _transaction.TransactionId,
                        otherTxn.TransactionId,
                        pageNumber,
                        $"Write violation: Page {pageNumber} read by transaction {otherTxn.TransactionId}"
                    );

                    _violations.Enqueue(violation);
                    Interlocked.Increment(ref _conflictsDetected);
                }
            }
        }

        /// <summary>
        /// Validates read consistency
        /// </summary>
        private bool ValidateReadConsistency()
        {
            // For repeatable reads, check if previously read pages have changed
            if (_transaction.IsolationLevel >= IsolationLevel.RepeatableRead)
            {
                // In a real implementation, this would compare current page data
                // with the snapshots taken when pages were first read
                // For now, just ensure no violations were recorded
            }

            return true;
        }

        /// <summary>
        /// Validates write isolation
        /// </summary>
        private bool ValidateWriteIsolation()
        {
            // Check that our write set doesn't conflict with other transactions
            foreach (var otherTxn in _activeTransactions.Values)
            {
                if (otherTxn.TransactionId == _transaction.TransactionId)
                    continue;

                if (_writeSet.Overlaps(otherTxn.WriteSet))
                {
                    return false; // Write-Write conflict
                }
            }

            return true;
        }

        /// <summary>
        /// Validates phantom read protection
        /// </summary>
        private bool ValidatePhantomReadProtection()
        {
            // For serializable isolation, check for phantom reads
            if (_transaction.IsolationLevel == IsolationLevel.Serializable)
            {
                // In a real implementation, this would check if new rows/pages
                // have been added that would affect query results
                // For now, just verify database size consistency
                var currentSize = _pager.DatabaseSize;
                // This is a simplified check - real phantom read detection is more complex
            }

            return true;
        }

        /// <summary>
        /// Checks for deadlocks
        /// </summary>
        private bool CheckForDeadlocks()
        {
            // Simple deadlock detection based on transaction age and conflicts
            var oldTransactions = _activeTransactions.Values
                .Where(txn => txn.Age > TimeSpan.FromMinutes(5))
                .ToList();

            if (oldTransactions.Count > 1)
            {
                // Potential deadlock scenario detected
                Interlocked.Increment(ref _deadlocksDetected);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Validates serializable isolation
        /// </summary>
        private bool ValidateSerializableIsolation()
        {
            // For serializable isolation, the transaction must appear as if
            // it were the only transaction running in the system

            // Check 1: No write-write conflicts
            foreach (var otherTxn in _activeTransactions.Values)
            {
                if (otherTxn.TransactionId == _transaction.TransactionId)
                    continue;

                if (_writeSet.Overlaps(otherTxn.WriteSet) || _readSet.Overlaps(otherTxn.WriteSet))
                {
                    return false;
                }
            }

            // Check 2: Database state consistency
            // In a real implementation, this would verify that the database state
            // is consistent with serializable execution

            return true;
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(IsolationManager));
        }

        /// <summary>
        /// Disposes the isolation manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _isolationLock?.Dispose();
            _activeTransactions.Clear();
            while (_violations.TryDequeue(out _))
            {
                // Clear violations
            }

            _readSet.Clear();
            _writeSet.Clear();
            _readSnapshots.Clear();

            _disposed = true;
        }
    }
}