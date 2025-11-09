using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpQLite.Native;

/// <summary>
/// P/Invoke declarations for SQLite C API functions
/// Maintains binary compatibility with the original SQLite library
/// </summary>
internal static class SqliteApi
{
    private const string SQLITE_DLL = "sqlite3";

    // Core Database Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_open", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open([MarshalAs(UnmanagedType.LPStr)] string filename, out IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_open16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string filename, out IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_open_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open_v2(
        [MarshalAs(UnmanagedType.LPStr)] string filename,
        out IntPtr db,
        int flags,
        [MarshalAs(UnmanagedType.LPStr)] string? vfs);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_close", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_close(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_close_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_close_v2(IntPtr db);

    // Statement Preparation Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare(
        IntPtr db,
        [MarshalAs(UnmanagedType.LPStr)] string sql,
        int nbytes,
        out IntPtr stmt,
        out IntPtr tail);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare_v2(
        IntPtr db,
        IntPtr sql,
        int nbytes,
        out IntPtr stmt,
        out IntPtr tail);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare_v3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare_v3(
        IntPtr db,
        IntPtr sql,
        int nbytes,
        uint prepFlags,
        out IntPtr stmt,
        out IntPtr tail);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare16(
        IntPtr db,
        [MarshalAs(UnmanagedType.LPWStr)] string sql,
        int nbytes,
        out IntPtr stmt,
        out IntPtr tail);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare16_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare16_v2(
        IntPtr db,
        IntPtr sql,
        int nbytes,
        out IntPtr stmt,
        out IntPtr tail);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare16_v3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare16_v3(
        IntPtr db,
        IntPtr sql,
        int nbytes,
        uint prepFlags,
        out IntPtr stmt,
        out IntPtr tail);

    // Statement Execution Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_step", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_step(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_reset", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_reset(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_finalize", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_finalize(IntPtr stmt);

    // Parameter Binding Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_blob", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_blob(
        IntPtr stmt,
        int index,
        IntPtr value,
        int n,
        IntPtr destroy);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_blob64", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_blob64(
        IntPtr stmt,
        int index,
        IntPtr value,
        ulong n,
        IntPtr destroy);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_double", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_int", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int(IntPtr stmt, int index, int value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_int64", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_null", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_null(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_text", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_text(
        IntPtr stmt,
        int index,
        IntPtr value,
        int n,
        IntPtr destroy);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_text16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_text16(
        IntPtr stmt,
        int index,
        IntPtr value,
        int n,
        IntPtr destroy);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_text64", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_text64(
        IntPtr stmt,
        int index,
        IntPtr value,
        ulong n,
        IntPtr destroy,
        byte encoding);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_zeroblob", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_zeroblob(IntPtr stmt, int index, int n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_zeroblob64", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_zeroblob64(IntPtr stmt, int index, ulong n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_parameter_count", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_parameter_count(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_parameter_name", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_bind_parameter_name(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_parameter_index", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_parameter_index(
        IntPtr stmt,
        [MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_parameter_index", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_parameter_index(
        IntPtr stmt,
        IntPtr name);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_clear_bindings", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_clear_bindings(IntPtr stmt);

    // Backup API Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_backup_init", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_backup_init(IntPtr destDb, string destName, IntPtr sourceDb, string sourceName);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_backup_step", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_backup_step(IntPtr backup, int nPage);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_backup_finish", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_backup_finish(IntPtr backup);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_backup_remaining", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_backup_remaining(IntPtr backup);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_backup_pagecount", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_backup_pagecount(IntPtr backup);

    // Incremental Blob I/O
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_open", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_open(
        IntPtr db,
        string dbName,
        string tableName,
        string columnName,
        long rowId,
        int flags,
        out IntPtr blob);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_read", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_read(IntPtr blob, IntPtr buffer, int n, int offset);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_write", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_write(IntPtr blob, IntPtr buffer, int n, int offset);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_bytes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_bytes(IntPtr blob);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_close", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_close(IntPtr blob);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_blob_reopen", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_blob_reopen(IntPtr blob, long rowId);

    // Column Value Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_count", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_count(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_name", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_name(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_name16", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_name16(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_decltype", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_decltype(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_decltype16", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_decltype16(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_blob", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_blob(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_bytes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_bytes(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_bytes16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_bytes16(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_double", CallingConvention = CallingConvention.Cdecl)]
    public static extern double sqlite3_column_double(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_int", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_int(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_int64", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_column_int64(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_text", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_text(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_text16", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_text16(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_type", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_type(IntPtr stmt, int index);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_value", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_value(IntPtr stmt, int index);

    // Result Value Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_blob", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_value_blob(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_bytes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_value_bytes(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_bytes16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_value_bytes16(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_double", CallingConvention = CallingConvention.Cdecl)]
    public static extern double sqlite3_value_double(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_int", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_value_int(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_int64", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_value_int64(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_text", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_value_text(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_text16", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_value_text16(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_type", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_value_type(IntPtr value);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_numeric_type", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_value_numeric_type(IntPtr value);

    // Aggregate Function Context
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_aggregate_context", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_aggregate_context(IntPtr context, int nBytes);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_aggregate_count", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_aggregate_count(IntPtr context);

    // Error and Warning Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_errcode", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_errcode(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_extended_errcode", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_extended_errcode(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_errmsg", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_errmsg(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_errmsg16", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_errmsg16(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_errstr", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_errstr(int errCode);

    // Database Information Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_changes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_changes(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_total_changes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_total_changes(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_last_insert_rowid", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_last_insert_rowid(IntPtr db);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_set_last_insert_rowid", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_set_last_insert_rowid(IntPtr db, long rowid);

    // Transaction Control
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_exec", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_exec(
        IntPtr db,
        IntPtr sql,
        IntPtr callback,
        IntPtr callbackArg,
        out IntPtr errmsg);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_complete", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_complete(IntPtr sql);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_complete16", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_complete16(IntPtr sql);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_busy_handler", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_busy_handler(IntPtr db, IntPtr handler, IntPtr arg);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_busy_timeout", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_busy_timeout(IntPtr db, int ms);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_get_table", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_get_table(
        IntPtr db,
        [MarshalAs(UnmanagedType.LPStr)] string sql,
        out IntPtr resultp,
        out int nrow,
        out int ncolumn,
        out IntPtr errmsg);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_free_table", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_free_table(IntPtr result);

    // Convenience Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_libversion", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_libversion();

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_libversion_number", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_libversion_number();

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_sourceid", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_sourceid();

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_threadsafe", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_threadsafe();

    // Memory Allocation Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_free", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_free(IntPtr ptr);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_malloc", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_malloc(int n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_realloc", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_realloc(IntPtr ptr, int n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_malloc64", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_malloc64(ulong n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_realloc64", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_realloc64(IntPtr ptr, ulong n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_msize", CallingConvention = CallingConvention.Cdecl)]
    public static extern ulong sqlite3_msize(IntPtr ptr);

    // Utility Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_randomness", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_randomness(int n, IntPtr buf);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_sleep", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_sleep(int ms);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_snprintf", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_snprintf(int n, IntPtr buf, [MarshalAs(UnmanagedType.LPStr)] string format, __arglist);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_vsnprintf", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_vsnprintf(int n, IntPtr buf, [MarshalAs(UnmanagedType.LPStr)] string format, IntPtr ap);

    // Extended Result Codes
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_extended_result_codes", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_extended_result_codes(IntPtr db, int onoff);

    // Database Configuration
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_db_config", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_db_config(IntPtr db, int op, int v);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_db_config", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_db_config(IntPtr db, int op, int v, out int result);

    // Database Limits
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_limit", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_limit(IntPtr db, int id, int newVal);

    // Status Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_status", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_status(int op, out int current, out int highwater, int resetFlag);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_status64", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_status64(int op, out long current, out long highwater, int resetFlag);

    // Database Status
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_db_status", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_db_status(IntPtr db, int op, out int current, out int highwater, int resetFlag);

    // Statement Status
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_stmt_status", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_stmt_status(IntPtr stmt, int op, int resetFlag);

    // Memory Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_memory_used", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_memory_used();

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_memory_highwater", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_memory_highwater(int resetFlag);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_release_memory", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_release_memory(int n);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_soft_heap_limit64", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_soft_heap_limit64(long limit);

    // Mutex Functions
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_mutex_enter", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_mutex_enter(IntPtr mutex);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_mutex_leave", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_mutex_leave(IntPtr mutex);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_mutex_alloc", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_mutex_alloc(int type);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_mutex_free", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_mutex_free(IntPtr mutex);

    // Statement Information
    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_sql", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_sql(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_expanded_sql", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_expanded_sql(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_stmt_busy", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_stmt_busy(IntPtr stmt);

    [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_stmt_readonly", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_stmt_readonly(IntPtr stmt);
}