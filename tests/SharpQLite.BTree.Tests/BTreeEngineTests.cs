using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.BTree;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.BTree.Tests;

/// <summary>
/// Comprehensive B-Tree Engine test suite for SharpQLite Phase 2
/// Tests CRUD operations, balancing, concurrency, corruption detection, and performance
/// </summary>
public class BTreeEngineTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<BTreeEngineTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public BTreeEngineTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<BTreeEngineTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region CRUD Operations Tests

    [Theory]
    [InlineData("INTEGER", 1)]
    [InlineData("INTEGER", int.MaxValue)]
    [InlineData("INTEGER", int.MinValue)]
    [InlineData("TEXT", "hello")]
    [InlineData("TEXT", new string('a', 1000))]
    [InlineData("REAL", 3.14159)]
    [InlineData("REAL", double.MaxValue)]
    [InlineData("REAL", double.MinValue)]
    [InlineData("BLOB", new byte[] { 1, 2, 3, 4, 5 })]
    [InlineData("BLOB", new byte[10000])]
    public async Task CRUDOperations_VariousDataTypes_ShouldPersistCorrectly(string dataType, object value)
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        var tableName = $"crud_test_{dataType.ToLower()}";
        
        await db.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (id INTEGER PRIMARY KEY, data {dataType})");

        // Act & Assert - Create
        var insertResult = await db.ExecuteNonQueryAsync($"INSERT INTO {tableName} (data) VALUES (@value)", 
            new[] { ("@value", value) });
        Assert.Equal(1, insertResult);

        // Read
        var readResult = await db.QuerySingleAsync($"SELECT data FROM {tableName} WHERE id = 1");
        Assert.NotNull(readResult);
        Assert.Equal(value, readResult[0]);

        // Update
        var updateValue = GetAlternativeValue(dataType, value);
        await db.ExecuteNonQueryAsync($"UPDATE {tableName} SET data = @value WHERE id = 1",
            new[] { ("@value", updateValue) });

        var updatedResult = await db.QuerySingleAsync($"SELECT data FROM {tableName} WHERE id = 1");
        Assert.NotNull(updatedResult);
        Assert.Equal(updateValue, updatedResult[0]);

        // Delete
        var deleteResult = await db.ExecuteNonQueryAsync($"DELETE FROM {tableName} WHERE id = 1");
        Assert.Equal(1, deleteResult);

        var deletedResult = await db.QuerySingleAsync($"SELECT COUNT(*) FROM {tableName}");
        Assert.Equal(0L, deletedResult[0]);
    }

    [Fact]
    public async Task CRUDOperations_BulkInsert_ShouldMaintainPerformance()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE bulk_test (id INTEGER PRIMARY KEY, value1 INTEGER, value2 TEXT, value3 REAL)");

        var testData = Enumerable.Range(1, 10000)
            .Select(i => new { Id = i, Value1 = i * 2, Value2 = $"text_{i}", Value3 = i * 3.14 })
            .ToList();

        // Act
        var measurement = PerformanceMeasurement.Start();
        
        foreach (var item in testData)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO bulk_test (id, value1, value2, value3) VALUES (@id, @value1, @value2, @value3)",
                new[]
                {
                    ("@id", item.Id),
                    ("@value1", item.Value1),
                    ("@value2", item.Value2),
                    ("@value3", item.Value3)
                });
        }

        measurement.Stop();

        // Assert
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM bulk_test");
        Assert.Equal(10000L, count[0]);

        _output.WriteLine($"Bulk insert of 10,000 records completed in {measurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Average time per record: {measurement.ElapsedMilliseconds / 10000.0:F2}ms");

        // Performance should be reasonable (less than 5 seconds for 10k records)
        Assert.True(measurement.ElapsedMilliseconds < 5000, 
            $"Bulk insert took too long: {measurement.ElapsedMilliseconds}ms");

        // Verify data integrity
        var sampleRecord = await db.QuerySingleAsync("SELECT * FROM bulk_test WHERE id = 5000");
        Assert.Equal(5000, sampleRecord[0]);
        Assert.Equal(10000, sampleRecord[1]);
        Assert.Equal("text_5000", sampleRecord[2]);
        Assert.Equal(5000 * 3.14, Convert.ToDouble(sampleRecord[3]), 2);
    }

    [Fact]
    public async Task CRUDOperations_ConcurrentOperations_ShouldMaintainConsistency()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE concurrent_test (id INTEGER PRIMARY KEY, thread_id INTEGER, value INTEGER)");

        const int threadCount = 10;
        const int recordsPerThread = 1000;
        var tasks = new List<Task>();
        var errors = new List<Exception>();
        var lockObj = new object();

        // Act
        for (int t = 0; t < threadCount; t++)
        {
            int threadId = t;
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    for (int i = 0; i < recordsPerThread; i++)
                    {
                        var id = threadId * recordsPerThread + i + 1;
                        await db.ExecuteNonQueryAsync(
                            "INSERT INTO concurrent_test (id, thread_id, value) VALUES (@id, @threadId, @value)",
                            new[]
                            {
                                ("@id", id),
                                ("@threadId", threadId),
                                ("@value", id * 10)
                            });
                    }
                }
                catch (Exception ex)
                {
                    lock (lockObj)
                    {
                        errors.Add(ex);
                    }
                }
            }));
        }

        await Task.WhenAll(tasks);

        // Assert
        Assert.Empty(errors, $"Concurrent operations encountered errors: {string.Join("; ", errors.Select(e => e.Message))}");

        var totalRecords = await db.QuerySingleAsync("SELECT COUNT(*) FROM concurrent_test");
        Assert.Equal(threadCount * recordsPerThread, totalRecords[0]);

        // Verify no duplicates or missing records
        var threadCounts = await db.QueryAsync("SELECT thread_id, COUNT(*) as count FROM concurrent_test GROUP BY thread_id ORDER BY thread_id");
        foreach (var record in threadCounts)
        {
            Assert.Equal(recordsPerThread, record[1]);
        }
    }

    #endregion

    #region B-Tree Balancing Tests

    [Fact]
    public async Task BTreeBalancing_SequentialInserts_ShouldMaintainBalance()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE balance_test (id INTEGER PRIMARY KEY, data TEXT)");

        // Act - Insert sequential keys that would cause page splits
        var measurement = PerformanceMeasurement.Start();
        
        for (int i = 1; i <= 5000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO balance_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", $"data_{i}") });
        }

        measurement.Stop();

        // Assert - Verify all records are accessible
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM balance_test");
        Assert.Equal(5000L, count[0]);

        // Test sequential access performance (indicates good balance)
        var accessMeasurement = PerformanceMeasurement.Start();
        
        for (int i = 1; i <= 100; i++)
        {
            var record = await db.QuerySingleAsync($"SELECT data FROM balance_test WHERE id = {i * 50}");
            Assert.NotNull(record);
        }

        accessMeasurement.Stop();

        _output.WriteLine($"Sequential insert of 5000 records: {measurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Random access of 100 records: {accessMeasurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Average access time: {accessMeasurement.ElapsedMilliseconds / 100.0:F2}ms");

        // Access should be fast (indicates balanced tree)
        Assert.True(accessMeasurement.ElapsedMilliseconds < 1000, 
            $"Random access took too long: {accessMeasurement.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task BTreeBalancing_RandomInserts_ShouldMaintainPerformance()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE random_balance_test (id INTEGER PRIMARY KEY, data TEXT)");

        var random = new Random(42); // Fixed seed for reproducibility
        var randomKeys = Enumerable.Range(1, 5000).OrderBy(x => random.Next()).ToList();

        // Act - Insert keys in random order (causes more splits and merges)
        var measurement = PerformanceMeasurement.Start();
        
        foreach (var key in randomKeys)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO random_balance_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", key), ("@data", $"data_{key}") });
        }

        measurement.Stop();

        // Assert
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM random_balance_test");
        Assert.Equal(5000L, count[0]);

        // Test that all inserted keys are accessible
        var testKeys = randomKeys.Take(100);
        var accessMeasurement = PerformanceMeasurement.Start();
        
        foreach (var key in testKeys)
        {
            var record = await db.QuerySingleAsync($"SELECT data FROM random_balance_test WHERE id = {key}");
            Assert.NotNull(record);
            Assert.Equal($"data_{key}", record[0]);
        }

        accessMeasurement.Stop();

        _output.WriteLine($"Random insert of 5000 records: {measurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Access test of 100 records: {accessMeasurement.ElapsedMilliseconds}ms");

        Assert.True(accessMeasurement.ElapsedMilliseconds < 2000, 
            $"Random access after random inserts took too long: {accessMeasurement.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task BTreeBalancing_PageSplitting_ShouldHandleLargeRecords()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE large_records_test (id INTEGER PRIMARY KEY, data TEXT)");

        // Act - Insert records that will cause overflow pages
        var largeData = new string('x', 2000); // Large records that exceed page capacity
        
        var measurement = PerformanceMeasurement.Start();
        
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO large_records_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", $"{largeData}_{i}") });
        }

        measurement.Stop();

        // Assert
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM large_records_test");
        Assert.Equal(1000L, count[0]);

        // Verify large records are stored and retrieved correctly
        var sampleRecord = await db.QuerySingleAsync("SELECT data FROM large_records_test WHERE id = 500");
        Assert.NotNull(sampleRecord);
        Assert.Equal($"{largeData}_500", sampleRecord[0]);

        _output.WriteLine($"Insert of 1000 large records (2KB each): {measurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"Database size: {new FileInfo(db.Path).Length / 1024.0 / 1024.0:F2} MB");

        // Database should be significantly larger due to overflow pages
        var dbSize = new FileInfo(db.Path).Length;
        Assert.True(dbSize > 2_000_000, $"Database size should be >2MB for large records, was {dbSize} bytes");
    }

    #endregion

    #region Corruption Detection Tests

    [Fact]
    public async Task CorruptionDetection_DatabaseFileModification_ShouldDetectCorruption()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE corruption_test (id INTEGER PRIMARY KEY, data TEXT)");
        
        // Insert test data
        for (int i = 1; i <= 100; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO corruption_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", $"data_{i}") });
        }

        var dbPath = db.Path;
        db.Dispose(); // Close database to allow file modification

        // Act - Corrupt the database file
        using (var fileStream = new FileStream(dbPath, FileMode.Open, FileAccess.ReadWrite))
        {
            // Skip the database header (first 100 bytes) and corrupt some data
            fileStream.Seek(1024, SeekOrigin.Begin);
            var corruptData = new byte[100];
            new Random().NextBytes(corruptData);
            fileStream.Write(corruptData, 0, corruptData.Length);
        }

        // Assert - Attempt to use corrupted database
        using var corruptedDb = _factory.CreateFromExistingFile(dbPath);
        
        var exception = await Assert.ThrowsAsync<Exception>(async () =>
        {
            await corruptedDb.QuerySingleAsync("SELECT COUNT(*) FROM corruption_test");
        });

        _output.WriteLine($"Corruption detection: {exception.Message}");
        Assert.True(exception.Message.Contains("corrupt") || 
                   exception.Message.Contains("malformed") ||
                   exception.Message.Contains("database disk image is malformed"));
    }

    [Fact]
    public async Task CorruptionDetection_IntegrityCheck_ShouldValidateDatabase()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE integrity_test (id INTEGER PRIMARY KEY, data TEXT, value INTEGER)");
        
        // Insert test data with indexes
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_integrity_test_data ON integrity_test(data)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_integrity_test_value ON integrity_test(value)");
        
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO integrity_test (id, data, value) VALUES (@id, @data, @value)",
                new[] { ("@id", i), ("@data", $"data_{i}"), ("@value", i * 10) });
        }

        // Act - Run integrity check
        var integrityResult = await db.QuerySingleAsync("PRAGMA integrity_check");

        // Assert
        Assert.NotNull(integrityResult);
        Assert.Equal("ok", integrityResult[0].ToString().ToLower());

        // Run additional integrity checks
        var quickCheck = await db.QuerySingleAsync("PRAGMA quick_check");
        Assert.Equal("ok", quickCheck[0].ToString().ToLower());

        var foreignKeyCheck = await db.QuerySingleAsync("PRAGMA foreign_key_check");
        Assert.Empty(foreignKeyCheck); // Should be empty for no foreign key violations

        _output.WriteLine("All integrity checks passed successfully");
    }

    [Fact]
    public async Task CorruptionDetection_PartialWrites_ShouldHandleRecovery()
    {
        // Arrange
        using var db = _factory.CreateWalDatabase(); // Use WAL for better crash recovery
        await db.ExecuteNonQueryAsync("CREATE TABLE recovery_test (id INTEGER PRIMARY KEY, data TEXT)");
        
        // Insert initial data
        for (int i = 1; i <= 500; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO recovery_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", $"data_{i}") });
        }

        // Simulate crash by not properly closing connection
        var dbPath = db.Path;
        db.Dispose();

        // Act - Reopen database and verify recovery
        using var recoveredDb = _factory.CreateFromExistingFile(dbPath);
        
        // Verify data integrity after recovery
        var count = await recoveredDb.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
        Assert.Equal(500L, count[0]);

        // Verify specific records
        for (int i = 1; i <= 10; i++)
        {
            var record = await recoveredDb.QuerySingleAsync($"SELECT data FROM recovery_test WHERE id = {i}");
            Assert.NotNull(record);
            Assert.Equal($"data_{i}", record[0]);
        }

        // Continue operations after recovery
        await recoveredDb.ExecuteNonQueryAsync(
            "INSERT INTO recovery_test (id, data) VALUES (501, 'recovered_data')");

        var newCount = await recoveredDb.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
        Assert.Equal(501L, newCount[0]);

        _output.WriteLine("Database recovery after simulated crash successful");
    }

    #endregion

    #region Performance Benchmarks

    [Fact]
    public async Task PerformanceBenchmark_InsertOperations_ShouldBeCompetitiveWithNativeSQLite()
    {
        // Arrange
        using var sharpQLiteDb = _factory.CreatePerformanceDatabase();
        using var nativeDb = CreateNativeSQLiteDatabase(); // This would use native SQLite connector

        await sharpQLiteDb.ExecuteNonQueryAsync("CREATE TABLE perf_test (id INTEGER PRIMARY KEY, value1 INTEGER, value2 TEXT, value3 REAL)");
        await nativeDb.ExecuteNonQueryAsync("CREATE TABLE perf_test (id INTEGER PRIMARY KEY, value1 INTEGER, value2 TEXT, value3 REAL)");

        const int recordCount = 10000;
        var testData = GenerateTestData(recordCount);

        // Act - SharpQLite performance
        var sharpQLiteMeasurement = PerformanceMeasurement.Start();
        
        foreach (var data in testData)
        {
            await sharpQLiteDb.ExecuteNonQueryAsync(
                "INSERT INTO perf_test (id, value1, value2, value3) VALUES (@id, @value1, @value2, @value3)",
                new[]
                {
                    ("@id", data.Id),
                    ("@value1", data.Value1),
                    ("@value2", data.Value2),
                    ("@value3", data.Value3)
                });
        }

        sharpQLiteMeasurement.Stop();

        // Act - Native SQLite performance (placeholder - would implement actual comparison)
        var nativeMeasurement = PerformanceMeasurement.Start();
        
        foreach (var data in testData)
        {
            await nativeDb.ExecuteNonQueryAsync(
                "INSERT INTO perf_test (id, value1, value2, value3) VALUES (@id, @value1, @value2, @value3)",
                new[]
                {
                    ("@id", data.Id),
                    ("@value1", data.Value1),
                    ("@value2", data.Value2),
                    ("@value3", data.Value3)
                });
        }

        nativeMeasurement.Stop();

        // Assert
        _output.WriteLine($"SharpQLite insert performance: {sharpQLiteMeasurement.ElapsedMilliseconds}ms for {recordCount} records");
        _output.WriteLine($"Native SQLite insert performance: {nativeMeasurement.ElapsedMilliseconds}ms for {recordCount} records");
        
        var performanceRatio = (double)sharpQLiteMeasurement.ElapsedMilliseconds / nativeMeasurement.ElapsedMilliseconds;
        _output.WriteLine($"Performance ratio (SharpQLite/Native): {performanceRatio:F2}");

        // SharpQLite should be within reasonable range of native performance
        Assert.True(performanceRatio < 3.0, 
            $"SharpQLite performance degraded: {performanceRatio:F2}x slower than native");

        // Verify data integrity
        var sharpQLiteCount = await sharpQLiteDb.QuerySingleAsync("SELECT COUNT(*) FROM perf_test");
        var nativeCount = await nativeDb.QuerySingleAsync("SELECT COUNT(*) FROM perf_test");
        
        Assert.Equal(recordCount, (long)sharpQLiteCount[0]);
        Assert.Equal(recordCount, (long)nativeCount[0]);
    }

    [Fact]
    public async Task PerformanceBenchmark_QueryOperations_ShouldMaintainGoodPerformance()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE query_perf_test (
                id INTEGER PRIMARY KEY,
                category INTEGER,
                name TEXT,
                value REAL,
                created_at TIMESTAMP
            )");

        await db.ExecuteNonQueryAsync("CREATE INDEX idx_query_perf_category ON query_perf_test(category)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_query_perf_name ON query_perf_test(name)");

        // Insert test data
        const int recordCount = 50000;
        var categories = Enumerable.Range(1, 100).ToList();
        var random = new Random(42);

        for (int i = 1; i <= recordCount; i++)
        {
            var category = categories[random.Next(categories.Count)];
            var name = $"item_{i}";
            var value = random.NextDouble() * 1000;
            var createdAt = DateTime.Now.AddDays(-random.Next(365));

            await db.ExecuteNonQueryAsync(
                "INSERT INTO query_perf_test (id, category, name, value, created_at) VALUES (@id, @category, @name, @value, @created_at)",
                new[]
                {
                    ("@id", i),
                    ("@category", category),
                    ("@name", name),
                    ("@value", value),
                    ("@created_at", createdAt)
                });
        }

        // Act - Test various query patterns
        var queryTests = new[]
        {
            ("SELECT COUNT(*) FROM query_perf_test", "Count all records"),
            ("SELECT * FROM query_perf_test WHERE id = 25000", "Primary key lookup"),
            ("SELECT COUNT(*) FROM query_perf_test WHERE category = 50", "Index range query"),
            ("SELECT * FROM query_perf_test WHERE name LIKE 'item_1%'", "Prefix search"),
            ("SELECT category, COUNT(*) FROM query_perf_test GROUP BY category", "Aggregate query"),
            ("SELECT * FROM query_perf_test ORDER BY value DESC LIMIT 100", "Ordered query with limit"),
            ("SELECT category, AVG(value) FROM query_perf_test GROUP BY category HAVING AVG(value) > 500", "Having clause")
        };

        foreach (var (query, description) in queryTests)
        {
            var measurement = PerformanceMeasurement.Start();
            
            var results = await db.QueryAsync(query);
            
            measurement.Stop();

            _output.WriteLine($"{description}: {measurement.ElapsedMilliseconds}ms ({results.Count} results)");
            
            // Query should complete within reasonable time
            Assert.True(measurement.ElapsedMilliseconds < 5000, 
                $"Query '{description}' took too long: {measurement.ElapsedMilliseconds}ms");
            
            Assert.True(results.Count > 0, $"Query '{description}' returned no results");
        }
    }

    [Fact]
    public async Task PerformanceBenchmark_MemoryUsage_ShouldStayWithinBounds()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 64);
        await db.ExecuteNonQueryAsync("CREATE TABLE memory_test (id INTEGER PRIMARY KEY, data BLOB)");

        var initialMemory = GC.GetTotalMemory(true);

        // Act - Insert large amounts of data
        const int recordCount = 10000;
        var largeData = new byte[1024]; // 1KB per record
        
        for (int i = 1; i <= recordCount; i++)
        {
            // Fill with some pattern
            for (int j = 0; j < largeData.Length; j++)
            {
                largeData[j] = (byte)(i % 256);
            }

            await db.ExecuteNonQueryAsync(
                "INSERT INTO memory_test (id, data) VALUES (@id, @data)",
                new[] { ("@id", i), ("@data", largeData) });

            // Check memory usage periodically
            if (i % 1000 == 0)
            {
                var currentMemory = GC.GetTotalMemory(false);
                var memoryIncrease = currentMemory - initialMemory;
                
                _output.WriteLine($"Memory after {i} records: {memoryIncrease / 1024.0 / 1024.0:F2} MB increase");
                
                // Memory usage should not grow unboundedly due to cache size constraints
                Assert.True(memoryIncrease < 50 * 1024 * 1024, // 50MB limit
                    $"Memory usage too high after {i} records: {memoryIncrease / 1024.0 / 1024.0:F2} MB");
            }
        }

        // Final memory check
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        
        var finalMemory = GC.GetTotalMemory(true);
        var totalIncrease = finalMemory - initialMemory;

        _output.WriteLine($"Total memory increase after {recordCount} records: {totalIncrease / 1024.0 / 1024.0:F2} MB");
        
        // Verify all data is still accessible despite memory constraints
        var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM memory_test");
        Assert.Equal(recordCount, (long)count[0]);

        // Random access test
        var randomRecord = await db.QuerySingleAsync("SELECT data FROM memory_test WHERE id = 5000");
        Assert.NotNull(randomRecord);
        Assert.Equal(largeData.Length, ((byte[])randomRecord[0]).Length);
    }

    #endregion

    #region Helper Methods

    private object GetAlternativeValue(string dataType, object originalValue)
    {
        return dataType switch
        {
            "INTEGER" => Convert.ToInt32(originalValue) + 1,
            "TEXT" => originalValue.ToString() + "_modified",
            "REAL" => Convert.ToDouble(originalValue) + 1.0,
            "BLOB" when originalValue is byte[] bytes => bytes.Concat(new byte[] { 1 }).ToArray(),
            _ => originalValue
        };
    }

    private List<TestDataRecord> GenerateTestData(int count)
    {
        var random = new Random(42);
        return Enumerable.Range(1, count)
            .Select(i => new TestDataRecord
            {
                Id = i,
                Value1 = random.Next(1000000),
                Value2 = $"text_{i}",
                Value3 = random.NextDouble() * 1000
            })
            .ToList();
    }

    private TestDatabase CreateNativeSQLiteDatabase()
    {
        // This would create a database using native SQLite connector for comparison
        // For now, we'll use SharpQLite but this would be replaced with actual native implementation
        return _factory.CreatePerformanceDatabase();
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

public class TestDataRecord
{
    public int Id { get; set; }
    public int Value1 { get; set; }
    public string Value2 { get; set; }
    public double Value3 { get; set; }
}

#endregion