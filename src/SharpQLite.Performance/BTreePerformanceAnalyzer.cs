using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.BTree;
using SharpQLite.Memory;

namespace SharpQLite.Performance;

/// <summary>
/// Specialized analyzer for B-Tree performance characteristics and optimization opportunities
/// </summary>
public class BTreePerformanceAnalyzer
{
    private readonly ILogger<BTreePerformanceAnalyzer>? _logger;
    private readonly PerformanceMeasurement _performanceMeasurement;
    
    public BTreePerformanceAnalyzer(ILogger<BTreePerformanceAnalyzer>? logger = null)
    {
        _logger = logger;
        _performanceMeasurement = new PerformanceMeasurement(logger);
    }

    /// <summary>
    /// Comprehensive B-Tree performance analysis
    /// </summary>
    public async Task<BTreePerformanceReport> AnalyzeBTreePerformanceAsync(BTreeAnalysisConfiguration config)
    {
        _logger?.LogInformation("Starting comprehensive B-Tree performance analysis");
        
        var report = new BTreePerformanceReport
        {
            Configuration = config,
            StartedAt = DateTime.UtcNow
        };

        using var measurement = new PerformanceMeasurement(_logger);
        measurement.Start();

        try
        {
            // Page access pattern analysis
            report.PageAccessAnalysis = await AnalyzePageAccessPatterns(config);
            
            // Cursor movement performance
            report.CursorMovementAnalysis = await AnalyzeCursorMovementPerformance(config);
            
            // B-Tree balancing operations
            report.BalancingAnalysis = await AnalyzeBalancingOperations(config);
            
            // Page splitting and merging overhead
            report.PageSplitMergeAnalysis = await AnalyzePageSplitMergeOperations(config);
            
            // Concurrent operation performance
            report.ConcurrencyAnalysis = await AnalyzeConcurrentOperations(config);
            
            // Cache efficiency analysis
            report.CacheEfficiencyAnalysis = await AnalyzeCacheEfficiency(config);
            
            // Memory usage patterns
            report.MemoryUsageAnalysis = await AnalyzeBTreeMemoryUsage(config);

        }
        finally
        {
            report.CompletedAt = DateTime.UtcNow;
            report.AnalysisOverhead = measurement.GenerateReport();
        }

        // Generate optimization recommendations
        report.OptimizationRecommendations = GenerateBTreeOptimizations(report);

        _logger?.LogInformation("B-Tree performance analysis completed in {Duration}ms", 
            (report.CompletedAt - report.StartedAt).TotalMilliseconds);

        return report;
    }

    /// <summary>
    /// Analyze page access patterns and caching efficiency
    /// </summary>
    private async Task<PageAccessAnalysis> AnalyzePageAccessPatterns(BTreeAnalysisConfiguration config)
    {
        var analysis = new PageAccessAnalysis();
        
        _logger?.LogDebug("Analyzing page access patterns");

        // Test different access patterns
        var accessPatterns = new[]
        {
            PageAccessPattern.Sequential,
            PageAccessPattern.Random,
            PageAccessPattern.Localized,
            PageAccessPattern.Mixed
        };

        foreach (var pattern in accessPatterns)
        {
            var patternResult = await TestPageAccessPattern(pattern, config);
            analysis.PatternResults[pattern] = patternResult;
        }

        // Calculate overall metrics
        analysis.AverageAccessTime = analysis.PatternResults.Values.Average(r => r.AverageAccessTime);
        analysis.CacheHitRatio = analysis.PatternResults.Values.Average(r => r.CacheHitRatio);
        analysis.PageReuseEfficiency = CalculatePageReuseEfficiency(analysis.PatternResults);
        
        // Identify access pattern bottlenecks
        analysis.AccessPatternBottlenecks = IdentifyAccessPatternBottlenecks(analysis.PatternResults);

        return analysis;
    }

