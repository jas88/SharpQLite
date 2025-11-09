using System.Linq;

namespace SharpQLite.CLI.Models;

/// <summary>
/// Configuration for database creation.
/// </summary>
public class DatabaseConfiguration
{
    public static readonly DatabaseConfiguration Default = new();
    public static readonly DatabaseConfiguration InMemory = new() { TempStore = true };

    public JournalMode JournalMode { get; set; } = JournalMode.Wal;
    public SynchronousMode SynchronousMode { get; set; } = SynchronousMode.Normal;
    public bool ForeignKeysEnabled { get; set; } = true;
    public int PageSize { get; set; } = 4096;
    public string Encoding { get; set; } = "UTF-8";
    public bool TempStore { get; set; } = false;
    public int CacheSize { get; set; } = 2000;
}

/// <summary>
/// Configuration for database connections.
/// </summary>
public class DatabaseConnectionConfig
{
    public bool ReadOnly { get; set; } = false;
    public bool CreateIfMissing { get; set; } = false;
    public ConnectionMode Mode { get; set; } = ConnectionMode.ReadWrite;
    public string? CacheName { get; set; }
    public int Timeout { get; set; } = 5000;
    public bool BusyTimeout { get; set; } = false;
    public string? VfsName { get; set; }
}

/// <summary>
/// Comprehensive database information.
/// </summary>
public class DatabaseInfo
{
    public string DatabasePath { get; set; } = string.Empty;
    public long SizeOnDisk { get; set; }
    public DateTime LastModified { get; set; }
    public int PageSize { get; set; }
    public int PageCount { get; set; }
    public string JournalMode { get; set; } = string.Empty;
    public string SynchronousMode { get; set; } = string.Empty;
    public string Encoding { get; set; } = string.Empty;
    public string SQLiteVersion { get; set; } = string.Empty;
    public DateTime ConnectionTime { get; set; }
    public List<TableInfo> Tables { get; set; } = new();
    public List<IndexInfo> Indexes { get; set; } = new();
}

/// <summary>
/// Table information.
/// </summary>
public class TableInfo
{
    public string Name { get; set; } = string.Empty;
    public string Sql { get; set; } = string.Empty;
    public long RowCount { get; set; }
    public List<ColumnInfo> Columns { get; set; } = new();
}

/// <summary>
/// Column information.
/// </summary>
public class ColumnInfo
{
    public string Name { get; set; } = string.Empty;
    public string DataType { get; set; } = string.Empty;
    public bool IsPrimaryKey { get; set; }
    public bool IsNullable { get; set; }
    public string DefaultValue { get; set; } = string.Empty;
}

/// <summary>
/// Index information.
/// </summary>
public class IndexInfo
{
    public string Name { get; set; } = string.Empty;
    public string TableName { get; set; } = string.Empty;
    public string Sql { get; set; } = string.Empty;
    public bool IsPrimaryKey { get; set; }
    public bool IsUnique { get; set; }
    public List<string> Columns { get; set; } = new();
    public long Size { get; set; }
}

