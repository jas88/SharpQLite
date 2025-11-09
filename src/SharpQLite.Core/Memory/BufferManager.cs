using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Memory;

/// <summary>
/// High-performance buffer management utilities using Memory&lt;T&gt; and Span&lt;T&gt;.
/// Provides zero-copy operations, efficient buffer manipulation, and safe memory handling.
/// </summary>
public static class BufferManager
{
    private const int DefaultBufferSize = 4096;
    private const int MaxStackAllocSize = 256;

    /// <summary>
    /// Creates a new buffer with the specified size, using stack allocation for small buffers.
    /// </summary>
    /// <param name="size">The buffer size in bytes.</param>
    /// <param name="allocator">Optional allocator to use for larger buffers.</param>
    /// <returns>A managed buffer with the requested size.</returns>
    public static ManagedBuffer Create(int size, IMemoryAllocator? allocator = null)
    {
        if (size < 0)
            throw new ArgumentOutOfRangeException(nameof(size));

        if (size <= MaxStackAllocSize)
        {
            // Use stack allocation for very small buffers
            var stackBuffer = stackalloc byte[size];
            var managedBuffer = new ManagedBuffer(stackBuffer, ownsMemory: false);
            return managedBuffer;
        }

        // Use allocator for larger buffers
        allocator ??= GetDefaultAllocator();
        var memory = allocator.Rent(size);
        return new ManagedBuffer(memory, ownsMemory: true);
    }

    /// <summary>
    /// Creates a typed buffer with the specified length.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="length">The number of elements.</param>
    /// <param name="allocator">Optional allocator to use.</param>
    /// <returns>A managed typed buffer.</returns>
    public static ManagedBuffer<T> Create<T>(int length, IMemoryAllocator? allocator = null)
        where T : unmanaged
    {
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        var byteSize = length * Unsafe.SizeOf<T>();
        
        if (byteSize <= MaxStackAllocSize)
        {
            var stackBuffer = stackalloc T[length];
            var managedBuffer = new ManagedBuffer<T>(stackBuffer, ownsMemory: false);
            return managedBuffer;
        }

        allocator ??= GetDefaultAllocator();
        var memory = allocator.Rent<T>(length);
        return new ManagedBuffer<T>(memory, ownsMemory: true);
    }

    /// <summary>
    /// Copies data from source to destination with zero-copy optimization when possible.
    /// </summary>
    /// <param name="source">The source buffer.</param>
    /// <param name="destination">The destination buffer.</param>
    /// <param name="sourceOffset">Offset in the source buffer.</param>
    /// <param name="destinationOffset">Offset in the destination buffer.</param>
    /// <param name="length">Number of bytes to copy.</param>
    /// <returns>True if zero-copy optimization was used, false if actual copy was performed.</returns>
    public static bool Copy(
        ReadOnlyMemory<byte> source,
        Memory<byte> destination,
        int sourceOffset = 0,
        int destinationOffset = 0,
        int length = -1)
    {
        if (length < 0)
            length = Math.Min(source.Length - sourceOffset, destination.Length - destinationOffset);

        ValidateCopyParameters(source, destination, sourceOffset, destinationOffset, length);

        // Check for zero-copy possibility (same underlying memory)
        if (TryGetUnderlyingArray(source, out var sourceArray, out var sourceArrayOffset) &&
            TryGetUnderlyingArray(destination, out var destArray, out var destArrayOffset))
        {
            if (ReferenceEquals(sourceArray, destArray) && 
                sourceArrayOffset + sourceOffset == destArrayOffset + destinationOffset)
            {
                // Same memory region - zero copy
                return true;
            }
        }

        // Perform actual copy
        source.Span.Slice(sourceOffset, length).CopyTo(destination.Span.Slice(destinationOffset));
        return false;
    }

    /// <summary>
    /// Concatenates multiple buffers into a single buffer efficiently.
    /// </summary>
    /// <param name="buffers">Buffers to concatenate.</param>
    /// <param name="allocator">Optional allocator for the result buffer.</param>
    /// <returns>A concatenated buffer.</returns>
    public static ManagedBuffer Concatenate(
        IEnumerable<ReadOnlyMemory<byte>> buffers,
        IMemoryAllocator? allocator = null)
    {
        var bufferList = buffers.ToList();
        if (bufferList.Count == 0)
            return ManagedBuffer.Empty;

        if (bufferList.Count == 1)
            return new ManagedBuffer(bufferList[0], ownsMemory: false);

        var totalSize = bufferList.Sum(b => b.Length);
        var result = Create(totalSize, allocator);
        var offset = 0;

        foreach (var buffer in bufferList)
        {
            if (!buffer.IsEmpty)
            {
                buffer.Span.CopyTo(result.Memory.Span.Slice(offset));
                offset += buffer.Length;
            }
        }

        return result;
    }

