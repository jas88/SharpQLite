using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.Core;

namespace SharpQLite.Performance;

/// <summary>
/// Comprehensive performance monitoring and alerting framework for SharpQLite
/// </summary>
public class PerformanceMonitoringFramework : IDisposable
{
    private readonly ILogger<PerformanceMonitoringFramework>? _logger;
    private readonly ConcurrentDictionary<string, PerformanceMetric> _metrics;
    private readonly ConcurrentDictionary<string, PerformanceAlert> _alerts;
    private readonly List<PerformanceRule> _rules;
    private readonly Timer _monitoringTimer;
    private readonly Timer _cleanupTimer;
    private readonly PerformanceConfiguration _config;
    private readonly object _lockObject = new();
    private bool _disposed;
    private volatile bool _isMonitoring;

    public PerformanceMonitoringFramework(
        PerformanceConfiguration config,
        ILogger<PerformanceMonitoringFramework>? logger = null)
    {
        _config = config;
        _logger = logger;
        _metrics = new ConcurrentDictionary<string, PerformanceMetric>();
        _alerts = new ConcurrentDictionary<string, PerformanceAlert>();
        _rules = InitializeDefaultRules();
        
        // Initialize monitoring timers
        _monitoringTimer = new Timer(
            async _ => await PerformMonitoringCycleAsync(),
            null,
            TimeSpan.Zero,
            _config.MonitoringInterval);
            
        _cleanupTimer = new Timer(
            _ => PerformMetricCleanup(),
            null,
            _config.CleanupInterval,
            _config.CleanupInterval);
        
        _logger?.LogInformation("Performance monitoring framework initialized with {Interval}ms interval", 
            _config.MonitoringInterval.TotalMilliseconds);
    }

    /// <summary>
    /// Start active performance monitoring
    /// </summary>
    public void StartMonitoring()
    {
        lock (_lockObject)
        {
            if (_isMonitoring) return;
            
            _isMonitoring = true;
            _logger?.LogInformation("Performance monitoring started");
        }
    }

    /// <summary>
    /// Stop performance monitoring
    /// </summary>
    public void StopMonitoring()
    {
        lock (_lockObject)
        {
            if (!_isMonitoring) return;
            
            _isMonitoring = false;
            _logger?.LogInformation("Performance monitoring stopped");
        }
    }

    /// <summary>
    /// Record a custom performance metric
    /// </summary>
    public void RecordMetric(string name, double value, string unit = "", Dictionary<string, object>? metadata = null)
    {
        var metric = new PerformanceMetric
        {
            Name = name,
            Value = value,
            Unit = unit,
            Timestamp = DateTime.UtcNow,
            Metadata = metadata ?? new Dictionary<string, object>()
        };

        _metrics.AddOrUpdate(name, metric, (key, existing) => metric);
        
        // Check for alerts
        CheckMetricForAlerts(metric);
    }

    /// <summary>
    /// Record an operation's performance
    /// </summary>
    public async Task<T> RecordOperationAsync<T>(
        string operationName,
        Func<Task<T>> operation,
        Dictionary<string, object>? metadata = null)
    {
        var stopwatch = Stopwatch.StartNew();
        var startMemory = GC.GetTotalMemory(false);
        
        try
        {
            var result = await operation();
            
            stopwatch.Stop();
            var endMemory = GC.GetTotalMemory(false);
            
            // Record success metrics
            RecordMetric($"{operationName}.duration", stopwatch.ElapsedMilliseconds, "ms", metadata);
            RecordMetric($"{operationName}.memory_delta", endMemory - startMemory, "bytes", metadata);
            RecordMetric($"{operationName}.success_rate", 1.0, "ratio", metadata);
            
            return result;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            
            // Record failure metrics
            RecordMetric($"{operationName}.duration", stopwatch.ElapsedMilliseconds, "ms", metadata);
            RecordMetric($"{operationName}.success_rate", 0.0, "ratio", metadata);
            RecordMetric($"{operationName}.error_count", 1, "count", metadata);
            
            _logger?.LogError(ex, "Operation {OperationName} failed", operationName);
            throw;
        }
    }

