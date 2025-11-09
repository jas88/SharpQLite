using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SharpQLite.CLI.Commands;
using SharpQLite.CLI.Services;
using SharpQLite.Core;
using SharpQLite.Core.Configuration;
using System.CommandLine;

namespace SharpQLite.CLI;

/// <summary>
/// Main entry point for the SharpQLite Command-Line Interface.
/// </summary>
public class Program
{
    /// <summary>
    /// Main method - entry point for the application.
    /// </summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>Exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        try
        {
            // Initialize SharpQLite with default configuration
            SharpQLite.Initialize();

            // Create host builder
            var host = CreateHostBuilder(args).Build();

            // Create root command
            var rootCommand = CreateRootCommand(host.Services);

            // Execute command
            return await rootCommand.InvokeAsync(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Fatal error: {ex.Message}");
            Console.Error.WriteLine($"Stack trace: {ex.StackTrace}");
            return 1;
        }
    }

    /// <summary>
    /// Creates the host builder with necessary services.
    /// </summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>Configured host builder.</returns>
    private static IHostBuilder CreateHostBuilder(string[] args)
    {
        return Host.CreateDefaultBuilder(args)
            .ConfigureServices((context, services) =>
            {
                // Add logging
                services.AddLogging(builder =>
                {
                    builder.AddConsole();
                    builder.AddDebug();
                });

                // Register CLI commands
                services.AddTransient<DatabaseCommand>();
                services.AddTransient<DatabaseCommandEnhanced>();
                services.AddTransient<QueryCommand>();
                services.AddTransient<QueryCommandEnhanced>();
                services.AddTransient<ImportCommand>();
                services.AddTransient<ExportCommand>();
                services.AddTransient<InfoCommand>();

                // Register services
                services.AddTransient<DatabaseOperationService>();
                services.AddTransient<BackupService>();
                services.AddTransient<ConfigurationService>();
                services.AddTransient<QueryExecutionService>();
                services.AddTransient<TransactionService>();
                services.AddTransient<PerformanceService>();

                // Register core services
                services.AddSingleton<SharpQLiteConfiguration>(SharpQLiteConfiguration.Default);
            });
    }

    /// <summary>
    /// Creates the root command with all subcommands.
    /// </summary>
    /// <param name="services">Service provider.</param>
    /// <returns>Root command.</returns>
    private static RootCommand CreateRootCommand(IServiceProvider services)
    {
        var rootCommand = new RootCommand("SharpQLite - A modern C# SQLite CLI tool with Phase 2 capabilities");

        // Add version option
        rootCommand.AddGlobalOption(new Option<bool>(
            aliases: new[] { "--version", "-v" },
            description: "Show version information"));

        // Add verbose option
        rootCommand.AddGlobalOption(new Option<bool>(
            aliases: new[] { "--verbose", "-V" },
            description: "Enable verbose output"));

        // Add config option
        rootCommand.AddGlobalOption(new Option<string>(
            aliases: new[] { "--config", "-c" },
            description: "Configuration file path"));

        // Enhanced Database command
        var databaseCommandEnhanced = services.GetRequiredService<DatabaseCommandEnhanced>();
        rootCommand.AddCommand(databaseCommandEnhanced.CreateCommand());

        // Enhanced Query command
        var queryCommandEnhanced = services.GetRequiredService<QueryCommandEnhanced>();
        rootCommand.AddCommand(queryCommandEnhanced.CreateCommand());

        // Original commands for backward compatibility
        var databaseCommand = services.GetRequiredService<DatabaseCommand>();
        rootCommand.AddCommand(databaseCommand.CreateCommand());

        var queryCommand = services.GetRequiredService<QueryCommand>();
        rootCommand.AddCommand(queryCommand.CreateCommand());

        var importCommand = services.GetRequiredService<ImportCommand>();
        rootCommand.AddCommand(importCommand.CreateCommand());

        var exportCommand = services.GetRequiredService<ExportCommand>();
        rootCommand.AddCommand(exportCommand.CreateCommand());

        var infoCommand = services.GetRequiredService<InfoCommand>();
        rootCommand.AddCommand(infoCommand.CreateCommand());

        // Add new Phase 2 commands
        rootCommand.AddCommand(CreateAdminCommand(services));
        rootCommand.AddCommand(CreatePerformanceCommand(services));
        rootCommand.AddCommand(CreateBatchCommand(services));
        rootCommand.AddCommand(CreateIntegrationCommand(services));

        return rootCommand;
    }

