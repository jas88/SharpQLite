# SharpQLite.Native Implementation Details

## Overview

This document describes the implementation of the SharpQLite.Native binary compatibility layer for SQLite C API. The layer provides a thin, efficient wrapper around the native SQLite library while maintaining exact binary compatibility.

## Architecture

The implementation is organized into several key components:

### 1. Core Structure Files

- **Structures.cs**: Binary-compatible struct layouts for SQLite opaque handles
- **Constants.cs**: All SQLite constants, flags, and limits
- **ResultCodes.cs**: SQLite result codes and error handling utilities
- **SqliteApi.cs**: P/Invoke declarations for all SQLite C API functions

### 2. String Marshaling

- **StringMarshaling.cs**: Efficient UTF-8/UTF-16 string marshaling with memory pooling
- Handles null-terminated strings common in C APIs
- Provides RAII patterns for temporary string handles
- Supports both managed-to-native and native-to-managed conversions

### 3. Callback System

- **Callbacks.cs**: Complete callback delegate definitions
- **UserDataManager**: Safe handling of user data pointers with GCHandle management
- Supports all SQLite callback types (exec, trace, busy, progress, commit, rollback, update, authorizer, etc.)

### 4. Safe Wrapper Classes

- **SafeWrappers.cs**: High-level managed wrappers for SQLite objects
- **SqliteDatabase**: Database connection management with Memory<T>/Span<T> APIs
- **SqliteStatement**: Prepared statement handling with parameter binding and value retrieval
- **SqliteException**: Strongly typed exception for SQLite errors

### 5. Resource Management

- **ResourceManagement.cs**: RAII patterns and resource pooling
- **SafeResourceHolder**: Thread-safe resource container
- **Various handle types**: Automatic cleanup for SQLite objects
- **ConnectionPool**: Database connection pooling for high-performance scenarios

### 6. Main API

- **SharpQLite.Native.cs**: Public API surface and entry point
- **AssemblyInitializer**: Assembly-level initialization
- **MemoryUsageStats**: Memory usage monitoring

## Key Design Principles

### 1. Binary Compatibility

All P/Invoke declarations use exact C calling conventions:
- `CallingConvention.Cdecl` for all SQLite functions
- Proper parameter marshaling with `[MarshalAs]` attributes
- IntPtr usage for opaque handles to maintain binary compatibility

### 2. Performance Optimization

- **Memory<T>/Span<T> APIs**: Zero-copy operations for large data
- **Array Pooling**: Automatic pooling for temporary buffers
- **RAII Patterns**: Deterministic cleanup without GC pressure
- **Minimal Abstraction**: Thin layer over P/Invoke calls

### 3. Type Safety

- Strongly typed wrappers for SQLite concepts
- Generic `GetValue<T>()` methods with comprehensive type support
- Safe handle patterns prevent use-after-free errors
- Comprehensive error handling with custom exceptions

### 4. Resource Management

- IDisposable implementation for all SQLite objects
- Automatic cleanup with `using` statements
- Safe finalization patterns
- Connection pooling for reuse scenarios

## Supported SQLite Features

### Database Operations
- Open/close database connections (UTF-8 and UTF-16)
- Connection configuration and limits
- Error handling and status reporting
- Transaction control

### Prepared Statements
- Statement preparation (v2, v3) with flags
- Parameter binding (all types: int, int64, double, text, blob, zeroblob)
- Value retrieval with Memory<T>/Span<T> support
- Statement status monitoring

### Memory Management
- SQLite memory allocation functions
- Memory usage statistics
- Soft heap limits
- Memory pressure handling

### Callback System
- All SQLite callback types
- Safe user data management
- Delegate lifetime handling
- Thread-safe callback registration

### Advanced Features
- Backup operations
- Blob incremental I/O
- WAL (Write-Ahead Logging) support
- Extension loading
- Custom functions and collations

## API Examples

### Basic Database Operations

```csharp
using var db = SqliteDatabase.Open("test.db");
db.ExecuteNonQuery("CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT)");
```

