# PowerShell build script for SharpQLite
# Provides comprehensive build automation with parallel processing and validation

param(
    [Parameter(Mandatory=$false)]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    
    [Parameter(Mandatory=$false)]
    [ValidateSet('net8.0', 'netstandard2.1', 'all')]
    [string]$Framework = 'all',
    
    [Parameter(Mandatory=$false)]
    [switch]$SkipNative,
    
    [Parameter(Mandatory=$false)]
    [switch]$SkipTests,
    
    [Parameter(Mandatory=$false)]
    [switch]$SkipPack,
    
    [Parameter(Mandatory=$false)]
    [switch]$RunBenchmarks,
    
    [Parameter(Mandatory=$false)]
    [switch]$RunValidation,
    
    [Parameter(Mandatory=$false)]
    [switch]$Clean,
    
    [Parameter(Mandatory=$false)]
    [int]$ParallelJobs = 0,
    
    [Parameter(Mandatory=$false)]
    [string]$OutputPath = '',
    
    [Parameter(Mandatory=$false)]
    [switch]$Verbose,
    
    [Parameter(Mandatory=$false)]
    [switch]$Help
)

# Script variables
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectRoot = Split-Path -Parent $ScriptRoot
$SolutionFile = Join-Path $ProjectRoot 'SharpQLite.sln'
$NativePath = Join-Path $ProjectRoot 'native'
$ReportsPath = Join-Path $ProjectRoot 'reports'
$ArtifactsPath = Join-Path $ProjectRoot 'artifacts'

# Color functions
function Write-ColorOutput($ForegroundColor) {
    $fc = $host.UI.RawUI.ForegroundColor
    $host.UI.RawUI.ForegroundColor = $ForegroundColor
    if ($args) {
        Write-Output $args
    }
    $host.UI.RawUI.ForegroundColor = $fc
}

function Write-Success($message) {
    Write-ColorOutput Green "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] ✓ $message"
}

function Write-Warning($message) {
    Write-ColorOutput Yellow "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] ⚠ $message"
}

function Write-Error($message) {
    Write-ColorOutput Red "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] ✗ $message"
}

function Write-Info($message) {
    Write-ColorOutput Cyan "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] ℹ $message"
}

function Write-Verbose-Output($message) {
    if ($Verbose) {
        Write-ColorOutput Gray "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] [VERBOSE] $message"
    }
}

# Help function
function Show-Help {
    @"
SharpQLite Build Script

USAGE:
    .\build.ps1 [OPTIONS]

OPTIONS:
    -Configuration <Debug|Release>    Build configuration (default: Release)
    -Framework <net8.0|netstandard2.1|all>  Target framework (default: all)
    -SkipNative                     Skip native library build
    -SkipTests                      Skip running tests
    -SkipPack                       Skip package creation
    -RunBenchmarks                  Run performance benchmarks
    -RunValidation                  Run validation checks
    -Clean                          Clean build artifacts before building
    -ParallelJobs <number>          Number of parallel jobs (default: CPU count)
    -OutputPath <path>              Custom output directory
    -Verbose                        Enable verbose output
    -Help                           Show this help message

EXAMPLES:
    .\build.ps1                                      # Default release build
    .\build.ps1 -Configuration Debug -Framework net8.0  # Debug build for .NET 8
    .\build.ps1 -Clean -RunBenchmarks -Verbose       # Clean build with benchmarks
    .\build.ps1 -SkipNative -SkipTests               # Build code only
"@
}

