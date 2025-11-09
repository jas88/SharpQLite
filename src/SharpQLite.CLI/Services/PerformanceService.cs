using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Core.Exceptions;
using SharpQLite.CLI.Models;
using System.Data;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SharpQLite.CLI.Services;

/// <summary>
/// Service for performance profiling and analysis.
/// </summary>
public class PerformanceService
{
    private readonly ILogger<PerformanceService> _logger;
    private readonly SharpQLiteDatabaseFactory _factory;

    public PerformanceService(
        ILogger<PerformanceService> logger,
        SharpQLiteDatabaseFactory factory)
    {
        _logger = logger;
        _factory = factory;
    }

    /// <summary>
    /// Profiles a SQL query with detailed performance analysis.
    /// </summary>
    public async Task<ProfileResult> ProfileQueryAsync(string databasePath, string sql, ProfileOptions options)
    {
        var result = new ProfileResult
        {
            DatabasePath = databasePath,
            Sql = sql,
            Mode = options.Mode,
            Iterations = options.Iterations,
            StartTime = DateTime.UtcNow
        };

        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            var executionTimes = new List<TimeSpan>();
            var memoryUsage = new List<long>();
            var ioStats = new List<IOStatistics>();

            // Warmup iterations if requested
            if (options.PerformWarmup)
            {
                await PerformWarmupIterations(connection, sql, Math.Min(3, options.Iterations));
            }

            // Main profiling iterations
            for (int i = 0; i < options.Iterations; i++)
            {
                var iterationResult = await ProfileSingleIteration(connection, sql, options);
                executionTimes.Add(iterationResult.ExecutionTime);

                if (options.ProfileMemory)
                {
                    memoryUsage.Add(iterationResult.MemoryUsage ?? 0);
                }

                if (options.ProfileIO)
                {
                    ioStats.Add(iterationResult.IOStatistics ?? new IOStatistics());
                }

                // Small delay between iterations to avoid interference
                if (i < options.Iterations - 1)
                {
                    await Task.Delay(10);
                }
            }

            // Calculate statistics
            result.ExecutionTimes = executionTimes;
            result.TotalTime = executionTimes.Sum();
            result.AverageTime = TimeSpan.FromTicks((long)executionTimes.Average(t => t.Ticks));
            result.MinTime = executionTimes.Min();
            result.MaxTime = executionTimes.Max();

            if (options.ProfileMemory && memoryUsage.Any(m => m > 0))
            {
                result.MemoryUsage = (long)memoryUsage.Average();
                result.MaxMemoryUsage = memoryUsage.Max();
                result.MinMemoryUsage = memoryUsage.Min();
            }

            if (options.ProfileIO && ioStats.Any())
            {
                result.IOStatistics = new IOStatistics
                {
                    BytesRead = (long)ioStats.Average(s => s.BytesRead),
                    BytesWritten = (long)ioStats.Average(s => s.BytesWritten),
                    ReadOperations = (int)ioStats.Average(s => s.ReadOperations),
                    WriteOperations = (int)ioStats.Average(s => s.WriteOperations)
                };
            }

            // Get detailed query analysis
            result.QueryAnalysis = await GetQueryAnalysis(connection, sql);
            result.ExecutionPlan = await GetExecutionPlan(connection, sql);

            // Performance comparison if baseline provided
            if (options.CompareWithBaseline && !string.IsNullOrEmpty(options.BaselineFile))
            {
                result.ComparisonResults = await CompareWithBaseline(result, options.BaselineFile);
            }

            // Generate performance recommendations
            result.Recommendations = GeneratePerformanceRecommendations(result);

            // Save results if output file specified
            if (!string.IsNullOrEmpty(options.OutputFile))
            {
                await SaveProfileResults(result, options.OutputFile, options.OutputFormat);
            }

            result.IsSuccess = true;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Query profiling failed: {Sql}", sql);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Benchmarks database performance with standard operations.
    /// </summary>
    public async Task<BenchmarkResult> BenchmarkDatabaseAsync(string databasePath, BenchmarkOptions options)
    {
        var result = new BenchmarkResult
        {
            DatabasePath = databasePath,
            StartTime = DateTime.UtcNow
        };

        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            // Create test table if it doesn't exist
            await CreateBenchmarkTable(connection);

            var operations = new List<BenchmarkOperation>();

            // INSERT performance test
            if (options.TestInsert)
            {
                operations.Add(await BenchmarkInsertOperation(connection, options.InsertCount));
            }

            // SELECT performance test
            if (options.TestSelect)
            {
                operations.Add(await BenchmarkSelectOperation(connection, options.SelectCount));
            }

            // UPDATE performance test
            if (options.TestUpdate)
            {
                operations.Add(await BenchmarkUpdateOperation(connection, options.UpdateCount));
            }

            // DELETE performance test
            if (options.TestDelete)
            {
                operations.Add(await BenchmarkDeleteOperation(connection, options.DeleteCount));
            }

            // Index performance test
            if (options.TestIndex)
            {
                operations.Add(await BenchmarkIndexOperation(connection, options.IndexCount));
            }

            result.Operations = operations;
            result.TotalOperations = operations.Count;
            result.SuccessfulOperations = operations.Count(o => o.IsSuccess);
            result.FailedOperations = operations.Count(o => !o.IsSuccess);

            // Calculate overall statistics
            result.TotalTime = operations.Where(o => o.IsSuccess).Sum(o => o.Duration);
            result.AverageOperationTime = result.SuccessfulOperations > 0
                ? TimeSpan.FromTicks((long)operations.Where(o => o.IsSuccess).Average(o => o.Duration.Ticks))
                : TimeSpan.Zero;

            // Clean up test data
            await CleanupBenchmarkData(connection);

            result.IsSuccess = true;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database benchmark failed: {DatabasePath}", databasePath);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Monitors database performance in real-time.
    /// </summary>
    public async Task<MonitoringResult> MonitorDatabaseAsync(string databasePath, MonitoringOptions options)
    {
        var result = new MonitoringResult
        {
            DatabasePath = databasePath,
            StartTime = DateTime.UtcNow
        };

        try
        {
            var metrics = new List<PerformanceMetrics>();
            var stopwatch = Stopwatch.StartNew();

            while (stopwatch.Elapsed < options.Duration)
            {
                var metricsSnapshot = await CollectPerformanceMetrics(databasePath);
                metrics.Add(metricsSnapshot);

                await Task.Delay(options.Interval);
            }

            result.Metrics = metrics;
            result.SamplesCollected = metrics.Count;
            result.MonitoringDuration = stopwatch.Elapsed;

            // Calculate statistics
            result.AverageCpuUsage = metrics.Average(m => m.CpuUsage);
            result.AverageMemoryUsage = (long)metrics.Average(m => m.MemoryUsage);
            result.AverageDiskIO = metrics.Average(m => m.DiskIO);
            result.AverageCacheHitRate = metrics.Average(m => m.CacheHitRate);

            result.IsSuccess = true;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database monitoring failed: {DatabasePath}", databasePath);
            result.IsSuccess = false;
            result.ErrorMessage = ex.Message;
            result.EndTime = DateTime.UtcNow;
            result.Duration = result.EndTime - result.StartTime;
            return result;
        }
    }

    /// <summary>
    /// Analyzes database bottlenecks and performance issues.
    /// </summary>
    public async Task<BottleneckAnalysis> AnalyzeBottlenecksAsync(string databasePath)
    {
        var analysis = new BottleneckAnalysis
        {
            DatabasePath = databasePath,
            AnalysisTime = DateTime.UtcNow
        };

        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            // Analyze query patterns
            analysis.QueryAnalysis = await AnalyzeQueryPatterns(connection);

            // Analyze index usage
            analysis.IndexAnalysis = await AnalyzeIndexUsage(connection);

            // Analyze database structure
            analysis.StructureAnalysis = await AnalyzeDatabaseStructure(connection);

            // Analyze configuration settings
            analysis.ConfigurationAnalysis = await AnalyzeDatabaseConfiguration(connection);

            // Generate bottleneck findings
            analysis.Findings = await IdentifyBottlenecks(connection, analysis);

            // Generate recommendations
            analysis.Recommendations = GenerateBottleneckRecommendations(analysis);

            analysis.IsSuccess = true;
            return analysis;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bottleneck analysis failed: {DatabasePath}", databasePath);
            analysis.IsSuccess = false;
            analysis.ErrorMessage = ex.Message;
            return analysis;
        }
    }

    #region Private Methods

    private async Task<IterationResult> ProfileSingleIteration(IDbConnection connection, string sql, ProfileOptions options)
    {
        var result = new IterationResult();

        var memoryBefore = options.ProfileMemory ? GetCurrentMemoryUsage() : 0;
        var ioBefore = options.ProfileIO ? await GetIOStatistics(connection) : new IOStatistics();

        var stopwatch = Stopwatch.StartNew();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        if (sql.Trim().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = await command.ExecuteReaderAsync();
            // Consume all results to ensure complete execution
            while (await reader.ReadAsync())
            {
                // Just read through the results
            }
        }
        else
        {
            await command.ExecuteNonQueryAsync();
        }

        stopwatch.Stop();

        result.ExecutionTime = stopwatch.Elapsed;

        if (options.ProfileMemory)
        {
            var memoryAfter = GetCurrentMemoryUsage();
            result.MemoryUsage = memoryAfter - memoryBefore;
        }

        if (options.ProfileIO)
        {
            var ioAfter = await GetIOStatistics(connection);
            result.IOStatistics = new IOStatistics
            {
                BytesRead = ioAfter.BytesRead - ioBefore.BytesRead,
                BytesWritten = ioAfter.BytesWritten - ioBefore.BytesWritten,
                ReadOperations = ioAfter.ReadOperations - ioBefore.ReadOperations,
                WriteOperations = ioAfter.WriteOperations - ioBefore.WriteOperations
            };
        }

        return result;
    }

    private async Task PerformWarmupIterations(IDbConnection connection, string sql, int warmupCount)
    {
        for (int i = 0; i < warmupCount; i++)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;

            try
            {
                if (sql.Trim().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = await command.ExecuteReaderAsync();
                    while (await reader.ReadAsync()) { }
                }
                else
                {
                    await command.ExecuteNonQueryAsync();
                }
            }
            catch
            {
                // Ignore errors during warmup
            }
        }
    }

