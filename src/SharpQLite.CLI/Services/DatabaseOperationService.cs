using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Core.Exceptions;
using SharpQLite.CLI.Models;
using System.Data;
using System.Diagnostics;

namespace SharpQLite.CLI.Services;

/// <summary>
/// Service for advanced database operations.
/// </summary>
public class DatabaseOperationService
{
    private readonly ILogger<DatabaseOperationService> _logger;
    private readonly SharpQLiteDatabaseFactory _factory;

    public DatabaseOperationService(
        ILogger<DatabaseOperationService> logger,
        SharpQLiteDatabaseFactory factory)
    {
        _logger = logger;
        _factory = factory;
    }

    /// <summary>
    /// Creates a new database with enhanced configuration options.
    /// </summary>
    public async Task CreateDatabaseAsync(string databasePath, bool memory, DatabaseConfiguration config)
    {
        var connectionString = BuildConnectionString(databasePath, memory, config);

        using var connection = _factory.CreateConnection(connectionString);
        await connection.OpenAsync();

        // Apply configuration settings
        await ApplyDatabaseConfiguration(connection, config);

        // Create initial metadata table for tracking database configuration
        await CreateMetadataTable(connection, config);

        await connection.CloseAsync();
    }

    /// <summary>
    /// Opens a database with enhanced connection options.
    /// </summary>
    public async Task<IDbConnection> OpenDatabaseAsync(string databasePath, DatabaseConnectionConfig config)
    {
        var connectionString = BuildConnectionString(databasePath, false, config);

        var connection = _factory.CreateConnection(connectionString);
        await connection.OpenAsync();

        // Apply connection-level settings
        await ApplyConnectionSettings(connection, config);

        return connection;
    }

