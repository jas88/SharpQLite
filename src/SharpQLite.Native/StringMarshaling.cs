using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Native;

/// <summary>
/// String marshaling utilities for SQLite UTF-8/UTF-16 encoding
/// </summary>
internal static class StringMarshaling
{
    /// <summary>
    /// Gets UTF-8 encoded bytes for a string without allocating when possible
    /// </summary>
    /// <param name="str">The string to encode</param>
    /// <param name="pool">Array pool to rent from</param>
    /// <returns>A rented array with UTF-8 bytes</returns>
    public static byte[] RentGetUtf8Bytes(string str, ArrayPool<byte> pool)
    {
        if (string.IsNullOrEmpty(str))
        {
            return Array.Empty<byte>();
        }

        var byteCount = Encoding.UTF8.GetByteCount(str);
        var bytes = pool.Rent(byteCount);

        try
        {
            Encoding.UTF8.GetBytes(str, 0, str.Length, bytes, 0);
            return bytes;
        }
        catch
        {
            pool.Return(bytes);
            throw;
        }
    }

    /// <summary>
    /// Gets UTF-16 encoded bytes for a string without allocating when possible
    /// </summary>
    /// <param name="str">The string to encode</param>
    /// <param name="pool">Array pool to rent from</param>
    /// <returns>A rented array with UTF-16 bytes</returns>
    public static short[] RentGetUtf16Bytes(string str, ArrayPool<short> pool)
    {
        if (string.IsNullOrEmpty(str))
        {
            return Array.Empty<short>();
        }

        var charCount = str.Length;
        var bytes = pool.Rent(charCount);

        try
        {
            for (int i = 0; i < charCount; i++)
            {
                bytes[i] = (short)str[i];
            }
            return bytes;
        }
        catch
        {
            pool.Return(bytes);
            throw;
        }
    }

    /// <summary>
    /// Converts UTF-8 bytes to string efficiently
    /// </summary>
    /// <param name="utf8Bytes">UTF-8 byte span</param>
    /// <returns>The decoded string</returns>
    public static string Utf8ToString(ReadOnlySpan<byte> utf8Bytes)
    {
        if (utf8Bytes.IsEmpty)
        {
            return string.Empty;
        }

#if NETSTANDARD2_0
        var bytes = utf8Bytes.ToArray();
        return Encoding.UTF8.GetString(bytes);
#else
        return Encoding.UTF8.GetString(utf8Bytes);
#endif
    }

    /// <summary>
    /// Converts UTF-8 bytes to string from a pointer
    /// </summary>
    /// <param name="ptr">Pointer to null-terminated UTF-8 string</param>
    /// <returns>The decoded string, or null if ptr is zero</returns>
    public static unsafe string? Utf8PtrToString(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
        {
            return null;
        }

        // Find the length of the null-terminated string
        int length = 0;
        byte* p = (byte*)ptr;
        while (p[length] != 0)
        {
            length++;
        }

        if (length == 0)
        {
            return string.Empty;
        }

        var span = new ReadOnlySpan<byte>(ptr.ToPointer(), length);
        return Utf8ToString(span);
    }

