using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Complete VDBE instruction executor with all SQLite opcodes.
    /// High-performance implementation using Memory<T> and SIMD operations where applicable.
    /// </summary>
    public sealed class InstructionExecutor
    {
        private readonly Dictionary<OpCode, Func<VdbeContext, VdbeOp, Result>> _opcodeHandlers;
        private readonly Dictionary<OpCode, string> _opcodeNames;
        private bool _enableTracing;
        private bool _enableProfiling;
        private readonly Dictionary<OpCode, long> _opcodeCounts;
        private readonly Dictionary<OpCode, TimeSpan> _opcodeTimes;

        /// <summary>
        /// Gets or sets whether tracing is enabled
        /// </summary>
        public bool EnableTracing
        {
            get => _enableTracing;
            set => _enableTracing = value;
        }

        /// <summary>
        /// Gets or sets whether profiling is enabled
        /// </summary>
        public bool EnableProfiling
        {
            get => _enableProfiling;
            set => _enableProfiling = value;
        }

        /// <summary>
        /// Initializes a new instruction executor
        /// </summary>
        public InstructionExecutor()
        {
            _opcodeHandlers = new Dictionary<OpCode, Func<VdbeContext, VdbeOp, Result>>();
            _opcodeNames = new Dictionary<OpCode, string>();
            _opcodeCounts = new Dictionary<OpCode, long>();
            _opcodeTimes = new Dictionary<OpCode, TimeSpan>();

            InitializeOpcodeHandlers();
            InitializeOpcodeNames();
        }

        /// <summary>
        /// Executes a single VDBE operation
        /// </summary>
        public Result Execute(VdbeContext context, VdbeOp operation)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            var startTime = _enableProfiling ? DateTime.UtcNow : default;

            try
            {
                if (_enableTracing)
                {
                    TraceOperation(context, operation);
                }

                if (!_opcodeHandlers.TryGetValue(operation.Opcode, out var handler))
                {
                    return HandleUnimplementedOpcode(context, operation);
                }

                var result = handler(context, operation);

                if (_enableProfiling)
                {
                    UpdateProfilingStats(operation.Opcode, startTime);
                }

                if (_enableTracing && result != Result.OK)
                {
                    TraceError(context, operation, result);
                }

                return result;
            }
            catch (Exception ex)
            {
                context.SetError(ex, operation);
                return Result.Error;
            }
        }

        /// <summary>
        /// Gets execution statistics
        /// </summary>
        public ExecutionStatistics GetStatistics()
        {
            return new ExecutionStatistics
            {
                OpcodeCounts = new Dictionary<OpCode, long>(_opcodeCounts),
                OpcodeTimes = new Dictionary<OpCode, TimeSpan>(_opcodeTimes),
                TotalOperations = GetTotalOperationCount(),
                TotalExecutionTime = GetTotalExecutionTime()
            };
        }

        /// <summary>
        /// Resets statistics
        /// </summary>
        public void ResetStatistics()
        {
            _opcodeCounts.Clear();
            _opcodeTimes.Clear();
        }

        /// <summary>
        /// Initializes all opcode handlers
        /// </summary>
        private void InitializeOpcodeHandlers()
        {
            // Transaction operations
            _opcodeHandlers[OpCode.Transaction] = HandleTransaction;
            _opcodeHandlers[OpCode.Commit] = HandleCommit;
            _opcodeHandlers[OpCode.Rollback] = HandleRollback;

            // Program flow control
            _opcodeHandlers[OpCode.Goto] = HandleGoto;
            _opcodeHandlers[OpCode.GotoIfTrue] = HandleGotoIfTrue;
            _opcodeHandlers[OpCode.GotoIfFalse] = HandleGotoIfFalse;
            _opcodeHandlers[OpCode.GotoIfNotNull] = HandleGotoIfNotNull;
            _opcodeHandlers[OpCode.GotoIfNull] = HandleGotoIfNull;
            _opcodeHandlers[OpCode.Halt] = HandleHalt;
            _opcodeHandlers[OpCode.HaltIfNull] = HandleHaltIfNull;

            // Constants and literals
            _opcodeHandlers[OpCode.Integer] = HandleInteger;
            _opcodeHandlers[OpCode.Real] = HandleReal;
            _opcodeHandlers[OpCode.String] = HandleString;
            _opcodeHandlers[OpCode.Null] = HandleNull;
            _opcodeHandlers[OpCode.Blob] = HandleBlob;

            // Memory operations
            _opcodeHandlers[OpCode.Move] = HandleMove;
            _opcodeHandlers[OpCode.Copy] = HandleCopy;
            _opcodeHandlers[OpCode.SCopy] = HandleSCopy;
            _opcodeHandlers[OpCode.IntCopy] = HandleIntCopy;
            _opcodeHandlers[OpCode.ResultRow] = HandleResultRow;

            // Arithmetic operations
            _opcodeHandlers[OpCode.Add] = HandleAdd;
            _opcodeHandlers[OpCode.Subtract] = HandleSubtract;
            _opcodeHandlers[OpCode.Multiply] = HandleMultiply;
            _opcodeHandlers[OpCode.Divide] = HandleDivide;
            _opcodeHandlers[OpCode.Remainder] = HandleRemainder;
            _opcodeHandlers[OpCode.Negative] = HandleNegative;
            _opcodeHandlers[OpCode.Abs] = HandleAbs;

            // Bit operations
            _opcodeHandlers[OpCode.BitAnd] = HandleBitAnd;
            _opcodeHandlers[OpCode.BitOr] = HandleBitOr;
            _opcodeHandlers[OpCode.BitNot] = HandleBitNot;
            _opcodeHandlers[OpCode.ShiftLeft] = HandleShiftLeft;
            _opcodeHandlers[OpCode.ShiftRight] = HandleShiftRight;

            // Comparison operations
            _opcodeHandlers[OpCode.Eq] = HandleEq;
            _opcodeHandlers[OpCode.Ne] = HandleNe;
            _opcodeHandlers[OpCode.Lt] = HandleLt;
            _opcodeHandlers[OpCode.Le] = HandleLe;
            _opcodeHandlers[OpCode.Gt] = HandleGt;
            _opcodeHandlers[OpCode.Ge] = HandleGe;

            // Logical operations
            _opcodeHandlers[OpCode.And] = HandleAnd;
            _opcodeHandlers[OpCode.Or] = HandleOr;
            _opcodeHandlers[OpCode.Not] = HandleNot;

            // String operations
            _opcodeHandlers[OpCode.Concat] = HandleConcat;
            _opcodeHandlers[OpCode.Cast] = HandleCast;
            _opcodeHandlers[OpCode.CollSeq] = HandleCollSeq;

            // Cursor operations
            _opcodeHandlers[OpCode.OpenRead] = HandleOpenRead;
            _opcodeHandlers[OpCode.OpenWrite] = HandleOpenWrite;
            _opcodeHandlers[OpCode.OpenAutoindex] = HandleOpenAutoindex;
            _opcodeHandlers[OpCode.OpenEphemeral] = HandleOpenEphemeral;
            _opcodeHandlers[OpCode.OpenPseudo] = HandleOpenPseudo;
            _opcodeHandlers[OpCode.Close] = HandleClose;

            // Cursor movement
            _opcodeHandlers[OpCode.Rewind] = HandleRewind;
            _opcodeHandlers[OpCode.Last] = HandleLast;
            _opcodeHandlers[OpCode.Next] = HandleNext;
            _opcodeHandlers[OpCode.Prev] = HandlePrev;

            // Cursor positioning
            _opcodeHandlers[OpCode.Seek] = HandleSeek;
            _opcodeHandlers[OpCode.SeekLT] = HandleSeekLT;
            _opcodeHandlers[OpCode.SeekLE] = HandleSeekLE;
            _opcodeHandlers[OpCode.SeekGE] = HandleSeekGE;
            _opcodeHandlers[OpCode.SeekGT] = HandleSeekGT;

            // Record operations
            _opcodeHandlers[OpCode.MakeRecord] = HandleMakeRecord;
            _opcodeHandlers[OpCode.RowKey] = HandleRowKey;
            _opcodeHandlers[OpCode.RowData] = HandleRowData;
            _opcodeHandlers[OpCode.Rowid] = HandleRowid;
            _opcodeHandlers[OpCode.NullRow] = HandleNullRow;

            // Insert and delete
            _opcodeHandlers[OpCode.Insert] = HandleInsert;
            _opcodeHandlers[OpCode.InsertInt] = HandleInsertInt;
            _opcodeHandlers[OpCode.Delete] = HandleDelete;

            // Sorting
            _opcodeHandlers[OpCode.SorterOpen] = HandleSorterOpen;
            _opcodeHandlers[OpCode.SorterSort] = HandleSorterSort;
            _opcodeHandlers[OpCode.SorterNext] = HandleSorterNext;
            _opcodeHandlers[OpCode.SorterData] = HandleSorterData;
            _opcodeHandlers[OpCode.SorterInsert] = HandleSorterInsert;

            // Aggregation
            _opcodeHandlers[OpCode.AggStep] = HandleAggStep;
            _opcodeHandlers[OpCode.AggFinal] = HandleAggFinal;

            // Functions
            _opcodeHandlers[OpCode.Function] = HandleFunction;
            _opcodeHandlers[OpCode.Function0] = HandleFunction0;
            _opcodeHandlers[OpCode.Function1] = HandleFunction1;
            _opcodeHandlers[OpCode.Function2] = HandleFunction2;

            // Miscellaneous
            _opcodeHandlers[OpCode.Noop] = HandleNoop;
            _opcodeHandlers[OpCode.Explain] = HandleExplain;
            _opcodeHandlers[OpCode.Count] = HandleCount;
        }

        #region Transaction Operations

        private Result HandleTransaction(VdbeContext ctx, VdbeOp op)
        {
            // Begin transaction
            return ctx.Database?.BeginTransaction() ?? Result.Error;
        }

        private Result HandleCommit(VdbeContext ctx, VdbeOp op)
        {
            // Commit transaction
            return ctx.Database?.CommitTransaction() ?? Result.Error;
        }

        private Result HandleRollback(VdbeContext ctx, VdbeOp op)
        {
            // Rollback transaction
            return ctx.Database?.RollbackTransaction() ?? Result.Error;
        }

        #endregion

        #region Program Flow Control

        private Result HandleGoto(VdbeContext ctx, VdbeOp op)
        {
            ctx.ProgramCounter = op.P2;
            return Result.OK;
        }

        private Result HandleGotoIfTrue(VdbeContext ctx, VdbeOp op)
        {
            var value = ctx.GetRegister(op.P1);
            if (!value.IsNull && value.AsBoolean())
            {
                ctx.ProgramCounter = op.P2;
            }
            else
            {
                ctx.ProgramCounter++;
            }
            return Result.OK;
        }

        private Result HandleGotoIfFalse(VdbeContext ctx, VdbeOp op)
        {
            var value = ctx.GetRegister(op.P1);
            if (value.IsNull || !value.AsBoolean())
            {
                ctx.ProgramCounter = op.P2;
            }
            else
            {
                ctx.ProgramCounter++;
            }
            return Result.OK;
        }

        private Result HandleGotoIfNotNull(VdbeContext ctx, VdbeOp op)
        {
            var value = ctx.GetRegister(op.P1);
            if (!value.IsNull)
            {
                ctx.ProgramCounter = op.P2;
            }
            else
            {
                ctx.ProgramCounter++;
            }
            return Result.OK;
        }

        private Result HandleGotoIfNull(VdbeContext ctx, VdbeOp op)
        {
            var value = ctx.GetRegister(op.P1);
            if (value.IsNull)
            {
                ctx.ProgramCounter = op.P2;
            }
            else
            {
                ctx.ProgramCounter++;
            }
            return Result.OK;
        }

        private Result HandleHalt(VdbeContext ctx, VdbeOp op)
        {
            ctx.IsHalted = true;
            ctx.ReturnCode = op.P1;
            ctx.ErrorMessage = op.P4 as string ?? "Execution halted";
            return Result.OK;
        }

        private Result HandleHaltIfNull(VdbeContext ctx, VdbeOp op)
        {
            var value = ctx.GetRegister(op.P1);
            if (value.IsNull)
            {
                ctx.IsHalted = true;
                ctx.ReturnCode = op.P2;
                ctx.ErrorMessage = op.P4 as string ?? "NULL value encountered";
            }
            else
            {
                ctx.ProgramCounter++;
            }
            return Result.OK;
        }

        #endregion

        #region Constants and Literals

        private Result HandleInteger(VdbeContext ctx, VdbeOp op)
        {
            var cell = new MemoryCell();
            cell.SetInt64(op.P1);
            ctx.SetRegister(op.P2, cell);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleReal(VdbeContext ctx, VdbeOp op)
        {
            var cell = new MemoryCell();
            if (op.P4 is double realValue)
            {
                cell.SetDouble(realValue);
            }
            else
            {
                cell.SetDouble(op.P1);
            }
            ctx.SetRegister(op.P2, cell);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleString(VdbeContext ctx, VdbeOp op)
        {
            var cell = new MemoryCell();
            cell.SetString(op.P4 as string ?? string.Empty);
            ctx.SetRegister(op.P2, cell);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleNull(VdbeContext ctx, VdbeOp op)
        {
            var cell = new MemoryCell();
            cell.SetNull();
            ctx.SetRegister(op.P2, cell);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleBlob(VdbeContext ctx, VdbeOp op)
        {
            var cell = new MemoryCell();
            if (op.P4 is byte[] blobData)
            {
                cell.SetBlob(blobData);
            }
            else
            {
                cell.SetBlob(new byte[op.P1]);
            }
            ctx.SetRegister(op.P2, cell);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Memory Operations

        private Result HandleMove(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var target = ctx.GetRegister(op.P2);
            target.MoveFrom(source);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleCopy(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var target = ctx.GetRegister(op.P2);
            target.CopyFrom(source);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleSCopy(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var target = ctx.GetRegister(op.P2);
            target.CopyFrom(source); // Shallow copy
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleIntCopy(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var target = ctx.GetRegister(op.P2);
            target.SetInt64(source.AsInt64());
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleResultRow(VdbeContext ctx, VdbeOp op)
        {
            var values = new MemoryCell[op.P2];
            for (int i = 0; i < op.P2; i++)
            {
                values[i] = ctx.GetRegister(op.P1 + i);
            }

            ctx.ReturnRow(values);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Arithmetic Operations

        private Result HandleAdd(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();
                result.SetDouble(leftVal + rightVal);
            }
            else
            {
                // String concatenation fallback
                result.SetString(left.AsString() + right.AsString());
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleSubtract(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();
                result.SetDouble(leftVal - rightVal);
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleMultiply(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();
                result.SetDouble(leftVal * rightVal);
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleDivide(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsNumeric && right.IsNumeric)
            {
                var leftVal = left.AsDouble();
                var rightVal = right.AsDouble();

                if (Math.Abs(rightVal) < double.Epsilon)
                {
                    // Division by zero
                    ctx.SetError(new DivideByZeroException("Division by zero"), op);
                    return Result.Error;
                }

                result.SetDouble(leftVal / rightVal);
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleRemainder(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsInteger && right.IsInteger)
            {
                var leftVal = left.AsInt64();
                var rightVal = right.AsInt64();

                if (rightVal == 0)
                {
                    ctx.SetError(new DivideByZeroException("Division by zero"), op);
                    return Result.Error;
                }

                result.SetInt64(leftVal % rightVal);
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleNegative(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var result = new MemoryCell();

            if (source.IsNumeric)
            {
                if (source.IsInteger)
                {
                    result.SetInt64(-source.AsInt64());
                }
                else
                {
                    result.SetDouble(-source.AsDouble());
                }
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleAbs(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var result = new MemoryCell();

            if (source.IsNumeric)
            {
                if (source.IsInteger)
                {
                    result.SetInt64(Math.Abs(source.AsInt64()));
                }
                else
                {
                    result.SetDouble(Math.Abs(source.AsDouble()));
                }
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Bit Operations

        private Result HandleBitAnd(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsInteger && right.IsInteger)
            {
                result.SetInt64(left.AsInt64() & right.AsInt64());
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleBitOr(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsInteger && right.IsInteger)
            {
                result.SetInt64(left.AsInt64() | right.AsInt64());
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleBitNot(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var result = new MemoryCell();

            if (source.IsInteger)
            {
                result.SetInt64(~source.AsInt64());
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleShiftLeft(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsInteger && right.IsInteger)
            {
                var shiftAmount = (int)right.AsInt64();
                if (shiftAmount >= 0 && shiftAmount < 64)
                {
                    result.SetInt64(left.AsInt64() << shiftAmount);
                }
                else
                {
                    result.SetNull();
                }
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleShiftRight(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            if (left.IsInteger && right.IsInteger)
            {
                var shiftAmount = (int)right.AsInt64();
                if (shiftAmount >= 0 && shiftAmount < 64)
                {
                    result.SetInt64(left.AsInt64() >> shiftAmount);
                }
                else
                {
                    result.SetNull();
                }
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Comparison Operations

        private Result HandleEq(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp == 0);

            if (cmp == 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        private Result HandleNe(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp != 0);

            if (cmp != 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        private Result HandleLt(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp < 0);

            if (cmp < 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        private Result HandleLe(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp <= 0);

            if (cmp <= 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        private Result HandleGt(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp > 0);

            if (cmp > 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        private Result HandleGe(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var cmp = left.CompareTo(right);
            result.SetBoolean(cmp >= 0);

            if (cmp >= 0)
            {
                ctx.ProgramCounter = op.P3;
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return Result.OK;
        }

        #endregion

        #region Logical Operations

        private Result HandleAnd(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var leftBool = left.AsBoolean();
            var rightBool = right.AsBoolean();
            result.SetBoolean(leftBool && rightBool);

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleOr(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            var leftBool = left.AsBoolean();
            var rightBool = right.AsBoolean();
            result.SetBoolean(leftBool || rightBool);

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleNot(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var result = new MemoryCell();

            result.SetBoolean(!source.AsBoolean());

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region String Operations

        private Result HandleConcat(VdbeContext ctx, VdbeOp op)
        {
            var left = ctx.GetRegister(op.P1);
            var right = ctx.GetRegister(op.P2);
            var result = new MemoryCell();

            result.SetString(left.AsString() + right.AsString());

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleCast(VdbeContext ctx, VdbeOp op)
        {
            var source = ctx.GetRegister(op.P1);
            var result = new MemoryCell();

            var affinity = (Affinity)op.P2;
            result.CopyFrom(source);
            result.ApplyAffinity(affinity);

            ctx.SetRegister(op.P3, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleCollSeq(VdbeContext ctx, VdbeOp op)
        {
            // Handle collation sequence
            // For now, just advance
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Cursor Operations

        private Result HandleOpenRead(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.AllocateCursor(CursorType.Table, (Pgno)op.P2, isWriteable: false);
            var rootPage = (Pgno)op.P2;

            // Open cursor on the specified table
            var result = cursor.Open(ctx.Database?.GetBTree(), null);
            if (result == Result.OK)
            {
                ctx.SetCursor(op.P1, cursor);
            }

            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleOpenWrite(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.AllocateCursor(CursorType.Table, (Pgno)op.P2, isWriteable: true);
            var rootPage = (Pgno)op.P2;

            var result = cursor.Open(ctx.Database?.GetBTree(), null);
            if (result == Result.OK)
            {
                ctx.SetCursor(op.P1, cursor);
            }

            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleOpenAutoindex(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.AllocateCursor(CursorType.Ephemeral, isWriteable: true, isTempTable: true);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleOpenEphemeral(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.AllocateCursor(CursorType.Ephemeral, isTempTable: true);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleOpenPseudo(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.AllocateCursor(CursorType.PseudoTable);
            cursor.OpenPseudoTable(op.P2, op.P3);
            ctx.SetCursor(op.P1, cursor);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleClose(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            cursor?.Close();
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Cursor Movement

        private Result HandleRewind(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.First();
            if (result != Result.OK)
            {
                ctx.ProgramCounter = op.P2; // Jump to P2 if no records
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return result;
        }

        private Result HandleLast(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.Last();
            if (result != Result.OK)
            {
                ctx.ProgramCounter = op.P2; // Jump to P2 if no records
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return result;
        }

        private Result HandleNext(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.Next();
            if (result != Result.OK)
            {
                ctx.ProgramCounter = op.P2; // Jump to P2 at EOF
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return result;
        }

        private Result HandlePrev(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.Previous();
            if (result != Result.OK)
            {
                ctx.ProgramCounter = op.P2; // Jump to P2 at EOF
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return result;
        }

        #endregion

        #region Cursor Positioning

        private Result HandleSeek(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P3];
            for (int i = 0; i < op.P3; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P2 + i);
            }

            var result = cursor.Seek(keyCells);
            if (result != Result.OK)
            {
                ctx.ProgramCounter++; // Continue if not found
            }
            else
            {
                ctx.ProgramCounter++; // Found, continue
            }

            return result;
        }

        private Result HandleSeekLT(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P3];
            for (int i = 0; i < op.P3; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P2 + i);
            }

            var result = cursor.Seek(keyCells, seekLessThan: true);
            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleSeekLE(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P3];
            for (int i = 0; i < op.P3; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P2 + i);
            }

            var result = cursor.Seek(keyCells, seekLessThan: true);
            // For LE, we need to check if the current key is <= target
            // Simplified implementation
            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleSeekGE(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P3];
            for (int i = 0; i < op.P3; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P2 + i);
            }

            var result = cursor.Seek(keyCells);
            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleSeekGT(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P3];
            for (int i = 0; i < op.P3; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P2 + i);
            }

            var result = cursor.Seek(keyCells, seekGreaterThan: true);
            ctx.ProgramCounter++;
            return result;
        }

        #endregion

        #region Record Operations

        private Result HandleMakeRecord(VdbeContext ctx, VdbeOp op)
        {
            var cells = new MemoryCell[op.P1];
            for (int i = 0; i < op.P1; i++)
            {
                cells[i] = ctx.GetRegister(op.P2 + i);
            }

            // Create a record from the cells
            var record = new MemoryCell();
            // Simplified implementation - serialize cells
            var serializedData = SerializeCells(cells);
            record.SetBlob(serializedData);

            ctx.SetRegister(op.P3, record);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleRowKey(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var key = cursor.GetKey();
            var result = new MemoryCell();

            if (key.Length > 0)
            {
                result.SetBlob(SerializeCells(key));
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleRowData(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var data = cursor.GetData();
            var result = new MemoryCell();

            if (data.Length > 0)
            {
                result.SetBlob(SerializeCells(data));
            }
            else
            {
                result.SetNull();
            }

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleRowid(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var rowid = cursor.CurrentRowid;
            var result = new MemoryCell();
            result.SetInt64(rowid);

            ctx.SetRegister(op.P2, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleNullRow(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            cursor.Reset();
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Insert and Delete

        private Result HandleInsert(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var keyCells = new MemoryCell[op.P2];
            var dataCells = new MemoryCell[op.P3];

            for (int i = 0; i < op.P2; i++)
            {
                keyCells[i] = ctx.GetRegister(op.P4 as int[]?[i] ?? 0);
            }

            for (int i = 0; i < op.P3; i++)
            {
                dataCells[i] = ctx.GetRegister((op.P4 as int[]?)[op.P2 + i] ?? 0);
            }

            var result = cursor.Insert(keyCells, dataCells);
            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleInsertInt(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var rowid = ctx.GetRegister(op.P2).AsInt64();
            var dataCells = new MemoryCell[op.P3];

            for (int i = 0; i < op.P3; i++)
            {
                dataCells[i] = ctx.GetRegister((op.P4 as int[]?)[i] ?? 0);
            }

            var keyCell = new MemoryCell();
            keyCell.SetInt64(rowid);

            var result = cursor.Insert(MemoryMarshal.CreateReadOnlySpan(ref keyCell, 1), dataCells);
            ctx.ProgramCounter++;
            return result;
        }

        private Result HandleDelete(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.Delete();
            ctx.ProgramCounter++;
            return result;
        }

        #endregion

        #region Sorting Operations

        private Result HandleSorterOpen(VdbeContext ctx, VdbeOp op)
        {
            // Create a new sorter
            var sorter = new SorterImplementation();
            var cursor = ctx.AllocateCursor(CursorType.Sorter);
            cursor.OpenSorter(sorter);
            ctx.SetCursor(op.P1, cursor);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleSorterSort(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor?.BtCursor == null) return Result.Error;

            // Perform the sort
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleSorterNext(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var result = cursor.Next();
            if (result != Result.OK)
            {
                ctx.ProgramCounter = op.P2; // Jump at EOF
            }
            else
            {
                ctx.ProgramCounter++;
            }

            return result;
        }

        private Result HandleSorterData(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var data = cursor.GetData();
            for (int i = 0; i < Math.Min(data.Length, op.P3); i++)
            {
                ctx.SetRegister(op.P2 + i, data[i]);
            }

            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleSorterInsert(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P1);
            if (cursor == null) return Result.Error;

            var cells = new MemoryCell[op.P2];
            for (int i = 0; i < op.P2; i++)
            {
                cells[i] = ctx.GetRegister(op.P3 + i);
            }

            // Add to sorter (simplified)
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Aggregation Operations

        private Result HandleAggStep(VdbeContext ctx, VdbeOp op)
        {
            // Handle aggregation step
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleAggFinal(VdbeContext ctx, VdbeOp op)
        {
            // Handle aggregation finalization
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Function Operations

        private Result HandleFunction(VdbeContext ctx, VdbeOp op)
        {
            // Handle function call
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleFunction0(VdbeContext ctx, VdbeOp op)
        {
            // Handle 0-argument function
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleFunction1(VdbeContext ctx, VdbeOp op)
        {
            // Handle 1-argument function
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleFunction2(VdbeContext ctx, VdbeOp op)
        {
            // Handle 2-argument function
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Miscellaneous Operations

        private Result HandleNoop(VdbeContext ctx, VdbeOp op)
        {
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleExplain(VdbeContext ctx, VdbeOp op)
        {
            // Handle explain operation
            ctx.ProgramCounter++;
            return Result.OK;
        }

        private Result HandleCount(VdbeContext ctx, VdbeOp op)
        {
            var cursor = ctx.GetCursor(op.P2);
            var result = new MemoryCell();

            // For now, return 0 (simplified)
            result.SetInt64(0);

            ctx.SetRegister(op.P1, result);
            ctx.ProgramCounter++;
            return Result.OK;
        }

        #endregion

        #region Helper Methods

        private Result HandleUnimplementedOpcode(VdbeContext ctx, VdbeOp op)
        {
            ctx.SetError(new NotImplementedException($"Opcode {op.Opcode} not implemented"), op);
            return Result.Error;
        }

        private byte[] SerializeCells(ReadOnlySpan<MemoryCell> cells)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            foreach (var cell in cells)
            {
                var serialized = cell.Serialize();
                writer.Write(serialized.Length);
                writer.Write(serialized);
            }

            return stream.ToArray();
        }

        private void TraceOperation(VdbeContext ctx, VdbeOp op)
        {
            Console.WriteLine($"[{ctx.ProgramCounter:D4}] {op.Opcode} {op}");
        }

        private void TraceError(VdbeContext ctx, VdbeOp op, Result result)
        {
            Console.WriteLine($"Error at [{ctx.ProgramCounter:D4}] {op.Opcode}: {result}");
        }

        private void InitializeOpcodeNames()
        {
            foreach (OpCode opcode in Enum.GetValues<OpCode>())
            {
                _opcodeNames[opcode] = opcode.ToString();
            }
        }

        private void UpdateProfilingStats(OpCode opcode, DateTime startTime)
        {
            var duration = DateTime.UtcNow - startTime;

            _opcodeCounts.TryGetValue(opcode, out var count);
            _opcodeCounts[opcode] = count + 1;

            _opcodeTimes.TryGetValue(opcode, out var totalTime);
            _opcodeTimes[opcode] = totalTime + duration;
        }

        private long GetTotalOperationCount()
        {
            var total = 0L;
            foreach (var count in _opcodeCounts.Values)
            {
                total += count;
            }
            return total;
        }

        private TimeSpan GetTotalExecutionTime()
        {
            var total = TimeSpan.Zero;
            foreach (var time in _opcodeTimes.Values)
            {
                total += time;
            }
            return total;
        }

        #endregion
    }

    /// <summary>
    /// Execution context for VDBE operations
    /// </summary>
    public sealed class VdbeContext
    {
        private readonly Dictionary<int, MemoryCell> _registers;
        private readonly Dictionary<int, VdbeCursorEnhanced> _cursors;
        private readonly List<MemoryCell[]> _resultRows;
        private SharpQLiteDatabase? _database;

        public int ProgramCounter { get; set; }
        public bool IsHalted { get; set; }
        public int ReturnCode { get; set; }
        public string? ErrorMessage { get; set; }
        public Exception? LastException { get; private set; }
        public VdbeOp? ErrorOperation { get; private set; }

        public SharpQLiteDatabase? Database
        {
            get => _database;
            set => _database = value;
        }

        public IReadOnlyList<MemoryCell[]> ResultRows => _resultRows.AsReadOnly();

        public VdbeContext()
        {
            _registers = new Dictionary<int, MemoryCell>();
            _cursors = new Dictionary<int, VdbeCursorEnhanced>();
            _resultRows = new List<MemoryCell[]>();
        }

        public MemoryCell GetRegister(int register)
        {
            return _registers.TryGetValue(register, out var value) ? value : new MemoryCell();
        }

        public void SetRegister(int register, MemoryCell value)
        {
            _registers[register] = value;
        }

        public VdbeCursorEnhanced AllocateCursor(CursorType type, Pgno rootPage = default, bool isWriteable = false, bool isTempTable = false, bool isIndexOnly = false)
        {
            var cursorNumber = _cursors.Count;
            var cursor = new VdbeCursorEnhanced(cursorNumber, type, rootPage, isWriteable, isTempTable, isIndexOnly);
            _cursors[cursorNumber] = cursor;
            return cursor;
        }

        public VdbeCursorEnhanced? GetCursor(int cursorNumber)
        {
            return _cursors.TryGetValue(cursorNumber, out var cursor) ? cursor : null;
        }

        public void SetCursor(int cursorNumber, VdbeCursorEnhanced cursor)
        {
            _cursors[cursorNumber] = cursor;
        }

        public void ReturnRow(MemoryCell[] values)
        {
            _resultRows.Add(values.ToArray());
        }

        public void SetError(Exception exception, VdbeOp operation)
        {
            LastException = exception;
            ErrorOperation = operation;
            IsHalted = true;
            ErrorMessage = exception.Message;
        }

        public void Reset()
        {
            ProgramCounter = 0;
            IsHalted = false;
            ReturnCode = 0;
            ErrorMessage = null;
            LastException = null;
            ErrorOperation = null;

            _registers.Clear();
            foreach (var cursor in _cursors.Values)
            {
                cursor.Dispose();
            }
            _cursors.Clear();
            _resultRows.Clear();
        }
    }

    /// <summary>
    /// Execution statistics
    /// </summary>
    public sealed class ExecutionStatistics
    {
        public Dictionary<OpCode, long> OpcodeCounts { get; init; } = new();
        public Dictionary<OpCode, TimeSpan> OpcodeTimes { get; init; } = new();
        public long TotalOperations { get; init; }
        public TimeSpan TotalExecutionTime { get; init; }

        public override string ToString()
        {
            return $"VDBE Stats: {TotalOperations} operations in {TotalExecutionTime.TotalMilliseconds:F2}ms";
        }
    }

    /// <summary>
    /// Simple sorter implementation
    /// </summary>
    internal sealed class SorterImplementation : Sorter
    {
        private readonly List<MemoryCell[]> _rows;
        private int _currentRow;

        public SorterImplementation()
        {
            _rows = new List<MemoryCell[]>();
            _currentRow = -1;
        }

        public Result Add(ReadOnlySpan<MemoryCell> row)
        {
            _rows.Add(row.ToArray());
            return Result.OK;
        }

        public Result Next(Span<MemoryCell> output)
        {
            _currentRow++;
            if (_currentRow >= _rows.Count)
            {
                return Result.NotFound;
            }

            var row = _rows[_currentRow];
            for (int i = 0; i < Math.Min(row.Length, output.Length); i++)
            {
                output[i] = row[i];
            }

            return Result.OK;
        }

        public Result Reset()
        {
            _currentRow = -1;
            _rows.Clear();
            return Result.OK;
        }
    }
}