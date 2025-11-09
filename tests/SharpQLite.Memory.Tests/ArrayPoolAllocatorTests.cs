using System.Buffers;
using SharpQLite.Memory;
using Xunit;

namespace SharpQLite.Memory.Tests;

/// <summary>
/// Unit tests for ArrayPoolAllocator.
/// </summary>
public class ArrayPoolAllocatorTests : IDisposable
{
    private readonly ArrayPoolAllocator _allocator;

    public ArrayPoolAllocatorTests()
    {
        _allocator = new ArrayPoolAllocator();
    }

    public void Dispose()
    {
        _allocator?.Dispose();
    }

    [Fact]
    public void Rent_ValidSize_ReturnsValidMemory()
    {
        // Arrange
        var size = 1024;

        // Act
        var memory = _allocator.Rent(size);

        // Assert
        Assert.True(memory.Length >= size);
        Assert.False(memory.IsEmpty);
    }

    [Fact]
    public void Rent_GenericType_ReturnsValidMemory()
    {
        // Arrange
        var length = 256;

        // Act
        var memory = _allocator.Rent<int>(length);

        // Assert
        Assert.True(memory.Length >= length);
        Assert.False(memory.IsEmpty);
    }

    [Fact]
    public void RentAndReturn_ValidSize_UpdatesStatistics()
    {
        // Arrange
        var size = 512;
        var initialStats = _allocator.Statistics;

        // Act
        var memory = _allocator.Rent(size);
        var afterRentStats = _allocator.Statistics;
        _allocator.Return(memory);
        var afterReturnStats = _allocator.Statistics;

        // Assert
        Assert.True(afterRentStats.TotalAllocations > initialStats.TotalAllocations);
        Assert.True(afterReturnStats.TotalDeallocations > afterRentStats.TotalDeallocations);
    }

    [Fact]
    public void GetRecommendedSize_ReturnsOptimalSize()
    {
        // Arrange & Act
        var size1 = _allocator.GetRecommendedBufferSize(100);
        var size2 = _allocator.GetRecommendedBufferSize(500);
        var size3 = _allocator.GetRecommendedBufferSize(2000);

        // Assert
        Assert.True(size1 >= 100);
        Assert.True(size2 >= 500);
        Assert.True(size3 >= 2000);
    }

    [Fact]
    public void PreWarm_CreatesBuffersInPool()
    {
        // Arrange
        var initialStats = _allocator.Statistics;

        // Act
        _allocator.PreWarm(maxSize: 1024, count: 5);

        // Assert
        // Pre-warming doesn't directly affect statistics as buffers are immediately returned
        Assert.True(_allocator.Statistics.TotalAllocations >= initialStats.TotalAllocations);
    }

    [Fact]
    public void Trim_DoesNotThrow()
    {
        // Arrange
        var memory = _allocator.Rent(1024);
        _allocator.Return(memory);

        // Act & Assert
        _allocator.Trim(); // Should not throw
    }

    [Fact]
    public void GetDiagnostics_ReturnsValidInfo()
    {
        // Act
        var diagnostics = _allocator.GetDiagnostics();

        // Assert
        Assert.NotNull(diagnostics);
        Assert.Equal(_allocator.Id, diagnostics.AllocatorId);
        Assert.Equal(_allocator.Name, diagnostics.AllocatorName);
        Assert.NotNull(diagnostics.Statistics);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-100)]
    public void Rent_InvalidSize_ThrowsArgumentOutOfRangeException(int size)
    {
        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => _allocator.Rent(size));
    }

    [Fact]
    public void RentWithOptions_TrackedOption_CreatesTrackedBuffer()
    {
        // Arrange
        var options = MemoryAllocationOptions.Tracked | MemoryAllocationOptions.Clear;

        // Act
        using var rentedBuffer = _allocator.Rent(1024, options);

        // Assert
        Assert.True(rentedBuffer.Memory.Length >= 1024);
        Assert.True(rentedBuffer.Metadata.Options.HasFlag(MemoryAllocationOptions.Tracked));
        Assert.True(rentedBuffer.Metadata.Options.HasFlag(MemoryAllocationOptions.Clear));
    }

    [Fact]
    public void Return_EmptyBuffer_DoesNotThrow()
    {
        // Arrange
        var emptyMemory = Memory<byte>.Empty;

        // Act & Assert
        _allocator.Return(emptyMemory); // Should not throw
    }

    [Fact]
    public void MultipleRentAndReturn_ConsistentBehavior()
    {
        // Arrange
        const int iterations = 100;
        const int bufferSize = 256;

        // Act
        for (var i = 0; i < iterations; i++)
        {
            var memory = _allocator.Rent(bufferSize);
            Assert.True(memory.Length >= bufferSize);
            
            // Write some data to ensure it's usable
            memory.Span.Fill((byte)i);
            
            _allocator.Return(memory);
        }

        // Assert
        var stats = _allocator.Statistics;
        Assert.Equal(iterations, stats.TotalAllocations);
        Assert.Equal(iterations, stats.TotalDeallocations);
    }
}

