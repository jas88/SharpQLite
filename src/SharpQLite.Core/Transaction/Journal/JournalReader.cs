using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;

namespace SharpQLite.Transaction.Journal
{
    /// <summary>
    /// Journal reader implementation for rollback journal recovery.
    /// Provides efficient reading and rollback capabilities for all journal modes.
    /// </summary>
    public sealed class JournalReader : IDisposable
    {
        private readonly string _databaseFilename;
        private readonly JournalConfiguration _config;
        private readonly ReaderWriterLockSlim _readLock;
        private readonly SemaphoreSlim _ioSemaphore;
        private volatile bool _disposed;

        // Journal file access
        private Stream? _journalStream;
        private string? _journalFilename;
        private JournalHeader _header;
        private bool _isOpen;

        // Memory journal support
        private List<JournalRecord>? _memoryRecords;
        private int _currentMemoryIndex;

        // Tracking
        private uint _recordsRead;
        private ulong _bytesRead;
        private ulong _rollbackOperations;
        private DateTime _lastAccess;

        /// <summary>
        /// Gets the database filename
        /// </summary>
        public string DatabaseFilename => _databaseFilename;

        /// <summary>
        /// Gets the journal filename (null for MEMORY journal)
        /// </summary>
        public string? JournalFilename => _journalFilename;

        /// <summary>
        /// Gets the journal mode
        /// </summary>
        public Pager.JournalMode Mode => _config.Mode;

        /// <summary>
        /// Gets whether the journal is open
        /// </summary>
        public bool IsOpen => _isOpen && !_disposed;

        /// <summary>
        /// Gets the number of records read
        /// </summary>
        public uint RecordsRead => _recordsRead;

        /// <summary>
        /// Gets the total bytes read
        /// </summary>
        public ulong BytesRead => _bytesRead;

        /// <summary>
        /// Gets the number of rollback operations performed
        /// </summary>
        public ulong RollbackOperations => _rollbackOperations;

        /// <summary>
        /// Gets whether this is a memory journal
        /// </summary>
        public bool IsMemoryJournal => _config.Mode == Pager.JournalMode.Memory;

        /// <summary>
        /// Initializes a new journal reader
        /// </summary>
        /// <param name="databaseFilename">The database filename</param>
        /// <param name="config">Journal configuration</param>
        public JournalReader(string databaseFilename, JournalConfiguration? config = null)
        {
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));
            _config = config ?? JournalConfiguration.Default;

            _readLock = new ReaderWriterLockSlim();
            _ioSemaphore = new SemaphoreSlim(Environment.ProcessorCount, Environment.ProcessorCount);

            _recordsRead = 0;
            _bytesRead = 0;
            _rollbackOperations = 0;
            _lastAccess = DateTime.UtcNow;
            _currentMemoryIndex = 0;

            // Initialize journal filename for non-memory journals
            if (!IsMemoryJournal)
            {
                _journalFilename = _databaseFilename + "-journal";
            }

