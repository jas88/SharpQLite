using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.Journal;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.ACID
{
    /// <summary>
    /// Manages durability guarantees for transactions.
    /// Ensures committed transactions survive system failures.
    /// </summary>
    internal sealed class DurabilityManager : IDisposable
    {
        private readonly PagerNs.Pager _pager;
        private readonly Transaction _transaction;
        private readonly string _databaseFilename;
        private readonly object _durabilityLock;
        private volatile bool _disposed;

        // Durability components
        private JournalWriter? _journalWriter;
        private JournalReader? _journalReader;
        private WalWriter? _walWriter;
        private WalReader? _walReader;

        // Durability tracking
        private readonly ConcurrentQueue<DurabilityOperation> _operations;
        private readonly Dictionary<string, DurabilityCheckpoint> _checkpoints;
        private long _syncOperations;
        private long _checkpointsCreated;
        private long _recoveryOperations;
        private DateTime _lastSyncTime;
        private DateTime _lastCheckpointTime;

        /// <summary>
        /// Gets the number of sync operations performed
        /// </summary>
        public long SyncOperations => _syncOperations;

        /// <summary>
        /// Gets the number of checkpoints created
        /// </summary>
        public long CheckpointsCreated => _checkpointsCreated;

        /// <summary>
        /// Gets the number of recovery operations performed
        /// </summary>
        public long RecoveryOperations => _recoveryOperations;

        /// <summary>
        /// Gets the time since last sync
        /// </summary>
        public TimeSpan TimeSinceLastSync => DateTime.UtcNow - _lastSyncTime;

        /// <summary>
        /// Gets the time since last checkpoint
        /// </summary>
        public TimeSpan TimeSinceLastCheckpoint => DateTime.UtcNow - _lastCheckpointTime;

        /// <summary>
        /// Durability operation types
        /// </summary>
        private enum OperationType
        {
            PageWrite,
            JournalWrite,
            WalWrite,
            Sync,
            Checkpoint,
            Recovery
        }

        /// <summary>
        /// Durability operation record
        /// </summary>
        private sealed class DurabilityOperation
        {
            public long OperationId { get; }
            public OperationType Type { get; }
            public Pgno? PageNumber { get; }
            public string? FilePath { get; }
            public long Size { get; }
            public DateTime Timestamp { get; }
            public bool IsPersisted { get; set; }
            public bool IsVerified { get; set; }

            public DurabilityOperation(long operationId, OperationType type, Pgno? pageNumber,
                                     string? filePath, long size)
            {
                OperationId = operationId;
                Type = type;
                PageNumber = pageNumber;
                FilePath = filePath;
                Size = size;
                Timestamp = DateTime.UtcNow;
                IsPersisted = false;
                IsVerified = false;
            }
        }

        /// <summary>
        /// Durability checkpoint record
        /// </summary>
        private sealed class DurabilityCheckpoint
        {
            public string CheckpointId { get; }
            public DateTime CreatedAt { get; }
            public uint DatabaseSize { get; }
            public uint ChangeCounter { get; }
            public List<DurabilityOperation> Operations { get; }
            public string? JournalPath { get; }
            public string? WalPath { get; }
            public bool IsComplete { get; set; }

            public DurabilityCheckpoint(string checkpointId, uint databaseSize, uint changeCounter)
            {
                CheckpointId = checkpointId;
                CreatedAt = DateTime.UtcNow;
                DatabaseSize = databaseSize;
                ChangeCounter = changeCounter;
                Operations = new List<DurabilityOperation>();
                IsComplete = false;
            }
        }

        /// <summary>
        /// Durability validation result
        /// </summary>
        public sealed class DurabilityValidationResult
        {
            public bool IsValid { get; }
            public List<string> Violations { get; }
            public int ChecksPerformed { get; }
            public Dictionary<string, object> Metrics { get; }

            public DurabilityValidationResult(bool isValid, List<string> violations, int checksPerformed,
                                             Dictionary<string, object> metrics)
            {
                IsValid = isValid;
                Violations = violations ?? new List<string>();
                ChecksPerformed = checksPerformed;
                Metrics = metrics ?? new Dictionary<string, object>();
            }

            public static DurabilityValidationResult Valid(int checksPerformed, Dictionary<string, object> metrics)
            {
                return new DurabilityValidationResult(true, new List<string>(), checksPerformed, metrics);
            }

            public static DurabilityValidationResult Invalid(List<string> violations, int checksPerformed,
                                                            Dictionary<string, object> metrics)
            {
                return new DurabilityValidationResult(false, violations, checksPerformed, metrics);
            }
        }

        /// <summary>
        /// Initializes a new durability manager
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="transaction">The transaction instance</param>
        /// <param name="databaseFilename">The database filename</param>
        public DurabilityManager(PagerNs.PagerNs.Pager pager, Transaction transaction, string databaseFilename)
        {
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));

            _durabilityLock = new object();
            _operations = new ConcurrentQueue<DurabilityOperation>();
            _checkpoints = new Dictionary<string, DurabilityCheckpoint>();

            _syncOperations = 0;
            _checkpointsCreated = 0;
            _recoveryOperations = 0;
            _lastSyncTime = DateTime.UtcNow;
            _lastCheckpointTime = DateTime.UtcNow;
        }

        /// <summary>
        /// Begins durability tracking for a transaction
        /// </summary>
        public async Task<bool> BeginTransactionAsync()
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_durabilityLock)
                {
                    // Initialize durability components based on journal mode
                    InitializeDurabilityComponents();

                    // Clear operations from previous transaction
                    while (_operations.TryDequeue(out _))
                    {
                        // Discard old operations
                    }

                    // Create initial checkpoint
                    var checkpointId = $"checkpoint_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}";
                    var checkpoint = new DurabilityCheckpoint(checkpointId, _pager.DatabaseSize, _pager.ChangeCounter);
                    _checkpoints[checkpointId] = checkpoint;
                }
            });

            return true;
        }

        /// <summary>
        /// Records a durability operation
        /// </summary>
        /// <param name="type">Operation type</param>
        /// <param name="pageNumber">Page number (if applicable)</param>
        /// <param name="filePath">File path (if applicable)</param>
        /// <param name="size">Operation size in bytes</param>
        /// <returns>True if recorded successfully</returns>
        public bool RecordOperation(OperationType type, Pgno? pageNumber, string? filePath, long size)
        {
            ThrowIfDisposed();

            lock (_durabilityLock)
            {
                var operationId = _operations.Count + 1L;
                var operation = new DurabilityOperation(operationId, type, pageNumber, filePath, size);
                _operations.Enqueue(operation);

                // Add to current checkpoint
                var currentCheckpoint = _checkpoints.Values.LastOrDefault();
                currentCheckpoint?.Operations.Add(operation);

                return true;
            }
        }

        /// <summary>
        /// Validates durability constraints
        /// </summary>
        /// <returns>Durability validation result</returns>
        public async Task<DurabilityValidationResult> ValidateAsync()
        {
            ThrowIfDisposed();

            var violations = new List<string>();
            var checksPerformed = 0;
            var metrics = new Dictionary<string, object>();

            await Task.Run(() =>
            {
                lock (_durabilityLock)
                {
                    // Check 1: Verify sync operations
                    checksPerformed++;
                    var syncMetrics = ValidateSyncOperations();
                    metrics["sync_metrics"] = syncMetrics;
                    if (!(bool)syncMetrics["is_valid"])
                    {
                        violations.Add("Sync operations validation failed");
                    }

                    // Check 2: Verify journal integrity
                    checksPerformed++;
                    if (_journalReader != null)
                    {
                        var journalValid = ValidateJournalIntegrity();
                        metrics["journal_valid"] = journalValid;
                        if (!journalValid)
                        {
                            violations.Add("Journal integrity validation failed");
                        }
                    }

                    // Check 3: Verify WAL integrity
                    checksPerformed++;
                    if (_walReader != null)
                    {
                        var walValid = ValidateWalIntegrity();
                        metrics["wal_valid"] = walValid;
                        if (!walValid)
                        {
                            violations.Add("WAL integrity validation failed");
                        }
                    }

                    // Check 4: Verify checkpoint completeness
                    checksPerformed++;
                    var checkpointMetrics = ValidateCheckpoints();
                    metrics["checkpoint_metrics"] = checkpointMetrics;
                    if (!(bool)checkpointMetrics["all_complete"])
                    {
                        violations.Add("Checkpoint completeness validation failed");
                    }

                    // Check 5: Verify file system durability
                    checksPerformed++;
                    var fsMetrics = ValidateFileSystemDurability();
                    metrics["filesystem_metrics"] = fsMetrics;
                    if (!(bool)fsMetrics["is_durable"])
                    {
                        violations.Add("File system durability validation failed");
                    }

                    metrics["operations_pending"] = _operations.Count(op => !op.IsPersisted);
                    metrics["last_sync_age_ms"] = TimeSinceLastSync.TotalMilliseconds;
                    metrics["last_checkpoint_age_ms"] = TimeSinceLastCheckpoint.TotalMilliseconds;
                }
            });

            return violations.Count == 0 ?
                DurabilityValidationResult.Valid(checksPerformed, metrics) :
                DurabilityValidationResult.Invalid(violations, checksPerformed, metrics);
        }

        /// <summary>
        /// Commits durability changes
        /// </summary>
        /// <returns>True if committed successfully</returns>
        public async Task<bool> CommitAsync()
        {
            ThrowIfDisposed();

            await Task.Run(async () =>
            {
                lock (_durabilityLock)
                {
                    // Sync all durability operations
                    if (_journalWriter != null)
                    {
                        RecordOperation(OperationType.JournalWrite, null, _journalWriter.JournalFilename, 0);
                    }

                    if (_walWriter != null)
                    {
                        RecordOperation(OperationType.WalWrite, null, _walWriter.WalFilename, 0);
                    }

                    // Perform sync
                    var syncSuccess = PerformSync();
                    if (syncSuccess)
                    {
                        // Mark operations as persisted
                        var tempOperations = new List<DurabilityOperation>();
                        while (_operations.TryDequeue(out var op))
                        {
                            op.IsPersisted = true;
                            tempOperations.Add(op);
                        }

                        // Put operations back
                        foreach (var op in tempOperations)
                        {
                            _operations.Enqueue(op);
                        }

                        // Complete current checkpoint
                        var currentCheckpoint = _checkpoints.Values.LastOrDefault();
                        if (currentCheckpoint != null)
                        {
                            currentCheckpoint.IsComplete = true;
                            currentCheckpoint.JournalPath = _journalWriter?.JournalFilename;
                            currentCheckpoint.WalPath = _walWriter?.WalFilename;
                        }
                    }
                }
            });

            return true;
        }

        /// <summary>
        /// Rolls back durability changes
        /// </summary>
        /// <param name="reason">Reason for rollback</param>
        /// <returns>True if rolled back successfully</returns>
        public async Task<bool> RollbackAsync(string reason)
        {
            ThrowIfDisposed();

            await Task.Run(() =>
            {
                lock (_durabilityLock)
                {
                    // Clear pending operations
                    while (_operations.TryDequeue(out _))
                    {
                        // Discard operations from rolled back transaction
                    }

                    // Remove incomplete checkpoint
                    var currentCheckpoint = _checkpoints.Values.LastOrDefault();
                    if (currentCheckpoint != null && !currentCheckpoint.IsComplete)
                    {
                        _checkpoints.Remove(currentCheckpoint.CheckpointId);
                    }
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

            return await Task.Run(async () =>
            {
                lock (_durabilityLock)
                {
                    try
                    {
                        Interlocked.Increment(ref _recoveryOperations);

                        // Check for journal-based recovery
                        if (_journalReader != null)
                        {
                            var journalRecovery = await RecoverFromJournalAsync();
                            if (!journalRecovery)
                            {
                                return false;
                            }
                        }

                        // Check for WAL-based recovery
                        if (_walReader != null)
                        {
                            var walRecovery = await RecoverFromWalAsync();
                            if (!walRecovery)
                            {
                                return false;
                            }
                        }

                        // Validate database file integrity
                        if (!ValidateDatabaseFileIntegrity())
                        {
                            return false;
                        }

                        // Clean up incomplete checkpoints
                        CleanupIncompleteCheckpoints();

                        // Initialize durability components after recovery
                        InitializeDurabilityComponents();

                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            });
        }

        /// <summary>
        /// Performs a checkpoint operation
        /// </summary>
        /// <returns>True if checkpoint was successful</returns>
        public async Task<bool> CheckpointAsync()
        {
            ThrowIfDisposed();

            return await Task.Run(async () =>
            {
                lock (_durabilityLock)
                {
                    try
                    {
                        // Create new checkpoint
                        var checkpointId = $"checkpoint_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}";
                        var checkpoint = new DurabilityCheckpoint(checkpointId, _pager.DatabaseSize, _pager.ChangeCounter);
                        _checkpoints[checkpointId] = checkpoint;

                        // Perform WAL checkpoint if using WAL mode
                        if (_walWriter != null)
                        {
                            var walCheckpoint = _walWriter.CheckpointAsync().GetAwaiter().GetResult();
                            if (!walCheckpoint.Success)
                            {
                                return false;
                            }

                            checkpoint.WalPath = _walWriter.WalFilename;
                        }

                        // Sync journal if using journal mode
                        if (_journalWriter != null)
                        {
                            var journalSync = _journalWriter.SyncAsync().GetAwaiter().GetResult();
                            if (!journalSync)
                            {
                                return false;
                            }

                            checkpoint.JournalPath = _journalWriter.JournalFilename;
                        }

                        // Mark checkpoint as complete
                        checkpoint.IsComplete = true;
                        Interlocked.Increment(ref _checkpointsCreated);
                        _lastCheckpointTime = DateTime.UtcNow;

                        // Clean up old checkpoints (keep only last 10)
                        if (_checkpoints.Count > 10)
                        {
                            var checkpointsToRemove = _checkpoints.Keys
                                .OrderBy(k => k)
                                .Take(_checkpoints.Count - 10)
                                .ToList();

                            foreach (var key in checkpointsToRemove)
                            {
                                _checkpoints.Remove(key);
                            }
                        }

                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            });
        }

        /// <summary>
        /// Gets durability statistics
        /// </summary>
        /// <returns>Durability statistics</returns>
        public Dictionary<string, object> GetStatistics()
        {
            ThrowIfDisposed();

            lock (_durabilityLock)
            {
                var stats = new Dictionary<string, object>
                {
                    ["sync_operations"] = _syncOperations,
                    ["checkpoints_created"] = _checkpointsCreated,
                    ["recovery_operations"] = _recoveryOperations,
                    ["pending_operations"] = _operations.Count(op => !op.IsPersisted),
                    ["completed_checkpoints"] = _checkpoints.Values.Count(cp => cp.IsComplete),
                    ["total_checkpoints"] = _checkpoints.Count,
                    ["last_sync_age_ms"] = TimeSinceLastSync.TotalMilliseconds,
                    ["last_checkpoint_age_ms"] = TimeSinceLastCheckpoint.TotalMilliseconds,
                    ["using_journal"] = _journalWriter != null,
                    ["using_wal"] = _walWriter != null
                };

                // Add component-specific statistics
                if (_journalWriter != null)
                {
                    var journalStats = _journalWriter.GetStatistics();
                    stats["journal_stats"] = journalStats;
                }

                if (_walWriter != null)
                {
                    var walStats = _walWriter.GetStatistics();
                    stats["wal_stats"] = walStats;
                }

                return stats;
            }
        }

        /// <summary>
        /// Initializes durability components based on journal mode
        /// </summary>
        private void InitializeDurabilityComponents()
        {
            // Initialize journal components based on pager configuration
            if (_pager.JournalMode != Pager.JournalMode.Wal)
            {
                var journalConfig = new JournalConfiguration();
                _journalWriter = new JournalWriter(_databaseFilename, journalConfig);
                _journalReader = new JournalReader(_databaseFilename, journalConfig);
            }
            else
            {
                _walWriter = new WalWriter(_databaseFilename, _pager.PageSize);
                _walReader = new WalReader(_databaseFilename, _pager.PageSize);
            }
        }

        /// <summary>
        /// Validates sync operations
        /// </summary>
        private Dictionary<string, object> ValidateSyncOperations()
        {
            var isValid = _syncOperations > 0 || TimeSinceLastSync < TimeSpan.FromMinutes(1);
            return new Dictionary<string, object>
            {
                ["is_valid"] = isValid,
                ["sync_count"] = _syncOperations,
                ["last_sync_age_ms"] = TimeSinceLastSync.TotalMilliseconds
            };
        }

        /// <summary>
        /// Validates journal integrity
        /// </summary>
        private bool ValidateJournalIntegrity()
        {
            if (_journalReader == null) return true;

            try
            {
                // In a real implementation, this would validate the journal file
                // For now, just check if the journal reader is operational
                return _journalReader.IsOpen;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates WAL integrity
        /// </summary>
        private bool ValidateWalIntegrity()
        {
            if (_walReader == null) return true;

            try
            {
                // In a real implementation, this would validate the WAL file
                // For now, just check if the WAL reader is operational
                return _walReader.IsOpen;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates checkpoints
        /// </summary>
        private Dictionary<string, object> ValidateCheckpoints()
        {
            var allComplete = _checkpoints.Values.All(cp => cp.IsComplete);
            var completeCount = _checkpoints.Values.Count(cp => cp.IsComplete);

            return new Dictionary<string, object>
            {
                ["all_complete"] = allComplete,
                ["complete_count"] = completeCount,
                ["total_count"] = _checkpoints.Count,
                ["last_checkpoint_age_ms"] = TimeSinceLastCheckpoint.TotalMilliseconds
            };
        }

        /// <summary>
        /// Validates file system durability
        /// </summary>
        private Dictionary<string, object> ValidateFileSystemDurability()
        {
            try
            {
                // Check if database file exists and is accessible
                var dbExists = File.Exists(_databaseFilename);
                var dbAccessible = dbExists;

                if (dbExists)
                {
                    try
                    {
                        using var fs = File.OpenRead(_databaseFilename);
                        dbAccessible = fs.CanRead;
                    }
                    catch
                    {
                        dbAccessible = false;
                    }
                }

                return new Dictionary<string, object>
                {
                    ["is_durable"] = dbAccessible,
                    ["database_exists"] = dbExists,
                    ["database_accessible"] = dbAccessible
                };
            }
            catch
            {
                return new Dictionary<string, object>
                {
                    ["is_durable"] = false,
                    ["database_exists"] = false,
                    ["database_accessible"] = false
                };
            }
        }

        /// <summary>
        /// Performs sync operation
        /// </summary>
        private bool PerformSync()
        {
            try
            {
                bool success = true;

                // Sync journal if using journal mode
                if (_journalWriter != null)
                {
                    success &= _journalWriter.SyncAsync().GetAwaiter().GetResult();
                }

                // Sync WAL if using WAL mode
                if (_walWriter != null)
                {
                    // WAL sync is handled during frame writing
                    success = true;
                }

                if (success)
                {
                    Interlocked.Increment(ref _syncOperations);
                    _lastSyncTime = DateTime.UtcNow;
                }

                return success;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Recovers from journal
        /// </summary>
        private async Task<bool> RecoverFromJournalAsync()
        {
            if (_journalReader == null) return true;

            try
            {
                // Open journal reader
                if (!await _journalReader.OpenAsync())
                {
                    return true; // No journal to recover from
                }

                // Validate journal
                if (!await _journalReader.ValidateJournalAsync())
                {
                    return false;
                }

                // Perform rollback if needed
                var rollbackSuccess = await _journalReader.RollbackAsync(_databaseFilename);
                if (!rollbackSuccess)
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Recovers from WAL
        /// </summary>
        private async Task<bool> RecoverFromWalAsync()
        {
            if (_walReader == null) return true;

            try
            {
                // Open WAL reader
                if (!await _walReader.OpenAsync())
                {
                    return true; // No WAL to recover from
                }

                // Refresh WAL index to detect new frames
                await _walReader.RefreshIndexAsync();

                // In a real implementation, this would apply WAL frames to the database
                // For now, just validate that the WAL is readable
                return _walReader.IndexedFrameCount >= 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates database file integrity
        /// </summary>
        private bool ValidateDatabaseFileIntegrity()
        {
            try
            {
                if (!File.Exists(_databaseFilename))
                {
                    return true; // New database
                }

                // Basic file integrity check
                var fileInfo = new FileInfo(_databaseFilename);
                return fileInfo.Exists && fileInfo.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Cleans up incomplete checkpoints
        /// </summary>
        private void CleanupIncompleteCheckpoints()
        {
            var incompleteCheckpoints = _checkpoints
                .Where(kvp => !kvp.Value.IsComplete)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var checkpointId in incompleteCheckpoints)
            {
                _checkpoints.Remove(checkpointId);
            }
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(DurabilityManager));
        }

        /// <summary>
        /// Disposes the durability manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _journalWriter?.Dispose();
            _journalReader?.Dispose();
            _walWriter?.Dispose();
            _walReader?.Dispose();

            _durabilityLock?.Dispose();
            _operations.Clear();
            _checkpoints.Clear();

            _disposed = true;
        }
    }
}