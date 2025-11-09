using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

namespace SharpQLite.Native;

/// <summary>
/// Resource management utilities for SQLite operations
/// </summary>
internal static class ResourceManager
{
    /// <summary>
    /// Provides a safe way to execute operations with rented array buffers
    /// </summary>
    /// <typeparam name="T">Array element type</typeparam>
    /// <param name="minimumLength">Minimum array length</param>
    /// <param name="pool">Array pool to rent from</param>
    /// <param name="operation">Operation to execute</param>
    public static void WithRentedArray<T>(int minimumLength, ArrayPool<T>? pool, Action<T[]> operation)
    {
        var arrayPool = pool ?? ArrayPool<T>.Shared;
        var buffer = arrayPool.Rent(minimumLength);
        try
        {
            operation(buffer);
        }
        finally
        {
            arrayPool.Return(buffer);
        }
    }

    /// <summary>
    /// Provides a safe way to execute operations with rented array buffers and return a result
    /// </summary>
    /// <typeparam name="T">Array element type</typeparam>
    /// <typeparam name="TResult">Return type</typeparam>
    /// <param name="minimumLength">Minimum array length</param>
    /// <param name="pool">Array pool to rent from</param>
    /// <param name="operation">Operation to execute</param>
    /// <returns>Operation result</returns>
    public static TResult WithRentedArray<T, TResult>(int minimumLength, ArrayPool<T>? pool, Func<T[], TResult> operation)
    {
        var arrayPool = pool ?? ArrayPool<T>.Shared;
        var buffer = arrayPool.Rent(minimumLength);
        try
        {
            return operation(buffer);
        }
        finally
        {
            arrayPool.Return(buffer);
        }
    }

