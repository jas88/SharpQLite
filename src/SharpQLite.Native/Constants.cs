namespace SharpQLite.Native;

/// <summary>
/// SQLite constants and flags
/// </summary>
public static class Constants
{
    // Open Flags
    public const int SQLITE_OPEN_READONLY = 0x00000001;  /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_READWRITE = 0x00000002; /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_CREATE = 0x00000004;    /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_DELETEONCLOSE = 0x00000008; /* VFS only */
    public const int SQLITE_OPEN_EXCLUSIVE = 0x00000010; /* VFS only */
    public const int SQLITE_OPEN_AUTOPROXY = 0x00000020;  /* VFS only */
    public const int SQLITE_OPEN_URI = 0x00000040;        /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_MEMORY = 0x00000080;     /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_MAIN_DB = 0x00000100;    /* VFS only */
    public const int SQLITE_OPEN_TEMP_DB = 0x00000200;    /* VFS only */
    public const int SQLITE_OPEN_TRANSIENT_DB = 0x00000400; /* VFS only */
    public const int SQLITE_OPEN_MAIN_JOURNAL = 0x00000800; /* VFS only */
    public const int SQLITE_OPEN_TEMP_JOURNAL = 0x00001000; /* VFS only */
    public const int SQLITE_OPEN_SUBJOURNAL = 0x00002000; /* VFS only */
    public const int SQLITE_OPEN_MASTER_JOURNAL = 0x00004000; /* VFS only */
    public const int SQLITE_OPEN_NOMUTEX = 0x00008000;    /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_FULLMUTEX = 0x00010000;  /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_SHAREDCACHE = 0x00020000; /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_PRIVATECACHE = 0x00040000; /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_WAL = 0x00080000;        /* VFS only */
    public const int SQLITE_OPEN_NOFOLLOW = 0x01000000;   /* Ok for sqlite3_open_v2() */
    public const int SQLITE_OPEN_SUPER_JOURNAL = 0x02000000; /* VFS only */
    public const int SQLITE_OPEN_EXRESCODE = 0x04000000;  /* Extended result codes */

    // Prepare Flags
    public const int SQLITE_PREPARE_PERSISTENT = 0x01;
    public const int SQLITE_PREPARE_NORMALIZE = 0x02;
    public const int SQLITE_PREPARE_NO_VTAB = 0x04;

    // Column Types
    public const int SQLITE_INTEGER = 1;
    public const int SQLITE_FLOAT = 2;
    public const int SQLITE_BLOB = 4;
    public const int SQLITE_NULL = 5;
    public const int SQLITE_TEXT = 3;

    // Text Encodings
    public const int SQLITE_UTF8 = 1;
    public const int SQLITE_UTF16LE = 2;
    public const int SQLITE_UTF16BE = 3;
    public const int SQLITE_UTF16 = 4;    /* Use native byte order */
    public const int SQLITE_ANY = 5;      /* sqlite3_create_function only */
    public const int SQLITE_UTF16_ALIGNED = 8; /* sqlite3_create_collation only */

    // Function Flags
    public const int SQLITE_DETERMINISTIC = 0x800;
    public const int SQLITE_DIRECTONLY = 0x000080000;
    public const int SQLITE_SUBTYPE = 0x000100000;
    public const int SQLITE_INNOCUOUS = 0x000200000;

