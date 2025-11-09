using System;
using System.Collections.Generic;

namespace SharpQLite.Performance;

/// <summary>
/// Performance baseline metrics for comparison
/// </summary>
public class PerformanceBaseline
{
    public BaselineConfiguration TestConfiguration { get; set; } = new();
    public DateTime EstablishedAt { get; set; }
    public EnvironmentInfo EnvironmentInfo { get; set; } = new();
    public DatabaseOperationMetrics DatabaseOperations { get; set; } = new();
    public BTreeOperationMetrics BTreeOperations { get; set; } = new();
    public TransactionPerformanceMetrics TransactionPerformance { get; set; } = new();
    public VdbeExecutionMetrics VdbeExecution { get; set; } = new();
    public MemoryManagementMetrics MemoryManagement { get; set; } = new();
    public QueryOptimizationMetrics QueryOptimization { get; set; } = new();
    public PerformanceReport FrameworkOverhead { get; set; } = new();
}

/// <summary>
/// Configuration for baseline testing
/// </summary>
public class BaselineConfiguration
{
    public int DatasetSize { get; set; } = 10000;
    public int Iterations { get; set; } = 100;
    public TimeSpan WarmupTime { get; set; } = TimeSpan.FromSeconds(5);
    public List<int> PageSizes { get; set; } = new() { 512, 1024, 2048, 4096, 8192 };
    public List<string> JournalModes { get; set; } = new() { "DELETE", "WAL", "MEMORY", "OFF" };
    public List<int> CacheSizes { get; set; } = new() { 1000, 2000, 5000, 10000, 20000 };
    public bool IncludeMemoryProfiling { get; set; } = true;
    public bool IncludeConcurrencyTests { get; set; } = true;
    public bool IncludeLargeDatasetTests { get; set; } = true;
}

/// <summary>
/// Configuration for performance analysis
/// </summary>
public class AnalysisConfiguration
{
    public PerformanceRegressionThreshold RegressionThresholds { get; set; } = new();
    public List<string> FocusAreas { get; set; } = new();
    public bool IncludeBaselineComparison { get; set; } = true;
    public bool GenerateDetailedReport { get; set; } = true;
    public TimeSpan MaximumAnalysisTime { get; set; } = TimeSpan.FromHours(2);
}

/// <summary>
/// Thresholds for detecting performance regressions
/// </summary>
public class PerformanceRegressionThreshold
{
    public double DatabaseOperationsRegressionPercent { get; set; } = 10.0;
    public double BTreeOperationsRegressionPercent { get; set; } = 15.0;
    public double TransactionPerformanceRegressionPercent { get; set; } = 12.0;
    public double VdbeExecutionRegressionPercent { get; set; } = 10.0;
    public double MemoryUsageRegressionPercent { get; set; } = 20.0;
    public double QueryOptimizationRegressionPercent { get; set; } = 8.0;
}

/// <summary>
/// Database operation performance metrics
/// </summary>
public class DatabaseOperationMetrics
{
    public TimeSpan DatabaseCreationTime { get; set; }
    public long DatabaseCreationMemory { get; set; }
    public TimeSpan DatabaseOpenTime { get; set; }
    public long DatabaseOpenMemory { get; set; }
    public TimeSpan InsertTime { get; set; }
    public long InsertMemory { get; set; }
    public TimeSpan SelectTime { get; set; }
    public long SelectMemory { get; set; }
    public TimeSpan UpdateTime { get; set; }
    public long UpdateMemory { get; set; }
    public TimeSpan DeleteTime { get; set; }
    public long DeleteMemory { get; set; }
    public TimeSpan LargeDatasetInsertTime { get; set; }
    public long LargeDatasetInsertMemory { get; set; }
    public TimeSpan LargeDatasetSelectTime { get; set; }
    public long LargeDatasetSelectMemory { get; set; }
    
    // Performance per operation
    public double AverageInsertTimeMs => InsertTime.TotalMilliseconds / 1000; // 1000 inserts in test
    public double AverageSelectTimeMs => SelectTime.TotalMilliseconds / 100; // 100 selects in test
    public double AverageUpdateTimeMs => UpdateTime.TotalMilliseconds / 100; // 100 updates in test
    public double AverageDeleteTimeMs => DeleteTime.TotalMilliseconds / 100; // 100 deletes in test
}