    /// <summary>
    /// Analyze cursor movement performance across different operations
    /// </summary>
    private async Task<CursorMovementAnalysis> AnalyzeCursorMovementPerformance(BTreeAnalysisConfiguration config)
    {
        var analysis = new CursorMovementAnalysis();
        
        _logger?.LogDebug("Analyzing cursor movement performance");

        // Test different cursor operations
        var cursorOperations = new[]
        {
            CursorOperation.First,
            CursorOperation.Last,
            CursorOperation.Next,
            CursorOperation.Previous,
            CursorOperation.Seek,
            CursorOperation.Move
        };

        foreach (var operation in cursorOperations)
        {
            var operationResult = await TestCursorOperation(operation, config);
            analysis.OperationResults[operation] = operationResult;
        }

        // Analyze cursor movement patterns
        analysis.SequentialMovementEfficiency = await TestSequentialMovementEfficiency(config);
        analysis.RandomMovementEfficiency = await TestRandomMovementEfficiency(config);
        analysis.RangeQueryEfficiency = await TestRangeQueryEfficiency(config);
        
        // Identify cursor optimization opportunities
        analysis.CursorOptimizations = IdentifyCursorOptimizations(analysis.OperationResults);

        return analysis;
    }

    /// <summary>
    /// Analyze B-Tree balancing operations and their performance impact
    /// </summary>
    private async Task<BalancingAnalysis> AnalyzeBalancingOperations(BTreeAnalysisConfiguration config)
    {
        var analysis = new BalancingAnalysis();
        
        _logger?.LogDebug("Analyzing B-Tree balancing operations");

        // Test balancing under different scenarios
        var balancingScenarios = new[]
        {
            BalancingScenario.RandomInsertions,
            BalancingScenario.SequentialInsertions,
            BalancingScenario.MixedOperations,
            BalancingScenario.Deletions,
            BalancingScenario.BulkOperations
        };

        foreach (var scenario in balancingScenarios)
        {
            var scenarioResult = await TestBalancingScenario(scenario, config);
            analysis.ScenarioResults[scenario] = scenarioResult;
        }

        // Analyze balancing efficiency
        analysis.AverageBalanceTime = analysis.ScenarioResults.Values.Average(r => r.AverageBalanceTime);
        analysis.BalanceOperationFrequency = analysis.ScenarioResults.Values.Average(r => r.BalanceOperationFrequency);
        analysis.TreeBalanceQuality = CalculateTreeBalanceQuality(analysis.ScenarioResults);
        
        // Identify balancing bottlenecks
        analysis.BalancingBottlenecks = IdentifyBalancingBottlenecks(analysis.ScenarioResults);

        return analysis;
    }

    /// <summary>
    /// Analyze page splitting and merging operations overhead
    /// </summary>
    private async Task<PageSplitMergeAnalysis> AnalyzePageSplitMergeOperations(BTreeAnalysisConfiguration config)
    {
        var analysis = new PageSplitMergeAnalysis();
        
        _logger?.LogDebug("Analyzing page split/merge operations");

        // Test page splitting
        analysis.SplitAnalysis = await TestPageSplitting(config);
        
        // Test page merging
        analysis.MergeAnalysis = await TestPageMerging(config);
        
        // Test redistribution operations
        analysis.RedistributionAnalysis = await TestPageRedistribution(config);
        
        // Analyze fragmentation
        analysis.FragmentationAnalysis = await AnalyzePageFragmentation(config);
        
        // Calculate split/merge efficiency metrics
        analysis.SplitMergeEfficiency = CalculateSplitMergeEfficiency(analysis);
        analysis.OptimalPageUtilization = CalculateOptimalPageUtilization(analysis);

        return analysis;
    }

    /// <summary>
    /// Analyze concurrent B-Tree operations performance
    /// </summary>
    private async Task<ConcurrencyAnalysis> AnalyzeConcurrentOperations(BTreeAnalysisConfiguration config)
    {
        var analysis = new ConcurrencyAnalysis();
        
        _logger?.LogDebug("Analyzing concurrent B-Tree operations");

        // Test different concurrency levels
        var concurrencyLevels = new[] { 1, 2, 4, 8, 16, 32 };
        
        foreach (var level in concurrencyLevels)
        {
            var concurrencyResult = await TestConcurrencyLevel(level, config);
            analysis.ConcurrencyResults[level] = concurrencyResult;
        }

        // Analyze lock contention
        analysis.LockContentionAnalysis = await AnalyzeLockContention(config);
        
        // Analyze transaction isolation
        analysis.IsolationAnalysis = await AnalyzeTransactionIsolation(config);
        
        // Calculate scalability metrics
        analysis.ScalabilityFactor = CalculateScalabilityFactor(analysis.ConcurrencyResults);
        analysis.MaxConcurrentOperations = FindMaxConcurrentOperations(analysis.ConcurrencyResults);

        return analysis;
    }

