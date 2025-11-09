using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Native;

/// <summary>
/// Safe wrapper classes for SQLite objects with Memory<T>/Span<T> based APIs
/// </summary>
public sealed class SqliteDatabase : IDisposable
{
    private IntPtr _handle;
    private bool _disposed;

    public IntPtr Handle => _handle;

    public bool IsOpen => _handle != IntPtr.Zero;

    internal SqliteDatabase(IntPtr handle)
    {
        _handle = handle;
        _disposed = false;
    }

    /// <summary>
    /// Opens a SQLite database connection
    /// </summary>
    /// <param name="filename">Database file path</param>
    /// <param name="flags">Open flags</param>
    /// <param name="vfs">Virtual File System name (optional)</param>
    /// <returns>Database connection</returns>
    /// <exception cref="SqliteException">Thrown if opening fails</exception>
    public static SqliteDatabase Open(string filename, int flags = Constants.SQLITE_OPEN_READWRITE | Constants.SQLITE_OPEN_CREATE, string? vfs = null)
    {
        var result = SqliteApi.sqlite3_open_v2(filename, out IntPtr db, flags, vfs);
        if (result != ResultCodes.SQLITE_OK)
        {
            var error = StringMarshaling.Utf8PtrToString(SqliteApi.sqlite3_errmsg(db));
            if (db != IntPtr.Zero)
            {
                SqliteApi.sqlite3_close(db);
            }
            throw new SqliteException(result, error ?? "Unknown error");
        }

        return new SqliteDatabase(db);
    }

    /// <summary>
    /// Opens a SQLite database connection with UTF-16 filename
    /// </summary>
    /// <param name="filename">Database file path (UTF-16)</param>
    /// <returns>Database connection</returns>
    /// <exception cref="SqliteException">Thrown if opening fails</exception>
    public static SqliteDatabase OpenUtf16(string filename)
    {
        var result = SqliteApi.sqlite3_open16(filename, out IntPtr db);
        if (result != ResultCodes.SQLITE_OK)
        {
            var error = StringMarshaling.Utf16PtrToString(SqliteApi.sqlite3_errmsg16(db));
            if (db != IntPtr.Zero)
            {
                SqliteApi.sqlite3_close(db);
            }
            throw new SqliteException(result, error ?? "Unknown error");
        }

        return new SqliteDatabase(db);
    }

