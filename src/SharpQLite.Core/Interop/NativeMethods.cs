using System;
using System.Runtime.InteropServices;
using SharpQLite.Core.Native;

namespace SharpQLite.Core.Interop;

/// <summary>
/// P/Invoke declarations for SQLite native functions
/// </summary>
public static class NativeMethods
{
    private const string SqliteLibrary = "sqlite3";

    #region Database Connection Methods

    /// <summary>
    /// Opens a SQLite database connection
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern SafeSqlite3 sqlite3_open_v2(string filename, int flags, string? vfs = null);

    /// <summary>
    /// Closes a SQLite database connection
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_close(SafeSqlite3 db);

    /// <summary>
    /// Executes a SQL statement
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern int sqlite3_exec(SafeSqlite3 db, string sql, IntPtr callback, IntPtr arg, out IntPtr errmsg);

    /// <summary>
    /// Executes a SQL statement (simplified overload)
    /// </summary>
    public static int sqlite3_exec(SafeSqlite3 db, string sql)
    {
        IntPtr errmsg;
        return sqlite3_exec(db, sql, IntPtr.Zero, IntPtr.Zero, out errmsg);
    }

    /// <summary>
    /// Executes a SQL statement with error handling
    /// </summary>
    public static int sqlite3_exec(SafeSqlite3 db, string sql, out IntPtr errmsg)
    {
        return sqlite3_exec(db, sql, IntPtr.Zero, IntPtr.Zero, out errmsg);
    }

    /// <summary>
    /// Returns the error message for the most recent sqlite3_* API call
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern string sqlite3_errmsg(SafeSqlite3 db);

    #endregion

    #region Statement Methods

    /// <summary>
    /// Prepares a SQL statement
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern SafeSqlite3Stmt sqlite3_prepare_v2(SafeSqlite3 db, string sql, int nbytes, out IntPtr tail);

    /// <summary>
    /// Prepares a SQL statement (simplified overload)
    /// </summary>
    public static SafeSqlite3Stmt sqlite3_prepare_v2(SafeSqlite3 db, string sql)
    {
        IntPtr tail;
        return sqlite3_prepare_v2(db, sql, -1, out tail);
    }

    /// <summary>
    /// Prepares a SQL statement with null termination
    /// </summary>
    public static SafeSqlite3Stmt sqlite3_prepare_v2(SafeSqlite3 db, string sql, out IntPtr tail)
    {
        return sqlite3_prepare_v2(db, sql, -1, out tail);
    }

    /// <summary>
    /// Finalizes a prepared statement
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_finalize(SafeSqlite3Stmt stmt);

    /// <summary>
    /// Steps to the next row of a result set
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_step(SafeSqlite3Stmt stmt);

    /// <summary>
    /// Returns the number of columns in the result set
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_count(SafeSqlite3Stmt stmt);

    /// <summary>
    /// Returns the name of a column
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern string sqlite3_column_name(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the declared type of a column
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern string sqlite3_column_decltype(SafeSqlite3Stmt stmt, int col);

    #endregion

    #region Value Access Methods

    /// <summary>
    /// Returns the value as a string
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern string sqlite3_column_text(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the value as an integer
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_int(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the value as a 64-bit integer
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_column_int64(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the value as a double
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern double sqlite3_column_double(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the value as a byte array
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_blob(SafeSqlite3Stmt stmt, int col);

    /// <summary>
    /// Returns the number of bytes in a blob or string value
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_bytes(SafeSqlite3Stmt stmt, int col);

    #endregion

    #region Parameter Binding Methods

    /// <summary>
    /// Binds a parameter as an integer
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int(SafeSqlite3Stmt stmt, int param, int value);

    /// <summary>
    /// Binds a parameter as a 64-bit integer
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int64(SafeSqlite3Stmt stmt, int param, long value);

    /// <summary>
    /// Binds a parameter as a double
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_double(SafeSqlite3Stmt stmt, int param, double value);

    /// <summary>
    /// Binds a parameter as text
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern int sqlite3_bind_text(SafeSqlite3Stmt stmt, int param, string value, int n = -1, IntPtr destructor = default);

    /// <summary>
    /// Binds a parameter as a blob
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_blob(SafeSqlite3Stmt stmt, int param, byte[] value, int n, IntPtr destructor = default);

    /// <summary>
    /// Binds a NULL value to a parameter
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_null(SafeSqlite3Stmt stmt, int param);

    #endregion

    #region Utility Methods

    /// <summary>
    /// Returns the number of changes made by the most recent INSERT, UPDATE, or DELETE statement
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_changes(SafeSqlite3 db);

    /// <summary>
    /// Returns the rowid of the most recent INSERT
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_last_insert_rowid(SafeSqlite3 db);

    /// <summary>
    /// Enables or disables foreign key constraints
    /// </summary>
    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_enable_load_extension(SafeSqlite3 db, int onoff);

    #endregion
}