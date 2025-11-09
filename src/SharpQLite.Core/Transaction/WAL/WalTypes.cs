using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Transaction.WAL
{
    /// <summary>
    /// Write-Ahead Logging (WAL) type definitions and constants.
    /// Mirrors SQLite's WAL implementation for high-performance concurrent access.
    /// </summary>

    /// <summary>
    /// WAL file magic number
    /// </summary>
    public static class WalConstants
    {
        /// <summary>
        /// WAL magic number for file identification
        /// </summary>
        public const uint WalMagic = 0x377f0682;

        /// <summary>
        /// WAL format version
        /// </summary>
        public const uint WalVersion = 3007000;

        /// <summary>
        /// WAL checksum salt values
        /// </summary>
        public const uint WalSalt1 = 0x3a8c4b3a;
        public const uint WalSalt2 = 0x1d6f2b7f;

        /// <summary>
        /// WAL frame header size in bytes
        /// </summary>
        public const int WalFrameHeaderSize = 24;

        /// <summary>
        /// WAL index page size
        /// </summary>
        public const int WalIndexPageSize = 32768;

        /// <summary>
        /// Maximum number of readers allowed
        /// </summary>
        public const int MaxWalReaders = 1000;

        /// <summary>
        /// WAL file header size
        /// </summary>
        public const int WalHeaderSize = 32;

        /// <summary>
        /// WAL checkpoint mode flags
        /// </summary>
        public const int WalCheckpointPassive = 0;
        public const int WalCheckpointFull = 1;
        public const int WalCheckpointRestart = 2;
        public const int WalCheckpointTruncate = 3;
    }

    /// <summary>
    /// WAL frame header structure
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct WalFrameHeader
    {
        private readonly uint _pageNumber;
        private readonly uint _dbSize;
        private readonly uint _salt1;
        private readonly uint _salt2;
        private readonly uint _checksum1;
        private readonly uint _checksum2;

        /// <summary>
        /// Gets the page number this frame corresponds to
        /// </summary>
        public uint PageNumber => _pageNumber;

        /// <summary>
        /// Gets the database size at the time this frame was written
        /// </summary>
        public uint DatabaseSize => _dbSize;

        /// <summary>
        /// Gets the first salt value for checksum verification
        /// </summary>
        public uint Salt1 => _salt1;

        /// <summary>
        /// Gets the second salt value for checksum verification
        /// </summary>
        public uint Salt2 => _salt2;

        /// <summary>
        /// Gets the first checksum value
        /// </summary>
        public uint Checksum1 => _checksum1;

        /// <summary>
        /// Gets the second checksum value
        /// </summary>
        public uint Checksum2 => _checksum2;

        /// <summary>
        /// Initializes a new WAL frame header
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="dbSize">The database size</param>
        /// <param name="salt1">First salt value</param>
        /// <param name="salt2">Second salt value</param>
        /// <param name="checksum1">First checksum</param>
        /// <param name="checksum2">Second checksum</param>
        public WalFrameHeader(uint pageNumber, uint dbSize, uint salt1, uint salt2, uint checksum1, uint checksum2)
        {
            _pageNumber = pageNumber;
            _dbSize = dbSize;
            _salt1 = salt1;
            _salt2 = salt2;
            _checksum1 = checksum1;
            _checksum2 = checksum2;
        }

        /// <summary>
        /// Serializes the frame header to bytes
        /// </summary>
        /// <returns>Serialized frame header</returns>
        public byte[] ToBytes()
        {
            var bytes = new byte[WalConstants.WalFrameHeaderSize];
            var span = bytes.AsSpan();

            BitConverter.GetBytes(_pageNumber).CopyTo(span);
            BitConverter.GetBytes(_dbSize).CopyTo(span[4..]);
            BitConverter.GetBytes(_salt1).CopyTo(span[8..]);
            BitConverter.GetBytes(_salt2).CopyTo(span[12..]);
            BitConverter.GetBytes(_checksum1).CopyTo(span[16..]);
            BitConverter.GetBytes(_checksum2).CopyTo(span[20..]);

            return bytes;
        }

        /// <summary>
        /// Deserializes a frame header from bytes
        /// </summary>
        /// <param name="bytes">The byte array to deserialize</param>
        /// <returns>The deserialized frame header</returns>
        public static WalFrameHeader FromBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < WalConstants.WalFrameHeaderSize)
                throw new ArgumentException("Insufficient data for WAL frame header");

            return new WalFrameHeader(
                BitConverter.ToUInt32(bytes),
                BitConverter.ToUInt32(bytes[4..]),
                BitConverter.ToUInt32(bytes[8..]),
                BitConverter.ToUInt32(bytes[12..]),
                BitConverter.ToUInt32(bytes[16..]),
                BitConverter.ToUInt32(bytes[20..])
            );
        }
    }

    /// <summary>
    /// WAL file header structure
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct WalHeader
    {
        private readonly uint _magic;
        private readonly uint _version;
        private readonly uint _pageSize;
        private readonly uint _checkpointSeq;
        private readonly uint _salt1;
        private readonly uint _salt2;
        private readonly uint _checksum1;
        private readonly uint _checksum2;

        /// <summary>
        /// Gets the WAL magic number
        /// </summary>
        public uint Magic => _magic;

        /// <summary>
        /// Gets the WAL format version
        /// </summary>
        public uint Version => _version;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public uint PageSize => _pageSize;

        /// <summary>
        /// Gets the checkpoint sequence number
        /// </summary>
        public uint CheckpointSequence => _checkpointSeq;

        /// <summary>
        /// Gets the first salt value
        /// </summary>
        public uint Salt1 => _salt1;

        /// <summary>
        /// Gets the second salt value
        /// </summary>
        public uint Salt2 => _salt2;

        /// <summary>
        /// Gets the first checksum value
        /// </summary>
        public uint Checksum1 => _checksum1;

        /// <summary>
        /// Gets the second checksum value
        /// </summary>
        public uint Checksum2 => _checksum2;

        /// <summary>
        /// Gets whether this header is valid
        /// </summary>
        public bool IsValid => _magic == WalConstants.WalMagic &&
                              _version == WalConstants.WalVersion &&
                              _pageSize >= 512 && _pageSize <= 65536;

        /// <summary>
        /// Initializes a new WAL header
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <param name="checkpointSeq">The checkpoint sequence</param>
        /// <param name="salt1">First salt value</param>
        /// <param name="salt2">Second salt value</param>
        public WalHeader(uint pageSize, uint checkpointSeq, uint salt1, uint salt2)
        {
            _magic = WalConstants.WalMagic;
            _version = WalConstants.WalVersion;
            _pageSize = pageSize;
            _checkpointSeq = checkpointSeq;
            _salt1 = salt1;
            _salt2 = salt2;

            // Calculate initial checksum
            var checksum = WalChecksum.CalculateChecksum(this);
            _checksum1 = checksum.checksum1;
            _checksum2 = checksum.checksum2;
        }

        /// <summary>
        /// Serializes the WAL header to bytes
        /// </summary>
        /// <returns>Serialized WAL header</returns>
        public byte[] ToBytes()
        {
            var bytes = new byte[WalConstants.WalHeaderSize];
            var span = bytes.AsSpan();

            BitConverter.GetBytes(_magic).CopyTo(span);
            BitConverter.GetBytes(_version).CopyTo(span[4..]);
            BitConverter.GetBytes(_pageSize).CopyTo(span[8..]);
            BitConverter.GetBytes(_checkpointSeq).CopyTo(span[12..]);
            BitConverter.GetBytes(_salt1).CopyTo(span[16..]);
            BitConverter.GetBytes(_salt2).CopyTo(span[20..]);
            BitConverter.GetBytes(_checksum1).CopyTo(span[24..]);
            BitConverter.GetBytes(_checksum2).CopyTo(span[28..]);

            return bytes;
        }

        /// <summary>
        /// Deserializes a WAL header from bytes
        /// </summary>
        /// <param name="bytes">The byte array to deserialize</param>
        /// <returns>The deserialized WAL header</returns>
        public static WalHeader FromBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < WalConstants.WalHeaderSize)
                throw new ArgumentException("Insufficient data for WAL header");

            return new WalHeader(
                BitConverter.ToUInt32(bytes[4..]), // pageSize
                BitConverter.ToUInt32(bytes[12..]), // checkpointSeq
                BitConverter.ToUInt32(bytes[16..]), // salt1
                BitConverter.ToUInt32(bytes[20..])  // salt2
            );
        }

        /// <summary>
        /// Creates an empty WAL header
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <returns>An empty WAL header</returns>
        public static WalHeader CreateEmpty(uint pageSize)
        {
            return new WalHeader(pageSize, 0, WalConstants.WalSalt1, WalConstants.WalSalt2);
        }
    }

    /// <summary>
    /// WAL checkpoint modes
    /// </summary>
    public enum WalCheckpointMode
    {
        /// <summary>
        /// Passive checkpoint (default)
        /// </summary>
        Passive = WalConstants.WalCheckpointPassive,

        /// <summary>
        /// Full checkpoint
        /// </summary>
        Full = WalConstants.WalCheckpointFull,

        /// <summary>
        /// Restart checkpoint
        /// </summary>
        Restart = WalConstants.WalCheckpointRestart,

        /// <summary>
        /// Truncate checkpoint
        /// </summary>
        Truncate = WalConstants.WalCheckpointTruncate
    }

    /// <summary>
    /// WAL reader information
    /// </summary>
    public readonly struct WalReaderInfo
    {
        private readonly int _id;
        private readonly uint _mxFrame;
        private readonly uint _pgno;
        private readonly long _readMark;

        /// <summary>
        /// Gets the reader ID
        /// </summary>
        public int Id => _id;

        /// <summary>
        /// Gets the maximum frame number this reader can see
        /// </summary>
        public uint MaxFrame => _mxFrame;

        /// <summary>
        /// Gets the page number being read
        /// </summary>
        public uint PageNumber => _pgno;

        /// <summary>
        /// Gets the read mark position
        /// </summary>
        public long ReadMark => _readMark;

        /// <summary>
        /// Initializes a new WAL reader
        /// </summary>
        /// <param name="id">The reader ID</param>
        /// <param name="mxFrame">The maximum frame</param>
        /// <param name="pgno">The page number</param>
        /// <param name="readMark">The read mark</param>
        public WalReaderInfo(int id, uint mxFrame, uint pgno, long readMark)
        {
            _id = id;
            _mxFrame = mxFrame;
            _pgno = pgno;
            _readMark = readMark;
        }

        /// <summary>
        /// Creates an invalid WAL reader
        /// </summary>
        public static WalReaderInfo Invalid => new WalReader(-1, 0, 0, -1);

        /// <summary>
        /// Gets whether this reader is valid
        /// </summary>
        public bool IsValid => _id >= 0 && _readMark >= 0;
    }

    /// <summary>
    /// WAL frame information
    /// </summary>
    public readonly struct WalFrame
    {
        private readonly uint _frameNumber;
        private readonly Pgno _pageNumber;
        private readonly uint _databaseSize;
        private readonly long _offset;
        private readonly WalFrameHeader _header;

        /// <summary>
        /// Gets the frame number
        /// </summary>
        public uint FrameNumber => _frameNumber;

        /// <summary>
        /// Gets the page number
        /// </summary>
        public Pgno PageNumber => _pageNumber;

        /// <summary>
        /// Gets the database size at the time of the frame
        /// </summary>
        public uint DatabaseSize => _databaseSize;

        /// <summary>
        /// Gets the offset in the WAL file
        /// </summary>
        public long Offset => _offset;

        /// <summary>
        /// Gets the frame header
        /// </summary>
        public WalFrameHeader Header => _header;

        /// <summary>
        /// Initializes a new WAL frame
        /// </summary>
        /// <param name="frameNumber">The frame number</param>
        /// <param name="pageNumber">The page number</param>
        /// <param name="databaseSize">The database size</param>
        /// <param name="offset">The offset in the WAL file</param>
        /// <param name="header">The frame header</param>
        public WalFrame(uint frameNumber, Pgno pageNumber, uint databaseSize, long offset, WalFrameHeader header)
        {
            _frameNumber = frameNumber;
            _pageNumber = pageNumber;
            _databaseSize = databaseSize;
            _offset = offset;
            _header = header;
        }

        /// <summary>
        /// Gets whether this frame is valid
        /// </summary>
        public bool IsValid => _frameNumber > 0 && _pageNumber.IsValid && _offset >= 0;
    }

    /// <summary>
    /// WAL checkpoint result
    /// </summary>
    public sealed class WalCheckpointResult
    {
        /// <summary>
        /// Gets the number of pages in the WAL file
        /// </summary>
        public int WalPages { get; }

        /// <summary>
        /// Gets the number of checkpointed pages
        /// </summary>
        public int CheckpointedPages { get; }

        /// <summary>
        /// Gets whether the checkpoint was successful
        /// </summary>
        public bool Success { get; }

        /// <summary>
        /// Gets the checkpoint mode used
        /// </summary>
        public WalCheckpointMode Mode { get; }

        /// <summary>
        /// Gets whether the WAL file was truncated
        /// </summary>
        public bool Truncated { get; }

        /// <summary>
        /// Gets the checkpoint log message
        /// </summary>
        public string LogMessage { get; }

        /// <summary>
        /// Initializes a new WAL checkpoint result
        /// </summary>
        /// <param name="walPages">Number of WAL pages</param>
        /// <param name="checkpointedPages">Number of checkpointed pages</param>
        /// <param name="success">Whether checkpoint was successful</param>
        /// <param name="mode">The checkpoint mode used</param>
        /// <param name="truncated">Whether the WAL was truncated</param>
        /// <param name="logMessage">Log message</param>
        public WalCheckpointResult(int walPages, int checkpointedPages, bool success,
                                 WalCheckpointMode mode, bool truncated, string logMessage = "")
        {
            WalPages = walPages;
            CheckpointedPages = checkpointedPages;
            Success = success;
            Mode = mode;
            Truncated = truncated;
            LogMessage = logMessage ?? string.Empty;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"WAL Checkpoint: {CheckpointedPages}/{WalPages} pages, Success={Success}, Mode={Mode}, Truncated={Truncated}";
        }
    }

    /// <summary>
    /// WAL statistics
    /// </summary>
    public sealed class WalStatistics
    {
        /// <summary>
        /// Gets the number of frames written
        /// </summary>
        public ulong FramesWritten { get; }

        /// <summary>
        /// Gets the number of checkpoints performed
        /// </summary>
        public ulong CheckpointsPerformed { get; }

        /// <summary>
        /// Gets the number of readers active
        /// </summary>
        public int ActiveReaders { get; }

        /// <summary>
        /// Gets the current WAL file size in bytes
        /// </summary>
        public long WalFileSize { get; }

        /// <summary>
        /// Gets the number of frames in the WAL file
        /// </summary>
        public uint FrameCount { get; }

        /// <summary>
        /// Gets the number of dirty frames
        /// </summary>
        public uint DirtyFrames { get; }

        /// <summary>
        /// Initializes new WAL statistics
        /// </summary>
        public WalStatistics(ulong framesWritten, ulong checkpointsPerformed, int activeReaders,
                           long walFileSize, uint frameCount, uint dirtyFrames)
        {
            FramesWritten = framesWritten;
            CheckpointsPerformed = checkpointsPerformed;
            ActiveReaders = activeReaders;
            WalFileSize = walFileSize;
            FrameCount = frameCount;
            DirtyFrames = dirtyFrames;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"WAL Stats: {FramesWritten} frames written, {CheckpointsPerformed} checkpoints, " +
                   $"{ActiveReaders} readers, {FrameCount} frames, {WalFileSize} bytes";
        }
    }
}