    /// <summary>
    /// Splits a buffer into multiple chunks of the specified size.
    /// </summary>
    /// <param name="buffer">The buffer to split.</param>
    /// <param name="chunkSize">Size of each chunk.</param>
    /// <returns>Array of buffer chunks.</returns>
    public static ReadOnlyMemory<byte>[] Split(ReadOnlyMemory<byte> buffer, int chunkSize)
    {
        if (chunkSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkSize));

        var chunks = new ReadOnlyMemory<byte>[(buffer.Length + chunkSize - 1) / chunkSize];
        
        for (var i = 0; i < chunks.Length; i++)
        {
            var offset = i * chunkSize;
            var length = Math.Min(chunkSize, buffer.Length - offset);
            chunks[i] = buffer.Slice(offset, length);
        }

        return chunks;
    }

    /// <summary>
    /// Finds a pattern within a buffer using efficient searching algorithms.
    /// </summary>
    /// <param name="buffer">The buffer to search in.</param>
    /// <param name="pattern">The pattern to search for.</param>
    /// <param name="startIndex">Starting index for the search.</param>
    /// <returns>Index of the first occurrence, or -1 if not found.</returns>
    public static int Find(ReadOnlySpan<byte> buffer, ReadOnlySpan<byte> pattern, int startIndex = 0)
    {
        if (pattern.IsEmpty)
            return startIndex;
        
        if (buffer.IsEmpty || pattern.Length > buffer.Length - startIndex)
            return -1;

        var searchSpan = buffer.Slice(startIndex);
        
        // Use built-in Contains for performance
        var index = searchSpan.IndexOf(pattern);
        return index >= 0 ? startIndex + index : -1;
    }

    /// <summary>
    /// Replaces all occurrences of a pattern with new data.
    /// </summary>
    /// <param name="buffer">The buffer to process.</param>
    /// <param name="oldPattern">Pattern to replace.</param>
    /// <param name="newPattern">Pattern to replace with.</param>
    /// <param name="allocator">Optional allocator for the result buffer.</param>
    /// <returns>Buffer with replacements applied.</returns>
    public static ManagedBuffer Replace(
        ReadOnlyMemory<byte> buffer,
        ReadOnlyMemory<byte> oldPattern,
        ReadOnlyMemory<byte> newPattern,
        IMemoryAllocator? allocator = null)
    {
        if (oldPattern.IsEmpty)
            return new ManagedBuffer(buffer, ownsMemory: false);

        var bufferSpan = buffer.Span;
        var oldPatternSpan = oldPattern.Span;
        var newPatternSpan = newPattern.Span;

        // Count occurrences to calculate result size
        var occurrences = 0;
        var index = 0;
        
        while ((index = Find(bufferSpan.Slice(index), oldPatternSpan)) >= 0)
        {
            occurrences++;
            index += oldPatternSpan.Length;
        }

        if (occurrences == 0)
            return new ManagedBuffer(buffer, ownsMemory: false);

        var resultSize = buffer.Length + (newPattern.Length - oldPattern.Length) * occurrences;
        var result = Create(resultSize, allocator);
        var resultSpan = result.Memory.Span;

        // Perform replacement
        var readIndex = 0;
        var writeIndex = 0;
        
        while ((index = Find(bufferSpan.Slice(readIndex), oldPatternSpan)) >= 0)
        {
            // Copy data before the pattern
            var copyLength = index;
            bufferSpan.Slice(readIndex, copyLength).CopyTo(resultSpan.Slice(writeIndex));
            writeIndex += copyLength;
            
            // Copy new pattern
            newPatternSpan.CopyTo(resultSpan.Slice(writeIndex));
            writeIndex += newPatternSpan.Length;
            
            readIndex += copyLength + oldPatternSpan.Length;
        }

        // Copy remaining data
        if (readIndex < bufferSpan.Length)
        {
            bufferSpan.Slice(readIndex).CopyTo(resultSpan.Slice(writeIndex));
        }

        return result;
    }

    /// <summary>
    /// Creates a read-only view of a buffer.
    /// </summary>
    /// <param name="buffer">The buffer to create a view of.</param>
    /// <param name="offset">Offset into the buffer.</param>
    /// <param name="length">Length of the view.</param>
    /// <returns>A read-only buffer view.</returns>
    public static ReadOnlyMemory<byte> AsReadOnly(
        this ManagedBuffer buffer,
        int offset = 0,
        int length = -1)
    {
        if (length < 0)
            length = buffer.Memory.Length - offset;

        ValidateSliceParameters(buffer.Memory.Length, offset, length);
        return buffer.Memory.Slice(offset, length).AsReadOnly();
    }

    /// <summary>
    /// Converts a buffer to a hex string representation.
    /// </summary>
    /// <param name="buffer">The buffer to convert.</param>
    /// <param name="offset">Starting offset.</param>
    /// <param name="length">Number of bytes to convert.</param>
    /// <param name="uppercase">Whether to use uppercase hex digits.</param>
    /// <returns>Hex string representation of the buffer.</returns>
    public static string ToHexString(
        this ReadOnlyMemory<byte> buffer,
        int offset = 0,
        int length = -1,
        bool uppercase = false)
    {
        if (length < 0)
            length = buffer.Length - offset;

        ValidateSliceParameters(buffer.Length, offset, length);

        if (length == 0)
            return string.Empty;

        var format = uppercase ? "X2" : "x2";
        var span = buffer.Span.Slice(offset, length);
        
        return string.Create(span.Length * 2, span, (chars, data) =>
        {
            for (var i = 0; i < data.Length; i++)
            {
                var hex = data[i].ToString(format);
                chars[i * 2] = hex[0];
                chars[i * 2 + 1] = hex[1];
            }
        });
    }

    /// <summary>
    /// Parses a hex string into a buffer.
    /// </summary>
    /// <param name="hexString">The hex string to parse.</param>
    /// <param name="allocator">Optional allocator for the result buffer.</param>
    /// <returns>Parsed buffer.</returns>
    public static ManagedBuffer FromHexString(string hexString, IMemoryAllocator? allocator = null)
    {
        if (string.IsNullOrEmpty(hexString))
            return ManagedBuffer.Empty;

        if (hexString.Length % 2 != 0)
            throw new ArgumentException("Hex string must have an even length", nameof(hexString));

        var buffer = Create(hexString.Length / 2, allocator);
        var span = buffer.Memory.Span;

        for (var i = 0; i < hexString.Length; i += 2)
        {
            span[i / 2] = Convert.ToByte(hexString.Substring(i, 2), 16);
        }

        return buffer;
    }

    /// <summary>
    /// Compresses a buffer using the built-in compression algorithm.
    /// </summary>
    /// <param name="buffer">The buffer to compress.</param>
    /// <param name="allocator">Optional allocator for the result buffer.</param>
    /// <returns>Compressed buffer.</returns>
    public static ManagedBuffer Compress(
        this ReadOnlyMemory<byte> buffer,
        IMemoryAllocator? allocator = null)
    {
        // Simple run-length encoding for demonstration
        // In a real implementation, you'd use proper compression algorithms
        var input = buffer.Span;
        var compressed = new List<byte>();

        if (input.IsEmpty)
            return ManagedBuffer.Empty;

        var currentByte = input[0];
        var count = 1;

        for (var i = 1; i < input.Length; i++)
        {
            if (input[i] == currentByte && count < 255)
            {
                count++;
            }
            else
            {
                compressed.Add((byte)count);
                compressed.Add(currentByte);
                currentByte = input[i];
                count = 1;
            }
        }

        // Add the last run
        compressed.Add((byte)count);
        compressed.Add(currentByte);

        var result = Create(compressed.Count, allocator);
        compressed.CopyTo(result.Memory.Span);

        return result;
    }

    /// <summary>
    /// Decompresses a buffer that was compressed with the Compress method.
    /// </summary>
    /// <param name="buffer">The compressed buffer.</param>
    /// <param name="allocator">Optional allocator for the result buffer.</param>
    /// <returns>Decompressed buffer.</returns>
    public static ManagedBuffer Decompress(
        this ReadOnlyMemory<byte> buffer,
        IMemoryAllocator? allocator = null)
    {
        var input = buffer.Span;
        var decompressed = new List<byte>();

        for (var i = 0; i < input.Length - 1; i += 2)
        {
            var count = input[i];
            var value = input[i + 1];

            for (var j = 0; j < count; j++)
            {
                decompressed.Add(value);
            }
        }

        var result = Create(decompressed.Count, allocator);
        decompressed.CopyTo(result.Memory.Span);

        return result;
    }

    /// <summary>
    /// Validates that two buffers contain identical data.
    /// </summary>
    /// <param name="first">First buffer.</param>
    /// <param name="second">Second buffer.</param>
    /// <returns>True if buffers contain identical data.</returns>
    public static bool SequenceEqual(this ReadOnlyMemory<byte> first, ReadOnlyMemory<byte> second)
    {
        return first.Span.SequenceEqual(second.Span);
    }

    private static void ValidateCopyParameters(
        ReadOnlyMemory<byte> source,
        Memory<byte> destination,
        int sourceOffset,
        int destinationOffset,
        int length)
    {
        if (sourceOffset < 0 || sourceOffset > source.Length)
            throw new ArgumentOutOfRangeException(nameof(sourceOffset));
        
        if (destinationOffset < 0 || destinationOffset > destination.Length)
            throw new ArgumentOutOfRangeException(nameof(destinationOffset));
        
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        
        if (sourceOffset + length > source.Length)
            throw new ArgumentException("Source range exceeds buffer bounds", nameof(length));
        
        if (destinationOffset + length > destination.Length)
            throw new ArgumentException("Destination range exceeds buffer bounds", nameof(length));
    }

    private static void ValidateSliceParameters(int bufferLength, int offset, int length)
    {
        if (offset < 0 || offset > bufferLength)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        if (length < 0 || offset + length > bufferLength)
            throw new ArgumentOutOfRangeException(nameof(length));
    }

    private static bool TryGetUnderlyingArray(
        Memory<byte> memory,
        out byte[]? array,
        out int offset)
    {
        if (MemoryMarshal.TryGetArray(memory, out var arraySegment))
        {
            array = arraySegment.Array;
            offset = arraySegment.Offset;
            return true;
        }

        array = null;
        offset = 0;
        return false;
    }

    private static bool TryGetUnderlyingArray(
        ReadOnlyMemory<byte> memory,
        out byte[]? array,
        out int offset)
    {
        if (MemoryMarshal.TryGetArray(memory, out var arraySegment))
        {
            array = arraySegment.Array;
            offset = arraySegment.Offset;
            return true;
        }

        array = null;
        offset = 0;
        return false;
    }

    private static IMemoryAllocator GetDefaultAllocator()
    {
        // Return a thread-safe default allocator
        return ArrayPoolAllocator.Shared;
    }
}

