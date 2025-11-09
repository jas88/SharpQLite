# SharpQLite - A Modern C# Implementation of SQLite

## Overview

SharpQLite is a comprehensive C# implementation of SQLite that provides binary compatibility and behavioral correctness with the original C library. This project features a modern, Memory/Span-first architecture that leverages the latest .NET capabilities for optimal performance and memory efficiency.

## Key Features

- **Full SQLite Compatibility**: Complete API compatibility with SQLite 3.51.0.0
- **Memory/Span-First Design**: Optimized for modern .NET memory management
- **High Performance**: Benchmarks comparable to C implementation
- **Cross-Platform**: Supports Windows, Linux, and macOS
- **Comprehensive Testing**: Extensive test suite ensuring correctness and compatibility

## Architecture

### Project Structure

```
SharpQLite/
├── src/                          # Source code
│   ├── SharpQLite.Core/          # Core library implementation
│   ├── SharpQLite.Native/         # Native interop layer
│   └── SharpQLite.CLI/           # Command-line interface
├── tests/                        # Test projects
│   ├── SharpQLite.TestFramework/  # Test utilities and framework
│   ├── SharpQLite.Tests/         # Unit tests
│   ├── SharpQLite.IntegrationTests/ # Integration tests
│   ├── SharpQLite.CompatibilityTests/ # Compatibility tests
│   ├── SharpQLite.PerformanceTests/ # Performance tests
│   ├── SharpQLite.MemoryTests/   # Memory leak detection tests
│   └── SharpQLite.BinaryTests/   # Binary compatibility tests
├── benchmarks/                   # Performance benchmarks
│   └── SharpQLite.Benchmarks/    # BenchmarkDotNet benchmarks
├── test-data/                    # Test data and fixtures
│   ├── sql/                      # SQL test scripts
│   ├── databases/               # Sample databases
│   └── compatibility/           # C reference implementation
├── scripts/                      # Build and test scripts
│   ├── run-tests.sh             # Linux/macOS test runner
│   └── run-tests.ps1            # Windows test runner
├── docs/                        # Documentation
│   └── test-framework.md        # Test framework documentation
├── .github/workflows/           # CI/CD workflows
│   └── test.yml                 # GitHub Actions test workflow
└── sqlite-src-3510000/          # SQLite source reference
```

## Test Framework

SharpQLite includes a comprehensive test framework designed to ensure both binary compatibility and behavioral correctness with the C SQLite library.

### Test Categories

1. **Unit Tests**: Individual component testing with high code coverage
2. **Integration Tests**: End-to-end scenario testing
3. **Compatibility Tests**: C# vs C SQLite behavior validation
4. **Performance Tests**: Benchmarking and regression detection
5. **Memory Tests**: Memory leak detection and resource management
6. **Binary Tests**: File format and binary compatibility

### Core Framework Components

#### TestDatabaseFactory
Provides factory methods for creating test databases with various configurations:

```csharp
// Create in-memory database
using var db = factory.CreateInMemoryDatabase();

// Create temporary file database
using var tempDb = factory.CreateTempDatabase();

// Create WAL mode database
using var walDb = factory.CreateWalDatabase();

// Create memory-constrained database
using var constrainedDb = factory.CreateMemoryConstrainedDatabase(cacheSizeKB: 64);
```

#### PerformanceMeasurement
Comprehensive performance measurement and analysis:

```csharp
using var measurement = new PerformanceMeasurement();
measurement.Start();

var result = await measurement.MeasureAsync(async () =>
{
    // Code to measure
    await SomeOperation();
}, "Test Operation");

var benchmark = await measurement.BenchmarkAsync(
    () => SomeOperation(),
    iterations: 100
);
```

#### CompatibilityTester
Compatibility testing between C# and C implementations:

```csharp
using var tester = new CompatibilityTester();

// Run all compatibility tests
var report = await tester.RunAllTestsAsync();

// Run specific test categories
var apiResult = await tester.TestApiCompatibilityAsync();
var sqlResult = await tester.TestSqlCompatibilityAsync();
```

#### MemoryLeakDetector
Advanced memory leak detection and analysis:

```csharp
using var detector = new MemoryLeakDetector();

// Run memory leak test
var leakResult = await detector.TestForLeaksAsync(
    () => SomeOperation(),
    iterations: 100
);

// Generate memory analysis report
var report = detector.GenerateReport();
```

## Quick Start

### Prerequisites

- .NET 8.0 SDK or later
- Git

### Building the Project

```bash
# Clone the repository
git clone https://github.com/your-repo/SharpQLite.git
cd SharpQLite

# Restore dependencies
dotnet restore

# Build the solution
dotnet build --configuration Release
```

### Running Tests

```bash
# Run all tests
./scripts/run-tests.sh

# Run specific test categories
./scripts/run-tests.sh -u -i  # Unit and integration tests only
./scripts/run-tests.sh -p      # Performance tests only
./scripts/run-tests.sh -b      # Compatibility tests only

# Windows PowerShell
.\scripts\run-tests.ps1 -All
```

### Test Framework Usage

```csharp
using SharpQLite.TestFramework;

// Create test database factory
using var factory = new TestDatabaseFactory();
using var database = factory.CreateInMemoryDatabase();

// Execute SQL and validate
await database.ExecuteSqlAsync("CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT)");
await database.ExecuteSqlAsync("INSERT INTO users (name) VALUES ('Alice')");

// Query data
var results = await database.QueryAsync("SELECT * FROM users");
```

