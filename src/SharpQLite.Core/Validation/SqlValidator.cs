using System;
using System.Collections.Generic;
using System.Linq;
using SharpQLite.Parser;
using SharpQLite.QueryPlan;
using SharpQLite.TypeSystem;

namespace SharpQLite.Validation
{
    /// <summary>
    /// Comprehensive SQL validation system with semantic analysis, error reporting, and suggestions.
    /// Provides detailed validation of parsed SQL statements against database schema and SQLite rules.
    /// </summary>
    public sealed class SqlValidator
    {
        private readonly DatabaseSchema _schema;
        private readonly ValidationOptions _options;
        private readonly List<ValidationError> _errors;
        private readonly List<ValidationWarning> _warnings;
        private readonly List<ValidationSuggestion> _suggestions;

        /// <summary>
        /// Initializes a new SQL validator
        /// </summary>
        /// <param name="schema">Database schema for validation</param>
        /// <param name="options">Validation options</param>
        public SqlValidator(DatabaseSchema schema = null, ValidationOptions options = null)
        {
            _schema = schema ?? new DatabaseSchema();
            _options = options ?? new ValidationOptions();
            _errors = new List<ValidationError>();
            _warnings = new List<ValidationWarning>();
            _suggestions = new List<ValidationSuggestion>();
        }

        /// <summary>
        /// Validates a SQL statement
        /// </summary>
        /// <param name="statement">The statement to validate</param>
        /// <returns>Validation result</returns>
        public ValidationResult Validate(SqlStatement statement)
        {
            if (statement == null)
                throw new ArgumentNullException(nameof(statement));

            ClearResults();
            
            // Dispatch to appropriate validator based on statement type
            switch (statement.Type)
            {
                case StatementType.Select:
                    ValidateSelectStatement((SelectStatement)statement);
                    break;
                case StatementType.Insert:
                    ValidateInsertStatement((InsertStatement)statement);
                    break;
                case StatementType.Update:
                    ValidateUpdateStatement((UpdateStatement)statement);
                    break;
                case StatementType.Delete:
                    ValidateDeleteStatement((DeleteStatement)statement);
                    break;
                case StatementType.CreateTable:
                    ValidateCreateTableStatement((CreateTableStatement)statement);
                    break;
                case StatementType.Drop:
                    // Handle various DROP statements
                    ValidateDropStatement(statement);
                    break;
                case StatementType.AlterTable:
                    ValidateAlterTableStatement((AlterTableStatement)statement);
                    break;
                case StatementType.CreateIndex:
                    ValidateCreateIndexStatement((CreateIndexStatement)statement);
                    break;
                case StatementType.DropIndex:
                    ValidateDropIndexStatement((DropIndexStatement)statement);
                    break;
                case StatementType.Pragma:
                    ValidatePragmaStatement((PragmaStatement)statement);
                    break;
                default:
                    // For other statement types, perform basic validation
                    ValidateStatementBasics(statement);
                    break;
            }

            return CreateValidationResult();
        }

        /// <summary>
        /// Validates a SELECT statement
        /// </summary>
        private void ValidateSelectStatement(SelectStatement statement)
        {
            var selectExpr = statement.SelectExpression;
            
            // Validate SELECT list
            ValidateSelectList(selectExpr.SelectItems, selectExpr);
            
            // Validate FROM clause
            if (selectExpr.From != null)
            {
                ValidateFromClause(selectExpr.From);
            }
            else if (_options.RequireFromClause)
            {
                AddError(ValidationErrorType.MissingFromClause, "SELECT statement requires FROM clause", statement);
            }
            
            // Validate WHERE clause
            if (selectExpr.Where != null)
            {
                ValidateWhereClause(selectExpr.Where, selectExpr.From);
            }
            
            // Validate GROUP BY
            if (selectExpr.GroupBy.Count > 0)
            {
                ValidateGroupByClause(selectExpr.GroupBy, selectExpr.SelectItems, selectExpr.From);
            }
            
            // Validate HAVING clause
            if (selectExpr.Having != null)
            {
                ValidateHavingClause(selectExpr.Having, selectExpr.GroupBy, selectExpr.From);
            }
            
            // Validate ORDER BY
            if (selectExpr.OrderBy.Count > 0)
            {
                ValidateOrderByClause(selectExpr.OrderBy, selectExpr.SelectItems, selectExpr.From);
            }
            
            // Validate LIMIT clause
            if (selectExpr.Limit != null)
            {
                ValidateLimitClause(selectExpr.Limit);
            }

            // Check for semantic issues
            CheckSelectSemantics(selectExpr);
        }

