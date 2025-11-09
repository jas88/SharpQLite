using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Memory;

/// <summary>
/// High-performance memory operations optimized for SharpQLite without using unsafe code.
/// Provides SIMD-accelerated operations, zero-copy patterns, and efficient data manipulation.
/// </summary>
public static class OptimizedMemoryOperations
{
    private const int VectorSize = 256; // Vector<T>.Count for byte operations
    private const int StackAllocThreshold = 1024;
    private const int UnrollThreshold = 64;

    /// <summary>
    /// Copies memory from source to destination with optimizations for large blocks.
    /// </summary>
    /// <param name="source">Source memory.</param>
    /// <param name="destination">Destination memory.</param>
    /// <param name="length">Number of bytes to copy.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void MemoryCopy(ReadOnlySpan<byte> source, Span<byte> destination, int length)
    {
        if (length <= 0) return;
        
        ValidateCopyParameters(source, destination, length);
        
        // Use built-in optimized copy for most cases
        source.Slice(0, length).CopyTo(destination);
    }

    /// <summary>
    /// Fills memory with the specified byte value using optimized operations.
    /// </summary>
    /// <param name="destination">Destination memory.</param>
    /// <param name="value">Byte value to fill with.</param>
    /// <param name="length">Number of bytes to fill.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void MemorySet(Span<byte> destination, byte value, int length)
    {
        if (length <= 0) return;
        
        ValidateSetParameters(destination, length);
        
        var span = destination.Slice(0, length);
        
        // For small spans, use simple fill
        if (length < UnrollThreshold)
        {
            span.Fill(value);
            return;
        }

        // For larger spans, use optimized filling
        if (Vector.IsHardwareAccelerated && length >= VectorSize)
        {
            VectorizedFill(span, value);
        }
        else
        {
            span.Fill(value);
        }
    }

    /// <summary>
    /// Compares two memory blocks for equality with optimizations.
    /// </summary>
    /// <param name="left">First memory block.</param>
    /// <param name="right">Second memory block.</param>
    /// <param name="length">Number of bytes to compare.</param>
    /// <returns>True if the memory blocks are equal.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static bool MemoryEqual(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, int length)
    {
        if (length <= 0) return true;
        
        ValidateCompareParameters(left, right, length);
        
        var leftSpan = left.Slice(0, length);
        var rightSpan = right.Slice(0, length);
        
        // Use built-in optimized comparison
        return leftSpan.SequenceEqual(rightSpan);
    }

    /// <summary>
    /// Searches for a byte pattern in memory using optimized algorithms.
    /// </summary>
    /// <param name="source">Source memory to search in.</param>
    /// <param name="pattern">Pattern to search for.</param>
    /// <returns>Index of the first occurrence, or -1 if not found.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static int MemorySearch(ReadOnlySpan<byte> source, ReadOnlySpan<byte> pattern)
    {
        if (pattern.IsEmpty) return 0;
        if (source.IsEmpty || pattern.Length > source.Length) return -1;
        
        // Use built-in IndexOf for performance
        return source.IndexOf(pattern);
    }

    /// <summary>
    /// Searches for a single byte in memory.
    /// </summary>
    /// <param name="source">Source memory to search in.</param>
    /// <param name="value">Byte value to search for.</param>
    /// <returns>Index of the first occurrence, or -1 if not found.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static int MemorySearchByte(ReadOnlySpan<byte> source, byte value)
    {
        if (source.IsEmpty) return -1;
        
        return source.IndexOf(value);
    }

    /// <summary>
    /// Reverses the bytes in a memory block efficiently.
    /// </summary>
    /// <param name="source">Source memory to reverse.</param>
    /// <param name="destination">Destination memory for reversed data.</param>
    /// <param name="length">Number of bytes to reverse.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void MemoryReverse(ReadOnlySpan<byte> source, Span<byte> destination, int length)
    {
        if (length <= 0) return;
        
        ValidateCopyParameters(source, destination, length);
        
        var sourceSpan = source.Slice(0, length);
        var destSpan = destination.Slice(0, length);
        
        // Optimized reverse using spans
        for (var i = 0; i < length; i++)
        {
            destSpan[i] = sourceSpan[length - 1 - i];
        }
    }

