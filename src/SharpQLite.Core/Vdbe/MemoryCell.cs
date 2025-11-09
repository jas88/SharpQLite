using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Represents a memory cell in the VDBE with complete SQLite type support.
    /// Enhanced version with high-performance operations using Memory<T> and Span<T>.
    /// </summary>
    public sealed class MemoryCell : IDisposable
    {
        private object? _value;
        private MemType _type;
        private MemFlags _flags;
        private int _length;
        private Affinity _affinity;
        private byte[]? _blobData;
        private string? _stringData;
        private Memory<byte> _memory;
        private bool _disposed;

        // Performance-critical fields for direct access
        private long _intValue;
        private double _realValue;
        private bool _boolValue;

        /// <summary>
        /// Gets the memory cell type
        /// </summary>
        public MemType Type => _type;

        /// <summary>
        /// Gets the memory cell flags
        /// </summary>
        public MemFlags Flags => _flags;

        /// <summary>
        /// Gets or sets the column affinity
        /// </summary>
        public Affinity Affinity
        {
            get => _affinity;
            set => _affinity = value;
        }

        /// <summary>
        /// Gets the length of string or blob values
        /// </summary>
        public int Length => _length;

        /// <summary>
        /// Gets whether the value is null
        /// </summary>
        public bool IsNull => _type == MemType.Null;

        /// <summary>
        /// Gets whether the value is numeric
        /// </summary>
        public bool IsNumeric => _type >= MemType.Int8 && _type <= MemType.Double;

        /// <summary>
        /// Gets whether the value is an integer
        /// </summary>
        public bool IsInteger => _type >= MemType.Int8 && _type <= MemType.Int64;

        /// <summary>
        /// Gets whether the value is real
        /// </summary>
        public bool IsReal => _type == MemType.Float || _type == MemType.Double;

        /// <summary>
        /// Gets whether the value is a string
        /// </summary>
        public bool IsString => _type == MemType.String;

        /// <summary>
        /// Gets whether the value is a blob
        /// </summary>
        public bool IsBlob => _type == MemType.Blob;

        /// <summary>
        /// Gets whether the value is a boolean
        /// </summary>
        public bool IsBoolean => _type == MemType.Boolean;

        /// <summary>
        /// Gets whether the memory is zero-filled
        /// </summary>
        public bool IsZero => (_flags & MemFlags.Zero) != 0;

        /// <summary>
        /// Gets whether the memory is ephemeral
        /// </summary>
        public bool IsEphemeral => (_flags & MemFlags.Ephemeral) != 0;

        /// <summary>
        /// Gets the underlying memory span for efficient operations
        /// </summary>
        public ReadOnlySpan<byte> DataSpan
        {
            get
            {
                return _type switch
                {
                    MemType.Blob => _memory.Span,
                    MemType.String => Encoding.UTF8.GetBytes(_stringData ?? string.Empty),
                    MemType.Int8 => BitConverter.GetBytes(_intValue),
                    MemType.Int16 => BitConverter.GetBytes(_intValue),
                    MemType.Int32 => BitConverter.GetBytes(_intValue),
                    MemType.Int64 => BitConverter.GetBytes(_intValue),
                    MemType.Float => BitConverter.GetBytes(_realValue),
                    MemType.Double => BitConverter.GetBytes(_realValue),
                    MemType.Boolean => BitConverter.GetBytes(_boolValue),
                    _ => ReadOnlySpan<byte>.Empty
                };
            }
        }

        /// <summary>
        /// Initializes a new memory cell
        /// </summary>
        public MemoryCell()
        {
            _type = MemType.Null;
            _flags = MemFlags.Null;
            _affinity = Affinity.None;
            _length = 0;
            _intValue = 0;
            _realValue = 0.0;
            _boolValue = false;
        }

        /// <summary>
        /// Sets the cell to null
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetNull()
        {
            ClearValue();
            _type = MemType.Null;
            _flags |= MemFlags.Null;
            _length = 0;
        }

        /// <summary>
        /// Sets the cell to an 8-bit integer value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetInt8(sbyte value)
        {
            ClearValue();
            _intValue = value;
            _type = MemType.Int8;
            _flags = MemFlags.Signed;
            _length = 1;
        }

        /// <summary>
        /// Sets the cell to a 16-bit integer value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetInt16(short value)
        {
            ClearValue();
            _intValue = value;
            _type = MemType.Int16;
            _flags = MemFlags.Signed;
            _length = 2;
        }

        /// <summary>
        /// Sets the cell to a 32-bit integer value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetInt32(int value)
        {
            ClearValue();
            _intValue = value;
            _type = MemType.Int32;
            _flags = MemFlags.Signed;
            _length = 4;
        }

        /// <summary>
        /// Sets the cell to a 64-bit integer value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetInt64(long value)
        {
            ClearValue();
            _intValue = value;
            _type = MemType.Int64;
            _flags = MemFlags.Signed;
            _length = 8;
        }

        /// <summary>
        /// Sets the cell to a single precision floating point value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetFloat(float value)
        {
            ClearValue();
            _realValue = value;
            _type = MemType.Float;
            _flags = MemFlags.None;
            _length = 4;
        }

        /// <summary>
        /// Sets the cell to a double precision floating point value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetDouble(double value)
        {
            ClearValue();
            _realValue = value;
            _type = MemType.Double;
            _flags = MemFlags.None;
            _length = 8;
        }

        /// <summary>
        /// Sets the cell to a string value
        /// </summary>
        public void SetString(string value, MemFlags flags = MemFlags.None)
        {
            ClearValue();
            _stringData = value ?? string.Empty;
            _type = MemType.String;
            _flags = flags | MemFlags.Static;
            _length = _stringData.Length;
            _affinity = Affinity.Text;
        }

        /// <summary>
        /// Sets the cell to a blob value
        /// </summary>
        public void SetBlob(byte[] value, MemFlags flags = MemFlags.None)
        {
            ClearValue();
            if (value != null && value.Length > 0)
            {
                _blobData = new byte[value.Length];
                Buffer.BlockCopy(value, 0, _blobData, 0, value.Length);
                _memory = _blobData;
            }
            _type = MemType.Blob;
            _flags = flags | MemFlags.Blob;
            _length = _blobData?.Length ?? 0;
            _affinity = Affinity.Blob;
        }

        /// <summary>
        /// Sets the cell to a blob value using Memory<T>
        /// </summary>
        public void SetBlob(Memory<byte> value, MemFlags flags = MemFlags.None)
        {
            ClearValue();
            _memory = value;
            _type = MemType.Blob;
            _flags = flags | MemFlags.Blob;
            _length = value.Length;
            _affinity = Affinity.Blob;
        }

        /// <summary>
        /// Sets the cell to a boolean value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public void SetBoolean(bool value)
        {
            ClearValue();
            _boolValue = value;
            _type = MemType.Boolean;
            _flags = MemFlags.None;
            _length = 1;
        }

        /// <summary>
        /// Sets the cell to a zero-filled blob
        /// </summary>
        public void SetZero(int length)
        {
            ClearValue();
            _blobData = new byte[length];
            _memory = _blobData;
            _type = MemType.Blob;
            _flags = MemFlags.Blob | MemFlags.Zero;
            _length = length;
            _affinity = Affinity.Blob;
        }

        /// <summary>
        /// Gets the value as a 64-bit integer with type conversion
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public long AsInt64()
        {
            return _type switch
            {
                MemType.Null => 0,
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => _intValue,
                MemType.Float or MemType.Double => (long)_realValue,
                MemType.String => TryParseInt64(_stringData ?? string.Empty, out var result) ? result : 0,
                MemType.Boolean => _boolValue ? 1 : 0,
                MemType.Blob => ParseBlobAsInt64(),
                _ => 0
            };
        }

        /// <summary>
        /// Gets the value as a double with type conversion
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public double AsDouble()
        {
            return _type switch
            {
                MemType.Null => double.NaN,
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => (double)_intValue,
                MemType.Float or MemType.Double => _realValue,
                MemType.String => TryParseDouble(_stringData ?? string.Empty, out var result) ? result : double.NaN,
                MemType.Boolean => _boolValue ? 1.0 : 0.0,
                MemType.Blob => ParseBlobAsDouble(),
                _ => double.NaN
            };
        }

        /// <summary>
        /// Gets the value as a string with type conversion
        /// </summary>
        public string AsString()
        {
            return _type switch
            {
                MemType.Null => string.Empty,
                MemType.String => _stringData ?? string.Empty,
                MemType.Blob => Convert.ToBase64String(_memory.Span),
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => _intValue.ToString(),
                MemType.Float or MemType.Double => _realValue.ToString("G17"),
                MemType.Boolean => _boolValue.ToString(),
                _ => string.Empty
            };
        }

        /// <summary>
        /// Gets the value as a byte array
        /// </summary>
        public byte[] AsBlob()
        {
            return _type switch
            {
                MemType.Blob => _memory.ToArray(),
                MemType.String => Encoding.UTF8.GetBytes(_stringData ?? string.Empty),
                MemType.Int8 => BitConverter.GetBytes((sbyte)_intValue),
                MemType.Int16 => BitConverter.GetBytes((short)_intValue),
                MemType.Int32 => BitConverter.GetBytes((int)_intValue),
                MemType.Int64 => BitConverter.GetBytes(_intValue),
                MemType.Float => BitConverter.GetBytes((float)_realValue),
                MemType.Double => BitConverter.GetBytes(_realValue),
                MemType.Boolean => BitConverter.GetBytes(_boolValue),
                _ => Array.Empty<byte>()
            };
        }

        /// <summary>
        /// Gets the value as a boolean with type conversion
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public bool AsBoolean()
        {
            return _type switch
            {
                MemType.Boolean => _boolValue,
                MemType.Null => false,
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => _intValue != 0,
                MemType.Float or MemType.Double => Math.Abs(_realValue) > double.Epsilon,
                MemType.String => !string.IsNullOrEmpty(_stringData) && _stringData != "0",
                MemType.Blob => _memory.Length > 0,
                _ => false
            };
        }

        /// <summary>
        /// Applies type affinity to the value
        /// </summary>
        public void ApplyAffinity(Affinity affinity)
        {
            if (affinity == _affinity || affinity == Affinity.None) return;

            switch (affinity)
            {
                case Affinity.Integer:
                    SetInt64(AsInt64());
                    break;
                case Affinity.Real:
                    SetDouble(AsDouble());
                    break;
                case Affinity.Text:
                    SetString(AsString());
                    break;
                case Affinity.Blob:
                    SetBlob(AsBlob());
                    break;
                case Affinity.Numeric:
                    // Try integer first, then real
                    if (IsInteger || TryParseInt64(AsString(), out var intVal))
                    {
                        SetInt64(intVal);
                    }
                    else
                    {
                        SetDouble(AsDouble());
                    }
                    break;
            }
        }

        /// <summary>
        /// Copies the value from another memory cell
        /// </summary>
        public void CopyFrom(MemoryCell other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            ClearValue();

            switch (other._type)
            {
                case MemType.Null:
                    SetNull();
                    break;
                case MemType.Int8:
                    SetInt8((sbyte)other._intValue);
                    break;
                case MemType.Int16:
                    SetInt16((short)other._intValue);
                    break;
                case MemType.Int32:
                    SetInt32((int)other._intValue);
                    break;
                case MemType.Int64:
                    SetInt64(other._intValue);
                    break;
                case MemType.Float:
                    SetFloat((float)other._realValue);
                    break;
                case MemType.Double:
                    SetDouble(other._realValue);
                    break;
                case MemType.String:
                    SetString(other._stringData!, other._flags);
                    break;
                case MemType.Blob:
                    SetBlob(other._memory, other._flags);
                    break;
                case MemType.Boolean:
                    SetBoolean(other._boolValue);
                    break;
            }

            _affinity = other._affinity;
        }

        /// <summary>
        /// Moves the value from another memory cell (source becomes null)
        /// </summary>
        public void MoveFrom(MemoryCell other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            CopyFrom(other);
            other.SetNull();
        }

        /// <summary>
        /// Serializes the memory cell to a byte array
        /// </summary>
        public byte[] Serialize()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            writer.Write((byte)_type);
            writer.Write((byte)_flags);
            writer.Write((byte)_affinity);
            writer.Write(_length);

            switch (_type)
            {
                case MemType.Int8:
                case MemType.Int16:
                case MemType.Int32:
                case MemType.Int64:
                    writer.Write(_intValue);
                    break;
                case MemType.Float:
                case MemType.Double:
                    writer.Write(_realValue);
                    break;
                case MemType.Boolean:
                    writer.Write(_boolValue);
                    break;
                case MemType.String:
                    writer.Write(_stringData ?? string.Empty);
                    break;
                case MemType.Blob:
                    writer.Write(_memory.Span);
                    break;
            }

            return stream.ToArray();
        }

        /// <summary>
        /// Deserializes a memory cell from a byte array
        /// </summary>
        public static MemoryCell Deserialize(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            using var stream = new MemoryStream(data);
            using var reader = new BinaryReader(stream);

            var cell = new MemoryCell();
            cell._type = (MemType)reader.ReadByte();
            cell._flags = (MemFlags)reader.ReadByte();
            cell._affinity = (Affinity)reader.ReadByte();
            cell._length = reader.ReadInt32();

            switch (cell._type)
            {
                case MemType.Int8:
                    cell._intValue = reader.ReadSByte();
                    break;
                case MemType.Int16:
                    cell._intValue = reader.ReadInt16();
                    break;
                case MemType.Int32:
                    cell._intValue = reader.ReadInt32();
                    break;
                case MemType.Int64:
                    cell._intValue = reader.ReadInt64();
                    break;
                case MemType.Float:
                    cell._realValue = reader.ReadSingle();
                    break;
                case MemType.Double:
                    cell._realValue = reader.ReadDouble();
                    break;
                case MemType.Boolean:
                    cell._boolValue = reader.ReadBoolean();
                    break;
                case MemType.String:
                    cell._stringData = reader.ReadString();
                    break;
                case MemType.Blob:
                    var blobLength = reader.ReadInt32();
                    var blobData = reader.ReadBytes(blobLength);
                    cell.SetBlob(blobData);
                    break;
            }

            return cell;
        }

        /// <summary>
        /// Compares this memory cell with another
        /// </summary>
        public int CompareTo(MemoryCell other)
        {
            if (other == null) return 1;

            // Handle null comparisons
            if (IsNull && other.IsNull) return 0;
            if (IsNull) return -1;
            if (other.IsNull) return 1;

            // Apply affinity for comparison
            var affinity = GetComparisonAffinity(_affinity, other._affinity);

            // Apply affinity to both operands for consistent comparison
            ApplyAffinity(affinity);
            other.ApplyAffinity(affinity);

            // Compare based on type
            if (IsNumeric && other.IsNumeric)
            {
                var thisVal = AsDouble();
                var otherVal = other.AsDouble();
                return thisVal.CompareTo(otherVal);
            }

            if (IsString && other.IsString)
            {
                return string.Compare(AsString(), other.AsString(), StringComparison.Ordinal);
            }

            if (IsBlob && other.IsBlob)
            {
                var thisSpan = _memory.Span;
                var otherSpan = other._memory.Span;
                return thisSpan.SequenceCompareTo(otherSpan);
            }

            // Fall back to string comparison
            return string.Compare(AsString(), other.AsString(), StringComparison.Ordinal);
        }

        /// <summary>
        /// Gets the hash code for the memory cell
        /// </summary>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_type);
            hash.Add(_flags);
            hash.Add(_affinity);

            hash.Add(_type switch
            {
                MemType.String => _stringData?.GetHashCode(StringComparison.Ordinal) ?? 0,
                MemType.Blob => _memory.Length, // Hash length for performance
                MemType.Int8 or MemType.Int16 or MemType.Int32 or MemType.Int64 => _intValue.GetHashCode(),
                MemType.Float or MemType.Double => _realValue.GetHashCode(),
                MemType.Boolean => _boolValue.GetHashCode(),
                _ => 0
            });

            return hash.ToHashCode();
        }

        /// <summary>
        /// String representation for debugging
        /// </summary>
        public override string ToString()
        {
            return _type switch
            {
                MemType.Null => "NULL",
                MemType.String => $"\"{_stringData}\"",
                MemType.Blob => IsZero ? $"x'00...0'({_length} bytes)" : $"x'{Convert.ToHexString(_memory.Span[..Math.Min(8, _memory.Length)])}'({_length} bytes)",
                MemType.Boolean => _boolValue.ToString().ToUpperInvariant(),
                _ => _type switch
                {
                    MemType.Int8 => ((sbyte)_intValue).ToString(),
                    MemType.Int16 => ((short)_intValue).ToString(),
                    MemType.Int32 => ((int)_intValue).ToString(),
                    MemType.Int64 => _intValue.ToString(),
                    MemType.Float => ((float)_realValue).ToString("G9"),
                    MemType.Double => _realValue.ToString("G17"),
                    _ => _value?.ToString() ?? "NULL"
                }
            };
        }

        /// <summary>
        /// Clears the current value
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ClearValue()
        {
            _value = null;
            _blobData = null;
            _stringData = null;
            _memory = Memory<byte>.Empty;
            _flags &= ~MemFlags.Null;
        }

        /// <summary>
        /// Tries to parse a string as int64
        /// </summary>
        private static bool TryParseInt64(string s, out long result)
        {
            // Strip whitespace and try to parse
            s = s.Trim();
            return long.TryParse(s, out result) ||
                   (double.TryParse(s, out var d) && Math.Abs(d - (long)d) < double.Epsilon && (result = (long)d) != 0);
        }

        /// <summary>
        /// Tries to parse a string as double
        /// </summary>
        private static bool TryParseDouble(string s, out double result)
        {
            s = s.Trim();
            return double.TryParse(s, out result);
        }

        /// <summary>
        /// Parses blob data as int64
        /// </summary>
        private long ParseBlobAsInt64()
        {
            var span = _memory.Span;
            if (span.Length >= 8)
                return BitConverter.ToInt64(span);
            if (span.Length >= 4)
                return BitConverter.ToInt32(span);
            if (span.Length >= 2)
                return BitConverter.ToInt16(span);
            if (span.Length >= 1)
                return span[0];
            return 0;
        }

        /// <summary>
        /// Parses blob data as double
        /// </summary>
        private double ParseBlobAsDouble()
        {
            var span = _memory.Span;
            if (span.Length >= 8)
                return BitConverter.ToDouble(span);
            if (span.Length >= 4)
                return BitConverter.ToSingle(span);
            return 0.0;
        }

        /// <summary>
        /// Gets the comparison affinity for two types
        /// </summary>
        private static Affinity GetComparisonAffinity(Affinity left, Affinity right)
        {
            // SQLite affinity rules for comparison
            if (left == right) return left;

            if (left == Affinity.None) return right;
            if (right == Affinity.None) return left;

            if (left == Affinity.Text || right == Affinity.Text) return Affinity.Text;
            if (left == Affinity.Blob || right == Affinity.Blob) return Affinity.Blob;
            if (left == Affinity.Real || right == Affinity.Real) return Affinity.Real;
            if (left == Affinity.Numeric || right == Affinity.Numeric) return Affinity.Numeric;

            return Affinity.Integer; // Default to integer
        }

        /// <summary>
        /// Disposes the memory cell
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            ClearValue();
            _disposed = true;
        }
    }
}