using System;
using System.Threading.Tasks;
using SharpQLite.BTree;
using SharpQLite.Memory;

namespace SharpQLite.Examples
{
    /// <summary>
    /// Comprehensive demonstration of SharpQLite Phase 2 B-Tree functionality
    /// Shows advanced B-Tree operations, performance optimizations, and memory management
    /// </summary>
    public class BTreeDemo
    {
        private const int PageSize = 4096;

        public static async Task Main(string[] args)
        {
            Console.WriteLine("=== SharpQLite Phase 2 B-Tree Demo ===");
            Console.WriteLine("Demonstrating advanced B-Tree functionality with performance optimizations");
            Console.WriteLine();

            try
            {
                await RunBasicOperationsDemo();
                await RunAdvancedOperationsDemo();
                await RunPerformanceDemo();
                await RunMemoryManagementDemo();
                await RunConcurrentOperationsDemo();

                Console.WriteLine("=== Demo completed successfully! ===");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Demo failed with error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }

        /// <summary>
        /// Demonstrates basic CRUD operations
        /// </summary>
        private static async Task RunBasicOperationsDemo()
        {
            Console.WriteLine("--- Basic CRUD Operations Demo ---");

            using var memoryManager = new BTreeMemoryManager();
            using var pageAllocator = new BTreePageAllocator();
            using var sharedState = new BtShared(
                Pgno.First,
                PageSize,
                BtreeFlags.Memory,
                AutoVacuumMode.None,
                0,
                0,
                false,
                100,
                true,
                4,
                TextEncoding.UTF8);

            using var operations = new BTreeOperations(sharedState, memoryManager, pageAllocator);

            // Insert records
            Console.WriteLine("Inserting 1000 records...");
            for (int i = 1; i <= 1000; i++)
            {
                var key = BitConverter.GetBytes(i);
                var payload = CreateTestPayload(i, $"Record {i}");
                var success = await operations.InsertAsync(key, payload);
                if (i % 100 == 0)
                    Console.WriteLine($"  Inserted {i} records");
            }

            // Read records
            Console.WriteLine("\nReading records...");
            var readTasks = new Task<bool>[10];
            for (int i = 0; i < 10; i++)
            {
                int recordNum = (i + 1) * 100;
                readTasks[i] = Task.Run(async () =>
                {
                    var key = BitConverter.GetBytes(recordNum);
                    var payload = await operations.ReadAsync(key);
                    if (payload.HasValue)
                    {
                        var text = System.Text.Encoding.UTF8.GetString(payload.Value.Span);
                        Console.WriteLine($"  Read record {recordNum}: {text}");
                        return true;
                    }
                    return false;
                });
            }

            var results = await Task.WhenAll(readTasks);
            Console.WriteLine($"Successfully read {results.Count(r => r)} out of 10 records");

            // Update records
            Console.WriteLine("\nUpdating records...");
            for (int i = 1; i <= 5; i++)
            {
                var key = BitConverter.GetBytes(i);
                var newPayload = CreateTestPayload(i, $"Updated Record {i}");
                var success = await operations.UpdateAsync(key, newPayload);
                Console.WriteLine($"  Update record {i}: {(success ? "Success" : "Failed")}");
            }

            // Delete some records
            Console.WriteLine("\nDeleting records...");
            for (int i = 996; i <= 1000; i++)
            {
                var key = BitConverter.GetBytes(i);
                var success = await operations.DeleteAsync(key);
                Console.WriteLine($"  Delete record {i}: {(success ? "Success" : "Failed")}");
            }

            // Range query
            Console.WriteLine("\nPerforming range query (records 100-200)...");
            var startKey = BitConverter.GetBytes(100);
            var endKey = BitConverter.GetBytes(200);
            var recordCount = 0;

            await foreach (var record in operations.RangeQueryAsync(startKey, endKey))
            {
                recordCount++;
                if (recordCount <= 5 || recordCount >= 95) // Show first and last few
                {
                    var text = System.Text.Encoding.UTF8.GetString(record.Payload.Span);
                    Console.WriteLine($"  Range record {recordCount}: Key={BitConverter.ToInt32(record.Key.Span)}, Value={text}");
                }
            }
            Console.WriteLine($"  Total records in range: {recordCount}");

            Console.WriteLine("--- Basic CRUD Operations Demo Complete ---\n");
        }

        /// <summary>
        /// Demonstrates advanced B-Tree operations
        /// </summary>
        private static async Task RunAdvancedOperationsDemo()
        {
            Console.WriteLine("--- Advanced B-Tree Operations Demo ---");

            using var memoryManager = new BTreeMemoryManager();
            using var pageAllocator = new BTreePageAllocator();
            using var sharedState = new BtShared(
                Pgno.First,
                PageSize,
                BtreeFlags.Memory,
                AutoVacuumMode.None,
                0,
                0,
                false,
                100,
                true,
                4,
                TextEncoding.UTF8);

            using var operations = new BTreeOperations(sharedState, memoryManager, pageAllocator);

            // Insert test data with various payload sizes
            Console.WriteLine("Inserting records with varying payload sizes...");
            for (int i = 1; i <= 100; i++)
            {
                var key = BitConverter.GetBytes(i);
                var payloadSize = i * 50; // Increasing payload sizes
                var payload = CreateLargeTestPayload(i, payloadSize);
                await operations.InsertAsync(key, payload);

                if (i % 25 == 0)
                    Console.WriteLine($"  Inserted {i} records, last payload size: {payloadSize} bytes");
            }

            // Search operations
            Console.WriteLine("\nPerforming search operations...");
            var searchKey = BitConverter.GetBytes(50);
            var (result, cursor) = await operations.SearchKeyAsync(searchKey);
            Console.WriteLine($"  Search for key 50: {result}, cursor valid: {cursor.IsValid}");

            // Range search
            var rangeStart = BitConverter.GetBytes(25);
            var rangeEnd = BitConverter.GetBytes(75);
            var rangeCursor = await operations.SearchRangeAsync(rangeStart, rangeEnd);
            Console.WriteLine($"  Range search (25-75): cursor valid: {rangeCursor.IsValid}");

            // B-Tree maintenance
            Console.WriteLine("\nPerforming B-Tree maintenance...");
            var balanced = await operations.BalanceTreeAsync();
            Console.WriteLine($"  Tree balancing performed: {balanced}");

            var isValid = await operations.ValidateTreeAsync();
            Console.WriteLine($"  Tree validation: {(isValid ? "Valid" : "Invalid")}");

            var freedPages = await operations.CompactTreeAsync();
            Console.WriteLine($"  Pages freed during compaction: {freedPages}");

            await operations.OptimizeForCacheAsync();
            Console.WriteLine("  Cache optimization completed");

            // Display statistics
            var stats = sharedState.GetStatistics();
            Console.WriteLine($"\nB-Tree Statistics:");
            Console.WriteLine($"  Cached pages: {stats.CachedPageCount}/{stats.MaxCacheSize}");
            Console.WriteLine($"  Active cursors: {stats.ActiveCursorCount}");
            Console.WriteLine($"  Total memory usage: {stats.TotalMemoryUsage:N0} bytes");
            Console.WriteLine($"  Cache hit ratio: {stats.CacheHitRatio:P1}");
            Console.WriteLine($"  Cache utilization: {stats.CacheUtilization:F1}%");

            Console.WriteLine("--- Advanced B-Tree Operations Demo Complete ---\n");
        }

        /// <summary>
        /// Demonstrates performance optimizations
        /// </summary>
        private static async Task RunPerformanceDemo()
        {
            Console.WriteLine("--- Performance Optimizations Demo ---");

            using var memoryManager = new BTreeMemoryManager();
            using var pageAllocator = new BTreePageAllocator();
            using var sharedState = new BtShared(
                Pgno.First,
                PageSize,
                BtreeFlags.Memory,
                AutoVacuumMode.None,
                0,
                0,
                false,
                1000,
                true,
                4,
                TextEncoding.UTF8);

            using var operations = new BTreeOperations(sharedState, memoryManager, pageAllocator);

            // Prefetch demonstration
            Console.WriteLine("Demonstrating prefetch optimization...");
            var startTime = DateTime.UtcNow;

            // Insert test data
            for (int i = 1; i <= 500; i++)
            {
                var key = BitConverter.GetBytes(i);
                var payload = CreateTestPayload(i, $"Performance test record {i}");
                await operations.InsertAsync(key, payload);
            }

            var insertTime = DateTime.UtcNow - startTime;
            Console.WriteLine($"  Inserted 500 records in {insertTime.TotalMilliseconds:F2} ms");

            // Prefetch and read
            startTime = DateTime.UtcNow;
            var prefetchKey = BitConverter.GetBytes(100);
            await operations.PrefetchPagesAsync(prefetchKey, 50);

            var readCount = 0;
            for (int i = 100; i < 150; i++)
            {
                var key = BitConverter.GetBytes(i);
                var payload = await operations.ReadAsync(key);
                if (payload.HasValue) readCount++;
            }

            var readTime = DateTime.UtcNow - startTime;
            Console.WriteLine($"  Read {readCount} records with prefetching in {readTime.TotalMilliseconds:F2} ms");

            // Memory manager statistics
            var memoryStats = memoryManager.GetStatistics();
            Console.WriteLine($"\nMemory Manager Statistics:");
            Console.WriteLine($"  Total allocated: {memoryStats.TotalAllocatedBytes:N0} bytes");
            Console.WriteLine($"  Pooled memory: {memoryStats.PooledBytes:N0} bytes");
            Console.WriteLine($"  Cache hit ratio: {memoryStats.CacheHitRatio:P1}");
            Console.WriteLine($"  Memory efficiency: {memoryStats.MemoryEfficiency:F1}%");
            Console.WriteLine($"  Active pools: {memoryStats.PoolCount}");

            // Page allocator statistics
            var pageStats = pageAllocator.Statistics;
            Console.WriteLine($"\nPage Allocator Statistics:");
            Console.WriteLine($"  Total allocated pages: {pageStats.TotalAllocatedPages}");
            Console.WriteLine($"  Free pages: {pageStats.FreePageCount}");
            Console.WriteLine($"  Page utilization: {pageStats.PageUtilization:P1}");

            Console.WriteLine("--- Performance Optimizations Demo Complete ---\n");
        }

        /// <summary>
        /// Demonstrates memory management features
        /// </summary>
        private static async Task RunMemoryManagementDemo()
        {
            Console.WriteLine("--- Memory Management Demo ---");

            using var memoryManager = new BTreeMemoryManager();

            // Demonstrate memory pooling
            Console.WriteLine("Demonstrating memory pooling...");
            var allocatedMemories = new Memory<byte>[100];

            // Allocate memory
            for (int i = 0; i < 100; i++)
            {
                allocatedMemories[i] = memoryManager.Allocate(1024);
                allocatedMemories[i].Span.Fill((byte)i);
            }

            var statsAfterAlloc = memoryManager.GetStatistics();
            Console.WriteLine($"  After allocation: {statsAfterAlloc.TotalAllocatedBytes:N0} bytes allocated");

            // Deallocate memory
            for (int i = 0; i < 100; i++)
            {
                memoryManager.Deallocate(allocatedMemories[i]);
            }

            var statsAfterDealloc = memoryManager.GetStatistics();
            Console.WriteLine($"  After deallocation: {statsAfterDealloc.TotalAllocatedBytes:N0} bytes allocated");
            Console.WriteLine($"  Pooled memory: {statsAfterDealloc.PooledBytes:N0} bytes");

            // Demonstrate memory owner pattern
            Console.WriteLine("\nDemonstrating memory owner pattern...");
            using (var owner = memoryManager.CreateOwner(2048))
            {
                var memory = owner.Memory;
                memory.Span.Fill(0xAB);
                Console.WriteLine($"  Created memory owner with {memory.Length} bytes");
                Console.WriteLine($"  First byte: 0x{memory.Span[0]:X2}");
            }
            Console.WriteLine("  Memory owner automatically disposed");

            // Optimize pools
            Console.WriteLine("\nOptimizing memory pools...");
            memoryManager.OptimizePools();
            var finalStats = memoryManager.GetStatistics();
            Console.WriteLine($"  Final pooled memory: {finalStats.PooledBytes:N0} bytes");
            Console.WriteLine($"  Final cache hit ratio: {finalStats.CacheHitRatio:P1}");

            Console.WriteLine("--- Memory Management Demo Complete ---\n");
        }

        /// <summary>
        /// Demonstrates concurrent operations
        /// </summary>
        private static async Task RunConcurrentOperationsDemo()
        {
            Console.WriteLine("--- Concurrent Operations Demo ---");

            using var memoryManager = new BTreeMemoryManager();
            using var pageAllocator = new BTreePageAllocator();
            using var sharedState = new BtShared(
                Pgno.First,
                PageSize,
                BtreeFlags.Memory,
                AutoVacuumMode.None,
                0,
                0,
                false,
                1000,
                true,
                4,
                TextEncoding.UTF8);

            using var operations = new BTreeOperations(sharedState, memoryManager, pageAllocator);

            Console.WriteLine("Running concurrent operations with 8 threads...");
            const int threadCount = 8;
            const int operationsPerThread = 100;
            var tasks = new Task[threadCount];
            var exceptions = new System.Collections.Concurrent.ConcurrentBag<Exception>();

            var startTime = DateTime.UtcNow;

            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(async () =>
                {
                    try
                    {
                        for (int i = 0; i < operationsPerThread; i++)
                        {
                            var recordId = threadId * operationsPerThread + i;
                            var key = BitConverter.GetBytes(recordId);
                            var payload = CreateTestPayload(recordId, $"Thread {threadId}, Record {i}");

                            // Insert
                            await operations.InsertAsync(key, payload);

                            // Read
                            var readPayload = await operations.ReadAsync(key);
                            if (!readPayload.HasValue)
                            {
                                throw new InvalidOperationException($"Failed to read record {recordId}");
                            }

                            // Update every 10th record
                            if (i % 10 == 0)
                            {
                                var updatedPayload = CreateTestPayload(recordId, $"Updated Thread {threadId}, Record {i}");
                                await operations.UpdateAsync(key, updatedPayload);
                            }

                            // Delete every 50th record
                            if (i % 50 == 49)
                            {
                                await operations.DeleteAsync(key);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                });
            }

            await Task.WhenAll(tasks);
            var totalTime = DateTime.UtcNow - startTime;

            Console.WriteLine($"  Completed {threadCount * operationsPerThread} operations in {totalTime.TotalMilliseconds:F2} ms");
            Console.WriteLine($"  Average time per operation: {totalTime.TotalMilliseconds / (threadCount * operationsPerThread):F2} ms");
            Console.WriteLine($"  Operations per second: {(threadCount * operationsPerThread) / totalTime.TotalSeconds:F0}");

            if (!exceptions.IsEmpty)
            {
                Console.WriteLine($"  Encountered {exceptions.Count} exceptions:");
                foreach (var ex in exceptions.Take(5)) // Show first 5 exceptions
                {
                    Console.WriteLine($"    {ex.Message}");
                }
            }
            else
            {
                Console.WriteLine("  All operations completed successfully!");
            }

            // Final statistics
            var finalStats = sharedState.GetStatistics();
            Console.WriteLine($"\nFinal B-Tree Statistics:");
            Console.WriteLine($"  Active cursors: {finalStats.ActiveCursorCount}");
            Console.WriteLine($"  Change counter: {finalStats.ChangeCounter}");
            Console.WriteLine($"  Cache utilization: {finalStats.CacheUtilization:F1}%");

            Console.WriteLine("--- Concurrent Operations Demo Complete ---\n");
        }

        #region Helper Methods

        private static byte[] CreateTestPayload(int id, string text)
        {
            var textBytes = System.Text.Encoding.UTF8.GetBytes(text);
            var payload = new byte[4 + textBytes.Length];
            BitConverter.TryWriteBytes(payload, id);
            textBytes.CopyTo(payload, 4);
            return payload;
        }

        private static byte[] CreateLargeTestPayload(int id, int size)
        {
            var payload = new byte[size];
            BitConverter.TryWriteBytes(payload, id);

            // Fill with pattern
            for (int i = 4; i < size; i++)
            {
                payload[i] = (byte)(id % 256);
            }

            return payload;
        }

        #endregion
    }

    /// <summary>
    /// Test page allocator for demonstration purposes
    /// </summary>
    public sealed class BTreePageAllocator : IPageAllocator, IDisposable
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Pgno> _freePages = new();
        private Pgno _nextPage = new Pgno(10); // Start from page 10
        private volatile bool _disposed;

        public Task<Pgno> AllocatePageAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BTreePageAllocator));

            if (_freePages.TryDequeue(out var freePage))
            {
                return Task.FromResult(freePage);
            }

            var newPage = _nextPage;
            _nextPage = new Pgno(_nextPage.Value + 1);
            return Task.FromResult(newPage);
        }

        public bool TryFreePage(Pgno pageNum)
        {
            if (_disposed || !pageNum.IsValid)
                return false;

            _freePages.Enqueue(pageNum);
            return true;
        }

        public PageAllocationStatistics Statistics => new PageAllocationStatistics
        {
            TotalAllocatedPages = (int)(_nextPage.Value - 10 - _freePages.Count),
            FreePageCount = _freePages.Count,
            AllocationCount = _nextPage.Value - 10,
            FreeCount = _freePages.Count
        };

        public void Dispose()
        {
            if (_disposed) return;
            _freePages.Clear();
            _disposed = true;
        }
    }
}