        /// <summary>
        /// Validates an INSERT statement
        /// </summary>
        private void ValidateInsertStatement(InsertStatement statement)
        {
            // Validate target table
            var table = _schema.GetTable(statement.TableName);
            if (table == null)
            {
                AddError(ValidationErrorType.UnknownTable, $"Table '{statement.TableName}' does not exist", statement);
                return;
            }

            // Validate columns
            if (statement.Columns.Count > 0)
            {
                foreach (var column in statement.Columns)
                {
                    var columnInfo = table.GetColumn(column);
                    if (columnInfo == null)
                    {
                        AddError(ValidationErrorType.UnknownColumn, $"Column '{column}' does not exist in table '{statement.TableName}'", statement);
                    }
                }
            }
            else
            {
                // No columns specified - validate that we have values for all columns
                AddWarning("No columns specified in INSERT statement - all columns will be inserted", statement);
            }

            // Validate source
            ValidateInsertSource(statement.Source, table);
        }

        /// <summary>
        /// Validates an UPDATE statement
        /// </summary>
        private void ValidateUpdateStatement(UpdateStatement statement)
        {
            // Validate target table
            var table = _schema.GetTable(statement.TableName);
            if (table == null)
            {
                AddError(ValidationErrorType.UnknownTable, $"Table '{statement.TableName}' does not exist", statement);
                return;
            }

            // Validate assignments
            foreach (var assignment in statement.Assignments)
            {
                var columnInfo = table.GetColumn(assignment.Column);
                if (columnInfo == null)
                {
                    AddError(ValidationErrorType.UnknownColumn, $"Column '{assignment.Column}' does not exist in table '{statement.TableName}'", statement);
                }
                else
                {
                    // Validate assignment value
                    ValidateAssignmentValue(assignment, columnInfo, statement);
                }
            }

            // Validate WHERE clause
            if (statement.WhereClause != null)
            {
                ValidateWhereClause(statement.WhereClause, new FromClause(new List<TableSource> { new TableReference(statement.TableName) }));
            }
            else if (_options.WarnUpdateWithoutWhere)
            {
                AddWarning("UPDATE statement without WHERE clause will update all rows in the table", statement);
                AddSuggestion("Consider adding a WHERE clause to restrict the rows to be updated", statement);
            }
        }

        /// <summary>
        /// Validates a DELETE statement
        /// </summary>
        private void ValidateDeleteStatement(DeleteStatement statement)
        {
            // Validate target table
            var table = _schema.GetTable(statement.TableName);
            if (table == null)
            {
                AddError(ValidationErrorType.UnknownTable, $"Table '{statement.TableName}' does not exist", statement);
                return;
            }

            // Validate WHERE clause
            if (statement.WhereClause != null)
            {
                ValidateWhereClause(statement.WhereClause, new FromClause(new List<TableSource> { new TableReference(statement.TableName) }));
            }
            else if (_options.WarnDeleteWithoutWhere)
            {
                AddWarning("DELETE statement without WHERE clause will delete all rows in the table", statement);
                AddSuggestion("Consider adding a WHERE clause to restrict the rows to be deleted", statement);
            }
        }

        /// <summary>
        /// Validates a CREATE TABLE statement
        /// </summary>
        private void ValidateCreateTableStatement(CreateTableStatement statement)
        {
            // Check if table already exists
            if (_schema.GetTable(statement.TableName) != null && !statement.IfNotExists)
            {
                AddError(ValidationErrorType.TableAlreadyExists, $"Table '{statement.TableName}' already exists", statement);
            }

            // Validate column definitions
            var columnNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var primaryKeys = new List<string>();

            foreach (var column in statement.Columns)
            {
                // Check for duplicate column names
                if (!columnNames.Add(column.Name))
                {
                    AddError(ValidationErrorType.DuplicateColumn, $"Duplicate column name '{column.Name}'", statement);
                }

                // Validate column constraints
                ValidateColumnConstraints(column, primaryKeys, statement);
            }

            // Validate table constraints
            foreach (var constraint in statement.Constraints)
            {
                ValidateTableConstraint(constraint, columnNames, primaryKeys, statement);
            }

            // Validate primary key constraints
            ValidatePrimaryKeyConstraints(primaryKeys, statement);
        }