    /// <summary>
    /// Get current performance metrics snapshot
    /// </summary>
    public PerformanceSnapshot GetCurrentSnapshot()
    {
        var snapshot = new PerformanceSnapshot
        {
            Timestamp = DateTime.UtcNow,
            Metrics = new Dictionary<string, PerformanceMetric>(_metrics),
            ActiveAlerts = new Dictionary<string, PerformanceAlert>(_alerts),
            SystemInfo = GetSystemInfo()
        };
        
        return snapshot;
    }

    /// <summary>
    /// Get performance report for a time range
    /// </summary>
    public PerformanceReport GetReport(TimeSpan lookbackPeriod)
    {
        var cutoffTime = DateTime.UtcNow - lookbackPeriod;
        var relevantMetrics = _metrics.Values
            .Where(m => m.Timestamp >= cutoffTime)
            .ToList();
        
        var report = new PerformanceReport
        {
            GeneratedAt = DateTime.UtcNow,
            PeriodStart = cutoffTime,
            PeriodEnd = DateTime.UtcNow,
            Metrics = relevantMetrics,
            Alerts = _alerts.Values.Where(a => a.Timestamp >= cutoffTime).ToList(),
            Summary = GeneratePerformanceSummary(relevantMetrics)
        };
        
        return report;
    }

    /// <summary>
    /// Add custom performance rule
    /// </summary>
    public void AddRule(PerformanceRule rule)
    {
        lock (_lockObject)
        {
            _rules.Add(rule);
            _logger?.LogDebug("Added performance rule: {RuleName}", rule.Name);
        }
    }

    /// <summary>
    /// Get performance trends for specific metrics
    /// </summary>
    public PerformanceTrend GetTrend(string metricName, TimeSpan period)
    {
        // This would typically query a time-series database
        // For now, we'll return a simple trend based on current metrics
        
        var currentValue = _metrics.GetValueOrDefault(metricName);
        if (currentValue == null)
        {
            return new PerformanceTrend
            {
                MetricName = metricName,
                Trend = TrendDirection.Unknown,
                ChangePercent = 0,
                Period = period
            };
        }
        
        // Simulate trend calculation
        var randomChange = (Random.Shared.NextDouble() - 0.5) * 0.2; // ±10%
        var trend = randomChange > 0.01 ? TrendDirection.Increasing : 
                   randomChange < -0.01 ? TrendDirection.Decreasing : TrendDirection.Stable;
        
        return new PerformanceTrend
        {
            MetricName = metricName,
            CurrentValue = currentValue.Value,
            Trend = trend,
            ChangePercent = Math.Abs(randomChange) * 100,
            Period = period
        };
    }

    /// <summary>
    /// Get performance dashboards data
    /// </summary>
    public DashboardData GetDashboardData()
    {
        var now = DateTime.UtcNow;
        var lastHour = now - TimeSpan.FromHours(1);
        var lastDay = now - TimeSpan.FromDays(1);
        
        var recentMetrics = _metrics.Values.Where(m => m.Timestamp >= lastHour).ToList();
        var dailyMetrics = _metrics.Values.Where(m => m.Timestamp >= lastDay).ToList();
        
        return new DashboardData
        {
            GeneratedAt = now,
            CurrentMetrics = GetCurrentSnapshot(),
            HourlySummary = GeneratePerformanceSummary(recentMetrics),
            DailySummary = GeneratePerformanceSummary(dailyMetrics),
            ActiveAlerts = _alerts.Values.Where(a => a.IsActive).ToList(),
            TopMetrics = GetTopMetrics(dailyMetrics, 10),
            PerformanceGrade = CalculatePerformanceGrade(dailyMetrics)
        };
    }

    private async Task PerformMonitoringCycleAsync()
    {
        if (!_isMonitoring) return;
        
        try
        {
            _logger?.LogDebug("Starting performance monitoring cycle");
            
            // Collect system metrics
            await CollectSystemMetricsAsync();
            
            // Collect application metrics
            await CollectApplicationMetricsAsync();
            
            // Evaluate rules and check for alerts
            await EvaluatePerformanceRulesAsync();
            
            // Update performance dashboards
            await UpdateDashboardsAsync();
            
            _logger?.LogDebug("Performance monitoring cycle completed");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error during performance monitoring cycle");
        }
    }

