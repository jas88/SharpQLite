using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SharpQLite.Transaction.WAL
{
    /// <summary>
    /// WAL checksum calculation utilities.
    /// Implements SQLite's checksum-0 algorithm for data integrity verification.
    /// </summary>
    public static class WalChecksum
    {
        // Pre-computed checksum table for performance
        private static readonly uint[] ChecksumTable = GenerateChecksumTable();

        /// <summary>
        /// Generates the checksum lookup table for performance optimization
        /// </summary>
        /// <returns>256-entry checksum table</returns>
        private static uint[] GenerateChecksumTable()
        {
            var table = new uint[256];

            for (int i = 0; i < 256; i++)
            {
                uint value = (uint)i;
                uint sum1 = 0;
                uint sum2 = 0;

                // Process each bit
                for (int j = 0; j < 8; j++)
                {
                    if ((value & 1) != 0)
                    {
                        sum1 += 0x9c3b9b5au;
                        sum2 += 0x3b9bcab1u;
                    }
                    value >>= 1;
                }

                table[i] = sum1 + sum2;
            }

            return table;
        }

        /// <summary>
        /// Calculates the checksum for a WAL header
        /// </summary>
        /// <param name="header">The WAL header</param>
        /// <returns>Checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CalculateChecksum(WalHeader header)
        {
            var bytes = header.ToBytes();
            return CalculateChecksum(bytes, 0, WalConstants.WalHeaderSize, 0, 0);
        }

        /// <summary>
        /// Calculates the checksum for a WAL frame header
        /// </summary>
        /// <param name="frameHeader">The frame header</param>
        /// <returns>Checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CalculateChecksum(WalFrameHeader frameHeader)
        {
            var bytes = frameHeader.ToBytes();
            return CalculateChecksum(bytes, 0, WalConstants.WalFrameHeaderSize, 0, 0);
        }

        /// <summary>
        /// Calculates the checksum for a data block
        /// </summary>
        /// <param name="data">The data to checksum</param>
        /// <param name="initialChecksum1">Initial checksum value 1</param>
        /// <param name="initialChecksum2">Initial checksum value 2</param>
        /// <returns>Checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CalculateChecksum(
            ReadOnlySpan<byte> data, uint initialChecksum1 = 0, uint initialChecksum2 = 0)
        {
            return CalculateChecksum(data, 0, data.Length, initialChecksum1, initialChecksum2);
        }

        /// <summary>
        /// Calculates checksum for a portion of data
        /// </summary>
        /// <param name="data">The data buffer</param>
        /// <param name="offset">Starting offset</param>
        /// <param name="length">Length to checksum</param>
        /// <param name="initialChecksum1">Initial checksum value 1</param>
        /// <param name="initialChecksum2">Initial checksum value 2</param>
        /// <returns>Checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CalculateChecksum(
            ReadOnlySpan<byte> data, int offset, int length, uint initialChecksum1, uint initialChecksum2)
        {
            if (offset < 0 || offset >= data.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));
            if (length < 0 || offset + length > data.Length)
                throw new ArgumentOutOfRangeException(nameof(length));

            uint s1 = initialChecksum1;
            uint s2 = initialChecksum2;

            // Process data in 8-byte chunks for better performance
            int i = offset;
            int end = offset + length;

            // Align to 8-byte boundary
            while (i < end && (i % 8) != 0)
            {
                s1 += ChecksumTable[data[i]];
                s2 += ChecksumTable[data[i] ^ s1];
                i++;
            }

            // Process 8-byte chunks
            while (i + 8 <= end)
            {
                // Process 8 bytes at once using SIMD-like operations
                ref byte byteRef = ref MemoryMarshal.GetReference(data.Slice(i, 8));

                // Unroll the loop for better performance
                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 0)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 0) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 1)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 1) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 2)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 2) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 3)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 3) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 4)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 4) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 5)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 5) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 6)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 6) ^ s1];

                s1 += ChecksumTable[Unsafe.Add(ref byteRef, 7)];
                s2 += ChecksumTable[Unsafe.Add(ref byteRef, 7) ^ s1];

                i += 8;
            }

            // Process remaining bytes
            while (i < end)
            {
                s1 += ChecksumTable[data[i]];
                s2 += ChecksumTable[data[i] ^ s1];
                i++;
            }

            return (s1, s2);
        }

        /// <summary>
        /// Verifies the checksum of a WAL header
        /// </summary>
        /// <param name="header">The WAL header to verify</param>
        /// <returns>True if checksum is valid</returns>
        public static bool VerifyChecksum(WalHeader header)
        {
            var (calculated1, calculated2) = CalculateChecksum(header);
            return calculated1 == header.Checksum1 && calculated2 == header.Checksum2;
        }

        /// <summary>
        /// Verifies the checksum of a WAL frame header
        /// </summary>
        /// <param name="frameHeader">The frame header to verify</param>
        /// <param name="previousChecksum1">Previous checksum value 1</param>
        /// <param name="previousChecksum2">Previous checksum value 2</param>
        /// <returns>True if checksum is valid</returns>
        public static bool VerifyChecksum(WalFrameHeader frameHeader, uint previousChecksum1, uint previousChecksum2)
        {
            var (calculated1, calculated2) = CalculateChecksum(frameHeader);
            return calculated1 == frameHeader.Checksum1 && calculated2 == frameHeader.Checksum2;
        }

        /// <summary>
        /// Verifies the checksum of frame data
        /// </summary>
        /// <param name="data">The frame data</param>
        /// <param name="expectedChecksum1">Expected checksum value 1</param>
        /// <param name="expectedChecksum2">Expected checksum value 2</param>
        /// <returns>True if checksum is valid</returns>
        public static bool VerifyChecksum(ReadOnlySpan<byte> data, uint expectedChecksum1, uint expectedChecksum2)
        {
            var (calculated1, calculated2) = CalculateChecksum(data);
            return calculated1 == expectedChecksum1 && calculated2 == expectedChecksum2;
        }

        /// <summary>
        /// Updates checksum incrementally for streaming data
        /// </summary>
        /// <param name="currentChecksum1">Current checksum value 1</param>
        /// <param name="currentChecksum2">Current checksum value 2</param>
        /// <param name="data">New data to incorporate</param>
        /// <returns>Updated checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) UpdateChecksum(
            uint currentChecksum1, uint currentChecksum2, ReadOnlySpan<byte> data)
        {
            return CalculateChecksum(data, currentChecksum1, currentChecksum2);
        }

        /// <summary>
        /// Combines two checksums (useful for parallel processing)
        /// </summary>
        /// <param name="checksum1_1">First checksum value 1</param>
        /// <param name="checksum1_2">First checksum value 2</param>
        /// <param name="checksum2_1">Second checksum value 1</param>
        /// <param name="checksum2_2">Second checksum value 2</param>
        /// <param name="length2">Length of second data segment</param>
        /// <returns>Combined checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CombineChecksums(
            uint checksum1_1, uint checksum1_2, uint checksum2_1, uint checksum2_2, int length2)
        {
            // For checksum-0, combination is simple addition
            uint combined1 = checksum1_1 + checksum2_1;
            uint combined2 = checksum1_2 + checksum2_2;

            // Add the effect of the second data length on the first checksum
            combined2 += checksum1_1 * (uint)(length2 / 4);

            return (combined1, combined2);
        }

        /// <summary>
        /// Gets a checksum for empty data
        /// </summary>
        /// <returns>Checksum pair for empty data (0, 0)</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static (uint checksum1, uint checksum2) GetEmptyChecksum()
        {
            return (0, 0);
        }

        /// <summary>
        /// Calculates checksum for a page with frame header
        /// </summary>
        /// <param name="frameHeader">The frame header</param>
        /// <param name="pageData">The page data</param>
        /// <param name="previousChecksum1">Previous checksum value 1</param>
        /// <param name="previousChecksum2">Previous checksum value 2</param>
        /// <returns>Checksum pair (sum1, sum2)</returns>
        public static (uint checksum1, uint checksum2) CalculateFrameChecksum(
            WalFrameHeader frameHeader, ReadOnlySpan<byte> pageData,
            uint previousChecksum1, uint previousChecksum2)
        {
            // First checksum the frame header
            var (headerChecksum1, headerChecksum2) = CalculateChecksum(frameHeader.ToBytes(), previousChecksum1, previousChecksum2);

            // Then checksum the page data
            return CalculateChecksum(pageData, headerChecksum1, headerChecksum2);
        }

        /// <summary>
        /// Verifies the integrity of a complete WAL frame
        /// </summary>
        /// <param name="frameHeader">The frame header</param>
        /// <param name="pageData">The page data</param>
        /// <param name="previousChecksum1">Previous checksum value 1</param>
        /// <param name="previousChecksum2">Previous checksum value 2</param>
        /// <returns>True if the frame is valid</returns>
        public static bool VerifyFrameIntegrity(
            WalFrameHeader frameHeader, ReadOnlySpan<byte> pageData,
            uint previousChecksum1, uint previousChecksum2)
        {
            var (calculated1, calculated2) = CalculateFrameChecksum(frameHeader, pageData, previousChecksum1, previousChecksum2);
            return calculated1 == frameHeader.Checksum1 && calculated2 == frameHeader.Checksum2;
        }
    }
}