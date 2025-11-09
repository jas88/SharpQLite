using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Native;

/// <summary>
/// SharpQLite.Native - A thin, efficient binary compatibility layer for SQLite C API
///
/// This library provides P/Invoke wrappers for the SQLite C API with proper calling conventions,
/// string marshaling for UTF-8/UTF-16 encoding, and safe wrapper classes that expose
/// Memory<T>/Span<T> based APIs.
///
/// Key features:
/// - Exact binary compatibility with the original C SQLite library
/// - Efficient string marshaling with pooled memory allocation
/// - Safe wrapper classes with proper resource management
/// - Memory<T>/Span<T> based APIs for high-performance scenarios
/// - Comprehensive callback support with user data management
/// - RAII patterns for automatic cleanup
/// </summary>
public static class SharpQLiteNative
{
    /// <summary>
    /// Initializes the SharpQLite.Native library
    /// </summary>
    /// <remarks>
    /// This method can be called to initialize SQLite with custom configuration if needed.
    /// For most use cases, this is not required as SQLite auto-initializes on first use.
    /// </remarks>
    public static void Initialize()
    {
        // SQLite auto-initializes, but we can perform any setup here if needed
        // This is a placeholder for future initialization logic
    }

    /// <summary>
    /// Gets the SQLite library version
    /// </summary>
    public static string Version => SqliteDatabase.LibraryVersion;

    /// <summary>
    /// Gets the SQLite library version number
    /// </summary>
    public static int VersionNumber => SqliteDatabase.LibraryVersionNumber;

    /// <summary>
    /// Gets the SQLite source ID
    /// </summary>
    public static string SourceId => SqliteDatabase.SourceId;

    /// <summary>
    /// Gets whether SQLite was compiled with thread safety
    /// </summary>
    public static bool IsThreadSafe => SqliteDatabase.IsThreadSafe;

    /// <summary>
    /// Configures SQLite with the specified operation and arguments
    /// </summary>
    /// <param name="operation">Configuration operation</param>
    /// <param name="arguments">Configuration arguments</param>
    /// <returns>Result code</returns>
    /// <exception cref="SqliteException">Thrown if configuration fails</exception>
    public static int Configure(int operation, params object[] arguments)
    {
        // This would require varargs P/Invoke support which is complex
        // For now, throw NotImplementedException as a placeholder
        throw new NotImplementedException("SQLite configuration with variable arguments is not yet implemented");
    }

