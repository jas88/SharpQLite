using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Represents a SQLite result code with success/error states and additional context.
    /// Provides a type-safe, Memory/Span-first approach to SQLite result handling.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Result : IEquatable<Result>, IComparable<Result>
    {
        // SQLite result code constants
        public const int SQLITE_OK = 0;           /* Successful result */
        public const int SQLITE_ROW = 100;        /* sqlite3_step() has another row ready */
        public const int SQLITE_DONE = 101;       /* sqlite3_step() has finished executing */

        // Error codes
        public const int SQLITE_ERROR = 1;        /* Generic error */
        public const int SQLITE_INTERNAL = 2;     /* Internal logic error in SQLite */
        public const int SQLITE_PERM = 3;         /* Access permission denied */
        public const int SQLITE_ABORT = 4;        /* Callback routine requested an abort */
        public const int SQLITE_BUSY = 5;         /* The database file is locked */
        public const int SQLITE_LOCKED = 6;       /* A table in the database is locked */
        public const int SQLITE_NOMEM = 7;        /* A malloc() failed */
        public const int SQLITE_READONLY = 8;     /* Attempt to write a readonly database */
        public const int SQLITE_INTERRUPT = 9;    /* Operation terminated by sqlite3_interrupt() */
        public const int SQLITE_IOERR = 10;       /* Some kind of disk I/O error occurred */
        public const int SQLITE_CORRUPT = 11;     /* The database disk image is malformed */
        public const int SQLITE_NOTFOUND = 12;    /* Unknown opcode in sqlite3_file_control() */
        public const int SQLITE_FULL = 13;        /* Insertion failed because database is full */
        public const int SQLITE_CANTOPEN = 14;    /* Unable to open the database file */
        public const int SQLITE_PROTOCOL = 15;    /* Database lock protocol error */
        public const int SQLITE_EMPTY = 16;       /* Internal use only */
        public const int SQLITE_SCHEMA = 17;      /* The database schema changed */
        public const int SQLITE_TOOBIG = 18;      /* String or BLOB exceeds size limit */
        public const int SQLITE_CONSTRAINT = 19;  /* Abort due to constraint violation */
        public const int SQLITE_MISMATCH = 20;    /* Data type mismatch */
        public const int SQLITE_MISUSE = 21;      /* Library used incorrectly */
        public const int SQLITE_NOLFS = 22;       /* Uses OS features not supported on host */
        public const int SQLITE_AUTH = 23;        /* Authorization denied */
        public const int SQLITE_FORMAT = 24;      /* Not used */
        public const int SQLITE_RANGE = 25;       /* 2nd parameter to sqlite3_bind out of range */
        public const int SQLITE_NOTADB = 26;      /* File opened that is not a database file */
        public const int SQLITE_NOTICE = 27;      /* Notifications from sqlite3_log() */
        public const int SQLITE_WARNING = 28;     /* Warnings from sqlite3_log() */

        private readonly int _code;

        /// <summary>
        /// Gets the underlying SQLite result code
        /// </summary>
        public int Code => _code;

        /// <summary>
        /// Gets whether this result indicates success
        /// </summary>
        public bool IsSuccess => _code == SQLITE_OK || _code == SQLITE_ROW || _code == SQLITE_DONE;

        /// <summary>
        /// Gets whether this result indicates an error
        /// </summary>
        public bool IsError => !IsSuccess;

        /// <summary>
        /// Gets whether this result indicates that a row is ready
        /// </summary>
        public bool IsRow => _code == SQLITE_ROW;

        /// <summary>
        /// Gets whether this result indicates that execution is done
        /// </summary>
        public bool IsDone => _code == SQLITE_DONE;

        /// <summary>
        /// Gets whether this result indicates the operation was OK
        /// </summary>
        public bool IsOk => _code == SQLITE_OK;

        /// <summary>
        /// Gets a human-readable description of this result
        /// </summary>
        public string Description => GetResultCodeDescription(_code);

        // Pre-defined common result instances for performance
        public static readonly Result OK = new Result(SQLITE_OK);
        public static readonly Result Row = new Result(SQLITE_ROW);
        public static readonly Result Done = new Result(SQLITE_DONE);
        public static readonly Result Error = new Result(SQLITE_ERROR);
        public static readonly Result Busy = new Result(SQLITE_BUSY);
        public static readonly Result Constraint = new Result(SQLITE_CONSTRAINT);
        public static readonly Result NotFound = new Result(SQLITE_NOTFOUND);
        public static readonly Result ReadOnly = new Result(SQLITE_READONLY);
        public static readonly Result Corrupt = new Result(SQLITE_CORRUPT);
        public static readonly Result Interrupt = new Result(SQLITE_INTERRUPT);
        public static readonly Result Locked = new Result(SQLITE_LOCKED);
        public static readonly Result NoMem = new Result(SQLITE_NOMEM);
        public static readonly Result CantOpen = new Result(SQLITE_CANTOPEN);
        public static readonly Result Schema = new Result(SQLITE_SCHEMA);
        public static readonly Result TooBig = new Result(SQLITE_TOOBIG);
        public static readonly Result Mismatch = new Result(SQLITE_MISMATCH);
        public static readonly Result Misuse = new Result(SQLITE_MISUSE);
        public static readonly Result Abort = new Result(SQLITE_ABORT);
        public static readonly Result IoErr = new Result(SQLITE_IOERR);
        public static readonly Result Auth = new Result(SQLITE_AUTH);
        public static readonly Result Range = new Result(SQLITE_RANGE);
        public static readonly Result NotADb = new Result(SQLITE_NOTADB);

        /// <summary>
        /// Initializes a new Result with the specified SQLite result code
        /// </summary>
        /// <param name="resultCode">The SQLite result code</param>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public Result(int resultCode)
        {
            _code = resultCode;
        }

        /// <summary>
        /// Creates a success result (SQLITE_OK)
        /// </summary>
        /// <returns>A success result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result Success() => OK;

        /// <summary>
        /// Creates a row result (SQLITE_ROW)
        /// </summary>
        /// <returns>A row result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result RowReady() => Row;

        /// <summary>
        /// Creates a done result (SQLITE_DONE)
        /// </summary>
        /// <returns>A done result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result ExecutionDone() => Done;

        /// <summary>
        /// Creates an error result with the specified error code
        /// </summary>
        /// <param name="errorCode">The SQLite error code</param>
        /// <returns>An error result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result Failure(int errorCode) => new Result(errorCode);

        /// <summary>
        /// Creates a constraint violation result
        /// </summary>
        /// <returns>A constraint violation result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result ConstraintViolation() => Constraint;

        /// <summary>
        /// Creates a database busy result
        /// </summary>
        /// <returns>A database busy result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result DatabaseBusy() => Busy;

        /// <summary>
        /// Creates a not found result
        /// </summary>
        /// <returns>A not found result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result NotFoundResult() => NotFound;

        /// <summary>
        /// Creates a read-only database result
        /// </summary>
        /// <returns>A read-only database result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result DatabaseReadOnly() => ReadOnly;

        /// <summary>
        /// Creates a corrupted database result
        /// </summary>
        /// <returns>A corrupted database result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result DatabaseCorrupt() => Corrupt;

        /// <summary>
        /// Creates an interrupt result
        /// </summary>
        /// <returns>An interrupt result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result OperationInterrupted() => Interrupt;

        /// <summary>
        /// Creates a locked result
        /// </summary>
        /// <returns>A locked result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result DatabaseLocked() => Locked;

        /// <summary>
        /// Creates a memory allocation failure result
        /// </summary>
        /// <returns>A memory allocation failure result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result OutOfMemory() => NoMem;

        /// <summary>
        /// Creates a cannot open database result
        /// </summary>
        /// <returns>A cannot open database result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result CannotOpen() => CantOpen;

        /// <summary>
        /// Creates a schema changed result
        /// </summary>
        /// <returns>A schema changed result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result SchemaChanged() => Schema;

        /// <summary>
        /// Creates a too big result
        /// </summary>
        /// <returns>A too big result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result TooBigResult() => TooBig;

        /// <summary>
        /// Creates a data type mismatch result
        /// </summary>
        /// <returns>A data type mismatch result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result DataTypeMismatch() => Mismatch;

        /// <summary>
        /// Creates a misuse result
        /// </summary>
        /// <returns>A misuse result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result LibraryMisuse() => Misuse;

        /// <summary>
        /// Creates an abort result
        /// </summary>
        /// <returns>An abort result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result OperationAborted() => Abort;

        /// <summary>
        /// Creates an I/O error result
        /// </summary>
        /// <returns>An I/O error result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result IoError() => IoErr;

        /// <summary>
        /// Creates an authorization denied result
        /// </summary>
        /// <returns>An authorization denied result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result AuthorizationDenied() => Auth;

        /// <summary>
        /// Creates a parameter out of range result
        /// </summary>
        /// <returns>A parameter out of range result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result ParameterOutOfRange() => Range;

        /// <summary>
        /// Creates a not a database file result
        /// </summary>
        /// <returns>A not a database file result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result NotADatabaseFile() => NotADb;

        /// <summary>
        /// Creates a custom error result with an extended error code
        /// </summary>
        /// <param name="baseError">The base error code</param>
        /// <param name="extendedCode">The extended error code (0-255)</param>
        /// <returns>A custom error result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result CustomError(int baseError, int extendedCode)
        {
            return new Result(baseError | (extendedCode << 8));
        }

        /// <summary>
        /// Creates a constraint violation with specific constraint type
        /// </summary>
        /// <param name="constraintType">The specific constraint type</param>
        /// <returns>A constraint violation result with specific type</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result ConstraintViolation(int constraintType)
        {
            return new Result(SQLITE_CONSTRAINT | (constraintType << 8));
        }

        /// <summary>
        /// Creates an I/O error with specific I/O error type
        /// </summary>
        /// <param name="ioErrorType">The specific I/O error type</param>
        /// <returns>An I/O error result with specific type</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result IoError(int ioErrorType)
        {
            return new Result(SQLITE_IOERR | (ioErrorType << 8));
        }

        /// <summary>
        /// Implicit conversion from int to Result
        /// </summary>
        /// <param name="resultCode">The SQLite result code</param>
        /// <returns>A Result instance</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static implicit operator Result(int resultCode) => new Result(resultCode);

        /// <summary>
        /// Implicit conversion from Result to int
        /// </summary>
        /// <param name="result">The Result instance</param>
        /// <returns>The underlying SQLite result code</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static implicit operator int(Result result) => result._code;

        /// <summary>
        /// Checks if two Result instances are equal
        /// </summary>
        /// <param name="left">The first Result</param>
        /// <param name="right">The second Result</param>
        /// <returns>True if the results are equal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(Result left, Result right) => left._code == right._code;

        /// <summary>
        /// Checks if two Result instances are not equal
        /// </summary>
        /// <param name="left">The first Result</param>
        /// <param name="right">The second Result</param>
        /// <returns>True if the results are not equal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(Result left, Result right) => left._code != right._code;

        /// <summary>
        /// Checks if this Result is equal to another Result
        /// </summary>
        /// <param name="other">The other Result</param>
        /// <returns>True if the results are equal</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public bool Equals(Result other) => _code == other._code;

        /// <summary>
        /// Checks if this Result is equal to an object
        /// </summary>
        /// <param name="obj">The object to compare with</param>
        /// <returns>True if the objects are equal</returns>
        public override bool Equals(object? obj) => obj is Result other && Equals(other);

        /// <summary>
        /// Gets the hash code for this Result
        /// </summary>
        /// <returns>The hash code</returns>
        public override int GetHashCode() => _code.GetHashCode();

        /// <summary>
        /// Compares this Result to another Result
        /// </summary>
        /// <param name="other">The other Result</param>
        /// <returns>A comparison result</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public int CompareTo(Result other) => _code.CompareTo(other._code);

        /// <summary>
        /// Returns a string representation of this Result
        /// </summary>
        /// <returns>A string containing the result code and description</returns>
        public override string ToString()
        {
            return $"{_code}: {Description}";
        }

        /// <summary>
        /// Returns a short string representation of this Result
        /// </summary>
        /// <returns>A short string representation</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public string ToShortString()
        {
            return _code switch
            {
                SQLITE_OK => "OK",
                SQLITE_ROW => "ROW",
                SQLITE_DONE => "DONE",
                SQLITE_ERROR => "ERROR",
                SQLITE_BUSY => "BUSY",
                SQLITE_CONSTRAINT => "CONSTRAINT",
                SQLITE_NOTFOUND => "NOTFOUND",
                SQLITE_READONLY => "READONLY",
                SQLITE_CORRUPT => "CORRUPT",
                SQLITE_INTERRUPT => "INTERRUPT",
                SQLITE_LOCKED => "LOCKED",
                SQLITE_NOMEM => "NOMEM",
                SQLITE_CANTOPEN => "CANTOPEN",
                SQLITE_SCHEMA => "SCHEMA",
                SQLITE_TOOBIG => "TOOBIG",
                SQLITE_MISMATCH => "MISMATCH",
                SQLITE_MISUSE => "MISUSE",
                SQLITE_ABORT => "ABORT",
                SQLITE_IOERR => "IOERR",
                SQLITE_AUTH => "AUTH",
                SQLITE_RANGE => "RANGE",
                SQLITE_NOTADB => "NOTADB",
                _ => $"CODE({_code})"
            };
        }

        /// <summary>
        /// Gets the base error code (without extended information)
        /// </summary>
        /// <returns>The base error code</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public int GetBaseCode()
        {
            return _code & 0xFF;
        }

        /// <summary>
        /// Gets the extended error code (if present)
        /// </summary>
        /// <returns>The extended error code, or 0 if no extended information</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public int GetExtendedCode()
        {
            return (_code >> 8) & 0xFF;
        }

        /// <summary>
        /// Checks if this result has extended error information
        /// </summary>
        /// <returns>True if extended error information is present</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public bool HasExtendedCode()
        {
            return (_code & 0xFFFFFF00) != 0;
        }

        /// <summary>
        /// Creates a new Result with the same base code but different extended code
        /// </summary>
        /// <param name="extendedCode">The new extended code</param>
        /// <returns>A new Result with the specified extended code</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public Result WithExtendedCode(int extendedCode)
        {
            return new Result(GetBaseCode() | (extendedCode << 8));
        }

        /// <summary>
        /// Gets the category of this result (Success, Row, Done, or Error)
        /// </summary>
        /// <returns>The result category</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public ResultCategory GetCategory()
        {
            return _code switch
            {
                SQLITE_OK => ResultCategory.Success,
                SQLITE_ROW => ResultCategory.Row,
                SQLITE_DONE => ResultCategory.Done,
                _ => ResultCategory.Error
            };
        }

        /// <summary>
        /// Gets a human-readable description for a SQLite result code
        /// </summary>
        /// <param name="resultCode">The SQLite result code</param>
        /// <returns>A description string</returns>
        private static string GetResultCodeDescription(int resultCode)
        {
            return resultCode switch
            {
                SQLITE_OK => "Successful result",
                SQLITE_ROW => "Another row is ready",
                SQLITE_DONE => "Execution finished",
                SQLITE_ERROR => "Generic error",
                SQLITE_INTERNAL => "Internal logic error",
                SQLITE_PERM => "Access permission denied",
                SQLITE_ABORT => "Callback routine requested an abort",
                SQLITE_BUSY => "Database file is locked",
                SQLITE_LOCKED => "Table in database is locked",
                SQLITE_NOMEM => "Memory allocation failed",
                SQLITE_READONLY => "Attempt to write a readonly database",
                SQLITE_INTERRUPT => "Operation terminated by sqlite3_interrupt()",
                SQLITE_IOERR => "Disk I/O error occurred",
                SQLITE_CORRUPT => "Database disk image is malformed",
                SQLITE_NOTFOUND => "Unknown opcode in sqlite3_file_control()",
                SQLITE_FULL => "Insertion failed because database is full",
                SQLITE_CANTOPEN => "Unable to open the database file",
                SQLITE_PROTOCOL => "Database lock protocol error",
                SQLITE_EMPTY => "Internal use only",
                SQLITE_SCHEMA => "Database schema changed",
                SQLITE_TOOBIG => "String or BLOB exceeds size limit",
                SQLITE_CONSTRAINT => "Abort due to constraint violation",
                SQLITE_MISMATCH => "Data type mismatch",
                SQLITE_MISUSE => "Library used incorrectly",
                SQLITE_NOLFS => "OS features not supported on host",
                SQLITE_AUTH => "Authorization denied",
                SQLITE_FORMAT => "Not used",
                SQLITE_RANGE => "Parameter to sqlite3_bind out of range",
                SQLITE_NOTADB => "File opened is not a database file",
                SQLITE_NOTICE => "Notifications from sqlite3_log()",
                SQLITE_WARNING => "Warnings from sqlite3_log()",
                _ => $"Unknown result code: {resultCode}"
            };
        }
    }

    /// <summary>
    /// Categories of SQLite results
    /// </summary>
    public enum ResultCategory
    {
        /// <summary>
        /// The operation completed successfully (SQLITE_OK)
        /// </summary>
        Success,

        /// <summary>
        /// A row is ready (SQLITE_ROW)
        /// </summary>
        Row,

        /// <summary>
        /// Execution is done (SQLITE_DONE)
        /// </summary>
        Done,

        /// <summary>
        /// An error occurred
        /// </summary>
        Error
    }

    /// <summary>
    /// Extension methods for Result type
    /// </summary>
    public static class ResultExtensions
    {
        /// <summary>
        /// Throws an exception if the result indicates an error
        /// </summary>
        /// <param name="result">The result to check</param>
        /// <exception cref="InvalidOperationException">Thrown if the result indicates an error</exception>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static void ThrowIfError(this Result result)
        {
            if (result.IsError)
            {
                throw new InvalidOperationException($"SQLite operation failed: {result}");
            }
        }

        /// <summary>
        /// Throws an exception if the result is not successful
        /// </summary>
        /// <param name="result">The result to check</param>
        /// <exception cref="InvalidOperationException">Thrown if the result is not successful</exception>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static void ThrowIfNotSuccess(this Result result)
        {
            if (!result.IsSuccess)
            {
                throw new InvalidOperationException($"SQLite operation was not successful: {result}");
            }
        }

        /// <summary>
        /// Converts a Result to a boolean indicating success
        /// </summary>
        /// <param name="result">The result to convert</param>
        /// <returns>True if the result indicates success</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static bool ToBoolean(this Result result) => result.IsSuccess;

        /// <summary>
        /// Creates a Result from a boolean success value
        /// </summary>
        /// <param name="success">Whether the operation was successful</param>
        /// <returns>OK if successful, ERROR if not</returns>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        public static Result FromBoolean(bool success) => success ? Result.OK : Result.Error;
    }
}