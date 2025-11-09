using System;
using System.Threading;
using System.Threading.Tasks;
using SharpQLite.Core.Native;
using SharpQLite.Core.Interop;
using SharpQLite.Factories;

namespace SharpQLite.Hybrid
{
    /// <summary>
    /// Represents the operating mode for hybrid database operations
    /// </summary>
    public enum HybridMode
    {
        /// <summary>
        /// Use pure C# SharpQLite implementation
        /// </summary>
        PureManaged,

        /// <summary>
        /// Use native SQLite implementation
        /// </summary>
        Native,

        /// <summary>
        /// Automatically choose best implementation based on operation
        /// </summary>
        Automatic,

        /// <summary>
        /// Use native SQLite with C# fallback for unimplemented features
        /// </summary>
        NativeWithFallback
    }

    /// <summary>
    /// Hybrid database that can operate in multiple modes, combining the best
    /// of native SQLite performance and pure C# safety. This provides a seamless
    /// migration path and allows for feature comparison.
    /// </summary>
    public sealed class HybridDatabase : IDisposable
    {
        private readonly SharpQLiteDatabase _managedDatabase;
        private readonly SafeSqlite3? _nativeDatabase;
        private readonly HybridMode _mode;
        private readonly ReaderWriterLockSlim _lock;
        private bool _disposed;

        /// <summary>
        /// Gets the current hybrid mode
        /// </summary>
        public HybridMode Mode => _mode;

        /// <summary>
        /// Gets whether this instance uses native SQLite
        /// </summary>
        public bool UsesNative => _nativeDatabase != null && (_mode == HybridMode.Native || _mode == HybridMode.NativeWithFallback);

        /// <summary>
        /// Gets whether this instance uses pure managed implementation
        /// </summary>
        public bool UsesManaged => _mode == HybridMode.PureManaged || _mode == HybridMode.Automatic;

        /// <summary>
        /// Gets the database filename
        /// </summary>
        public string Filename => _managedDatabase.Filename;

        /// <summary>
        /// Gets whether this is an in-memory database
        /// </summary>
        public bool IsInMemory => _managedDatabase.IsInMemory;

        /// <summary>
        /// Gets the current transaction state
        /// </summary>
        public object TransactionState => _managedDatabase.TransactionState;

        /// <summary>
        /// Initializes a new hybrid database instance
        /// </summary>
        /// <param name="filename">Database filename</param>
        /// <param name="mode">Hybrid mode</param>
        /// <param name="cacheSize">Cache size</param>
        /// <param name="cancellationToken">Cancellation token</param>
        private HybridDatabase(string filename, HybridMode mode, int cacheSize = 2000, CancellationToken cancellationToken = default)
        {
            _mode = mode;
            _lock = new ReaderWriterLockSlim();

            // Always create the managed database for fallback
            _managedDatabase = Task.Run(async () =>
                await DatabaseFactory.CreateDatabaseAsync(filename, cacheSize: cacheSize))
                .GetAwaiter().GetResult();

            // Create native database if needed
            if (mode == HybridMode.Native || mode == HybridMode.NativeWithFallback)
            {
                try
                {
                    var flags = SQLiteOpenFlags.SQLITE_OPEN_READWRITE | SQLiteOpenFlags.SQLITE_OPEN_CREATE;
                    _nativeDatabase = NativeMethods.sqlite3_open_v2(filename, flags);
                }
                catch (Exception ex)
                {
                    if (mode == HybridMode.Native)
                    {
                        throw new InvalidOperationException("Failed to initialize native SQLite", ex);
                    }
                    // For NativeWithFallback, we'll continue with managed only
                }
            }
        }

        /// <summary>
        /// Creates a new hybrid database with automatic mode selection
        /// </summary>
        /// <param name="filename">Database filename</param>
        /// <param name="cacheSize">Cache size</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A new hybrid database instance</returns>
        public static async Task<HybridDatabase> CreateAsync(
            string filename,
            int cacheSize = 2000,
            CancellationToken cancellationToken = default)
        {
            return new HybridDatabase(filename, HybridMode.Automatic, cacheSize, cancellationToken);
        }

        /// <summary>
        /// Creates a hybrid database with specified mode
        /// </summary>
        /// <param name="filename">Database filename</param>
        /// <param name="mode">Hybrid mode</param>
        /// <param name="cacheSize">Cache size</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A new hybrid database instance</returns>
        public static async Task<HybridDatabase> CreateAsync(
            string filename,
            HybridMode mode,
            int cacheSize = 2000,
            CancellationToken cancellationToken = default)
        {
            return new HybridDatabase(filename, mode, cacheSize, cancellationToken);
        }

        /// <summary>
        /// Creates an in-memory hybrid database
        /// </summary>
        /// <param name="mode">Hybrid mode</param>
        /// <param name="cacheSize">Cache size</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A new hybrid database instance</returns>
        public static async Task<HybridDatabase> CreateInMemoryAsync(
            HybridMode mode = HybridMode.Automatic,
            int cacheSize = 2000,
            CancellationToken cancellationToken = default)
        {
            return new HybridDatabase(":memory:", mode, cacheSize, cancellationToken);
        }

