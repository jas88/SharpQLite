using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.Core;
using SharpQLite.Performance;

namespace SharpQLite.Examples;

/// <summary>
/// Comprehensive demonstration of SharpQLite Phase 2 Performance Analysis Framework
/// </summary>
public class PerformanceAnalysisDemo
{
    private readonly ILogger<PerformanceAnalysisDemo>? _logger;

    public PerformanceAnalysisDemo(ILogger<PerformanceAnalysisDemo>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Run complete performance analysis demonstration
    /// </summary>
    public async Task RunComprehensiveDemoAsync()
    {
        _logger?.LogInformation("=== SharpQLite Performance Analysis Demo ===");
        
        try
        {
            // Initialize SharpQLite
            SharpQLite.Initialize();
            
            // 1. Establish performance baselines
            _logger?.LogInformation("\n1. Establishing Performance Baselines...");
            var baseline = await EstablishBaselinesAsync();
            
            // 2. Run individual component analyses
            _logger?.LogInformation("\n2. Running Component Analyses...");
            var bTreeReport = await AnalyzeBTreePerformanceAsync();
            var transactionReport = await AnalyzeTransactionPerformanceAsync();
            var vdbeReport = await AnalyzeVdbePerformanceAsync();
            var memoryReport = await AnalyzeMemoryPerformanceAsync();
            var queryReport = await AnalyzeQueryOptimizationAsync();
            
            // 3. Set up continuous monitoring
            _logger?.LogInformation("\n3. Setting Up Performance Monitoring...");
            using var monitoringFramework = SetupPerformanceMonitoring();
            
            // 4. Generate comprehensive report
            _logger?.LogInformation("\n4. Generating Comprehensive Performance Report...");
            var report = await GenerateComprehensiveReportAsync(baseline, bTreeReport, transactionReport, vdbeReport, memoryReport, queryReport);
            
            // 5. Export reports in different formats
            _logger?.LogInformation("\n5. Exporting Performance Reports...");
            await ExportReportsAsync(report);
            
            // 6. Demonstrate real-time monitoring
            _logger?.LogInformation("\n6. Demonstrating Real-Time Monitoring...");
            await DemonstrateRealTimeMonitoringAsync(monitoringFramework);
            
            _logger?.LogInformation("\n=== Performance Analysis Demo Completed Successfully ===");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Performance analysis demo failed");
            throw;
        }
    }

    /// <summary>
    /// Establish performance baselines against native SQLite
    /// </summary>
    private async Task<PerformanceBaseline> EstablishBaselinesAsync()
    {
        var framework = new PerformanceBenchmarkingFramework(_logger);
        var config = new BaselineConfiguration
        {
            DatasetSize = 10000,
            Iterations = 100,
            IncludeMemoryProfiling = true,
            IncludeConcurrencyTests = true,
            IncludeLargeDatasetTests = true
        };

        _logger?.LogInformation("Establishing baselines with {DatasetSize} records, {Iterations} iterations", 
            config.DatasetSize, config.Iterations);

        var baseline = await framework.EstablishBaselinesAsync(config);
        
        _logger?.LogInformation("Baselines established:");
        _logger?.LogInformation("  - Database creation: {Time}ms, {Memory}MB", 
            baseline.DatabaseOperations.DatabaseCreationTime.TotalMilliseconds,
            baseline.DatabaseOperations.DatabaseCreationMemory / 1024 / 1024);
        _logger?.LogInformation("  - INSERT operations: {AvgTime:F2}μs avg, {Memory}MB", 
            baseline.DatabaseOperations.AverageInsertTime * 1000,
            baseline.DatabaseOperations.InsertMemory / 1024 / 1024);
        _logger?.LogInformation("  - SELECT operations: {AvgTime:F2}μs avg, {Memory}MB", 
            baseline.DatabaseOperations.AverageSelectTime * 1000,
            baseline.DatabaseOperations.SelectMemory / 1024 / 1024);
        
        return baseline;
    }

    /// <summary>
    /// Analyze B-Tree performance
    /// </summary>
    private async Task<BTreePerformanceReport> AnalyzeBTreePerformanceAsync()
    {
        var analyzer = new BTreePerformanceAnalyzer(_logger);
        var config = new BTreeAnalysisConfiguration
        {
            TestDatasetSize = 5000,
            PageSizes = new() { 512, 1024, 2048, 4096, 8192 },
            CacheSizes = new() { 1000, 2000, 5000, 10000 },
            MaxConcurrencyLevel = 16,
            IncludeMemoryProfiling = true,
            IncludeConcurrencyTests = true
        };

        _logger?.LogInformation("Analyzing B-Tree performance with {DatasetSize} records", config.TestDatasetSize);
        
        var report = await analyzer.AnalyzeBTreePerformanceAsync(config);
        
        _logger?.LogInformation("B-Tree Analysis Results:");
        _logger?.LogInformation("  - Page access efficiency: {Efficiency:P2}", 
            report.PageAccessAnalysis.CacheHitRatio);
        _logger?.LogInformation("  - Cursor movement efficiency: {Efficiency:P2}", 
            report.CursorMovementAnalysis.SequentialMovementEfficiency);
        _logger?.LogInformation("  - Tree balance quality: {Quality:P2}", 
            report.BalancingAnalysis.TreeBalanceQuality);
        _logger?.LogInformation("  - Concurrency scalability: {Scalability:F2}x", 
            report.ConcurrencyAnalysis.ScalabilityFactor);
        
        return report;
    }

    /// <summary>
    /// Analyze transaction system performance
    /// </summary>
    private async Task<TransactionPerformanceReport> AnalyzeTransactionPerformanceAsync()
    {
        var analyzer = new TransactionPerformanceAnalyzer(_logger);
        var config = new TransactionAnalysisConfiguration
        {
            TransactionsPerTest = 1000,
            JournalModes = new() { "DELETE", "WAL", "MEMORY", "OFF" },
            CheckpointModes = new() { "PASSIVE", "FULL", "RESTART", "TRUNCATE" },
            MaxConcurrentTransactions = 32,
            IncludeRecoveryTests = true,
            IncludeSavepointTests = true
        };

        _logger?.LogInformation("Analyzing transaction performance with {Transactions} transactions per test", 
            config.TransactionsPerTest);
        
        var report = await analyzer.AnalyzeTransactionPerformanceAsync(config);
        
        // Find best journal mode
        var bestMode = report.JournalModeComparison.PerformanceComparison.OverallPerformance
            .OrderByDescending(p => p.Value.OverallScore)
            .First();
        
        _logger?.LogInformation("Transaction Analysis Results:");
        _logger?.LogInformation("  - Best journal mode: {Mode} (Score: {Score:F3})", 
            bestMode.Key, bestMode.Value.OverallScore);
        _logger?.LogInformation("  - WAL performance: {CommitTime:F2}ms avg commit", 
            report.JournalModeComparison.ModeResults["WAL"]
                .GetValueOrDefault(TransactionScenario.BatchInsert, new()).ExecutionTime);
        _logger?.LogInformation("  - DELETE journal performance: {CommitTime:F2}ms avg commit", 
            report.JournalModeComparison.ModeResults["DELETE"]
                .GetValueOrDefault(TransactionScenario.BatchInsert, new()).ExecutionTime);
        _logger?.LogInformation("  - Checkpoint overhead: {Overhead:P2}", 
            report.CheckpointAnalysis.OverheadAnalysis.OverheadRatio);
        _logger?.LogInformation("  - Lock contention ratio: {Contention:P2}", 
            report.ConcurrencyAnalysis.LockContentionAnalysis.LockContentionRatio);
        
        return report;
    }

    /// <summary>
    /// Analyze VDBE execution performance
    /// </summary>
    private async Task<VdbePerformanceReport> AnalyzeVdbePerformanceAsync()
    {
        var analyzer = new VdbePerformanceAnalyzer(_logger);
        var config = new VdbeAnalysisConfiguration
        {
            InstructionsPerTest = 10000,
            MaxProgramSize = 1000,
            MaxRegisters = 512,
            MaxCursors = 100,
            IncludeMemoryProfiling = true,
            IncludeOptimizationAnalysis = true
        };

        _logger?.LogInformation("Analyzing VDBE performance with {Instructions} instructions per test", 
            config.InstructionsPerTest);
        
        var report = await analyzer.AnalyzeVdbePerformanceAsync(config);
        
        _logger?.LogInformation("VDBE Analysis Results:");
        _logger?.LogInformation("  - Instruction cache efficiency: {Efficiency:P2}", 
            report.InstructionAnalysis.CacheAnalysis.CacheHitRatio);
        _logger?.LogInformation("  - Register utilization: {Utilization:P2}", 
            report.RegisterAnalysis.UtilizationAnalysis.AverageRegisterUtilization);
        _logger?.LogInformation("  - Program execution efficiency: {Efficiency:P2}", 
            report.ProgramAnalysis.ExecutionAnalysis.ExecutionEfficiency);
        _logger?.LogInformation("  - Cursor reuse efficiency: {Efficiency:P2}", 
            report.CursorAnalysis.LifecycleAnalysis.CursorPoolEfficiency);
        _logger?.LogInformation("  - Memory cell access efficiency: {Efficiency:P2}", 
            report.MemoryCellAnalysis.ReadWriteAnalysis.ReadWriteEfficiency);
        
        return report;
    }

    /// <summary>
    /// Analyze memory management performance
    /// </summary>
    private async Task<MemoryPerformanceReport> AnalyzeMemoryPerformanceAsync()
    {
        var analyzer = new MemoryPerformanceAnalyzer(_logger);
        var config = new MemoryAnalysisConfiguration
        {
            TestDatasetSize = 8000,
            AllocationSizes = new() { 64, 256, 1024, 4096, 16384, 65536 },
            IncludePressureTesting = true,
            IncludeLeakDetection = true,
            IncludeFragmentationAnalysis = true
        };

        _logger?.LogInformation("Analyzing memory management performance with {DatasetSize} allocations", 
            config.TestDatasetSize);
        
        var report = await analyzer.AnalyzeMemoryPerformanceAsync(config);
        
        _logger?.LogInformation("Memory Analysis Results:");
        _logger?.LogInformation("  - ArrayPool effectiveness: {HitRatio:P2} hit ratio", 
            report.ArrayPoolAnalysis.HitMissAnalysis.HitRatio);
        _logger?.LogInformation("  - Memory allocation efficiency: {Efficiency:P2}", 
            report.MemorySpanAnalysis.MemoryAllocationAnalysis.MemoryEfficiency);
        _logger?.LogInformation("  - GC pressure optimization: {Optimization:P2}", 
            report.GarbageCollectionAnalysis.OptimizationAnalysis.GcLatencyImprovement);
        _logger?.LogInformation("  - Memory pressure handling: {Recovery:P2} recovery", 
            report.PressureHandlingAnalysis.LowMemoryAnalysis.MemoryReclaimed);
        _logger?.LogInformation("  - Internal fragmentation: {Fragmentation:P2}", 
            report.FragmentationAnalysis.InternalFragmentationAnalysis.WastedMemoryRatio);
        
        return report;
    }

    /// <summary>
    /// Analyze query optimization performance
    /// </summary>
    private async Task<QueryOptimizationReport> AnalyzeQueryOptimizationAsync()
    {
        var analyzer = new QueryOptimizationAnalyzer(_logger);
        var config = new QueryOptimizationConfiguration
        {
            TestQueryComplexities = new() { 1, 5, 10, 25, 50, 100 },
            IncludeIndexOptimization = true,
            IncludeJoinOptimization = true,
            IncludeSubqueryOptimization = true,
            IncludePlanCaching = true
        };

        _logger?.LogInformation("Analyzing query optimization performance");
        
        var report = await analyzer.AnalyzeQueryOptimizationAsync(config);
        
        _logger?.LogInformation("Query Optimization Analysis Results:");
        _logger?.LogInformation("  - Query plan cache hit ratio: {HitRatio:P2}", 
            report.QueryPlanAnalysis.PlanCachingAnalysis.CacheHitRatio);
        _logger?.LogInformation("  - SQL parsing speed: {Speed} chars/sec", 
            report.ParserAnalysis.SqlParsingAnalysis.AverageParsingSpeed);
        _logger?.LogInformation("  - Prepared statement cache: {HitRatio:P2} hit ratio", 
            report.PreparedStatementAnalysis.CachePerformanceAnalysis.HitRatio);
        _logger?.LogInformation("  - Index selection accuracy: {Accuracy:P2}", 
            report.IndexOptimizationAnalysis.IndexSelectionAnalysis.SelectionAccuracy);
        _logger?.LogInformation("  - Join order optimization benefit: {Benefit:P2}", 
            report.JoinOptimizationAnalysis.JoinOrderAnalysis.OrderOptimizationBenefit);
        
        return report;
    }

    /// <summary>
    /// Set up performance monitoring framework
    /// </summary>
    private PerformanceMonitoringFramework SetupPerformanceMonitoring()
    {
        var config = new PerformanceConfiguration
        {
            MonitoringInterval = TimeSpan.FromSeconds(10),
            CleanupInterval = TimeSpan.FromMinutes(1),
            MetricRetentionPeriod = TimeSpan.FromHours(1),
            EnableDetailedLogging = true,
            MonitoredComponents = new() { "BTree", "Transactions", "VDBE", "Memory", "Queries" }
        };

        var framework = new PerformanceMonitoringFramework(config, _logger);
        framework.StartMonitoring();
        
        _logger?.LogInformation("Performance monitoring started with {Interval}s interval", 
            config.MonitoringInterval.TotalSeconds);
        
        return framework;
    }

    /// <summary>
    /// Generate comprehensive performance report
    /// </summary>
    private async Task<ComprehensivePerformanceReport> GenerateComprehensiveReportAsync(
        PerformanceBaseline baseline,
        BTreePerformanceReport bTreeReport,
        TransactionPerformanceReport transactionReport,
        VdbePerformanceReport vdbeReport,
        MemoryPerformanceReport memoryReport,
        QueryOptimizationReport queryReport)
    {
        var generator = new PerformanceReportGenerator(_logger);
        var request = new PerformanceAnalysisRequest
        {
            Components = new() { "BTree", "Transactions", "VDBE", "Memory", "QueryOptimization" },
            Scope = AnalysisScope.Comprehensive,
            AnalysisPeriod = TimeSpan.FromHours(1),
            IncludeBaselineComparison = true,
            IncludeRiskAssessment = true,
            PreferredFormat = ReportFormat.Html
        };

        _logger?.LogInformation("Generating comprehensive performance report...");
        
        var report = await generator.GenerateReportAsync(
            request, bTreeReport, transactionReport, vdbeReport, memoryReport, queryReport, baseline);
        
        _logger?.LogInformation("Comprehensive Report Generated:");
        _logger?.LogInformation("  - Overall Performance Grade: {Grade}", 
            report.ExecutiveSummary.OverallPerformanceGrade);
        _logger?.LogInformation("  - Performance Score: {Score:F2}/100", 
            report.ExecutiveSummary.PerformanceScore);
        _logger?.LogInformation("  - Key Findings: {Count}", 
            report.ExecutiveSummary.KeyFindings.Count);
        _logger?.LogInformation("  - Critical Issues: {Count}", 
            report.ExecutiveSummary.CriticalIssues.Count);
        _logger?.LogInformation("  - Optimization Recommendations: {Count}", 
            report.OptimizationRecommendations.Count);
        _logger?.LogInformation("  - Performance Risks: {Count}", 
            report.RiskAssessment.PerformanceRisks.Count);
        
        return report;
    }

    /// <summary>
    /// Export reports in different formats
    /// </summary>
    private async Task ExportReportsAsync(ComprehensivePerformanceReport report)
    {
        var generator = new PerformanceReportGenerator(_logger);
        var outputDir = Path.Combine(Path.GetTempPath(), "SharpQLite-Performance-Reports");
        Directory.CreateDirectory(outputDir);
        
        var formats = new[] { ReportFormat.Html, ReportFormat.Json, ReportFormat.Markdown };
        
        foreach (var format in formats)
        {
            var fileName = $"SharpQLite-Performance-Report-{DateTime.UtcNow:yyyyMMdd-HHmmss}.{format.ToString().ToLower()}";
            var filePath = Path.Combine(outputDir, fileName);
            
            await generator.ExportReportAsync(report, filePath, format);
            
            _logger?.LogInformation("Report exported: {FilePath}", filePath);
        }
        
        _logger?.LogInformation("All reports exported to: {Directory}", outputDir);
    }

    /// <summary>
    /// Demonstrate real-time monitoring capabilities
    /// </summary>
    private async Task DemonstrateRealTimeMonitoringAsync(PerformanceMonitoringFramework framework)
    {
        _logger?.LogInformation("Demonstrating real-time performance monitoring...");
        
        // Simulate some database operations while monitoring
        for (int i = 0; i < 5; i++)
        {
            _logger?.LogInformation("Monitoring cycle {Cycle}...", i + 1);
            
            // Record some custom metrics
            framework.RecordMetric("demo.operation.count", i + 1, "count");
            framework.RecordMetric("demo.performance.latency", Random.Shared.Next(10, 100), "ms");
            framework.RecordMetric("demo.cache.hit_ratio", Random.Shared.NextDouble() * 0.3 + 0.7, "ratio");
            
            // Simulate some operations with monitoring
            await framework.RecordOperationAsync("demo.database_operation", async () =>
            {
                await Task.Delay(Random.Shared.Next(10, 50));
                return $"Operation {i + 1} completed";
            });
            
            // Get current snapshot
            var snapshot = framework.GetCurrentSnapshot();
            _logger?.LogInformation("  - Active alerts: {Count}", snapshot.ActiveAlerts.Count);
            _logger?.LogInformation("  - Total metrics: {Count}", snapshot.Metrics.Count);
            _logger?.LogInformation("  - CPU usage: {Cpu:P1}", 
                snapshot.Metrics.GetValueOrDefault("system.cpu_usage", new PerformanceMetric { Value = 0 }).Value / 100);
            
            // Get dashboard data
            var dashboard = framework.GetDashboardData();
            _logger?.LogInformation("  - Performance grade: {Grade}", dashboard.PerformanceGrade);
            _logger?.LogInformation("  - Hourly summary: {Ops} operations, {Alerts} alerts", 
                dashboard.HourlySummary.TotalDatabaseOperations, dashboard.HourlySummary.ActiveAlertsCount);
            
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        
        // Generate a monitoring report
        var monitoringReport = framework.GetReport(TimeSpan.FromMinutes(1));
        _logger?.LogInformation("Monitoring Report:");
        _logger?.LogInformation("  - Period: {Start} to {End}", 
            monitoringReport.PeriodStart, monitoringReport.PeriodEnd);
        _logger?.LogInformation("  - Total metrics: {Count}", monitoringReport.Metrics.Count);
        _logger?.LogInformation("  - Total alerts: {Count}", monitoringReport.Alerts.Count);
        _logger?.LogInformation("  - Average CPU: {Cpu:P1}", 
            monitoringReport.Summary.AverageCpuUsage / 100);
        _logger?.LogInformation("  - Peak memory: {Memory}MB", 
            monitoringReport.Summary.PeakMemoryUsage / 1024 / 1024);
        _logger?.LogInformation("  - Overall health: {Health:P1}", 
            monitoringReport.Summary.OverallHealth);
    }

    /// <summary>
    /// Run a quick performance benchmark
    /// </summary>
    public async Task RunQuickBenchmarkAsync()
    {
        _logger?.LogInformation("=== Quick Performance Benchmark ===");
        
        var framework = new PerformanceBenchmarkingFramework(_logger);
        
        // Quick database operations benchmark
        var dbConfig = new BaselineConfiguration { DatasetSize = 1000, Iterations = 10 };
        var dbMetrics = await framework.BenchmarkDatabaseOperations(dbConfig);
        
        _logger?.LogInformation("Quick Benchmark Results:");
        _logger?.LogInformation("  - Database creation: {Time}ms", dbMetrics.DatabaseCreationTime.TotalMilliseconds);
        _logger?.LogInformation("  - INSERT avg: {Time:F2}μs", dbMetrics.AverageInsertTime * 1000);
        _logger?.LogInformation("  - SELECT avg: {Time:F2}μs", dbMetrics.AverageSelectTime * 1000);
        _logger?.LogInformation("  - UPDATE avg: {Time:F2}μs", dbMetrics.AverageUpdateTime * 1000);
        _logger?.LogInformation("  - DELETE avg: {Time:F2}μs", dbMetrics.AverageDeleteTime * 1000);
    }
}

/// <summary>
/// Program entry point for the performance analysis demo
/// </summary>
public class Program
{
    public static async Task Main(string[] args)
    {
        // Configure logging
        using var loggerFactory = LoggerFactory.Create(builder =>
            builder.AddConsole().SetMinimumLevel(LogLevel.Information));
        
        var logger = loggerFactory.CreateLogger<PerformanceAnalysisDemo>();
        var demo = new PerformanceAnalysisDemo(logger);
        
        try
        {
            if (args.Length > 0 && args[0] == "--quick")
            {
                await demo.RunQuickBenchmarkAsync();
            }
            else
            {
                await demo.RunComprehensiveDemoAsync();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Performance analysis demo failed");
            Environment.ExitCode = 1;
        }
        
        logger.LogInformation("Performance analysis demo completed. Press any key to exit.");
        Console.ReadKey();
    }
}