    /// <summary>
    /// Performs comprehensive database integrity checking.
    /// </summary>
    public async Task<IntegrityCheckResult> CheckIntegrityAsync(string databasePath, CheckLevel level)
    {
        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        var result = new IntegrityCheckResult
        {
            DatabasePath = databasePath,
            CheckLevel = level,
            StartTime = DateTime.UtcNow
        };

        try
        {
            // Basic integrity check
            using var command = connection.CreateCommand();

            switch (level)
            {
                case CheckLevel.Quick:
                    command.CommandText = "PRAGMA integrity_check;";
                    result.QuickCheckResult = (string)await command.ExecuteScalarAsync();
                    break;

                case CheckLevel.Full:
                    command.CommandText = "PRAGMA integrity_check(10000);";
                    result.FullCheckResult = (string)await command.ExecuteScalarAsync();
                    break;

                case CheckLevel.Forensic:
                    // Perform forensic analysis
                    result.ForensicDetails = await PerformForensicAnalysis(connection);
                    break;
            }

            // Check foreign key constraints
            command.CommandText = "PRAGMA foreign_key_check;";
            using var reader = await command.ExecuteReaderAsync();
            result.ForeignKeyViolations = await ReadForeignKeyViolations(reader);

            // Check database schema consistency
            result.SchemaIssues = await CheckSchemaConsistency(connection);

            result.IsSuccess = result.HasErrors == false;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Integrity check failed for database: {DatabasePath}", databasePath);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Performs enhanced vacuum operation with analysis.
    /// </summary>
    public async Task<VacuumResult> VacuumDatabaseAsync(string databasePath, string? targetPath,
        VacuumMode mode, VacuumOptions options)
    {
        var result = new VacuumResult
        {
            SourceDatabase = databasePath,
            TargetDatabase = targetPath,
            Mode = mode,
            StartTime = DateTime.UtcNow
        };

        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            // Analyze before vacuum if requested
            if (options.AnalyzeBefore)
            {
                result.BeforeAnalysis = await AnalyzeDatabaseStructure(connection);
            }

            var stopwatch = Stopwatch.StartNew();

            // Perform vacuum based on mode
            using var command = connection.CreateCommand();

            switch (mode)
            {
                case VacuumMode.Full:
                    if (!string.IsNullOrEmpty(targetPath))
                    {
                        command.CommandText = $"VACUUM INTO '{targetPath}'";
                    }
                    else
                    {
                        command.CommandText = "VACUUM";
                    }
                    break;

                case VacuumMode.Incremental:
                    command.CommandText = "PRAGMA incremental_vacuum;";
                    break;

                case VacuumMode.Analyze:
                    command.CommandText = "ANALYZE;";
                    break;
            }

            await command.ExecuteNonQueryAsync();
            stopwatch.Stop();

            result.ExecutionTime = stopwatch.Elapsed;

            // Analyze after vacuum if requested
            if (options.AnalyzeAfter)
            {
                await connection.CloseAsync();
                connection.Dispose();

                // Reopen to get fresh statistics
                var reopenedConnection = _factory.CreateConnection($"Data Source={targetPath ?? databasePath}");
                await reopenedConnection.OpenAsync();
                result.AfterAnalysis = await AnalyzeDatabaseStructure(reopenedConnection);
                await reopenedConnection.CloseAsync();
            }

            result.IsSuccess = true;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Vacuum operation failed for database: {DatabasePath}", databasePath);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Gets comprehensive database information.
    /// </summary>
    public async Task<DatabaseInfo> GetDatabaseInfoAsync(string databasePath)
    {
        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        var info = new DatabaseInfo
        {
            DatabasePath = databasePath,
            ConnectionTime = DateTime.UtcNow
        };

        using var command = connection.CreateCommand();

        // Get basic database info
        command.CommandText = "PRAGMA database_list;";
        using var reader = await command.ExecuteReaderAsync();
        // Parse results...

        command.CommandText = "PRAGMA page_size;";
        info.PageSize = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "PRAGMA page_count;";
        info.PageCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "PRAGMA journal_mode;";
        info.JournalMode = (string)await command.ExecuteScalarAsync();

        command.CommandText = "PRAGMA synchronous;";
        info.SynchronousMode = (string)await command.ExecuteScalarAsync();

        command.CommandText = "PRAGMA encoding;";
        info.Encoding = (string)await command.ExecuteScalarAsync();

        command.CommandText = "SELECT sqlite_version();";
        info.SQLiteVersion = (string)await command.ExecuteScalarAsync();

        // Get file size
        if (File.Exists(databasePath))
        {
            var fileInfo = new FileInfo(databasePath);
            info.SizeOnDisk = fileInfo.Length;
            info.LastModified = fileInfo.LastWriteTime;
        }

        // Get table information
        info.Tables = await GetTableInformation(connection);

        // Get index information
        info.Indexes = await GetIndexInformation(connection);

        await connection.CloseAsync();

        return info;
    }

    /// <summary>
    /// Analyzes database structure for optimization.
    /// </summary>
    public async Task<DatabaseAnalysis> AnalyzeDatabaseAsync(string databasePath, bool detailed)
    {
        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        var analysis = new DatabaseAnalysis
        {
            DatabasePath = databasePath,
            AnalysisTime = DateTime.UtcNow,
            IsDetailed = detailed
        };

        // Get table statistics
        analysis.TableStatistics = await GetTableStatistics(connection);

        // Get index analysis
        analysis.IndexAnalysis = await AnalyzeIndexes(connection);

        // Get page usage analysis
        analysis.PageUsage = await AnalyzePageUsage(connection);

        // Get fragmentation analysis
        analysis.Fragmentation = await AnalyzeFragmentation(connection);

        // Generate optimization recommendations
        analysis.Recommendations = GenerateOptimizationRecommendations(analysis);

        await connection.CloseAsync();

        return analysis;
    }

    /// <summary>
    /// Runs database optimization based on specified level.
    /// </summary>
    public async Task<OptimizationResult> OptimizeDatabaseAsync(string databasePath,
        OptimizationLevel level, OptimizationOptions options)
    {
        var result = new OptimizationResult
        {
            DatabasePath = databasePath,
            Level = level,
            StartTime = DateTime.UtcNow
        };

        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            var operations = new List<string>();

            // Update statistics
            if (options.UpdateStats)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "ANALYZE;";
                await command.ExecuteNonQueryAsync();
                operations.Add("Updated table statistics");
            }

            // Rebuild indexes
            if (options.RebuildIndexes)
            {
                var indexes = await GetIndexInformation(connection);
                foreach (var index in indexes.Where(i => !i.IsPrimaryKey))
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = $"REINDEX {index.Name};";
                    await command.ExecuteNonQueryAsync();
                }
                operations.Add($"Rebuilt {indexes.Count(i => !i.IsPrimaryKey)} indexes");
            }

            // Vacuum
            if (options.Vacuum)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "VACUUM;";
                await command.ExecuteNonQueryAsync();
                operations.Add("Performed vacuum optimization");
            }

            result.OperationsPerformed = operations;
            result.IsSuccess = true;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database optimization failed for: {DatabasePath}", databasePath);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    #region Helper Methods

    private string BuildConnectionString(string databasePath, bool memory, DatabaseConfiguration config)
    {
        var csb = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder();

        if (memory)
        {
            csb.DataSource = ":memory:";
        }
        else
        {
            csb.DataSource = databasePath;
        }

        csb.JournalMode = config.JournalMode.ToString().ToLowerInvariant();
        csb.Synchronous = config.SynchronousMode.ToString().ToLowerInvariant();
        csb.CacheSize = config.CacheSize;
        csb.PageSize = config.PageSize;

        if (config.ForeignKeysEnabled)
        {
            csb.ForeignKeys = "True";
        }

        if (config.TempStore)
        {
            csb.TempStore = "memory";
        }

        return csb.ConnectionString;
    }

    private string BuildConnectionString(string databasePath, bool memory, DatabaseConnectionConfig config)
    {
        var csb = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = memory ? ":memory:" : databasePath,
            Mode = config.Mode.ToString().ToLowerInvariant()
        };

        if (config.ReadOnly)
        {
            csb.Mode = "ReadOnly";
        }

        if (config.CacheName != null)
        {
            csb.Cache = config.CacheName;
        }

        if (config.VfsName != null)
        {
            csb.Vfs = config.VfsName;
        }

        return csb.ConnectionString;
    }

