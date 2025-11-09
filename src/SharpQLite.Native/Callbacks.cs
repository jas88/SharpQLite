using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Native;

/// <summary>
/// SQLite callback delegates and user data management
/// </summary>
public static class Callbacks
{
    /// <summary>
    /// Callback function for sqlite3_exec()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="columnCount">Number of columns</param>
    /// <param name="columnValues">Column values</param>
    /// <param name="columnNames">Column names</param>
    /// <returns>0 to continue, non-zero to abort</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int ExecCallback(
        IntPtr userData,
        int columnCount,
        IntPtr columnValues,
        IntPtr columnNames);

    /// <summary>
    /// Callback function for sqlite3_trace()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="sql">SQL statement</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void TraceCallback(
        IntPtr userData,
        [MarshalAs(UnmanagedType.LPStr)] string sql);

    /// <summary>
    /// Callback function for sqlite3_trace_v2()
    /// </summary>
    /// <param name="traceEventCode">Trace event code</param>
    /// <param name="userData">User data pointer</param>
    /// <param name="parameter1">First parameter (context-dependent)</param>
    /// <param name="parameter2">Second parameter (context-dependent)</param>
    /// <returns>0 to continue, non-zero to abort</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int TraceV2Callback(
        uint traceEventCode,
        IntPtr userData,
        IntPtr parameter1,
        IntPtr parameter2);

    /// <summary>
    /// Callback function for sqlite3_busy_handler()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="count">Number of times the callback has been invoked</param>
    /// <returns>0 to continue trying, non-zero to abort</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int BusyCallback(
        IntPtr userData,
        int count);

    /// <summary>
    /// Callback function for sqlite3_progress_handler()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <returns>0 to continue, non-zero to interrupt</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int ProgressCallback(
        IntPtr userData);

    /// <summary>
    /// Callback function for sqlite3_commit_hook()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <returns>0 to commit, non-zero to rollback</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int CommitCallback(
        IntPtr userData);

    /// <summary>
    /// Callback function for sqlite3_rollback_hook()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void RollbackCallback(
        IntPtr userData);

    /// <summary>
    /// Callback function for sqlite3_update_hook()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="operationType">Type of operation (SQLITE_INSERT, SQLITE_UPDATE, or SQLITE_DELETE)</param>
    /// <param name="databaseName">Database name</param>
    /// <param name="tableName">Table name</param>
    /// <param name="rowId">Row ID</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void UpdateCallback(
        IntPtr userData,
        int operationType,
        [MarshalAs(UnmanagedType.LPStr)] string databaseName,
        [MarshalAs(UnmanagedType.LPStr)] string tableName,
        long rowId);

    /// <summary>
    /// Callback function for sqlite3_authorizer()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="actionCode">Action code</param>
    /// <param name="parameter1">First parameter (action-dependent)</param>
    /// <param name="parameter2">Second parameter (action-dependent)</param>
    /// <param name="databaseName">Database name</param>
    /// <param name="triggerName">Trigger name or inner-most trigger name</param>
    /// <returns>SQLITE_OK, SQLITE_DENY, or SQLITE_IGNORE</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int AuthorizerCallback(
        IntPtr userData,
        int actionCode,
        [MarshalAs(UnmanagedType.LPStr)] string parameter1,
        [MarshalAs(UnmanagedType.LPStr)] string parameter2,
        [MarshalAs(UnmanagedType.LPStr)] string databaseName,
        [MarshalAs(UnmanagedType.LPStr)] string triggerName);

    /// <summary>
    /// Callback function for sqlite3_collation_needed()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="databaseHandle">Database handle</param>
    /// <param name="encoding">Text encoding</param>
    /// <param name="collationName">Collation name</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void CollationNeededCallback(
        IntPtr userData,
        IntPtr databaseHandle,
        int encoding,
        [MarshalAs(UnmanagedType.LPStr)] string collationName);

    /// <summary>
    /// Callback function for sqlite3_collation_needed16()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="databaseHandle">Database handle</param>
    /// <param name="encoding">Text encoding</param>
    /// <param name="collationName">Collation name (UTF-16)</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void CollationNeeded16Callback(
        IntPtr userData,
        IntPtr databaseHandle,
        int encoding,
        [MarshalAs(UnmanagedType.LPWStr)] string collationName);

    /// <summary>
    /// Scalar function callback
    /// </summary>
    /// <param name="context">Function context</param>
    /// <param name="argumentCount">Number of arguments</param>
    /// <param name="arguments">Function arguments</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void ScalarFunctionCallback(
        IntPtr context,
        int argumentCount,
        IntPtr arguments);

    /// <summary>
    /// Aggregate function step callback
    /// </summary>
    /// <param name="context">Function context</param>
    /// <param name="argumentCount">Number of arguments</param>
    /// <param name="arguments">Function arguments</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void AggregateStepCallback(
        IntPtr context,
        int argumentCount,
        IntPtr arguments);

    /// <summary>
    /// Aggregate function final callback
    /// </summary>
    /// <param name="context">Function context</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void AggregateFinalCallback(
        IntPtr context);

    /// <summary>
    /// Window function step callback
    /// </summary>
    /// <param name="context">Function context</param>
    /// <param name="argumentCount">Number of arguments</param>
    /// <param name="arguments">Function arguments</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void WindowStepCallback(
        IntPtr context,
        int argumentCount,
        IntPtr arguments);

    /// <summary>
    /// Window function inverse callback
    /// </summary>
    /// <param name="context">Function context</param>
    /// <param name="argumentCount">Number of arguments</param>
    /// <param name="arguments">Function arguments</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void WindowInverseCallback(
        IntPtr context,
        int argumentCount,
        IntPtr arguments);

    /// <summary>
    /// Window function value callback
    /// </summary>
    /// <param name="context">Function context</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void WindowValueCallback(
        IntPtr context);

    /// <summary>
    /// Destroy callback for user-defined functions
    /// </summary>
    /// <param name="userData">User data pointer</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void DestroyCallback(
        IntPtr userData);

    /// <summary>
    /// Memory allocation callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="size">Size to allocate</param>
    /// <returns>Pointer to allocated memory, or IntPtr.Zero on failure</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate IntPtr MallocCallback(
        IntPtr userData,
        int size);

    /// <summary>
    /// Memory reallocation callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="ptr">Pointer to reallocate</param>
    /// <param name="size">New size</param>
    /// <returns>Pointer to reallocated memory, or IntPtr.Zero on failure</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate IntPtr ReallocCallback(
        IntPtr userData,
        IntPtr ptr,
        int size);

    /// <summary>
    /// Memory free callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="ptr">Pointer to free</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void FreeCallback(
        IntPtr userData,
        IntPtr ptr);

    /// <summary>
    /// Memory size callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="ptr">Pointer to query</param>
    /// <returns>Size of the memory block</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int SizeCallback(
        IntPtr userData,
        IntPtr ptr);

    /// <summary>
    /// Memory roundup callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="size">Requested size</param>
    /// <returns>Actual allocation size</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int RoundupCallback(
        IntPtr userData,
        int size);

    /// <summary>
    /// Memory initialization callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="ptr">Pointer to initialize</param>
    /// <param name="size">Size to initialize</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void InitCallback(
        IntPtr userData,
        IntPtr ptr,
        int size);

    /// <summary>
    /// Memory shutdown callback
    /// </summary>
    /// <param name="userData">User data pointer</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void ShutdownCallback(
        IntPtr userData);

    /// <summary>
    /// Log callback for sqlite3_config(SQLITE_CONFIG_LOG, ...)
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="errorCode">Error code</param>
    /// <param name="message">Error message</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void LogCallback(
        IntPtr userData,
        int errorCode,
        [MarshalAs(UnmanagedType.LPStr)] string message);

    /// <summary>
    /// WAL callback for sqlite3_wal_hook()
    /// </summary>
    /// <param name="userData">User data pointer</param>
    /// <param name="databaseHandle">Database handle</param>
    /// <param name="databaseName">Database name</param>
    /// <param name=" pageCount">Number of pages in the WAL file</param>
    /// <returns>Value to return to SQLite</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int WalCallback(
        IntPtr userData,
        IntPtr databaseHandle,
        [MarshalAs(UnmanagedType.LPStr)] string databaseName,
        int pageCount);

    /// <summary>
    /// Unlock notify callback for sqlite3_unlock_notify()
    /// </summary>
    /// <param name="arguments">Array of user data pointers</param>
    /// <param name="argumentCount">Number of arguments in the array</param>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void UnlockNotifyCallback(
        IntPtr arguments,
        int argumentCount);

    /// <summary>
    /// Auto extension callback for sqlite3_auto_extension()
    /// </summary>
    /// <param name="databaseHandle">Database handle</param>
    /// <param name="errorMessage">Error message pointer</param>
    /// <param name="apiPointers">SQLite API pointers</param>
    /// <returns>SQLITE_OK on success, error code on failure</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int AutoExtensionCallback(
        IntPtr databaseHandle,
        [MarshalAs(UnmanagedType.LPStr)] string errorMessage,
        IntPtr apiPointers);
}