    /// <summary>
    /// Gets SQLite status information
    /// </summary>
    /// <param name="operation">Status operation</param>
    /// <param name="reset">Whether to reset the current value</param>
    /// <returns>Current and high-water mark values</returns>
    /// <exception cref="SqliteException">Thrown if status query fails</exception>
    public static (int current, int highWater) GetStatus(int operation, bool reset = false)
    {
        var result = SqliteApi.sqlite3_status(operation, out int current, out int highWater, reset ? 1 : 0);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, ResultCodes.GetResultCodeDescription(result));
        }
        return (current, highWater);
    }

    /// <summary>
    /// Gets SQLite status information with 64-bit values
    /// </summary>
    /// <param name="operation">Status operation</param>
    /// <param name="reset">Whether to reset the current value</param>
    /// <returns>Current and high-water mark values</returns>
    /// <exception cref="SqliteException">Thrown if status query fails</exception>
    public static (long current, long highWater) GetStatus64(int operation, bool reset = false)
    {
        var result = SqliteApi.sqlite3_status64(operation, out long current, out long highWater, reset ? 1 : 0);
        if (result != ResultCodes.SQLITE_OK)
        {
            throw new SqliteException(result, ResultCodes.GetResultCodeDescription(result));
        }
        return (current, highWater);
    }

    /// <summary>
    /// Releases memory used by SQLite
    /// </summary>
    /// <param name="bytesToFree">Number of bytes to free (0 for automatic)</param>
    /// <returns>Number of bytes actually freed</returns>
    public static int ReleaseMemory(int bytesToFree = 0)
    {
        return SqliteApi.sqlite3_release_memory(bytesToFree);
    }

    /// <summary>
    /// Gets the amount of memory currently used by SQLite
    /// </summary>
    /// <returns>Memory usage in bytes</returns>
    public static long GetMemoryUsed()
    {
        return SqliteApi.sqlite3_memory_used();
    }

    /// <summary>
    /// Gets the high-water mark for memory usage
    /// </summary>
    /// <param name="reset">Whether to reset the high-water mark</param>
    /// <returns>High-water mark in bytes</returns>
    public static long GetMemoryHighWater(bool reset = false)
    {
        return SqliteApi.sqlite3_memory_highwater(reset ? 1 : 0);
    }

    /// <summary>
    /// Enables or disables SQLite soft heap limit
    /// </summary>
    /// <param name="limit">Memory limit in bytes (0 to disable)</param>
    /// <returns>Previous limit</returns>
    public static long SetSoftHeapLimit(long limit)
    {
        return SqliteApi.sqlite3_soft_heap_limit64(limit);
    }

    /// <summary>
    /// Generates random bytes
    /// </summary>
    /// <param name="buffer">Buffer to fill with random data</param>
    /// <exception cref="ArgumentNullException">Thrown if buffer is null</exception>
    public static unsafe void GenerateRandomBytes(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return;
        }

        fixed (byte* ptr = buffer)
        {
            SqliteApi.sqlite3_randomness(buffer.Length, (IntPtr)ptr);
        }
    }

    /// <summary>
    /// Sleeps for the specified number of milliseconds
    /// </summary>
    /// <param name="milliseconds">Number of milliseconds to sleep</param>
    /// <returns>Actual milliseconds slept</returns>
    public static int Sleep(int milliseconds)
    {
        return SqliteApi.sqlite3_sleep(milliseconds);
    }

    /// <summary>
    /// Checks if a complete SQL statement has been provided
    /// </summary>
    /// <param name="sql">SQL string to check</param>
    /// <returns>True if the SQL is complete</returns>
    public static bool IsCompleteStatement(string sql)
    {
        if (string.IsNullOrEmpty(sql))
        {
            return false;
        }

        using var utf8Handle = new StringMarshaling.Utf8StringHandle(sql);
        return SqliteApi.sqlite3_complete(utf8Handle.Pointer) != 0;
    }

    /// <summary>
    /// Checks if a complete SQL statement has been provided (UTF-16)
    /// </summary>
    /// <param name="sql">SQL string to check (UTF-16)</param>
    /// <returns>True if the SQL is complete</returns>
    public static bool IsCompleteStatementUtf16(string sql)
    {
        if (string.IsNullOrEmpty(sql))
        {
            return false;
        }

        using var utf16Handle = new StringMarshaling.Utf16StringHandle(sql);
        return SqliteApi.sqlite3_complete16(utf16Handle.Pointer) != 0;
    }

    /// <summary>
    /// Gets a description for a SQLite result code
    /// </summary>
    /// <param name="resultCode">SQLite result code</param>
    /// <returns>Description string</returns>
    public static string GetResultCodeDescription(int resultCode)
    {
        return ResultCodes.GetResultCodeDescription(resultCode);
    }

    /// <summary>
    /// Gets the SQLite error message for a result code
    /// </summary>
    /// <param name="resultCode">SQLite result code</param>
    /// <returns>Error message</returns>
    public static string GetErrorMessage(int resultCode)
    {
        var ptr = SqliteApi.sqlite3_errstr(resultCode);
        return StringMarshaling.Utf8PtrToString(ptr) ?? "Unknown error";
    }

    /// <summary>
    /// Determines if a result code indicates success
    /// </summary>
    /// <param name="resultCode">SQLite result code</param>
    /// <returns>True if the result code indicates success</returns>
    public static bool IsSuccess(int resultCode)
    {
        return ResultCodes.IsSuccess(resultCode);
    }

    /// <summary>
    /// Determines if a result code indicates an error
    /// </summary>
    /// <param name="resultCode">SQLite result code</param>
    /// <returns>True if the result code indicates an error</returns>
    public static bool IsError(int resultCode)
    {
        return ResultCodes.IsError(resultCode);
    }

    /// <summary>
    /// Allocates memory using SQLite's memory allocator
    /// </summary>
    /// <param name="size">Number of bytes to allocate</param>
    /// <returns>Pointer to allocated memory, or IntPtr.Zero on failure</returns>
    public static IntPtr AllocateMemory(int size)
    {
        return SqliteApi.sqlite3_malloc(size);
    }

    /// <summary>
    /// Reallocates memory using SQLite's memory allocator
    /// </summary>
    /// <param name="ptr">Pointer to reallocate</param>
    /// <param name="size">New size in bytes</param>
    /// <returns>Pointer to reallocated memory, or IntPtr.Zero on failure</returns>
    public static IntPtr ReallocateMemory(IntPtr ptr, int size)
    {
        return SqliteApi.sqlite3_realloc(ptr, size);
    }

    /// <summary>
    /// Frees memory allocated with SQLite's memory allocator
    /// </summary>
    /// <param name="ptr">Pointer to free</param>
    public static void FreeMemory(IntPtr ptr)
    {
        SqliteApi.sqlite3_free(ptr);
    }

    /// <summary>
    /// Gets the size of a memory block allocated with SQLite's memory allocator
    /// </summary>
    /// <param name="ptr">Pointer to query</param>
    /// <returns>Size of the memory block</returns>
    public static ulong GetMemorySize(IntPtr ptr)
    {
        return SqliteApi.sqlite3_msize(ptr);
    }

    /// <summary>
    /// Gets the current memory usage statistics
    /// </summary>
    /// <returns>Memory usage information</returns>
    public static MemoryUsageStats GetMemoryUsageStats()
    {
        return new MemoryUsageStats
        {
            Used = GetMemoryUsed(),
            HighWater = GetMemoryHighWater(false),
            SoftHeapLimit = SetSoftHeapLimit(-1) // Get current limit without changing it
        };
    }
}