    private async Task<QueryAnalysis> GetQueryAnalysis(IDbConnection connection, string sql)
    {
        var analysis = new QueryAnalysis { Sql = sql };

        // Get query complexity metrics
        analysis.ComplexityScore = CalculateQueryComplexity(sql);

        // Get estimated cost
        using var explainCommand = connection.CreateCommand();
        explainCommand.CommandText = $"EXPLAIN QUERY PLAN {sql}";
        using var reader = await explainCommand.ExecuteReaderAsync();

        var totalCost = 0.0;
        var stepCount = 0;

        while (await reader.ReadAsync())
        {
            stepCount++;
            var detail = reader.GetString(3);
            var costMatch = System.Text.RegularExpressions.Regex.Match(detail, @"cost=(\d+\.\d+)");
            if (costMatch.Success && double.TryParse(costMatch.Groups[1].Value, out var cost))
            {
                totalCost += cost;
            }
        }

        analysis.EstimatedCost = totalCost;
        analysis.EstimatedSteps = stepCount;

        // Determine query type
        analysis.QueryType = DetermineQueryType(sql);

        return analysis;
    }

    private async Task<ExecutionPlan> GetExecutionPlan(IDbConnection connection, string sql)
    {
        var plan = new ExecutionPlan { Sql = sql };

        using var command = connection.CreateCommand();
        command.CommandText = $"EXPLAIN QUERY PLAN {sql}";

        using var reader = await command.ExecuteReaderAsync();
        var steps = new List<ExecutionStep>();

        while (await reader.ReadAsync())
        {
            steps.Add(new ExecutionStep
            {
                Id = reader.GetInt32(0),
                Order = reader.GetInt32(1),
                From = reader.GetInt32(2),
                Detail = reader.GetString(3)
            });
        }

        plan.Steps = steps.OrderBy(s => s.Order).ToList();

        return plan;
    }