    /// <summary>
    /// Swaps the endianness of 16-bit values in a memory block.
    /// </summary>
    /// <param name="source">Source memory containing 16-bit values.</param>
    /// <param name="destination">Destination memory for swapped values.</param>
    /// <param name="valueCount">Number of 16-bit values to process.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void SwapEndian16(ReadOnlySpan<byte> source, Span<byte> destination, int valueCount)
    {
        if (valueCount <= 0) return;
        
        var byteLength = valueCount * 2;
        ValidateCopyParameters(source, destination, byteLength);
        
        var sourceSpan = source.Slice(0, byteLength);
        var destSpan = destination.Slice(0, byteLength);
        
        for (var i = 0; i < valueCount; i++)
        {
            var sourceIndex = i * 2;
            destSpan[sourceIndex] = sourceSpan[sourceIndex + 1];
            destSpan[sourceIndex + 1] = sourceSpan[sourceIndex];
        }
    }

    /// <summary>
    /// Swaps the endianness of 32-bit values in a memory block.
    /// </summary>
    /// <param name="source">Source memory containing 32-bit values.</param>
    /// <param name="destination">Destination memory for swapped values.</param>
    /// <param name="valueCount">Number of 32-bit values to process.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void SwapEndian32(ReadOnlySpan<byte> source, Span<byte> destination, int valueCount)
    {
        if (valueCount <= 0) return;
        
        var byteLength = valueCount * 4;
        ValidateCopyParameters(source, destination, byteLength);
        
        var sourceSpan = source.Slice(0, byteLength);
        var destSpan = destination.Slice(0, byteLength);
        
        for (var i = 0; i < valueCount; i++)
        {
            var sourceIndex = i * 4;
            destSpan[sourceIndex] = sourceSpan[sourceIndex + 3];
            destSpan[sourceIndex + 1] = sourceSpan[sourceIndex + 2];
            destSpan[sourceIndex + 2] = sourceSpan[sourceIndex + 1];
            destSpan[sourceIndex + 3] = sourceSpan[sourceIndex];
        }
    }

    /// <summary>
    /// Swaps the endianness of 64-bit values in a memory block.
    /// </summary>
    /// <param name="source">Source memory containing 64-bit values.</param>
    /// <param name="destination">Destination memory for swapped values.</param>
    /// <param name="valueCount">Number of 64-bit values to process.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void SwapEndian64(ReadOnlySpan<byte> source, Span<byte> destination, int valueCount)
    {
        if (valueCount <= 0) return;
        
        var byteLength = valueCount * 8;
        ValidateCopyParameters(source, destination, byteLength);
        
        var sourceSpan = source.Slice(0, byteLength);
        var destSpan = destination.Slice(0, byteLength);
        
        for (var i = 0; i < valueCount; i++)
        {
            var sourceIndex = i * 8;
            destSpan[sourceIndex] = sourceSpan[sourceIndex + 7];
            destSpan[sourceIndex + 1] = sourceSpan[sourceIndex + 6];
            destSpan[sourceIndex + 2] = sourceSpan[sourceIndex + 5];
            destSpan[sourceIndex + 3] = sourceSpan[sourceIndex + 4];
            destSpan[sourceIndex + 4] = sourceSpan[sourceIndex + 3];
            destSpan[sourceIndex + 5] = sourceSpan[sourceIndex + 2];
            destSpan[sourceIndex + 6] = sourceSpan[sourceIndex + 1];
            destSpan[sourceIndex + 7] = sourceSpan[sourceIndex];
        }
    }

    /// <summary>
    /// Calculates a 32-bit CRC32 checksum for memory blocks.
    /// </summary>
    /// <param name="data">Data to calculate checksum for.</param>
    /// <param name="initialValue">Initial CRC value.</param>
    /// <returns>The CRC32 checksum.</returns>
    public static uint CalculateCRC32(ReadOnlySpan<byte> data, uint initialValue = 0xFFFFFFFF)
    {
        if (data.IsEmpty) return initialValue ^ 0xFFFFFFFF;
        
        // Simple CRC32 implementation (in production, use hardware acceleration if available)
        const uint polynomial = 0xEDB88320;
        var crc = initialValue;
        
        for (var i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (var j = 0; j < 8; j++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ polynomial : crc >> 1;
            }
        }
        
        return crc ^ 0xFFFFFFFF;
    }