    /// <summary>
    /// Converts UTF-16 bytes to string from a pointer
    /// </summary>
    /// <param name="ptr">Pointer to null-terminated UTF-16 string</param>
    /// <returns>The decoded string, or null if ptr is zero</returns>
    public static unsafe string? Utf16PtrToString(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
        {
            return null;
        }

        // Find the length of the null-terminated string
        int length = 0;
        char* p = (char*)ptr;
        while (p[length] != 0)
        {
            length++;
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return new string((char*)ptr.ToPointer(), 0, length);
    }

    /// <summary>
    /// Creates a null-terminated UTF-8 string in unmanaged memory
    /// </summary>
    /// <param name="str">The string to marshal</param>
    /// <returns>Pointer to the null-terminated UTF-8 string</returns>
    public static IntPtr StringToHGlobalUtf8(string str)
    {
        if (string.IsNullOrEmpty(str))
        {
            return IntPtr.Zero;
        }

        var byteCount = Encoding.UTF8.GetByteCount(str) + 1; // +1 for null terminator
        var ptr = Marshal.AllocHGlobal(byteCount);

        try
        {
            unsafe
            {
                byte* p = (byte*)ptr;
                #if NETSTANDARD2_0
                var tempBuffer = new byte[byteCount - 1];
                Encoding.UTF8.GetBytes(str, 0, str.Length, tempBuffer, 0);
                for (int i = 0; i < tempBuffer.Length; i++)
                {
                    p[i] = tempBuffer[i];
                }
#else
                Encoding.UTF8.GetBytes(str, new Span<byte>(p, byteCount - 1));
#endif
                p[byteCount - 1] = 0; // null terminator
            }
            return ptr;
        }
        catch
        {
            Marshal.FreeHGlobal(ptr);
            throw;
        }
    }

    /// <summary>
    /// Creates a null-terminated UTF-16 string in unmanaged memory
    /// </summary>
    /// <param name="str">The string to marshal</param>
    /// <returns>Pointer to the null-terminated UTF-16 string</returns>
    public static IntPtr StringToHGlobalUtf16(string str)
    {
        return Marshal.StringToHGlobalUni(str);
    }

    /// <summary>
    /// Frees memory allocated for a null-terminated string
    /// </summary>
    /// <param name="ptr">Pointer to the string memory</param>
    public static void FreeHGlobalString(IntPtr ptr)
    {
        if (ptr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Efficient UTF-8 string builder that uses pooled memory
    /// </summary>
    public ref struct Utf8StringBuilder
    {
        private byte[] _buffer;
        private int _position;
        private readonly ArrayPool<byte> _pool;

        public Utf8StringBuilder(ArrayPool<byte>? pool = null)
        {
            _pool = pool ?? ArrayPool<byte>.Shared;
            _buffer = _pool.Rent(256);
            _position = 0;
        }

        public Span<byte> Span => _buffer.AsSpan(0, _position);

        public ReadOnlySpan<byte> ReadOnlySpan => Span;

        public void Append(string str)
        {
            if (string.IsNullOrEmpty(str))
            {
                return;
            }

            EnsureCapacity(Encoding.UTF8.GetByteCount(str));
            var written = Encoding.UTF8.GetBytes(str, 0, str.Length, _buffer!, _position);
            _position += written;
        }

        public void Append(ReadOnlySpan<byte> bytes)
        {
            if (bytes.IsEmpty)
            {
                return;
            }

            EnsureCapacity(bytes.Length);
            bytes.CopyTo(_buffer!.AsSpan(_position));
            _position += bytes.Length;
        }

        public void Append(byte value)
        {
            EnsureCapacity(1);
            _buffer![_position] = value;
            _position++;
        }

        private void EnsureCapacity(int required)
        {
            if (_buffer == null)
            {
                _buffer = _pool.Rent(Math.Max(256, required));
                return;
            }

            var available = _buffer.Length - _position;
            if (available >= required)
            {
                return;
            }

            var newCapacity = Math.Max(_buffer.Length * 2, _position + required);
            var newBuffer = _pool.Rent(newCapacity);

            _buffer.AsSpan(0, _position).CopyTo(newBuffer);
            _pool.Return(_buffer);
            _buffer = newBuffer;
        }

        public new string ToString() => Encoding.UTF8.GetString(_buffer!, 0, _position);

        public void Dispose()
        {
            _pool.Return(_buffer);
        }
    }

    /// <summary>
    /// Helper for managing string lifetimes in P/Invoke calls
    /// </summary>
    public readonly unsafe struct Utf8StringHandle : IDisposable
    {
        private readonly IntPtr _ptr;

        public Utf8StringHandle(string str)
        {
            _ptr = StringToHGlobalUtf8(str);
        }

        public IntPtr Pointer => _ptr;

        public unsafe ReadOnlySpan<byte> Span
        {
            get
            {
                if (_ptr == IntPtr.Zero)
                {
                    return ReadOnlySpan<byte>.Empty;
                }

                int length = 0;
                byte* p = (byte*)_ptr;
                while (p[length] != 0)
                {
                    length++;
                }
                return new ReadOnlySpan<byte>(p, length);
            }
        }

        public void Dispose()
        {
            FreeHGlobalString(_ptr);
        }
    }

    /// <summary>
    /// Helper for managing UTF-16 string lifetimes in P/Invoke calls
    /// </summary>
    public readonly struct Utf16StringHandle : IDisposable
    {
        private readonly IntPtr _ptr;

        public Utf16StringHandle(string str)
        {
            _ptr = StringToHGlobalUtf16(str);
        }

        public IntPtr Pointer => _ptr;

        public unsafe ReadOnlySpan<char> Span
        {
            get
            {
                if (_ptr == IntPtr.Zero)
                {
                    return ReadOnlySpan<char>.Empty;
                }

                int length = 0;
                char* p = (char*)_ptr;
                while (p[length] != 0)
                {
                    length++;
                }
                return new ReadOnlySpan<char>(p, length);
            }
        }

        public void Dispose()
        {
            Marshal.FreeHGlobal(_ptr);
        }
    }
}