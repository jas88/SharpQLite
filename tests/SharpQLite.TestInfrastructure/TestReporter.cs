using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestInfrastructure;

/// <summary>
/// Test reporting infrastructure for SharpQLite Phase 2 testing
/// Generates comprehensive test reports in multiple formats
/// </summary>
public class TestReporter
{
    private readonly ILogger<TestReporter> _logger;
    private readonly TestReportConfiguration _config;

    public TestReporter(ILogger<TestReporter> logger, TestReportConfiguration config)
    {
        _logger = logger;
        _config = config;
    }

    /// <summary>
    /// Generate comprehensive test report
    /// </summary>
    public async Task<TestReport> GenerateReportAsync(TestSuiteResult suiteResult)
    {
        _logger.LogInformation("Generating comprehensive test report");

        var report = new TestReport
        {
            GeneratedAt = DateTime.Now,
            SuiteResult = suiteResult,
            Summary = GenerateSummary(suiteResult),
            PerformanceAnalysis = GeneratePerformanceAnalysis(suiteResult),
            Recommendations = GenerateRecommendations(suiteResult)
        };

        // Generate reports in different formats
        if (_config.GenerateJsonReport)
        {
            await GenerateJsonReportAsync(report);
        }

        if (_config.GenerateHtmlReport)
        {
            await GenerateHtmlReportAsync(report);
        }

        if (_config.GenerateMarkdownReport)
        {
            await GenerateMarkdownReportAsync(report);
        }

        if (_config.GenerateXmlReport)
        {
            await GenerateXmlReportAsync(report);
        }

        if (_config.GenerateJunitReport)
        {
            await GenerateJunitReportAsync(report);
        }

        if (_config.GenerateCsvReport)
        {
            await GenerateCsvReportAsync(report);
        }

        _logger.LogInformation($"Test report generated successfully in {_config.OutputDirectory}");

        return report;
    }

    private TestSummary GenerateSummary(TestSuiteResult suiteResult)
    {
        return new TestSummary
        {
            OverallSuccess = suiteResult.Success,
            TotalDuration = suiteResult.Duration,
            TotalPhases = suiteResult.Phases.Count,
            SuccessfulPhases = suiteResult.Phases.Count(p => p.Success),
            FailedPhases = suiteResult.Phases.Count(p => !p.Success),
            TotalTests = suiteResult.TotalTests,
            PassedTests = suiteResult.TotalPassedTests,
            FailedTests = suiteResult.TotalFailedTests,
            SuccessRate = suiteResult.TotalTests > 0 ? (double)suiteResult.TotalPassedTests / suiteResult.TotalTests : 0,
            AveragePhaseDuration = suiteResult.Phases.Count > 0 ? 
                TimeSpan.FromTicks((long)suiteResult.Phases.Average(p => p.Duration.Ticks)) : TimeSpan.Zero,
            SlowestPhase = suiteResult.Phases.OrderByDescending(p => p.Duration).FirstOrDefault(),
            FastestPhase = suiteResult.Phases.OrderBy(p => p.Duration).FirstOrDefault(),
            EnvironmentInfo = GenerateEnvironmentInfo(suiteResult),
            TestConfiguration = GenerateTestConfigurationInfo()
        };
    }

    private PerformanceAnalysis GeneratePerformanceAnalysis(TestSuiteResult suiteResult)
    {
        var performanceData = suiteResult.Phases
            .SelectMany(p => p.TestResults)
            .Where(r => r.PerformanceMetrics != null)
            .ToList();

        return new PerformanceAnalysis
        {
            TotalTestsWithPerformanceData = performanceData.Count,
            AverageTestDuration = performanceData.Count > 0 ? 
                TimeSpan.FromTicks((long)performanceData.Average(r => r.Duration.Ticks)) : TimeSpan.Zero,
            SlowestTest = performanceData.OrderByDescending(r => r.Duration).FirstOrDefault(),
            FastestTest = performanceData.OrderBy(r => r.Duration).FirstOrDefault(),
            PerformanceMetrics = ExtractCommonMetrics(performanceData),
            PerformanceTrends = AnalyzePerformanceTrends(performanceData),
            MemoryUsageAnalysis = AnalyzeMemoryUsage(performanceData),
            ThroughputAnalysis = AnalyzeThroughput(performanceData)
        };
    }