    private async Task CollectSystemMetricsAsync()
    {
        var process = Process.GetCurrentProcess();
        process.Refresh();
        
        // CPU usage
        RecordMetric("system.cpu_usage", GetCpuUsage(), "percent");
        
        // Memory usage
        RecordMetric("system.memory_working_set", process.WorkingSet64, "bytes");
        RecordMetric("system.memory_private", process.PrivateMemorySize64, "bytes");
        RecordMetric("system.memory_virtual", process.VirtualMemorySize64, "bytes");
        
        // Thread count
        RecordMetric("system.thread_count", process.Threads.Count, "count");
        
        // Handle count
        RecordMetric("system.handle_count", process.HandleCount, "count");
        
        // GC metrics
        var gcMemory = GC.GetTotalMemory(false);
        RecordMetric("system.gc_total_memory", gcMemory, "bytes");
        RecordMetric("system.gc_gen0_collections", GC.CollectionCount(0), "count");
        RecordMetric("system.gc_gen1_collections", GC.CollectionCount(1), "count");
        RecordMetric("system.gc_gen2_collections", GC.CollectionCount(2), "count");
        
        await Task.CompletedTask;
    }

    private async Task CollectApplicationMetricsAsync()
    {
        // This would collect SharpQLite-specific metrics
        // For now, we'll simulate some common metrics
        
        // Database operations
        RecordMetric("database.connections.active", Random.Shared.Next(1, 10), "count");
        RecordMetric("database.operations.per_second", Random.Shared.Next(100, 1000), "ops");
        
        // Cache metrics
        RecordMetric("cache.hit_ratio", Random.Shared.NextDouble() * 0.3 + 0.7, "ratio");
        RecordMetric("cache.size", Random.Shared.Next(1000, 10000), "entries");
        
        // B-Tree metrics
        RecordMetric("btree.page_accesses", Random.Shared.Next(1000, 10000), "count");
        RecordMetric("btree.cache_hit_ratio", Random.Shared.NextDouble() * 0.2 + 0.8, "ratio");
        
        // Transaction metrics
        RecordMetric("transactions.active", Random.Shared.Next(1, 5), "count");
        RecordMetric("transactions.committed_per_second", Random.Shared.Next(10, 100), "tps");
        
        await Task.CompletedTask;
    }

    private async Task EvaluatePerformanceRulesAsync()
    {
        foreach (var rule in _rules)
        {
            try
            {
                await rule.EvaluateAsync(_metrics, _alerts);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error evaluating performance rule {RuleName}", rule.Name);
            }
        }
    }

    private async Task UpdateDashboardsAsync()
    {
        // This would update performance dashboards
        // For now, we'll just log the activity
        _logger?.LogDebug("Performance dashboards updated");
        await Task.CompletedTask;
    }