/// <summary>
/// B-Tree operation performance metrics
/// </summary>
public class BTreeOperationMetrics
{
    public Dictionary<int, BTreePageSizeMetrics> PageSizeMetrics { get; set; } = new();
    public CursorMovementMetrics CursorMovement { get; set; } = new();
    public PageAccessPatternMetrics PageAccessPatterns { get; set; } = new();
    public BTreeBalancingMetrics BalancingOperations { get; set; } = new();
}

/// <summary>
/// B-Tree page size specific metrics
/// </summary>
public class BTreePageSizeMetrics
{
    public int PageSize { get; set; }
    public TimeSpan PageAccessTime { get; set; }
    public TimeSpan CellInsertionTime { get; set; }
    public TimeSpan CellSearchTime { get; set; }
    public TimeSpan CellDeletionTime { get; set; }
    public int MaxCellsPerPage { get; set; }
    public double PageUtilization { get; set; }
    public TimeSpan PageSplitTime { get; set; }
    public TimeSpan PageMergeTime { get; set; }
}

/// <summary>
/// Cursor movement performance metrics
/// </summary>
public class CursorMovementMetrics
{
    public TimeSpan FirstTime { get; set; }
    public TimeSpan LastTime { get; set; }
    public TimeSpan NextTime { get; set; }
    public TimeSpan PreviousTime { get; set; }
    public TimeSpan SeekTime { get; set; }
    public TimeSpan MoveTime { get; set; }
}

/// <summary>
/// Page access pattern metrics
/// </summary>
public class PageAccessPatternMetrics
{
    public TimeSpan SequentialAccessTime { get; set; }
    public TimeSpan RandomAccessTime { get; set; }
    public double CacheHitRatio { get; set; }
    public double PageReuseRatio { get; set; }
    public int AveragePagesPerOperation { get; set; }
}

/// <summary>
/// B-Tree balancing operation metrics
/// </summary>
public class BTreeBalancingMetrics
{
    public TimeSpan BalanceTime { get; set; }
    public TimeSpan RedistributionTime { get; set; }
    public TimeSpan RebalancingTime { get; set; }
    public int AverageBalanceOperations { get; set; }
    public double TreeBalanceEfficiency { get; set; }
}

/// <summary>
/// Transaction performance metrics
/// </summary>
public class TransactionPerformanceMetrics
{
    public JournalModeMetrics WalPerformance { get; set; } = new();
    public JournalModeMetrics DeleteJournalPerformance { get; set; } = new();
    public CheckpointMetrics CheckpointPerformance { get; set; } = new();
    public SavepointMetrics SavepointPerformance { get; set; } = new();
    public ConcurrentTransactionMetrics ConcurrentTransactions { get; set; } = new();
}

/// <summary>
/// Journal mode specific metrics
/// </summary>
public class JournalModeMetrics
{
    public string Mode { get; set; } = string.Empty;
    public TimeSpan CommitTime { get; set; }
    public TimeSpan RollbackTime { get; set; }
    public long JournalSize { get; set; }
    public TimeSpan JournalWriteTime { get; set; }
    public TimeSpan RecoveryTime { get; set; }
    public double ConcurrencyFactor { get; set; }
}

/// <summary>
/// Checkpoint operation metrics
/// </summary>
public class CheckpointMetrics
{
    public TimeSpan PassiveCheckpointTime { get; set; }
    public TimeSpan FullCheckpointTime { get; set; }
    public TimeSpan RestartCheckpointTime { get; set; }
    public long CheckpointedPages { get; set; }
    public double CheckpointEfficiency { get; set; }
}

/// <summary>
/// Savepoint operation metrics
/// </summary>
public class SavepointMetrics
{
    public TimeSpan CreateSavepointTime { get; set; }
    public TimeSpan ReleaseSavepointTime { get; set; }
    public TimeSpan RollbackToSavepointTime { get; set; }
    public long SavepointMemoryOverhead { get; set; }
    public int MaxSavepointsPerTransaction { get; set; }
}