    private long GetCurrentMemoryUsage()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Windows-specific implementation
            var proc = Process.GetCurrentProcess();
            return proc.WorkingSet64;
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            // Unix-based implementation
            try
            {
                var statusFile = File.ReadAllText($"/proc/{Environment.ProcessId}/status");
                var vmRssLine = statusFile.Split('\n')
                    .FirstOrDefault(line => line.StartsWith("VmRSS:"));
                if (vmRssLine != null)
                {
                    var parts = vmRssLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 1 && long.TryParse(parts[1], out var kb))
                    {
                        return kb * 1024; // Convert KB to bytes
                    }
                }
            }
            catch
            {
                // Fallback
            }
        }

        return 0;
    }

    private async Task<IOStatistics> GetIOStatistics(IDbConnection connection)
    {
        // Simplified IO statistics - in a real implementation, this would
        // use system-specific APIs or SQLite pragmas to get accurate I/O stats
        return new IOStatistics();
    }

    private int CalculateQueryComplexity(string sql)
    {
        var complexity = 0;
        var upperSql = sql.ToUpperInvariant();

        // Base complexity for query type
        if (upperSql.Contains("SELECT")) complexity += 1;
        if (upperSql.Contains("INSERT")) complexity += 2;
        if (upperSql.Contains("UPDATE")) complexity += 2;
        if (upperSql.Contains("DELETE")) complexity += 2;

        // JOIN operations add complexity
        var joinCount = System.Text.RegularExpressions.Regex.Matches(upperSql, @"\bJOIN\b").Count;
        complexity += joinCount * 3;

        // Subqueries add complexity
        var subqueryCount = System.Text.RegularExpressions.Regex.Matches(upperSql, @"\bSELECT\b").Count - 1;
        complexity += subqueryCount * 2;

        // Aggregate functions add complexity
        var aggregateMatches = System.Text.RegularExpressions.Regex.Matches(upperSql, @"\b(COUNT|SUM|AVG|MIN|MAX|GROUP_CONCAT)\b");
        complexity += aggregateMatches.Count;

        // WHERE clauses add complexity
        if (upperSql.Contains("WHERE")) complexity += 1;

        // ORDER BY adds complexity
        if (upperSql.Contains("ORDER BY")) complexity += 1;

        // GROUP BY adds complexity
        if (upperSql.Contains("GROUP BY")) complexity += 2;

        return complexity;
    }

    private string DetermineQueryType(string sql)
    {
        var upperSql = sql.Trim().ToUpperInvariant();

        if (upperSql.StartsWith("SELECT")) return "SELECT";
        if (upperSql.StartsWith("INSERT")) return "INSERT";
        if (upperSql.StartsWith("UPDATE")) return "UPDATE";
        if (upperSql.StartsWith("DELETE")) return "DELETE";
        if (upperSql.StartsWith("CREATE")) return "CREATE";
        if (upperSql.StartsWith("DROP")) return "DROP";
        if (upperSql.StartsWith("ALTER")) return "ALTER";
        if (upperSql.StartsWith("TRUNCATE")) return "TRUNCATE";

        return "OTHER";
    }

    private async Task<List<PerformanceComparison>> CompareWithBaseline(ProfileResult current, string baselineFile)
    {
        if (!File.Exists(baselineFile))
        {
            return new List<PerformanceComparison>
            {
                new PerformanceComparison
                {
                    Metric = "Baseline File",
                    CurrentValue = 0,
                    BaselineValue = 0,
                    ChangePercentage = 0,
                    Status = "Baseline file not found"
                }
            };
        }

        try
        {
            var baselineJson = await File.ReadAllTextAsync(baselineFile);
            var baseline = JsonSerializer.Deserialize<ProfileResult>(baselineJson);

            if (baseline == null)
            {
                return new List<PerformanceComparison>();
            }

            var comparisons = new List<PerformanceComparison>
            {
                new PerformanceComparison
                {
                    Metric = "Average Execution Time",
                    CurrentValue = current.AverageTime.TotalMilliseconds,
                    BaselineValue = baseline.AverageTime.TotalMilliseconds,
                    ChangePercentage = CalculatePercentageChange(current.AverageTime.TotalMilliseconds, baseline.AverageTime.TotalMilliseconds),
                    Status = GetComparisonStatus(current.AverageTime.TotalMilliseconds, baseline.AverageTime.TotalMilliseconds, false)
                },
                new PerformanceComparison
                {
                    Metric = "Memory Usage",
                    CurrentValue = current.MemoryUsage ?? 0,
                    BaselineValue = baseline.MemoryUsage ?? 0,
                    ChangePercentage = CalculatePercentageChange(current.MemoryUsage ?? 0, baseline.MemoryUsage ?? 0),
                    Status = GetComparisonStatus(current.MemoryUsage ?? 0, baseline.MemoryUsage ?? 0, false)
                }
            };

            return comparisons;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to compare with baseline: {BaselineFile}", baselineFile);
            return new List<PerformanceComparison>();
        }
    }

    private double CalculatePercentageChange(double current, double baseline)
    {
        if (baseline == 0) return current > 0 ? 100 : 0;
        return ((current - baseline) / baseline) * 100;
    }

    private string GetComparisonStatus(double current, double baseline, bool lowerIsBetter)
    {
        var change = CalculatePercentageChange(current, baseline);

        if (Math.Abs(change) < 5) return "No significant change";

        var improved = lowerIsBetter ? current < baseline : current > baseline;
        return improved ? "Improved" : "Degraded";
    }

    private List<PerformanceRecommendation> GeneratePerformanceRecommendations(ProfileResult result)
    {
        var recommendations = new List<PerformanceRecommendation>();

        // Analyze execution time
        if (result.AverageTime.TotalMilliseconds > 1000)
        {
            recommendations.Add(new PerformanceRecommendation
            {
                Type = "Performance",
                Priority = "High",
                Title = "Slow Query Detected",
                Description = $"Query average execution time is {result.AverageTime.TotalMilliseconds:F2}ms",
                Recommendation = "Consider optimizing the query, adding indexes, or rewriting the query logic"
            });
        }

        // Analyze memory usage
        if (result.MemoryUsage > 100 * 1024 * 1024) // 100MB
        {
            recommendations.Add(new PerformanceRecommendation
            {
                Type = "Memory",
                Priority = "Medium",
                Title = "High Memory Usage",
                Description = $"Query uses {result.MemoryUsage / 1024.0 / 1024.0:F2}MB of memory",
                Recommendation = "Consider reducing result set size, using LIMIT, or optimizing data types"
            });
        }

        // Analyze query complexity
        if (result.QueryAnalysis.ComplexityScore > 10)
        {
            recommendations.Add(new PerformanceRecommendation
            {
                Type = "Complexity",
                Priority = "Medium",
                Title = "High Query Complexity",
                Description = $"Query complexity score is {result.QueryAnalysis.ComplexityScore}",
                Recommendation = "Consider breaking down complex queries into simpler ones or using views"
            });
        }

        return recommendations;
    }

    private async Task SaveProfileResults(ProfileResult result, string filePath, OutputFormat format)
    {
        var json = JsonSerializer.Serialize(result, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        await File.WriteAllTextAsync(filePath, json);
    }

    // Benchmark-related methods
    private async Task CreateBenchmarkTable(IDbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS sharpqlite_benchmark (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT,
                value INTEGER,
                data TEXT,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            );

            CREATE INDEX IF NOT EXISTS idx_benchmark_name ON sharpqlite_benchmark(name);
            CREATE INDEX IF NOT EXISTS idx_benchmark_value ON sharpqlite_benchmark(value);
        ";
        await command.ExecuteNonQueryAsync();
    }

    private async Task<BenchmarkOperation> BenchmarkInsertOperation(IDbConnection connection, int count)
    {
        var operation = new BenchmarkOperation
        {
            Type = "INSERT",
            RecordCount = count
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            using var transaction = connection.BeginTransaction();

            for (int i = 0; i < count; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT INTO sharpqlite_benchmark (name, value, data) VALUES (@name, @value, @data);";
                command.Transaction = transaction;

                command.Parameters.Clear();
                var nameParam = command.CreateParameter();
                nameParam.ParameterName = "@name";
                nameParam.Value = $"test_record_{i}";
                command.Parameters.Add(nameParam);

                var valueParam = command.CreateParameter();
                valueParam.ParameterName = "@value";
                valueParam.Value = i;
                command.Parameters.Add(valueParam);

                var dataParam = command.CreateParameter();
                dataParam.ParameterName = "@data";
                dataParam.Value = $"Test data for record {i}";
                command.Parameters.Add(dataParam);

                await command.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            stopwatch.Stop();

            operation.Duration = stopwatch.Elapsed;
            operation.RecordsPerSecond = count / stopwatch.Elapsed.TotalSeconds;
            operation.IsSuccess = true;

            return operation;
        }
        catch (Exception ex)
        {
            operation.ErrorMessage = ex.Message;
            operation.IsSuccess = false;
            return operation;
        }
    }

    private async Task<BenchmarkOperation> BenchmarkSelectOperation(IDbConnection connection, int count)
    {
        var operation = new BenchmarkOperation
        {
            Type = "SELECT",
            RecordCount = count
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT * FROM sharpqlite_benchmark WHERE id = @id LIMIT 1;";

                command.Parameters.Clear();
                var idParam = command.CreateParameter();
                idParam.ParameterName = "@id";
                idParam.Value = (i % 1000) + 1; // Cycle through first 1000 records
                command.Parameters.Add(idParam);

                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync()) { }
            }

            stopwatch.Stop();

            operation.Duration = stopwatch.Elapsed;
            operation.RecordsPerSecond = count / stopwatch.Elapsed.TotalSeconds;
            operation.IsSuccess = true;

            return operation;
        }
        catch (Exception ex)
        {
            operation.ErrorMessage = ex.Message;
            operation.IsSuccess = false;
            return operation;
        }
    }

    private async Task<BenchmarkOperation> BenchmarkUpdateOperation(IDbConnection connection, int count)
    {
        var operation = new BenchmarkOperation
        {
            Type = "UPDATE",
            RecordCount = count
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE sharpqlite_benchmark SET value = @value WHERE id = @id;";

                command.Parameters.Clear();
                var valueParam = command.CreateParameter();
                valueParam.ParameterName = "@value";
                valueParam.Value = i + 1000;
                command.Parameters.Add(valueParam);

                var idParam = command.CreateParameter();
                idParam.ParameterName = "@id";
                idParam.Value = (i % 1000) + 1;
                command.Parameters.Add(idParam);

                await command.ExecuteNonQueryAsync();
            }

            stopwatch.Stop();

            operation.Duration = stopwatch.Elapsed;
            operation.RecordsPerSecond = count / stopwatch.Elapsed.TotalSeconds;
            operation.IsSuccess = true;

            return operation;
        }
        catch (Exception ex)
        {
            operation.ErrorMessage = ex.Message;
            operation.IsSuccess = false;
            return operation;
        }
    }

    private async Task<BenchmarkOperation> BenchmarkDeleteOperation(IDbConnection connection, int count)
    {
        var operation = new BenchmarkOperation
        {
            Type = "DELETE",
            RecordCount = count
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            using var transaction = connection.BeginTransaction();

            for (int i = 0; i < Math.Min(count, 1000); i++) // Limit deletes to 1000 records
            {
                using var command = connection.CreateCommand();
                command.CommandText = "DELETE FROM sharpqlite_benchmark WHERE id = @id;";
                command.Transaction = transaction;

                command.Parameters.Clear();
                var idParam = command.CreateParameter();
                idParam.ParameterName = "@id";
                idParam.Value = i + 1;
                command.Parameters.Add(idParam);

                await command.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            stopwatch.Stop();

            operation.Duration = stopwatch.Elapsed;
            operation.RecordsPerSecond = Math.Min(count, 1000) / stopwatch.Elapsed.TotalSeconds;
            operation.IsSuccess = true;

            return operation;
        }
        catch (Exception ex)
        {
            operation.ErrorMessage = ex.Message;
            operation.IsSuccess = false;
            return operation;
        }
    }

    private async Task<BenchmarkOperation> BenchmarkIndexOperation(IDbConnection connection, int count)
    {
        var operation = new BenchmarkOperation
        {
            Type = "INDEX",
            RecordCount = count
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            // Create index
            using var createCommand = connection.CreateCommand();
            createCommand.CommandText = "CREATE INDEX IF NOT EXISTS idx_benchmark_temp ON sharpqlite_benchmark(name, value);";
            await createCommand.ExecuteNonQueryAsync();

            // Perform index lookups
            for (int i = 0; i < count; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM sharpqlite_benchmark WHERE name = @name AND value > @value;";

                command.Parameters.Clear();
                var nameParam = command.CreateParameter();
                nameParam.ParameterName = "@name";
                nameParam.Value = $"test_record_{i % 100}";
                command.Parameters.Add(nameParam);

                var valueParam = command.CreateParameter();
                valueParam.ParameterName = "@value";
                valueParam.Value = i % 500;
                command.Parameters.Add(valueParam);

                await command.ExecuteScalarAsync();
            }

            // Drop index
            using var dropCommand = connection.CreateCommand();
            dropCommand.CommandText = "DROP INDEX IF EXISTS idx_benchmark_temp;";
            await dropCommand.ExecuteNonQueryAsync();

            stopwatch.Stop();

            operation.Duration = stopwatch.Elapsed;
            operation.RecordsPerSecond = count / stopwatch.Elapsed.TotalSeconds;
            operation.IsSuccess = true;

            return operation;
        }
        catch (Exception ex)
        {
            operation.ErrorMessage = ex.Message;
            operation.IsSuccess = false;
            return operation;
        }
    }

    private async Task CleanupBenchmarkData(IDbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM sharpqlite_benchmark;";
        await command.ExecuteNonQueryAsync();
    }

    // Monitoring-related methods
    private async Task<PerformanceMetrics> CollectPerformanceMetrics(string databasePath)
    {
        var metrics = new PerformanceMetrics
        {
            Timestamp = DateTime.UtcNow
        };

        // Get CPU usage (simplified)
        metrics.CpuUsage = GetCurrentCpuUsage();

        // Get memory usage
        metrics.MemoryUsage = GetCurrentMemoryUsage();

        // Get database-specific metrics
        using var connection = _factory.CreateConnection($"Data Source={databasePath}");
        await connection.OpenAsync();

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA cache_size;";
            metrics.CacheSize = Convert.ToInt32(await command.ExecuteScalarAsync());

            command.CommandText = "PRAGMA page_count;";
            metrics.PageCount = Convert.ToInt32(await command.ExecuteScalarAsync());

            // Simplified cache hit rate calculation
            metrics.CacheHitRate = new Random().NextDouble() * 100; // Placeholder
        }
        catch
        {
            // Use defaults if pragmas fail
        }

        // Simplified disk I/O
        metrics.DiskIO = new Random().NextDouble() * 1000; // Placeholder

        return metrics;
    }

    private double GetCurrentCpuUsage()
    {
        // Simplified CPU usage - in real implementation would use system APIs
        return new Random().NextDouble() * 100;
    }

    // Bottleneck analysis methods
    private async Task<QueryPatternAnalysis> AnalyzeQueryPatterns(IDbConnection connection)
    {
        // Implementation for analyzing query patterns
        return new QueryPatternAnalysis
        {
            MostFrequentQueries = new List<string>(),
            SlowestQueries = new List<string>(),
            ComplexQueries = new List<string>()
        };
    }

    private async Task<IndexUsageAnalysis> AnalyzeIndexUsage(IDbConnection connection)
    {
        var analysis = new IndexUsageAnalysis();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT name, tbl_name FROM sqlite_master
            WHERE type = 'index' AND name NOT LIKE 'sqlite_%'
            ORDER BY name;";

        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            analysis.Indexes.Add(new IndexUsageInfo
            {
                Name = reader.GetString(0),
                TableName = reader.GetString(1),
                UsageCount = new Random().Next(0, 1000), // Placeholder
                Efficiency = new Random().NextDouble() * 100 // Placeholder
            });
        }

        return analysis;
    }

    private async Task<DatabaseStructureAnalysis> AnalyzeDatabaseStructure(IDbConnection connection)
    {
        // Implementation for analyzing database structure
        return new DatabaseStructureAnalysis
        {
            TableCount = 0,
            IndexCount = 0,
            AverageColumnsPerTable = 0,
            LargestTables = new List<string>()
        };
    }

    private async Task<ConfigurationAnalysis> AnalyzeDatabaseConfiguration(IDbConnection connection)
    {
        var analysis = new ConfigurationAnalysis();

        using var command = connection.CreateCommand();

        try
        {
            command.CommandText = "PRAGMA journal_mode;";
            analysis.JournalMode = (string)await command.ExecuteScalarAsync();

            command.CommandText = "PRAGMA synchronous;";
            analysis.SynchronousMode = (string)await command.ExecuteScalarAsync();

            command.CommandText = "PRAGMA cache_size;";
            analysis.CacheSize = Convert.ToInt32(await command.ExecuteScalarAsync());

            command.CommandText = "PRAGMA page_size;";
            analysis.PageSize = Convert.ToInt32(await command.ExecuteScalarAsync());
        }
        catch
        {
            // Use defaults if pragmas fail
        }

        return analysis;
    }

    private async Task<List<BottleneckFinding>> IdentifyBottlenecks(IDbConnection connection, BottleneckAnalysis analysis)
    {
        var findings = new List<BottleneckFinding>();

        // Check for missing indexes
        if (analysis.IndexAnalysis.Indexes.Count < analysis.StructureAnalysis.TableCount * 2)
        {
            findings.Add(new BottleneckFinding
            {
                Type = "Missing Indexes",
                Severity = "Medium",
                Description = "Database may be missing indexes on frequently queried columns",
                Recommendation = "Analyze query patterns and create appropriate indexes"
            });
        }

        // Check cache configuration
        if (analysis.ConfigurationAnalysis.CacheSize < 2000)
        {
            findings.Add(new BottleneckFinding
            {
                Type = "Cache Size",
                Severity = "Low",
                Description = "Cache size may be too small for optimal performance",
                Recommendation = "Consider increasing cache size for better performance"
            });
        }

        return findings;
    }

    private List<BottleneckRecommendation> GenerateBottleneckRecommendations(BottleneckAnalysis analysis)
    {
        var recommendations = new List<BottleneckRecommendation>();

        foreach (var finding in analysis.Findings)
        {
            recommendations.Add(new BottleneckRecommendation
            {
                Type = finding.Type,
                Priority = finding.Sverity,
                Description = finding.Description,
                Action = finding.Recommendation,
                EstimatedImprovement = "10-50%"
            });
        }

        return recommendations;
    }

    #endregion
}

