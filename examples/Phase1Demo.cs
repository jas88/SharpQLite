using System;
using System.IO;
using System.Threading.Tasks;
using SharpQLite.Factories;
using SharpQLite.IntegrationTests;

namespace SharpQLite.Examples
{
    /// <summary>
    /// Demonstration program showcasing Phase 1 SharpQLite capabilities.
    /// This example shows the core database functionality including
    /// database creation, SQL operations, transactions, and statistics.
    /// </summary>
    public class Phase1Demo
    {
        /// <summary>
        /// Main demonstration entry point
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Exit code (0 for success, 1 for failure)</returns>
        public static async Task<int> Main(string[] args)
        {
            Console.WriteLine("🚀 SharpQLite Phase 1 Demonstration");
            Console.WriteLine("====================================");
            Console.WriteLine();
            Console.WriteLine("This demo showcases the core functionality of SharpQLite,");
            Console.WriteLine("a modern, memory-safe C# implementation of SQLite.");
            Console.WriteLine();

            try
            {
                // Create a temporary directory for demo databases
                var tempDir = Path.Combine(Path.GetTempPath(), "SharpQLiteDemo", Guid.NewGuid().ToString());
                Directory.CreateDirectory(tempDir);

                Console.WriteLine($"📁 Using temporary directory: {tempDir}");
                Console.WriteLine();

                // Run the comprehensive integration test
                var testSuccess = await Phase1IntegrationTest.RunPhase1IntegrationTestAsync(tempDir);

                if (!testSuccess)
                {
                    Console.WriteLine("❌ Integration tests failed");
                    return 1;
                }

                Console.WriteLine();
                Console.WriteLine("🎯 Additional Demonstrations:");
                Console.WriteLine();

                // Demonstrate in-memory database
                await DemonstrateInMemoryDatabase();

                // Demonstrate database builder
                await DemonstrateDatabaseBuilder(tempDir);

                // Demonstrate statistics and monitoring
                await DemonstrateStatisticsAndMonitoring(tempDir);

                // Performance demonstration
                await DemonstratePerformance(tempDir);

                Console.WriteLine();
                Console.WriteLine("✅ All demonstrations completed successfully!");
                Console.WriteLine();
                Console.WriteLine("🎉 Phase 1 SharpQLite Implementation Summary:");
                Console.WriteLine("   ✓ Core Database Engine");
                Console.WriteLine("   ✓ B-Tree Storage Engine Foundation");
                Console.WriteLine("   ✓ Transaction System");
                Console.WriteLine("   ✓ SQL Parser Foundation");
                Console.WriteLine("   ✓ VDBE (Virtual Database Engine)");
                Console.WriteLine("   ✓ Memory/Span-First Design");
                Console.WriteLine("   ✓ Thread-Safe Operations");
                Console.WriteLine("   ✓ Comprehensive Error Handling");
                Console.WriteLine("   ✓ Database Statistics and Monitoring");
                Console.WriteLine("   ✓ In-Memory Database Support");
                Console.WriteLine("   ✓ Prepared Statements");
                Console.WriteLine("   ✓ Savepoint Support");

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
                Console.WriteLine($"💥 Demo failed with error: {ex.Message}");
                Console.WriteLine();
                Console.WriteLine("Stack trace:");
                Console.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        /// <summary>
        /// Demonstrates in-memory database functionality
        /// </summary>
        private static async Task DemonstrateInMemoryDatabase()
        {
            Console.WriteLine("💾 In-Memory Database Demo:");
            Console.WriteLine("----------------------------");

            using var database = await DatabaseFactory.CreateInMemoryDatabaseAsync();

            Console.WriteLine($"✓ Created in-memory database: {database.IsInMemory}");
            Console.WriteLine($"✓ Page size: {database.PageSize}");
            Console.WriteLine($"✓ Cache size: {database.CacheSize}");

            // Create tables and insert data
            await database.ExecuteAsync(@"
                CREATE TABLE memory_demo (
                    id INTEGER PRIMARY KEY,
                    message TEXT,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )");

            await database.ExecuteAsync(@"
                INSERT INTO memory_demo (message) VALUES
                ('In-memory databases are fast!'),
                ('No file I/O required'),
                ('Perfect for temporary data')");

            var result = await database.ExecuteAsync("SELECT COUNT(*) FROM memory_demo");
            var count = Convert.ToInt32(result.FirstValue);
            Console.WriteLine($"✓ Inserted {count} records");

            // Query the data
            var messages = await database.ExecuteAsync("SELECT message FROM memory_demo ORDER BY id");
            Console.WriteLine("✓ Messages stored:");
            foreach (var row in messages.Rows)
            {
                Console.WriteLine($"   • {row["message"]}");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates the fluent database builder
        /// </summary>
        private static async Task DemonstrateDatabaseBuilder(string tempDir)
        {
            Console.WriteLine("🏗️  Database Builder Demo:");
            Console.WriteLine("-------------------------");

            var dbFile = Path.Combine(tempDir, "builder_demo.db");

            // Use the fluent builder API
            using var database = await DatabaseFactory.CreateBuilder()
                .WithFilename(dbFile)
                .WithPageSize(8192)
                .WithCacheSize(500)
                .WithJournalMode(JournalMode.WAL)
                .WithSynchronous(true)
                .WithAutoVacuum(AutoVacuumMode.Full)
                .CreateNew()
                .BuildAsync();

            Console.WriteLine($"✓ Database built with custom settings:");
            Console.WriteLine($"   • Page size: {database.PageSize}");
            Console.WriteLine($"   • Cache size: {database.CacheSize}");
            Console.WriteLine($"   • Journal mode: {database.JournalMode}");

            // Test basic functionality
            await database.ExecuteAsync("CREATE TABLE builder_test (id INTEGER, name TEXT)");
            await database.ExecuteAsync("INSERT INTO builder_test VALUES (1, 'Builder Demo')");

            var result = await database.ExecuteAsync("SELECT name FROM builder_test");
            Console.WriteLine($"✓ Test query result: {result.FirstValue}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates database statistics and monitoring
        /// </summary>
        private static async Task DemonstrateStatisticsAndMonitoring(string tempDir)
        {
            Console.WriteLine("📊 Statistics & Monitoring Demo:");
            Console.WriteLine("-------------------------------");

            var dbFile = Path.Combine(tempDir, "stats_demo.db");

            using var database = await DatabaseFactory.CreateDatabaseAsync(dbFile);

            // Create a more complex schema
            await database.ExecuteAsync(@"
                CREATE TABLE users (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL,
                    email TEXT UNIQUE,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )");

            await database.ExecuteAsync(@"
                CREATE TABLE posts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id INTEGER,
                    title TEXT NOT NULL,
                    content TEXT,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (user_id) REFERENCES users(id)
                )");

            await database.ExecuteAsync(@"
                CREATE INDEX idx_posts_user_id ON posts(user_id);
                CREATE INDEX idx_posts_created_at ON posts(created_at)");

            Console.WriteLine("✓ Created complex schema with indexes");

            // Insert test data in a transaction
            var testOps = new[]
            {
                "INSERT INTO users (name, email) VALUES ('Alice', 'alice@example.com')",
                "INSERT INTO users (name, email) VALUES ('Bob', 'bob@example.com')",
                "INSERT INTO users (name, email) VALUES ('Charlie', 'charlie@example.com')",
                "INSERT INTO posts (user_id, title, content) VALUES (1, 'First Post', 'Hello world!')",
                "INSERT INTO posts (user_id, title, content) VALUES (1, 'Second Post', 'Another post')",
                "INSERT INTO posts (user_id, title, content) VALUES (2, 'Bob''s Post', 'Bob writes something')"
            };

            await database.ExecuteTransactionAsync(testOps);
            Console.WriteLine("✓ Inserted test data");

            // Get and display statistics
            var stats = database.GetStatistics();
            Console.WriteLine("✓ Database Statistics:");
            Console.WriteLine($"   • File: {stats.Filename}");
            Console.WriteLine($"   • Size: {stats.DatabaseSize} pages ({stats.DatabaseSize * stats.PageSize} bytes)");
            Console.WriteLine($"   • Change counter: {stats.ChangeCounter}");
            Console.WriteLine($"   • Transaction state: {stats.TransactionState}");
            Console.WriteLine($"   • Pager cache hits: {stats.PagerStatistics.CacheHits}");
            Console.WriteLine($"   • Pager cache misses: {stats.PagerStatistics.CacheMisses}");
            Console.WriteLine($"   • B-tree pages cached: {stats.BTreeStatistics.CachedPages}");
            Console.WriteLine($"   • Active cursors: {stats.ActiveStatementCount}");

            // Run integrity check
            var integrityPassed = await database.CheckIntegrityAsync();
            Console.WriteLine($"✓ Database integrity check: {(integrityPassed ? "PASSED" : "FAILED")}");

            // Run analyze for query optimization
            var analyzePassed = await database.AnalyzeAsync();
            Console.WriteLine($"✓ Database analyze: {(analyzePassed ? "COMPLETED" : "FAILED")}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates performance characteristics
        /// </summary>
        private static async Task DemonstratePerformance(string tempDir)
        {
            Console.WriteLine("⚡ Performance Demo:");
            Console.WriteLine("-------------------");

            var dbFile = Path.Combine(tempDir, "performance_demo.db");

            using var database = await DatabaseFactory.CreateDatabaseAsync(dbFile, cacheSize: 1000);

            // Create performance test table
            await database.ExecuteAsync(@"
                CREATE TABLE perf_test (
                    id INTEGER PRIMARY KEY,
                    data TEXT,
                    number INTEGER,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )");

            Console.WriteLine("✓ Performance testing with 10,000 records...");

            var startTime = DateTime.UtcNow;

            // Insert many records
            using (var transaction = await database.BeginWriteTransactionAsync())
            {
                for (int i = 0; i < 10000; i++)
                {
                    await database.ExecuteAsync(
                        "INSERT INTO perf_test (data, number) VALUES (?, ?)",
                        new Dictionary<string, object>
                        {
                            ["?"] = $"Test data {i}",
                            ["?"] = i
                        });
                }

                await database.CommitAsync();
            }

            var insertTime = DateTime.UtcNow - startTime;
            Console.WriteLine($"✓ Inserted 10,000 records in {insertTime.TotalMilliseconds:F1}ms");

            // Query performance test
            startTime = DateTime.UtcNow;

            var result = await database.ExecuteAsync("SELECT COUNT(*) FROM perf_test WHERE number > 5000");
            var count = Convert.ToInt32(result.FirstValue);

            var queryTime = DateTime.UtcNow - startTime;
            Console.WriteLine($"✓ Queried {count} matching records in {queryTime.TotalMilliseconds:F1}ms");

            // Prepared statement performance test
            startTime = DateTime.UtcNow;

            using var stmt = await database.PrepareAsync("SELECT data FROM perf_test WHERE number = ?");
            var foundRecords = 0;

            for (int i = 0; i < 100; i++)
            {
                var searchResult = await stmt.ExecuteAsync(new Dictionary<string, object> { ["?"] = i * 100 });
                if (searchResult.HasRows)
                    foundRecords++;
            }

            var prepTime = DateTime.UtcNow - startTime;
            Console.WriteLine($"✓ Executed 100 prepared statement queries in {prepTime.TotalMilliseconds:F1}ms");
            Console.WriteLine($"✓ Found {foundRecords} matching records");

            // Get final statistics
            var finalStats = database.GetStatistics();
            Console.WriteLine($"✓ Final database size: {finalStats.DatabaseSize} pages");

            Console.WriteLine();
        }
    }
}