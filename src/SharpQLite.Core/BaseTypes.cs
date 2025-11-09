using System;
using System.Runtime.InteropServices;

namespace SharpQLite
{
    /// <summary>
    /// Core constants and types that mirror SQLite's fundamental definitions.
    /// Provides the foundation for all SharpQLite data structures.
    /// </summary>
    public static class Constants
    {
        /// <summary>
        /// SQLite file header string for format 3 databases
        /// </summary>
        public const string FileHeader = "SQLite format 3\0";

        /// <summary>
        /// Length of the SQLite file header in bytes
        /// </summary>
        public const int FileHeaderSize = 16;

        /// <summary>
        /// Default page size for SQLite databases
        /// </summary>
        public const int DefaultPageSize = 4096;

        /// <summary>
        /// Minimum page size allowed by SQLite
        /// </summary>
        public const int MinPageSize = 512;

        /// <summary>
        /// Maximum page size allowed by SQLite (65536 is encoded as 1)
        /// </summary>
        public const int MaxPageSize = 65536;

        /// <summary>
        /// Maximum embedded payload fraction (must be 64)
        /// </summary>
        public const int MaxEmbeddedPayloadFraction = 64;

        /// <summary>
        /// Minimum embedded payload fraction (must be 32)
        /// </summary>
        public const int MinEmbeddedPayloadFraction = 32;

        /// <summary>
        /// Minimum leaf payload fraction (must be 32)
        /// </summary>
        public const int MinLeafPayloadFraction = 32;

        /// <summary>
        /// Number of meta values in the database header
        /// </summary>
        public const int MetaCount = 16;

        /// <summary>
        /// Page number for the first page in the database
        /// </summary>
        public const uint FirstPageNumber = 1;

        /// <summary>
        /// Page number indicating no page
        /// </summary>
        public const uint NoPageNumber = 0;

        /// <summary>
        /// Size of the page header for b-tree pages
        /// </summary>
        public const int BtreePageHeaderSize = 12;

        /// <summary>
        /// Size of the cell pointer array entry
        /// </summary>
        public const int CellPointerSize = 2;

        /// <summary>
        /// Maximum number of bytes that can be stored directly in a b-tree cell
        /// </summary>
        public const int MaxLocalPayload = 32768;

        /// <summary>
        /// Minimum number of bytes that must be stored on overflow pages
        /// </summary>
        public const int MinOverflowPayload = 8;

        /// <summary>
        /// Size of the database header
        /// </summary>
        public const int DatabaseHeaderSize = 100;
    }

    /// <summary>
    /// Represents a 32-bit unsigned integer for page numbers
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Pgno : IEquatable<Pgno>, IComparable<Pgno>
    {
        private readonly uint _value;

        /// <summary>
        /// Gets the underlying page number value
        /// </summary>
        public uint Value => _value;

        /// <summary>
        /// Gets whether this represents a valid page number (not 0)
        /// </summary>
        public bool IsValid => _value != 0;

        /// <summary>
        /// Gets whether this represents the first page
        /// </summary>
        public bool IsFirst => _value == Constants.FirstPageNumber;

        /// <summary>
        /// Initializes a new page number
        /// </summary>
        /// <param name="value">The page number value</param>
        public Pgno(uint value)
        {
            _value = value;
        }

        /// <summary>
        /// Initializes a new page number from an int
        /// </summary>
        /// <param name="value">The page number value</param>
        public Pgno(int value) : this((uint)value)
        {
        }

        /// <summary>
        /// Represents no page number (0)
        /// </summary>
        public static Pgno None => new Pgno(0);

        /// <summary>
        /// Represents the first page number (1)
        /// </summary>
        public static Pgno First => new Pgno(Constants.FirstPageNumber);

        /// <summary>
        /// Implicit conversion from uint to Pgno
        /// </summary>
        public static implicit operator Pgno(uint value) => new Pgno(value);

        /// <summary>
        /// Implicit conversion from int to Pgno
        /// </summary>
        public static implicit operator Pgno(int value) => new Pgno((uint)value);

        /// <summary>
        /// Implicit conversion from Pgno to uint
        /// </summary>
        public static implicit operator uint(Pgno pgno) => pgno._value;

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(Pgno other) => _value == other._value;

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is Pgno other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode() => _value.GetHashCode();

        /// <summary>
        /// Comparison
        /// </summary>
        public int CompareTo(Pgno other) => _value.CompareTo(other._value);

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => _value.ToString();

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(Pgno left, Pgno right) => left._value == right._value;

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(Pgno left, Pgno right) => left._value != right._value;

        /// <summary>
        /// Less than operator
        /// </summary>
        public static bool operator <(Pgno left, Pgno right) => left._value < right._value;

        /// <summary>
        /// Greater than operator
        /// </summary>
        public static bool operator >(Pgno left, Pgno right) => left._value > right._value;

        /// <summary>
        /// Less than or equal operator
        /// </summary>
        public static bool operator <=(Pgno left, Pgno right) => left._value <= right._value;

        /// <summary>
        /// Greater than or equal operator
        /// </summary>
        public static bool operator >=(Pgno left, Pgno right) => left._value >= right._value;
    }

    /// <summary>
    /// Represents an offset within a page
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct PageOffset : IEquatable<PageOffset>, IComparable<PageOffset>
    {
        private readonly ushort _value;

        /// <summary>
        /// Gets the underlying offset value
        /// </summary>
        public ushort Value => _value;

        /// <summary>
        /// Initializes a new page offset
        /// </summary>
        /// <param name="value">The offset value</param>
        public PageOffset(ushort value)
        {
            _value = value;
        }

        /// <summary>
        /// Implicit conversion from ushort to PageOffset
        /// </summary>
        public static implicit operator PageOffset(ushort value) => new PageOffset(value);

        /// <summary>
        /// Implicit conversion from int to PageOffset
        /// </summary>
        public static implicit operator PageOffset(int value) => new PageOffset((ushort)value);

        /// <summary>
        /// Implicit conversion from PageOffset to ushort
        /// </summary>
        public static implicit operator ushort(PageOffset offset) => offset._value;

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(PageOffset other) => _value == other._value;

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is PageOffset other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode() => _value.GetHashCode();

        /// <summary>
        /// Comparison
        /// </summary>
        public int CompareTo(PageOffset other) => _value.CompareTo(other._value);

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => _value.ToString();

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(PageOffset left, PageOffset right) => left._value == right._value;

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(PageOffset left, PageOffset right) => left._value != right._value;
    }
}