    private List<TestRecommendation> GenerateRecommendations(TestSuiteResult suiteResult)
    {
        var recommendations = new List<TestRecommendation>();

        // Performance recommendations
        if (suiteResult.Duration > TimeSpan.FromMinutes(30))
        {
            recommendations.Add(new TestRecommendation
            {
                Category = "Performance",
                Priority = "High",
                Title = "Test suite execution time is high",
                Description = $"The test suite took {suiteResult.Duration.TotalMinutes:F1} minutes to complete. Consider optimizing test parallelization or reducing test data sizes.",
                Action = "Review test parallelization settings and test data generation"
            });
        }

        // Failed tests recommendations
        var failedPhases = suiteResult.Phases.Where(p => !p.Success).ToList();
        if (failedPhases.Count > 0)
        {
            recommendations.Add(new TestRecommendation
            {
                Category = "Reliability",
                Priority = "Critical",
                Title = "Failed test phases detected",
                Description = $"{failedPhases.Count} test phase(s) failed. Review error messages and fix underlying issues.",
                Action = "Fix failing tests before proceeding with release"
            });
        }

        // Slow test recommendations
        var slowTests = suiteResult.Phases
            .SelectMany(p => p.TestResults)
            .Where(r => r.Duration > TimeSpan.FromMinutes(5))
            .ToList();

        if (slowTests.Count > 0)
        {
            recommendations.Add(new TestRecommendation
            {
                Category = "Performance",
                Priority = "Medium",
                Title = "Slow tests detected",
                Description = $"{slowTests.Count} test(s) took more than 5 minutes to complete. Consider optimizing these tests.",
                Action = "Profile slow tests and optimize test implementations"
            });
        }

        // Memory usage recommendations
        var memoryMetrics = suiteResult.Phases
            .SelectMany(p => p.TestResults)
            .SelectMany(r => r.PerformanceMetrics?.Values ?? new object[] { })
            .Where(v => v.ToString()?.Contains("memory", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();

        if (memoryMetrics.Count > 0)
        {
            recommendations.Add(new TestRecommendation
            {
                Category = "Memory",
                Priority = "Low",
                Title = "Memory usage metrics available",
                Description = "Memory usage data was collected during testing. Review memory trends for optimization opportunities.",
                Action = "Analyze memory usage patterns and optimize memory-intensive operations"
            });
        }

        // CI-specific recommendations
        if (suiteResult.IsCIRun)
        {
            if (suiteResult.Duration > TimeSpan.FromMinutes(15))
            {
                recommendations.Add(new TestRecommendation
                {
                    Category = "CI/CD",
                    Priority = "Medium",
                    Title = "CI test suite duration optimization",
                    Description = $"CI test suite took {suiteResult.Duration.TotalMinutes:F1} minutes. Consider running tests in parallel or reducing test scope for CI.",
                    Action = "Optimize CI test configuration for faster feedback"
                });
            }
        }

        return recommendations;
    }

    private EnvironmentInfo GenerateEnvironmentInfo(TestSuiteResult suiteResult)
    {
        return new EnvironmentInfo
        {
            OperatingSystem = Environment.OSVersion.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            MachineName = Environment.MachineName,
            CLRVersion = Environment.Version.ToString(),
            WorkingDirectory = Environment.CurrentDirectory,
            CommandLineArgs = Environment.GetCommandLineArgs(),
            EnvironmentVariables = suiteResult.Environment
        };
    }

    private TestConfigurationInfo GenerateTestConfigurationInfo()
    {
        return new TestConfigurationInfo
        {
            TestTimeout = _config.TestTimeout,
            EnableDetailedLogging = _config.EnableDetailedLogging,
            EnablePerformanceProfiling = _config.EnablePerformanceProfiling,
            MaxConcurrentTests = _config.MaxConcurrentTests,
            OutputDirectory = _config.OutputDirectory
        };
    }

    private Dictionary<string, object> ExtractCommonMetrics(List<TestResult> performanceData)
    {
        var commonMetrics = new Dictionary<string, object>();
        var metricNames = performanceData
            .Where(r => r.PerformanceMetrics != null)
            .SelectMany(r => r.PerformanceMetrics!.Keys)
            .Distinct()
            .ToList();

        foreach (var metricName in metricNames)
        {
            var values = performanceData
                .Where(r => r.PerformanceMetrics?.ContainsKey(metricName) == true)
                .Select(r => r.PerformanceMetrics![metricName])
                .Where(v => v != null)
                .ToList();

            if (values.Count > 0)
            {
                if (values.All(v => v is IConvertible))
                {
                    var numericValues = values.Cast<IConvertible>().Select(v => Convert.ToDouble(v)).ToList();
                    commonMetrics[$"{metricName}_Average"] = numericValues.Average();
                    commonMetrics[$"{metricName}_Min"] = numericValues.Min();
                    commonMetrics[$"{metricName}_Max"] = numericValues.Max();
                    commonMetrics[$"{metricName}_Count"] = numericValues.Count;
                }
                else
                {
                    commonMetrics[$"{metricName}_Count"] = values.Count;
                }
            }
        }

        return commonMetrics;
    }

    private PerformanceTrends AnalyzePerformanceTrends(List<TestResult> performanceData)
    {
        return new PerformanceTrends
        {
            TrendAnalysis = "Performance trends analysis would be implemented here",
            Recommendations = new List<string>
            {
                "Monitor performance trends over time",
                "Set up performance regression alerts",
                "Track performance improvements"
            }
        };
    }

    private MemoryUsageAnalysis AnalyzeMemoryUsage(List<TestResult> performanceData)
    {
        return new MemoryUsageAnalysis
        {
            PeakMemoryUsage = "Peak memory usage analysis would be implemented here",
            AverageMemoryUsage = "Average memory usage analysis would be implemented here",
            MemoryGrowthRate = "Memory growth rate analysis would be implemented here",
            Recommendations = new List<string>
            {
                "Monitor memory usage patterns",
                "Optimize memory-intensive operations",
                "Consider memory pooling strategies"
            }
        };
    }

    private ThroughputAnalysis AnalyzeThroughput(List<TestResult> performanceData)
    {
        return new ThroughputAnalysis
        {
            AverageThroughput = performanceData.Count > 0 ? 
                performanceData.Count / performanceData.Sum(r => r.Duration.TotalHours) : 0,
            PeakThroughput = "Peak throughput analysis would be implemented here",
            ThroughputTrends = "Throughput trends analysis would be implemented here"
        };
    }

    private async Task GenerateJsonReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "test-report.json");
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions 
        { 
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        await File.WriteAllTextAsync(outputPath, json);
        _logger.LogDebug($"JSON report generated: {outputPath}");
    }

    private async Task GenerateHtmlReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "test-report.html");
        var html = GenerateHtmlContent(report);