/// <summary>
/// Memory usage statistics for SQLite
/// </summary>
public class MemoryUsageStats
{
    /// <summary>
    /// Current memory usage in bytes
    /// </summary>
    public long Used { get; set; }

    /// <summary>
    /// High-water mark in bytes
    /// </summary>
    public long HighWater { get; set; }

    /// <summary>
    /// Soft heap limit in bytes
    /// </summary>
    public long SoftHeapLimit { get; set; }

    /// <summary>
    /// Gets memory usage as a formatted string
    /// </summary>
    /// <returns>Formatted memory usage string</returns>
    public override string ToString()
    {
        return $"Used: {FormatBytes(Used)}, High Water: {FormatBytes(HighWater)}, Limit: {FormatBytes(SoftHeapLimit)}";
    }

    private static string FormatBytes(long bytes)
    {
        const long KB = 1024;
        const long MB = KB * 1024;
        const long GB = MB * 1024;

        return bytes switch
        {
            >= GB => $"{bytes / (double)GB:F2} GB",
            >= MB => $"{bytes / (double)MB:F2} MB",
            >= KB => $"{bytes / (double)KB:F2} KB",
            _ => $"{bytes} B"
        };
    }
}

/// <summary>
/// Entry point for assembly-level initialization
/// </summary>
public static class AssemblyInitializer
{
    /// <summary>
    /// Called when the assembly is loaded
    /// </summary>
    static AssemblyInitializer()
    {
        // Initialize SharpQLite.Native if needed
        // SharpQLiteNative.Initialize();
    }
}