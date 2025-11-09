using System;
using System.Collections.Generic;
using SharpQLite.Parser;

namespace SharpQLite.QueryPlan
{
    /// <summary>
    /// Represents a complete query execution plan
    /// </summary>
    public sealed class QueryPlan
    {
        /// <summary>
        /// Gets the plan type
        /// </summary>
        public QueryPlanType Type { get; }

        /// <summary>
        /// Gets the root operation of the plan
        /// </summary>
        public QueryOperation Root { get; set; }

        /// <summary>
        /// Gets the estimated execution cost
        /// </summary>
        public double EstimatedCost { get; set; }

        /// <summary>
        /// Gets the estimated number of output rows
        /// </summary>
        public int EstimatedRows => Root?.EstimatedRows ?? 0;

        /// <summary>
        /// Gets the plan metadata
        /// </summary>
        public Dictionary<string, object> Metadata { get; }

        /// <summary>
        /// Initializes a new query plan
        /// </summary>
        public QueryPlan(QueryPlanType type)
        {
            Type = type;
            Metadata = new Dictionary<string, object>();
        }

        /// <summary>
        /// Converts the plan to a string representation
        /// </summary>
        public override string ToString()
        {
            return $"QueryPlan({Type}, Cost={EstimatedCost:F2}, Rows={EstimatedRows})";
        }

        /// <summary>
        /// Gets a detailed explanation of the plan
        /// </summary>
        public string Explain()
        {
            var visitor = new PlanExplainer();
            Root.Accept(visitor);
            return visitor.GetExplanation();
        }
    }

    /// <summary>
    /// Query plan types
    /// </summary>
    public enum QueryPlanType
    {
        /// <summary>
        /// SELECT query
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
        /// DDL statement
        /// </summary>
        Ddl,

        /// <summary>
        /// Utility statement (PRAGMA, ANALYZE, etc.)
        /// </summary>
        Utility
    }

    /// <summary>
    /// Base class for all query plan operations
    /// </summary>
    public abstract class QueryOperation
    {
        /// <summary>
        /// Gets the operation type
        /// </summary>
        public abstract QueryOperationType Type { get; }

        /// <summary>
        /// Gets the estimated cost of this operation
        /// </summary>
        public double EstimatedCost { get; set; }

        /// <summary>
        /// Gets the estimated number of rows produced by this operation
        /// </summary>
        public int EstimatedRows { get; set; }

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public virtual List<QueryOperation> Children { get; } = new List<QueryOperation>();

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public abstract TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor);

        /// <summary>
        /// Returns a string representation of the operation
        /// </summary>
        public override string ToString()
        {
            return $"{Type} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Query operation visitor interface
    /// </summary>
    public interface IQueryPlanVisitor<TResult>
    {
        TResult VisitTableScan(TableScanOperation operation);
        TResult VisitIndexScan(IndexScanOperation operation);
        TResult VisitJoin(JoinOperation operation);
        TResult VisitFilter(FilterOperation operation);
        TResult VisitAggregate(AggregateOperation operation);
        TResult VisitWindow(WindowOperation operation);
        TResult VisitSort(SortOperation operation);
        TResult VisitLimit(LimitOperation operation);
        TResult VisitProjection(ProjectionOperation operation);
        TResult VisitInsert(InsertOperation operation);
        TResult VisitUpdate(UpdateOperation operation);
        TResult VisitDelete(DeleteOperation operation);
        TResult VisitValues(ValuesOperation operation);
        TResult VisitTableFunction(TableFunctionOperation operation);
    }

    /// <summary>
    /// Query operation types
    /// </summary>
    public enum QueryOperationType
    {
        /// <summary>
        /// Full table scan
        /// </summary>
        TableScan,

        /// <summary>
        /// Index scan
        /// </summary>
        IndexScan,

        /// <summary>
        /// Join operation
        /// </summary>
        Join,

        /// <summary>
        /// Filter operation (WHERE, HAVING)
        /// </summary>
        Filter,

        /// <summary>
        /// Aggregate operation (GROUP BY, aggregate functions)
        /// </summary>
        Aggregate,

        /// <summary>
        /// Window function operation
        /// </summary>
        Window,

        /// <summary>
        /// Sort operation (ORDER BY)
        /// </summary>
        Sort,

        /// <summary>
        /// Limit operation (LIMIT, OFFSET)
        /// </summary>
        Limit,

        /// <summary>
        /// Projection operation (SELECT list)
        /// </summary>
        Projection,

        /// <summary>
        /// Insert operation
        /// </summary>
        Insert,

        /// <summary>
        /// Update operation
        /// </summary>
        Update,

        /// <summary>
        /// Delete operation
        /// </summary>
        Delete,

        /// <summary>
        /// VALUES operation
        /// </summary>
        Values,

        /// <summary>
        /// Table function operation
        /// </summary>
        TableFunction
    }

    /// <summary>
    /// Table scan operation
    /// </summary>
    public sealed class TableScanOperation : QueryOperation
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; set; }

