using System;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Memory;

/// <summary>
/// Defines the contract for high-level memory management in SharpQLite.
/// Provides unified memory management across different allocation strategies
/// and integrates with the Memory/Span-first approach.
/// </summary>
public interface IMemoryManager : IDisposable
{
    /// <summary>
    /// Gets the current memory usage statistics
    /// </summary>
    MemoryStatistics CurrentStatistics { get; }

    /// <summary>
    /// Gets the memory allocator instance
    /// </summary>
    IMemoryAllocator Allocator { get; }

    /// <summary>
    /// Gets whether memory pressure handling is enabled
    /// </summary>
    bool IsPressureHandlingEnabled { get; }

    /// <summary>
    /// Attempts to allocate memory with the specified size
    /// </summary>
    /// <param name="size">Size in bytes to allocate</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Memory block if allocation succeeded</returns>
    Task<Memory<byte>?> AllocateAsync(int size, CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to allocate memory synchronously
    /// </summary>
    /// <param name="size">Size in bytes to allocate</param>
    /// <returns>Memory block if allocation succeeded</returns>
    Memory<byte>? Allocate(int size);

    /// <summary>
    /// Releases memory back to the pool
    /// </summary>
    /// <param name="memory">Memory block to release</param>
    void Release(Memory<byte> memory);

    /// <summary>
    /// Forces garbage collection and memory cleanup
    /// </summary>
    /// <param name="generation">GC generation to collect (-1 for all)</param>
    /// <param name="blocking">Whether to block until collection completes</param>
    /// <param name="compacting">Whether to compact the heap</param>
    void ForceCleanup(int generation = -1, bool blocking = false, bool compacting = false);

    /// <summary>
    /// Handles memory pressure events
    /// </summary>
    /// <param name="pressureLevel">Memory pressure level (0-100)</param>
    /// <returns>True if pressure was handled successfully</returns>
    Task<bool> HandleMemoryPressureAsync(int pressureLevel);

    /// <summary>
    /// Configures memory management settings
    /// </summary>
    /// <param name="configuration">Configuration settings</param>
    void Configure(MemoryManagerConfiguration configuration);

    /// <summary>
    /// Resets the memory manager to initial state
    /// </summary>
    /// <param name="force">Force immediate reset</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task ResetAsync(bool force = false, CancellationToken cancellationToken = default);
}

/// <summary>
/// Configuration settings for memory manager
/// </summary>
public sealed class MemoryManagerConfiguration
{
    /// <summary>
    /// Maximum memory usage in bytes (0 for unlimited)
    /// </summary>
    public long MaxMemoryBytes { get; init; }

    /// <summary>
    /// Memory pressure threshold (0-100)
    /// </summary>
    public int PressureThreshold { get; init; } = 80;

    /// <summary>
    /// Whether to enable automatic cleanup
    /// </summary>
    public bool EnableAutoCleanup { get; init; } = true;

    /// <summary>
    /// Cleanup interval in seconds
    /// </summary>
    public int CleanupIntervalSeconds { get; init; } = 30;

    /// <summary>
    /// Whether to enable memory pressure monitoring
    /// </summary>
    public bool EnablePressureMonitoring { get; init; } = true;

    /// <summary>
    /// Allocation strategy to use
    /// </summary>
    public string AllocationStrategy { get; init; } = "ArrayPool";
}