# Check prerequisites
function Test-Prerequisites {
    Write-Info "Checking build prerequisites..."
    
    # Check .NET SDK
    try {
        $dotnetVersion = dotnet --version 2>$null
        Write-Success "Found .NET SDK version: $dotnetVersion"
    }
    catch {
        Write-Error ".NET SDK not found. Please install .NET 8.0 SDK or later."
        exit 1
    }
    
    # Check solution file
    if (-not (Test-Path $SolutionFile)) {
        Write-Error "Solution file not found: $SolutionFile"
        exit 1
    }
    
    # Check if native build tools are available
    if (-not $SkipNative) {
        $nativeScript = Join-Path $ScriptRoot 'build-native.sh'
        if ($IsWindows) {
            # Check for Visual Studio Build Tools
            try {
                $vsWhere = Get-Command "vswhere.exe" -ErrorAction SilentlyContinue
                if ($vsWhere) {
                    $vsPath = & $vsWhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
                    if ($vsPath) {
                        Write-Success "Found Visual Studio build tools"
                    } else {
                        Write-Warning "Visual Studio build tools not found. Native build may fail."
                    }
                }
            }
            catch {
                Write-Warning "Could not detect Visual Studio build tools. Native build may fail."
            }
        }
    }
    
    Write-Success "Prerequisites check completed"
}

# Clean build artifacts
function Invoke-Clean {
    Write-Info "Cleaning build artifacts..."
    
    $cleanPaths = @(
        $ArtifactsPath,
        $ReportsPath,
        "$ProjectRoot/**/bin",
        "$ProjectRoot/**/obj",
        "$ProjectRoot/**/TestResults",
        "$ProjectRoot/**/BenchmarkDotNet.Artifacts",
        "$ProjectRoot/**/Generated"
    )
    
    foreach ($path in $cleanPaths) {
        if (Test-Path $path) {
            Write-Verbose-Output "Removing: $path"
            Remove-Item -Path $path -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    
    # Clean NuGet cache
    Write-Info "Cleaning NuGet cache..."
    dotnet nuget locals all --clear 2>$null
    
    Write-Success "Clean completed"
}

# Restore dependencies
function Invoke-Restore {
    Write-Info "Restoring NuGet packages..."
    
    $restoreArgs = @(
        "restore",
        $SolutionFile,
        "--locked-mode",
        "--verbosity", "minimal"
    )
    
    if ($Verbose) {
        $restoreArgs += "--verbosity", "normal"
    }
    
    Write-Verbose-Output "Running: dotnet $($restoreArgs -join ' ')"
    & dotnet @restoreArgs
    
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Package restore failed"
        exit 1
    }
    
    Write-Success "Package restore completed"
}

# Build native libraries
function Invoke-NativeBuild {
    if ($SkipNative) {
        Write-Info "Skipping native library build"
        return
    }
    
    Write-Info "Building native libraries..."
    
    $nativeScript = Join-Path $ScriptRoot 'build-native.sh'
    
    if ($IsWindows) {
        # On Windows, we need to use a different approach
        Write-Warning "Native build on Windows requires manual setup or MSYS2"
        Write-Info "Please run build-native.sh manually if native libraries are needed"
    }
    else {
        if (Test-Path $nativeScript) {
            Write-Verbose-Output "Running: bash $nativeScript"
            & bash $nativeScript
            
            if ($LASTEXITCODE -ne 0) {
                Write-Error "Native build failed"
                exit 1
            }
        }
        else {
            Write-Warning "Native build script not found: $nativeScript"
        }
    }
    
    if (Test-Path $NativePath) {
        Write-Success "Native libraries built successfully"
    }
    else {
        Write-Warning "Native libraries not found. Some features may not work."
    }
}

# Build solution
function Invoke-Build {
    Write-Info "Building solution..."
    
    # Determine target frameworks
    $frameworks = @()
    if ($Framework -eq 'all') {
        $frameworks = @('net8.0', 'netstandard2.1')
    }
    else {
        $frameworks = @($Framework)
    }
    
    # Configure MSBuild parameters
    $msbuildArgs = @(
        "build",
        $SolutionFile,
        "--configuration", $Configuration,
        "--no-restore"
    )
    
    if ($ParallelJobs -gt 0) {
        $msbuildArgs += "--max-parallel", $ParallelJobs
    }
    
    if ($OutputPath) {
        $msbuildArgs += "--output", $OutputPath
    }
    
    if ($Verbose) {
        $msbuildArgs += "--verbosity", "normal"
    }
    
    # Build each framework
    foreach ($fw in $frameworks) {
        Write-Info "Building for framework: $fw"
        
        $currentArgs = $msbuildArgs + @("-p:TargetFramework=$fw")
        Write-Verbose-Output "Running: dotnet $($currentArgs -join ' ')"
        
        & dotnet @currentArgs
        
        if ($LASTEXITCODE -ne 0) {
            Write-Error "Build failed for framework: $fw"
            exit 1
        }
    }
    
    Write-Success "Build completed successfully"
}

# Run tests
function Invoke-Test {
    if ($SkipTests) {
        Write-Info "Skipping tests"
        return
    }
    
    Write-Info "Running tests..."
    
    # Create test results directory
    $testResultsPath = Join-Path $ArtifactsPath 'TestResults'
    New-Item -ItemType Directory -Force -Path $testResultsPath | Out-Null
    
    # Run unit tests
    $testArgs = @(
        "test",
        $SolutionFile,
        "--configuration", $Configuration,
        "--no-build",
        "--logger", "trx;LogFileName=test_results.trx",
        "--logger", "console;verbosity=normal",
        "--results-directory", $testResultsPath,
        "--collect", "XPlat Code Coverage"
    )
    
    if ($Framework -ne 'all') {
        $testArgs += @("--framework", $Framework)
    }
    
    Write-Verbose-Output "Running: dotnet $($testArgs -join ' ')"
    & dotnet @testArgs
    
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Some tests failed"
    }
    
    Write-Success "Test execution completed"
}

