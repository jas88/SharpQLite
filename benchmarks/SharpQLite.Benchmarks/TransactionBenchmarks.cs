using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using SharpQLite.Core;
using SharpQLite.Pager;
using SharpQLite.Transaction;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Benchmarks
{
    /// <summary>
    /// Performance benchmarks for SharpQLite transaction system.
    /// Tests throughput, latency, and memory usage patterns.
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob]
    public class TransactionBenchmarks
    {
        private const string TestDatabasePath = "test_transactions.db";
        private const int PageSize = 4096;
        private const int TestPageCount = 1000;

        private TransactionManager? _transactionManager;
        private byte[] _testPageData;
        private List<Pgno> _testPages;

        [GlobalSetup]
        public void Setup()
        {
            // Clean up any existing test database
            if (File.Exists(TestDatabasePath))
                File.Delete(TestDatabasePath);

            if (File.Exists(TestDatabasePath + "-wal"))
                File.Delete(TestDatabasePath + "-wal");

            if (File.Exists(TestDatabasePath + "-journal"))
                File.Delete(TestDatabasePath + "-journal");

            // Initialize test data
            _testPageData = new byte[PageSize];
            new Random(42).NextBytes(_testPageData);

            _testPages = new List<Pgno>();
            for (int i = 1; i <= TestPageCount; i++)
            {
                _testPages.Add(i);
            }
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            _transactionManager?.Dispose();

            // Clean up test files
            if (File.Exists(TestDatabasePath))
                File.Delete(TestDatabasePath);

            if (File.Exists(TestDatabasePath + "-wal"))
                File.Delete(TestDatabasePath + "-wal");

            if (File.Exists(TestDatabasePath + "-journal"))
                File.Delete(TestDatabasePath + "-journal");
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> SingleTransactionCommit(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            using var transaction = await _transactionManager!.BeginTransactionAsync();
            if (transaction == null) return false;

            // Write a few pages
            for (int i = 0; i < 10; i++)
            {
                await transaction.WritePageAsync(_testPages[i], _testPageData);
            }

            var result = await transaction.CommitAsync();
            return result.Success;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<int> MultipleSmallTransactions(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            var committedCount = 0;
            const int transactionCount = 100;

            for (int i = 0; i < transactionCount; i++)
            {
                using var transaction = await _transactionManager!.BeginTransactionAsync();
                if (transaction == null) continue;

                // Write one page
                await transaction.WritePageAsync(_testPages[i % _testPages.Count], _testPageData);

                var result = await transaction.CommitAsync();
                if (result.Success) committedCount++;
            }

            return committedCount;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> LargeTransaction(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            using var transaction = await _transactionManager!.BeginTransactionAsync();
            if (transaction == null) return false;

            // Write many pages
            foreach (var page in _testPages)
            {
                await transaction.WritePageAsync(page, _testPageData);
            }

            var result = await transaction.CommitAsync();
            return result.Success;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> TransactionWithRollback(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            using var transaction = await _transactionManager!.BeginTransactionAsync();
            if (transaction == null) return false;

            // Write some pages
            for (int i = 0; i < 50; i++)
            {
                await transaction.WritePageAsync(_testPages[i], _testPageData);
            }

            // Rollback instead of commit
            var result = await transaction.RollbackAsync("Benchmark rollback");
            return result.Success;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> ConcurrentTransactions(int concurrency)
        {
            await SetupTransactionManager(Pager.JournalMode.Wal);

            var tasks = new List<Task<bool>>();
            const int transactionsPerTask = 20;

            for (int t = 0; t < concurrency; t++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    var successCount = 0;
                    for (int i = 0; i < transactionsPerTask; i++)
                    {
                        using var transaction = await _transactionManager!.BeginTransactionAsync();
                        if (transaction == null) continue;

                        var pageIndex = (t * transactionsPerTask + i) % _testPages.Count;
                        await transaction.WritePageAsync(_testPages[pageIndex], _testPageData);

                        var result = await transaction.CommitAsync();
                        if (result.Success) successCount++;
                    }
                    return successCount == transactionsPerTask;
                }));
            }

            var results = await Task.WhenAll(tasks);
            return results.All(r => r);
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> SavepointOperations(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            using var transaction = await _transactionManager!.BeginTransactionAsync();
            if (transaction == null) return false;

            // Create savepoint
            var savepoint1 = transaction.CreateSavepoint("sp1");

            // Write some pages
            for (int i = 0; i < 10; i++)
            {
                await transaction.WritePageAsync(_testPages[i], _testPageData);
            }

            // Create another savepoint
            var savepoint2 = transaction.CreateSavepoint("sp2");

            // Write more pages
            for (int i = 10; i < 20; i++)
            {
                await transaction.WritePageAsync(_testPages[i], _testPageData);
            }

            // Rollback to first savepoint
            var rollbackSuccess = await transaction.RollbackToSavepointAsync("sp1");
            if (!rollbackSuccess) return false;

            // Write some different pages
            for (int i = 20; i < 30; i++)
            {
                await transaction.WritePageAsync(_testPages[i], _testPageData);
            }

            var result = await transaction.CommitAsync();
            return result.Success;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<bool> WalCheckpoint()
        {
            await SetupTransactionManager(Pager.JournalMode.Wal);

            // Create some transactions to generate WAL data
            for (int i = 0; i < 10; i++)
            {
                using var transaction = await _transactionManager!.BeginTransactionAsync();
                if (transaction == null) continue;

                await transaction.WritePageAsync(_testPages[i], _testPageData);
                await transaction.CommitAsync();
            }

            // Perform checkpoint
            var checkpointSuccess = await _transactionManager!.CheckpointAsync();
            return checkpointSuccess;
        }

        [Benchmark]
        [Arguments(Pager.JournalMode.Delete)]
        [Arguments(Pager.JournalMode.Wal)]
        public async Task<long> ReadOperations(Pager.JournalMode journalMode)
        {
            await SetupTransactionManager(journalMode);

            // First write some data
            using (var writeTxn = await _transactionManager!.BeginTransactionAsync())
            {
                if (writeTxn != null)
                {
                    for (int i = 0; i < 100; i++)
                    {
                        await writeTxn.WritePageAsync(_testPages[i], _testPageData);
                    }
                    await writeTxn.CommitAsync();
                }
            }

            // Now read operations
            long totalBytesRead = 0;
            const int readOperations = 1000;

            using var transaction = await _transactionManager!.BeginTransactionAsync(
                TransactionOptions.ReadOnly);

            if (transaction != null)
            {
                for (int i = 0; i < readOperations; i++)
                {
                    var pageData = await transaction.ReadPageAsync(_testPages[i % _testPages.Count]);
                    if (pageData.HasValue)
                    {
                        totalBytesRead += pageData.Value.Length;
                    }
                }
            }

            return totalBytesRead;
        }

        [Benchmark]
        [Arguments(IsolationLevel.ReadUncommitted)]
        [Arguments(IsolationLevel.ReadCommitted)]
        [Arguments(IsolationLevel.RepeatableRead)]
        [Arguments(IsolationLevel.Serializable)]
        public async Task<bool> IsolationLevelTest(IsolationLevel isolationLevel)
        {
            await SetupTransactionManager(Pager.JournalMode.Wal);

            var options = new TransactionOptions
            {
                IsolationLevel = isolationLevel,
                AccessMode = TransactionAccessMode.ReadWrite
            };

            using var transaction = await _transactionManager!.BeginTransactionAsync(options);
            if (transaction == null) return false;

            // Perform some read/write operations
            for (int i = 0; i < 50; i++)
            {
                // Read
                var pageData = await transaction.ReadPageAsync(_testPages[i]);

                // Write
                await transaction.WritePageAsync(_testPages[i + 50], _testPageData);
            }

            var result = await transaction.CommitAsync();
            return result.Success;
        }

        [Benchmark]
        public async Task<TransactionManager.RecoveryResult> RecoveryTest()
        {
            // Create a transaction manager
            var manager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await manager.InitializeAsync();

            // Create some transactions
            for (int i = 0; i < 5; i++)
            {
                using var transaction = await manager.BeginTransactionAsync();
                if (transaction != null)
                {
                    await transaction.WritePageAsync(_testPages[i], _testPageData);
                    await transaction.CommitAsync();
                }
            }

            // Simulate crash by disposing without cleanup
            manager.Dispose();

            // Create new manager and attempt recovery
            var recoveryManager = new TransactionManager(TestDatabasePath, PageSize, Pager.JournalMode.Wal);
            await recoveryManager.InitializeAsync();

            var recoveryResult = await recoveryManager.RecoverAsync();
            recoveryManager.Dispose();

            return recoveryResult;
        }

        [Benchmark]
        public async Task<Dictionary<string, object>> PerformanceMetrics()
        {
            await SetupTransactionManager(Pager.JournalMode.Wal);

            // Perform various operations
            for (int i = 0; i < 50; i++)
            {
                using var transaction = await _transactionManager!.BeginTransactionAsync();
                if (transaction != null)
                {
                    await transaction.WritePageAsync(_testPages[i % _testPages.Count], _testPageData);
                    await transaction.CommitAsync();
                }
            }

            // Get performance metrics
            var stats = _transactionManager!.GetStatistics();
            return stats;
        }

        private async Task SetupTransactionManager(Pager.JournalMode journalMode)
        {
            _transactionManager?.Dispose();
            _transactionManager = new TransactionManager(TestDatabasePath, PageSize, journalMode);
            await _transactionManager.InitializeAsync();
        }
    }

    /// <summary>
    /// Memory and span optimization benchmarks
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob]
    public class MemoryOptimizationBenchmarks
    {
        private const int PageSize = 4096;
        private const int Iterations = 1000;

        private byte[] _testData;
        private Memory<byte> _testMemory;
        private Span<byte> _testSpan;

        [GlobalSetup]
        public void Setup()
        {
            _testData = new byte[PageSize];
            new Random(42).NextBytes(_testData);
            _testMemory = _testData;
            _testSpan = _testData;
        }

        [Benchmark]
        public void ArrayCopy()
        {
            var target = new byte[PageSize];
            for (int i = 0; i < Iterations; i++)
            {
                Array.Copy(_testData, target, PageSize);
            }
        }

        [Benchmark]
        public void MemoryCopy()
        {
            var target = new Memory<byte>(new byte[PageSize]);
            for (int i = 0; i < Iterations; i++)
            {
                _testMemory.CopyTo(target);
            }
        }

        [Benchmark]
        public void SpanCopy()
        {
            var target = new Span<byte>(new byte[PageSize]);
            for (int i = 0; i < Iterations; i++)
            {
                _testSpan.CopyTo(target);
            }
        }

        [Benchmark]
        public void ArrayBenchmark()
        {
            for (int i = 0; i < Iterations; i++)
            {
                var sum = 0;
                for (int j = 0; j < _testData.Length; j++)
                {
                    sum += _testData[j];
                }
            }
        }

        [Benchmark]
        public void MemoryBenchmark()
        {
            for (int i = 0; i < Iterations; i++)
            {
                var sum = 0;
                var span = _testMemory.Span;
                for (int j = 0; j < span.Length; j++)
                {
                    sum += span[j];
                }
            }
        }

        [Benchmark]
        public void SpanBenchmark()
        {
            for (int i = 0; i < Iterations; i++)
            {
                var sum = 0;
                for (int j = 0; j < _testSpan.Length; j++)
                {
                    sum += _testSpan[j];
                }
            }
        }
    }

    /// <summary>
    /// Program to run benchmarks
    /// </summary>
    public class Program
    {
        public static void Main(string[] args)
        {
            Console.WriteLine("SharpQLite Transaction Performance Benchmarks");
            Console.WriteLine("============================================");

            // Run transaction benchmarks
            Console.WriteLine("\nRunning Transaction Benchmarks...");
            BenchmarkRunner.Run<TransactionBenchmarks>();

            // Run memory optimization benchmarks
            Console.WriteLine("\nRunning Memory Optimization Benchmarks...");
            BenchmarkRunner.Run<MemoryOptimizationBenchmarks>();

            Console.WriteLine("\nBenchmarks completed!");
        }
    }
}