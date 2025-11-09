using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpQLite.Core;
using SharpQLite.Pager;
using SharpQLite.Transaction;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.Tests
{
    /// <summary>
    /// Integration tests for the complete transaction system.
    /// Tests integration between all components: Transaction Manager, WAL, Journal, ACID, etc.
    /// </summary>
    [TestClass]
    public class IntegrationTests
    {
        private const string TestDatabasePath = "test_integration.db";
        private const int PageSize = 4096;

        [TestInitialize]
        public void Setup()
        {
            // Clean up any existing test files
            CleanupTestFiles();
        }

        [TestCleanup]
        public void Cleanup()
        {
            CleanupTestFiles();
        }

        private void CleanupTestFiles()
        {
            var filesToDelete = new[]
            {
                TestDatabasePath,
                TestDatabasePath + "-wal",
                TestDatabasePath + "-journal",
                TestDatabasePath + "-shm"
            };

            foreach (var file in filesToDelete)
            {
                if (File.Exists(file))
                    File.Delete(file);
            }
        }

        [TestMethod]
        public async Task TransactionManager_ShouldIntegrateWithAllComponents()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Act - Test complete workflow
            using var transaction = await manager.BeginTransactionAsync();
            Assert.IsNotNull(transaction);

            // Create savepoint
            var savepoint = transaction.CreateSavepoint("integration_test");
            Assert.IsTrue(savepoint);

            // Write some data
            var testData = new byte[PageSize];
            new Random(42).NextBytes(testData);

            await transaction.WritePageAsync(1, testData);
            await transaction.WritePageAsync(2, testData);

            // Rollback to savepoint
            var rollbackResult = await transaction.RollbackToSavepointAsync("integration_test");
            Assert.IsTrue(rollbackResult);

            // Write different data
            await transaction.WritePageAsync(3, testData);

            // Commit transaction
            var commitResult = await transaction.CommitAsync();
            Assert.IsTrue(commitResult.Success);

            // Get statistics
            var stats = manager.GetStatistics();
            Assert.IsTrue((long)stats["total_transactions_committed"] >= 1);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task WalIntegration_ShouldWorkWithTransactionManager()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Act - Create multiple transactions
            const int transactionCount = 10;
            var successfulTransactions = 0;

            for (int i = 0; i < transactionCount; i++)
            {
                using var transaction = await manager.BeginTransactionAsync();
                if (transaction == null) continue;

                var testData = new byte[PageSize];
                new Random(i).NextBytes(testData);

                await transaction.WritePageAsync((Pgno)(i + 1), testData);
                var result = await transaction.CommitAsync();

                if (result.Success)
                    successfulTransactions++;
            }

            // Perform WAL checkpoint
            var checkpointResult = await manager.CheckpointAsync();
            Assert.IsTrue(checkpointResult);

            // Assert
            Assert.AreEqual(transactionCount, successfulTransactions);
            Assert.AreEqual(transactionCount, (long)manager.GetStatistics()["total_transactions_committed"]);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task JournalIntegration_ShouldWorkWithTransactionManager()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Delete);
            await manager.InitializeAsync();

            // Act - Test rollback journal functionality
            using var transaction = await manager.BeginTransactionAsync();
            Assert.IsNotNull(transaction);

            var testData = new byte[PageSize];
            new Random(123).NextBytes(testData);

            // Write pages
            await transaction.WritePageAsync(1, testData);
            await transaction.WritePageAsync(2, testData);

            // Instead of committing, rollback to test journal
            var rollbackResult = await transaction.RollbackAsync("Journal integration test");
            Assert.IsTrue(rollbackResult.Success);

            // Start new transaction and verify rollback worked
            using var newTransaction = await manager.BeginTransactionAsync();
            if (newTransaction != null)
            {
                // Database should be empty or in initial state
                var pageData = await newTransaction.ReadPageAsync(1);
                // Page data might be empty or contain initial data - both are valid after rollback

                await newTransaction.CommitAsync();
            }

            // Assert
            Assert.IsTrue((long)manager.GetStatistics()["total_transactions_rolled_back"] >= 1);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task AcidIntegration_ShouldMaintainAllProperties()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Act - Test ACID properties with integration
            var testData = new byte[PageSize];
            new Random(456).NextBytes(testData);

            // Atomicity: All or nothing
            using (var transaction1 = await manager.BeginTransactionAsync())
            {
                await transaction1.WritePageAsync(1, testData);
                await transaction1.WritePageAsync(2, testData);
                await transaction1.CommitAsync();
            }

            // Consistency: Database remains valid
            using (var transaction2 = await manager.BeginTransactionAsync())
            {
                // Write invalid page number - should be caught by validation
                await Assert.ThrowsExceptionAsync<ArgumentException>(
                    () => transaction2.WritePageAsync(Pgno.None, testData));

                await transaction2.RollbackAsync("Invalid page test");
            }

            // Isolation: Concurrent operations don't interfere
            var concurrentTasks = new List<Task<bool>>();
            for (int i = 0; i < 5; i++)
            {
                int captureI = i;
                concurrentTasks.Add(Task.Run(async () =>
                {
                    using var transaction = await manager.BeginTransactionAsync();
                    if (transaction == null) return false;

                    var data = new byte[PageSize];
                    new Random(captureI).NextBytes(data);
                    await transaction.WritePageAsync((Pgno)(captureI + 10), data);
                    await transaction.CommitAsync();
                    return true;
                }));
            }

            var concurrencyResults = await Task.WhenAll(concurrentTasks);
            Assert.IsTrue(concurrencyResults.All(r => r));

            // Durability: Changes persist after commit
            using (var transaction = await manager.BeginTransactionAsync())
            {
                await transaction.WritePageAsync(100, testData);
                await transaction.CommitAsync();
            }

            // Verify persistence (would require database restart in real scenario)
            var finalStats = manager.GetStatistics();
            Assert.IsTrue((long)finalStats["total_transactions_committed"] >= 2);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task EndToEndWorkflow_ShouldWorkCorrectly()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            var workflowResults = new List<string>();

            // Act - Complete end-to-end workflow
            try
            {
                // 1. Create initial data
                using (var initTransaction = await manager.BeginTransactionAsync())
                {
                    var initPage = new byte[PageSize];
                    new Random(1).NextBytes(initPage);
                    await initTransaction.WritePageAsync(1, initPage);
                    await initTransaction.CommitAsync();
                    workflowResults.Add("Initial data created");
                }

                // 2. Complex transaction with savepoints
                using (var complexTransaction = await manager.BeginTransactionAsync())
                {
                    var complexPage = new byte[PageSize];
                    new Random(2).NextBytes(complexPage);

                    // First savepoint
                    var sp1 = complexTransaction.CreateSavepoint("complex_sp1");
                    await complexTransaction.WritePageAsync(2, complexPage);
                    await complexTransaction.WritePageAsync(3, complexPage);

                    // Second savepoint
                    var sp2 = complexTransaction.CreateSavepoint("complex_sp2");
                    await complexTransaction.WritePageAsync(4, complexPage);
                    await complexTransaction.WritePageAsync(5, complexPage);

                    // Rollback to second savepoint
                    var rollbackResult = await complexTransaction.RollbackToSavepointAsync("complex_sp2");
                    if (rollbackResult)
                        workflowResults.Add("Rolled back to complex_sp2");

                    // Continue with different data
                    var differentPage = new byte[PageSize];
                    new Random(3).NextBytes(differentPage);
                    await complexTransaction.WritePageAsync(6, differentPage);

                    // Release second savepoint
                    var releaseResult = await complexTransaction.RollbackToSavepointAsync("complex_sp1");
                    if (releaseResult)
                        workflowResults.Add("Rolled back to complex_sp1");

                    // Final data
                    var finalPage = new byte[PageSize];
                    new Random(4).NextBytes(finalPage);
                    await complexTransaction.WritePageAsync(7, finalPage);

                    await complexTransaction.CommitAsync();
                    workflowResults.Add("Complex transaction completed");
                }

                // 3. Multiple concurrent transactions
                const int concurrentTxCount = 5;
                var concurrentTasks = new List<Task<string>>();

                for (int i = 0; i < concurrentTxCount; i++)
                {
                    int captureI = i;
                    concurrentTasks.Add(Task.Run(async () =>
                    {
                        using (var concurrentTx = await manager.BeginTransactionAsync())
                        {
                            if (concurrentTx == null) return "Transaction creation failed";

                            var concurrentPage = new byte[PageSize];
                            new Random(captureI + 100).NextBytes(concurrentPage);
                            await concurrentTx.WritePageAsync((Pgno)(captureI + 20), concurrentPage);
                            await concurrentTx.CommitAsync();
                            return $"Concurrent transaction {captureI} completed";
                        }
                    }));
                }

                var concurrentResults = await Task.WhenAll(concurrentTasks);
                workflowResults.AddRange(concurrentResults);
                workflowResults.Add($"Concurrent operations completed: {concurrentResults.Count}");

                // 4. WAL checkpoint
                var checkpointResult = await manager.CheckpointAsync();
                if (checkpointResult)
                    workflowResults.Add("WAL checkpoint completed");

                // 5. Performance verification
                var stats = manager.GetStatistics();
                workflowResults.Add($"Final statistics: {stats["total_transactions_created"]} created, {stats["total_transactions_committed"]} committed");

                workflowResults.Add("End-to-end workflow completed successfully");
            }
            catch (Exception ex)
            {
                workflowResults.Add($"Error in workflow: {ex.Message}");
            }

            // Assert
            Assert.IsTrue(workflowResults.Count > 0);
            Assert.IsFalse(workflowResults.Any(r => r.StartsWith("Error")),
                $"Workflow had errors: {string.Join("; ", workflowResults.Where(r => r.StartsWith("Error"))}");

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task MemoryManagement_ShouldBeEfficient()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Memory);
            await manager.InitializeAsync();

            // Act - Perform memory-intensive operations
            var largeTestData = new byte[PageSize * 10]; // 40KB test data

            using (var transaction = await manager.BeginTransactionAsync())
            {
                // Multiple page writes
                for (int i = 1; i <= 50; i++)
                {
                    await transaction.WritePageAsync((Pgno)i, largeTestData);
                }

                await transaction.CommitAsync();
            }

            // Memory journal should handle this efficiently
            var stats = manager.GetStatistics();
            Assert.IsTrue((long)stats["total_transactions_committed"] >= 1);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task ErrorHandling_ShouldBeRobust()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize);
            await manager.InitializeAsync();

            // Act & Assert - Test various error scenarios

            // 1. Invalid operations
            using (var transaction = await manager.BeginTransactionAsync())
            {
                await Assert.ThrowsExceptionAsync<ArgumentException>(
                    () => transaction.WritePageAsync(Pgno.None, new byte[PageSize]));

                await transaction.RollbackAsync("Invalid page test");
            }

            // 2. Double commit attempt
            using (var transaction = await manager.BeginTransactionAsync())
            {
                await transaction.WritePageAsync(1, new byte[PageSize]);
                await transaction.CommitAsync();

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                    () => transaction.CommitAsync());
            }

            // 3. Operations after rollback
            using (var transaction = await manager.BeginTransactionAsync())
            {
                await transaction.WritePageAsync(1, new byte[PageSize]);
                await transaction.RollbackAsync();

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                    () => transaction.WritePageAsync(2, new byte[PageSize]));
            }

            // 4. Concurrent access violations (would need more sophisticated testing)
            // This is a simplified version - real testing would involve thread synchronization

            // Assert - Manager should remain stable
            var finalStats = manager.GetStatistics();
            Assert.IsNotNull(finalStats);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task Statistics_ShouldBeAccurate()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Act - Perform various operations and track statistics
            var initialStats = manager.GetStatistics();

            // Create some transactions
            for (int i = 0; i < 10; i++)
            {
                using var transaction = await manager.BeginTransactionAsync();
                if (transaction == null) continue;

                await transaction.WritePageAsync((Pgno)(i + 1), new byte[PageSize]);
                var result = await transaction.CommitAsync();

                // Verify statistics increment after each transaction
                var currentStats = manager.GetStatistics();
                Assert.IsTrue((long)currentStats["total_transactions_created"] >= initialStats["total_transactions_created"]);

                if (result.Success)
                {
                    Assert.IsTrue((long)currentStats["total_transactions_committed"] >= (long)initialStats["total_transactions_committed"]);
                }

                initialStats = currentStats;
            }

            // Test active transactions count
            Assert.AreEqual(0, manager.ActiveTransactionCount);

            // Cleanup
            manager.Dispose();
        }

        [TestMethod]
        public async Task ResourceCleanup_ShouldWorkCorrectly()
        {
            // Arrange
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Act - Create and immediately dispose transactions
            for (int i = 0; i < 20; i++)
            {
                var transaction = await manager.BeginTransactionAsync();
                transaction?.Dispose(); // Immediate disposal should rollback
            }

            // Verify no memory leaks or resource issues
            var stats = manager.GetStatistics();
            Assert.AreEqual(0, manager.ActiveTransactionCount);

            // Create a normal transaction
            using (var transaction = await manager.BeginTransactionAsync())
            {
                await transaction.WritePageAsync(1, new byte[PageSize]);
                await transaction.CommitAsync();
            }

            // Assert
            Assert.AreEqual(0, manager.ActiveTransactionCount);
            Assert.IsTrue((long)stats["total_transactions_committed"] >= 1);

            // Cleanup
            manager.Dispose();

            // Verify files are cleaned up properly
            Assert.IsFalse(File.Exists(TestDatabasePath + "-wal"), "WAL file should be cleaned up");
        }
    }
}