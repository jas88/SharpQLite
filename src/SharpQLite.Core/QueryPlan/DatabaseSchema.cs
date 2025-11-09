using System;
using System.Collections.Generic;
using System.Linq;

namespace SharpQLite.QueryPlan
{
    /// <summary>
    /// Represents database schema information for query optimization
    /// </summary>
    public sealed class DatabaseSchema
    {
        private readonly Dictionary<string, TableInfo> _tables;
        private readonly Dictionary<string, IndexInfo> _indexes;
        private readonly Dictionary<string, TriggerInfo> _triggers;
        private readonly Dictionary<string, ViewInfo> _views;

        /// <summary>
        /// Initializes a new database schema
        /// </summary>
        public DatabaseSchema()
        {
            _tables = new Dictionary<string, TableInfo>(StringComparer.OrdinalIgnoreCase);
            _indexes = new Dictionary<string, IndexInfo>(StringComparer.OrdinalIgnoreCase);
            _triggers = new Dictionary<string, TriggerInfo>(StringComparer.OrdinalIgnoreCase);
            _views = new Dictionary<string, ViewInfo>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Gets all tables in the schema
        /// </summary>
        public IReadOnlyCollection<TableInfo> Tables => _tables.Values;

        /// <summary>
        /// Gets all indexes in the schema
        /// </summary>
        public IReadOnlyCollection<IndexInfo> Indexes => _indexes.Values;

        /// <summary>
        /// Gets all triggers in the schema
        /// </summary>
        public IReadOnlyCollection<TriggerInfo> Triggers => _triggers.Values;

        /// <summary>
        /// Gets all views in the schema
        /// </summary>
        public IReadOnlyCollection<ViewInfo> Views => _views.Values;

        /// <summary>
        /// Adds a table to the schema
        /// </summary>
        /// <param name="table">The table to add</param>
        public void AddTable(TableInfo table)
        {
            if (table == null)
                throw new ArgumentNullException(nameof(table));

            _tables[table.Name] = table;
        }

        /// <summary>
        /// Gets a table by name
        /// </summary>
        /// <param name="tableName">The table name</param>
        /// <returns>The table info or null if not found</returns>
        public TableInfo GetTable(string tableName)
        {
            if (string.IsNullOrEmpty(tableName))
                return null;

            _tables.TryGetValue(tableName, out var table);
            return table;
        }

        /// <summary>
        /// Adds an index to the schema
        /// </summary>
        /// <param name="index">The index to add</param>
        public void AddIndex(IndexInfo index)
        {
            if (index == null)
                throw new ArgumentNullException(nameof(index));

            _indexes[index.Name] = index;

            // Also add index to the table
            var table = GetTable(index.TableName);
            if (table != null)
            {
                table.AddIndex(index);
            }
        }

        /// <summary>
        /// Gets an index by name
        /// </summary>
        /// <param name="indexName">The index name</param>
        /// <returns>The index info or null if not found</returns>
        public IndexInfo GetIndex(string indexName)
        {
            if (string.IsNullOrEmpty(indexName))
                return null;

            _indexes.TryGetValue(indexName, out var index);
            return index;
        }

        /// <summary>
        /// Adds a trigger to the schema
        /// </summary>
        /// <param name="trigger">The trigger to add</param>
        public void AddTrigger(TriggerInfo trigger)
        {
            if (trigger == null)
                throw new ArgumentNullException(nameof(trigger));

            _triggers[trigger.Name] = trigger;

            // Also add trigger to the table
            var table = GetTable(trigger.TableName);
            if (table != null)
            {
                table.AddTrigger(trigger);
            }
        }

        /// <summary>
        /// Gets a trigger by name
        /// </summary>
        /// <param name="triggerName">The trigger name</param>
        /// <returns>The trigger info or null if not found</returns>
        public TriggerInfo GetTrigger(string triggerName)
        {
            if (string.IsNullOrEmpty(triggerName))
                return null;

            _triggers.TryGetValue(triggerName, out var trigger);
            return trigger;
        }

        /// <summary>
        /// Adds a view to the schema
        /// </summary>
        /// <param name="view">The view to add</param>
        public void AddView(ViewInfo view)
        {
            if (view == null)
                throw new ArgumentNullException(nameof(view));

            _views[view.Name] = view;
        }

        /// <summary>
        /// Gets a view by name
        /// </summary>
        /// <param name="viewName">The view name</param>
        /// <returns>The view info or null if not found</returns>
        public ViewInfo GetView(string viewName)
        {
            if (string.IsNullOrEmpty(viewName))
                return null;

            _views.TryGetValue(viewName, out var view);
            return view;
        }

        /// <summary>
        /// Removes a table from the schema
        /// </summary>
        /// <param name="tableName">The table name</param>
        /// <returns>True if the table was removed</returns>
        public bool RemoveTable(string tableName)
        {
            if (string.IsNullOrEmpty(tableName))
                return false;

            var removed = _tables.Remove(tableName);
            
            // Remove related indexes and triggers
            if (removed)
            {
                var indexesToRemove = _indexes.Values.Where(i => 
                    string.Equals(i.TableName, tableName, StringComparison.OrdinalIgnoreCase)).ToList();
                
                foreach (var index in indexesToRemove)
                {
                    _indexes.Remove(index.Name);
                }

                var triggersToRemove = _triggers.Values.Where(t => 
                    string.Equals(t.TableName, tableName, StringComparison.OrdinalIgnoreCase)).ToList();
                
                foreach (var trigger in triggersToRemove)
                {
                    _triggers.Remove(trigger.Name);
                }
            }

            return removed;
        }

        /// <summary>
        /// Clears all schema information
        /// </summary>
        public void Clear()
        {
            _tables.Clear();
            _indexes.Clear();
            _triggers.Clear();
            _views.Clear();
        }
    }

