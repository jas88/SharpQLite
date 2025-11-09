using System;
using System.Collections.Generic;
using SharpQLite;

namespace SharpQLite.Hybrid
{
    /// <summary>
    /// Represents the result of a hybrid database operation
    /// </summary>
    public sealed class HybridResult
    {
        /// <summary>
        /// Gets the backend that was used for this operation
        /// </summary>
        public HybridBackend Backend { get; }

        /// <summary>
        /// Gets whether the operation was successful
        /// </summary>
        public bool IsSuccess { get; }

        /// <summary>
        /// Gets the error message if the operation failed
        /// </summary>
        public string? ErrorMessage { get; }

        /// <summary>
        /// Gets the number of affected rows
        /// </summary>
        public int AffectedRows { get; }

        /// <summary>
        /// Gets the result rows
        /// </summary>
        public IReadOnlyList<Dictionary<string, object>> Rows { get; }

        /// <summary>
        /// Gets the execution time in milliseconds
        /// </summary>
        public double ExecutionTimeMs { get; }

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
        /// Initializes a new HybridResult
        /// </summary>
        public HybridResult(
            HybridBackend backend,
            bool isSuccess,
            string? errorMessage = null,
            int affectedRows = 0,
            IReadOnlyList<Dictionary<string, object>>? rows = null,
            double executionTimeMs = 0.0)
        {
            Backend = backend;
            IsSuccess = isSuccess;
            ErrorMessage = errorMessage;
            AffectedRows = affectedRows;
            Rows = rows ?? Array.Empty<Dictionary<string, object>>();
            ExecutionTimeMs = executionTimeMs;
        }

        /// <summary>
        /// Creates a success result
        /// </summary>
        public static HybridResult Success(
            HybridBackend backend,
            int affectedRows = 0,
            IReadOnlyList<Dictionary<string, object>>? rows = null,
            double executionTimeMs = 0.0) =>
            new(backend, true, null, affectedRows, rows, executionTimeMs);

        /// <summary>
        /// Creates an error result
        /// </summary>
        public static HybridResult Error(
            HybridBackend backend,
            string errorMessage,
            double executionTimeMs = 0.0) =>
            new(backend, false, errorMessage, 0, null, executionTimeMs);

        /// <summary>
        /// Creates a copy with updated backend
        /// </summary>
        public HybridResult WithBackend(HybridBackend newBackend) =>
            new(newBackend, IsSuccess, ErrorMessage, AffectedRows, Rows, ExecutionTimeMs);

        /// <summary>
        /// Creates a copy with updated rows
        /// </summary>
        public HybridResult WithRows(IReadOnlyList<Dictionary<string, object>> newRows) =>
            new(Backend, IsSuccess, ErrorMessage, AffectedRows, newRows, ExecutionTimeMs);

        /// <summary>
        /// Creates a copy with updated affected rows
        /// </summary>
        public HybridResult WithAffectedRows(int newAffectedRows) =>
            new(Backend, IsSuccess, ErrorMessage, newAffectedRows, Rows, ExecutionTimeMs);

