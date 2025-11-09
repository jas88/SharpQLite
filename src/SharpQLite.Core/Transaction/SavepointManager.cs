using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PagerNs = SharpQLite.Pager;

namespace SharpQLite.Transaction
{
    /// <summary>
    /// Manages savepoints for nested transaction support.
    /// Provides comprehensive savepoint lifecycle management with conflict resolution.
    /// </summary>
    public sealed class SavepointManager : IDisposable
    {
        private readonly PagerNs.Pager _pager;
        private readonly Transaction _transaction;
        private readonly Stack<NestedSavepoint> _savepointStack;
        private readonly ReaderWriterLockSlim _savepointLock;
        private readonly Dictionary<string, NestedSavepoint> _namedSavepoints;
        private volatile bool _disposed;

        // Savepoint tracking
        private int _nextSavepointId;
        private long _totalSavepointsCreated;
        private long _totalSavepointsReleased;
        private long _totalSavepointsRolledBack;

        /// <summary>
        /// Gets the number of active savepoints
        /// </summary>
        public int ActiveSavepointCount => _savepointStack.Count;

        /// <summary>
        /// Gets the total number of savepoints created
        /// </summary>
        public long TotalSavepointsCreated => _totalSavepointsCreated;

        /// <summary>
        /// Gets the total number of savepoints released
        /// </summary>
        public long TotalSavepointsReleased => _totalSavepointsReleased;

        /// <summary>
        /// Gets the total number of savepoints rolled back
        /// </summary>
        public long TotalSavepointsRolledBack => _totalSavepointsRolledBack;

        /// <summary>
        /// Gets the savepoint depth (nesting level)
        /// </summary>
        public int SavepointDepth => _savepointStack.Count;

        /// <summary>
        /// Gets whether there are any active savepoints
        /// </summary>
        public bool HasActiveSavepoints => _savepointStack.Count > 0;

        /// <summary>
        /// Internal savepoint representation with full state tracking
        /// </summary>
        private sealed class NestedSavepoint
        {
            public int Id { get; }
            public string Name { get; }
            public int Depth { get; }
            public DateTime CreatedAt { get; }

            // Database state at savepoint creation
            public Pgno DatabaseSize { get; }
            public uint ChangeCounter { get; }
            public uint SchemaCookie { get; }
            public Pgno FirstFreelistPage { get; }

            // Page state tracking
            public HashSet<Pgno> DirtyPages { get; }
            public HashSet<Pgno> ReadPages { get; }
            public Dictionary<Pgno, ReadOnlyMemory<byte>> PageSnapshots { get; }

            // Pager savepoint for rollback
            public PagerNs.Savepoint PagerSavepoint { get; }

            // Statistics
            public long ReadOperationsAtSavepoint { get; }
            public long WriteOperationsAtSavepoint { get; }

            public NestedSavepoint(int id, string name, int depth, Pgno databaseSize, uint changeCounter,
                                 uint schemaCookie, Pgno firstFreelistPage, PagerNs.Savepoint pagerSavepoint,
                                 long readOps, long writeOps)
            {
                Id = id;
                Name = name;
                Depth = depth;
                CreatedAt = DateTime.UtcNow;
                DatabaseSize = databaseSize;
                ChangeCounter = changeCounter;
                SchemaCookie = schemaCookie;
                FirstFreelistPage = firstFreelistPage;
                PagerSavepoint = pagerSavepoint;
                ReadOperationsAtSavepoint = readOps;
                WriteOperationsAtSavepoint = writeOps;

                DirtyPages = new HashSet<Pgno>();
                ReadPages = new HashSet<Pgno>();
                PageSnapshots = new Dictionary<Pgno, ReadOnlyMemory<byte>>();
            }

            public bool IsNamed => !string.IsNullOrEmpty(Name);
            public TimeSpan Age => DateTime.UtcNow - CreatedAt;
        }

        /// <summary>
        /// Savepoint information for external consumption
        /// </summary>
        public sealed class SavepointInfo
        {
            public int Id { get; }
            public string Name { get; }
            public int Depth { get; }
            public DateTime CreatedAt { get; }
            public TimeSpan Age { get; }
            public Pgno DatabaseSize { get; }
            public int DirtyPageCount { get; }
            public int ReadPageCount { get; }
            public long ReadOperationsAtSavepoint { get; }
            public long WriteOperationsAtSavepoint { get; }