### Parameter Binding with Types

```csharp
using var stmt = db.Prepare("INSERT INTO users (id, name, data, created) VALUES (?, ?, ?, ?");
stmt.BindInt64(1, 123);
stmt.BindText(2, "John Doe");
stmt.BindBlob(3, File.ReadAllBytes("photo.jpg"));
stmt.BindDouble(4, DateTime.UtcNow.ToOADate());
stmt.Step();
```

### Memory-Efficient Value Retrieval

```csharp
using var stmt = db.Prepare("SELECT data FROM files WHERE id = ?");
stmt.BindInt(1, fileId);
if (stmt.Step() == ResultCodes.SQLITE_ROW)
{
    // Zero-copy access to large binary data
    var dataSpan = stmt.GetValue<ReadOnlySpan<byte>>(0);
    ProcessData(dataSpan);

    // Or get a managed copy
    var dataArray = stmt.GetValue<byte[]>(0);
}
```

### Error Handling

```csharp
try
{
    using var db = SqliteDatabase.Open("/invalid/path.db");
}
catch (SqliteException ex)
{
    Console.WriteLine($"Error {ex.ResultCode}: {ex.Message}");
    // ResultCode contains the SQLite error code
    // Message contains the human-readable error message
}
```

### Connection Pooling

```csharp
using var pool = new ConnectionPool("connection_string.db", maxConnections: 10);
using var db = pool.GetConnection();
try
{
    // Use database connection
}
finally
{
    pool.ReturnConnection(db);
}
```

## Memory Management Strategy

### 1. Native Memory

- SQLite allocates memory using its own allocator
- All memory returned from SQLite is properly freed
- RAII handles ensure cleanup even on exceptions

### 2. Managed Memory

- Array pooling reduces GC pressure for temporary buffers
- Span<T> and Memory<T> enable zero-copy operations
- IDisposable pattern ensures deterministic cleanup

### 3. String Handling

- UTF-8 conversion with pooled buffers
- Automatic null-termination for C API compatibility
- RAII handles for temporary native strings

## Thread Safety

- SQLite can be compiled with thread safety (SQLITE_THREADSAFE=1)
- Each thread should use its own database connection
- Connection pooling provides safe connection sharing
- Callback user data is properly isolated between threads

## Performance Characteristics

### 1. P/Invoke Overhead

- Minimal function call overhead
- Direct memory access where possible
- Batch operations for bulk data transfer

### 2. Memory Usage

- Efficient string marshaling with pooling
- No unnecessary copies of large data
- Predictable memory usage patterns

### 3. CPU Usage

- Minimal abstraction layer overhead
- Direct SQLite API calls
- Optimized for high-frequency operations

## Compatibility Notes

### SQLite Version

- Designed for SQLite 3.51.0.0 and later
- Backward compatible with older versions where possible
- Feature detection for newer SQLite capabilities

### .NET Versions

- Targets .NET 9.0 and .NET Standard 2.0
- Native AOT compatible for .NET 9.0
- Trimming and linking compatible

### Platform Support

- Windows (x64, ARM64)
- Linux (x64, ARM64)
- macOS (x64, ARM64)
- Any platform where SQLite is available

## Future Extensions

The architecture supports easy addition of:

1. **Additional SQLite Features**: Virtual tables, custom functions, FTS extensions
2. **Performance Optimizations**: More sophisticated caching, pre-compilation
3. **Monitoring and Diagnostics**: Enhanced performance metrics, tracing
4. **Async APIs**: Task-based async operations where appropriate
5. **Cross-Platform Optimizations**: Platform-specific optimizations

## Testing Strategy

1. **Unit Tests**: Individual component testing
2. **Integration Tests**: Full API coverage testing
3. **Performance Tests**: Benchmarking against native SQLite
4. **Memory Tests**: Leak detection and pressure testing
5. **Thread Tests**: Concurrent access validation

This implementation provides a solid foundation for a pure C# SQLite implementation while maintaining full compatibility with the native SQLite library.