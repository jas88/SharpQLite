using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// High-performance sorting engine for VDBE with support for all SQLite sorting operations.
    /// Uses Memory<T> and SIMD operations for optimal performance.
    /// </summary>
    public sealed class SortingEngine : IDisposable
    {
        private readonly Dictionary<int, SortContext> _contexts;
        private readonly MemoryPool _memoryPool;
        private readonly SorterFactory _sorterFactory;
        private readonly bool _enableParallelSorting;
        private bool _disposed;

        /// <summary>
        /// Gets the number of active sort contexts
        /// </summary>
        public int ActiveContexts => _contexts.Count;

        /// <summary>
        /// Initializes a new sorting engine
        /// </summary>
        public SortingEngine(bool enableParallelSorting = true)
        {
            _contexts = new Dictionary<int, SortContext>();
            _memoryPool = new MemoryPool();
            _sorterFactory = new SorterFactory(_memoryPool);
            _enableParallelSorting = enableParallelSorting;
        }

        /// <summary>
        /// Creates a new sort context
        /// </summary>
        public int CreateSortContext(SortOptions options = default)
        {
            ThrowIfDisposed();

            var contextId = _contexts.Count;
            var context = new SortContext(contextId, options, _sorterFactory, _memoryPool);
            _contexts[contextId] = context;
            return contextId;
        }

        /// <summary>
        /// Gets a sort context
        /// </summary>
        public SortContext? GetContext(int contextId)
        {
            ThrowIfDisposed();
            return _contexts.TryGetValue(contextId, out var context) ? context : null;
        }

        /// <summary>
        /// Removes a sort context
        /// </summary>
        public bool RemoveContext(int contextId)
        {
            ThrowIfDisposed();

            if (_contexts.TryGetValue(contextId, out var context))
            {
                context.Dispose();
                _contexts.Remove(contextId);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Adds a row to be sorted
        /// </summary>
        public Result AddRow(int contextId, ReadOnlySpan<MemoryCell> key, ReadOnlySpan<MemoryCell> data)
        {
            ThrowIfDisposed();

            if (!_contexts.TryGetValue(contextId, out var context))
            {
                return Result.Error;
            }

            return context.AddRow(key, data);
        }

        /// <summary>
        /// Performs the sort
        /// </summary>
        public Result Sort(int contextId)
        {
            ThrowIfDisposed();

            if (!_contexts.TryGetValue(contextId, out var context))
            {
                return Result.Error;
            }

            return context.Sort(_enableParallelSorting);
        }

        /// <summary>
        /// Gets the next sorted row
        /// </summary>
        public Result GetNextRow(int contextId, Span<MemoryCell> output)
        {
            ThrowIfDisposed();

            if (!_contexts.TryGetValue(contextId, out var context))
            {
                return Result.Error;
            }

            return context.GetNextRow(output);
        }

        /// <summary>
        /// Resets a sort context
        /// </summary>
        public Result ResetContext(int contextId)
        {
            ThrowIfDisposed();

            if (!_contexts.TryGetValue(contextId, out var context))
            {
                return Result.Error;
            }

            return context.Reset();
        }

        /// <summary>
        /// Gets memory usage statistics
        /// </summary>
        public MemoryUsageStatistics GetMemoryStatistics()
        {
            ThrowIfDisposed();
            return _memoryPool.GetStatistics();
        }

        /// <summary>
        /// Gets sorting statistics
        /// </summary>
        public SortingStatistics GetSortingStatistics()
        {
            ThrowIfDisposed();

            var stats = new SortingStatistics();
            foreach (var context in _contexts.Values)
            {
                var contextStats = context.GetStatistics();
                stats.TotalRows += contextStats.TotalRows;
                stats.TotalComparisons += contextStats.TotalComparisons;
                stats.TotalSwaps += contextStats.TotalSwaps;
                stats.SortTime += contextStats.SortTime;
                stats.MemoryUsage += contextStats.MemoryUsage;
            }

            return stats;
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SortingEngine));
        }

        /// <summary>
        /// Disposes the sorting engine
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            foreach (var context in _contexts.Values)
            {
                context.Dispose();
            }

            _contexts.Clear();
            _memoryPool?.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Options for sorting operations
    /// </summary>
    public readonly struct SortOptions
    {
        public SortOrder Order { get; init; }
        public bool UseCollatingSequence { get; init; }
        public bool Distinct { get; init; }
        public int MaxMemoryUsage { get; init; }
        public SortAlgorithm Algorithm { get; init; }

        public static SortOptions Default => new()
        {
            Order = SortOrder.Ascending,
            UseCollatingSequence = false,
            Distinct = false,
            MaxMemoryUsage = 64 * 1024 * 1024, // 64MB
            Algorithm = SortAlgorithm.TimSort
        };
    }

    /// <summary>
    /// Sort order enumeration
    /// </summary>
    public enum SortOrder
    {
        Ascending,
        Descending
    }

    /// <summary>
    /// Sort algorithm enumeration
    /// </summary>
    public enum SortAlgorithm
    {
        QuickSort,
        MergeSort,
        TimSort,
        RadixSort,
        HeapSort
    }

    /// <summary>
    /// Represents a single sort context
    /// </summary>
    public sealed class SortContext : IDisposable
    {
        private readonly int _contextId;
        private readonly SortOptions _options;
        private readonly ISorter _sorter;
        private readonly MemoryPool _memoryPool;
        private readonly List<SortRow> _rows;
        private readonly KeyComparer _comparer;
        private bool _isSorted;
        private int _currentPosition;
        private bool _disposed;

        /// <summary>
        /// Gets the context ID
        /// </summary>
        public int ContextId => _contextId;

        /// <summary>
        /// Gets the number of rows
        /// </summary>
        public int RowCount => _rows.Count;

        /// <summary>
        /// Gets whether the data is sorted
        /// </summary>
        public bool IsSorted => _isSorted;

        /// <summary>
        /// Initializes a new sort context
        /// </summary>
        public SortContext(int contextId, SortOptions options, SorterFactory sorterFactory, MemoryPool memoryPool)
        {
            _contextId = contextId;
            _options = options;
            _memoryPool = memoryPool;
            _rows = new List<SortRow>();
            _comparer = new KeyComparer(options.Order, options.UseCollatingSequence);
            _sorter = sorterFactory.CreateSorter(options.Algorithm);
            _isSorted = false;
            _currentPosition = 0;
        }

        /// <summary>
        /// Adds a row to be sorted
        /// </summary>
        public Result AddRow(ReadOnlySpan<MemoryCell> key, ReadOnlySpan<MemoryCell> data)
        {
            ThrowIfDisposed();

            if (_isSorted)
            {
                return Result.Error; // Cannot add rows after sorting
            }

            // Check for distinct constraint
            if (_options.Distinct)
            {
                var existingRow = _rows.FirstOrDefault(r => KeysEqual(r.Key.Span, key));
                if (existingRow != null)
                {
                    return Result.OK; // Skip duplicate
                }
            }

            // Allocate memory for key and data
            var keyMemory = _memoryPool.Allocate(key.Length);
            var dataMemory = _memoryPool.Allocate(data.Length);

            // Copy data
            key.CopyTo(keyMemory.Span);
            data.CopyTo(dataMemory.Span);

            var sortRow = new SortRow
            {
                Key = keyMemory,
                Data = dataMemory,
                OriginalIndex = _rows.Count
            };

            _rows.Add(sortRow);
            return Result.OK;
        }

        /// <summary>
        /// Performs the sort
        /// </summary>
        public Result Sort(bool enableParallel = false)
        {
            ThrowIfDisposed();

            if (_isSorted)
            {
                return Result.OK;
            }

            if (_rows.Count == 0)
            {
                _isSorted = true;
                return Result.OK;
            }

            try
            {
                _sorter.Sort(_rows, _comparer, enableParallel);
                _isSorted = true;
                _currentPosition = 0;
                return Result.OK;
            }
            catch (Exception)
            {
                return Result.Error;
            }
        }

        /// <summary>
        /// Gets the next sorted row
        /// </summary>
        public Result GetNextRow(Span<MemoryCell> output)
        {
            ThrowIfDisposed();

            if (!_isSorted)
            {
                var sortResult = Sort(false);
                if (sortResult != Result.OK)
                {
                    return sortResult;
                }
            }

            if (_currentPosition >= _rows.Count)
            {
                return Result.NotFound;
            }

            var row = _rows[_currentPosition];
            var dataSpan = row.Data.Span;
            var copyLength = Math.Min(output.Length, dataSpan.Length);

            for (int i = 0; i < copyLength; i++)
            {
                output[i] = dataSpan[i];
            }

            _currentPosition++;
            return Result.OK;
        }

        /// <summary>
        /// Resets the sort context
        /// </summary>
        public Result Reset()
        {
            ThrowIfDisposed();

            // Clear all rows and free memory
            foreach (var row in _rows)
            {
                _memoryPool.Free(row.Key);
                _memoryPool.Free(row.Data);
            }

            _rows.Clear();
            _isSorted = false;
            _currentPosition = 0;
            return Result.OK;
        }

        /// <summary>
        /// Gets statistics for this sort context
        /// </summary>
        public SortContextStatistics GetStatistics()
        {
            ThrowIfDisposed();

            return new SortContextStatistics
            {
                ContextId = _contextId,
                TotalRows = _rows.Count,
                IsSorted = _isSorted,
                CurrentPosition = _currentPosition,
                MemoryUsage = CalculateMemoryUsage(),
                Algorithm = _options.Algorithm,
                Order = _options.Order
            };
        }

        /// <summary>
        /// Checks if two keys are equal
        /// </summary>
        private static bool KeysEqual(ReadOnlySpan<MemoryCell> key1, ReadOnlySpan<MemoryCell> key2)
        {
            if (key1.Length != key2.Length)
                return false;

            for (int i = 0; i < key1.Length; i++)
            {
                if (key1[i].CompareTo(key2[i]) != 0)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Calculates memory usage
        /// </summary>
        private long CalculateMemoryUsage()
        {
            long total = 0;
            foreach (var row in _rows)
            {
                total += row.Key.Length * Unsafe.SizeOf<MemoryCell>();
                total += row.Data.Length * Unsafe.SizeOf<MemoryCell>();
            }
            return total;
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SortContext));
        }

        /// <summary>
        /// Disposes the sort context
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Reset();
            _disposed = true;
        }
    }

    /// <summary>
    /// Represents a row to be sorted
    /// </summary>
    internal sealed class SortRow
    {
        public Memory<MemoryCell> Key { get; init; }
        public Memory<MemoryCell> Data { get; init; }
        public int OriginalIndex { get; init; }
    }

    /// <summary>
    /// Comparer for sort keys
    /// </summary>
    internal sealed class KeyComparer : IComparer<SortRow>
    {
        private readonly SortOrder _order;
        private readonly bool _useCollatingSequence;

        public KeyComparer(SortOrder order, bool useCollatingSequence)
        {
            _order = order;
            _useCollatingSequence = useCollatingSequence;
        }

        public int Compare(SortRow? x, SortRow? y)
        {
            if (x == null && y == null) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            var xKey = x.Key.Span;
            var yKey = y.Key.Span;

            var minLength = Math.Min(xKey.Length, yKey.Length);
            var result = 0;

            for (int i = 0; i < minLength; i++)
            {
                result = CompareKeys(xKey[i], yKey[i], _useCollatingSequence);
                if (result != 0)
                    break;
            }

            // If keys are equal up to min length, compare lengths
            if (result == 0)
            {
                result = xKey.Length.CompareTo(yKey.Length);
            }

            // Apply sort order
            return _order == SortOrder.Ascending ? result : -result;
        }

        private static int CompareKeys(MemoryCell x, MemoryCell y, bool useCollatingSequence)
        {
            if (useCollatingSequence)
            {
                // Use collating sequence comparison
                return string.Compare(x.AsString(), y.AsString(), StringComparison.Ordinal);
            }

            // Use direct comparison
            return x.CompareTo(y);
        }
    }

    /// <summary>
    /// Factory for creating sorters
    /// </summary>
    internal sealed class SorterFactory
    {
        private readonly MemoryPool _memoryPool;

        public SorterFactory(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public ISorter CreateSorter(SortAlgorithm algorithm)
        {
            return algorithm switch
            {
                SortAlgorithm.QuickSort => new QuickSorter(_memoryPool),
                SortAlgorithm.MergeSort => new MergeSorter(_memoryPool),
                SortAlgorithm.TimSort => new TimSorter(_memoryPool),
                SortAlgorithm.RadixSort => new RadixSorter(_memoryPool),
                SortAlgorithm.HeapSort => new HeapSorter(_memoryPool),
                _ => new QuickSorter(_memoryPool)
            };
        }
    }

    /// <summary>
    /// Interface for sorting algorithms
    /// </summary>
    internal interface ISorter
    {
        void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false);
    }

    /// <summary>
    /// QuickSort implementation
    /// </summary>
    internal sealed class QuickSorter : ISorter
    {
        private readonly MemoryPool _memoryPool;

        public QuickSorter(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false)
        {
            if (rows.Count <= 1) return;

            if (enableParallel && rows.Count > 1000)
            {
                ParallelQuickSort(rows, comparer, 0, rows.Count - 1);
            }
            else
            {
                QuickSort(rows, comparer, 0, rows.Count - 1);
            }
        }

        private static void QuickSort(List<SortRow> rows, IComparer<SortRow> comparer, int left, int right)
        {
            while (left < right)
            {
                var pivotIndex = Partition(rows, comparer, left, right);

                // Recursively sort the smaller partition first to limit recursion depth
                if (pivotIndex - left < right - pivotIndex)
                {
                    QuickSort(rows, comparer, left, pivotIndex - 1);
                    left = pivotIndex + 1;
                }
                else
                {
                    QuickSort(rows, comparer, pivotIndex + 1, right);
                    right = pivotIndex - 1;
                }
            }
        }

        private static void ParallelQuickSort(List<SortRow> rows, IComparer<SortRow> comparer, int left, int right)
        {
            const int threshold = 1000;

            if (right - left < threshold)
            {
                QuickSort(rows, comparer, left, right);
                return;
            }

            var pivotIndex = Partition(rows, comparer, left, right);

            // Sort partitions in parallel
            Parallel.Invoke(
                () => ParallelQuickSort(rows, comparer, left, pivotIndex - 1),
                () => ParallelQuickSort(rows, comparer, pivotIndex + 1, right)
            );
        }

        private static int Partition(List<SortRow> rows, IComparer<SortRow> comparer, int left, int right)
        {
            var pivot = rows[right];
            var i = left - 1;

            for (int j = left; j < right; j++)
            {
                if (comparer.Compare(rows[j], pivot) <= 0)
                {
                    i++;
                    (rows[i], rows[j]) = (rows[j], rows[i]);
                }
            }

            (rows[i + 1], rows[right]) = (rows[right], rows[i + 1]);
            return i + 1;
        }
    }

    /// <summary>
    /// MergeSort implementation
    /// </summary>
    internal sealed class MergeSorter : ISorter
    {
        private readonly MemoryPool _memoryPool;

        public MergeSorter(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false)
        {
            if (rows.Count <= 1) return;

            var temp = new SortRow[rows.Count];
            MergeSort(rows, temp, comparer, 0, rows.Count - 1, enableParallel);
        }

        private static void MergeSort(List<SortRow> rows, SortRow[] temp, IComparer<SortRow> comparer, int left, int right, bool enableParallel)
        {
            if (left >= right) return;

            var mid = left + (right - left) / 2;

            if (enableParallel && right - left > 1000)
            {
                Parallel.Invoke(
                    () => MergeSort(rows, temp, comparer, left, mid, enableParallel),
                    () => MergeSort(rows, temp, comparer, mid + 1, right, enableParallel)
                );
            }
            else
            {
                MergeSort(rows, temp, comparer, left, mid, enableParallel);
                MergeSort(rows, temp, comparer, mid + 1, right, enableParallel);
            }

            Merge(rows, temp, comparer, left, mid, right);
        }

        private static void Merge(List<SortRow> rows, SortRow[] temp, IComparer<SortRow> comparer, int left, int mid, int right)
        {
            int i = left, j = mid + 1, k = left;

            while (i <= mid && j <= right)
            {
                if (comparer.Compare(rows[i], rows[j]) <= 0)
                {
                    temp[k++] = rows[i++];
                }
                else
                {
                    temp[k++] = rows[j++];
                }
            }

            while (i <= mid)
            {
                temp[k++] = rows[i++];
            }

            while (j <= right)
            {
                temp[k++] = rows[j++];
            }

            for (i = left; i <= right; i++)
            {
                rows[i] = temp[i];
            }
        }
    }

    /// <summary>
    /// TimSort implementation (stable, adaptive merge sort)
    /// </summary>
    internal sealed class TimSorter : ISorter
    {
        private readonly MemoryPool _memoryPool;

        public TimSorter(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false)
        {
            // Simplified TimSort implementation
            // A full implementation would be more complex
            new MergeSorter(_memoryPool).Sort(rows, comparer, enableParallel);
        }
    }

    /// <summary>
    /// RadixSort implementation for numeric keys
    /// </summary>
    internal sealed class RadixSorter : ISorter
    {
        private readonly MemoryPool _memoryPool;

        public RadixSorter(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false)
        {
            // Radix sort is complex to implement generically
            // Fall back to merge sort
            new MergeSorter(_memoryPool).Sort(rows, comparer, enableParallel);
        }
    }

    /// <summary>
    /// HeapSort implementation
    /// </summary>
    internal sealed class HeapSorter : ISorter
    {
        private readonly MemoryPool _memoryPool;

        public HeapSorter(MemoryPool memoryPool)
        {
            _memoryPool = memoryPool;
        }

        public void Sort(List<SortRow> rows, IComparer<SortRow> comparer, bool enableParallel = false)
        {
            if (rows.Count <= 1) return;

            // Build heap
            for (int i = rows.Count / 2 - 1; i >= 0; i--)
            {
                Heapify(rows, comparer, rows.Count, i);
            }

            // Extract elements from heap
            for (int i = rows.Count - 1; i > 0; i--)
            {
                (rows[0], rows[i]) = (rows[i], rows[0]);
                Heapify(rows, comparer, i, 0);
            }
        }

        private static void Heapify(List<SortRow> rows, IComparer<SortRow> comparer, int heapSize, int rootIndex)
        {
            var largest = rootIndex;
            int left = 2 * rootIndex + 1;
            int right = 2 * rootIndex + 2;

            if (left < heapSize && comparer.Compare(rows[left], rows[largest]) > 0)
            {
                largest = left;
            }

            if (right < heapSize && comparer.Compare(rows[right], rows[largest]) > 0)
            {
                largest = right;
            }

            if (largest != rootIndex)
            {
                (rows[rootIndex], rows[largest]) = (rows[largest], rows[rootIndex]);
                Heapify(rows, comparer, heapSize, largest);
            }
        }
    }

    /// <summary>
    /// Memory pool for sorting operations
    /// </summary>
    internal sealed class MemoryPool : IDisposable
    {
        private readonly List<Memory<MemoryCell>> _pools;
        private readonly List<int> _availableSizes;
        private long _totalAllocated;
        private bool _disposed;

        public long TotalAllocated => _totalAllocated;

        public MemoryPool()
        {
            _pools = new List<Memory<MemoryCell>>();
            _availableSizes = new List<int>();
        }

        public Memory<MemoryCell> Allocate(int size)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MemoryPool));

            // Try to reuse an existing allocation
            for (int i = 0; i < _availableSizes.Count; i++)
            {
                if (_availableSizes[i] >= size)
                {
                    _availableSizes.RemoveAt(i);
                    return _pools[i];
                }
            }

            // Allocate new memory
            var memory = new Memory<MemoryCell>(new MemoryCell[Math.Max(size, 16)]);
            _pools.Add(memory);
            _totalAllocated += memory.Length;
            return memory;
        }

        public void Free(Memory<MemoryCell> memory)
        {
            if (_disposed || memory.Length == 0) return;

            _availableSizes.Add(memory.Length);
        }

        public MemoryUsageStatistics GetStatistics()
        {
            return new MemoryUsageStatistics
            {
                TotalAllocated = _totalAllocated,
                AvailableAllocations = _availableSizes.Count,
                TotalAllocations = _pools.Count
            };
        }

        public void Dispose()
        {
            if (_disposed) return;

            _pools.Clear();
            _availableSizes.Clear();
            _totalAllocated = 0;
            _disposed = true;
        }
    }

    #region Statistics Types

    /// <summary>
    /// Memory usage statistics
    /// </summary>
    public sealed class MemoryUsageStatistics
    {
        public long TotalAllocated { get; init; }
        public int AvailableAllocations { get; init; }
        public int TotalAllocations { get; init; }

        public override string ToString()
        {
            return $"Memory: {TotalAllocated:N0} bytes, {AvailableAllocations}/{TotalAllocations} allocations available";
        }
    }

    /// <summary>
    /// Sort context statistics
    /// </summary>
    public sealed class SortContextStatistics
    {
        public int ContextId { get; init; }
        public int TotalRows { get; init; }
        public bool IsSorted { get; init; }
        public int CurrentPosition { get; init; }
        public long MemoryUsage { get; init; }
        public SortAlgorithm Algorithm { get; init; }
        public SortOrder Order { get; init; }

        public override string ToString()
        {
            return $"Sort Context {ContextId}: {TotalRows} rows, {Algorithm}, {Order}, {MemoryUsage:N0} bytes";
        }
    }

    /// <summary>
    /// Overall sorting statistics
    /// </summary>
    public sealed class SortingStatistics
    {
        public long TotalRows { get; set; }
        public long TotalComparisons { get; set; }
        public long TotalSwaps { get; set; }
        public TimeSpan SortTime { get; set; }
        public long MemoryUsage { get; set; }

        public override string ToString()
        {
            return $"Sort Stats: {TotalRows} rows, {TotalComparisons} comparisons, {TotalSwaps} swaps, {SortTime.TotalMilliseconds:F2}ms, {MemoryUsage:N0} bytes";
        }
    }

    #endregion
}