    /// <summary>
    /// Represents table information
    /// </summary>
    public sealed class TableInfo
    {
        private readonly List<ColumnInfo> _columns;
        private readonly List<IndexInfo> _indexes;
        private readonly List<TriggerInfo> _triggers;
        private readonly List<ForeignKeyInfo> _foreignKeys;

        /// <summary>
        /// Initializes a new table info
        /// </summary>
        /// <param name="name">The table name</param>
        public TableInfo(string name)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            _columns = new List<ColumnInfo>();
            _indexes = new List<IndexInfo>();
            _triggers = new List<TriggerInfo>();
            _foreignKeys = new List<ForeignKeyInfo>();
        }

        /// <summary>
        /// Gets the table name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets whether this is a temporary table
        /// </summary>
        public bool IsTemporary { get; set; }

        /// <summary>
        /// Gets the table schema (may be null for main schema)
        /// </summary>
        public string Schema { get; set; }

        /// <summary>
        /// Gets the table columns
        /// </summary>
        public IReadOnlyList<ColumnInfo> Columns => _columns.AsReadOnly();

        /// <summary>
        /// Gets the table indexes
        /// </summary>
        public IReadOnlyList<IndexInfo> Indexes => _indexes.AsReadOnly();

        /// <summary>
        /// Gets the table triggers
        /// </summary>
        public IReadOnlyList<TriggerInfo> Triggers => _triggers.AsReadOnly();

        /// <summary>
        /// Gets the foreign key constraints
        /// </summary>
        public IReadOnlyList<ForeignKeyInfo> ForeignKeys => _foreignKeys.AsReadOnly();

        /// <summary>
        /// Gets the primary key columns
        /// </summary>
        public IReadOnlyList<ColumnInfo> PrimaryKeyColumns => 
            _columns.Where(c => c.IsPrimaryKey).ToList().AsReadOnly();

        /// <summary>
        /// Adds a column to the table
        /// </summary>
        /// <param name="column">The column to add</param>
        public void AddColumn(ColumnInfo column)
        {
            if (column == null)
                throw new ArgumentNullException(nameof(column));

            _columns.Add(column);
        }

