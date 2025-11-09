using System;
using System.Collections.Generic;
using System.Text;
using SharpQLite.Parser;

namespace SharpQLite.QueryPlan
{
    /// <summary>
    /// Explains query plans in human-readable format
    /// </summary>
    internal sealed class PlanExplainer : IQueryPlanVisitor<string>
    {
        private readonly StringBuilder _explanation;
        private int _indentLevel;

        public PlanExplainer()
        {
            _explanation = new StringBuilder();
            _indentLevel = 0;
        }

        /// <summary>
        /// Gets the complete explanation
        /// </summary>
        public string GetExplanation()
        {
            return _explanation.ToString();
        }

        /// <summary>
        /// Visits a table scan operation
        /// </summary>
        public string VisitTableScan(TableScanOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}TABLE SCAN: {operation.TableName}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            
            if (operation.Condition != null)
            {
                _explanation.AppendLine($"{indent}  Filter: {operation.Condition}");
            }

            return string.Empty;
        }

        /// <summary>
        /// Visits an index scan operation
        /// </summary>
        public string VisitIndexScan(IndexScanOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}INDEX SCAN: {operation.TableName} using {operation.IndexName}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            
            if (operation.Condition != null)
            {
                _explanation.AppendLine($"{indent}  Filter: {operation.Condition}");
            }

