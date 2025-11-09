using System;
using System.Runtime.CompilerServices;

#if NETSTANDARD2_1
// Use the compatibility shim MethodImplOptions for .NET Standard 2.1
using MethodImplOptions = System.Runtime.CompilerServices.MethodImplOptions;
#endif

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Core VDBE (Virtual Database Engine) type definitions and enums.
    /// Provides the foundation for SQLite's virtual machine implementation in SharpQLite.
    /// </summary>

    /// <summary>
    /// VDBE opcodes - the fundamental operations of the virtual machine
    /// </summary>
    public enum OpCode : byte
    {
        // Transaction operations
        Transaction = 1,
        Checkpoint = 2,
        Commit = 3,
        Rollback = 4,
        Savepoint = 5,
        Release = 6,
        RollbackTo = 7,

        // Program flow control
        Goto = 8,
        GotoIfTrue = 9,
        GotoIfFalse = 10,
        GotoIfNotNull = 11,
        GotoIfNull = 12,
        Yield = 13,
        Halt = 14,
        HaltIfNull = 15,
        String = 16,
        Null = 17,
        SoftNull = 18,
        Blob = 19,
        Variable = 20,
        Move = 21,
        Copy = 22,
        SCopy = 23,
        IntCopy = 24,
        ResultRow = 25,
        MakeRecord = 26,
        Count = 27,
        ReadCookie = 28,
        SetCookie = 29,
        ReopenIdx = 30,
        OpenRead = 31,
        OpenWrite = 32,
        OpenAutoindex = 33,
        OpenEphemeral = 34,
        SorterOpen = 35,
        SequenceTest = 36,
        OpenPseudo = 37,
        Close = 38,
        SeekLT = 39,
        SeekLE = 40,
        SeekGE = 41,
        SeekGT = 42,
        Seek = 43,
        NotFound = 44,
        Found = 45,
        IsUnique = 46,
        NotExists = 47,
        Sequence = 48,
        NewRowid = 49,
        Insert = 50,
        InsertInt = 51,
        Delete = 52,
        ResetCount = 53,
        Key = 54,
        RowKey = 55,
        RowData = 56,
        Rowid = 57,
        NullRow = 58,
        Last = 59,
        SorterSort = 60,
        Sort = 61,
        Rewind = 62,
        Prev = 63,
        Next = 64,
        SorterNext = 65,
        SorterPrev = 66,
        IdxInsert = 67,
        IdxDelete = 68,
        IdxRowid = 69,
        IdxLE = 70,
        IdxGT = 71,
        IdxLT = 72,
        IdxGE = 73,
        Destroy = 74,
        Clear = 75,
        ResetSorter = 76,
        CreateIndex = 77,
        CreateTable = 78,
        ParseSchema = 79,
        LoadAnalysis = 80,
        DropTable = 81,
        DropIndex = 82,
        DropTrigger = 83,
        IntegrityCk = 84,
        RowSetTest = 85,
        Program = 86,
        Param = 87,
        FkCounter = 88,
        FkIfZero = 89,
        MemMax = 90,
        IfPos = 91,
        IfNeg = 92,
        IfZero = 93,
        AggStep = 94,
        AggFinal = 95,
        Expire = 96,
        TableLock = 97,
        VBegin = 98,
        VCreate = 99,
        VDestroy = 100,
        VOpen = 101,
        VColumn = 102,
        VNext = 103,
        VRename = 104,
        Pagecount = 105,
        MaxPgcnt = 106,
        Init = 107,
        Noop = 108,
        Explain = 109,
        InitCoroutine = 110,
        EndCoroutine = 111,
        YieldOr = 112,

        // Additional operations for completeness
        Function = 114,
        Real = 115,
        Integer = 116,
        MustBeInt = 117,
        Once = 119,
        Negative = 141,
        Abs = 142,
        NullIf = 144,
        CollSeq = 145,
        AddImm = 149,
        IsNull = 150,
        ElseNotEq = 158,
        IfNot = 159,
        Compare = 164,
        BitNot = 181,
        String8 = 182
    }

    /// <summary>
    /// P4 parameter types for VDBE operations
    /// </summary>
    public enum P4Type : sbyte
    {
        /// <summary>
        /// No P4 parameter
        /// </summary>
        NotUsed = 0,

        /// <summary>
        /// P4 is a 32-bit integer
        /// </summary>
        Int32 = 1,

        /// <summary>
        /// P4 is a 64-bit integer
        /// </summary>
        Int64 = 2,

        /// <summary>
        /// P4 is a floating point value
        /// </summary>
        Real = 3,

        /// <summary>
        /// P4 is a string
        /// </summary>
        Static = 4,

        /// <summary>
        /// P4 is a dynamically allocated string
        /// </summary>
        Dynamic = 5,

        /// <summary>
        /// P4 is a function definition
        /// </summary>
        FuncDef = 6,

        /// <summary>
        /// P4 is a function context
        /// </summary>
        FuncCtx = 7,

        /// <summary>
        /// P4 is a collation sequence
        /// </summary>
        CollSeq = 8,

        /// <summary>
        /// P4 is a memory value
        /// </summary>
        Mem = 9,

        /// <summary>
        /// P4 is a virtual table
        /// </summary>
        VTab = 10,

        /// <summary>
        /// P4 is key information
        /// </summary>
        KeyInfo = 11,

        /// <summary>
        /// P4 is an integer array
        /// </summary>
        IntArray = 12,

        /// <summary>
        /// P4 is a subprogram
        /// </summary>
        SubProgram = 13,

        /// <summary>
        /// P4 is a table definition
        /// </summary>
        Table = 14,

        /// <summary>
        /// P4 is a subroutine signature
        /// </summary>
        SubrtnSig = 15,

        /// <summary>
        /// P4 is an expression
        /// </summary>
        Expr = 16
    }

    /// <summary>
    /// VDBE memory value types
    /// </summary>
    public enum MemType : byte
    {
        /// <summary>
        /// NULL value
        /// </summary>
        Null = 0,

        /// <summary>
        /// 8-bit signed integer
        /// </summary>
        Int8 = 1,

        /// <summary>
        /// 16-bit signed integer
        /// </summary>
        Int16 = 2,

        /// <summary>
        /// 32-bit signed integer
        /// </summary>
        Int32 = 3,

        /// <summary>
        /// 64-bit signed integer
        /// </summary>
        Int64 = 4,

        /// <summary>
        /// Single precision floating point
        /// </summary>
        Float = 5,

        /// <summary>
        /// Double precision floating point
        /// </summary>
        Double = 6,

        /// <summary>
        /// String value
        /// </summary>
        String = 7,

        /// <summary>
        /// Binary blob value
        /// </summary>
        Blob = 8,

        /// <summary>
        /// Boolean value
        /// </summary>
        Boolean = 9,

        /// <summary>
        /// Row reference
        /// </summary>
        Row = 10,

        /// <summary>
        /// Cursor reference
        /// </summary>
        Cursor = 11,

        /// <summary>
        /// Frame reference
        /// </summary>
        Frame = 12
    }

    /// <summary>
    /// VDBE execution flags
    /// </summary>
    [Flags]
    public enum VdbeFlags : uint
    {
        /// <summary>
        /// No special flags
        /// </summary>
        None = 0,

        /// <summary>
        /// Keep the explanation for debugging
        /// </summary>
        Explain = 0x0001,

        /// <summary>
        /// Execution has been interrupted
        /// </summary>
        Interrupted = 0x0002,

        /// <summary>
        /// Execution has failed
        /// </summary>
        Failed = 0x0004,

        /// <summary>
        /// Execution is in progress
        /// </summary>
        InVdbeMethod = 0x0008,

        /// <summary>
        /// Execution has a fatal error
        /// </summary>
        FatalError = 0x0010,

        /// <summary>
        /// Execution has been reset
        /// </summary>
        Reset = 0x0020,

        /// <summary>
        /// Statement has been finalized
        /// </summary>
        Finalized = 0x0040,

        /// <summary>
        /// Statement is being prepared
        /// </summary>
        Preparing = 0x0080,

        /// <summary>
        /// Statement is being stepped
        /// </summary>
        Stepping = 0x0100,

        /// <summary>
        /// Statement has been run once
        /// </summary>
        RunOnce = 0x0200,

        /// <summary>
        /// Statement uses temporary storage
        /// </summary>
        UsesStmtJournal = 0x0400,

        /// <summary>
        /// Statement is read-only
        /// </summary>
        ReadOnly = 0x0800,

        /// <summary>
        /// Statement may change the database
        /// </summary>
        ChangeSet = 0x1000,

        /// <summary>
        /// Statement has been optimized
        /// </summary>
        Optimized = 0x2000,

        /// <summary>
        /// Statement uses a recursive CTE
        /// </summary>
        Recursive = 0x4000,

        /// <summary>
        /// Statement uses window functions
        /// </summary>
        WindowFunctions = 0x8000
    }

    /// <summary>
    /// VDBE cursor types
    /// </summary>
    public enum CursorType
    {
        /// <summary>
        /// Table cursor
        /// </summary>
        Table,

        /// <summary>
        /// Index cursor
        /// </summary>
        Index,

        /// <summary>
        /// Pseudo-table cursor
        /// </summary>
        PseudoTable,

        /// <summary>
        /// Sorter cursor
        /// </summary>
        Sorter,

        /// <summary>
        /// Ephemeral cursor
        /// </summary>
        Ephemeral,

        /// <summary>
        /// Virtual table cursor
        /// </summary>
        VirtualTable,

        /// <summary>
        /// Subquery cursor
        /// </summary>
        Subquery
    }

    /// <summary>
    /// VDBE memory cell flags
    /// </summary>
    [Flags]
    public enum MemFlags : int
    {
        /// <summary>
        /// No special flags
        /// </summary>
        None = 0,

        /// <summary>
        /// Value is ephemeral (will be freed)
        /// </summary>
        Ephemeral = 0x01,

        /// <summary>
        /// Value is static (should not be freed)
        /// </summary>
        Static = 0x02,

        /// <summary>
        /// Value is dynamically allocated
        /// </summary>
        Dynamic = 0x04,

        /// <summary>
        /// Value is a blob
        /// </summary>
        Blob = 0x08,

        /// <summary>
        /// Value is zero-filled
        /// </summary>
        Zero = 0x10,

        /// <summary>
        /// Value is from a result set
        /// </summary>
        FromBind = 0x20,

        /// <summary>
        /// Value is a row reference
        /// </summary>
        RowSet = 0x40,

        /// <summary>
        /// Value is a frame reference
        /// </summary>
        Frame = 0x80,

        /// <summary>
        /// Value is null
        /// </summary>
        Null = 0x100,

        /// <summary>
        /// Value is signed
        /// </summary>
        Signed = 0x200,

        /// <summary>
        /// Value is unsigned
        /// </summary>
        Unsigned = 0x400,

        /// <summary>
        /// Value is an affinity value
        /// </summary>
        Affinity = 0x800
    }

    /// <summary>
    /// VDBE affinity types
    /// </summary>
    public enum Affinity : byte
    {
        /// <summary>
        /// No affinity
        /// </summary>
        None = 0,

        /// <summary>
        /// Text affinity
        /// </summary>
        Text = 1,

        /// <summary>
        /// Numeric affinity
        /// </summary>
        Numeric = 2,

        /// <summary>
        /// Integer affinity
        /// </summary>
        Integer = 3,

        /// <summary>
        /// Real affinity
        /// </summary>
        Real = 4,

        /// <summary>
        /// Blob affinity
        /// </summary>
        Blob = 5
    }

    /// <summary>
    /// Represents a VDBE operation with all its parameters
    /// </summary>
    public readonly struct VdbeOp : IEquatable<VdbeOp>
    {
        private readonly OpCode _opcode;
        private readonly P4Type _p4Type;
        private readonly ushort _p5;
        private readonly int _p1;
        private readonly int _p2;
        private readonly int _p3;
        private readonly object? _p4;

        /// <summary>
        /// Gets the operation code
        /// </summary>
        public OpCode Opcode => _opcode;

        /// <summary>
        /// Gets the P4 parameter type
        /// </summary>
        public P4Type P4Type => _p4Type;

        /// <summary>
        /// Gets the P5 parameter
        /// </summary>
        public ushort P5 => _p5;

        /// <summary>
        /// Gets the P1 parameter
        /// </summary>
        public int P1 => _p1;

        /// <summary>
        /// Gets the P2 parameter
        /// </summary>
        public int P2 => _p2;

        /// <summary>
        /// Gets the P3 parameter
        /// </summary>
        public int P3 => _p3;

        /// <summary>
        /// Gets the P4 parameter
        /// </summary>
        public object? P4 => _p4;

        /// <summary>
        /// Gets whether this operation is a jump
        /// </summary>
        public bool IsJump => IsJumpOpcode(_opcode);

        /// <summary>
        /// Gets whether this operation modifies the database
        /// </summary>
        public bool IsWrite => IsWriteOpcode(_opcode);

        /// <summary>
        /// Gets whether this operation reads from the database
        /// </summary>
        public bool IsRead => IsReadOpcode(_opcode);

        /// <summary>
        /// Initializes a new VDBE operation
        /// </summary>
        /// <param name="opcode">The operation code</param>
        /// <param name="p1">The P1 parameter</param>
        /// <param name="p2">The P2 parameter</param>
        /// <param name="p3">The P3 parameter</param>
        /// <param name="p4">The P4 parameter</param>
        /// <param name="p4Type">The P4 parameter type</param>
        /// <param name="p5">The P5 parameter</param>
        public VdbeOp(OpCode opcode, int p1 = 0, int p2 = 0, int p3 = 0, object? p4 = null, P4Type p4Type = P4Type.NotUsed, ushort p5 = 0)
        {
            _opcode = opcode;
            _p1 = p1;
            _p2 = p2;
            _p3 = p3;
            _p4 = p4;
            _p4Type = p4Type;
            _p5 = p5;
        }

        /// <summary>
        /// Creates a simple operation with only P1, P2, P3 parameters
        /// </summary>
        /// <param name="opcode">The operation code</param>
        /// <param name="p1">The P1 parameter</param>
        /// <param name="p2">The P2 parameter</param>
        /// <param name="p3">The P3 parameter</param>
        /// <returns>A new operation</returns>
        public static VdbeOp Simple(OpCode opcode, int p1 = 0, int p2 = 0, int p3 = 0)
        {
            return new VdbeOp(opcode, p1, p2, p3);
        }

        /// <summary>
        /// Creates an operation with an integer P4 parameter
        /// </summary>
        /// <param name="opcode">The operation code</param>
        /// <param name="p1">The P1 parameter</param>
        /// <param name="p2">The P2 parameter</param>
        /// <param name="p3">The P3 parameter</param>
        /// <param name="p4">The integer P4 parameter</param>
        /// <param name="p5">The P5 parameter</param>
        /// <returns>A new operation</returns>
        public static VdbeOp WithInt32P4(OpCode opcode, int p1, int p2, int p3, int p4, ushort p5 = 0)
        {
            return new VdbeOp(opcode, p1, p2, p3, p4, P4Type.Int32, p5);
        }

        /// <summary>
        /// Creates an operation with a string P4 parameter
        /// </summary>
        /// <param name="opcode">The operation code</param>
        /// <param name="p1">The P1 parameter</param>
        /// <param name="p2">The P2 parameter</param>
        /// <param name="p3">The P3 parameter</param>
        /// <param name="p4">The string P4 parameter</param>
        /// <param name="p5">The P5 parameter</param>
        /// <returns>A new operation</returns>
        public static VdbeOp WithStringP4(OpCode opcode, int p1, int p2, int p3, string p4, ushort p5 = 0)
        {
            return new VdbeOp(opcode, p1, p2, p3, p4, P4Type.Static, p5);
        }

        /// <summary>
        /// Creates an operation with a memory P4 parameter
        /// </summary>
        /// <param name="opcode">The operation code</param>
        /// <param name="p1">The P1 parameter</param>
        /// <param name="p2">The P2 parameter</param>
        /// <param name="p3">The P3 parameter</param>
        /// <param name="p4">The memory P4 parameter</param>
        /// <param name="p5">The P5 parameter</param>
        /// <returns>A new operation</returns>
        public static VdbeOp WithMemP4(OpCode opcode, int p1, int p2, int p3, Mem p4, ushort p5 = 0)
        {
            return new VdbeOp(opcode, p1, p2, p3, p4, P4Type.Mem, p5);
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(VdbeOp other)
        {
            return _opcode == other._opcode &&
                   _p1 == other._p1 &&
                   _p2 == other._p2 &&
                   _p3 == other._p3 &&
                   _p4Type == other._p4Type &&
                   _p5 == other._p5 &&
                   Equals(_p4, other._p4);
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is VdbeOp other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_opcode);
            hash.Add(_p1);
            hash.Add(_p2);
            hash.Add(_p3);
            hash.Add(_p4Type);
            hash.Add(_p5);
            hash.Add(_p4);
            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            var p4Str = _p4Type switch
            {
                P4Type.NotUsed => "",
                P4Type.Int32 => $", p4={_p4}",
                P4Type.Int64 => $", p4={_p4}",
                P4Type.Real => $", p4={_p4}",
                P4Type.Static => $", p4=\"{_p4}\"",
                P4Type.Dynamic => $", p4=\"{_p4}\"",
                _ => $", p4={_p4}({_p4Type})"
            };

            var p5Str = _p5 != 0 ? $", p5={_p5}" : "";
            return $"{_opcode} p1={_p1}, p2={_p2}, p3={_p3}{p4Str}{p5Str}";
        }

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(VdbeOp left, VdbeOp right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(VdbeOp left, VdbeOp right) => !left.Equals(right);

        /// <summary>
        /// Determines if an opcode is a jump operation
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private static bool IsJumpOpcode(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.Goto or OpCode.GotoIfTrue or OpCode.GotoIfFalse or OpCode.GotoIfNotNull or OpCode.GotoIfNull or OpCode.Yield or OpCode.Halt or OpCode.HaltIfNull or OpCode.SeekLT or OpCode.SeekLE or OpCode.SeekGE or OpCode.SeekGT or OpCode.Seek or OpCode.NotFound or OpCode.Found or OpCode.IfPos or OpCode.IfNeg or OpCode.IfZero => true,
                _ => false
            };
        }

        /// <summary>
        /// Determines if an opcode is a write operation
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private static bool IsWriteOpcode(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.Insert or OpCode.InsertInt or OpCode.Delete or OpCode.IdxInsert or OpCode.IdxDelete or OpCode.CreateIndex or OpCode.CreateTable or OpCode.DropTable or OpCode.DropIndex or OpCode.DropTrigger or OpCode.VCreate or OpCode.VDestroy or OpCode.VRename => true,
                _ => false
            };
        }

        /// <summary>
        /// Determines if an opcode is a read operation
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private static bool IsReadOpcode(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.OpenRead or OpCode.OpenWrite or OpCode.OpenAutoindex or OpCode.OpenEphemeral or OpCode.SorterOpen or OpCode.Key or OpCode.RowKey or OpCode.RowData or OpCode.Rowid or OpCode.Last or OpCode.Rewind or OpCode.Prev or OpCode.Next or OpCode.SorterNext or OpCode.SorterPrev or OpCode.IdxRowid or OpCode.IdxLE or OpCode.IdxGT or OpCode.IdxLT or OpCode.IdxGE or OpCode.VColumn or OpCode.VNext or OpCode.ReadCookie => true,
                _ => false
            };
        }
    }

    /// <summary>
    /// Represents a memory cell in the VDBE
    /// </summary>
    public readonly struct Mem : IEquatable<Mem>
    {
        private readonly MemType _type;
        private readonly MemFlags _flags;
        private readonly object? _value;
        private readonly int _length;
        private readonly Affinity _affinity;

        /// <summary>
        /// Gets the memory cell type
        /// </summary>
        public MemType Type => _type;

        /// <summary>
        /// Gets the memory cell flags
        /// </summary>
        public MemFlags Flags => _flags;

        /// <summary>
        /// Gets the memory cell value
        /// </summary>
        public object? Value => _value;

        /// <summary>
        /// Gets the length of string or blob values
        /// </summary>
        public int Length => _length;

        /// <summary>
        /// Gets the column affinity
        /// </summary>
        public Affinity Affinity => _affinity;

        /// <summary>
        /// Gets whether the value is null
        /// </summary>
        public bool IsNull => _type == MemType.Null;

        /// <summary>
        /// Gets whether the value is numeric
        /// </summary>
        public bool IsNumeric => _type >= MemType.Int8 && _type <= MemType.Double;

        /// <summary>
        /// Gets whether the value is a string
        /// </summary>
        public bool IsString => _type == MemType.String;

        /// <summary>
        /// Gets whether the value is a blob
        /// </summary>
        public bool IsBlob => _type == MemType.Blob;

        /// <summary>
        /// Gets whether the value is a boolean
        /// </summary>
        public bool IsBoolean => _type == MemType.Boolean;

        /// <summary>
        /// Initializes a new memory cell
        /// </summary>
        /// <param name="type">The cell type</param>
        /// <param name="value">The cell value</param>
        /// <param name="flags">The cell flags</param>
        /// <param name="length">The length for string/blob values</param>
        /// <param name="affinity">The column affinity</param>
        public Mem(MemType type, object? value = null, MemFlags flags = MemFlags.None, int length = 0, Affinity affinity = Affinity.None)
        {
            _type = type;
            _value = value;
            _flags = flags;
            _length = length;
            _affinity = affinity;
        }

        /// <summary>
        /// Creates a null memory cell
        /// </summary>
        /// <returns>A null memory cell</returns>
        public static Mem Null => new Mem(MemType.Null, null, MemFlags.Null);

        /// <summary>
        /// Creates an integer memory cell
        /// </summary>
        /// <param name="value">The integer value</param>
        /// <param name="flags">The cell flags</param>
        /// <returns>An integer memory cell</returns>
        public static Mem Int(long value, MemFlags flags = MemFlags.None)
        {
            var type = value >= sbyte.MinValue && value <= sbyte.MaxValue ? MemType.Int8 :
                      value >= short.MinValue && value <= short.MaxValue ? MemType.Int16 :
                      value >= int.MinValue && value <= int.MaxValue ? MemType.Int32 : MemType.Int64;
            return new Mem(type, value, flags | MemFlags.Signed);
        }

        /// <summary>
        /// Creates a double memory cell
        /// </summary>
        /// <param name="value">The double value</param>
        /// <param name="flags">The cell flags</param>
        /// <returns>A double memory cell</returns>
        public static Mem Double(double value, MemFlags flags = MemFlags.None)
        {
            return new Mem(MemType.Double, value, flags);
        }

        /// <summary>
        /// Creates a string memory cell
        /// </summary>
        /// <param name="value">The string value</param>
        /// <param name="flags">The cell flags</param>
        /// <returns>A string memory cell</returns>
        public static Mem String(string value, MemFlags flags = MemFlags.None)
        {
            return new Mem(MemType.String, value, flags, value.Length, Affinity.Text);
        }

        /// <summary>
        /// Creates a blob memory cell
        /// </summary>
        /// <param name="value">The blob value</param>
        /// <param name="flags">The cell flags</param>
        /// <returns>A blob memory cell</returns>
        public static Mem Blob(byte[] value, MemFlags flags = MemFlags.None)
        {
            return new Mem(MemType.Blob, value, flags | MemFlags.Blob, value.Length, Affinity.Blob);
        }

        /// <summary>
        /// Creates a boolean memory cell
        /// </summary>
        /// <param name="value">The boolean value</param>
        /// <param name="flags">The cell flags</param>
        /// <returns>A boolean memory cell</returns>
        public static Mem Bool(bool value, MemFlags flags = MemFlags.None)
        {
            return new Mem(MemType.Boolean, value, flags);
        }

        /// <summary>
        /// Converts the memory cell to an integer
        /// </summary>
        /// <returns>The integer value</returns>
        public long AsInt64()
        {
            return _type switch
            {
                MemType.Null => 0,
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => Convert.ToInt64(_value),
                MemType.Float or MemType.Double => Convert.ToInt64(_value),
                MemType.String => long.TryParse((string)_value!, out var result) ? result : 0,
                MemType.Boolean => ((bool)_value!) ? 1 : 0,
                _ => 0
            };
        }

        /// <summary>
        /// Converts the memory cell to a double
        /// </summary>
        /// <returns>The double value</returns>
        public double AsDouble()
        {
            return _type switch
            {
                MemType.Null => double.NaN,
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => Convert.ToDouble(_value),
                MemType.Float or MemType.Double => Convert.ToDouble(_value),
                MemType.String => double.TryParse((string)_value!, out var result) ? result : double.NaN,
                MemType.Boolean => ((bool)_value!) ? 1.0 : 0.0,
                _ => double.NaN
            };
        }

        /// <summary>
        /// Converts the memory cell to a string
        /// </summary>
        /// <returns>The string value</returns>
        public string AsString()
        {
            return _type switch
            {
                MemType.Null => string.Empty,
                MemType.String => (string)_value!,
                MemType.Blob => Convert.ToBase64String((byte[])_value!),
                _ => _value?.ToString() ?? string.Empty
            };
        }

        /// <summary>
        /// Equality comparison
        /// </summary>
        public bool Equals(Mem other)
        {
            if (_type != other._type || _flags != other._flags || _affinity != other._affinity)
                return false;

            return _type switch
            {
                MemType.String => string.Equals((string)_value, (string)other._value, StringComparison.Ordinal),
                MemType.Blob => ((byte[])_value!).SequenceEqual((byte[])other._value!),
                _ => Equals(_value, other._value)
            };
        }

        /// <summary>
        /// Equality comparison with object
        /// </summary>
        public override bool Equals(object? obj) => obj is Mem other && Equals(other);

        /// <summary>
        /// Gets the hash code
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_type);
            hash.Add(_flags);
            hash.Add(_affinity);
            
            hash.Add(_type switch
            {
                MemType.String => _value?.GetHashCode(StringComparison.Ordinal) ?? 0,
                MemType.Blob => ((byte[])_value!).Length, // Hash length for performance
                _ => _value?.GetHashCode() ?? 0
            });

            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return _type switch
            {
                MemType.Null => "NULL",
                MemType.String => $"\"{_value}\"",
                MemType.Blob => $"x'{Convert.ToHexString((byte[])_value!)}'",
                MemType.Boolean => ((bool)_value!).ToString().ToUpperInvariant(),
                _ => _value?.ToString() ?? "NULL"
            };
        }

        /// <summary>
        /// Equality operator
        /// </summary>
        public static bool operator ==(Mem left, Mem right) => left.Equals(right);

        /// <summary>
        /// Inequality operator
        /// </summary>
        public static bool operator !=(Mem left, Mem right) => !left.Equals(right);
    }

    /// <summary>
    /// Helper methods for VDBE operations
    /// </summary>
    public static class VdbeHelper
    {
        /// <summary>
        /// Gets the opcode name for debugging
        /// </summary>
        /// <param name="opcode">The opcode</param>
        /// <returns>The opcode name</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static string GetOpCodeName(OpCode opcode) => opcode.ToString();

        /// <summary>
        /// Determines if an opcode affects flow control
        /// </summary>
        /// <param name="opcode">The opcode</param>
        /// <returns>True if the opcode affects flow control</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool IsFlowControl(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.Goto or OpCode.GotoIfTrue or OpCode.GotoIfFalse or OpCode.GotoIfNotNull or OpCode.GotoIfNull or OpCode.Yield or OpCode.Halt or OpCode.HaltIfNull or OpCode.Rewind or OpCode.Last or OpCode.Next or OpCode.Prev or OpCode.SorterNext or OpCode.SorterPrev or OpCode.VNext => true,
                _ => false
            };
        }

        /// <summary>
        /// Determines if an opcode opens a cursor
        /// </summary>
        /// <param name="opcode">The opcode</param>
        /// <returns>True if the opcode opens a cursor</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool IsCursorOpen(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.OpenRead or OpCode.OpenWrite or OpCode.OpenAutoindex or OpCode.OpenEphemeral or OpCode.SorterOpen or OpCode.OpenPseudo or OpCode.VOpen => true,
                _ => false
            };
        }

        /// <summary>
        /// Determines if an opcode closes a cursor
        /// </summary>
        /// <param name="opcode">The opcode</param>
        /// <returns>True if the opcode closes a cursor</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool IsCursorClose(OpCode opcode)
        {
            return opcode == OpCode.Close || opcode == OpCode.VClose;
        }

        /// <summary>
        /// Determines if an opcode accesses the database
        /// </summary>
        /// <param name="opcode">The opcode</param>
        /// <returns>True if the opcode accesses the database</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool IsDatabaseAccess(OpCode opcode)
        {
            return IsReadOpcode(opcode) || IsWriteOpcode(opcode) || IsCursorOpen(opcode) || IsCursorClose(opcode);
        }

        /// <summary>
        /// Determines if an opcode is a read operation
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private static bool IsReadOpcode(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.OpenRead or OpCode.Key or OpCode.RowKey or OpCode.RowData or OpCode.Rowid or OpCode.Last or OpCode.Rewind or OpCode.Prev or OpCode.Next or OpCode.SorterNext or OpCode.SorterPrev or OpCode.IdxRowid or OpCode.IdxLE or OpCode.IdxGT or OpCode.IdxLT or OpCode.IdxGE or OpCode.VColumn or OpCode.VNext or OpCode.ReadCookie or OpCode.Pagecount => true,
                _ => false
            };
        }

        /// <summary>
        /// Determines if an opcode is a write operation
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private static bool IsWriteOpcode(OpCode opcode)
        {
            return opcode switch
            {
                OpCode.Insert or OpCode.InsertInt or OpCode.Delete or OpCode.IdxInsert or OpCode.IdxDelete or OpCode.CreateIndex or OpCode.CreateTable or OpCode.DropTable or OpCode.DropIndex or OpCode.DropTrigger or OpCode.VCreate or OpCode.VDestroy or OpCode.VRename or OpCode.SetCookie or OpCode.MaxPgcnt => true,
                _ => false
            };
        }
    }
}