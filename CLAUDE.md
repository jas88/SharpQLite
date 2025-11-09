# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository Overview

**SharpQLite** is a C#/.NET translation of the SQLite database engine, providing binary compatibility with the original C implementation while maintaining the same source code structure for parallel tracking of upstream changes.

This repository contains:
- The complete SQLite source code (version 3.51.0) in `sqlite-src-3510000/` for reference
- Early-stage C# translation work (currently only utility tools)
- Translation framework and build infrastructure for the C# implementation

**Project Goals**:
1. Create a pure C# implementation of SQLite that is binary-compatible with the C library
2. Mirror the C source code structure as closely as possible to enable upstream tracking
3. Maintain performance and feature parity with the original SQLite
4. Provide seamless drop-in replacement for existing SQLite deployments

## Project Structure

### Reference SQLite Source (`sqlite-src-3510000/`)

The original SQLite source code is maintained for reference during translation:

- **`src/`** - Main SQLite library source code (~200,000 lines)
  - `sqlite.h.in` - Public API header template (processed to create sqlite3.h)
  - `sqliteInt.h` - Internal interface definitions
  - `sqlite3ext.h` - Extension API definitions
  - `vdbe.c` - Virtual Database Engine implementation (317K lines)
  - `btree.c` - B-Tree storage engine (403K lines)
  - `pager.c` - Transaction management (303K lines)
  - `where.c` - Query optimizer (279K lines)
  - `parse.y` - SQL grammar (Lemon parser)
  - `shell.c.in` - Command-line interface source template
  - `test*.c` - Test helper programs

- **`tool/`** - Build and development tools
  - `lemon.c` - LALR(1) parser generator
  - `mksqlite3c.tcl` - Amalgamation generator
  - `mksqlite3h.tcl` - Header generator
  - `Replace.cs` - C# text replacement utility (existing)
  - `GetFile.cs` - C# file download utility (existing)

- **`test/`** - Comprehensive test suite (1000+ test files)
  - `*.test` - TCL test scripts
  - `fuzzcheck.c` - Fuzz testing tool
  - `speedtest*.c` - Performance tests

- **`ext/`** - Extensions and additional modules
  - `fts5/` - Full-text search
  - `rtree/` - Spatial indexing
  - `json1/` - JSON support
  - `session/` - Change tracking
  - `misc/` - Various utility extensions

### C# Translation Structure (To Be Created)

The C# implementation should mirror the C structure:

- **`src/`** - Main SharpQLite library source
  - `Sqlite3.cs` - Public API (translation of sqlite.h.in)
  - `Sqlite3Internal.cs` - Internal definitions (translation of sqliteInt.h)
  - `Sqlite3Extensions.cs` - Extension API (translation of sqlite3ext.h)
  - `Vdbe.cs` - Virtual Database Engine
  - `BTree.cs` - B-Tree storage engine
  - `Pager.cs` - Transaction management
  - `WhereClause.cs` - Query optimizer
  - `Parser.y` - SQL grammar (possibly translated to ANTLR4)
  - `Shell.cs` - Command-line interface
  - `Test*.cs` - Test helper programs

