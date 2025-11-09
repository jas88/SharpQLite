using System;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Configuration options for the query optimizer.
    /// Controls how queries are planned and executed for optimal performance.
    /// </summary>
    public sealed class QueryOptimizerOptions
    {
        /// <summary>
        /// Gets or sets whether to enable index usage
        /// </summary>
        public bool EnableIndexUsage { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable query plan caching
        /// </summary>
        public bool EnablePlanCaching { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable join reordering
        /// </summary>
        public bool EnableJoinReordering { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable predicate pushdown
        /// </summary>
        public bool EnablePredicatePushdown { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable subquery flattening
        /// </summary>
        public bool EnableSubqueryFlattening { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable view merging
        /// </summary>
        public bool EnableViewMerging { get; set; } = true;

        /// <summary>
        /// Gets or sets the maximum number of plans to consider
        /// </summary>
        public int MaxPlansToConsider { get; set; } = 100;

        /// <summary>
        /// Gets or sets the cost threshold for using temporary B-trees
        /// </summary>
        public double TemporaryBTreeCostThreshold { get; set; } = 1000.0;

        /// <summary>
        /// Gets or sets the cost threshold for sorting operations
        /// </summary>
        public double SortCostThreshold { get; set; } = 500.0;

        /// <summary>
        /// Gets or sets whether to prefer covering indexes
        /// </summary>
        public bool PreferCoveringIndexes { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable automatic indexing
        /// </summary>
        public bool EnableAutoIndex { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable statistic-based optimization
        /// </summary>
        public bool EnableStatistics { get; set; } = true;

        /// <summary>
        /// Gets or sets the row count estimate for unknown tables
        /// </summary>
        public long DefaultRowCountEstimate { get; set; } = 1000;

        /// <summary>
        /// Gets or sets the page cache size hint for optimization
        /// </summary>
        public int PageCacheSizeHint { get; set; } = 2000;

        /// <summary>
        /// Gets or sets whether to enable parallel query execution
        /// </summary>
        public bool EnableParallelExecution { get; set; } = false;

        /// <summary>
        /// Gets or sets the minimum cost threshold for parallel execution
        /// </summary>
        public double ParallelExecutionCostThreshold { get; set; } = 10000.0;

        /// <summary>
        /// Gets or sets whether to enable query tracing
        /// </summary>
        public bool EnableQueryTracing { get; set; } = false;

        /// <summary>
        /// Gets or sets the optimization level
        /// </summary>
        public OptimizationLevel OptimizationLevel { get; set; } = OptimizationLevel.Balanced;

        /// <summary>
        /// Creates a default set of optimizer options
        /// </summary>
        public static QueryOptimizerOptions Default => new QueryOptimizerOptions();

        /// <summary>
        /// Creates a minimal set of optimizer options for faster compilation
        /// </summary>
        public static QueryOptimizerOptions Minimal => new QueryOptimizerOptions
        {
            EnableIndexUsage = true,
            EnablePlanCaching = false,
            EnableJoinReordering = false,
            EnablePredicatePushdown = false,
            EnableSubqueryFlattening = false,
            EnableViewMerging = false,
            MaxPlansToConsider = 10,
            PreferCoveringIndexes = false,
            EnableAutoIndex = false,
            EnableStatistics = false,
            OptimizationLevel = OptimizationLevel.Minimal
        };

        /// <summary>
        /// Creates an aggressive set of optimizer options for maximum performance
        /// </summary>
        public static QueryOptimizerOptions Aggressive => new QueryOptimizerOptions
        {
            EnableIndexUsage = true,
            EnablePlanCaching = true,
            EnableJoinReordering = true,
            EnablePredicatePushdown = true,
            EnableSubqueryFlattening = true,
            EnableViewMerging = true,
            MaxPlansToConsider = 1000,
            PreferCoveringIndexes = true,
            EnableAutoIndex = true,
            EnableStatistics = true,
            EnableParallelExecution = true,
            ParallelExecutionCostThreshold = 1000.0,
            OptimizationLevel = OptimizationLevel.Aggressive
        };

        /// <summary>
        /// Clones the current options
        /// </summary>
        /// <returns>A new copy of the options</returns>
        public QueryOptimizerOptions Clone()
        {
            return new QueryOptimizerOptions
            {
                EnableIndexUsage = EnableIndexUsage,
                EnablePlanCaching = EnablePlanCaching,
                EnableJoinReordering = EnableJoinReordering,
                EnablePredicatePushdown = EnablePredicatePushdown,
                EnableSubqueryFlattening = EnableSubqueryFlattening,
                EnableViewMerging = EnableViewMerging,
                MaxPlansToConsider = MaxPlansToConsider,
                TemporaryBTreeCostThreshold = TemporaryBTreeCostThreshold,
                SortCostThreshold = SortCostThreshold,
                PreferCoveringIndexes = PreferCoveringIndexes,
                EnableAutoIndex = EnableAutoIndex,
                EnableStatistics = EnableStatistics,
                DefaultRowCountEstimate = DefaultRowCountEstimate,
                PageCacheSizeHint = PageCacheSizeHint,
                EnableParallelExecution = EnableParallelExecution,
                ParallelExecutionCostThreshold = ParallelExecutionCostThreshold,
                EnableQueryTracing = EnableQueryTracing,
                OptimizationLevel = OptimizationLevel
            };
        }
    }

    /// <summary>
    /// Represents the optimization level for query planning
    /// </summary>
    public enum OptimizationLevel
    {
        /// <summary>
        /// Minimal optimization - fastest compilation, potentially slower execution
        /// </summary>
        Minimal = 0,

        /// <summary>
        /// Basic optimization - balance between compilation time and execution speed
        /// </summary>
        Basic = 1,

        /// <summary>
        /// Balanced optimization - good performance with reasonable compilation time
        /// </summary>
        Balanced = 2,

        /// <summary>
        /// Aggressive optimization - slowest compilation, fastest execution
        /// </summary>
        Aggressive = 3
    }
}