/// <summary>
/// Concurrent transaction metrics
/// </summary>
public class ConcurrentTransactionMetrics
{
    public TimeSpan ConcurrentCommitTime { get; set; }
    public TimeSpan ConcurrentReadTime { get; set; }
    public TimeSpan ConcurrentWriteTime { get; set; }
    public double LockContentionRatio { get; set; }
    public int MaxConcurrentTransactions { get; set; }
    public double ThroughputDegradationFactor { get; set; }
}

/// <summary>
/// VDBE execution performance metrics
/// </summary>
public class VdbeExecutionMetrics
{
    public InstructionExecutionMetrics InstructionExecution { get; set; } = new();
    public RegisterManagementMetrics RegisterManagement { get; set; } = new();
    public VdbeCursorOperationMetrics CursorOperations { get; set; } = new();
    public ProgramExecutionMetrics ProgramExecution { get; set; } = new();
}

/// <summary>
/// Instruction execution metrics
/// </summary>
public class InstructionExecutionMetrics
{
    public TimeSpan AverageInstructionTime { get; set; }
    public TimeSpan MinInstructionTime { get; set; }
    public TimeSpan MaxInstructionTime { get; set; }
    public long TotalInstructionsExecuted { get; set; }
    public Dictionary<string, TimeSpan> InstructionTypeTimes { get; set; } = new();
    public double InstructionCacheHitRatio { get; set; }
}

/// <summary>
/// Register management metrics
/// </summary>
public class RegisterManagementMetrics
{
    public TimeSpan RegisterAccessTime { get; set; }
    public TimeSpan RegisterAllocationTime { get; set; }
    public TimeSpan RegisterDeallocationTime { get; set; }
    public int MaxRegistersUsed { get; set; }
    public int AverageRegistersPerProgram { get; set; }
    public double RegisterUtilization { get; set; }
}

/// <summary>
/// VDBE cursor operation metrics
/// </summary>
public class VdbeCursorOperationMetrics
{
    public TimeSpan CursorOpenTime { get; set; }
    public TimeSpan CursorCloseTime { get; set; }
    public TimeSpan CursorRewindTime { get; set; }
    public TimeSpan CursorNextTime { get; set; }
    public TimeSpan CursorSeekTime { get; set; }
    public int MaxCursorsPerProgram { get; set; }
    public double CursorReuseRatio { get; set; }
}

/// <summary>
/// Program execution metrics
/// </summary>
public class ProgramExecutionMetrics
{
    public TimeSpan ProgramCompilationTime { get; set; }
    public TimeSpan ProgramExecutionTime { get; set; }
    public TimeSpan ProgramOptimizationTime { get; set; }
    public int AverageProgramLength { get; set; }
    public int MaxProgramLength { get; set; }
    public double ProgramOptimizationEfficiency { get; set; }
}

/// <summary>
/// Memory management performance metrics
/// </summary>
public class MemoryManagementMetrics
{
    public MemorySpanUsageMetrics MemorySpanUsage { get; set; } = new();
    public ArrayPoolUsageMetrics ArrayPoolEffectiveness { get; set; } = new();
    public AllocationPatternMetrics AllocationPatterns { get; set; } = new();
    public GarbageCollectionImpactMetrics GarbageCollectionImpact { get; set; } = new();
}

/// <summary>
/// Memory<T>/Span<T> usage metrics
/// </summary>
public class MemorySpanUsageMetrics
{
    public TimeSpan MemoryAllocationTime { get; set; }
    public TimeSpan SpanOperationTime { get; set; }
    public long MemoryAllocationOverhead { get; set; }
    public double MemoryUtilization { get; set; }
    public int AverageMemoryBlockSize { get; set; }
    public int MaxMemoryBlockSize { get; set; }
}

