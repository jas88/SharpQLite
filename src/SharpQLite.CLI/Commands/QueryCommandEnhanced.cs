using System.Linq;
using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Core.Exceptions;
using SharpQLite.CLI.Services;
using SharpQLite.CLI.Models;
using SharpQLite.CLI.Extensions;
using Spectre.Console;
using System.CommandLine;
using System.Data;
using System.Diagnostics;
using System.Text;

namespace SharpQLite.CLI.Commands;

/// <summary>
/// Enhanced SQL execution command with prepared statements, transactions, and query analysis.
/// </summary>
public class QueryCommandEnhanced
{
    private readonly ILogger<QueryCommandEnhanced> _logger;
    private readonly QueryExecutionService _queryService;
    private readonly TransactionService _transactionService;
    private readonly ConfigurationService _configService;
    private readonly PerformanceService _performanceService;

    public QueryCommandEnhanced(
        ILogger<QueryCommandEnhanced> logger,
        QueryExecutionService queryService,
        TransactionService transactionService,
        ConfigurationService configService,
        PerformanceService performanceService)
    {
        _logger = logger;
        _queryService = queryService;
        _transactionService = transactionService;
        _configService = configService;
        _performanceService = performanceService;
    }

    /// <summary>
    /// Creates the enhanced query command with comprehensive subcommands.
    /// </summary>
    public Command CreateCommand()
    {
        var command = new Command("query", "Enhanced SQL execution and analysis");

        // Execute SQL
        command.AddCommand(CreateExecuteCommand());

        // Transaction management
        command.AddCommand(CreateTransactionCommand());

        // Query plan analysis
        command.AddCommand(CreateExplainCommand());

        // Prepared statements
        command.AddCommand(CreatePrepareCommand());

        // Batch execution
        command.AddCommand(CreateBatchCommand());

        // Query profiling
        command.AddCommand(CreateProfileCommand());

        return command;
    }

    private Command CreateExecuteCommand()
    {
        var executeCommand = new Command("exec", "Execute SQL queries with enhanced options")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("sql", "SQL statement to execute"),
            new Option<bool>("--interactive", "Start interactive SQL session"),
            new Option<string>("--file", "Execute SQL from file"),
            new Option<OutputFormat>("--format", () => OutputFormat.Table, "Output format (table, json, csv, xml, yaml)"),
            new Option<string>("--output", "Output file path"),
            new Option<bool>("--headers", "Show column headers"),
            new Option<bool>("--timing", "Show execution timing"),
            new Option<bool>("--analyze", "Analyze query performance"),
            new Option<bool>("--explain", "Show query execution plan"),
            new Option<int>("--limit", () => 1000, "Limit number of rows returned"),
            new Option<int>("--timeout", () => 30000, "Query timeout in milliseconds"),
            new Option<bool>("--dry-run", "Parse SQL without executing"),
            new Option<bool>("--echo", "Echo SQL before execution")
        };

        executeCommand.SetHandler(async (context) =>
        {
            var options = context.ParseResult;
            var database = options.GetValueForArgument<string>("database");
            var sql = options.GetValueForArgument<string>("sql");
            var interactive = options.GetValueForOption<bool>("--interactive");
            var file = options.GetValueForOption<string>("--file");
            var format = options.GetValueForOption<OutputFormat>("--format");
            var output = options.GetValueForOption<string>("--output");
            var headers = options.GetValueForOption<bool>("--headers");
            var timing = options.GetValueForOption<bool>("--timing");
            var analyze = options.GetValueForOption<bool>("--analyze");
            var explain = options.GetValueForOption<bool>("--explain");
            var limit = options.GetValueForOption<int>("--limit");
            var timeout = options.GetValueForOption<int>("--timeout");
            var dryRun = options.GetValueForOption<bool>("--dry-run");
            var echo = options.GetValueForOption<bool>("--echo");

            if (interactive)
            {
                await HandleInteractiveSession(database, format, output, headers, timing, analyze, timeout);
            }
            else if (!string.IsNullOrEmpty(file))
            {
                await HandleFileExecution(database, file, format, output, headers, timing, analyze, timeout);
            }
            else
            {
                await HandleSingleQuery(database, sql, format, output, headers, timing, analyze,
                    explain, limit, timeout, dryRun, echo);
            }
        });