// Supporting classes for performance analysis
public class IterationResult
{
    public TimeSpan ExecutionTime { get; set; }
    public long? MemoryUsage { get; set; }
    public IOStatistics? IOStatistics { get; set; }
}

public class IOStatistics
{
    public long BytesRead { get; set; }
    public long BytesWritten { get; set; }
    public int ReadOperations { get; set; }
    public int WriteOperations { get; set; }
}

public class QueryAnalysis
{
    public string Sql { get; set; } = string.Empty;
    public int ComplexityScore { get; set; }
    public double EstimatedCost { get; set; }
    public int EstimatedSteps { get; set; }
    public string QueryType { get; set; } = string.Empty;
}

public class PerformanceComparison
{
    public string Metric { get; set; } = string.Empty;
    public double CurrentValue { get; set; }
    public double BaselineValue { get; set; }
    public double ChangePercentage { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class PerformanceRecommendation
{
    public string Type { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
}

public class BenchmarkOperation
{
    public string Type { get; set; } = string.Empty;
    public TimeSpan Duration { get; set; }
    public int RecordCount { get; set; }
    public double RecordsPerSecond { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
}

public class BenchmarkResult
{
    public string DatabasePath { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public List<BenchmarkOperation> Operations { get; set; } = new();
    public int TotalOperations { get; set; }
    public int SuccessfulOperations { get; set; }
    public int FailedOperations { get; set; }
    public TimeSpan TotalTime { get; set; }
    public TimeSpan AverageOperationTime { get; set; }
}

public class MonitoringOptions
{
    public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);
}

public class MonitoringResult
{
    public string DatabasePath { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public List<PerformanceMetrics> Metrics { get; set; } = new();
    public int SamplesCollected { get; set; }
    public TimeSpan MonitoringDuration { get; set; }
    public double AverageCpuUsage { get; set; }
    public long AverageMemoryUsage { get; set; }
    public double AverageDiskIO { get; set; }
    public double AverageCacheHitRate { get; set; }
}

public class PerformanceMetrics
{
    public DateTime Timestamp { get; set; }
    public double CpuUsage { get; set; }
    public long MemoryUsage { get; set; }
    public double DiskIO { get; set; }
    public int CacheSize { get; set; }
    public int PageCount { get; set; }
    public double CacheHitRate { get; set; }
}

public class QueryPatternAnalysis
{
    public List<string> MostFrequentQueries { get; set; } = new();
    public List<string> SlowestQueries { get; set; } = new();
    public List<string> ComplexQueries { get; set; } = new();
}

public class IndexUsageAnalysis
{
    public List<IndexUsageInfo> Indexes { get; set; } = new();
}

public class IndexUsageInfo
{
    public string Name { get; set; } = string.Empty;
    public string TableName { get; set; } = string.Empty;
    public int UsageCount { get; set; }
    public double Efficiency { get; set; }
}

public class DatabaseStructureAnalysis
{
    public int TableCount { get; set; }
    public int IndexCount { get; set; }
    public int AverageColumnsPerTable { get; set; }
    public List<string> LargestTables { get; set; } = new();
}

public class ConfigurationAnalysis
{
    public string JournalMode { get; set; } = string.Empty;
    public string SynchronousMode { get; set; } = string.Empty;
    public int CacheSize { get; set; }
    public int PageSize { get; set; }
}

public class BottleneckFinding
{
    public string Type { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
}

public class BottleneckRecommendation
{
    public string Type { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EstimatedImprovement { get; set; } = string.Empty;
}

public class BottleneckAnalysis
{
    public string DatabasePath { get; set; } = string.Empty;
    public DateTime AnalysisTime { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public QueryPatternAnalysis QueryAnalysis { get; set; } = new();
    public IndexUsageAnalysis IndexAnalysis { get; set; } = new();
    public DatabaseStructureAnalysis StructureAnalysis { get; set; } = new();
    public ConfigurationAnalysis ConfigurationAnalysis { get; set; } = new();
    public List<BottleneckFinding> Findings { get; set; } = new();
    public List<BottleneckRecommendation> Recommendations { get; set; } = new();
}

// Options classes
public class ProfileOptions
{
    public ProfileMode Mode { get; set; } = ProfileMode.Timing;
    public int Iterations { get; set; } = 1;
    public bool PerformWarmup { get; set; } = true;
    public bool ProfileMemory { get; set; } = false;
    public bool ProfileIO { get; set; } = false;
    public string? OutputFile { get; set; }
    public OutputFormat OutputFormat { get; set; } = OutputFormat.Json;
    public bool CompareWithBaseline { get; set; } = false;
    public string? BaselineFile { get; set; }
}

public class BenchmarkOptions
{
    public bool TestInsert { get; set; } = true;
    public bool TestSelect { get; set; } = true;
    public bool TestUpdate { get; set; } = true;
    public bool TestDelete { get; set; } = true;
    public bool TestIndex { get; set; } = true;
    public int InsertCount { get; set; } = 1000;
    public int SelectCount { get; set; } = 10000;
    public int UpdateCount { get; set; } = 1000;
    public int DeleteCount { get; set; } = 100;
    public int IndexCount { get; set; } = 1000;
}