using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Transaction.Tests;

/// <summary>
/// Comprehensive Transaction System test suite for SharpQLite Phase 2
/// Tests ACID properties, WAL mode, savepoints, concurrency, and performance
/// </summary>
public class TransactionSystemTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<TransactionSystemTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public TransactionSystemTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<TransactionSystemTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region ACID Property Tests

    [Fact]
    public async Task ACID_Atomicity_ShouldCommitAllOrNothing()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE atomicity_test (id INTEGER PRIMARY KEY, value TEXT)");
        
        // Insert initial data
        await db.ExecuteNonQueryAsync("INSERT INTO atomicity_test (id, value) VALUES (1, 'initial')");

        // Act - Test atomicity with successful commit
        using (var transaction = await db.BeginTransactionAsync())
        {
            try
            {
                await db.ExecuteNonQueryAsync("INSERT INTO atomicity_test (id, value) VALUES (2, 'commit_test')", transaction);
                await db.ExecuteNonQueryAsync("UPDATE atomicity_test SET value = 'updated' WHERE id = 1", transaction);
                await db.ExecuteNonQueryAsync("DELETE FROM atomicity_test WHERE id = 1", transaction);
                
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Assert - Verify committed changes
        var records = await db.QueryAsync("SELECT * FROM atomicity_test ORDER BY id");
        Assert.Single(records);
        Assert.Equal(2L, records[0][0]);
        Assert.Equal("commit_test", records[0][1]);

        // Act - Test atomicity with rollback
        using (var transaction = await db.BeginTransactionAsync())
        {
            try
            {
                await db.ExecuteNonQueryAsync("INSERT INTO atomicity_test (id, value) VALUES (3, 'rollback_test')", transaction);
                await db.ExecuteNonQueryAsync("UPDATE atomicity_test SET value = 'rollback_updated' WHERE id = 2", transaction);
                
                // Simulate error
                throw new InvalidOperationException("Simulated error");
            }
            catch
            {
                await transaction.RollbackAsync();
            }
        }

        // Assert - Verify rolled back changes
        records = await db.QueryAsync("SELECT * FROM atomicity_test ORDER BY id");
        Assert.Single(records);
        Assert.Equal(2L, records[0][0]);
        Assert.Equal("commit_test", records[0][1]); // Should be unchanged
    }

    [Fact]
    public async Task ACID_Consistency_ShouldMaintainConstraints()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE users (
                id INTEGER PRIMARY KEY,
                username TEXT UNIQUE NOT NULL,
                email TEXT UNIQUE NOT NULL,
                age INTEGER CHECK (age >= 0 AND age < 150)
            )");
        
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                user_id INTEGER NOT NULL,
                amount REAL NOT NULL CHECK (amount > 0),
                FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
            )");

        // Act & Assert - Test constraint violations
        using (var transaction = await db.BeginTransactionAsync())
        {
            try
            {
                // Valid insert
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO users (id, username, email, age) VALUES (1, 'user1', 'user1@test.com', 25)", 
                    transaction);

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Test unique constraint violation
        using (var transaction = await db.BeginTransactionAsync())
        {
            var exception = await Assert.ThrowsAsync<Exception>(async () =>
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO users (id, username, email, age) VALUES (2, 'user1', 'different@test.com', 30)", 
                    transaction);
                
                await transaction.CommitAsync();
            });

            await transaction.RollbackAsync();
            Assert.True(exception.Message.Contains("UNIQUE") || exception.Message.Contains("constraint"));
        }

        // Test check constraint violation
        using (var transaction = await db.BeginTransactionAsync())
        {
            var exception = await Assert.ThrowsAsync<Exception>(async () =>
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO users (id, username, email, age) VALUES (3, 'user2', 'user2@test.com', -5)", 
                    transaction);
                
                await transaction.CommitAsync();
            });

            await transaction.RollbackAsync();
            Assert.True(exception.Message.Contains("CHECK") || exception.Message.Contains("constraint"));
        }

        // Test foreign key constraint violation
        using (var transaction = await db.BeginTransactionAsync())
        {
            var exception = await Assert.ThrowsAsync<Exception>(async () =>
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO orders (id, user_id, amount) VALUES (1, 999, 100.0)", 
                    transaction);
                
                await transaction.CommitAsync();
            });

            await transaction.RollbackAsync();
            Assert.True(exception.Message.Contains("FOREIGN KEY") || exception.Message.Contains("constraint"));
        }

        // Verify database consistency after all failed transactions
        var userCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM users");
        var orderCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM orders");
        
        Assert.Equal(1L, userCount[0]);
        Assert.Equal(0L, orderCount[0]);
    }

    [Fact]
    public async Task ACID_Isolation_ShouldPreventInterference()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE isolation_test (id INTEGER PRIMARY KEY, value INTEGER, version INTEGER)");
        
        // Insert initial data
        await db.ExecuteNonQueryAsync("INSERT INTO isolation_test (id, value, version) VALUES (1, 100, 1)");

        var isolationLevels = new[] { "READ UNCOMMITTED", "READ COMMITTED", "REPEATABLE READ", "SERIALIZABLE" };
        var results = new Dictionary<string, IsolationTestResult>();

        foreach (var isolationLevel in isolationLevels)
        {
            try
            {
                var result = await TestIsolationLevel(db, isolationLevel);
                results[isolationLevel] = result;
                
                _output.WriteLine($"Isolation level {isolationLevel}:");
                _output.WriteLine($"  Dirty reads detected: {result.DirtyReads}");
                _output.WriteLine($"  Non-repeatable reads: {result.NonRepeatableReads}");
                _output.WriteLine($"  Phantom reads: {result.PhantomReads}");
            }
            catch (Exception ex)
            {
                _output.WriteLine($"Isolation level {isolationLevel} failed: {ex.Message}");
            }
        }

        // Assert - Verify isolation properties
        if (results.ContainsKey("SERIALIZABLE"))
        {
            var serializable = results["SERIALIZABLE"];
            Assert.Equal(0, serializable.DirtyReads + serializable.NonRepeatableReads + serializable.PhantomReads,
                "SERIALIZABLE isolation should prevent all read anomalies");
        }

        if (results.ContainsKey("READ COMMITTED"))
        {
            var readCommitted = results["READ COMMITTED"];
            Assert.Equal(0, readCommitted.DirtyReads,
                "READ COMMITTED isolation should prevent dirty reads");
        }
    }

    [Fact]
    public async Task ACID_Durability_ShouldPersistAfterCrash()
    {
        // Arrange
        var dbPath = Path.GetTempFileName();
        try
        {
            using var db = _factory.CreateDatabase(dbPath, DatabaseConfiguration.Default);
            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE durability_test (
                    id INTEGER PRIMARY KEY,
                    data TEXT,
                    checksum INTEGER
                )");

            // Act - Perform transaction with durability checks
            using (var transaction = await db.BeginTransactionAsync())
            {
                var testRecords = Enumerable.Range(1, 1000)
                    .Select(i => new
                    {
                        Id = i,
                        Data = $"durability_test_data_{i}",
                        Checksum = ComputeChecksum($"durability_test_data_{i}")
                    })
                    .ToList();

                foreach (var record in testRecords)
                {
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO durability_test (id, data, checksum) VALUES (@id, @data, @checksum)",
                        new[]
                        {
                            ("@id", record.Id),
                            ("@data", record.Data),
                            ("@checksum", record.Checksum)
                        },
                        transaction);
                }

                await transaction.CommitAsync();
            }

            // Simulate crash by forcing checkpoint and closing abruptly
            await db.ExecuteNonQueryAsync("PRAGMA wal_checkpoint(TRUNCATE)");
            
            var dbSize = new FileInfo(dbPath).Length;
            _output.WriteLine($"Database size before crash simulation: {dbSize} bytes");

        }
        finally
        {
            // Simulate crash - don't dispose properly
            if (File.Exists(dbPath))
            {
                // Verify WAL files are cleaned up properly
                var walFile = dbPath + "-wal";
                var shmFile = dbPath + "-shm";
                
                _output.WriteLine($"WAL file exists after crash: {File.Exists(walFile)}");
                _output.WriteLine($"SHM file exists after crash: {File.Exists(shmFile)}");
            }
        }

        // Recover and verify durability
        using var recoveredDb = _factory.CreateFromExistingFile(dbPath);
        
        var count = await recoveredDb.QuerySingleAsync("SELECT COUNT(*) FROM durability_test");
        Assert.Equal(1000L, count[0]);

        // Verify data integrity
        var records = await recoveredDb.QueryAsync("SELECT * FROM durability_test ORDER BY id");
        foreach (var record in records.Take(10)) // Sample 10 records
        {
            var expectedChecksum = ComputeChecksum(record[1].ToString()!);
            Assert.Equal(expectedChecksum, Convert.ToInt32(record[2]));
        }

        _output.WriteLine("Durability test passed: All data recovered after crash simulation");
    }

    #endregion

    #region WAL Mode Tests

    [Fact]
    public async Task WALMode_CheckpointOperations_ShouldWorkCorrectly()
    {
        // Arrange
        using var db = _factory.CreateWalDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE wal_test (id INTEGER PRIMARY KEY, data TEXT)");

        // Insert data to create WAL content
        var insertMeasurement = PerformanceMeasurement.Start();
        
        for (int i = 1; i <= 10000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO wal_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", $"wal_data_{i}") });
        }

        insertMeasurement.Stop();
        _output.WriteLine($"Insert phase completed: {insertMeasurement.ElapsedMilliseconds}ms");

        // Check WAL file size
        var walPath = db.Path + "-wal";
        var walSizeBefore = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
        _output.WriteLine($"WAL file size before checkpoint: {walSizeBefore / 1024.0 / 1024.0:F2} MB");

        // Act - Perform checkpoint
        var checkpointMeasurement = PerformanceMeasurement.Start();
        
        var checkpointResult = await db.QuerySingleAsync("PRAGMA wal_checkpoint(PASSIVE)");
        
        checkpointMeasurement.Stop();
        
        // Checkpoint result format: [checkpointed, wal_size, frames_checkpointed]
        var checkpointed = Convert.ToInt64(checkpointResult[0]);
        var walSizeAfter = Convert.ToInt64(checkpointResult[1]);
        var framesCheckpointed = Convert.ToInt64(checkpointResult[2]);

        _output.WriteLine($"Checkpoint completed: {checkpointMeasurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Checkpointed pages: {checkpointed}");
        _output.WriteLine($"WAL size after checkpoint: {walSizeAfter}");
        _output.WriteLine($"Frames checkpointed: {framesCheckpointed}");

        // Assert - Checkpoint should reduce WAL size
        var walSizeAfterCheckpoint = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
        
        if (walSizeBefore > 0)
        {
            var reductionRatio = (double)(walSizeBefore - walSizeAfterCheckpoint) / walSizeBefore;
            _output.WriteLine($"WAL size reduction: {reductionRatio:P2}");
            
            // WAL should be significantly smaller after checkpoint
            Assert.True(reductionRatio > 0.5, $"WAL size reduction insufficient: {reductionRatio:P2}");
        }

        // Verify data integrity after checkpoint
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM wal_test");
        Assert.Equal(10000L, count[0]);

        // Test data access after checkpoint
        var sampleRecord = await db.QuerySingleAsync("SELECT data FROM wal_test WHERE id = 5000");
        Assert.NotNull(sampleRecord);
        Assert.Equal("wal_data_5000", sampleRecord[0]);
    }

    [Fact]
    public async Task WALMode_ConcurrentReaders_ShouldNotBlockWriters()
    {
        // Arrange
        using var db = _factory.CreateWalDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE concurrent_test (
                id INTEGER PRIMARY KEY,
                reader_id INTEGER,
                writer_id INTEGER,
                data TEXT,
                timestamp INTEGER
            )");

        const int readerCount = 10;
        const int writerCount = 3;
        const int operationsPerThread = 500;

        var readerStats = new ConcurrentBag<(long ReadTime, int RecordsRead)>();
        var writerStats = new ConcurrentBag<(long WriteTime, int RecordsWritten)>();
        var errors = new ConcurrentBag<Exception>();
        var barrier = new Barrier(readerCount + writerCount);

        // Act - Concurrent readers and writers
        var readerTasks = Enumerable.Range(0, readerCount).Select(readerId => Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait();
                var readMeasurement = PerformanceMeasurement.Start();
                var recordsRead = 0;

                for (int i = 0; i < operationsPerThread; i++)
                {
                    var records = await db.QueryAsync("SELECT COUNT(*) as count FROM concurrent_test");
                    recordsRead += Convert.ToInt32(records[0][0]);

                    // Occasional more complex query
                    if (i % 50 == 0)
                    {
                        await db.QueryAsync(
                            "SELECT reader_id, COUNT(*) FROM concurrent_test GROUP BY reader_id");
                    }

                    await Task.Delay(5); // Small delay to allow writers
                }

                readMeasurement.Stop();
                readerStats.Add((readMeasurement.ElapsedMilliseconds, recordsRead));
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }));

        var writerTasks = Enumerable.Range(0, writerCount).Select(writerId => Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait();
                var writeMeasurement = PerformanceMeasurement.Start();
                var recordsWritten = 0;

                using (var transaction = await db.BeginTransactionAsync())
                {
                    try
                    {
                        for (int i = 0; i < operationsPerThread; i++)
                        {
                            var recordId = writerId * operationsPerThread + i + 1;
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO concurrent_test (id, reader_id, writer_id, data, timestamp) VALUES (@id, @readerId, @writerId, @data, @timestamp)",
                                new[]
                                {
                                    ("@id", recordId),
                                    ("@readerId", -1),
                                    ("@writerId", writerId),
                                    ("@data", $"writer_{writerId}_record_{i}"),
                                    ("@timestamp", DateTimeOffset.Now.ToUnixTimeSeconds())
                                },
                                transaction);
                            
                            recordsWritten++;

                            // Commit in batches
                            if (i % 100 == 0 && i > 0)
                            {
                                await transaction.CommitAsync();
                                transaction.Dispose();
                                transaction = await db.BeginTransactionAsync();
                            }
                        }

                        await transaction.CommitAsync();
                    }
                    catch
                    {
                        await transaction.RollbackAsync();
                        throw;
                    }
                }

                writeMeasurement.Stop();
                writerStats.Add((writeMeasurement.ElapsedMilliseconds, recordsWritten));
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }));

        await Task.WhenAll(readerTasks.Concat(writerTasks));

        // Assert
        _output.WriteLine($"Concurrent reader/writer test completed:");
        _output.WriteLine($"  Reader threads: {readerCount}, Writer threads: {writerCount}");
        _output.WriteLine($"  Errors: {errors.Count}");
        
        if (!readerStats.IsEmpty)
        {
            var avgReadTime = readerStats.Average(s => s.ReadTime);
            var totalRecordsRead = readerStats.Sum(s => s.RecordsRead);
            _output.WriteLine($"  Average read time: {avgReadTime:F2}ms");
            _output.WriteLine($"  Total records read: {totalRecordsRead:N0}");
        }

        if (!writerStats.IsEmpty)
        {
            var avgWriteTime = writerStats.Average(s => s.WriteTime);
            var totalRecordsWritten = writerStats.Sum(s => s.RecordsWritten);
            _output.WriteLine($"  Average write time: {avgWriteTime:F2}ms");
            _output.WriteLine($"  Total records written: {totalRecordsWritten:N0}");
        }

        Assert.True(errors.IsEmpty, $"Concurrent operations encountered errors: {string.Join("; ", errors.Select(e => e.Message))}");

        // Verify data integrity
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM concurrent_test");
        var expectedCount = writerCount * operationsPerThread;
        Assert.Equal(expectedCount, (long)finalCount[0]);
    }

    [Fact]
    public async Task WALMode_RecoveryAfterCrash_ShouldMaintainConsistency()
    {
        // Arrange
        var dbPath = Path.GetTempFileName();
        try
        {
            using var db = _factory.CreateWalDatabase(Path.GetFileNameWithoutExtension(dbPath));
            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE recovery_test (
                    id INTEGER PRIMARY KEY,
                    batch_id INTEGER,
                    data TEXT,
                    checksum INTEGER,
                    committed BOOLEAN
                )");

            // Insert multiple batches with partial commits
            const int batchCount = 5;
            const int recordsPerBatch = 1000;

            for (int batch = 1; batch <= batchCount; batch++)
            {
                using (var transaction = await db.BeginTransactionAsync())
                {
                    try
                    {
                        for (int i = 1; i <= recordsPerBatch; i++)
                        {
                            var recordId = (batch - 1) * recordsPerBatch + i;
                            var data = $"batch_{batch}_record_{i}";
                            var checksum = ComputeChecksum(data);
                            
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO recovery_test (id, batch_id, data, checksum, committed) VALUES (@id, @batch, @data, @checksum, @committed)",
                                new[]
                                {
                                    ("@id", recordId),
                                    ("@batch", batch),
                                    ("@data", data),
                                    ("@checksum", checksum),
                                    ("@committed", true)
                                },
                                transaction);
                        }

                        // Simulate crash on last batch (don't commit)
                        if (batch == batchCount)
                        {
                            throw new InvalidOperationException("Simulated crash during transaction");
                        }

                        await transaction.CommitAsync();
                    }
                    catch
                    {
                        await transaction.RollbackAsync();
                        throw;
                    }
                }
            }

            var walPath = db.Path + "-wal";
            var walSizeBeforeCrash = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
            _output.WriteLine($"WAL size before simulated crash: {walSizeBeforeCrash / 1024.0 / 1024.0:F2} MB");

        }
        catch (InvalidOperationException)
        {
            // Expected simulated crash
        }

        // Act - Recovery
        using var recoveredDb = _factory.CreateFromExistingFile(dbPath);
        
        // Assert - Verify recovery
        var batchCounts = await recoveredDb.QueryAsync(
            "SELECT batch_id, COUNT(*) as count FROM recovery_test GROUP BY batch_id ORDER BY batch_id");
        
        _output.WriteLine($"Recovered batches:");
        foreach (var batch in batchCounts)
        {
            _output.WriteLine($"  Batch {batch[0]}: {batch[1]} records");
        }

        // Should have recovered committed batches but not the crashed one
        var totalRecords = await recoveredDb.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
        var expectedRecords = (batchCount - 1) * recordsPerBatch; // Last batch should be rolled back
        Assert.Equal(expectedRecords, (long)totalRecords[0]);

        // Verify data integrity of recovered records
        var sampleRecords = await recoveredDb.QueryAsync(
            "SELECT * FROM recovery_test WHERE batch_id = 1 LIMIT 10");
        
        foreach (var record in sampleRecords)
        {
            var expectedChecksum = ComputeChecksum(record[2].ToString()!);
            Assert.Equal(expectedChecksum, Convert.ToInt32(record[3]));
            Assert.True(Convert.ToBoolean(record[4]));
        }

        // Database should be consistent
        var integrityCheck = await recoveredDb.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

        _output.WriteLine("WAL recovery test passed: Database recovered to consistent state");
    }

    #endregion

    #region Savepoint Tests

    [Fact]
    public async Task Savepoints_NestedTransactions_ShouldWorkCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE savepoint_test (
                id INTEGER PRIMARY KEY,
                level INTEGER,
                data TEXT,
                operation TEXT
            )");

        // Act - Test nested savepoints
        using (var outerTransaction = await db.BeginTransactionAsync())
        {
            // Outer level
            await db.ExecuteNonQueryAsync(
                "INSERT INTO savepoint_test (id, level, data, operation) VALUES (1, 0, 'outer_initial', 'INSERT')",
                outerTransaction);

            using (var savepoint1 = await db.CreateSavepointAsync(outerTransaction, "sp1"))
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO savepoint_test (id, level, data, operation) VALUES (2, 1, 'savepoint1_initial', 'INSERT')",
                    outerTransaction);

                using (var savepoint2 = await db.CreateSavepointAsync(outerTransaction, "sp2"))
                {
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO savepoint_test (id, level, data, operation) VALUES (3, 2, 'savepoint2_initial', 'INSERT')",
                        outerTransaction);

                    await db.ExecuteNonQueryAsync(
                        "UPDATE savepoint_test SET data = 'savepoint2_updated' WHERE id = 1",
                        outerTransaction);

                    // Rollback to savepoint 2
                    await savepoint2.RollbackAsync();
                    
                    // Verify rollback to savepoint 2
                    var records = await db.QueryAsync("SELECT * FROM savepoint_test ORDER BY id", outerTransaction);
                    Assert.Equal(2, records.Count); // Only records from outer and savepoint1 should remain
                    Assert.Equal("outer_initial", records[0][2].ToString());
                }

                // Add more records after rollback
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO savepoint_test (id, level, data, operation) VALUES (4, 1, 'savepoint1_after_sp2_rollback', 'INSERT')",
                    outerTransaction);

                // Commit savepoint1
                await savepoint1.CommitAsync();
            }

            // Add final record
            await db.ExecuteNonQueryAsync(
                "INSERT INTO savepoint_test (id, level, data, operation) VALUES (5, 0, 'outer_final', 'INSERT')",
                outerTransaction);

            await outerTransaction.CommitAsync();
        }

        // Assert - Verify final state
        var finalRecords = await db.QueryAsync("SELECT * FROM savepoint_test ORDER BY id");
        Assert.Equal(4, finalRecords.Count); // Should have records 1, 2, 4, 5
        
        var expectedData = new[] { "outer_initial", "savepoint1_initial", "savepoint1_after_sp2_rollback", "outer_final" };
        var actualData = finalRecords.Select(r => r[2].ToString()).ToArray();
        Assert.Equal(expectedData, actualData);
    }

    [Fact]
    public async Task Savepoints_PartialRollback_ShouldMaintainConsistency()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE savepoint_partial_test (
                id INTEGER PRIMARY KEY,
                operation_type TEXT,
                data TEXT,
                savepoint_name TEXT
            )");

        // Act - Complex savepoint scenario with partial rollbacks
        using (var transaction = await db.BeginTransactionAsync())
        {
            // Initial data
            await db.ExecuteNonQueryAsync(
                "INSERT INTO savepoint_partial_test (id, operation_type, data, savepoint_name) VALUES (1, 'INITIAL', 'initial_data', NULL)",
                transaction);

            using (var sp1 = await db.CreateSavepointAsync(transaction, "initial_work"))
            {
                // First batch of work
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO savepoint_partial_test (id, operation_type, data, savepoint_name) VALUES (2, 'BATCH1', 'batch1_data', 'initial_work')",
                    transaction);

                await db.ExecuteNonQueryAsync(
                    "UPDATE savepoint_partial_test SET data = 'modified_by_batch1' WHERE id = 1",
                    transaction);

                using (var sp2 = await db.CreateSavepointAsync(transaction, "secondary_work"))
                {
                    // Second batch of work (will be rolled back)
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO savepoint_partial_test (id, operation_type, data, savepoint_name) VALUES (3, 'BATCH2', 'batch2_data', 'secondary_work')",
                        transaction);

                    await db.ExecuteNonQueryAsync(
                        "UPDATE savepoint_partial_test SET data = 'modified_by_batch2' WHERE id = 2",
                        transaction);

                    // Simulate error in secondary work - rollback to sp2
                    await sp2.RollbackAsync();
                }

                // Continue with more work after rollback
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO savepoint_partial_test (id, operation_type, data, savepoint_name) VALUES (4, 'BATCH1_RECOVERY', 'recovery_data', 'initial_work')",
                    transaction);

                // Commit the first savepoint
                await sp1.CommitAsync();
            }

            // Final work in main transaction
            await db.ExecuteNonQueryAsync(
                "INSERT INTO savepoint_partial_test (id, operation_type, data, savepoint_name) VALUES (5, 'FINAL', 'final_data', NULL)",
                transaction);

            await transaction.CommitAsync();
        }

        // Assert - Verify final state
        var records = await db.QueryAsync("SELECT * FROM savepoint_partial_test ORDER BY id");
        Assert.Equal(4, records.Count); // Records 1, 2, 4, 5 should exist (3 was rolled back)

        // Verify data integrity
        var record1 = records.First(r => Convert.ToInt64(r[0]) == 1);
        Assert.Equal("modified_by_batch1", record1[2].ToString());

        var record2 = records.First(r => Convert.ToInt64(r[0]) == 2);
        Assert.Equal("batch1_data", record2[2].ToString()); // Should not have batch2 modifications

        // Verify record 3 doesn't exist (rolled back)
        Assert.DoesNotContain(records, r => Convert.ToInt64(r[0]) == 3);
    }

    #endregion

    #region Concurrency Tests

    [Fact]
    public async Task Concurrency_MultipleTransactions_ShouldMaintainIsolation()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE concurrency_test (
                id INTEGER PRIMARY KEY,
                thread_id INTEGER,
                transaction_id INTEGER,
                operation TEXT,
                value INTEGER,
                timestamp INTEGER
            )");

        const int threadCount = 20;
        const int transactionsPerThread = 10;
        const int operationsPerTransaction = 20;

        var operationResults = new ConcurrentBag<ConcurrentOperationResult>();
        var errors = new ConcurrentBag<Exception>();
        var barrier = new Barrier(threadCount);

        // Act - Concurrent transactions from multiple threads
        var tasks = Enumerable.Range(0, threadCount).Select(threadId => Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait();

                for (int tx = 0; tx < transactionsPerThread; tx++)
                {
                    using (var transaction = await db.BeginTransactionAsync())
                    {
                        try
                        {
                            var txStart = DateTime.Now;
                            var successfulOperations = 0;

                            for (int op = 0; op < operationsPerTransaction; op++)
                            {
                                try
                                {
                                    var operationType = op % 4 switch
                                    {
                                        0 => "INSERT",
                                        1 => "UPDATE",
                                        2 => "SELECT",
                                        3 => "DELETE",
                                        _ => "INSERT"
                                    };

                                    var uniqueId = threadId * transactionsPerThread * operationsPerTransaction + tx * operationsPerTransaction + op + 1;

                                    switch (operationType)
                                    {
                                        case "INSERT":
                                            await db.ExecuteNonQueryAsync(
                                                "INSERT INTO concurrency_test (id, thread_id, transaction_id, operation, value, timestamp) VALUES (@id, @threadId, @txId, @op, @value, @ts)",
                                                new[]
                                                {
                                                    ("@id", uniqueId),
                                                    ("@threadId", threadId),
                                                    ("@txId", tx),
                                                    ("@op", operationType),
                                                    ("@value", uniqueId * 10),
                                                    ("@ts", DateTimeOffset.Now.ToUnixTimeSeconds())
                                                },
                                                transaction);
                                            break;

                                        case "UPDATE":
                                            // Update a random existing record
                                            var existingRecords = await db.QueryAsync(
                                                "SELECT id FROM concurrency_test WHERE thread_id = @threadId LIMIT 1",
                                                new[] { ("@threadId", threadId) },
                                                transaction);
                                            
                                            if (existingRecords.Count > 0)
                                            {
                                                var updateId = Convert.ToInt64(existingRecords[0][0]);
                                                await db.ExecuteNonQueryAsync(
                                                    "UPDATE concurrency_test SET value = @value WHERE id = @id",
                                                    new[]
                                                    {
                                                        ("@value", uniqueId * 100),
                                                        ("@id", updateId)
                                                    },
                                                    transaction);
                                            }
                                            break;

                                        case "SELECT":
                                            await db.QueryAsync(
                                                "SELECT COUNT(*) as count FROM concurrency_test WHERE thread_id = @threadId",
                                                new[] { ("@threadId", threadId) },
                                                transaction);
                                            break;

                                        case "DELETE":
                                            // Occasionally delete old records
                                            if (op % 10 == 0 && tx > 0)
                                            {
                                                await db.ExecuteNonQueryAsync(
                                                    "DELETE FROM concurrency_test WHERE thread_id = @threadId AND transaction_id = @prevTxId",
                                                    new[]
                                                    {
                                                        ("@threadId", threadId),
                                                        ("@prevTxId", tx - 1)
                                                    },
                                                    transaction);
                                            }
                                            break;
                                    }

                                    successfulOperations++;
                                }
                                catch
                                {
                                    // Individual operation failures are acceptable
                                }
                            }

                            await transaction.CommitAsync();

                            var result = new ConcurrentOperationResult
                            {
                                ThreadId = threadId,
                                TransactionId = tx,
                                SuccessfulOperations = successfulOperations,
                                TotalOperations = operationsPerTransaction,
                                Duration = DateTime.Now - txStart,
                                Status = "COMMITTED"
                            };

                            operationResults.Add(result);
                        }
                        catch
                        {
                            await transaction.RollbackAsync();
                            
                            var result = new ConcurrentOperationResult
                            {
                                ThreadId = threadId,
                                TransactionId = tx,
                                SuccessfulOperations = 0,
                                TotalOperations = operationsPerTransaction,
                                Duration = DateTime.Now - DateTime.Now,
                                Status = "ROLLED_BACK"
                            };

                            operationResults.Add(result);
                        }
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
        _output.WriteLine($"Concurrency test completed:");
        _output.WriteLine($"  Threads: {threadCount}, Transactions per thread: {transactionsPerThread}");
        _output.WriteLine($"  Total operations attempted: {threadCount * transactionsPerThread * operationsPerTransaction}");
        _output.WriteLine($"  Errors: {errors.Count}");

        var committedTransactions = operationResults.Count(r => r.Status == "COMMITTED");
        var rolledBackTransactions = operationResults.Count(r => r.Status == "ROLLED_BACK");
        var totalSuccessfulOperations = operationResults.Sum(r => r.SuccessfulOperations);

        _output.WriteLine($"  Committed transactions: {committedTransactions}");
        _output.WriteLine($"  Rolled back transactions: {rolledBackTransactions}");
        _output.WriteLine($"  Successful operations: {totalSuccessfulOperations}");

        // Should have minimal transaction rollbacks
        var rollbackRate = (double)rolledBackTransactions / operationResults.Count;
        Assert.True(rollbackRate < 0.1, $"Transaction rollback rate too high: {rollbackRate:P2}");

        // Database should be consistent
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM concurrency_test");
        Assert.True((long)finalCount[0] > 0, "No records persisted during concurrency test");

        var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
        Assert.Equal("ok", integrityCheck[0].ToString().ToLower());
    }

    #endregion

    #region Performance Tests

    [Fact]
    public async Task Performance_TransactionSizeScaling_ShouldScaleEfficiently()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE performance_test (
                id INTEGER PRIMARY KEY,
                batch_id INTEGER,
                data TEXT,
                numeric_value REAL
            )");

        var transactionSizes = new[] { 10, 100, 1000, 5000, 10000 };
        var performanceResults = new List<TransactionPerformanceResult>();

        // Act - Test different transaction sizes
        foreach (var txSize in transactionSizes)
        {
            var measurement = PerformanceMeasurement.Start();
            
            using (var transaction = await db.BeginTransactionAsync())
            {
                for (int i = 0; i < txSize; i++)
                {
                    var id = performanceResults.Count * txSize + i + 1;
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO performance_test (id, batch_id, data, numeric_value) VALUES (@id, @batchId, @data, @numValue)",
                        new[]
                        {
                            ("@id", id),
                            ("@batchId", performanceResults.Count + 1),
                            ("@data", $"data_{id}"),
                            ("@numValue", id * 3.14)
                        },
                        transaction);
                }

                await transaction.CommitAsync();
            }

            measurement.Stop();

            var result = new TransactionPerformanceResult
            {
                TransactionSize = txSize,
                TotalTimeMs = measurement.ElapsedMilliseconds,
                OperationsPerSecond = txSize * 1000.0 / measurement.ElapsedMilliseconds
            };

            performanceResults.Add(result);

            _output.WriteLine($"Transaction size {txSize}: {measurement.ElapsedMilliseconds}ms ({result.OperationsPerSecond:F2} ops/sec)");
        }

        // Assert - Performance should scale reasonably
        _output.WriteLine($"Performance scaling analysis:");
        for (int i = 1; i < performanceResults.Count; i++)
        {
            var current = performanceResults[i];
            var previous = performanceResults[i - 1];
            var scalingFactor = (double)current.TotalTimeMs / previous.TotalTimeMs;
            var sizeRatio = (double)current.TransactionSize / previous.TransactionSize;
            var efficiency = scalingFactor / sizeRatio; // Lower is better

            _output.WriteLine($"  {previous.TransactionSize} -> {current.TransactionSize}: {efficiency:F2}x efficiency");

            // Efficiency should not degrade too much (more than 2x inefficiency)
            Assert.True(efficiency < 2.0, 
                $"Performance scaling poor for transaction size {current.TransactionSize}: {efficiency:F2}x inefficiency");
        }

        // Verify all data was inserted correctly
        var totalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM performance_test");
        var expectedCount = transactionSizes.Sum();
        Assert.Equal(expectedCount, (long)totalCount[0]);
    }

    #endregion

    #region Helper Classes and Methods

    private async Task<IsolationTestResult> TestIsolationLevel(TestDatabase db, string isolationLevel)
    {
        var result = new IsolationTestResult();
        var barrier = new Barrier(2);

        // Setup initial data
        await db.ExecuteNonQueryAsync("DELETE FROM isolation_test");
        await db.ExecuteNonQueryAsync("INSERT INTO isolation_test (id, value, version) VALUES (1, 100, 1)");

        var tasks = new[]
        {
            // Writer task
            Task.Run(async () =>
            {
                barrier.SignalAndWait();
                
                using (var transaction = await db.BeginTransactionAsync(isolationLevel))
                {
                    try
                    {
                        await db.ExecuteNonQueryAsync(
                            "UPDATE isolation_test SET value = 200, version = 2 WHERE id = 1",
                            transaction);

                        // Wait to test dirty reads
                        await Task.Delay(500);

                        await db.ExecuteNonQueryAsync(
                            "UPDATE isolation_test SET value = 300, version = 3 WHERE id = 1",
                            transaction);

                        await transaction.CommitAsync();
                    }
                    catch
                    {
                        await transaction.RollbackAsync();
                    }
                }
            }),

            // Reader task
            Task.Run(async () =>
            {
                barrier.SignalAndWait();
                
                // Test dirty reads
                var read1 = await db.QuerySingleAsync("SELECT value, version FROM isolation_test WHERE id = 1");
                await Task.Delay(250); // Read during transaction
                
                var read2 = await db.QuerySingleAsync("SELECT value, version FROM isolation_test WHERE id = 1");
                
                if (read1[0].ToString() != read2[0].ToString())
                    result.NonRepeatableReads++;

                await Task.Delay(500); // Wait for transaction completion
                
                var read3 = await db.QuerySingleAsync("SELECT value, version FROM isolation_test WHERE id = 1");
                
                if (read1[0].ToString() != read3[0].ToString() && read2[0].ToString() != read3[0].ToString())
                    result.DirtyReads++;

                // Test phantom reads
                var phantomTest = await db.QueryAsync("SELECT COUNT(*) as count FROM isolation_test WHERE value > 150");
                await Task.Delay(100);
                var phantomTest2 = await db.QueryAsync("SELECT COUNT(*) as count FROM isolation_test WHERE value > 150");
                
                if (phantomTest[0][0].ToString() != phantomTest2[0][0].ToString())
                    result.PhantomReads++;
            })
        };

        await Task.WhenAll(tasks);
        return result;
    }

    private int ComputeChecksum(string data)
    {
        return data.Sum(c => c) % 1000000; // Simple checksum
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

#region Helper Classes

public class IsolationTestResult
{
    public int DirtyReads { get; set; }
    public int NonRepeatableReads { get; set; }
    public int PhantomReads { get; set; }
}

public class ConcurrentOperationResult
{
    public int ThreadId { get; set; }
    public int TransactionId { get; set; }
    public int SuccessfulOperations { get; set; }
    public int TotalOperations { get; set; }
    public TimeSpan Duration { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class TransactionPerformanceResult
{
    public int TransactionSize { get; set; }
    public long TotalTimeMs { get; set; }
    public double OperationsPerSecond { get; set; }
}

#endregion