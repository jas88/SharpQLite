namespace SharpQLite.Core.Exceptions;

/// <summary>
/// Base exception for all SharpQLite-related errors.
/// </summary>
public class SharpQLiteException : Exception
{
    /// <summary>
    /// Gets the SQLite result code associated with this exception.
    /// </summary>
    public int ResultCode { get; }

    /// <summary>
    /// Gets the extended SQLite result code associated with this exception.
    /// </summary>
    public int ExtendedResultCode { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteException"/> class.
    /// </summary>
    public SharpQLiteException() : base("An error occurred in SharpQLite.")
    {
        ResultCode = -1;
        ExtendedResultCode = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public SharpQLiteException(string message) : base(message)
    {
        ResultCode = -1;
        ExtendedResultCode = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteException"/> class with a specified error message and SQLite result code.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="resultCode">The SQLite result code.</param>
    /// <param name="extendedResultCode">The SQLite extended result code.</param>
    public SharpQLiteException(string message, int resultCode, int extendedResultCode = -1) : base(message)
    {
        ResultCode = resultCode;
        ExtendedResultCode = extendedResultCode;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteException"/> class with a specified error message and a reference to the inner exception that is the cause of this exception.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that is the cause of the current exception.</param>
    public SharpQLiteException(string message, Exception innerException) : base(message, innerException)
    {
        ResultCode = -1;
        ExtendedResultCode = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteException"/> class with serialized data.
    /// </summary>
    /// <param name="info">The object that holds the serialized object data.</param>
    /// <param name="context">The contextual information about the source or destination.</param>
    protected SharpQLiteException(System.Runtime.Serialization.SerializationInfo info, System.Runtime.Serialization.StreamingContext context) : base(info, context)
    {
        ResultCode = info.GetInt32(nameof(ResultCode));
        ExtendedResultCode = info.GetInt32(nameof(ExtendedResultCode));
    }

    /// <summary>
    /// Gets a user-friendly error message based on the SQLite result code.
    /// </summary>
    public virtual string GetSQLiteErrorMessage()
    {
        return ResultCode switch
        {
            1 => "SQL error or missing database",
            2 => "Internal logic error in SQLite",
            3 => "Access permission denied",
            4 => "Callback routine requested an abort",
            5 => "The database file is locked",
            6 => "A table in the database is locked",
            7 => "A malloc() failed",
            8 => "Attempt to write a readonly database",
            9 => "Operation terminated by sqlite3_interrupt()",
            10 => "Disk I/O error occurred",
            11 => "The database disk image is malformed",
            12 => "Table or record not found",
            13 => "Insertion failed because database is full",
            14 => "Unable to open the database file",
            15 => "Database lock protocol error",
            16 => "Database is empty",
            17 => "The database schema changed",
            18 => "Too much data for one row of a table",
            19 => "Abort due to constraint violation",
            20 => "Data type mismatch",
            21 => "Library used incorrectly",
            22 => "Uses OS features not supported on host",
            23 => "Authorization denied",
            24 => "Auxiliary database format error",
            25 => "Parameter bind out of range",
            26 => "File opened that is not a database file",
            27 => "Notifications from sqlite3_log()",
            28 => "Warnings from sqlite3_log()",
            100 => "sqlite3_step() has another row ready",
            101 => "sqlite3_step() has finished executing",
            _ => "Unknown SQLite error"
        };
    }
}

/// <summary>
/// Exception thrown when a database operation fails.
/// </summary>
public class SharpQLiteDatabaseException : SharpQLiteException
{
    /// <summary>
    /// Gets the database file path associated with this exception, if available.
    /// </summary>
    public string? DatabasePath { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteDatabaseException"/> class.
    /// </summary>
    public SharpQLiteDatabaseException() : base("Database operation failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteDatabaseException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public SharpQLiteDatabaseException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteDatabaseException"/> class with a specified error message and database path.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="databasePath">The database file path.</param>
    public SharpQLiteDatabaseException(string message, string databasePath) : base(message)
    {
        DatabasePath = databasePath;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteDatabaseException"/> class with a specified error message, SQLite result codes, and database path.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="resultCode">The SQLite result code.</param>
    /// <param name="extendedResultCode">The SQLite extended result code.</param>
    /// <param name="databasePath">The database file path.</param>
    public SharpQLiteDatabaseException(string message, int resultCode, int extendedResultCode, string databasePath)
        : base(message, resultCode, extendedResultCode)
    {
        DatabasePath = databasePath;
    }
}

/// <summary>
/// Exception thrown when a query operation fails.
/// </summary>
public class SharpQLiteQueryException : SharpQLiteException
{
    /// <summary>
    /// Gets the SQL query that caused the exception, if available.
    /// </summary>
    public string? Query { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteQueryException"/> class.
    /// </summary>
    public SharpQLiteQueryException() : base("Query operation failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteQueryException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public SharpQLiteQueryException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteQueryException"/> class with a specified error message and query.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="query">The SQL query that caused the error.</param>
    public SharpQLiteQueryException(string message, string query) : base(message)
    {
        Query = query;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SharpQLiteQueryException"/> class with a specified error message, SQLite result codes, and query.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="resultCode">The SQLite result code.</param>
    /// <param name="extendedResultCode">The SQLite extended result code.</param>
    /// <param name="query">The SQL query that caused the error.</param>
    public SharpQLiteQueryException(string message, int resultCode, int extendedResultCode, string query)
        : base(message, resultCode, extendedResultCode)
    {
        Query = query;
    }
}