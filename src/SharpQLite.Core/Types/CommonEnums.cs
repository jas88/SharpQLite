namespace SharpQLite.Core.Types;

/// <summary>
/// Represents journal modes for SQLite databases
/// </summary>
public enum JournalMode
{
    /// <summary>
    /// Delete mode (default)
    /// </summary>
    Delete,

    /// <summary>
    /// Truncate mode
    /// </summary>
    Truncate,

    /// <summary>
    /// Persist mode
    /// </summary>
    Persist,

    /// <summary>
    /// Memory mode
    /// </summary>
    Memory,

    /// <summary>
    /// WAL (Write-Ahead Logging) mode
    /// </summary>
    WAL,

    /// <summary>
    /// Off mode
    /// </summary>
    Off
}

/// <summary>
/// Represents auto-vacuum modes
/// </summary>
public enum AutoVacuumMode
{
    /// <summary>
    /// No auto-vacuum
    /// </summary>
    None = 0,

    /// <summary>
    /// Full auto-vacuum
    /// </summary>
    Full = 1,

    /// <summary>
    /// Incremental vacuum
    /// </summary>
    Incremental = 2
}

/// <summary>
/// Represents synchronization levels
/// </summary>
public enum SynchronizationLevel
{
    /// <summary>
    /// No synchronization
    /// </summary>
    Off = 0,

    /// <summary>
    /// Normal synchronization
    /// </summary>
    Normal = 1,

    /// <summary>
    /// Full synchronization
    /// </summary>
    Full = 2,

    /// <summary>
    /// Extra synchronization
    /// </summary>
    Extra = 3
}

/// <summary>
/// Represents B-tree flags
/// </summary>
[Flags]
public enum BtreeFlags
{
    /// <summary>
    /// No special flags
    /// </summary>
    None = 0,

    /// <summary>
    /// Memory-only database
    /// </summary>
    Memory = 1 << 0,

    /// <summary>
    /// Read-only database
    /// </summary>
    ReadOnly = 1 << 1,

    /// <summary>
    /// Omit journaling
    /// </summary>
    OmitJournal = 1 << 2,

    /// <summary>
    /// No mutexing
    /// </summary>
    NoMutex = 1 << 3,

    /// <summary>
    /// Full mutex
    /// </summary>
    FullMutex = 1 << 4,

    /// <summary>
    /// Shared cache
    /// </summary>
    SharedCache = 1 << 5,

    /// <summary>
    /// Private cache
    /// </summary>
    PrivateCache = 1 << 6,

    /// <summary>
    /// WAL mode
    /// </summary>
    WAL = 1 << 7,

    /// <summary>
    /// Temp database
    /// </summary>
    Temp = 1 << 8
}

/// <summary>
/// Represents page types in B-tree
/// </summary>
public enum PageType : byte
{
    /// <summary>
    /// Interior index page
    /// </summary>
    InteriorIndex = 2,

    /// <summary>
    /// Interior table page
    /// </summary>
    InteriorTable = 5,

    /// <summary>
    /// Leaf index page
    /// </summary>
    LeafIndex = 10,

    /// <summary>
    /// Leaf table page
    /// </summary>
    LeafTable = 13
}

/// <summary>
/// Represents cursor states
/// </summary>
public enum CursorState
{
    /// <summary>
    /// Cursor is invalid
    /// </summary>
    Invalid = 0,

    /// <summary>
    /// Cursor is at beginning
    /// </summary>
    AtBeginning = 1,

    /// <summary>
    /// Cursor is at valid position
    /// </summary>
    Valid = 2,

    /// <summary>
    /// Cursor is at end
    /// </summary>
    AtEnd = 3
}

/// <summary>
/// Represents B-tree search results
/// </summary>
public enum BTreeSearchResult
{
    /// <summary>
    /// Exact match found
    /// </summary>
    Exact = 0,

    /// <summary>
    /// Insertion point found (key not present)
    /// </summary>
    InsertionPoint = 1,

    /// <summary>
    /// Key is out of range
    /// </summary>
    OutOfRange = 2,

    /// <summary>
    /// Error occurred during search
    /// </summary>
    Error = 3
}

/// <summary>
/// Represents B-tree page flags
/// </summary>
[Flags]
public enum BTreePageFlags : byte
{
    /// <summary>
    /// No special flags
    /// </summary>
    None = 0,

    /// <summary>
    /// Page is part of the freelist
    /// </summary>
    Freelist = 1 << 0,

    /// <summary>
    /// Page is the first freelist trunk page
    /// </summary>
    FirstFreelist = 1 << 1,

    /// <summary>
    /// Page is a leaf page
    /// </summary>
    Leaf = 1 << 2,

    /// <summary>
    /// Page is an interior page
    /// </summary>
    Interior = 1 << 3,

    /// <summary>
    /// Page is a root page
    /// </summary>
    Root = 1 << 4,

    /// <summary>
    /// Page is locked
    /// </summary>
    Locked = 1 << 5,

    /// <summary>
    /// Page is dirty
    /// </summary>
    Dirty = 1 << 6,

    /// <summary>
    /// Page is in use
    /// </summary>
    InUse = 1 << 7
}

/// <summary>
/// Represents cell header formats
/// </summary>
public enum CellHeaderFormat
{
    /// <summary>
    /// Leaf table cell format
    /// </summary>
    LeafTable,

    /// <summary>
    /// Interior index cell format
    /// </summary>
    InteriorIndex,

    /// <summary>
    /// Leaf index cell format
    /// </summary>
    LeafIndex
}

/// <summary>
/// Represents type affinity for columns
/// </summary>
public enum TypeAffinity
{
    /// <summary>
    /// No affinity
    /// </summary>
    None = 0,

    /// <summary>
    /// Integer affinity
    /// </summary>
    Integer = 1,

    /// <summary>
    /// Text affinity
    /// </summary>
    Text = 2,

    /// <summary>
    /// Blob affinity
    /// </summary>
    Blob = 3,

    /// <summary>
    /// Real affinity
    /// </summary>
    Real = 4,

    /// <summary>
    /// Numeric affinity
    /// </summary>
    Numeric = 5
}

/// <summary>
/// Represents trigger timing
/// </summary>
public enum TriggerTiming
{
    /// <summary>
    /// Before trigger
    /// </summary>
    Before = 0,

    /// <summary>
    /// After trigger
    /// </summary>
    After = 1,

    /// <summary>
    /// Instead of trigger
    /// </summary>
    InsteadOf = 2
}

/// <summary>
/// Represents trigger DML operations
/// </summary>
public enum TriggerDmlOperation
{
    /// <summary>
    /// Insert operation
    /// </summary>
    Insert = 0,

    /// <summary>
    /// Update operation
    /// </summary>
    Update = 1,

    /// <summary>
    /// Delete operation
    /// </summary>
    Delete = 2
}