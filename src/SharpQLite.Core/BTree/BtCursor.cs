using System;
using System.Runtime.CompilerServices;

namespace SharpQLite.BTree
{
    /// <summary>
    /// Represents a B-tree cursor that maintains position within a B-tree structure.
    /// This is the managed equivalent of SQLite's BtCursor structure, using modern C# patterns
    /// with Memory/Span for safe buffer management instead of pointer arithmetic.
    /// </summary>
    public readonly struct BtCursor : IEquatable<BtCursor>
    {
        private readonly BTreePage _page;
        private readonly int _cellIndex;
        private readonly CursorState _state;
        private readonly Pgno _rootPage;
        private readonly BTreePageFlags _pageFlags;

        /// <summary>
        /// Gets the current page the cursor is positioned on
        /// </summary>
        public BTreePage Page => _page;

        /// <summary>
        /// Gets the current cell index on the page
        /// </summary>
        public int CellIndex => _cellIndex;

        /// <summary>
        /// Gets the cursor state indicating position validity
        /// </summary>
        public CursorState State => _state;

        /// <summary>
        /// Gets the root page number of the B-tree this cursor navigates
        /// </summary>
        public Pgno RootPage => _rootPage;

        /// <summary>
        /// Gets the page flags for the cursor's current page
        /// </summary>
        public BTreePageFlags PageFlags => _pageFlags;

        /// <summary>
        /// Gets whether the cursor is positioned on a valid cell
        /// </summary>
        public bool IsValid => _state == CursorState.Valid && _cellIndex >= 0 && _cellIndex < _page.CellCount;

        /// <summary>
        /// Gets whether the cursor is at the beginning of the B-tree
        /// </summary>
        public bool IsAtBeginning => _state == CursorState.AtBeginning || (_state == CursorState.Valid && _cellIndex == 0);

        /// <summary>
        /// Gets whether the cursor is at the end of the B-tree
        /// </summary>
        public bool IsAtEnd => _state == CursorState.AtEnd || (_state == CursorState.Valid && _cellIndex >= _page.CellCount - 1);

        /// <summary>
        /// Gets whether the cursor is on an interior page
        /// </summary>
        public bool IsOnInteriorPage => _page.IsInteriorPage;

        /// <summary>
        /// Gets whether the cursor is on a leaf page
        /// </summary>
        public bool IsOnLeafPage => _page.IsLeafPage;

        /// <summary>
        /// Gets the current key value for the cursor position
        /// </summary>
        public ReadOnlyMemory<byte> CurrentKey
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Cursor is not positioned on a valid cell");
                return GetCellKey();
            }
        }

        /// <summary>
        /// Gets the current payload for the cursor position
        /// </summary>
        public ReadOnlyMemory<byte> CurrentPayload
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Cursor is not positioned on a valid cell");
                return GetCellPayload();
            }
        }

        /// <summary>
        /// Initializes a new B-tree cursor
        /// </summary>
        /// <param name="page">The page the cursor starts on</param>
        /// <param name="cellIndex">The initial cell index</param>
        /// <param name="state">The initial cursor state</param>
        /// <param name="rootPage">The root page of the B-tree</param>
        public BtCursor(BTreePage page, int cellIndex = -1, CursorState state = CursorState.Invalid, Pgno rootPage = default)
        {
            _page = page;
            _cellIndex = cellIndex;
            _state = state;
            _rootPage = rootPage.IsValid ? rootPage : Constants.FirstPage;
            _pageFlags = page.IsValid ? page.Flags : BTreePageFlags.None;
        }

        /// <summary>
        /// Creates an invalid cursor
        /// </summary>
        /// <param name="rootPage">The root page of the B-tree</param>
        /// <returns>An invalid cursor</returns>
        public static BtCursor CreateInvalid(Pgno rootPage = default)
        {
            return new BtCursor(default, -1, CursorState.Invalid, rootPage);
        }

        /// <summary>
        /// Creates a cursor positioned at the beginning of the page
        /// </summary>
        /// <param name="page">The page to position on</param>
        /// <param name="rootPage">The root page of the B-tree</param>
        /// <returns>A cursor positioned at the beginning</returns>
        public static BtCursor CreateAtBeginning(BTreePage page, Pgno rootPage = default)
        {
            if (!page.IsValid) throw new ArgumentException("Page is not valid");
            if (page.CellCount == 0)
                return new BtCursor(page, -1, CursorState.AtBeginning, rootPage);
            
            return new BtCursor(page, 0, CursorState.Valid, rootPage);
        }

        /// <summary>
        /// Creates a cursor positioned at the end of the page
        /// </summary>
        /// <param name="page">The page to position on</param>
        /// <param name="rootPage">The root page of the B-tree</param>
        /// <returns>A cursor positioned at the end</returns>
        public static BtCursor CreateAtEnd(BTreePage page, Pgno rootPage = default)
        {
            if (!page.IsValid) throw new ArgumentException("Page is not valid");
            if (page.CellCount == 0)
                return new BtCursor(page, -1, CursorState.AtEnd, rootPage);
            
            return new BtCursor(page, page.CellCount - 1, CursorState.Valid, rootPage);
        }

        /// <summary>
        /// Moves the cursor to the next position
        /// </summary>
        /// <returns>A new cursor moved to the next position</returns>
        public BtCursor MoveNext()
        {
            if (!IsValid && _state != CursorState.AtBeginning)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            if (_state == CursorState.AtBeginning)
            {
                return CreateAtBeginning(_page, _rootPage);
            }

            if (_cellIndex >= _page.CellCount - 1)
            {
                return new BtCursor(_page, _cellIndex, CursorState.AtEnd, _rootPage);
            }

            return new BtCursor(_page, _cellIndex + 1, CursorState.Valid, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to the previous position
        /// </summary>
        /// <returns>A new cursor moved to the previous position</returns>
        public BtCursor MovePrevious()
        {
            if (!IsValid && _state != CursorState.AtEnd)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            if (_state == CursorState.AtEnd)
            {
                return CreateAtEnd(_page, _rootPage);
            }

            if (_cellIndex <= 0)
            {
                return new BtCursor(_page, _cellIndex, CursorState.AtBeginning, _rootPage);
            }

            return new BtCursor(_page, _cellIndex - 1, CursorState.Valid, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to the first position
        /// </summary>
        /// <returns>A cursor positioned at the first position</returns>
        public BtCursor MoveFirst()
        {
            return CreateAtBeginning(_page, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to the last position
        /// </summary>
        /// <returns>A cursor positioned at the last position</returns>
        public BtCursor MoveLast()
        {
            return CreateAtEnd(_page, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to a specific cell index
        /// </summary>
        /// <param name="cellIndex">The cell index to move to</param>
        /// <returns>A cursor positioned at the specified cell index</returns>
        public BtCursor MoveTo(int cellIndex)
        {
            if (cellIndex < 0 || cellIndex >= _page.CellCount)
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            return new BtCursor(_page, cellIndex, CursorState.Valid, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to a new page
        /// </summary>
        /// <param name="newPage">The new page to position on</param>
        /// <param name="cellIndex">The cell index on the new page</param>
        /// <returns>A cursor positioned on the new page</returns>
        public BtCursor MoveToPage(BTreePage newPage, int cellIndex = 0)
        {
            if (!newPage.IsValid) throw new ArgumentException("Page is not valid");
            
            var state = (cellIndex >= 0 && cellIndex < newPage.CellCount) 
                ? CursorState.Valid 
                : CursorState.Invalid;

            return new BtCursor(newPage, cellIndex, state, _rootPage);
        }

        /// <summary>
        /// Searches for a key on the current page
        /// </summary>
        /// <param name="key">The key to search for</param>
        /// <returns>The search result and potentially a new cursor position</returns>
        public (BTreeSearchResult result, BtCursor cursor) Search(ReadOnlySpan<byte> key)
        {
            if (!_page.IsValid) throw new InvalidOperationException("Page is not valid");

            // Binary search for the key
            int left = 0;
            int right = _page.CellCount - 1;
            int bestMatch = -1;

            while (left <= right)
            {
                int mid = (left + right) / 2;
                var midKey = GetKeyAtIndex(mid);
                var comparison = CompareKeys(key, midKey);

                if (comparison == 0)
                {
                    // Exact match found
                    return (BTreeSearchResult.Exact, MoveTo(mid));
                }
                else if (comparison < 0)
                {
                    right = mid - 1;
                }
                else
                {
                    bestMatch = mid;
                    left = mid + 1;
                }
            }

            if (bestMatch == -1)
            {
                // Key is smaller than all keys on this page
                return (BTreeSearchResult.OutOfRange, CreateAtBeginning(_page, _rootPage));
            }

            // Return the insertion point
            return (BTreeSearchResult.InsertionPoint, MoveTo(bestMatch));
        }

        /// <summary>
        /// Gets the key at the specified cell index
        /// </summary>
        /// <param name="cellIndex">The cell index</param>
        /// <returns>The key data</returns>
        private ReadOnlySpan<byte> GetKeyAtIndex(int cellIndex)
        {
            var cellData = _page.GetCellData(cellIndex);
            var format = BTreeHelper.GetCellHeaderFormat(_page.PageType);

            return format switch
            {
                CellHeaderFormat.LeafTable => GetRowIdFromCell(cellData.Span),
                CellHeaderFormat.InteriorIndex => GetKeyFromInteriorIndexCell(cellData.Span),
                CellHeaderFormat.LeafIndex => GetKeyFromLeafIndexCell(cellData.Span),
                _ => throw new InvalidOperationException($"Unsupported page type: {_page.PageType}")
            };
        }

        /// <summary>
        /// Gets the key from the current cursor position
        /// </summary>
        /// <returns>The key data</returns>
        private ReadOnlyMemory<byte> GetCellKey()
        {
            var cellData = _page.GetCellData(_cellIndex);
            var format = BTreeHelper.GetCellHeaderFormat(_page.PageType);

            return format switch
            {
                CellHeaderFormat.LeafTable => GetRowIdFromCell(cellData.Span).ToArray(),
                CellHeaderFormat.InteriorIndex => GetKeyFromInteriorIndexCell(cellData.Span).ToArray(),
                CellHeaderFormat.LeafIndex => GetKeyFromLeafIndexCell(cellData.Span).ToArray(),
                _ => throw new InvalidOperationException($"Unsupported page type: {_page.PageType}")
            };
        }

        /// <summary>
        /// Gets the payload from the current cursor position
        /// </summary>
        /// <returns>The payload data</returns>
        private ReadOnlyMemory<byte> GetCellPayload()
        {
            var cellData = _page.GetCellData(_cellIndex);
            var format = BTreeHelper.GetCellHeaderFormat(_page.PageType);

            return format switch
            {
                CellHeaderFormat.LeafTable => GetPayloadFromLeafTableCell(cellData.Span),
                CellHeaderFormat.InteriorIndex => GetPayloadFromInteriorIndexCell(cellData.Span),
                CellHeaderFormat.LeafIndex => GetPayloadFromLeafIndexCell(cellData.Span),
                _ => throw new InvalidOperationException($"Unsupported page type: {_page.PageType}")
            };
        }

        /// <summary>
        /// Extracts the rowid (key) from a leaf table cell
        /// </summary>
        private ReadOnlySpan<byte> GetRowIdFromCell(ReadOnlySpan<byte> cell)
        {
            // Rowid is a variable-length integer at the start of the cell
            var rowid = ReadVarInt(cell, 0, out var bytes);
            var result = new byte[8];
            WriteVarInt(result, 0, rowid);
            return result.AsSpan(0, bytes);
        }

        /// <summary>
        /// Extracts the key from an interior index cell
        /// </summary>
        private ReadOnlySpan<byte> GetKeyFromInteriorIndexCell(ReadOnlySpan<byte> cell)
        {
            // Skip 4-byte child page pointer, then read payload which contains the key
            if (cell.Length < 4) return ReadOnlySpan<byte>.Empty;
            
            var payloadOffset = 4;
            var keySize = ReadVarInt(cell, payloadOffset, out var sizeBytes);
            return cell.Slice(payloadOffset + sizeBytes, (int)keySize);
        }

        /// <summary>
        /// Extracts the key from a leaf index cell
        /// </summary>
        private ReadOnlySpan<byte> GetKeyFromLeafIndexCell(ReadOnlySpan<byte> cell)
        {
            // Payload size is at the start, followed by the key
            var keySize = ReadVarInt(cell, 0, out var sizeBytes);
            return cell.Slice(sizeBytes, (int)keySize);
        }

        /// <summary>
        /// Extracts the payload from a leaf table cell
        /// </summary>
        private ReadOnlyMemory<byte> GetPayloadFromLeafTableCell(ReadOnlySpan<byte> cell)
        {
            // Skip rowid, then read payload
            var rowidSize = GetVarIntSize(cell, 0);
            var payloadOffset = rowidSize;
            var payloadSize = ReadVarInt(cell, payloadOffset, out var sizeBytes);
            return cell.Slice(payloadOffset + sizeBytes, (int)payloadSize).ToArray();
        }

        /// <summary>
        /// Extracts the payload from an interior index cell
        /// </summary>
        private ReadOnlyMemory<byte> GetPayloadFromInteriorIndexCell(ReadOnlySpan<byte> cell)
        {
            // Skip child page and key, extract remaining payload
            var payloadOffset = 4; // Skip child page
            var keySize = ReadVarInt(cell, payloadOffset, out var sizeBytes);
            payloadOffset += sizeBytes + (int)keySize; // Skip key
            
            if (payloadOffset >= cell.Length) return ReadOnlyMemory<byte>.Empty;
            return cell.Slice(payloadOffset).ToArray();
        }

        /// <summary>
        /// Extracts the payload from a leaf index cell
        /// </summary>
        private ReadOnlyMemory<byte> GetPayloadFromLeafIndexCell(ReadOnlySpan<byte> cell)
        {
            // Skip key, extract remaining payload
            var keySize = ReadVarInt(cell, 0, out var sizeBytes);
            var payloadOffset = sizeBytes + (int)keySize;
            
            if (payloadOffset >= cell.Length) return ReadOnlyMemory<byte>.Empty;
            return cell.Slice(payloadOffset).ToArray();
        }

        /// <summary>
        /// Compares two keys
        /// </summary>
        private static int CompareKeys(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            var minLength = Math.Min(key1.Length, key2.Length);
            for (int i = 0; i < minLength; i++)
            {
                var cmp = key1[i].CompareTo(key2[i]);
                if (cmp != 0) return cmp;
            }
            return key1.Length.CompareTo(key2.Length);
        }

        /// <summary>
        /// Reads a variable-length integer
        /// </summary>
        private static ulong ReadVarInt(ReadOnlySpan<byte> data, int offset, out int bytesConsumed)
        {
            bytesConsumed = 0;
            ulong result = 0;

            for (int i = 0; i < 9; i++)
            {
                if (offset + i >= data.Length) break;

                var b = data[offset + i];
                result |= (ulong)(b & 0x7F) << (i * 7);
                bytesConsumed++;

                if ((b & 0x80) == 0) break;
            }

            return result;
        }

        /// <summary>
        /// Gets the size of a variable-length integer
        /// </summary>
        private static int GetVarIntSize(ReadOnlySpan<byte> data, int offset)
        {
            for (int i = 0; i < 9; i++)
            {
                if (offset + i >= data.Length) return 0;
                if ((data[offset + i] & 0x80) == 0) return i + 1;
            }
            return 9;
        }

        /// <summary>
        /// Writes a variable-length integer
        /// </summary>
        private static void WriteVarInt(Span<byte> buffer, int offset, ulong value)
        {
            int i = 0;
            while (i < 9 && (value >= 0x80 || i < 8))
            {
                buffer[offset + i] = (byte)((value & 0x7F) | 0x80);
                value >>= 7;
                i++;
            }
            buffer[offset + i] = (byte)(value & 0x7F);
        }

        /// <summary>
        /// Moves the cursor to the first record in the B-tree (traverses to leftmost leaf)
        /// </summary>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>A cursor positioned at the first record</returns>
        public BtCursor MoveFirstInTree(Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (!IsValid && _state != CursorState.AtBeginning)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            var currentPage = _page;
            var currentCellIndex = 0;

            // Traverse down to the leftmost leaf page
            while (currentPage.IsInteriorPage)
            {
                if (currentPage.CellCount == 0)
                    break; // Empty interior page

                // Get the leftmost child page
                var firstCellData = currentPage.GetCellData(0);
                var childPage = GetChildPageFromCell(firstCellData.Span, currentPage.PageType);

                if (!childPage.IsValid || pageLoader == null)
                    break;

                currentPage = childPage;
                currentCellIndex = 0;
            }

            // Position on the first cell of the leaf page
            if (currentPage.CellCount > 0)
            {
                return new BtCursor(currentPage, 0, CursorState.Valid, _rootPage);
            }
            else
            {
                return new BtCursor(currentPage, -1, CursorState.AtBeginning, _rootPage);
            }
        }

        /// <summary>
        /// Moves the cursor to the last record in the B-tree (traverses to rightmost leaf)
        /// </summary>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>A cursor positioned at the last record</returns>
        public BtCursor MoveLastInTree(Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (!IsValid && _state != CursorState.AtEnd)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            var currentPage = _page;

            // Traverse down to the rightmost leaf page
            while (currentPage.IsInteriorPage)
            {
                Pgno childPage;

                // For interior pages, check the rightmost child first
                if (currentPage.PageType == PageType.InteriorTable && currentPage.RightChild.IsValid)
                {
                    childPage = currentPage.RightChild;
                }
                else if (currentPage.CellCount > 0)
                {
                    // Get the rightmost child from the last cell
                    var lastCellData = currentPage.GetCellData(currentPage.CellCount - 1);
                    childPage = GetChildPageFromCell(lastCellData.Span, currentPage.PageType);
                }
                else
                {
                    break; // Empty interior page
                }

                if (!childPage.IsValid || pageLoader == null)
                    break;

                currentPage = pageLoader(childPage);
            }

            // Position on the last cell of the leaf page
            if (currentPage.CellCount > 0)
            {
                return new BtCursor(currentPage, currentPage.CellCount - 1, CursorState.Valid, _rootPage);
            }
            else
            {
                return new BtCursor(currentPage, -1, CursorState.AtEnd, _rootPage);
            }
        }

        /// <summary>
        /// Moves the cursor to the next record in the B-tree, handling page boundaries
        /// </summary>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>A cursor moved to the next record, or at end if no more records</returns>
        public BtCursor MoveNextInTree(Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (!IsValid && _state != CursorState.AtBeginning)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            if (_state == CursorState.AtBeginning)
            {
                return MoveFirstInTree(pageLoader);
            }

            if (_state == CursorState.AtEnd)
            {
                return this; // Already at end
            }

            // Try to move to next cell on current page
            if (_cellIndex < _page.CellCount - 1)
            {
                return MoveTo(_cellIndex + 1);
            }

            // At end of current page, need to move to parent's next sibling
            // This is a simplified implementation - a full implementation would track the path
            return new BtCursor(_page, _cellIndex, CursorState.AtEnd, _rootPage);
        }

        /// <summary>
        /// Moves the cursor to the previous record in the B-tree, handling page boundaries
        /// </summary>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>A cursor moved to the previous record, or at beginning if no more records</returns>
        public BtCursor MovePreviousInTree(Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (!IsValid && _state != CursorState.AtEnd)
                throw new InvalidOperationException("Cannot move cursor from invalid state");

            if (_state == CursorState.AtEnd)
            {
                return MoveLastInTree(pageLoader);
            }

            if (_state == CursorState.AtBeginning)
            {
                return this; // Already at beginning
            }

            // Try to move to previous cell on current page
            if (_cellIndex > 0)
            {
                return MoveTo(_cellIndex - 1);
            }

            // At beginning of current page, need to move to parent's previous sibling
            // This is a simplified implementation - a full implementation would track the path
            return new BtCursor(_page, _cellIndex, CursorState.AtBeginning, _rootPage);
        }

        /// <summary>
        /// Searches for a key in the B-tree using the standard SQLite search algorithm
        /// </summary>
        /// <param name="key">The key to search for</param>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>Search result and potentially updated cursor position</returns>
        public (BTreeSearchResult result, BtCursor cursor) SearchInTree(ReadOnlySpan<byte> key, Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (pageLoader == null)
                throw new ArgumentNullException(nameof(pageLoader));

            var currentPage = _page.IsValid ? _page : pageLoader(_rootPage);
            var searchPath = new List<(BTreePage page, int cellIndex)>();

            while (true)
            {
                if (!currentPage.IsValid)
                    return (BTreeSearchResult.Error, this);

                // Search on current page
                var (result, tempCursor) = new BtCursor(currentPage, 0, CursorState.Valid, _rootPage).Search(key);
                searchPath.Add((currentPage, tempCursor.CellIndex));

                if (result == BTreeSearchResult.Exact)
                {
                    return (result, tempCursor);
                }

                if (currentPage.IsLeafPage)
                {
                    // On leaf page and no exact match found
                    return (result, tempCursor);
                }

                // Interior page - navigate to child page
                var childPage = GetChildPageForSearch(currentPage, tempCursor.CellIndex, key, result);
                if (!childPage.IsValid)
                {
                    return (BTreeSearchResult.Error, this);
                }

                currentPage = pageLoader(childPage);
            }
        }

        /// <summary>
        /// Searches for a key range in the B-tree
        /// </summary>
        /// <param name="startKey">The start key (inclusive)</param>
        /// <param name="endKey">The end key (inclusive)</param>
        /// <param name="pageLoader">Function to load pages when traversing</param>
        /// <returns>Cursor positioned at first key in range, or invalid if range is empty</returns>
        public BtCursor SearchRange(ReadOnlySpan<byte> startKey, ReadOnlySpan<byte> endKey, Func<Pgno, BTreePage>? pageLoader = null)
        {
            if (pageLoader == null)
                throw new ArgumentNullException(nameof(pageLoader));

            // Find the first key >= startKey
            var (result, cursor) = SearchInTree(startKey, pageLoader);

            if (!cursor.IsValid)
            {
                // Try to move to next if we didn't find exact match
                cursor = cursor.MoveNextInTree(pageLoader);
            }

            // Check if the cursor is within the range
            if (cursor.IsValid && CompareKeys(cursor.CurrentKey.Span, endKey) <= 0)
            {
                return cursor;
            }

            return CreateInvalid(_rootPage);
        }

        /// <summary>
        /// Creates a bookmark for the current cursor position
        /// </summary>
        /// <returns>A bookmark that can be used to restore cursor position</returns>
        public CursorBookmark CreateBookmark()
        {
            if (!IsValid)
                throw new InvalidOperationException("Cannot create bookmark for invalid cursor position");

            return new CursorBookmark
            {
                PageNumber = GetPageNumberFromPage(_page), // Would need to be tracked externally
                CellIndex = _cellIndex,
                Key = CurrentKey.ToArray(),
                RootPage = _rootPage
            };
        }

        /// <summary>
        /// Restores cursor position from a bookmark
        /// </summary>
        /// <param name="bookmark">The bookmark to restore from</param>
        /// <param name="pageLoader">Function to load pages</param>
        /// <returns>A cursor positioned at the bookmarked location</returns>
        public BtCursor RestoreFromBookmark(CursorBookmark bookmark, Func<Pgno, BTreePage> pageLoader)
        {
            if (bookmark == null)
                throw new ArgumentNullException(nameof(bookmark));
            if (pageLoader == null)
                throw new ArgumentNullException(nameof(pageLoader));

            var page = pageLoader(bookmark.PageNumber);
            if (!page.IsValid)
                throw new InvalidOperationException($"Failed to load page {bookmark.PageNumber}");

            // Verify the key still exists at the bookmarked position
            if (bookmark.CellIndex < page.CellCount)
            {
                var tempCursor = new BtCursor(page, bookmark.CellIndex, CursorState.Valid, _rootPage);
                if (tempCursor.CurrentKey.Span.SequenceEqual(bookmark.Key))
                {
                    return tempCursor;
                }
            }

            // Key may have moved - search for it
            return new BtCursor(page, 0, CursorState.Valid, _rootPage).Search(bookmark.Key).cursor;
        }

        /// <summary>
        /// Gets the child page number from a cell
        /// </summary>
        private Pgno GetChildPageFromCell(ReadOnlySpan<byte> cell, PageType pageType)
        {
            return pageType switch
            {
                PageType.InteriorTable => cell.Length >= 4 ? ReadUInt32(cell, 0) : Pgno.None,
                PageType.InteriorIndex => cell.Length >= 4 ? ReadUInt32(cell, 0) : Pgno.None,
                _ => Pgno.None
            };
        }

        /// <summary>
        /// Gets the appropriate child page for search continuation
        /// </summary>
        private Pgno GetChildPageForSearch(BTreePage page, int cellIndex, ReadOnlySpan<byte> key, BTreeSearchResult result)
        {
            if (page.PageType == PageType.InteriorTable)
            {
                // For table B-trees, use right child if key is larger than all cells
                if (result == BTreeSearchResult.OutOfRange && cellIndex == page.CellCount - 1)
                {
                    return page.RightChild;
                }
                // Otherwise use child page from the cell
                else if (cellIndex < page.CellCount)
                {
                    var cellData = page.GetCellData(cellIndex);
                    return GetChildPageFromCell(cellData.Span, page.PageType);
                }
            }
            else if (page.PageType == PageType.InteriorIndex)
            {
                // For index B-trees, use the cell's child page
                if (cellIndex < page.CellCount)
                {
                    var cellData = page.GetCellData(cellIndex);
                    return GetChildPageFromCell(cellData.Span, page.PageType);
                }
            }

            return Pgno.None;
        }

        /// <summary>
        /// Gets the page number from a page (placeholder - would need external tracking)
        /// </summary>
        private Pgno GetPageNumberFromPage(BTreePage page)
        {
            // In a real implementation, this would be tracked externally or stored in the page
            // For now, return a placeholder
            return Pgno.None;
        }

        
        /// <summary>
        /// Reads a 32-bit unsigned integer from a span
        /// </summary>
        private static uint ReadUInt32(ReadOnlySpan<byte> span, int offset)
        {
            if (offset + 4 > span.Length) return 0;
            return (uint)(span[offset] | (span[offset + 1] << 8) | (span[offset + 2] << 16) | (span[offset + 3] << 24));
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(BtCursor other)
        {
            return _page.Equals(other._page) && 
                   _cellIndex == other._cellIndex && 
                   _state == other._state && 
                   _rootPage == other._rootPage;
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is BtCursor other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_page);
            hash.Add(_cellIndex);
            hash.Add(_state);
            hash.Add(_rootPage);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"BtCursor({_page.PageType}, idx={_cellIndex}, state={_state})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(BtCursor left, BtCursor right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(BtCursor left, BtCursor right) => !left.Equals(right);
    }
}