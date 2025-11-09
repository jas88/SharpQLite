using System;
using System.Runtime.InteropServices;

namespace SharpQLite.Transaction.Journal
{
    /// <summary>
    /// Journal system type definitions and constants.
    /// Provides the foundation for rollback journal management across different journal modes.
    /// </summary>

    /// <summary>
    /// Journal file format constants
    /// </summary>
    public static class JournalConstants
    {
        /// <summary>
        /// Journal magic number for file identification
        /// </summary>
        public const uint JournalMagic = 0xd9d1d9d1;

        /// <summary>
        /// Journal format version
        /// </summary>
        public const ushort JournalVersion = 0x0001;

        /// <summary>
        /// Journal sector size
        /// </summary>
        public const ushort JournalSectorSize = 512;

        /// <summary>
        /// Journal page number size in bytes
        /// </summary>
        public const int PageNumberSize = 4;

        /// <summary>
        /// Journal checksum size in bytes
        /// </summary>
        public const int ChecksumSize = 8;

        /// <summary>
        /// Journal sync point interval
        /// </summary>
        public const int SyncPointInterval = 1000;

        /// <summary>
        /// Maximum journal size in pages (0 = unlimited)
        /// </summary>
        public const int MaxJournalPages = 0;

        /// <summary>
        /// Journal file header size
        /// </summary>
        public const int JournalHeaderSize = 28;

        /// <summary>
        /// Journal record header size
        /// </summary>
        public const int JournalRecordHeaderSize = 4 + 8; // page number + checksum
    }

    /// <summary>
    /// Journal record types
    /// </summary>
    public enum JournalRecordType : byte
    {
        /// <summary>
        /// Page data record
        /// </summary>
        PageData = 0,

        /// <summary>
        /// Database size change record
        /// </summary>
        DatabaseSizeChange = 1,

        /// <summary>
        /// Schema cookie change record
        /// </summary>
        SchemaCookieChange = 2,

        /// <summary>
        /// Commit record
        /// </summary>
        Commit = 3,

        /// <summary>
        /// Rollback record
        /// </summary>
        Rollback = 4,

        /// <summary>
        /// Checkpoint record
        /// </summary>
        Checkpoint = 5
    }

    /// <summary>
    /// Journal sync modes
    /// </summary>
    public enum JournalSyncMode
    {
        /// <summary>
        /// No synchronization
        /// </summary>
        Off = 0,

        /// <summary>
        /// Normal synchronization
        /// </summary>
        Normal = 1,

        /// <summary>
        /// Full synchronization
        /// </summary>
        Full = 2,

        /// <summary>
        /// Extra synchronization
        /// </summary>
        Extra = 3
    }