        return executeCommand;
    }

    private Command CreateTransactionCommand()
    {
        var transactionCommand = new Command("transaction", "Transaction management and control")
        {
            new Argument<string>("database", "Database file path"),
            new Option<TransactionMode>("--mode", () => TransactionMode.Deferred, "Transaction mode (Deferred, Immediate, Exclusive)"),
            new Option<bool>("--savepoint", "Create savepoint for nested transactions"),
            new Option<string>("--isolation", "Isolation level (READ UNCOMMITTED, READ COMMITTED, REPEATABLE READ, SERIALIZABLE)"),
            new Option<int>("--timeout", () => 30000, "Transaction timeout in milliseconds"),
            new Option<bool>("--rollback-on-error", "Automatically rollback on error")
        };

        transactionCommand.AddCommand(CreateTransactionBeginCommand());
        transactionCommand.AddCommand(CreateTransactionCommitCommand());
        transactionCommand.AddCommand(CreateTransactionRollbackCommand());
        transactionCommand.AddCommand(CreateTransactionSavepointCommand());

        return transactionCommand;
    }

    private Command CreateTransactionBeginCommand()
    {
        var beginCommand = new Command("begin", "Begin a new transaction")
        {
            new Argument<string>("database", "Database file path"),
            new Option<TransactionMode>("--mode", () => TransactionMode.Deferred, "Transaction mode"),
            new Option<string>("--name", "Transaction name for tracking")
        };

        beginCommand.SetHandler(async (database, mode, name) =>
        {
            await HandleBeginTransaction(database, mode, name);
        });

        return beginCommand;
    }

    private Command CreateTransactionCommitCommand()
    {
        var commitCommand = new Command("commit", "Commit current transaction")
        {
            new Argument<string>("database", "Database file path"),
            new Option<string>("--name", "Transaction name to commit"),
            new Option<bool>("--force", "Force commit even with warnings")
        };

        commitCommand.SetHandler(async (database, name, force) =>
        {
            await HandleCommitTransaction(database, name, force);
        });

        return commitCommand;
    }

    private Command CreateTransactionRollbackCommand()
    {
        var rollbackCommand = new Command("rollback", "Rollback current transaction")
        {
            new Argument<string>("database", "Database file path"),
            new Option<string>("--name", "Transaction name to rollback"),
            new Option<string>("--savepoint", "Rollback to specific savepoint")
        };

        rollbackCommand.SetHandler(async (database, name, savepoint) =>
        {
            await HandleRollbackTransaction(database, name, savepoint);
        });

        return rollbackCommand;
    }

    private Command CreateTransactionSavepointCommand()
    {
        var savepointCommand = new Command("savepoint", "Create or manage savepoints")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("name", "Savepoint name"),
            new Option<bool>("--release", "Release savepoint"),
            new Option<bool>("--rollback", "Rollback to savepoint")
        };

        savepointCommand.SetHandler(async (database, name, release, rollback) =>
        {
            await HandleSavepointCommand(database, name, release, rollback);
        });

        return savepointCommand;
    }

    private Command CreateExplainCommand()
    {
        var explainCommand = new Command("explain", "Query execution plan analysis")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("sql", "SQL statement to analyze"),
            new Option<ExplainMode>("--mode", () => ExplainMode.QueryPlan, "Explain mode (QueryPlan, QueryTree, Vdbe)"),
            new Option<OutputFormat>("--format", () => OutputFormat.Table, "Output format"),
            new Option<string>("--output", "Output file path"),
            new Option<bool>("--verbose", "Show detailed execution information"),
            new Option<bool>("--analyze", "Perform performance analysis"),
            new Option<bool>("--optimize", "Show optimization suggestions"),
            new Option<bool>("--visualize", "Generate visualization of execution plan")
        };

        explainCommand.SetHandler(async (context) =>
        {
            var options = context.ParseResult;
            var database = options.GetValueForArgument<string>("database");
            var sql = options.GetValueForArgument<string>("sql");
            var mode = options.GetValueForOption<ExplainMode>("--mode");
            var format = options.GetValueForOption<OutputFormat>("--format");
            var output = options.GetValueForOption<string>("--output");
            var verbose = options.GetValueForOption<bool>("--verbose");
            var analyze = options.GetValueForOption<bool>("--analyze");
            var optimize = options.GetValueForOption<bool>("--optimize");
            var visualize = options.GetValueForOption<bool>("--visualize");

            await HandleExplainCommand(database, sql, mode, format, output, verbose, analyze, optimize, visualize);
        });

        return explainCommand;
    }

    private Command CreatePrepareCommand()
    {
        var prepareCommand = new Command("prepare", "Prepared statement management")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("sql", "SQL statement to prepare"),
            new Option<string>("--name", "Name for the prepared statement"),
            new Option<bool>("--list", "List all prepared statements"),
            new Option<bool>("--clear", "Clear all prepared statements"),
            new Option<string>("--execute", "Execute named prepared statement"),
            new Option<bool>("--analyze", "Analyze prepared statement performance"),
            new Option<string>("--parameters", "Parameters in format: param1=value1,param2=value2")
        };

        prepareCommand.SetHandler(async (context) =>
        {
            var options = context.ParseResult;
            var database = options.GetValueForArgument<string>("database");
            var sql = options.GetValueForArgument<string>("sql");
            var name = options.GetValueForOption<string>("--name");
            var list = options.GetValueForOption<bool>("--list");
            var clear = options.GetValueForOption<bool>("--clear");
            var execute = options.GetValueForOption<string>("--execute");
            var analyze = options.GetValueForOption<bool>("--analyze");
            var parameters = options.GetValueForOption<string>("--parameters");

            if (list)
            {
                await HandleListPreparedStatements(database);
            }
            else if (clear)
            {
                await HandleClearPreparedStatements(database);
            }
            else if (!string.IsNullOrEmpty(execute))
            {
                await HandleExecutePreparedStatement(database, execute, parameters);
            }
            else
            {
                await HandlePrepareStatement(database, sql, name, analyze);
            }
        });

        return prepareCommand;
    }

    private Command CreateBatchCommand()
    {
        var batchCommand = new Command("batch", "Batch SQL execution with error handling")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("file", "SQL script file to execute"),
            new Option<BatchMode>("--mode", () => BatchMode.ContinueOnError, "Batch execution mode"),
            new Option<bool>("--transaction", "Execute all statements in a single transaction"),
            new Option<string>("--delimiter", () => ";", "SQL statement delimiter"),
            new Option<bool>("--echo", "Echo each statement before execution"),
            new Option<bool>("--timing", "Show timing for each statement"),
            new Option<string>("--output", "Output file for results"),
            new Option<int>("--batch-size", () => 100, "Batch size for processing"),
            new Option<bool>("--parallel", "Execute statements in parallel where possible"),
            new Option<bool>("--validate", "Validate SQL syntax before execution")
        };

        batchCommand.SetHandler(async (context) =>
        {
            var options = context.ParseResult;
            var database = options.GetValueForArgument<string>("database");
            var file = options.GetValueForArgument<string>("file");
            var mode = options.GetValueForOption<BatchMode>("--mode");
            var transaction = options.GetValueForOption<bool>("--transaction");
            var delimiter = options.GetValueForOption<string>("--delimiter");
            var echo = options.GetValueForOption<bool>("--echo");
            var timing = options.GetValueForOption<bool>("--timing");
            var output = options.GetValueForOption<string>("--output");
            var batchSize = options.GetValueForOption<int>("--batch-size");
            var parallel = options.GetValueForOption<bool>("--parallel");
            var validate = options.GetValueForOption<bool>("--validate");

            await HandleBatchExecution(database, file, mode, transaction, delimiter, echo,
                timing, output, batchSize, parallel, validate);
        });

        return batchCommand;
    }

    private Command CreateProfileCommand()
    {
        var profileCommand = new Command("profile", "Query performance profiling and analysis")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("sql", "SQL statement to profile"),
            new Option<ProfileMode>("--mode", () => ProfileMode.Timing, "Profiling mode"),
            new Option<int>("--iterations", () => 1, "Number of execution iterations"),
            new Option<bool>("--warmup", "Perform warmup executions"),
            new Option<bool>("--memory", "Profile memory usage"),
            new Option<bool>("--io", "Profile I/O operations"),
            new Option<string>("--output", "Output profile to file"),
            new Option<OutputFormat>("--format", () => OutputFormat.Table, "Profile output format"),
            new Option<bool>("--compare", "Compare with previous profiles"),
            new Option<string>("--baseline", "Baseline profile file for comparison")
        };

        profileCommand.SetHandler(async (context) =>
        {
            var options = context.ParseResult;
            var database = options.GetValueForArgument<string>("database");
            var sql = options.GetValueForArgument<string>("sql");
            var mode = options.GetValueForOption<ProfileMode>("--mode");
            var iterations = options.GetValueForOption<int>("--iterations");
            var warmup = options.GetValueForOption<bool>("--warmup");
            var memory = options.GetValueForOption<bool>("--memory");
            var io = options.GetValueForOption<bool>("--io");
            var output = options.GetValueForOption<string>("--output");
            var format = options.GetValueForOption<OutputFormat>("--format");
            var compare = options.GetValueForOption<bool>("--compare");
            var baseline = options.GetValueForOption<string>("--baseline");

            await HandleProfileCommand(database, sql, mode, iterations, warmup, memory, io,
                output, format, compare, baseline);
        });

        return profileCommand;
    }

    #region Handler Methods

    private async Task HandleSingleQuery(string database, string sql, OutputFormat format,
        string? output, bool headers, bool timing, bool analyze, bool explain,
        int limit, int timeout, bool dryRun, bool echo)
    {
        try
        {
            if (echo)
            {
                AnsiConsole.MarkupLine($"[dim]SQL:[/] {sql}");
            }

            if (dryRun)
            {
                await _queryService.ValidateSqlAsync(database, sql);
                AnsiConsole.MarkupLine($"[green]✓[/] SQL syntax is valid");
                return;
            }

            var executionOptions = new QueryExecutionOptions
            {
                Timeout = timeout,
                Limit = limit,
                IncludeHeaders = headers,
                IncludeTiming = timing,
                AnalyzePerformance = analyze,
                ShowExecutionPlan = explain
            };

            var result = await _queryService.ExecuteQueryAsync(database, sql, executionOptions);

            // Display results
            await DisplayQueryResults(result, format, output);

            if (analyze && result.PerformanceAnalysis != null)
            {
                await DisplayPerformanceAnalysis(result.PerformanceAnalysis);
            }

            if (explain && result.ExecutionPlan != null)
            {
                await DisplayExecutionPlan(result.ExecutionPlan);
            }
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Query execution failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleInteractiveSession(string database, OutputFormat format,
        string? output, bool headers, bool timing, bool analyze, int timeout)
    {
        AnsiConsole.MarkupLine($"[blue]Interactive SQL Session[/]");
        AnsiConsole.MarkupLine($"[dim]Database:[/] {database}");
        AnsiConsole.MarkupLine($"[dim]Type[/] [green].exit[/] [dim]to quit, [green].help[/] [dim]for commands[/]");
        AnsiConsole.WriteLine();

        var session = new InteractiveSqlSession(database, format, headers, timing, analyze, timeout);

        while (true)
        {
            var input = AnsiConsole.Ask<string>("[green]sqlite>[/] ");

            if (string.IsNullOrWhiteSpace(input))
                continue;

            if (input.Equals(".exit", StringComparison.OrdinalIgnoreCase) ||
                input.Equals(".quit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (input.Equals(".help", StringComparison.OrdinalIgnoreCase))
            {
                ShowInteractiveHelp();
                continue;
            }

            if (input.StartsWith("."))
            {
                await HandleInteractiveCommand(session, input);
                continue;
            }

            await session.ExecuteQueryAsync(input);
        }

        AnsiConsole.MarkupLine("[blue]Session ended.[/]");
    }

    private async Task HandleFileExecution(string database, string file, OutputFormat format,
        string? output, bool headers, bool timing, bool analyze, int timeout)
    {
        if (!File.Exists(file))
        {
            AnsiConsole.MarkupLine($"[red]✗[/] File not found: {file}");
            Environment.ExitCode = 1;
            return;
        }

        await AnsiConsole.Status()
            .StartAsync("Executing SQL file...", async ctx =>
            {
                var sql = await File.ReadAllTextAsync(file);
                ctx.Status("Parsing SQL statements...");

                var statements = _queryService.ParseSqlStatements(sql);
                var results = new List<QueryResult>();

                ctx.Status($"Executing {statements.Count} statements...");

                for (int i = 0; i < statements.Count; i++)
                {
                    ctx.Status($"Executing statement {i + 1}/{statements.Count}...");

                    try
                    {
                        var result = await _queryService.ExecuteQueryAsync(database, statements[i], new QueryExecutionOptions
                        {
                            Timeout = timeout,
                            IncludeHeaders = headers,
                            IncludeTiming = timing,
                            AnalyzePerformance = analyze
                        });

                        results.Add(result);
                    }
                    catch (SharpQLiteException ex)
                    {
                        AnsiConsole.MarkupLine($"[red]✗[/] Statement {i + 1} failed: {ex.Message}");
                        results.Add(new QueryResult { ErrorMessage = ex.Message });
                    }
                }

                // Display results
                await DisplayFileExecutionResults(results, format, output);
            });
    }

    private async Task HandleBeginTransaction(string database, TransactionMode mode, string? name)
    {
        try
        {
            var transaction = await _transactionService.BeginTransactionAsync(database, mode, name);
            AnsiConsole.MarkupLine($"[green]✓[/] Transaction started: {transaction.TransactionId}");

            if (!string.IsNullOrEmpty(name))
            {
                AnsiConsole.MarkupLine($"[dim]Name:[/] {name}");
            }

            AnsiConsole.MarkupLine($"[dim]Mode:[/] {mode}");
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to begin transaction: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleCommitTransaction(string database, string? name, bool force)
    {
        try
        {
            await _transactionService.CommitTransactionAsync(database, name, force);
            AnsiConsole.MarkupLine($"[green]✓[/] Transaction committed");
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to commit transaction: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleRollbackTransaction(string database, string? name, string? savepoint)
    {
        try
        {
            await _transactionService.RollbackTransactionAsync(database, name, savepoint);
            AnsiConsole.MarkupLine($"[green]✓[/] Transaction rolled back");
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to rollback transaction: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleSavepointCommand(string database, string name, bool release, bool rollback)
    {
        try
        {
            if (release)
            {
                await _transactionService.ReleaseSavepointAsync(database, name);
                AnsiConsole.MarkupLine($"[green]✓[/] Savepoint released: {name}");
            }
            else if (rollback)
            {
                await _transactionService.RollbackToSavepointAsync(database, name);
                AnsiConsole.MarkupLine($"[green]✓[/] Rolled back to savepoint: {name}");
            }
            else
            {
                await _transactionService.CreateSavepointAsync(database, name);
                AnsiConsole.MarkupLine($"[green]✓[/] Savepoint created: {name}");
            }
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Savepoint operation failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleExplainCommand(string database, string sql, ExplainMode mode,
        OutputFormat format, string? output, bool verbose, bool analyze, bool optimize, bool visualize)
    {
        try
        {
            var explainOptions = new ExplainOptions
            {
                Mode = mode,
                Verbose = verbose,
                AnalyzePerformance = analyze,
                ShowOptimizations = optimize,
                GenerateVisualization = visualize
            };

            var result = await _queryService.ExplainQueryAsync(database, sql, explainOptions);

            await DisplayExplainResults(result, format, output);

            if (optimize && result.OptimizationSuggestions?.Any() == true)
            {
                await DisplayOptimizationSuggestions(result.OptimizationSuggestions);
            }

            if (visualize && result.Visualization != null)
            {
                await DisplayPlanVisualization(result.Visualization);
            }
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Explain command failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandlePrepareStatement(string database, string sql, string? name, bool analyze)
    {
        try
        {
            var statement = await _queryService.PrepareStatementAsync(database, sql, name);
            AnsiConsole.MarkupLine($"[green]✓[/] Statement prepared: {statement.Name}");
            AnsiConsole.MarkupLine($"[dim]SQL:[/] {sql}");

            if (analyze)
            {
                var analysis = await _queryService.AnalyzePreparedStatementAsync(statement);
                await DisplayPreparedStatementAnalysis(analysis);
            }
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to prepare statement: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleListPreparedStatements(string database)
    {
        try
        {
            var statements = await _queryService.ListPreparedStatementsAsync(database);

            if (statements.Any())
            {
                var table = new Table();
                table.AddColumn("Name");
                table.AddColumn("SQL");
                table.AddColumn("Created");
                table.AddColumn("Parameters");

                foreach (var stmt in statements)
                {
                    table.AddRow(
                        stmt.Name,
                        stmt.Sql.Truncate(50),
                        stmt.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                        stmt.ParameterCount.ToString()
                    );
                }

                AnsiConsole.Write(table);
            }
            else
            {
                AnsiConsole.MarkupLine("[dim]No prepared statements found.[/]");
            }
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to list prepared statements: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleClearPreparedStatements(string database)
    {
        try
        {
            await _queryService.ClearPreparedStatementsAsync(database);
            AnsiConsole.MarkupLine("[green]✓[/] All prepared statements cleared");
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to clear prepared statements: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleExecutePreparedStatement(string database, string name, string? parameters)
    {
        try
        {
            var parameterDict = ParseParameters(parameters);
            var result = await _queryService.ExecutePreparedStatementAsync(database, name, parameterDict);

            await DisplayQueryResults(result, OutputFormat.Table, null);
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Failed to execute prepared statement: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleBatchExecution(string database, string file, BatchMode mode,
        bool transaction, string delimiter, bool echo, bool timing, string? output,
        int batchSize, bool parallel, bool validate)
    {
        try
        {
            var batchOptions = new BatchExecutionOptions
            {
                Mode = mode,
                UseTransaction = transaction,
                Delimiter = delimiter,
                EchoStatements = echo,
                IncludeTiming = timing,
                BatchSize = batchSize,
                ExecuteInParallel = parallel,
                ValidateSyntax = validate
            };

            var result = await _queryService.ExecuteBatchAsync(database, file, batchOptions);

            await DisplayBatchResults(result, output);
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Batch execution failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private async Task HandleProfileCommand(string database, string sql, ProfileMode mode,
        int iterations, bool warmup, bool memory, bool io, string? output,
        OutputFormat format, bool compare, string? baseline)
    {
        try
        {
            var profileOptions = new ProfileOptions
            {
                Mode = mode,
                Iterations = iterations,
                PerformWarmup = warmup,
                ProfileMemory = memory,
                ProfileIO = io,
                OutputFile = output,
                OutputFormat = format,
                CompareWithBaseline = compare,
                BaselineFile = baseline
            };

            var result = await _performanceService.ProfileQueryAsync(database, sql, profileOptions);

            await DisplayProfileResults(result);
        }
        catch (SharpQLiteException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] Profile command failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    #region Display Methods

    private async Task DisplayQueryResults(QueryResult result, OutputFormat format, string? output)
    {
        if (!string.IsNullOrEmpty(output))
        {
            await SaveResultsToFile(result, output, format);
        }

        switch (format)
        {
            case OutputFormat.Table:
                DisplayTableResults(result);
                break;

            case OutputFormat.Json:
                DisplayJsonResults(result);
                break;

            case OutputFormat.Csv:
                DisplayCsvResults(result);
                break;

            case OutputFormat.Xml:
                DisplayXmlResults(result);
                break;

            case OutputFormat.Yaml:
                DisplayYamlResults(result);
                break;
        }
    }

    private void DisplayTableResults(QueryResult result)
    {
        if (result.DataTable?.Rows.Count == 0)
        {
            AnsiConsole.MarkupLine("[dim]No results returned.[/]");
            return;
        }

        var table = new Table();

        // Add headers
        foreach (DataColumn column in result.DataTable!.Columns)
        {
            table.AddColumn(column.ColumnName);
        }

        // Add rows
        foreach (DataRow row in result.DataTable.Rows)
        {
            var values = row.ItemArray.Select(v => v?.ToString() ?? "NULL").ToArray();
            table.AddRow(values);
        }

        AnsiConsole.Write(table);

        if (result.ExecutionTime.HasValue)
        {
            AnsiConsole.MarkupLine($"[dim]Execution time:[/] {result.ExecutionTime.Value.TotalMilliseconds:F2}ms");
        }

        if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {result.ErrorMessage}");
        }
    }

    private void DisplayJsonResults(QueryResult result)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(result, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });

        AnsiConsole.Write(new Panel(json)
        {
            Header = new PanelHeader("JSON Results"),
            Border = BoxBorder.Rounded
        });
    }

    private void DisplayCsvResults(QueryResult result)
    {
        if (result.DataTable?.Rows.Count == 0) return;

        var csv = new StringBuilder();

        // Headers
        csv.AppendLine(string.Join(",", result.DataTable!.Columns.Cast<DataColumn>().Select(c => c.ColumnName)));

        // Rows
        foreach (DataRow row in result.DataTable.Rows)
        {
            var values = row.ItemArray.Select(v =>
            {
                var value = v?.ToString() ?? "";
                if (value.Contains(",") || value.Contains("\"") || value.Contains("\n"))
                {
                    value = $"\"{value.Replace("\"", "\"\"")}\"";
                }
                return value;
            });

            csv.AppendLine(string.Join(",", values));
        }

        AnsiConsole.Write(new Panel(csv.ToString())
        {
            Header = new PanelHeader("CSV Results"),
            Border = BoxBorder.Rounded
        });
    }

    private void DisplayXmlResults(QueryResult result)
    {
        // Implementation for XML display
        AnsiConsole.MarkupLine("[yellow]XML format not yet implemented[/]");
    }

    private void DisplayYamlResults(QueryResult result)
    {
        // Implementation for YAML display
        AnsiConsole.MarkupLine("[yellow]YAML format not yet implemented[/]");
    }

    private async Task SaveResultsToFile(QueryResult result, string filePath, OutputFormat format)
    {
        try
        {
            var content = format switch
            {
                OutputFormat.Json => System.Text.Json.JsonSerializer.Serialize(result, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }),
                OutputFormat.Csv => ConvertToCsv(result),
                _ => ConvertToPlainText(result)
            };

            await File.WriteAllTextAsync(filePath, content);
            AnsiConsole.MarkupLine($"[dim]Results saved to:[/] {filePath}");
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Failed to save results:[/] {ex.Message}");
        }
    }

    private string ConvertToCsv(QueryResult result)
    {
        var csv = new StringBuilder();

        if (result.DataTable?.Rows.Count > 0)
        {
            // Headers
            csv.AppendLine(string.Join(",", result.DataTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName)));

            // Rows
            foreach (DataRow row in result.DataTable.Rows)
            {
                var values = row.ItemArray.Select(v => v?.ToString() ?? "NULL");
                csv.AppendLine(string.Join(",", values));
            }
        }

        return csv.ToString();
    }

    private string ConvertToPlainText(QueryResult result)
    {
        var text = new StringBuilder();

        if (result.DataTable?.Rows.Count > 0)
        {
            foreach (DataColumn column in result.DataTable.Columns)
            {
                text.Append(column.ColumnName.PadRight(20));
            }
            text.AppendLine();

            foreach (DataRow row in result.DataTable.Rows)
            {
                foreach (var item in row.ItemArray)
                {
                    text.Append((item?.ToString() ?? "NULL").PadRight(20));
                }
                text.AppendLine();
            }
        }

        return text.ToString();
    }

    private async Task DisplayPerformanceAnalysis(PerformanceAnalysis analysis)
    {
        AnsiConsole.MarkupLine("\n[blue]Performance Analysis[/]");

        var table = new Table();
        table.AddColumn("Metric");
        table.AddColumn("Value");

        table.AddRow("Execution Time", $"{analysis.ExecutionTime.TotalMilliseconds:F2}ms");
        table.AddRow("Rows Affected", analysis.RowsAffected.ToString());
        table.AddRow("Pages Read", analysis.PagesRead.ToString());
        table.AddRow("Pages Written", analysis.PagesWritten.ToString());
        table.AddRow("Cache Hits", analysis.CacheHits.ToString());
        table.AddRow("Cache Misses", analysis.CacheMisses.ToString());

        if (analysis.CacheHits + analysis.CacheMisses > 0)
        {
            var hitRate = (double)analysis.CacheHits / (analysis.CacheHits + analysis.CacheMisses) * 100;
            table.AddRow("Cache Hit Rate", $"{hitRate:F1}%");
        }

        AnsiConsole.Write(table);
    }

    private async Task DisplayExecutionPlan(ExecutionPlan plan)
    {
        AnsiConsole.MarkupLine("\n[blue]Execution Plan[/]");

        if (!string.IsNullOrEmpty(plan.ExplainText))
        {
            AnsiConsole.Write(new Panel(plan.ExplainText)
            {
                Header = new PanelHeader("Query Plan"),
                Border = BoxBorder.Rounded
            });
        }

        if (plan.Steps?.Any() == true)
        {
            var tree = new Tree("Execution Steps");

            foreach (var step in plan.Steps)
            {
                var node = tree.AddNode($"{step.Operation} ({step.Cost:F2})");
                if (!string.IsNullOrEmpty(step.Detail))
                {
                    node.AddNode(step.Detail);
                }
            }

            AnsiConsole.Write(tree);
        }
    }

    private async Task DisplayExplainResults(ExplainResult result, OutputFormat format, string? output)
    {
        // Implementation for displaying explain results
        AnsiConsole.MarkupLine($"[blue]Query Analysis[/] - {result.Mode}");

        if (!string.IsNullOrEmpty(result.ExecutionPlan?.ExplainText))
        {
            AnsiConsole.Write(new Panel(result.ExecutionPlan.ExplainText)
            {
                Header = new PanelHeader("Execution Plan"),
                Border = BoxBorder.Rounded
            });
        }
    }

    private async Task DisplayOptimizationSuggestions(List<OptimizationSuggestion> suggestions)
    {
        AnsiConsole.MarkupLine("\n[yellow]Optimization Suggestions[/]");

        foreach (var suggestion in suggestions)
        {
            var icon = suggestion.Priority switch
            {
                OptimizationPriority.High => "[red]![/]",
                OptimizationPriority.Medium => "[yellow]⚡[/]",
                OptimizationPriority.Low => "[blue]ℹ[/]",
                _ => "[gray]•[/]"
            };

            AnsiConsole.MarkupLine($"{icon} {suggestion.Description}");

            if (!string.IsNullOrEmpty(suggestion.Recommendation))
            {
                AnsiConsole.MarkupLine($"   [dim]Recommendation:[/] {suggestion.Recommendation}");
            }

            AnsiConsole.WriteLine();
        }
    }

    private async Task DisplayPlanVisualization(PlanVisualization visualization)
    {
        // Implementation for displaying plan visualization
        AnsiConsole.MarkupLine("[blue]Execution Plan Visualization[/]");
        AnsiConsole.MarkupLine("[yellow]Visualization generation not yet implemented[/]");
    }

    private async Task DisplayPreparedStatementAnalysis(PreparedStatementAnalysis analysis)
    {
        AnsiConsole.MarkupLine("\n[blue]Prepared Statement Analysis[/]");

        var table = new Table();
        table.AddColumn("Property");
        table.AddColumn("Value");

        table.AddRow("Parameter Count", analysis.ParameterCount.ToString());
        table.AddRow("Estimated Cost", analysis.EstimatedCost.ToString("F2"));
        table.AddRow("Optimization Level", analysis.OptimizationLevel);
        table.AddRow("Cache Status", analysis.IsCached ? "Cached" : "Not Cached");

        AnsiConsole.Write(table);

        if (analysis.ParameterInfos?.Any() == true)
        {
            AnsiConsole.MarkupLine("\n[dim]Parameters:[/]");
            foreach (var param in analysis.ParameterInfos)
            {
                AnsiConsole.MarkupLine($"  • {param.Name}: {param.Type} (Nullable: {param.IsNullable})");
            }
        }
    }

    private async Task DisplayBatchResults(BatchExecutionResult result, string? output)
    {
        AnsiConsole.MarkupLine($"[blue]Batch Execution Results[/]");
        AnsiConsole.MarkupLine($"[dim]Total Statements:[/] {result.TotalStatements}");
        AnsiConsole.MarkupLine($"[dim]Successful:[/] {result.SuccessfulStatements}");
        AnsiConsole.MarkupLine($"[dim]Failed:[/] {result.FailedStatements}");
        AnsiConsole.MarkupLine($"[dim]Total Time:[/] {result.TotalExecutionTime.TotalMilliseconds:F2}ms");

        if (result.Errors?.Any() == true)
        {
            AnsiConsole.MarkupLine("\n[red]Errors:[/]");
            foreach (var error in result.Errors.Take(10)) // Show first 10 errors
            {
                AnsiConsole.MarkupLine($"  • {error}");
            }

            if (result.Errors.Count > 10)
            {
                AnsiConsole.MarkupLine($"  [dim]... and {result.Errors.Count - 10} more errors[/]");
            }
        }
    }

    private async Task DisplayProfileResults(ProfileResult result)
    {
        AnsiConsole.MarkupLine($"[blue]Query Profile[/] - {result.Mode}");

        var table = new Table();
        table.AddColumn("Metric");
        table.AddColumn("Value");

        table.AddRow("Iterations", result.Iterations.ToString());
        table.AddRow("Total Time", $"{result.TotalTime.TotalMilliseconds:F2}ms");
        table.AddRow("Average Time", $"{result.AverageTime.TotalMilliseconds:F2}ms");
        table.AddRow("Min Time", $"{result.MinTime.TotalMilliseconds:F2}ms");
        table.AddRow("Max Time", $"{result.MaxTime.TotalMilliseconds:F2}ms");

        if (result.MemoryUsage.HasValue)
        {
            table.AddRow("Memory Usage", $"{result.MemoryUsage.Value / 1024.0 / 1024.0:F2}MB");
        }

        AnsiConsole.Write(table);

        if (result.ComparisonResults?.Any() == true)
        {
            AnsiConsole.MarkupLine("\n[blue]Comparison Results[/]");
            // Display comparison results
        }
    }

    #endregion

    #region Helper Methods

    private Dictionary<string, object> ParseParameters(string? parameters)
    {
        var dict = new Dictionary<string, object>();

        if (string.IsNullOrEmpty(parameters))
            return dict;

        var pairs = parameters.Split(',');
        foreach (var pair in pairs)
        {
            var keyValue = pair.Split('=', 2);
            if (keyValue.Length == 2)
            {
                var key = keyValue[0].Trim();
                var value = keyValue[1].Trim();

                // Try to parse as different types
                if (int.TryParse(value, out var intValue))
                    dict[key] = intValue;
                else if (double.TryParse(value, out var doubleValue))
                    dict[key] = doubleValue;
                else if (bool.TryParse(value, out var boolValue))
                    dict[key] = boolValue;
                else
                    dict[key] = value;
            }
        }

        return dict;
    }

    private void ShowInteractiveHelp()
    {
        var helpText = @"
Interactive SQL Commands:
  .exit, .quit     Exit the interactive session
  .help            Show this help message
  .tables          List all tables
  .schema [table]  Show table schema
  .databases       List attached databases
  .headers ON|OFF  Toggle column headers
  .mode MODE       Set output mode (table, json, csv)
  .output FILE     Send output to file
  .read FILE       Execute SQL from file
  .explain         Explain query execution plan
";

        AnsiConsole.Write(new Panel(helpText.Trim())
        {
            Header = new PanelHeader("Interactive Help"),
            Border = BoxBorder.Rounded
        });
    }

    private async Task HandleInteractiveCommand(InteractiveSqlSession session, string command)
    {
        // Implementation for handling interactive commands
        AnsiConsole.MarkupLine($"[yellow]Command '{command}' not yet implemented[/]");
    }

    private async Task DisplayFileExecutionResults(List<QueryResult> results, OutputFormat format, string? output)
    {
        // Implementation for displaying file execution results
        AnsiConsole.MarkupLine($"[blue]File Execution Results[/]");
        AnsiConsole.MarkupLine($"[dim]Statements executed:[/] {results.Count}");

        var successCount = results.Count(r => string.IsNullOrEmpty(r.ErrorMessage));
        var errorCount = results.Count - successCount;

        AnsiConsole.MarkupLine($"[green]Successful:[/] {successCount}");
        AnsiConsole.MarkupLine($"[red]Failed:[/] {errorCount}");

        if (errorCount > 0)
        {
            AnsiConsole.MarkupLine("\n[red]Errors:[/]");
            foreach (var error in results.Where(r => !string.IsNullOrEmpty(r.ErrorMessage)).Take(5))
            {
                AnsiConsole.MarkupLine($"  • {error.ErrorMessage}");
            }
        }
    }

    #endregion
}

/// <summary>
/// Interactive SQL session class.
/// </summary>
public class InteractiveSqlSession
{
    private readonly string _database;
    private readonly OutputFormat _format;
    private readonly bool _headers;
    private readonly bool _timing;
    private readonly bool _analyze;
    private readonly int _timeout;

    public InteractiveSqlSession(string database, OutputFormat format, bool headers,
        bool timing, bool analyze, int timeout)
    {
        _database = database;
        _format = format;
        _headers = headers;
        _timing = timing;
        _analyze = analyze;
        _timeout = timeout;
    }

    public async Task ExecuteQueryAsync(string sql)
    {
        // Implementation for interactive query execution
        AnsiConsole.MarkupLine($"[yellow]Interactive query execution not yet implemented[/]");
    }
}

// Enums for the enhanced query options
public enum OutputFormat { Table, Json, Csv, Xml, YAML }
public enum TransactionMode { Deferred, Immediate, Exclusive }
public enum ExplainMode { QueryPlan, QueryTree, Vdbe }
public enum BatchMode { StopOnError, ContinueOnError, RollbackOnError }
public enum ProfileMode { Timing, Memory, IO, Comprehensive }