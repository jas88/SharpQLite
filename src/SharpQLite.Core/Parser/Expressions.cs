using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Base class for all SQL expressions
    /// </summary>
    public abstract class Expression
    {
        /// <summary>
        /// Gets the expression type
        /// </summary>
        public ExpressionType Type { get; }

        /// <summary>
        /// Gets the start position of the expression
        /// </summary>
        public int StartPosition { get; }

        /// <summary>
        /// Gets the end position of the expression
        /// </summary>
        public int EndPosition { get; }

        /// <summary>
        /// Initializes a new expression
        /// </summary>
        protected Expression(ExpressionType type, int startPosition, int endPosition)
        {
            Type = type;
            StartPosition = startPosition;
            EndPosition = endPosition;
        }

        /// <summary>
        /// Accepts a visitor for the expression
        /// </summary>
        public abstract TResult Accept<TResult>(IExpressionVisitor<TResult> visitor);
    }

    /// <summary>
    /// Interface for expression visitors
    /// </summary>
    /// <typeparam name="TResult">The return type of the visitor</typeparam>
    public interface IExpressionVisitor<TResult>
    {
        /// <summary>
        /// Visits a literal expression
        /// </summary>
        TResult VisitLiteral(LiteralExpression expression);

        /// <summary>
        /// Visits a column reference expression
        /// </summary>
        TResult VisitColumn(ColumnExpression expression);

        /// <summary>
        /// Visits a function call expression
        /// </summary>
        TResult VisitFunction(FunctionExpression expression);

        /// <summary>
        /// Visits a unary operation expression
        /// </summary>
        TResult VisitUnary(UnaryExpression expression);

        /// <summary>
        /// Visits a binary operation expression
        /// </summary>
        TResult VisitBinary(BinaryExpression expression);

        /// <summary>
        /// Visits a subquery expression
        /// </summary>
        TResult VisitSubquery(SubqueryExpression expression);

        /// <summary>
        /// Visits a CASE expression
        /// </summary>
        TResult VisitCase(CaseExpression expression);

        /// <summary>
        /// Visits a parameter expression
        /// </summary>
        TResult VisitParameter(ParameterExpression expression);

        /// <summary>
        /// Visits a value list expression
        /// </summary>
        TResult VisitValueList(ValueListExpression expression);

        /// <summary>
        /// Visits a window function expression
        /// </summary>
        TResult VisitWindowFunction(WindowFunctionExpression expression);

        /// <summary>
        /// Visits a CAST expression
        /// </summary>
        TResult VisitCast(CastExpression expression);

        /// <summary>
        /// Visits an EXISTS expression
        /// </summary>
        TResult VisitExists(ExistsExpression expression);

        /// <summary>
        /// Visits a BETWEEN expression
        /// </summary>
        TResult VisitBetween(BetweenExpression expression);

        /// <summary>
        /// Visits a LIKE expression
        /// </summary>
        TResult VisitLike(LikeExpression expression);
    }

    /// <summary>
    /// Represents a literal value (string, number, null, etc.)
    /// </summary>
    public sealed class LiteralExpression : Expression
    {
        /// <summary>
        /// Gets the literal value
        /// </summary>
        public object Value { get; }

        /// <summary>
        /// Gets the data type of the literal
        /// </summary>
        public DataType DataType { get; }

        /// <summary>
        /// Initializes a new literal expression
        /// </summary>
        public LiteralExpression(object value, DataType dataType, int startPosition, int endPosition)
            : base(ExpressionType.Literal, startPosition, endPosition)
        {
            Value = value;
            DataType = dataType;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitLiteral(this);
        }
    }

    /// <summary>
    /// Represents a column reference (table.column or just column)
    /// </summary>
    public sealed class ColumnExpression : Expression
    {
        /// <summary>
        /// Gets the table name (may be null for unqualified column)
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the column name
        /// </summary>
        public string ColumnName { get; }

        /// <summary>
        /// Initializes a new column expression
        /// </summary>
        public ColumnExpression(string tableName, string columnName, int startPosition, int endPosition)
            : base(ExpressionType.Column, startPosition, endPosition)
        {
            TableName = tableName;
            ColumnName = columnName;
        }

        /// <summary>
        /// Gets the full column name (table.column or just column)
        /// </summary>
        public string FullName => string.IsNullOrEmpty(TableName) ? ColumnName : $"{TableName}.{ColumnName}";

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitColumn(this);
        }
    }

    /// <summary>
    /// Represents a function call
    /// </summary>
    public sealed class FunctionExpression : Expression
    {
        /// <summary>
        /// Gets the function name
        /// </summary>
        public string FunctionName { get; }

        /// <summary>
        /// Gets the function arguments
        /// </summary>
        public IReadOnlyList<Expression> Arguments { get; }

        /// <summary>
        /// Gets whether this is an aggregate function
        /// </summary>
        public bool IsAggregate { get; }

        /// <summary>
        /// Gets whether this is a window function
        /// </summary>
        public bool IsWindow { get; }

        /// <summary>
        /// Gets the window clause (for window functions)
        /// </summary>
        public WindowClause WindowClause { get; }

        /// <summary>
        /// Initializes a new function expression
        /// </summary>
        public FunctionExpression(string functionName, IReadOnlyList<Expression> arguments, 
            bool isAggregate = false, bool isWindow = false, WindowClause windowClause = null)
            : base(isWindow ? ExpressionType.WindowFunction : 
                   isAggregate ? ExpressionType.Aggregate : ExpressionType.Function, 0, 0)
        {
            FunctionName = functionName;
            Arguments = arguments ?? Array.Empty<Expression>();
            IsAggregate = isAggregate;
            IsWindow = isWindow;
            WindowClause = windowClause;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitFunction(this);
        }
    }

    /// <summary>
    /// Represents a unary operation (NOT, -, +)
    /// </summary>
    public sealed class UnaryExpression : Expression
    {
        /// <summary>
        /// Gets the operator
        /// </summary>
        public TokenType Operator { get; }

        /// <summary>
        /// Gets the operand
        /// </summary>
        public Expression Operand { get; }

        /// <summary>
        /// Initializes a new unary expression
        /// </summary>
        public UnaryExpression(TokenType @operator, Expression operand, int startPosition, int endPosition)
            : base(ExpressionType.Unary, startPosition, endPosition)
        {
            Operator = @operator;
            Operand = operand;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitUnary(this);
        }
    }

    /// <summary>
    /// Represents a binary operation (+, -, *, /, etc.)
    /// </summary>
    public sealed class BinaryExpression : Expression
    {
        /// <summary>
        /// Gets the left operand
        /// </summary>
        public Expression Left { get; }

        /// <summary>
        /// Gets the operator
        /// </summary>
        public TokenType Operator { get; }

        /// <summary>
        /// Gets the right operand
        /// </summary>
        public Expression Right { get; }

        /// <summary>
        /// Initializes a new binary expression
        /// </summary>
        public BinaryExpression(Expression left, TokenType @operator, Expression right, int startPosition, int endPosition)
            : base(ExpressionType.Binary, startPosition, endPosition)
        {
            Left = left;
            Operator = @operator;
            Right = right;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitBinary(this);
        }
    }

    /// <summary>
    /// Represents a subquery expression
    /// </summary>
    public sealed class SubqueryExpression : Expression
    {
        /// <summary>
        /// Gets the subquery
        /// </summary>
        public SelectExpression Subquery { get; }

        /// <summary>
        /// Gets whether this is an EXISTS subquery
        /// </summary>
        public bool IsExists { get; }

        /// <summary>
        /// Initializes a new subquery expression
        /// </summary>
        public SubqueryExpression(SelectExpression subquery, bool isExists = false)
            : base(ExpressionType.Subquery, 0, 0)
        {
            Subquery = subquery;
            IsExists = isExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitSubquery(this);
        }
    }

    /// <summary>
    /// Represents a CASE expression
    /// </summary>
    public sealed class CaseExpression : Expression
    {
        /// <summary>
        /// Gets the case expression (may be null for simple CASE)
        /// </summary>
        public Expression CaseExpression { get; }

        /// <summary>
        /// Gets the WHEN-THEN clauses
        /// </summary>
        public IReadOnlyList<WhenThenClause> WhenThenClauses { get; }

        /// <summary>
        /// Gets the ELSE clause (may be null)
        /// </summary>
        public Expression ElseClause { get; }

        /// <summary>
        /// Initializes a new case expression
        /// </summary>
        public CaseExpression(Expression caseExpression, IReadOnlyList<WhenThenClause> whenThenClauses, Expression elseClause)
            : base(ExpressionType.Case, 0, 0)
        {
            CaseExpression = caseExpression;
            WhenThenClauses = whenThenClauses ?? Array.Empty<WhenThenClause>();
            ElseClause = elseClause;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitCase(this);
        }
    }

    /// <summary>
    /// Represents a WHEN-THEN clause in a CASE expression
    /// </summary>
    public sealed class WhenThenClause
    {
        /// <summary>
        /// Gets the WHEN condition
        /// </summary>
        public Expression When { get; }

        /// <summary>
        /// Gets the THEN result
        /// </summary>
        public Expression Then { get; }

        /// <summary>
        /// Initializes a new WHEN-THEN clause
        /// </summary>
        public WhenThenClause(Expression when, Expression then)
        {
            When = when;
            Then = then;
        }
    }

    /// <summary>
    /// Represents a parameter binding
    /// </summary>
    public sealed class ParameterExpression : Expression
    {
        /// <summary>
        /// Gets the parameter name or index
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets whether this is a positional parameter (?)
        /// </summary>
        public bool IsPositional { get; }

        /// <summary>
        /// Gets the parameter index (for positional parameters)
        /// </summary>
        public int Index { get; }

        /// <summary>
        /// Initializes a new named parameter expression
        /// </summary>
        public ParameterExpression(string name, int startPosition, int endPosition)
            : base(ExpressionType.Parameter, startPosition, endPosition)
        {
            Name = name;
            IsPositional = false;
        }

        /// <summary>
        /// Initializes a new positional parameter expression
        /// </summary>
        public ParameterExpression(int index, int startPosition, int endPosition)
            : base(ExpressionType.Parameter, startPosition, endPosition)
        {
            Index = index;
            IsPositional = true;
            Name = index.ToString();
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitParameter(this);
        }
    }

    /// <summary>
    /// Represents a list of values (IN clause)
    /// </summary>
    public sealed class ValueListExpression : Expression
    {
        /// <summary>
        /// Gets the values
        /// </summary>
        public IReadOnlyList<Expression> Values { get; }

        /// <summary>
        /// Initializes a new value list expression
        /// </summary>
        public ValueListExpression(IReadOnlyList<Expression> values, int startPosition, int endPosition)
            : base(ExpressionType.ValueList, startPosition, endPosition)
        {
            Values = values ?? Array.Empty<Expression>();
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitValueList(this);
        }
    }

    /// <summary>
    /// Represents a window function expression
    /// </summary>
    public sealed class WindowFunctionExpression : Expression
    {
        /// <summary>
        /// Gets the function name
        /// </summary>
        public string FunctionName { get; }

        /// <summary>
        /// Gets the function arguments
        /// </summary>
        public IReadOnlyList<Expression> Arguments { get; }

        /// <summary>
        /// Gets the window clause
        /// </summary>
        public WindowClause WindowClause { get; }

        /// <summary>
        /// Initializes a new window function expression
        /// </summary>
        public WindowFunctionExpression(string functionName, IReadOnlyList<Expression> arguments, WindowClause windowClause)
            : base(ExpressionType.WindowFunction, 0, 0)
        {
            FunctionName = functionName;
            Arguments = arguments ?? Array.Empty<Expression>();
            WindowClause = windowClause;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitWindowFunction(this);
        }
    }

    /// <summary>
    /// Represents a window clause in window functions
    /// </summary>
    public sealed class WindowClause
    {
        /// <summary>
        /// Gets the partition by expressions
        /// </summary>
        public IReadOnlyList<Expression> PartitionBy { get; }

        /// <summary>
        /// Gets the order by expressions
        /// </summary>
        public IReadOnlyList<OrderByExpression> OrderBy { get; }

        /// <summary>
        /// Gets the window frame
        /// </summary>
        public WindowFrame Frame { get; }

        /// <summary>
        /// Initializes a new window clause
        /// </summary>
        public WindowClause(IReadOnlyList<Expression> partitionBy, IReadOnlyList<OrderByExpression> orderBy, WindowFrame frame)
        {
            PartitionBy = partitionBy ?? Array.Empty<Expression>();
            OrderBy = orderBy ?? Array.Empty<OrderByExpression>();
            Frame = frame;
        }
    }

    /// <summary>
    /// Represents a window frame
    /// </summary>
    public sealed class WindowFrame
    {
        /// <summary>
        /// Gets the frame units (ROWS or RANGE)
        /// </summary>
        public TokenType Units { get; }

        /// <summary>
        /// Gets the frame start
        /// </summary>
        public FrameBoundary Start { get; }

        /// <summary>
        /// Gets the frame end (may be null for single-boundary frames)
        /// </summary>
        public FrameBoundary End { get; }

        /// <summary>
        /// Initializes a new window frame
        /// </summary>
        public WindowFrame(TokenType units, FrameBoundary start, FrameBoundary end = null)
        {
            Units = units;
            Start = start;
            End = end;
        }
    }

    /// <summary>
    /// Represents a frame boundary
    /// </summary>
    public sealed class FrameBoundary
    {
        /// <summary>
        /// Gets the boundary type
        /// </summary>
        public TokenType Type { get; }

        /// <summary>
        /// Gets the expression (for numeric boundaries)
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Initializes a new frame boundary
        /// </summary>
        public FrameBoundary(TokenType type, Expression expression = null)
        {
            Type = type;
            Expression = expression;
        }
    }

    /// <summary>
    /// Represents a CAST expression
    /// </summary>
    public sealed class CastExpression : Expression
    {
        /// <summary>
        /// Gets the expression to cast
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Gets the target data type
        /// </summary>
        public DataType TargetType { get; }

        /// <summary>
        /// Initializes a new cast expression
        /// </summary>
        public CastExpression(Expression expression, DataType targetType, int startPosition, int endPosition)
            : base(ExpressionType.Cast, startPosition, endPosition)
        {
            Expression = expression;
            TargetType = targetType;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitCast(this);
        }
    }

    /// <summary>
    /// Represents an EXISTS expression
    /// </summary>
    public sealed class ExistsExpression : Expression
    {
        /// <summary>
        /// Gets the subquery
        /// </summary>
        public SelectExpression Subquery { get; }

        /// <summary>
        /// Gets whether this is NOT EXISTS
        /// </summary>
        public bool IsNot { get; }

        /// <summary>
        /// Initializes a new exists expression
        /// </summary>
        public ExistsExpression(SelectExpression subquery, bool isNot = false)
            : base(ExpressionType.Exists, 0, 0)
        {
            Subquery = subquery;
            IsNot = isNot;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitExists(this);
        }
    }

    /// <summary>
    /// Represents a BETWEEN expression
    /// </summary>
    public sealed class BetweenExpression : Expression
    {
        /// <summary>
        /// Gets the expression to test
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Gets the lower bound
        /// </summary>
        public Expression Lower { get; }

        /// <summary>
        /// Gets the upper bound
        /// </summary>
        public Expression Upper { get; }

        /// <summary>
        /// Gets whether this is NOT BETWEEN
        /// </summary>
        public bool IsNot { get; }

        /// <summary>
        /// Initializes a new between expression
        /// </summary>
        public BetweenExpression(Expression expression, Expression lower, Expression upper, bool isNot = false)
            : base(ExpressionType.Between, 0, 0)
        {
            Expression = expression;
            Lower = lower;
            Upper = upper;
            IsNot = isNot;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitBetween(this);
        }
    }

    /// <summary>
    /// Represents a LIKE expression
    /// </summary>
    public sealed class LikeExpression : Expression
    {
        /// <summary>
        /// Gets the expression to test
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Gets the pattern
        /// </summary>
        public Expression Pattern { get; }

        /// <summary>
        /// Gets the escape character (may be null)
        /// </summary>
        public string Escape { get; }

        /// <summary>
        /// Gets whether this is NOT LIKE
        /// </summary>
        public bool IsNot { get; }

        /// <summary>
        /// Initializes a new like expression
        /// </summary>
        public LikeExpression(Expression expression, Expression pattern, string escape = null, bool isNot = false)
            : base(ExpressionType.Like, 0, 0)
        {
            Expression = expression;
            Pattern = pattern;
            Escape = escape;
            IsNot = isNot;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IExpressionVisitor<TResult> visitor)
        {
            return visitor.VisitLike(this);
        }
    }

    // Additional supporting classes

    /// <summary>
    /// Represents an assignment in an UPDATE statement
    /// </summary>
    public sealed class Assignment
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string Column { get; }

        /// <summary>
        /// Gets the value expression
        /// </summary>
        public Expression Value { get; }

        /// <summary>
        /// Initializes a new assignment
        /// </summary>
        public Assignment(string column, Expression value)
        {
            Column = column;
            Value = value;
        }
    }

    /// <summary>
    /// Represents an ORDER BY expression
    /// </summary>
    public sealed class OrderByExpression
    {
        /// <summary>
        /// Gets the expression to order by
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Gets the sort order
        /// </summary>
        public SortOrder Order { get; }

        /// <summary>
        /// Gets the null handling
        /// </summary>
        public NullOrder NullOrder { get; }

        /// <summary>
        /// Initializes a new order by expression
        /// </summary>
        public OrderByExpression(Expression expression, SortOrder order = SortOrder.Ascending, NullOrder nullOrder = NullOrder.Last)
        {
            Expression = expression;
            Order = order;
            NullOrder = nullOrder;
        }
    }

    /// <summary>
    /// Represents the source of an INSERT statement
    /// </summary>
    public abstract class InsertSource
    {
        /// <summary>
        /// Gets the source type
        /// </summary>
        public abstract string Type { get; }
    }

    /// <summary>
    /// Represents a VALUES source for INSERT
    /// </summary>
    public sealed class ValuesInsertSource : InsertSource
    {
        /// <summary>
        /// Gets the rows of values
        /// </summary>
        public IReadOnlyList<IReadOnlyList<Expression>> Rows { get; }

        /// <summary>
        /// Initializes a new values insert source
        /// </summary>
        public ValuesInsertSource(IReadOnlyList<IReadOnlyList<Expression>> rows)
        {
            Rows = rows ?? Array.Empty<IReadOnlyList<Expression>>();
        }

        /// <summary>
        /// Gets the source type
        /// </summary>
        public override string Type => "VALUES";
    }

    /// <summary>
    /// Represents a SELECT source for INSERT
    /// </summary>
    public sealed class SelectInsertSource : InsertSource
    {
        /// <summary>
        /// Gets the select statement
        /// </summary>
        public SelectExpression Select { get; }

        /// <summary>
        /// Initializes a new select insert source
        /// </summary>
        public SelectInsertSource(SelectExpression select)
        {
            Select = select;
        }

        /// <summary>
        /// Gets the source type
        /// </summary>
        public override string Type => "SELECT";
    }
}