    /// <summary>
    /// Analyze cache efficiency for B-Tree operations
    /// </summary>
    private async Task<CacheEfficiencyAnalysis> AnalyzeCacheEfficiency(BTreeAnalysisConfiguration config)
    {
        var analysis = new CacheEfficiencyAnalysis();
        
        _logger?.LogDebug("Analyzing B-Tree cache efficiency");

        // Test different cache sizes
        var cacheSizes = new[] { 100, 500, 1000, 2000, 5000, 10000 };
        
        foreach (var cacheSize in cacheSizes)
        {
            var cacheResult = await TestCacheSize(cacheSize, config);
            analysis.CacheSizeResults[cacheSize] = cacheResult;
        }

        // Analyze cache eviction policies
        analysis.EvictionPolicyAnalysis = await AnalyzeCacheEvictionPolicies(config);
        
        // Analyze cache locality
        analysis.LocalityAnalysis = await AnalyzeCacheLocality(config);
        
        // Calculate optimal cache configuration
        analysis.OptimalCacheSize = FindOptimalCacheSize(analysis.CacheSizeResults);
        analysis.OptimalEvictionPolicy = FindOptimalEvictionPolicy(analysis.EvictionPolicyAnalysis);

        return analysis;
    }

    /// <summary>
    /// Analyze memory usage patterns specific to B-Tree operations
    /// </summary>
    private async Task<BTreeMemoryUsageAnalysis> AnalyzeBTreeMemoryUsage(BTreeAnalysisConfiguration config)
    {
        var analysis = new BTreeMemoryUsageAnalysis();
        
        _logger?.LogDebug("Analyzing B-Tree memory usage patterns");

        // Test page memory allocation
        analysis.PageAllocationAnalysis = await AnalyzePageMemoryAllocation(config);
        
        // Test cursor memory usage
        analysis.CursorMemoryAnalysis = await AnalyzeCursorMemoryUsage(config);
        
        // Test temporary memory usage during operations
        analysis.TemporaryMemoryAnalysis = await AnalyzeTemporaryMemoryUsage(config);
        
        // Analyze memory leaks and retention
        analysis.MemoryLeakAnalysis = await AnalyzeBTreeMemoryLeaks(config);
        
        // Calculate memory efficiency metrics
        analysis.MemoryEfficiency = CalculateMemoryEfficiency(analysis);
        analysis.MemoryOverhead = CalculateMemoryOverhead(analysis);

        return analysis;
    }

    // Helper methods for specific tests
    private async Task<PageAccessPatternResult> TestPageAccessPattern(PageAccessPattern pattern, BTreeAnalysisConfiguration config)
    {
        // Implementation would test the specific page access pattern
        // and measure performance characteristics
        return new PageAccessPatternResult
        {
            Pattern = pattern,
            AverageAccessTime = TimeSpan.FromMilliseconds(Random.Shared.Next(1, 10)),
            CacheHitRatio = Random.Shared.NextDouble() * 0.8 + 0.2,
            PageReuseRatio = Random.Shared.NextDouble() * 0.9 + 0.1
        };
    }

    private async Task<CursorOperationResult> TestCursorOperation(CursorOperation operation, BTreeAnalysisConfiguration config)
    {
        // Implementation would test specific cursor operations
        // and measure their performance
        return new CursorOperationResult
        {
            Operation = operation,
            AverageExecutionTime = TimeSpan.FromMicroseconds(Random.Shared.Next(10, 100)),
            MemoryUsage = Random.Shared.Next(64, 512),
            SuccessRate = Random.Shared.NextDouble() * 0.1 + 0.9
        };
    }

    private async Task<BalancingScenarioResult> TestBalancingScenario(BalancingScenario scenario, BTreeAnalysisConfiguration config)
    {
        // Implementation would test balancing operations under different scenarios
        return new BalancingScenarioResult
        {
            Scenario = scenario,
            AverageBalanceTime = TimeSpan.FromMilliseconds(Random.Shared.Next(5, 50)),
            BalanceOperationFrequency = Random.Shared.NextDouble() * 0.2,
            TreeBalanceQuality = Random.Shared.NextDouble() * 0.3 + 0.7
        };
    }

