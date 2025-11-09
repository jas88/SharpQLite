using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Core.Exceptions;
using SharpQLite.CLI.Models;
using System.Data;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace SharpQLite.CLI.Services;

/// <summary>
/// Service for advanced backup and restore operations.
/// </summary>
public class BackupService
{
    private readonly ILogger<BackupService> _logger;
    private readonly SharpQLiteDatabaseFactory _factory;
    private readonly ConfigurationService _configService;

    public BackupService(
        ILogger<BackupService> logger,
        SharpQLiteDatabaseFactory factory,
        ConfigurationService configService)
    {
        _logger = logger;
        _factory = factory;
        _configService = configService;
    }

    /// <summary>
    /// Creates a database backup with advanced options.
    /// </summary>
    public async Task<BackupResult> CreateBackupAsync(string sourceDatabase, string backupFile,
        BackupType type, BackupOptions options)
    {
        var result = new BackupResult
        {
            SourceDatabase = sourceDatabase,
            BackupFile = backupFile,
            Type = type,
            StartTime = DateTime.UtcNow
        };

        try
        {
            await _logger.LogAsync($"Starting backup of {sourceDatabase} to {backupFile}");

            var stopwatch = Stopwatch.StartNew();

            // Create backup directory if it doesn't exist
            var backupDir = Path.GetDirectoryName(backupFile);
            if (!string.IsNullOrEmpty(backupDir))
            {
                Directory.CreateDirectory(backupDir);
            }

            switch (type)
            {
                case BackupType.Full:
                    result = await CreateFullBackupAsync(sourceDatabase, backupFile, options, result);
                    break;

                case BackupType.Incremental:
                    result = await CreateIncrementalBackupAsync(sourceDatabase, backupFile, options, result);
                    break;

                case BackupType.Differential:
                    result = await CreateDifferentialBackupAsync(sourceDatabase, backupFile, options, result);
                    break;
            }

            stopwatch.Stop();
            result.Duration = stopwatch.Elapsed;

            // Get backup file size
            if (File.Exists(backupFile))
            {
                result.BackupSize = new FileInfo(backupFile).Length;
            }

            // Verify backup if requested
            if (options.Verify)
            {
                await VerifyBackupAsync(backupFile, result);
            }

            result.IsSuccess = true;
            await _logger.LogAsync($"Backup completed successfully in {result.Duration.TotalMilliseconds}ms");

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup failed for database: {DatabasePath}", sourceDatabase);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Restores a database from backup.
    /// </summary>
    public async Task<RestoreResult> RestoreBackupAsync(string backupFile, string targetDatabase,
        RestoreOptions options)
    {
        var result = new RestoreResult
        {
            BackupFile = backupFile,
            TargetDatabase = targetDatabase,
            StartTime = DateTime.UtcNow
        };

        try
        {
            await _logger.LogAsync($"Starting restore from {backupFile} to {targetDatabase}");

            // Check if target exists and handle overwrite
            if (File.Exists(targetDatabase) && !options.Overwrite)
            {
                throw new InvalidOperationException("Target database already exists. Use --overwrite to replace it.");
            }

            // Create target directory if it doesn't exist
            var targetDir = Path.GetDirectoryName(targetDatabase);
            if (!string.IsNullOrEmpty(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            var stopwatch = Stopwatch.StartNew();

            // Detect backup format and restore accordingly
            var backupInfo = await GetBackupInfoAsync(backupFile);

            switch (backupInfo.Format)
            {
                case BackupFormat.Native:
                    result = await RestoreNativeBackupAsync(backupFile, targetDatabase, options, result);
                    break;

                case BackupFormat.SQL:
                    result = await RestoreSqlBackupAsync(backupFile, targetDatabase, options, result);
                    break;

                case BackupFormat.Archive:
                    result = await RestoreArchiveBackupAsync(backupFile, targetDatabase, options, result);
                    break;
            }

            stopwatch.Stop();
            result.Duration = stopwatch.Elapsed;

            // Get restored database size
            if (File.Exists(targetDatabase))
            {
                result.RestoredSize = new FileInfo(targetDatabase).Length;
            }

            // Analyze restored database
            if (options.Analyze)
            {
                await AnalyzeRestoredDatabaseAsync(targetDatabase, result);
            }

            // Verify integrity if requested
            if (options.Verify)
            {
                await VerifyRestoredDatabaseAsync(targetDatabase, result);
            }

            // Rebuild indexes if requested
            if (options.Rebuild)
            {
                await RebuildIndexesAsync(targetDatabase, result);
            }

            result.IsSuccess = true;
            await _logger.LogAsync($"Restore completed successfully in {result.Duration.TotalMilliseconds}ms");

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Restore failed from backup: {BackupFile}", backupFile);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Gets backup information and metadata.
    /// </summary>
    public async Task<BackupInfo> GetBackupInfoAsync(string backupFile)
    {
        if (!File.Exists(backupFile))
        {
            throw new FileNotFoundException($"Backup file not found: {backupFile}");
        }

        var fileInfo = new FileInfo(backupFile);
        var info = new BackupInfo
        {
            FilePath = backupFile,
            CreatedAt = fileInfo.CreationTime,
            ModifiedAt = fileInfo.LastWriteTime,
            FileSize = fileInfo.Length
        };

        try
        {
            // Detect backup format by file signature
            using var fileStream = File.OpenRead(backupFile);
            var header = new byte[16];
            await fileStream.ReadAsync(header, 0, 16);

            if (IsNativeSQLiteBackup(header))
            {
                info.Format = BackupFormat.Native;
                await ReadNativeBackupMetadata(backupFile, info);
            }
            else if (IsSqlBackup(backupFile))
            {
                info.Format = BackupFormat.SQL;
                await ReadSqlBackupMetadata(backupFile, info);
            }
            else if (IsArchiveBackup(backupFile))
            {
                info.Format = BackupFormat.Archive;
                await ReadArchiveBackupMetadata(backupFile, info);
            }
            else
            {
                throw new InvalidOperationException("Unknown backup format");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read backup metadata for: {BackupFile}", backupFile);
            // Set default values
            info.Version = "Unknown";
            info.SharpQLiteVersion = "Unknown";
        }

        return info;
    }

    /// <summary>
    /// Verifies backup integrity.
    /// </summary>
    public async Task<bool> VerifyBackupAsync(string backupFile, BackupResult? result = null)
    {
        try
        {
            var backupInfo = await GetBackupInfoAsync(backupFile);

            switch (backupInfo.Format)
            {
                case BackupFormat.Native:
                    return await VerifyNativeBackupAsync(backupFile);

                case BackupFormat.SQL:
                    return await VerifySqlBackupAsync(backupFile);

                case BackupFormat.Archive:
                    return await VerifyArchiveBackupAsync(backupFile);

                default:
                    return false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup verification failed: {BackupFile}", backupFile);
            return false;
        }
    }

    #region Private Methods

    private async Task<BackupResult> CreateFullBackupAsync(string sourceDatabase, string backupFile,
        BackupOptions options, BackupResult result)
    {
        if (options.Format == BackupFormat.Native)
        {
            // Use SQLite's backup API for native format
            using var sourceConnection = _factory.CreateConnection($"Data Source={sourceDatabase}");
            using var backupConnection = _factory.CreateConnection($"Data Source={backupFile}");

            await sourceConnection.OpenAsync();
            await backupConnection.OpenAsync();

            // Perform the backup operation
            using var backup = new SharpQLiteBackup(sourceConnection, backupConnection);
            await backup.StepAsync(-1); // -1 means copy all pages

            result.IncludedTables = await GetTableListAsync(sourceConnection);
        }
        else
        {
            // Create SQL dump or archive format
            await CreateSqlDumpBackupAsync(sourceDatabase, backupFile, options, result);
        }

        // Apply compression if requested
        if (options.Compression != CompressionType.None)
        {
            await ApplyCompressionAsync(backupFile, options.Compression);
        }

        // Apply encryption if requested
        if (options.Encrypt)
        {
            await ApplyEncryptionAsync(backupFile, options.Password);
        }

        return result;
    }

    private async Task<BackupResult> CreateIncrementalBackupAsync(string sourceDatabase, string backupFile,
        BackupOptions options, BackupResult result)
    {
        // For incremental backups, we need to track changes since last backup
        var lastBackupInfo = await GetLastBackupInfoAsync(sourceDatabase);
        var changedTables = await GetChangedTablesAsync(sourceDatabase, lastBackupInfo?.BackupTime);

        // Create backup with only changed tables
        await CreatePartialBackupAsync(sourceDatabase, backupFile, changedTables, options, result);

        result.Type = BackupType.Incremental;
        return result;
    }

    private async Task<BackupResult> CreateDifferentialBackupAsync(string sourceDatabase, string backupFile,
        BackupOptions options, BackupResult result)
    {
        // For differential backups, we need to get all changes since last full backup
        var lastFullBackupInfo = await GetLastFullBackupInfoAsync(sourceDatabase);
        var changedTables = await GetChangedTablesAsync(sourceDatabase, lastFullBackupInfo?.BackupTime);

        // Create backup with all changes since last full backup
        await CreatePartialBackupAsync(sourceDatabase, backupFile, changedTables, options, result);

        result.Type = BackupType.Differential;
        return result;
    }

    private async Task CreatePartialBackupAsync(string sourceDatabase, string backupFile,
        List<string> tables, BackupOptions options, BackupResult result)
    {
        using var connection = _factory.CreateConnection($"Data Source={sourceDatabase}");
        await connection.OpenAsync();

        using var writer = new StreamWriter(backupFile, false, Encoding.UTF8);

        // Write backup header
        await writer.WriteLineAsync("-- SharpQLite Partial Backup");
        await writer.WriteLineAsync("-- Backup Time: " + DateTime.UtcNow.ToString("O"));
        await writer.WriteLineAsync("-- Included Tables: " + string.Join(", ", tables));
        await writer.WriteLineAsync();

        // Backup each table
        foreach (var tableName in tables)
        {
            await BackupTableAsync(connection, writer, tableName);
        }

        result.IncludedTables = tables;
    }

    private async Task CreateSqlDumpBackupAsync(string sourceDatabase, string backupFile,
        BackupOptions options, BackupResult result)
    {
        using var connection = _factory.CreateConnection($"Data Source={sourceDatabase}");
        await connection.OpenAsync();

        using var writer = new StreamWriter(backupFile, false, Encoding.UTF8);

        // Write SQL dump header
        await writer.WriteLineAsync("-- SharpQLite SQL Dump");
        await writer.WriteLineAsync("-- Generated: " + DateTime.UtcNow.ToString("O"));
        await writer.WriteLineAsync("-- Database: " + sourceDatabase);
        await writer.WriteLineAsync();

        // Disable foreign keys during restore
        await writer.WriteLineAsync("PRAGMA foreign_keys = OFF;");
        await writer.WriteLineAsync("BEGIN TRANSACTION;");

        // Get all tables
        var tables = await GetTableListAsync(connection);
        result.IncludedTables = tables;

        // Dump schema and data for each table
        foreach (var tableName in tables)
        {
            await DumpTableSchemaAsync(connection, writer, tableName);
            await DumpTableDataAsync(connection, writer, tableName);
        }

        // Dump indexes
        await DumpIndexesAsync(connection, writer);

        // Complete the dump
        await writer.WriteLineAsync("COMMIT;");
        await writer.WriteLineAsync("PRAGMA foreign_keys = ON;");
    }

    private async Task<RestoreResult> RestoreNativeBackupAsync(string backupFile, string targetDatabase,
        RestoreOptions options, RestoreResult result)
    {
        using var backupConnection = _factory.CreateConnection($"Data Source={backupFile}");
        using var targetConnection = _factory.CreateConnection($"Data Source={targetDatabase}");

        await backupConnection.OpenAsync();
        await targetConnection.OpenAsync();

        // Perform the restore operation
        using var backup = new SharpQLiteBackup(backupConnection, targetConnection);
        await backup.StepAsync(-1); // -1 means copy all pages

        result.RestoredTables = await GetTableListAsync(targetConnection);
        result.RestoredIndexes = await GetIndexListAsync(targetConnection);

        return result;
    }

    private async Task<RestoreResult> RestoreSqlBackupAsync(string backupFile, string targetDatabase,
        RestoreOptions options, RestoreResult result)
    {
        using var connection = _factory.CreateConnection($"Data Source={targetDatabase}");
        await connection.OpenAsync();

        // Read and execute SQL statements
        var sqlStatements = await File.ReadAllTextAsync(backupFile);
        var statements = SplitSqlStatements(sqlStatements);

        var transaction = connection.BeginTransaction();
        try
        {
            foreach (var statement in statements)
            {
                if (!string.IsNullOrWhiteSpace(statement) && !statement.StartsWith("--"))
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = statement;
                    command.Transaction = transaction;
                    await command.ExecuteNonQueryAsync();
                }
            }

            await transaction.CommitAsync();

            result.RestoredTables = await GetTableListAsync(connection);
            result.RestoredIndexes = await GetIndexListAsync(connection);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return result;
    }

    private async Task<RestoreResult> RestoreArchiveBackupAsync(string backupFile, string targetDatabase,
        RestoreOptions options, RestoreResult result)
    {
        // Extract archive and restore
        var tempDir = Path.Combine(Path.GetTempPath(), $"sharpqlite_restore_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Extract archive
            ZipFile.ExtractToDirectory(backupFile, tempDir);

            // Find the database file in the extracted content
            var dbFile = Directory.GetFiles(tempDir, "*.db").FirstOrDefault()
                        ?? Directory.GetFiles(tempDir, "*.sqlite").FirstOrDefault()
                        ?? Directory.GetFiles(tempDir, "*.sqlite3").FirstOrDefault();

            if (dbFile == null)
            {
                throw new InvalidOperationException("No database file found in archive");
            }

            // Copy to target location
            File.Copy(dbFile, targetDatabase, true);

            result.RestoredTables = await GetTableListAsync(targetDatabase);
            result.RestoredIndexes = await GetIndexListAsync(targetDatabase);

            return result;
        }
        finally
        {
            // Clean up temporary directory
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    private async Task BackupTableAsync(IDbConnection connection, StreamWriter writer, string tableName)
    {
        // Get table schema
        var schema = await GetTableSchemaAsync(connection, tableName);
        await writer.WriteLineAsync($"-- Table: {tableName}");
        await writer.WriteLineAsync(schema);
        await writer.WriteLineAsync();

        // Get table data
        await DumpTableDataAsync(connection, writer, tableName);
    }

    private async Task<string> GetTableSchemaAsync(IDbConnection connection, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT sql FROM sqlite_master WHERE type='table' AND name='{tableName}';";
        return (string)await command.ExecuteScalarAsync();
    }

    private async Task<List<string>> GetTableListAsync(IDbConnection connection)
    {
        var tables = new List<string>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name FROM sqlite_master
            WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_sharpqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    private async Task<List<string>> GetIndexListAsync(IDbConnection connection)
    {
        var indexes = new List<string>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name FROM sqlite_master
            WHERE type='index' AND name NOT LIKE 'sqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }

    private async Task DumpTableDataAsync(IDbConnection connection, StreamWriter writer, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {tableName};";

        using var reader = await command.ExecuteReaderAsync();
        var columns = Enumerable.Range(0, reader.FieldCount)
            .Select(i => reader.GetName(i))
            .ToArray();

        if (columns.Length == 0) return;

        while (await reader.ReadAsync())
        {
            var values = new List<string>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var value = reader.GetValue(i);
                values.Add(FormatSqlValue(value));
            }

            var insertSql = $"INSERT INTO {tableName} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)});";
            await writer.WriteLineAsync(insertSql);
        }

        await writer.WriteLineAsync();
    }

    private async Task DumpTableSchemaAsync(IDbConnection connection, StreamWriter writer, string tableName)
    {
        var schema = await GetTableSchemaAsync(connection, tableName);
        await writer.WriteLineAsync("-- Table Schema: " + tableName);
        await writer.WriteLineAsync(schema);
        await writer.WriteLineAsync();
    }

    private async Task DumpIndexesAsync(IDbConnection connection, StreamWriter writer)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT sql FROM sqlite_master
            WHERE type='index' AND sql IS NOT NULL AND name NOT LIKE 'sqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();
        await writer.WriteLineAsync("-- Indexes");
        while (await reader.ReadAsync())
        {
            var indexSql = reader.GetString(0);
            await writer.WriteLineAsync(indexSql + ";");
        }
        await writer.WriteLineAsync();
    }

    private string FormatSqlValue(object value)
    {
        if (value == null || value == DBNull.Value)
            return "NULL";

        if (value is string str)
            return "'" + str.Replace("'", "''") + "'";

        if (value is DateTime dt)
            return "'" + dt.ToString("yyyy-MM-dd HH:mm:ss") + "'";

        if (value is bool b)
            return b ? "1" : "0";

        return value.ToString() ?? "NULL";
    }

    private List<string> SplitSqlStatements(string sql)
    {
        var statements = new List<string>();
        var currentStatement = new StringBuilder();
        var inString = false;
        var stringChar = '\0';

        for (int i = 0; i < sql.Length; i++)
        {
            var c = sql[i];

            if ((c == '\'' || c == '"') && (i == 0 || sql[i - 1] != '\\'))
            {
                if (!inString)
                {
                    inString = true;
                    stringChar = c;
                }
                else if (c == stringChar)
                {
                    inString = false;
                }
            }

            if (c == ';' && !inString)
            {
                currentStatement.Append(c);
                statements.Add(currentStatement.ToString().Trim());
                currentStatement.Clear();
            }
            else
            {
                currentStatement.Append(c);
            }
        }

        if (currentStatement.Length > 0)
        {
            statements.Add(currentStatement.ToString().Trim());
        }

        return statements;
    }

    private async Task ApplyCompressionAsync(string filePath, CompressionType compression)
    {
        var tempFile = filePath + ".temp";

        switch (compression)
        {
            case CompressionType.Gzip:
                await CompressWithGzipAsync(filePath, tempFile);
                break;

            case CompressionType.Deflate:
                await CompressWithDeflateAsync(filePath, tempFile);
                break;

            case CompressionType.Lz4:
                await CompressWithLz4Async(filePath, tempFile);
                break;
        }

        File.Delete(filePath);
        File.Move(tempFile, filePath);
    }

    private async Task ApplyEncryptionAsync(string filePath, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Password is required for encryption");
        }

        var tempFile = filePath + ".enc";
        await EncryptFileAsync(filePath, tempFile, password);

        File.Delete(filePath);
        File.Move(tempFile, filePath);
    }

    private async Task CompressWithGzipAsync(string input, string output)
    {
        using var inputStream = File.OpenRead(input);
        using var outputStream = File.Create(output);
        using var compressionStream = new System.IO.Compression.GZipStream(outputStream, System.IO.Compression.CompressionLevel.Optimal);
        await inputStream.CopyToAsync(compressionStream);
    }

    private async Task CompressWithDeflateAsync(string input, string output)
    {
        using var inputStream = File.OpenRead(input);
        using var outputStream = File.Create(output);
        using var compressionStream = new System.IO.Compression.DeflateStream(outputStream, System.IO.Compression.CompressionLevel.Optimal);
        await inputStream.CopyToAsync(compressionStream);
    }

    private async Task CompressWithLz4Async(string input, string output)
    {
        // LZ4 compression implementation would go here
        // For now, just copy the file
        File.Copy(input, output, true);
        await Task.CompletedTask;
    }

    private async Task EncryptFileAsync(string input, string output, string password)
    {
        using var inputStream = File.OpenRead(input);
        using var outputStream = File.Create(output);
        using var aes = Aes.Create();

        var key = DeriveKeyFromPassword(password);
        aes.Key = key;
        aes.GenerateIV();

        // Write IV to output
        await outputStream.WriteAsync(aes.IV, 0, aes.IV.Length);

        using var cryptoStream = new CryptoStream(outputStream, aes.CreateEncryptor(), CryptoStreamMode.Write);
        await inputStream.CopyToAsync(cryptoStream);
    }

    private byte[] DeriveKeyFromPassword(string password)
    {
        using var rfc2898 = new Rfc2898DeriveBytes(password, Encoding.UTF8.GetBytes("SharpQLiteSalt"), 10000);
        return rfc2898.GetBytes(32); // 256-bit key
    }

    private bool IsNativeSQLiteBackup(byte[] header)
    {
        // SQLite file signature check
        return header.Length >= 16 && Encoding.ASCII.GetString(header, 0, 15) == "SQLite format 3";
    }

    private bool IsSqlBackup(string filePath)
    {
        // Check if file looks like SQL dump
        var firstLines = File.ReadLines(filePath).Take(10).ToList();
        return firstLines.Any(line => line.Contains("SharpQLite") && line.Contains("Backup"));
    }

    private bool IsArchiveBackup(string filePath)
    {
        // Check if file is a ZIP archive
        using var fileStream = File.OpenRead(filePath);
        var header = new byte[4];
        fileStream.Read(header, 0, 4);
        return header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04; // ZIP signature
    }

    private async Task ReadNativeBackupMetadata(string backupFile, BackupInfo info)
    {
        // Read metadata from native SQLite backup
        using var connection = _factory.CreateConnection($"Data Source={backupFile}");
        await connection.OpenAsync();

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT value FROM _sharpqlite_metadata WHERE key = 'sharpqlite_version';";
            info.SharpQLiteVersion = (string)await command.ExecuteScalarAsync();

            command.CommandText = "SELECT value FROM _sharpqlite_metadata WHERE key = 'source_database';";
            info.SourceDatabase = (string)await command.ExecuteScalarAsync();
        }
        catch
        {
            // Metadata table doesn't exist or is incomplete
            info.SharpQLiteVersion = "Unknown";
        }

        info.Tables = await GetTableListAsync(connection);
        info.IndexCount = (await GetIndexListAsync(connection)).Count;
    }

    private async Task ReadSqlBackupMetadata(string backupFile, BackupInfo info)
    {
        // Parse SQL dump header for metadata
        var lines = File.ReadLines(backupFile).Take(20).ToList();
        var versionLine = lines.FirstOrDefault(l => l.Contains("SharpQLite"));
        if (versionLine != null)
        {
            // Extract version information from comment
            info.SharpQLiteVersion = "1.0.0"; // Default, could be extracted from comment
        }

        info.Tables = new List<string>(); // Would need to parse CREATE TABLE statements
        info.IndexCount = 0; // Would need to parse CREATE INDEX statements
    }

    private async Task ReadArchiveBackupMetadata(string backupFile, BackupInfo info)
    {
        // Extract metadata from archive
        using var archive = ZipFile.OpenRead(backupFile);
        var metadataEntry = archive.Entries.FirstOrDefault(e => e.Name == "metadata.json");
        if (metadataEntry != null)
        {
            using var reader = new StreamReader(metadataEntry.Open());
            var metadataJson = await reader.ReadToEndAsync();
            var metadata = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(metadataJson);

            if (metadata != null)
            {
                info.SharpQLiteVersion = metadata.GetValueOrDefault("version", "Unknown").ToString();
                info.SourceDatabase = metadata.GetValueOrDefault("sourceDatabase", "Unknown").ToString();
            }
        }
    }

    private async Task<bool> VerifyNativeBackupAsync(string backupFile)
    {
        try
        {
            using var connection = _factory.CreateConnection($"Data Source={backupFile}");
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            var result = (string)await command.ExecuteScalarAsync();

            return result.Contains("ok");
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> VerifySqlBackupAsync(string backupFile)
    {
        try
        {
            // Parse and validate SQL syntax
            var sqlContent = await File.ReadAllTextAsync(backupFile);
            var statements = SplitSqlStatements(sqlContent);

            // Basic syntax validation - could be enhanced
            return statements.Any() && sqlContent.Contains("CREATE TABLE");
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> VerifyArchiveBackupAsync(string backupFile)
    {
        try
        {
            using var archive = ZipFile.OpenRead(backupFile);
            return archive.Entries.Any(e => e.Name.EndsWith(".db") || e.Name.EndsWith(".sqlite"));
        }
        catch
        {
            return false;
        }
    }

    private async Task<BackupInfo?> GetLastBackupInfoAsync(string sourceDatabase)
    {
        // Implementation to find last backup for the database
        // This would typically check a backup registry or file naming convention
        return null;
    }

    private async Task<BackupInfo?> GetLastFullBackupInfoAsync(string sourceDatabase)
    {
        // Implementation to find last full backup for the database
        return null;
    }

    private async Task<List<string>> GetChangedTablesAsync(string sourceDatabase, DateTime? since)
    {
        // Implementation to detect changed tables since last backup
        // This would typically use triggers or journal analysis
        return new List<string>();
    }

    private async Task AnalyzeRestoredDatabaseAsync(string targetDatabase, RestoreResult result)
    {
        // Analyze the restored database
        using var connection = _factory.CreateConnection($"Data Source={targetDatabase}");
        await connection.OpenAsync();

        result.RestoredTables = await GetTableListAsync(connection);
        result.RestoredIndexes = await GetIndexListAsync(connection);
    }

    private async Task VerifyRestoredDatabaseAsync(string targetDatabase, RestoreResult result)
    {
        using var connection = _factory.CreateConnection($"Data Source={targetDatabase}");
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        var checkResult = (string)await command.ExecuteScalarAsync();

        result.IntegrityVerified = checkResult.Contains("ok");
    }

    private async Task RebuildIndexesAsync(string targetDatabase, RestoreResult result)
    {
        using var connection = _factory.CreateConnection($"Data Source={targetDatabase}");
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "REINDEX;";
        await command.ExecuteNonQueryAsync();
    }

    #endregion
}

/// <summary>
/// Options for backup operations.
/// </summary>
public class BackupOptions
{
    public BackupFormat Format { get; set; } = BackupFormat.Native;
    public CompressionType Compression { get; set; } = CompressionType.None;
    public bool Encrypt { get; set; }
    public string? Password { get; set; }
    public bool Verify { get; set; }
    public int? PageSize { get; set; }
    public bool Progress { get; set; }
    public List<string> IncludeTables { get; set; } = new();
    public List<string> ExcludeTables { get; set; } = new();
}

/// <summary>
/// Options for restore operations.
/// </summary>
public class RestoreOptions
{
    public bool Overwrite { get; set; }
    public string? Password { get; set; }
    public bool Verify { get; set; }
    public bool Analyze { get; set; }
    public bool Rebuild { get; set; }
    public List<string> IncludeTables { get; set; } = new();
    public List<string> ExcludeTables { get; set; } = new();
}