using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if !NETSTANDARD2_1
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// High-performance optimizations for VDBE operations using Memory<T>, Span<T>, and SIMD instructions.
    /// Provides significant performance improvements for data-intensive operations.
    /// </summary>
    public static class PerformanceOptimizations
    {
        /// <summary>
        /// Optimized memory operations using SIMD and vectorization
        /// </summary>
        public static class MemoryOperations
        {
            /// <summary>
            /// Fast memory copy using SIMD when available
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FastCopy(Span<byte> destination, ReadOnlySpan<byte> source)
            {
                if (source.Length == 0 || destination.Length < source.Length)
                    return;

                #if !NETSTANDARD2_1
                if (Vector.IsHardwareAccelerated && source.Length >= Vector<byte>.Count)
                {
                    VectorizedCopy(destination, source);
                }
                else
                {
                    source.CopyTo(destination);
                }
#else
                source.CopyTo(destination);
#endif
            }

            /// <summary>
            /// SIMD-accelerated memory copy
            /// </summary>
            private static void VectorizedCopy(Span<byte> destination, ReadOnlySpan<byte> source)
            {
                int vectorSize = Vector<byte>.Count;
                int vectorizedLength = (source.Length / vectorSize) * vectorSize;

                // Copy using SIMD vectors
                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var vector = new Vector<byte>(source.Slice(i, vectorSize));
                    vector.CopyTo(destination.Slice(i, vectorSize));
                }

                // Copy remaining bytes
                for (int i = vectorizedLength; i < source.Length; i++)
                {
                    destination[i] = source[i];
                }
            }

            /// <summary>
            /// Fast memory comparison using SIMD
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static bool FastEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
            {
                if (left.Length != right.Length)
                    return false;

                if (left.Length == 0)
                    return true;

                if (Vector.IsHardwareAccelerated && left.Length >= Vector<byte>.Count)
                {
                    return VectorizedEquals(left, right);
                }
                else
                {
                    return left.SequenceEqual(right);
                }
            }

            /// <summary>
            /// SIMD-accelerated memory comparison
            /// </summary>
            private static bool VectorizedEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
            {
                int vectorSize = Vector<byte>.Count;
                int vectorizedLength = (left.Length / vectorSize) * vectorSize;

                // Compare using SIMD vectors
                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var leftVector = new Vector<byte>(left.Slice(i, vectorSize));
                    var rightVector = new Vector<byte>(right.Slice(i, vectorSize));

                    if (!leftVector.Equals(rightVector))
                        return false;
                }

                // Compare remaining bytes
                for (int i = vectorizedLength; i < left.Length; i++)
                {
                    if (left[i] != right[i])
                        return false;
                }

                return true;
            }

            /// <summary>
            /// Fast memory set (fill) using SIMD
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FastSet(Span<byte> destination, byte value)
            {
                if (destination.Length == 0)
                    return;

                if (Vector.IsHardwareAccelerated && destination.Length >= Vector<byte>.Count)
                {
                    var fillVector = new Vector<byte>(value);
                    int vectorSize = Vector<byte>.Count;
                    int vectorizedLength = (destination.Length / vectorSize) * vectorSize;

                    // Fill using SIMD vectors
                    for (int i = 0; i < vectorizedLength; i += vectorSize)
                    {
                        fillVector.CopyTo(destination.Slice(i, vectorSize));
                    }
                }

                // Fill remaining bytes
                destination.Fill(value);
            }

            /// <summary>
            /// Optimized memory zeroing
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FastZero(Span<byte> destination)
            {
                FastSet(destination, 0);
            }
        }

        /// <summary>
        /// SIMD-accelerated arithmetic operations
        /// </summary>
        public static class ArithmeticOperations
        {
            /// <summary>
            /// Fast vector addition using SIMD
            /// </summary>
            public static void VectorAdd(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                if (left.Length != right.Length || result.Length < left.Length)
                    throw new ArgumentException("Array lengths must match");

                if (Avx.IsSupported && left.Length >= Vector<double>.Count)
                {
                    AvxVectorAdd(result, left, right);
                }
                else if (Vector.IsHardwareAccelerated && left.Length >= Vector<double>.Count)
                {
                    StandardVectorAdd(result, left, right);
                }
                else
                {
                    ScalarAdd(result, left, right);
                }
            }

            /// <summary>
            /// AVX-accelerated vector addition
            /// </summary>
            private static void AvxVectorAdd(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                int vectorSize = Vector<double>.Count;
                int avxVectorSize = 256 / 64; // 256-bit AVX / 64-bit double = 4 elements
                int avxVectorizedLength = (left.Length / avxVectorSize) * avxVectorSize;

                unsafe
                {
                    fixed (double* resultPtr = result, leftPtr = left, rightPtr = right)
                    {
                        for (int i = 0; i < avxVectorizedLength; i += avxVectorSize)
                        {
                            var leftVec = Avx.LoadVector256(leftPtr + i);
                            var rightVec = Avx.LoadVector256(rightPtr + i);
                            var resultVec = Avx.Add(leftVec, rightVec);
                            Avx.Store(resultPtr + i, resultVec);
                        }
                    }
                }

                // Handle remaining elements
                for (int i = avxVectorizedLength; i < left.Length; i++)
                {
                    result[i] = left[i] + right[i];
                }
            }

            /// <summary>
            /// Standard SIMD vector addition
            /// </summary>
            private static void StandardVectorAdd(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                int vectorSize = Vector<double>.Count;
                int vectorizedLength = (left.Length / vectorSize) * vectorSize;

                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var leftVector = new Vector<double>(left.Slice(i, vectorSize));
                    var rightVector = new Vector<double>(right.Slice(i, vectorSize));
                    var resultVector = leftVector + rightVector;
                    resultVector.CopyTo(result.Slice(i, vectorSize));
                }

                // Handle remaining elements
                for (int i = vectorizedLength; i < left.Length; i++)
                {
                    result[i] = left[i] + right[i];
                }
            }

            /// <summary>
            /// Scalar addition fallback
            /// </summary>
            private static void ScalarAdd(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                for (int i = 0; i < left.Length; i++)
                {
                    result[i] = left[i] + right[i];
                }
            }

            /// <summary>
            /// Fast vector multiplication using SIMD
            /// </summary>
            public static void VectorMultiply(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                if (left.Length != right.Length || result.Length < left.Length)
                    throw new ArgumentException("Array lengths must match");

                if (Avx.IsSupported && left.Length >= Vector<double>.Count)
                {
                    AvxVectorMultiply(result, left, right);
                }
                else if (Vector.IsHardwareAccelerated && left.Length >= Vector<double>.Count)
                {
                    StandardVectorMultiply(result, left, right);
                }
                else
                {
                    ScalarMultiply(result, left, right);
                }
            }

            /// <summary>
            /// AVX-accelerated vector multiplication
            /// </summary>
            private static void AvxVectorMultiply(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                int avxVectorSize = 256 / 64; // 4 doubles
                int avxVectorizedLength = (left.Length / avxVectorSize) * avxVectorSize;

                unsafe
                {
                    fixed (double* resultPtr = result, leftPtr = left, rightPtr = right)
                    {
                        for (int i = 0; i < avxVectorizedLength; i += avxVectorSize)
                        {
                            var leftVec = Avx.LoadVector256(leftPtr + i);
                            var rightVec = Avx.LoadVector256(rightPtr + i);
                            var resultVec = Avx.Multiply(leftVec, rightVec);
                            Avx.Store(resultPtr + i, resultVec);
                        }
                    }
                }

                // Handle remaining elements
                for (int i = avxVectorizedLength; i < left.Length; i++)
                {
                    result[i] = left[i] * right[i];
                }
            }

            /// <summary>
            /// Standard SIMD vector multiplication
            /// </summary>
            private static void StandardVectorMultiply(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                int vectorSize = Vector<double>.Count;
                int vectorizedLength = (left.Length / vectorSize) * vectorSize;

                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var leftVector = new Vector<double>(left.Slice(i, vectorSize));
                    var rightVector = new Vector<double>(right.Slice(i, vectorSize));
                    var resultVector = leftVector * rightVector;
                    resultVector.CopyTo(result.Slice(i, vectorSize));
                }

                // Handle remaining elements
                for (int i = vectorizedLength; i < left.Length; i++)
                {
                    result[i] = left[i] * right[i];
                }
            }

            /// <summary>
            /// Scalar multiplication fallback
            /// </summary>
            private static void ScalarMultiply(Span<double> result, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
            {
                for (int i = 0; i < left.Length; i++)
                {
                    result[i] = left[i] * right[i];
                }
            }

            /// <summary>
            /// Fast vector sum using SIMD
            /// </summary>
            public static double VectorSum(ReadOnlySpan<double> values)
            {
                if (values.Length == 0)
                    return 0.0;

                if (Avx.IsSupported && values.Length >= Vector<double>.Count)
                {
                    return AvxVectorSum(values);
                }
                else if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
                {
                    return StandardVectorSum(values);
                }
                else
                {
                    return ScalarSum(values);
                }
            }

            /// <summary>
            /// AVX-accelerated vector sum
            /// </summary>
            private static double AvxVectorSum(ReadOnlySpan<double> values)
            {
                int avxVectorSize = 256 / 64; // 4 doubles
                int avxVectorizedLength = (values.Length / avxVectorSize) * avxVectorSize;
                Vector256<double> sumVector = Vector256<double>.Zero;

                unsafe
                {
                    fixed (double* valuesPtr = values)
                    {
                        for (int i = 0; i < avxVectorizedLength; i += avxVectorSize)
                        {
                            var vec = Avx.LoadVector256(valuesPtr + i);
                            sumVector = Avx.Add(sumVector, vec);
                        }
                    }
                }

                // Sum the vector elements
                double sum = 0.0;
                for (int i = 0; i < avxVectorSize; i++)
                {
                    sum += sumVector.GetElement(i);
                }

                // Add remaining elements
                for (int i = avxVectorizedLength; i < values.Length; i++)
                {
                    sum += values[i];
                }

                return sum;
            }

            /// <summary>
            /// Standard SIMD vector sum
            /// </summary>
            private static double StandardVectorSum(ReadOnlySpan<double> values)
            {
                int vectorSize = Vector<double>.Count;
                int vectorizedLength = (values.Length / vectorSize) * vectorSize;
                Vector<double> sumVector = Vector<double>.Zero;

                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var vec = new Vector<double>(values.Slice(i, vectorSize));
                    sumVector += vec;
                }

                // Sum the vector elements
                double sum = 0.0;
                for (int i = 0; i < vectorSize; i++)
                {
                    sum += sumVector[i];
                }

                // Add remaining elements
                for (int i = vectorizedLength; i < values.Length; i++)
                {
                    sum += values[i];
                }

                return sum;
            }

            /// <summary>
            /// Scalar sum fallback
            /// </summary>
            private static double ScalarSum(ReadOnlySpan<double> values)
            {
                double sum = 0.0;
                foreach (var value in values)
                {
                    sum += value;
                }
                return sum;
            }
        }

        /// <summary>
        /// Optimized string operations using SIMD
        /// </summary>
        public static class StringOperations
        {
            /// <summary>
            /// Fast string comparison using SIMD
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static int FastCompare(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
            {
                int minLength = Math.Min(left.Length, right.Length);

                if (Vector.IsHardwareAccelerated && minLength >= Vector<ushort>.Count)
                {
                    return VectorizedCompare(left, right);
                }
                else
                {
                    return ScalarCompare(left, right);
                }
            }

            /// <summary>
            /// SIMD-accelerated string comparison
            /// </summary>
            private static int VectorizedCompare(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
            {
                int vectorSize = Vector<ushort>.Count;
                int vectorizedLength = (Math.Min(left.Length, right.Length) / vectorSize) * vectorSize;

                // Compare using SIMD vectors
                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var leftSpan = MemoryMarshal.Cast<char, ushort>(left.Slice(i, vectorSize));
                    var rightSpan = MemoryMarshal.Cast<char, ushort>(right.Slice(i, vectorSize));

                    var leftVector = new Vector<ushort>(leftSpan);
                    var rightVector = new Vector<ushort>(rightSpan);

                    var equals = Vector.Equals(leftVector, rightVector);
                    if (!equals.All(true))
                    {
                        // Find the first differing character
                        for (int j = 0; j < vectorSize; j++)
                        {
                            if (left[i + j] != right[i + j])
                            {
                                return left[i + j].CompareTo(right[i + j]);
                            }
                        }
                    }
                }

                // Compare remaining characters
                for (int i = vectorizedLength; i < Math.Min(left.Length, right.Length); i++)
                {
                    if (left[i] != right[i])
                    {
                        return left[i].CompareTo(right[i]);
                    }
                }

                return left.Length.CompareTo(right.Length);
            }

            /// <summary>
            /// Scalar string comparison fallback
            /// </summary>
            private static int ScalarCompare(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
            {
                int minLength = Math.Min(left.Length, right.Length);
                for (int i = 0; i < minLength; i++)
                {
                    if (left[i] != right[i])
                    {
                        return left[i].CompareTo(right[i]);
                    }
                }
                return left.Length.CompareTo(right.Length);
            }

            /// <summary>
            /// Fast string hashing using SIMD
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static int FastHash(ReadOnlySpan<char> str)
            {
                if (str.Length == 0)
                    return 0;

                if (Vector.IsHardwareAccelerated && str.Length >= Vector<ushort>.Count)
                {
                    return VectorizedHash(str);
                }
                else
                {
                    return ScalarHash(str);
                }
            }

            /// <summary>
            /// SIMD-accelerated string hashing
            /// </summary>
            private static int VectorizedHash(ReadOnlySpan<char> str)
            {
                const uint prime = 16777619;
                uint hash = 2166136261;

                int vectorSize = Vector<ushort>.Count;
                int vectorizedLength = (str.Length / vectorSize) * vectorSize;

                // Hash using SIMD vectors
                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var charSpan = MemoryMarshal.Cast<char, ushort>(str.Slice(i, vectorSize));
                    var vector = new Vector<ushort>(charSpan);

                    for (int j = 0; j < vectorSize; j++)
                    {
                        hash = hash * prime + vector[j];
                    }
                }

                // Hash remaining characters
                for (int i = vectorizedLength; i < str.Length; i++)
                {
                    hash = hash * prime + str[i];
                }

                return (int)hash;
            }

            /// <summary>
            /// Scalar string hashing fallback
            /// </summary>
            private static int ScalarHash(ReadOnlySpan<char> str)
            {
                const uint prime = 16777619;
                uint hash = 2166136261;

                foreach (char c in str)
                {
                    hash = hash * prime + c;
                }

                return (int)hash;
            }
        }

        /// <summary>
        /// Optimized register operations for VDBE
        /// </summary>
        public static class RegisterOperations
        {
            /// <summary>
            /// Fast register copying using SIMD when possible
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FastCopyRegister(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count)
            {
                if (count <= 0) return;

                // For small counts, use direct copying
                if (count <= 4)
                {
                    for (int i = 0; i < count; i++)
                    {
                        destination[i].CopyFrom(source[i]);
                    }
                    return;
                }

                // For larger counts, use optimized bulk operations
                BulkCopyRegisters(destination, source, count);
            }

            /// <summary>
            /// Optimized bulk register copying
            /// </summary>
            private static void BulkCopyRegisters(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count)
            {
                // Group registers by type for optimized copying
                var groups = GroupRegistersByType(source.Slice(0, count));

                foreach (var group in groups)
                {
                    CopyRegisterGroup(destination.Slice(group.StartIndex, group.Count),
                                     source.Slice(group.StartIndex, group.Count),
                                     group.Type);
                }
            }

            /// <summary>
            /// Groups registers by their type for optimized operations
            /// </summary>
            private static List<RegisterGroup> GroupRegistersByType(ReadOnlySpan<MemoryCell> registers)
            {
                var groups = new List<RegisterGroup>();

                if (registers.Length == 0) return groups;

                MemType currentType = registers[0].Type;
                int startIndex = 0;
                int count = 1;

                for (int i = 1; i < registers.Length; i++)
                {
                    if (registers[i].Type != currentType)
                    {
                        groups.Add(new RegisterGroup
                        {
                            Type = currentType,
                            StartIndex = startIndex,
                            Count = count
                        });

                        currentType = registers[i].Type;
                        startIndex = i;
                        count = 1;
                    }
                    else
                    {
                        count++;
                    }
                }

                // Add the last group
                groups.Add(new RegisterGroup
                {
                    Type = currentType,
                    StartIndex = startIndex,
                    Count = count
                });

                return groups;
            }

            /// <summary>
            /// Optimized copying of registers of the same type
            /// </summary>
            private static void CopyRegisterGroup(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count, MemType type)
            {
                switch (type)
                {
                    case MemType.Double:
                        CopyDoubleRegisters(destination, source, count);
                        break;
                    case MemType.Int64:
                        CopyInt64Registers(destination, source, count);
                        break;
                    case MemType.String:
                    case MemType.Blob:
                        CopyBlobRegisters(destination, source, count);
                        break;
                    default:
                        // Use standard copying for other types
                        for (int i = 0; i < count; i++)
                        {
                            destination[i].CopyFrom(source[i]);
                        }
                        break;
                }
            }

            /// <summary>
            /// Optimized copying of double registers
            /// </summary>
            private static void CopyDoubleRegisters(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    if (source[i].IsReal)
                    {
                        destination[i].SetDouble(source[i].AsDouble());
                    }
                    else
                    {
                        destination[i].CopyFrom(source[i]);
                    }
                }
            }

            /// <summary>
            /// Optimized copying of int64 registers
            /// </summary>
            private static void CopyInt64Registers(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    if (source[i].IsInteger)
                    {
                        destination[i].SetInt64(source[i].AsInt64());
                    }
                    else
                    {
                        destination[i].CopyFrom(source[i]);
                    }
                }
            }

            /// <summary>
            /// Optimized copying of blob registers
            /// </summary>
            private static void CopyBlobRegisters(Span<MemoryCell> destination, ReadOnlySpan<MemoryCell> source, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    if (source[i].IsBlob || source[i].IsString)
                    {
                        var data = source[i].AsBlob();
                        destination[i].SetBlob(data);
                    }
                    else
                    {
                        destination[i].CopyFrom(source[i]);
                    }
                }
            }

            /// <summary>
            /// Fast register clearing
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FastClearRegisters(Span<MemoryCell> registers)
            {
                for (int i = 0; i < registers.Length; i++)
                {
                    registers[i].SetNull();
                }
            }

            /// <summary>
            /// Fast register validation
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static bool FastValidateRegisters(ReadOnlySpan<MemoryCell> registers)
            {
                for (int i = 0; i < registers.Length; i++)
                {
                    if (!IsValidRegister(registers[i]))
                        return false;
                }
                return true;
            }

            /// <summary>
            /// Checks if a register contains valid data
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            private static bool IsValidRegister(MemoryCell register)
            {
                // Basic validation - in a full implementation this would be more comprehensive
                return register switch
                {
                    _ when register.IsNull => true,
                    _ when register.IsBoolean => true,
                    _ when register.IsInteger => true,
                    _ when register.IsReal => !double.IsNaN(register.AsDouble()),
                    _ when register.IsString => register.AsString() != null,
                    _ when register.IsBlob => register.AsBlob() != null,
                    _ => false
                };
            }
        }

        /// <summary>
        /// Optimized cursor operations
        /// </summary>
        public static class CursorOperations
        {
            /// <summary>
            /// Fast cursor position comparison using SIMD
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static int FastCompareKeys(ReadOnlySpan<MemoryCell> left, ReadOnlySpan<MemoryCell> right)
            {
                int minLength = Math.Min(left.Length, right.Length);

                if (Vector.IsHardwareAccelerated && minLength >= Vector<byte>.Count)
                {
                    return VectorizedKeyCompare(left, right);
                }
                else
                {
                    return ScalarKeyCompare(left, right);
                }
            }

            /// <summary>
            /// SIMD-accelerated key comparison
            /// </summary>
            private static int VectorizedKeyCompare(ReadOnlySpan<MemoryCell> left, ReadOnlySpan<MemoryCell> right)
            {
                int minLength = Math.Min(left.Length, right.Length);
                // Compare key types first using SIMD
                int vectorSize = Vector<byte>.Count;
                int vectorizedLength = (minLength / vectorSize) * vectorSize;

                // Create type vectors
                var leftTypes = new byte[minLength];
                var rightTypes = new byte[minLength];

                for (int i = 0; i < minLength; i++)
                {
                    leftTypes[i] = (byte)left[i].Type;
                    rightTypes[i] = (byte)right[i].Type;
                }

                // Compare types using SIMD
                for (int i = 0; i < vectorizedLength; i += vectorSize)
                {
                    var leftTypeVector = new Vector<byte>(leftTypes.AsSpan().Slice(i, vectorSize));
                    var rightTypeVector = new Vector<byte>(rightTypes.AsSpan().Slice(i, vectorSize));

                    if (!leftTypeVector.Equals(rightTypeVector))
                    {
                        // Find first differing type
                        for (int j = 0; j < vectorSize; j++)
                        {
                            if (left[i + j].Type != right[i + j].Type)
                            {
                                return ((int)left[i + j].Type).CompareTo((int)right[i + j].Type);
                            }
                        }
                    }
                }

                // Compare remaining types
                for (int i = vectorizedLength; i < minLength; i++)
                {
                    if (left[i].Type != right[i].Type)
                    {
                        return ((int)left[i].Type).CompareTo((int)right[i].Type);
                    }
                }

                // Types are equal, compare values
                for (int i = 0; i < minLength; i++)
                {
                    var cmp = left[i].CompareTo(right[i]);
                    if (cmp != 0)
                        return cmp;
                }

                return left.Length.CompareTo(right.Length);
            }

            /// <summary>
            /// Scalar key comparison fallback
            /// </summary>
            private static int ScalarKeyCompare(ReadOnlySpan<MemoryCell> left, ReadOnlySpan<MemoryCell> right)
            {
                int minLength = Math.Min(left.Length, right.Length);

                for (int i = 0; i < minLength; i++)
                {
                    // Compare types first
                    var typeCmp = ((int)left[i].Type).CompareTo((int)right[i].Type);
                    if (typeCmp != 0)
                        return typeCmp;

                    // Types are equal, compare values
                    var valueCmp = left[i].CompareTo(right[i]);
                    if (valueCmp != 0)
                        return valueCmp;
                }

                return left.Length.CompareTo(right.Length);
            }
        }

        /// <summary>
        /// JIT compilation hints for VDBE operations
        /// </summary>
        public static class JitHints
        {
            /// <summary>
            /// Provides a hint that the following code is hot and should be optimized
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveOptimization)]
            public static void HotPath()
            {
                // Method body is empty - the attribute provides the hint
            }

            /// <summary>
            /// Provides a hint that the following code is unlikely to be executed
            /// </summary>
            [MethodImpl((short)MethodImplOptions.NoInlining)]
            public static void ColdPath()
            {
                // Method body is empty - the attribute provides the hint
            }

            /// <summary>
            /// Marks a method as frequently called for inline optimization
            /// </summary>
            [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
            public static void FrequentCall()
            {
                // Method body is empty - the attribute provides the hint
            }
        }

        /// <summary>
        /// Parallel execution optimizations
        /// </summary>
        public static class ParallelOperations
        {
            /// <summary>
            /// Parallel execution of independent operations
            /// </summary>
            public static void ParallelExecute(Action[] operations)
            {
                if (operations.Length == 0) return;

                if (operations.Length == 1)
                {
                    operations[0]();
                    return;
                }

                // Use parallel execution for multiple operations
                System.Threading.Tasks.Parallel.Invoke(operations);
            }

            /// <summary>
            /// Parallel execution with result collection
            /// </summary>
            public static T[] ParallelExecute<T>(Func<T>[] operations)
            {
                if (operations.Length == 0) return Array.Empty<T>();

                if (operations.Length == 1)
                {
                    return new[] { operations[0]() };
                }

                // Use parallel execution with result collection
                return System.Threading.Tasks.Parallel.Select(operations, op => op()).ToArray();
            }

            /// <summary>
            /// Parallel for loop with optimized chunking
            /// </summary>
            public static void ParallelFor(int fromInclusive, int toExclusive, Action<int> body)
            {
                const int chunkSize = 1000; // Optimal chunk size for VDBE operations

                if (toExclusive - fromInclusive <= chunkSize)
                {
                    // Use sequential execution for small ranges
                    for (int i = fromInclusive; i < toExclusive; i++)
                    {
                        body(i);
                    }
                }
                else
                {
                    // Use parallel execution with chunking
                    System.Threading.Tasks.Parallel.For(fromInclusive, toExclusive, body);
                }
            }
        }
    }

    #region Supporting Types

    /// <summary>
    /// Represents a group of registers of the same type
    /// </summary>
    internal sealed class RegisterGroup
    {
        public MemType Type { get; }
        public int StartIndex { get; }
        public int Count { get; }

        public RegisterGroup(MemType type, int startIndex, int count)
        {
            Type = type;
            StartIndex = startIndex;
            Count = count;
        }

        /// <summary>
        /// Creates a copy with updated type
        /// </summary>
        public RegisterGroup WithType(MemType newType) => new(newType, StartIndex, Count);

        /// <summary>
        /// Creates a copy with updated start index
        /// </summary>
        public RegisterGroup WithStartIndex(int newStartIndex) => new(Type, newStartIndex, Count);

        /// <summary>
        /// Creates a copy with updated count
        /// </summary>
        public RegisterGroup WithCount(int newCount) => new(Type, StartIndex, newCount);
    }

    #endregion
}