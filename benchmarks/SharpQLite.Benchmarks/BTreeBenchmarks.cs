using System;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using SharpQLite.BTree;
using SharpQLite.Memory;

namespace SharpQLite.Benchmarks
{
    /// <summary>
    /// Comprehensive benchmarks for B-Tree operations performance testing
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob]
    public class BTreeBenchmarks : IDisposable
    {
        private const int PageSize = 4096;
        private const int TestSize = 1000;

        private BTreeMemoryManager _memoryManager;
        private TestPageAllocator _pageAllocator;
        private BtShared _sharedState;
        private BTreeOperations _operations;
        private byte[][] _testKeys;
        private byte[][] _testPayloads;

        [GlobalSetup]
        public void Setup()
        {
            _memoryManager = new BTreeMemoryManager();
            _pageAllocator = new TestPageAllocator();
            _sharedState = new BtShared(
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
            _operations = new BTreeOperations(_sharedState, _memoryManager, _pageAllocator);

            // Prepare test data
            _testKeys = new byte[TestSize][];
            _testPayloads = new byte[TestSize][];

            for (int i = 0; i < TestSize; i++)
            {
                _testKeys[i] = BitConverter.GetBytes(i);
                _testPayloads[i] = new byte[100]; // 100 byte payloads
                BitConverter.TryWriteBytes(_testPayloads[i], i);
            }
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            _operations?.Dispose();
            _sharedState?.Dispose();
            _memoryManager?.Dispose();
            _pageAllocator?.Dispose();
        }

        [Benchmark]
        [Arguments(100)]
        [Arguments(1000)]
        public async Task SequentialInserts(int count)
        {
            for (int i = 0; i < count; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }
        }

        [Benchmark]
        [Arguments(100)]
        [Arguments(1000)]
        public async Task SequentialReads(int count)
        {
            // First insert data
            for (int i = 0; i < count; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Then read data
            for (int i = 0; i < count; i++)
            {
                await _operations.ReadAsync(_testKeys[i]);
            }
        }

        [Benchmark]
        [Arguments(100)]
        [Arguments(1000)]
        public async Task SequentialUpdates(int count)
        {
            // First insert data
            for (int i = 0; i < count; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Then update data
            var updatedPayloads = new byte[count][];
            for (int i = 0; i < count; i++)
            {
                updatedPayloads[i] = new byte[200]; // Larger payloads
                BitConverter.TryWriteBytes(updatedPayloads[i], i + 10000);
                await _operations.UpdateAsync(_testKeys[i], updatedPayloads[i]);
            }
        }

        [Benchmark]
        [Arguments(100)]
        [Arguments(1000)]
        public async Task SequentialDeletes(int count)
        {
            // First insert data
            for (int i = 0; i < count; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Then delete data
            for (int i = 0; i < count; i++)
            {
                await _operations.DeleteAsync(_testKeys[i]);
            }
        }

        [Benchmark]
        public async Task RandomOperations()
        {
            var random = new Random(42); // Fixed seed for reproducibility
            var operations = new[]
            {
                async (int i) => await _operations.InsertAsync(_testKeys[i], _testPayloads[i]),
                async (int i) => await _operations.ReadAsync(_testKeys[i]),
                async (int i) => await _operations.UpdateAsync(_testKeys[i], _testPayloads[i]),
                async (int i) => await _operations.DeleteAsync(_testKeys[i])
            };

            for (int i = 0; i < 1000; i++)
            {
                var opIndex = random.Next(0, operations.Length);
                var dataIndex = random.Next(0, Math.Min(i + 1, TestSize));

                try
                {
                    await operations[opIndex](dataIndex);
                }
                catch
                {
                    // Ignore expected errors (e.g., reading non-existent keys)
                }
            }
        }

        [Benchmark]
        public async Task RangeQuery()
        {
            // Insert test data
            for (int i = 0; i < TestSize; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Perform range queries
            var count = 0;
            await foreach (var record in _operations.RangeQueryAsync(_testKeys[100], _testKeys[200]))
            {
                count++;
            }
        }

        [Benchmark]
        public async KeySearchBenchmarkResult SearchOperations()
        {
            // Insert test data
            for (int i = 0; i < TestSize; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            var exactMatches = 0;
            var insertionPoints = 0;

            // Perform searches
            for (int i = 0; i < 1000; i++)
            {
                var searchIndex = (i * 7) % TestSize; // Pseudo-random
                var (result, _) = await _operations.SearchKeyAsync(_testKeys[searchIndex]);

                if (result == BTreeSearchResult.Exact)
                    exactMatches++;
                else if (result == BTreeSearchResult.InsertionPoint)
                    insertionPoints++;
            }

            return new KeySearchBenchmarkResult
            {
                ExactMatches = exactMatches,
                InsertionPoints = insertionPoints
            };
        }

        [Benchmark]
        public async Task TreeMaintenance()
        {
            // Insert test data
            for (int i = 0; i < TestSize; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Perform maintenance operations
            await _operations.BalanceTreeAsync();
            await _operations.ValidateTreeAsync();
            await _operations.CompactTreeAsync();
            await _operations.OptimizeForCacheAsync();
        }

        [Benchmark]
        public async Task ConcurrentOperations()
        {
            const int threadCount = 8;
            const int operationsPerThread = 100;
            var tasks = new Task[threadCount];

            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(async () =>
                {
                    for (int i = 0; i < operationsPerThread; i++)
                    {
                        var index = threadId * operationsPerThread + i;
                        if (index < TestSize)
                        {
                            await _operations.InsertAsync(_testKeys[index], _testPayloads[index]);
                            await _operations.ReadAsync(_testKeys[index]);
                        }
                    }
                });
            }

            await Task.WhenAll(tasks);
        }

        [Benchmark]
        public void MemoryAllocation()
        {
            for (int i = 0; i < 10000; i++)
            {
                var memory = _memoryManager.Allocate(100);
                _memoryManager.Deallocate(memory);
            }
        }

        [Benchmark]
        public void PageAllocation()
        {
            var allocatedPages = new Pgno[1000];

            for (int i = 0; i < 1000; i++)
            {
                allocatedPages[i] = _pageAllocator.AllocatePageAsync().Result;
            }

            for (int i = 0; i < 1000; i++)
            {
                _pageAllocator.TryFreePage(allocatedPages[i]);
            }
        }

        [Benchmark]
        public async Task LargePayloadOperations()
        {
            var largePayloads = new byte[10][];
            for (int i = 0; i < 10; i++)
            {
                largePayloads[i] = new byte[10000]; // 10KB payloads
                BitConverter.TryWriteBytes(largePayloads[i], i);
            }

            // Insert large payloads
            for (int i = 0; i < 10; i++)
            {
                await _operations.InsertAsync(_testKeys[i], largePayloads[i]);
            }

            // Read large payloads
            for (int i = 0; i < 10; i++)
            {
                await _operations.ReadAsync(_testKeys[i]);
            }
        }

        [Benchmark]
        public async void PrefetchOperations()
        {
            // Insert test data
            for (int i = 0; i < 100; i++)
            {
                await _operations.InsertAsync(_testKeys[i], _testPayloads[i]);
            }

            // Prefetch operations
            await _operations.PrefetchPagesAsync(_testKeys[10], 50);
        }

        #region Helper Classes

        private sealed class TestPageAllocator : IPageAllocator
        {
            private readonly System.Collections.Concurrent.ConcurrentQueue<Pgno> _freePages = new();
            private Pgno _nextPage = new Pgno(10);

            public Task<Pgno> AllocatePageAsync(System.Threading.CancellationToken cancellationToken = default)
            {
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
                if (pageNum.IsValid)
                {
                    _freePages.Enqueue(pageNum);
                    return true;
                }
                return false;
            }

            public void Dispose()
            {
                _freePages.Clear();
            }
        }

        private sealed class KeySearchBenchmarkResult
        {
            public int ExactMatches { get; set; }
            public int InsertionPoints { get; set; }
        }

        #endregion
    }

    /// <summary>
    /// Benchmark runner for B-Tree operations
    /// </summary>
    public class Program
    {
        public static void Main(string[] args)
        {
            Console.WriteLine("Running SharpQLite B-Tree Benchmarks...");
            Console.WriteLine("This will take several minutes to complete.");
            Console.WriteLine();

            // Run all benchmarks
            BenchmarkRunner.Run<BTreeBenchmarks>();

            Console.WriteLine("Benchmarks completed!");
        }
    }

    /// <summary>
    /// B-Tree specific memory benchmarks
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob]
    public class BTreeMemoryBenchmarks : IDisposable
    {
        private const int PageSize = 4096;
        private BTreeMemoryManager _memoryManager;

        [GlobalSetup]
        public void Setup()
        {
            _memoryManager = new BTreeMemoryManager();
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            _memoryManager?.Dispose();
        }

        [Benchmark]
        [Arguments(64)]
        [Arguments(256)]
        [Arguments(1024)]
        [Arguments(4096)]
        [Arguments(16384)]
        public void MemoryAllocationDeallocation(int size)
        {
            for (int i = 0; i < 10000; i++)
            {
                var memory = _memoryManager.Allocate(size);
                _memoryManager.Deallocate(memory);
            }
        }

        [Benchmark]
        public void MemoryPoolEfficiency()
        {
            const int iterations = 1000;
            var memories = new Memory<byte>[iterations];

            // Allocate
            for (int i = 0; i < iterations; i++)
            {
                memories[i] = _memoryManager.Allocate(512);
            }

            // Deallocate
            for (int i = 0; i < iterations; i++)
            {
                _memoryManager.Deallocate(memories[i]);
            }
        }

        [Benchmark]
        public void MemoryOwnerPattern()
        {
            const int iterations = 1000;

            for (int i = 0; i < iterations; i++)
            {
                using var owner = _memoryManager.CreateOwner(256);
                var memory = owner.Memory;
                // Simulate some work
                memory.Span.Fill((byte)(i % 256));
            }
        }
    }

    /// <summary>
    /// B-Tree page operation benchmarks
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob]
    public class BTreePageBenchmarks : IDisposable
    {
        private const int PageSize = 4096;
        private byte[] _testData;

        [GlobalSetup]
        public void Setup()
        {
            _testData = new byte[PageSize];
            new Random(42).NextBytes(_testData);
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            // No cleanup needed
        }

        [Benchmark]
        public void CreateEmptyPage()
        {
            for (int i = 0; i < 1000; i++)
            {
                var page = BTreePage.CreateEmpty(PageType.LeafTable, PageSize);
            }
        }

        [Benchmark]
        public void PageValidation()
        {
            var pages = new BTreePage[100];

            for (int i = 0; i < 100; i++)
            {
                pages[i] = BTreePage.CreateEmpty(PageType.LeafTable, PageSize);
                // Add some cells
                var cellData = new byte[50];
                pages[i] = pages[i].AddCell(cellData);
            }

            // Validate all pages
            foreach (var page in pages)
            {
                page.ValidateStructure();
            }
        }

        [Benchmark]
        public void PageOperations()
        {
            var page = BTreePage.CreateEmpty(PageType.LeafTable, PageSize);
            var cellData = new byte[100];

            // Add cells
            for (int i = 0; i < 20; i++)
            {
                page = page.AddCell(cellData);
            }

            // Remove cells
            for (int i = 0; i < 10; i++)
            {
                page = page.RemoveCell(0);
            }
        }

        [Benchmark]
        public void PageSplitting()
        {
            var page = BTreePage.CreateEmpty(PageType.LeafTable, PageSize);
            var cellData = new byte[100];

            // Fill page with cells
            while (page.FreeBytes > cellData.Length + Constants.CellPointerSize)
            {
                page = page.AddCell(cellData);
            }

            // Split the page
            if (page.CellCount > 2)
            {
                var (leftPage, rightPage) = page.SplitPage(page.CellCount / 2);
            }
        }
    }
}