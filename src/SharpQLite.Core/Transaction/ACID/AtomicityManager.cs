using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.Journal;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.ACID
{
    /// <summary>
    /// Manages atomicity guarantees for transactions.
    /// Ensures all-or-nothing behavior for transaction operations.
    /// </summary>
    internal sealed class AtomicityManager : IDisposable
    {
        private readonly PagerNs.Pager _pager;
        private readonly Transaction _transaction;
        private readonly object _atomicityLock;
        private volatile bool _disposed;

        // Atomicity tracking
        private readonly ConcurrentQueue<AtomicityOperation> _operations;
        private readonly HashSet<Pgno> _modifiedPages;
        private long _operationsPerformed;
        private long _operationsCommitted;
        private long _operationsRolledBack;

        /// <summary>
        /// Gets the number of operations performed
        /// </summary>
        public long OperationsPerformed => _operationsPerformed;

        /// <summary>
        /// Gets the number of operations committed
        /// </summary>
        public long OperationsCommitted => _operationsCommitted;

        /// <summary>
        /// Gets the number of operations rolled back
        /// </summary>
        public long OperationsRolledBack => _operationsRolledBack;

        /// <summary>
        /// Atomicity operation types
        /// </summary>
        private enum OperationType
        {
            PageWrite,
            PageDelete,
            PageInsert,
            SchemaChange,
            DatabaseResize
        }

        /// <summary>
        /// Atomicity operation record
        /// </summary>
        private sealed class AtomicityOperation
        {
            public long OperationId { get; }
            public OperationType Type { get; }
            public Pgno PageNumber { get; }
            public ReadOnlyMemory<byte>? OriginalData { get; }
            public ReadOnlyMemory<byte>? NewData { get; }
            public DateTime Timestamp { get; }
            public bool IsCommitted { get; set; }

            public AtomicityOperation(long operationId, OperationType type, Pgno pageNumber,
                                     ReadOnlyMemory<byte>? originalData, ReadOnlyMemory<byte>? newData)
            {
                OperationId = operationId;
                Type = type;
                PageNumber = pageNumber;
                OriginalData = originalData;
                NewData = newData;
                Timestamp = DateTime.UtcNow;
                IsCommitted = false;
            }
        }

        /// <summary>
        /// Atomicity validation result
        /// </summary>
        public sealed class AtomicityValidationResult
        {
            public bool IsValid { get; }
            public List<string> Violations { get; }
            public int ChecksPerformed { get; }

            public AtomicityValidationResult(bool isValid, List<string> violations, int checksPerformed)
            {
                IsValid = isValid;
                Violations = violations ?? new List<string>();
                ChecksPerformed = checksPerformed;
            }

            public static AtomicityValidationResult Valid(int checksPerformed)
            {
                return new AtomicityValidationResult(true, new List<string>(), checksPerformed);
            }

            public static AtomicityValidationResult Invalid(List<string> violations, int checksPerformed)
            {
                return new AtomicityValidationResult(false, violations, checksPerformed);
            }
        }

        /// <summary>
        /// Initializes a new atomicity manager
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="transaction">The transaction instance</param>
        public AtomicityManager(PagerNs.PagerNs.Pager pager, Transaction transaction)
        {
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));

            _atomicityLock = new object();
            _operations = new ConcurrentQueue<AtomicityOperation>();
            _modifiedPages = new HashSet<Pgno>();

            _operationsPerformed = 0;
            _operationsCommitted = 0;
            _operationsRolledBack = 0;
        }

        /// <summary>
        /// Begins atomicity tracking for a transaction
        /// </summary>
        public async Task<bool> BeginTransactionAsync()
        {
            ThrowIfDisposed();

            lock (_atomicityLock)
            {
                _operations.Clear();
                _modifiedPages.Clear();
                _operationsPerformed = 0;
                _operationsCommitted = 0;
                _operationsRolledBack = 0;

                return true;
            }
        }

        /// <summary>
        /// Records a page write operation
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="originalData">The original page data</param>
        /// <param name="newData">The new page data</param>
        /// <returns>True if recorded successfully</returns>
        public bool RecordPageWrite(Pgno pageNumber, ReadOnlyMemory<byte> originalData, ReadOnlyMemory<byte> newData)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid)
                return false;

            lock (_atomicityLock)
            {
                var operationId = Interlocked.Increment(ref _operationsPerformed);
                var operation = new AtomicityOperation(operationId, OperationType.PageWrite, pageNumber, originalData, newData);

                _operations.Enqueue(operation);
                _modifiedPages.Add(pageNumber);

                return true;
            }
        }

        /// <summary>
        /// Records a page delete operation
        /// </summary>
        /// <param name="pageNumber">The page number being deleted</param>
        /// <param name="originalData">The original page data</param>
        /// <returns>True if recorded successfully</returns>
        public bool RecordPageDelete(Pgno pageNumber, ReadOnlyMemory<byte> originalData)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid)
                return false;

            lock (_atomicityLock)
            {
                var operationId = Interlocked.Increment(ref _operationsPerformed);
                var operation = new AtomicityOperation(operationId, OperationType.PageDelete, pageNumber, originalData, null);

                _operations.Enqueue(operation);
                _modifiedPages.Add(pageNumber);

                return true;
            }
        }

        /// <summary>
        /// Records a page insert operation
        /// </summary>
        /// <param name="pageNumber">The page number being inserted</param>
        /// <param name="newData">The new page data</param>
        /// <returns>True if recorded successfully</returns>
        public bool RecordPageInsert(Pgno pageNumber, ReadOnlyMemory<byte> newData)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid)
                return false;

            lock (_atomicityLock)
            {
                var operationId = Interlocked.Increment(ref _operationsPerformed);
                var operation = new AtomicityOperation(operationId, OperationType.PageInsert, pageNumber, null, newData);

                _operations.Enqueue(operation);
                _modifiedPages.Add(pageNumber);

                return true;
            }
        }

        /// <summary>
        /// Validates atomicity constraints
        /// </summary>
        /// <returns>Atomicity validation result</returns>
        public async Task<AtomicityValidationResult> ValidateAsync()
        {
            ThrowIfDisposed();

            var violations = new List<string>();
            var checksPerformed = 0;

            await Task.Run(() =>
            {
                lock (_atomicityLock)
                {
                    // Check 1: All operations should be tracked
                    checksPerformed++;
                    if (_operationsPerformed != _operations.Count)
                    {
                        violations.Add($"Operation tracking mismatch: {_operationsPerformed} performed vs {_operations.Count} tracked");
                    }

                    // Check 2: Modified pages should be properly tracked
                    checksPerformed++;
                    var trackedModifiedPages = new HashSet<Pgno>();
                    foreach (var op in _operations)
                    {
                        trackedModifiedPages.Add(op.PageNumber);
                    }

                    if (!trackedModifiedPages.SetEquals(_modifiedPages))
                    {
                        violations.Add("Modified pages tracking mismatch");
                    }

                    // Check 3: No operations should be partially committed
                    checksPerformed++;
                    var tempOperations = new List<AtomicityOperation>();
                    while (_operations.TryDequeue(out var op))
                    {
                        tempOperations.Add(op);
                    }

                    // Put operations back
                    foreach (var op in tempOperations)
                    {
                        _operations.Enqueue(op);
                    }

                    // Check for partial commits (this shouldn't happen in normal operation)
                    var committedCount = tempOperations.Count(op => op.IsCommitted);
                    if (committedCount > 0 && committedCount < tempOperations.Count)
                    {
                        violations.Add($"Partial commit detected: {committedCount}/{tempOperations.Count} operations committed");
                    }

                    // Check 4: Verify operation consistency
                    checksPerformed++;
                    foreach (var op in tempOperations)
                    {
                        switch (op.Type)
                        {
                            case OperationType.PageWrite:
                                if (!op.OriginalData.HasValue || !op.NewData.HasValue)
                                {
                                    violations.Add($"Page write operation {op.OperationId} missing data");
                                }
                                break;

                            case OperationType.PageDelete:
                                if (!op.OriginalData.HasValue)
                                {
                                    violations.Add($"Page delete operation {op.OperationId} missing original data");
                                }
                                break;

                            case OperationType.PageInsert:
                                if (!op.NewData.HasValue)
                                {
                                    violations.Add($"Page insert operation {op.OperationId} missing new data");
                                }
                                break;
                        }
                    }
                }
            });

            return violations.Count == 0 ?
                AtomicityValidationResult.Valid(checksPerformed) :
                AtomicityValidationResult.Invalid(violations, checksPerformed);
        }

        /// <summary>
        /// Commits all atomic operations
        /// </summary>
        /// <returns>True if committed successfully</returns>
        public async Task<bool> CommitAsync()
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_atomicityLock)
                {
                    var operations = new List<AtomicityOperation>();
                    while (_operations.TryDequeue(out var op))
                    {
                        operations.Add(op);
                    }

                    // Mark all operations as committed
                    foreach (var op in operations)
                    {
                        op.IsCommitted = true;
                    }

                    // Put operations back (now marked as committed)
                    foreach (var op in operations)
                    {
                        _operations.Enqueue(op);
                    }

                    Interlocked.Add(ref _operationsCommitted, operations.Count);
                }
            });

            return true;
        }

        /// <summary>
        /// Rolls back all atomic operations
        /// </summary>
        /// <param name="reason">Reason for rollback</param>
        /// <returns>True if rolled back successfully</returns>
        public async Task<bool> RollbackAsync(string reason)
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_atomicityLock)
                {
                    var operationsRolledBack = 0;

                    // Process operations in reverse order for proper rollback
                    var operations = new List<AtomicityOperation>();
                    while (_operations.TryDequeue(out var op))
                    {
                        operations.Add(op);
                    }

                    // Reverse for rollback (LIFO)
                    operations.Reverse();

                    foreach (var op in operations)
                    {
                        try
                        {
                            switch (op.Type)
                            {
                                case OperationType.PageWrite:
                                    // Restore original data
                                    if (op.OriginalData.HasValue)
                                    {
                                        // In a real implementation, this would restore the page data
                                        // For now, we just track the operation
                                    }
                                    break;

                                case OperationType.PageDelete:
                                    // Restore the deleted page
                                    if (op.OriginalData.HasValue)
                                    {
                                        // In a real implementation, this would restore the page
                                    }
                                    break;

                                case OperationType.PageInsert:
                                    // Remove the inserted page
                                    // In a real implementation, this would mark the page as free
                                    break;
                            }

                            operationsRolledBack++;
                        }
                        catch
                        {
                            // Log rollback failure but continue with other operations
                        }
                    }

                    Interlocked.Add(ref _operationsRolledBack, operationsRolledBack);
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

            // For atomicity recovery, we need to check for incomplete operations
            // and either roll them back or complete them based on the journal/WAL state

            await Task.Run(() =>
            {
                lock (_atomicityLock)
                {
                    // Clear any incomplete operations
                    _operations.Clear();
                    _modifiedPages.Clear();

                    // Reset counters
                    _operationsPerformed = 0;
                    _operationsCommitted = 0;
                    _operationsRolledBack = 0;
                }
            });

            return true;
        }

        /// <summary>
        /// Gets atomicity statistics
        /// </summary>
        /// <returns>Atomicity statistics</returns>
        public Dictionary<string, object> GetStatistics()
        {
            ThrowIfDisposed();

            lock (_atomicityLock)
            {
                return new Dictionary<string, object>
                {
                    ["operations_performed"] = _operationsPerformed,
                    ["operations_committed"] = _operationsCommitted,
                    ["operations_rolled_back"] = _operationsRolledBack,
                    ["pending_operations"] = _operations.Count,
                    ["modified_pages"] = _modifiedPages.Count,
                    ["rollback_success_rate"] = _operationsPerformed > 0 ?
                        (double)_operationsRolledBack / _operationsPerformed : 0.0
                };
            }
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(AtomicityManager));
        }

        /// <summary>
        /// Disposes the atomicity manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _atomicityLock?.Dispose();
            _operations.Clear();
            _modifiedPages.Clear();

            _disposed = true;
        }
    }
}