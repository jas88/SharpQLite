using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Represents a BEGIN TRANSACTION statement
    /// </summary>
    public sealed class BeginTransactionStatement : SqlStatement
    {
        /// <summary>
        /// Gets the transaction type
        /// </summary>
        public TransactionType TransactionType { get; }

        /// <summary>
        /// Gets the transaction name (for named transactions)
        /// </summary>
        public string TransactionName { get; }

        /// <summary>
        /// Initializes a new BEGIN TRANSACTION statement
        /// </summary>
        public BeginTransactionStatement(
            TransactionType transactionType,
            string transactionName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.BeginTransaction, tokens, startPosition, endPosition)
        {
            TransactionType = transactionType;
            TransactionName = transactionName;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitBeginTransactionStatement(this);
        }
    }

    /// <summary>
    /// Transaction types
    /// </summary>
    public enum TransactionType
    {
        /// <summary>
        /// DEFERRED transaction (default)
        /// </summary>
        Deferred,

        /// <summary>
        /// IMMEDIATE transaction
        /// </summary>
        Immediate,

        /// <summary>
        /// EXCLUSIVE transaction
        /// </summary>
        Exclusive,

        /// <summary>
        /// Unspecified transaction type
        /// </summary>
        None
    }

    /// <summary>
    /// Represents a COMMIT statement
    /// </summary>
    public sealed class CommitStatement : SqlStatement
    {
        /// <summary>
        /// Gets the transaction name (for named transactions)
        /// </summary>
        public string TransactionName { get; }

        /// <summary>
        /// Initializes a new COMMIT statement
        /// </summary>
        public CommitStatement(
            string transactionName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Commit, tokens, startPosition, endPosition)
        {
            TransactionName = transactionName;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitCommitStatement(this);
        }
    }

    /// <summary>
    /// Represents a ROLLBACK statement
    /// </summary>
    public sealed class RollbackStatement : SqlStatement
    {
        /// <summary>
        /// Gets the transaction name (for named transactions)
        /// </summary>
        public string TransactionName { get; }

        /// <summary>
        /// Gets the savepoint name (for ROLLBACK TO SAVEPOINT)
        /// </summary>
        public string SavepointName { get; }

        /// <summary>
        /// Gets whether this is a ROLLBACK TO SAVEPOINT
        /// </summary>
        public bool IsToSavepoint { get; }

        /// <summary>
        /// Initializes a new ROLLBACK statement
        /// </summary>
        public RollbackStatement(
            string transactionName,
            string savepointName,
            bool isToSavepoint,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Rollback, tokens, startPosition, endPosition)
        {
            TransactionName = transactionName;
            SavepointName = savepointName;
            IsToSavepoint = isToSavepoint;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitRollbackStatement(this);
        }
    }

    /// <summary>
    /// Represents a SAVEPOINT statement
    /// </summary>
    public sealed class SavepointStatement : SqlStatement
    {
        /// <summary>
        /// Gets the savepoint name
        /// </summary>
        public string SavepointName { get; }

        /// <summary>
        /// Initializes a new SAVEPOINT statement
        /// </summary>
        public SavepointStatement(
            string savepointName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.BeginTransaction, tokens, startPosition, endPosition)
        {
            SavepointName = savepointName ?? throw new ArgumentNullException(nameof(savepointName));
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitBeginTransactionStatement(this);
        }
    }

    /// <summary>
    /// Represents a RELEASE statement
    /// </summary>
    public sealed class ReleaseStatement : SqlStatement
    {
        /// <summary>
        /// Gets the savepoint name
        /// </summary>
        public string SavepointName { get; }

        /// <summary>
        /// Initializes a new RELEASE statement
        /// </summary>
        public ReleaseStatement(
            string savepointName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Commit, tokens, startPosition, endPosition)
        {
            SavepointName = savepointName ?? throw new ArgumentNullException(nameof(savepointName));
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitCommitStatement(this);
        }
    }

    /// <summary>
    /// Represents a PRAGMA statement
    /// </summary>
    public sealed class PragmaStatement : SqlStatement
    {
        /// <summary>
        /// Gets the pragma name
        /// </summary>
        public string PragmaName { get; }

        /// <summary>
        /// Gets the pragma value (may be null for getter pragmas)
        /// </summary>
        public Expression Value { get; }

        /// <summary>
        /// Gets the schema name (may be null)
        /// </summary>
        public string SchemaName { get; }

        /// <summary>
        /// Initializes a new PRAGMA statement
        /// </summary>
        public PragmaStatement(
            string pragmaName,
            Expression value,
            string schemaName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Pragma, tokens, startPosition, endPosition)
        {
            PragmaName = pragmaName ?? throw new ArgumentNullException(nameof(pragmaName));
            Value = value;
            SchemaName = schemaName;
        }

        /// <summary>
        /// Gets whether this is a getter pragma (no value)
        /// </summary>
        public bool IsGetter => Value == null;

        /// <summary>
        /// Gets whether this is a setter pragma (has value)
        /// </summary>
        public bool IsSetter => Value != null;

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitPragmaStatement(this);
        }
    }

    /// <summary>
    /// Represents an EXPLAIN statement
    /// </summary>
    public sealed class ExplainStatement : SqlStatement
    {
        /// <summary>
        /// Gets the statement to explain
        /// </summary>
        public SqlStatement Statement { get; }

        /// <summary>
        /// Gets whether to use the query plan format
        /// </summary>
        public bool IsQueryPlan { get; }

        /// <summary>
        /// Initializes a new EXPLAIN statement
        /// </summary>
        public ExplainStatement(
            SqlStatement statement,
            bool isQueryPlan,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Explain, tokens, startPosition, endPosition)
        {
            Statement = statement ?? throw new ArgumentNullException(nameof(statement));
            IsQueryPlan = isQueryPlan;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return Statement.Accept(visitor);
        }
    }

    /// <summary>
    /// Represents an ANALYZE statement
    /// </summary>
    public sealed class AnalyzeStatement : SqlStatement
    {
        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets the table name (may be null)
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the index name (may be null)
        /// </summary>
        public string IndexName { get; }

        /// <summary>
        /// Initializes a new ANALYZE statement
        /// </summary>
        public AnalyzeStatement(
            string databaseName,
            string tableName,
            string indexName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Analyze, tokens, startPosition, endPosition)
        {
            DatabaseName = databaseName;
            TableName = tableName;
            IndexName = indexName;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Analyze doesn't modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a VACUUM statement
    /// </summary>
    public sealed class VacuumStatement : SqlStatement
    {
        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets the schema name (may be null)
        /// </summary>
        public string SchemaName { get; }

        /// <summary>
        /// Initializes a new VACUUM statement
        /// </summary>
        public VacuumStatement(
            string databaseName,
            string schemaName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Vacuum, tokens, startPosition, endPosition)
        {
            DatabaseName = databaseName;
            SchemaName = schemaName;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Vacuum doesn't modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents an ATTACH statement
    /// </summary>
    public sealed class AttachStatement : SqlStatement
    {
        /// <summary>
        /// Gets the database file path
        /// </summary>
        public Expression DatabasePath { get; }

        /// <summary>
        /// Gets the database alias
        /// </summary>
        public string DatabaseAlias { get; }

        /// <summary>
        /// Gets the password (for encrypted databases)
        /// </summary>
        public Expression Password { get; }

        /// <summary>
        /// Initializes a new ATTACH statement
        /// </summary>
        public AttachStatement(
            Expression databasePath,
            string databaseAlias,
            Expression password,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Attach, tokens, startPosition, endPosition)
        {
            DatabasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));
            DatabaseAlias = databaseAlias ?? throw new ArgumentNullException(nameof(databaseAlias));
            Password = password;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Attach doesn't modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a DETACH statement
    /// </summary>
    public sealed class DetachStatement : SqlStatement
    {
        /// <summary>
        /// Gets the database alias
        /// </summary>
        public string DatabaseAlias { get; }

        /// <summary>
        /// Initializes a new DETACH statement
        /// </summary>
        public DetachStatement(
            string databaseAlias,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Detach, tokens, startPosition, endPosition)
        {
            DatabaseAlias = databaseAlias ?? throw new ArgumentNullException(nameof(databaseAlias));
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Detach doesn't modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a REINDEX statement
    /// </summary>
    public sealed class ReindexStatement : SqlStatement
    {
        /// <summary>
        /// Gets the collation name (may be null)
        /// </summary>
        public string CollationName { get; }

        /// <summary>
        /// Gets the table name (may be null)
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the index name (may be null)
        /// </summary>
        public string IndexName { get; }

        /// <summary>
        /// Initializes a new REINDEX statement
        /// </summary>
        public ReindexStatement(
            string collationName,
            string tableName,
            string indexName,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.Reindex, tokens, startPosition, endPosition)
        {
            CollationName = collationName;
            TableName = tableName;
            IndexName = indexName;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Reindex doesn't modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a CREATE VIEW statement
    /// </summary>
    public sealed class CreateViewStatement : SqlStatement
    {
        /// <summary>
        /// Gets the view name
        /// </summary>
        public string ViewName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets the column names (may be empty)
        /// </summary>
        public IReadOnlyList<string> ColumnNames { get; }

        /// <summary>
        /// Gets the select expression
        /// </summary>
        public SelectExpression SelectExpression { get; }

        /// <summary>
        /// Gets whether to create the view only if it doesn't exist
        /// </summary>
        public bool IfNotExists { get; }

        /// <summary>
        /// Gets whether this is a temporary view
        /// </summary>
        public bool IsTemporary { get; }

        /// <summary>
        /// Initializes a new CREATE VIEW statement
        /// </summary>
        public CreateViewStatement(
            string viewName,
            string databaseName,
            IReadOnlyList<string> columnNames,
            SelectExpression selectExpression,
            bool ifNotExists,
            bool isTemporary,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.CreateView, tokens, startPosition, endPosition)
        {
            ViewName = viewName ?? throw new ArgumentNullException(nameof(viewName));
            DatabaseName = databaseName;
            ColumnNames = columnNames ?? Array.Empty<string>();
            SelectExpression = selectExpression ?? throw new ArgumentNullException(nameof(selectExpression));
            IfNotExists = ifNotExists;
            IsTemporary = isTemporary;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Create View doesn't directly modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a DROP VIEW statement
    /// </summary>
    public sealed class DropViewStatement : SqlStatement
    {
        /// <summary>
        /// Gets the view name
        /// </summary>
        public string ViewName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets whether to drop the view only if it exists
        /// </summary>
        public bool IfExists { get; }

        /// <summary>
        /// Initializes a new DROP VIEW statement
        /// </summary>
        public DropViewStatement(
            string viewName,
            string databaseName,
            bool ifExists,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.DropView, tokens, startPosition, endPosition)
        {
            ViewName = viewName ?? throw new ArgumentNullException(nameof(viewName));
            DatabaseName = databaseName;
            IfExists = ifExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Drop View doesn't directly modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Represents a CREATE TRIGGER statement
    /// </summary>
    public sealed class CreateTriggerStatement : SqlStatement
    {
        /// <summary>
        /// Gets the trigger name
        /// </summary>
        public string TriggerName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets whether this is a temporary trigger
        /// </summary>
        public bool IsTemporary { get; }

        /// <summary>
        /// Gets whether to create the trigger only if it doesn't exist
        /// </summary>
        public bool IfNotExists { get; }

        /// <summary>
        /// Gets the trigger timing (BEFORE, AFTER, INSTEAD OF)
        /// </summary>
        public TriggerTiming Timing { get; }

        /// <summary>
        /// Gets the DML operation that activates the trigger
        /// </summary>
        public TriggerDmlOperation DmlOperation { get; }

        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the column name (for UPDATE OF triggers)
        /// </summary>
        public string ColumnName { get; }

        /// <summary>
        /// Gets the WHEN clause
        /// </summary>
        public Expression WhenClause { get; }

        /// <summary>
        /// Gets the trigger statements
        /// </summary>
        public IReadOnlyList<SqlStatement> TriggerStatements { get; }

        /// <summary>
        /// Initializes a new CREATE TRIGGER statement
        /// </summary>
        public CreateTriggerStatement(
            string triggerName,
            string databaseName,
            bool isTemporary,
            bool ifNotExists,
            TriggerTiming timing,
            TriggerDmlOperation dmlOperation,
            string tableName,
            string columnName,
            Expression whenClause,
            IReadOnlyList<SqlStatement> triggerStatements,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.CreateTrigger, tokens, startPosition, endPosition)
        {
            TriggerName = triggerName ?? throw new ArgumentNullException(nameof(triggerName));
            DatabaseName = databaseName;
            IsTemporary = isTemporary;
            IfNotExists = ifNotExists;
            Timing = timing;
            DmlOperation = dmlOperation;
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            ColumnName = columnName;
            WhenClause = whenClause;
            TriggerStatements = triggerStatements ?? throw new ArgumentNullException(nameof(triggerStatements));
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Create Trigger doesn't directly modify data, so return a default value
            return default;
        }
    }

    /// <summary>
    /// Trigger timing
    /// </summary>
    public enum TriggerTiming
    {
        /// <summary>
        /// BEFORE trigger
        /// </summary>
        Before,

        /// <summary>
        /// AFTER trigger
        /// </summary>
        After,

        /// <summary>
        /// INSTEAD OF trigger
        /// </summary>
        InsteadOf
    }

    /// <summary>
    /// DML operations that can activate triggers
    /// </summary>
    public enum TriggerDmlOperation
    {
        /// <summary>
        /// DELETE operation
        /// </summary>
        Delete,

        /// <summary>
        /// INSERT operation
        /// </summary>
        Insert,

        /// <summary>
        /// UPDATE operation
        /// </summary>
        Update
    }

    /// <summary>
    /// Represents a DROP TRIGGER statement
    /// </summary>
    public sealed class DropTriggerStatement : SqlStatement
    {
        /// <summary>
        /// Gets the trigger name
        /// </summary>
        public string TriggerName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets whether to drop the trigger only if it exists
        /// </summary>
        public bool IfExists { get; }

        /// <summary>
        /// Initializes a new DROP TRIGGER statement
        /// </summary>
        public DropTriggerStatement(
            string triggerName,
            string databaseName,
            bool ifExists,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.DropTrigger, tokens, startPosition, endPosition)
        {
            TriggerName = triggerName ?? throw new ArgumentNullException(nameof(triggerName));
            DatabaseName = databaseName;
            IfExists = ifExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            // Drop Trigger doesn't directly modify data, so return a default value
            return default;
        }
    }
}