/// <summary>
/// Represents a managed buffer with safe memory handling.
/// </summary>
public sealed class ManagedBuffer : IDisposable
{
    private Memory<byte> _memory;
    private readonly bool _ownsMemory;
    private bool _disposed;

    /// <summary>
    /// Gets an empty managed buffer.
    /// </summary>
    public static readonly ManagedBuffer Empty = new ManagedBuffer(Memory<byte>.Empty, false);

    /// <summary>
    /// Initializes a new instance of the ManagedBuffer class.
    /// </summary>
    /// <param name="memory">The underlying memory.</param>
    /// <param name="ownsMemory">Whether this buffer owns the memory and should dispose it.</param>
    internal ManagedBuffer(Memory<byte> memory, bool ownsMemory)
    {
        _memory = memory;
        _ownsMemory = ownsMemory;
    }

    /// <summary>
    /// Gets the underlying memory buffer.
    /// </summary>
    public Memory<byte> Memory
    {
        get
        {
            ThrowIfDisposed();
            return _memory;
        }
    }

    /// <summary>
    /// Gets a span over the memory buffer.
    /// </summary>
    public Span<byte> Span
    {
        get
        {
            ThrowIfDisposed();
            return _memory.Span;
        }
    }

    /// <summary>
    /// Gets the length of the buffer in bytes.
    /// </summary>
    public int Length => _memory.Length;

