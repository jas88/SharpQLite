# SharpQLite Test Runner for PowerShell
# Comprehensive test execution script for all test categories

param(
    [string]$BuildConfig = "Release",
    [switch]$Unit,
    [switch]$Integration,
    [switch]$Memory,
    [switch]$Performance,
    [switch]$Compatibility,
    [switch]$All,
    [switch]$Report,
    [switch]$Cleanup,
    [switch]$Help
)

# Configuration
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RootDir = Split-Path -Parent $ScriptDir
$TestOutputDir = Join-Path $RootDir "test-results"
$Timestamp = Get-Date -Format "yyyyMMdd-HHmmss"

# Colors for output
function Write-ColorOutput($ForegroundColor) {
    $fc = $host.UI.RawUI.ForegroundColor
    $host.UI.RawUI.ForegroundColor = $ForegroundColor
    if ($args) {
        Write-Output $args
    }
    $host.UI.RawUI.ForegroundColor = $fc
}

# Logging functions
function Log-Info {
    Write-ColorOutput Cyan "[INFO] $args"
}

function Log-Success {
    Write-ColorOutput Green "[SUCCESS] $args"
}

function Log-Warning {
    Write-ColorOutput Yellow "[WARNING] $args"
}

function Log-Error {
    Write-ColorOutput Red "[ERROR] $args"
}

function Log-Step {
    Write-Output ""
    Write-ColorOutput Cyan "=== $args ==="
}

# Create output directory
if (!(Test-Path $TestOutputDir)) {
    New-Item -ItemType Directory -Path $TestOutputDir -Force | Out-Null
}

# Function to run tests and capture results
function Run-TestProject {
    param(
        [string]$ProjectPath
    )

    $projectName = Split-Path $ProjectPath -Leaf
    $logFile = Join-Path $TestOutputDir "$projectName-$Timestamp.log"
    $resultsFile = Join-Path $TestOutputDir "$projectName-$Timestamp.xml"

    Log-Step "Running tests for $projectName"

    if (!(Test-Path $ProjectPath)) {
        Log-Error "Project directory not found: $ProjectPath"
        return $false
    }

    Push-Location $ProjectPath

    try {
        # Build the project
        Log-Info "Building $projectName..."
        $buildResult = dotnet build --configuration $BuildConfig --no-restore 2>&1 | Tee-Object -FilePath "$logFile.build"

        if ($LASTEXITCODE -eq 0) {
            Log-Success "Build completed for $projectName"
        } else {
            Log-Error "Build failed for $projectName"
            Get-Content "$logFile.build"
            return $false
        }

        # Run tests
        Log-Info "Running tests for $projectName..."
        $testArgs = @(
            "test",
            "--configuration", $BuildConfig,
            "--no-build",
            "--logger", "trx;LogFileName=$projectName-$Timestamp.trx",
            "--logger", "xunit;LogFilePath=$resultsFile",
            "--results-directory", $TestOutputDir
        )

        $testResult = dotnet $testArgs 2>&1 | Tee-Object -FilePath $logFile

        if ($LASTEXITCODE -eq 0) {
            Log-Success "Tests passed for $projectName"
            return $true
        } else {
            Log-Error "Tests failed for $projectName"
            Log-Info "Check log file: $logFile"
            return $false
        }
    }
    finally {
        Pop-Location
    }
}

# Function to run performance benchmarks
function Run-PerformanceTests {
    $benchmarkPath = Join-Path $RootDir "benchmarks\SharpQLite.Benchmarks"

    if (!(Test-Path $benchmarkPath)) {
        Log-Warning "Benchmark project not found: $benchmarkPath"
        return $true
    }

    Log-Step "Running Performance Benchmarks"

    Push-Location $benchmarkPath

    try {
        Log-Info "Building benchmarks..."
        $buildResult = dotnet build --configuration $BuildConfig 2>&1 | Tee-Object -FilePath "$TestOutputDir\benchmark-build.log"

        if ($LASTEXITCODE -eq 0) {
            Log-Success "Benchmarks built successfully"
        } else {
            Log-Error "Benchmark build failed"
            return $false
        }

        Log-Info "Running benchmarks..."
        $benchmarkResults = Join-Path $TestOutputDir "benchmark-results-$Timestamp.json"
        $runArgs = @(
            "run",
            "--configuration", $BuildConfig,
            "--",
            "--export", $benchmarkResults
        )

        $benchmarkResult = dotnet $runArgs 2>&1 | Tee-Object -FilePath "$TestOutputDir\benchmark-$Timestamp.log"

        if ($LASTEXITCODE -eq 0) {
            Log-Success "Benchmarks completed successfully"
            Log-Info "Results saved to: $benchmarkResults"
            return $true
        } else {
            Log-Error "Benchmarks failed"
            return $false
        }
    }
    finally {
        Pop-Location
    }
}