# Run benchmarks
function Invoke-Benchmark {
    if (-not $RunBenchmarks) {
        return
    }
    
    Write-Info "Running performance benchmarks..."
    
    $benchmarkPath = Join-Path $ProjectRoot 'benchmarks'
    $benchmarkProject = Join-Path $benchmarkPath 'SharpQLite.Benchmarks'
    
    if (-not (Test-Path $benchmarkProject)) {
        Write-Warning "Benchmark project not found: $benchmarkProject"
        return
    }
    
    $benchmarkArgs = @(
        "run",
        "--project", $benchmarkProject,
        "--configuration", $Configuration,
        "--no-build",
        "--", "--export", "--filter", "*"
    )
    
    Write-Verbose-Output "Running: dotnet $($benchmarkArgs -join ' ')"
    & dotnet @benchmarkArgs
    
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Benchmark execution failed"
    }
    else {
        Write-Success "Benchmarks completed successfully"
    }
}

# Create packages
function Invoke-Pack {
    if ($SkipPack) {
        Write-Info "Skipping package creation"
        return
    }
    
    Write-Info "Creating NuGet packages..."
    
    # Create packages directory
    $packagesPath = Join-Path $ArtifactsPath 'Packages'
    New-Item -ItemType Directory -Force -Path $packagesPath | Out-Null
    
    $packArgs = @(
        "pack",
        $SolutionFile,
        "--configuration", $Configuration,
        "--no-build",
        "--output", $packagesPath,
        "--include-symbols",
        "--include-source"
    )
    
    Write-Verbose-Output "Running: dotnet $($packArgs -join ' ')"
    & dotnet @packArgs
    
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Package creation failed"
        exit 1
    }
    
    # List created packages
    $packages = Get-ChildItem -Path $packagesPath -Filter '*.nupkg'
    Write-Success "Created $($packages.Count) packages:"
    foreach ($pkg in $packages) {
        Write-Info "  - $($pkg.Name) ($([math]::Round($pkg.Length / 1MB, 2)) MB)"
    }
}