/// <summary>
/// ArrayPool usage metrics
/// </summary>
public class ArrayPoolUsageMetrics
{
    public TimeSpan ArrayPoolRentTime { get; set; }
    public TimeSpan ArrayPoolReturnTime { get; set; }
    public double ArrayPoolHitRatio { get; set; }
    public double ArrayPoolUtilization { get; set; }
    public int AverageRentedArraySize { get; set; }
    public int MaxRentedArraySize { get; set; }
    public long TotalMemoryReused { get; set; }
}

/// <summary>
/// Memory allocation pattern metrics
/// </summary>
public class AllocationPatternMetrics
{
    public Dictionary<string, long> AllocationCounts { get; set; } = new();
    public Dictionary<string, long> AllocationSizes { get; set; } = new();
    public TimeSpan PeakAllocationTime { get; set; }
    public TimeSpan AverageAllocationTime { get; set; }
    public long PeakMemoryUsage { get; set; }
    public long AverageMemoryUsage { get; set; }
    public double MemoryFragmentation { get; set; }
}

/// <summary>
/// Garbage collection impact metrics
/// </summary>
public class GarbageCollectionImpactMetrics
{
    public TimeSpan TotalGCTime { get; set; }
    public int Gen0Collections { get; set; }
    public int Gen1Collections { get; set; }
    public int Gen2Collections { get; set; }
    public TimeSpan MaxGCPause { get; set; }
    public TimeSpan AverageGCPause { get; set; }
    public double GCPressureIndex { get; set; }
}

/// <summary>
/// Query optimization performance metrics
/// </summary>
public class QueryOptimizationMetrics
{
    public QueryPlanExecutionMetrics QueryPlanExecution { get; set; } = new();
    public ParserPerformanceMetrics ParserPerformance { get; set; } = new();
    public PreparedStatementCachingMetrics PreparedStatementCaching { get; set; } = new();
}

/// <summary>
/// Query plan execution metrics
/// </summary>
public class QueryPlanExecutionMetrics
{
    public TimeSpan QueryPlanGenerationTime { get; set; }
    public TimeSpan QueryPlanExecutionTime { get; set; }
    public TimeSpan QueryOptimizationTime { get; set; }
    public int AverageQueryPlanSteps { get; set; }
    public double QueryPlanOptimizationEfficiency { get; set; }
    public Dictionary<string, TimeSpan> QueryTypeTimes { get; set; } = new();
}

/// <summary>
/// Parser performance metrics
/// </summary>
public class ParserPerformanceMetrics
{
    public TimeSpan ParseTime { get; set; }
    public TimeSpan CompilationTime { get; set; }
    public TimeSpan ValidationTime { get; set; }
    public int AverageParseTreeSize { get; set; }
    public double ParserEfficiency { get; set; }
    public Dictionary<string, TimeSpan> StatementTypeTimes { get; set; } = new();
}

/// <summary>
/// Prepared statement caching metrics
/// </summary>
public class PreparedStatementCachingMetrics
{
    public TimeSpan PreparedStatementCreationTime { get; set; }
    public TimeSpan CacheHitTime { get; set; }
    public TimeSpan CacheMissTime { get; set; }
    public double CacheHitRatio { get; set; }
    public int MaxCachedStatements { get; set; }
    public long CacheMemoryUsage { get; set; }
    public double CacheEfficiency { get; set; }
}

/// <summary>
/// Performance analysis report
/// </summary>
public class PerformanceAnalysisReport
{
    public AnalysisConfiguration Configuration { get; set; } = new();
    public DateTime StartedAt { get; set; }
    public DateTime CompletedAt { get; set; }
    public PerformanceBaseline? Baseline { get; set; }
    public List<PerformanceRegression> Regressions { get; set; } = new();
    public List<PerformanceBottleneck> Bottlenecks { get; set; } = new();
    public List<OptimizationOpportunity> OptimizationOpportunities { get; set; } = new();
    public MemoryUsageAnalysis MemoryAnalysis { get; set; } = new();
    public ScalabilityAnalysis ScalabilityAnalysis { get; set; } = new();
}