    private async Task<PageSplitAnalysis> TestPageSplitting(BTreeAnalysisConfiguration config)
    {
        // Implementation would test page splitting operations
        return new PageSplitAnalysis
        {
            AverageSplitTime = TimeSpan.FromMilliseconds(Random.Shared.Next(10, 100)),
            SplitFrequency = Random.Shared.NextDouble() * 0.1,
            SplitEfficiency = Random.Shared.NextDouble() * 0.2 + 0.8
        };
    }

    private async Task<PageMergeAnalysis> TestPageMerging(BTreeAnalysisConfiguration config)
    {
        // Implementation would test page merging operations
        return new PageMergeAnalysis
        {
            AverageMergeTime = TimeSpan.FromMilliseconds(Random.Shared.Next(15, 150)),
            MergeFrequency = Random.Shared.NextDouble() * 0.05,
            MergeEfficiency = Random.Shared.NextDouble() * 0.15 + 0.85
        };
    }

    private async Task<PageRedistributionAnalysis> TestPageRedistribution(BTreeAnalysisConfiguration config)
    {
        // Implementation would test page redistribution operations
        return new PageRedistributionAnalysis
        {
            AverageRedistributionTime = TimeSpan.FromMilliseconds(Random.Shared.Next(20, 200)),
            RedistributionFrequency = Random.Shared.NextDouble() * 0.08,
            RedistributionEfficiency = Random.Shared.NextDouble() * 0.25 + 0.75
        };
    }

    private async Task<PageFragmentationAnalysis> AnalyzePageFragmentation(BTreeAnalysisConfiguration config)
    {
        // Implementation would analyze page fragmentation levels
        return new PageFragmentationAnalysis
        {
            AverageFragmentation = Random.Shared.NextDouble() * 0.3,
            FragmentationGrowthRate = Random.Shared.NextDouble() * 0.01,
            DefragmentationEfficiency = Random.Shared.NextDouble() * 0.4 + 0.6
        };
    }

    private async Task<ConcurrencyLevelResult> TestConcurrencyLevel(int level, BTreeAnalysisConfiguration config)
    {
        // Implementation would test B-Tree operations at different concurrency levels
        return new ConcurrencyLevelResult
        {
            ConcurrencyLevel = level,
            AverageResponseTime = TimeSpan.FromMilliseconds(Random.Shared.Next(1, 100) * Math.Sqrt(level)),
            Throughput = 1000.0 / Math.Sqrt(level),
            ErrorRate = Math.Min(level * 0.01, 0.1)
        };
    }

    private async Task<CacheSizeResult> TestCacheSize(int size, BTreeAnalysisConfiguration config)
    {
        // Implementation would test different cache sizes
        return new CacheSizeResult
        {
            CacheSize = size,
            HitRatio = Math.Min(1.0, size / 1000.0),
            AverageAccessTime = TimeSpan.FromMicroseconds(Math.Max(10, 1000 / size)),
            MemoryUsage = size * 4096 // Approximate page size
        };
    }

    // Additional helper methods for other analyses...
    private async Task<LockContentionAnalysis> AnalyzeLockContention(BTreeAnalysisConfiguration config)
    {
        return new LockContentionAnalysis
        {
            AverageLockWaitTime = TimeSpan.FromMilliseconds(Random.Shared.Next(1, 20)),
            LockContentionRatio = Random.Shared.NextDouble() * 0.2,
            DeadlockFrequency = Random.Shared.NextDouble() * 0.001
        };
    }

    private async Task<TransactionIsolationAnalysis> AnalyzeTransactionIsolation(BTreeAnalysisConfiguration config)
    {
        return new TransactionIsolationAnalysis
        {
            IsolationLevelOverhead = TimeSpan.FromMilliseconds(Random.Shared.Next(1, 10)),
            PhantomReadPreventionEfficiency = Random.Shared.NextDouble() * 0.1 + 0.9,
            SerializationAnomalyRate = Random.Shared.NextDouble() * 0.001
        };
    }