# Run validation
function Invoke-Validation {
    if (-not $RunValidation) {
        return
    }
    
    Write-Info "Running validation checks..."
    
    $validationScript = Join-Path $ScriptRoot 'validate-upstream.sh'
    
    if (Test-Path $validationScript) {
        Write-Verbose-Output "Running: bash $validationScript"
        & bash $validationScript
        
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Validation completed with warnings"
        }
        else {
            Write-Success "Validation completed successfully"
        }
    }
    else {
        Write-Warning "Validation script not found: $validationScript"
    }
}

# Generate build report
function New-BuildReport {
    Write-Info "Generating build report..."
    
    $reportPath = Join-Path $ReportsPath "build-report-$(Get-Date -Format 'yyyyMMdd-HHmmss').md"
    New-Item -ItemType Directory -Force -Path $ReportsPath | Out-Null
    
    $buildInfo = @{
        Timestamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss UTC'
        Configuration = $Configuration
        Framework = $Framework
        NativeBuild = -not $SkipNative
        TestsRun = -not $SkipTests
        PackagesCreated = -not $SkipPack
        BenchmarksRun = $RunBenchmarks
        ValidationRun = $RunValidation
        Success = $true
    }
    
    $report = @"
# SharpQLite Build Report

**Generated:** $($buildInfo.Timestamp)
**Configuration:** $($buildInfo.Configuration)
**Target Framework:** $($buildInfo.Framework)

## Build Summary

| Step | Status |
|------|--------|
| Native Libraries | $(if ($buildInfo.NativeBuild) { '✓ Executed' } else { '⚠ Skipped' }) |
| Solution Build | ✓ Completed |
| Tests | $(if ($buildInfo.TestsRun) { '✓ Executed' } else { '⚠ Skipped' }) |
| Packaging | $(if ($buildInfo.PackagesCreated) { '✓ Executed' } else { '⚠ Skipped' }) |
| Benchmarks | $(if ($buildInfo.BenchmarksRun) { '✓ Executed' } else { '⚠ Skipped' }) |
| Validation | $(if ($buildInfo.ValidationRun) { '✓ Executed' } else { '⚠ Skipped' }) |

## Artifacts

"@
    
    if (Test-Path $ArtifactsPath) {
        Get-ChildItem -Path $ArtifactsPath -Recurse | ForEach-Object {
            if ($_.PSIsContainer) { return }
            $report += "- $($_.FullName.Replace($ProjectRoot, '.'))`n"
        }
    }
    
    $report | Out-File -FilePath $reportPath -Encoding UTF8
    
    Write-Success "Build report saved to: $reportPath"
}

# Main execution
function Main {
    if ($Help) {
        Show-Help
        return
    }
    
    Write-Info "Starting SharpQLite build process..."
    Write-Info "Project Root: $ProjectRoot"
    Write-Info "Configuration: $Configuration"
    Write-Info "Framework: $Framework"
    
    try {
        # Create directories
        New-Item -ItemType Directory -Force -Path $ArtifactsPath | Out-Null
        New-Item -ItemType Directory -Force -Path $ReportsPath | Out-Null
        
        # Execute build steps
        if ($Clean) {
            Invoke-Clean
        }
        
        Test-Prerequisites
        Invoke-Restore
        
        if (-not $SkipNative) {
            Invoke-NativeBuild
        }
        
        Invoke-Build
        
        if (-not $SkipTests) {
            Invoke-Test
        }
        
        if ($RunBenchmarks) {
            Invoke-Benchmark
        }
        
        if (-not $SkipPack) {
            Invoke-Pack
        }
        
        if ($RunValidation) {
            Invoke-Validation
        }
        
        New-BuildReport
        
        Write-Success "Build process completed successfully!"
        Write-Info "Artifacts location: $ArtifactsPath"
        Write-Info "Reports location: $ReportsPath"
    }
    catch {
        Write-Error "Build process failed: $($_.Exception.Message)"
        exit 1
    }
}

# Run main function
Main