    /// <summary>
    /// Creates the database administration command.
    /// </summary>
    private static Command CreateAdminCommand(IServiceProvider services)
    {
        var command = new Command("admin", "Database administration and management tools");

        // Schema inspection
        var schemaCommand = new Command("schema", "Schema inspection and documentation")
        {
            new Argument<string>("database", "Database file path"),
            new Option<string>("--table", "Inspect specific table"),
            new Option<bool>("--detailed", "Show detailed schema information"),
            new Option<string>("--output", "Output schema to file"),
            new Option<string>("--format", () => "sql", "Output format (sql, json, yaml, dot)")
        };

        // Statistics and monitoring
        var statsCommand = new Command("stats", "Database statistics and monitoring")
        {
            new Argument<string>("database", "Database file path"),
            new Option<bool>("--real-time", "Start real-time monitoring"),
            new Option<int>("--interval", () => 5, "Monitoring interval in seconds"),
            new Option<string>("--output", "Save statistics to file"),
            new Option<bool>("--analyze", "Perform detailed analysis")
        };

        // User-defined functions
        var functionsCommand = new Command("functions", "User-defined function management")
        {
            new Argument<string>("database", "Database file path"),
            new Option<bool>("--list", "List all user-defined functions"),
            new Option<string>("--create", "Create new function"),
            new Option<string>("--drop", "Drop existing function"),
            new Option<string>("--language", () => "sql", "Function language (sql, csharp, python)")
        };

        command.AddCommand(schemaCommand);
        command.AddCommand(statsCommand);
        command.AddCommand(functionsCommand);

        return command;
    }

    /// <summary>
    /// Creates the performance and debugging command.
    /// </summary>
    private static Command CreatePerformanceCommand(IServiceProvider services)
    {
        var command = new Command("perf", "Performance analysis and debugging tools");

        // Query profiling
        var profileCommand = new Command("profile", "Profile query performance")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("sql", "SQL statement to profile"),
            new Option<int>("--iterations", () => 1, "Number of iterations"),
            new Option<bool>("--memory", "Profile memory usage"),
            new Option<bool>("--io", "Profile I/O operations"),
            new Option<string>("--baseline", "Baseline profile file for comparison"),
            new Option<string>("--output", "Output profile to file")
        };

        // Database benchmarking
        var benchmarkCommand = new Command("benchmark", "Database performance benchmarking")
        {
            new Argument<string>("database", "Database file path"),
            new Option<bool>("--insert", "Test INSERT performance"),
            new Option<bool>("--select", "Test SELECT performance"),
            new Option<bool>("--update", "Test UPDATE performance"),
            new Option<bool>("--delete", "Test DELETE performance"),
            new Option<int>("--records", () => 1000, "Number of records for benchmark"),
            new Option<string>("--output", "Save benchmark results")
        };

        // Bottleneck analysis
        var analyzeCommand = new Command("analyze", "Analyze database bottlenecks")
        {
            new Argument<string>("database", "Database file path"),
            new Option<bool>("--deep", "Perform deep analysis"),
            new Option<bool>("--recommendations", "Show optimization recommendations"),
            new Option<string>("--output", "Save analysis report")
        };

        // B-tree visualization
        var visualizeCommand = new Command("visualize", "Visualize database structures")
        {
            new Argument<string>("database", "Database file path"),
            new Option<string>("--table", "Visualize specific table"),
            new Option<string>("--format", () => "ascii", "Visualization format (ascii, dot, json)"),
            new Option<string>("--output", "Save visualization to file"),
            new Option<bool>("--btree", "Show B-tree structure"),
            new Option<bool>("--indexes", "Include index visualization")
        };

        command.AddCommand(profileCommand);
        command.AddCommand(benchmarkCommand);
        command.AddCommand(analyzeCommand);
        command.AddCommand(visualizeCommand);