/// <summary>
/// User data management utilities for SQLite callbacks
/// </summary>
internal static class UserDataManager
{
    /// <summary>
    /// Stores managed object reference with GCHandle for passing to native code
    /// </summary>
    /// <param name="userData">Managed object to store</param>
    /// <returns>Pointer to the managed object</returns>
    public static IntPtr StoreUserData(object userData)
    {
        if (userData == null)
        {
            return IntPtr.Zero;
        }

        var handle = GCHandle.Alloc(userData, GCHandleType.Normal);
        return GCHandle.ToIntPtr(handle);
    }

    /// <summary>
    /// Retrieves managed object reference from native pointer
    /// </summary>
    /// <param name="userDataPtr">Pointer from native code</param>
    /// <returns>Managed object reference, or null if pointer is zero</returns>
    public static object? RetrieveUserData(IntPtr userDataPtr)
    {
        if (userDataPtr == IntPtr.Zero)
        {
            return null;
        }

        var handle = GCHandle.FromIntPtr(userDataPtr);
        return handle.Target;
    }

    /// <summary>
    /// Retrieves managed object reference of specific type from native pointer
    /// </summary>
    /// <typeparam name="T">Type of the object to retrieve</typeparam>
    /// <param name="userDataPtr">Pointer from native code</param>
    /// <returns>Managed object reference of type T, or default if pointer is zero or type mismatch</returns>
    public static T? RetrieveUserData<T>(IntPtr userDataPtr) where T : class
    {
        return RetrieveUserData(userDataPtr) as T;
    }

    /// <summary>
    /// Frees managed object reference stored for native code
    /// </summary>
    /// <param name="userDataPtr">Pointer from native code</param>
    public static void FreeUserData(IntPtr userDataPtr)
    {
        if (userDataPtr == IntPtr.Zero)
        {
            return;
        }

        var handle = GCHandle.FromIntPtr(userDataPtr);
        if (handle.IsAllocated)
        {
            handle.Free();
        }
    }

    /// <summary>
    /// RAII wrapper for managed user data passed to native callbacks
    /// </summary>
    public readonly struct UserDataHandle : IDisposable
    {
        private readonly IntPtr _ptr;

        public UserDataHandle(object userData)
        {
            _ptr = StoreUserData(userData);
        }

        public IntPtr Pointer => _ptr;

        public T? GetUserData<T>() where T : class
        {
            return RetrieveUserData<T>(_ptr);
        }

        public void Dispose()
        {
            FreeUserData(_ptr);
        }
    }
}