using System;
using System.Runtime.CompilerServices;

namespace SharpQLite.BTree
{
    /// <summary>
    /// Core B-tree type definitions and enums that mirror SQLite's B-tree implementation.
    /// These provide the foundation for B-tree operations in SharpQLite.
    /// </summary>
    
    /// <summary>
    /// B-tree page flags that indicate page type and state
    /// </summary>
    [Flags]
    public enum BTreePageFlags : byte
    {
        /// <summary>
        /// No special flags set
        /// </summary>
        None = 0,

        /// <summary>
        /// Page is a leaf page (vs interior page)
        /// </summary>
        Leaf = 0x01,

        /// <summary>
        /// Page is a table B-tree (vs index B-tree)
        /// </summary>
        Table = 0x02,

        /// <summary>
        /// Page has an overflow chain
        /// </summary>
        HasOverflow = 0x04
    }

    /// <summary>
    /// Cell header format types
    /// </summary>
    public enum CellHeaderFormat
    {
        /// <summary>
        /// Standard format for leaf table pages
        /// </summary>
        LeafTable,

        /// <summary>
        /// Standard format for interior index pages
        /// </summary>
        InteriorIndex,

        /// <summary>
        /// Standard format for leaf index pages
        /// </summary>
        LeafIndex
    }

    /// <summary>
    /// B-tree cursor movement directions
    /// </summary>
    public enum CursorMovement
    {
        /// <summary>
        /// No movement required
        /// </summary>
        None,

        /// <summary>
        /// Move to the next position
        /// </summary>
        Next,

        /// <summary>
        /// Move to the previous position
        /// </summary>
        Previous,

        /// <summary>
        /// Move to the first position
        /// </summary>
        First,

        /// <summary>
        /// Move to the last position
        /// </summary>
        Last
    }

    /// <summary>
    /// Search result codes for B-tree operations
    /// </summary>
    public enum BTreeSearchResult
    {
        /// <summary>
        /// Exact match found
        /// </summary>
        Exact,

        /// <summary>
        /// Found a location where the key would be inserted
        /// </summary>
        InsertionPoint,

        /// <summary>
        /// No suitable location found (key is out of range)
        /// </summary>
        OutOfRange,

        /// <summary>
        /// Search failed due to error
        /// </summary>
        Error
    }

    /// <summary>
    /// B-tree cursor state indicating current position validity
    /// </summary>
    public enum CursorState
    {
        /// <summary>
        /// Cursor is not positioned on any valid cell
        /// </summary>
        Invalid,

        /// <summary>
        /// Cursor is positioned on a valid cell
        /// </summary>
        Valid,

        /// <summary>
        /// Cursor requires rebalancing before next operation
        /// </summary>
        RequiresRebalance,

        /// <summary>
        /// Cursor is at the beginning of the page
        /// </summary>
        AtBeginning,

        /// <summary>
        /// Cursor is at the end of the page
        /// </summary>
        AtEnd
    }

    /// <summary>
    /// Payload storage strategies for large values
    /// </summary>
    public enum PayloadStorage
    {
        /// <summary>
        /// All data stored locally in the cell
        /// </summary>
        Local,

        /// <summary>
        /// Data split between local and overflow pages
        /// </summary>
        Overflow,

        /// <summary>
        /// All data stored on overflow pages
        /// </summary>
        FullOverflow
    }

    /// <summary>
    /// B-tree balance operation types
    /// </summary>
    public enum BalanceOperation
    {
        /// <summary>
        /// No balancing required
        /// </summary>
        None,

        /// <summary>
        /// Redistribute cells between siblings
        /// </summary>
        Redistribute,

        /// <summary>
        /// Split a page into two pages
        /// </summary>
        Split,

        /// <summary>
        /// Merge two pages into one
        /// </summary>
        Merge,

        /// <summary>
        /// Create a new root page
        /// </summary>
        NewRoot
    }

    /// <summary>
    /// Represents a cell pointer in a B-tree page's cell pointer array
    /// </summary>
    public readonly struct CellPointer : IEquatable<CellPointer>
    {
        private readonly ushort _offset;

        /// <summary>
        /// Gets the offset of the cell within the page
        /// </summary>
        public ushort Offset => _offset;

        /// <summary>
        /// Initializes a new cell pointer
        /// </summary>
        /// <param name="offset">The offset of the cell within the page</param>
        public CellPointer(ushort offset)
        {
            _offset = offset;
        }

        /// <summary>
        /// Creates a cell pointer from a page offset
        /// </summary>
        /// <param name="offset">The page offset</param>
        public static CellPointer FromOffset(PageOffset offset) => new CellPointer(offset);

        /// <summary>
        /// Converts to a page offset
        /// </summary>
        /// <returns>The page offset</returns>
        public PageOffset ToPageOffset() => _offset;

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(CellPointer other) => _offset == other._offset;

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is CellPointer other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode() => _offset.GetHashCode();

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"CellPointer({_offset})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(CellPointer left, CellPointer right) => left._offset == right._offset;

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(CellPointer left, CellPointer right) => left._offset != right._offset;

        /// <summary>
        /// Implicit conversion from ushort
        /// </summary>
        public static implicit operator CellPointer(ushort offset) => new CellPointer(offset);

        /// <summary>
        /// Implicit conversion to ushort
        /// </summary>
        public static implicit operator ushort(CellPointer pointer) => pointer._offset;
    }