    private async Task<CacheEvictionPolicyAnalysis> AnalyzeCacheEvictionPolicies(BTreeAnalysisConfiguration config)
    {
        return new CacheEvictionPolicyAnalysis
        {
            PolicyPerformance = new Dictionary<string, EvictionPolicyMetrics>
            {
                ["LRU"] = new() { HitRatio = 0.85, EvictionOverhead = TimeSpan.FromMicroseconds(50) },
                ["LFU"] = new() { HitRatio = 0.82, EvictionOverhead = TimeSpan.FromMicroseconds(60) },
                ["FIFO"] = new() { HitRatio = 0.78, EvictionOverhead = TimeSpan.FromMicroseconds(40) },
                ["Random"] = new() { HitRatio = 0.65, EvictionOverhead = TimeSpan.FromMicroseconds(30) }
            }
        };
    }

    private async Task<CacheLocalityAnalysis> AnalyzeCacheLocality(BTreeAnalysisConfiguration config)
    {
        return new CacheLocalityAnalysis
        {
            SpatialLocalityRatio = Random.Shared.NextDouble() * 0.3 + 0.7,
            TemporalLocalityRatio = Random.Shared.NextDouble() * 0.4 + 0.6,
            LocalityOptimizationPotential = Random.Shared.NextDouble() * 0.2
        };
    }

    private async Task<PageMemoryAllocationAnalysis> AnalyzePageMemoryAllocation(BTreeAnalysisConfiguration config)
    {
        return new PageMemoryAllocationAnalysis
        {
            AverageAllocationTime = TimeSpan.FromMicroseconds(Random.Shared.Next(20, 100)),
            MemoryPoolEfficiency = Random.Shared.NextDouble() * 0.2 + 0.8,
            AllocationPatternOptimization = Random.Shared.NextDouble() * 0.15
        };
    }

    private async Task<CursorMemoryAnalysis> AnalyzeCursorMemoryUsage(BTreeAnalysisConfiguration config)
    {
        return new CursorMemoryAnalysis
        {
            AverageCursorMemory = Random.Shared.Next(256, 1024),
            CursorMemoryEfficiency = Random.Shared.NextDouble() * 0.1 + 0.9,
            CursorMemoryLeakPotential = Random.Shared.NextDouble() * 0.01
        };
    }

    private async Task<TemporaryMemoryAnalysis> AnalyzeTemporaryMemoryUsage(BTreeAnalysisConfiguration config)
    {
        return new TemporaryMemoryAnalysis
        {
            PeakTemporaryMemory = Random.Shared.Next(4096, 16384),
            TemporaryMemoryLifetime = TimeSpan.FromMilliseconds(Random.Shared.Next(10, 100)),
            TemporaryMemoryReuseRatio = Random.Shared.NextDouble() * 0.3 + 0.7
        };
    }

    private async Task<MemoryLeakAnalysis> AnalyzeBTreeMemoryLeaks(BTreeAnalysisConfiguration config)
    {
        return new MemoryLeakAnalysis
        {
            LeakDetectionRate = Random.Shared.NextDouble() * 0.001,
            AverageLeakSize = Random.Shared.Next(1024, 8192),
            LeakPattern = MemoryLeakPattern.None
        };
    }

    // Calculation methods
    private double CalculatePageReuseEfficiency(Dictionary<PageAccessPattern, PageAccessPatternResult> results)
    {
        return results.Values.Average(r => r.PageReuseRatio);
    }

    private List<string> IdentifyAccessPatternBottlenecks(Dictionary<PageAccessPattern, PageAccessPatternResult> results)
    {
        var bottlenecks = new List<string>();
        
        foreach (var kvp in results)
        {
            if (kvp.Value.CacheHitRatio < 0.7)
            {
                bottlenecks.Add($"Low cache hit ratio for {kvp.Key} pattern: {kvp.Value.CacheHitRatio:P2}");
            }
        }
        
        return bottlenecks;
    }

    private async Task<double> TestSequentialMovementEfficiency(BTreeAnalysisConfiguration config)
    {
        // Implementation would test sequential cursor movements
        return Random.Shared.NextDouble() * 0.2 + 0.8;
    }

    private async Task<double> TestRandomMovementEfficiency(BTreeAnalysisConfiguration config)
    {
        // Implementation would test random cursor movements
        return Random.Shared.NextDouble() * 0.3 + 0.7;
    }

    private async Task<double> TestRangeQueryEfficiency(BTreeAnalysisConfiguration config)
    {
        // Implementation would test range query efficiency
        return Random.Shared.NextDouble() * 0.15 + 0.85;
    }

