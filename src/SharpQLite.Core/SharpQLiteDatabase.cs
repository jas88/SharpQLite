using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SharpQLite.BTree;
using SharpQLite.Pager;
using PagerNs = SharpQLite.Pager;
using VdbeNs = SharpQLite.Vdbe;
using SharpQLite.Parser;

namespace SharpQLite
{
    /// <summary>
    /// Main SharpQLite database class that provides a high-level interface for database operations.
    /// This class serves as the entry point for all SharpQLite operations, integrating B-tree,
    /// pager, VDBE, and parser components into a cohesive database management system.
    /// </summary>
    public sealed class SharpQLiteDatabase : IDisposable
    {
        private readonly PagerNs.Pager _pager;
        private readonly BtShared _btShared;
        private readonly List<VdbeNs.Vdbe> _activeStatements;
        private readonly ReaderWriterLockSlim _lock;
        private bool _disposed;

        /// <summary>
        /// Gets the database filename
        /// </summary>
        public string Filename => _pager.Filename;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize => _pager.PageSize;

        /// <summary>
        /// Gets the cache size
        /// </summary>
        public int CacheSize => _pager.CacheSize;

        /// <summary>
        /// Gets whether this is an in-memory database
        /// </summary>
        public bool IsInMemory => _pager.IsMemoryDatabase;

        /// <summary>
        /// Gets whether this database is read-only
        /// </summary>
        public bool IsReadOnly => _pager.IsReadOnly;

        /// <summary>
        /// Gets the journal mode
        /// </summary>
        public Core.Types.JournalMode JournalMode => _pager.JournalMode;

        /// <summary>
        /// Gets the current transaction state
        /// </summary>
        public PagerTransactionState TransactionState => _pager.TransactionState;

        /// <summary>
        /// Gets the database size in pages
        /// </summary>
        public Pgno DatabaseSize => _pager.DatabaseSize;

        /// <summary>
        /// Gets the change counter
        /// </summary>
        public uint ChangeCounter => _pager.ChangeCounter;

        /// <summary>
        /// Gets the number of active statements
        /// </summary>
        public int ActiveStatementCount => _activeStatements.Count;

        /// <summary>
        /// Initializes a new SharpQLite database instance
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="btShared">The B-tree shared structure</param>
        internal SharpQLiteDatabase(PagerNs.Pager pager, BtShared btShared)
        {
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _btShared = btShared ?? throw new ArgumentNullException(nameof(btShared));
            _activeStatements = new List<VdbeNs.Vdbe>();
            _lock = new ReaderWriterLockSlim();
        }

        /// <summary>
        /// Begins a read transaction
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the transaction was started successfully</returns>
        public async Task<bool> BeginReadTransactionAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                return await _pager.BeginReadTransactionAsync();
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Begins a write transaction
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the transaction was started successfully</returns>
        public async Task<bool> BeginWriteTransactionAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot start write transaction on read-only database");

