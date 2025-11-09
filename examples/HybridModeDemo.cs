using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SharpQLite.Hybrid;
using SharpQLite.Factories;

namespace SharpQLite.Examples
{
    /// <summary>
    /// Demonstration of SharpQLite's hybrid mode capabilities.
    /// This shows how the hybrid database can automatically choose between
    /// managed and native SQLite backends for optimal performance.
    /// </summary>
    public class HybridModeDemo
    {
        /// <summary>
        /// Main demonstration entry point
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Exit code (0 for success, 1 for failure)</returns>
        public static async Task<int> Main(string[] args)
        {
            Console.WriteLine("🔄 SharpQLite Hybrid Mode Demonstration");
            Console.WriteLine("=======================================");
            Console.WriteLine();
            Console.WriteLine("This demo showcases SharpQLite's hybrid capabilities, combining");
            Console.WriteLine("pure C# implementation with native SQLite performance.");
            Console.WriteLine();

            try
            {
                // Create a temporary directory for demo databases
                var tempDir = Path.Combine(Path.GetTempPath(), "SharpQLiteHybridDemo", Guid.NewGuid().ToString());
                Directory.CreateDirectory(tempDir);

                Console.WriteLine($"📁 Using temporary directory: {tempDir}");
                Console.WriteLine();

                // Run hybrid demonstrations
                await DemonstrateHybridModes(tempDir);
                await DemonstratePerformanceComparison(tempDir);
                await DemonstrateAutomaticBackendSelection(tempDir);
                await DemonstrateFallbackMechanism(tempDir);
                await DemonstratePreparedStatements(tempDir);

                Console.WriteLine();
                Console.WriteLine("✅ All hybrid demonstrations completed successfully!");
                Console.WriteLine();
                Console.WriteLine("🎯 Hybrid Mode Benefits:");
                Console.WriteLine("   ✓ Automatic backend selection for optimal performance");
                Console.WriteLine("   ✓ Seamless fallback to managed implementation");
                Console.WriteLine("   ✓ Native SQLite compatibility when needed");
                Console.WriteLine("   ✓ Performance comparison and monitoring");
                Console.WriteLine("   ✓ Migration path from native to pure C#");

                // Clean up
                try
                {
                    Directory.Delete(tempDir, true);
                    Console.WriteLine($"🧹 Cleaned up temporary directory");
                }
                catch
                {
                    Console.WriteLine($"⚠️  Could not clean up directory: {tempDir}");
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 Hybrid demo failed with error: {ex.Message}");
                Console.WriteLine();
                Console.WriteLine("Stack trace:");
                Console.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        /// <summary>
        /// Demonstrates different hybrid modes
        /// </summary>
        private static async Task DemonstrateHybridModes(string tempDir)
        {
            Console.WriteLine("🎛️  Hybrid Modes Demo:");
            Console.WriteLine("----------------------");

            // Pure Managed Mode
            Console.WriteLine("1. Pure Managed Mode:");
            var dbFile1 = Path.Combine(tempDir, "managed.db");
            using (var db = await HybridDatabase.CreateAsync(dbFile1, HybridMode.PureManaged))
            {
                await db.ExecuteAsync("CREATE TABLE test (id INTEGER, name TEXT)");
                await db.ExecuteAsync("INSERT INTO test (id, name) VALUES (1, 'Managed Mode')");
                var result = await db.ExecuteAsync("SELECT name FROM test WHERE id = 1");
                Console.WriteLine($"   ✓ Result: {result.FirstValue} (Backend: {result.Backend})");
            }

            // Native Mode (if available)
            Console.WriteLine("2. Native Mode:");
            var dbFile2 = Path.Combine(tempDir, "native.db");
            try
            {
                using (var db = await HybridDatabase.CreateAsync(dbFile2, HybridMode.Native))
                {
                    await db.ExecuteAsync("CREATE TABLE test (id INTEGER, name TEXT)");
                    await db.ExecuteAsync("INSERT INTO test (id, name) VALUES (1, 'Native Mode')");
                    var result = await db.ExecuteAsync("SELECT name FROM test WHERE id = 1");
                    Console.WriteLine($"   ✓ Result: {result.FirstValue} (Backend: {result.Backend})");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ⚠️  Native mode not available: {ex.Message}");
            }

            // Automatic Mode
            Console.WriteLine("3. Automatic Mode:");
            var dbFile3 = Path.Combine(tempDir, "auto.db");
            using (var db = await HybridDatabase.CreateAsync(dbFile3, HybridMode.Automatic))
            {
                await db.ExecuteAsync("CREATE TABLE test (id INTEGER, name TEXT)");
                await db.ExecuteAsync("INSERT INTO test (id, name) VALUES (1, 'Auto Mode')");
                var result = await db.ExecuteAsync("SELECT name FROM test WHERE id = 1");
                Console.WriteLine($"   ✓ Result: {result.FirstValue} (Backend: {result.Backend})");
            }

            // Native with Fallback Mode
            Console.WriteLine("4. Native with Fallback Mode:");
            var dbFile4 = Path.Combine(tempDir, "fallback.db");
            using (var db = await HybridDatabase.CreateAsync(dbFile4, HybridMode.NativeWithFallback))
            {
                await db.ExecuteAsync("CREATE TABLE test (id INTEGER, name TEXT)");
                await db.ExecuteAsync("INSERT INTO test (id, name) VALUES (1, 'Fallback Mode')");
                var result = await db.ExecuteAsync("SELECT name FROM test WHERE id = 1");
                Console.WriteLine($"   ✓ Result: {result.FirstValue} (Backend: {result.Backend})");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates performance comparison between backends
        /// </summary>
        private static async Task DemonstratePerformanceComparison(string tempDir)
        {
            Console.WriteLine("⚡ Performance Comparison Demo:");
            Console.WriteLine("----------------------------");

            var managedDbFile = Path.Combine(tempDir, "perf_managed.db");
            var autoDbFile = Path.Combine(tempDir, "perf_auto.db");

            // Test with pure managed
            Console.WriteLine("Testing Pure Managed Performance...");
            var managedTime = await MeasurePerformance(
                () => HybridDatabase.CreateAsync(managedDbFile, HybridMode.PureManaged),
                100);

            // Test with automatic selection
            Console.WriteLine("Testing Automatic Selection Performance...");
            var autoTime = await MeasurePerformance(
                () => HybridDatabase.CreateAsync(autoDbFile, HybridMode.Automatic),
                100);

            Console.WriteLine($"✓ Managed implementation: {managedTime.TotalMilliseconds:F1}ms");
            Console.WriteLine($"✓ Automatic selection: {autoTime.TotalMilliseconds:F1}ms");

            if (managedTime.TotalMilliseconds > 0 && autoTime.TotalMilliseconds > 0)
            {
                var ratio = autoTime.TotalMilliseconds / managedTime.TotalMilliseconds;
                Console.WriteLine($"✓ Performance ratio: {ratio:F2}x");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates automatic backend selection
        /// </summary>
        private static async Task DemonstrateAutomaticBackendSelection(string tempDir)
        {
            Console.WriteLine("🤖 Automatic Backend Selection Demo:");
            Console.WriteLine("----------------------------------");

            var dbFile = Path.Combine(tempDir, "auto_select.db");

            using var db = await HybridDatabase.CreateAsync(dbFile, HybridMode.Automatic);

            // Test different types of queries
            var testQueries = new[]
            {
                "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT, email TEXT)",
                "INSERT INTO users (name, email) VALUES ('Alice', 'alice@example.com')",
                "SELECT * FROM users",
                "SELECT COUNT(*) FROM users WHERE name = 'Alice'",
                "UPDATE users SET email = 'alice@newdomain.com' WHERE name = 'Alice'",
                "DELETE FROM users WHERE name = 'Alice'"
            };

            foreach (var query in testQueries)
            {
                var result = await db.ExecuteAsync(query);
                Console.WriteLine($"Query: {query.Substring(0, Math.Min(50, query.Length))}...");
                Console.WriteLine($"   ✓ Backend: {result.Backend}, Success: {result.IsSuccess}, Time: {result.ExecutionTimeMs:F1}ms");
            }

            // Show statistics
            var stats = db.GetStatistics();
            Console.WriteLine($"✓ Database uses native: {stats.UsesNative}");
            Console.WriteLine($"✓ Database uses managed: {stats.UsesManaged}");
            Console.WriteLine($"✓ Mode: {stats.Mode}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates fallback mechanism
        /// </summary>
        private static async Task DemonstrateFallbackMechanism(string tempDir)
        {
            Console.WriteLine("🛡️  Fallback Mechanism Demo:");
            Console.WriteLine("---------------------------");

            var dbFile = Path.Combine(tempDir, "fallback_test.db");

            using var db = await HybridDatabase.CreateAsync(dbFile, HybridMode.NativeWithFallback);

            // Test various operations to see fallback behavior
            var operations = new[]
            {
                "CREATE TABLE fallback_test (id INTEGER PRIMARY KEY, data TEXT)",
                "INSERT INTO fallback_test (data) VALUES ('test1')",
                "INSERT INTO fallback_test (data) VALUES ('test2')",
                "SELECT * FROM fallback_test",
                "UPDATE fallback_test SET data = 'updated' WHERE id = 1",
                "DELETE FROM fallback_test WHERE data = 'test2'"
            };

            var backendUsage = new Dictionary<HybridBackend, int>();

            foreach (var operation in operations)
            {
                var result = await db.ExecuteAsync(operation);
                backendUsage[result.Backend] = backendUsage.GetValueOrDefault(result.Backend) + 1;

                Console.WriteLine($"Operation: {operation.Substring(0, Math.Min(40, operation.Length))}...");
                Console.WriteLine($"   ✓ Backend: {result.Backend}, Success: {result.IsSuccess}");
                if (!result.IsSuccess)
                {
                    Console.WriteLine($"   ⚠️  Error: {result.ErrorMessage}");
                }
            }

            Console.WriteLine();
            Console.WriteLine("Backend Usage Summary:");
            foreach (var kvp in backendUsage)
            {
                Console.WriteLine($"   • {kvp.Key}: {kvp.Value} operations");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates prepared statements in hybrid mode
        /// </summary>
        private static async Task DemonstratePreparedStatements(string tempDir)
        {
            Console.WriteLine("📝 Prepared Statements Demo:");
            Console.WriteLine("---------------------------");

            var dbFile = Path.Combine(tempDir, "prepared.db");

            using var db = await HybridDatabase.CreateAsync(dbFile, HybridMode.Automatic);

            // Create test table
            await db.ExecuteAsync("CREATE TABLE employees (id INTEGER, name TEXT, department TEXT, salary REAL)");

            // Test prepared statements
            Console.WriteLine("Testing prepared INSERT...");
            using var insertStmt = await db.PrepareAsync(
                "INSERT INTO employees (name, department, salary) VALUES (?, ?, ?)");

            var employees = new[]
            {
                new { Name = "John Doe", Department = "Engineering", Salary = 75000.0 },
                new { Name = "Jane Smith", Department = "Marketing", Salary = 65000.0 },
                new { Name = "Bob Johnson", Department = "Engineering", Salary = 80000.0 }
            };

            foreach (var emp in employees)
            {
                var parameters = new Dictionary<string, object>
                {
                    ["?"] = emp.Name,
                    ["?"] = emp.Department,
                    ["?"] = emp.Salary
                };

                var result = await insertStmt.ExecuteAsync(parameters);
                Console.WriteLine($"   ✓ Inserted {emp.Name} (Backend: {result.Backend})");
            }

            // Test prepared SELECT
            Console.WriteLine("Testing prepared SELECT...");
            using var selectStmt = await db.PrepareAsync(
                "SELECT name, department, salary FROM employees WHERE department = ?");

            var engineeringResult = await selectStmt.ExecuteAsync(
                new Dictionary<string, object> { ["?"] = "Engineering" });

            Console.WriteLine($"   ✓ Found {engineeringResult.Rows.Count} engineering employees (Backend: {engineeringResult.Backend})");

            foreach (var row in engineeringResult.Rows)
            {
                Console.WriteLine($"     • {row["name"]} - {row["department"]} - ${row["salary"]}");
            }

            // Test prepared aggregate query
            Console.WriteLine("Testing prepared aggregate query...");
            using var aggregateStmt = await db.PrepareAsync(
                "SELECT department, COUNT(*), AVG(salary) FROM employees GROUP BY department");

            var aggregateResult = await aggregateStmt.ExecuteAsync();
            Console.WriteLine($"   ✓ Department summary (Backend: {aggregateResult.Backend})");

            foreach (var row in aggregateResult.Rows)
            {
                Console.WriteLine($"     • {row["department"]}: {row["COUNT(*)"]} employees, avg salary ${row["AVG(salary)"]:F2}");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Measures performance for a given operation
        /// </summary>
        private static async Task<TimeSpan> MeasurePerformance(
            Func<Task<HybridDatabase>> createDatabase,
            int operationCount)
        {
            var startTime = DateTime.UtcNow;

            using var db = await createDatabase();

            await db.ExecuteAsync("CREATE TABLE perf_test (id INTEGER, value TEXT)");

            for (int i = 0; i < operationCount; i++)
            {
                await db.ExecuteAsync("INSERT INTO perf_test (value) VALUES (?)",
                    new Dictionary<string, object> { ["?"] = $"test_{i}" });
            }

            return DateTime.UtcNow - startTime;
        }
    }
}