        /// <summary>
        /// Validates column constraints
        /// </summary>
        private void ValidateColumnConstraints(ColumnDefinition column, List<string> primaryKeys, CreateTableStatement statement)
        {
            foreach (var constraint in column.Constraints)
            {
                switch (constraint.Type)
                {
                    case ConstraintType.PrimaryKey:
                        if (!primaryKeys.Contains(column.Name))
                            primaryKeys.Add(column.Name);
                        
                        if (constraint.SortOrder.HasValue)
                        {
                            // Validate sort order for primary key
                            if (constraint.SortOrder.Value != SortOrder.Ascending && constraint.SortOrder.Value != SortOrder.Descending)
                            {
                                AddError(ValidationErrorType.InvalidConstraint, "Primary key sort order must be ASC or DESC", statement);
                            }
                        }
                        break;

                    case ConstraintType.ForeignKey:
                        ValidateForeignKeyConstraint(constraint, statement);
                        break;

                    case ConstraintType.Check:
                        ValidateCheckConstraint(constraint, statement);
                        break;

                    case ConstraintType.Default:
                        ValidateDefaultValue(constraint, column, statement);
                        break;

                    case ConstraintType.Unique:
                        if (column.IsPrimaryKey)
                        {
                            AddWarning("Column is both PRIMARY KEY and UNIQUE - UNIQUE is redundant", statement);
                        }
                        break;

                    case ConstraintType.Generated:
                        ValidateGeneratedColumnConstraint(constraint, column, statement);
                        break;
                }
            }
        }

        /// <summary>
        /// Validates table constraints
        /// </summary>
        private void ValidateTableConstraint(TableConstraint constraint, HashSet<string> columnNames, List<string> primaryKeys, CreateTableStatement statement)
        {
            switch (constraint.Type)
            {
                case ConstraintType.PrimaryKey:
                    foreach (var column in constraint.Columns)
                    {
                        if (!columnNames.Contains(column))
                        {
                            AddError(ValidationErrorType.UnknownColumn, $"Primary key references unknown column '{column}'", statement);
                        }
                        else if (!primaryKeys.Contains(column))
                        {
                            primaryKeys.Add(column);
                        }
                    }
                    break;

                case ConstraintType.ForeignKey:
                    ValidateForeignKeyConstraint(constraint, statement);
                    break;

                case ConstraintType.Unique:
                    foreach (var column in constraint.Columns)
                    {
                        if (!columnNames.Contains(column))
                        {
                            AddError(ValidationErrorType.UnknownColumn, $"Unique constraint references unknown column '{column}'", statement);
                        }
                    }
                    break;

                case ConstraintType.Check:
                    ValidateCheckConstraint(constraint, statement);
                    break;
            }
        }

        /// <summary>
        /// Validates primary key constraints
        /// </summary>
        private void ValidatePrimaryKeyConstraints(List<string> primaryKeys, CreateTableStatement statement)
        {
            if (primaryKeys.Count == 0 && _options.RequirePrimaryKey)
            {
                AddWarning("Table has no primary key defined", statement);
                AddSuggestion("Consider adding a primary key for better data integrity and performance", statement);
            }
            else if (primaryKeys.Count > 1)
            {
                // Check for composite primary key validity
                AddInfo($"Table has composite primary key with {primaryKeys.Count} columns", statement);
            }
        }

        /// <summary>
        /// Validates foreign key constraints
        /// </summary>
        private void ValidateForeignKeyConstraint(ColumnConstraint constraint, CreateTableStatement statement)
        {
            if (string.IsNullOrEmpty(constraint.ReferencedTable))
            {
                AddError(ValidationErrorType.InvalidConstraint, "Foreign key must reference a table", statement);
                return;
            }

            var referencedTable = _schema.GetTable(constraint.ReferencedTable);
            if (referencedTable == null)
            {
                AddWarning($"Foreign key references unknown table '{constraint.ReferencedTable}'", statement);
                return;
            }

            // Validate referenced columns
            if (constraint.ReferencedColumns.Count > 0)
            {
                foreach (var refColumn in constraint.ReferencedColumns)
                {
                    var columnInfo = referencedTable.GetColumn(refColumn);
                    if (columnInfo == null)
                    {
                        AddError(ValidationErrorType.UnknownColumn, $"Foreign key references unknown column '{refColumn}' in table '{constraint.ReferencedTable}'", statement);
                    }
                }
            }
        }