    // Configuration Options
    public const int SQLITE_CONFIG_SINGLETHREAD = 1;  /* nil */
    public const int SQLITE_CONFIG_MULTITHREAD = 2;   /* nil */
    public const int SQLITE_CONFIG_SERIALIZED = 3;   /* nil */
    public const int SQLITE_CONFIG_MALLOC = 4;       /* sqlite3_mem_methods* */
    public const int SQLITE_CONFIG_GETMALLOC = 5;    /* sqlite3_mem_methods* */
    public const int SQLITE_CONFIG_SCRATCH = 6;      /* void*, int sz, int N */
    public const int SQLITE_CONFIG_PAGECACHE = 7;    /* void*, int sz, int N */
    public const int SQLITE_CONFIG_HEAP = 8;         /* void*, int nByte, int min */
    public const int SQLITE_CONFIG_MEMSTATUS = 9;    /* boolean */
    public const int SQLITE_CONFIG_MUTEX = 10;       /* sqlite3_mutex_methods* */
    public const int SQLITE_CONFIG_GETMUTEX = 11;    /* sqlite3_mutex_methods* */
    public const int SQLITE_CONFIG_LOOKASIDE = 13;   /* int int */
    public const int SQLITE_CONFIG_PCACHE = 14;      /* no-op */
    public const int SQLITE_CONFIG_GETPCACHE = 15;   /* no-op */
    public const int SQLITE_CONFIG_LOG = 16;         /* xFunc, void* */
    public const int SQLITE_CONFIG_URI = 17;         /* int */
    public const int SQLITE_CONFIG_PCACHE2 = 18;      /* sqlite3_pcache_methods2* */
    public const int SQLITE_CONFIG_GETPCACHE2 = 19;  /* sqlite3_pcache_methods2* */
    public const int SQLITE_CONFIG_COVERING_INDEX_SCAN = 20; /* int */
    public const int SQLITE_CONFIG_SQLLOG = 21;      /* xSqllog, void* */
    public const int SQLITE_CONFIG_MMAP_SIZE = 22;   /* sqlite3_int64, sqlite3_int64 */
    public const int SQLITE_CONFIG_WIN32_HEAPSIZE = 23; /* int nByte */
    public const int SQLITE_CONFIG_PCACHE_HDRSZ = 24; /* int *pInt */
    public const int SQLITE_CONFIG_PMASZ = 25;       /* unsigned int szPma */
    public const int SQLITE_CONFIG_STMTJRNL_SPILL = 26; /* int nByte */
    public const int SQLITE_CONFIG_SMALL_MALLOC = 27; /* boolean */
    public const int SQLITE_CONFIG_SORTERREF_SIZE = 28; /* int nByte */
    public const int SQLITE_CONFIG_MEMDB_MAXSIZE = 29; /* sqlite3_int64 */

    // Database Connection Configuration Options
    public const int SQLITE_DBCONFIG_LOOKASIDE = 1001;  /* void* int int */
    public const int SQLITE_DBCONFIG_ENABLE_FKEY = 1002; /* int int* */
    public const int SQLITE_DBCONFIG_ENABLE_TRIGGER = 1003; /* int int* */
    public const int SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER = 1004; /* int int* */
    public const int SQLITE_DBCONFIG_ENABLE_LOAD_EXTENSION = 1005; /* int int* */
    public const int SQLITE_DBCONFIG_NO_CKPT_ON_CLOSE = 1006; /* int int* */
    public const int SQLITE_DBCONFIG_ENABLE_QPSG = 1007; /* int int* */
    public const int SQLITE_DBCONFIG_TRIGGER_EQP = 1008; /* int int* */
    public const int SQLITE_DBCONFIG_RESET_DATABASE = 1009; /* int int* */
    public const int SQLITE_DBCONFIG_DEFENSIVE = 1010; /* int int* */
    public const int SQLITE_DBCONFIG_WRITABLE_SCHEMA = 1011; /* int int* */
    public const int SQLITE_DBCONFIG_LEGACY_ALTER_TABLE = 1012; /* int int* */
    public const int SQLITE_DBCONFIG_DQS_DML = 1013; /* int int* */
    public const int SQLITE_DBCONFIG_DQS_DDL = 1014; /* int int* */
    public const int SQLITE_DBCONFIG_ENABLE_VIEW = 1015; /* int int* */
    public const int SQLITE_DBCONFIG_LEGACY_FILE_FORMAT = 1016; /* int int* */
    public const int SQLITE_DBCONFIG_TRUSTED_SCHEMA = 1017; /* int int* */
    public const int SQLITE_DBCONFIG_MAX = 1017; /* Largest DBCONFIG */

