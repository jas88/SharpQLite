# SharpQLite Test Framework Documentation

## Overview

The SharpQLite Test Framework is a comprehensive testing infrastructure designed to ensure both binary compatibility and behavioral correctness between the C# implementation and the original C SQLite library. The framework provides multiple layers of testing, from unit tests to full compatibility validation.

## Architecture

### Test Categories

1. **Unit Tests** (`tests/SharpQLite.Tests`)
   - Individual component testing
   - Fast, isolated tests
   - Mock implementations for dependencies
   - High code coverage requirements

2. **Integration Tests** (`tests/SharpQLite.IntegrationTests`)
   - End-to-end scenario testing
   - Database integration testing
   - Cross-component interaction validation

3. **Compatibility Tests** (`tests/SharpQLite.CompatibilityTests`)
   - C# vs C SQLite behavior validation
   - API signature verification
   - Error code consistency checking
   - Binary compatibility verification

4. **Performance Tests** (`tests/SharpQLite.PerformanceTests`)
   - Performance benchmarking
   - Memory usage validation
   - Regression detection
   - Baseline tracking

5. **Memory Leak Tests** (`tests/SharpQLite.MemoryTests`)
   - Memory leak detection
   - Resource cleanup validation
   - Long-running operation testing
   - Memory pressure testing

6. **Binary Tests** (`tests/SharpQLite.BinaryTests`)
   - Binary format compatibility
   - Database file validation
   - Cross-platform compatibility
   - Version compatibility testing

### Core Framework Components

#### TestDatabaseFactory
Located in `SharpQLite.TestFramework/TestDatabaseFactory.cs`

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

// Create performance-optimized database
using var perfDb = factory.CreatePerformanceDatabase();
```

#### PerformanceMeasurement
Located in `SharpQLite.TestFramework/PerformanceMeasurement.cs`

Provides comprehensive performance measurement and analysis:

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
    iterations: 100,
    operationName: "Benchmark Test"
);
```

#### CompatibilityTester
Located in `SharpQLite.TestFramework/CompatibilityTester.cs`

Provides comprehensive compatibility testing between C# and C implementations:

```csharp
using var tester = new CompatibilityTester();

// Run all compatibility tests
var report = await tester.RunAllTestsAsync();

// Run specific test categories
var apiResult = await tester.TestApiCompatibilityAsync();
var sqlResult = await tester.TestSqlCompatibilityAsync();
var errorResult = await tester.TestErrorCodeCompatibilityAsync();
```

#### MemoryLeakDetector
Located in `SharpQLite.TestFramework/MemoryLeakDetector.cs`

Provides advanced memory leak detection and analysis:

```csharp
using var detector = new MemoryLeakDetector();

// Start monitoring
detector.StartMonitoring(TimeSpan.FromMilliseconds(100));

// Run memory leak test
var leakResult = await detector.TestForLeaksAsync(
    () => SomeOperation(),
    iterations: 10
);

// Generate memory analysis report
var report = detector.GenerateReport();
```

#### TestDataGenerator
Located in `SharpQLite.TestFramework/TestDataGenerator.cs`

Provides test data generation for various scenarios:

```csharp
var generator = new TestDataGenerator();

// Generate sample dataset
var sampleData = await generator.GenerateSampleDataSet(rowCount: 1000);

// Generate edge case data
var edgeCaseData = await generator.GenerateEdgeCaseDataSet();

// Generate performance test data
var perfData = await generator.GeneratePerformanceDataSet(sizeMB: 100);

// Generate SQL test scripts
var basicScript = await generator.GenerateTestScript("basic");
```

## Usage Guide

### Running Tests

#### Local Development

**PowerShell (Windows):**
```powershell
# Run all tests
.\scripts\run-tests.ps1

# Run specific test categories
.\scripts\run-tests.ps1 -Unit -Integration

# Run with Debug configuration
.\scripts\run-tests.ps1 -Config Debug

# Run performance tests only
.\scripts\run-tests.ps1 -Performance

# Generate report only
.\scripts\run-tests.ps1 -Report

# Cleanup old results
.\scripts\run-tests.ps1 -Cleanup
```

**Bash (Linux/macOS):**
```bash
# Run all tests
./scripts/run-tests.sh

# Run specific test categories
./scripts/run-tests.sh -u -i

# Run with Debug configuration
./scripts/run-tests.sh -c Debug

# Run performance tests only
./scripts/run-tests.sh -p

# Generate report only
./scripts/run-tests.sh -r

# Cleanup old results
./scripts/run-tests.sh --cleanup
```

#### Continuous Integration

The GitHub Actions workflow (`.github/workflows/test.yml`) automatically runs tests on:

- Push to main/develop branches
- Pull requests
- Daily schedule (2 AM UTC)
- Manual workflow dispatch

### Writing Tests

#### Unit Tests

```csharp
public class DatabaseTests
{
    private readonly TestDatabaseFactory _factory;

    public DatabaseTests()
    {
        _factory = new TestDatabaseFactory();
    }

    [Fact]
    public async Task CreateDatabase_ShouldSucceed()
    {
        // Arrange
        using var database = _factory.CreateInMemoryDatabase();

        // Act
        var result = await database.ExecuteSqlAsync("SELECT 1");

        // Assert
        result.Should().NotBeNull();
    }
}
```

#### Compatibility Tests