            return string.Empty;
        }

        /// <summary>
        /// Visits a join operation
        /// </summary>
        public string VisitJoin(JoinOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}JOIN: {operation.JoinType}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            
            if (operation.Condition != null)
            {
                _explanation.AppendLine($"{indent}  Join condition: {operation.Condition}");
            }

            _explanation.AppendLine($"{indent}  Left input:");
            _indentLevel++;
            operation.Left.Accept(this);
            _indentLevel--;

            _explanation.AppendLine($"{indent}  Right input:");
            _indentLevel++;
            operation.Right.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a filter operation
        /// </summary>
        public string VisitFilter(FilterOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}FILTER");
            _explanation.AppendLine($"{indent}  Condition: {operation.Condition}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits an aggregate operation
        /// </summary>
        public string VisitAggregate(AggregateOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}AGGREGATE");
            
            if (operation.GroupBy.Count > 0)
            {
                _explanation.AppendLine($"{indent}  Group by: {string.Join(", ", operation.GroupBy)}");
            }

            if (operation.Aggregates.Count > 0)
            {
                _explanation.AppendLine($"{indent}  Aggregates: {string.Join(", ", operation.Aggregates.Select(a => a.FunctionName))}");
            }

            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a window operation
        /// </summary>
        public string VisitWindow(WindowOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}WINDOW FUNCTIONS");
            _explanation.AppendLine($"{indent}  Functions: {string.Join(", ", operation.WindowFunctions.Select(w => w.FunctionName))}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a sort operation
        /// </summary>
        public string VisitSort(SortOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}SORT");
            _explanation.AppendLine($"{indent}  Order by: {string.Join(", ", operation.OrderBy.Select(o => $"{o.Expression} {o.Order}"))}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a limit operation
        /// </summary>
        public string VisitLimit(LimitOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}LIMIT");
            _explanation.AppendLine($"{indent}  Limit: {operation.Limit.Limit}");
            
            if (operation.Limit.Offset != null)
            {
                _explanation.AppendLine($"{indent}  Offset: {operation.Limit.Offset}");
            }

            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a projection operation
        /// </summary>
        public string VisitProjection(ProjectionOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}PROJECTION");
            _explanation.AppendLine($"{indent}  Columns: {string.Join(", ", operation.SelectItems.Select(s => s.DisplayName))}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Input:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits an insert operation
        /// </summary>
        public string VisitInsert(InsertOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}INSERT INTO {operation.TableName}");
            
            if (operation.Columns.Count > 0)
            {
                _explanation.AppendLine($"{indent}  Columns: {string.Join(", ", operation.Columns)}");
            }

            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            
            if (operation.Source != null)
            {
                _explanation.AppendLine($"{indent}  Source:");
                _indentLevel++;
                operation.Source.Accept(this);
                _indentLevel--;
            }

            return string.Empty;
        }

        /// <summary>
        /// Visits an update operation
        /// </summary>
        public string VisitUpdate(UpdateOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}UPDATE {operation.TableName}");
            _explanation.AppendLine($"{indent}  Set: {string.Join(", ", operation.Assignments.Select(a => $"{a.Column} = {a.Value}"))}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Source:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a delete operation
        /// </summary>
        public string VisitDelete(DeleteOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}DELETE FROM {operation.TableName}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");
            _explanation.AppendLine($"{indent}  Source:");

            _indentLevel++;
            operation.Source.Accept(this);
            _indentLevel--;

            return string.Empty;
        }

        /// <summary>
        /// Visits a values operation
        /// </summary>
        public string VisitValues(ValuesOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}VALUES");
            _explanation.AppendLine($"{indent}  Rows: {operation.Rows.Count}");
            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");

            return string.Empty;
        }

        /// <summary>
        /// Visits a table function operation
        /// </summary>
        public string VisitTableFunction(TableFunctionOperation operation)
        {
            var indent = GetIndent();
            _explanation.AppendLine($"{indent}TABLE FUNCTION: {operation.FunctionName}");
            
            if (operation.Arguments.Count > 0)
            {
                _explanation.AppendLine($"{indent}  Arguments: {string.Join(", ", operation.Arguments)}");
            }

            _explanation.AppendLine($"{indent}  Estimated cost: {operation.EstimatedCost:F2}");
            _explanation.AppendLine($"{indent}  Estimated rows: {operation.EstimatedRows:N0}");

            return string.Empty;
        }

        /// <summary>
        /// Gets the current indentation string
        /// </summary>
        private string GetIndent()
        {
            return new string(' ', _indentLevel * 2);
        }
    }

    /// <summary>
    /// Query plan analyzer for optimization insights
    /// </summary>
    public sealed class QueryPlanAnalyzer
    {
        /// <summary>
        /// Analyzes a query plan and provides optimization suggestions
        /// </summary>
        /// <param name="plan">The query plan to analyze</param>
        /// <returns>Analysis results</returns>
        public QueryPlanAnalysis Analyze(QueryPlan plan)
        {
            var analysis = new QueryPlanAnalysis();
            
            if (plan?.Root == null)
            {
                analysis.AddSuggestion("Query plan is empty or null");
                return analysis;
            }

            var visitor = new AnalysisVisitor();
            plan.Root.Accept(visitor);
            
            analysis = visitor.GetAnalysis();
            analysis.EstimatedCost = plan.EstimatedCost;
            analysis.EstimatedRows = plan.EstimatedRows;

            return analysis;
        }

        /// <summary>
        /// Gets detailed performance metrics from a query plan
        /// </summary>
        /// <param name="plan">The query plan</param>
        /// <returns>Performance metrics</returns>
        public QueryPlanMetrics GetMetrics(QueryPlan plan)
        {
            var metrics = new QueryPlanMetrics();
            var visitor = new MetricsVisitor();
            
            if (plan?.Root != null)
            {
                plan.Root.Accept(visitor);
                metrics = visitor.GetMetrics();
            }

            metrics.TotalCost = plan?.EstimatedCost ?? 0;
            metrics.TotalRows = plan?.EstimatedRows ?? 0;

            return metrics;
        }
    }

    /// <summary>
    /// Visitor for analyzing query plans
    /// </summary>
    internal sealed class AnalysisVisitor : IQueryPlanVisitor<string>
    {
        private readonly QueryPlanAnalysis _analysis;

        public AnalysisVisitor()
        {
            _analysis = new QueryPlanAnalysis();
        }

        /// <summary>
        /// Gets the analysis results
        /// </summary>
        public QueryPlanAnalysis GetAnalysis() => _analysis;

        public string VisitTableScan(TableScanOperation operation)
        {
            _analysis.TableScans++;
            
            if (operation.EstimatedRows > 100000)
            {
                _analysis.AddSuggestion($"Large table scan on {operation.TableName} ({operation.EstimatedRows:N0} rows). Consider adding an index.");
            }

            if (operation.Condition == null && operation.EstimatedRows > 10000)
            {
                _analysis.AddWarning($"Full table scan without WHERE clause on {operation.TableName}");
            }

            return string.Empty;
        }

        public string VisitIndexScan(IndexScanOperation operation)
        {
            _analysis.IndexScans++;
            return string.Empty;
        }

        public string VisitJoin(JoinOperation operation)
        {
            _analysis.Joins++;
            
            if (operation.EstimatedRows > 1000000)
            {
                _analysis.AddSuggestion($"Large join result ({operation.EstimatedRows:N0} rows). Consider optimizing join conditions or adding indexes.");
            }

            if (operation.JoinType == JoinType.Cross)
            {
                _analysis.AddWarning("Cross join detected - this may produce very large result sets");
            }

            operation.Left.Accept(this);
            operation.Right.Accept(this);
            return string.Empty;
        }

        public string VisitFilter(FilterOperation operation)
        {
            _analysis.Filters++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitAggregate(AggregateOperation operation)
        {
            _analysis.Aggregates++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitWindow(WindowOperation operation)
        {
            _analysis.WindowFunctions++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitSort(SortOperation operation)
        {
            _analysis.Sorts++;
            
            if (operation.EstimatedRows > 100000)
            {
                _analysis.AddSuggestion($"Large sort operation ({operation.EstimatedRows:N0} rows). Consider adding an index or reducing the result set.");
            }

            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitLimit(LimitOperation operation)
        {
            _analysis.Limits++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitProjection(ProjectionOperation operation)
        {
            _analysis.Projections++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitInsert(InsertOperation operation)
        {
            _analysis.DmlOperations++;
            
            if (operation.Source != null)
            {
                operation.Source.Accept(this);
            }
            
            return string.Empty;
        }

        public string VisitUpdate(UpdateOperation operation)
        {
            _analysis.DmlOperations++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitDelete(DeleteOperation operation)
        {
            _analysis.DmlOperations++;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitValues(ValuesOperation operation)
        {
            _analysis.DmlOperations++;
            return string.Empty;
        }

        public string VisitTableFunction(TableFunctionOperation operation)
        {
            _analysis.TableFunctions++;
            return string.Empty;
        }
    }

    /// <summary>
    /// Visitor for collecting query plan metrics
    /// </summary>
    internal sealed class MetricsVisitor : IQueryPlanVisitor<string>
    {
        private readonly QueryPlanMetrics _metrics;

        public MetricsVisitor()
        {
            _metrics = new QueryPlanMetrics();
        }

        /// <summary>
        /// Gets the metrics
        /// </summary>
        public QueryPlanMetrics GetMetrics() => _metrics;

        public string VisitTableScan(TableScanOperation operation)
        {
            _metrics.TableScans++;
            _metrics.TotalIoCost += operation.EstimatedCost;
            return string.Empty;
        }

        public string VisitIndexScan(IndexScanOperation operation)
        {
            _metrics.IndexScans++;
            _metrics.TotalIoCost += operation.EstimatedCost;
            return string.Empty;
        }

        public string VisitJoin(JoinOperation operation)
        {
            _metrics.Joins++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            
            operation.Left.Accept(this);
            operation.Right.Accept(this);
            return string.Empty;
        }

        public string VisitFilter(FilterOperation operation)
        {
            _metrics.Filters++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitAggregate(AggregateOperation operation)
        {
            _metrics.Aggregates++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitWindow(WindowOperation operation)
        {
            _metrics.WindowFunctions++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitSort(SortOperation operation)
        {
            _metrics.Sorts++;
            _metrics.TotalIoCost += operation.EstimatedCost * 0.5; // Sort involves both CPU and I/O
            _metrics.TotalCpuCost += operation.EstimatedCost * 0.5;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitLimit(LimitOperation operation)
        {
            _metrics.Limits++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitProjection(ProjectionOperation operation)
        {
            _metrics.Projections++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitInsert(InsertOperation operation)
        {
            _metrics.DmlOperations++;
            _metrics.TotalIoCost += operation.EstimatedCost;
            
            if (operation.Source != null)
            {
                operation.Source.Accept(this);
            }
            
            return string.Empty;
        }

        public string VisitUpdate(UpdateOperation operation)
        {
            _metrics.DmlOperations++;
            _metrics.TotalIoCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitDelete(DeleteOperation operation)
        {
            _metrics.DmlOperations++;
            _metrics.TotalIoCost += operation.EstimatedCost;
            operation.Source.Accept(this);
            return string.Empty;
        }

        public string VisitValues(ValuesOperation operation)
        {
            _metrics.DmlOperations++;
            return string.Empty;
        }

        public string VisitTableFunction(TableFunctionOperation operation)
        {
            _metrics.TableFunctions++;
            _metrics.TotalCpuCost += operation.EstimatedCost;
            return string.Empty;
        }
    }

    /// <summary>
    /// Query plan analysis results
    /// </summary>
    public sealed class QueryPlanAnalysis
    {
        private readonly List<string> _suggestions = new List<string>();
        private readonly List<string> _warnings = new List<string>();

        /// <summary>
        /// Gets optimization suggestions
        /// </summary>
        public IReadOnlyList<string> Suggestions => _suggestions.AsReadOnly();

        /// <summary>
        /// Gets warnings about potential issues
        /// </summary>
        public IReadOnlyList<string> Warnings => _warnings.AsReadOnly();

        /// <summary>
        /// Gets the estimated cost
        /// </summary>
        public double EstimatedCost { get; set; }

        /// <summary>
        /// Gets the estimated number of rows
        /// </summary>
        public long EstimatedRows { get; set; }

        /// <summary>
        /// Gets operation counts
        /// </summary>
        public int TableScans { get; set; }
        public int IndexScans { get; set; }
        public int Joins { get; set; }
        public int Filters { get; set; }
        public int Aggregates { get; set; }
        public int WindowFunctions { get; set; }
        public int Sorts { get; set; }
        public int Limits { get; set; }
        public int Projections { get; set; }
        public int DmlOperations { get; set; }
        public int TableFunctions { get; set; }

        /// <summary>
        /// Adds a suggestion
        /// </summary>
        public void AddSuggestion(string suggestion)
        {
            if (!string.IsNullOrEmpty(suggestion))
                _suggestions.Add(suggestion);
        }

        /// <summary>
        /// Adds a warning
        /// </summary>
        public void AddWarning(string warning)
        {
            if (!string.IsNullOrEmpty(warning))
                _warnings.Add(warning);
        }

        /// <summary>
        /// Gets whether the query plan looks efficient
        /// </summary>
        public bool IsEfficient => _warnings.Count == 0 && _suggestions.Count < 3;

        /// <summary>
        /// Returns a string representation of the analysis
        /// </summary>
        public override string ToString()
        {
            var result = $"Query Plan Analysis (Cost: {EstimatedCost:F2}, Rows: {EstimatedRows:N0})\n";
            result += $"Operations: {TableScans} table scans, {IndexScans} index scans, {Joins} joins, {Sorts} sorts\n";
            
            if (_warnings.Count > 0)
            {
                result += "\nWarnings:\n";
                foreach (var warning in _warnings)
                    result += $"  • {warning}\n";
            }

            if (_suggestions.Count > 0)
            {
                result += "\nSuggestions:\n";
                foreach (var suggestion in _suggestions)
                    result += $"  • {suggestion}\n";
            }

            return result;
        }
    }

    /// <summary>
    /// Query plan performance metrics
    /// </summary>
    public sealed class QueryPlanMetrics
    {
        /// <summary>
        /// Gets the total estimated cost
        /// </summary>
        public double TotalCost { get; set; }

        /// <summary>
        /// Gets the total estimated rows
        /// </summary>
        public long TotalRows { get; set; }

        /// <summary>
        /// Gets the total I/O cost
        /// </summary>
        public double TotalIoCost { get; set; }

        /// <summary>
        /// Gets the total CPU cost
        /// </summary>
        public double TotalCpuCost { get; set; }

        /// <summary>
        /// Gets operation counts
        /// </summary>
        public int TableScans { get; set; }
        public int IndexScans { get; set; }
        public int Joins { get; set; }
        public int Filters { get; set; }
        public int Aggregates { get; set; }
        public int WindowFunctions { get; set; }
        public int Sorts { get; set; }
        public int Limits { get; set; }
        public int Projections { get; set; }
        public int DmlOperations { get; set; }
        public int TableFunctions { get; set; }

        /// <summary>
        /// Gets the I/O cost percentage
        /// </summary>
        public double IoCostPercentage => TotalCost > 0 ? (TotalIoCost / TotalCost) * 100 : 0;

        /// <summary>
        /// Gets the CPU cost percentage
        /// </summary>
        public double CpuCostPercentage => TotalCost > 0 ? (TotalCpuCost / TotalCost) * 100 : 0;

        /// <summary>
        /// Returns a string representation of the metrics
        /// </summary>
        public override string ToString()
        {
            return $"Query Plan Metrics:\n" +
                   $"  Total Cost: {TotalCost:F2}\n" +
                   $"  Total Rows: {TotalRows:N0}\n" +
                   $"  I/O Cost: {TotalIoCost:F2} ({IoCostPercentage:F1}%)\n" +
                   $"  CPU Cost: {TotalCpuCost:F2} ({CpuCostPercentage:F1}%)\n" +
                   $"  Operations: {TableScans} scans, {Joins} joins, {Sorts} sorts";
        }
    }
}