    // Limits
    public const int SQLITE_LIMIT_LENGTH = 0;
    public const int SQLITE_LIMIT_SQL_LENGTH = 1;
    public const int SQLITE_LIMIT_COLUMN = 2;
    public const int SQLITE_LIMIT_EXPR_DEPTH = 3;
    public const int SQLITE_LIMIT_COMPOUND_SELECT = 4;
    public const int SQLITE_LIMIT_VDBE_OP = 5;
    public const int SQLITE_LIMIT_FUNCTION_ARG = 6;
    public const int SQLITE_LIMIT_ATTACHED = 7;
    public const int SQLITE_LIMIT_LIKE_PATTERN_LENGTH = 8;
    public const int SQLITE_LIMIT_VARIABLE_NUMBER = 9;
    public const int SQLITE_LIMIT_TRIGGER_DEPTH = 10;
    public const int SQLITE_LIMIT_WORKER_THREADS = 11;
    public const int SQLITE_LIMIT_MAX = 11; /* Largest LIMIT */

    // Status Parameters
    public const int SQLITE_STATUS_MEMORY_USED = 0;
    public const int SQLITE_STATUS_PAGECACHE_USED = 1;
    public const int SQLITE_STATUS_PAGECACHE_OVERFLOW = 2;
    public const int SQLITE_STATUS_SCRATCH_USED = 3;
    public const int SQLITE_STATUS_SCRATCH_OVERFLOW = 4;
    public const int SQLITE_STATUS_MALLOC_SIZE = 5;
    public const int SQLITE_STATUS_PARSER_STACK = 6;
    public const int SQLITE_STATUS_PAGECACHE_SIZE = 7;
    public const int SQLITE_STATUS_SCRATCH_SIZE = 8;
    public const int SQLITE_STATUS_MALLOC_COUNT = 9;
    public const int SQLITE_STATUS_MAX = 9; /* Largest SQLITE_STATUS */

    // DB Status Parameters
    public const int SQLITE_DBSTATUS_LOOKASIDE_USED = 0;
    public const int SQLITE_DBSTATUS_CACHE_USED = 1;
    public const int SQLITE_DBSTATUS_SCHEMA_USED = 2;
    public const int SQLITE_DBSTATUS_STMT_USED = 3;
    public const int SQLITE_DBSTATUS_LOOKASIDE_HIT = 4;
    public const int SQLITE_DBSTATUS_LOOKASIDE_MISS_SIZE = 5;
    public const int SQLITE_DBSTATUS_LOOKASIDE_MISS_FULL = 6;
    public const int SQLITE_DBSTATUS_CACHE_HIT = 7;
    public const int SQLITE_DBSTATUS_CACHE_MISS = 8;
    public const int SQLITE_DBSTATUS_CACHE_WRITE = 9;
    public const int SQLITE_DBSTATUS_DEFERRED_FKS = 10;
    public const int SQLITE_DBSTATUS_CACHE_USED_SHARED = 11;
    public const int SQLITE_DBSTATUS_CACHE_SPILL = 12;
    public const int SQLITE_DBSTATUS_MAX = 12; /* Largest SQLITE_DBSTATUS */

    // Statement Status
    public const int SQLITE_STMTSTATUS_FULLSCAN_STEP = 1;
    public const int SQLITE_STMTSTATUS_SORT = 2;
    public const int SQLITE_STMTSTATUS_AUTOINDEX = 3;
    public const int SQLITE_STMTSTATUS_VM_STEP = 4;
    public const int SQLITE_STMTSTATUS_REPREPARE = 5;
    public const int SQLITE_STMTSTATUS_RUN = 6;
    public const int SQLITE_STMTSTATUS_FILTER_MISS = 7;
    public const int SQLITE_STMTSTATUS_FILTER_HIT = 8;
    public const int SQLITE_STMTSTATUS_MEMUSED = 99;

