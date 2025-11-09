using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Native;

/// <summary>
/// Binary-compatible structure definitions for SQLite C API
/// </summary>
internal static class Structures
{
    /// <summary>
    /// Opaque handle for SQLite database connection
    /// This is defined as an IntPtr since the internal structure is opaque
    /// and should never be accessed directly from managed code
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3 sqlite3) => sqlite3._handle;
        public static implicit operator Sqlite3(IntPtr handle) => new(handle);

        public static readonly Sqlite3 Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite prepared statement
    /// This is defined as an IntPtr since the internal structure is opaque
    /// and should never be accessed directly from managed code
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Stmt
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Stmt(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Stmt stmt) => stmt._handle;
        public static implicit operator Sqlite3Stmt(IntPtr handle) => new(handle);

        public static readonly Sqlite3Stmt Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite blob object
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Blob
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Blob(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Blob blob) => blob._handle;
        public static implicit operator Sqlite3Blob(IntPtr handle) => new(handle);

        public static readonly Sqlite3Blob Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite backup object
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Backup
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Backup(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Backup backup) => backup._handle;
        public static implicit operator Sqlite3Backup(IntPtr handle) => new(handle);

        public static readonly Sqlite3Backup Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite value object
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Value
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Value(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Value value) => value._handle;
        public static implicit operator Sqlite3Value(IntPtr handle) => new(handle);

        public static readonly Sqlite3Value Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite context object
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Context
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Context(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Context context) => context._handle;
        public static implicit operator Sqlite3Context(IntPtr handle) => new(handle);

        public static readonly Sqlite3Context Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// Opaque handle for SQLite mutex object
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Mutex
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Mutex(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Mutex mutex) => mutex._handle;
        public static implicit operator Sqlite3Mutex(IntPtr handle) => new(handle);

        public static readonly Sqlite3Mutex Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// SQLite VFS (Virtual File System) structure
    /// This structure should only be accessed through the provided API functions
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Vfs
    {
        private readonly IntPtr _handle; // Opaque handle - never access directly

        public IntPtr Handle => _handle;

        public Sqlite3Vfs(IntPtr handle) => _handle = handle;

        public static implicit operator IntPtr(Sqlite3Vfs vfs) => vfs._handle;
        public static implicit operator Sqlite3Vfs(IntPtr handle) => new(handle);

        public static readonly Sqlite3Vfs Null = new(IntPtr.Zero);
        public bool IsNull => _handle == IntPtr.Zero;
    }

    /// <summary>
    /// 64-bit integer type used throughout SQLite
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Int64
    {
        private readonly long _value;

        public long Value => _value;

        public Sqlite3Int64(long value) => _value = value;

        public static implicit operator long(Sqlite3Int64 value) => value._value;
        public static implicit operator Sqlite3Int64(long value) => new(value);

        public static readonly Sqlite3Int64 Zero = new(0);
        public static readonly Sqlite3Int64 MinValue = new(long.MinValue);
        public static readonly Sqlite3Int64 MaxValue = new(long.MaxValue);
    }

    /// <summary>
    /// Unsigned 64-bit integer type used throughout SQLite
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Sqlite3Uint64
    {
        private readonly ulong _value;

        public ulong Value => _value;

        public Sqlite3Uint64(ulong value) => _value = value;

        public static implicit operator ulong(Sqlite3Uint64 value) => value._value;
        public static implicit operator Sqlite3Uint64(ulong value) => new(value);

        public static readonly Sqlite3Uint64 Zero = new(0);
        public static readonly Sqlite3Uint64 MaxValue = new(ulong.MaxValue);
    }
}