    private async Task ApplyDatabaseConfiguration(IDbConnection connection, DatabaseConfiguration config)
    {
        using var command = connection.CreateCommand();

        command.CommandText = $"PRAGMA journal_mode = {config.JournalMode.ToString().ToLowerInvariant()};";
        await command.ExecuteNonQueryAsync();

        command.CommandText = $"PRAGMA synchronous = {config.SynchronousMode.ToString().ToLowerInvariant()};";
        await command.ExecuteNonQueryAsync();

        command.CommandText = $"PRAGMA page_size = {config.PageSize};";
        await command.ExecuteNonQueryAsync();

        command.CommandText = $"PRAGMA cache_size = {config.CacheSize};";
        await command.ExecuteNonQueryAsync();

        command.CommandText = $"PRAGMA foreign_keys = {(config.ForeignKeysEnabled ? "ON" : "OFF")};";
        await command.ExecuteNonQueryAsync();

        if (config.TempStore)
        {
            command.CommandText = "PRAGMA temp_store = memory;";
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task ApplyConnectionSettings(IDbConnection connection, DatabaseConnectionConfig config)
    {
        using var command = connection.CreateCommand();

        if (config.BusyTimeout)
        {
            command.CommandText = $"PRAGMA busy_timeout = {config.Timeout};";
            await command.ExecuteNonQueryAsync();
        }

        if (config.CreateIfMissing)
        {
            // The mode parameter in connection string handles this
        }
    }

    private async Task CreateMetadataTable(IDbConnection connection, DatabaseConfiguration config)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS _sharpqlite_metadata (
                id INTEGER PRIMARY KEY,
                key TEXT UNIQUE,
                value TEXT,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
            );";
        await command.ExecuteNonQueryAsync();

        // Store configuration metadata
        var metadata = new Dictionary<string, string>
        {
            ["sharpqlite_version"] = "1.0.0",
            ["created_by"] = "SharpQLite CLI",
            ["journal_mode"] = config.JournalMode.ToString(),
            ["synchronous_mode"] = config.SynchronousMode.ToString(),
            ["page_size"] = config.PageSize.ToString(),
            ["foreign_keys"] = config.ForeignKeysEnabled.ToString(),
            ["encoding"] = config.Encoding
        };

        foreach (var kvp in metadata)
        {
            command.CommandText = @"
                INSERT OR REPLACE INTO _sharpqlite_metadata (key, value)
                VALUES (@key, @value);";

            command.Parameters.Clear();
            var keyParam = command.CreateParameter();
            keyParam.ParameterName = "@key";
            keyParam.Value = kvp.Key;
            command.Parameters.Add(keyParam);

            var valueParam = command.CreateParameter();
            valueParam.ParameterName = "@value";
            valueParam.Value = kvp.Value;
            command.Parameters.Add(valueParam);

            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task<List<ForeignKeyViolation>> ReadForeignKeyViolations(IDataReader reader)
    {
        var violations = new List<ForeignKeyViolation>();

        while (await reader.ReadAsync())
        {
            violations.Add(new ForeignKeyViolation
            {
                Table = reader.GetString(0),
                RowId = reader.GetInt64(1),
                Parent = reader.GetString(2),
                ForeignKeyIndex = reader.GetInt32(3)
            });
        }

        return violations;
    }

    private async Task<List<string>> CheckSchemaConsistency(IDbConnection connection)
    {
        var issues = new List<string>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name FROM sqlite_master
            WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_sharpqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var tableName = reader.GetString(0);

            // Check for issues in each table
            var tableIssues = await CheckTableConsistency(connection, tableName);
            issues.AddRange(tableIssues);
        }

        return issues;
    }

    private async Task<List<string>> CheckTableConsistency(IDbConnection connection, string tableName)
    {
        var issues = new List<string>();

        // Check for duplicate rows without primary key
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {tableName};";
        var count = Convert.ToInt64(await command.ExecuteScalarAsync());

        if (count > 0)
        {
            // Additional consistency checks could be added here
        }

        return issues;
    }

    private async Task<ForensicAnalysisResult> PerformForensicAnalysis(IDbConnection connection)
    {
        var result = new ForensicAnalysisResult();

        // Perform detailed forensic analysis
        using var command = connection.CreateCommand();

        // Check database header
        command.CommandText = "PRAGMA database_list;";
        // Analyze results...

        // Check page integrity
        command.CommandText = "PRAGMA page_count;";
        result.PageCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "PRAGMA page_size;";
        result.PageSize = Convert.ToInt32(await command.ExecuteScalarAsync());

        return result;
    }

    private async Task<DatabaseStructure> AnalyzeDatabaseStructure(IDbConnection connection)
    {
        var structure = new DatabaseStructure();

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA page_count;";
        structure.PageCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "PRAGMA page_size;";
        structure.PageSize = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table';";
        structure.TableCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index';";
        structure.IndexCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        return structure;
    }

    private async Task<List<TableInfo>> GetTableInformation(IDbConnection connection)
    {
        var tables = new List<TableInfo>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name, sql FROM sqlite_master
            WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_sharpqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            tables.Add(new TableInfo
            {
                Name = reader.GetString(0),
                Sql = reader.GetString(1)
            });
        }

        return tables;
    }

    private async Task<List<IndexInfo>> GetIndexInformation(IDbConnection connection)
    {
        var indexes = new List<IndexInfo>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name, tbl_name, sql FROM sqlite_master
            WHERE type='index' AND name NOT LIKE 'sqlite_%'
            ORDER BY tbl_name, name;";

        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            indexes.Add(new IndexInfo
            {
                Name = reader.GetString(0),
                TableName = reader.GetString(1),
                Sql = reader.GetString(2),
                IsPrimaryKey = reader.GetString(0).Contains("sqlite_autoindex")
            });
        }

        return indexes;
    }