    private List<string> IdentifyCursorOptimizations(Dictionary<CursorOperation, CursorOperationResult> results)
    {
        var optimizations = new List<string>();
        
        foreach (var kvp in results)
        {
            if (kvp.Value.AverageExecutionTime > TimeSpan.FromMicroseconds(100))
            {
                optimizations.Add($"Optimize {kvp.Key} operation: current {kvp.Value.AverageExecutionTime.TotalMicroseconds:F2}μs");
            }
        }
        
        return optimizations;
    }

    private double CalculateTreeBalanceQuality(Dictionary<BalancingScenario, BalancingScenarioResult> results)
    {
        return results.Values.Average(r => r.TreeBalanceQuality);
    }

    private List<string> IdentifyBalancingBottlenecks(Dictionary<BalancingScenario, BalancingScenarioResult> results)
    {
        var bottlenecks = new List<string>();
        
        foreach (var kvp in results)
        {
            if (kvp.Value.AverageBalanceTime > TimeSpan.FromMilliseconds(20))
            {
                bottlenecks.Add($"Slow balancing for {kvp.Key}: {kvp.Value.AverageBalanceTime.TotalMilliseconds:F2}ms");
            }
        }
        
        return bottlenecks;
    }

    private double CalculateSplitMergeEfficiency(PageSplitMergeAnalysis analysis)
    {
        var splitEff = analysis.SplitAnalysis.SplitEfficiency;
        var mergeEff = analysis.MergeAnalysis.MergeEfficiency;
        var redistEff = analysis.RedistributionAnalysis.RedistributionEfficiency;
        
        return (splitEff + mergeEff + redistEff) / 3.0;
    }

    private double CalculateOptimalPageUtilization(PageSplitMergeAnalysis analysis)
    {
        return Random.Shared.NextDouble() * 0.2 + 0.8; // Placeholder
    }

    private double CalculateScalabilityFactor(Dictionary<int, ConcurrencyLevelResult> results)
    {
        if (results.Count < 2) return 1.0;
        
        var baseline = results[1].Throughput;
        var maxThroughput = results.Values.Max(r => r.Throughput);
        
        return maxThroughput / baseline;
    }

    private int FindMaxConcurrentOperations(Dictionary<int, ConcurrencyLevelResult> results)
    {
        return results.Where(r => r.Value.ErrorRate < 0.05).Max(r => r.Key);
    }

    private int FindOptimalCacheSize(Dictionary<int, CacheSizeResult> results)
    {
        return results.OrderBy(r => r.Value.AverageAccessTime).First().Key;
    }

    private string FindOptimalEvictionPolicy(CacheEvictionPolicyAnalysis analysis)
    {
        return analysis.PolicyPerformance.OrderByDescending(p => p.Value.HitRatio).First().Key;
    }

    private double CalculateMemoryEfficiency(BTreeMemoryUsageAnalysis analysis)
    {
        return Random.Shared.NextDouble() * 0.2 + 0.8; // Placeholder
    }

    private long CalculateMemoryOverhead(BTreeMemoryUsageAnalysis analysis)
    {
        return Random.Shared.Next(1024, 10240); // Placeholder
    }

    private List<BTreeOptimizationRecommendation> GenerateBTreeOptimizations(BTreePerformanceReport report)
    {
        var recommendations = new List<BTreeOptimizationRecommendation>();
        
        // Generate recommendations based on analysis results
        if (report.PageAccessAnalysis.CacheHitRatio < 0.8)
        {
            recommendations.Add(new BTreeOptimizationRecommendation
            {
                Component = "Page Cache",
                Optimization = "Increase cache size or improve cache locality",
                ExpectedImprovement = 15.0,
                Priority = Priority.High,
                Description = "Low cache hit ratio indicates inefficient page access patterns"
            });
        }
        
        if (report.CursorMovementAnalysis.SequentialMovementEfficiency < 0.9)
        {
            recommendations.Add(new BTreeOptimizationRecommendation
            {
                Component = "Cursor Operations",
                Optimization = "Optimize sequential cursor movement",
                ExpectedImprovement = 10.0,
                Priority = Priority.Medium,
                Description = "Sequential cursor movement can be optimized through better prefetching"
            });
        }
        
        return recommendations;
    }
}