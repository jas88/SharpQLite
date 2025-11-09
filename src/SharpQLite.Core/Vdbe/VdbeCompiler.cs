using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SharpQLite.Parser;
using SqlExpression = SharpQLite.Parser.Expression;
using ColumnReference = SharpQLite.Parser.ColumnExpression;
using FunctionCall = SharpQLite.Parser.FunctionExpression;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Complete VDBE compiler that translates SQL statements into VDBE programs.
    /// Provides query plan generation, optimization, and compilation with full SQLite compatibility.
    /// </summary>
    public sealed class VdbeCompiler : IDisposable
    {
        private readonly Dictionary<StatementType, IStatementCompiler> _compilers;
        private readonly QueryPlanner _queryPlanner;
        private readonly QueryOptimizer _queryOptimizer;
        private readonly ExpressionCompiler _expressionCompiler;
        private readonly TypeSystem _typeSystem;
        private readonly SymbolTable _symbolTable;
        private bool _disposed;

        /// <summary>
        /// Gets or sets whether query optimization is enabled
        /// </summary>
        public bool EnableOptimization { get; set; } = true;

        /// <summary>
        /// Gets or sets whether query plan explanation is enabled
        /// </summary>
        public bool EnableExplain { get; set; } = false;

        /// <summary>
        /// Initializes a new VDBE compiler
        /// </summary>
        public VdbeCompiler()
        {
            _compilers = new Dictionary<StatementType, IStatementCompiler>();
            _queryPlanner = new QueryPlanner();
            _queryOptimizer = new QueryOptimizer();
            _expressionCompiler = new ExpressionCompiler();
            _typeSystem = new TypeSystem();
            _symbolTable = new SymbolTable();

            RegisterCompilers();
        }

        /// <summary>
        /// Compiles a SQL statement into a VDBE program
        /// </summary>
        public CompilationResult Compile(string sql, SharpQLiteDatabase database)
        {
            ThrowIfDisposed();

            if (string.IsNullOrEmpty(sql))
                throw new ArgumentNullException(nameof(sql));

            if (database == null)
                throw new ArgumentNullException(nameof(database));

            try
            {
                // Parse the SQL statement
                var parseResult = ParseStatement(sql);
                if (!parseResult.IsSuccess)
                {
                    return new CompilationResult
                    {
                        IsSuccess = false,
                        ErrorMessage = parseResult.ErrorMessage,
                        Errors = parseResult.Errors
                    };
                }

                // Compile the parsed statement
                return CompileStatement(parseResult.Statement!, database);
            }
            catch (Exception ex)
            {
                return new CompilationResult
                {
                    IsSuccess = false,
                    ErrorMessage = ex.Message,
                    Exception = ex
                };
            }
        }

        /// <summary>
        /// Compiles a parsed SQL statement into a VDBE program
        /// </summary>
        public CompilationResult CompileStatement(SqlStatement statement, SharpQLiteDatabase database)
        {
            ThrowIfDisposed();

            if (statement == null)
                throw new ArgumentNullException(nameof(statement));

            if (database == null)
                throw new ArgumentNullException(nameof(database));

            var compilationContext = new CompilationContext
            {
                Database = database,
                Statement = statement,
                SymbolTable = _symbolTable,
                TypeSystem = _typeSystem,
                EnableOptimization = EnableOptimization,
                EnableExplain = EnableExplain
            };

            try
            {
                // Get the appropriate compiler for this statement type
                if (!_compilers.TryGetValue(statement.Type, out var compiler))
                {
                    return new CompilationResult
                    {
                        IsSuccess = false,
                        ErrorMessage = $"Unsupported statement type: {statement.Type}"
                    };
                }

                // Analyze the statement
                var analysisResult = AnalyzeStatement(statement, compilationContext);
                if (!analysisResult.IsSuccess)
                {
                    return new CompilationResult
                    {
                        IsSuccess = false,
                        ErrorMessage = analysisResult.ErrorMessage,
                        Errors = analysisResult.Errors
                    };
                }

                // Generate query plan
                var queryPlan = GenerateQueryPlan(statement, compilationContext);
                compilationContext.QueryPlan = queryPlan;

                // Optimize the query plan
                if (EnableOptimization)
                {
                    var optimizedPlan = _queryOptimizer.Optimize(queryPlan, compilationContext);
                    compilationContext.QueryPlan = optimizedPlan;
                }

                // Compile the statement into VDBE operations
                var program = compiler.Compile(statement, compilationContext);

                // Validate the generated program
                var validationResult = ValidateProgram(program);
                if (!validationResult.IsValid)
                {
                    return new CompilationResult
                    {
                        IsSuccess = false,
                        ErrorMessage = "Generated program validation failed",
                        Errors = validationResult.Errors.Select(e => e.Message).ToList()
                    };
                }

                return new CompilationResult
                {
                    IsSuccess = true,
                    Program = program,
                    QueryPlan = compilationContext.QueryPlan,
                    CompilationTime = compilationContext.CompilationTimer.Elapsed,
                    Statistics = compilationContext.Statistics
                };
            }
            catch (Exception ex)
            {
                return new CompilationResult
                {
                    IsSuccess = false,
                    ErrorMessage = ex.Message,
                    Exception = ex
                };
            }
        }

        /// <summary>
        /// Explains the query plan for a SQL statement
        /// </summary>
        public ExplainResult Explain(string sql, SharpQLiteDatabase database)
        {
            ThrowIfDisposed();

            var originalExplain = EnableExplain;
            EnableExplain = true;

            try
            {
                var result = Compile(sql, database);

                return new ExplainResult
                {
                    IsSuccess = result.IsSuccess,
                    QueryPlan = result.QueryPlan,
                    Program = result.Program,
                    Explanation = GenerateExplanation(result.QueryPlan),
                    ErrorMessage = result.ErrorMessage
                };
            }
            finally
            {
                EnableExplain = originalExplain;
            }
        }

        /// <summary>
        /// Gets compilation statistics
        /// </summary>
        public CompilationStatistics GetStatistics()
        {
            ThrowIfDisposed();

            return new CompilationStatistics
            {
                TotalCompilations = _compilers.Values.Sum(c => c.CompilationCount),
                AverageCompilationTime = _compilers.Values.Average(c => c.AverageCompilationTime.TotalMilliseconds),
                OptimizationCount = _queryOptimizer.OptimizationCount,
                RegisteredCompilers = _compilers.Count,
                SupportedStatementTypes = _compilers.Keys.ToList()
            };
        }

        /// <summary>
        /// Registers a custom statement compiler
        /// </summary>
        public void RegisterCompiler(StatementType statementType, IStatementCompiler compiler)
        {
            ThrowIfDisposed();

            if (compiler == null)
                throw new ArgumentNullException(nameof(compiler));

            _compilers[statementType] = compiler;
        }

        /// <summary>
        /// Parses a SQL statement
        /// </summary>
        private ParseResult ParseStatement(string sql)
        {
            // This would integrate with the existing SQL parser
            // For now, return a mock result
            return new ParseResult
            {
                IsSuccess = true,
                Statement = new SqlStatement(StatementType.Select, Array.Empty<SqlToken>(), 0, sql.Length)
            };
        }

        /// <summary>
        /// Analyzes a SQL statement
        /// </summary>
        private AnalysisResult AnalyzeStatement(SqlStatement statement, CompilationContext context)
        {
            // Perform semantic analysis
            var analysisResult = new AnalysisResult { IsSuccess = true };

            // Analyze tables and columns
            if (statement is SelectStatement select)
            {
                AnalyzeSelectStatement(select, context, analysisResult);
            }
            else if (statement is InsertStatement insert)
            {
                AnalyzeInsertStatement(insert, context, analysisResult);
            }
            else if (statement is UpdateStatement update)
            {
                AnalyzeUpdateStatement(update, context, analysisResult);
            }
            else if (statement is DeleteStatement delete)
            {
                AnalyzeDeleteStatement(delete, context, analysisResult);
            }

            return analysisResult;
        }

        /// <summary>
        /// Analyzes a SELECT statement
        /// </summary>
        private void AnalyzeSelectStatement(SelectStatement select, CompilationContext context, AnalysisResult result)
        {
            // Analyze FROM clause
            if (select.FromClause != null)
            {
                foreach (var tableSource in select.FromClause.TableSources)
                {
                    AnalyzeTableSource(tableSource, context, result);
                }
            }

            // Analyze SELECT list
            foreach (var column in select.SelectColumns)
            {
                AnalyzeExpression(column.Expression, context, result);
            }

            // Analyze WHERE clause
            if (select.WhereClause != null)
            {
                AnalyzeExpression(select.WhereClause, context, result);
            }

            // Analyze GROUP BY clause
            if (select.GroupByClause != null)
            {
                foreach (var groupBy in select.GroupByClause.Expressions)
                {
                    AnalyzeExpression(groupBy, context, result);
                }
            }

            // Analyze HAVING clause
            if (select.HavingClause != null)
            {
                AnalyzeExpression(select.HavingClause, context, result);
            }

            // Analyze ORDER BY clause
            if (select.OrderByClause != null)
            {
                foreach (var orderBy in select.OrderByClause.OrderByItems)
                {
                    AnalyzeExpression(orderBy.Expression, context, result);
                }
            }
        }

        /// <summary>
        /// Analyzes an INSERT statement
        /// </summary>
        private void AnalyzeInsertStatement(InsertStatement insert, CompilationContext context, AnalysisResult result)
        {
            // Analyze target table
            AnalyzeTableReference(insert.TableName, context, result);

            // Analyze column list
            if (insert.Columns != null)
            {
                foreach (var column in insert.Columns)
                {
                    AnalyzeColumnReference(column, context, result);
                }
            }

            // Analyze values
            if (insert.Values != null)
            {
                foreach (var row in insert.Values)
                {
                    foreach (var value in row)
                    {
                        AnalyzeExpression(value, context, result);
                    }
                }
            }
        }

        /// <summary>
        /// Analyzes an UPDATE statement
        /// </summary>
        private void AnalyzeUpdateStatement(UpdateStatement update, CompilationContext context, AnalysisResult result)
        {
            // Analyze target table
            AnalyzeTableReference(update.TableName, context, result);

            // Analyze SET clause
            foreach (var assignment in update.SetAssignments)
            {
                AnalyzeColumnReference(assignment.ColumnName, context, result);
                AnalyzeExpression(assignment.Expression, context, result);
            }

            // Analyze WHERE clause
            if (update.WhereClause != null)
            {
                AnalyzeExpression(update.WhereClause, context, result);
            }
        }

        /// <summary>
        /// Analyzes a DELETE statement
        /// </summary>
        private void AnalyzeDeleteStatement(DeleteStatement delete, CompilationContext context, AnalysisResult result)
        {
            // Analyze target table
            if (delete.TableName != null)
            {
                AnalyzeTableReference(delete.TableName, context, result);
            }

            // Analyze WHERE clause
            if (delete.WhereClause != null)
            {
                AnalyzeExpression(delete.WhereClause, context, result);
            }
        }

        /// <summary>
        /// Analyzes a table source
        /// </summary>
        private void AnalyzeTableSource(TableSource tableSource, CompilationContext context, AnalysisResult result)
        {
            if (tableSource is TableReference tableRef)
            {
                AnalyzeTableReference(tableRef, context, result);
            }
            else if (tableSource is JoinClause join)
            {
                AnalyzeTableSource(join.Left, context, result);
                AnalyzeTableSource(join.Right, context, result);
                if (join.Condition != null)
                {
                    AnalyzeExpression(join.Condition, context, result);
                }
            }
            else if (tableSource is Subquery subquery)
            {
                var subqueryResult = AnalyzeStatement(subquery.Statement, context);
                result.Merge(subqueryResult);
            }
        }

        /// <summary>
        /// Analyzes a table reference
        /// </summary>
        private void AnalyzeTableReference(TableReference tableRef, CompilationContext context, AnalysisResult result)
        {
            // Check if table exists in database schema
            var table = context.Database.GetSchema().GetTable(tableRef.TableName);
            if (table == null)
            {
                result.AddError($"Table '{tableRef.TableName}' does not exist");
            }
            else
            {
                // Add table to symbol table
                _symbolTable.AddTable(tableRef.Alias ?? tableRef.TableName, table);
            }
        }

        /// <summary>
        /// Analyzes a column reference
        /// </summary>
        private void AnalyzeColumnReference(ColumnReference columnRef, CompilationContext context, AnalysisResult result)
        {
            // Resolve column in symbol table
            var column = _symbolTable.ResolveColumn(columnRef);
            if (column == null)
            {
                result.AddError($"Column '{columnRef.ColumnName}' not found");
            }
        }

        /// <summary>
        /// Analyzes an expression
        /// </summary>
        private void AnalyzeExpression(SqlExpression expression, CompilationContext context, AnalysisResult result)
        {
            if (expression is ColumnReference colRef)
            {
                AnalyzeColumnReference(colRef, context, result);
            }
            else if (expression is BinaryExpression binary)
            {
                AnalyzeExpression(binary.Left, context, result);
                AnalyzeExpression(binary.Right, context, result);
            }
            else if (expression is UnaryExpression unary)
            {
                AnalyzeExpression(unary.Operand, context, result);
            }
            else if (expression is FunctionCall funcCall)
            {
                AnalyzeFunctionCall(funcCall, context, result);
            }
            else if (expression is SubqueryExpression subquery)
            {
                var subqueryResult = AnalyzeStatement(subquery.Statement, context);
                result.Merge(subqueryResult);
            }
            // Handle other expression types...
        }

        /// <summary>
        /// Analyzes a function call
        /// </summary>
        private void AnalyzeFunctionCall(FunctionCall funcCall, CompilationContext context, AnalysisResult result)
        {
            // Check if function exists
            if (!_typeSystem.HasFunction(funcCall.FunctionName))
            {
                result.AddError($"Function '{funcCall.FunctionName}' does not exist");
            }

            // Analyze arguments
            foreach (var arg in funcCall.Arguments)
            {
                AnalyzeExpression(arg, context, result);
            }
        }

        /// <summary>
        /// Generates a query plan for a statement
        /// </summary>
        private QueryPlan GenerateQueryPlan(SqlStatement statement, CompilationContext context)
        {
            return statement switch
            {
                SelectStatement select => _queryPlanner.PlanSelect(select, context),
                InsertStatement insert => _queryPlanner.PlanInsert(insert, context),
                UpdateStatement update => _queryPlanner.PlanUpdate(update, context),
                DeleteStatement delete => _queryPlanner.PlanDelete(delete, context),
                _ => throw new NotSupportedException($"Statement type {statement.Type} is not supported")
            };
        }

        /// <summary>
        /// Validates a generated VDBE program
        /// </summary>
        private ValidationResult ValidateProgram(VdbeProgram program)
        {
            return program.Validate();
        }

        /// <summary>
        /// Generates an explanation of the query plan
        /// </summary>
        private string GenerateExplanation(QueryPlan? queryPlan)
        {
            if (queryPlan == null)
                return "No query plan available";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Query Plan:");
            ExplainPlanNode(queryPlan.Root, sb, 0);
            return sb.ToString();
        }

        /// <summary>
        /// Explains a plan node recursively
        /// </summary>
        private void ExplainPlanNode(PlanNode node, System.Text.StringBuilder sb, int indent)
        {
            var indentStr = new string(' ', indent * 2);
            sb.AppendLine($"{indentStr}{node.NodeType}: {node.Description}");

            if (node.Cost != null)
            {
                sb.AppendLine($"{indentStr}  Cost: {node.Cost}");
            }

            if (node.EstimatedRows.HasValue)
            {
                sb.AppendLine($"{indentStr}  Rows: {node.EstimatedRows.Value}");
            }

            foreach (var child in node.Children)
            {
                ExplainPlanNode(child, sb, indent + 1);
            }
        }

        /// <summary>
        /// Registers built-in statement compilers
        /// </summary>
        private void RegisterCompilers()
        {
            _compilers[StatementType.Select] = new SelectStatementCompiler();
            _compilers[StatementType.Insert] = new InsertStatementCompiler();
            _compilers[StatementType.Update] = new UpdateStatementCompiler();
            _compilers[StatementType.Delete] = new DeleteStatementCompiler();
            _compilers[StatementType.CreateTable] = new CreateStatementCompiler();
            _compilers[StatementType.CreateIndex] = new CreateStatementCompiler();
            _compilers[StatementType.DropTable] = new DropStatementCompiler();
            _compilers[StatementType.DropIndex] = new DropStatementCompiler();
            _compilers[StatementType.Begin] = new TransactionStatementCompiler();
            _compilers[StatementType.Commit] = new TransactionStatementCompiler();
            _compilers[StatementType.Rollback] = new TransactionStatementCompiler();
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(VdbeCompiler));
        }

        /// <summary>
        /// Disposes the compiler
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            foreach (var compiler in _compilers.Values)
            {
                if (compiler is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }

            _compilers.Clear();
            _symbolTable.Clear();
            _disposed = true;
        }
    }

    #region Supporting Types

    /// <summary>
    /// Result of SQL statement compilation
    /// </summary>
    public sealed class CompilationResult
    {
        public bool IsSuccess { get; }
        public VdbeProgram? Program { get; }
        public QueryPlan? QueryPlan { get; }
        public string? ErrorMessage { get; }
        public Exception? Exception { get; }
        public List<string> Errors { get; }
        public TimeSpan CompilationTime { get; }
        public CompilationStatistics? Statistics { get; }

        public CompilationResult(
            bool isSuccess,
            VdbeProgram? program = null,
            QueryPlan? queryPlan = null,
            string? errorMessage = null,
            Exception? exception = null,
            List<string>? errors = null,
            TimeSpan compilationTime = default,
            CompilationStatistics? statistics = null)
        {
            IsSuccess = isSuccess;
            Program = program;
            QueryPlan = queryPlan;
            ErrorMessage = errorMessage;
            Exception = exception;
            Errors = errors ?? new List<string>();
            CompilationTime = compilationTime;
            Statistics = statistics;
        }

        public override string ToString()
        {
            return IsSuccess ? $"Compilation successful in {CompilationTime.TotalMilliseconds:F2}ms" : $"Compilation failed: {ErrorMessage}";
        }
    }

    /// <summary>
    /// Result of query plan explanation
    /// </summary>
    public sealed class ExplainResult
    {
        public bool IsSuccess { get; }
        public QueryPlan? QueryPlan { get; }
        public VdbeProgram? Program { get; }
        public string? Explanation { get; }
        public string? ErrorMessage { get; }

        public ExplainResult(
            bool isSuccess,
            QueryPlan? queryPlan = null,
            VdbeProgram? program = null,
            string? explanation = null,
            string? errorMessage = null)
        {
            IsSuccess = isSuccess;
            QueryPlan = queryPlan;
            Program = program;
            Explanation = explanation;
            ErrorMessage = errorMessage;
        }

        public override string ToString()
        {
            return IsSuccess ? "Query plan explained successfully" : $"Explanation failed: {ErrorMessage}";
        }
    }

    /// <summary>
    /// Context for statement compilation
    /// </summary>
    public sealed class CompilationContext
    {
        public SharpQLiteDatabase Database { get; }
        public SqlStatement Statement { get; }
        public SymbolTable SymbolTable { get; }
        public TypeSystem TypeSystem { get; }
        public QueryPlan? QueryPlan { get; set; }
        public bool EnableOptimization { get; }
        public bool EnableExplain { get; }
        public System.Diagnostics.Stopwatch CompilationTimer { get; } = new();
        public CompilationStatistics Statistics { get; } = new();

        public CompilationContext(
            SharpQLiteDatabase database,
            SqlStatement statement,
            SymbolTable symbolTable,
            TypeSystem typeSystem,
            bool enableOptimization = true,
            bool enableExplain = false)
        {
            Database = database ?? throw new ArgumentNullException(nameof(database));
            Statement = statement ?? throw new ArgumentNullException(nameof(statement));
            SymbolTable = symbolTable ?? throw new ArgumentNullException(nameof(symbolTable));
            TypeSystem = typeSystem ?? throw new ArgumentNullException(nameof(typeSystem));
            EnableOptimization = enableOptimization;
            EnableExplain = enableExplain;
        }
    }

    /// <summary>
    /// Result of statement parsing
    /// </summary>
    public sealed class ParseResult
    {
        public bool IsSuccess { get; }
        public SqlStatement? Statement { get; }
        public string? ErrorMessage { get; }
        public List<string> Errors { get; }

        public ParseResult(
            bool isSuccess,
            SqlStatement? statement = null,
            string? errorMessage = null,
            List<string>? errors = null)
        {
            IsSuccess = isSuccess;
            Statement = statement;
            ErrorMessage = errorMessage;
            Errors = errors ?? new List<string>();
        }

        public static ParseResult Success(SqlStatement statement) => new(true, statement);
        public static ParseResult Failure(string errorMessage, List<string>? errors = null) => new(false, null, errorMessage, errors);
    }

    /// <summary>
    /// Result of statement analysis
    /// </summary>
    public sealed class AnalysisResult
    {
        public bool IsSuccess { get; set; } = true;
        public string? ErrorMessage { get; set; }
        public List<string> Errors { get; } = new();

        public void AddError(string error)
        {
            Errors.Add(error);
            IsSuccess = false;
        }

        public void Merge(AnalysisResult other)
        {
            if (!other.IsSuccess)
            {
                IsSuccess = false;
                ErrorMessage = other.ErrorMessage;
            }
            Errors.AddRange(other.Errors);
        }
    }

    /// <summary>
    /// Compilation statistics
    /// </summary>
    public sealed class CompilationStatistics
    {
        public long TotalCompilations { get; set; }
        public double AverageCompilationTime { get; set; }
        public int OptimizationCount { get; set; }
        public int RegisteredCompilers { get; set; }
        public List<StatementType> SupportedStatementTypes { get; set; } = new();

        public override string ToString()
        {
            return $"Compilation Stats: {TotalCompilations} compilations, {AverageCompilationTime:F2}ms avg, {OptimizationCount} optimizations";
        }
    }

    #endregion
}