    /// <summary>
    /// Provides a safe way to execute operations with rented memory
    /// </summary>
    /// <param name="size">Memory size in bytes</param>
    /// <param name="operation">Operation to execute</param>
    public static void WithAllocatedMemory(int size, Action<IntPtr> operation)
    {
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            operation(ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Provides a safe way to execute operations with rented memory and return a result
    /// </summary>
    /// <typeparam name="TResult">Return type</typeparam>
    /// <param name="size">Memory size in bytes</param>
    /// <param name="operation">Operation to execute</param>
    /// <returns>Operation result</returns>
    public static TResult WithAllocatedMemory<TResult>(int size, Func<IntPtr, TResult> operation)
    {
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            return operation(ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Provides a safe way to execute operations with SQLite allocated memory
    /// </summary>
    /// <param name="size">Memory size in bytes</param>
    /// <param name="operation">Operation to execute</param>
    public static void WithSqliteMemory(int size, Action<IntPtr> operation)
    {
        var ptr = SqliteApi.sqlite3_malloc(size);
        if (ptr == IntPtr.Zero)
        {
            throw new OutOfMemoryException($"Failed to allocate {size} bytes from SQLite memory pool");
        }

        try
        {
            operation(ptr);
        }
        finally
        {
            SqliteApi.sqlite3_free(ptr);
        }
    }

    /// <summary>
    /// Provides a safe way to execute operations with SQLite allocated memory and return a result
    /// </summary>
    /// <typeparam name="TResult">Return type</typeparam>
    /// <param name="size">Memory size in bytes</param>
    /// <param name="operation">Operation to execute</param>
    /// <returns>Operation result</returns>
    public static TResult WithSqliteMemory<TResult>(int size, Func<IntPtr, TResult> operation)
    {
        var ptr = SqliteApi.sqlite3_malloc(size);
        if (ptr == IntPtr.Zero)
        {
            throw new OutOfMemoryException($"Failed to allocate {size} bytes from SQLite memory pool");
        }

        try
        {
            return operation(ptr);
        }
        finally
        {
            SqliteApi.sqlite3_free(ptr);
        }
    }

    /// <summary>
    /// Thread-safe resource holder for SQLite objects
    /// </summary>
    /// <typeparam name="T">Resource type</typeparam>
    public sealed class SafeResourceHolder<T> : IDisposable where T : class
    {
        private T? _resource;
        private readonly object _lock = new();
        private volatile bool _disposed;

        public T Resource
        {
            get
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(SafeResourceHolder<T>));
                }

                lock (_lock)
                {
                    return _resource ?? throw new InvalidOperationException("Resource is null");
                }
            }
        }

        public bool HasResource
        {
            get
            {
                if (_disposed)
                {
                    return false;
                }

                lock (_lock)
                {
                    return _resource != null;
                }
            }
        }

        public SafeResourceHolder(T resource)
        {
            _resource = resource ?? throw new ArgumentNullException(nameof(resource));
            _disposed = false;
        }

        public T? Release()
        {
            lock (_lock)
            {
                var resource = _resource;
                _resource = null;
                return resource;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                if (_resource is IDisposable disposable)
                {
                    disposable.Dispose();
                }

                _resource = null;
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite allocated strings
    /// </summary>
    public readonly struct SqliteStringHandle : IDisposable
    {
        private readonly IntPtr _ptr;

        public SqliteStringHandle(IntPtr ptr)
        {
            _ptr = ptr;
        }

        public IntPtr Pointer => _ptr;

        public ReadOnlySpan<byte> AsSpan()
        {
            if (_ptr == IntPtr.Zero)
            {
                return ReadOnlySpan<byte>.Empty;
            }

            unsafe
            {
                int length = 0;
                byte* p = (byte*)_ptr;
                while (p[length] != 0)
                {
                    length++;
                }
                return new ReadOnlySpan<byte>(p, length);
            }
        }

        public string AsString()
        {
            return StringMarshaling.Utf8PtrToString(_ptr) ?? string.Empty;
        }

        public void Dispose()
        {
            SqliteApi.sqlite3_free(_ptr);
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite allocated error messages
    /// </summary>
    public readonly struct ErrorMessageHandle : IDisposable
    {
        private readonly IntPtr _ptr;

        public ErrorMessageHandle(IntPtr ptr)
        {
            _ptr = ptr;
        }

        public IntPtr Pointer => _ptr;

        public string? Message => StringMarshaling.Utf8PtrToString(_ptr);

        public void Dispose()
        {
            SqliteApi.sqlite3_free(_ptr);
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite allocated table results
    /// </summary>
    public sealed class TableResultHandle : IDisposable
    {
        private IntPtr _result;
        private int _rowCount;
        private int _columnCount;
        private bool _disposed;

        public int RowCount => _rowCount;
        public int ColumnCount => _columnCount;

        internal TableResultHandle(IntPtr result, int rowCount, int columnCount)
        {
            _result = result;
            _rowCount = rowCount;
            _columnCount = columnCount;
            _disposed = false;
        }

        public string? GetValue(int row, int column)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(TableResultHandle));
            }

            if (row < 0 || row >= _rowCount || column < 0 || column >= _columnCount)
            {
                return null;
            }

            var index = row * _columnCount + column;
            var ptr = Marshal.ReadIntPtr(_result, index * IntPtr.Size);
            return StringMarshaling.Utf8PtrToString(ptr);
        }

        public string? GetColumnName(int column)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(TableResultHandle));
            }

            if (column < 0 || column >= _columnCount)
            {
                return null;
            }

            var ptr = Marshal.ReadIntPtr(_result, (_rowCount + column) * IntPtr.Size);
            return StringMarshaling.Utf8PtrToString(ptr);
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                SqliteApi.sqlite3_free_table(_result);
                _result = IntPtr.Zero;
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite backup operations
    /// </summary>
    public sealed class BackupHandle : IDisposable
    {
        private IntPtr _handle;
        private bool _disposed;

        public IntPtr Handle => _handle;
        public bool IsDisposed => _disposed;

        internal BackupHandle(IntPtr handle)
        {
            _handle = handle;
            _disposed = false;
        }

        public int Step(int pages)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BackupHandle));
            }

            return SqliteApi.sqlite3_backup_step(_handle, pages);
        }

        public int RemainingPages()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BackupHandle));
            }

            return SqliteApi.sqlite3_backup_remaining(_handle);
        }

        public int PageCount()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BackupHandle));
            }

            return SqliteApi.sqlite3_backup_pagecount(_handle);
        }

        public int Finish()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BackupHandle));
            }

            var result = SqliteApi.sqlite3_backup_finish(_handle);
            _handle = IntPtr.Zero;
            _disposed = true;
            return result;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                Finish();
            }
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite blob operations
    /// </summary>
    public sealed class BlobHandle : IDisposable
    {
        private IntPtr _handle;
        private bool _disposed;
        private readonly int _blobSize;

        public IntPtr Handle => _handle;
        public int Size => _blobSize;
        public bool IsDisposed => _disposed;

        internal BlobHandle(IntPtr handle, int blobSize)
        {
            _handle = handle;
            _blobSize = blobSize;
            _disposed = false;
        }

        public unsafe int Read(Span<byte> buffer, int offset)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BlobHandle));
            }

            if (offset < 0 || offset >= _blobSize)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            var maxRead = Math.Min(buffer.Length, _blobSize - offset);
            if (maxRead == 0)
            {
                return 0;
            }

            int result;
            if (buffer.Length == maxRead)
            {
                // Direct read into the buffer
                fixed (byte* ptr = buffer)
                {
                    result = SqliteApi.sqlite3_blob_read(_handle, (IntPtr)ptr, maxRead, offset);
                }
            }
            else
            {
                // Read into a temporary buffer
                var tempBuffer = new byte[maxRead];
                fixed (byte* ptr = tempBuffer)
                {
                    result = SqliteApi.sqlite3_blob_read(_handle, (IntPtr)ptr, maxRead, offset);
                }
                if (result == ResultCodes.SQLITE_OK)
                {
                    tempBuffer.AsSpan().CopyTo(buffer);
                }
            }

            return result == ResultCodes.SQLITE_OK ? maxRead : 0;
        }

        public unsafe int Write(ReadOnlySpan<byte> buffer, int offset)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BlobHandle));
            }

            if (offset < 0 || offset >= _blobSize)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            var maxWrite = Math.Min(buffer.Length, _blobSize - offset);
            if (maxWrite == 0)
            {
                return 0;
            }

            int result;
            if (buffer.Length == maxWrite)
            {
                // Direct write from the buffer
                fixed (byte* ptr = buffer)
                {
                    result = SqliteApi.sqlite3_blob_write(_handle, (IntPtr)ptr, maxWrite, offset);
                }
            }
            else
            {
                // Write from a temporary buffer
                var tempBuffer = new byte[maxWrite];
                buffer.Slice(0, maxWrite).CopyTo(tempBuffer);
                fixed (byte* ptr = tempBuffer)
                {
                    result = SqliteApi.sqlite3_blob_write(_handle, (IntPtr)ptr, maxWrite, offset);
                }
            }

            return result == ResultCodes.SQLITE_OK ? maxWrite : 0;
        }

        public int Reopen(long rowId)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BlobHandle));
            }

            return SqliteApi.sqlite3_blob_reopen(_handle, rowId);
        }

        public int Bytes()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BlobHandle));
            }

            return SqliteApi.sqlite3_blob_bytes(_handle);
        }

        public int Close()
        {
            if (_disposed)
            {
                return ResultCodes.SQLITE_OK;
            }

            var result = SqliteApi.sqlite3_blob_close(_handle);
            _handle = IntPtr.Zero;
            _disposed = true;
            return result;
        }

        public void Dispose()
        {
            Close();
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite mutex operations
    /// </summary>
    public readonly struct MutexHandle : IDisposable
    {
        private readonly IntPtr _mutex;

        public MutexHandle(IntPtr mutex)
        {
            _mutex = mutex;
            if (_mutex != IntPtr.Zero)
            {
                SqliteApi.sqlite3_mutex_enter(_mutex);
            }
        }

        public void Dispose()
        {
            if (_mutex != IntPtr.Zero)
            {
                SqliteApi.sqlite3_mutex_leave(_mutex);
            }
        }
    }

    /// <summary>
    /// RAII wrapper for SQLite temporary memory allocations
    /// </summary>
    public readonly struct TempMemory : IDisposable
    {
        private readonly IntPtr _ptr;

        public TempMemory(int size)
        {
            _ptr = size > 0 ? SqliteApi.sqlite3_malloc(size) : IntPtr.Zero;
        }

        public IntPtr Pointer => _ptr;

        public Span<byte> AsSpan()
        {
            if (_ptr == IntPtr.Zero)
            {
                return Span<byte>.Empty;
            }

            unsafe
            {
                return new Span<byte>(_ptr.ToPointer(), int.MaxValue); // Caller must ensure correct size
            }
        }

        public void Dispose()
        {
            SqliteApi.sqlite3_free(_ptr);
        }
    }

    /// <summary>
    /// Resource pool for SQLite connections
    /// </summary>
    public sealed class ConnectionPool : IDisposable
    {
        private readonly ConcurrentQueue<SqliteDatabase> _connections = new();
        private readonly string _connectionString;
        private readonly int _maxConnections;
        private volatile bool _disposed;

        public int AvailableConnections => _connections.Count;
        public int MaxConnections => _maxConnections;

        public ConnectionPool(string connectionString, int maxConnections = 10)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _maxConnections = Math.Max(1, maxConnections);
        }

        public SqliteDatabase GetConnection()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ConnectionPool));
            }

            if (_connections.TryDequeue(out var connection))
            {
                return connection;
            }

            return SqliteDatabase.Open(_connectionString);
        }

        public void ReturnConnection(SqliteDatabase connection)
        {
            if (_disposed || connection == null)
            {
                connection?.Dispose();
                return;
            }

            if (_connections.Count < _maxConnections && connection.IsOpen)
            {
                // Reset connection state if needed
                try
                {
                    connection.Reset();
                    _connections.Enqueue(connection);
                }
                catch
                {
                    // If reset fails, don't return to pool
                    connection.Dispose();
                }
            }
            else
            {
                connection.Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            while (_connections.TryDequeue(out var connection))
            {
                connection.Dispose();
            }

            _disposed = true;
        }
    }
}