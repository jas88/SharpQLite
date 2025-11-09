using System;
using System.Collections.Generic;
using System.Linq;
using SharpQLite.Parser;

namespace SharpQLite.QueryPlan
{
    /// <summary>
    /// Generates optimized query plans from parsed SQL statements.
    /// Implements cost-based optimization with join algorithm selection and index usage strategies.
    /// </summary>
    public sealed class QueryPlanGenerator
    {
        private readonly DatabaseSchema _schema;
        private readonly QueryOptimizerOptions _options;
        private readonly Dictionary<string, TableStatistics> _statistics;

        /// <summary>
        /// Initializes a new query plan generator
        /// </summary>
        /// <param name="schema">Database schema information</param>
        /// <param name="options">Optimizer options</param>
        public QueryPlanGenerator(DatabaseSchema schema, QueryOptimizerOptions options = null)
        {
            _schema = schema ?? throw new ArgumentNullException(nameof(schema));
            _options = options ?? new QueryOptimizerOptions();
            _statistics = new Dictionary<string, TableStatistics>();
        }

        /// <summary>
        /// Generates a query plan for a SELECT statement
        /// </summary>
        /// <param name="selectStatement">The SELECT statement to plan</param>
        /// <returns>The optimized query plan</returns>
        public QueryPlan GeneratePlan(SelectStatement selectStatement)
        {
            if (selectStatement == null)
                throw new ArgumentNullException(nameof(selectStatement));

            var context = new PlanningContext(_schema, _statistics, _options);
            var planner = new SelectPlanner(context);
            return planner.Plan(selectStatement.SelectExpression);
        }

        /// <summary>
        /// Generates a query plan for a DML statement
        /// </summary>
        /// <param name="statement">The DML statement to plan</param>
        /// <returns>The optimized query plan</returns>
        public QueryPlan GeneratePlan(SqlStatement statement)
        {
            return statement switch
            {
                SelectStatement select => GeneratePlan(select),
                InsertStatement insert => PlanInsert(insert),
                UpdateStatement update => PlanUpdate(update),
                DeleteStatement delete => PlanDelete(delete),
                _ => throw new ArgumentException($"Unsupported statement type: {statement.Type}")
            };
        }

        /// <summary>
        /// Plans an INSERT statement
        /// </summary>
        private QueryPlan PlanInsert(InsertStatement statement)
        {
            var plan = new QueryPlan(QueryPlanType.Insert);
            
            plan.Root = new InsertOperation
            {
                TableName = statement.TableName,
                Source = PlanInsertSource(statement.Source),
                Columns = statement.Columns.ToList()
            };

            return plan;
        }

        /// <summary>
        /// Plans an UPDATE statement
        /// </summary>
        private QueryPlan PlanUpdate(UpdateStatement statement)
        {
            var plan = new QueryPlan(QueryPlanType.Update);
            var context = new PlanningContext(_schema, _statistics, _options);
            
            // Plan the table scan
            var tableScan = PlanTableScan(statement.TableName, statement.Where, context);
            
            // Create update operation
            var updateOp = new UpdateOperation
            {
                TableName = statement.TableName,
                Assignments = statement.Assignments.ToList(),
                Source = tableScan
            };

            plan.Root = updateOp;
            plan.EstimatedCost = tableScan.EstimatedCost;
            return plan;
        }

        /// <summary>
        /// Plans a DELETE statement
        /// </summary>
        private QueryPlan PlanDelete(DeleteStatement statement)
        {
            var plan = new QueryPlan(QueryPlanType.Delete);
            var context = new PlanningContext(_schema, _statistics, _options);
            
            // Plan the table scan
            var tableScan = PlanTableScan(statement.TableName, statement.Where, context);
            
            // Create delete operation
            var deleteOp = new DeleteOperation
            {
                TableName = statement.TableName,
                Source = tableScan
            };

            plan.Root = deleteOp;
            plan.EstimatedCost = tableScan.EstimatedCost;
            return plan;
        }