        /// <summary>
        /// Gets the WHERE condition (may be null)
        /// </summary>
        public Expression Condition { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.TableScan;

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitTableScan(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var condition = Condition != null ? $" WHERE {Condition}" : "";
            return $"TABLE SCAN {TableName}{condition} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Index scan operation
    /// </summary>
    public sealed class IndexScanOperation : QueryOperation
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; set; }

        /// <summary>
        /// Gets the index name
        /// </summary>
        public string IndexName { get; set; }

        /// <summary>
        /// Gets the WHERE condition
        /// </summary>
        public Expression Condition { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.IndexScan;

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitIndexScan(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var condition = Condition != null ? $" WHERE {Condition}" : "";
            return $"INDEX SCAN {TableName} USING {IndexName}{condition} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Join operation
    /// </summary>
    public sealed class JoinOperation : QueryOperation
    {
        /// <summary>
        /// Gets the left input
        /// </summary>
        public QueryOperation Left { get; set; }

        /// <summary>
        /// Gets the right input
        /// </summary>
        public QueryOperation Right { get; set; }

        /// <summary>
        /// Gets the join type
        /// </summary>
        public JoinType JoinType { get; set; }

        /// <summary>
        /// Gets the join condition
        /// </summary>
        public Expression Condition { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Join;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Left, Right };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitJoin(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var condition = Condition != null ? $" ON {Condition}" : "";
            return $"{JoinType} JOIN{condition} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Filter operation (WHERE, HAVING)
    /// </summary>
    public sealed class FilterOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the filter condition
        /// </summary>
        public Expression Condition { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Filter;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitFilter(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"FILTER WHERE {Condition} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Aggregate operation (GROUP BY, aggregate functions)
    /// </summary>
    public sealed class AggregateOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the GROUP BY expressions
        /// </summary>
        public List<Expression> GroupBy { get; set; } = new List<Expression>();

        /// <summary>
        /// Gets the aggregate functions
        /// </summary>
        public List<FunctionExpression> Aggregates { get; set; } = new List<FunctionExpression>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Aggregate;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitAggregate(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var groupBy = GroupBy.Count > 0 ? $" GROUP BY {string.Join(", ", GroupBy)}" : "";
            return $"AGGREGATE{groupBy} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Window function operation
    /// </summary>
    public sealed class WindowOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the window functions
        /// </summary>
        public List<FunctionExpression> WindowFunctions { get; set; } = new List<FunctionExpression>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Window;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitWindow(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"WINDOW FUNCTIONS ({WindowFunctions.Count} functions) (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Sort operation (ORDER BY)
    /// </summary>
    public sealed class SortOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the ORDER BY expressions
        /// </summary>
        public List<OrderByExpression> OrderBy { get; set; } = new List<OrderByExpression>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Sort;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitSort(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var orderBy = string.Join(", ", OrderBy);
            return $"SORT BY {orderBy} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Limit operation (LIMIT, OFFSET)
    /// </summary>
    public sealed class LimitOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the LIMIT clause
        /// </summary>
        public LimitClause Limit { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Limit;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitLimit(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"LIMIT {Limit.Limit}{(Limit.Offset != null ? $" OFFSET {Limit.Offset}" : "")} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Projection operation (SELECT list)
    /// </summary>
    public sealed class ProjectionOperation : QueryOperation
    {
        /// <summary>
        /// Gets the source operation
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the SELECT items
        /// </summary>
        public List<SelectItem> SelectItems { get; set; } = new List<SelectItem>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Projection;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitProjection(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var columns = string.Join(", ", SelectItems.Select(si => si.DisplayName));
            return $"PROJECT [{columns}] (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Insert operation
    /// </summary>
    public sealed class InsertOperation : QueryOperation
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; set; }

        /// <summary>
        /// Gets the columns to insert into
        /// </summary>
        public List<string> Columns { get; set; } = new List<string>();

        /// <summary>
        /// Gets the data source
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Insert;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => Source != null ? new List<QueryOperation> { Source } : new List<QueryOperation>();

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitInsert(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var columns = Columns.Count > 0 ? $" ({string.Join(", ", Columns)})" : "";
            return $"INSERT INTO {TableName}{columns} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Update operation
    /// </summary>
    public sealed class UpdateOperation : QueryOperation
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; set; }

        /// <summary>
        /// Gets the assignments
        /// </summary>
        public List<Assignment> Assignments { get; set; } = new List<Assignment>();

        /// <summary>
        /// Gets the source operation (rows to update)
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Update;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitUpdate(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var assignments = string.Join(", ", Assignments.Select(a => $"{a.Column} = {a.Value}"));
            return $"UPDATE {TableName} SET {assignments} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Delete operation
    /// </summary>
    public sealed class DeleteOperation : QueryOperation
    {
        /// <summary>
        /// Gets the table name
        /// </summary>
        public string TableName { get; set; }

        /// <summary>
        /// Gets the source operation (rows to delete)
        /// </summary>
        public QueryOperation Source { get; set; }

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Delete;

        /// <summary>
        /// Gets the child operations
        /// </summary>
        public override List<QueryOperation> Children => new List<QueryOperation> { Source };

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitDelete(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"DELETE FROM {TableName} (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// VALUES operation
    /// </summary>
    public sealed class ValuesOperation : QueryOperation
    {
        /// <summary>
        /// Gets the rows of values
        /// </summary>
        public List<List<Expression>> Rows { get; set; } = new List<List<Expression>>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.Values;

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitValues(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"VALUES ({Rows.Count} rows) (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }

    /// <summary>
    /// Table function operation
    /// </summary>
    public sealed class TableFunctionOperation : QueryOperation
    {
        /// <summary>
        /// Gets the function name
        /// </summary>
        public string FunctionName { get; set; }

        /// <summary>
        /// Gets the function arguments
        /// </summary>
        public List<Expression> Arguments { get; set; } = new List<Expression>();

        /// <summary>
        /// Gets the operation type
        /// </summary>
        public override QueryOperationType Type => QueryOperationType.TableFunction;

        /// <summary>
        /// Accepts a visitor
        /// </summary>
        public override TResult Accept<TResult>(IQueryPlanVisitor<TResult> visitor)
        {
            return visitor.VisitTableFunction(this);
        }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var args = string.Join(", ", Arguments);
            return $"TABLE FUNCTION {FunctionName}({args}) (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows})";
        }
    }
}