using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.BTree;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.BTree.Tests;

/// <summary>
/// B-Tree stress testing for extreme conditions and edge cases
/// Tests concurrent operations, memory pressure, large datasets, and resource exhaustion
/// </summary>
public class BTreeStressTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<BTreeStressTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public BTreeStressTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<BTreeStressTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    [Fact]
    public async Task StressTest_HighConcurrency_ShouldMaintainDataIntegrity()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE stress_test (
                id INTEGER PRIMARY KEY,
                thread_id INTEGER,
                operation_type TEXT,
                data TEXT,
                timestamp INTEGER
            )");

        const int threadCount = 50;
        const int operationsPerThread = 2000;
        const int totalOperations = threadCount * operationsPerThread;

        var operations = new ConcurrentBag<(int ThreadId, int OperationId, string Operation, bool Success)>();
        var errors = new ConcurrentBag<Exception>();
        var barrier = new Barrier(threadCount);

        // Act - High concurrency test with mixed operations
        var tasks = Enumerable.Range(0, threadCount).Select(threadId => Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait(); // Synchronize start
                
                for (int i = 0; i < operationsPerThread; i++)
                {
                    var operationId = threadId * operationsPerThread + i;
                    var operation = i % 5 switch
                    {
                        0 => "INSERT",
                        1 => "UPDATE",
                        2 => "SELECT",
                        3 => "DELETE",
                        4 => "INSERT_UPDATE_DELETE",
                        _ => "INSERT"
                    };

                    try
                    {
                        bool success = await ExecuteOperation(db, operationId, threadId, operation);
                        operations.Add((threadId, operationId, operation, success));
                    }
                    catch (Exception ex)
                    {
                        errors.Add(ex);
                        operations.Add((threadId, operationId, operation, false));
                    }

                    // Small random delay to simulate real-world usage
                    if (i % 100 == 0)
                    {
                        await Task.Delay(Random.Shared.Next(1, 5));
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        })).ToArray();

        await Task.WhenAll(tasks);

        // Assert
        _output.WriteLine($"Concurrency stress test completed:");
        _output.WriteLine($"  Total operations: {totalOperations}");
        _output.WriteLine($"  Successful operations: {operations.Count(o => o.Success)}");
        _output.WriteLine($"  Failed operations: {operations.Count(o => !o.Success)}");
        _output.WriteLine($"  Errors encountered: {errors.Count}");

        if (!errors.IsEmpty)
        {
            _output.WriteLine($"Error summary: {string.Join("; ", errors.Take(5).Select(e => e.Message))}");
        }

        // Should have minimal errors under normal conditions
        var errorRate = (double)errors.Count / totalOperations;
        Assert.True(errorRate < 0.01, $"Error rate too high: {errorRate:P2}");

        // Verify data integrity
        var recordCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM stress_test");
        _output.WriteLine($"Final record count: {recordCount[0]}");

        // Verify no duplicate primary keys
        var duplicateKeys = await db.QueryAsync(@"
            SELECT id, COUNT(*) as cnt 
            FROM stress_test 
            GROUP BY id 
            HAVING cnt > 1");
        
        Assert.Empty(duplicateKeys, "Duplicate primary keys found");

        // Test database integrity after stress test
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());
    }

    [Fact]
    public async Task StressTest_MemoryPressure_ShouldHandleGracefully()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 128);
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE memory_stress_test (
                id INTEGER PRIMARY KEY,
                data_chunk BLOB,
                metadata TEXT,
                size_kb INTEGER
            )");

        const int recordCount = 20000;
        const int chunkSize = 4096; // 4KB chunks
        var memoryStats = new List<(int RecordCount, long MemoryUsage, TimeSpan Elapsed)>();
        var errors = new ConcurrentBag<Exception>();

        // Act - Gradually increase memory pressure
        var measurement = PerformanceMeasurement.Start();
        
        for (int i = 1; i <= recordCount; i++)
        {
            try
            {
                var chunk = new byte[chunkSize];
                Random.Shared.NextBytes(chunk);
                var metadata = $"record_{i}_metadata_{new string('x', 100)}";
                
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO memory_stress_test (id, data_chunk, metadata, size_kb) VALUES (@id, @chunk, @metadata, @size_kb)",
                    new[]
                    {
                        ("@id", i),
                        ("@chunk", chunk),
                        ("@metadata", metadata),
                        ("@size_kb", chunkSize / 1024)
                    });

                // Monitor memory usage
                if (i % 1000 == 0)
                {
                    var currentMemory = GC.GetTotalMemory(false);
                    memoryStats.Add((i, currentMemory, measurement.Elapsed));
                    
                    _output.WriteLine($"Memory at {i} records: {currentMemory / 1024.0 / 1024.0:F2} MB");

                    // Force garbage collection periodically
                    if (i % 5000 == 0)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                    }
                }

                // Simulate memory pressure with occasional large allocations
                if (i % 500 == 0)
                {
                    _ = new byte[1024 * 1024]; // 1MB allocation
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex);
                _output.WriteLine($"Error at record {i}: {ex.Message}");
            }
        }

        measurement.Stop();

        // Assert
        _output.WriteLine($"Memory stress test completed:");
        _output.WriteLine($"  Records inserted: {recordCount - errors.Count}/{recordCount}");
        _output.WriteLine($"  Errors: {errors.Count}");
        _output.WriteLine($"  Total time: {measurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"  Final database size: {new FileInfo(db.Path).Length / 1024.0 / 1024.0:F2} MB");

        // Error rate should be minimal
        var errorRate = (double)errors.Count / recordCount;
        Assert.True(errorRate < 0.001, $"Error rate too high under memory pressure: {errorRate:P2}");

        // Verify data accessibility despite memory constraints
        var randomRecordIds = Enumerable.Range(1, recordCount).OrderBy(x => Random.Shared.Next()).Take(100);
        
        foreach (var recordId in randomRecordIds)
        {
            var record = await db.QuerySingleAsync("SELECT size_kb FROM memory_stress_test WHERE id = @id", 
                new[] { ("@id", recordId) });
            
            Assert.NotNull(record);
            Assert.Equal(chunkSize / 1024, record[0]);
        }

        // Database should maintain integrity
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());
    }

    [Fact]
    public async Task StressTest_LargeDataset_ShouldScaleEfficiently()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE large_dataset_test (
                id INTEGER PRIMARY KEY,
                category INTEGER,
                subcategory INTEGER,
                name TEXT,
                description TEXT,
                numeric_value REAL,
                timestamp INTEGER,
                flag1 BOOLEAN,
                flag2 BOOLEAN
            )");

        await db.ExecuteNonQueryAsync("CREATE INDEX idx_large_category ON large_dataset_test(category)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_large_subcategory ON large_dataset_test(subcategory)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_large_name ON large_dataset_test(name)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_large_timestamp ON large_dataset_test(timestamp)");

        const int recordCount = 1000000; // 1 million records
        const int batchSize = 10000;
        var random = new Random(42);
        var performanceMetrics = new List<(int BatchNum, long InsertTime, long CumulativeTime)>();

        // Act - Insert large dataset in batches
        var totalMeasurement = PerformanceMeasurement.Start();
        
        for (int batch = 0; batch < recordCount / batchSize; batch++)
        {
            var batchMeasurement = PerformanceMeasurement.Start();
            var batchStart = batch * batchSize + 1;
            var batchEnd = Math.Min((batch + 1) * batchSize, recordCount);

            for (int i = batchStart; i <= batchEnd; i++)
            {
                var category = random.Next(1, 1000);
                var subcategory = random.Next(1, 100);
                var name = $"item_{i}";
                var description = $"Description for item {i} with additional text " + new string('x', random.Next(50, 200));
                var numericValue = random.NextDouble() * 1000000;
                var timestamp = DateTimeOffset.Now.AddDays(-random.Next(3650)).ToUnixTimeSeconds();
                var flag1 = random.Next(0, 2) == 1;
                var flag2 = random.Next(0, 2) == 1;

                await db.ExecuteNonQueryAsync(@"
                    INSERT INTO large_dataset_test 
                    (id, category, subcategory, name, description, numeric_value, timestamp, flag1, flag2) 
                    VALUES (@id, @category, @subcategory, @name, @description, @numericValue, @timestamp, @flag1, @flag2)",
                    new[]
                    {
                        ("@id", i),
                        ("@category", category),
                        ("@subcategory", subcategory),
                        ("@name", name),
                        ("@description", description),
                        ("@numericValue", numericValue),
                        ("@timestamp", timestamp),
                        ("@flag1", flag1),
                        ("@flag2", flag2)
                    });
            }

            batchMeasurement.Stop();
            performanceMetrics.Add((batch + 1, batchMeasurement.ElapsedMilliseconds, totalMeasurement.ElapsedMilliseconds));

            if (batch % 10 == 0)
            {
                _output.WriteLine($"Batch {batch + 1}: {batchMeasurement.ElapsedMilliseconds}ms, " +
                                $"Cumulative: {totalMeasurement.ElapsedMilliseconds}ms, " +
                                $"Records: {batchEnd:N0}");
            }
        }

        totalMeasurement.Stop();

        // Assert
        _output.WriteLine($"Large dataset test completed:");
        _output.WriteLine($"  Total records: {recordCount:N0}");
        _output.WriteLine($"  Total time: {totalMeasurement.ElapsedMilliseconds / 1000.0:F2} seconds");
        _output.WriteLine($"  Average insert time: {(double)totalMeasurement.ElapsedMilliseconds / recordCount:F3}ms/record");
        _output.WriteLine($"  Database size: {new FileInfo(db.Path).Length / 1024.0 / 1024.0:F2} MB");

        // Performance should degrade gracefully
        var firstBatchTime = performanceMetrics.First().InsertTime;
        var lastBatchTime = performanceMetrics.Last().InsertTime;
        var performanceDegradation = (double)lastBatchTime / firstBatchTime;
        
        _output.WriteLine($"  Performance degradation: {performanceDegradation:F2}x");
        Assert.True(performanceDegradation < 5.0, $"Performance degradation too severe: {performanceDegradation:F2}x");

        // Test query performance on large dataset
        var queryTests = new[]
        {
            ("SELECT COUNT(*) FROM large_dataset_test", "Count all"),
            ("SELECT * FROM large_dataset_test WHERE id = 500000", "Primary key lookup"),
            ("SELECT COUNT(*) FROM large_dataset_test WHERE category = 500", "Index lookup"),
            ("SELECT category, COUNT(*) FROM large_dataset_test GROUP BY category LIMIT 10", "Aggregate with limit"),
            ("SELECT * FROM large_dataset_test WHERE name LIKE 'item_5%' LIMIT 100", "Prefix search"),
            ("SELECT AVG(numeric_value) FROM large_dataset_test WHERE flag1 = 1", "Conditional aggregate")
        };

        foreach (var (query, description) in queryTests)
        {
            var queryMeasurement = PerformanceMeasurement.Start();
            var results = await db.QueryAsync(query);
            queryMeasurement.Stop();

            _output.WriteLine($"  Query '{description}': {queryMeasurement.ElapsedMilliseconds}ms ({results.Count} results)");
            Assert.True(queryMeasurement.ElapsedMilliseconds < 10000, 
                $"Query too slow on large dataset: {queryMeasurement.ElapsedMilliseconds}ms");
        }

        // Verify data integrity
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM large_dataset_test");
        Assert.Equal(recordCount, (long)count[0]);

        // Database integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());
    }

    [Fact]
    public async Task StressTest_ResourceExhaustion_ShouldRecoverGracefully()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 32);
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE resource_exhaustion_test (
                id INTEGER PRIMARY KEY,
                large_blob BLOB,
                sequence_number INTEGER
            )");

        const int maxAttempts = 10000;
        var successCount = 0;
        var errorCounts = new ConcurrentDictionary<string, int>();
        var recoveredOperations = 0;

        // Act - Attempt to exhaust resources and test recovery
        for (int i = 1; i <= maxAttempts; i++)
        {
            try
            {
                // Create increasingly large blobs to stress memory
                var blobSize = Math.Min(1024 * 1024, 1024 * i); // Up to 1MB
                var blob = new byte[blobSize];
                Random.Shared.NextBytes(blob);

                await db.ExecuteNonQueryAsync(
                    "INSERT INTO resource_exhaustion_test (id, large_blob, sequence_number) VALUES (@id, @blob, @seq)",
                    new[]
                    {
                        ("@id", i),
                        ("@blob", blob),
                        ("@seq", i)
                    });

                successCount++;

                // Periodically test recovery with more operations
                if (i % 100 == 0 && successCount > 0)
                {
                    try
                    {
                        // Test read operations
                        var lastRecord = await db.QuerySingleAsync(
                            "SELECT sequence_number FROM resource_exhaustion_test WHERE id = @id",
                            new[] { ("@id", successCount) });
                        
                        Assert.NotNull(lastRecord);
                        recoveredOperations++;

                        // Test update operations
                        await db.ExecuteNonQueryAsync(
                            "UPDATE resource_exhaustion_test SET sequence_number = @seq WHERE id = @id",
                            new[] { ("@seq", i + 1000), ("@id", successCount) });

                        recoveredOperations++;
                    }
                    catch (Exception ex)
                    {
                        errorCounts.AddOrUpdate("RecoveryError", 1, (_, v) => v + 1);
                        _output.WriteLine($"Recovery error at iteration {i}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                var errorType = ex.GetType().Name;
                errorCounts.AddOrUpdate(errorType, 1, (_, v) => v + 1);
                
                // Try to recover from errors
                if (errorCounts[errorType] % 10 == 0)
                {
                    try
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        
                        // Test basic connectivity
                        await db.QuerySingleAsync("SELECT 1");
                        recoveredOperations++;
                    }
                    catch
                    {
                        // Recovery failed
                    }
                }
            }

            // Progress reporting
            if (i % 1000 == 0)
            {
                _output.WriteLine($"Resource exhaustion test at {i}: {successCount} successful, {errorCounts.Values.Sum()} errors, {recoveredOperations} recoveries");
            }
        }

        // Assert
        _output.WriteLine($"Resource exhaustion test completed:");
        _output.WriteLine($"  Successful operations: {successCount}/{maxAttempts}");
        _output.WriteLine($"  Error breakdown: {string.Join(", ", errorCounts.Select(kvp => $"{kvp.Key}: {kvp.Value}"))}");
        _output.WriteLine($"  Recovered operations: {recoveredOperations}");

        // Should have some success even under resource pressure
        Assert.True(successCount > maxAttempts * 0.1, 
            $"Too few successful operations under resource pressure: {successCount}/{maxAttempts}");

        // Should be able to recover from errors
        Assert.True(recoveredOperations > 0, "No successful recovery operations");

        // Verify data integrity for successful operations
        if (successCount > 0)
        {
            var recordCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM resource_exhaustion_test");
            Assert.Equal(successCount, (long)recordCount[0]);

            // Test random access to successful records
            var randomIds = Enumerable.Range(1, successCount).OrderBy(x => Random.Shared.Next()).Take(10);
            foreach (var id in randomIds)
            {
                var record = await db.QuerySingleAsync(
                    "SELECT sequence_number FROM resource_exhaustion_test WHERE id = @id",
                    new[] { ("@id", id) });
                Assert.NotNull(record);
            }
        }
    }

    [Fact]
    public async Task StressTest_LongRunningOperations_ShouldMaintainStability()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE long_running_test (
                id INTEGER PRIMARY KEY,
                operation_id TEXT,
                start_time INTEGER,
                data TEXT,
                status TEXT
            )");

        const int durationMinutes = 2;
        const int operationIntervalMs = 100;
        var operationCount = 0;
        var errors = new ConcurrentBag<(DateTime Time, string Operation, Exception Error)>();
        var operations = new ConcurrentBag<(string Id, DateTime Start, DateTime? End, string Status)>();

        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(durationMinutes));

        // Act - Run continuous operations for extended period
        var tasks = new[]
        {
            // Writer task
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        var operationId = $"op_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Interlocked.Increment(ref operationCount)}";
                        var startTime = DateTime.Now;
                        
                        try
                        {
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO long_running_test (operation_id, start_time, data, status) VALUES (@opId, @startTime, @data, @status)",
                                new[]
                                {
                                    ("@opId", operationId),
                                    ("@startTime", startTime.Ticks),
                                    ("@data", $"Data for {operationId}"),
                                    ("@status", "started")
                                });

                            operations.Add((operationId, startTime, null, "started"));
                        }
                        catch (Exception ex)
                        {
                            errors.Add((DateTime.Now, "INSERT", ex));
                        }

                        await Task.Delay(operationIntervalMs, cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }, cts.Token),

            // Reader task
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            var records = await db.QueryAsync(
                                "SELECT COUNT(*) as count FROM long_running_test WHERE status = 'started'");
                            
                            if (records.Count > 0)
                            {
                                var count = Convert.ToInt64(records[0][0]);
                                // Record successful read
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add((DateTime.Now, "SELECT", ex));
                        }

                        await Task.Delay(operationIntervalMs * 2, cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }, cts.Token),

            // Updater task
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            var unupdated = await db.QueryAsync(
                                "SELECT operation_id FROM long_running_test WHERE status = 'started' LIMIT 10");
                            
                            foreach (var record in unupdated)
                            {
                                var opId = record[0].ToString();
                                await db.ExecuteNonQueryAsync(
                                    "UPDATE long_running_test SET status = @status WHERE operation_id = @opId",
                                    new[] { ("@status", "completed"), ("@opId", opId) });
                                
                                operations.Add((opId, DateTime.MinValue, DateTime.Now, "completed"));
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add((DateTime.Now, "UPDATE", ex));
                        }

                        await Task.Delay(operationIntervalMs * 3, cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }, cts.Token)
        };

        await Task.WhenAll(tasks);

        // Assert
        _output.WriteLine($"Long-running stability test completed ({durationMinutes} minutes):");
        _output.WriteLine($"  Total operations: {operations.Count}");
        _output.WriteLine($"  Started operations: {operations.Count(o => o.Status == "started")}");
        _output.WriteLine($"  Completed operations: {operations.Count(o => o.Status == "completed")}");
        _output.WriteLine($"  Total errors: {errors.Count}");

        if (!errors.IsEmpty)
        {
            var errorSummary = errors.GroupBy(e => e.Error.GetType().Name)
                .Select(g => $"{g.Key}: {g.Count()}");
            _output.WriteLine($"  Error types: {string.Join(", ", errorSummary)}");
        }

        // Error rate should be low
        var totalOperations = operations.Count + errors.Count;
        var errorRate = totalOperations > 0 ? (double)errors.Count / totalOperations : 0;
        Assert.True(errorRate < 0.05, $"Error rate too high: {errorRate:P2}");

        // Database should remain intact
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM long_running_test");
        Assert.True((long)finalCount[0] > 0, "No records persisted during long-running test");

        // Final integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());
    }

    #region Helper Methods

    private async Task<bool> ExecuteOperation(TestDatabase db, int operationId, int threadId, string operation)
    {
        try
        {
            switch (operation)
            {
                case "INSERT":
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO stress_test (id, thread_id, operation_type, data, timestamp) VALUES (@id, @threadId, @op, @data, @ts)",
                        new[]
                        {
                            ("@id", operationId),
                            ("@threadId", threadId),
                            ("@op", operation),
                            ("@data", $"data_{operationId}"),
                            ("@ts", DateTimeOffset.Now.ToUnixTimeSeconds())
                        });
                    return true;

                case "UPDATE":
                    // Update a random existing record
                    var updateTarget = Random.Shared.Next(1, Math.Max(1, operationId - 100));
                    await db.ExecuteNonQueryAsync(
                        "UPDATE stress_test SET data = @data WHERE id = @id",
                        new[]
                        {
                            ("@id", updateTarget),
                            ("@data", $"updated_{operationId}")
                        });
                    return true;

                case "SELECT":
                    // Select a random record
                    var selectTarget = Random.Shared.Next(1, Math.Max(1, operationId));
                    await db.QuerySingleAsync("SELECT * FROM stress_test WHERE id = @id", 
                        new[] { ("@id", selectTarget) });
                    return true;

                case "DELETE":
                    // Delete a random record (but not too many)
                    if (Random.Shared.Next(10) == 0) // Delete only 10% of the time
                    {
                        var deleteTarget = Random.Shared.Next(1, Math.Max(1, operationId - 50));
                        await db.ExecuteNonQueryAsync("DELETE FROM stress_test WHERE id = @id", 
                            new[] { ("@id", deleteTarget) });
                    }
                    return true;

                case "INSERT_UPDATE_DELETE":
                    // Complex operation sequence
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO stress_test (id, thread_id, operation_type, data, timestamp) VALUES (@id, @threadId, @op, @data, @ts)",
                        new[]
                        {
                            ("@id", operationId),
                            ("@threadId", threadId),
                            ("@op", operation),
                            ("@data", $"complex_{operationId}"),
                            ("@ts", DateTimeOffset.Now.ToUnixTimeSeconds())
                        });

                    await db.ExecuteNonQueryAsync(
                        "UPDATE stress_test SET data = @data WHERE id = @id",
                        new[]
                        {
                            ("@id", operationId),
                            ("@data", $"complex_updated_{operationId}")
                        });

                    if (Random.Shared.Next(2) == 0) // Delete half of the complex operations
                    {
                        await db.ExecuteNonQueryAsync("DELETE FROM stress_test WHERE id = @id", 
                            new[] { ("@id", operationId) });
                    }
                    return true;

                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    #endregion

    public void Dispose()
    {
        foreach (var db in _databases)
        {
            db?.Dispose();
        }
        _factory?.Dispose();
    }
}