- **`tools/`** - C# build and development tools
  - `Lemon.cs` - Parser generator (or use existing C# alternatives)
  - `AmalgamationGenerator.cs` - Code amalgamation tool
  - `HeaderGenerator.cs` - API header generator
  - `SchemaComparer.cs` - Schema comparison tool

- **`tests/`** - C# test suite
  - `*.cs` - NUnit/xUnit test files
  - `FuzzTester.cs` - Fuzz testing tool
  - `PerformanceTests.cs` - Performance benchmarks

## Development Workflow

### Current Status

**Project Phase**: Early translation preparation
- Reference SQLite source: Complete (v3.51.0)
- C# utility tools: 2 files completed (Replace.cs, GetFile.cs)
- Core translation: Not started
- Build infrastructure: Not established

### C# Translation Strategy

#### 1. Binary Compatibility Requirements

The C# implementation must provide binary-compatible APIs with the C library:

```c
// C API (must be callable from existing binaries)
typedef struct sqlite3 sqlite3;
typedef struct sqlite3_stmt sqlite3_stmt;

int sqlite3_open(const char *filename, sqlite3 **ppDb);
int sqlite3_prepare_v2(sqlite3 *db, const char *zSql, int nByte, sqlite3_stmt **ppStmt, const char **pzTail);
int sqlite3_step(sqlite3_stmt *pStmt);
int sqlite3_finalize(sqlite3_stmt *pStmt);
int sqlite3_close(sqlite3 *db);
```

```csharp
// C# equivalent with P/Invoke compatibility
[StructLayout(LayoutKind.Sequential)]
public struct sqlite3 { /* opaque handle */ }

[StructLayout(LayoutKind.Sequential)]
public struct sqlite3_stmt { /* opaque handle */ }

[DllImport("SharpQLite.dll", CallingConvention = CallingConvention.Cdecl)]
public static extern int sqlite3_open([MarshalAs(UnmanagedType.LPStr)] string filename, out IntPtr db);

[DllImport("SharpQLite.dll", CallingConvention = CallingConvention.Cdecl)]
public static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPStr)] string zSql, int nByte, out IntPtr stmt, IntPtr pzTail);
```

#### 2. Translation Approach

**Phase 1: Foundation**
1. Create project structure and build system
2. Translate core data structures and memory management
3. Implement P/Invoke compatibility layer
4. Translate basic error handling and utility functions

**Phase 2: Core Engine**
1. Translate B-Tree storage engine (`btree.c` → `BTree.cs`)
2. Translate pager system (`pager.c` → `Pager.cs`)
3. Translate VDBE (`vdbe.c` → `Vdbe.cs`)
4. Implement basic SQL execution pipeline

**Phase 3: SQL Frontend**
1. Translate SQL parser (`parse.y` → ANTLR4 grammar)
2. Translate query optimizer (`where.c` → `WhereClause.cs`)
3. Translate expression evaluator (`expr.c` → `Expression.cs`)
4. Implement pragma system

**Phase 4: Tools & Extensions**
1. Translate command-line interface (`shell.c.in` → `Shell.cs`)
2. Translate extension system (`loadext.c` → `Extensions.cs`)
3. Port key extensions (FTS5, JSON, R-Tree)

#### 3. Build System (Future)

```bash
# Build SharpQLite library
dotnet build src/SharpQLite.csproj

# Build command-line tool
dotnet build tools/SharpQLite.CLI.csproj

# Run tests
dotnet test tests/SharpQLite.Tests.csproj

# Create NuGet package
dotnet pack src/SharpQLite.csproj

# Performance benchmarking
dotnet run --project tests/PerformanceBenchmarks.csproj
```

### Source Mapping Strategy

Maintain 1:1 correspondence between C and C# files:

| C Source | C# Target | Priority |
|----------|-----------|---------|
| `sqlite.h.in` | `Sqlite3.cs` | Critical |
| `sqliteInt.h` | `Sqlite3Internal.cs` | Critical |
| `sqlite3ext.h` | `Sqlite3Extensions.cs` | Critical |
| `mem*.c` | `MemoryManagement.cs` | High |
| `os.c` | `FileSystem.cs` | High |
| `btree.c` | `BTree.cs` | High |
| `pager.c` | `Pager.cs` | High |
| `vdbe.c` | `Vdbe.cs` | High |
| `where.c` | `WhereClause.cs` | Medium |
| `expr.c` | `Expression.cs` | Medium |
| `parse.y` | `Parser.g4` (ANTLR4) | Medium |

### Pointer-to-Span Translation Strategy

**C Pointer Patterns to Avoid**:
```c
// Direct pointer manipulation (avoid)
char *p = data + offset;
*p++ = value;

// Pointer arithmetic (avoid)
BTreePage *page = root->pages[pageIndex];
page->cells[cellIndex] = newCell;
```

**C# Memory<T>/Span<T> Equivalents**:
```csharp
// Safe buffer manipulation (prefer)
Span<char> buffer = data.Span;
int position = offset;
buffer[position++] = value;

// Safe array access (prefer)
ReadOnlySpan<BTreePage> pages = root.Pages.Span;
ref var page = ref pages[pageIndex]; // ref struct for efficiency
page.Cells[cellIndex] = newCell;
```

**Translation Guidelines**:
- `char*` → `ReadOnlySpan<char>` or `Span<char>`
- `void*` → `Memory<byte>` or `Span<byte>`
- Array pointers → `ReadOnlyMemory<T>`/`Memory<T>` with slicing
- Pointer arithmetic → Span slicing with bounds checking
- `const char*` → `ReadOnlySpan<char>`

## Technical Challenges & Solutions

### 1. Binary Compatibility

**Challenge**: C# structs and classes don't have the same memory layout as C structs.

**Solution**:
```csharp
// Use explicit layout for binary compatibility at API boundaries only
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct sqlite3 {
    // Internal representation - opaque to external callers
    private IntPtr _handle; // Only for external API compatibility
}

// Internal C# representation uses Memory<T> and safe structures
public sealed class SharpQLiteDatabase {
    private Memory<byte> _databaseBuffer;
    private BTreePageManager _pageManager;
    // ... internal safe structures
}

// Export functions with C calling convention - thin wrappers
public static class Sqlite3Native {
    [DllImport("SharpQLite.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open(string filename, out IntPtr db);

    // Internal methods use Memory<T> based APIs
    internal static int OpenDatabase(string filename, out SharpQLiteDatabase db) {
        // Implementation uses Memory<T> instead of IntPtr
    }
}
```

### 2. Pointer Management

**Challenge**: C code uses extensive pointer arithmetic and unsafe memory access.

**Solution**:
- **Minimize IntPtr and unsafe**: Use `Memory<T>` and `Span<T>` as primary data structures
- Use `ReadOnlyMemory<T>` and `ReadOnlySpan<T>` for immutable data access
- Use `IntPtr` only for external API boundaries and truly opaque handles
- Reserve `unsafe` context for rare performance-critical sections where alternatives aren't feasible
- Implement custom memory managers that work with .NET's memory pool systems
- Use `ArrayPool<T>` and `MemoryPool<T>` for efficient buffer management

### 3. Error Handling

**Challenge**: C uses error codes and return values, C# uses exceptions.

**Solution**:
- Maintain C-style error codes for API compatibility
- Provide C#-friendly wrapper methods that throw exceptions
- Implement dual API: low-level (C-compatible) and high-level (C# idiomatic)

### 4. File I/O & VFS

**Challenge**: SQLite uses custom file handles and direct OS calls.

**Solution**:
- Implement VFS layer using .NET file APIs
- Use `FileStream` with custom options for direct I/O
- Implement file locking using .NET synchronization primitives

### 5. Threading & Concurrency

**Challenge**: C implementation uses mutexes and busy waiting.

**Solution**:
- Replace C mutexes with `Monitor`/`Mutex` in C#
- Use `Task`-based async patterns where beneficial
- Maintain blocking semantics for compatibility

### 6. Memory/Span-First Architecture

**Approach**: Design the entire C# implementation around `Memory<T>` and `Span<T>` rather than translating C pointer patterns directly.

**Key Principles**:
- **Internal APIs**: Use `Memory<T>`/`Span<T>` for all internal data structures
- **API Boundaries**: Convert to `IntPtr` only at the external interface layer
- **Zero-Copy Operations**: Use slicing instead of copying wherever possible
- **Pool-Based Allocation**: Use `ArrayPool<T>` and `MemoryPool<T>` for performance

**Example Translation**:
```csharp
// C approach (what to avoid internally)
typedef struct BTreeCursor {
    BtPage *pPage;      // Pointer to page
    u16 *aIdx;          // Pointer to index array
    int idx;            // Current index
} BTreeCursor;

// C# Memory<T>-first approach
public readonly struct BTreeCursor {
    private readonly ReadOnlyMemory<byte> _pageBuffer;  // Instead of BtPage*
    private readonly ReadOnlyMemory<ushort> _indexBuffer; // Instead of u16*
    private readonly int _index;

    public ReadOnlySpan<byte> Page => _pageBuffer.Span;
    public ReadOnlySpan<ushort> Indexes => _indexBuffer.Span;
}

// Usage example - no pointer arithmetic
public bool MoveNext(BTreeCursor cursor) {
    var page = cursor.Page;
    var indexes = cursor.Indexes;

    if (cursor._index < indexes.Length - 1) {
        // Safe array access instead of pointer arithmetic
        var nextPageOffset = indexes[cursor._index + 1];
        // ... process next page
        return true;
    }
    return false;
}
```

## Testing Strategy

### 1. Compatibility Testing

```csharp
[Test]
public void TestBinaryCompatibility() {
    // Test that C# library responds identically to C library
    foreach (var testCase in compatibilityTests) {
        var cResult = RunCTestCase(testCase);
        var csResult = RunCSharpTestCase(testCase);
        Assert.AreEqual(cResult, csResult);
    }
}
```

### 2. Performance Benchmarks

```csharp
[MemoryDiagnoser]
public class BTreeBenchmark {
    [Benchmark]
    public void InsertBenchmark() => SharpQLiteBTree.Insert(testData);

    [Benchmark]
    public void QueryBenchmark() => SharpQLiteBTree.Query(testQuery);
}
```

### 3. Integration Testing

- Import existing TCL test suite and convert to C# NUnit tests
- Cross-validate against C implementation
- Test extension loading and custom functions

## Translation Guidelines

### 1. Code Style

- Follow C# naming conventions (PascalCase for public members, camelCase for private)
- Use regions to organize code similar to C file structure
- Maintain original file and function naming in comments for upstream tracking

### 2. Performance Considerations

- **Prioritize Memory<T>/Span<T>**: Use safe memory management as primary approach
- Profile hot paths and consider `unsafe` code only when absolutely necessary for performance
- Use `struct` for small, frequently created objects
- **Use ArrayPool<T> and MemoryPool<T>**: For efficient buffer management and allocation reduction
- **Use Span<T> and ReadOnlySpan<T>**: To avoid allocations and enable zero-copy operations
- **Use Memory<T> and ReadOnlyMemory<T>**: For owning memory buffers that can be safely passed around
- Consider `unsafe` context only after proving safe alternatives are insufficient

### 3. Memory Management

- **Mirror SQLite's memory allocation strategies** using safe .NET patterns
- **Implement custom allocators** using `MemoryPool<T>` and `ArrayPool<T>` instead of direct memory manipulation
- **Use Memory<T>/Span<T> based allocators** that provide the same behavior as C versions
- **Use IDisposable pattern** for resources that need deterministic cleanup
- **Prefer ReadOnlyMemory<T>** for immutable database pages and cached data
- **Implement safe buffer sharing** using Memory<T> slicing instead of pointer arithmetic

### 4. Upstream Tracking

- Maintain original C code comments alongside C# implementations
- Use conditional compilation to track feature flags
- Document any deviations from original behavior
- Implement automated scripts to compare API signatures

## Quality Assurance

- **Binary Compatibility Tests**: Verify exact API compatibility with C library
- **Performance Benchmarks**: Ensure no significant performance regressions
- **Memory Leak Detection**: Implement comprehensive memory tracking
- **Cross-Platform Testing**: Validate on Windows, Linux, and macOS
- **Upstream Sync Process**: Automated checks for SQLite version changes

## File Extensions (Future)

- `.cs` - C# source files
- `.csproj` - MSBuild project files
- `.g4` - ANTLR4 grammar files
- `.sln` - Visual Studio solution files
- `.config` - Build configuration files
- `.test.cs` - Unit test files