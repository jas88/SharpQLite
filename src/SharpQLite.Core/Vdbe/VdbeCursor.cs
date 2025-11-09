using System;
using System.Collections.Generic;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Represents a cursor in the VDBE virtual machine.
    /// This is the managed equivalent of SQLite's cursor structures,
    /// providing safe cursor operations using modern C# patterns.
    /// </summary>
    public readonly struct VdbeCursor : IEquatable<VdbeCursor>
    {
        private readonly int _cursorNumber;
        private readonly CursorType _cursorType;
        private readonly Pgno _rootPage;
        private readonly CursorState _state;
        private readonly int _register;
        private readonly bool _isOrdered;
        private readonly bool _isDistinct;

        /// <summary>
        /// Gets the cursor number
        /// </summary>
        public int CursorNumber => _cursorNumber;

        /// <summary>
        /// Gets the cursor type
        /// </summary>
        public CursorType CursorType => _cursorType;

        /// <summary>
        /// Gets the root page (for table/index cursors)
        /// </summary>
        public Pgno RootPage => _rootPage;

        /// <summary>
        /// Gets the cursor state
        /// </summary>
        public CursorState State => _state;

        /// <summary>
        /// Gets the register number for pseudo-tables
        /// </summary>
        public int Register => _register;

        /// <summary>
        /// Gets whether the cursor is ordered
        /// </summary>
        public bool IsOrdered => _isOrdered;

        /// <summary>
        /// Gets whether the cursor enforces distinctness
        /// </summary>
        public bool IsDistinct => _isDistinct;

        /// <summary>
        /// Gets whether the cursor is valid
        /// </summary>
        public bool IsValid => _cursorNumber >= 0 && _state != CursorState.Invalid;

        /// <summary>
        /// Gets whether the cursor is at EOF
        /// </summary>
        public bool IsAtEof => _state == CursorState.Eof;

        /// <summary>
        /// Gets whether the cursor is positioned
        /// </summary>
        public bool IsPositioned => _state == CursorState.Positioned;

        /// <summary>
        /// Gets whether the cursor is a table cursor
        /// </summary>
        public bool IsTableCursor => _cursorType == CursorType.Table;

        /// <summary>
        /// Gets whether the cursor is an index cursor
        /// </summary>
        public bool IsIndexCursor => _cursorType == CursorType.Index;

        /// <summary>
        /// Gets whether the cursor is a pseudo-table
        /// </summary>
        public bool IsPseudoTable => _cursorType == CursorType.PseudoTable;

        /// <summary>
        /// Gets whether the cursor is a sorter
        /// </summary>
        public bool IsSorter => _cursorType == CursorType.Sorter;

        /// <summary>
        /// Gets whether the cursor is ephemeral
        /// </summary>
        public bool IsEphemeral => _cursorType == CursorType.Ephemeral;

        /// <summary>
        /// Gets whether the cursor is for a virtual table
        /// </summary>
        public bool IsVirtualTable => _cursorType == CursorType.VirtualTable;

        /// <summary>
        /// Gets whether the cursor is for a subquery
        /// </summary>
        public bool IsSubquery => _cursorType == CursorType.Subquery;

        /// <summary>
        /// Initializes a new VDBE cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="cursorType">The cursor type</param>
        /// <param name="rootPage">The root page</param>
        /// <param name="state">The cursor state</param>
        /// <param name="register">The register number for pseudo-tables</param>
        /// <param name="isOrdered">Whether the cursor is ordered</param>
        /// <param name="isDistinct">Whether the cursor enforces distinctness</param>
        public VdbeCursor(
            int cursorNumber,
            CursorType cursorType,
            Pgno rootPage = default,
            CursorState state = CursorState.Invalid,
            int register = -1,
            bool isOrdered = false,
            bool isDistinct = false)
        {
            _cursorNumber = cursorNumber;
            _cursorType = cursorType;
            _rootPage = rootPage;
            _state = state;
            _register = register;
            _isOrdered = isOrdered;
            _isDistinct = isDistinct;
        }

        /// <summary>
        /// Represents an invalid cursor
        /// </summary>
        public static VdbeCursor Invalid => new VdbeCursor(-1, CursorType.Table, CursorState.Invalid);

        /// <summary>
        /// Creates a table cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="rootPage">The root page</param>
        /// <param name="isOrdered">Whether the cursor is ordered</param>
        /// <returns>A table cursor</returns>
        public static VdbeCursor CreateTableCursor(int cursorNumber, Pgno rootPage, bool isOrdered = false)
        {
            return new VdbeCursor(cursorNumber, CursorType.Table, rootPage, CursorState.BeforeFirst, -1, isOrdered, false);
        }

        /// <summary>
        /// Creates an index cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="rootPage">The root page</param>
        /// <param name="isOrdered">Whether the cursor is ordered</param>
        /// <returns>An index cursor</returns>
        public static VdbeCursor CreateIndexCursor(int cursorNumber, Pgno rootPage, bool isOrdered = true)
        {
            return new VdbeCursor(cursorNumber, CursorType.Index, rootPage, CursorState.BeforeFirst, -1, isOrdered, false);
        }

        /// <summary>
        /// Creates a pseudo-table cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="register">The register number</param>
        /// <returns>A pseudo-table cursor</returns>
        public static VdbeCursor CreatePseudoTableCursor(int cursorNumber, int register)
        {
            return new VdbeCursor(cursorNumber, CursorType.PseudoTable, Pgno.None, CursorState.Positioned, register, false, false);
        }

        /// <summary>
        /// Creates a sorter cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <returns>A sorter cursor</returns>
        public static VdbeCursor CreateSorterCursor(int cursorNumber)
        {
            return new VdbeCursor(cursorNumber, CursorType.Sorter, Pgno.None, CursorState.BeforeFirst, -1, true, false);
        }

        /// <summary>
        /// Creates an ephemeral cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="isDistinct">Whether the cursor enforces distinctness</param>
        /// <returns>An ephemeral cursor</returns>
        public static VdbeCursor CreateEphemeralCursor(int cursorNumber, bool isDistinct = false)
        {
            return new VdbeCursor(cursorNumber, CursorType.Ephemeral, Pgno.None, CursorState.BeforeFirst, -1, false, isDistinct);
        }

        /// <summary>
        /// Creates a virtual table cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <param name="rootPage">The root page</param>
        /// <returns>A virtual table cursor</returns>
        public static VdbeCursor CreateVirtualTableCursor(int cursorNumber, Pgno rootPage)
        {
            return new VdbeCursor(cursorNumber, CursorType.VirtualTable, rootPage, CursorState.BeforeFirst, -1, false, false);
        }

        /// <summary>
        /// Creates a subquery cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <returns>A subquery cursor</returns>
        public static VdbeCursor CreateSubqueryCursor(int cursorNumber)
        {
            return new VdbeCursor(cursorNumber, CursorType.Subquery, Pgno.None, CursorState.BeforeFirst, -1, false, false);
        }

        /// <summary>
        /// Returns a new cursor with the specified state
        /// </summary>
        /// <param name="state">The new state</param>
        /// <returns>A new cursor with the specified state</returns>
        public VdbeCursor WithState(CursorState state)
        {
            return new VdbeCursor(_cursorNumber, _cursorType, _rootPage, state, _register, _isOrdered, _isDistinct);
        }

        /// <summary>
        /// Returns a new cursor positioned before the first row
        /// </summary>
        /// <returns>A new cursor positioned before the first row</returns>
        public VdbeCursor BeforeFirst()
        {
            return WithState(CursorState.BeforeFirst);
        }

        /// <summary>
        /// Returns a new cursor positioned after the last row
        /// </summary>
        /// <returns>A new cursor positioned after the last row</returns>
        public VdbeCursor AfterLast()
        {
            return WithState(CursorState.Eof);
        }

        /// <summary>
        /// Returns a new cursor positioned on a row
        /// </summary>
        /// <returns>A new cursor positioned on a row</returns>
        public VdbeCursor Positioned()
        {
            return WithState(CursorState.Positioned);
        }

        /// <summary>
        /// Returns a new cursor with the ordered flag set
        /// </summary>
        /// <param name="isOrdered">Whether the cursor is ordered</param>
        /// <returns>A new cursor with the ordered flag set</returns>
        public VdbeCursor WithOrdered(bool isOrdered)
        {
            return new VdbeCursor(_cursorNumber, _cursorType, _rootPage, _state, _register, isOrdered, _isDistinct);
        }

        /// <summary>
        /// Returns a new cursor with the distinct flag set
        /// </summary>
        /// <param name="isDistinct">Whether the cursor enforces distinctness</param>
        /// <returns>A new cursor with the distinct flag set</returns>
        public VdbeCursor WithDistinct(bool isDistinct)
        {
            return new VdbeCursor(_cursorNumber, _cursorType, _rootPage, _state, _register, _isOrdered, isDistinct);
        }

        /// <summary>
        /// Returns a new cursor with the specified register (for pseudo-tables)
        /// </summary>
        /// <param name="register">The register number</param>
        /// <returns>A new cursor with the specified register</returns>
        public VdbeCursor WithRegister(int register)
        {
            return new VdbeCursor(_cursorNumber, _cursorType, _rootPage, _state, register, _isOrdered, _isDistinct);
        }

        /// <summary>
        /// Returns a reset cursor
        /// </summary>
        /// <returns>A reset cursor</returns>
        public VdbeCursor Reset()
        {
            if (_cursorType == CursorType.PseudoTable)
            {
                return WithState(CursorState.Positioned);
            }
            else
            {
                return WithState(CursorState.BeforeFirst);
            }
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(VdbeCursor other)
        {
            return _cursorNumber == other._cursorNumber &&
                   _cursorType == other._cursorType &&
                   _rootPage == other._rootPage &&
                   _state == other._state &&
                   _register == other._register &&
                   _isOrdered == other._isOrdered &&
                   _isDistinct == other._isDistinct;
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is VdbeCursor other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_cursorNumber);
            hash.Add(_cursorType);
            hash.Add(_rootPage);
            hash.Add(_state);
            hash.Add(_register);
            hash.Add(_isOrdered);
            hash.Add(_isDistinct);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            var stateStr = _state.ToString().ToLowerInvariant();
            var typeStr = _cursorType.ToString().ToLowerInvariant();
            
            if (_cursorType == CursorType.PseudoTable)
            {
                return $"cursor {_cursorNumber} ({typeStr} on reg {_register}) [{stateStr}]";
            }
            else if (_rootPage != Pgno.None)
            {
                return $"cursor {_cursorNumber} ({typeStr} on page {_rootPage}) [{stateStr}]";
            }
            else
            {
                return $"cursor {_cursorNumber} ({typeStr}) [{stateStr}]";
            }
        }

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(VdbeCursor left, VdbeCursor right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(VdbeCursor left, VdbeCursor right) => !left.Equals(right);
    }

    /// <summary>
    /// Cursor state enumeration
    /// </summary>
    public enum CursorState
    {
        /// <summary>
        /// Cursor is invalid
        /// </summary>
        Invalid,

        /// <summary>
        /// Cursor is positioned before the first row
        /// </summary>
        BeforeFirst,

        /// <summary>
        /// Cursor is positioned on a valid row
        /// </summary>
        Positioned,

        /// <summary>
        /// Cursor is at end of file (no more rows)
        /// </summary>
        Eof,

        /// <summary>
        /// Cursor is in an error state
        /// </summary>
        Error
    }

    /// <summary>
    /// Represents a VDBE frame for subprogram execution
    /// </summary>
    public sealed class VdbeFrame
    {
        /// <summary>
        /// Gets the frame number
        /// </summary>
        public int FrameNumber { get; }

        /// <summary>
        /// Gets the return address
        /// </summary>
        public int ReturnAddress { get; }

        /// <summary>
        /// Gets the saved program counter
        /// </summary>
        public int SavedProgramCounter { get; }

        /// <summary>
        /// Gets the saved registers
        /// </summary>
        public IReadOnlyDictionary<int, Mem> SavedRegisters { get; }

        /// <summary>
        /// Gets the saved cursors
        /// </summary>
        public IReadOnlyList<VdbeCursor> SavedCursors { get; }

        /// <summary>
        /// Gets the parent frame
        /// </summary>
        public VdbeFrame? Parent { get; }

        /// <summary>
        /// Gets the depth of the frame stack
        /// </summary>
        public int Depth { get; }

        /// <summary>
        /// Initializes a new VDBE frame
        /// </summary>
        /// <param name="frameNumber">The frame number</param>
        /// <param name="returnAddress">The return address</param>
        /// <param name="programCounter">The program counter</param>
        /// <param name="registers">The current registers</param>
        /// <param name="cursors">The current cursors</param>
        /// <param name="parent">The parent frame</param>
        public VdbeFrame(
            int frameNumber,
            int returnAddress,
            int programCounter,
            IDictionary<int, Mem> registers,
            IList<VdbeCursor> cursors,
            VdbeFrame? parent = null)
        {
            FrameNumber = frameNumber;
            ReturnAddress = returnAddress;
            SavedProgramCounter = programCounter;
            SavedRegisters = new Dictionary<int, Mem>(registers);
            SavedCursors = new List<VdbeCursor>(cursors);
            Parent = parent;
            Depth = parent?.Depth + 1 ?? 0;
        }

        /// <summary>
        /// Gets a saved register value
        /// </summary>
        /// <param name="register">The register number</param>
        /// <returns>The register value</returns>
        public Mem GetSavedRegister(int register)
        {
            return SavedRegisters.TryGetValue(register, out var value) ? value : Mem.Null;
        }

        /// <summary>
        /// Gets a saved cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <returns>The cursor</returns>
        public VdbeCursor GetSavedCursor(int cursorNumber)
        {
            return cursorNumber >= 0 && cursorNumber < SavedCursors.Count 
                ? SavedCursors[cursorNumber] 
                : VdbeCursor.Invalid;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Frame {FrameNumber}: return={ReturnAddress}, pc={SavedProgramCounter}, depth={Depth}";
        }
    }
}