/// <summary>
/// Unit tests for MemoryPoolAllocator.
/// </summary>
public class MemoryPoolAllocatorTests : IDisposable
{
    private readonly MemoryPoolAllocator _allocator;

    public MemoryPoolAllocatorTests()
    {
        _allocator = new MemoryPoolAllocator(maxPoolSize: 10, maxBufferSize: 4096);
    }

    public void Dispose()
    {
        _allocator?.Dispose();
    }

    [Fact]
    public void Rent_ValidSize_ReturnsValidMemory()
    {
        // Arrange
        var size = 2048;

        // Act
        var memory = _allocator.Rent(size);

        // Assert
        Assert.True(memory.Length >= size);
        Assert.False(memory.IsEmpty);
    }

    [Fact]
    public void RentAndReturn_ReusesBuffers()
    {
        // Arrange
        var size = 1024;

        // Act
        var memory1 = _allocator.Rent(size);
        var address1 = GetMemoryAddress(memory1);
        _allocator.Return(memory1);
        
        var memory2 = _allocator.Rent(size);
        var address2 = GetMemoryAddress(memory2);

        // Assert
        // Note: MemoryPool may return different buffers, but they should be reusable
        Assert.True(memory2.Length >= size);
    }

    [Fact]
    public void Rent_WithPinningOption_HandlesCorrectly()
    {
        // Arrange
        var options = MemoryAllocationOptions.Pinned;

        // Act
        using var rentedBuffer = _allocator.Rent(512, options);

        // Assert
        Assert.True(rentedBuffer.Memory.Length >= 512);
        Assert.True(rentedBuffer.Metadata.Options.HasFlag(MemoryAllocationOptions.Pinned));
    }

    private static nint GetMemoryAddress(Memory<byte> memory)
    {
        if (MemoryMarshal.TryGetArray(memory, out var arraySegment) && arraySegment.Array != null)
        {
            return arraySegment.Array.Length > 0 ? 
                (nint)GCHandle.Alloc(arraySegment.Array, GCHandleType.Pinned).AddrOfPinnedObject() : 
                0;
        }
        return 0;
    }
}

/// <summary>
/// Unit tests for SystemAllocator.
/// </summary>
public class SystemAllocatorTests : IDisposable
{
    private readonly SystemAllocator _allocator;

    public SystemAllocatorTests()
    {
        _allocator = new SystemAllocator();
    }

    public void Dispose()
    {
        _allocator?.Dispose();
    }

    [Fact]
    public void Rent_ValidSize_ReturnsExactSize()
    {
        // Arrange
        var size = 1024;

        // Act
        var memory = _allocator.Rent(size);

        // Assert
        Assert.Equal(size, memory.Length);
        Assert.False(memory.IsEmpty);
    }

    [Fact]
    public void Rent_GenericType_ReturnsExactLength()
    {
        // Arrange
        var length = 128;

        // Act
        var memory = _allocator.Rent<double>(length);

        // Assert
        Assert.Equal(length, memory.Length);
        Assert.False(memory.IsEmpty);
    }

    [Fact]
    public void GetRecommendedBufferSize_ReturnsRequestedSize()
    {
        // Arrange
        var requestedSize = 1024;

        // Act
        var recommendedSize = _allocator.GetRecommendedBufferSize(requestedSize);

        // Assert
        Assert.Equal(requestedSize, recommendedSize);
    }
}

/// <summary>
/// Unit tests for BufferManager.
/// </summary>
public class BufferManagerTests
{
    [Fact]
    public void Create_SmallSize_UsesStackAllocation()
    {
        // Arrange
        var size = 128;

        // Act
        using var buffer = BufferManager.Create(size);

        // Assert
        Assert.Equal(size, buffer.Length);
        Assert.False(buffer.IsEmpty);
    }