        /// <summary>
        /// Plans an INSERT source
        /// </summary>
        private QueryOperation PlanInsertSource(InsertSource source)
        {
            return source switch
            {
                ValuesInsertSource values => PlanValuesInsert(values),
                SelectInsertSource select => PlanSelectInsert(select),
                _ => throw new ArgumentException($"Unsupported INSERT source type: {source.Type}")
            };
        }

        /// <summary>
        /// Plans a VALUES insert source
        /// </summary>
        private QueryOperation PlanValuesInsert(ValuesInsertSource values)
        {
            return new ValuesOperation
            {
                Rows = values.Rows.Select(row => row.ToList()).ToList()
            };
        }

        /// <summary>
        /// Plans a SELECT insert source
        /// </summary>
        private QueryOperation PlanSelectInsert(SelectInsertSource select)
        {
            var context = new PlanningContext(_schema, _statistics, _options);
            var planner = new SelectPlanner(context);
            var selectPlan = planner.Plan(select.Select);
            return selectPlan.Root;
        }

        /// <summary>
        /// Plans a table scan with optional WHERE clause
        /// </summary>
        private QueryOperation PlanTableScan(string tableName, Expression whereClause, PlanningContext context)
        {
            var tableInfo = _schema.GetTable(tableName);
            if (tableInfo == null)
                throw new ArgumentException($"Table not found: {tableName}");

            // Analyze WHERE clause for index usage
            var indexUsage = AnalyzeIndexUsage(whereClause, tableInfo, context);
            
            // Choose scan strategy based on index usage
            if (indexUsage.IsIndexable && indexUsage.Index != null)
            {
                return PlanIndexScan(tableName, whereClause, indexUsage, context);
            }
            else
            {
                return PlanFullTableScan(tableName, whereClause, context);
            }
        }

        /// <summary>
        /// Analyzes WHERE clause for potential index usage
        /// </summary>
        private IndexUsage AnalyzeIndexUsage(Expression whereClause, TableInfo tableInfo, PlanningContext context)
        {
            var usage = new IndexUsage();
            
            if (whereClause == null)
                return usage;

            // Look for indexable conditions (column = value, column IN (values), etc.)
            var conditions = ExtractConditions(whereClause);
            
            foreach (var condition in conditions)
            {
                if (condition is BinaryExpression binary && IsIndexableCondition(binary))
                {
                    var column = GetColumnReference(binary.Left);
                    if (column != null)
                    {
                        var index = FindBestIndex(tableInfo, column.ColumnName);
                        if (index != null && (usage.Index == null || index.IsBetterThan(usage.Index)))
                        {
                            usage.Index = index;
                            usage.IsIndexable = true;
                            usage.Selectivity = EstimateSelectivity(condition, context);
                        }
                    }
                }
            }

            return usage;
        }

        /// <summary>
        /// Extracts conditions from a WHERE clause
        /// </summary>
        private List<Expression> ExtractConditions(Expression whereClause)
        {
            var conditions = new List<Expression>();
            ExtractConditionsRecursive(whereClause, conditions);
            return conditions;
        }

        /// <summary>
        /// Recursively extracts conditions from an expression tree
        /// </summary>
        private void ExtractConditionsRecursive(Expression expr, List<Expression> conditions)
        {
            if (expr is BinaryExpression binary && binary.Operator == TokenType.And)
            {
                ExtractConditionsRecursive(binary.Left, conditions);
                ExtractConditionsRecursive(binary.Right, conditions);
            }
            else
            {
                conditions.Add(expr);
            }
        }

        /// <summary>
        /// Checks if a condition is indexable
        /// </summary>
        private bool IsIndexableCondition(BinaryExpression condition)
        {
            return condition.Operator switch
            {
                TokenType.Equal => true,
                TokenType.In => true,
                TokenType.LessThan => true,
                TokenType.LessThanOrEqual => true,
                TokenType.GreaterThan => true,
                TokenType.GreaterThanOrEqual => true,
                _ => false
            };
        }

