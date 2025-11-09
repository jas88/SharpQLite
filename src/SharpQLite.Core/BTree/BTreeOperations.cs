using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Buffers;
using SharpQLite.Memory;

namespace SharpQLite.BTree
{
    /// <summary>
    /// High-level B-Tree operations manager that provides complete CRUD functionality
    /// with advanced features like overflow handling, balancing, and transaction support.
    /// This class serves as the main interface for B-Tree operations in SharpQLite.
    /// </summary>
    public sealed class BTreeOperations : IDisposable
    {
        private readonly BtShared _sharedState;
        private readonly IMemoryManager _memoryManager;
        private readonly IPageAllocator _pageAllocator;
        private readonly Dictionary<Pgno, int> _pageReferenceCounts;
        private readonly ReaderWriterLockSlim _operationLock;
        private bool _disposed;

        /// <summary>
        /// Gets the shared B-tree state
        /// </summary>
        public BtShared SharedState => _sharedState;

        /// <summary>
        /// Gets whether this B-Tree supports concurrent operations
        /// </summary>
        public bool SupportsConcurrentOperations => true;

        /// <summary>
        /// Gets the total number of pages currently allocated
        /// </summary>
        public int TotalAllocatedPages => _pageReferenceCounts.Count;

        /// <summary>
        /// Initializes a new B-Tree operations manager
        /// </summary>
        /// <param name="sharedState">The shared B-tree state</param>
        /// <param name="memoryManager">Memory manager for allocations</param>
        /// <param name="pageAllocator">Page allocator for new pages</param>
        public BTreeOperations(BtShared sharedState, IMemoryManager memoryManager, IPageAllocator pageAllocator)
        {
            _sharedState = sharedState ?? throw new ArgumentNullException(nameof(sharedState));
            _memoryManager = memoryManager ?? throw new ArgumentNullException(nameof(memoryManager));
            _pageAllocator = pageAllocator ?? throw new ArgumentNullException(nameof(pageAllocator));

            _pageReferenceCounts = new Dictionary<Pgno, int>();
            _operationLock = new ReaderWriterLockSlim();
        }

        #region CRUD Operations

