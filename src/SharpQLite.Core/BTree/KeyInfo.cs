using System;
using System.Collections.Generic;

namespace SharpQLite.BTree
{
    /// <summary>
    /// Represents key information for B-tree cursor operations.
    /// This type encapsulates the comparison logic and key format for B-tree indexes.
    /// </summary>
    public sealed class KeyInfo : IDisposable
    {
        private readonly TypeAffinity[] _affinities;
        private readonly bool[] _descFlags;
        private readonly CollatingSequence[] _collSeqs;
        private bool _disposed;

        /// <summary>
        /// Gets the number of key columns
        /// </summary>
        public int ColumnCount => _affinities.Length;

        /// <summary>
        /// Gets the key encodings for each column
        /// </summary>
        public IReadOnlyList<TypeAffinity> Affinities => _affinities;

        /// <summary>
        /// Gets whether each column is sorted descending
        /// </summary>
        public IReadOnlyList<bool> DescFlags => _descFlags;

        /// <summary>
        /// Gets the collating sequences for each column
        /// </summary>
        public IReadOnlyList<CollatingSequence> CollSeqs => _collSeqs;

        /// <summary>
        /// Gets whether this key info is for a primary key
        /// </summary>
        public bool IsPrimaryKey { get; init; }

        /// <summary>
        /// Gets the table name this key info belongs to
        /// </summary>
        public string? TableName { get; init; }

        /// <summary>
        /// Gets the index name this key info belongs to
        /// </summary>
        public string? IndexName { get; init; }

        /// <summary>
        /// Initializes a new KeyInfo for the specified number of columns
        /// </summary>
        /// <param name="columnCount">The number of columns in the key</param>
        public KeyInfo(int columnCount)
        {
            if (columnCount < 0) throw new ArgumentOutOfRangeException(nameof(columnCount));
            
            _affinities = new TypeAffinity[columnCount];
            _descFlags = new bool[columnCount];
            _collSeqs = new CollatingSequence[columnCount];
            
            // Initialize with default values
            for (int i = 0; i < columnCount; i++)
            {
                _affinities[i] = TypeAffinity.None;
                _collSeqs[i] = CollatingSequence.Binary;
            }
        }

        /// <summary>
        /// Initializes a new KeyInfo with the specified affinities
        /// </summary>
        /// <param name="affinities">The type affinities for each column</param>
        public KeyInfo(params TypeAffinity[] affinities)
        {
            _affinities = (TypeAffinity[])affinities.Clone();
            _descFlags = new bool[affinities.Length];
            _collSeqs = new CollatingSequence[affinities.Length];
            
            for (int i = 0; i < affinities.Length; i++)
            {
                _collSeqs[i] = affinities[i] == TypeAffinity.Text ? CollatingSequence.NoCase : CollatingSequence.Binary;
            }
        }

        /// <summary>
        /// Sets the affinity for a specific column
        /// </summary>
        /// <param name="column">The column index (0-based)</param>
        /// <param name="affinity">The type affinity</param>
        public void SetAffinity(int column, TypeAffinity affinity)
        {
            ThrowIfDisposed();
            if (column < 0 || column >= _affinities.Length)
                throw new ArgumentOutOfRangeException(nameof(column));
            
            _affinities[column] = affinity;
        }

        /// <summary>
        /// Sets the descending flag for a specific column
        /// </summary>
        /// <param name="column">The column index (0-based)</param>
        /// <param name="desc">Whether the column is sorted descending</param>
        public void SetDescFlag(int column, bool desc)
        {
            ThrowIfDisposed();
            if (column < 0 || column >= _descFlags.Length)
                throw new ArgumentOutOfRangeException(nameof(column));
            
            _descFlags[column] = desc;
        }

        /// <summary>
        /// Sets the collating sequence for a specific column
        /// </summary>
        /// <param name="column">The column index (0-based)</param>
        /// <param name="collSeq">The collating sequence</param>
        public void SetCollSeq(int column, CollatingSequence collSeq)
        {
            ThrowIfDisposed();
            if (column < 0 || column >= _collSeqs.Length)
                throw new ArgumentOutOfRangeException(nameof(column));
            
            _collSeqs[column] = collSeq;
        }

        /// <summary>
        /// Compares two keys using this key info
        /// </summary>
        /// <param name="key1">The first key</param>
        /// <param name="key2">The second key</param>
        /// <returns>Negative if key1 < key2, 0 if equal, positive if key1 > key2</returns>
        public int Compare(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            ThrowIfDisposed();
            
            // Parse the keys as records and compare column by column
            var record1 = ParseKeyRecord(key1);
            var record2 = ParseKeyRecord(key2);

            int minColumns = Math.Min(record1.Length, record2.Length);
            
            for (int i = 0; i < minColumns; i++)
            {
                int cmp = CompareColumnValues(i, record1[i], record2[i]);
                if (cmp != 0)
                {
                    return _descFlags[i] ? -cmp : cmp;
                }
            }

            // If all compared columns are equal, the shorter key comes first
            return record1.Length - record2.Length;
        }

        /// <summary>
        /// Gets the affinity for a specific column
        /// </summary>
        /// <param name="column">The column index</param>
        /// <returns>The type affinity</returns>
        public TypeAffinity GetAffinity(int column)
        {
            ThrowIfDisposed();
            if (column < 0 || column >= _affinities.Length)
                throw new ArgumentOutOfRangeException(nameof(column));
            
            return _affinities[column];
        }

