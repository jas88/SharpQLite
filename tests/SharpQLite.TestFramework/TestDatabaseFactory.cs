using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestFramework;

/// <summary>
/// Factory for creating and managing test databases with various configurations
/// </summary>
public class TestDatabaseFactory : IDisposable
{
    private readonly ILogger<TestDatabaseFactory> _logger;
    private readonly List<string> _tempFiles = new();
    private readonly Dictionary<string, DatabaseConfiguration> _configurations = new();

    public TestDatabaseFactory(ILogger<TestDatabaseFactory>? logger = null)
    {
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TestDatabaseFactory>.Instance;
    }

    /// <summary>
    /// Creates a temporary in-memory database
    /// </summary>
    public TestDatabase CreateInMemoryDatabase()
    {
        _logger.LogDebug("Creating in-memory test database");
        return new TestDatabase(":memory:", DatabaseConfiguration.InMemory, _logger);
    }

    /// <summary>
    /// Creates a temporary file-based database
    /// </summary>
    public TestDatabase CreateTempDatabase(string? name = null)
    {
        var tempPath = Path.GetTempPath();
        var dbName = name ?? $"testdb_{Guid.NewGuid():N}.db";
        var fullPath = Path.Combine(tempPath, dbName);

        _tempFiles.Add(fullPath);
        _logger.LogDebug("Creating temporary file database at {Path}", fullPath);

        return new TestDatabase(fullPath, DatabaseConfiguration.Default, _logger);
    }

    /// <summary>
    /// Creates a database with custom configuration
    /// </summary>
    public TestDatabase CreateDatabase(string path, DatabaseConfiguration configuration)
    {
        _logger.LogDebug("Creating database at {Path} with configuration", path);
        return new TestDatabase(path, configuration, _logger);
    }

    /// <summary>
    /// Creates a database from an existing SQLite file
    /// </summary>
    public TestDatabase CreateFromExistingFile(string filePath, DatabaseConfiguration? config = null)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Database file not found: {filePath}");

        var configuration = config ?? DatabaseConfiguration.Default;
        _logger.LogDebug("Creating database from existing file {Path}", filePath);