        await File.WriteAllTextAsync(outputPath, html);
        _logger.LogDebug($"HTML report generated: {outputPath}");
    }

    private async Task GenerateMarkdownReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "test-report.md");
        var markdown = GenerateMarkdownContent(report);

        await File.WriteAllTextAsync(outputPath, markdown);
        _logger.LogDebug($"Markdown report generated: {outputPath}");
    }

    private async Task GenerateXmlReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "test-report.xml");
        var xml = GenerateXmlContent(report);

        await File.WriteAllTextAsync(outputPath, xml);
        _logger.LogDebug($"XML report generated: {outputPath}");
    }

    private async Task GenerateJunitReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "junit-report.xml");
        var junitXml = GenerateJunitContent(report);

        await File.WriteAllTextAsync(outputPath, junitXml);
        _logger.LogDebug($"JUnit report generated: {outputPath}");
    }

    private async Task GenerateCsvReportAsync(TestReport report)
    {
        var outputPath = Path.Combine(_config.OutputDirectory, "test-results.csv");
        var csv = GenerateCsvContent(report);

        await File.WriteAllTextAsync(outputPath, csv);
        _logger.LogDebug($"CSV report generated: {outputPath}");
    }

    private string GenerateHtmlContent(TestReport report)
    {
        return $@"
<!DOCTYPE html>
<html>
<head>
    <title>SharpQLite Phase 2 Test Report</title>
    <style>
        body {{ font-family: Arial, sans-serif; margin: 20px; }}
        .header {{ background-color: #f0f0f0; padding: 20px; border-radius: 5px; }}
        .summary {{ margin: 20px 0; }}
        .phase {{ margin: 20px 0; border: 1px solid #ddd; border-radius: 5px; }}
        .phase-header {{ background-color: #e9ecef; padding: 10px; font-weight: bold; }}
        .phase-content {{ padding: 10px; }}
        .success {{ color: green; }}
        .failure {{ color: red; }}
        .metrics {{ background-color: #f8f9fa; padding: 10px; margin: 10px 0; }}
        table {{ width: 100%; border-collapse: collapse; }}
        th, td {{ border: 1px solid #ddd; padding: 8px; text-align: left; }}
        th {{ background-color: #f2f2f2; }}
        .recommendations {{ background-color: #fff3cd; padding: 15px; border-radius: 5px; margin: 20px 0; }}
    </style>
</head>
<body>
    <div class=""header"">
        <h1>SharpQLite Phase 2 Test Report</h1>
        <p>Generated at: {report.GeneratedAt:yyyy-MM-dd HH:mm:ss}</p>
        <p>Duration: {report.Summary.TotalDuration:hh\:mm\:ss}</p>
        <p>Overall Result: <span class=""{(report.Summary.OverallSuccess ? ""success"" : ""failure"")}"">{(report.Summary.OverallSuccess ? "SUCCESS" : "FAILURE")}</span></p>
    </div>

    <div class=""summary"">
        <h2>Summary</h2>
        <ul>
            <li>Total Tests: {report.Summary.TotalTests}</li>
            <li>Passed: <span class=""success"">{report.Summary.PassedTests}</span></li>
            <li>Failed: <span class=""failure"">{report.Summary.FailedTests}</span></li>
            <li>Success Rate: {report.Summary.SuccessRate:P2}</li>
            <li>Total Phases: {report.Summary.TotalPhases}</li>
            <li>Successful Phases: {report.Summary.SuccessfulPhases}</li>
        </ul>
    </div>

    <div class=""phases"">
        <h2>Test Phases</h2>
        {foreach (var phase in report.SuiteResult.Phases)}
        <div class=""phase"">
            <div class=""phase-header"">
                {phase.Name} - <span class=""{(phase.Success ? ""success"" : ""failure"")}"">{(phase.Success ? "PASS" : "FAIL")}</span>
                ({phase.Duration:hh\:mm\:ss})
            </div>
            <div class=""phase-content"">
                <p>Tests: {phase.PassedTests} passed, {phase.FailedTests} failed</p>
                {if (!string.IsNullOrEmpty(phase.ErrorMessage))}
                <p class=""failure"">Error: {phase.ErrorMessage}</p>
                {/if}
            </div>
        </div>
        {/foreach}
    </div>

    {if (report.Recommendations.Count > 0)}
    <div class=""recommendations"">
        <h2>Recommendations</h2>
        {foreach (var rec in report.Recommendations)}
        <div>
            <h3>{rec.Title} ({rec.Priority})</h3>
            <p>{rec.Description}</p>
            <p><strong>Action:</strong> {rec.Action}</p>
        </div>
        {/foreach}
    </div>
    {/if}

    <div class=""metrics"">
        <h2>Performance Metrics</h2>
        <p>Average Test Duration: {report.PerformanceAnalysis.AverageTestDuration:hh\:mm\:ss}</p>
        <p>Total Tests with Performance Data: {report.PerformanceAnalysis.TotalTestsWithPerformanceData}</p>
    </div>
</body>
</html>";
    }

    private string GenerateMarkdownContent(TestReport report)
    {
        var markdown = $@"
# SharpQLite Phase 2 Test Report

**Generated at:** {report.GeneratedAt:yyyy-MM-dd HH:mm:ss}  
**Duration:** {report.Summary.TotalDuration:hh\:mm\:ss}  
**Overall Result:** {(report.Summary.OverallSuccess ? "✅ SUCCESS" : "❌ FAILURE")}

## Summary

| Metric | Value |
|--------|-------|
| Total Tests | {report.Summary.TotalTests} |
| Passed | {report.Summary.PassedTests} |
| Failed | {report.Summary.FailedTests} |
| Success Rate | {report.Summary.SuccessRate:P2} |
| Total Phases | {report.Summary.TotalPhases} |
| Successful Phases | {report.Summary.SuccessfulPhases} |

## Test Phases

";

        foreach (var phase in report.SuiteResult.Phases)
        {
            markdown += $@"
### {phase.Name}

**Result:** {(phase.Success ? "✅ PASS" : "❌ FAIL")}  
**Duration:** {phase.Duration:hh\:mm\:ss}  
**Tests:** {phase.PassedTests} passed, {phase.FailedTests} failed

";
            if (!string.IsNullOrEmpty(phase.ErrorMessage))
            {
                markdown += $"**Error:** {phase.ErrorMessage}\n\n";
            }
        }

        if (report.Recommendations.Count > 0)
        {
            markdown += "\n## Recommendations\n\n";
            foreach (var rec in report.Recommendations)
            {
                markdown += $@"
### {rec.Title} ({rec.Priority})

{rec.Description}

**Action:** {rec.Action}

";
            }
        }

        markdown += $@"
## Performance Metrics

- **Average Test Duration:** {report.PerformanceAnalysis.AverageTestDuration:hh\:mm\:ss}
- **Total Tests with Performance Data:** {report.PerformanceAnalysis.TotalTestsWithPerformanceData}

---

*Report generated by SharpQLite Test Infrastructure*
";

        return markdown;
    }

    private string GenerateXmlContent(TestReport report)
    {
        // Simplified XML generation - would implement proper XML serialization
        return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<TestReport>
    <GeneratedAt>{report.GeneratedAt:yyyy-MM-ddTHH:mm:ss}</GeneratedAt>
    <Success>{report.Summary.OverallSuccess}</Success>
    <Duration>{report.Summary.TotalDuration}</Duration>
    <TotalTests>{report.Summary.TotalTests}</TotalTests>
    <PassedTests>{report.Summary.PassedTests}</PassedTests>
    <FailedTests>{report.Summary.FailedTests}</FailedTests>
    <SuccessRate>{report.Summary.SuccessRate}</SuccessRate>
</TestReport>";
    }

    private string GenerateJunitContent(TestReport report)
    {
        // JUnit XML format for CI integration
        var junitXml = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<testsuite name=""SharpQLite.Phase2"" tests=""{report.Summary.TotalTests}"" failures=""{report.Summary.FailedTests}"" time=""{report.Summary.TotalDuration.TotalSeconds}"">";

        foreach (var phase in report.SuiteResult.Phases)
        {
            foreach (var test in phase.TestResults)
            {
                var status = test.Success ? "passed" : "failed";
                var failure = test.Success ? "" : $"<failure message=\"{test.ErrorMessage}\"></failure>";
                
                junitXml += $@"
    <testcase classname=""{phase.Name}"" name=""{test.Name}"" time=""{test.Duration.TotalSeconds}"">
        {failure}
    </testcase>";
            }
        }

        junitXml += "\n</testsuite>";
        return junitXml;
    }

    private string GenerateCsvContent(TestReport report)
    {
        var csv = "Phase,Test Name,Result,Duration (ms),Error Message\n";
        
        foreach (var phase in report.SuiteResult.Phases)
        {
            foreach (var test in phase.TestResults)
            {
                var result = test.Success ? "PASS" : "FAIL";
                var duration = test.Duration.TotalMilliseconds;
                var error = test.ErrorMessage ?? "";
                
                csv += $"\"{phase.Name}\",\"{test.Name}\",{result},{duration},\"{error}\"\n";
            }
        }

        return csv;
    }
}

#region Data Classes

public class TestReportConfiguration
{
    public string OutputDirectory { get; set; } = "./test-reports";
    public bool GenerateJsonReport { get; set; } = true;
    public bool GenerateHtmlReport { get; set; } = true;
    public bool GenerateMarkdownReport { get; set; } = true;
    public bool GenerateXmlReport { get; set; } = false;
    public bool GenerateJunitReport { get; set; } = true;
    public bool GenerateCsvReport { get; set; } = true;
    public TimeSpan TestTimeout { get; set; } = TimeSpan.FromMinutes(30);
    public bool EnableDetailedLogging { get; set; } = true;
    public bool EnablePerformanceProfiling { get; set; } = true;
    public int MaxConcurrentTests { get; set; } = 4;
}

public class TestReport
{
    public DateTime GeneratedAt { get; set; }
    public TestSuiteResult SuiteResult { get; set; } = null!;
    public TestSummary Summary { get; set; } = null!;
    public PerformanceAnalysis PerformanceAnalysis { get; set; } = null!;
    public List<TestRecommendation> Recommendations { get; set; } = new();
}

public class TestSummary
{
    public bool OverallSuccess { get; set; }
    public TimeSpan TotalDuration { get; set; }
    public int TotalPhases { get; set; }
    public int SuccessfulPhases { get; set; }
    public int FailedPhases { get; set; }
    public int TotalTests { get; set; }
    public int PassedTests { get; set; }
    public int FailedTests { get; set; }
    public double SuccessRate { get; set; }
    public TimeSpan AveragePhaseDuration { get; set; }
    public TestPhaseResult? SlowestPhase { get; set; }
    public TestPhaseResult? FastestPhase { get; set; }
    public EnvironmentInfo EnvironmentInfo { get; set; } = null!;
    public TestConfigurationInfo TestConfiguration { get; set; } = null!;
}

public class PerformanceAnalysis
{
    public int TotalTestsWithPerformanceData { get; set; }
    public TimeSpan AverageTestDuration { get; set; }
    public TestResult? SlowestTest { get; set; }
    public TestResult? FastestTest { get; set; }
    public Dictionary<string, object> PerformanceMetrics { get; set; } = new();
    public PerformanceTrends PerformanceTrends { get; set; } = null!;
    public MemoryUsageAnalysis MemoryUsageAnalysis { get; set; } = null!;
    public ThroughputAnalysis ThroughputAnalysis { get; set; } = null!;
}

public class PerformanceTrends
{
    public string TrendAnalysis { get; set; } = string.Empty;
    public List<string> Recommendations { get; set; } = new();
}

public class MemoryUsageAnalysis
{
    public string PeakMemoryUsage { get; set; } = string.Empty;
    public string AverageMemoryUsage { get; set; } = string.Empty;
    public string MemoryGrowthRate { get; set; } = string.Empty;
    public List<string> Recommendations { get; set; } = new();
}

public class ThroughputAnalysis
{
    public double AverageThroughput { get; set; }
    public string PeakThroughput { get; set; } = string.Empty;
    public string ThroughputTrends { get; set; } = string.Empty;
}

public class TestRecommendation
{
    public string Category { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
}

public class EnvironmentInfo
{
    public string OperatingSystem { get; set; } = string.Empty;
    public int ProcessorCount { get; set; }
    public string MachineName { get; set; } = string.Empty;
    public string CLRVersion { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string[] CommandLineArgs { get; set; } = Array.Empty<string>();
    public Dictionary<string, string> EnvironmentVariables { get; set; } = new();
}

public class TestConfigurationInfo
{
    public TimeSpan TestTimeout { get; set; }
    public bool EnableDetailedLogging { get; set; }
    public bool EnablePerformanceProfiling { get; set; }
    public int MaxConcurrentTests { get; set; }
    public string OutputDirectory { get; set; } = string.Empty;
}

#endregion