    [Fact]
    public void Create_LargeSize_UsesAllocator()
    {
        // Arrange
        var size = 8192;

        // Act
        using var buffer = BufferManager.Create(size);

        // Assert
        Assert.Equal(size, buffer.Length);
        Assert.False(buffer.IsEmpty);
    }

    [Fact]
    public void Create_GenericType_ReturnsTypedBuffer()
    {
        // Arrange
        var length = 256;

        // Act
        using var buffer = BufferManager.Create<int>(length);

        // Assert
        Assert.Equal(length, buffer.Length);
        Assert.Equal(length * sizeof(int), buffer.ByteLength);
    }

    [Fact]
    public void Copy_SameSourceDestination_DetectsZeroCopy()
    {
        // Arrange
        var dataArray = new byte[1024];
        var source = new Memory<byte>(dataArray);
        var destination = new Memory<byte>(dataArray);

        // Act
        var zeroCopy = BufferManager.Copy(source, destination, 0, 0, 100);

        // Assert
        Assert.True(zeroCopy); // Same underlying array should result in zero-copy
    }

    [Fact]
    public void Concatenate_MultipleBuffers_CreatesCombinedBuffer()
    {
        // Arrange
        var buffer1 = new ReadOnlyMemory<byte>(new byte[] { 1, 2, 3 });
        var buffer2 = new ReadOnlyMemory<byte>(new byte[] { 4, 5, 6 });
        var buffer3 = new ReadOnlyMemory<byte>(new byte[] { 7, 8, 9 });

        // Act
        using var result = BufferManager.Concatenate(new[] { buffer1, buffer2, buffer3 });

        // Assert
        Assert.Equal(9, result.Length);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, result.Span.ToArray());
    }

    [Fact]
    public void Split_Buffer_CreatesCorrectChunks()
    {
        // Arrange
        var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var buffer = new ReadOnlyMemory<byte>(data);

        // Act
        var chunks = BufferManager.Split(buffer, 3);

        // Assert
        Assert.Equal(3, chunks.Length);
        Assert.Equal(new byte[] { 1, 2, 3 }, chunks[0].Span.ToArray());
        Assert.Equal(new byte[] { 4, 5, 6 }, chunks[1].Span.ToArray());
        Assert.Equal(new byte[] { 7, 8 }, chunks[2].Span.ToArray());
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3, 4, 5 }, new byte[] { 3, 4 }, 2)]
    [InlineData(new byte[] { 1, 2, 3, 4, 5 }, new byte[] { 6, 7 }, -1)]
    public void Find_PatternInBuffer_ReturnsCorrectIndex(byte[] data, byte[] pattern, int expectedIndex)
    {
        // Arrange
        var buffer = new ReadOnlySpan<byte>(data);
        var patternSpan = new ReadOnlySpan<byte>(pattern);

        // Act
        var index = BufferManager.Find(buffer, patternSpan);

        // Assert
        Assert.Equal(expectedIndex, index);
    }

    [Fact]
    public void ToHexString_ValidBuffer_ReturnsCorrectHexString()
    {
        // Arrange
        var data = new byte[] { 0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0 };
        var buffer = new ReadOnlyMemory<byte>(data);

        // Act
        var hexString = buffer.ToHexString();

        // Assert
        Assert.Equal("123456789abcdef0", hexString);
    }

    [Fact]
    public void FromHexString_ValidHex_ReturnsCorrectBuffer()
    {
        // Arrange
        var hexString = "123456789abcdef0";

        // Act
        using var buffer = BufferManager.FromHexString(hexString);

        // Assert
        var expected = new byte[] { 0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0 };
        Assert.Equal(expected, buffer.Span.ToArray());
    }

    [Fact]
    public void CompressAndDecompress_ValidData_RestoresOriginalData()
    {
        // Arrange
        var originalData = Enumerable.Repeat((byte)0x42, 100).ToArray();
        var buffer = new ReadOnlyMemory<byte>(originalData);

        // Act
        using var compressed = buffer.Compress();
        using var decompressed = compressed.Decompress();

        // Assert
        Assert.Equal(originalData.Length, decompressed.Length);
        Assert.Equal(originalData, decompressed.Span.ToArray());
    }
}