    /// <summary>
    /// Journal file header structure
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct JournalHeader
    {
        private readonly uint _magic;
        private readonly ushort _version;
        private readonly ushort _sectorSize;
        private readonly uint _pageSize;
        private readonly uint _databaseSize;
        private readonly uint _checkpointSalt1;
        private readonly uint _checkpointSalt2;

        /// <summary>
        /// Gets the journal magic number
        /// </summary>
        public uint Magic => _magic;

        /// <summary>
        /// Gets the journal version
        /// </summary>
        public ushort Version => _version;

        /// <summary>
        /// Gets the sector size
        /// </summary>
        public ushort SectorSize => _sectorSize;

        /// <summary>
        /// Gets the page size
        /// </summary>
        public uint PageSize => _pageSize;

        /// <summary>
        /// Gets the database size
        /// </summary>
        public uint DatabaseSize => _databaseSize;

        /// <summary>
        /// Gets the first checkpoint salt
        /// </summary>
        public uint CheckpointSalt1 => _checkpointSalt1;

        /// <summary>
        /// Gets the second checkpoint salt
        /// </summary>
        public uint CheckpointSalt2 => _checkpointSalt2;

        /// <summary>
        /// Gets whether this header is valid
        /// </summary>
        public bool IsValid => _magic == JournalConstants.JournalMagic &&
                              _version == JournalConstants.JournalVersion &&
                              _pageSize >= 512 && _pageSize <= 65536;

        /// <summary>
        /// Initializes a new journal header
        /// </summary>
        /// <param name="pageSize">The page size</param>
        /// <param name="databaseSize">The database size</param>
        /// <param name="salt1">First salt value</param>
        /// <param name="salt2">Second salt value</param>
        public JournalHeader(uint pageSize, uint databaseSize, uint salt1, uint salt2)
        {
            _magic = JournalConstants.JournalMagic;
            _version = JournalConstants.JournalVersion;
            _sectorSize = JournalConstants.JournalSectorSize;
            _pageSize = pageSize;
            _databaseSize = databaseSize;
            _checkpointSalt1 = salt1;
            _checkpointSalt2 = salt2;
        }

        /// <summary>
        /// Serializes the journal header to bytes
        /// </summary>
        /// <returns>Serialized header</returns>
        public byte[] ToBytes()
        {
            var bytes = new byte[JournalConstants.JournalHeaderSize];
            var span = bytes.AsSpan();

            BitConverter.GetBytes(_magic).CopyTo(span);
            BitConverter.GetBytes(_version).CopyTo(span[4..]);
            BitConverter.GetBytes(_sectorSize).CopyTo(span[6..]);
            BitConverter.GetBytes(_pageSize).CopyTo(span[8..]);
            BitConverter.GetBytes(_databaseSize).CopyTo(span[12..]);
            BitConverter.GetBytes(_checkpointSalt1).CopyTo(span[16..]);
            BitConverter.GetBytes(_checkpointSalt2).CopyTo(span[20..]);

            return bytes;
        }

        /// <summary>
        /// Deserializes a journal header from bytes
        /// </summary>
        /// <param name="bytes">The byte array to deserialize</param>
        /// <returns>The deserialized header</returns>
        public static JournalHeader FromBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < JournalConstants.JournalHeaderSize)
                throw new ArgumentException("Insufficient data for journal header");

