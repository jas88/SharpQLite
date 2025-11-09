using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Represents the complete database schema including tables, indexes, views, and triggers.
    /// This type provides a comprehensive view of the database structure for query planning
    /// and validation purposes.
    /// </summary>
    public sealed class DatabaseSchema
    {
        private readonly Dictionary<string, TableSchema> _tables;
        private readonly Dictionary<string, IndexSchema> _indexes;
        private readonly Dictionary<string, ViewSchema> _views;
        private readonly Dictionary<string, TriggerSchema> _triggers;
        private readonly Dictionary<string, ColumnSchema> _columns;

        /// <summary>
        /// Gets all tables in the database
        /// </summary>
        public IReadOnlyDictionary<string, TableSchema> Tables => _tables;

        /// <summary>
        /// Gets all indexes in the database
        /// </summary>
        public IReadOnlyDictionary<string, IndexSchema> Indexes => _indexes;

        /// <summary>
        /// Gets all views in the database
        /// </summary>
        public IReadOnlyDictionary<string, ViewSchema> Views => _views;

        /// <summary>
        /// Gets all triggers in the database
        /// </summary>
        public IReadOnlyDictionary<string, TriggerSchema> Triggers => _triggers;

        /// <summary>
        /// Gets all columns across all tables
        /// </summary>
        public IReadOnlyDictionary<string, ColumnSchema> Columns => _columns;

        /// <summary>
        /// Initializes a new database schema
        /// </summary>
        public DatabaseSchema()
        {
            _tables = new Dictionary<string, TableSchema>(StringComparer.OrdinalIgnoreCase);
            _indexes = new Dictionary<string, IndexSchema>(StringComparer.OrdinalIgnoreCase);
            _views = new Dictionary<string, ViewSchema>(StringComparer.OrdinalIgnoreCase);
            _triggers = new Dictionary<string, TriggerSchema>(StringComparer.OrdinalIgnoreCase);
            _columns = new Dictionary<string, ColumnSchema>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Adds a table to the schema
        /// </summary>
        /// <param name="table">The table schema to add</param>
        public void AddTable(TableSchema table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            _tables[table.Name] = table;

            // Add columns to the global column dictionary
            foreach (var column in table.Columns)
            {
                var key = $"{table.Name}.{column.Name}";
                _columns[key] = column;
            }
        }

        /// <summary>
        /// Adds an index to the schema
        /// </summary>
        /// <param name="index">The index schema to add</param>
        public void AddIndex(IndexSchema index)
        {
            if (index == null) throw new ArgumentNullException(nameof(index));
            _indexes[index.Name] = index;
        }

        /// <summary>
        /// Adds a view to the schema
        /// </summary>
        /// <param name="view">The view schema to add</param>
        public void AddView(ViewSchema view)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            _views[view.Name] = view;
        }

        /// <summary>
        /// Adds a trigger to the schema
        /// </summary>
        /// <param name="trigger">The trigger schema to add</param>
        public void AddTrigger(TriggerSchema trigger)
        {
            if (trigger == null) throw new ArgumentNullException(nameof(trigger));
            _triggers[trigger.Name] = trigger;
        }

        /// <summary>
        /// Gets a table by name
        /// </summary>
        /// <param name="tableName">The table name</param>
        /// <returns>The table schema or null if not found</returns>
        public TableSchema? GetTable(string tableName)
        {
            _tables.TryGetValue(tableName, out var table);
            return table;
        }

        /// <summary>
        /// Gets a column by table and column name
        /// </summary>
        /// <param name="tableName">The table name</param>
        /// <param name="columnName">The column name</param>
        /// <returns>The column schema or null if not found</returns>
        public ColumnSchema? GetColumn(string tableName, string columnName)
        {
            var key = $"{tableName}.{columnName}";
            _columns.TryGetValue(key, out var column);
            return column;
        }

        /// <summary>
        /// Gets the schema version
        /// </summary>
        public uint Version { get; set; }

        /// <summary>
        /// Gets the schema creation timestamp
        /// </summary>
        public DateTime CreatedAt { get; } = DateTime.UtcNow;

        /// <summary>
        /// Gets or sets the schema last modified timestamp
        /// </summary>
        public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Represents table statistics for query optimization
    /// </summary>
    public sealed class TableStatistics
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; init; } = string.Empty;

        /// <summary>
        /// Gets the estimated number of rows in the table
        /// </summary>
        public long EstimatedRowCount { get; init; }

        /// <summary>
        /// Gets the average row size in bytes
        /// </summary>
        public double AverageRowSize { get; init; }

        /// <summary>
        /// Gets the number of pages used by the table
        /// </summary>
        public int PageCount { get; init; }

        /// <summary>
        /// Gets the number of overflow pages
        /// </summary>
        public int OverflowPageCount { get; init; }

        /// <summary>
        /// Gets the table's depth in the B-tree (for large tables)
        /// </summary>
        public int BTreeDepth { get; init; }

        /// <summary>
        /// Gets column-level statistics
        /// </summary>
        public IReadOnlyDictionary<string, ColumnStatistics> ColumnStatistics { get; init; } = 
            new Dictionary<string, ColumnStatistics>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets when the statistics were last updated
        /// </summary>
        public DateTime LastUpdated { get; init; } = DateTime.UtcNow;

        /// <summary>
        /// Gets whether the statistics are up to date
        /// </summary>
        public bool IsCurrent => DateTime.UtcNow - LastUpdated < TimeSpan.FromHours(1);
    }

    /// <summary>
    /// Represents column-level statistics
    /// </summary>
    public sealed class ColumnStatistics
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string ColumnName { get; init; } = string.Empty;

        /// <summary>
        /// Gets the number of distinct values
        /// </summary>
        public long DistinctCount { get; init; }

        /// <summary>
        /// Gets the number of null values
        /// </summary>
        public long NullCount { get; init; }

        /// <summary>
        /// Gets the minimum value (for numeric and text columns)
        /// </summary>
        public object? MinValue { get; init; }

        /// <summary>
        /// Gets the maximum value (for numeric and text columns)
        /// </summary>
        public object? MaxValue { get; init; }

        /// <summary>
        /// Gets the average value (for numeric columns)
        /// </summary>
        public double? AverageValue { get; init; }

        /// <summary>
        /// Gets the column's cardinality (distinct values / total values)
        /// </summary>
        public double Cardinality => DistinctCount > 0 ? (double)DistinctCount / (DistinctCount + NullCount) : 0.0;
    }

    /// <summary>
    /// Simple table schema definition
    /// </summary>
    public sealed class TableSchema
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the table columns
        /// </summary>
        public IReadOnlyList<ColumnSchema> Columns { get; init; } = new List<ColumnSchema>();

        /// <summary>
        /// Gets the table's primary key columns
        /// </summary>
        public IReadOnlyList<string> PrimaryKeyColumns { get; init; } = new List<string>();

        /// <summary>
        /// Gets whether the table is a temporary table
        /// </summary>
        public bool IsTemporary { get; init; }

        /// <summary>
        /// Gets the table's root page number
        /// </summary>
        public uint RootPage { get; init; }
    }

    /// <summary>
    /// Simple column schema definition
    /// </summary>
    public sealed class ColumnSchema
    {
        /// <summary>
        /// Gets the column name
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the column data type
        /// </summary>
        public string DataType { get; init; } = string.Empty;

        /// <summary>
        /// Gets the column's type affinity
        /// </summary>
        public TypeAffinity Affinity { get; init; }

        /// <summary>
        /// Gets whether the column allows null values
        /// </summary>
        public bool Nullable { get; init; } = true;

        /// <summary>
        /// Gets the default value for the column
        /// </summary>
        public string? DefaultValue { get; init; }

        /// <summary>
        /// Gets whether the column is part of the primary key
        /// </summary>
        public bool IsPrimaryKey { get; init; }

        /// <summary>
        /// Gets whether the column has a unique constraint
        /// </summary>
        public bool IsUnique { get; init; }

        /// <summary>
        /// Gets the column position (1-based)
        /// </summary>
        public int Position { get; init; }
    }

    /// <summary>
    /// Simple index schema definition
    /// </summary>
    public sealed class IndexSchema
    {
        /// <summary>
        /// Gets the index name
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the table name the index is on
        /// </summary>
        public string TableName { get; init; } = string.Empty;

        /// <summary>
        /// Gets the indexed columns
        /// </summary>
        public IReadOnlyList<string> Columns { get; init; } = new List<string>();

        /// <summary>
        /// Gets whether the index is unique
        /// </summary>
        public bool IsUnique { get; init; }

        /// <summary>
        /// Gets whether this is a primary key index
        /// </summary>
        public bool IsPrimaryKey { get; init; }

        /// <summary>
        /// Gets whether the index is partial (has a WHERE clause)
        /// </summary>
        public bool IsPartial { get; init; }
    }

    /// <summary>
    /// Simple view schema definition
    /// </summary>
    public sealed class ViewSchema
    {
        /// <summary>
        /// Gets the view name
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the view's SELECT statement
        /// </summary>
        public string SelectStatement { get; init; } = string.Empty;

        /// <summary>
        /// Gets the view columns
        /// </summary>
        public IReadOnlyList<ColumnSchema> Columns { get; init; } = new List<ColumnSchema>();

        /// <summary>
        /// Gets whether the view is temporary
        /// </summary>
        public bool IsTemporary { get; init; }
    }

    /// <summary>
    /// Simple trigger schema definition
    /// </summary>
    public sealed class TriggerSchema
    {
        /// <summary>
        /// Gets the trigger name
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the table name the trigger is on
        /// </summary>
        public string TableName { get; init; } = string.Empty;

        /// <summary>
        /// Gets when the trigger fires (BEFORE, AFTER, INSTEAD OF)
        /// </summary>
        public TriggerTiming Timing { get; init; }

        /// <summary>
        /// Gets the DML operation that triggers it (INSERT, UPDATE, DELETE)
        /// </summary>
        public TriggerDmlOperation Operation { get; init; }

        /// <summary>
        /// Gets the trigger's program statements
        /// </summary>
        public string Program { get; init; } = string.Empty;

        /// <summary>
        /// Gets the trigger's WHEN condition if any
        /// </summary>
        public string? WhenCondition { get; init; }
    }
}