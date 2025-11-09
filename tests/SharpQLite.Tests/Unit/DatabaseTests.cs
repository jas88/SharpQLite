using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Tests.Unit;

/// <summary>
/// Unit tests for database operations
/// </summary>
public class DatabaseTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<DatabaseTests> _logger;
    private readonly TestDatabaseFactory _databaseFactory;

    public DatabaseTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<DatabaseTests>(output);
        _databaseFactory = new TestDatabaseFactory(_logger);
    }

    [Fact]
    public async Task CreateInMemoryDatabase_ShouldSucceed()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();

        // Act
        var sizeInfo = database.GetSizeInfo();

        // Assert
        sizeInfo.Should().NotBeNull();
        sizeInfo.IsInMemory.Should().BeTrue();
        sizeInfo.GetFormattedSize().Should().Contain("In-memory");
    }

    [Fact]
    public async Task CreateTempDatabase_ShouldCreateFile()
    {
        // Arrange & Act
        using var database = _databaseFactory.CreateTempDatabase();

        // Assert
        var sizeInfo = database.GetSizeInfo();
        sizeInfo.Should().NotBeNull();
        sizeInfo.IsInMemory.Should().BeFalse();
        sizeInfo.DatabasePath.Should().NotBeNullOrEmpty();
        System.IO.File.Exists(sizeInfo.DatabasePath).Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteSqlAsync_ShouldHandleValidSql()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();

        // Act
        Func<Task> act = async () => await database.ExecuteSqlAsync("SELECT 1");

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ExecuteSqlAsync_ShouldThrowOnInvalidSql()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();

        // Act
        Func<Task> act = async () => await database.ExecuteSqlAsync("INVALID SQL STATEMENT");

        // Assert
        await act.Should().ThrowAsync<Exception>();
    }

    [Theory]
    [InlineData("DELETE")]
    [InlineData("WAL")]
    [InlineData("MEMORY")]
    public async Task CreateDatabaseWithJournalMode_ShouldApplyConfiguration(string journalMode)
    {
        // Arrange
        var config = new DatabaseConfiguration { JournalMode = journalMode };

        // Act
        using var database = _databaseFactory.CreateDatabase(":memory:", config);
        var pragmas = await database.GetPragmaValuesAsync();

        // Assert
        pragmas.Should().ContainKey("journal_mode");
        pragmas["journal_mode"].ToString().Should().BeEquivalentTo(journalMode, options =>
            options.IgnoringCase());
    }

    [Fact]
    public async Task GetDatabaseStatsAsync_ShouldReturnValidStats()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();
        await database.ExecuteSqlAsync("CREATE TABLE test (id INTEGER)");
        await database.ExecuteSqlAsync("INSERT INTO test (id) VALUES (1)");

        // Act
        var stats = await database.GetStatsAsync();

        // Assert
        stats.Should().NotBeNull();
        stats.TableCount.Should().BeGreaterOrEqualTo(1);
        stats.PageSize.Should().BeGreaterThan(0);
        stats.PageCount.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public async Task CheckIntegrityAsync_ShouldReturnTrueForNewDatabase()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();

        // Act
        var result = await database.CheckIntegrityAsync();

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task VacuumAsync_ShouldNotThrow()
    {
        // Arrange
        using var database = _databaseFactory.CreateTempDatabase();
        await database.ExecuteSqlAsync("CREATE TABLE test (id INTEGER)");
        await database.ExecuteSqlAsync("INSERT INTO test (id) VALUES (1)");

        // Act
        Func<Task> act = async () => await database.VacuumAsync();

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task AnalyzeAsync_ShouldNotThrow()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();
        await database.ExecuteSqlAsync("CREATE TABLE test (id INTEGER, value TEXT)");
        await database.ExecuteSqlAsync("INSERT INTO test (id, value) VALUES (1, 'test')");

        // Act
        Func<Task> act = async () => await database.AnalyzeAsync();

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ExecuteScriptAsync_ShouldExecuteMultipleStatements()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();
        var script = @"
            CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT);
            INSERT INTO users (name) VALUES ('Alice');
            INSERT INTO users (name) VALUES ('Bob');
        ";

        // Act
        Func<Task> act = async () => await database.ExecuteSqlAsync(script);

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task QueryAsync_ShouldReturnResults()
    {
        // Arrange
        using var database = _databaseFactory.CreateInMemoryDatabase();
        await database.ExecuteSqlAsync("CREATE TABLE test (id INTEGER, value TEXT)");
        await database.ExecuteSqlAsync("INSERT INTO test (id, value) VALUES (1, 'test')");

        // Act
        var results = await database.QueryAsync("SELECT * FROM test");

        // Assert
        results.Should().NotBeNull();
        // Additional assertions would depend on the actual IDataRow implementation
    }

    [Fact]
    public async Task BackupAsync_ShouldCreateBackupFile()
    {
        // Arrange
        using var database = _databaseFactory.CreateTempDatabase();
        await database.ExecuteSqlAsync("CREATE TABLE test (id INTEGER)");
        var backupPath = System.IO.Path.GetTempFileName();

        try
        {
            // Act
            Func<Task> act = async () => await database.BackupAsync(backupPath);

            // Assert
            await act.Should().NotThrowAsync();
            System.IO.File.Exists(backupPath).Should().BeTrue();
        }
        finally
        {
            // Cleanup
            if (System.IO.File.Exists(backupPath))
            {
                System.IO.File.Delete(backupPath);
            }
        }
    }

    [Theory]
    [InlineData(64)]
    [InlineData(128)]
    [InlineData(256)]
    public async Task CreateMemoryConstrainedDatabase_ShouldUseSpecifiedCacheSize(int cacheSizeKB)
    {
        // Arrange & Act
        using var database = _databaseFactory.CreateMemoryConstrainedDatabase(cacheSizeKB);
        var pragmas = await database.GetPragmaValuesAsync();

        // Assert
        pragmas.Should().ContainKey("cache_size");
        var cacheSize = Convert.ToInt32(pragmas["cache_size"]);
        cacheSize.Should().Be(-cacheSizeKB); // Negative value indicates KB
    }

    [Fact]
    public async Task CreateWalDatabase_ShouldUseWalMode()
    {
        // Arrange & Act
        using var database = _databaseFactory.CreateWalDatabase();
        var pragmas = await database.GetPragmaValuesAsync();

        // Assert
        pragmas.Should().ContainKey("journal_mode");
        pragmas["journal_mode"].ToString().Should().BeEquivalentTo("WAL");
    }

    [Fact]
    public async Task Dispose_ShouldCleanupTempFiles()
    {
        // Arrange
        var database = _databaseFactory.CreateTempDatabase();
        var sizeInfo = database.GetSizeInfo();
        var dbPath = sizeInfo.DatabasePath;

        // Act
        database.Dispose();
        _databaseFactory.Cleanup();

        // Assert
        System.IO.File.Exists(dbPath).Should().BeFalse();
    }

    public void Dispose()
    {
        _databaseFactory?.Dispose();
    }
}

/// <summary>
/// Simple test logger implementation for xUnit output
/// </summary>
internal class TestLogger<T> : ILogger<T>
{
    private readonly ITestOutputHelper _output;

    public TestLogger(ITestOutputHelper output)
    {
        _output = output;
    }

    public IDisposable BeginScope<TState>(TState state) where TState : notnull
    {
        return new NoOpDisposable();
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var message = formatter(state, exception);
        _output.WriteLine($"[{logLevel}] {typeof(T).Name}: {message}");

        if (exception != null)
        {
            _output.WriteLine($"Exception: {exception}");
        }
    }

    private class NoOpDisposable : IDisposable
    {
        public void Dispose() { }
    }
}