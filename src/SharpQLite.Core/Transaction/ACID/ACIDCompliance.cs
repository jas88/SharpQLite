using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.Journal;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.ACID
{
    /// <summary>
    /// ACID compliance implementation for SharpQLite transactions.
    /// Provides comprehensive atomicity, consistency, isolation, and durability guarantees.
    /// </summary>
    public sealed class ACIDCompliance : IDisposable
    {
        private readonly string _databaseFilename;
        private readonly PagerNs.Pager _pager;
        private readonly Transaction _transaction;
        private readonly ReaderWriterLockSlim _acidLock;
        private volatile bool _disposed;

        // ACID components
        private readonly AtomicityManager _atomicityManager;
        private readonly ConsistencyManager _consistencyManager;
        private readonly IsolationManager _isolationManager;
        private readonly DurabilityManager _durabilityManager;

        // Tracking
        private readonly ConcurrentQueue<ACIDEvent> _acidEvents;
        private readonly Dictionary<string, object> _acidMetrics;
        private long _totalTransactions;
        private long _committedTransactions;
        private long _rolledBackTransactions;
        private long _failedTransactions;

        /// <summary>
        /// Gets the number of total transactions processed
        /// </summary>
        public long TotalTransactions => _totalTransactions;

        /// <summary>
        /// Gets the number of committed transactions
        /// </summary>
        public long CommittedTransactions => _committedTransactions;

        /// <summary>
        /// Gets the number of rolled back transactions
        /// </summary>
        public long RolledBackTransactions => _rolledBackTransactions;

        /// <summary>
        /// Gets the number of failed transactions
        /// </summary>
        public long FailedTransactions => _failedTransactions;

        /// <summary>
        /// Gets the transaction success rate
        /// </summary>
        public double SuccessRate => _totalTransactions > 0 ? (double)_committedTransactions / _totalTransactions : 0.0;

        /// <summary>
        /// Gets whether ACID compliance is enabled
        /// </summary>
        public bool IsEnabled => !_disposed;

        /// <summary>
        /// ACID event types
        /// </summary>
        public enum ACIDEventType
        {
            /// <summary>
            /// Transaction started
            /// </summary>
            TransactionStarted,

            /// <summary>
            /// Transaction committed
            /// </summary>
            TransactionCommitted,

            /// <summary>
            /// Transaction rolled back
            /// </summary>
            TransactionRolledBack,

            /// <summary>
            /// Transaction failed
            /// </summary>
            TransactionFailed,

            /// <summary>
            /// Atomicity violation detected
            /// </summary>
            AtomicityViolation,

            /// <summary>
            /// Consistency violation detected
            /// </summary>
            ConsistencyViolation,

            /// <summary>
            /// Isolation violation detected
            /// </summary>
            IsolationViolation,

            /// <summary>
            /// Durability violation detected
            /// </summary>
            DurabilityViolation,

            /// <summary>
            /// Checkpoint completed
            /// </summary>
            CheckpointCompleted,

            /// <summary>
            /// Recovery completed
            /// </summary>
            RecoveryCompleted
        }

        /// <summary>
        /// ACID event information
        /// </summary>
        public sealed class ACIDEvent
        {
            public ACIDEventType EventType { get; }
            public long TransactionId { get; }
            public DateTime Timestamp { get; }
            public string Description { get; }
            public Dictionary<string, object> Metadata { get; }

            public ACIDEvent(ACIDEventType eventType, long transactionId, string description, Dictionary<string, object>? metadata = null)
            {
                EventType = eventType;
                TransactionId = transactionId;
                Timestamp = DateTime.UtcNow;
                Description = description ?? string.Empty;
                Metadata = metadata ?? new Dictionary<string, object>();
            }

            public override string ToString()
            {
                return $"[{Timestamp:HH:mm:ss.fff}] {EventType}: Txn {TransactionId} - {Description}";
            }
        }

        /// <summary>
        /// ACID validation result
        /// </summary>
        public sealed class ACIDValidationResult
        {
            public bool IsValid { get; }
            public List<string> Violations { get; }
            public Dictionary<string, object> Metrics { get; }
            public TimeSpan ValidationTime { get; }

            public ACIDValidationResult(bool isValid, List<string> violations, Dictionary<string, object> metrics, TimeSpan validationTime)
            {
                IsValid = isValid;
                Violations = violations ?? new List<string>();
                Metrics = metrics ?? new Dictionary<string, object>();
                ValidationTime = validationTime;
            }

            public static ACIDValidationResult Valid(Dictionary<string, object> metrics, TimeSpan validationTime)
            {
                return new ACIDValidationResult(true, new List<string>(), metrics, validationTime);
            }

            public static ACIDValidationResult Invalid(List<string> violations, Dictionary<string, object> metrics, TimeSpan validationTime)
            {
                return new ACIDValidationResult(false, violations, metrics, validationTime);
            }

            public override string ToString()
            {
                return IsValid ? $"ACID Valid ({ValidationTime.TotalMilliseconds:F1}ms)" :
                               $"ACID Invalid: {Violations.Count} violations ({ValidationTime.TotalMilliseconds:F1}ms)";
            }
        }

        /// <summary>
        /// Initializes ACID compliance for a transaction
        /// </summary>
        /// <param name="databaseFilename">The database filename</param>
        /// <param name="pager">The pager instance</param>
        /// <param name="transaction">The transaction instance</param>
        public ACIDCompliance(string databaseFilename, PagerNs.PagerNs.Pager pager, Transaction transaction)
        {
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));

            _acidLock = new ReaderWriterLockSlim();
            _acidEvents = new ConcurrentQueue<ACIDEvent>();
            _acidMetrics = new Dictionary<string, object>();

            _atomicityManager = new AtomicityManager(pager, transaction);
            _consistencyManager = new ConsistencyManager(pager, transaction);
            _isolationManager = new IsolationManager(pager, transaction);
            _durabilityManager = new DurabilityManager(pager, transaction, databaseFilename);

            _totalTransactions = 0;
            _committedTransactions = 0;
            _rolledBackTransactions = 0;
            _failedTransactions = 0;

            // Initialize metrics
            _acidMetrics["atomicity_violations"] = 0L;
            _acidMetrics["consistency_violations"] = 0L;
            _acidMetrics["isolation_violations"] = 0L;
            _acidMetrics["durability_violations"] = 0L;
            _acidMetrics["total_checkpoints"] = 0L;
            _acidMetrics["total_recoveries"] = 0L;
        }

        /// <summary>
        /// Begins ACID monitoring for a transaction
        /// </summary>
        /// <returns>True if monitoring started successfully</returns>
        public async Task<bool> BeginMonitoringAsync()
        {
            ThrowIfDisposed();

            _acidLock.EnterWriteLock();
            try
            {
                Interlocked.Increment(ref _totalTransactions);

                // Record transaction start
                RecordACIDEvent(ACIDEventType.TransactionStarted, _transaction.TransactionId, "Transaction monitoring started");

                // Initialize all ACID managers
                var atomicityTask = _atomicityManager.BeginTransactionAsync();
                var consistencyTask = _consistencyManager.BeginTransactionAsync();
                var isolationTask = _isolationManager.BeginTransactionAsync();
                var durabilityTask = _durabilityManager.BeginTransactionAsync();

                await Task.WhenAll(atomicityTask, consistencyTask, isolationTask, durabilityTask);

                return atomicityTask.Result && consistencyTask.Result && isolationTask.Result && durabilityTask.Result;
            }
            catch (Exception ex)
            {
                RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"Failed to begin ACID monitoring: {ex.Message}");
                Interlocked.Increment(ref _failedTransactions);
                return false;
            }
            finally
            {
                _acidLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Validates ACID compliance before commit
        /// </summary>
        /// <returns>ACID validation result</returns>
        public async Task<ACIDValidationResult> ValidateBeforeCommitAsync()
        {
            ThrowIfDisposed();

            var startTime = DateTime.UtcNow;
            var violations = new List<string>();
            var metrics = new Dictionary<string, object>();

            _acidLock.EnterReadLock();
            try
            {
                // Validate atomicity
                var atomicityResult = await _atomicityManager.ValidateAsync();
                if (!atomicityResult.IsValid)
                {
                    violations.AddRange(atomicityResult.Violations);
                    IncrementMetric("atomicity_violations");
                    RecordACIDEvent(ACIDEventType.AtomicityViolation, _transaction.TransactionId,
                                  $"Atomicity violations: {string.Join(", ", atomicityResult.Violations)}");
                }
                metrics["atomicity_checks"] = atomicityResult.ChecksPerformed;

                // Validate consistency
                var consistencyResult = await _consistencyManager.ValidateAsync();
                if (!consistencyResult.IsValid)
                {
                    violations.AddRange(consistencyResult.Violations);
                    IncrementMetric("consistency_violations");
                    RecordACIDEvent(ACIDEventType.ConsistencyViolation, _transaction.TransactionId,
                                  $"Consistency violations: {string.Join(", ", consistencyResult.Violations)}");
                }
                metrics["consistency_checks"] = consistencyResult.ChecksPerformed;

                // Validate isolation
                var isolationResult = await _isolationManager.ValidateAsync();
                if (!isolationResult.IsValid)
                {
                    violations.AddRange(isolationResult.Violations);
                    IncrementMetric("isolation_violations");
                    RecordACIDEvent(ACIDEventType.IsolationViolation, _transaction.TransactionId,
                                  $"Isolation violations: {string.Join(", ", isolationResult.Violations)}");
                }
                metrics["isolation_checks"] = isolationResult.ChecksPerformed;

                // Validate durability
                var durabilityResult = await _durabilityManager.ValidateAsync();
                if (!durabilityResult.IsValid)
                {
                    violations.AddRange(durabilityResult.Violations);
                    IncrementMetric("durability_violations");
                    RecordACIDEvent(ACIDEventType.DurabilityViolation, _transaction.TransactionId,
                                  $"Durability violations: {string.Join(", ", durabilityResult.Violations)}");
                }
                metrics["durability_checks"] = durabilityResult.ChecksPerformed;

                var validationTime = DateTime.UtcNow - startTime;
                metrics["validation_time_ms"] = validationTime.TotalMilliseconds;

                return violations.Count == 0 ?
                    ACIDValidationResult.Valid(metrics, validationTime) :
                    ACIDValidationResult.Invalid(violations, metrics, validationTime);
            }
            finally
            {
                _acidLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Commits the transaction with ACID guarantees
        /// </summary>
        /// <returns>True if committed successfully</returns>
        public async Task<bool> CommitAsync()
        {
            ThrowIfDisposed();

            _acidLock.EnterWriteLock();
            try
            {
                // Validate ACID compliance before commit
                var validationResult = await ValidateBeforeCommitAsync();
                if (!validationResult.IsValid)
                {
                    RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId,
                                  $"Commit blocked due to ACID violations: {string.Join(", ", validationResult.Violations)}");
                    Interlocked.Increment(ref _failedTransactions);
                    return false;
                }

                // Perform atomic commit
                var atomicityTask = _atomicityManager.CommitAsync();
                var consistencyTask = _consistencyManager.CommitAsync();
                var isolationTask = _isolationManager.CommitAsync();
                var durabilityTask = _durabilityManager.CommitAsync();

                var results = await Task.WhenAll(atomicityTask, consistencyTask, isolationTask, durabilityTask);

                var success = results.All(r => r);
                if (success)
                {
                    Interlocked.Increment(ref _committedTransactions);
                    RecordACIDEvent(ACIDEventType.TransactionCommitted, _transaction.TransactionId, "Transaction committed with ACID guarantees");
                }
                else
                {
                    Interlocked.Increment(ref _failedTransactions);
                    RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, "ACID commit failed");
                }

                return success;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedTransactions);
                RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"ACID commit exception: {ex.Message}");
                return false;
            }
            finally
            {
                _acidLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back the transaction with ACID guarantees
        /// </summary>
        /// <param name="reason">Reason for rollback</param>
        /// <returns>True if rolled back successfully</returns>
        public async Task<bool> RollbackAsync(string reason)
        {
            ThrowIfDisposed();

            _acidLock.EnterWriteLock();
            try
            {
                // Perform atomic rollback
                var atomicityTask = _atomicityManager.RollbackAsync(reason);
                var consistencyTask = _consistencyManager.RollbackAsync(reason);
                var isolationTask = _isolationManager.RollbackAsync(reason);
                var durabilityTask = _durabilityManager.RollbackAsync(reason);

                var results = await Task.WhenAll(atomicityTask, consistencyTask, isolationTask, durabilityTask);

                var success = results.All(r => r);
                if (success)
                {
                    Interlocked.Increment(ref _rolledBackTransactions);
                    RecordACIDEvent(ACIDEventType.TransactionRolledBack, _transaction.TransactionId, $"Transaction rolled back: {reason}");
                }
                else
                {
                    Interlocked.Increment(ref _failedTransactions);
                    RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"ACID rollback failed: {reason}");
                }

                return success;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedTransactions);
                RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"ACID rollback exception: {ex.Message}");
                return false;
            }
            finally
            {
                _acidLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Performs recovery from a crash or failure
        /// </summary>
        /// <returns>True if recovery was successful</returns>
        public async Task<bool> RecoverAsync()
        {
            ThrowIfDisposed();

            var startTime = DateTime.UtcNow;
            _acidLock.EnterWriteLock();
            try
            {
                RecordACIDEvent(ACIDEventType.RecoveryCompleted, _transaction.TransactionId, "Starting ACID recovery");

                // Perform recovery through all ACID managers
                var atomicityTask = _atomicityManager.RecoverAsync();
                var consistencyTask = _consistencyManager.RecoverAsync();
                var isolationTask = _isolationManager.RecoverAsync();
                var durabilityTask = _durabilityManager.RecoverAsync();

                var results = await Task.WhenAll(atomicityTask, consistencyTask, isolationTask, durabilityTask);

                var success = results.All(r => r);
                var recoveryTime = DateTime.UtcNow - startTime;

                if (success)
                {
                    IncrementMetric("total_recoveries");
                    RecordACIDEvent(ACIDEventType.RecoveryCompleted, _transaction.TransactionId,
                                  $"ACID recovery completed in {recoveryTime.TotalMilliseconds:F1}ms");
                }
                else
                {
                    RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId,
                                  $"ACID recovery failed after {recoveryTime.TotalMilliseconds:F1}ms");
                }

                return success;
            }
            catch (Exception ex)
            {
                RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"ACID recovery exception: {ex.Message}");
                return false;
            }
            finally
            {
                _acidLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Performs checkpointing for durability
        /// </summary>
        /// <returns>True if checkpoint was successful</returns>
        public async Task<bool> CheckpointAsync()
        {
            ThrowIfDisposed();

            _acidLock.EnterWriteLock();
            try
            {
                var startTime = DateTime.UtcNow;

                // Perform checkpoint through durability manager
                var success = await _durabilityManager.CheckpointAsync();

                if (success)
                {
                    IncrementMetric("total_checkpoints");
                    var checkpointTime = DateTime.UtcNow - startTime;
                    RecordACIDEvent(ACIDEventType.CheckpointCompleted, _transaction.TransactionId,
                                  $"Checkpoint completed in {checkpointTime.TotalMilliseconds:F1}ms");
                }

                return success;
            }
            catch (Exception ex)
            {
                RecordACIDEvent(ACIDEventType.TransactionFailed, _transaction.TransactionId, $"Checkpoint exception: {ex.Message}");
                return false;
            }
            finally
            {
                _acidLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets ACID statistics and metrics
        /// </summary>
        /// <returns>ACID statistics</returns>
        public Dictionary<string, object> GetStatistics()
        {
            ThrowIfDisposed();

            _acidLock.EnterReadLock();
            try
            {
                var stats = new Dictionary<string, object>(_acidMetrics)
                {
                    ["total_transactions"] = _totalTransactions,
                    ["committed_transactions"] = _committedTransactions,
                    ["rolled_back_transactions"] = _rolledBackTransactions,
                    ["failed_transactions"] = _failedTransactions,
                    ["success_rate"] = SuccessRate,
                    ["acid_events_count"] = _acidEvents.Count
                };

                // Add manager-specific statistics
                stats["atomicity_stats"] = _atomicityManager.GetStatistics();
                stats["consistency_stats"] = _consistencyManager.GetStatistics();
                stats["isolation_stats"] = _isolationManager.GetStatistics();
                stats["durability_stats"] = _durabilityManager.GetStatistics();

                return stats;
            }
            finally
            {
                _acidLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets recent ACID events
        /// </summary>
        /// <param name="maxCount">Maximum number of events to return</param>
        /// <returns>List of ACID events</returns>
        public List<ACIDEvent> GetRecentEvents(int maxCount = 100)
        {
            ThrowIfDisposed();

            var events = new List<ACIDEvent>();
            var tempQueue = new Queue<ACIDEvent>();

            // Extract events from concurrent queue
            while (_acidEvents.TryDequeue(out var evt))
            {
                tempQueue.Enqueue(evt);
                events.Add(evt);
            }

            // Put events back and keep only the most recent
            var startIndex = Math.Max(0, events.Count - maxCount);
            for (int i = startIndex; i < events.Count; i++)
            {
                _acidEvents.Enqueue(events[i]);
            }

            return events.Skip(startIndex).ToList();
        }

        /// <summary>
        /// Records an ACID event
        /// </summary>
        private void RecordACIDEvent(ACIDEventType eventType, long transactionId, string description, Dictionary<string, object>? metadata = null)
        {
            var evt = new ACIDEvent(eventType, transactionId, description, metadata);
            _acidEvents.Enqueue(evt);

            // Keep event queue from growing too large
            while (_acidEvents.Count > 1000)
            {
                _acidEvents.TryDequeue(out _);
            }
        }

        /// <summary>
        /// Increments a metric counter
        /// </summary>
        private void IncrementMetric(string key)
        {
            lock (_acidMetrics)
            {
                if (_acidMetrics.ContainsKey(key))
                {
                    _acidMetrics[key] = (long)_acidMetrics[key] + 1;
                }
                else
                {
                    _acidMetrics[key] = 1L;
                }
            }
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ACIDCompliance));
        }

        /// <summary>
        /// Disposes the ACID compliance manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _atomicityManager?.Dispose();
            _consistencyManager?.Dispose();
            _isolationManager?.Dispose();
            _durabilityManager?.Dispose();

            _acidLock?.Dispose();
            _acidEvents.Clear();
            _acidMetrics.Clear();

            _disposed = true;
        }
    }
}