            return new JournalHeader(
                BitConverter.ToUInt32(bytes[8..]),     // pageSize
                BitConverter.ToUInt32(bytes[12..]),    // databaseSize
                BitConverter.ToUInt32(bytes[16..]),    // salt1
                BitConverter.ToUInt32(bytes[20..])     // salt2
            );
        }
    }

    /// <summary>
    /// Journal record header structure
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct JournalRecordHeader
    {
        private readonly uint _pageNumber;
        private readonly uint _checksum1;
        private readonly uint _checksum2;

        /// <summary>
        /// Gets the page number
        /// </summary>
        public uint PageNumber => _pageNumber;

        /// <summary>
        /// Gets the first checksum value
        /// </summary>
        public uint Checksum1 => _checksum1;

        /// <summary>
        /// Gets the second checksum value
        /// </summary>
        public uint Checksum2 => _checksum2;

        /// <summary>
        /// Gets whether this is a valid page number
        /// </summary>
        public bool IsValidPageNumber => _pageNumber > 0;

        /// <summary>
        /// Initializes a new journal record header
        /// </summary>
        /// <param name="pageNumber">The page number</param>
        /// <param name="checksum1">First checksum value</param>
        /// <param name="checksum2">Second checksum value</param>
        public JournalRecordHeader(uint pageNumber, uint checksum1, uint checksum2)
        {
            _pageNumber = pageNumber;
            _checksum1 = checksum1;
            _checksum2 = checksum2;
        }

        /// <summary>
        /// Serializes the record header to bytes
        /// </summary>
        /// <returns>Serialized header</returns>
        public byte[] ToBytes()
        {
            var bytes = new byte[JournalConstants.JournalRecordHeaderSize];
            var span = bytes.AsSpan();

            BitConverter.GetBytes(_pageNumber).CopyTo(span);
            BitConverter.GetBytes(_checksum1).CopyTo(span[4..]);
            BitConverter.GetBytes(_checksum2).CopyTo(span[8..]);

            return bytes;
        }

        /// <summary>
        /// Deserializes a record header from bytes
        /// </summary>
        /// <param name="bytes">The byte array to deserialize</param>
        /// <returns>The deserialized header</returns>
        public static JournalRecordHeader FromBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < JournalConstants.JournalRecordHeaderSize)
                throw new ArgumentException("Insufficient data for journal record header");

            return new JournalRecordHeader(
                BitConverter.ToUInt32(bytes),
                BitConverter.ToUInt32(bytes[4..]),
                BitConverter.ToUInt32(bytes[8..])
            );
        }
    }

    /// <summary>
    /// Journal statistics
    /// </summary>
    public sealed class JournalStatistics
    {
        /// <summary>
        /// Gets the number of pages written to journal
        /// </summary>
        public ulong PagesWritten { get; }

        /// <summary>
        /// Gets the number of pages read from journal
        /// </summary>
        public ulong PagesRead { get; }

        /// <summary>
        /// Gets the number of sync operations performed
        /// </summary>
        public ulong SyncOperations { get; }

        /// <summary>
        /// Gets the number of checkpoint operations performed
        /// </summary>
        public ulong CheckpointOperations { get; }

        /// <summary>
        /// Gets the number of rollback operations performed
        /// </summary>
        public ulong RollbackOperations { get; }

        /// <summary>
        /// Gets the current journal file size in bytes
        /// </summary>
        public long JournalFileSize { get; }

        /// <summary>
        /// Gets the number of pages currently in the journal
        /// </summary>
        public uint CurrentPageCount { get; }

        /// <summary>
        /// Gets the total bytes written to the journal
        /// </summary>
        public ulong TotalBytesWritten { get; }

        /// <summary>
        /// Gets the total bytes read from the journal
        /// </summary>
        public ulong TotalBytesRead { get; }

        /// <summary>
        /// Gets the journal creation time
        /// </summary>
        public DateTime CreatedAt { get; }

        /// <summary>
        /// Gets the last access time
        /// </summary>
        public DateTime LastAccessAt { get; }

        /// <summary>
        /// Initializes journal statistics
        /// </summary>
        public JournalStatistics(ulong pagesWritten, ulong pagesRead, ulong syncOps,
                               ulong checkpointOps, ulong rollbackOps, long fileSize,
                               uint pageCount, ulong bytesWritten, ulong bytesRead,
                               DateTime createdAt, DateTime lastAccessAt)
        {
            PagesWritten = pagesWritten;
            PagesRead = pagesRead;
            SyncOperations = syncOps;
            CheckpointOperations = checkpointOps;
            RollbackOperations = rollbackOps;
            JournalFileSize = fileSize;
            CurrentPageCount = pageCount;
            TotalBytesWritten = bytesWritten;
            TotalBytesRead = bytesRead;
            CreatedAt = createdAt;
            LastAccessAt = lastAccessAt;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Journal Stats: {PagesWritten} written, {PagesRead} read, " +
                   $"{SyncOperations} syncs, {JournalFileSize} bytes";
        }
    }

    /// <summary>
    /// Journal mode configuration
    /// </summary>
    public sealed class JournalConfiguration
    {
        /// <summary>
        /// Gets or sets the journal mode
        /// </summary>
        public Pager.JournalMode Mode { get; set; } = Pager.JournalMode.Delete;

        /// <summary>
        /// Gets or sets the synchronization mode
        /// </summary>
        public JournalSyncMode SyncMode { get; set; } = JournalSyncMode.Full;

        /// <summary>
        /// Gets or sets the journal file size limit in pages (0 = unlimited)
        /// </summary>
        public int MaxJournalPages { get; set; } = JournalConstants.MaxJournalPages;

        /// <summary>
        /// Gets or sets the sync point interval
        /// </summary>
        public int SyncPointInterval { get; set; } = JournalConstants.SyncPointInterval;

        /// <summary>
        /// Gets or sets whether to enable memory pressure handling
        /// </summary>
        public bool EnableMemoryPressureHandling { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to enable journal compression
        /// </summary>
        public bool EnableCompression { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to enable journal encryption
        /// </summary>
        public bool EnableEncryption { get; set; } = false;

        /// <summary>
        /// Gets or sets the journal file chunk size
        /// </summary>
        public int ChunkSize { get; set; } = 65536;

        /// <summary>
        /// Gets or sets the maximum number of journal files for MEMORY journal
        /// </summary>
        public int MaxMemoryJournalFiles { get; set; } = 10;

        /// <summary>
        /// Validates the journal configuration
        /// </summary>
        public void Validate()
        {
            if (MaxJournalPages < 0)
                throw new ArgumentException("Max journal pages must be non-negative", nameof(MaxJournalPages));

            if (SyncPointInterval <= 0)
                throw new ArgumentException("Sync point interval must be positive", nameof(SyncPointInterval));

            if (ChunkSize < 1024)
                throw new ArgumentException("Chunk size must be at least 1024 bytes", nameof(ChunkSize));

            if (MaxMemoryJournalFiles <= 0)
                throw new ArgumentException("Max memory journal files must be positive", nameof(MaxMemoryJournalFiles));
        }

        /// <summary>
        /// Creates default journal configuration
        /// </summary>
        public static JournalConfiguration Default => new JournalConfiguration();

        /// <summary>
        /// Creates high-performance journal configuration
        /// </summary>
        public static JournalConfiguration HighPerformance => new JournalConfiguration
        {
            Mode = Pager.JournalMode.Wal,
            SyncMode = JournalSyncMode.Normal,
            SyncPointInterval = 5000,
            EnableCompression = true
        };

        /// <summary>
        /// Creates maximum durability configuration
        /// </summary>
        public static JournalConfiguration MaximumDurability => new JournalConfiguration
        {
            Mode = Pager.JournalMode.Delete,
            SyncMode = JournalSyncMode.Extra,
            SyncPointInterval = 100,
            EnableEncryption = true
        };
    }

    /// <summary>
    /// Journal record information
    /// </summary>
    public sealed class JournalRecord
    {
        /// <summary>
        /// Gets the page number
        /// </summary>
        public Pgno PageNumber { get; }

        /// <summary>
        /// Gets the record type
        /// </summary>
        public JournalRecordType RecordType { get; }

        /// <summary>
        /// Gets the page data (null for non-page records)
        /// </summary>
        public ReadOnlyMemory<byte>? PageData { get; }

        /// <summary>
        /// Gets the record offset in the journal file
        /// </summary>
        public long Offset { get; }

        /// <summary>
        /// Gets the record size in bytes
        /// </summary>
        public int Size { get; }

        /// <summary>
        /// Gets the checksum values
        /// </summary>
        public (uint checksum1, uint checksum2) Checksum { get; }

        /// <summary>
        /// Gets the timestamp when the record was created
        /// </summary>
        public DateTime Timestamp { get; }

        /// <summary>
        /// Initializes a new journal record
        /// </summary>
        public JournalRecord(Pgno pageNumber, JournalRecordType recordType, ReadOnlyMemory<byte>? pageData,
                           long offset, int size, (uint, uint) checksum)
        {
            PageNumber = pageNumber;
            RecordType = recordType;
            PageData = pageData;
            Offset = offset;
            Size = size;
            Checksum = checksum;
            Timestamp = DateTime.UtcNow;
        }

        /// <summary>
        /// Gets whether this is a page data record
        /// </summary>
        public bool IsPageRecord => RecordType == JournalRecordType.PageData;

        /// <summary>
        /// Gets whether this record has valid data
        /// </summary>
        public bool HasData => PageData.HasValue && PageData.Value.Length > 0;

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"JournalRecord: {RecordType}, Page={PageNumber}, Size={Size}, Offset={Offset}";
        }
    }
}