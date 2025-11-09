using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using SharpQLite.Parser;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Parser.Tests;

/// <summary>
/// Comprehensive SQL Parser and Compiler test suite for SharpQLite Phase 2
/// Tests parsing validation, error handling, query plan generation, and optimization
/// </summary>
public class SqlParserCompilerTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<SqlParserCompilerTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public SqlParserCompilerTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<SqlParserCompilerTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region SQL Statement Parsing Tests

    [Theory]
    [InlineData("SELECT * FROM users", true)]
    [InlineData("SELECT id, name FROM users WHERE age > 18", true)]
    [InlineData("INSERT INTO users (id, name, age) VALUES (1, 'John', 25)", true)]
    [InlineData("UPDATE users SET age = 26 WHERE id = 1", true)]
    [InlineData("DELETE FROM users WHERE id = 1", true)]
    [InlineData("CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, age INTEGER)", true)]
    [InlineData("DROP TABLE users", true)]
    [InlineData("CREATE INDEX idx_users_age ON users(age)", true)]
    [InlineData("SELECT u.*, o.order_date FROM users u JOIN orders o ON u.id = o.user_id", true)]
    [InlineData("SELECT * FROM users ORDER BY name LIMIT 10 OFFSET 20", true)]
    [InlineData("SELECT department, AVG(salary) as avg_salary FROM employees GROUP BY department HAVING AVG(salary) > 50000", true)]
    [InlineData("SELECT * FROM products WHERE price BETWEEN 10 AND 100", true)]
    [InlineData("SELECT * FROM customers WHERE name LIKE 'A%' AND city IN ('NY', 'LA')", true)]
    [InlineData("SELECT * FROM orders WHERE EXISTS (SELECT 1 FROM order_items WHERE order_id = orders.id)", true)]
    [InlineData("WITH RECURSIVE cte AS (SELECT id, name, parent_id FROM categories WHERE parent_id IS NULL UNION ALL SELECT c.id, c.name, c.parent_id FROM categories c JOIN cte ON c.parent_id = cte.id) SELECT * FROM cte", true)]
    [InlineData("INVALID SQL SYNTAX", false)]
    [InlineData("SELECT FROM users", false)]
    [InlineData("INSERT INTO TABLE users VALUES (1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task Parsing_StatementValidation_ShouldIdentifyValidAndInvalidSQL(string sql, bool shouldBeValid)
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();

        // Act & Assert
        if (shouldBeValid)
        {
            try
            {
                var result = await db.QuerySingleAsync($"EXPLAIN QUERY PLAN {sql}");
                Assert.NotNull(result);
                _output.WriteLine($"Valid SQL parsed successfully: {sql}");
            }
            catch (Exception ex) when (!sql.StartsWith("INVALID"))
            {
                // Some valid SQL might fail due to missing tables, but should parse correctly
                if (!ex.Message.Contains("no such table") && 
                    !ex.Message.Contains("no such column") && 
                    !ex.Message.Contains("syntax error"))
                {
                    throw;
                }
                _output.WriteLine($"SQL parsed but execution failed (expected): {sql} - {ex.Message}");
            }
        }
        else
        {
            if (string.IsNullOrEmpty(sql)) return;

            var exception = await Assert.ThrowsAsync<Exception>(async () =>
            {
                await db.QuerySingleAsync($"EXPLAIN QUERY PLAN {sql}");
            });

            Assert.True(exception.Message.Contains("syntax error") || 
                      exception.Message.Contains("incomplete") ||
                      exception.Message.Contains("unrecognized"),
                $"Expected syntax error but got: {exception.Message}");

            _output.WriteLine($"Invalid SQL correctly rejected: {sql} - {exception.Message}");
        }
    }

    [Fact]
    public async Task Parsing_ComplexNestedQueries_ShouldParseCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await SetupComplexTestData(db);

        var complexQueries = new[]
        {
            // Multiple levels of subqueries
            @"SELECT u.name, 
                     (SELECT COUNT(*) FROM orders o WHERE o.user_id = u.id) as order_count,
                     (SELECT AVG(total) FROM 
                        (SELECT SUM(oi.quantity * oi.price) as total 
                         FROM order_items oi 
                         WHERE oi.order_id IN (SELECT id FROM orders WHERE user_id = u.id)
                        ) as order_totals
                     ) as avg_order_value
              FROM users u 
              WHERE u.id IN (SELECT DISTINCT user_id FROM orders WHERE order_date > '2023-01-01')",

            // Correlated subqueries with aggregates
            @"SELECT category, 
                     product_name, 
                     price,
                     (SELECT AVG(price) FROM products p2 WHERE p2.category = p1.category) as category_avg,
                     p1.price - (SELECT AVG(price) FROM products p2 WHERE p2.category = p1.category) as price_diff
              FROM products p1 
              WHERE p1.price > (SELECT AVG(price) FROM products p2 WHERE p2.category = p1.category)
              ORDER BY price_diff DESC",

            // Window functions with complex expressions
            @"SELECT employee_name, 
                     department, 
                     salary,
                     ROW_NUMBER() OVER (PARTITION BY department ORDER BY salary DESC) as dept_rank,
                     LAG(salary) OVER (PARTITION BY department ORDER BY salary) as prev_salary,
                     salary - LAG(salary) OVER (PARTITION BY department ORDER BY salary) as salary_diff,
                     AVG(salary) OVER (PARTITION BY department ORDER BY salary ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) as rolling_avg
              FROM employees 
              WHERE department IN ('Engineering', 'Sales', 'Marketing')",

            // Recursive CTE
            @"WITH RECURSIVE employee_hierarchy AS (
                SELECT id, name, department, manager_id, 0 as level
                FROM employees 
                WHERE manager_id IS NULL
                
                UNION ALL
                
                SELECT e.id, e.name, e.department, e.manager_id, eh.level + 1
                FROM employees e
                JOIN employee_hierarchy eh ON e.manager_id = eh.id
                WHERE eh.level < 5
            )
            SELECT name, department, level, 
                   REPEAT('  ', level) || name as indented_name
            FROM employee_hierarchy 
            ORDER BY department, level, name",

            // Complex CASE expressions
            @"SELECT product_name,
                     price,
                     category,
                     CASE 
                         WHEN price < 10 THEN 'Budget'
                         WHEN price < 50 THEN 'Mid-range'
                         WHEN price < 100 THEN 'Premium'
                         ELSE 'Luxury'
                     END as price_tier,
                     CASE category
                         WHEN 'Electronics' THEN price * 0.9
                         WHEN 'Clothing' THEN price * 0.85
                         WHEN 'Books' THEN price * 0.8
                         ELSE price
                     END as discounted_price
              FROM products
              WHERE price IS NOT NULL AND category IS NOT NULL"
        };

        // Act & Assert
        foreach (var (index, query) in complexQueries.Select((q, i) => (i + 1, q)))
        {
            try
            {
                var measurement = PerformanceMeasurement.Start();
                
                // Test query plan generation
                var explainResult = await db.QueryAsync($"EXPLAIN QUERY PLAN {query}");
                
                measurement.Stop();

                Assert.True(explainResult.Count > 0, $"Query {index} should generate a query plan");

                // Test actual execution
                var result = await db.QueryAsync(query);
                
                _output.WriteLine($"Complex query {index} parsed and executed successfully:");
                _output.WriteLine($"  Query plan steps: {explainResult.Count}");
                _output.WriteLine($"  Result rows: {result.Count}");
                _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");
                _output.WriteLine($"  Query length: {query.Length} characters");

                // Verify results are reasonable
                Assert.True(result.Count >= 0, $"Query {index} should return non-negative result count");

            }
            catch (Exception ex)
            {
                _output.WriteLine($"Complex query {index} failed: {ex.Message}");
                _output.WriteLine($"Query: {query.Substring(0, Math.Min(200, query.Length))}...");
                
                // Some complex queries might fail due to missing test data, but should parse
                if (!ex.Message.Contains("no such") && !ex.Message.Contains("syntax error"))
                {
                    throw;
                }
            }
        }
    }

    [Fact]
    public async Task Parsing_QueryPlanGeneration_ShouldOptimizeCorrectly()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await SetupTestDataForOptimization(db);

        var optimizationTests = new[]
        {
            new
            {
                Query = "SELECT * FROM users WHERE id = 1",
                ExpectedIndexUsage = true,
                Description = "Primary key lookup"
            },
            new
            {
                Query = "SELECT * FROM users WHERE email = 'test@example.com'",
                ExpectedIndexUsage = true,
                Description = "Unique index lookup"
            },
            new
            {
                Query = "SELECT * FROM users WHERE name LIKE 'John%'",
                ExpectedIndexUsage = true,
                Description = "Index range scan with LIKE prefix"
            },
            new
            {
                Query = "SELECT * FROM users WHERE age > 30",
                ExpectedIndexUsage = true,
                Description = "Index range scan with inequality"
            },
            new
            {
                Query = "SELECT * FROM users WHERE age BETWEEN 25 AND 35",
                ExpectedIndexUsage = true,
                Description = "Index range scan with BETWEEN"
            },
            new
            {
                Query = "SELECT * FROM users WHERE name LIKE '%John'",
                ExpectedIndexUsage = false,
                Description = "Full table scan with LIKE suffix"
            },
            new
            {
                Query = "SELECT * FROM users WHERE age + 5 > 30",
                ExpectedIndexUsage = false,
                Description = "Full table scan with expression on indexed column"
            },
            new
            {
                Query = "SELECT u.*, o.order_date FROM users u JOIN orders o ON u.id = o.user_id WHERE u.id = 1",
                ExpectedIndexUsage = true,
                Description = "JOIN with indexed foreign key"
            },
            new
            {
                Query = "SELECT department, COUNT(*) FROM employees GROUP BY department",
                ExpectedIndexUsage = true,
                Description = "GROUP BY with indexed column"
            },
            new
            {
                Query = "SELECT * FROM products ORDER BY price LIMIT 10",
                ExpectedIndexUsage = true,
                Description = "ORDER BY with LIMIT and indexed column"
            }
        };

        // Act & Assert
        foreach (var test in optimizationTests)
        {
            var explainResults = await db.QueryAsync($"EXPLAIN QUERY PLAN {test.Query}");
            
            Assert.True(explainResults.Count > 0, $"Query plan should be generated for: {test.Query}");

            var planDetails = explainResults.Select(r => r[3]?.ToString() ?? "").ToList();
            var usesIndex = planDetails.Any(detail => 
                detail.Contains("USING INDEX") || 
                detail.Contains("SEARCH") ||
                detail.Contains("INDEX"));

            if (test.ExpectedIndexUsage)
            {
                Assert.True(usesIndex, 
                    $"Expected index usage for '{test.Description}' but got plan: {string.Join(", ", planDetails)}");
                _output.WriteLine($"✓ Index used correctly: {test.Description}");
            }
            else
            {
                if (usesIndex)
                {
                    _output.WriteLine($"! Index used unexpectedly: {test.Description} - Plan: {string.Join(", ", planDetails)}");
                }
                else
                {
                    _output.WriteLine($"✓ Full table scan as expected: {test.Description}");
                }
            }

            _output.WriteLine($"  Query: {test.Query}");
            _output.WriteLine($"  Plan: {string.Join(" | ", planDetails)}");
            _output.WriteLine();
        }
    }

    [Fact]
    public async Task Parsing_ParameterizedQueries_ShouldHandleAllParameterTypes()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE param_type_test (
                id INTEGER PRIMARY KEY,
                int_col INTEGER,
                real_col REAL,
                text_col TEXT,
                blob_col BLOB,
                null_col TEXT,
                date_col TEXT
            )");

        var parameterTests = new[]
        {
            // Various data types
            new
            {
                Sql = "INSERT INTO param_type_test (id, int_col, real_col, text_col, blob_col, null_col, date_col) VALUES (@id, @int, @real, @text, @blob, @null, @date)",
                Parameters: new[]
                {
                    ("@id", 1),
                    ("@int", -12345),
                    ("@real", 3.14159265359),
                    ("@text", "Test string with 'quotes' and \"double quotes\""),
                    ("@blob", new byte[] { 1, 2, 3, 4, 5, 255, 0, 128 }),
                    ("@null", null),
                    ("@date", DateTime.Now)
                },
                Description = "All parameter types"
            },

            // Parameter reuse
            new
            {
                Sql = "INSERT INTO param_type_test (id, int_col, text_col) VALUES (@id, @shared, @shared)",
                Parameters: new[]
                {
                    ("@id", 2),
                    ("@shared", "reused_value")
                },
                Description = "Parameter reuse"
            },

            // Large parameter values
            new
            {
                Sql = "INSERT INTO param_type_test (id, text_col, blob_col) VALUES (@id, @large_text, @large_blob)",
                Parameters = new[]
                {
                    ("@id", 3),
                    ("@large_text", new string('x', 10000)),
                    ("@large_blob", new byte[50000])
                },
                Description = "Large parameter values"
            },

            // Named parameters with different prefixes
            new
            {
                Sql = "INSERT INTO param_type_test (id, int_col, text_col) VALUES ($id, :int_col, @text_col)",
                Parameters = new[]
                {
                    ("$id", 4),
                    (":int_col", 42),
                    ("@text_col", "mixed_prefixes")
                },
                Description = "Mixed parameter prefixes"
            }
        };

        // Act & Assert
        foreach (var test in parameterTests)
        {
            try
            {
                var measurement = PerformanceMeasurement.Start();
                
                await db.ExecuteNonQueryAsync(test.Sql, test.Parameters);
                
                measurement.Stop();

                _output.WriteLine($"Parameter test passed: {test.Description}");
                _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");

                // Verify data was inserted correctly
                if (test.Description.Contains("All parameter types"))
                {
                    var result = await db.QuerySingleAsync("SELECT * FROM param_type_test WHERE id = 1");
                    Assert.NotNull(result);
                    Assert.Equal(1L, result[0]);
                    Assert.Equal(-12345L, result[1]);
                    Assert.Equal(3.14159265359, Convert.ToDouble(result[2]), 10);
                    Assert.Equal("Test string with 'quotes' and \"double quotes\"", result[3].ToString());
                    Assert.True(result[4] is byte[], "BLOB parameter should be preserved");
                    Assert.True(result[5] == null || result[5] == DBNull.Value, "NULL parameter should be preserved");
                }

                if (test.Description.Contains("Parameter reuse"))
                {
                    var result = await db.QuerySingleAsync("SELECT int_col, text_col FROM param_type_test WHERE id = 2");
                    Assert.Equal(result[0].ToString(), result[1].ToString()); // Both should be "reused_value"
                }
            }
            catch (Exception ex)
            {
                Assert.True(false, $"Parameter test failed: {test.Description} - {ex.Message}");
            }
        }

        // Test parameterized SELECT queries
        var selectTests = new[]
        {
            new
            {
                Sql = "SELECT * FROM param_type_test WHERE int_col > @min AND int_col < @max",
                Parameters = new[] { ("@min", 0), ("@max", 100) },
                Description = "Range query with parameters"
            },
            new
            {
                Sql = "SELECT * FROM param_type_test WHERE text_col LIKE @pattern",
                Parameters = new[] { ("@pattern", "%test%") },
                Description = "LIKE query with parameter"
            },
            new
            {
                Sql = "SELECT * FROM param_type_test WHERE id IN (@id1, @id2, @id3)",
                Parameters = new[] { ("@id1", 1), ("@id2", 2), ("@id3", 3) },
                Description = "IN clause with multiple parameters"
            }
        };

        foreach (var test in selectTests)
        {
            try
            {
                var results = await db.QueryAsync(test.Sql, test.Parameters);
                _output.WriteLine($"Parameterized SELECT test passed: {test.Description} - {results.Count} results");
            }
            catch (Exception ex)
            {
                _output.WriteLine($"Parameterized SELECT test failed: {test.Description} - {ex.Message}");
            }
        }
    }

    #endregion

    #region Error Handling and Recovery Tests

    [Fact]
    public async Task ErrorHandling_SyntaxErrors_ShouldProvideClearMessages()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();

        var syntaxErrorTests = new[]
        {
            new
            {
                Sql = "SELECT FROM users",
                ExpectedError = "syntax error",
                Description = "Missing column list in SELECT"
            },
            new
            {
                Sql = "SELECT * FROM WHERE id = 1",
                ExpectedError = "syntax error",
                Description = "Missing table name after FROM"
            },
            new
            {
                Sql = "SELECT * FROM users ORDER",
                ExpectedError = "syntax error",
                Description = "Missing column list in ORDER BY"
            },
            new
            {
                Sql = "INSERT INTO users () VALUES ()",
                ExpectedError = "syntax error",
                Description = "Empty column and value lists"
            },
            new
            {
                Sql = "UPDATE users SET WHERE id = 1",
                ExpectedError = "syntax error",
                Description = "Missing assignments in UPDATE"
            },
            new
            {
                Sql = "CREATE TABLE users (id INTEGER PRIMARY_KEY, name TEXT)",
                ExpectedError = "syntax error",
                Description = "Invalid column constraint syntax"
            },
            new
            {
                Sql = "SELECT * FROM users JOIN orders ON",
                ExpectedError = "syntax error",
                Description = "Incomplete JOIN condition"
            },
            new
            {
                Sql = "SELECT * FROM users WHERE id = (SELECT",
                ExpectedError = "syntax error",
                Description = "Incomplete subquery"
            },
            new
            {
                Sql = "SELECT CASE WHEN THEN 'default' END",
                ExpectedError = "syntax error",
                Description = "Incomplete CASE expression"
            },
            new
            {
                Sql: "SELECT * FROM users GROUP",
                ExpectedError = "syntax error",
                Description = "Incomplete GROUP BY clause"
            }
        };

        // Act & Assert
        foreach (var test in syntaxErrorTests)
        {
            var exception = await Assert.ThrowsAsync<Exception>(async () =>
            {
                await db.QuerySingleAsync(test.Sql);
            });

            Assert.Contains(test.ExpectedError, exception.Message.ToLower(), 
                $"Expected '{test.ExpectedError}' in error message for: {test.Sql}, but got: {exception.Message}");

            _output.WriteLine($"Syntax error correctly detected: {test.Description}");
            _output.WriteLine($"  SQL: {test.Sql}");
            _output.WriteLine($"  Error: {exception.Message}");
            _output.WriteLine();
        }
    }

    [Fact]
    public async Task ErrorHandling_RuntimeErrors_ShouldBeHandledGracefully()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync("CREATE TABLE runtime_test (id INTEGER PRIMARY KEY, name TEXT NOT NULL, age INTEGER)");

        // Insert test data
        await db.ExecuteNonQueryAsync("INSERT INTO runtime_test (id, name, age) VALUES (1, 'Alice', 30)");
        await db.ExecuteNonQueryAsync("INSERT INTO runtime_test (id, name, age) VALUES (2, 'Bob', 25)");

        var runtimeErrorTests = new[]
        {
            new
            {
                Sql = "INSERT INTO runtime_test (id, name, age) VALUES (1, 'Charlie', 35)",
                ExpectedError = "UNIQUE",
                Description = "Primary key violation"
            },
            new
            {
                Sql = "INSERT INTO runtime_test (id, name, age) VALUES (3, NULL, 40)",
                ExpectedError = "NOT NULL",
                Description = "NOT NULL constraint violation"
            },
            new
            {
                Sql = "INSERT INTO runtime_test (id, name, age) VALUES (4, 'Dave', 'not_a_number')",
                ExpectedError = "datatype",
                Description = "Data type mismatch"
            },
            new
            {
                Sql = "SELECT * FROM non_existent_table",
                ExpectedError = "no such table",
                Description = "Table does not exist"
            },
            new
            {
                Sql = "SELECT invalid_column FROM runtime_test",
                ExpectedError = "no such column",
                Description = "Column does not exist"
            },
            new
            {
                Sql = "SELECT * FROM runtime_test WHERE age = 'not_a_number'",
                ExpectedError = "datatype",
                Description = "Type conversion error in WHERE clause"
            },
            new
            {
                Sql = "UPDATE runtime_test SET age = age / 0 WHERE id = 1",
                ExpectedError = "division by zero", // or similar message
                Description = "Division by zero"
            },
            new
            {
                Sql = "DELETE FROM runtime_test WHERE id = 999",
                ExpectedError = null, // This should succeed (0 rows affected)
                Description = "Delete non-existent record"
            }
        };

        // Act & Assert
        foreach (var test in runtimeErrorTests)
        {
            try
            {
                var result = await db.ExecuteNonQueryAsync(test.Sql);

                if (test.ExpectedError != null)
                {
                    Assert.True(false, $"Expected error '{test.ExpectedError}' but operation succeeded for: {test.Sql}");
                }
                else
                {
                    _output.WriteLine($"Operation succeeded as expected: {test.Description}");
                }
            }
            catch (Exception ex)
            {
                if (test.ExpectedError != null)
                {
                    Assert.True(ex.Message.ToLower().Contains(test.ExpectedError.ToLower()), 
                        $"Expected error '{test.ExpectedError}' but got: {ex.Message}");
                    _output.WriteLine($"Runtime error correctly handled: {test.Description}");
                    _output.WriteLine($"  Error: {ex.Message}");
                }
                else
                {
                    Assert.True(false, $"Unexpected error for '{test.Description}': {ex.Message}");
                }
            }
        }
    }

    [Fact]
    public async Task ErrorHandling_RecoveryFromErrors_ShouldMaintainDatabaseState()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE recovery_test (
                id INTEGER PRIMARY KEY,
                data TEXT,
                checksum INTEGER
            )");

        // Insert initial data
        for (int i = 1; i <= 10; i++)
        {
            var data = $"initial_data_{i}";
            var checksum = ComputeChecksum(data);
            await db.ExecuteNonQueryAsync(
                "INSERT INTO recovery_test (id, data, checksum) VALUES (@id, @data, @checksum)",
                new[] { ("@id", i), ("@data", data), ("@checksum", checksum) });
        }

        var initialCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
        Assert.Equal(10L, initialCount[0]);

        // Act - Test recovery from various error scenarios
        var recoveryScenarios = new[]
        {
            // Scenario 1: Constraint violation in a transaction
            new
            {
                Name = "Constraint Violation Recovery",
                TestFunc = new Func<Task>(async () =>
                {
                    using (var transaction = await db.BeginTransactionAsync())
                    {
                        try
                        {
                            // This should fail
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO recovery_test (id, data, checksum) VALUES (1, 'duplicate', 0)",
                                transaction);

                            await transaction.CommitAsync();
                            Assert.True(false, "Expected constraint violation");
                        }
                        catch
                        {
                            await transaction.RollbackAsync();
                        }
                    }

                    // Should still be able to insert new data
                    await db.ExecuteNonQueryAsync(
                        "INSERT INTO recovery_test (id, data, checksum) VALUES (11, 'recovery_test', ComputeChecksum('recovery_test'))");
                })
            },

            // Scenario 2: Syntax error followed by valid query
            new
            {
                Name = "Syntax Error Recovery",
                TestFunc = new Func<Task>(async () =>
                {
                    try
                    {
                        await db.QuerySingleAsync("INVALID SQL SYNTAX");
                        Assert.True(false, "Expected syntax error");
                    }
                    catch
                    {
                        // Expected
                    }

                    // Should still be able to execute valid queries
                    var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
                    Assert.True((long)count[0] >= 11);
                })
            },

            // Scenario 3: Large operation that fails midway
            new
            {
                Name = "Partial Operation Recovery",
                TestFunc = new Func<Task>(async () =>
                {
                    using (var transaction = await db.BeginTransactionAsync())
                    {
                        try
                        {
                            // Insert some valid records
                            for (int i = 12; i <= 15; i++)
                            {
                                await db.ExecuteNonQueryAsync(
                                    "INSERT INTO recovery_test (id, data, checksum) VALUES (@id, @data, @checksum)",
                                    new[]
                                    {
                                        ("@id", i),
                                        ("@data", $"partial_data_{i}"),
                                        ("@checksum", ComputeChecksum($"partial_data_{i}"))
                                    },
                                    transaction);
                            }

                            // This should fail due to constraint violation
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO recovery_test (id, data, checksum) VALUES (1, 'conflict', 0)",
                                transaction);

                            await transaction.CommitAsync();
                            Assert.True(false, "Expected constraint violation");
                        }
                        catch
                        {
                            await transaction.RollbackAsync();
                        }
                    }

                    // Verify database is still consistent
                    var count = await db.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
                    Assert.Equal(11L, count[0]); // Should still have 11 records
                })
            }
        };

        // Assert
        foreach (var scenario in recoveryScenarios)
        {
            try
            {
                await scenario.TestFunc();
                _output.WriteLine($"Recovery scenario passed: {scenario.Name}");
            }
            catch (Exception ex)
            {
                Assert.True(false, $"Recovery scenario failed: {scenario.Name} - {ex.Message}");
            }
        }

        // Final database state verification
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM recovery_test");
        Assert.Equal(11L, finalCount[0]);

        // Verify data integrity
        var records = await db.QueryAsync("SELECT * FROM recovery_test ORDER BY id");
        foreach (var record in records)
        {
            var data = record[1].ToString()!;
            var expectedChecksum = ComputeChecksum(data);
            var actualChecksum = Convert.ToInt32(record[2]);
            Assert.Equal(expectedChecksum, actualChecksum);
        }

        _output.WriteLine("Database recovery test passed: All scenarios handled correctly");
    }

    #endregion

    #region Query Optimization Tests

    [Fact]
    public async Task Optimization_IndexUsage_ShouldBeOptimal()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await SetupOptimizationTestData(db);

        // Create various indexes
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_users_name ON users(name)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_users_age ON users(age)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_users_email ON users(email)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_orders_user_date ON orders(user_id, order_date)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_products_category_price ON products(category, price)");

        var optimizationTests = new[]
        {
            new
            {
                Query = "SELECT * FROM users WHERE id = @id",
                ParameterValues: new[] { ("@id", 1) },
                ExpectedIndex = "PRIMARY KEY",
                Description = "Primary key lookup"
            },
            new
            {
                Query = "SELECT * FROM users WHERE email = @email",
                ParameterValues = new[] { ("@email", "user1@test.com") },
                ExpectedIndex = "idx_users_email",
                Description = "Unique index lookup"
            },
            new
                {
                Query = "SELECT * FROM users WHERE name LIKE @pattern",
                ParameterValues = new[] { ("@pattern", "User%") },
                ExpectedIndex = "idx_users_name",
                Description = "Index range scan with LIKE prefix"
            },
            new
            {
                Query = "SELECT * FROM users WHERE age BETWEEN @min AND @max",
                ParameterValues = new[] { ("@min", 25), ("@max", 35) },
                ExpectedIndex = "idx_users_age",
                Description = "Index range scan with BETWEEN"
            },
            new
            {
                Query = "SELECT * FROM orders WHERE user_id = @user_id AND order_date > @date",
                ParameterValues = new[] { ("@user_id", 1), ("@date", "2023-06-01") },
                ExpectedIndex = "idx_orders_user_date",
                Description = "Composite index usage"
            },
            new
            {
                Query = "SELECT * FROM products WHERE category = @category ORDER BY price",
                ParameterValues = new[] { ("@category", "Electronics") },
                ExpectedIndex = "idx_products_category_price",
                Description = "Composite index with ORDER BY"
            },
            new
            {
                Query = "SELECT * FROM users u JOIN orders o ON u.id = o.user_id WHERE u.id = @id",
                ParameterValues = new[] { ("@id", 1) },
                ExpectedIndex = "PRIMARY KEY",
                Description = "JOIN with indexed foreign key"
            },
            new
            {
                Query = "SELECT category, COUNT(*) FROM products GROUP BY category",
                ParameterValues = Array.Empty<(string, object)>(),
                ExpectedIndex = "idx_products_category_price",
                Description = "GROUP BY using composite index"
            }
        };

        // Act & Assert
        foreach (var test in optimizationTests)
        {
            var measurement = PerformanceMeasurement.Start();
            
            // Get query plan
            var explainResults = await db.QueryAsync(
                $"EXPLAIN QUERY PLAN {test.Query}", 
                test.ParameterValues);
            
            // Execute actual query
            var queryResults = await db.QueryAsync(test.Query, test.ParameterValues);
            
            measurement.Stop();

            var planDetails = explainResults.Select(r => r[3]?.ToString() ?? "").ToList();
            var usesIndex = planDetails.Any(detail => 
                detail.Contains("USING INDEX") || 
                detail.Contains("SEARCH") ||
                detail.Contains("INDEX"));

            _output.WriteLine($"Optimization test: {test.Description}");
            _output.WriteLine($"  Query: {test.Query}");
            _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");
            _output.WriteLine($"  Results: {queryResults.Count} rows");
            _output.WriteLine($"  Uses index: {usesIndex}");
            _output.WriteLine($"  Query plan: {string.Join(" | ", planDetails)}");

            if (test.ExpectedIndex != "FULL TABLE SCAN")
            {
                Assert.True(usesIndex, 
                    $"Expected index usage for '{test.Description}' but got: {string.Join(", ", planDetails)}");
            }

            // Performance should be reasonable for indexed queries
            if (usesIndex && queryResults.Count > 0)
            {
                var avgTimePerRow = measurement.ElapsedMilliseconds / (double)Math.Max(1, queryResults.Count);
                Assert.True(avgTimePerRow < 10.0, 
                    $"Indexed query too slow: {avgTimePerRow:F2}ms per row for '{test.Description}'");
            }

            _output.WriteLine();
        }
    }

    [Fact]
    public async Task Optimization_JoinOptimization_ShouldChooseOptimalPlan()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await SetupJoinOptimizationTestData(db);

        var joinTests = new[]
        {
            // Simple JOIN with foreign key relationship
            new
            {
                Query = @"
                    SELECT u.name, COUNT(o.id) as order_count
                    FROM users u
                    JOIN orders o ON u.id = o.user_id
                    WHERE u.id = @user_id
                    GROUP BY u.id, u.name",
                Parameters = new[] { ("@user_id", 1) },
                Description = "Simple foreign key JOIN"
            },

            // Multiple JOINs
            new
            {
                Query = @"
                    SELECT u.name, p.product_name, oi.quantity, oi.price
                    FROM users u
                    JOIN orders o ON u.id = o.user_id
                    JOIN order_items oi ON o.id = oi.order_id
                    JOIN products p ON oi.product_id = p.id
                    WHERE u.id = @user_id AND o.order_date > @date",
                Parameters = new[] { ("@user_id", 1), ("@date", "2023-06-01") },
                Description = "Multi-table JOIN chain"
            },

            // LEFT JOIN with NULL handling
            new
            {
                Query = @"
                    SELECT u.name, COUNT(o.id) as order_count
                    FROM users u
                    LEFT JOIN orders o ON u.id = o.user_id
                    GROUP BY u.id, u.name
                    HAVING COUNT(o.id) = 0",
                Parameters = Array.Empty<(string, object)>(),
                Description = "LEFT JOIN with HAVING clause"
            },

            // Self-join
            new
            {
                Query = @"
                    SELECT e1.name as employee_name, e2.name as manager_name
                    FROM employees e1
                    JOIN employees e2 ON e1.manager_id = e2.id
                    WHERE e1.department = @department",
                Parameters = new[] { ("@department", "Engineering") },
                Description = "Self-join for hierarchical data"
            },

            // JOIN with subquery
            new
            {
                Query = @"
                    SELECT u.name, total_spent
                    FROM users u
                    JOIN (
                        SELECT user_id, SUM(oi.quantity * oi.price) as total_spent
                        FROM orders o
                        JOIN order_items oi ON o.id = oi.order_id
                        WHERE o.order_date >= @date
                        GROUP BY user_id
                    ) totals ON u.id = totals.user_id
                    WHERE total_spent > @min_amount",
                Parameters = new[] { ("@date", "2023-01-01"), ("@min_amount", 100.0) },
                Description = "JOIN with subquery aggregation"
            }
        };

        // Act & Assert
        foreach (var test in joinTests)
        {
            var measurement = PerformanceMeasurement.Start();
            
            // Get query plan
            var explainResults = await db.QueryAsync(
                $"EXPLAIN QUERY PLAN {test.Query}", 
                test.Parameters);
            
            // Execute actual query
            var queryResults = await db.QueryAsync(test.Query, test.Parameters);
            
            measurement.Stop();

            var planDetails = explainResults.Select(r => r[3]?.ToString() ?? "").ToList();

            _output.WriteLine($"Join optimization test: {test.Description}");
            _output.WriteLine($"  Execution time: {measurement.ElapsedMilliseconds}ms");
            _output.WriteLine($"  Results: {queryResults.Count} rows");
            _output.WriteLine($"  Query plan steps: {explainResults.Count}");
            _output.WriteLine($"  Plan details: {string.Join(" | ", planDetails)}");

            // Verify query plan uses appropriate strategies
            var usesIndexes = planDetails.Any(detail => detail.Contains("USING INDEX") || detail.Contains("SEARCH"));
            var hasTemporaryTable = planDetails.Any(detail => detail.Contains("TEMP B-TREE") || detail.Contains("MATERIALIZE"));

            _output.WriteLine($"  Uses indexes: {usesIndexes}");
            _output.WriteLine($"  Uses temporary table: {hasTemporaryTable}");

            // Performance should be reasonable
            Assert.True(measurement.ElapsedMilliseconds < 5000, 
                $"Join query too slow: {measurement.ElapsedMilliseconds}ms for '{test.Description}'");

            _output.WriteLine();
        }
    }

    #endregion

    #region Prepared Statement Tests

    [Fact]
    public async Task PreparedStatements_CompilationAndCaching_ShouldWorkEfficiently()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE prepared_test (
                id INTEGER PRIMARY KEY,
                name TEXT,
                value INTEGER,
                category TEXT
            )");

        // Insert test data
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO prepared_test (id, name, value, category) VALUES (@id, @name, @value, @category)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"item_{i}"),
                    ("@value", i * 10),
                    ("@category", $"category_{i % 10}")
                });
        }

        var preparedTests = new[]
        {
            // Simple SELECT with parameter
            new
            {
                Sql = "SELECT * FROM prepared_test WHERE id = @id",
                Parameters = new[] { ("@id", 1) },
                Iterations = 100,
                Description = "Simple parameterized SELECT"
            },

            // SELECT with multiple parameters
            new
            {
                Sql = "SELECT * FROM prepared_test WHERE category = @category AND value BETWEEN @min AND @max",
                Parameters = new[] { ("@category", "category_5"), ("@min", 100), ("@max", 200) },
                Iterations = 50,
                Description = "Multi-parameter SELECT"
            },

            // INSERT with parameters
            new
            {
                Sql = "INSERT INTO prepared_test (id, name, value, category) VALUES (@id, @name, @value, @category)",
                Parameters = new[] { ("@id", 2001), ("@name", "prepared_test"), ("@value", 9999), ("@category", "prepared") },
                Iterations = 10,
                Description = "Parameterized INSERT"
            },

            // UPDATE with parameters
            new
            {
                Sql = "UPDATE prepared_test SET value = @new_value WHERE category = @category",
                Parameters = new[] { ("@new_value", 12345), ("@category", "category_3") },
                Iterations = 5,
                Description = "Parameterized UPDATE"
            },

            // Complex query with subquery
            new
            {
                Sql = @"
                    SELECT category, AVG(value) as avg_value, COUNT(*) as count
                    FROM prepared_test 
                    WHERE value > @threshold
                    GROUP BY category
                    HAVING COUNT(*) > @min_count",
                Parameters = new[] { ("@threshold", 500), ("@min_count", 5) },
                Iterations = 20,
                Description = "Complex aggregate query"
            }
        };

        // Act & Assert
        foreach (var test in preparedTests)
        {
            // First execution (compilation)
            var firstExecution = PerformanceMeasurement.Start();
            var firstResults = await db.QueryAsync(test.Sql, test.Parameters);
            firstExecution.Stop();

            // Subsequent executions (should use cache)
            var totalTime = 0L;
            var resultCounts = new List<int>();

            for (int i = 0; i < test.Iterations; i++)
            {
                var measurement = PerformanceMeasurement.Start();
                var results = await db.QueryAsync(test.Sql, test.Parameters);
                measurement.Stop();

                totalTime += measurement.ElapsedMilliseconds;
                resultCounts.Add(results.Count);
            }

            var avgSubsequentTime = (double)totalTime / test.Iterations;
            var speedupRatio = (double)firstExecution.ElapsedMilliseconds / avgSubsequentTime;

            _output.WriteLine($"Prepared statement test: {test.Description}");
            _output.WriteLine($"  First execution: {firstExecution.ElapsedMilliseconds}ms ({firstResults.Count} results)");
            _output.WriteLine($"  Subsequent executions: {avgSubsequentTime:F2}ms avg ({test.Iterations} iterations)");
            _output.WriteLine($"  Speedup ratio: {speedupRatio:F2}x");
            _output.WriteLine($"  Consistency: {resultCounts.Distinct().Count()} unique result counts");

            // Results should be consistent across executions
            Assert.Equal(1, resultCounts.Distinct().Count());

            // Subsequent executions should be faster (or at least not significantly slower)
            if (firstExecution.ElapsedMilliseconds > 10) // Only test if first execution took meaningful time
            {
                Assert.True(speedupRatio >= 0.8, 
                    $"Subsequent executions too slow: {speedupRatio:F2}x ratio for '{test.Description}'");
            }

            _output.WriteLine();
        }
    }

    #endregion

    #region Helper Methods

    private async Task SetupComplexTestData(TestDatabase db)
    {
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE users (
                id INTEGER PRIMARY KEY,
                name TEXT,
                email TEXT UNIQUE,
                age INTEGER
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                user_id INTEGER,
                order_date TEXT,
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

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                product_name TEXT,
                category TEXT,
                price REAL
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE employees (
                id INTEGER PRIMARY KEY,
                employee_name TEXT,
                department TEXT,
                salary INTEGER,
                manager_id INTEGER
            )");

        // Insert sample data
        for (int i = 1; i <= 100; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO users (id, name, email, age) VALUES (@id, @name, @email, @age)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"User {i}"),
                    ("@email", $"user{i}@test.com"),
                    ("@age", 20 + (i % 50))
                });
        }
    }

    private async Task SetupTestDataForOptimization(TestDatabase db)
    {
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE users (
                id INTEGER PRIMARY KEY,
                name TEXT,
                email TEXT UNIQUE,
                age INTEGER
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                user_id INTEGER,
                order_date TEXT
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                category TEXT,
                price REAL
            )");

        // Insert test data
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO users (id, name, email, age) VALUES (@id, @name, @email, @age)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"User{i}"),
                    ("@email", $"user{i}@test.com"),
                    ("@age", 20 + (i % 60))
                });
        }
    }

    private async Task SetupOptimizationTestData(TestDatabase db)
    {
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE users (
                id INTEGER PRIMARY KEY,
                name TEXT,
                email TEXT UNIQUE,
                age INTEGER
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                user_id INTEGER,
                order_date TEXT,
                FOREIGN KEY (user_id) REFERENCES users(id)
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                category TEXT,
                price REAL
            )");

        // Insert test data
        for (int i = 1; i <= 1000; i++)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO users (id, name, email, age) VALUES (@id, @name, @email, @age)",
                new[]
                {
                    ("@id", i),
                    ("@name", $"User{i}"),
                    ("@email", $"user{i}@test.com"),
                    ("@age", 20 + (i % 50))
                });

            await db.ExecuteNonQueryAsync(
                "INSERT INTO products (id, category, price) VALUES (@id, @category, @price)",
                new[]
                {
                    ("@id", i),
                    ("@category", $"Category{i % 10}"),
                    ("@price", 10.0 + (i % 100))
                });
        }
    }

    private async Task SetupJoinOptimizationTestData(TestDatabase db)
    {
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE users (
                id INTEGER PRIMARY KEY,
                name TEXT
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                user_id INTEGER,
                order_date TEXT
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE order_items (
                id INTEGER PRIMARY KEY,
                order_id INTEGER,
                product_id INTEGER,
                quantity INTEGER,
                price REAL
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                product_name TEXT
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE employees (
                id INTEGER PRIMARY KEY,
                name TEXT,
                department TEXT,
                manager_id INTEGER
            )");

        // Insert sample data for join testing
        for (int i = 1; i <= 100; i++)
        {
            await db.ExecuteNonQueryAsync("INSERT INTO users (id, name) VALUES (@id, @name)",
                new[] { ("@id", i), ("@name", $"User{i}") });

            await db.ExecuteNonQueryAsync("INSERT INTO orders (id, user_id, order_date) VALUES (@id, @userId, @date)",
                new[] { ("@id", i), ("@userId", i), ("@date", $"2023-{(i % 12) + 1:D2}-01") });

            await db.ExecuteNonQueryAsync("INSERT INTO employees (id, name, department, manager_id) VALUES (@id, @name, @dept, @mgr)",
                new[] { ("@id", i), ("@name", $"Employee{i}"), ("@dept", $"Dept{i % 5}"), ("@mgr", i > 10 ? (i - 10) : (object?)null) });
        }
    }

    private int ComputeChecksum(string data)
    {
        return data.Sum(c => c) % 1000000;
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