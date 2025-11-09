# SharpQLite Foundational Data Structures

This document describes the foundational data structures that have been created for SharpQLite using a Memory/Span-first approach, translating the core SQLite C structures to safe C# equivalents.

## Overview

SharpQLite implements SQLite's core components using modern C# patterns, focusing on safety, performance, and memory efficiency. The structures are organized into namespaces that mirror SQLite's modular architecture while providing idiomatic C# interfaces.

## Core Architecture

### Base Types and Constants (`BaseTypes.cs`)

The foundation provides essential types and constants:

- **Constants**: SQLite-specific constants (page sizes, file format, etc.)
- **Pgno**: Page number type with safety checks and comparison operators
- **PageOffset**: Offset within a page with bounds checking
- **PageType**: Enumeration of SQLite page types (interior/leaf, table/index)
- **BTreeFlags**: Flags for B-tree operations
- **AutoVacuumMode**: Auto-vacuum configuration options

### BTree Namespace (`BTree/`)

The BTree namespace implements SQLite's B-tree data structure using Memory/Span patterns:

#### Core Structures

1. **BTreePage** (`BTreePage.cs`)
   - Safe wrapper for database pages using `ReadOnlyMemory<byte>`
   - Provides bounds-checked access to page data
   - Includes cell pointer array management
   - Implements page validation and free space tracking

2. **BtCursor** (`BtCursor.cs`)
   - High-performance cursor for navigating B-trees
   - Immutable design with position tracking
   - Supports binary search operations
   - Provides safe key/payload extraction

3. **BtShared** (`BtShared.cs`)
   - Thread-safe shared B-tree state
   - Page cache management with configurable limits
   - Statistics and monitoring capabilities
   - Connection pooling support

#### Supporting Types

- **BTreeTypes.cs**: Enums, flags, and helper types for B-tree operations
- **CellPointer**: Type-safe cell pointer management
- **PayloadSize**: Size calculations with overflow handling

### Pager Namespace (`Pager/`)

The Pager namespace implements SQLite's page cache and transaction management:

#### Core Structures

1. **Pager** (`Pager.cs`)
   - Page cache with configurable sizing
   - Transaction management (read/write)
   - Journal handling (DELETE, PERSIST, WAL modes)
   - Savepoint support
   - Asynchronous I/O operations

2. **PagerTypes.cs**
   - Transaction and journal mode enumerations
   - Page state management
   - Savepoint structures
   - Page reference tracking

#### Key Features

- **Memory-first design**: Uses `ReadOnlyMemory<byte>` for page data
- **Zero-copy operations**: Slicing and spanning without allocation
- **Bounds checking**: All operations are bounds-validated
- **Thread safety**: Reader-writer locks for concurrent access
- **Async support**: Full async/await pattern implementation

### Vdbe Namespace (`Vdbe/`)

The Vdbe namespace implements SQLite's Virtual Database Engine:

#### Core Structures

1. **Vdbe** (`Vdbe.cs`)
   - Virtual machine execution engine
   - Program management and execution
   - Register allocation and management
   - Frame stack for subprograms
   - Statistics and debugging support

2. **VdbeCursor** (`VdbeCursor.cs`)
   - Type-safe cursor management
   - State tracking (before first, positioned, EOF)
   - Support for various cursor types (table, index, pseudo-table)

3. **VdbeTypes.cs**
   - Complete opcode definitions
   - Memory cell representations
   - Operation parameter types
   - Affinity and type handling

#### Key Features

- **Extensible opcode system**: Full SQLite opcode compatibility
- **Memory management**: Efficient register and cursor allocation
- **Debugging support**: Program inspection and statistics
- **Type safety**: Strongly typed memory cells and operations

### Parser Namespace (`Parser/`)

The Parser namespace provides SQL statement parsing and analysis:

#### Core Structures

1. **SqlParser** (`SqlParser.cs`)
   - Tokenization and lexical analysis
   - Statement parsing with error handling
   - Support for all SQLite statement types
   - Position-aware error reporting

2. **ParserTypes.cs**
   - Token types and classifications
   - Statement type enumerations
   - Expression and constraint types
   - SQL validation helpers

#### Key Features

- **Comprehensive tokenization**: Handles all SQLite syntax
- **Error recovery**: Graceful handling of malformed SQL
- **Extensible design**: Easy to add new statement types
- **Performance optimized**: Minimal allocation during parsing

### Factory Methods (`Factories/`)

The Factories namespace provides convenient creation patterns:

#### DatabaseFactory

1. **Database Creation**
   ```csharp
   var db = await DatabaseFactory.CreateDatabaseAsync("test.db");
   ```

2. **Configuration Options**
   ```csharp
   var db = await DatabaseFactory.CreateDatabaseAsync(
       "test.db",
       pageSize: 8192,
       cacheSize: 5000,
       journalMode: JournalMode.Wal,
       autoVacuum: AutoVacuumMode.Incremental);
   ```

3. **Fluent Builder Pattern**
   ```csharp
   var db = await DatabaseFactory.CreateBuilder()
       .WithFilename("test.db")
       .WithPageSize(8192)
       .WithCacheSize(5000)
       .WithJournalMode(JournalMode.Wal)
       .CreateNew()
       .BuildAsync();
   ```

#### Key Features

- **Async-first design**: All operations support cancellation
- **Flexible configuration**: Extensive customization options
- **Error handling**: Comprehensive validation and error reporting
- **Template support**: Create databases from templates

## Integration

### SharpQLiteDatabase Class

The main database class (`SharpQLiteDatabase.cs`) integrates all components:

```csharp
// Create a database
var db = await DatabaseFactory.CreateDatabaseAsync("test.db");

// Execute SQL
var result = await db.ExecuteAsync("CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT)");

// Use prepared statements
var stmt = await db.PrepareAsync("INSERT INTO users (name) VALUES (?)");
await stmt.ExecuteAsync(new Dictionary<string, object> { { "@name", "John" } });

// Transaction management
await db.BeginWriteTransactionAsync();
try {
    await db.ExecuteAsync("INSERT INTO users (name) VALUES (?)", new { name = "Jane" });
    await db.CommitAsync();
} catch {
    await db.RollbackAsync();
}
```

### Memory Safety

All structures are designed with memory safety in mind:

1. **Bounds Checking**: All array access is bounds-validated
2. **Type Safety**: Strong typing prevents invalid operations
3. **Zero-copy**: Memory/Span operations avoid unnecessary allocations
4. **Exception Safety**: RAII pattern with proper disposal

### Performance Characteristics

- **Cache-efficient**: Data structures are cache-friendly
- **Allocation-minimized**: Use of stack allocation where possible
- **Async-optimized**: Non-blocking I/O operations
- **Lock-free reads**: Read operations minimize lock contention

## Compliance with SQLite

The structures maintain compatibility with SQLite's C implementation:

- **Binary Format**: Full compatibility with SQLite file format
- **Protocol Compliance**: Adheres to SQLite's B-tree and page format
- **Feature Parity**: Supports all core SQLite features
- **Performance**: Comparable performance to native SQLite

## Future Extensions

The foundation supports future enhancements:

1. **WAL Implementation**: Write-Ahead Logging support
2. **FTS Integration**: Full-Text Search capabilities
3. **JSON Support**: JSON1 extension compatibility
4. **Custom Functions**: User-defined function registration
5. **Backup APIs**: Database backup and restore operations

## Usage Examples

### Basic Operations

```csharp
// Create in-memory database
var db = await DatabaseFactory.CreateInMemoryDatabaseAsync();

// Create table
await db.ExecuteAsync("CREATE TABLE test (id INTEGER PRIMARY KEY, value TEXT)");

// Insert data
await db.ExecuteAsync("INSERT INTO test (value) VALUES (?)", 
    new Dictionary<string, object> { { "@value", "Hello" } });

// Query data
var result = await db.ExecuteAsync("SELECT * FROM test");
foreach (var row in result.Rows) {
    Console.WriteLine($"ID: {row["id"]}, Value: {row["value"]}");
}
```

### Advanced Features

```csharp
// Transaction with savepoints
await db.BeginWriteTransactionAsync();
var savepoint = db.CreateSavepoint("before_update");

try {
    await db.ExecuteAsync("UPDATE test SET value = ?");
    // If something goes wrong:
    await db.RollbackToSavepointAsync(savepoint);
    await db.CommitAsync();
} catch {
    await db.RollbackAsync();
}

// Database statistics
var stats = db.GetStatistics();
Console.WriteLine($"Cache hit ratio: {stats.BTreeStatistics.CacheHitRatio:P1}");
```

## Conclusion

The SharpQLite foundational structures provide a solid, safe, and performant foundation for SQLite database operations in C#. The Memory/Span-first approach ensures both safety and performance while maintaining full compatibility with SQLite's binary format and protocols.