/// <summary>
/// Performance regression detection
/// </summary>
public class PerformanceRegression
{
    public string Component { get; set; } = string.Empty;
    public string Metric { get; set; } = string.Empty;
    public double RegressionPercent { get; set; }
    public PerformanceMetric BaselineValue { get; set; } = new();
    public PerformanceMetric CurrentValue { get; set; } = new();
    public Severity Severity { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<string> Recommendations { get; set; } = new();
}

/// <summary>
/// Performance bottleneck identification
/// </summary>
public class PerformanceBottleneck
{
    public string Component { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public double ImpactPercent { get; set; }
    public TimeSpan BottleneckTime { get; set; }
    public Severity Severity { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<string> OptimizationSuggestions { get; set; } = new();
}

/// <summary>
/// Optimization opportunity identification
/// </summary>
public class OptimizationOpportunity
{
    public string Component { get; set; } = string.Empty;
    public string Optimization { get; set; } = string.Empty;
    public double ExpectedImprovementPercent { get; set; }
    public Priority Priority { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<string> ImplementationSteps { get; set; } = new();
    public TimeSpan EstimatedImplementationTime { get; set; }
}

/// <summary>
/// Memory usage analysis
/// </summary>
public class MemoryUsageAnalysis
{
    public long TotalMemoryAllocated { get; set; }
    public long PeakMemoryUsage { get; set; }
    public long AverageMemoryUsage { get; set; }
    public double MemoryEfficiency { get; set; }
    public Dictionary<string, long> ComponentMemoryUsage { get; set; } = new();
    public List<MemoryLeak> MemoryLeaks { get; set; } = new();
    public List<MemoryOptimization> MemoryOptimizations { get; set; } = new();
}

/// <summary>
/// Scalability analysis
/// </summary>
public class ScalabilityAnalysis
{
    public Dictionary<int, ScalabilityMetric> LoadMetrics { get; set; } = new();
    public double LinearScalingFactor { get; set; }
    public int MaximumConcurrentUsers { get; set; }
    public TimeSpan DegradationThreshold { get; set; }
    public List<ScalabilityBottleneck> Bottlenecks { get; set; } = new();
    public List<ScalabilityRecommendation> Recommendations { get; set; } = new();
}

/// <summary>
/// Environment information
/// </summary>
public class EnvironmentInfo
{
    public string OSVersion { get; set; } = string.Empty;
    public int ProcessorCount { get; set; }
    public long WorkingSet { get; set; }
    public bool Is64BitProcess { get; set; }
    public string RuntimeVersion { get; set; } = string.Empty;
    public string MachineName { get; set; } = string.Empty;
}

/// <summary>
/// Generic performance metric
/// </summary>
public class PerformanceMetric
{
    public string Name { get; set; } = string.Empty;
    public object Value { get; set; } = new();
    public string Unit { get; set; } = string.Empty;
    public DateTime MeasuredAt { get; set; }
}

/// <summary>
/// Severity levels
/// </summary>
public enum Severity
{
    Low,
    Medium,
    High,
    Critical
}

/// <summary>
/// Priority levels
/// </summary>
public enum Priority
{
    Low,
    Medium,
    High,
    Critical
}

// Supporting classes for detailed analysis
public class MemoryLeak
{
    public string Component { get; set; } = string.Empty;
    public long LeakedBytes { get; set; }
    public Severity Severity { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class MemoryOptimization
{
    public string Component { get; set; } = string.Empty;
    public string Optimization { get; set; } = string.Empty;
    public long EstimatedSavingsBytes { get; set; }
    public Priority Priority { get; set; }
}

public class ScalabilityMetric
{
    public int ConcurrencyLevel { get; set; }
    public TimeSpan ResponseTime { get; set; }
    public double Throughput { get; set; }
    public double CpuUtilization { get; set; }
    public long MemoryUsage { get; set; }
}

public class ScalabilityBottleneck
{
    public string Component { get; set; } = string.Empty;
    public int OccursAtConcurrency { get; set; }
    public string Description { get; set; } = string.Empty;
    public Severity Severity { get; set; }
}

public class ScalabilityRecommendation
{
    public string Recommendation { get; set; } = string.Empty;
    public string Component { get; set; } = string.Empty;
    public Priority Priority { get; set; }
    public string Description { get; set; } = string.Empty;
}