        /// <summary>
        /// Gets a column reference from an expression
        /// </summary>
        private ColumnExpression GetColumnReference(Expression expr)
        {
            return expr switch
            {
                ColumnExpression column => column,
                _ => null
            };
        }

        /// <summary>
        /// Finds the best index for a column
        /// </summary>
        private IndexInfo FindBestIndex(TableInfo tableInfo, string columnName)
        {
            IndexInfo bestIndex = null;
            
            foreach (var index in tableInfo.Indexes)
            {
                if (index.Columns.Contains(columnName))
                {
                    if (bestIndex == null || index.IsBetterThan(bestIndex))
                    {
                        bestIndex = index;
                    }
                }
            }

            return bestIndex;
        }

        /// <summary>
        /// Estimates the selectivity of a condition
        /// </summary>
        private double EstimateSelectivity(Expression condition, PlanningContext context)
        {
            // Simple heuristics for selectivity estimation
            return condition switch
            {
                BinaryExpression binary when binary.Operator == TokenType.Equal => 0.01, // Equality is very selective
                BinaryExpression binary when IsRangeOperator(binary.Operator) => 0.1,   // Range is moderately selective
                _ => 0.5 // Default selectivity
            };
        }

        /// <summary>
        /// Checks if an operator is a range operator
        /// </summary>
        private bool IsRangeOperator(TokenType op)
        {
            return op == TokenType.LessThan || op == TokenType.LessThanOrEqual ||
                   op == TokenType.GreaterThan || op == TokenType.GreaterThanOrEqual;
        }

        /// <summary>
        /// Plans an index scan
        /// </summary>
        private QueryOperation PlanIndexScan(string tableName, Expression whereClause, IndexUsage indexUsage, PlanningContext context)
        {
            var tableInfo = _schema.GetTable(tableName);
            var stats = GetTableStatistics(tableName);
            
            var scan = new IndexScanOperation
            {
                TableName = tableName,
                IndexName = indexUsage.Index.Name,
                Condition = whereClause,
                EstimatedRows = (int)(stats.RowCount * indexUsage.Selectivity),
                EstimatedCost = CalculateIndexScanCost(stats, indexUsage)
            };

            return scan;
        }

        /// <summary>
        /// Plans a full table scan
        /// </summary>
        private QueryOperation PlanFullTableScan(string tableName, Expression whereClause, PlanningContext context)
        {
            var stats = GetTableStatistics(tableName);
            
            var scan = new TableScanOperation
            {
                TableName = tableName,
                Condition = whereClause,
                EstimatedRows = stats.RowCount,
                EstimatedCost = CalculateTableScanCost(stats)
            };

            return scan;
        }

        /// <summary>
        /// Gets table statistics
        /// </summary>
        private TableStatistics GetTableStatistics(string tableName)
        {
            if (!_statistics.TryGetValue(tableName, out var stats))
            {
                // Default statistics if not available
                stats = new TableStatistics
                {
                    RowCount = 1000, // Default estimate
                    AverageRowSize = 100,
                    PageCount = 100
                };
                _statistics[tableName] = stats;
            }

            return stats;
        }

        /// <summary>
        /// Calculates the cost of an index scan
        /// </summary>
        private double CalculateIndexScanCost(TableStatistics stats, IndexUsage indexUsage)
        {
            // Cost includes index lookup and row fetch
            var indexCost = Math.Log(stats.RowCount) * indexUsage.Selectivity;
            var fetchCost = indexUsage.Selectivity * stats.RowCount * 0.1; // Row fetch cost
            return indexCost + fetchCost;
        }

        /// <summary>
        /// Calculates the cost of a full table scan
        /// </summary>
        private double CalculateTableScanCost(TableStatistics stats)
        {
            // Cost is proportional to number of pages
            return stats.PageCount * 1.0;
        }

        /// <summary>
        /// Updates table statistics
        /// </summary>
        /// <param name="tableName">Table name</param>
        /// <param name="statistics">Table statistics</param>
        public void UpdateStatistics(string tableName, TableStatistics statistics)
        {
            _statistics[tableName] = statistics;
        }
    }

