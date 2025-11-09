using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;
using SharpQLite.Transaction.WAL;

namespace SharpQLite.Transaction.Journal
{
    /// <summary>
    /// Journal writer implementation for rollback journal management.
    /// Supports DELETE, MEMORY, and WAL journal modes with high-performance operations.
    /// </summary>
    public sealed class JournalWriter : IDisposable
    {
        private readonly string _databaseFilename;
        private readonly JournalConfiguration _config;
        private readonly object _writeLock;
        private readonly SemaphoreSlim _ioSemaphore;
        private volatile bool _disposed;

        // Journal file management
        private Stream? _journalStream;
        private string? _journalFilename;
        private JournalHeader _header;
        private bool _isOpen;

        // Memory journal support
        private readonly List<JournalRecord> _memoryRecords;
        private long _memoryJournalSize;

        // Tracking
        private uint _recordCount;
        private ulong _bytesWritten;
        private ulong _syncOperations;
        private ulong _checkpointOperations;
        private DateTime _createdAt;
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
        /// Gets the number of records in the journal
        /// </summary>
        public uint RecordCount => _recordCount;

        /// <summary>
        /// Gets the journal file size in bytes (0 for MEMORY journal)
        /// </summary>
        public long JournalFileSize => _journalStream?.Length ?? _memoryJournalSize;

        /// <summary>
        /// Gets the total bytes written
        /// </summary>
        public ulong BytesWritten => _bytesWritten;

        /// <summary>
        /// Gets the number of sync operations performed
        /// </summary>
        public ulong SyncOperations => _syncOperations;

        /// <summary>
        /// Gets whether this is a memory journal
        /// </summary>
        public bool IsMemoryJournal => _config.Mode == Pager.JournalMode.Memory;

        /// <summary>
        /// Gets whether this is a WAL journal
        /// </summary>
        public bool IsWalJournal => _config.Mode == Pager.JournalMode.Wal;

        /// <summary>
        /// Initializes a new journal writer
        /// </summary>
        /// <param name="databaseFilename">The database filename</param>
        /// <param name="config">Journal configuration</param>
        public JournalWriter(string databaseFilename, JournalConfiguration? config = null)
        {
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));
            _config = config ?? JournalConfiguration.Default;
            _config.Validate();

            _writeLock = new object();
            _ioSemaphore = new SemaphoreSlim(Environment.ProcessorCount, Environment.ProcessorCount);
            _memoryRecords = new List<JournalRecord>();

            _recordCount = 0;
            _bytesWritten = 0;
            _syncOperations = 0;
            _checkpointOperations = 0;
            _memoryJournalSize = 0;
            _createdAt = DateTime.UtcNow;
            _lastAccess = DateTime.UtcNow;

            // Initialize journal filename for non-memory journals
            if (!IsMemoryJournal)
            {
                _journalFilename = _databaseFilename + "-journal";
            }