        return new TestDatabase(filePath, configuration, _logger);
    }

    /// <summary>
    /// Creates a database for compatibility testing with specific SQLite version
    /// </summary>
    public TestDatabase CreateCompatibilityDatabase(string version)
    {
        var config = GetCompatibilityConfiguration(version);
        var path = $":memory:";

        _logger.LogDebug("Creating compatibility database for SQLite version {Version}", version);
        return new TestDatabase(path, config, _logger);
    }

    /// <summary>
    /// Creates a database with WAL mode enabled
    /// </summary>
    public TestDatabase CreateWalDatabase(string? name = null)
    {
        var config = new DatabaseConfiguration
        {
            JournalMode = "WAL",
            Synchronous = "NORMAL",
            CacheSize = 2000,
            TempStore = "memory"
        };

        var tempPath = Path.GetTempPath();
        var dbName = name ?? $"waltestdb_{Guid.NewGuid():N}.db";
        var fullPath = Path.Combine(tempPath, dbName);

        _tempFiles.Add(fullPath);
        _logger.LogDebug("Creating WAL database at {Path}", fullPath);

        return new TestDatabase(fullPath, config, _logger);
    }

    /// <summary>
    /// Creates a database with memory constraints for testing
    /// </summary>
    public TestDatabase CreateMemoryConstrainedDatabase(int cacheSizeKB = 64, string? name = null)
    {
        var config = new DatabaseConfiguration
        {
            CacheSize = -cacheSizeKB, // Negative values specify KB
            MmapSize = 0, // Disable memory mapping
            Synchronous = "OFF",
            TempStore = "file" // Use file for temporary storage
        };

        var tempPath = Path.GetTempPath();
        var dbName = name ?? $"memconstrained_{Guid.NewGuid():N}.db";
        var fullPath = Path.Combine(tempPath, dbName);

        _tempFiles.Add(fullPath);
        _logger.LogDebug("Creating memory-constrained database at {Path} with cache {CacheSize}KB", fullPath, cacheSizeKB);

        return new TestDatabase(fullPath, config, _logger);
    }

    /// <summary>
    /// Creates a database for performance testing
    /// </summary>
    public TestDatabase CreatePerformanceDatabase(string? name = null)
    {
        var config = new DatabaseConfiguration
        {
            JournalMode = "WAL",
            Synchronous = "OFF",
            CacheSize = -64000, // 64MB cache
            MmapSize = 268435456, // 256GB memory map
            LockingMode = "NORMAL",
            TempStore = "memory"
        };

        var tempPath = Path.GetTempPath();
        var dbName = name ?? $"perftest_{Guid.NewGuid():N}.db";
        var fullPath = Path.Combine(tempPath, dbName);

        _tempFiles.Add(fullPath);
        _logger.LogDebug("Creating performance database at {Path}", fullPath);

        return new TestDatabase(fullPath, config, _logger);
    }

    private DatabaseConfiguration GetCompatibilityConfiguration(string version)
    {
        if (_configurations.TryGetValue(version, out var existingConfig))
            return existingConfig;

        var config = new DatabaseConfiguration
        {
            CompatibilityMode = true,
            SQLiteVersion = version,
            // Use conservative settings for compatibility
            JournalMode = "DELETE",
            Synchronous = "FULL",
            CacheSize = 2000,
            ForeignKeys = true
        };

        _configurations[version] = config;
        return config;
    }

    public void Dispose()
    {
        Cleanup();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Clean up all temporary files created by this factory
    /// </summary>
    public void Cleanup()
    {
        foreach (var tempFile in _tempFiles)
        {
            try
            {
                if (File.Exists(tempFile))
                {
                    // Also clean up WAL and SHM files
                    var walFile = tempFile + "-wal";
                    var shmFile = tempFile + "-shm";
                    var journalFile = tempFile + "-journal";

                    if (File.Exists(walFile))
                        File.Delete(walFile);
                    if (File.Exists(shmFile))
                        File.Delete(shmFile);
                    if (File.Exists(journalFile))
                        File.Delete(journalFile);

                    File.Delete(tempFile);
                    _logger.LogDebug("Cleaned up temporary database file {Path}", tempFile);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to clean up temporary database file {Path}", tempFile);
            }
        }

        _tempFiles.Clear();
    }
}

/// <summary>
/// Configuration for test databases
/// </summary>
public class DatabaseConfiguration
{
    public static readonly DatabaseConfiguration Default = new();
    public static readonly DatabaseConfiguration InMemory = new() { IsInMemory = true };

    public bool IsInMemory { get; set; }
    public string JournalMode { get; set; } = "DELETE";
    public string Synchronous { get; set; } = "NORMAL";
    public int CacheSize { get; set; } = 2000; // In pages, negative for KB
    public long MmapSize { get; set; } = 0; // 0 = disabled
    public string LockingMode { get; set; } = "NORMAL";
    public string TempStore { get; set; } = "default";
    public bool ForeignKeys { get; set; } = true;
    public bool CompatibilityMode { get; set; } = false;
    public string? SQLiteVersion { get; set; }
    public Dictionary<string, string> CustomPragmas { get; set; } = new();

    /// <summary>
    /// Gets all PRAGMA statements for this configuration
    /// </summary>
    public IEnumerable<string> GetPragmaStatements()
    {
        if (!IsInMemory)
        {
            yield return $"PRAGMA journal_mode = {JournalMode};";
            yield return $"PRAGMA synchronous = {Synchronous};";
            yield return $"PRAGMA cache_size = {CacheSize};";
            yield return $"PRAGMA locking_mode = {LockingMode};";
            yield return $"PRAGMA temp_store = {TempStore};";

            if (MmapSize > 0)
                yield return $"PRAGMA mmap_size = {MmapSize};";
        }

        yield return $"PRAGMA foreign_keys = {(ForeignKeys ? "ON" : "OFF")};";

        foreach (var pragma in CustomPragmas)
        {
            yield return $"PRAGMA {pragma.Key} = {pragma.Value};";
        }
    }
}