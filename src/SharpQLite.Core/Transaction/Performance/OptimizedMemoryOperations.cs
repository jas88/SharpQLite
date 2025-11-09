using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace SharpQLite.Transaction.Performance
{
    /// <summary>
    /// High-performance memory operations optimized for transaction processing.
    /// Provides Memory<T> and Span<T> based operations with minimal allocations.
    /// </summary>
    public static class OptimizedMemoryOperations
    {
        private static readonly ArrayPool<byte> BufferPool = ArrayPool<byte>.Shared;
        private const int DefaultBufferSize = 8192; // 8KB default buffer size

        /// <summary>
        /// High-performance memory copy operation
        /// </summary>
        /// <param name="source">Source span</param>
        /// <param name="destination">Destination span</param>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static void FastCopy(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            if (source.Length > destination.Length)
                throw new ArgumentException("Destination span is too small", nameof(destination));

            source.CopyTo(destination);
        }

        /// <summary>
        /// Fast memory fill operation
        /// </summary>
        /// <param name="destination">Destination span</param>
        /// <param name="value">Value to fill with</param>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static void FastFill(Span<byte> destination, byte value)
        {
            destination.Fill(value);
        }

        /// <summary>
        /// Fast memory compare operation
        /// </summary>
        /// <param name="span1">First span</param>
        /// <param name="span2">Second span</param>
        /// <returns>True if spans are equal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool FastEquals(ReadOnlySpan<byte> span1, ReadOnlySpan<byte> span2)
        {
            return span1.SequenceEqual(span2);
        }

        /// <summary>
        /// Calculates CRC32 checksum for data integrity verification
        /// </summary>
        /// <param name="data">Data to checksum</param>
        /// <param name="initialCrc">Initial CRC value</param>
        /// <returns>CRC32 checksum</returns>
        public static uint CalculateCrc32(ReadOnlySpan<byte> data, uint initialCrc = 0xFFFFFFFF)
        {
            const uint polynomial = 0xEDB88320;
            var crc = ~initialCrc;

            // Process in 8-byte chunks for better performance
            int i = 0;
            int length8 = data.Length & ~7; // Round down to multiple of 8

            for (; i < length8; i += 8)
            {
                crc ^= BitConverter.ToUInt64(data.Slice(i, 8));
                for (int j = 0; j < 8; j++)
                {
                    crc = (crc >> 1) ^ (crc == 1 ? polynomial : 0);
                }
            }

            // Process remaining bytes
            for (; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    crc = (crc >> 1) ^ (crc == 1 ? polynomial : 0);
                }
            }

            return ~crc;
        }

        /// <summary>
        /// Calculates checksum using SIMD-like operations for better performance
        /// </summary>
        /// <param name="data">Data to checksum</param>
        /// <param name="seed">Seed value</param>
        /// <returns>Checksum value</returns>
        public static ulong CalculateChecksum(ReadOnlySpan<byte> data, ulong seed = 0)
        {
            ulong checksum = seed;
            int i = 0;

            // Process 8 bytes at a time
            int length8 = data.Length & ~7;
            for (; i < length8; i += 8)
            {
                if (BitConverter.IsLittleEndian)
                {
                    var value = BitConverter.ToUInt64(data.Slice(i, 8));
                    checksum += value;
                    checksum = (checksum << 1) | (checksum >> 63); // Rotate left
                }
            }

            // Process remaining bytes
            ulong remaining = 0;
            int shift = 0;
            for (; i < data.Length; i++)
            {
                remaining |= ((ulong)data[i]) << shift;
                shift += 8;
            }

            if (remaining != 0)
            {
                checksum += remaining;
                checksum = (checksum << 1) | (checksum >> 63);
            }

            return checksum;
        }

        /// <summary>
        /// Performs fast zero-copy buffer operations
        /// </summary>
        /// <param name="operation">Operation to perform</param>
        /// <returns>Rented buffer from pool</returns>
        public static ArrayPool<byte>.Rented UsePooledBuffer(Func<Span<byte>, Span<byte>> operation)
        {
            var buffer = BufferPool.Rent(DefaultBufferSize);
            try
            {
                var result = operation(buffer, buffer);
                return buffer;
            }
            catch
            {
                BufferPool.Return(buffer);
                throw;
            }
        }

        /// <summary>
        /// Performs pooled memory operation with specified size
        /// </summary>
        /// <param name="size">Buffer size required</param>
        /// <param name="operation">Operation to perform</param>
        /// <returns>Operation result</returns>
        public static T UsePooledMemory<T>(int size, Func<Memory<byte>, T> operation)
        {
            var buffer = BufferPool.Rent(size);
            try
            {
                var memory = new Memory<byte>(buffer, 0, size);
                return operation(memory);
            }
            finally
            {
                BufferPool.Return(buffer);
            }
        }

        /// <summary>
        /// High-performance page data comparison
        /// </summary>
        /// <param name="page1">First page data</param>
        /// <param name="page2">Second page data</param>
        /// <returns>True if pages are identical</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool PagesEqual(ReadOnlySpan<byte> page1, ReadOnlySpan<byte> page2)
        {
            if (page1.Length != page2.Length)
                return false;

            return FastEquals(page1, page2);
        }

        /// <summary>
        /// Validates page header integrity
        /// </summary>
        /// <param name="pageData">Page data</param>
        /// <param name="expectedType">Expected page type</param>
        /// <returns>True if header is valid</returns>
        public static bool ValidatePageHeader(ReadOnlySpan<byte> pageData, byte expectedType)
        {
            if (pageData.Length < 12) // Minimum page header size
                return false;

            // Check page type (byte 0 in SQLite format)
            return pageData[0] == expectedType;
        }

        /// <summary>
        /// Optimized page serialization with minimal allocations
        /// </summary>
        /// <param name="pageNumber">Page number</param>
        /// <param name="pageData">Page data</param>
        /// <param name="buffer">Buffer to serialize into</param>
        /// <returns>Number of bytes written</returns>
        public static int SerializePage(uint pageNumber, ReadOnlySpan<byte> pageData, Span<byte> buffer)
        {
            int requiredSize = 4 + pageData.Length; // Page number (4 bytes) + page data
            if (buffer.Length < requiredSize)
                throw new ArgumentException("Buffer too small", nameof(buffer));

            // Write page number
            BitConverter.TryWriteBytes(buffer, pageNumber);

            // Write page data
            pageData.CopyTo(buffer[4..]);

            return requiredSize;
        }

        /// <summary>
        /// Optimized page deserialization with minimal allocations
        /// </summary>
        /// <param name="serializedData">Serialized data</param>
        /// <param name="pageNumber">Output page number</param>
        /// <param name="pageData">Output page data buffer</param>
        /// <returns>True if deserialization was successful</returns>
        public static bool DeserializePage(ReadOnlySpan<byte> serializedData, out uint pageNumber, Span<byte> pageData)
        {
            if (serializedData.Length < 4)
            {
                pageNumber = 0;
                return false;
            }

            pageNumber = BitConverter.ToUInt32(serializedData);
            int pageSize = serializedData.Length - 4;

            if (pageData.Length < pageSize)
                return false;

            serializedData.Slice(4).CopyTo(pageData);
            return true;
        }

        /// <summary>
        /// Batch memory operations for multiple pages
        /// </summary>
        /// <param name="pages">Pages to process</param>
        /// <param name="operation">Operation to perform on each page</param>
        public static void ProcessPagesBatch<T>(ReadOnlySpan<(Pgno, Memory<byte>)> pages, Func<Pgno, ReadOnlySpan<byte>, T> operation)
        {
            Span<T> results = new T[pages.Length];

            for (int i = 0; i < pages.Length; i++)
            {
                var (pageNumber, pageData) = pages[i];
                results[i] = operation(pageNumber, pageData.Span);
            }
        }

        /// <summary>
        /// Parallel memory operations for large datasets
        /// </summary>
        /// <param name="data">Data to process</param>
        /// <param name="operation">Operation to perform</param>
        /// <param name="chunkSize">Size of each chunk</param>
        public static void ProcessParallel(ReadOnlySpan<byte> data, Action<ReadOnlySpan<byte>> operation, int chunkSize = 65536)
        {
            int chunks = (data.Length + chunkSize - 1) / chunkSize;
            var tasks = new Task[chunks];

            for (int i = 0; i < chunks; i++)
            {
                int start = i * chunkSize;
                int length = Math.Min(chunkSize, data.Length - start);
                var chunk = data.Slice(start, length);

                int capture_i = i; // Capture loop variable
                tasks[i] = Task.Run(() => operation(chunk));
            }

            Task.WaitAll(tasks);
        }

        /// <summary>
        /// Memory pressure aware buffer allocation
        /// </summary>
        /// <param name="size">Required buffer size</param>
        /// <returns>Rented buffer</returns>
        public static ArrayPool<byte>.Rented AllocateBuffer(int size)
        {
            // Check memory pressure and adjust buffer size if needed
            if (GC.GetTotalMemory(false) > 100 * 1024 * 1024) // 100MB threshold
            {
                // Use smaller buffers under memory pressure
                size = Math.Min(size, 4096);
            }

            return BufferPool.Rent(size);
        }

        /// <summary>
        /// Zero-allocation string comparison for page validation
        /// </summary>
        /// <param name="span1">First string span</param>
        /// <param name="span2">Second string span</param>
        /// <returns>True if strings are equal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool StringEquals(ReadOnlySpan<char> span1, ReadOnlySpan<char> span2)
        {
            return span1.SequenceEqual(span2);
        }

        /// <summary>
        /// Fast conversion from page data to specific structure
        /// </summary>
        /// <typeparam name="T">Structure type</typeparam>
        /// <param name="pageData">Page data</param>
        /// <param name="offset">Offset in page data</param>
        /// <returns>Deserialized structure</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static unsafe T ReadStructure<T>(ReadOnlySpan<byte> pageData, int offset) where T : unmanaged
        {
            if (offset + sizeof(T) > pageData.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));

            fixed (byte* ptr = pageData)
            {
                return *(T*)(ptr + offset);
            }
        }

        /// <summary>
        /// Fast conversion from structure to page data
        /// </summary>
        /// <typeparam name="T">Structure type</typeparam>
        /// <param name="structure">Structure to write</param>
        /// <param name="pageData">Page data buffer</param>
        /// <param name="offset">Offset in page data</param>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static unsafe void WriteStructure<T>(T structure, Span<byte> pageData, int offset) where T : unmanaged
        {
            if (offset + sizeof(T) > pageData.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));

            fixed (byte* ptr = pageData)
            {
                *(T*)(ptr + offset) = structure;
            }
        }

        /// <summary>
        /// High-performance checksum for page headers
        /// </summary>
        /// <param name="headerData">Header data</param>
        /// <returns>Header checksum</returns>
        public static uint CalculateHeaderChecksum(ReadOnlySpan<byte> headerData)
        {
            // SQLite header is 100 bytes, use optimized algorithm
            const int headerSize = 100;
            if (headerData.Length < headerSize)
                return 0;

            return CalculateCrc32(headerData.Slice(0, headerSize));
        }

        /// <summary>
        /// Validates page checksum efficiently
        /// </summary>
        /// <param name="pageData">Page data</param>
        /// <param name="expectedChecksum">Expected checksum</param>
        /// <returns>True if checksum matches</returns>
        public static bool ValidatePageChecksum(ReadOnlySpan<byte> pageData, uint expectedChecksum)
        {
            var actualChecksum = CalculateCrc32(pageData);
            return actualChecksum == expectedChecksum;
        }

        /// <summary>
        /// Batch checksum calculation for multiple pages
        /// </summary>
        /// <param name="pages">Pages to checksum</param>
        /// <param name="checksums">Output checksum array</param>
        public static void CalculateChecksumsBatch(ReadOnlySpan<(Pgno, ReadOnlySpan<byte>)> pages, Span<uint> checksums)
        {
            if (checksums.Length < pages.Length)
                throw new ArgumentException("Checksum array too small", nameof(checksums));

            for (int i = 0; i < pages.Length; i++)
            {
                var (_, pageData) = pages[i];
                checksums[i] = CalculateCrc32(pageData);
            }
        }
    }
}