/// <summary>
/// Result of database integrity check.
/// </summary>
public class IntegrityCheckResult
{
    public string DatabasePath { get; set; } = string.Empty;
    public CheckLevel CheckLevel { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public string? QuickCheckResult { get; set; }
    public string? FullCheckResult { get; set; }
    public ForensicAnalysisResult? ForensicDetails { get; set; }
    public List<ForeignKeyViolation> ForeignKeyViolations { get; set; } = new();
    public List<string> SchemaIssues { get; set; } = new();

    public bool HasErrors =>
        QuickCheckResult?.Contains("ok") != true &&
        FullCheckResult?.Contains("ok") != true &&
        (ForeignKeyViolations.Any() || SchemaIssues.Any());
}

/// <summary>
/// Foreign key violation information.
/// </summary>
public class ForeignKeyViolation
{
    public string Table { get; set; } = string.Empty;
    public long RowId { get; set; }
    public string Parent { get; set; } = string.Empty;
    public int ForeignKeyIndex { get; set; }
}

/// <summary>
/// Forensic analysis result.
/// </summary>
public class ForensicAnalysisResult
{
    public int PageCount { get; set; }
    public int PageSize { get; set; }
    public List<string> Issues { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public long DatabaseSize { get; set; }
    public int FreePages { get; set; }
    public int CorruptedPages { get; set; }
}

/// <summary>
/// Result of vacuum operation.
/// </summary>
public class VacuumResult
{
    public string SourceDatabase { get; set; } = string.Empty;
    public string? TargetDatabase { get; set; }
    public VacuumMode Mode { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public TimeSpan ExecutionTime { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public DatabaseStructure? BeforeAnalysis { get; set; }
    public DatabaseStructure? AfterAnalysis { get; set; }
    public long SpaceReclaimed { get; set; }
    public double SizeReductionPercentage { get; set; }
}

/// <summary>
/// Database structure information.
/// </summary>
public class DatabaseStructure
{
    public int PageCount { get; set; }
    public int PageSize { get; set; }
    public int TableCount { get; set; }
    public int IndexCount { get; set; }
    public long DatabaseSize { get; set; }
    public long FreeSpace { get; set; }
    public int UnusedPages { get; set; }
}

/// <summary>
/// Options for vacuum operations.
/// </summary>
public class VacuumOptions
{
    public bool AnalyzeBefore { get; set; }
    public bool AnalyzeAfter { get; set; }
    public bool Rebuild { get; set; }
    public int? PageSize { get; set; }
    public bool Compact { get; set; }
}

/// <summary>
/// Database analysis result.
/// </summary>
public class DatabaseAnalysis
{
    public string DatabasePath { get; set; } = string.Empty;
    public DateTime AnalysisTime { get; set; }
    public bool IsDetailed { get; set; }
    public List<TableStatistics> TableStatistics { get; set; } = new();
    public IndexAnalysis IndexAnalysis { get; set; } = new();
    public PageUsageAnalysis PageUsage { get; set; } = new();
    public FragmentationAnalysis Fragmentation { get; set; } = new();
    public List<OptimizationRecommendation> Recommendations { get; set; } = new();
}

/// <summary>
/// Table statistics.
/// </summary>
public class TableStatistics
{
    public string TableName { get; set; } = string.Empty;
    public long RowCount { get; set; }
    public long DataSize { get; set; }
    public long IndexSize { get; set; }
    public double AverageRowSize { get; set; }
    public int IndexCount { get; set; }
    public DateTime LastAnalyzed { get; set; }
}

/// <summary>
/// Index analysis result.
/// </summary>
public class IndexAnalysis
{
    public int TotalIndexes { get; set; }
    public int UnusedIndexes { get; set; }
    public List<IndexEfficiency> IndexEfficiencies { get; set; } = new();
    public double AverageIndexSelectivity { get; set; }
    public long TotalIndexSize { get; set; }
}

/// <summary>
/// Index efficiency information.
/// </summary>
public class IndexEfficiency
{
    public string IndexName { get; set; } = string.Empty;
    public string TableName { get; set; } = string.Empty;
    public double Selectivity { get; set; }
    public long UsageCount { get; set; }
    public long Size { get; set; }
    public bool IsEfficient { get; set; }
}

/// <summary>
/// Page usage analysis.
/// </summary>
public class PageUsageAnalysis
{
    public int TotalPages { get; set; }
    public int UsedPages { get; set; }
    public int FreePages { get; set; }
    public int OverflowPages { get; set; }
    public double UtilizationRate { get; set; }
    public int AveragePayloadSize { get; set; }
}

/// <summary>
/// Fragmentation analysis.
/// </summary>
public class FragmentationAnalysis
{
    public double Level { get; set; }
    public FragmentationType Type { get; set; }
    public int FragmentedPages { get; set; }
    public long WastedSpace { get; set; }
    public List<TableFragmentation> TableFragmentation { get; set; } = new();
}

/// <summary>
/// Table fragmentation information.
/// </summary>
public class TableFragmentation
{
    public string TableName { get; set; } = string.Empty;
    public double FragmentationLevel { get; set; }
    public int FragmentedPages { get; set; }
    public long WastedSpace { get; set; }
}

/// <summary>
/// Optimization recommendation.
/// </summary>
public class OptimizationRecommendation
{
    public RecommendationType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public RecommendationPriority Priority { get; set; }
    public string? TargetTable { get; set; }
    public string? TargetIndex { get; set; }
    public double EstimatedImprovement { get; set; }
}

/// <summary>
/// Database optimization result.
/// </summary>
public class OptimizationResult
{
    public string DatabasePath { get; set; } = string.Empty;
    public OptimizationLevel Level { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public List<string> OperationsPerformed { get; set; } = new();
    public long SpaceSaved { get; set; }
    public double PerformanceImprovement { get; set; }
}

/// <summary>
/// Options for optimization operations.
/// </summary>
public class OptimizationOptions
{
    public bool RebuildIndexes { get; set; }
    public bool UpdateStats { get; set; }
    public bool Defragment { get; set; }
    public bool Vacuum { get; set; }
    public bool AnalyzeBefore { get; set; }
    public bool AnalyzeAfter { get; set; }
    public bool Backup { get; set; }
}

/// <summary>
/// Backup operation result.
/// </summary>
public class BackupResult
{
    public string SourceDatabase { get; set; } = string.Empty;
    public string BackupFile { get; set; } = string.Empty;
    public BackupType Type { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public long BackupSize { get; set; }
    public double CompressionRatio { get; set; }
    public bool IsEncrypted { get; set; }
    public List<string> IncludedTables { get; set; } = new();
}

/// <summary>
/// Restore operation result.
/// </summary>
public class RestoreResult
{
    public string BackupFile { get; set; } = string.Empty;
    public string TargetDatabase { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public long RestoredSize { get; set; }
    public int RestoredTables { get; set; }
    public int RestoredIndexes { get; set; }
    public bool IntegrityVerified { get; set; }
}

/// <summary>
/// Backup information.
/// </summary>
public class BackupInfo
{
    public string FilePath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ModifiedAt { get; set; }
    public long FileSize { get; set; }
    public BackupType Type { get; set; }
    public BackupFormat Format { get; set; }
    public CompressionType Compression { get; set; }
    public bool IsEncrypted { get; set; }
    public string Version { get; set; } = string.Empty;
    public string SourceDatabase { get; set; } = string.Empty;
    public string SharpQLiteVersion { get; set; } = string.Empty;
    public int TableCount { get; set; }
    public int IndexCount { get; set; }
    public List<string> Tables { get; set; } = new();
    public Dictionary<string, string> Metadata { get; set; } = new();
}

/// <summary>
/// WAL checkpoint result.
/// </summary>
public class WalCheckpointResult
{
    public string DatabasePath { get; set; } = string.Empty;
    public CheckpointMode Mode { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    public int PagesCheckpointed { get; set; }
    public int PagesMoved { get; set; }
    public int PagesWal { get; set; }
    public int PagesCheckpointedBefore { get; set; }
    public int PagesCheckpointedAfter { get; set; }
}

/// <summary>
/// WAL information.
/// </summary>
public class WalInfo
{
    public string DatabasePath { get; set; } = string.Empty;
    public bool IsWalEnabled { get; set; }
    public string WalFilePath { get; set; } = string.Empty;
    public long WalFileSize { get; set; }
    public int WalPageCount { get; set; }
    public int WalCheckpointedPages { get; set; }
    public int WalFrameCount { get; set; }
    public DateTime LastCheckpoint { get; set; }
    public List<WalTransactionInfo> ActiveTransactions { get; set; } = new();
    public WalUsageStatistics UsageStatistics { get; set; } = new();
}

/// <summary>
/// WAL transaction information.
/// </summary>
public class WalTransactionInfo
{
    public int TransactionId { get; set; }
    public DateTime StartTime { get; set; }
    public TimeSpan Duration { get; set; }
    public int PagesModified { get; set; }
    public bool IsReadOnly { get; set; }
}

/// <summary>
/// WAL usage statistics.
/// </summary>
public class WalUsageStatistics
{
    public long TotalReads { get; set; }
    public long TotalWrites { get; set; }
    public long TotalCheckpoints { get; set; }
    public double AverageCheckpointInterval { get; set; }
    public double AverageWriteSize { get; set; }
    public int MaxConcurrentTransactions { get; set; }
    public DateTime StatisticsSince { get; set; }
}

// Enums
public enum FragmentationType
{
    Internal,
    External,
    Table,
    Index
}

public enum RecommendationType
{
    Vacuum,
    Reindex,
    Analyze,
    CreateIndex,
    DropIndex,
    RebuildTable,
    OptimizeQuery
}

public enum RecommendationPriority
{
    Low,
    Medium,
    High,
    Critical
}

public enum ConnectionState
{
    Closed,
    Open,
    Connecting,
    Executing,
    Fetching,
    Broken
}