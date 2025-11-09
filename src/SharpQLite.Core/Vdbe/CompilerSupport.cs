using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using SharpQLite.Parser;
using SqlExpression = SharpQLite.Parser.Expression;
using ColumnReference = SharpQLite.Parser.ColumnExpression;
using FunctionCall = SharpQLite.Parser.FunctionExpression;
using GroupByClause = System.Collections.Generic.IList<SharpQLite.Parser.Expression>;
using OrderByClause = System.Collections.Generic.IList<SharpQLite.Parser.OrderByExpression>;
using JoinClause = SharpQLite.Parser.JoinTableSource;
using Subquery = SharpQLite.Parser.SubqueryExpression;
using SelectColumn = SharpQLite.Parser.SelectItem;
using OrderByItem = SharpQLite.Parser.OrderByExpression;

namespace SharpQLite.Vdbe
{
    #region Statement Compilers

    /// <summary>
    /// Interface for statement compilers
    /// </summary>
    public interface IStatementCompiler
    {
        StatementType StatementType { get; }
        VdbeProgram Compile(SqlStatement statement, CompilationContext context);
        long CompilationCount { get; }
        TimeSpan AverageCompilationTime { get; }
    }

    /// <summary>
    /// Base class for statement compilers
    /// </summary>
    public abstract class StatementCompilerBase : IStatementCompiler
    {
        protected long _compilationCount;
        protected TimeSpan _totalCompilationTime;

        public abstract StatementType StatementType { get; }
        public long CompilationCount => _compilationCount;
        public TimeSpan AverageCompilationTime => _compilationCount > 0
            ? TimeSpan.FromTicks(_totalCompilationTime.Ticks / _compilationCount)
            : TimeSpan.Zero;

        public VdbeProgram Compile(SqlStatement statement, CompilationContext context)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                context.CompilationTimer.Start();
                var program = CompileInternal(statement, context);
                context.CompilationTimer.Stop();

                _compilationCount++;
                _totalCompilationTime += stopwatch.Elapsed;