## Running Tests Locally

**Linux/macOS:**
```bash
# Run all tests with default configuration
./scripts/run-tests.sh

# Run with specific configuration
./scripts/run-tests.sh -c Debug -u -i

# Generate test report only
./scripts/run-tests.sh -r

# Cleanup old test results
./scripts/run-tests.sh --cleanup
```

**Windows PowerShell:**
```powershell
# Run all tests
.\scripts\run-tests.ps1

# Run specific test types
.\scripts\run-tests.ps1 -Unit -Integration -Compatibility

# Debug configuration
.\scripts\run-tests.ps1 -Config Debug
```

## Test Data and Fixtures

The framework includes comprehensive test data:

### SQL Test Scripts
- `test-data/sql/basic-operations.sql` - Basic CRUD operations
- `test-data/sql/edge-cases.sql` - Edge cases and boundary conditions
- `test-data/sql/compatibility.sql` - Cross-platform compatibility

### C Reference Implementation
- `test-data/compatibility/c-reference-impl.c` - Reference C implementation

### Sample Databases
- Various SQLite database files in different states
- Different SQLite versions and configurations

## CI/CD Integration

The GitHub Actions workflow automatically runs tests on:

- Push to main/develop branches
- Pull requests
- Daily schedule (2 AM UTC)
- Manual workflow dispatch

### Features

- **Multi-platform**: Ubuntu, Windows, macOS
- **Multiple test categories**: Unit, integration, compatibility, performance
- **Artifact collection**: Test results, coverage reports, benchmarks
- **PR reporting**: Automated test status comments
- **Performance tracking**: Benchmark results and regression detection

## Performance and Memory Testing

### Performance Measurement
```csharp
using var measurement = new PerformanceMeasurement();
measurement.Start();

var result = await measurement.MeasureAsync(async () =>
{
    await database.ExecuteSqlAsync("SELECT * FROM large_table");
});

Console.WriteLine($"Duration: {result.Duration.TotalMilliseconds}ms");
Console.WriteLine($"Memory Delta: {result.MemoryDelta / 1024}KB");
```

### Memory Leak Detection
```csharp
using var detector = new MemoryLeakDetector();

var result = await detector.TestForLeaksAsync(async () =>
{
    using var db = factory.CreateTempDatabase();
    await db.ExecuteSqlAsync("CREATE TABLE test (id INTEGER)");
    await db.ExecuteSqlAsync("INSERT INTO test VALUES (1)");
}, iterations: 100);

Console.WriteLine($"Memory leaks detected: {result.HasLeaks}");
```

## Compatibility Testing

The framework ensures C# implementation matches C behavior:

```csharp
using var tester = new CompatibilityTester();

// Run comprehensive compatibility test suite
var report = await tester.RunAllTestsAsync();

Console.WriteLine($"Compatibility Tests: {report.PassedTests}/{report.TotalTests} passed");
Console.WriteLine($"Pass Rate: {report.PassRate:F1}%");

// Save detailed report
report.SaveToFile("compatibility-report.json");
```

## Best Practices

### Test Organization
1. **Keep tests focused** - Each test validates one specific behavior
2. **Use descriptive names** - Test names clearly indicate what they validate
3. **Arrange-Act-Assert pattern** - Structure tests clearly
4. **Use test data factories** - Generate test data programmatically
5. **Avoid test interdependence** - Each test should be independent

### Performance Testing
1. **Use appropriate database configurations** for performance tests
2. **Warm up the JIT compiler** before measuring
3. **Run multiple iterations** for statistical significance
4. **Consider environmental factors** (CPU, memory, disk I/O)
5. **Establish baseline measurements** for regression detection

### Memory Testing
1. **Force garbage collection** before and after memory measurements
2. **Use appropriate iteration counts** to detect leaks
3. **Test both short-lived and long-lived scenarios**
4. **Consider memory fragmentation** in addition to total usage
5. **Test under memory pressure** conditions

## Documentation

- **[Test Framework Documentation](docs/test-framework.md)**: Comprehensive guide to the testing infrastructure
- **[API Documentation](https://your-repo.github.io/SharpQLite/)**: Detailed API reference
- **[Examples](examples/)**: Code examples and usage patterns

## Contributing

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/amazing-feature`)
3. Commit your changes (`git commit -m 'Add amazing feature'`)
4. Push to the branch (`git push origin feature/amazing-feature`)
5. Open a Pull Request

### Testing Requirements

All changes must pass the full test suite:

- Unit tests must pass
- Integration tests must pass
- Compatibility tests must pass
- Performance benchmarks must not regress
- Memory tests must not show leaks

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Acknowledgments

- **SQLite Team**: For the excellent SQLite database engine
- **.NET Foundation**: For the outstanding .NET platform
- **Contributors**: All developers who have contributed to this project

## Support

- **Issues**: Report bugs and request features via [GitHub Issues](https://github.com/your-repo/SharpQLite/issues)
- **Discussions**: Join our [GitHub Discussions](https://github.com/your-repo/SharpQLite/discussions)
- **Documentation**: Check the [docs](docs/) folder for detailed documentation

---

**Note**: This comprehensive test framework ensures that SharpQLite maintains high quality, performance, and compatibility with the original SQLite implementation throughout its development lifecycle. The framework supports both unit testing of individual components and integration testing of complete scenarios, with special emphasis on validating compatibility between the C# and C implementations.