    // Checkpoint Modes
    public const int SQLITE_CHECKPOINT_PASSIVE = 0;  /* Do as much as possible w/o blocking */
    public const int SQLITE_CHECKPOINT_FULL = 1;     /* Wait for writers, then checkpoint */
    public const int SQLITE_CHECKPOINT_RESTART = 2;  /* Like FULL but wait for readers */
    public const int SQLITE_CHECKPOINT_TRUNCATE = 3; /* Like RESTART but also truncate WAL */

    // Virtual Table Constraints
    public const int SQLITE_INDEX_CONSTRAINT_EQ = 2;
    public const int SQLITE_INDEX_CONSTRAINT_GT = 4;
    public const int SQLITE_INDEX_CONSTRAINT_LE = 8;
    public const int SQLITE_INDEX_CONSTRAINT_LT = 16;
    public const int SQLITE_INDEX_CONSTRAINT_GE = 32;
    public const int SQLITE_INDEX_CONSTRAINT_MATCH = 64;
    public const int SQLITE_INDEX_CONSTRAINT_LIKE = 65;
    public const int SQLITE_INDEX_CONSTRAINT_GLOB = 66;
    public const int SQLITE_INDEX_CONSTRAINT_REGEXP = 67;
    public const int SQLITE_INDEX_CONSTRAINT_NE = 68;
    public const int SQLITE_INDEX_CONSTRAINT_ISNOT = 69;
    public const int SQLITE_INDEX_CONSTRAINT_ISNOTNULL = 70;
    public const int SQLITE_INDEX_CONSTRAINT_ISNULL = 71;
    public const int SQLITE_INDEX_CONSTRAINT_IS = 72;
    public const int SQLITE_INDEX_CONSTRAINT_FUNCTION = 74;

    // Authorizer Return Codes
    public const int SQLITE_DENY = 1;   /* Abort the SQL statement with an error */
    public const int SQLITE_IGNORE = 2; /* Don't allow access, but don't generate an error */

    // Authorizer Action Codes
    public const int SQLITE_CREATE_INDEX = 1;   /* Index Name      Table Name      */
    public const int SQLITE_CREATE_TABLE = 2;   /* Table Name      NULL            */
    public const int SQLITE_CREATE_TEMP_INDEX = 3;   /* Index Name      Table Name      */
    public const int SQLITE_CREATE_TEMP_TABLE = 4;   /* Table Name      NULL            */
    public const int SQLITE_CREATE_TEMP_TRIGGER = 5; /* Trigger Name    Table Name      */
    public const int SQLITE_CREATE_TEMP_VIEW = 6;  /* View Name       NULL            */
    public const int SQLITE_CREATE_TRIGGER = 7;  /* Trigger Name    Table Name      */
    public const int SQLITE_CREATE_VIEW = 8;     /* View Name       NULL            */
    public const int SQLITE_DELETE = 9;          /* Table Name      NULL            */
    public const int SQLITE_DROP_INDEX = 10;     /* Index Name      Table Name      */
    public const int SQLITE_DROP_TABLE = 11;     /* Table Name      NULL            */
    public const int SQLITE_DROP_TEMP_INDEX = 12; /* Index Name      Table Name      */
    public const int SQLITE_DROP_TEMP_TABLE = 13; /* Table Name      NULL            */
    public const int SQLITE_DROP_TEMP_TRIGGER = 14; /* Trigger Name    Table Name      */
    public const int SQLITE_DROP_TEMP_VIEW = 15; /* View Name       NULL            */
    public const int SQLITE_DROP_TRIGGER = 16;   /* Trigger Name    Table Name      */
    public const int SQLITE_DROP_VIEW = 17;      /* View Name       NULL            */
    public const int SQLITE_INSERT = 18;         /* Table Name      NULL            */
    public const int SQLITE_PRAGMA = 19;         /* Pragma Name     1st arg or NULL */
    public const int SQLITE_READ = 20;           /* Table Name      Column Name     */
    public const int SQLITE_SELECT = 21;         /* NULL            NULL            */
    public const int SQLITE_TRANSACTION = 22;    /* Operation       NULL            */
    public const int SQLITE_UPDATE = 23;         /* Table Name      Column Name     */
    public const int SQLITE_ATTACH = 24;         /* Filename        NULL            */
    public const int SQLITE_DETACH = 25;         /* Database Name   NULL            */
    public const int SQLITE_ALTER_TABLE = 26;    /* Database Name   Table Name      */
    public const int SQLITE_REINDEX = 27;        /* Index Name      NULL            */
    public const int SQLITE_ANALYZE = 28;        /* Table Name      NULL            */
    public const int SQLITE_CREATE_VTABLE = 29;  /* Table Name      Module Name     */
    public const int SQLITE_DROP_VTABLE = 30;    /* Table Name      Module Name     */
    public const int SQLITE_FUNCTION = 31;       /* NULL            Function Name   */
    public const int SQLITE_SAVEPOINT = 32;      /* Operation       Savepoint Name  */
    public const int SQLITE_COPY = 0;            /* No longer used */
    public const int SQLITE_RECURSIVE = 33;      /* NULL            NULL            */