        return command;
    }

    /// <summary>
    /// Creates the batch processing command.
    /// </summary>
    private static Command CreateBatchCommand(IServiceProvider services)
    {
        var command = new Command("batch", "Batch processing and automation tools");

        // SQL script execution
        var scriptCommand = new Command("script", "Execute SQL script files")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("script", "SQL script file path"),
            new Option<bool>("--transaction", "Execute in transaction"),
            new Option<string>("--delimiter", () => ";", "Statement delimiter"),
            new Option<bool>("--continue-on-error", "Continue on script errors"),
            new Option<string>("--log", "Log execution to file"),
            new Option<int>("--batch-size", () => 100, "Batch size for processing")
        };

        // Import/Export operations
        var importCommand = new Command("import", "Batch import operations")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("source", "Source file or directory"),
            new Option<string>("--format", "Import format (csv, json, xml, excel)"),
            new Option<string>("--table", "Target table name"),
            new Option<bool>("--create-table", "Create table if not exists"),
            new Option<bool>("--truncate", "Truncate table before import"),
            new Option<int>("--batch-size", () => 1000, "Batch size for import")
        };

        // Export operations
        var exportCommand = new Command("export", "Batch export operations")
        {
            new Argument<string>("database", "Database file path"),
            new Argument<string>("destination", "Destination file or directory"),
            new Option<string>("--format", "Export format (csv, json, xml, excel, sql)"),
            new Option<string>("--tables", "Tables to export (comma-separated)"),
            new Option<bool>("--schema", "Include schema in export"),
            new Option<bool>("--compress", "Compress output files"),
            new Option<string>("--filter", "WHERE clause for data filtering")
        };

        // Automation tools
        var automateCommand = new Command("automate", "Automation and scheduling tools")
        {
            new Argument<string>("config", "Automation configuration file"),
            new Option<bool>("--dry-run", "Show what would be done without executing"),
            new Option<string>("--schedule", "Schedule expression (cron format)"),
            new Option<string>("--log", "Log file path"),
            new Option<bool>("--notify", "Send notifications on completion")
        };

        command.AddCommand(scriptCommand);
        command.AddCommand(importCommand);
        command.AddCommand(exportCommand);
        command.AddCommand(automateCommand);

        return command;
    }

    /// <summary>
    /// Creates the integration and compatibility command.
    /// </summary>
    private static Command CreateIntegrationCommand(IServiceProvider services)
    {
        var command = new Command("integration", "Integration and compatibility features");

        // Native SQLite integration
        var nativeCommand = new Command("native", "Native SQLite integration")
        {
            new Argument<string>("database", "Database file path"),
            new Option<bool>("--test", "Test compatibility with native SQLite"),
            new Option<string>("--sqlite-path", "Path to native sqlite3 executable"),
            new Option<bool>("--compare", "Compare performance with native SQLite"),
            new Option<string>("--output", "Save comparison results")
        };

        // Compatibility mode
        var compatCommand = new Command("compat", "Compatibility mode switching")
        {
            new Argument<string>("database", "Database file path"),
            new Option<CompatibilityMode>("--mode", "Compatibility mode (SQLite3, SQLServer, PostgreSQL, MySQL)"),
            new Option<bool>("--test", "Test compatibility with selected mode"),
            new Option<bool>("--convert", "Convert database for compatibility")
        };

        // Migration utilities
        var migrateCommand = new Command("migrate", "Database migration utilities")
        {
            new Argument<string>("source", "Source database"),
            new Argument<string>("target", "Target database or format"),
            new Option<MigrationType>("--type", "Migration type"),
            new Option<bool>("--schema-only", "Migrate schema only"),
            new Option<bool>("--data-only", "Migrate data only"),
            new Option<string>("--mapping", "Column mapping file")
        };

        // CI/CD integration
        var cicdCommand = new Command("cicd", "CI/CD integration tools")
        {
            new Argument<string>("action", "Action (test, validate, deploy)"),
            new Option<string>("--config", "CI/CD configuration file"),
            new Option<bool>("--generate-reports", "Generate test reports"),
            new Option<string>("--output-dir", "Output directory for reports"),
            new Option<bool>("--fail-on-error", "Fail build on errors")
        };

        command.AddCommand(nativeCommand);
        command.AddCommand(compatCommand);
        command.AddCommand(migrateCommand);
        command.AddCommand(cicdCommand);

        return command;
    }
}