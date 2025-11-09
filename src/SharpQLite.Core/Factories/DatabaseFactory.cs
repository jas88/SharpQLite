using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SharpQLite.BTree;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Vdbe;

namespace SharpQLite.Factories
{
    /// <summary>
    /// Factory class for creating database components and connections.
    /// Provides convenient methods for creating SharpQLite database instances with various configurations.
    /// </summary>
    public static class DatabaseFactory
    {
        /// <summary>
        /// Creates a new database file with the specified configuration
        /// </summary>
        /// <param name="filename">The database filename</param>
        /// <param name="pageSize">The page size</param>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <param name="journalMode">The journal mode</param>
        /// <param name="synchronous">Whether to enable synchronous writes</param>
        /// <param name="autoVacuum">The auto-vacuum mode</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A configured database instance</returns>
        public static async Task<SharpQLiteDatabase> CreateDatabaseAsync(
            string filename,
            int pageSize = Constants.DefaultPageSize,
            int cacheSize = 2000,
            Core.Types.JournalMode journalMode = Core.Types.JournalMode.Delete,
            bool synchronous = true,
            Core.Types.AutoVacuumMode autoVacuum = Core.Types.AutoVacuumMode.None,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filename))
                throw new ArgumentException("Filename is required", nameof(filename));

            // Validate page size
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            // Ensure directory exists
            var directory = Path.GetDirectoryName(filename);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Create pager
            var flags = BtreeFlags.None;
            var syncLevel = synchronous ? PagerNs.SynchronizationLevel.Full : PagerNs.SynchronizationLevel.Off;

            var pager = new PagerNs.Pager(
                filename,
                pageSize,
                cacheSize,
                flags,
                journalMode,
                syncLevel);

            // Initialize database with header
            await InitializeDatabaseAsync(pager, pageSize, autoVacuum, cancellationToken);

            // Create B-tree shared structure
            var btShared = new BtShared(
                Pgno.First,
                pageSize,
                flags,
                autoVacuum,
                0, // user version
                1, // schema cookie
                false, // read-only
                cacheSize,
                true, // supports WAL
                4, // file format version
                TextEncoding.UTF8);

