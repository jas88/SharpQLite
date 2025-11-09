using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestFramework;

/// <summary>
/// Wrapper around a test database connection with additional testing utilities
/// </summary>
public class TestDatabase : IDisposable
{
    private readonly string _connectionString;
    private readonly DatabaseConfiguration _configuration;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private bool _disposed;

    public TestDatabase(string connectionString, DatabaseConfiguration configuration, ILogger logger)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        ConnectionString = connectionString;
        Configuration = configuration;

        // Initialize synchronously for constructor
        InitializeAsync().GetAwaiter().GetResult();
    }

    public string ConnectionString { get; }
    public DatabaseConfiguration Configuration { get; }
    public bool IsInMemory => ConnectionString == ":memory:";

    /// <summary>
    /// Apply database configuration pragmas
    /// </summary>
    private async Task InitializeAsync()
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();

        foreach (var pragma in Configuration.GetPragmaStatements())
        {
            await connection.ExecuteAsync(pragma);
            _logger.LogTrace("Applied pragma: {Pragma}", pragma);
        }
    }

    /// <summary>
    /// Creates a new database connection
    /// </summary>
    public IDatabaseConnection CreateConnection()
    {
        // This would be implemented by the actual SharpQLite library
        // For now, we'll use a mock interface
        return new MockDatabaseConnection(ConnectionString, _logger);
    }

    /// <summary>
    /// Execute a SQL script from file
    /// </summary>
    public async Task ExecuteScriptAsync(string scriptPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(scriptPath))
            throw new FileNotFoundException($"SQL script not found: {scriptPath}");

        var script = await File.ReadAllTextAsync(scriptPath, cancellationToken);
        await ExecuteSqlAsync(script, cancellationToken);
    }

    /// <summary>
    /// Execute SQL commands
    /// </summary>
    public async Task ExecuteSqlAsync(string sql, CancellationToken cancellationToken = default)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await connection.ExecuteAsync(sql, cancellationToken);
            _logger.LogTrace("Executed SQL: {Sql}", sql);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Execute a query and return results
    /// </summary>
    public async Task<IEnumerable<IDataRow>> QueryAsync(string sql, CancellationToken cancellationToken = default)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var results = await connection.QueryAsync(sql, cancellationToken);
            _logger.LogTrace("Executed query: {Sql}", sql);
            return results;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Get database size information
    /// </summary>
    public DatabaseSizeInfo GetSizeInfo()
    {
        if (IsInMemory)
            return new DatabaseSizeInfo { IsInMemory = true };

        if (!File.Exists(ConnectionString))
            return new DatabaseSizeInfo { IsInMemory = false };

        var fileInfo = new FileInfo(ConnectionString);
        var sizeInfo = new DatabaseSizeInfo
        {
            IsInMemory = false,
            DatabaseSizeBytes = fileInfo.Length,
            DatabasePath = ConnectionString
        };

        // Check for WAL and SHM files
        var walFile = ConnectionString + "-wal";
        var shmFile = ConnectionString + "-shm";
        var journalFile = ConnectionString + "-journal";

        if (File.Exists(walFile))
        {
            sizeInfo.WalSizeBytes = new FileInfo(walFile).Length;
        }

        if (File.Exists(shmFile))
        {
            sizeInfo.ShmSizeBytes = new FileInfo(shmFile).Length;
        }

        if (File.Exists(journalFile))
        {
            sizeInfo.JournalSizeBytes = new FileInfo(journalFile).Length;
        }

        return sizeInfo;
    }

    /// <summary>
    /// Get database pragma values
    /// </summary>
    public async Task<Dictionary<string, object>> GetPragmaValuesAsync()
    {
        var pragmas = new[]
        {
            "journal_mode", "synchronous", "cache_size", "locking_mode",
            "temp_store", "foreign_keys", "mmap_size", "page_size",
            "auto_vacuum", "busy_timeout", "recursive_triggers"
        };

        var result = new Dictionary<string, object>();

        foreach (var pragma in pragmas)
        {
            try
            {
                var pragmaResult = await QueryAsync($"PRAGMA {pragma}");
                foreach (var row in pragmaResult)
                {
                    result[pragma] = row[0];
                    break; // Pragmas typically return single value
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get pragma value for {Pragma}", pragma);
                result[pragma] = "ERROR";
            }
        }

        return result;
    }

    /// <summary>
    /// Vacuum the database
    /// </summary>
    public async Task VacuumAsync(CancellationToken cancellationToken = default)
    {
        if (IsInMemory)
        {
            _logger.LogDebug("Skipping VACUUM on in-memory database");
            return;
        }

        await ExecuteSqlAsync("VACUUM", cancellationToken);
        _logger.LogInformation("Database vacuumed");
    }

    /// <summary>
    /// Analyze the database
    /// </summary>
    public async Task AnalyzeAsync(CancellationToken cancellationToken = default)
    {
        await ExecuteSqlAsync("ANALYZE", cancellationToken);
        _logger.LogInformation("Database analyzed");
    }

    /// <summary>
    /// Check database integrity
    /// </summary>
    public async Task<bool> CheckIntegrityAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var results = await QueryAsync("PRAGMA integrity_check", cancellationToken);
            foreach (var row in results)
            {
                var result = row[0]?.ToString();
                if (result != "ok")
                {
                    _logger.LogError("Database integrity check failed: {Result}", result);
                    return false;
                }
            }
            _logger.LogInformation("Database integrity check passed");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database integrity check failed with exception");
            return false;
        }
    }

    /// <summary>
    /// Backup database to another file
    /// </summary>
    public async Task BackupAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        if (IsInMemory)
        {
            _logger.LogWarning("Cannot backup in-memory database");
            return;
        }

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            // This would use SQLite's backup API
            // For now, we'll copy the file directly
            File.Copy(ConnectionString, destinationPath, true);
            _logger.LogInformation("Database backed up to {Path}", destinationPath);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Get database statistics
    /// </summary>
    public async Task<DatabaseStats> GetStatsAsync()
    {
        var stats = new DatabaseStats();

        try
        {
            // Get page count
            var pageCountResult = await QueryAsync("PRAGMA page_count");
            foreach (var row in pageCountResult)
            {
                stats.PageCount = Convert.ToInt32(row[0]);
                break;
            }

            // Get page size
            var pageSizeResult = await QueryAsync("PRAGMA page_size");
            foreach (var row in pageSizeResult)
            {
                stats.PageSize = Convert.ToInt32(row[0]);
                break;
            }

            // Calculate size
            stats.EstimatedSizeBytes = stats.PageCount * stats.PageSize;

            // Get table count
            var tableResult = await QueryAsync("SELECT COUNT(*) FROM sqlite_master WHERE type='table'");
            foreach (var row in tableResult)
            {
                stats.TableCount = Convert.ToInt32(row[0]);
                break;
            }

            // Get index count
            var indexResult = await QueryAsync("SELECT COUNT(*) FROM sqlite_master WHERE type='index'");
            foreach (var row in indexResult)
            {
                stats.IndexCount = Convert.ToInt32(row[0]);
                break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get database statistics");
        }

        return stats;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _semaphore?.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// Information about database file sizes
/// </summary>
public class DatabaseSizeInfo
{
    public bool IsInMemory { get; set; }
    public string? DatabasePath { get; set; }
    public long DatabaseSizeBytes { get; set; }
    public long WalSizeBytes { get; set; }
    public long ShmSizeBytes { get; set; }
    public long JournalSizeBytes { get; set; }

    public long TotalSizeBytes => DatabaseSizeBytes + WalSizeBytes + ShmSizeBytes + JournalSizeBytes;

    public string GetFormattedSize()
    {
        return IsInMemory
            ? "In-memory"
            : FormatBytes(TotalSizeBytes);
    }

    private static string FormatBytes(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB", "TB" };
        double len = bytes;
        int order = 0;
        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len = len / 1024;
        }
        return $"{len:0.##} {sizes[order]}";
    }
}

/// <summary>
/// Database statistics
/// </summary>
public class DatabaseStats
{
    public int PageCount { get; set; }
    public int PageSize { get; set; }
    public long EstimatedSizeBytes { get; set; }
    public int TableCount { get; set; }
    public int IndexCount { get; set; }
    public DateTime LastAnalyzed { get; set; }
}

// Mock interfaces for demonstration - these would be implemented by SharpQLite
public interface IDatabaseConnection : IDisposable
{
    Task OpenAsync(CancellationToken cancellationToken = default);
    Task ExecuteAsync(string sql, CancellationToken cancellationToken = default);
    Task<IEnumerable<IDataRow>> QueryAsync(string sql, CancellationToken cancellationToken = default);
}

public interface IDataRow
{
    object this[int index] { get; }
    object this[string name] { get; }
    int FieldCount { get; }
}

// Mock implementation for demonstration
internal class MockDatabaseConnection : IDatabaseConnection
{
    private readonly string _connectionString;
    private readonly ILogger _logger;
    private bool _disposed;

    public MockDatabaseConnection(string connectionString, ILogger logger)
    {
        _connectionString = connectionString;
        _logger = logger;
    }

    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Opening mock database connection to {ConnectionString}", _connectionString);
        return Task.CompletedTask;
    }

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing mock SQL: {Sql}", sql);
        return Task.CompletedTask;
    }

    public Task<IEnumerable<IDataRow>> QueryAsync(string sql, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing mock query: {Sql}", sql);
        return Task.FromResult<IEnumerable<IDataRow>>(Array.Empty<MockDataRow>());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _logger.LogDebug("Disposing mock database connection");
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

internal class MockDataRow : IDataRow
{
    private readonly object[] _values;

    public MockDataRow(params object[] values)
    {
        _values = values ?? Array.Empty<object>();
    }

    public object this[int index] => index < _values.Length ? _values[index] : null!;
    public object this[string name] => throw new NotImplementedException("Column names not supported in mock");
    public int FieldCount => _values.Length;
}