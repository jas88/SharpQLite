using System;
using System.Runtime.CompilerServices;

namespace SharpQLite.Pager
{
    /// <summary>
    /// Core Pager type definitions and enums that mirror SQLite's pager implementation.
    /// Provides the foundation for page cache and transaction management in SharpQLite.
    /// </summary>

    /// <summary>
    /// Pager locking modes for database file access
    /// </summary>
    public enum PagerLockingMode
    {
        /// <summary>
        /// Query current locking mode
        /// </summary>
        Query = -1,

        /// <summary>
        /// Normal locking mode (shared read, exclusive write)
        /// </summary>
        Normal = 0,

        /// <summary>
        /// Exclusive locking mode (exclusive access for entire session)
        /// </summary>
        Exclusive = 1
    }

    /// <summary>
    /// Journal modes for transaction rollback
    /// </summary>
    public enum JournalMode
    {
        /// <summary>
        /// Query current journal mode
        /// </summary>
        Query = -1,

        /// <summary>
        /// Delete journal file on commit
        /// </summary>
        Delete = 0,

        /// <summary>
        /// Zero journal header on commit
        /// </summary>
        Persist = 1,

        /// <summary>
        /// No journaling (rollback not supported)
        /// </summary>
        Off = 2,

        /// <summary>
        /// Truncate journal file on commit
        /// </summary>
        Truncate = 3,

        /// <summary>
        /// In-memory journal
        /// </summary>
        Memory = 4,

        /// <summary>
        /// Write-ahead logging
        /// </summary>
        Wal = 5
    }

    /// <summary>
    /// Pager synchronization levels for durability
    /// </summary>
    public enum SynchronizationLevel
    {
        /// <summary>
        /// No synchronization (PRAGMA synchronous=OFF)
        /// </summary>
        Off = 1,

        /// <summary>
        /// Normal synchronization (PRAGMA synchronous=NORMAL)
        /// </summary>
        Normal = 2,

        /// <summary>
        /// Full synchronization (PRAGMA synchronous=FULL)
        /// </summary>
        Full = 3,

        /// <summary>
        /// Extra synchronization (PRAGMA synchronous=EXTRA)
        /// </summary>
        Extra = 4
    }

    /// <summary>
    /// Page cache flags
    /// </summary>
    [Flags]
    public enum PageCacheFlags : byte
    {
        /// <summary>
        /// No special flags
        /// </summary>
        None = 0,

        /// <summary>
        /// Page is dirty (modified)
        /// </summary>
        Dirty = 0x01,

        /// <summary>
        /// Page is in the journal
        /// </summary>
        InJournal = 0x02,

        /// <summary>
        /// Page has been read
        /// </summary>
        NeedRead = 0x04,

        /// <summary>
        /// Page should not be written back
        /// </summary>
        DontWrite = 0x08,

        /// <summary>
        /// Page is part of the rollback journal
        /// </summary>
        IsWriteable = 0x10,

        /// <summary>
        /// Page is a leaf page
        /// </summary>
        IsLeaf = 0x20,

        /// <summary>
        /// Page is an interior page
        /// </summary>
        IsInterior = 0x40,

        /// <summary>
        /// Page is always in memory
        /// </summary>
        AlwaysRollback = 0x80
    }

    /// <summary>
    /// Page state in the pager cache
    /// </summary>
    public enum PageState
    {
        /// <summary>
        /// Page is not loaded
        /// </summary>
        NotLoaded,

        /// <summary>
        /// Page is loaded but not initialized
        /// </summary>
        Loaded,

        /// <summary>
        /// Page is initialized and valid
        /// </summary>
        Valid,

        /// <summary>
        /// Page is dirty (modified)
        /// </summary>
        Dirty,

        /// <summary>
        /// Page is being written to disk
        /// </summary>
        Writing,

        /// <summary>
        /// Page is being read from disk
        /// </summary>
        Reading,

        /// <summary>
        /// Page has an error
        /// </summary>
        Error
    }

    /// <summary>
    /// Pager transaction states
    /// </summary>
    public enum PagerTransactionState
    {
        /// <summary>
        /// No active transaction
        /// </summary>
        None,

        /// <summary>
        /// Read transaction active
        /// </summary>
        Read,

        /// <summary>
        /// Write transaction active
        /// </summary>
        Write,

        /// <summary>
        /// Transaction in recovery mode
        /// </summary>
        Recovery,

        /// <summary>
        /// Transaction in checkpoint mode
        /// </summary>
        Checkpoint
    }

    /// <summary>
    /// Savepoint operation types
    /// </summary>
    public enum SavepointOperation
    {
        /// <summary>
        /// Begin a new savepoint
        /// </summary>
        Begin = 0,

        /// <summary>
        /// Release a savepoint
        /// </summary>
        Release = 1,

        /// <summary>
        /// Rollback to a savepoint
        /// </summary>
        Rollback = 2,

        /// <summary>
        /// Clear all savepoints
        /// </summary>
        Clear = 3
    }