            _header = new JournalHeader(4096, 0, 0, 0); // Default header
        }

        /// <summary>
        /// Opens the journal for reading
        /// </summary>
        /// <param name="memoryRecords">Optional memory records for MEMORY journal</param>
        /// <returns>True if opened successfully</returns>
        public async Task<bool> OpenAsync(List<JournalRecord>? memoryRecords = null)
        {
            ThrowIfDisposed();

            if (IsOpen)
                return true;

            await _ioSemaphore.WaitAsync();
            try
            {
                _readLock.EnterWriteLock();
                try
                {
                    if (IsOpen) // Double-check
                        return true;

                    _isOpen = true;

                    if (IsMemoryJournal)
                    {
                        // Initialize memory journal reader
                        _memoryRecords = memoryRecords ?? new List<JournalRecord>();
                        _currentMemoryIndex = 0;
                        _recordsRead = 0;
                        return true;
                    }
                    else
                    {
                        // Open file-based journal
                        return await OpenFileJournalAsync();
                    }
                }
                finally
                {
                    _readLock.ExitWriteLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Reads the next record from the journal
        /// </summary>
        /// <returns>Next journal record or null if no more records</returns>
        public async Task<JournalRecord?> ReadNextRecordAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal reader is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                _readLock.EnterUpgradeableReadLock();
                try
                {
                    if (IsMemoryJournal)
                    {
                        return ReadNextMemoryRecord();
                    }
                    else
                    {
                        _readLock.EnterWriteLock();
                        try
                        {
                            return await ReadNextFileRecordAsync();
                        }
                        finally
                        {
                            _readLock.ExitWriteLock();
                        }
                    }
                }
                finally
                {
                    _readLock.ExitUpgradeableReadLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Reads all records from the journal
        /// </summary>
        /// <returns>All journal records</returns>
        public async Task<List<JournalRecord>> ReadAllRecordsAsync()
        {
            ThrowIfDisposed();

            var records = new List<JournalRecord>();
            JournalRecord? record;

            while ((record = await ReadNextRecordAsync()) != null)
            {
                records.Add(record);
            }

            return records;
        }

        /// <summary>
        /// Reads page data for a specific page number from the journal
        /// </summary>
        /// <param name="pageNumber">The page number to find</param>
        /// <returns>Page data or null if not found</returns>
        public async Task<ReadOnlyMemory<byte>?> ReadPageAsync(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal reader is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                if (IsMemoryJournal)
                {
                    return ReadPageFromMemory(pageNumber);
                }
                else
                {
                    return await ReadPageFromFileAsync(pageNumber);
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Performs rollback using the journal
        /// </summary>
        /// <param name="databaseFile">The database file to rollback to</param>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackAsync(string databaseFile)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal reader is not open");

            if (!File.Exists(databaseFile))
                throw new FileNotFoundException("Database file not found", databaseFile);

            await _ioSemaphore.WaitAsync();
            try
            {
                _readLock.EnterWriteLock();
                try
                {
                    if (IsMemoryJournal)
                    {
                        return await RollbackFromMemoryAsync(databaseFile);
                    }
                    else
                    {
                        return await RollbackFromFileAsync(databaseFile);
                    }
                }
                finally
                {
                    _readLock.ExitWriteLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Checks if the journal contains a specific page
        /// </summary>
        /// <param name="pageNumber">The page number to check</param>
        /// <returns>True if the page exists in the journal</returns>
        public async Task<bool> ContainsPageAsync(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal reader is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                if (IsMemoryJournal)
                {
                    return ContainsPageInMemory(pageNumber);
                }
                else
                {
                    return await ContainsPageInFileAsync(pageNumber);
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Validates the journal integrity
        /// </summary>
        /// <returns>True if the journal is valid</returns>
        public async Task<bool> ValidateJournalAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                return false;

            await _ioSemaphore.WaitAsync();
            try
            {
                if (IsMemoryJournal)
                {
                    return ValidateMemoryJournal();
                }
                else
                {
                    return await ValidateFileJournalAsync();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Gets journal statistics
        /// </summary>
        /// <returns>Journal statistics</returns>
        public (uint recordsRead, ulong bytesRead, ulong rollbackOperations) GetStatistics()
        {
            ThrowIfDisposed();

            return (_recordsRead, _bytesRead, _rollbackOperations);
        }

        /// <summary>
        /// Closes the journal reader
        /// </summary>
        public void Close()
        {
            if (_journalStream != null)
            {
                try
                {
                    _journalStream.Dispose();
                }
                catch
                {
                    // Ignore disposal errors
                }
                _journalStream = null;
            }

            _memoryRecords = null;
            _isOpen = false;
        }

        /// <summary>
        /// Reads the next record from memory journal
        /// </summary>
        private JournalRecord? ReadNextMemoryRecord()
        {
            if (_memoryRecords == null || _currentMemoryIndex >= _memoryRecords.Count)
                return null;

            var record = _memoryRecords[_currentMemoryIndex];
            _currentMemoryIndex++;
            _recordsRead++;
            _bytesRead += (ulong)record.Size;
            _lastAccess = DateTime.UtcNow;

            return record;
        }

        /// <summary>
        /// Reads the next record from file journal
        /// </summary>
        private async Task<JournalRecord?> ReadNextFileRecordAsync()
        {
            if (_journalStream == null || _journalStream.Position >= _journalStream.Length)
                return null;

            try
            {
                var startPosition = _journalStream.Position;

                // Read record header
                var headerBytes = new byte[JournalConstants.JournalRecordHeaderSize];
                var read = await _journalStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                if (read < JournalConstants.JournalRecordHeaderSize)
                    return null; // End of journal or incomplete record

                var recordHeader = JournalRecordHeader.FromBytes(headerBytes);

                // Check for commit record (page number 0)
                if (recordHeader.PageNumber == 0)
                {
                    return new JournalRecord(
                        Pgno.None,
                        JournalRecordType.Commit,
                        null,
                        startPosition,
                        JournalConstants.JournalRecordHeaderSize,
                        (recordHeader.Checksum1, recordHeader.Checksum2)
                    );
                }

                // Read page data
                var pageData = new byte[_header.PageSize];
                read = await _journalStream.ReadAsync(pageData, 0, pageData.Length);

                if (read < _header.PageSize)
                    return null; // Incomplete page data

                var record = new JournalRecord(
                    (Pgno)recordHeader.PageNumber,
                    JournalRecordType.PageData,
                    pageData,
                    startPosition,
                    JournalConstants.JournalRecordHeaderSize + pageData.Length,
                    (recordHeader.Checksum1, recordHeader.Checksum2)
                );

                _recordsRead++;
                _bytesRead += (ulong)record.Size;
                _lastAccess = DateTime.UtcNow;

                return record;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Reads page data from memory journal
        /// </summary>
        private ReadOnlyMemory<byte>? ReadPageFromMemory(Pgno pageNumber)
        {
            if (_memoryRecords == null) return null;

            // Find the most recent record for this page
            for (int i = _memoryRecords.Count - 1; i >= 0; i--)
            {
                var record = _memoryRecords[i];
                if (record.PageNumber == pageNumber && record.IsPageRecord && record.HasData)
                {
                    return record.PageData;
                }
            }

            return null;
        }

        /// <summary>
        /// Reads page data from file journal
        /// </summary>
        private async Task<ReadOnlyMemory<byte>?> ReadPageFromFileAsync(Pgno pageNumber)
        {
            if (_journalStream == null) return null;

            try
            {
                // Scan through the journal to find the page
                long position = JournalConstants.JournalHeaderSize;

                while (position < _journalStream.Length)
                {
                    _journalStream.Seek(position, SeekOrigin.Begin);

                    // Read record header
                    var headerBytes = new byte[JournalConstants.JournalRecordHeaderSize];
                    var read = await _journalStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                    if (read < JournalConstants.JournalRecordHeaderSize)
                        break;

                    var recordHeader = JournalRecordHeader.FromBytes(headerBytes);

                    if (recordHeader.PageNumber == pageNumber)
                    {
                        // Found the page, read its data
                        var pageData = new byte[_header.PageSize];
                        read = await _journalStream.ReadAsync(pageData, 0, pageData.Length);

                        if (read == _header.PageSize)
                        {
                            _bytesRead += (ulong)(JournalConstants.JournalRecordHeaderSize + pageData.Length);
                            _lastAccess = DateTime.UtcNow;
                            return pageData;
                        }
                    }

                    // Move to next record
                    position += JournalConstants.JournalRecordHeaderSize + _header.PageSize;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Performs rollback from memory journal
        /// </summary>
        private async Task<bool> RollbackFromMemoryAsync(string databaseFile)
        {
            if (_memoryRecords == null) return false;

            try
            {
                // Process records in reverse order (LIFO for rollback)
                using var dbStream = new FileStream(databaseFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

                for (int i = _memoryRecords.Count - 1; i >= 0; i--)
                {
                    var record = _memoryRecords[i];

                    if (record.IsPageRecord && record.HasData && record.PageNumber.IsValid)
                    {
                        // Write page back to database
                        var offset = (long)(record.PageNumber - 1) * _header.PageSize;
                        dbStream.Seek(offset, SeekOrigin.Begin);
                        await dbStream.WriteAsync(record.PageData!.Value.ToArray(), 0, record.PageData!.Value.Length);
                    }
                    else if (record.RecordType == JournalRecordType.Rollback)
                    {
                        break; // Stop at rollback marker
                    }
                }

                await dbStream.FlushAsync();
                Interlocked.Increment(ref _rollbackOperations);
                _lastAccess = DateTime.UtcNow;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Performs rollback from file journal
        /// </summary>
        private async Task<bool> RollbackFromFileAsync(string databaseFile)
        {
            if (_journalStream == null) return false;

            try
            {
                using var dbStream = new FileStream(databaseFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

                // Read all journal records first
                var records = new List<JournalRecord>();
                var record = await ReadNextFileRecordAsync();

                while (record != null)
                {
                    records.Add(record.Value);
                    record = await ReadNextFileRecordAsync();
                }

                // Process records in reverse order for rollback
                for (int i = records.Count - 1; i >= 0; i--)
                {
                    var currentRecord = records[i];

                    if (currentRecord.IsPageRecord && currentRecord.HasData && currentRecord.PageNumber.IsValid)
                    {
                        // Write page back to database
                        var offset = (long)(currentRecord.PageNumber - 1) * _header.PageSize;
                        dbStream.Seek(offset, SeekOrigin.Begin);
                        await dbStream.WriteAsync(currentRecord.PageData!.Value.ToArray(), 0, currentRecord.PageData!.Value.Length);
                    }
                    else if (currentRecord.RecordType == JournalRecordType.Rollback)
                    {
                        break; // Stop at rollback marker
                    }
                }

                await dbStream.FlushAsync();
                Interlocked.Increment(ref _rollbackOperations);
                _lastAccess = DateTime.UtcNow;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Checks if memory journal contains a page
        /// </summary>
        private bool ContainsPageInMemory(Pgno pageNumber)
        {
            if (_memoryRecords == null) return false;

            foreach (var record in _memoryRecords)
            {
                if (record.PageNumber == pageNumber && record.IsPageRecord)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Checks if file journal contains a page
        /// </summary>
        private async Task<bool> ContainsPageInFileAsync(Pgno pageNumber)
        {
            if (_journalStream == null) return false;

            try
            {
                var record = await ReadPageFromFileAsync(pageNumber);
                return record.HasValue;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates memory journal integrity
        /// </summary>
        private bool ValidateMemoryJournal()
        {
            if (_memoryRecords == null) return false;

            // Basic validation - check if we have any records
            return _memoryRecords.Count > 0;
        }

        /// <summary>
        /// Validates file journal integrity
        /// </summary>
        private async Task<bool> ValidateFileJournalAsync()
        {
            if (_journalStream == null) return false;

            try
            {
                // Check if file has at least the header
                if (_journalStream.Length < JournalConstants.JournalHeaderSize)
                    return false;

                // Read and validate header
                _journalStream.Seek(0, SeekOrigin.Begin);
                var headerBytes = new byte[JournalConstants.JournalHeaderSize];
                var read = await _journalStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                if (read < JournalConstants.JournalHeaderSize)
                    return false;

                _header = JournalHeader.FromBytes(headerBytes);
                return _header.IsValid;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Opens a file-based journal
        /// </summary>
        private async Task<bool> OpenFileJournalAsync()
        {
            try
            {
                if (!File.Exists(_journalFilename!))
                    return false;

                _journalStream = new FileStream(_journalFilename!, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 65536);

                // Read and validate header
                return await ValidateFileJournalAsync();
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(JournalReader));
        }

        /// <summary>
        /// Disposes the journal reader
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Close();

            _readLock?.Dispose();
            _ioSemaphore?.Dispose();

            _disposed = true;
        }
    }
}