    /// <summary>
    /// Prepares a SQL statement
    /// </summary>
    /// <param name="sql">SQL statement</param>
    /// <param name="prepareFlags">Prepare flags</param>
    /// <returns>Prepared statement</returns>
    /// <exception cref="SqliteException">Thrown if preparation fails</exception>
    public SqliteStatement Prepare(string sql, uint prepareFlags = 0)
    {
        using var utf8Handle = new StringMarshaling.Utf8StringHandle(sql);

        IntPtr stmt;
        var result = prepareFlags != 0
            ? SqliteApi.sqlite3_prepare_v3(_handle, utf8Handle.Pointer, -1, prepareFlags, out stmt, out IntPtr _)
            : SqliteApi.sqlite3_prepare_v2(_handle, utf8Handle.Pointer, -1, out stmt, out IntPtr _);

        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, LastErrorMessage);
        }

        return new SqliteStatement(stmt, this);
    }

    /// <summary>
    /// Prepares a SQL statement with UTF-16 encoding
    /// </summary>
    /// <param name="sql">SQL statement (UTF-16)</param>
    /// <param name="prepareFlags">Prepare flags</param>
    /// <returns>Prepared statement</returns>
    /// <exception cref="SqliteException">Thrown if preparation fails</exception>
    public SqliteStatement PrepareUtf16(string sql, uint prepareFlags = 0)
    {
        using var utf16Handle = new StringMarshaling.Utf16StringHandle(sql);

        IntPtr stmt;
        var result = prepareFlags != 0
            ? SqliteApi.sqlite3_prepare16_v3(_handle, utf16Handle.Pointer, -1, prepareFlags, out stmt, out IntPtr _)
            : SqliteApi.sqlite3_prepare16_v2(_handle, utf16Handle.Pointer, -1, out stmt, out IntPtr _);

        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, LastErrorMessage);
        }

        return new SqliteStatement(stmt, this);
    }

    /// <summary>
    /// Executes a SQL statement that doesn't return data
    /// </summary>
    /// <param name="sql">SQL statement</param>
    /// <exception cref="SqliteException">Thrown if execution fails</exception>
    public void ExecuteNonQuery(string sql)
    {
        using var utf8Handle = new StringMarshaling.Utf8StringHandle(sql);
        var result = SqliteApi.sqlite3_exec(_handle, utf8Handle.Pointer, IntPtr.Zero, IntPtr.Zero, out IntPtr errmsg);

        if (result != ResultCodes.SQLITE_OK)
        {
            var error = StringMarshaling.Utf8PtrToString(errmsg);
            SqliteApi.sqlite3_free(errmsg);
            throw new SqliteException(result, error ?? LastErrorMessage);
        }
    }

    /// <summary>
    /// Executes a SQL query and returns the first row first column value
    /// </summary>
    /// <param name="sql">SQL query</param>
    /// <param name="defaultValue">Default value if no rows returned</param>
    /// <returns>Scalar value or default</returns>
    /// <exception cref="SqliteException">Thrown if execution fails</exception>
    public T ExecuteScalar<T>(string sql, T defaultValue = default!)
    {
        using var stmt = Prepare(sql);
        var result = stmt.Step();

        if (result == ResultCodes.SQLITE_ROW)
        {
            return stmt.GetValue<T>(0);
        }

        return defaultValue;
    }

    /// <summary>
    /// Gets the last error message
    /// </summary>
    public string LastErrorMessage => StringMarshaling.Utf8PtrToString(SqliteApi.sqlite3_errmsg(_handle)) ?? string.Empty;

    /// <summary>
    /// Gets the last error code
    /// </summary>
    public int LastErrorCode => SqliteApi.sqlite3_errcode(_handle);

    /// <summary>
    /// Gets the last extended error code
    /// </summary>
    public int LastExtendedErrorCode => SqliteApi.sqlite3_extended_errcode(_handle);

    /// <summary>
    /// Gets the number of changes in the most recent INSERT, UPDATE, or DELETE statement
    /// </summary>
    public int Changes => SqliteApi.sqlite3_changes(_handle);

    /// <summary>
    /// Gets the total number of changes since the database connection was opened
    /// </summary>
    public int TotalChanges => SqliteApi.sqlite3_total_changes(_handle);

    /// <summary>
    /// Gets the row ID of the most recent INSERT
    /// </summary>
    public long LastInsertRowId => SqliteApi.sqlite3_last_insert_rowid(_handle);

    /// <summary>
    /// Sets the last insert row ID
    /// </summary>
    /// <param name="rowId">Row ID to set</param>
    public void SetLastInsertRowId(long rowId) => SqliteApi.sqlite3_set_last_insert_rowid(_handle, rowId);

    /// <summary>
    /// Configures a busy timeout
    /// </summary>
    /// <param name="milliseconds">Timeout in milliseconds</param>
    /// <returns>Result code</returns>
    public int SetBusyTimeout(int milliseconds) => SqliteApi.sqlite3_busy_timeout(_handle, milliseconds);

    /// <summary>
    /// Enables or disables extended result codes
    /// </summary>
    /// <param name="enable">Whether to enable extended result codes</param>
    /// <returns>Result code</returns>
    public int EnableExtendedResultCodes(bool enable) => SqliteApi.sqlite3_extended_result_codes(_handle, enable ? 1 : 0);

    /// <summary>
    /// Sets a database connection configuration
    /// </summary>
    /// <param name="operation">Configuration operation</param>
    /// <param name="argument">Configuration argument</param>
    /// <returns>Result code</returns>
    public int DbConfig(int operation, int argument) => SqliteApi.sqlite3_db_config(_handle, operation, argument, out _);

    /// <summary>
    /// Sets a database limit
    /// </summary>
    /// <param name="limitId">Limit identifier</param>
    /// <param name="newValue">New limit value</param>
    /// <returns>Previous limit value</returns>
    public int SetLimit(int limitId, int newValue) => SqliteApi.sqlite3_limit(_handle, limitId, newValue);

    /// <summary>
    /// Gets database status information
    /// </summary>
    /// <param name="operation">Status operation</param>
    /// <param name="reset">Whether to reset the current value</param>
    /// <returns>Current and high-water mark values</returns>
    public (int current, int highWater) GetDbStatus(int operation, bool reset = false)
    {
        var result = SqliteApi.sqlite3_db_status(_handle, operation, out int current, out int highWater, reset ? 1 : 0);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, LastErrorMessage);
        }
        return (current, highWater);
    }

    /// <summary>
    /// Gets the SQLite library version
    /// </summary>
    public static string LibraryVersion => StringMarshaling.Utf8PtrToString(SqliteApi.sqlite3_libversion()) ?? string.Empty;

    /// <summary>
    /// Gets the SQLite library version number
    /// </summary>
    public static int LibraryVersionNumber => SqliteApi.sqlite3_libversion_number();

    /// <summary>
    /// Gets the SQLite source ID
    /// </summary>
    public static string SourceId => StringMarshaling.Utf8PtrToString(SqliteApi.sqlite3_sourceid()) ?? string.Empty;

    /// <summary>
    /// Gets whether SQLite was compiled with thread safety
    /// </summary>
    public static bool IsThreadSafe => SqliteApi.sqlite3_threadsafe() != 0;

    /// <summary>
    /// Resets the database connection state (clears any active statements)
    /// </summary>
    internal void Reset()
    {
        // This is a no-op for now, but could be extended to clean up
        // any connection-specific state if needed
    }

    private void Dispose(bool disposing)
    {
        if (!_disposed && _handle != IntPtr.Zero)
        {
            var result = SqliteApi.sqlite3_close_v2(_handle);
            if (result != ResultCodes.SQLITE_OK && disposing)
            {
                // Log warning but don't throw in Dispose
                System.Diagnostics.Debug.WriteLine($"Warning: sqlite3_close_v2 returned {result}");
            }
            _handle = IntPtr.Zero;
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    ~SqliteDatabase()
    {
        Dispose(false);
    }
}

public sealed class SqliteStatement : IDisposable
{
    private readonly IntPtr _handle;
    private readonly SqliteDatabase _database;
    private bool _disposed;
    private int _columnCount = -1;

    public IntPtr Handle => _handle;
    public SqliteDatabase Database => _database;

    internal SqliteStatement(IntPtr handle, SqliteDatabase database)
    {
        _handle = handle;
        _database = database;
        _disposed = false;
    }

    /// <summary>
    /// Executes one step of the prepared statement
    /// </summary>
    /// <returns>Result code (SQLITE_ROW, SQLITE_DONE, or error)</returns>
    /// <exception cref="SqliteException">Thrown if step fails</exception>
    public int Step()
    {
        var result = SqliteApi.sqlite3_step(_handle);
        if (result != ResultCodes.SQLITE_ROW && result != ResultCodes.SQLITE_DONE)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Resets the prepared statement for reuse
    /// </summary>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if reset fails</exception>
    public int Reset()
    {
        var result = SqliteApi.sqlite3_reset(_handle);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Gets the number of columns in the result set
    /// </summary>
    public int ColumnCount
    {
        get
        {
            if (_columnCount == -1)
            {
                _columnCount = SqliteApi.sqlite3_column_count(_handle);
            }
            return _columnCount;
        }
    }

    /// <summary>
    /// Gets the name of a column
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Column name</returns>
    public string GetColumnName(int index)
    {
        var ptr = SqliteApi.sqlite3_column_name(_handle, index);
        return StringMarshaling.Utf8PtrToString(ptr) ?? string.Empty;
    }

    /// <summary>
    /// Gets the declared type of a column
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Declared type</returns>
    public string GetColumnDeclType(int index)
    {
        var ptr = SqliteApi.sqlite3_column_decltype(_handle, index);
        return StringMarshaling.Utf8PtrToString(ptr) ?? string.Empty;
    }

    /// <summary>
    /// Gets the type of a column value
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Column type (SQLITE_INTEGER, SQLITE_FLOAT, SQLITE_TEXT, SQLITE_BLOB, or SQLITE_NULL)</returns>
    public int GetColumnType(int index) => SqliteApi.sqlite3_column_type(_handle, index);

    /// <summary>
    /// Gets a column value as a specific type
    /// </summary>
    /// <typeparam name="T">Target type</typeparam>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Column value</returns>
    public unsafe T GetValue<T>(int index)
    {
        var columnType = GetColumnType(index);

        if (columnType == Constants.SQLITE_NULL)
        {
            return default!;
        }

        if (typeof(T) == typeof(int))
        {
            return (T)(object)SqliteApi.sqlite3_column_int(_handle, index);
        }

        if (typeof(T) == typeof(long))
        {
            return (T)(object)SqliteApi.sqlite3_column_int64(_handle, index);
        }

        if (typeof(T) == typeof(double))
        {
            return (T)(object)SqliteApi.sqlite3_column_double(_handle, index);
        }

        if (typeof(T) == typeof(string))
        {
            var ptr = SqliteApi.sqlite3_column_text(_handle, index);
            var bytes = SqliteApi.sqlite3_column_bytes(_handle, index);
            if (ptr == IntPtr.Zero || bytes == 0)
            {
                return (T)(object)string.Empty;
            }
            var span = new ReadOnlySpan<byte>(ptr.ToPointer(), bytes);
            return (T)(object)StringMarshaling.Utf8ToString(span);
        }

        if (typeof(T) == typeof(byte[]))
        {
            var ptr = SqliteApi.sqlite3_column_blob(_handle, index);
            var bytes = SqliteApi.sqlite3_column_bytes(_handle, index);
            if (ptr == IntPtr.Zero || bytes == 0)
            {
                if (typeof(T) == typeof(byte[]))
                    return (T)(object)Array.Empty<byte>();
                return default!;
            }
            var result = new byte[bytes];
            unsafe
            {
                var source = new ReadOnlySpan<byte>(ptr.ToPointer(), bytes);
                source.CopyTo(result);
            }
            return (T)(object)result;
        }

        if (typeof(T) == typeof(ReadOnlySpan<byte>))
        {
            throw new NotSupportedException("ReadOnlySpan<byte> cannot be returned from GetValue<T> due to stack-only nature. Use GetSpan() method instead.");
        }

        if (typeof(T) == typeof(Memory<byte>))
        {
            var ptr = SqliteApi.sqlite3_column_blob(_handle, index);
            var bytes = SqliteApi.sqlite3_column_bytes(_handle, index);
            if (ptr == IntPtr.Zero || bytes == 0)
            {
                return (T)(object)Memory<byte>.Empty;
            }
            // Create a copy since we can't directly wrap native memory in Memory<T>
            var result = new byte[bytes];
            unsafe
            {
                var source = new ReadOnlySpan<byte>(ptr.ToPointer(), bytes);
                source.CopyTo(result);
            }
            return (T)(object)result;
        }

        throw new NotSupportedException($"Type {typeof(T)} is not supported for SQLite column values");
    }

    /// <summary>
    /// Gets a column value as a boolean
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Boolean value</returns>
    public bool GetBoolean(int index)
    {
        var value = SqliteApi.sqlite3_column_int(_handle, index);
        return value != 0;
    }

    /// <summary>
    /// Gets a column value as a DateTime
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>DateTime value</returns>
    public DateTime GetDateTime(int index)
    {
        var text = GetValue<string>(index);
        if (DateTime.TryParse(text, out var result))
        {
            return result;
        }
        return DateTime.MinValue;
    }

    /// <summary>
    /// Gets a column value as a GUID
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>GUID value</returns>
    public Guid GetGuid(int index)
    {
        var text = GetValue<string>(index);
        if (Guid.TryParse(text, out var result))
        {
            return result;
        }
        return Guid.Empty;
    }

    /// <summary>
    /// Gets a column value as a decimal
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Decimal value</returns>
    public decimal GetDecimal(int index)
    {
        var text = GetValue<string>(index);
        if (decimal.TryParse(text, out var result))
        {
            return result;
        }
        return 0m;
    }

    /// <summary>
    /// Gets a column value as a float
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Float value</returns>
    public float GetFloat(int index)
    {
        return (float)SqliteApi.sqlite3_column_double(_handle, index);
    }

    /// <summary>
    /// Gets a column value as a short
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Short value</returns>
    public short GetInt16(int index)
    {
        return (short)SqliteApi.sqlite3_column_int(_handle, index);
    }

    /// <summary>
    /// Gets a column value as a byte
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Byte value</returns>
    public byte GetByte(int index)
    {
        return (byte)SqliteApi.sqlite3_column_int(_handle, index);
    }

    /// <summary>
    /// Gets a column value as a signed byte
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Signed byte value</returns>
    public sbyte GetSByte(int index)
    {
        return (sbyte)SqliteApi.sqlite3_column_int(_handle, index);
    }

    /// <summary>
    /// Gets a column value as an unsigned integer
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Unsigned integer value</returns>
    public uint GetUInt32(int index)
    {
        return (uint)SqliteApi.sqlite3_column_int64(_handle, index);
    }

    /// <summary>
    /// Gets a column value as an unsigned long
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>Unsigned long value</returns>
    public ulong GetUInt64(int index)
    {
        return (ulong)SqliteApi.sqlite3_column_int64(_handle, index);
    }

    /// <summary>
    /// Gets a column value as a ReadOnlySpan<byte>
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>ReadOnlySpan of bytes</returns>
    public unsafe ReadOnlySpan<byte> GetSpan(int index)
    {
        var ptr = SqliteApi.sqlite3_column_blob(_handle, index);
        var bytes = SqliteApi.sqlite3_column_bytes(_handle, index);
        if (ptr == IntPtr.Zero || bytes == 0)
        {
            return ReadOnlySpan<byte>.Empty;
        }
        return new ReadOnlySpan<byte>(ptr.ToPointer(), bytes);
    }

    /// <summary>
    /// Checks if a column value is null
    /// </summary>
    /// <param name="index">Column index (0-based)</param>
    /// <returns>True if the value is null</returns>
    public bool IsNull(int index) => GetColumnType(index) == Constants.SQLITE_NULL;

    /// <summary>
    /// Binds a null value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindNull(int index)
    {
        var result = SqliteApi.sqlite3_bind_null(_handle, index);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Binds an integer value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">Integer value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindInt(int index, int value)
    {
        var result = SqliteApi.sqlite3_bind_int(_handle, index, value);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Binds a long integer value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">Long integer value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindInt64(int index, long value)
    {
        var result = SqliteApi.sqlite3_bind_int64(_handle, index, value);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Binds a double value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">Double value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindDouble(int index, double value)
    {
        var result = SqliteApi.sqlite3_bind_double(_handle, index, value);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Binds a string value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">String value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindText(int index, string value)
    {
        if (value == null)
        {
            return BindNull(index);
        }

        using var utf8Handle = new StringMarshaling.Utf8StringHandle(value);
        var result = SqliteApi.sqlite3_bind_text(_handle, index, utf8Handle.Pointer, -1, IntPtr.Zero);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Binds a byte array value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">Byte array value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public unsafe int BindBlob(int index, ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty)
        {
            return BindNull(index);
        }

        fixed (byte* ptr = value)
        {
            var result = SqliteApi.sqlite3_bind_blob(_handle, index, (IntPtr)ptr, value.Length, IntPtr.Zero);
            if (result != ResultCodes.SQLITE_OK)
            {
                throw new SqliteException(result, _database.LastErrorMessage);
            }
            return result;
        }
    }

    /// <summary>
    /// Binds a Memory<byte> value to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="value">Memory value</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindBlob(int index, Memory<byte> value)
    {
        return BindBlob(index, value.Span);
    }

    /// <summary>
    /// Binds a zero blob to a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <param name="length">Length of the zero blob</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if binding fails</exception>
    public int BindZeroBlob(int index, int length)
    {
        var result = SqliteApi.sqlite3_bind_zeroblob(_handle, index, length);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Gets the number of parameters in the prepared statement
    /// </summary>
    public int ParameterCount => SqliteApi.sqlite3_bind_parameter_count(_handle);

    /// <summary>
    /// Gets the name of a parameter
    /// </summary>
    /// <param name="index">Parameter index (1-based)</param>
    /// <returns>Parameter name</returns>
    public string GetParameterName(int index)
    {
        var ptr = SqliteApi.sqlite3_bind_parameter_name(_handle, index);
        return StringMarshaling.Utf8PtrToString(ptr) ?? string.Empty;
    }

    /// <summary>
    /// Gets the index of a named parameter
    /// </summary>
    /// <param name="name">Parameter name</param>
    /// <returns>Parameter index, or 0 if not found</returns>
    public int GetParameterIndex(string name)
    {
        using var utf8Handle = new StringMarshaling.Utf8StringHandle(name);
        return SqliteApi.sqlite3_bind_parameter_index(_handle, utf8Handle.Pointer);
    }

    /// <summary>
    /// Clears all parameter bindings
    /// </summary>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if clearing fails</exception>
    public int ClearBindings()
    {
        var result = SqliteApi.sqlite3_clear_bindings(_handle);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, _database.LastErrorMessage);
        }
        return result;
    }

    /// <summary>
    /// Gets the SQL text of the prepared statement
    /// </summary>
    public string Sql
    {
        get
        {
            var ptr = SqliteApi.sqlite3_sql(_handle);
            return StringMarshaling.Utf8PtrToString(ptr) ?? string.Empty;
        }
    }

    /// <summary>
    /// Gets the expanded SQL text of the prepared statement
    /// </summary>
    public string ExpandedSql
    {
        get
        {
            var ptr = SqliteApi.sqlite3_expanded_sql(_handle);
            if (ptr == IntPtr.Zero)
            {
                return string.Empty;
            }
            var result = StringMarshaling.Utf8PtrToString(ptr) ?? string.Empty;
            SqliteApi.sqlite3_free(ptr);
            return result;
        }
    }

    /// <summary>
    /// Gets whether the statement is busy (has an active result set)
    /// </summary>
    public bool IsBusy => SqliteApi.sqlite3_stmt_busy(_handle) != 0;

    /// <summary>
    /// Gets whether the statement is read-only
    /// </summary>
    public bool IsReadOnly => SqliteApi.sqlite3_stmt_readonly(_handle) != 0;

    /// <summary>
    /// Gets statement status information
    /// </summary>
    /// <param name="operation">Status operation</param>
    /// <param name="reset">Whether to reset the current value</param>
    /// <returns>Current value</returns>
    public int GetStmtStatus(int operation, bool reset = false)
    {
        return SqliteApi.sqlite3_stmt_status(_handle, operation, reset ? 1 : 0);
    }

    private void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            var result = SqliteApi.sqlite3_finalize(_handle);
            if (result != ResultCodes.SQLITE_OK && disposing)
            {
                // Log warning but don't throw in Dispose
                System.Diagnostics.Debug.WriteLine($"Warning: sqlite3_finalize returned {result}");
            }
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    ~SqliteStatement()
    {
        Dispose(false);
    }
}

/// <summary>
/// SQLite exception class
/// </summary>
public class SqliteException : Exception
{
    public int ResultCode { get; }

    public SqliteException(int resultCode, string message) : base(message)
    {
        ResultCode = resultCode;
    }

    public SqliteException(int resultCode) : this(resultCode, ResultCodes.GetResultCodeDescription(resultCode))
    {
    }
}