```csharp
public class ApiCompatibilityTests
{
    [Fact]
    public async Task OpenDatabase_ShouldMatchCImplementation()
    {
        // Arrange
        using var tester = new CompatibilityTester();

        // Act
        var result = await tester.TestApiCompatibilityAsync();

        // Assert
        result.Success.Should().BeTrue();
    }
}
```

#### Performance Tests

```csharp
public class QueryPerformanceTests
{
    [Fact]
    public async Task SelectQuery_ShouldMeetPerformanceThreshold()
    {
        // Arrange
        using var measurement = new PerformanceMeasurement();
        using var db = _factory.CreatePerformanceDatabase();

        // Act
        var result = await measurement.MeasureAsync(async () =>
        {
            await db.QueryAsync("SELECT * FROM large_table WHERE id > 1000");
        });

        // Assert
        result.Duration.Should().BeLessThan(TimeSpan.FromMilliseconds(100));
    }
}
```

#### Memory Tests

```csharp
public class MemoryLeakTests
{
    [Fact]
    public async Task RepeatedOperations_ShouldNotLeakMemory()
    {
        // Arrange
        using var detector = new MemoryLeakDetector();

        // Act
        var result = await detector.TestForLeaksAsync(async () =>
        {
            using var db = _factory.CreateTempDatabase();
            await db.ExecuteSqlAsync("CREATE TABLE test (id INTEGER)");
            await db.ExecuteSqlAsync("INSERT INTO test VALUES (1)");
        }, iterations: 100);

        // Assert
        result.HasLeaks.Should().BeFalse();
    }
}
```

### Test Data

#### SQL Test Scripts

Located in `test-data/sql/`:

- `basic-operations.sql` - Basic CRUD operations and constraints
- `edge-cases.sql` - Edge cases, NULL handling, Unicode, large values
- `performance.sql` - Performance testing scenarios
- `compatibility.sql` - Cross-platform compatibility tests

#### C Reference Implementation

Located in `test-data/compatibility/c-reference-impl.c`:

Provides reference C implementation for compatibility validation.

#### Sample Databases

Located in `test-data/databases/`:

- Various SQLite database files in different states
- Different SQLite versions
- Various page sizes and configurations

## Configuration

### Database Configurations

```csharp
// In-memory configuration
var inMemoryConfig = DatabaseConfiguration.InMemory;

// Performance configuration
var perfConfig = new DatabaseConfiguration
{
    JournalMode = "WAL",
    Synchronous = "OFF",
    CacheSize = -64000, // 64MB
    MmapSize = 268435456 // 256MB
};

// Memory-constrained configuration
var constrainedConfig = new DatabaseConfiguration
{
    CacheSize = -64, // 64KB
    MmapSize = 0, // Disabled
    Synchronous = "OFF"
};
```

### Test Framework Settings

```csharp
// Configure test database factory
var factory = new TestDatabaseFactory(logger)
{
    // Custom configuration options
};

// Configure performance measurement
var measurement = new PerformanceMeasurement(logger)
{
    // Custom measurement settings
};

// Configure memory leak detection
var detector = new MemoryLeakDetector(logger)
{
    // Custom detection settings
};
```

## Best Practices

### Test Organization

1. **Keep tests focused** - Each test should validate one specific behavior
2. **Use descriptive names** - Test names should clearly indicate what they validate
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

### Compatibility Testing

1. **Test all public APIs** against C implementation
2. **Validate error codes and messages**
3. **Test edge cases and boundary conditions**
4. **Verify data type handling**
5. **Test transaction behavior** and isolation levels

## Troubleshooting

### Common Issues

1. **Test failures due to timing** - Use appropriate timeouts and delays
2. **File permission issues** - Ensure test directories are writable
3. **Resource cleanup** - Implement proper IDisposable patterns
4. **Platform differences** - Account for OS-specific behaviors
5. **SQLite version differences** - Test against target SQLite versions

### Debugging

1. **Enable detailed logging** in test framework
2. **Use test output files** for analysis
3. **Run tests individually** to isolate issues
4. **Use memory profilers** for memory-related issues
5. **Check SQLite error messages** for compatibility issues

## Extending the Framework

### Adding New Test Types

1. Create new test project
2. Add to solution configuration
3. Implement test framework base classes
4. Update test runners
5. Add CI/CD configuration

### Custom Test Utilities

1. Extend `TestDatabaseFactory` for new database types
2. Create custom measurement classes for specific metrics
3. Add new data generators for specialized test scenarios
4. Implement custom assertion helpers for domain-specific validation

### Integration with External Tools

1. **Code coverage** - Integrated with Coverlet/Codecov
2. **Static analysis** - Can be integrated with SonarQube
3. **Performance monitoring** - Can integrate with APM tools
4. **Test reporting** - Can integrate with test management systems

## Maintenance

### Regular Tasks

1. **Update test data** to reflect new features
2. **Review and update baselines** for performance tests
3. **Clean up old test results** and artifacts
4. **Update dependencies** and test frameworks
5. **Review and improve test coverage**

### Monitoring

1. **Monitor test execution times** for performance regressions
2. **Track test failure rates** and patterns
3. **Monitor memory usage** in test runs
4. **Review CI/CD pipeline performance**
5. **Analyze test result trends** over time

This comprehensive test framework ensures that SharpQLite maintains high quality, performance, and compatibility with the original SQLite implementation throughout its development lifecycle.