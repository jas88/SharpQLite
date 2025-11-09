using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Core SQL parser type definitions and enums.
    /// Provides the foundation for SQL statement parsing and AST construction in SharpQLite.
    /// </summary>

    /// <summary>
    /// SQL statement types
    /// </summary>
    public enum StatementType
    {
        /// <summary>
        /// Unknown or invalid statement
        /// </summary>
        Unknown,

        /// <summary>
        /// SELECT statement
        /// </summary>
        Select,

        /// <summary>
        /// INSERT statement
        /// </summary>
        Insert,

        /// <summary>
        /// UPDATE statement
        /// </summary>
        Update,

        /// <summary>
        /// DELETE statement
        /// </summary>
        Delete,

        /// <summary>
        /// CREATE TABLE statement
        /// </summary>
        CreateTable,

        /// <summary>
        /// CREATE INDEX statement
        /// </summary>
        CreateIndex,

        /// <summary>
        /// CREATE VIEW statement
        /// </summary>
        CreateView,

        /// <summary>
        /// CREATE TRIGGER statement
        /// </summary>
        CreateTrigger,

        /// <summary>
        /// DROP TABLE statement
        /// </summary>
        DropTable,

        /// <summary>
        /// DROP INDEX statement
        /// </summary>
        DropIndex,

        /// <summary>
        /// DROP VIEW statement
        /// </summary>
        DropView,

        /// <summary>
        /// DROP TRIGGER statement
        /// </summary>
        DropTrigger,

        /// <summary>
        /// ALTER TABLE statement
        /// </summary>
        AlterTable,

        /// <summary>
        /// BEGIN TRANSACTION statement
        /// </summary>
        BeginTransaction,

        /// <summary>
        /// COMMIT statement
        /// </summary>
        Commit,

        /// <summary>
        /// ROLLBACK statement
        /// </summary>
        Rollback,

        /// <summary>
        /// PRAGMA statement
        /// </summary>
        Pragma,

        /// <summary>
        /// EXPLAIN statement
        /// </summary>
        Explain,

        /// <summary>
        /// ANALYZE statement
        /// </summary>
        Analyze,

        /// <summary>
        /// VACUUM statement
        /// </summary>
        Vacuum,

        /// <summary>
        /// ATTACH statement
        /// </summary>
        Attach,

        /// <summary>
        /// DETACH statement
        /// </summary>
        Detach,

        /// <summary>
        /// REINDEX statement
        /// </summary>
        Reindex
    }

    /// <summary>
    /// SQL token types
    /// </summary>
    public enum TokenType
    {
        /// <summary>
        /// End of input
        /// </summary>
        Eof,

        /// <summary>
        /// Identifier (table name, column name, etc.)
        /// </summary>
        Identifier,

        /// <summary>
        /// String literal
        /// </summary>
        String,

        /// <summary>
        /// Numeric literal
        /// </summary>
        Number,

        // DDL Keywords
        Create, Table, Index, View, Trigger, Drop, Alter, Rename, Add, Column, To,

        // DML Keywords
        Select, From, Where, Insert, Into, Values, Update, Set, Delete,

        // Join Keywords
        Join, Inner, Left, Right, Full, Outer, On, Using,

        // Query Clauses
        Group, By, Having, Order, Limit, Offset, Union, All, Distinct, As,

        // Data Types
        Integer, Int, SmallInt, BigInt, Text, Real, Numeric, Blob,

        // Constraints
        Null, Not, Primary, Key, Foreign, References, Check, Default, Unique, Autoincrement,

        // Transaction Control
        Begin, Transaction, Commit, Rollback, Savepoint, Release,

        // Pragmas and Utilities
        Pragma, Explain, Analyze, Vacuum, Attach, Detach, Reindex,

        // Logical Operators
        And, Or, In, Exists, Between, Like, Glob, Regexp, Match, Is,

        // Case Expression
        Case, When, Then, Else, End, If,

        // NULL handling
        Nulls, First, Last,

        // Aggregate Functions
        Count, Sum, Avg, Min, Max, Total, GroupConcat,

        // Scalar Functions
        Abs, Length, Lower, Upper, Substr, Coalesce, IfNull, NullIf, Random, Round,

        // Window Functions
        Over, Partition, Window, Rows, Range, Unbounded, Preceding, Following, Current, Row,

        // Comparison Operators
        Equal, NotEqual, LessThan, GreaterThan, LessThanOrEqual, GreaterThanOrEqual,

        // Arithmetic Operators
        Plus, Minus, Asterisk, Slash, Percent, Concat, Arrow,

        // Logical Keywords (separate from operators)
        AndKeyword, OrKeyword, NotKeyword,

        // Punctuation
        LeftParen, RightParen, Comma, Semicolon, Dot, Colon, Question, Bang,
        Ampersand, Pipe, Caret, Tilde,
        LeftBracket, RightBracket, LeftBrace, RightBrace,

        // Comments
        LineComment, BlockComment
    }

    /// <summary>
    /// Parse error types
    /// </summary>
    public enum ParseErrorType
    {
        /// <summary>
        /// Unexpected character or token
        /// </summary>
        UnexpectedCharacter,

        /// <summary>
        /// Unterminated string literal
        /// </summary>
        UnterminatedString,

        /// <summary>
        /// Unterminated comment
        /// </summary>
        UnterminatedComment,

        /// <summary>
        /// Invalid numeric literal
        /// </summary>
        InvalidNumber,

        /// <summary>
        /// Expected token not found
        /// </summary>
        ExpectedToken,

        /// <summary>
        /// Invalid syntax
        /// </summary>
        InvalidSyntax,

        /// <summary>
        /// Identifier too long
        /// </summary>
        IdentifierTooLong,

        /// <summary>
        /// String literal too long
        /// </summary>
        StringTooLong,

        /// <summary>
        /// Invalid identifier
        /// </summary>
        InvalidIdentifier,

        /// <summary>
        /// Duplicate column name
        /// </summary>
        DuplicateColumn,

        /// <summary>
        /// Unknown column or table
        /// </summary>
        UnknownObject,

        /// <summary>
        /// Type mismatch
        /// </summary>
        TypeMismatch,

        /// <summary>
        /// Function not found
        /// </summary>
        FunctionNotFound,

        /// <summary>
        /// Wrong number of function arguments
        /// </summary>
        WrongArgumentCount,

        /// <summary>
        /// Aggregate function in invalid context
        /// </summary>
        InvalidAggregateUsage,

        /// <summary>
        /// Window function in invalid context
        /// </summary>
        InvalidWindowUsage,

        /// <summary>
        /// Subquery in invalid context
        /// </summary>
        InvalidSubqueryUsage,

        /// <summary>
        /// Recursive CTE
        /// </summary>
        RecursiveCte,

        /// <summary>
        /// Multiple primary keys
        /// </summary>
        MultiplePrimaryKeys,

        /// <summary>
        /// Invalid constraint
        /// </summary>
        InvalidConstraint
    }

    /// <summary>
    /// Join types
    /// </summary>
    public enum JoinType
    {
        /// <summary>
        /// INNER JOIN
        /// </summary>
        Inner,

        /// <summary>
        /// LEFT JOIN
        /// </summary>
        Left,

        /// <summary>
        /// RIGHT JOIN
        /// </summary>
        Right,

        /// <summary>
        /// FULL OUTER JOIN
        /// </summary>
        Full,

        /// <summary>
        /// CROSS JOIN
        /// </summary>
        Cross,

        /// <summary>
        /// NATURAL JOIN
        /// </summary>
        Natural
    }

    /// <summary>
    /// Expression types
    /// </summary>
    public enum ExpressionType
    {
        /// <summary>
        /// Literal value (string, number, null)
        /// </summary>
        Literal,

        /// <summary>
        /// Column reference
        /// </summary>
        Column,

        /// <summary>
        /// Function call
        /// </summary>
        Function,

        /// <summary>
        /// Unary operation (NOT, -, +)
        /// </summary>
        Unary,

        /// <summary>
        /// Binary operation (+, -, *, /, etc.)
        /// </summary>
        Binary,

        /// <summary>
        /// Subquery
        /// </summary>
        Subquery,

        /// <summary>
        /// CASE expression
        /// </summary>
        Case,

        /// <summary>
        /// Parameter binding
        /// </summary>
        Parameter,

        /// <summary>
        /// List of values (IN clause)
        /// </summary>
        ValueList,

        /// <summary>
        /// Window function call
        /// </summary>
        WindowFunction,

        /// <summary>
        /// Aggregate function call
        /// </summary>
        Aggregate,

        /// <summary>
        /// CAST expression
        /// </summary>
        Cast,

        /// <summary>
        /// EXISTS expression
        /// </summary>
        Exists,

        /// <summary>
        /// BETWEEN expression
        /// </summary>
        Between,

        /// <summary>
        /// LIKE expression
        /// </summary>
        Like
    }

    /// <summary>
    /// Data types for SQLite
    /// </summary>
    public enum DataType
    {
        /// <summary>
        /// NULL value
        /// </summary>
        Null,

        /// <summary>
        /// INTEGER (64-bit signed integer)
        /// </summary>
        Integer,

        /// <summary>
        /// TEXT (UTF-8 string)
        /// </summary>
        Text,

        /// <summary>
        /// REAL (8-byte IEEE floating point)
        /// </summary>
        Real,

        /// <summary>
        /// BLOB (binary data)
        /// </summary>
        Blob
    }

    /// <summary>
    /// Type affinity in SQLite
    /// </summary>
    public enum TypeAffinity
    {
        /// <summary>
        /// No particular affinity
        /// </summary>
        None,

        /// <summary>
        /// TEXT affinity
        /// </summary>
        Text,

        /// <summary>
        /// NUMERIC affinity
        /// </summary>
        Numeric,

        /// <summary>
        /// INTEGER affinity
        /// </summary>
        Integer,

        /// <summary>
        /// REAL affinity
        /// </summary>
        Real,

        /// <summary>
        /// BLOB affinity
        /// </summary>
        Blob
    }

    /// <summary>
    /// Sort order
    /// </summary>
    public enum SortOrder
    {
        /// <summary>
        /// Ascending order
        /// </summary>
        Ascending,

        /// <summary>
        /// Descending order
        /// </summary>
        Descending
    }

    /// <summary>
    /// Null handling in sorting
    /// </summary>
    public enum NullOrder
    {
        /// <summary>
        /// NULLs first
        /// </summary>
        First,

        /// <summary>
        /// NULLs last
        /// </summary>
        Last
    }

    /// <summary>
    /// Conflict resolution actions
    /// </summary>
    public enum ConflictAction
    {
        /// <summary>
        /// Rollback the transaction
        /// </summary>
        Rollback,

        /// <summary>
        /// Abort the statement
        /// </summary>
        Abort,

        /// <summary>
        /// Fail the statement
        /// </summary>
        Fail,

        /// <summary>
        /// Ignore the row
        /// </summary>
        Ignore,

        /// <summary>
        /// Replace the row
        /// </summary>
        Replace
    }

    /// <summary>
    /// Represents a SQL token with position information
    /// </summary>
    public sealed class SqlToken
    {
        /// <summary>
        /// Gets the token type
        /// </summary>
        public TokenType Type { get; }

        /// <summary>
        /// Gets the token text value
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// Gets the line number where the token starts
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// Gets the column number where the token starts
        /// </summary>
        public int Column { get; }

        /// <summary>
        /// Gets the character position where the token starts
        /// </summary>
        public int Position { get; }

        /// <summary>
        /// Initializes a new SQL token
        /// </summary>
        public SqlToken(TokenType type, string text, int line, int column, int position)
        {
            Type = type;
            Text = text ?? string.Empty;
            Line = line;
            Column = column;
            Position = position;
        }

        /// <summary>
        /// Creates an EOF token
        /// </summary>
        public static SqlToken Eof() => new SqlToken(TokenType.Eof, string.Empty, 0, 0, 0);

        /// <summary>
        /// Returns a string representation of the token
        /// </summary>
        public override string ToString()
        {
            return Type == TokenType.Eof ? "EOF" : $"{Type}: {Text}";
        }
    }

    /// <summary>
    /// Represents a parse error with location information
    /// </summary>
    public sealed class SqlParseError
    {
        /// <summary>
        /// Gets the error type
        /// </summary>
        public ParseErrorType Type { get; }

        /// <summary>
        /// Gets the error message
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// Gets the line number where the error occurred
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// Gets the column number where the error occurred
        /// </summary>
        public int Column { get; }

        /// <summary>
        /// Gets the character position where the error occurred
        /// </summary>
        public int Position { get; }

        /// <summary>
        /// Initializes a new parse error
        /// </summary>
        public SqlParseError(ParseErrorType type, string message, int line, int column, int position)
        {
            Type = type;
            Message = message ?? string.Empty;
            Line = line;
            Column = column;
            Position = position;
        }

        /// <summary>
        /// Returns a string representation of the error
        /// </summary>
        public override string ToString()
        {
            return $"Parse error at line {Line}, column {Column}: {Message}";
        }
    }

    /// <summary>
    /// Base class for all SQL statement nodes
    /// </summary>
    public abstract class SqlStatement
    {
        /// <summary>
        /// Gets the statement type
        /// </summary>
        public StatementType Type { get; }

        /// <summary>
        /// Gets the tokens that make up this statement
        /// </summary>
        public IReadOnlyList<SqlToken> Tokens { get; }

        /// <summary>
        /// Gets the start position of the statement
        /// </summary>
        public int StartPosition { get; }

        /// <summary>
        /// Gets the end position of the statement
        /// </summary>
        public int EndPosition { get; }

        /// <summary>
        /// Initializes a new SQL statement
        /// </summary>
        protected SqlStatement(StatementType type, IReadOnlyList<SqlToken> tokens, int startPosition, int endPosition)
        {
            Type = type;
            Tokens = tokens ?? Array.Empty<SqlToken>();
            StartPosition = startPosition;
            EndPosition = endPosition;
        }

        /// <summary>
        /// Accepts a visitor for the statement
        /// </summary>
        public abstract TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor);
    }

    /// <summary>
    /// Interface for SQL statement visitors
    /// </summary>
    /// <typeparam name="TResult">The return type of the visitor</typeparam>
    public interface ISqlStatementVisitor<TResult>
    {
        /// <summary>
        /// Visits a SELECT statement
        /// </summary>
        TResult VisitSelectStatement(SelectStatement statement);

        /// <summary>
        /// Visits an INSERT statement
        /// </summary>
        TResult VisitInsertStatement(InsertStatement statement);

        /// <summary>
        /// Visits an UPDATE statement
        /// </summary>
        TResult VisitUpdateStatement(UpdateStatement statement);

        /// <summary>
        /// Visits a DELETE statement
        /// </summary>
        TResult VisitDeleteStatement(DeleteStatement statement);

        /// <summary>
        /// Visits a CREATE TABLE statement
        /// </summary>
        TResult VisitCreateTableStatement(CreateTableStatement statement);

        /// <summary>
        /// Visits a DROP TABLE statement
        /// </summary>
        TResult VisitDropTableStatement(DropTableStatement statement);

        /// <summary>
        /// Visits a CREATE INDEX statement
        /// </summary>
        TResult VisitCreateIndexStatement(CreateIndexStatement statement);

        /// <summary>
        /// Visits a DROP INDEX statement
        /// </summary>
        TResult VisitDropIndexStatement(DropIndexStatement statement);

        /// <summary>
        /// Visits an ALTER TABLE statement
        /// </summary>
        TResult VisitAlterTableStatement(AlterTableStatement statement);

        /// <summary>
        /// Visits a BEGIN TRANSACTION statement
        /// </summary>
        TResult VisitBeginTransactionStatement(BeginTransactionStatement statement);

        /// <summary>
        /// Visits a COMMIT statement
        /// </summary>
        TResult VisitCommitStatement(CommitStatement statement);

        /// <summary>
        /// Visits a ROLLBACK statement
        /// </summary>
        TResult VisitRollbackStatement(RollbackStatement statement);

        /// <summary>
        /// Visits a PRAGMA statement
        /// </summary>
        TResult VisitPragmaStatement(PragmaStatement statement);
    }

    // Forward declarations for statement types
    public class SelectStatement : SqlStatement
    {
        public SelectExpression SelectExpression { get; }
        
        public SelectStatement(SelectExpression selectExpression, IReadOnlyList<SqlToken> tokens, int startPosition, int endPosition)
            : base(StatementType.Select, tokens, startPosition, endPosition)
        {
            SelectExpression = selectExpression;
        }

        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitSelectStatement(this);
        }
    }

    public class InsertStatement : SqlStatement
    {
        public string TableName { get; }
        public IReadOnlyList<string> Columns { get; }
        public InsertSource Source { get; }
        
        public InsertStatement(string tableName, IReadOnlyList<string> columns, InsertSource source, 
            IReadOnlyList<SqlToken> tokens, int startPosition, int endPosition)
            : base(StatementType.Insert, tokens, startPosition, endPosition)
        {
            TableName = tableName;
            Columns = columns ?? Array.Empty<string>();
            Source = source;
        }

        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitInsertStatement(this);
        }
    }

    public class UpdateStatement : SqlStatement
    {
        public string TableName { get; }
        public IReadOnlyList<Assignment> Assignments { get; }
        public Expression WhereClause { get; }
        
        public UpdateStatement(string tableName, IReadOnlyList<Assignment> assignments, Expression whereClause,
            IReadOnlyList<SqlToken> tokens, int startPosition, int endPosition)
            : base(StatementType.Update, tokens, startPosition, endPosition)
        {
            TableName = tableName;
            Assignments = assignments ?? Array.Empty<Assignment>();
            WhereClause = whereClause;
        }

        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitUpdateStatement(this);
        }
    }

    public class DeleteStatement : SqlStatement
    {
        public string TableName { get; }
        public Expression WhereClause { get; }
        
        public DeleteStatement(string tableName, Expression whereClause,
            IReadOnlyList<SqlToken> tokens, int startPosition, int endPosition)
            : base(StatementType.Delete, tokens, startPosition, endPosition)
        {
            TableName = tableName;
            WhereClause = whereClause;
        }

        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitDeleteStatement(this);
        }
    }

    // Additional statement types will be defined in subsequent files
    // This is a basic structure to get started
}