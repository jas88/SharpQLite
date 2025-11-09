using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Represents a CREATE TABLE statement
    /// </summary>
    public sealed class CreateTableStatement : SqlStatement
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets the table definition type
        /// </summary>
        public CreateTableType TableType { get; }

        /// <summary>
        /// Gets the column definitions
        /// </summary>
        public IReadOnlyList<ColumnDefinition> Columns { get; }

        /// <summary>
        /// Gets the table constraints
        /// </summary>
        public IReadOnlyList<TableConstraint> Constraints { get; }

        /// <summary>
        /// Gets the SELECT expression (for CREATE TABLE ... AS SELECT)
        /// </summary>
        public SelectExpression SelectExpression { get; }

        /// <summary>
        /// Gets whether to create the table if it doesn't exist
        /// </summary>
        public bool IfNotExists { get; }

        /// <summary>
        /// Gets whether this is a temporary table
        /// </summary>
        public bool IsTemporary { get; }

        /// <summary>
        /// Initializes a new CREATE TABLE statement
        /// </summary>
        public CreateTableStatement(
            string tableName,
            string databaseName,
            CreateTableType tableType,
            IReadOnlyList<ColumnDefinition> columns,
            IReadOnlyList<TableConstraint> constraints,
            SelectExpression selectExpression,
            bool ifNotExists,
            bool isTemporary,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.CreateTable, tokens, startPosition, endPosition)
        {
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            DatabaseName = databaseName;
            TableType = tableType;
            Columns = columns ?? Array.Empty<ColumnDefinition>();
            Constraints = constraints ?? Array.Empty<TableConstraint>();
            SelectExpression = selectExpression;
            IfNotExists = ifNotExists;
            IsTemporary = isTemporary;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitCreateTableStatement(this);
        }
    }

    /// <summary>
    /// Types of CREATE TABLE statements
    /// </summary>
    public enum CreateTableType
    {
        /// <summary>
        /// Standard CREATE TABLE with column definitions
        /// </summary>
        Standard,

        /// <summary>
        /// CREATE TABLE ... AS SELECT
        /// </summary>
        AsSelect,

        /// <summary>
        /// CREATE TABLE ... LIKE other_table
        /// </summary>
        Like
    }

    /// <summary>
    /// Represents a column definition in CREATE TABLE
    /// </summary>
    public sealed class ColumnDefinition
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the column type (may be null for SQLite's dynamic typing)
        /// </summary>
        public string Type { get; }

        /// <summary>
        /// Gets the column constraints
        /// </summary>
        public IReadOnlyList<ColumnConstraint> Constraints { get; }

        /// <summary>
        /// Initializes a new column definition
        /// </summary>
        public ColumnDefinition(string name, string type, IReadOnlyList<ColumnConstraint> constraints)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Type = type;
            Constraints = constraints ?? Array.Empty<ColumnConstraint>();
        }

        /// <summary>
        /// Gets whether this column is a primary key
        /// </summary>
        public bool IsPrimaryKey => Constraints.Any(c => c.Type == ConstraintType.PrimaryKey);

        /// <summary>
        /// Gets whether this column is NOT NULL
        /// </summary>
        public bool IsNotNull => Constraints.Any(c => c.Type == ConstraintType.NotNull);

        /// <summary>
        /// Gets whether this column is UNIQUE
        /// </summary>
        public bool IsUnique => Constraints.Any(c => c.Type == ConstraintType.Unique);

        /// <summary>
        /// Gets the default value (may be null)
        /// </summary>
        public Expression DefaultValue => Constraints
            .FirstOrDefault(c => c.Type == ConstraintType.Default)?.Value;
    }

    /// <summary>
    /// Represents a column constraint
    /// </summary>
    public sealed class ColumnConstraint
    {
        /// <summary>
        /// Gets the constraint type
        /// </summary>
        public ConstraintType Type { get; }

        /// <summary>
        /// Gets the constraint name (may be null)
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the constraint value (for DEFAULT, CHECK, etc.)
        /// </summary>
        public Expression Value { get; }

        /// <summary>
        /// Gets the conflict resolution action
        /// </summary>
        public ConflictAction? ConflictAction { get; }

        /// <summary>
        /// Gets the autoincrement flag (for PRIMARY KEY)
        /// </summary>
        public bool AutoIncrement { get; }

        /// <summary>
        /// Gets the sort order (for PRIMARY KEY)
        /// </summary>
        public SortOrder? SortOrder { get; }

        /// <summary>
        /// Gets the referenced table (for FOREIGN KEY)
        /// </summary>
        public string ReferencedTable { get; }

        /// <summary>
        /// Gets the referenced columns (for FOREIGN KEY)
        /// </summary>
        public IReadOnlyList<string> ReferencedColumns { get; }

        /// <summary>
        /// Gets the foreign key actions
        /// </summary>
        public IReadOnlyList<ForeignKeyAction> ForeignKeyActions { get; }

        /// <summary>
        /// Initializes a new column constraint
        /// </summary>
        public ColumnConstraint(
            ConstraintType type,
            string name = null,
            Expression value = null,
            ConflictAction? conflictAction = null,
            bool autoIncrement = false,
            SortOrder? sortOrder = null,
            string referencedTable = null,
            IReadOnlyList<string> referencedColumns = null,
            IReadOnlyList<ForeignKeyAction> foreignKeyActions = null)
        {
            Type = type;
            Name = name;
            Value = value;
            ConflictAction = conflictAction;
            AutoIncrement = autoIncrement;
            SortOrder = sortOrder;
            ReferencedTable = referencedTable;
            ReferencedColumns = referencedColumns ?? Array.Empty<string>();
            ForeignKeyActions = foreignKeyActions ?? Array.Empty<ForeignKeyAction>();
        }
    }

    /// <summary>
    /// Represents a table constraint
    /// </summary>
    public sealed class TableConstraint
    {
        /// <summary>
        /// Gets the constraint type
        /// </summary>
        public ConstraintType Type { get; }

        /// <summary>
        /// Gets the constraint name (may be null)
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the constraint columns
        /// </summary>
        public IReadOnlyList<string> Columns { get; }

        /// <summary>
        /// Gets the conflict resolution action
        /// </summary>
        public ConflictAction? ConflictAction { get; }

        /// <summary>
        /// Gets the constraint value (for CHECK)
        /// </summary>
        public Expression Value { get; }

        /// <summary>
        /// Gets the referenced table (for FOREIGN KEY)
        /// </summary>
        public string ReferencedTable { get; }

        /// <summary>
        /// Gets the referenced columns (for FOREIGN KEY)
        /// </summary>
        public IReadOnlyList<string> ReferencedColumns { get; }

        /// <summary>
        /// Gets the foreign key actions
        /// </summary>
        public IReadOnlyList<ForeignKeyAction> ForeignKeyActions { get; }

        /// <summary>
        /// Initializes a new table constraint
        /// </summary>
        public TableConstraint(
            ConstraintType type,
            string name = null,
            IReadOnlyList<string> columns = null,
            ConflictAction? conflictAction = null,
            Expression value = null,
            string referencedTable = null,
            IReadOnlyList<string> referencedColumns = null,
            IReadOnlyList<ForeignKeyAction> foreignKeyActions = null)
        {
            Type = type;
            Name = name;
            Columns = columns ?? Array.Empty<string>();
            ConflictAction = conflictAction;
            Value = value;
            ReferencedTable = referencedTable;
            ReferencedColumns = referencedColumns ?? Array.Empty<string>();
            ForeignKeyActions = foreignKeyActions ?? Array.Empty<ForeignKeyAction>();
        }
    }

    /// <summary>
    /// Constraint types
    /// </summary>
    public enum ConstraintType
    {
        /// <summary>
        /// PRIMARY KEY constraint
        /// </summary>
        PrimaryKey,

        /// <summary>
        /// NOT NULL constraint
        /// </summary>
        NotNull,

        /// <summary>
        /// UNIQUE constraint
        /// </summary>
        Unique,

        /// <summary>
        /// CHECK constraint
        /// </summary>
        Check,

        /// <summary>
        /// DEFAULT constraint
        /// </summary>
        Default,

        /// <summary>
        /// COLLATE constraint
        /// </summary>
        Collate,

        /// <summary>
        /// FOREIGN KEY constraint
        /// </summary>
        ForeignKey,

        /// <summary>
        /// Generated column constraint
        /// </summary>
        Generated
    }

    /// <summary>
    /// Represents a foreign key action
    /// </summary>
    public sealed class ForeignKeyAction
    {
        /// <summary>
        /// Gets the action type
        /// </summary>
        public ForeignKeyActionType Type { get; }

        /// <summary>
        /// Gets the action
        /// </summary>
        public ConflictAction Action { get; }

        /// <summary>
        /// Initializes a new foreign key action
        /// </summary>
        public ForeignKeyAction(ForeignKeyActionType type, ConflictAction action)
        {
            Type = type;
            Action = action;
        }
    }

    /// <summary>
    /// Foreign key action types
    /// </summary>
    public enum ForeignKeyActionType
    {
        /// <summary>
        /// ON DELETE action
        /// </summary>
        OnDelete,

        /// <summary>
        /// ON UPDATE action
        /// </summary>
        OnUpdate,

        /// <summary>
        /// ON MATCH action
        /// </summary>
        OnMatch
    }

    /// <summary>
    /// Represents a DROP TABLE statement
    /// </summary>
    public sealed class DropTableStatement : SqlStatement
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets whether to drop the table only if it exists
        /// </summary>
        public bool IfExists { get; }

        /// <summary>
        /// Initializes a new DROP TABLE statement
        /// </summary>
        public DropTableStatement(
            string tableName,
            string databaseName,
            bool ifExists,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.DropTable, tokens, startPosition, endPosition)
        {
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            DatabaseName = databaseName;
            IfExists = ifExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitDropTableStatement(this);
        }
    }

    /// <summary>
    /// Represents a CREATE INDEX statement
    /// </summary>
    public sealed class CreateIndexStatement : SqlStatement
    {
        /// <summary>
        /// Gets the index name
        /// </summary>
        public string IndexName { get; }

        /// <summary>
        /// Gets whether the index is unique
        /// </summary>
        public bool IsUnique { get; }

        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the indexed columns
        /// </summary>
        public IReadOnlyList<IndexedColumn> Columns { get; }

        /// <summary>
        /// Gets the WHERE clause (for partial indexes)
        /// </summary>
        public Expression WhereClause { get; }

        /// <summary>
        /// Gets whether to create the index only if it doesn't exist
        /// </summary>
        public bool IfNotExists { get; }

        /// <summary>
        /// Initializes a new CREATE INDEX statement
        /// </summary>
        public CreateIndexStatement(
            string indexName,
            bool isUnique,
            string tableName,
            IReadOnlyList<IndexedColumn> columns,
            Expression whereClause,
            bool ifNotExists,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.CreateIndex, tokens, startPosition, endPosition)
        {
            IndexName = indexName ?? throw new ArgumentNullException(nameof(indexName));
            IsUnique = isUnique;
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            Columns = columns ?? throw new ArgumentNullException(nameof(columns));
            WhereClause = whereClause;
            IfNotExists = ifNotExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitCreateIndexStatement(this);
        }
    }

    /// <summary>
    /// Represents an indexed column
    /// </summary>
    public sealed class IndexedColumn
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string ColumnName { get; }

        /// <summary>
        /// Gets the sort order
        /// </summary>
        public SortOrder SortOrder { get; }

        /// <summary>
        /// Gets the collation name (may be null)
        /// </summary>
        public string Collation { get; }

        /// <summary>
        /// Initializes a new indexed column
        /// </summary>
        public IndexedColumn(string columnName, SortOrder sortOrder = SortOrder.Ascending, string collation = null)
        {
            ColumnName = columnName ?? throw new ArgumentNullException(nameof(columnName));
            SortOrder = sortOrder;
            Collation = collation;
        }
    }

    /// <summary>
    /// Represents a DROP INDEX statement
    /// </summary>
    public sealed class DropIndexStatement : SqlStatement
    {
        /// <summary>
        /// Gets the index name
        /// </summary>
        public string IndexName { get; }

        /// <summary>
        /// Gets whether to drop the index only if it exists
        /// </summary>
        public bool IfExists { get; }

        /// <summary>
        /// Initializes a new DROP INDEX statement
        /// </summary>
        public DropIndexStatement(
            string indexName,
            bool ifExists,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.DropIndex, tokens, startPosition, endPosition)
        {
            IndexName = indexName ?? throw new ArgumentNullException(nameof(indexName));
            IfExists = ifExists;
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitDropIndexStatement(this);
        }
    }

    /// <summary>
    /// Represents an ALTER TABLE statement
    /// </summary>
    public sealed class AlterTableStatement : SqlStatement
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the database name (may be null)
        /// </summary>
        public string DatabaseName { get; }

        /// <summary>
        /// Gets the alter operation
        /// </summary>
        public AlterTableOperation Operation { get; }

        /// <summary>
        /// Initializes a new ALTER TABLE statement
        /// </summary>
        public AlterTableStatement(
            string tableName,
            string databaseName,
            AlterTableOperation operation,
            IReadOnlyList<SqlToken> tokens,
            int startPosition,
            int endPosition)
            : base(StatementType.AlterTable, tokens, startPosition, endPosition)
        {
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            DatabaseName = databaseName;
            Operation = operation ?? throw new ArgumentNullException(nameof(operation));
        }

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(ISqlStatementVisitor<TResult> visitor)
        {
            return visitor.VisitAlterTableStatement(this);
        }
    }

    /// <summary>
    /// Base class for ALTER TABLE operations
    /// </summary>
    public abstract class AlterTableOperation
    {
        /// <summary>
        /// Gets the operation type
        /// </summary>
        public abstract AlterTableOperationType Type { get; }
    }

    /// <summary>
    /// ALTER TABLE operation types
    /// </summary>
    public enum AlterTableOperationType
    {
        /// <summary>
        /// RENAME TABLE operation
        /// </summary>
        RenameTable,

        /// <summary>
        /// ADD COLUMN operation
        /// </summary>
        AddColumn,

        /// <summary>
        /// RENAME COLUMN operation
        /// </summary>
        RenameColumn,

        /// <summary>
        /// DROP COLUMN operation
        /// </summary>
        DropColumn
    }

    /// <summary>
    /// Represents a RENAME TABLE operation
    /// </summary>
    public sealed class RenameTableOperation : AlterTableOperation
    {
        /// <summary>
        /// Gets the new table name
        /// </summary>
        public string NewTableName { get; }

        /// <summary>
        /// Initializes a new rename table operation
        /// </summary>
        public RenameTableOperation(string newTableName)
        {
            NewTableName = newTableName ?? throw new ArgumentNullException(nameof(newTableName));
        }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override AlterTableOperationType Type => AlterTableOperationType.RenameTable;
    }

    /// <summary>
    /// Represents an ADD COLUMN operation
    /// </summary>
    public sealed class AddColumnOperation : AlterTableOperation
    {
        /// <summary>
        /// Gets the column definition
        /// </summary>
        public ColumnDefinition Column { get; }

        /// <summary>
        /// Initializes a new add column operation
        /// </summary>
        public AddColumnOperation(ColumnDefinition column)
        {
            Column = column ?? throw new ArgumentNullException(nameof(column));
        }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override AlterTableOperationType Type => AlterTableOperationType.AddColumn;
    }

    /// <summary>
    /// Represents a RENAME COLUMN operation
    /// </summary>
    public sealed class RenameColumnOperation : AlterTableOperation
    {
        /// <summary>
        /// Gets the old column name
        /// </summary>
        public string OldColumnName { get; }

        /// <summary>
        /// Gets the new column name
        /// </summary>
        public string NewColumnName { get; }

        /// <summary>
        /// Initializes a new rename column operation
        /// </summary>
        public RenameColumnOperation(string oldColumnName, string newColumnName)
        {
            OldColumnName = oldColumnName ?? throw new ArgumentNullException(nameof(oldColumnName));
            NewColumnName = newColumnName ?? throw new ArgumentNullException(nameof(newColumnName));
        }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override AlterTableOperationType Type => AlterTableOperationType.RenameColumn;
    }

    /// <summary>
    /// Represents a DROP COLUMN operation
    /// </summary>
    public sealed class DropColumnOperation : AlterTableOperation
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string ColumnName { get; }

        /// <summary>
        /// Initializes a new drop column operation
        /// </summary>
        public DropColumnOperation(string columnName)
        {
            ColumnName = columnName ?? throw new ArgumentNullException(nameof(columnName));
        }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override AlterTableOperationType Type => AlterTableOperationType.DropColumn;
    }
}