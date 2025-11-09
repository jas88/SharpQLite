using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Represents the SQLite Virtual Database Engine (VDBE) virtual machine.
    /// This is the managed equivalent of SQLite's Vdbe structure, providing a safe
    /// implementation of the virtual machine using modern C# patterns.
    /// </summary>
    public sealed class Vdbe : IDisposable
    {
        private readonly List<VdbeOp> _program;
        private readonly Dictionary<int, Mem> _registers;
        private readonly List<VdbeCursor> _cursors;
        private readonly List<VdbeFrame> _frames;
        private readonly ReaderWriterLockSlim _executionLock;
        private bool _disposed;

        // Execution state
        private int _programCounter;
        private VdbeFlags _flags;
        private Exception? _lastError;
        private int _errorAddress;

        // Database interface
        private readonly Action<Vdbe> _stepCallback;
        private readonly Func<Vdbe, bool> _interruptCallback;

        /// <summary>
        /// Gets the VDBE program (list of operations)
        /// </summary>
        public IReadOnlyList<VdbeOp> Program => _program.AsReadOnly();

        /// <summary>
        /// Gets the current program counter
        /// </summary>
        public int ProgramCounter => _programCounter;

        /// <summary>
        /// Gets the number of registers
        /// </summary>
        public int RegisterCount => _registers.Count;

        /// <summary>
        /// Gets the number of cursors
        /// </summary>
        public int CursorCount => _cursors.Count;

        /// <summary>
        /// Gets the number of active frames
        /// </summary>
        public int FrameCount => _frames.Count;

        /// <summary>
        /// Gets the VDBE flags
        /// </summary>
        public VdbeFlags Flags => _flags;

        /// <summary>
        /// Gets whether execution has been interrupted
        /// </summary>
        public bool IsInterrupted => (_flags & VdbeFlags.Interrupted) != 0;

        /// <summary>
        /// Gets whether execution has failed
        /// </summary>
        public bool HasFailed => (_flags & VdbeFlags.Failed) != 0;

        /// <summary>
        /// Gets whether execution is in progress
        /// </summary>
        public bool IsExecuting => (_flags & VdbeFlags.InVdbeMethod) != 0;

        /// <summary>
        /// Gets whether the VDBE is finalized
        /// </summary>
        public bool IsFinalized => (_flags & VdbeFlags.Finalized) != 0;

        /// <summary>
        /// Gets the last error
        /// </summary>
        public Exception? LastError => _lastError;

        /// <summary>
        /// Gets the address where the error occurred
        /// </summary>
        public int ErrorAddress => _errorAddress;

        /// <summary>
        /// Gets whether execution has halted
        /// </summary>
        public bool IsHalted => _programCounter >= _program.Count || HasFailed || IsInterrupted;

        /// <summary>
        /// Initializes a new VDBE instance
        /// </summary>
        /// <param name="stepCallback">Optional callback for each step</param>
        /// <param name="interruptCallback">Optional callback for checking interrupts</param>
        public Vdbe(Action<Vdbe>? stepCallback = null, Func<Vdbe, bool>? interruptCallback = null)
        {
            _program = new List<VdbeOp>();
            _registers = new Dictionary<int, Mem>();
            _cursors = new List<VdbeCursor>();
            _frames = new List<VdbeFrame>();
            _executionLock = new ReaderWriterLockSlim();

            _programCounter = 0;
            _flags = VdbeFlags.None;
            _stepCallback = stepCallback ?? throw new ArgumentNullException(nameof(stepCallback));
            _interruptCallback = interruptCallback ?? (_ => false);
        }

        /// <summary>
        /// Adds an operation to the program
        /// </summary>
        /// <param name="operation">The operation to add</param>
        /// <returns>The address of the operation</returns>
        public int AddOperation(VdbeOp operation)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                var address = _program.Count;
                _program.Add(operation);
                return address;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Adds multiple operations to the program
        /// </summary>
        /// <param name="operations">The operations to add</param>
        /// <returns>The starting address of the first operation</returns>
        public int AddOperations(IEnumerable<VdbeOp> operations)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                var address = _program.Count;
                _program.AddRange(operations);
                return address;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Allocates a register
        /// </summary>
        /// <param name="initialValue">The initial value for the register</param>
        /// <returns>The register number</returns>
        public int AllocateRegister(Mem initialValue = default)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                var register = _registers.Count;
                _registers[register] = initialValue == default ? Mem.Null : initialValue;
                return register;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Allocates multiple registers
        /// </summary>
        /// <param name="count">The number of registers to allocate</param>
        /// <param name="initialValue">The initial value for each register</param>
        /// <returns>The starting register number</returns>
        public int AllocateRegisters(int count, Mem initialValue = default)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));

            _executionLock.EnterWriteLock();
            try
            {
                var startRegister = _registers.Count;
                for (int i = 0; i < count; i++)
                {
                    _registers[startRegister + i] = initialValue == default ? Mem.Null : initialValue;
                }
                return startRegister;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets a register value
        /// </summary>
        /// <param name="register">The register number</param>
        /// <returns>The register value</returns>
        public Mem GetRegister(int register)
        {
            ThrowIfDisposed();

            _executionLock.EnterReadLock();
            try
            {
                return _registers.TryGetValue(register, out var value) ? value : Mem.Null;
            }
            finally
            {
                _executionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Sets a register value
        /// </summary>
        /// <param name="register">The register number</param>
        /// <param name="value">The value to set</param>
        public void SetRegister(int register, Mem value)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                _registers[register] = value;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Allocates a cursor
        /// </summary>
        /// <param name="cursorType">The cursor type</param>
        /// <param name="rootPage">The root page for table/index cursors</param>
        /// <returns>The cursor number</returns>
        public int AllocateCursor(CursorType cursorType = CursorType.Table, Pgno rootPage = default)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                var cursor = new VdbeCursor(_cursors.Count, cursorType, rootPage);
                _cursors.Add(cursor);
                return cursor.CursorNumber;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets a cursor
        /// </summary>
        /// <param name="cursorNumber">The cursor number</param>
        /// <returns>The cursor</returns>
        public VdbeCursor GetCursor(int cursorNumber)
        {
            ThrowIfDisposed();

            _executionLock.EnterReadLock();
            try
            {
                return cursorNumber >= 0 && cursorNumber < _cursors.Count 
                    ? _cursors[cursorNumber] 
                    : VdbeCursor.Invalid;
            }
            finally
            {
                _executionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Pushes a new frame onto the stack
        /// </summary>
        /// <param name="returnAddress">The return address</param>
        /// <param name="programCounter">The program counter</param>
        /// <returns>The new frame</returns>
        public VdbeFrame PushFrame(int returnAddress, int programCounter)
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                var frame = new VdbeFrame(_frames.Count, returnAddress, programCounter, _registers, _cursors);
                _frames.Add(frame);
                return frame;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Pops the current frame from the stack
        /// </summary>
        /// <returns>The popped frame, or null if no frame was popped</returns>
        public VdbeFrame? PopFrame()
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                if (_frames.Count == 0) return null;

                var frame = _frames[^1];
                _frames.RemoveAt(_frames.Count - 1);
                return frame;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Resets the VDBE for re-execution
        /// </summary>
        public void Reset()
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                _programCounter = 0;
                _flags &= ~(VdbeFlags.Failed | VdbeFlags.Interrupted | VdbeFlags.Finalized);
                _lastError = null;
                _errorAddress = -1;

                // Clear registers
                foreach (var key in _registers.Keys.ToList())
                {
                    _registers[key] = Mem.Null;
                }

                // Reset cursors
                for (int i = 0; i < _cursors.Count; i++)
                {
                    _cursors[i] = _cursors[i].Reset();
                }

                // Clear frames
                _frames.Clear();
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Steps the virtual machine forward by one operation
        /// </summary>
        /// <returns>True if execution should continue, false if halted</returns>
        public async Task<bool> StepAsync()
        {
            ThrowIfDisposed();
            ThrowIfFinalized();

            _executionLock.EnterWriteLock();
            try
            {
                if (IsHalted) return false;

                _flags |= VdbeFlags.InVdbeMethod;

                try
                {
                    // Check for interrupt
                    if (_interruptCallback(this))
                    {
                        _flags |= VdbeFlags.Interrupted;
                        return false;
                    }

                    if (_programCounter >= _program.Count)
                    {
                        // End of program
                        return false;
                    }

                    var op = _program[_programCounter];
                    
                    // Execute the operation
                    await ExecuteOperationAsync(op);

                    // Call step callback
                    _stepCallback(this);

                    // Move to next operation (unless it was a jump)
                    if (!VdbeHelper.IsFlowControl(op.Opcode))
                    {
                        _programCounter++;
                    }

                    return !IsHalted;
                }
                catch (Exception ex)
                {
                    _lastError = ex;
                    _errorAddress = _programCounter;
                    _flags |= VdbeFlags.Failed;
                    return false;
                }
                finally
                {
                    _flags &= ~VdbeFlags.InVdbeMethod;
                }
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Executes the program to completion
        /// </summary>
        /// <returns>True if execution completed successfully</returns>
        public async Task<bool> ExecuteAsync()
        {
            Reset();
            
            while (await StepAsync())
            {
                // Continue execution
            }

            return !HasFailed && !IsInterrupted;
        }

        /// <summary>
        /// Halts execution
        /// </summary>
        /// <param name="reason">The halt reason</param>
        /// <param name="error">Optional error</param>
        public void Halt(string reason = "Execution halted", Exception? error = null)
        {
            ThrowIfDisposed();

            _executionLock.EnterWriteLock();
            try
            {
                _flags |= VdbeFlags.Failed;
                _lastError = error ?? new InvalidOperationException(reason);
                _errorAddress = _programCounter;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Interrupts execution
        /// </summary>
        public void Interrupt()
        {
            ThrowIfDisposed();

            _flags |= VdbeFlags.Interrupted;
        }

        /// <summary>
        /// Finalizes the VDBE
        /// </summary>
        public void Finalize()
        {
            ThrowIfDisposed();

            _executionLock.EnterWriteLock();
            try
            {
                _flags |= VdbeFlags.Finalized;
                
                // Clean up resources
                _registers.Clear();
                _cursors.Clear();
                _frames.Clear();
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Gets the current operation
        /// </summary>
        /// <returns>The current operation, or null if none</returns>
        public VdbeOp? GetCurrentOperation()
        {
            ThrowIfDisposed();

            _executionLock.EnterReadLock();
            try
            {
                return _programCounter >= 0 && _programCounter < _program.Count 
                    ? _program[_programCounter] 
                    : null;
            }
            finally
            {
                _executionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets statistics about the VDBE
        /// </summary>
        /// <returns>VDBE statistics</returns>
        public VdbeStatistics GetStatistics()
        {
            ThrowIfDisposed();

            _executionLock.EnterReadLock();
            try
            {
                return new VdbeStatistics
                {
                    ProgramSize = _program.Count,
                    RegisterCount = _registers.Count,
                    CursorCount = _cursors.Count,
                    FrameCount = _frames.Count,
                    ProgramCounter = _programCounter,
                    Flags = _flags,
                    HasError = HasFailed,
                    IsHalted = IsHalted,
                    ErrorAddress = _errorAddress,
                    OperationTypes = GetOperationTypeCounts()
                };
            }
            finally
            {
                _executionLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Executes a single VDBE operation
        /// </summary>
        private async Task ExecuteOperationAsync(VdbeOp op)
        {
            // This is a simplified execution engine - in a full implementation,
            // each opcode would have its own execution logic
            
            switch (op.Opcode)
            {
                case OpCode.Halt:
                    _flags |= VdbeFlags.Failed;
                    break;

                case OpCode.HaltIfNull:
                    var mem = GetRegister(op.P1);
                    if (mem.IsNull)
                    {
                        _flags |= VdbeFlags.Failed;
                    }
                    break;

                case OpCode.Goto:
                    _programCounter = op.P2;
                    break;

                case OpCode.GotoIfTrue:
                    var condition = GetRegister(op.P1);
                    if (!condition.IsNull && condition.AsInt64() != 0)
                    {
                        _programCounter = op.P2;
                    }
                    else
                    {
                        _programCounter++;
                    }
                    break;

                case OpCode.GotoIfFalse:
                    var conditionFalse = GetRegister(op.P1);
                    if (conditionFalse.IsNull || conditionFalse.AsInt64() == 0)
                    {
                        _programCounter = op.P2;
                    }
                    else
                    {
                        _programCounter++;
                    }
                    break;

                case OpCode.Integer:
                    SetRegister(op.P2, Mem.Int(op.P1));
                    _programCounter++;
                    break;

                case OpCode.String:
                    if (op.P4 is string str)
                    {
                        SetRegister(op.P2, Mem.String(str));
                    }
                    _programCounter++;
                    break;

                case OpCode.Null:
                    SetRegister(op.P2, Mem.Null);
                    _programCounter++;
                    break;

                case OpCode.Copy:
                    var source = GetRegister(op.P1);
                    SetRegister(op.P2, source);
                    _programCounter++;
                    break;

                case OpCode.Move:
                    var sourceMove = GetRegister(op.P1);
                    SetRegister(op.P2, sourceMove);
                    SetRegister(op.P1, Mem.Null);
                    _programCounter++;
                    break;

                case OpCode.Add:
                    var left = GetRegister(op.P1);
                    var right = GetRegister(op.P2);
                    var result = ExecuteAdd(left, right);
                    SetRegister(op.P3, result);
                    _programCounter++;
                    break;

                case OpCode.Subtract:
                    var leftSub = GetRegister(op.P1);
                    var rightSub = GetRegister(op.P2);
                    var resultSub = ExecuteSubtract(leftSub, rightSub);
                    SetRegister(op.P3, resultSub);
                    _programCounter++;
                    break;

                case OpCode.Noop:
                    _programCounter++;
                    break;

                default:
                    // For unimplemented opcodes, just advance
                    _programCounter++;
                    break;
            }
        }

        /// <summary>
        /// Executes addition operation
        /// </summary>
        private static Mem ExecuteAdd(Mem left, Mem right)
        {
            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();
                return Mem.Double(leftVal + rightVal);
            }

            // For simplicity, convert to strings and concatenate
            var leftStr = left.AsString();
            var rightStr = right.AsString();
            return Mem.String(leftStr + rightStr);
        }

        /// <summary>
        /// Executes subtraction operation
        /// </summary>
        private static Mem ExecuteSubtract(Mem left, Mem right)
        {
            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();
                return Mem.Double(leftVal - rightVal);
            }

            // For non-numeric types, return null
            return Mem.Null;
        }

        /// <summary>
        /// Gets counts of operation types in the program
        /// </summary>
        private Dictionary<OpCode, int> GetOperationTypeCounts()
        {
            var counts = new Dictionary<OpCode, int>();
            
            foreach (var op in _program)
            {
                if (counts.ContainsKey(op.Opcode))
                    counts[op.Opcode]++;
                else
                    counts[op.Opcode] = 1;
            }

            return counts;
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(Vdbe));
        }

        /// <summary>
        /// Throws if the VDBE is finalized
        /// </summary>
        private void ThrowIfFinalized()
        {
            if (IsFinalized)
                throw new InvalidOperationException("VDBE has been finalized");
        }

        /// <summary>
        /// Disposes the VDBE
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Finalize();
            _executionLock?.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// VDBE execution statistics
    /// </summary>
    public sealed class VdbeStatistics
    {
        /// <summary>
        /// Gets the program size
        /// </summary>
        public int ProgramSize { get; init; }

        /// <summary>
        /// Gets the register count
        /// </summary>
        public int RegisterCount { get; init; }

        /// <summary>
        /// Gets the cursor count
        /// </summary>
        public int CursorCount { get; init; }

        /// <summary>
        /// Gets the frame count
        /// </summary>
        public int FrameCount { get; init; }

        /// <summary>
        /// Gets the current program counter
        /// </summary>
        public int ProgramCounter { get; init; }

        /// <summary>
        /// Gets the VDBE flags
        /// </summary>
        public VdbeFlags Flags { get; init; }

        /// <summary>
        /// Gets whether there is an error
        /// </summary>
        public bool HasError { get; init; }

        /// <summary>
        /// Gets whether execution is halted
        /// </summary>
        public bool IsHalted { get; init; }

        /// <summary>
        /// Gets the error address
        /// </summary>
        public int ErrorAddress { get; init; }

        /// <summary>
        /// Gets the operation type counts
        /// </summary>
        public Dictionary<OpCode, int> OperationTypes { get; init; } = new();

        /// <summary>
        /// Gets the execution progress as a percentage
        /// </summary>
        public double ProgressPercentage => ProgramSize > 0 ? (ProgramCounter * 100.0 / ProgramSize) : 0.0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"VDBE Stats: {ProgramCounter}/{ProgramSize} ops executed, {RegisterCount} registers, {CursorCount} cursors, {(HasError ? "ERROR" : IsHalted ? "HALTED" : "RUNNING")}";
        }
    }
}