        /// <summary>
        /// Executes a SQL statement using the appropriate backend
        /// </summary>
        /// <param name="sql">The SQL statement to execute</param>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The execution result</returns>
        public async Task<HybridResult> ExecuteAsync(
            string sql,
            IDictionary<string, object>? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterReadLock();
            try
            {
                var backend = ChooseBackend(sql);

                return backend switch
                {
                    HybridBackend.Managed => await ExecuteManagedAsync(sql, parameters, cancellationToken),
                    HybridBackend.Native => await ExecuteNativeAsync(sql, parameters, cancellationToken),
                    _ => throw new InvalidOperationException("Invalid backend selected")
                };
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>
        /// Creates a prepared statement using the appropriate backend
        /// </summary>
        /// <param name="sql">The SQL statement to prepare</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A prepared statement</returns>
        public async Task<HybridPreparedStatement> PrepareAsync(
            string sql,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterReadLock();
            try
            {
                var backend = ChooseBackend(sql);

                return backend switch
                {
                    HybridBackend.Managed => new HybridPreparedStatement(
                        await _managedDatabase.PrepareAsync(sql, cancellationToken),
                        HybridBackend.Managed),

                    HybridBackend.Native => new HybridPreparedStatement(
                        _nativeDatabase!,
                        sql,
                        HybridBackend.Native),

                    _ => throw new InvalidOperationException("Invalid backend selected")
                };
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>
        /// Begins a transaction using the appropriate backend
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if transaction started successfully</returns>
        public async Task<bool> BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                if (_nativeDatabase != null && UsesNative)
                {
                    var result = NativeMethods.sqlite3_exec(_nativeDatabase, "BEGIN TRANSACTION");
                    return result == SQLiteResult.OK;
                }
                else
                {
                    return await _managedDatabase.BeginWriteTransactionAsync(cancellationToken);
                }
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
        /// <returns>True if transaction committed successfully</returns>
        public async Task<bool> CommitAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                if (_nativeDatabase != null && UsesNative)
                {
                    var result = NativeMethods.sqlite3_exec(_nativeDatabase, "COMMIT");
                    return result == SQLiteResult.OK;
                }
                else
                {
                    return await _managedDatabase.CommitAsync(cancellationToken);
                }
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
        /// <returns>True if transaction rolled back successfully</returns>
        public async Task<bool> RollbackAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _lock.EnterWriteLock();
            try
            {
                if (_nativeDatabase != null && UsesNative)
                {
                    var result = NativeMethods.sqlite3_exec(_nativeDatabase, "ROLLBACK");
                    return result == SQLiteResult.OK;
                }
                else
                {
                    return await _managedDatabase.RollbackAsync(cancellationToken);
                }
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets performance statistics from both backends
        /// </summary>
        /// <returns>Hybrid statistics</returns>
        public HybridStatistics GetStatistics()
        {
            ThrowIfDisposed();

            var managedStats = _managedDatabase.GetStatistics();
            var nativeStats = GetNativeStatistics();

            return new HybridStatistics
            {
                Mode = _mode,
                ManagedStatistics = managedStats,
                NativeStatistics = nativeStats,
                UsesNative = UsesNative,
                UsesManaged = UsesManaged
            };
        }

        /// <summary>
        /// Chooses the best backend for a given SQL statement
        /// </summary>
        private HybridBackend ChooseBackend(string sql)
        {
            return _mode switch
            {
                HybridMode.PureManaged => HybridBackend.Managed,
                HybridMode.Native => HybridBackend.Native,
                HybridMode.Automatic => ChooseAutomaticBackend(sql),
                HybridMode.NativeWithFallback => ChooseFallbackBackend(sql),
                _ => HybridBackend.Managed
            };
        }

        /// <summary>
        /// Chooses backend automatically based on operation complexity
        /// </summary>
        private HybridBackend ChooseAutomaticBackend(string sql)
        {
            var sqlUpper = sql.ToUpperInvariant().Trim();

            // Use native for complex queries that are well-supported
            if (sqlUpper.Contains("JOIN") || sqlUpper.Contains("GROUP BY") ||
                sqlUpper.Contains("ORDER BY") || sqlUpper.Contains("HAVING"))
            {
                return _nativeDatabase != null ? HybridBackend.Native : HybridBackend.Managed;
            }

            // Use managed for simple operations where we can demonstrate our implementation
            if (sqlUpper.StartsWith("CREATE") || sqlUpper.StartsWith("INSERT") ||
                sqlUpper.StartsWith("UPDATE") || sqlUpper.StartsWith("DELETE"))
            {
                return HybridBackend.Managed;
            }

            // Default to managed for SELECT statements
            return HybridBackend.Managed;
        }

        /// <summary>
        /// Chooses backend with fallback capability
        /// </summary>
        private HybridBackend ChooseFallbackBackend(string sql)
        {
            if (_nativeDatabase == null)
                return HybridBackend.Managed;

            try
            {
                // Try to detect if the SQL is supported by our native implementation
                var stmt = NativeMethods.sqlite3_prepare_v2(_nativeDatabase, sql);
                if (stmt != null)
                {
                    NativeMethods.sqlite3_finalize(stmt);
                    return HybridBackend.Native;
                }
            }
            catch
            {
                // Fall back to managed implementation
            }

            return HybridBackend.Managed;
        }

        /// <summary>
        /// Executes using managed backend
        /// </summary>
        private async Task<HybridResult> ExecuteManagedAsync(
            string sql,
            IDictionary<string, object>? parameters,
            CancellationToken cancellationToken)
        {
            var result = await _managedDatabase.ExecuteAsync(sql, parameters, cancellationToken);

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
        private async Task<HybridResult> ExecuteNativeAsync(
            string sql,
            IDictionary<string, object>? parameters,
            CancellationToken cancellationToken)
        {
            if (_nativeDatabase == null)
                throw new InvalidOperationException("Native database not available");

            var startTime = DateTime.UtcNow;

            try
            {
                // Prepare statement
                var stmt = NativeMethods.sqlite3_prepare_v2(_nativeDatabase, sql);
                if (stmt == null)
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

                try
                {
                    // Bind parameters if provided
                    if (parameters != null)
                    {
                        int paramIndex = 1;
                        foreach (var param in parameters.Values)
                        {
                            BindNativeParameter(stmt, paramIndex++, param);
                        }
                    }

                    // Execute and collect results
                    var rows = new List<Dictionary<string, object>>();
                    var affectedRows = 0;

                    while (true)
                    {
                        var result = NativeMethods.sqlite3_step(stmt);

                        if (result == SQLiteResult.ROW)
                        {
                            var row = new Dictionary<string, object>();
                            var columnCount = NativeMethods.sqlite3_column_count(stmt);

                            for (int i = 0; i < columnCount; i++)
                            {
                                var columnName = NativeMethods.sqlite3_column_name(stmt, i);
                                var value = GetNativeColumnValue(stmt, i);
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
                finally
                {
                    NativeMethods.sqlite3_finalize(stmt);
                }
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
        /// Binds a parameter to a native SQLite statement
        /// </summary>
        private static void BindNativeParameter(SafeSqlite3Stmt stmt, int index, object value)
        {
            if (value == null || value == DBNull.Value)
            {
                NativeMethods.sqlite3_bind_null(stmt, index);
            }
            else if (value is string s)
            {
                NativeMethods.sqlite3_bind_text(stmt, index, s);
            }
            else if (value is int i)
            {
                NativeMethods.sqlite3_bind_int(stmt, index, i);
            }
            else if (value is long l)
            {
                NativeMethods.sqlite3_bind_int64(stmt, index, l);
            }
            else if (value is double d)
            {
                NativeMethods.sqlite3_bind_double(stmt, index, d);
            }
            else if (value is byte[] bytes)
            {
                NativeMethods.sqlite3_bind_blob(stmt, index, bytes);
            }
            else
            {
                // Convert to string for other types
                NativeMethods.sqlite3_bind_text(stmt, index, value.ToString());
            }
        }

        /// <summary>
        /// Gets a column value from a native SQLite statement
        /// </summary>
        private static object? GetNativeColumnValue(SafeSqlite3Stmt stmt, int index)
        {
            var type = NativeMethods.sqlite3_column_type(stmt, index);

            return type switch
            {
                SQLiteIntegerType.INTEGER => NativeMethods.sqlite3_column_int64(stmt, index),
                SQLiteFloatType.FLOAT => NativeMethods.sqlite3_column_double(stmt, index),
                SQLiteTextType.TEXT => NativeMethods.sqlite3_column_text(stmt, index),
                SQLiteBlobType.BLOB => NativeMethods.sqlite3_column_blob(stmt, index),
                SQLiteNullType.NULL => null,
                _ => null
            };
        }

        /// <summary>
        /// Gets native SQLite statistics
        /// </summary>
        private HybridNativeStatistics GetNativeStatistics()
        {
            if (_nativeDatabase == null)
                return new HybridNativeStatistics();

            return new HybridNativeStatistics
            {
                PageSize = (int)NativeMethods.sqlite3_get_page_size(_nativeDatabase),
                CacheSize = NativeMethods.sqlite3_get_cache_size(_nativeDatabase),
                DatabaseSize = NativeMethods.sqlite3_get_page_count(_nativeDatabase),
                FreePages = NativeMethods.sqlite3_get_freelist_count(_nativeDatabase),
                SchemaVersion = NativeMethods.sqlite3_get_schema_version(_nativeDatabase),
                LastInsertRowid = NativeMethods.sqlite3_last_insert_rowid(_nativeDatabase),
                Changes = NativeMethods.sqlite3_changes(_nativeDatabase),
                TotalChanges = NativeMethods.sqlite3_total_changes(_nativeDatabase)
            };
        }

        /// <summary>
        /// Throws if the database is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(HybridDatabase));
        }

        /// <summary>
        /// Disposes the hybrid database
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _lock.EnterWriteLock();
            try
            {
                _nativeDatabase?.Dispose();
                _managedDatabase?.Dispose();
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
    /// Represents the backend used for hybrid operations
    /// </summary>
    public enum HybridBackend
    {
        Managed,
        Native
    }
}