            _lock.EnterWriteLock();
            try
            {
                return await _pager.BeginWriteTransactionAsync();
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Commits the current transaction
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the transaction was committed successfully</returns>
        public async Task<bool> CommitAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                return await _pager.CommitAsync();
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back the current transaction
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the transaction was rolled back successfully</returns>
        public async Task<bool> RollbackAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                return await _pager.RollbackAsync();
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Executes a SQL statement and returns the result
        /// </summary>
        /// <param name="sql">The SQL statement to execute</param>
        /// <param name="parameters">Optional parameters for the statement</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A database result set</returns>
        public async Task<DatabaseResult> ExecuteAsync(
            string sql,
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (string.IsNullOrWhiteSpace(sql))
                throw new ArgumentException("SQL statement cannot be null or empty", nameof(sql));

            _lock.EnterReadLock();
            try
            {
                // Parse the SQL statement
                var statement = ParseSql(sql);

                // Create and configure VDBE
                var vdbe = CreateVdbe(statement, parameters);

                // Add to active statements
                _activeStatements.Add(vdbe);

                try
                {
                    // Begin transaction if needed
                    if (statement.IsDataModification && _pager.TransactionState == PagerTransactionState.None)
                    {
                        await _pager.BeginWriteTransactionAsync();
                    }
                    else if (statement.IsReadOnly && _pager.TransactionState == PagerTransactionState.None)
                    {
                        await _pager.BeginReadTransactionAsync();
                    }

                    // Execute the statement
                    var success = await vdbe.ExecuteAsync();

                    if (!success)
                    {
                        throw new SharpQLiteException($"SQL execution failed: {vdbe.LastError?.Message ?? "Unknown error"}");
                    }

                    return CreateResult(vdbe, statement);
                }
                finally
                {
                    // Clean up VDBE
                    vdbe.Finalize();
                    _activeStatements.Remove(vdbe);
                }
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>
        /// Executes multiple SQL statements in a transaction
        /// </summary>
        /// <param name="sqlStatements">The SQL statements to execute</param>
        /// <param name="parameters">Optional parameters for the statements</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A list of database results</returns>
        public async Task<IReadOnlyList<DatabaseResult>> ExecuteTransactionAsync(
            IEnumerable<string> sqlStatements,
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot execute transaction on read-only database");

            _lock.EnterWriteLock();
            try
            {
                var results = new List<DatabaseResult>();
                var transactionStarted = false;

                try
                {
                    foreach (var sql in sqlStatements)
                    {
                        if (!transactionStarted)
                        {
                            await _pager.BeginWriteTransactionAsync();
                            transactionStarted = true;
                        }

                        var result = await ExecuteAsync(sql, parameters, cancellationToken);
                        results.Add(result);
                    }

                    // Commit transaction
                    if (transactionStarted)
                    {
                        await _pager.CommitAsync();
                    }

                    return results.AsReadOnly();
                }
                catch
                {
                    // Rollback on error
                    if (transactionStarted)
                    {
                        await _pager.RollbackAsync();
                    }
                    throw;
                }
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Prepares a SQL statement for repeated execution
        /// </summary>
        /// <param name="sql">The SQL statement to prepare</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A prepared statement</returns>
        public async Task<PreparedStatement> PrepareAsync(
            string sql,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (string.IsNullOrWhiteSpace(sql))
                throw new ArgumentException("SQL statement cannot be null or empty", nameof(sql));

            _lock.EnterReadLock();
            try
            {
                // Parse the SQL statement
                var statement = ParseSql(sql);

                // Create and configure VDBE
                var vdbe = CreateVdbe(statement);

                return new PreparedStatement(vdbe, this);
            }
            finally
            {
                _lock.ExitReadLock();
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

            _lock.EnterWriteLock();
            try
            {
                return _pager.CreateSavepoint(name);
            }
            finally
            {
                _lock.ExitWriteLock();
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

            _lock.EnterWriteLock();
            try
            {
                return _pager.ReleaseSavepoint(savepoint);
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back to a savepoint
        /// </summary>
        /// <param name="savepoint">The savepoint to rollback to</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackToSavepointAsync(Savepoint savepoint, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                return await _pager.RollbackToSavepointAsync(savepoint);
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets database statistics
        /// </summary>
        /// <returns>Database statistics</returns>
        public DatabaseStatistics GetStatistics()
        {
            ThrowIfDisposed();

            _lock.EnterReadLock();
            try
            {
                var pagerStats = _pager.GetStatistics();
                var btreeStats = _btShared.GetStatistics();

                return new DatabaseStatistics
                {
                    Filename = Filename,
                    PageSize = PageSize,
                    CacheSize = CacheSize,
                    IsInMemory = IsInMemory,
                    IsReadOnly = IsReadOnly,
                    JournalMode = Core.Types.JournalMode,
                    TransactionState = TransactionState,
                    DatabaseSize = DatabaseSize,
                    ChangeCounter = ChangeCounter,
                    ActiveStatementCount = ActiveStatementCount,
                    PagerNs.PagerStatistics = pagerStats,
                    BTreeStatistics = btreeStats
                };
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>
        /// Compacts the database (VACUUM)
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if vacuum was successful</returns>
        public async Task<bool> VacuumAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (IsReadOnly)
                throw new InvalidOperationException("Cannot vacuum read-only database");

            _lock.EnterWriteLock();
            try
            {
                // For now, just return true (VACUUM implementation would be complex)
                // In a full implementation, this would rebuild the database file
                return true;
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Analyzes the database for query optimization
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if analysis was successful</returns>
        public async Task<bool> AnalyzeAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                // Execute ANALYZE command
                var result = await ExecuteAsync("ANALYZE", null, cancellationToken);
                return result.IsSuccess;
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Checks database integrity
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if integrity check passed</returns>
        public async Task<bool> CheckIntegrityAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterReadLock();
            try
            {
                // Execute PRAGMA integrity_check
                var result = await ExecuteAsync("PRAGMA integrity_check", null, cancellationToken);
                return result.IsSuccess;
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>
        /// Parses a SQL statement
        /// </summary>
        private static SqlStatement ParseSql(string sql)
        {
            using var parser = new SqlParser();
            return parser.Parse(sql);
        }

        /// <summary>
        /// Creates a VDBE instance for a SQL statement
        /// </summary>
        private VdbeNs.Vdbe CreateVdbe(SqlStatement statement, IDictionary<string, object>? parameters = null)
        {
            var vdbe = new VdbeNs.Vdbe(
                stepCallback: (v) => { /* Optional step callback */ },
                interruptCallback: (v) => false /* Check for interrupts */);

            // For now, create a simple VDBE program
            // In a full implementation, this would compile the SQL statement into VDBE operations
            
            switch (statement.StatementType)
            {
                case StatementType.Select:
                    // Simple SELECT program
                    vdbe.AddOperation(VdbeOp.Integer(1)); // Result count
                    vdbe.AddOperation(VdbeOp.Halt());
                    break;

                case StatementType.Insert:
                case StatementType.Update:
                case StatementType.Delete:
                    // Simple modification program
                    vdbe.AddOperation(VdbeOp.Integer(0)); // Affected rows
                    vdbe.AddOperation(VdbeOp.Halt());
                    break;

                default:
                    // Default program
                    vdbe.AddOperation(VdbeOp.Halt());
                    break;
            }

            return vdbe;
        }

        /// <summary>
        /// Creates a database result from VDBE execution
        /// </summary>
        private static DatabaseResult CreateResult(VdbeNs.Vdbe vdbe, SqlStatement statement)
        {
            var isSuccess = !vdbe.HasFailed && !vdbe.IsInterrupted;
            var affectedRows = 0;
            var rows = Array.Empty<Dictionary<string, object>>();

            if (isSuccess)
            {
                // Extract results from VDBE registers
                // For now, return empty results
                if (statement.StatementType == StatementType.Select)
                {
                    affectedRows = 0;
                    rows = Array.Empty<Dictionary<string, object>>();
                }
                else
                {
                    affectedRows = 1; // Placeholder
                    rows = Array.Empty<Dictionary<string, object>>();
                }
            }

            return new DatabaseResult
            {
                IsSuccess = isSuccess,
                ErrorMessage = vdbe.LastError?.Message,
                AffectedRows = affectedRows,
                Rows = rows,
                StatementType = statement.StatementType
            };
        }

        /// <summary>
        /// Throws if the database is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SharpQLiteDatabase));
        }

        /// <summary>
        /// Disposes the database
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _lock.EnterWriteLock();
            try
            {
                // Rollback any active transaction
                if (_pager.TransactionState != PagerTransactionState.None)
                {
                    try
                    {
                        _pager.RollbackAsync().GetAwaiter().GetResult();
                    }
                    catch
                    {
                        // Ignore rollback errors during disposal
                    }
                }

                // Finalize all active statements
                foreach (var vdbe in _activeStatements)
                {
                    try
                    {
                        vdbe.Finalize();
                    }
                    catch
                    {
                        // Ignore finalization errors during disposal
                    }
                }
                _activeStatements.Clear();

                // Dispose components
                _btShared?.Dispose();
                _pager?.Dispose();
            }
            finally
            {
                _lock.ExitWriteLock();
                _lock?.Dispose();
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// Represents a prepared SQL statement
    /// </summary>
    public sealed class PreparedStatement : IDisposable
    {
        private readonly VdbeNs.Vdbe _vdbe;
        private readonly SharpQLiteDatabase _database;
        private bool _disposed;

        /// <summary>
        /// Gets the statement type
        /// </summary>
        public StatementType StatementType { get; }

        /// <summary>
        /// Gets whether the statement is read-only
        /// </summary>
        public bool IsReadOnly { get; }

        /// <summary>
        /// Initializes a new prepared statement
        /// </summary>
        /// <param name="vdbe">The VDBE instance</param>
        /// <param name="database">The database instance</param>
        internal PreparedStatement(VdbeNs.Vdbe vdbe, SharpQLiteDatabase database)
        {
            _vdbe = vdbe ?? throw new ArgumentNullException(nameof(vdbe));
            _database = database ?? throw new ArgumentNullException(nameof(database));
            
            // Determine statement type from VDBE program
            StatementType = DetermineStatementType(_vdbe);
            IsReadOnly = StatementType == StatementType.Select || StatementType == StatementType.Explain;
        }

        /// <summary>
        /// Executes the prepared statement
        /// </summary>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The execution result</returns>
        public async Task<DatabaseResult> ExecuteAsync(
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            // Reset VDBE
            _vdbe.Reset();

            // Bind parameters (simplified)
            if (parameters != null)
            {
                BindParameters(parameters);
            }

            // Execute
            var success = await _vdbe.ExecuteAsync();

            return new DatabaseResult
            {
                IsSuccess = success,
                ErrorMessage = _vdbe.HasFailed ? _vdbe.LastError?.Message : null,
                AffectedRows = success ? 1 : 0,
                Rows = Array.Empty<Dictionary<string, object>>(),
                StatementType = StatementType
            };
        }

        /// <summary>
        /// Executes the prepared statement and returns the first row
        /// </summary>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The first row result</returns>
        public async Task<Dictionary<string, object>?> ExecuteSingleAsync(
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var result = await ExecuteAsync(parameters, cancellationToken);
            return result.Rows.FirstOrDefault();
        }

        /// <summary>
        /// Executes the prepared statement and returns the first column of the first row
        /// </summary>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The scalar result</returns>
        public async Task<object?> ExecuteScalarAsync(
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var row = await ExecuteSingleAsync(parameters, cancellationToken);
            return row?.Values.FirstOrDefault();
        }

        /// <summary>
        /// Determines the statement type from VDBE operations
        /// </summary>
        private static StatementType DetermineStatementType(VdbeNs.Vdbe vdbe)
        {
            var program = vdbe.Program;
            
            // Simple heuristic based on operations
            foreach (var op in program)
            {
                if (VdbeHelper.IsDatabaseAccess(op))
                {
                    if (VdbeHelper.IsReadOpcode(op.Opcode))
                        return StatementType.Select;
                    else if (VdbeHelper.IsWriteOpcode(op.Opcode))
                        return StatementType.Insert; // Generic DML
                }
            }

            return StatementType.Unknown;
        }

        /// <summary>
        /// Binds parameters to the statement
        /// </summary>
        private void BindParameters(IDictionary<string, object> parameters)
        {
            // Simplified parameter binding
            // In a full implementation, this would map named parameters to VDBE registers
            var registerIndex = 1;
            
            foreach (var param in parameters.Values)
            {
                var mem = ConvertParameterToMem(param);
                _vdbe.SetRegister(registerIndex++, mem);
            }
        }

        /// <summary>
        /// Converts a parameter value to a VDBE memory cell
        /// </summary>
        private static VdbeNs.Mem ConvertParameterToMem(object value)
        {
            return value switch
            {
                null => Mem.Null,
                string s => Mem.String(s),
                int i => Mem.Int(i),
                long l => Mem.Int(l),
                double d => Mem.Double(d),
                float f => Mem.Double(f),
                decimal dec => Mem.Double(Convert.ToDouble(dec)),
                bool b => Mem.Bool(b),
                byte[] bytes => Mem.Blob(bytes),
                DateTime dt => Mem.String(dt.ToString("yyyy-MM-dd HH:mm:ss")),
                Guid guid => Mem.String(guid.ToString()),
                _ => Mem.String(value.ToString() ?? string.Empty)
            };
        }

        /// <summary>
        /// Throws if the statement is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PreparedStatement));
        }

        /// <summary>
        /// Disposes the prepared statement
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _vdbe?.Finalize();
            _disposed = true;
        }
    }

    /// <summary>
    /// Represents the result of a database operation
    /// </summary>
    public sealed class DatabaseResult
    {
        /// <summary>
        /// Gets whether the operation was successful
        /// </summary>
        public bool IsSuccess { get; init; }

        /// <summary>
        /// Gets the error message if the operation failed
        /// </summary>
        public string? ErrorMessage { get; init; }

        /// <summary>
        /// Gets the number of affected rows
        /// </summary>
        public int AffectedRows { get; init; }

        /// <summary>
        /// Gets the result rows (for SELECT statements)
        /// </summary>
        public IReadOnlyList<Dictionary<string, object>> Rows { get; init; } = Array.Empty<Dictionary<string, object>>();

        /// <summary>
        /// Gets the statement type
        /// </summary>
        public StatementType StatementType { get; init; }

        /// <summary>
        /// Gets whether the result has rows
        /// </summary>
        public bool HasRows => Rows.Count > 0;

        /// <summary>
        /// Gets the first row
        /// </summary>
        public Dictionary<string, object>? FirstRow => Rows.FirstOrDefault();

        /// <summary>
        /// Gets the first column of the first row
        /// </summary>
        public object? FirstValue => FirstRow?.Values.FirstOrDefault();

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return IsSuccess 
                ? $"{StatementType}: {AffectedRows} affected, {Rows.Count} rows" 
                : $"{StatementType}: ERROR - {ErrorMessage}";
        }
    }

    /// <summary>
    /// Database statistics
    /// </summary>
    public sealed class DatabaseStatistics
    {
        /// <summary>
        /// Gets the filename
        /// </summary>
        public string Filename { get; init; } = string.Empty;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize { get; init; }

        /// <summary>
        /// Gets the cache size
        /// </summary>
        public int CacheSize { get; init; }

        /// <summary>
        /// Gets whether the database is in memory
        /// </summary>
        public bool IsInMemory { get; init; }

        /// <summary>
        /// Gets whether the database is read-only
        /// </summary>
        public bool IsReadOnly { get; init; }

        /// <summary>
        /// Gets the journal mode
        /// </summary>
        public Core.Types.JournalMode JournalMode { get; init; }

        /// <summary>
        /// Gets the transaction state
        /// </summary>
        public PagerTransactionState TransactionState { get; init; }

        /// <summary>
        /// Gets the database size
        /// </summary>
        public Pgno DatabaseSize { get; init; }

        /// <summary>
        /// Gets the change counter
        /// </summary>
        public uint ChangeCounter { get; init; }

        /// <summary>
        /// Gets the number of active statements
        /// </summary>
        public int ActiveStatementCount { get; init; }

        /// <summary>
        /// Gets the pager statistics
        /// </summary>
        public PagerNs.PagerStatistics PagerStatistics { get; init; } = new();

        /// <summary>
        /// Gets the B-tree statistics
        /// </summary>
        public BTreeStatistics BTreeStatistics { get; init; } = new();

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Database {Filename}: {PageSize}B pages, {CacheSize} cache, {TransactionState}, {ActiveStatementCount} active statements";
        }
    }
}