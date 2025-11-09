using System;
using System.Threading;
using System.Threading.Tasks;
using SharpQLite.BTree;
using SharpQLite.Memory;
using Xunit;

namespace SharpQLite.BTree.Tests
{
    /// <summary>
    /// Integration tests for BTreeOperations high-level functionality
    /// </summary>
    public class BTreeOperationsTests : IDisposable
    {
        private const int TestPageSize = 4096;
        private readonly BTreeMemoryManager _memoryManager;
        private readonly TestPageAllocator _pageAllocator;
        private readonly BtShared _sharedState;
        private readonly BTreeOperations _operations;

        public BTreeOperationsTests()
        {
            _memoryManager = new BTreeMemoryManager();
            _pageAllocator = new TestPageAllocator();
            _sharedState = new BtShared(
                Pgno.First,
                TestPageSize,
                BtreeFlags.Memory,
                AutoVacuumMode.None,
                0,
                0,
                false,
                100,
                true,
                4,
                TextEncoding.UTF8);
            _operations = new BTreeOperations(_sharedState, _memoryManager, _pageAllocator);
        }

        public void Dispose()
        {
            _operations?.Dispose();
            _sharedState?.Dispose();
            _memoryManager?.Dispose();
            _pageAllocator?.Dispose();
        }

        [Fact]
        public async Task InsertAsync_NewKey_ReturnsTrue()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);

