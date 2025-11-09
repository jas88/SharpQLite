using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Linq;

namespace SharpQLite.BTree
{
    /// <summary>
    /// Represents a B-tree page structure using Memory<byte> for safe buffer management.
    /// This is the foundational structure for all B-tree operations in SharpQLite.
    /// Maps to SQLite's MemPage structure but uses modern C# memory patterns.
    /// </summary>
    public readonly struct BTreePage : IEquatable<BTreePage>
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly int _pageSize;

        /// <summary>
        /// Gets the page data as read-only memory
        /// </summary>
        public ReadOnlyMemory<byte> Data => _data;

        /// <summary>
        /// Gets the page size in bytes
        /// </summary>
        public int PageSize => _pageSize;

        /// <summary>
        /// Gets whether this page is valid (has data)
        /// </summary>
        public bool IsValid => _data.Length > 0 && _data.Length == _pageSize;

        /// <summary>
        /// Gets the page type (derived from header flags)
        /// </summary>
        public PageType PageType
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                return BTreeHelper.GetPageType(GetFlags());
            }
        }

        /// <summary>
        /// Gets the page flags
        /// </summary>
        public BTreePageFlags Flags
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                return GetFlags();
            }
        }

        /// <summary>
        /// Gets the number of cells on this page
        /// </summary>
        public ushort CellCount
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                return ReadUInt16(3);
            }
        }

        /// <summary>
        /// Gets the start of the cell content area
        /// </summary>
        public ushort CellContentStart
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                return ReadUInt16(5);
            }
        }

        /// <summary>
        /// Gets the number of free bytes on this page
        /// </summary>
        public ushort FreeBytes
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                return ReadUInt16(7);
            }
        }

        /// <summary>
        /// Gets the rightmost child page number (interior pages only)
        /// </summary>
        public Pgno RightChild
        {
            get
            {
                if (!IsValid) throw new InvalidOperationException("Page is not valid");
                if (!IsInteriorPage) throw new InvalidOperationException("Right child only available on interior pages");
                return ReadUInt32(8);
            }
        }

        /// <summary>
        /// Gets whether this is an interior page
        /// </summary>
        public bool IsInteriorPage => PageType == PageType.InteriorTable || PageType == PageType.InteriorIndex;

        /// <summary>
        /// Gets whether this is a leaf page
        /// </summary>
        public bool IsLeafPage => !IsInteriorPage;

        /// <summary>
        /// Gets whether this is a table B-tree
        /// </summary>
        public bool IsTablePage => PageType == PageType.InteriorTable || PageType == PageType.LeafTable;

        /// <summary>
        /// Gets whether this is an index B-tree
        /// </summary>
        public bool IsIndexPage => !IsTablePage;

        /// <summary>
        /// Initializes a new B-tree page
        /// </summary>
        /// <param name="data">The page data</param>
        /// <param name="pageSize">The page size</param>
        public BTreePage(ReadOnlyMemory<byte> data, int pageSize)
        {
            if (data.Length != pageSize)
                throw new ArgumentException($"Data length ({data.Length}) must equal page size ({pageSize})");
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize), $"Page size must be between {Constants.MinPageSize} and {Constants.MaxPageSize}");

            _data = data;
            _pageSize = pageSize;
        }

        /// <summary>
        /// Creates a B-tree page from existing data
        /// </summary>
        /// <param name="data">The page data</param>
        /// <returns>A new B-tree page</returns>
        public static BTreePage FromData(ReadOnlyMemory<byte> data)
        {
            return new BTreePage(data, data.Length);
        }

        /// <summary>
        /// Creates an empty B-tree page with the specified type
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <param name="pageType">The page type</param>
        /// <returns>A new empty B-tree page</returns>
        public static BTreePage CreateEmpty(int pageSize, PageType pageType)
        {
            var buffer = new byte[pageSize];
            var page = new BTreePage(buffer, pageSize);
            
            // Initialize the page header
            Span<byte> span = buffer;
            span[0] = (byte)pageType; // Page type
            WriteUInt16(span, 3, 0);  // Cell count
            WriteUInt16(span, 5, (ushort)(pageSize - Constants.CellPointerSize)); // Cell content start
            WriteUInt16(span, 7, (ushort)(pageSize - Constants.BtreePageHeaderSize - Constants.CellPointerSize)); // Free bytes

            if (pageType == PageType.InteriorTable || pageType == PageType.InteriorIndex)
            {
                WriteUInt32(span, 8, 0); // Right child
            }

            return page;
        }

        /// <summary>
        /// Gets the cell pointer at the specified index
        /// </summary>
        /// <param name="cellIndex">The cell index</param>
        /// <returns>The cell pointer</returns>
        public CellPointer GetCellPointer(int cellIndex)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (cellIndex < 0 || cellIndex >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            var offset = BTreeHelper.GetCellPointerPosition(cellIndex, CellCount, _pageSize);
            return ReadUInt16(offset);
        }

        /// <summary>
        /// Gets the cell data at the specified index
        /// </summary>
        /// <param name="cellIndex">The cell index</param>
        /// <returns>The cell data</returns>
        public ReadOnlyMemory<byte> GetCellData(int cellIndex)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (cellIndex < 0 || cellIndex >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            var cellPointer = GetCellPointer(cellIndex);
            var offset = cellPointer;

            // Determine cell size based on page type and cell content
            var cellSize = GetCellSize(offset);
            return _data.Slice(offset, cellSize);
        }

        /// <summary>
        /// Gets the free space region on the page
        /// </summary>
        /// <returns>A tuple containing the start offset and size of the free space</returns>
        public (int offset, int size) GetFreeSpace()
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            
            // Free space is between cell content area and cell pointer array
            var cellPointerStart = _pageSize - CellCount * Constants.CellPointerSize;
            return (CellContentStart, cellPointerStart - CellContentStart);
        }

        /// <summary>
        /// Validates the page structure
        /// </summary>
        /// <returns>True if the page structure is valid</returns>
        public bool Validate()
        {
            if (!IsValid) return false;

            try
            {
                // Check page type
                var pageType = PageType;
                if (!Enum.IsDefined(pageType)) return false;

                // Check cell count
                if (CellCount > (_pageSize - Constants.BtreePageHeaderSize) / Constants.CellPointerSize) return false;

                // Check cell content start
                if (CellContentStart < GetHeaderSize() || CellContentStart >= _pageSize) return false;

                // Check free bytes calculation
                var (_, freeSize) = GetFreeSpace();
                if (FreeBytes != freeSize) return false;

                // For interior pages, check right child
                if (IsInteriorPage && RightChild == Pgno.None && CellCount > 0) return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the header size for the current page type
        /// </summary>
        /// <returns>The header size in bytes</returns>
        private int GetHeaderSize()
        {
            return IsInteriorPage ? 12 : 8; // Interior pages have 4-byte right child pointer
        }

        /// <summary>
        /// Estimates the size of a cell starting at the specified offset
        /// </summary>
        /// <param name="offset">The cell offset</param>
        /// <returns>The estimated cell size in bytes</returns>
        private int GetCellSize(int offset)
        {
            if (offset >= _pageSize) return 0;

            var format = BTreeHelper.GetCellHeaderFormat(PageType);
            var span = _data.Span;

            switch (format)
            {
                case CellHeaderFormat.LeafTable:
                    // Leaf table: [varint rowid][payload size][payload...]
                    var rowidSize = ReadVarIntSize(span, offset);
                    var payloadSizeOffset = offset + rowidSize;
                    var payloadSize = ReadVarInt(span, payloadSizeOffset, out var payloadSizeBytes);
                    return rowidSize + payloadSizeBytes + payloadSize;

                case CellHeaderFormat.InteriorIndex:
                    // Interior index: [4-byte child page][payload size][payload...]
                    return 4 + ReadVarIntSize(span, offset + 4) + ReadVarInt(span, offset + 4, out var bytes);

                case CellHeaderFormat.LeafIndex:
                    // Leaf index: [payload size][payload...]
                    var size = ReadVarInt(span, offset, out var sizeBytes);
                    return sizeBytes + size;

                default:
                    throw new InvalidOperationException($"Unsupported cell header format: {format}");
            }
        }

        /// <summary>
        /// Reads the page flags from the data
        /// </summary>
        /// <returns>The page flags</returns>
        private BTreePageFlags GetFlags()
        {
            var pageType = (PageType)_data.Span[0];
            return BTreeHelper.GetPageFlags(pageType);
        }

        /// <summary>
        /// Reads a 16-bit unsigned integer from the specified offset
        /// </summary>
        private ushort ReadUInt16(int offset)
        {
            if (offset + 2 > _data.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            var span = _data.Span;
            return (ushort)(span[offset] | (span[offset + 1] << 8));
        }

        /// <summary>
        /// Reads a 32-bit unsigned integer from the specified offset
        /// </summary>
        private uint ReadUInt32(int offset)
        {
            if (offset + 4 > _data.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            var span = _data.Span;
            return (uint)(span[offset] | (span[offset + 1] << 8) | (span[offset + 2] << 16) | (span[offset + 3] << 24));
        }

        /// <summary>
        /// Reads a variable-length integer from the specified offset
        /// </summary>
        private ulong ReadVarInt(ReadOnlySpan<byte> span, int offset, out int bytesConsumed)
        {
            bytesConsumed = 0;
            ulong result = 0;

            for (int i = 0; i < 9; i++)
            {
                if (offset + i >= span.Length) break;

                var b = span[offset + i];
                result |= (ulong)(b & 0x7F) << (i * 7);
                bytesConsumed++;

                if ((b & 0x80) == 0) break;
            }

            return result;
        }

        /// <summary>
        /// Gets the size of a variable-length integer at the specified offset
        /// </summary>
        private int ReadVarIntSize(ReadOnlySpan<byte> span, int offset)
        {
            for (int i = 0; i < 9; i++)
            {
                if (offset + i >= span.Length) return 0;
                if ((span[offset + i] & 0x80) == 0) return i + 1;
            }
            return 9;
        }

        /// <summary>
        /// Writes a 16-bit unsigned integer to the specified offset
        /// </summary>
        private static void WriteUInt16(Span<byte> span, int offset, ushort value)
        {
            if (offset + 2 > span.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            span[offset] = (byte)value;
            span[offset + 1] = (byte)(value >> 8);
        }

        /// <summary>
        /// Creates an empty B-tree page with the specified type and size
        /// </summary>
        /// <param name="pageType">The type of page to create</param>
        /// <param name="pageSize">The page size in bytes</param>
        /// <param name="cellCount">Initial number of cells (default 0)</param>
        /// <returns>A new empty B-tree page</returns>
        public static BTreePage CreateEmpty(PageType pageType, int pageSize, int cellCount = 0)
        {
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            var buffer = ArrayPool<byte>.Shared.Rent(pageSize);
            try
            {
                var pageData = buffer.AsMemory(0, pageSize);
                var span = pageData.Span;

                // Clear the entire page
                span.Clear();

                // Set page header
                span[0] = (byte)pageType;
                WriteUInt16(span, 3, (ushort)cellCount); // Cell count
                WriteUInt16(span, 5, (ushort)(pageSize - Constants.CellPointerSize)); // Cell content start
                WriteUInt16(span, 7, (ushort)(pageSize - Constants.BtreePageHeaderSize - Constants.CellPointerSize)); // Free bytes

                // Initialize cell pointer array
                var cellPointerStart = pageSize - cellCount * Constants.CellPointerSize;
                for (int i = 0; i < cellCount; i++)
                {
                    var pointerPos = cellPointerStart + i * Constants.CellPointerSize;
                    WriteUInt16(span, pointerPos, 0); // Initialize all pointers to 0
                }

                return new BTreePage(pageData, pageSize);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Creates a B-tree page from existing data
        /// </summary>
        /// <param name="data">The page data</param>
        /// <param name="pageSize">The expected page size</param>
        /// <returns>A new B-tree page</returns>
        public static BTreePage FromData(ReadOnlyMemory<byte> data, int pageSize)
        {
            if (data.Length != pageSize)
                throw new ArgumentException($"Data length ({data.Length}) does not match page size ({pageSize})");

            return new BTreePage(data, pageSize);
        }

        /// <summary>
        /// Creates a mutable copy of this page
        /// </summary>
        /// <returns>A mutable copy of the page</returns>
        public BTreePage CreateMutableCopy()
        {
            if (!IsValid) throw new InvalidOperationException("Cannot create copy of invalid page");

            var buffer = ArrayPool<byte>.Shared.Rent(_pageSize);
            try
            {
                _data.Span.CopyTo(buffer.AsSpan(0, _pageSize));
                return new BTreePage(buffer.AsMemory(0, _pageSize), _pageSize);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Gets the cell pointer array as a span
        /// </summary>
        /// <returns>Span of cell pointers</returns>
        public ReadOnlySpan<ushort> GetCellPointers()
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (CellCount == 0) return ReadOnlySpan<ushort>.Empty;

            var span = _data.Span;
            var cellPointerStart = _pageSize - CellCount * Constants.CellPointerSize;
            var cellPointerSpan = span.Slice(cellPointerStart, CellCount * Constants.CellPointerSize);

            return MemoryMarshal.Cast<byte, ushort>(cellPointerSpan);
        }

  
        /// <summary>
        /// Sets a specific cell pointer
        /// </summary>
        /// <param name="cellIndex">The cell index</param>
        /// <param name="offset">The cell offset</param>
        /// <returns>A new page with the updated cell pointer</returns>
        public BTreePage SetCellPointer(int cellIndex, ushort offset)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (cellIndex < 0 || cellIndex >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            var mutablePage = CreateMutableCopy();
            var cellPointerPos = BTreeHelper.GetCellPointerPosition(cellIndex, CellCount, _pageSize);
            var span = mutablePage._data.Span;
            WriteUInt16(span, cellPointerPos, offset);

            return mutablePage;
        }

        /// <summary>
        /// Adds a new cell to the page
        /// </summary>
        /// <param name="cellData">The cell data to add</param>
        /// <returns>A new page with the added cell</returns>
        public BTreePage AddCell(ReadOnlySpan<byte> cellData)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");

            var requiredSpace = cellData.Length + Constants.CellPointerSize;
            if (FreeBytes < requiredSpace)
                throw new InvalidOperationException("Insufficient space on page to add cell");

            var mutablePage = CreateMutableCopy();
            var span = mutablePage._data.Span;

            // Update cell count
            var newCellCount = CellCount + 1;
            WriteUInt16(span, 3, (ushort)newCellCount);

            // Calculate cell position (at the beginning of free space)
            var cellPos = CellContentStart - cellData.Length;

            // Copy cell data
            cellData.CopyTo(span.Slice(cellPos, cellData.Length));

            // Update cell content start
            WriteUInt16(span, 5, (ushort)cellPos);

            // Update free bytes
            WriteUInt16(span, 7, (ushort)(FreeBytes - requiredSpace));

            // Add cell pointer
            var cellPointerPos = _pageSize - Constants.CellPointerSize; // New cell goes at the end
            WriteUInt16(span, cellPointerPos, (ushort)cellPos);

            return mutablePage;
        }

        /// <summary>
        /// Removes a cell from the page
        /// </summary>
        /// <param name="cellIndex">The cell index to remove</param>
        /// <returns>A new page with the removed cell</returns>
        public BTreePage RemoveCell(int cellIndex)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (cellIndex < 0 || cellIndex >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            var mutablePage = CreateMutableCopy();
            var span = mutablePage._data.Span;

            // Get the cell to remove
            var cellData = GetCellData(cellIndex);
            var cellPointer = GetCellPointer(cellIndex);

            // Compact the cell content area by removing the cell
            var cellEnd = CellContentStart;
            var cellStart = cellPointer;
            var cellSize = cellEnd - cellStart;

            if (cellSize > 0)
            {
                // Move content after the removed cell forward
                var contentAfterCell = span.Slice(cellEnd, cellStart - cellContentStart);
                contentAfterCell.CopyTo(span.Slice(cellStart));
            }

            // Update cell content start
            WriteUInt16(span, 5, (ushort)(CellContentStart + cellSize));

            // Update free bytes
            var freedSpace = cellSize + Constants.CellPointerSize;
            WriteUInt16(span, 7, (ushort)(FreeBytes + freedSpace));

            // Update cell count
            var newCellCount = CellCount - 1;
            WriteUInt16(span, 3, (ushort)newCellCount);

            // Compact cell pointer array
            var cellPointers = GetCellPointers();
            var newCellPointers = new ushort[newCellCount];

            // Copy all cell pointers except the removed one
            for (int i = 0, j = 0; i < cellPointers.Length; i++)
            {
                if (i != cellIndex)
                {
                    // Adjust pointers for cells that were moved
                    var adjustedPointer = cellPointers[i];
                    if (adjustedPointer < cellPointer)
                        adjustedPointer += (ushort)cellSize;
                    newCellPointers[j++] = adjustedPointer;
                }
            }

            // Write updated cell pointers
            var cellPointerStart = _pageSize - newCellCount * Constants.CellPointerSize;
            for (int i = 0; i < newCellCount; i++)
            {
                var pointerPos = cellPointerStart + i * Constants.CellPointerSize;
                WriteUInt16(span, pointerPos, newCellPointers[i]);
            }

            return mutablePage;
        }

        /// <summary>
        /// Splits the page into two pages
        /// </summary>
        /// <param name="splitPoint">The cell index at which to split</param>
        /// <returns>Two new pages representing the split</returns>
        public (BTreePage leftPage, BTreePage rightPage) SplitPage(int splitPoint)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");
            if (splitPoint <= 0 || splitPoint >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(splitPoint), "Split point must be between 1 and CellCount-1");

            var leftCellCount = splitPoint;
            var rightCellCount = CellCount - splitPoint;

            // Create left page
            var leftPage = CreateEmpty(PageType, _pageSize);
            for (int i = 0; i < leftCellCount; i++)
            {
                var cellData = GetCellData(i);
                leftPage = leftPage.AddCell(cellData.Span);
            }

            // Create right page
            var rightPage = CreateEmpty(PageType, _pageSize);
            for (int i = splitPoint; i < CellCount; i++)
            {
                var cellData = GetCellData(i);
                rightPage = rightPage.AddCell(cellData.Span);
            }

            return (leftPage, rightPage);
        }

        /// <summary>
        /// Validates the page structure
        /// </summary>
        /// <returns>True if the page structure is valid</returns>
        public bool ValidateStructure()
        {
            if (!IsValid) return false;

            try
            {
                // Check basic constraints
                if (CellContentStart < Constants.BtreePageHeaderSize) return false;
                if (CellContentStart > _pageSize) return false;
                if (FreeBytes > _pageSize - Constants.BtreePageHeaderSize) return false;

                // Check cell pointer array
                var cellPointerArraySize = CellCount * Constants.CellPointerSize;
                if (cellPointerArraySize > _pageSize - Constants.BtreePageHeaderSize) return false;

                // Validate each cell pointer
                for (int i = 0; i < CellCount; i++)
                {
                    var cellPointer = GetCellPointer(i);
                    if (cellPointer < Constants.BtreePageHeaderSize) return false;
                    if (cellPointer >= CellContentStart) return false;
                }

                // Validate cells don't overlap
                var sortedPointers = new ushort[CellCount];
                for (int i = 0; i < CellCount; i++)
                {
                    sortedPointers[i] = GetCellPointer(i);
                }
                Array.Sort(sortedPointers);

                for (int i = 1; i < sortedPointers.Length; i++)
                {
                    var prevCellEnd = GetCellEnd(sortedPointers[i - 1]);
                    if (prevCellEnd > sortedPointers[i]) return false; // Overlap detected
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the end offset of a cell
        /// </summary>
        /// <param name="cellPointer">The cell pointer</param>
        /// <returns>The end offset of the cell</returns>
        private int GetCellEnd(ushort cellPointer)
        {
            var format = BTreeHelper.GetCellHeaderFormat(PageType);
            var cellData = _data.Span.Slice(cellPointer);

            return format switch
            {
                CellHeaderFormat.LeafTable => cellPointer + GetLeafTableCellSize(cellData),
                CellHeaderFormat.InteriorIndex => cellPointer + GetInteriorIndexCellSize(cellData),
                CellHeaderFormat.LeafIndex => cellPointer + GetLeafIndexCellSize(cellData),
                _ => cellPointer + 1
            };
        }

        /// <summary>
        /// Gets the size of a leaf table cell
        /// </summary>
        private int GetLeafTableCellSize(ReadOnlySpan<byte> cell)
        {
            if (cell.Length == 0) return 0;

            // Read rowid size
            var rowidSize = GetVarIntSize(cell, 0);
            if (rowidSize == 0 || rowidSize > cell.Length) return cell.Length;

            // Read payload size
            var payloadOffset = rowidSize;
            if (payloadOffset >= cell.Length) return cell.Length;

            var payloadSize = ReadVarInt(cell, payloadOffset, out var sizeBytes);
            if (payloadOffset + sizeBytes >= cell.Length) return cell.Length;

            return payloadOffset + sizeBytes + (int)payloadSize;
        }

        /// <summary>
        /// Gets the size of an interior index cell
        /// </summary>
        private int GetInteriorIndexCellSize(ReadOnlySpan<byte> cell)
        {
            if (cell.Length < 4) return cell.Length;

            // Skip child page pointer (4 bytes)
            var offset = 4;
            if (offset >= cell.Length) return cell.Length;

            // Read payload size
            var payloadSize = ReadVarInt(cell, offset, out var sizeBytes);
            offset += sizeBytes;

            // Skip key and payload
            offset += (int)payloadSize;

            return Math.Min(offset, cell.Length);
        }

        /// <summary>
        /// Gets the size of a leaf index cell
        /// </summary>
        private int GetLeafIndexCellSize(ReadOnlySpan<byte> cell)
        {
            if (cell.Length == 0) return 0;

            // Read payload size (which includes key)
            var payloadSize = ReadVarInt(cell, 0, out var sizeBytes);

            return Math.Min(sizeBytes + (int)payloadSize, cell.Length);
        }

        /// <summary>
        /// Calculates the maximum local payload size for a cell
        /// </summary>
        /// <param name="totalPayloadSize">Total payload size</param>
        /// <returns>Maximum local payload size</returns>
        public int CalculateMaxLocalPayload(int totalPayloadSize)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");

            var usableSpace = _pageSize - Constants.BtreePageHeaderSize;
            var minLocal = (usableSpace - 12) * 32 / 255 - 23;
            var maxLocal = usableSpace - 35;

            if (totalPayloadSize <= maxLocal)
                return totalPayloadSize;

            var minOverflow = (minLocal - 12 + totalPayloadSize - usableSpace) % (usableSpace - 12);
            if (minOverflow < minLocal)
                minOverflow += usableSpace - 12;

            return totalPayloadSize - minOverflow;
        }

        /// <summary>
        /// Determines the payload storage strategy for a given size
        /// </summary>
        /// <param name="payloadSize">The payload size</param>
        /// <returns>The storage strategy</returns>
        public PayloadStorage DeterminePayloadStorage(int payloadSize)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");

            var maxLocal = CalculateMaxLocalPayload(payloadSize);
            var minLocal = (_pageSize - Constants.BtreePageHeaderSize - 12) * 32 / 255 - 23;

            if (payloadSize <= maxLocal)
                return PayloadStorage.Local;
            else if (payloadSize <= minLocal + Constants.MinOverflowPayload)
                return PayloadStorage.Overflow;
            else
                return PayloadStorage.FullOverflow;
        }

        /// <summary>
        /// Creates a cell with proper payload splitting
        /// </summary>
        /// <param name="key">The cell key</param>
        /// <param name="payload">The cell payload</param>
        /// <param name="overflowPages">List to store overflow page numbers</param>
        /// <returns>The cell data</returns>
        public ReadOnlyMemory<byte> CreateCellWithPayload(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, List<Pgno>? overflowPages = null)
        {
            if (!IsValid) throw new InvalidOperationException("Page is not valid");

            var format = BTreeHelper.GetCellHeaderFormat(PageType);
            var totalSize = key.Length + payload.Length;
            var storage = DeterminePayloadStorage(totalSize);

            return format switch
            {
                CellHeaderFormat.LeafTable => CreateLeafTableCell(key, payload, storage, overflowPages),
                CellHeaderFormat.InteriorIndex => CreateInteriorIndexCell(key, payload, storage, overflowPages),
                CellHeaderFormat.LeafIndex => CreateLeafIndexCell(key, payload, storage, overflowPages),
                _ => throw new InvalidOperationException($"Unsupported cell format: {format}")
            };
        }

        /// <summary>
        /// Creates a leaf table cell
        /// </summary>
        private ReadOnlyMemory<byte> CreateLeafTableCell(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, PayloadStorage storage, List<Pgno>? overflowPages)
        {
            // For leaf table pages, key is the rowid
            var rowid = ReadVarInt(key, 0, out var rowidBytes);
            var totalPayload = payload.Length;

            // Calculate local and overflow portions
            var maxLocal = CalculateMaxLocalPayload(totalPayload);
            var localPayloadSize = Math.Min(totalPayload, maxLocal);
            var overflowSize = Math.Max(0, totalPayload - localPayloadSize);

            // Estimate cell size
            var estimatedSize = rowidBytes + GetVarIntSize((ulong)totalPayload) + localPayloadSize;
            var buffer = ArrayPool<byte>.Shared.Rent(estimatedSize);

            try
            {
                var offset = 0;
                var span = buffer.AsSpan();

                // Write rowid
                WriteVarInt(span, offset, rowid);
                offset += rowidBytes;

                // Write total payload size
                WriteVarInt(span, offset, (ulong)totalPayload);
                offset += GetVarIntSize((ulong)totalPayload);

                // Write local payload portion
                if (localPayloadSize > 0)
                {
                    payload.Slice(0, localPayloadSize).CopyTo(span.Slice(offset, localPayloadSize));
                    offset += localPayloadSize;
                }

                // Handle overflow
                if (overflowSize > 0 && overflowPages != null)
                {
                    // In a real implementation, we would allocate overflow pages
                    // and store the data there. For now, we'll simulate this.
                    var remainingPayload = payload.Slice(localPayloadSize);
                    var chunkSize = _pageSize - 4; // Leave 4 bytes for next page pointer

                    while (remainingPayload.Length > 0)
                    {
                        var chunk = remainingPayload.Slice(0, Math.Min(chunkSize, remainingPayload.Length));
                        // TODO: Allocate actual overflow page and store chunk
                        remainingPayload = remainingPayload.Slice(chunk.Length);
                    }
                }

                return buffer.AsMemory(0, offset);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Creates an interior index cell
        /// </summary>
        private ReadOnlyMemory<byte> CreateInteriorIndexCell(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, PayloadStorage storage, List<Pgno>? overflowPages)
        {
            // Interior index cells have: [4-byte child page][payload size][key][payload]
            var totalPayload = key.Length + payload.Length;
            var maxLocal = CalculateMaxLocalPayload(totalPayload);
            var localPayloadSize = Math.Min(totalPayload, maxLocal);
            var overflowSize = Math.Max(0, totalPayload - localPayloadSize);

            var estimatedSize = 4 + GetVarIntSize((ulong)totalPayload) + localPayloadSize;
            var buffer = ArrayPool<byte>.Shared.Rent(estimatedSize);

            try
            {
                var offset = 0;
                var span = buffer.AsSpan();

                // Child page placeholder (would be set by caller)
                WriteUInt32(span, offset, 0);
                offset += 4;

                // Write total payload size
                WriteVarInt(span, offset, (ulong)totalPayload);
                offset += GetVarIntSize((ulong)totalPayload);

                // Write key
                key.CopyTo(span.Slice(offset, key.Length));
                offset += key.Length;

                // Write local payload portion
                if (localPayloadSize > 0 && payload.Length > 0)
                {
                    var localPayloadStart = Math.Max(0, totalPayload - localPayloadSize - key.Length);
                    var localPayloadEnd = totalPayload - key.Length;
                    var localPayloadSlice = payload.Slice(localPayloadStart, Math.Min(localPayloadSize, payload.Length));

                    localPayloadSlice.CopyTo(span.Slice(offset, localPayloadSlice.Length));
                    offset += localPayloadSlice.Length;
                }

                // Handle overflow (similar to leaf table)
                if (overflowSize > 0 && overflowPages != null)
                {
                    // TODO: Allocate overflow pages for remaining payload
                }

                return buffer.AsMemory(0, offset);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Creates a leaf index cell
        /// </summary>
        private ReadOnlyMemory<byte> CreateLeafIndexCell(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, PayloadStorage storage, List<Pgno>? overflowPages)
        {
            // Leaf index cells have: [payload size][key][payload]
            var totalPayload = key.Length + payload.Length;
            var maxLocal = CalculateMaxLocalPayload(totalPayload);
            var localPayloadSize = Math.Min(totalPayload, maxLocal);
            var overflowSize = Math.Max(0, totalPayload - localPayloadSize);

            var estimatedSize = GetVarIntSize((ulong)totalPayload) + localPayloadSize;
            var buffer = ArrayPool<byte>.Shared.Rent(estimatedSize);

            try
            {
                var offset = 0;
                var span = buffer.AsSpan();

                // Write total payload size
                WriteVarInt(span, offset, (ulong)totalPayload);
                offset += GetVarIntSize((ulong)totalPayload);

                // Write key
                key.CopyTo(span.Slice(offset, key.Length));
                offset += key.Length;

                // Write local payload portion
                if (localPayloadSize > 0 && payload.Length > 0)
                {
                    var localPayloadStart = Math.Max(0, totalPayload - localPayloadSize - key.Length);
                    var localPayloadEnd = totalPayload - key.Length;
                    var localPayloadSlice = payload.Slice(localPayloadStart, Math.Min(localPayloadSize, payload.Length));

                    localPayloadSlice.CopyTo(span.Slice(offset, localPayloadSlice.Length));
                    offset += localPayloadSlice.Length;
                }

                // Handle overflow
                if (overflowSize > 0 && overflowPages != null)
                {
                    // TODO: Allocate overflow pages
                }

                return buffer.AsMemory(0, offset);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Writes a variable-length integer to a span
        /// </summary>
        private static void WriteVarInt(Span<byte> span, int offset, ulong value)
        {
            int i = 0;
            while (i < 9 && (value >= 0x80 || i < 8))
            {
                if (offset + i >= span.Length) break;
                span[offset + i] = (byte)((value & 0x7F) | 0x80);
                value >>= 7;
                i++;
            }
            if (offset + i < span.Length)
            {
                span[offset + i] = (byte)(value & 0x7F);
            }
        }

        /// <summary>
        /// Writes a 32-bit unsigned integer to the specified offset
        /// </summary>
        private static void WriteUInt32(Span<byte> span, int offset, uint value)
        {
            if (offset + 4 > span.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            span[offset] = (byte)value;
            span[offset + 1] = (byte)(value >> 8);
            span[offset + 2] = (byte)(value >> 16);
            span[offset + 3] = (byte)(value >> 24);
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(BTreePage other)
        {
            if (_pageSize != other._pageSize) return false;
            return _data.Span.SequenceEqual(other._data.Span);
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is BTreePage other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_pageSize);
            
            var span = _data.Span;
            for (int i = 0; i < Math.Min(span.Length, 16); i++) // Hash first 16 bytes for performance
            {
                hash.Add(span[i]);
            }
            
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"BTreePage({PageType}, {CellCount} cells, {_pageSize} bytes)";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(BTreePage left, BTreePage right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(BTreePage left, BTreePage right) => !left.Equals(right);
    }
}