    // Trace Event Codes
    public const int SQLITE_TRACE_STMT = 0x01;
    public const int SQLITE_TRACE_PROFILE = 0x02;
    public const int SQLITE_TRACE_ROW = 0x04;
    public const int SQLITE_TRACE_CLOSE = 0x08;

    // Session Changeset Flags
    public const int SQLITE_CHANGESETSTART_INVERT = 0x0002;
    public const int SQLITE_CHANGESETAPPLY_NOSAVEPOINT = 0x0001;
    public const int SQLITE_CHANGESETAPPLY_INVERT = 0x0002;
    public const int SQLITE_CHANGESET_DATA = 0x0001;
    public const int SQLITE_CHANGESET_NOTFOUND = 0x0002;
    public const int SQLITE_CHANGESET_CONFLICT = 0x0003;
    public const int SQLITE_CHANGESET_FOREIGN_KEY = 0x0004;
    public const int SQLITE_CHANGESET_CONSTRAINT = 0x0005;

    // Conflict Resolution
    public const int SQLITE_CHANGESET_OMIT = 0x0000;
    public const int SQLITE_CHANGESET_REPLACE = 0x0001;
    public const int SQLITE_CHANGESET_ABORT = 0x0002;

    // FTS5 Tokenizer Flags
    public const int FTS5_TOKENIZE_QUERY = 0x0001;
    public const int FTS5_TOKENIZE_PREFIX = 0x0002;
    public const int FTS5_TOKENIZE_DOCUMENT = 0x0004;
    public const int FTS5_TOKENIZE_AUX = 0x0008;

    // Mutex Types
    public const int SQLITE_MUTEX_FAST = 0;
    public const int SQLITE_MUTEX_RECURSIVE = 1;
    public const int SQLITE_MUTEX_STATIC_MASTER = 2;
    public const int SQLITE_MUTEX_STATIC_MEM = 3;  /* sqlite3_malloc() */
    public const int SQLITE_MUTEX_STATIC_MEM2 = 4; /* NOT USED */
    public const int SQLITE_MUTEX_STATIC_OPEN = 4; /* sqlite3BtreeOpen() */
    public const int SQLITE_MUTEX_STATIC_PRNG = 5; /* sqlite3_random() */
    public const int SQLITE_MUTEX_STATIC_LRU = 6;  /* lru page list */
    public const int SQLITE_MUTEX_STATIC_LRU2 = 7; /* NOT USED */
    public const int SQLITE_MUTEX_STATIC_PMEM = 7; /* sqlite3PageMalloc() */
    public const int SQLITE_MUTEX_STATIC_APP1 = 8; /* For use by application */
    public const int SQLITE_MUTEX_STATIC_APP2 = 9; /* For use by application */
    public const int SQLITE_MUTEX_STATIC_APP3 = 10; /* For use by application */
    public const int SQLITE_MUTEX_STATIC_VFS1 = 11; /* For use by built-in VFS */
    public const int SQLITE_MUTEX_STATIC_VFS2 = 12; /* For use by built-in VFS */
    public const int SQLITE_MUTEX_STATIC_VFS3 = 13; /* For use by built-in VFS */

