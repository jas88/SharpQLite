using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using SharpQLite.Vdbe;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Vdbe.Tests;

/// <summary>
/// Comprehensive VDBE (Virtual Database Engine) test suite for SharpQLite Phase 2
/// Tests instruction correctness, program execution, memory management, and performance
/// </summary>
public class VdbeVirtualMachineTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<VdbeVirtualMachineTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public VdbeVirtualMachineTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<VdbeVirtualMachineTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region Instruction Set Correctness Tests

    [Theory]
    [InlineData("Integer", "123", 123)]
    [InlineData("Integer", "-456", -456)]
    [InlineData("Integer", "0", 0)]
    [InlineData("Integer", "2147483647", 2147483647)]
    [InlineData("Float", "3.14159", 3.14159)]
    [InlineData("Float", "-2.71828", -2.71828)]
    [InlineData("Float", "0.0", 0.0)]
    [InlineData("String", "'hello world'", "hello world")]
    [InlineData("String", "''", "")]
    [InlineData("String", "'test with spaces'", "test with spaces")]
    [InlineData("Null", "NULL", null)]
    public async Task InstructionSet_LiteralConstants_ShouldBeHandledCorrectly(string valueType, string sqlLiteral, object expectedValue)
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE literal_test (id INTEGER PRIMARY KEY, value_data)");

        // Act
        var result = await db.QuerySingleAsync($"SELECT {sqlLiteral} as value");
        
        // Assert
        Assert.NotNull(result);
        var actualValue = result[0];
        
        if (expectedValue == null)
        {
            Assert.True(actualValue == null || actualValue == DBNull.Value, 
                $"Expected NULL but got {actualValue}");
        }
        else if (expectedValue is int expectedInt)
        {
            Assert.Equal(expectedInt, Convert.ToInt64(actualValue));
        }
        else if (expectedValue is double expectedDouble)
        {
            Assert.Equal(expectedDouble, Convert.ToDouble(actualValue), 6);
        }
        else if (expectedValue is string expectedString)
        {
            Assert.Equal(expectedString, actualValue.ToString());
        }

        _output.WriteLine($"Literal test passed: {valueType} '{sqlLiteral}' -> {actualValue}");
    }

    [Fact]
    public async Task InstructionSet_ArithmeticOperations_ShouldProduceCorrectResults()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE arithmetic_test (a INTEGER, b INTEGER, c REAL)");

        // Insert test data
        await db.ExecuteNonQueryAsync("INSERT INTO arithmetic_test VALUES (10, 5, 2.5)");
        await db.ExecuteNonQueryAsync("INSERT INTO arithmetic_test VALUES (-3, 8, -1.5)");
        await db.ExecuteNonQueryAsync("INSERT INTO arithmetic_test VALUES (0, 0, 0.0)");

        // Act & Assert - Test arithmetic operations
        var arithmeticTests = new[]
        {
            (Sql: "SELECT a + b as result FROM arithmetic_test WHERE a = 10", Expected: 15L),
            (Sql: "SELECT a - b as result FROM arithmetic_test WHERE a = 10", Expected: 5L),
            (Sql: "SELECT a * b as result FROM arithmetic_test WHERE a = 10", Expected: 50L),
            (Sql: "SELECT a / b as result FROM arithmetic_test WHERE a = 10", Expected: 2L),
            (Sql: "SELECT a % b as result FROM arithmetic_test WHERE a = 10", Expected: 0L),
            (Sql: "SELECT a + b + c FROM arithmetic_test WHERE a = 10", Expected: 17.5),
            (Sql: "SELECT a * b + c FROM arithmetic_test WHERE a = 10", Expected: 52.5),
            (Sql: "SELECT (a + b) * c FROM arithmetic_test WHERE a = 10", Expected: 37.5),
            (Sql: "SELECT -a FROM arithmetic_test WHERE a = 10", Expected: -10L),
            (Sql: "SELECT ABS(a) FROM arithmetic_test WHERE a = -3", Expected: 3L),
            (Sql: "SELECT ROUND(c) FROM arithmetic_test WHERE a = 10", Expected: 2.0),
            (Sql: "SELECT CEIL(c) FROM arithmetic_test WHERE a = 10", Expected: 3.0),
            (Sql: "SELECT FLOOR(c) FROM arithmetic_test WHERE a = 10", Expected: 2.0)
        };

        foreach (var (sql, expected) in arithmeticTests)
        {
            var result = await db.QuerySingleAsync(sql);
            Assert.NotNull(result);
            
            var actualValue = Convert.ToDouble(result[0]);
            var expectedValue = Convert.ToDouble(expected);
            
            Assert.Equal(expectedValue, actualValue, 6, 
                $"Arithmetic operation failed: {sql} -> Expected {expectedValue}, got {actualValue}");
            
            _output.WriteLine($"Arithmetic test passed: {sql} = {actualValue}");
        }
    }

    [Fact]
    public async Task InstructionSet_StringOperations_ShouldWorkCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE string_test (id INTEGER, text_value TEXT)");
        
        await db.ExecuteNonQueryAsync("INSERT INTO string_test VALUES (1, 'Hello')");
        await db.ExecuteNonQueryAsync("INSERT INTO string_test VALUES (2, 'World')");
        await db.ExecuteNonQueryAsync("INSERT INTO string_test VALUES (3, '')");
        await db.ExecuteNonQueryAsync("INSERT INTO string_test VALUES (4, 'SQLite')");

        // Act & Assert - Test string operations
        var stringTests = new[]
        {
            (Sql: "SELECT text_value || ' ' || text_value FROM string_test WHERE id = 1", Expected: "Hello Hello"),
            (Sql: "SELECT LENGTH(text_value) FROM string_test WHERE id = 1", Expected: 5L),
            (Sql: "SELECT UPPER(text_value) FROM string_test WHERE id = 2", Expected: "WORLD"),
            (Sql: "SELECT LOWER(text_value) FROM string_test WHERE id = 4", Expected: "sqlite"),
            (Sql: "SELECT SUBSTR(text_value, 1, 3) FROM string_test WHERE id = 4", Expected: "SQL"),
            (Sql: "SELECT REPLACE(text_value, 'l', 'x') FROM string_test WHERE id = 1", Expected: "Hexxo"),
            (Sql: "SELECT TRIM('  test  ')", Expected: "test"),
            (Sql: "SELECT LTRIM('  test')", Expected: "test"),
            (Sql: "SELECT RTRIM('test  ')", Expected: "test"),
            (Sql: "SELECT QUOTE(text_value) FROM string_test WHERE id = 1", Expected: "'Hello'"),
            (Sql: "SELECT UNICODE(text_value) FROM string_test WHERE id = 1", Expected: 72L), // 'H'
            (Sql: "SELECT CHAR(72, 101, 108, 108, 111)", Expected: "Hello")
        };

        foreach (var (sql, expected) in stringTests)
        {
            var result = await db.QuerySingleAsync(sql);
            Assert.NotNull(result);
            
            var actualValue = result[0].ToString();
            Assert.Equal(expected.ToString(), actualValue, 
                $"String operation failed: {sql} -> Expected '{expected}', got '{actualValue}'");
            
            _output.WriteLine($"String test passed: {sql} = '{actualValue}'");
        }
    }

    [Fact]
    public async Task InstructionSet_LogicalOperations_ShouldEvaluateCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE logical_test (id INTEGER, bool_val INTEGER, text_val TEXT)");
        
        await db.ExecuteNonQueryAsync("INSERT INTO logical_test VALUES (1, 1, 'true')");
        await db.ExecuteNonQueryAsync("INSERT INTO logical_test VALUES (2, 0, 'false')");
        await db.ExecuteNonQueryAsync("INSERT INTO logical_test VALUES (3, 1, 'true')");
        await db.ExecuteNonQueryAsync("INSERT INTO logical_test VALUES (4, 0, 'false')");

        // Act & Assert - Test logical operations
        var logicalTests = new[]
        {
            (Sql: "SELECT bool_val AND 1 FROM logical_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT bool_val AND 0 FROM logical_test WHERE id = 1", Expected: 0L),
            (Sql: "SELECT bool_val OR 1 FROM logical_test WHERE id = 2", Expected: 1L),
            (Sql: "SELECT bool_val OR 0 FROM logical_test WHERE id = 2", Expected: 0L),
            (Sql: "SELECT NOT bool_val FROM logical_test WHERE id = 1", Expected: 0L),
            (Sql: "SELECT NOT bool_val FROM logical_test WHERE id = 2", Expected: 1L),
            (Sql: "SELECT CASE WHEN bool_val = 1 THEN 'yes' ELSE 'no' END FROM logical_test WHERE id = 1", Expected: "yes"),
            (Sql: "SELECT CASE WHEN bool_val = 1 THEN 'yes' ELSE 'no' END FROM logical_test WHERE id = 2", Expected: "no"),
            (Sql: "SELECT IIF(bool_val = 1, 'true', 'false') FROM logical_test WHERE id = 1", Expected: "true"),
            (Sql: "SELECT NULLIF(text_val, 'true') FROM logical_test WHERE id = 1", Expected: null),
            (Sql: "SELECT COALESCE(NULL, text_val) FROM logical_test WHERE id = 1", Expected: "true"),
            (Sql: "SELECT IFNULL(NULL, 'default')", Expected: "default")
        };

        foreach (var (sql, expected) in logicalTests)
        {
            var result = await db.QuerySingleAsync(sql);
            Assert.NotNull(result);
            
            if (expected == null)
            {
                Assert.True(result[0] == null || result[0] == DBNull.Value, 
                    $"Expected NULL but got {result[0]} for: {sql}");
            }
            else
            {
                var actualValue = result[0].ToString();
                Assert.Equal(expected.ToString(), actualValue, 
                    $"Logical operation failed: {sql} -> Expected '{expected}', got '{actualValue}'");
            }
            
            _output.WriteLine($"Logical test passed: {sql} = {result[0]}");
        }
    }

    [Fact]
    public async Task InstructionSet_ComparisonOperations_ShouldWorkCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE comparison_test (id INTEGER, val1 INTEGER, val2 INTEGER, text1 TEXT, text2 TEXT)");
        
        await db.ExecuteNonQueryAsync("INSERT INTO comparison_test VALUES (1, 10, 5, 'apple', 'banana')");
        await db.ExecuteNonQueryAsync("INSERT INTO comparison_test VALUES (2, 5, 10, 'zebra', 'apple')");
        await db.ExecuteNonQueryAsync("INSERT INTO comparison_test VALUES (3, 5, 5, 'test', 'test')");

        // Act & Assert - Test comparison operations
        var comparisonTests = new[]
        {
            (Sql: "SELECT val1 > val2 FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT val1 < val2 FROM comparison_test WHERE id = 1", Expected: 0L),
            (Sql: "SELECT val1 >= val2 FROM comparison_test WHERE id = 3", Expected: 1L),
            (Sql: "SELECT val1 <= val2 FROM comparison_test WHERE id = 3", Expected: 1L),
            (Sql: "SELECT val1 = val2 FROM comparison_test WHERE id = 3", Expected: 1L),
            (Sql: "SELECT val1 != val2 FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT text1 > text2 FROM comparison_test WHERE id = 2", Expected: 1L),
            (Sql: "SELECT text1 < text2 FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT text1 = text2 FROM comparison_test WHERE id = 3", Expected: 1L),
            (Sql: "SELECT text1 != text2 FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT val1 BETWEEN 5 AND 15 FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT val1 NOT BETWEEN 6 AND 15 FROM comparison_test WHERE id = 1", Expected: 0L),
            (Sql: "SELECT text1 LIKE 'a%' FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT text1 LIKE '%e' FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT text1 LIKE '_pp_' FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT text1 IN ('apple', 'orange') FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT val1 IN (10, 20, 30) FROM comparison_test WHERE id = 1", Expected: 1L),
            (Sql: "SELECT val1 IS NULL FROM comparison_test WHERE id = 1", Expected: 0L),
            (Sql: "SELECT val1 IS NOT NULL FROM comparison_test WHERE id = 1", Expected: 1L)
        };

        foreach (var (sql, expected) in comparisonTests)
        {
            var result = await db.QuerySingleAsync(sql);
            Assert.NotNull(result);
            
            var actualValue = Convert.ToInt64(result[0]);
            Assert.Equal((long)expected, actualValue, 
                $"Comparison operation failed: {sql} -> Expected {expected}, got {actualValue}");
            
            _output.WriteLine($"Comparison test passed: {sql} = {actualValue}");
        }
    }

    #endregion

    #region Program Execution Tests

    [Fact]
    public async Task ProgramExecution_ComplexQueries_ShouldExecuteCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE employees (
                id INTEGER PRIMARY KEY,
                name TEXT,
                department TEXT,
                salary INTEGER,
                hire_date TEXT,
                manager_id INTEGER
            )");

        // Insert test data
        var employees = new[]
        {
            (1, "John Doe", "Engineering", 80000, "2020-01-15", null),
            (2, "Jane Smith", "Engineering", 90000, "2019-03-20", 1),
            (3, "Bob Johnson", "Sales", 70000, "2021-06-10", null),
            (4, "Alice Brown", "Sales", 75000, "2020-11-05", 3),
            (5, "Charlie Wilson", "Engineering", 85000, "2022-02-28", 1),
            (6, "Diana Prince", "HR", 65000, "2018-09-12", null)
        };

        foreach (var emp in employees)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO employees VALUES (@id, @name, @dept, @salary, @hire_date, @manager_id)",
                new[]
                {
                    ("@id", emp.Item1),
                    ("@name", emp.Item2),
                    ("@dept", emp.Item3),
                    ("@salary", emp.Item4),
                    ("@hire_date", emp.Item5),
                    ("@manager_id", emp.Item6)
                });
        }

        // Act & Assert - Test complex query execution
        var complexQueries = new[]
        {
            // Aggregate query with GROUP BY and HAVING
            new
            {
                Sql = @"
                    SELECT department, 
                           COUNT(*) as emp_count,
                           AVG(salary) as avg_salary,
                           MAX(salary) as max_salary
                    FROM employees 
                    GROUP BY department 
                    HAVING COUNT(*) > 1",
                ExpectedRowCount = 2,
                Description = "Aggregate with GROUP BY and HAVING"
            },

            // Subquery in WHERE clause
            new
            {
                Sql = @"
                    SELECT name, salary 
                    FROM employees 
                    WHERE salary > (SELECT AVG(salary) FROM employees)",
                ExpectedRowCount = 3,
                Description = "Subquery in WHERE clause"
            },

            // JOIN with self-reference
            new
            {
                Sql = @"
                    SELECT e1.name as employee_name, e2.name as manager_name
                    FROM employees e1
                    LEFT JOIN employees e2 ON e1.manager_id = e2.id
                    ORDER BY e1.name",
                ExpectedRowCount = 6,
                Description = "Self-referencing JOIN"
            },

            // Window function
            new
            {
                Sql = @"
                    SELECT name, salary,
                           ROW_NUMBER() OVER (ORDER BY salary DESC) as rank_by_salary,
                           AVG(salary) OVER (PARTITION BY department) as dept_avg_salary
                    FROM employees",
                ExpectedRowCount = 6,
                Description = "Window functions"
            },

            // CTE (Common Table Expression)
            new
            {
                Sql = @"
                    WITH dept_totals AS (
                        SELECT department, SUM(salary) as total_salary
                        FROM employees
                        GROUP BY department
                    )
                    SELECT e.name, e.department, e.salary, dt.total_salary
                    FROM employees e
                    JOIN dept_totals dt ON e.department = dt.department
                    WHERE e.salary > dt.total_salary * 0.5",
                ExpectedRowCount = 3,
                Description = "CTE with JOIN"
            },

            // Complex CASE expression
            new
            {
                Sql = @"
                    SELECT name, salary,
                           CASE 
                               WHEN salary < 70000 THEN 'Entry Level'
                               WHEN salary < 85000 THEN 'Mid Level'
                               ELSE 'Senior Level'
                           END as level
                    FROM employees
                    ORDER BY salary DESC",
                ExpectedRowCount = 6,
                Description = "Complex CASE expression"
            }
        };

        foreach (var query in complexQueries)
        {
            var measurement = PerformanceMeasurement.Start();
            var results = await db.QueryAsync(query.Sql);
            measurement.Stop();

            Assert.Equal(query.ExpectedRowCount, results.Count, 
                $"Query '{query.Description}' returned {results.Count} rows, expected {query.ExpectedRowCount}");

            _output.WriteLine($"Complex query executed successfully: {query.Description}");
            _output.WriteLine($"  Rows returned: {results.Count}");
            _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");

            // Validate some results
            if (query.Description.Contains("Aggregate"))
            {
                var engineeringDept = results.FirstOrDefault(r => r[0].ToString() == "Engineering");
                Assert.NotNull(engineeringDept);
                Assert.Equal(3L, engineeringDept[1]); // 3 employees in Engineering
            }

            if (query.Description.Contains("Subquery"))
            {
                foreach (var result in results)
                {
                    var salary = Convert.ToInt32(result[1]);
                    Assert.True(salary > 75000, $"Salary {salary} should be above average");
                }
            }
        }
    }

    [Fact]
    public async Task ProgramExecution_ParameterizedQueries_ShouldHandleParametersCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE param_test (
                id INTEGER PRIMARY KEY,
                name TEXT,
                value INTEGER,
                created_at TIMESTAMP
            )");

        // Act & Assert - Test various parameter types
        var parameterTests = new[]
        {
            // Integer parameter
            new
            {
                Sql = "INSERT INTO param_test (id, name, value) VALUES (@id, @name, @value)",
                Parameters: new[] { ("@id", 1), ("@name", "test1"), ("@value", 100) },
                Description = "Integer parameters"
            },

            // String parameter with special characters
            new
            {
                Sql = "INSERT INTO param_test (id, name, value) VALUES (@id, @name, @value)",
                Parameters = new[] { ("@id", 2), ("@name", "test with 'quotes' and \"double quotes\""), ("@value", 200) },
                Description = "String with special characters"
            },

            // NULL parameter
            new
            {
                Sql = "INSERT INTO param_test (id, name, value, created_at) VALUES (@id, @name, @value, @created_at)",
                Parameters = new[] { ("@id", 3), ("@name", "test3"), ("@value", 300), ("@created_at", null) },
                Description = "NULL parameter"
            },

            // DateTime parameter
            new
            {
                Sql = "INSERT INTO param_test (id, name, value, created_at) VALUES (@id, @name, @value, @created_at)",
                Parameters = new[] { ("@id", 4), ("@name", "test4"), ("@value", 400), ("@created_at", DateTime.Now) },
                Description = "DateTime parameter"
            }
        };

        foreach (var test in parameterTests)
        {
            try
            {
                await db.ExecuteNonQueryAsync(test.Sql, test.Parameters);
                _output.WriteLine($"Parameter test passed: {test.Description}");
            }
            catch (Exception ex)
            {
                Assert.True(false, $"Parameter test failed: {test.Description} - {ex.Message}");
            }
        }

        // Verify parameterized SELECT queries
        var selectResults = await db.QueryAsync(
            "SELECT * FROM param_test WHERE value BETWEEN @min AND @max ORDER BY id",
            new[] { ("@min", 150), ("@max", 350) });

        Assert.Equal(2, selectResults.Count); // Should find records with values 200 and 300
        _output.WriteLine($"Parameterized SELECT returned {selectResults.Count} records as expected");

        // Test parameterized UPDATE
        var updateResult = await db.ExecuteNonQueryAsync(
            "UPDATE param_test SET value = value * 2 WHERE name LIKE @pattern",
            new[] { ("@pattern", "test%"") });

        Assert.Equal(4, updateResult); // Should update all 4 records
        _output.WriteLine($"Parameterized UPDATE affected {updateResult} records");

        // Verify update results
        var updatedRecords = await db.QueryAsync("SELECT value FROM param_test ORDER BY id");
        var expectedValues = new[] { 200L, 400L, 600L, 800L };
        var actualValues = updatedRecords.Select(r => Convert.ToInt64(r[0])).ToArray();
        Assert.Equal(expectedValues, actualValues);
    }

    #endregion

    #region Memory Management Tests

    [Fact]
    public async Task MemoryManagement_LargeResultSet_ShouldNotLeakMemory()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 128);
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE memory_test (
                id INTEGER PRIMARY KEY,
                data_chunk TEXT,
                blob_data BLOB,
                numeric_values TEXT
            )");

        var initialMemory = GC.GetTotalMemory(true);
        var memorySnapshots = new List<(int RecordCount, long MemoryUsage)>();

        // Act - Insert large amounts of data and monitor memory
        const int batchSize = 1000;
        const int totalBatches = 50; // 50,000 records total

        for (int batch = 0; batch < totalBatches; batch++)
        {
            using (var transaction = await db.BeginTransactionAsync())
            {
                for (int i = 0; i < batchSize; i++)
                {
                    var recordId = batch * batchSize + i + 1;
                    var dataChunk = new string('x', 500); // 500 characters per record
                    var blobData = new byte[1000]; // 1KB blob per record
                    Random.Shared.NextBytes(blobData);
                    var numericValues = string.Join(",", Enumerable.Range(1, 100).Select(x => x * recordId));

                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO memory_test (id, data_chunk, blob_data, numeric_values) VALUES (@id, @data, @blob, @numeric)",
                        new[]
                        {
                            ("@id", recordId),
                            ("@data", dataChunk),
                            ("@blob", blobData),
                            ("@numeric", numericValues)
                        },
                        transaction);
                }

                await transaction.CommitAsync();
            }

            // Monitor memory usage
            if (batch % 5 == 0)
            {
                var currentMemory = GC.GetTotalMemory(false);
                memorySnapshots.Add(((batch + 1) * batchSize, currentMemory));

                _output.WriteLine($"Memory after {(batch + 1) * batches:N0} records: {currentMemory / 1024.0 / 1024.0:F2} MB");

                // Force garbage collection periodically
                if (batch % 10 == 0 && batch > 0)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }
            }
        }

        // Perform large SELECT operations to test memory management during queries
        var selectMeasurement = PerformanceMeasurement.Start();
        
        var largeResultSet = await db.QueryAsync("SELECT * FROM memory_test ORDER BY id");
        
        selectMeasurement.Stop();

        var finalMemory = GC.GetTotalMemory(true);
        var memoryIncrease = finalMemory - initialMemory;

        // Assert
        Assert.Equal(totalBatches * batchSize, largeResultSet.Count);
        
        _output.WriteLine($"Memory management test completed:");
        _output.WriteLine($"  Total records: {largeResultSet.Count:N0}");
        _output.WriteLine($"  Initial memory: {initialMemory / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Final memory: {finalMemory / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Memory increase: {memoryIncrease / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Large SELECT time: {selectMeasurement.ElapsedMilliseconds}ms");

        // Memory usage should be reasonable
        Assert.True(memoryIncrease < 100 * 1024 * 1024, // 100MB limit
            $"Memory increase too high: {memoryIncrease / 1024.0 / 1024.0:F2} MB");

        // Large SELECT should complete in reasonable time
        Assert.True(selectMeasurement.ElapsedMilliseconds < 30000, 
            $"Large SELECT took too long: {selectMeasurement.ElapsedMilliseconds}ms");

        // Verify data integrity
        var firstRecord = largeResultSet.First();
        var lastRecord = largeResultSet.Last();
        
        Assert.Equal(1L, firstRecord[0]);
        Assert.Equal(totalBatches * batchSize, Convert.ToInt64(lastRecord[0]));
    }

    [Fact]
    public async Task MemoryManagement_CursorLifecycle_ShouldManageResourcesCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE cursor_test (
                id INTEGER PRIMARY KEY,
                category INTEGER,
                data TEXT,
                timestamp INTEGER
            )");

        // Insert test data with multiple categories
        const int recordCount = 10000;
        const int categoryCount = 100;

        for (int i = 1; i <= recordCount; i++)
        {
            var category = (i - 1) % categoryCount + 1;
            var timestamp = DateTimeOffset.Now.AddDays(-Random.Shared.Next(365)).ToUnixTimeSeconds();
            
            await db.ExecuteNonQueryAsync(
                "INSERT INTO cursor_test (id, category, data, timestamp) VALUES (@id, @category, @data, @timestamp)",
                new[]
                {
                    ("@id", i),
                    ("@category", category),
                    ("@data", $"data_for_category_{category}_record_{i}"),
                    ("@timestamp", timestamp)
                });
        }

        var initialMemory = GC.GetTotalMemory(true);

        // Act - Test various cursor operations
        var cursorTests = new[]
        {
            // Sequential scan with explicit cursor operations
            new
            {
                Name = "Sequential Scan",
                TestFunc = new Func<Task>(async () =>
                {
                    var processed = 0;
                    await foreach (var record in db.QueryStreamAsync("SELECT * FROM cursor_test ORDER BY id"))
                    {
                        processed++;
                        if (processed % 1000 == 0)
                        {
                            _output.WriteLine($"Processed {processed} records in sequential scan");
                        }
                    }
                    Assert.Equal(recordCount, processed);
                })
            },

            // Multiple concurrent cursors
            new
            {
                Name = "Concurrent Cursors",
                TestFunc = new Func<Task>(async () =>
                {
                    var tasks = new[]
                    {
                        // Cursor 1: Filter by category range
                        Task.Run(async () =>
                        {
                            var count = 0;
                            await foreach (var record in db.QueryStreamAsync(
                                "SELECT * FROM cursor_test WHERE category BETWEEN 1 AND 25 ORDER BY id"))
                            {
                                count++;
                            }
                            return count;
                        }),

                        // Cursor 2: Filter by different category range
                        Task.Run(async () =>
                        {
                            var count = 0;
                            await foreach (var record in db.QueryStreamAsync(
                                "SELECT * FROM cursor_test WHERE category BETWEEN 26 AND 50 ORDER BY id"))
                            {
                                count++;
                            }
                            return count;
                        }),

                        // Cursor 3: Filter by timestamp
                        Task.Run(async () =>
                        {
                            var count = 0;
                            await foreach (var record in db.QueryStreamAsync(
                                "SELECT * FROM cursor_test WHERE timestamp > @cutoff ORDER BY id",
                                new[] { ("@cutoff", DateTimeOffset.Now.AddDays(-180).ToUnixTimeSeconds()) }))
                            {
                                count++;
                            }
                            return count;
                        })
                    };

                    var results = await Task.WhenAll(tasks);
                    var totalProcessed = results.Sum();
                    
                    _output.WriteLine($"Concurrent cursors processed {totalProcessed:N0} records");
                    Assert.True(totalProcessed > 0, "Concurrent cursors should process some records");
                })
            },

            // Cursor with frequent opening/closing
            new
            {
                Name = "Cursor Lifecycle",
                TestFunc = new Func<Task>(async () =>
                {
                    for (int i = 0; i < 100; i++)
                    {
                        var category = (i % categoryCount) + 1;
                        var records = await db.QueryAsync(
                            "SELECT COUNT(*) as count FROM cursor_test WHERE category = @category",
                            new[] { ("@category", category) });
                        
                        Assert.Equal(100L, records[0][0]); // Each category should have 100 records
                    }
                })
            }
        };

        foreach (var test in cursorTests)
        {
            var testMemory = GC.GetTotalMemory(false);
            var measurement = PerformanceMeasurement.Start();
            
            await test.TestFunc();
            
            measurement.Stop();
            var postTestMemory = GC.GetTotalMemory(false);
            var memoryDelta = postTestMemory - testMemory;

            _output.WriteLine($"Cursor test '{test.Name}':");
            _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");
            _output.WriteLine($"  Memory delta: {memoryDelta / 1024.0:F2} KB");

            // Memory usage should not grow significantly during cursor operations
            Assert.True(memoryDelta < 10 * 1024 * 1024, // 10MB limit per test
                $"Memory growth too high in cursor test '{test.Name}': {memoryDelta / 1024.0 / 1024.0:F2} MB");
        }

        var finalMemory = GC.GetTotalMemory(true);
        var totalMemoryIncrease = finalMemory - initialMemory;

        _output.WriteLine($"Cursor lifecycle test completed:");
        _output.WriteLine($"  Total memory increase: {totalMemoryIncrease / 1024.0 / 1024.0:F2} MB");

        // Overall memory increase should be minimal after cursor operations
        Assert.True(totalMemoryIncrease < 20 * 1024 * 1024, // 20MB total limit
            $"Total memory increase too high: {totalMemoryIncrease / 1024.0 / 1024.0:F2} MB");
    }

    #endregion

    #region Performance Tests

    [Fact]
    public async Task Performance_InstructionExecution_ShouldBeEfficient()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE perf_test (
                id INTEGER PRIMARY KEY,
                value1 INTEGER,
                value2 INTEGER,
                text_value TEXT,
                numeric_value REAL
            )");

        const int recordCount = 50000;
        
        // Insert test data
        var insertMeasurement = PerformanceMeasurement.Start();
        
        using (var transaction = await db.BeginTransactionAsync())
        {
            for (int i = 1; i <= recordCount; i++)
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO perf_test (id, value1, value2, text_value, numeric_value) VALUES (@id, @v1, @v2, @text, @num)",
                    new[]
                    {
                        ("@id", i),
                        ("@v1", i * 2),
                        ("@v2", i * 3),
                        ("@text", $"text_{i}"),
                        ("@num", i * 3.14159)
                    },
                    transaction);

                if (i % 10000 == 0)
                {
                    _output.WriteLine($"Inserted {i:N0} records...");
                }
            }

            await transaction.CommitAsync();
        }

        insertMeasurement.Stop();
        _output.WriteLine($"Data insertion: {insertMeasurement.ElapsedMilliseconds}ms for {recordCount:N0} records");

        // Act - Test instruction execution performance
        var performanceTests = new[]
        {
            // Simple arithmetic operations
            new
            {
                Name = "Arithmetic Operations",
                Sql = "SELECT COUNT(*) FROM perf_test WHERE value1 + value2 > 1000",
                Description = "COUNT with arithmetic expression"
            },

            // String operations
            new
            {
                Name = "String Operations",
                Sql = "SELECT COUNT(*) FROM perf_test WHERE LENGTH(text_value) > 5",
                Description = "COUNT with string function"
            },

            // Comparison operations
            new
            {
                Name = "Comparison Operations",
                Sql = "SELECT COUNT(*) FROM perf_test WHERE numeric_value BETWEEN 100.0 AND 200.0",
                Description = "COUNT with range comparison"
            },

            // Aggregate operations
            new
            {
                Name = "Aggregate Operations",
                Sql = @"
                    SELECT 
                        AVG(value1) as avg_v1,
                        MAX(value2) as max_v2,
                        MIN(numeric_value) as min_num,
                        COUNT(*) as total_count
                    FROM perf_test",
                Description = "Multiple aggregate functions"
            },

            // ORDER BY operations
            new
            {
                Name = "Sorting Operations",
                Sql = "SELECT * FROM perf_test ORDER BY numeric_value DESC LIMIT 1000",
                Description = "ORDER BY with LIMIT"
            },

            // Complex expressions
            new
            {
                Name = "Complex Expressions",
                Sql = @"
                    SELECT COUNT(*) 
                    FROM perf_test 
                    WHERE (value1 * value2) / numeric_value > 10 
                      AND LENGTH(text_value) + value1 < 1000",
                Description = "Complex WHERE clause"
            }
        };

        var performanceResults = new List<PerformanceResult>();

        foreach (var test in performanceTests)
        {
            var measurement = PerformanceMeasurement.Start();
            var results = await db.QueryAsync(test.Sql);
            measurement.Stop();

            var result = new PerformanceResult
            {
                TestName = test.Name,
                Description = test.Description,
                ExecutionTimeMs = measurement.ElapsedMilliseconds,
                ResultCount = results.Count,
                OperationsPerSecond = results.Count > 0 ? 1000.0 / measurement.ElapsedMilliseconds * results.Count : 0
            };

            performanceResults.Add(result);

            _output.WriteLine($"Performance test '{test.Name}':");
            _output.WriteLine($"  Description: {test.Description}");
            _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");
            _output.WriteLine($"  Results returned: {results.Count}");
            _output.WriteLine($"  Performance: {result.OperationsPerSecond:F2} ops/sec");

            // Performance should be reasonable
            Assert.True(measurement.ElapsedMilliseconds < 10000, 
                $"Performance test '{test.Name}' took too long: {measurement.ElapsedMilliseconds}ms");
        }

        // Generate performance report
        _output.WriteLine("\n=== Performance Report ===");
        foreach (var result in performanceResults.OrderByDescending(r => r.ExecutionTimeMs))
        {
            _output.WriteLine($"{result.TestName}: {result.ExecutionTimeMs}ms ({result.Description})");
        }
    }

    [Fact]
    public async Task Performance_MemoryEfficiency_ShouldMaintainGoodMemoryUsage()
    {
        // Arrange
        using var db = _factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 256);
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE memory_efficiency_test (
                id INTEGER PRIMARY KEY,
                large_text TEXT,
                binary_data BLOB,
                json_data TEXT
            )");

        var memoryBaseline = GC.GetTotalMemory(true);
        var memoryMeasurements = new List<(string Phase, long MemoryUsage, TimeSpan Elapsed)>();

        // Act - Test memory efficiency during various operations
        var phases = new[]
        {
            ("Initial", new Func<Task>(async () =>
            {
                // Initial baseline - no operations
                await Task.Delay(100);
            })),

            ("Insert Phase", new Func<Task>(async () =>
            {
                const int batchSize = 1000;
                for (int batch = 0; batch < 10; batch++)
                {
                    using (var transaction = await db.BeginTransactionAsync())
                    {
                        for (int i = 0; i < batchSize; i++)
                        {
                            var recordId = batch * batchSize + i + 1;
                            var largeText = new string('x', 2000) + $"_record_{recordId}";
                            var binaryData = new byte[5000];
                            Random.Shared.NextBytes(binaryData);
                            var jsonData = System.Text.Json.JsonSerializer.Serialize(new
                            {
                                id = recordId,
                                name = $"item_{recordId}",
                                values = Enumerable.Range(1, 100).ToList(),
                                metadata = new
                                {
                                    created = DateTime.Now,
                                    category = $"category_{recordId % 10}",
                                    tags = Enumerable.Range(1, 20).Select(x => $"tag_{x}").ToArray()
                                }
                            });

                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO memory_efficiency_test (id, large_text, binary_data, json_data) VALUES (@id, @text, @binary, @json)",
                                new[]
                                {
                                    ("@id", recordId),
                                    ("@text", largeText),
                                    ("@binary", binaryData),
                                    ("@json", jsonData)
                                },
                                transaction);
                        }
                        await transaction.CommitAsync();
                    }
                }
            })),

            ("Query Phase", new Func<Task>(async () =>
            {
                // Perform various query operations
                for (int i = 0; i < 100; i++)
                {
                    _ = await db.QueryAsync("SELECT COUNT(*) FROM memory_efficiency_test");
                    _ = await db.QueryAsync("SELECT * FROM memory_efficiency_test ORDER BY id LIMIT 100");
                    _ = await db.QueryAsync("SELECT json_data FROM memory_efficiency_test WHERE id = @id", 
                        new[] { ("@id", i + 1) });
                }
            })),

            ("Update Phase", new Func<Task>(async () =>
            {
                using (var transaction = await db.BeginTransactionAsync())
                {
                    await db.ExecuteNonQueryAsync(
                        "UPDATE memory_efficiency_test SET large_text = large_text || '_updated' WHERE id % 100 = 0",
                        transaction);
                    await transaction.CommitAsync();
                }
            })),

            ("Cleanup Phase", new Func<Task>(async () =>
            {
                // Delete some records to test memory cleanup
                using (var transaction = await db.BeginTransactionAsync())
                {
                    await db.ExecuteNonQueryAsync(
                        "DELETE FROM memory_efficiency_test WHERE id > 5000",
                        transaction);
                    await transaction.CommitAsync();
                }

                // Force garbage collection
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }))
        };

        foreach (var (phaseName, phaseFunc) in phases)
        {
            var phaseMemory = GC.GetTotalMemory(false);
            var measurement = PerformanceMeasurement.Start();

            await phaseFunc();

            measurement.Stop();
            var postPhaseMemory = GC.GetTotalMemory(false);

            memoryMeasurements.Add((phaseName, postPhaseMemory - phaseMemory, measurement.Elapsed));

            _output.WriteLine($"Phase '{phaseName}':");
            _output.WriteLine($"  Time: {measurement.ElapsedMilliseconds}ms");
            _output.WriteLine($"  Memory delta: {(postPhaseMemory - phaseMemory) / 1024.0 / 1024.0:F2} MB");
        }

        var finalMemory = GC.GetTotalMemory(true);
        var totalMemoryIncrease = finalMemory - memoryBaseline;

        // Assert
        _output.WriteLine($"\nMemory Efficiency Test Results:");
        _output.WriteLine($"  Baseline memory: {memoryBaseline / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Final memory: {finalMemory / 1024.0 / 1024.0:F2} MB");
        _output.WriteLine($"  Total increase: {totalMemoryIncrease / 1024.0 / 1024.0:F2} MB");

        // Memory usage should be reasonable for the data processed
        Assert.True(totalMemoryIncrease < 200 * 1024 * 1024, // 200MB limit
            $"Total memory increase too high: {totalMemoryIncrease / 1024.0 / 1024.0:F2} MB");

        // Verify data integrity after all operations
        var remainingRecords = await db.QuerySingleAsync("SELECT COUNT(*) FROM memory_efficiency_test");
        Assert.True((long)remainingRecords[0] > 0, "No records remaining after memory efficiency test");

        _output.WriteLine($"Memory efficiency test passed with {remainingRecords[0]} records remaining");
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

public class PerformanceResult
{
    public string TestName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long ExecutionTimeMs { get; set; }
    public int ResultCount { get; set; }
    public double OperationsPerSecond { get; set; }
}

#endregion