        /// <summary>
        /// Creates a copy with updated execution time
        /// </summary>
        public HybridResult WithExecutionTime(double newExecutionTimeMs) =>
            new(Backend, IsSuccess, ErrorMessage, AffectedRows, Rows, newExecutionTimeMs);

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            var backend = Backend.ToString().ToUpperInvariant();
            return IsSuccess
                ? $"{backend}: {AffectedRows} affected, {Rows.Count} rows ({ExecutionTimeMs:F1}ms)"
                : $"{backend}: ERROR - {ErrorMessage} ({ExecutionTimeMs:F1}ms)";
        }
    }

    /// <summary>
    /// Represents a prepared statement in hybrid mode
    /// </summary>
    public sealed class HybridPreparedStatement : IDisposable
    {
        private readonly PreparedStatement? _managedStatement;
        private readonly SafeSqlite3? _nativeDatabase;
        private readonly SafeSqlite3Stmt? _nativeStatement;
        private readonly HybridBackend _backend;
        private bool _disposed;

        /// <summary>
        /// Gets the backend used by this prepared statement
        /// </summary>
        public HybridBackend Backend => _backend;

        /// <summary>
        /// Gets the SQL statement text
        /// </summary>
        public string Sql { get; }

        /// <summary>
        /// Gets whether this statement is read-only
        /// </summary>
        public bool IsReadOnly { get; }

        /// <summary>
        /// Initializes a new hybrid prepared statement for managed backend
        /// </summary>
        internal HybridPreparedStatement(PreparedStatement managedStatement, HybridBackend backend)
        {
            _managedStatement = managedStatement ?? throw new ArgumentNullException(nameof(managedStatement));
            _backend = backend;
            Sql = string.Empty; // TODO: Extract from managed statement
            IsReadOnly = managedStatement.IsReadOnly;
        }

        /// <summary>
        /// Initializes a new hybrid prepared statement for native backend
        /// </summary>
        internal HybridPreparedStatement(SafeSqlite3 nativeDatabase, string sql, HybridBackend backend)
        {
            _nativeDatabase = nativeDatabase ?? throw new ArgumentNullException(nameof(nativeDatabase));
            _nativeStatement = NativeMethods.sqlite3_prepare_v2(nativeDatabase, sql)
                           ?? throw new InvalidOperationException("Failed to prepare native statement");
            _backend = backend;
            Sql = sql;
            IsReadOnly = IsReadOnlyStatement(sql);
        }

        /// <summary>
        /// Executes the prepared statement
        /// </summary>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The execution result</returns>
        public async Task<HybridResult> ExecuteAsync(
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            var startTime = DateTime.UtcNow;

            try
            {
                return _backend switch
                {
                    HybridBackend.Managed => await ExecuteManagedAsync(parameters, cancellationToken),
                    HybridBackend.Native => await ExecuteNativeAsync(parameters),
                    _ => throw new InvalidOperationException("Invalid backend")
                };
            }
            finally
            {
                // TODO: Add execution time tracking
            }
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
            return result.FirstRow;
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
            var result = await ExecuteAsync(parameters, cancellationToken);
            return result.FirstValue;
        }

        /// <summary>
        /// Executes using managed backend
        /// </summary>
        private async Task<HybridResult> ExecuteManagedAsync(
            IDictionary<string, object>? parameters,
            CancellationToken cancellationToken)
        {
            if (_managedStatement == null)
                throw new InvalidOperationException("Managed statement not available");

            var result = await _managedStatement.ExecuteAsync(parameters, cancellationToken);

            return new HybridResult
            {
                Backend = HybridBackend.Managed,
                IsSuccess = result.IsSuccess,
                ErrorMessage = result.ErrorMessage,
                AffectedRows = result.AffectedRows,
                Rows = result.Rows,
                ExecutionTimeMs = 0 // TODO: Add timing
            };
        }

        /// <summary>
        /// Executes using native backend
        /// </summary>
        private async Task<HybridResult> ExecuteNativeAsync(IDictionary<string, object>? parameters)
        {
            if (_nativeStatement == null || _nativeDatabase == null)
                throw new InvalidOperationException("Native statement not available");

            var startTime = DateTime.UtcNow;

            try
            {
                // Reset the statement
                NativeMethods.sqlite3_reset(_nativeStatement);

                // Bind parameters
                if (parameters != null)
                {
                    int paramIndex = 1;
                    foreach (var param in parameters.Values)
                    {
                        HybridDatabase.BindNativeParameter(_nativeStatement, paramIndex++, param);
                    }
                }

                // Execute and collect results
                var rows = new List<Dictionary<string, object>>();
                var affectedRows = 0;

                while (true)
                {
                    var result = NativeMethods.sqlite3_step(_nativeStatement);

                    if (result == SQLiteResult.ROW)
                    {
                        var row = new Dictionary<string, object>();
                        var columnCount = NativeMethods.sqlite3_column_count(_nativeStatement);

                        for (int i = 0; i < columnCount; i++)
                        {
                            var columnName = NativeMethods.sqlite3_column_name(_nativeStatement, i);
                            var value = HybridDatabase.GetNativeColumnValue(_nativeStatement, i);
                            row[columnName] = value;
                        }

                        rows.Add(row);
                    }
                    else if (result == SQLiteResult.DONE)
                    {
                        affectedRows = (int)NativeMethods.sqlite3_changes(_nativeDatabase);
                        break;
                    }
                    else
                    {
                        var errorMsg = NativeMethods.sqlite3_errmsg(_nativeDatabase);
                        return new HybridResult
                        {
                            Backend = HybridBackend.Native,
                            IsSuccess = false,
                            ErrorMessage = errorMsg,
                            ExecutionTimeMs = (DateTime.UtcNow - startTime).TotalMilliseconds
                        };
                    }
                }

                return new HybridResult
                {
                    Backend = HybridBackend.Native,
                    IsSuccess = true,
                    Rows = rows,
                    AffectedRows = affectedRows,
                    ExecutionTimeMs = (DateTime.UtcNow - startTime).TotalMilliseconds
                };
            }
            catch (Exception ex)
            {
                return new HybridResult
                {
                    Backend = HybridBackend.Native,
                    IsSuccess = false,
                    ErrorMessage = ex.Message,
                    ExecutionTimeMs = (DateTime.UtcNow - startTime).TotalMilliseconds
                };
            }
        }

        /// <summary>
        /// Determines if a SQL statement is read-only
        /// </summary>
        private static bool IsReadOnlyStatement(string sql)
        {
            var sqlUpper = sql.ToUpperInvariant().Trim();

            return sqlUpper.StartsWith("SELECT") ||
                   sqlUpper.StartsWith("PRAGMA") ||
                   sqlUpper.StartsWith("EXPLAIN") ||
                   sqlUpper.StartsWith("ANALYZE");
        }

        /// <summary>
        /// Throws if the statement is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(HybridPreparedStatement));
        }

        /// <summary>
        /// Disposes the prepared statement
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _nativeStatement?.Dispose();
            _managedStatement?.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Hybrid database statistics combining managed and native metrics
    /// </summary>
    public sealed class HybridStatistics
    {
        /// <summary>
        /// Gets the current hybrid mode
        /// </summary>
        public HybridMode Mode { get; }

        /// <summary>
        /// Gets whether native SQLite is being used
        /// </summary>
        public bool UsesNative { get; }

        /// <summary>
        /// Gets whether managed implementation is being used
        /// </summary>
        public bool UsesManaged { get; }

        /// <summary>
        /// Gets managed database statistics
        /// </summary>
        public DatabaseStatistics ManagedStatistics { get; }

        /// <summary>
        /// Gets native SQLite statistics
        /// </summary>
        public HybridNativeStatistics NativeStatistics { get; }

        /// <summary>
        /// Initializes new HybridStatistics
        /// </summary>
        public HybridStatistics(
            HybridMode mode,
            bool usesNative,
            bool usesManaged,
            DatabaseStatistics? managedStatistics = null,
            HybridNativeStatistics? nativeStatistics = null)
        {
            Mode = mode;
            UsesNative = usesNative;
            UsesManaged = usesManaged;
            ManagedStatistics = managedStatistics ?? new DatabaseStatistics();
            NativeStatistics = nativeStatistics ?? new HybridNativeStatistics();
        }

        /// <summary>
        /// Creates a copy with updated mode
        /// </summary>
        public HybridStatistics WithMode(HybridMode newMode) =>
            new(newMode, UsesNative, UsesManaged, ManagedStatistics, NativeStatistics);

        /// <summary>
        /// Creates a copy with updated native statistics
        /// </summary>
        public HybridStatistics WithNativeStatistics(HybridNativeStatistics newNativeStatistics) =>
            new(Mode, UsesNative, UsesManaged, ManagedStatistics, newNativeStatistics);

        /// <summary>
        /// Creates a copy with updated managed statistics
        /// </summary>
        public HybridStatistics WithManagedStatistics(DatabaseStatistics newManagedStatistics) =>
            new(Mode, UsesNative, UsesManaged, newManagedStatistics, NativeStatistics);

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Hybrid Statistics - Mode: {Mode}, Native: {UsesNative}, Managed: {UsesManaged}";
        }
    }

    /// <summary>
    /// Native SQLite statistics
    /// </summary>
    public sealed class HybridNativeStatistics
    {
        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize { get; }

        /// <summary>
        /// Gets the cache size
        /// </summary>
        public int CacheSize { get; }

        /// <summary>
        /// Gets the database size in pages
        /// </summary>
        public int DatabaseSize { get; }

        /// <summary>
        /// Gets the number of free pages
        /// </summary>
        public int FreePages { get; }

        /// <summary>
        /// Gets the schema version
        /// </summary>
        public int SchemaVersion { get; }

        /// <summary>
        /// Gets the last insert rowid
        /// </summary>
        public long LastInsertRowid { get; }

        /// <summary>
        /// Gets the number of changes in the last statement
        /// </summary>
        public int Changes { get; }

        /// <summary>
        /// Gets the total number of changes since database opened
        /// </summary>
        public int TotalChanges { get; }

        /// <summary>
        /// Initializes new HybridNativeStatistics
        /// </summary>
        public HybridNativeStatistics(
            int pageSize = 0,
            int cacheSize = 0,
            int databaseSize = 0,
            int freePages = 0,
            int schemaVersion = 0,
            long lastInsertRowid = 0,
            int changes = 0,
            int totalChanges = 0)
        {
            PageSize = pageSize;
            CacheSize = cacheSize;
            DatabaseSize = databaseSize;
            FreePages = freePages;
            SchemaVersion = schemaVersion;
            LastInsertRowid = lastInsertRowid;
            Changes = changes;
            TotalChanges = totalChanges;
        }

        /// <summary>
        /// Creates a copy with updated page size
        /// </summary>
        public HybridNativeStatistics WithPageSize(int newPageSize) =>
            new(newPageSize, CacheSize, DatabaseSize, FreePages, SchemaVersion, LastInsertRowid, Changes, TotalChanges);

        /// <summary>
        /// Creates a copy with updated database size
        /// </summary>
        public HybridNativeStatistics WithDatabaseSize(int newDatabaseSize) =>
            new(PageSize, CacheSize, newDatabaseSize, FreePages, SchemaVersion, LastInsertRowid, Changes, TotalChanges);

        /// <summary>
        /// Creates a copy with updated changes
        /// </summary>
        public HybridNativeStatistics WithChanges(int newChanges) =>
            new(PageSize, CacheSize, DatabaseSize, FreePages, SchemaVersion, LastInsertRowid, newChanges, TotalChanges);

        /// <summary>
        /// Creates a copy with updated last insert rowid
        /// </summary>
        public HybridNativeStatistics WithLastInsertRowid(long newLastInsertRowid) =>
            new(PageSize, CacheSize, DatabaseSize, FreePages, SchemaVersion, newLastInsertRowid, Changes, TotalChanges);

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Native Stats: {DatabaseSize} pages, {PageSize}B page size, {Changes} recent changes";
        }
    }

    /// <summary>
    /// Performance comparison metrics between backends
    /// </summary>
    public sealed class HybridPerformanceMetrics
    {
        /// <summary>
        /// Gets the number of operations performed on managed backend
        /// </summary>
        public int ManagedOperations { get; }

        /// <summary>
        /// Gets the number of operations performed on native backend
        /// </summary>
        public int NativeOperations { get; }

        /// <summary>
        /// Gets the average execution time for managed operations (ms)
        /// </summary>
        public double ManagedAverageTimeMs { get; }

        /// <summary>
        /// Gets the average execution time for native operations (ms)
        /// </summary>
        public double NativeAverageTimeMs { get; }

        /// <summary>
        /// Gets the performance ratio (NativeTime / ManagedTime)
        /// </summary>
        public double PerformanceRatio => ManagedAverageTimeMs > 0
            ? NativeAverageTimeMs / ManagedAverageTimeMs
            : 1.0;

        /// <summary>
        /// Initializes new HybridPerformanceMetrics
        /// </summary>
        public HybridPerformanceMetrics(
            int managedOperations = 0,
            int nativeOperations = 0,
            double managedAverageTimeMs = 0.0,
            double nativeAverageTimeMs = 0.0)
        {
            ManagedOperations = managedOperations;
            NativeOperations = nativeOperations;
            ManagedAverageTimeMs = managedAverageTimeMs;
            NativeAverageTimeMs = nativeAverageTimeMs;
        }

        /// <summary>
        /// Creates a copy with updated managed operations count
        /// </summary>
        public HybridPerformanceMetrics WithManagedOperations(int newManagedOperations) =>
            new(newManagedOperations, NativeOperations, ManagedAverageTimeMs, NativeAverageTimeMs);

        /// <summary>
        /// Creates a copy with updated native operations count
        /// </summary>
        public HybridPerformanceMetrics WithNativeOperations(int newNativeOperations) =>
            new(ManagedOperations, newNativeOperations, ManagedAverageTimeMs, NativeAverageTimeMs);

        /// <summary>
        /// Creates a copy with updated managed average time
        /// </summary>
        public HybridPerformanceMetrics WithManagedAverageTime(double newManagedAverageTimeMs) =>
            new(ManagedOperations, NativeOperations, newManagedAverageTimeMs, NativeAverageTimeMs);

        /// <summary>
        /// Creates a copy with updated native average time
        /// </summary>
        public HybridPerformanceMetrics WithNativeAverageTime(double newNativeAverageTimeMs) =>
            new(ManagedOperations, NativeOperations, ManagedAverageTimeMs, newNativeAverageTimeMs);

        /// <summary>
        /// Adds managed operation metrics
        /// </summary>
        public HybridPerformanceMetrics AddManagedOperation(double executionTimeMs)
        {
            var totalManagedTime = ManagedAverageTimeMs * ManagedOperations + executionTimeMs;
            var newManagedOperations = ManagedOperations + 1;
            var newManagedAverageTime = totalManagedTime / newManagedOperations;

            return new(newManagedOperations, NativeOperations, newManagedAverageTime, NativeAverageTimeMs);
        }

        /// <summary>
        /// Adds native operation metrics
        /// </summary>
        public HybridPerformanceMetrics AddNativeOperation(double executionTimeMs)
        {
            var totalNativeTime = NativeAverageTimeMs * NativeOperations + executionTimeMs;
            var newNativeOperations = NativeOperations + 1;
            var newNativeAverageTime = totalNativeTime / newNativeOperations;

            return new(ManagedOperations, newNativeOperations, ManagedAverageTimeMs, newNativeAverageTime);
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Performance: Managed({ManagedOperations} ops, {ManagedAverageTimeMs:F1}ms avg) " +
                   $"vs Native({NativeOperations} ops, {NativeAverageTimeMs:F1}ms avg) " +
                   $"Ratio: {PerformanceRatio:F2}x";
        }
    }

  }