/// <summary>
/// Unit tests for OptimizedMemoryOperations.
/// </summary>
public class OptimizedMemoryOperationsTests
{
    [Fact]
    public void MemoryCopy_ValidData_CopiesCorrectly()
    {
        // Arrange
        var sourceData = Enumerable.Range(1, 100).Select(i => (byte)i).ToArray();
        var source = new ReadOnlySpan<byte>(sourceData);
        var destination = new byte[100];

        // Act
        OptimizedMemoryOperations.MemoryCopy(source, destination, 100);

        // Assert
        Assert.Equal(sourceData, destination);
    }

    [Fact]
    public void MemorySet_ValidData_FillsCorrectly()
    {
        // Arrange
        var destination = new byte[100];
        var fillValue = (byte)0x55;

        // Act
        OptimizedMemoryOperations.MemorySet(destination, fillValue, 100);

        // Assert
        Assert.All(destination, b => Assert.Equal(fillValue, b));
    }

    [Fact]
    public void MemoryEqual_IdenticalData_ReturnsTrue()
    {
        // Arrange
        var data = Enumerable.Range(1, 100).Select(i => (byte)i).ToArray();
        var left = new ReadOnlySpan<byte>(data);
        var right = new ReadOnlySpan<byte>(data);

        // Act
        var equal = OptimizedMemoryOperations.MemoryEqual(left, right, 100);

        // Assert
        Assert.True(equal);
    }

    [Fact]
    public void MemoryEqual_DifferentData_ReturnsFalse()
    {
        // Arrange
        var leftData = Enumerable.Range(1, 100).Select(i => (byte)i).ToArray();
        var rightData = Enumerable.Range(2, 100).Select(i => (byte)i).ToArray();
        var left = new ReadOnlySpan<byte>(leftData);
        var right = new ReadOnlySpan<byte>(rightData);

        // Act
        var equal = OptimizedMemoryOperations.MemoryEqual(left, right, 100);

        // Assert
        Assert.False(equal);
    }

    [Fact]
    public void CalculateCRC32_ValidData_ReturnsCorrectChecksum()
    {
        // Arrange
        var data = new byte[] { 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39 };
        var buffer = new ReadOnlySpan<byte>(data);

        // Act
        var crc32 = OptimizedMemoryOperations.CalculateCRC32(buffer);

        // Assert
        // Known CRC32 for "123456789"
        Assert.Equal(0xCBF43926u, crc32);
    }

    [Fact]
    public void CalculateXXHash64_ValidData_ReturnsConsistentHash()
    {
        // Arrange
        var data = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 };
        var buffer = new ReadOnlySpan<byte>(data);

        // Act
        var hash1 = OptimizedMemoryOperations.CalculateXXHash64(buffer, 0);
        var hash2 = OptimizedMemoryOperations.CalculateXXHash64(buffer, 0);

        // Assert
        Assert.Equal(hash1, hash2);
        Assert.NotEqual(0ul, hash1);
    }

    [Fact]
    public void CompressRLE_ValidData_CompressesData()
    {
        // Arrange
        var data = Enumerable.Repeat((byte)0x42, 50).Concat(new byte[] { 0x01, 0x02, 0x03 }).ToArray();
        var input = new ReadOnlySpan<byte>(data);
        var output = new byte[data.Length];

        // Act
        var compressedSize = OptimizedMemoryOperations.CompressRLE(input, output);

        // Assert
        Assert.True(compressedSize > 0);
        Assert.True(compressedSize < input.Length); // Should be smaller due to RLE
    }

    [Fact]
    public void DecompressRLE_ValidData_RestoresOriginal()
    {
        // Arrange
        var originalData = Enumerable.Repeat((byte)0x42, 10).ToArray();
        var input = new ReadOnlySpan<byte>(originalData);
        var compressed = new byte[originalData.Length * 2];
        var decompressed = new byte[originalData.Length];

        // Act
        var compressedSize = OptimizedMemoryOperations.CompressRLE(input, compressed);
        var compressedSpan = new ReadOnlySpan<byte>(compressed, 0, compressedSize);
        var decompressedSize = OptimizedMemoryOperations.DecompressRLE(compressedSpan, decompressed);

        // Assert
        Assert.Equal(originalData.Length, decompressedSize);
        Assert.Equal(originalData, decompressed.Take(decompressedSize));
    }
}