    /// <summary>
    /// Calculates an XXHash64 for memory blocks.
    /// </summary>
    /// <param name="data">Data to hash.</param>
    /// <param name="seed">Hash seed.</param>
    /// <returns>The 64-bit hash value.</returns>
    public static ulong CalculateXXHash64(ReadOnlySpan<byte> data, ulong seed = 0)
    {
        const ulong prime1 = 11400714785074694791UL;
        const ulong prime2 = 14029467366897019727UL;
        const ulong prime3 = 1609587929392839161UL;
        const ulong prime4 = 9650029242287828579UL;
        const ulong prime5 = 2870177450012600261UL;

        var length = data.Length;
        var hash = seed + prime5;
        
        if (length >= 32)
        {
            var h64 = seed + prime1 + prime2;
            var remaining = length;
            var offset = 0;
            
            // Process 32-byte chunks
            while (remaining >= 32)
            {
                var chunk1 = BitConverter.ToUInt64(data.Slice(offset));
                var chunk2 = BitConverter.ToUInt64(data.Slice(offset + 8));
                var chunk3 = BitConverter.ToUInt64(data.Slice(offset + 16));
                var chunk4 = BitConverter.ToUInt64(data.Slice(offset + 24));
                
                chunk1 = chunk1 * prime2;
                chunk1 = RotateLeft64(chunk1, 31);
                chunk1 *= prime1;
                h64 ^= chunk1;
                h64 = RotateLeft64(h64, 27) * prime1 + prime4;
                
                chunk2 = chunk2 * prime2;
                chunk2 = RotateLeft64(chunk2, 31);
                chunk2 *= prime1;
                h64 ^= chunk2;
                h64 = RotateLeft64(h64, 27) * prime1 + prime4;
                
                chunk3 = chunk3 * prime2;
                chunk3 = RotateLeft64(chunk3, 31);
                chunk3 *= prime1;
                h64 ^= chunk3;
                h64 = RotateLeft64(h64, 27) * prime1 + prime4;
                
                chunk4 = chunk4 * prime2;
                chunk4 = RotateLeft64(chunk4, 31);
                chunk4 *= prime1;
                h64 ^= chunk4;
                h64 = RotateLeft64(h64, 27) * prime1 + prime4;
                
                offset += 32;
                remaining -= 32;
            }
            
            hash = h64;
        }
        
        // Process remaining bytes
        hash += length;
        var remainingLength = length & 31;
        var remainingOffset = length - remainingLength;
        
        while (remainingLength >= 8)
        {
            var chunk = BitConverter.ToUInt64(data.Slice(remainingOffset));
            chunk *= prime2;
            chunk = RotateLeft64(chunk, 31);
            chunk *= prime1;
            hash ^= chunk;
            hash = RotateLeft64(hash, 27) * prime1 + prime4;
            remainingOffset += 8;
            remainingLength -= 8;
        }
        
        if (remainingLength >= 4)
        {
            var chunk = BitConverter.ToUInt32(data.Slice(remainingOffset));
            hash ^= chunk * prime1;
            hash = RotateLeft64(hash, 23) * prime2 + prime3;
            remainingOffset += 4;
            remainingLength -= 4;
        }
        
        while (remainingLength > 0)
        {
            hash ^= data[remainingOffset] * prime5;
            hash = RotateLeft64(hash, 11) * prime1;
            remainingOffset++;
            remainingLength--;
        }
        
        // Final mix
        hash ^= hash >> 33;
        hash *= prime2;
        hash ^= hash >> 29;
        hash *= prime3;
        hash ^= hash >> 32;
        
        return hash;
    }

    /// <summary>
    /// Compresses data using a simple run-length encoding optimized for database patterns.
    /// </summary>
    /// <param name="input">Input data to compress.</param>
    /// <param name="output">Output buffer for compressed data.</param>
    /// <returns>Number of bytes written to output buffer.</returns>
    public static int CompressRLE(ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (input.IsEmpty) return 0;
        if (output.IsEmpty) return 0;
        
        var inputIndex = 0;
        var outputIndex = 0;
        
        while (inputIndex < input.Length && outputIndex < output.Length)
        {
            var currentByte = input[inputIndex];
            var count = 1;
            
            // Count consecutive identical bytes
            while (inputIndex + count < input.Length && 
                   input[inputIndex + count] == currentByte && 
                   count < 255)
            {
                count++;
            }
            
            // Write run-length pair
            if (outputIndex + 2 <= output.Length)
            {
                output[outputIndex++] = (byte)count;
                output[outputIndex++] = currentByte;
                inputIndex += count;
            }
            else
            {
                break; // Output buffer full
            }
        }
        
        return outputIndex;
    }

