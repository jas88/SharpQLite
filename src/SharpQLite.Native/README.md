# SharpQLite.Native

A thin, efficient binary compatibility layer for SQLite C API that provides P/Invoke wrappers with proper calling conventions, string marshaling, and safe wrapper classes.

## Features

- **Binary Compatibility**: Maintains exact binary compatibility with the original SQLite C library
- **Efficient String Marshaling**: UTF-8/UTF-16 encoding with pooled memory allocation
- **Safe Wrappers**: Memory<T>/Span<T> based APIs with proper resource management
- **Callback Support**: Comprehensive callback system with user data management
- **RAII Patterns**: Automatic cleanup and resource management
- **Performance Optimized**: Minimal overhead with direct P/Invoke calls

## Quick Start

```csharp
using SharpQLite.Native;

// Open a database connection
using var db = SqliteDatabase.Open("example.db");

// Execute a simple query
db.ExecuteNonQuery("CREATE TABLE IF NOT EXISTS users (id INTEGER PRIMARY KEY, name TEXT)");

// Insert data with parameters
using var stmt = db.Prepare("INSERT INTO users (name) VALUES (?)");
stmt.BindText(1, "John Doe");
stmt.Step();

// Query data
using var selectStmt = db.Prepare("SELECT id, name FROM users");
while (selectStmt.Step() == ResultCodes.SQLITE_ROW)
{
    var id = selectStmt.GetValue<int>(0);
    var name = selectStmt.GetValue<string>(1);
    Console.WriteLine($"ID: {id}, Name: {name}");
}
```

## Core Components

### 1. Database Operations

```csharp
// Open database with specific flags
var db = SqliteDatabase.Open("database.db",
    Constants.SQLITE_OPEN_READWRITE | Constants.SQLITE_OPEN_CREATE);

// Get database information
Console.WriteLine($"SQLite Version: {SqliteDatabase.LibraryVersion}");
Console.WriteLine($"Last Error: {db.LastErrorMessage}");
Console.WriteLine($"Changes: {db.Changes}");
Console.WriteLine($"Last Insert Row ID: {db.LastInsertRowId}");
```

### 2. Prepared Statements

```csharp
// Prepare a statement
using var stmt = db.Prepare("SELECT * FROM users WHERE age > ?");

// Bind parameters
stmt.BindInt(1, 18);

// Execute and process results
while (stmt.Step() == ResultCodes.SQLITE_ROW)
{
    var id = stmt.GetInt64(0);
    var name = stmt.GetString(1);
    var age = stmt.GetInt(2);

    // Or use generic GetValue<T> method
    var blobData = stmt.GetValue<byte[]>(3);
    var readOnlySpan = stmt.GetValue<ReadOnlySpan<byte>>(4);
}
```

### 3. Memory-Efficient Operations

```csharp
// Work with large binary data efficiently
using var stmt = db.Prepare("INSERT INTO files (name, data) VALUES (?, ?)");
stmt.BindText(1, "large_file.bin");

// Using Span<byte> for zero-copy operations
var fileData = File.ReadAllBytes("large_file.bin");
stmt.BindBlob(2, fileData.AsSpan());
stmt.Step();
```

### 4. String Marshaling

```csharp
// UTF-8 string handling (default)
stmt.BindText(1, "Hello World"); // Automatically converted to UTF-8

// UTF-16 string handling
var utf16Stmt = db.PrepareUtf16("SELECT * FROM таблица WHERE имя = ?");
utf16Stmt.BindText(1, "Привет мир"); // Handles UTF-16 properly

// Manual string marshaling for performance
using var utf8Handle = new StringMarshaling.Utf8StringHandle(text);
// Use utf8Handle.Pointer directly with P/Invoke calls
```

### 5. Callbacks and User Data

```csharp
// Set up progress handler
var progressCallback = new Callbacks.ProgressCallback(userData => {
    Console.WriteLine("Query in progress...");
    return 0; // Continue
});

var userDataHandle = UserDataManager.StoreUserData(this);
SqliteApi.sqlite3_progress_handler(db.Handle, 1000,
    Marshal.GetFunctionPointerForDelegate(progressCallback),
    userDataHandle);

// Don't forget to clean up
UserDataManager.FreeUserData(userDataHandle);
```

### 6. Resource Management