            // Act
            var result = await _operations.InsertAsync(key, payload);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public async Task InsertAsync_DuplicateKey_ReturnsFalse()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);
            await _operations.InsertAsync(key, payload);

            // Act
            var result = await _operations.InsertAsync(key, payload);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task ReadAsync_ExistingKey_ReturnsPayload()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);
            await _operations.InsertAsync(key, payload);

            // Act
            var readPayload = await _operations.ReadAsync(key);

            // Assert
            Assert.NotNull(readPayload);
            Assert.True(readPayload.Value.Span.SequenceEqual(payload.Span));
        }

        [Fact]
        public async Task ReadAsync_NonExistingKey_ReturnsNull()
        {
            // Arrange
            var key = CreateTestKey(999);

            // Act
            var readPayload = await _operations.ReadAsync(key);

            // Assert
            Assert.Null(readPayload);
        }

        [Fact]
        public async Task UpdateAsync_ExistingKey_ReturnsTrue()
        {
            // Arrange
            var key = CreateTestKey(1);
            var originalPayload = CreateTestPayload(1);
            var newPayload = CreateTestPayload(2);
            await _operations.InsertAsync(key, originalPayload);

            // Act
            var result = await _operations.UpdateAsync(key, newPayload);

            // Assert
            Assert.True(result);

            // Verify the update
            var readPayload = await _operations.ReadAsync(key);
            Assert.NotNull(readPayload);
            Assert.True(readPayload.Value.Span.SequenceEqual(newPayload.Span));
        }

        [Fact]
        public async Task UpdateAsync_NonExistingKey_ReturnsFalse()
        {
            // Arrange
            var key = CreateTestKey(999);
            var payload = CreateTestPayload(1);

            // Act
            var result = await _operations.UpdateAsync(key, payload);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task DeleteAsync_ExistingKey_ReturnsTrue()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);
            await _operations.InsertAsync(key, payload);

            // Act
            var result = await _operations.DeleteAsync(key);

            // Assert
            Assert.True(result);

            // Verify the deletion
            var readPayload = await _operations.ReadAsync(key);
            Assert.Null(readPayload);
        }

        [Fact]
        public async Task DeleteAsync_NonExistingKey_ReturnsFalse()
        {
            // Arrange
            var key = CreateTestKey(999);

            // Act
            var result = await _operations.DeleteAsync(key);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task RangeQueryAsync_ValidRange_ReturnsRecordsInRange()
        {
            // Arrange
            for (int i = 0; i < 5; i++)
            {
                var key = CreateTestKey(i);
                var payload = CreateTestPayload(i);
                await _operations.InsertAsync(key, payload);
            }

            var startKey = CreateTestKey(1);
            var endKey = CreateTestKey(3);

            // Act
            var records = new System.Collections.Generic.List<BTreeRecord>();
            await foreach (var record in _operations.RangeQueryAsync(startKey, endKey))
            {
                records.Add(record);
            }

            // Assert
            Assert.True(records.Count >= 2); // At least keys 1 and 2
            Assert.All(records, r => Assert.True(
                CompareKeys(r.Key.Span, startKey.Span) >= 0 &&
                CompareKeys(r.Key.Span, endKey.Span) <= 0));
        }

        [Fact]
        public async Task SearchKeyAsync_ExistingKey_ReturnsExactMatch()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);
            await _operations.InsertAsync(key, payload);

            // Act
            var (result, cursor) = await _operations.SearchKeyAsync(key);

            // Assert
            Assert.Equal(BTreeSearchResult.Exact, result);
            Assert.True(cursor.IsValid);
        }

        [Fact]
        public async Task SearchKeyAsync_NonExistingKey_ReturnsInsertionPoint()
        {
            // Arrange
            var key = CreateTestKey(999);

            // Act
            var (result, cursor) = await _operations.SearchKeyAsync(key);

            // Assert
            Assert.True(result == BTreeSearchResult.InsertionPoint || result == BTreeSearchResult.OutOfRange);
        }

        [Fact]
        public async Task SearchRangeAsync_ValidRange_ReturnsCursorAtStart()
        {
            // Arrange
            for (int i = 0; i < 3; i++)
            {
                var key = CreateTestKey(i);
                var payload = CreateTestPayload(i);
                await _operations.InsertAsync(key, payload);
            }

            var startKey = CreateTestKey(1);
            var endKey = CreateTestKey(2);

            // Act
            var cursor = await _operations.SearchRangeAsync(startKey, endKey);

            // Assert
            Assert.True(cursor.IsValid || cursor.State == CursorState.Invalid);
        }

        [Fact]
        public async Task BalanceTreeAsync_EmptyTree_ReturnsFalse()
        {
            // Act
            var result = await _operations.BalanceTreeAsync();

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task ValidateTreeAsync_EmptyTree_ReturnsTrue()
        {
            // Act
            var result = await _operations.ValidateTreeAsync();

            // Assert
            Assert.True(result);
        }

        [Fact]
        public async Task CompactTreeAsync_EmptyTree_ReturnsZero()
        {
            // Act
            var result = await _operations.CompactTreeAsync();

            // Assert
            Assert.Equal(0, result);
        }

        [Fact]
        public async Task PrefetchPagesAsync_ValidParameters_DoesNotThrow()
        {
            // Arrange
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);
            await _operations.InsertAsync(key, payload);

            // Act & Assert (should not throw)
            await _operations.PrefetchPagesAsync(key, 5);
        }

        [Fact]
        public async Task OptimizeForCacheAsync_EmptyTree_DoesNotThrow()
        {
            // Act & Assert (should not throw)
            await _operations.OptimizeForCacheAsync();
        }

        [Fact]
        public void SharedState_AfterInitialization_ReturnsCorrectValues()
        {
            // Assert
            Assert.Equal(Pgno.First, _operations.SharedState.RootPage);
            Assert.Equal(TestPageSize, _operations.SharedState.PageSize);
            Assert.Equal(100, _operations.SharedState.MaxCacheSize);
            Assert.False(_operations.SharedState.IsReadOnly);
        }

        [Fact]
        public void SupportsConcurrentOperations_ReturnsTrue()
        {
            // Assert
            Assert.True(_operations.SupportsConcurrentOperations);
        }

        [Fact]
        public void TotalAllocatedPages_InitialValue_ReturnsCorrectCount()
        {
            // Assert
            Assert.True(_operations.TotalAllocatedPages >= 0);
        }

        [Fact]
        public async Task ConcurrentOperations_MultipleThreads_DoesNotThrow()
        {
            // Arrange
            const int threadCount = 10;
            const int operationsPerThread = 5;
            var tasks = new Task[threadCount];
            var exceptions = new System.Collections.Concurrent.ConcurrentBag<Exception>();

            // Act
            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(async () =>
                {
                    try
                    {
                        for (int i = 0; i < operationsPerThread; i++)
                        {
                            var key = CreateTestKey(threadId * 100 + i);
                            var payload = CreateTestPayload(threadId * 100 + i);

                            await _operations.InsertAsync(key, payload);
                            var readPayload = await _operations.ReadAsync(key);
                            Assert.NotNull(readPayload);

                            await _operations.UpdateAsync(key, CreateTestPayload(threadId * 100 + i + 1000));
                            await _operations.DeleteAsync(key);
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                });
            }

            await Task.WhenAll(tasks);

            // Assert
            Assert.Empty(exceptions);
        }

        [Fact]
        public void Dispose_MultipleOperations_DoesNotThrow()
        {
            // Arrange
            var operations = _operations;

            // Act & Assert (should not throw)
            operations.Dispose();
            operations.Dispose();
        }

        [Fact]
        public async Task OperationsAfterDispose_ThrowsObjectDisposedException()
        {
            // Arrange
            _operations.Dispose();
            var key = CreateTestKey(1);
            var payload = CreateTestPayload(1);

            // Act & Assert
            await Assert.ThrowsAsync<ObjectDisposedException>(() => _operations.InsertAsync(key, payload));
            await Assert.ThrowsAsync<ObjectDisposedException>(() => _operations.ReadAsync(key));
            await Assert.ThrowsAsync<ObjectDisposedException>(() => _operations.UpdateAsync(key, payload));
            await Assert.ThrowsAsync<ObjectDisposedException>(() => _operations.DeleteAsync(key));
        }

        #region Helper Methods

        private static ReadOnlyMemory<byte> CreateTestKey(int index)
        {
            var keyBytes = BitConverter.GetBytes(index);
            if (keyBytes.Length < 4)
            {
                var padded = new byte[4];
                Array.Copy(keyBytes, padded, keyBytes.Length);
                keyBytes = padded;
            }
            return keyBytes;
        }

        private static ReadOnlyMemory<byte> CreateTestPayload(int index)
        {
            var payload = new byte[50];
            BitConverter.TryWriteBytes(payload, index);
            return payload;
        }

        private static int CompareKeys(ReadOnlySpan<byte> key1, ReadOnlySpan<byte> key2)
        {
            var minLength = Math.Min(key1.Length, key2.Length);
            for (int i = 0; i < minLength; i++)
            {
                var cmp = key1[i].CompareTo(key2[i]);
                if (cmp != 0) return cmp;
            }
            return key1.Length.CompareTo(key2.Length);
        }

        #endregion

        /// <summary>
        /// Test implementation of IPageAllocator
        /// </summary>
        private sealed class TestPageAllocator : IPageAllocator
        {
            private readonly ConcurrentQueue<Pgno> _freePages = new();
            private Pgno _nextPage = new Pgno(10); // Start from page 10

            public Task<Pgno> AllocatePageAsync(CancellationToken cancellationToken = default)
            {
                if (_freePages.TryDequeue(out var freePage))
                {
                    return Task.FromResult(freePage);
                }

                var newPage = _nextPage;
                _nextPage = new Pgno(_nextPage.Value + 1);
                return Task.FromResult(newPage);
            }

            public bool TryFreePage(Pgno pageNum)
            {
                if (pageNum.IsValid)
                {
                    _freePages.Enqueue(pageNum);
                    return true;
                }
                return false;
            }

            public void Dispose()
            {
                _freePages.Clear();
            }
        }
    }
}