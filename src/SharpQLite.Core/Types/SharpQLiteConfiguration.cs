namespace SharpQLite.Core.Types;

/// <summary>
/// Configuration options for SharpQLite library initialization.
/// </summary>
public sealed class SharpQLiteConfiguration
{
    /// <summary>
    /// Gets or sets the default page size for databases.
    /// Default is 4096 bytes.
    /// </summary>
    public int DefaultPageSize { get; set; } = 4096;

    /// <summary>
    /// Gets or sets the default cache size in pages.
    /// Default is 2000 pages.
    /// </summary>
    public int DefaultCacheSize { get; set; } = 2000;

    /// <summary>
    /// Gets or sets the default journal mode.
    /// Default is DELETE.
    /// </summary>
    public JournalMode DefaultJournalMode { get; set; } = JournalMode.Delete;

    /// <summary>
    /// Gets or sets whether synchronous writes are enabled by default.
    /// Default is true.
    /// </summary>
    public bool DefaultSynchronous { get; set; } = true;

    /// <summary>
    /// Gets or sets the default auto-vacuum mode.
    /// Default is None.
    /// </summary>
    public AutoVacuumMode DefaultAutoVacuum { get; set; } = AutoVacuumMode.None;

    /// <summary>
    /// Gets or sets whether to enable memory-mapped I/O.
    /// Default is false.
    /// </summary>
    public bool EnableMemoryMapping { get; set; } = false;

    /// <summary>
    /// Gets or sets whether to enable hardware acceleration.
    /// Default is true on supported platforms.
    /// </summary>
    public bool EnableHardwareAcceleration { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum number of threads for parallel operations.
    /// Default is Environment.ProcessorCount.
    /// </summary>
    public int MaxParallelThreads { get; set; } = Environment.ProcessorCount;

    /// <summary>
    /// Gets or sets whether to enable query optimization.
    /// Default is true.
    /// </summary>
    public bool EnableQueryOptimization { get; set; } = true;

    /// <summary>
    /// Gets or sets the timeout for database operations in milliseconds.
    /// Default is 30000 (30 seconds).
    /// </summary>
    public int DefaultTimeoutMs { get; set; } = 30000;

    /// <summary>
    /// Gets or sets whether to enable performance counters.
    /// Default is false in release builds.
    /// </summary>
    public bool EnablePerformanceCounters { get; set; } =
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>
    /// Gets or sets the maximum memory usage for the database engine in bytes.
    /// Default is 1GB.
    /// </summary>
    public long MaxMemoryUsage { get; set; } = 1024 * 1024 * 1024; // 1GB

    /// <summary>
    /// Gets or sets whether to enable temporal databases for testing.
    /// Default is false.
    /// </summary>
    public bool EnableTemporalDatabases { get; set; } = false;

    /// <summary>
    /// Gets or sets custom temporary directory for temporary files.
    /// Default is system temp directory.
    /// </summary>
    public string? TempDirectory { get; set; } = Path.GetTempPath();

    /// <summary>
    /// Creates a default configuration instance.
    /// </summary>
    /// <returns>A new SharpQLiteConfiguration with default settings.</returns>
    public static SharpQLiteConfiguration Default => new();

    /// <summary>
    /// Creates a configuration optimized for in-memory databases.
    /// </summary>
    /// <returns>A new SharpQLiteConfiguration optimized for in-memory usage.</returns>
    public static SharpQLiteConfiguration InMemory => new()
    {
        DefaultCacheSize = 1000,
        DefaultJournalMode = JournalMode.Memory,
        DefaultSynchronous = false,
        EnableMemoryMapping = true,
        DefaultTimeoutMs = 5000
    };

    /// <summary>
    /// Creates a configuration optimized for high-performance scenarios.
    /// </summary>
    /// <returns>A new SharpQLiteConfiguration optimized for performance.</returns>
    public static SharpQLiteConfiguration HighPerformance => new()
    {
        DefaultPageSize = 8192,
        DefaultCacheSize = 10000,
        DefaultJournalMode = JournalMode.WAL,
        DefaultSynchronous = false,
        EnableMemoryMapping = true,
        EnableHardwareAcceleration = true,
        MaxParallelThreads = Environment.ProcessorCount * 2,
        EnableQueryOptimization = true,
        DefaultTimeoutMs = 60000,
        MaxMemoryUsage = 4L * 1024 * 1024 * 1024 // 4GB
    };

    /// <summary>
    /// Creates a configuration optimized for embedded/mobile scenarios.
    /// </summary>
    /// <returns>A new SharpQLiteConfiguration optimized for embedded usage.</returns>
    public static SharpQLiteConfiguration Embedded => new()
    {
        DefaultPageSize = 1024,
        DefaultCacheSize = 100,
        DefaultJournalMode = JournalMode.Delete,
        DefaultSynchronous = true,
        EnableHardwareAcceleration = false,
        MaxParallelThreads = 1,
        EnableQueryOptimization = false,
        DefaultTimeoutMs = 10000,
        MaxMemoryUsage = 64 * 1024 * 1024 // 64MB
    };

    /// <summary>
    /// Validates the configuration settings.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when any setting is invalid.</exception>
    public void Validate()
    {
        if (DefaultPageSize < 512 || DefaultPageSize > 65536 || (DefaultPageSize & (DefaultPageSize - 1)) != 0)
            throw new ArgumentException("Page size must be a power of 2 between 512 and 65536 bytes", nameof(DefaultPageSize));

        if (DefaultCacheSize <= 0)
            throw new ArgumentException("Cache size must be positive", nameof(DefaultCacheSize));

        if (MaxParallelThreads <= 0)
            throw new ArgumentException("Max parallel threads must be positive", nameof(MaxParallelThreads));

        if (DefaultTimeoutMs <= 0)
            throw new ArgumentException("Default timeout must be positive", nameof(DefaultTimeoutMs));

        if (MaxMemoryUsage <= 0)
            throw new ArgumentException("Max memory usage must be positive", nameof(MaxMemoryUsage));

        if (TempDirectory != null && !Directory.Exists(TempDirectory))
            throw new ArgumentException("Temp directory does not exist", nameof(TempDirectory));
    }

    /// <summary>
    /// Creates a copy of this configuration.
    /// </summary>
    /// <returns>A new SharpQLiteConfiguration with the same settings.</returns>
    public SharpQLiteConfiguration Clone()
    {
        return new SharpQLiteConfiguration
        {
            DefaultPageSize = DefaultPageSize,
            DefaultCacheSize = DefaultCacheSize,
            DefaultJournalMode = DefaultJournalMode,
            DefaultSynchronous = DefaultSynchronous,
            DefaultAutoVacuum = DefaultAutoVacuum,
            EnableMemoryMapping = EnableMemoryMapping,
            EnableHardwareAcceleration = EnableHardwareAcceleration,
            MaxParallelThreads = MaxParallelThreads,
            EnableQueryOptimization = EnableQueryOptimization,
            DefaultTimeoutMs = DefaultTimeoutMs,
            EnablePerformanceCounters = EnablePerformanceCounters,
            MaxMemoryUsage = MaxMemoryUsage,
            EnableTemporalDatabases = EnableTemporalDatabases,
            TempDirectory = TempDirectory
        };
    }
}