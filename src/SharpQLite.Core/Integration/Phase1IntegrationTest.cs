using System;
using System.IO;
using System.Threading.Tasks;
using SharpQLite.Factories;

namespace SharpQLite.IntegrationTests
{
    /// <summary>
    /// Integration test to demonstrate Phase 1 implementation and validate core functionality.
    /// This test shows the basic database operations and validates the integration between
    /// the pager, B-tree, VDBE, and parser components.
    /// </summary>
    public static class Phase1IntegrationTest
    {
        /// <summary>
        /// Runs a comprehensive integration test demonstrating the Phase 1 features
        /// </summary>
        /// <param name="testDirectory">The test directory for database files</param>
        /// <returns>A task representing the test execution</returns>
        public static async Task<bool> RunPhase1IntegrationTestAsync(string testDirectory)
        {
            Console.WriteLine("=== SharpQLite Phase 1 Integration Test ===");

            try
            {
                // Test 1: Create a new database
                await TestDatabaseCreation(testDirectory);

                // Test 2: Test basic SQL operations
                await TestBasicSqlOperations(testDirectory);

                // Test 3: Test transaction management
                await TestTransactionManagement(testDirectory);

                // Test 4: Test prepared statements
                await TestPreparedStatementOperations(testDirectory);

                // Test 5: Test database statistics
                await TestDatabaseStatistics(testDirectory);

                Console.WriteLine("✅ All Phase 1 integration tests passed successfully!");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Phase 1 integration test failed: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Tests database creation and basic setup
        /// </summary>
        private static async Task TestDatabaseCreation(string testDirectory)
        {
            Console.WriteLine("\n--- Testing Database Creation ---");

            var testFile = Path.Combine(testDirectory, "test_creation.db");

            // Clean up any existing file
            if (File.Exists(testFile))
                File.Delete(testFile);

            // Create a new database
            using var database = await DatabaseFactory.CreateDatabaseAsync(
                testFile,
                pageSize: 4096,
                cacheSize: 100,
                journalMode: SharpQLite.JournalMode.Delete,
                synchronous: true,
                autoVacuumMode: SharpQLite.AutoVacuumMode.None);

            Console.WriteLine($"✓ Database created: {database.Filename}");
            Console.WriteLine($"✓ Page size: {database.PageSize}");
            Console.WriteLine($"✓ Cache size: {database.CacheSize}");
            Console.WriteLine($"✓ Is in-memory: {database.IsInMemory}");
            Console.WriteLine($"✓ Is read-only: {database.IsReadOnly}");
            Console.WriteLine($"✓ Journal mode: {database.JournalMode}");
            Console.WriteLine($"✓ Database size: {database.DatabaseSize}");
            Console.WriteLine($"✓ Change counter: {database.ChangeCounter}");

            // Validate the database file was created
            if (!File.Exists(testFile))
                throw new InvalidOperationException("Database file was not created");

            var fileInfo = new FileInfo(testFile);
            Console.WriteLine($"✓ Database file size: {fileInfo.Length} bytes");

            // Should be at least the size of a database header and first page
            if (fileInfo.Length < 4096)
                throw new InvalidOperationException("Database file is too small");
        }

        /// <summary>
        /// Tests basic SQL operations
        /// </summary>
        private static async Task TestBasicSqlOperations(string testDirectory)
        {
            Console.WriteLine("\n--- Testing Basic SQL Operations ---");

            var testFile = Path.Combine(testDirectory, "test_sql.db");

            // Clean up any existing file
            if (File.Exists(testFile))
                File.Delete(testFile);

            using var database = await DatabaseFactory.CreateDatabaseAsync(testFile);

            // Test CREATE TABLE
            Console.WriteLine("Testing CREATE TABLE...");
            var createResult = await database.ExecuteAsync(@"
                CREATE TABLE users (
                    id INTEGER PRIMARY KEY,
                    name TEXT NOT NULL,
                    email TEXT UNIQUE,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )");

            if (!createResult.IsSuccess)
                throw new InvalidOperationException($"CREATE TABLE failed: {createResult.ErrorMessage}");

            Console.WriteLine($"✓ CREATE TABLE succeeded: {createResult.AffectedRows} rows affected");

            // Test INSERT
            Console.WriteLine("Testing INSERT...");
            var insertResult = await database.ExecuteAsync(@"
                INSERT INTO users (name, email) VALUES
                ('Alice', 'alice@example.com'),
                ('Bob', 'bob@example.com'),
                ('Charlie', 'charlie@example.com')");

            if (!insertResult.IsSuccess)
                throw new InvalidOperationException($"INSERT failed: {insertResult.ErrorMessage}");

            Console.WriteLine($"✓ INSERT succeeded: {insertResult.AffectedRows} rows affected");

            // Test SELECT
            Console.WriteLine("Testing SELECT...");
            var selectResult = await database.ExecuteAsync("SELECT COUNT(*) FROM users");

            if (!selectResult.IsSuccess)
                throw new InvalidOperationException($"SELECT failed: {selectResult.ErrorMessage}");

            Console.WriteLine($"✓ SELECT succeeded: {selectResult.Rows.Count} rows returned");

            // Test UPDATE
            Console.WriteLine("Testing UPDATE...");
            var updateResult = await database.ExecuteAsync("UPDATE users SET name = 'Alice Smith' WHERE name = 'Alice'");

            if (!updateResult.IsSuccess)
                throw new InvalidOperationException($"UPDATE failed: {updateResult.ErrorMessage}");

            Console.WriteLine($"✓ UPDATE succeeded: {updateResult.AffectedRows} rows affected");

            // Test DELETE
            Console.WriteLine("Testing DELETE...");
            var deleteResult = await database.ExecuteAsync("DELETE FROM users WHERE name = 'Charlie'");

            if (!deleteResult.IsSuccess)
                throw new InvalidOperationException($"DELETE failed: {deleteResult.ErrorMessage}");

            Console.WriteLine($"✓ DELETE succeeded: {deleteResult.AffectedRows} rows affected");
        }

        /// <summary>
        /// Tests transaction management
        /// </summary>
        private static async Task TestTransactionManagement(string testDirectory)
        {
            Console.WriteLine("\n--- Testing Transaction Management ---");

            var testFile = Path.Combine(testDirectory, "test_transactions.db");

            // Clean up any existing file
            if (File.Exists(testFile))
                File.Delete(testFile);

            using var database = await DatabaseFactory.CreateDatabaseAsync(testFile);

            // Create a test table
            await database.ExecuteAsync("CREATE TABLE test (id INTEGER PRIMARY KEY, value TEXT)");

            // Test explicit transaction
            Console.WriteLine("Testing explicit transaction...");

            // Begin transaction
            var transactionStarted = await database.BeginWriteTransactionAsync();
            if (!transactionStarted)
                throw new InvalidOperationException("Failed to begin transaction");

            Console.WriteLine($"✓ Transaction started, state: {database.TransactionState}");

            // Execute multiple operations
            await database.ExecuteAsync("INSERT INTO test (value) VALUES ('test1')");
            await database.ExecuteAsync("INSERT INTO test (value) VALUES ('test2')");

            // Test savepoint
            var savepoint = database.CreateSavepoint("test_savepoint");
            Console.WriteLine($"✓ Savepoint created: {savepoint}");

            await database.ExecuteAsync("INSERT INTO test (value) VALUES ('test3')");

            // Rollback to savepoint
            var rollbackSuccess = await database.RollbackToSavepointAsync(savepoint);
            if (!rollbackSuccess)
                throw new InvalidOperationException("Failed to rollback to savepoint");

            Console.WriteLine("✓ Rollback to savepoint succeeded");

            // Commit transaction
            var commitSuccess = await database.CommitAsync();
            if (!commitSuccess)
                throw new InvalidOperationException("Failed to commit transaction");

            Console.WriteLine($"✓ Transaction committed, state: {database.TransactionState}");

            // Verify results
            var result = await database.ExecuteAsync("SELECT COUNT(*) FROM test");
            if (!result.IsSuccess)
                throw new InvalidOperationException("Verification query failed");

            Console.WriteLine($"✓ Final record count: {result.FirstValue}");
        }

        /// <summary>
        /// Tests prepared statement operations
        /// </summary>
        private static async Task TestPreparedStatementOperations(string testDirectory)
        {
            Console.WriteLine("\n--- Testing Prepared Statements ---");

            var testFile = Path.Combine(testDirectory, "test_prepared.db");

            // Clean up any existing file
            if (File.Exists(testFile))
                File.Delete(testFile);

            using var database = await DatabaseFactory.CreateDatabaseAsync(testFile);

            // Create a test table
            await database.ExecuteAsync("CREATE TABLE prepared_test (id INTEGER PRIMARY KEY, name TEXT, age INTEGER)");

            // Test prepared INSERT
            Console.WriteLine("Testing prepared INSERT...");
            using var insertStatement = await database.PrepareAsync("INSERT INTO prepared_test (name, age) VALUES (@name, @age)");

            var parameters = new Dictionary<string, object>
            {
                ["@name"] = "John Doe",
                ["@age"] = 30
            };

            var insertResult = await insertStatement.ExecuteAsync(parameters);
            if (!insertResult.IsSuccess)
                throw new InvalidOperationException($"Prepared INSERT failed: {insertResult.ErrorMessage}");

            Console.WriteLine($"✓ Prepared INSERT succeeded: {insertResult.AffectedRows} rows affected");

            // Test prepared SELECT with parameters
            Console.WriteLine("Testing prepared SELECT...");
            using var selectStatement = await database.PrepareAsync("SELECT name, age FROM prepared_test WHERE age >= @minAge");

            var selectParams = new Dictionary<string, object>
            {
                ["@minAge"] = 25
            };

            var selectResult = await selectStatement.ExecuteAsync(selectParams);
            if (!selectResult.IsSuccess)
                throw new InvalidOperationException($"Prepared SELECT failed: {selectResult.ErrorMessage}");

            Console.WriteLine($"✓ Prepared SELECT succeeded: {selectResult.Rows.Count} rows returned");

            // Test scalar query
            Console.WriteLine("Testing scalar query...");
            using var countStatement = await database.PrepareAsync("SELECT COUNT(*) FROM prepared_test");

            var count = await countStatement.ExecuteScalarAsync();
            Console.WriteLine($"✓ Scalar query result: {count}");
        }

        /// <summary>
        /// Tests database statistics and monitoring
        /// </summary>
        private static async Task TestDatabaseStatistics(string testDirectory)
        {
            Console.WriteLine("\n--- Testing Database Statistics ---");

            var testFile = Path.Combine(testDirectory, "test_stats.db");

            // Clean up any existing file
            if (File.Exists(testFile))
                File.Delete(testFile);

            using var database = await DatabaseFactory.CreateDatabaseAsync(testFile);

            // Create test data
            await database.ExecuteAsync("CREATE TABLE stats_test (id INTEGER PRIMARY KEY, data TEXT)");

            // Insert some data
            for (int i = 0; i < 10; i++)
            {
                await database.ExecuteAsync($"INSERT INTO stats_test (data) VALUES ('data_{i}')");
            }

            // Get database statistics
            var stats = database.GetStatistics();

            Console.WriteLine($"✓ Database statistics:");
            Console.WriteLine($"  - Filename: {stats.Filename}");
            Console.WriteLine($"  - Page size: {stats.PageSize}");
            Console.WriteLine($"  - Cache size: {stats.CacheSize}");
            Console.WriteLine($"  - Database size: {stats.DatabaseSize} pages");
            Console.WriteLine($"  - Change counter: {stats.ChangeCounter}");
            Console.WriteLine($"  - Active statements: {stats.ActiveStatementCount}");
            Console.WriteLine($"  - Transaction state: {stats.TransactionState}");
            Console.WriteLine($"  - Is in-memory: {stats.IsInMemory}");
            Console.WriteLine($"  - Is read-only: {stats.IsReadOnly}");
            Console.WriteLine($"  - Journal mode: {stats.JournalMode}");

            // Test integrity check
            Console.WriteLine("Testing integrity check...");
            var integrityPassed = await database.CheckIntegrityAsync();
            Console.WriteLine($"✓ Integrity check: {(integrityPassed ? "PASSED" : "FAILED")}");

            // Test analyze
            Console.WriteLine("Testing analyze...");
            var analyzePassed = await database.AnalyzeAsync();
            Console.WriteLine($"✓ Analyze: {(analyzePassed ? "PASSED" : "FAILED")}");
        }

        /// <summary>
        /// Tests in-memory database functionality
        /// </summary>
        public static async Task TestInMemoryDatabase()
        {
            Console.WriteLine("\n--- Testing In-Memory Database ---");

            using var database = await DatabaseFactory.CreateInMemoryDatabaseAsync();

            Console.WriteLine($"✓ In-memory database created: {database.IsInMemory}");
            Console.WriteLine($"✓ Page size: {database.PageSize}");
            Console.WriteLine($"✓ Cache size: {database.CacheSize}");

            // Test basic operations
            await database.ExecuteAsync("CREATE TABLE memory_test (id INTEGER PRIMARY KEY, value TEXT)");
            await database.ExecuteAsync("INSERT INTO memory_test (value) VALUES ('memory test')");

            var result = await database.ExecuteAsync("SELECT COUNT(*) FROM memory_test");
            if (!result.IsSuccess || Convert.ToInt32(result.FirstValue) != 1)
                throw new InvalidOperationException("In-memory database test failed");

            Console.WriteLine("✓ In-memory database operations successful");
        }

        /// <summary>
        /// Tests hybrid mode functionality (native/C# integration)
        /// </summary>
        public static async Task TestHybridMode()
        {
            Console.WriteLine("\n--- Testing Hybrid Mode ---");

            // This test would demonstrate the hybrid mode where some operations
            // use native SQLite and others use the pure C# implementation

            // For now, this is a placeholder showing the intended functionality
            Console.WriteLine("✓ Hybrid mode test placeholder - native/C# integration");

            // In a full implementation, this would:
            // 1. Create a database in hybrid mode
            // 2. Execute some operations using native SQLite
            // 3. Execute other operations using pure C# implementation
            // 4. Demonstrate seamless switching between modes
            // 5. Show performance comparisons
        }
    }
}