    /// <summary>
    /// Gets whether the buffer is empty.
    /// </summary>
    public bool IsEmpty => _memory.IsEmpty;

    /// <summary>
    /// Gets a slice of the buffer.
    /// </summary>
    /// <param name="start">Starting index.</param>
    /// <param name="length">Length of the slice.</param>
    /// <returns>A sliced managed buffer.</returns>
    public ManagedBuffer Slice(int start, int length)
    {
        ThrowIfDisposed();
        
        if (start < 0 || start > _memory.Length)
            throw new ArgumentOutOfRangeException(nameof(start));
        
        if (length < 0 || start + length > _memory.Length)
            throw new ArgumentOutOfRangeException(nameof(length));

        var slicedMemory = _memory.Slice(start, length);
        return new ManagedBuffer(slicedMemory, false); // Slices don't own the memory
    }

    /// <summary>
    /// Implicit conversion to ReadOnlyMemory&lt;byte&gt;.
    /// </summary>
    /// <param name="buffer">The managed buffer.</param>
    /// <returns>Read-only memory view.</returns>
    public static implicit operator ReadOnlyMemory<byte>(ManagedBuffer buffer)
    {
        return buffer._memory;
    }

    /// <summary>
    /// Implicit conversion to Memory&lt;byte&gt;.
    /// </summary>
    /// <param name="buffer">The managed buffer.</param>
    /// <returns>Memory view.</returns>
    public static implicit operator Memory<byte>(ManagedBuffer buffer)
    {
        return buffer._memory;
    }