# Function to run memory leak detection
function Run-MemoryTests {
    $memoryTestPath = Join-Path $RootDir "tests\SharpQLite.MemoryTests"

    if (!(Test-Path $memoryTestPath)) {
        Log-Warning "Memory test project not found: $memoryTestPath"
        return $true
    }

    Log-Step "Running Memory Leak Detection Tests"

    return Run-TestProject $memoryTestPath
}

# Function to run integration tests
function Run-IntegrationTests {
    $integrationTestPath = Join-Path $RootDir "tests\SharpQLite.IntegrationTests"

    if (!(Test-Path $integrationTestPath)) {
        Log-Warning "Integration test project not found: $integrationTestPath"
        return $true
    }

    Log-Step "Running Integration Tests"

    return Run-TestProject $integrationTestPath
}

# Function to run compatibility tests
function Run-CompatibilityTests {
    $compatibilityTestPath = Join-Path $RootDir "tests\SharpQLite.CompatibilityTests"

    if (!(Test-Path $compatibilityTestPath)) {
        Log-Warning "Compatibility test project not found: $compatibilityTestPath"
        return $true
    }

    Log-Step "Running Compatibility Tests"

    return Run-TestProject $compatibilityTestPath
}

# Function to generate test report
function Generate-TestReport {
    Log-Step "Generating Test Report"

    $reportFile = Join-Path $TestOutputDir "test-report-$Timestamp.md"

    $reportContent = @"
# SharpQLite Test Report

**Generated:** $(Get-Date)
**Build Configuration:** $BuildConfig
**Test Results Directory:** $TestOutputDir

## Test Summary

"@

    # Count test results
    $totalTests = 0
    $passedTests = 0

    Get-ChildItem "$TestOutputDir\*.log" | ForEach-Object {
        $logFile = $_
        $projectName = $logFile.BaseName -replace "-$Timestamp", ""

        $testCount = 0
        $passedCount = 0
        $failedCount = 0

        if (Test-Path $logFile) {
            $content = Get-Content $logFile -Raw
            $testCount = [regex]::Matches($content, "Total tests: (\d+)").Count
            $passedCount = [regex]::Matches($content, "Passed: (\d+)").Count
            $failedCount = [regex]::Matches($content, "Failed: (\d+)").Count

            if ($testCount -gt 0) {
                $totalTests += $testCount
                $passedTests += $passedCount

                $reportContent += @"

### $projectName
- Total Tests: $testCount
- Passed: $passedCount
- Failed: $failedCount
- Log: [$($logFile.Name)]($($logFile.Name))

"@
            }
        }
    }

    $passRate = 0
    if ($totalTests -gt 0) {
        $passRate = [math]::Round(($passedTests / $totalTests) * 100, 1)
    }

    $reportContent += @"

## Overall Results

- **Total Tests:** $totalTests
- **Passed:** $passedTests
- **Pass Rate:** $passRate%

## Test Artifacts

- **Test Logs:** `$TestOutputDir\*.log`
- **Test Results:** `$TestOutputDir\*.xml`
- **Benchmark Results:** `$TestOutputDir\benchmark-results-*.json`

## Next Steps

1. Review any failed tests in the detailed logs
2. Check performance benchmarks against baseline
3. Verify compatibility test results
4. Update documentation if needed

"@

    $reportContent | Out-File -FilePath $reportFile -Encoding UTF8

    Log-Success "Test report generated: $reportFile"

    # Display summary
    Write-Output ""
    Write-ColorOutput Cyan "=== Test Summary ==="
    Write-Output "Total Tests: $totalTests"
    Write-Output "Passed: $passedTests"
    Write-Output "Pass Rate: $passRate%"

    if ($passRate -eq 100) {
        Log-Success "All tests passed! 🎉"
        return $true
    } elseif ($passRate -ge 90) {
        Log-Warning "Most tests passed ($passRate%), but some failures need attention"
        return $true
    } else {
        Log-Error "Significant test failures detected ($passRate% pass rate)"
        return $false
    }
}

