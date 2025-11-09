# SharpQLite Memory Management

This document describes the comprehensive memory management system implemented for SharpQLite, providing high-performance, zero-copy operations with efficient allocation strategies.

## Overview

SharpQLite's memory management system is designed with a Memory/Span-first approach, leveraging .NET's modern memory handling capabilities while mirroring SQLite's proven memory allocation strategies.

## Core Components

### 1. Allocators (mem0-mem5 equivalents)

#### ArrayPoolAllocator (mem0 equivalent)
- **Purpose**: Default allocator using ArrayPool<byte> for high-performance operations
- **Use Case**: General-purpose allocations with efficient buffer pooling
- **Features**: 
  - Zero-allocation operations where possible
  - Built-in memory statistics and tracking
  - Automatic buffer size optimization

#### MemoryPoolAllocator (mem5 equivalent)
- **Purpose**: Advanced memory pooling using MemoryPool<T>
- **Use Case**: Complex scenarios requiring custom pool configurations
- **Features**:
  - Zero-copy operations
  - Pinned memory support
  - Custom pool size management

#### SystemAllocator (mem1 equivalent)
- **Purpose**: Direct .NET memory allocation wrapper
- **Use Case**: Scenarios requiring direct GC-managed memory
- **Features**:
  - Full tracking and statistics
  - Integration with .NET garbage collection

#### DebugAllocator (mem2 equivalent)
- **Purpose**: Debug allocator with comprehensive tracking
- **Use Case**: Development and testing environments
- **Features**:
  - Memory leak detection
  - Buffer overflow protection
  - Stack trace capture for allocations
  - Guard pattern validation

#### BufferAllocator (mem3 equivalent)
- **Purpose**: Optimized for small buffer allocations
- **Use Case**: Frequent small allocations (database pages, records)
- **Features**:
  - Size-segregated pooling
  - Efficient cache-local memory management
  - Minimal fragmentation

### 2. Memory Tracking and Leak Detection

#### MemoryTracker
- **Purpose**: Global memory allocation tracking
- **Features**:
  - Real-time allocation monitoring
  - Leak detection with stack traces
  - Memory usage analytics
  - Per-allocator statistics

#### MemoryStatistics
- **Purpose**: Comprehensive memory usage statistics
- **Metrics**:
  - Total allocations/deallocations
  - Peak memory usage
  - Allocation success rates
  - Buffer size distribution

### 3. Buffer Management

#### BufferManager
- **Purpose**: High-performance buffer operations
- **Features**:
  - Zero-copy operations
  - Efficient concatenation and splitting
  - Pattern searching and replacement
  - Hex string conversion

#### ManagedBuffer
- **Purpose**: Safe buffer wrapper with automatic disposal
- **Features**:
  - RAII pattern for memory management
  - Span and Memory<T> integration
  - Automatic cleanup on disposal

### 4. Page Cache Management

#### PageCache
- **Purpose**: Database page caching with ReadOnlyMemory<byte>
- **Features**:
  - LRU eviction policy
  - Page pinning for critical data
  - Dirty page tracking
  - Memory pressure response

#### CachedPage & WritableCachedPage
- **Purpose**: Immutable and mutable page representations
- **Features**:
  - Zero-copy page access
  - Automatic dirty tracking
  - Transaction isolation

### 5. Memory Pressure Handling

#### MemoryPressureHandler
- **Purpose**: Automated memory pressure detection and response
- **Features**:
  - Multi-level pressure detection
  - Automated cleanup strategies
  - GC integration
  - Configurable thresholds and responses

## Usage Examples

### Basic Allocation

```csharp
// Use the default allocator
using var allocator = new ArrayPoolAllocator();

// Rent a buffer
var buffer = allocator.Rent(4096);

// Use the buffer
buffer.Span.Fill(0x42);

// Return to pool
allocator.Return(buffer);
```

### Advanced Memory Management

```csharp
// Create a debug allocator for development
using var debugAllocator = new DebugAllocator(new ArrayPoolAllocator());

// Rent with tracking options
var rentedBuffer = debugAllocator.Rent(1024, 
    MemoryAllocationOptions.Tracked | MemoryAllocationOptions.Clear);

// Use through RentedBuffer wrapper for automatic cleanup
using var buffer = rentedBuffer;
buffer.Span[0] = 0xFF;
```

### Page Cache Usage

```csharp
// Create a page cache
using var pageCache = new PageCache(pageSize: 4096, maxPages: 1000);

// Store a page
var pageData = new ReadOnlyMemory<byte>(pageBytes);
var cachedPage = pageCache.StorePage(1, pageData, isDirty: true);

// Retrieve a page
var retrievedPage = pageCache.GetPage(1);
if (retrievedPage != null)
{
    Console.WriteLine($"Page {retrievedPage.PageNumber} found, size: {retrievedPage.Size}");
}

// Get writable page
using var writablePage = pageCache.GetWritablePage(2);
writablePage.Span[100] = 0x55;
writablePage.MarkDirty();
```