    /// <summary>
    /// Specialized planner for SELECT statements
    /// </summary>
    internal sealed class SelectPlanner
    {
        private readonly PlanningContext _context;

        public SelectPlanner(PlanningContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Plans a SELECT expression
        /// </summary>
        public QueryPlan Plan(SelectExpression select)
        {
            var plan = new QueryPlan(QueryPlanType.Select);
            
            // Plan FROM clause
            var fromOp = PlanFromClause(select.From);
            
            // Plan WHERE clause
            if (select.Where != null)
            {
                fromOp = new FilterOperation
                {
                    Source = fromOp,
                    Condition = select.Where,
                    EstimatedRows = (int)(fromOp.EstimatedRows * 0.1), // Rough estimate
                    EstimatedCost = fromOp.EstimatedCost + fromOp.EstimatedRows * 0.1
                };
            }

            // Plan GROUP BY and aggregates
            if (select.GroupBy.Count > 0 || select.HasAggregates)
            {
                fromOp = PlanAggregation(select, fromOp);
            }

            // Plan HAVING clause
            if (select.Having != null)
            {
                fromOp = new FilterOperation
                {
                    Source = fromOp,
                    Condition = select.Having,
                    EstimatedRows = (int)(fromOp.EstimatedRows * 0.5),
                    EstimatedCost = fromOp.EstimatedCost + fromOp.EstimatedRows * 0.2
                };
            }

            // Plan window functions
            if (select.HasWindowFunctions)
            {
                fromOp = PlanWindowFunctions(select, fromOp);
            }

            // Plan ORDER BY
            if (select.OrderBy.Count > 0)
            {
                fromOp = new SortOperation
                {
                    Source = fromOp,
                    OrderBy = select.OrderBy.ToList(),
                    EstimatedRows = fromOp.EstimatedRows,
                    EstimatedCost = fromOp.EstimatedCost + fromOp.EstimatedRows * Math.Log(fromOp.EstimatedRows) * 0.1
                };
            }

            // Plan LIMIT
            if (select.Limit != null)
            {
                fromOp = new LimitOperation
                {
                    Source = fromOp,
                    Limit = select.Limit,
                    EstimatedRows = EstimateLimitRows(select.Limit, fromOp.EstimatedRows),
                    EstimatedCost = fromOp.EstimatedCost
                };
            }

            // Create projection
            plan.Root = new ProjectionOperation
            {
                Source = fromOp,
                SelectItems = select.SelectItems.ToList(),
                EstimatedRows = fromOp.EstimatedRows,
                EstimatedCost = fromOp.EstimatedCost + fromOp.EstimatedRows * 0.1
            };

            plan.EstimatedCost = plan.Root.EstimatedCost;
            return plan;
        }

        /// <summary>
        /// Plans a FROM clause
        /// </summary>
        private QueryOperation PlanFromClause(FromClause from)
        {
            if (from == null || from.TableSources.Count == 0)
                throw new ArgumentException("FROM clause is required");

            if (from.TableSources.Count == 1)
            {
                return PlanTableSource(from.TableSources[0]);
            }
            else
            {
                return PlanJoin(from.TableSources);
            }
        }

        /// <summary>
        /// Plans a single table source
        /// </summary>
        private QueryOperation PlanTableSource(TableSource source)
        {
            return source switch
            {
                TableReference table => PlanTableReference(table),
                JoinTableSource join => PlanJoinTable(join),
                SubqueryTableSource subquery => PlanSubquery(subquery),
                TableFunctionSource function => PlanTableFunction(function),
                _ => throw new ArgumentException($"Unsupported table source type: {source.GetType()}")
            };
        }

        /// <summary>
        /// Plans a table reference
        /// </summary>
        private QueryOperation PlanTableReference(TableReference table)
        {
            var generator = new QueryPlanGenerator(_context.Schema, _context.Options);
            return generator.PlanTableScan(table.TableName, null, _context);
        }

        /// <summary>
        /// Plans a join table source
        /// </summary>
        private QueryOperation PlanJoinTable(JoinTableSource join)
        {
            var left = PlanTableSource(join.Left);
            var right = PlanTableSource(join.Right);

            var joinOp = new JoinOperation
            {
                Left = left,
                Right = right,
                JoinType = join.JoinType,
                Condition = join.OnCondition,
                EstimatedRows = EstimateJoinRows(left.EstimatedRows, right.EstimatedRows, join.JoinType),
                EstimatedCost = left.EstimatedCost + right.EstimatedCost + CalculateJoinCost(left, right, join.JoinType)
            };

            return joinOp;
        }

        /// <summary>
        /// Plans multiple joins
        /// </summary>
        private QueryOperation PlanJoin(IReadOnlyList<TableSource> tableSources)
        {
            // Simple left-deep join planning
            // TODO: Implement join order optimization
            var result = PlanTableSource(tableSources[0]);

            for (int i = 1; i < tableSources.Count; i++)
            {
                var join = tableSources[i] as JoinTableSource;
                if (join != null)
                {
                    var right = PlanTableSource(join.Right);
                    result = new JoinOperation
                    {
                        Left = result,
                        Right = right,
                        JoinType = join.JoinType,
                        Condition = join.OnCondition,
                        EstimatedRows = EstimateJoinRows(result.EstimatedRows, right.EstimatedRows, join.JoinType),
                        EstimatedCost = result.EstimatedCost + right.EstimatedCost + CalculateJoinCost(result, right, join.JoinType)
                    };
                }
            }

            return result;
        }

        /// <summary>
        /// Plans a subquery
        /// </summary>
        private QueryOperation PlanSubquery(SubqueryTableSource subquery)
        {
            var planner = new SelectPlanner(_context);
            var subPlan = planner.Plan(subquery.Subquery);
            return subPlan.Root;
        }

        /// <summary>
        /// Plans a table function
        /// </summary>
        private QueryOperation PlanTableFunction(TableFunctionSource function)
        {
            return new TableFunctionOperation
            {
                FunctionName = function.FunctionName,
                Arguments = function.Arguments.ToList(),
                EstimatedRows = 100, // Default estimate
                EstimatedCost = 50
            };
        }

        /// <summary>
        /// Plans aggregation
        /// </summary>
        private QueryOperation PlanAggregation(SelectExpression select, QueryOperation source)
        {
            return new AggregateOperation
            {
                Source = source,
                GroupBy = select.GroupBy.ToList(),
                Aggregates = ExtractAggregates(select.SelectItems),
                EstimatedRows = EstimateAggregationRows(select, source.EstimatedRows),
                EstimatedCost = source.EstimatedCost + source.EstimatedRows * 0.5
            };
        }

        /// <summary>
        /// Plans window functions
        /// </summary>
        private QueryOperation PlanWindowFunctions(SelectExpression select, QueryOperation source)
        {
            return new WindowOperation
            {
                Source = source,
                WindowFunctions = ExtractWindowFunctions(select.SelectItems),
                EstimatedRows = source.EstimatedRows,
                EstimatedCost = source.EstimatedCost + source.EstimatedRows * 0.3
            };
        }

        /// <summary>
        /// Extracts aggregate functions from select items
        /// </summary>
        private List<FunctionExpression> ExtractAggregates(IReadOnlyList<SelectItem> selectItems)
        {
            var aggregates = new List<FunctionExpression>();
            
            foreach (var item in selectItems)
            {
                ExtractAggregatesRecursive(item.Expression, aggregates);
            }

            return aggregates;
        }

        /// <summary>
        /// Recursively extracts aggregate functions
        /// </summary>
        private void ExtractAggregatesRecursive(Expression expr, List<FunctionExpression> aggregates)
        {
            if (expr is FunctionExpression func && func.IsAggregate)
            {
                aggregates.Add(func);
            }
            else if (expr is BinaryExpression binary)
            {
                ExtractAggregatesRecursive(binary.Left, aggregates);
                ExtractAggregatesRecursive(binary.Right, aggregates);
            }
        }

        /// <summary>
        /// Extracts window functions from select items
        /// </summary>
        private List<FunctionExpression> ExtractWindowFunctions(IReadOnlyList<SelectItem> selectItems)
        {
            var windowFunctions = new List<FunctionExpression>();
            
            foreach (var item in selectItems)
            {
                ExtractWindowFunctionsRecursive(item.Expression, windowFunctions);
            }

            return windowFunctions;
        }

        /// <summary>
        /// Recursively extracts window functions
        /// </summary>
        private void ExtractWindowFunctionsRecursive(Expression expr, List<FunctionExpression> windowFunctions)
        {
            if (expr is WindowFunctionExpression func || (expr is FunctionExpression f && f.IsWindow))
            {
                windowFunctions.Add(func as FunctionExpression ?? f);
            }
            else if (expr is BinaryExpression binary)
            {
                ExtractWindowFunctionsRecursive(binary.Left, windowFunctions);
                ExtractWindowFunctionsRecursive(binary.Right, windowFunctions);
            }
        }

        /// <summary>
        /// Estimates the number of rows after aggregation
        /// </summary>
        private int EstimateAggregationRows(SelectExpression select, int inputRows)
        {
            if (select.GroupBy.Count > 0)
            {
                // Rough estimate: assume 10% of input rows for grouping
                return Math.Max(1, inputRows / 10);
            }
            else
            {
                // No GROUP BY, only aggregates: one row
                return 1;
            }
        }

        /// <summary>
        /// Estimates the number of rows after a join
        /// </summary>
        private int EstimateJoinRows(int leftRows, int rightRows, JoinType joinType)
        {
            return joinType switch
            {
                JoinType.Inner => Math.Max(1, Math.Min(leftRows, rightRows)),
                JoinType.Left => leftRows,
                JoinType.Right => rightRows,
                JoinType.Full => leftRows + rightRows,
                JoinType.Cross => leftRows * rightRows,
                _ => Math.Max(1, Math.Min(leftRows, rightRows))
            };
        }

        /// <summary>
        /// Calculates the cost of a join operation
        /// </summary>
        private double CalculateJoinCost(QueryOperation left, QueryOperation right, JoinType joinType)
        {
            return joinType switch
            {
                JoinType.Inner => left.EstimatedRows * right.EstimatedRows * 0.001,
                JoinType.Left => left.EstimatedRows * right.EstimatedRows * 0.0005,
                JoinType.Right => left.EstimatedRows * right.EstimatedRows * 0.0005,
                JoinType.Full => left.EstimatedRows * right.EstimatedRows * 0.0005,
                JoinType.Cross => left.EstimatedRows * right.EstimatedRows * 0.0001,
                _ => left.EstimatedRows * right.EstimatedRows * 0.001
            };
        }

        /// <summary>
        /// Estimates rows after LIMIT clause
        /// </summary>
        private int EstimateLimitRows(LimitClause limit, int inputRows)
        {
            // If we can evaluate the limit (it's a constant), use it
            if (limit.Limit is LiteralExpression lit && lit.Value is int limitValue)
            {
                return Math.Min(limitValue, inputRows);
            }

            // Rough estimate if limit is not constant
            return inputRows / 10;
        }
    }

    /// <summary>
    /// Planning context for query optimization
    /// </summary>
    internal sealed class PlanningContext
    {
        public DatabaseSchema Schema { get; }
        public Dictionary<string, TableStatistics> Statistics { get; }
        public QueryOptimizerOptions Options { get; }

        public PlanningContext(DatabaseSchema schema, Dictionary<string, TableStatistics> statistics, QueryOptimizerOptions options)
        {
            Schema = schema;
            Statistics = statistics;
            Options = options;
        }
    }

    /// <summary>
    /// Information about index usage analysis
    /// </summary>
    internal sealed class IndexUsage
    {
        public IndexInfo Index { get; set; }
        public bool IsIndexable { get; set; }
        public double Selectivity { get; set; }
    }
}