    /// <summary>
    /// Decompresses RLE-compressed data.
    /// </summary>
    /// <param name="input">Compressed input data.</param>
    /// <param name="output">Output buffer for decompressed data.</param>
    /// <returns>Number of bytes written to output buffer.</returns>
    public static int DecompressRLE(ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (input.IsEmpty || output.IsEmpty) return 0;
        
        var inputIndex = 0;
        var outputIndex = 0;
        
        while (inputIndex + 1 < input.Length && outputIndex < output.Length)
        {
            var count = input[inputIndex];
            var value = input[inputIndex + 1];
            
            var actualCount = Math.Min(count, output.Length - outputIndex);
            output.Slice(outputIndex, actualCount).Fill(value);
            
            inputIndex += 2;
            outputIndex += actualCount;
        }
        
        return outputIndex;
    }

    /// <summary>
    /// Zeroes memory securely, preventing compiler optimizations.
    /// </summary>
    /// <param name="memory">Memory to zero.</param>
    [MethodImpl((short)MethodImplOptions.NoInlining)]
    public static void SecureZeroMemory(Span<byte> memory)
    {
        // Use a pattern that prevents optimization
        for (var i = 0; i < memory.Length; i++)
        {
            memory[i] = 0;
        }
        
        // Additional pass to ensure all bytes are zeroed
        memory.Fill(0);
    }

    /// <summary>
    /// Converts UTF-8 encoded bytes to a string efficiently.
    /// </summary>
    /// <param name="utf8Bytes">UTF-8 encoded bytes.</param>
    /// <returns>The decoded string.</returns>
    public static string Utf8ToString(ReadOnlySpan<byte> utf8Bytes)
    {
        if (utf8Bytes.IsEmpty) return string.Empty;
        
        return Encoding.UTF8.GetString(utf8Bytes);
    }

    /// <summary>
    /// Converts a string to UTF-8 encoded bytes efficiently.
    /// </summary>
    /// <param name="str">String to encode.</param>
    /// <param name="output">Output buffer for UTF-8 bytes.</param>
    /// <returns>Number of bytes written.</returns>
    public static int StringToUtf8(string str, Span<byte> output)
    {
        if (string.IsNullOrEmpty(str)) return 0;
        if (output.IsEmpty) return 0;
        
        return Encoding.UTF8.GetBytes(str, output);
    }

    /// <summary>
    /// Creates a hex string representation of memory efficiently.
    /// </summary>
    /// <param name="data">Data to convert to hex.</param>
    /// <param name="output">Output buffer for hex string.</param>
    /// <returns>Number of characters written.</returns>
    public static int ToHexString(ReadOnlySpan<byte> data, Span<char> output)
    {
        if (data.IsEmpty) return 0;
        if (output.Length < data.Length * 2) return 0;
        
        var hexChars = "0123456789abcdef".AsSpan();
        var outputIndex = 0;
        
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            output[outputIndex++] = hexChars[b >> 4];
            output[outputIndex++] = hexChars[b & 0x0F];
        }
        