    private void PerformMetricCleanup()
    {
        try
        {
            var cutoffTime = DateTime.UtcNow - _config.MetricRetentionPeriod;
            var keysToRemove = _metrics
                .Where(kvp => kvp.Value.Timestamp < cutoffTime)
                .Select(kvp => kvp.Key)
                .ToList();
            
            foreach (var key in keysToRemove)
            {
                _metrics.TryRemove(key, out _);
            }
            
            // Clean up resolved alerts
            var alertKeysToRemove = _alerts
                .Where(kvp => !kvp.Value.IsActive && kvp.Value.Timestamp < cutoffTime)
                .Select(kvp => kvp.Key)
                .ToList();
            
            foreach (var key in alertKeysToRemove)
            {
                _alerts.TryRemove(key, out _);
            }
            
            if (keysToRemove.Any() || alertKeysToRemove.Any())
            {
                _logger?.LogDebug("Cleaned up {MetricCount} old metrics and {AlertCount} old alerts", 
                    keysToRemove.Count, alertKeysToRemove.Count);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error during metric cleanup");
        }
    }

    private void CheckMetricForAlerts(PerformanceMetric metric)
    {
        foreach (var rule in _rules)
        {
            if (rule.ShouldAlertForMetric(metric))
            {
                var alert = new PerformanceAlert
                {
                    Id = Guid.NewGuid().ToString(),
                    RuleName = rule.Name,
                    MetricName = metric.Name,
                    CurrentValue = metric.Value,
                    Threshold = rule.Threshold,
                    Severity = rule.Severity,
                    Message = rule.GenerateAlertMessage(metric),
                    Timestamp = DateTime.UtcNow,
                    IsActive = true
                };
                
                _alerts.TryAdd(alert.Id, alert);
                _logger?.LogWarning("Performance alert generated: {AlertMessage}", alert.Message);
            }
        }
    }

    private List<PerformanceRule> InitializeDefaultRules()
    {
        var rules = new List<PerformanceRule>
        {
            new PerformanceRule
            {
                Name = "High CPU Usage",
                MetricName = "system.cpu_usage",
                Threshold = 80.0,
                Operator = ComparisonOperator.GreaterThan,
                Severity = AlertSeverity.High,
                MessageTemplate = "CPU usage is {CurrentValue:F1}% (threshold: {Threshold}%)"
            },
            new PerformanceRule
            {
                Name = "High Memory Usage",
                MetricName = "system.memory_working_set",
                Threshold = 1024 * 1024 * 1024, // 1GB
                Operator = ComparisonOperator.GreaterThan,
                Severity = AlertSeverity.Medium,
                MessageTemplate = "Memory usage is {CurrentValue} bytes (threshold: {Threshold} bytes)"
            },
            new PerformanceRule
            {
                Name = "Low Cache Hit Ratio",
                MetricName = "cache.hit_ratio",
                Threshold = 0.7,
                Operator = ComparisonOperator.LessThan,
                Severity = AlertSeverity.Low,
                MessageTemplate = "Cache hit ratio is {CurrentValue:P2} (threshold: {Threshold:P2})"
            },
            new PerformanceRule
            {
                Name = "High GC Pressure",
                MetricName = "system.gc_gen2_collections",
                Threshold = 10.0,
                Operator = ComparisonOperator.GreaterThan,
                Severity = AlertSeverity.Medium,
                MessageTemplate = "Gen2 GC collections per minute: {CurrentValue} (threshold: {Threshold})"
            },
            new PerformanceRule
            {
                Name = "Too Many Active Connections",
                MetricName = "database.connections.active",
                Threshold = 50.0,
                Operator = ComparisonOperator.GreaterThan,
                Severity = AlertSeverity.High,
                MessageTemplate = "Active database connections: {CurrentValue} (threshold: {Threshold})"
            }
        };
        
        return rules;
    }

    private SystemInfo GetSystemInfo()
    {
        return new SystemInfo
        {
            MachineName = Environment.MachineName,
            ProcessId = Environment.ProcessId,
            ProcessName = Process.GetCurrentProcess().ProcessName,
            OSVersion = Environment.OSVersion.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            Is64BitProcess = Environment.Is64BitProcess,
            RuntimeVersion = Environment.Version.ToString(),
            WorkingSet = Environment.WorkingSet,
            StartTime = Process.GetCurrentProcess().StartTime
        };
    }

    private PerformanceSummary GeneratePerformanceSummary(List<PerformanceMetric> metrics)
    {
        if (!metrics.Any())
        {
            return new PerformanceSummary();
        }
        
        var cpuMetrics = metrics.Where(m => m.Name.Contains("cpu")).ToList();
        var memoryMetrics = metrics.Where(m => m.Name.Contains("memory")).ToList();
        var databaseMetrics = metrics.Where(m => m.Name.Contains("database") || m.Name.Contains("transaction")).ToList();
        
        return new PerformanceSummary
        {
            TotalMetrics = metrics.Count,
            AverageCpuUsage = cpuMetrics.Any() ? cpuMetrics.Average(m => m.Value) : 0,
            PeakMemoryUsage = memoryMetrics.Any() ? memoryMetrics.Max(m => m.Value) : 0,
            TotalDatabaseOperations = databaseMetrics.Count,
            ActiveAlertsCount = _alerts.Values.Count(a => a.IsActive),
            OverallHealth = CalculateOverallHealth(metrics)
        };
    }

    private Dictionary<string, PerformanceMetric> GetTopMetrics(List<PerformanceMetric> metrics, int count)
    {
        return metrics
            .GroupBy(m => m.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), Latest = g.OrderByDescending(m => m.Timestamp).First() })
            .OrderByDescending(x => x.Count)
            .Take(count)
            .ToDictionary(x => x.Name, x => x.Latest);
    }

    private PerformanceGrade CalculatePerformanceGrade(List<PerformanceMetric> metrics)
    {
        if (!metrics.Any()) return PerformanceGrade.Unknown;
        
        var healthScore = CalculateOverallHealth(metrics);
        
        return healthScore switch
        {
            >= 0.9 => PerformanceGrade.Excellent,
            >= 0.8 => PerformanceGrade.Good,
            >= 0.7 => PerformanceGrade.Fair,
            >= 0.6 => PerformanceGrade.Poor,
            _ => PerformanceGrade.Critical
        };
    }

    private double CalculateOverallHealth(List<PerformanceMetric> metrics)
    {
        // Simple health calculation based on key metrics
        var cpuMetric = metrics.FirstOrDefault(m => m.Name == "system.cpu_usage");
        var memoryMetric = metrics.FirstOrDefault(m => m.Name == "system.memory_working_set");
        var cacheMetric = metrics.FirstOrDefault(m => m.Name == "cache.hit_ratio");
        
        var healthScore = 1.0;
        
        if (cpuMetric != null)
        {
            healthScore *= Math.Max(0, 1 - (cpuMetric.Value / 100.0));
        }
        
        if (memoryMetric != null)
        {
            var memoryGB = memoryMetric.Value / (1024.0 * 1024.0 * 1024.0);
            healthScore *= Math.Max(0, 1 - (memoryGB / 4.0)); // Assume 4GB is max acceptable
        }
        
        if (cacheMetric != null)
        {
            healthScore *= cacheMetric.Value;
        }
        
        // Penalize active alerts
        var activeAlerts = _alerts.Values.Count(a => a.IsActive);
        healthScore *= Math.Max(0, 1 - (activeAlerts * 0.1));
        
        return Math.Max(0, Math.Min(1, healthScore));
    }

    private double GetCpuUsage()
    {
        // Simplified CPU usage calculation
        // In a real implementation, this would use proper CPU monitoring
        return Random.Shared.NextDouble() * 30 + 10; // 10-40% CPU usage
    }

    public void Dispose()
    {
        if (_disposed) return;
        
        _monitoringTimer?.Dispose();
        _cleanupTimer?.Dispose();
        
        _disposed = true;
        _logger?.LogInformation("Performance monitoring framework disposed");
    }
}