            _header = new JournalHeader(4096, 0, 0, 0); // Default header
        }

        /// <summary>
        /// Opens the journal for writing
        /// </summary>
        /// <param name="pageSize">The database page size</param>
        /// <param name="databaseSize">The initial database size</param>
        /// <returns>True if opened successfully</returns>
        public async Task<bool> OpenAsync(int pageSize, uint databaseSize)
        {
            ThrowIfDisposed();

            if (IsOpen)
                return true;

            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    if (IsOpen) // Double-check
                        return true;

                    _isOpen = true;

                    // Create journal header
                    _header = new JournalHeader((uint)pageSize, databaseSize, GenerateSalt(), GenerateSalt());

                    if (IsMemoryJournal)
                    {
                        // Initialize memory journal
                        _memoryRecords.Clear();
                        _memoryJournalSize = 0;
                        _recordCount = 0;
                    }
                    else
                    {
                        // Open file-based journal
                        return OpenFileJournal().GetAwaiter().GetResult();
                    }

                    return true;
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Writes a page to the journal
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="pageData">The original page data</param>
        /// <returns>True if written successfully</returns>
        public async Task<bool> WritePageAsync(Pgno pageNumber, ReadOnlyMemory<byte> pageData)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal is not open");

            if (!pageNumber.IsValid)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));

            if (pageData.Length != _header.PageSize)
                throw new ArgumentException($"Page data must be {_header.PageSize} bytes", nameof(pageData));

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    return WritePageInternal(pageNumber, pageData).GetAwaiter().GetResult();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Writes multiple pages to the journal in a batch
        /// </summary>
        /// <param name="pages">The pages to write</param>
        /// <returns>True if all pages were written successfully</returns>
        public async Task<bool> WritePagesAsync(IEnumerable<(Pgno pageNumber, ReadOnlyMemory<byte> pageData)> pages)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    foreach (var (pageNumber, pageData) in pages)
                    {
                        if (!WritePageInternal(pageNumber, pageData).GetAwaiter().GetResult())
                            return false;
                    }
                    return true;
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Writes a commit record to the journal
        /// </summary>
        /// <returns>True if written successfully</returns>
        public async Task<bool> WriteCommitAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    return WriteCommitInternal().GetAwaiter().GetResult();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Syncs the journal to disk (ensures durability)
        /// </summary>
        /// <returns>True if synced successfully</returns>
        public async Task<bool> SyncAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal is not open");

            if (IsMemoryJournal)
                return true; // Memory journal doesn't need syncing

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    if (_journalStream != null)
                    {
                        await _journalStream.FlushAsync();
                        Interlocked.Increment(ref _syncOperations);
                        _lastAccess = DateTime.UtcNow;
                        return true;
                    }
                    return false;
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Truncates the journal (removes all records)
        /// </summary>
        /// <returns>True if truncated successfully</returns>
        public async Task<bool> TruncateAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("Journal is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    if (IsMemoryJournal)
                    {
                        _memoryRecords.Clear();
                        _memoryJournalSize = 0;
                        _recordCount = 0;
                        return true;
                    }
                    else
                    {
                        if (_journalStream != null)
                        {
                            _journalStream.SetLength(0);
                            _journalStream.Seek(0, SeekOrigin.Begin);

                            // Rewrite header
                            var headerBytes = _header.ToBytes();
                            _journalStream.Write(headerBytes, 0, headerBytes.Length);

                            _recordCount = 0;
                            return true;
                        }
                    }
                    return false;
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Closes the journal
        /// </summary>
        public void Close()
        {
            if (_journalStream != null)
            {
                try
                {
                    _journalStream.Flush();
                    _journalStream.Dispose();
                }
                catch
                {
                    // Ignore disposal errors
                }
                _journalStream = null;
            }

            _isOpen = false;
        }

        /// <summary>
        /// Gets journal statistics
        /// </summary>
        /// <returns>Journal statistics</returns>
        public JournalStatistics GetStatistics()
        {
            ThrowIfDisposed();

            return new JournalStatistics(
                _recordCount,
                0, // Pages read - tracked by JournalReader
                _syncOperations,
                _checkpointOperations,
                0, // Rollback operations - tracked by JournalReader
                JournalFileSize,
                _recordCount,
                _bytesWritten,
                0, // Bytes read - tracked by JournalReader
                _createdAt,
                _lastAccess
            );
        }

        /// <summary>
        /// Internal method to write a page (must be called with lock held)
        /// </summary>
        private async Task<bool> WritePageInternal(Pgno pageNumber, ReadOnlyMemory<byte> pageData)
        {
            try
            {
                // Calculate checksum for page data
                var checksum = CalculatePageChecksum(pageData.Span);

                if (IsMemoryJournal)
                {
                    // Write to memory journal
                    var record = new JournalRecord(
                        pageNumber,
                        JournalRecordType.PageData,
                        pageData,
                        _memoryJournalSize,
                        pageData.Length + JournalConstants.JournalRecordHeaderSize,
                        checksum
                    );

                    _memoryRecords.Add(record);
                    _memoryJournalSize += record.Size;
                    _recordCount++;
                    _bytesWritten += (ulong)record.Size;
                    _lastAccess = DateTime.UtcNow;

                    return true;
                }
                else
                {
                    // Write to file journal
                    return await WritePageToFileAsync(pageNumber, pageData, checksum);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Writes a page to the file journal
        /// </summary>
        private async Task<bool> WritePageToFileAsync(Pgno pageNumber, ReadOnlyMemory<byte> pageData, (uint, uint) checksum)
        {
            if (_journalStream == null) return false;

            try
            {
                // Create record header
                var recordHeader = new JournalRecordHeader(pageNumber, checksum.Item1, checksum.Item2);
                var headerBytes = recordHeader.ToBytes();

                // Write to journal
                var position = _journalStream.Seek(0, SeekOrigin.End);
                await _journalStream.WriteAsync(headerBytes, 0, headerBytes.Length);
                await _journalStream.WriteAsync(pageData.ToArray(), 0, pageData.Length);

                // Periodic sync based on configuration
                if ((_recordCount + 1) % _config.SyncPointInterval == 0 ||
                    _config.SyncMode == JournalSyncMode.Extra)
                {
                    await _journalStream.FlushAsync();
                    Interlocked.Increment(ref _syncOperations);
                }

                _recordCount++;
                _bytesWritten += (ulong)(headerBytes.Length + pageData.Length);
                _lastAccess = DateTime.UtcNow;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Internal method to write commit record (must be called with lock held)
        /// </summary>
        private async Task<bool> WriteCommitInternal()
        {
            try
            {
                if (IsMemoryJournal)
                {
                    // For memory journal, just mark the last record as a commit
                    if (_memoryRecords.Count > 0)
                    {
                        var lastRecord = _memoryRecords[^1];
                        _memoryRecords[^1] = new JournalRecord(
                            lastRecord.PageNumber,
                            JournalRecordType.Commit,
                            lastRecord.PageData,
                            lastRecord.Offset,
                            lastRecord.Size,
                            lastRecord.Checksum
                        );
                    }
                    return true;
                }
                else
                {
                    // Write commit record to file journal
                    if (_journalStream != null)
                    {
                        // SQLite uses a special 0 page number for commit records
                        var commitHeader = new JournalRecordHeader(0, 0, 0);
                        var headerBytes = commitHeader.ToBytes();

                        await _journalStream.WriteAsync(headerBytes, 0, headerBytes.Length);
                        await _journalStream.FlushAsync();

                        Interlocked.Increment(ref _syncOperations);
                        _lastAccess = DateTime.UtcNow;

                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Opens a file-based journal
        /// </summary>
        private async Task<bool> OpenFileJournal()
        {
            try
            {
                // Open journal file
                var mode = _config.Mode switch
                {
                    Pager.JournalMode.Delete => FileMode.Create,
                    Pager.JournalMode.Truncate => FileMode.OpenOrCreate,
                    Pager.JournalMode.Persist => FileMode.OpenOrCreate,
                    _ => FileMode.Create
                };

                _journalStream = new FileStream(_journalFilename!, mode, FileAccess.ReadWrite, FileShare.None, bufferSize: 65536);

                // Write journal header
                var headerBytes = _header.ToBytes();
                _journalStream.Write(headerBytes, 0, headerBytes.Length);
                await _journalStream.FlushAsync();

                _recordCount = 0;
                _bytesWritten = (ulong)headerBytes.Length;
                _lastAccess = DateTime.UtcNow;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Calculates checksum for page data
        /// </summary>
        private (uint, uint) CalculatePageChecksum(ReadOnlySpan<byte> pageData)
        {
            // Use a simple checksum algorithm for demonstration
            // In a real implementation, use SQLite's checksum algorithm
            uint checksum1 = 0;
            uint checksum2 = 0;

            for (int i = 0; i < pageData.Length; i += 4)
            {
                uint value = 0;
                if (i + 4 <= pageData.Length)
                {
                    value = BitConverter.ToUInt32(pageData[i..]);
                }
                else
                {
                    // Handle partial word at the end
                    var remaining = pageData.Length - i;
                    var bytes = new byte[4];
                    pageData[i..].CopyTo(bytes);
                    value = BitConverter.ToUInt32(bytes);
                }

                checksum1 += value;
                checksum2 ^= value;
            }

            return (checksum1, checksum2);
        }

        /// <summary>
        /// Generates a random salt value
        /// </summary>
        private uint GenerateSalt()
        {
            return (uint)Random.Shared.NextInt64(1, uint.MaxValue);
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(JournalWriter));
        }

        /// <summary>
        /// Disposes the journal writer
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Close();

            _writeLock?.Dispose();
            _ioSemaphore?.Dispose();
            _memoryRecords.Clear();

            _disposed = true;
        }
    }
}