    /// <summary>
    /// Represents the size of a cell's payload
    /// </summary>
    public readonly struct PayloadSize : IEquatable<PayloadSize>
    {
        private readonly int _value;

        /// <summary>
        /// Gets the payload size in bytes
        /// </summary>
        public int Value => _value;

        /// <summary>
        /// Gets whether the payload requires overflow pages
        /// </summary>
        public bool RequiresOverflow => _value > Constants.MaxLocalPayload;

        /// <summary>
        /// Gets the local portion size
        /// </summary>
        public int LocalSize => Math.Min(_value, Constants.MaxLocalPayload);

        /// <summary>
        /// Gets the overflow portion size
        /// </summary>
        public int OverflowSize => Math.Max(0, _value - Constants.MaxLocalPayload);

        /// <summary>
        /// Initializes a new payload size
        /// </summary>
        /// <param name="value">The payload size in bytes</param>
        public PayloadSize(int value)
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Payload size cannot be negative");
            _value = value;
        }

        /// <summary>
        /// Implicit conversion from int
        /// </summary>
        public static implicit operator PayloadSize(int value) => new PayloadSize(value);

        /// <summary>
        /// Implicit conversion to int
        /// </summary>
        public static implicit operator int(PayloadSize size) => size._value;

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(PayloadSize other) => _value == other._value;

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is PayloadSize other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode() => _value.GetHashCode();

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"PayloadSize({_value})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(PayloadSize left, PayloadSize right) => left._value == right._value;

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(PayloadSize left, PayloadSize right) => left._value != right._value;
    }

    /// <summary>
    /// Helper methods for B-tree operations
    /// </summary>
    public static class BTreeHelper
    {
        /// <summary>
        /// Determines the page type from flags
        /// </summary>
        /// <param name="flags">The page flags</param>
        /// <returns>The page type</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static PageType GetPageType(BTreePageFlags flags)
        {
            bool isLeaf = (flags & BTreePageFlags.Leaf) != 0;
            bool isTable = (flags & BTreePageFlags.Table) != 0;

            if (isLeaf)
                return isTable ? PageType.LeafTable : PageType.LeafIndex;
            else
                return isTable ? PageType.InteriorTable : PageType.InteriorIndex;
        }

        /// <summary>
        /// Gets page flags from page type
        /// </summary>
        /// <param name="pageType">The page type</param>
        /// <returns>The page flags</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static BTreePageFlags GetPageFlags(PageType pageType)
        {
            return pageType switch
            {
                PageType.LeafTable => BTreePageFlags.Leaf | BTreePageFlags.Table,
                PageType.LeafIndex => BTreePageFlags.Leaf,
                PageType.InteriorTable => BTreePageFlags.Table,
                PageType.InteriorIndex => BTreePageFlags.None,
                _ => BTreePageFlags.None
            };
        }

        /// <summary>
        /// Calculates the cell pointer array position for a given cell index
        /// </summary>
        /// <param name="cellIndex">The cell index</param>
        /// <param name="cellCount">Total number of cells on the page</param>
        /// <param name="pageSize">The page size</param>
        /// <returns>The position of the cell pointer</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static PageOffset GetCellPointerPosition(int cellIndex, int cellCount, int pageSize)
        {
            // Cell pointers are stored from the end of the page backwards
            // Each cell pointer is 2 bytes
            int offset = pageSize - (cellCount - cellIndex) * Constants.CellPointerSize;
            return offset;
        }

        /// <summary>
        /// Determines the cell header format for a given page type
        /// </summary>
        /// <param name="pageType">The page type</param>
        /// <returns>The cell header format</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static CellHeaderFormat GetCellHeaderFormat(PageType pageType)
        {
            return pageType switch
            {
                PageType.LeafTable => CellHeaderFormat.LeafTable,
                PageType.LeafIndex => CellHeaderFormat.LeafIndex,
                PageType.InteriorIndex => CellHeaderFormat.InteriorIndex,
                PageType.InteriorTable => CellHeaderFormat.LeafTable, // Interior tables use same format as leaf tables
                _ => throw new ArgumentException($"Invalid page type: {pageType}")
            };
        }
    }

    /// <summary>
    /// Represents a bookmark that can save and restore cursor positions
    /// </summary>
    public sealed class CursorBookmark
    {
        /// <summary>
        /// Gets or sets the page number where the cursor was positioned
        /// </summary>
        public Pgno PageNumber { get; set; }

        /// <summary>
        /// Gets or sets the cell index on the page
        /// </summary>
        public int CellIndex { get; set; }

        /// <summary>
        /// Gets or sets the key at the bookmarked position (for verification)
        /// </summary>
        public byte[] Key { get; set; } = Array.Empty<byte>();

        /// <summary>
        /// Gets or sets the root page of the B-tree
        /// </summary>
        public Pgno RootPage { get; set; }

        /// <summary>
        /// Gets whether this bookmark is valid
        /// </summary>
        public bool IsValid => PageNumber.IsValid && CellIndex >= 0 && Key.Length > 0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"Bookmark(Page={PageNumber}, Cell={CellIndex}, KeyLen={Key.Length})";
    }
}