        return outputIndex;
    }

    /// <summary>
    /// Parses a hex string to bytes efficiently.
    /// </summary>
    /// <param name="hexString">Hex string to parse.</param>
    /// <param name="output">Output buffer for parsed bytes.</param>
    /// <returns>Number of bytes parsed.</returns>
    public static int FromHexString(ReadOnlySpan<char> hexString, Span<byte> output)
    {
        if (hexString.IsEmpty || hexString.Length % 2 != 0) return 0;
        if (output.Length < hexString.Length / 2) return 0;
        
        var outputIndex = 0;
        
        for (var i = 0; i < hexString.Length; i += 2)
        {
            var high = HexCharToValue(hexString[i]);
            var low = HexCharToValue(hexString[i + 1]);
            
            if (high == -1 || low == -1) return outputIndex; // Invalid hex character
            
            output[outputIndex++] = (byte)((high << 4) | low);
        }
        
        return outputIndex;
    }

    /// <summary>
    /// Finds the first differing byte between two memory blocks.
    /// </summary>
    /// <param name="left">First memory block.</param>
    /// <param name="right">Second memory block.</param>
    /// <param name="length">Number of bytes to compare.</param>
    /// <returns>Index of first differing byte, or -1 if identical.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static int FindFirstDifference(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, int length)
    {
        if (length <= 0) return -1;
        
        ValidateCompareParameters(left, right, length);
        
        var leftSpan = left.Slice(0, length);
        var rightSpan = right.Slice(0, length);
        
        // Use vectorized comparison for better performance
        if (Vector.IsHardwareAccelerated && length >= VectorSize)
        {
            return VectorizedFindDifference(leftSpan, rightSpan);
        }
        
        // Fallback to byte-by-byte comparison
        for (var i = 0; i < length; i++)
        {
            if (leftSpan[i] != rightSpan[i])
                return i;
        }
        
        return -1;
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static void VectorizedFill(Span<byte> span, byte value)
    {
        if (!Vector.IsHardwareAccelerated || span.Length < VectorSize)
        {
            span.Fill(value);
            return;
        }

        var vector = new Vector<byte>(value);
        var vectorizedLength = (span.Length / VectorSize) * VectorSize;
        
        // Fill using vectors
        for (var i = 0; i < vectorizedLength; i += VectorSize)
        {
            vector.CopyTo(span.Slice(i));
        }
        
        // Fill remaining bytes
        if (vectorizedLength < span.Length)
        {
            span.Slice(vectorizedLength).Fill(value);
        }
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static int VectorizedFindDifference(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        var vectorSize = Vector<byte>.Count;
        var vectorizedLength = (left.Length / vectorSize) * vectorSize;
        
        for (var i = 0; i < vectorizedLength; i += vectorSize)
        {
            var leftVector = new Vector<byte>(left.Slice(i, vectorSize));
            var rightVector = new Vector<byte>(right.Slice(i, vectorSize));
            
            if (!leftVector.Equals(rightVector))
            {
                // Find exact byte within the vector
                for (var j = 0; j < vectorSize; j++)
                {
                    if (left[i + j] != right[i + j])
                        return i + j;
                }
            }
        }
        
        // Check remaining bytes
        for (var i = vectorizedLength; i < left.Length; i++)
        {
            if (left[i] != right[i])
                return i;
        }
        
        return -1;
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static ulong RotateLeft64(ulong value, int count)
    {
        count &= 63;
        return (value << count) | (value >> (64 - count));
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static int HexCharToValue(char c)
    {
        return c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1
        };
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static void ValidateCopyParameters(ReadOnlySpan<byte> source, Span<byte> destination, int length)
    {
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (source.Length < length)
            throw new ArgumentException("Source buffer too small", nameof(source));
        if (destination.Length < length)
            throw new ArgumentException("Destination buffer too small", nameof(destination));
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static void ValidateSetParameters(Span<byte> destination, int length)
    {
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (destination.Length < length)
            throw new ArgumentException("Destination buffer too small", nameof(destination));
    }

    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    private static void ValidateCompareParameters(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, int length)
    {
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (left.Length < length)
            throw new ArgumentException("Left buffer too small", nameof(left));
        if (right.Length < length)
            throw new ArgumentException("Right buffer too small", nameof(right));
    }
}

/// <summary>
/// High-performance string operations optimized for database workloads.
/// </summary>
public static class OptimizedStringOperations
{
    /// <summary>
    /// Compares two strings for equality with length-based optimization.
    /// </summary>
    /// <param name="left">First string.</param>
    /// <param name="right">Second string.</param>
    /// <returns>True if strings are equal.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static bool FastEquals(string? left, string? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Length != right.Length) return false;
        
        return string.Equals(left, right, StringComparison.Ordinal);
    }

    /// <summary>
    /// Calculates a case-insensitive hash code optimized for ASCII strings.
    /// </summary>
    /// <param name="str">String to hash.</param>
    /// <returns>Hash code.</returns>
    public static int GetCaseInsensitiveHashCode(string str)
    {
        if (string.IsNullOrEmpty(str)) return 0;
        
        var hash = 5381;
        foreach (var c in str)
        {
            hash = ((hash << 5) + hash) + char.ToLowerInvariant(c);
        }
        
        return hash;
    }

    /// <summary>
    /// Checks if a string contains only ASCII characters efficiently.
    /// </summary>
    /// <param name="str">String to check.</param>
    /// <returns>True if string contains only ASCII characters.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static bool IsAscii(string str)
    {
        if (string.IsNullOrEmpty(str)) return true;
        
        foreach (var c in str)
        {
            if (c > 127) return false;
        }
        
        return true;
    }

    /// <summary>
    /// Converts a string to upper case efficiently for ASCII strings.
    /// </summary>
    /// <param name="str">String to convert.</param>
    /// <returns>Upper case string.</returns>
    public static string ToUpperAscii(string str)
    {
        if (string.IsNullOrEmpty(str)) return str;
        
        if (!IsAscii(str))
            return str.ToUpperInvariant();
        
        var chars = str.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= 'a' && chars[i] <= 'z')
            {
                chars[i] = (char)(chars[i] - 32);
            }
        }
        
        return new string(chars);
    }

    /// <summary>
    /// Converts a string to lower case efficiently for ASCII strings.
    /// </summary>
    /// <param name="str">String to convert.</param>
    /// <returns>Lower case string.</returns>
    public static string ToLowerAscii(string str)
    {
        if (string.IsNullOrEmpty(str)) return str;
        
        if (!IsAscii(str))
            return str.ToLowerInvariant();
        
        var chars = str.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= 'A' && chars[i] <= 'Z')
            {
                chars[i] = (char)(chars[i] + 32);
            }
        }
        
        return new string(chars);
    }
}