```csharp
// RAII patterns for automatic cleanup
using var connection = SqliteDatabase.Open("test.db");
using var statement = connection.Prepare("SELECT * FROM users");

// Resource pools for connections
using var pool = new ConnectionPool("connection_string.db", maxConnections: 5);

using var db = pool.GetConnection();
try
{
    // Use connection
}
finally
{
    pool.ReturnConnection(db);
}
```

## Advanced Features

### Memory Management

```csharp
// Monitor memory usage
var stats = SharpQLiteNative.GetMemoryUsageStats();
Console.WriteLine($"Memory used: {stats.Used} bytes");
Console.WriteLine($"High water mark: {stats.HighWater} bytes");

// Set memory limits
SharpQLiteNative.SetSoftHeapLimit(100 * 1024 * 1024); // 100MB

// Manual memory allocation
var ptr = SharpQLiteNative.AllocateMemory(1024);
try
{
    // Use allocated memory
}
finally
{
    SharpQLiteNative.FreeMemory(ptr);
}
```

### Error Handling

```csharp
try
{
    var db = SqliteDatabase.Open("/invalid/path/db.sqlite");
}
catch (SqliteException ex)
{
    Console.WriteLine($"SQLite Error {ex.ResultCode}: {ex.Message}");
    Console.WriteLine($"Description: {ResultCodes.GetResultCodeDescription(ex.ResultCode)}");
}
```

### Thread Safety

```csharp
// SQLite is thread-safe when compiled with SQLITE_THREADSAFE=1
if (SharpQLiteNative.IsThreadSafe)
{
    Console.WriteLine("SQLite is thread-safe");

    // Each thread should use its own connection
    Parallel.For(0, 10, i => {
        using var db = SqliteDatabase.Open("thread_test.db");
        db.ExecuteNonQuery($"INSERT INTO test (value) VALUES ({i})");
    });
}
```

## Performance Considerations

1. **Use Span<T> and Memory<T>**: These provide zero-copy operations for large data
2. **Reuse Prepared Statements**: Prepare once, execute many times
3. **Connection Pooling**: Reuse database connections when possible
4. **Batch Operations**: Use transactions for multiple operations
5. **Memory Pooling**: The library automatically pools array buffers for string operations

## API Coverage

This layer provides comprehensive coverage of the SQLite C API, including:

- Database connection management
- Prepared statement operations
- Parameter binding
- Value retrieval
- Transaction control
- Blob operations
- Backup operations
- Callback system
- Memory management
- Configuration and status

## Compatibility

- **Target Frameworks**: .NET 8.0, .NET Standard 2.0
- **Native Library**: Requires `sqlite3.dll` (Windows), `libsqlite3.so` (Linux), or `libsqlite3.dylib` (macOS)
- **SQLite Version**: Compatible with SQLite 3.51.0.0 and later

## Architecture

The binary compatibility layer is designed with these principles:

1. **Thin Abstraction**: Minimal overhead over direct P/Invoke calls
2. **Type Safety**: Strongly typed wrappers for SQLite concepts
3. **Resource Safety**: RAII patterns prevent resource leaks
4. **Performance**: Memory<T>/Span<T> support for high-performance scenarios
5. **Extensibility**: Easy to add new SQLite features as they become available

## Error Codes

All SQLite result codes are available through the `ResultCodes` class:

```csharp
// Common result codes
const int SQLITE_OK = 0;           // Success
const int SQLITE_ROW = 100;        // Another row ready
const int SQLITE_DONE = 101;       // Execution finished
const int SQLITE_ERROR = 1;        // Generic error
const int SQLITE_BUSY = 5;         // Database locked
const int SQLITE_CONSTRAINT = 19;  // Constraint violation

// Extended result codes (when enabled)
const int SQLITE_ERROR_MISSING_COLLSEQ = (SQLITE_ERROR | (1 << 8));
const int SQLITE_IOERR_READ = (SQLITE_IOERR | (1 << 8));
```

## Contributing

This is a low-level binary compatibility layer. When contributing:

1. Maintain binary compatibility with the SQLite C API
2. Preserve performance characteristics
3. Add comprehensive error handling
4. Include thorough documentation
5. Test with different SQLite versions
6. Ensure thread safety where applicable

## License

This project is licensed under the MIT License.