    /// <summary>
    /// Represents a savepoint in a transaction
    /// </summary>
    public readonly struct Savepoint : IEquatable<Savepoint>
    {
        private readonly int _id;
        private readonly string _name;
        private readonly Pgno _databaseSize;
        private readonly Pgno _firstFreelistPage;
        private readonly uint _changeCounter;
        private readonly uint _schemaCookie;

        /// <summary>
        /// Gets the savepoint ID
        /// </summary>
        public int Id => _id;

        /// <summary>
        /// Gets the savepoint name
        /// </summary>
        public string Name => _name ?? string.Empty;

        /// <summary>
        /// Gets the database size at the time of the savepoint
        /// </summary>
        public Pgno DatabaseSize => _databaseSize;

        /// <summary>
        /// Gets the first freelist page at the time of the savepoint
        /// </summary>
        public Pgno FirstFreelistPage => _firstFreelistPage;

        /// <summary>
        /// Gets the change counter at the time of the savepoint
        /// </summary>
        public uint ChangeCounter => _changeCounter;

        /// <summary>
        /// Gets the schema cookie at the time of the savepoint
        /// </summary>
        public uint SchemaCookie => _schemaCookie;

        /// <summary>
        /// Gets whether this is a valid savepoint
        /// </summary>
        public bool IsValid => _id >= 0;

        /// <summary>
        /// Initializes a new savepoint
        /// </summary>
        /// <param name="id">The savepoint ID</param>
        /// <param name="name">The savepoint name</param>
        /// <param name="databaseSize">The database size</param>
        /// <param name="firstFreelistPage">The first freelist page</param>
        /// <param name="changeCounter">The change counter</param>
        /// <param name="schemaCookie">The schema cookie</param>
        public Savepoint(int id, string? name, Pgno databaseSize, Pgno firstFreelistPage, uint changeCounter, uint schemaCookie)
        {
            _id = id;
            _name = name ?? string.Empty;
            _databaseSize = databaseSize;
            _firstFreelistPage = firstFreelistPage;
            _changeCounter = changeCounter;
            _schemaCookie = schemaCookie;
        }

        /// <summary>
        /// Creates an invalid savepoint
        /// </summary>
        /// <returns>An invalid savepoint</returns>
        public static Savepoint Invalid => new Savepoint(-1, null, Pgno.None, Pgno.None, 0, 0);

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(Savepoint other) => _id == other._id && string.Equals(_name, other._name, StringComparison.Ordinal);

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is Savepoint other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_id);
            hash.Add(_name, StringComparer.Ordinal);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => string.IsNullOrEmpty(_name) ? $"Savepoint({_id})" : $"Savepoint({_name}:{_id})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(Savepoint left, Savepoint right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(Savepoint left, Savepoint right) => !left.Equals(right);
    }

    /// <summary>
    /// Represents a page reference in the pager
    /// </summary>
    public readonly struct PageRef : IEquatable<PageRef>
    {
        private readonly Pgno _pageNumber;
        private readonly int _referenceCount;
        private readonly PageState _state;
        private readonly PageCacheFlags _flags;

        /// <summary>
        /// Gets the page number
        /// </summary>
        public Pgno PageNumber => _pageNumber;

        /// <summary>
        /// Gets the reference count
        /// </summary>
        public int ReferenceCount => _referenceCount;

        /// <summary>
        /// Gets the page state
        /// </summary>
        public PageState State => _state;

        /// <summary>
        /// Gets the page cache flags
        /// </summary>
        public PageCacheFlags Flags => _flags;

        /// <summary>
        /// Gets whether the page is referenced
        /// </summary>
        public bool IsReferenced => _referenceCount > 0;

        /// <summary>
        /// Gets whether the page is dirty
        /// </summary>
        public bool IsDirty => (_flags & PageCacheFlags.Dirty) != 0;

        /// <summary>
        /// Gets whether the page is writable
        /// </summary>
        public bool IsWritable => (_flags & PageCacheFlags.IsWriteable) != 0;

        /// <summary>
        /// Gets whether the page is valid
        /// </summary>
        public bool IsValid => _state == PageState.Valid || _state == PageState.Dirty;

        /// <summary>
        /// Initializes a new page reference
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="referenceCount">The reference count</param>
        /// <param name="state">The page state</param>
        /// <param name="flags">The page cache flags</param>
        public PageRef(Pgno pageNumber, int referenceCount = 0, PageState state = PageState.NotLoaded, PageCacheFlags flags = PageCacheFlags.None)
        {
            _pageNumber = pageNumber;
            _referenceCount = Math.Max(0, referenceCount);
            _state = state;
            _flags = flags;
        }

        /// <summary>
        /// Creates a new page reference with the specified state
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="state">The page state</param>
        /// <param name="flags">The page cache flags</param>
        /// <returns>A new page reference</returns>
        public static PageRef Create(Pgno pageNumber, PageState state = PageState.NotLoaded, PageCacheFlags flags = PageCacheFlags.None)
        {
            return new PageRef(pageNumber, 0, state, flags);
        }

        /// <summary>
        /// Creates a new page reference with one reference
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="flags">The page cache flags</param>
        /// <returns>A new page reference</returns>
        public static PageRef CreateReferenced(Pgno pageNumber, PageCacheFlags flags = PageCacheFlags.None)
        {
            return new PageRef(pageNumber, 1, PageState.Valid, flags);
        }

        /// <summary>
        /// Creates a dirty page reference
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <returns>A dirty page reference</returns>
        public static PageRef CreateDirty(Pgno pageNumber)
        {
            return new PageRef(pageNumber, 1, PageState.Dirty, PageCacheFlags.Dirty | PageCacheFlags.IsWriteable);
        }

        /// <summary>
        /// Returns a new page reference with incremented reference count
        /// </summary>
        /// <returns>A new page reference with incremented count</returns>
        public PageRef IncrementRef()
        {
            return new PageRef(_pageNumber, _referenceCount + 1, _state, _flags);
        }

        /// <summary>
        /// Returns a new page reference with decremented reference count
        /// </summary>
        /// <returns>A new page reference with decremented count</returns>
        public PageRef DecrementRef()
        {
            return new PageRef(_pageNumber, Math.Max(0, _referenceCount - 1), _state, _flags);
        }

        /// <summary>
        /// Returns a new page reference with the specified state
        /// </summary>
        /// <param name="state">The new state</param>
        /// <returns>A new page reference with the specified state</returns>
        public PageRef WithState(PageState state)
        {
            return new PageRef(_pageNumber, _referenceCount, state, _flags);
        }

        /// <summary>
        /// Returns a new page reference with the specified flags
        /// </summary>
        /// <param name="flags">The new flags</param>
        /// <returns>A new page reference with the specified flags</returns>
        public PageRef WithFlags(PageCacheFlags flags)
        {
            return new PageRef(_pageNumber, _referenceCount, _state, flags);
        }

        /// <summary>
        /// Returns a new page reference with additional flags set
        /// </summary>
        /// <param name="flags">The flags to add</param>
        /// <returns>A new page reference with additional flags</returns>
        public PageRef AddFlags(PageCacheFlags flags)
        {
            return new PageRef(_pageNumber, _referenceCount, _state, _flags | flags);
        }

        /// <summary>
        /// Returns a new page reference with flags removed
        /// </summary>
        /// <param name="flags">The flags to remove</param>
        /// <returns>A new page reference with flags removed</returns>
        public PageRef RemoveFlags(PageCacheFlags flags)
        {
            return new PageRef(_pageNumber, _referenceCount, _state, _flags & ~flags);
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(PageRef other)
        {
            return _pageNumber == other._pageNumber &&
                   _referenceCount == other._referenceCount &&
                   _state == other._state &&
                   _flags == other._flags;
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is PageRef other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_pageNumber);
            hash.Add(_referenceCount);
            hash.Add(_state);
            hash.Add(_flags);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString() => $"PageRef({_pageNumber}, refs={_referenceCount}, state={_state}, flags={_flags})";

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(PageRef left, PageRef right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(PageRef left, PageRef right) => !left.Equals(right);
    }

    /// <summary>
    /// Helper methods for pager operations
    /// </summary>
    public static class PagerHelper
    {
        /// <summary>
        /// Checks if a journal mode uses write-ahead logging
        /// </summary>
        /// <param name="mode">The journal mode</param>
        /// <returns>True if the mode uses WAL</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool IsWalMode(JournalMode mode) => mode == JournalMode.Wal;

        /// <summary>
        /// Checks if a journal mode uses a rollback journal
        /// </summary>
        /// <param name="mode">The journal mode</param>
        /// <returns>True if the mode uses a rollback journal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool UsesRollbackJournal(JournalMode mode)
        {
            return mode != JournalMode.Off && mode != JournalMode.Wal && mode != JournalMode.Query;
        }

        /// <summary>
        /// Gets the synchronization level flags
        /// </summary>
        /// <param name="level">The synchronization level</param>
        /// <returns>The flags for the synchronization level</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static int GetSyncFlags(SynchronizationLevel level)
        {
            return level switch
            {
                SynchronizationLevel.Off => 1,
                SynchronizationLevel.Normal => 2,
                SynchronizationLevel.Full => 3,
                SynchronizationLevel.Extra => 4,
                _ => 2
            };
        }

        /// <summary>
        /// Determines if a page state allows writing
        /// </summary>
        /// <param name="state">The page state</param>
        /// <returns>True if writing is allowed</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool AllowsWriting(PageState state)
        {
            return state == PageState.Valid || state == PageState.Dirty;
        }

        /// <summary>
        /// Determines if a page state allows reading
        /// </summary>
        /// <param name="state">The page state</param>
        /// <returns>True if reading is allowed</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool AllowsReading(PageState state)
        {
            return state != PageState.NotLoaded && state != PageState.Error && state != PageState.Reading;
        }
    }
}