                return program;
            }
            catch
            {
                context.CompilationTimer.Stop();
                throw;
            }
        }

        protected abstract VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context);
    }

    /// <summary>
    /// SELECT statement compiler
    /// </summary>
    public sealed class SelectStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.Select;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            if (!(statement is SelectStatement select))
                throw new ArgumentException("Expected SelectStatement", nameof(statement));

            var program = new VdbeProgram();
            var registerAllocator = new RegisterAllocator(program);

            // Compile FROM clause
            int fromCursor = CompileFromClause(select, program, registerAllocator, context);

            // Compile WHERE clause
            if (select.WhereClause != null)
            {
                CompileWhereClause(select.WhereClause, program, registerAllocator, context, fromCursor);
            }

            // Compile GROUP BY and HAVING
            int groupByCursor = -1;
            if (select.GroupByClause != null)
            {
                groupByCursor = CompileGroupByClause(select.GroupByClause, program, registerAllocator, context, fromCursor);
            }

            // Compile SELECT list
            CompileSelectList(select, program, registerAllocator, context, fromCursor);

            // Compile ORDER BY
            if (select.OrderByClause != null)
            {
                CompileOrderByClause(select.OrderByClause, program, registerAllocator, context, fromCursor);
            }

            // Add result row
            program.AddOperation(VdbeOp.ResultRow(
                p1: registerAllocator.GetFirstOutputRegister(),
                p2: registerAllocator.GetOutputRegisterCount()
            ));

            // Add halt
            program.AddOperation(VdbeOp.Halt());

            return program;
        }

        private int CompileFromClause(SelectStatement select, VdbeProgram program, RegisterAllocator allocator, CompilationContext context)
        {
            if (select.FromClause == null || select.FromClause.TableSources.Count == 0)
                return -1;

            // For simplicity, handle single table sources
            var tableSource = select.FromClause.TableSources[0];
            if (tableSource is TableReference tableRef)
            {
                var cursor = allocator.AllocateCursor();
                var table = context.SymbolTable.GetTable(tableRef.Alias ?? tableRef.TableName);

                // Open read cursor on the table
                program.AddOperation(VdbeOp.OpenRead(
                    p1: cursor,
                    p2: (int)table.RootPage
                ));

                return cursor;
            }

            return -1;
        }

        private void CompileWhereClause(SqlExpression whereClause, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int cursor)
        {
            // Compile WHERE expression
            var whereResult = allocator.AllocateRegister();
            CompileExpression(whereClause, program, allocator, context, whereResult);

            // Add conditional jump
            var skipLabel = program.AddOperation(VdbeOp.Noop());
            program.AddOperation(VdbeOp.GotoIfFalse(
                p1: whereResult,
                p2: skipLabel + 1
            ));

            // Update the skip label address
            program.ReplaceOperation(skipLabel, VdbeOp.Noop());
        }

        private int CompileGroupByClause(GroupByClause groupBy, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int sourceCursor)
        {
            // Create sorter for GROUP BY
            var sorterCursor = allocator.AllocateCursor();
            program.AddOperation(VdbeOp.SorterOpen(
                p1: sorterCursor,
                p2: groupBy.Expressions.Count
            ));

            // Process each row from source
            var rewindLabel = program.AddOperation(VdbeOp.Noop());
            program.AddOperation(VdbeOp.Rewind(
                p1: sourceCursor,
                p2: rewindLabel + 1 // Jump to end if empty
            ));

            var nextRowLabel = program.AddOperation(VdbeOp.Noop());

            // Extract GROUP BY keys
            for (int i = 0; i < groupBy.Expressions.Count; i++)
            {
                var keyRegister = allocator.AllocateRegister();
                CompileExpression(groupBy.Expressions[i], program, allocator, context, keyRegister);
            }

            // Add to sorter
            program.AddOperation(VdbeOp.SorterInsert(
                p1: sorterCursor,
                p2: allocator.GetFirstTempRegister()
            ));

            // Move to next row
            program.AddOperation(VdbeOp.Next(
                p1: sourceCursor,
                p2: nextRowLabel
            ));

            // Rewind sorter
            program.AddOperation(VdbeOp.SorterSort(
                p1: sorterCursor
            ));

            return sorterCursor;
        }

        private void CompileSelectList(SelectStatement select, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int cursor)
        {
            for (int i = 0; i < select.SelectColumns.Count; i++)
            {
                var column = select.SelectColumns[i];
                var outputRegister = allocator.AllocateOutputRegister();

                if (column.Expression is ColumnReference colRef)
                {
                    // Read column from cursor
                    program.AddOperation(VdbeOp.Column(
                        p1: cursor,
                        p2: GetColumnIndex(colRef, context),
                        p3: outputRegister
                    ));
                }
                else
                {
                    // Compile expression
                    CompileExpression(column.Expression, program, allocator, context, outputRegister);
                }
            }
        }

        private void CompileOrderByClause(OrderByClause orderBy, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int cursor)
        {
            // Create sorter for ORDER BY
            var sorterCursor = allocator.AllocateCursor();
            program.AddOperation(VdbeOp.SorterOpen(
                p1: sorterCursor,
                p2: orderBy.OrderByItems.Count
            ));

            // Process each row
            var processLabel = program.AddOperation(VdbeOp.Noop());
            program.AddOperation(VdbeOp.Rewind(
                p1: cursor,
                p2: processLabel + 1
            ));

            var nextLabel = program.AddOperation(VdbeOp.Noop());

            // Create sort key
            for (int i = 0; i < orderBy.OrderByItems.Count; i++)
            {
                var item = orderBy.OrderByItems[i];
                var keyRegister = allocator.AllocateRegister();
                CompileExpression(item.Expression, program, allocator, context, keyRegister);
            }

            // Add to sorter
            program.AddOperation(VdbeOp.SorterInsert(
                p1: sorterCursor,
                p2: allocator.GetFirstTempRegister()
            ));

            program.AddOperation(VdbeOp.Next(
                p1: cursor,
                p2: nextLabel
            ));

            // Sort and output
            program.AddOperation(VdbeOp.SorterSort(p1: sorterCursor));
        }

        private void CompileExpression(SqlExpression expression, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            switch (expression)
            {
                case LiteralExpression literal:
                    CompileLiteral(literal, program, allocator, targetRegister);
                    break;

                case ColumnReference columnRef:
                    CompileColumnReference(columnRef, program, allocator, context, targetRegister);
                    break;

                case BinaryExpression binary:
                    CompileBinaryExpression(binary, program, allocator, context, targetRegister);
                    break;

                case UnaryExpression unary:
                    CompileUnaryExpression(unary, program, allocator, context, targetRegister);
                    break;

                case FunctionCall functionCall:
                    CompileFunctionCall(functionCall, program, allocator, context, targetRegister);
                    break;

                default:
                    // Default to NULL
                    program.AddOperation(VdbeOp.Null(p2: targetRegister));
                    break;
            }
        }

        private void CompileLiteral(LiteralExpression literal, VdbeProgram program, RegisterAllocator allocator, int targetRegister)
        {
            switch (literal.Value)
            {
                case long intValue:
                    program.AddOperation(VdbeOp.Integer(p1: (int)intValue, p2: targetRegister));
                    break;

                case double doubleValue:
                    program.AddOperation(VdbeOp.Real(p1: targetRegister, p4: doubleValue));
                    break;

                case string stringValue:
                    program.AddOperation(VdbeOp.String(p2: targetRegister, p4: stringValue));
                    break;

                case bool boolValue:
                    program.AddOperation(VdbeOp.Integer(p1: boolValue ? 1 : 0, p2: targetRegister));
                    break;

                default:
                    program.AddOperation(VdbeOp.Null(p2: targetRegister));
                    break;
            }
        }

        private void CompileColumnReference(ColumnReference columnRef, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            // This would need to be implemented based on the current cursor context
            // For now, use a placeholder
            program.AddOperation(VdbeOp.Null(p2: targetRegister));
        }

        private void CompileBinaryExpression(BinaryExpression binary, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            var leftReg = allocator.AllocateTempRegister();
            var rightReg = allocator.AllocateTempRegister();

            CompileExpression(binary.Left, program, allocator, context, leftReg);
            CompileExpression(binary.Right, program, allocator, context, rightReg);

            var opCode = binary.Operator switch
            {
                "+" => VdbeOp.Add,
                "-" => VdbeOp.Subtract,
                "*" => VdbeOp.Multiply,
                "/" => VdbeOp.Divide,
                "=" => VdbeOp.Eq,
                "!=" => VdbeOp.Ne,
                "<" => VdbeOp.Lt,
                "<=" => VdbeOp.Le,
                ">" => VdbeOp.Gt,
                ">=" => VdbeOp.Ge,
                "AND" => VdbeOp.And,
                "OR" => VdbeOp.Or,
                _ => throw new NotSupportedException($"Binary operator {binary.Operator} not supported")
            };

            if (IsComparisonOperator(binary.Operator))
            {
                program.AddOperation(VdbeOp.WithP3(opCode, leftReg, rightReg, targetRegister));
            }
            else
            {
                program.AddOperation(VdbeOp.WithP3(opCode, leftReg, rightReg, targetRegister));
            }

            allocator.ReleaseTempRegister(leftReg);
            allocator.ReleaseTempRegister(rightReg);
        }

        private void CompileUnaryExpression(UnaryExpression unary, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            var operandReg = allocator.AllocateTempRegister();
            CompileExpression(unary.Operand, program, allocator, context, operandReg);

            switch (unary.Operator)
            {
                case "-":
                    program.AddOperation(VdbeOp.Negative(p1: operandReg, p2: targetRegister));
                    break;

                case "NOT":
                    program.AddOperation(VdbeOp.Not(p1: operandReg, p2: targetRegister));
                    break;

                default:
                    program.AddOperation(VdbeOp.Move(p1: operandReg, p2: targetRegister));
                    break;
            }

            allocator.ReleaseTempRegister(operandReg);
        }

        private void CompileFunctionCall(FunctionCall functionCall, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            var argRegisters = new int[functionCall.Arguments.Count];
            for (int i = 0; i < functionCall.Arguments.Count; i++)
            {
                argRegisters[i] = allocator.AllocateTempRegister();
                CompileExpression(functionCall.Arguments[i], program, allocator, context, argRegisters[i]);
            }

            // Use the appropriate function opcode based on argument count
            var opCode = functionCall.Arguments.Count switch
            {
                0 => VdbeOp.Function0,
                1 => VdbeOp.Function1,
                2 => VdbeOp.Function2,
                _ => VdbeOp.Function
            };

            program.AddOperation(VdbeOp.WithP4(opCode, targetRegister, 0, 0, functionCall.FunctionName));

            // Release temporary registers
            foreach (var reg in argRegisters)
            {
                allocator.ReleaseTempRegister(reg);
            }
        }

        private static bool IsComparisonOperator(string op)
        {
            return op == "=" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=";
        }

        private static int GetColumnIndex(ColumnReference columnRef, CompilationContext context)
        {
            // This would resolve the column to its index in the table
            // For now, return a placeholder
            return 0;
        }
    }

    /// <summary>
    /// INSERT statement compiler
    /// </summary>
    public sealed class InsertStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.Insert;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            if (!(statement is InsertStatement insert))
                throw new ArgumentException("Expected InsertStatement", nameof(statement));

            var program = new VdbeProgram();
            var allocator = new RegisterAllocator(program);

            // Get table information
            var table = context.SymbolTable.GetTable(insert.TableName);
            var cursor = allocator.AllocateCursor();

            // Open write cursor
            program.AddOperation(VdbeOp.OpenWrite(
                p1: cursor,
                p2: (int)table.RootPage
            ));

            // Generate new rowid if not provided
            var rowidReg = allocator.AllocateRegister();
            if (insert.HasAutoGeneratedRowid)
            {
                program.AddOperation(VdbeOp.NewRowid(p1: cursor, p2: rowidReg));
            }

            // Compile values
            var valueRegisters = new int[insert.Values[0].Count];
            for (int i = 0; i < insert.Values[0].Count; i++)
            {
                valueRegisters[i] = allocator.AllocateTempRegister();
                CompileExpression(insert.Values[0][i], program, allocator, context, valueRegisters[i]);
            }

            // Create record and insert
            var recordReg = allocator.AllocateRegister();
            program.AddOperation(VdbeOp.MakeRecord(
                p1: valueRegisters[0],
                p2: valueRegisters.Length,
                p3: recordReg
            ));

            program.AddOperation(VdbeOp.Insert(
                p1: cursor,
                p2: rowidReg,
                p3: recordReg
            ));

            // Add halt
            program.AddOperation(VdbeOp.Halt());

            return program;
        }

        private void CompileExpression(SqlExpression expression, VdbeProgram program, RegisterAllocator allocator, CompilationContext context, int targetRegister)
        {
            // Reuse the expression compilation logic from SelectStatementCompiler
            // This would be refactored into a shared utility class
            switch (expression)
            {
                case LiteralExpression literal:
                    CompileLiteral(literal, program, allocator, targetRegister);
                    break;
                default:
                    program.AddOperation(VdbeOp.Null(p2: targetRegister));
                    break;
            }
        }

        private void CompileLiteral(LiteralExpression literal, VdbeProgram program, RegisterAllocator allocator, int targetRegister)
        {
            switch (literal.Value)
            {
                case long intValue:
                    program.AddOperation(VdbeOp.Integer(p1: (int)intValue, p2: targetRegister));
                    break;
                case double doubleValue:
                    program.AddOperation(VdbeOp.Real(p1: targetRegister, p4: doubleValue));
                    break;
                case string stringValue:
                    program.AddOperation(VdbeOp.String(p2: targetRegister, p4: stringValue));
                    break;
                default:
                    program.AddOperation(VdbeOp.Null(p2: targetRegister));
                    break;
            }
        }
    }

    // Other statement compilers would be implemented similarly...

    /// <summary>
    /// UPDATE statement compiler
    /// </summary>
    public sealed class UpdateStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.Update;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            var program = new VdbeProgram();
            // Implementation would follow similar pattern to other compilers
            program.AddOperation(VdbeOp.Halt());
            return program;
        }
    }

    /// <summary>
    /// DELETE statement compiler
    /// </summary>
    public sealed class DeleteStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.Delete;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            var program = new VdbeProgram();
            // Implementation would follow similar pattern to other compilers
            program.AddOperation(VdbeOp.Halt());
            return program;
        }
    }

    /// <summary>
    /// CREATE statement compiler
    /// </summary>
    public sealed class CreateStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.CreateTable;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            var program = new VdbeProgram();
            // Implementation would follow similar pattern to other compilers
            program.AddOperation(VdbeOp.Halt());
            return program;
        }
    }

    /// <summary>
    /// DROP statement compiler
    /// </summary>
    public sealed class DropStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.DropTable;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            var program = new VdbeProgram();
            // Implementation would follow similar pattern to other compilers
            program.AddOperation(VdbeOp.Halt());
            return program;
        }
    }

    /// <summary>
    /// Transaction statement compiler
    /// </summary>
    public sealed class TransactionStatementCompiler : StatementCompilerBase
    {
        public override StatementType StatementType => StatementType.Begin;

        protected override VdbeProgram CompileInternal(SqlStatement statement, CompilationContext context)
        {
            var program = new VdbeProgram();

            if (statement.Type == StatementType.Begin)
            {
                program.AddOperation(VdbeOp.Transaction());
            }
            else if (statement.Type == StatementType.Commit)
            {
                program.AddOperation(VdbeOp.Commit());
            }
            else if (statement.Type == StatementType.Rollback)
            {
                program.AddOperation(VdbeOp.Rollback());
            }

            program.AddOperation(VdbeOp.Halt());
            return program;
        }
    }

    #endregion

    #region Supporting Classes

    /// <summary>
    /// Register allocator for VDBE programs
    /// </summary>
    public sealed class RegisterAllocator
    {
        private readonly VdbeProgram _program;
        private int _nextRegister;
        private readonly Stack<int> _tempRegisters;
        private int _firstOutputRegister;
        private int _outputRegisterCount;

        public RegisterAllocator(VdbeProgram program)
        {
            _program = program;
            _nextRegister = 1;
            _tempRegisters = new Stack<int>();
        }

        public int AllocateRegister()
        {
            return _nextRegister++;
        }

        public int AllocateTempRegister()
        {
            if (_tempRegisters.Count > 0)
            {
                return _tempRegisters.Pop();
            }
            return AllocateRegister();
        }

        public void ReleaseTempRegister(int register)
        {
            _tempRegisters.Push(register);
        }

        public int AllocateCursor()
        {
            return _program.AllocateCursor();
        }

        public int AllocateOutputRegister()
        {
            if (_outputRegisterCount == 0)
            {
                _firstOutputRegister = AllocateRegister();
            }
            return _firstOutputRegister + _outputRegisterCount++;
        }

        public int GetFirstOutputRegister() => _firstOutputRegister;
        public int GetOutputRegisterCount() => _outputRegisterCount;
        public int GetFirstTempRegister() => _nextRegister;
    }

    #endregion
}