            return new SharpQLiteDatabase(pager, btShared);
        }

        /// <summary>
        /// Opens an existing database file
        /// </summary>
        /// <param name="filename">The database filename</param>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <param name="readOnly">Whether to open in read-only mode</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A configured database instance</returns>
        public static async Task<SharpQLiteDatabase> OpenDatabaseAsync(
            string filename,
            int cacheSize = 2000,
            bool readOnly = false,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filename))
                throw new ArgumentException("Filename is required", nameof(filename));

            if (!File.Exists(filename))
                throw new FileNotFoundException("Database file not found", filename);

            // Determine flags from existing database
            var flags = readOnly ? BtreeFlags.OmitJournal : BtreeFlags.None;
            var journalMode = readOnly ? Core.Types.JournalMode.Off : Core.Types.JournalMode.Delete;
            var syncLevel = readOnly ? PagerNs.SynchronizationLevel.Off : PagerNs.SynchronizationLevel.Full;

            // Create pager
            var pager = new PagerNs.Pager(
                filename,
                0, // Will be determined from file header
                cacheSize,
                flags,
                journalMode,
                syncLevel);

            // Read database header to get configuration
            await ReadDatabaseConfigurationAsync(pager, cancellationToken);

            // Create B-tree shared structure
            var stats = pager.GetStatistics();
            var btShared = new BtShared(
                Pgno.First,
                stats.PageSize,
                flags,
                AutoVacuumMode.None, // Will be determined from header
                0, // user version
                1, // schema cookie
                readOnly,
                cacheSize,
                true, // supports WAL
                4, // file format version
                TextEncoding.UTF8);

            return new SharpQLiteDatabase(pager, btShared);
        }

        /// <summary>
        /// Creates an in-memory database
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>An in-memory database instance</returns>
        public static async Task<SharpQLiteDatabase> CreateInMemoryDatabaseAsync(
            int pageSize = Constants.DefaultPageSize,
            int cacheSize = 2000,
            CancellationToken cancellationToken = default)
        {
            // Create in-memory pager
            var pager = PagerNs.Pager.CreateInMemory(pageSize, cacheSize);

            // Initialize database with header
            await InitializeDatabaseAsync(pager, pageSize, AutoVacuumMode.None, cancellationToken);

            // Create B-tree shared structure
            var btShared = new BtShared(
                Pgno.First,
                pageSize,
                BtreeFlags.Memory | BtreeFlags.OmitJournal,
                AutoVacuumMode.None,
                0, // user version
                1, // schema cookie
                false, // read-only
                cacheSize,
                false, // no WAL for in-memory
                4, // file format version
                TextEncoding.UTF8);

            return new SharpQLiteDatabase(pager, btShared);
        }

        /// <summary>
        /// Creates a database from a template
        /// </summary>
        /// <param name="templateFilename">The template database filename</param>
        /// <param name="targetFilename">The target database filename</param>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A new database instance copied from the template</returns>
        public static async Task<SharpQLiteDatabase> CreateFromTemplateAsync(
            string templateFilename,
            string targetFilename,
            int cacheSize = 2000,
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(templateFilename))
                throw new FileNotFoundException("Template database not found", templateFilename);

            // Copy the template file
            File.Copy(templateFilename, targetFilename);

            // Open the copied database
            return await OpenDatabaseAsync(targetFilename, cacheSize, false, cancellationToken);
        }

        /// <summary>
        /// Creates a database builder for fluent configuration
        /// </summary>
        /// <returns>A new database builder</returns>
        public static DatabaseBuilder CreateBuilder()
        {
            return new DatabaseBuilder();
        }

        /// <summary>
        /// Initializes a new database with proper header
        /// </summary>
        private static async Task InitializeDatabaseAsync(
            PagerNs.Pager pager,
            int pageSize,
            AutoVacuumMode autoVacuum,
            CancellationToken cancellationToken)
        {
            // Create database header
            var header = CreateDatabaseHeader(pageSize, autoVacuum);
            
            // Write header to first page
            using var stream = new FileStream(pager.Filename, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            await stream.WriteAsync(header, 0, header.Length, cancellationToken);

            // Initialize the first page as a B-tree page
            var pageData = new byte[pageSize];
            Array.Fill(pageData, (byte)0);
            pageData[0] = (byte)PageType.LeafTable; // Page type
            pageData[3] = 0; // Cell count
            pageData[5] = (byte)(pageSize - Constants.CellPointerSize); // Cell content start
            pageData[7] = (byte)(pageSize - Constants.BtreePageHeaderSize - Constants.CellPointerSize); // Free bytes

            await stream.WriteAsync(pageData, 0, pageData.Length, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        /// <summary>
        /// Reads database configuration from existing file
        /// </summary>
        private static async Task ReadDatabaseConfigurationAsync(
            PagerNs.Pager pager,
            CancellationToken cancellationToken)
        {
            // The pager constructor already reads the header
            // This method can be used for additional configuration if needed
            await Task.CompletedTask;
        }

        /// <summary>
        /// Creates a standard SQLite database header
        /// </summary>
        private static byte[] CreateDatabaseHeader(int pageSize, AutoVacuumMode autoVacuum)
        {
            var header = new byte[Constants.DatabaseHeaderSize];
            
            // File header string
            var headerBytes = System.Text.Encoding.ASCII.GetBytes(Constants.FileHeader);
            Array.Copy(headerBytes, 0, header, 0, headerBytes.Length);

            // Page size (2 bytes)
            if (pageSize == Constants.MaxPageSize)
            {
                header[16] = 1;
                header[17] = 0;
            }
            else
            {
                header[16] = (byte)(pageSize & 0xFF);
                header[17] = (byte)((pageSize >> 8) & 0xFF);
            }

            // File format write version
            header[18] = 4;

            // File format read version
            header[19] = 4;

            // Bytes of unused space at end of each page
            header[20] = 0;

            // Max embedded payload fraction (must be 64)
            header[21] = 64;

            // Min embedded payload fraction (must be 32)
            header[22] = 32;

            // Min leaf payload fraction (must be 32)
            header[23] = 32;

            // File change counter
            header[24] = 1; // Start with change counter of 1

            // Database size in pages
            header[28] = 1; // Start with 1 page

            // First freelist page (0 = none)
            header[32] = 0;
            header[33] = 0;
            header[34] = 0;
            header[35] = 0;

            // Number of freelist pages
            header[36] = 0;
            header[37] = 0;
            header[38] = 0;
            header[39] = 0;

            // Schema cookie
            header[40] = 1;

            // Schema format
            header[44] = 4;

            // Default page cache size
            var cacheSizeBytes = BitConverter.GetBytes(2000);
            Array.Copy(cacheSizeBytes, 0, header, 48, 4);

            // Largest root page (for auto-vacuum)
            header[52] = 0;
            header[53] = 0;
            header[54] = 0;
            header[55] = 0;

            // Text encoding (1 = UTF-8)
            header[56] = 1;

            // User version
            header[60] = 0;
            header[61] = 0;
            header[62] = 0;
            header[63] = 0;

            // Incremental vacuum mode
            header[64] = (byte)autoVacuum;

            // Application ID
            header[68] = 0;
            header[69] = 0;
            header[70] = 0;
            header[71] = 0;

            // Reserved for expansion (20 bytes)
            // Already zero-initialized

            // Version-valid-for number
            // Already zero-initialized

            // SQLite version number
            // Already zero-initialized

            return header;
        }
    }

    /// <summary>
    /// Fluent builder for database configuration
    /// </summary>
    public sealed class DatabaseBuilder
    {
        private string _filename = string.Empty;
        private int _pageSize = Constants.DefaultPageSize;
        private int _cacheSize = 2000;
        private Core.Types.JournalMode _journalMode = Core.Types.JournalMode.Delete;
        private bool _synchronous = true;
        private Core.Types.AutoVacuumMode _autoVacuum = Core.Types.AutoVacuumMode.None;
        private bool _readOnly = false;
        private bool _inMemory = false;
        private bool _createNew = false;
        private string? _templateFile = null;

        /// <summary>
        /// Sets the database filename
        /// </summary>
        /// <param name="filename">The database filename</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithFilename(string filename)
        {
            _filename = filename ?? throw new ArgumentNullException(nameof(filename));
            return this;
        }

        /// <summary>
        /// Sets the page size
        /// </summary>
        /// <param name="pageSize">The page size in bytes</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithPageSize(int pageSize)
        {
            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));
            
            _pageSize = pageSize;
            return this;
        }

        /// <summary>
        /// Sets the cache size
        /// </summary>
        /// <param name="cacheSize">The cache size in pages</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithCacheSize(int cacheSize)
        {
            if (cacheSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(cacheSize));
            
            _cacheSize = cacheSize;
            return this;
        }

        /// <summary>
        /// Sets the journal mode
        /// </summary>
        /// <param name="journalMode">The journal mode</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithJournalMode(Core.Types.JournalMode journalMode)
        {
            _journalMode = journalMode;
            return this;
        }

        /// <summary>
        /// Sets whether synchronous writes are enabled
        /// </summary>
        /// <param name="synchronous">Whether to enable synchronous writes</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithSynchronous(bool synchronous)
        {
            _synchronous = synchronous;
            return this;
        }

        /// <summary>
        /// Sets the auto-vacuum mode
        /// </summary>
        /// <param name="autoVacuum">The auto-vacuum mode</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithAutoVacuum(AutoVacuumMode autoVacuum)
        {
            _autoVacuum = autoVacuum;
            return this;
        }

        /// <summary>
        /// Sets whether the database is read-only
        /// </summary>
        /// <param name="readOnly">Whether the database is read-only</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder WithReadOnly(bool readOnly)
        {
            _readOnly = readOnly;
            return this;
        }

        /// <summary>
        /// Creates an in-memory database
        /// </summary>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder InMemory()
        {
            _inMemory = true;
            _readOnly = false;
            return this;
        }

        /// <summary>
        /// Creates a new database (fails if file exists)
        /// </summary>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder CreateNew()
        {
            _createNew = true;
            return this;
        }

        /// <summary>
        /// Creates the database from a template file
        /// </summary>
        /// <param name="templateFile">The template database file</param>
        /// <returns>This builder for chaining</returns>
        public DatabaseBuilder FromTemplate(string templateFile)
        {
            _templateFile = templateFile ?? throw new ArgumentNullException(nameof(templateFile));
            return this;
        }

        /// <summary>
        /// Builds the database instance
        /// </summary>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A configured database instance</returns>
        public async Task<SharpQLiteDatabase> BuildAsync(CancellationToken cancellationToken = default)
        {
            if (_inMemory)
            {
                return await DatabaseFactory.CreateInMemoryDatabaseAsync(_pageSize, _cacheSize, cancellationToken);
            }

            if (string.IsNullOrEmpty(_filename))
                throw new InvalidOperationException("Filename is required for file-based databases");

            if (_createNew && File.Exists(_filename))
                throw new InvalidOperationException($"Database file already exists: {_filename}");

            if (!string.IsNullOrEmpty(_templateFile))
            {
                return await DatabaseFactory.CreateFromTemplateAsync(_templateFile, _filename, _cacheSize, cancellationToken);
            }

            if (_createNew || !File.Exists(_filename))
            {
                return await DatabaseFactory.CreateDatabaseAsync(
                    _filename,
                    _pageSize,
                    _cacheSize,
                    _journalMode,
                    _synchronous,
                    _autoVacuum,
                    cancellationToken);
            }

            return await DatabaseFactory.OpenDatabaseAsync(_filename, _cacheSize, _readOnly, cancellationToken);
        }

        /// <summary>
        /// Builds the database instance synchronously
        /// </summary>
        /// <returns>A configured database instance</returns>
        public SharpQLiteDatabase Build()
        {
            return BuildAsync().GetAwaiter().GetResult();
        }
    }
}