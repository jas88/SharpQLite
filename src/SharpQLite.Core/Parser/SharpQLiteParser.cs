using System;
using System.Collections.Generic;
using QueryPlanNs = SharpQLite.QueryPlan;
using SharpQLite.TypeSystem;
using SharpQLite.Validation;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Main SharpQLite parser entry point that integrates tokenization, parsing, validation, and query planning.
    /// Provides a complete SQL parsing and analysis pipeline for SharpQLite Phase 2.
    /// </summary>
    public sealed class SharpQLiteParser : IDisposable
    {
        private readonly SqlParserEngine _parser;
        private readonly DatabaseSchema _schema;
        private readonly QueryPlanNs.QueryPlanGenerator _planGenerator;
        private readonly SqlValidator _validator;
        private readonly QueryPlanNs.QueryPlanAnalyzer _planAnalyzer;
        private readonly Dictionary<string, QueryPlanNs.QueryPlan> _planCache;
        private readonly ParserOptions _options;
        private bool _disposed;

        /// <summary>
        /// Initializes a new SharpQLite parser
        /// </summary>
        /// <param name="schema">Database schema for validation and optimization</param>
        /// <param name="options">Parser options</param>
        public SharpQLiteParser(DatabaseSchema schema = null, ParserOptions options = null)
        {
            _parser = new SqlParserEngine();
            _schema = schema ?? new DatabaseSchema();
            _planGenerator = new QueryPlanNs.QueryPlanGenerator(_schema, options?.OptimizerOptions);
            _validator = new SqlValidator(_schema, options?.ValidationOptions);
            _planAnalyzer = new QueryPlanNs.QueryPlanAnalyzer();
            _planCache = new Dictionary<string, QueryPlanNs.QueryPlan>();
            _options = options ?? new ParserOptions();
        }

        /// <summary>
        /// Parses a SQL statement and returns the parsed AST
        /// </summary>
        /// <param name="sql">The SQL statement to parse</param>
        /// <returns>The parsed statement</returns>
        public ParseResult Parse(string sql)
        {
            ThrowIfDisposed();

            var statement = _parser.Parse(sql);
            var result = new ParseResult
            {
                Statement = statement,
                IsSuccess = _parser.IsSuccess,
                Errors = _parser.Errors,
                Tokens = _parser.Tokens
            };

            return result;
        }

        /// <summary>
        /// Parses and validates a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to parse and validate</param>
        /// <returns>The parse and validation result</returns>
        public ParseAndValidateResult ParseAndValidate(string sql)
        {
            ThrowIfDisposed();

            var parseResult = Parse(sql);
            var validationResult = ValidationResult.Empty;

            if (parseResult.IsSuccess)
            {
                validationResult = _validator.Validate(parseResult.Statement);
            }

            return new ParseAndValidateResult
            {
                ParseResult = parseResult,
                ValidationResult = validationResult,
                IsSuccess = parseResult.IsSuccess && validationResult.IsValid
            };
        }

        /// <summary>
        /// Parses, validates, and generates a query plan for a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to process</param>
        /// <returns>The complete processing result</returns>
        public CompleteProcessingResult Process(string sql)
        {
            ThrowIfDisposed();

            var parseAndValidateResult = ParseAndValidate(sql);
            QueryPlanNs.QueryPlan queryPlan = null;
            QueryPlanNs.QueryPlanAnalysis planAnalysis = null;
            QueryPlanNs.QueryPlanMetrics planMetrics = null;

            if (parseAndValidateResult.IsSuccess)
            {
                // Check cache first
                var cacheKey = GetCacheKey(sql);
                if (_options.EnablePlanCaching && _planCache.TryGetValue(cacheKey, out queryPlan))
                {
                    planAnalysis = _planAnalyzer.Analyze(queryPlan);
                    planMetrics = _planAnalyzer.GetMetrics(queryPlan);
                }
                else
                {
                    // Generate new plan
                    queryPlan = _planGenerator.GeneratePlan(parseAndValidateResult.Statement);
                    planAnalysis = _planAnalyzer.Analyze(queryPlan);
                    planMetrics = _planAnalyzer.GetMetrics(queryPlan);

                    // Cache the plan
                    if (_options.EnablePlanCaching && queryPlan != null)
                    {
                        _planCache[cacheKey] = queryPlan;
                    }
                }
            }

            return new CompleteProcessingResult
            {
                ParseAndValidateResult = parseAndValidateResult,
                QueryPlan = queryPlan,
                PlanAnalysis = planAnalysis,
                PlanMetrics = planMetrics,
                IsSuccess = parseAndValidateResult.IsSuccess && queryPlan != null
            };
        }

        /// <summary>
        /// Parses multiple SQL statements (script mode)
        /// </summary>
        /// <param name="sqlScript">The SQL script to parse</param>
        /// <returns>The parse result</returns>
        public ScriptParseResult ParseScript(string sqlScript)
        {
            ThrowIfDisposed();

            var statements = _parser.ParseScript(sqlScript);
            var result = new ScriptParseResult
            {
                Statements = statements,
                IsSuccess = _parser.IsSuccess,
                Errors = _parser.Errors,
                Tokens = _parser.Tokens
            };

            return result;
        }

        /// <summary>
        /// Explains a query plan for a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to explain</param>
        /// <returns>The query plan explanation</returns>
        public string Explain(string sql)
        {
            ThrowIfDisposed();

            var processResult = Process(sql);
            
            if (!processResult.IsSuccess)
            {
                return "Failed to parse or validate the SQL statement:\n" + 
                       string.Join("\n", processResult.ParseResult.Errors);
            }

            if (processResult.QueryPlan == null)
            {
                return "No query plan was generated.";
            }

            return processResult.QueryPlan.Explain();
        }

        /// <summary>
        /// Formats a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to format</param>
        /// <returns>The formatted SQL statement</returns>
        public string Format(string sql)
        {
            ThrowIfDisposed();

            var parseResult = Parse(sql);
            
            if (!parseResult.IsSuccess)
            {
                return sql; // Return original if parsing failed
            }

            var formatter = new SqlFormatter(_options.FormattingOptions);
            return formatter.Format(parseResult.Statement);
        }

        /// <summary>
        /// Updates the database schema
        /// </summary>
        /// <param name="schema">The new database schema</param>
        public void UpdateSchema(DatabaseSchema schema)
        {
            if (schema == null)
                throw new ArgumentNullException(nameof(schema));

            _schema.Clear();
            foreach (var table in schema.Tables)
            {
                _schema.AddTable(table);
            }
            foreach (var index in schema.Indexes)
            {
                _schema.AddIndex(index);
            }
            foreach (var trigger in schema.Triggers)
            {
                _schema.AddTrigger(trigger);
            }
            foreach (var view in schema.Views)
            {
                _schema.AddView(view);
            }

            // Clear plan cache when schema changes
            _planCache.Clear();
        }

        /// <summary>
        /// Updates table statistics for query optimization
        /// </summary>
        /// <param name="tableName">Table name</param>
        /// <param name="statistics">Table statistics</param>
        public void UpdateStatistics(string tableName, TableStatistics statistics)
        {
            _planGenerator.UpdateStatistics(tableName, statistics);
        }

        /// <summary>
        /// Clears the query plan cache
        /// </summary>
        public void ClearPlanCache()
        {
            _planCache.Clear();
        }

        /// <summary>
        /// Gets parser statistics
        /// </summary>
        public ParserStatistics GetStatistics()
        {
            return new ParserStatistics
            {
                PlanCacheSize = _planCache.Count,
                MaxPlanCacheSize = _options.MaxPlanCacheSize,
                CacheHitRate = 0.0, // TODO: Implement cache hit tracking
                TotalParsedStatements = 0, // TODO: Implement statistics tracking
                TotalValidationErrors = 0, // TODO: Implement statistics tracking
                TotalPlanGenerationTime = TimeSpan.Zero // TODO: Implement timing
            };
        }

        /// <summary>
        /// Gets information about supported SQL features
        /// </summary>
        public FeatureSupport GetFeatureSupport()
        {
            return new FeatureSupport
            {
                SupportsDml = true,
                SupportsDdl = true, // Basic DDL support
                SupportsTransactions = true,
                SupportsWindowFunctions = true,
                SupportsCte = true,
                SupportsSubqueries = true,
                SupportsJoins = true,
                SupportsAggregates = true,
                SupportsIndexes = true,
                SupportsTriggers = true, // Basic support
                SupportsViews = true, // Basic support
                SupportsPragmas = true,
                SupportsExplain = true,
                MaxIdentifierLength = 1000, // SQLite limit
                MaxColumnsPerTable = 1000, // SQLite limit
                MaxTablesPerQuery = 64, // Practical limit
                SupportedJoinTypes = Enum.GetValues<JoinType>(),
                SupportedDataTypes = new[] { "INTEGER", "TEXT", "REAL", "BLOB", "NUMERIC" }
            };
        }

        /// <summary>
        /// Generates a cache key for SQL statements
        /// </summary>
        private string GetCacheKey(string sql)
        {
            // Simple cache key - in a real implementation, you might want to normalize the SQL
            return sql?.Trim().ToUpperInvariant() ?? string.Empty;
        }

        /// <summary>
        /// Throws if the parser has been disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SharpQLiteParser));
        }

        /// <summary>
        /// Disposes the parser resources
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _parser?.Dispose();
                _planCache.Clear();
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// Parser configuration options
    /// </summary>
    public sealed class ParserOptions
    {
        /// <summary>
        /// Gets or sets validation options
        /// </summary>
        public ValidationOptions ValidationOptions { get; set; } = new ValidationOptions();

        /// <summary>
        /// Gets or sets optimizer options
        /// </summary>
        public QueryOptimizerOptions OptimizerOptions { get; set; } = new QueryOptimizerOptions();

        /// <summary>
        /// Gets or sets formatting options
        /// </summary>
        public FormattingOptions FormattingOptions { get; set; } = new FormattingOptions();

        /// <summary>
        /// Gets or sets whether to enable query plan caching
        /// </summary>
        public bool EnablePlanCaching { get; set; } = true;

        /// <summary>
        /// Gets or sets the maximum plan cache size
        /// </summary>
        public int MaxPlanCacheSize { get; set; } = 1000;

        /// <summary>
        /// Gets or sets whether to enable detailed error reporting
        /// </summary>
        public bool EnableDetailedErrors { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable performance monitoring
        /// </summary>
        public bool EnablePerformanceMonitoring { get; set; } = false;

        /// <summary>
        /// Gets or sets the maximum SQL statement length
        /// </summary>
        public int MaxStatementLength { get; set; } = 1000000; // 1MB default
    }

    /// <summary>
    /// Formatting options for SQL statements
    /// </summary>
    public sealed class FormattingOptions
    {
        /// <summary>
        /// Gets or sets the indentation string
        /// </summary>
        public string Indentation { get; set; } = "  ";

        /// <summary>
        /// Gets or sets whether to use uppercase keywords
        /// </summary>
        public bool UppercaseKeywords { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to align column lists
        /// </summary>
        public bool AlignColumns { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to place commas at start of line
        /// </summary>
        public bool CommaFirst { get; set; } = false;

        /// <summary>
        /// Gets or sets the maximum line length
        /// </summary>
        public int MaxLineLength { get; set; } = 120;

        /// <summary>
        /// Gets or sets whether to format table aliases consistently
        /// </summary>
        public bool ConsistentAliases { get; set; } = true;
    }

    /// <summary>
    /// Result of parsing a SQL statement
    /// </summary>
    public sealed class ParseResult
    {
        /// <summary>
        /// Gets the parsed statement
        /// </summary>
        public SqlStatement Statement { get; set; }

        /// <summary>
        /// Gets whether parsing succeeded
        /// </summary>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// Gets the parsing errors
        /// </summary>
        public IReadOnlyList<SqlParseError> Errors { get; set; } = Array.Empty<SqlParseError>();

        /// <summary>
        /// Gets the tokens
        /// </summary>
        public IReadOnlyList<SqlToken> Tokens { get; set; } = Array.Empty<SqlToken>();
    }

    /// <summary>
    /// Result of parsing and validating a SQL statement
    /// </summary>
    public sealed class ParseAndValidateResult
    {
        /// <summary>
        /// Gets the parse result
        /// </summary>
        public ParseResult ParseResult { get; set; }

        /// <summary>
        /// Gets the validation result
        /// </summary>
        public ValidationResult ValidationResult { get; set; } = ValidationResult.Empty;

        /// <summary>
        /// Gets whether parsing and validation succeeded
        /// </summary>
        public bool IsSuccess { get; set; }
    }

    /// <summary>
    /// Result of complete processing (parse, validate, plan)
    /// </summary>
    public sealed class CompleteProcessingResult
    {
        /// <summary>
        /// Gets the parse and validate result
        /// </summary>
        public ParseAndValidateResult ParseAndValidateResult { get; set; }

        /// <summary>
        /// Gets the generated query plan
        /// </summary>
        public QueryPlanNs.QueryPlan QueryPlan { get; set; }

        /// <summary>
        /// Gets the query plan analysis
        /// </summary>
        public QueryPlanNs.QueryPlanAnalysis PlanAnalysis { get; set; }

        /// <summary>
        /// Gets the query plan metrics
        /// </summary>
        public QueryPlanNs.QueryPlanMetrics PlanMetrics { get; set; }

        /// <summary>
        /// Gets whether complete processing succeeded
        /// </summary>
        public bool IsSuccess { get; set; }
    }

    /// <summary>
    /// Result of parsing a SQL script
    /// </summary>
    public sealed class ScriptParseResult
    {
        /// <summary>
        /// Gets the parsed statements
        /// </summary>
        public IReadOnlyList<SqlStatement> Statements { get; set; } = Array.Empty<SqlStatement>();

        /// <summary>
        /// Gets whether parsing succeeded
        /// </summary>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// Gets the parsing errors
        /// </summary>
        public IReadOnlyList<SqlParseError> Errors { get; set; } = Array.Empty<SqlParseError>();

        /// <summary>
        /// Gets the tokens
        /// </summary>
        public IReadOnlyList<SqlToken> Tokens { get; set; } = Array.Empty<SqlToken>();
    }

    /// <summary>
    /// Parser statistics
    /// </summary>
    public sealed class ParserStatistics
    {
        /// <summary>
        /// Gets the current plan cache size
        /// </summary>
        public int PlanCacheSize { get; set; }

        /// <summary>
        /// Gets the maximum plan cache size
        /// </summary>
        public int MaxPlanCacheSize { get; set; }

        /// <summary>
        /// Gets the cache hit rate
        /// </summary>
        public double CacheHitRate { get; set; }

        /// <summary>
        /// Gets the total number of parsed statements
        /// </summary>
        public long TotalParsedStatements { get; set; }

        /// <summary>
        /// Gets the total number of validation errors
        /// </summary>
        public long TotalValidationErrors { get; set; }

        /// <summary>
        /// Gets the total plan generation time
        /// </summary>
        public TimeSpan TotalPlanGenerationTime { get; set; }

        /// <summary>
        /// Returns a string representation
        /// </summary>
        public override string ToString()
        {
            return $"Parser Statistics:\n" +
                   $"  Plan Cache: {PlanCacheSize}/{MaxPlanCacheSize}\n" +
                   $"  Cache Hit Rate: {CacheHitRate:P1}\n" +
                   $"  Total Statements: {TotalParsedStatements:N0}\n" +
                   $"  Validation Errors: {TotalValidationErrors:N0}\n" +
                   $"  Plan Generation Time: {TotalPlanGenerationTime.TotalMilliseconds:F1}ms";
        }
    }

    /// <summary>
    /// Information about supported SQL features
    /// </summary>
    public sealed class FeatureSupport
    {
        /// <summary>
        /// Gets whether DML statements are supported
        /// </summary>
        public bool SupportsDml { get; set; }

        /// <summary>
        /// Gets whether DDL statements are supported
        /// </summary>
        public bool SupportsDdl { get; set; }

        /// <summary>
        /// Gets whether transactions are supported
        /// </summary>
        public bool SupportsTransactions { get; set; }

        /// <summary>
        /// Gets whether window functions are supported
        /// </summary>
        public bool SupportsWindowFunctions { get; set; }

        /// <summary>
        /// Gets whether CTEs are supported
        /// </summary>
        public bool SupportsCte { get; set; }

        /// <summary>
        /// Gets whether subqueries are supported
        /// </summary>
        public bool SupportsSubqueries { get; set; }

        /// <summary>
        /// Gets whether joins are supported
        /// </summary>
        public bool SupportsJoins { get; set; }

        /// <summary>
        /// Gets whether aggregate functions are supported
        /// </summary>
        public bool SupportsAggregates { get; set; }

        /// <summary>
        /// Gets whether indexes are supported
        /// </summary>
        public bool SupportsIndexes { get; set; }

        /// <summary>
        /// Gets whether triggers are supported
        /// </summary>
        public bool SupportsTriggers { get; set; }

        /// <summary>
        /// Gets whether views are supported
        /// </summary>
        public bool SupportsViews { get; set; }

        /// <summary>
        /// Gets whether pragmas are supported
        /// </summary>
        public bool SupportsPragmas { get; set; }

        /// <summary>
        /// Gets whether EXPLAIN is supported
        /// </summary>
        public bool SupportsExplain { get; set; }

        /// <summary>
        /// Gets the maximum identifier length
        /// </summary>
        public int MaxIdentifierLength { get; set; }

        /// <summary>
        /// Gets the maximum columns per table
        /// </summary>
        public int MaxColumnsPerTable { get; set; }

        /// <summary>
        /// Gets the maximum tables per query
        /// </summary>
        public int MaxTablesPerQuery { get; set; }

        /// <summary>
        /// Gets the supported join types
        /// </summary>
        public Array SupportedJoinTypes { get; set; }

        /// <summary>
        /// Gets the supported data types
        /// </summary>
        public string[] SupportedDataTypes { get; set; }
    }

    /// <summary>
    /// Simple SQL formatter (placeholder implementation)
    /// </summary>
    internal sealed class SqlFormatter
    {
        private readonly FormattingOptions _options;

        public SqlFormatter(FormattingOptions options)
        {
            _options = options;
        }

        public string Format(SqlStatement statement)
        {
            // TODO: Implement proper SQL formatting
            // This is a placeholder that would implement the actual formatting logic
            return statement.ToString();
        }
    }
}