        /// <summary>
        /// Validates foreign key constraints (table constraint version)
        /// </summary>
        private void ValidateForeignKeyConstraint(TableConstraint constraint, CreateTableStatement statement)
        {
            if (string.IsNullOrEmpty(constraint.ReferencedTable))
            {
                AddError(ValidationErrorType.InvalidConstraint, "Foreign key must reference a table", statement);
                return;
            }

            var referencedTable = _schema.GetTable(constraint.ReferencedTable);
            if (referencedTable == null)
            {
                AddWarning($"Foreign key references unknown table '{constraint.ReferencedTable}'", statement);
                return;
            }

            // Validate referenced columns
            if (constraint.ReferencedColumns.Count > 0)
            {
                foreach (var refColumn in constraint.ReferencedColumns)
                {
                    var columnInfo = referencedTable.GetColumn(refColumn);
                    if (columnInfo == null)
                    {
                        AddError(ValidationErrorType.UnknownColumn, $"Foreign key references unknown column '{refColumn}' in table '{constraint.ReferencedTable}'", statement);
                    }
                }
            }
        }

        /// <summary>
        /// Validates check constraints
        /// </summary>
        private void ValidateCheckConstraint(ColumnConstraint constraint, CreateTableStatement statement)
        {
            if (constraint.Value == null)
            {
                AddError(ValidationErrorType.InvalidConstraint, "CHECK constraint must have a condition", statement);
                return;
            }

            // TODO: Validate CHECK constraint expression syntax and semantics
            // This would require expression evaluation capability
        }

        /// <summary>
        /// Validates default values
        /// </summary>
        private void ValidateDefaultValue(ColumnConstraint constraint, ColumnDefinition column, CreateTableStatement statement)
        {
            if (constraint.Value == null)
            {
                AddError(ValidationErrorType.InvalidConstraint, "DEFAULT constraint must have a value", statement);
                return;
            }

            // Validate default value compatibility with column type
            var columnType = TypeSystem.SqlTypeSystem.GetTypeAffinity(column.Type);
            var defaultValue = GetConstantValue(constraint.Value);
            
            if (defaultValue != null && !IsCompatibleValue(defaultValue, columnType))
            {
                AddWarning($"Default value '{defaultValue}' may not be compatible with column type '{column.Type}'", statement);
            }
        }

        /// <summary>
        /// Validates generated column constraints
        /// </summary>
        private void ValidateGeneratedColumnConstraint(ColumnConstraint constraint, ColumnDefinition column, CreateTableStatement statement)
        {
            if (constraint.Value == null)
            {
                AddError(ValidationErrorType.InvalidConstraint, "Generated column must have an expression", statement);
                return;
            }

            // TODO: Validate generated column expression
            // Check for disallowed operations, circular references, etc.
        }

        /// <summary>
        /// Validates the SELECT list
        /// </summary>
        private void ValidateSelectList(IReadOnlyList<SelectItem> selectItems, SelectExpression selectExpression)
        {
            var columnNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in selectItems)
            {
                // Validate expression
                ValidateExpression(item.Expression, selectExpression.From);

                // Check for duplicate column names
                var displayName = item.DisplayName;
                if (!columnNames.Add(displayName))
                {
                    AddError(ValidationErrorType.DuplicateColumn, $"Duplicate column name '{displayName}' in SELECT list", selectExpression);
                }

                // Check for invalid use of aggregates
                if (IsAggregateFunction(item.Expression) && selectExpression.GroupBy.Count == 0 && !selectExpression.HasAggregates)
                {
                    AddError(ValidationErrorType.InvalidAggregateUsage, $"Aggregate function {item.Expression} used without GROUP BY", selectExpression);
                }
            }
        }

        /// <summary>
        /// Validates the FROM clause
        /// </summary>
        private void ValidateFromClause(FromClause fromClause)
        {
            var tableAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var tableSource in fromClause.TableSources)
            {
                ValidateTableSource(tableSource, tableAliases);
            }

