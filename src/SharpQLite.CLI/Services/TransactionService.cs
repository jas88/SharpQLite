using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Core.Exceptions;
using SharpQLite.CLI.Models;
using System.Data;
using System.Collections.Concurrent;

namespace SharpQLite.CLI.Services;

/// <summary>
/// Service for managing database transactions with enhanced features.
/// </summary>
public class TransactionService
{
    private readonly ILogger<TransactionService> _logger;
    private readonly SharpQLiteDatabaseFactory _factory;
    private readonly ConcurrentDictionary<string, TransactionInfo> _activeTransactions = new();

    public TransactionService(
        ILogger<TransactionService> logger,
        SharpQLiteDatabaseFactory factory)
    {
        _logger = logger;
        _factory = factory;
    }

    /// <summary>
    /// Begins a new transaction with the specified mode.
    /// </summary>
    public async Task<TransactionInfo> BeginTransactionAsync(string databasePath, TransactionMode mode, string? name = null)
    {
        var transactionId = name ?? $"txn_{Guid.NewGuid():N}";

        if (_activeTransactions.ContainsKey(transactionId))
        {
            throw new SharpQLiteException($"Transaction with name '{transactionId}' already exists");
        }

        var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        IDbTransaction? transaction = null;

        try
        {
            switch (mode)
            {
                case TransactionMode.Deferred:
                    transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
                    break;

                case TransactionMode.Immediate:
                    transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);
                    break;

                case TransactionMode.Exclusive:
                    transaction = connection.BeginTransaction(IsolationLevel.Serializable);
                    break;
            }

            var transactionInfo = new TransactionInfo
            {
                TransactionId = transactionId,
                DatabasePath = databasePath,
                Connection = connection,
                Transaction = transaction,
                Mode = mode,
                StartTime = DateTime.UtcNow,
                Savepoints = new List<string>()
            };

            _activeTransactions[transactionId] = transactionInfo;

            _logger.LogInformation("Transaction started: {TransactionId} on database: {DatabasePath} with mode: {Mode}",
                transactionId, databasePath, mode);

            return transactionInfo;
        }
        catch (Exception ex)
        {
            await connection.CloseAsync();
            throw new SharpQLiteException($"Failed to begin transaction: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Commits a transaction.
    /// </summary>
    public async Task CommitTransactionAsync(string databasePath, string? transactionName = null, bool force = false)
    {
        var transaction = await FindTransactionAsync(databasePath, transactionName);
        if (transaction == null)
        {
            throw new SharpQLiteException("No active transaction found");
        }

        try
        {
            // Check for any warnings before committing
            if (!force)
            {
                var warnings = await GetTransactionWarningsAsync(transaction);
                if (warnings.Any())
                {
                    throw new SharpQLiteException($"Transaction has warnings: {string.Join(", ", warnings)}. Use --force to commit anyway.");
                }
            }

            await transaction.Transaction!.CommitAsync();
            await transaction.Connection.CloseAsync();

            _activeTransactions.TryRemove(transaction.TransactionId, out _);

            _logger.LogInformation("Transaction committed: {TransactionId}", transaction.TransactionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to commit transaction: {TransactionId}", transaction.TransactionId);
            throw new SharpQLiteException($"Failed to commit transaction: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Rolls back a transaction.
    /// </summary>
    public async Task RollbackTransactionAsync(string databasePath, string? transactionName = null, string? savepointName = null)
    {
        var transaction = await FindTransactionAsync(databasePath, transactionName);
        if (transaction == null)
        {
            throw new SharpQLiteException("No active transaction found");
        }

        try
        {
            if (!string.IsNullOrEmpty(savepointName))
            {
                await RollbackToSavepointInternalAsync(transaction, savepointName);
            }
            else
            {
                await transaction.Transaction!.RollbackAsync();
                await transaction.Connection.CloseAsync();
                _activeTransactions.TryRemove(transaction.TransactionId, out _);
            }

            _logger.LogInformation("Transaction rolled back: {TransactionId} (Savepoint: {Savepoint})",
                transaction.TransactionId, savepointName ?? "Full");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rollback transaction: {TransactionId}", transaction.TransactionId);
            throw new SharpQLiteException($"Failed to rollback transaction: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Creates a savepoint within a transaction.
    /// </summary>
    public async Task CreateSavepointAsync(string databasePath, string savepointName)
    {
        var transaction = await FindActiveTransactionAsync(databasePath);
        if (transaction == null)
        {
            throw new SharpQLiteException("No active transaction found. Create a transaction first.");
        }

        try
        {
            using var command = transaction.Connection.CreateCommand();
            command.CommandText = $"SAVEPOINT {savepointName};";
            command.Transaction = transaction.Transaction;
            await command.ExecuteNonQueryAsync();

            transaction.Savepoints.Add(savepointName);

            _logger.LogInformation("Savepoint created: {SavepointName} in transaction: {TransactionId}",
                savepointName, transaction.TransactionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create savepoint: {SavepointName}", savepointName);
            throw new SharpQLiteException($"Failed to create savepoint: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Releases a savepoint.
    /// </summary>
    public async Task ReleaseSavepointAsync(string databasePath, string savepointName)
    {
        var transaction = await FindActiveTransactionAsync(databasePath);
        if (transaction == null)
        {
            throw new SharpQLiteException("No active transaction found");
        }

        if (!transaction.Savepoints.Contains(savepointName))
        {
            throw new SharpQLiteException($"Savepoint '{savepointName}' not found in transaction");
        }

        try
        {
            using var command = transaction.Connection.CreateCommand();
            command.CommandText = $"RELEASE SAVEPOINT {savepointName};";
            command.Transaction = transaction.Transaction;
            await command.ExecuteNonQueryAsync();

            transaction.Savepoints.Remove(savepointName);

            _logger.LogInformation("Savepoint released: {SavepointName} in transaction: {TransactionId}",
                savepointName, transaction.TransactionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to release savepoint: {SavepointName}", savepointName);
            throw new SharpQLiteException($"Failed to release savepoint: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Rolls back to a specific savepoint.
    /// </summary>
    public async Task RollbackToSavepointAsync(string databasePath, string savepointName)
    {
        var transaction = await FindActiveTransactionAsync(databasePath);
        if (transaction == null)
        {
            throw new SharpQLiteException("No active transaction found");
        }

        await RollbackToSavepointInternalAsync(transaction, savepointName);
    }

    /// <summary>
    /// Gets information about active transactions.
    /// </summary>
    public List<TransactionInfo> GetActiveTransactions()
    {
        return _activeTransactions.Values.ToList();
    }

    /// <summary>
    /// Gets information about transactions for a specific database.
    /// </summary>
    public List<TransactionInfo> GetActiveTransactions(string databasePath)
    {
        return _activeTransactions.Values
            .Where(t => t.DatabasePath == databasePath)
            .ToList();
    }

    /// <summary>
    /// Gets transaction statistics.
    /// </summary>
    public TransactionStatistics GetTransactionStatistics()
    {
        var activeTransactions = _activeTransactions.Values.ToList();

        return new TransactionStatistics
        {
            ActiveTransactionCount = activeTransactions.Count,
            TotalSavepointCount = activeTransactions.Sum(t => t.Savepoints.Count),
            LongestRunningTransaction = activeTransactions.Max(t => DateTime.UtcNow - t.StartTime),
            AverageTransactionDuration = activeTransactions.Any()
                ? activeTransactions.Average(t => DateTime.UtcNow - t.StartTime)
                : TimeSpan.Zero,
            TransactionsByDatabase = activeTransactions
                .GroupBy(t => t.DatabasePath)
                .ToDictionary(g => g.Key, g => g.Count()),
            TransactionsByMode = activeTransactions
                .GroupBy(t => t.Mode)
                .ToDictionary(g => g.Key, g => g.Count())
        };
    }

    #region Private Methods

    private async Task<TransactionInfo?> FindTransactionAsync(string databasePath, string? transactionName)
    {
        if (!string.IsNullOrEmpty(transactionName))
        {
            return _activeTransactions.TryGetValue(transactionName, out var transaction) ? transaction : null;
        }

        return await FindActiveTransactionAsync(databasePath);
    }

    private async Task<TransactionInfo?> FindActiveTransactionAsync(string databasePath)
    {
        var transactions = _activeTransactions.Values
            .Where(t => t.DatabasePath == databasePath)
            .ToList();

        if (transactions.Count == 0)
        {
            return null;
        }

        if (transactions.Count == 1)
        {
            return transactions.First();
        }

        // If multiple transactions exist, return the most recent one
        return transactions.OrderByDescending(t => t.StartTime).First();
    }

    private async Task<List<string>> GetTransactionWarningsAsync(TransactionInfo transaction)
    {
        var warnings = new List<string>();

        try
        {
            // Check transaction duration
            var duration = DateTime.UtcNow - transaction.StartTime;
            if (duration.TotalMinutes > 5)
            {
                warnings.Add($"Transaction has been active for {duration.TotalMinutes:F1} minutes");
            }

            // Check for uncommitted changes
            using var command = transaction.Connection.CreateCommand();
            command.CommandText = "SELECT changes();";
            command.Transaction = transaction.Transaction;
            var changes = Convert.ToInt64(await command.ExecuteScalarAsync());

            if (changes > 1000)
            {
                warnings.Add($"Transaction has {changes:N0} pending changes");
            }

            // Check savepoint depth
            if (transaction.Savepoints.Count > 10)
            {
                warnings.Add($"Transaction has {transaction.Savepoints.Count} nested savepoints");
            }

            // Check database locks (simplified check)
            command.CommandText = "PRAGMA lock_status;";
            try
            {
                var lockStatus = await command.ExecuteScalarAsync();
                if (lockStatus?.ToString() != "UNLOCKED")
                {
                    warnings.Add("Database is currently locked");
                }
            }
            catch
            {
                // PRAGMA lock_status might not be available in all SQLite versions
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get transaction warnings");
        }

        return warnings;
    }

    private async Task RollbackToSavepointInternalAsync(TransactionInfo transaction, string savepointName)
    {
        if (!transaction.Savepoints.Contains(savepointName))
        {
            throw new SharpQLiteException($"Savepoint '{savepointName}' not found in transaction");
        }

        using var command = transaction.Connection.CreateCommand();
        command.CommandText = $"ROLLBACK TO SAVEPOINT {savepointName};";
        command.Transaction = transaction.Transaction;
        await command.ExecuteNonQueryAsync();

        // Remove this savepoint and any savepoints created after it
        var savepointIndex = transaction.Savepoints.IndexOf(savepointName);
        var savepointsToRemove = transaction.Savepoints.Skip(savepointIndex + 1).ToList();
        foreach (var sp in savepointsToRemove)
        {
            transaction.Savepoints.Remove(sp);
        }

        _logger.LogInformation("Rolled back to savepoint: {SavepointName} in transaction: {TransactionId}",
            savepointName, transaction.TransactionId);
    }

    #endregion
}

/// <summary>
/// Information about an active transaction.
/// </summary>
public class TransactionInfo
{
    public string TransactionId { get; set; } = string.Empty;
    public string DatabasePath { get; set; } = string.Empty;
    public IDbConnection Connection { get; set; } = null!;
    public IDbTransaction? Transaction { get; set; }
    public TransactionMode Mode { get; set; }
    public DateTime StartTime { get; set; }
    public List<string> Savepoints { get; set; } = new();
    public TimeSpan Duration => DateTime.UtcNow - StartTime;
    public bool IsActive => Transaction != null && !Transaction.IsCompleted;
}

/// <summary>
/// Transaction statistics.
/// </summary>
public class TransactionStatistics
{
    public int ActiveTransactionCount { get; set; }
    public int TotalSavepointCount { get; set; }
    public TimeSpan LongestRunningTransaction { get; set; }
    public TimeSpan AverageTransactionDuration { get; set; }
    public Dictionary<string, int> TransactionsByDatabase { get; set; } = new();
    public Dictionary<TransactionMode, int> TransactionsByMode { get; set; } = new();
}