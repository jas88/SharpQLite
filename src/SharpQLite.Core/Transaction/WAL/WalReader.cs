using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Transaction.WAL
{
    /// <summary>
    /// WAL (Write-Ahead Logging) reader implementation.
    /// Provides concurrent read access to WAL files with snapshot isolation.
    /// </summary>
    public sealed class WalReader : IDisposable
    {
        private readonly string _databaseFilename;
        private readonly string _walFilename;
        private readonly int _pageSize;
        private readonly ConcurrentDictionary<int, WalReaderInfo> _activeReaders;
        private readonly ReaderWriterLockSlim _indexLock;
        private readonly SemaphoreSlim _ioSemaphore;
        private volatile bool _disposed;

        // WAL file access
        private FileStream? _walStream;
        private WalHeader _header;
        private List<WalFrame> _frameIndex;
        private uint _maxFrame;
        private uint _salt1;
        private uint _salt2;
        private long _lastIndexRefresh;

        // Reader management
        private int _nextReaderId;
        private volatile bool _walChanged;

        /// <summary>
        /// Gets the database filename
        /// </summary>
        public string DatabaseFilename => _databaseFilename;

        /// <summary>
        /// Gets the WAL filename
        /// </summary>
        public string WalFilename => _walFilename;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public int PageSize => _pageSize;

        /// <summary>
        /// Gets the maximum frame number available
        /// </summary>
        public uint MaxFrame => _maxFrame;

        /// <summary>
        /// Gets the number of active readers
        /// </summary>
        public int ActiveReaderCount => _activeReaders.Count;

        /// <summary>
        /// Gets whether the WAL reader is open
        /// </summary>
        public bool IsOpen => _walStream != null && !_disposed;

        /// <summary>
        /// Gets the WAL file size in bytes
        /// </summary>
        public long WalFileSize => _walStream?.Length ?? 0;

        /// <summary>
        /// Gets the number of indexed frames
        /// </summary>
        public int IndexedFrameCount => _frameIndex?.Count ?? 0;

        /// <summary>
        /// Internal reader information
        /// </summary>
        private sealed class WalReaderInfo
        {
            public int Id { get; }
            public uint MaxFrame { get; set; }
            public long ReadMark { get; set; }
            public DateTime StartTime { get; }
            public string Description { get; }

            public WalReaderInfo(int id, uint maxFrame, string description = "")
            {
                Id = id;
                MaxFrame = maxFrame;
                ReadMark = DateTime.UtcNow.Ticks;
                StartTime = DateTime.UtcNow;
                Description = description ?? string.Empty;
            }

            public TimeSpan Age => DateTime.UtcNow - StartTime;
        }

        /// <summary>
        /// Initializes a new WAL reader
        /// </summary>
        /// <param name="databaseFilename">The database filename</param>
        /// <param name="pageSize">The page size</param>
        public WalReader(string databaseFilename, int pageSize)
        {
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));
            _walFilename = databaseFilename + "-wal";
            _pageSize = pageSize;

            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            _activeReaders = new ConcurrentDictionary<int, WalReaderInfo>();
            _indexLock = new ReaderWriterLockSlim();
            _ioSemaphore = new SemaphoreSlim(Environment.ProcessorCount, Environment.ProcessorCount);
            _frameIndex = new List<WalFrame>();

            _maxFrame = 0;
            _salt1 = 0;
            _salt2 = 0;
            _lastIndexRefresh = 0;
            _nextReaderId = 1;
            _walChanged = false;

            _header = WalHeader.CreateEmpty((uint)pageSize);
        }

        /// <summary>
        /// Opens the WAL file for reading
        /// </summary>
        /// <returns>True if opened successfully</returns>
        public async Task<bool> OpenAsync()
        {
            ThrowIfDisposed();

            if (IsOpen)
                return true;

            try
            {
                _walStream = new FileStream(_walFilename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 65536);

                // Load WAL header
                if (!await LoadHeaderAsync())
                {
                    Close();
                    return false;
                }

                // Build initial frame index
                await RefreshFrameIndexAsync();

                return true;
            }
            catch
            {
                Close();
                return false;
            }
        }

        /// <summary>
        /// Begins a new read transaction (creates a reader)
        /// </summary>
        /// <param name="description">Optional description for the reader</param>
        /// <returns>Reader ID or -1 if failed</returns>
        public int BeginReadTransaction(string description = "")
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL reader is not open");

            _indexLock.EnterReadLock();
            try
            {
                var readerId = Interlocked.Increment(ref _nextReaderId);
                var readerInfo = new WalReaderInfo(readerId, _maxFrame, description);

                if (_activeReaders.TryAdd(readerId, readerInfo))
                {
                    return readerId;
                }

                return -1;
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Ends a read transaction (removes a reader)
        /// </summary>
        /// <param name="readerId">The reader ID to end</param>
        /// <returns>True if the reader was removed</returns>
        public bool EndReadTransaction(int readerId)
        {
            ThrowIfDisposed();

            return _activeReaders.TryRemove(readerId, out _);
        }

        /// <summary>
        /// Reads a page from the WAL if available
        /// </summary>
        /// <param name="readerId">The reader ID</param>
        /// <param name="pageNumber">The page number to read</param>
        /// <returns>Page data or null if not found in WAL</returns>
        public async Task<ReadOnlyMemory<byte>?> ReadPageAsync(int readerId, Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL reader is not open");

            if (!_activeReaders.TryGetValue(readerId, out var readerInfo))
                throw new ArgumentException($"Invalid reader ID: {readerId}", nameof(readerId));

            if (!pageNumber.IsValid)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));

            await _ioSemaphore.WaitAsync();
            try
            {
                _indexLock.EnterReadLock();
                try
                {
                    // Find the most recent frame for this page within the reader's visible range
                    WalFrame? targetFrame = null;

                    for (int i = _frameIndex.Count - 1; i >= 0; i--)
                    {
                        var frame = _frameIndex[i];
                        if (frame.FrameNumber <= readerInfo.MaxFrame && frame.PageNumber == pageNumber)
                        {
                            targetFrame = frame;
                            break;
                        }
                    }

                    if (targetFrame == null)
                        return null;

                    // Read the frame data
                    return await ReadFrameDataAsync(targetFrame.Value);
                }
                finally
                {
                    _indexLock.ExitReadLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Checks if a page is modified in the WAL
        /// </summary>
        /// <param name="readerId">The reader ID</param>
        /// <param name="pageNumber">The page number to check</param>
        /// <returns>True if the page is modified in the visible WAL frames</returns>
        public bool IsPageModified(int readerId, Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL reader is not open");

            if (!_activeReaders.TryGetValue(readerId, out var readerInfo))
                throw new ArgumentException($"Invalid reader ID: {readerId}", nameof(readerId));

            if (!pageNumber.IsValid)
                return false;

            _indexLock.EnterReadLock();
            try
            {
                foreach (var frame in _frameIndex)
                {
                    if (frame.FrameNumber <= readerInfo.MaxFrame && frame.PageNumber == pageNumber)
                    {
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets the database size visible to a reader
        /// </summary>
        /// <param name="readerId">The reader ID</param>
        /// <returns>Database size or null if reader not found</returns>
        public uint? GetReaderDatabaseSize(int readerId)
        {
            ThrowIfDisposed();

            if (!_activeReaders.TryGetValue(readerId, out var readerInfo))
                return null;

            _indexLock.EnterReadLock();
            try
            {
                uint dbSize = 0;

                // Find the maximum database size in visible frames
                foreach (var frame in _frameIndex)
                {
                    if (frame.FrameNumber <= readerInfo.MaxFrame)
                    {
                        dbSize = Math.Max(dbSize, frame.DatabaseSize);
                    }
                }

                return dbSize;
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Refreshes the frame index to detect new frames
        /// </summary>
        /// <returns>True if new frames were detected</returns>
        public async Task<bool> RefreshIndexAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL reader is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                _indexLock.EnterWriteLock();
                try
                {
                    return await RefreshFrameIndexAsync();
                }
                finally
                {
                    _indexLock.ExitWriteLock();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Gets information about active readers
        /// </summary>
        /// <returns>List of active reader information</returns>
        public List<(int id, uint maxFrame, TimeSpan age, string description)> GetActiveReaders()
        {
            ThrowIfDisposed();

            var readers = new List<(int, uint, TimeSpan, string)>();

            foreach (var kvp in _activeReaders)
            {
                var reader = kvp.Value;
                readers.Add((reader.Id, reader.MaxFrame, reader.Age, reader.Description));
            }

            return readers;
        }

        /// <summary>
        /// Cleanup old readers that have been active too long
        /// </summary>
        /// <param name="maxAge">Maximum age for readers</param>
        /// <returns>Number of readers cleaned up</returns>
        public int CleanupOldReaders(TimeSpan maxAge)
        {
            ThrowIfDisposed();

            var readersToRemove = new List<int>();
            var cutoffTime = DateTime.UtcNow - maxAge;

            foreach (var kvp in _activeReaders)
            {
                if (kvp.Value.StartTime < cutoffTime)
                {
                    readersToRemove.Add(kvp.Key);
                }
            }

            foreach (var id in readersToRemove)
            {
                _activeReaders.TryRemove(id, out _);
            }

            return readersToRemove.Count;
        }

        /// <summary>
        /// Checks if the WAL has been modified since the last index refresh
        /// </summary>
        /// <returns>True if WAL has been modified</returns>
        public bool HasWalChanged()
        {
            ThrowIfDisposed();

            if (!IsOpen || _walStream == null)
                return false;

            try
            {
                var currentSize = _walStream.Length;
                var currentLastWrite = File.GetLastWriteTimeUtc(_walFilename);

                // Simple heuristic: if file size or last write time changed, WAL might be modified
                return currentSize > (_maxFrame * (_pageSize + WalConstants.WalFrameHeaderSize) + WalConstants.WalHeaderSize) ||
                       currentLastWrite > DateTime.FromBinary(_lastIndexRefresh);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Closes the WAL reader
        /// </summary>
        public void Close()
        {
            if (_walStream != null)
            {
                try
                {
                    _walStream.Dispose();
                }
                catch
                {
                    // Ignore disposal errors
                }
                _walStream = null;
            }

            _activeReaders.Clear();
        }

        /// <summary>
        /// Reads frame data from the WAL file
        /// </summary>
        private async Task<ReadOnlyMemory<byte>?> ReadFrameDataAsync(WalFrame frame)
        {
            if (_walStream == null) return null;

            try
            {
                var frameDataOffset = frame.Offset + WalConstants.WalFrameHeaderSize;
                var buffer = new byte[_pageSize];

                _walStream.Seek(frameDataOffset, SeekOrigin.Begin);
                var read = await _walStream.ReadAsync(buffer, 0, buffer.Length);

                if (read != _pageSize)
                    return null;

                // Verify frame data integrity using checksum
                var frameDataSpan = buffer.AsSpan();
                var previousChecksum1 = 0u;
                var previousChecksum2 = 0u;

                if (frame.FrameNumber > 1 && _frameIndex.Count > 0)
                {
                    var previousFrameIndex = (int)(frame.FrameNumber - 2);
                    if (previousFrameIndex >= 0 && previousFrameIndex < _frameIndex.Count)
                    {
                        var previousFrame = _frameIndex[previousFrameIndex];
                        previousChecksum1 = previousFrame.Header.Checksum1;
                        previousChecksum2 = previousFrame.Header.Checksum2;
                    }
                }

                if (!WalChecksum.VerifyFrameIntegrity(frame.Header, frameDataSpan, previousChecksum1, previousChecksum2))
                {
                    return null; // Corrupted frame
                }

                return buffer;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Loads the WAL header
        /// </summary>
        private async Task<bool> LoadHeaderAsync()
        {
            if (_walStream == null) return false;

            try
            {
                if (_walStream.Length < WalConstants.WalHeaderSize)
                    return false;

                _walStream.Seek(0, SeekOrigin.Begin);
                var headerBytes = new byte[WalConstants.WalHeaderSize];
                var read = await _walStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                if (read < WalConstants.WalHeaderSize)
                    return false;

                _header = WalHeader.FromBytes(headerBytes);

                if (!_header.IsValid || _header.PageSize != _pageSize)
                    return false;

                _salt1 = _header.Salt1;
                _salt2 = _header.Salt2;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Refreshes the frame index from the WAL file
        /// </summary>
        private async Task<bool> RefreshFrameIndexAsync()
        {
            if (_walStream == null) return false;

            try
            {
                if (_walStream.Length <= WalConstants.WalHeaderSize)
                {
                    _frameIndex.Clear();
                    _maxFrame = 0;
                    _lastIndexRefresh = DateTime.UtcNow.Ticks;
                    return false;
                }

                // Check if we need to rebuild the entire index or just add new frames
                bool newFramesDetected = false;
                long expectedSize = WalConstants.WalHeaderSize + _maxFrame * (_pageSize + WalConstants.WalFrameHeaderSize);

                if (_walStream.Length > expectedSize)
                {
                    // New frames have been added
                    newFramesDetected = true;
                    long position = expectedSize;

                    while (position + WalConstants.WalFrameHeaderSize <= _walStream.Length)
                    {
                        _walStream.Seek(position, SeekOrigin.Begin);

                        // Read frame header
                        var headerBytes = new byte[WalConstants.WalFrameHeaderSize];
                        var read = await _walStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                        if (read < WalConstants.WalFrameHeaderSize)
                            break;

                        var frameHeader = WalFrameHeader.FromBytes(headerBytes);

                        // Verify frame integrity
                        if (!VerifyFrameIntegrity(frameHeader))
                            break;

                        _maxFrame++;

                        // Add to index
                        var walFrame = new WalFrame(_maxFrame, (Pgno)frameHeader.PageNumber, frameHeader.DatabaseSize, position, frameHeader);
                        _frameIndex.Add(walFrame);

                        // Update salt values
                        _salt1 = frameHeader.Salt1;
                        _salt2 = frameHeader.Salt2;

                        // Move to next frame
                        position += _pageSize + WalConstants.WalFrameHeaderSize;
                    }
                }
                else if (_walStream.Length < expectedSize)
                {
                    // WAL file was truncated - rebuild entire index
                    _frameIndex.Clear();
                    _maxFrame = 0;
                    return await RebuildFullIndexAsync();
                }

                _lastIndexRefresh = DateTime.UtcNow.Ticks;
                return newFramesDetected;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Rebuilds the entire frame index from scratch
        /// </summary>
        private async Task<bool> RebuildFullIndexAsync()
        {
            if (_walStream == null) return false;

            try
            {
                _frameIndex.Clear();
                _maxFrame = 0;

                long position = WalConstants.WalHeaderSize;

                while (position + WalConstants.WalFrameHeaderSize <= _walStream.Length)
                {
                    _walStream.Seek(position, SeekOrigin.Begin);

                    // Read frame header
                    var headerBytes = new byte[WalConstants.WalFrameHeaderSize];
                    var read = await _walStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                    if (read < WalConstants.WalFrameHeaderSize)
                        break;

                    var frameHeader = WalFrameHeader.FromBytes(headerBytes);

                    // Verify frame integrity
                    if (!VerifyFrameIntegrity(frameHeader))
                        break;

                    _maxFrame++;

                    // Add to index
                    var walFrame = new WalFrame(_maxFrame, (Pgno)frameHeader.PageNumber, frameHeader.DatabaseSize, position, frameHeader);
                    _frameIndex.Add(walFrame);

                    // Move to next frame
                    position += _pageSize + WalConstants.WalFrameHeaderSize;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Verifies frame integrity and continuity
        /// </summary>
        private bool VerifyFrameIntegrity(WalFrameHeader frameHeader)
        {
            // Verify salt continuity
            if (_maxFrame == 0)
            {
                // First frame - check against header
                return frameHeader.Salt1 == _salt1 && frameHeader.Salt2 == _salt2;
            }
            else if (_frameIndex.Count > 0)
            {
                // Check against previous frame
                var previousFrame = _frameIndex[^1];
                return frameHeader.Salt1 == previousFrame.Header.Salt1 &&
                       frameHeader.Salt2 == previousFrame.Header.Salt2;
            }

            return true;
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(WalReader));
        }

        /// <summary>
        /// Disposes the WAL reader
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Close();

            _indexLock?.Dispose();
            _ioSemaphore?.Dispose();
            _frameIndex.Clear();

            _disposed = true;
        }
    }
}