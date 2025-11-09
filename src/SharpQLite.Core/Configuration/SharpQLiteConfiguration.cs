namespace SharpQLite.Core.Configuration;

/// <summary>
/// Configuration options for SharpQLite library initialization.
/// </summary>
public sealed class SharpQLiteConfiguration
{
    /// <summary>
    /// Gets or sets the maximum number of database connections to maintain in the connection pool.
    /// Default is 100.
    /// </summary>
    public int MaxConnectionPoolSize { get; set; } = 100;

    /// <summary>
    /// Gets or sets the default timeout for database operations in seconds.
    /// Default is 30 seconds.
    /// </summary>
    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets whether to enable memory-mapped I/O for better performance.
    /// Default is true when supported.
    /// </summary>
    public bool EnableMemoryMappedIO { get; set; } = true;

    /// <summary>
    /// Gets or sets the default cache size in kilobytes.
    /// Default is 2000KB (2MB).
    /// </summary>
    public int DefaultCacheSizeKB { get; set; } = 2000;

    /// <summary>
    /// Gets or sets whether to enable Write-Ahead Logging (WAL) mode by default.
    /// Default is true for better concurrency.
    /// </summary>
    public bool EnableWALMode { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to enable foreign key constraints by default.
    /// Default is true for better data integrity.
    /// </summary>
    public bool EnableForeignKeys { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to enable query optimization.
    /// Default is true.
    /// </summary>
    public bool EnableQueryOptimization { get; set; } = true;

    /// <summary>
    /// Gets or sets the size of the memory allocator pool in bytes.
    /// Default is 64MB.
    /// </summary>
    public long MemoryPoolSize { get; set; } = 64 * 1024 * 1024;

    /// <summary>
    /// Gets or sets whether to enable performance counters for debugging.
    /// Default is false in release builds.
    /// </summary>
    public bool EnablePerformanceCounters { get; set; } =
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>
    /// Gets or sets custom logging action for library events.
    /// </summary>
    public Action<SharpQLiteLogLevel, string, Exception?>? LogAction { get; set; }

    /// <summary>
    /// Creates a default configuration instance.
    /// </summary>
    public static SharpQLiteConfiguration Default => new();

    /// <summary>
    /// Creates a configuration optimized for embedded applications with limited resources.
    /// </summary>
    public static SharpQLiteConfiguration Embedded => new()
    {
        MaxConnectionPoolSize = 5,
        DefaultTimeout = TimeSpan.FromSeconds(10),
        DefaultCacheSizeKB = 512,
        MemoryPoolSize = 8 * 1024 * 1024,
        EnablePerformanceCounters = false
    };

    /// <summary>
    /// Creates a configuration optimized for high-performance server applications.
    /// </summary>
    public static SharpQLiteConfiguration HighPerformance => new()
    {
        MaxConnectionPoolSize = 1000,
        DefaultTimeout = TimeSpan.FromMinutes(5),
        DefaultCacheSizeKB = 64000, // 64MB
        MemoryPoolSize = 512 * 1024 * 1024, // 512MB
        EnableMemoryMappedIO = true,
        EnableWALMode = true,
        EnableQueryOptimization = true
    };
}

/// <summary>
/// Log levels for SharpQLite logging.
/// </summary>
public enum SharpQLiteLogLevel
{
    /// <summary>
    /// Verbose debug information.
    /// </summary>
    Debug = 0,

    /// <summary>
    /// Informational messages.
    /// </summary>
    Info = 1,

    /// <summary>
    /// Warning messages.
    /// </summary>
    Warning = 2,

    /// <summary>
    /// Error messages.
    /// </summary>
    Error = 3,

    /// <summary>
    /// Critical error messages.
    /// </summary>
    Critical = 4
}