# SharpQLite Build System

This document provides comprehensive information about the SharpQLite build system, including configuration, development workflows, and CI/CD processes.

## Table of Contents

- [Overview](#overview)
- [Prerequisites](#prerequisites)
- [Quick Start](#quick-start)
- [Build Configuration](#build-configuration)
- [Development Workflow](#development-workflow)
- [CI/CD Pipeline](#cicd-pipeline)
- [Performance Testing](#performance-testing)
- [Native Library Building](#native-library-building)
- [Troubleshooting](#troubleshooting)

## Overview

The SharpQLite build system is designed to provide:

- **Multi-targeting support** (.NET 8.0, .NET Standard 2.1)
- **Cross-platform builds** (Windows, Linux, macOS)
- **Source generation** for repetitive code
- **Automated testing** with performance regression detection
- **Native library management** with proper bundling
- **Comprehensive CI/CD** with automated releases

## Prerequisites

### Required Tools

- **.NET 8.0 SDK** or later
- **Git** for source control
- **PowerShell 7+** (Windows) or **Bash** (Linux/macOS)

### Optional Tools

- **Visual Studio 2022** or **VS Code** for development
- **jq** for JSON parsing (performance scripts)
- **valgrind** (Linux) for memory leak detection
- **Docker** (optional) for containerized builds

### Platform-Specific Requirements

#### Windows
- Visual Studio 2022 with C++ workload OR Visual Studio Build Tools
- Windows SDK 10.0 or later

#### Linux
- GCC 8+ or Clang 10+
- Make, autoconf, libtool
- Tcl development package (for SQLite testing)

#### macOS
- Xcode 12+ or Command Line Tools
- Homebrew (recommended for dependency management)

## Quick Start

### 1. Clone and Initialize

```bash
git clone https://github.com/jas88/SharpQLite.git
cd SharpQLite
```

### 2. Build the Solution

```bash
# PowerShell (Windows)
.\scripts\build.ps1

# Bash (Linux/macOS)
chmod +x scripts/build-native.sh
chmod +x scripts/build.ps1
./scripts/build.ps1
```

### 3. Run Tests

```bash
dotnet test
```

### 4. Run Performance Benchmarks

```bash
./scripts/test-performance.sh
```

## Build Configuration

### Solution Structure

```
SharpQLite/
├── src/
│   ├── SharpQLite.Core/           # Main library
│   ├── SharpQLite.Native/         # Native bindings
│   ├── SharpQLite.SourceGenerator/# Source generators
│   └── SharpQLite.CLI/            # Command-line tools
├── tests/
│   └── SharpQLite.Tests/          # Unit tests
├── benchmarks/
│   └── SharpQLite.Benchmarks/     # Performance benchmarks
├── scripts/                       # Build and utility scripts
├── native/                        # Built native libraries
├── .github/workflows/             # CI/CD workflows
└── sqlite-src-3510000/           # SQLite source code
```

### MSBuild Configuration

The build system uses several MSBuild files for configuration:

#### Directory.Build.props
- Defines common properties for all projects
- Configures target frameworks and build settings
- Sets up feature flags and conditional compilation

#### Directory.Build.targets
- Implements build-time validation
- Generates version information
- Handles native library validation

#### Project-specific .csproj files
- Configure individual project settings
- Define dependencies and packaging options

### Target Frameworks

- **net8.0**: Primary target with full feature support
- **netstandard2.1**: Compatibility target for older frameworks

### Feature Flags

The build system supports SQLite feature flags via MSBuild properties:

```bash
dotnet build -p:EnableJson=true -p:EnableFts=true -p:EnableRtree=true
```

Available flags:
- `EnableJson`: Enable JSON1 extension
- `EnableFts`: Enable Full-Text Search (FTS3, FTS4, FTS5)
- `EnableRtree`: Enable R*Tree spatial index
- `EnableGeopoly`: Enable Geopoly extension
- `EnableSession`: Enable Session extension
- `EnableStat4`: Enable STAT4 optimization
- `EnableMath`: Enable Math functions
- `EnableUuid`: Enable UUID functions

## Development Workflow

### 1. Development Setup

```bash
# Clone repository
git clone https://github.com/jas88/SharpQLite.git
cd SharpQLite

# Install .NET tools
dotnet tool restore

# Build native libraries (required for first-time setup)
./scripts/build-native.sh

# Build solution
dotnet build
```

### 2. Making Changes

1. Make your code changes
2. Run incremental build: `dotnet build`
3. Run tests: `dotnet test`
4. Run performance tests: `./scripts/test-performance.sh --compare-baseline`

### 3. Build Commands

#### PowerShell (build.ps1)

```powershell
# Default release build
.\scripts\build.ps1

# Debug build with verbose output
.\scripts\build.ps1 -Configuration Debug -Verbose

# Build specific framework only
.\scripts\build.ps1 -Framework net8.0

# Build with benchmarks and validation
.\scripts\build.ps1 -RunBenchmarks -RunValidation -SkipNative

# Clean build
.\scripts\build.ps1 -Clean
```

#### Bash Alternatives

```bash
# Build native libraries
./scripts/build-native.sh --platforms linux,macos,windows

# Validate upstream changes
./scripts/validate-upstream.sh

# Performance testing
./scripts/test-performance.sh --filter "*" --compare-baseline
```

### 4. Testing

#### Unit Tests

```bash
# Run all tests
dotnet test

# Run tests for specific project
dotnet test tests/SharpQLite.Tests

# Run tests with coverage
dotnet test --collect:"XPlat Code Coverage"
```

#### Performance Tests

```bash
# Run all benchmarks
./scripts/test-performance.sh

# Run specific benchmarks
./scripts/test-performance.sh --filter "Database*"

# Compare with baseline
./scripts/test-performance.sh --compare-baseline

# Save results as baseline
./scripts/test-performance.sh --save-baseline
```

#### Memory Leak Detection

```bash
# Linux only
valgrind --tool=memcheck --leak-check=full dotnet test

# Through CI (automated)
# Memory leak detection runs automatically in CI
```

## CI/CD Pipeline

### Workflows

#### 1. Build and Test (`build-and-test.yml`)
- **Triggers**: Push to main/develop, pull requests, nightly schedule
- **Matrix**: Cross-platform builds (Linux, Windows, macOS)
- **Steps**: Build, test, native library compilation, performance testing

#### 2. Performance Regression (`performance-regression.yml`)
- **Triggers**: Code changes, daily schedule, manual dispatch
- **Features**: Benchmark matrix, memory leak detection, regression analysis
- **Alerting**: Automatic performance regression notifications

#### 3. Release (`release.yml`)
- **Triggers**: Git tags, manual dispatch
- **Process**: Multi-platform builds, package creation, GitHub release, NuGet publishing

### Build Matrix

| OS | Runtime | Architecture | Status |
|----|---------|--------------|--------|
| Ubuntu | linux-x64 | x64 | ✅ Primary |
| Windows | win-x64 | x64 | ✅ Primary |
| macOS | osx-x64 | x64 | ✅ Primary |
| Ubuntu | linux-arm64 | ARM64 | ✅ Secondary |
| macOS | osx-arm64 | ARM64 | ✅ Secondary |

### Quality Gates

1. **Build Success**: All targets must compile
2. **Unit Tests**: 95%+ code coverage required
3. **Performance**: No regressions >5%
4. **Memory**: No memory leaks detected
5. **Security**: Security scan passes
6. **Compatibility**: Binary compatibility maintained

## Performance Testing

### Benchmark Categories

1. **Database Operations**: Open, close, create, drop
2. **CRUD Operations**: Insert, select, update, delete
3. **Transaction Performance**: Begin, commit, rollback
4. **Query Performance**: SELECT with various complexities
5. **Memory Usage**: Allocation patterns and garbage collection
6. **Concurrency**: Multi-threaded access patterns

### Performance Monitoring

#### Baselines
- Automatically created for each platform
- Updated on main branch commits
- Used for regression detection

#### Alerts
- **Performance**: >5% degradation triggers alert
- **Memory**: >10% increase triggers alert
- **Failures**: Any benchmark failure blocks PR

#### Reports
- JSON format for machine processing
- Markdown summaries for human review
- Historical trends in CI artifacts

## Native Library Building

### SQLite Features

The native SQLite libraries are built with comprehensive feature support:

```bash
# Build flags used
CFLAGS="-O3 -DNDEBUG -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 \
        -DSQLITE_ENABLE_JSON1 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_GEOPOLY \
        -DSQLITE_ENABLE_SESSION -DSQLITE_ENABLE_PREUPDATE_HOOK -DSQLITE_ENABLE_STAT4 \
        -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_UUID -DSQLITE_ENABLE_COLUMN_METADATA \
        -DSQLITE_SECURE_DELETE -DSQLITE_ENABLE_MEMORY_MANAGEMENT -DSQLITE_ENABLE_API_ARMOR"
```

### Supported Platforms

#### Linux
- **x64**: Primary target (GCC/Clang)
- **ARM64**: Secondary target (cross-compilation)

#### Windows
- **x64**: Primary target (MSVC)
- Toolchain: Visual Studio Build Tools

#### macOS
- **x64**: Primary target (Clang)
- **ARM64**: Secondary target (Apple Silicon)

### Build Process

1. **Source Validation**: Verify SQLite source integrity
2. **Configuration**: Apply feature flags and optimizations
3. **Compilation**: Platform-specific build process
4. **Validation**: Test library functionality
5. **Packaging**: Bundle with proper runtime structure

## Troubleshooting

### Common Issues

#### Build Failures

**Problem**: Native library build fails
```bash
# Solution: Check build tools
./scripts/build-native.sh --help
```

**Problem**: .NET SDK not found
```bash
# Solution: Install .NET 8.0 SDK
dotnet --version
```

#### Test Failures

**Problem**: Tests fail with native library errors
```bash
# Solution: Rebuild native libraries
rm -rf native/
./scripts/build-native.sh
```

**Problem**: Performance tests timeout
```bash
# Solution: Increase timeout or reduce benchmark scope
./scripts/test-performance.sh --timeout 1200 --filter "Basic*"
```

#### CI/CD Issues

**Problem**: Build fails in CI but works locally
```bash
# Solution: Check for platform-specific dependencies
# Review CI logs for specific error messages
```

**Problem**: Performance regression false positives
```bash
# Solution: Update baseline with recent results
./scripts/test-performance.sh --save-baseline
```

### Debug Mode

Enable verbose logging for debugging:

```powershell
# PowerShell
.\scripts\build.ps1 -Verbose -Configuration Debug

# Bash
./scripts/build-native.sh --verbose
./scripts/validate-upstream.sh --verbose
```

### Clean Build

To resolve persistent issues:

```bash
# Complete clean
git clean -xfd
dotnet clean
dotnet nuget locals all --clear
./scripts/build-native.sh
```

### Getting Help

1. **Check logs**: Enable verbose output to see detailed error messages
2. **Review documentation**: This file and inline code documentation
3. **Check CI**: GitHub Actions workflows contain detailed build processes
4. **Create issue**: File an issue on GitHub with build logs and system information

## Architecture Decisions

### Build System Choices

1. **MSBuild**: Native .NET build system with excellent IDE integration
2. **Source Generators**: Compile-time code generation for performance
3. **GitHub Actions**: Native CI/CD integration with GitHub
4. **PowerShell/Bash Scripts**: Cross-platform automation
5. **BenchmarkDotNet**: Industry-standard performance testing

### Performance Considerations

1. **Incremental Builds**: Only rebuild changed components
2. **Parallel Compilation**: Maximize CPU utilization
3. **Caching**: Package and artifact caching
4. **Zero-Allocation Design**: Minimize runtime allocations
5. **Native Optimization**: SQLite compiled with -O3 optimizations

### Quality Assurance

1. **Automated Testing**: Comprehensive test coverage
2. **Performance Regression**: Continuous monitoring
3. **Memory Safety**: Valgrind integration
4. **Security Scanning**: Automated vulnerability detection
5. **Binary Compatibility**: API compatibility validation

This build system is designed to be robust, maintainable, and scalable for the long-term development of SharpQLite.