    // Test Control Operations
    public const int SQLITE_TESTCTRL_FIRST = 5;
    public const int SQLITE_TESTCTRL_PRNG_SAVE = 5;
    public const int SQLITE_TESTCTRL_PRNG_RESTORE = 6;
    public const int SQLITE_TESTCTRL_PRNG_RESET = 7;
    public const int SQLITE_TESTCTRL_BITVEC_TEST = 8;
    public const int SQLITE_TESTCTRL_FAULT_INSTALL = 9;
    public const int SQLITE_TESTCTRL_BENIGN_MALLOC_HOOKS = 10;
    public const int SQLITE_TESTCTRL_PENDING_BYTE = 11;
    public const int SQLITE_TESTCTRL_ASSERT = 12;
    public const int SQLITE_TESTCTRL_ALWAYS = 13;
    public const int SQLITE_TESTCTRL_RESERVE = 14;
    public const int SQLITE_TESTCTRL_OPTIMIZATIONS = 15;
    public const int SQLITE_TESTCTRL_ISKEYWORD = 16;
    public const int SQLITE_TESTCTRL_SCRATCHMALLOC = 17;
    public const int SQLITE_TESTCTRL_LOCALTIME_FAULT = 18;
    public const int SQLITE_TESTCTRL_EXPLAIN_STMT = 19; /* NOT USED */
    public const int SQLITE_TESTCTRL_ONCE_RESET_THRESHOLD = 19;
    public const int SQLITE_TESTCTRL_NEVER_CORRUPT = 20;
    public const int SQLITE_TESTCTRL_VDBE_COVERAGE = 21;
    public const int SQLITE_TESTCTRL_BYTEORDER = 22;
    public const int SQLITE_TESTCTRL_ISINIT = 23;
    public const int SQLITE_TESTCTRL_SORTER_MMAP = 24;
    public const int SQLITE_TESTCTRL_IMPOSTER = 25;
    public const int SQLITE_TESTCTRL_PARSER_COVERAGE = 26;
    public const int SQLITE_TESTCTRL_RESULT_INTREAL = 27;
    public const int SQLITE_TESTCTRL_PRNG_SEED = 28;
    public const int SQLITE_TESTCTRL_SEEK_COUNT = 29;
    public const int SQLITE_TESTCTRL_TRACE_FLAGS = 30;
    public const int SQLITE_TESTCTRL_TUNE = 31;
    public const int SQLITE_TESTCTRL_LAST = 31;

    // SQLite Limits
    public const int SQLITE_MAX_LENGTH = 1000000000;
    public const int SQLITE_MAX_SQL_LENGTH = 1000000000;
    public const int SQLITE_MAX_COLUMN = 32767;
    public const int SQLITE_MAX_EXPR_DEPTH = 1000;
    public const int SQLITE_MAX_COMPOUND_SELECT = 500;
    public const int SQLITE_MAX_VDBE_OP = 250000000;
    public const int SQLITE_MAX_FUNCTION_ARG = 127;
    public const int SQLITE_MAX_ATTACHED = 10;
    public const int SQLITE_MAX_LIKE_PATTERN_LENGTH = 50000;
    public const int SQLITE_MAX_VARIABLE_NUMBER = 32766;
    public const int SQLITE_MAX_TRIGGER_DEPTH = 1000;
    public const int SQLITE_MAX_WORKER_THREADS = 8;

    // Other constants
    public const int SQLITE_MAX_PAGE_SIZE = 65536;
    public const int SQLITE_DEFAULT_PAGE_SIZE = 4096;
    public const int SQLITE_DEFAULT_CACHE_SIZE = -2000;
    public const int SQLITE_DEFAULT_SYNCHRONOUS = 2;
    public const int SQLITE_DEFAULT_WAL_AUTOCHECKPOINT = 1000;
}