### Memory Pressure Handling

```csharp
// Register allocator with pressure handler
var allocator = new ArrayPoolAllocator();
allocator.RegisterWithPressureHandler(AllocatorPriority.High);

// Configure pressure handling
MemoryPressureHandler.Global.Configure(
    highThreshold: 100 * 1024 * 1024,    // 100MB
    criticalThreshold: 200 * 1024 * 1024, // 200MB
    monitoringInterval: TimeSpan.FromSeconds(10));

// Force evaluation
var pressureLevel = MemoryPressureHandler.Global.ForceEvaluation(aggressive: true);
```

## Performance Optimizations

### Zero-Copy Operations
- Memory<T> and Span<T> usage throughout
- Efficient buffer sharing between components
- Minimal allocation overhead

### SIMD Acceleration
- Vectorized memory operations where hardware supports it
- Optimized CRC32 and hash calculations
- Fast bulk memory operations

### Cache-Friendly Design
- Size-segregated buffer pools
- Localized memory access patterns
- Efficient LRU cache implementation

## Best Practices

### 1. Choose the Right Allocator
- **ArrayPoolAllocator**: General use, best performance
- **BufferAllocator**: Small, frequent allocations
- **DebugAllocator**: Development and debugging
- **MemoryPoolAllocator**: Complex memory management needs

### 2. Use Using Statements
```csharp
// Good: Automatic cleanup
using var buffer = allocator.Rent(size);

// Bad: Manual cleanup required
var buffer = allocator.Rent(size);
try { /* use buffer */ }
finally { allocator.Return(buffer); }
```

### 3. Prefer ReadOnlyMemory for Shared Data
```csharp
// Good: Immutable sharing
public ReadOnlyMemory<byte> GetData() => _data.AsReadOnly();

// Avoid: Mutable sharing
public Memory<byte> GetData() => _data;
```

### 4. Register for Memory Pressure
```csharp
// Register allocators for pressure handling
allocator.RegisterWithPressureHandler(AllocatorPriority.Normal);
```

### 5. Use Buffer Operations
```csharp
// Use built-in operations instead of manual loops
var result = BufferManager.Concatenate(buffers);
var found = OptimizedMemoryOperations.MemorySearch(data, pattern);
```

## Integration with SQLite Memory Model

The memory management system directly mirrors SQLite's five memory allocators:

| SharpQLite | SQLite | Purpose |
|------------|---------|---------|
| ArrayPoolAllocator | mem0 | Default general-purpose allocator |
| SystemAllocator | mem1 | System allocator wrapper |
| DebugAllocator | mem2 | Debug allocator with tracking |
| BufferAllocator | mem3 | Buffer allocator for small allocations |
| MemoryPoolAllocator | mem5 | Memory pool allocator |

This ensures compatibility with SQLite's memory semantics while leveraging .NET's advanced memory management capabilities.

## Monitoring and Diagnostics

### Memory Statistics
```csharp
var stats = allocator.Statistics;
Console.WriteLine($"Allocations: {stats.TotalAllocations}");
Console.WriteLine($"Current Usage: {stats.CurrentAllocatedBytes:N0} bytes");
Console.WriteLine($"Peak Usage: {stats.PeakAllocatedBytes:N0} bytes");
Console.WriteLine($"Success Rate: {stats.SuccessRate:F1}%");
```

### Leak Detection
```csharp
var leaks = MemoryTracker.Global.DetectPotentialLeaks(TimeSpan.FromMinutes(10));
foreach (var leak in leaks)
{
    Console.WriteLine($"Leak: {leak.Size} bytes, Age: {leak.Age}");
}
```

### Cache Diagnostics
```csharp
var cacheStats = pageCache.GetStatistics();
Console.WriteLine($"Hit Ratio: {cacheStats.HitRatio:F1}%");
Console.WriteLine($"Memory Usage: {cacheStats.CurrentMemoryUsage / 1024.0 / 1024.0:F1}MB");
```

## Thread Safety

All memory management components are designed to be thread-safe:
- Concurrent data structures for allocation tracking
- Lock-free operations where possible
- Reader-writer locks for cache operations

## Error Handling

The memory management system provides comprehensive error handling:
- Graceful degradation under memory pressure
- Detailed exception messages for debugging
- Automatic fallback strategies
- Comprehensive logging capabilities

This memory management foundation provides SharpQLite with enterprise-grade memory handling while maintaining the performance characteristics required for database operations.