        /// <summary>
        /// Gets a column by name
        /// </summary>
        /// <param name="columnName">The column name</param>
        /// <returns>The column info or null if not found</returns>
        public ColumnInfo GetColumn(string columnName)
        {
            if (string.IsNullOrEmpty(columnName))
                return null;

            return _columns.FirstOrDefault(c => 
                string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Adds an index to the table
        /// </summary>
        /// <param name="index">The index to add</param>
        public void AddIndex(IndexInfo index)
        {
            if (index == null)
                throw new ArgumentNullException(nameof(index));

            _indexes.Add(index);
        }

        /// <summary>
        /// Adds a trigger to the table
        /// </summary>
        /// <param name="trigger">The trigger to add</param>
        public void AddTrigger(TriggerInfo trigger)
        {
            if (trigger == null)
                throw new ArgumentNullException(nameof(trigger));

            _triggers.Add(trigger);
        }

        /// <summary>
        /// Adds a foreign key constraint to the table
        /// </summary>
        /// <param name="foreignKey">The foreign key to add</param>
        public void AddForeignKey(ForeignKeyInfo foreignKey)
        {
            if (foreignKey == null)
                throw new ArgumentNullException(nameof(foreignKey));

            _foreignKeys.Add(foreignKey);
        }

        /// <summary>
        /// Gets whether the table has a primary key
        /// </summary>
        public bool HasPrimaryKey => _columns.Any(c => c.IsPrimaryKey);

        /// <summary>
        /// Gets whether the table has any indexes
        /// </summary>
        public bool HasIndexes => _indexes.Count > 0;

        /// <summary>
        /// Gets whether the table has any foreign keys
        /// </summary>
        public bool HasForeignKeys => _foreignKeys.Count > 0;
    }

    /// <summary>
    /// Represents column information
    /// </summary>
    public sealed class ColumnInfo
    {
        /// <summary>
        /// Initializes a new column info
        /// </summary>
        /// <param name="name">The column name</param>
        /// <param name="dataType">The column data type</param>
        public ColumnInfo(string name, string dataType)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            DataType = dataType ?? string.Empty;
        }

        /// <summary>
        /// Gets the column name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the column data type
        /// </summary>
        public string DataType { get; }

        /// <summary>
        /// Gets the type affinity
        /// </summary>
        public TypeAffinity TypeAffinity => TypeSystem.SqlTypeSystem.GetTypeAffinity(DataType);

        /// <summary>
        /// Gets whether the column is nullable
        /// </summary>
        public bool IsNullable { get; set; } = true;

        /// <summary>
        /// Gets whether the column is part of the primary key
        /// </summary>
        public bool IsPrimaryKey { get; set; }

        /// <summary>
        /// Gets whether the column is unique
        /// </summary>
        public bool IsUnique { get; set; }

        /// <summary>
        /// Gets whether the column is auto-increment
        /// </summary>
        public bool IsAutoIncrement { get; set; }

        /// <summary>
        /// Gets the default value
        /// </summary>
        public object DefaultValue { get; set; }

        /// <summary>
        /// Gets the collation sequence
        /// </summary>
        public string Collation { get; set; } = "BINARY";

        /// <summary>
        /// Gets the column position (1-based)
        /// </summary>
        public int Position { get; set; }

        /// <summary>
        /// Gets the check constraint expression (if any)
        /// </summary>
        public string CheckConstraint { get; set; }
    }

    /// <summary>
    /// Represents index information
    /// </summary>
    public sealed class IndexInfo
    {
        /// <summary>
        /// Initializes a new index info
        /// </summary>
        /// <param name="name">The index name</param>
        /// <param name="tableName">The table name</param>
        public IndexInfo(string name, string tableName)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            Columns = new List<string>();
        }

        /// <summary>
        /// Gets the index name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the indexed columns
        /// </summary>
        public List<string> Columns { get; }

        /// <summary>
        /// Gets whether this is a unique index
        /// </summary>
        public bool IsUnique { get; set; }

        /// <summary>
        /// Gets whether this is a partial index (has WHERE clause)
        /// </summary>
        public bool IsPartial { get; set; }

        /// <summary>
        /// Gets the WHERE clause for partial indexes
        /// </summary>
        public string WhereClause { get; set; }

        /// <summary>
        /// Gets the index type (B-tree, R-tree, etc.)
        /// </summary>
        public string IndexType { get; set; } = "B-tree";

        /// <summary>
        /// Gets whether this is the primary key index
        /// </summary>
        public bool IsPrimaryKey { get; set; }

        /// <summary>
        /// Gets the index cardinality (estimated number of unique values)
        /// </summary>
        public long Cardinality { get; set; }

        /// <summary>
        /// Compares this index with another to determine which is better for optimization
        /// </summary>
        /// <param name="other">The other index to compare</param>
        /// <returns>True if this index is better than the other</returns>
        public bool IsBetterThan(IndexInfo other)
        {
            if (other == null)
                return true;

            // Primary key indexes are best
            if (IsPrimaryKey && !other.IsPrimaryKey)
                return true;
            if (!IsPrimaryKey && other.IsPrimaryKey)
                return false;

            // Unique indexes are better than non-unique
            if (IsUnique && !other.IsUnique)
                return true;
            if (!IsUnique && other.IsUnique)
                return false;

            // Single-column indexes are generally better than multi-column
            if (Columns.Count == 1 && other.Columns.Count > 1)
                return true;
            if (Columns.Count > 1 && other.Columns.Count == 1)
                return false;

            // Prefer indexes with higher cardinality
            return Cardinality > other.Cardinality;
        }
    }