            internal SavepointInfo(NestedSavepoint savepoint)
            {
                Id = savepoint.Id;
                Name = savepoint.Name;
                Depth = savepoint.Depth;
                CreatedAt = savepoint.CreatedAt;
                Age = savepoint.Age;
                DatabaseSize = savepoint.DatabaseSize;
                DirtyPageCount = savepoint.DirtyPages.Count;
                ReadPageCount = savepoint.ReadPages.Count;
                ReadOperationsAtSavepoint = savepoint.ReadOperationsAtSavepoint;
                WriteOperationsAtSavepoint = savepoint.WriteOperationsAtSavepoint;
            }

            public override string ToString()
            {
                var namePart = IsNamed ? Name : $"unnamed_{Id}";
                return $"Savepoint({namePart}): Depth={Depth}, Dirty={DirtyPageCount}, Age={Age.TotalSeconds:F1}s";
            }

            public bool IsNamed => !string.IsNullOrEmpty(Name);
        }

        /// <summary>
        /// Savepoint creation result
        /// </summary>
        public sealed class SavepointResult
        {
            public bool Success { get; }
            public int SavepointId { get; }
            public string Name { get; }
            public string? ErrorMessage { get; }
            public int Depth { get; }

            private SavepointResult(bool success, int savepointId, string name, string? errorMessage, int depth)
            {
                Success = success;
                SavepointId = savepointId;
                Name = name;
                ErrorMessage = errorMessage;
                Depth = depth;
            }

            public static SavepointResult Created(int savepointId, string name, int depth)
            {
                return new SavepointResult(true, savepointId, name, null, depth);
            }

            public static SavepointResult Failed(string name, string errorMessage)
            {
                return new SavepointResult(false, -1, name, errorMessage, -1);
            }

            public override string ToString()
            {
                if (Success)
                    return $"Savepoint '{Name}' created at depth {Depth}";
                else
                    return $"Failed to create savepoint '{Name}': {ErrorMessage}";
            }
        }

        /// <summary>
        /// Initializes a new savepoint manager
        /// </summary>
        /// <param name="pager">The pager instance</param>
        /// <param name="transaction">The parent transaction</param>
        public SavepointManager(PagerNs.Pager pager, Transaction transaction)
        {
            _pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
            _savepointStack = new Stack<NestedSavepoint>();
            _savepointLock = new ReaderWriterLockSlim();
            _namedSavepoints = new Dictionary<string, NestedSavepoint>(StringComparer.OrdinalIgnoreCase);

            _nextSavepointId = 1;
            _totalSavepointsCreated = 0;
            _totalSavepointsReleased = 0;
            _totalSavepointsRolledBack = 0;
        }