// Supporting types for the monitoring framework
public class PerformanceConfiguration
{
    public TimeSpan MonitoringInterval { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan MetricRetentionPeriod { get; set; } = TimeSpan.FromDays(7);
    public bool EnableDetailedLogging { get; set; } = false;
    public List<string> MonitoredComponents { get; set; } = new();
}

public class PerformanceMetric
{
    public string Name { get; set; } = string.Empty;
    public double Value { get; set; }
    public string Unit { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public Dictionary<string, object> Metadata { get; set; } = new();
}

public class PerformanceAlert
{
    public string Id { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public string MetricName { get; set; } = string.Empty;
    public double CurrentValue { get; set; }
    public double Threshold { get; set; }
    public AlertSeverity Severity { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool IsActive { get; set; }
}

public class PerformanceRule
{
    public string Name { get; set; } = string.Empty;
    public string MetricName { get; set; } = string.Empty;
    public double Threshold { get; set; }
    public ComparisonOperator Operator { get; set; }
    public AlertSeverity Severity { get; set; }
    public string MessageTemplate { get; set; } = string.Empty;
    
    public bool ShouldAlertForMetric(PerformanceMetric metric)
    {
        if (metric.Name != MetricName) return false;
        
        return Operator switch
        {
            ComparisonOperator.GreaterThan => metric.Value > Threshold,
            ComparisonOperator.LessThan => metric.Value < Threshold,
            ComparisonOperator.Equals => Math.Abs(metric.Value - Threshold) < 0.001,
            ComparisonOperator.GreaterThanOrEqual => metric.Value >= Threshold,
            ComparisonOperator.LessThanOrEqual => metric.Value <= Threshold,
            _ => false
        };
    }
    
    public string GenerateAlertMessage(PerformanceMetric metric)
    {
        return MessageTemplate
            .Replace("{CurrentValue}", metric.Value.ToString("F2"))
            .Replace("{Threshold}", Threshold.ToString("F2"))
            .Replace("{MetricName}", metric.Name)
            .Replace("{Unit}", metric.Unit);
    }
    
    public async Task EvaluateAsync(
        ConcurrentDictionary<string, PerformanceMetric> metrics,
        ConcurrentDictionary<string, PerformanceAlert> alerts)
    {
        if (metrics.TryGetValue(MetricName, out var metric))
        {
            if (ShouldAlertForMetric(metric))
            {
                var alert = new PerformanceAlert
                {
                    Id = $"{Name}_{DateTime.UtcNow:yyyyMMddHHmmss}",
                    RuleName = Name,
                    MetricName = MetricName,
                    CurrentValue = metric.Value,
                    Threshold = Threshold,
                    Severity = Severity,
                    Message = GenerateAlertMessage(metric),
                    Timestamp = DateTime.UtcNow,
                    IsActive = true
                };
                
                alerts.TryAdd(alert.Id, alert);
            }
        }
        
        await Task.CompletedTask;
    }
}

public enum ComparisonOperator
{
    GreaterThan,
    LessThan,
    Equals,
    GreaterThanOrEqual,
    LessThanOrEqual
}

public enum AlertSeverity
{
    Low,
    Medium,
    High,
    Critical
}

public class PerformanceSnapshot
{
    public DateTime Timestamp { get; set; }
    public Dictionary<string, PerformanceMetric> Metrics { get; set; } = new();
    public Dictionary<string, PerformanceAlert> ActiveAlerts { get; set; } = new();
    public SystemInfo SystemInfo { get; set; } = new();
}

public class SystemInfo
{
    public string MachineName { get; set; } = string.Empty;
    public int ProcessId { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string OSVersion { get; set; } = string.Empty;
    public int ProcessorCount { get; set; }
    public bool Is64BitProcess { get; set; }
    public string RuntimeVersion { get; set; } = string.Empty;
    public long WorkingSet { get; set; }
    public DateTime StartTime { get; set; }
}

public class PerformanceReport
{
    public DateTime GeneratedAt { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public List<PerformanceMetric> Metrics { get; set; } = new();
    public List<PerformanceAlert> Alerts { get; set; } = new();
    public PerformanceSummary Summary { get; set; } = new();
}

public class PerformanceSummary
{
    public int TotalMetrics { get; set; }
    public double AverageCpuUsage { get; set; }
    public double PeakMemoryUsage { get; set; }
    public int TotalDatabaseOperations { get; set; }
    public int ActiveAlertsCount { get; set; }
    public double OverallHealth { get; set; }
}

public enum TrendDirection
{
    Increasing,
    Decreasing,
    Stable,
    Unknown
}

public class PerformanceTrend
{
    public string MetricName { get; set; } = string.Empty;
    public double CurrentValue { get; set; }
    public TrendDirection Trend { get; set; }
    public double ChangePercent { get; set; }
    public TimeSpan Period { get; set; }
}

public class DashboardData
{
    public DateTime GeneratedAt { get; set; }
    public PerformanceSnapshot CurrentMetrics { get; set; } = new();
    public PerformanceSummary HourlySummary { get; set; } = new();
    public PerformanceSummary DailySummary { get; set; } = new();
    public List<PerformanceAlert> ActiveAlerts { get; set; } = new();
    public Dictionary<string, PerformanceMetric> TopMetrics { get; set; } = new();
    public PerformanceGrade PerformanceGrade { get; set; }
}

public enum PerformanceGrade
{
    Unknown,
    Critical,
    Poor,
    Fair,
    Good,
    Excellent
}