        /// <summary>
        /// Creates a copy of this KeyInfo
        /// </summary>
        /// <returns>A new KeyInfo with the same settings</returns>
        public KeyInfo Clone()
        {
            ThrowIfDisposed();
            
            var clone = new KeyInfo(_affinities.Length)
            {
                IsPrimaryKey = IsPrimaryKey,
                TableName = TableName,
                IndexName = IndexName
            };

            Array.Copy(_affinities, clone._affinities, _affinities.Length);
            Array.Copy(_descFlags, clone._descFlags, _descFlags.Length);
            Array.Copy(_collSeqs, clone._collSeqs, _collSeqs.Length);

            return clone;
        }

        private int CompareColumnValues(int column, ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
        {
            var affinity = _affinities[column];
            var collSeq = _collSeqs[column];

            return affinity switch
            {
                TypeAffinity.Integer => CompareIntegerValues(value1, value2),
                TypeAffinity.Real => CompareRealValues(value1, value2),
                TypeAffinity.Text => collSeq.Compare(value1, value2),
                TypeAffinity.Blob => CompareBlobValues(value1, value2),
                TypeAffinity.Numeric => CompareNumericValues(value1, value2),
                _ => CompareBlobValues(value1, value2)
            };
        }

        private static int CompareIntegerValues(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
        {
            var int1 = ParseIntegerValue(value1);
            var int2 = ParseIntegerValue(value2);
            return int1.CompareTo(int2);
        }

        private static int CompareRealValues(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
        {
            var real1 = ParseRealValue(value1);
            var real2 = ParseRealValue(value2);
            return real1.CompareTo(real2);
        }

        private static int CompareBlobValues(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
        {
            return value1.SequenceCompareTo(value2);
        }

        private static int CompareNumericValues(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
        {
            // Try integer first, then real
            if (TryParseIntegerValue(value1, out var int1) && TryParseIntegerValue(value2, out var int2))
                return int1.CompareTo(int2);
            
            if (TryParseRealValue(value1, out var real1) && TryParseRealValue(value2, out var real2))
                return real1.CompareTo(real2);
            
            // Fall back to blob comparison
            return value1.SequenceCompareTo(value2);
        }

        private static long ParseIntegerValue(ReadOnlySpan<byte> value)
        {
            // Simplified integer parsing - in real implementation would handle SQLite's integer format
            if (value.Length == 8)
                return BitConverter.ToInt64(value);
            
            return value.Length > 0 ? long.Parse(value.Span) : 0;
        }

        private static bool TryParseIntegerValue(ReadOnlySpan<byte> value, out long result)
        {
            result = 0;
            if (value.Length != 8) return false;
            
            result = BitConverter.ToInt64(value);
            return true;
        }

        private static double ParseRealValue(ReadOnlySpan<byte> value)
        {
            // Simplified real parsing - in real implementation would handle SQLite's real format
            if (value.Length == 8)
                return BitConverter.ToDouble(value);
            
            return value.Length > 0 ? double.Parse(value.Span) : 0.0;
        }

        private static bool TryParseRealValue(ReadOnlySpan<byte> value, out double result)
        {
            result = 0.0;
            if (value.Length != 8) return false;
            
            result = BitConverter.ToDouble(value);
            return true;
        }

        private static ReadOnlySpan<byte>[] ParseKeyRecord(ReadOnlySpan<byte> key)
        {
            // Simplified key parsing - in real implementation would parse SQLite record format
            return new[] { key };
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(KeyInfo));
        }

        /// <summary>
        /// Disposes the KeyInfo and its resources
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                // Dispose collating sequences if they're disposable
                for (int i = 0; i < _collSeqs.Length; i++)
                {
                    if (_collSeqs[i] is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                }
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// Represents a collating sequence for text comparison
    /// </summary>
    public abstract class CollatingSequence
    {
        /// <summary>
        /// Gets the name of the collating sequence
        /// </summary>
        public abstract string Name { get; }

        /// <summary>
        /// Compares two text values
        /// </summary>
        /// <param name="value1">The first value</param>
        /// <param name="value2">The second value</param>
        /// <returns>Negative if value1 < value2, 0 if equal, positive if value1 > value2</returns>
        public abstract int Compare(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2);

        /// <summary>
        /// Binary collating sequence
        /// </summary>
        public static readonly CollatingSequence Binary = new BinaryCollatingSequence();

        /// <summary>
        /// NoCase collating sequence (case-insensitive)
        /// </summary>
        public static readonly CollatingSequence NoCase = new NoCaseCollatingSequence();

        /// <summary>
        /// Reverse collating sequence (reverse order)
        /// </summary>
        public static readonly CollatingSequence Reverse = new ReverseCollatingSequence();

        private sealed class BinaryCollatingSequence : CollatingSequence
        {
            public override string Name => "BINARY";

            public override int Compare(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
            {
                return value1.SequenceCompareTo(value2);
            }
        }

        private sealed class NoCaseCollatingSequence : CollatingSequence
        {
            public override string Name => "NOCASE";

            public override int Compare(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
            {
                // Convert to lowercase strings for case-insensitive comparison
                var str1 = System.Text.Encoding.UTF8.GetString(value1).ToLowerInvariant();
                var str2 = System.Text.Encoding.UTF8.GetString(value2).ToLowerInvariant();
                return string.Compare(str1, str2, StringComparison.Ordinal);
            }
        }

        private sealed class ReverseCollatingSequence : CollatingSequence
        {
            public override string Name => "REVERSE";

            public override int Compare(ReadOnlySpan<byte> value1, ReadOnlySpan<byte> value2)
            {
                return -value1.SequenceCompareTo(value2);
            }
        }
    }
}