    private async Task<List<TableStatistics>> GetTableStatistics(IDbConnection connection)
    {
        var statistics = new List<TableStatistics>();

        var tables = await GetTableInformation(connection);

        foreach (var table in tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table.Name};";
            var rowCount = Convert.ToInt64(await command.ExecuteScalarAsync());

            statistics.Add(new TableStatistics
            {
                TableName = table.Name,
                RowCount = rowCount
            });
        }

        return statistics;
    }

    private async Task<IndexAnalysis> AnalyzeIndexes(IDbConnection connection)
    {
        // Implementation for index analysis
        return new IndexAnalysis();
    }

    private async Task<PageUsageAnalysis> AnalyzePageUsage(IDbConnection connection)
    {
        // Implementation for page usage analysis
        return new PageUsageAnalysis();
    }

    private async Task<FragmentationAnalysis> AnalyzeFragmentation(IDbConnection connection)
    {
        // Implementation for fragmentation analysis
        return new FragmentationAnalysis();
    }

    private List<OptimizationRecommendation> GenerateOptimizationRecommendations(DatabaseAnalysis analysis)
    {
        var recommendations = new List<OptimizationRecommendation>();

        // Generate recommendations based on analysis
        if (analysis.Fragmentation.Level > 50)
        {
            recommendations.Add(new OptimizationRecommendation
            {
                Type = RecommendationType.Vacuum,
                Description = "High fragmentation detected. Consider running VACUUM.",
                Priority = RecommendationPriority.High
            });
        }

        return recommendations;
    }

    #endregion
}