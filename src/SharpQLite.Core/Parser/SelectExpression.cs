using System;
using System.Collections.Generic;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Represents a complete SELECT expression with all clauses
    /// </summary>
    public sealed class SelectExpression
    {
        /// <summary>
        /// Gets the select list (columns and expressions)
        /// </summary>
        public IReadOnlyList<SelectItem> SelectItems { get; }

        /// <summary>
        /// Gets the FROM clause
        /// </summary>
        public FromClause From { get; }

        /// <summary>
        /// Gets the WHERE clause
        /// </summary>
        public Expression Where { get; }

        /// <summary>
        /// Gets the GROUP BY clause
        /// </summary>
        public IReadOnlyList<Expression> GroupBy { get; }

        /// <summary>
        /// Gets the HAVING clause
        /// </summary>
        public Expression Having { get; }

        /// <summary>
        /// Gets the ORDER BY clause
        /// </summary>
        public IReadOnlyList<OrderByExpression> OrderBy { get; }

        /// <summary>
        /// Gets the LIMIT clause
        /// </summary>
        public LimitClause Limit { get; }

        /// <summary>
        /// Gets whether this is a DISTINCT select
        /// </summary>
        public bool IsDistinct { get; }

        /// <summary>
        /// Gets whether this is an ALL select (default)
        /// </summary>
        public bool IsAll { get; }

        /// <summary>
        /// Initializes a new select expression
        /// </summary>
        public SelectExpression(
            IReadOnlyList<SelectItem> selectItems,
            FromClause from = null,
            Expression where = null,
            IReadOnlyList<Expression> groupBy = null,
            Expression having = null,
            IReadOnlyList<OrderByExpression> orderBy = null,
            LimitClause limit = null,
            bool isDistinct = false,
            bool isAll = true)
        {
            SelectItems = selectItems ?? throw new ArgumentNullException(nameof(selectItems));
            From = from;
            Where = where;
            GroupBy = groupBy ?? Array.Empty<Expression>();
            Having = having;
            OrderBy = orderBy ?? Array.Empty<OrderByExpression>();
            Limit = limit;
            IsDistinct = isDistinct;
            IsAll = isAll;
        }

        /// <summary>
        /// Gets whether this select expression has aggregates
        /// </summary>
        public bool HasAggregates => HasAggregateVisitor.Check(this);

        /// <summary>
        /// Gets whether this select expression has window functions
        /// </summary>
        public bool HasWindowFunctions => HasWindowFunctionVisitor.Check(this);
    }

    /// <summary>
    /// Represents an item in the SELECT list
    /// </summary>
    public sealed class SelectItem
    {
        /// <summary>
        /// Gets the expression
        /// </summary>
        public Expression Expression { get; }

        /// <summary>
        /// Gets the alias (may be null)
        /// </summary>
        public string Alias { get; }

        /// <summary>
        /// Gets whether this is a wildcard (*)
        /// </summary>
        public bool IsWildcard => Expression is ColumnExpression col && col.ColumnName == "*";

        /// <summary>
        /// Gets whether this is a table wildcard (table.*)
        /// </summary>
        public bool IsTableWildcard => Expression is ColumnExpression col && 
            !string.IsNullOrEmpty(col.TableName) && col.ColumnName == "*";

        /// <summary>
        /// Initializes a new select item
        /// </summary>
        public SelectItem(Expression expression, string alias = null)
        {
            Expression = expression ?? throw new ArgumentNullException(nameof(expression));
            Alias = alias;
        }

        /// <summary>
        /// Gets the display name for this select item
        /// </summary>
        public string DisplayName => !string.IsNullOrEmpty(Alias) ? Alias : GetDefaultName();

        private string GetDefaultName()
        {
            return Expression switch
            {
                ColumnExpression col => col.ColumnName,
                LiteralExpression lit => lit.Value?.ToString() ?? "NULL",
                FunctionExpression func => func.FunctionName,
                _ => "expr"
            };
        }
    }

    /// <summary>
    /// Represents the FROM clause
    /// </summary>
    public sealed class FromClause
    {
        /// <summary>
        /// Gets the table sources
        /// </summary>
        public IReadOnlyList<TableSource> TableSources { get; }

        /// <summary>
        /// Initializes a new from clause
        /// </summary>
        public FromClause(IReadOnlyList<TableSource> tableSources)
        {
            TableSources = tableSources ?? throw new ArgumentNullException(nameof(tableSources));
        }
    }

    /// <summary>
    /// Base class for table sources in FROM clause
    /// </summary>
    public abstract class TableSource
    {
        /// <summary>
        /// Gets the alias (may be null)
        /// </summary>
        public string Alias { get; }

        /// <summary>
        /// Initializes a new table source
        /// </summary>
        protected TableSource(string alias)
        {
            Alias = alias;
        }
    }

    /// <summary>
    /// Represents a table reference in FROM clause
    /// </summary>
    public sealed class TableReference : TableSource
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
        /// Gets the schema name (may be null)
        /// </summary>
        public string SchemaName { get; }

        /// <summary>
        /// Initializes a new table reference
        /// </summary>
        public TableReference(string tableName, string alias = null, string databaseName = null, string schemaName = null)
            : base(alias)
        {
            TableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
            DatabaseName = databaseName;
            SchemaName = schemaName;
        }

        /// <summary>
        /// Gets the full table name
        /// </summary>
        public string FullName
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(DatabaseName)) parts.Add(DatabaseName);
                if (!string.IsNullOrEmpty(SchemaName)) parts.Add(SchemaName);
                parts.Add(TableName);
                return string.Join(".", parts);
            }
        }
    }

    /// <summary>
    /// Represents a joined table in FROM clause
    /// </summary>
    public sealed class JoinTableSource : TableSource
    {
        /// <summary>
        /// Gets the left table source
        /// </summary>
        public TableSource Left { get; }

        /// <summary>
        /// Gets the join type
        /// </summary>
        public JoinType JoinType { get; }

        /// <summary>
        /// Gets the right table source
        /// </summary>
        public TableSource Right { get; }

        /// <summary>
        /// Gets the join condition
        /// </summary>
        public Expression OnCondition { get; }

        /// <summary>
        /// Gets the USING columns (for NATURAL and USING joins)
        /// </summary>
        public IReadOnlyList<string> UsingColumns { get; }

        /// <summary>
        /// Initializes a new join table source
        /// </summary>
        public JoinTableSource(TableSource left, JoinType joinType, TableSource right, 
            Expression onCondition = null, IReadOnlyList<string> usingColumns = null)
            : base(null)
        {
            Left = left ?? throw new ArgumentNullException(nameof(left));
            JoinType = joinType;
            Right = right ?? throw new ArgumentNullException(nameof(right));
            OnCondition = onCondition;
            UsingColumns = usingColumns ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Represents a subquery in FROM clause
    /// </summary>
    public sealed class SubqueryTableSource : TableSource
    {
        /// <summary>
        /// Gets the subquery
        /// </summary>
        public SelectExpression Subquery { get; }

        /// <summary>
        /// Initializes a new subquery table source
        /// </summary>
        public SubqueryTableSource(SelectExpression subquery, string alias)
            : base(alias)
        {
            Subquery = subquery ?? throw new ArgumentNullException(nameof(subquery));
        }
    }

    /// <summary>
    /// Represents a table-valued function call in FROM clause
    /// </summary>
    public sealed class TableFunctionSource : TableSource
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
        /// Initializes a new table function source
        /// </summary>
        public TableFunctionSource(string functionName, IReadOnlyList<Expression> arguments, string alias)
            : base(alias)
        {
            FunctionName = functionName ?? throw new ArgumentNullException(nameof(functionName));
            Arguments = arguments ?? Array.Empty<Expression>();
        }
    }

    /// <summary>
    /// Represents the LIMIT clause
    /// </summary>
    public sealed class LimitClause
    {
        /// <summary>
        /// Gets the limit count
        /// </summary>
        public Expression Limit { get; }

        /// <summary>
        /// Gets the offset (may be null)
        /// </summary>
        public Expression Offset { get; }

        /// <summary>
        /// Initializes a new limit clause
        /// </summary>
        public LimitClause(Expression limit, Expression offset = null)
        {
            Limit = limit ?? throw new ArgumentNullException(nameof(limit));
            Offset = offset;
        }
    }

    /// <summary>
    /// Represents a Common Table Expression (CTE)
    /// </summary>
    public sealed class CommonTableExpression
    {
        /// <summary>
        /// Gets the CTE name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the column names (may be empty)
        /// </summary>
        public IReadOnlyList<string> ColumnNames { get; }

        /// <summary>
        /// Gets the CTE query
        /// </summary>
        public SelectExpression Query { get; }

        /// <summary>
        /// Gets whether this is a recursive CTE
        /// </summary>
        public bool IsRecursive { get; }

        /// <summary>
        /// Initializes a new CTE
        /// </summary>
        public CommonTableExpression(string name, SelectExpression query, 
            IReadOnlyList<string> columnNames = null, bool isRecursive = false)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Query = query ?? throw new ArgumentNullException(nameof(query));
            ColumnNames = columnNames ?? Array.Empty<string>();
            IsRecursive = isRecursive;
        }
    }

    /// <summary>
    /// Represents a complete SELECT statement with CTEs
    /// </summary>
    public sealed class SelectStatementWithCte
    {
        /// <summary>
        /// Gets the common table expressions
        /// </summary>
        public IReadOnlyList<CommonTableExpression> CommonTableExpressions { get; }

        /// <summary>
        /// Gets the main select expression
        /// </summary>
        public SelectExpression SelectExpression { get; }

        /// <summary>
        /// Gets the compound operators (UNION, INTERSECT, EXCEPT)
        /// </summary>
        public IReadOnlyList<CompoundOperator> CompoundOperators { get; }

        /// <summary>
        /// Initializes a new select statement with CTEs
        /// </summary>
        public SelectStatementWithCte(
            IReadOnlyList<CommonTableExpression> commonTableExpressions,
            SelectExpression selectExpression,
            IReadOnlyList<CompoundOperator> compoundOperators = null)
        {
            CommonTableExpressions = commonTableExpressions ?? Array.Empty<CommonTableExpression>();
            SelectExpression = selectExpression ?? throw new ArgumentNullException(nameof(selectExpression));
            CompoundOperators = compoundOperators ?? Array.Empty<CompoundOperator>();
        }
    }

    /// <summary>
    /// Represents a compound operator (UNION, INTERSECT, EXCEPT)
    /// </summary>
    public sealed class CompoundOperator
    {
        /// <summary>
        /// Gets the operator type
        /// </summary>
        public TokenType Operator { get; }

        /// <summary>
        /// Gets the select expression
        /// </summary>
        public SelectExpression SelectExpression { get; }

        /// <summary>
        /// Gets whether this is ALL
        /// </summary>
        public bool IsAll { get; }

        /// <summary>
        /// Initializes a new compound operator
        /// </summary>
        public CompoundOperator(TokenType @operator, SelectExpression selectExpression, bool isAll = false)
        {
            Operator = @operator;
            SelectExpression = selectExpression ?? throw new ArgumentNullException(nameof(selectExpression));
            IsAll = isAll;
        }
    }

    // Visitor classes for analysis

    /// <summary>
    /// Visitor to check for aggregate functions
    /// </summary>
    internal sealed class HasAggregateVisitor : IExpressionVisitor<bool>
    {
        public static bool Check(SelectExpression selectExpression)
        {
            var visitor = new HasAggregateVisitor();
            return CheckSelectExpression(selectExpression, visitor);
        }

        private static bool CheckSelectExpression(SelectExpression selectExpression, HasAggregateVisitor visitor)
        {
            // Check select items
            foreach (var item in selectExpression.SelectItems)
            {
                if (item.Expression.Accept(visitor))
                    return true;
            }

            // Check WHERE clause
            if (selectExpression.Where?.Accept(visitor) == true)
                return true;

            // Check GROUP BY
            foreach (var expr in selectExpression.GroupBy)
            {
                if (expr.Accept(visitor))
                    return true;
            }

            // Check HAVING
            if (selectExpression.Having?.Accept(visitor) == true)
                return true;

            // Check ORDER BY
            foreach (var order in selectExpression.OrderBy)
            {
                if (order.Expression.Accept(visitor))
                    return true;
            }

            // Check FROM clause
            return CheckFromClause(selectExpression.From, visitor);
        }

        private static bool CheckFromClause(FromClause from, HasAggregateVisitor visitor)
        {
            if (from == null) return false;

            foreach (var tableSource in from.TableSources)
            {
                if (tableSource is JoinTableSource join)
                {
                    if (CheckFromTableSource(join.Left, visitor) || CheckFromTableSource(join.Right, visitor))
                        return true;

                    if (join.OnCondition?.Accept(visitor) == true)
                        return true;
                }
                else if (CheckFromTableSource(tableSource, visitor))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool CheckFromTableSource(TableSource tableSource, HasAggregateVisitor visitor)
        {
            return tableSource switch
            {
                SubqueryTableSource subquery => CheckSelectExpression(subquery.Subquery, visitor),
                TableFunctionSource func => func.Arguments.Any(arg => arg.Accept(visitor)),
                _ => false
            };
        }

        public bool VisitLiteral(LiteralExpression expression) => false;

        public bool VisitColumn(ColumnExpression expression) => false;

        public bool VisitFunction(FunctionExpression expression)
        {
            if (expression.IsAggregate)
                return true;

            return expression.Arguments.Any(arg => arg.Accept(this));
        }

        public bool VisitUnary(UnaryExpression expression) => expression.Operand.Accept(this);

        public bool VisitBinary(BinaryExpression expression) => 
            expression.Left.Accept(this) || expression.Right.Accept(this);

        public bool VisitSubquery(SubqueryExpression expression) => 
            CheckSelectExpression(expression.Subquery, this);

        public bool VisitCase(CaseExpression expression)
        {
            if (expression.CaseExpression?.Accept(this) == true)
                return true;

            if (expression.WhenThenClaules.Any(clause => clause.When.Accept(this) || clause.Then.Accept(this)))
                return true;

            return expression.ElseClause?.Accept(this) == true;
        }

        public bool VisitParameter(ParameterExpression expression) => false;

        public bool VisitValueList(ValueListExpression expression) => 
            expression.Values.Any(value => value.Accept(this));

        public bool VisitWindowFunction(WindowFunctionExpression expression) => true;

        public bool VisitCast(CastExpression expression) => expression.Expression.Accept(this);

        public bool VisitExists(ExistsExpression expression) => 
            CheckSelectExpression(expression.Subquery, this);

        public bool VisitBetween(BetweenExpression expression) =>
            expression.Expression.Accept(this) || 
            expression.Lower.Accept(this) || 
            expression.Upper.Accept(this);

        public bool VisitLike(LikeExpression expression) =>
            expression.Expression.Accept(this) || 
            expression.Pattern.Accept(this);
    }

    /// <summary>
    /// Visitor to check for window functions
    /// </summary>
    internal sealed class HasWindowFunctionVisitor : IExpressionVisitor<bool>
    {
        public static bool Check(SelectExpression selectExpression)
        {
            var visitor = new HasWindowFunctionVisitor();
            return HasAggregateVisitor.CheckSelectExpression(selectExpression, visitor);
        }

        public bool VisitLiteral(LiteralExpression expression) => false;

        public bool VisitColumn(ColumnExpression expression) => false;

        public bool VisitFunction(FunctionExpression expression) => 
            expression.IsWindow || expression.Arguments.Any(arg => arg.Accept(this));

        public bool VisitUnary(UnaryExpression expression) => expression.Operand.Accept(this);

        public bool VisitBinary(BinaryExpression expression) => 
            expression.Left.Accept(this) || expression.Right.Accept(this);

        public bool VisitSubquery(SubqueryExpression expression) => 
            HasAggregateVisitor.CheckSelectExpression(expression.Subquery, this);

        public bool VisitCase(CaseExpression expression)
        {
            if (expression.CaseExpression?.Accept(this) == true)
                return true;

            if (expression.WhenThenClauses.Any(clause => clause.When.Accept(this) || clause.Then.Accept(this)))
                return true;

            return expression.ElseClause?.Accept(this) == true;
        }

        public bool VisitParameter(ParameterExpression expression) => false;

        public bool VisitValueList(ValueListExpression expression) => 
            expression.Values.Any(value => value.Accept(this));

        public bool VisitWindowFunction(WindowFunctionExpression expression) => true;

        public bool VisitCast(CastExpression expression) => expression.Expression.Accept(this);

        public bool VisitExists(ExistsExpression expression) => 
            HasAggregateVisitor.CheckSelectExpression(expression.Subquery, this);

        public bool VisitBetween(BetweenExpression expression) =>
            expression.Expression.Accept(this) || 
            expression.Lower.Accept(this) || 
            expression.Upper.Accept(this);

        public bool VisitLike(LikeExpression expression) =>
            expression.Expression.Accept(this) || 
            expression.Pattern.Accept(this);
    }
}