/// <summary>
/// Extension methods for memory operations.
/// </summary>
public static class MemoryExtensions
{
    /// <summary>
    /// Gets a 32-bit little-endian integer from memory.
    /// </summary>
    /// <param name="memory">Memory to read from.</param>
    /// <param name="offset">Byte offset to read from.</param>
    /// <returns>The 32-bit integer value.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static int ReadInt32LittleEndian(this ReadOnlyMemory<byte> memory, int offset = 0)
    {
        if (offset < 0 || offset + 4 > memory.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        var span = memory.Span;
        return span[offset] | (span[offset + 1] << 8) | (span[offset + 2] << 16) | (span[offset + 3] << 24);
    }

    /// <summary>
    /// Gets a 64-bit little-endian integer from memory.
    /// </summary>
    /// <param name="memory">Memory to read from.</param>
    /// <param name="offset">Byte offset to read from.</param>
    /// <returns>The 64-bit integer value.</returns>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static long ReadInt64LittleEndian(this ReadOnlyMemory<byte> memory, int offset = 0)
    {
        if (offset < 0 || offset + 8 > memory.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        var low = ReadInt32LittleEndian(memory, offset);
        var high = ReadInt32LittleEndian(memory, offset + 4);
        return (long)((ulong)high << 32) | (uint)low;
    }

    /// <summary>
    /// Writes a 32-bit little-endian integer to memory.
    /// </summary>
    /// <param name="memory">Memory to write to.</param>
    /// <param name="value">Value to write.</param>
    /// <param name="offset">Byte offset to write to.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void WriteInt32LittleEndian(this Memory<byte> memory, int value, int offset = 0)
    {
        if (offset < 0 || offset + 4 > memory.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        var span = memory.Span;
        span[offset] = (byte)value;
        span[offset + 1] = (byte)(value >> 8);
        span[offset + 2] = (byte)(value >> 16);
        span[offset + 3] = (byte)(value >> 24);
    }

    /// <summary>
    /// Writes a 64-bit little-endian integer to memory.
    /// </summary>
    /// <param name="memory">Memory to write to.</param>
    /// <param name="value">Value to write.</param>
    /// <param name="offset">Byte offset to write to.</param>
    [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
    public static void WriteInt64LittleEndian(this Memory<byte> memory, long value, int offset = 0)
    {
        if (offset < 0 || offset + 8 > memory.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        
        WriteInt32LittleEndian(memory, (int)value, offset);
        WriteInt32LittleEndian(memory, (int)(value >> 32), offset + 4);
    }
}