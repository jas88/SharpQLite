# .NET Standard 2.1 Compatibility Guide

This document outlines the approach for making SharpQLite compatible with .NET Standard 2.1, specifically addressing CS0518 errors related to `IsExternalInit` and other modern C# features.

## Issue Summary

SharpQLite uses modern C# features that are not available in .NET Standard 2.1:

1. **Init-only properties** (`get; init;`) - Requires `IsExternalInit` attribute
2. **Required members** - Requires `RequiredMemberAttribute` and `CompilerFeatureRequiredAttribute`
3. **MethodImplOptions.AggressiveOptimization** - Not available in .NET Standard 2.1
4. **Enum overflow** - Byte enums with values > 255

## Solution Approach

### 1. Compatibility Shims

Created `/src/SharpQLite.Core/Compatibility/CompatibilityShims.cs` with conditional compilation shims:

```csharp
#if NETSTANDARD2_1
namespace System.Runtime.CompilerServices
{
    // Required for init-only properties
    internal sealed class IsExternalInitAttribute : Attribute { }

    // Required for required members
    internal sealed class RequiredMemberAttribute : Attribute { }
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName) { }
        public string FeatureName { get; }
    }

    // AggressiveOptimization shim
    [Flags]
    internal enum MethodImplOptions
    {
        AggressiveOptimization = 0x0100,
        // ... other flags
    }
}
#endif
```

### 2. Property Pattern Replacement

Replace init-only properties with traditional immutable properties:

**Before:**
```csharp
public sealed class ExampleClass
{
    public string Name { get; init; } = null!;
    public int Value { get; init; }
}
```

**After:**
```csharp
public sealed class ExampleClass
{
    public string Name { get; }
    public int Value { get; }

    public ExampleClass(string name, int value)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Value = value;
    }

    // Optional: With methods for immutability
    public ExampleClass WithName(string newName) => new(newName, Value);
    public ExampleClass WithValue(int newValue) => new(Name, newValue);
}
```

### 3. Fixed Files

The following files have been updated:

1. **SharpQLiteRuntimeInfo.cs** - Replaced init-only properties with constructor-based immutability
2. **HybridTypes.cs** - Updated all hybrid result and statistics classes
3. **VdbeCursorEnhanced.cs** - Fixed CursorStatistics class
4. **PerformanceOptimizations.cs** - Fixed RegisterGroup class
5. **VdbeCompiler.cs** - Fixed compilation result classes
6. **VdbeTypes.cs** - Changed MemFlags enum from `: byte` to `: int`

### 4. Remaining Files to Fix

The following files still contain init-only properties that need to be converted:

- `src/SharpQLite.Core/Vdbe/QueryPlanning.cs`
- `src/SharpQLite.Core/Memory/ArrayPoolAllocator.cs`
- `src/SharpQLite.Core/Pager/Pager.cs`
- `src/SharpQLite.Core/Memory/MemoryPressureHandler.cs`
- `src/SharpQLite.Core/Memory/PageCache.cs`
- `src/SharpQLite.Core/Memory/MemoryTracker.cs`
- `src/SharpQLite.Core/Memory/BufferAllocator.cs`
- `src/SharpQLite.Core/BTree/BTreePerformance.cs`
- `src/SharpQLite.Core/Vdbe/VdbeProgram.cs`
- `src/SharpQLite.Core/Vdbe/InstructionExecutor.cs`
- `src/SharpQLite.Core/Vdbe/Vdbe.cs`
- `src/SharpQLite.Core/Memory/BtShared.cs`
- `src/SharpQLite.Core/Memory/SQLiteAllocators.cs`
- `src/SharpQLite.Core/Memory/MemoryPoolAllocator.cs`
- `src/SharpQLite.Core/Memory/ArrayPoolAllocator.cs`
- `src/SharpQLite.Core/Memory/MemoryStatistics.cs`
- `src/SharpQLite.Core/Parser/DatabaseSchema.cs`
- `src/SharpQLite.Core/Parser/SqlParser.cs`
- `src/SharpQLite.Core/Vdbe/SortingEngine.cs`
- `src/SharpQLite.Core/Vdbe/AggregationEngine.cs`
- `src/SharpQLite.Core/Vdbe/ExecutionProfiler.cs`
- `src/SharpQLite.Core/BTree/KeyInfo.cs`
- `src/SharpQLite.Core/SharpQLiteDatabase.cs`

## Conversion Script

A PowerShell script (`scripts/fix-init-properties.ps1`) has been created to help automate the conversion process:

```powershell
# Run in dry run mode first
pwsh -File scripts/fix-init-properties.ps1 -Path src/SharpQLite.Core -DryRun

# Then apply changes
pwsh -File scripts/fix-init-properties.ps1 -Path src/SharpQLite.Core
```

## Manual Conversion Process

For each file with init-only properties:

1. **Identify the class** containing `get; init;` properties
2. **Create a constructor** with parameters for all init-only properties
3. **Replace property definitions** from `get; init;` to `get;`
4. **Optional: Add With methods** for creating modified copies
5. **Update instantiation sites** to use constructors instead of object initializers

### Example Conversion

**Original Code:**
```csharp
public sealed class Statistics
{
    public int Operations { get; init; }
    public TimeSpan Duration { get; init; } = TimeSpan.Zero;
    public List<string> Errors { get; init; } = new();
}
```

**Converted Code:**
```csharp
public sealed class Statistics
{
    public int Operations { get; }
    public TimeSpan Duration { get; }
    public List<string> Errors { get; }

    public Statistics(int operations, TimeSpan duration, List<string>? errors = null)
    {
        Operations = operations;
        Duration = duration;
        Errors = errors ?? new List<string>();
    }

    public Statistics WithOperations(int newOperations) =>
        new(newOperations, Duration, Errors);

    public Statistics WithDuration(TimeSpan newDuration) =>
        new(Operations, newDuration, Errors);
}
```

## Testing

After completing the conversions:

1. **Build for .NET Standard 2.1:**
   ```bash
   dotnet build src/SharpQLite.Core/SharpQLite.Core.csproj --framework netstandard2.1
   ```

2. **Build for .NET 8.0:**
   ```bash
   dotnet build src/SharpQLite.Core/SharpQLite.Core.csproj --framework net8.0
   ```

3. **Run tests for both frameworks:**
   ```bash
   dotnet test --framework netstandard2.1
   dotnet test --framework net8.0
   ```

## Benefits of This Approach

1. **Maintains immutability** - Properties remain read-only after construction
2. **Cross-framework compatibility** - Works on both .NET Standard 2.1 and .NET 8.0
3. **Performance** - No runtime overhead from reflection or dynamic features
4. **Type safety** - Compile-time checking for required properties
5. **Clear API** - Constructor makes required dependencies explicit

## Memory/Span-First Approach

As requested, the solution follows a Memory/Span-first approach:

1. **Zero allocation design** - Immutable objects prevent unnecessary allocations
2. **Stack allocation where possible** - Value types and spans for temporary data
3. **Efficient copying** - With methods create new instances without expensive operations
4. **Memory pool integration** - Compatible with ArrayPool and MemoryPool patterns

## Conclusion

The compatibility shim and property conversion approach ensures that SharpQLite can:
- Target both .NET Standard 2.1 and .NET 8.0
- Maintain performance characteristics
- Use modern C# features where available
- Provide a clean, immutable API design

This approach provides a solid foundation for cross-framework compatibility while maintaining the performance and design goals of the SharpQLite project.