# Function to cleanup old test results
function Cleanup-OldResults {
    Log-Info "Cleaning up old test results (keeping last 5 runs)..."

    Push-Location $TestOutputDir
    try {
        $itemsToRemove = Get-ChildItem | Sort-Object CreationTime -Descending | Select-Object -Skip 5
        foreach ($item in $itemsToRemove) {
            Remove-Item $item.FullName -Recurse -Force
        }
    }
    finally {
        Pop-Location
    }
}

# Function to show usage
function Show-Usage {
    Write-Output "Usage: $(Split-Path $MyInvocation.MyCommand.Name -Leaf) [OPTIONS]"
    Write-Output ""
    Write-Output "Options:"
    Write-Output "  -c, --Config CONFIG     Build configuration (Debug|Release) [default: Release]"
    Write-Output "  -u, -Unit               Run only unit tests"
    Write-Output "  -i, -Integration        Run only integration tests"
    Write-Output "  -m, -Memory             Run only memory leak tests"
    Write-Output "  -p, -Performance        Run only performance benchmarks"
    Write-Output "  -b, -Compatibility      Run only compatibility tests"
    Write-Output "  -a, -All                Run all tests (default)"
    Write-Output "  -r, -Report             Generate test report only"
    Write-Output "  -Cleanup                Cleanup old test results"
    Write-Output "  -h, -Help               Show this help message"
    Write-Output ""
    Write-Output "Examples:"
    Write-Output "  .\run-tests.ps1                    # Run all tests"
    Write-Output "  .\run-tests.ps1 -Config Debug      # Run all tests with Debug configuration"
    Write-Output "  .\run-tests.ps1 -Unit -Integration  # Run unit and integration tests only"
    Write-Output "  .\run-tests.ps1 -Cleanup           # Cleanup old test results"
}

# Parse command line arguments
if ($Help) {
    Show-Usage
    exit 0
}

# Set default test categories
if (-not ($Unit -or $Integration -or $Memory -or $Performance -or $Compatibility -or $All)) {
    $Unit = $true
    $Integration = $true
    $Memory = $true
    $Performance = $true
    $Compatibility = $true
}

if ($All) {
    $Unit = $true
    $Integration = $true
    $Memory = $true
    $Performance = $true
    $Compatibility = $true
}

# Main execution
try {
    Log-Info "SharpQLite Test Runner"
    Log-Info "Root Directory: $RootDir"
    Log-Info "Build Configuration: $BuildConfig"
    Log-Info "Test Output Directory: $TestOutputDir"

    if ($Cleanup) {
        Cleanup-OldResults
        exit 0
    }

    if ($Report) {
        Generate-TestReport
        exit 0
    }

    # Clean up old results
    Cleanup-OldResults

    $failedProjects = 0

    # Restore dependencies
    Log-Step "Restoring Dependencies"
    Push-Location $RootDir
    try {
        $restoreResult = dotnet restore 2>&1 | Tee-Object -FilePath "$TestOutputDir\restore.log"

        if ($LASTEXITCODE -eq 0) {
            Log-Success "Dependencies restored successfully"
        } else {
            Log-Error "Failed to restore dependencies"
            Get-Content "$TestOutputDir\restore.log"
            exit 1
        }
    }
    finally {
        Pop-Location
    }

    # Run tests based on configuration
    if ($Unit) {
        $unitTestPath = Join-Path $RootDir "tests\SharpQLite.Tests"
        if (!(Run-TestProject $unitTestPath)) {
            $failedProjects++
        }
    }

    if ($Integration) {
        if (!(Run-IntegrationTests)) {
            $failedProjects++
        }
    }

    if ($Memory) {
        if (!(Run-MemoryTests)) {
            $failedProjects++
        }
    }

    if ($Compatibility) {
        if (!(Run-CompatibilityTests)) {
            $failedProjects++
        }
    }

    if ($Performance) {
        if (!(Run-PerformanceTests)) {
            $failedProjects++
        }
    }

    # Generate final report
    if (!(Generate-TestReport)) {
        $failedProjects++
    }

    if ($failedProjects -gt 0) {
        Log-Error "$failedProjects test project(s) failed"
        exit 1
    } else {
        Log-Success "All tests completed successfully!"
        exit 0
    }
}
catch {
    Log-Error "An unexpected error occurred: $($_.Exception.Message)"
    Log-Error "Stack trace: $($_.ScriptStackTrace)"
    exit 1
}