    public void Dispose()
    {
        if (_disposed || !_ownsMemory)
            return;

        _disposed = true;
        
        // Return memory to the allocator if it was rented
        if (_memory is IMemoryOwner<byte> owner)
        {
            owner.Dispose();
        }
        else if (MemoryMarshal.TryGetArray(_memory, out var arraySegment) && arraySegment.Array != null)
        {
            // Return to shared array pool
            ArrayPool<byte>.Shared.Return(arraySegment.Array);
        }

        _memory = Memory<byte>.Empty;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/// <summary>
/// Represents a managed buffer with a specific element type.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
public sealed class ManagedBuffer<T> : IDisposable
    where T : unmanaged
{
    private Memory<T> _memory;
    private readonly bool _ownsMemory;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the ManagedBuffer class.
    /// </summary>
    /// <param name="memory">The underlying memory.</param>
    /// <param name="ownsMemory">Whether this buffer owns the memory and should dispose it.</param>
    internal ManagedBuffer(Memory<T> memory, bool ownsMemory)
    {
        _memory = memory;
        _ownsMemory = ownsMemory;
    }

    /// <summary>
    /// Gets the underlying memory buffer.
    /// </summary>
    public Memory<T> Memory
    {
        get
        {
            ThrowIfDisposed();
            return _memory;
        }
    }

    /// <summary>
    /// Gets a span over the memory buffer.
    /// </summary>
    public Span<T> Span
    {
        get
        {
            ThrowIfDisposed();
            return _memory.Span;
        }
    }

    /// <summary>
    /// Gets the length of the buffer in elements.
    /// </summary>
    public int Length => _memory.Length;

    /// <summary>
    /// Gets the buffer size in bytes.
    /// </summary>
    public int ByteLength => _memory.Length * Unsafe.SizeOf<T>();

    /// <summary>
    /// Gets whether the buffer is empty.
    /// </summary>
    public bool IsEmpty => _memory.IsEmpty;

    /// <summary>
    /// Gets the element at the specified index.
    /// </summary>
    /// <param name="index">The index of the element to get.</param>
    /// <returns>The element at the specified index.</returns>
    public T this[int index]
    {
        get
        {
            ThrowIfDisposed();
            if (index < 0 || index >= _memory.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _memory.Span[index];
        }
        set
        {
            ThrowIfDisposed();
            if (index < 0 || index >= _memory.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            _memory.Span[index] = value;
        }
    }

    public void Dispose()
    {
        if (_disposed || !_ownsMemory)
            return;

        _disposed = true;
        
        // Return memory to the allocator if it was rented
        if (_memory is IMemoryOwner<T> owner)
        {
            owner.Dispose();
        }

        _memory = Memory<T>.Empty;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/// <summary>
/// Extension methods for ArrayPoolAllocator to provide shared instance access.
/// </summary>
public static class ArrayPoolAllocatorExtensions
{
    private static readonly Lazy<ArrayPoolAllocator> SharedInstance = new(() => new ArrayPoolAllocator());

    /// <summary>
    /// Gets the shared ArrayPoolAllocator instance.
    /// </summary>
    public static ArrayPoolAllocator Shared => SharedInstance.Value;
}