    /// <summary>
    /// Represents trigger information
    /// </summary>
    public sealed class TriggerInfo
    {
        /// <summary>
        /// Initializes a new trigger info
        /// </summary>
        /// <param name="name">The trigger name</param>
        /// <param name="tableName">The table name</param>
        public TriggerInfo(string name, string tableName)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
        }

        /// <summary>
        /// Gets the trigger name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; }

        /// <summary>
        /// Gets the trigger timing (BEFORE, AFTER, INSTEAD OF)
        /// </summary>
        public TriggerTiming Timing { get; set; }

        /// <summary>
        /// Gets the DML operation that activates the trigger
        /// </summary>
        public TriggerDmlOperation DmlOperation { get; set; }

        /// <summary>
        /// Gets the trigger SQL statement
        /// </summary>
        public string SqlStatement { get; set; }

        /// <summary>
        /// Gets the WHEN condition (if any)
        /// </summary>
        public string WhenCondition { get; set; }

        /// <summary>
        /// Gets whether this is a temporary trigger
        /// </summary>
        public bool IsTemporary { get; set; }
    }

    /// <summary>
    /// Represents view information
    /// </summary>
    public sealed class ViewInfo
    {
        /// <summary>
        /// Initializes a new view info
        /// </summary>
        /// <param name="name">The view name</param>
        public ViewInfo(string name)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
        }

        /// <summary>
        /// Gets the view name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the view definition (SELECT statement)
        /// </summary>
        public string Definition { get; set; }

        /// <summary>
        /// Gets the view columns
        /// </summary>
        public List<ViewColumnInfo> Columns { get; } = new List<ViewColumnInfo>();

        /// <summary>
        /// Gets whether this is a temporary view
        /// </summary>
        public bool IsTemporary { get; set; }
    }

    /// <summary>
    /// Represents view column information
    /// </summary>
    public sealed class ViewColumnInfo
    {
        /// <summary>
        /// Initializes a new view column info
        /// </summary>
        /// <param name="name">The column name</param>
        public ViewColumnInfo(string name)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
        }

        /// <summary>
        /// Gets the column name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the column data type
        /// </summary>
        public string DataType { get; set; }

        /// <summary>
        /// Gets the source expression for the column
        /// </summary>
        public string SourceExpression { get; set; }
    }

    /// <summary>
    /// Represents foreign key constraint information
    /// </summary>
    public sealed class ForeignKeyInfo
    {
        /// <summary>
        /// Initializes a new foreign key info
        /// </summary>
        /// <param name="columns">The local columns</param>
        /// <param name="referencedTable">The referenced table</param>
        /// <param name="referencedColumns">The referenced columns</param>
        public ForeignKeyInfo(List<string> columns, string referencedTable, List<string> referencedColumns)
        {
            Columns = columns ?? throw new ArgumentNullException(nameof(columns));
            ReferencedTable = referencedTable ?? throw new ArgumentNullException(nameof(referencedTable));
            ReferencedColumns = referencedColumns ?? throw new ArgumentNullException(nameof(referencedColumns));
        }

        /// <summary>
        /// Gets the local columns
        /// </summary>
        public List<string> Columns { get; }

        /// <summary>
        /// Gets the referenced table name
        /// </summary>
        public string ReferencedTable { get; }

        /// <summary>
        /// Gets the referenced columns
        /// </summary>
        public List<string> ReferencedColumns { get; }

        /// <summary>
        /// Gets the ON DELETE action
        /// </summary>
        public ForeignKeyAction OnDelete { get; set; } = ForeignKeyAction.NoAction;

        /// <summary>
        /// Gets the ON UPDATE action
        /// </summary>
        public ForeignKeyAction OnUpdate { get; set; } = ForeignKeyAction.NoAction;

        /// <summary>
        /// Gets the constraint name (if any)
        /// </summary>
        public string ConstraintName { get; set; }

        /// <summary>
        /// Gets the match type
        /// </summary>
        public ForeignKeyMatch Match { get; set; } = ForeignKeyMatch.Simple;
    }

    /// <summary>
    /// Foreign key action types
    /// </summary>
    public enum ForeignKeyAction
    {
        /// <summary>
        /// No action (default)
        /// </summary>
        NoAction,

        /// <summary>
        /// Restrict action
        /// </summary>
        Restrict,

        /// <summary>
        /// Set null action
        /// </summary>
        SetNull,

        /// <summary>
        /// Set default action
        /// </summary>
        SetDefault,

        /// <summary>
        /// Cascade action
        /// </summary>
        Cascade
    }

    /// <summary>
    /// Foreign key match types
    /// </summary>
    public enum ForeignKeyMatch
    {
        /// <summary>
        /// Simple match (default)
        /// </summary>
        Simple,

        /// <summary>
        /// Full match
        /// </summary>
        Full,

        /// <summary>
        /// Partial match
        /// </summary>
        Partial
    }

    /// <summary>
    /// Represents table statistics for query optimization
    /// </summary>
    public sealed class TableStatistics
    {
        /// <summary>
        /// Gets or sets the estimated number of rows in the table
        /// </summary>
        public long RowCount { get; set; }

        /// <summary>
        /// Gets or sets the average row size in bytes
        /// </summary>
        public int AverageRowSize { get; set; }

        /// <summary>
        /// Gets or sets the number of pages used by the table
        /// </summary>
        public int PageCount { get; set; }

        /// <summary>
        /// Gets or sets column statistics
        /// </summary>
        public Dictionary<string, ColumnStatistics> ColumnStatistics { get; set; } = new Dictionary<string, ColumnStatistics>();

        /// <summary>
        /// Gets or sets when the statistics were last updated
        /// </summary>
        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets or sets the estimated number of distinct values for each column
        /// </summary>
        public Dictionary<string, long> DistinctCounts { get; set; } = new Dictionary<string, long>();
    }

    /// <summary>
    /// Represents column statistics for query optimization
    /// </summary>
    public sealed class ColumnStatistics
    {
        /// <summary>
        /// Gets or sets the number of distinct values
        /// </summary>
        public long DistinctCount { get; set; }

        /// <summary>
        /// Gets or sets the number of null values
        /// </summary>
        public long NullCount { get; set; }

        /// <summary>
        /// Gets or sets the minimum value
        /// </summary>
        public object MinValue { get; set; }

        /// <summary>
        /// Gets or sets the maximum value
        /// </summary>
        public object MaxValue { get; set; }

        /// <summary>
        /// Gets or sets the average value for numeric columns
        /// </summary>
        public double? AverageValue { get; set; }

        /// <summary>
        /// Gets or sets a histogram of value distribution
        /// </summary>
        public List<ValueHistogramBucket> Histogram { get; set; } = new List<ValueHistogramBucket>();

        /// <summary>
        /// Gets the selectivity estimate for equality predicates
        /// </summary>
        public double EqualitySelectivity => DistinctCount > 0 ? 1.0 / DistinctCount : 0.01;

        /// <summary>
        /// Gets the selectivity estimate for range predicates
        /// </summary>
        public double RangeSelectivity => 0.1; // Default estimate
    }

    /// <summary>
    /// Represents a bucket in a value histogram
    /// </summary>
    public sealed class ValueHistogramBucket
    {
        /// <summary>
        /// Gets or sets the minimum value in the bucket
        /// </summary>
        public object MinValue { get; set; }

        /// <summary>
        /// Gets or sets the maximum value in the bucket
        /// </summary>
        public object MaxValue { get; set; }

        /// <summary>
        /// Gets or sets the number of rows in the bucket
        /// </summary>
        public long RowCount { get; set; }

        /// <summary>
        /// Gets or sets the number of distinct values in the bucket
        /// </summary>
        public long DistinctCount { get; set; }
    }

    /// <summary>
    /// Query optimizer options
    /// </summary>
    public sealed class QueryOptimizerOptions
    {
        /// <summary>
        /// Gets or sets whether to enable join order optimization
        /// </summary>
        public bool EnableJoinOrderOptimization { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable index usage optimization
        /// </summary>
        public bool EnableIndexOptimization { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable subquery flattening
        /// </summary>
        public bool EnableSubqueryFlattening { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable predicate pushdown
        /// </summary>
        public bool EnablePredicatePushdown { get; set; } = true;

        /// <summary>
        /// Gets or sets the maximum number of join permutations to consider
        /// </summary>
        public int MaxJoinPermutations { get; set; } = 1000;

        /// <summary>
        /// Gets or sets the cost factor for I/O operations
        /// </summary>
        public double IoCostFactor { get; set; } = 1.0;

        /// <summary>
        /// Gets or sets the cost factor for CPU operations
        /// </summary>
        public double CpuCostFactor { get; set; } = 0.1;

        /// <summary>
        /// Gets or sets the cache size for query plans
        /// </summary>
        public int PlanCacheSize { get; set; } = 1000;

        /// <summary>
        /// Gets or sets whether to use adaptive statistics
        /// </summary>
        public bool UseAdaptiveStatistics { get; set; } = true;
    }
}