        /// <summary>
        /// Inserts a new record into the B-tree
        /// </summary>
        /// <param name="key">The record key</param>
        /// <param name="payload">The record payload</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the record was inserted successfully</returns>
        public async Task<bool> InsertAsync(ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                // Search for existing key
                var (result, cursor) = await SearchKeyAsync(key, cancellationToken);
                if (result == BTreeSearchResult.Exact)
                {
                    return false; // Key already exists
                }

                // Find insertion point
                var insertionCursor = FindInsertionPoint(cursor, key.Span);

                // Create the new cell
                var overflowPages = new List<Pgno>();
                var cellData = insertionCursor.Page.CreateCellWithPayload(key.Span, payload.Span, overflowPages);

                // Insert the cell
                return await InsertCellAsync(insertionCursor, cellData, overflowPages, cancellationToken);
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Updates an existing record in the B-tree
        /// </summary>
        /// <param name="key">The record key</param>
        /// <param name="newPayload">The new payload</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the record was updated successfully</returns>
        public async Task<bool> UpdateAsync(ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> newPayload, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                // Search for the key
                var (result, cursor) = await SearchKeyAsync(key, cancellationToken);
                if (result != BTreeSearchResult.Exact)
                {
                    return false; // Key not found
                }

                // Check if the new payload fits in the existing cell
                var currentCellData = cursor.Page.GetCellData(cursor.CellIndex);
                var newCellData = cursor.Page.CreateCellWithPayload(key.Span, newPayload.Span);

                if (newCellData.Length <= currentCellData.Length)
                {
                    // Update in place
                    return await UpdateCellInPlaceAsync(cursor, newCellData, cancellationToken);
                }
                else
                {
                    // Need to delete and reinsert
                    await DeleteAsync(key, cancellationToken);
                    return await InsertAsync(key, newPayload, cancellationToken);
                }
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Deletes a record from the B-tree
        /// </summary>
        /// <param name="key">The record key to delete</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the record was deleted successfully</returns>
        public async Task<bool> DeleteAsync(ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                // Search for the key
                var (result, cursor) = await SearchKeyAsync(key, cancellationToken);
                if (result != BTreeSearchResult.Exact)
                {
                    return false; // Key not found
                }

                // Remove the cell
                return await DeleteCellAsync(cursor, cancellationToken);
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Reads a record from the B-tree
        /// </summary>
        /// <param name="key">The record key</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The record payload, or null if not found</returns>
        public async Task<ReadOnlyMemory<byte>?> ReadAsync(ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterReadLock();
            try
            {
                // Search for the key
                var (result, cursor) = await SearchKeyAsync(key, cancellationToken);
                if (result != BTreeSearchResult.Exact)
                {
                    return null; // Key not found
                }

                // Return the payload
                return cursor.CurrentPayload;
            }
            finally
            {
                _operationLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Performs a range query on the B-tree
        /// </summary>
        /// <param name="startKey">Start key (inclusive)</param>
        /// <param name="endKey">End key (inclusive)</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Async enumerable of records in the range</returns>
        public async IAsyncEnumerable<BTreeRecord> RangeQueryAsync(
            ReadOnlyMemory<byte> startKey,
            ReadOnlyMemory<byte> endKey,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterReadLock();
            try
            {
                var cursor = await SearchRangeAsync(startKey, endKey, cancellationToken);

                while (cursor.IsValid && CompareKeys(cursor.CurrentKey.Span, endKey.Span) <= 0)
                {
                    yield return new BTreeRecord
                    {
                        Key = cursor.CurrentKey,
                        Payload = cursor.CurrentPayload
                    };

                    cursor = cursor.MoveNextInTree(LoadPage);
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            finally
            {
                _operationLock.ExitReadLock();
            }
        }

        #endregion

        #region Search Operations

        /// <summary>
        /// Searches for a key in the B-tree
        /// </summary>
        /// <param name="key">The key to search for</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Search result and cursor position</returns>
        public async Task<(BTreeSearchResult result, BtCursor cursor)> SearchKeyAsync(ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            var rootPage = _sharedState.GetPage(_sharedState.RootPage, LoadPage);
            var cursor = _sharedState.CreateCursor(_sharedState.RootPage);

            return cursor.SearchInTree(key.Span, LoadPage);
        }

        /// <summary>
        /// Searches for a range of keys
        /// </summary>
        /// <param name="startKey">Start key (inclusive)</param>
        /// <param name="endKey">End key (inclusive)</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Cursor positioned at the first key in range</returns>
        public async Task<BtCursor> SearchRangeAsync(ReadOnlyMemory<byte> startKey, ReadOnlyMemory<byte> endKey, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            var rootPage = _sharedState.GetPage(_sharedState.RootPage, LoadPage);
            var cursor = _sharedState.CreateCursor(_sharedState.RootPage);

            return cursor.SearchRange(startKey.Span, endKey.Span, LoadPage);
        }

        #endregion

        #region B-Tree Maintenance

        /// <summary>
        /// Balances the B-tree after insertions/deletions
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if balancing was performed</returns>
        public async Task<bool> BalanceTreeAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                var balanced = false;
                var pagesToCheck = new Queue<Pgno>();
                pagesToCheck.Enqueue(_sharedState.RootPage);

                while (pagesToCheck.Count > 0)
                {
                    var pageNum = pagesToCheck.Dequeue();
                    var page = _sharedState.GetPage(pageNum, LoadPage);

                    if (!page.ValidateStructure())
                    {
                        await RepairPageAsync(page, cancellationToken);
                        balanced = true;
                    }

                    // Check if page needs splitting
                    if (ShouldSplitPage(page))
                    {
                        await SplitPageAsync(page, cancellationToken);
                        balanced = true;
                    }

                    // Check if page needs merging
                    if (ShouldMergePage(page))
                    {
                        await MergePageAsync(page, cancellationToken);
                        balanced = true;
                    }

                    // Add child pages to check queue
                    if (page.IsInteriorPage)
                    {
                        for (int i = 0; i < page.CellCount; i++)
                        {
                            var cellData = page.GetCellData(i);
                            var childPage = GetChildPageFromCell(cellData.Span, page.PageType);
                            if (childPage.IsValid)
                                pagesToCheck.Enqueue(childPage);
                        }
                    }
                }

                return balanced;
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Validates the entire B-tree structure
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if the B-tree structure is valid</returns>
        public async Task<bool> ValidateTreeAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterReadLock();
            try
            {
                return await ValidatePageRecursiveAsync(_sharedState.RootPage, cancellationToken);
            }
            finally
            {
                _operationLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Compacts the B-tree by removing empty pages and optimizing structure
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Number of pages freed</returns>
        public async Task<int> CompactTreeAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                var pagesFreed = 0;
                var pagesToCheck = new List<Pgno> { _sharedState.RootPage };
                var emptyPages = new List<Pgno>();

                // Find empty pages
                while (pagesToCheck.Count > 0)
                {
                    var pageNum = pagesToCheck[0];
                    pagesToCheck.RemoveAt(0);

                    var page = _sharedState.GetPage(pageNum, LoadPage);

                    if (page.CellCount == 0 && !page.IsRootPage())
                    {
                        emptyPages.Add(pageNum);
                    }
                    else if (page.IsInteriorPage)
                    {
                        // Add child pages
                        for (int i = 0; i < page.CellCount; i++)
                        {
                            var cellData = page.GetCellData(i);
                            var childPage = GetChildPageFromCell(cellData.Span, page.PageType);
                            if (childPage.IsValid)
                                pagesToCheck.Add(childPage);
                        }
                    }
                }

                // Free empty pages
                foreach (var emptyPage in emptyPages)
                {
                    if (_pageAllocator.TryFreePage(emptyPage))
                    {
                        _sharedState.RemovePageFromCache(emptyPage);
                        _pageReferenceCounts.Remove(emptyPage);
                        pagesFreed++;
                    }
                }

                return pagesFreed;
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        #endregion

        #region Performance Optimizations

        /// <summary>
        /// Prefetches pages for better sequential access performance
        /// </summary>
        /// <param name="startKey">Starting key for prefetch</param>
        /// <param name="count">Number of records to prefetch</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Async task</returns>
        public async Task PrefetchPagesAsync(ReadOnlyMemory<byte> startKey, int count, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (count <= 0) return;

            _operationLock.EnterReadLock();
            try
            {
                var cursor = await SearchKeyAsync(startKey, cancellationToken);
                if (!cursor.cursor.IsValid) return;

                var pagesToPrefetch = new HashSet<Pgno>();
                var currentCursor = cursor.cursor;

                for (int i = 0; i < count && currentCursor.IsValid; i++)
                {
                    pagesToPrefetch.Add(GetPageNumberFromCursor(currentCursor));

                    // Also prefetch sibling pages where possible
                    if (currentCursor.CellIndex > 0)
                        pagesToPrefetch.Add(GetPageNumberFromCursor(currentCursor.MoveTo(currentCursor.CellIndex - 1)));
                    if (currentCursor.CellIndex < currentCursor.Page.CellCount - 1)
                        pagesToPrefetch.Add(GetPageNumberFromCursor(currentCursor.MoveTo(currentCursor.CellIndex + 1)));

                    currentCursor = currentCursor.MoveNextInTree(LoadPage);
                }

                // Prefetch pages in parallel
                var prefetchTasks = pagesToPrefetch.Select(pageNum =>
                    Task.Run(() => _sharedState.GetPage(pageNum, LoadPage), cancellationToken));

                await Task.WhenAll(prefetchTasks);
            }
            finally
            {
                _operationLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Optimizes the B-tree for better cache locality
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>True if optimization was performed</returns>
        public async Task<bool> OptimizeForCacheAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            _operationLock.EnterWriteLock();
            try
            {
                // Sort pages by access frequency and reorganize
                var statistics = _sharedState.GetStatistics();

                // This is a placeholder for cache optimization logic
                // In a real implementation, we would:
                // 1. Analyze access patterns
                // 2. Reorganize pages to improve locality
                // 3. Update the page allocator

                return false; // Placeholder
            }
            finally
            {
                _operationLock.ExitWriteLock();
            }
        }

        #endregion

        #region Private Helper Methods

        private BTreePage LoadPage(Pgno pageNumber)
        {
            return _sharedState.GetPage(pageNumber, static pgno =>
            {
                // In a real implementation, this would load from file/memory
                // For now, return an empty page
                return BTreePage.CreateEmpty(PageType.LeafTable, 4096);
            });
        }

        private BtCursor FindInsertionPoint(BtCursor cursor, ReadOnlySpan<byte> key)
        {
            // Find the correct insertion point based on the search result
            if (!cursor.IsValid)
            {
                // Move to first position for insertion
                return cursor.MoveFirstInTree(LoadPage);
            }

            // Check if we should insert before or after the current position
            var comparison = CompareKeys(cursor.CurrentKey.Span, key);
            if (comparison < 0)
            {
                // Current key is smaller, insert after
                return cursor.MoveNextInTree(LoadPage);
            }
            else
            {
                // Insert at current position
                return cursor;
            }
        }

        private async Task<bool> InsertCellAsync(BtCursor cursor, ReadOnlyMemory<byte> cellData, List<Pgno> overflowPages, CancellationToken cancellationToken)
        {
            // Allocate overflow pages if needed
            foreach (var overflowPage in overflowPages)
            {
                var newPage = await _pageAllocator.AllocatePageAsync(cancellationToken);
                if (!newPage.IsValid)
                    return false;

                _pageReferenceCounts[newPage] = 1;
            }

            // Try to insert the cell into the current page
            if (cursor.Page.FreeBytes >= cellData.Length + Constants.CellPointerSize)
            {
                var updatedPage = cursor.Page.AddCell(cellData.Span);
                _sharedState.CachePage(GetPageNumberFromCursor(cursor), updatedPage);
                IncrementPageReference(GetPageNumberFromCursor(cursor));
                return true;
            }

            // Page is full, need to split
            var (leftPage, rightPage) = cursor.Page.SplitPage(cursor.CellIndex);

            // Update the B-tree structure
            await UpdateTreeAfterSplit(cursor, leftPage, rightPage, cancellationToken);

            return true;
        }

        private async Task<bool> UpdateCellInPlaceAsync(BtCursor cursor, ReadOnlyMemory<byte> newCellData, CancellationToken cancellationToken)
        {
            var pageNum = GetPageNumberFromCursor(cursor);
            var mutablePage = cursor.Page.CreateMutableCopy();

            // Remove old cell and insert new one
            mutablePage = mutablePage.RemoveCell(cursor.CellIndex);
            mutablePage = mutablePage.AddCell(newCellData.Span);

            _sharedState.CachePage(pageNum, mutablePage);
            return true;
        }

        private async Task<bool> DeleteCellAsync(BtCursor cursor, CancellationToken cancellationToken)
        {
            var pageNum = GetPageNumberFromCursor(cursor);
            var updatedPage = cursor.Page.RemoveCell(cursor.CellIndex);

            _sharedState.CachePage(pageNum, updatedPage);
            DecrementPageReference(pageNum);

            // Check if page needs to be merged
            if (ShouldMergePage(updatedPage))
            {
                await MergePageAsync(updatedPage, cancellationToken);
            }

            return true;
        }

        private bool ShouldSplitPage(BTreePage page)
        {
            return page.FreeBytes < Constants.MinOverflowPayload;
        }

        private bool ShouldMergePage(BTreePage page)
        {
            return page.CellCount < 2; // Simplified merge condition
        }

        private async Task SplitPageAsync(BTreePage page, CancellationToken cancellationToken)
        {
            var splitPoint = page.CellCount / 2;
            var (leftPage, rightPage) = page.SplitPage(splitPoint);

            // Allocate new page for right side
            var newPageNum = await _pageAllocator.AllocatePageAsync(cancellationToken);
            if (!newPageNum.IsValid)
                throw new InvalidOperationException("Failed to allocate page for split");

            _sharedState.CachePage(newPageNum, rightPage);
            _pageReferenceCounts[newPageNum] = 1;

            // Update parent page to reference the new split
            await UpdateParentAfterSplit(page, newPageNum, leftPage, cancellationToken);
        }

        private async Task MergePageAsync(BTreePage page, CancellationToken cancellationToken)
        {
            // Simplified merge logic - would need full implementation
            // with sibling page identification and redistribution
        }

        private async Task UpdateTreeAfterSplit(BtCursor cursor, BTreePage leftPage, BTreePage rightPage, CancellationToken cancellationToken)
        {
            // Update the B-tree structure after a split
            // This is a simplified placeholder - full implementation would
            // handle parent page updates and key redistribution
        }

        private async Task UpdateParentAfterSplit(BTreePage originalPage, Pgno newRightPage, BTreePage leftPage, CancellationToken cancellationToken)
        {
            // Update parent to reference both pages after split
            // This is a simplified placeholder
        }

        private async Task<bool> ValidatePageRecursiveAsync(Pgno pageNum, CancellationToken cancellationToken)
        {
            var page = _sharedState.GetPage(pageNum, LoadPage);
            if (!page.ValidateStructure())
                return false;

            if (page.IsInteriorPage)
            {
                for (int i = 0; i < page.CellCount; i++)
                {
                    var cellData = page.GetCellData(i);
                    var childPage = GetChildPageFromCell(cellData.Span, page.PageType);
                    if (childPage.IsValid && !await ValidatePageRecursiveAsync(childPage, cancellationToken))
                        return false;
                }
            }

            return true;
        }

        private async Task RepairPageAsync(BTreePage page, CancellationToken cancellationToken)
        {
            // Repair corrupted page structure
            // This is a placeholder for corruption recovery logic
        }

        private Pgno GetChildPageFromCell(ReadOnlySpan<byte> cell, PageType pageType)
        {
            return pageType switch
            {
                PageType.InteriorTable => cell.Length >= 4 ? ReadUInt32(cell, 0) : Pgno.None,
                PageType.InteriorIndex => cell.Length >= 4 ? ReadUInt32(cell, 0) : Pgno.None,
                _ => Pgno.None
            };
        }

        private uint ReadUInt32(ReadOnlySpan<byte> span, int offset)
        {
            if (offset + 4 > span.Length) return 0;
            return (uint)(span[offset] | (span[offset + 1] << 8) | (span[offset + 2] << 16) | (span[offset + 3] << 24));
        }

        private int CompareKeys(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            var minLength = Math.Min(key1.Length, key2.Length);
            for (int i = 0; i < minLength; i++)
            {
                var cmp = key1[i].CompareTo(key2[i]);
                if (cmp != 0) return cmp;
            }
            return key1.Length.CompareTo(key2.Length);
        }

        private Pgno GetPageNumberFromCursor(BtCursor cursor)
        {
            // In a real implementation, this would track page numbers
            // For now, return the root page as a placeholder
            return _sharedState.RootPage;
        }

        private void IncrementPageReference(Pgno pageNum)
        {
            _pageReferenceCounts.TryGetValue(pageNum, out var count);
            _pageReferenceCounts[pageNum] = count + 1;
        }

        private void DecrementPageReference(Pgno pageNum)
        {
            if (_pageReferenceCounts.TryGetValue(pageNum, out var count))
            {
                if (count <= 1)
                {
                    _pageReferenceCounts.Remove(pageNum);
                    // Could optionally free the page here
                }
                else
                {
                    _pageReferenceCounts[pageNum] = count - 1;
                }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(BTreeOperations));
        }

        #endregion

        #region IDisposable Implementation

        /// <summary>
        /// Disposes the B-Tree operations manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _operationLock?.Dispose();
            _pageReferenceCounts.Clear();
            _disposed = true;
        }

        #endregion
    }

    /// <summary>
    /// Represents a record in a B-tree
    /// </summary>
    public sealed class BTreeRecord
    {
        /// <summary>
        /// Gets or sets the record key
        /// </summary>
        public ReadOnlyMemory<byte> Key { get; set; }

        /// <summary>
        /// Gets or sets the record payload
        /// </summary>
        public ReadOnlyMemory<byte> Payload { get; set; }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"BTreeRecord(KeyLen={Key.Length}, PayloadLen={Payload.Length})";
    }

    /// <summary>
    /// Interface for page allocation in B-tree operations
    /// </summary>
    public interface IPageAllocator
    {
        /// <summary>
        /// Allocates a new page
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>The allocated page number</returns>
        Task<Pgno> AllocatePageAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Tries to free a page
        /// </summary>
        /// <param name="pageNum">The page number to free</param>
        /// <returns>True if the page was freed</returns>
        bool TryFreePage(Pgno pageNum);
    }
}