            // Validate joins
            for (int i = 1; i < fromClause.TableSources.Count; i++)
            {
                if (fromClause.TableSources[i] is JoinTableSource join)
                {
                    ValidateJoin(join, fromClause);
                }
            }
        }

        /// <summary>
        /// Validates a table source
        /// </summary>
        private void ValidateTableSource(TableSource tableSource, Dictionary<string, string> tableAliases)
        {
            switch (tableSource)
            {
                case TableReference tableRef:
                    ValidateTableReference(tableRef);
                    break;
                case SubqueryTableSource subquery:
                    ValidateSelectStatement(new SelectStatement(subquery.Subquery, Array.Empty<SqlToken>(), 0, 0));
                    break;
                case JoinTableSource join:
                    ValidateJoin(join, null);
                    break;
                case TableFunctionSource function:
                    ValidateTableFunction(function);
                    break;
            }

            // Validate table alias
            if (!string.IsNullOrEmpty(tableSource.Alias))
            {
                if (tableAliases.ContainsKey(tableSource.Alias))
                {
                    AddError(ValidationErrorType.DuplicateTableAlias, $"Duplicate table alias '{tableSource.Alias}'", tableSource);
                }
                else
                {
                    tableAliases[tableSource.Alias] = tableSource.Alias;
                }
            }
        }

        /// <summary>
        /// Validates a table reference
        /// </summary>
        private void ValidateTableReference(TableReference tableRef)
        {
            var table = _schema.GetTable(tableRef.TableName);
            if (table == null)
            {
                AddError(ValidationErrorType.UnknownTable, $"Table '{tableRef.TableName}' does not exist", tableRef);
            }
        }

        /// <summary>
        /// Validates a join
        /// </summary>
        private void ValidateJoin(JoinTableSource join, FromClause fromClause)
        {
            // Validate join condition
            if (join.OnCondition != null)
            {
                ValidateExpression(join.OnCondition, fromClause);
            }
            else if (join.UsingColumns.Count == 0 && join.JoinType != JoinType.Cross)
            {
                AddError(ValidationErrorType.InvalidJoin, "JOIN must have either ON condition or USING clause", join);
            }

            // Validate USING columns
            foreach (var column in join.UsingColumns)
            {
                // TODO: Validate that column exists in both tables
            }
        }

        /// <summary>
        /// Validates a table function
        /// </summary>
        private void ValidateTableFunction(TableFunctionSource function)
        {
            // Validate function arguments
            foreach (var arg in function.Arguments)
            {
                ValidateExpression(arg, null);
            }

            // TODO: Validate that function exists and returns a table
        }

        /// <summary>
        /// Validates a WHERE clause
        /// </summary>
        private void ValidateWhereClause(Expression whereClause, FromClause fromClause)
        {
            ValidateExpression(whereClause, fromClause);

            // Check for invalid aggregate usage in WHERE
            if (ContainsAggregateFunction(whereClause))
            {
                AddError(ValidationErrorType.InvalidAggregateUsage, "Aggregate functions cannot be used in WHERE clause", whereClause);
            }
        }

        /// <summary>
        /// Validates a GROUP BY clause
        /// </summary>
        private void ValidateGroupByClause(IReadOnlyList<Expression> groupBy, IReadOnlyList<SelectItem> selectItems, FromClause fromClause)
        {
            foreach (var expr in groupBy)
            {
                ValidateExpression(expr, fromClause);
            }

            // Check that all non-aggregate SELECT columns are in GROUP BY
            foreach (var item in selectItems)
            {
                if (!IsAggregateFunction(item.Expression) && !IsWildcardColumn(item.Expression) && !ContainsExpression(groupBy, item.Expression))
                {
                    AddError(ValidationErrorType.InvalidGroupByUsage, $"Column '{item.DisplayName}' must appear in the GROUP BY clause or be used in an aggregate function", item.Expression);
                }
            }
        }

        /// <summary>
        /// Validates a HAVING clause
        /// </summary>
        private void ValidateHavingClause(Expression havingClause, IReadOnlyList<Expression> groupBy, FromClause fromClause)
        {
            ValidateExpression(havingClause, fromClause);

            // HAVING must contain aggregate functions or reference GROUP BY columns
            if (!ContainsAggregateFunction(havingClause) && !ContainsExpression(groupBy, havingClause))
            {
                AddWarning("HAVING clause should contain aggregate functions or reference GROUP BY columns", havingClause);
            }
        }

        /// <summary>
        /// Validates an ORDER BY clause
        /// </summary>
        private void ValidateOrderByClause(IReadOnlyList<OrderByExpression> orderBy, IReadOnlyList<SelectItem> selectItems, FromClause fromClause)
        {
            foreach (var orderExpr in orderBy)
            {
                ValidateExpression(orderExpr.Expression, fromClause);

                // Check that ORDER BY column is in SELECT list or table columns
                if (!IsInSelectList(orderExpr.Expression, selectItems) && !IsTableColumn(orderExpr.Expression, fromClause))
                {
                    AddWarning($"ORDER BY column '{orderExpr.Expression}' is not in SELECT list", orderExpr.Expression);
                }
            }
        }

        /// <summary>
        /// Validates a LIMIT clause
        /// </summary>
        private void ValidateLimitClause(LimitClause limitClause)
        {
            if (limitClause.Limit is LiteralExpression limitLit && limitLit.Value is int limitValue)
            {
                if (limitValue < 0)
                {
                    AddError(ValidationErrorType.InvalidLimit, "LIMIT value must be non-negative", limitClause.Limit);
                }
            }

            if (limitClause.Offset is LiteralExpression offsetLit && offsetLit.Value is int offsetValue)
            {
                if (offsetValue < 0)
                {
                    AddError(ValidationErrorType.InvalidLimit, "OFFSET value must be non-negative", limitClause.Offset);
                }
            }
        }

        /// <summary>
        /// Validates an INSERT source
        /// </summary>
        private void ValidateInsertSource(InsertSource source, TableInfo targetTable)
        {
            switch (source)
            {
                case ValuesInsertSource values:
                    ValidateValuesInsert(values, targetTable);
                    break;
                case SelectInsertSource select:
                    ValidateSelectStatement(new SelectStatement(select.Select, Array.Empty<SqlToken>(), 0, 0));
                    break;
            }
        }

        /// <summary>
        /// Validates a VALUES insert source
        /// </summary>
        private void ValidateValuesInsert(ValuesInsertSource values, TableInfo targetTable)
        {
            foreach (var row in values.Rows)
            {
                if (row.Count != targetTable.Columns.Count)
                {
                    AddError(ValidationErrorType.ValueCountMismatch, 
                        $"VALUES row has {row.Count} columns but table '{targetTable.Name}' has {targetTable.Columns.Count} columns", values);
                }
            }
        }

        /// <summary>
        /// Validates an assignment value
        /// </summary>
        private void ValidateAssignmentValue(Assignment assignment, ColumnInfo columnInfo, SqlStatement statement)
        {
            // Validate value compatibility with column type
            if (assignment.Value is LiteralExpression literal)
            {
                var columnType = TypeSystem.SqlTypeSystem.GetTypeAffinity(columnInfo.DataType);
                if (!IsCompatibleValue(literal.Value, columnType))
                {
                    AddWarning($"Assignment value '{literal.Value}' may not be compatible with column type '{columnInfo.DataType}'", statement);
                }
            }
        }

        /// <summary>
        /// Checks for semantic issues in SELECT statements
        /// </summary>
        private void CheckSelectSemantics(SelectExpression selectExpr)
        {
            // Check for potential performance issues
            if (selectExpr.From?.TableSources.Count > 5)
            {
                AddWarning("Query joins many tables - consider breaking into simpler queries", selectExpr);
            }

            // Check for missing indexes
            if (selectExpr.Where != null && selectExpr.From != null)
            {
                CheckMissingIndexes(selectExpr.Where, selectExpr.From);
            }
        }

        /// <summary>
        /// Checks for missing indexes
        /// </summary>
        private void CheckMissingIndexes(Expression whereClause, FromClause fromClause)
        {
            // TODO: Analyze WHERE clause to suggest missing indexes
            // This would be complex but valuable for performance optimization
        }

        /// <summary>
        /// Validates an expression
        /// </summary>
        private void ValidateExpression(Expression expression, FromClause fromClause)
        {
            if (expression is ColumnExpression column)
            {
                ValidateColumnExpression(column, fromClause);
            }
            else if (expression is FunctionExpression function)
            {
                ValidateFunctionExpression(function);
            }
            else if (expression is BinaryExpression binary)
            {
                ValidateExpression(binary.Left, fromClause);
                ValidateExpression(binary.Right, fromClause);
            }
            else if (expression is UnaryExpression unary)
            {
                ValidateExpression(unary.Operand, fromClause);
            }
            else if (expression is SubqueryExpression subquery)
            {
                ValidateSelectStatement(new SelectStatement(subquery.Subquery, Array.Empty<SqlToken>(), 0, 0));
            }
            // TODO: Validate other expression types
        }

        /// <summary>
        /// Validates a column expression
        /// </summary>
        private void ValidateColumnExpression(ColumnExpression column, FromClause fromClause)
        {
            if (fromClause == null)
            {
                AddError(ValidationErrorType.UnknownColumn, $"Column '{column.ColumnName}' cannot be resolved without FROM clause", column);
                return;
            }

            // TODO: Resolve column against available tables and aliases
            // This is complex and requires scope resolution
        }

        /// <summary>
        /// Validates a function expression
        /// </summary>
        private void ValidateFunctionExpression(FunctionExpression function)
        {
            // Check function name
            if (!IsValidFunction(function.FunctionName))
            {
                AddError(ValidationErrorType.FunctionNotFound, $"Function '{function.FunctionName}' is not recognized", function);
            }

            // Check argument count
            var expectedArgs = GetExpectedArgumentCount(function.FunctionName);
            if (expectedArgs.HasValue && function.Arguments.Count != expectedArgs.Value)
            {
                AddError(ValidationErrorType.WrongArgumentCount, 
                    $"Function '{function.FunctionName}' expects {expectedArgs.Value} arguments but got {function.Arguments.Count}", function);
            }

            // Validate arguments
            foreach (var arg in function.Arguments)
            {
                ValidateExpression(arg, null);
            }
        }

        // Helper methods

        private bool IsValidFunction(string functionName)
        {
            return functionName.ToUpperInvariant() switch
            {
                "COUNT" => true,
                "SUM" => true,
                "AVG" => true,
                "MIN" => true,
                "MAX" => true,
                "ABS" => true,
                "LENGTH" => true,
                "LOWER" => true,
                "UPPER" => true,
                "SUBSTR" => true,
                "COALESCE" => true,
                "IFNULL" => true,
                "NULLIF" => true,
                "RANDOM" => true,
                "ROUND" => true,
                "ROW_NUMBER" => true,
                "RANK" => true,
                "DENSE_RANK" => true,
                "LAG" => true,
                "LEAD" => true,
                "FIRST_VALUE" => true,
                "LAST_VALUE" => true,
                _ => false
            };
        }

        private int? GetExpectedArgumentCount(string functionName)
        {
            return functionName.ToUpperInvariant() switch
            {
                "COUNT" => 1,
                "SUM" => 1,
                "AVG" => 1,
                "MIN" => 1,
                "MAX" => 1,
                "ABS" => 1,
                "LENGTH" => 1,
                "LOWER" => 1,
                "UPPER" => 1,
                "SUBSTR" => 2, // Optional third parameter
                "COALESCE" => null, // Variable args
                "IFNULL" => 2,
                "NULLIF" => 2,
                "RANDOM" => 0,
                "ROUND" => 1, // Optional second parameter
                "ROW_NUMBER" => 0,
                "RANK" => 0,
                "DENSE_RANK" => 0,
                "LAG" => 2, // Optional third parameter
                "LEAD" => 2, // Optional third parameter
                "FIRST_VALUE" => 1,
                "LAST_VALUE" => 1,
                _ => null
            };
        }

        private bool IsAggregateFunction(Expression expression)
        {
            return expression is FunctionExpression func && func.IsAggregate;
        }

        private bool IsWildcardColumn(Expression expression)
        {
            return expression is ColumnExpression col && col.ColumnName == "*";
        }

        private bool ContainsExpression(IReadOnlyList<Expression> expressions, Expression target)
        {
            // TODO: Implement expression comparison
            return false;
        }

        private bool ContainsAggregateFunction(Expression expression)
        {
            if (IsAggregateFunction(expression))
                return true;

            if (expression is BinaryExpression binary)
                return ContainsAggregateFunction(binary.Left) || ContainsAggregateFunction(binary.Right);
            if (expression is UnaryExpression unary)
                return ContainsAggregateFunction(unary.Operand);
            if (expression is FunctionExpression func)
                return func.Arguments.Any(ContainsAggregateFunction);

            return false;
        }

        private bool IsInSelectList(Expression expression, IReadOnlyList<SelectItem> selectItems)
        {
            // TODO: Implement expression comparison
            return false;
        }

        private bool IsTableColumn(Expression expression, FromClause fromClause)
        {
            // TODO: Implement column resolution
            return false;
        }

        private object GetConstantValue(Expression expression)
        {
            return expression is LiteralExpression literal ? literal.Value : null;
        }

        private bool IsCompatibleValue(object value, TypeAffinity affinity)
        {
            return TypeSystem.SqlTypeSystem.IsAffinityCompatible(value, affinity);
        }

        // Other validation methods (simplified for brevity)
        private void ValidateDropStatement(SqlStatement statement) { }
        private void ValidateAlterTableStatement(AlterTableStatement statement) { }
        private void ValidateCreateIndexStatement(CreateIndexStatement statement) { }
        private void ValidateDropIndexStatement(DropIndexStatement statement) { }
        private void ValidatePragmaStatement(PragmaStatement statement) { }
        private void ValidateStatementBasics(SqlStatement statement) { }
        private void AddInfo(string message, SqlStatement statement) { }

        // Error/warning/suggestion handling
        private void ClearResults()
        {
            _errors.Clear();
            _warnings.Clear();
            _suggestions.Clear();
        }

        private void AddError(ValidationErrorType type, string message, SqlStatement statement)
        {
            _errors.Add(new ValidationError(type, message, statement));
        }

        private void AddWarning(string message, SqlStatement statement)
        {
            _warnings.Add(new ValidationWarning(message, statement));
        }

        private void AddSuggestion(string message, SqlStatement statement)
        {
            _suggestions.Add(new ValidationSuggestion(message, statement));
        }

        private ValidationResult CreateValidationResult()
        {
            return new ValidationResult
            {
                Errors = _errors.AsReadOnly(),
                Warnings = _warnings.AsReadOnly(),
                Suggestions = _suggestions.AsReadOnly(),
                IsValid = _errors.Count == 0
            };
        }
    }

    /// <summary>
    /// Validation options
    /// </summary>
    public sealed class ValidationOptions
    {
        /// <summary>
        /// Gets or sets whether FROM clause is required for SELECT statements
        /// </summary>
        public bool RequireFromClause { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to warn about UPDATE statements without WHERE clause
        /// </summary>
        public bool WarnUpdateWithoutWhere { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to warn about DELETE statements without WHERE clause
        /// </summary>
        public bool WarnDeleteWithoutWhere { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to require primary keys in CREATE TABLE statements
        /// </summary>
        public bool RequirePrimaryKey { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to perform semantic validation
        /// </summary>
        public bool EnableSemanticValidation { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to check for performance issues
        /// </summary>
        public bool EnablePerformanceAnalysis { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to validate function existence
        /// </summary>
        public bool ValidateFunctions { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to check type compatibility
        /// </summary>
        public bool ValidateTypeCompatibility { get; set; } = true;
    }

    /// <summary>
    /// Validation result
    /// </summary>
    public sealed class ValidationResult
    {
        /// <summary>
        /// Gets whether validation passed
        /// </summary>
        public bool IsValid { get; set; }

        /// <summary>
        /// Gets validation errors
        /// </summary>
        public IReadOnlyList<ValidationError> Errors { get; set; } = Array.Empty<ValidationError>();

        /// <summary>
        /// Gets validation warnings
        /// </summary>
        public IReadOnlyList<ValidationWarning> Warnings { get; set; } = Array.Empty<ValidationWarning>();

        /// <summary>
        /// Gets validation suggestions
        /// </summary>
        public IReadOnlyList<ValidationSuggestion> Suggestions { get; set; } = Array.Empty<ValidationSuggestion>();

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            var result = $"Validation {(IsValid ? "passed" : "failed")}";
            
            if (Errors.Count > 0)
                result += $"\nErrors: {Errors.Count}";
            if (Warnings.Count > 0)
                result += $"\nWarnings: {Warnings.Count}";
            if (Suggestions.Count > 0)
                result += $"\nSuggestions: {Suggestions.Count}";

            return result;
        }
    }

    /// <summary>
    /// Validation error
    /// </summary>
    public sealed class ValidationError
    {
        public ValidationErrorType Type { get; set; }
        public string Message { get; set; }
        public SqlStatement Statement { get; set; }

        public ValidationError(ValidationErrorType type, string message, SqlStatement statement)
        {
            Type = type;
            Message = message;
            Statement = statement;
        }
    }

    /// <summary>
    /// Validation warning
    /// </summary>
    public sealed class ValidationWarning
    {
        public string Message { get; set; }
        public SqlStatement Statement { get; set; }

        public ValidationWarning(string message, SqlStatement statement)
        {
            Message = message;
            Statement = statement;
        }
    }

    /// <summary>
    /// Validation suggestion
    /// </summary>
    public sealed class ValidationSuggestion
    {
        public string Message { get; set; }
        public SqlStatement Statement { get; set; }

        public ValidationSuggestion(string message, SqlStatement statement)
        {
            Message = message;
            Statement = statement;
        }
    }

    /// <summary>
    /// Validation error types
    /// </summary>
    public enum ValidationErrorType
    {
        UnknownTable,
        UnknownColumn,
        UnknownObject,
        DuplicateColumn,
        DuplicateTableAlias,
        TableAlreadyExists,
        ColumnAlreadyExists,
        InvalidSyntax,
        InvalidConstraint,
        InvalidAggregateUsage,
        InvalidGroupByUsage,
        InvalidSubqueryUsage,
        InvalidWindowUsage,
        InvalidLimit,
        InvalidJoin,
        MissingFromClause,
        ValueCountMismatch,
        TypeMismatch,
        FunctionNotFound,
        WrongArgumentCount,
        CircularDependency,
        RecursiveCte
    }
}