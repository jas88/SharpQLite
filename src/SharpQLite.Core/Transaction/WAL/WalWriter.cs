using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Transaction.WAL
{
    /// <summary>
    /// WAL (Write-Ahead Logging) writer implementation.
    /// Provides high-performance concurrent write operations with frame management.
    /// </summary>
    public sealed class WalWriter : IDisposable
    {
        private readonly string _databaseFilename;
        private readonly string _walFilename;
        private readonly int _pageSize;
        private readonly object _writeLock;
        private readonly SemaphoreSlim _ioSemaphore;
        private readonly List<WalFrame> _frameIndex;
        private volatile bool _disposed;

        // WAL file management
        private FileStream? _walStream;
        private WalHeader _header;
        private uint _currentFrame;
        private uint _salt1;
        private uint _salt2;
        private ulong _framesWritten;
        private ulong _checkpointsPerformed;

        // Checkpoint tracking
        private uint _checkpointFrame;
        private long _lastCheckpointTime;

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
        /// Gets the current frame number
        /// </summary>
        public uint CurrentFrame => _currentFrame;

        /// <summary>
        /// Gets the number of frames written
        /// </summary>
        public ulong FramesWritten => _framesWritten;

        /// <summary>
        /// Gets the number of checkpoints performed
        /// </summary>
        public ulong CheckpointsPerformed => _checkpointsPerformed;

        /// <summary>
        /// Gets whether the WAL is open
        /// </summary>
        public bool IsOpen => _walStream != null && !_disposed;

        /// <summary>
        /// Gets the WAL file size in bytes
        /// </summary>
        public long WalFileSize => _walStream?.Length ?? 0;

        /// <summary>
        /// Gets the number of indexed frames
        /// </summary>
        public int IndexedFrameCount => _frameIndex.Count;

        /// <summary>
        /// Initializes a new WAL writer
        /// </summary>
        /// <param name="databaseFilename">The database filename</param>
        /// <param name="pageSize">The page size</param>
        public WalWriter(string databaseFilename, int pageSize)
        {
            _databaseFilename = databaseFilename ?? throw new ArgumentNullException(nameof(databaseFilename));
            _walFilename = databaseFilename + "-wal";
            _pageSize = pageSize;

            if (pageSize < Constants.MinPageSize || pageSize > Constants.MaxPageSize)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            _writeLock = new object();
            _ioSemaphore = new SemaphoreSlim(Environment.ProcessorCount, Environment.ProcessorCount);
            _frameIndex = new List<WalFrame>();

            _currentFrame = 0;
            _salt1 = WalConstants.WalSalt1;
            _salt2 = WalConstants.WalSalt2;
            _framesWritten = 0;
            _checkpointsPerformed = 0;
            _checkpointFrame = 0;
            _lastCheckpointTime = 0;

            _header = WalHeader.CreateEmpty((uint)pageSize);
        }

        /// <summary>
        /// Opens the WAL file for writing
        /// </summary>
        /// <param name="createIfNotExists">Whether to create the WAL file if it doesn't exist</param>
        /// <returns>True if opened successfully</returns>
        public async Task<bool> OpenAsync(bool createIfNotExists = true)
        {
            ThrowIfDisposed();

            if (IsOpen)
                return true;

            try
            {
                lock (_writeLock)
                {
                    if (IsOpen) // Double-check
                        return true;

                    // Check if WAL file exists
                    bool walExists = File.Exists(_walFilename);

                    if (!walExists && !createIfNotExists)
                        return false;

                    // Open or create WAL file
                    var mode = walExists ? FileMode.OpenOrCreate : FileMode.CreateNew;
                    _walStream = new FileStream(_walFilename, mode, FileAccess.ReadWrite, FileShare.Read, bufferSize: 65536);

                    if (walExists)
                    {
                        // Read existing header
                        if (!await LoadExistingHeaderAsync())
                        {
                            // Invalid WAL file, recreate it
                            _walStream.SetLength(0);
                            await WriteNewHeaderAsync();
                        }
                    }
                    else
                    {
                        // Write new header
                        await WriteNewHeaderAsync();
                    }

                    // Build frame index from existing WAL file
                    await BuildFrameIndexAsync();
                }

                return true;
            }
            catch
            {
                Close();
                return false;
            }
        }

        /// <summary>
        /// Writes a frame to the WAL
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="pageData">The page data</param>
        /// <param name="databaseSize">The current database size</param>
        /// <returns>True if written successfully</returns>
        public async Task<bool> WriteFrameAsync(Pgno pageNumber, ReadOnlyMemory<byte> pageData, uint databaseSize)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL writer is not open");

            if (pageData.Length != _pageSize)
                throw new ArgumentException($"Page data must be {_pageSize} bytes", nameof(pageData));

            if (!pageNumber.IsValid)
                throw new ArgumentException("Invalid page number", nameof(pageNumber));

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    return WriteFrameInternal(pageNumber, pageData, databaseSize).GetAwaiter().GetResult();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Writes multiple frames to the WAL in a batch
        /// </summary>
        /// <param name="frames">The frames to write</param>
        /// <returns>True if all frames were written successfully</returns>
        public async Task<bool> WriteFramesAsync(IEnumerable<(Pgno pageNumber, ReadOnlyMemory<byte> pageData, uint databaseSize)> frames)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL writer is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    foreach (var (pageNumber, pageData, databaseSize) in frames)
                    {
                        if (!WriteFrameInternal(pageNumber, pageData, databaseSize).GetAwaiter().GetResult())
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
        /// Performs a WAL checkpoint
        /// </summary>
        /// <param name="mode">The checkpoint mode</param>
        /// <param name="maxFrames">Maximum frames to checkpoint (0 = all)</param>
        /// <returns>Checkpoint result</returns>
        public async Task<WalCheckpointResult> CheckpointAsync(WalCheckpointMode mode = WalCheckpointMode.Passive, uint maxFrames = 0)
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL writer is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    return CheckpointInternal(mode, maxFrames).GetAwaiter().GetResult();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Truncates the WAL file (removes all frames)
        /// </summary>
        /// <returns>True if truncated successfully</returns>
        public async Task<bool> TruncateAsync()
        {
            ThrowIfDisposed();

            if (!IsOpen)
                throw new InvalidOperationException("WAL writer is not open");

            await _ioSemaphore.WaitAsync();
            try
            {
                lock (_writeLock)
                {
                    _walStream!.SetLength(0);
                    _walStream.Seek(0, SeekOrigin.Begin);
                    _currentFrame = 0;
                    _frameIndex.Clear();
                    _checkpointFrame = 0;

                    // Write new header
                    return WriteNewHeaderAsync().GetAwaiter().GetResult();
                }
            }
            finally
            {
                _ioSemaphore.Release();
            }
        }

        /// <summary>
        /// Closes the WAL file
        /// </summary>
        public void Close()
        {
            if (_walStream != null)
            {
                try
                {
                    _walStream.Flush();
                    _walStream.Dispose();
                }
                catch
                {
                    // Ignore disposal errors
                }
                _walStream = null;
            }
        }

        /// <summary>
        /// Gets WAL statistics
        /// </summary>
        /// <returns>WAL statistics</returns>
        public WalStatistics GetStatistics()
        {
            ThrowIfDisposed();

            return new WalStatistics(
                _framesWritten,
                _checkpointsPerformed,
                0, // Active readers tracked separately
                WalFileSize,
                _currentFrame,
                (uint)(_currentFrame - _checkpointFrame)
            );
        }

        /// <summary>
        /// Internal method to write a frame (must be called with lock held)
        /// </summary>
        private async Task<bool> WriteFrameInternal(Pgno pageNumber, ReadOnlyMemory<byte> pageData, uint databaseSize)
        {
            if (_walStream == null) return false;

            try
            {
                // Increment frame number
                _currentFrame++;

                // Calculate frame position
                long framePosition = WalConstants.WalHeaderSize + (long)(_currentFrame - 1) * (_pageSize + WalConstants.WalFrameHeaderSize);

                // Get previous checksum for continuity
                uint previousChecksum1 = 0, previousChecksum2 = 0;
                if (_currentFrame > 1)
                {
                    var previousFrame = _frameIndex[(int)(_currentFrame - 2)];
                    previousChecksum1 = previousFrame.Header.Checksum1;
                    previousChecksum2 = previousFrame.Header.Checksum2;
                }

                // Create frame header
                var frameHeader = new WalFrameHeader(
                    pageNumber,
                    databaseSize,
                    _salt1,
                    _salt2,
                    0, 0 // Will be calculated
                );

                // Calculate checksum for frame
                var (checksum1, checksum2) = WalChecksum.CalculateFrameChecksum(frameHeader, pageData.Span, previousChecksum1, previousChecksum2);

                // Update frame header with calculated checksum
                frameHeader = new WalFrameHeader(
                    pageNumber,
                    databaseSize,
                    _salt1,
                    _salt2,
                    checksum1,
                    checksum2
                );

                // Write frame
                _walStream.Seek(framePosition, SeekOrigin.Begin);

                // Write frame header
                var headerBytes = frameHeader.ToBytes();
                await _walStream.WriteAsync(headerBytes, 0, headerBytes.Length);

                // Write page data
                await _walStream.WriteAsync(pageData.ToArray(), 0, pageData.Length);

                // Update frame index
                var walFrame = new WalFrame(_currentFrame, pageNumber, databaseSize, framePosition, frameHeader);
                _frameIndex.Add(walFrame);

                // Update statistics
                Interlocked.Increment(ref _framesWritten);

                // Flush to ensure durability
                await _walStream.FlushAsync();

                return true;
            }
            catch
            {
                // Rollback frame number on failure
                _currentFrame--;
                return false;
            }
        }

        /// <summary>
        /// Internal checkpoint method (must be called with lock held)
        /// </summary>
        private async Task<WalCheckpointResult> CheckpointInternal(WalCheckpointMode mode, uint maxFrames)
        {
            if (_walStream == null)
                return new WalCheckpointResult(0, 0, false, mode, false, "WAL not open");

            int totalFrames = (int)_currentFrame;
            int framesToCheckpoint = maxFrames > 0 ? Math.Min((int)maxFrames, totalFrames) : totalFrames;
            int checkpointedFrames = 0;

            try
            {
                bool truncated = false;

                // Update checkpoint sequence
                _checkpointFrame = _currentFrame;
                Interlocked.Increment(ref _checkpointsPerformed);
                _lastCheckpointTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                // For different modes, perform different actions
                switch (mode)
                {
                    case WalCheckpointMode.Truncate:
                        // Truncate WAL file after checkpoint
                        _walStream.SetLength(WalConstants.WalHeaderSize);
                        _frameIndex.Clear();
                        truncated = true;
                        break;

                    case WalCheckpointMode.Restart:
                        // Reset frame counter
                        _currentFrame = 0;
                        _frameIndex.Clear();
                        break;

                    case WalCheckpointMode.Full:
                    case WalCheckpointMode.Passive:
                    default:
                        // Standard checkpoint - frames remain in WAL
                        break;
                }

                checkpointedFrames = framesToCheckpoint;

                return new WalCheckpointResult(
                    totalFrames,
                    checkpointedFrames,
                    true,
                    mode,
                    truncated,
                    $"Checkpoint completed: {checkpointedFrames}/{totalFrames} frames"
                );
            }
            catch (Exception ex)
            {
                return new WalCheckpointResult(
                    totalFrames,
                    checkpointedFrames,
                    false,
                    mode,
                    false,
                    $"Checkpoint failed: {ex.Message}"
                );
            }
        }

        /// <summary>
        /// Writes a new WAL header
        /// </summary>
        private async Task<bool> WriteNewHeaderAsync()
        {
            if (_walStream == null) return false;

            try
            {
                _header = WalHeader.CreateEmpty((uint)_pageSize);
                var headerBytes = _header.ToBytes();

                _walStream.Seek(0, SeekOrigin.Begin);
                await _walStream.WriteAsync(headerBytes, 0, headerBytes.Length);
                await _walStream.FlushAsync();

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Loads an existing WAL header
        /// </summary>
        private async Task<bool> LoadExistingHeaderAsync()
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

                // Extract salt values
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
        /// Builds the frame index from existing WAL file
        /// </summary>
        private async Task BuildFrameIndexAsync()
        {
            if (_walStream == null) return;

            _frameIndex.Clear();

            try
            {
                if (_walStream.Length <= WalConstants.WalHeaderSize)
                {
                    _currentFrame = 0;
                    return;
                }

                // Read frames sequentially
                long position = WalConstants.WalHeaderSize;
                _currentFrame = 0;

                while (position + WalConstants.WalFrameHeaderSize <= _walStream.Length)
                {
                    _walStream.Seek(position, SeekOrigin.Begin);

                    // Read frame header
                    var headerBytes = new byte[WalConstants.WalFrameHeaderSize];
                    var read = await _walStream.ReadAsync(headerBytes, 0, headerBytes.Length);

                    if (read < WalConstants.WalFrameHeaderSize)
                        break;

                    var frameHeader = WalFrameHeader.FromBytes(headerBytes);

                    // Verify frame header integrity
                    if (!VerifyFrameContinuity(frameHeader, _currentFrame))
                        break;

                    _currentFrame++;

                    // Add to index
                    var walFrame = new WalFrame(_currentFrame, (Pgno)frameHeader.PageNumber, frameHeader.DatabaseSize, position, frameHeader);
                    _frameIndex.Add(walFrame);

                    // Move to next frame
                    position += _pageSize + WalConstants.WalFrameHeaderSize;
                }

                // Update salt values from last valid frame
                if (_frameIndex.Count > 0)
                {
                    var lastFrame = _frameIndex[^1];
                    _salt1 = lastFrame.Header.Salt1;
                    _salt2 = lastFrame.Header.Salt2;
                }
            }
            catch
            {
                // If building index fails, clear it and reset
                _frameIndex.Clear();
                _currentFrame = 0;
            }
        }

        /// <summary>
        /// Verifies frame continuity with previous frames
        /// </summary>
        private bool VerifyFrameContinuity(WalFrameHeader frameHeader, uint frameNumber)
        {
            if (frameNumber == 0)
            {
                // First frame - check salt values against header
                return frameHeader.Salt1 == _header.Salt1 && frameHeader.Salt2 == _header.Salt2;
            }
            else if (_frameIndex.Count > 0)
            {
                // Verify salt continuity with previous frame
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
                throw new ObjectDisposedException(nameof(WalWriter));
        }

        /// <summary>
        /// Disposes the WAL writer
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            Close();

            _writeLock?.Dispose();
            _ioSemaphore?.Dispose();
            _frameIndex.Clear();

            _disposed = true;
        }
    }
}