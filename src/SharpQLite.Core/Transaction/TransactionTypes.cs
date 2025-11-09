using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Transaction
{
    /// <summary>
    /// Transaction system type definitions and constants.
    /// Provides the foundation for ACID-compliant transaction management.
    /// </summary>

    /// <summary>
    /// Transaction isolation levels
    /// </summary>
    public enum IsolationLevel
    {
        /// <summary>
        /// Read Uncommitted - lowest isolation, dirty reads possible
        /// </summary>
        ReadUncommitted = 0,

        /// <summary>
        /// Read Committed - avoids dirty reads
        /// </summary>
        ReadCommitted = 1,

        /// <summary>
        /// Repeatable Read - avoids non-repeatable reads
        /// </summary>
        RepeatableRead = 2,

        /// <summary>
        /// Serializable - highest isolation, avoids phantom reads
        /// </summary>
        Serializable = 3
    }

    /// <summary>
    /// Transaction states
    /// </summary>
    public enum TransactionState
    {
        /// <summary>
        /// Transaction has not been started
        /// </summary>
        Inactive = 0,

        /// <summary>
        /// Transaction is active and can execute commands
        /// </summary>
        Active = 1,

        /// <summary>
        /// Transaction is in the process of committing
        /// </summary>
        Committing = 2,

        /// <summary>
        /// Transaction has been committed
        /// </summary>
        Committed = 3,

        /// <summary>
        /// Transaction is in the process of rolling back
        /// </summary>
        RollingBack = 4,

        /// <summary>
        /// Transaction has been rolled back
        /// </summary>
        RolledBack = 5,

        /// <summary>
        /// Transaction has failed
        /// </summary>
        Failed = 6
    }

    /// <summary>
    /// Transaction access modes
    /// </summary>
    public enum TransactionAccessMode
    {
        /// <summary>
        /// Read-only access
        /// </summary>
        ReadOnly = 0,

        /// <summary>
        /// Read-write access (default)
        /// </summary>
        ReadWrite = 1
    }

    /// <summary>
    /// Transaction deferred/deferred/IMMEDIATE/EXCLUSIVE modes
    /// </summary>
    public enum TransactionBeginMode
    {
        /// <summary>
        /// Deferred - no locks acquired until first read/write
        /// </summary>
        Deferred = 0,

        /// <summary>
        /// Immediate - reserved write lock acquired immediately
        /// </summary>
        Immediate = 1,

        /// <summary>
        /// Exclusive - exclusive lock acquired immediately
        /// </summary>
        Exclusive = 2
    }

    /// <summary>
    /// Transaction conflict resolution strategies
    /// </summary>
    public enum ConflictResolution
    {
        /// <summary>
        /// Default conflict resolution (ROLLBACK for foreign keys, ABORT for others)
        /// </summary>
        Default = 0,

        /// <summary>
        /// Rollback the entire transaction
        /// </summary>
        Rollback = 1,

        /// <summary>
        /// Abort the current statement but keep the transaction
        /// </summary>
        Abort = 2,

        /// <summary>
        /// Fail the current statement but keep the transaction
        /// </summary>
        Fail = 3,

        /// <summary>
        /// Ignore the constraint violation
        /// </summary>
        Ignore = 4,

        /// <summary>
        /// Replace existing row
        /// </summary>
        Replace = 5
    }

    /// <summary>
    /// Transaction statistics
    /// </summary>
    public sealed class TransactionStatistics
    {
        /// <summary>
        /// Gets the transaction ID
        /// </summary>
        public long TransactionId { get; }

        /// <summary>
        /// Gets the transaction start time
        /// </summary>
        public DateTime StartTime { get; }

        /// <summary>
        /// Gets the transaction end time (null if not ended)
        /// </summary>
        public DateTime? EndTime { get; }

        /// <summary>
        /// Gets the transaction state
        /// </summary>
        public TransactionState State { get; }

        /// <summary>
        /// Gets the isolation level
        /// </summary>
        public IsolationLevel IsolationLevel { get; }

        /// <summary>
        /// Gets the access mode
        /// </summary>
        public TransactionAccessMode AccessMode { get; }

        /// <summary>
        /// Gets the number of read operations
        /// </summary>
        public long ReadOperations { get; }

        /// <summary>
        /// Gets the number of write operations
        /// </summary>
        public long WriteOperations { get; }

        /// <summary>
        /// Gets the number of pages read
        /// </summary>
        public long PagesRead { get; }

        /// <summary>
        /// Gets the number of pages written
        /// </summary>
        public long PagesWritten { get; }

        /// <summary>
        /// Gets the number of savepoints created
        /// </summary>
        public int SavepointsCreated { get; }

        /// <summary>
        /// Gets the transaction duration
        /// </summary>
        public TimeSpan Duration => EndTime.HasValue ? EndTime.Value - StartTime : DateTime.UtcNow - StartTime;

        /// <summary>
        /// Initializes transaction statistics
        /// </summary>
        public TransactionStatistics(long transactionId, DateTime startTime, DateTime? endTime, TransactionState state,
                                   IsolationLevel isolationLevel, TransactionAccessMode accessMode,
                                   long readOperations, long writeOperations, long pagesRead, long pagesWritten,
                                   int savepointsCreated)
        {
            TransactionId = transactionId;
            StartTime = startTime;
            EndTime = endTime;
            State = state;
            IsolationLevel = isolationLevel;
            AccessMode = accessMode;
            ReadOperations = readOperations;
            WriteOperations = writeOperations;
            PagesRead = pagesRead;
            PagesWritten = pagesWritten;
            SavepointsCreated = savepointsCreated;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Txn {TransactionId}: {State}, {IsolationLevel}, {AccessMode}, " +
                   $"{ReadOperations} reads, {WriteOperations} writes, {Duration.TotalSeconds:F2}s";
        }
    }

    /// <summary>
    /// Transaction configuration options
    /// </summary>
    public sealed class TransactionOptions
    {
        /// <summary>
        /// Gets or sets the isolation level
        /// </summary>
        public IsolationLevel IsolationLevel { get; set; } = IsolationLevel.ReadCommitted;

        /// <summary>
        /// Gets or sets the access mode
        /// </summary>
        public TransactionAccessMode AccessMode { get; set; } = TransactionAccessMode.ReadWrite;

        /// <summary>
        /// Gets or sets the begin mode
        /// </summary>
        public TransactionBeginMode BeginMode { get; set; } = TransactionBeginMode.Deferred;

        /// <summary>
        /// Gets or sets the conflict resolution strategy
        /// </summary>
        public ConflictResolution ConflictResolution { get; set; } = ConflictResolution.Default;

        /// <summary>
        /// Gets or sets whether to use WAL mode if available
        /// </summary>
        public bool UseWalIfAvailable { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable foreign key constraints
        /// </summary>
        public bool EnableForeignKeys { get; set; } = true;

        /// <summary>
        /// Gets or sets the timeout for lock acquisition in milliseconds
        /// </summary>
        public int LockTimeoutMs { get; set; } = 30000;

        /// <summary>
        /// Gets or sets the maximum number of nested savepoints
        /// </summary>
        public int MaxSavepoints { get; set; } = 100;

        /// <summary>
        /// Gets or sets whether to enable transaction logging
        /// </summary>
        public bool EnableLogging { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to enable performance monitoring
        /// </summary>
        public bool EnablePerformanceMonitoring { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable deadlock detection
        /// </summary>
        public bool EnableDeadlockDetection { get; set; } = true;

        /// <summary>
        /// Creates default transaction options
        /// </summary>
        public static TransactionOptions Default => new TransactionOptions();

        /// <summary>
        /// Creates read-only transaction options
        /// </summary>
        public static TransactionOptions ReadOnly => new TransactionOptions
        {
            AccessMode = TransactionAccessMode.ReadOnly,
            IsolationLevel = IsolationLevel.ReadCommitted
        };

        /// <summary>
        /// Creates write-only transaction options with immediate locking
        /// </summary>
        public static TransactionOptions WriteImmediate => new TransactionOptions
        {
            AccessMode = TransactionAccessMode.ReadWrite,
            BeginMode = TransactionBeginMode.Immediate,
            IsolationLevel = IsolationLevel.ReadCommitted
        };

        /// <summary>
        /// Creates serializable transaction options for maximum isolation
        /// </summary>
        public static TransactionOptions Serializable => new TransactionOptions
        {
            AccessMode = TransactionAccessMode.ReadWrite,
            BeginMode = TransactionBeginMode.Exclusive,
            IsolationLevel = IsolationLevel.Serializable
        };

        /// <summary>
        /// Validates the transaction options
        /// </summary>
        public void Validate()
        {
            if (LockTimeoutMs < 0)
                throw new ArgumentException("Lock timeout must be non-negative", nameof(LockTimeoutMs));

            if (MaxSavepoints < 0)
                throw new ArgumentException("Max savepoints must be non-negative", nameof(MaxSavepoints));
        }
    }

    /// <summary>
    /// Transaction result information
    /// </summary>
    public sealed class TransactionResult
    {
        /// <summary>
        /// Gets whether the transaction was successful
        /// </summary>
        public bool Success { get; }

        /// <summary>
        /// Gets the final transaction state
        /// </summary>
        public TransactionState FinalState { get; }

        /// <summary>
        /// Gets the error message if the transaction failed
        /// </summary>
        public string? ErrorMessage { get; }

        /// <summary>
        /// Gets the transaction statistics
        /// </summary>
        public TransactionStatistics Statistics { get; }

        /// <summary>
        /// Gets whether the transaction was rolled back
        /// </summary>
        public bool WasRolledBack => FinalState == TransactionState.RolledBack;

        /// <summary>
        /// Gets whether the transaction was committed
        /// </summary>
        public bool WasCommitted => FinalState == TransactionState.Committed;

        /// <summary>
        /// Initializes a transaction result
        /// </summary>
        public TransactionResult(bool success, TransactionState finalState, string? errorMessage, TransactionStatistics statistics)
        {
            Success = success;
            FinalState = finalState;
            ErrorMessage = errorMessage;
            Statistics = statistics;
        }

        /// <summary>
        /// Creates a successful transaction result
        /// </summary>
        public static TransactionResult SuccessCommitted(TransactionStatistics statistics)
        {
            return new TransactionResult(true, TransactionState.Committed, null, statistics);
        }

        /// <summary>
        /// Creates a rolled back transaction result
        /// </summary>
        public static TransactionResult SuccessRolledBack(TransactionStatistics statistics, string? reason = null)
        {
            return new TransactionResult(true, TransactionState.RolledBack, reason, statistics);
        }

        /// <summary>
        /// Creates a failed transaction result
        /// </summary>
        public static TransactionResult Failed(TransactionState finalState, string errorMessage, TransactionStatistics statistics)
        {
            return new TransactionResult(false, finalState, errorMessage, statistics);
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            if (Success)
                return $"Transaction {FinalState} successfully";
            else
                return $"Transaction failed: {FinalState} - {ErrorMessage}";
        }
    }

    /// <summary>
    /// Transaction conflict information
    /// </summary>
    public sealed class TransactionConflict
    {
        /// <summary>
        /// Gets the conflict type
        /// </summary>
        public ConflictResolution ConflictType { get; }

        /// <summary>
        /// Gets the conflicting transaction ID
        /// </summary>
        public long ConflictingTransactionId { get; }

        /// <summary>
        /// Gets the conflict description
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Gets the timestamp of the conflict
        /// </summary>
        public DateTime ConflictTime { get; }

        /// <summary>
        /// Gets the page number involved in the conflict (if applicable)
        /// </summary>
        public Pgno? PageNumber { get; }

        /// <summary>
        /// Initializes transaction conflict information
        /// </summary>
        public TransactionConflict(ConflictResolution conflictType, long conflictingTransactionId,
                                 string description, Pgno? pageNumber = null)
        {
            ConflictType = conflictType;
            ConflictingTransactionId = conflictingTransactionId;
            Description = description ?? string.Empty;
            ConflictTime = DateTime.UtcNow;
            PageNumber = pageNumber;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            var pageInfo = PageNumber.HasValue ? $" (page {PageNumber.Value})" : "";
            return $"Conflict: {ConflictType} with txn {ConflictingTransactionId}{pageInfo} - {Description}";
        }
    }
}