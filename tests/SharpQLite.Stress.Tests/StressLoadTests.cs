using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Stress.Tests;

/// <summary>
/// Comprehensive Stress and Load testing suite for SharpQLite Phase 2
/// Tests high-volume operations, memory pressure, long-running stability, and scalability
/// </summary>
public class StressLoadTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<StressLoadTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public StressLoadTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<StressLoadTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region High-Volume Concurrent Operations

    [Fact]
    public async Task HighVolume_MassiveConcurrentOperations_ShouldMaintainStability()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE stress_test (
                id INTEGER PRIMARY KEY,
                thread_id INTEGER,
                operation_type TEXT,
                data TEXT,
                timestamp INTEGER,
                checksum INTEGER
            )");

        await db.ExecuteNonQueryAsync("CREATE INDEX idx_stress_thread_timestamp ON stress_test(thread_id, timestamp)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_stress_operation ON stress_test(operation_type)");

        const int threadCount = 100;
        const int operationsPerThread = 1000;
        const int totalOperations = threadCount * operationsPerThread;

        var results = new ConcurrentBag<ThreadOperationResult>();
        var errors = new ConcurrentBag<Exception>();
        var barrier = new Barrier(threadCount);
        var globalStopwatch = Stopwatch.StartNew();

        // Act - Massive concurrent operation stress test
        var tasks = Enumerable.Range(0, threadCount).Select(threadId => Task.Run(async () =>
        {
            var threadStopwatch = Stopwatch.StartNew();
            var operationResults = new List<OperationResult>();

            try
            {
                barrier.SignalAndWait(); // Synchronize start

                for (int i = 0; i < operationsPerThread; i++)
                {
                    var operationStart = Stopwatch.StartNew();
                    var operationId = threadId * operationsPerThread + i;
                    var operationType = i % 6 switch
                    {
                        0 => "INSERT",
                        1 => "SELECT",
                        2 => "UPDATE",
                        3 => "DELETE", 
                        4 => "AGGREGATE",
                        5 => "COMPLEX_QUERY",
                        _ => "INSERT"
                    };

                    try
                    {
                        bool success = await ExecuteStressOperation(db, operationId, threadId, operationType);
                        operationStart.Stop();

                        operationResults.Add(new OperationResult
                        {
                            OperationId = operationId,
                            Type = operationType,
                            Success = success,
                            Duration = operationStart.ElapsedMilliseconds,
                            Timestamp = DateTimeOffset.Now.ToUnixTimeSeconds()
                        });

                        // Random small delay to simulate real-world usage patterns
                        if (Random.Shared.Next(100) == 0)
                        {
                            await Task.Delay(Random.Shared.Next(1, 5));
                        }
                    }
                    catch (Exception ex)
                    {
                        operationStart.Stop();
                        errors.Add(ex);
                        operationResults.Add(new OperationResult
                        {
                            OperationId = operationId,
                            Type = operationType,
                            Success = false,
                            Duration = operationStart.ElapsedMilliseconds,
                            Error = ex.Message,
                            Timestamp = DateTimeOffset.Now.ToUnixTimeSeconds()
                        });
                    }

                    // Progress reporting
                    if (i % 100 == 0 && i > 0)
                    {
                        _output.WriteLine($"Thread {threadId}: {i}/{operationsPerThread} operations completed");
                    }
                }

                threadStopwatch.Stop();

                results.Add(new ThreadOperationResult
                {
                    ThreadId = threadId,
                    TotalOperations = operationsPerThread,
                    SuccessfulOperations = operationResults.Count(o => o.Success),
                    FailedOperations = operationResults.Count(o => !o.Success),
                    TotalDuration = threadStopwatch.ElapsedMilliseconds,
                    Operations = operationResults,
                    AverageOperationTime = operationResults.Average(o => o.Duration)
                });
            }
            catch (Exception ex)
            {
                errors.Add(ex);
                results.Add(new ThreadOperationResult
                {
                    ThreadId = threadId,
                    TotalOperations = operationsPerThread,
                    SuccessfulOperations = 0,
                    FailedOperations = operationsPerThread,
                    TotalDuration = threadStopwatch.ElapsedMilliseconds,
                    AverageOperationTime = 0,
                    Error = ex.Message
                });
            }
        })).ToArray();

        await Task.WhenAll(tasks);
        globalStopwatch.Stop();

        // Assert
        _output.WriteLine($"High-Volume Concurrent Operations Test Results:");
        _output.WriteLine($"  Total operations: {totalOperations:N0}");
        _output.WriteLine($"  Threads: {threadCount}");
        _output.WriteLine($"  Total duration: {globalStopwatch.ElapsedMilliseconds / 1000.0:F2} seconds");
        _output.WriteLine($"  Overall throughput: {(double)totalOperations / globalStopwatch.ElapsedMilliseconds * 1000:F2} ops/sec");

        var totalSuccessful = results.Sum(r => r.SuccessfulOperations);
        var totalFailed = results.Sum(r => r.FailedOperations);
        var errorRate = (double)totalFailed / totalOperations;

        _output.WriteLine($"  Successful operations: {totalSuccessful:N0}");
        _output.WriteLine($"  Failed operations: {totalFailed:N0}");
        _output.WriteLine($"  Error rate: {errorRate:P3}");

        if (!errors.IsEmpty)
        {
            var errorSummary = errors.GroupBy(e => e.GetType().Name)
                .Select(g => $"{g.Key}: {g.Count()}")
                .Take(5);
            _output.WriteLine($"  Error types: {string.Join(", ", errorSummary)}");
        }

        // Performance analysis
        var operationBreakdown = results.SelectMany(r => r.Operations)
            .GroupBy(o => o.Type)
            .Select(g => new
            {
                Type = g.Key,
                Count = g.Count(),
                SuccessCount = g.Count(o => o.Success),
                AverageTime = g.Average(o => o.Duration),
                MaxTime = g.Max(o => o.Duration),
                MinTime = g.Min(o => o.Duration)
            })
            .OrderByDescending(x => x.Count);

        _output.WriteLine($"  Operation breakdown:");
        foreach (var op in operationBreakdown)
        {
            var successRate = (double)op.SuccessCount / op.Count;
            _output.WriteLine($"    {op.Type}: {op.Count} ops, {successRate:P1} success, {op.AverageTime:F2}ms avg ({op.MinTime}-{op.MaxTime}ms)");
        }

        // Assertions
        Assert.True(errorRate < 0.01, $"Error rate too high: {errorRate:P3}");
        Assert.True(totalSuccessful > totalOperations * 0.99, $"Too few successful operations: {totalSuccessful}/{totalOperations}");
        
        // Verify database integrity
        var recordCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM stress_test");
        var expectedRecords = results.Sum(r => r.Operations.Count(o => o.Success && o.Type == "INSERT"));
        Assert.True((long)recordCount[0] >= expectedRecords * 0.95, 
            $"Too few records persisted: {recordCount[0]} vs expected {expectedRecords}");

        // Final integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        _output.WriteLine($"High-volume stress test completed successfully with {errorRate:P3} error rate");
    }

    [Fact]
    public async Task HighVolume_MixedWorkloadStress_ShouldHandleDiverseOperations()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await SetupComplexWorkloadSchema(db);

        const int durationMinutes = 3;
        const int concurrentWorkers = 50;
        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(durationMinutes));
        var workloadStats = new ConcurrentDictionary<string, WorkloadStatistics>();

        // Act - Mixed workload stress test with various operation types
        var workers = new[]
        {
            // Order processing worker
            Task.Run(async () =>
            {
                var stats = new WorkloadStatistics { Type = "OrderProcessing" };
                workloadStats["OrderProcessing"] = stats;

                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await ProcessRandomOrder(db, stats);
                        stats.TotalOperations++;
                        await Task.Delay(Random.Shared.Next(10, 100), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stats.Errors.Add(ex);
                }
            }),

            // Inventory management worker
            Task.Run(async () =>
            {
                var stats = new WorkloadStatistics { Type = "InventoryManagement" };
                workloadStats["InventoryManagement"] = stats;

                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await ProcessInventoryUpdate(db, stats);
                        stats.TotalOperations++;
                        await Task.Delay(Random.Shared.Next(5, 50), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stats.Errors.Add(ex);
                }
            }),

            // Reporting worker
            Task.Run(async () =>
            {
                var stats = new WorkloadStatistics { Type = "Reporting" };
                workloadStats["Reporting"] = stats;

                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await GenerateComplexReport(db, stats);
                        stats.TotalOperations++;
                        await Task.Delay(Random.Shared.Next(100, 500), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stats.Errors.Add(ex);
                }
            }),

            // Data analytics worker
            Task.Run(async () =>
            {
                var stats = new WorkloadStatistics { Type = "DataAnalytics" };
                workloadStats["DataAnalytics"] = stats;

                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformDataAnalysis(db, stats);
                        stats.TotalOperations++;
                        await Task.Delay(Random.Shared.Next(200, 1000), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stats.Errors.Add(ex);
                }
            }),

            // Maintenance worker
            Task.Run(async () =>
            {
                var stats = new WorkloadStatistics { Type = "Maintenance" };
                workloadStats["Maintenance"] = stats;

                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformMaintenanceTask(db, stats);
                        stats.TotalOperations++;
                        await Task.Delay(Random.Shared.Next(1000, 5000), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stats.Errors.Add(ex);
                }
            })
        };

        // Additional background workers for load generation
        var backgroundWorkers = Enumerable.Range(0, concurrentWorkers - workers.Length).Select(i => Task.Run(async () =>
        {
            var stats = new WorkloadStatistics { Type = $"BackgroundWorker{i}" };
            workloadStats[$"BackgroundWorker{i}"] = stats;

            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    await PerformRandomOperation(db, stats);
                    stats.TotalOperations++;
                    await Task.Delay(Random.Shared.Next(1, 20), cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected
            }
            catch (Exception ex)
            {
                stats.Errors.Add(ex);
            }
        })).ToArray();

        var allWorkers = workers.Concat(backgroundWorkers).ToArray();
        var globalStopwatch = Stopwatch.StartNew();

        await Task.WhenAll(allWorkers);
        globalStopwatch.Stop();

        // Assert - Analyze mixed workload results
        _output.WriteLine($"Mixed Workload Stress Test Results:");
        _output.WriteLine($"  Duration: {globalStopwatch.ElapsedMilliseconds / 1000.0:F2} seconds");
        _output.WriteLine($"  Workers: {allWorkers.Length}");

        var totalOperations = 0L;
        var totalErrors = 0;

        foreach (var stats in workloadStats.Values)
        {
            totalOperations += stats.TotalOperations;
            totalErrors += stats.Errors.Count;

            var errorRate = stats.TotalOperations > 0 ? (double)stats.Errors.Count / stats.TotalOperations : 0;
            var avgTime = stats.OperationTimes.Count > 0 ? stats.OperationTimes.Average() : 0;

            _output.WriteLine($"    {stats.Type}: {stats.TotalOperations:N0} ops, {errorRate:P2} errors, {avgTime:F2}ms avg");
        }

        var overallErrorRate = totalOperations > 0 ? (double)totalErrors / totalOperations : 0;
        var overallThroughput = (double)totalOperations / globalStopwatch.ElapsedMilliseconds * 1000;

        _output.WriteLine($"  Overall: {totalOperations:N0} operations, {overallThroughput:F2} ops/sec, {overallErrorRate:P3} error rate");

        // Performance and stability assertions
        Assert.True(overallErrorRate < 0.02, $"Overall error rate too high: {overallErrorRate:P3}");
        Assert.True(overallThroughput > 100, $"Throughput too low: {overallThroughput:F2} ops/sec");
        Assert.True(totalOperations > 1000, $"Too few operations completed: {totalOperations}");

        // Verify database integrity under mixed workload
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        // Verify data consistency
        var consistencyCheck = await PerformConsistencyCheck(db);
        Assert.True(consistencyCheck.IsConsistent, 
            $"Database consistency check failed: {string.Join(", ", consistencyCheck.Issues)}");

        _output.WriteLine($"Mixed workload stress test completed successfully");
        _output.WriteLine($"  Final database state: {consistencyCheck.TotalRecords} records across {consistencyCheck.TableCount} tables");
    }

    #endregion

    #region Memory Pressure Tests

    [Fact]
    public async Task MemoryPressure_ExtremeMemoryConstraints_ShouldHandleGracefully()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 32);
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE memory_pressure_test (
                id INTEGER PRIMARY KEY,
                chunk_data BLOB,
                text_data TEXT,
                numeric_data REAL,
                json_data TEXT,
                compressed_data BLOB
            )");

        const int targetRecords = 50000;
        const int chunkSize = 4096; // 4KB chunks
        var memorySnapshots = new List<MemorySnapshot>();
        var operationResults = new ConcurrentBag<MemoryOperationResult>();
        var memoryMonitor = new PeriodicMemoryMonitor();

        memoryMonitor.Start();

        // Act - Gradually increase memory pressure
        var globalStopwatch = Stopwatch.StartNew();
        var batchSize = 1000;
        var insertedRecords = 0;

        for (int batch = 0; batch < targetRecords / batchSize; batch++)
        {
            var batchStopwatch = Stopwatch.StartNew();

            using (var transaction = await db.BeginTransactionAsync())
            {
                try
                {
                    for (int i = 0; i < batchSize; i++)
                    {
                        var recordId = batch * batchSize + i + 1;
                        
                        // Create large data structures
                        var chunkData = new byte[chunkSize];
                        Random.Shared.NextBytes(chunkData);
                        
                        var textData = $"memory_pressure_record_{recordId}_" + new string('x', 500);
                        
                        var jsonData = System.Text.Json.JsonSerializer.Serialize(new
                        {
                            id = recordId,
                            timestamp = DateTime.Now,
                            metadata = new
                            {
                                category = $"category_{recordId % 10}",
                                tags = Enumerable.Range(1, 20).Select(x => $"tag_{x}").ToArray(),
                                properties = Enumerable.Range(1, 50).ToDictionary(x => $"prop_{x}", x => $"value_{x}_{recordId}")
                            }
                        });

                        var compressedData = new byte[2048];
                        Random.Shared.NextBytes(compressedData);

                        var operationStart = Stopwatch.StartNew();
                        
                        await db.ExecuteNonQueryAsync(
                            @"INSERT INTO memory_pressure_test 
                              (id, chunk_data, text_data, numeric_data, json_data, compressed_data) 
                              VALUES (@id, @chunk, @text, @numeric, @json, @compressed)",
                            new[]
                            {
                                ("@id", recordId),
                                ("@chunk", chunkData),
                                ("@text", textData),
                                ("@numeric", recordId * Math.PI),
                                ("@json", jsonData),
                                ("@compressed", compressedData)
                            },
                            transaction);

                        operationStart.Stop();

                        insertedRecords++;

                        // Memory monitoring
                        if (recordId % 100 == 0)
                        {
                            var memorySnapshot = memoryMonitor.GetCurrentSnapshot();
                            memorySnapshots.Add(memorySnapshot);

                            operationResults.Add(new MemoryOperationResult
                            {
                                RecordId = recordId,
                                OperationTime = operationStart.ElapsedMilliseconds,
                                MemoryUsage = memorySnapshot.TotalMemory,
                                GCMemory = memorySnapshot.GCMemory
                            });

                            // Trigger GC periodically to test memory pressure recovery
                            if (recordId % 1000 == 0)
                            {
                                GC.Collect(2, GCCollectionMode.Forced, blocking: true);
                                GC.WaitForPendingFinalizers();
                                GC.Collect();
                            }

                            // Test database access under memory pressure
                            if (recordId % 500 == 0)
                            {
                                try
                                {
                                    var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM memory_pressure_test", transaction);
                                    Assert.Equal(recordId, (long)count[0]);
                                }
                                catch (Exception ex)
                                {
                                    operationResults.Add(new MemoryOperationResult
                                    {
                                        RecordId = recordId,
                                        OperationTime = operationStart.ElapsedMilliseconds,
                                        MemoryUsage = memoryMonitor.GetCurrentSnapshot().TotalMemory,
                                        Error = ex.Message,
                                        GCMemory = memoryMonitor.GetCurrentSnapshot().GCMemory
                                    });
                                }
                            }
                        }
                    }

                    await transaction.CommitAsync();
                    batchStopwatch.Stop();

                    _output.WriteLine($"Batch {batch + 1}: {batchSize} records in {batchStopwatch.ElapsedMilliseconds}ms");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _output.WriteLine($"Batch {batch + 1} failed: {ex.Message}");
                    break;
                }
            }

            // Check memory pressure levels
            if (batch % 5 == 0)
            {
                var currentSnapshot = memoryMonitor.GetCurrentSnapshot();
                _output.WriteLine($"Memory at batch {batch + 1}: {currentSnapshot.TotalMemory / 1024.0 / 1024.0:F2} MB total, {currentSnapshot.GCMemory / 1024.0 / 1024.0:F2} MB GC");

                // If memory usage gets too high, force more aggressive cleanup
                if (currentSnapshot.TotalMemory > 500 * 1024 * 1024) // 500MB
                {
                    _output.WriteLine("High memory usage detected, forcing cleanup...");
                    GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    
                    // Test database responsiveness after cleanup
                    try
                    {
                        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM memory_pressure_test");
                        _output.WriteLine($"Database responsive after cleanup: {count[0]} records");
                    }
                    catch (Exception ex)
                    {
                        _output.WriteLine($"Database not responsive after cleanup: {ex.Message}");
                    }
                }
            }
        }

        globalStopwatch.Stop();
        memoryMonitor.Stop();

        // Assert - Memory pressure test analysis
        _output.WriteLine($"Memory Pressure Test Results:");
        _output.WriteLine($"  Total records inserted: {insertedRecords:N0}");
        _output.WriteLine($"  Total duration: {globalStopwatch.ElapsedMilliseconds / 1000.0:F2} seconds");
        _output.WriteLine($"  Average insert rate: {(double)insertedRecords / globalStopwatch.ElapsedMilliseconds * 1000:F2} records/sec");

        if (memorySnapshots.Count > 0)
        {
            var maxMemory = memorySnapshots.Max(s => s.TotalMemory);
            var minMemory = memorySnapshots.Min(s => s.TotalMemory);
            var avgMemory = memorySnapshots.Average(s => s.TotalMemory);
            var memoryGrowth = maxMemory - minMemory;

            _output.WriteLine($"  Memory usage:");
            _output.WriteLine($"    Peak: {maxMemory / 1024.0 / 1024.0:F2} MB");
            _output.WriteLine($"    Average: {avgMemory / 1024.0 / 1024.0:F2} MB");
            _output.WriteLine($"    Growth: {memoryGrowth / 1024.0 / 1024.0:F2} MB");

            // Memory growth should be reasonable
            Assert.True(memoryGrowth < 200 * 1024 * 1024, 
                $"Memory growth excessive: {memoryGrowth / 1024.0 / 1024.0:F2} MB");
        }

        var errorCount = operationResults.Count(r => !string.IsNullOrEmpty(r.Error));
        _output.WriteLine($"  Operation errors: {errorCount}/{operationResults.Count}");

        // Error rate should be minimal even under memory pressure
        var errorRate = operationResults.Count > 0 ? (double)errorCount / operationResults.Count : 0;
        Assert.True(errorRate < 0.05, $"Error rate too high under memory pressure: {errorRate:P3}");

        // Final database accessibility test
        var finalMemory = GC.GetTotalMemory(false);
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM memory_pressure_test");
        
        _output.WriteLine($"  Final state: {finalCount[0]} records, {finalMemory / 1024.0 / 1024.0:F2} MB memory");

        // Verify data integrity
        Assert.Equal(insertedRecords, (long)finalCount[0]);

        // Database integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        _output.WriteLine("Memory pressure test completed successfully");
    }

    #endregion

    #region Long-Running Stability Tests

    [Fact]
    public async Task LongRunning_ContinuousOperation_ShouldMaintainStability()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await SetupLongRunningSchema(db);

        const int testDurationMinutes = 10;
        const int checkpointIntervalSeconds = 60;
        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(testDurationMinutes));
        var stabilityMetrics = new StabilityMetrics();
        var checkpointTimer = new PeriodicTimer(TimeSpan.FromSeconds(checkpointIntervalSeconds));

        // Act - Long-running continuous operation test
        var continuousWorkers = new[]
        {
            // Continuous data insertion worker
            Task.Run(async () =>
            {
                var recordId = 0;
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformContinuousInsertion(db, ++recordId, stabilityMetrics);
                        await Task.Delay(Random.Shared.Next(10, 100), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stabilityMetrics.RecordError("ContinuousInsertion", ex);
                }
            }),

            // Continuous query worker
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformContinuousQueries(db, stabilityMetrics);
                        await Task.Delay(Random.Shared.Next(50, 200), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stabilityMetrics.RecordError("ContinuousQueries", ex);
                }
            }),

            // Continuous update worker
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformContinuousUpdates(db, stabilityMetrics);
                        await Task.Delay(Random.Shared.Next(20, 150), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stabilityMetrics.RecordError("ContinuousUpdates", ex);
                }
            }),

            // Continuous cleanup worker
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformContinuousCleanup(db, stabilityMetrics);
                        await Task.Delay(TimeSpan.FromSeconds(30), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stabilityMetrics.RecordError("ContinuousCleanup", ex);
                }
            }),

            // Health monitoring worker
            Task.Run(async () =>
            {
                try
                {
                    while (!cts.Token.IsCancellationRequested)
                    {
                        await PerformHealthCheck(db, stabilityMetrics);
                        await Task.Delay(TimeSpan.FromSeconds(15), cts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
                catch (Exception ex)
                {
                    stabilityMetrics.RecordError("HealthMonitoring", ex);
                }
            })
        };

        // Checkpoint reporting task
        var checkpointTask = Task.Run(async () =>
        {
            var checkpointCount = 0;
            while (await checkpointTimer.WaitForNextTickAsync(cts.Token))
            {
                checkpointCount++;
                var checkpoint = stabilityMetrics.TakeCheckpoint($"Checkpoint_{checkpointCount}");
                
                _output.WriteLine($"[{DateTime.Now:HH:mm:ss}] Checkpoint {checkpointCount}:");
                _output.WriteLine($"  Total operations: {checkpoint.TotalOperations:N0}");
                _output.WriteLine($"  Error rate: {checkpoint.ErrorRate:P3}");
                _output.WriteLine($"  Average response time: {checkpoint.AverageResponseTime:F2}ms");
                _output.WriteLine($"  Memory usage: {checkpoint.MemoryUsage / 1024.0 / 1024.0:F2} MB");
                _output.WriteLine($"  Database size: {checkpoint.DatabaseSize / 1024.0 / 1024.0:F2} MB");
                
                // Stability assertions at checkpoints
                Assert.True(checkpoint.ErrorRate < 0.02, 
                    $"Error rate too high at checkpoint {checkpointCount}: {checkpoint.ErrorRate:P3}");
                Assert.True(checkpoint.AverageResponseTime < 1000, 
                    $"Response time too high at checkpoint {checkpointCount}: {checkpoint.AverageResponseTime:F2}ms");
            }
        });

        var globalStopwatch = Stopwatch.StartNew();
        
        await Task.WhenAll(continuousWorkers.Concat(new[] { checkpointTask }));
        
        globalStopwatch.Stop();
        checkpointTimer.Dispose();

        // Assert - Long-running stability analysis
        var finalMetrics = stabilityMetrics.GetFinalMetrics();
        
        _output.WriteLine($"Long-Running Stability Test Results:");
        _output.WriteLine($"  Duration: {globalStopwatch.ElapsedMilliseconds / 1000.0 / 60:F2} minutes");
        _output.WriteLine($"  Total operations: {finalMetrics.TotalOperations:N0}");
        _output.WriteLine($"  Operations per second: {finalMetrics.OperationsPerSecond:F2}");
        _output.WriteLine($"  Final error rate: {finalMetrics.ErrorRate:P4}");
        _output.WriteLine($"  Average response time: {finalMetrics.AverageResponseTime:F2}ms");
        _output.WriteLine($"  Max response time: {finalMetrics.MaxResponseTime:F2}ms");
        _output.WriteLine($"  Memory usage growth: {(finalMetrics.FinalMemoryUsage - finalMetrics.InitialMemoryUsage) / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Database size growth: {(finalMetrics.FinalDatabaseSize - finalMetrics.InitialDatabaseSize) / 1024.0 / 1024.0:F2} MB");

        // Long-running stability assertions
        Assert.True(finalMetrics.ErrorRate < 0.001, 
            $"Error rate too high for long-running test: {finalMetrics.ErrorRate:P4}");
        Assert.True(finalMetrics.OperationsPerSecond > 50, 
            $"Throughput too low: {finalMetrics.OperationsPerSecond:F2} ops/sec");
        Assert.True(finalMetrics.AverageResponseTime < 500, 
            $"Average response time too high: {finalMetrics.AverageResponseTime:F2}ms");
        
        // Memory growth should be linear and controlled
        var memoryGrowthRate = (double)(finalMetrics.FinalMemoryUsage - finalMetrics.InitialMemoryUsage) / globalStopwatch.ElapsedMilliseconds;
        Assert.True(memoryGrowthRate < 1024, // 1KB per second max
            $"Memory growth rate too high: {memoryGrowthRate:F2} bytes/sec");

        // Final database integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        _output.WriteLine($"Long-running stability test completed successfully");
        _output.WriteLine($"  Database remained stable and responsive for {testDurationMinutes} minutes");
    }

    #endregion

    #region Scalability Tests

    [Fact]
    public async Task Scalability_DatabaseSizeScaling_ShouldHandleLargeDatasets()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await SetupScalabilityTestSchema(db);

        var scalabilityMetrics = new List<ScalabilityMetric>();
        const int maxRecords = 2000000; // 2 million records
        const int recordIncrement = 100000; // Test in increments
        const int recordsPerBatch = 5000;

        // Act - Gradually scale database size and measure performance
        for (int targetRecords = recordIncrement; targetRecords <= maxRecords; targetRecords += recordIncrement)
        {
            var measurement = PerformanceMeasurement.Start();
            var memoryBefore = GC.GetTotalMemory(false);
            var dbSizeBefore = new FileInfo(db.Path).Length;

            _output.WriteLine($"Scaling to {targetRecords:N0} records...");

            // Insert records in batches
            using (var transaction = await db.BeginTransactionAsync())
            {
                try
                {
                    var recordsToInsert = Math.Min(recordIncrement, maxRecords - (targetRecords - recordIncrement));
                    var insertedInThisPhase = 0;

                    for (int batch = 0; batch < recordsToInsert / recordsPerBatch; batch++)
                    {
                        var batchStart = PerformanceMeasurement.Start();
                        
                        for (int i = 0; i < recordsPerBatch; i++)
                        {
                            var recordId = (targetRecords - recordIncrement) + batch * recordsPerBatch + i + 1;
                            
                            await db.ExecuteNonQueryAsync(
                                @"INSERT INTO scalability_test 
                                  (id, category, subcategory, name, description, numeric_value, timestamp, metadata) 
                                  VALUES (@id, @category, @subcategory, @name, @desc, @num, @ts, @metadata)",
                                new[]
                                {
                                    ("@id", recordId),
                                    ("@category", $"category_{recordId % 100}"),
                                    ("@subcategory", $"subcategory_{recordId % 500}"),
                                    ("@name", $"item_{recordId}"),
                                    ("@desc", $"Description for item {recordId} with additional text " + new string('x', Random.Shared.Next(50, 200))),
                                    ("@num", recordId * Random.Shared.NextDouble()),
                                    ("@ts", DateTimeOffset.Now.AddDays(-Random.Shared.Next(3650)).ToUnixTimeSeconds()),
                                    ("@metadata", $"metadata_{recordId % 1000}")
                                },
                                transaction);

                            insertedInThisPhase++;
                        }

                        batchStart.Stop();
                        
                        if (batch % 10 == 0)
                        {
                            _output.WriteLine($"  Batch {batch + 1}: {recordsPerBatch} records in {batchStart.ElapsedMilliseconds}ms");
                        }
                    }

                    await transaction.CommitAsync();
                    measurement.Stop();

                    var memoryAfter = GC.GetTotalMemory(false);
                    var dbSizeAfter = new FileInfo(db.Path).Length;

                    // Performance testing at current scale
                    var performanceMetrics = await MeasurePerformanceAtScale(db, targetRecords);

                    var metric = new ScalabilityMetric
                    {
                        RecordCount = targetRecords,
                        InsertTime = measurement.ElapsedMilliseconds,
                        MemoryUsage = memoryAfter - memoryBefore,
                        DatabaseSize = dbSizeAfter - dbSizeBefore,
                        QueryTime = performanceMetrics.QueryTime,
                        IndexQueryTime = performanceMetrics.IndexQueryTime,
                        AggregateQueryTime = performanceMetrics.AggregateQueryTime,
                        UpdateTime = performanceMetrics.UpdateTime,
                        TotalMemoryUsage = memoryAfter,
                        TotalDatabaseSize = dbSizeAfter
                    };

                    scalabilityMetrics.Add(metric);

                    _output.WriteLine($"  Scale {targetRecords:N0}:");
                    _output.WriteLine($"    Insert: {measurement.ElapsedMilliseconds}ms ({recordsPerBatch * 1000.0 / measurement.ElapsedMilliseconds:F2} ops/sec)");
                    _output.WriteLine($"    Memory: {(memoryAfter - memoryBefore) / 1024.0 / 1024.0:F2} MB");
                    _output.WriteLine($"    DB size: {(dbSizeAfter - dbSizeBefore) / 1024.0 / 1024.0:F2} MB");
                    _output.WriteLine($"    Query performance: {performanceMetrics.QueryTime}ms simple, {performanceMetrics.IndexQueryTime}ms indexed, {performanceMetrics.AggregateQueryTime}ms aggregate");
                    _output.WriteLine($"    Update performance: {performanceMetrics.UpdateTime}ms");

                    // Scalability assertions
                    var insertRate = recordsPerBatch * 1000.0 / measurement.ElapsedMilliseconds;
                    Assert.True(insertRate > 1000, 
                        $"Insert rate too low at scale {targetRecords}: {insertRate:F2} ops/sec");

                    Assert.True(performanceMetrics.QueryTime < 1000, 
                        $"Query time too high at scale {targetRecords}: {performanceMetrics.QueryTime}ms");

                    Assert.True(performanceMetrics.IndexQueryTime < 100, 
                        $"Index query time too high at scale {targetRecords}: {performanceMetrics.IndexQueryTime}ms");

                    // Memory growth should be reasonable
                    var memoryPerRecord = (double)metric.MemoryUsage / recordsPerBatch;
                    Assert.True(memoryPerRecord < 10 * 1024, // 10KB per record max
                        $"Memory per record too high at scale {targetRecords}: {memoryPerRecord / 1024.0:F2} KB");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _output.WriteLine($"  Scale {targetRecords:N0} failed: {ex.Message}");
                    break;
                }
            }

            // Periodic maintenance
            if (targetRecords % (recordIncrement * 2) == 0)
            {
                await PerformDatabaseMaintenance(db);
                GC.Collect();
            }
        }

        // Assert - Scalability analysis
        _output.WriteLine($"Scalability Test Results:");
        _output.WriteLine($"  Final database size: {scalabilityMetrics.Last().TotalDatabaseSize / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Total records: {scalabilityMetrics.Last().RecordCount:N0}");
        _output.WriteLine($"  Average record size: {(double)scalabilityMetrics.Last().TotalDatabaseSize / scalabilityMetrics.Last().RecordCount:F2} bytes");

        // Analyze performance degradation
        var firstMetric = scalabilityMetrics.First();
        var lastMetric = scalabilityMetrics.Last();

        var queryDegradation = (double)lastMetric.QueryTime / firstMetric.QueryTime;
        var indexQueryDegradation = (double)lastMetric.IndexQueryTime / firstMetric.IndexQueryTime;
        var insertDegradation = (double)(lastMetric.InsertTime / recordIncrement) / (firstMetric.InsertTime / recordIncrement);

        _output.WriteLine($"  Performance degradation:");
        _output.WriteLine($"    Query time: {queryDegradation:F2}x");
        _output.WriteLine($"    Index query time: {indexQueryDegradation:F2}x");
        _output.WriteLine($"    Insert rate: {insertDegradation:F2}x");

        // Scalability assertions
        Assert.True(queryDegradation < 5.0, 
            $"Query performance degraded too much: {queryDegradation:F2}x");
        Assert.True(indexQueryDegradation < 2.0, 
            $"Index query performance degraded too much: {indexQueryDegradation:F2}x");
        Assert.True(insertDegradation < 3.0, 
            $"Insert performance degraded too much: {insertDegradation:F2}x");

        // Final database integrity check
        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        _output.WriteLine($"Scalability test completed successfully");
        _output.WriteLine($"  Database scaled to {lastMetric.RecordCount:N0} records with acceptable performance degradation");
    }

    #endregion

    #region Helper Methods

    private async Task<bool> ExecuteStressOperation(TestDatabase db, int operationId, int threadId, string operationType)
    {
        switch (operationType)
        {
            case "INSERT":
                var data = $"stress_data_{operationId}";
                var checksum = data.Sum(c => c) % 1000000;
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO stress_test (id, thread_id, operation_type, data, timestamp, checksum) VALUES (@id, @threadId, @op, @data, @ts, @checksum)",
                    new[]
                    {
                        ("@id", operationId),
                        ("@threadId", threadId),
                        ("@op", operationType),
                        ("@data", data),
                        ("@ts", DateTimeOffset.Now.ToUnixTimeSeconds()),
                        ("@checksum", checksum)
                    });
                return true;

            case "SELECT":
                var results = await db.QueryAsync(
                    "SELECT * FROM stress_test WHERE thread_id = @threadId AND operation_type = 'INSERT' ORDER BY timestamp DESC LIMIT 10",
                    new[] { ("@threadId", threadId) });
                return results.Count >= 0;

            case "UPDATE":
                await db.ExecuteNonQueryAsync(
                    "UPDATE stress_test SET data = data || '_updated' WHERE id = @id",
                    new[] { ("@id", Random.Shared.Next(1, Math.Max(1, operationId))) });
                return true;

            case "DELETE":
                if (Random.Shared.Next(10) == 0) // Delete only 10% of the time
                {
                    await db.ExecuteNonQueryAsync(
                        "DELETE FROM stress_test WHERE id = @id",
                        new[] { ("@id", Random.Shared.Next(1, Math.Max(1, operationId - 100))) });
                }
                return true;

            case "AGGREGATE":
                await db.QuerySingleAsync(
                    "SELECT COUNT(*) as count, AVG(timestamp) as avg_ts FROM stress_test WHERE thread_id = @threadId",
                    new[] { ("@threadId", threadId) });
                return true;

            case "COMPLEX_QUERY":
                await db.QueryAsync(@"
                    SELECT s1.thread_id, COUNT(*) as count
                    FROM stress_test s1
                    JOIN stress_test s2 ON s1.thread_id = s2.thread_id
                    WHERE s1.timestamp > (SELECT AVG(timestamp) FROM stress_test WHERE thread_id = @threadId)
                    GROUP BY s1.thread_id
                    HAVING COUNT(*) > 5",
                    new[] { ("@threadId", threadId) });
                return true;

            default:
                return false;
        }
    }

    private async Task SetupComplexWorkloadSchema(TestDatabase db)
    {
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE customers (
                id INTEGER PRIMARY KEY,
                name TEXT,
                email TEXT,
                created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                name TEXT,
                price REAL,
                stock INTEGER,
                category TEXT
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                customer_id INTEGER,
                order_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                status TEXT,
                total REAL
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE order_items (
                id INTEGER PRIMARY KEY,
                order_id INTEGER,
                product_id INTEGER,
                quantity INTEGER,
                price REAL
            )");

        // Insert initial data
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO customers (id, name, email) VALUES (@id, @name, @email)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"Customer {i}"),
                    ("@email", $"customer{i}@test.com")
                });

            await db.ExecuteNonQueryAsync(
                "INSERT INTO products (id, name, price, stock, category) VALUES (@id, @name, @price, @stock, @category)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"Product {i}"),
                    ("@price", Random.Shared.NextDouble() * 1000),
                    ("@stock", Random.Shared.Next(0, 1000)),
                    ("@category", $"Category {i % 10}")
                });
        }
    }

    private async Task ProcessRandomOrder(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        using (var transaction = await db.BeginTransactionAsync())
        {
            var customerId = Random.Shared.Next(1, 1001);
            var orderDate = DateTimeOffset.Now;
            var status = new[] { "pending", "confirmed", "shipped", "delivered" }[Random.Shared.Next(4)];
            
            var orderId = await db.QuerySingleAsync<long>(
                "INSERT INTO orders (customer_id, order_date, status, total) VALUES (@custId, @date, @status, @total) RETURNING id",
                new[]
                {
                    ("@custId", customerId),
                    ("@date", orderDate),
                    ("@status", status),
                    ("@total", 0.0) // Will be updated
                },
                transaction);

            var itemCount = Random.Shared.Next(1, 6);
            var total = 0.0;

            for (int i = 0; i < itemCount; i++)
            {
                var productId = Random.Shared.Next(1, 1001);
                var quantity = Random.Shared.Next(1, 11);
                var price = Random.Shared.NextDouble() * 100;
                var itemTotal = quantity * price;
                total += itemTotal;

                await db.ExecuteNonQueryAsync(
                    "INSERT INTO order_items (order_id, product_id, quantity, price) VALUES (@orderId, @prodId, @qty, @price)",
                    new[]
                    {
                        ("@orderId", orderId),
                        ("@prodId", productId),
                        ("@qty", quantity),
                        ("@price", price)
                    },
                    transaction);
            }

            await db.ExecuteNonQueryAsync(
                "UPDATE orders SET total = @total WHERE id = @orderId",
                new[]
                {
                    ("@total", total),
                    ("@orderId", orderId)
                },
                transaction);

            await transaction.CommitAsync();
        }

        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task ProcessInventoryUpdate(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        using (var transaction = await db.BeginTransactionAsync())
        {
            var productId = Random.Shared.Next(1, 1001);
            var stockChange = Random.Shared.Next(-10, 11);
            
            await db.ExecuteNonQueryAsync(
                "UPDATE products SET stock = stock + @change WHERE id = @id",
                new[]
                {
                    ("@change", stockChange),
                    ("@id", productId)
                },
                transaction);

            await transaction.CommitAsync();
        }

        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task GenerateComplexReport(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        await db.QueryAsync(@"
            SELECT 
                c.name as customer_name,
                COUNT(o.id) as order_count,
                COALESCE(SUM(o.total), 0) as total_spent,
                AVG(o.total) as avg_order_value
            FROM customers c
            LEFT JOIN orders o ON c.id = o.customer_id
            WHERE c.created_at > datetime('now', '-30 days')
            GROUP BY c.id, c.name
            HAVING COUNT(o.id) > 0
            ORDER BY total_spent DESC
            LIMIT 100");

        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task PerformDataAnalysis(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        await db.QueryAsync(@"
            SELECT 
                p.category,
                COUNT(oi.id) as items_sold,
                SUM(oi.quantity * oi.price) as revenue,
                AVG(oi.price) as avg_price
            FROM products p
            JOIN order_items oi ON p.id = oi.product_id
            JOIN orders o ON oi.order_id = o.id
            WHERE o.order_date > datetime('now', '-7 days')
            GROUP BY p.category
            ORDER BY revenue DESC");

        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task PerformMaintenanceTask(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        // Vacuum operation (simulated)
        await db.QuerySingleAsync("PRAGMA incremental_vacuum(100)");
        
        // Index statistics update
        await db.QuerySingleAsync("ANALYZE");
        
        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task PerformRandomOperation(TestDatabase db, WorkloadStatistics stats)
    {
        var operationStart = Stopwatch.StartNew();
        
        var operations = new[]
        {
            "SELECT COUNT(*) FROM customers",
            "SELECT * FROM products ORDER BY price DESC LIMIT 10",
            "SELECT customer_id, COUNT(*) FROM orders GROUP BY customer_id",
            "SELECT category, AVG(price) FROM products GROUP BY category",
            "SELECT * FROM orders ORDER BY order_date DESC LIMIT 5"
        };

        var randomOperation = operations[Random.Shared.Next(operations.Length)];
        await db.QueryAsync(randomOperation);
        
        operationStart.Stop();
        stats.OperationTimes.Add(operationStart.ElapsedMilliseconds);
    }

    private async Task<DatabaseConsistencyResult> PerformConsistencyCheck(TestDatabase db)
    {
        var result = new DatabaseConsistencyResult();
        
        try
        {
            // Check foreign key consistency
            var fkCheck = await db.QueryAsync("PRAGMA foreign_key_check");
            if (fkCheck.Count > 0)
            {
                result.Issues.Add($"{fkCheck.Count} foreign key violations");
            }

            // Check table row counts
            var tables = new[] { "customers", "products", "orders", "order_items" };
            foreach (var table in tables)
            {
                try
                {
                    var count = await db.QuerySingleAsync($"SELECT COUNT(*) FROM {table}");
                    result.TotalRecords += (long)count[0];
                    result.TableCount++;
                }
                catch
                {
                    result.Issues.Add($"Table {table} not accessible");
                }
            }

            result.IsConsistent = result.Issues.Count == 0;
        }
        catch (Exception ex)
        {
            result.IsConsistent = false;
            result.Issues.Add($"Consistency check failed: {ex.Message}");
        }

        return result;
    }

    private void SetupLongRunningSchema(TestDatabase db)
    {
        // Implementation would create schema for long-running tests
    }

    private void SetupScalabilityTestSchema(TestDatabase db)
    {
        // Implementation would create schema for scalability tests
    }

    // Additional helper methods would be implemented here...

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

#region Helper Classes

public class ThreadOperationResult
{
    public int ThreadId { get; set; }
    public int TotalOperations { get; set; }
    public int SuccessfulOperations { get; set; }
    public int FailedOperations { get; set; }
    public long TotalDuration { get; set; }
    public double AverageOperationTime { get; set; }
    public List<OperationResult> Operations { get; set; } = new();
    public string? Error { get; set; }
}

public class OperationResult
{
    public int OperationId { get; set; }
    public string Type { get; set; } = string.Empty;
    public bool Success { get; set; }
    public long Duration { get; set; }
    public long Timestamp { get; set; }
    public string? Error { get; set; }
}

public class WorkloadStatistics
{
    public string Type { get; set; } = string.Empty;
    public long TotalOperations { get; set; }
    public List<Exception> Errors { get; set; } = new();
    public List<long> OperationTimes { get; set; } = new();
}

public class MemoryOperationResult
{
    public int RecordId { get; set; }
    public long OperationTime { get; set; }
    public long MemoryUsage { get; set; }
    public long GCMemory { get; set; }
    public string? Error { get; set; }
}

public class MemorySnapshot
{
    public long TotalMemory { get; set; }
    public long GCMemory { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
}

public class StabilityMetrics
{
    private readonly List<StabilityCheckpoint> _checkpoints = new();
    private readonly ConcurrentDictionary<string, List<Exception>> _errors = new();
    private long _totalOperations;
    private readonly List<long> _responseTimes = new();
    private long _initialMemoryUsage;
    private long _initialDatabaseSize;

    public StabilityMetrics()
    {
        _initialMemoryUsage = GC.GetTotalMemory(true);
        _initialDatabaseSize = 0; // Would be set from actual database file
    }

    public void RecordOperation(long responseTime)
    {
        Interlocked.Increment(ref _totalOperations);
        lock (_responseTimes)
        {
            _responseTimes.Add(responseTime);
        }
    }

    public void RecordError(string operation, Exception ex)
    {
        _errors.AddOrUpdate(operation, 
            new List<Exception> { ex }, 
            (_, list) => { list.Add(ex); return list; });
    }

    public StabilityCheckpoint TakeCheckpoint(string name)
    {
        var checkpoint = new StabilityCheckpoint
        {
            Name = name,
            Timestamp = DateTime.Now,
            TotalOperations = _totalOperations,
            ErrorCount = _errors.Values.Sum(list => list.Count),
            AverageResponseTime = _responseTimes.Count > 0 ? _responseTimes.Average() : 0,
            MaxResponseTime = _responseTimes.Count > 0 ? _responseTimes.Max() : 0,
            MemoryUsage = GC.GetTotalMemory(false),
            DatabaseSize = _initialDatabaseSize // Would be updated from actual file
        };

        lock (_checkpoints)
        {
            _checkpoints.Add(checkpoint);
        }

        return checkpoint;
    }

    public StabilityMetrics GetFinalMetrics()
    {
        return new StabilityMetrics
        {
            // Implementation would calculate final metrics
        };
    }
}

public class StabilityCheckpoint
{
    public string Name { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public long TotalOperations { get; set; }
    public int ErrorCount { get; set; }
    public double ErrorRate => TotalOperations > 0 ? (double)ErrorCount / TotalOperations : 0;
    public double AverageResponseTime { get; set; }
    public double MaxResponseTime { get; set; }
    public long MemoryUsage { get; set; }
    public long DatabaseSize { get; set; }
}

public class ScalabilityMetric
{
    public int RecordCount { get; set; }
    public long InsertTime { get; set; }
    public long MemoryUsage { get; set; }
    public long DatabaseSize { get; set; }
    public long QueryTime { get; set; }
    public long IndexQueryTime { get; set; }
    public long AggregateQueryTime { get; set; }
    public long UpdateTime { get; set; }
    public long TotalMemoryUsage { get; set; }
    public long TotalDatabaseSize { get; set; }
}

public class DatabaseConsistencyResult
{
    public bool IsConsistent { get; set; }
    public List<string> Issues { get; set; } = new();
    public long TotalRecords { get; set; }
    public int TableCount { get; set; }
}

public class PeriodicMemoryMonitor
{
    private readonly Timer _timer;
    private readonly List<MemorySnapshot> _snapshots = new();
    private bool _running;

    public PeriodicMemoryMonitor()
    {
        _timer = new Timer(TakeSnapshot, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        _running = true;
        _timer.Change(TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    public void Stop()
    {
        _running = false;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    private void TakeSnapshot(object? state)
    {
        if (!_running) return;

        var snapshot = new MemorySnapshot
        {
            TotalMemory = GC.GetTotalMemory(false),
            GCMemory = GC.GetTotalMemory(false) // Would get actual GC memory
        };

        lock (_snapshots)
        {
            _snapshots.Add(snapshot);
            // Keep only last 100 snapshots
            if (_snapshots.Count > 100)
            {
                _snapshots.RemoveAt(0);
            }
        }
    }

    public MemorySnapshot GetCurrentSnapshot()
    {
        return new MemorySnapshot
        {
            TotalMemory = GC.GetTotalMemory(false),
            GCMemory = GC.GetTotalMemory(false) // Would get actual GC memory
        };
    }
}

#endregion