        /// <summary>
        /// Creates a new savepoint
        /// </summary>
        /// <param name="name">Optional savepoint name</param>
        /// <returns>Savepoint creation result</returns>
        public SavepointResult CreateSavepoint(string? name = null)
        {
            ThrowIfDisposed();

            // Validate name if provided
            if (!string.IsNullOrEmpty(name))
            {
                if (_namedSavepoints.ContainsKey(name))
                {
                    return SavepointResult.Failed(name ?? "", $"Savepoint '{name}' already exists");
                }

                // Validate name format (SQLite constraints)
                if (!IsValidSavepointName(name))
                {
                    return SavepointResult.Failed(name ?? "", $"Invalid savepoint name: '{name}'");
                }
            }

            _savepointLock.EnterWriteLock();
            try
            {
                var savepointId = Interlocked.Increment(ref _nextSavepointId);
                var depth = _savepointStack.Count + 1;

                // Create pager savepoint
                var pagerSavepoint = _pager.CreateSavepoint(name);

                // Create nested savepoint
                var nestedSavepoint = new NestedSavepoint(
                    savepointId,
                    name ?? $"sp_{savepointId}",
                    depth,
                    _pager.DatabaseSize,
                    _pager.ChangeCounter,
                    _pager.SchemaCookie,
                    Pgno.None, // TODO: Get from pager
                    pagerSavepoint,
                    _transaction.ReadOperations,
                    _transaction.WriteOperations
                );

                // Add to stack and named dictionary
                _savepointStack.Push(nestedSavepoint);
                if (!string.IsNullOrEmpty(name))
                {
                    _namedSavepoints[name] = nestedSavepoint;
                }

                Interlocked.Increment(ref _totalSavepointsCreated);

                LogSavepointEvent($"Savepoint created: {nestedSavepoint.Name} (ID: {savepointId}, Depth: {depth})");
                return SavepointResult.Created(savepointId, nestedSavepoint.Name, depth);
            }
            catch (Exception ex)
            {
                return SavepointResult.Failed(name ?? "", $"Failed to create savepoint: {ex.Message}");
            }
            finally
            {
                _savepointLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Releases (commits) a savepoint
        /// </summary>
        /// <param name="nameOrId">Savepoint name or ID</param>
        /// <returns>True if released successfully</returns>
        public async Task<bool> ReleaseSavepointAsync(object nameOrId)
        {
            ThrowIfDisposed();

            _savepointLock.EnterWriteLock();
            try
            {
                var savepoint = FindSavepoint(nameOrId);
                if (savepoint == null)
                    return false;

                // Release all savepoints created after this one
                var savepointsToRelease = new List<NestedSavepoint>();
                while (_savepointStack.Count > 0)
                {
                    var current = _savepointStack.Pop();
                    savepointsToRelease.Add(current);

                    if (current.Id == savepoint.Id)
                        break;
                }

                // Remove from named dictionary
                foreach (var sp in savepointsToRelease)
                {
                    if (sp.IsNamed)
                    {
                        _namedSavepoints.Remove(sp.Name);
                    }
                }

                // Release pager savepoint for the target savepoint
                bool success = _pager.ReleaseSavepoint(savepoint.PagerSavepoint);

                if (success)
                {
                    Interlocked.Add(ref _totalSavepointsReleased, savepointsToRelease.Count);
                    LogSavepointEvent($"Savepoint released: {savepoint.Name} (released {savepointsToRelease.Count} savepoints)");
                }

                return success;
            }
            finally
            {
                _savepointLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back to a savepoint
        /// </summary>
        /// <param name="nameOrId">Savepoint name or ID</param>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackToSavepointAsync(object nameOrId)
        {
            ThrowIfDisposed();

            _savepointLock.EnterWriteLock();
            try
            {
                var savepoint = FindSavepoint(nameOrId);
                if (savepoint == null)
                    return false;

                // Roll back pager to savepoint
                bool success = await _pager.RollbackToSavepointAsync(savepoint.PagerSavepoint);

                if (!success)
                    return false;

                // Remove savepoints created after this one
                var savepointsToRemove = new List<NestedSavepoint>();
                while (_savepointStack.Count > 0)
                {
                    var current = _savepointStack.Pop();
                    if (current.Id != savepoint.Id)
                    {
                        savepointsToRemove.Add(current);
                        if (current.IsNamed)
                        {
                            _namedSavepoints.Remove(current.Name);
                        }
                    }
                    else
                    {
                        // Push the target savepoint back on the stack
                        _savepointStack.Push(current);
                        break;
                    }
                }

                Interlocked.Add(ref _totalSavepointsRolledBack, savepointsToRemove.Count + 1);
                LogSavepointEvent($"Rolled back to savepoint: {savepoint.Name} (removed {savepointsToRemove.Count + 1} savepoints)");

                return true;
            }
            finally
            {
                _savepointLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Releases all savepoints
        /// </summary>
        /// <returns>True if all savepoints were released</returns>
        public async Task<bool> ReleaseAllSavepointsAsync()
        {
            ThrowIfDisposed();

            _savepointLock.EnterWriteLock();
            try
            {
                if (_savepointStack.Count == 0)
                    return true;

                var savepointsToRelease = _savepointStack.ToList();
                _savepointStack.Clear();
                _namedSavepoints.Clear();

                // Release the root savepoint
                bool success = true;
                if (savepointsToRelease.Count > 0)
                {
                    var rootSavepoint = savepointsToRelease[0];
                    success = _pager.ReleaseSavepoint(rootSavepoint.PagerSavepoint);
                }

                if (success)
                {
                    Interlocked.Add(ref _totalSavepointsReleased, savepointsToRelease.Count);
                    LogSavepointEvent($"All savepoints released ({savepointsToRelease.Count} total)");
                }

                return success;
            }
            finally
            {
                _savepointLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Rolls back to the first savepoint
        /// </summary>
        /// <returns>True if rollback was successful</returns>
        public async Task<bool> RollbackToFirstSavepointAsync()
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                if (_savepointStack.Count == 0)
                    return false;

                var firstSavepoint = _savepointStack.Last();
                return await RollbackToSavepointAsync(firstSavepoint.Name);
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets information about all active savepoints
        /// </summary>
        /// <returns>List of savepoint information</returns>
        public List<SavepointInfo> GetActiveSavepoints()
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                return _savepointStack
                    .Select(sp => new SavepointInfo(sp))
                    .ToList();
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets information about a specific savepoint
        /// </summary>
        /// <param name="nameOrId">Savepoint name or ID</param>
        /// <returns>Savepoint information or null if not found</returns>
        public SavepointInfo? GetSavepointInfo(object nameOrId)
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                var savepoint = FindSavepoint(nameOrId);
                return savepoint != null ? new SavepointInfo(savepoint) : null;
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Checks if a savepoint exists
        /// </summary>
        /// <param name="nameOrId">Savepoint name or ID</param>
        /// <returns>True if the savepoint exists</returns>
        public bool SavepointExists(object nameOrId)
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                return FindSavepoint(nameOrId) != null;
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Gets the current savepoint depth
        /// </summary>
        /// <returns>Current depth</returns>
        public int GetCurrentDepth()
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                return _savepointStack.Count;
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Tracks a page read operation for the current savepoint
        /// </summary>
        /// <param name="pageNumber">The page number that was read</param>
        public void TrackPageRead(Pgno pageNumber)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid) return;

            _savepointLock.EnterUpgradeableReadLock();
            try
            {
                if (_savepointStack.Count > 0)
                {
                    var currentSavepoint = _savepointStack.Peek();
                    if (!currentSavepoint.ReadPages.Contains(pageNumber))
                    {
                        _savepointLock.EnterWriteLock();
                        try
                        {
                            currentSavepoint.ReadPages.Add(pageNumber);
                        }
                        finally
                        {
                            _savepointLock.ExitWriteLock();
                        }
                    }
                }
            }
            finally
            {
                _savepointLock.ExitUpgradeableReadLock();
            }
        }

        /// <summary>
        /// Tracks a page write operation for the current savepoint
        /// </summary>
        /// <param name="pageNumber">The page number that was written</param>
        /// <param name="originalData">Original page data for rollback</param>
        public void TrackPageWrite(Pgno pageNumber, ReadOnlyMemory<byte>? originalData = null)
        {
            ThrowIfDisposed();

            if (!pageNumber.IsValid) return;

            _savepointLock.EnterUpgradeableReadLock();
            try
            {
                if (_savepointStack.Count > 0)
                {
                    var currentSavepoint = _savepointStack.Peek();

                    _savepointLock.EnterWriteLock();
                    try
                    {
                        currentSavepoint.DirtyPages.Add(pageNumber);

                        // Store original data if provided and not already stored
                        if (originalData.HasValue && !currentSavepoint.PageSnapshots.ContainsKey(pageNumber))
                        {
                            currentSavepoint.PageSnapshots[pageNumber] = originalData.Value;
                        }
                    }
                    finally
                    {
                        _savepointLock.ExitWriteLock();
                    }
                }
            }
            finally
            {
                _savepointLock.ExitUpgradeableReadLock();
            }
        }

        /// <summary>
        /// Gets savepoint statistics
        /// </summary>
        /// <returns>Savepoint statistics</returns>
        public (int active, long totalCreated, long totalReleased, long totalRolledBack) GetStatistics()
        {
            ThrowIfDisposed();

            _savepointLock.EnterReadLock();
            try
            {
                return (
                    _savepointStack.Count,
                    _totalSavepointsCreated,
                    _totalSavepointsReleased,
                    _totalSavepointsRolledBack
                );
            }
            finally
            {
                _savepointLock.ExitReadLock();
            }
        }

        /// <summary>
        /// Finds a savepoint by name or ID
        /// </summary>
        private NestedSavepoint? FindSavepoint(object nameOrId)
        {
            if (nameOrId is string name)
            {
                return _namedSavepoints.TryGetValue(name, out var savepoint) ? savepoint : null;
            }
            else if (nameOrId is int id)
            {
                return _savepointStack.FirstOrDefault(sp => sp.Id == id);
            }
            else if (nameOrId is NestedSavepoint nestedSavepoint)
            {
                return nestedSavepoint;
            }

            return null;
        }

        /// <summary>
        /// Validates savepoint name according to SQLite rules
        /// </summary>
        private bool IsValidSavepointName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            // SQLite savepoint names must start with a letter or underscore
            // and contain only letters, numbers, and underscores
            return System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-zA-Z_][a-zA-Z0-9_]*$");
        }

        /// <summary>
        /// Logs savepoint events
        /// </summary>
        private void LogSavepointEvent(string message)
        {
            // TODO: Implement proper logging
            Console.WriteLine($"[SavepointManager] {message}");
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        [MethodImpl((short)MethodImplOptions.AggressiveInlining)]
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SavepointManager));
        }

        /// <summary>
        /// Disposes the savepoint manager
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            // Release all savepoints
            try
            {
                ReleaseAllSavepointsAsync().GetAwaiter().GetResult();
            }
            catch
            {
                // Ignore cleanup errors
            }

            _savepointLock?.Dispose();
            _savepointStack.Clear();
            _namedSavepoints.Clear();

            _disposed = true;
        }
    }
}